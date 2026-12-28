using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.AI;
using QuickER.AI.UI.Resources;

namespace QuickER.AI.UI;

/// <summary>
/// AI チャット系ダイアログの「接続方式タブ（API キー接続 / Codex 接続 / Claude Code 接続 / Copilot 接続）」の
/// 状態と永続化を束ねる共通 VM 部品。AiChatDialog / MockGenerationDialog の両方がコンポジションで保持する
/// </summary>
/// <remarks>
/// <para>
/// 本 VM は純粋な「状態＋永続化」部品であり、親（AiChatDialogViewModel / MockGenerationDialogViewModel）が
/// 保持するエンジンやコマンドの可否（readiness）には一切依存しない。親 VM は本 VM の
/// <see cref="ObservableObject.PropertyChanged"/> を購読し、必要な readiness 再評価（NotifyReadinessChanged 等）
/// やエンジンのモデル同期を親側で行う規約とする。
/// </para>
/// <para>
/// コンストラクタでは設定を自動ロードしない（<see cref="LoadSettings"/> は親が PropertyChanged 購読を
/// 確立した後に呼ぶ）。購読前にロードするとエンジンのモデル同期が漏れるため、この順序は親が固定する。
/// </para>
/// <para>
/// テスト隔離のため、config.toml 読込・API キーの読み書きは delegate として注入できる。
/// 既定はいずれも対応する static メソッドを直接呼ぶ。
/// </para>
/// </remarks>
public partial class ChatConnectionSettingsViewModel : ObservableObject
{
    /// <summary>OpenAI API キーの保存名</summary>
    private const string OpenAiApiKeyStoreName = "OpenAiApiKey";

    /// <summary>Anthropic (Claude) API キーの保存名</summary>
    private const string ClaudeApiKeyStoreName = "ClaudeApiKey";

    /// <summary>ローカル LLM API キーの保存名（認証を課すローカルサーバー向け。空なら保存されない）</summary>
    private const string LocalLlmApiKeyStoreName = "LocalLlmApiKey";

    private const string OpenAiProviderName = "openai";

    /// <summary>このダイアログの種別（UI 状態セクション ChatUi / MockUi を選ぶキー）</summary>
    private readonly AiDialogKind _dialogKind;

    /// <summary>
    /// AI 設定（Codex / Claude Code / UI 状態 / モデル履歴）を 1 ファイルへ集約するストア。
    /// 両ダイアログが共有するため、保存は必ず「Load → 該当セクションのみ変更 → Save」で行う
    /// </summary>
    private readonly AiSettingsStore _settingsStore;

    /// <summary>config.toml 読込 seam（テスト隔離用。既定は <see cref="CodexConfigTomlReader.Read()"/>）</summary>
    private readonly Func<CodexConfigToml> _codexConfigReader;

    /// <summary>API キー読込 seam（テスト隔離用。既定は <see cref="ApiKeyStore.Load(string)"/>）</summary>
    private readonly Func<string, SavedApiKey?> _apiKeyLoader;

    /// <summary>API キー保存 seam（テスト隔離用。既定は <see cref="ApiKeyStore.Save(string, string)"/>）</summary>
    private readonly Action<string, string> _apiKeySaver;

    /// <summary>初期化中は API キーの上書き保存を抑止するフラグ</summary>
    private bool _isInitializing;

    /// <summary>
    /// <see cref="LoadSettings"/> の実行中だけ保持する設定の読み込み結果（null なら都度読む）
    /// </summary>
    /// <remarks>
    /// 候補の再構築は、両ダイアログが共有するファイルの最新を拾うため都度読むのが原則。
    /// 読み込みの最中だけは、代入が誘発する再構築が同じ内容を何度も読み直すので、1 回の読み込みを使い回す。
    /// </remarks>
    private AiSettings? _settingsSnapshot;

    /// <summary>
    /// 設定ファイルと食い違っていない画面の値（読み込みの直後か、最後に保存できたときの値。読み込む前は null）
    /// </summary>
    /// <remarks>
    /// 保存は、この値から変わった欄だけを書く。読み込んだファイルの値でなく、画面へ当てた後の値を持つ
    /// （候補に無いプロバイダーの置き換えや既定値の補完は、利用者が変えたことにならない）。
    /// </remarks>
    private ScreenSettings? _savedScreen;

    /// <summary>まだファイルへ反映していない、利用者が打った API キー（保存名ごと）</summary>
    /// <remarks>
    /// 接続先を切り替えても、打った接続先と一緒に残す。読めないキーの接続先は、新しいキーが打たれるまで積まない。
    /// </remarks>
    private readonly Dictionary<string, PendingApiKey> _pendingApiKeys = [];

    private CodexConfigToml _configToml = new();

    /// <summary>起動時に選択すべき接続方式（前回使ったタブ。保存が無ければ API キー）</summary>
    public ErChatBackendKind InitialBackend { get; private set; } = ErChatBackendKind.ApiKey;

    /// <summary>依存を注入して生成する</summary>
    /// <param name="dialogKind">このダイアログの種別（UI 状態セクション ChatUi / MockUi を選ぶキー）</param>
    /// <param name="settingsStore">AI 設定ストア（省略時は既定の保存先＝<c>ai-settings.json</c>・両ダイアログ共有）</param>
    /// <param name="codexConfigReader">config.toml 読込 seam（省略時は既定パス読込）</param>
    /// <param name="apiKeyLoader">API キー読込 seam（省略時は <see cref="ApiKeyStore.Load(string)"/>）</param>
    /// <param name="apiKeySaver">API キー保存 seam（省略時は <see cref="ApiKeyStore.Save(string, string)"/>）</param>
    public ChatConnectionSettingsViewModel(
        AiDialogKind dialogKind,
        AiSettingsStore? settingsStore = null,
        Func<CodexConfigToml>? codexConfigReader = null,
        Func<string, SavedApiKey?>? apiKeyLoader = null,
        Action<string, string>? apiKeySaver = null
    )
    {
        _dialogKind = dialogKind;
        _settingsStore = settingsStore ?? new AiSettingsStore();
        _codexConfigReader = codexConfigReader ?? CodexConfigTomlReader.Read;
        _apiKeyLoader = apiKeyLoader ?? (name => ApiKeyStore.Load(name));
        _apiKeySaver = apiKeySaver ?? ApiKeyStore.Save;
    }

