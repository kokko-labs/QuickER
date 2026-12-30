using System.Reflection;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.Integration.Dialects.SyncPlanFuzz;
using QuickER.Tests.Integration.GeneratedRuntime;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>
/// 分岐の軸の台帳（<see cref="BranchAxisLedgerEntries"/>）の Integration 側の照合（DB なし）：構造・標準の軸への答え・根拠の実在と、
/// 結び済みの項目の生成の表への結び（部分・水準・指摘のセル・証拠の名前・水準が出る方言）
/// </summary>
/// <remarks>
/// 判定役の実在と影響の地図の名前は QuickER.Tests の <c>BranchAxisLedgerGuardTests</c> が見る（CLAUDE.md の照合の関数がそこにだけある）。
/// 形の行の証拠そのもの（指摘のセルが流れて分岐に入ったか）は、能力の組の網の方言の派生が決定的な行の結果に掛ける
/// （<see cref="SyncPlanBranchEvidence.NetProblems"/>）。
/// </remarks>
public sealed class BranchAxisLedgerTests
{
    /// <summary>結べる生成の表（台帳の部分の名前 → 次元表・必ず含む行・方言ごとの水準の出方・方言の一覧・証拠の名前）</summary>
    private static IReadOnlyDictionary<string, BoundTable> BoundTables { get; } =
        new Dictionary<string, BoundTable>(StringComparer.Ordinal)
        {
            [SyncPlanBranchEvidence.TablePart] = new(
                SyncPlanShapeRows.Table,
                [.. SyncPlanShapeRows.RequiredRows.Select(row => row.Id)],
                DialectNames.All,
                SyncPlanShapeRows.CreatesLevels,
                SyncPlanBranchEvidence.ByName.Keys.ToHashSet(StringComparer.Ordinal)
            ),
            // 値の束縛の生成の表（実装先は RuntimeTarget の名前。証拠の判定は生成の表の側の TranslatorParityBindingEvidence）
            [TranslatorParityBindingRows.TablePart] = new(
                TranslatorParityBindingRows.Table,
                [.. TranslatorParityBindingRows.RequiredRows.Select(row => row.Id)],
                TranslatorParityBindingRows.Targets,
                TranslatorParityBindingRows.CreatesLevels,
                TranslatorParityBindingEvidence.ByName.Keys.ToHashSet(StringComparer.Ordinal)
            ),
        };

    [Fact(DisplayName = "[台帳] 台帳と標準の軸の一覧は整い、根拠は実在する")]
    public void Ledger_IsWellFormed()
    {
        var items = BranchAxisLedgerEntries.Items;
        var problems = BranchAxisLedgerChecks
            .Problems(items, BranchAxisLedgerEntries.Areas)
            .Concat(BranchAxisLedgerChecks.BasisProblems(items, BasisExists))
            .ToList();

        NotGeneratedGuard.Verify("分岐の軸の台帳が整っていない", problems);
    }

    [Fact(DisplayName = "[台帳] 領域の範囲の名前は製品の名前（方言・実装先）と一致する")]
    public void AreaTargets_MatchProductNames()
    {
        var expected = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [BranchAxisLedgerEntries.SyncPlan] = DialectNames.All,
            [BranchAxisLedgerEntries.ValueBinding] = Enum.GetNames<RuntimeTarget>(),
            [BranchAxisLedgerEntries.SyncEngine] = Enum.GetNames<SyncModelTransport>(),
            [BranchAxisLedgerEntries.SqliteJudgment] = [DialectNames.Sqlite],
            [BranchAxisLedgerEntries.EfCore] = EfCoreTargetNames,
            [BranchAxisLedgerEntries.OpenApi] = [nameof(RuntimeTarget.Remote)],
            [BranchAxisLedgerEntries.Navigation] = Enum.GetNames<RuntimeTarget>(),
            [BranchAxisLedgerEntries.RawSql] = RawSqlTargetNames,
            // EditModel は実装先に依らないので製品の列挙は無く、領域の名前の定数 1 つだけを持つことを照らす
            [BranchAxisLedgerEntries.EditModel] = [BranchAxisLedgerEntries.EditModelTarget],
            [BranchAxisLedgerEntries.DiagramMerge] = DialectNames.All,
            [BranchAxisLedgerEntries.BlankName] = DialectNames.All,
            // ホストの名前と、総当たりの因子との一致は QuickER.Tests の BranchAxisLedgerGuardTests が照らす
            [BranchAxisLedgerEntries.ToolLineName] = BranchAxisLedgerEntries.ToolHostTargets,
            [BranchAxisLedgerEntries.ExcelEdit] = [BranchAxisLedgerEntries.ExcelEditTarget],
        };
        var problems = BranchAxisLedgerEntries
            .Areas.Where(area =>
                !expected.TryGetValue(area.Id, out var names)
                || !names
                    .Order(StringComparer.Ordinal)
                    .SequenceEqual(
                        area.Targets.Order(StringComparer.Ordinal),
                        StringComparer.Ordinal
                    )
            )
            .Select(area =>
                $"領域 {area.Id} の範囲の名前 {string.Join(", ", area.Targets)} が製品の名前と一致しない"
            )
            .ToList();

