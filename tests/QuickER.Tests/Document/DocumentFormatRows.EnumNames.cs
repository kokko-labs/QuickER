using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Document;

internal static partial class DocumentFormatRows
{
    /// <summary>
    /// 図ファイルの列挙の値の行（宣言された名前だけを読み、ほかは JSON のパスと値を名指しして断る・書き出しは名前）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 行は図ファイルのモデルの列挙のプロパティ（<see cref="EnumProperties"/> がリフレクションで数える）ごとに生成する。
    /// 列挙のプロパティを足せば行は自動で増え、型紙（<see cref="EnumOwners"/>）の無い持ち主の型に置けば表の生成が名指しで
    /// 例外にする（表が組めず全行が赤）。<c>[Flags]</c> の列挙・大文字小文字だけ違う名前の組・列挙のプロパティが無いことも同じく例外にする
    /// （<c>[Flags]</c> を足すときはカンマ区切りを受けるかを決める）。
    /// </para>
    /// <para>
    /// 断る水準は、整数（宣言された値・定義に無い値・負の値）・数の文字列・定義に無い名前・カンマ区切り・前後の空白・空文字・
    /// 真偽値・<c>null</c> の 10 個。読む水準は、宣言された名前の全部と大文字小文字だけ違う綴り。名前の行は書き出し
    /// （<see cref="JsonStorageService.ToJson"/>）が宣言どおりの名前を書くことも表明する。定義に無い値の保存は、例外で断り既存のファイルを変えない。
    /// </para>
    /// <para>
    /// 持ち主が <see cref="EnumOwner.UnknownNameDropsOwner"/> を宣言した列挙だけは、宣言に無い文字列の 5 水準で図を断らず、持ち主だけを落とす
    /// （文字列でない 5 水準は、ほかの列挙と同じく断る）。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<FormatCase>> EnumNameRows()
    {
        var properties = EnumProperties();

        if (properties.Count == 0)
        {
            throw new InvalidOperationException(
                "図ファイルのモデルに列挙のプロパティが見つからない"
            );
        }

        foreach (var property in properties)
        {
            foreach (var row in EnumPropertyRows(property))
            {
                yield return row;
            }
        }
    }

