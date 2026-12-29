using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>SQLite のテーブル定義を取得し <see cref="Entity"/> / <see cref="Relationship"/> へ変換するインポーター</summary>
/// <remarks>
/// <para>
/// <c>sqlite_master</c> で通常テーブルを列挙し、各テーブルの <c>PRAGMA table_xinfo</c> /
/// <c>PRAGMA foreign_key_list</c> / <c>PRAGMA index_list</c> ＋ <c>PRAGMA index_info</c> で
/// 列・主キー・外部キー・一意制約を取得する。<c>sqlite_sequence</c> / <c>sqlite_stat*</c> 等の
/// 内部テーブルや <c>sqlite_</c> で始まるシステムテーブルは除外する。双方向同期の補助の表
/// （<see cref="SyncAuxiliaryNames"/> の前置きで始まる表）も告知せずに除外する（補助のトリガーは補助オブジェクトとして取り込む）。
/// PRAGMA の括弧内は <see cref="SqliteIdentifier.QuoteSimple"/> でクォートする
/// （取込範囲は単一 DB なので、名前に含まれるドットはスキーマ修飾ではない）。
/// </para>
/// <para>
/// ビュー・仮想テーブル（FTS5 / R*Tree 等）・付属表（シャドウテーブル）は対象外。<c>sqlite_master</c> の
/// <c>type</c> 列だけでは仮想テーブル本体も付属表も通常テーブルと同じ <c>'table'</c> として現れるため、
/// <c>PRAGMA table_list</c>（SQLite 3.37 以降・本リポジトリの同梱 SQLitePCLRaw.bundle_e_sqlite3 3.0.5 が
/// 満たす。実測 sqlite_version() = 3.53.4）が返す種別（<c>'table'</c> / <c>'view'</c> / <c>'shadow'</c> /
/// <c>'virtual'</c>）で判別し、<c>'virtual'</c> は取込から除外して警告を積み、<c>'shadow'</c> は無言で除外する。
/// </para>
/// <para>
/// 宣言型（例: <c>NVARCHAR(50)</c>）は verbatim に保持されるため、そのままモデルの
/// <see cref="Column.DataType"/> に格納する（<see cref="SqliteTypeCatalog"/> が読み戻せる）。
/// 参照先列集合が主キーまたは一意制約と一致する場合は 1 対 1、それ以外は 1 対多と判定する（共有部品に委譲）。
/// </para>
/// <para>
/// 意味モデルへそのまま写せないものは警告で告げる: 生成列は式を持ち帰れず
/// （<see cref="Column.IsComputed"/> だけを立てる）、参照先テーブルが実在しない外部キーはリレーションにできず、
/// rowid 表で NULL を許していた主キー列は NOT NULL へ補正する。
/// </para>
/// </remarks>
public class SqliteSchemaImporter : ISchemaImporter
{
    /// <summary>接続文字列で接続を開きスキーマを取得する（<see cref="ISchemaImporter"/> 実装・CLI scaffold 用）</summary>
    /// <remarks>
    /// 接続はプールしない（接続文字列の <c>Pooling</c> の指定は <c>False</c> で上書きする）。取込の直後に利用者が
    /// ファイルを移動・削除できるように、閉じたときにファイルも閉じる（<see cref="SqliteFileConnections"/>）。
    /// 接続文字列は接続プロファイルの SQLite のパスから組まれ、利用者がプールを選ぶ画面は無い。
    /// </remarks>
    public async Task<SchemaImportResult> ImportAsync(
        string connectionString,
        string? tableSchema,
        int commandTimeoutSeconds,
        CancellationToken cancellationToken = default
    )
    {
        await using var conn = SqliteFileConnections.Create(connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ImportAsync(conn, cancellationToken, commandTimeoutSeconds)
            .ConfigureAwait(false);
    }

    /// <summary>既に開かれた接続でスキーマを取得する（テストや接続再利用向け）</summary>
    /// <remarks>テーブル→カラム／主キー→一意制約→外部キーの順に段階的に補完していく。</remarks>
    /// <param name="conn">既に開かれた接続</param>
    /// <param name="ct">キャンセルトークン</param>
    /// <param name="commandTimeoutSeconds">
    /// カタログ照会 1 本ごとの実行タイムアウト（秒）。既定値付きで <paramref name="ct"/> の後ろに置くのは、
    /// 既存の位置指定呼び出し（統合テストの <c>ImportAsync(conn, ct)</c>）を壊さないため
    /// </param>
    public async Task<SchemaImportResult> ImportAsync(
        SqliteConnection conn,
        CancellationToken ct = default,
        int commandTimeoutSeconds = DbCommands.DefaultTimeoutSeconds
    )
    {
        var (
            tables,
            tableCreateSql,
            withoutRowidByTable,
            strictTables,
            tableWarnings,
            excludedNames,
            replayTableSql
        ) = await LoadTablesAsync(conn, commandTimeoutSeconds, ct).ConfigureAwait(false);

        // 各テーブルの列・主キーは PRAGMA table_xinfo でまとめて取得する
        var defaults = new List<SchemaColumnDefault>();

        foreach (var entry in tables.Values)
        {
            var isWithoutRowid =
                withoutRowidByTable.TryGetValue(entry.Key, out var withoutRowid) && withoutRowid;

            await LoadColumnsAndPrimaryKeyAsync(
                    conn,
                    entry,
                    tableWarnings,
                    defaults,
                    isWithoutRowid,
                    commandTimeoutSeconds,
                    ct
                )
                .ConfigureAwait(false);

            // AUTOINCREMENT は CREATE 文にしか現れない（再構築の喪失の警告と同じ検出で見る）。
            // 付けられるのは rowid 別名の主キー列だけ（rowid 別名そのものは型の文字列で保たれるので告げない）
            if (
                tableCreateSql.TryGetValue(entry.Key, out var createSql)
                && TableRebuildAttributeDetector.Detect(createSql).Contains("AUTOINCREMENT")
                && entry.Entity.GetPrimaryKeyColumnsInOrder() is [var autoIncrementColumn]
            )
            {
                tableWarnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.AutoIncrementLost,
                        entry.Entity.TableName,
                        autoIncrementColumn.Name,
                        "AUTOINCREMENT"
                    )
                );
            }
        }