        NotGeneratedGuard.Verify("領域の範囲の名前が製品と合わない", problems);
    }

    /// <summary>範囲の全体の次元が名指す正本の名前 → 製品の値</summary>
    private static readonly Dictionary<string, IReadOnlyList<string>> ScopeCanonicals = new(
        StringComparer.Ordinal
    )
    {
        ["RuntimeTarget"] = Enum.GetNames<RuntimeTarget>(),
        ["SyncModelTransport"] = Enum.GetNames<SyncModelTransport>(),
        ["DialectNames.All"] = DialectNames.All,
        ["RuntimeTarget.EfCore"] = EfCoreTargetNames,
        ["RuntimeTarget.RawSql"] = RawSqlTargetNames,
    };

    /// <summary>生 SQL の口を持つ実装先の名前（機能 × 実装先の行列で <c>RawSqlBinding</c> を担当する実装先）</summary>
    private static string[] RawSqlTargetNames =>
        [
            .. typeof(BranchAxisLedgerTests)
                .Assembly.GetTypes()
                .SelectMany(type => type.GetCustomAttributes<RuntimeCellAttribute>(false))
                .Where(cell => cell.Feature == RuntimeFeatures.RawSqlBinding)
                .Select(cell => cell.Target.ToString())
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>実装先の正本のうち EF Core 版のもの（RuntimeTargets の性質から引く）</summary>
    private static string[] EfCoreTargetNames =>
        [
            .. RuntimeTargets
                .All.Where(info => info.Engine == RuntimeEngineKind.EfCore)
                .Select(info => info.Target.ToString()),
        ];

    /// <summary>範囲の全体の次元のうち正本を名指すものは、正本と同じ値の集合を持ち、知っている正本はどれもどこかの次元が名指す</summary>
    /// <remarks>
    /// <para>
    /// 正本に値を足して範囲の全体を書き直し忘れると、新しい値を確かめていない否定の主張が全体を覆うとして通る。正本を持たない次元は
    /// 次元の宣言に理由を書く（<see cref="ScopeDimension.NoCanonicalReason"/>。形は <see cref="EvidenceScopes.UniverseProblems"/> が照らす）。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "[範囲] 範囲の全体の次元が名指す正本（実装先・転送・方言）は製品の値と同じ集合で、知っている正本はどれも名指される"
    )]
    public void ScopeUniverses_MatchProductNames()
    {
        var problems = new List<string>();
        var named = new HashSet<string>(StringComparer.Ordinal);

        foreach (var area in BranchAxisLedgerEntries.Areas)
        {
            foreach (var dimension in area.Universe?.Dimensions ?? [])
            {
                if (string.IsNullOrWhiteSpace(dimension.Canonical))
                {
                    continue;
                }

                named.Add(dimension.Canonical);

                if (!ScopeCanonicals.TryGetValue(dimension.Canonical, out var values))
                {
                    problems.Add(
                        $"領域 {area.Id} の範囲の次元 {dimension.Id} が知らない正本 {dimension.Canonical} を名指す（このテストの正本の表に足す）"
                    );
                    continue;
                }

                var missing = values.Except(dimension.Values, StringComparer.Ordinal).ToList();
                var extra = dimension.Values.Except(values, StringComparer.Ordinal).ToList();

                if (missing.Count > 0 || extra.Count > 0)
                {
                    problems.Add(
                        $"領域 {area.Id} の範囲の次元 {dimension.Id} の値が正本 {dimension.Canonical} と一致しない（範囲に無い：{string.Join(", ", missing)}／正本に無い：{string.Join(", ", extra)}）"
                    );
                }
            }
        }

        problems.AddRange(
            ScopeCanonicals
                .Keys.Where(canonical => !named.Contains(canonical))
                .Select(canonical =>
                    $"正本 {canonical} を名指す範囲の次元が無い（次元の Canonical に書くか、表から消す）"
                )
        );

        NotGeneratedGuard.Verify("範囲の全体の次元が正本と合わない", problems);
    }

    [Fact(
        DisplayName = "[台帳] 軸の水準の照らす先は実在し、入れる水準は範囲で作られ・流れ、判定役が読む宣言は実 DB の行か独立の写しの行で照らす（Pending の一覧を書く）"
    )]
    public void IncludedLevels_AreCreatedOnRange()
    {
        var output = TestContext.Current.TestOutputHelper;
        var pendings = BranchAxisLedgerChecks.Pendings(
            BranchAxisLedgerEntries.Items,
            BranchAxisLedgerEntries.Areas
        );
        output?.WriteLine($"軸の水準の Pending {pendings.Count} 件");

        foreach (var pending in pendings)
        {
            output?.WriteLine($"  {pending}");
        }

        var problems = LevelTargetProblems(
                BranchAxisLedgerEntries.Items,
                BranchAxisLedgerEntries.Areas
            )
            .ToList();

        NotGeneratedGuard.Verify("分岐の軸の台帳の水準が照らす先と合わない", problems);
    }

    /// <summary>照らす先の照合の自己検査の行（ラベル → 項目の作り方と、問題に含まれるべき断片。断片が null なら問題 0）</summary>
    private static Dictionary<
        string,
        (
            Func<IReadOnlyList<LevelTarget>, BranchAxisItem> Item,
            LevelTarget[] Targets,
            string? Expected
        )
    > TargetRows =>
        new(StringComparer.Ordinal)
        {
            ["generated-created-on-cell"] = (
                targets => SelfCheckItem(),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEnds"
                    ),
                ],
                null
            ),
            // 受け入れ 2 (a)：4PE2 の形（MySQL では作るが Oracle の指摘のセルでは作らない水準を入れる）
            ["generated-not-created-on-cell"] = (
                targets => SelfCheckItem(),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEndsStringLengthLatin1"
                    ),
                ],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            ["generated-level-not-in-table"] = (
                targets => SelfCheckItem(),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "NoSuchLevel"
                    ),
                ],
                "の水準が次元表に無い"
            ),
            ["generated-table-not-bound"] = (
                targets => SelfCheckItem(),
                [LevelTarget.Generated("SyncPlan/NoSuchTable", "TypeChange", "DivergentEnds")],
                "は台帳に結べる表でない"
            ),
            // 受け入れ 2 (b)：総当たりの形が実在しない・セルの方言で作らない
            ["fuzz-shape-missing"] = (
                targets => SelfCheckItem(),
                [LevelTarget.Fuzz(BranchAxisLedgerEntries.FuzzPart, "no-such-shape")],
                $"の形が {nameof(FuzzShape)} に無い"
            ),
            ["fuzz-shape-not-on-cell"] = (
                targets => SelfCheckItem(),
                [LevelTarget.Fuzz(BranchAxisLedgerEntries.FuzzPart, FuzzShape.OtherSchemaSameName)],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            ["fuzz-shape-on-cell"] = (
                targets => SelfCheckItem(),
                [LevelTarget.Fuzz(BranchAxisLedgerEntries.FuzzPart, FuzzShape.SelfReference)],
                null
            ),
            // 受け入れ 2 (c)・3：行が実在しない・セルの方言で流れない
            ["row-missing"] = (
                targets => SelfCheckItem(),
                [LevelTarget.Row(BranchAxisLedgerEntries.ExpectationRows, "no-such-row")],
                "の行が表に無い"
            ),
            ["row-not-on-cell"] = (
                targets => SelfCheckItem(),
                [
                    LevelTarget.Row(
                        BranchAxisLedgerEntries.ExpectationRows,
                        SqliteOnlyExpectationRow
                    ),
                ],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            ["row-table-not-registered"] = (
                targets => SelfCheckItem(),
                [LevelTarget.Row("NoSuchRows", "x")],
                "は照らす先に使える決まった形の行の表でない"
            ),
            ["included-level-without-target"] = (
                targets => SelfCheckItem(),
                [],
                "を入れると答えたのに照らす先が無い"
            ),
            // 項目の側で足した照らす先（決めること 5b）で通る
            ["extra-target-on-item"] = (
                targets =>
                    SelfCheckItem(
                        extra:
                        [
                            LevelTarget.Generated(
                                SyncPlanBranchEvidence.TablePart,
                                "TypeChange",
                                "DivergentEnds"
                            ),
                        ]
                    ),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEndsStringLengthLatin1"
                    ),
                ],
                null
            ),
            // 答えだけの項目は照らす範囲で照らす（受け入れ 4 の後半）
            ["answer-only-range-not-created"] = (
                targets => SelfCheckItem(answerOnly: true),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEndsStringLengthLatin1"
                    ),
                ],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            ["with-not-in-any-table"] = (
                targets => SelfCheckItem(with: [new("NoSuchFactor", "x")]),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEnds"
                    ),
                ],
                "交差の相手 NoSuchFactor=x がどの生成の表の次元表にも無い"
            ),
            // 交差の相手を足すと、その組を作らない方言で赤（緩い定義でも相手は組に入る）
            ["with-partner-not-created-on-cell"] = (
                targets => SelfCheckItem(with: [new("UniqueMultiplicity", "2")]),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "ExplicitOp",
                        "DropUnique"
                    ),
                ],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            // 交差の相手を名指しした答えは、総当たりの形・決まった形の行だけでは通らない（4PE2 の形を実データで赤にする規則）
            ["with-partner-fuzz-only"] = (
                targets => SelfCheckItem(with: [new("ReferencingFks", "1")]),
                [LevelTarget.Fuzz(BranchAxisLedgerEntries.FuzzPart, FuzzShape.SelfReference)],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            ["with-partner-not-in-target-table"] = (
                targets => SelfCheckItem(with: [new("ColumnType", "date")]),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEnds"
                    ),
                ],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            ["with-partner-row-only"] = (
                targets => SelfCheckItem(with: [new("ReferencingFks", "1")]),
                [LevelTarget.Row(BranchAxisLedgerEntries.ExpectationRows, OracleExpectationRow)],
                "を範囲の oracle で作る・流す照らす先が無い"
            ),
            ["with-partner-created-on-cell"] = (
                targets => SelfCheckItem(with: [new("UniqueMultiplicity", "1")]),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "ExplicitOp",
                        "DropUnique"
                    ),
                ],
                null
            ),
            // 受け入れ 7 の後半：判定役が読む宣言の行は実 DB の行か独立の写しの行
            ["witness-real-row"] = (
                targets =>
                    SelfCheckItem(
                        witness: new(
                            BranchAxisLedgerEntries.ShapeRequiredRows,
                            "ah-move-first-divergent-ends"
                        )
                    ),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEnds"
                    ),
                ],
                null
            ),
            ["witness-not-real"] = (
                targets =>
                    SelfCheckItem(
                        witness: new(BranchAxisLedgerEntries.ExpectationRows, NetOnlyExpectationRow)
                    ),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEnds"
                    ),
                ],
                "が無いか、実 DB の行でない"
            ),
            ["witness-table-not-allowed"] = (
                targets =>
                    SelfCheckItem(
                        witness: new(BranchAxisLedgerEntries.PredicateRows, "binary-equals-value")
                    ),
                [
                    LevelTarget.Generated(
                        SyncPlanBranchEvidence.TablePart,
                        "TypeChange",
                        "DivergentEnds"
                    ),
                ],
                "実 DB の行か独立の写しの行として認める表でない"
            ),
        };

    /// <summary>実方言 SQLite だけで流れる期待の行（照らす先 (c) の範囲の自己検査）</summary>
    private static string SqliteOnlyExpectationRow =>
        RowTables[BranchAxisLedgerEntries.ExpectationRows]
            .First(pair => pair.Value.SetEquals([DialectNames.Sqlite]))
            .Key;

    /// <summary>実方言 Oracle で流れる期待の行（交差の相手の自己検査）</summary>
    private static string OracleExpectationRow =>
        RowTables[BranchAxisLedgerEntries.ExpectationRows]
            .First(pair => pair.Value.Contains(DialectNames.Oracle))
            .Key;

    /// <summary>実 DB の段を持たない期待の行（判定役の独立の行の自己検査）</summary>
    private static string NetOnlyExpectationRow =>
        SyncPlanExpectationRows.Table.First(row => row.Input.Real is null).Id;

    /// <summary>自己検査の項目：形の行の ah-move-first のセル（Oracle）に結び、自己検査の領域の軸 x の水準 l を入れる</summary>
    private static BranchAxisItem SelfCheckItem(
        IReadOnlyList<LevelTarget>? extra = null,
        IReadOnlyList<LevelRef>? with = null,
        bool answerOnly = false,
        RowRef? witness = null
    )
    {
        var item = new BranchAxisItem(
            "self-check",
            "自己検査の項目",
            "self",
            answerOnly ? BranchAxisStatus.AnswerOnly : BranchAxisStatus.BoundFixed,
            null,
            answerOnly
                ? null
                : new BranchBinding(
                    SyncPlanBranchEvidence.TablePart,
                    [new("TypeChange", "DivergentEnds")],
                    "ah-move-first-divergent-ends",
                    [DialectNames.Oracle],
                    "moved-first-plan",
                    []
                ),
            answerOnly ? "" : "`SyncPlan/ShapeRows`",
            [
                AxisAnswer.Cross("x", [new("l", extra ?? [])], [], with),
                witness is null
                    ? AxisAnswer.Range("d")
                    : AxisAnswer.Range(
                        "d",
                        new DeclarationCheck("Caps.Flag", "真と偽で変わる", true, witness)
                    ),
            ],
            null
        )
        {
            Range = answerOnly ? [DialectNames.Oracle] : [],
        };

        return item;
    }

    public static TheoryData<string> TargetLabels => [.. TargetRows.Keys];

    [Theory(
        DisplayName = "[台帳] 照らす先の照合は、実在しない照らす先と、範囲で作らない・流さない水準と、実 DB の行でない判定役の行を名指しする（自己検査）"
    )]
    [MemberData(nameof(TargetLabels))]
    public void LevelTargetProblems_NameEveryShape(string label)
    {
        var (build, targets, expected) = TargetRows[label];
        var area = new StandardAxisArea(
            "self",
            "自己検査の領域",
            [
                new("x", "軸 x", "自己検査の問い", [new("l", "水準 l", targets)]),
                new("d", "方言", "自己検査の問い", [], LevelsFromTargets: true),
            ],
            DialectNames.All
        );
        var problems = LevelTargetProblems([build(targets)], [area]).ToList();

        if (expected is null)
        {
            problems.Should().BeEmpty(label);
        }
        else
        {
            problems
                .Should()
                .Contain(problem => problem.Contains(expected, StringComparison.Ordinal), label);
        }
    }

    [Fact(
        DisplayName = "[台帳] 結び済みの項目は、登録簿の生成の表の水準・必ず含む行・証拠の名前に結び、水準が出ない方言を理由と根拠つきで書く"
    )]
    public void BoundItems_ReferToGeneratedTables()
    {
        var output = TestContext.Current.TestOutputHelper;
        var problems = BindingProblems(BranchAxisLedgerEntries.Items, output).ToList();

        NotGeneratedGuard.Verify("分岐の軸の台帳の結びが生成の表と合わない", problems);
    }

    [Theory(
        DisplayName = "[台帳] 網の指摘のセルの照合：未修正はセルの違反が項目の Pending に当たり、修正済みはセルで証拠が出る（自己検査）"
    )]
    [InlineData("unfixed-violation-received-by-pending", "unfixed", "violation", "pending", null)]
    [InlineData(
        "unfixed-ran-without-violations",
        "unfixed",
        "clean",
        "pending",
        "switch the status to fixed"
    )]
    [InlineData(
        "unfixed-violation-without-pending-of-item",
        "unfixed",
        "violation",
        "other-item",
        "no pending known failure"
    )]
    [InlineData(
        "unfixed-violation-pending-of-other-slice",
        "unfixed",
        "violation",
        "other-slice",
        "no pending known failure"
    )]
    [InlineData(
        "unfixed-violation-accepted-not-pending",
        "unfixed",
        "violation",
        "accepted",
        "no pending known failure"
    )]
    [InlineData("unfixed-cell-did-not-run", "unfixed", "absent", "pending", "did not run")]
    [InlineData("fixed-with-evidence", "fixed", "evidence", "none", null)]
    [InlineData("fixed-without-evidence", "fixed", "clean", "none", "without the evidence")]
    [InlineData("fixed-cell-did-not-run", "fixed", "absent", "none", "did not run")]
    public void NetProblems_FollowStatus(
        string name,
        string status,
        string cell,
        string entry,
        string? expected
    )
    {
        const string ItemId = "self-check";
        const string Slice = "区切り x";
        var rowId = SyncPlanShapeRows.RequiredRowIdFor(
            DialectNames.Oracle,
            "ah-move-first-divergent-ends"
        )!;
        var item = new BranchAxisItem(
            ItemId,
            "自己検査の項目",
            BranchAxisLedgerEntries.SyncPlan,
            status == "fixed" ? BranchAxisStatus.BoundFixed : BranchAxisStatus.BoundUnfixed,
            null,
            new BranchBinding(
                SyncPlanBranchEvidence.TablePart,
                [new("TypeChange", "DivergentEnds")],
                "ah-move-first-divergent-ends",
                [DialectNames.Oracle],
                "moved-first-plan",
                []
            ),
            "`SyncPlan/ShapeRows`",
            [],
            status == "fixed" ? null : Slice
        );
        var outcome = new FuzzSeedOutcome
        {
            Seed = 0,
            Dialect = DialectNames.Oracle,
            ScenarioId = rowId,
            Plan = new SyncPlan { MovedFirstCount = cell == "evidence" ? 1 : 0 },
        };

        if (cell == "violation")
        {
            outcome.Violations.Add("static D9: self-check");
        }

        KnownEntry Entry(string finding, KnownKind kind, string? fixedIn) =>
            new(
                finding,
                kind,
                fixedIn,
                kind == KnownKind.Accepted ? "自己検査" : null,
                SyncPlanScenarios.ScopeOf(DialectNames.Oracle, rowId),
                KnownMatch.Predicate,
                Predicate: failure =>
                    failure.Source is FuzzSeedOutcome o
                    && o.ScenarioId == rowId
                    && o.Violations.Count > 0
            );

        IReadOnlyList<KnownEntry> known = entry switch
        {
            "pending" => [Entry(ItemId, KnownKind.Pending, Slice)],
            "other-item" => [Entry("another-item", KnownKind.Pending, Slice)],
            "other-slice" => [Entry(ItemId, KnownKind.Pending, "区切り y")],
            "accepted" => [Entry(ItemId, KnownKind.Accepted, null)],
            _ => [],
        };

        var problems = SyncPlanBranchEvidence
            .NetProblems(DialectNames.Oracle, cell == "absent" ? [] : [outcome], [item], known)
            .ToList();

        if (expected is null)
        {
            problems.Should().BeEmpty(name);
        }
        else
        {
            problems.Should().ContainSingle(name).Which.Should().Contain(expected, name);
        }
    }

    [Theory(
        DisplayName = "[台帳] 値の束縛の指摘のセルの照合：未修正はセルの割れが項目の Pending に当たり、修正済みはセルで証拠が出る（自己検査）"
    )]
    [InlineData("unfixed-violation-received-by-pending", "unfixed", "violation", "pending", null)]
    [InlineData(
        "unfixed-ran-without-violations",
        "unfixed",
        "clean",
        "pending",
        "switch the status to fixed"
    )]
    [InlineData(
        "unfixed-violation-without-pending-of-item",
        "unfixed",
        "violation",
        "other-item",
        "no pending known failure"
    )]
    [InlineData(
        "unfixed-violation-pending-of-other-slice",
        "unfixed",
        "violation",
        "other-slice",
        "no pending known failure"
    )]
    [InlineData(
        "unfixed-violation-accepted-not-pending",
        "unfixed",
        "violation",
        "accepted",
        "no pending known failure"
    )]
    [InlineData(
        "unfixed-violation-pending-of-other-row",
        "unfixed",
        "violation",
        "other-row",
        "no pending known failure"
    )]
    [InlineData("unfixed-cell-did-not-run", "unfixed", "absent", "pending", "did not run")]
    [InlineData("fixed-with-evidence", "fixed", "evidence", "none", null)]
    [InlineData("fixed-without-evidence", "fixed", "clean", "none", "without the evidence")]
    [InlineData("fixed-cell-did-not-run", "fixed", "absent", "none", "did not run")]
    public void BindingCellProblems_FollowStatus(
        string name,
        string status,
        string cell,
        string entry,
        string? expected
    )
    {
        const string ItemId = "self-check";
        const string Slice = "区切り x";
        const string CellRow = "xb1-date-part-equal-tick-before-midnight";
        var target = RuntimeTarget.AdoSqlServer;
        var rowId = TranslatorParityBindingRows.RowIdOfRequired(CellRow)!;
        var item = new BranchAxisItem(
            ItemId,
            "自己検査の項目",
            BranchAxisLedgerEntries.ValueBinding,
            status == "fixed" ? BranchAxisStatus.BoundFixed : BranchAxisStatus.BoundUnfixed,
            null,
            new BranchBinding(
                TranslatorParityBindingRows.TablePart,
                [new("ColumnShape", "date-part")],
                CellRow,
                [target.ToString()],
                "date-part-value-bound-as-datetime2",
                []
            ),
            "`GeneratedRuntime/TranslatorParityBindings`",
            [],
            status == "fixed" ? null : Slice
        );
        CapturedParameter Parameter(string providerType) =>
            new(
                "@p0",
                "DateTime",
                providerType,
                0,
                0,
                0,
                "2024-01-15T23:59:59.9999999(Unspecified)"
            );
        var outcome = cell switch
        {
            "violation" => BindingRunOutcome.Compared(
                TranslatorParityBindingRows.Query,
                "[]",
                "[2]",
                [Parameter("DateTime")]
            ),
            "clean" => BindingRunOutcome.Compared(
                TranslatorParityBindingRows.Query,
                "[]",
                "[]",
                [Parameter("DateTime")]
            ),
            _ => BindingRunOutcome.Compared(
                TranslatorParityBindingRows.Query,
                "[]",
                "[]",
                [Parameter("DateTime2")]
            ),
        };

        KnownEntry Entry(string finding, KnownKind kind, string? fixedIn, string signature) =>
            new(
                finding,
                kind,
                fixedIn,
                kind == KnownKind.Accepted ? "自己検査" : null,
                TranslatorParityBindingKnownFailures.ScopeOf(target),
                KnownMatch.ExactSignature,
                Signature: signature
            );

        IReadOnlyList<KnownEntry> known = entry switch
        {
            "pending" => [Entry(ItemId, KnownKind.Pending, Slice, rowId)],
            "other-item" => [Entry("another-item", KnownKind.Pending, Slice, rowId)],
            "other-slice" => [Entry(ItemId, KnownKind.Pending, "区切り y", rowId)],
            "accepted" => [Entry(ItemId, KnownKind.Accepted, null, rowId)],
            "other-row" => [Entry(ItemId, KnownKind.Pending, Slice, rowId + "-other")],
            _ => [],
        };
        var outcomes =
            cell == "absent"
                ? new Dictionary<string, BindingRunOutcome>(StringComparer.Ordinal)
                : new Dictionary<string, BindingRunOutcome>(StringComparer.Ordinal)
                {
                    [rowId] = outcome,
                };

        var problems = TranslatorParityBindingEvidence
            .CellProblems(target, outcomes, [item], known)
            .ToList();

        if (expected is null)
        {
            problems.Should().BeEmpty(name);
        }
        else
        {
            problems.Should().ContainSingle(name).Which.Should().Contain(expected, name);
        }
    }

    /// <summary>結び済みの項目の結びの問題（水準が出る方言を出力へ書く）</summary>
    internal static IEnumerable<string> BindingProblems(
        IReadOnlyList<BranchAxisItem> items,
        ITestOutputHelper? output
    )
    {
        var registered = EngineRegistry
            .All.Select(descriptor => ProtectionNames.EnginePart(descriptor.Id, descriptor.Part))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var item in items.Where(item => item?.Binding is not null))
        {
            var binding = item.Binding!;

            if (!registered.Contains(binding.TablePart))
            {
                yield return $"項目 {item.Id}: 生成の表 {binding.TablePart} が Integration の登録簿に無い";
                continue;
            }

            if (!BoundTables.TryGetValue(binding.TablePart, out var table))
            {
                yield return $"項目 {item.Id}: 生成の表 {binding.TablePart} は台帳に結べる表でない（{nameof(BoundTables)} に足す）";
                continue;
            }

            var levelsOk = true;

            foreach (var level in binding.Levels)
            {
                if (
                    table.Dimensions.IndexOf(level.Factor) < 0
                    || !table
                        .Dimensions.Factor(level.Factor)
                        .Levels.Any(candidate => candidate.Name == level.Level)
                )
                {
                    levelsOk = false;
                    yield return $"項目 {item.Id}: 入力の水準 {level.Factor}={level.Level} が {binding.TablePart} の次元表に無い";
                }
            }

            if (!table.RequiredRows.Contains(binding.CellRow, StringComparer.Ordinal))
            {
                yield return $"項目 {item.Id}: 指摘のセル {binding.CellRow} が {binding.TablePart} の必ず含む行に無い";
            }

            if (!table.Evidence.Contains(binding.Evidence))
            {
                yield return $"項目 {item.Id}: 証拠 {binding.Evidence} が {binding.TablePart} の証拠の表に無い";
            }

            foreach (
                var target in binding.CellTargets.Where(target =>
                    !table.Targets.Contains(target, StringComparer.Ordinal)
                )
            )
            {
                yield return $"項目 {item.Id}: 指摘のセルの範囲の {target} は {binding.TablePart} の方言・実装先でない";
            }

            if (!levelsOk)
            {
                continue;
            }

            var levels = binding.Levels.ToDictionary(
                level => level.Factor,
                level => level.Level,
                StringComparer.Ordinal
            );
            var present = table
                .Targets.Where(target => table.CreatesLevels(target, levels))
                .ToList();
            output?.WriteLine($"ledger {item.Id}: levels appear on {string.Join(", ", present)}");
            var absent = binding
                .AbsentTargets.Select(target => target.Target)
                .ToHashSet(StringComparer.Ordinal);

            foreach (
                var target in table.Targets.Where(target =>
                    !present.Contains(target) && !absent.Contains(target)
                )
            )
            {
                yield return $"項目 {item.Id}: 水準が {target} に出ない（水準が出ない方言・実装先に理由と根拠を書く）";
            }

            foreach (var target in absent.Where(present.Contains))
            {
                yield return $"項目 {item.Id}: 水準が出る {target} を水準が出ないと書いている";
            }
        }
    }

    /// <summary>照らす先 (c) に使える決まった形の行の表（表の名前 → 行 Id → その行が流れる範囲の名前）</summary>
    /// <remarks>
    /// 範囲を行ごとに持たない表は、表の行が実際に流れる範囲を返す（述語の表は値の束縛の生成の表と同じ 8 つの実装先の派生が流す）。
    /// </remarks>
    internal static IReadOnlyDictionary<
        string,
        IReadOnlyDictionary<string, IReadOnlySet<string>>
    > RowTables { get; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlySet<string>>>(
            StringComparer.Ordinal
        )
        {
            [BranchAxisLedgerEntries.ExpectationRows] = SyncPlanExpectationRows.Table.ToDictionary(
                row => row.Id,
                row =>
                    (IReadOnlySet<string>)
                        row
                            .Input.Capabilities.Where(SyncPlanExpectationCapabilities.IsDialect)
                            .Concat(row.Input.Real is null ? [] : row.Input.RealDialects)
                            .ToHashSet(StringComparer.Ordinal),
                StringComparer.Ordinal
            ),
            // 網でも流す手で書いた網羅の行（種の行は Id が安定しないので照らす先にしない）
            [BranchAxisLedgerEntries.CoverageRows] = SyncPlanCoverageRows
                .Table.Where(row => row.Input.Net)
                .ToDictionary(
                    row => row.Id,
                    row =>
                        (IReadOnlySet<string>)
                            new HashSet<string>([row.Input.Dialect], StringComparer.Ordinal),
                    StringComparer.Ordinal
                ),
            // 列の変更の総当たりの行は、行の方言の実 DB で流れる
            [BranchAxisLedgerEntries.ColumnChangeRows] = SyncColumnChangeRows.Table.ToDictionary(
                row => row.Id,
                row =>
                    (IReadOnlySet<string>)
                        new HashSet<string>([row.Input.Dialect], StringComparer.Ordinal),
                StringComparer.Ordinal
            ),
            // 文 1 つを流す行は、行の方言の実 DB で流れる
            [BranchAxisLedgerEntries.StatementRows] = SyncStatementRows.All.ToDictionary(
                row => row.Id,
                row =>
                    (IReadOnlySet<string>)
                        new HashSet<string>([row.Dialect], StringComparer.Ordinal),
                StringComparer.Ordinal
            ),
            // 断られた同期で消える制約の行列は、組の方言の計画を作って規則に掛ける
            [BranchAxisLedgerEntries.LossMatrix] = SyncLossMatrix
                .Cases()
                .ToDictionary(
                    c => c.Id,
                    c =>
                        (IReadOnlySet<string>)
                            new HashSet<string>([c.Dialect], StringComparer.Ordinal),
                    StringComparer.Ordinal
                ),
            // 手で書いた決定的な行（形の行・来歴の行は、それぞれの表の名前で照らす）
            [BranchAxisLedgerEntries.ScenarioRows] = SyncPlanScenarios
                .Table.Where(row =>
                    !row.Id.StartsWith(SyncPlanShapeRows.IdPrefix, StringComparison.Ordinal)
                    && !row.Id.StartsWith(SyncPlanHistoryRows.IdPrefix, StringComparison.Ordinal)
                )
                .ToDictionary(
                    row => row.Id,
                    row =>
                        (IReadOnlySet<string>)
                            new HashSet<string>([row.Input.Dialect], StringComparer.Ordinal),
                    StringComparer.Ordinal
                ),
            // 同期のエンジンの決まった形の行・トリガーの 2 表・同期のモデルの網羅の行は直結の SQLite の端末で流れる（SQL Server の派生の Fact は数えない）
            [BranchAxisLedgerEntries.EngineFixedRows] = DirectOnly(
                SyncEngineFixedRows.Table.Select(row => row.Id)
            ),
            [BranchAxisLedgerEntries.RecordingRows] = DirectOnly(
                SyncTriggerRecordingRows.Table.Select(row => row.Id)
            ),
            [BranchAxisLedgerEntries.GuardRows] = DirectOnly(
                SyncTriggerGuardRows.Table.Select(row => row.Id)
            ),
            [BranchAxisLedgerEntries.ModelCoverageRows] = DirectOnly(
                SyncModelCoverageRows.Table.Select(row => row.Id)
            ),
            // 同期のモデルの手で書いたシナリオは、宣言した転送で流れる
            [BranchAxisLedgerEntries.ModelScenarios] = SyncModelScenarios.HandWritten.ToDictionary(
                scenario => scenario.Name,
                scenario =>
                    (IReadOnlySet<string>)
                        Enum.GetValues<SyncModelTransport>()
                            .Where(scenario.RunsOn)
                            .Select(transport => transport.ToString())
                            .ToHashSet(StringComparer.Ordinal),
                StringComparer.Ordinal
            ),
            [BranchAxisLedgerEntries.PredicateRows] =
                TranslatorParityPredicateRows.Table.ToDictionary(
                    row => row.Id,
                    _ =>
                        (IReadOnlySet<string>)
                            TranslatorParityBindingRows.Targets.ToHashSet(StringComparer.Ordinal),
                    StringComparer.Ordinal
                ),
            // 2 つめの文脈の接続の持ち主の表は、行がドライバの実装先で流れ、ドライバに依らない形の Id がその形の行の実装先の和をまとめて名指す
            [BranchAxisLedgerEntries.HeldBackRows] = HeldBackOwnershipRows.LedgerTargets,
            // 生 SQL の行は、流す方言の実装先で流れる（コマンドの形の行は、行のドライバを使う実装先）
            [BranchAxisLedgerEntries.RawSqlRows] = RawSqlBindingRows.LedgerTargets,
            [BranchAxisLedgerEntries.RawSqlCommands] = RawSqlCommandRows.LedgerTargets,
            // 列の値の読み書きの行は、表ごとに決まった実装先で流れる
            [BranchAxisLedgerEntries.SqliteColumnEdge] = RunsOn(
                SqliteColumnEdgeRows.Table.Select(row => row.Id),
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.EfCoreSqlite
            ),
            [BranchAxisLedgerEntries.SqliteStoredText] = RunsOn(
                SqliteStoredTextRows.Table.Select(row => row.Id),
                RuntimeTarget.AdoSqlite,
                RuntimeTarget.EfCoreSqlite
            ),
            [BranchAxisLedgerEntries.SqliteBinaryStream] = RunsOn(
                SqliteBinaryStreamRows.Table.Select(row => row.Id),
                RuntimeTarget.AdoSqlite
            ),
            [BranchAxisLedgerEntries.SqlServerTextParameter] = RunsOn(
                SqlServerTextParameterRows.Table.Select(row => row.Id),
                RuntimeTarget.AdoSqlServer
            ),
            [BranchAxisLedgerEntries.SqlServerCodePageText] = RunsOn(
                CrudParityAdoSqlServerCodePageTextRuntimeTests.Table.Select(row => row.Id),
                RuntimeTarget.AdoSqlServer
            ),
        };

    /// <summary>どの行も同じ実装先で流れる表</summary>
    /// <param name="ids">行の Id</param>
    /// <param name="targets">流れる実装先</param>
    private static IReadOnlyDictionary<string, IReadOnlySet<string>> RunsOn(
        IEnumerable<string> ids,
        params RuntimeTarget[] targets
    ) =>
        ids.ToDictionary(
            id => id,
            _ =>
                (IReadOnlySet<string>)
                    targets.Select(target => target.ToString()).ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal
        );

    /// <summary>直結の SQLite の端末だけで流れる行の表</summary>
    private static IReadOnlyDictionary<string, IReadOnlySet<string>> DirectOnly(
        IEnumerable<string> ids
    ) =>
        ids.ToDictionary(
            id => id,
            _ =>
                (IReadOnlySet<string>)
                    new HashSet<string>(
                        [nameof(SyncModelTransport.Direct)],
                        StringComparer.Ordinal
                    ),
            StringComparer.Ordinal
        );

    /// <summary>
    /// 判定役が読む宣言の点検で名指せる行の表（表の名前 → その表の行が実 DB の行か独立の写しの行か）と、認める理由
    /// </summary>
    internal static IReadOnlyDictionary<
        string,
        (Func<string, bool> IsWitness, string Reason)
    > WitnessTables { get; } =
        new Dictionary<string, (Func<string, bool>, string)>(StringComparer.Ordinal)
        {
            // 実 DB の段を持つ期待の行だけ（網だけの行は判定役と同じ宣言で予言する）
            [BranchAxisLedgerEntries.ExpectationRows] = (
                id =>
                    SyncPlanExpectationRows.Table.Any(row =>
                        row.Id == id && row.Input.Real is not null
                    ),
                "実 DB の段を持つ期待の行（汎用の表明 1〜5 が実 DB の答えで照らす）"
            ),
            // 形の行の必ず含む行は普段の実 DB でも流れる（tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md「形の行」）
            [BranchAxisLedgerEntries.ShapeRequiredRows] = (
                id => SyncPlanShapeRows.RequiredRows.Any(row => row.Id == id),
                "必ず含む行は普段の実 DB の総当たりでも流れ、表明 1・1b・1c が実 DB の答えで照らす"
            ),
            // 測った事実の規則表（製品の宣言を読まない独立の写し）
            [
                $"{nameof(SyncPlanFuzzOracleTests)}.{nameof(SyncPlanFuzzOracleTests.RefusesForeignKeyTypes_FollowsMeasuredFacts)}"
            ] = (
                id =>
                    SyncPlanFuzzOracleTests
                        .ForeignKeyTypeFactCases()
                        .Any(row => row.Data.Name == id),
                "実測した DB の答えを写した規則表で、製品の AreForeignKeyCompatibleTypes を読まない"
            ),
        };

    /// <summary>このアセンブリの照らす先の出どころ（QuickER.Tests で照らす名前のほか全部と、出どころを持たない照合）</summary>
    internal static LevelTargetSources Sources { get; } =
        new(
            BoundTables.ToDictionary(
                pair => pair.Key,
                pair => new LedgerBoundTable(
                    pair.Value.Dimensions,
                    pair.Value.Targets,
                    pair.Value.CreatesLevels
                ),
                StringComparer.Ordinal
            ),
            RowTables,
            source =>
                !BranchAxisLedgerEntries.QuickErTestsTargetTables.Contains(
                    source,
                    StringComparer.Ordinal
                ),
            typeof(FuzzShape)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                .Select(field => (string)field.GetRawConstantValue()!)
                .ToHashSet(StringComparer.Ordinal)
                .Contains,
            FuzzShapeRequired,
            BranchAxisLedgerEntries.FuzzPart
        );

    [Fact(
        DisplayName = "[台帳] QuickER.Tests で照らす出どころの名前は Integration の出どころに無い"
    )]
    public void QuickErTestsTargetTables_AreNotIntegrationSources()
    {
        var problems = BranchAxisLedgerEntries
            .QuickErTestsTargetTables.Where(name =>
                BoundTables.ContainsKey(name) || RowTables.ContainsKey(name)
            )
            .Select(name =>
                $"{name} は QuickER.Tests で照らす名前なのに Integration の出どころにもある（どちらで照らすかが割れる）"
            )
            .ToList();

        NotGeneratedGuard.Verify("照らす先の出どころが 2 つのアセンブリにまたがる", problems);
    }

    /// <summary>軸の水準の照らす先の実在と、入れる水準の照合（共有の関数）と、判定役が読む宣言の行の照合</summary>
    internal static IEnumerable<string> LevelTargetProblems(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    ) =>
        BranchAxisLedgerChecks
            .LevelTargetProblems(items, areas, Sources)
            .Concat(WitnessProblems(items, areas));

    /// <summary>否定の答えの証拠として認める表（表の名前 → その表の行が証拠になるか）</summary>
    /// <remarks>
    /// 期待の行は実 DB の段を持つものだけを認める。網だけの行は、計画が何をするかを製品の計画自身に聞くので、DB が断るかの証拠にならない。
    /// 行列の組も DB に触れないが、文と書いたスクリプトを、製品の宣言を読まない規則と DDL の宣言で照らすので認める。
    /// </remarks>
    private static IReadOnlyDictionary<string, Func<string, bool>> EvidenceTables { get; } =
        new Dictionary<string, Func<string, bool>>(StringComparer.Ordinal)
        {
            [BranchAxisLedgerEntries.ExpectationRows] = WitnessTables[
                BranchAxisLedgerEntries.ExpectationRows
            ].IsWitness,
            [BranchAxisLedgerEntries.StatementRows] = RowTables[
                BranchAxisLedgerEntries.StatementRows
            ].ContainsKey,
            [BranchAxisLedgerEntries.LossMatrix] = RowTables[
                BranchAxisLedgerEntries.LossMatrix
            ].ContainsKey,
            [BranchAxisLedgerEntries.ColumnChangeRows] = RowTables[
                BranchAxisLedgerEntries.ColumnChangeRows
            ].ContainsKey,
        };

    [Fact(
        DisplayName = "[台帳] 否定の答えの証拠は、流した行（実 DB の行か、断られた同期の行列の組）を名指す"
    )]
    public void Evidence_NamesRowsThatRan() =>
        NotGeneratedGuard.Verify(
            "分岐の軸の台帳の証拠が、流した行を指していない",
            [
                .. ClaimEvidence.Problems(
                    BranchAxisLedgerEntries.Items,
                    evidence =>
                        evidence.Table == ClaimEvidence.SourceRuleTable ? null
                        : !EvidenceTables.TryGetValue(evidence.Table, out var ran)
                            ? $"証拠 {evidence} の表は、証拠に使える表でない（{nameof(EvidenceTables)}）"
                        : ran(evidence.RowId) ? null
                        : $"証拠 {evidence} の行が無いか、実 DB の行でない"
                ),
            ]
        );

    /// <summary>判定役が読む宣言の点検が名指す行が、実 DB の行か独立の写しの行か</summary>
    private static IEnumerable<string> WitnessProblems(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        var areaIds = areas.Select(area => area.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var item in items.Where(item => areaIds.Contains(item.Area)))
        {
            foreach (var answer in item.Answers.Where(answer => answer.Crosses))
            {
                foreach (var declaration in answer.Declarations.Where(d => d.Witness is not null))
                {
                    var witness = declaration.Witness!;

                    if (!WitnessTables.TryGetValue(witness.Table, out var table))
                    {
                        yield return $"項目 {item.Id}: {declaration.Member} の点検の行 {witness} の表は、実 DB の行か独立の写しの行として認める表でない（{nameof(WitnessTables)}）";
                    }
                    else if (!table.IsWitness(witness.RowId))
                    {
                        yield return $"項目 {item.Id}: {declaration.Member} の点検の行 {witness} が無いか、実 DB の行でない";
                    }
                }
            }
        }
    }

    /// <summary>総当たりの形が範囲の方言で必須か（網の方言の部品で決める）</summary>
    private static bool FuzzShapeRequired(string shape, string dialect)
    {
        using var owned = FuzzDialect(dialect);

        return owned is { } value
            && FuzzShape.RequiredFor(value.Value, realDatabase: false).Contains(shape);
    }

    /// <summary>網の方言の部品（コンテナを使わない。SQLite は破棄する）</summary>
    private static DisposableDialect? FuzzDialect(string dialect) =>
        dialect switch
        {
            DialectNames.SqlServer => new(new SqlServerSyncPlanFuzzDialect(null!)),
            DialectNames.PostgreSql => new(new PostgreSqlSyncPlanFuzzDialect(null!)),
            DialectNames.MySql => new(new MySqlSyncPlanFuzzDialect(null!)),
            DialectNames.Oracle => new(new OracleSyncPlanFuzzDialect(null!)),
            DialectNames.Sqlite => new(new SqliteSyncPlanFuzzDialect()),
            _ => null,
        };

    /// <summary>網の方言の部品を破棄できる形で持つ</summary>
    private readonly record struct DisposableDialect(SyncPlanFuzzDialect Value) : IDisposable
    {
        public void Dispose() => (Value as IDisposable)?.Dispose();
    }

    /// <summary>根拠の実在（相対パスと「見出し」はファイルの見出しの行、型.メンバーは製品と Integration の型のメンバー）</summary>
    internal static bool BasisExists(string basis)
    {
        var (path, heading, type, member) = BranchAxisLedgerChecks.ParseBasis(basis);

        if (path is not null && heading is not null)
        {
            return BranchAxisLedgerChecks.HeadingExists(EngineRepository.Root(), path, heading);
        }

        if (type is null || member is null)
        {
            return false;
        }

        return new[]
        {
            typeof(SyncDialectCapabilities).Assembly,
            typeof(DialectNames).Assembly,
            typeof(BranchAxisLedgerTests).Assembly,
        }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(candidate => candidate.Name == type)
            .Any(candidate =>
                candidate
                    .GetMember(
                        member,
                        BindingFlags.Public
                            | BindingFlags.NonPublic
                            | BindingFlags.Instance
                            | BindingFlags.Static
                    )
                    .Length > 0
            );
    }

    /// <summary>台帳に結べる生成の表</summary>
    private sealed record BoundTable(
        DimensionTable Dimensions,
        IReadOnlyList<string> RequiredRows,
        IReadOnlyList<string> Targets,
        Func<string, IReadOnlyDictionary<string, string>, bool> CreatesLevels,
        IReadOnlySet<string> Evidence
    );
}
