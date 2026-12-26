using System.ClientModel;
using System.Net.Http;
using System.Text.Json;
using Anthropic.Exceptions;
using QuickER.AI.Resources;

namespace QuickER.AI;

/// <summary>
/// AI 呼び出し (OpenAI / Anthropic / ローカル LLM 等) で発生した例外を、表示言語のユーザー向けメッセージへ変換するヘルパー
/// </summary>
public static class AiErrorMessageLocalizer
{
    /// <summary>応答の途中のエラーの案内の前に置く、サービスの名前</summary>
    private const string OpenAiServiceName = "OpenAI";

    /// <summary>例外を表示言語の表示用メッセージへ変換する</summary>
    /// <param name="ex">AI 呼び出しで発生した例外</param>
    /// <returns>ユーザーへ表示するメッセージ（表示言語は OS カルチャに従う）</returns>
    public static string ToUserMessage(Exception ex)
    {
        // SDK は、送り直しても通らなかった要求の失敗を回数ぶんまとめて投げる。利用者に要るのは最後の 1 つの理由
        if (ex is AggregateException { InnerExceptions: [.., var last] })
        {
            return ToUserMessage(last);
        }

        // 応答が無かった失敗（接続を断られた・応答の前に切れた）は、HTTP の番号が 0 で届く
        if (ex is ClientResultException { Status: 0 })
        {
            return WithDetail(Strings.Ai_ConnectionFailed, ex.Message);
        }

        if (ex is ClientResultException cre)
        {
            return TranslateClientResult(cre);
        }

        if (ex is AnthropicApiException aae)
        {
            // Message は番号・要求の ID・道を連ねた文なので、本文の error.message を優先して取り出す
            var (_, detail) = ParseErrorBody(aae.ResponseBody, aae.ResponseBody);
            return TranslateStatus((int)aae.StatusCode, detail);
        }

        if (ex is ChatResponseFailedException failed)
        {
            return TranslateResponseFailure(failed);
        }

        if (ex is ChatResponseInterruptedException interrupted)
        {
            return WithDetail(
                interrupted.FromLocalServer
                    ? Strings.Ai_LocalResponseInterrupted
                    : Strings.Ai_ResponseInterrupted,
                interrupted.InnerException?.Message
            );
        }

        if (ex is AnthropicIOException)
        {
            return WithDetail(Strings.Ai_ConnectionFailed, ex.Message);
        }

        if (ex is JsonException)
        {
            return Strings.Ai_JsonParseError;
        }

        if (ex is TaskCanceledException || ex is OperationCanceledException)
        {
            return Strings.Ai_Timeout;
        }

        if (ex is HttpRequestException)
        {
            return WithDetail(Strings.Ai_ConnectionFailed, ex.Message);
        }

        return Strings.Ai_Unexpected + ex.Message;
    }

    /// <summary>表示用の要約に、原因の生の文言を「詳細: …」の行として添える</summary>
    /// <param name="summary">何が起きたかと次に何をすればよいかを述べた、表示言語の要約</param>
    /// <param name="detail">原因の生の文言（例外の文言・バックエンドが報告した文）。空なら要約だけを返す</param>
    /// <returns>要約、または「要約＋改行＋詳細: 原因」</returns>
    /// <remarks>
    /// API キー接続の接続失敗と、CLI 系のエンジン（Claude Code / Codex / Copilot）のターン失敗が同じ形で出す。
    /// 原因を隠さずに残すのは、要約だけでは利用者が状況を照合できないため。
    /// </remarks>
    internal static string WithDetail(string summary, string? detail) =>
        string.IsNullOrWhiteSpace(detail)
            ? summary
            : summary + Environment.NewLine + Strings.Ai_DetailLabel + detail;

    /// <summary>HTTP エラー (<see cref="ClientResultException"/>) を OpenAI のエラーコードと HTTP ステータスに基づく表示用メッセージへ変換する</summary>
    private static string TranslateClientResult(ClientResultException ex)
    {
        // エラーコードが特定できればコード別の対処方法を優先して案内し、不明な場合は HTTP ステータス別の汎用メッセージへフォールバックする
        var (code, message) = ParseOpenAiError(ex);
        var status = ex.Status;

        return DescribeOpenAiCode(code) is { } description
            ? $"HTTP {status}" + description
            : TranslateStatus(status, message);
    }