    /// <summary>1 つの列挙のプロパティの行</summary>
    private static IEnumerable<ScenarioRow<FormatCase>> EnumPropertyRows(PropertyInfo property)
    {
        var owner = EnumOwnerOf(property);
        var enumType = property.PropertyType;
        var names = Enum.GetNames(enumType);
        var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
        var key = JsonKeyOf(property);
        var path = $"{owner.Path}.{key}";
        var id = Kebab($"{property.DeclaringType!.Name}{property.Name}");
        var label = $"{property.DeclaringType!.Name}.{property.Name}";

        var undeclared = values.Max() + 1;
        var undeclaredText = undeclared.ToString(CultureInfo.InvariantCulture);
        var declaredText = values[1].ToString(CultureInfo.InvariantCulture);
        var comma = CommaPair(values, names);
        var caseVariant =
            names[0].ToLowerInvariant() != names[0]
                ? names[0].ToLowerInvariant()
                : names[0].ToUpperInvariant();

        (string Level, string Description, string Raw, string Shown)[] rejected =
        [
            ("integer-declared", "宣言された値の整数", declaredText, declaredText),
            ("integer-undeclared", "定義に無い値の整数", undeclaredText, undeclaredText),
            ("negative-integer", "負の整数", "-1", "-1"),
            ("numeric-string", "数を書いた文字列", "\"1\"", "\"1\""),
            ("undeclared-name", "宣言に無い名前", $"\"{names[0]}X\"", $"\"{names[0]}X\""),
            ("comma-names", "宣言された名前のカンマ区切り", $"\"{comma}\"", $"\"{comma}\""),
            ("padded-name", "前に空白のある名前", $"\" {names[0]}\"", $"\" {names[0]}\""),
            ("empty-string", "空文字", "\"\"", "\"\""),
            ("boolean", "真偽値", "true", "true"),
            ("null", "明示の null", "null", "null"),
        ];

        foreach (var (level, description, raw, shown) in rejected)
        {
            if (owner.UnknownNameDropsOwner && raw.StartsWith('"'))
            {
                yield return Row(
                    $"tryload-enum-{id}-{level}-drops-owner",
                    $"{label} の{description}（{raw}）は、その物だけを落として図を開く",
                    new FormatCase
                    {
                        Stage = FormatStage.TryLoad,
                        Result = FormatResult.Loaded,
                        Json = EnumDocumentJson(owner, key, raw),
                        Expect = o =>
                        {
                            o.Loaded!.DatabaseObjects.Should().BeEmpty();
                            o.Loaded.Schema.Entities.Should().ContainSingle();
                        },
                    }
                );
                continue;
            }

            yield return Row(
                $"tryload-enum-{id}-{level}-rejected",
                $"{label} の{description}（{raw}）は、パス・値・書ける名前を名指しして読込を断る",
                new FormatCase
                {
                    Stage = FormatStage.TryLoad,
                    Result = FormatResult.InvalidJson,
                    Json = EnumDocumentJson(owner, key, raw),
                    Expect = o =>
                    {
                        o.Error.Should().Be(DocumentLoadError.InvalidJson);
                        var message = o
                            .Exception.Should()
                            .BeAssignableTo<JsonException>()
                            .Which.Message;
                        message.Should().Contain($"The value {shown} at {path} ");
                        message.Should().Contain($"is not a name of {enumType.Name}.");
                        message.Should().Contain($"Write one of: {string.Join(", ", names)}.");
                    },
                }
            );
        }

        foreach (var name in names)
        {
            yield return EnumLoadsRow(
                $"tryload-enum-{id}-name-{Kebab(name)}-loads",
                $"{label} の宣言された名前 {name} を読み、書き出しも {name}",
                owner,
                property,
                key,
                $"\"{name}\"",
                name
            );
        }

        yield return EnumLoadsRow(
            $"tryload-enum-{id}-case-variant-loads",
            $"{label} の大文字小文字だけ違う綴り（{caseVariant}）は宣言された名前 {names[0]} として読み、書き出しは宣言どおりの綴り",
            owner,
            property,
            key,
            $"\"{caseVariant}\"",
            names[0]
        );

        yield return Row(
            $"saveatomic-enum-{id}-undeclared-value-throws",
            $"{label} が定義に無い値（{undeclaredText}）の図は保存を断り、既存のファイルを変えない",
            new FormatCase
            {
                Stage = FormatStage.SaveAtomic,
                Result = FormatResult.Threw,
                Prior = EnumBaseDocument,
                Document = () =>
                {
                    var document = EnumBaseDocument();
                    property.SetValue(owner.Select(document), Enum.ToObject(enumType, undeclared));
                    return document;
                },
                Expect = o =>
                {
                    o.Thrown.Should()
                        .BeAssignableTo<JsonException>()
                        .Which.Message.Should()
                        .Contain(
                            $"{enumType.Name} has no declared name for the value {undeclaredText}"
                        );
                    o.BytesAfter.Should().Equal(o.BytesBefore);
                    o.Leftovers.Should().BeEmpty();
                },
            }
        );
    }

    /// <summary>宣言された名前として読める行（読んだ値と、書き出しが宣言どおりの名前を書くこと）</summary>
    private static ScenarioRow<FormatCase> EnumLoadsRow(
        string id,
        string description,
        EnumOwner owner,
        PropertyInfo property,
        string key,
        string raw,
        string expectedName
    ) =>
        Row(
            id,
            description,
            new FormatCase
            {
                Stage = FormatStage.TryLoad,
                Result = FormatResult.Loaded,
                Json = EnumDocumentJson(owner, key, raw),
                Expect = o =>
                {
                    var expected = Enum.Parse(property.PropertyType, expectedName);
                    property.GetValue(owner.Select(o.Loaded!)).Should().Be(expected);

                    var written = JsonStorageService.ToJson(o.Loaded!);
                    var omittedAsDefault =
                        property.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition
                            == JsonIgnoreCondition.WhenWritingDefault
                        && Convert.ToInt64(expected) == 0;

                    if (omittedAsDefault)
                    {
                        written.Should().NotContain($"\"{key}\": \"{expectedName}\"");
                    }
                    else
                    {
                        written.Should().Contain($"\"{key}\": \"{expectedName}\"");
                    }
                },
            }
        );

    /// <summary>列挙のプロパティを持つ型の型紙（JSON のパス・JSON の中の位置・図の中のインスタンス）</summary>
    /// <param name="Path">持ち主の JSON のパス（例外の文言が名指しする形）</param>
    /// <param name="Node">型紙の JSON のルートから持ち主のオブジェクトを引く</param>
    /// <param name="Select">図から持ち主のインスタンスを引く</param>
    /// <param name="UnknownNameDropsOwner">宣言に無い文字列で図を断らず、持ち主だけを落とすか（表示だけの控えで、後の版が種類を足す）</param>
    private sealed record EnumOwner(
        string Path,
        Func<JsonNode, JsonObject> Node,
        Func<DiagramDocument, object> Select,
        bool UnknownNameDropsOwner = false
    );

