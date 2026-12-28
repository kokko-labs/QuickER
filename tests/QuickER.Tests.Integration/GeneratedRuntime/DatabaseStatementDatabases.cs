using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using Parity = QuickER.Tests.GeneratedBackendParitySqlServerFixture;
using Portable = QuickER.Tests.GeneratedPortableFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>DB に届いた後の失敗の行が待つセッションの種類</summary>
public enum StatementWait
{
    /// <summary>ほかのトランザクションのロックを待つ文</summary>
    Lock,

    /// <summary>トリガーの中の待ち（<c>WAITFOR</c>・<c>pg_sleep</c>・<c>SLEEP</c>・<c>DBMS_SESSION.SLEEP</c>）</summary>
    Sleep,
}

/// <summary>
/// DB に届いた後の失敗の行（<see cref="DatabaseStatementRows"/>）が使う、コンテナの DB ごとの準備・観測の口
/// </summary>
/// <remarks>
/// <para>
/// 操作が使う接続文字列は、プールせず（失敗した接続をプールへ残さない）、中継が読めるよう暗号化しない（SQL Server は
/// <c>Encrypt=Optional</c>＝ログインの後は平文・PostgreSQL と MySQL は SSL なし）。コマンドのタイムアウトは EF Core の構成で渡す
/// （QuickER 版は接続文字列の <c>Command Timeout</c>）。
/// </para>
/// <para>
/// ロックの持ち主・行の数え上げ・待つセッションの観測と殺す操作は、中継を通さないフィクスチャの接続で流す。
/// </para>
/// <para>
/// 操作の接続には行ごとに一意の目印（<see cref="NewMarker"/>）を付け、待つセッションの観測と行の終わりの片付けは、その目印の
/// セッションだけを見る（SQL Server は <c>Application Name</c> と <c>sys.dm_exec_sessions.program_name</c>・PostgreSQL は
/// <c>Application Name</c> と <c>pg_stat_activity.application_name</c>・Oracle は接続が開いた後に付ける <c>ClientId</c> と
/// <c>v$session.client_identifier</c>）。サーバーは、待っている間に中継で切られた接続に気づかないので、前の行のセッションが
/// 同じ鍵で待ち続ける。目印で絞らないと、次の行の観測がそのセッションを見つけ、操作が中継へつながる前に中継をリセットして
/// しまう。MySQL は目印を付けられないので、観測を目印で絞らず、片付けもしない（理由は型の remarks）。
/// </para>
/// </remarks>
internal abstract class StatementDatabase
{
    /// <summary>片付けが目印のセッションの終わりを待つ上限</summary>
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(10);

    /// <summary>片付けが目印のセッションを見に行く間隔</summary>
    private static readonly TimeSpan EndPollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>行ごとに一意の操作の接続の目印（SQL Server の 128 文字・PostgreSQL の 63 バイトに収まる）</summary>
    public static string NewMarker() =>
        string.Create(CultureInfo.InvariantCulture, $"quicker-stmt-{Guid.NewGuid():N}");

    /// <summary>行の鍵（どの行もこのキーの行を書き、数える）</summary>
    public const int Key = 1;

    /// <summary>コンテナが使えるか</summary>
    public abstract bool IsAvailable { get; }

    /// <summary>使えない理由</summary>
    public abstract string UnavailableReason { get; }

    /// <summary>中継の上流（コンテナの DB の宛先）</summary>
    public abstract (string Host, int Port) Upstream { get; }

    /// <summary>中継がクライアントからサーバーへの塊に COMMIT を見分ける判定（null は中継で見分けない）</summary>
    public abstract Func<ReadOnlyMemory<byte>, bool>? CommitMatcher { get; }

    /// <summary>操作が使う接続文字列</summary>
    /// <param name="host">宛先のホスト（中継かコンテナ）</param>
    /// <param name="port">宛先のポート</param>
    /// <param name="commandTimeout">接続文字列に書くコマンドのタイムアウト（秒・null は書かない）</param>
    /// <param name="marker">行の目印（<see cref="NewMarker"/>。接続文字列に書けない DB は使わない）</param>
    public abstract string ConnectionString(
        string host,
        int port,
        int? commandTimeout,
        string marker
    );

