using System.Text.Json.Nodes;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>テーブル・列・主キー・一意制約・リレーションの往復と、渡した値・選べることの行</summary>
internal static partial class ToolRoundTripRows
{
    private static readonly string[] RelationshipTypes = ["OneToOne", "OneToMany", "ManyToMany"];

    /// <summary>要約だけを読んで、書ける項目を全部書き戻す行</summary>
    private static IEnumerable<ToolRoundTripRow> DiagramRoundTripRows()
    {
        foreach (var type in RelationshipTypes)
        {
            foreach (var name in new[] { "FK_Named", null })
            {
                foreach (var logical in new[] { false, true })
                {
                    foreach (var pairs in new[] { "none", "single", "composite" })
                    {
                        var isManyToMany = type == "ManyToMany";

                        if (isManyToMany && pairs != "none")
                        {
                            // ツールも画面も、列の対応を持つ多対多を作らない
                            continue;
                        }

                        yield return SummaryRoundTrip(
                            $"relationship-round-trip-{type}-{(name is null ? "unnamed" : "named")}-{(logical ? "logical" : "real")}-pairs-{pairs}",
                            diagram =>
                            {
                                var relationship = diagram.Relationships[0];
                                relationship.Type = Enum.Parse<RelationshipType>(type);
                                relationship.ConstraintName = name;
                                relationship.IsLogical = logical;
                                relationship.ExcludeFromGraphSave = !isManyToMany;

                                if (!isManyToMany)
                                {
                                    relationship.OnDelete = ForeignKeyReferentialAction.Cascade;
                                    relationship.OnUpdate = ForeignKeyReferentialAction.SetNull;
                                }

                                if (pairs == "none")
                                {
                                    relationship.ColumnPairs = [];
                                }
                                else if (pairs == "composite")
                                {
                                    Column(diagram, "Order", "Note").IsForeignKey = true;
                                    relationship.ColumnPairs =
                                    [
                                        .. relationship.ColumnPairs,
                                        new RelationshipColumnPair(
                                            Column(diagram, "Customer", "Name").Id,
                                            Column(diagram, "Order", "Note").Id
                                        ),
                                    ];
                                }
                            }
                        );
                    }
                }
            }
        }

        yield return SummaryRoundTrip(
            "table-round-trip-description-and-sync-mark",
            diagram =>
            {
                diagram.Entities[0].Description = "Buyers";
                diagram.Entities[0].ExcludeFromSync = true;
                diagram.Entities[0].Columns[1].Description = "Full name";
                diagram.Entities[0].Columns[1].IsNullable = false;
            }
        );
        yield return SummaryRoundTrip(
            "table-round-trip-multi-line-description",
            diagram => diagram.Entities[0].Description = "Buyers\nand payers"
        );
        yield return SummaryRoundTrip(
            "column-round-trip-multi-line-description",
            diagram => diagram.Entities[0].Columns[1].Description = "Full\nname"
        );
        yield return SummaryRoundTrip(
            "primary-key-round-trip-implicit-order",
            diagram => diagram.Entities[0].PrimaryKeyColumnIds = []
        );
        yield return SummaryRoundTrip(
            "primary-key-round-trip-reordered",
            diagram =>
            {
                var customer = diagram.Entities[0];
                var name = customer.Columns[1];
                name.IsPrimaryKey = true;
                name.IsNullable = false;
                customer.PrimaryKeyColumnIds = [name.Id, customer.Columns[0].Id];
            }
        );

        foreach (var name in new[] { "UQ_Email", null })
        {
            foreach (var logical in new[] { false, true })
            {
                yield return SummaryRoundTrip(
                    $"unique-constraint-round-trip-{(name is null ? "unnamed" : "named")}-{(logical ? "logical" : "real")}",
                    diagram =>
                        diagram
                            .Entities[0]
                            .UniqueConstraints.Add(
                                new UniqueConstraint
                                {
                                    Name = name,
                                    ColumnIds = [Column(diagram, "Customer", "Email").Id],
                                    IsLogical = logical,
                                }
                            )
                );
            }
        }
    }

    private static Column Column(ErDiagram diagram, string table, string column) =>
        diagram
            .Entities.Single(entity => entity.TableName == table)
            .Columns.Single(candidate => candidate.Name == column);