    /// <summary>応答の途中のエラー（<see cref="ChatResponseFailedException"/>）を表示用メッセージへ変換する</summary>
    /// <remarks>コードの案内は HTTP のエラーと同じ文を使う。HTTP の番号が無いので、代わりにサービスの名前を前に置く。</remarks>
    private static string TranslateResponseFailure(ChatResponseFailedException ex)
    {
        if (DescribeOpenAiCode(ex.Code) is { } description)
        {
            return OpenAiServiceName + description;
        }

        return ex.Code == "server_error"
            ? WithDetail(OpenAiServiceName + Strings.Ai_Http_ServerError, ex.ServiceMessage)
            : WithDetail(Strings.Ai_ResponseFailed, ex.ServiceMessage ?? ex.Code);
    }

    /// <summary>OpenAI のエラーコードごとの対処の案内（先頭に空白を持ち、前置きに続けて使う。案内の無いコードは null）</summary>
    /// <remarks>HTTP のエラーと応答の途中のエラーの両方が通す。</remarks>
    private static string? DescribeOpenAiCode(string? code) =>
        code switch
        {
            "insufficient_quota" => Strings.Ai_Http_InsufficientQuota
                + Environment.NewLine
                + Strings.Ai_Http_InsufficientQuotaBilling,
            "invalid_api_key" => Strings.Ai_Http_InvalidApiKey,
            "model_not_found" => Strings.Ai_Http_ModelNotFound,
            "context_length_exceeded" => Strings.Ai_Http_ContextLengthExceeded,
            "rate_limit_exceeded" => Strings.Ai_Http_RateLimitExceeded,
            "billing_hard_limit_reached" => Strings.Ai_Http_BillingHardLimit,
            _ => null,
        };

    /// <summary>HTTP ステータスに基づく表示用メッセージへ変換する（OpenAI・Anthropic の両 SDK の HTTP エラーで共有する）</summary>
    /// <param name="status">HTTP ステータスコード</param>
    /// <param name="message">サーバーが返したエラーメッセージ（無ければ空）</param>
    private static string TranslateStatus(int status, string? message)
    {
        var prefix = $"HTTP {status}";

        return status switch
        {
            401 => prefix + Strings.Ai_Http_401,
            403 => prefix + Strings.Ai_Http_403,
            404 => prefix + Strings.Ai_Http_404,
            408 => prefix + Strings.Ai_Http_408,
            429 => prefix + Strings.Ai_Http_429,
            >= 500 => prefix
                + Strings.Ai_Http_ServerError
                + (
                    string.IsNullOrEmpty(message)
                        ? ""
                        : Environment.NewLine + Strings.Ai_DetailLabel + message
                ),
            _ => prefix
                + (
                    string.IsNullOrEmpty(message)
                        ? Strings.Ai_Http_GenericCommError
                        : ": " + message
                ),
        };
    }

    /// <summary>OpenAI エラーレスポンス本文 (JSON) からエラーコードとメッセージを抽出する</summary>
    /// <returns>エラーコード (特定できない場合は null) と表示用メッセージのタプル</returns>
    private static (string? Code, string Message) ParseOpenAiError(ClientResultException ex)
    {
        string? raw;

        try
        {
            raw = ex.GetRawResponse()?.Content?.ToString();
        }
        catch
        {
            raw = null;
        }

        return ParseErrorBody(raw, ex.Message);
    }

    /// <summary>
    /// エラーレスポンス本文 (JSON) の <c>error.code</c> / <c>error.message</c> を抽出する。
    /// OpenAI（<c>{"error":{"code","message"}}</c>）と Anthropic（<c>{"type":"error","error":{"type","message"}}</c>）は
    /// 同じ <c>error.message</c> を持つため共有する（Anthropic は <c>code</c> を持たないので常に null）
    /// </summary>
    /// <param name="raw">レスポンス本文（無ければ null）</param>
    /// <param name="fallback">本文から取り出せないときに使うメッセージ</param>
    /// <returns>エラーコード (特定できない場合は null) と表示用メッセージのタプル</returns>
    private static (string? Code, string Message) ParseErrorBody(string? raw, string fallback)
    {
        try
        {
            if (string.IsNullOrEmpty(raw))
            {
                return (null, fallback);
            }

            using var doc = JsonDocument.Parse(raw);

            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                var code =
                    err.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String
                        ? c.GetString()
                        : null;
                var msg =
                    err.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                        ? m.GetString()
                        : null;
                return (code, msg ?? fallback);
            }
        }
        catch
        {
            // 本文が JSON でない・想定形式と異なる場合は既定のメッセージを使う
        }

        return (null, fallback);
    }
}
