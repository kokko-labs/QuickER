using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using QuickER.Tests.GeneratedBinaryFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// リモートの転送の失敗に対する、サーバーに届かない判定（<c>RemoteConnectivity.IsUnreachable</c>）と、変更系の操作の結果不明の包み
/// （<c>WriteOutcomeUnknownException</c>）を検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 行は <see cref="ConnectivityFailureRows"/>。転送の行は、生成クライアント（BinaryFixture の <c>HttpDocumentRemoteRepository</c>）を、
/// 名前の解決できない宛先・閉じたポート・接続を待たせる接続の口・生のソケットの偽のサーバー（<see cref="MisbehavingHttpServer"/>）・
/// 決まった状態の番号だけを返す Kestrel のどれかへ向けて 1 つの操作を流し、受け取った例外を表明する。DB を使わない（Docker 不要）。
/// </para>
/// <para>
/// 表明：受け取った例外に判定が答える値・包まれるか・包みの <c>Operation</c>・元の失敗の型と細目（行が決めているものだけ）。
/// 時間切れの行は元の失敗の内側が <see cref="TimeoutException"/> であること、呼び出し元の取り消しの行は呼び出し元のトークンが
/// 取り消されたことも見る。どの行も 30 秒で打ち切る（偽の赤の向き）。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.RemoteTransport, RuntimeTarget.Remote, ServerNone = true)]
public sealed class RemoteTransportRemoteConnectivityRuntimeTests(ITestOutputHelper output)
{
    /// <summary>行ごとの上限（相手が答えない行も、この中で時間切れか取り消しになる）</summary>
    private static readonly TimeSpan RowLimit = TimeSpan.FromSeconds(30);

    /// <summary>名前の解決できない宛先（<c>.invalid</c> は予約された最上位の名前）</summary>
    private const string UnresolvableBaseUrl = "http://quicker-connectivity-probe.invalid";

    [Theory(
        DisplayName = "[Remote/届かない判定] 転送の失敗ごとに、判定と結果不明の包みが表のとおりになる"
    )]
    [MemberData(
        nameof(ConnectivityFailureRows.TransportIds),
        MemberType = typeof(ConnectivityFailureRows)
    )]
    public async Task Transport_FailsAsDeclared(string id)
    {
        var row = ConnectivityFailureRows.Table[id];
        var input = row.Input;
        var trigger = input.Trigger!.Value;
        var operation = input.Operation!.Value;
        var ct = TestContext.Current.CancellationToken;

        using var callerCancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Exception? thrown;

        await using (var target = await StartTargetAsync(trigger, ct))
        {
            if (trigger == ConnectivityTrigger.SilentCallerCancel)
            {
                callerCancel.CancelAfter(TimeSpan.FromMilliseconds(500));
            }

            var repository = new HttpDocumentRemoteRepository(target.Client);
            thrown = await Record.ExceptionAsync(() =>
                InvokeAsync(repository, operation, callerCancel.Token).WaitAsync(RowLimit, ct)
            );
        }

        thrown.Should().NotBeNull($"{id} は失敗するはず");
        output.WriteLine($"{id}: {Describe(thrown!)}");
        AssertMatches(thrown!, input, operation);

        if (trigger == ConnectivityTrigger.SilentCallerCancel)
        {
            callerCancel.IsCancellationRequested.Should().BeTrue("呼び出し元の取り消しの行");
        }
    }

    [Theory(DisplayName = "[Remote/届かない判定] 組み立てた例外の判定が表のとおりになる")]
    [MemberData(
        nameof(ConnectivityFailureRows.ComposedIds),
        MemberType = typeof(ConnectivityFailureRows)
    )]
    public void Composed_IsJudgedAsDeclared(string id)
    {
        var input = ConnectivityFailureRows.Table[id].Input;
        var exception = input.Compose!();

        RemoteConnectivity.IsUnreachable(exception).Should().Be(input.Expected.Unreachable, id);

        // 包むかどうかは NotSent と NoAnswer の違いで決まるので、分類の関数の 3 つの段も表明する
        RemoteFailures
            .Classify(exception)
            .ToString()
            .Should()
            .Be(input.Expected.Stage!.Value.ToString(), id);
    }

