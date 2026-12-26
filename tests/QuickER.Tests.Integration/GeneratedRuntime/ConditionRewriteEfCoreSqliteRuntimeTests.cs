using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using QuickER.Runtime;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの、SQLite の EF Core 版 Repository での答えを検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.ConditionRewrite, RuntimeTarget.EfCoreSqlite)]
public sealed class ConditionRewriteEfCoreSqliteRuntimeTests
    : ConditionRewriteRuntimeTestsBase,
        IDisposable
{
    private readonly SqliteTempDatabase _database = SqliteTempDatabase.Create(lightJournal: true);

    /// <summary>規則の名前</summary>
    public static TheoryData<string> Rows() =>
        ConditionRewriteCells.RowData(RuntimeTarget.EfCoreSqlite);

    /// <summary>夜間に流す規則の名前</summary>
    public static TheoryData<string> NightlyRows() =>
        ConditionRewriteCells.NightlyRowData(RuntimeTarget.EfCoreSqlite);

    private protected override RuntimeTarget Target => RuntimeTarget.EfCoreSqlite;

    [Theory(
        DisplayName = "[ConditionRewrite/EF Core SQLite] 同じ意味の別の書き方の条件は C# と同じ答え"
    )]
    [MemberData(nameof(Rows))]
    public Task Rewrites_MatchCSharp(string row) => RunRegularAsync(row);

    [Theory(
        DisplayName = "[ConditionRewrite/EF Core SQLite/夜間] 使う場所と値の全部でも C# と同じ答え"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    [MemberData(nameof(NightlyRows))]
    public Task NightlyRewrites_MatchCSharp(string row) => RunNightlyAsync(row);

    /// <summary>一時 DB を消す</summary>
    public void Dispose() => _database.Dispose();

    private protected override async Task<IRepositoryCore<RewriteEntity, int>> OpenAsync()
    {
        await _database.ApplyDdlAsync(
            ConditionRewriteTable.Diagram(),
            TestContext.Current.CancellationToken
        );

        return ConditionRewriteEfCore.CreateRepository(options => Use(options, _ => { }));
    }

    private protected override IRepositoryCore<RewriteEntity, int> OpenOneParameter() =>
        ConditionRewriteEfCore.CreateOneParameterRepository(options =>
            Use(
                options,
                sqlite => sqlite.UseParameterizedCollectionMode(ParameterTranslationMode.Parameter)
            )
        );

    private void Use(
        DbContextOptionsBuilder options,
        Action<SqliteDbContextOptionsBuilder> configure
    ) =>
        options
            .UseSqlite(_database.ReadWriteCreateConnectionString, configure)
            .IgnoreServiceProviderCacheLimit()
            .AddInterceptors(SqliteLightJournal.EfCoreInterceptor);
}
