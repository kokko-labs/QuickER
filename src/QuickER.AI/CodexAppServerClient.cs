using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuickER.AI.Resources;
using QuickER.Platform;

namespace QuickER.AI;

/// <summary>Codex App Server と JSON-RPC で対話するクライアントの抽象</summary>
public interface ICodexAppServerClient : IAsyncDisposable
{
    /// <summary>JSON-RPC 通知の受信時に種別を問わず発生する汎用イベント</summary>
    /// <remarks>個別イベント（<see cref="ThreadStarted"/> 等）より先に発生する。</remarks>
    event EventHandler<CodexJsonRpcNotification>? NotificationReceived;

    /// <summary>ログイン完了通知（account/login/completed）の受信時に発生する</summary>
    event EventHandler<CodexLoginCompletedNotification>? LoginCompleted;

    /// <summary>アカウント更新通知（account/updated）の受信時に発生する</summary>
    event EventHandler<CodexAccountUpdatedNotification>? AccountUpdated;

    /// <summary>スレッド開始通知（thread/started）の受信時に発生する</summary>
    event EventHandler<CodexThreadStartedNotification>? ThreadStarted;

    /// <summary>ターン開始通知（turn/started）の受信時に発生する</summary>
    event EventHandler<CodexTurnStartedNotification>? TurnStarted;

    /// <summary>エージェントメッセージ差分通知（item/agentMessage/delta）の受信時に発生する</summary>
    event EventHandler<CodexAgentMessageDeltaNotification>? AgentMessageDeltaReceived;

    /// <summary>ターン完了通知（turn/completed）の受信時に発生する</summary>
    event EventHandler<CodexTurnCompletedNotification>? TurnCompleted;

    /// <summary>予期しない接続断（stdout の EOF・受信ループの異常終了・プロセス終了）で発生する</summary>
    /// <remarks>
    /// 1 接続につき 1 回だけ発生する。意図的な停止（<see cref="StopAsync"/> /
    /// <see cref="IAsyncDisposable.DisposeAsync"/> / ハンドシェイク失敗時の内部クリーンアップ）では発生しない。
    /// 応答待ちのリクエストが無い状態（<c>turn/start</c> の応答後など）でプロセスが落ちると
    /// 通知が二度と来ないため、購読側はこのイベントで実行中ターンを失敗完了させる必要がある。
    /// </remarks>
    event EventHandler? Disconnected;

    /// <summary>Codex App Server プロセスが起動済みで通信可能かどうかを示す</summary>
    bool IsStarted { get; }

    /// <summary>codex CLI が利用可能か（PATH 解決できるか）</summary>
    /// <remarks>
    /// <see cref="IClaudeCodeClient.IsAvailable"/> と同じ役割。未検出のまま
    /// <see cref="StartAsync"/> を呼ぶと Win32Exception になるため、UI 側は本判定で先に案内する。
    /// </remarks>
    bool IsAvailable();

    /// <summary>Codex App Server プロセスを起動し、initialize ハンドシェイクを完了する</summary>
    /// <remarks>既に起動済みの場合は何もしない。</remarks>
    Task StartAsync(
        CodexAppServerSettings settings,
        string clientName,
        string clientTitle,
        string clientVersion,
        CancellationToken cancellationToken = default
    );

    /// <summary>子プロセスと受信ループを止め、再接続できる状態（未起動と同じ状態）へ戻す</summary>
    /// <remarks>
    /// <see cref="IAsyncDisposable.DisposeAsync"/> と違い再利用可能＝再度 <see cref="StartAsync"/> を
    /// 呼べば同じインスタンスで接続し直せる。応答待ちのリクエストは接続断エラーで即座に解消する
    /// （タイムアウトまで待たせない）。意図的な停止のため <see cref="Disconnected"/> は発生しない。
    /// </remarks>
    Task StopAsync();

    /// <summary>現在のアカウント状態を取得する</summary>
    /// <param name="refreshToken">認証トークンの更新を要求するかどうか</param>
    Task<CodexAccountInfo> ReadAccountAsync(
        bool refreshToken,
        CancellationToken cancellationToken = default
    );

    /// <summary>API キーによるログインを開始する</summary>
    Task<CodexLoginStartResult> LoginWithApiKeyAsync(
        string apiKey,
        CancellationToken cancellationToken = default
    );

    /// <summary>ChatGPT のブラウザログインを開始する</summary>
    /// <returns>ブラウザで開く認証 URL を含むログイン開始結果</returns>
    Task<CodexLoginStartResult> StartChatGptLoginAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>現在のアカウントからログアウトする</summary>
    Task LogoutAsync(CancellationToken cancellationToken = default);

    /// <summary>新しい会話スレッドを開始する</summary>
    Task<CodexThreadInfo> StartThreadAsync(
        CodexThreadStartOptions options,
        CancellationToken cancellationToken = default
    );

    /// <summary>指定スレッドにプロンプトを送信して新しいターンを開始する</summary>
    Task<CodexTurnInfo> StartTurnAsync(
        string threadId,
        string prompt,
        CancellationToken cancellationToken = default
    );

    /// <summary>実行中のターンを中断する</summary>
    Task InterruptTurnAsync(
        string threadId,
        string turnId,
        CancellationToken cancellationToken = default
    );

    /// <summary>dynamicTool 呼び出し（サーバー発リクエスト）に実行結果を応答する</summary>
    /// <param name="requestId">応答先の JSON-RPC リクエスト ID</param>
    /// <param name="resultText">ツールの実行結果テキスト</param>
    /// <param name="success">ツール実行の成否</param>
    Task RespondToDynamicToolCallAsync(
        int requestId,
        string resultText,
        bool success,
        CancellationToken cancellationToken = default
    );

    /// <summary>承認リクエストに決定を応答する（decision 形の応答を持つ commandExecution / fileChange 用）</summary>
    /// <param name="requestId">応答先の JSON-RPC リクエスト ID</param>
    /// <param name="decision">承認決定（approved / denied / decline 等）</param>
    Task RespondToApprovalAsync(
        int requestId,
        string decision,
        CancellationToken cancellationToken = default
    );

    /// <summary>承認リクエストに任意形の result ペイロードで応答する</summary>
    /// <param name="requestId">応答先の JSON-RPC リクエスト ID</param>
    /// <param name="result">JSON-RPC レスポンスの result に載せるペイロード</param>
    /// <remarks>
    /// 承認の応答形は種別ごとに異なる（Codex 0.146.0 の <c>generate-json-schema</c> で検証済み）。
    /// permissions（<c>PermissionsRequestApprovalResponse</c>）は decision を持たず
    /// <c>permissions</c>（＋任意の <c>scope</c>）が必須のため、decision 形では応答できない。
    /// </remarks>
    Task RespondToApprovalAsync(
        int requestId,
        object result,
        CancellationToken cancellationToken = default
    );

    /// <summary>dynamicTool 呼び出しリクエスト（item/tool/call）の受信時に発生する</summary>
    event EventHandler<CodexDynamicToolCallRequest>? DynamicToolCallReceived;

    /// <summary>アイテム開始通知（item/started）の受信時に発生する</summary>
    event EventHandler<CodexItemStartedNotification>? ItemStarted;

    /// <summary>アイテム完了通知（item/completed）の受信時に発生する</summary>
    event EventHandler<CodexItemCompletedNotification>? ItemCompleted;

    /// <summary>承認リクエスト（commandExecution / fileChange / permissions）の受信時に発生する</summary>
    event EventHandler<CodexApprovalRequest>? ApprovalRequested;
}

/// <summary>Codex App Server を子プロセスとして起動し、stdio 経由で JSON-RPC 2.0 メッセージ（1 行 1 JSON）を送受信するクライアント実装</summary>
/// <remarks>
/// プロトコル: stdin へリクエスト・通知を書き込み、stdout を単一の受信ループ（<see cref="ReadLoopAsync"/>）で読み取る。
/// 受信メッセージは「id のみ＝レスポンス」「method のみ＝通知」「id と method の両方＝サーバー発リクエスト」に分類する。
/// スレッド安全性: 送信は <see cref="_writeLock"/> で直列化し、リクエストとレスポンスの対応付けは
/// 連番 ID をキーとする <see cref="_pendingRequests"/> で行うため、複数スレッドから並行して呼び出せる。
/// </remarks>
public sealed class CodexAppServerClient : ICodexAppServerClient
{
    /// <summary>JSON-RPC ペイロードのシリアライズ設定（camelCase 変換、null プロパティの出力省略）</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>アカウント状態取得の JSON-RPC メソッド名</summary>
    private const string GetAccountMethod = "account/read";

