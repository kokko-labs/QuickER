using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の Oracle（ODP.NET）（DB に届かない失敗の判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCoreOracle)]
public sealed class ConnectivityEfCoreOracleRuntimeTests(ITestOutputHelper output)
    : ConnectivityRuntimeTestsBase(output)
{
    /// <inheritdoc />
    protected override int DefaultPort => 1521;

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.PortableJudge;

    [Theory(DisplayName = "[EfCoreOracle/届かない判定] 接続の段の失敗ごとに、判定が真で包まない")]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.OracleEfCore,
        MemberType = typeof(DatabaseConnectivityRows)
    )]
    public Task Unreachable_IsJudgedAsDeclared(string id) => RunRowAsync(id);

    /// <summary>起こし方に合わせた接続文字列（記述子のタイムアウトの行は、記述子のタイムアウトが先に来るよう接続のタイムアウトを 15 秒にする）</summary>
    private static string OracleConnectionString(DatabaseTrigger trigger, string host, int port) =>
        trigger switch
        {
            DatabaseTrigger.ClosedPortDescriptorConnectTimeout => ConnectivityTargets.Oracle(
                host,
                port,
                "(CONNECT_TIMEOUT=1)",
                connectionTimeout: 15
            ),
            DatabaseTrigger.ClosedPortDescriptorTransportTimeout => ConnectivityTargets.Oracle(
                host,
                port,
                "(TRANSPORT_CONNECT_TIMEOUT=1)",
                connectionTimeout: 15
            ),
            _ => ConnectivityTargets.Oracle(host, port),
        };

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
                    .UseOracle(
                        OracleConnectionString(input.Trigger, host, port),
                        oracle =>
                        {
                            if (input.Trigger == DatabaseTrigger.ClosedPortRetrying)
                            {
                                oracle.ExecutionStrategy(
                                    dependencies => new Oracle.EntityFrameworkCore.OracleRetryingExecutionStrategy(
                                        dependencies,
                                        ConnectivityTargets.RetryCount,
                                        ConnectivityTargets.RetryDelay,
                                        null
                                    )
                                );
                            }
                        }
                    )
                    .IgnoreServiceProviderCacheLimit(),
            input.Operation,
            ct
        );
}
