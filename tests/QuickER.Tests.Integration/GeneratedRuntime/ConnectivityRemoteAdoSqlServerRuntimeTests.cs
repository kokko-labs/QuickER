using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.TestSupport;
using Xunit;
using Concurrency = QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>QuickER 版 Repository（SQL Server）を裏に持つ生成サーバーの、DB に届かない失敗の答え（503）を検証するテストクラス</summary>
/// <remarks>
/// 生成物は ConcurrencyFixture（本体と RemoteServer）。サーバーは <c>AddGeneratedSqlServerRepositories</c> を届かない宛先の接続文字列で登録し、
/// クライアントは HTTP のリモートの Repository で品目 <c>MarkerEntity</c> を読む・挿入する。
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(
    RuntimeFeatures.Connectivity,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlServer
)]
public sealed class ConnectivityRemoteAdoSqlServerRuntimeTests(ITestOutputHelper output)
    : ConnectivityRemoteRuntimeTestsBase(output)
{
    /// <inheritdoc />
    protected override ConnectivityJudge Judge { get; } =
        new(
            Concurrency.RemoteConnectivity.IsUnreachable,
            exception => exception is Concurrency.WriteOutcomeUnknownException,
            Concurrency.DatabaseConnectionErrors.Contains
        );

    /// <inheritdoc />
    protected override string RemotePrefix => Concurrency.RemotePaths.DefaultPrefix;

    [Theory(
        DisplayName = "[Remote(AdoSqlServer)/届かない判定] サーバーの DB に届かない失敗は 503 で答え、読み取りは届かない・書き込みは結果不明。DB に依らない網の失敗は 500"
    )]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.RemoteSqlClientAdo,
        MemberType = typeof(DatabaseConnectivityRows)
    )]
    public Task Unreachable_IsJudgedAsDeclared(string id) => RunRowAsync(id);

    /// <inheritdoc />
    protected override void RegisterServerRepositories(
        IServiceCollection services,
        DatabaseConnectivityCase input,
        string connectionString
    ) =>
        Concurrency.GeneratedSqlServerRepositoryServiceCollectionExtensions.AddGeneratedSqlServerRepositories(
            services,
            connectionString
        );

    /// <inheritdoc />
    protected override void RegisterFailingServerRepository(
        IServiceCollection services,
        Exception failure
    ) =>
        services.AddScoped(_ =>
            FailingRepository.For<Concurrency.IMarkerRemoteRepository>(failure)
        );

    /// <inheritdoc />
    protected override void MapEndpoints(WebApplication app) =>
        Concurrency.GeneratedRemoteEndpoints.MapGeneratedRemoteEndpoints(
            app,
            Concurrency.RemoteAccess.AllowAnonymous
        );

    /// <inheritdoc />
    protected override void RegisterClient(
        IServiceCollection services,
        Func<IServiceProvider, HttpClient> httpClientFactory
    ) =>
        Concurrency.GeneratedHttpRemoteRepositoryServiceCollectionExtensions.AddGeneratedHttpRemoteRepositories(
            services,
            httpClientFactory
        );

    /// <inheritdoc />
    protected override async Task InvokeClientAsync(
        IServiceProvider client,
        DatabaseOperation operation,
        CancellationToken ct
    )
    {
        var repository = client.GetRequiredService<Concurrency.IMarkerRemoteRepository>();
        switch (operation)
        {
            case DatabaseOperation.GetAll:
                await repository.GetAllAsync(ct);
                break;
            case DatabaseOperation.Insert:
                await repository.InsertAsync(
                    new Concurrency.MarkerEntity { MarkerId = Concurrency.MarkerIdValue.Create(1) },
                    ct
                );
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }

    /// <inheritdoc />
    protected override RemoteServerAnswer? ReadServerAnswer(Exception thrown) =>
        ChainOf(thrown)
            .OfType<Concurrency.RemoteRepositoryException>()
            .Select(ex => new RemoteServerAnswer(ex.StatusCode, ex.Message, ex.CorrelationId))
            .FirstOrDefault();
}
