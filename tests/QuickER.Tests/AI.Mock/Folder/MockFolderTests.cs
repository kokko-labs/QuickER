using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.Mock.Folder;

/// <summary>モックフォルダの保存単位の表を流す</summary>
/// <remarks>
/// 各行の本体を組（<see cref="MockFolderHarness"/>）の手で流したあと、組がどの手の後にも見張った不変条件をまとめて表明する。
/// </remarks>
public sealed class MockFolderTests
{
    private static readonly KnownCaseLedger Ledger = new("MockFolder", MockKnownFailures.Folder);

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => MockFolderRows.Table.Ids();

    [Theory(DisplayName = "保存単位の行：手の列が行の期待どおりで、どの手の後も不変条件が成り立つ")]
    [MemberData(nameof(Ids))]
    public async Task Row_Holds(string id)
    {
        var scenario = MockFolderRows.Table[id].Input;
        using var harness = new MockFolderHarness();

        await Ledger.RunAsync(
            id,
            async () =>
            {
                await scenario.Body(harness);
                harness.AssertInvariants();
            }
        );
    }

    [Fact(DisplayName = "保存単位の表の既知の失敗は、どれも実在する行を指す")]
    public void KnownFailures_PointToRows() =>
        Ledger.Ids.Except(MockFolderRows.Table.Select(row => row.Id)).Should().BeEmpty();

    [Fact(DisplayName = "会話のツールの引数は、どれも省いたとき・null・空の決まりを宣言している")]
    public void ToolArguments_HaveOmissionRules() =>
        MockFolderDesignTools
            .GetDefinitions()
            .SelectMany(tool =>
                System
                    .Text.Json.JsonSerializer.SerializeToElement(tool.InputSchema)
                    .GetProperty("properties")
                    .EnumerateObject()
                    .Select(argument => $"{tool.Name}.{argument.Name}")
            )
            .Should()
            .BeEquivalentTo(MockFolderRows.OmissionRules.Keys);

    [Fact(DisplayName = "網羅：主な手の入口 × 結果（理由つきで外した組だけが欠ける）")]
    public void Coverage_MatchesGaps()
    {
        var counter = new CoverageCounter(MockFolderDimensions.Table);

        foreach (var row in MockFolderRows.Table)
        {
            MockFolderDimensions.Observe(counter, row.Input);
        }

        counter.Report().AssertGaps(MockFolderDimensions.Gaps, MockFolderDimensions.Scope);
    }
}
