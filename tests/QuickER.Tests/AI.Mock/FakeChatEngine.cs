using QuickER.AI;

namespace QuickER.Tests.AI.Mock;

/// <summary>
/// 送信内容を記録し、スクリプトされたツール呼び出しをツールホストへ橋渡しするフェイクエンジン。
/// 実際の LLM は呼ばず、テストが仕込んだツール呼び出しだけを再生する
/// </summary>
internal sealed class FakeChatEngine : IErChatEngine
{
    private readonly IErDiagramToolHost _toolHost;

    public FakeChatEngine(IErDiagramToolHost toolHost) => _toolHost = toolHost;

    public List<string> SentPrompts { get; } = new();

    /// <summary>各 SendAsync で渡された添付を記録する（透過検証用）</summary>
    public List<IReadOnlyList<ChatAttachment>> SentAttachments { get; } = new();

    /// <summary>次の SendAsync で再生するツール呼び出し（ツール名・引数 JSON）</summary>
    public (string Tool, string Args)? ScriptedToolCall { get; set; }

    /// <summary>
    /// SendAsync ごとに 1 バッチずつ再生するツール呼び出し列（固定パイプライン検証用）。
    /// 各 SendAsync でキューから 1 バッチを取り出し、その中のツール呼び出しを順に実行する
    /// （空になったターンはツール呼び出しなし＝emit なしターンを再現する）
    /// </summary>
    public Queue<IReadOnlyList<(string Tool, string Args)>> ScriptedTurns { get; } = new();

    /// <summary>ターンの完了結果に載せる診断（送信ごとに 1 つ取り出す。空なら診断なし）</summary>
    public Queue<ErChatTurnDiagnostics?> ScriptedDiagnostics { get; } = new();

    /// <summary>
    /// true なら SendAsync でターン完了を通知せず保留する（実行中のターンを再現する）。
    /// 保留した完了は <see cref="CompleteHeldTurn"/> で流す
    /// </summary>
    public bool HoldTurnCompletion { get; set; }

    /// <summary>設定すると SendAsync がこの例外で失敗する（送信失敗の再現用）</summary>
    public Exception? SendException { get; set; }

    /// <summary>設定すると SendAsync が、ツールの呼び出しを再生した後にこの例外で失敗する（途中で切れたターンの再現用）</summary>
    public Exception? ExceptionAfterTools { get; set; }

    /// <summary>保留していたターン完了（成功）を通知する</summary>
    public void CompleteHeldTurn() => TurnCompleted?.Invoke(this, new ErChatTurnResult(true, null));

    /// <summary>保留中のターンを失敗（<paramref name="error"/> が null なら中断）として完了させる</summary>
    public void FailHeldTurn(string? error) =>
        TurnCompleted?.Invoke(this, new ErChatTurnResult(false, error));

    /// <summary>直近のツール実行結果（テストからの検証用）</summary>
    public (string Result, bool Success)? LastToolResult { get; private set; }

    public event EventHandler<string>? AssistantDeltaReceived;
    public event EventHandler<ErChatToolActivity>? ToolActivityReceived;
    public event EventHandler<ErChatTurnResult>? TurnCompleted;
    public event EventHandler<string>? StatusChanged;

    public bool IsReady => true;

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task StartConversationAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SendAsync(string prompt, CancellationToken cancellationToken = default) =>
        SendAsync(prompt, Array.Empty<ChatAttachment>(), cancellationToken);

    /// <summary>保留しているターンの途中で、AI がツールを 1 つ呼ぶ</summary>
    public (string Result, bool Success) RunToolInHeldTurn(string tool, string args) =>
        _toolHost.Execute(tool, args);

    public Task SendAsync(
        string prompt,
        IReadOnlyList<ChatAttachment> attachments,
        CancellationToken cancellationToken = default
    )
    {
        if (SendException is { } failure)
        {
            // 送信の失敗（API キー未設定・CLI 不在など）を再現する
            return Task.FromException(failure);
        }

        SentPrompts.Add(prompt);
        SentAttachments.Add(attachments);

        // 実エンジンと同様に、ステータス通知と応答断片を 1 つ流す（イベント転送の検証も兼ねる）
        StatusChanged?.Invoke(this, "生成中...");
        AssistantDeltaReceived?.Invoke(this, "了解しました。");

        if (ScriptedToolCall is { } call)
        {
            var result = _toolHost.Execute(call.Tool, call.Args);
            LastToolResult = result;
            ToolActivityReceived?.Invoke(
                this,
                new ErChatToolActivity(call.Tool, result.Result, result.Success)
            );
            ScriptedToolCall = null;
        }

        // 固定パイプライン検証: このターン分のバッチを取り出し、含まれるツール呼び出しを順に実行する
        if (ScriptedTurns.Count > 0)
        {
            foreach (var (tool, args) in ScriptedTurns.Dequeue())
            {
                var result = _toolHost.Execute(tool, args);
                LastToolResult = result;
                ToolActivityReceived?.Invoke(
                    this,
                    new ErChatToolActivity(tool, result.Result, result.Success)
                );
            }
        }

        if (ExceptionAfterTools is { } broken)
        {
            return Task.FromException(broken);
        }

        if (!HoldTurnCompletion)
        {
            TurnCompleted?.Invoke(
                this,
                new ErChatTurnResult(
                    true,
                    null,
                    ScriptedDiagnostics.Count > 0 ? ScriptedDiagnostics.Dequeue() : null
                )
            );
        }

        return Task.CompletedTask;
    }

    /// <summary>InterruptAsync が呼ばれた回数（中断がエンジンへ届いたかの検証用）</summary>
    public int InterruptCount { get; private set; }

    public Task InterruptAsync(CancellationToken cancellationToken = default)
    {
        InterruptCount++;
        return Task.CompletedTask;
    }

    /// <summary>DisposeAsync が呼ばれた回数（アプリ終了時のエンジン破棄の検証用）</summary>
    public int DisposeCount { get; private set; }

    /// <summary>破棄が始まったことを知らせる合図（遅い破棄を再現するテスト用）</summary>
    public ManualResetEventSlim DisposeStarted { get; } = new(false);

    /// <summary>破棄をここで止める門（<c>null</c> なら即座に完了する。遅い破棄を再現するテスト用）</summary>
    public ManualResetEventSlim? DisposeGate { get; set; }

    public ValueTask DisposeAsync()
    {
        DisposeStarted.Set();
        DisposeGate?.Wait();
        DisposeCount++;
        return ValueTask.CompletedTask;
    }
}
