using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;
using QuickER.Provider;
using Testcontainers.MySql;

namespace QuickER.Tests.Integration;

/// <summary>
/// MySQL の Testcontainers コンテナをコレクション内で 1 回だけ起動し共有するフィクスチャ
/// </summary>
/// <remarks>
/// <para>
/// <c>mysql:8.4</c> を <see cref="InitializeAsync"/> で起動する。Docker 不在・起動失敗時は
/// 例外を握って <see cref="IsAvailable"/> を <c>false</c> にし、<see cref="UnavailableReason"/> に理由を保持する
/// （フィクスチャ自体は失敗させない）。各統合テストは冒頭で
/// <c>Assert.SkipUnless(fixture.IsAvailable, ...)</c> によりスキップする。
/// </para>
/// <para>
/// テスト間の独立性は、コンテナ（＝サーバー）を使い回しつつ各テストの冒頭で
/// <see cref="ResetSchemaAsync"/>（対象データベースの全テーブルを DROP）を実行し、
/// クリーンな状態から始めることで確保する。
/// </para>
/// </remarks>
public sealed class MySqlContainerFixture : IAsyncLifetime
{
    /// <summary>共有する MySQL コンテナ（Docker 不在時は起動されないため <c>null</c>）</summary>
    private MySqlContainer? _container;

    /// <summary>コンテナが起動しテストを実行できるかどうか（<c>false</c> ならテストはスキップ）</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>利用不可の場合の理由（Docker 不在・起動失敗時のメッセージ）</summary>
    public string UnavailableReason { get; private set; } = string.Empty;

    /// <summary>コンテナへの ADO.NET 接続文字列（<see cref="IsAvailable"/> が <c>true</c> のときのみ有効）</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>root で接続する接続文字列（データベース作成・グローバル変数の変更が要るテスト用）</summary>
    /// <remarks>
    /// <para>
    /// Testcontainers が作る通常ユーザーは対象データベースにしか権限が無く
    /// （<c>GRANT ALL ON `test`.*</c> のみ）、<c>CREATE DATABASE</c> も <c>SET GLOBAL</c> も実行できない。
    /// スキーマ修飾名の検証（別データベースを作る）と <c>sql_mode</c> の検証（新しいセッションの既定を
    /// 変える）は root を要する。
    /// </para>
    /// <para>
    /// Testcontainers の MySQL モジュールは <c>MYSQL_ROOT_PASSWORD</c> に通常ユーザーと同じパスワードを
    /// 設定するため、ユーザー名だけを <c>root</c> へ差し替えれば root 接続になる。
    /// </para>
    /// </remarks>
    public string RootConnectionString { get; private set; } = string.Empty;

