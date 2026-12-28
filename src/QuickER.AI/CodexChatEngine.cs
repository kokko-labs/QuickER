using System.IO;
using System.Text.Json;
using QuickER.AI.Resources;
using QuickER.Mcp;

namespace QuickER.AI;

/// <summary>Codex の接続・アカウント認証状態のスナップショット（UI 表示用）</summary>
/// <param name="IsStarted">App Server へ接続済みか</param>
/// <param name="RequiresOpenAiAuth">OpenAI 認証が必要か</param>
/// <param name="AuthMode">認証モード</param>
/// <param name="AccountSummary">アカウント概要文言</param>
/// <param name="IsCliMissing">codex CLI が PATH で見つからないか（真なら接続は試行されていない）</param>
/// <param name="Guidance">状態依存の案内文（未検出＝インストール案内・接続失敗＝理由。正常時は空）</param>
public readonly record struct CodexAuthState(
    bool IsStarted,
    bool RequiresOpenAiAuth,
    CodexAuthMode AuthMode,
    string AccountSummary,
    bool IsCliMissing = false,
    string Guidance = ""
);

/// <summary>
/// Codex App Server を <see cref="IErChatEngine"/> として扱うエンジン。
/// JSON-RPC クライアントの通知（delta / tool call / turn 完了）を共通イベントへ変換し、
/// Codex 固有の接続・認証（ChatGPT / API キー）も公開する
/// </summary>
public sealed class CodexChatEngine : IErChatEngine
{
    private const string OpenAiProviderName = "openai";
    private const string ClientName = "erdesigner";
    private const string ClientTitle = "QuickER";
    private const string ClientVersion = "1.0.0";
    private const string ApprovalPolicyNever = "never";

    /// <summary>チャットのスレッドへ与えるサンドボックス（読み取り専用＝作業フォルダへも書かせない）</summary>
    /// <remarks>
    /// 内蔵チャットの仕事は ER 図の編集（dynamicTools 経由）だけで、ファイルを書く必要が無い。
    /// モック生成側（<c>CodexMockProjectAgent</c>）は出力フォルダへ書くのが目的なので
    /// <c>workspace-write</c> のままで、ここだけが read-only になる。
    /// </remarks>
    private const string SandboxReadOnly = "read-only";

    /// <summary>commandExecution / fileChange 承認への拒否決定（ターンは継続する。cancel はターン中断）</summary>
    private const string ApprovalDecisionDecline = "decline";

    /// <summary>権限昇格の承認要求（item/permissions/requestApproval）の種別名</summary>
    private const string PermissionsApprovalKind = "permissions";

    /// <summary>権限付与のスコープ（turn＝このターン限り）</summary>
    private const string PermissionsScopeTurn = "turn";

    private readonly ICodexAppServerClient _client;
    private readonly IErDiagramToolHost? _toolHost;
    private readonly IUiDispatcher _dispatcher;
    private readonly ErChatProfile _profile;

    private string? _currentThreadId;
    private string? _currentTurnId;

    /// <summary>ターン実行中フラグ（1=実行中・0=非実行。<see cref="TryCompleteTurn"/> と対で Interlocked 操作する）</summary>
    private int _turnInProgress;

    /// <summary>
    /// ターンの Id の控え（<see cref="_currentTurnId"/>・<see cref="_sendCount"/>・<see cref="_endedTurnIds"/>）の更新を、
    /// 送信のスレッドと受信ループのスレッドの間で直列にするロック
    /// </summary>
    private readonly Lock _turnIdGate = new();

    /// <summary>送信の回数（開始の応答が、いまの送信のものかを見分ける）</summary>
    private int _sendCount;

    /// <summary>終わったと分かっているターンの Id（遅れて届いた通知を、次のターンのものと取り違えない）</summary>
    private readonly HashSet<string> _endedTurnIds = [];

    /// <summary>スレッドの作業フォルダ（初回のスレッド開始時に作る一時フォルダ。破棄時に消す）</summary>
    private string _workingDirectory = string.Empty;

    /// <summary>使用するモデルプロバイダー（例: openai, ollama-launch）</summary>
    public string ModelProvider { get; set; } = OpenAiProviderName;

    /// <summary>使用するモデル名（空なら Codex 既定）</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>App Server へ接続済みか</summary>
    public bool IsStarted { get; private set; }

    /// <summary>OpenAI 認証が必要か（サーバーが返すフラグ）</summary>
    public bool RequiresOpenAiAuth { get; private set; } = true;

    /// <summary>現在の認証モード</summary>
    public CodexAuthMode AuthMode { get; private set; }

    /// <summary>アカウント概要の表示文言</summary>
    public string AccountSummary { get; private set; } = Strings.Codex_NotConnected;

    /// <summary>codex CLI が PATH で見つからないか（真なら接続は試行していない）</summary>
    public bool IsCliMissing { get; private set; }

    /// <summary>
    /// 下段に表示する状態依存の案内文（未検出＝インストール案内・接続失敗＝その理由。正常時は空）。
    /// Claude Code 側の <see cref="ClaudeCodeChatEngine.Guidance"/> と同じ役割
    /// </summary>
    public string Guidance { get; private set; } = string.Empty;

