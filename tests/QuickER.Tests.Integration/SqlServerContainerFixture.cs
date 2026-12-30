using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using Testcontainers.MsSql;

namespace QuickER.Tests.Integration;

/// <summary>
/// SQL Server の Testcontainers コンテナをコレクション内で 1 回だけ起動し共有するフィクスチャ
/// </summary>
/// <remarks>
/// <para>
/// <c>mcr.microsoft.com/mssql/server:2022-latest</c> を <see cref="InitializeAsync"/> で起動する。
/// Docker 不在・起動失敗時は例外を握って <see cref="IsAvailable"/> を <c>false</c> にし、
/// <see cref="UnavailableReason"/> に理由を保持する（フィクスチャ自体は失敗させない）。
/// 各統合テストは冒頭で <c>Assert.SkipUnless(fixture.IsAvailable, ...)</c> によりスキップする。
/// </para>
/// <para>
/// テスト間の独立性は、コンテナ（＝サーバー）を使い回しつつ各テストの冒頭で
/// <see cref="ResetSchemaAsync"/>（全 FK 制約を DROP → 全テーブルを DROP）を実行し、
/// クリーンな状態から始めることで確保する。
/// </para>
/// <para>
/// 生成されたQuickER の ORM ランタイムは <c>Microsoft.Data.SqlClient</c> を使うため、
/// このフィクスチャも同ドライバで接続を張る。
/// </para>
/// </remarks>
public sealed class SqlServerContainerFixture : IAsyncLifetime
{
    /// <summary>
    /// SQL Server が使ってよいメモリの上限（MB・環境変数 <c>MSSQL_MEMORY_LIMIT_MB</c>）
    /// </summary>
    /// <remarks>
    /// 付けないと SQL Server は VM のメモリの 80% までを使ってよいことになり、SQL Server のコンテナが 3 つ（主の 2 つと簡易 DSL）
    /// 同時に動く最初の数分に、開発機の WSL2 の VM（上限 10 GB）を取り合う。2048 は SQL Server の Linux 版が起動に要る最小の値。
    /// </remarks>
    private const string MemoryLimitMegabytes = "2048";

    /// <summary>共有する SQL Server コンテナ（Docker 不在時は起動されないため <c>null</c>）</summary>
    private MsSqlContainer? _container;

    /// <summary>コンテナが起動しテストを実行できるかどうか（<c>false</c> ならテストはスキップ）</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>利用不可の場合の理由（Docker 不在・起動失敗時のメッセージ）</summary>
    public string UnavailableReason { get; private set; } = string.Empty;

    /// <summary>コンテナへの ADO.NET 接続文字列（<see cref="IsAvailable"/> が <c>true</c> のときのみ有効）</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>テストが共有する、データベースを作る入口（失敗の件数をコンテナごとに数える。Docker 不在時は <c>null</c>）</summary>
    private SqlServerDatabaseCreation? _databaseCreation;

    /// <summary>コンテナを起動する。Docker 不在・起動失敗は握りつぶし <see cref="IsAvailable"/> を <c>false</c> にする</summary>
    public async ValueTask InitializeAsync()
    {
        if (DockerRequirement.SkipReason(nameof(SqlServerContainerFixture)) is { } skip)
        {
            IsAvailable = false;
            UnavailableReason = skip;
            return;
        }

        try
        {
            _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
                .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", MemoryLimitMegabytes)
                .Build();
            await _container.StartAsync().ConfigureAwait(false);
            // 開発用の自己署名証明書のため、暗号化は要求しつつサーバー証明書を信頼する
            var b = new SqlConnectionStringBuilder(_container.GetConnectionString())
            {
                TrustServerCertificate = true,
            };
            ConnectionString = b.ConnectionString;
            _databaseCreation = NewDatabaseCreation();
            IsAvailable = true;
        }
        catch (Exception ex) when (!DockerRequirement.IsStrict)
        {
            // Docker が無い・デーモンに接続できない等の場合はテストをスキップさせる。
            // 厳格モード（QUICKER_REQUIRE_DOCKER=1＝Docker があるはずの環境）ではフィルタが成立せず
            // そのまま失敗する＝壊れた Docker 構成がスキップ緑に化けない（DockerRequirement を参照）
            IsAvailable = false;
            UnavailableReason =
                $"SQL Server コンテナを起動できませんでした（Docker 不在または起動失敗）: {ex}";
        }
    }