    /// <summary>持ち主の型ごとの型紙（<see cref="EnumBaseJson"/> と <see cref="EnumBaseDocument"/> の中の位置）</summary>
    private static Dictionary<Type, EnumOwner> EnumOwners =>
        new()
        {
            [typeof(Relationship)] = new(
                "$.Schema.Relationships[0]",
                root => root["Schema"]!["Relationships"]![0]!.AsObject(),
                document => document.Schema.Relationships[0]
            ),
            [typeof(QueryDefinition)] = new(
                "$.Schema.Queries[0]",
                root => root["Schema"]!["Queries"]![0]!.AsObject(),
                document => document.Schema.Queries[0]
            ),
            [typeof(QueryParameter)] = new(
                "$.Schema.Queries[0].Parameters[0]",
                root => root["Schema"]!["Queries"]![0]!["Parameters"]![0]!.AsObject(),
                document => document.Schema.Queries[0].Parameters[0]
            ),
            [typeof(QueryInclude)] = new(
                "$.Schema.Queries[0].Includes[0]",
                root => root["Schema"]!["Queries"]![0]!["Includes"]![0]!.AsObject(),
                document => document.Schema.Queries[0].Includes[0]
            ),
            [typeof(DatabaseObject)] = new(
                "$.DatabaseObjects.55555555-0000-0000-0000-000000000001.Objects[0]",
                root =>
                    root["DatabaseObjects"]!["55555555-0000-0000-0000-000000000001"]!["Objects"]![
                        0
                    ]!.AsObject(),
                document => document.DatabaseObjects!.Values.Single().Objects[0],
                UnknownNameDropsOwner: true
            ),
        };

    /// <summary>プロパティの持ち主の型紙（無ければ名指しの例外）</summary>
    private static EnumOwner EnumOwnerOf(PropertyInfo property) =>
        EnumOwners.TryGetValue(property.DeclaringType!, out var owner)
            ? owner
            : throw new InvalidOperationException(
                $"列挙のプロパティ {property.DeclaringType!.Name}.{property.Name} の持ち主の型紙が無い（EnumOwners と EnumBaseJson・EnumBaseDocument に足す）"
            );

    /// <summary>
    /// 図ファイルのモデルの列挙のプロパティ（<see cref="DiagramDocument"/> から公開プロパティを辿る。型引数と null 許容の中も辿る）
    /// </summary>
    private static List<PropertyInfo> EnumProperties()
    {
        var found = new List<PropertyInfo>();
        var visited = new HashSet<Type>();

        void Walk(Type type)
        {
            if (!visited.Add(type))
            {
                return;
            }

            foreach (
                var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            )
            {
                if (
                    property.GetCustomAttribute<JsonIgnoreAttribute>() is
                    { Condition: JsonIgnoreCondition.Always }
                )
                {
                    continue;
                }

                Visit(property, property.PropertyType);
            }
        }

        void Visit(PropertyInfo property, Type type)
        {
            var underlying = Nullable.GetUnderlyingType(type) ?? type;

            if (underlying.IsEnum)
            {
                CheckEnum(property, type, underlying);
                found.Add(property);
                return;
            }

            if (underlying.IsGenericType)
            {
                foreach (var argument in underlying.GetGenericArguments())
                {
                    Visit(property, argument);
                }

                return;
            }

            if (underlying.Namespace?.StartsWith("QuickER", StringComparison.Ordinal) == true)
            {
                Walk(underlying);
            }
        }

        Walk(typeof(DiagramDocument));
        return found;
    }

    /// <summary>行を作れる列挙のプロパティか確かめる（作れない形は名指しの例外）</summary>
    private static void CheckEnum(PropertyInfo property, Type declared, Type enumType)
    {
        var label = $"{property.DeclaringType!.Name}.{property.Name}";

        if (declared != property.PropertyType || declared != enumType)
        {
            throw new InvalidOperationException(
                $"{label} は列挙を直接の型に持たない（コレクション・辞書・null 許容の列挙）。行の型紙がこの形を作らないので、行を足す"
            );
        }

        if (enumType.IsDefined(typeof(FlagsAttribute)))
        {
            throw new InvalidOperationException(
                $"{label} の {enumType.Name} は [Flags]。図ファイルの変換器は名前 1 つだけを読むので、カンマ区切りを受けるかを決めて行を直す"
            );
        }

        var names = Enum.GetNames(enumType);

        if (names.Length < 2)
        {
            throw new InvalidOperationException($"{label} の {enumType.Name} は名前が 2 つ未満");
        }

        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
        {
            throw new InvalidOperationException(
                $"{label} の {enumType.Name} は大文字小文字だけ違う名前を持つ（変換器は大文字小文字を無視して引く）"
            );
        }
    }

