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

    /// <summary>起こし方に合わせた接続文字列（閉じたポートの行は接続のタイムアウトを 15 秒にする）</summary>
    /// <remarks>
    /// Windows は閉じたポートへの接続を約 2 秒で断るので、接続のタイムアウトが 2 秒だと、ODP.NET の接続のタイムアウト（50000）と
    /// 断り（12541）のどちらが先に来るかが実行ごとに変わる（2026-12-16 の実測で、差は 10〜20 ms）。閉じたポートの行は 15 秒にして
    /// 断りを先に来させる。負荷でタイマーが遅れるほど断りとの差は開く。記述子のタイムアウトの行も、記述子のタイムアウト（1 秒）が
    /// 先に来るよう 15 秒にする。答えない相手の行は 2 秒のまま（接続のタイムアウトの 50000 を出させる行）。
    /// </remarks>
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
            DatabaseTrigger.ClosedPort or DatabaseTrigger.ClosedPortRetrying =>
                ConnectivityTargets.Oracle(host, port, connectionTimeout: 15),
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
