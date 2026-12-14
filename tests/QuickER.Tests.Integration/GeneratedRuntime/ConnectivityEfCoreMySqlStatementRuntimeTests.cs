using System.Threading.Tasks;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の MySQL（MySql.Data。DB に届いた後の失敗のうち中継を通さない行の包みと判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(MySqlContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCoreMySql)]
public sealed class ConnectivityEfCoreMySqlStatementRuntimeTests(
    MySqlContainerFixture fixture,
    ITestOutputHelper output
) : DatabaseStatementRuntimeTestsBase(output)
{
    /// <inheritdoc />
    private protected override StatementDatabase Database { get; } =
        new MySqlStatementDatabase(fixture);

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.PortableJudge;

    [Theory(
        DisplayName = "[EfCoreMySql/届いた後の失敗] 中継を通さない文の段の失敗ごとに、包みと判定が宣言どおり"
    )]
    [MemberData(
        nameof(DatabaseStatementRows.IdsFor),
        DatabaseDriver.MySqlDataEfCore,
        false,
        MemberType = typeof(DatabaseStatementRows)
    )]
    public Task Statement_IsJudgedAsDeclared(string id) => RunRowAsync(id);
}
