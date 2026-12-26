using System.Text;
using System.Text.RegularExpressions;
using QuickER.AI;
using QuickER.AI.Resources;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.ChatEngines;

/// <summary>ドライバの表の行の入力（ドライバの送る形を射影する手順と、ドライバごとの射影の期待）</summary>
/// <param name="Project">ドライバのアダプタを受けて、送る形を射影する（利用者の発話の変換・ツールの往復の 2 回目の要求）</param>
/// <param name="Expected">ドライバ（軸の値）→ 射影の期待（要素ごとのパターン。<c>*</c> だけが任意の文字列）</param>
internal sealed record ChatDriverCase(
    Func<ChatDriverAdapter, CancellationToken, Task<IReadOnlyList<string>>> Project,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Expected
);

/// <summary>
/// API キー接続のドライバの表：同じ利用者の発話（添付の形）と、偽のサーバーとの同じ会話を全ドライバへ流し、送る形と利用者から見た結末を照合する
/// </summary>
/// <remarks>
/// <para>
/// 期待の違い（Anthropic は PDF を document で送る・ほかは PDF を送らない・Anthropic は添付の無い本文を文字列で送る）は
/// 製品の添付の範囲（<see cref="AttachmentSupportResolver.ForApiKeyProvider"/>）と SDK の形から来る。期待は要素の数と並びまで厳密に照合し、
/// 見ない部分だけを <c>*</c> にする。
/// </para>
/// <para>
/// 会話の行は、本物のエンジンとドライバを偽のサーバーへつないで流す（<see cref="ChatDriverConversation"/>）。サーバーが付けた
/// ツールの呼び出しの ID が次の要求の呼び出しと結果の両方へ戻ること・応答の終わり方ごとの結末・応答の途中の失敗・
/// 接続先を替えて続けた会話の要求・断られた発話と中断した発話の後に続けた会話の要求を照合する。
/// </para>
/// </remarks>
internal static class ChatDriverRows
{
    private const string Anthropic = nameof(AnthropicChatTurnDriver);
    private const string Chat = nameof(ChatCompletionsTurnDriver);
    private const string Responses = nameof(OpenAiResponsesTurnDriver);

    private const string Prompt = "Book のテーブルを追加して";

    private static readonly byte[] Png = FakeImage.Data;
    private static readonly byte[] Pdf = "%PDF-1.7"u8.ToArray();

    /// <summary>行の表</summary>
    public static ScenarioTable<ChatDriverCase> Table =>
        new(
            EngineIds.Ai,
            [
                Row(
                    "user-no-attachments",
                    "添付の無い発話は本文だけで送る（Anthropic は文字列の content）",
                    User("こんにちは"),
                    anthropic: ["string:こんにちは"],
                    others: ["text:こんにちは"]
                ),
                Row(
                    "user-image",
                    "画像の添付は画像の部分（Base64・メディアの型）と本文で送る",
                    User("この図を参考に", Image("figure.png")),
                    anthropic: [$"image:ImagePng:{Base64(Png)}", "text:*"],
                    others: [$"image:image/png:{Base64(Png)}", "text:*"]
                ),
                Row(
                    "user-pdf",
                    "PDF の添付は Anthropic では document の部分で送り、ほかでは送らない（本文だけ）",
                    User("この仕様書に沿って", PdfOf("spec.pdf")),
                    anthropic: [$"document:{Base64(Pdf)}", "text:*"],
                    others: ["text:*"]
                ),
                Row(
                    "user-text-attachment",
                    "テキストの添付は本文へインラインで展開し、部分を作らない",
                    User("この要件で", Text("req.md", "要件A\n要件B")),
                    anthropic: ["string:*この要件で*Attached file: req.md*要件A*"],
                    others: ["text:*この要件で*Attached file: req.md*要件A*"]
                ),
                Row(
                    "user-image-and-text",
                    "画像とテキストの添付は、画像の部分と、テキストをインラインで展開した本文で送る",
                    User("両方見て", Image("f.png"), Text("m.txt", "メモ本文")),
                    anthropic:
                    [
                        $"image:ImagePng:{Base64(Png)}",
                        "text:*両方見て*Attached file: m.txt*メモ本文*",
                    ],
                    others:
                    [
                        $"image:image/png:{Base64(Png)}",
                        "text:*両方見て*Attached file: m.txt*メモ本文*",
                    ]
                ),
                Row(
                    "user-pdf-and-text",
                    "PDF とテキストの添付は、Anthropic では document の部分とインラインの本文、ほかではインラインの本文だけで送る",
                    User("両方参照", PdfOf("s.pdf"), Text("n.txt", "補足メモ")),
                    anthropic:
                    [
                        $"document:{Base64(Pdf)}",
                        "text:*両方参照*Attached file: n.txt*補足メモ*",
                    ],
                    others: ["text:*両方参照*Attached file: n.txt*補足メモ*"]
                ),
                TalkRow(
                    "tool-call-id-round-trips",
                    "サーバーが付けたツールの呼び出しの ID を、ストリームから読み取り、ツールを実行した後の要求でアシスタントのツールの呼び出しと"
                        + "ツールの結果の両方へそのまま戻す（ID を落とすと、サーバーがツールの結果を呼び出しへ突き合わせられない）",
                    [FakeResponse.Call(AddBook), FakeResponse.Text("done")],
                    SecondRequest,
                    all:
                    [
                        "user",
                        "tool_call:call_server_1:add_entity",
                        "tool_result:call_server_1",
                        "executed:add_entity:*Book*",
                    ],
                    responses:
                    [
                        "user",
                        "tool_call:call_server_1:add_entity#fc_0",
                        "tool_result:call_server_1",
                        "executed:add_entity:*Book*",
                    ]
                ),
                TalkRow(
                    "output-items-round-trip",
                    "推論・途中の説明・2 つのツールの呼び出しを持つ応答は、Responses では項目を元の順のまま（暗号化した推論・本文の段階・項目の ID も）戻す",
                    [
                        new FakeResponse(["looking"], [AddBook, AddAuthor]) { Reasoning = ["ENC"] },
                        FakeResponse.Text("done"),
                    ],
                    SecondRequest,
                    all:
                    [
                        "user",
                        "assistant",
                        "tool_call:call_server_1:add_entity",
                        "tool_call:call_server_2:add_entity",
                        "tool_result:call_server_1",
                        "tool_result:call_server_2",
                        "executed:add_entity:*Book*",
                        "executed:add_entity:*Author*",
                    ],
                    responses:
                    [
                        "user",
                        "reasoning:ENC#rs_0",
                        "assistant:commentary#msg_1",
                        "tool_call:call_server_1:add_entity#fc_2",
                        "tool_call:call_server_2:add_entity#fc_3",
                        "tool_result:call_server_1",
                        "tool_result:call_server_2",
                        "executed:add_entity:*Book*",
                        "executed:add_entity:*Author*",
                    ]
                ),
                TalkRow(
                    "reasoning-without-content-is-dropped",
                    "暗号化した中身の無い推論の項目（値が null・欄なし）は戻さず、ほかの項目はそのまま戻す（会話を保存していないので、OpenAI の側でも復元できない）",
                    [
                        new FakeResponse([], [AddBook])
                        {
                            Reasoning = [null, FakeResponse.ReasoningWithoutField, "ENC"],
                        },
                        FakeResponse.Text("done"),
                    ],
                    SecondRequest,
                    all:
                    [
                        "user",
                        "tool_call:call_server_1:add_entity",
                        "tool_result:call_server_1",
                        "executed:*",
                    ],
                    responses:
                    [
                        "user",
                        "reasoning:ENC#rs_2",
                        "tool_call:call_server_1:add_entity#fc_3",
                        "tool_result:call_server_1",
                        "executed:*",
                    ]
                ),
                TalkRow(
                    "call-without-id",
                    "ID の無いツールの呼び出しには ID を補う。Responses でも項目のままでは戻さず、補った ID で組み立てる",
                    [
                        FakeResponse.Call(AddBook with { CallId = string.Empty }),
                        FakeResponse.Text("done"),
                    ],
                    SecondRequest,
                    all:
                    [
                        "user",
                        "tool_call:call_*:add_entity",
                        "tool_result:call_*",
                        "executed:add_entity:*Book*",
                    ],
                    // 空の ID をそのまま受け取って返す（今の振る舞い）
                    anthropic:
                    [
                        "user",
                        "tool_call::add_entity",
                        "tool_result:",
                        "executed:add_entity:*Book*",
                    ]
                ),
                TalkRow(
                    "call-without-name",
                    "名前の無いツールの呼び出しは捨てる。Responses でも項目のままでは戻さず、残りの呼び出しだけで組み立てる（捨てた呼び出しを戻すと、結果と突き合わない）",
                    [
                        FakeResponse.Call(AddBook, AddAuthor with { ToolName = string.Empty }),
                        FakeResponse.Text("done"),
                    ],
                    SecondRequest,
                    all:
                    [
                        "user",
                        "tool_call:call_server_1:add_entity",
                        "tool_result:call_server_1",
                        "executed:add_entity:*Book*",
                    ],
                    // 空の名前をそのまま受け取って実行する（今の振る舞い）
                    anthropic:
                    [
                        "user",
                        "tool_call:call_server_1:add_entity",
                        "tool_call:call_server_2:",
                        "tool_result:call_server_1",
                        "tool_result:call_server_2",
                        "executed:add_entity:*Book*",
                        "executed::*Author*",
                    ]
                ),
                TalkRow(
                    "request-shape",
                    "要求の道・最上位の欄・指示の置き場・ツールの厳密な扱い・ツールの引数の定義（Responses は保存しない指定と strict: false を明示し、"
                        + "指示を先頭の developer のメッセージで送る）",
                    [FakeResponse.Text("done")],
                    (_, log) => ChatRequestShape.Project(log[0].Requests[0]),
                    all: [],
                    anthropic:
                    [
                        "path:/v1/messages",
                        "keys:max_tokens,messages,model,stream,system,tools",
                        "first:user",
                        "store:-",
                        "strict:-",
                        "schemas:same",
                    ],
                    chat:
                    [
                        "path:/v1/chat/completions",
                        "keys:messages,model,stream,stream_options,tools",
                        "first:system",
                        "store:-",
                        "strict:-",
                        "schemas:same",
                    ],
                    responses:
                    [
                        "path:/v1/responses",
                        "keys:input,model,store,stream,tools",
                        "first:developer",
                        "store:false",
                        "strict:false",
                        "schemas:same",
                    ]
                ),
                .. ContinueRows(),
                .. EndRows(),
                .. FailureRows(),
                .. UnansweredRows(),
            ]
        );

