using QuickER.AI.Resources;

namespace QuickER.AI;

/// <summary>
/// ローカルの GitHub Copilot CLI を <see cref="IErChatEngine"/> として扱うエンジン。
/// ER 設計ツールだけを公開したセッションを張り、差分・ツール要求・完了を共通イベントへ変換する。
/// </summary>
/// <remarks>
/// <para>
/// 認証はユーザーの CLI ログイン状態をそのまま使う（アプリ側でトークンを預からない）ため、
/// 状態表示は Claude Code 接続と同じ「未検出／未確認／ログイン済み／未ログイン」の 4 状態で扱う。
/// </para>
/// <para>
/// モデルは静的カタログを持たず、接続確立後に <see cref="ICopilotRuntimeClient.ListModelsAsync"/> で
/// 実行時列挙して <see cref="AvailableModels"/> へ載せる。既定は空文字＝CLI 既定モデルに任せる。
/// 一覧に合成の <c>auto</c> があれば、Copilot Fusion の強度の候補に置き換える（<see cref="CopilotModelSelection.WithFusionTiers"/>）。
/// </para>
/// </remarks>
public sealed class CopilotChatEngine : IErChatEngine
{
    private readonly ICopilotRuntimeClient _client;
    private readonly IErDiagramToolHost? _toolHost;
    private readonly IUiDispatcher _dispatcher;
    private readonly ErChatProfile _profile;

    // 案内文は表示言語（OS カルチャ）依存のため const ではなく resx から解決する static readonly にする
    private static readonly string PendingGuidance = Strings.Copilot_Guidance_Pending;
    private static readonly string InstallGuidance = Strings.Copilot_Guidance_Install;
    private static readonly string LoggedInGuidance = Strings.Copilot_Guidance_LoggedIn;
    private static readonly string NotLoggedInGuidance = Strings.Copilot_Guidance_NotLoggedIn;
    private static readonly string InconclusiveGuidance = Strings.Copilot_Guidance_Inconclusive;

    private bool _sessionStarted;

    /// <summary>copilot ランタイムとの接続を確立したか</summary>
    /// <remarks>
    /// 接続が切れてクライアントが接続を捨てても（<see cref="ICopilotRuntimeClient.IsStarted"/> が false に戻っても）落とさない。
    /// 次の送信で <see cref="SendAsync(string, IReadOnlyList{ChatAttachment}, CancellationToken)"/> が接続し直すので、
    /// 送信できる状態（<see cref="IsReady"/>）を保つ（Codex のエンジンの IsStarted と同じ考え方）。
    /// クライアントの <see cref="ICopilotRuntimeClient.IsStarted"/> から作ると、接続を捨てた時点で送信ボタンが押せなくなり、
    /// 接続し直す経路に届かない。落とすのは接続（し直し）に失敗したとき（CLI の未検出・起動の失敗）だけ
    /// </remarks>
    private volatile bool _connected;

    /// <summary>ターンの実行中に接続を確かめる既定の間隔</summary>
    internal static readonly TimeSpan DefaultConnectionCheckInterval = TimeSpan.FromSeconds(3);

    /// <summary>ターンの実行中に接続を確かめる間隔</summary>
    private readonly TimeSpan _connectionCheckInterval;

    /// <summary>接続の見張りの開始・停止を 1 本ずつにするロック</summary>
    private readonly object _watchLock = new();

    /// <summary>実行中のターンの接続の見張りを止める取り消し（見張りが無ければ null）</summary>
    /// <remarks>CancelAfter も WaitHandle も使わないので、破棄しなくても資源は残らない（止めたら参照を捨てるだけ）</remarks>
    private CancellationTokenSource? _watchCancellation;

    /// <summary>最後に始めた接続の見張り（エンジンの破棄で終わりを待つ）</summary>
    private Task _watchTask = Task.CompletedTask;