    /// <summary>コンテナを破棄する</summary>
    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>対象データベースの全 FK 制約と全テーブルを DROP し、各テストをクリーンな状態から始める</summary>
    /// <remarks>データベースは使い回し、FK を先に落としてから全テーブルを削除する方式で独立性を確保する。</remarks>
    public async Task ResetSchemaAsync(CancellationToken ct = default)
    {
        // 先に全 FK 制約を落とし、その後で全ユーザーテーブルを削除する（削除順の依存を避ける）
        const string sql = """
            DECLARE @sql NVARCHAR(MAX) = N'';
            SELECT @sql += N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
                + N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';'
            FROM sys.foreign_keys fk
            JOIN sys.tables t ON fk.parent_object_id = t.object_id;
            SELECT @sql += N'DROP TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';'
            FROM sys.tables;
            IF LEN(@sql) > 0 EXEC sp_executesql @sql;
            """;

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>コンテナに対して開いた新しい接続を返す（呼び出し側で破棄する）</summary>
    public async Task<SqlConnection> OpenConnectionAsync(CancellationToken ct = default)
    {
        var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        return conn;
    }

    /// <summary>任意の SQL スクリプトをコンテナ上で実行するヘルパー（DDL のセットアップ用）</summary>
    /// <remarks>GO 区切りは扱わないため、単一バッチとして実行できる DDL を渡すこと。</remarks>
    public async Task ExecuteAsync(string sql, CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>SQL Server のテスト用のデータベースを作る（失敗したら原因の記録を出力へ書き、元の例外を投げ直す）</summary>
    /// <param name="database">データベースの名前</param>
    /// <param name="collation">照合順序（省くとサーバーの既定）</param>
    /// <param name="ct">取り消し</param>
    public Task CreateDatabaseAsync(
        string database,
        string? collation = null,
        CancellationToken ct = default
    ) => _databaseCreation!.CreateAsync(database, collation, files: null, ct);

    /// <summary>データベースがあるか</summary>
    /// <param name="database">データベースの名前</param>
    /// <param name="ct">取り消し</param>
    public async Task<bool> DatabaseExistsAsync(string database, CancellationToken ct = default)
    {
        await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = new SqlCommand("SELECT DB_ID(@name)", conn);
        cmd.Parameters.AddWithValue("@name", database);

        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not (null or DBNull);
    }

    /// <summary>データベースを作る入口を新しく組む（このコンテナの記録の項目つき。失敗の件数は 0 から数える）</summary>
    /// <remarks>入口の自己検査は、テストが共有する入口の件数を使わないよう、これで組んだものを使う。</remarks>
    internal SqlServerDatabaseCreation NewDatabaseCreation() =>
        new(
            ConnectionString,
            [
                Shell(
                    "errorlog: 17053",
                    "grep -a -A 1 'Error: 17053' /var/opt/mssql/log/errorlog | tail -n 20"
                ),
                Shell("errorlog: last 40 lines", "tail -n 40 /var/opt/mssql/log/errorlog"),
                Shell("data folder: free space (KB)", "df -Pk /var/opt/mssql/data"),
                Shell("data folder: free inodes", "df -Pi /var/opt/mssql/data"),
                Shell("data folder: size (KB)", "du -sk /var/opt/mssql/data"),
                Shell("memory", "grep -E 'MemTotal|MemAvailable' /proc/meminfo"),
                Shell("kernel", "uname -r"),
                Scalar("databases", "SELECT COUNT(*) FROM sys.databases"),
                Scalar("version", "SELECT @@VERSION"),
            ]
        );

    /// <summary>コンテナの中でシェルの 1 行を流し、標準出力を返す（標準エラーがあれば後ろに足す）</summary>
    internal async Task<string> ExecuteShellAsync(string command, CancellationToken ct)
    {
        var result = await _container!.ExecAsync(["sh", "-c", command], ct).ConfigureAwait(false);
        return result.Stdout + result.Stderr;
    }

    /// <summary>コンテナの中のシェルの出力を読む項目</summary>
    private SqlServerFailureProbe Shell(string label, string command) =>
        new(label, ct => ExecuteShellAsync(command, ct));

    /// <summary>サーバーへの問い合わせの 1 つの値を読む項目</summary>
    private SqlServerFailureProbe Scalar(string label, string sql) =>
        new(
            label,
            async ct =>
            {
                await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
                await using var cmd = new SqlCommand(sql, conn);
                var value = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        );

    /// <summary>図から SQL Server 方言の DDL を生成してコンテナ上で実行する（テスト定番の 2 行を 1 行にまとめる糖衣）</summary>
    public Task ApplyDdlAsync(ErDiagram diagram, CancellationToken ct = default) =>
        ExecuteAsync(new SqlServerDdlGenerator().Build(diagram), ct);

    /// <summary>コンテナの中の <c>sqlcmd</c> でファイルを流し、出力を返す（断られた文の後も続ける＝<c>-b</c> を付けない）</summary>
    /// <remarks><c>-C</c> は、開発用の自己署名証明書を信頼するため。</remarks>
    public Task<string> RunSqlcmdFileAsync(byte[] file, CancellationToken ct)
    {
        const string Path = "/tmp/quicker-restore.sql";
        var b = new SqlConnectionStringBuilder(ConnectionString);
        return ContainerTools.RunFileAsync(
            _container!,
            file,
            Path,
            [
                "/opt/mssql-tools18/bin/sqlcmd",
                "-C",
                "-S",
                "localhost",
                "-U",
                b.UserID,
                "-P",
                b.Password,
                "-d",
                string.IsNullOrEmpty(b.InitialCatalog) ? "master" : b.InitialCatalog,
                "-I",
                "-i",
                Path,
            ],
            ct
        );
    }

    /// <summary>コンテナの接続文字列を分解して共通接続設定 <see cref="DbConnectionSettings"/> を組み立てる</summary>
    public DbConnectionSettings ToDbConnectionSettings()
    {
        var b = new SqlConnectionStringBuilder(ConnectionString);
        return new DbConnectionSettings
        {
            Host = string.IsNullOrEmpty(b.DataSource) ? "localhost" : b.DataSource,
            Database = string.IsNullOrEmpty(b.InitialCatalog) ? "master" : b.InitialCatalog,
            UserId = b.UserID,
            Password = b.Password,
            AuthMode = DbAuthMode.UsernamePassword,
        };
    }
}

/// <summary>SQL Server 統合テスト用のコレクション定義（コンテナをコレクション内で共有する）</summary>
/// <remarks>
/// SQL Server のテストは、このコレクションと <see cref="SqlServerSecondContainerCollection"/> に分けて、別々のコンテナで並べて流す
/// （分け方は <see cref="SqlServerSecondContainerCollection"/> の remarks）。
/// </remarks>
[CollectionDefinition(Name)]
public sealed class SqlServerContainerCollection : ICollectionFixture<SqlServerContainerFixture>
{
    /// <summary>コレクション名（各統合テストクラスの <c>[Collection]</c> で参照する）</summary>
    public const string Name = "SQL Server Integration";
}

/// <summary>
/// SQL Server 統合テストの 2 つ目のコレクション定義（<see cref="SqlServerContainerCollection"/> と別の SQL Server のコンテナを持つ）
/// </summary>
/// <remarks>
/// <para>
/// xunit は同じコレクションのテストを 1 本ずつ流すので、SQL Server のテストを 1 つのコレクションに置くと、ほかのコンテナの
/// コレクションが終わった後もそれだけが直列で流れ、普段の実行も夜間のジョブも終わりの時刻を決める（2026-11-21 の測定：開発機の
/// Docker の部分で SQL Server だけが 15 分・ほかは 5.5 分で終わる。夜間は SQL Server だけで 49 分）。
/// </para>
/// <para>
/// 中身は内容でなく測った時間で分ける。普段の時間を 2 つで釣り合わせ、夜間に重い 2 つ（実 SQL Server の同期のモデル
/// <c>SyncModelSqlServerRuntimeTests</c> と、HTTP 越しの実 SQL Server の <c>SyncSupportRemoteAdoSqlServerRuntimeTests</c>）を
/// 別々のコレクションに置く。普段に一番重い実 SQL Server の決定的なシナリオの Theory は 2 つのクラスに分け
/// （<c>SyncModelScenarioParts</c>）、片方ずつを置く。このコレクションの中身：<c>SyncModelSqlServerRuntimeTests</c>・
/// <c>SqlServerSyncPlanFuzzTests</c>・<c>SqlServerNameFuzzDdlRoundTripIntegrationTests</c>・
/// <c>ConcurrencyVoRemoteAdoSqlServerRuntimeTests</c>・<c>SyncSupportConfigMatrixRuntimeTests</c>。
/// </para>
/// <para>
/// このコレクションのクラスはどれも、冒頭でスキーマを捨てる（<see cref="SqlServerContainerFixture.ResetSchemaAsync"/>）か自分の
/// データベースを作るので、どちらのコンテナで流しても結果は変わらない。
/// </para>
/// </remarks>
[CollectionDefinition(Name)]
public sealed class SqlServerSecondContainerCollection
    : ICollectionFixture<SqlServerContainerFixture>
{
    /// <summary>コレクション名（受け持つテストクラスの <c>[Collection]</c> で参照する）</summary>
    public const string Name = "SQL Server Integration 2";
}

/// <summary>
/// 簡易 DSL の総当たり・条件の言い換えの総当たり（SQL Server）と、夜間に流れない小さい塊の決定的なシナリオ（実 SQL Server）のコレクション定義
/// （<see cref="SqlServerContainerCollection"/> と別の SQL Server のコンテナを持つ）
/// </summary>
/// <remarks>
/// <para>
/// xunit は同じコレクションのテストを 1 本ずつ流すので、夜間の種の数で長い総当たりを <see cref="SqlServerContainerCollection"/> に置くと、
/// ほかの SQL Server のテストの後ろに直列で並び、夜間のジョブの終わりの時刻を決める。別のコンテナで並べて流す（コンテナが 1 つ増える）。
/// 総当たりは単位ごとにデータベースを作って捨てるので、コンテナの状態をほかのテストと共有する必要はない。
/// </para>
/// <para>
/// 小さい塊の決定的なシナリオ（<c>SyncSupportAdoSqlServerSmallChunkRuntimeTests</c>・普段の CI で約 2 分）も置く。種を使わず夜間の目印を
/// 持たないので夜間のジョブには流れず（夜間のジョブはどれも NightlyEngine=true で絞る）、効くのは普段の CI だけ。普段の
/// ubuntu のジョブの終わりは 2 つの SQL Server のコレクションが決め（2026-11-25 の main の CI：テストの段 11.5 分のうち、このコレクションは
/// 約 6 分で終わった）、このコレクションには空きがある。2 つの SQL Server のコレクションのどちらに置いても、ジョブの終わりを押す。
/// 世界ごとにデータベースを作るので、総当たりと同じくコンテナの状態を共有しない。
/// </para>
/// <para>
/// 条件の言い換えの総当たりの 2 つのクラスは、行の始めに既定のデータベースのスキーマを捨てて（<see cref="SqlServerContainerFixture.ResetSchemaAsync"/>）
/// 表を作り直す。既定のデータベースに表を置くのはこの 2 つだけで、同じコレクションのテストは 1 本ずつ流れるのでぶつからない。
/// </para>
/// </remarks>
[CollectionDefinition(Name)]
public sealed class SqlServerDslFuzzContainerCollection
    : ICollectionFixture<SqlServerContainerFixture>
{
    /// <summary>
    /// コレクション名（<c>NamedQueryDslConditionFuzzSqlServerRuntimeTests</c>・<c>SyncSupportAdoSqlServerSmallChunkRuntimeTests</c>・
    /// <c>ConditionRewriteAdoSqlServerRuntimeTests</c>・<c>ConditionRewriteEfCoreSqlServerRuntimeTests</c> の <c>[Collection]</c> で参照する）
    /// </summary>
    public const string Name = "SQL Server DSL Fuzz";
}
