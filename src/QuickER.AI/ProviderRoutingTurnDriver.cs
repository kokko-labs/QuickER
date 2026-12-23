namespace QuickER.AI;

/// <summary>
/// 「API キー接続」バックエンド内のプロバイダ選択に応じて、毎ターン OpenAI・ローカル LLM・Anthropic (Claude) の
/// ドライバへ振り分ける <see cref="IChatTurnDriver"/>。<see cref="ChatTurnEngine"/> はプロバイダを知らない
/// </summary>
public sealed class ProviderRoutingTurnDriver : IChatTurnDriver
{
    private readonly Func<AiProvider> _providerSelector;
    private readonly IChatTurnDriver _openAiDriver;
    private readonly IChatTurnDriver _localLlmDriver;
    private readonly IChatTurnDriver _anthropicDriver;

    /// <summary>プロバイダ選択関数と各プロバイダ向けドライバからルーターを生成する</summary>
    /// <param name="providerSelector">現在の API プロバイダを返す関数（毎ターン評価する）</param>
    /// <param name="openAiDriver">OpenAI 向けドライバ</param>
    /// <param name="localLlmDriver">ローカル LLM（OpenAI 互換のサーバー）向けドライバ</param>
    /// <param name="anthropicDriver">Anthropic (Claude) 向けドライバ</param>
    public ProviderRoutingTurnDriver(
        Func<AiProvider> providerSelector,
        IChatTurnDriver openAiDriver,
        IChatTurnDriver localLlmDriver,
        IChatTurnDriver anthropicDriver
    )
    {
        _providerSelector = providerSelector;
        _openAiDriver = openAiDriver;
        _localLlmDriver = localLlmDriver;
        _anthropicDriver = anthropicDriver;
    }

    /// <summary>今のプロバイダ選択で使うドライバ</summary>
    internal IChatTurnDriver CurrentDriver =>
        _providerSelector() switch
        {
            AiProvider.Claude => _anthropicDriver,
            AiProvider.LocalLlm => _localLlmDriver,
            // 未知の値は、接続先の URL の既定（OpenAiChatConnection.ResolveEndpoint）と同じく OpenAI とみなす
            _ => _openAiDriver,
        };

    /// <inheritdoc />
    public Task<ChatAssistantTurn> RunAsync(
        IReadOnlyList<ChatHistoryItem> history,
        Action<string> onTextDelta,
        CancellationToken cancellationToken
    )
    {
        return CurrentDriver.RunAsync(history, onTextDelta, cancellationToken);
    }
}
