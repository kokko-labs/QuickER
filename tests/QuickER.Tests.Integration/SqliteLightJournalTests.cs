using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.Integration.GeneratedRuntime;
using QuickER.Tests.TestSupport;
using Xunit;
using BackendParityContext = QuickER.Tests.GeneratedBackendParityFixture.QuickErDbContext;
using TranslatorParityEfCoreContext = QuickER.Tests.GeneratedTranslatorParityEfCoreFixture.QuickErDbContext;
using TranslatorParitySqlite = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite;
using TranslatorParityVoSqlite = QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.Sqlite;

namespace QuickER.Tests.Integration;

/// <summary>
/// <see cref="SqliteLightJournal"/> の接続ファクトリとインターセプターが、開いた接続へジャーナルの設定を当て、
/// 生成された接続ファクトリの外部キー検査の既定を保つことを確かめる
/// </summary>
/// <remarks>
/// <para>
/// 同期とバックエンドの一致のテストは、外部キー違反を例外として見る（親の削除の順序の誤りを黙った喪失でなく例外で
/// 表に出す）。包みが接続文字列の外部キーの既定を落とすと、それらのテストは違反を見逃したまま緑になる。
/// </para>
/// <para>
/// 翻訳パリティの SQLite の派生（QuickER 版・値オブジェクトの図・EF Core 版）は、派生が使う DB の作り方と登録・構成の
/// static の関数をそのまま呼んで確かめる（派生が軽いジャーナルを外すと、ここの行が赤になる）。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public sealed class SqliteLightJournalTests : IDisposable
{
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();

    public void Dispose()
    {
        // 包みは接続文字列へ外部キーの指定を足すので、一時 DB の後始末が解放するプールとは別のプールになる
        using (
            var connection = new LightJournalSyncConnectionFactory(
                _db.ReadWriteCreateConnectionString
            ).CreateConnection()
        )
        {
            SqliteConnection.ClearPool(connection);
        }

        _db.Dispose();
    }

    /// <summary>
    /// 行の名前・接続文字列が外部キーの検査を指定する接続か（生成の接続ファクトリは <c>Foreign Keys=True</c> を足し、一時 DB のスキーマ準備の接続は指定しない）
    /// </summary>
    public static IEnumerable<object[]> Factories() =>
        [
            ["SyncModel", true],
            ["Sync", true],
            ["SyncVo", true],
            ["BackendParity", true],
            ["TranslatorParity", true],
            ["TranslatorParityVo", true],
            ["TranslatorParityAdoSetup", false],
            ["TranslatorParityEfCoreSetup", false],
        ];

    [Theory(
        DisplayName = "包んだ接続ファクトリは、開くたびに軽いジャーナルにし、外部キー検査の既定を保つ"
    )]
    [MemberData(nameof(Factories))]
    public async Task Factory_AppliesJournalSettingsAndKeepsForeignKeys(
        string fixture,
        bool foreignKeys
    )
    {
        var connectionString = _db.ReadWriteCreateConnectionString;
        using var owner = new DisposableList();
        Func<SqliteConnection> create = fixture switch
        {
            "SyncModel" => new LightJournalSyncModelConnectionFactory(
                connectionString
            ).CreateConnection,
            "Sync" => new LightJournalSyncConnectionFactory(connectionString).CreateConnection,
            "SyncVo" => new LightJournalSyncVoConnectionFactory(connectionString).CreateConnection,
            "BackendParity" => new LightJournalBackendParityConnectionFactory(
                connectionString
            ).CreateConnection,
            "TranslatorParity" => owner
                .Add(
                    TranslatorParityAdoSqliteRuntimeTests.BuildRepositoryProvider(connectionString)
                )
                .GetRequiredService<TranslatorParitySqlite.ISqlConnectionFactory>()
                .CreateConnection,
            "TranslatorParityVo" => owner
                .Add(
                    TranslatorParityAdoSqliteRuntimeTests.BuildValueObjectProvider(connectionString)
                )
                .GetRequiredService<TranslatorParityVoSqlite.ISqlConnectionFactory>()
                .CreateConnection,
            "TranslatorParityAdoSetup" => owner
                .Add(TranslatorParityAdoSqliteRuntimeTests.CreateDatabase())
                .CreateSetupConnection,
            "TranslatorParityEfCoreSetup" => owner
                .Add(TranslatorParityEfCoreSqliteRuntimeTests.CreateDatabase())
                .CreateSetupConnection,
            _ => throw new ArgumentOutOfRangeException(nameof(fixture)),
        };

        // 2 回目はプールから戻った同じハンドルを開く（設定はハンドルに残るが、開くたびに当てる）
        for (var i = 0; i < 2; i++)
        {
            await using var connection = create();
            await connection.OpenAsync(TestContext.Current.CancellationToken);

            (await ReadAsync(connection, "journal_mode")).Should().Be("memory");
            (await ReadAsync(connection, "synchronous")).Should().Be("0");
            (new SqliteConnectionStringBuilder(connection.ConnectionString).ForeignKeys == true)
                .Should()
                .Be(
                    foreignKeys,
                    "生成された接続ファクトリは既定で Foreign Keys=True を足し、スキーマ準備は指定しない"
                );
            (await ReadAsync(connection, "foreign_keys"))
                .Should()
                .Be(
                    foreignKeys
                        ? "1"
                        : await ReadUnwrappedAsync(connection.ConnectionString, "foreign_keys"),
                    "包みは外部キーの検査を変えない（指定の無い接続は、包まない接続と同じ）"
                );
        }

        // 包んだ接続の接続文字列のプールを解放する（一時 DB の後始末が解放するプールと別になりうる）
        using var last = create();
        SqliteConnection.ClearPool(last);
    }

    [Fact(
        DisplayName = "軽いジャーナルの接続が開いている DB へ、既定のジャーナルの接続が書き込んでコミットできる"
    )]
    public async Task DefaultJournalWriter_CommitsWhileLightConnectionIsOpen()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = _db.ReadWriteCreateConnectionString;

        await using (var setup = new SqliteConnection(connectionString))
        {
            await setup.OpenAsync(ct);
            await ExecuteAsync(setup, "CREATE TABLE t (id INTEGER PRIMARY KEY, v TEXT);");
        }

        // 軽い接続で書き込みのトランザクションを 1 つ終え、接続は開いたままにする
        await using var light = new LightJournalSyncConnectionFactory(
            connectionString
        ).CreateConnection();
        await light.OpenAsync(ct);
        await using (var transaction = light.BeginTransaction())
        {
            await ExecuteAsync(light, "INSERT INTO t (id, v) VALUES (1, 'light');");
            transaction.Commit();
        }

        // 既定のジャーナル（DELETE）の接続は、コミットで自分のジャーナルのファイルを消す
        await using var plain = new SqliteConnection(connectionString);
        await plain.OpenAsync(ct);
        await using (var transaction = plain.BeginTransaction())
        {
            await ExecuteAsync(plain, "INSERT INTO t (id, v) VALUES (2, 'plain');");
            transaction.Commit();
        }

        await ExecuteAsync(light, "INSERT INTO t (id, v) VALUES (3, 'light again');");
        (await ReadAsync(plain, "journal_mode")).Should().Be("delete");
        await using var count = plain.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM t;";
        Convert.ToInt64(await count.ExecuteScalarAsync(ct)).Should().Be(3);
    }

    /// <summary>行の名前（EF Core の構成の持ち主）</summary>
    public static IEnumerable<object[]> EfCoreContexts() =>
        [
            ["BackendParity"],
            ["TranslatorParityEfCore"],
        ];

    [Theory(
        DisplayName = "EF Core のインターセプターは、EF Core が開いた接続を軽いジャーナルにする"
    )]
    [MemberData(nameof(EfCoreContexts))]
    public async Task EfCoreInterceptor_AppliesJournalSettings(string fixture)
    {
        var connectionString = _db.ReadWriteCreateConnectionString;
        await using DbContext context = fixture switch
        {
            "BackendParity" => new BackendParityContext(
                new DbContextOptionsBuilder<BackendParityContext>()
                    .UseSqlite(connectionString)
                    .IgnoreServiceProviderCacheLimit()
                    .AddInterceptors(SqliteLightJournal.EfCoreInterceptor)
                    .Options
            ),
            "TranslatorParityEfCore" => new TranslatorParityEfCoreContext(
                TranslatorParityEfCoreOptions(connectionString)
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(fixture)),
        };

        await context.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var connection = (SqliteConnection)context.Database.GetDbConnection();

        (await ReadAsync(connection, "journal_mode")).Should().Be("memory");
        (await ReadAsync(connection, "synchronous")).Should().Be("0");
    }

    /// <summary>翻訳パリティの EF Core の派生と同じ構成の、DbContext のオプション</summary>
    private static DbContextOptions<TranslatorParityEfCoreContext> TranslatorParityEfCoreOptions(
        string connectionString
    )
    {
        var builder = new DbContextOptionsBuilder<TranslatorParityEfCoreContext>();
        TranslatorParityEfCoreSqliteRuntimeTests.ConfigureContext(builder, connectionString);

        return builder.Options;
    }

    /// <summary>行が作ったコンテナ・一時 DB を、行の終わりにまとめて破棄する</summary>
    private sealed class DisposableList : IDisposable
    {
        private readonly List<IDisposable> _items = [];

        public T Add<T>(T item)
            where T : IDisposable
        {
            _items.Add(item);

            return item;
        }

        public void Dispose()
        {
            foreach (var item in _items)
            {
                item.Dispose();
            }
        }
    }

    /// <summary>同じ接続文字列の包まない接続を開いて、PRAGMA の値を読む</summary>
    private static async Task<string?> ReadUnwrappedAsync(string connectionString, string pragma)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(CancellationToken.None);

        return await ReadAsync(connection, pragma);
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private static async Task<string?> ReadAsync(SqliteConnection connection, string pragma)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA {pragma};";

        return Convert.ToString(
            await command.ExecuteScalarAsync(CancellationToken.None),
            System.Globalization.CultureInfo.InvariantCulture
        );
    }
}
