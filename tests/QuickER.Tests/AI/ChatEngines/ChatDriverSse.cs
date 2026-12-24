using System.Text;
using System.Text.Json;

namespace QuickER.Tests.AI.ChatEngines;

/// <summary>Anthropic の Messages API のストリーミングの応答（SSE）を組む</summary>
internal static class AnthropicSse
{
    /// <summary>台本を通信の形へ組む</summary>
    public static string Render(FakeResponse response)
    {
        var body = new StringBuilder();
        var index = 0;

        body.Append(
            Event(
                "message_start",
                """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-test","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":10,"output_tokens":1}}}"""
            )
        );

        if (!response.CallsFirst)
        {
            AppendTexts();
        }

        for (var i = 0; i < response.Calls.Count; i++)
        {
            var call = response.Calls[i];
            AppendBlock(
                $$$"""{"type":"tool_use","id":{{{Json(call.CallId)}}},"name":{{{Json(call.ToolName)}}},"input":{} }""",
                $$$"""{"type":"input_json_delta","partial_json":{{{Json(response.ArgumentsToSend(i))}}} }"""
            );
        }

        if (response.CallsFirst)
        {
            AppendTexts();
        }

        switch (response.End)
        {
            case FakeEnd.ErrorEvent or FakeEnd.FailedResponse:
                body.Append(Event("error", HttpError()));
                break;
            case FakeEnd.NoSignal or FakeEnd.ConnectionCut or FakeEnd.Hold:
                break;
            default:
                var reason = response switch
                {
                    { Refusal: not null } or { End: FakeEnd.Filtered } => "refusal",
                    { End: FakeEnd.OutputLimit } => "max_tokens",
                    { End: FakeEnd.ContextWindow } => "model_context_window_exceeded",
                    { End: FakeEnd.OtherReason } => "pause_turn",
                    { End: FakeEnd.NoReason } => null,
                    { Calls.Count: > 0 } => "tool_use",
                    _ => "end_turn",
                };
                body.Append(
                    Event(
                        "message_delta",
                        $$$"""{"type":"message_delta","delta":{"stop_reason":{{{Json(reason)}}},"stop_sequence":null},"usage":{"output_tokens":5}}"""
                    )
                );

                if (response.End != FakeEnd.CutAfterReason)
                {
                    body.Append(Event("message_stop", """{"type":"message_stop"}"""));
                }

                break;
        }

        return body.ToString();

        void AppendTexts()
        {
            // 拒否の専用の部品は無い（本文と終了理由で伝える）
            foreach (
                var text in response.Refusal is null
                    ? response.Texts
                    : [.. response.Texts, response.Refusal]
            )
            {
                AppendBlock(
                    """{"type":"text","text":""}""",
                    $$$"""{"type":"text_delta","text":{{{Json(text)}}} }"""
                );
            }
        }

        void AppendBlock(string start, string delta)
        {
            body.Append(
                Event(
                    "content_block_start",
                    $$$"""{"type":"content_block_start","index":{{{index}}},"content_block":{{{start}}} }"""
                )
            );
            body.Append(
                Event(
                    "content_block_delta",
                    $$$"""{"type":"content_block_delta","index":{{{index}}},"delta":{{{delta}}} }"""
                )
            );
            body.Append(
                Event(
                    "content_block_stop",
                    $$$"""{"type":"content_block_stop","index":{{{index}}} }"""
                )
            );
            index++;
        }
    }

    /// <summary>エラーの本文（HTTP のエラーとストリームの中のエラーで同じ形）</summary>
    public static string HttpError() =>
        $$$"""{"type":"error","error":{"type":"api_error","message":{{{Json(FakeResponse.ErrorMessage)}}} } }""";

    private static string Event(string name, string json) => $"event: {name}\ndata: {json}\n\n";

    private static string Json(string? value) => JsonSerializer.Serialize(value);
}