    /// <summary>射影が期待のパターンの並びに当たるか（要素の数と並びまで）</summary>
    /// <param name="actual">射影</param>
    /// <param name="expected">要素ごとのパターン</param>
    public static bool Matches(IReadOnlyList<string> actual, IReadOnlyList<string> expected) =>
        actual.Count == expected.Count
        && actual
            .Zip(expected)
            .All(pair =>
                Regex.IsMatch(
                    pair.First,
                    "^" + Regex.Escape(pair.Second).Replace("\\*", ".*") + "$",
                    RegexOptions.Singleline | RegexOptions.CultureInvariant
                )
            );

    private static ScenarioRow<ChatDriverCase> Row(
        string id,
        string description,
        ChatHistoryItem item,
        IReadOnlyList<string> anthropic,
        IReadOnlyList<string> others
    ) =>
        new(
            id,
            null,
            description,
            new ChatDriverCase(
                (adapter, cancellationToken) =>
                    adapter.ProjectUserMessageAsync(item, cancellationToken),
                Expect(others, anthropic: anthropic)
            )
        );

    private static readonly FakeCall AddBook = new(
        "call_server_1",
        "add_entity",
        "{\"table_name\":\"Book\"}"
    );

    private static readonly FakeCall AddAuthor = new(
        "call_server_2",
        "add_entity",
        "{\"table_name\":\"Author\"}"
    );

    /// <summary>接続先を替えて続けた会話の行（始めたドライバごとに 1 行。同じドライバで続ける組も含む）</summary>
    /// <remarks>
    /// Responses で始めて Responses で続ける組だけが、サーバーの項目をそのまま戻す。ほかの組は本文とツールの呼び出しから組み立てる。
    /// </remarks>
    private static IEnumerable<ScenarioRow<ChatDriverCase>> ContinueRows()
    {
        IReadOnlyList<string> rebuilt =
        [
            "user",
            "assistant",
            "tool_call:call_server_1:add_entity",
            "tool_result:call_server_1",
            "assistant",
            "user",
        ];
        IReadOnlyList<string> returned =
        [
            "user",
            "reasoning:ENC#rs_0",
            "assistant:commentary#msg_1",
            "tool_call:call_server_1:add_entity#fc_2",
            "tool_result:call_server_1",
            "assistant:final_answer#msg_0",
            "user",
        ];

        foreach (var origin in new[] { Anthropic, Chat, Responses })
        {
            yield return new ScenarioRow<ChatDriverCase>(
                $"continue-from-{origin}",
                null,
                $"{origin} でツールを使った会話を続ける要求は、本文・ツールの呼び出し・結果を元の順で送る",
                new ChatDriverCase(
                    async (adapter, cancellationToken) =>
                    {
                        var log = await ChatDriverConversation.RunAsync(
                            [
                                new FakeLeg(
                                    ChatDriverAxis.Axis.Get(origin),
                                    Prompt,
                                    [
                                        new FakeResponse(["looking"], [AddBook])
                                        {
                                            Reasoning = ["ENC"],
                                        },
                                        FakeResponse.Text("done"),
                                    ]
                                ),
                                new FakeLeg(adapter, "続けて", [FakeResponse.Text("ok")]),
                            ],
                            cancellationToken
                        );

                        return adapter.ProjectRequest(log[1].Requests[0].Body);
                    },
                    Expect(rebuilt, responses: origin == Responses ? returned : rebuilt)
                )
            );
        }
    }