        // 一意制約は FK の 1 対 1 判定の材料になるため、外部キーより先にモデルへ載せる
        await LoadUniqueConstraintsAsync(conn, tables, commandTimeoutSeconds, ct)
            .ConfigureAwait(false);
        var rels = await LoadForeignKeysAsync(
                conn,
                tables,
                excludedNames,
                tableWarnings,
                commandTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);
        // データベースにだけある物は、同期のために読むものから集める（問い合わせを足さない）
        var databaseObjects = new DatabaseObjectCollector(tables);
        databaseObjects.AddDefaults(defaults);
        var aux = await LoadAuxiliaryObjectsAsync(
                conn,
                tables,
                databaseObjects,
                commandTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);
        // 計画の段の判定の写しへ置く表（素のメモリの DB に原文で置けない表は、名前だけの表の列名も読む）
        var replayTables = SqliteReplay.Prepare(conn, replayTableSql, commandTimeoutSeconds);
        var (liveDependentCheck, indexSql) = await LoadLiveDependentCheckAsync(
                conn,
                replayTables,
                tableWarnings,
                commandTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);

        // 次の 2 つの判定が共有する、索引（主キー・一意制約の自動の索引を含む）のキーと照合順序
        var indexKeys = SqliteIndexKeys.Load(conn, commandTimeoutSeconds);
        AddIndexes(databaseObjects, indexKeys);

        // 作り直しを QuickER の接続では必ず止める物（DB の外で登録した照合順序・関数を使う索引・制約・仮想の生成列）
        var rebuildBlockers = SqliteRebuildBlockers.Collect(
            conn,
            indexKeys,
            replayTables,
            indexSql,
            [.. tables.Values.Select(entry => entry.Key)],
            commandTimeoutSeconds
        );

        // 実行器の接続では外部キーの検査が断られる親のキー（使えるキーの無い列の組）
        var uncheckableParentKeys = SqliteRebuildBlockers.CollectUncheckableParentKeys(
            conn,
            indexKeys,
            [.. tables.Values.Select(entry => entry.Key)]
        );

        // DDL へ出せない型表記は、後で DDL / 同期を叩いた瞬間に図全体を止める。取込完了時に名指しする
        var warnings = tableWarnings
            .Concat(
                SchemaImportWarnings.DetectUnemittableColumnTypes(
                    tables.Values.Select(entry => entry.Entity),
                    SqliteProvider.ProviderName
                )
            )
            // 前後に空白のある DB の名前は、図では空白を除いた名前になる。取込完了時に名指しする
            .Concat(SchemaImportWarnings.DetectTrimmedNames(tables.Values))
            .ToList();

        return new SchemaImportResult
        {
            Entities = tables.Values.Select(t => t.Entity).ToList(),
            Relationships = rels,
            AuxiliaryObjects = aux,
            TableCreateSql = tableCreateSql,
            Warnings = warnings,
            ColumnDefaults = defaults,
            LiveDependentCheck = liveDependentCheck,
            RebuildBlockers = rebuildBlockers,
            UncheckableParentKeys = uncheckableParentKeys,
            PrimaryKeyNames = [],
            DatabaseObjects = databaseObjects.Build(),
            AutoIncrementColumns = [],
            ColumnTypeRestrictions = strictTables
                .Select(table => (ITableColumnTypeRestriction)new SqliteStrictTable(table))
                .ToList(),
        };
    }

    // ---------------- 内部実装 ----------------

    /// <summary>通常テーブル一覧を取得するクエリ</summary>
    /// <remarks>
    /// type='table' の実テーブルのみを対象とし、SQLite 内部テーブル（<c>sqlite_</c> 接頭辞）を除外する。
    /// ビューは <c>type='view'</c> のため元から対象外だが、仮想テーブル本体・付属表（シャドウテーブル）は
    /// ここでは <c>type='table'</c> として一緒に取れてしまう（区別は <see cref="LoadTablesAsync"/> が
    /// <c>PRAGMA table_list</c> 種別で行う）。
    /// </remarks>
    private const string TablesSql =
        @"
