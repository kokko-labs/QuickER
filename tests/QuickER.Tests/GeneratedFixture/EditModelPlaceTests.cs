using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の居場所の列のエンジン（1 つの行がどの一覧に居て、どこから消され、どこへ移ったかの全積）を検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 族（<see cref="PlFamilies"/>）と範囲（先頭の因子の水準）ごとに全部の列を流し、破れた表明（<see cref="PlRule"/>）を既知の失敗の一覧
/// （<see cref="EditModelPlaceKnownFailures"/>）と照合する。続けて網羅を数え、網羅しない組の一覧（作らない形の宣言
/// <see cref="EditModelPlaceNotGenerated"/> から作る）と照合する。
/// </para>
/// <para>
/// 判定役（<see cref="PlOracle"/>）は画面の意図のモデルで、EditModel の状態（Owner・ParentModel・RowState・RemovedItems）を読まない。
/// EditModel と Mapper は実装先に依らない同じ生成コードなので、インメモリの Repository だけで流す。
/// </para>
/// </remarks>
public sealed class EditModelPlaceTests(ITestOutputHelper output)
{
    /// <summary>族の名前と範囲</summary>
    public static TheoryData<string, string> Scopes { get; } =
        new(
            PlFamilies.All.SelectMany(family => family.Scopes.Select(scope => (family.Name, scope)))
        );

    /// <summary>範囲の全部の列が判定役と一致し、網羅が宣言どおり</summary>
    [Theory(DisplayName = "EditModel の居場所の列: 判定役と一致し、網羅が宣言どおり")]
    [MemberData(nameof(Scopes))]
    public async Task Scope_MatchesOracle(string familyName, string level)
    {
        var family = PlFamilies.All.Single(family => family.Name == familyName);
        var scope = PlRunner.ScopeOf(family, level);
        var counter = new CoverageCounter(family.Table, family.FixedLevels(level));
        var failures = new List<EngineFailure>();
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        var (runs, exempted) = (0, 0);

        foreach (var run in family.Runs(level))
        {
            runs++;
            counter.Observe(run.Assignment);
            var outcome = await PlRunner.RunAsync(run);
            exempted += outcome.AcceptedDeletedRoot ? 1 : 0;

            if (outcome.Broken.Count > 0)
            {
                var failure = outcome.ToFailure();
                failures.Add(failure);
                report.Add(
                    failure,
                    $"列 {run.Id}（{nameof(EditModelPlaceTests)} の {scope}）: "
                        + string.Join(" ", run.Steps.Select(step => step.Describe()))
                );
            }
        }

        output.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{scope}: 列 {runs} 本・違反 {failures.Count} 本・削除した根の AcceptChanges を例外にした列 {exempted} 本"
            )
        );
        CoverageGuard.AtLeast($"{scope} の列", runs, 10);

        var known = EditModelPlaceKnownFailures.Set.Classify(
            failures,
            ownsScope: owned => string.Equals(owned, scope, StringComparison.Ordinal)
        );

        foreach (var matched in known.Matched.GroupBy(match => match.Entry.Finding))
        {
            output.WriteLine($"  既知 {matched.Key}: {matched.Count()} 本");
        }

        foreach (var unknown in known.Unknown.GroupBy(failure => failure.Signature))
        {
            output.WriteLine($"  新しい {unknown.Key}: {unknown.Count()} 本");
        }

        var counts = EditModelPlaceKnownFailures.Mismatches(scope, known.Matched);

        foreach (var mismatch in counts)
        {
            output.WriteLine($"  宣言との違い {mismatch}");
        }

        var title = $"EditModel の居場所の列（{scope}）";
        string?[] problems =
        [
            known.Problem(title, report),
            counts.Count == 0
                ? null
                : $"{title}: 既知の失敗に当たった列の本数か集まりが宣言と違う（直ったか、別の欠陥が同じ現れ方で混ざった）\n  "
                    + string.Join("\n  ", counts),
        ];
        Assert.True(
            problems.All(problem => problem is null),
            string.Join("\n", problems.Where(problem => problem is not null))
        );

        var coverage = counter.Report();
        coverage.WriteSummary(output);
        var gaps = CoverageGap.Set(
            EngineIds.GeneratedRuntime,
            family.GapsFor(level, EditModelPlaceNotGenerated.Declaration)
        );
        coverage.WriteGapUsage(gaps, level, output);
        coverage.AssertGaps(gaps, level, output: output);
    }

    /// <summary>既知に当たった列の食い違う行だけが変わると、本数も現れ方も同じまま、その項目だけを名指す</summary>
    [Fact(DisplayName = "EditModel の居場所の列: 既知の列の食い違う行だけが変わっても赤になる")]
    public async Task KnownFailure_OnlyRowsChange_IsNamed()
    {
        const string Level = "customer-childless";
        var family = PlFamilies.Accepts;
        var scope = PlRunner.ScopeOf(family, Level);
        var outcomes = new List<PlOutcome>();

        foreach (var run in family.Runs(Level))
        {
            var outcome = await PlRunner.RunAsync(run);

            if (outcome.Broken.Count > 0)
            {
                outcomes.Add(outcome);
            }
        }

        Assert.Empty(MismatchesOf(outcomes));

        for (var index = 0; index < outcomes.Count; index++)
        {
            var original = outcomes[index];
            var first = original.Broken[0];
            var changed = original with
            {
                Broken =
                [
                    first with
                    {
                        Rows = [.. first.Rows, "o999 なし"],
                    },
                    .. original.Broken.Skip(1),
                ],
            };
            Assert.Equal(original.Signature, changed.Signature);

            var mismatch = Assert.Single(
                MismatchesOf([.. outcomes.Take(index), changed, .. outcomes.Skip(index + 1)])
            );
            Assert.Contains(
                Classify([original]).Single().Entry.Finding,
                mismatch,
                StringComparison.Ordinal
            );
        }

        IReadOnlyList<KnownMatchResult> Classify(IEnumerable<PlOutcome> broken) =>
            EditModelPlaceKnownFailures
                .Set.Classify(
                    broken.Select(outcome => outcome.ToFailure()),
                    ownsScope: owned => string.Equals(owned, scope, StringComparison.Ordinal)
                )
                .Matched;

        IReadOnlyList<string> MismatchesOf(IEnumerable<PlOutcome> broken) =>
            EditModelPlaceKnownFailures.Mismatches(scope, Classify(broken));
    }
}