    /// <summary>応答の終わり方の行</summary>
    private static IEnumerable<ScenarioRow<ChatDriverCase>> EndRows()
    {
        var usage = ResponsesSse.OutputTokens;
        var unexpected = $"{Strings.Ai_Unexpected}*";

        yield return OutcomeRow(
            "end-completed",
            "書き終えた応答は成功で、出力のトークン数を控える",
            FakeResponse.Text("hello"),
            all: [],
            anthropic: ["turn:Normal:end_turn:5", "shown:hello", "ok"],
            chat: ["turn:Normal:stop:", "shown:hello", "ok"],
            responses: [$"turn:Normal:completed:{usage}", "shown:hello", "ok"]
        );
        yield return OutcomeRow(
            "end-completed-with-null-error",
            "普通のチャンクに値が null の error の欄が付いていても、エラーと読まずにツールを実行する",
            new FakeResponse(["hel"], [AddBook]) { NullErrorField = true },
            all: [],
            anthropic:
            [
                "turn:Normal:tool_use:5",
                "turn:Normal:*",
                "shown:heldone",
                "executed:add_entity:*Book*",
                "ok",
            ],
            chat:
            [
                "turn:Normal:tool_calls:",
                "turn:Normal:*",
                "shown:heldone",
                "executed:add_entity:*Book*",
                "ok",
            ],
            responses:
            [
                $"turn:Normal:completed:{usage}",
                "turn:Normal:*",
                "shown:heldone",
                "executed:add_entity:*Book*",
                "ok",
            ]
        );
        yield return OutcomeRow(
            "end-two-messages",
            "1 つの応答に本文の項目が 2 つあるとき、Responses は間に空行を入れて両方見せる",
            FakeResponse.Text("looking", "answer"),
            all: [],
            anthropic: ["turn:Normal:end_turn:5", "shown:lookinganswer", "ok"],
            chat: ["turn:Normal:stop:", "shown:lookinganswer", "ok"],
            responses: [$"turn:Normal:completed:{usage}", "shown:looking\n\nanswer", "ok"]
        );
        yield return OutcomeRow(
            "end-refusal",
            "拒否の文は、Responses では回答として見せて Refused で控える",
            FakeResponse.Text() with
            {
                Refusal = "I can't help",
            },
            all: [],
            anthropic: ["turn:Refused:refusal:5", "shown:I can't help", "ok"],
            chat: ["turn:Normal:stop:", "shown:", "ok"],
            responses: [$"turn:Refused:refusal:{usage}", "shown:I can't help", "ok"]
        );
        yield return OutcomeRow(
            "end-refusal-with-call",
            "拒否の文とツールの呼び出しが同じ応答にあれば、最後まで書き終えたと分かる接続先だけが実行する",
            new FakeResponse([], [AddBook]) { Refusal = "I can't help" },
            all: [],
            anthropic: ["turn:Refused:*", "shown:I can't help", Stopped("refusal")],
            chat:
            [
                "turn:Normal:*",
                "turn:Normal:*",
                "shown:done",
                "executed:add_entity:*Book*",
                "ok",
            ],
            responses:
            [
                "turn:Refused:*",
                "turn:Normal:*",
                "shown:I can't helpdone",
                "executed:add_entity:*Book*",
                "ok",
            ]
        );
        yield return OutcomeRow(
            "end-output-limit",
            "出力の上限で切れた本文は OutputLimit で控える",
            new FakeResponse(["hel"], [], FakeEnd.OutputLimit),
            all: [],
            anthropic: ["turn:OutputLimit:max_tokens:5", "shown:hel", "ok"],
            chat: ["turn:OutputLimit:length:", "shown:hel", "ok"],
            responses: [$"turn:OutputLimit:max_output_tokens:{usage}", "shown:hel", "ok"]
        );
        yield return OutcomeRow(
            "end-output-limit-in-call",
            "出力の上限でツールの呼び出しの途中に切れたら、どの呼び出しも実行せずに失敗にする",
            new FakeResponse([], [AddBook, AddAuthor], FakeEnd.OutputLimit) { LastCallCut = true },
            all: [],
            anthropic:
            [
                "turn:OutputLimit:*",
                "shown:",
                $"failed:{Strings.Chat_ResponseCutAtOutputLimit}",
            ],
            chat:
            [
                "turn:OutputLimit:*",
                "shown:",
                $"failed:{Strings.Chat_ResponseCutAtOutputLimit}",
            ],
            responses:
            [
                "turn:OutputLimit:*",
                "shown:",
                $"failed:{Strings.Chat_ResponseCutAtOutputLimit}",
            ]
        );
        yield return OutcomeRow(
            "end-output-limit-in-only-call",
            "1 つだけのツールの呼び出しの途中に出力の上限で切れても、呼び出しがあったことを落とさない",
            new FakeResponse([], [AddBook], FakeEnd.OutputLimit) { LastCallCut = true },
            all: ["turn:OutputLimit:*", "shown:", $"failed:{Strings.Chat_ResponseCutAtOutputLimit}"]
        );
        yield return OutcomeRow(
            "end-output-limit-empty",
            "何も書かずに出力の上限へ届いた応答は、理由を名指しして失敗にする",
            new FakeResponse([], [], FakeEnd.OutputLimit),
            all: [],
            anthropic: ["turn:*", "shown:", "failed:*max_tokens*"],
            chat: ["turn:*", "shown:", "failed:*length*"],
            responses: ["turn:*", "shown:", "failed:*max_output_tokens*"]
        );
        yield return OutcomeRow(
            "end-filtered",
            "フィルターで止められた応答は Refused で控える",
            new FakeResponse(["hel"], [], FakeEnd.Filtered),
            all: [],
            anthropic: ["turn:Refused:refusal:5", "shown:hel", "ok"],
            chat: ["turn:Refused:content_filter:", "shown:hel", "ok"],
            responses: [$"turn:Refused:content_filter:{usage}", "shown:hel", "ok"]
        );
        yield return OutcomeRow(
            "end-filtered-in-call",
            "フィルターでツールの呼び出しの途中に止められたら、どの呼び出しも実行せずに失敗にする（書き終えた呼び出しを見分けられる Responses は、それだけを実行する）",
            new FakeResponse([], [AddBook, AddAuthor], FakeEnd.Filtered) { LastCallCut = true },
            all: [],
            anthropic: ["turn:Refused:*", "shown:", Stopped("refusal")],
            chat: ["turn:Refused:*", "shown:", Stopped("content_filter")],
            responses:
            [
                "turn:Refused:*",
                "turn:Normal:*",
                "shown:done",
                "executed:add_entity:*Book*",
                "ok",
            ]
        );
        yield return OutcomeRow(
            "end-filtered-in-only-call",
            "1 つだけのツールの呼び出しの途中にフィルターで止められたら、理由を名指しして失敗にする（Responses では空の応答になる）",
            new FakeResponse([], [AddBook], FakeEnd.Filtered) { LastCallCut = true },
            all: [],
            anthropic: ["turn:Refused:*", "shown:", Stopped("refusal")],
            chat: ["turn:Refused:*", "shown:", Stopped("content_filter")],
            responses:
            [
                "turn:Refused:*",
                "shown:",
                $"failed:{string.Format(Strings.Chat_EmptyResponseFormat, "content_filter")}",
            ]
        );
        yield return OutcomeRow(
            "end-filtered-after-call",
            "ツールの呼び出しの後でフィルターに止められたときも、書き終えたと確かめられない接続先では実行しない",
            new FakeResponse(["hel"], [AddBook], FakeEnd.Filtered),
            all: [],
            anthropic: ["turn:Refused:*", "shown:hel", Stopped("refusal")],
            chat: ["turn:Refused:*", "shown:hel", Stopped("content_filter")],
            responses:
            [
                "turn:Refused:*",
                "turn:Normal:*",
                "shown:heldone",
                "executed:add_entity:*Book*",
                "ok",
            ]
        );
        yield return OutcomeRow(
            "end-context-window",
            "文脈の上限で切れた本文は、出力の上限と同じく届いた分を見せる",
            new FakeResponse(["hel"], [], FakeEnd.ContextWindow),
            all: [],
            anthropic:
            [
                "turn:ContextWindowExceeded:model_context_window_exceeded:5",
                "shown:hel",
                "ok",
            ],
            chat: ["turn:OutputLimit:length:", "shown:hel", "ok"],
            responses: [$"turn:OutputLimit:max_output_tokens:{usage}", "shown:hel", "ok"]
        );
        yield return OutcomeRow(
            "end-context-window-in-call",
            "文脈の上限でツールの呼び出しの途中に切れたら、どの呼び出しも実行せずに失敗にする",
            new FakeResponse([], [AddBook, AddAuthor], FakeEnd.ContextWindow)
            {
                LastCallCut = true,
            },
            all:
            [
                "turn:OutputLimit:*",
                "shown:",
                $"failed:{Strings.Chat_ResponseCutAtOutputLimit}",
            ],
            anthropic:
            [
                "turn:ContextWindowExceeded:*",
                "shown:",
                Stopped("model_context_window_exceeded"),
            ]
        );
        yield return OutcomeRow(
            "end-other-reason-in-call",
            "知らない理由でツールの呼び出しの途中に止まったら、引数が届き終えたと言えないので実行しない（Responses は書き終えた呼び出しだけを実行する）",
            new FakeResponse([], [AddBook, AddAuthor], FakeEnd.OtherReason) { LastCallCut = true },
            all: [],
            anthropic: ["turn:Other:*", "shown:", Stopped("pause_turn")],
            // SDK が知らない値を断る（今の振る舞い）
            chat: ["shown:", $"failed:{unexpected}"],
            responses:
            [
                "turn:Other:*",
                "turn:Normal:*",
                "shown:done",
                "executed:add_entity:*Book*",
                "ok",
            ]
        );
        yield return OutcomeRow(
            "end-other-reason",
            "知らない理由は Other で、理由の値をそのまま控える",
            new FakeResponse(["hel"], [], FakeEnd.OtherReason),
            all: [],
            // SDK が知らない値を断る（今の振る舞い）
            chat: ["shown:hel", $"failed:{unexpected}"],
            anthropic: ["turn:Other:pause_turn:5", "shown:hel", "ok"],
            responses: [$"turn:Other:max_messages:{usage}", "shown:hel", "ok"]
        );
        yield return OutcomeRow(
            "end-no-reason",
            "理由の無い終わり方（ローカル LLM では、[DONE] があっても途中で切れた応答として失敗にする）",
            new FakeResponse(["hel"], [], FakeEnd.NoReason),
            all: [],
            anthropic: ["turn:Normal::5", "shown:hel", "ok"],
            chat: ["shown:hel", $"failed:{Strings.Ai_LocalResponseInterrupted}"],
            responses: [$"turn:Other:incomplete:{usage}", "shown:hel", "ok"]
        );
    }

