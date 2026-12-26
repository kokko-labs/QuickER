using Microsoft.Data.Sqlite;
using QuickER.Provider.Sqlite;
using QuickER.Runtime;
using QuickER.Runtime.Sqlite;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりの、SQLite の QuickER 版 Repository での答えを検証するテストクラス</summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.ConditionRewrite, RuntimeTarget.AdoSqlite)]
public sealed class ConditionRewriteAdoSqliteRuntimeTests
    : ConditionRewriteRuntimeTestsBase,
        IDisposable
{
    private readonly SqliteTempDatabase _database = SqliteTempDatabase.Create(lightJournal: true);

    /// <summary>規則の名前</summary>
    public static TheoryData<string> Rows() =>
        ConditionRewriteCells.RowData(RuntimeTarget.AdoSqlite);

    /// <summary>夜間に流す規則の名前</summary>
    public static TheoryData<string> NightlyRows() =>
        ConditionRewriteCells.NightlyRowData(RuntimeTarget.AdoSqlite);

    private protected override RuntimeTarget Target => RuntimeTarget.AdoSqlite;

    [Theory(DisplayName = "[ConditionRewrite/SQLite] 同じ意味の別の書き方の条件は C# と同じ答え")]
    [MemberData(nameof(Rows))]
    public Task Rewrites_MatchCSharp(string row) => RunRegularAsync(row);

    [Theory(DisplayName = "[ConditionRewrite/SQLite/夜間] 使う場所と値の全部でも C# と同じ答え")]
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

        return new Repository(new ConnectionFactory(_database.ReadWriteCreateConnectionString));
    }

    private sealed class Repository(ISqlConnectionFactory connections)
        : SqliteRepositoryCore<RewriteEntity, int>(connections);

    /// <summary>配布ランタイムの既定の接続へ、テストのジャーナルの設定を足す</summary>
    private sealed class ConnectionFactory(string connectionString) : ISqlConnectionFactory
    {
        private readonly SqlConnectionFactory _inner = new(connectionString);

        public SqliteConnection CreateConnection() =>
            SqliteLightJournal.Apply(_inner.CreateConnection());
    }
}
