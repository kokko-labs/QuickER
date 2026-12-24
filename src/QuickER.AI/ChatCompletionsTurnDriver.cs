using System.ClientModel;
using System.Text;
using System.Text.Json;
using OpenAI;
using OpenAI.Chat;

namespace QuickER.AI;

/// <summary>OpenAI チャット接続設定（プロバイダ・キー・モデル・エンドポイント）</summary>
/// <param name="Provider">プロバイダ（OpenAI / ローカル LLM）</param>
/// <param name="ApiKey">API キー（ローカル LLM では任意。空ならダミーを送る）</param>
/// <param name="Model">モデル名</param>
/// <param name="EndpointOverride">エンドポイント上書き（未指定はプロバイダ既定）</param>
public sealed record OpenAiChatConnection(
    AiProvider Provider,
    string ApiKey,
    string Model,
    string? EndpointOverride
)
{
    /// <summary>使用するエンドポイント URL を解決する</summary>
    public string ResolveEndpoint() =>
        !string.IsNullOrWhiteSpace(EndpointOverride)
            ? EndpointOverride!
            : Provider switch
            {
                // ローカル LLM の既定は Ollama の既定ポート（他の実装はエンドポイント上書きで指す）
                AiProvider.LocalLlm => LocalLlmDefaults.Endpoint,
                _ => "https://api.openai.com/v1",
            };

    /// <summary>
    /// 実際に送る API キーを解決する。ローカル LLM はキーが任意（認証不要なサーバーがある）だが、
    /// OpenAI SDK は空キーを受け付けないため、未入力ならダミーへ置き換える
    /// （入力があれば、認証を課すローカルサーバー向けにその値をそのまま送る）
    /// </summary>
    public string ResolveApiKey() =>
        string.IsNullOrEmpty(ApiKey) ? LocalLlmDefaults.PlaceholderApiKey : ApiKey;
}

/// <summary>
/// OpenAI 互換の Chat Completions API をストリームで呼び出すドライバ（ローカル LLM の接続。OpenAI は <see cref="OpenAiResponsesTurnDriver"/>）。
/// 中立な会話履歴を SDK の <see cref="ChatMessage"/> へ変換し、ツール定義を付けてストリーム実行する
/// </summary>
public sealed class ChatCompletionsTurnDriver : IChatTurnDriver
{
    private readonly Func<OpenAiChatConnection> _connectionProvider;
    private readonly IReadOnlyList<ChatTool> _tools;

    /// <summary>接続設定プロバイダからドライバを生成する（設定変更を毎ターン反映するため遅延取得する）</summary>
    /// <param name="connectionProvider">接続設定を返す関数</param>
    /// <param name="profile">用途プロファイル（ツール定義セット。合成ルートが明示的に指定する）</param>
    public ChatCompletionsTurnDriver(
        Func<OpenAiChatConnection> connectionProvider,
        ErChatProfile profile
    )
    {
        _connectionProvider = connectionProvider;
        _tools = ChatToolConverter.ToOpenAiTools(profile.Tools);
    }

    /// <inheritdoc />
    public async Task<ChatAssistantTurn> RunAsync(
        IReadOnlyList<ChatHistoryItem> history,
        Action<string> onTextDelta,
        CancellationToken cancellationToken
    )
    {
        var client = CreateClient();
        var messages = history.Select(ToChatMessage).ToList();

        var options = new ChatCompletionOptions();

        foreach (var tool in _tools)
        {
            options.Tools.Add(tool);
        }

        var textBuilder = new StringBuilder();
        var toolCalls = new SortedDictionary<int, ToolCallAccumulator>();
        ChatFinishReason? finishReason = null;
        long? outputTokens = null;
        IOException? cut = null;

        try
        {
            await foreach (
                var update in client
                    .CompleteChatStreamingAsync(messages, options, cancellationToken)
                    .ConfigureAwait(false)
            )
            {
                ThrowIfServerError(update);

                // 終了理由は最後のチャンクに、使用量はサーバーが返すときだけ最後のチャンクに載る
                finishReason = update.FinishReason ?? finishReason;
                outputTokens = update.Usage?.OutputTokenCount ?? outputTokens;

                foreach (var part in update.ContentUpdate)
                {
                    if (!string.IsNullOrEmpty(part.Text))
                    {
                        textBuilder.Append(part.Text);
                        onTextDelta(part.Text);
                    }
                }

                foreach (var toolUpdate in update.ToolCallUpdates)
                {
                    if (!toolCalls.TryGetValue(toolUpdate.Index, out var acc))
                    {
                        acc = new ToolCallAccumulator();
                        toolCalls[toolUpdate.Index] = acc;
                    }

                    if (!string.IsNullOrEmpty(toolUpdate.ToolCallId))
                    {
                        acc.Id = toolUpdate.ToolCallId;
                    }

                    if (!string.IsNullOrEmpty(toolUpdate.FunctionName))
                    {
                        acc.Name = toolUpdate.FunctionName;
                    }

                    if (toolUpdate.FunctionArgumentsUpdate is { } argsUpdate)
                    {
                        acc.Arguments.Append(argsUpdate.ToString());
                    }
                }
            }
        }
        catch (IOException ex)
        {
            cut = ex;
        }

        // 書き終えた目印は終了理由だけ：[DONE] はエラーの後にも送るサーバーがあり、接続を閉じて終わりを示すサーバーでは
        // 途中の切断が例外にならない。終了理由の後に来るのは使用量だけなので、届いていれば後の切断は構わない
        if (finishReason is not { } reason)
        {
            // 利用者の中断で接続が閉じた場合は、失敗でなく中断として扱う（ふつうは SDK が先に中断を知らせる。
            // 失敗と中断が重なる一瞬への備えで、確かに起こす手が無いのでテストは守っていない）
            cancellationToken.ThrowIfCancellationRequested();
            throw new ChatResponseInterruptedException(cut, fromLocalServer: true);
        }

        return new ChatAssistantTurn(
            textBuilder.ToString(),
            BuildToolCalls(toolCalls.Values),
            ToResponseEnd(reason, outputTokens)
        );
    }