    /// <summary>上限のほかの理由でツールの呼び出しの途中に止まった失敗の案内</summary>
    private static string Stopped(string reason) =>
        $"failed:{string.Format(Strings.Chat_ResponseStoppedInToolCallFormat, reason)}";

    /// <summary>応答の途中の失敗・中断・HTTP のエラーの行</summary>
    private static IEnumerable<ScenarioRow<ChatDriverCase>> FailureRows()
    {
        var quota =
            Strings.Ai_Http_InsufficientQuota
            + Environment.NewLine
            + Strings.Ai_Http_InsufficientQuotaBilling;
        var detailLine = Environment.NewLine + Strings.Ai_DetailLabel;
        var details = detailLine + FakeResponse.ErrorMessage;
        var failed = $"failed:{Strings.Ai_ResponseFailed}{details}";
        var interrupted = Strings.Ai_ResponseInterrupted;
        var unexpected = $"{Strings.Ai_Unexpected}*";
        var localInterrupted = $"failed:{Strings.Ai_LocalResponseInterrupted}";

        foreach (
            var (id, end) in new[]
            {
                ("stream-error", FakeEnd.ErrorEvent),
                ("stream-failed", FakeEnd.FailedResponse),
            }
        )
        {
            yield return OutcomeRow(
                $"{id}-known-code",
                "応答の途中のエラーは、届き終えたツールの呼び出しを実行せずに失敗にし、Responses はコードの案内を出す（ローカル LLM は、"
                    + "OpenAI のコードの案内を出すと接続先を取り違えて見えるので、サーバーの文だけを出す）",
                new FakeResponse(["hel"], [AddBook], end) { ErrorCode = "insufficient_quota" },
                all: [],
                anthropic: ["shown:hel", $"failed:{unexpected}"],
                chat: ["shown:hel", failed],
                responses: ["shown:hel", $"failed:OpenAI{quota}"]
            );
            yield return OutcomeRow(
                $"{id}-server-error",
                "応答の途中のサーバーの不具合は、Responses ではサーバーエラーの案内とサーバーの文を出す",
                new FakeResponse(["hel"], [], end) { ErrorCode = "server_error" },
                all: [],
                anthropic: ["shown:hel", $"failed:{unexpected}"],
                chat: ["shown:hel", failed],
                responses: ["shown:hel", $"failed:OpenAI{Strings.Ai_Http_ServerError}{details}"]
            );
            yield return OutcomeRow(
                $"{id}-unknown-code",
                "応答の途中の知らないコードのエラーは、Responses では途中のエラーであることとサーバーの文を出す",
                new FakeResponse(["hel"], [], end) { ErrorCode = "future_code" },
                all: [],
                anthropic: ["shown:hel", $"failed:{unexpected}"],
                chat: ["shown:hel", failed],
                responses: ["shown:hel", failed]
            );
        }

        foreach (var shape in ChatCompletionsSse.ServerErrors)
        {
            var shown = shape.BeforeText ? "shown:" : "shown:hel";
            yield return OutcomeRow(
                $"stream-error-shape-{shape.Id}",
                "互換のサーバーが途中のエラーをどの形で伝えても、届き終えたツールの呼び出しを実行せずに失敗にし、サーバーの文があれば添える",
                new FakeResponse(
                    shape.BeforeText ? [] : ["hel"],
                    shape.BeforeText ? [] : [AddBook],
                    FakeEnd.ErrorEvent
                )
                {
                    LocalErrorSse = shape.Sse,
                },
                all: [],
                anthropic: [shown, $"failed:{unexpected}"],
                chat:
                [
                    shown,
                    !shape.Readable ? localInterrupted
                    : shape.HasMessage ? failed
                    : $"failed:{Strings.Ai_ResponseFailed}",
                ],
                responses: [shown, failed]
            );
        }

        yield return OutcomeRow(
            "stream-error-without-code",
            "コードの無い途中のエラーも、Responses では途中のエラーであることとサーバーの文を出す",
            new FakeResponse(["hel"], [], FakeEnd.ErrorEvent),
            all: [],
            anthropic: ["shown:hel", $"failed:{unexpected}"],
            chat: ["shown:hel", failed],
            responses: ["shown:hel", failed]
        );

        foreach (
            var (id, texts, calls) in new (string, IReadOnlyList<string>, IReadOnlyList<FakeCall>)[]
            {
                ("stream-ends-without-signal", ["hel"], [AddBook]),
                ("stream-ends-without-signal-text-only", ["hel"], []),
                ("stream-ends-without-signal-call-only", [], [AddBook]),
                ("stream-ends-without-signal-empty", [], []),
            }
        )
        {
            var shown = $"shown:{string.Concat(texts)}";
            yield return OutcomeRow(
                id,
                "終わりの合図の無いまま閉じた応答は、何が届いていても失敗にし、届き終えたツールの呼び出しも実行しない",
                new FakeResponse(texts, calls, FakeEnd.NoSignal),
                all: [],
                anthropic: [shown, $"failed:{unexpected}"],
                chat: [shown, localInterrupted],
                responses: [shown, $"failed:{interrupted}"]
            );
        }

        yield return OutcomeRow(
            "stream-connection-cut",
            "応答の途中で接続が切れたら、届き終えたツールの呼び出しを実行せずに失敗にする",
            new FakeResponse(["hel"], [AddBook], FakeEnd.ConnectionCut),
            all: [],
            anthropic: ["shown:hel", $"failed:{Strings.Ai_ConnectionFailed}*"],
            chat: ["shown:hel", $"failed:{Strings.Ai_LocalResponseInterrupted}{detailLine}*"],
            responses: ["shown:hel", $"failed:{interrupted}*"]
        );
        yield return OutcomeRow(
            "stream-connection-cut-after-reason",
            "終わりの理由が届いた後の切断は、書き終えた応答として扱い、ツールを実行する（後に来るのは使用量だけ）",
            new FakeResponse(["hel"], [AddBook], FakeEnd.CutAfterReason),
            all:
            [
                "turn:Normal:*",
                "turn:Normal:*",
                "shown:heldone",
                "executed:add_entity:*Book*",
                "ok",
            ],
            // 終わりの合図は理由の後の message_stop なので、そこまで届かなければ途中の切断として扱う
            anthropic: ["shown:hel", $"failed:{Strings.Ai_ConnectionFailed}*"]
        );

        foreach (
            var (id, end) in new[]
            {
                ("stream-error-then-continue", FakeEnd.ErrorEvent),
                ("stream-ends-without-signal-then-continue", FakeEnd.NoSignal),
                ("stream-connection-cut-then-continue", FakeEnd.ConnectionCut),
            }
        )
        {
            yield return TalkRow(
                id,
                "応答の途中で失敗した後も、同じ会話で次の発話を送れる（答えの返らなかった発話・途中までの応答・実行しなかったツールの呼び出しは送らない）",
                [new FakeResponse(["hel"], [AddBook], end)],
                (adapter, log) =>
                    [
                        .. adapter.ProjectRequest(log[1].Requests[0].Body),
                        .. log[1].ProjectOutcome()[^2..],
                    ],
                all: ["user", "shown:ok", "ok"],
                next: "続けて"
            );
        }

        foreach (
            var (id, end) in new[]
            {
                ("interrupt-while-waiting", FakeEnd.Hold),
                ("interrupt-then-connection-cut", FakeEnd.ConnectionCut),
                ("interrupt-then-stream-ends", FakeEnd.NoSignal),
            }
        )
        {
            yield return TalkRow(
                id,
                "利用者の中断は、応答がどう途切れても失敗の案内を出さず、届き終えたツールの呼び出しも実行しない",
                [new FakeResponse(["hel"], [AddBook], end)],
                (_, log) => log[0].ProjectOutcome(),
                all: ["shown:h*", "canceled"],
                interrupt: true
            );
        }

        yield return TalkRow(
            "interrupt-then-continue",
            "本文の途中で中断した後も、同じ会話で次の発話を送れる（中断した発話は送り、途中までの応答と、実行しなかったツールの呼び出しは送らない。"
                + "ローカル LLM は、利用者と応答が交互に並ぶことを求めるモデルがあるので、続いた発話を 1 つのメッセージで送る）",
            [new FakeResponse(["hel"], [AddBook], FakeEnd.Hold)],
            (adapter, log) =>
                [
                    .. adapter.ProjectRequest(log[1].Requests[0].Body),
                    .. log[1].ProjectOutcome()[^2..],
                ],
            all: ["user", "user", "shown:ok", "ok"],
            chat: ["user", "shown:ok", "ok"],
            interrupt: true,
            next: "続けて"
        );
        yield return TalkRow(
            "interrupt-after-tool-then-continue",
            "ツールを実行した後の応答で中断しても、次の要求は実行済みの呼び出しと結果を対のまま送る",
            [FakeResponse.Call(AddBook), new FakeResponse(["hel"], [AddAuthor], FakeEnd.Hold)],
            (adapter, log) =>
                [
                    .. adapter.ProjectRequest(log[1].Requests[0].Body),
                    .. log[1].ProjectOutcome()[^2..],
                ],
            all:
            [
                "user",
                "tool_call:call_server_1:add_entity",
                "tool_result:call_server_1",
                "user",
                "shown:ok",
                "ok",
            ],
            responses:
            [
                "user",
                "tool_call:call_server_1:add_entity#fc_0",
                "tool_result:call_server_1",
                "user",
                "shown:ok",
                "ok",
            ],
            interrupt: true,
            next: "続けて"
        );

        foreach (
            var (status, code, text) in new[]
            {
                (401, "invalid_api_key", Strings.Ai_Http_InvalidApiKey),
                (429, "insufficient_quota", quota),
                (404, "model_not_found", Strings.Ai_Http_ModelNotFound),
                (400, "context_length_exceeded", Strings.Ai_Http_ContextLengthExceeded),
            }
        )
        {
            yield return OutcomeRow(
                $"http-{status}",
                "要求そのものが断られたら、コードの案内（コードを持たない Anthropic は HTTP の番号の案内）を出す",
                FakeResponse.Text() with
                {
                    Status = status,
                    ErrorCode = code,
                },
                all: ["shown:", $"failed:HTTP {status}{text}"],
                anthropic:
                [
                    "shown:",
                    status switch
                    {
                        401 => $"failed:HTTP 401{Strings.Ai_Http_401}",
                        429 => $"failed:HTTP 429{Strings.Ai_Http_429}",
                        404 => $"failed:HTTP 404{Strings.Ai_Http_404}",
                        _ => $"failed:HTTP {status}: {FakeResponse.ErrorMessage}",
                    },
                ]
            );
        }

        yield return TalkRow(
            "refusal-then-continue",
            "拒否された応答の後に続ける要求は、拒否の文を本文として送る（Responses でも項目のままでは戻さない）",
            [FakeResponse.Text() with { Refusal = "I can't help" }],
            (adapter, log) => adapter.ProjectRequest(log[1].Requests[0].Body),
            all: ["user", "assistant", "user"],
            // 拒否の文を読まないので応答が空になる。空の応答は送らず、続いた発話を 1 つのメッセージで送る
            chat: ["user"],
            next: "続けて"
        );
        yield return TalkRow(
            "output-limit-then-continue",
            "上限で切れた応答の後に続ける要求は、届いた本文だけを送る（Responses は、後ろの切れた項目と推論を戻さない）",
            [new FakeResponse(["hel"], [], FakeEnd.OutputLimit) { Reasoning = ["ENC"] }],
            (adapter, log) => adapter.ProjectRequest(log[1].Requests[0].Body),
            all: ["user", "assistant", "user"],
            next: "続けて"
        );
        yield return TalkRow(
            "empty-response-then-continue",
            "中身の無い応答の後も会話を続けられる（推論だけの応答は、Responses では推論だけを戻さない）",
            [new FakeResponse([], []) { Reasoning = ["ENC"] }],
            (adapter, log) => adapter.ProjectRequest(log[1].Requests[0].Body),
            all: [],
            anthropic: ["user", "user"],
            // 続いた発話を 1 つのメッセージで送る
            chat: ["user"],
            responses: ["user", "user"],
            next: "続けて"
        );
    }

