using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using MySql.EntityFrameworkCore.Infrastructure;
using QuickER.Dialects;
using QuickER.Runtime;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの、MySQL の EF Core 版 Repository での答えを検証するテストクラス</summary>
/// <param name="fixture">共有のコンテナ</param>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(MySqlContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.ConditionRewrite, RuntimeTarget.EfCoreMySql)]
public sealed class ConditionRewriteEfCoreMySqlRuntimeTests(MySqlContainerFixture fixture)
    : ConditionRewriteRuntimeTestsBase
{
    /// <summary>規則の名前</summary>
    public static TheoryData<string> Rows() =>
        ConditionRewriteCells.RowData(RuntimeTarget.EfCoreMySql);

    /// <summary>夜間に流す規則の名前</summary>
    public static TheoryData<string> NightlyRows() =>
        ConditionRewriteCells.NightlyRowData(RuntimeTarget.EfCoreMySql);

    private protected override RuntimeTarget Target => RuntimeTarget.EfCoreMySql;

    [Theory(
        DisplayName = "[ConditionRewrite/EF Core MySQL] 同じ意味の別の書き方の条件は C# と同じ答え"
    )]
    [MemberData(nameof(Rows))]
    public Task Rewrites_MatchCSharp(string row) => RunRegularAsync(row);

    [Theory(
        DisplayName = "[ConditionRewrite/EF Core MySQL/夜間] 使う場所と値の全部でも C# と同じ答え"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(NightlyRows))]
    public Task NightlyRewrites_MatchCSharp(string row) => RunNightlyAsync(row);

    private protected override async Task<IRepositoryCore<RewriteEntity, int>> OpenAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        var ct = TestContext.Current.CancellationToken;
        var ddl = ConditionRewriteEfCore.DdlFor(DialectNames.MySql);
        // 行ごとに同じ DDL なので、表が残っていれば行を消すだけで済ませる
        await fixture.ResetToDdlAsync(ddl, ct);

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
        Action<MySQLDbContextOptionsBuilder> configure
    ) => options.UseMySQL(fixture.ConnectionString, configure).IgnoreServiceProviderCacheLimit();
}
