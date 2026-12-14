using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.TestSupport;
using Xunit;
using EfOnly = QuickER.Tests.GeneratedBackendParityEfCoreOnlyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository（SQL Server）を裏に持つ生成サーバーの、DB に届かない失敗の答え（503）を検証するテストクラス</summary>
/// <remarks>
/// 生成物は BackendParityEfCoreOnlyFixture（EF Core 単独で生成した本体と RemoteServer）。サーバーは <c>AddGeneratedEfCoreRepositories</c> を
/// 届かない宛先の接続文字列の <c>UseSqlServer</c> で登録し、クライアントは HTTP のリモートの Repository で顧客 <c>CustomerEntity</c> を読む・挿入する。
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(
    RuntimeFeatures.Connectivity,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.EfCoreSqlServer
)]
public sealed class ConnectivityRemoteEfCoreSqlServerRuntimeTests(ITestOutputHelper output)
    : ConnectivityRemoteRuntimeTestsBase(output)
{
    /// <inheritdoc />
    protected override ConnectivityJudge Judge { get; } =
        new(
            EfOnly.RemoteConnectivity.IsUnreachable,
            exception => exception is EfOnly.WriteOutcomeUnknownException,
            EfOnly.DatabaseConnectionErrors.Contains
        );

    /// <inheritdoc />
    protected override string RemotePrefix => EfOnly.RemotePaths.DefaultPrefix;

    [Theory(
        DisplayName = "[Remote(EfCoreSqlServer)/届かない判定] サーバーの DB に届かない失敗は 503 で答え、読み取りは届かない・書き込みは結果不明。DB に依らない網の失敗は 500"
    )]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.RemoteSqlClientEfCore,
        MemberType = typeof(DatabaseConnectivityRows)
    )]
    public Task Unreachable_IsJudgedAsDeclared(string id) => RunRowAsync(id);

    /// <inheritdoc />
    protected override void RegisterServerRepositories(
        IServiceCollection services,
        DatabaseConnectivityCase input,
        string connectionString
    ) =>
        EfOnly.GeneratedEfCoreRepositoryServiceCollectionExtensions.AddGeneratedEfCoreRepositories(
            services,
            options =>
                options
                    .UseSqlServer(
                        connectionString,
                        sql =>
                        {
                            if (input.Trigger == DatabaseTrigger.ClosedPortRetrying)
                            {
                                sql.EnableRetryOnFailure(
                                    ConnectivityTargets.RetryCount,
                                    ConnectivityTargets.RetryDelay,
                                    null
                                );
                            }
                        }
                    )
                    .IgnoreServiceProviderCacheLimit()
        );

    /// <inheritdoc />
    protected override void RegisterFailingServerRepository(
        IServiceCollection services,
        Exception failure
    ) => services.AddScoped(_ => FailingRepository.For<EfOnly.ICustomerRemoteRepository>(failure));

    /// <inheritdoc />
    protected override void MapEndpoints(WebApplication app) =>
        EfOnly.GeneratedRemoteEndpoints.MapGeneratedRemoteEndpoints(
            app,
            EfOnly.RemoteAccess.AllowAnonymous
        );

    /// <inheritdoc />
    protected override void RegisterClient(
        IServiceCollection services,
        Func<IServiceProvider, HttpClient> httpClientFactory
    ) =>
        EfOnly.GeneratedHttpRemoteRepositoryServiceCollectionExtensions.AddGeneratedHttpRemoteRepositories(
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
        var repository = client.GetRequiredService<EfOnly.ICustomerRemoteRepository>();
        switch (operation)
        {
            case DatabaseOperation.GetAll:
                await repository.GetAllAsync(ct);
                break;
            case DatabaseOperation.Insert:
                await repository.InsertAsync(
                    new EfOnly.CustomerEntity
                    {
                        CustomerId = EfOnly.CustomerIdValue.Create(1),
                        Name = EfOnly.NameValue.Create("probe"),
                        Code = EfOnly.CodeValue.Create("probe"),
                    },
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
            .OfType<EfOnly.RemoteRepositoryException>()
            .Select(ex => new RemoteServerAnswer(ex.StatusCode, ex.Message, ex.CorrelationId))
            .FirstOrDefault();
}