    /// <summary>要約を読み、行の主題のツールで書き戻す（主題は Id の先頭の語）</summary>
    private static ToolRoundTripRow SummaryRoundTrip(string id, Action<ErDiagram> edit) =>
        new(
            id,
            host =>
            {
                var tool = id.Split("-round-trip-")[0] switch
                {
                    "relationship" => "set_relationship_property",
                    "table" => "set_entity_property",
                    "column" => "set_column_property",
                    "primary-key" => "set_primary_key",
                    _ => "set_unique_constraint",
                };
                var diagram = BaseDiagram();

                foreach (var entity in diagram.Entities)
                {
                    // 主題でない行が、主キーの順序の固定で一斉に変わらないようにする
                    entity.PrimaryKeyColumnIds =
                    [
                        .. entity.Columns.Where(column => column.IsPrimaryKey).Select(c => c.Id),
                    ];
                }

                edit(diagram);

                using var session = Open(host, diagram);
                var before = Saved(session);
                var problems = new List<string>();
                var calls = ToolAnswerReader
                    .Diagram(Must(session, "get_diagram_summary", new JsonObject()))
                    .Where(call => call.Tool == tool)
                    .ToList();

                if (calls.Count == 0)
                {
                    problems.Add($"要約から {tool} の引数を 1 つも組めなかった");
                }

                foreach (var (_, args) in calls)
                {
                    ExpectUnchanged(session, before, Call(session, tool, args), args, problems);
                }

                ThrowIfAny(problems);
            }
        );

    /// <summary>成功と答えた呼び出しの引数が図に入ったか、答えが名指ししたかを見る行</summary>
    private static ToolRoundTripRow Applied(
        string id,
        string tool,
        JsonObject args,
        Action<ErDiagram>? edit = null
    ) =>
        new(
            id,
            host =>
            {
                var diagram = BaseDiagram();
                edit?.Invoke(diagram);

                using var session = Open(host, diagram);
                var before = session.Schema;
                var beforeText = Saved(before);
                var (answer, success) = Call(session, tool, args);
                var after = session.Schema;
                var problems = new List<string>();

                if (!success)
                {
                    if (Saved(after) != beforeText)
                    {
                        problems.Add($"断ったのに図が変わった: {answer}");
                    }

                    problems.AddRange(ToolRoundTripRefusals.CheckRefused(id, answer));

                    ThrowIfAny(problems);

                    return;
                }

                problems.AddRange(ToolRoundTripRefusals.CheckAccepted(id, answer));

                foreach (
                    var argument in ToolAppliedArguments
                        .NotApplied(tool, args, before, after)
                        .Where(argument => !Names(answer, argument))
                )
                {
                    problems.Add(
                        $"渡した {argument} が図に入らず、答えも名指ししない（答え: {answer}）"
                    );
                }

                problems.AddRange(
                    ToolAppliedArguments.Unreported(tool, args, before, after, answer)
                );
                ThrowIfAny(problems);
            }
        );

    /// <summary>リレーションに渡せる項目（1 つずつ渡す）</summary>
    private static IReadOnlyDictionary<string, JsonObject> RelationshipItems() =>
        new Dictionary<string, JsonObject>
        {
            ["type-only"] = [],
            ["columns"] = new()
            {
                ["source_columns"] = new JsonArray("Id"),
                ["target_columns"] = new JsonArray("BillingCustomerId"),
            },
            ["non-key-columns"] = new()
            {
                ["source_columns"] = new JsonArray("Name"),
                ["target_columns"] = new JsonArray("Note"),
            },
            ["on-delete"] = new() { ["on_delete"] = "CASCADE" },
            ["on-update"] = new() { ["on_update"] = "SET NULL" },
            ["logical"] = new() { ["is_logical"] = true },
            ["graph-save"] = new() { ["exclude_from_graph_save"] = true },
        };

