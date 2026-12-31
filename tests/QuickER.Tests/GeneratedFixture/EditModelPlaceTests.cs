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
        var (runs, refusals, notAsserted) = (0, 0, 0);
        var storedRows = new EditModelStoredRowCounts();
        using var answers = EditModelAnswers.Open(scope);

        foreach (var run in family.Runs(level))
        {
            runs++;
            counter.Observe(run.Assignment);
            var outcome = await PlRunner.RunAsync(run, storedRows);
            refusals += outcome.RefusedAcceptances;
            notAsserted += run.NotAsserted is null ? 0 : 1;

            if (answers is not null)
            {
                await answers.WriteAsync(run);
            }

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
                $"{scope}: 列 {runs} 本・違反 {failures.Count} 本・保存に出していない削除の受け入れ {refusals} 回・店と突き合わせない列 {notAsserted} 本"
            )
        );
        CoverageGuard.AtLeast($"{scope} の列", runs, 10);
        output.WriteLine($"  覚えている店の行: {storedRows}");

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
            EditModelNotComparedCounts.Mismatch(scope, storedRows),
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

    /// <summary>赤にしない行の数の宣言が、流す範囲だけを名指しする（名前を変えた範囲の宣言が残らない）</summary>
    [Fact(DisplayName = "EditModel の店との突き合わせ: 数の宣言が、流す範囲だけを名指しする")]
    public void NotComparedCounts_NameExistingScopes()
    {
        string[] scopes =
        [
            .. PlFamilies.All.SelectMany(family =>
                family.Scopes.Select(level => PlRunner.ScopeOf(family, level))
            ),
            .. EditModelOpGroups.All.Select(group => EditModelOpSequenceTests.ScopeOf(group)),
        ];
        Assert.Empty(EditModelNotComparedCounts.Scopes.Except(scopes));
    }

    /// <summary>行の状態を決める控えの組の名前</summary>
    public static TheoryData<string> RowFactIds { get; } =
        new(PlRowFacts.All.Select(fact => fact.Id));

    /// <summary>表の手で、行が表の組になり、<c>RowState</c> と次の保存への出方が表のとおり</summary>
    [Theory(DisplayName = "EditModel の行の控え: 作れる組の RowState と保存への出方が表のとおり")]
    [MemberData(nameof(RowFactIds))]
    public async Task RowFacts_MatchTable(string id)
    {
        var fact = PlRowFacts.All.Single(fact => fact.Id == id);
        var world = PlWorld.Create(PlWorldKind.ThreeLevels, fact.Root);

        foreach (var step in fact.Steps)
        {
            await world.ApplyAsync(step);
        }

        var model = world.Subjects.Single(subject => subject.Name == fact.Row).Item;
        Assert.Equal((fact.Id, fact.State), (PlRowFacts.Read(model), world.StateOf(fact.Row)));

        Assert.Equal(fact.Saved, await SavedAsync(world, fact.Row));
    }

    /// <summary>次の保存が、店の行へすること</summary>
    private async Task<string> SavedAsync(PlWorld world, string row)
    {
        var before = (await world.ReadStoreAsync()).GetValueOrDefault(row);

        try
        {
            await world.ApplyAsync(new(PlOp.Save));
            var after = (await world.ReadStoreAsync()).GetValueOrDefault(row);
            return before == after ? "なし"
                : before is null ? "挿入"
                : after is null ? "削除"
                : "更新";
        }
        catch (InvalidOperationException ex)
        {
            output.WriteLine(ex.Message);
            return PlRowFacts.Refused;
        }
    }

    /// <summary>どの組の行でも、行の側の口を呼んだ後の組が表のとおり</summary>
    [Theory(DisplayName = "EditModel の行の控え: 作れる組へ行の側の口を当てた後の組が表のとおり")]
    [MemberData(nameof(RowFactIds))]
    public async Task RowHands_MatchTable(string id)
    {
        var fact = PlRowFacts.All.Single(fact => fact.Id == id);
        var hands = PlRowFacts.Hands.Single(hands => hands.From == PlRowFacts.ShortOf(id));
        var wrong = new List<string>();

        foreach (var (hand, to) in hands.Answers)
        {
            await CheckAsync(
                hand.ToString(),
                to,
                world => world.ApplyAsync(new(hand, Row: fact.Row))
            );
        }

        foreach (var (load, to) in hands.Loads)
        {
            await CheckAsync(
                $"Load {load}",
                to,
                world =>
                {
                    world.ReloadRow(fact.Row, load);
                    return Task.CompletedTask;
                }
            );
        }

        Assert.Empty(wrong);

        async Task CheckAsync(string hand, string to, Func<PlWorld, Task> apply)
        {
            var world = PlWorld.Create(PlWorldKind.ThreeLevels, fact.Root);

            foreach (var step in fact.Steps)
            {
                await world.ApplyAsync(step);
            }

            var refused = false;

            try
            {
                await apply(world);
            }
            catch (InvalidOperationException ex)
            {
                output.WriteLine(ex.Message);
                refused = true;
            }

            var model = world.Subjects.Single(subject => subject.Name == fact.Row).Item;
            var facts = PlRowFacts.ShortOf(PlRowFacts.Read(model));
            var actual = refused ? PlRowFacts.Refused : facts;

            if (actual != to)
            {
                wrong.Add($"{hand}: 期待 {to}・実際 {actual}");
            }

            // 断った口は、行に何も残さない（控えも、次の保存が店へすることも、呼ぶ前のまま）
            if (
                refused
                && (facts, await SavedAsync(world, fact.Row)) is var left
                && left != (hands.From, fact.Saved)
            )
            {
                wrong.Add($"{hand}: 断った後に行が変わった {left}");
            }
        }
    }

    /// <summary>表は、製品の控えの水準の全部の組を、作れる組か作れない組のどちらかに 1 回ずつ持つ</summary>
    [Fact(DisplayName = "EditModel の行の控え: 表が製品の控えの全部の組を 1 回ずつ持つ")]
    public void RowFacts_CoverEveryCombination()
    {
        Assert.Equal(
            PlRowFacts.EveryCombination().Order(StringComparer.Ordinal),
            PlRowFacts
                .All.Select(fact => fact.Id)
                .Concat(PlRowFacts.Unreachable.Keys)
                .Order(StringComparer.Ordinal)
        );
        Assert.Equal(
            PlRowFacts
                .All.Select(fact => PlRowFacts.ShortOf(fact.Id))
                .Order(StringComparer.Ordinal),
            PlRowFacts.Hands.Select(hands => hands.From).Order(StringComparer.Ordinal)
        );
    }

    /// <summary>既知に当たった列の食い違う行だけが変わると、本数も現れ方も同じまま、その項目だけを名指す</summary>
    /// <remarks>いまの一覧の項目に依らずに確かめるため、実際の列に、人工の食い違いと項目を付ける。</remarks>
    [Fact(DisplayName = "EditModel の居場所の列: 既知の列の食い違う行だけが変わっても赤になる")]
    public void KnownFailure_OnlyRowsChange_IsNamed()
    {
        const string Level = "customer-childless";
        var family = PlFamilies.Accepts;
        var scope = PlRunner.ScopeOf(family, Level);
        PlOutcome[] outcomes =
        [
            .. family
                .Runs(Level)
                .Take(3)
                .Select(run => new PlOutcome(run, [BreakOf("o100 なし")], RefusedAcceptances: 0)),
        ];
        EditModelPlaceKnownFailures.Known[] entries =
        [
            .. EditModelPlaceKnownFailures.Pending(
                "artificial",
                "never",
                family,
                [
                    (
                        Level,
                        outcomes.Length,
                        EditModelPlaceKnownFailures.DigestOf(FailuresOf(outcomes))
                    ),
                ],
                outcome => outcome.Has(PlSymptom.State)
            ),
        ];
        Assert.Empty(MismatchesOf(outcomes));

        for (var index = 0; index < outcomes.Length; index++)
        {
            var changed = outcomes[index] with { Broken = [BreakOf("o100 なし", "o999 なし")] };
            Assert.Equal(outcomes[index].Signature, changed.Signature);

            var mismatch = Assert.Single(
                MismatchesOf([.. outcomes.Take(index), changed, .. outcomes.Skip(index + 1)])
            );
            Assert.Contains("artificial", mismatch, StringComparison.Ordinal);
        }

        static PlBreak BreakOf(params string[] rows) =>
            new(PlRule.NoSilentDifference, PlSymptom.State, "人工の食い違い", rows);

        static IEnumerable<EngineFailure> FailuresOf(IEnumerable<PlOutcome> broken) =>
            broken.Select(outcome => outcome.ToFailure());

        IReadOnlyList<string> MismatchesOf(IEnumerable<PlOutcome> broken) =>
            EditModelPlaceKnownFailures.Mismatches(
                scope,
                EditModelPlaceKnownFailures
                    .SetOf(entries)
                    .Classify(
                        FailuresOf(broken),
                        ownsScope: owned => string.Equals(owned, scope, StringComparison.Ordinal)
                    )
                    .Matched,
                entries
            );
    }
}
