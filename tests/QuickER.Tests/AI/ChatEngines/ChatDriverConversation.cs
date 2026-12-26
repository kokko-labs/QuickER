using System.Globalization;
using System.IO;
using System.Text;
using AwesomeAssertions;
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

    /// <summary>応答の見出しを送る前に接続を切る（本文は送らない。送り直しにも同じことをする）</summary>
    CutBeforeResponse,

    /// <summary>応答の見出しを送る前に黙る（<see cref="Hold"/> と同じ条件で閉じる。本文は送らない）</summary>
    HoldBeforeResponse,

    /// <summary>応答の見出しだけを送って黙る（<see cref="Hold"/> と同じ条件で閉じる。本文は送らない）</summary>
    HoldBeforeText,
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

    /// <summary>送り直しにも同じものを返すか（SDK が送り直す失敗＝HTTP のエラーと、応答の前の切断）</summary>
    public bool Repeats => Status != StatusCodes.Status200OK || End == FakeEnd.CutBeforeResponse;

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
/// <param name="Responses">返す応答（順に。最後が <see cref="FakeResponse.Repeats"/> なら、送り直しにも同じものを返す）</param>
/// <param name="InterruptOnFirstDelta">本文の断片が最初に届いた時点で、利用者が中断するか</param>
internal sealed record FakeLeg(
    ChatDriverAdapter Adapter,
    string Prompt,
    IReadOnlyList<FakeResponse> Responses,
    bool InterruptOnFirstDelta = false
)
{
    /// <summary>発話に付ける添付</summary>
    public IReadOnlyList<ChatAttachment> Attachments { get; init; } = [];

    /// <summary>画像を含む要求にだけ、<see cref="Responses"/> の代わりに返す応答（null なら画像を見ない）</summary>
    public FakeResponse? ImageRefusal { get; init; }

    /// <summary>要求が届いて待ち始めた時点（<see cref="FakeEnd.HoldBeforeResponse"/>・<see cref="FakeEnd.HoldBeforeText"/>）で、利用者が中断するか</summary>
    public bool InterruptOnHold { get; init; }
}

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
    /// <summary>ターンの完了の通知を受けた時点で、会話に添付が残っているか</summary>
    public bool KeepsAttachments { get; init; }

    /// <summary>黙って待った応答の終わり方（<c>hold:client</c>＝クライアントが切った・<c>hold:limit</c>＝上限まで切られなかった）</summary>
    public IReadOnlyList<string> Holds { get; init; } = [];

    /// <summary>最後の要求が運んだ画像の数</summary>
    public int ImagesInLastRequest => FakeImage.CountIn(Requests[^1].Body);

    /// <summary>
    /// 利用者から見た結末の射影：応答ごとの終わり方（<c>turn:{分類}:{理由}:{出力のトークン数}</c>）・画面の本文（<c>shown:</c>）・
    /// 実行したツール（<c>executed:</c>）・ターンの結果（<c>ok</c>・<c>canceled</c>・<c>failed:{案内}</c>）
    /// </summary>
    /// <remarks>案内の最後の、発話を外した知らせ（<see cref="UnansweredNote"/>）は除く。付くかどうかは <see cref="ChatDriverConversation"/> が全部の区間で見る。</remarks>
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
                _ => $"failed:{UnansweredNote.Strip(Result?.Error)}",
            },
        ];

    /// <summary>実行したツールの射影（<c>executed:{ツール名}:{引数}</c>）</summary>
    public IEnumerable<string> ProjectExecuted() =>
        Executed.Select(call => $"executed:{call.Tool}:{call.Args}");
}

/// <summary>答えの返らなかった発話を会話から外したときに、失敗の案内の最後に付く知らせ（製品の resx から引かずに、文を持つ）</summary>
internal static class UnansweredNote
{
    /// <summary>案内の後ろに付く形（改行と、表示言語の文）</summary>
    public static string Suffix =>
        Environment.NewLine
        + (
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja"
                ? "答えの返らなかった発話は、会話に残していません。続けるときは、もう一度送ってください。"
                : "Messages that got no reply are not kept in the conversation. If you continue, send your message again."
        );

    /// <summary>案内に知らせが付いているか</summary>
    /// <param name="error">失敗の案内</param>
    public static bool IsIn(string? error) =>
        error?.EndsWith(Suffix, StringComparison.Ordinal) == true;

    /// <summary>案内から知らせを除く</summary>
    /// <param name="error">失敗の案内</param>
    public static string? Strip(string? error) => IsIn(error) ? error![..^Suffix.Length] : error;
}

/// <summary>偽のサーバーが要求の中から見分ける画像の添付</summary>
internal static class FakeImage
{
    /// <summary>画像の中身（PNG の署名）</summary>
    public static readonly byte[] Data = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>2 つめの画像の中身（<see cref="Data"/> の後ろに 1 バイト足したもの。<see cref="CountIn"/> は両方を数える）</summary>
    public static readonly byte[] Second = [.. Data, 0x02];

    /// <summary>中身の Base64 のうち、JSON でもエスケープされない部分（末尾の <c>=</c> を除く）</summary>
    private static readonly string Marker = Convert.ToBase64String(Data).TrimEnd('=');

    /// <summary>要求の本文が運ぶ画像の数</summary>
    /// <param name="body">要求の本文（JSON）</param>
    public static int CountIn(string body) => body.Split(Marker).Length - 1;