SELECT name, sql
FROM sqlite_master
WHERE type = 'table' AND name NOT LIKE 'sqlite\_%' ESCAPE '\'
ORDER BY name;";

    /// <summary>テーブル一覧を読み込み、テーブル名をキーとするエントリ辞書と CREATE 文全文を構築する</summary>
    /// <remarks>
    /// <c>CREATE TABLE</c> 文の原文（<c>sqlite_master.sql</c>）も同時に持ち帰る。意味モデルには載らない
    /// 属性（列の属性・制約の句・テーブルオプション。一覧は <see cref="TableRebuildAttributeDetector"/>）が
    /// テーブル再構築で失われることを、同期の実行前に警告するための材料になる。
    /// <para>
    /// <c>sqlite_master</c> 上では仮想テーブル本体・付属表（シャドウテーブル）も通常テーブルと同じ
    /// <c>type='table'</c> で現れるため、先に取得した <see cref="LoadTableTypesAsync"/> の
    /// <c>PRAGMA table_list</c> 種別で除外する。仮想テーブル本体は
    /// <see cref="SchemaImportWarningKind.VirtualTableExcluded"/> で名指しし、付属表は無言で除外する
    /// （付属表ごとの警告は本体の警告 1 件に代表させる）。
    /// </para>
    /// <para>
    /// SQLite が名前の大文字小文字を畳むのは ASCII だけなので、<c>Äpfel</c> と <c>äpfel</c> は別の表として共存できる。
    /// テーブル辞書は 5 方言共通の大文字小文字非依存（Unicode 全体を畳む）なので、黙って上書きすると片方が消え、
    /// 消えた側を参照する外部キーまで残った側へ結ばれる。他の 4 方言と同じく、後着（<c>name</c> の BINARY 昇順で後ろ）を
    /// 取り込まず <see cref="SchemaImportWarningKind.TableNameCollision"/> で告げる。
    /// </para>
    /// </remarks>
    private static async Task<(
        Dictionary<string, SchemaTableEntry> Tables,
        Dictionary<string, string> CreateSql,
        Dictionary<string, bool> WithoutRowidByTable,
        List<string> StrictTables,
        List<SchemaImportWarning> Warnings,
        List<string> ExcludedNames,
        List<(string Name, string? Sql)> ReplayTableSql
    )> LoadTablesAsync(SqliteConnection conn, int commandTimeoutSeconds, CancellationToken ct)
    {
        var tableTypes = await LoadTableTypesAsync(conn, commandTimeoutSeconds, ct)
            .ConfigureAwait(false);

        var dict = new Dictionary<string, SchemaTableEntry>(SchemaTableEntry.KeyComparer);
        var createSql = new Dictionary<string, string>(SchemaNames.Comparer);
        var withoutRowidByTable = new Dictionary<string, bool>(StringComparer.Ordinal);

        // 取り込んだ表のうち STRICT の表（足す列の型を限る＝計画が断られる型の列の追加を外す）。取り込まない表は同期が触れないので入れない
        var strictTables = new List<string>();
        var warnings = new List<SchemaImportWarning>();

        // 取り込まない表・ビューの名前（外部キーの参照先が「DB にあるが外した表」かを見分けるため）
        var excludedNames = new List<string>();

        // ビュー・トリガーの判定（SqliteLiveDependentCheck）がメモリの DB へ写す表の原文。取り込まない表（仮想表・ドットを含む表・名前の衝突で
        // 捨てた表・双方向同期の補助の表）もビュー・トリガーが参照しうるので入れ、仮想表の付属表だけは入れない（仮想表の作成で自動でできる）
        // 1 つの CREATE 文でない原文（SqliteSchemaText）は流さないので null（名前だけの表で置く）
        var replayTableSql = new List<(string Name, string? Sql)>();
        await using var cmd = DbCommands.Create(conn, TablesSql, commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var name = reader.GetString(0);
            var hasTableListEntry = tableTypes.TryGetValue(name, out var tableListEntry);
            var sql = reader.IsDBNull(1)
                ? null
                : AcceptStatement("table", name, name, reader.GetString(1), warnings);

            if (
                !reader.IsDBNull(1)
                && !(
                    hasTableListEntry
                    && string.Equals(
                        tableListEntry.Type,
                        "shadow",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            )
            {
                replayTableSql.Add((name, sql));
            }

            if (hasTableListEntry)
            {
                if (
                    string.Equals(
                        tableListEntry.Type,
                        "virtual",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    warnings.Add(
                        new SchemaImportWarning(SchemaImportWarningKind.VirtualTableExcluded, name)
                    );
                    excludedNames.Add(name);
                    continue;
                }

                if (
                    string.Equals(tableListEntry.Type, "shadow", StringComparison.OrdinalIgnoreCase)
                )
                {
                    // 付属表は本体の VirtualTableExcluded 警告 1 件が代表するため無言で除外する
                    excludedNames.Add(name);
                    continue;
                }
            }

            // 双方向同期の補助の表（quicker_sync_ で始まる表）は、システム表と同じく告知せずに外す。
            // 原文は上で写しへ入れてある（補助の表へ書くトリガーの判定に表が要る）。補助のトリガーは外さない
            if (SyncAuxiliaryNames.IsAuxiliary(name))
            {
                excludedNames.Add(name);
                continue;
            }

            // 名前に . を含むテーブルは、図に入れる名前が添付データベースのテーブルとして読まれるので取り込まない
            // （衝突の判定より先に見る。外した表の一覧へ入れるので、参照する外部キーは外した表への外部キーとして名指しされる）
            if (SchemaImportTableNames.ExcludeIfNotRoundTrip(name, null, name, warnings))
            {
                excludedNames.Add(name);
                continue;
            }

            if (dict.TryGetValue(name, out var existing))
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.TableNameCollision,
                        name,
                        name,
                        existing.Entity.TableName
                    )
                );

                // 捨てた双子も外した表の一覧へ入れる（参照する外部キーを、SQLite の名前の規則で外した表への外部キーとして名指しする）
                excludedNames.Add(name);
                continue;
            }

            var entry = new SchemaTableEntry
            {
                Key = name,
                Entity = new Entity { TableName = name, Columns = new List<Column>() },
            };

            dict[entry.Key] = entry;
            withoutRowidByTable[entry.Key] = hasTableListEntry && tableListEntry.WithoutRowid;

            if (hasTableListEntry && tableListEntry.Strict)
            {
                strictTables.Add(entry.Key);
            }

            if (sql is not null)
            {
                createSql[name] = sql;
            }
        }

        // ビューは sqlite_master の type='table' に現れないので、table_list の種別から名指しする
        foreach (
            var view in tableTypes
                .Where(pair =>
                    string.Equals(pair.Value.Type, "view", StringComparison.OrdinalIgnoreCase)
                )
                .Select(pair => pair.Key)
                .Order(StringComparer.Ordinal)
        )
        {
            warnings.Add(new SchemaImportWarning(SchemaImportWarningKind.ViewExcluded, view));
            excludedNames.Add(view);
        }

        return (
            dict,
            createSql,
            withoutRowidByTable,
            strictTables,
            warnings,
            excludedNames,
            replayTableSql
        );
    }

    /// <summary>
    /// <c>sqlite_master</c> から読んだ原文が 1 つの <c>CREATE</c> 文ならそのまま返し、そうでなければ流さずに
    /// <see cref="SchemaImportWarningKind.SchemaStatementNotSingle"/> を積んで <c>null</c> を返す（判定は <see cref="SqliteSchemaText"/>）
    /// </summary>
    /// <param name="type">物の種類（<c>sqlite_master</c> の <c>type</c>＝table・index・trigger・view）</param>
    /// <param name="name">物の名前</param>
    /// <param name="table">物の表（<c>tbl_name</c>。表とビューは自分の名前）</param>
    /// <param name="sql">原文</param>
    /// <param name="warnings">取込警告を積む先</param>
    private static string? AcceptStatement(
        string type,
        string name,
        string table,
        string sql,
        List<SchemaImportWarning> warnings
    )
    {
        if (SqliteSchemaText.IsSingleCreateStatement(sql))
        {
            return sql;
        }

        warnings.Add(
            new SchemaImportWarning(
                SchemaImportWarningKind.SchemaStatementNotSingle,
                table,
                name,
                type
            )
        );
        return null;
    }

    /// <summary>ビュー・トリガー・索引の原文を読むクエリ（作られた順。自動の索引は sql が無いので入らない）</summary>
    private const string DependentObjectsSql =
        @"
