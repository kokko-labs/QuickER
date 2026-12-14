using System.Threading.Tasks;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版 Repository の Oracle（DB に届いた後の失敗の包みと判定）を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(OracleContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.Connectivity, RuntimeTarget.EfCoreOracle)]
public sealed class ConnectivityEfCoreOracleStatementRuntimeTests(
    OracleContainerFixture fixture,
    ITestOutputHelper output
) : DatabaseStatementRuntimeTestsBase(output)
{
    /// <inheritdoc />
    private protected override StatementDatabase Database { get; } =
        new OracleStatementDatabase(fixture);

    /// <inheritdoc />
    protected override ConnectivityJudge Judge => ConnectivityTargets.PortableJudge;

    [Theory(
        DisplayName = "[EfCoreOracle/届いた後の失敗] 文の段の失敗ごとに、包みと判定と行の数が宣言どおり"
    )]
    [MemberData(
        nameof(DatabaseStatementRows.IdsFor),
        DatabaseDriver.OracleEfCore,
        MemberType = typeof(DatabaseStatementRows)
    )]
    public Task Statement_IsJudgedAsDeclared(string id) => RunRowAsync(id);
}