    // ── 接続方式の選択 ──

    [ObservableProperty]
    private ErChatBackendKind _selectedBackend = ErChatBackendKind.ApiKey;

    /// <summary>
    /// アシスタントの回答を Markdown として表示するか（ウィンドウのトグル。ダイアログ別の UI 状態として保存する）
    /// </summary>
    [ObservableProperty]
    private bool _showAssistantMarkdown = true;

    /// <summary>API キー接続タブが選択されているか</summary>
    public bool IsApiKeyBackend => SelectedBackend == ErChatBackendKind.ApiKey;

    /// <summary>Codex 接続タブが選択されているか</summary>
    public bool IsCodexBackend => SelectedBackend == ErChatBackendKind.Codex;

    /// <summary>Claude Code 接続タブが選択されているか</summary>
    public bool IsClaudeCodeBackend => SelectedBackend == ErChatBackendKind.ClaudeCode;

    /// <summary>GitHub Copilot 接続タブが選択されているか</summary>
    public bool IsCopilotBackend => SelectedBackend == ErChatBackendKind.Copilot;

    // ── API キー接続タブ ──

    [ObservableProperty]
    private AiProvider _apiProvider = AiProvider.OpenAI;

    [ObservableProperty]
    private string _apiModel = AiModelCatalog.DefaultOpenAiModel;

    [ObservableProperty]
    private string _apiKey = string.Empty;

    [ObservableProperty]
    private bool _saveApiKey = true;

    [ObservableProperty]
    private string _endpointOverride = string.Empty;

    /// <summary>API キー接続で利用可能なプロバイダー一覧</summary>
    public IReadOnlyList<AiProvider> ApiProviders { get; } =
    [AiProvider.OpenAI, AiProvider.Claude, AiProvider.LocalLlm];

    /// <summary>
    /// 現在の API プロバイダーに応じたモデル候補。OpenAI / Claude は静的カタログ（削除不可）を上に固定し、
    /// その下へカタログ外の手入力モデルの MRU 履歴（× で削除可能）を並べる。ローカル LLM は
    /// 手元のサーバーが持つモデル次第でカタログを持てないため履歴のみ。
    /// 履歴はチャットのターン成功時に <see cref="RecordSuccessfulModel"/> で追加される
    /// </summary>
    public ObservableCollection<ModelCandidate> ApiModelCandidates { get; } = new();

    /// <summary>現在のプロバイダーがローカル LLM か（キー任意・エンドポイント欄の表示条件）</summary>
    public bool IsLocalLlmProvider => ApiProvider == AiProvider.LocalLlm;

    /// <summary>
    /// API キー欄を表示するか。全プロバイダーで表示する（ローカル LLM も認証を課すサーバーがあるためキーを受け付ける）。
    /// 将来プロバイダーごとに出し分ける可能性を残すため、XAML の可視性バインド先としてプロパティのまま置く
    /// </summary>
    public bool ShowApiKey => true;

    /// <summary>エンドポイント欄を表示するか（ローカル LLM 選択時のみ）</summary>
    public bool ShowEndpoint => IsLocalLlmProvider;

    /// <summary>
    /// 実際に接続へ渡すエンドポイント上書き値。ローカル LLM 以外では常に null を返す。
    /// エンドポイント欄はローカル LLM のときだけ表示されるため、値を入れたまま OpenAI へ切り替えると
    /// 見えない欄の値が OpenAI 接続へ紛れ込む。その事故を防ぐ規則をここに一本化する
    /// （チャット／モックの両ダイアログが本プロパティを介して接続を組み立てる）
    /// </summary>
    public string? EffectiveEndpointOverride =>
        IsLocalLlmProvider && !string.IsNullOrWhiteSpace(EndpointOverride)
            ? EndpointOverride
            : null;

    // ── Codex 接続タブ ──

    /// <summary>Codex モデルプロバイダー候補（openai + config.toml）</summary>
    public ObservableCollection<string> CodexModelProviderCandidates { get; } = new();

    /// <summary>
    /// Codex モデル候補。openai は静的カタログ（削除不可）、非 openai は MRU 履歴（× で削除可能）のみ
    /// </summary>
    public ObservableCollection<ModelCandidate> CodexModelCandidates { get; } = new();

    [ObservableProperty]
    private string _codexModelProvider = OpenAiProviderName;

    [ObservableProperty]
    private string _codexModel = AiModelCatalog.DefaultOpenAiModel;

    // ── Claude Code 接続タブ（状態の置き場のみ。更新経路は親の責務） ──

    [ObservableProperty]
    private string _claudeCodeModel = AiModelCatalog.DefaultClaudeCodeModel;

    [ObservableProperty]
    private string _claudeCodeStatusSummary = Strings.Connection_ClaudeCodeStatusUnverified;

    [ObservableProperty]
    private ConnectionHealth _claudeCodeStatusLevel = ConnectionHealth.Pending;

    [ObservableProperty]
    private string _claudeCodeGuidance = Strings.Connection_ClaudeCodeGuidanceDefault;

    /// <summary>Claude Code のモデル候補（エイリアス）</summary>
    public IReadOnlyList<string> ClaudeCodeModelCandidates { get; } =
        AiModelCatalog.ClaudeCodeModels;

    // ── GitHub Copilot 接続タブ（状態の置き場のみ。更新経路は親の責務） ──

    /// <summary>使用するモデル ID（空なら Copilot CLI の既定モデルに任せる＝既定値）</summary>
    [ObservableProperty]
    private string _copilotModel = string.Empty;

    [ObservableProperty]
    private string _copilotStatusSummary = Strings.Connection_CopilotStatusUnverified;

    [ObservableProperty]
    private ConnectionHealth _copilotStatusLevel = ConnectionHealth.Pending;

    [ObservableProperty]
    private string _copilotGuidance = Strings.Connection_CopilotGuidanceDefault;