    /// <summary>現在のプロバイダーが openai か（openai のみ認証が必要）</summary>
    public bool IsOpenAiProvider =>
        string.IsNullOrWhiteSpace(ModelProvider)
        || ModelProvider.Trim().Equals(OpenAiProviderName, StringComparison.OrdinalIgnoreCase);

    /// <summary>ログイン済みか</summary>
    public bool IsLoggedIn => AuthMode != CodexAuthMode.None;

    /// <summary>認証状態が変化したときに発火する（UI 反映用）</summary>
    public event EventHandler<CodexAuthState>? AuthStateChanged;

    /// <inheritdoc />
    public event EventHandler<string>? AssistantDeltaReceived;

    /// <inheritdoc />
    public event EventHandler<ErChatToolActivity>? ToolActivityReceived;

    /// <inheritdoc />
    public event EventHandler<ErChatTurnResult>? TurnCompleted;

    /// <inheritdoc />
    public event EventHandler<string>? StatusChanged;

    /// <summary>クライアント・ツールホスト・ディスパッチャを指定して生成し、通知イベントを購読する</summary>
    /// <param name="client">Codex App Server クライアント</param>
    /// <param name="toolHost">ER 図操作ツールの実行ホスト（null ならツール無効）</param>
    /// <param name="dispatcher">UI スレッドへのマーシャリング</param>
    /// <param name="profile">用途プロファイル（ツール定義・developer instructions。合成ルートが明示的に指定する）</param>
    public CodexChatEngine(
        ICodexAppServerClient client,
        IErDiagramToolHost? toolHost,
        IUiDispatcher dispatcher,
        ErChatProfile profile
    )
    {
        _client = client;
        _toolHost = toolHost;
        _dispatcher = dispatcher;
        _profile = profile;
        _client.AgentMessageDeltaReceived += OnAgentMessageDelta;
        _client.TurnCompleted += OnTurnCompleted;
        _client.DynamicToolCallReceived += OnDynamicToolCallReceived;
        _client.ApprovalRequested += OnApprovalRequested;
        _client.AccountUpdated += OnAccountUpdated;
        _client.LoginCompleted += OnLoginCompleted;
        _client.NotificationReceived += OnNotificationReceived;
        _client.Disconnected += OnDisconnected;
    }

    /// <inheritdoc />
    public bool IsReady => IsStarted && (!IsOpenAiProvider || !RequiresOpenAiAuth || IsLoggedIn);

    /// <inheritdoc />
    /// <remarks>Codex は添付プロトコルが未対応のため添付不可（UI 側で無効化・防御的にガードもする）。</remarks>
    public AttachmentSupport AttachmentSupport => AttachmentSupportResolver.Codex;

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await ConnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>App Server を起動・接続し、アカウント状態を復元する</summary>
    /// <remarks>
    /// <para>
    /// codex CLI が PATH に無いときはプロセス起動を試みず、未検出（赤・インストール案内）として返す。
    /// 起動を試みると Win32Exception になり「接続に失敗しました」という的外れな理由しか出せないため。
    /// </para>
    /// <para>
    /// 接続が実行中のあいだに重ねて呼ばれたら、新しく接続せず実行中の接続を待つ（<see cref="SingleFlight"/>）。
    /// 2 本目が 1 本目の起動直後・ハンドシェイク前の状態を「起動済み」と見て、アカウント状態を早く読みに行かないため。
    /// 相乗りした呼び出しの <paramref name="cancellationToken"/> は待つのをやめることにだけ効く
    /// （起動した呼び出しのトークンは接続へ渡るので、その取り消しは相乗りした呼び出しにも届く）。
    /// </para>
    /// </remarks>
    public Task ConnectAsync(CancellationToken cancellationToken = default) =>
        _connect.RunAsync(ConnectCoreAsync, cancellationToken);

    /// <summary>接続を重ねて走らせないための共有（実行中のあいだだけ）</summary>
    private readonly SingleFlight _connect = new();

    /// <summary><see cref="ConnectAsync"/> の本体</summary>
    private async Task ConnectCoreAsync(CancellationToken cancellationToken)
    {
        if (!EnsureCliAvailable())
        {
            RaiseAuthStateChanged();
            return;
        }

        try
        {
            await _client
                .StartAsync(
                    BuildSettings(),
                    ClientName,
                    ClientTitle,
                    ClientVersion,
                    cancellationToken
                )
                .ConfigureAwait(false);
            Guidance = string.Empty;
        }
        catch (Exception ex)
        {
            // 検出はできたが起動に失敗した場合は、従来の通知に加えて案内文にも理由を残す
            Guidance = string.Format(Strings.Codex_ConnectFailed, ex.Message);
            StatusChanged?.Invoke(this, Guidance);
        }

        IsStarted = _client.IsStarted;

        if (IsStarted)
        {
            await ReadAccountStateAsync(cancellationToken).ConfigureAwait(false);
        }

        RaiseAuthStateChanged();
    }

