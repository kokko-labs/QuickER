using System.IO;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using QuickER.AI;
using QuickER.AI.Chat;

namespace QuickER.Tests.AI.ChatEngines;

/// <summary>偽のサーバーが返すツールの呼び出し</summary>
/// <param name="CallId">サーバーが付けるツールの呼び出しの ID</param>
/// <param name="ToolName">ツール名</param>
/// <param name="ArgumentsJson">引数 JSON</param>
internal sealed record FakeCall(string CallId, string ToolName, string ArgumentsJson);

/// <summary>偽のサーバーの応答の終わり方（通信の形への組み立てはドライバのアダプタが持つ）</summary>
internal enum FakeEnd
{
    /// <summary>書き終えた</summary>
    Normal,

    /// <summary>出力の上限で切れた</summary>
    OutputLimit,

    /// <summary>文脈の上限で切れた（専用の理由を持つのは Anthropic だけ。ほかは出力の上限と同じ理由で伝える）</summary>
    ContextWindow,

    /// <summary>フィルターで止められた</summary>
    Filtered,

    /// <summary>この版が分類を持たない理由で終わった</summary>
    OtherReason,

    /// <summary>理由を書かずに終わった</summary>
    NoReason,

    /// <summary>応答の途中でエラーのイベントが来た</summary>
    ErrorEvent,

    /// <summary>応答そのものが失敗で終わった（失敗の応答を持たない通信の形では <see cref="ErrorEvent"/> と同じ）</summary>
    FailedResponse,

    /// <summary>終わりの合図を送らずに、ストリームだけが普通に閉じた</summary>
    NoSignal,

    /// <summary>終わりの合図の前に、接続が切れた</summary>
    ConnectionCut,

    /// <summary>終わりの理由（Responses では完了のイベント）まで送った後、ストリームを閉じる前に接続が切れた</summary>
    CutAfterReason,

    /// <summary>終わりの合図を送らずに黙り、クライアントが切るか <see cref="LoopbackSseServer.HoldLimit"/> が過ぎたら閉じる</summary>
    Hold,
}

/// <summary>偽のサーバーの応答 1 回（中立の台本）</summary>
/// <param name="Texts">本文の項目</param>
/// <param name="Calls">ツールの呼び出し</param>
/// <param name="End">終わり方</param>
internal sealed record FakeResponse(
    IReadOnlyList<string> Texts,
    IReadOnlyList<FakeCall> Calls,
    FakeEnd End = FakeEnd.Normal
)
{
    /// <summary>暗号化した中身を持たない推論の項目（欄そのものが無い形）</summary>
    public const string ReasoningWithoutField = "";

    /// <summary>
    /// 推論の項目の暗号化した中身（null は値が null・<see cref="ReasoningWithoutField"/> は欄なし）。
    /// 推論の項目を持つのは Responses API だけなので、ほかの通信の形では何も送らない
    /// </summary>
    public IReadOnlyList<string?> Reasoning { get; init; } = [];

    /// <summary>拒否の文（無ければ null）</summary>
    public string? Refusal { get; init; }

    /// <summary>最後のツールの呼び出しの引数が途中で終わるか</summary>
    public bool LastCallCut { get; init; }

    /// <summary>エラーのコード（<see cref="FakeEnd.ErrorEvent"/>・<see cref="FakeEnd.FailedResponse"/>・HTTP のエラー）</summary>
    public string? ErrorCode { get; init; }

    /// <summary>
    /// 途中のエラーを伝える SSE の行（<see cref="ChatCompletionsSse.ServerErrors"/>。null なら OpenAI と同じ形）。
    /// 形がサーバーごとに違うのは Chat Completions の互換のサーバーだけなので、ほかの通信の形では自分の形を送る
    /// </summary>
    public string? LocalErrorSse { get; init; }

    /// <summary>普通のチャンクにも値が null の <c>error</c> の欄を付けるか（Chat Completions の通信の形だけが使う）</summary>
    public bool NullErrorField { get; init; }

    /// <summary>HTTP の番号（200 以外なら、本文の代わりに HTTP のエラーを返す）</summary>
    public int Status { get; init; } = StatusCodes.Status200OK;

    /// <summary>エラーの文</summary>
    public const string ErrorMessage = "server says no";

    /// <summary>
    /// ツールの呼び出しを本文より先に送るか（途中で終わる応答では、本文の断片が届いた時点で呼び出しが届き終えているように先に送る）
    /// </summary>
    public bool CallsFirst => End is FakeEnd.NoSignal or FakeEnd.ConnectionCut or FakeEnd.Hold;

    /// <summary>本文だけの応答</summary>
    public static FakeResponse Text(params string[] texts) => new(texts, []);

    /// <summary>ツールの呼び出しだけの応答</summary>
    public static FakeResponse Call(params FakeCall[] calls) => new([], calls);

    /// <summary>送る引数（<see cref="LastCallCut"/> の最後の呼び出しは前半だけ）</summary>
    public string ArgumentsToSend(int index) =>
        LastCallCut && index == Calls.Count - 1
            ? Calls[index].ArgumentsJson[..(Calls[index].ArgumentsJson.Length / 2)]
            : Calls[index].ArgumentsJson;
}

