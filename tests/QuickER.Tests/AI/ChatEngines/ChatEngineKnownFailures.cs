using QuickER.AI;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.ChatEngines;

/// <summary>チャットエンジンの契約の行の既知の失敗</summary>
/// <remarks>
/// 範囲は「エンジン/行の Id」（<see cref="ScopeOf"/>）。赤になるエンジンの組だけを載せ、失敗の文に含まれるはずの断片
/// （行の表明の理由の文）で、別の理由の失敗を既知と数えないようにする。
/// </remarks>
internal static class ChatEngineKnownFailures
{
    /// <summary>Copilot の、エラーの後に遅れて届く通知を直す区切り</summary>
    /// <remarks>
    /// 直す前に、エラーの後に何がどの順で届くかを実機で確かめる。Copilot の通知はターンの Id を持たないので、
    /// 古い終わりを 1 回捨てる形にすると、エラーの後に終わりが来ない場合に、次のターンの本物の終わりを捨てて止まらなくなる。
    /// </remarks>
    private const string CopilotSlice = "copilot-late-idle";

    private const string Copilot = nameof(ErChatBackendKind.Copilot);

    /// <summary>既知の失敗</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.Ai,
            [
                KnownRows.Pending(
                    "前のターンの終わりで次のターンが終わる",
                    CopilotSlice,
                    ScopeOf(Copilot, "late-previous-turn-end-does-not-end-next-turn"),
                    "前のターンの終わりで次のターンは終わらない"
                ),
                KnownRows.Pending(
                    "前のターンの差分が次の回答に混ざる",
                    CopilotSlice,
                    ScopeOf(Copilot, "late-previous-turn-delta-stays-out-of-next-answer"),
                    "前のターンの差分は次の回答に混ざらない"
                ),
            ]
        );

    /// <summary>範囲（既知の失敗の照合の鍵）</summary>
    /// <param name="engine">エンジン（<see cref="ErChatBackendKind"/> の名前）</param>
    /// <param name="rowId">行の Id</param>
    public static string ScopeOf(string engine, string rowId) => $"{engine}/{rowId}";
}
