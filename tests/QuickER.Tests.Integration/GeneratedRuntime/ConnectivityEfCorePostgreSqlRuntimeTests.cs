using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の PostgreSQL（Npgsql）（DB に届かない失敗の判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCorePostgreSql)]
public sealed class ConnectivityEfCorePostgreSqlRuntimeTests(ITestOutputHelper output)
    : ConnectivityRuntimeTestsBase(output)
{
    /// <inheritdoc />
    protected override int DefaultPort => 5432;

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.PortableJudge;

    [Theory(
        DisplayName = "[EfCorePostgreSql/届かない判定] 接続の段の失敗ごとに、判定が真で包まない"
    )]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.NpgsqlEfCore,
        MemberType = typeof(DatabaseConnectivityRows)
    )]
    public Task Unreachable_IsJudgedAsDeclared(string id) => RunRowAsync(id);

    /// <inheritdoc />
    protected override Task InvokeAsync(
        DatabaseConnectivityCase input,
        string host,
        int port,
        CancellationToken ct
    ) =>
        ConnectivityTargets.RunPortableEfCoreAsync(
            options =>
                options
                    .UseNpgsql(
                        ConnectivityTargets.PostgreSql(host, port),
                        npgsql =>
                        {
                            if (input.Trigger == DatabaseTrigger.ClosedPortRetrying)
                            {
                                npgsql.EnableRetryOnFailure(
                                    ConnectivityTargets.RetryCount,
                                    ConnectivityTargets.RetryDelay,
                                    null
                                );
                            }
                        }
                    )
                    .IgnoreServiceProviderCacheLimit(),
            input.Operation,
            ct
        );
}