    /// <summary>チャンクが互換のサーバーのエラーを運んでいれば <see cref="ChatResponseFailedException"/> を投げる</summary>
    /// <remarks>
    /// <para>
    /// 途中のエラーは HTTP 200 のストリームの中を <c>{"error":…}</c> の形で流れ、SDK は例外にせず中身の無い更新として渡す。
    /// 読まないと、途中で止まった応答が成功に見える。
    /// </para>
    /// <para>
    /// 値が null の <c>error</c> の欄は、普通のチャンクにも付くことがあるのでエラーと読まない。コードは渡さない
    /// （案内の文が OpenAI のコードとして読み、接続先を取り違えて見せる）。
    /// </para>
    /// </remarks>
    private static void ThrowIfServerError(StreamingChatCompletionUpdate update)
    {
        // SDK の型に無い欄を読む口は、SDK が評価目的の印を付けている。使うのはここだけにする
#pragma warning disable SCME0001
        if (!update.Patch.TryGetJson("$.error"u8, out var json))
        {
            return;
        }
#pragma warning restore SCME0001

        using var document = JsonDocument.Parse(json);
        var error = document.RootElement;

        if (error.ValueKind == JsonValueKind.Null)
        {
            return;
        }

        var text =
            error.ValueKind == JsonValueKind.Object
            && error.TryGetProperty("message", out var value)
                ? value
                : error;

        throw new ChatResponseFailedException(
            code: null,
            text.ValueKind == JsonValueKind.String ? text.GetString() : null
        );
    }

    /// <summary>
    /// OpenAI の finish_reason を中立な終わり方へ読み替える
    /// </summary>
    internal static ChatResponseEnd ToResponseEnd(ChatFinishReason finishReason, long? outputTokens)
    {
        var (raw, kind) = finishReason switch
        {
            ChatFinishReason.Stop => ("stop", ChatStopKind.Normal),
            ChatFinishReason.ToolCalls => ("tool_calls", ChatStopKind.Normal),
            ChatFinishReason.FunctionCall => ("function_call", ChatStopKind.Normal),
            ChatFinishReason.Length => ("length", ChatStopKind.OutputLimit),
            ChatFinishReason.ContentFilter => ("content_filter", ChatStopKind.Refused),
            _ => (finishReason.ToString(), ChatStopKind.Other),
        };

        return new ChatResponseEnd(raw, kind, outputTokens, Array.Empty<string>());
    }

    /// <summary>index 順に組み立てたツール呼び出しを、中立なツール呼び出し要求へ変換する</summary>
    /// <remarks>
    /// 名前の無い呼び出しは実行できないため捨てる。ID の無い呼び出し（ローカルの OpenAI 互換サーバーに
    /// ストリーミングで ID を付けない実装がある）は捨てずに ID を合成する。合成した ID はアシスタントの
    /// tool_calls とツール結果の両方で同じ値が使われる。ターンをまたいで同じ ID が履歴に並ぶと、サーバーに
    /// よってはツール結果の突き合わせを誤るため、連番でなく GUID で作る。
    /// </remarks>
    internal static List<ChatToolCallRequest> BuildToolCalls(
        IEnumerable<ToolCallAccumulator> accumulators
    ) =>
        accumulators
            .Where(acc => !string.IsNullOrEmpty(acc.Name))
            .Select(acc => new ChatToolCallRequest(
                string.IsNullOrEmpty(acc.Id) ? $"call_{Guid.NewGuid():N}" : acc.Id,
                acc.Name!,
                // 小型モデルは壊れた引数 JSON を出すことがあるため、直せる壊れ方はここで修復して
                // ツールホストへ渡す（修復不能なら原文のまま＝ホストが解析エラーを返しリトライさせる）
                ToolArgumentJson.NormalizeForExecution(acc.Arguments.ToString())
            ))
            .ToList();

