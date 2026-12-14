using System.Threading.Tasks;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>QuickER 版 Repository の SQL Server（DB に届いた後の失敗の包みと判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.AdoSqlServer)]
public sealed class ConnectivityAdoSqlServerStatementRuntimeTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
) : DatabaseStatementRuntimeTestsBase(output)
{
    /// <inheritdoc />
    private protected override StatementDatabase Database { get; } =
        new SqlServerStatementDatabase(fixture);

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.ParityJudge;

    [Theory(
        DisplayName = "[AdoSqlServer/届いた後の失敗] 文の段の失敗ごとに、包みと判定と行の数が宣言どおり"
    )]
    [MemberData(
        nameof(DatabaseStatementRows.IdsFor),
        DatabaseDriver.SqlClientAdo,
        MemberType = typeof(DatabaseStatementRows)
    )]
    public Task Statement_IsJudgedAsDeclared(string id) => RunRowAsync(id);
}
