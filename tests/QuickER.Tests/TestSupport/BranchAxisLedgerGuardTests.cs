using QuickER.Dialects;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.Gui.Services.FormatRoundTrip;
using QuickER.Tests.Integration;
using QuickER.Tests.Mcp.Tools;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.Guards;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// 分岐の軸の台帳（Integration の <c>BranchAxisLedgerEntries.cs</c> を逆向きにリンクしたもの）の QuickER.Tests 側の照合：
/// 構造と標準の軸への答え・結び済みの判定役の実在・結び済みの生成の表が影響の地図にあること
/// </summary>
/// <remarks>
/// 判定役は作らない形の宣言の受け持つ守りと同じ書き方で、同じ関数（<see cref="NotGeneratedGuardTests.GuardChecker"/>＝CLAUDE.md の照合の
/// 関数）で読む。予定の項目の判定役は文のままでよい（照合しない）。生成の表への結び（水準・指摘のセル・証拠）は Integration の
/// <c>BranchAxisLedgerTests</c> が見る。
/// </remarks>
public sealed class BranchAxisLedgerGuardTests
{
    [Fact(DisplayName = "[台帳] 分岐の軸の台帳と標準の軸の一覧は整っている")]
    public void Ledger_IsWellFormed() =>
        NotGeneratedGuard.Verify(
            "分岐の軸の台帳が整っていない",
            BranchAxisLedgerChecks.Problems(
                BranchAxisLedgerEntries.Items,
                BranchAxisLedgerEntries.Areas
            )
        );

    [Fact(
        DisplayName = "[台帳] 結び済みの項目の判定役は実在する名前で書き、生成の表は影響の地図の守りにある"
    )]
    public void BoundItems_ReferToExistingProtections() =>
        NotGeneratedGuard.Verify(
            "分岐の軸の台帳の結び済みの項目が実在しないものを指す",
            BoundItemProblems(BranchAxisLedgerEntries.Items, NotGeneratedGuardTests.GuardChecker())
        );

    [Fact(DisplayName = "[台帳] 台帳が名指す作らない形の宣言の名前（生成器/Id）は宣言にある")]
    public void NotGeneratedIds_Exist() =>
        NotGeneratedGuard.Verify(
            "分岐の軸の台帳が無い作らない形の宣言を名指す",
            BranchAxisLedgerChecks.NotGeneratedIdProblems(
                BranchAxisLedgerEntries.Items,
                BranchAxisLedgerEntries.Areas,
                NotGeneratedGuard.ShapeNames([
                    .. NotGeneratedGuardTests.Found.Select(found => found.Declaration),
                ])
            )
        );

    [Fact(
        DisplayName = "[台帳] 領域の範囲の全体は整い、範囲を書いた否定の主張（台帳と作らない形）は範囲の全体を規則どおりに覆う"
    )]
    public void EvidenceScopes_AreWellFormed() =>
        NotGeneratedGuard.Verify(
            "否定の主張の根拠の範囲に問題がある",
            EvidenceScopes.ClaimProblems(
                BranchAxisLedgerEntries.Items,
                BranchAxisLedgerEntries.Areas,
                [.. NotGeneratedGuardTests.Found.Select(found => found.Declaration)]
            )
        );

    [Fact(
        DisplayName = "[台帳] 否定の答えの証拠が名指すソースの規則は実在する（行の証拠は Integration が照らす）"
    )]
    public void Evidence_NamesSourceRules() =>
        NotGeneratedGuard.Verify(
            "分岐の軸の台帳の証拠が、実在するソースの規則を指していない",
            [
                .. ClaimEvidence.Problems(
                    BranchAxisLedgerEntries.Items,
                    evidence =>
                        evidence.Table != ClaimEvidence.SourceRuleTable
                        || SourceRules.All.Any(rule => rule.Id == evidence.RowId)
                            ? null
                            : $"証拠 {evidence} の規則が無い"
                ),
            ]
        );

    [Fact(
        DisplayName = "[台帳] 台帳より前の修正の隣の枝の候補は、実在する領域と具体的な隣の枝を持ち、項目と同じ指摘を持たない"
    )]
    public void Candidates_AreWellFormed()
    {
        var output = TestContext.Current.TestOutputHelper;
        var candidates = BranchAxisLedgerCandidates.All;

        // 候補は項目の手前の覚えなので、照合の成否に依らず毎回並べる（修正の区切りが項目にするときの入口）
        output?.WriteLine($"台帳より前の修正の隣の枝の候補 {candidates.Count} 件");

        foreach (var candidate in candidates)
        {
            output?.WriteLine(
                $"  {candidate.Id} [{candidate.Area}] {candidate.Commit}（{candidate.Finding}）：{candidate.Branch}"
            );
        }

        NotGeneratedGuard.Verify(
            "台帳より前の修正の隣の枝の候補が整っていない",
            BranchAxisLedgerChecks.CandidateProblems(
                candidates,
                BranchAxisLedgerEntries.Items,
                BranchAxisLedgerEntries.Areas
            )
        );
    }

