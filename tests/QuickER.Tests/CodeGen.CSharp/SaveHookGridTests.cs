using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Save フックが行を変えるグラフ保存を、時点 × 手 × 操作 × 場所 × 隣の行の総当たりで、4 つの実装先に流して検証するテストクラス</summary>
/// <remarks>
/// 期待は <see cref="SaveHookGridJudge"/> が決め、期待と違った組は原因（<see cref="HookCauses"/>）ごとに既知の失敗の一覧
/// （<see cref="SaveHookGridKnownFailures"/>）と照合する。どの原因にも当たらない組は新しい失敗として赤になる。
/// </remarks>
public sealed class SaveHookGridTests(ITestOutputHelper output)
{
    /// <summary>フックと行の状態の口（型とメンバーの名前）と、網での扱い</summary>
    private static readonly IReadOnlyDictionary<string, string> Surface = new Dictionary<
        string,
        string
    >
    {
        ["RowState.Added"] = "先の操作の水準",
        ["RowState.Unchanged"] = "先の操作の水準",
        ["RowState.Updated"] = "先の操作の水準",
        ["RowState.Removed"] = "先の操作の水準",
        ["SaveOperation.Insert"] = "フックが当たる行の操作の水準",
        ["SaveOperation.Update"] = "フックが当たる行の操作の水準",
        ["SaveOperation.Delete"] = "フックが当たる行の操作の水準",
        ["ISaveHook.BeforeSaveAsync"] = "時点の水準 Before",
        ["ISaveHook.AfterSaveAsync"] = "時点の水準 After",
        ["EntityBaseCore.MarkRemoved"] = "手の水準 Remove",
        ["EntityBaseCore.MarkUpdated"] = "手の水準 EditMarked",
        ["EntityBaseCore.MarkAdded"] = "手の水準 AddChild（足す子の印）",
        ["EntityBaseCore.MarkUnchanged"] = "別の総当たり SaveHookUnmarks の手",
        ["SaveHookDecision.Proceed"] = "どの組も続ける",
        ["SaveHookDecision.Skip"] = "作らない形 skipping-hook",
        ["ISaveHookContext.ExecuteSqlAsync"] = "作らない形 session-writes",
        ["ISaveHookContext.WriteBinaryColumnAsync"] = "作らない形 session-writes",
        ["ISaveHookContext.WriteBinaryColumnFromFileAsync"] = "作らない形 session-writes",
    };

    [Fact(DisplayName = "[Save フック] フックと行の状態の口は、どれも網が扱いを決めている")]
    public void Surface_IsDecidedForEveryMember()
    {
        var members = NamesOf<RowState>()
            .Concat(NamesOf<SaveOperation>())
            .Concat(MethodsOf(typeof(ISaveHook<>), "ISaveHook", _ => true))
            .Concat(MethodsOf(typeof(ISaveHookContext), nameof(ISaveHookContext), _ => true))
            .Concat(
                MethodsOf(
                    typeof(EntityBaseCore),
                    nameof(EntityBaseCore),
                    name => name.StartsWith("Mark", StringComparison.Ordinal)
                )
            )
            .Concat(
                typeof(SaveHookDecision)
                    .GetMembers(
                        BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly
                    )
                    .Where(member => member is not MethodInfo { IsSpecialName: true })
                    .Select(member => $"{nameof(SaveHookDecision)}.{member.Name}")
            );
        members.Distinct().Should().BeEquivalentTo(Surface.Keys);

        static IEnumerable<string> NamesOf<TEnum>()
            where TEnum : struct, Enum =>
            Enum.GetNames<TEnum>().Select(name => $"{typeof(TEnum).Name}.{name}");

        static IEnumerable<string> MethodsOf(Type type, string label, Func<string, bool> picks) =>
            type.GetMethods()
                .Where(method => !method.IsSpecialName && picks(method.Name))
                .Select(method => $"{label}.{method.Name}");
    }

