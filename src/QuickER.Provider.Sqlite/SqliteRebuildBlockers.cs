using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>
/// 作り直し（テーブル再構築）を QuickER の接続では必ず止める DB の物（DB の外で登録した照合順序・関数を使う索引・制約・仮想の生成列）と、
/// 外部キーの検査が断られる親のキーを集める
/// </summary>
/// <remarks>
/// <para>
/// QuickER の接続（同期の実行器・取込）は、アプリが登録した照合順序・関数を持たない。作り直しは索引を原文で作り直し、写すときに列を読み、
/// RENAME でスキーマ全体を読み直すので、次の形で同期全体が巻き戻る（実 SQLite の実測）。
/// </para>
/// <list type="bullet">
/// <item>
/// 照合順序の無い索引（索引の文に書いたものも、列の COLLATE を継いだものも）は、ほかの表の作り直しの RENAME で断られる（大域）。
/// 索引の列の照合順序（<see cref="SqliteIndexKeys"/>）を、実行器と同じ素の接続で使えるものと比べる。
/// </item>
/// <item>
/// 主キー・一意制約の列の並びに直に書いた照合順序も、ほかの表の作り直しの RENAME で断られる（大域）。列の COLLATE を継いだだけの制約は
/// 断られない。カタログはこの 2 つを区別しないので、使えない照合順序の制約がある表だけを、メモリの DB で試す
/// （<see cref="SqliteConstraintCollations"/>）。
/// </item>
/// <item>
/// 作り直しで作れない索引（照合順序・関数）は、その表の作り直しで断られる（局所）。表と索引の原文を素のメモリの DB へ写し、表を置けたのに
/// 索引を作れなければ数える（索引は自分の表しか読まないので、原因は DB の外の照合順序か関数に限られる。照合順序が使えるなら関数）。
/// 原文で置けない表（列の COLLATE・CHECK・生成列が DB の外の照合順序・関数を使う）は、名前だけの表で置く（<see cref="SqliteReplay"/>）。
/// 作り直しもそれらの属性を落とすので、名前だけの表で作れない索引が作り直しで作れない索引になる。
/// </item>
/// <item>
/// 主キーの照合順序が使えない <c>WITHOUT ROWID</c> の表は、行を主キーで読むので、作り直しの写しで断られる（局所）。普通の表は rowid で
/// 読めるので止めない。表を読む文の準備で確かめる。
/// </item>
/// <item>
/// 読めない仮想の生成列（<c>PRAGMA table_xinfo</c> の hidden 2）は、作り直しの写しで断られる（局所）。その列を読む文の準備で確かめる
/// （行に依らず断られる）。STORED の生成列は保存した値を読むので数えない。
/// </item>
/// </list>
/// <para>
/// 外部キーの検査が断られる親のキー（<see cref="CollectUncheckableParentKeys"/>）は作り直しを止めないが、同じ索引のキーと照合順序から集める。
/// </para>
/// <para>
/// SQL もエラーの文も解析しない。利用者の DB には書かない（読むだけ）。
/// </para>
/// </remarks>
internal static class SqliteRebuildBlockers
{
    /// <summary>作り直しを止める物を集める</summary>
    /// <param name="conn">取込の接続（利用者の DB）</param>
    /// <param name="keys">DB の索引のキーと使える照合順序</param>
    /// <param name="tableSql">写しの DB に置く表（判定の写しと同じ）</param>
    /// <param name="indexes">索引（sql のあるもの）</param>
    /// <param name="tables">取り込んだ表の DB の名前（綴りのまま）</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    public static IReadOnlyList<TableRebuildBlocker> Collect(
        SqliteConnection conn,
        SqliteIndexKeys keys,
        IReadOnlyList<SqliteReplayTable> tableSql,
        IReadOnlyList<SqliteIndexSql> indexes,
        IReadOnlyList<string> tables,
        int commandTimeoutSeconds
    )
    {
        var blockers = new List<TableRebuildBlocker>();

        // 取り込んだ表（DB の綴りのまま）。索引の表はカタログの綴りで、取り込まなかった表（大文字小文字だけ違う双子の捨てた方・
        // 仮想表・ドットを含む表・補助の表）の索引もある。計画は表を SchemaNames の規則で照らすので、捨てた双子の物を綴りのまま
        // 渡すと、取り込んだ双子の物と取り違える
        var imported = new HashSet<string>(tables, StringComparer.Ordinal);

        if (indexes.Count > 0)
        {
            var unavailable = keys
                .All.Where(key => !key.IsConstraint)
                .ToDictionary(key => key.Name, keys.UnavailableCollation, StringComparer.Ordinal);

            foreach (var index in indexes)
            {
                if (unavailable[index.Name] is { } collation)
                {
                    AddGlobal(
                        index.Table,
                        $"INDEX {index.Name} ON {index.Table} COLLATE {collation}"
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

        // 使えない照合順序の主キー・一意制約を持つ表（普通の DB には無い）。表ごとに 1 件だけ名指しする
        var unreadable = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var constraints in keys
                .All.Where(key => key.IsConstraint && keys.UnavailableCollation(key) is not null)
                .GroupBy(key => key.Table, StringComparer.Ordinal)
        )
        {
            var table = constraints.Key;

            if (
                ConstraintBlockingOtherTables(
                    conn,
                    keys,
                    tableSql,
                    [.. constraints],
                    commandTimeoutSeconds
                ) is
                { } key
            )
            {
                AddGlobal(
                    table,
                    $"{DescribeConstraint(key)} ON {table} COLLATE {keys.UnavailableCollation(key)}"
                );
            }

            if (
                imported.Contains(table)
                && constraints.FirstOrDefault(k => k.Origin == "pk") is { } primaryKey
                && !CanRead(conn, table, StoredColumns(conn, table), commandTimeoutSeconds)
            )
            {
                unreadable.Add(table);
                blockers.Add(
                    new TableRebuildBlocker(
                        table,
                        $"{DescribeConstraint(primaryKey)} COLLATE {keys.UnavailableCollation(primaryKey)}",
                        BlocksOtherTables: false
                    )
                );
            }
        }

        // 表名は DB の綴り（TableRebuildBlocker の契約）。計画は SchemaNames の規則で表と照らすので、図の名前（前後の空白を除いた名前）と
        // 答えは変わらない（前後に空白のある表名は、同期スクリプトが図の名前で表を引くのでそもそも同期に届かない）。
        // 主キーで読めない表はどの列も読めないので、生成列のせいにしない
        foreach (var table in tables.Where(table => !unreadable.Contains(table)))
        {
            foreach (
                var (column, _) in SqliteTableColumns
                    .Names(conn, table, commandTimeoutSeconds)
                    .Where(column => column.Hidden == 2)
            )
            {
                if (!CanRead(conn, table, [column], commandTimeoutSeconds))
                {
                    blockers.Add(
                        new TableRebuildBlocker(
                            table,
                            $"GENERATED {column} FUNCTION",
                            BlocksOtherTables: false
                        )
                    );
                }
            }
        }

        return blockers;

        // ほかの表の作り直しを止める物。図に無い表の物は、取り込んだどの表の作り直しも止める（その物の表は作り直されない）。大域の物のまま
        // 渡すと、計画がその表と同じ名前とみなす取り込んだ双子を止めないので、取り込んだ表ごとの局所の物へ広げる
        void AddGlobal(string table, string detail)
        {
            if (imported.Contains(table))
            {
                blockers.Add(new TableRebuildBlocker(table, detail, BlocksOtherTables: true));
                return;
            }

            blockers.AddRange(
                tables.Select(other => new TableRebuildBlocker(
                    other,
                    detail,
                    BlocksOtherTables: false
                ))
            );
        }

        List<string> StoredColumns(SqliteConnection connection, string table) =>
            [
                .. SqliteTableColumns
                    .Names(connection, table, commandTimeoutSeconds)
                    .Where(column => column.Hidden == 0)
                    .Select(column => column.Name),
            ];
    }

    /// <summary>実行器の接続では外部キーの検査が断られる親のキーを集める</summary>
    /// <remarks>
    /// <para>
    /// SQLite は、外部キーの親の列の組に、使えるキーが 1 つでもあれば、そのキーで検査する。使えるキーは、整数の主キー（rowid の別名。索引を
    /// 持たず、列の照合順序を見ない）か、部分でない一意の索引（主キー・一意制約・明示の一意の索引）で、全部の列の照合順序が列の既定と同じで
    /// 接続にあるもの。使えるキーが無ければ、検査は <c>no such collation sequence</c>（列の既定が接続に無い）か
    /// <c>foreign key mismatch</c>（列の既定と違う照合順序の索引しか無い。組み込みの照合順序でも同じ）で断られる。
    /// </para>
    /// <para>
    /// 取り込んだ表の一意の索引を列の組（並びは問わない）ごとにまとめ、使えるキーの無い組だけを 1 件ずつ返す。名指しするキーは、接続に無い
    /// 照合順序を使うものを先に、主キー・一意制約・索引の順で選ぶ。
    /// </para>
    /// <para>
    /// 式の列を持つ索引と、同じ列を 2 回書いた索引は外部キーの親のキーにならないので見ない。取り込まなかった表は図に無く、外部キーの親に
    /// ならないので見ない。
    /// </para>
    /// </remarks>
    /// <param name="conn">取込の接続（利用者の DB）</param>
    /// <param name="keys">DB の索引のキーと使える照合順序</param>
    /// <param name="tables">取り込んだ表の DB の名前（綴りのまま）</param>
    public static IReadOnlyList<UncheckableParentKey> CollectUncheckableParentKeys(
        SqliteConnection conn,
        SqliteIndexKeys keys,
        IReadOnlyList<string> tables
    )
    {
        var result = new List<UncheckableParentKey>();
        var byTable = keys.All.ToLookup(key => key.Table, StringComparer.Ordinal);

        foreach (var table in tables)
        {
            var hasPrimaryKeyIndex = byTable[table].Any(key => key.Origin == "pk");

            foreach (
                var candidates in byTable[table]
                    .Where(key => key.IsUnique && !key.IsPartial && HasDistinctColumns(key))
                    .GroupBy(ColumnSet, StringComparer.Ordinal)
            )
            {
                var defaults = candidates
                    .First()
                    .Columns.ToDictionary(
                        column => column.Name!,
                        column => SqliteTableColumns.Read(conn, table, column.Name!),
                        StringComparer.Ordinal
                    );

                // 主キーの索引が無い表の主キーは rowid の別名（整数の主キー）
                var isRowidAlias =
                    !hasPrimaryKeyIndex && defaults.Values.All(column => column.IsPrimaryKey);

                if (
                    isRowidAlias
                    || candidates.Any(key => key.Columns.All(column => IsUsable(column, defaults)))
                )
                {
                    continue;
                }

                var named = candidates
                    .OrderBy(key => keys.UnavailableCollation(key) is null)
                    .ThenBy(key =>
                        key.Origin switch
                        {
                            "pk" => 0,
                            "u" => 1,
                            _ => 2,
                        }
                    )
                    .First();
                var collation =
                    keys.UnavailableCollation(named)
                    ?? named.Columns.First(column => !IsUsable(column, defaults)).Collation;
                var subject = named.IsConstraint
                    ? DescribeConstraint(named)
                    : $"INDEX {named.Name}";
                result.Add(
                    new UncheckableParentKey(
                        table,
                        [.. named.Columns.Select(column => column.Name!)],
                        $"{subject} COLLATE {collation}"
                    )
                );
            }
        }

        return result;

        bool IsUsable(
            SqliteIndexKeyColumn column,
            Dictionary<string, SqliteTableColumns.Metadata> defaults
        ) =>
            column.Collation is { } collation
            && keys.IsAvailable(collation)
            && SqliteIdentifier.NameEquals(collation, defaults[column.Name!].Collation);

        static bool HasDistinctColumns(SqliteIndexKey key) =>
            key.Columns.All(column => column.Name is not null)
            && key.Columns.DistinctBy(column => column.Name, StringComparer.Ordinal).Count()
                == key.Columns.Count;

        static string ColumnSet(SqliteIndexKey key) =>
            string.Join(
                '\0',
                key.Columns.Select(column => column.Name).Order(StringComparer.Ordinal)
            );
    }

    /// <summary>
    /// 表の制約が、ほかの表の作り直しの RENAME を断らせるなら、名指しする制約（断らせないなら <c>null</c>）
    /// </summary>
    /// <param name="conn">取込の接続（利用者の DB）</param>
    /// <param name="keys">DB の索引のキーと使える照合順序</param>
    /// <param name="tableSql">写しの DB に置く表</param>
    /// <param name="constraints">同じ表の、使えない照合順序を使う主キー・一意制約（1 件以上）</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    private static SqliteIndexKey? ConstraintBlockingOtherTables(
        SqliteConnection conn,
        SqliteIndexKeys keys,
        IReadOnlyList<SqliteReplayTable> tableSql,
        IReadOnlyList<SqliteIndexKey> constraints,
        int commandTimeoutSeconds
    )
    {
        var name = constraints[0].Table;
        var defaults = SqliteTableColumns
            .Names(conn, name, commandTimeoutSeconds)
            .ToDictionary(
                column => column.Name,
                column => SqliteTableColumns.Read(conn, name, column.Name).Collation,
                StringComparer.Ordinal
            );

        // 制約の照合順序のほか、列だけに書いた照合順序も無いと原文の表を作れない
        var collations = constraints
            .SelectMany(key => key.Columns.Select(column => column.Collation))
            .Concat(defaults.Values)
            .OfType<string>()
            .Where(collation => !keys.IsAvailable(collation))
            .Distinct(SqliteIdentifier.NameComparer)
            .ToList();
        var table =
            tableSql.FirstOrDefault(t => t.Name == name) ?? new SqliteReplayTable(name, null, []);

        if (!SqliteConstraintCollations.BlocksOtherTables(table, collations))
        {
            return null;
        }

        // 列の既定と違う照合順序は制約に直に書いたもの。既定と同じなら、直に書いたか継いだかを見分けられないので最初の制約
        return constraints.FirstOrDefault(key =>
                key.Columns.Any(column =>
                    column is { Name: { } columnName, Collation: { } collation }
                    && !keys.IsAvailable(collation)
                    && !SqliteIdentifier.NameEquals(collation, defaults[columnName])
                )
            ) ?? constraints[0];
    }

    /// <summary>主キー・一意制約の名指し（<c>PRIMARY KEY (列, …)</c>・<c>UNIQUE (列, …)</c>）</summary>
    private static string DescribeConstraint(SqliteIndexKey key) =>
        $"{(key.Origin == "pk" ? "PRIMARY KEY" : "UNIQUE")} ({string.Join(", ", key.Columns.Select(column => column.Name))})";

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

    /// <summary>列を読む文を準備できるか（行を読まない）</summary>
    private static bool CanRead(
        SqliteConnection conn,
        string table,
        IReadOnlyList<string> columns,
        int commandTimeoutSeconds
    )
    {
        try
        {
            using var cmd = DbCommands.Create(
                conn,
                $"SELECT {string.Join(", ", columns.Select(SqliteIdentifier.QuoteSimple))} FROM {SqliteIdentifier.QuoteSimple(table)} LIMIT 0;",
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