    /// <summary>答えの返らなかった発話の後に続ける会話と、応答を待つ間の中断・要求の回数の行</summary>
    /// <remarks>
    /// 会話が覚えた発話は毎回送り直される。断られた発話を残すと、次の発話まで同じ理由で断られ続ける。中断した発話は残す。
    /// </remarks>
    private static IEnumerable<ScenarioRow<ChatDriverCase>> UnansweredRows()
    {
        var refused = FakeResponse.Text() with { Status = 400, ErrorCode = "invalid_image" };
        var done = FakeResponse.Text("ok");

        yield return LegsRow(
            "http-400-attachment-then-continue",
            "接続先が断った添付つきの発話は会話に残さず、同じ添付の送り直しは 1 つぶんの添付だけを送り、添付を外した発話はそのまま通る",
            adapter =>
                [
                    Leg(adapter, Prompt, done) with
                    {
                        Attachments = [Image("a.png")],
                        ImageRefusal = refused,
                    },
                    Leg(adapter, Prompt, done) with
                    {
                        Attachments = [Image("a.png")],
                        ImageRefusal = refused,
                    },
                    Leg(adapter, "続けて", done) with
                    {
                        ImageRefusal = refused,
                    },
                ],
            (adapter, log) => [.. log.Select(ProjectLeg), .. ProjectLast(adapter, log)],
            all:
            [
                "images:1 kept:False failed:noted",
                "images:1 kept:False failed:noted",
                "images:0 kept:False ok",
                "user",
                "said:続けて",
            ]
        );
        yield return LegsRow(
            "http-500-attachment-then-continue",
            "添付を読めない接続先がサーバーの不具合の番号で断っても、発話は会話に残らず、添付を外した発話はそのまま通る",
            adapter =>
                [
                    Leg(adapter, Prompt, done) with
                    {
                        Attachments = [Image("a.png")],
                        ImageRefusal = refused with { Status = 500 },
                    },
                    Leg(adapter, "続けて", done) with
                    {
                        ImageRefusal = refused with { Status = 500 },
                    },
                ],
            (adapter, log) => [.. log.Select(ProjectLeg), .. ProjectLast(adapter, log)],
            all:
            [
                "images:1 kept:False failed:noted",
                "images:0 kept:False ok",
                "user",
                "said:続けて",
            ]
        );
        yield return LegsRow(
            "http-400-after-tool-then-continue",
            "ツールを実行した後の要求が断られたときは、発話と実行済みの呼び出しと結果を会話に残す（消すと、AI が図を変えたことを忘れる）",
            adapter =>
                [
                    new FakeLeg(adapter, Prompt, [FakeResponse.Call(AddBook), refused]),
                    Leg(adapter, "続けて", done),
                ],
            (adapter, log) => [.. log.Select(ProjectLeg), .. ProjectLast(adapter, log)],
            all:
            [
                "images:0 kept:False failed:bare",
                "images:0 kept:False ok",
                "user",
                "tool_call:call_server_1:add_entity",
                "tool_result:call_server_1",
                "user",
                $"said:{Prompt}",
                "said:続けて",
            ],
            responses:
            [
                "images:0 kept:False failed:bare",
                "images:0 kept:False ok",
                "user",
                "tool_call:call_server_1:add_entity#fc_0",
                "tool_result:call_server_1",
                "user",
                $"said:{Prompt}",
                "said:続けて",
            ]
        );
        yield return LegsRow(
            "interrupt-then-http-400-then-continue",
            "中断で会話に残った添付つきの発話のせいで次の発話が断られたら、続いた発話を両方外す（後の 1 つだけを外すと、断られ続ける）",
            adapter =>
                [
                    Leg(adapter, Prompt, Held(FakeEnd.HoldBeforeResponse)) with
                    {
                        Attachments = [Image("a.png")],
                        InterruptOnHold = true,
                    },
                    Leg(adapter, "続けて", done) with
                    {
                        ImageRefusal = refused,
                    },
                    Leg(adapter, "もう一度", done) with
                    {
                        ImageRefusal = refused,
                    },
                ],
            (adapter, log) => [.. log.Select(ProjectLeg), .. ProjectLast(adapter, log)],
            all:
            [
                "images:1 kept:True canceled",
                "images:1 kept:False failed:noted",
                "images:0 kept:False ok",
                "user",
                "said:もう一度",
            ]
        );
        yield return LegsRow(
            "interrupt-attachment-then-continue",
            "中断した添付つきの発話は会話に残り、次の要求で添付と両方の文を送る（ローカル LLM は 1 つのメッセージで、文の間に空行を入れる）",
            adapter =>
                [
                    Leg(adapter, Prompt, Held(FakeEnd.HoldBeforeResponse)) with
                    {
                        Attachments = [Image("a.png")],
                        InterruptOnHold = true,
                    },
                    Leg(adapter, "続けて", done),
                ],
            (adapter, log) => [.. log.Select(ProjectLeg), .. ProjectLast(adapter, log)],
            all:
            [
                "images:1 kept:True canceled",
                "images:1 kept:True ok",
                "user",
                "user",
                "image:1",
                $"said:{Prompt}",
                "said:続けて",
            ],
            // 画像と文を別の部分として数える
            anthropic:
            [
                "images:1 kept:True canceled",
                "images:1 kept:True ok",
                "user",
                "user",
                "user",
                "image:1",
                $"said:{Prompt}",
                "said:続けて",
            ],
            chat:
            [
                "images:1 kept:True canceled",
                "images:1 kept:True ok",
                "user",
                "image:1",
                $"said:{Prompt}\n\n続けて",
            ]
        );
        yield return LegsRow(
            "interrupt-two-attachments-then-continue",
            "画像つきの発話を 2 つ続けて中断した後の要求は、画像をその発話の文のすぐ前に置いて送る（画像を先に集めると、どの画像がどの文のものか分からなくなる）",
            adapter =>
                [
                    Leg(adapter, Prompt, Held(FakeEnd.HoldBeforeResponse)) with
                    {
                        Attachments = [Image("a.png")],
                        InterruptOnHold = true,
                    },
                    Leg(adapter, "この図も", Held(FakeEnd.HoldBeforeResponse)) with
                    {
                        Attachments =
                        [
                            new("b.png", ChatAttachmentKind.Image, "image/png", FakeImage.Second),
                        ],
                        InterruptOnHold = true,
                    },
                    Leg(adapter, "続けて", done),
                ],
            (adapter, log) =>
                [
                    .. log.Select(ProjectLeg),
                    .. ChatRequestShape.ProjectSaid(log[^1].Requests[^1].Body),
                ],
            all:
            [
                "images:1 kept:True canceled",
                "images:2 kept:True canceled",
                "images:2 kept:True ok",
                "image:1",
                $"said:{Prompt}",
                "image:2",
                "said:この図も",
                "said:続けて",
            ],
            chat:
            [
                "images:1 kept:True canceled",
                "images:2 kept:True canceled",
                "images:2 kept:True ok",
                "image:1",
                $"said:{Prompt}",
                "image:2",
                "said:この図も\n\n続けて",
            ]
        );
        yield return LegsRow(
            "cut-before-response-then-continue",
            "応答が始まる前に接続が切れたら接続の失敗として案内し、発話は会話に残さない",
            adapter =>
                [
                    Leg(adapter, Prompt, Held(FakeEnd.CutBeforeResponse)),
                    Leg(adapter, "続けて", done),
                ],
            (adapter, log) =>
                [
                    .. log[0].ProjectOutcome(),
                    .. log.Select(ProjectLeg),
                    .. ProjectLast(adapter, log),
                ],
            all:
            [
                "shown:",
                $"failed:{Strings.Ai_ConnectionFailed}{Environment.NewLine}{Strings.Ai_DetailLabel}*",
                "images:0 kept:False failed:noted",
                "images:0 kept:False ok",
                "user",
                "said:続けて",
            ]
        );

        foreach (
            var (id, end) in new[]
            {
                ("interrupt-before-response", FakeEnd.HoldBeforeResponse),
                ("interrupt-before-first-text", FakeEnd.HoldBeforeText),
            }
        )
        {
            yield return LegsRow(
                id,
                "最初の文字が届く前に中断したら、待つのをやめて接続を切り、失敗の案内を出さない（ローカル LLM は待つ時間に上限が無いので、中断だけが待ちを止める）",
                adapter => [Leg(adapter, Prompt, Held(end)) with { InterruptOnHold = true }],
                (_, log) => [.. log[0].ProjectOutcome(), .. log[0].Holds],
                all: ["shown:", "canceled", "hold:client"]
            );
        }

        yield return OutcomeCountRow(
            "http-503-request-count",
            "サーバーの不具合の番号で断られた要求を送り直す回数（ローカル LLM は送り直さない。生成を 1 つしか動かせないサーバーに、同じ質問が重なる）",
            refused with
            {
                Status = 503,
            },
            // アダプタがテスト用のクライアントへ渡す値（MaxRetries = 0）で、製品の会話の要求の値は見ていない
            anthropic: 1,
            chat: 1,
            // SDK の既定（最初の 1 回と送り直し 3 回）
            responses: 4
        );
    }

