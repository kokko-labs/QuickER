using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>リレーションを選ぶ名前が、1 回の呼び出しの後にも同じ関係を指すことの行</summary>
internal static partial class ToolRoundTripRows
{
    /// <summary>Order の列のうち、Customer.Id を参照させる 3 つ（<see cref="BaseDiagram"/> の 2 つに 1 つ足す）</summary>
    private static readonly string[] ReferencingColumns =
    [
        "CustomerId",
        "BillingCustomerId",
        "ShippingCustomerId",
    ];

    /// <summary>関係の形（名前の決まり方が違うもの）</summary>
    private static readonly IReadOnlyDictionary<string, Action<Relationship>> NameShapes =
        new Dictionary<string, Action<Relationship>>
        {
            // DDL が既定名を付ける（並び順で決まる）
            ["real"] = _ => { },
            ["named"] = relationship =>
                relationship.ConstraintName = $"FK_Named_{relationship.Id:N}"[..20],
            // 外部キーを作らないので、選ぶための名前になる
            ["logical"] = relationship => relationship.IsLogical = true,
            ["many"] = relationship =>
            {
                relationship.Type = RelationshipType.ManyToMany;
                relationship.ColumnPairs = [];
            },
            ["no-pairs"] = relationship => relationship.ColumnPairs = [],
        };

    /// <summary>1 本を選んで流す操作（引数に選ぶ引数と、その関係の子の列を受ける）</summary>
    private static readonly IReadOnlyDictionary<
        string,
        Func<JsonObject, string, (string Tool, JsonObject Args)>
    > NameOperations = new Dictionary<
        string,
        Func<JsonObject, string, (string Tool, JsonObject Args)>
    >
    {
        ["remove"] = (selection, _) => ("remove_relationship", selection),
        ["name"] = Setting("new_constraint_name", "FK_Picked"),
        ["clear-name"] = Setting("new_constraint_name", ""),
        ["to-logical"] = Setting("is_logical", true),
        ["to-real"] = Setting("is_logical", false),
        ["to-many-to-many"] = Setting("relationship_type", "ManyToMany"),
        ["to-paired"] = (selection, column) =>
            (
                "set_relationship_property",
                Merge(
                    selection,
                    new JsonObject
                    {
                        ["relationship_type"] = "OneToMany",
                        ["source_columns"] = new JsonArray("Id"),
                        ["target_columns"] = new JsonArray(column),
                    }
                )
            ),
        ["remove-column"] = (_, column) =>
            (
                "remove_column",
                new JsonObject { ["table_name"] = "Order", ["column_name"] = column }
            ),
        ["remove-parent-key"] = (_, _) =>
            (
                "remove_column",
                new JsonObject { ["table_name"] = "Customer", ["column_name"] = "Id" }
            ),
        ["rename-table"] = (_, _) =>
            (
                "set_entity_property",
                new JsonObject { ["table_name"] = "Customer", ["new_table_name"] = "Client" }
            ),
        ["add-logical"] = (_, column) => ("add_relationship", Added(column, logical: true)),
        ["add-real"] = (_, column) => ("add_relationship", Added(column, logical: false)),
    };

    private static Func<JsonObject, string, (string Tool, JsonObject Args)> Setting(
        string name,
        JsonNode value
    ) => (selection, _) => ("set_relationship_property", With(selection, name, value.DeepClone()));

    private static JsonObject Added(string column, bool logical) =>
        new()
        {
            ["source_table"] = "Customer",
            ["target_table"] = "Order",
            ["relationship_type"] = "OneToMany",
            ["source_columns"] = new JsonArray("Id"),
            ["target_columns"] = new JsonArray(column),
            ["is_logical"] = logical,
        };

    /// <summary>形の 2 本の組の全部と、名前の決まり方が違う 3 つの形の 3 本の組の全部</summary>
    private static IEnumerable<ToolRoundTripRow> SelectionNameRows()
    {
        var pairs =
            from first in NameShapes.Keys
            from second in NameShapes.Keys
            select new[] { first, second };
        string[] tripleShapes = ["real", "logical", "many"];
        var triples =
            from first in tripleShapes
            from second in tripleShapes
            from third in tripleShapes
            select new[] { first, second, third };

        foreach (var shapes in pairs.Concat(triples))
        {
            yield return new(
                $"relationship-names-{string.Join("-then-", shapes)}",
                host => ExpectNamesStable(host, shapes)
            );
        }

        yield return new("relationship-names-spelling", ExpectSpellingIgnored);
        yield return new("relationship-names-as-new-name", ExpectHandleRefusedAsNewName);
    }