SELECT type, name, tbl_name, sql
FROM sqlite_master
WHERE type IN ('view', 'trigger', 'index') AND sql IS NOT NULL
ORDER BY rowid;";

    /// <summary>
    /// ビューかトリガーがあれば、表・索引・ビュー・トリガーの原文から、ビューが同期後の表の形でも読めるか・トリガーが発火できるかを試す
    /// 入口を作る（どちらも無ければ <c>null</c>）
    /// </summary>
    /// <remarks>
    /// 取込はビューもトリガーも図に入れない（<see cref="SchemaImportWarningKind.ViewExcluded"/>・トリガーは表の補助オブジェクト）。同期の計画が
    /// ビューを読めなくする変更・トリガーを壊す変更を外せるよう、図の外の情報として <see cref="SchemaImportResult.LiveDependentCheck"/> で持ち帰る（判定は <see cref="SqliteLiveDependentCheck"/>）。
    /// 読んだ索引は、作り直しを止める物の判定（<see cref="SqliteRebuildBlockers"/>）にも渡す。
    /// </remarks>
    private static async Task<(
        ILiveDependentCheck? Check,
        List<SqliteIndexSql> Indexes
    )> LoadLiveDependentCheckAsync(
        SqliteConnection conn,
        List<SqliteReplayTable> replayTables,
        List<SchemaImportWarning> warnings,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var viewSql = new List<string>();
        var triggers = new List<SqliteTrigger>();
        var indexSql = new List<SqliteIndexSql>();

        await using (var cmd = DbCommands.Create(conn, DependentObjectsSql, commandTimeoutSeconds))
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var type = reader.GetString(0);
                var sql = AcceptStatement(
                    type,
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    warnings
                );

                // 1 つの CREATE 文でない原文は、写しの DB に置かない（警告は上で積んだ）
                if (sql is null)
                {
                    continue;
                }

                switch (type)
                {
                    case "view":
                        viewSql.Add(sql);
                        break;
                    case "trigger":
                        triggers.Add(
                            new SqliteTrigger(reader.GetString(1), reader.GetString(2), sql)
                        );
                        break;
                    default:
                        indexSql.Add(
                            new SqliteIndexSql(reader.GetString(1), reader.GetString(2), sql)
                        );
                        break;
                }
            }
        }

        return (
            viewSql.Count == 0 && triggers.Count == 0 && indexSql.Count == 0
                ? null
                : new SqliteLiveDependentCheck(replayTables, indexSql, viewSql, triggers),
            indexSql
        );
    }

    /// <summary>
    /// <c>PRAGMA table_list</c> から main スキーマの名前→(種別, WITHOUT ROWID か) の対応を読み込む
    /// </summary>
    /// <remarks>
    /// <c>schema</c> 列は main / temp の 2 系統を返すため main に限定する（一時テーブルは取込対象外）。
    /// <c>wr</c> 列（WITHOUT ROWID か）は SQLite 3.37 以降の追加列（本リポジトリ同梱の
    /// SQLitePCLRaw.bundle_e_sqlite3 3.0.5 は満たす。実測 sqlite_version() = 3.53.4）。
    /// 列の並び順（<c>schema, name, type, ncol, wr, strict</c>）はバージョン間で変わり得るため、
    /// 位置でなく列名（<see cref="System.Data.Common.DbDataReader.GetOrdinal(string)"/>）で引く。
    /// </remarks>
    private static async Task<Dictionary<string, SqliteTableListEntry>> LoadTableTypesAsync(
        SqliteConnection conn,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        // 名前は sqlite_master と同じ実体名で返る。大文字小文字だけ違う 2 つの表の種別を混ぜないよう序数で引く
        var result = new Dictionary<string, SqliteTableListEntry>(StringComparer.Ordinal);
        await using var cmd = DbCommands.Create(conn, "PRAGMA table_list;", commandTimeoutSeconds);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        var schemaOrdinal = reader.GetOrdinal("schema");
        var nameOrdinal = reader.GetOrdinal("name");
        var typeOrdinal = reader.GetOrdinal("type");
        var withoutRowidOrdinal = reader.GetOrdinal("wr");
        var strictOrdinal = reader.GetOrdinal("strict");

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var schema = reader.GetString(schemaOrdinal);

            if (!string.Equals(schema, "main", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = reader.GetString(nameOrdinal);
            var type = reader.GetString(typeOrdinal);
            var withoutRowid = reader.GetInt64(withoutRowidOrdinal) != 0;
            var strict = reader.GetInt64(strictOrdinal) != 0;
            result[name] = new SqliteTableListEntry(type, withoutRowid, strict);
        }

        return result;
    }

    /// <summary><c>PRAGMA table_list</c> の 1 行分（種別・WITHOUT ROWID か・STRICT か）</summary>
    private readonly record struct SqliteTableListEntry(
        string Type,
        bool WithoutRowid,
        bool Strict
    );

    /// <summary>1 テーブルの列定義と主キーを PRAGMA table_xinfo から読み込む</summary>
    /// <remarks>
    /// <para>
    /// table_xinfo の列は cid / name / type（宣言型）/ notnull / dflt_value /
    /// pk（PK なら構成順の 1 始まり）/ hidden。
    /// 宣言型はそのまま <see cref="Column.DataType"/> へ保持する（SQLite は verbatim に保存するため）。
    /// 行は cid（列定義順）で返るため、主キーの構成順は pk 値の昇順へ並べ替えてから記録する。
    /// </para>
    /// <para>
    /// <c>table_info</c> ではなく <c>table_xinfo</c> を使うのは、前者が<b>生成列を 1 行も返さない</b>ため
    /// （実測で確認）。生成列は hidden = 2（VIRTUAL）/ 3（STORED）として xinfo にだけ現れ、
    /// <see cref="Column.IsComputed"/> を立てて取り込む。hidden = 1 は仮想テーブルの隠し列で、
    /// 仮想テーブル自体を取り込まない（<see cref="SchemaImportWarningKind.VirtualTableExcluded"/>）以上
    /// 通常は現れないが、通常テーブルの列でない以上ここでも取り込まない。
    /// </para>
    /// <para>
    /// 生成列の式は PRAGMA からは取れない（<c>dflt_value</c> は NULL）ため、警告の
    /// <c>Detail</c> は空になる。
    /// </para>
    /// <para>
    /// 主キー列は取込時に無条件で NOT NULL へ補正する（従来どおり）。告げるのは
    /// <b>実際に補正した列だけ</b>＝<paramref name="isWithoutRowid"/> が false（rowid 表）かつ主キーが
    /// rowid 別名でなく（<see cref="IsIntegerRowidAlias"/>）、<b>その列が元々 NULL を許していた</b>
    /// （<c>table_xinfo</c> の <c>notnull</c> が 0）ときに
    /// <see cref="SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted"/> を出す。
    /// テーブルの形だけで判定すると、他の DB から移した <c>PRIMARY KEY (a, b)</c> ＋ 各列 <c>NOT NULL</c> の
    /// ごく普通のスキーマで毎回鳴り、「補正した列を名指しする」という警告の意味が失われる。
    /// </para>
    /// </remarks>
    private static async Task LoadColumnsAndPrimaryKeyAsync(
        SqliteConnection conn,
        SchemaTableEntry entry,
        List<SchemaImportWarning> warnings,
        List<SchemaColumnDefault> defaults,
        bool isWithoutRowid,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        await using var cmd = DbCommands.Create(
            conn,
            $"PRAGMA table_xinfo({SqliteIdentifier.QuoteSimple(entry.Key)});",
            commandTimeoutSeconds
        );
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        // 主キー構成列を (pk 値, 列, 宣言どおりの NOT NULL) で集め、読み終えてから構成順に並べ替える。
        // 宣言どおりの NOT NULL を持ち回るのは、補正の告知を「実際に NULL 許容から変えた列」だけに絞るため
        // （補正後の Column.IsNullable は常に false なので、列からは元の宣言を復元できない）
        var primaryKeyColumns = new List<(long Ordinal, Column Column, bool DeclaredNotNull)>();

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var colName = reader.GetString(1);

            // 同じテーブルに同じ名前（SchemaNames の規則）の列があれば、後着は取り込まずに告げる
            if (!entry.TryBeginColumn(colName, warnings))
            {
                continue;
            }
            var declaredType = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
            var notNull = reader.GetInt64(3) != 0;
            var pkOrdinal = reader.GetInt64(5);
            var hidden = reader.GetInt64(6);

            // hidden = 1 は仮想テーブルの隠し列＝通常テーブルの列ではないため取り込まない
            if (hidden == 1)
            {
                continue;
            }

            // hidden = 2（VIRTUAL）/ 3（STORED）は生成列
            var isComputed = hidden is 2 or 3;

            // 宣言型が空（型なし宣言）の列は BLOB アフィニティでどの型の値も入るが、図は型の無い列を表せないので
            // BLOB として取り込み、そのことを名指しする（生成コードは byte[] で読むので、BLOB 以外の値の行は読めない）
            var isUndeclaredType = string.IsNullOrWhiteSpace(declaredType);

            var col = new Column
            {
                Name = colName,
                DataType = isUndeclaredType ? UndeclaredColumnDataType : declaredType,
                IsPrimaryKey = pkOrdinal > 0,
                // PK 列は NULL 非許容へ補正する
                IsNullable = pkOrdinal > 0 ? false : !notNull,
                IsComputed = isComputed,
            };

            if (isUndeclaredType)
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.UndeclaredColumnType,
                        entry.Entity.TableName,
                        col.Name,
                        UndeclaredColumnDataType
                    )
                );
            }

            if (isComputed)
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.ComputedColumnExpressionLost,
                        entry.Entity.TableName,
                        colName
                    )
                );
            }
            else if (
                !reader.IsDBNull(4)
                && reader.GetString(4) is var columnDefault
                && !SchemaImportWarnings.IsNullDefault(columnDefault, NullDefaultForms)
            )
            {
                // dflt_value は宣言どおりの式（文字列は引用符つき）。値が NULL の既定値は告げない
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.ColumnDefaultLost,
                        entry.Entity.TableName,
                        col.Name,
                        columnDefault
                    )
                );
                defaults.Add(
                    new SchemaColumnDefault(entry.Entity.TableName, col.Name, columnDefault)
                );
            }

            entry.AddColumn(col, colName);

            if (pkOrdinal > 0)
            {
                primaryKeyColumns.Add((pkOrdinal, col, notNull));
            }
        }

        var orderedPrimaryKeyColumns = primaryKeyColumns.OrderBy(pair => pair.Ordinal).ToList();

        foreach (var (_, column, _) in orderedPrimaryKeyColumns)
        {
            entry.Entity.PrimaryKeyColumnIds.Add(column.Id);
        }

        // WITHOUT ROWID 表、または rowid の別名の主キーは SQLite 自身が NULL を拒否するため、
        // 上の NOT NULL 補正は実質的に無補正（告げる必要がない）
        if (
            !isWithoutRowid
            && orderedPrimaryKeyColumns.Count > 0
            && !await IsIntegerRowidAliasAsync(
                    conn,
                    entry,
                    orderedPrimaryKeyColumns,
                    commandTimeoutSeconds,
                    ct
                )
                .ConfigureAwait(false)
        )
        {
            // 元から NOT NULL を宣言していた列は何も変えていないため告げない（列単位で判定する）
            foreach (
                var (_, column, _) in orderedPrimaryKeyColumns.Where(pair => !pair.DeclaredNotNull)
            )
            {
                warnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted,
                        entry.Entity.TableName,
                        column.Name
                    )
                );
            }
        }
    }

    /// <summary>
    /// rowid 表の主キーが SQLite の rowid の別名か（単一列で、宣言の型がちょうど <c>INTEGER</c> で、主キーの索引が無い）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 宣言の型の規則（単一列で、宣言の型がちょうど <c>INTEGER</c>）は <see cref="SqliteRowidAlias"/> を同期の宣言と共有する。
    /// 型の規則に当たる主キーでも、列の制約に <c>DESC</c> を書いた <c>INTEGER PRIMARY KEY DESC</c> は別名にならず、NULL を許す
    /// 普通の主キーになる。<c>PRAGMA table_xinfo</c> は <c>DESC</c> を返さないので、主キーの索引（<c>PRAGMA index_list</c> の
    /// <c>origin='pk'</c>）の有無で見分ける：別名の主キーは索引を作らず、別名でない主キーは必ず作る。
    /// 表の制約の <c>PRIMARY KEY (k DESC)</c> は別名になり、索引を作らない。
    /// </para>
    /// </remarks>
    private static async Task<bool> IsIntegerRowidAliasAsync(
        SqliteConnection conn,
        SchemaTableEntry entry,
        IReadOnlyList<(long Ordinal, Column Column, bool DeclaredNotNull)> primaryKeyColumns,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        if (
            primaryKeyColumns.Count != 1
            || !SqliteRowidAlias.IsAliasType(primaryKeyColumns[0].Column.DataType)
        )
        {
            return false;
        }

        await using var cmd = DbCommands.Create(
            conn,
            $"PRAGMA index_list({SqliteIdentifier.QuoteSimple(entry.Key)});",
            commandTimeoutSeconds
        );
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

        // index_list の列は seq / name / unique(0/1) / origin('c'=CREATE UNIQUE, 'u'=UNIQUE 制約, 'pk'=主キー) / partial
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            if (
                !reader.IsDBNull(3)
                && string.Equals(reader.GetString(3), "pk", StringComparison.OrdinalIgnoreCase)
            )
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>テーブルレベルの UNIQUE 制約を PRAGMA index_list / index_info から読み込み、モデルへ載せる</summary>
    /// <remarks>
    /// <para>
    /// 対象は <c>origin='u'</c>（<c>CREATE TABLE</c> 内の <c>UNIQUE</c> 句）のみに限定する。
    /// <c>origin='c'</c>（<c>CREATE UNIQUE INDEX</c>）は制約ではなくインデックスなので取り込まない
    /// （5 方言で「真の UNIQUE 制約のみ」に線引きを揃えるため）。<c>origin='pk'</c> は主キー判定側の担当。
    /// </para>
    /// <para>
    /// SQLite の <c>UNIQUE</c> 句は <c>sqlite_autoindex_*</c> という自動名しか持たず、DDL へ書き戻す名前として
    /// 意味を成さないため、モデルの制約名は <c>null</c>（＝出力時に合成する）とする。
    /// </para>
    /// </remarks>
    private static async Task LoadUniqueConstraintsAsync(
        SqliteConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var builder = new UniqueConstraintImportBuilder();

        foreach (var entry in tables.Values)
        {
            // index_list の列は seq / name / unique(0/1) / origin('c'=CREATE UNIQUE, 'u'=UNIQUE 制約, 'pk'=主キー) / partial
            var uniqueIndexes = new List<string>();
            await using (
                var listCmd = DbCommands.Create(
                    conn,
                    $"PRAGMA index_list({SqliteIdentifier.QuoteSimple(entry.Key)});",
                    commandTimeoutSeconds
                )
            )
            {
                await using var listReader = await listCmd
                    .ExecuteReaderAsync(ct)
                    .ConfigureAwait(false);

                while (await listReader.ReadAsync(ct).ConfigureAwait(false))
                {
                    var indexName = listReader.GetString(1);
                    var isUnique = listReader.GetInt64(2) != 0;
                    var origin = listReader.IsDBNull(3) ? string.Empty : listReader.GetString(3);

                    if (isUnique && string.Equals(origin, "u", StringComparison.OrdinalIgnoreCase))
                    {
                        uniqueIndexes.Add(indexName);
                    }
                }
            }

            foreach (var indexName in uniqueIndexes)
            {
                await using var infoCmd = DbCommands.Create(
                    conn,
                    $"PRAGMA index_info({SqliteIdentifier.QuoteSimple(indexName)});",
                    commandTimeoutSeconds
                );
                await using var infoReader = await infoCmd
                    .ExecuteReaderAsync(ct)
                    .ConfigureAwait(false);

                while (await infoReader.ReadAsync(ct).ConfigureAwait(false))
                {
                    // index_info の列は seqno / cid / name（構成列名。seqno 昇順で宣言順を保つ）
                    if (!infoReader.IsDBNull(2))
                    {
                        // 集約キーには自動名を使うが、モデルへ保存する名前は null にする
                        builder.Add(
                            entry.Key,
                            indexName,
                            infoReader.GetString(2),
                            persistedName: null
                        );
                    }
                }
            }
        }

        UniqueConstraintImportBuilder.Attach(tables, builder.Build());
    }

    /// <summary>型を宣言していない列を取り込む型（SQLite の型なしの列は BLOB アフィニティ）</summary>
    private const string UndeclaredColumnDataType = "BLOB";

    /// <summary>SQLite が <c>DEFAULT NULL</c> を <c>dflt_value</c> に書く表記（宣言どおりの綴り）</summary>
    private static readonly string[] NullDefaultForms = ["NULL"];

    /// <summary>外部キーを PRAGMA foreign_key_list で読み込み、リレーションへ変換する</summary>
    /// <remarks>
    /// <para>
    /// foreign_key_list の列は id / seq / table（参照先）/ from（子側列）/ to（親側列）/
    /// on_update / on_delete / match。同一 id が複合 FK の構成列を表すため、表ごとに全行を読んでから id ごとに集め、構成列の全部を見て決める。
    /// </para>
    /// <para>
    /// SQLite は <c>CREATE TABLE</c> 時に参照先テーブルの実在を検査しないため、参照先が取込範囲
    /// （<paramref name="tables"/>）に無い FK が存在し得る（存在しないテーブルを参照する定義・
    /// 参照先を後から DROP した定義）。そのままではリレーションにできないため、
    /// <see cref="SchemaImportWarningKind.ForeignKeyOutsideScope"/> で名指しして除外する
    /// （<c>Subject</c> = 合成 FK 名 / <c>Detail</c> = 参照先テーブル名）。複合 FK の構成列は
    /// 同一 <c>id</c> に複数行で現れるため、警告は <c>id</c> 単位で 1 件にまとめる。
    /// </para>
    /// <para>
    /// 参照先が DB にあって取込が外した表（仮想テーブル・ビュー・名前に <c>.</c> を含む表・大文字小文字の衝突で捨てた双子）と、
    /// 参照先の表は取り込んだが親の列を 1 列でも解決できない外部キー（衝突で捨てた双子の列・無い列・暗黙参照で主キーの列数と食い違う＝
    /// <see cref="TryResolveParentColumns"/> が偽）は、どの構成列もリレーションにせず、<see cref="SchemaImportWarningKind.ForeignKeyToExcludedTable"/>
    /// で子の表に名指しする（<c>Detail</c> = 参照先の表、列を解決できないときは <c>表.列</c>。暗黙参照は表だけ）。
    /// この警告は <see cref="SchemaImportWarningKinds.RebuildLosesTableContent"/> が真なので、計画は子の表の作り直しを止める
    /// （作り直しは図に無い外部キーを作り直さないので、DB の外部キーが黙って消える）。
    /// </para>
    /// </remarks>
    private static async Task<List<Relationship>> LoadForeignKeysAsync(
        SqliteConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        IReadOnlyList<string> excludedNames,
        List<SchemaImportWarning> warnings,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var builder = new ForeignKeyRelationshipBuilder();

        foreach (var entry in tables.Values)
        {
            await using var cmd = DbCommands.Create(
                conn,
                $"PRAGMA foreign_key_list({SqliteIdentifier.QuoteSimple(entry.Key)});",
                commandTimeoutSeconds
            );
            var rows = new List<ForeignKeyListRow>();

            await using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    rows.Add(
                        new ForeignKeyListRow(
                            Id: reader.GetInt64(0),
                            Seq: reader.GetInt64(1), // 同一 FK 内の構成列番号（0 始まり）
                            RefTable: reader.GetString(2), // 参照先（親）テーブル
                            FromColumn: reader.GetString(3), // 子側（FK 保有）列
                            ToColumn: reader.IsDBNull(4) ? null : reader.GetString(4), // 親側列
                            OnUpdate: ForeignKeyReferentialActionHelper.Parse(
                                reader.IsDBNull(5) ? null : reader.GetString(5)
                            ),
                            OnDelete: ForeignKeyReferentialActionHelper.Parse(
                                reader.IsDBNull(6) ? null : reader.GetString(6)
                            )
                        )
                    );
                }
            }

            // 外部キー 1 つ（id）の構成列を全部見てから決める。1 列でも親の列を解けなければ、どの列もリレーションにしない
            // （解けた列だけを足すと、DB に無い一部の列の外部キーが図に入る）
            foreach (var group in rows.GroupBy(r => r.Id))
            {
                var fk = group.OrderBy(r => r.Seq).ToList();
                var refTable = fk[0].RefTable;

                // SQLite の FK には制約名が無いため、テーブル名＋id で安定した合成名を作る
                var fkName = string.Create(
                    CultureInfo.InvariantCulture,
                    $"FK_{entry.Key}_{refTable}_{group.Key}"
                );

                // 参照先テーブルが取込範囲に無い（実在しない／取り込めなかった）場合は
                // リレーションにできないため、警告して除外する（参照先は宣言どおりの綴りで返るので、
                // SQLite と同じく ASCII だけ大文字小文字を無視して引く）
                if (!TryGetTable(tables, refTable, out var refEntry))
                {
                    // 参照先が DB にあって取込が外した表（仮想テーブル・付属表・ビュー・ドットを含む表・補助の表・名前の衝突で
                    // 捨てた双子）なら、範囲の外ではなく「外した表への参照」として告げる。DB にあるかは SQLite と同じ規則（ASCII だけ
                    // 大文字小文字を無視する）で引き、取り込んだ表と ASCII の外の大文字小文字・前後の空白だけ違う DB に無い親は範囲の外
                    var kind = excludedNames.Any(name => SqliteNameEquals(name, refTable))
                        ? SchemaImportWarningKind.ForeignKeyToExcludedTable
                        : SchemaImportWarningKind.ForeignKeyOutsideScope;
                    warnings.Add(
                        new SchemaImportWarning(kind, entry.Entity.TableName, fkName, refTable)
                    );

                    continue;
                }

                // 親の列を解決できない（衝突で捨てた双子の列・無い列・暗黙の参照の列数が主キーと食い違う）外部キーも、
                // 取り込まなかった物への参照として子の表に告げる（告げないと、計画がその表の作り直しを止めず、
                // 作り直しで DB の外部キーが黙って消える）
                if (!TryResolveParentColumns(refEntry, fk, out var refColumns, out var unresolved))
                {
                    warnings.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.ForeignKeyToExcludedTable,
                            entry.Entity.TableName,
                            fkName,
                            unresolved
                        )
                    );

                    continue;
                }

                for (var i = 0; i < fk.Count; i++)
                {
                    builder.Add(
                        fkName,
                        entry.Key,
                        fk[i].FromColumn,
                        refEntry.Key,
                        refColumns[i],
                        fk[i].OnDelete,
                        fk[i].OnUpdate
                    );
                }
            }
        }

        return builder.Build(tables);
    }

    /// <summary>インデックス・トリガーの CREATE SQL 全文を取得するクエリ（作られた順）</summary>
    /// <remarks>
    /// <para>
    /// 作り直しは補助オブジェクトをこの順で作り直す。SQLite は同じ表・同じ時点のトリガーを後に作ったものから発火させるので、
    /// 名前の順で作り直すと発火の順が入れ替わる。作られた順（<c>rowid</c> の順）で読み、<see cref="DependentObjectsSql"/> と順をそろえる。
    /// </para>
    /// </remarks>
    private const string AuxiliaryObjectsSql =
        @"