    [Fact(DisplayName = "[Remote/届かない判定] 判定は null を断り、包みは null の操作と内側を断る")]
    public void NullArguments_AreRefused()
    {
        FluentActions
            .Invoking(() => RemoteConnectivity.IsUnreachable(null!))
            .Should()
            .Throw<ArgumentNullException>();
        FluentActions
            .Invoking(() => new WriteOutcomeUnknownException(null!, new HttpRequestException("x")))
            .Should()
            .Throw<ArgumentNullException>();
        FluentActions
            .Invoking(() => new WriteOutcomeUnknownException("Insert", null!))
            .Should()
            .Throw<ArgumentNullException>();
    }

    private static void AssertMatches(
        Exception thrown,
        ConnectivityFailureCase input,
        ConnectivityOperation operation
    )
    {
        var expected = input.Expected;

        RemoteConnectivity
            .IsUnreachable(thrown)
            .Should()
            .Be(expected.Unreachable, Describe(thrown));

        Exception raw;

        if (expected.Wrapped)
        {
            var wrapped = thrown.Should().BeOfType<WriteOutcomeUnknownException>().Subject;
            wrapped.Operation.Should().Be(operation.ToString());
            raw = wrapped.InnerException!;
            raw.Should().NotBeNull();
        }
        else
        {
            thrown.Should().NotBeOfType<WriteOutcomeUnknownException>(Describe(thrown));
            raw = thrown;
        }

        if (expected.RawType is { } rawType)
        {
            raw.GetType().Should().Be(rawType, Describe(raw));
        }

        if (expected.RequestError is { } requestError)
        {
            raw.Should()
                .BeOfType<HttpRequestException>()
                .Which.HttpRequestError.Should()
                .Be(requestError);
        }

        if (expected.StatusCode is { } statusCode)
        {
            raw.Should()
                .BeOfType<RemoteRepositoryException>()
                .Which.StatusCode.Should()
                .Be(statusCode);
        }

        if (
            input.Trigger is ConnectivityTrigger.ConnectTimeout or ConnectivityTrigger.SilentTimeout
        )
        {
            raw.InnerException.Should().BeOfType<TimeoutException>("時間切れの行");
        }
    }