    /// <summary>応答を 1 つだけ返す区間</summary>
    private static FakeLeg Leg(ChatDriverAdapter adapter, string prompt, FakeResponse response) =>
        new(adapter, prompt, [response]);

    /// <summary>本文を送らずに終わる応答</summary>
    private static FakeResponse Held(FakeEnd end) => new([], [], end);

    /// <summary>
    /// 区間の射影：最後の要求が運んだ画像の数・完了の通知の時点で会話に添付が残っているか・結果
    /// （失敗は、発話を外した知らせが最後に付けば <c>failed:noted</c>、付かなければ <c>failed:bare</c>）
    /// </summary>
    private static string ProjectLeg(FakeLegLog leg)
    {
        var result = leg.Result switch
        {
            { Success: true } => "ok",
            { Error: { } error } => UnansweredNote.IsIn(error) ? "failed:noted" : "failed:bare",
            _ => "canceled",
        };

        return $"images:{leg.ImagesInLastRequest} kept:{leg.KeepsAttachments} {result}";
    }

    /// <summary>最後の区間の要求の射影（メッセージの並びと利用者の本文）</summary>
    private static IReadOnlyList<string> ProjectLast(
        ChatDriverAdapter adapter,
        IReadOnlyList<FakeLegLog> log
    ) =>
        [
            .. adapter.ProjectRequest(log[^1].Requests[^1].Body),
            .. ChatRequestShape.ProjectSaid(log[^1].Requests[^1].Body),
        ];

