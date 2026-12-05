using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Json.Schema;
using Xunit.Sdk;

namespace QuickER.Tests.Integration;

/// <summary>
/// 生成クライアントが実際に送り受けした要求と応答を記録し、同じプロセスのサーバーが作る OpenAPI の説明書と照らす
/// （説明書と通信の一致の照合）
/// </summary>
/// <remarks>
/// <para>
/// 照らすこと：路と HTTP メソッドが説明書の操作にあること・応答の状態コードがその操作に宣言されていること・
/// 応答の本文の種類（<c>application/json</c> など）が宣言と同じこと・JSON の要求と応答の本文がその操作のスキーマ
/// （JSON Schema 2020-12）に合うこと・必須の問い合わせの引数（バイナリ転送の <c>id</c>）があること。
/// 応答は常に照らし、要求はサーバーが受け付けたもの（2xx と 409）だけを照らす（説明書の要求のスキーマは、サーバーが受け付ける
/// 要求を全部許さなければならない。わざと契約に反する値を送って 400 / 500 で断られる要求は照らさない）。
/// 説明書の変換（<c>AddGeneratedRemoteOpenApi</c>）がプロパティ名・値オブジェクト・列挙・結果の型のどれかで通信とずれると、
/// 生成クライアントの普段の要求・応答がスキーマに合わずに赤になる。
/// </para>
/// <para>
/// <c>format</c> は検証として読む（JsonSchema.Net の <c>RequireFormatValidation</c>）。<c>date-time</c>・<c>date</c>・<c>time</c>・<c>uuid</c> など
/// JsonSchema.Net が知る形式は値の形まで照らし、<c>int32</c>・<c>double</c>・<c>byte</c> など知らない形式は通す。時差を運ばない
/// <c>DateTime</c> の位置に <c>date-time</c> が残ると、時差の無い値がその形式に合わずに赤になる。
/// 説明書のスキーマは <c>$schema</c> を持たず、JsonSchema.Net は今でも既定で知る形式を検証する。
/// 2020-12 の方言を宣言したスキーマでは既定が注釈だけになるので、方言の宣言に依らず検証させるために明示する。
/// </para>
/// <para>
/// 生存確認の路（<c>health</c>）は説明書から外してあるので照らさない。それ以外で説明書に無い路は違反にする。
/// 照らすのは生成クライアントが送ったものだけ（素の <see cref="HttpClient"/> でわざと壊した要求を送るテストは記録しない）。
/// バイナリ転送の本文（<c>application/octet-stream</c>）は流しっぱなしで読むので、種類と状態コードだけを照らす。
/// </para>
/// <para>
/// 置き場は Integration のプロジェクト直下（TestSupport でない）。JsonSchema.Net と ASP.NET Core の OpenAPI は
/// このプロジェクトだけの依存で、QuickER.Tests の TestSupport へ置くと Compile リンクの相手（QuickER.Tests）にも
/// 検証の依存が要る。JsonSchema.Net は MIT の最後の版 8.0.5 に固定している（9.0.0 から OSMF EULA）。
/// </para>
/// </remarks>
internal sealed class OpenApiWireCheck : IDisposable
{
    private readonly ConcurrentQueue<WireExchange> _exchanges = new();