    /// <summary>
    /// カンマ区切りの行の 2 つの名前（OR が定義に無い値になる組があればそれ、無ければ先頭と末尾）
    /// </summary>
    private static string CommaPair(long[] values, string[] names)
    {
        for (var i = 0; i < values.Length; i++)
        {
            for (var j = i + 1; j < values.Length; j++)
            {
                if (!values.Contains(values[i] | values[j]))
                {
                    return $"{names[i]}, {names[j]}";
                }
            }
        }

        return $"{names[0]}, {names[^1]}";
    }

    /// <summary>プロパティの JSON のキー（<see cref="JsonPropertyNameAttribute"/> があればその名前）</summary>
    private static string JsonKeyOf(PropertyInfo property) =>
        property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? property.Name;

    /// <summary>PascalCase を kebab-case にする</summary>
    private static string Kebab(string name) =>
        Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant();

    /// <summary>型紙の図の、持ち主の 1 つのキーだけを <paramref name="raw"/> の JSON に差し替えた文字列</summary>
    private static string EnumDocumentJson(EnumOwner owner, string key, string raw)
    {
        var root = JsonNode.Parse(EnumBaseJson)!;
        owner.Node(root)[key] = JsonNode.Parse(raw);
        return root.ToJsonString();
    }

    /// <summary>
    /// 列挙の行の型紙の JSON（表 1 つ・自己参照のリレーション 1 つ・パラメータと Include を 1 つずつ持つクエリ 1 つ・表に付いた物 1 つ）
    /// </summary>
    private const string EnumBaseJson = """
        {
          "Version": 1,
          "Schema": {
            "Entities": [
              {
                "Id": "55555555-0000-0000-0000-000000000001",
                "TableName": "Orders",
                "Columns": [
                  { "Id": "55555555-0000-0000-0000-000000000002", "Name": "Id", "DataType": "int" }
                ]
              }
            ],
            "Relationships": [
              {
                "Id": "55555555-0000-0000-0000-000000000003",
                "SourceEntityId": "55555555-0000-0000-0000-000000000001",
                "TargetEntityId": "55555555-0000-0000-0000-000000000001"
              }
            ],
            "Queries": [
              {
                "EntityId": "55555555-0000-0000-0000-000000000001",
                "Name": "FindOrders",
                "Parameters": [ { "Name": "minId", "Type": "int" } ],
                "Includes": [ { "RelationshipId": "55555555-0000-0000-0000-000000000003" } ]
              }
            ]
          },
          "DatabaseObjects": {
            "55555555-0000-0000-0000-000000000001": {
              "ReadAt": "2026-01-02T03:04:05+00:00",
              "Dbms": "sqlserver",
              "Objects": [ { "Kind": "Trigger", "Name": "tr_orders", "Columns": [ "Code" ] } ]
            }
          }
        }
        """;

    /// <summary>型紙の JSON と同じ形の図（保存の行が使う）</summary>
    private static DiagramDocument EnumBaseDocument()
    {
        var orders = new Entity
        {
            Id = new Guid("55555555-0000-0000-0000-000000000001"),
            TableName = "Orders",
            Columns =
            {
                new Column
                {
                    Id = new Guid("55555555-0000-0000-0000-000000000002"),
                    Name = "Id",
                    DataType = "int",
                },
            },
        };
        var relationship = new Relationship
        {
            Id = new Guid("55555555-0000-0000-0000-000000000003"),
            SourceEntityId = orders.Id,
            TargetEntityId = orders.Id,
        };
        var query = new QueryDefinition
        {
            EntityId = orders.Id,
            Name = "FindOrders",
            Parameters =
            {
                new QueryParameter { Name = "minId", Type = "int" },
            },
            Includes = { new QueryInclude { RelationshipId = relationship.Id } },
        };

        var document = SchemaOnly(
            new ErDiagram
            {
                Entities = { orders },
                Relationships = { relationship },
                Queries = { query },
            }
        );
        document.DatabaseObjects = new Dictionary<Guid, TableDatabaseObjects>
        {
            [orders.Id] = new()
            {
                ReadAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
                Dbms = "sqlserver",
                Objects =
                [
                    new()
                    {
                        Kind = DatabaseObjectKind.Trigger,
                        Name = "tr_orders",
                        Columns = ["Code"],
                    },
                ],
            },
        };

        return document;
    }
}