    [Fact(
        DisplayName = "[台帳] QuickER.Tests で照らす照らす先（EditModel のエンジンとシナリオの表・図の編集の領域の総当たり）は実在し、入れる水準を範囲で作る・流す"
    )]
    public void LevelTargets_InQuickErTests_AreCreatedOnRange()
    {
        var sources = Sources();
        var problems = BranchAxisLedgerEntries
            .QuickErTestsTargetTables.Where(name =>
                !sources.BoundTables.ContainsKey(name) && !sources.RowTables.ContainsKey(name)
            )
            .Select(name =>
                $"{name} は QuickER.Tests で照らす名前なのに QuickER.Tests の出どころに無い（{nameof(Sources)} に足す）"
            )
            .Concat(
                BranchAxisLedgerChecks.LevelTargetProblems(
                    BranchAxisLedgerEntries.Items,
                    BranchAxisLedgerEntries.Areas,
                    sources
                )
            )
            .Concat(UnledgeredLevels(sources))
            .ToList();

        NotGeneratedGuard.Verify(
            "分岐の軸の台帳の水準が QuickER.Tests の照らす先と合わない",
            problems
        );
    }

    /// <summary>
    /// QuickER.Tests の照らす先の出どころ（<see cref="BranchAxisLedgerEntries.QuickErTestsTargetTables"/> の名前だけを照らす。
    /// ほかの出どころと、出どころを持たない照合は Integration の <c>BranchAxisLedgerTests</c> が照らす）
    /// </summary>
    /// <remarks>
    /// 生成の表の水準を作るかは、EditModel の操作の列の生成器が作る全部の列の割り当てで決める（作らない形の宣言と <c>isValid</c> で
    /// 外した組は作らない）。表は次元表に段 4（戻しとその後の手）の因子を足した台帳の照らす先の表
    /// （<see cref="EditModelOpDimensions.BuildLedgerTable"/>）で、割り当ても段 4 を持つ。シナリオの表の行は実装先に依らないので、
    /// 範囲の名前は EditModel の領域の範囲の名前 1 つ。
    /// 行を流すときに組む（型の静的な初期化で生成器と表を走らせない）。
    /// </remarks>
    internal static LevelTargetSources Sources()
    {
        var runs = new Lazy<IReadOnlyList<IReadOnlyDictionary<string, string>>>(() =>
            [
                .. EditModelOpGroups
                    .All.SelectMany(EditModelOpSequence.Runs)
                    .Select(run => run.LedgerAssignment),
            ]
        );
        IReadOnlySet<string> editModel = new HashSet<string>(
            [BranchAxisLedgerEntries.EditModelTarget],
            StringComparer.Ordinal
        );

        return new(
            new Dictionary<string, LedgerBoundTable>(StringComparer.Ordinal)
            {
                [BranchAxisLedgerEntries.EditModelOpsTable] = new(
                    EditModelOpDimensions.BuildLedgerTable(),
                    [BranchAxisLedgerEntries.EditModelTarget],
                    (_, levels) =>
                        runs.Value.Any(assignment =>
                            levels.All(level =>
                                assignment.TryGetValue(level.Key, out var value)
                                && value == level.Value
                            )
                        )
                ),
                [BranchAxisLedgerEntries.EditModelPlacesTable] = PlaceTable(PlFamilies.Owners),
                [BranchAxisLedgerEntries.EditModelMovesTable] = PlaceTable(PlFamilies.Moves),
                [BranchAxisLedgerEntries.EditModelAcceptsTable] = PlaceTable(PlFamilies.Accepts),
                [BranchAxisLedgerEntries.EditModelAwaysTable] = PlaceTable(PlFamilies.Aways),
                [BranchAxisLedgerEntries.EditModelAwayTouchesTable] = PlaceTable(
                    PlFamilies.AwayTouches
                ),
                [BranchAxisLedgerEntries.EditModelOriginsTable] = PlaceTable(PlFamilies.Origins),
                [BranchAxisLedgerEntries.MergeOwnershipTable] = GridTable(
                    MergeOwnershipDimensions.Table,
                    MergeOwnershipDimensions.All().Select(MergeOwnershipDimensions.Assign),
                    MergeOwnershipDimensions.Dialect,
                    DialectNames.All
                ),
                [BranchAxisLedgerEntries.ToolNameFormsTable] = GridTable(
                    ToolNameFormGrid.Table,
                    Enum.GetValues<ToolHostKind>()
                        .SelectMany(ToolNameFormGrid.Regular)
                        .Select(ToolNameFormGrid.Assign),
                    "Host",
                    Enum.GetNames<ToolHostKind>()
                ),
                [BranchAxisLedgerEntries.BlankNamesTable] = GridTable(
                    BlankNameGrid.Table,
                    BlankNameGrid.All().Select(BlankNameGrid.Assign),
                    "Dialect",
                    DialectNames.All
                ),
                [BranchAxisLedgerEntries.ExcelEditsTable] = GridTable(
                    ExcelEditGrid.Table,
                    ExcelEditGrid.All().Select(ExcelEditGrid.Assign),
                    null,
                    [BranchAxisLedgerEntries.ExcelEditTarget]
                ),
            },
            new Dictionary<string, IReadOnlyDictionary<string, IReadOnlySet<string>>>(
                StringComparer.Ordinal
            )
            {
                [BranchAxisLedgerEntries.EditModelScenarioRows] = EditModelScenarioTables
                    .Entries()
                    .ToDictionary(entry => entry.Id, _ => editModel, StringComparer.Ordinal),
            },
            source =>
                BranchAxisLedgerEntries.QuickErTestsTargetTables.Contains(
                    source,
                    StringComparer.Ordinal
                ),
            _ => false,
            (_, _) => false,
            ""
        );
    }