    /// <summary>ログイン開始の JSON-RPC メソッド名</summary>
    private const string LoginAccountMethod = "account/login/start";

    /// <summary>ログアウトの JSON-RPC メソッド名</summary>
    private const string LogoutAccountMethod = "account/logout";

    /// <summary>JSON-RPC のエラーコード: メソッドが存在しない・扱えない</summary>
    private const int JsonRpcMethodNotFound = -32601;

    /// <summary>JSON-RPC のエラーコード: パラメータを解釈できない</summary>
    private const int JsonRpcInvalidParams = -32602;

    /// <summary>JSON-RPC のエラーコード: 処理中の内部エラー</summary>
    private const int JsonRpcInternalError = -32603;

    /// <summary>codex CLI が PATH に無いときに起動失敗として返す Win32 エラーコード（ERROR_FILE_NOT_FOUND）</summary>
    private const int ErrorFileNotFound = 2;

    /// <summary>stdin への書き込みを直列化するロック（並行送信で JSON 行が混在するのを防ぐ）</summary>
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    /// <summary>送信済みリクエスト ID と応答待ち <see cref="TaskCompletionSource{TResult}"/> の対応表</summary>
    private readonly ConcurrentDictionary<
        int,
        TaskCompletionSource<JsonElement?>
    > _pendingRequests = new();

    /// <summary>起動した Codex App Server の子プロセス</summary>
    private Process? _process;

    /// <summary>子プロセスの標準入力ライター（JSON-RPC 送信路）</summary>
    private StreamWriter? _stdin;

    /// <summary>stdout を読み続ける受信ループのタスク</summary>
    private Task? _readerTask;

    /// <summary>受信ループを停止させるためのキャンセルソース</summary>
    private CancellationTokenSource? _readerCts;

    /// <summary>停止で、詰まっている書き込みを取り消すためのキャンセルソース（接続ごとに作り直す）</summary>
    /// <remarks>
    /// 相手のプロセスを止めても、詰まった書き込みがすぐ失敗で終わるとは限らない（負荷の下で、止めた後も 30 秒の
    /// タイムアウトまで詰まったままの回があった）。停止は相手の終了を当てにせず、書き込みを自分で取り消す。
    /// </remarks>
    private CancellationTokenSource? _writeCts;

    /// <summary>停止で、取り消した書き込みが書き込みロックを手放すのを待つ上限</summary>
    /// <remarks>
    /// アプリの終了時の破棄は全体を 3 秒で打ち切る（<c>EngineShutdown</c>）。その中で待ちきれる長さにし、
    /// 残りの後始末の分を空ける。越えたら今までどおり先へ進む。
    /// </remarks>
    private static readonly TimeSpan WriteDrainLimit = TimeSpan.FromSeconds(2);

    /// <summary>JSON-RPC リクエスト ID の採番カウンター（<see cref="Interlocked.Increment(ref int)"/> で加算）</summary>
    private int _nextRequestId;

    /// <summary>現在の接続の標準エラー出力（診断用に直近行を保持する）</summary>
    /// <remarks>
    /// 接続（子プロセス）ごとに作り直す＝再接続した後のタイムアウト文言に、前の接続の stderr を混ぜない。
    /// </remarks>
    private StandardErrorDrain? _standardError;

    /// <summary>インスタンスが最終破棄済みかどうか（<see cref="DisposeAsync"/> の二重呼び出しを無害化する）</summary>
    private bool _disposed;

    /// <summary>この接続で <see cref="Disconnected"/> を発火済みかどうか（0=未発火 / 1=発火済み）</summary>
    /// <remarks>
    /// 接続断は受信ループの終了とプロセスの終了イベントの両方から届き得るため、
    /// <see cref="Interlocked"/> で 1 接続につき 1 回だけ通知されるようにする。
    /// </remarks>
    private int _disconnectedRaised;

    /// <summary>この接続の受信ループが終わったかどうか（<see cref="IsStarted"/> の判定材料）</summary>
    /// <remarks>
    /// タスクの完了でなくフラグで持つのは、受信ループの後始末が <see cref="Disconnected"/> を発火する時点で
    /// まだタスクが完了していないため（購読側がその場で状態を見ても未起動に見えるようにする）。
    /// </remarks>
    private volatile bool _readerEnded;

    /// <summary>起動する実行ファイル名と引数を決める処理（既定は PATH から codex を解決する）</summary>
    private readonly Func<(string FileName, string Arguments)> _resolveLaunch;

    /// <summary>PATH 上の codex を app-server として起動するクライアントを作る</summary>
    public CodexAppServerClient()
        : this(() => ResolveLaunch(CodexCliLocator.ResolveExecutablePath())) { }

    /// <summary>起動する実行ファイルを差し替えたクライアントを作る（テストが偽のサーバーを起動するため）</summary>
    /// <param name="resolveLaunch">起動する実行ファイル名と引数を返す処理（<see cref="StartAsync"/> のたびに呼ぶ）</param>
    internal CodexAppServerClient(Func<(string FileName, string Arguments)> resolveLaunch)
    {
        _resolveLaunch = resolveLaunch;
    }

    /// <inheritdoc />
    public event EventHandler<CodexJsonRpcNotification>? NotificationReceived;

    /// <inheritdoc />
    public event EventHandler<CodexLoginCompletedNotification>? LoginCompleted;

    /// <inheritdoc />
    public event EventHandler<CodexAccountUpdatedNotification>? AccountUpdated;

    /// <inheritdoc />
    public event EventHandler<CodexThreadStartedNotification>? ThreadStarted;

    /// <inheritdoc />
    public event EventHandler<CodexTurnStartedNotification>? TurnStarted;

    /// <inheritdoc />
    public event EventHandler<CodexAgentMessageDeltaNotification>? AgentMessageDeltaReceived;

    /// <inheritdoc />
    public event EventHandler<CodexTurnCompletedNotification>? TurnCompleted;

    /// <inheritdoc />
    public event EventHandler<CodexDynamicToolCallRequest>? DynamicToolCallReceived;

    /// <inheritdoc />
    public event EventHandler<CodexItemStartedNotification>? ItemStarted;

    /// <inheritdoc />
    public event EventHandler<CodexItemCompletedNotification>? ItemCompleted;

    /// <inheritdoc />
    public event EventHandler<CodexApprovalRequest>? ApprovalRequested;

    /// <inheritdoc />
    public event EventHandler? Disconnected;

    /// <inheritdoc />
    /// <remarks>
    /// 受信ループが終わった接続（読み取りの失敗・stdout の切断）も未起動として扱う。プロセスが生きていても
    /// 応答を読む者がいないので、送れば 30 秒のタイムアウトまで待たされるだけになる。false にしておけば
    /// 要求はすぐに失敗し、次の <see cref="StartAsync"/> が残骸を片づけて接続し直す。
    /// </remarks>
    public bool IsStarted =>
        _process is { HasExited: false } && _stdin is not null && !_readerEnded;

    /// <inheritdoc />
    /// <remarks>共有ロケーターへ委譲する（結果はキャッシュせず、呼ぶたびに PATH を走査する）。</remarks>
    public bool IsAvailable() => CodexCliLocator.IsAvailable();

    /// <inheritdoc />
    public async Task StartAsync(
        CodexAppServerSettings settings,
        string clientName,
        string clientTitle,
        string clientVersion,
        CancellationToken cancellationToken = default
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsStarted)
        {
            return;
        }

        // 接続断のあとの再接続では、前の接続の残骸（終了済みプロセス・受信ループ・stdin）がまだ残っている。
        // 掃除せずに作り直すと、Process ハンドルと CancellationTokenSource が参照ごと捨てられて漏れる
        // （IsStarted はプロセスが終了していれば false を返すので、この経路は再接続のたびに通る）
        if (_process is not null || _readerCts is not null || _stdin is not null)
        {
            await StopProcessAsync();
        }

        var (fileName, arguments) = _resolveLaunch();
        var startInfo = CreateStartInfo(fileName, arguments);
        var process = ExternalLauncher.CreateProcess(startInfo);

        if (!process.Start())
        {
            throw new InvalidOperationException(Strings.Codex_ServerStartFailed);
        }

