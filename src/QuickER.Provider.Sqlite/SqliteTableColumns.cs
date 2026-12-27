using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>DB の表の列の、カタログの問い合わせで取れない性質（列の既定の照合順序・主キーの列か）を読む</summary>
internal static class SqliteTableColumns
{
    /// <summary>列の既定の照合順序（<c>COLLATE</c> の無い列は <c>BINARY</c>）と、主キーの列か</summary>
    /// <param name="Collation">列の既定の照合順序</param>
    /// <param name="IsPrimaryKey">主キーの列か</param>
    public readonly record struct Metadata(string Collation, bool IsPrimaryKey);

    /// <summary>列の性質を読む（行もスキーマの原文も読まない）</summary>
    /// <param name="conn">取込の接続（利用者の DB）</param>
    /// <param name="table">表の DB の名前</param>
    /// <param name="column">列の DB の名前</param>
    /// <exception cref="SqliteException">列が無い</exception>
    public static Metadata Read(SqliteConnection conn, string table, string column)
    {
        var rc = SQLitePCL.raw.sqlite3_table_column_metadata(
            conn.Handle,
            "main",
            table,
            column,
            out _,
            out string collation,
            out _,
            out var primaryKey,
            out _
        );
        SqliteException.ThrowExceptionForRC(rc, conn.Handle);

        return new Metadata(collation, primaryKey != 0);
    }

    /// <summary>表の列名と、<c>PRAGMA table_xinfo</c> の hidden（0 は普通の列・1 は仮想表の隠れた列・2 は仮想の生成列・3 は格納の生成列。cid の順）</summary>
    /// <param name="conn">取込の接続（利用者の DB）</param>
    /// <param name="table">表の DB の名前</param>
    /// <param name="commandTimeoutSeconds">カタログ照会 1 本ごとの実行タイムアウト（秒）</param>
    public static List<(string Name, long Hidden)> Names(
        SqliteConnection conn,
        string table,
        int commandTimeoutSeconds
    )
    {
        var columns = new List<(string Name, long Hidden)>();
        using var cmd = (SqliteCommand)
            DbCommands.Create(
                conn,
                "SELECT name, hidden FROM pragma_table_xinfo($table) ORDER BY cid;",
                commandTimeoutSeconds
            );
        cmd.Parameters.AddWithValue("$table", table);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            columns.Add((reader.GetString(0), reader.GetInt64(1)));
        }

        return columns;
    }
}
