using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration;

/// <summary>
/// Integration のテストの型の静的な初期化が、変異させる範囲の製品の振る舞いを走らせないことを検証するテストクラス
/// </summary>
/// <remarks>
/// 同期の計画の変異テストの範囲は Integration の同期計画の総当たりと期待の行も流すので、QuickER.Tests の
/// <c>StaticInitializationTests</c> と同じ規則をこのアセンブリの型にも掛ける。数え方と理由はそちらの remarks。
/// </remarks>
public sealed class StaticInitializationIntegrationTests
{
    /// <summary>テストの型の静的な初期化が走らせてよい変異させる範囲の振る舞い（理由つき）</summary>
    private static readonly IReadOnlyList<(string Call, string Reason)> Known =
    [
        (
            "QuickER.Provider: QuickER.Provider.CanonicalTypeToken::HasLengthArgument",
            "Compile リンクした DialectTypeRows が行の集合を製品の分類で選ぶ（理由は QuickER.Tests の StaticInitializationTests の一覧と同じ）"
        ),
    ];

    /// <summary>子のプロセスの入口（環境変数が無ければ何もしない）</summary>
    [Fact(
        DisplayName = "[Integration] 静的な初期化の探針：子のプロセスの入口（環境変数が無ければ何もしない）"
    )]
    public void ChildProcess_WritesCalls() =>
        StaticInitializationProbe.WriteForChild(
            typeof(StaticInitializationIntegrationTests).Assembly.Location
        );

    [Fact(
        DisplayName = "[Integration] テストの型の静的な初期化は、変異させる範囲の製品の振る舞いを既知の一覧のほかに走らせない"
    )]
    public void StaticInitializers_RunNoMutatedBehaviorBeyondKnown()
    {
        var skipReason = StaticInitializationProbe.SkipReasonUnderMutation();

        Assert.SkipWhen(skipReason is not null, skipReason ?? "");

        StaticInitializationProbe.AssertMatchesKnown(
            StaticInitializationProbe.MutatedBehaviors(
                StaticInitializationProbe.RunInChildProcess(
                    typeof(StaticInitializationIntegrationTests).Assembly.Location,
                    $"{typeof(StaticInitializationIntegrationTests).FullName}.{nameof(ChildProcess_WritesCalls)}"
                )
            ),
            Known
        );
    }
}