    [Fact(
        DisplayName = "[Save フック] フックが行を変えた保存は、同じ変更を手で入れた保存・ほかの実装先・続けた保存と合う"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    public async Task Save_TreatsHookEditsLikeHandEdits()
    {
        var clock = Stopwatch.StartNew();
        var plan = SeedSource.Resolve(SaveHookGrid.Seeds);
        plan.WriteWarnings(output);
        var coverage = new CoverageCounter(SaveHookGridDimensions.Table);
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        var failures = new List<EngineFailure>();
        var counts = new Dictionary<string, KnownSpread>();
        var excused = new Dictionary<HookExcuse, int>();
        var judged = new Dictionary<HookJudgement, int>();
        var cases = 0;
        using var log = SaveAnswerLog.Open("hooks-moves");

        foreach (
            var world in plan
                .Seeds.SelectMany(seed =>
                    SaveHookGrid.CasesOf(seed).Select(hookCase => (Seed: seed, Case: hookCase))
                )
                .GroupBy(item => item.Case.Shape with { Array = false })
        )
        {
            await using var hooks = HookWorld.Create(world.Key);

            foreach (var (seed, hookCase) in world)
            {
                cases++;
                coverage.Observe(SaveHookGridDimensions.Assign(hookCase));
                var verdict = await SaveHookGridJudge.RunAsync(
                    hooks,
                    hookCase,
                    log,
                    TestContext.Current.CancellationToken
                );

                foreach (var judgement in verdict.Judged)
                {
                    judged[judgement] = judged.GetValueOrDefault(judgement) + 1;
                }

                foreach (var excuse in verdict.Excused)
                {
                    excused[excuse] = excused.GetValueOrDefault(excuse) + 1;
                }

                foreach (var mismatch in verdict.Mismatches)
                {
                    Collect(mismatch, seed);
                }
            }
        }

        output.WriteLine(
            $"組 {cases}・判定 {string.Join(", ", judged.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"))}・{clock.ElapsedMilliseconds} ms・外した判定：{string.Join(", ", excused.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"))}"
        );
        var known = SaveHookGridKnownFailures.Set.Classify(failures, plan);

        foreach (var group in known.Matched.GroupBy(match => match.Entry.Finding))
        {
            output.WriteLine(
                $"{group.Key}：{group.Sum(match => counts[match.Failure.Signature].Count)} 件"
            );

            foreach (var match in group)
            {
                output.WriteLine(
                    $"  {counts[match.Failure.Signature].Count} {match.Failure.Signature}"
                );
            }

            output.WriteLine($"  例 {group.First().Failure.Detail}");
        }

        known.AssertClean("Save フックが行を変える保存", report);

        // 種を 1 つだけ流し直すときは、最初の種だけが作る組と、種の全部で埋まる網羅が無い
        if (plan.IsSingle)
        {
            return;
        }

        // 狭め過ぎた判定が何も見ないまま緑になるのを防ぐ
        judged.Keys.Should().BeEquivalentTo(Enum.GetValues<HookJudgement>());

        if (plan is { IsDefaultCount: true, Profile: EngineProfile.Regular })
        {
            KnownSpread.AssertDeclared(known.Matched, counts, SaveHookGridKnownFailures.Spreads);
        }

        if (plan.IsDefaultCount)
        {
            excused.Keys.Should().BeEquivalentTo(Enum.GetValues<HookExcuse>());
        }

        var gaps = coverage.Report();
        gaps.WriteSummary(output);
        gaps.AssertGaps(
            CoverageGap.Set(EngineIds.GeneratedRuntime, []),
            SaveHookGridKnownFailures.Scope,
            output: output
        );

        // 原因・実装先・判定・違いの種類ごとに、件数と最初の 1 件だけを持つ
        void Collect(HookMismatch mismatch, int seed)
        {
            var signature =
                $"{HookCauses.Of(mismatch)} {mismatch.Backend} {mismatch.Judgement} {mismatch.Difference}";
            counts[signature] = counts
                .GetValueOrDefault(signature)
                .With($"{signature}|{mismatch.Case}|{mismatch.Expected}|{mismatch.Actual}");

            if (counts[signature].Count > 1)
            {
                return;
            }

            var failure = new EngineFailure(
                SaveHookGridKnownFailures.Scope,
                signature,
                $"{mismatch.Case} ｜ 期待：{mismatch.Expected} ｜ 実際：{mismatch.Actual}",
                seed,
                mismatch
            );
            failures.Add(failure);
            report.Add(failure, plan.ReproductionFor(seed));
        }
    }
}