    /// <summary>操作が使うドライバの接続を作る（開かない）</summary>
    /// <param name="connectionString">接続文字列</param>
    public abstract DbConnection CreateConnection(string connectionString);

    /// <summary>スキーマを空にして、行が使う表を作る</summary>
    /// <param name="ct">取り消し</param>
    public abstract Task CreateTablesAsync(CancellationToken ct);

    /// <summary>スキーマを空にする（行の終わりの片付け）</summary>
    /// <param name="ct">取り消し</param>
    public abstract Task ResetAsync(CancellationToken ct);

    /// <summary>中継を通さない接続を開く（ロックの持ち主・数え上げ）</summary>
    /// <param name="ct">取り消し</param>
    public abstract Task<DbConnection> OpenDirectAsync(CancellationToken ct);

    /// <summary>顧客の表に鍵の行を入れる文（ロックの持ち主と一意制約の違反の 1 本目）</summary>
    public abstract string OwnerInsertSql { get; }

    /// <summary>表の AFTER INSERT のトリガーで 3 秒待たせる</summary>
    /// <param name="ct">取り消し</param>
    public abstract Task CreateWaitTriggerAsync(CancellationToken ct);

    /// <summary>目印の接続のうち待っているセッション（<see cref="KillAsync"/> で殺せる形・無ければ null）</summary>
    /// <param name="wait">待ちの種類</param>
    /// <param name="marker">行の目印（付けられない DB は絞らない）</param>
    /// <param name="ct">取り消し</param>
    public abstract Task<string?> FindWaitingSessionAsync(
        StatementWait wait,
        string marker,
        CancellationToken ct
    );

    /// <summary>目印の接続のセッションでサーバーに残っているもの（<see cref="KillAsync"/> で殺せる形・付けられない DB は空）</summary>
    /// <param name="marker">行の目印</param>
    /// <param name="ct">取り消し</param>
    protected abstract Task<IReadOnlyList<string>> FindMarkedSessionsAsync(
        string marker,
        CancellationToken ct
    );

    /// <summary>セッションを殺す</summary>
    /// <param name="session"><see cref="FindWaitingSessionAsync"/> が返したセッション</param>
    /// <param name="ct">取り消し</param>
    public abstract Task KillAsync(string session, CancellationToken ct);

    /// <summary>目印の接続のセッションでサーバーに残っているものを殺し、無くなるまで待つ（行の終わりの片付け）</summary>
    /// <param name="marker">行の目印</param>
    /// <param name="ct">取り消し</param>
    /// <remarks>
    /// <para>
    /// 中継で切った接続のサーバー側のセッションは、持ち主を巻き戻した後も残りうる（待っていた文を続け、切れた接続へ答えを
    /// 書こうとするまで切断に気づかない）。次の行の表の作り直しと持ち主の鍵の行を待たせないよう、表を空にする前に終わらせる。
    /// </para>
    /// <para>
    /// 殺す間にセッションが自分で終わると殺す文が失敗するので、殺す文の失敗は捨てて、次の観測で残っているかを見る。上限の
    /// 間に無くならなければ、残ったセッションを名指しして投げる。
    /// </para>
    /// </remarks>
    public async Task EndMarkedSessionsAsync(string marker, CancellationToken ct)
    {
        var elapsed = Stopwatch.StartNew();

        while (true)
        {
            var sessions = await FindMarkedSessionsAsync(marker, ct);

            if (sessions.Count == 0)
            {
                return;
            }

            if (elapsed.Elapsed > EndLimit)
            {
                throw new InvalidOperationException(
                    $"目印 {marker} のセッション（{string.Join("・", sessions)}）が {EndLimit.TotalSeconds} 秒の間に終わらなかった"
                );
            }

            foreach (var session in sessions)
            {
                try
                {
                    await KillAsync(session, ct);
                }
                catch (DbException)
                {
                    // 殺す前に終わったセッション（SQL Server の 6106 など）。残っているかは次の観測で見る
                }
            }

            await Task.Delay(EndPollInterval, ct);
        }
    }

    /// <summary>方言の引用符で囲んだ表か列の名前</summary>
    /// <param name="name">表か列の名前</param>
    protected virtual string Quote(string name) => name;

