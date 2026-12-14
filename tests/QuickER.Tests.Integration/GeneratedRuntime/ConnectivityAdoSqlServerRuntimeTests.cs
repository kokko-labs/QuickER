using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>QuickER 版 Repository の SQL Server（Microsoft.Data.SqlClient）（DB に届かない失敗の判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.AdoSqlServer)]
public sealed class ConnectivityAdoSqlServerRuntimeTests(ITestOutputHelper output)
    : ConnectivityRuntimeTestsBase(output)
{
    /// <inheritdoc />
    protected override int DefaultPort => 1433;

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.ParityJudge;

    [Theory(DisplayName = "[AdoSqlServer/届かない判定] 接続の段の失敗ごとに、判定が真で包まない")]
    [MemberData(
        nameof(DatabaseConnectivityRows.IdsFor),
        DatabaseDriver.SqlClientAdo,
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
        ConnectivityTargets.RunAsync(
            new QuickER.Tests.GeneratedBackendParitySqlServerFixture.CustomerRepository(
                new QuickER.Tests.GeneratedBackendParitySqlServerFixture.SqlConnectionFactory(
                    ConnectivityTargets.SqlServer(host, port)
                )
            ),
            input.Operation,
            ct
        );
}