        _process = process;
        // この接続の接続断通知はまだ出していない（再接続のたびに 1 回通知できるようにする）
        Interlocked.Exchange(ref _disconnectedRaised, 0);
        _readerEnded = false;
        // stdout の EOF より先にプロセスの終了を掴めることがあるため、両方から接続断を検知する
        process.Exited += OnProcessExited;
        _stdin = process.StandardInput;
        _stdin.NewLine = "\n";
        _stdin.AutoFlush = true;
        // 受信ループは接続の寿命で生かす＝呼び出し元のトークンへ連結しない。連結すると、起動を頼んだ処理の
        // 取り消し（ターンの中断など）で受信ループだけが止まり、プロセスは生きたまま誰も応答を読まなくなる。
        // 呼び出し元のトークンは下のハンドシェイクの待ちにだけ使う
        _readerCts = new CancellationTokenSource();
        _writeCts = new CancellationTokenSource();
        _readerTask = Task.Run(
            () => ReadLoopAsync(process.StandardOutput, _readerCts.Token),
            CancellationToken.None
        );

        // stderr を非同期で読み捨てる（バッファフルによるデッドロックを防ぐ）。この接続のプロセスだけを読み、
        // EOF（プロセスの終了）で止まる＝フィールドの CTS を読まないので、停止・再接続と競合しない
        _standardError = new StandardErrorDrain(process);