    private static Task InvokeAsync(
        IDocumentRemoteRepository repository,
        ConnectivityOperation operation,
        CancellationToken ct
    ) =>
        operation switch
        {
            ConnectivityOperation.GetAll => repository.GetAllAsync(ct),
            ConnectivityOperation.Insert => repository.InsertAsync(NewDocument(1), ct),
            ConnectivityOperation.Update => repository.UpdateAsync(
                NewDocument(1),
                cancellationToken: ct
            ),
            ConnectivityOperation.Delete => repository.DeleteAsync(1, ct),
            ConnectivityOperation.Save => repository.SaveAsync(
                Added(NewDocument(1)),
                cancellationToken: ct
            ),
            ConnectivityOperation.SaveMany => repository.SaveAsync(
                [Added(NewDocument(1)), Added(NewDocument(2))],
                cancellationToken: ct
            ),
            ConnectivityOperation.UploadBinary => repository.WritePayloadAsync(
                1,
                new MemoryStream([1, 2, 3]),
                cancellationToken: ct
            ),
            ConnectivityOperation.DeleteBinary => repository.WritePayloadAsync(
                1,
                null,
                cancellationToken: ct
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        };

    private static DocumentEntity NewDocument(int id) =>
        new() { DocumentId = id, Title = $"doc {id}" };

    private static DocumentEntity Added(DocumentEntity entity)
    {
        entity.MarkAdded();
        return entity;
    }

    /// <summary>起こし方ごとの宛先（クライアントと、止める相手）を用意する</summary>
    private static async Task<Target> StartTargetAsync(
        ConnectivityTrigger trigger,
        CancellationToken ct
    )
    {
        switch (trigger)
        {
            case ConnectivityTrigger.NameNotResolved:
                return new Target(ClientFor(UnresolvableBaseUrl), null);

            case ConnectivityTrigger.ConnectionRefused:
                return new Target(ClientFor(ClosedPortBaseUrl()), null);

            case ConnectivityTrigger.ConnectTimeout:
            {
                // 接続の口が待ち続けるので、ConnectTimeout（1 秒）だけが決着させる。OS の接続の時間切れには頼らない
                var handler = new SocketsHttpHandler
                {
                    ConnectTimeout = TimeSpan.FromSeconds(1),
                    ConnectCallback = async (_, token) =>
                    {
                        await Task.Delay(Timeout.Infinite, token);
                        throw new InvalidOperationException("届かない");
                    },
                };

                return new Target(ClientFor("http://127.0.0.1:9", handler), null);
            }

            case ConnectivityTrigger.TlsFailure:
                return Misbehaving(MisbehavingResponse.TlsGarbage);
            case ConnectivityTrigger.SilentTimeout:
                return Misbehaving(MisbehavingResponse.Silent, TimeSpan.FromSeconds(1));
            case ConnectivityTrigger.SilentCallerCancel:
                return Misbehaving(MisbehavingResponse.Silent);
            case ConnectivityTrigger.Fin:
                return Misbehaving(MisbehavingResponse.Fin);
            case ConnectivityTrigger.Reset:
                return Misbehaving(MisbehavingResponse.Reset);
            case ConnectivityTrigger.ResetMidBody:
                return Misbehaving(MisbehavingResponse.ResetMidBody);
            case ConnectivityTrigger.NotHttp:
                return Misbehaving(MisbehavingResponse.NotHttp);
            default:
                return await StatusServerAsync(trigger, ct);
        }
    }

    private static Target Misbehaving(MisbehavingResponse response, TimeSpan? timeout = null)
    {
        var server = MisbehavingHttpServer.Start(response);
        var client = ClientFor(server.BaseUrl);

        if (timeout is { } value)
        {
            client.Timeout = value;
        }

        return new Target(client, server);
    }

    /// <summary>どのルートにも決まった状態の番号と本文を返すだけの Kestrel（生成エンドポイントを張らない）</summary>
    private static async Task<Target> StatusServerAsync(
        ConnectivityTrigger trigger,
        CancellationToken ct
    )
    {
        var (status, contentType, body) = trigger switch
        {
            ConnectivityTrigger.Status502 => (502, "text/html", "<html>bad gateway</html>"),
            ConnectivityTrigger.Status503 => (503, "text/html", "<html>unavailable</html>"),
            ConnectivityTrigger.Status504 => (504, "text/html", "<html>gateway timeout</html>"),
            ConnectivityTrigger.SuccessHtml => (200, "text/html", "<html>sign in</html>"),
            ConnectivityTrigger.Status400 => (400, "text/plain", "bad request"),
            ConnectivityTrigger.Status404 => (404, "text/plain", "not found"),
            ConnectivityTrigger.Status409 => (
                409,
                "application/json",
                JsonSerializer.Serialize(
                    new RemoteError
                    {
                        Type = "SaveConflict",
                        Message = "conflict",
                        Reason = "Modified",
                    },
                    RemoteJson.Options
                )
            ),
            ConnectivityTrigger.Status500 => (500, "text/plain", "failed"),
            _ => throw new ArgumentOutOfRangeException(nameof(trigger), trigger, null),
        };

        var server = await InProcessRemoteServer.StartAsync(
            _ => { },
            app =>
                app.Map(
                    "/{**path}",
                    async (HttpContext context) =>
                    {
                        context.Response.StatusCode = status;
                        context.Response.ContentType = contentType;
                        await context.Response.WriteAsync(body, context.RequestAborted);
                    }
                ),
            ct
        );

        return new Target(ClientFor(server.BaseUrl), server);
    }

    private static HttpClient ClientFor(string baseUrl, HttpMessageHandler? handler = null) =>
        new(handler ?? new SocketsHttpHandler(), disposeHandler: true)
        {
            BaseAddress = new Uri($"{baseUrl}{RemotePaths.DefaultPrefix}/"),
        };

    /// <summary>いま閉じたばかりの 127.0.0.1 のポート（接続を拒まれる宛先）</summary>
    private static string ClosedPortBaseUrl()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return $"http://127.0.0.1:{port}";
    }

    private static string Describe(Exception exception)
    {
        var parts = new System.Collections.Generic.List<string>();

        for (var current = exception; current is not null; current = current.InnerException)
        {
            var detail = current switch
            {
                HttpRequestException request =>
                    $"({request.HttpRequestError}, status {request.StatusCode?.ToString() ?? "none"})",
                RemoteRepositoryException remote => $"({remote.StatusCode})",
                SocketException socket => $"({socket.SocketErrorCode})",
                _ => string.Empty,
            };

            parts.Add($"{current.GetType().Name}{detail}");
        }

        return string.Join(" <- ", parts);
    }

    /// <summary>行が使うクライアントと、行の終わりに止める相手</summary>
    private sealed class Target(HttpClient client, IAsyncDisposable? server) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();

            if (server is not null)
            {
                await server.DisposeAsync();
            }
        }
    }
}
