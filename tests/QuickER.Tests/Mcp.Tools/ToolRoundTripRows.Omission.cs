using System.Text.Json.Nodes;
using QuickER.Mcp;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>省ける引数を 1 つずつ省いた書き換えの行と、改行を受け付ける引数の集まり</summary>
/// <remarks>
/// 省く引数・改行を入れる引数は、行を書き足さずに引数の実例から機械的に並べる。スキーマに引数を足したのに実例が無ければ、
/// <see cref="ToolRoundTripTests"/> の全数の照合が赤にする。
/// </remarks>
internal static partial class ToolRoundTripRows
{
    /// <summary>自分の表を参照するリレーションの制約名</summary>
    private const string SelfReference = "FK_Order_Parent";

    /// <summary>1 つずつ省く元の引数（どれも、先に渡した同じ引数を書き換える）</summary>
    private static IEnumerable<(string Id, string Tool, JsonObject Args)> OmissionSources()
    {
        foreach (var args in FullQueries())
        {
            yield return ($"query-{args["implementation"]}-{args["returns"]}", "set_query", args);
        }

        // 端を省くと子の側を読む形（自己参照）
        yield return (
            "query-self-reference",
            "set_query",
            With(
                FullQuery("dsl", "list"),
                "includes",
                new JsonArray(
                    new JsonObject
                    {
                        ["table"] = "Order",
                        ["constraint_name"] = SelfReference,
                        ["end"] = "parent",
                    }
                )
            )
        );
        yield return (
            "table",
            "set_entity_property",
            new JsonObject
            {
                ["table_name"] = "Customer",
                ["memo"] = "m",
                ["description"] = "d",
                ["exclude_from_sync"] = true,
            }
        );
        yield return (
            "column",
            "set_column_property",
            new JsonObject
            {
                ["table_name"] = "Customer",
                ["column_name"] = "Name",
                ["description"] = "d",
                ["data_type"] = "nvarchar(60)",
                ["is_nullable"] = false,
            }
        );
        yield return (
            "relationship",
            "set_relationship_property",
            new JsonObject
            {
                ["source_table"] = "Customer",
                ["target_table"] = "Order",
                ["constraint_name"] = "FK_Order_Customer",
                ["relationship_type"] = "OneToOne",
                ["source_columns"] = new JsonArray("Id"),
                ["target_columns"] = new JsonArray("BillingCustomerId"),
                ["on_delete"] = "SET NULL",
                ["on_update"] = "CASCADE",
                ["is_logical"] = true,
                ["exclude_from_graph_save"] = true,
            }
        );
        yield return (
            "primary-key",
            "set_primary_key",
            new JsonObject
            {
                ["table_name"] = "Customer",
                ["columns"] = new JsonArray("Name", "Id"),
            }
        );
        yield return (
            "unique-constraint",
            "set_unique_constraint",
            new JsonObject
            {
                ["table_name"] = "Customer",
                ["columns"] = new JsonArray("Name", "Email"),
                ["name"] = "UQ_New",
                ["is_logical"] = true,
            }
        );
    }

    /// <summary>同じ引数を、省ける引数を 1 つだけ省いて渡し直す行（省いた項目は残るか、答えが名指しする）</summary>
    private static IEnumerable<ToolRoundTripRow> OmissionRows()
    {
        foreach (var (id, tool, args) in OmissionSources())
        {
            foreach (var (path, _, remove) in Places(args))
            {
                yield return new(
                    $"omit-{id}-{path}",
                    host => ExpectKeptOrNamed(host, tool, args, path, remove)
                );
            }
        }
    }

    /// <summary>1 つずつ省く引数の位置（<see cref="WritablePaths"/> と同じ書き方）</summary>
    public static IReadOnlySet<string> OmittedPaths() =>
        OmissionSources()
            .SelectMany(source =>
                Places(source.Args).Select(place => $"{source.Tool}.{Generalize(place.Path)}")
            )
            .ToHashSet(StringComparer.Ordinal);