    private static ErDiagram NamedDiagram(IReadOnlyList<string> shapes)
    {
        var diagram = BaseDiagram();
        var (customer, order) = (diagram.Entities[0], diagram.Entities[1]);
        order.Columns.Add(new Column { Name = ReferencingColumns[2], DataType = "int" });
        diagram.Relationships.Clear();

        for (var i = 0; i < shapes.Count; i++)
        {
            var relationship = Link(
                customer,
                order,
                ReferencingColumns[i],
                RelationshipType.OneToMany,
                null
            );
            NameShapes[shapes[i]](relationship);
            diagram.Relationships.Add(relationship);
        }

        return diagram;
    }

    /// <summary>要約が示す選ぶ引数（図のリレーションと同じ順）</summary>
    private static List<JsonObject> Shown(ToolHostSession session) =>
        [
            .. ToolAnswerReader
                .Relationships(Must(session, "get_diagram_summary", new JsonObject()))
                .Select(Selection),
        ];

    /// <summary>
    /// どの操作を流した後も、前に読んだ名前は同じ関係に当たるか、見つからないと断られるか、答えが引き継ぎを名指しする
    /// </summary>
    /// <remarks>
    /// <para>
    /// 前に読んだ名前で消してみて、どの関係に当たるかを見る。黙って別の関係に当たると、同じ呼び出しをもう 1 度送ったエージェントや、
    /// 前に読んだ要約で次を選んだエージェントが、別の関係を消す。
    /// </para>
    /// <para>
    /// 外部キーを作らない関係の名前（選ぶための名前）は Id から作るので、名指しがあっても別の関係に当たってはいけない。
    /// 列の対応が外れた関係は、答えが今の名前で名指しする（前の名前では、付け直す呼び出しで選べない）。
    /// 内蔵チャットは、元に戻すと名前も元へ戻ることを続けて見る（名前は図から求める）。
    /// </para>
    /// </remarks>
    private static void ExpectNamesStable(ToolHostKind host, IReadOnlyList<string> shapes)
    {
        var problems = new List<string>();

        foreach (var (operation, build) in NameOperations)
        {
            for (var i = 0; i < shapes.Count; i++)
            {
                var where = $"{operation}（{i + 1} 本目）";
                using var session = Open(host, NamedDiagram(shapes));
                var before = Shown(session);
                var idsBefore = session.Schema.Relationships.Select(r => r.Id).ToList();
                var paired = session
                    .Schema.Relationships.Where(r => r.ColumnPairs.Count > 0)
                    .Select(r => r.Id)
                    .ToList();
                var saved = Saved(session);
                var column = operation.StartsWith("add-", StringComparison.Ordinal)
                    ? "Note"
                    : ReferencingColumns[i];
                var (tool, args) = build(before[i], column);
                var (answer, success) = Call(session, tool, args);

                if (!success)
                {
                    problems.Add($"{where}: 断った: {answer}");

                    continue;
                }

                var after = Shown(session);
                var schema = session.Schema;
                var idsAfter = schema.Relationships.Select(r => r.Id).ToList();
                var names = after.Select(Name).ToList();
                // 同じ名前を 2 回は試さない（前と後の要約の名前はほとんど同じ）
                var hits = new Dictionary<string, Guid?>(SchemaNames.Comparer);
                Guid? HitOf(JsonObject selection) =>
                    hits.TryGetValue(Name(selection), out var known)
                        ? known
                        : hits[Name(selection)] = Hit(host, schema, selection);

                if (names.Distinct(SchemaNames.Comparer).Count() != names.Count)
                {
                    problems.Add($"{where}: 示された名前が重なる: {string.Join(", ", names)}");
                }

                for (var j = 0; j < after.Count; j++)
                {
                    if (HitOf(after[j]) != idsAfter[j])
                    {
                        problems.Add($"{where}: 後の要約の {Name(after[j])} が別の関係に当たる");
                    }

                    // 列の対応が外れた関係は、付け直す呼び出しに使えるよう、いま選べる名前で名指しする
                    if (
                        schema.Relationships[j].ColumnPairs.Count == 0
                        && paired.Contains(idsAfter[j])
                        && !answer.Contains(Name(after[j]), StringComparison.Ordinal)
                    )
                    {
                        problems.Add(
                            $"{where}: 列の対応が外れた関係の今の名前 {Name(after[j])} を答えが示さない: {answer}"
                        );
                    }
                }

                for (var j = 0; j < before.Count; j++)
                {
                    // 表を改名すると表の名前でも選べなくなるので、いまの表の名前で引く
                    var stale = (JsonObject)before[j].DeepClone();
                    stale["source_table"] = schema.Entities[0].TableName;
                    var hit = HitOf(stale);
                    var moved = hit is not null && hit != idsBefore[j];
                    var told = answer.Contains(
                        $"'{Name(before[j])}' now selects ",
                        StringComparison.Ordinal
                    );

                    if (moved && IsHandle(Name(before[j])))
                    {
                        problems.Add(
                            $"{where}: 選ぶための名前 {Name(before[j])} を別の関係が引き継いだ"
                        );
                    }

                    if (moved != told)
                    {
                        problems.Add(
                            $"{where}: 前の名前 {Name(before[j])} は{(moved ? "別の関係に当たるのに、答えが名指ししない" : "別の関係に当たらないのに、答えが引き継いだと書いた")}: {answer}"
                        );
                    }
                }

                if (session is GuiToolHostSession gui && Saved(session) != saved)
                {
                    gui.ViewModel.UndoCommand.Execute(null);

                    if (!Shown(session).Select(Name).SequenceEqual(before.Select(Name)))
                    {
                        problems.Add($"{where}: 元に戻しても名前が元へ戻らない");
                    }
                }
            }
        }

        ThrowIfAny(problems);
    }

