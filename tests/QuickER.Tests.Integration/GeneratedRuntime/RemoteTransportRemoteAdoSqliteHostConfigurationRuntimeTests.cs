using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuickER.Tests.GeneratedBinaryFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 生成したリモートサーバーを、ホストの構成（サーバーのタイムアウト・本文のバッファリング・HTTP/2・
/// エンドポイントのメタデータ）を変えて実 HTTP（in-process の Kestrel）で流すテスト
/// </summary>
/// <remarks>
/// <para>
/// 既存のリモートのテストは、既定の構成のホストでしか流していない。ホストが足すミドルウェアや設定は、
/// 要求のトークン・本文のストリーム・例外の型を変えるので、既定の構成で緑でも、利用者の構成では黙って成功を
/// 返したり（タイムアウト）、すべての要求が失敗したり（バッファリング）する。
/// </para>
/// <para>
/// 図は無制限バイナリ列の除外が効く BinaryFixture（SQLite の QuickER 版 Repository）で、クライアントは
/// 生成された HTTP のリモート実装を使う。500 のフックは、生成したグループへ後から
/// <see cref="RemoteErrorDetailPolicy"/> を付けて観測する（エンドポイントのメタデータは最後のものが使われる）。
/// </para>
/// <para>
/// HTTP/2 の行のうち、平文の行はサーバーを HTTP/2 だけで待ち受け、ALPN の行は HTTPS（テストの中で作る自己署名の証明書
/// <see cref="TestHttpsCertificate"/>）で Kestrel の既定のまま待ち受ける。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(
    RuntimeFeatures.RemoteTransport,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlite
)]
public sealed class RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests(
    ITestOutputHelper output
) : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();

    public void Dispose() => _db.Dispose();

    /// <summary>要求の本文の上限を表すエンドポイントのメタデータ（グループへ付ける）</summary>
    private sealed class SizeLimit(long limit) : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => limit;
    }

    /// <summary>
    /// 先頭だけを返して止まる、シークできないストリーム（送信が途中で止まるクライアント）。
    /// <paramref name="resumeAfter"/> を渡すと、その時間の後に残り（<paramref name="total"/> まで）を返す（遅いクライアント）
    /// </summary>
    private sealed class StallingStream(int head, TimeSpan? resumeAfter = null, int total = 0)
        : Stream
    {
        private int _remaining = head;
        private int _rest = Math.Max(0, total - head);
        private bool _resumed;

        /// <summary>先頭を返し終えた（サーバーが本文を読み始めた）ことの合図</summary>
        public TaskCompletionSource HeadSent { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            if (_remaining > 0)
            {
                var count = Math.Min(_remaining, buffer.Length);
                buffer.Span[..count].Fill(7);
                _remaining -= count;
                return count;
            }

            HeadSent.TrySetResult();

            if (resumeAfter is null)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return 0;
            }

            if (!_resumed)
            {
                await Task.Delay(resumeAfter.Value, cancellationToken);
                _resumed = true;
            }

            if (_rest == 0)
            {
                return 0;
            }

            var rest = Math.Min(_rest, buffer.Length);
            buffer.Span[..rest].Fill(8);
            _rest -= rest;
            return rest;
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    /// <summary>決まった中身を返す、シークできないストリーム（長さを宣言しない送信＝chunked）</summary>
    private sealed class ForwardOnlyStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    /// <summary>
    /// どの要求の版も HTTP/2 に書き換えて送る（要求を作った側の版の設定に依らない。HttpClient の設定だけで HTTP/2 にする構成は
    /// <see cref="Protocol.Http2ViaClientDefaults"/>）
    /// </summary>
    private sealed class Http2Handler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            request.Version = HttpVersion.Version20;
            request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
            return base.SendAsync(request, cancellationToken);
        }
    }

    /// <summary>
    /// 要求の寿命の差し替え：要求のトークンを自分で持ち、テストが決めた時点で立てる（区切り 21 の
    /// RemoteTransportRemoteServerEngineRuntimeTests の ControlledLifetime と同じ形）
    /// </summary>
    private sealed class EarlyAbortLifetime(IHttpRequestLifetimeFeature inner)
        : IHttpRequestLifetimeFeature
    {
        private readonly CancellationTokenSource _source = new();

        public CancellationToken RequestAborted
        {
            get => _source.Token;
            set { }
        }

        public void Abort() => inner.Abort();

        /// <summary>ホストが切断を知った状態にする（接続を中断済みとして記録してから、トークンを立てる）</summary>
        public void SignalHostKnows()
        {
            inner.Abort();
            _source.Cancel();
        }
    }

    /// <summary>
    /// 本文の読み取りで投げた例外を記録し、<paramref name="onFailure"/> を呼んでから、そのまま流す
    /// （HTTP/2 のケースでは、ここで要求のトークンを立てて「分類の前にトークンが立っている」状態を作る）
    /// </summary>
    private sealed class RecordingBody(
        Stream inner,
        ConcurrentQueue<Exception> thrown,
        Action? onFailure = null
    ) : Stream
    {
        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            try
            {
                return await inner.ReadAsync(buffer, cancellationToken);
            }
            catch (Exception ex)
            {
                thrown.Enqueue(ex);
                onFailure?.Invoke();
                throw;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// 生成クライアントの要求の版の作り方とサーバーの待ち受け方（平文の 3 つは、サーバーが HTTP/1.1 以外なら HTTP/2 だけを受ける。
    /// <c>ViaAlpn</c> の 2 つは、サーバーが HTTPS で Kestrel の既定＝HTTP/1.1 と HTTP/2 を受け、版を ALPN で交渉する）
    /// </summary>
    public enum Protocol
    {
        /// <summary>既定の HttpClient（HTTP/1.1）</summary>
        Http11,

        /// <summary>どの要求の版も書き換えるハンドラー（<see cref="Http2Handler"/>）で HTTP/2 にする</summary>
        Http2ViaHandler,

        /// <summary>
        /// HttpClient の <see cref="HttpClient.DefaultRequestVersion"/> と <see cref="HttpClient.DefaultVersionPolicy"/> だけで
        /// HTTP/2 にする（利用者が HttpClient ファクトリ版の登録で設定する形。生成クライアントが自分で作る要求も、この設定に
        /// 従わなければ HTTP/2 で届かない）
        /// </summary>
        Http2ViaClientDefaults,

        /// <summary>
        /// HTTPS のサーバー（Kestrel の既定で HTTP/1.1 と HTTP/2 を受ける）へ、既定の HttpClient（HTTP/1.1）で送る（ALPN で
        /// HTTP/1.1 に決まる。<see cref="Http2ViaAlpn"/> の対照）
        /// </summary>
        Http11ViaAlpn,

        /// <summary>
        /// HTTPS のサーバー（Kestrel の既定で HTTP/1.1 と HTTP/2 を受ける）へ、HttpClient の
        /// <see cref="HttpClient.DefaultRequestVersion"/> を HTTP/2・<see cref="HttpClient.DefaultVersionPolicy"/> を
        /// <see cref="HttpVersionPolicy.RequestVersionOrLower"/> にして送る（ALPN で HTTP/2 に決まる。docs が勧める形）
        /// </summary>
        Http2ViaAlpn,
    }

    /// <summary>その作り方の要求がサーバーに届くときの版（<c>HttpContext.Request.Protocol</c>）</summary>
    private static string ExpectedProtocol(Protocol protocol) =>
        protocol is Protocol.Http11 or Protocol.Http11ViaAlpn ? "HTTP/1.1" : "HTTP/2";

    /// <summary>サーバーが HTTPS で待ち受け、版を ALPN で交渉する作り方か</summary>
    private static bool IsAlpn(Protocol protocol) =>
        protocol is Protocol.Http11ViaAlpn or Protocol.Http2ViaAlpn;

    /// <summary>ホストの構成</summary>
    private sealed record HostOptions
    {
        public TimeSpan? RequestTimeout { get; init; }

        public Action<WebApplication>? Middleware { get; init; }

        public Action<RouteGroupBuilder>? Group { get; init; }

        public ISaveHook<DocumentEntity>? SaveHook { get; init; }

        public Action<HttpContext, Exception>? OnServerError { get; init; }

        public Protocol Protocol { get; init; } = Protocol.Http11;

        /// <summary>生成クライアントのハンドラーの 100 Continue の待ち時間（null は既定の 1 秒）</summary>
        public TimeSpan? ExpectContinueTimeout { get; init; }
    }

    /// <summary>起動したホストとクライアント</summary>
    private sealed class Host : IAsyncDisposable
    {
        public required InProcessRemoteServer Server { get; init; }

        public required ServiceProvider Client { get; init; }

        public required HttpClient Raw { get; init; }

        public required RecordingLoggerProvider Log { get; init; }

        public required ConcurrentQueue<Exception> Hooks { get; init; }

        public required SemaphoreSlim Completed { get; init; }

        /// <summary>サーバーに届いた要求（メソッド・パス・<c>HttpContext.Request.Protocol</c>）を届いた順に</summary>
        public required ConcurrentQueue<(
            string Method,
            string Path,
            string Protocol
        )> Requests { get; init; }

        public IDocumentRemoteRepository Documents =>
            Client.GetRequiredService<IDocumentRemoteRepository>();

        /// <summary>サーバーが要求を処理し終えるのを待つ</summary>
        public async Task WaitCompletedAsync()
        {
            (await Completed.WaitAsync(TimeSpan.FromSeconds(15), Ct))
                .Should()
                .BeTrue("サーバーが要求を処理し終える");
        }

        public async ValueTask DisposeAsync()
        {
            Raw.Dispose();
            await Client.DisposeAsync();
            await Server.DisposeAsync();
        }
    }

    /// <summary>ホストを起動する</summary>
    private async Task<Host> StartAsync(HostOptions options)
    {
        var log = new RecordingLoggerProvider();
        var hooks = new ConcurrentQueue<Exception>();
        var completed = new SemaphoreSlim(0);
        var requests = new ConcurrentQueue<(string Method, string Path, string Protocol)>();

        await _db.ApplyDdlAsync(BinaryFixtureDefinition.Build(), Ct);

        var server = await InProcessRemoteServer.StartAsync(
            services =>
            {
                services.AddGeneratedSqliteRepositories(_db.ReadWriteCreateConnectionString);

                if (options.SaveHook is not null)
                {
                    services.AddSingleton(options.SaveHook);
                }

                if (options.RequestTimeout is not null)
                {
                    services.AddRequestTimeouts();
                }
            },
            app =>
            {
                // 要求を処理し終えたことを、ほかのミドルウェアより外側で数える（届いた要求の版もここで記録する）
                app.Use(
                    async (context, next) =>
                    {
                        requests.Enqueue(
                            (
                                context.Request.Method,
                                context.Request.Path.Value ?? "",
                                context.Request.Protocol
                            )
                        );

                        try
                        {
                            await next(context);
                        }
                        finally
                        {
                            completed.Release();
                        }
                    }
                );
                options.Middleware?.Invoke(app);

                if (options.RequestTimeout is not null)
                {
                    app.UseRequestTimeouts();
                }

                var group = app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous);
                group.WithMetadata(
                    new RemoteErrorDetailPolicy(
                        false,
                        options.OnServerError ?? ((_, ex) => hooks.Enqueue(ex))
                    )
                );

                if (options.RequestTimeout is { } timeout)
                {
                    group.WithRequestTimeout(timeout);
                }

                options.Group?.Invoke(group);
            },
            Ct,
            builder =>
            {
                builder.Logging.AddProvider(log);
                builder.Logging.SetMinimumLevel(LogLevel.Debug);

                if (IsAlpn(options.Protocol))
                {
                    // Protocols は設定しない（Kestrel の既定の HTTP/1.1 と HTTP/2 を ALPN で交渉する）
                    TestHttpsCertificate.UseOn(builder);
                }
                else if (options.Protocol != Protocol.Http11)
                {
                    builder.WebHost.ConfigureKestrel(kestrel =>
                        kestrel.ConfigureEndpointDefaults(listen =>
                            listen.Protocols = HttpProtocols.Http2
                        )
                    );
                }
            }
        );

        var baseAddress = server.BaseAddress(RemotePaths.DefaultPrefix);

        // スコープごとに呼ばれるので、ハンドラーも呼び出しごとに作る（HttpClient の破棄がハンドラーを破棄する）
        HttpClient CreateClient()
        {
            var sockets = new SocketsHttpHandler();

            if (IsAlpn(options.Protocol))
            {
                TestHttpsCertificate.Trust(sockets);
            }

            if (options.ExpectContinueTimeout is { } expectContinueTimeout)
            {
                sockets.Expect100ContinueTimeout = expectContinueTimeout;
            }

            var clientBaseAddress = new Uri(baseAddress + "/");

            return options.Protocol switch
            {
                Protocol.Http2ViaHandler => new HttpClient(new Http2Handler(sockets))
                {
                    BaseAddress = clientBaseAddress,
                },
                Protocol.Http2ViaClientDefaults => new HttpClient(sockets)
                {
                    BaseAddress = clientBaseAddress,
                    DefaultRequestVersion = HttpVersion.Version20,
                    DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact,
                },
                Protocol.Http2ViaAlpn => new HttpClient(sockets)
                {
                    BaseAddress = clientBaseAddress,
                    DefaultRequestVersion = HttpVersion.Version20,
                    DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
                },
                _ => new HttpClient(sockets) { BaseAddress = clientBaseAddress },
            };
        }

        var client = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(_ => CreateClient())
            .BuildServiceProvider();

        return new Host
        {
            Server = server,
            Client = client,
            Raw = IsAlpn(options.Protocol)
                ? new HttpClient(TestHttpsCertificate.CreateHandler())
                {
                    BaseAddress = new Uri(baseAddress + "/"),
                }
                : new HttpClient { BaseAddress = new Uri(baseAddress + "/") },
            Log = log,
            Hooks = hooks,
            Completed = completed,
            Requests = requests,
        };
    }

    /// <summary>文書 1 を payload つきで入れる（サーバーが処理し終えるのを待ち、その完了の数を使い切る）</summary>
    /// <remarks>
    /// 完了は最も外側のミドルウェアの finally で数えるので、クライアントが応答を受け取った後に数えられることがある。
    /// ここで待って使い切らないと、後で調べたい要求の完了を待つつもりの <see cref="Host.WaitCompletedAsync"/> が、
    /// この挿入の完了で先に戻ってしまう。
    /// </remarks>
    private static async Task InsertDocumentAsync(Host host, byte[] payload)
    {
        await host.Documents.InsertAsync(
            new DocumentEntity
            {
                DocumentId = 1,
                Title = "alpha",
                Payload = payload,
                Thumb = [],
            },
            Ct
        );
        await host.WaitCompletedAsync();
    }

    /// <summary>文書 1 を payload つきで、リモートを通さずに入れる</summary>
    private async Task InsertDirectlyAsync(byte[] payload)
    {
        await using var direct = new ServiceCollection()
            .AddGeneratedSqliteRepositories(_db.ReadWriteCreateConnectionString)
            .BuildServiceProvider();
        await direct
            .GetRequiredService<IDocumentRepository>()
            .InsertAsync(
                new DocumentEntity
                {
                    DocumentId = 1,
                    Title = "alpha",
                    Payload = payload,
                    Thumb = [],
                },
                Ct
            );
    }

    /// <summary>グラフ保存で挿入する文書を作る（新しいエンティティの既定の RowState は Unchanged なので Added にする）</summary>
    private static DocumentEntity NewDocument(int id, string title)
    {
        var document = new DocumentEntity
        {
            DocumentId = id,
            Title = title,
            Thumb = [],
        };
        document.MarkAdded();
        return document;
    }

    /// <summary>サーバーに残っている payload を読む</summary>
    private static async Task<byte[]> ReadPayloadAsync(Host host)
    {
        using var destination = new MemoryStream();
        (await host.Documents.ReadPayloadAsync(1, destination, Ct)).Should().BeTrue();
        return destination.ToArray();
    }

    /// <summary>サーバーのエンジンが Error で記録したログを出力へ書く（報告用）</summary>
    private void Describe(Host host, string label, Exception? failure, bool? result)
    {
        output.WriteLine(
            $"{label}: result={result?.ToString() ?? "-"} failure={failure?.GetType().Name ?? "-"}"
                + (failure is RemoteRepositoryException remote ? $"({remote.StatusCode})" : "")
                + $" message={failure?.Message}"
        );

        foreach (var entry in host.Log.Entries.Where(e => e.Level >= LogLevel.Warning))
        {
            output.WriteLine(
                $"  log {entry.Level} {entry.Category}: {entry.Exception?.GetType().FullName} {entry.Message}"
            );
        }

        foreach (var hook in host.Hooks)
        {
            output.WriteLine($"  hook {hook.GetType().FullName}: {hook.Message}");
        }
    }

    /// <remarks>
    /// クライアントは先頭を送った後に止まり、サーバーのタイムアウト（500ms）より後に残りを送る（遅いクライアント）。
    /// HTTP/1.1 のクライアントは本文を送り終えるまで応答を読まないので、送り続けて初めて 504 を受け取る。
    /// 取り消された本文の読み取りの後始末として Kestrel が「automatic draining of the request body failed」を Error で
    /// 記録するのは、RequestTimeouts と Kestrel の組み合わせの振る舞い（エンジンの外）なので、ここでは見ない。
    /// </remarks>
    [Fact(
        DisplayName = "[RemoteHost] タイムアウト: 本文の送信が止まった blob の書き込みは、成功と報告せず blob も変えない"
    )]
    public async Task RequestTimeout_StalledUpload_IsNotReportedAsWritten()
    {
        await using var host = await StartAsync(
            new HostOptions { RequestTimeout = TimeSpan.FromMilliseconds(500) }
        );
        await InsertDocumentAsync(host, [1, 2, 3]);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        var body = new StallingStream(head: 64, TimeSpan.FromSeconds(2), total: 1_000);
        Exception? failure = null;
        bool? result = null;

        try
        {
            result = await host.Documents.WritePayloadAsync(1, body, 1_000, limit.Token);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await host.WaitCompletedAsync();
        Describe(host, "stalled upload", failure, result);

        result.Should().NotBe(true, "書き込まれていない blob を成功と報告しない");
        failure
            .Should()
            .BeOfType<WriteOutcomeUnknownException>(
                "書き込みへの 504 は答えの来ない失敗なので結果不明に包む"
            )
            .Which.InnerException.Should()
            .BeOfType<RemoteRepositoryException>(
                "サーバーのタイムアウトは 504 で答える（クライアントの待ちの上限には届かない）"
            )
            .Which.StatusCode.Should()
            .Be(504);
        (await ReadPayloadAsync(host)).Should().Equal([1, 2, 3]);
        host.Log.Engine(LogLevel.Error)
            .Should()
            .BeEmpty("サーバーのタイムアウトはサーバーの障害ではない");
        host.Hooks.Should().BeEmpty();
    }

    [Fact(DisplayName = "[RemoteHost] タイムアウト: 時間切れの JSON の要求は 504 で答える")]
    public async Task RequestTimeout_SlowSave_IsAnswered504()
    {
        await using var host = await StartAsync(
            new HostOptions
            {
                RequestTimeout = TimeSpan.FromMilliseconds(500),
                SaveHook = new DelayingHook(),
            }
        );

        Exception? failure = null;

        try
        {
            await host.Documents.SaveAsync(NewDocument(2, "slow"), cancellationToken: Ct);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await host.WaitCompletedAsync();
        Describe(host, "slow save", failure, null);

        failure
            .Should()
            .BeOfType<WriteOutcomeUnknownException>(
                "保存への 504 は答えの来ない失敗なので結果不明に包む"
            )
            .Which.InnerException.Should()
            .BeOfType<RemoteRepositoryException>()
            .Which.StatusCode.Should()
            .Be(504);
        host.Log.Engine(LogLevel.Error).Should().BeEmpty();
        host.Hooks.Should().BeEmpty();
    }

    [Fact(DisplayName = "[RemoteHost] タイムアウト: 時間内の要求は従来どおり成功する")]
    public async Task RequestTimeout_FastRequests_Succeed()
    {
        await using var host = await StartAsync(
            new HostOptions { RequestTimeout = TimeSpan.FromSeconds(30) }
        );
        await InsertDocumentAsync(host, [1, 2, 3]);

        (
            await host.Documents.WritePayloadAsync(
                1,
                new MemoryStream([4, 5, 6, 7]),
                cancellationToken: Ct
            )
        )
            .Should()
            .BeTrue();
        (await ReadPayloadAsync(host)).Should().Equal([4, 5, 6, 7]);
    }

    /// <summary>Before で、要求のトークンが取り消されるまで待つ Save フック</summary>
    private sealed class DelayingHook : ISaveHook<DocumentEntity>
    {
        public async Task<SaveHookDecision> BeforeSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return SaveHookDecision.Proceed;
        }
    }

    [Theory(
        DisplayName = "[RemoteHost] バッファリング: EnableBuffering のホストでも blob のアップロードが通る"
    )]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(int.MaxValue)]
    public async Task EnableBuffering_Upload_Succeeds(int readBefore)
    {
        await using var host = await StartAsync(
            new HostOptions
            {
                Middleware = app =>
                    app.Use(
                        async (context, next) =>
                        {
                            context.Request.EnableBuffering();

                            if (readBefore > 0)
                            {
                                // 先頭（または全部）を読んでから、先頭へ戻す（署名の検査やログの典型の形）
                                var buffer = new byte[8192];
                                var read = 0;

                                while (read < readBefore)
                                {
                                    var n = await context.Request.Body.ReadAsync(
                                        buffer.AsMemory(
                                            0,
                                            Math.Min(buffer.Length, readBefore - read)
                                        )
                                    );

                                    if (n == 0)
                                    {
                                        break;
                                    }

                                    read += n;
                                }

                                context.Request.Body.Position = 0;
                            }

                            await next(context);
                        }
                    ),
            }
        );
        await InsertDocumentAsync(host, [1, 2, 3]);
        var data = Enumerable.Range(0, 10_000).Select(i => (byte)i).ToArray();
        Exception? failure = null;
        bool? result = null;

        try
        {
            result = await host.Documents.WritePayloadAsync(
                1,
                new MemoryStream(data),
                cancellationToken: Ct
            );
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        Describe(host, $"buffered upload (read {readBefore})", failure, result);

        result.Should().BeTrue();
        (await ReadPayloadAsync(host)).Should().Equal(data);
    }

    /// <summary>
    /// HTTP/2 の構成で、JSON の要求（挿入）・blob の書き込み・blob の読み取りがどれも HTTP/2 でサーバーへ届き、blob が往復する
    /// （ALPN の対照の行は、同じ要求がどれも HTTP/1.1 で届く）
    /// </summary>
    /// <remarks>
    /// 行は要求の版の作り方。<see cref="Protocol.Http2ViaClientDefaults"/> の行は HttpClient の設定だけで HTTP/2 にするので、
    /// 生成クライアントが自分で作る要求（blob の書き込みの PUT）がその設定を写さないと、その要求だけが HTTP/1.1 で出て、
    /// HTTP/2 だけを受けるサーバーに届かないか、HTTP/1.1 として記録される。
    /// <see cref="Protocol.Http2ViaHandler"/> の行はどの要求の版もハンドラーが書き換えるので、作り方に依らず HTTP/2 になる。
    /// <see cref="Protocol.Http2ViaAlpn"/> の行は、HTTPS のサーバーが Kestrel の既定のまま（HTTP/1.1 と HTTP/2 の両方）で、
    /// HttpClient の設定（HTTP/2・<see cref="HttpVersionPolicy.RequestVersionOrLower"/>）だけで ALPN が HTTP/2 に決まる
    /// （PUT が設定を写さないと、その要求だけが HTTP/1.1 で届いて赤）。<see cref="Protocol.Http11ViaAlpn"/> はその対照で、
    /// 同じサーバーが HTTP/1.1 のクライアントを HTTP/1.1 で受ける（サーバーが両方を受けていることの確かめ）。
    /// </remarks>
    [Theory(
        DisplayName = "[RemoteHost] HTTP/2: JSON の要求と blob の読み書きがどれも要求の版の作り方の期待の版で届き、blob が往復する"
    )]
    [InlineData(Protocol.Http2ViaHandler)]
    [InlineData(Protocol.Http2ViaClientDefaults)]
    [InlineData(Protocol.Http11ViaAlpn)]
    [InlineData(Protocol.Http2ViaAlpn)]
    public async Task Http2_BlobRoundTrips(Protocol protocol)
    {
        await using var host = await StartAsync(new HostOptions { Protocol = protocol });
        await InsertDocumentAsync(host, [1, 2, 3]);

        (
            await host.Documents.WritePayloadAsync(
                1,
                new MemoryStream([9, 8, 7]),
                cancellationToken: Ct
            )
        )
            .Should()
            .BeTrue();
        (await ReadPayloadAsync(host)).Should().Equal([9, 8, 7]);

        foreach (var request in host.Requests)
        {
            output.WriteLine($"{request.Method} {request.Path} {request.Protocol}");
        }

        host.Requests.Select(request => request.Method)
            .Should()
            .Contain(
                ["POST", "PUT", "GET"],
                "JSON の要求・blob の書き込み・blob の読み取りがサーバーへ届いた"
            );
        var expected = ExpectedProtocol(protocol);
        host.Requests.Should()
            .OnlyContain(
                request => request.Protocol == expected,
                $"どの要求も、その行の要求の版の作り方どおり {expected} で届く"
            );
    }

    /// <summary>HTTP/2 で本文の途中にクライアントが取り消した要求は、分類の前に要求のトークンが立っていれば障害として記録しない</summary>
    /// <remarks>
    /// HTTP/2 のストリームのリセットは、本文の読み取りで型を持たない <see cref="IOException"/>（「The client reset the
    /// request stream.」・InnerException なし）として上がり、型では切断と見分けられない。切断と分かるのは、分類の時点で
    /// 要求のトークンが立っているときだけ。Kestrel がトークンを立てる時期は負荷で変わるので、要求の寿命を差し替え、
    /// 本文の読み取りが投げた直後にトークンを立てて「分類の前にトークンが立っている」状態を決定的に作る（区切り 21 の
    /// Early の形）。トークンが立つ前に分類される側は、型を持たないこの限界を見送ったので（docs の既知の限界）作らない。
    /// </remarks>
    [Fact(
        DisplayName = "[RemoteHost] HTTP/2: 本文の途中でクライアントが取り消した要求は、サーバーの障害として記録しない"
    )]
    public async Task Http2_ClientResetMidBody_IsNotAFault()
    {
        var thrown = new ConcurrentQueue<Exception>();
        await using var host = await StartAsync(
            new HostOptions
            {
                Protocol = Protocol.Http2ViaHandler,
                Middleware = app =>
                    app.Use(
                        (context, next) =>
                        {
                            var lifetime = new EarlyAbortLifetime(
                                context.Features.GetRequiredFeature<IHttpRequestLifetimeFeature>()
                            );
                            context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
                            context.Request.Body = new RecordingBody(
                                context.Request.Body,
                                thrown,
                                lifetime.SignalHostKnows
                            );
                            return next(context);
                        }
                    ),
            }
        );
        await InsertDocumentAsync(host, [1, 2, 3]);

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var body = new StallingStream(head: 64);
        var upload = host.Documents.WritePayloadAsync(1, body, 1_000, cancel.Token);
        await body.HeadSent.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await Task.Delay(300, Ct);
        await cancel.CancelAsync();

        Exception? failure = null;

        try
        {
            await upload;
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await host.WaitCompletedAsync();
        Describe(host, "http2 reset", failure, null);

        foreach (var ex in thrown)
        {
            output.WriteLine($"  body read threw: {Chain(ex)}");
        }

        thrown
            .Should()
            .ContainSingle("本文の読み取りがリセットで失敗した")
            .Which.Should()
            .BeOfType<IOException>("HTTP/2 のリセットは型を持たない IOException で来る");
        host.Log.Engine(LogLevel.Error).Should().BeEmpty();
        host.Hooks.Should().BeEmpty();
        (await ReadPayloadAsync(host)).Should().Equal([1, 2, 3]);
    }

    /// <summary>例外の鎖を型名で並べる</summary>
    private static string Chain(Exception ex)
    {
        var names = new System.Collections.Generic.List<string>();

        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            names.Add($"{current.GetType().FullName}(\"{current.Message}\")");
        }

        return string.Join(" <- ", names);
    }

    [Fact(
        DisplayName = "[RemoteHost] フック: 500 のフックが投げても、500 の本文（相関 ID つき）は届き、元の例外は記録される"
    )]
    public async Task ThrowingServerErrorHook_StillWritesTheErrorBody()
    {
        await using var host = await StartAsync(
            new HostOptions
            {
                SaveHook = new FailingHook(),
                OnServerError = (_, _) => throw new InvalidOperationException("hook failed"),
            }
        );

        Exception? failure = null;

        try
        {
            await host.Documents.SaveAsync(NewDocument(3, "boom"), cancellationToken: Ct);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await host.WaitCompletedAsync();
        Describe(host, "throwing hook", failure, null);

        var remote = failure.Should().BeOfType<RemoteRepositoryException>().Subject;
        remote.StatusCode.Should().Be(500);
        remote.CorrelationId.Should().NotBeNullOrEmpty("500 の本文が書かれている");
        host.Log.Engine(LogLevel.Error)
            .Select(entry => entry.Exception?.Message)
            .Should()
            .Contain("save failed");
    }

    /// <summary>Before で投げる Save フック（500 を起こす）</summary>
    private sealed class FailingHook : ISaveHook<DocumentEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("save failed");
    }

    [Fact(DisplayName = "[RemoteHost] キー: 長さの無い PUT でも、読めないキーは 400 で答える")]
    public async Task ChunkedUploadWithUnreadableKey_IsAnswered400()
    {
        await using var host = await StartAsync(new HostOptions());

        using var content = new StreamContent(new ForwardOnlyStream([1, 2, 3]));
        using var response = await host.Raw.PutAsync("Document/Payload?id=notjson", content, Ct);
        output.WriteLine($"chunked + bad key: {(int)response.StatusCode}");

        content.Headers.ContentLength.Should().BeNull("長さを宣言しない（chunked）要求として送る");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact(DisplayName = "[RemoteHost] キー: 上限を超える PUT でも、読めないキーは 400 で答える")]
    public async Task OversizedUploadWithUnreadableKey_IsAnswered400()
    {
        await using var host = await StartAsync(
            new HostOptions { Group = group => group.WithMetadata(new SizeLimit(1_000)) }
        );

        using var request = new HttpRequestMessage(HttpMethod.Put, "Document/Payload?id=notjson")
        {
            Content = new ByteArrayContent(new byte[2_000]),
        };
        request.Headers.ExpectContinue = true;
        using var response = await host.Raw.SendAsync(request, Ct);
        output.WriteLine($"oversized + bad key: {(int)response.StatusCode}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact(
        DisplayName = "[RemoteHost] 上限: 解除のオプトインをしないグループへ付けた上限は、blob の PUT に効く"
    )]
    public async Task GroupSizeLimit_WithoutOptIn_CapsTheUpload()
    {
        await using var host = await StartAsync(
            new HostOptions { Group = group => group.WithMetadata(new SizeLimit(1_000)) }
        );
        await InsertDocumentAsync(host, [1, 2, 3]);

        using var request = new HttpRequestMessage(HttpMethod.Put, "Document/Payload?id=1")
        {
            Content = new ByteArrayContent(new byte[2_000]),
        };
        request.Headers.ExpectContinue = true;
        using var response = await host.Raw.SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await ReadPayloadAsync(host)).Should().Equal([1, 2, 3]);
    }

    /// <summary>
    /// 生成クライアントの、上限を超える宣言長の blob の書き込みは、要求の版の作り方に依らず 413 の
    /// <see cref="RemoteRepositoryException"/> になり、サーバーの blob を変えない
    /// </summary>
    /// <remarks>
    /// <para>
    /// 生成クライアントのアップロードは <c>Expect: 100-continue</c> を付け、サーバーがヘッダーを受け付けるまで本文を送らない。
    /// HTTP/1.1 では、本文の送信中にサーバーが接続を閉じると 413 がリセットで失われるのを、これが防ぐ。行は要求の版の作り方で、
    /// HTTP/2（ハンドラーで書き換える形と HttpClient の設定だけの形・HTTPS で ALPN が HTTP/2 に決まる形）と、HTTPS で ALPN が
    /// HTTP/1.1 に決まる形でも同じ 413 になることを見る（各行の PUT がその版で届いたことも記録で見る）。
    /// </para>
    /// <para>
    /// 100 Continue の待ち時間はハンドラーの設定で、既定の 1 秒を過ぎると本文が送られて同じ競合が戻り得る。全件の並列実行で
    /// サーバーの応答が遅れても結果が変わらないよう、このテストのクライアントだけ 30 秒にする（BinaryColumnRemoteAdoSqliteRuntimeTests
    /// の 9b と同じ理由。生成クライアントの既定は変えない）。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[RemoteHost] 上限: 生成クライアントの上限を超える blob の書き込みは、要求の版の作り方に依らず 413 の RemoteRepositoryException になり、blob を変えない"
    )]
    [InlineData(Protocol.Http11)]
    [InlineData(Protocol.Http2ViaHandler)]
    [InlineData(Protocol.Http2ViaClientDefaults)]
    [InlineData(Protocol.Http11ViaAlpn)]
    [InlineData(Protocol.Http2ViaAlpn)]
    public async Task OversizedUpload_IsRefusedWith413(Protocol protocol)
    {
        await using var host = await StartAsync(
            new HostOptions
            {
                Protocol = protocol,
                Group = group => group.WithMetadata(new SizeLimit(1_000)),
                ExpectContinueTimeout = TimeSpan.FromSeconds(30),
            }
        );
        await InsertDocumentAsync(host, [1, 2, 3]);

        var act = async () =>
            await host.Documents.WritePayloadAsync(
                1,
                new MemoryStream(new byte[2_000]),
                cancellationToken: Ct
            );

        var remote = (await act.Should().ThrowAsync<RemoteRepositoryException>()).Which;
        await host.WaitCompletedAsync();
        Describe(host, $"oversized upload ({protocol})", remote, null);

        remote.StatusCode.Should().Be(413);
        host.Requests.Where(request => request.Method == "PUT")
            .Should()
            .ContainSingle("上限を超える書き込みの PUT がサーバーへ届いた")
            .Which.Protocol.Should()
            .Be(ExpectedProtocol(protocol), "PUT はその行の要求の版で届く");
        (await ReadPayloadAsync(host)).Should().Equal([1, 2, 3]);
    }

    /// <summary>要求を途中で打ち切るときに、サーバーの側で起きること</summary>
    public enum CutBy
    {
        /// <summary>
        /// ホストのミドルウェアが <see cref="HttpContext.RequestAborted"/> を自分の連結トークンへ差し替えておき、そのトークンを立てる
        /// （ホストは打ち切りを知らない）
        /// </summary>
        ReplacedToken,

        /// <summary>ホストが接続を中断する（<see cref="HttpContext.Abort"/>。もとの切断のトークンが立つ）</summary>
        HostAbort,
    }

    /// <summary>要求を打ち切る時点（どれも出来事で決め、時間では決めない）</summary>
    public enum CutAt
    {
        /// <summary>エンドポイントが始まる前（応答は始まっていない）</summary>
        BeforeResponse,

        /// <summary>応答の本文の 3 回目の書き込みが終わった直後（待っている書き込みが無い）</summary>
        BetweenWrites,

        /// <summary>応答の本文の書き込みが、終わらずに待ちに入った直後</summary>
        DuringWrite,
    }

    /// <summary>打ち切る要求の作り方。<see cref="Wrap"/> を <see cref="HostOptions.Middleware"/> へ渡す</summary>
    private sealed class RequestCut(CutBy by, Func<HttpRequest, bool> applies)
    {
        /// <summary>打ち切ったときに応答が始まっていたか（打ち切っていなければ null）</summary>
        public bool? StartedAtCut { get; private set; }

        /// <summary>当たる要求の処理を <paramref name="run"/> へ渡す（渡すのは要求・続き・打ち切りの合図・立てるトークン）</summary>
        public Action<WebApplication> Wrap(
            Func<HttpContext, RequestDelegate, Action, CancellationToken, Task> run
        ) =>
            app =>
                app.Use(
                    async (context, next) =>
                    {
                        if (!applies(context.Request))
                        {
                            await next(context);
                            return;
                        }

                        using var source = CancellationTokenSource.CreateLinkedTokenSource(
                            context.RequestAborted
                        );

                        if (by == CutBy.ReplacedToken)
                        {
                            context.RequestAborted = source.Token;
                        }

                        await run(context, next, Cut, source.Token);

                        void Cut()
                        {
                            StartedAtCut ??= context.Response.HasStarted;

                            if (by == CutBy.HostAbort)
                            {
                                context.Abort();
                            }
                            else
                            {
                                source.Cancel();
                            }
                        }
                    }
                );
    }

    /// <summary>応答の本文への書き込みを <paramref name="write"/> に渡すストリーム（渡すのは内側の本文・書く中身・書き込みのトークン）</summary>
    private sealed class ResponseWrites(
        Stream inner,
        Func<Stream, ReadOnlyMemory<byte>, CancellationToken, Task> write
    ) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default
        ) => await write(inner, buffer, cancellationToken);

        public override Task WriteAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) => write(inner, buffer.AsMemory(offset, count), cancellationToken);

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            inner.FlushAsync(cancellationToken);

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    /// <summary>打ち切るダウンロードの行（打ち切り方 × 時点 × 要求の版 × 受け取り方の全積）</summary>
    public static TheoryData<CutBy, CutAt, Protocol, bool> CutDownloads()
    {
        var rows = new TheoryData<CutBy, CutAt, Protocol, bool>();

        foreach (var by in Enum.GetValues<CutBy>())
        {
            foreach (var at in Enum.GetValues<CutAt>())
            {
                foreach (var protocol in new[] { Protocol.Http11, Protocol.Http2ViaClientDefaults })
                {
                    rows.Add(by, at, protocol, false);
                    rows.Add(by, at, protocol, true);
                }
            }
        }

        return rows;
    }

    /// <summary>途中で打ち切られたダウンロードを、クライアントが読めたと報告しない（ファイルで受け取る形は、元のファイルを変えない）</summary>
    /// <remarks>
    /// ミドルウェアが差し替えたトークンが立っても、ホストは接続が切れたとは知らない。エンドポイントが何もせずに返ると、ホストは応答を
    /// 正しく閉じ、途中までの中身が完全な応答に見える。応答の開始前なら本文の無い 200 が届き、クライアントが断る。
    /// </remarks>
    [Theory(
        DisplayName = "[RemoteHost] 打ち切り: 途中で打ち切られたダウンロードは、クライアントで失敗になり、保存先のファイルを変えない"
    )]
    [MemberData(nameof(CutDownloads))]
    public async Task CutDownload_IsNotReportedAsRead(
        CutBy by,
        CutAt at,
        Protocol protocol,
        bool toFile
    )
    {
        var cut = new RequestCut(by, request => request.Method == "GET");
        await using var host = await StartAsync(
            new HostOptions
            {
                Protocol = protocol,
                Middleware = cut.Wrap(
                    (context, next, cutNow, _) =>
                    {
                        var writes = 0;

                        if (at == CutAt.BeforeResponse)
                        {
                            cutNow();
                        }
                        else
                        {
                            context.Response.Body = new ResponseWrites(
                                context.Response.Body,
                                async (inner, buffer, token) =>
                                {
                                    writes++;
                                    var write = inner.WriteAsync(buffer, token);

                                    if (at == CutAt.DuringWrite && !write.IsCompleted)
                                    {
                                        cutNow();
                                    }

                                    await write;

                                    if (at == CutAt.BetweenWrites && writes == 3)
                                    {
                                        cutNow();
                                    }
                                }
                            );
                        }

                        return next(context);
                    }
                ),
            }
        );

        // 待ちに入る書き込みを必ず作る大きさ（ソケットとホストの送信の溜めに収まらない）
        await InsertDirectlyAsync(new byte[32 * 1024 * 1024]);
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, "payload.bin");
        await File.WriteAllBytesAsync(path, [1], Ct);
        using var received = new MemoryStream();
        bool? result = null;
        Exception? failure = null;

        try
        {
            result = toFile
                ? await host.Documents.ReadPayloadToFileAsync(1, path, Ct)
                : await host.Documents.ReadPayloadAsync(1, received, Ct);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await host.WaitCompletedAsync();
        Describe(host, $"cut download ({by}, {at}, {protocol}, file={toFile})", failure, result);
        output.WriteLine($"  received={received.Length} file={new FileInfo(path).Length}");

        cut.StartedAtCut.Should()
            .Be(at != CutAt.BeforeResponse, "決めた時点で要求を打ち切った（空振りでない）");
        failure.Should().NotBeNull($"途中までの中身を読めたと報告しない（結果 {result}）");
        (await File.ReadAllBytesAsync(path, Ct)).Should().Equal([1]);
        host.Log.Engine(LogLevel.Error).Should().BeEmpty();
        host.Hooks.Should().BeEmpty();
    }

    /// <summary>分類した応答（ここでは 400）を書く途中で打ち切られたら、途中までの本文を完全な応答として届けない</summary>
    /// <remarks>
    /// 本文の前半だけを送り、打ち切ってから書き込みを取り消しで終える（取り消しを見る本文の書き手の形）。応答は始まっている。
    /// </remarks>
    [Theory(
        DisplayName = "[RemoteHost] 打ち切り: エラーの本文を書く途中で打ち切られた応答は、完全な応答として届かない"
    )]
    [InlineData(CutBy.ReplacedToken, Protocol.Http11)]
    [InlineData(CutBy.ReplacedToken, Protocol.Http2ViaClientDefaults)]
    [InlineData(CutBy.HostAbort, Protocol.Http11)]
    [InlineData(CutBy.HostAbort, Protocol.Http2ViaClientDefaults)]
    public async Task CutErrorBody_IsNotDeliveredAsComplete(CutBy by, Protocol protocol)
    {
        var cut = new RequestCut(
            by,
            request => request.Path.Value!.EndsWith("/GetById", StringComparison.Ordinal)
        );
        await using var host = await StartAsync(
            new HostOptions
            {
                Protocol = protocol,
                Middleware = cut.Wrap(
                    (context, next, cutNow, source) =>
                    {
                        context.Response.Body = new ResponseWrites(
                            context.Response.Body,
                            async (inner, buffer, token) =>
                            {
                                await inner.WriteAsync(buffer[..(buffer.Length / 2)], token);
                                await inner.FlushAsync(token);
                                cutNow();
                                throw new OperationCanceledException(source);
                            }
                        );

                        return next(context);
                    }
                ),
            }
        );

        using var request = new HttpRequestMessage(HttpMethod.Post, "Document/GetById")
        {
            Content = new StringContent("{", System.Text.Encoding.UTF8, "application/json"),
            Version = protocol == Protocol.Http11 ? HttpVersion.Version11 : HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        string? delivered = null;
        Exception? failure = null;

        try
        {
            using var response = await host.Raw.SendAsync(request, Ct);
            delivered =
                $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}";
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await host.WaitCompletedAsync();
        Describe(host, $"cut error body ({by}, {protocol}) delivered={delivered}", failure, null);

        cut.StartedAtCut.Should().BeTrue("エラーの本文を書き始めてから打ち切った（空振りでない）");
        failure
            .Should()
            .BeOfType<HttpRequestException>(
                $"途切れた本文を完全な応答として届けない（{delivered}）"
            );
        host.Hooks.Should().BeEmpty();
    }

    /// <summary>自分の連結トークンで時間切れを作るミドルウェアは、応答の開始前の打ち切りに、自分の状態コードで答えられる</summary>
    /// <remarks>
    /// 応答が始まっていなければ、エンドポイントは応答にも接続にも触れずに返る。接続を中断すると、ミドルウェアの答えが届かない。
    /// </remarks>
    [Theory(
        DisplayName = "[RemoteHost] 打ち切り: 自作の時間切れのミドルウェアは、応答の開始前なら自分の 504 をクライアントへ届けられる"
    )]
    [InlineData(Protocol.Http11)]
    [InlineData(Protocol.Http2ViaClientDefaults)]
    public async Task ReplacedTokenBeforeResponse_LeavesTheAnswerToTheMiddleware(Protocol protocol)
    {
        var cut = new RequestCut(CutBy.ReplacedToken, request => request.Method == "GET");
        await using var host = await StartAsync(
            new HostOptions
            {
                Protocol = protocol,
                Middleware = cut.Wrap(
                    async (context, next, cutNow, _) =>
                    {
                        cutNow();
                        await next(context);
                        context.Response.HasStarted.Should().BeFalse();
                        context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
                    }
                ),
            }
        );
        await InsertDocumentAsync(host, [1, 2, 3]);

        var act = async () => await host.Documents.ReadPayloadAsync(1, new MemoryStream(), Ct);

        (await act.Should().ThrowAsync<RemoteRepositoryException>())
            .Which.StatusCode.Should()
            .Be(504);
        await host.WaitCompletedAsync();
        cut.StartedAtCut.Should().BeFalse();
        host.Log.Engine(LogLevel.Error).Should().BeEmpty();
        host.Hooks.Should().BeEmpty();
    }

    /// <summary>クライアントの操作と、それが行を書くか（応答の開始前に打ち切る表の軸）</summary>
    private static readonly IReadOnlyDictionary<
        string,
        (bool Writes, Func<IDocumentRemoteRepository, Task> Call)
    > CutOperations = new Dictionary<
        string,
        (bool Writes, Func<IDocumentRemoteRepository, Task> Call)
    >
    {
        ["GetById"] = (false, documents => documents.GetByIdAsync(1, Ct)),
        ["GetAll"] = (false, documents => documents.GetAllAsync(Ct)),
        ["Query"] = (false, documents => documents.GetByTitleAsync("alpha", Ct)),
        ["CountQuery"] = (false, documents => documents.CountWithPayloadAsync(Ct)),
        ["CheckUniqueness"] = (
            false,
            documents => documents.CheckUniquenessAsync(NewDocument(2, "beta"), Ct)
        ),
        ["CheckReferences"] = (
            false,
            documents => documents.CheckReferencesAsync(NewDocument(1, "alpha"), Ct)
        ),
        ["Download"] = (false, documents => documents.ReadPayloadAsync(1, new MemoryStream(), Ct)),
        ["Insert"] = (true, documents => documents.InsertAsync(NewDocument(2, "beta"), Ct)),
        ["Update"] = (
            true,
            documents => documents.UpdateAsync(NewDocument(1, "changed"), cancellationToken: Ct)
        ),
        ["Delete"] = (true, documents => documents.DeleteAsync(1, Ct)),
        ["Save"] = (
            true,
            documents => documents.SaveAsync(NewDocument(2, "beta"), cancellationToken: Ct)
        ),
        ["SaveMany"] = (
            true,
            documents => documents.SaveAsync([NewDocument(2, "beta")], cancellationToken: Ct)
        ),
        ["Upload"] = (
            true,
            documents =>
                documents.WritePayloadAsync(1, new MemoryStream([9]), cancellationToken: Ct)
        ),
        ["ClearBinary"] = (
            true,
            documents => documents.WritePayloadAsync(1, null, cancellationToken: Ct)
        ),
    };

    /// <summary>応答の開始前に打ち切る表の行（操作の名前）</summary>
    public static TheoryData<string> CutOperationNames => [.. CutOperations.Keys];

    /// <summary>ミドルウェアが状態コードを設定しないままの打ち切りは、どの操作でもクライアントに成功と見えない</summary>
    /// <remarks>
    /// サーバーは本文の無い 200 を返す。戻り値の無い <c>Insert</c> も、本文を使わないバイナリの書き込みも、200 だけでは成功にしない。
    /// 書き込みは行われたか分からないものとして報告する。
    /// </remarks>
    [Theory(
        DisplayName = "[RemoteHost] 打ち切り: 応答の開始前に打ち切られ、誰も状態コードを設定しない 200 は、どの操作でも成功と見えない"
    )]
    [MemberData(nameof(CutOperationNames))]
    public async Task ReplacedTokenBeforeResponse_WithoutAnAnswer_IsNotReadAsSuccess(
        string operation
    )
    {
        var status = 0;
        var cut = new RequestCut(CutBy.ReplacedToken, _ => true);
        await using var host = await StartAsync(
            new HostOptions
            {
                Middleware = cut.Wrap(
                    async (context, next, cutNow, _) =>
                    {
                        cutNow();
                        await next(context);
                        context.Response.HasStarted.Should().BeFalse();
                        status = context.Response.StatusCode;
                    }
                ),
            }
        );
        await InsertDirectlyAsync([1, 2, 3]);
        var (writes, call) = CutOperations[operation];

        var act = async () => await call(host.Documents);

        if (writes)
        {
            await act.Should().ThrowAsync<WriteOutcomeUnknownException>();
        }
        else
        {
            await act.Should().ThrowAsync<RemoteRepositoryException>();
        }

        await host.WaitCompletedAsync();
        cut.StartedAtCut.Should().BeFalse();
        status.Should().Be(StatusCodes.Status200OK, "エンドポイントは状態コードを設定しない");
    }
}