    private static void ExpectKeptOrNamed(
        ToolHostKind host,
        string tool,
        JsonObject args,
        string path,
        Action<JsonObject> remove
    )
    {
        var diagram = BaseDiagram();
        diagram.Relationships.Add(
            Link(
                diagram.Entities[1],
                diagram.Entities[1],
                "BillingCustomerId",
                RelationshipType.OneToMany,
                SelfReference
            )
        );

        using var session = Open(host, diagram);
        Must(session, tool, args);
        var before = Saved(session);
        var partial = (JsonObject)args.DeepClone();
        remove(partial);
        var (answer, success) = Call(session, tool, partial);
        var after = Saved(session);

        if (after == before)
        {
            return;
        }

        if (!success)
        {
            throw new ToolRoundTripMismatchException($"断ったのに図が変わった: {answer}");
        }

        var name = Generalize(path).Split('.')[^1];

        if (!Names(answer, name))
        {
            throw new ToolRoundTripMismatchException(
                $"省いた {name} が変わったのに、答えが名指ししない: {FirstDifference(before, after)}（答え: {answer}）"
            );
        }
    }

    /// <summary>
    /// 値に改行を足しても受け付けて図へ入れる文字列の引数（成功する引数の実例の、全部の文字列を 1 つずつ試す）
    /// </summary>
    /// <param name="host">ホスト</param>
    public static IReadOnlySet<string> LineBreakPaths(ToolHostKind host)
    {
        var accepted = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (tool, baselines) in ToolArgumentFuzzSeed.CatalogBaselines())
        {
            foreach (var (_, args) in baselines)
            {
                foreach (var (path, value, _) in Places(args))
                {
                    if (
                        value is not JsonValue text
                        || text.GetValueKind() != System.Text.Json.JsonValueKind.String
                    )
                    {
                        continue;
                    }

                    var changed = (JsonObject)args.DeepClone();
                    Places(changed)
                        .Single(place => place.Path == path)
                        .Value!.ReplaceWith(text.GetValue<string>() + " \n ");

                    using var session = Open(host, ToolArgumentFuzzSeed.BuildDiagram());
                    var (_, success) = Call(session, tool, changed);

                    if (success && session.WroteDiagram && HoldsLineBreak(session.Schema))
                    {
                        accepted.Add($"{tool}.{Generalize(path)}");
                    }
                }
            }
        }

        return accepted;
    }

    private static bool HoldsLineBreak(ErDiagram schema) =>
        Saved(schema).Contains("\\n", StringComparison.Ordinal);

    /// <summary>引数の実例の中の項目（位置・値・省く処理）。SQL の方言ごとの本文も 1 項目とみなす</summary>
    private static IEnumerable<(string Path, JsonNode? Value, Action<JsonObject> Remove)> Places(
        JsonObject args
    )
    {
        foreach (var (name, value) in args.ToList())
        {
            yield return (name, value, root => root.Remove(name));

            if (value is JsonObject nested)
            {
                foreach (var (path, inner, remove) in Places(nested))
                {
                    yield return ($"{name}.{path}", inner, root => remove(root[name]!.AsObject()));
                }
            }

            if (value is not JsonArray items)
            {
                continue;
            }

            for (var i = 0; i < items.Count; i++)
            {
                var index = i;

                if (items[index] is JsonObject item)
                {
                    foreach (var (path, inner, remove) in Places(item))
                    {
                        yield return (
                            $"{name}[{index}].{path}",
                            inner,
                            root => remove(root[name]![index]!.AsObject())
                        );
                    }
                }
            }
        }
    }

    /// <summary>配列の添字と SQL の方言名を落とした位置</summary>
    private static string Generalize(string path)
    {
        var general = System.Text.RegularExpressions.Regex.Replace(
            path,
            @"\[\d+\]",
            "[]",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant
        );

        return general.StartsWith("sql.", StringComparison.Ordinal) ? "sql" : general;
    }

    /// <summary>書き戻すツールのスキーマの引数の位置（配列の要素の中は <c>{引数}[].{名前}</c>）</summary>
    public static IReadOnlySet<string> WritablePaths() =>
        ErDiagramToolCatalog
            .GetDefinitions()
            .Where(tool => WriteBackTools.Contains(tool.Name))
            .SelectMany(tool =>
                SchemaPaths(ToolArgumentFuzz.SchemaOf(tool.InputSchema), tool.Name + ".")
            )
            .ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> SchemaPaths(JsonObject schema, string prefix)
    {
        foreach (var (name, node) in schema["properties"]!.AsObject())
        {
            if (node!["items"]?["properties"] is not null)
            {
                foreach (var path in SchemaPaths(node["items"]!.AsObject(), $"{prefix}{name}[]."))
                {
                    yield return path;
                }
            }
            else
            {
                yield return prefix + name;
            }
        }
    }
}
