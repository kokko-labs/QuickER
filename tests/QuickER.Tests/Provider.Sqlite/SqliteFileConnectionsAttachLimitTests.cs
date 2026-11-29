using System.IO;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using QuickER.Provider.Sqlite;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Provider.Sqlite;

/// <summary>
/// QuickER が開く SQLite の接続（<see cref="SqliteFileConnections.Create"/>）は、開くたびにほかの DB の添付（<c>ATTACH</c>・内部で添付する
/// <c>VACUUM INTO</c>）を断る（4 回目の効果測定の 4XS1 の多重の守り）
/// </summary>
/// <remarks>
/// 単発のテストにする理由：守りの 1 段目（原文が 1 つの <c>CREATE</c> 文かの判定 <c>SqliteSchemaText</c>）が先に断るので、取込・同期の期待の行
/// （<c>SyncPlanExpectationRows.RealSqliteSchemaText.cs</c> の表 F）からは 2 段目の添付の制限を観測できない。制限は接続の作り手 1 か所の実装の細部で、
/// ほかの次元と掛け合わせる意味が無い。作り手は開く前の接続を返し、上限は開いた接続のハンドルに掛かって閉じると消えるので、
/// ファイルの接続・メモリの DB の接続・閉じて開き直した接続の 3 つで確かめ、対照として作り手を通さない接続では添付できることを見る。
/// このアセンブリは InternalsVisibleTo を持たない（テストは公開 API 越し）ので、作り手は反射で呼ぶ。公開の経路（同期の実行器）でも 1 回確かめる。
/// </remarks>
public sealed class SqliteFileConnectionsAttachLimitTests : IDisposable
{
    private readonly TestTempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Connections_RefuseAttachAndVacuumIntoOnEveryOpen()
    {
        var database = Path.Combine(_temp.Path, "db.sqlite");
        var outside = Path.Combine(_temp.Path, "outside.sqlite");
        var fileConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = database,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ConnectionString;

        // 対照：作り手を通さない接続は添付できる（断られるのが制限のためであることを確かめる）
        using (var plain = new SqliteConnection(fileConnectionString + ";Pooling=False"))
        {
            plain.Open();
            Run(plain, $"ATTACH '{outside}' AS z; DETACH z;");
        }

        File.Delete(outside);

        using var file = Create(fileConnectionString);
        file.Open();
        AssertRefused(file, "file connection");

        file.Close();
        file.Open();
        AssertRefused(file, "file connection reopened");

        using var memory = Create("Data Source=:memory:");
        memory.Open();
        AssertRefused(memory, "in-memory connection");

        // 公開の経路：同期の実行器（作り手で開く）が流すスクリプトの ATTACH も断られ、同期は巻き戻る
        var result = await new SqliteProvider().SyncExecutor.ExecuteAsync(
            new QuickER.Provider.DbConnectionSettings { FilePath = database },
            $"ATTACH '{outside}' AS z;",
            TestContext.Current.CancellationToken
        );
        result.Committed.Should().BeFalse("実行器の接続も ATTACH を断る");
        result.Error.Should().Contain("too many attached databases");

        File.Exists(outside)
            .Should()
            .BeFalse("断られた ATTACH・VACUUM INTO は外のファイルを作らない");

        void AssertRefused(SqliteConnection connection, string what)
        {
            var attach = () => Run(connection, $"ATTACH '{outside}' AS z;");
            attach
                .Should()
                .Throw<SqliteException>($"{what}: ATTACH は断られる")
                .WithMessage("*too many attached databases*");

            var vacuumInto = () => Run(connection, $"VACUUM INTO '{outside}';");
            vacuumInto
                .Should()
                .Throw<SqliteException>($"{what}: VACUUM INTO は内部で添付するので断られる");
        }
    }

    /// <summary>作り手（internal の <c>SqliteFileConnections.Create</c>）を反射で呼ぶ</summary>
    private static SqliteConnection Create(string connectionString) =>
        (SqliteConnection)
            typeof(SqliteProvider)
                .Assembly.GetType(
                    "QuickER.Provider.Sqlite.SqliteFileConnections",
                    throwOnError: true
                )!
                .GetMethod("Create")!
                .Invoke(null, [connectionString])!;

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();

        while (reader.NextResult()) { }
    }
}