    /// <summary>アカウント状態を再取得して反映する（未接続ならまず接続からやり直す）</summary>
    /// <remarks>
    /// 「再確認」ボタンの入口。未接続のまま未接続表示へリセットするだけでは復帰手段が無いため、
    /// 先に <see cref="ConnectAsync"/> を試みる（未検出ならその中で案内へ落ちる）。
    /// </remarks>
    public async Task RefreshAccountStateAsync(CancellationToken cancellationToken = default)
    {
        if (!_client.IsStarted)
        {
            await ConnectAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        await ReadAccountStateAsync(cancellationToken).ConfigureAwait(false);
        RaiseAuthStateChanged();
    }

    /// <summary>
    /// codex CLI の存在を確認し、未検出なら未検出状態（赤・インストール案内）へ落として false を返す。
    /// 検出できていれば、直前の未検出表示を解除して true を返す
    /// </summary>
    private bool EnsureCliAvailable()
    {
        if (_client.IsAvailable())
        {
            if (IsCliMissing)
            {
                // 未検出から復帰したので、案内文とサマリーを未接続の初期状態へ戻す
                IsCliMissing = false;
                Guidance = string.Empty;
                AccountSummary = Strings.Codex_NotConnected;
            }

            return true;
        }

        IsCliMissing = true;
        IsStarted = false;
        AuthMode = CodexAuthMode.None;
        RequiresOpenAiAuth = true;
        AccountSummary = Strings.Codex_Status_NotFound;
        Guidance = Strings.Codex_Guidance_Install;
        return false;
    }

    /// <summary>アカウント状態を取得して反映する（接続済み前提・状態通知は呼び出し側の責務）</summary>
    private async Task ReadAccountStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            var account = await _client
                .ReadAccountAsync(refreshToken: true, cancellationToken)
                .ConfigureAwait(false);
            ApplyAccountState(account);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                this,
                string.Format(Strings.Codex_AccountStateFailed, ex.Message)
            );
        }
    }

    /// <summary>ChatGPT ブラウザログインを開始し、認証 URL を返す（URL を開く処理は呼び出し側）</summary>
    public async Task<string?> StartChatGptLoginAsync(CancellationToken cancellationToken = default)
    {
        if (!await EnsureStartedAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        StatusChanged?.Invoke(this, Strings.Codex_ChatGptLoginUrlFetching);

        try
        {
            var result = await _client
                .StartChatGptLoginAsync(cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(result.AuthUrl))
            {
                StatusChanged?.Invoke(this, Strings.Codex_ChatGptLoginUrlFailed);
                return null;
            }

            StatusChanged?.Invoke(this, Strings.Codex_ChatGptCompleteInBrowser);
            return result.AuthUrl;
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                this,
                string.Format(Strings.Codex_ChatGptLoginStartFailed, ex.Message)
            );
            return null;
        }
    }

    /// <summary>現在のアカウントからログアウトする</summary>
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        if (!_client.IsStarted)
        {
            return;
        }

        StatusChanged?.Invoke(this, Strings.Codex_LoggingOut);

        try
        {
            await _client.LogoutAsync(cancellationToken).ConfigureAwait(false);
            AuthMode = CodexAuthMode.None;
            RequiresOpenAiAuth = true;
            AccountSummary = Strings.Codex_NotLoggedIn;
            // ログイン済みの常時案内を残さない（ログインパネル側が案内する）
            Guidance = string.Empty;
            StatusChanged?.Invoke(this, Strings.Codex_LoggedOut);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(this, string.Format(Strings.Codex_LogoutFailed, ex.Message));
        }

        RaiseAuthStateChanged();
    }

    /// <inheritdoc />
    public async Task StartConversationAsync(CancellationToken cancellationToken = default)
    {
        if (!await EnsureStartedAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        StatusChanged?.Invoke(this, Strings.Codex_StartingConversation);

        try
        {
            var thread = await _client
                .StartThreadAsync(BuildThreadStartOptions(), cancellationToken)
                .ConfigureAwait(false);
            _currentThreadId = thread.Id;
            StatusChanged?.Invoke(this, Strings.Codex_StartedConversation);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                this,
                string.Format(Strings.Codex_StartConversationFailed, ex.Message)
            );
        }
    }

    /// <inheritdoc />
    public async Task SendAsync(string prompt, CancellationToken cancellationToken = default)
    {
        if (_currentThreadId is null)
        {
            await StartConversationAsync(cancellationToken).ConfigureAwait(false);
        }

        if (_currentThreadId is null)
        {
            TurnCompleted?.Invoke(
                this,
                new ErChatTurnResult(false, Strings.Codex_CouldNotStartConversation)
            );
            return;
        }

        Interlocked.Exchange(ref _turnInProgress, 1);

        // 前のターン（完了済み）の Id を持ち越さない。StartTurnAsync が新しい Id を返すまでの間に
        // 中断が来ると、実行中フラグは立っているのに Id は古いままで、完了済みのターンへ
        // interrupt を送ってしまう（失敗すれば App Server ごと止めて会話の文脈を捨てる）。
        // ここで消しておけば、その隙間の中断は InterruptAsync の入口で何もせず戻る
        // （中断は効かないが会話は壊れない。利用者はもう一度押せば、Id が入った後の中断として効く）
        int send;

        lock (_turnIdGate)
        {
            send = ++_sendCount;
            _currentTurnId = null;
        }

        StatusChanged?.Invoke(this, Strings.Codex_Processing);

        try
        {
            var turn = await _client
                .StartTurnAsync(_currentThreadId, prompt, cancellationToken)
                .ConfigureAwait(false);
            RecordStartedTurn(send, turn.Id);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 利用者の中断（呼び出し元のトークン）は失敗ではないため、他のエンジン（ChatTurnEngine /
            // ClaudeCodeChatEngine）と同じく Success=false・Error=null へ畳む。トークンの立っていない取り消しは
            // 下の失敗へ落とす。送信失敗と並行して接続断などが先にターンを完了させていたら、二重に通知しない
            if (IsLatestSend(send) && TryCompleteTurn())
            {
                TurnCompleted?.Invoke(this, new ErChatTurnResult(false, null));
            }
        }
        catch (Exception ex)
        {
            // 送信失敗と並行して接続断などが先にターンを完了させていたら、二重に通知しない
            if (IsLatestSend(send) && TryCompleteTurn())
            {
                TurnCompleted?.Invoke(
                    this,
                    new ErChatTurnResult(false, BuildTurnFailedMessage(ex.Message))
                );
            }
        }
    }

    /// <summary>いまの送信か（終わった後に次の送信が始まっていれば偽）</summary>
    /// <param name="send">送信の番号</param>
    private bool IsLatestSend(int send)
    {
        lock (_turnIdGate)
        {
            return _sendCount == send;
        }
    }

    /// <summary>開始の応答が運んだターンの Id を控える</summary>
    /// <remarks>
    /// 応答は、そのターンの終わりや次の送信より後に戻ることがある。いまの送信のものでなければ、今の Id にはしない
    /// （中断が前のターンへ飛ぶ）。もう終わったターンの Id は、終わったものとして控える。
    /// </remarks>
    /// <param name="send">応答を待っていた送信の番号</param>
    /// <param name="turnId">始まったターンの Id</param>
    private void RecordStartedTurn(int send, string turnId)
    {
        lock (_turnIdGate)
        {
            var isLatest = _sendCount == send;

            if (isLatest)
            {
                _currentTurnId = turnId;
            }

            if (!isLatest || Volatile.Read(ref _turnInProgress) == 0)
            {
                _endedTurnIds.Add(turnId);
            }
        }
    }

    /// <summary>届いた通知が、終わったターンやほかのターンのものか</summary>
    /// <remarks>
    /// 失敗で終えたターンの完了や差分は、次の送信の後に届くことがある。Id を運ばない通知は見分けられないので、
    /// 今のターンのものとして扱う。開始の応答の前（今の Id が無い）は、自分のターンの通知が応答より先に届き得るので、
    /// 終わったと控えた Id だけを断る。
    /// </remarks>
    /// <param name="turnId">通知が運ぶターンの Id（無ければ null か空）</param>
    private bool IsFromAnotherTurn(string? turnId)
    {
        if (string.IsNullOrEmpty(turnId))
        {
            return false;
        }

        lock (_turnIdGate)
        {
            return _endedTurnIds.Contains(turnId)
                || (_currentTurnId is { } current && current != turnId);
        }
    }

    /// <summary>ターンの失敗としてチャットへ表示する文言を組み立てる</summary>
    /// <param name="detail">原因（例外の文言、または App Server が報告した文）。無ければ null または空</param>
    /// <returns>何が起きたかと次に何をするかの要約（UI 言語に追従）に、原因を「詳細: …」の行で添えた文言</returns>
    private static string BuildTurnFailedMessage(string? detail) =>
        AiErrorMessageLocalizer.WithDetail(Strings.Codex_TurnFailed, detail);

    /// <summary>実行中フラグを 1→0 へ落とせた（＝このターンの完了通知の権利を勝ち取った）ときだけ true を返す</summary>
    /// <remarks>
    /// 完了通知の発火点は、受信ループのスレッド（turn/completed・error 通知・接続断）と、
    /// 中断失敗時の継続スレッド（強制停止）に分かれる。bool の「読んでから書く」では複数の発火点が
    /// 同時に勝って <see cref="TurnCompleted"/> が二重に届く窓が残るため、Interlocked の交換で
    /// 勝者を 1 つに絞る。ターンを完了させる全経路はこのメソッドを通ること。
    /// 勝ったら、分かっているターンの Id を終わったものとして控える（<see cref="IsFromAnotherTurn"/> が読む）。
    /// </remarks>
    /// <param name="turnId">終わりを知らせた通知が運ぶターンの Id（通知でない・運ばないなら null か空）</param>
    private bool TryCompleteTurn(string? turnId = null)
    {
        if (Interlocked.Exchange(ref _turnInProgress, 0) == 0)
        {
            return false;
        }

        lock (_turnIdGate)
        {
            if (!string.IsNullOrEmpty(turnId))
            {
                _endedTurnIds.Add(turnId);
            }

            if (_currentTurnId is { } current)
            {
                _endedTurnIds.Add(current);
            }
        }

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Codex は添付非対応。UI 側で添付操作を無効化する前提だが、万一添付付きで呼ばれたら
    /// 分かる例外で弾く（無言で添付を落として送るとユーザーの意図とずれるため）。
    /// </remarks>
    public Task SendAsync(
        string prompt,
        IReadOnlyList<ChatAttachment> attachments,
        CancellationToken cancellationToken = default
    )
    {
        if (attachments is { Count: > 0 })
        {
            throw new NotSupportedException(Strings.Codex_AttachmentsNotSupported);
        }

        return SendAsync(prompt, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 中断要求そのものが届かない（無応答のタイムアウト・接続断）ときは、App Server を停止して
    /// ターンを打ち切る（Claude Code 側の強制終了に相当する最終手段）。要求の失敗を報告するだけでは
    /// ターンが実行中のまま残り、チャットが二度と送信できなくなる。
    /// 停止の前に照合するのは中断を送ったターン（実行中フラグに加え、ターン Id が送信時と同じこと）。
    /// </remarks>
    public async Task InterruptAsync(CancellationToken cancellationToken = default)
    {
        var threadId = _currentThreadId;
        var turnId = _currentTurnId;

        // 実行中のターンが無ければ送らない。_currentTurnId は正常完了では消えないので、
        // これが無いと「完了した直後に中断を押す」だけで完了済みのターンへ interrupt が飛ぶ
        if (threadId is null || turnId is null || Volatile.Read(ref _turnInProgress) == 0)
        {
            return;
        }

        try
        {
            await _client
                .InterruptTurnAsync(threadId, turnId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 送っている間にそのターンが完了していたら、失敗しても壊すものは無い。
            // ここで強制停止すると、正常に終わった会話の文脈を中断の失敗を理由に捨てることになる。
            // 実行中フラグだけでは足りない＝要求を待つ間に次のターンが始まっていると、フラグは次の
            // ターンのもので、止めると中断を頼んでいないターンと会話の文脈を捨てる
            // （次のターンの開始待ちの間は Id が null なので、これも不一致として扱う）
            if (
                Volatile.Read(ref _turnInProgress) == 0
                || !string.Equals(_currentTurnId, turnId, StringComparison.Ordinal)
            )
            {
                return;
            }

            StatusChanged?.Invoke(this, string.Format(Strings.Codex_InterruptFailed, ex.Message));
            await ForceStopAfterFailedInterruptAsync().ConfigureAwait(false);
        }
    }

    /// <summary>中断要求が届かなかったときの最終手段。App Server を止めて実行中ターンを失敗完了させる</summary>
    /// <remarks>
    /// 停止は意図的なので接続断イベントは発生しない（＝ここで自分の後始末をすべて行う）。
    /// <see cref="IsStarted"/> は落とさない＝次の送信で <see cref="EnsureStartedAsync"/> が自動的に接続し直す。
    /// </remarks>
    private async Task ForceStopAfterFailedInterruptAsync()
    {
        try
        {
            await _client.StopAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 停止にも失敗したらそれ以上の手段が無い。せめて実行中表示だけは必ず解く
        }

        // サーバープロセス内のスレッド・ターンは失われる（次の送信は新しい会話になる）
        _currentThreadId = null;
        _currentTurnId = null;

        if (TryCompleteTurn())
        {
            TurnCompleted?.Invoke(
                this,
                new ErChatTurnResult(false, Strings.Codex_InterruptForcedStop)
            );
        }
    }

    /// <summary>予期しない接続断を受けて、実行中ターンを失敗完了させ会話の文脈喪失を伝える</summary>
    /// <remarks>
    /// スレッド・ターンはサーバープロセス内の状態なので、接続が切れた時点で失われている。
    /// 黙って新しいスレッドで続けると、会話が続いているように見えたまま文脈だけが消えるため、
    /// ターン非実行中でも会話が進んでいたならステータスで知らせる。
    /// <see cref="IsStarted"/> は落とさない＝次の送信で <see cref="EnsureStartedAsync"/> が自動的に接続し直す。
    /// </remarks>
    private void OnDisconnected(object? sender, EventArgs e)
    {
        // 会話が始まっていたかは、スレッドを捨てる前に控える
        var hadConversation = _currentThreadId is not null;
        _currentThreadId = null;
        _currentTurnId = null;

        if (TryCompleteTurn())
        {
            TurnCompleted?.Invoke(this, new ErChatTurnResult(false, Strings.Codex_Disconnected));
            return;
        }

        if (hadConversation)
        {
            StatusChanged?.Invoke(this, Strings.Codex_Disconnected);
        }
    }

    /// <summary>未接続なら接続を試み、起動済みかどうかを返す</summary>
    private async Task<bool> EnsureStartedAsync(CancellationToken cancellationToken)
    {
        if (_client.IsStarted)
        {
            return true;
        }

        await ConnectAsync(cancellationToken).ConfigureAwait(false);
        return _client.IsStarted;
    }

    /// <summary>スレッド開始オプションを組み立てる（ツールホストがある場合のみツールと設計ルールを登録）</summary>
    /// <remarks>
    /// 作業フォルダはアプリのカレントディレクトリではなく無害な一時フォルダに閉じ込め、あわせて
    /// サンドボックスを読み取り専用で明示する（<see cref="ClaudeCodeChatEngine"/> /
    /// <c>CopilotRuntimeClient</c> と同じ扱い。承認ポリシーが never なので、既定サンドボックスの
    /// まま cwd をアプリの実行フォルダに向けると、チャットが承認なしにその配下を読める）。
    /// </remarks>
    internal CodexThreadStartOptions BuildThreadStartOptions()
    {
        if (_workingDirectory.Length == 0)
        {
            _workingDirectory = BackendWorkingDirectory.Create("codex");
        }

        return new()
        {
            Cwd = _workingDirectory,
            ApprovalPolicy = ApprovalPolicyNever,
            Sandbox = SandboxReadOnly,
            ModelProvider = NormalizeOptionalText(ModelProvider),
            Model = NormalizeOptionalText(Model),
            DynamicTools = _toolHost is not null ? _profile.Tools : null,
            DeveloperInstructions = _toolHost is not null
                ? _profile.BuildCodexDeveloperInstructions()
                : null,
        };
    }

    /// <summary>現在のプロバイダー・モデルから保存用設定を組み立てる</summary>
    private CodexAppServerSettings BuildSettings() =>
        new()
        {
            ModelProvider = ModelProvider?.Trim() ?? string.Empty,
            Model = Model?.Trim() ?? string.Empty,
        };

    /// <summary>取得したアカウント情報を認証状態へ反映する</summary>
    private void ApplyAccountState(CodexAccountInfo account)
    {
        IsStarted = true;
        RequiresOpenAiAuth = account.RequiresOpenAiAuth;

        if (account.AuthMode != CodexAuthMode.None)
        {
            AuthMode = account.AuthMode;
            AccountSummary = BuildAccountSummary(
                account.AuthMode,
                account.PlanType,
                account.Email,
                account.RequiresOpenAiAuth,
                IsOpenAiProvider
            );
            // ログイン済みの常時案内（Claude Code / Copilot 接続タブと同じ「相乗り」の説明。
            // Codex のログイン状態も実体は ~/.codex で CLI と共有される）
            Guidance = Strings.Codex_Guidance_LoggedIn;
            return;
        }

        // 未ログインは直前の状態に依らず反映する（CLI 側でログアウトされた後の再確認で、
        // ログイン済みの表示とログイン済み案内を残さない。ログインパネル側が案内する）
        AuthMode = CodexAuthMode.None;
        AccountSummary = BuildAccountSummary(
            account.AuthMode,
            account.PlanType,
            account.Email,
            account.RequiresOpenAiAuth,
            IsOpenAiProvider
        );
        Guidance = string.Empty;
    }

    /// <summary>認証モード・プラン・メール・プロバイダー種別から概要文言を組み立てる</summary>
    private static string BuildAccountSummary(
        CodexAuthMode authMode,
        string? planType,
        string? email,
        bool showNotLoggedInWhenUnauthenticated,
        bool isOpenAiProvider
    ) =>
        authMode switch
        {
            CodexAuthMode.ApiKey => Strings.Codex_Account_ApiKey,
            CodexAuthMode.ChatGpt => string.IsNullOrWhiteSpace(email)
                ? string.IsNullOrWhiteSpace(planType)
                    ? Strings.Codex_Account_ChatGpt
                    : string.Format(Strings.Codex_Account_ChatGptWithPlan, planType)
                : string.IsNullOrWhiteSpace(planType)
                    ? string.Format(Strings.Codex_Account_EmailLoggedIn, email)
                    // 「ログイン済み（メール / プラン）」＝Copilot 接続タブの概要と同じ形式に揃える
                    : string.Format(Strings.Codex_Account_EmailLoggedIn, $"{email} / {planType}"),
            _ => showNotLoggedInWhenUnauthenticated ? Strings.Codex_NotLoggedIn
            : isOpenAiProvider ? Strings.Codex_Account_Connected
            : Strings.Codex_Account_NoLoginRequired,
        };

    /// <summary>空白を null へ正規化する</summary>
    private static string? NormalizeOptionalText(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>認証状態スナップショットを通知する</summary>
    private void RaiseAuthStateChanged() =>
        AuthStateChanged?.Invoke(
            this,
            new CodexAuthState(
                IsStarted,
                RequiresOpenAiAuth,
                AuthMode,
                AccountSummary,
                IsCliMissing,
                Guidance
            )
        );

    /// <summary>ストリーミング差分を UI スレッドで共通イベントへ変換する（ほかのターンの差分は、次の回答に混ざるので捨てる）</summary>
    private void OnAgentMessageDelta(object? sender, CodexAgentMessageDeltaNotification e)
    {
        if (!IsFromAnotherTurn(e.TurnId))
        {
            AssistantDeltaReceived?.Invoke(this, e.Delta);
        }
    }

    /// <summary>ターン完了通知を共通イベントへ変換する</summary>
    /// <remarks>
    /// エンジンが開始したターン（実行中フラグが立っているもの）の完了だけを通知する。
    /// 完了の権利を勝ち取れなかった通知（強制停止・接続断が先に完了させたターンの turn/completed）を
    /// 転送すると <see cref="TurnCompleted"/> が二重に届くため破棄する。
    /// 前のターンの遅れた完了も破棄する（通すと、次のターンが始まったばかりで終わる）。
    /// </remarks>
    private void OnTurnCompleted(object? sender, CodexTurnCompletedNotification e)
    {
        if (IsFromAnotherTurn(e.Turn.Id) || !TryCompleteTurn(e.Turn.Id))
        {
            return;
        }

        if (e.Turn.Status == "interrupted")
        {
            TurnCompleted?.Invoke(this, new ErChatTurnResult(false, null));
        }
        else if (e.Turn.Status == "failed")
        {
            // 理由の無い failed も失敗として扱う（成功に見せない）。理由が無ければ要約だけになる
            TurnCompleted?.Invoke(
                this,
                new ErChatTurnResult(false, BuildTurnFailedMessage(e.Turn.Error))
            );
        }
        else
        {
            TurnCompleted?.Invoke(this, new ErChatTurnResult(true, null));
        }
    }

    /// <summary>dynamicTool 呼び出しを受信し、ツール実行から応答送信までを監視する</summary>
    private void OnDynamicToolCallReceived(object? sender, CodexDynamicToolCallRequest e)
    {
        _ = ObserveToolCallAsync(e);
    }

    /// <summary>
    /// ツール呼び出しの一連の処理（実行→活動通知→応答送信）を実行し、拾いきれなかった例外を
    /// StatusChanged へ可視化する。受信ループをツール実行でブロックしないよう fire-and-forget のまま
    /// 呼ぶため、ここで拾わないと例外（応答送信の失敗・ToolActivityReceived 購読側の例外等）が無音で消え、
    /// AI 側はツール結果を待ち続けてターンが詰まる
    /// </summary>
    private async Task ObserveToolCallAsync(CodexDynamicToolCallRequest request)
    {
        try
        {
            await ExecuteAndRespondAsync(request).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                this,
                string.Format(Strings.Codex_ToolResponseSendFailed, ex.Message)
            );
        }
    }

    /// <summary>ツールを実行し、活動を通知しつつ JSON-RPC レスポンスを返す</summary>
    private async Task ExecuteAndRespondAsync(CodexDynamicToolCallRequest request)
    {
        string resultText;
        bool success;

        if (_toolHost is null)
        {
            // ツール結果は AI へ返る機械向け文言のため英語で固定する
            resultText = $"Could not run '{request.Tool}' because the tool host is not available.";
            success = false;
        }
        else
        {
            // 例外を「失敗のツール結果」へ畳む作法は 4 エンジン共通（AI にも成否が正しく伝わり、
            // 1 件の失敗でターンが詰まらない）
            (resultText, success) = ChatToolInvocation.Execute(
                _toolHost,
                _dispatcher,
                request.Tool,
                () => request.Arguments.GetRawText(),
                rethrowCancellation: false
            );
        }

        // 活動通知は応答送信より先に呼ぶ。購読側（UI）の例外で応答送信まで巻き込まれると
        // AI がツール結果を待ち続けてターンが詰まるため、保護して呼ぶ
        ChatToolInvocation.Notify(
            ToolActivityReceived,
            this,
            new ErChatToolActivity(request.Tool, resultText, success),
            message => StatusChanged?.Invoke(this, message)
        );

        await _client
            .RespondToDynamicToolCallAsync(request.RequestId, resultText, success)
            .ConfigureAwait(false);
    }

    /// <summary>承認要求を拒否で応答する（approvalPolicy=never の保険）</summary>
    /// <remarks>
    /// チャット経路は approvalPolicy=never かつ ER 図の操作は dynamicTools（別チャネル）で行うため、
    /// ここへ承認要求が届くのは「ER 図編集に不要な Codex ネイティブ操作」（コマンド実行・ファイル変更・
    /// 権限昇格）に限られる。作業フォルダは会話ごとの一時フォルダ（<c>%TEMP%\QuickER\codex\&lt;guid&gt;</c>）で
    /// サンドボックスは <c>read-only</c> だが、それでも無音の自動承認はしない
    /// （承認要求が届くこと自体が想定外の操作を意味し、黙って通すと何が起きたか残らないため）。
    /// 拒否したうえで <see cref="ToolActivityReceived"/> により会話へ記録し、ユーザーに見える形で残す。
    /// </remarks>
    private void OnApprovalRequested(object? sender, CodexApprovalRequest e)
    {
        _ = RespondToApprovalAsync(e);
    }

    /// <summary>承認要求へ拒否相当の応答を返し、拒否したことを活動として通知する</summary>
    /// <remarks>
    /// 応答の形は承認種別ごとに異なる（Codex 0.146.0 の <c>generate-json-schema</c> で検証済み）。
    /// commandExecution / fileChange は <c>decision: "decline"</c>（ユーザーが拒否・ターンは継続）で応答するが、
    /// permissions（<c>PermissionsRequestApprovalResponse</c>）は decision を持たず
    /// 「付与する権限プロファイル」が必須のため、空プロファイル（＝何も付与しない＝実質拒否）を返す。
    /// </remarks>
    private async Task RespondToApprovalAsync(CodexApprovalRequest request)
    {
        var kind = DescribeApprovalKind(request.Method);

        // 応答送信の前に通知するので、購読側の例外で応答まで巻き込まれないよう保護する
        // （ツール実行の通知と同じ作法）
        ChatToolInvocation.Notify(
            ToolActivityReceived,
            this,
            new ErChatToolActivity(kind, Strings.Codex_ApprovalDeclined, false),
            message => StatusChanged?.Invoke(this, message)
        );

        try
        {
            var respond =
                kind == PermissionsApprovalKind
                    ? _client.RespondToApprovalAsync(request.RequestId, BuildNoPermissionsResult())
                    : _client.RespondToApprovalAsync(request.RequestId, ApprovalDecisionDecline);

            await respond.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                this,
                string.Format(Strings.Codex_ApprovalResponseSendFailed, ex.Message)
            );
        }
    }

    /// <summary>permissions 承認要求へ返す「何も付与しない」応答ペイロードを組み立てる</summary>
    /// <remarks>空の権限プロファイルを turn スコープで返す（＝このターン限りで何の権限も与えない）。</remarks>
    private static object BuildNoPermissionsResult() =>
        new Dictionary<string, object?>
        {
            ["permissions"] = new Dictionary<string, object?>(),
            ["scope"] = PermissionsScopeTurn,
        };

    /// <summary>承認要求のメソッド名（item/{種別}/requestApproval）から種別部分を表示名として取り出す</summary>
    /// <remarks>想定外の形式ならメソッド名をそのまま返す（欠落させず原文を見せる）。</remarks>
    private static string DescribeApprovalKind(string method)
    {
        var segments = method.Split('/');
        return segments.Length >= 3 ? segments[^2] : method;
    }

    /// <summary>アカウント更新通知を認証状態へ反映する</summary>
    private void OnAccountUpdated(object? sender, CodexAccountUpdatedNotification e)
    {
        AuthMode = e.AuthMode;
        AccountSummary = BuildAccountSummary(
            e.AuthMode,
            e.PlanType,
            email: null,
            showNotLoggedInWhenUnauthenticated: false,
            isOpenAiProvider: IsOpenAiProvider
        );
        RaiseAuthStateChanged();
    }

    /// <summary>ログイン完了通知をステータスへ反映する（状態は account/updated に委ねる）</summary>
    private void OnLoginCompleted(object? sender, CodexLoginCompletedNotification e)
    {
        StatusChanged?.Invoke(
            this,
            e.Success
                ? Strings.Codex_LoginSucceeded
                : string.Format(Strings.Codex_LoginFailed, e.Error)
        );
    }

    /// <summary>error 通知を抽出してステータス・ターン失敗へ反映する</summary>
    /// <remarks>
    /// <c>willRetry</c> が真の通知は、App Server が自分でやり直してターンを続ける知らせなので、ステータスにだけ出す。
    /// 失敗で終えると、続きの応答が宙に浮き、中断も届かなくなる。ほかのターンの通知も、今のターンを終わらせない。
    /// </remarks>
    private void OnNotificationReceived(object? sender, CodexJsonRpcNotification e)
    {
        if (e.Method != "error")
        {
            return;
        }

        string? reported = null;
        string? turnId = null;
        var willRetry = false;

        if (e.Params is JsonElement paramsElement)
        {
            if (
                paramsElement.TryGetProperty("error", out var errorElement)
                && errorElement.TryGetProperty("message", out var msgElement)
            )
            {
                reported = msgElement.GetString();
            }

            turnId = ToolArguments.GetString(paramsElement, "turnId");
            willRetry = ToolArguments.GetBool(paramsElement, "willRetry") == true;
        }

        if (!willRetry && !IsFromAnotherTurn(turnId) && TryCompleteTurn(turnId))
        {
            // ターン中の失敗は、ほかのターン失敗と同じく要約に報告文を添える（報告文が無ければ要約だけ）
            TurnCompleted?.Invoke(
                this,
                new ErChatTurnResult(false, BuildTurnFailedMessage(reported))
            );
        }
        else
        {
            StatusChanged?.Invoke(
                this,
                string.Format(
                    Strings.Codex_ErrorOccurred,
                    string.IsNullOrWhiteSpace(reported) ? Strings.Codex_UnknownError : reported
                )
            );
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _client.AgentMessageDeltaReceived -= OnAgentMessageDelta;
        _client.TurnCompleted -= OnTurnCompleted;
        _client.DynamicToolCallReceived -= OnDynamicToolCallReceived;
        _client.ApprovalRequested -= OnApprovalRequested;
        _client.AccountUpdated -= OnAccountUpdated;
        _client.LoginCompleted -= OnLoginCompleted;
        _client.NotificationReceived -= OnNotificationReceived;
        _client.Disconnected -= OnDisconnected;
        await _client.DisposeAsync().ConfigureAwait(false);

        // 子プロセスを止めてから作業フォルダを消す（掴まれたままだと削除できない）
        BackendWorkingDirectory.TryDelete(_workingDirectory);
    }
}
