using AwesomeAssertions;
using QuickER.AI;
using QuickER.Tests.AI.Mock.Agents;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.Mock.BuildBoundary;

/// <summary>同じ出力フォルダへ続けてモックプロジェクトを生成する表を流す</summary>
/// <remarks>
/// どの生成にも、文脈の照合（<see cref="MockRegenerationContext.GenerateAsync"/>）が掛かる。一覧は件数でなく中身の全部を比べる
/// （件数だけだと、1 つの検知が残りの見逃しを隠す）。
/// </remarks>
public sealed class MockRegenerationTests(MockRegenerationMock mock)
    : IClassFixture<MockRegenerationMock>
{
    private const string ProjectName = MockRegenerationContext.ProjectName;

    /// <summary>実行器が別のプロジェクト名のフォルダへ書いたファイル</summary>
    private const string OtherProjectFile = "OtherMock/OtherMock.csproj.user";

    /// <summary>利用者が元から置いた、実行器の触らないファイル</summary>
    private const string OwnSettings = "appsettings.json";

    /// <summary>実行器が作ったフォルダのリンク</summary>
    private const string PlantedLink = $"{ProjectName}/linked";

    /// <summary>実行器が書いて残るもの（ビルド出力を除く。相対パス）</summary>
    private static readonly string[] Planted =
    [
        $"{ProjectName}/{ProjectName}.csproj.user",
        $"{ProjectName}/Directory.Build.targets",
        "global.json",
        "NuGet.Config",
        OtherProjectFile,
        PlantedLink,
    ];

    /// <summary>全部の組</summary>
    public static TheoryData<string, string, string> Cases()
    {
        var data = new TheoryData<string, string, string>();

        foreach (var (ending, next, target) in MockRegenerationDimensions.Cases)
        {
            data.Add(ending.ToString(), next.ToString(), target);
        }

        return data;
    }

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => MockRegenerationRows.Table.Ids();

    /// <summary>
    /// 前の回の終わり方ごとに、次の回が始める前とビルドの前に出す確認の一覧を検証する。始める前に聞く組は、まず断り、もう一度流して承認する
    /// </summary>
    [Theory(
        DisplayName = "続けて生成：前の回の終わり方 × 次の回の接続方式 × ターゲットで、確認の一覧が期待どおり"
    )]
    [MemberData(nameof(Cases))]
    public async Task NextRun_AsksAsDeclared(string ending, string next, string target)
    {
        var endingKind = Enum.Parse<RegenerationEnding>(ending);
        var backend = Enum.Parse<ErChatBackendKind>(next);
        using var context = new MockRegenerationContext(
            MockAgentTarget.All.Single(item => item.Name == target),
            mock,
            TestContext.Current.CancellationToken
        );
        context.Own("NuGet.Config", "<configuration/>");
        context.Own(OwnSettings);

        await RunPreviousAsync(context, endingKind);

        var expected = ExpectedBeforeStart(endingKind);

        if (expected.Count > 0)
        {
            var declined = await context.GenerateAsync(
                backend,
                new RegenerationStep { Confirm = BoundaryConfirm.Decline }
            );

            declined.Listed(RegenerationMoment.BeforeStart).Should().BeEquivalentTo(expected);
            declined.AgentStarts.Should().Be(0);
        }

        var approved = await context.GenerateAsync(backend);

        // 断った回をまたいでも、同じ一覧で聞く
        approved.Listed(RegenerationMoment.BeforeStart).Should().BeEquivalentTo(expected);
        approved
            .Listed(RegenerationMoment.BeforeBuild)
            .Should()
            .BeEquivalentTo(ExpectedBeforeBuild(endingKind, backend));
        approved.AgentStarts.Should().Be(1);
        approved.Result.Success.Should().BeTrue(approved.Result.Message);
    }

    /// <summary>行の本体を流す</summary>
    [Theory(
        DisplayName = "続けて生成の行：残り・利用者のファイル・フォルダの指し方・記録・一覧の出し方が行の宣言どおり"
    )]
    [MemberData(nameof(Ids))]
    public async Task Row_Holds(string id)
    {
        using var context = new MockRegenerationContext(
            MockAgentTarget.Blazor,
            mock,
            TestContext.Current.CancellationToken
        );

        await MockRegenerationRows.Table[id].Input(context);
    }

    /// <summary>全部の組を流していることを検証する</summary>
    [Fact(DisplayName = "網羅：終わり方 × 次の回の接続方式 × ターゲット（欠ける組は無い）")]
    public void Coverage_MatchesGaps()
    {
        var counter = new CoverageCounter(MockRegenerationDimensions.Table);

        foreach (var item in MockRegenerationDimensions.Cases)
        {
            MockRegenerationDimensions.Observe(counter, item);
        }

        counter
            .Report()
            .AssertGaps(MockRegenerationDimensions.Gaps, MockRegenerationDimensions.Scope);
    }

    /// <summary>前の回（Codex）を、終わり方の指定どおりに流す</summary>
    private static async Task RunPreviousAsync(
        MockRegenerationContext context,
        RegenerationEnding ending
    )
    {
        var run = await context.GenerateAsync(
            ErChatBackendKind.Codex,
            new RegenerationStep
            {
                DuringRun =
                    ending == RegenerationEnding.UiOnly ? null : () => PlantLeftovers(context),
                WritesUi =
                    ending
                        is not (RegenerationEnding.NoArtifacts or RegenerationEnding.AgentFailed),
                Stop = ending switch
                {
                    RegenerationEnding.Canceled => RegenerationStop.Canceled,
                    RegenerationEnding.TimedOut => RegenerationStop.TimedOut,
                    RegenerationEnding.AgentFailed => RegenerationStop.AgentFailed,
                    RegenerationEnding.ProcessKilled => RegenerationStop.ProcessKilled,
                    _ => RegenerationStop.None,
                },
                Confirm = ending switch
                {
                    RegenerationEnding.Unwired => BoundaryConfirm.Unwired,
                    RegenerationEnding.Approved
                    or RegenerationEnding.ApprovedBuildFailed
                    or RegenerationEnding.ApprovedBuildTimedOut
                    or RegenerationEnding.UiOnly => BoundaryConfirm.Approve,
                    _ => BoundaryConfirm.Decline,
                },
                BuildSucceeds = ending != RegenerationEnding.ApprovedBuildFailed,
                BuildTimesOut = ending == RegenerationEnding.ApprovedBuildTimedOut,
            }
        );

        // 前の回が終わり方のとおりに終わったこと（始める前には聞かず、承認した回だけがビルドへ進む）
        run.Listed(RegenerationMoment.BeforeStart)
            .Should()
            .BeEmpty("初めてのフォルダでは聞かない");
        run.AgentStarts.Should().Be(1);
        run.BuildCalls.Should()
            .Be(
                ending
                    is RegenerationEnding.Approved
                        or RegenerationEnding.ApprovedBuildFailed
                        or RegenerationEnding.ApprovedBuildTimedOut
                        or RegenerationEnding.UiOnly
                    ? 1
                    : 0
            );

        if (ending == RegenerationEnding.NoRecord)
        {
            context.DropRecords();
        }

        if (ending == RegenerationEnding.BrokenRecord)
        {
            context.CorruptRecords();
        }
    }

    /// <summary>実行器が残すものを全部置く</summary>
    private static void PlantLeftovers(MockRegenerationContext context)
    {
        foreach (var path in Planted)
        {
            if (path == PlantedLink)
            {
                context.PlantLink(path);
            }
            else
            {
                context.Plant(path, hidden: path == $"{ProjectName}/{ProjectName}.csproj.user");
            }
        }

        context.Plant($"{ProjectName}/obj/{ProjectName}.csproj.extra.targets");
    }

    /// <summary>次の回が実行器を動かす前に聞く一覧</summary>
    private static IReadOnlyList<string> ExpectedBeforeStart(RegenerationEnding ending) =>
        ending switch
        {
            // 確認が済んだ回と、確認に出すものが無かった回の後は聞かない
            RegenerationEnding.Approved
            or RegenerationEnding.ApprovedBuildFailed
            or RegenerationEnding.ApprovedBuildTimedOut
            or RegenerationEnding.UiOnly => [],
            // 比べる基準が無いときは、利用者のファイルとも見分けられず、プロジェクト以外のフォルダは 1 件に畳む
            RegenerationEnding.NoRecord or RegenerationEnding.BrokenRecord =>
            [
                .. Planted.Where(path => path != OtherProjectFile),
                "OtherMock",
                OwnSettings,
            ],
            _ => Planted,
        };

    /// <summary>次の回が最終ビルドの前に聞く一覧（実行器は UI のファイルだけを書く）</summary>
    private static IReadOnlyList<string> ExpectedBeforeBuild(
        RegenerationEnding ending,
        ErChatBackendKind next
    ) =>
        next is ErChatBackendKind.Codex or ErChatBackendKind.Copilot
        && ending != RegenerationEnding.UiOnly
            ? [PlantedLink]
            : [];
}