    private IReadOnlyList<string> _copilotAvailableModels = [];

    /// <summary>
    /// 接続確立後にエンジンが実行時列挙したモデル ID の一覧（親が
    /// <see cref="CopilotChatEngine.AvailableModels"/> から流し込む）。
    /// Copilot は静的カタログを持たないため、これが候補の上段（削除不可）になる
    /// </summary>
    public IReadOnlyList<string> CopilotAvailableModels
    {
        get => _copilotAvailableModels;
        set
        {
            var models = value ?? [];

            // 接続の状態通知のたびに同じ一覧が届くので、内容が変わらなければ候補を作り直さない
            // （作り直しは共有ファイルの読み直しを伴う）
            if (models.SequenceEqual(_copilotAvailableModels, StringComparer.Ordinal))
            {
                return;
            }

            _copilotAvailableModels = models;
            OnPropertyChanged();
            RefreshCopilotModelCandidates();
        }
    }

    /// <summary>
    /// Copilot モデル候補。実行時列挙（削除不可）を上に固定し、その下へ列挙に無いモデルの
    /// MRU 履歴（× で削除可能）を並べる。未接続でも直近使ったモデルを選べるようにするための 2 層構成
    /// </summary>
    public ObservableCollection<ModelCandidate> CopilotModelCandidates { get; } = new();

    /// <summary>現在のプロバイダーに対応する API キー保存名（プロバイダーごとに別スロットで保持する）</summary>
    private string? CurrentApiKeyStoreName => ApiKeyStoreNameFor(ApiProvider);

    /// <summary>指定したプロバイダーの API キー保存名（キーを持たないプロバイダーは null）</summary>
    private static string? ApiKeyStoreNameFor(AiProvider provider) =>
        provider switch
        {
            AiProvider.OpenAI => OpenAiApiKeyStoreName,
            AiProvider.Claude => ClaudeApiKeyStoreName,
            AiProvider.LocalLlm => LocalLlmApiKeyStoreName,
            _ => null,
        };

    /// <summary>
    /// ダイアログ表示時に呼ぶ初期化。現在のプロバイダーの API キーを読み直す
    /// （読み込みで <see cref="OnApiKeyChanged"/> が走っても上書き保存しないよう抑止する）
    /// </summary>
    /// <remarks>親は「Connection 生成 → PropertyChanged 購読 → LoadSettings → Initialize」の順で呼ぶ。</remarks>
    public void Initialize()
    {
        _isInitializing = true;
        LoadApiKeyForCurrentProvider();
        _isInitializing = false;
    }

    /// <summary>
    /// 保存されている API キーが読めなかったか（別のユーザー・別の PC で保存したもの・壊れたファイル）。
    /// 読めない間は、利用者が新しいキーを入力するまで暗号ファイルを上書きも削除もしない
    /// </summary>
    [ObservableProperty]
    private bool _isSavedApiKeyUnreadable;

    /// <summary>保存されている API キーが読めなかったときの注記（接続パネルのキー欄の直下に出す）</summary>
    public string SavedApiKeyUnreadableNote => Strings.Connection_SavedApiKeyUnreadable;

    /// <summary>現在のプロバイダーの保存済みのキーを読み、欄と「読めない」の印へ反映する（保存の抑止は呼び出し側）</summary>
    private void LoadApiKeyForCurrentProvider()
    {
        var saved = CurrentApiKeyStoreName is { } slot
            ? _apiKeyLoader(slot) ?? SavedApiKey.Missing
            : SavedApiKey.Missing;

        // 保存できていない（か、「保存」を外して保存しない）打ったキーがあれば、ファイルの古い値でなくそれを出す
        ApiKey =
            CurrentApiKeyStoreName is { } current
            && _pendingApiKeys.TryGetValue(current, out var pending)
                ? pending.Value
                : saved.Key;
        IsSavedApiKeyUnreadable = saved.Status == SavedApiKeyStatus.Unreadable;
    }

    /// <summary>保存済み設定と config.toml の候補を読み込む（親が PropertyChanged 購読確立後に呼ぶ）</summary>
    public void LoadSettings()
    {
        // 共有ファイルを 1 回だけ読み、Codex / Claude Code / UI 状態を各セクションから取り出す。
        // 下の代入が誘発する候補の再構築（プロバイダー変更のフック等）も、読み直さずにこの内容を使う
        var settings = _settingsStore.Load();
        _settingsSnapshot = settings;

        try
        {
            LoadCodexModelCandidates();
            CodexModelProvider = ResolveCodexModelProvider(settings.CodexAppServer.ModelProvider);

            // 未設定（null）だけを既定のモデルで補う。空は、利用者が Codex の設定に任せると決めた値
            CodexModel = settings.CodexAppServer.Model ?? AiModelCatalog.DefaultOpenAiModel;

            ClaudeCodeModel = settings.ClaudeCode.Model;
            CopilotModel = settings.Copilot.Model;
            RefreshCopilotModelCandidates(settings);

            var ui = settings.UiFor(_dialogKind);
            InitialBackend = ui.ParseLastBackend() ?? ErChatBackendKind.ApiKey;
            ShowAssistantMarkdown = ui.ShowAssistantMarkdown;

            // プロバイダー → エンドポイントの順で復元する。プロバイダー変更フックは
            // 「ローカル LLM かつエンドポイント空」なら既定 URL を補完するため、保存値がある場合だけ後から上書きする
            // （保存が無いローカル LLM は既定 URL・保存がある場合はその URL、という復元になる）
            ApiProvider = ui.ParseApiProvider() ?? AiProvider.OpenAI;

            if (!string.IsNullOrWhiteSpace(ui.EndpointOverride))
            {
                EndpointOverride = ui.EndpointOverride;
            }

            RefreshApiModelCandidates(settings);

            // 接続方式は、表示時に親が InitialBackend を選ぶので、いまの選択（まだ既定）でなく InitialBackend を基準にする
            _savedScreen = CaptureScreen() with
            {
                Backend = InitialBackend,
            };
        }
        finally
        {
            _settingsSnapshot = null;
        }
    }

