using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列のエンジン（段 1〜4 の手の全積を判定役と比べる）を検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 群（世界 × 対象 × 行の出どころ）ごとに、生成器（<see cref="EditModelOpSequence"/>）が作る全部の列を流し、各列の最初の違反を
/// 既知の失敗の一覧（<see cref="EditModelOpKnownFailures"/>）と照合する。群の必ず作る列（<see cref="EmGroup.RequiredRunIds"/>）が
/// どれも作られたことを確かめ、続けて（群, 段 1 の 1 手目, 2 手目）の 3 因子の組を含む網羅を数え、網羅しない組の一覧（作らない形の
/// 宣言から作る）と照合する。
/// </para>
/// <para>
/// 判定役（<see cref="EmOracle"/>）は画面の意図のモデルで、EditModel の状態（RowState・行の編集・コレクションの中身）も組み立てた実体も
/// 読まない。比べる相手は保存の後に Repository の GetAll で読み直した店の中身と、受け入れの後の HasGraphChanges・RemovedItems。
/// </para>
/// <para>
/// インメモリの Repository だけで流す：EditModel と Mapper は実装先に依らない同じ生成コードで、保存は組み立てた実体の行の状態だけを読む。
/// 実装先ごとのグラフ保存の違いは実装先どうしの一致が受け持つ（作らない形 <c>other-implementations</c>）。
/// </para>
/// </remarks>
public sealed class EditModelOpSequenceTests(ITestOutputHelper output)
{
    /// <summary>群の Id（次元表の水準の順）</summary>
    public static TheoryData<string> GroupIds { get; } =
        new(EditModelOpGroups.All.Select(group => group.Id));

    /// <summary>群の範囲の名前（居場所の列の範囲と重ならない）</summary>
    /// <param name="group">群</param>
    internal static string ScopeOf(EmGroup group) => $"EditModelOps/{group.Id}";

    /// <summary>群の全部の列が判定役と一致し、網羅が宣言どおり</summary>
    [Theory(DisplayName = "EditModel の操作の列: 判定役と一致し、網羅が宣言どおり")]
    [MemberData(nameof(GroupIds))]
    public async Task Group_MatchesOracle(string groupId)
    {
        var group = EditModelOpGroups.All.Single(group => group.Id == groupId);
        var counter = new CoverageCounter(
            EditModelOpDimensions.Table,
            EditModelOpDimensions.FixedLevels(group)
        );
        var failures = new List<EngineFailure>();
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        using var answers = EditModelAnswers.Open(ScopeOf(group));
        var runs = 0;
        var afterRestoreRuns = 0;
        var storedRows = new EditModelStoredRowCounts();
        var missingRequired = new HashSet<string>(group.RequiredRunIds, StringComparer.Ordinal);

        foreach (var run in EditModelOpSequence.Runs(group))
        {
            runs++;
            afterRestoreRuns += run.AfterRestore == EmMove.None ? 0 : 1;
            counter.Observe(run.Assignment);
            missingRequired.Remove(run.Id);

            if (await EditModelOpRunner.RunAsync(run, answers, storedRows) is { } violation)
            {
                var failure = violation.ToFailure();
                failures.Add(failure);
                report.Add(
                    failure,
                    $"列 {run.Id}（{nameof(EditModelOpSequenceTests)} の群 {group.Id}）"
                );
            }
        }

        output.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"群 {group.Id}: 列 {runs} 本（戻しの後の手の列 {afterRestoreRuns} 本）・違反 {failures.Count} 本"
            )
        );
        CoverageGuard.AtLeast($"群 {group.Id} の列", runs, 100);
        output.WriteLine($"  覚えている店の行: {storedRows}");
        Assert.True(
            missingRequired.Count == 0,
            $"群 {group.Id} の必ず作る列を生成器が作らなかった: {string.Join(", ", missingRequired.Order(StringComparer.Ordinal))}"
        );

        var known = EditModelOpKnownFailures.Set.Classify(
            failures,
            ownsScope: scope => string.Equals(scope, group.Id, StringComparison.Ordinal)
        );
        known.AssertClean($"EditModel の操作の列（{group.Id}）", report);

        var notCompared = EditModelNotComparedCounts.Mismatch(ScopeOf(group), storedRows);
        Assert.True(notCompared is null, notCompared);

        var coverage = counter.Report();
        coverage.WriteSummary(output);
        var gaps = CoverageGap.Set(
            EngineIds.GeneratedRuntime,
            EditModelOpDimensions.GapsFor(group)
        );
        coverage.WriteGapUsage(gaps, group.Id, output);
        coverage.AssertGaps(gaps, group.Id, output: output);
    }
}
