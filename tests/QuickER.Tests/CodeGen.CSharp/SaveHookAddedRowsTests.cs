using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>Save フックの足した行に、ほかのフックが答える保存を、全部の実装先で検証するテストクラス</summary>
public sealed class SaveHookAddedRowsTests(ITestOutputHelper output)
{
    [Fact(
        DisplayName = "[Save フック] フックの足した行にも、ほかのフックの答え（通す・飛ばす・例外）がどの実装先でも同じに働く"
    )]
    public async Task Save_AppliesOtherHooksToRowsAddedByHooks()
    {
        var clock = Stopwatch.StartNew();
        var coverage = new CoverageCounter(SaveHookAddedRows.Table);
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var judged = new Dictionary<AddedRowJudgement, int>();
        var cases = 0;
        using var log = SaveAnswerLog.Open("hooks-added-rows");

        foreach (
            var world in SaveHookAddedRows
                .All()
                .GroupBy(hookCase => hookCase.Shape with { Array = false })
        )
        {
            await using var hooks = HookWorld.Create(world.Key);

            foreach (var hookCase in world)
            {
                cases++;
                coverage.Observe(SaveHookAddedRows.Assign(hookCase));

                foreach (
                    var mismatch in await SaveHookAddedRowsJudge.RunAsync(
                        hooks,
                        hookCase,
                        judgement => judged[judgement] = judged.GetValueOrDefault(judgement) + 1,
                        log,
                        TestContext.Current.CancellationToken
                    )
                )
                {
                    var failure = new EngineFailure(
                        SaveHookAddedRowsKnownFailures.Scope,
                        $"{mismatch.Case} {mismatch.Backend} {mismatch.Judgement}",
                        $"{mismatch.Case} {mismatch.Backend} {mismatch.Judgement} {mismatch.Difference} ｜ 期待：{mismatch.Expected} ｜ 実際：{mismatch.Actual}",
                        Source: mismatch
                    );
                    failures.Add(failure);
                    spreads.Add(failure.Signature, default(KnownSpread).With(failure.Detail));
                    report.Add(failure, "同じテストを流す（決定的）");
                }
            }
        }

        output.WriteLine(
            $"{cases} 組・{clock.Elapsed.TotalSeconds:F1} 秒・{string.Join(", ", judged.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"))}"
        );
        var known = SaveHookAddedRowsKnownFailures.Set.Classify(
            failures,
            scope => scope == SaveHookAddedRowsKnownFailures.Scope
        );

        foreach (
            var group in known
                .Unknown.Select(failure => (AddedRowMismatch)failure.Source!)
                .GroupBy(m =>
                    $"{m.Backend} {m.Judgement} {m.Difference} ／ {m.Case.Timing} {m.Case.Operation} {m.Case.Place}({m.Case.Target}) {m.Case.Added!.State} {m.Case.Added.Answer}"
                )
        )
        {
            output.WriteLine($"  新 {group.Count()} {group.Key}");
        }

        known.AssertClean("フックの足した行への答え", report);
        KnownSpread.AssertDeclared(known.Matched, spreads, SaveHookAddedRowsKnownFailures.Spreads);
        judged.Keys.Should().BeEquivalentTo(Enum.GetValues<AddedRowJudgement>());
        coverage
            .Report()
            .AssertGaps(
                CoverageGap.Set(EngineIds.GeneratedRuntime, []),
                SaveHookAddedRowsKnownFailures.Scope,
                output: output
            );
    }
}
