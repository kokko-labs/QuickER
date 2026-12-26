using QuickER.Dialects;
using QuickER.Runtime;
using QuickER.Runtime.SqlServer;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの、SQL Server の QuickER 版 Repository での答えを検証するテストクラス</summary>
/// <param name="fixture">共有のコンテナ</param>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerDslFuzzContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.ConditionRewrite, RuntimeTarget.AdoSqlServer)]
public sealed class ConditionRewriteAdoSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : ConditionRewriteRuntimeTestsBase
{
    /// <summary>規則の名前</summary>
    public static TheoryData<string> Rows() =>
        ConditionRewriteCells.RowData(RuntimeTarget.AdoSqlServer);

    /// <summary>夜間に流す規則の名前</summary>
    public static TheoryData<string> NightlyRows() =>
        ConditionRewriteCells.NightlyRowData(RuntimeTarget.AdoSqlServer);

    private protected override RuntimeTarget Target => RuntimeTarget.AdoSqlServer;

    [Theory(
        DisplayName = "[ConditionRewrite/SQL Server] 同じ意味の別の書き方の条件は C# と同じ答え"
    )]
    [MemberData(nameof(Rows))]
    public Task Rewrites_MatchCSharp(string row) => RunRegularAsync(row);

    [Theory(
        DisplayName = "[ConditionRewrite/SQL Server/夜間] 使う場所と値の全部でも C# と同じ答え"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(NightlyRows))]
    public Task NightlyRewrites_MatchCSharp(string row) => RunNightlyAsync(row);

    private protected override async Task<IRepositoryCore<RewriteEntity, int>> OpenAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        var ct = TestContext.Current.CancellationToken;
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(ConditionRewriteEfCore.DdlFor(DialectNames.SqlServer), ct);

        return new Repository(new SqlConnectionFactory(fixture.ConnectionString));
    }

    private sealed class Repository(ISqlConnectionFactory connections)
        : SqlServerRepositoryCore<RewriteEntity, int>(connections);
}