/// <summary>偽のサーバーが受け取った要求</summary>
/// <param name="Path">道</param>
/// <param name="Body">本文（JSON）</param>
internal sealed record FakeRequest(string Path, string Body);

/// <summary>会話の 1 区間：1 つのドライバへ発話を 1 つ送り、偽のサーバーが応答を順に返す</summary>
/// <param name="Adapter">ドライバのアダプタ</param>
/// <param name="Prompt">利用者の発話</param>
/// <param name="Responses">返す応答（順に。最後が HTTP のエラーなら、送り直しにも同じものを返す）</param>
/// <param name="InterruptOnFirstDelta">本文の断片が最初に届いた時点で、利用者が中断するか</param>
internal sealed record FakeLeg(
    ChatDriverAdapter Adapter,
    string Prompt,
    IReadOnlyList<FakeResponse> Responses,
    bool InterruptOnFirstDelta = false
);

/// <summary>会話の 1 区間の結果</summary>
/// <param name="Requests">受け取った要求（受け取った順）</param>
/// <param name="Turns">ドライバが返した応答（順に）</param>
/// <param name="Shown">画面へ出た本文（断片の連結）</param>
/// <param name="Executed">実行したツールの呼び出し</param>
/// <param name="Result">ターンの結果</param>
internal sealed record FakeLegLog(
    IReadOnlyList<FakeRequest> Requests,
    IReadOnlyList<ChatAssistantTurn> Turns,
    string Shown,
    IReadOnlyList<(string Tool, string Args)> Executed,
    ErChatTurnResult? Result
)
{
    /// <summary>
    /// 利用者から見た結末の射影：応答ごとの終わり方（<c>turn:{分類}:{理由}:{出力のトークン数}</c>）・画面の本文（<c>shown:</c>）・
    /// 実行したツール（<c>executed:</c>）・ターンの結果（<c>ok</c>・<c>canceled</c>・<c>failed:{案内}</c>）
    /// </summary>
    public string[] ProjectOutcome() =>
        [
            .. Turns.Select(turn =>
                $"turn:{turn.End?.Kind}:{turn.End?.StopReason}:{turn.End?.OutputTokens}"
            ),
            $"shown:{Shown}",
            .. ProjectExecuted(),
            Result switch
            {
                { Success: true } => "ok",
                { Error: null } => "canceled",
                _ => $"failed:{Result?.Error}",
            },
        ];

    /// <summary>実行したツールの射影（<c>executed:{ツール名}:{引数}</c>）</summary>
    public IEnumerable<string> ProjectExecuted() =>
        Executed.Select(call => $"executed:{call.Tool}:{call.Args}");
}

/// <summary>
/// 偽のサーバーとの会話：本物の <see cref="ChatTurnEngine"/> に本物のドライバを載せ、ループバックのサーバーへ流す
/// </summary>
/// <remarks>
/// ツールの呼び出しの ID と推論の項目は、ドライバの層でストリームから読み取り、エンジンが履歴へ積み、次の要求で
/// ドライバが書き戻す。どこで落としても次の要求の射影が変わる。
/// </remarks>
internal static class ChatDriverConversation
{
    /// <summary>1 つの会話を、区間ごとにドライバを替えながら流す</summary>
    /// <param name="legs">区間（順に）</param>
    /// <param name="cancellationToken">取り消し</param>
    /// <returns>区間ごとの結果</returns>
    public static async Task<IReadOnlyList<FakeLegLog>> RunAsync(
        IReadOnlyList<FakeLeg> legs,
        CancellationToken cancellationToken
    )
    {
        var logs = new List<FakeLegLog>();
        var host = new RecordingToolHost();
        var driver = new SwitchingDriver();
        var shown = new StringBuilder();
        Action? onDelta = null;
        ErChatTurnResult? result = null;
        var engine = new ChatTurnEngine(
            driver,
            host,
            new ChatSyncDispatcher(),
            () => true,
            ErDesignProfile.ErDesign
        );
        engine.TurnCompleted += (_, completed) => result = completed;
        engine.AssistantDeltaReceived += (_, delta) =>
        {
            shown.Append(delta);
            onDelta?.Invoke();
        };

        try
        {
            foreach (var leg in legs)
            {
                await using var server = await LoopbackSseServer.StartAsync(leg, cancellationToken);
                driver.Use(leg.Adapter.CreateDriver(server.BaseUrl));
                shown.Clear();
                host.Calls.Clear();
                result = null;
                onDelta = () =>
                {
                    if (leg.InterruptOnFirstDelta)
                    {
                        _ = engine.InterruptAsync();
                    }

                    server.ReleaseEnd();
                };

                await engine.SendAsync(leg.Prompt, cancellationToken);
                logs.Add(
                    new FakeLegLog(
                        server.Requests,
                        [.. driver.Turns],
                        shown.ToString(),
                        [.. host.Calls],
                        result
                    )
                );
            }
        }
        finally
        {
            await engine.DisposeAsync();
        }

        return logs;
    }

