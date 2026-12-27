using System.Diagnostics;
using AwesomeAssertions;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>名前の形が、形式の出力と図のファイルで黙って失われないことを検証するテストクラス</summary>
public sealed class FormatNameFormTests(ITestOutputHelper output)
{
    [Fact(
        DisplayName = "名前の形の全部の組で、形式の出力は断るか告知するか同じ図に戻り、図のファイルは null の名前だけを断る"
    )]
    public void EveryForm_IsRefusedNotifiedOrKept()
    {
        var coverage = new CoverageCounter(FormatNameFormGrid.Table);
        var report = new EngineReport(EngineIds.FormatRoundTrip);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var watch = Stopwatch.StartNew();
        var cases = 0;

        foreach (var formatCase in FormatNameFormGrid.All())
        {
            cases++;
            coverage.Observe(FormatNameFormGrid.Assign(formatCase));

            if (FormatNameFormGrid.Run(formatCase) is not { } problem)
            {
                continue;
            }

            var failure = new EngineFailure(
                FormatNameFormGrid.Scope,
                formatCase.ToString(),
                $"{formatCase} ｜ {problem}",
                Source: new FormatNameFormProblem(formatCase, problem)
            );
            failures.Add(failure);
            spreads.Add(failure.Signature, default(KnownSpread).With(failure.Detail));
            report.Add(failure, "同じテストを流す（決定的）");
        }

        output.WriteLine($"{cases} 組・{watch.Elapsed.TotalSeconds:F1} 秒");

        // 判定役の確かめ：名前を持つ組は食い違わない（出力の文字の読み違いを、既知の失敗の条件が隠さないようにする）
        failures
            .Where(failure =>
                !NameForms.IsBlank(((FormatNameFormProblem)failure.Source!).Case.Form)
            )
            .Select(failure => failure.Detail)
            .Should()
            .BeEmpty();
        var known = FormatNameFormKnownFailures.Set.Classify(
            failures,
            scope => scope == FormatNameFormGrid.Scope
        );

        foreach (var failure in known.Unknown)
        {
            output.WriteLine($"  {failure.Detail}");
        }

        known.AssertClean("名前の形", report);
        KnownSpread.AssertDeclared(known.Matched, spreads, FormatNameFormKnownFailures.Spreads);
        coverage
            .Report()
            .AssertGaps(
                CoverageGap.Set(EngineIds.FormatRoundTrip, []),
                FormatNameFormGrid.Scope,
                output: output
            );
    }
}