    /// <summary>接続設定から ChatClient を生成する</summary>
    private ChatClient CreateClient()
    {
        var connection = _connectionProvider();
        var endpoint = new Uri(connection.ResolveEndpoint());
        return new ChatClient(
            model: connection.Model,
            credential: new ApiKeyCredential(connection.ResolveApiKey()),
            options: new OpenAIClientOptions { Endpoint = endpoint }
        );
    }

    /// <summary>中立な履歴項目を OpenAI SDK の ChatMessage へ変換する</summary>
    internal static ChatMessage ToChatMessage(ChatHistoryItem item) =>
        item.Role switch
        {
            ChatHistoryRole.System => new SystemChatMessage(item.Text),
            ChatHistoryRole.User => ToUserMessage(item),
            ChatHistoryRole.Tool => new ToolChatMessage(item.ToolCallId ?? string.Empty, item.Text),
            _ => ToAssistantMessage(item),
        };

    /// <summary>
    /// ユーザー履歴項目を UserChatMessage へ変換する。画像添付は image コンテンツパート
    /// （バイト列 + MIME）として積み、テキスト添付は本文末尾へインライン展開する
    /// </summary>
    /// <remarks>
    /// PDF は添付対象外（<see cref="ChatCompletionsTurnDriver"/> の AttachmentSupport に Pdf を含めない）。
    /// 根拠: OpenAI .NET SDK 2.10.0 の <c>ChatMessageContentPart.CreateFilePart</c> は実験的属性
    /// （OPENAI001＝「評価目的のみ・将来変更/削除の可能性」）でコンパイルエラーになる不安定 API のため、
    /// PDF ファイル入力は本フェーズでは組み立てない。画像パート（CreateImagePart(bytes, mediaType)）は安定 API。
    /// </remarks>
    internal static UserChatMessage ToUserMessage(ChatHistoryItem item)
    {
        // テキスト添付は本文へインライン展開する（履歴再送でも同じ本文に再構築される）
        var effectiveText = TextAttachmentInliner.BuildEffectiveText(item.Text, item.Attachments);

        var images =
            item.Attachments?.Where(a => a.Kind == ChatAttachmentKind.Image).ToList()
            ?? new List<ChatAttachment>();

        if (images.Count == 0)
        {
            return new UserChatMessage(effectiveText);
        }

        var parts = new List<ChatMessageContentPart>();

        foreach (var image in images)
        {
            parts.Add(
                ChatMessageContentPart.CreateImagePart(
                    BinaryData.FromBytes(image.Data),
                    image.MediaType
                )
            );
        }

        if (!string.IsNullOrEmpty(effectiveText))
        {
            parts.Add(ChatMessageContentPart.CreateTextPart(effectiveText));
        }

        return new UserChatMessage(parts);
    }

    /// <summary>アシスタント履歴項目を、ツール呼び出し・テキストを保持した AssistantChatMessage へ変換する</summary>
    internal static AssistantChatMessage ToAssistantMessage(ChatHistoryItem item)
    {
        if (item.ToolCalls is not { Count: > 0 })
        {
            return new AssistantChatMessage(item.Text);
        }

        var toolCalls = item.ToolCalls.Select(tc =>
            ChatToolCall.CreateFunctionToolCall(
                tc.Id,
                tc.Name,
                // 履歴へは有効な JSON だけを積む。壊れた引数をそのまま再送すると、履歴を検証する
                // プロバイダー（Ollama の OpenAI 互換層等）が以後の全要求を HTTP 400 で拒否し、
                // 会話が恒久的に使用不能になる（解析エラーはツール結果として既にモデルへ伝わっている）
                BinaryData.FromString(ToolArgumentJson.SanitizeForHistory(tc.ArgumentsJson))
            )
        );

        var message = new AssistantChatMessage(toolCalls);

        if (!string.IsNullOrEmpty(item.Text))
        {
            message.Content.Add(ChatMessageContentPart.CreateTextPart(item.Text));
        }

        return message;
    }

    /// <summary>ストリーム断片からツール呼び出しを index ごとに組み立てる作業用</summary>
    internal sealed class ToolCallAccumulator
    {
        /// <summary>ツール呼び出し ID</summary>
        public string? Id { get; set; }

        /// <summary>ツール名</summary>
        public string? Name { get; set; }

        /// <summary>引数 JSON（断片を連結する）</summary>
        public StringBuilder Arguments { get; } = new();
    }
}