    /// <summary>ターン実行中フラグ（1=実行中・0=非実行。<see cref="TryCompleteTurn"/> と対で Interlocked 操作する）</summary>
    private int _turnInProgress;

    /// <summary>使用するモデル ID（空なら Copilot CLI の既定モデル）</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// 接続確立後に実行時列挙した利用可能モデル ID の一覧（未接続・取得失敗時は空）。
    /// 静的カタログを持たないため、UI のモデル候補はこの一覧を使う。
    /// </summary>
    public IReadOnlyList<string> AvailableModels { get; private set; } = [];

    /// <summary>状態サマリー（UI 表示用）</summary>
    public string StatusSummary { get; private set; } = Strings.Copilot_Status_Unconfirmed;

    /// <summary>状態ドットの健全度（緑/灰/赤）</summary>
    public ConnectionHealth StatusLevel { get; private set; } = ConnectionHealth.Pending;

    /// <summary>下段に表示する状態依存の案内文</summary>
    public string Guidance { get; private set; } = PendingGuidance;

    /// <summary>copilot CLI が PATH で見つからないか（真なら接続は試行していない）</summary>
    public bool IsCliMissing { get; private set; }

    /// <summary>Copilot にログイン済みか（認証状態の取得に成功し、かつ認証済みのときのみ真）</summary>
    public bool IsLoggedIn { get; private set; }

    /// <summary>状態サマリー・健全度・案内のいずれかが変化したときに発火する</summary>
    public event EventHandler? StatusSummaryChanged;

    /// <summary><see cref="AvailableModels"/> が更新されたときに発火する</summary>
    public event EventHandler? AvailableModelsChanged;

    /// <inheritdoc />
    public event EventHandler<string>? AssistantDeltaReceived;

    /// <inheritdoc />
    public event EventHandler<ErChatToolActivity>? ToolActivityReceived;

    /// <inheritdoc />
    public event EventHandler<ErChatTurnResult>? TurnCompleted;

    /// <inheritdoc />
    public event EventHandler<string>? StatusChanged;

    /// <summary>クライアント・ツールホスト・ディスパッチャを指定して生成し、通知イベントを購読する</summary>
    /// <param name="client">Copilot ランタイムクライアント</param>
    /// <param name="toolHost">ER 図操作ツールの実行ホスト（null ならツール無効）</param>
    /// <param name="dispatcher">UI スレッドへのマーシャリング</param>
    /// <param name="profile">用途プロファイル（ツール定義・設計ルール。合成ルートが明示的に指定する）</param>
    public CopilotChatEngine(
        ICopilotRuntimeClient client,
        IErDiagramToolHost? toolHost,
        IUiDispatcher dispatcher,
        ErChatProfile profile
    )
        : this(client, toolHost, dispatcher, profile, DefaultConnectionCheckInterval) { }

    /// <summary>接続の見張りの間隔を指定して生成する（テストで間隔を短くするための入口）</summary>
    /// <param name="client">Copilot ランタイムクライアント</param>
    /// <param name="toolHost">ER 図操作ツールの実行ホスト（null ならツール無効）</param>
    /// <param name="dispatcher">UI スレッドへのマーシャリング</param>
    /// <param name="profile">用途プロファイル</param>
    /// <param name="connectionCheckInterval">ターンの実行中に接続を確かめる間隔</param>
    internal CopilotChatEngine(
        ICopilotRuntimeClient client,
        IErDiagramToolHost? toolHost,
        IUiDispatcher dispatcher,
        ErChatProfile profile,
        TimeSpan connectionCheckInterval
    )
    {
        _connectionCheckInterval = connectionCheckInterval;
        _client = client;
        _toolHost = toolHost;
        _dispatcher = dispatcher;
        _profile = profile;
        _client.AssistantDeltaReceived += OnAssistantDelta;
        _client.ToolCallRequested += OnToolCallRequested;
        _client.SessionIdle += OnSessionIdle;
        _client.SessionErrorReceived += OnSessionError;
        _client.PermissionDeclined += OnPermissionDeclined;
    }

