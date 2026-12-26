using System.Globalization;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using QuickER.Mcp;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>
/// ツールの答えの文だけを読む AI が、読んだ定義を失わずに書き戻せることを両ホストで検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 表明は 3 つ（<see cref="ToolRoundTripRows"/>）：答えの文から組んだ引数を書き戻すと保存の形が 1 バイトも変わらない・
/// 成功と答えた呼び出しの引数は図に入るか答えが名指しする・ツールで作れるリレーションは示された名前で直して消せる。
/// </para>
/// <para>
/// 内蔵チャットは中立の表示言語で流し、両ホストを同じ読み手（<see cref="ToolAnswerReader"/>）で読む。日本語の表示で引数の綴りの印が
/// 残ることは <see cref="JapaneseListing_KeepsArgumentSpellings"/> が見る。
/// </para>
/// </remarks>
public sealed class ToolRoundTripTests
{
    private static readonly KnownCaseLedger Ledger = new(
        "ToolRoundTrip",
        ToolRoundTripKnownFailures.Entries
    );

    /// <summary>日本語の一覧の照合のケース</summary>
    private const string JapaneseListingCase = "japanese-listing";

    /// <summary>行の Id × ホスト</summary>
    public static TheoryData<string, ToolHostKind> Cases
    {
        get
        {
            var data = new TheoryData<string, ToolHostKind>();

            foreach (var row in ToolRoundTripRows.All())
            {
                foreach (var host in Enum.GetValues<ToolHostKind>())
                {
                    data.Add(row.Id, host);
                }
            }

            return data;
        }
    }

    [Theory(
        DisplayName = "ツールの答えだけを読んで書き戻すと図が変わらず、渡した値は図に入るか名指しされ、示された名前で選べる"
    )]
    [MemberData(nameof(Cases))]
    public void Row_Holds(string id, ToolHostKind host) =>
        InUiCulture(
            CultureInfo.InvariantCulture,
            () =>
                Ledger.Run(
                    $"{id}/{host}",
                    () =>
                        ToolRoundTripSettledLosses.Run(
                            id,
                            () => ToolRoundTripRows.All().Single(row => row.Id == id).Run(host)
                        )
                )
        );

    [Fact(DisplayName = "ツールの往復の既知の失敗は、どれも実在する行を指す")]
    public void KnownFailures_PointToRows() =>
        Ledger
            .Ids.Except(
                ToolRoundTripRows
                    .All()
                    .Select(row => row.Id)
                    .Append(JapaneseListingCase)
                    .SelectMany(id => Enum.GetNames<ToolHostKind>().Select(host => $"{id}/{host}"))
            )
            .Should()
            .BeEmpty();

    [Fact(DisplayName = "断る行と決まりとして変えない差の宣言は、どれも実在する行を指す")]
    public void Declarations_PointToRows() =>
        ToolRoundTripRefusals
            .Declared.Keys.Concat(ToolRoundTripSettledLosses.Rows.Keys)
            .Except(ToolRoundTripRows.All().Select(row => row.Id))
            .Should()
            .BeEmpty();

    [Theory(DisplayName = "日本語の一覧でも、印と Include の端は set_query の引数の綴りで出る")]
    [InlineData(ToolHostKind.Gui)]
    [InlineData(ToolHostKind.File)]
    public void JapaneseListing_KeepsArgumentSpellings(ToolHostKind host) =>
        InUiCulture(
            new CultureInfo("ja-JP"),
            () =>
                Ledger.Run(
                    $"{JapaneseListingCase}/{host}",
                    () => ToolRoundTripRows.ExpectArgumentSpellings(host)
                )
        );

    [Theory(
        DisplayName = "書き込むツールの引数は、どれも答えの文から読めるか、読めない理由を宣言している"
    )]
    [InlineData(ToolHostKind.Gui)]
    [InlineData(ToolHostKind.File)]
    public void WritableArguments_AreReadableFromAnswers(ToolHostKind host) =>
        InUiCulture(
            CultureInfo.InvariantCulture,
            () =>
            {
                var readable = ToolRoundTripRows.ReadablePaths(host);
                var writable = ToolRoundTripRows.WritablePaths();
                var declared = ToolRoundTripKnownFailures.UnreadableArguments;
                var unreadable = writable.Except(readable).Order(StringComparer.Ordinal);

                string.Join("\n", unreadable)
                    .Should()
                    .Be(
                        string.Join("\n", declared.Keys.Order(StringComparer.Ordinal)),
                        "書けるのに読めない項目は書き戻すと消える。読めるようになった項目は宣言から消す"
                    );
            }
        );

    [Fact(
        DisplayName = "書き込むツールの引数は、どれも省いた書き換えの行を持つか、持たない理由を宣言している"
    )]
    public void WritableArguments_HaveOmissionRows() =>
        ToolRoundTripRows
            .WritablePaths()
            .Except(ToolRoundTripRows.OmittedPaths())
            .Should()
            .BeEquivalentTo(ToolRoundTripKnownFailures.NotOmitted.Keys);

    [Theory(
        DisplayName = "改行を受け付ける引数は宣言した分だけで、どれも書き戻しで消えないか、消える決まりを宣言している"
    )]
    [InlineData(ToolHostKind.Gui)]
    [InlineData(ToolHostKind.File)]
    public void LineBreakArguments_AreDeclared(ToolHostKind host) =>
        ToolRoundTripRows
            .LineBreakPaths(host)
            .Should()
            .BeEquivalentTo(ToolRoundTripKnownFailures.LineBreakArguments.Keys);

    private static void InUiCulture(CultureInfo culture, Action body)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = culture;

        try
        {
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