/// <summary>互換のサーバーが、HTTP 200 のストリームの中でエラーを伝える形</summary>
/// <param name="Id">形の名前（行の Id に使う）</param>
/// <param name="Sse">エラーの SSE の行（後に <c>[DONE]</c> を送るサーバーでは、それも含む）</param>
/// <param name="HasMessage">利用者へ見せるサーバーの文を持つか</param>
/// <param name="BeforeText">本文より前に来るか</param>
/// <param name="Readable"><c>error</c> の欄を持つか（持たない形は、終了理由が無いことだけで失敗と分かる）</param>
internal sealed record FakeServerError(
    string Id,
    string Sse,
    bool HasMessage = true,
    bool BeforeText = false,
    bool Readable = true
);

/// <summary>Chat Completions API（ローカル LLM）のストリーミングの応答（SSE）を組む</summary>
internal static class ChatCompletionsSse
{
    private const string Done = "data: [DONE]\n\n";

    /// <summary>途中のエラーの形（実在するサーバーの形と、<c>error</c> の値の形の残りの水準）</summary>
    /// <remarks>
    /// <para>
    /// 実在する形の出典は、Ollama v0.40.25 の <c>middleware/openai.go</c>、llama.cpp v1.2.0 の <c>tools/server/server-context.cpp</c>、
    /// vLLM v0.35.0 の <c>vllm/entrypoints/openai/chat_completion/serving.py</c>、LocalAI の <c>core/http/endpoints/openai/chat.go</c>、
    /// LM Studio は公開の報告の通信の記録（https://github.com/lmstudio-ai/lmstudio-bug-tracker/issues/2322）。
    /// </para>
    /// <para>エラーの後にも <c>[DONE]</c> を送るサーバーがあるので、<c>[DONE]</c> は成功の目印にならない。</para>
    /// </remarks>
    public static IReadOnlyList<FakeServerError> ServerErrors { get; } =
    [
        new(
            "ollama",
            $$$"""data: {"error":{"message":{{{Json(FakeResponse.ErrorMessage)}}},"type":"api_error","param":null,"code":null}}"""
                + "\n\n"
                + Done
        ),
        new(
            "llama-cpp",
            $$$"""data: {"error":{"code":500,"message":{{{Json(FakeResponse.ErrorMessage)}}},"type":"server_error"}}"""
                + "\n\n"
        ),
        new(
            "vllm",
            $$$"""data: {"error":{"message":{{{Json(FakeResponse.ErrorMessage)}}},"type":"InternalServerError","param":null,"code":500}}"""
                + "\n\n"
                + Done
        ),
        new(
            "lm-studio",
            "event: error\n"
                + $$$"""data: {"error":{"message":{{{Json(FakeResponse.ErrorMessage)}}}},"message":{{{Json(FakeResponse.ErrorMessage)}}}}"""
                + "\n\n",
            BeforeText: true
        ),
        new(
            "localai",
            $$$"""data: {"error":{"message":{{{Json(FakeResponse.ErrorMessage)}}},"type":"server_error","code":"server_error"}}"""
                + "\n\n"
                + Done
        ),
        new(
            "string",
            $$$"""data: {"error":{{{Json(FakeResponse.ErrorMessage)}}}}""" + "\n\n" + Done
        ),
        new("no-message", """data: {"error":{}}""" + "\n\n" + Done, HasMessage: false),
        new(
            "message-not-string",
            """data: {"error":{"message":42}}""" + "\n\n" + Done,
            HasMessage: false
        ),
        new("not-object", """data: {"error":["x"]}""" + "\n\n" + Done, HasMessage: false),
        new("with-reason", Chunk("{}", "stop", HttpErrorValue(null)) + Done),
        // error の欄を持たない古い版の形（Ollama v0.40.19 以前・vLLM v0.10.0 以前・llama.cpp b6000）
        new(
            "ollama-old",
            Chunk("""{"role":"assistant","content":""}""", null, null),
            Readable: false
        ),
        new(
            "vllm-old",
            $$$"""data: {"object":"error","message":{{{Json(FakeResponse.ErrorMessage)}}},"type":"BadRequestError","param":null,"code":400}"""
                + "\n\n"
                + Done,
            Readable: false
        ),
        new(
            "llama-cpp-old",
            $$$"""error: {"code":500,"message":{{{Json(FakeResponse.ErrorMessage)}}},"type":"server_error"}"""
                + "\n\n"
                + Done,
            Readable: false
        ),
    ];

