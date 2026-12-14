using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の SQL Server（Microsoft.Data.SqlClient）（DB に届かない失敗の判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCoreSqlServer)]
public sealed class ConnectivityEfCoreSqlServerRuntimeTests(ITestOutputHelper output)
    : ConnectivityRuntimeTestsBase(output)
{
    /// <inheritdoc />
    protected override int DefaultPort => 1433;

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.ParityJudge;

    [Theory(
        DisplayName = "[EfCoreSqlServer/届かない判定] 接続の段の失敗ごとに、判定が真で包まない"
    )]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.SqlClientEfCore,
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
        ConnectivityTargets.RunParityEfCoreAsync(
            options =>
                options
                    .UseSqlServer(
                        ConnectivityTargets.SqlServer(host, port),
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
                    .IgnoreServiceProviderCacheLimit(),
            input.Operation,
            ct
        );
}
