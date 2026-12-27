using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// 分岐の軸の台帳の照合（<see cref="BranchAxisLedgerChecks"/> と、結び済みの判定役の照合 <see cref="BranchAxisLedgerGuardTests.BoundItemProblems"/>）
/// の自己検査：壊した項目を 1 つずつ渡すと名指しし、整った台帳を通す
/// </summary>
public sealed class BranchAxisLedgerChecksTests
{
    private const string Area = "area";
    private const string Reason = "この軸の水準は直した分岐の判定に入らない（自己検査）";

    private const string Slice = "区切り z";

    /// <summary>データの軸の水準（生成の表・総当たりの形・作らない理由）</summary>
    private static readonly IReadOnlyList<AxisLevel> DataLevels =
    [
        new("a", "水準 a", [LevelTarget.Generated("SyncPlan/ShapeRows", "F", "A")]),
        new("b", "水準 b", [LevelTarget.Fuzz("SyncPlan/Fuzz", "shape-b")]),
        new(
            "c",
            "水準 c",
            [],
            LevelReason.Pending(Slice, "後の区切りで生成器に足す水準（自己検査）")
        ),
    ];

    private static StandardAxisArea AreaWith(
        IReadOnlyList<AxisLevel>? dataLevels = null,
        IReadOnlyList<AxisLevel>? declLevels = null,
        IReadOnlyList<string>? targets = null
    ) =>
        new(
            Area,
            "自己検査の領域",
            [
                new(
                    "decl",
                    "方言の宣言",
                    "真と偽の方言で答えが変わるか",
                    declLevels ?? [],
                    RequiresDeclarationCheck: true,
                    LevelsFromTargets: true
                ),
                new("data", "データ", "行の値で答えが変わるか", dataLevels ?? DataLevels),
            ],
            targets ?? ["oracle", "mysql"]
        );

    private static readonly IReadOnlyList<StandardAxisArea> Areas = [AreaWith()];

    private static DeclarationCheck Check(bool reads = false, RowRef? witness = null) =>
        new("Caps.Flag", "真の方言と偽の方言で計画が変わる", reads, witness);

    private static LevelReason DeclarationPending() =>
        LevelReason.Pending(
            Slice,
            "宣言の値が見ていない式の性質を後の区切りで確かめる（自己検査）"
        );

    private static AxisAnswer Decl(params DeclarationCheck[] checks) =>
        AxisAnswer.Range("decl", checks.Length > 0 ? checks : [Check()]);

    private static RangeExclusion MysqlExcluded { get; } =
        new("mysql", LevelReason.Accepted("MySQL は前寄せの形を作らない（自己検査）"));

    private static IReadOnlyList<LevelInclusion> In(params string[] levels) =>
        [.. levels.Select(level => new LevelInclusion(level, []))];

    private static LevelExclusion Out(string level, LevelReason? reason = null) =>
        new(
            level,
            reason ?? LevelReason.Pending(Slice, "後の区切りで生成器に足す水準（自己検査）")
        );

    private static AxisAnswer DataCross(
        IReadOnlyList<LevelInclusion>? included = null,
        IReadOnlyList<LevelExclusion>? excluded = null
    ) => AxisAnswer.Cross("data", included ?? In("a", "b"), excluded ?? [Out("c")]);

    private static IReadOnlyList<AxisAnswer> Answers(params AxisAnswer[]? answers) =>
        answers is { Length: > 0 } ? answers : [Decl(), AxisAnswer.Irrelevant("data", Reason)];

    private static BranchAxisItem AnswerOnly(
        IReadOnlyList<string>? range = null,
        IReadOnlyList<AxisAnswer>? answers = null,
        IReadOnlyList<RangeExclusion>? exclusions = null
    ) =>
        new(
            "answer-only",
            "指摘",
            Area,
            BranchAxisStatus.AnswerOnly,
            null,
            null,
            "",
            answers ?? Answers(Decl(), DataCross()),
            null
        )
        {
            Range = range ?? ["oracle"],
            RangeExclusions = exclusions ?? [MysqlExcluded],
        };

    private static BranchBinding Binding(
        IReadOnlyList<AbsentTarget>? absent = null,
        IReadOnlyList<LevelRef>? levels = null
    ) =>
        new(
            "SyncPlan/ShapeRows",
            levels ?? [new("TypeChange", "DivergentEnds")],
            "cell-row",
            ["oracle"],
            "evidence",
            absent ?? []
        );

    private static PlannedBinding Plan() =>
        new("述語の生成の表（区切り a）", "列の型 × 値", "PostgreSQL の EF Core 版", "答えが違う");

    private static BranchAxisItem Fixed(
        string judge = "`SyncPlan/ShapeRows`",
        BranchBinding? binding = null,
        IReadOnlyList<AxisAnswer>? answers = null,
        string id = "item"
    ) =>
        new(
            id,
            "指摘",
            Area,
            BranchAxisStatus.BoundFixed,
            null,
            binding ?? Binding(),
            judge,
            answers ?? Answers(),
            null
        );

    private static BranchAxisItem Planned(
        BranchAxisStatus status = BranchAxisStatus.Planned,
        string? fixedIn = "区切り a",
        string judge = "C# の評価との一致"
    ) => new("planned", "指摘", Area, status, Plan(), null, judge, Answers(), fixedIn);