    /// <summary>台本を通信の形へ組む</summary>
    public static string Render(FakeResponse response)
    {
        var body = new StringBuilder();

        if (!response.CallsFirst)
        {
            AppendTexts();
        }

        // ID と名前の断片 → 引数の断片
        for (var i = 0; i < response.Calls.Count; i++)
        {
            var call = response.Calls[i];
            body.Append(
                Chunk(
                    $$$"""{"role":"assistant","tool_calls":[{"index":{{{i}}},"id":{{{Json(call.CallId)}}},"type":"function","function":{"name":{{{Json(call.ToolName)}}},"arguments":""}}]}"""
                )
            );
            body.Append(
                Chunk(
                    $$$"""{"tool_calls":[{"index":{{{i}}},"function":{"arguments":{{{Json(response.ArgumentsToSend(i))}}} } }]}"""
                )
            );
        }

        if (response.CallsFirst)
        {
            AppendTexts();
        }

        switch (response.End)
        {
            case FakeEnd.ErrorEvent or FakeEnd.FailedResponse:
                body.Append(response.LocalErrorSse ?? $"data: {HttpError(response.ErrorCode)}\n\n");
                break;
            case FakeEnd.NoSignal or FakeEnd.ConnectionCut or FakeEnd.Hold:
                break;
            default:
                var reason = response switch
                {
                    { End: FakeEnd.OutputLimit or FakeEnd.ContextWindow } => "length",
                    { End: FakeEnd.Filtered } => "content_filter",
                    { End: FakeEnd.OtherReason } => "future_reason",
                    { End: FakeEnd.NoReason } => null,
                    { Calls.Count: > 0 } => "tool_calls",
                    _ => "stop",
                };
                body.Append(Chunk("{}", reason));

                if (response.End != FakeEnd.CutAfterReason)
                {
                    body.Append(Done);
                }

                break;
        }

        return body.ToString();

        string Chunk(string delta, string? finishReason = null) =>
            ChatCompletionsSse.Chunk(delta, finishReason, response.NullErrorField ? "null" : null);

        void AppendTexts()
        {
            foreach (var text in response.Texts)
            {
                body.Append(Chunk($$$"""{"role":"assistant","content":{{{Json(text)}}} }"""));
            }

            if (response.Refusal is not null)
            {
                body.Append(
                    Chunk($$$"""{"role":"assistant","refusal":{{{Json(response.Refusal)}}} }""")
                );
            }
        }
    }

    /// <summary>エラーの本文（HTTP のエラーとストリームの中のエラーで同じ形）</summary>
    public static string HttpError(string? code) => $"{{\"error\":{HttpErrorValue(code)}}}";

    private static string HttpErrorValue(string? code) =>
        $$$"""{"message":{{{Json(FakeResponse.ErrorMessage)}}},"type":"invalid_request_error","param":null,"code":{{{Json(code)}}}}""";

    /// <summary>チャンク 1 つ</summary>
    /// <param name="delta">差分（JSON）</param>
    /// <param name="finishReason">終了理由（まだ終わらないなら null）</param>
    /// <param name="error"><c>error</c> の欄の値（JSON。欄を付けないなら null）</param>
    private static string Chunk(string delta, string? finishReason, string? error) =>
        $$$"""data: {"id":"chatcmpl-1","object":"chat.completion.chunk","created":1,"model":"test-model","choices":[{"index":0,"delta":{{{delta}}},"finish_reason":{{{Json(finishReason)}}} }]"""
        + (error is null ? string.Empty : $",\"error\":{error}")
        + "}\n\n";

    private static string Json(string? value) => JsonSerializer.Serialize(value);
}

/// <summary>OpenAI の Responses API のストリーミングの応答（SSE）を組む</summary>
/// <remarks>
/// イベントの名前・必須の欄・項目の形の出典は OpenAI の公式の OpenAPI の定義（https://github.com/openai/openai-openapi）の
/// <c>ResponseStreamEvent</c>・<c>OutputItem</c>・<c>Response</c>。ドライバが読まない必須の欄とイベントも省かない。
/// ツールの呼び出しの <c>id</c>（項目の ID）と <c>call_id</c>（突き合わせの ID）は別の値にする。
/// </remarks>
internal static class ResponsesSse
{
    /// <summary>応答が報告する出力のトークン数</summary>
    public const int OutputTokens = 42;