    /// <summary>表のうち鍵（<see cref="Key"/>）の行の数</summary>
    /// <param name="table">表の名前</param>
    /// <param name="keyColumn">主キーの列の名前</param>
    /// <param name="ct">取り消し</param>
    public async Task<int> CountAsync(string table, string keyColumn, CancellationToken ct)
    {
        await using var connection = await OpenDirectAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"SELECT COUNT(*) FROM {Quote(table)} WHERE {Quote(keyColumn)} = {Key.ToString(CultureInfo.InvariantCulture)}";
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>1 つの値を読む文を流す（<paramref name="marker"/> は文の <c>@marker</c>〔Oracle は <c>:marker</c>〕へ束縛する）</summary>
    protected static async Task<object?> ScalarAsync(
        DbConnection connection,
        string sql,
        CancellationToken ct,
        string? marker = null
    )
    {
        await using var command = CreateCommand(connection, sql, marker);
        var value = await command.ExecuteScalarAsync(ct);
        return value is DBNull ? null : value;
    }

    /// <summary>1 列目の値を全部の行について読む文を流す（<paramref name="marker"/> は文の <c>@marker</c>〔Oracle は <c>:marker</c>〕へ束縛する）</summary>
    protected static async Task<IReadOnlyList<string>> ColumnAsync(
        DbConnection connection,
        string sql,
        string marker,
        CancellationToken ct
    )
    {
        await using var command = CreateCommand(connection, sql, marker);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var values = new List<string>();

        while (await reader.ReadAsync(ct))
        {
            values.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
        }

        return values;
    }

    /// <summary>文のコマンドを作る（目印があれば <c>marker</c> の名前で束縛する。綴りの前置きは方言の文が書く）</summary>
    private static DbCommand CreateCommand(DbConnection connection, string sql, string? marker)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;

        if (marker is not null)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "marker";
            parameter.Value = marker;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    /// <summary>結果を読まない文を流す</summary>
    protected static async Task ExecuteAsync(
        DbConnection connection,
        string sql,
        CancellationToken ct
    )
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>SQL Server のコンテナ（生成物は BackendParitySqlServerFixture）</summary>
internal sealed class SqlServerStatementDatabase(SqlServerContainerFixture fixture)
    : StatementDatabase
{
    /// <inheritdoc />
    public override bool IsAvailable => fixture.IsAvailable;

    /// <inheritdoc />
    public override string UnavailableReason => fixture.UnavailableReason;

    /// <inheritdoc />
    public override (string Host, int Port) Upstream
    {
        get
        {
            var source = new SqlConnectionStringBuilder(fixture.ConnectionString).DataSource;
            var address = source.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase)
                ? source[4..]
                : source;
            var comma = address.LastIndexOf(',');
            return comma < 0
                ? (address, 1433)
                : (
                    address[..comma],
                    int.Parse(address[(comma + 1)..], CultureInfo.InvariantCulture)
                );
        }
    }

    /// <inheritdoc />
    public override Func<ReadOnlyMemory<byte>, bool>? CommitMatcher =>
        RelayCommitMatchers.TdsCommit;

    /// <inheritdoc />
    public override string ConnectionString(
        string host,
        int port,
        int? commandTimeout,
        string marker
    )
    {
        var builder = new SqlConnectionStringBuilder(fixture.ConnectionString)
        {
            DataSource = string.Create(CultureInfo.InvariantCulture, $"tcp:{host},{port}"),
            Encrypt = SqlConnectionEncryptOption.Optional,
            Pooling = false,
            ConnectRetryCount = 0,
            ApplicationName = marker,
        };

        if (commandTimeout is { } seconds)
        {
            builder.CommandTimeout = seconds;
        }

        return builder.ConnectionString;
    }

    /// <inheritdoc />
    public override DbConnection CreateConnection(string connectionString) =>
        new SqlConnection(connectionString);

    /// <inheritdoc />
    public override async Task CreateTablesAsync(CancellationToken ct)
    {
        await fixture.ResetSchemaAsync(ct);
        await fixture.ApplyDdlAsync(
            Parity.BackendParitySqlServerFixtureDefinition.BuildForSqlServerDdl(),
            ct
        );
    }

    /// <inheritdoc />
    public override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    /// <inheritdoc />
    public override async Task<DbConnection> OpenDirectAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    /// <inheritdoc />
    public override string OwnerInsertSql =>
        "INSERT INTO customers (customer_id, name, code) VALUES (1, N'owner', N'owner')";

    /// <inheritdoc />
    public override Task CreateWaitTriggerAsync(CancellationToken ct) =>
        fixture.ExecuteAsync(
            "CREATE TRIGGER quicker_probe_wait ON customers AFTER INSERT AS BEGIN SET NOCOUNT ON; WAITFOR DELAY '00:00:03'; END",
            ct
        );

    /// <inheritdoc />
    public override async Task<string?> FindWaitingSessionAsync(
        StatementWait wait,
        string marker,
        CancellationToken ct
    )
    {
        await using var connection = await OpenDirectAsync(ct);
        var condition =
            wait == StatementWait.Lock ? "r.blocking_session_id <> 0" : "r.wait_type = 'WAITFOR'";
        var session = await ScalarAsync(
            connection,
            $"SELECT TOP 1 r.session_id FROM sys.dm_exec_requests r JOIN sys.dm_exec_sessions s ON s.session_id = r.session_id WHERE {condition} AND s.program_name = @marker AND r.session_id <> @@SPID",
            ct,
            marker
        );
        return session is null ? null : Convert.ToString(session, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<string>> FindMarkedSessionsAsync(
        string marker,
        CancellationToken ct
    )
    {
        await using var connection = await OpenDirectAsync(ct);
        return await ColumnAsync(
            connection,
            "SELECT session_id FROM sys.dm_exec_sessions WHERE program_name = @marker AND session_id <> @@SPID",
            marker,
            ct
        );
    }

    /// <inheritdoc />
    public override async Task KillAsync(string session, CancellationToken ct)
    {
        await using var connection = await OpenDirectAsync(ct);
        await ExecuteAsync(
            connection,
            $"KILL {int.Parse(session, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)}",
            ct
        );
    }
}

/// <summary>PostgreSQL のコンテナ（生成物は PortableFixture）</summary>
internal sealed class PostgreSqlStatementDatabase(PostgreSqlContainerFixture fixture)
    : StatementDatabase
{
    /// <inheritdoc />
    public override bool IsAvailable => fixture.IsAvailable;

    /// <inheritdoc />
    public override string UnavailableReason => fixture.UnavailableReason;

    /// <inheritdoc />
    public override (string Host, int Port) Upstream
    {
        get
        {
            var builder = new NpgsqlConnectionStringBuilder(fixture.ConnectionString);
            return (builder.Host!, builder.Port);
        }
    }

    /// <inheritdoc />
    public override Func<ReadOnlyMemory<byte>, bool>? CommitMatcher =>
        RelayCommitMatchers.CommitText;

    /// <inheritdoc />
    public override string ConnectionString(
        string host,
        int port,
        int? commandTimeout,
        string marker
    )
    {
        var builder = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Host = host,
            Port = port,
            SslMode = SslMode.Disable,
            Pooling = false,
            ApplicationName = marker,
        };

        if (commandTimeout is { } seconds)
        {
            builder.CommandTimeout = seconds;
        }

        return builder.ConnectionString;
    }

    /// <inheritdoc />
    public override DbConnection CreateConnection(string connectionString) =>
        new NpgsqlConnection(connectionString);

    /// <inheritdoc />
    public override async Task CreateTablesAsync(CancellationToken ct)
    {
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(
            new PostgreSqlDdlGenerator().Build(
                Portable.PortableFixtureDefinition.Build(Portable.PortableDialect.PostgreSql)
            ),
            ct
        );
    }

    /// <inheritdoc />
    public override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    /// <inheritdoc />
    public override async Task<DbConnection> OpenDirectAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    /// <inheritdoc />
    public override string OwnerInsertSql =>
        "INSERT INTO customers (customer_id, name) VALUES (1, 'owner')";

    /// <inheritdoc />
    public override Task CreateWaitTriggerAsync(CancellationToken ct) =>
        fixture.ExecuteAsync(
            """
            CREATE FUNCTION quicker_probe_wait() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                PERFORM pg_sleep(3);
                RETURN NULL;
            END
            $$;
            CREATE TRIGGER quicker_probe_wait AFTER INSERT ON customers FOR EACH ROW EXECUTE FUNCTION quicker_probe_wait();
            """,
            ct
        );

    /// <inheritdoc />
    public override async Task<string?> FindWaitingSessionAsync(
        StatementWait wait,
        string marker,
        CancellationToken ct
    )
    {
        await using var connection = await OpenDirectAsync(ct);
        var condition =
            wait == StatementWait.Lock ? "wait_event_type = 'Lock'" : "wait_event = 'PgSleep'";
        var pid = await ScalarAsync(
            connection,
            $"SELECT pid FROM pg_stat_activity WHERE {condition} AND application_name = @marker AND pid <> pg_backend_pid() LIMIT 1",
            ct,
            marker
        );
        return pid is null ? null : Convert.ToString(pid, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<string>> FindMarkedSessionsAsync(
        string marker,
        CancellationToken ct
    )
    {
        await using var connection = await OpenDirectAsync(ct);
        return await ColumnAsync(
            connection,
            "SELECT pid FROM pg_stat_activity WHERE application_name = @marker AND pid <> pg_backend_pid()",
            marker,
            ct
        );
    }

    /// <inheritdoc />
    public override async Task KillAsync(string session, CancellationToken ct)
    {
        await using var connection = await OpenDirectAsync(ct);
        await ScalarAsync(
            connection,
            $"SELECT pg_terminate_backend({int.Parse(session, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)})",
            ct
        );
    }
}

/// <summary>MySQL のコンテナ（生成物は PortableFixture・操作のドライバは MySql.Data）</summary>
/// <remarks>
/// <para>
/// フィクスチャの接続（持ち主・数え上げ・観測）は MySqlConnector。トリガーと観測は root で流す（バイナリログのある既定の構成で
/// トリガーを作れ、ほかのセッションを読めるため）。
/// </para>
/// <para>
/// 操作の接続に目印を付けない：操作のドライバ MySql.Data の接続文字列には、サーバーから読める接続の属性（<c>program_name</c>）を
/// 書く口が無い。観測はトリガーの待ち（<c>User sleep</c>）だけで、行は数える前にその待ちが無くなるまで待つ
/// （<see cref="DatabaseStatementRuntimeTestsBase"/>）ので、前の行の待ちは次の行へ残らない。
/// </para>
/// </remarks>
internal sealed class MySqlStatementDatabase(MySqlContainerFixture fixture) : StatementDatabase
{
    /// <inheritdoc />
    public override bool IsAvailable => fixture.IsAvailable;

    /// <inheritdoc />
    public override string UnavailableReason => fixture.UnavailableReason;

    /// <inheritdoc />
    public override (string Host, int Port) Upstream
    {
        get
        {
            var builder = new MySqlConnector.MySqlConnectionStringBuilder(fixture.ConnectionString);
            return (builder.Server, (int)builder.Port);
        }
    }

    /// <inheritdoc />
    public override Func<ReadOnlyMemory<byte>, bool>? CommitMatcher =>
        RelayCommitMatchers.CommitText;

    /// <inheritdoc />
    public override string ConnectionString(
        string host,
        int port,
        int? commandTimeout,
        string marker
    )
    {
        var source = new MySqlConnector.MySqlConnectionStringBuilder(fixture.ConnectionString);
        var builder = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder
        {
            Server = host,
            Port = (uint)port,
            UserID = source.UserID,
            Password = source.Password,
            Database = source.Database,
            SslMode = MySql.Data.MySqlClient.MySqlSslMode.Disabled,
            AllowPublicKeyRetrieval = true,
            Pooling = false,
        };

        if (commandTimeout is { } seconds)
        {
            builder.DefaultCommandTimeout = (uint)seconds;
        }

        return builder.ConnectionString;
    }

    /// <inheritdoc />
    public override DbConnection CreateConnection(string connectionString) =>
        new MySql.Data.MySqlClient.MySqlConnection(connectionString);

    /// <inheritdoc />
    public override async Task CreateTablesAsync(CancellationToken ct)
    {
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(
            new MySqlDdlGenerator().Build(
                Portable.PortableFixtureDefinition.Build(Portable.PortableDialect.MySql)
            ),
            ct
        );
    }

    /// <inheritdoc />
    public override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    /// <inheritdoc />
    public override async Task<DbConnection> OpenDirectAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    /// <inheritdoc />
    protected override string Quote(string name) => $"`{name}`";

    /// <inheritdoc />
    public override string OwnerInsertSql =>
        "INSERT INTO `customers` (`customer_id`, `name`) VALUES (1, 'owner')";

    /// <inheritdoc />
    public override Task CreateWaitTriggerAsync(CancellationToken ct)
    {
        var database = new MySqlConnector.MySqlConnectionStringBuilder(
            fixture.ConnectionString
        ).Database;
        return fixture.ExecuteAsRootAsync(
            $"CREATE TRIGGER `{database}`.`quicker_probe_wait` AFTER INSERT ON `{database}`.`customers` FOR EACH ROW DO SLEEP(3)",
            ct
        );
    }

    /// <inheritdoc />
    public override async Task<string?> FindWaitingSessionAsync(
        StatementWait wait,
        string marker,
        CancellationToken ct
    )
    {
        // ロックを待つ行は MySQL では作らない（NotCreated）ので、トリガーの待ちだけを読む
        if (wait != StatementWait.Sleep)
        {
            throw new NotSupportedException("MySQL の行はロックを待たない（作らない組）");
        }

        await using var connection = new MySqlConnector.MySqlConnection(
            fixture.RootConnectionString
        );
        await connection.OpenAsync(ct);
        var id = await ScalarAsync(
            connection,
            "SELECT ID FROM performance_schema.processlist WHERE STATE = 'User sleep' AND ID <> CONNECTION_ID() LIMIT 1",
            ct
        );
        return id is null ? null : Convert.ToString(id, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    /// <remarks>目印を付けられないので、いつも空（型の remarks）。</remarks>
    protected override Task<IReadOnlyList<string>> FindMarkedSessionsAsync(
        string marker,
        CancellationToken ct
    ) => Task.FromResult<IReadOnlyList<string>>([]);

    /// <inheritdoc />
    public override Task KillAsync(string session, CancellationToken ct) =>
        fixture.ExecuteAsRootAsync(
            $"KILL {long.Parse(session, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)}",
            ct
        );
}

/// <summary>Oracle のコンテナ（生成物は PortableFixture）</summary>
/// <remarks>
/// <para>
/// DDL の生成器は名前を引用するので、手で書く文も小文字の名前を引用する。観測と殺す操作は SYSTEM で流す。
/// </para>
/// <para>
/// 目印の付け方：ODP.NET の接続文字列には <c>v$session</c> から読める目印を書く属性が無いので、操作の <c>DbContext</c> に足した
/// インターセプター（<see cref="DatabaseStatementTargets"/>）が、接続が開き終わった時に接続の <c>ClientId</c> へ入れる。
/// <c>ClientId</c> は次の要求と一緒に届くので、目印が <c>v$session.client_identifier</c> に見えるのは、接続を開き終えた後だけ
/// （文が届く前の往復で見え始めることはあるので、文が届いたことは待ちの名前と組で見る）。
/// </para>
/// <para>
/// ロックの待ちは、待ちの名前（行のロック）で見分ける。<c>blocking_session</c> があるかでは見分けない：ログインの終わりの
/// ログの書き出し待ち（<c>log file sync</c>。<c>blocking_session</c> は LGWR のセッション）など、行のロックでない待ちでも
/// 埋まる。それを拾うと、操作が接続を開き終える前に中継をリセットし、届いた後の失敗でなく接続の段の失敗を見てしまう。
/// </para>
/// </remarks>
internal sealed class OracleStatementDatabase(OracleContainerFixture fixture) : StatementDatabase
{
    /// <inheritdoc />
    public override bool IsAvailable => fixture.IsAvailable;

    /// <inheritdoc />
    public override string UnavailableReason => fixture.UnavailableReason;

    /// <summary>フィクスチャの接続記述子（<c>host:port/service</c>）を分ける</summary>
    private (string Host, int Port, string Service) Descriptor
    {
        get
        {
            var source = new OracleConnectionStringBuilder(fixture.ConnectionString).DataSource;
            var slash = source.IndexOf('/', StringComparison.Ordinal);
            var address = source[..slash];
            var colon = address.LastIndexOf(':');
            return (
                address[..colon],
                int.Parse(address[(colon + 1)..], CultureInfo.InvariantCulture),
                source[(slash + 1)..]
            );
        }
    }

    /// <inheritdoc />
    public override (string Host, int Port) Upstream => (Descriptor.Host, Descriptor.Port);

    /// <inheritdoc />
    /// <remarks>ODP.NET の COMMIT は文の綴りで送られないので、中継で見分けない（C1 はインターセプターで起こす）。</remarks>
    public override Func<ReadOnlyMemory<byte>, bool>? CommitMatcher => null;

    /// <inheritdoc />
    public override string ConnectionString(
        string host,
        int port,
        int? commandTimeout,
        string marker
    ) =>
        new OracleConnectionStringBuilder(fixture.ConnectionString)
        {
            DataSource = string.Create(
                CultureInfo.InvariantCulture,
                $"{host}:{port}/{Descriptor.Service}"
            ),
            Pooling = false,
        }.ConnectionString;

    /// <inheritdoc />
    public override DbConnection CreateConnection(string connectionString) =>
        new OracleConnection(connectionString);

    /// <inheritdoc />
    public override async Task CreateTablesAsync(CancellationToken ct)
    {
        await fixture.ResetSchemaAsync(ct);
        await fixture.ExecuteAsync(
            new OracleDdlGenerator().Build(
                Portable.PortableFixtureDefinition.Build(Portable.PortableDialect.Oracle)
            ),
            ct
        );
    }

    /// <inheritdoc />
    public override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    /// <inheritdoc />
    public override async Task<DbConnection> OpenDirectAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    /// <inheritdoc />
    protected override string Quote(string name) => $"\"{name}\"";

    /// <inheritdoc />
    public override string OwnerInsertSql =>
        "INSERT INTO \"customers\" (\"customer_id\", \"name\") VALUES (1, 'owner')";

    /// <inheritdoc />
    public override async Task CreateWaitTriggerAsync(CancellationToken ct)
    {
        // PL/SQL の本体の ; を保つため、文に分けずに 1 つのコマンドで流す
        await using var connection = await OpenDirectAsync(ct);
        await ExecuteAsync(
            connection,
            "CREATE OR REPLACE TRIGGER \"quicker_probe_wait\" AFTER INSERT ON \"customers\" FOR EACH ROW BEGIN DBMS_SESSION.SLEEP(3); END;",
            ct
        );
    }

    /// <inheritdoc />
    public override async Task<string?> FindWaitingSessionAsync(
        StatementWait wait,
        string marker,
        CancellationToken ct
    )
    {
        await using var connection = new OracleConnection(fixture.SystemConnectionString);
        await connection.OpenAsync(ct);
        // event は待ち終えた後も最後の待ちの名前のまま残るので、いま待っていること（state）も見る
        var waitEvent =
            wait == StatementWait.Lock ? "enq: TX - row lock contention" : "PL/SQL lock timer";
        var session = await ScalarAsync(
            connection,
            $"SELECT sid || ',' || serial# FROM v$session WHERE client_identifier = :marker AND state = 'WAITING' AND event = '{waitEvent}' AND ROWNUM = 1",
            ct,
            marker
        );
        return session as string;
    }

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<string>> FindMarkedSessionsAsync(
        string marker,
        CancellationToken ct
    )
    {
        await using var connection = new OracleConnection(fixture.SystemConnectionString);
        await connection.OpenAsync(ct);
        return await ColumnAsync(
            connection,
            "SELECT sid || ',' || serial# FROM v$session WHERE client_identifier = :marker",
            marker,
            ct
        );
    }

    /// <inheritdoc />
    /// <remarks>
    /// ORA-00031（強制終了の印を付けた・終わるのは後）は、殺す要求が受け付けられた答えなので失敗にしない。ロック待ちのセッションは
    /// IMMEDIATE でもこの答えになることがある。
    /// </remarks>
    public override async Task KillAsync(string session, CancellationToken ct)
    {
        try
        {
            await fixture.ExecuteAsSystemAsync(
                $"ALTER SYSTEM KILL SESSION '{session}' IMMEDIATE",
                ct
            );
        }
        catch (OracleException marked) when (marked.Number == 31) { }
    }
}
