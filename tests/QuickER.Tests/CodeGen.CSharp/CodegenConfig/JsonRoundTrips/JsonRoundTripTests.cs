using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.JsonRoundTrips;

/// <summary>JSON へ書いて読み戻す値 1 つ</summary>
/// <param name="Type">列の型の水準の名前（<see cref="JsonRoundTripGrid.Columns"/> のキー）</param>
/// <param name="Form">値の形の名前</param>
/// <param name="Value">値（列の NULL は null）</param>
/// <param name="Refusal">JSON に書けない値を断る例外の型（往復する値は null）</param>
internal sealed record JsonRoundTripValue(
    string Type,
    string Form,
    object? Value,
    Type? Refusal = null
)
{
    /// <summary>エンティティの写しだけが断る例外の型（<see cref="DateTime"/> の種類を保つ写しだけが時差を書く。通信と同じ答えなら null）</summary>
    public Type? CloneRefusal { get; init; }

    /// <summary>期待と違って、どの入口もいま返す値（既知の失敗。直ったら消す。期待どおりなら null）</summary>
    public object? Today { get; init; }

    /// <summary><see cref="Today"/> の失敗を直す区切り（既知の失敗だけ）</summary>
    public string? FixedIn { get; init; }

    /// <summary>値の Id</summary>
    public string Id => $"{Type}/{Form}";
}

/// <summary>列の型の全部 × 値の形の表（エンティティの写しと、リモートの通信が、同じ値を返す）</summary>
/// <remarks>
/// <para>
/// 型の一覧は、型マッパーが返す型の水準 <see cref="ColumnRoleGrid.Types"/> の全部と、その端の値や配列の要素のために足す列。EditModel や値オブジェクトに
/// 載らない型（配列・<c>inet</c>）も、エンティティの列にはなるので外さない。
/// </para>
/// <para>期待は「同じ値」か、値ごとに宣言した断り方だけ。値が黙って変わる形は、どの型でも赤になる。</para>
/// </remarks>
internal static class JsonRoundTripGrid
{
    /// <summary>生成の構成（値オブジェクトの有無 × ランタイムを生成物に含めるか）</summary>
    public static IReadOnlyDictionary<
        string,
        (bool HasValueObjects, bool HasInlineRuntime)
    > Configs { get; } =
        new Dictionary<string, (bool, bool)>(StringComparer.Ordinal)
        {
            ["Plain"] = (false, false),
            ["ValueObjects"] = (true, false),
            ["PlainInline"] = (false, true),
            ["ValueObjectsInline"] = (true, true),
        };

    /// <summary>足す列の水準（桁の端の値が入る decimal と、要素が参照型か JSON の既定の変換を持たない型の配列）</summary>
    private static IReadOnlyList<(string Name, ColumnTypeSpelling Spelling)> ExtraColumns { get; } =
    [
        ("decimal(38,0)", new(DialectNames.SqlServer, "decimal(38,0)")),
        ("decimal(28,28)", new(DialectNames.SqlServer, "decimal(28,28)")),
        ("text[]", new(DialectNames.PostgreSql, "text[]")),
        ("inet[]", new(DialectNames.PostgreSql, "inet[]")),
        ("cidr[]", new(DialectNames.PostgreSql, "cidr[]")),
    ];

    /// <summary>列の型の水準と、図に書く綴り</summary>
    public static IReadOnlyDictionary<string, ColumnTypeSpelling> Columns { get; } =
        ColumnRoleGrid
            .Types.Select(type => (type.Name, Spelling: type.Spellings[0]))
            .Concat(ExtraColumns)
            .ToDictionary(column => column.Name, column => column.Spelling, StringComparer.Ordinal);

