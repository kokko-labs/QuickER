// Responses API の部品は SDK が評価目的の印（OPENAI001）を付けている。抑制はこのファイルの中だけに置き、
// SDK の型をほかのファイルへ出さない（中立の履歴には不透明な値として渡す）
#pragma warning disable OPENAI001

using System.ClientModel;
using System.IO;
using System.Text;
using System.Text.Json;
using OpenAI.Responses;
using QuickER.Mcp;

namespace QuickER.AI;

/// <summary>OpenAI の Responses API をストリームで呼び出すドライバ（OpenAI の API キー方式）</summary>
/// <remarks>
/// <para>
/// 会話を OpenAI に保存しない指定（<c>store: false</c>）で、毎回すべての履歴を送る。前の応答を ID で指す形
/// （<c>previous_response_id</c>）は使わない。
/// </para>
/// <para>
/// 完了した応答の出力の項目（推論・本文・ツールの呼び出し）は、受け取った順のまま書き換えずに次の要求へ戻す。
/// 項目を落とすか書き換えると、モデルが前の推論を使えなくなる。項目を持たない履歴（ほかのプロバイダーで始めた会話・
/// 途中で終わった応答）は、本文とツールの呼び出しから組み立てる。
/// </para>
/// <para>OpenAI 互換のサーバー（ローカル LLM）は <see cref="ChatCompletionsTurnDriver"/> が受け持つ。</para>
/// </remarks>
public sealed class OpenAiResponsesTurnDriver : IChatTurnDriver
{
    /// <summary>1 つの応答に本文の項目が 2 つ以上あるとき、間に入れる空行</summary>
    private const string MessageSeparator = "\n\n";

    private readonly Func<OpenAiChatConnection> _connectionProvider;
    private readonly IReadOnlyList<ResponseTool> _tools;

    /// <summary>接続設定を返す関数からドライバを生成する（設定変更を毎ターン反映するため遅延取得する）</summary>
    /// <param name="connectionProvider">接続設定を返す関数</param>
    /// <param name="profile">用途プロファイル（ツール定義セット。合成ルートが明示的に指定する）</param>
    public OpenAiResponsesTurnDriver(
        Func<OpenAiChatConnection> connectionProvider,
        ErChatProfile profile
    )
    {
        _connectionProvider = connectionProvider;
        _tools = profile.Tools.Select(ToResponseTool).ToList();
    }

    /// <inheritdoc />
    public async Task<ChatAssistantTurn> RunAsync(
        IReadOnlyList<ChatHistoryItem> history,
        Action<string> onTextDelta,
        CancellationToken cancellationToken
    )
    {
        var connection = _connectionProvider();
        var client = new ResponsesClient(
            new ApiKeyCredential(connection.ResolveApiKey()),
            new ResponsesClientOptions { Endpoint = new Uri(connection.ResolveEndpoint()) }
        );
        var updates = await client
            .CreateResponseStreamingAsync(
                CreateOptions(connection.Model, history),
                cancellationToken
            )
            .ConfigureAwait(false);
        var reader = new ResponseReader(onTextDelta);

        try
        {
            await foreach (
                var update in updates.WithCancellation(cancellationToken).ConfigureAwait(false)
            )
            {
                if (reader.Read(update) is { } turn)
                {
                    return turn;
                }
            }
        }
        catch (IOException ex)
        {
            // 利用者の中断で接続が閉じた場合は、失敗でなく中断として扱う（ふつうは SDK が先に中断を知らせる。
            // 失敗と中断が重なる一瞬への備えで、確かに起こす手が無いのでテストは守っていない）
            cancellationToken.ThrowIfCancellationRequested();
            throw new ChatResponseInterruptedException(ex);
        }

        // 終わりの合図が無いまま、例外なしにストリームが終わることがある（中断の検査は上と同じ備えで、テストは守っていない）
        cancellationToken.ThrowIfCancellationRequested();
        throw new ChatResponseInterruptedException();
    }

    /// <summary>要求を組み立てる</summary>
    private CreateResponseOptions CreateOptions(
        string model,
        IReadOnlyList<ChatHistoryItem> history
    )
    {
        var options = new CreateResponseOptions
        {
            Model = model,
            StreamingEnabled = true,
            // 省くと応答が OpenAI に保存される
            StoredOutputEnabled = false,
        };

        foreach (var item in history.SelectMany(ToResponseItems))
        {
            options.InputItems.Add(item);
        }

        foreach (var tool in _tools)
        {
            options.Tools.Add(tool);
        }

        return options;
    }

    /// <summary>ツール定義を Responses API の関数ツールへ変換する</summary>
    /// <remarks>
    /// 厳密な扱い（strict）は省くと有効にしようとされ、省略できる引数を持つスキーマが書き換わるので、使わないことを明示する。
    /// </remarks>
    private static ResponseTool ToResponseTool(ToolDefinition tool) =>
        ResponseTool.CreateFunctionTool(
            functionName: tool.Name,
            functionParameters: BinaryData.FromString(JsonSerializer.Serialize(tool.InputSchema)),
            strictModeEnabled: false,
            functionDescription: tool.Description
        );

