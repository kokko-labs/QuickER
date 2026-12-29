using System.Data.Common;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>「データベースにだけある物」の取込を、方言の実 DB で表（<see cref="DatabaseObjectImportRows"/>）と比べる共通基底</summary>
/// <remarks>
/// <para>
/// 自分の方言の行の全部を 1 つの DB に作り、1 回だけ取り込む。行ごとに DB を作り直さないので、ほかの行の物が混ざらないことも一緒に
/// 確かめる。1 つの行の失敗で止めず、食い違いを行の Id で並べる。
/// </para>
/// <para>
/// 読むだけの利用者を作れる方言は、同じ DB をその利用者でも取り込む。見えない物は、エラーでなく行が減る形で現れる。
/// </para>
/// <para>
/// 取り込んだ結果は図のファイルへ保存して開き直し、式と本文の目印（<see cref="DatabaseObjectImportRows.BodyMarker"/>）がファイルのどこにも
/// 無いことと、一覧が変わらないことも確かめる。
/// </para>
/// </remarks>
public abstract class DatabaseObjectImportTestsBase
{
    /// <summary>方言の名前</summary>
    internal abstract string DialectName { get; }

    /// <summary>DB が使えるか（Docker の無い環境では false）</summary>
    protected abstract bool IsAvailable { get; }

    /// <summary>使えないときの理由</summary>
    protected virtual string UnavailableReason => string.Empty;

    /// <summary>空の DB と、取込の範囲の外のスキーマを用意する（前の実行の残りも消す）</summary>
    protected abstract Task PrepareAsync(CancellationToken ct);

    /// <summary><see cref="PrepareAsync"/> が作った物を消す</summary>
    protected abstract Task CleanUpAsync(CancellationToken ct);

    /// <summary>表の持ち主の、開いた接続</summary>
    protected abstract Task<DbConnection> OpenOwnerAsync(CancellationToken ct);

    /// <summary>管理者の、開いた接続</summary>
    protected virtual Task<DbConnection> OpenAdminAsync(CancellationToken ct) => OpenOwnerAsync(ct);

    /// <summary>取り込んだ表を読むだけの利用者の、開いた接続（作らない方言は <c>null</c>）</summary>
    protected virtual Task<DbConnection?> OpenReaderAsync(CancellationToken ct) =>
        Task.FromResult<DbConnection?>(null);

    /// <summary>読むだけの利用者に見える物か</summary>
    internal virtual bool IsVisibleToReader(DatabaseObject item) => true;

    /// <summary>方言の取込</summary>
    protected abstract Task<SchemaImportResult> ImportAsync(
        DbConnection conn,
        CancellationToken ct
    );

    [Fact(
        DisplayName = "[Integration] データベースにだけある物の表: 出る物は並びまで一致し、出ない物は出ない"
    )]
    public async Task Rows_MatchTheDatabase()
    {
        Assert.SkipUnless(IsAvailable, UnavailableReason);

        var ct = TestContext.Current.CancellationToken;
        var cells = DatabaseObjectImportRows
            .All.Select(row => (row.Id, Cell: DatabaseObjectImportRows.CellFor(row, DialectName)))
            .Where(item => item.Cell.Statements.Count > 0)
            .ToList();
        var failures = new List<string>();

        await PrepareAsync(ct);

        try
        {
            foreach (var (id, cell) in cells)
            {
                await CreateAsync(id, cell, failures, ct);
            }

            await using (var owner = await OpenOwnerAsync(ct))
            {
                var result = await ImportAsync(owner, ct);
                Compare("持ち主", result, cells, item => true, failures);
                CompareSaved("持ち主", result, failures);
            }

            await using var reader = await OpenReaderAsync(ct);

            if (reader is not null)
            {
                var result = await ImportAsync(reader, ct);
                Compare("読むだけの利用者", result, cells, IsVisibleToReader, failures);
                CompareSaved("読むだけの利用者", result, failures);
            }
        }
        finally
        {
            await CleanUpAsync(ct);
        }

        string.Join(Environment.NewLine, failures)
            .Should()
            .BeEmpty($"{DialectName} の {cells.Count} 行のうち {failures.Count} 件が食い違う");
    }