    /// <inheritdoc />
    public bool IsReady => _connected && IsLoggedIn;

    /// <inheritdoc />
    /// <remarks>Copilot の添付 API は画像を対象とするため、画像のみ受け付ける。</remarks>
    public AttachmentSupport AttachmentSupport => AttachmentSupportResolver.Copilot;

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        ConnectAsync(cancellationToken);

    /// <summary>copilot を起動・接続し、認証状態とモデル一覧を取り込む</summary>
    /// <remarks>
    /// <para>
    /// copilot CLI が PATH に無いときはプロセス起動を試みず未検出（赤・インストール案内）として返す。
    /// 起動を試みても的外れなプロセス起動エラーしか出せないため（Codex 接続と同じ判断）。
    /// </para>
    /// <para>
    /// 接続が実行中のあいだに重ねて呼ばれたら、新しく接続せず実行中の接続を待つ（<see cref="SingleFlight"/>）。
    /// 2 本が同時にクライアントを起動すると、後から起動したほうが先のクライアントを置き換え、
    /// 置き換えられた copilot ランタイムは誰にも止められないまま残る。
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
            _connected = false;
            return;
        }

        if (!_client.IsStarted)
        {
            try
            {
                await _client.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _connected = false;
                var message = string.Format(Strings.Copilot_ConnectFailed, ex.Message);
                UpdateStatus(
                    Strings.Copilot_Status_NotConnected,
                    ConnectionHealth.NeedsAction,
                    message
                );
                StatusChanged?.Invoke(this, message);
                return;
            }
        }

        _connected = true;
        await ReadAuthStateAsync(cancellationToken).ConfigureAwait(false);
        await ReadModelsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>認証状態とモデル一覧を取り直す（「再確認」ボタンの入口）</summary>
    /// <remarks>未接続のまま状態だけ更新しても復帰手段が無いため、先に接続からやり直す。</remarks>
    public Task RefreshAsync(CancellationToken cancellationToken = default) =>
        ConnectAsync(cancellationToken);

    /// <inheritdoc />
    public async Task StartConversationAsync(CancellationToken cancellationToken = default)
    {
        _sessionStarted = false;

        if (!await EnsureStartedAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        StatusChanged?.Invoke(this, Strings.Copilot_StartingConversation);

        try
        {
            await _client
                .StartSessionAsync(BuildSessionOptions(), cancellationToken)
                .ConfigureAwait(false);
            _sessionStarted = true;
            StatusChanged?.Invoke(this, Strings.Copilot_StartedConversation);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                this,
                string.Format(Strings.Copilot_StartConversationFailed, ex.Message)
            );
        }
    }

    /// <inheritdoc />
    public Task SendAsync(string prompt, CancellationToken cancellationToken = default) =>
        SendAsync(prompt, Array.Empty<ChatAttachment>(), cancellationToken);

    /// <inheritdoc />
    public async Task SendAsync(
        string prompt,
        IReadOnlyList<ChatAttachment> attachments,
        CancellationToken cancellationToken = default
    )
    {
        EnsureAttachmentsSupported(attachments);

        // 接続が切れるとクライアントはセッションごと捨てる（HasSession が false に戻る）。そのときは会話を開き直す
        // （開き直す処理が未接続を見て copilot ランタイムを起動し直す。前の会話の文脈は引き継げない）
        if (!_sessionStarted || !_client.HasSession)
        {
            await StartConversationAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!_sessionStarted)
        {
            TurnCompleted?.Invoke(
                this,
                new ErChatTurnResult(false, Strings.Copilot_CouldNotStartConversation)
            );
            return;
        }

        Interlocked.Exchange(ref _turnInProgress, 1);
        StartConnectionWatch();
        StatusChanged?.Invoke(this, Strings.Copilot_Processing);

        try
        {
            await _client.SendAsync(prompt, attachments, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 利用者の中断（呼び出し元のトークン）は失敗ではないため、他のエンジンと同じく Error=null へ畳む。
            // 送信の途中でセッションエラーが先にターンを完了させていたら、二重に通知しない
            if (TryCompleteTurn())
            {
                TurnCompleted?.Invoke(this, new ErChatTurnResult(false, null));
            }
        }
        catch (Exception ex)
        {
            // 送信の途中でセッションエラーが先にターンを完了させていたら、二重に通知しない
            if (TryCompleteTurn())
            {
                TurnCompleted?.Invoke(
                    this,
                    new ErChatTurnResult(false, BuildTurnFailedMessage(ex.Message))
                );
            }
        }
    }

    /// <summary>ターンの失敗としてチャットへ表示する文言を組み立てる</summary>
    /// <remarks>
    /// 接続が切れてクライアントが接続を捨てていたら（送信の失敗・見張り・中断の失敗のどの経路でも）、会話の文脈が
    /// 失われ次の送信から新しい会話になることを伝える文言にする
    /// </remarks>
    /// <param name="detail">原因（例外の文言、または copilot ランタイムが報告した文）。無ければ null または空</param>
    /// <returns>何が起きたかと次に何をするかの要約（UI 言語に追従）に、原因を「詳細: …」の行で添えた文言</returns>
    private string BuildTurnFailedMessage(string? detail) =>
        AiErrorMessageLocalizer.WithDetail(
            _client.IsStarted ? Strings.Copilot_TurnFailed : Strings.Copilot_Disconnected,
            detail
        );

    /// <summary>実行中フラグを 1→0 へ落とせた（＝このターンの完了通知の権利を勝ち取った）ときだけ true を返す</summary>
    /// <remarks>
    /// 完了通知の発火点は、SDK のスレッド（アイドル復帰・セッションエラー）と、送信を呼んだスレッド
    /// （送信失敗）に分かれる。bool の「読んでから書く」では複数の発火点が勝って
    /// <see cref="TurnCompleted"/> が二重に届くため、Interlocked の交換で勝者を 1 つに絞る。
    /// ターンを完了させる全経路はこのメソッドを通ること（Codex のエンジンと同じ形）。
    /// </remarks>
    private bool TryCompleteTurn()
    {
        if (Interlocked.Exchange(ref _turnInProgress, 0) != 1)
        {
            return false;
        }

        StopConnectionWatch();
        return true;
    }

    /// <summary>ターンの実行中だけ、接続が生きているかを一定の間隔で確かめる見張りを始める</summary>
    /// <remarks>
    /// SDK は接続断を知らせるイベントを持たず、応答の途中で copilot ランタイムが止まると、アイドルもエラーも来ないまま
    /// ターンが終わらない（SDK 1.0.14・1.0.26 の実機で確認）。止まった後の <see cref="ICopilotRuntimeClient.PingAsync"/> は
    /// すぐに失敗するので、それでターンを失敗として終える。見張りはターンの終わり（<see cref="TryCompleteTurn"/>）と破棄で止める
    /// </remarks>
    private void StartConnectionWatch()
    {
        lock (_watchLock)
        {
            _watchCancellation?.Cancel();
            var cancellation = new CancellationTokenSource();
            _watchCancellation = cancellation;
            _watchTask = WatchConnectionAsync(cancellation.Token);
        }
    }

    /// <summary>最後に始めた接続の見張り（テストで、見張りが止まったことを確かめる）</summary>
    internal Task ConnectionWatchTask
    {
        get
        {
            lock (_watchLock)
            {
                return _watchTask;
            }
        }
    }

    /// <summary>接続の見張りを止める（見張りが無ければ何もしない）</summary>
    private void StopConnectionWatch()
    {
        lock (_watchLock)
        {
            _watchCancellation?.Cancel();
            _watchCancellation = null;
        }
    }

    /// <summary>止められるまで、一定の間隔で接続を確かめ、接続が切れていたらターンを失敗で終える</summary>
    /// <param name="cancellationToken">見張りを止める取り消し</param>
    private async Task WatchConnectionAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(_connectionCheckInterval, cancellationToken).ConfigureAwait(false);

                try
                {
                    await _client.PingAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        // ターンが終わった・エンジンを破棄した（Ping の失敗はもう関係ない）
                        return;
                    }

                    // 接続が切れていなければ（クライアントが接続を捨てていなければ）、次の回にもう一度確かめる
                    if (_client.IsStarted)
                    {
                        continue;
                    }

                    if (TryCompleteTurn())
                    {
                        TurnCompleted?.Invoke(
                            this,
                            new ErChatTurnResult(false, BuildTurnFailedMessage(ex.Message))
                        );
                    }

                    return;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // ターンが終わった・エンジンを破棄した
        }
    }

    /// <inheritdoc />
    public async Task InterruptAsync(CancellationToken cancellationToken = default)
    {
        if (!_sessionStarted)
        {
            return;
        }

        try
        {
            await _client.AbortAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(this, string.Format(Strings.Copilot_InterruptFailed, ex.Message));

            // 接続が切れていて中断できなかったなら、ランタイムがターンを終えることはもう無いので、ここで失敗として終える
            // （接続が生きていれば、ランタイムが後でアイドルを返してターンを終える）
            if (!_client.IsStarted && TryCompleteTurn())
            {
                TurnCompleted?.Invoke(
                    this,
                    new ErChatTurnResult(false, BuildTurnFailedMessage(ex.Message))
                );
            }
        }
    }

    /// <summary>
    /// 画像以外の添付を分かる例外で弾く。UI 側で添付操作を制限する前提だが、
    /// 無言で添付を落として送るとユーザーの意図とずれるため防御的にガードする（Codex 接続と同じ流儀）。
    /// </summary>
    private static void EnsureAttachmentsSupported(IReadOnlyList<ChatAttachment> attachments)
    {
        if (attachments is null or { Count: 0 })
        {
            return;
        }

        if (attachments.Any(attachment => attachment.Kind != ChatAttachmentKind.Image))
        {
            throw new NotSupportedException(Strings.Copilot_OnlyImageAttachments);
        }
    }

    /// <summary>
    /// copilot CLI の存在を確認し、未検出なら未検出状態（赤・インストール案内）へ落として false を返す。
    /// 検出できていれば、直前の未検出表示を解除して true を返す。
    /// </summary>
    private bool EnsureCliAvailable()
    {
        if (_client.IsAvailable())
        {
            if (IsCliMissing)
            {
                // 未検出から復帰したので未確認の初期状態へ戻す
                IsCliMissing = false;
                UpdateStatus(
                    Strings.Copilot_Status_Unconfirmed,
                    ConnectionHealth.Pending,
                    PendingGuidance
                );
            }

            return true;
        }

        IsCliMissing = true;
        IsLoggedIn = false;
        UpdateStatus(
            Strings.Copilot_Status_NotFound,
            ConnectionHealth.NeedsAction,
            InstallGuidance
        );
        return false;
    }

    /// <summary>未接続なら接続を試み、送信可能な状態かどうかを返す</summary>
    private async Task<bool> EnsureStartedAsync(CancellationToken cancellationToken)
    {
        if (_client.IsStarted)
        {
            return true;
        }

        await ConnectAsync(cancellationToken).ConfigureAwait(false);
        return _client.IsStarted;
    }

    /// <summary>認証状態を取得して表示状態へ反映する</summary>
    private async Task ReadAuthStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            var auth = await _client.GetAuthStatusAsync(cancellationToken).ConfigureAwait(false);
            IsLoggedIn = auth.IsAuthenticated;

            if (auth.IsAuthenticated)
            {
                UpdateStatus(
                    string.IsNullOrWhiteSpace(auth.Login)
                        ? Strings.Copilot_Status_LoggedIn
                        : string.Format(Strings.Copilot_Status_LoggedInAs, auth.Login),
                    ConnectionHealth.Ready,
                    LoggedInGuidance
                );
            }
            else
            {
                UpdateStatus(
                    Strings.Copilot_Status_NotLoggedIn,
                    ConnectionHealth.NeedsAction,
                    NotLoggedInGuidance
                );
            }
        }
        catch (Exception ex)
        {
            IsLoggedIn = false;
            UpdateStatus(
                Strings.Copilot_Status_Inconclusive,
                ConnectionHealth.NeedsAction,
                InconclusiveGuidance
            );
            StatusChanged?.Invoke(this, string.Format(Strings.Copilot_AuthStateFailed, ex.Message));
        }
    }

    /// <summary>利用可能モデルを実行時列挙して取り込む（未ログインでは問い合わせが失敗するため行わない）</summary>
    private async Task ReadModelsAsync(CancellationToken cancellationToken)
    {
        if (!IsLoggedIn)
        {
            SetAvailableModels([]);
            return;
        }

        try
        {
            var models = await _client.ListModelsAsync(cancellationToken).ConfigureAwait(false);
            // 一覧が返す合成の auto（Fusion Standard）を、Fusion の強度の候補（fusion:standard・high・max）に置き換える
            SetAvailableModels(CopilotModelSelection.WithFusionTiers(models));
        }
        catch (Exception ex)
        {
            SetAvailableModels([]);
            StatusChanged?.Invoke(this, string.Format(Strings.Copilot_ModelListFailed, ex.Message));
        }
    }

    /// <summary>モデル一覧を差し替えて通知する（内容が変わらないときは通知しない）</summary>
    private void SetAvailableModels(IReadOnlyList<string> models)
    {
        if (AvailableModels.SequenceEqual(models, StringComparer.Ordinal))
        {
            return;
        }

        AvailableModels = models;
        AvailableModelsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>セッション生成オプションを組み立てる（ツールホストがある場合のみツールと設計ルールを登録）</summary>
    private CopilotSessionOptions BuildSessionOptions() =>
        new()
        {
            Model = Model,
            Tools = _toolHost is not null ? _profile.Tools : [],
            Instructions = _toolHost is not null
                ? _profile.BuildCodexDeveloperInstructions()
                : string.Empty,
        };

    /// <summary>状態サマリー・健全度・案内を更新し通知する</summary>
    private void UpdateStatus(string summary, ConnectionHealth level, string guidance)
    {
        StatusSummary = summary;
        StatusLevel = level;
        Guidance = guidance;
        StatusSummaryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>ストリーミング差分を共通イベントへ変換する</summary>
    private void OnAssistantDelta(object? sender, string delta) =>
        AssistantDeltaReceived?.Invoke(this, delta);

    /// <summary>ツール呼び出し要求を受信し、ツール実行から応答送信までを監視する</summary>
    private void OnToolCallRequested(object? sender, CopilotToolCallRequest request)
    {
        _ = ObserveToolCallAsync(request);
    }

    /// <summary>
    /// ツール呼び出しの一連の処理（実行→活動通知→応答送信）を実行し、拾いきれなかった例外を
    /// StatusChanged へ可視化する。受信ループをツール実行でブロックしないよう fire-and-forget のまま
    /// 呼ぶため、ここで拾わないと例外（応答送信の失敗・ToolActivityReceived 購読側の例外等）が無音で消え、
    /// AI 側はツール結果を待ち続けてターンが詰まる
    /// </summary>
    private async Task ObserveToolCallAsync(CopilotToolCallRequest request)
    {
        try
        {
            await ExecuteAndRespondAsync(request).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                this,
                string.Format(Strings.Copilot_ToolResponseSendFailed, ex.Message)
            );
        }
    }

    /// <summary>ツールを実行し、活動を通知しつつ結果を返す</summary>
    private async Task ExecuteAndRespondAsync(CopilotToolCallRequest request)
    {
        string resultText;
        bool success;

        if (_toolHost is null)
        {
            // ツール結果は AI へ返る機械向け文言のため英語で固定する
            resultText =
                $"Could not run '{request.ToolName}' because the tool host is not available.";
            success = false;
        }
        else
        {
            // 例外を「失敗のツール結果」へ畳む作法は 4 エンジン共通（AI にも成否が正しく伝わり、
            // 1 件の失敗でターンが詰まらない）
            (resultText, success) = ChatToolInvocation.Execute(
                _toolHost,
                _dispatcher,
                request.ToolName,
                () => request.ArgumentsJson,
                rethrowCancellation: false
            );
        }

        // 活動通知は応答送信より先に呼ぶ。購読側（UI）の例外で応答送信まで巻き込まれると
        // AI がツール結果を待ち続けてターンが詰まるため、保護して呼ぶ
        ChatToolInvocation.Notify(
            ToolActivityReceived,
            this,
            new ErChatToolActivity(request.ToolName, resultText, success),
            message => StatusChanged?.Invoke(this, message)
        );

        await _client
            .RespondToToolCallAsync(request.RequestId, resultText, success)
            .ConfigureAwait(false);
    }

    /// <summary>アイドル復帰をターン完了へ変換する（ターン外のアイドルは無視する）</summary>
    private void OnSessionIdle(object? sender, bool aborted)
    {
        if (!TryCompleteTurn())
        {
            return;
        }

        // 中断はエラーではないため、エラーメッセージなしの失敗として扱う（Codex の interrupted と同じ）
        TurnCompleted?.Invoke(
            this,
            aborted ? new ErChatTurnResult(false, null) : new ErChatTurnResult(true, null)
        );
    }

    /// <summary>
    /// セッションエラーをターン失敗へ変換する。
    /// ターン中はその場で失敗完了させ、以後のアイドル通知は（ターン外として）無視されるため二重完了しない。
    /// </summary>
    private void OnSessionError(object? sender, string message)
    {
        if (TryCompleteTurn())
        {
            // ターン中の失敗は、ほかのターン失敗と同じく要約に報告文を添える
            TurnCompleted?.Invoke(
                this,
                new ErChatTurnResult(false, BuildTurnFailedMessage(message))
            );
        }
        else
        {
            StatusChanged?.Invoke(this, string.Format(Strings.Copilot_ErrorOccurred, message));
        }
    }

    /// <summary>拒否した許可要求を会話へ記録する（ユーザーに見える形で残す）</summary>
    /// <remarks>
    /// 通知はクライアントのイベント発火の途中で走るため、購読側の例外をそのまま返すとクライアント側の
    /// 処理まで巻き込む。ツール実行の通知と同じ作法で保護する。
    /// </remarks>
    private void OnPermissionDeclined(object? sender, string description) =>
        ChatToolInvocation.Notify(
            ToolActivityReceived,
            this,
            new ErChatToolActivity(description, Strings.Copilot_PermissionDeclined, false),
            message => StatusChanged?.Invoke(this, message)
        );

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _client.AssistantDeltaReceived -= OnAssistantDelta;
        _client.ToolCallRequested -= OnToolCallRequested;
        _client.SessionIdle -= OnSessionIdle;
        _client.SessionErrorReceived -= OnSessionError;
        _client.PermissionDeclined -= OnPermissionDeclined;

        // 見張りを止め、終わるのを待ってからクライアントを破棄する（破棄の後に見張りが Ping を送らないため）
        Task watch;

        lock (_watchLock)
        {
            _watchCancellation?.Cancel();
            _watchCancellation = null;
            watch = _watchTask;
        }

        try
        {
            await watch.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 見張りの失敗（完了の通知の購読側の例外など）より、クライアントの破棄を優先する
        }

        await _client.DisposeAsync().ConfigureAwait(false);
    }
}