    /// <summary>中立な履歴項目を、入力の項目の並びへ変換する</summary>
    /// <remarks>
    /// システムの指示は、最上位の <c>instructions</c> でなく先頭の developer のメッセージで送る。<c>instructions</c> は
    /// その要求だけの指示として入力の後ろに付くモデルがあり、毎回使い回す指示に向かない。
    /// </remarks>
    private static IEnumerable<ResponseItem> ToResponseItems(ChatHistoryItem item) =>
        item.Role switch
        {
            ChatHistoryRole.System => [ResponseItem.CreateDeveloperMessageItem(item.Text)],
            ChatHistoryRole.User => [ResponseItem.CreateUserMessageItem(ToUserParts(item))],
            ChatHistoryRole.Tool =>
            [
                ResponseItem.CreateFunctionCallOutputItem(
                    item.ToolCallId ?? string.Empty,
                    item.Text
                ),
            ],
            _ => item.ProviderItems is OutputItems output ? output.Items : ToAssistantItems(item),
        };

    /// <summary>利用者の発話を、画像の部分と本文の部分へ変換する（テキストの添付は本文へ展開する）</summary>
    private static IReadOnlyList<ResponseContentPart> ToUserParts(ChatHistoryItem item)
    {
        var effectiveText = TextAttachmentInliner.BuildEffectiveText(item.Text, item.Attachments);
        var parts = (item.Attachments ?? [])
            .Where(attachment => attachment.Kind == ChatAttachmentKind.Image)
            .Select(image =>
                ResponseContentPart.CreateInputImagePart(
                    BinaryData.FromBytes(image.Data, image.MediaType)
                )
            )
            .ToList();

        if (parts.Count == 0 || !string.IsNullOrEmpty(effectiveText))
        {
            parts.Add(ResponseContentPart.CreateInputTextPart(effectiveText));
        }

        return parts;
    }

    /// <summary>出力の項目を持たないアシスタントの応答を、本文とツールの呼び出しから組み立てる（どちらも無ければ空）</summary>
    private static IEnumerable<ResponseItem> ToAssistantItems(ChatHistoryItem item)
    {
        if (!string.IsNullOrEmpty(item.Text))
        {
            yield return ResponseItem.CreateAssistantMessageItem(item.Text);
        }

        foreach (var call in item.ToolCalls ?? [])
        {
            yield return ResponseItem.CreateFunctionCallItem(
                call.Id,
                call.Name,
                BinaryData.FromString(ToolArgumentJson.SanitizeForHistory(call.ArgumentsJson))
            );
        }
    }

    /// <summary>完了した応答の出力の項目（次の要求へそのまま戻す。このドライバだけが読む）</summary>
    /// <param name="Items">出力の順の項目</param>
    private sealed record OutputItems(IReadOnlyList<ResponseItem> Items);

    /// <summary>ストリームのイベントを読み、終わりの合図でアシスタントの応答にまとめる</summary>
    /// <param name="onTextDelta">本文の断片の通知先</param>
    private sealed class ResponseReader(Action<string> onTextDelta)
    {
        private readonly StringBuilder _text = new();

        /// <summary>出力の位置 → 書き終えた項目</summary>
        private readonly SortedDictionary<int, ResponseItem> _done = [];

        /// <summary>出力の位置 → 書き始めたツールの呼び出し（書き終える前に上限で切れたことを見分ける）</summary>
        private readonly SortedDictionary<int, FunctionCallResponseItem> _startedCalls = [];

        /// <summary>直前の断片の出どころ（出力の位置と、拒否の文か）</summary>
        private (int OutputIndex, bool IsRefusal)? _source;

        private bool _refused;

        /// <summary>イベントを 1 つ読む</summary>
        /// <param name="update">イベント</param>
        /// <returns>終わりの合図ならまとめた応答、続きがあれば null</returns>
        /// <exception cref="ChatResponseFailedException">サービスがエラーを返した</exception>
        public ChatAssistantTurn? Read(StreamingResponseUpdate update)
        {
            switch (update)
            {
                case StreamingResponseOutputTextDeltaUpdate text:
                    Append(text.Delta, (text.OutputIndex, false));
                    return null;

                // 拒否の文は本文と別の部品で来る。読み飛ばすと空の回答に見える
                case StreamingResponseRefusalDeltaUpdate refusal:
                    _refused = true;
                    Append(refusal.Delta, (refusal.OutputIndex, true));
                    return null;

                case StreamingResponseOutputItemAddedUpdate
                {
                    Item: FunctionCallResponseItem call
                } added:
                    _startedCalls[added.OutputIndex] = call;
                    return null;

                // 書き始めの項目は推論の中身が揃っていないことがあるので、書き終えた項目だけを使う
                case StreamingResponseOutputItemDoneUpdate done:
                    _done[done.OutputIndex] = done.Item;

                    if (done.Item is FunctionCallResponseItem finished)
                    {
                        _startedCalls[done.OutputIndex] = finished;
                    }

                    return null;

                case StreamingResponseCompletedUpdate completed:
                    return Complete(completed.Response);

                case StreamingResponseIncompleteUpdate incomplete:
                    return CutShort(incomplete.Response);

                case StreamingResponseFailedUpdate failed:
                    throw new ChatResponseFailedException(
                        failed.Response?.Error?.Code.ToString(),
                        failed.Response?.Error?.Message
                    );

                case StreamingResponseErrorUpdate error:
                    throw new ChatResponseFailedException(error.Code, error.Message);

                default:
                    return null;
            }
        }

