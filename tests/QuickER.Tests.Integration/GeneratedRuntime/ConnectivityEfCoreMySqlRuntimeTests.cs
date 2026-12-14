using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の MySQL（MySql.Data）と、MySqlConnector の接続（DB に届かない失敗の判定）を検証するテストクラス</summary>
/// <remarks>
/// MySqlConnector は生成のランタイムのどの実装先も使わない（利用者が Pomelo を選ぶときのドライバ）ので、生成の Repository を通さずに
/// 接続を直接開く行を派生固有の Theory で持つ。判定の口は同じ生成物のもの。
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCoreMySql)]
public sealed class ConnectivityEfCoreMySqlRuntimeTests(ITestOutputHelper output)
    : ConnectivityRuntimeTestsBase(output)
{
    /// <inheritdoc />
    protected override int DefaultPort => 3306;

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.PortableJudge;

    [Theory(DisplayName = "[EfCoreMySql/届かない判定] 接続の段の失敗ごとに、判定が真で包まない")]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.MySqlDataEfCore,
        MemberType = typeof(DatabaseConnectivityRows)
    )]
    public Task Unreachable_IsJudgedAsDeclared(string id) => RunRowAsync(id);

    [Theory(
        DisplayName = "[EfCoreMySql/届かない判定] MySqlConnector の接続の段の失敗ごとに、判定が真になる"
    )]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.MySqlConnectorDirect,
        MemberType = typeof(DatabaseConnectivityRows)
    )]
    public Task MySqlConnector_Unreachable_IsJudgedAsDeclared(string id) => RunRowAsync(id);

    /// <inheritdoc />
    protected override Task InvokeAsync(
        DatabaseConnectivityCase input,
        string host,
        int port,
        CancellationToken ct
    ) =>
        input.Driver switch
        {
            DatabaseDriver.MySqlConnectorDirect => OpenMySqlConnectorAsync(host, port, ct),
            DatabaseDriver.MySqlDataEfCore => ConnectivityTargets.RunPortableEfCoreAsync(
                options =>
                    options
                        .UseMySQL(
                            ConnectivityTargets.MySqlData(host, port),
                            mysql =>
                            {
                                if (input.Trigger == DatabaseTrigger.ClosedPortRetrying)
                                {
                                    mysql.EnableRetryOnFailure(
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
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(input), input.Driver, null),
        };

    private static async Task OpenMySqlConnectorAsync(string host, int port, CancellationToken ct)
    {
        await using var connection = new MySqlConnector.MySqlConnection(
            ConnectivityTargets.MySqlConnector(host, port)
        );
        await connection.OpenAsync(ct);
    }
}
