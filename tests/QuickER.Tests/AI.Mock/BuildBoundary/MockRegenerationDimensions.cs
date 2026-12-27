using QuickER.AI;
using QuickER.Tests.AI.Mock.Agents;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.Mock.BuildBoundary;

/// <summary>前の回の終わり方（次元表の因子 Ending の水準）</summary>
internal enum RegenerationEnding
{
    /// <summary>最終ビルドの前の確認を断った</summary>
    Declined,

    /// <summary>確認の手段が無かった</summary>
    Unwired,

    /// <summary>利用者が中断した</summary>
    Canceled,

    /// <summary>全体の時間切れになった</summary>
    TimedOut,

    /// <summary>UI の成果物が無かった</summary>
    NoArtifacts,

    /// <summary>実行器が例外を投げた（成果物なし）</summary>
    AgentFailed,

    /// <summary>実行器の途中でアプリのプロセスが終わった</summary>
    ProcessKilled,

    /// <summary>記録を持たない版で生成した（跡だけがある）</summary>
    NoRecord,

    /// <summary>記録が読めない</summary>
    BrokenRecord,

    /// <summary>確認を承認し、ビルドが成功した</summary>
    Approved,

    /// <summary>確認を承認し、ビルドが失敗した</summary>
    ApprovedBuildFailed,

    /// <summary>確認を承認し、ビルドが時間切れになった</summary>
    ApprovedBuildTimedOut,

    /// <summary>UI のファイルだけを書いて成功した（確認に出すものが無い対照）</summary>
    UiOnly,
}

/// <summary>同じ出力フォルダへ続けて生成する表の次元表・網羅しない組の一覧・台帳の行</summary>
/// <remarks>1 ケース＝（前の回の終わり方, 次の回の接続方式, ターゲット）。全部の組を流す。</remarks>
internal static class MockRegenerationDimensions
{
    /// <summary>網羅しない組の照合の範囲</summary>
    public const string Scope = "mock-regeneration";

    /// <summary>前の回の終わり方</summary>
    public const string Ending = "Ending";

    /// <summary>次の回の接続方式</summary>
    public const string Next = "Next";

    /// <summary>生成ターゲット</summary>
    public const string Target = "Target";

    /// <summary>次元表（3 つの因子の組まで網羅する）</summary>
    public static DimensionTable Table =>
        new(
            EngineIds.Ai,
            [
                new Factor(
                    Ending,
                    Enum.GetValues<RegenerationEnding>()
                        .Select(ending => new Level(ending.ToString()))
                        .ToList(),
                    "前の回の終わり方"
                ),
                new Factor(
                    Next,
                    Enum.GetValues<ErChatBackendKind>()
                        .Select(backend => new Level(backend.ToString()))
                        .ToList(),
                    "次の回の接続方式"
                ),
                new Factor(
                    Target,
                    MockAgentTarget.All.Select(target => new Level(target.Name)).ToList(),
                    "生成ターゲット"
                ),
            ],
            [new FactorGroup(Ending, Next, Target)]
        );

    /// <summary>網羅しない組の一覧（無い）</summary>
    public static CoverageGapSet Gaps => CoverageGap.Set(EngineIds.Ai, []);

    /// <summary>流すケースの全部</summary>
    public static IReadOnlyList<(
        RegenerationEnding Ending,
        ErChatBackendKind Next,
        string Target
    )> Cases =>
        [
            .. from ending in Enum.GetValues<RegenerationEnding>()
            from next in Enum.GetValues<ErChatBackendKind>()
            from target in MockAgentTarget.All
            select (ending, next, target.Name),
        ];

    /// <summary>1 ケースを数える</summary>
    public static void Observe(
        CoverageCounter counter,
        (RegenerationEnding Ending, ErChatBackendKind Next, string Target) item
    ) =>
        counter.Observe(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Ending] = item.Ending.ToString(),
                [Next] = item.Next.ToString(),
                [Target] = item.Target,
            }
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor =>
        new(
            EngineIds.Ai,
            "MockRegeneration",
            "モックプロジェクトを同じ出力フォルダへ続けて生成する表（前の回の終わり方 × 次の回の接続方式 × ターゲットと、残り・利用者のファイル・フォルダの指し方の行）",
            Table,
            Cases.Count + MockRegenerationRows.Table.Count,
            [
                "tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationContext.cs",
                "tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationDimensions.cs",
                "tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationRows.cs",
                "tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationTests.cs",
            ],
            [
                "src/QuickER.AI.Mock/IMockProjectGenerator.cs",
                "src/QuickER.AI.Mock/MockGenerationRecordStore.cs",
                "src/QuickER.AI.Mock/MockGenerationStartReview.cs",
                "src/QuickER.AI.Mock/MockProjectConfirmation.cs",
                "src/QuickER.AI.Mock/MockProjectAgentRunner.cs",
                "src/QuickER.AI.Mock/MockProjectBuildBoundary.cs",
                "src/QuickER.AI.Mock/ApiKeyMockProjectAgent.cs",
            ]
        );
}