SELECT type, name, tbl_name, sql
FROM sqlite_master
WHERE type IN ('index','trigger') AND sql IS NOT NULL AND name NOT LIKE 'sqlite\_%' ESCAPE '\'
ORDER BY rowid;";

    /// <summary>
    /// テーブルに付随する補助オブジェクト（インデックス・トリガー）を収集する
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>sqlite_master</c> から <c>sql IS NOT NULL</c>（＝ユーザー定義の CREATE 文がある）かつ <c>sqlite_</c>
    /// 接頭辞でないものを取り込み、CREATE SQL 全文を温存する（自動インデックス <c>sqlite_autoindex_*</c> は
    /// <c>sql IS NULL</c> のため除外される）。
    /// </para>
    /// <para>
    /// テーブルレベルの一意制約（<c>CREATE TABLE</c> 内の <c>UNIQUE (...)</c>）はここでは扱わない。
    /// 意味モデル（<see cref="Entity.UniqueConstraints"/>）が正本で、取込は
    /// <see cref="UniqueConstraintImportBuilder"/> が担う。
    /// </para>
    /// </remarks>
    private static async Task<List<SchemaAuxiliaryObject>> LoadAuxiliaryObjectsAsync(
        SqliteConnection conn,
        Dictionary<string, SchemaTableEntry> tables,
        DatabaseObjectCollector databaseObjects,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        var aux = new List<SchemaAuxiliaryObject>();

        // ---- インデックス・トリガー（CREATE SQL 全文を温存する）----
        await using (var cmd = DbCommands.Create(conn, AuxiliaryObjectsSql, commandTimeoutSeconds))
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);

            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var type = reader.GetString(0);
                var name = reader.GetString(1);
                var tableName = reader.GetString(2);
                var sql = reader.GetString(3);

                // 取込対象テーブルに紐づくものだけを収集する（ビュー等に対する定義・捨てた表の定義は対象外）
                if (!TryGetTable(tables, tableName, out var tableEntry))
                {
                    continue;
                }

                var isTrigger = string.Equals(type, "trigger", StringComparison.OrdinalIgnoreCase);

                // 原文を流さない物も DB には在るので、名前は一覧に出す
                if (isTrigger)
                {
                    databaseObjects.AddTrigger(tableEntry, name);
                }

                // 1 つの CREATE 文でない原文は、再構築の同期スクリプトへ書く補助オブジェクトに入れない（判定は SqliteSchemaText の
                // 1 か所。警告は依存の物の読み取りが同じ行で積み、その表の作り直しは計画が外して名指しする）
                if (!SqliteSchemaText.IsSingleCreateStatement(sql))
                {
                    continue;
                }

                aux.Add(
                    new SchemaAuxiliaryObject
                    {
                        TableName = tableEntry.Key,
                        Name = name,
                        Kind = isTrigger
                            ? SchemaAuxiliaryObjectKind.Trigger
                            : SchemaAuxiliaryObjectKind.Index,
                        CreateSql = sql,
                    }
                );
            }
        }

        return aux;
    }

    /// <summary>主キー・一意制約が作るもの以外のインデックスを、データベースにだけある物へ足す</summary>
    private static void AddIndexes(DatabaseObjectCollector databaseObjects, SqliteIndexKeys keys)
    {
        foreach (var index in keys.All.Where(index => !index.IsConstraint))
        {
            var table = databaseObjects.Find(index.Table);

            if (table is null)
            {
                continue;
            }

            foreach (var column in index.Columns)
            {
                databaseObjects.AddIndexColumn(
                    table,
                    index.Name,
                    column.Name,
                    index.IsUnique,
                    index.IsPartial
                );
            }
        }
    }

    /// <summary><c>PRAGMA foreign_key_list</c> の 1 行（外部キー 1 つの構成列 1 つ）</summary>
    /// <param name="Id">外部キーの番号（同じ外部キーの構成列は同じ番号）</param>
    /// <param name="Seq">外部キーの中の構成列の番号（0 始まり）</param>
    /// <param name="RefTable">参照先の表（<c>REFERENCES</c> に書いた綴り）</param>
    /// <param name="FromColumn">子の列（カタログ上の名前）</param>
    /// <param name="ToColumn">親の列（<c>REFERENCES</c> に書いた綴り。暗黙の主キー参照は null）</param>
    /// <param name="OnUpdate">ON UPDATE の参照アクション</param>
    /// <param name="OnDelete">ON DELETE の参照アクション</param>
    private readonly record struct ForeignKeyListRow(
        long Id,
        long Seq,
        string RefTable,
        string FromColumn,
        string? ToColumn,
        ForeignKeyReferentialAction OnUpdate,
        ForeignKeyReferentialAction OnDelete
    );

    /// <summary>外部キー 1 つの親の列を、構成列の全部について解けるか（1 列でも解けなければ偽）</summary>
    /// <remarks>
    /// <para>
    /// 暗黙の主キー参照（<c>REFERENCES t</c>）は、構成列の数が親の主キーの列の数と同じときだけ、<c>seq</c> の順に主キーの実効順と組む。
    /// 数が違う外部キーは SQLite も書き込みで「foreign key mismatch」として断る形で、どちらの向き（子が多い・親が多い）も解けない。
    /// </para>
    /// <para>
    /// 解けた列だけを返すと、呼び出し側が DB に無い一部の列の外部キーをリレーションにする。
    /// <paramref name="unresolved"/> は取込警告の Detail（最初に解けなかった親の列を <c>表.列</c>、暗黙の参照は表）。
    /// </para>
    /// </remarks>
    /// <param name="refEntry">参照先の表</param>
    /// <param name="fk">外部キー 1 つの構成列（<c>seq</c> の順）</param>
    /// <param name="columns">構成列ごとの親の列（カタログ上の名前・<paramref name="fk"/> と同じ順）</param>
    /// <param name="unresolved">解けなかった参照先</param>
    private static bool TryResolveParentColumns(
        SchemaTableEntry refEntry,
        IReadOnlyList<ForeignKeyListRow> fk,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string[]? columns,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? unresolved
    )
    {
        columns = null;
        unresolved = null;

        if (
            fk[0].ToColumn is null
            && fk.Count != refEntry.Entity.GetPrimaryKeyColumnsInOrder().Count
        )
        {
            unresolved = refEntry.Key;

            return false;
        }

        var resolved = new string[fk.Count];

        for (var i = 0; i < fk.Count; i++)
        {
            // to は REFERENCES に書いた綴りのまま返るので、SQLite と同じ照合（ASCII だけ大文字小文字を無視）で
            // 採用した列の綴りへ直す（衝突で捨てた列を指すなら、どの列にも合わない）
            var toColumn = fk[i].ToColumn;
            var column = toColumn is not null
                ? ResolveReferencedColumnName(refEntry, toColumn)
                : ResolvePrimaryKeyColumn(refEntry, fk[i].Seq);

            if (column is null)
            {
                unresolved = toColumn is not null
                    ? string.Concat(refEntry.Key, ".", toColumn)
                    : refEntry.Key;

                return false;
            }

            resolved[i] = column;
        }

        columns = resolved;

        return true;
    }

    /// <summary>参照先テーブルの主キー構成列名を解決する（参照先列が省略された FK 用のフォールバック）</summary>
    /// <remarks>
    /// <c>REFERENCES t</c> 形の暗黙参照は親テーブルの主キーを構成順に参照するため、
    /// <c>foreign_key_list</c> の <c>seq</c>（0 始まり）で実効順
    /// （<see cref="Entity.GetPrimaryKeyColumnsInOrder"/>）の同じ位置の列を引き当てる。
    /// 範囲外（主キーの列数と FK の列数が食い違う不正なスキーマ）は解決不能として null を返す。
    /// 返すのはカタログ上の名前（<see cref="Model.Column.Name"/> は前後の空白を除いた形なので、綴りまで一致の引き当てに使えない）。
    /// </remarks>
    private static string? ResolvePrimaryKeyColumn(SchemaTableEntry entry, long seq)
    {
        var pks = entry.Entity.GetPrimaryKeyColumnsInOrder();

        if (seq < 0 || seq >= pks.Count)
        {
            return null;
        }

        var primaryKeyColumn = pks[(int)seq];

        return entry.TryFindColumnName(
            (_, column) => ReferenceEquals(column, primaryKeyColumn),
            out var name
        )
            ? name
            : null;
    }

    /// <summary>
    /// 外部キーの親の列（<c>REFERENCES</c> に書いた綴り）を、SQLite と同じ照合で採用した列のカタログ上の名前へ直す
    /// </summary>
    /// <remarks>
    /// SQLite は列名を ASCII の英字だけ大文字小文字を無視して比べる（<c>REFERENCES P (ID)</c> は列 <c>id</c>）。
    /// 衝突で捨てた列（<c>"ä"</c>）を指す名前は、採用した列（<c>"Ä"</c>）に合わないので null を返す。
    /// </remarks>
    private static string? ResolveReferencedColumnName(SchemaTableEntry entry, string declared) =>
        entry.TryFindColumnName(
            (catalogName, _) => SqliteNameEquals(catalogName, declared),
            out var name
        )
            ? name
            : null;

    /// <summary>取り込んだテーブルを、SQLite と同じ名前の照合（ASCII の大文字小文字だけを無視）で引く</summary>
    /// <remarks>
    /// <c>foreign_key_list</c> の参照先は <c>REFERENCES</c> に書かれた綴りのまま返る（<c>REFERENCES ORDERS</c> は表
    /// <c>orders</c> を指す）ので、序数一致（<see cref="SchemaTableEntry.TryGetExact"/>）では正当な外部キーを落とす。
    /// 一方で辞書の照合（Unicode 全体の大文字小文字を畳む）のままでは、衝突で捨てた <c>äpfel</c> への参照が
    /// 残った <c>Äpfel</c> へ結ばれる。SQLite 自身の規則（ASCII だけ畳む）で一致したときだけ採る。
    /// </remarks>
    private static bool TryGetTable(
        Dictionary<string, SchemaTableEntry> tables,
        string name,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SchemaTableEntry? entry
    ) => tables.TryGetValue(name, out entry) && SqliteNameEquals(entry.Key, name);

    /// <summary>SQLite の識別子の照合（<see cref="SqliteIdentifier.NameEquals"/>）</summary>
    private static bool SqliteNameEquals(string left, string right) =>
        SqliteIdentifier.NameEquals(left, right);
}