    /// <summary>台本を通信の形へ組む</summary>
    public static string Render(FakeResponse response)
    {
        var body = new StringBuilder();
        var sequence = 0;
        var outputIndex = 0;

        Append("response.created", $"\"response\":{Response("in_progress", withUsage: false)}");
        Append("response.in_progress", $"\"response\":{Response("in_progress", withUsage: false)}");

        foreach (var encrypted in response.Reasoning)
        {
            var id = $"rs_{outputIndex}";
            // 書き始めの項目の暗号化した中身は、不完全なことがある
            AppendItem(Reasoning(id, "partial"), () => { }, Reasoning(id, encrypted));
        }

        if (!response.CallsFirst)
        {
            AppendMessages();
        }

        for (var i = 0; i < response.Calls.Count; i++)
        {
            var call = response.Calls[i];
            var id = $"fc_{outputIndex}";
            var arguments = response.ArgumentsToSend(i);
            var cut = response.LastCallCut && i == response.Calls.Count - 1;
            AppendItem(
                FunctionCall(id, "in_progress", call, string.Empty),
                () =>
                {
                    Append(
                        "response.function_call_arguments.delta",
                        $"\"item_id\":{Json(id)},\"output_index\":{outputIndex},\"delta\":{Json(arguments)}"
                    );

                    if (!cut)
                    {
                        Append(
                            "response.function_call_arguments.done",
                            $"\"item_id\":{Json(id)},\"output_index\":{outputIndex},\"name\":{Json(call.ToolName)},\"arguments\":{Json(arguments)}"
                        );
                    }
                },
                // 上限で切れた呼び出しは書き終わりのイベントが来ない形、ほかの理由では未完の印で書き終わる形を流す
                cut && response.End is FakeEnd.OutputLimit or FakeEnd.ContextWindow
                    ? null
                    : FunctionCall(id, cut ? "incomplete" : "completed", call, arguments)
            );
        }

        if (response.CallsFirst)
        {
            AppendMessages();
        }

        switch (response.End)
        {
            case FakeEnd.Normal or FakeEnd.CutAfterReason:
                Append("response.completed", $"\"response\":{Response("completed")}");
                break;
            case FakeEnd.OutputLimit or FakeEnd.ContextWindow:
                AppendIncomplete("""{"reason":"max_output_tokens"}""");
                break;
            case FakeEnd.Filtered:
                AppendIncomplete("""{"reason":"content_filter"}""");
                break;
            case FakeEnd.OtherReason:
                AppendIncomplete("""{"reason":"max_messages"}""");
                break;
            case FakeEnd.NoReason:
                AppendIncomplete("null");
                break;
            case FakeEnd.ErrorEvent:
                Append(
                    "error",
                    $"\"code\":{Json(response.ErrorCode)},\"message\":{Json(FakeResponse.ErrorMessage)},\"param\":null"
                );
                break;
            case FakeEnd.FailedResponse:
                Append(
                    "response.failed",
                    $"\"response\":{Response("failed", error: $"{{\"code\":{Json(response.ErrorCode)},\"message\":{Json(FakeResponse.ErrorMessage)}}}", withUsage: false)}"
                );
                break;
        }

        return body.ToString();

        void AppendIncomplete(string details) =>
            Append(
                "response.incomplete",
                $"\"response\":{Response("incomplete", incompleteDetails: details)}"
            );

        void AppendMessages()
        {
            for (var i = 0; i < response.Texts.Count; i++)
            {
                // ツールの呼び出しが続く本文と最後でない本文は途中の説明、最後の本文は答え
                var phase =
                    response.Calls.Count > 0 || i < response.Texts.Count - 1
                        ? "commentary"
                        : "final_answer";
                AppendMessage("output_text", "text", response.Texts[i], phase);
            }

            if (response.Refusal is not null)
            {
                AppendMessage("refusal", "refusal", response.Refusal, "final_answer");
            }
        }

        void AppendMessage(string partType, string field, string text, string phase)
        {
            var id = $"msg_{outputIndex}";
            var at = $"\"item_id\":{Json(id)},\"output_index\":{outputIndex},\"content_index\":0";
            var isText = partType == "output_text";
            var extra = isText ? ",\"logprobs\":[]" : string.Empty;

            AppendItem(
                Message(id, "in_progress", string.Empty, phase),
                () =>
                {
                    Append("response.content_part.added", $"{at},\"part\":{Part(string.Empty)}");

                    // 断片は 2 つに分けて送る（同じ項目の断片の間に空行を挟まないことを見る）
                    var half = text.Length / 2;

                    foreach (var delta in new[] { text[..half], text[half..] })
                    {
                        Append(
                            $"response.{partType}.delta",
                            $"{at},\"delta\":{Json(delta)}{extra}"
                        );
                    }

                    Append($"response.{partType}.done", $"{at},\"{field}\":{Json(text)}{extra}");
                    Append("response.content_part.done", $"{at},\"part\":{Part(text)}");
                },
                Message(id, "completed", Part(text), phase)
            );

            string Part(string value) =>
                isText
                    ? $"{{\"type\":\"output_text\",\"text\":{Json(value)},\"annotations\":[],\"logprobs\":[]}}"
                    : $"{{\"type\":\"refusal\",\"refusal\":{Json(value)}}}";
        }

        void AppendItem(string added, Action content, string? done)
        {
            Append(
                "response.output_item.added",
                $"\"output_index\":{outputIndex},\"item\":{added}"
            );
            content();

            if (done is not null)
            {
                Append(
                    "response.output_item.done",
                    $"\"output_index\":{outputIndex},\"item\":{done}"
                );
            }

            outputIndex++;
        }

        void Append(string type, string fields) =>
            body.Append(
                $"event: {type}\ndata: {{\"type\":{Json(type)},\"sequence_number\":{sequence++},{fields}}}\n\n"
            );
    }