    /// <summary>コンテナを起動する。Docker 不在・起動失敗は握りつぶし <see cref="IsAvailable"/> を <c>false</c> にする</summary>
    public async ValueTask InitializeAsync()
    {
        if (DockerRequirement.SkipReason(nameof(MySqlContainerFixture)) is { } skip)
        {
            IsAvailable = false;
            UnavailableReason = skip;
            return;
        }

        try
        {
            _container = new MySqlBuilder("mysql:8.4").Build();
            await _container.StartAsync().ConfigureAwait(false);
            // @fk 等のユーザー変数を使う動的 SQL のため AllowUserVariables を付与する
            var baseCs = _container.GetConnectionString();
            var b = new MySqlConnectionStringBuilder(baseCs) { AllowUserVariables = true };
            ConnectionString = b.ConnectionString;
            RootConnectionString = new MySqlConnectionStringBuilder(ConnectionString)
            {
                UserID = "root",
            }.ConnectionString;
            IsAvailable = true;
        }
        catch (Exception ex) when (!DockerRequirement.IsStrict)
        {
            // Docker が無い・デーモンに接続できない等の場合はテストをスキップさせる。
            // 厳格モード（QUICKER_REQUIRE_DOCKER=1＝Docker があるはずの環境）ではフィルタが成立せず
            // そのまま失敗する＝壊れた Docker 構成がスキップ緑に化けない（DockerRequirement を参照）
            IsAvailable = false;
            UnavailableReason =
                $"MySQL コンテナを起動できませんでした（Docker 不在または起動失敗）: {ex}";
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

    /// <summary>対象データベースの全テーブルを DROP し、各テストをクリーンな状態から始める</summary>
    /// <remarks>データベースは使い回し、外部キー制約を一時無効化して全テーブルを削除する方式で独立性を確保する。</remarks>
    public async Task ResetSchemaAsync(CancellationToken ct = default)
    {
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);

        // 現在の DB の全テーブル名を取得する
        var tables = new List<string>();
        await using (
            var cmd = new MySqlCommand(
                "SELECT TABLE_NAME FROM information_schema.TABLES "
                    + "WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE';",
                conn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                tables.Add(reader.GetString(0));
            }
        }

        if (tables.Count == 0)
        {
            return;
        }

        // FK 制約を無視して全テーブルを DROP する
        var dropList = string.Join(", ", tables.Select(t => $"`{t.Replace("`", "``")}`"));
        await using var drop = new MySqlCommand(
            $"SET FOREIGN_KEY_CHECKS = 0; DROP TABLE IF EXISTS {dropList}; SET FOREIGN_KEY_CHECKS = 1;",
            conn
        );
        await drop.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 対象データベースを「<paramref name="ddl"/> を流した直後と同じ表で、行が 1 つも無い」状態にする。前のテストが同じ DDL で作った表が残っていれば
    /// 行を消すだけで済ませ、そうでなければ <see cref="ResetSchemaAsync"/> の後に DDL を流す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 同じ図の DDL を行ごとに流し直すテスト（翻訳パリティの EF Core 版の行）は、表の DROP と CREATE が 1 行ごとの時間の多くを占める。
    /// DDL を流した後に目印の表 <c>quicker_test_ddl_marker</c> へ DDL のハッシュを書き、次の呼び出しで目印の表があってハッシュが同じなら、
    /// 表はその DDL のまま残っているとみなして行だけを消す（外部キーの検査を切って全部の表を DELETE）。
    /// </para>
    /// <para>
    /// ほかのテストの <see cref="ResetSchemaAsync"/> は目印の表ごと全部の表を消すので、その後の呼び出しは作り直しに戻る。
    /// 使い回す表に DDL の外の変更（列・制約の追加）を加えるテストからは呼ばない（目印はその変更を見ない）。
    /// 図の表は採番列を持たない前提で、DELETE は採番の値を戻さない。
    /// </para>
    /// </remarks>
    /// <param name="ddl">流す DDL（同じ文字列なら同じ表とみなす）</param>
    /// <param name="ct">取り消しのトークン</param>
    public async Task ResetToDdlAsync(string ddl, CancellationToken ct = default)
    {
        const string marker = "quicker_test_ddl_marker";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ddl)));

        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);

        var tables = new List<string>();
        await using (
            var cmd = new MySqlCommand(
                "SELECT TABLE_NAME FROM information_schema.TABLES "
                    + "WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE';",
                conn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                tables.Add(reader.GetString(0));
            }
        }

        if (tables.Contains(marker, StringComparer.Ordinal))
        {
            await using var read = new MySqlCommand($"SELECT hash FROM `{marker}`;", conn);

            if (
                await read.ExecuteScalarAsync(ct).ConfigureAwait(false) is string stored
                && stored == hash
            )
            {
                var deletes = string.Concat(
                    tables
                        .Where(t => t != marker)
                        .Select(t => $"DELETE FROM `{t.Replace("`", "``")}`; ")
                );
                await using var clear = new MySqlCommand(
                    $"SET FOREIGN_KEY_CHECKS = 0; {deletes}SET FOREIGN_KEY_CHECKS = 1;",
                    conn
                );
                await clear.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                return;
            }
        }

        await ResetSchemaAsync(ct).ConfigureAwait(false);
        await ExecuteAsync(ddl, ct).ConfigureAwait(false);
        await ExecuteAsync(
                $"CREATE TABLE `{marker}` (hash CHAR(64) NOT NULL); INSERT INTO `{marker}` VALUES ('{hash}');",
                ct
            )
            .ConfigureAwait(false);
    }

    /// <summary>コンテナに対して開いた新しい接続を返す（呼び出し側で破棄する）</summary>
    public async Task<MySqlConnection> OpenConnectionAsync(CancellationToken ct = default)
    {
        var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        return conn;
    }

    /// <summary>任意の SQL スクリプトをコンテナ上で実行するヘルパー（DDL のセットアップ用）</summary>
    public async Task ExecuteAsync(string sql, CancellationToken ct = default)
    {
        await using var conn = new MySqlConnection(ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = new MySqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>root 権限で任意の SQL を実行するヘルパー</summary>
    /// <remarks>
    /// <see cref="RootConnectionString"/> を参照。<c>CREATE DATABASE</c> / <c>SET GLOBAL</c> など、
    /// 通常ユーザーの権限では実行できないセットアップにだけ使う。
    /// </remarks>
    public async Task ExecuteAsRootAsync(string sql, CancellationToken ct = default)
    {
        await using var conn = new MySqlConnection(RootConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = new MySqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>コンテナの中の <c>mysql</c> でファイルを流し、出力を返す（断られた文の後も続ける <c>--force</c> は、<c>-e</c> の後ろでだけ効く）</summary>
    public Task<string> RunMySqlFileAsync(byte[] file, CancellationToken ct)
    {
        const string Path = "/tmp/quicker-restore.sql";
        var b = new MySqlConnectionStringBuilder(ConnectionString);
        return ContainerTools.RunFileAsync(
            _container!,
            file,
            Path,
            [
                "mysql",
                "--default-character-set=utf8mb4",
                $"--user={b.UserID}",
                $"--password={b.Password}",
                "-e",
                $"source {Path}",
                "--force",
                b.Database,
            ],
            ct
        );
    }

    /// <summary>コンテナの接続文字列を分解して共通接続設定 <see cref="DbConnectionSettings"/> を組み立てる</summary>
    /// <remarks>接続文字列ファクトリの実接続検証（D）で用いる。</remarks>
    public DbConnectionSettings ToDbConnectionSettings()
    {
        var b = new MySqlConnectionStringBuilder(ConnectionString);
        return new DbConnectionSettings
        {
            Host = string.IsNullOrEmpty(b.Server) ? "localhost" : b.Server,
            Port = b.Port == 0 ? null : (int)b.Port,
            Database = b.Database,
            UserId = b.UserID,
            Password = b.Password,
            AuthMode = DbAuthMode.UsernamePassword,
        };
    }
}

/// <summary>MySQL 統合テスト用のコレクション定義（コンテナをコレクション内で共有する）</summary>
[CollectionDefinition(Name)]
public sealed class MySqlContainerCollection : ICollectionFixture<MySqlContainerFixture>
{
    /// <summary>コレクション名（各統合テストクラスの <c>[Collection]</c> で参照する）</summary>
    public const string Name = "MySQL Integration";
}
