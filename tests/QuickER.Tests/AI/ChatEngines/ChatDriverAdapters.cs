using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using OpenAI.Chat;
using QuickER.AI;
using QuickER.AI.Chat;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.ChatEngines;

/// <summary>API キー接続のドライバの軸の値ごとのアダプタ（偽のサーバーの通信の形と、ドライバが送った要求の射影）</summary>
/// <remarks>
/// 発話の射影の書式：1 要素＝送る内容の 1 部分。<c>string:{本文}</c>（Anthropic の文字列の content）・<c>text:{本文}</c>（テキストの部分）・
/// <c>image:{メディアの型}:{Base64}</c>（画像の部分）・<c>document:{Base64}</c>（PDF の部分）。SDK の型と通信の形の違いはアダプタに閉じ込め、
/// アダプタの中で軸の値を名指しして分岐しない。
/// </remarks>
internal abstract class ChatDriverAdapter : IMatrixAdapter
{
    /// <summary>軸の値（ドライバの型の名前）</summary>
    public abstract string AxisValue { get; }

    /// <summary>偽のサーバーへつないだ本物のドライバを作る</summary>
    /// <param name="baseUrl">偽のサーバーの基底 URL</param>
    public abstract IChatTurnDriver CreateDriver(string baseUrl);

    /// <summary>応答の台本を、ストリーミングの応答（SSE）の本文へ組む</summary>
    /// <param name="response">台本</param>
    public abstract string Render(FakeResponse response);

    /// <summary>HTTP のエラーの本文を組む</summary>
    /// <param name="code">エラーのコード（コードを持たない通信の形では使わない）</param>
    public abstract string RenderHttpError(string? code);

    /// <summary>利用者の発話の履歴項目を、ドライバが送る形へ変えて射影する</summary>
    /// <param name="item">利用者の発話の履歴項目</param>
    /// <param name="cancellationToken">取り消し</param>
    public abstract Task<IReadOnlyList<string>> ProjectUserMessageAsync(
        ChatHistoryItem item,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// ドライバが送った要求の本文（JSON）のメッセージ列を射影する。1 要素＝送る内容の 1 部分：<c>user</c>（利用者の本文）・
    /// <c>assistant</c>（アシスタントの本文）・<c>tool_call:{ID}:{ツール名}</c>・<c>tool_result:{ID}</c>。システムの指示は射影しない
    /// </summary>
    /// <param name="json">要求の本文</param>
    public abstract IReadOnlyList<string> ProjectRequest(string json);
}

/// <summary>Anthropic のドライバ（<see cref="AnthropicChatTurnDriver.ToUserParam"/>）</summary>
internal sealed class AnthropicDriverAdapter : ChatDriverAdapter
{
    /// <inheritdoc/>
    public override string AxisValue => nameof(AnthropicChatTurnDriver);

    /// <inheritdoc/>
    /// <remarks>製品の internal のクライアントの差し込み口から、接続先を偽のサーバーへ向ける。</remarks>
    public override IChatTurnDriver CreateDriver(string baseUrl) =>
        new AnthropicChatTurnDriver(
            () => new AnthropicChatConnection("test-key", "claude-test"),
            ErDesignProfile.ErDesign,
            connection => new AnthropicClient
            {
                ApiKey = connection.ApiKey,
                BaseUrl = baseUrl,
                MaxRetries = 0,
            }
        );

    /// <inheritdoc/>
    public override string Render(FakeResponse response) => AnthropicSse.Render(response);

    /// <inheritdoc/>
    public override string RenderHttpError(string? code) => AnthropicSse.HttpError();

