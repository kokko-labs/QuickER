using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>外部キーの参照先に、SQLite が使えるキーがあるかをカタログから判定する</summary>
/// <remarks>
/// <para>
/// 同期実行器が、<c>PRAGMA foreign_key_check(表)</c> の断られる子の表に使う。検査は、検査できない外部キーが 1 つあるだけで子の表の全部が
/// 断られるので、その子の表のほかの外部キーが参照先のキーを失っても分からない。使えるキーの無い外部キーを持つ子の表は、親の行の削除と子の行の
/// 追加が「foreign key mismatch」で断られる。
/// </para>
/// <para>
/// キーの選び方は、SQLite が書き込みのときに親のキーを探す決まりと同じ。使えるのは、整数の主キー（rowid の別名）か、部分でない一意の索引
/// （主キー・一意制約・明示の索引）のうち、外部キーの参照する列とちょうど同じ列を持ち、どの列の照合順序も列の既定と同じもの。親の列を書かない
/// 外部キー（<c>REFERENCES t</c>）は、列の数が同じ主キーだけ。
/// </para>
/// <para>
/// 照合順序が接続にあるかは見ない。アプリが登録した照合順序は DB のファイルに無く、アプリからは使えるキーなので、無いとみなすと正しい外部キーを
/// 断る。
/// </para>
/// </remarks>
internal static class SqliteForeignKeyTargets
{
    /// <summary>参照先に使えるキーの無い外部キー（<c>子の表 (列, …) -&gt; 親の表 (列, …)</c>）</summary>
    /// <param name="conn">接続</param>
    /// <param name="tran">トランザクション</param>
    /// <param name="children">子の表の名前（DB に無い表は外部キーを持たないとみなす）</param>
    /// <param name="commandTimeoutSeconds">コマンドのタイムアウトの秒数</param>
    /// <returns>外部キーの名指し（SQLite の名前の比べ方で比べる。作り直しで列の組の並びが変わっても同じ名指しになる）</returns>
    public static HashSet<string> CollectWithoutKey(
        SqliteConnection conn,
        SqliteTransaction tran,
        IReadOnlyCollection<string> children,
        int commandTimeoutSeconds
    )
    {
        var result = new HashSet<string>(SqliteIdentifier.NameComparer);

        if (children.Count == 0)
        {
            return result;
        }

        var keys = SqliteIndexKeys
            .Load(conn, commandTimeoutSeconds, tran)
            .All.Where(key => key.IsUnique && !key.IsPartial)
            .ToLookup(key => key.Table, SqliteIdentifier.NameComparer);

        foreach (var child in children)
        {
            // 列の組は、名指しの比べ方と同じく大文字小文字を分けずに並べる（分けると、綴りだけ変わった外部キーが増えたと数えられる）
            var rows = Read(
                conn,
                tran,
                "SELECT id, \"table\", \"from\", \"to\" FROM pragma_foreign_key_list($table) ORDER BY id, \"from\" COLLATE NOCASE;",
                child,
                commandTimeoutSeconds,
                reader =>
                    (
                        Id: reader.GetInt64(0),
                        Parent: reader.GetString(1),
                        From: reader.GetString(2),
                        To: reader.IsDBNull(3) ? null : reader.GetString(3)
                    )
            );

            foreach (var foreignKey in rows.GroupBy(row => row.Id))
            {
                var parent = foreignKey.First().Parent;
                var referenced = foreignKey.Select(row => row.To).OfType<string>().ToList();

                if (!HasKey(parent, foreignKey.Count(), referenced))
                {
                    result.Add(
                        $"{child} ({string.Join(", ", foreignKey.Select(row => row.From))}) -> {parent}"
                            + (referenced.Count > 0 ? $" ({string.Join(", ", referenced)})" : "")
                    );
                }
            }
        }

        return result;

        bool HasKey(string parent, int columnCount, IReadOnlyList<string> referenced)
        {
            var primaryKey = Read(
                conn,
                tran,
                "SELECT name FROM pragma_table_info($table) WHERE pk > 0;",
                parent,
                commandTimeoutSeconds,
                reader => reader.GetString(0)
            );

            // 主キーの索引が無い表の主キーは rowid の別名（整数の主キー）
            if (
                columnCount == 1
                && primaryKey.Count == 1
                && keys[parent].All(key => key.Origin != "pk")
                && referenced.All(column => SqliteIdentifier.NameEquals(column, primaryKey[0]))
            )
            {
                return true;
            }

            return keys[parent]
                .Where(key => key.Columns.Count == columnCount)
                .Any(key =>
                    referenced.Count == 0
                        ? key.Origin == "pk"
                        : key.Columns.All(column => IsReferenced(key.Table, column, referenced))
                );
        }

        bool IsReferenced(
            string table,
            SqliteIndexKeyColumn column,
            IReadOnlyList<string> referenced
        ) =>
            column is { Name: { } name, Collation: { } collation }
            && referenced.Contains(name, SqliteIdentifier.NameComparer)
            && SqliteIdentifier.NameEquals(
                collation,
                SqliteTableColumns.DefaultCollation(conn, table, name)
            );
    }

    /// <summary>表の名前を 1 つ受ける問い合わせの行を読む</summary>
    private static List<T> Read<T>(
        SqliteConnection conn,
        SqliteTransaction tran,
        string sql,
        string table,
        int commandTimeoutSeconds,
        Func<SqliteDataReader, T> read
    )
    {
        var rows = new List<T>();
        using var cmd = (SqliteCommand)DbCommands.Create(conn, sql, commandTimeoutSeconds, tran);
        cmd.Parameters.AddWithValue("$table", table);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows;
    }
}
