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
}