    private static IEnumerable<ToolRoundTripRow> RelationshipAppliedRows()
    {
        var ends = new JsonObject { ["source_table"] = "Customer", ["target_table"] = "Order" };

        foreach (var (item, given) in RelationshipItems())
        {
            foreach (var type in RelationshipTypes)
            {
                yield return Applied(
                    $"relationship-applied-add-{type}-{item}",
                    "add_relationship",
                    Merge(With(ends, "relationship_type", type), given)
                );
            }

            foreach (var current in RelationshipTypes)
            {
                foreach (var type in RelationshipTypes.Prepend(null))
                {
                    if (type is null && given.Count == 0)
                    {
                        continue;
                    }

                    yield return Applied(
                        $"relationship-applied-set-{current}-to-{type ?? "same"}-{item}",
                        "set_relationship_property",
                        Merge(type is null ? ends : With(ends, "relationship_type", type), given),
                        diagram =>
                        {
                            var relationship = diagram.Relationships[0];
                            relationship.Type = Enum.Parse<RelationshipType>(current);

                            if (current == "ManyToMany")
                            {
                                relationship.ColumnPairs = [];
                            }
                            else
                            {
                                relationship.OnDelete = ForeignKeyReferentialAction.SetNull;
                            }
                        }
                    );
                }
            }
        }

        foreach (var current in RelationshipTypes)
        {
            foreach (var name in new[] { "FK_New", "" })
            {
                yield return Applied(
                    $"relationship-applied-set-{current}-{(name.Length == 0 ? "clear-name" : "rename")}",
                    "set_relationship_property",
                    With(ends, "new_constraint_name", name),
                    diagram =>
                    {
                        diagram.Relationships[0].Type = Enum.Parse<RelationshipType>(current);

                        if (current == "ManyToMany")
                        {
                            diagram.Relationships[0].ColumnPairs = [];
                        }
                    }
                );
            }
        }
    }

    private static JsonObject Merge(JsonObject args, JsonObject given)
    {
        var merged = (JsonObject)args.DeepClone();

        foreach (var (name, value) in given)
        {
            merged[name] = value!.DeepClone();
        }

        return merged;
    }

    private static IEnumerable<ToolRoundTripRow> OtherAppliedRows()
    {
        yield return Applied(
            "table-applied-add",
            "add_entity",
            new JsonObject { ["table_name"] = "Product", ["description"] = "Goods" }
        );
        yield return Applied(
            "table-applied-set",
            "set_entity_property",
            new JsonObject
            {
                ["table_name"] = "Customer",
                ["new_table_name"] = "Client",
                ["memo"] = "m",
                ["description"] = "d",
                ["exclude_from_sync"] = true,
            }
        );

        foreach (var key in new[] { false, true })
        {
            foreach (var nullable in new[] { false, true })
            {
                var suffix = $"{(key ? "key" : "plain")}-{(nullable ? "nullable" : "not-null")}";
                yield return Applied(
                    $"column-applied-add-{suffix}",
                    "add_column",
                    new JsonObject
                    {
                        ["table_name"] = "Customer",
                        ["column_name"] = "Region",
                        ["data_type"] = "int",
                        ["is_primary_key"] = key,
                        ["is_nullable"] = nullable,
                        ["description"] = "d",
                    }
                );
                yield return Applied(
                    $"column-applied-set-{suffix}",
                    "set_column_property",
                    new JsonObject
                    {
                        ["table_name"] = "Customer",
                        ["column_name"] = key ? "Id" : "Name",
                        ["data_type"] = "bigint",
                        ["is_nullable"] = nullable,
                        ["description"] = "d",
                    }
                );
            }
        }

        yield return Applied(
            "primary-key-applied",
            "set_primary_key",
            new JsonObject
            {
                ["table_name"] = "Customer",
                ["columns"] = new JsonArray("Name", "Id"),
            }
        );

        foreach (var logical in new[] { false, true })
        {
            yield return Applied(
                $"unique-constraint-applied-{(logical ? "logical" : "real")}",
                "set_unique_constraint",
                new JsonObject
                {
                    ["table_name"] = "Customer",
                    ["columns"] = new JsonArray("Name", "Email"),
                    ["name"] = "UQ_New",
                    ["is_logical"] = logical,
                }
            );
        }
    }

