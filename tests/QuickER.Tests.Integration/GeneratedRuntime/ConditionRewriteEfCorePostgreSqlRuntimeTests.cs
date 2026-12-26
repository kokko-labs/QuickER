using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using QuickER.Dialects;
using QuickER.Runtime;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの、PostgreSQL の EF Core 版 Repository での答えを検証するテストクラス</summary>
/// <param name="fixture">共有のコンテナ</param>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(PostgreSqlContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.ConditionRewrite, RuntimeTarget.EfCorePostgreSql)]
public sealed class ConditionRewriteEfCorePostgreSqlRuntimeTests(PostgreSqlContainerFixture fixture)
    : ConditionRewriteRuntimeTestsBase
{
    /// <summary>規則の名前</summary>
    public static TheoryData<string> Rows() =>
        ConditionRewriteCells.RowData(RuntimeTarget.EfCorePostgreSql);

    /// <summary>夜間に流す規則の名前</summary>
    public static TheoryData<string> NightlyRows() =>
        ConditionRewriteCells.NightlyRowData(RuntimeTarget.EfCorePostgreSql);

    private protected override RuntimeTarget Target => RuntimeTarget.EfCorePostgreSql;

    [Theory(
        DisplayName = "[ConditionRewrite/EF Core PostgreSQL] 同じ意味の別の書き方の条件は C# と同じ答え"
    )]
    [MemberData(nameof(Rows))]
    public Task Rewrites_MatchCSharp(string row) => RunRegularAsync(row);

    [Theory(
        DisplayName = "[ConditionRewrite/EF Core PostgreSQL/夜間] 使う場所と値の全部でも C# と同じ答え"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(NightlyRows))]
    public Task NightlyRewrites_MatchCSharp(string row) => RunNightlyAsync(row);

    private protected override async Task<IRepositoryCore<RewriteEntity, int>> OpenAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        var ct = TestContext.Current.CancellationToken;
        var ddl = ConditionRewriteEfCore.DdlFor(DialectNames.PostgreSql);
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(ddl, ct);

        return ConditionRewriteEfCore.CreateRepository(options => Use(options, _ => { }));
    }

    private protected override IRepositoryCore<RewriteEntity, int> OpenOneParameter() =>
        ConditionRewriteEfCore.CreateOneParameterRepository(options =>
            Use(
                options,
                provider =>
                    provider.UseParameterizedCollectionMode(ParameterTranslationMode.Parameter)
            )
        );

    private void Use(
        DbContextOptionsBuilder options,
        Action<NpgsqlDbContextOptionsBuilder> configure
    ) => options.UseNpgsql(fixture.ConnectionString, configure).IgnoreServiceProviderCacheLimit();
}
