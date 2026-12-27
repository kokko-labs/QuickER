using System.Text.Json;
using System.Text.Json.Nodes;
using QuickER.Mcp;
using QuickER.Model;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>名前の決まり方が違うリレーションの種類</summary>
internal enum NamedLineKind
{
    /// <summary>外部キーを作る線（名前が無ければ DDL が既定名を付ける）</summary>
    Real,

    /// <summary>論理の線</summary>
    Logical,

    /// <summary>多対多</summary>
    ManyToMany,

    /// <summary>列の対応の無い線</summary>
    Pairless,
}

/// <summary>1 本のリレーション</summary>
/// <param name="Kind">種類</param>
/// <param name="Form">保存された名前の形</param>
internal sealed record NamedLine(NamedLineKind Kind, NameForm Form);

/// <summary>2 本のリレーションの組</summary>
/// <param name="Host">ホスト</param>
/// <param name="First">1 本目（Customer → Order）</param>
/// <param name="Second">2 本目</param>
/// <param name="Reversed">2 本目が逆向き（Order → Customer）か</param>
internal sealed record ToolNameCase(
    ToolHostKind Host,
    NamedLine First,
    NamedLine Second,
    bool Reversed
)
{
    public override string ToString() =>
        $"{Host}：{First.Kind}-{First.Form} と {Second.Kind}-{Second.Form}{(Reversed ? "（逆向き）" : "")}";
}

/// <summary>示された名前で選べなかったこと</summary>
/// <param name="Case">組</param>
/// <param name="Tool">選んだツール（示す所の食い違いは <c>get_diagram_summary</c>）</param>
/// <param name="Line">選ぼうとした線（1 本目が 1）</param>
/// <param name="Detail">現れ方（実行ごとに変わる Id と名前を含めない）</param>
internal sealed record ToolNameProblem(ToolNameCase Case, string Tool, int Line, string Detail);

/// <summary>同じ 2 表の間の 2 本のリレーションを、要約が示した名前で 1 本に選べるかの総当たり</summary>
/// <remarks>
/// <para>
/// 期待は 1 つだけ：要約が示した名前を選ぶ引数へ渡すと、その線だけが変わる（消える・Include に入る）。どの名前になるべきかは
/// 決めず、製品の名前の求め方も写さない。1 つの図で同じ名前が 2 本を指すことは、どちらかを選べない形で赤になる。
/// </para>
/// <para>
/// 図は手で編集したファイルや取込が作りうる形で開く（ツールが新しい名前として断る名前も入る）。操作の後に名前が変わらないことは
/// <c>relationship-names-*</c> の行（<see cref="ToolRoundTripRows"/>）が受け持つ。
/// </para>
/// <para>
/// 多対多と列の対応の無い線の Include は、製品が線の種類で断ってよい。断らずに別の線を入れたときだけ食い違いとする。
/// </para>
/// </remarks>
internal static class ToolNameFormGrid
{
    /// <summary>次元表と台帳の範囲</summary>
    public const string Scope = "tool-name-forms";

    /// <summary>リレーションを名前で選ぶ引数（ツールの定義と照らす）</summary>
    public static IReadOnlyList<string> SelectingArguments { get; } =
    [
        "remove_relationship.constraint_name",
        "set_relationship_property.constraint_name",
        "set_query.includes[].constraint_name",
    ];

    /// <summary>同じ綴りで、リレーションを選ばない引数と理由</summary>
    public static IReadOnlyDictionary<string, string> OtherArguments { get; } =
        new Dictionary<string, string>
        {
            ["add_relationship.constraint_name"] = "足すリレーションの新しい名前",
        };

    /// <summary>1 本の全部の形</summary>
    public static IReadOnlyList<NamedLine> Lines { get; } =
    [
        .. from kind in Enum.GetValues<NamedLineKind>()
        from form in Enum.GetValues<NameForm>()
        select new NamedLine(kind, form),
    ];