    /// <summary>同じ 2 表の間に 2 本を足し、答えと要約が示す名前だけで、それぞれを直して消す行</summary>
    private static IEnumerable<ToolRoundTripRow> SelectableRows()
    {
        foreach (var type in RelationshipTypes)
        {
            foreach (var logical in new[] { false, true })
            {
                foreach (var named in new[] { true, false })
                {
                    foreach (var paired in new[] { true, false })
                    {
                        if (type == "ManyToMany" && paired)
                        {
                            continue;
                        }

                        var id =
                            $"relationship-selectable-{type}-{(logical ? "logical" : "real")}-{(named ? "named" : "unnamed")}-{(paired ? "paired" : "no-pairs")}";
                        yield return new(
                            id,
                            host => SelectEach(host, type, logical, named, paired)
                        );
                        yield return new(
                            id + "-removal-report",
                            host => ExpectRemovalReported(host, type, logical, named, paired)
                        );

                        if (paired)
                        {
                            yield return new(
                                id + "-include",
                                host => IncludeEach(host, type, logical, named)
                            );
                        }
                    }
                }
            }
        }
    }

    /// <summary>2 本のリレーションを足した図を開き、足した答えと要約が示す選ぶ引数を返す</summary>
    private static (ToolHostSession Session, List<string> Answers, List<JsonObject> Shown) OpenPair(
        ToolHostKind host,
        string type,
        bool logical,
        bool named,
        bool paired
    )
    {
        var diagram = BaseDiagram();
        diagram.Relationships.Clear();

        if (!paired)
        {
            // 親に主キーが無ければ、列を渡さない add_relationship は列の対応を推論しない
            diagram.Entities[0].Columns[0].IsPrimaryKey = false;
        }

        var session = Open(host, diagram);
        var answers = new List<string>();
        string[] children = ["CustomerId", "BillingCustomerId"];

        for (var i = 0; i < children.Length; i++)
        {
            var args = new JsonObject
            {
                ["source_table"] = "Customer",
                ["target_table"] = "Order",
                ["relationship_type"] = type,
                ["is_logical"] = logical,
            };

            if (named)
            {
                args["constraint_name"] = $"FK_Role{i + 1}";
            }

            if (paired)
            {
                args["source_columns"] = new JsonArray("Id");
                args["target_columns"] = new JsonArray(children[i]);
            }

            answers.Add(Must(session, "add_relationship", args));
        }

        return (
            session,
            answers,
            ToolAnswerReader.Relationships(Must(session, "get_diagram_summary", new JsonObject()))
        );
    }

    private static JsonObject Selection(JsonObject shown)
    {
        var args = new JsonObject
        {
            ["source_table"] = shown["source_table"]!.DeepClone(),
            ["target_table"] = shown["target_table"]!.DeepClone(),
        };

        if (shown["constraint_name"] is { } name)
        {
            args["constraint_name"] = name.DeepClone();
        }

        return args;
    }

    private static void SelectEach(
        ToolHostKind host,
        string type,
        bool logical,
        bool named,
        bool paired
    )
    {
        var problems = new List<string>();

        for (var i = 0; i < 2; i++)
        {
            var (session, answers, shown) = OpenPair(host, type, logical, named, paired);

            using (session)
            {
                var selection = Selection(shown[i]);

                if (selection["constraint_name"]?.GetValue<string>() is not { } name)
                {
                    problems.Add($"要約が {i + 1} 本目を選ぶ名前を示さない");
                }
                else if (!answers[i].Contains(name, StringComparison.Ordinal))
                {
                    problems.Add($"足した答えが、選ぶ名前 {name} を示さない: {answers[i]}");
                }

                var ids = session.Schema.Relationships.Select(r => r.Id).ToList();
                var (result, success) = Call(
                    session,
                    "set_relationship_property",
                    With(selection, "new_constraint_name", "FK_Picked")
                );

                if (!success)
                {
                    problems.Add($"示された名前で直せない（{i + 1} 本目）: {result}");
                }
                else if (
                    session.Schema.Relationships.Single(r => r.ConstraintName == "FK_Picked").Id
                    != ids[i]
                )
                {
                    problems.Add($"示された名前で別のリレーションを直した（{i + 1} 本目）");
                }
            }

            (session, _, shown) = OpenPair(host, type, logical, named, paired);

            using (session)
            {
                var ids = session.Schema.Relationships.Select(r => r.Id).ToList();
                var (result, success) = Call(session, "remove_relationship", Selection(shown[i]));

                if (!success)
                {
                    problems.Add($"示された名前で消せない（{i + 1} 本目）: {result}");

                    continue;
                }

                if (session.Schema.Relationships.Single().Id != ids[1 - i])
                {
                    problems.Add($"示された名前で別のリレーションを消した（{i + 1} 本目）");
                }
            }
        }

        ThrowIfAny(problems);
    }