    /// <summary>記録を始める</summary>
    /// <param name="documentKey">説明書の写しを使い回す鍵（同じ生成コードのサーバーなら同じ説明書になる）</param>
    public OpenApiWireCheck(string documentKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentKey);
        DocumentKey = documentKey;
        Handler = new RecordingHandler(_exchanges) { InnerHandler = new SocketsHttpHandler() };
    }

    /// <summary>説明書の写しを使い回す鍵</summary>
    public string DocumentKey { get; }

    /// <summary>生成クライアントの <see cref="HttpClient"/> に渡す記録のハンドラ</summary>
    public DelegatingHandler Handler { get; }

    /// <summary>記録した要求の数</summary>
    public int Count => _exchanges.Count;

    /// <summary>記録のハンドラを通す <see cref="HttpClient"/>（ベースアドレスは末尾をスラッシュにする）を作る</summary>
    public HttpClient CreateClient(string baseAddress) =>
        new(Handler, disposeHandler: false)
        {
            BaseAddress = new Uri(baseAddress.TrimEnd('/') + "/"),
        };

    /// <summary>
    /// 記録した要求と応答を説明書と照らし、違反があれば並べて投げる
    /// </summary>
    /// <param name="server">説明書を作るサーバー（OpenAPI を登録して起動したもの）</param>
    /// <param name="ct">取り消し</param>
    public async Task VerifyAsync(InProcessRemoteServer server, CancellationToken ct)
    {
        var validator = await Validators
            .GetOrAdd(
                DocumentKey,
                _ => new Lazy<Task<WireValidator>>(async () =>
                    new WireValidator(DocumentKey, await server.OpenApiDocumentJsonAsync(ct))
                )
            )
            .Value;
        var violations = _exchanges.SelectMany(validator.Check).Distinct().ToList();

        if (violations.Count > 0)
        {
            throw new XunitException(
                $"OpenAPI の説明書（{DocumentKey}）と通信が食い違う（{violations.Count} 件）：\n"
                    + string.Join("\n", violations.Take(20))
            );
        }
    }

    /// <inheritdoc />
    public void Dispose() => Handler.Dispose();

    /// <summary>説明書ごとの検証器（説明書は生成コードで決まるので、鍵ごとに 1 回だけ作る）</summary>
    private static readonly ConcurrentDictionary<string, Lazy<Task<WireValidator>>> Validators =
        new(StringComparer.Ordinal);

    /// <summary>1 往復の記録</summary>
    /// <param name="Method">HTTP メソッド（小文字）</param>
    /// <param name="Path">路（問い合わせを除く）</param>
    /// <param name="QueryNames">問い合わせの引数の名前</param>
    /// <param name="RequestMediaType">要求の本文の種類（本文が無ければ null）</param>
    /// <param name="RequestJson">JSON の要求の本文（JSON でなければ null）</param>
    /// <param name="Status">応答の状態コード</param>
    /// <param name="ResponseMediaType">応答の本文の種類（本文の種類が無ければ null）</param>
    /// <param name="ResponseJson">JSON の応答の本文（JSON でなければ null）</param>
    internal sealed record WireExchange(
        string Method,
        string Path,
        IReadOnlyList<string> QueryNames,
        string? RequestMediaType,
        string? RequestJson,
        int Status,
        string? ResponseMediaType,
        string? ResponseJson
    );

    /// <summary>要求と応答を記録するハンドラ（JSON の本文は読み込んでから流す）</summary>
    private sealed class RecordingHandler(ConcurrentQueue<WireExchange> exchanges)
        : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var requestMediaType = request.Content?.Headers.ContentType?.MediaType;
            string? requestJson = null;

            if (request.Content is not null && IsJson(request.Content.Headers.ContentType))
            {
                await request.Content.LoadIntoBufferAsync(cancellationToken);
                requestJson = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            var response = await base.SendAsync(request, cancellationToken);
            var responseMediaType = response.Content.Headers.ContentType?.MediaType;
            string? responseJson = null;

            if (IsJson(response.Content.Headers.ContentType))
            {
                await response.Content.LoadIntoBufferAsync(cancellationToken);
                responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
            }

            var uri = request.RequestUri!;
            exchanges.Enqueue(
                new WireExchange(
                    request.Method.Method.ToLowerInvariant(),
                    uri.AbsolutePath,
                    QueryNamesOf(uri.Query),
                    requestMediaType,
                    requestJson,
                    (int)response.StatusCode,
                    responseMediaType,
                    responseJson
                )
            );

            return response;
        }

        private static bool IsJson(MediaTypeHeaderValue? contentType) =>
            string.Equals(contentType?.MediaType, "application/json", StringComparison.Ordinal);

        private static IReadOnlyList<string> QueryNamesOf(string query) =>
            query
                .TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => Uri.UnescapeDataString(pair.Split('=')[0]))
                .ToList();
    }

    /// <summary>1 つの説明書に照らす検証器</summary>
    private sealed class WireValidator
    {
        private readonly JsonElement _document;
        private readonly Uri _documentUri;
        private readonly BuildOptions _buildOptions;
        private readonly ConcurrentDictionary<string, Lazy<JsonSchema>> _schemas = new(
            StringComparer.Ordinal
        );

        public WireValidator(string key, string documentJson)
        {
            _document = JsonDocument.Parse(documentJson).RootElement.Clone();
            _documentUri = new Uri(
                $"https://quicker.test/{Uri.EscapeDataString(key)}/openapi.json"
            );
            var registry = new SchemaRegistry();
            registry.Register(_documentUri, new JsonElementBaseDocument(_document, _documentUri));
            _buildOptions = new BuildOptions { SchemaRegistry = registry };
        }

        /// <summary>1 往復を照らし、違反の文を返す</summary>
        public IEnumerable<string> Check(WireExchange exchange)
        {
            var where = $"{exchange.Method.ToUpperInvariant()} {exchange.Path} → {exchange.Status}";

            if (exchange.Path.EndsWith("/health", StringComparison.Ordinal))
            {
                yield break;
            }

            if (
                !_document.GetProperty("paths").TryGetProperty(exchange.Path, out var pathItem)
                || !pathItem.TryGetProperty(exchange.Method, out var operation)
            )
            {
                yield return $"{where}：説明書に無い操作";
                yield break;
            }

            var operationPointer = $"/paths/{EscapePointer(exchange.Path)}/{exchange.Method}";

            // 要求は、サーバーが受け付けたもの（2xx と、本文を読めた 409）だけを照らす。説明書の要求のスキーマは「受け付ける
            // 要求を全部許す」ことを表明する。シナリオがわざと送る契約違反（NOT NULL の列の null など）は 400 / 500 で
            // 断られるので照らさない（応答は状態コードに依らず照らす）
            if (exchange.Status is < 400 or 409)
            {
                foreach (
                    var violation in CheckRequest(exchange, operation, operationPointer, where)
                )
                {
                    yield return violation;
                }
            }

            var status = exchange.Status.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            );

            if (
                !operation.TryGetProperty("responses", out var responses)
                || !responses.TryGetProperty(status, out var response)
            )
            {
                yield return $"{where}：宣言の無い状態コード";
                yield break;
            }

            var declaredMedia = response.TryGetProperty("content", out var content)
                ? content.EnumerateObject().Select(media => media.Name).ToList()
                : [];

            if (exchange.ResponseMediaType is { } mediaType && !declaredMedia.Contains(mediaType))
            {
                yield return $"{where}：宣言の無い本文の種類 {mediaType}（宣言：{string.Join(", ", declaredMedia)}）";
                yield break;
            }

            if (exchange.ResponseJson is { } body)
            {
                foreach (
                    var violation in Evaluate(
                        $"{operationPointer}/responses/{status}/content/application~1json/schema",
                        body,
                        $"{where}：応答の本文"
                    )
                )
                {
                    yield return violation;
                }
            }
        }

        /// <summary>要求の本文と必須の問い合わせの引数を照らす</summary>
        private IEnumerable<string> CheckRequest(
            WireExchange exchange,
            JsonElement operation,
            string operationPointer,
            string where
        )
        {
            if (operation.TryGetProperty("parameters", out var parameters))
            {
                foreach (var parameter in parameters.EnumerateArray())
                {
                    if (
                        parameter.GetProperty("in").GetString() == "query"
                        && parameter.TryGetProperty("required", out var required)
                        && required.GetBoolean()
                        && !exchange.QueryNames.Contains(parameter.GetProperty("name").GetString())
                    )
                    {
                        yield return $"{where}：必須の問い合わせの引数 {parameter.GetProperty("name").GetString()} が無い";
                    }
                }
            }

            if (!operation.TryGetProperty("requestBody", out var requestBody))
            {
                // 引数の無い操作（GetAll・引数の無い名前付きクエリ）にも、生成クライアントは PostAsJsonAsync(null) で
                // JSON の null を送る。サーバーはその本文を読まないので、本文なしと同じに扱う
                if (exchange.RequestMediaType is not null && exchange.RequestJson?.Trim() != "null")
                {
                    yield return $"{where}：宣言の無い要求の本文（{exchange.RequestMediaType}）";
                }

                yield break;
            }

            var declaredMedia = requestBody
                .GetProperty("content")
                .EnumerateObject()
                .Select(media => media.Name)
                .ToList();

            if (exchange.RequestMediaType is null)
            {
                if (
                    requestBody.TryGetProperty("required", out var required)
                    && required.GetBoolean()
                )
                {
                    yield return $"{where}：必須の要求の本文が無い";
                }

                yield break;
            }

            if (!declaredMedia.Contains(exchange.RequestMediaType))
            {
                yield return $"{where}：宣言の無い要求の本文の種類 {exchange.RequestMediaType}（宣言：{string.Join(", ", declaredMedia)}）";
                yield break;
            }

            if (exchange.RequestJson is { } body)
            {
                foreach (
                    var violation in Evaluate(
                        $"{operationPointer}/requestBody/content/application~1json/schema",
                        body,
                        $"{where}：要求の本文"
                    )
                )
                {
                    yield return violation;
                }
            }
        }

        /// <summary>説明書の中の位置のスキーマで JSON を評価し、合わなければ最初の数件の理由を返す</summary>
        private IEnumerable<string> Evaluate(string pointer, string json, string what)
        {
            var schema = _schemas
                .GetOrAdd(
                    pointer,
                    p => new Lazy<JsonSchema>(() =>
                        JsonSchema.FromText(
                            $$"""{"$schema":"https://json-schema.org/draft/2020-12/schema","$ref":"{{_documentUri}}#{{p}}"}""",
                            _buildOptions
                        )
                    )
                )
                .Value;

            using var instance = JsonDocument.Parse(json);
            var results = schema.Evaluate(
                instance.RootElement,
                new EvaluationOptions
                {
                    OutputFormat = OutputFormat.List,
                    // format は方言の宣言に依らず検証として読む（時差の無い日時に date-time が残ると赤にする）
                    RequireFormatValidation = true,
                }
            );

            if (results.IsValid)
            {
                yield break;
            }

            var reasons = (results.Details ?? [])
                .Where(detail => detail.Errors is { Count: > 0 })
                .SelectMany(detail =>
                    detail.Errors!.Select(error =>
                        $"{detail.InstanceLocation} {error.Key}: {error.Value}"
                    )
                )
                .Distinct()
                .Take(5)
                .ToList();

            yield return $"{what}がスキーマに合わない：{string.Join("; ", reasons)}｜本文：{Shorten(json)}";
        }

        private static string EscapePointer(string segment) =>
            segment
                .Replace("~", "~0", StringComparison.Ordinal)
                .Replace("/", "~1", StringComparison.Ordinal);

        private static string Shorten(string json) => json.Length <= 300 ? json : json[..300] + "…";
    }
}
