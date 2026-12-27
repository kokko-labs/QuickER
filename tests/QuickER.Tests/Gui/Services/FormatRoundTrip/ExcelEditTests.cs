using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>利用者が手を入れた定義書を、取込が断るか見出しのとおりに読むことを検証するテストクラス</summary>
public sealed class ExcelEditTests(ITestOutputHelper output)
{
    [Theory(DisplayName = "判定役の自己検査：手を入れていない定義書を見出しで読むと、元の図と同じ")]
    [InlineData(true, "en")]
    [InlineData(true, "ja")]
    [InlineData(false, "en")]
    [InlineData(false, "ja")]
    public void Judge_ReadsUneditedWorkbook(bool isFilled, string culture)
    {
        var reading = ExcelEditGrid.ReadUnedited(isFilled, CultureInfo.GetCultureInfo(culture));

        reading.HasHeaders.Should().BeTrue();
        reading
            .Contents.Should()
            .BeEquivalentTo(
                ExcelContents.Of(ExcelEditGrid.Diagram(isFilled)),
                options => options.WithStrictOrdering()
            );
    }

    [Fact(DisplayName = "手を入れる列の範囲は、出力の見出しの行と同じ幅を持つ")]
    public void ColumnCounts_MatchExportedHeaders() =>
        Enum.GetValues<ExcelEditSheet>()
            .Select(ExcelEditGrid.LastHeaderColumn)
            .Should()
            .Equal(Enum.GetValues<ExcelEditSheet>().Select(ExcelEditGrid.ColumnCount));

    [Fact(
        DisplayName = "行・列・セルを消す・足す手の全部の組で、取込は断るか見出しの下の値のとおりに読む"
    )]
    public void EveryEdit_IsRefusedOrReadByHeaders()
    {
        var coverage = new CoverageCounter(ExcelEditGrid.Table);
        var report = new EngineReport(EngineIds.FormatRoundTrip);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var watch = Stopwatch.StartNew();
        var cases = 0;

        foreach (var isFilled in new[] { true, false })
        {
            foreach (var (edit, problem) in ExcelEditGrid.RunAll(isFilled))
            {
                cases++;
                coverage.Observe(ExcelEditGrid.Assign(edit));

                if (problem is null)
                {
                    continue;
                }

                var failure = new EngineFailure(
                    ExcelEditGrid.Scope,
                    edit.ToString(),
                    $"{edit} ｜ {problem}",
                    Source: new ExcelEditProblem(edit, problem)
                );
                failures.Add(failure);
                spreads.Add(failure.Signature, default(KnownSpread).With(failure.Detail));
                report.Add(failure, "同じテストを流す（決定的）");
            }
        }

        output.WriteLine($"{cases} 組・{watch.Elapsed.TotalSeconds:F1} 秒");
        var known = ExcelEditKnownFailures.Set.Classify(
            failures,
            scope => scope == ExcelEditGrid.Scope
        );

        foreach (
            var group in known
                .Unknown.Select(failure => (ExcelEditProblem)failure.Source!)
                .GroupBy(p => (p.Detail, p.Case.IsFilled, p.Case.Sheet, p.Case.Operation))
        )
        {
            output.WriteLine(
                $"  {group.Key}：{group.Count()} 件（{string.Join(",", group.Select(p => $"R{p.Case.Row}C{p.Case.Column}"))}）"
            );
        }

        known.AssertClean("手を入れた定義書", report);
        KnownSpread.AssertDeclared(known.Matched, spreads, ExcelEditKnownFailures.Spreads);
        coverage
            .Report()
            .AssertGaps(
                CoverageGap.Set(EngineIds.FormatRoundTrip, []),
                ExcelEditGrid.Scope,
                output: output
            );
    }
}