    /// <summary>夜間だけに流す組（MCP のホストは呼び出しごとに図のファイルを開いて書くので遅い）</summary>
    public static IReadOnlyList<ToolNameCase> Nightly { get; } =
    [.. All(ToolHostKind.File).Where(IsNightlyOnly)];

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.DiagramEdit,
            [
                Levels<ToolHostKind>("Host", "ツールを実行するホスト"),
                Levels<NamedLineKind>("FirstKind", "1 本目の線の種類"),
                Levels<NameForm>("FirstForm", "1 本目の名前の形"),
                Levels<NamedLineKind>("SecondKind", "2 本目の線の種類"),
                Levels<NameForm>("SecondForm", "2 本目の名前の形"),
                new Factor("Direction", [new Level("Same"), new Level("Reversed")], "2 本目の向き"),
            ]
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.DiagramEdit,
            "ToolNameForms",
            "ツールがリレーションを名指しする名前の総当たり（2 本の線の種類 × 保存名の形 × 向き × 名前を受けるツール・両ホスト）",
            Table,
            0,
            [
                "tests/QuickER.Tests/Mcp.Tools/ToolNameFormGrid.cs",
                "tests/QuickER.Tests/Mcp.Tools/ToolNameFormGridNotGenerated.cs",
                "tests/QuickER.Tests/Mcp.Tools/ToolNameFormKnownFailures.cs",
                "tests/QuickER.Tests/Mcp.Tools/ToolNameFormTests.cs",
                "tests/QuickER.Tests/TestSupport/NameForms.cs",
            ],
            [
                "src/QuickER.Model/RelationshipSelectionNames.cs",
                "src/QuickER.Gui/Services/ErDiagramDynamicTools.cs",
                "src/QuickER.Mcp.Tools",
            ]
        );

    /// <summary>夜間だけの組の決め方（種＝<see cref="Nightly"/> の番号）。普段は先頭の 4 組だけを流す</summary>
    public static SeedSettings NightlySeeds { get; } =
        new("QUICKER_TOOL_NAME_NIGHTLY_CASES", 4, Nightly.Count, firstSeed: 0);

    /// <summary>1 つのホストの、普段流す組</summary>
    public static IEnumerable<ToolNameCase> Regular(ToolHostKind host) =>
        All(host).Where(nameCase => !IsNightlyOnly(nameCase));

    /// <summary>1 つのホストの全部の組</summary>
    private static IEnumerable<ToolNameCase> All(ToolHostKind host) =>
        from first in Lines
        from second in Lines
        from reversed in new[] { false, true }
        select new ToolNameCase(host, first, second, reversed);

    /// <summary>夜間だけに流す組か（MCP のホストの、外部キーを作る線どうしでない逆向きの 2 本）</summary>
    private static bool IsNightlyOnly(ToolNameCase nameCase) =>
        nameCase
            is { Host: ToolHostKind.File, Reversed: true, First.Kind: not NamedLineKind.Real }
                or { Host: ToolHostKind.File, Reversed: true, Second.Kind: not NamedLineKind.Real };

    /// <summary>組の因子</summary>
    public static Dictionary<string, string> Assign(ToolNameCase nameCase) =>
        new(StringComparer.Ordinal)
        {
            ["Host"] = nameCase.Host.ToString(),
            ["FirstKind"] = nameCase.First.Kind.ToString(),
            ["FirstForm"] = nameCase.First.Form.ToString(),
            ["SecondKind"] = nameCase.Second.Kind.ToString(),
            ["SecondForm"] = nameCase.Second.Form.ToString(),
            ["Direction"] = nameCase.Reversed ? "Reversed" : "Same",
        };

    /// <summary>1 組を流す</summary>
    /// <remarks>
    /// 直すツールは、名前を変えない ON DELETE の変更で確かめ、同じ図に続けて流す。ON DELETE を持たない多対多だけは名前を付けるので、
    /// 同じ Id の図を開き直す（名前の無い線を選ぶ名前は Id から作る）。
    /// </remarks>
    public static IReadOnlyList<ToolNameProblem> Run(ToolNameCase nameCase)
    {
        var problems = new List<ToolNameProblem>();
        var original = Diagram(nameCase);
        using var session = ToolRoundTripRows.Open(nameCase.Host, original);
        original = session.Schema;
        var shown = ToolAnswerReader.Relationships(
            ToolRoundTripRows.Must(session, "get_diagram_summary", new JsonObject())
        );

        for (var i = 0; i < shown.Count; i++)
        {
            if (shown[i]["constraint_name"] is null)
            {
                Add("get_diagram_summary", i, "選ぶ名前を示さない");
            }
        }

        if (problems.Any(problem => problem.Tool == "get_diagram_summary"))
        {
            return problems;
        }

        // 2 本を 1 回で入れて両方が合えば終わり。合わなければ 1 本ずつ入れて、どちらの線かを決める（図の書き込みを減らす）
        if (Include([0, 1]) is not [true, true])
        {
            for (var i = 0; i < shown.Count; i++)
            {
                var included = Include([i]);

                if (included is [false])
                {
                    Add("set_query", i, "別の線を入れた");
                }
                else if (
                    included is null
                    && (i == 0 ? nameCase.First : nameCase.Second).Kind
                        is NamedLineKind.Real
                            or NamedLineKind.Logical
                )
                {
                    Add("set_query", i, "断った");
                }
            }
        }

        for (var i = 0; i < shown.Count; i++)
        {
            Change(i);
        }

        // 1 本目だけを消す（2 本目は、逆の順の組が 1 本目として消す）
        var kept = session.Schema.Relationships[1].Id;
        var (_, removed) = ToolRoundTripRows.Call(session, "remove_relationship", Select(0));

        if (!removed)
        {
            Add("remove_relationship", 0, "断った");
        }
        else if (session.Schema.Relationships.Single().Id != kept)
        {
            Add("remove_relationship", 0, "別の線を消した");
        }

        return problems;

        // 線ごとに、その線が入ったか（断ったら null）
        bool[]? Include(int[] lines)
        {
            var query = $"FindLine{string.Concat(lines)}";
            var (_, success) = ToolRoundTripRows.Call(
                session,
                "set_query",
                new JsonObject
                {
                    ["table_name"] = "Order",
                    ["query_name"] = query,
                    ["returns"] = "list",
                    ["includes"] = new JsonArray([
                        .. lines.Select(line => new JsonObject
                        {
                            ["table"] = "Customer",
                            ["constraint_name"] = shown[line]["constraint_name"]!.DeepClone(),
                        }),
                    ]),
                }
            );

            if (!success)
            {
                return null;
            }

            var schema = session.Schema;
            var includes = schema.Queries.Single(q => q.Name == query).Includes;

            return
            [
                .. lines.Zip(
                    includes,
                    (line, include) => include.RelationshipId == schema.Relationships[line].Id
                ),
            ];
        }

        void Change(int line)
        {
            if ((line == 0 ? nameCase.First : nameCase.Second).Kind != NamedLineKind.ManyToMany)
            {
                var action = Select(line);
                action["on_delete"] = "CASCADE";
                var (_, changed) = ToolRoundTripRows.Call(
                    session,
                    "set_relationship_property",
                    action
                );

                if (!changed)
                {
                    Add("set_relationship_property", line, "断った");
                }
                else if (
                    session.Schema.Relationships[line].OnDelete
                    != ForeignKeyReferentialAction.Cascade
                )
                {
                    Add("set_relationship_property", line, "別の線を変えた");
                }

                return;
            }

            using var probe = ToolRoundTripRows.Open(nameCase.Host, original);
            var args = Select(line);
            args["new_constraint_name"] = "FK_Picked";
            var (_, success) = ToolRoundTripRows.Call(probe, "set_relationship_property", args);

            if (!success)
            {
                Add("set_relationship_property", line, "断った");
            }
            else if (probe.Schema.Relationships[line].ConstraintName != "FK_Picked")
            {
                Add("set_relationship_property", line, "別の線を変えた");
            }
        }

        JsonObject Select(int line) =>
            new()
            {
                ["source_table"] = shown[line]["source_table"]!.DeepClone(),
                ["target_table"] = shown[line]["target_table"]!.DeepClone(),
                ["constraint_name"] = shown[line]["constraint_name"]!.DeepClone(),
            };

        void Add(string tool, int line, string detail) =>
            problems.Add(new ToolNameProblem(nameCase, tool, line + 1, detail));
    }

    /// <summary>ツールの定義から、<c>constraint_name</c> という綴りの引数の場所を集める</summary>
    public static IEnumerable<string> ConstraintNameArguments() =>
        ErDiagramToolCatalog
            .GetDefinitions()
            .SelectMany(definition =>
                Paths(
                    JsonSerializer
                        .SerializeToNode(definition.InputSchema)!["properties"]
                        ?.AsObject(),
                    definition.Name + "."
                )
            );

    private static IEnumerable<string> Paths(JsonObject? properties, string prefix)
    {
        foreach (var (name, schema) in properties ?? [])
        {
            if (name == "constraint_name")
            {
                yield return prefix + name;
            }

            foreach (
                var nested in Paths(schema?["properties"]?.AsObject(), $"{prefix}{name}.")
                    .Concat(
                        Paths(schema?["items"]?["properties"]?.AsObject(), $"{prefix}{name}[].")
                    )
            )
            {
                yield return nested;
            }
        }
    }

    private static Factor Levels<T>(string name, string description)
        where T : struct, Enum =>
        new(
            name,
            [
                .. Enum.GetValues<T>()
                    .Select(value => new Level(value.ToString(), AxisMember.Of(value))),
            ],
            description
        );

    private static ErDiagram Diagram(ToolNameCase nameCase)
    {
        var diagram = ToolRoundTripRows.BaseDiagram();
        var (customer, order) = (diagram.Entities[0], diagram.Entities[1]);
        customer.Columns.Add(new Column { Name = "LastOrderId", DataType = "int" });
        diagram.Relationships =
        [
            Line(nameCase.First, customer, order, "CustomerId", "FK_First"),
            nameCase.Reversed
                ? Line(nameCase.Second, order, customer, "LastOrderId", "FK_Second")
                : Line(nameCase.Second, customer, order, "BillingCustomerId", "FK_Second"),
        ];

        return diagram;
    }

    private static Relationship Line(
        NamedLine line,
        Entity parent,
        Entity child,
        string childColumn,
        string ordinary
    ) =>
        new()
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type =
                line.Kind == NamedLineKind.ManyToMany
                    ? RelationshipType.ManyToMany
                    : RelationshipType.OneToMany,
            IsLogical = line.Kind == NamedLineKind.Logical,
            // 逆向きでも 1 本目の既定名にする（名前は図の全体で 1 つの集まりなので、向きが違っても重なる）
            ConstraintName = NameForms.Write(line.Form, "FK_Order_Customer", ordinary),
            ColumnPairs = line.Kind is NamedLineKind.ManyToMany or NamedLineKind.Pairless
                ? []
                :
                [
                    new RelationshipColumnPair(
                        parent.Columns.Single(column => column.Name == "Id").Id,
                        child.Columns.Single(column => column.Name == childColumn).Id
                    ),
                ],
        };
}
