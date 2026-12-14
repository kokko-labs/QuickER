using System.Threading.Tasks;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の PostgreSQL（DB に届いた後の失敗の包みと判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(PostgreSqlContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCorePostgreSql)]
public sealed class ConnectivityEfCorePostgreSqlStatementRuntimeTests(
    PostgreSqlContainerFixture fixture,
    ITestOutputHelper output
) : DatabaseStatementRuntimeTestsBase(output)
{
    /// <inheritdoc />
    private protected override StatementDatabase Database { get; } =
        new PostgreSqlStatementDatabase(fixture);

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.PortableJudge;

    [Theory(
        DisplayName = "[EfCorePostgreSql/届いた後の失敗] 文の段の失敗ごとに、包みと判定と行の数が宣言どおり"
    )]
    [MemberData(
        nameof(DatabaseStatementRows.IdsFor),
        DatabaseDriver.NpgsqlEfCore,
        MemberType = typeof(DatabaseStatementRows)
    )]
    public Task Statement_IsJudgedAsDeclared(string id) => RunRowAsync(id);
}