    /// <summary>1 本を消した答えが、消した関係の列の対応と、残る関係の今の名前と列の対応を示すこと</summary>
    /// <remarks>残りが消したほうの名前を引き継ぐ形がある。示さないと、同じ呼び出しをもう 1 度送って別の関係を消す。</remarks>
    private static void ExpectRemovalReported(
        ToolHostKind host,
        string type,
        bool logical,
        bool named,
        bool paired
    )
    {
        var problems = new List<string>();

        for (var i = 0; i < 2; i++)
        {
            var (session, _, shown) = OpenPair(host, type, logical, named, paired);

            using (session)
            {
                var (result, success) = Call(session, "remove_relationship", Selection(shown[i]));

                if (!success)
                {
                    problems.Add($"示された名前で消せない（{i + 1} 本目）: {result}");

                    continue;
                }

                var rest = ToolAnswerReader
                    .Relationships(Must(session, "get_diagram_summary", new JsonObject()))
                    .Single();

                // 残りの一覧と、その後ろの引き継ぎの知らせにも列の対応が出るので、分けて見る
                var parts = result.Split("Still between these tables in this direction: ");
                var removed = parts[0];
                var remaining = parts.ElementAtOrDefault(1)?.Split("Note: ")[0] ?? string.Empty;

                if (paired && !Names(removed, i == 0 ? "CustomerId" : "BillingCustomerId"))
                {
                    problems.Add($"消した答えが、消した関係の列の対応を示さない: {result}");
                }

                if (
                    rest["constraint_name"]?.GetValue<string>() is not { } restName
                    || !Names(remaining, restName)
                )
                {
                    problems.Add($"消した答えが、残る関係の今の名前を示さない: {result}");
                }

                // 名前の無い関係どうしは、列の対応を見ないとどちらが残ったか分からない
                if (
                    !remaining.Contains(
                        !paired ? ": no column pairs"
                            : i == 0 ? ": Id → BillingCustomerId"
                            : ": Id → CustomerId",
                        StringComparison.Ordinal
                    )
                )
                {
                    problems.Add($"残りの一覧が、残る関係の列の対応を示さない: {result}");
                }
            }
        }

        ThrowIfAny(problems);
    }

    private static void IncludeEach(ToolHostKind host, string type, bool logical, bool named)
    {
        var problems = new List<string>();

        for (var i = 0; i < 2; i++)
        {
            var (session, _, shown) = OpenPair(host, type, logical, named, paired: true);

            using (session)
            {
                var include = new JsonObject { ["table"] = "Customer" };

                if (shown[i]["constraint_name"] is { } name)
                {
                    include["constraint_name"] = name.DeepClone();
                }

                var args = new JsonObject
                {
                    ["table_name"] = "Order",
                    ["query_name"] = QueryName,
                    ["returns"] = "list",
                    ["includes"] = new JsonArray(include),
                };
                var (result, success) = Call(session, "set_query", args);

                if (!success)
                {
                    problems.Add($"示された名前で Include を選べない（{i + 1} 本目）: {result}");

                    continue;
                }

                var schema = session.Schema;

                if (
                    schema.Queries.Single().Includes.Single().RelationshipId
                    != schema.Relationships[i].Id
                )
                {
                    problems.Add(
                        $"示された名前で別のリレーションの Include になった（{i + 1} 本目）"
                    );
                }

                var before = Saved(session);
                var written = ReadQuery(session);
                ExpectUnchanged(
                    session,
                    before,
                    Call(session, "set_query", written),
                    written,
                    problems
                );
            }
        }

        ThrowIfAny(problems);
    }
}