    private static string Name(JsonObject selection) =>
        selection["constraint_name"]?.GetValue<string>()
        ?? throw new ToolRoundTripMismatchException("要約が選ぶ名前を示さない");

    private static bool IsHandle(string name) => HandleName().IsMatch(name);

    [GeneratedRegex(@"\Aunnamed-[0-9a-f]{8,}\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandleName();

    /// <summary>図の写しで、その引数の <c>remove_relationship</c> が消すリレーション（断れば null）</summary>
    private static Guid? Hit(ToolHostKind host, ErDiagram schema, JsonObject selection)
    {
        using var probe = Open(host, schema);
        var (_, success) = Call(probe, "remove_relationship", selection);

        return success
            ? schema
                .Relationships.Select(r => r.Id)
                .Except(probe.Schema.Relationships.Select(r => r.Id))
                .Single()
            : null;
    }

    /// <summary>示された名前は、大文字小文字と前後の空白が違っても同じ関係に当たる</summary>
    private static void ExpectSpellingIgnored(ToolHostKind host)
    {
        var problems = new List<string>();
        string[] shapes = ["real", "logical", "many"];
        var diagram = NamedDiagram(shapes);
        using var session = Open(host, diagram);
        var shown = Shown(session);

        for (var i = 0; i < shown.Count; i++)
        {
            var name = Name(shown[i]);

            foreach (
                var spelling in new[]
                {
                    name.ToUpperInvariant(),
                    name.ToLowerInvariant(),
                    $"  {name} ",
                }
            )
            {
                if (
                    Hit(host, session.Schema, With(shown[i], "constraint_name", spelling))
                    != diagram.Relationships[i].Id
                )
                {
                    problems.Add($"「{spelling}」が {shapes[i]} の関係に当たらない");
                }
            }
        }

        ThrowIfAny(problems);
    }

    /// <summary>選ぶための名前を新しい制約名として渡すと、図を変えずに断る（形が似ているだけの名前は通す）</summary>
    private static void ExpectHandleRefusedAsNewName(ToolHostKind host)
    {
        var problems = new List<string>();
        using var session = Open(host, NamedDiagram(["real", "logical"]));
        var shown = Shown(session);
        var handle = Name(shown[1]);
        var saved = Saved(session);

        foreach (var spelling in new[] { handle, handle.ToUpperInvariant(), $" {handle} " })
        {
            foreach (
                var (tool, argument, args) in new[]
                {
                    // 自分・ほかの関係・足す関係
                    (
                        "set_relationship_property",
                        "new_constraint_name",
                        With(shown[1], "new_constraint_name", spelling)
                    ),
                    (
                        "set_relationship_property",
                        "new_constraint_name",
                        With(shown[0], "new_constraint_name", spelling)
                    ),
                    (
                        "add_relationship",
                        "constraint_name",
                        With(Added("Note", logical: true), "constraint_name", spelling)
                    ),
                    (
                        "add_relationship",
                        "constraint_name",
                        With(Added("Note", logical: false), "constraint_name", spelling)
                    ),
                }
            )
            {
                var (answer, success) = Call(session, tool, args);

                // 名指しする綴りは渡されたもの（大文字小文字は問わない）
                if (
                    success
                    || !Names(answer, argument)
                    || !answer.Contains(handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    problems.Add($"{tool} が「{spelling}」を新しい名前として断らない: {answer}");
                }
            }
        }

        if (Saved(session) != saved)
        {
            problems.Add("断ったのに図が変わった");
        }

        var similar = handle.EndsWith('0') ? handle[..^1] + "1" : handle[..^1] + "0";
        Must(session, "set_relationship_property", With(shown[1], "new_constraint_name", similar));

        if (session.Schema.Relationships[1].ConstraintName != similar)
        {
            problems.Add($"形が似ているだけの名前 {similar} が図に入らない");
        }

        ThrowIfAny(problems);
    }
}