    /// <summary>値の全部</summary>
    public static IReadOnlyList<JsonRoundTripValue> Values { get; } =
    [
        .. Of("bool", ("true", true)),
        .. Of("byte", ("largest", byte.MaxValue)),
        .. Of("sbyte", ("smallest", sbyte.MinValue)),
        .. Of("short", ("smallest", short.MinValue)),
        .. Of("ushort", ("largest", ushort.MaxValue)),
        .. Of("int", ("smallest", int.MinValue)),
        .. Of("uint", ("largest", uint.MaxValue)),
        .. Of("long", ("smallest", long.MinValue), ("largest", long.MaxValue)),
        .. Of("ulong", ("largest", ulong.MaxValue)),
        .. Of(
            "float",
            ("largest", float.MaxValue),
            ("smallest-positive", float.Epsilon),
            ("negative-zero", -0f)
        ),
        .. Of(
            "double",
            ("largest", double.MaxValue),
            ("smallest-positive", double.Epsilon),
            ("negative-zero", -0d)
        ),
        // JSON に書き方の無い値は、書く側が断る
        new("float", "not-a-number", float.NaN, typeof(ArgumentException)),
        new("double", "not-a-number", double.NaN, typeof(ArgumentException)),
        new("double", "infinity", double.PositiveInfinity, typeof(ArgumentException)),
        .. Of(
            "decimal",
            ("largest", 99999999999999.9999m),
            ("finest", 0.0001m),
            ("trailing-zeros", 1.1000m)
        ),
        .. Of("decimal(38,0)", ("largest", decimal.MaxValue), ("smallest", decimal.MinValue)),
        .. Of("decimal(28,28)", ("finest", 0.0000000000000000000000000001m)),
        .. Of(
            "string",
            ("empty", ""),
            ("escaped", "\"\\\u0000\u001f\u2028<&'+"),
            ("surrogate-pair", "\U0001F600")
        ),
        // 組になっていないサロゲートは、JSON へ書くときに U+FFFD へ置き換わる
        new("string", "lone-surrogate", "a\uD83Db") { Today = "a\uFFFDb", FixedIn = "未定" },
        .. Of("Guid", ("canonical", new Guid("3f2504e0-4f89-11d3-9a0c-0305e82c3301"))),
        .. Of(
            "DateTime",
            ("unspecified", new DateTime(2024, 1, 15, 10, 0, 0).AddTicks(1234567)),
            ("utc", new DateTime(2024, 1, 15, 10, 0, 0, DateTimeKind.Utc)),
            ("local", new DateTime(2024, 1, 15, 10, 0, 0, DateTimeKind.Local)),
            ("smallest", DateTime.MinValue),
            ("largest", DateTime.MaxValue),
            ("local-largest", DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Local))
        ),
        // 正の時差を付けて書くと UTC で暦の外へ出るので、読み戻す側が断る
        new(
            "DateTime",
            "local-smallest",
            DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Local)
        )
        {
            CloneRefusal = typeof(JsonException),
        },
        .. Of(
            "DateTimeOffset",
            (
                "offset",
                new DateTimeOffset(2024, 1, 15, 10, 0, 0, -new TimeSpan(3, 30, 0)).AddTicks(1234567)
            ),
            ("smallest", DateTimeOffset.MinValue),
            ("largest", DateTimeOffset.MaxValue)
        ),
        .. Of(
            "TimeSpan",
            ("fraction", new TimeSpan(10, 20, 30) + TimeSpan.FromTicks(1234567)),
            ("beyond-day", new TimeSpan(30, 10, 0)),
            ("smallest", TimeSpan.MinValue),
            ("largest", TimeSpan.MaxValue)
        ),
        .. Of("byte[]", ("empty", Array.Empty<byte>()), ("bytes", new byte[] { 0, 1, 255 })),
        .. Of(ColumnRoleGrid.Unbounded, ("bytes", new byte[] { 0, 1, 255 })),
        .. Of(ColumnRoleGrid.RowVersion, ("bytes", new byte[] { 0, 0, 0, 0, 0, 0, 1, 255 })),
        .. Of(
            ColumnRoleGrid.IpAddress,
            ("version-4", IPAddress.Parse("192.168.0.1")),
            ("loopback", IPAddress.Loopback),
            ("version-6", IPAddress.Parse("2001:db8::1")),
            ("version-4-in-6", IPAddress.Parse("::ffff:192.168.0.1"))
        ),
        .. Of(
            ColumnRoleGrid.IpNetwork,
            ("version-4-zero", IPNetwork.Parse("0.0.0.0/0")),
            ("version-4", IPNetwork.Parse("10.0.0.0/8")),
            ("version-4-largest", IPNetwork.Parse("192.168.0.1/32")),
            ("version-6-zero", IPNetwork.Parse("::/0")),
            ("version-6", IPNetwork.Parse("2001:db8::/32")),
            ("version-6-largest", IPNetwork.Parse("2001:db8::1/128"))
        ),
        .. Of(
            ColumnRoleGrid.Array,
            ("empty", Array.Empty<int>()),
            ("items", new[] { int.MinValue, 0, int.MaxValue })
        ),
        .. Of("text[]", ("items", new[] { "", "a,b", "\"" })),
        .. Of("inet[]", ("items", new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })),
        .. Of(
            "cidr[]",
            ("items", new[] { IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("2001:db8::/32") })
        ),
    ];

    /// <summary>方言の図（その方言の綴りを使う型の列を 1 つの表に並べる）</summary>
    /// <param name="dialect">方言</param>
    public static ErDiagram Diagram(string dialect)
    {
        var diagram = new ErDiagram { TargetDbms = dialect };
        var table = new Entity { TableName = "zvalues" };
        table.Columns.Add(
            new Column
            {
                Name = "zid",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );

        foreach (var (name, spelling) in Columns.Where(column => column.Value.Dialect == dialect))
        {
            table.Columns.Add(
                new Column
                {
                    Name = ColumnOf(name),
                    DataType = spelling.Text,
                    IsNullable = true,
                }
            );
        }

        diagram.Entities.Add(table);
        return diagram;
    }

    /// <summary>型の水準の列の名前</summary>
    /// <param name="type">型の水準の名前</param>
    public static string ColumnOf(string type) =>
        $"zcol_{Columns.Keys.Order(StringComparer.Ordinal).ToList().IndexOf(type).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>値の形の行（どの型にも NULL の行を足す）</summary>
    private static IEnumerable<JsonRoundTripValue> Of(
        string type,
        params (string Form, object Value)[] forms
    ) =>
        forms
            .Select(form => new JsonRoundTripValue(type, form.Form, form.Value))
            .Append(new JsonRoundTripValue(type, "null", null));
}