    /// <summary>要求が届いた回数の行</summary>
    private static ScenarioRow<ChatDriverCase> OutcomeCountRow(
        string id,
        string description,
        FakeResponse response,
        int anthropic,
        int chat,
        int responses
    ) =>
        LegsRow(
            id,
            description,
            adapter => [Leg(adapter, Prompt, response)],
            (_, log) => [$"requests:{log[0].Requests.Count}"],
            all: [],
            anthropic: [$"requests:{anthropic}"],
            chat: [$"requests:{chat}"],
            responses: [$"requests:{responses}"]
        );

    /// <summary>応答 1 つの結末の行（ツールを実行する応答の後の要求には「done」で答える）</summary>
    private static ScenarioRow<ChatDriverCase> OutcomeRow(
        string id,
        string description,
        FakeResponse response,
        IReadOnlyList<string> all,
        IReadOnlyList<string>? anthropic = null,
        IReadOnlyList<string>? chat = null,
        IReadOnlyList<string>? responses = null
    ) =>
        TalkRow(
            id,
            description,
            response.Status == 200 ? [response, FakeResponse.Text("done")] : [response],
            (_, log) => log[0].ProjectOutcome(),
            all,
            anthropic,
            chat,
            responses
        );

    /// <summary>2 回目の要求のメッセージ列と、実行したツールの射影（要求が 2 回でなければ、照合に理由が出るよう結末を返す）</summary>
    private static IReadOnlyList<string> SecondRequest(
        ChatDriverAdapter adapter,
        IReadOnlyList<FakeLegLog> log
    ) =>
        log[0].Requests.Count == 2
            ? [.. adapter.ProjectRequest(log[0].Requests[1].Body), .. log[0].ProjectExecuted()]
            : [$"requests:{log[0].Requests.Count}", .. log[0].ProjectOutcome()];