    /// <summary>行の物を作る（失敗は行の Id で控えて続ける）</summary>
    private async Task CreateAsync(
        string id,
        DatabaseObjectImportCell cell,
        List<string> failures,
        CancellationToken ct
    )
    {
        try
        {
            await using (var owner = await OpenOwnerAsync(ct))
            {
                await ExecuteAllAsync(owner, cell.Statements, ct);
            }

            if (cell.AdminStatements.Count > 0)
            {
                await using var admin = await OpenAdminAsync(ct);
                await ExecuteAllAsync(admin, cell.AdminStatements, ct);
            }
        }
        catch (DbException ex)
        {
            failures.Add($"{id}: 物を作れない: {ex.Message}");
        }
    }

    /// <summary>文を 1 つずつ流す</summary>
    protected static async Task ExecuteAllAsync(
        DbConnection conn,
        IEnumerable<string> statements,
        CancellationToken ct
    )
    {
        foreach (var statement in statements)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = statement;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>取込の結果を表と比べる</summary>
    private static void Compare(
        string user,
        SchemaImportResult result,
        IReadOnlyList<(string Id, DatabaseObjectImportCell Cell)> cells,
        Func<DatabaseObject, bool> isVisible,
        List<string> failures
    )
    {
        failures.AddRange(
            result
                .Warnings.Where(w => w.Kind == SchemaImportWarningKind.DatabaseObjectsUnavailable)
                .Select(w => $"{user}: 一覧を読めない: {w.Detail}")
        );

        if (result.DatabaseObjects is not { } objects)
        {
            failures.Add($"{user}: 一覧が無い");
            return;
        }

        var actual = objects.ToDictionary(item => item.Table.TableName, item => item.Objects);

        foreach (var (id, cell) in cells)
        {
            foreach (var (table, expected) in cell.Expected)
            {
                if (result.Entities.All(e => e.TableName != table))
                {
                    failures.Add($"{user} / {id}: 表 {table} が取り込まれていない");
                    continue;
                }

                var want = Describe(expected.Where(isVisible));
                var got = Describe(actual.GetValueOrDefault(table) ?? []);

                if (want != got)
                {
                    failures.Add($"{user} / {id}: {table}: 期待 {want}・実際 {got}");
                }
            }
        }

        var declared = cells.SelectMany(item => item.Cell.Expected.Keys).ToHashSet();
        failures.AddRange(
            actual
                .Where(item => !declared.Contains(item.Key))
                .Select(item => $"{user}: 表に無い {item.Key} に {Describe(item.Value)}")
        );
    }

    /// <summary>取込の結果を図のファイルへ保存して開き直し、式と本文が無いことと、一覧が変わらないことを確かめる</summary>
    private void CompareSaved(string user, SchemaImportResult result, List<string> failures)
    {
        var diagram = new ErDiagram
        {
            Entities = result.Entities.ToList(),
            Relationships = result.Relationships.ToList(),
            TargetDbms = DialectName,
        };
        var saved = SchemaDatabaseObjects.ForImportedTables(
            result.DatabaseObjects,
            DialectName,
            tableSchema: null,
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)
        );
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, "saved.json");
        var json = JsonStorageService.SaveAtomic(
            path,
            new DiagramDocument { Schema = diagram, DatabaseObjects = saved?.ToDictionary() }
        );

        if (json.Contains(DatabaseObjectImportRows.BodyMarker, StringComparison.Ordinal))
        {
            var line = json.Split('\n')
                .First(item =>
                    item.Contains(DatabaseObjectImportRows.BodyMarker, StringComparison.Ordinal)
                );
            failures.Add($"{user}: 保存した図に式か本文がある: {line.Trim()}");
        }

        var loaded = JsonStorageService.Load(path).DatabaseObjects ?? [];

        foreach (var entity in result.Entities)
        {
            var before = Describe(saved?.GetValueOrDefault(entity.Id)?.Objects ?? []);
            var after = Describe(loaded.GetValueOrDefault(entity.Id)?.Objects ?? []);

            if (before != after)
            {
                failures.Add(
                    $"{user}: {entity.TableName}: 保存の前 {before}・開き直した後 {after}"
                );
            }
        }