/// <summary>エンティティの写しとリモートの通信が、列の値を変えないことを確かめるテストクラス</summary>
[Collection(ProcessWideSettingTestCollection.Name)]
public sealed class JsonRoundTripTests
{
    private static readonly ConcurrentDictionary<
        (string Config, string Dialect),
        Lazy<Assembly>
    > Images = new();

    /// <summary>構成 × 値</summary>
    public static TheoryData<string, string> Cases()
    {
        var cases = new TheoryData<string, string>();

        foreach (var config in JsonRoundTripGrid.Configs.Keys)
        {
            foreach (var value in JsonRoundTripGrid.Values)
            {
                cases.Add(config, value.Id);
            }
        }

        return cases;
    }

    /// <summary>型の水準の全部が値を持つこと（型マッパーが新しい型を返すと、値を足すまで赤になる）</summary>
    [Fact(DisplayName = "[JSON の往復] 型マッパーが返す型の全部が、往復させる値を持つ")]
    public void Values_CoverEveryColumnType() =>
        JsonRoundTripGrid
            .Values.Select(value => value.Type)
            .Distinct(StringComparer.Ordinal)
            .Should()
            .BeEquivalentTo(JsonRoundTripGrid.Columns.Keys);

    /// <summary>列に値を入れたエンティティを、写しと 2 つの通信の設定で往復させる</summary>
    /// <remarks>
    /// 写しは <see cref="DateTime"/> の <see cref="DateTimeKind"/> も保ち、通信は <c>Unspecified</c> にして目盛りだけを運ぶ。
    /// ローカルの時刻の答えが機械の時間帯で変わらないように、時間帯を決めて流す。
    /// </remarks>
    /// <param name="config">構成の名前</param>
    /// <param name="id">値の Id</param>
    [Theory(
        DisplayName = "[JSON の往復] エンティティの Clone() とリモートの通信は、どの型の列の値も変えない（書けない値は断る）"
    )]
    [MemberData(nameof(Cases))]
    public void Value_SurvivesEveryRoundTrip(string config, string id)
    {
        var row = JsonRoundTripGrid.Values.Single(value => value.Id == id);
        var assembly = ImageOf(config, JsonRoundTripGrid.Columns[row.Type].Dialect);
        var entityType = assembly.GetTypes().Single(type => type.Name == "ZvalueEntity");
        var property = entityType
            .GetProperties()
            .Single(candidate =>
                candidate.GetCustomAttribute<ColumnAttribute>()?.Name
                == JsonRoundTripGrid.ColumnOf(row.Type)
            );
        var entity = Activator.CreateInstance(entityType)!;
        var stored = Wrap(property.PropertyType, row.Value);
        property.SetValue(entity, stored);
        var problems = new List<string>();

        using (new LocalTimeZoneScope(new TimeSpan(9, 0, 0)))
        {
            Check(
                "Clone",
                row.Value,
                row.CloneRefusal ?? row.Refusal,
                () =>
                    property.GetValue(
                        entityType.GetMethod("Clone", Type.EmptyTypes)!.Invoke(entity, null)
                    )
            );

            foreach (var indented in new[] { false, true })
            {
                Check(
                    $"ToJson(writeIndented: {indented})",
                    row.Value,
                    row.CloneRefusal ?? row.Refusal,
                    () =>
                        property.GetValue(
                            JsonSerializer.Deserialize(
                                (string)entityType.GetMethod("ToJson")!.Invoke(entity, [indented])!,
                                entityType,
                                // 読む側の設定は、上の Clone の行が確かめる
                                (JsonSerializerOptions)
                                    ProbeKit.GetStaticField(
                                        BaseOf(entityType, "EntityBaseCore"),
                                        "_jsonOptions"
                                    )
                            )
                        )
                );
            }

            var wire = row.Value is DateTime clock
                ? DateTime.SpecifyKind(clock, DateTimeKind.Unspecified)
                : row.Value;

            foreach (var name in new[] { "Options", "WithParentReferences" })
            {
                var options = (JsonSerializerOptions)
                    TypeOf(assembly, "RemoteJson").GetProperty(name)!.GetValue(null)!;
                Check(
                    $"RemoteJson.{name}（行）",
                    wire,
                    row.Refusal,
                    () => property.GetValue(RoundTrip(entity, entityType, options))
                );
                Check(
                    $"RemoteJson.{name}（値だけ）",
                    wire,
                    row.Refusal,
                    () => RoundTrip(stored, property.PropertyType, options)
                );
                // 値の実行時の型で変換を選ぶ（IPAddress.Loopback の型は、IPAddress を継承した非公開の型）
                Check(
                    $"RemoteJson.{name}（object として書く値）",
                    wire,
                    row.Refusal,
                    () =>
                        JsonSerializer.Deserialize(
                            JsonSerializer.Serialize<object?>(stored, options),
                            property.PropertyType,
                            options
                        )
                );
            }
        }

        string.Join(Environment.NewLine, problems)
            .Should()
            .BeEmpty($"{id} の答え（{property.PropertyType.Name}）");

        void Check(string entrance, object? value, Type? refusal, Func<object?> run)
        {
            var expected = refusal is null ? Show(row.Today ?? value) : $"断る（{refusal.Name}）";
            string actual;

            try
            {
                actual = Show(Unwrap(run()));
            }
            catch (Exception exception)
            {
                var cause = exception is TargetInvocationException { InnerException: { } inner }
                    ? inner
                    : exception;
                actual = $"断る（{cause.GetType().Name}）";
            }

            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                problems.Add($"{entrance}：期待 {expected}・実際 {actual}");
            }
        }
    }

    /// <summary>通信で届く IP アドレスとネットワークの文字の形と、読んだ値（null なら断る）</summary>
    /// <remarks>
    /// .NET の読み取りは、ドットの足りない形と 8 進・16 進の形も、別のアドレスとして黙って読む。自分の出力はこの形を書かないので、
    /// 往復の行では見えない。
    /// </remarks>
    public static TheoryData<string, string, string?> NetworkTexts() =>
        new()
        {
            { "inet[]", "\"10.0.0.1\"", "10.0.0.1" },
            { "inet[]", "\"2001:DB8:0::1\"", "2001:db8::1" },
            { "inet[]", "\"::ffff:10.0.0.1\"", "::ffff:10.0.0.1" },
            { "inet[]", "\"1\"", null },
            { "inet[]", "\"10.1\"", null },
            { "inet[]", "\"010.0.0.1\"", null },
            { "inet[]", "\"0x0A.0.0.1\"", null },
            { "inet[]", "\"\"", null },
            { "inet[]", "1", null },
            { "cidr[]", "\"10.0.0.0/8\"", "10.0.0.0/8" },
            { "cidr[]", "\"2001:DB8:0::/32\"", "2001:db8::/32" },
            { "cidr[]", "\"1/32\"", null },
            { "cidr[]", "\"010.0.0.0/8\"", null },
            { "cidr[]", "\"10.0.0.1/8\"", null },
            { "cidr[]", "\"10.0.0.0\"", null },
            { "cidr[]", "8", null },
        };

    /// <summary>文字の形を配列の要素として、通信の設定で読む（ランタイムがパッケージの形と、生成物に含む形の両方）</summary>
    /// <param name="type">型の水準の名前</param>
    /// <param name="element">JSON の要素</param>
    /// <param name="expected">読んだ値の文字（null なら <see cref="JsonException"/>）</param>
    [Theory(
        DisplayName = "[JSON の往復] IP アドレスとネットワークの文字は、書いたとおりの値に読めるときだけ受ける"
    )]
    [MemberData(nameof(NetworkTexts))]
    public void NetworkText_IsReadAsWritten(string type, string element, string? expected)
    {
        var target = type == "inet[]" ? typeof(IPAddress[]) : typeof(IPNetwork[]);

        foreach (var config in JsonRoundTripGrid.Configs.Keys)
        {
            var options = (JsonSerializerOptions)
                TypeOf(ImageOf(config, DialectNames.PostgreSql), "RemoteJson")
                    .GetProperty("Options")!
                    .GetValue(null)!;
            var read = () => (Array)JsonSerializer.Deserialize($"[{element}]", target, options)!;

            if (expected is null)
            {
                read.Should().Throw<JsonException>($"{config}: {element}");
            }
            else
            {
                read().GetValue(0)!.ToString().Should().Be(expected, $"{config}: {element}");
            }
        }
    }

    /// <summary>構成 × 型の水準を持つ方言</summary>
    public static TheoryData<string, string> Documents()
    {
        var cases = new TheoryData<string, string>();

        foreach (var config in JsonRoundTripGrid.Configs.Keys)
        {
            foreach (
                var dialect in JsonRoundTripGrid
                    .Columns.Values.Select(spelling => spelling.Dialect)
                    .Distinct(StringComparer.Ordinal)
            )
            {
                cases.Add(config, dialect);
            }
        }

        return cases;
    }

    /// <summary>OpenAPI の説明書が書く列の型を、通信の設定が実際に書いた JSON の種類と照らす</summary>
    /// <remarks>
    /// 期待は通信が書いた JSON から取るので、列の型を足せば照らす組も増える。説明書は、生成物のエンドポイントを張ったサーバーから作る。
    /// </remarks>
    /// <param name="config">構成の名前</param>
    /// <param name="dialect">図の方言</param>
    [Theory(
        DisplayName = "[JSON の往復] OpenAPI の説明書が書く列の型は、どの型の列でも通信が書く JSON の種類と同じ"
    )]
    [MemberData(nameof(Documents))]
    public async Task DocumentedType_MatchesWrittenJson(string config, string dialect)
    {
        var assembly = ImageOf(config, dialect);
        var entityType = assembly.GetTypes().Single(type => type.Name == "ZvalueEntity");
        var options = (JsonSerializerOptions)
            TypeOf(assembly, "RemoteJson").GetProperty("Options")!.GetValue(null)!;
        var access = TypeOf(assembly, "RemoteAccess");
        var document = JsonNode.Parse(
            await OpenApiDocumentDriftTests.RenderAsync(
                services =>
                {
                    foreach (
                        var service in ProbeKit.Services(
                            assembly,
                            "AddGeneratedInMemoryRepositories",
                            false
                        )
                    )
                    {
                        services.Add(service);
                    }
                },
                app =>
                {
                    var map = TypeOf(assembly, "GeneratedRemoteEndpoints")
                        .GetMethod("MapGeneratedRemoteEndpoints")!;
                    map.Invoke(
                        null,
                        [
                            app,
                            Enum.Parse(access, "AllowAnonymous"),
                            .. map.GetParameters()
                                .Skip(2)
                                .Select(parameter => parameter.DefaultValue),
                        ]
                    );
                },
                openApi =>
                    ProbeKit.CallStatic(
                        TypeOf(assembly, "GeneratedRemoteOpenApiExtensions"),
                        "AddGeneratedRemoteOpenApi",
                        openApi
                    )
            )
        )!;
        var properties = document["components"]!["schemas"]!["ZvalueEntity"]!["properties"]!;
        var problems = new List<string>();

        foreach (
            var row in JsonRoundTripGrid.Values.Where(value =>
                value is { Value: not null, Refusal: null, CloneRefusal: null }
                && JsonRoundTripGrid.Columns[value.Type].Dialect == dialect
            )
        )
        {
            var property = entityType
                .GetProperties()
                .Single(candidate =>
                    candidate.GetCustomAttribute<ColumnAttribute>()?.Name
                    == JsonRoundTripGrid.ColumnOf(row.Type)
                );
            var written = JsonSerializer.SerializeToNode(
                Wrap(property.PropertyType, row.Value),
                property.PropertyType,
                options
            )!;
            var (documented, items) = TypesOf(properties[property.Name]!);
            Match(row.Id, documented, written);

            if (written is JsonArray { Count: > 0 } elements)
            {
                Match($"{row.Id} の要素", TypesOf(items!).Types, elements[0]!);
            }
        }

        string.Join(Environment.NewLine, problems).Should().BeEmpty($"{config}/{dialect}");

        void Match(string name, IReadOnlyCollection<string> documented, JsonNode written)
        {
            var kind = written.GetValueKind() switch
            {
                JsonValueKind.String => "string",
                JsonValueKind.Number => "number",
                JsonValueKind.True or JsonValueKind.False => "boolean",
                JsonValueKind.Array => "array",
                _ => "object",
            };
            var types = documented
                .Select(type => type == "integer" ? "number" : type)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (types is not [var only] || only != kind)
            {
                problems.Add($"{name}：説明書 [{string.Join(", ", documented)}]・通信 {kind}");
            }
        }

        // 参照と oneOf を辿って、null を除いた型の名前と、配列の要素の説明を集める
        (IReadOnlyCollection<string> Types, JsonNode? Items) TypesOf(JsonNode schema)
        {
            if (schema["$ref"] is { } reference)
            {
                return TypesOf(
                    document["components"]!["schemas"]![
                        reference.GetValue<string>().Split('/')[^1]
                    ]!
                );
            }

            var alternatives = (schema["oneOf"] as JsonArray ?? [])
                .Select(alternative => TypesOf(alternative!))
                .ToList();
            var own = schema["type"] switch
            {
                JsonArray several => several.Select(type => type!.GetValue<string>()),
                { } single => [single.GetValue<string>()],
                null => [],
            };

            return (
                [
                    .. own.Concat(alternatives.SelectMany(alternative => alternative.Types))
                        .Where(type => type != "null")
                        .Distinct(StringComparer.Ordinal),
                ],
                schema["items"]
                    ?? alternatives
                        .Select(alternative => alternative.Items)
                        .FirstOrDefault(items => items is not null)
            );
        }
    }

    private static object? RoundTrip(object? value, Type type, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(value, type, options), type, options);

    /// <summary>値オブジェクトの列なら、値を包む</summary>
    private static object? Wrap(Type type, object? value) =>
        value is null
        || type.GetMethod(
            "Create",
            BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy,
            [value.GetType()]
        )
            is not { } create
            ? value
            : create.Invoke(null, [value]);

    private static object? Unwrap(object? value) =>
        value is not null && value.GetType().Name.EndsWith("Value", StringComparison.Ordinal)
            ? value.GetType().GetProperty("Value")!.GetValue(value)
            : value;

    /// <summary>名前の一致する基底の型（非公開のメンバーは、宣言した型からしか引けない）</summary>
    private static Type BaseOf(Type type, string name) =>
        type.Name == name ? type : BaseOf(type.BaseType!, name);

    /// <summary>値を、型・時刻の種類・端数まで見える文字列にする</summary>
    private static string Show(object? value) =>
        value switch
        {
            null => "null",
            string text => $"\"{string.Concat(text.Select(Escape))}\"",
            byte[] bytes => $"0x{Convert.ToHexString(bytes)}",
            Array items => $"[{string.Join(", ", items.Cast<object?>().Select(Show))}]",
            DateTime clock => $"{clock.ToString("O", CultureInfo.InvariantCulture)} ({clock.Kind})",
            DateTimeOffset clock => clock.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()!,
        };

    private static string Escape(char character) =>
        character is >= ' ' and <= '~'
            ? character.ToString()
            : $"<{((int)character).ToString("X4", CultureInfo.InvariantCulture)}>";

    /// <summary>生成物か、生成物が参照するランタイムの型</summary>
    private static Type TypeOf(Assembly generated, string name) =>
        generated.GetTypes().SingleOrDefault(type => type.Name == name)
        ?? generated
            .GetReferencedAssemblies()
            .Where(reference =>
                reference.Name!.StartsWith("QuickER.Runtime", StringComparison.Ordinal)
            )
            .SelectMany(reference => Assembly.Load(reference).GetExportedTypes())
            .Single(type => type.Name == name);

    private static Assembly ImageOf(string config, string dialect) =>
        Images
            .GetOrAdd(
                (config, dialect),
                key => new Lazy<Assembly>(() => Build(key.Config, key.Dialect))
            )
            .Value;

    private static Assembly Build(string config, string dialect)
    {
        var (hasValueObjects, hasInlineRuntime) = JsonRoundTripGrid.Configs[config];
        var result = CodegenRunner.Generate(
            JsonRoundTripGrid.Diagram(dialect),
            dialect,
            new CodeGenerationOptions
            {
                RootNamespace = CodegenRunner.RootNamespace,
                GenerateValueObjects = hasValueObjects,
                UseRuntimePackages = !hasInlineRuntime,
                GenerateInMemoryRepositories = true,
                GenerateRemoteContracts = true,
                GenerateRemoteServices = true,
                GenerateOpenApi = true,
            }
        );
        result
            .Diagnostics.Where(diagnostic =>
                diagnostic.Severity == GenerationDiagnosticSeverity.Error
            )
            .Select(diagnostic => diagnostic.Message)
            .Should()
            .BeEmpty($"{config}/{dialect}");
        return Probes.Load(Probes.CreateCompilation(result, []));
    }
}