    /// <summary>偽のサーバーと会話する行</summary>
    /// <param name="id">行の Id</param>
    /// <param name="description">説明</param>
    /// <param name="replies">サーバーが順に返す応答</param>
    /// <param name="project">会話の結果の射影</param>
    /// <param name="all">個別の期待を持たないドライバの期待</param>
    /// <param name="anthropic">Anthropic のドライバの期待</param>
    /// <param name="chat">Chat Completions のドライバの期待</param>
    /// <param name="responses">Responses のドライバの期待</param>
    /// <param name="interrupt">本文の断片が最初に届いた時点で、利用者が中断するか</param>
    /// <param name="next">続けて送る発話（無ければ 1 つの発話で終わる）</param>
    private static ScenarioRow<ChatDriverCase> TalkRow(
        string id,
        string description,
        IReadOnlyList<FakeResponse> replies,
        Func<ChatDriverAdapter, IReadOnlyList<FakeLegLog>, IReadOnlyList<string>> project,
        IReadOnlyList<string> all,
        IReadOnlyList<string>? anthropic = null,
        IReadOnlyList<string>? chat = null,
        IReadOnlyList<string>? responses = null,
        bool interrupt = false,
        string? next = null
    ) =>
        LegsRow(
            id,
            description,
            adapter =>
                [
                    new FakeLeg(adapter, Prompt, replies, interrupt),
                    .. next is null
                        ? Array.Empty<FakeLeg>()
                        : [new FakeLeg(adapter, next, [FakeResponse.Text("ok")])],
                ],
            project,
            all,
            anthropic,
            chat,
            responses
        );

    /// <summary>区間の並びを名指しして、偽のサーバーと会話する行（<paramref name="legs"/> のほかは <see cref="TalkRow"/> と同じ）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="description">説明</param>
    /// <param name="legs">会話の区間（ドライバのアダプタを受けて組む）</param>
    /// <param name="project">会話の結果の射影</param>
    /// <param name="all">個別の期待を持たないドライバの期待</param>
    /// <param name="anthropic">Anthropic のドライバの期待</param>
    /// <param name="chat">Chat Completions のドライバの期待</param>
    /// <param name="responses">Responses のドライバの期待</param>
    private static ScenarioRow<ChatDriverCase> LegsRow(
        string id,
        string description,
        Func<ChatDriverAdapter, IReadOnlyList<FakeLeg>> legs,
        Func<ChatDriverAdapter, IReadOnlyList<FakeLegLog>, IReadOnlyList<string>> project,
        IReadOnlyList<string> all,
        IReadOnlyList<string>? anthropic = null,
        IReadOnlyList<string>? chat = null,
        IReadOnlyList<string>? responses = null
    ) =>
        new(
            id,
            null,
            description,
            new ChatDriverCase(
                async (adapter, cancellationToken) =>
                    project(
                        adapter,
                        await ChatDriverConversation.RunAsync(legs(adapter), cancellationToken)
                    ),
                Expect(all, anthropic, chat, responses)
            )
        );

    /// <summary>ドライバごとの期待（個別の期待の無いドライバは <paramref name="all"/>）</summary>
    private static Dictionary<string, IReadOnlyList<string>> Expect(
        IReadOnlyList<string> all,
        IReadOnlyList<string>? anthropic = null,
        IReadOnlyList<string>? chat = null,
        IReadOnlyList<string>? responses = null
    ) =>
        new(StringComparer.Ordinal)
        {
            [Anthropic] = anthropic ?? all,
            [Chat] = chat ?? all,
            [Responses] = responses ?? all,
        };

    private static ChatHistoryItem User(string text, params ChatAttachment[] attachments) =>
        new(ChatHistoryRole.User, text, Attachments: attachments.Length > 0 ? attachments : null);

    private static ChatAttachment Image(string name) =>
        new(name, ChatAttachmentKind.Image, "image/png", Png);

    private static ChatAttachment PdfOf(string name) =>
        new(name, ChatAttachmentKind.Pdf, "application/pdf", Pdf);

    private static ChatAttachment Text(string name, string body) =>
        new(name, ChatAttachmentKind.Text, "text/plain", Encoding.UTF8.GetBytes(body));

    private static string Base64(byte[] data) => Convert.ToBase64String(data);
}
