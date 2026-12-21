using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>
/// 作り直し（テーブル再構築）を QuickER の接続では必ず止める DB の物（DB の外で登録した照合順序・関数を使う索引・仮想の生成列）を集める
/// </summary>
/// <remarks>
/// <para>
/// QuickER の接続（同期の実行器・取込）は、アプリが登録した照合順序・関数を持たない。作り直しは索引を原文で作り直し、写すときに列を読み、
/// RENAME でスキーマ全体を読み直すので、次の 3 つで同期全体が巻き戻る（2026-11 の実測）。
/// </para>
/// <list type="bullet">
/// <item>
/// 照合順序の無い索引（索引の文に書いたものも、列の COLLATE を継いだものも）は、ほかの表の作り直しの RENAME で断られる（大域）。
/// <c>PRAGMA index_xinfo</c> が返す索引の列の照合順序を、実行器と同じ素の接続の <c>PRAGMA collation_list</c> と比べる。自動の索引
/// （sql の無い索引）は RENAME で読み直されないので見ない。
/// </item>
/// <item>
/// 作り直しで作れない索引（照合順序・関数）は、その表の作り直しで断られる（局所）。表と索引の原文を素のメモリの DB へ写し、表を置けたのに
/// 索引を作れなければ数える（索引は自分の表しか読まないので、原因は DB の外の照合順序か関数に限られる。照合順序が使えるなら関数）。
/// 原文で置けない表（列の COLLATE・CHECK・生成列が DB の外の照合順序・関数を使う）は、名前だけの表で置く（<see cref="SqliteReplay"/>）。
/// 作り直しもそれらの属性を落とすので、名前だけの表で作れない索引が作り直しで作れない索引になる。
/// </item>
/// <item>
/// 読めない仮想の生成列（<c>PRAGMA table_xinfo</c> の hidden 2）は、作り直しの写しで断られる（局所）。その列を読む文の準備で確かめる
/// （行に依らず断られる）。STORED の生成列は保存した値を読むので数えない。
/// </item>
/// <item>
/// 外部キーの検査が断られる親のキー（<see cref="CollectUncheckableParentKeys"/>）は作り直しを止めないが、同じ照合順序の比べ方で集める。
/// 主キー・一意制約・一意の索引のキーの列の照合順序が使えなければ、そのキーを親にする外部キーの <c>PRAGMA foreign_key_check</c> は
/// 実行器の接続で断られる。部分の索引は外部キーの親のキーにならないので見ない。
/// </item>
/// </list>
/// <para>
/// SQL もエラーの文も解析しない。利用者の DB には書かない（読むだけ）。
/// </para>
/// </remarks>
internal static class SqliteRebuildBlockers
{
    /// <summary>作り直しを止める物を集める</summary>
    /// <param name="conn">取込の接続（利用者の DB）</param>
    /// <param name="tableSql">写しの DB に置く表（判定の写しと同じ）</param>
    /// <param name="indexes">索引（sql のあるもの）</param>
    /// <param name="tables">取り込んだ表の DB の名前（綴りのまま）</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    public static IReadOnlyList<TableRebuildBlocker> Collect(
        SqliteConnection conn,
        IReadOnlyList<SqliteReplayTable> tableSql,
        IReadOnlyList<SqliteIndexSql> indexes,
        IReadOnlyList<string> tables,
        int commandTimeoutSeconds
    )
    {
        var blockers = new List<TableRebuildBlocker>();
        var unavailable = new Dictionary<string, string?>(StringComparer.Ordinal);

        // 取り込んだ表（DB の綴りのまま）。索引の表はカタログの綴りで、取り込まなかった表（大文字小文字だけ違う双子の捨てた方・
        // 仮想表・ドットを含む表・補助の表）の索引もある。計画は表を SchemaNames の規則で照らすので、捨てた双子の物を綴りのまま
        // 渡すと、取り込んだ双子の物と取り違える
        var imported = new HashSet<string>(tables, StringComparer.Ordinal);

        if (indexes.Count > 0)
        {
            var available = AvailableCollations();

            foreach (var index in indexes)
            {
                var collation = IndexCollations(conn, index.Name, commandTimeoutSeconds)
                    .FirstOrDefault(c => !available.Contains(c));
                unavailable[index.Name] = collation;

                if (collation is null)
                {
                    continue;
                }

                var detail = $"INDEX {index.Name} ON {index.Table} COLLATE {collation}";

                if (imported.Contains(index.Table))
                {
                    blockers.Add(
                        new TableRebuildBlocker(index.Table, detail, BlocksOtherTables: true)
                    );
                }
                else
                {
                    // 図に無い表の索引は、取り込んだどの表の作り直しも止める（その索引の表は作り直されない）。大域の物のまま渡すと、
                    // 計画がその表と同じ名前とみなす取り込んだ双子を止めない
                    blockers.AddRange(
                        tables.Select(table => new TableRebuildBlocker(
                            table,
                            detail,
                            BlocksOtherTables: false
                        ))
                    );
                }
            }

            // 局所の物は取り込んだ表だけ（図に無い表は作り直されないので止める物が要らない）
            blockers.AddRange(
                UnreplayableIndexes(tableSql, indexes)
                    .Where(index => imported.Contains(index.Table))
                    .Select(index => new TableRebuildBlocker(
                        index.Table,
                        unavailable[index.Name] is { } collation
                            ? $"INDEX {index.Name} COLLATE {collation}"
                            : $"INDEX {index.Name} FUNCTION",
                        BlocksOtherTables: false
                    ))
            );
        }

        // 表名は DB の綴り（TableRebuildBlocker の契約）。計画は SchemaNames の規則で表と照らすので、図の名前（前後の空白を除いた名前）と
        // 答えは変わらない（前後に空白のある表名は、同期スクリプトが図の名前で表を引くのでそもそも同期に届かない）
        foreach (var key in tables)
        {
            foreach (var column in VirtualGeneratedColumns(conn, key, commandTimeoutSeconds))
            {
                if (!CanRead(conn, key, column, commandTimeoutSeconds))
                {
                    blockers.Add(
                        new TableRebuildBlocker(
                            key,
                            $"GENERATED {column} FUNCTION",
                            BlocksOtherTables: false
                        )
                    );
                }
            }
        }

        return blockers;
    }

    /// <summary>実行器の接続では外部キーの検査が断られる親のキーを集める</summary>
    /// <remarks>
    /// <para>
    /// 取り込んだ表ごとに、一意の索引（<c>PRAGMA index_list</c> の unique 1・partial 0＝主キー・一意制約・明示の一意の索引）の
    /// キーの列（<c>PRAGMA index_xinfo</c> の key 1）の照合順序を、実行器と同じ素の接続で使える照合順序と比べ、使えない照合順序を
    /// 持つものを返す。<c>INTEGER PRIMARY KEY</c> の主キーは索引を持たないので現れない。
    /// </para>
    /// <para>
    /// 式の列を持つ索引は外部キーの親のキーにならないので返さない。取り込まなかった表は図に無く、外部キーの親にならないので見ない。
    /// </para>
    /// </remarks>
    /// <param name="conn">取込の接続（利用者の DB）</param>
    /// <param name="tables">取り込んだ表の DB の名前（綴りのまま）</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    public static IReadOnlyList<UncheckableParentKey> CollectUncheckableParentKeys(
        SqliteConnection conn,
        IReadOnlyList<string> tables,
        int commandTimeoutSeconds
    )
    {
        var keys = new List<UncheckableParentKey>();
        HashSet<string>? available = null;

        foreach (var table in tables)
        {
            foreach (var (index, origin) in UniqueIndexes(conn, table, commandTimeoutSeconds))
            {
                var columns = IndexKeyColumns(conn, index, commandTimeoutSeconds);

                if (columns.Count == 0 || columns.Any(column => column.Name is null))
                {
                    continue;
                }

                available ??= AvailableCollations();
                var collation = columns
                    .Select(column => column.Collation)
                    .FirstOrDefault(c => c is not null && !available.Contains(c));

                if (collation is null)
                {
                    continue;
                }

                var names = columns.Select(column => column.Name!).ToList();
                var list = string.Join(", ", names);
                var detail = origin switch
                {
                    "pk" => $"PRIMARY KEY ({list}) COLLATE {collation}",
                    "u" => $"UNIQUE ({list}) COLLATE {collation}",
                    _ => $"INDEX {index} COLLATE {collation}",
                };
                keys.Add(new UncheckableParentKey(table, names, detail));
            }
        }

        return keys;
    }

    /// <summary>表の部分でない一意の索引の名前と由来（pk・u・c）</summary>
    private static List<(string Name, string Origin)> UniqueIndexes(
        SqliteConnection conn,
        string table,
        int commandTimeoutSeconds
    )
    {
        var indexes = new List<(string Name, string Origin)>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT name, origin FROM pragma_index_list($table) WHERE \"unique\" = 1 AND partial = 0 ORDER BY seq;",
                commandTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$table", table);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            indexes.Add((reader.GetString(0), reader.GetString(1)));
        }

        return indexes;
    }

    /// <summary>索引のキーの列の名前（式の列は null）と照合順序（索引の中の並び順）</summary>
    private static List<(string? Name, string? Collation)> IndexKeyColumns(
        SqliteConnection conn,
        string index,
        int commandTimeoutSeconds
    )
    {
        var columns = new List<(string? Name, string? Collation)>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT name, coll FROM pragma_index_xinfo($index) WHERE key = 1 ORDER BY seqno;",
                commandTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$index", index);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            columns.Add(
                (
                    reader.IsDBNull(0) ? null : reader.GetString(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1)
                )
            );
        }

        return columns;
    }

    /// <summary>実行器と同じ素の接続で使える照合順序（組み込み＋Microsoft.Data.Sqlite が登録するもの）</summary>
    private static HashSet<string> AvailableCollations()
    {
        var names = new HashSet<string>(SqliteIdentifier.NameComparer);
        using var conn = SqliteFileConnections.Create(SqliteLiveDependentCheck.InMemory);
        conn.Open();
        using var cmd = DbCommands.Create(
            conn,
            "SELECT name FROM pragma_collation_list;",
            DbCommands.DefaultTimeoutSeconds
        );
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    /// <summary>索引のキーの列の照合順序（列の COLLATE を継いだものも含む）</summary>
    private static List<string> IndexCollations(
        SqliteConnection conn,
        string index,
        int commandTimeoutSeconds
    )
    {
        var collations = new List<string>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT coll FROM pragma_index_xinfo($index) WHERE key = 1 AND coll IS NOT NULL ORDER BY seqno;",
                commandTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$index", index);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            collations.Add(reader.GetString(0));
        }

        return collations;
    }

    /// <summary>素のメモリの DB に表（原文で置けなければ名前だけの表）を置けたのに作れない索引</summary>
    private static List<SqliteIndexSql> UnreplayableIndexes(
        IReadOnlyList<SqliteReplayTable> tableSql,
        IReadOnlyList<SqliteIndexSql> indexes
    )
    {
        var result = new List<SqliteIndexSql>();
        using var conn = SqliteFileConnections.Create(SqliteLiveDependentCheck.InMemory);
        conn.Open();
        SqliteReplay.CreateStandIns(conn, SqliteReplay.CreateOriginals(conn, tableSql));

        foreach (var index in indexes)
        {
            if (TableExists(conn, index.Table) && !SqliteLiveDependentCheck.TryRun(conn, index.Sql))
            {
                result.Add(index);
            }
        }

        return result;
    }

    /// <summary>写しの DB に表があるか</summary>
    private static bool TableExists(SqliteConnection conn, string table)
    {
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = $table;",
                DbCommands.DefaultTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$table", table);

        return Convert.ToInt64(
                cmd.ExecuteScalar(),
                System.Globalization.CultureInfo.InvariantCulture
            ) > 0;
    }

    /// <summary>表の仮想の生成列（<c>PRAGMA table_xinfo</c> の hidden 2）</summary>
    private static List<string> VirtualGeneratedColumns(
        SqliteConnection conn,
        string table,
        int commandTimeoutSeconds
    )
    {
        var columns = new List<string>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT name FROM pragma_table_xinfo($table) WHERE hidden = 2 ORDER BY cid;",
                commandTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$table", table);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    /// <summary>列を読む文を準備できるか（行を読まない）</summary>
    private static bool CanRead(
        SqliteConnection conn,
        string table,
        string column,
        int commandTimeoutSeconds
    )
    {
        try
        {
            using var cmd = DbCommands.Create(
                conn,
                $"SELECT {SqliteIdentifier.QuoteSimple(column)} FROM {SqliteIdentifier.QuoteSimple(table)} LIMIT 0;",
                commandTimeoutSeconds
            );
            using var reader = cmd.ExecuteReader();
            return true;
        }
        catch (SqliteException)
        {
            // 読めない＝作り直しの写しで断られる（クラスの remarks）
            return false;
        }
    }
}
