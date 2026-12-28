using QuickER.AI;

namespace QuickER.AI.UI;

/// <summary>API キー接続の接続先（プロバイダー・キー・モデル・エンドポイント）の、後から変わらない写し</summary>
/// <remarks>
/// <para>
/// 送れるか・添付できる種類も、画面でなくこの値から答える。会話のエンジンは毎ターン画面から写し直し、
/// モックプロジェクトの生成は始めた時の写しを最後まで使う。どちらも <see cref="CreateEngine(Func{ApiKeyConnection}, ErChatProfile, IErDiagramToolHost, IUiDispatcher)"/>
/// の 1 つの組み立てを通る。
/// </para>
/// <para>API キーを持つので、値を文字列へ書き出す record にはしない。</para>
/// </remarks>
/// <param name="provider">プロバイダー</param>
/// <param name="apiKey">API キー</param>
/// <param name="model">モデル</param>
/// <param name="endpointOverride">エンドポイントの上書き（ローカル LLM のほかは null）</param>
public sealed class ApiKeyConnection(
    AiProvider provider,
    string apiKey,
    string model,
    string? endpointOverride
)
{
    /// <summary>送信できるか（ローカル LLM はキー任意・それ以外はキー入力が必須）</summary>
    public bool IsReady => provider == AiProvider.LocalLlm || !string.IsNullOrWhiteSpace(apiKey);

    /// <summary>OpenAI 互換（OpenAI・ローカル LLM）の接続設定</summary>
    public OpenAiChatConnection ToOpenAiConnection() =>
        new(provider, apiKey, model, endpointOverride);

    /// <summary>Anthropic (Claude) の接続設定</summary>
    public AnthropicChatConnection ToAnthropicConnection() => new(apiKey, model);

    /// <summary>この接続先で最後まで送るエンジンを組み立てる</summary>
    /// <param name="profile">会話のプロファイル（ツール定義・指示文）</param>
    /// <param name="toolHost">ツールの実行先</param>
    /// <param name="dispatcher">UI スレッドへのマーシャリング</param>
    public ChatTurnEngine CreateEngine(
        ErChatProfile profile,
        IErDiagramToolHost toolHost,
        IUiDispatcher dispatcher
    ) => CreateEngine(() => this, profile, toolHost, dispatcher);

    /// <summary>送るたびに接続先を聞くエンジンを組み立てる</summary>
    /// <param name="connection">いまの接続先</param>
    /// <param name="profile">会話のプロファイル（ツール定義・指示文）</param>
    /// <param name="toolHost">ツールの実行先</param>
    /// <param name="dispatcher">UI スレッドへのマーシャリング</param>
    internal static ChatTurnEngine CreateEngine(
        Func<ApiKeyConnection> connection,
        ErChatProfile profile,
        IErDiagramToolHost toolHost,
        IUiDispatcher dispatcher
    ) =>
        new(
            CreateDriver(connection, profile),
            toolHost,
            dispatcher,
            () => connection().IsReady,
            profile,
            attachmentSupport: () =>
                AttachmentSupportResolver.ForApiKeyProvider(connection().Provider)
        );

    /// <summary>ドライバ（プロバイダーで OpenAI・ローカル LLM・Anthropic を振り分ける）を組み立てる</summary>
    /// <param name="connection">いまの接続先</param>
    /// <param name="profile">会話のプロファイル（ツール定義・指示文）</param>
    internal static ProviderRoutingTurnDriver CreateDriver(
        Func<ApiKeyConnection> connection,
        ErChatProfile profile
    ) =>
        new(
            () => connection().Provider,
            openAiDriver: new OpenAiResponsesTurnDriver(
                () => connection().ToOpenAiConnection(),
                profile
            ),
            localLlmDriver: new ChatCompletionsTurnDriver(
                () => connection().ToOpenAiConnection(),
                profile
            ),
            anthropicDriver: new AnthropicChatTurnDriver(
                () => connection().ToAnthropicConnection(),
                profile
            )
        );

    /// <summary>プロバイダー</summary>
    private AiProvider Provider => provider;
}