        /// <summary>本文の断片を足して知らせる（別の項目か拒否の文へ移ったら空行を挟む）</summary>
        private void Append(string? delta, (int OutputIndex, bool IsRefusal) source)
        {
            if (string.IsNullOrEmpty(delta))
            {
                return;
            }

            var piece =
                _source is { } previous && previous != source ? MessageSeparator + delta : delta;

            _source = source;
            _text.Append(piece);
            onTextDelta(piece);
        }

        /// <summary>最後まで書き終えた応答をまとめる</summary>
        private ChatAssistantTurn Complete(ResponseResult? response)
        {
            var calls = _done.Values.OfType<FunctionCallResponseItem>().ToList();

            return new ChatAssistantTurn(
                _text.ToString(),
                BuildToolCalls(calls),
                _refused
                    ? End("refusal", ChatStopKind.Refused, response)
                    : End("completed", ChatStopKind.Normal, response),
                _refused ? null : ToOutputItems(calls),
                ToolCallsComplete: true
            );
        }

        /// <summary>途中で終わった応答をまとめる（出力の項目は戻さない）</summary>
        private ChatAssistantTurn CutShort(ResponseResult? response)
        {
            var reason = response?.IncompleteStatusDetails?.Reason?.ToString();
            var kind = reason switch
            {
                "max_output_tokens" => ChatStopKind.OutputLimit,
                "content_filter" => ChatStopKind.Refused,
                _ => ChatStopKind.Other,
            };

            // 上限で切れたときは、途中までの呼び出しも数に入れる（エンジンが実行せずにターンを失敗にする）。
            // ほかの理由では、引数が途中までの呼び出しを実行させない
            var calls =
                kind == ChatStopKind.OutputLimit
                    ? _startedCalls.Values.ToList()
                    : _done
                        .Values.OfType<FunctionCallResponseItem>()
                        .Where(call => call.Status is not FunctionCallStatus.Incomplete)
                        .ToList();

            return new ChatAssistantTurn(
                _text.ToString(),
                BuildToolCalls(calls),
                End(reason ?? "incomplete", kind, response),
                ToolCallsComplete: kind != ChatStopKind.OutputLimit
            );
        }

        /// <summary>次の要求へ戻す出力の項目を選ぶ（戻せる形でなければ null＝本文と呼び出しから組み立てる）</summary>
        private OutputItems? ToOutputItems(IReadOnlyList<FunctionCallResponseItem> calls)
        {
            // 名前か ID を補った呼び出しは、項目のまま戻すと結果と突き合わない
            if (
                calls.Any(call =>
                    string.IsNullOrEmpty(call.CallId) || string.IsNullOrEmpty(call.FunctionName)
                )
            )
            {
                return null;
            }

            // 会話を保存していないので、中身の無い推論は OpenAI の側でも復元できない
            var items = _done
                .Values.Where(item =>
                    item is not ReasoningResponseItem reasoning
                    || !string.IsNullOrEmpty(reasoning.EncryptedContent)
                )
                .ToList();

            // 推論だけを、続く項目なしに戻さない
            return items.Any(item => item is not ReasoningResponseItem)
                ? new OutputItems(items)
                : null;
        }

        /// <summary>ツールの呼び出しを中立な要求へ変換する（名前と ID の補い方・引数の修復は Chat Completions と同じ）</summary>
        private static List<ChatToolCallRequest> BuildToolCalls(
            IEnumerable<FunctionCallResponseItem> calls
        ) =>
            ChatCompletionsTurnDriver.BuildToolCalls(
                calls.Select(call =>
                {
                    var accumulator = new ChatCompletionsTurnDriver.ToolCallAccumulator
                    {
                        Id = call.CallId,
                        Name = call.FunctionName,
                    };
                    accumulator.Arguments.Append(call.FunctionArguments?.ToString());
                    return accumulator;
                })
            );

        private static ChatResponseEnd End(
            string reason,
            ChatStopKind kind,
            ResponseResult? response
        ) => new(reason, kind, response?.Usage?.OutputTokenCount, []);
    }
}