        if (loaded.Count == 0)
        {
            failures.Add($"{user}: 保存した図に一覧が 1 つも無い");
        }
    }

    /// <summary>全部の項目を並びのまま書く</summary>
    internal static string Describe(IEnumerable<DatabaseObject> objects) =>
        "["
        + string.Join(
            "; ",
            objects.Select(item =>
                $"{item.Kind} {item.Name ?? "-"}({string.Join(",", item.Columns)})"
                + (item.IsUnique ? " unique" : "")
                + (item.IsPartial ? " partial" : "")
                + (item.HasExpression ? " expression" : "")
                + (item.IsDisabled ? " disabled" : "")
                + (item.OtherTable is null ? "" : $" from {item.OtherTable}")
            )
        )
        + "]";
}

/// <summary>SQL Server の「データベースにだけある物」の取込を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class DatabaseObjectImportSqlServerTests(SqlServerContainerFixture fixture)
    : DatabaseObjectImportTestsBase
{
    private const string Database = "quicker_db_objects";
    private const string Reader = "quicker_db_objects_reader";
    private const string ReaderPassword = "Reader#12345";

    internal override string DialectName => DialectNames.SqlServer;

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    protected override async Task PrepareAsync(CancellationToken ct)
    {
        await CleanUpAsync(ct);
        await fixture.CreateDatabaseAsync(Database, ct: ct);
        await using var conn = await OpenOwnerAsync(ct);
        await ExecuteAllAsync(
            conn,
            [
                $"CREATE SCHEMA {DatabaseObjectImportRows.OtherSchema}",
                $"CREATE LOGIN {Reader} WITH PASSWORD = '{ReaderPassword}'",
                $"CREATE USER {Reader} FOR LOGIN {Reader}",
                $"GRANT SELECT TO {Reader}",
            ],
            ct
        );
    }

    protected override Task CleanUpAsync(CancellationToken ct) =>
        fixture.ExecuteAsync(
            $"""
            IF DB_ID('{Database}') IS NOT NULL
            BEGIN
                ALTER DATABASE {Database} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE {Database};
            END;
            IF SUSER_ID('{Reader}') IS NOT NULL DROP LOGIN {Reader};
            """,
            ct
        );

    protected override Task<DbConnection> OpenOwnerAsync(CancellationToken ct) =>
        OpenAsync(new(fixture.ConnectionString) { InitialCatalog = Database }, ct);

    protected override async Task<DbConnection?> OpenReaderAsync(CancellationToken ct) =>
        await OpenAsync(
            new(fixture.ConnectionString)
            {
                InitialCatalog = Database,
                UserID = Reader,
                Password = ReaderPassword,
            },
            ct
        );

    protected override Task<SchemaImportResult> ImportAsync(
        DbConnection conn,
        CancellationToken ct
    ) => new SqlServerSchemaImporter().ImportAsync((SqlConnection)conn, tableSchema: null, ct);

    private static async Task<DbConnection> OpenAsync(
        SqlConnectionStringBuilder builder,
        CancellationToken ct
    )
    {
        // DB を消すとプールの接続が使えなくなるので、プールへ残さない
        builder.Pooling = false;
        var conn = new SqlConnection(builder.ConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }
}

/// <summary>PostgreSQL の「データベースにだけある物」の取込を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class DatabaseObjectImportPostgreSqlTests(PostgreSqlContainerFixture fixture)
    : DatabaseObjectImportTestsBase
{
    private const string Reader = "quicker_db_objects_reader";
    private const string ReaderPassword = "reader";

    internal override string DialectName => DialectNames.PostgreSql;

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    protected override async Task PrepareAsync(CancellationToken ct)
    {
        await CleanUpAsync(ct);
        await fixture.ExecuteAsync(
            $"""
            CREATE SCHEMA {DatabaseObjectImportRows.OtherSchema};
            CREATE ROLE {Reader} LOGIN PASSWORD '{ReaderPassword}';
            GRANT USAGE ON SCHEMA public TO {Reader};
            ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT ON TABLES TO {Reader};
            """,
            ct
        );
    }

    protected override async Task CleanUpAsync(CancellationToken ct)
    {
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(
            $"""
            DROP SCHEMA IF EXISTS {DatabaseObjectImportRows.OtherSchema} CASCADE;
            DROP ROLE IF EXISTS {Reader};
            """,
            ct
        );
    }

    protected override async Task<DbConnection> OpenOwnerAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    protected override async Task<DbConnection?> OpenReaderAsync(CancellationToken ct)
    {
        var builder = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Username = Reader,
            Password = ReaderPassword,
            Pooling = false,
        };
        var conn = new NpgsqlConnection(builder.ConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    protected override Task<SchemaImportResult> ImportAsync(
        DbConnection conn,
        CancellationToken ct
    ) => new PostgreSqlSchemaImporter().ImportAsync((NpgsqlConnection)conn, tableSchema: null, ct);
}

/// <summary>MySQL の「データベースにだけある物」の取込を検証するテストクラス</summary>
[Trait("Category", "Integration")]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class DatabaseObjectImportMySqlTests(MySqlContainerFixture fixture)
    : DatabaseObjectImportTestsBase
{
    private const string Reader = "quicker_reader";
    private const string ReaderPassword = "Reader#12345";

    internal override string DialectName => DialectNames.MySql;

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    /// <remarks>表を読めても、トリガーは TRIGGER の権限が無いと見えない。</remarks>
    internal override bool IsVisibleToReader(DatabaseObject item) =>
        item.Kind != DatabaseObjectKind.Trigger;

    protected override async Task PrepareAsync(CancellationToken ct)
    {
        await CleanUpAsync(ct);
        var builder = new MySqlConnectionStringBuilder(fixture.ConnectionString);
        await fixture.ExecuteAsRootAsync(
            $"""
            CREATE DATABASE {DatabaseObjectImportRows.OtherSchema};
            GRANT SELECT, TRIGGER ON {DatabaseObjectImportRows.OtherSchema}.* TO '{builder.UserID}'@'%';
            CREATE USER '{Reader}'@'%' IDENTIFIED BY '{ReaderPassword}';
            GRANT SELECT ON `{builder.Database}`.* TO '{Reader}'@'%';
            GRANT SELECT ON {DatabaseObjectImportRows.OtherSchema}.* TO '{Reader}'@'%';
            """,
            ct
        );
    }

    protected override async Task CleanUpAsync(CancellationToken ct)
    {
        await fixture.ExecuteAsRootAsync(
            $"""
            DROP DATABASE IF EXISTS {DatabaseObjectImportRows.OtherSchema};
            DROP USER IF EXISTS '{Reader}'@'%';
            """,
            ct
        );
        await fixture.ResetSchemaAsync(ct);
    }

    protected override async Task<DbConnection> OpenOwnerAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    protected override async Task<DbConnection> OpenAdminAsync(CancellationToken ct) =>
        await OpenAsync(new(fixture.RootConnectionString), ct);

    protected override async Task<DbConnection?> OpenReaderAsync(CancellationToken ct) =>
        await OpenAsync(
            new(fixture.ConnectionString) { UserID = Reader, Password = ReaderPassword },
            ct
        );

    protected override Task<SchemaImportResult> ImportAsync(
        DbConnection conn,
        CancellationToken ct
    ) => new MySqlSchemaImporter().ImportAsync((MySqlConnection)conn, ct);

    private static async Task<DbConnection> OpenAsync(
        MySqlConnectionStringBuilder builder,
        CancellationToken ct
    )
    {
        // トリガーの文は @t を使う
        builder.AllowUserVariables = true;
        builder.Pooling = false;
        var conn = new MySqlConnection(builder.ConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }
}

/// <summary>Oracle の「データベースにだけある物」の取込を検証するテストクラス</summary>
/// <remarks>読むだけの利用者は作らない。取込は自分のスキーマの物だけを読むので、読むだけの利用者には取り込む表が無い。</remarks>
[Trait("Category", "Integration")]
[Collection(OracleContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class DatabaseObjectImportOracleTests(OracleContainerFixture fixture)
    : DatabaseObjectImportTestsBase
{
    internal override string DialectName => DialectNames.Oracle;

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    protected override async Task PrepareAsync(CancellationToken ct)
    {
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsSystemAsync(
            $"CREATE USER {DatabaseObjectImportRows.OtherOracleUser} IDENTIFIED BY qerother QUOTA UNLIMITED ON USERS;",
            ct
        );
    }

    protected override async Task CleanUpAsync(CancellationToken ct)
    {
        await fixture.ExecuteAsSystemAsync(
            $"DROP USER {DatabaseObjectImportRows.OtherOracleUser} CASCADE;",
            ct
        );
        await fixture.ExecuteAsync("DROP VIEW vw_plain;", ct);
        await fixture.ExecuteAsync("DROP TRIGGER tr_scope", ct);
        await fixture.ResetSchemaAsync(ct);
    }

    protected override async Task<DbConnection> OpenOwnerAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    protected override async Task<DbConnection> OpenAdminAsync(CancellationToken ct)
    {
        var conn = new OracleConnection(fixture.SystemConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    protected override Task<SchemaImportResult> ImportAsync(
        DbConnection conn,
        CancellationToken ct
    ) => new OracleSchemaImporter().ImportAsync((OracleConnection)conn, ct);
}

/// <summary>SQLite の「データベースにだけある物」の取込を検証するテストクラス</summary>
[Trait("Category", "Integration")]
public sealed class DatabaseObjectImportSqliteTests : DatabaseObjectImportTestsBase, IDisposable
{
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();

    internal override string DialectName => DialectNames.Sqlite;

    protected override bool IsAvailable => true;

    protected override Task PrepareAsync(CancellationToken ct) => Task.CompletedTask;

    protected override Task CleanUpAsync(CancellationToken ct) => Task.CompletedTask;

    protected override async Task<DbConnection> OpenOwnerAsync(CancellationToken ct)
    {
        var conn = new SqliteConnection(_db.ReadWriteCreateConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    protected override Task<SchemaImportResult> ImportAsync(
        DbConnection conn,
        CancellationToken ct
    ) => new SqliteSchemaImporter().ImportAsync((SqliteConnection)conn, ct);

    public void Dispose() => _db.Dispose();
}

/// <summary>「データベースにだけある物」の表の形を検証するテストクラス（DB を使わない）</summary>
[Trait("Category", "Integration")]
public sealed class DatabaseObjectImportTableTests
{
    [Fact(
        DisplayName = "データベースにだけある物の表: Id は一意で、どの組も出る物か出ない理由のちょうど一方を持つ"
    )]
    public void Rows_AnswerEveryDialect()
    {
        DatabaseObjectImportRows.All.Select(row => row.Id).Should().OnlyHaveUniqueItems();
        var cells = DatabaseObjectImportRows
            .All.SelectMany(row =>
                DialectNames.All.Select(dialect =>
                    (
                        Name: $"{row.Id} / {dialect}",
                        Cell: DatabaseObjectImportRows.CellFor(row, dialect)
                    )
                )
            )
            .ToList();

        cells
            .Where(item =>
                item.Cell.Reason is null
                    ? !item.Cell.Expected.Values.Any(objects => objects.Length > 0)
                    : string.IsNullOrWhiteSpace(item.Cell.Reason)
            )
            .Select(item => item.Name)
            .Should()
            .BeEmpty("出る組は物を持ち、出ない組は理由を持つ");
        cells
            .Where(item => item.Cell.Statements.Count > 0 && item.Cell.Expected.Count == 0)
            .Select(item => item.Name)
            .Should()
            .BeEmpty("物を作る組は、比べる表を持つ");
    }

    [Fact(
        DisplayName = "データベースにだけある物の表: どの方言でも、作れる種類の全部に出る行がある"
    )]
    public void Rows_CoverEveryKind()
    {
        // 方言がその種類を持たないか、読まないと決めたもの
        var absent = new HashSet<(string Dialect, DatabaseObjectKind Kind)>
        {
            (DialectNames.SqlServer, DatabaseObjectKind.InboundForeignKey),
            (DialectNames.PostgreSql, DatabaseObjectKind.InboundForeignKey),
            (DialectNames.PostgreSql, DatabaseObjectKind.DisabledConstraint),
            (DialectNames.MySql, DatabaseObjectKind.DisabledConstraint),
            (DialectNames.Sqlite, DatabaseObjectKind.CheckConstraint),
            (DialectNames.Sqlite, DatabaseObjectKind.InboundForeignKey),
            (DialectNames.Sqlite, DatabaseObjectKind.DisabledConstraint),
        };
        var shown = DialectNames
            .All.SelectMany(dialect =>
                DatabaseObjectImportRows.All.SelectMany(row =>
                    DatabaseObjectImportRows
                        .CellFor(row, dialect)
                        .Expected.Values.SelectMany(objects => objects)
                        .Select(item => (dialect, item.Kind))
                )
            )
            .ToHashSet();
        var all = DialectNames
            .All.SelectMany(dialect =>
                Enum.GetValues<DatabaseObjectKind>().Select(kind => (dialect, kind))
            )
            .ToHashSet();

        shown.Should().BeEquivalentTo(all.Except(absent));
    }
}