    /// <inheritdoc/>
    public override Task<IReadOnlyList<string>> ProjectUserMessageAsync(
        ChatHistoryItem item,
        CancellationToken cancellationToken
    )
    {
        var content = AnthropicChatTurnDriver.ToUserParam(item).Content;

        if (content.Value is string text)
        {
            return Task.FromResult<IReadOnlyList<string>>([$"string:{text}"]);
        }

        return Task.FromResult<IReadOnlyList<string>>(
            ((IReadOnlyList<ContentBlockParam>)content.Value!)
                .Select(block =>
                    block.Value switch
                    {
                        ImageBlockParam { Source.Value: Base64ImageSource source } =>
                            $"image:{source.MediaType.Value()}:{source.Data}",
                        DocumentBlockParam { Source.Value: Base64PdfSource source } =>
                            $"document:{source.Data}",
                        TextBlockParam textBlock => $"text:{textBlock.Text}",
                        var other => $"other:{other?.GetType().Name}",
                    }
                )
                .ToList()
        );
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> ProjectRequest(string json)
    {
        using var document = JsonDocument.Parse(json);
        var parts = new List<string>();

        foreach (var message in document.RootElement.GetProperty("messages").EnumerateArray())
        {
            var role = message.GetProperty("role").GetString();
            var content = message.GetProperty("content");

            if (content.ValueKind == JsonValueKind.String)
            {
                parts.Add($"{role}");
                continue;
            }

            foreach (var block in content.EnumerateArray())
            {
                parts.Add(
                    block.GetProperty("type").GetString() switch
                    {
                        "tool_use" =>
                            $"tool_call:{block.GetProperty("id").GetString()}:{block.GetProperty("name").GetString()}",
                        "tool_result" =>
                            $"tool_result:{block.GetProperty("tool_use_id").GetString()}",
                        _ => $"{role}",
                    }
                );
            }
        }

        return parts;
    }
}

/// <summary>Chat Completions のドライバ（ローカル LLM。<see cref="ChatCompletionsTurnDriver.ToUserMessage"/>）</summary>
internal sealed class ChatCompletionsDriverAdapter : ChatDriverAdapter
{
    /// <inheritdoc/>
    public override string AxisValue => nameof(ChatCompletionsTurnDriver);

    /// <inheritdoc/>
    /// <remarks>接続のエンドポイントの上書き（ローカル LLM の正規の設定）で、偽のサーバーへ向ける。</remarks>
    public override IChatTurnDriver CreateDriver(string baseUrl) =>
        new ChatCompletionsTurnDriver(
            () =>
                new OpenAiChatConnection(
                    AiProvider.LocalLlm,
                    string.Empty,
                    "test-model",
                    $"{baseUrl}/v1"
                ),
            ErDesignProfile.ErDesign
        );

    /// <inheritdoc/>
    public override string Render(FakeResponse response) => ChatCompletionsSse.Render(response);

    /// <inheritdoc/>
    public override string RenderHttpError(string? code) => ChatCompletionsSse.HttpError(code);

    /// <inheritdoc/>
    public override Task<IReadOnlyList<string>> ProjectUserMessageAsync(
        ChatHistoryItem item,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<IReadOnlyList<string>>(
            ChatCompletionsTurnDriver
                .ToUserMessage(item)
                .Content.Select(part =>
                    part.Kind switch
                    {
                        ChatMessageContentPartKind.Image =>
                            $"image:{part.ImageBytesMediaType}:{Convert.ToBase64String(part.ImageBytes.ToArray())}",
                        ChatMessageContentPartKind.Text => $"text:{part.Text}",
                        var other => $"other:{other}",
                    }
                )
                .ToList()
        );

    /// <inheritdoc/>
    public override IReadOnlyList<string> ProjectRequest(string json)
    {
        using var document = JsonDocument.Parse(json);
        var parts = new List<string>();

        foreach (var message in document.RootElement.GetProperty("messages").EnumerateArray())
        {
            var role = message.GetProperty("role").GetString();

            switch (role)
            {
                case "system":
                    break;
                case "tool":
                    parts.Add($"tool_result:{message.GetProperty("tool_call_id").GetString()}");
                    break;
                case "assistant":
                    if (
                        message.TryGetProperty("content", out var content)
                        && content.ValueKind is not JsonValueKind.Null
                        && !(
                            content.ValueKind == JsonValueKind.String
                            && content.GetString() == string.Empty
                        )
                    )
                    {
                        parts.Add("assistant");
                    }

                    if (message.TryGetProperty("tool_calls", out var toolCalls))
                    {
                        parts.AddRange(
                            toolCalls
                                .EnumerateArray()
                                .Select(call =>
                                    $"tool_call:{call.GetProperty("id").GetString()}:{call.GetProperty("function").GetProperty("name").GetString()}"
                                )
                        );
                    }

                    break;
                default:
                    parts.Add($"{role}");
                    break;
            }
        }

        return parts;
    }
}

/// <summary>OpenAI の Responses のドライバ</summary>
/// <remarks>SDK の評価目的の型を製品のドライバの外へ出さないため、送った要求の本文（JSON）だけを読む。</remarks>
internal sealed class OpenAiResponsesDriverAdapter : ChatDriverAdapter
{
    private const string DataUrlPrefix = "data:";

    /// <inheritdoc/>
    public override string AxisValue => nameof(OpenAiResponsesTurnDriver);