        // initialize/initialized ハンドシェイクが失敗した場合はプロセスをクリーンアップし、
        // IsStarted が false に戻るようにする（次回の EnsureStartedAsync で再接続できるようにする）
        try
        {
            await SendRequestAsync(
                "initialize",
                new
                {
                    clientInfo = new
                    {
                        name = clientName,
                        title = clientTitle,
                        version = clientVersion,
                    },
                    capabilities = new { experimentalApi = true },
                },
                cancellationToken
            );

            await SendNotificationAsync("initialized", null, cancellationToken);
        }
        catch
        {
            // ハンドシェイク失敗時はプロセスだけを終了してフィールドをリセットする
            // （インスタンスは破棄しない＝_writeLock を残し、次回の StartAsync で再接続できるようにする）
            await StopProcessAsync();
            throw;
        }
    }

    /// <summary>app-server を起動する情報を組み立てる</summary>
    /// <remarks>
    /// 作業フォルダはアプリのカレントフォルダでなく、中身の無い <c>%TEMP%\QuickER\codex</c>
    /// （<see cref="BackendWorkingDirectory.ProcessRoot"/>）。実測（codex-cli 0.157.1）では、プロセスの作業フォルダの
    /// <c>.codex/config.toml</c>・<c>AGENTS.md</c> は読まれず、読まれるのはスレッドの cwd（会話ごとに隔離）の側だが、
    /// 版の変更で読むようになっても QuickER の実行フォルダの中身に触れないよう、置き場所を固定する。
    /// </remarks>
    /// <param name="fileName">起動する実行ファイル（包み直し済み）</param>
    /// <param name="arguments">連結済みの引数</param>
    internal static ProcessStartInfo CreateStartInfo(string fileName, string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = BackendWorkingDirectory.ProcessRoot("codex"),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            // BOM なし UTF-8 を使用する（BOM 付きだとサーバー側のJSONパースが失敗するため）
            StandardInputEncoding = TextEncodings.Utf8NoBomLenient,
            StandardOutputEncoding = TextEncodings.Utf8NoBomLenient,
            StandardErrorEncoding = TextEncodings.Utf8NoBomLenient,
        };
        BatchShimProcessGuard.ConfigureShimEnvironment(startInfo);

        return startInfo;
    }

    /// <inheritdoc />
    public async Task<CodexAccountInfo> ReadAccountAsync(
        bool refreshToken,
        CancellationToken cancellationToken = default
    )
    {
        var result = await SendRequestAsync(
            GetAccountMethod,
            new { refreshToken },
            cancellationToken
        );
        return ParseAccountInfo(result);
    }

    /// <inheritdoc />
    public Task<CodexLoginStartResult> LoginWithApiKeyAsync(
        string apiKey,
        CancellationToken cancellationToken = default
    )
    {
        return StartLoginAsync(
            new { type = "apiKey", apiKey },
            CodexLoginType.ApiKey,
            cancellationToken
        );
    }

    /// <inheritdoc />
    public Task<CodexLoginStartResult> StartChatGptLoginAsync(
        CancellationToken cancellationToken = default
    )
    {
        return StartLoginAsync(new { type = "chatgpt" }, CodexLoginType.ChatGpt, cancellationToken);
    }

    /// <inheritdoc />
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await SendRequestAsync(LogoutAccountMethod, null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<CodexThreadInfo> StartThreadAsync(
        CodexThreadStartOptions options,
        CancellationToken cancellationToken = default
    )
    {
        var parameters = new Dictionary<string, object?>();

        if (!string.IsNullOrWhiteSpace(options.Cwd))
        {
            parameters["cwd"] = options.Cwd;
        }

        if (!string.IsNullOrWhiteSpace(options.ModelProvider))
        {
            parameters["modelProvider"] = options.ModelProvider;
        }

        if (!string.IsNullOrWhiteSpace(options.Model))
        {
            parameters["model"] = options.Model;
        }

        if (!string.IsNullOrWhiteSpace(options.ApprovalPolicy))
        {
            parameters["approvalPolicy"] = options.ApprovalPolicy;
        }

        if (!string.IsNullOrWhiteSpace(options.Sandbox))
        {
            parameters["sandbox"] = options.Sandbox;
        }

        if (!string.IsNullOrWhiteSpace(options.DeveloperInstructions))
        {
            parameters["developerInstructions"] = options.DeveloperInstructions;
        }

        if (options.DynamicTools is { Count: > 0 })
        {
            parameters["dynamicTools"] = options
                .DynamicTools.Select(tool => new Dictionary<string, object?>
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    ["deferLoading"] = tool.DeferLoading,
                    ["inputSchema"] = tool.InputSchema,
                })
                .ToArray();
        }

        var result = await SendRequestAsync("thread/start", parameters, cancellationToken);
        return ParseThreadStartResult(result);
    }

    /// <inheritdoc />
    public async Task<CodexTurnInfo> StartTurnAsync(
        string threadId,
        string prompt,
        CancellationToken cancellationToken = default
    )
    {
        var result = await SendRequestAsync(
            "turn/start",
            new { threadId, input = new object[] { new CodexTextInputItem { Text = prompt } } },
            cancellationToken
        );

        return ParseTurnStartResult(result);
    }

    /// <inheritdoc />
    public async Task InterruptTurnAsync(
        string threadId,
        string turnId,
        CancellationToken cancellationToken = default
    )
    {
        await SendRequestAsync("turn/interrupt", new { threadId, turnId }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task RespondToDynamicToolCallAsync(
        int requestId,
        string resultText,
        bool success,
        CancellationToken cancellationToken = default
    )
    {
        EnsureStarted();
        var response = new Dictionary<string, object?>
        {
            ["id"] = requestId,
            ["result"] = new
            {
                contentItems = new object[] { new { type = "inputText", text = resultText } },
                success,
            },
        };
        await SendMessageAsync(response, cancellationToken);
    }

    /// <inheritdoc />
    public Task RespondToApprovalAsync(
        int requestId,
        string decision,
        CancellationToken cancellationToken = default
    ) => RespondToApprovalAsync(requestId, (object)new { decision }, cancellationToken);

    /// <inheritdoc />
    public async Task RespondToApprovalAsync(
        int requestId,
        object result,
        CancellationToken cancellationToken = default
    )
    {
        EnsureStarted();
        var response = new Dictionary<string, object?> { ["id"] = requestId, ["result"] = result };
        await SendMessageAsync(response, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// インスタンスの最終破棄。プロセス停止（<see cref="StopProcessAsync"/>）に加えて
    /// 再利用不能になる <see cref="_writeLock"/> の破棄まで行うため、再接続する可能性がある場面
    /// （ハンドシェイク失敗時など）では呼ばず <see cref="StopProcessAsync"/> を使う。二重呼び出しは無害。
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await StopProcessAsync();
        _writeLock.Dispose();
    }

    /// <inheritdoc />
    /// <remarks>
    /// 公開 API としての停止。実体は内部クリーンアップ（<see cref="StopProcessAsync"/>）と同一で、
    /// 冒頭で受信ループをキャンセルするため意図的な停止として扱われる（<see cref="Disconnected"/> は出ない）。
    /// </remarks>
    public Task StopAsync() => StopProcessAsync();

    /// <summary>子プロセスと受信ループを停止し、再接続できる状態（未起動と同じ状態）へ戻す</summary>
    /// <remarks>
    /// <see cref="_writeLock"/> は破棄しない＝再度 <see cref="StartAsync"/> を呼べば同じインスタンスで再接続できる。
    /// 応答待ちのリクエストは接続断として即座に解消し、タイムアウト（30 秒）まで待たせない。
    /// </remarks>
    internal async Task StopProcessAsync()
    {
        _readerCts?.Cancel();

        // 子プロセスを先に止める。標準入力を先に閉じようとすると、書き込みが詰まっている（相手が読まない）ときに
        // 閉じる処理が失敗し、しかもその後は相手を止めても詰まった書き込みが失敗で終わらなくなる
        if (_process is not null)
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // 既に終了している場合などの例外は破棄する
            }
        }

        // 詰まっている書き込みを取り消し、書き込みロックが手放されるまで待つ（上限つき）。
        // 書き込みの途中で標準入力を閉じると閉じる処理が失敗し、ロックを使っている間に破棄（DisposeAsync）すると
        // 書き込みの側の Release が破棄済みの例外になる
        if (_writeCts is not null)
        {
            _writeCts.Cancel();

            try
            {
                if (await _writeLock.WaitAsync(WriteDrainLimit))
                {
                    _writeLock.Release();
                }
            }
            catch (ObjectDisposedException)
            {
                // 破棄済み（二重の停止）なら待つものは無い
            }
        }

        if (_stdin is not null)
        {
            var stdin = _stdin;
            _stdin = null;

            try
            {
                await stdin.DisposeAsync();
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException)
            {
                // 書き込みの途中・パイプが切れた後は閉じきれない。子プロセスは止めてあるので先へ進む
            }
        }

        if (_readerTask is not null)
        {
            try
            {
                await _readerTask;
            }
            catch
            {
                // 終了時の読み取り例外は破棄する
            }

            _readerTask = null;
        }

        if (_process is not null)
        {
            // 破棄前に購読を解除する（意図的な停止なので接続断としては扱わない）
            _process.Exited -= OnProcessExited;
            _process.Dispose();
            _process = null;
        }

        _readerCts?.Dispose();
        _readerCts = null;
        _writeCts?.Dispose();
        _writeCts = null;

        // 受信ループがキャンセル例外で抜けた場合は末尾の解消処理を通らないため、ここでも取りこぼしを解消する
        FailPendingRequests();
    }

    /// <summary>account/login/start リクエストを送信し、ログイン開始結果を解析して返す</summary>
    /// <param name="fallbackType">応答に type が含まれない場合に採用するログイン方式</param>
    private async Task<CodexLoginStartResult> StartLoginAsync(
        object parameters,
        CodexLoginType fallbackType,
        CancellationToken cancellationToken
    )
    {
        var result = await SendRequestAsync(LoginAccountMethod, parameters, cancellationToken);
        return ParseLoginStartResult(result, fallbackType);
    }

    /// <summary>JSON-RPC リクエストを送信し、対応するレスポンスの result を待機して返す</summary>
    /// <returns>レスポンスの result 要素、result が無い場合は null</returns>
    /// <exception cref="TimeoutException">30 秒以内にレスポンスが返らなかった場合</exception>
    /// <exception cref="InvalidOperationException">サーバーがエラーレスポンスを返した、または接続が切断された場合</exception>
    private async Task<JsonElement?> SendRequestAsync(
        string method,
        object? parameters,
        CancellationToken cancellationToken
    )
    {
        EnsureStarted();

        var requestId = Interlocked.Increment(ref _nextRequestId);
        var completionSource = new TaskCompletionSource<JsonElement?>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        _pendingRequests[requestId] = completionSource;

        // リクエストタイムアウト（30 秒）+ 呼び出し元キャンセルを合成する
        using var timeoutCts = new CancellationTokenSource(RequestTimeoutForTests);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutCts.Token
        );

        using var cancellationRegistration = linkedCts.Token.Register(() =>
        {
            if (_pendingRequests.TryRemove(requestId, out var pending))
            {
                if (timeoutCts.IsCancellationRequested)
                {
                    pending.TrySetException(CreateResponseTimeout(method));
                }
                else
                {
                    pending.TrySetCanceled(cancellationToken);
                }
            }
        });

        try
        {
            // 書き込み（ロック待ちを含む）も 30 秒のタイムアウトと呼び出し元の取り消しの内側に置く
            // （外に置くと、詰まった書き込みがロックを握ったまま全リクエストを止める）
            await SendMessageAsync(
                new Dictionary<string, object?>
                {
                    ["jsonrpc"] = "2.0",
                    ["method"] = method,
                    ["id"] = requestId,
                    ["params"] = parameters,
                },
                linkedCts.Token
            );
        }
        catch (OperationCanceledException) when (linkedCts.IsCancellationRequested)
        {
            // 要求を書き終えていない（ロック待ちか書き込みの途中で取り消した）ので、応答は来ない。応答待ちは見ずに、
            // 取り消しの理由（タイムアウトか呼び出し元の取り消し。取り消しの登録と同じ優先順）を返す。
            // 書き込みの途中の取り消しは接続を捨てるので、その後始末が応答待ちを接続断で先に完了させ得る
            _pendingRequests.TryRemove(requestId, out _);

            // 取り消しの登録か接続断の後始末が先に応答待ちを例外で完了させていたら（または完了させたら）、誰も await しない。
            // 観測しておかないと UnobservedTaskException へ回る
            _ = completionSource.Task.ContinueWith(
                static completed => _ = completed.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted
                    | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );

            if (timeoutCts.IsCancellationRequested)
            {
                throw CreateResponseTimeout(method);
            }

            throw new OperationCanceledException(cancellationToken);
        }

        return await completionSource.Task.ConfigureAwait(false);
    }

    /// <summary>応答のタイムアウトの例外（直近の標準エラーを添える）</summary>
    private TimeoutException CreateResponseTimeout(string method) =>
        new(string.Format(Strings.Codex_ResponseTimeout, method, BuildRecentStandardErrorSuffix()));

    /// <summary>JSON-RPC 通知（id なし、応答を待たないメッセージ）を送信する</summary>
    private async Task SendNotificationAsync(
        string method,
        object? parameters,
        CancellationToken cancellationToken
    )
    {
        EnsureStarted();
        await SendMessageAsync(
            new Dictionary<string, object?>
            {
                ["jsonrpc"] = "2.0",
                ["method"] = method,
                ["params"] = parameters,
            },
            cancellationToken
        );
    }

    /// <summary>ペイロードを JSON にシリアライズし、書き込みロック下で stdin へ 1 行として送信する</summary>
    /// <remarks>
    /// <para>
    /// 書き込みの完了は取り消しと競わせて待つ（<see cref="Task.WaitAsync(CancellationToken)"/>）。子プロセスの標準入力は同期の
    /// パイプで、書き込みへ渡したトークンは「同期の書き込みの最中」にしか効かない。スレッドプールが詰まって書き込みの始まりが
    /// 取り消しとずれると、取り消しが効かないまま書き込みが止まり続ける（実測：プールが詰まった状態で、1 秒で取り消した
    /// 書き込みが 90 秒たっても戻らなかった）。30 秒のタイムアウトも同じトークンなので、競わせないと要求はどちらでも戻らない。
    /// </para>
    /// <para>
    /// 取り消しが勝ったら、書き込みの途中かもしれないので接続を捨てる（子プロセスを止める＝パイプが切れて、止まっていた書き込みも
    /// 失敗で終わる）。書き込みロックは書き込みが終わるまで手放さない（終わっていない書き込みの後ろに次の行を書かせない）。
    /// 先に戻るときは、ロックの解放を書き込みの継続へ渡す（解放はどの経路でもちょうど 1 回）。
    /// </para>
    /// </remarks>
    private async Task SendMessageAsync(object payload, CancellationToken cancellationToken)
    {
        EnsureStarted();
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        // 停止（StopProcessAsync）は、詰まっている書き込みをこのトークンで取り消す
        var stopToken = _writeCts?.Token ?? CancellationToken.None;
        var writeCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            stopToken
        );
        Task? write = null;

        try
        {
            write = _stdin!.WriteLineAsync(json.AsMemory(), writeCts.Token);

            if (WriteCompletionForTests is { } hold)
            {
                write = hold(write);
            }

            await write.WaitAsync(writeCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            // 停止が取り消した。接続は捨てる途中なので、接続断として失敗させる
            throw new InvalidOperationException(Strings.Codex_ConnectionClosed);
        }
        catch (OperationCanceledException)
        {
            // 書き込みの途中で取り消すと、JSON の行が半端に残って以後の行がすべて壊れる。接続を捨てて
            // 接続断の経路（応答待ちの解消・Disconnected）へ流し、次の操作で張り直させる。
            // ロック待ちの段階の取り消しは何も書いていないので、ここへは来ない（接続はそのまま）
            AbortConnection();
            throw;
        }
        finally
        {
            if (write is { IsCompleted: false })
            {
                // 取り消しが先に勝った。書き込みが終わる（接続を捨てたので失敗で終わる）まで、ロックを持ち続ける
                _ = write.ContinueWith(
                    completed =>
                    {
                        // 失敗（接続を捨てたことによるパイプの切断）は観測だけして捨てる
                        _ = completed.Exception;
                        writeCts.Dispose();
                        ReleaseWriteLock();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }
            else
            {
                writeCts.Dispose();
                _writeLock.Release();
            }
        }
    }

    /// <summary>
    /// テスト専用：書き込みのタスクの終わりを差し替える（<c>null</c> なら差し替えない＝製品の振る舞い）
    /// </summary>
    /// <remarks>
    /// 取り消しが書き込みの終わりより先に勝つ経路（ロックの解放を書き込みの継続へ渡す経路）は、プールが詰まったときなどにしか
    /// 起きない。テストは書き込みの終わりを門で止めて、その経路を決定的に通す。
    /// </remarks>
    internal Func<Task, Task>? WriteCompletionForTests { get; set; }

    /// <summary>
    /// テスト専用：リクエストのタイムアウト（既定は 30 秒＝製品の振る舞い。値を変えるのはテストだけ）
    /// </summary>
    /// <remarks>
    /// 呼び出し元の取り消しとこのタイムアウトは、どちらもスレッドプールで走るタイマーで知らされる。プールの待ちが
    /// タイムアウトに届くと、取り消しを処理する時点で両方が立っていて、優先順でタイムアウトとして返る。取り消しの経路を
    /// 確かめるテストは <see cref="Timeout.InfiniteTimeSpan"/> にして、競争の相手を無くす。
    /// </remarks>
    internal TimeSpan RequestTimeoutForTests { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>書き込みの継続から書き込みロックを手放す（破棄の後なら何もしない）</summary>
    /// <remarks>
    /// 停止は、ロックが手放されるのを上限つき（<see cref="WriteDrainLimit"/>）で待ってから先へ進み、最終破棄はロックを破棄する。
    /// 書き込みがその後に終わったときは、手放す相手が無い。
    /// </remarks>
    private void ReleaseWriteLock()
    {
        try
        {
            _writeLock.Release();
        }
        catch (ObjectDisposedException)
        {
            // 最終破棄の後に書き込みが終わった
        }
    }

    /// <summary>stdout を 1 行ずつ読み取り、レスポンス・サーバー発リクエスト・通知に振り分ける受信ループ</summary>
    /// <remarks>
    /// イベントは受信ループのスレッド上で発火するため、購読側で UI スレッドへのディスパッチが必要。
    /// ループがどう終わっても（EOF・読み取りの失敗・キャンセル）応答待ちの全リクエストを切断エラーで完了させ、
    /// 待機側のハングを防ぐ。
    /// </remarks>
    private async Task ReadLoopAsync(StreamReader stdout, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await stdout.ReadLineAsync(cancellationToken).ConfigureAwait(false);

                if (line is null)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;

                    if (
                        root.TryGetProperty("id", out var idElement)
                        && !root.TryGetProperty("method", out _)
                    )
                    {
                        HandleResponse(root, idElement);
                        continue;
                    }

                    if (root.TryGetProperty("method", out var methodElement))
                    {
                        var method = methodElement.GetString() ?? string.Empty;
                        var parameters = root.TryGetProperty("params", out var paramsElement)
                            ? paramsElement.Clone()
                            : (JsonElement?)null;

                        // id を持つ（サーバーからのリクエスト）場合は dynamicTool 呼び出しや承認として扱う
                        if (
                            root.TryGetProperty("id", out var serverReqIdElement)
                            && TryGetRequestId(serverReqIdElement, out var serverRequestId)
                        )
                        {
                            HandleServerRequest(
                                method,
                                serverRequestId,
                                parameters,
                                cancellationToken
                            );
                        }
                        else
                        {
                            HandleNotification(method, parameters);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // 1 行のパース・処理に失敗してもループを継続する
                    Debug.WriteLine($"[CodexAppServerClient] ReadLoop 処理エラー: {ex.Message}");
                }
            }
        }
        finally
        {
            // 後始末は finally に置く＝EOF だけでなく読み取りの例外（パイプの切断など）で抜けたときも走る。
            // 意図的な停止（StopProcessAsync が先に受信ループをキャンセルする）では接続断を通知しない。
            // 未起動扱いへの切り替えは通知より先に行う（購読側がその場で状態を見ても食い違わないように）
            _readerEnded = true;
            FailPendingRequests();

            // 応答待ちが無ければ FailPendingRequests は誰にも伝わらず、購読側のターンが固着する
            RaiseDisconnectedIfUnexpected();
        }
    }

    /// <summary>応答待ちの全リクエストを接続断エラーで完了させ、待機側のハングを防ぐ</summary>
    private void FailPendingRequests()
    {
        foreach (var pending in _pendingRequests.ToArray())
        {
            if (_pendingRequests.TryRemove(pending.Key, out var request))
            {
                request.TrySetException(
                    new InvalidOperationException(Strings.Codex_ConnectionClosed)
                );
            }
        }
    }

    /// <summary>
    /// 壊れた接続を捨てる（子プロセスをツリーごと止める）。終了イベントと受信ループの終わりが、通常の接続断として
    /// 応答待ちの解消と <see cref="Disconnected"/> の通知を行う
    /// </summary>
    private void AbortConnection()
    {
        try
        {
            _process?.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // 既に終了している・破棄済みなら何もしない
        }
    }

    /// <summary>子プロセスの終了イベントを接続断の検知点として扱う</summary>
    private void OnProcessExited(object? sender, EventArgs e) => RaiseDisconnectedIfUnexpected();

    /// <summary>予期しない接続断であれば応答待ちを解消したうえで <see cref="Disconnected"/> を 1 回だけ発火する</summary>
    /// <remarks>
    /// 受信ループの終了とプロセスの終了イベントの両方から呼ばれる。意図的な停止
    /// （<see cref="StopProcessAsync"/> は冒頭で受信ループをキャンセルする）では発火させない。
    /// </remarks>
    private void RaiseDisconnectedIfUnexpected()
    {
        // StopProcessAsync が _readerCts を null にする前にローカルへ取る
        // （CancellationTokenSource.IsCancellationRequested は破棄後も読める）
        var readerCts = _readerCts;

        if (readerCts is null || readerCts.IsCancellationRequested)
        {
            // 未起動、または意図的な停止＝接続断として通知しない
            return;
        }

        if (Interlocked.Exchange(ref _disconnectedRaised, 1) == 1)
        {
            return;
        }

        FailPendingRequests();
        Disconnected?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>レスポンスを応答待ちリクエストへ引き渡し、error なら例外、result なら値として完了させる</summary>
    private void HandleResponse(JsonElement root, JsonElement idElement)
    {
        if (!TryGetRequestId(idElement, out var requestId))
        {
            return;
        }

        if (!_pendingRequests.TryRemove(requestId, out var pending))
        {
            return;
        }

        if (root.TryGetProperty("error", out var errorElement))
        {
            pending.TrySetException(new InvalidOperationException(BuildErrorMessage(errorElement)));
            return;
        }

        var result = root.TryGetProperty("result", out var resultElement)
            ? resultElement.Clone()
            : (JsonElement?)null;
        pending.TrySetResult(result);
    }

    /// <summary>サーバー発リクエスト（dynamicTool 呼び出し・各種承認要求）を対応するイベントへ振り分ける</summary>
    /// <remarks>
    /// 正常な応答はイベント購読側が <see cref="RespondToDynamicToolCallAsync"/> / <see cref="RespondToApprovalAsync"/> で返す。
    /// 購読側へ渡せないリクエストには、ここで JSON-RPC のエラー応答を 1 回だけ返す（リクエストには必ず応答が要り、
    /// 返さないとサーバーが応答を永久に待つ）＝扱えないメソッド・購読者がいない場合は <c>-32601</c>、
    /// パラメータを解釈できない場合は <c>-32602</c>、購読側が同期的に例外を投げた場合は <c>-32603</c>。
    /// </remarks>
    private void HandleServerRequest(
        string method,
        int requestId,
        JsonElement? parameters,
        CancellationToken cancellationToken
    )
    {
        switch (method)
        {
            case "item/tool/call":
                DispatchServerRequest(
                    method,
                    requestId,
                    DynamicToolCallReceived,
                    () => ParseDynamicToolCallRequest(requestId, parameters),
                    cancellationToken
                );
                break;

            case "item/commandExecution/requestApproval":
            case "item/fileChange/requestApproval":
            case "item/permissions/requestApproval":
                DispatchServerRequest(
                    method,
                    requestId,
                    ApprovalRequested,
                    () => ParseApprovalRequest(requestId, method, parameters),
                    cancellationToken
                );
                break;

            default:
                RespondWithError(
                    requestId,
                    JsonRpcMethodNotFound,
                    $"Method not found: {method}",
                    cancellationToken
                );
                break;
        }
    }

    /// <summary>サーバー発リクエストを解析して購読側へ渡し、渡せなければエラー応答を返す</summary>
    /// <param name="method">リクエストのメソッド名（エラー応答の文言に使う）</param>
    /// <param name="requestId">リクエスト ID（エラー応答の宛先）</param>
    /// <param name="handler">渡す先のイベント（購読者がいなければ null）</param>
    /// <param name="parse">パラメータの解析（例外は「パラメータを解釈できない」として扱う）</param>
    /// <param name="cancellationToken">エラー応答の送信を打ち切るトークン（受信ループのもの）</param>
    private void DispatchServerRequest<TRequest>(
        string method,
        int requestId,
        EventHandler<TRequest>? handler,
        Func<TRequest> parse,
        CancellationToken cancellationToken
    )
    {
        if (handler is null)
        {
            // 購読者がいない＝このクライアントの利用者はこのメソッドを扱わない（例: モック生成は承認要求を購読しない）
            RespondWithError(
                requestId,
                JsonRpcMethodNotFound,
                $"Method not supported by this client: {method}",
                cancellationToken
            );
            return;
        }

        TRequest request;

        try
        {
            request = parse();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[CodexAppServerClient] {method} のパラメータを解釈できません: {ex.Message}"
            );
            RespondWithError(
                requestId,
                JsonRpcInvalidParams,
                $"Invalid params for '{method}'.",
                cancellationToken
            );
            return;
        }

        try
        {
            handler(this, request);
        }
        catch (Exception ex)
        {
            // 購読側は応答を非同期に返す作りなので、同期的に投げた＝誰も応答しないまま終わったということ
            Debug.WriteLine($"[CodexAppServerClient] {method} の処理で例外: {ex.Message}");
            RespondWithError(
                requestId,
                JsonRpcInternalError,
                $"Internal error while handling '{method}'.",
                cancellationToken
            );
        }
    }

    /// <summary>サーバー発リクエストへ JSON-RPC のエラー応答を返す（受信ループを止めないよう完了を待たない）</summary>
    /// <remarks>
    /// 受信ループの中で stdin への書き込みを待つと、両方向のパイプが詰まったときに相互待ちになり得るため待たない。
    /// 書き込みは他の送信と同じ <see cref="SendMessageAsync"/>（<see cref="_writeLock"/> で 1 行ずつ直列化）を通る。
    /// 送信の失敗（接続断・停止）は診断出力だけに残す。文言は機械向けなので英語固定。
    /// </remarks>
    private void RespondWithError(
        int requestId,
        int code,
        string message,
        CancellationToken cancellationToken
    )
    {
        _ = SendErrorResponseAsync();

        async Task SendErrorResponseAsync()
        {
            try
            {
                await SendMessageAsync(
                        new Dictionary<string, object?>
                        {
                            ["id"] = requestId,
                            ["error"] = new { code, message },
                        },
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(
                    $"[CodexAppServerClient] エラー応答（id={requestId}）を送れませんでした: {ex.Message}"
                );
            }
        }
    }

    /// <summary>通知を解析し、汎用イベント <see cref="NotificationReceived"/> と各種別イベントへ振り分ける</summary>
    private void HandleNotification(string method, JsonElement? parameters)
    {
        NotificationReceived?.Invoke(
            this,
            new CodexJsonRpcNotification { Method = method, Params = parameters }
        );

        switch (method)
        {
            case "account/login/completed":
                LoginCompleted?.Invoke(this, ParseLoginCompletedNotification(parameters));
                break;

            case "account/updated":
                AccountUpdated?.Invoke(this, ParseAccountUpdatedNotification(parameters));
                break;

            case "thread/started":
                ThreadStarted?.Invoke(this, ParseThreadStartedNotification(parameters));
                break;

            case "turn/started":
                TurnStarted?.Invoke(this, ParseTurnStartedNotification(parameters));
                break;

            case "item/agentMessage/delta":
                AgentMessageDeltaReceived?.Invoke(
                    this,
                    ParseAgentMessageDeltaNotification(parameters)
                );
                break;

            case "item/started":
                ItemStarted?.Invoke(this, ParseItemStartedNotification(parameters));
                break;

            case "item/completed":
                ItemCompleted?.Invoke(this, ParseItemCompletedNotification(parameters));
                break;

            case "turn/completed":
                TurnCompleted?.Invoke(this, ParseTurnCompletedNotification(parameters));
                break;
        }
    }

    /// <summary>thread/start レスポンスからスレッド情報を取り出す</summary>
    /// <exception cref="InvalidOperationException">応答に thread 要素が含まれない場合</exception>
    private static CodexThreadInfo ParseThreadStartResult(JsonElement? result)
    {
        if (
            result is not JsonElement element
            || !element.TryGetProperty("thread", out var threadElement)
        )
        {
            throw new InvalidOperationException(Strings.Codex_ThreadStartMissingThread);
        }

        return ParseThreadInfo(threadElement);
    }

    /// <summary>turn/start レスポンスからターン情報を取り出す</summary>
    /// <exception cref="InvalidOperationException">応答に turn 要素が含まれない場合</exception>
    private static CodexTurnInfo ParseTurnStartResult(JsonElement? result)
    {
        if (
            result is not JsonElement element
            || !element.TryGetProperty("turn", out var turnElement)
        )
        {
            throw new InvalidOperationException(Strings.Codex_TurnStartMissingTurn);
        }

        return ParseTurnInfo(turnElement);
    }

    /// <summary>account/read レスポンスをアカウント情報へ変換する</summary>
    /// <remarks>account 要素が null の場合は未ログイン（<see cref="CodexAuthMode.None"/>）として扱う。</remarks>
    private static CodexAccountInfo ParseAccountInfo(JsonElement? result)
    {
        if (result is not JsonElement element)
        {
            return new CodexAccountInfo();
        }

        var requiresOpenAiAuth =
            element.TryGetProperty("requiresOpenaiAuth", out var requiresElement)
            && requiresElement.ValueKind == JsonValueKind.True;

        if (
            !element.TryGetProperty("account", out var accountElement)
            || accountElement.ValueKind == JsonValueKind.Null
        )
        {
            return new CodexAccountInfo
            {
                RequiresOpenAiAuth = requiresOpenAiAuth,
                AuthMode = CodexAuthMode.None,
            };
        }

        var accountType = accountElement.TryGetProperty("type", out var typeElement)
            ? typeElement.GetString()
            : null;
        return new CodexAccountInfo
        {
            RequiresOpenAiAuth = requiresOpenAiAuth,
            AuthMode = ParseAuthMode(accountType),
            Email = accountElement.TryGetProperty("email", out var emailElement)
                ? emailElement.GetString()
                : null,
            PlanType = accountElement.TryGetProperty("planType", out var planElement)
                ? planElement.GetString()
                : null,
        };
    }

    /// <summary>thread/started 通知のパラメータを解析する</summary>
    /// <exception cref="InvalidOperationException">通知に thread 要素が含まれない場合</exception>
    private static CodexThreadStartedNotification ParseThreadStartedNotification(
        JsonElement? parameters
    )
    {
        if (
            parameters is not JsonElement element
            || !element.TryGetProperty("thread", out var threadElement)
        )
        {
            throw new InvalidOperationException(Strings.Codex_ThreadStartedMissingThread);
        }

        return new CodexThreadStartedNotification { Thread = ParseThreadInfo(threadElement) };
    }

    /// <summary>turn/started 通知のパラメータを解析する</summary>
    /// <remarks>threadId は camelCase と旧形式（thread_id）の両方に対応し、欠落要素は既定値で補完する。</remarks>
    private static CodexTurnStartedNotification ParseTurnStartedNotification(
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            return new CodexTurnStartedNotification
            {
                ThreadId = string.Empty,
                Turn = new CodexTurnInfo { Id = string.Empty, Status = "inProgress" },
            };
        }

        var threadId =
            element.TryGetProperty("threadId", out var threadIdElement)
                ? threadIdElement.GetString() ?? string.Empty
            : element.TryGetProperty("thread_id", out var legacyThreadIdElement)
                ? legacyThreadIdElement.GetString() ?? string.Empty
            : string.Empty;

        if (!element.TryGetProperty("turn", out var turnElement))
        {
            return new CodexTurnStartedNotification
            {
                ThreadId = threadId,
                Turn = new CodexTurnInfo { Id = string.Empty, Status = "inProgress" },
            };
        }

        return new CodexTurnStartedNotification
        {
            ThreadId = threadId,
            Turn = ParseTurnInfo(turnElement),
        };
    }

    /// <summary>item/agentMessage/delta 通知のパラメータを解析する</summary>
    private static CodexAgentMessageDeltaNotification ParseAgentMessageDeltaNotification(
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            return new CodexAgentMessageDeltaNotification();
        }

        return new CodexAgentMessageDeltaNotification
        {
            ThreadId = element.TryGetProperty("threadId", out var threadIdElement)
                ? threadIdElement.GetString()
                : null,
            TurnId = element.TryGetProperty("turnId", out var turnIdElement)
                ? turnIdElement.GetString()
                : null,
            Delta = element.TryGetProperty("delta", out var deltaElement)
                ? deltaElement.GetString() ?? string.Empty
                : string.Empty,
        };
    }

    /// <summary>turn/completed 通知のパラメータを解析する</summary>
    /// <remarks>threadId は camelCase と旧形式（thread_id）の両方に対応し、欠落要素は既定値で補完する。</remarks>
    private static CodexTurnCompletedNotification ParseTurnCompletedNotification(
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            return new CodexTurnCompletedNotification
            {
                ThreadId = string.Empty,
                Turn = new CodexTurnInfo { Id = string.Empty, Status = "completed" },
            };
        }

        var threadId =
            element.TryGetProperty("threadId", out var threadIdElement)
                ? threadIdElement.GetString() ?? string.Empty
            : element.TryGetProperty("thread_id", out var legacyThreadIdElement)
                ? legacyThreadIdElement.GetString() ?? string.Empty
            : string.Empty;

        if (!element.TryGetProperty("turn", out var turnElement))
        {
            return new CodexTurnCompletedNotification
            {
                ThreadId = threadId,
                Turn = new CodexTurnInfo { Id = string.Empty, Status = "completed" },
            };
        }

        return new CodexTurnCompletedNotification
        {
            ThreadId = threadId,
            Turn = ParseTurnInfo(turnElement),
        };
    }

    /// <summary>item/started 通知のパラメータを解析する</summary>
    private static CodexItemStartedNotification ParseItemStartedNotification(
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            return new CodexItemStartedNotification();
        }

        var itemId = default(string?);
        var itemType = default(string?);

        if (element.TryGetProperty("item", out var itemElement))
        {
            itemId = itemElement.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            itemType = itemElement.TryGetProperty("type", out var typeEl)
                ? typeEl.GetString()
                : null;
        }

        return new CodexItemStartedNotification
        {
            ThreadId = element.TryGetProperty("threadId", out var threadIdEl)
                ? threadIdEl.GetString()
                : null,
            TurnId = element.TryGetProperty("turnId", out var turnIdEl)
                ? turnIdEl.GetString()
                : null,
            ItemId = itemId,
            ItemType = itemType,
        };
    }

    /// <summary>item/completed 通知のパラメータを解析する</summary>
    private static CodexItemCompletedNotification ParseItemCompletedNotification(
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            return new CodexItemCompletedNotification();
        }

        var itemId = default(string?);
        var itemType = default(string?);

        if (element.TryGetProperty("item", out var itemElement))
        {
            itemId = itemElement.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            itemType = itemElement.TryGetProperty("type", out var typeEl)
                ? typeEl.GetString()
                : null;
        }

        return new CodexItemCompletedNotification
        {
            ThreadId = element.TryGetProperty("threadId", out var threadIdEl)
                ? threadIdEl.GetString()
                : null,
            TurnId = element.TryGetProperty("turnId", out var turnIdEl)
                ? turnIdEl.GetString()
                : null,
            ItemId = itemId,
            ItemType = itemType,
        };
    }

    /// <summary>item/tool/call リクエストのパラメータを解析する</summary>
    /// <exception cref="InvalidOperationException">パラメータが存在しない場合</exception>
    private static CodexDynamicToolCallRequest ParseDynamicToolCallRequest(
        int requestId,
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            throw new InvalidOperationException(Strings.Codex_ToolCallUninterpretable);
        }

        return new CodexDynamicToolCallRequest
        {
            RequestId = requestId,
            ThreadId = element.TryGetProperty("threadId", out var threadIdEl)
                ? threadIdEl.GetString() ?? string.Empty
                : string.Empty,
            TurnId = element.TryGetProperty("turnId", out var turnIdEl)
                ? turnIdEl.GetString() ?? string.Empty
                : string.Empty,
            CallId = element.TryGetProperty("callId", out var callIdEl)
                ? callIdEl.GetString() ?? string.Empty
                : string.Empty,
            Tool = element.TryGetProperty("tool", out var toolEl)
                ? toolEl.GetString() ?? string.Empty
                : string.Empty,
            Arguments = element.TryGetProperty("arguments", out var argsEl)
                ? argsEl.Clone()
                : default,
        };
    }

    /// <summary>承認リクエスト（requestApproval 系メソッド）のパラメータを解析する</summary>
    private static CodexApprovalRequest ParseApprovalRequest(
        int requestId,
        string method,
        JsonElement? parameters
    )
    {
        var element = parameters is JsonElement el ? el : default;
        return new CodexApprovalRequest
        {
            RequestId = requestId,
            Method = method,
            ThreadId =
                element.ValueKind != JsonValueKind.Undefined
                && element.TryGetProperty("threadId", out var threadIdEl)
                    ? threadIdEl.GetString()
                    : null,
            TurnId =
                element.ValueKind != JsonValueKind.Undefined
                && element.TryGetProperty("turnId", out var turnIdEl)
                    ? turnIdEl.GetString()
                    : null,
            ItemId =
                element.ValueKind != JsonValueKind.Undefined
                && element.TryGetProperty("itemId", out var itemIdEl)
                    ? itemIdEl.GetString()
                    : null,
        };
    }

    /// <summary>thread 要素をスレッド情報へ変換する</summary>
    private static CodexThreadInfo ParseThreadInfo(JsonElement threadElement)
    {
        return new CodexThreadInfo
        {
            Id = threadElement.TryGetProperty("id", out var idElement)
                ? idElement.GetString() ?? string.Empty
                : string.Empty,
            Preview = threadElement.TryGetProperty("preview", out var previewElement)
                ? previewElement.GetString() ?? string.Empty
                : string.Empty,
            ModelProvider = threadElement.TryGetProperty("modelProvider", out var providerElement)
                ? providerElement.GetString()
                : null,
            Ephemeral =
                threadElement.TryGetProperty("ephemeral", out var ephemeralElement)
                && ephemeralElement.ValueKind == JsonValueKind.True,
        };
    }

    /// <summary>turn 要素をターン情報へ変換する</summary>
    private static CodexTurnInfo ParseTurnInfo(JsonElement turnElement)
    {
        // ターン失敗時のエラーメッセージは turn.error.message に格納されている
        string? errorMessage = null;

        if (
            turnElement.TryGetProperty("error", out var errorElement)
            && errorElement.ValueKind == JsonValueKind.Object
        )
        {
            errorMessage = errorElement.TryGetProperty("message", out var msgElement)
                ? msgElement.GetString()
                : null;
        }

        return new CodexTurnInfo
        {
            Id = turnElement.TryGetProperty("id", out var idElement)
                ? idElement.GetString() ?? string.Empty
                : string.Empty,
            Status = turnElement.TryGetProperty("status", out var statusElement)
                ? statusElement.GetString() ?? string.Empty
                : string.Empty,
            Error = errorMessage,
        };
    }

    /// <summary>account/login/start レスポンスをログイン開始結果へ変換する</summary>
    private static CodexLoginStartResult ParseLoginStartResult(
        JsonElement? result,
        CodexLoginType fallbackType
    )
    {
        if (result is not JsonElement element)
        {
            return new CodexLoginStartResult { Type = fallbackType };
        }

        var rawType = element.TryGetProperty("type", out var typeElement)
            ? typeElement.GetString()
            : null;
        return new CodexLoginStartResult
        {
            Type = ParseLoginType(rawType, fallbackType),
            LoginId = element.TryGetProperty("loginId", out var loginIdElement)
                ? loginIdElement.GetString()
                : null,
            AuthUrl = element.TryGetProperty("authUrl", out var authUrlElement)
                ? authUrlElement.GetString()
                : null,
        };
    }

    /// <summary>account/login/completed 通知のパラメータを解析する</summary>
    private static CodexLoginCompletedNotification ParseLoginCompletedNotification(
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            return new CodexLoginCompletedNotification
            {
                Success = false,
                Error = Strings.Codex_LoginCompletedUninterpretable,
            };
        }

        return new CodexLoginCompletedNotification
        {
            LoginId = element.TryGetProperty("loginId", out var loginIdElement)
                ? loginIdElement.GetString()
                : null,
            Success =
                element.TryGetProperty("success", out var successElement)
                && successElement.ValueKind == JsonValueKind.True,
            Error =
                element.TryGetProperty("error", out var errorElement)
                && errorElement.ValueKind != JsonValueKind.Null
                    ? errorElement.GetString()
                    : null,
        };
    }

    /// <summary>account/updated 通知のパラメータを解析する</summary>
    private static CodexAccountUpdatedNotification ParseAccountUpdatedNotification(
        JsonElement? parameters
    )
    {
        if (parameters is not JsonElement element)
        {
            return new CodexAccountUpdatedNotification { AuthMode = CodexAuthMode.None };
        }

        return new CodexAccountUpdatedNotification
        {
            AuthMode = ParseAuthMode(
                element.TryGetProperty("authMode", out var modeElement)
                    ? modeElement.GetString()
                    : null
            ),
            PlanType =
                element.TryGetProperty("planType", out var planElement)
                && planElement.ValueKind != JsonValueKind.Null
                    ? planElement.GetString()
                    : null,
        };
    }

    /// <summary>認証モード文字列を <see cref="CodexAuthMode"/> へ変換する</summary>
    /// <remarks>サーバーが "apiKey" / "apikey" 等の表記揺れを返す場合に備え、大文字小文字を無視して比較する。</remarks>
    private static CodexAuthMode ParseAuthMode(string? rawMode)
    {
        return rawMode?.ToLowerInvariant() switch
        {
            "apikey" => CodexAuthMode.ApiKey,
            "chatgpt" => CodexAuthMode.ChatGpt,
            _ => CodexAuthMode.None,
        };
    }

    /// <summary>ログイン種別文字列を <see cref="CodexLoginType"/> へ変換する</summary>
    /// <param name="fallbackType">未知の文字列・null の場合に採用するログイン方式</param>
    private static CodexLoginType ParseLoginType(string? rawType, CodexLoginType fallbackType)
    {
        return rawType switch
        {
            "apiKey" => CodexLoginType.ApiKey,
            "chatgpt" => CodexLoginType.ChatGpt,
            _ => fallbackType,
        };
    }

    /// <summary>JSON-RPC の id 要素を int として解釈する（数値・数値文字列の両形式に対応）</summary>
    /// <returns>解釈に成功した場合 true</returns>
    private static bool TryGetRequestId(JsonElement idElement, out int requestId)
    {
        switch (idElement.ValueKind)
        {
            case JsonValueKind.Number:
                return idElement.TryGetInt32(out requestId);
            case JsonValueKind.String:
                return int.TryParse(idElement.GetString(), out requestId);
            default:
                requestId = default;
                return false;
        }
    }

    /// <summary>codex コマンドに渡す app-server 起動引数（stdio リッスン指定 + 追加引数）を組み立てる</summary>
    private static string BuildArguments(string additionalArguments)
    {
        var suffix = string.IsNullOrWhiteSpace(additionalArguments)
            ? string.Empty
            : $" {additionalArguments.Trim()}";
        return $"app-server --listen stdio://{suffix}".Trim();
    }

    /// <summary>PATH から解決した codex の実体から、app-server の起動に使う実行ファイル名と引数を決める</summary>
    /// <remarks>
    /// 起動は解決済みのフルパスで行い、名前だけを渡して探索を <see cref="Process.Start()"/> に委ねない
    /// （防御の二重化。実測では .NET 10 の Process.Start はカレントフォルダ・<c>WorkingDirectory</c> を探さない）。
    /// </remarks>
    /// <param name="resolvedPath">PATH から解決した実行ファイルのフルパス（未検出なら null）</param>
    /// <exception cref="Win32Exception">
    /// codex が見つからない場合（名前だけで起動したときに Process.Start が投げるのと同じ ERROR_FILE_NOT_FOUND）
    /// </exception>
    internal static (string fileName, string arguments) ResolveLaunch(string? resolvedPath) =>
        ResolveStartInfo(
            resolvedPath ?? throw new Win32Exception(ErrorFileNotFound),
            BuildArguments(string.Empty)
        );

    /// <summary>プロセス起動に使う実行ファイル名と引数を決定する</summary>
    /// <remarks>
    /// codex コマンドの実体が .cmd / .bat（npm のシム等）の場合、<c>UseShellExecute = false</c> では直接起動できないため
    /// cmd.exe /c でラップして stdin/stdout のリダイレクトを機能させる。ラップと入力の検証は
    /// <see cref="BatchShimProcessGuard"/>（3 バックエンド共有）が担う。シムでなければ解決済みのフルパスを
    /// そのまま起動に使う（PATH の解決は <see cref="CodexCliLocator"/> が claude / copilot と同じ規則で行う）。
    /// </remarks>
    /// <param name="resolvedPath">PATH から解決済みの実行ファイルのフルパス</param>
    /// <param name="appServerArguments">app-server の起動引数</param>
    internal static (string fileName, string arguments) ResolveStartInfo(
        string resolvedPath,
        string appServerArguments
    ) =>
        BatchShimProcessGuard.WrapCommandLine(
            resolvedPath,
            appServerArguments,
            Strings.Codex_PathHasQuote,
            Strings.Codex_PathHasEnvExpansion,
            Strings.Codex_ArgHasCmdMeta,
            Strings.Codex_ArgHasNewline
        );

    /// <summary>JSON-RPC エラーレスポンスの error 要素からユーザー向けエラーメッセージを組み立てる</summary>
    private static string BuildErrorMessage(JsonElement errorElement)
    {
        var codeText = errorElement.TryGetProperty("code", out var codeElement)
            ? codeElement.ToString()
            : "unknown";
        var messageText = errorElement.TryGetProperty("message", out var messageElement)
            ? messageElement.GetString()
            : Strings.Codex_ServerErrorFallback;
        return $"{messageText} (code: {codeText})";
    }

    /// <summary>直近の標準エラー出力をタイムアウトメッセージへの補足文として返す</summary>
    /// <returns>stderr が空の場合は空文字列</returns>
    internal string BuildRecentStandardErrorSuffix()
    {
        var lines = _standardError?.RecentLines ?? [];

        return lines.Count == 0 ? string.Empty : $" stderr: {string.Join(" | ", lines)}";
    }

    /// <summary>サーバープロセスが通信可能であることを検証する</summary>
    /// <exception cref="InvalidOperationException">未起動または既に終了している場合</exception>
    private void EnsureStarted()
    {
        if (!IsStarted)
        {
            throw new InvalidOperationException(Strings.Codex_ServerNotStarted);
        }
    }
}