    /// <summary>API キー接続で送信できるか（ローカル LLM はキー任意・それ以外はキー入力が必須）</summary>
    public bool IsApiKeyConnectionReady => CaptureApiKeyConnection().IsReady;

    /// <summary>API キー接続の今の接続先（プロバイダー・キー・モデル・エンドポイント）を、後から変わらない値に写す</summary>
    /// <remarks>始めた処理を最後まで同じ接続先で送るとき（モックプロジェクトの生成）は、始めた時にこれを取る。</remarks>
    public ApiKeyConnection CaptureApiKeyConnection() =>
        new(ApiProvider, ApiKey, ApiModel, EffectiveEndpointOverride);

    /// <summary>OpenAI 互換（OpenAI・ローカル LLM）の接続設定を現在の入力から組み立てる</summary>
    /// <remarks>
    /// エンドポイント上書きは <see cref="EffectiveEndpointOverride"/> から取る
    /// （ローカル LLM 以外では null＝欄が非表示のまま残った値が OpenAI 接続へ紛れ込まない）。
    /// </remarks>
    public OpenAiChatConnection BuildOpenAiConnection() =>
        CaptureApiKeyConnection().ToOpenAiConnection();

    /// <summary>Anthropic (Claude) の接続設定を現在の入力から組み立てる</summary>
    public AnthropicChatConnection BuildAnthropicConnection() =>
        CaptureApiKeyConnection().ToAnthropicConnection();

    /// <summary>API キー接続のドライバ（毎ターンこの VM から接続先を読む）を組み立てる</summary>
    /// <param name="profile">会話のプロファイル（ツール定義・指示文）</param>
    internal ProviderRoutingTurnDriver CreateApiKeyDriver(ErChatProfile profile) =>
        ApiKeyConnection.CreateDriver(CaptureApiKeyConnection, profile);

    /// <summary>
    /// API キー接続のエンジン（プロバイダーで OpenAI・ローカル LLM・Anthropic を振り分ける）を組み立てる
    /// </summary>
    /// <remarks>
    /// プロバイダー・キー・モデル・エンドポイントは毎ターンこの VM から読む（組み立てた時点の値を閉じ込めない）。
    /// AI チャットとモック生成の会話が使う。組み立ては、写した接続先で送る <see cref="ApiKeyConnection.CreateEngine"/> と同じ。
    /// </remarks>
    /// <param name="profile">会話のプロファイル（ツール定義・指示文）</param>
    /// <param name="toolHost">ツールの実行先</param>
    /// <param name="dispatcher">UI スレッドへのマーシャリング</param>
    public ChatTurnEngine CreateApiKeyEngine(
        ErChatProfile profile,
        IErDiagramToolHost toolHost,
        IUiDispatcher dispatcher
    ) => ApiKeyConnection.CreateEngine(CaptureApiKeyConnection, profile, toolHost, dispatcher);

    /// <summary>候補の再構築に使う設定を返す（読み込みの最中はその結果・それ以外は共有ファイルの最新）</summary>
    private AiSettings ReadSettings() => _settingsSnapshot ?? _settingsStore.Load();

    /// <summary>現在の API プロバイダーの履歴キー（<see cref="AiProvider"/> の小文字名）</summary>
    private string ApiProviderKey => ApiProvider.ToString().ToLowerInvariant();

    /// <summary>現在の API プロバイダーの静的カタログ（ローカル LLM はカタログ無し＝空）</summary>
    private IReadOnlyList<string> CurrentApiCatalog =>
        ApiProvider switch
        {
            AiProvider.Claude => AiModelCatalog.ClaudeModels,
            AiProvider.OpenAI => AiModelCatalog.OpenAiModels,
            _ => [],
        };

    /// <summary>
    /// 現在の API プロバイダーの既定モデル（カタログを持たないローカル LLM は空）。
    /// カタログの並び順は「上位モデルから」の表示順であって既定ではないため、
    /// 既定はカタログ先頭ではなく <see cref="AiModelCatalog"/> の Default* から解決する
    /// </summary>
    private string CurrentApiDefaultModel =>
        ApiProvider switch
        {
            AiProvider.Claude => AiModelCatalog.DefaultClaudeModel,
            AiProvider.OpenAI => AiModelCatalog.DefaultOpenAiModel,
            _ => string.Empty,
        };

