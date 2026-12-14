using System.Threading.Tasks;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の SQL Server（DB に届いた後の失敗の包みと判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCoreSqlServer)]
public sealed class ConnectivityEfCoreSqlServerStatementRuntimeTests(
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
        DisplayName = "[EfCoreSqlServer/届いた後の失敗] 文の段の失敗ごとに、包みと判定と行の数が宣言どおり"
    )]
    [MemberData(
        nameof(DatabaseStatementRows.IdsFor),
        DatabaseDriver.SqlClientEfCore,
        MemberType = typeof(DatabaseStatementRows)
    )]
    public Task Statement_IsJudgedAsDeclared(string id) => RunRowAsync(id);
}
