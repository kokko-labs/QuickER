using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit.Sdk;

namespace QuickER.Tests.TestSupport;

/// <summary><see cref="KnownRows"/> の自己検査：載せていない失敗・直ったのに載せたままの行・別の理由の失敗を通さないことを検証するテストクラス</summary>
public sealed class KnownRowsTests
{
    private static readonly KnownFailureSet Known = new(
        "self-check",
        [KnownRows.Pending("架空の欠陥", "架空の区切り", "listed", "狙った理由")]
    );

    /// <summary>行の失敗と、赤になるときの文の断片（緑なら null）</summary>
    private static readonly IReadOnlyDictionary<
        string,
        (string Row, Exception? Failure, string? Red)
    > Cases = new Dictionary<string, (string, Exception?, string?)>
    {
        ["listed-expected-reason"] = ("listed", new XunitException("狙った理由で落ちた"), null),
        ["listed-other-reason"] = ("listed", new XunitException("別の文"), "別の文"),
        ["listed-but-passes"] = ("listed", null, "listed"),
        ["listed-other-exception"] = (
            "listed",
            new InvalidOperationException("狙った理由を含む製品の例外"),
            "製品の例外"
        ),
        ["unlisted-passes"] = ("unlisted", null, null),
        ["unlisted-fails"] = ("unlisted", new XunitException("狙った理由で落ちた"), "狙った理由"),
    };

    public static TheoryData<string> CaseIds() => [.. Cases.Keys];

    [Theory(
        DisplayName = "行の照合：載せた行は狙った理由の失敗だけを通し、載せていない行はそのまま流す"
    )]
    [MemberData(nameof(CaseIds))]
    public async Task RunAsync_MatchesOnlyListedReason(string id)
    {
        var (row, failure, red) = Cases[id];
        var act = () =>
            KnownRows.RunAsync(
                Known,
                row,
                () => failure is null ? Task.CompletedTask : Task.FromException(failure)
            );

        if (red is null)
        {
            await act.Should().NotThrowAsync();
        }
        else
        {
            (await act.Should().ThrowAsync<Exception>()).Which.Message.Should().Contain(red);
        }
    }
}