    /// <summary>画像の部分がどちらの画像を運ぶか（1 か 2）</summary>
    /// <param name="part">画像の部分（JSON）</param>
    public static int NumberOf(string part) =>
        part.Contains(Convert.ToBase64String(Second), StringComparison.Ordinal) ? 2 : 1;
}

/// <summary>
/// 偽のサーバーとの会話：本物の <see cref="ChatTurnEngine"/> に本物のドライバを載せ、ループバックのサーバーへ流す
/// </summary>
/// <remarks>
/// ツールの呼び出しの ID と推論の項目は、ドライバの層でストリームから読み取り、エンジンが履歴へ積み、次の要求で
/// ドライバが書き戻す。どこで落としても次の要求の射影が変わる。
/// どの行のどの区間にも、「失敗の案内に発話を外した知らせが付く」のは「ツールを 1 つも実行せずに失敗で終わった」ときだけであることを掛ける。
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
        var keepsAttachments = false;
        var engine = new ChatTurnEngine(
            driver,
            host,
            new ChatSyncDispatcher(),
            () => true,
            ErDesignProfile.ErDesign,
            () => AttachmentSupport.Images | AttachmentSupport.Pdf | AttachmentSupport.Text
        );
        engine.TurnCompleted += (_, completed) =>
        {
            result = completed;
            keepsAttachments = engine.HistoryHasAttachmentsBeyond(AttachmentSupport.None);
        };
        engine.AssistantDeltaReceived += (_, delta) =>
        {
            shown.Append(delta);
            onDelta?.Invoke();
        };

        try
        {
            foreach (var leg in legs)
            {
                await using var server = await LoopbackSseServer.StartAsync(
                    leg,
                    () => _ = engine.InterruptAsync(),
                    cancellationToken
                );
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

                await engine.SendAsync(leg.Prompt, leg.Attachments, cancellationToken);
                var holds = await server.WaitHoldsAsync();
                UnansweredNote
                    .IsIn(result?.Error)
                    .Should()
                    .Be(
                        result?.Error is not null && host.Calls.Count == 0,
                        $"発話を外した知らせは、ツールを実行せずに失敗で終わったときだけ付く（{leg.Adapter.AxisValue}・発話「{leg.Prompt}」・案内「{result?.Error}」・実行したツール {host.Calls.Count} 件）"
                    );
                logs.Add(
                    new FakeLegLog(
                        server.Requests,
                        [.. driver.Turns],
                        shown.ToString(),
                        [.. host.Calls],
                        result
                    )
                    {
                        KeepsAttachments = keepsAttachments,
                        Holds = holds,
                    }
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
    private readonly Action? _interrupt;
    private readonly List<FakeRequest> _requests = [];
    private readonly List<Task<string>> _holds = [];
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource _endReleased = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    private LoopbackSseServer(WebApplication app, FakeLeg leg, Action? interrupt)
    {
        _app = app;
        _leg = leg;
        _interrupt = interrupt;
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
    /// <param name="interrupt">利用者の中断（<see cref="FakeLeg.InterruptOnHold"/> の区間で、待ち始めた時点に呼ぶ）</param>
    /// <param name="cancellationToken">取り消し</param>
    public static async Task<LoopbackSseServer> StartAsync(
        FakeLeg leg,
        Action? interrupt,
        CancellationToken cancellationToken
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var server = new LoopbackSseServer(app, leg, interrupt);
        app.Run(server.HandleAsync);
        await app.StartAsync(cancellationToken);
        return server;
    }

    /// <summary>接続を切ってよいことを知らせる（本文の断片がクライアントへ届いた後に呼ぶ。届く前に切ると、読まれる前に捨てられる）</summary>
    public void ReleaseEnd() => _endReleased.TrySetResult();

    /// <summary>黙って待った応答が全部終わるのを待ち、終わり方を返す（待った順）</summary>
    public async Task<IReadOnlyList<string>> WaitHoldsAsync()
    {
        Task<string>[] holds;

        lock (_gate)
        {
            holds = [.. _holds];
        }

        return await Task.WhenAll(holds);
    }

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

        var response =
            _leg.ImageRefusal is { } refusal && FakeImage.CountIn(body) > 0 ? refusal
            : index < _leg.Responses.Count ? _leg.Responses[index]
            : _leg.Responses[^1].Repeats ? _leg.Responses[^1]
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

        if (response.End == FakeEnd.CutBeforeResponse)
        {
            context.Abort();
            return;
        }

        if (response.End == FakeEnd.HoldBeforeResponse)
        {
            await HoldAsync(context);
            return;
        }

        context.Response.ContentType = "text/event-stream";

        if (response.End == FakeEnd.HoldBeforeText)
        {
            await context.Response.Body.FlushAsync(context.RequestAborted);
            await HoldAsync(context);
            return;
        }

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
                await HoldAsync(context);
                break;
        }
    }

    /// <summary>クライアントが切るか上限が過ぎるまで黙って待ち、終わり方を控える</summary>
    private async Task HoldAsync(HttpContext context)
    {
        var hold = WaitAsync(context.RequestAborted);

        lock (_gate)
        {
            _holds.Add(hold);
        }

        if (_leg.InterruptOnHold)
        {
            // 中断の続き（区間の終わりとサーバーの停止）が、この要求の処理の中で走らないように分ける
            _ = Task.Run(() => _interrupt?.Invoke());
        }

        await hold;

        static async Task<string> WaitAsync(CancellationToken aborted)
        {
            try
            {
                await Task.Delay(HoldLimit, aborted);
                return "hold:limit";
            }
            catch (OperationCanceledException)
            {
                return "hold:client";
            }
        }
    }
}
