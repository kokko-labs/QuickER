namespace QuickER.AI;

/// <summary>応答の途中（HTTP は成功）で、AI サービスがエラーを返したことを表す例外</summary>
/// <remarks>
/// HTTP のエラーは SDK の例外（<see cref="System.ClientModel.ClientResultException"/>）で来る。ストリームの中のエラーは
/// 普通のイベントとして流れるので、ドライバがこの例外へ変える。表示用の文言は <see cref="AiErrorMessageLocalizer"/> が作る。
/// </remarks>
/// <param name="code">サービスが付けたエラーコード（無ければ null）</param>
/// <param name="serviceMessage">サービスが返したエラーの文（無ければ null）</param>
internal sealed class ChatResponseFailedException(string? code, string? serviceMessage)
    : Exception(serviceMessage ?? code ?? "The AI service reported an error while responding.")
{
    /// <summary>サービスが付けたエラーコード（無ければ null）</summary>
    public string? Code { get; } = code;

    /// <summary>サービスが返したエラーの文（無ければ null）</summary>
    public string? ServiceMessage { get; } = serviceMessage;
}

/// <summary>応答の終わりの合図が届かないまま、ストリームが終わったか接続が切れたことを表す例外</summary>
/// <remarks>届いた分を回答として扱うと、途中で切れた文や、続きのあるツールの呼び出しを完成したものと取り違える。</remarks>
/// <param name="innerException">接続の切断の例外（例外なしに終わったときは null）</param>
/// <param name="fromLocalServer">ローカル LLM のサーバーの応答か</param>
internal sealed class ChatResponseInterruptedException(
    Exception? innerException = null,
    bool fromLocalServer = false
) : Exception("The response ended before it was complete.", innerException)
{
    /// <summary>ローカル LLM のサーバーの応答か（案内する確かめ先が、ネットワークでなくサーバーのログになる）</summary>
    public bool FromLocalServer { get; } = fromLocalServer;
}