    /// <summary>
    /// 現在の API プロバイダーに応じてモデル候補を再構築する。静的カタログ（削除不可）を上に固定し、
    /// その下へカタログ外の手入力モデルの MRU 履歴（× で削除可能）を追加する
    /// （カタログと同名の履歴は表示しない。両ダイアログ共有ファイルの最新を反映するため都度 Load する）
    /// </summary>
    private void RefreshApiModelCandidates(AiSettings? settings = null)
    {
        // 候補の Clear で編集可能 ComboBox が選択中項目を失い、Text（＝双方向バインドの ApiModel）を
        // 空へ押し戻すことがあるため、再構築の前に退避して最後に復元する（成功ターン後の MRU 記録・
        // 履歴の × 削除のどの経路でも選択値を保つ。プロバイダー切替の既定モデルは本メソッドの後で
        // 明示代入されるため復元と両立する）
        var current = ApiModel;

        ApiModelCandidates.Clear();

        foreach (var m in CurrentApiCatalog)
        {
            ApiModelCandidates.Add(new ModelCandidate(m, IsRemovable: false));
        }

        foreach (var m in (settings ?? ReadSettings()).ApiModelHistory.ModelsFor(ApiProviderKey))
        {
            // カタログと同名（大文字小文字問わず）の履歴は表示しない（カタログ側を優先。ファイル上の履歴には残る）
            if (
                ApiModelCandidates.Any(c =>
                    string.Equals(c.Name, m, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                continue;
            }

            ApiModelCandidates.Add(new ModelCandidate(m, IsRemovable: true));
        }

        ApiModel = current;
    }

    /// <summary>
    /// チャットのターンが成功したときに、使用中のモデルを MRU 履歴へ記録する。
    /// ①API キー接続 → そのプロバイダーの静的カタログに無いモデルのみ API 履歴（プロバイダ別）、
    /// ②Codex 接続かつ非 openai プロバイダー → Codex 履歴（プロバイダ別）、
    /// ③Copilot 接続 → Copilot 履歴（固定キー）に記録する。
    /// どれにも当たらなければ何もしない
    /// （Claude Code バックエンド等の成功ターンで無条件に呼ばれても安全）
    /// </summary>
    public void RecordSuccessfulModel()
    {
        if (SelectedBackend == ErChatBackendKind.Codex)
        {
            RecordSuccessfulCodexModel();
            return;
        }

        if (SelectedBackend == ErChatBackendKind.Copilot)
        {
            RecordSuccessfulCopilotModel();
            return;
        }

        if (SelectedBackend != ErChatBackendKind.ApiKey || string.IsNullOrWhiteSpace(ApiModel))
        {
            return;
        }

        var model = ApiModel.Trim();

        // カタログ在中モデルの使用は記録しない（上限 20 件/プロバイダをカスタムモデルのために温存する）
        if (CurrentApiCatalog.Contains(model, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        // 共有ファイルは両ダイアログで書き換え合うため、記録直前に最新を読み直し、
        // 該当セクションだけ変更して全体を書き戻す（他セクションを消さない）
        var settings = _settingsStore.Load();

        if (settings.ApiModelHistory.Touch(ApiProviderKey, model))
        {
            SaveOrThrow(settings);
        }

        RefreshApiModelCandidates(settings);
    }

    /// <summary>指定したモデルを現在の API プロバイダーの履歴から個別削除する（ドロップダウン項目の × ボタン）</summary>
    /// <param name="model">削除するモデル名（項目の Name）</param>
    [RelayCommand]
    private void RemoveApiModelHistory(string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return;
        }

        var settings = _settingsStore.Load();

        // 読めなかったときの設定は既定値なので、候補をそこから作り直すと履歴が消えて見える
        if (_settingsStore.LastLoadUnavailable)
        {
            NotifyRemovalFailed(null);
            return;
        }

        if (settings.ApiModelHistory.Remove(ApiProviderKey, model) && !TrySaveForRemoval(settings))
        {
            // 保存できなかったので、候補は保存の内容（＝消していない状態）に合わせる
            settings = _settingsStore.Load();
        }

        // 選択中の項目を消しても Text（＝双方向バインドの ApiModel）が保たれる（再構築側が退避・復元する）
        RefreshApiModelCandidates(settings);
    }

    /// <summary>
    /// Codex 接続の成功ターンで使用モデルをプロバイダ別 MRU 履歴へ記録する
    /// （openai プロバイダーは静的カタログのため記録しない）
    /// </summary>
    private void RecordSuccessfulCodexModel()
    {
        if (IsOpenAiCodexProvider || string.IsNullOrWhiteSpace(CodexModel))
        {
            return;
        }

        // 共有ファイルは両ダイアログで書き換え合うため、記録直前に最新を読み直し、
        // 該当セクションだけ変更して全体を書き戻す（他セクションを消さない）
        var settings = _settingsStore.Load();

        if (settings.CodexModelHistory.Touch(CodexModelProvider.Trim(), CodexModel.Trim()))
        {
            SaveOrThrow(settings);
        }

        RefreshCodexModelCandidates(settings);
    }

    /// <summary>指定した Codex モデルを現在プロバイダーの履歴から個別削除する（ドロップダウン項目の × ボタン）</summary>
    /// <param name="model">削除するモデル名（項目の Name）</param>
    [RelayCommand]
    private void RemoveCodexModelHistory(string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return;
        }

        var settings = _settingsStore.Load();

        // 読めなかったときの設定は既定値なので、候補をそこから作り直すと履歴が消えて見える
        if (_settingsStore.LastLoadUnavailable)
        {
            NotifyRemovalFailed(null);
            return;
        }

        if (
            settings.CodexModelHistory.Remove(CodexModelProvider?.Trim() ?? string.Empty, model)
            && !TrySaveForRemoval(settings)
        )
        {
            // 保存できなかったので、候補は保存の内容（＝消していない状態）に合わせる
            settings = _settingsStore.Load();
        }

        // 選択中の項目を消しても Text（＝双方向バインドの CodexModel）が保たれる（再構築側が退避・復元する）
        RefreshCodexModelCandidates(settings);
    }

    /// <summary>
    /// Copilot 接続の成功ターンで使用モデルを MRU 履歴（固定キー）へ記録する。
    /// Copilot は静的カタログを持たず候補が接続後にしか判らないため、実行時列挙に載っているモデルも
    /// 区別せず記録する（未接続時に直近使ったモデルを候補として出せるようにするため）
    /// </summary>
    private void RecordSuccessfulCopilotModel()
    {
        // 空＝CLI 既定モデルに任せる指定なので、記録すべきモデル名が無い
        if (string.IsNullOrWhiteSpace(CopilotModel))
        {
            return;
        }

        // 共有ファイルは両ダイアログで書き換え合うため、記録直前に最新を読み直し、
        // 該当セクションだけ変更して全体を書き戻す（他セクションを消さない）
        var settings = _settingsStore.Load();

        if (
            settings.CopilotModelHistory.Touch(
                CopilotSettings.HistoryProviderKey,
                CopilotModel.Trim()
            )
        )
        {
            SaveOrThrow(settings);
        }

        RefreshCopilotModelCandidates(settings);
    }

    /// <summary>指定した Copilot モデルを履歴から個別削除する（ドロップダウン項目の × ボタン）</summary>
    /// <param name="model">削除するモデル名（項目の Name）</param>
    [RelayCommand]
    private void RemoveCopilotModelHistory(string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return;
        }

        var settings = _settingsStore.Load();

        // 読めなかったときの設定は既定値なので、候補をそこから作り直すと履歴が消えて見える
        if (_settingsStore.LastLoadUnavailable)
        {
            NotifyRemovalFailed(null);
            return;
        }

        if (
            settings.CopilotModelHistory.Remove(CopilotSettings.HistoryProviderKey, model)
            && !TrySaveForRemoval(settings)
        )
        {
            // 保存できなかったので、候補は保存の内容（＝消していない状態）に合わせる
            settings = _settingsStore.Load();
        }

        // 選択中の項目を消しても Text（＝双方向バインドの CopilotModel）が保たれる（再構築側が退避・復元する）
        RefreshCopilotModelCandidates(settings);
    }

    /// <summary>
    /// Copilot のモデル候補を再構築する。実行時列挙（削除不可）を上に固定し、
    /// その下へ列挙に無いモデルの MRU 履歴（× で削除可能）を追加する
    /// （両ダイアログ共有ファイルの最新を反映するため都度 Load する）
    /// </summary>
    private void RefreshCopilotModelCandidates(AiSettings? settings = null)
    {
        // 候補の Clear で編集可能 ComboBox が選択中項目を失い、Text（＝双方向バインドの CopilotModel）を
        // 空へ押し戻すことがあるため、再構築の前に退避して最後に復元する。Copilot は成功ターンごとに
        // MRU 記録→再構築が走る（静的カタログが無く常に記録する）ため、復元しないと
        // 「チャットするたびに選択モデルが空へ戻る」ことになる
        var current = CopilotModel;

        CopilotModelCandidates.Clear();

        foreach (var m in CopilotAvailableModels)
        {
            CopilotModelCandidates.Add(new ModelCandidate(m, IsRemovable: false));
        }

        foreach (
            var m in (settings ?? ReadSettings()).CopilotModelHistory.ModelsFor(
                CopilotSettings.HistoryProviderKey
            )
        )
        {
            // 実行時列挙と同名（大文字小文字問わず）の履歴は表示しない（列挙側を優先。ファイル上の履歴には残る）
            if (
                CopilotModelCandidates.Any(c =>
                    string.Equals(c.Name, m, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                continue;
            }

            CopilotModelCandidates.Add(new ModelCandidate(m, IsRemovable: true));
        }

        CopilotModel = current;
    }

    /// <summary>設定ファイルへ書く欄の、画面の値の写し（文字の欄は前後の空白を除いた値）</summary>
    /// <param name="Backend">接続方式</param>
    /// <param name="ShowAssistantMarkdown">回答を Markdown で表示するか</param>
    /// <param name="ApiProvider">API キー接続のプロバイダー</param>
    /// <param name="EndpointOverride">エンドポイントの上書き</param>
    /// <param name="Codex">Codex のプロバイダーとモデル（画面に一度も出ていない組を作らないよう、組で比べて組で書く）</param>
    /// <param name="ClaudeCodeModel">Claude Code のモデル</param>
    /// <param name="CopilotModel">Copilot のモデル</param>
    private sealed record ScreenSettings(
        ErChatBackendKind Backend,
        bool ShowAssistantMarkdown,
        AiProvider ApiProvider,
        string EndpointOverride,
        (string ModelProvider, string Model) Codex,
        string ClaudeCodeModel,
        string CopilotModel
    );

    /// <summary>画面の値を写す</summary>
    private ScreenSettings CaptureScreen() =>
        new(
            SelectedBackend,
            ShowAssistantMarkdown,
            ApiProvider,
            EndpointOverride?.Trim() ?? string.Empty,
            (CodexModelProvider?.Trim() ?? string.Empty, CodexModel?.Trim() ?? string.Empty),
            ClaudeCodeModel?.Trim() ?? string.Empty,
            CopilotModel?.Trim() ?? string.Empty
        );

    /// <summary>接続タブ関連の設定のうち、利用者が変えた欄だけを保存する（親の SaveSettings から呼ぶ）</summary>
    /// <remarks>
    /// <para>
    /// 設定ファイルは 2 つのダイアログとほかの QuickER のプロセスが共有する。画面の値を全部書くと、読めなかったときの
    /// 既定値や開いた時点の古い値で、触っていない欄を上書きする。書けなければ、変えた欄として次の保存まで残す。
    /// </para>
    /// <para><see cref="LoadSettings"/> の前は、何を変えたか分からないので設定ファイルへは書かない。</para>
    /// </remarks>
    public void SaveSettings()
    {
        // 未保存の API キーを先に保存する（キーは DPAPI ストアだけが持ち、この JSON には入れない）。
        // キーの保存は失敗しても投げないので、JSON の保存の失敗に巻き込まれない順にする
        CommitApiKey();

        var screen = CaptureScreen();

        if (_savedScreen is not { } saved || screen == saved)
        {
            return;
        }

        // 最新の設定を読み直し、変えた欄だけを替えて書き戻す（節ごと差し替えると、変えていない欄まで書く）
        var settings = _settingsStore.Load();
        var ui = settings.UiFor(_dialogKind);

        if (screen.Backend != saved.Backend)
        {
            ui.LastBackend = screen.Backend.ToString();
        }

        if (screen.ShowAssistantMarkdown != saved.ShowAssistantMarkdown)
        {
            ui.ShowAssistantMarkdown = screen.ShowAssistantMarkdown;
        }

        if (screen.ApiProvider != saved.ApiProvider)
        {
            ui.ApiProvider = screen.ApiProvider.ToString();
        }

        if (screen.EndpointOverride != saved.EndpointOverride)
        {
            ui.EndpointOverride = screen.EndpointOverride;
        }

        if (screen.Codex != saved.Codex)
        {
            settings.CodexAppServer.ModelProvider = screen.Codex.ModelProvider;
            settings.CodexAppServer.Model = screen.Codex.Model;
        }

        if (screen.ClaudeCodeModel != saved.ClaudeCodeModel)
        {
            settings.ClaudeCode.Model = screen.ClaudeCodeModel;
        }

        if (screen.CopilotModel != saved.CopilotModel)
        {
            settings.Copilot.Model = screen.CopilotModel;
        }

        SaveOrThrow(settings);
        _savedScreen = screen;
    }

    /// <summary>
    /// モデルの履歴から削除した設定を保存できなかったとき（× の操作）に、知らせる文言を渡す
    /// （親のダイアログがステータスへ出す）
    /// </summary>
    public event EventHandler<string>? ModelHistoryRemoveFailed;

    /// <summary>設定を保存する。読めない既存ファイルを守るために書かなかったときも例外にする</summary>
    /// <remarks>
    /// 呼び出し側（成功したターンの記録・ウィンドウを閉じるときの保存）は、保存の失敗を例外で受けて知らせる。
    /// <see cref="JsonSettingsStore{TSettings}.Save"/> の <c>false</c> を黙って捨てると、表示は変わったのに保存されない。
    /// </remarks>
    private void SaveOrThrow(AiSettings settings)
    {
        if (!_settingsStore.Save(settings))
        {
            throw new IOException(Strings.Connection_SettingsFileUnreadable);
        }
    }

    /// <summary>
    /// モデルの履歴から削除した設定を保存する。保存できなければ <see cref="ModelHistoryRemoveFailed"/> で知らせて <c>false</c>
    /// </summary>
    /// <remarks>
    /// × のコマンドから例外を漏らすと、UI の例外の受け皿がアプリを終了させる。
    /// </remarks>
    private bool TrySaveForRemoval(AiSettings settings)
    {
        if (_settingsStore.TrySave(settings, out var failure))
        {
            return true;
        }

        NotifyRemovalFailed(failure);
        return false;
    }

    /// <summary>履歴から削除できなかったことを知らせる（理由が無ければ、読めないファイルを上書きしなかったとする）</summary>
    private void NotifyRemovalFailed(Exception? failure) =>
        ModelHistoryRemoveFailed?.Invoke(
            this,
            string.Format(
                Strings.Connection_ModelHistoryRemoveFailedFormat,
                failure?.Message ?? Strings.Connection_SettingsFileUnreadable
            )
        );

    /// <summary>config.toml から Codex のプロバイダー・モデル候補を読み込む</summary>
    private void LoadCodexModelCandidates()
    {
        _configToml = _codexConfigReader();
        CodexModelProviderCandidates.Clear();
        CodexModelProviderCandidates.Add(OpenAiProviderName);

        foreach (var name in _configToml.ProviderNames)
        {
            if (!CodexModelProviderCandidates.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                CodexModelProviderCandidates.Add(name);
            }
        }

        RefreshCodexModelCandidates();
    }

    /// <summary>
    /// 保存済みのプロバイダー名を候補リストへ解決する（大文字小文字を問わず一致した候補の表記を採用）。
    /// プロバイダーはリスト選択のみ（自由入力不可）のため、候補に無い値（config.toml から消えた等）は
    /// openai へフォールバックする
    /// </summary>
    /// <param name="saved">保存済みのプロバイダー名</param>
    private string ResolveCodexModelProvider(string? saved) =>
        CodexModelProviderCandidates.FirstOrDefault(p =>
            string.Equals(p, saved?.Trim(), StringComparison.OrdinalIgnoreCase)
        ) ?? OpenAiProviderName;

    /// <summary>現在の Codex プロバイダーが openai（既定）かどうか</summary>
    private bool IsOpenAiCodexProvider =>
        string.IsNullOrWhiteSpace(CodexModelProvider)
        || CodexModelProvider.Trim().Equals(OpenAiProviderName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 現在の Codex プロバイダーに応じてモデル候補を更新する。
    /// openai は静的カタログのみ（従来同等・削除不可）。非 openai は MRU 履歴（× で削除可能）のみで、
    /// 初期状態は空・チャットのターン成功時に使用モデルが追加される
    /// </summary>
    private void RefreshCodexModelCandidates(AiSettings? settings = null)
    {
        // 候補の Clear で編集可能 ComboBox が選択中項目を失い、Text（＝双方向バインドの CodexModel）を
        // 空へ押し戻すことがあるため、再構築の前に退避して最後に復元する（成功ターン後の MRU 記録・
        // 履歴の × 削除・プロバイダー切替のどの経路でも選択値を保つ。手入力の自由テキストは従来から
        // 切替後も残るため、リスト選択だけ消える非対称の解消でもある）
        var current = CodexModel;

        try
        {
            CodexModelCandidates.Clear();

            if (IsOpenAiCodexProvider)
            {
                foreach (var m in AiModelCatalog.OpenAiModels)
                {
                    CodexModelCandidates.Add(new ModelCandidate(m, IsRemovable: false));
                }

                return;
            }

            // 非 openai: MRU 履歴のみ。両ダイアログ共有ファイルの最新を反映するため都度 Load する
            foreach (
                var m in (settings ?? ReadSettings()).CodexModelHistory.ModelsFor(
                    CodexModelProvider
                )
            )
            {
                CodexModelCandidates.Add(new ModelCandidate(m, IsRemovable: true));
            }
        }
        finally
        {
            // openai の早期 return を含む全経路で復元する
            CodexModel = current;
        }
    }

    // ── 設定変更フック ──

    partial void OnSelectedBackendChanged(ErChatBackendKind value)
    {
        // Is* 4 通知（エンジン差し替え・readiness 再評価は親が PropertyChanged 購読で行う）
        OnPropertyChanged(nameof(IsApiKeyBackend));
        OnPropertyChanged(nameof(IsCodexBackend));
        OnPropertyChanged(nameof(IsClaudeCodeBackend));
        OnPropertyChanged(nameof(IsCopilotBackend));
    }

    partial void OnApiProviderChanged(AiProvider value)
    {
        OnPropertyChanged(nameof(IsLocalLlmProvider));
        OnPropertyChanged(nameof(ShowApiKey));
        OnPropertyChanged(nameof(ShowEndpoint));
        OnPropertyChanged(nameof(EffectiveEndpointOverride));

        RefreshApiModelCandidates();

        // OpenAI / Claude はカタログの既定モデル、ローカル LLM は MRU 先頭（履歴なしなら空）を選ぶ。
        // カタログの並び順は上位モデルからの表示順なので、先頭を既定にすると切替のたびに
        // 最上位（＝最も高コスト）のモデルが選ばれてしまう。
        ApiModel = string.IsNullOrEmpty(CurrentApiDefaultModel)
            ? ApiModelCandidates.FirstOrDefault()?.Name ?? string.Empty
            : CurrentApiDefaultModel;

        if (value == AiProvider.LocalLlm && string.IsNullOrWhiteSpace(EndpointOverride))
        {
            EndpointOverride = LocalLlmDefaults.Endpoint;
        }

        // プロバイダーごとに別の API キーを保持するため、切替時に保存済みキーを読み直す
        // （読み込みで OnApiKeyChanged が走っても上書き保存しないよう _isInitializing で抑止する）
        var wasInitializing = _isInitializing;
        _isInitializing = true;
        LoadApiKeyForCurrentProvider();
        _isInitializing = wasInitializing;
    }

    partial void OnEndpointOverrideChanged(string value) =>
        OnPropertyChanged(nameof(EffectiveEndpointOverride));

    /// <summary>打った API キーを、ファイルへどう反映するか</summary>
    private enum ApiKeyFileChange
    {
        /// <summary>反映しない（「保存」を外している間に打った値。画面で使うだけ）</summary>
        None,

        /// <summary>値を保存する（空なら消す）</summary>
        Save,

        /// <summary>保存済みのキーを消す（この接続先で「保存」を外した）</summary>
        Erase,
    }

    /// <summary>まだファイルへ反映していない API キー</summary>
    /// <param name="Value">利用者が打った値</param>
    /// <param name="Change">ファイルへの反映のしかた（打った時・「保存」を切り替えた時に決める）</param>
    private sealed record PendingApiKey(string Value, ApiKeyFileChange Change);

    /// <summary>打ったキーを、いまの接続先のものとして積む（保存は確定点で行う＝<see cref="CommitApiKey"/>）</summary>
    partial void OnApiKeyChanged(string value)
    {
        if (_isInitializing || CurrentApiKeyStoreName is not { } slot)
        {
            return;
        }

        // 「保存」を外している間は書かない。この接続先で外した時の消す手がまだ残っていれば、それは残す
        var change =
            SaveApiKey ? ApiKeyFileChange.Save
            : _pendingApiKeys.TryGetValue(slot, out var pending)
            && pending.Change == ApiKeyFileChange.Erase
                ? ApiKeyFileChange.Erase
            : ApiKeyFileChange.None;
        SetPendingApiKey(slot, change);
    }

    /// <summary>「保存」の切替は、いまの接続先のキーにだけ、すぐ反映する（オフにしたら保存済みのキーを消す）</summary>
    /// <remarks>
    /// オフにしたら、ほかの接続先の保存できていないキーは書くのをやめて画面で使うだけにする（保存済みのキーも消さない）。
    /// オンにしても、ほかの接続先で外した時の消す手は残してやり直す。
    /// </remarks>
    partial void OnSaveApiKeyChanged(bool value)
    {
        if (!value)
        {
            foreach (
                var (slot, pending) in _pendingApiKeys
                    .Where(entry => entry.Value.Change == ApiKeyFileChange.Save)
                    .ToList()
            )
            {
                _pendingApiKeys[slot] = pending with { Change = ApiKeyFileChange.None };
            }
        }

        if (CurrentApiKeyStoreName is { } current)
        {
            SetPendingApiKey(current, value ? ApiKeyFileChange.Save : ApiKeyFileChange.Erase);
        }

        CommitApiKey();
    }

    /// <summary>キー欄の値を、いまの接続先のまだ反映していないキーとして積む</summary>
    /// <remarks>
    /// 読めなかったキーは、新しいキーが入力されるまで上書きも削除もしない
    /// （空のまま積むと、別の PC で保存した・一時的に読めなかっただけの暗号ファイルが消える）。
    /// </remarks>
    private void SetPendingApiKey(string slot, ApiKeyFileChange change)
    {
        if (IsSavedApiKeyUnreadable && string.IsNullOrEmpty(ApiKey))
        {
            _pendingApiKeys.Remove(slot);
            return;
        }

        _pendingApiKeys[slot] = new PendingApiKey(ApiKey ?? string.Empty, change);
    }

    /// <summary>
    /// プロバイダーを切り替える直前に、入力中のキーを保存する
    /// （切替後は別のプロバイダーのキーを読み直すので、保存済みにしてから離れる）
    /// </summary>
    partial void OnApiProviderChanging(AiProvider oldValue, AiProvider newValue) => CommitApiKey();

    partial void OnCodexModelProviderChanged(string value)
    {
        // Codex エンジンへのモデル同期は親の責務。子は候補更新のみ行う。
        RefreshCodexModelCandidates();
    }

    /// <summary>
    /// まだ反映していない API キーを、それぞれの接続先のファイルへ反映する
    /// （キー欄からフォーカスが外れたとき・ウィンドウを閉じるときなどの確定点で呼ぶ）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 打鍵ごとには保存しない（保存は DPAPI での暗号化とファイルの書き込みを伴う）。確定点は
    /// 「保存」の切替・プロバイダーの切替・キー欄から離れたとき・<see cref="SaveSettings"/> の 4 つ。
    /// </para>
    /// <para>
    /// 保存の失敗（DPAPI・ファイル）は投げずに、失敗した接続先の分だけを残し、次の確定点で保存し直す。
    /// 呼び出し元はフォーカス移動のハンドラや終了処理で、ここで投げると関係のない操作まで止まる。
    /// </para>
    /// </remarks>
    public void CommitApiKey()
    {
        if (_isInitializing)
        {
            return;
        }

        foreach (
            var (slot, pending) in _pendingApiKeys
                .Where(entry => entry.Value.Change != ApiKeyFileChange.None)
                .ToList()
        )
        {
            try
            {
                _apiKeySaver(
                    slot,
                    pending.Change == ApiKeyFileChange.Save ? pending.Value : string.Empty
                );
            }
            catch (Exception ex)
                when (ex
                        is System.IO.IOException
                            or UnauthorizedAccessException
                            or System.Security.Cryptography.CryptographicException
                )
            {
                // この接続先の分を残して、残りの接続先へ進む
                continue;
            }

            _pendingApiKeys.Remove(slot);

            if (slot == CurrentApiKeyStoreName)
            {
                IsSavedApiKeyUnreadable = false;
            }
        }
    }
}