    private static string Reasoning(string id, string? encrypted) =>
        $"{{\"id\":{Json(id)},\"type\":\"reasoning\",\"summary\":[]"
        + (
            encrypted == FakeResponse.ReasoningWithoutField
                ? "}"
                : $",\"encrypted_content\":{Json(encrypted)}}}"
        );

    private static string FunctionCall(string id, string status, FakeCall call, string arguments) =>
        $"{{\"id\":{Json(id)},\"type\":\"function_call\",\"status\":{Json(status)},\"call_id\":{Json(call.CallId)},\"name\":{Json(call.ToolName)},\"arguments\":{Json(arguments)}}}";

    private static string Message(string id, string status, string part, string phase) =>
        $"{{\"id\":{Json(id)},\"type\":\"message\",\"status\":{Json(status)},\"role\":\"assistant\",\"phase\":{Json(phase)},\"content\":[{part}]}}";

    private static string Response(
        string status,
        string error = "null",
        string incompleteDetails = "null",
        bool withUsage = true
    )
    {
        var usage = withUsage
            ? $"{{\"input_tokens\":10,\"input_tokens_details\":{{\"cached_tokens\":0,\"cache_write_tokens\":0}},\"output_tokens\":{OutputTokens},\"output_tokens_details\":{{\"reasoning_tokens\":30}},\"total_tokens\":{OutputTokens + 10}}}"
            : "null";

        return $"{{\"id\":\"resp_1\",\"object\":\"response\",\"created_at\":1,\"status\":{Json(status)},\"error\":{error},\"incomplete_details\":{incompleteDetails},\"instructions\":null,\"max_output_tokens\":null,\"model\":\"test-model\",\"output\":[],\"parallel_tool_calls\":true,\"previous_response_id\":null,\"store\":false,\"temperature\":1,\"tool_choice\":\"auto\",\"tools\":[],\"top_p\":1,\"usage\":{usage},\"metadata\":{{}}}}";
    }

    private static string Json(string? value) => JsonSerializer.Serialize(value);
}