    /// <summary>区間ごとに中身を差し替えられ、返した応答を控えるドライバ</summary>
    private sealed class SwitchingDriver : IChatTurnDriver
    {
        private IChatTurnDriver? _inner;

        /// <summary>今の区間でドライバが返した応答</summary>
        public List<ChatAssistantTurn> Turns { get; } = [];

        /// <summary>次の区間のドライバへ替える</summary>
        public void Use(IChatTurnDriver inner)
        {
            _inner = inner;
            Turns.Clear();
        }

        /// <inheritdoc/>
        public async Task<ChatAssistantTurn> RunAsync(
            IReadOnlyList<ChatHistoryItem> history,
            Action<string> onTextDelta,
            CancellationToken cancellationToken
        )
        {
            var turn = await _inner!.RunAsync(history, onTextDelta, cancellationToken);
            Turns.Add(turn);
            return turn;
        }
    }
}

/// <summary>
/// ループバックの HTTP サーバー（Kestrel・ポート 0）：POST の要求へ、区間の応答をアダプタの通信の形で順に返す
/// </summary>
/// <remarks>GET（Anthropic の Models API）は 404 で答え、記録しない（ドライバは既定の出力の上限で送る）。</remarks>
internal sealed class LoopbackSseServer : IAsyncDisposable
{
    /// <summary>黙って待つ応答を閉じるまでの上限（中断が読み取りへ伝わらないドライバでも、行が終わるように置く）</summary>
    public static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(3);

    private readonly WebApplication _app;
    private readonly FakeLeg _leg;
    private readonly List<FakeRequest> _requests = [];
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource _endReleased = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    private LoopbackSseServer(WebApplication app, FakeLeg leg)
    {
        _app = app;
        _leg = leg;
    }

    /// <summary>サーバーの基底 URL（末尾の区切りなし）</summary>
    public string BaseUrl => _app.Urls.Single().TrimEnd('/');

    /// <summary>受け取った POST の要求（受け取った順の写し）</summary>
    public IReadOnlyList<FakeRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>サーバーを起こす</summary>
    /// <param name="leg">会話の区間</param>
    /// <param name="cancellationToken">取り消し</param>
    public static async Task<LoopbackSseServer> StartAsync(
        FakeLeg leg,
        CancellationToken cancellationToken
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var server = new LoopbackSseServer(app, leg);
        app.Run(server.HandleAsync);
        await app.StartAsync(cancellationToken);
        return server;
    }

    /// <summary>接続を切ってよいことを知らせる（本文の断片がクライアントへ届いた後に呼ぶ。届く前に切ると、読まれる前に捨てられる）</summary>
    public void ReleaseEnd() => _endReleased.TrySetResult();

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _endReleased.TrySetResult();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private async Task HandleAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(context.RequestAborted);
        int index;

        lock (_gate)
        {
            index = _requests.Count;
            _requests.Add(new FakeRequest(context.Request.Path, body));
        }

        // HTTP のエラーは SDK が送り直すので、最後の応答がエラーなら同じものを返し続ける
        var response =
            index < _leg.Responses.Count ? _leg.Responses[index]
            : _leg.Responses[^1].Status != StatusCodes.Status200OK ? _leg.Responses[^1]
            : null;

        if (response is null)
        {
            context.Response.StatusCode = StatusCodes.Status501NotImplemented;
            return;
        }

        if (response.Status != StatusCodes.Status200OK)
        {
            context.Response.StatusCode = response.Status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(
                _leg.Adapter.RenderHttpError(response.ErrorCode),
                context.RequestAborted
            );
            return;
        }

        context.Response.ContentType = "text/event-stream";
        var rendered = _leg.Adapter.Render(response);

        if (response.End == FakeEnd.CutAfterReason)
        {
            // 送る量より長い長さを宣言すると、サーバーは書いた分を届けてから接続を閉じ、クライアントには途中の切断に見える
            context.Response.ContentLength = Encoding.UTF8.GetByteCount(rendered) + 1;
        }

        await context.Response.WriteAsync(rendered, context.RequestAborted);
        await context.Response.Body.FlushAsync(context.RequestAborted);

        switch (response.End)
        {
            case FakeEnd.ConnectionCut:
                await _endReleased.Task;
                context.Abort();
                break;
            case FakeEnd.Hold:
                try
                {
                    await Task.Delay(HoldLimit, context.RequestAborted);
                }
                catch (OperationCanceledException)
                {
                    // クライアントが切った（この応答の終わり）
                }

                break;
        }
    }
}