    /// <inheritdoc/>
    /// <remarks>
    /// 接続のエンドポイントの上書きで、偽のサーバーへ向ける（製品の画面は OpenAI では上書きを渡さない）。
    /// </remarks>
    public override IChatTurnDriver CreateDriver(string baseUrl) =>
        new OpenAiResponsesTurnDriver(
            () =>
                new OpenAiChatConnection(
                    AiProvider.OpenAI,
                    "test-key",
                    "test-model",
                    $"{baseUrl}/v1"
                ),
            ErDesignProfile.ErDesign
        );

    /// <inheritdoc/>
    public override string Render(FakeResponse response) => ResponsesSse.Render(response);

    /// <inheritdoc/>
    /// <remarks>HTTP のエラーの本文は Chat Completions と同じ形。</remarks>
    public override string RenderHttpError(string? code) => ChatCompletionsSse.HttpError(code);

    /// <inheritdoc/>
    public override async Task<IReadOnlyList<string>> ProjectUserMessageAsync(
        ChatHistoryItem item,
        CancellationToken cancellationToken
    )
    {
        await using var server = await LoopbackSseServer.StartAsync(
            new FakeLeg(this, item.Text, [FakeResponse.Text("done")]),
            interrupt: null,
            cancellationToken
        );
        await CreateDriver(server.BaseUrl).RunAsync([item], _ => { }, cancellationToken);
        using var document = JsonDocument.Parse(server.Requests.Single().Body);

        return document
            .RootElement.GetProperty("input")
            .EnumerateArray()
            .Single()
            .GetProperty("content")
            .EnumerateArray()
            .Select(part =>
                part.GetProperty("type").GetString() switch
                {
                    "input_text" => $"text:{part.GetProperty("text").GetString()}",
                    // data:{メディアの型};base64,{Base64}
                    "input_image"
                        when part.GetProperty("image_url").GetString() is { } url
                            && url.StartsWith(DataUrlPrefix, StringComparison.Ordinal) =>
                        $"image:{url[DataUrlPrefix.Length..].Replace(";base64,", ":", StringComparison.Ordinal)}",
                    var other => $"other:{other}",
                }
            )
            .ToList();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 推論の項目は <c>reasoning:{暗号化した中身}</c>、本文の段階は <c>assistant:{phase}</c>。サーバーの項目をそのまま戻したものは、
    /// 末尾に項目の ID（<c>#{id}</c>）が付く（組み立てた項目には付かない）。
    /// </remarks>
    public override IReadOnlyList<string> ProjectRequest(string json)
    {
        using var document = JsonDocument.Parse(json);

        return document
            .RootElement.GetProperty("input")
            .EnumerateArray()
            .Where(item => Text(item, "role") != "developer")
            .Select(item =>
                Text(item, "type") switch
                {
                    "message" when Text(item, "phase") is { } phase =>
                        $"{Text(item, "role")}:{phase}",
                    "message" => $"{Text(item, "role")}",
                    "reasoning" => $"reasoning:{Text(item, "encrypted_content")}",
                    "function_call" => $"tool_call:{Text(item, "call_id")}:{Text(item, "name")}",
                    "function_call_output" => $"tool_result:{Text(item, "call_id")}",
                    var other => $"other:{other}",
                } + (Text(item, "id") is { } id ? $"#{id}" : string.Empty)
            )
            .ToList();

        static string? Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
    }
}

/// <summary>API キー接続のドライバの軸（正本＝QuickER.AI の <see cref="IChatTurnDriver"/> の具象の型の名前）</summary>
internal static class ChatDriverAxis
{
    /// <summary>軸の名前</summary>
    public const string Name = "ChatDriver";

    /// <summary>正本（QuickER.AI の <see cref="IChatTurnDriver"/> を実装する具象の型の名前・序数順）</summary>
    public static IReadOnlyList<string> Names { get; } =
        typeof(IChatTurnDriver)
            .Assembly.GetTypes()
            .Where(type =>
                type is { IsClass: true, IsAbstract: false }
                && typeof(IChatTurnDriver).IsAssignableFrom(type)
            )
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>軸</summary>
    public static MatrixAxis<ChatDriverAdapter> Axis { get; } =
        new(
            Name,
            Names,
            [
                new AnthropicDriverAdapter(),
                new ChatCompletionsDriverAdapter(),
                new OpenAiResponsesDriverAdapter(),
            ],
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [nameof(ProviderRoutingTurnDriver)] =
                    "プロバイダーごとに OpenAI / ローカル LLM / Anthropic のドライバへ振り分けるだけで、送る形へ変えない（振り分けは ProviderRoutingTurnDriverTests が持つ）",
            }
        );
}
