using System.Diagnostics;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Provider;

/// <summary>名前の無い表・列・制約が DDL と同期で正しく扱われることを検証するテストクラス</summary>
public sealed class BlankNameTests(ITestOutputHelper output)
{
    /// <remarks>実 DB の同期（Integration の <c>BlankNameSyncTestsBase</c>）が、同期の後に消えた物を読む判定を確かめる。</remarks>
    [Fact(
        DisplayName = "判定役の自己検査：同期の先の図にも在る表・列・主キー・一意制約・外部キーが消えると名指しし、先の図に無い物は名指ししない"
    )]
    public void LostThings_NamesOnlyWhatShouldRemain()
    {
        var (before, target) = BlankNameGrid.Diagrams(
            new BlankNameCase(
                DialectNames.PostgreSql,
                BlankNameSubject.KeyColumn,
                NameForm.Empty,
                BlankNameEntry.SyncExistingTable,
                BlankNameRebuild.UniqueConstraint
            )
        );

        BlankNameGrid.LostThings(before, target, target).Should().BeEmpty();
        BlankNameGrid
            .LostThings(before, null, target)
            .Should()
            .Equal("主キー Child.id", "列 Child.id");
        BlankNameGrid
            .LostThings(before, target, new ErDiagram())
            .Should()
            .BeEquivalentTo(BlankNameGrid.Things(before).Except(["主キー Child.id", "列 Child.id"]))
            .And.Contain([
                "表 Other",
                "列 Other.master_id",
                "主キー Other.id",
                "一意制約 UQ_Keyed",
                "外部キー FK_Other_Master",
            ]);
    }

    [Fact(
        DisplayName = "名前の形の全部の組で、DDL と同期は空の識別子を書かず、断るか名指しするか既定の名前で作る"
    )]
    public async Task EveryForm_IsRefusedNamedOrBuilt()
    {
        var coverage = new CoverageCounter(BlankNameGrid.Table);
        var report = new EngineReport(EngineIds.Dialect);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var watch = Stopwatch.StartNew();
        var cases = 0;

        foreach (var blankCase in BlankNameGrid.All())
        {
            cases++;
            coverage.Observe(BlankNameGrid.Assign(blankCase));

            if (
                await BlankNameGrid.RunAsync(blankCase, TestContext.Current.CancellationToken)
                is not { } problem
            )
            {
                continue;
            }

            var failure = new EngineFailure(
                BlankNameGrid.Scope,
                blankCase.ToString(),
                $"{blankCase} ｜ {problem}",
                Source: new BlankNameProblem(blankCase, problem)
            );
            failures.Add(failure);
            spreads.Add(failure.Signature, default(KnownSpread).With(failure.Detail));
            report.Add(failure, "同じテストを流す（決定的）");
        }

        output.WriteLine($"{cases} 組・{watch.Elapsed.TotalSeconds:F1} 秒");

        // 判定役の確かめ：名前を持つ組は食い違わない（SQL の文字の読み違いを、既知の失敗の条件が隠さないようにする）
        failures
            .Where(failure => !NameForms.IsBlank(((BlankNameProblem)failure.Source!).Case.Form))
            .Select(failure => failure.Detail)
            .Should()
            .BeEmpty();
        var known = BlankNameKnownFailures.Set.Classify(
            failures,
            scope => scope == BlankNameGrid.Scope
        );

        foreach (
            var group in known
                .Unknown.Select(failure => (BlankNameProblem)failure.Source!)
                .GroupBy(p => (p.Detail, p.Case.Dialect, p.Case.Entry, p.Case.Subject))
        )
        {
            output.WriteLine(
                $"  {group.Key}：{group.Count()} 件（{string.Join(",", group.Select(p => $"{p.Case.Form}+{p.Case.Rebuild}"))}）"
            );
        }

        known.AssertClean("名前の形", report);
        KnownSpread.AssertDeclared(known.Matched, spreads, BlankNameKnownFailures.Spreads);
        coverage
            .Report()
            .AssertGaps(
                CoverageGap.Set(EngineIds.Dialect, []),
                BlankNameGrid.Scope,
                output: output
            );
    }
}
