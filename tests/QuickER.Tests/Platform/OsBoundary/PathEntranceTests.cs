using AwesomeAssertions;
using QuickER.Tests.AI.Mock;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Platform.OsBoundary;

/// <summary>パスの入口の表（<see cref="PathEntranceRows"/>）を流す</summary>
public sealed class PathEntranceTests
{
    private static readonly KnownCaseLedger Ledger = new("PathEntrances", MockKnownFailures.Paths);

    /// <summary>行の Id</summary>
    public static TheoryData<string> RowIds => PathEntranceRows.Table.Ids();

    /// <summary>行を流す（結果の種類の照合と、元のテストの表明）</summary>
    [Theory(DisplayName = "OS との境界: パスの入口の表の行")]
    [MemberData(nameof(RowIds))]
    public void Row_Holds(string id) =>
        Ledger.Run(id, () => PathEntranceRunner.Run(PathEntranceRows.Table[id].Input));

    /// <summary>既知の失敗の一覧が、実在する行だけを指す</summary>
    [Fact(DisplayName = "OS との境界: パスの入口の表の既知の失敗は、どれも実在する行を指す")]
    public void KnownFailures_PointToRows() =>
        Ledger.Ids.Except(PathEntranceRows.Table.Select(row => row.Id)).Should().BeEmpty();

    /// <summary>全行を流して網羅を数え、網羅しない組の一覧と照合する</summary>
    [Fact(DisplayName = "OS との境界: パスの入口の表の網羅は一覧と一致する")]
    public void Coverage_MatchesGaps()
    {
        var counter = new CoverageCounter(PathEntranceDimensions.Table);

        foreach (var row in PathEntranceRows.Table)
        {
            Ledger.Run(row.Id, () => PathEntranceRunner.Run(row.Input));
            PathEntranceDimensions.Observe(counter, row.Input);
        }

        var report = counter.Report();
        report.WriteSummary();
        report.AssertGaps(PathEntranceDimensions.Gaps, PathEntranceDimensions.Scope);
    }
}
