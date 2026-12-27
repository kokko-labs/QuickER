using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>要約が示したリレーションの名前で、選ぶ引数が 1 本に決まることを両ホストで検証するテストクラス</summary>
public sealed class ToolNameFormTests(ITestOutputHelper output)
{
    [Fact(
        DisplayName = "ツールの定義の constraint_name は、どれもリレーションを選ぶ引数か、選ばない理由を持つ"
    )]
    public void ConstraintNameArguments_AreDeclared() =>
        ToolNameFormGrid
            .ConstraintNameArguments()
            .Should()
            .BeEquivalentTo(
                ToolNameFormGrid.SelectingArguments.Concat(ToolNameFormGrid.OtherArguments.Keys)
            );

    [Fact(
        DisplayName = "2 本のリレーションの種類と名前の形の普段の組で、示された名前は選ぶ引数のどれでもその 1 本に決まる"
    )]
    public void ShownNames_SelectExactlyOneLine()
    {
        var coverage = new CoverageCounter(ToolNameFormGrid.Table);
        var (known, spreads, report) = Judge(
            Enum.GetValues<ToolHostKind>().Select(host => (host, ToolNameFormGrid.Regular(host))),
            coverage
        );

        known.AssertClean("示された名前で選ぶ", report);
        KnownSpread.AssertDeclared(known.Matched, spreads, ToolNameFormKnownFailures.Spreads);
        coverage
            .Report()
            .AssertGaps(
                CoverageGap.Set(EngineIds.DiagramEdit, []),
                ToolNameFormGrid.Scope,
                output: output
            );
    }

    /// <remarks>
    /// 普段は先頭の数組だけを流し、新しい失敗が無いことだけを見る。既知の失敗の「起きない」と当たる組の集まりは、
    /// 夜間だけの組を全部流したときに照合する。
    /// </remarks>
    [Fact(
        DisplayName = "2 本のリレーションの種類と名前の形の夜間だけの組で、示された名前は選ぶ引数のどれでもその 1 本に決まる"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    public void ShownNames_SelectExactlyOneLine_NightlyCases()
    {
        var plan = SeedSource.Resolve(ToolNameFormGrid.NightlySeeds);
        plan.WriteWarnings();
        var cases = plan
            .Seeds.Where(seed => seed < ToolNameFormGrid.Nightly.Count)
            .Select(seed => ToolNameFormGrid.Nightly[seed])
            .ToList();
        var (known, spreads, report) = Judge(
            [(ToolHostKind.File, cases)],
            new CoverageCounter(ToolNameFormGrid.Table)
        );

        if (cases.Count < ToolNameFormGrid.Nightly.Count)
        {
            known.Unknown.Should().BeEmpty();
            return;
        }

        known.AssertClean("示された名前で選ぶ（夜間だけの組）", report);
        KnownSpread.AssertDeclared(
            known.Matched,
            spreads,
            ToolNameFormKnownFailures.NightlySpreads
        );
    }

    /// <summary>組を流し、既知の失敗と照合する</summary>
    private (KnownReport Known, Dictionary<string, KnownSpread> Spreads, EngineReport Report) Judge(
        IEnumerable<(ToolHostKind Host, IEnumerable<ToolNameCase> Cases)> hosts,
        CoverageCounter coverage
    )
    {
        var report = new EngineReport(EngineIds.DiagramEdit);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var culture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        try
        {
            foreach (var (host, hostCases) in hosts)
            {
                var watch = Stopwatch.StartNew();
                var cases = hostCases.ToList();

                foreach (var (nameCase, problems) in cases.Zip(RunAll(host, cases)))
                {
                    coverage.Observe(ToolNameFormGrid.Assign(nameCase));

                    foreach (var problem in problems)
                    {
                        var signature = $"{nameCase}：{problem.Tool} {problem.Line} 本目";
                        var failure = new EngineFailure(
                            ToolNameFormGrid.Scope,
                            signature,
                            $"{signature} ｜ {problem.Detail}",
                            Source: problem
                        );
                        failures.Add(failure);
                        spreads.Add(signature, default(KnownSpread).With(failure.Detail));
                        report.Add(failure, "同じテストを流す（決定的）");
                    }
                }

                output.WriteLine($"{host}：{cases.Count} 組・{watch.Elapsed.TotalSeconds:F1} 秒");
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }

        var known = ToolNameFormKnownFailures.Set.Classify(
            failures,
            scope => scope == ToolNameFormGrid.Scope
        );

        foreach (
            var group in known
                .Unknown.Select(failure => (ToolNameProblem)failure.Source!)
                .GroupBy(problem =>
                    (
                        problem.Tool,
                        problem.Detail,
                        problem.Case.Reversed,
                        First: problem.Case.First.Kind,
                        Second: problem.Case.Second.Kind
                    )
                )
        )
        {
            output.WriteLine(
                $"  {group.Key}：{group.Count()} 件（{string.Join(",", group.Select(p => $"{p.Case.First.Form}+{p.Case.Second.Form}").Distinct())}）"
            );
        }

        return (known, spreads, report);
    }

    /// <summary>全部の組を流し、組の並びで返す</summary>
    /// <remarks>
    /// MCP のホストは呼び出しごとに図のファイルを開いて書くので、組を並べて流す（図のファイルは組ごとに別）。
    /// 内蔵チャットのホストは ViewModel を動かすので、このスレッドで流す。
    /// </remarks>
    private static IEnumerable<IReadOnlyList<ToolNameProblem>> RunAll(
        ToolHostKind host,
        IReadOnlyList<ToolNameCase> cases
    )
    {
        if (host == ToolHostKind.Gui)
        {
            return cases.Select(ToolNameFormGrid.Run);
        }

        var results = new IReadOnlyList<ToolNameProblem>[cases.Count];
        Parallel.For(
            0,
            cases.Count,
            new ParallelOptions { MaxDegreeOfParallelism = 4 },
            i => results[i] = ToolNameFormGrid.Run(cases[i])
        );

        return results;
    }
}