    /// <summary>EditModel の居場所の列の族の、照らす先の表（作るかは、族が作る全部の列の割り当てで決める）</summary>
    private static LedgerBoundTable PlaceTable(PlFamily family)
    {
        var assignments = new Lazy<IReadOnlyList<IReadOnlyDictionary<string, string>>>(() =>
            [.. family.Scopes.SelectMany(family.Runs).Select(run => run.Assignment)]
        );
        return new(
            family.Table,
            [BranchAxisLedgerEntries.EditModelTarget],
            (_, levels) =>
                assignments.Value.Any(assignment =>
                    levels.All(level =>
                        assignment.TryGetValue(level.Key, out var value) && value == level.Value
                    )
                )
        );
    }

    /// <summary>図の編集の領域の総当たりの、照らす先の表（作るかは、普段流す組の割り当てで決める）</summary>
    /// <param name="table">次元表</param>
    /// <param name="cases">普段流す組の割り当て</param>
    /// <param name="targetFactor">範囲の名前を水準に持つ因子（無ければ null）</param>
    /// <param name="targets">範囲の名前</param>
    private static LedgerBoundTable GridTable(
        DimensionTable table,
        IEnumerable<IReadOnlyDictionary<string, string>> cases,
        string? targetFactor,
        IReadOnlyList<string> targets
    )
    {
        var assignments = new Lazy<IReadOnlyList<IReadOnlyDictionary<string, string>>>(() =>
            [.. cases]
        );
        return new(
            table,
            targets,
            (target, levels) =>
                assignments.Value.Any(assignment =>
                    (targetFactor is null || assignment[targetFactor] == target)
                    && levels.All(level => assignment[level.Key] == level.Value)
                )
        );
    }

    /// <summary>図の編集の領域の総当たりの水準のうち、台帳の軸の水準にも範囲の名前にも無いもの</summary>
    /// <remarks>
    /// 総当たりへ面・方言・ホスト・名前の形・手を足したとき、台帳の軸にも足して、どの項目もその水準を入れるかを答えるようにする。
    /// </remarks>
    private static IEnumerable<string> UnledgeredLevels(LevelTargetSources sources)
    {
        var areas = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BranchAxisLedgerEntries.MergeOwnershipTable] = BranchAxisLedgerEntries.DiagramMerge,
            [BranchAxisLedgerEntries.ToolNameFormsTable] = BranchAxisLedgerEntries.ToolLineName,
            [BranchAxisLedgerEntries.BlankNamesTable] = BranchAxisLedgerEntries.BlankName,
            [BranchAxisLedgerEntries.ExcelEditsTable] = BranchAxisLedgerEntries.ExcelEdit,
        };

        foreach (var (table, areaId) in areas)
        {
            var area = BranchAxisLedgerEntries.Areas.Single(area => area.Id == areaId);
            var targets = area
                .Axes.SelectMany(axis => axis.Levels)
                .SelectMany(level => level.Targets)
                .ToHashSet();

            foreach (var factor in sources.BoundTables[table].Dimensions.Factors)
            {
                foreach (var level in factor.Levels)
                {
                    if (
                        !targets.Contains(LevelTarget.Generated(table, factor.Name, level.Name))
                        && !(
                            factor.Name is "Dialect" or "Host"
                            && area.Targets.Contains(level.Name, StringComparer.Ordinal)
                        )
                    )
                    {
                        yield return $"{table} の {factor.Name}={level.Name} が領域 {areaId} のどの軸の水準にも範囲にも無い（軸に水準を足し、項目に答える）";
                    }
                }
            }
        }
    }

    /// <summary>結び済みの項目の判定役と生成の表の問題</summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="guardProblems">判定役の本文 → 照合の問題</param>
    internal static IReadOnlyList<string> BoundItemProblems(
        IReadOnlyList<BranchAxisItem> items,
        Func<string, IReadOnlyList<string>> guardProblems
    )
    {
        var names = ImpactMapSources
            .Protections(EngineRepository.Root())
            .Select(protection => protection.Name)
            .ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();

        foreach (var item in items.Where(item => item.Status != BranchAxisStatus.Planned))
        {
            if (!string.IsNullOrWhiteSpace(item.Judge))
            {
                problems.AddRange(
                    guardProblems(item.Judge)
                        .Select(problem => $"項目 {item.Id} の判定役: {problem}")
                );
            }

            if (item.Binding is { } binding && !names.Contains(binding.TablePart))
            {
                problems.Add(
                    $"項目 {item.Id}: 生成の表 {binding.TablePart} が影響の地図の守りに無い"
                );
            }
        }

        return problems;
    }
}