    /// <summary>構造の行（ラベル → 項目と、問題に含まれるべき断片。断片が null なら問題 0）</summary>
    private static readonly Dictionary<
        string,
        (IReadOnlyList<BranchAxisItem> Items, string? Expected)
    > StructureRows = new(StringComparer.Ordinal)
    {
        ["valid-fixed"] = ([Fixed()], null),
        ["valid-planned"] = ([Planned()], null),
        ["valid-bound-unfixed-without-judge"] = (
            [
                Fixed(judge: "") with
                {
                    Status = BranchAxisStatus.BoundUnfixed,
                    FixedIn = "区切り c",
                },
            ],
            null
        ),
        ["valid-absent-target-with-heading-basis"] = (
            [
                Fixed(
                    binding: Binding([
                        new(
                            "sqlite",
                            "SQLite は一意制約を名前で見分けないので作らない",
                            "tests/X/CLAUDE.md「形の行」"
                        ),
                    ])
                ),
            ],
            null
        ),
        ["fixed-without-judge"] = ([Fixed(judge: " ")], "修正済みの項目に判定役が無い"),
        ["planned-marked-fixed"] = (
            [Planned(BranchAxisStatus.BoundFixed, fixedIn: null)],
            "結び済みの結び（表・水準・指摘のセル・証拠）が無い"
        ),
        ["planned-with-binding"] = (
            [Planned() with { Binding = Binding() }],
            "予定の項目が結び済みの結びを持つ"
        ),
        ["planned-without-plan"] = ([Planned() with { Plan = null }], "予定の結び"),
        ["planned-without-stage"] = ([Planned(fixedIn: " ")], "直す区切りが無い"),
        ["fixed-with-stage"] = ([Fixed() with { FixedIn = "区切り a" }], "直す区切りを持つ"),
        ["missing-axis-answer"] = (
            [Fixed(answers: [AxisAnswer.Irrelevant("data", Reason)])],
            "標準の軸 decl（方言の宣言）に答えていない"
        ),
        ["unknown-axis-answer"] = (
            [Fixed(answers: [.. Answers(), AxisAnswer.Irrelevant("nope", Reason)])],
            "領域 area に無い軸 nope"
        ),
        ["duplicate-axis-answer"] = (
            [Fixed(answers: [.. Answers(), AxisAnswer.Irrelevant("data", Reason)])],
            "軸 data に 2 回答えている"
        ),
        ["vague-irrelevant-reason"] = (
            [Fixed(answers: [Decl(), AxisAnswer.Irrelevant("data", "TBD")])],
            "軸 data の関係ない理由が具体的でない"
        ),
        ["declaration-axis-without-check"] = (
            [Fixed(answers: [AxisAnswer.Range("decl"), AxisAnswer.Irrelevant("data", Reason)])],
            "水準の選び方の点検"
        ),
        // ---- 範囲の軸（結び済みは結びの水準が出る範囲と AbsentTargets、答えだけは Range と RangeExclusions から導く） ----
        ["range-axis-answer-on-bound-item"] = (
            [
                Fixed(
                    answers:
                    [
                        AxisAnswer.Cross("decl", In("oracle"), [], declarations: [Check()]),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            "範囲の軸の水準を項目に書いている"
        ),
        ["answer-only-range-exclusion-missing"] = (
            [AnswerOnly(exclusions: [])],
            "照らす範囲に入れない mysql の理由が無い"
        ),
        ["answer-only-range-exclusion-pending-without-slice"] = (
            [
                AnswerOnly(
                    exclusions:
                    [
                        new("mysql", LevelReason.Pending(" ", "後で範囲に入れる（自己検査）")),
                    ]
                ),
            ],
            "照らす範囲に入れない mysql の理由: Pending に後の区切りの名前が無い"
        ),
        ["answer-only-range-exclusion-vague"] = (
            [AnswerOnly(exclusions: [new("mysql", LevelReason.Accepted("TBD"))])],
            "照らす範囲に入れない mysql の理由: 理由が具体的でない"
        ),
        ["answer-only-range-exclusion-also-in-range"] = (
            [AnswerOnly(range: ["oracle", "mysql"])],
            "照らす範囲の mysql を入れないとも答えている"
        ),
        ["answer-only-range-exclusion-twice"] = (
            [AnswerOnly(exclusions: [MysqlExcluded, MysqlExcluded])],
            "照らす範囲に入れない mysql に 2 回答えている"
        ),
        ["answer-only-range-exclusion-bad-basis"] = (
            [AnswerOnly(exclusions: [MysqlExcluded with { Basis = "根拠なし" }])],
            "の形でない"
        ),
        ["answer-only-range-exclusion-with-basis"] = (
            [AnswerOnly(exclusions: [MysqlExcluded with { Basis = "Caps.Flag" }])],
            null
        ),
        ["range-exclusion-on-bound-item"] = (
            [Fixed() with { RangeExclusions = [MysqlExcluded] }],
            "結び済みは AbsentTargets に書く"
        ),
        // ---- 水準で答える交差（受け入れ 1） ----
        ["valid-crossing-levels"] = ([Fixed(answers: [Decl(), DataCross()])], null),
        ["crossing-level-unanswered"] = (
            [Fixed(answers: [Decl(), DataCross(In("a"))])],
            "水準 b（水準 b）を入れるとも入れないとも答えていない"
        ),
        ["crossing-level-both"] = (
            [Fixed(answers: [Decl(), DataCross(excluded: [Out("a"), Out("c")])])],
            "水準 a を入れるとも入れないとも答えている"
        ),
        ["crossing-unknown-level"] = (
            [Fixed(answers: [Decl(), DataCross(In("a", "b", "z"))])],
            "軸に無い水準 z に答えている"
        ),
        // 入れる水準が 0 の交差は、入れない水準のどれかが Pending のときだけ許す（後の区切りで水準を作る）
        ["crossing-without-included-with-pending"] = (
            [Fixed(answers: [Decl(), DataCross([], [Out("a"), Out("b"), Out("c")])])],
            null
        ),
        ["crossing-without-included-accepted-only"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(),
                        DataCross(
                            [],
                            [
                                Out("a", LevelReason.Accepted("分岐が読まない水準（自己検査）")),
                                Out("b", LevelReason.Accepted("分岐が読まない水準（自己検査）")),
                                Out("c", LevelReason.Accepted("分岐が読まない水準（自己検査）")),
                            ]
                        ),
                    ]
                ),
            ],
            "入れる水準が無い"
        ),
        ["crossing-with-free-text"] = (
            [Fixed(answers: [Decl(), DataCross() with { Reason = "自由文の水準" }])],
            "自由文の理由を持つ"
        ),
        ["exclusion-reason-empty"] = (
            [Fixed(answers: [Decl(), DataCross(excluded: [Out("c", LevelReason.Accepted(""))])])],
            "水準 c の入れない理由: 理由が具体的でない"
        ),
        ["exclusion-reason-vague"] = (
            [
                Fixed(
                    answers: [Decl(), DataCross(excluded: [Out("c", LevelReason.Accepted("TBD"))])]
                ),
            ],
            "水準 c の入れない理由: 理由が具体的でない"
        ),
        ["exclusion-pending-without-slice"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(),
                        DataCross(
                            excluded:
                            [
                                Out("c", LevelReason.Pending(" ", "後で生成器に足す（自己検査）")),
                            ]
                        ),
                    ]
                ),
            ],
            "Pending に後の区切りの名前が無い"
        ),
        ["irrelevant-with-levels"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(),
                        AxisAnswer.Irrelevant("data", Reason) with
                        {
                            Included = In("a"),
                        },
                    ]
                ),
            ],
            "関係ないと答えたのに水準"
        ),
        // ---- 判定役が読む宣言（受け入れ 7 の構造の側） ----
        ["declaration-reads-without-witness"] = (
            [Fixed(answers: [Decl(Check(reads: true)), AxisAnswer.Irrelevant("data", Reason)])],
            "実 DB の行か独立の写しの行を名指ししていない"
        ),
        ["declaration-reads-with-witness"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(
                            Check(reads: true, witness: new("SyncPlanExpectationRows", "realdb-x"))
                        ),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            null
        ),
        ["declaration-witness-without-reads"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(Check(witness: new("SyncPlanExpectationRows", "realdb-x"))),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            "読まないのに行を名指ししている"
        ),
        ["declaration-bad-member"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(new DeclarationCheck("宣言", "真と偽で変わる", false)),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            "「型.メンバー」の形でない"
        ),
        // ---- 宣言の点検の Pending（宣言の値が見ていない性質を後の区切りで確かめる） ----
        ["declaration-pending-valid"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(Check() with { Pendings = [DeclarationPending()] }),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            null
        ),
        ["declaration-pending-without-slice"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(
                            Check() with
                            {
                                Pendings =
                                [
                                    new(
                                        LevelReasonKind.Pending,
                                        "宣言の値が見ていない式の性質（自己検査）"
                                    ),
                                ],
                            }
                        ),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            "Caps.Flag の点検の Pending: Pending に後の区切りの名前が無い"
        ),
        ["declaration-pending-reason-empty"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(Check() with { Pendings = [LevelReason.Pending(Slice, " ")] }),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            "Caps.Flag の点検の Pending: 理由が具体的でない"
        ),
        ["declaration-pending-accepted"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(
                            Check() with
                            {
                                Pendings =
                                [
                                    LevelReason.Accepted(
                                        "宣言の値が見ていない式の性質は関係しない（自己検査）"
                                    ),
                                ],
                            }
                        ),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            "Caps.Flag の点検の Pending が Pending でない"
        ),
        // ---- 答えだけの項目（受け入れ 4） ----
        ["answer-only-valid"] = ([AnswerOnly()], null),
        ["answer-only-without-range"] = (
            [AnswerOnly(range: [])],
            "照らす範囲（方言・実装先）が無い"
        ),
        ["answer-only-range-outside-area"] = (
            [AnswerOnly(range: ["sqlserver"])],
            "照らす範囲の sqlserver は領域 area の範囲の名前でない"
        ),
        ["answer-only-crossing-unanswered"] = (
            [AnswerOnly(answers: [Decl(), DataCross(In("a"))])],
            "水準 b（水準 b）を入れるとも入れないとも答えていない"
        ),
        ["answer-only-irrelevant-without-reason"] = (
            [AnswerOnly(answers: [Decl(), AxisAnswer.Irrelevant("data", " ")])],
            "軸 data の関係ない理由が空"
        ),
        ["answer-only-with-judge"] = (
            [AnswerOnly() with { Judge = "`SyncPlan/ShapeRows`" }],
            "答えだけの項目が判定役を持つ"
        ),
        ["answer-only-with-binding"] = (
            [AnswerOnly() with { Binding = Binding() }],
            "答えだけの項目が結び"
        ),
        ["answer-only-with-fixed-in"] = (
            [AnswerOnly() with { FixedIn = "区切り a" }],
            "答えだけの項目が直す区切りを持つ"
        ),
        ["range-on-bound-item"] = (
            [Fixed() with { Range = ["oracle"] }],
            "照らす範囲を持てるのは答えだけの項目だけ"
        ),
        ["cell-target-outside-area"] = (
            [Fixed(binding: Binding() with { CellTargets = ["sqlserver"] })],
            "指摘のセルの範囲の sqlserver は領域 area の範囲の名前でない"
        ),
        ["unknown-area"] = ([Fixed() with { Area = "nope" }], "知らない領域 nope"),
        ["bad-id"] = ([Fixed(id: "Bad_Id")], "Id の形でない"),
        ["duplicate-id"] = ([Fixed(), Fixed()], "Id が重複している"),
        ["absent-target-bad-basis"] = (
            [
                Fixed(
                    binding: Binding([
                        new("sqlite", "SQLite は一意制約を名前で見分けない", "根拠なし"),
                    ])
                ),
            ],
            "の形でない"
        ),
        ["absent-target-in-cell"] = (
            [
                Fixed(
                    binding: Binding([
                        new("oracle", "Oracle は作らない形の理由（自己検査）", "Caps.Flag"),
                    ])
                ),
            ],
            "指摘のセルの範囲の oracle を水準が出ないと書いている"
        ),
        ["duplicate-factor"] = (
            [Fixed(binding: Binding(levels: [new("F", "A"), new("F", "B")]))],
            "入力の因子 F が 2 回ある"
        ),
        ["bad-table-part"] = (
            [Fixed(binding: Binding() with { TablePart = "shape rows" })],
            "台帳の部分の名前の形でない"
        ),
    };

    public static TheoryData<string> StructureLabels => [.. StructureRows.Keys];

    [Theory(DisplayName = "[台帳] 構造の検査は壊した項目を名指しし、整った台帳を通す")]
    [MemberData(nameof(StructureLabels))]
    public void Structure_ReportsBrokenItems(string label)
    {
        var (items, expected) = StructureRows[label];
        var problems = BranchAxisLedgerChecks.Problems(items, Areas);

        if (expected is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems
                .Should()
                .Contain(problem => problem.Contains(expected, StringComparison.Ordinal));
        }
    }

    /// <summary>軸の定義の行（ラベル → 領域の一覧と、問題に含まれるべき断片。断片が null なら問題 0。項目は交差させる答えの 1 つ）</summary>
    private static readonly Dictionary<string, (StandardAxisArea Area, string? Expected)> AreaRows =
        new(StringComparer.Ordinal)
        {
            ["valid-area"] = (AreaWith(), null),
            // 受け入れ 2 の後半：照らす先も作らない理由も無い水準
            ["level-without-target-or-reason"] = (
                AreaWith([.. DataLevels, new("d", "水準 d", [])]),
                "水準 d に照らす先も作らない理由も無い"
            ),
            // 受け入れ 6：軸に水準を 1 つ足すと、交差させると答えた項目がその水準に答えるまで赤
            ["new-level-forces-answer"] = (
                AreaWith([
                    .. DataLevels,
                    new("d", "水準 d", [LevelTarget.Fuzz("SyncPlan/Fuzz", "shape-d")]),
                ]),
                "水準 d（水準 d）を入れるとも入れないとも答えていない"
            ),
            ["level-with-target-and-reason"] = (
                AreaWith([
                    .. DataLevels,
                    new(
                        "d",
                        "水準 d",
                        [LevelTarget.Fuzz("SyncPlan/Fuzz", "shape-d")],
                        LevelReason.Accepted("製品の事実で作らない水準（自己検査）")
                    ),
                ]),
                "照らす先と作らない理由の両方を持つ"
            ),
            ["level-reason-pending-without-slice"] = (
                AreaWith([
                    .. DataLevels,
                    new(
                        "d",
                        "水準 d",
                        [],
                        LevelReason.Pending("", "後の区切りで足す水準（自己検査）")
                    ),
                ]),
                "水準 d の作らない理由: Pending に後の区切りの名前が無い"
            ),
            ["level-generated-target-without-level"] = (
                AreaWith([
                    .. DataLevels,
                    new(
                        "d",
                        "水準 d",
                        [new(LevelTargetKind.Generated, "SyncPlan/ShapeRows", "F", null)]
                    ),
                ]),
                "水準は生成の表の照らす先だけが持つ"
            ),
            ["duplicate-level"] = (
                AreaWith([.. DataLevels, DataLevels[0]]),
                "水準 a が重複している"
            ),
            ["range-axis-with-levels"] = (
                AreaWith(
                    declLevels: [new("x", "水準 x", [LevelTarget.Fuzz("SyncPlan/Fuzz", "shape-x")])]
                ),
                "範囲の軸が水準を書いている"
            ),
            ["area-without-targets"] = (
                AreaWith(targets: []),
                "範囲の名前（方言・実装先・転送）が無い"
            ),
        };

    public static TheoryData<string> AreaLabels => [.. AreaRows.Keys];

    [Theory(
        DisplayName = "[台帳] 軸の水準の定義の検査は壊した水準と、足した水準に答えていない項目を名指しする"
    )]
    [MemberData(nameof(AreaLabels))]
    public void Areas_ReportBrokenLevels(string label)
    {
        var (area, expected) = AreaRows[label];
        var problems = BranchAxisLedgerChecks.Problems(
            [Fixed(answers: [Decl(), DataCross()])],
            [area]
        );

        if (expected is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems
                .Should()
                .Contain(problem => problem.Contains(expected, StringComparison.Ordinal));
        }
    }

    [Fact(
        DisplayName = "[台帳] Pending の一覧は軸の定義の Pending と項目の入れない Pending を並べる"
    )]
    public void Pendings_ListDefinitionsAndAnswers()
    {
        var pendings = BranchAxisLedgerChecks.Pendings(
            [Fixed(answers: [Decl(), DataCross()]), Fixed(id: "other")],
            Areas
        );

        pendings
            .Select(pending => (pending.Item, pending.Axis, pending.Level, pending.Slice))
            .Should()
            .Equal((null, "data", "c", Slice), ("item", "data", "c", Slice));
    }

    /// <summary>自己検査の領域に、後から足した軸（未点検を許すかは引数）を足したもの</summary>
    private static StandardAxisArea AreaWithLateAxis(string? uncheckedIn) =>
        AreaWith() with
        {
            Axes =
            [
                .. AreaWith().Axes,
                new StandardAxis("late", "後の軸", "後から足した問いで答えが変わるか", DataLevels)
                {
                    UncheckedIn = uncheckedIn,
                },
            ],
        };

    [Fact(
        DisplayName = "[台帳] 未点検を許す軸だけが答えの無さを許し、Pending の一覧と写しの未点検の行に並べ、写しは両方向に照らして行を足さない"
    )]
    public void UncheckedAxis_ToleratesMissingAnswersOnlyThroughBaseline()
    {
        var late = AreaWithLateAxis(Slice);

        // 未点検を許す軸の答えの無さは構造の検査を通る
        BranchAxisLedgerChecks.Problems([Fixed()], [late]).Should().BeEmpty();

        // 未点検を許さない軸・区切りが空白の軸の答えの無さは赤
        BranchAxisLedgerChecks
            .Problems([Fixed()], [AreaWithLateAxis(null)])
            .Should()
            .Contain(problem =>
                problem.Contains("標準の軸 late（後の軸）に答えていない", StringComparison.Ordinal)
            );
        BranchAxisLedgerChecks
            .Problems([Fixed()], [AreaWithLateAxis(" ")])
            .Should()
            .Contain(problem => problem.Contains("UncheckedIn）が空", StringComparison.Ordinal))
            .And.Contain(problem =>
                problem.Contains("標準の軸 late（後の軸）に答えていない", StringComparison.Ordinal)
            );

        // 答えの無い（項目, 軸）は Pending の一覧に、水準の欄を未点検にして並ぶ
        BranchAxisLedgerChecks
            .Pendings([Fixed()], [late])
            .Where(pending => pending.Level == BranchAxisLedgerChecks.UncheckedLevel)
            .Select(pending => (pending.Item, pending.Axis, pending.Slice))
            .Should()
            .Equal(("item", "late", Slice));

        // 答えた項目は未点検に数えない
        var answered = Fixed(
            answers:
            [
                Decl(),
                AxisAnswer.Irrelevant("data", Reason),
                AxisAnswer.Irrelevant("late", Reason),
            ]
        );
        BranchAxisLedgerChecks.UncheckedAnswers([answered], [late]).Should().BeEmpty();

        // 写しの行は指紋の無い Id で、写しに無ければ赤・書き直しは足さない
        var claims = EvidenceScopes
            .UnscopedClaims([Fixed()], [late], [])
            .Where(claim => claim.Kind == ScopeClaimKinds.Unchecked)
            .ToList();
        claims.Select(claim => claim.Key).Should().Equal("unchecked/item/late");
        var missing = EvidenceScopes.CheckBaseline(
            claims,
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        );
        missing.Problems.Should().ContainSingle();
        missing.Kept.Values.SelectMany(lines => lines).Should().BeEmpty();

        // 答えた後に写しに残った未点検の行は赤で、書き直しで落ちる
        var stale = EvidenceScopes.CheckBaseline(
            [],
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                [ScopeClaimKinds.Unchecked] = ["unchecked/item/late"],
            }
        );
        stale
            .Problems.Should()
            .ContainSingle(problem =>
                problem.Contains("unchecked/item/late", StringComparison.Ordinal)
            );
        stale.Kept.Values.SelectMany(lines => lines).Should().BeEmpty();
    }

    [Fact(
        DisplayName = "[台帳] Pending の一覧は宣言の点検の Pending も、水準の欄を宣言のメンバーにして区切りの名前つきで並べる"
    )]
    public void Pendings_ListDeclarationCheckPendings()
    {
        var pendings = BranchAxisLedgerChecks.Pendings(
            [
                Fixed(
                    answers:
                    [
                        Decl(Check() with { Pendings = [DeclarationPending()] }),
                        AxisAnswer.Irrelevant("data", Reason),
                    ]
                ),
            ],
            Areas
        );

        pendings
            .Where(pending => pending.Item is not null)
            .Select(pending => (pending.Item, pending.Axis, pending.Level, pending.Slice))
            .Should()
            .Equal(("item", "decl", "Caps.Flag", Slice));
        pendings
            .Single(pending => pending.Item is not null)
            .Reason.Should()
            .Be(DeclarationPending().Reason);
    }

    [Fact(
        DisplayName = "[台帳] Pending の一覧は答えだけの項目の照らす範囲に入れない Pending も並べる"
    )]
    public void Pendings_ListRangeExclusionsOfAnswerOnlyItems()
    {
        var pendings = BranchAxisLedgerChecks.Pendings(
            [
                AnswerOnly(
                    exclusions:
                    [
                        new(
                            "mysql",
                            LevelReason.Pending(Slice, "後で範囲に入れる方言（自己検査）")
                        ),
                    ]
                ),
            ],
            Areas
        );

        pendings
            .Should()
            .Contain(pending =>
                pending.Item == "answer-only"
                && pending.Axis == "decl"
                && pending.Level == "mysql"
                && pending.Slice == Slice
            );
    }

    [Fact(
        DisplayName = "[台帳] 領域に範囲の名前を 1 つ足すと、答えだけの項目はその名前に入れない理由を書くまで赤"
    )]
    public void AreaTarget_ForcesAnswerOnlyExclusion()
    {
        BranchAxisLedgerChecks
            .Problems([AnswerOnly()], [AreaWith(targets: ["oracle", "mysql", "sqlite"])])
            .Should()
            .Contain(problem =>
                problem.Contains(
                    "照らす範囲に入れない sqlite の理由が無い",
                    StringComparison.Ordinal
                )
            );
        BranchAxisLedgerChecks.Problems([AnswerOnly()], Areas).Should().BeEmpty();
    }

    /// <summary>実在する作らない形の宣言の名前（自己検査）</summary>
    private const string KnownShape = "SampleGenerator/known-shape";

    /// <summary>作らない形の宣言の名前を持つ入れない理由</summary>
    private static LevelReason NamedAccepted(string id) =>
        LevelReason.Accepted("製品の事実で作らない形を名指す（自己検査）", id);

    /// <summary>
    /// 作らない形の名指しの行（ラベル → 項目・領域と、問題に含まれるべき断片。断片が null なら問題 0）。
    /// 名指しの置き場（項目の入れない水準・軸の水準の作らない理由・照らす範囲に入れない名前）ごとに、無い名前と在る名前を並べる
    /// </summary>
    private static readonly Dictionary<
        string,
        (
            IReadOnlyList<BranchAxisItem> Items,
            IReadOnlyList<StandardAxisArea> Areas,
            string? Expected
        )
    > NotGeneratedIdRows = new(StringComparer.Ordinal)
    {
        ["not-generated-id-exists"] = (
            [Fixed(answers: [Decl(), DataCross(excluded: [Out("c", NamedAccepted(KnownShape))])])],
            Areas,
            null
        ),
        ["not-generated-id-missing"] = (
            [
                Fixed(
                    answers:
                    [
                        Decl(),
                        DataCross(excluded: [Out("c", NamedAccepted("SampleGenerator/no-such"))]),
                    ]
                ),
            ],
            Areas,
            "item/data/c: 作らない形の宣言 SampleGenerator/no-such が無い"
        ),
        ["not-generated-id-level-missing"] = (
            [],
            [
                AreaWith(
                    dataLevels:
                    [
                        new("a", "水準 a", [], NamedAccepted("SampleGenerator/no-such-level")),
                    ]
                ),
            ],
            "area/data/a: 作らない形の宣言 SampleGenerator/no-such-level が無い"
        ),
        ["not-generated-id-range-missing"] = (
            [
                AnswerOnly(
                    exclusions: [new("mysql", NamedAccepted("SampleGenerator/no-such-range"))]
                ),
            ],
            Areas,
            "answer-only/range/mysql: 作らない形の宣言 SampleGenerator/no-such-range が無い"
        ),
    };

    public static TheoryData<string> NotGeneratedIdLabels => [.. NotGeneratedIdRows.Keys];

    [Theory(
        DisplayName = "[台帳] 作らない形の名指しの照合は、宣言に無い名前を置き場ごとに名指しし、在る名前を通す"
    )]
    [MemberData(nameof(NotGeneratedIdLabels))]
    public void NotGeneratedIds_ReportMissingDeclarations(string label)
    {
        var (items, areas, expected) = NotGeneratedIdRows[label];
        var problems = BranchAxisLedgerChecks.NotGeneratedIdProblems(
            items,
            areas,
            new HashSet<string>([KnownShape], StringComparer.Ordinal)
        );

        if (expected is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems.Should().Equal(expected);
        }
    }

    /// <summary>
    /// 照らす先の照合の出どころ（<c>SyncPlan/ShapeRows</c> を自分の側とするか、それ以外と空の名前を自分の側とするか）
    /// </summary>
    private static LevelTargetSources SplitSources(bool ownsShapeRows) =>
        new(
            new Dictionary<string, LedgerBoundTable>(StringComparer.Ordinal)
            {
                ["SyncPlan/ShapeRows"] = new(
                    new DimensionTable(
                        "E",
                        [new Factor("F", [new Level("A")]), new Factor("G", [new Level("B")])]
                    ),
                    ["oracle"],
                    (_, _) => true
                ),
            },
            new Dictionary<string, IReadOnlyDictionary<string, IReadOnlySet<string>>>(
                StringComparer.Ordinal
            ),
            source => (source == "SyncPlan/ShapeRows") == ownsShapeRows,
            shape => shape == "shape-b",
            (_, _) => true,
            "SyncPlan/Fuzz"
        );

    [Fact(
        DisplayName = "[台帳] 照らす先の照合は出どころの側の照らす先だけを照らし、両方の側にまたがる水準と照らす先の無い水準を受け持つ側で名指しする"
    )]
    public void LevelTargets_AreSplitBySourceBetweenAssemblies()
    {
        IReadOnlyList<string> ProblemsOf(BranchAxisItem item, bool ownsShapeRows) =>
            [
                .. BranchAxisLedgerChecks.LevelTargetProblems(
                    [item],
                    Areas,
                    SplitSources(ownsShapeRows)
                ),
            ];

        // 水準 a は生成の表（ShapeRows の側）、水準 b は総当たりの形（もう一方の側）。どちらの側も自分の照らす先だけを照らして通す
        var split = AnswerOnly();

        ProblemsOf(split, ownsShapeRows: true).Should().BeEmpty();
        ProblemsOf(split, ownsShapeRows: false).Should().BeEmpty();

        // 水準 a に総当たりの形を足すと照らす先が 2 つの側にまたがり、どちらの側も範囲の全部を照らせないので両方で名指しする
        var mixed = AnswerOnly(
            answers: Answers(
                Decl(),
                DataCross(
                    included:
                    [
                        new LevelInclusion("a", [LevelTarget.Fuzz("SyncPlan/Fuzz", "shape-b")]),
                    ],
                    excluded: [Out("b"), Out("c")]
                )
            )
        );

        ProblemsOf(mixed, ownsShapeRows: true).Should().ContainSingle(p => p.Contains("またがる"));
        ProblemsOf(mixed, ownsShapeRows: false).Should().ContainSingle(p => p.Contains("またがる"));

        // 照らす先の無い入れる水準は、空の名前を自分の側とする側（ShapeRows の側でない方）だけが名指しする
        var empty = AnswerOnly(
            answers: Answers(Decl(), DataCross(included: In("c"), excluded: [Out("a"), Out("b")]))
        );

        ProblemsOf(empty, ownsShapeRows: true).Should().BeEmpty();
        ProblemsOf(empty, ownsShapeRows: false)
            .Should()
            .ContainSingle(p => p.Contains("照らす先が無い"));

        // 生成の表の照らす先を持つ答えの交差の相手は、その表の側が照らす（次元表に無い相手を名指しする）
        var partner = AnswerOnly(
            answers: Answers(
                Decl(),
                AxisAnswer.Cross(
                    "data",
                    In("a"),
                    [Out("b"), Out("c")],
                    [new LevelRef("G", "missing")]
                )
            )
        );

        ProblemsOf(partner, ownsShapeRows: true)
            .Should()
            .Contain(p => p.Contains("交差の相手 G=missing"));
        ProblemsOf(partner, ownsShapeRows: false).Should().BeEmpty();
    }

    [Fact(DisplayName = "[台帳] 根拠の照合は実在しない根拠だけを名指しし、根拠の形を読み分ける")]
    public void Basis_ReportsMissingBasis()
    {
        var item = Fixed(
            binding: Binding([
                new(
                    "sqlite",
                    "SQLite は作らない形の理由（自己検査）",
                    "tests/QuickER.Tests/TestSupport/CLAUDE.md「影響の地図」"
                ),
                new(
                    "mysql",
                    "MySQL は作らない形の理由（自己検査）",
                    "tests/QuickER.Tests/TestSupport/CLAUDE.md「架空の見出し」"
                ),
            ])
        );
        var root = EngineRepository.Root();
        var problems = BranchAxisLedgerChecks.BasisProblems(
            [item],
            basis =>
            {
                var (path, heading, _, _) = BranchAxisLedgerChecks.ParseBasis(basis);
                return BranchAxisLedgerChecks.HeadingExists(root, path!, heading!);
            }
        );

        problems.Should().ContainSingle().Which.Should().Contain("架空の見出し");
        BranchAxisLedgerChecks
            .ParseBasis("SyncDialectCapabilities.TransactionalDdl")
            .Should()
            .Be(((string?)null, (string?)null, "SyncDialectCapabilities", "TransactionalDdl"));
    }

    /// <summary>判定役の行（ラベル → 項目と、問題に含まれるべき断片。断片が null なら問題 0）</summary>
    private static readonly Dictionary<string, (BranchAxisItem Item, string? Expected)> JudgeRows =
        new(StringComparer.Ordinal)
        {
            ["valid-map-name"] = (Fixed("`SyncPlan/ShapeRows`（静的な規則 M1）"), null),
            ["fictitious-map-name"] = (Fixed("`SyncPlan/NoSuchPart`"), "地図に無い名前"),
            ["fictitious-test-name"] = (
                Fixed("`NoSuchLedgerJudgeTests`"),
                "tests/ に無いテストの名前"
            ),
            ["no-name"] = (Fixed("静的な規則 M1"), "地図の名前もテストの名前も無い"),
            ["planned-text-judge-is-not-checked"] = (Planned(), null),
            ["unknown-table-part"] = (
                Fixed(binding: Binding() with { TablePart = "SyncPlan/NoSuchTable" }),
                "生成の表 SyncPlan/NoSuchTable が影響の地図の守りに無い"
            ),
        };

    public static TheoryData<string> JudgeLabels => [.. JudgeRows.Keys];

    [Theory(
        DisplayName = "[台帳] 結び済みの判定役と生成の表の照合は架空の名前を名指しし、予定の項目の文は照合しない"
    )]
    [MemberData(nameof(JudgeLabels))]
    public void Judges_ReportFictitiousNames(string label)
    {
        var (item, expected) = JudgeRows[label];
        var problems = BranchAxisLedgerGuardTests.BoundItemProblems(
            [item],
            NotGeneratedGuardTests.GuardChecker()
        );

        if (expected is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems
                .Should()
                .Contain(problem => problem.Contains(expected, StringComparison.Ordinal));
        }
    }

    /// <summary>自己検査の領域の範囲の全体（target × kind。mysql × y は成り立たない）</summary>
    private static readonly ScopeUniverse SampleUniverse = new(
        [
            new("target", "方言", ["oracle", "mysql"]) { Canonical = "SampleDialects" },
            new("kind", "種類", ["x", "y"]) { NoCanonicalReason = KindNoCanonicalReason },
        ],
        [
            new(
                ScopeBox.Of(("target", ["mysql"]), ("kind", ["y"])),
                "MySQL は種類 y を作らない（自己検査）"
            ),
        ]
    );

    private const string KindNoCanonicalReason =
        "自己検査の種類はこのテストの区分で、製品に列挙は無い";

    private static readonly IReadOnlyList<StandardAxisArea> ScopedAreas =
    [
        AreaWith() with
        {
            Universe = SampleUniverse,
        },
    ];

    /// <summary>種類の次元の正本の書き方だけを変えた領域</summary>
    private static IReadOnlyList<StandardAxisArea> AreasWithKind(
        string? canonical,
        string? noCanonicalReason
    ) =>
        [
            AreaWith() with
            {
                Universe = SampleUniverse with
                {
                    Dimensions =
                    [
                        SampleUniverse.Dimensions[0],
                        SampleUniverse.Dimensions[1] with
                        {
                            Canonical = canonical,
                            NoCanonicalReason = noCanonicalReason,
                        },
                    ],
                },
            },
        ];

    /// <summary>範囲の全体の成り立つ点を全部確かめた範囲</summary>
    private static EvidenceScope FullScope() =>
        EvidenceScope.All(
            ScopeBox.Of(("target", ["oracle", "mysql"]), ("kind", ["x"])),
            ScopeBox.Of(("target", ["oracle"]), ("kind", ["y"]))
        );

    /// <summary>oracle × y を覆わない箱にした範囲</summary>
    private static EvidenceScope PartialScope(LevelReason? gapReason = null) =>
        new(
            [ScopeBox.Of(("target", ["oracle", "mysql"]), ("kind", ["x"]))],
            [
                new(
                    ScopeBox.Of(("target", ["oracle"]), ("kind", ["y"])),
                    gapReason
                        ?? LevelReason.Pending(
                            Slice,
                            "oracle の種類 y は後の区切りで確かめる（自己検査）"
                        )
                ),
            ]
        );

    private static BranchAxisItem WithData(AxisAnswer data) => Fixed(answers: [Decl(), data]);

    private static NotGeneratedDeclaration ScopedDeclaration(
        NotGeneratedShape shape,
        string area = Area
    ) =>
        new("SampleGenerator", ["SyncPlan/Fuzz"], [shape])
        {
            Matrix = NotGeneratedMatrix.Outside("自己検査の生成器は行列のセルへ入力を渡さない"),
            Area = area,
        };

    private static NotGeneratedShape SampleShape(EvidenceScope? scope) =>
        NotGenerated.Accepted(
            "sample",
            "形の説明",
            "製品の事実で作らない形（自己検査）",
            NotGenerated.Unguarded
        ) with
        {
            Scope = scope,
        };

    /// <summary>
    /// 根拠の範囲の行（ラベル → 項目・領域・作らない形の宣言と、問題に含まれるべき断片。断片が null なら問題 0）
    /// </summary>
    private static readonly Dictionary<
        string,
        (
            IReadOnlyList<BranchAxisItem> Items,
            IReadOnlyList<StandardAxisArea> Areas,
            IReadOnlyList<NotGeneratedDeclaration> Declarations,
            string? Expected
        )
    > ScopeRows = new(StringComparer.Ordinal)
    {
        ["scope-irrelevant-covers"] = (
            [WithData(AxisAnswer.Irrelevant("data", Reason, FullScope()))],
            ScopedAreas,
            [],
            null
        ),
        ["scope-irrelevant-value-removed"] = (
            [
                WithData(
                    AxisAnswer.Irrelevant(
                        "data",
                        Reason,
                        EvidenceScope.All(
                            ScopeBox.Of(("target", ["oracle"]), ("kind", ["x"])),
                            ScopeBox.Of(("target", ["oracle"]), ("kind", ["y"]))
                        )
                    )
                ),
            ],
            ScopedAreas,
            [],
            "item/data: 範囲が target=mysql・kind=x を覆わない"
        ),
        ["scope-dimension-omitted"] = (
            [
                WithData(
                    AxisAnswer.Irrelevant(
                        "data",
                        Reason,
                        EvidenceScope.All(ScopeBox.Of(("target", ["oracle", "mysql"])))
                    )
                ),
            ],
            ScopedAreas,
            [],
            "次元 kind の値を列挙していない（省略で「全部」にしない）"
        ),
        ["scope-unknown-value"] = (
            [
                WithData(
                    AxisAnswer.Irrelevant(
                        "data",
                        Reason,
                        EvidenceScope.All(
                            ScopeBox.Of(("target", ["oracle", "sqlite"]), ("kind", ["x", "y"]))
                        )
                    )
                ),
            ],
            ScopedAreas,
            [],
            "次元 target に値 sqlite が無い"
        ),
        ["scope-impossible-point"] = (
            [
                WithData(
                    AxisAnswer.Irrelevant(
                        "data",
                        Reason,
                        EvidenceScope.All(
                            ScopeBox.Of(("target", ["oracle", "mysql"]), ("kind", ["x", "y"]))
                        )
                    )
                ),
            ],
            ScopedAreas,
            [],
            "成り立たない組の点 target=mysql・kind=y を含む"
        ),
        ["scope-irrelevant-with-gap"] = (
            [WithData(AxisAnswer.Irrelevant("data", Reason, PartialScope()))],
            ScopedAreas,
            [],
            "item/data: 関係ない答え・Accepted は覆わない箱を持てない"
        ),
        ["scope-within-without-gap"] = (
            [WithData(AxisAnswer.IrrelevantWithin("data", Reason, FullScope()))],
            ScopedAreas,
            [],
            "item/data: 部分だけ関係ない答え（IrrelevantWithin）に覆わない箱が無い"
        ),
        ["scope-within-without-scope"] = (
            [WithData(AxisAnswer.Irrelevant("data", Reason) with { Within = true })],
            ScopedAreas,
            [],
            "item/data: 部分だけ関係ない答え（IrrelevantWithin）に範囲が無い"
        ),
        ["scope-within-with-gap"] = (
            [WithData(AxisAnswer.IrrelevantWithin("data", Reason, PartialScope()))],
            ScopedAreas,
            [],
            null
        ),
        ["scope-gap-accepted"] = (
            [
                WithData(
                    AxisAnswer.IrrelevantWithin(
                        "data",
                        Reason,
                        PartialScope(LevelReason.Accepted("製品の事実で覆わない（自己検査）"))
                    )
                ),
            ],
            ScopedAreas,
            [],
            "の理由が Pending でない（覆わない箱は後の区切りで確かめる）"
        ),
        ["scope-overlap"] = (
            [
                WithData(
                    AxisAnswer.IrrelevantWithin(
                        "data",
                        Reason,
                        new(
                            [
                                ScopeBox.Of(("target", ["oracle", "mysql"]), ("kind", ["x"])),
                                ScopeBox.Of(("target", ["oracle"]), ("kind", ["y"])),
                            ],
                            PartialScope().Gaps
                        )
                    )
                ),
            ],
            ScopedAreas,
            [],
            "確かめた箱と覆わない箱が target=oracle・kind=y で重なる"
        ),
        ["scope-accepted-exclusion-with-gap"] = (
            [
                WithData(
                    DataCross(
                        excluded:
                        [
                            Out(
                                "c",
                                LevelReason
                                    .Accepted("製品の事実で関係しない（自己検査）")
                                    .Within(PartialScope())
                            ),
                        ]
                    )
                ),
            ],
            ScopedAreas,
            [],
            "item/data/c: 関係ない答え・Accepted は覆わない箱を持てない"
        ),
        ["scope-pending-exclusion-with-gap"] = (
            [
                WithData(
                    DataCross(
                        excluded:
                        [
                            Out(
                                "c",
                                LevelReason
                                    .Pending(Slice, "後の区切りで生成器に足す水準（自己検査）")
                                    .Within(PartialScope())
                            ),
                        ]
                    )
                ),
            ],
            ScopedAreas,
            [],
            null
        ),
        ["scope-crossing-answer"] = (
            [WithData(DataCross() with { Scope = FullScope() })],
            ScopedAreas,
            [],
            "item/data: 交差させる答えは範囲を持たない"
        ),
        ["scope-range-exclusion-covers"] = (
            [
                AnswerOnly(
                    exclusions:
                    [
                        new(
                            "mysql",
                            LevelReason
                                .Accepted("MySQL は前寄せの形を作らない（自己検査）")
                                .Within(FullScope())
                        ),
                    ]
                ),
            ],
            ScopedAreas,
            [],
            null
        ),
        ["universe-missing"] = (
            [WithData(AxisAnswer.Irrelevant("data", Reason, FullScope()))],
            Areas,
            [],
            "area: 範囲の全体（Universe）が無い"
        ),
        ["universe-dimension-canonical-and-reason"] = (
            [],
            AreasWithKind("SampleKinds", KindNoCanonicalReason),
            [],
            "area: 範囲の次元 kind は、値の正本（Canonical）と正本を持たない理由（NoCanonicalReason）のちょうど一方を書く"
        ),
        ["universe-dimension-neither"] = (
            [],
            AreasWithKind(null, null),
            [],
            "area: 範囲の次元 kind は、値の正本（Canonical）と正本を持たない理由（NoCanonicalReason）のちょうど一方を書く"
        ),
        ["universe-dimension-vague-reason"] = (
            [],
            AreasWithKind(null, "未定"),
            [],
            "area: 範囲の次元 kind の正本を持たない理由が具体的でない"
        ),
        ["universe-dimension-canonical-only"] = ([], AreasWithKind("SampleKinds", null), [], null),
        ["shape-area-missing"] = (
            [],
            ScopedAreas,
            [ScopedDeclaration(SampleShape(FullScope()), area: "no-such-area")],
            "作らない形の宣言 SampleGenerator の領域 no-such-area が台帳に無い"
        ),
        ["shape-accepted-with-gap"] = (
            [],
            ScopedAreas,
            [ScopedDeclaration(SampleShape(PartialScope()))],
            "SampleGenerator/sample: 関係ない答え・Accepted は覆わない箱を持てない"
        ),
        ["shape-accepted-covers"] = (
            [],
            ScopedAreas,
            [ScopedDeclaration(SampleShape(FullScope()))],
            null
        ),
    };

    public static TheoryData<string> ScopeLabels => [.. ScopeRows.Keys];

    [Theory(
        DisplayName = "[範囲] 根拠の範囲の照合は、箱の形・被覆・重なり・覆わない箱の持ち方・範囲の全体の欠けを名指しし、整った範囲を通す"
    )]
    [MemberData(nameof(ScopeLabels))]
    public void EvidenceScopes_ReportBrokenClaims(string label)
    {
        var (items, areas, declarations, expected) = ScopeRows[label];
        var problems = EvidenceScopes.ClaimProblems(items, areas, declarations);

        if (expected is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems
                .Should()
                .Contain(problem => problem.Contains(expected, StringComparison.Ordinal));
        }
    }

    [Fact(DisplayName = "[範囲] 覆わない箱は Pending の一覧に、範囲の箱を水準の欄にして並ぶ")]
    public void Pendings_ListScopeGaps() =>
        BranchAxisLedgerChecks
            .Pendings(
                [WithData(AxisAnswer.IrrelevantWithin("data", Reason, PartialScope()))],
                ScopedAreas
            )
            .Should()
            .ContainSingle(pending =>
                pending.Item == "item"
                && pending.Axis == "data"
                && pending.Level == "範囲 target={oracle} × kind={y}"
                && pending.Slice == Slice
            );

    [Fact(
        DisplayName = "[範囲] 範囲の要る主張の集め方は、範囲の無い Accepted と関係ない答えだけを数え、写しは両方向に照らして行を足さない"
    )]
    public void ScopeBaseline_ChecksBothWaysAndNeverAdds()
    {
        var item = WithData(AxisAnswer.Irrelevant("data", Reason));
        var unscopedShape = ScopedDeclaration(SampleShape(null));
        var claims = EvidenceScopes.UnscopedClaims([item], ScopedAreas, [unscopedShape]);
        var irrelevantKey = $"ledger/item/data#{EvidenceScopes.Fingerprint(Reason)}";
        var shapeKey =
            $"ng/SampleGenerator/sample#{EvidenceScopes.Fingerprint("製品の事実で作らない形（自己検査）")}";

        // 数えるもの：範囲の無い関係ない答え・領域を持つ宣言の範囲の無い Accepted の形
        claims.Select(claim => claim.Key).Should().Equal(irrelevantKey, shapeKey);

        // 数えないもの：範囲を書いた主張・部分だけ関係ない答え・Pending・範囲の無い Accepted を持たない領域の無い宣言
        EvidenceScopes
            .UnscopedClaims(
                [
                    WithData(AxisAnswer.Irrelevant("data", Reason, FullScope())),
                    WithData(AxisAnswer.IrrelevantWithin("data", Reason, PartialScope())),
                    WithData(DataCross()),
                    AnswerOnly(
                        exclusions:
                        [
                            new(
                                "mysql",
                                LevelReason
                                    .Accepted("MySQL は前寄せの形を作らない（自己検査）")
                                    .Within(FullScope())
                            ),
                        ]
                    ),
                ],
                ScopedAreas,
                [
                    ScopedDeclaration(SampleShape(FullScope())),
                    unscopedShape with
                    {
                        Area = null,
                        NoAreaReason = "自己検査の生成器は台帳の領域の軸で答える形でない入力を作る",
                    },
                ]
            )
            .Should()
            .BeEmpty();

        // 写しに当たる主張は通り、写しはそのまま残る
        var baseline = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [ScopeClaimKinds.Irrelevant] = [irrelevantKey],
            [ScopeClaimKinds.NotGenerated] = [shapeKey],
        };
        var ok = EvidenceScopes.CheckBaseline(claims, baseline);
        ok.Problems.Should().BeEmpty();
        EvidenceScopes
            .ParseBaseline(EvidenceScopes.RenderBaseline(ok.Kept))[ScopeClaimKinds.Irrelevant]
            .Should()
            .Equal(irrelevantKey);

        // 写しに無い主張（新しい主張）は赤で、書き直しは行を足さない
        var added = EvidenceScopes.CheckBaseline(
            claims,
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        );
        added.Problems.Should().HaveCount(2);
        added.Kept.Values.SelectMany(lines => lines).Should().BeEmpty();

        // 理由を 1 文字書き直した主張は指紋が変わって写しに当たらない
        var rewritten = EvidenceScopes.UnscopedClaims(
            [WithData(AxisAnswer.Irrelevant("data", Reason + "。"))],
            ScopedAreas,
            []
        );
        EvidenceScopes
            .CheckBaseline(rewritten, baseline)
            .Problems.Should()
            .Contain(problem => problem.Contains("が写しに無い", StringComparison.Ordinal))
            .And.Contain(problem =>
                problem.Contains(
                    $"写しの行 {irrelevantKey} に当たる範囲の無い主張が無い",
                    StringComparison.Ordinal
                )
            );

        // 写しに手で足した行・知らない種類は赤で、書き直しで落ちる
        var forged = EvidenceScopes.CheckBaseline(
            claims,
            new Dictionary<string, IReadOnlyList<string>>(baseline, StringComparer.Ordinal)
            {
                [ScopeClaimKinds.Irrelevant] = [irrelevantKey, "ledger/ghost/data#00000000"],
                ["unknown-kind"] = ["x#00000000"],
            }
        );
        forged
            .Problems.Should()
            .Contain(problem =>
                problem.Contains("写しの行 ledger/ghost/data#00000000", StringComparison.Ordinal)
            )
            .And.Contain(problem =>
                problem.Contains("知らない種類 unknown-kind", StringComparison.Ordinal)
            );
        forged.Kept[ScopeClaimKinds.Irrelevant].Should().Equal(irrelevantKey);
        forged.Kept.Should().NotContainKey("unknown-kind");
    }

    /// <summary>自己検査で流したことにする行</summary>
    private static readonly RowRef RanRow = new("Rows", "ran");

    /// <summary>証拠の点検の行（答え・証拠を求める領域か・写しに要る主張の行・証拠の問題）</summary>
    private static readonly Dictionary<
        string,
        (AxisAnswer Data, bool Requires, string? Claim, string? Problem)
    > EvidenceRows = new(StringComparer.Ordinal)
    {
        ["evidence-irrelevant-missing"] = (
            AxisAnswer.Irrelevant("data", Reason, FullScope()),
            true,
            "ledger/item/data",
            null
        ),
        ["evidence-irrelevant-written"] = (
            AxisAnswer.Irrelevant("data", Reason, FullScope()).ProvedBy(RanRow),
            true,
            null,
            null
        ),
        ["evidence-within-missing"] = (
            AxisAnswer.IrrelevantWithin("data", Reason, PartialScope()),
            true,
            "ledger/item/data",
            null
        ),
        ["evidence-accepted-level-missing"] = (
            DataCross(excluded: [Out("c", AcceptedLevel())]),
            true,
            "ledger/item/data/c",
            null
        ),
        ["evidence-accepted-level-written"] = (
            DataCross(excluded: [Out("c", AcceptedLevel().ProvedBy(RanRow))]),
            true,
            null,
            null
        ),
        ["evidence-pending-level"] = (DataCross(), true, null, null),
        ["evidence-area-does-not-require"] = (
            AxisAnswer.Irrelevant("data", Reason, FullScope()),
            false,
            null,
            null
        ),
        ["evidence-on-crossing-answer"] = (
            DataCross().ProvedBy(RanRow),
            true,
            null,
            "item/data: 交差させる答えは証拠を持たない"
        ),
        ["evidence-on-pending"] = (
            DataCross(
                excluded:
                [
                    Out(
                        "c",
                        LevelReason
                            .Pending(Slice, "後の区切りで生成器に足す水準（自己検査）")
                            .ProvedBy(RanRow)
                    ),
                ]
            ),
            true,
            null,
            "item/data/c: Pending は証拠を持たない"
        ),
        ["evidence-duplicate"] = (
            AxisAnswer.Irrelevant("data", Reason, FullScope()).ProvedBy(RanRow, RanRow),
            true,
            null,
            "が重複している"
        ),
        ["evidence-unknown-row"] = (
            AxisAnswer.Irrelevant("data", Reason, FullScope()).ProvedBy(new RowRef("Rows", "gone")),
            true,
            null,
            "流した行に無い"
        ),
    };

    /// <summary>範囲を書いた Accepted の入れない理由（証拠なし）</summary>
    private static LevelReason AcceptedLevel() =>
        LevelReason.Accepted("製品の事実で関係しない（自己検査）").Within(FullScope());

    public static TheoryData<string> EvidenceLabels => [.. EvidenceRows.Keys];

    [Theory(
        DisplayName = "[証拠] 証拠を求める領域の否定の答えは証拠か写しの行を要し、書いた証拠は流した行を名指す"
    )]
    [MemberData(nameof(EvidenceLabels))]
    public void ClaimEvidence_ReportsMissingAndBrokenEvidence(string label)
    {
        var (data, requires, claim, problem) = EvidenceRows[label];
        IReadOnlyList<BranchAxisItem> items = [WithData(data)];
        IReadOnlyList<StandardAxisArea> areas =
        [
            ScopedAreas[0] with
            {
                RequiresEvidence = requires,
            },
        ];
        var claims = EvidenceScopes
            .UnscopedClaims(items, areas, [])
            .Where(found => found.Kind == ScopeClaimKinds.Unevidenced)
            .ToList();
        var problems = ClaimEvidence
            .Problems(
                items,
                evidence => evidence == RanRow ? null : $"証拠 {evidence} は流した行に無い"
            )
            .ToList();

        // 証拠の無い答えは、写しに無ければ赤になり、書き直しは行を足さない
        claims
            .Select(found => found.Key.Split('#')[0])
            .Should()
            .Equal(claim is null ? [] : new[] { claim });
        var added = EvidenceScopes.CheckBaseline(
            claims,
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        );
        added.Problems.Should().HaveCount(claims.Count);
        added.Kept.Values.SelectMany(lines => lines).Should().BeEmpty();

        if (problem is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems.Should().ContainSingle().Which.Should().Contain(problem);
        }
    }

    private static BranchAxisCandidate Candidate(
        string id = "candidate",
        string commit = "0123abc",
        string area = Area,
        string branch = "同じ判定の否定の腕を、まだ値の束縛の表で流していない（自己検査）",
        string finding = "候補の指摘 9"
    ) => new(id, commit, area, branch, finding);

    /// <summary>候補の行（ラベル → 候補と、問題に含まれるべき断片。断片が null なら問題 0。項目は指摘「指摘」の結び済みの 1 つ）</summary>
    private static readonly Dictionary<
        string,
        (IReadOnlyList<BranchAxisCandidate> Candidates, string? Expected)
    > CandidateRows = new(StringComparer.Ordinal)
    {
        ["candidate-valid"] = (
            [Candidate(), Candidate(id: "other", finding: "候補の指摘 10")],
            null
        ),
        ["candidate-bad-id"] = ([Candidate(id: "Bad Id")], "候補の Id の形でない Bad Id"),
        ["candidate-duplicate"] = (
            [Candidate(), Candidate(finding: "候補の指摘 10")],
            "候補 candidate が重複している"
        ),
        ["candidate-bad-commit"] = ([Candidate(commit: "HEAD~1")], "コミットの形でない HEAD~1"),
        ["candidate-unknown-area"] = (
            [Candidate(area: "no-such-area")],
            "領域 no-such-area が無い"
        ),
        ["candidate-vague-branch"] = (
            [Candidate(branch: "あとで")],
            "隣の枝の文が空か具体的でない"
        ),
        ["candidate-empty-finding"] = ([Candidate(finding: " ")], "きっかけの指摘が空"),
        ["candidate-overlaps-item"] = (
            [Candidate(finding: "指摘")],
            "候補 candidate の指摘 指摘 が項目 item にもある"
        ),
    };

    public static TheoryData<string> CandidateLabels => [.. CandidateRows.Keys];

    [Theory(
        DisplayName = "[台帳] 候補の検査は壊した候補と項目と重なる候補を名指しし、整った候補を通す"
    )]
    [MemberData(nameof(CandidateLabels))]
    public void Candidates_ReportBrokenCandidates(string label)
    {
        var (candidates, expected) = CandidateRows[label];
        var problems = BranchAxisLedgerChecks.CandidateProblems(candidates, [Fixed()], Areas);

        if (expected is null)
        {
            problems.Should().BeEmpty();
        }
        else
        {
            problems
                .Should()
                .Contain(problem => problem.Contains(expected, StringComparison.Ordinal));
        }
    }
}
