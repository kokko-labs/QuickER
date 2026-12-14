using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>サーバーが RemoteError で答えたリモートの失敗の中身（状態コード・文・相関 ID）</summary>
/// <param name="StatusCode">HTTP の状態コード</param>
/// <param name="Message">RemoteError の文</param>
/// <param name="CorrelationId">RemoteError の相関 ID（詳細を見せるサーバーは null）</param>
public sealed record RemoteServerAnswer(int StatusCode, string Message, string? CorrelationId);

/// <summary>
/// 生成サーバーの裏の DB に届かない失敗（<see cref="DatabaseConnectivityRows"/> のリモートの行）を、HTTP のクライアントで流すテストの共通基底
/// </summary>
/// <remarks>
/// <para>
/// 行ごとに、DB の接続文字列を届かない宛先（<see cref="ConnectivityTargets.SqlServer"/>）へ向けた生成サーバーを in-process の Kestrel で
/// 立て、相関 ID のヘッダ（<see cref="ServerErrorHookLog.CorrelationHeaderName"/>）を付けた HttpClient の生成のリモートの Repository で
/// 操作する。サーバーは詳細を隠す既定のまま（<c>exposeErrorDetails: false</c>）。
/// </para>
/// <para>
/// 判定と包みは共通基底が表明し、この基底は答えの中身を表明する：状態コード 503・RemoteError の文が固定の
/// <see cref="DatabaseUnavailableMessage"/>・相関 ID がある・サーバーのエラーのフック <c>OnServerError</c> がその要求でちょうど 1 回、
/// 届かないと判定される DB の失敗を受けた。サーバーが 500 で答える退行（503 の腕を外す）では、状態コードと文で赤になり、
/// 読み取りの行は届かない判定でも赤になる。
/// </para>
/// <para>
/// サーバーのコードが DB に依らない網の失敗を投げる行（<see cref="DatabaseConnectivityCase.IsServerNetworkFailure"/>）は、DB の接続文字列の
/// 代わりに、どの操作でも <see cref="ServerNetworkFailure"/> を投げる偽の Repository（<see cref="FailingRepository"/>）を登録する。
/// 答えは 500・固定の文 <see cref="GenericServerErrorMessage"/>・相関 ID で、フックはその失敗そのものを 1 回受ける。503 の判定を
/// DB の失敗に狭めずに届かない判定だけで決める退行では、状態コードと文で赤になり、読み取りの行は届かない判定でも、書き込みの行は
/// 結果不明の包みでも赤になる。
/// </para>
/// </remarks>
public abstract class ConnectivityRemoteRuntimeTestsBase(ITestOutputHelper output)
    : ConnectivityRuntimeTestsBase(output)
{
    /// <summary>詳細を隠すサーバーが 503 で返す固定の文（生成テンプレートの <c>DatabaseUnavailableMessage</c> の写し）</summary>
    protected const string DatabaseUnavailableMessage = "The database is unavailable.";

    /// <summary>詳細を隠すサーバーが 500 で返す固定の文（生成テンプレートの <c>GenericServerErrorMessage</c> の写し）</summary>
    protected const string GenericServerErrorMessage =
        "An unexpected error occurred on the server.";

    /// <summary>この行の要求に付ける相関 ID（フックの記録を引く鍵）</summary>
    private readonly string _correlationId = Guid.NewGuid().ToString("N");

    /// <summary>偽のサーバーの Repository が投げる、DB に依らない網の失敗（届かない判定は真・DB の失敗でない）</summary>
    protected HttpRequestException ServerNetworkFailure { get; } =
        new(
            "The server code could not reach another service.",
            new SocketException((int)SocketError.ConnectionRefused)
        );

    /// <inheritdoc />
    protected override int DefaultPort => 1433;

    /// <summary>生成サーバーのエンドポイントの前置き（生成物の <c>RemotePaths.DefaultPrefix</c>）</summary>
    protected abstract string RemotePrefix { get; }

    /// <summary>サーバーの DI に、DB の接続文字列で Repository を登録する</summary>
    /// <param name="services">サーバーのサービス</param>
    /// <param name="input">行の入力</param>
    /// <param name="connectionString">届かない宛先の接続文字列</param>
    protected abstract void RegisterServerRepositories(
        IServiceCollection services,
        DatabaseConnectivityCase input,
        string connectionString
    );

    /// <summary>サーバーの DI に、エンドポイントが引くリモートの Repository として、どの操作でも <paramref name="failure"/> を投げる偽物を登録する</summary>
    /// <param name="services">サーバーのサービス</param>
    /// <param name="failure">投げる失敗</param>
    protected abstract void RegisterFailingServerRepository(
        IServiceCollection services,
        Exception failure
    );

    /// <summary>生成のリモートのエンドポイントをマップする（認可なし・詳細を隠す既定）</summary>
    /// <param name="app">サーバーのアプリ</param>
    protected abstract void MapEndpoints(WebApplication app);

    /// <summary>クライアントの DI に、渡した HttpClient で生成のリモートの Repository を登録する</summary>
    /// <param name="services">クライアントのサービス</param>
    /// <param name="httpClientFactory">HttpClient の生成</param>
    protected abstract void RegisterClient(
        IServiceCollection services,
        Func<IServiceProvider, HttpClient> httpClientFactory
    );

    /// <summary>クライアントの Repository で行の操作を 1 回流す（失敗するはず）</summary>
    /// <param name="client">クライアントのサービス</param>
    /// <param name="operation">操作</param>
    /// <param name="ct">取り消し</param>
    protected abstract Task InvokeClientAsync(
        IServiceProvider client,
        DatabaseOperation operation,
        CancellationToken ct
    );

    /// <summary>失敗の鎖から、生成物の <c>RemoteRepositoryException</c> が運ぶサーバーの答えを読む（無ければ null）</summary>
    /// <param name="thrown">操作が投げた失敗</param>
    protected abstract RemoteServerAnswer? ReadServerAnswer(Exception thrown);

    /// <inheritdoc />
    protected sealed override async Task InvokeAsync(
        DatabaseConnectivityCase input,
        string host,
        int port,
        CancellationToken ct
    )
    {
        var connectionString = ConnectivityTargets.SqlServer(host, port);
        await using var server = await InProcessRemoteServer.StartAsync(
            services =>
            {
                if (input.IsServerNetworkFailure)
                {
                    RegisterFailingServerRepository(services, ServerNetworkFailure);
                }
                else
                {
                    RegisterServerRepositories(services, input, connectionString);
                }
            },
            MapEndpoints,
            ct
        );

        using var httpClient = new HttpClient
        {
            BaseAddress = new Uri(server.BaseAddress(RemotePrefix) + "/"),
        };
        httpClient.DefaultRequestHeaders.Add(
            ServerErrorHookLog.CorrelationHeaderName,
            _correlationId
        );

        var services = new ServiceCollection();
        RegisterClient(services, _ => httpClient);
        await using var client = services.BuildServiceProvider();
        await InvokeClientAsync(client, input.Operation, ct);
    }

    /// <inheritdoc />
    protected override void AssertAnswer(DatabaseConnectivityCase input, Exception thrown)
    {
        var answer = ReadServerAnswer(thrown);
        answer.Should().NotBeNull("サーバーは RemoteError で答える");
        answer!.CorrelationId.Should().NotBeNullOrEmpty("詳細を隠すサーバーは相関 ID を運ぶ");

        var hookCalls = ServerErrorHookLog.For(_correlationId);
        hookCalls.Should().ContainSingle("OnServerError はその要求で 1 回呼ばれる");
        var serverFailure = hookCalls.Single();

        if (input.IsServerNetworkFailure)
        {
            // 失敗はクライアントの規則では届かない失敗だが、DB の失敗でないので 503 にしない（503 を DB の失敗に狭めたことの守り）
            Judge
                .IsUnreachable(ServerNetworkFailure)
                .Should()
                .BeTrue("この行の失敗は届かない判定が真の網の失敗（行の前提）");
            answer.StatusCode.Should().Be(500, "サーバーのコードの DB に依らない網の失敗は 500");
            answer
                .Message.Should()
                .Be(GenericServerErrorMessage, "詳細を隠すサーバーの 500 の固定の文");
            serverFailure
                .Should()
                .BeSameAs(
                    ServerNetworkFailure,
                    "フックは偽の Repository が投げた失敗そのものを受ける"
                );
            return;
        }

        answer.StatusCode.Should().Be(503, "DB に届かない失敗は 503");
        answer.Message.Should().Be(DatabaseUnavailableMessage, "詳細を隠すサーバーの固定の文");
        (Judge.IsUnreachable(serverFailure) || Judge.IsOutcomeUnknown(serverFailure))
            .Should()
            .BeTrue(
                $"フックが受けたのは DB に届かない失敗のはず（{serverFailure.GetType().FullName}）"
            );
    }

    /// <summary>どの操作でも決めた失敗を投げる、リモートの Repository の偽物（非同期のメソッドは失敗した Task を返す）</summary>
    public class FailingRepository : DispatchProxy
    {
        private Exception _failure = null!;

        /// <summary>インターフェイス <typeparamref name="TRepository"/> の偽物を作る</summary>
        /// <typeparam name="TRepository">リモートの Repository のインターフェイス</typeparam>
        /// <param name="failure">投げる失敗</param>
        public static TRepository For<TRepository>(Exception failure)
            where TRepository : class
        {
            var proxy = Create<TRepository, FailingRepository>();
            ((FailingRepository)(object)proxy)._failure = failure;
            return proxy;
        }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var returnType = targetMethod!.ReturnType;

            if (returnType == typeof(Task))
            {
                return Task.FromException(_failure);
            }

            if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
            {
                return typeof(Task)
                    .GetMethod(nameof(Task.FromException), 1, [typeof(Exception)])!
                    .MakeGenericMethod(returnType.GetGenericArguments()[0])
                    .Invoke(null, [_failure]);
            }

            throw _failure;
        }
    }

    /// <summary>失敗とその内側の失敗を外から順に並べる</summary>
    /// <param name="exception">失敗</param>
    protected static IEnumerable<Exception> ChainOf(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
        }
    }
}
