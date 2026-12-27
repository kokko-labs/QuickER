using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace QuickER.Provider.Sqlite;

/// <summary>
/// 主キー・一意制約の列の並びに直に書いた DB の外の照合順序が、ほかの表の作り直しの RENAME を断らせるかを、SQLite 自身に試させる
/// </summary>
/// <remarks>
/// <para>
/// SQLite は表の名前を変えるとき、すべての表の定義を読み直す。制約の列の並びに直に書いた照合順序が接続に無ければ読み直しが断られ、列に書いた
/// 照合順序（制約が継いだものも）は読み直しで見ない。カタログの索引の照合順序は、直に書いたものと継いだものを区別しない（列と制約の両方に
/// 書いた形は、列の既定と比べても見分けられない）ので、表を原文でメモリの DB に作り、関係の無い表の名前を変えて確かめる。
/// </para>
/// <para>
/// 使えない照合順序は、表を作る間だけ同じ名前で登録し、名前を変える前に外す（実行器の接続と同じ状態にする）。登録する比べ方は本物と
/// 違うが、表は空のままで行を写さないので、答えは比べ方に依らない。
/// </para>
/// <para>
/// 原文で作れない表（DB の外の関数を使う CHECK・生成列・1 つの <c>CREATE</c> 文でない原文＝<see cref="SqliteSchemaText"/>）は確かめられないので、
/// 断らせるとみなす（外しすぎる側。止めると名指しされた制約を直せば、次の取込で外れなくなる）。
/// </para>
/// </remarks>
internal static class SqliteConstraintCollations
{
    /// <summary>表の制約の照合順序が、ほかの表の RENAME を断らせるか</summary>
    /// <param name="table">確かめる表（写しの DB に置く表。原文を流さない表は <c>Sql</c> が <c>null</c>）</param>
    /// <param name="collations">表の列と制約が使う、実行器の接続で使えない照合順序</param>
    public static bool BlocksOtherTables(
        SqliteReplayTable table,
        IReadOnlyCollection<string> collations
    )
    {
        using var conn = SqliteFileConnections.Create(SqliteLiveDependentCheck.InMemory);
        conn.Open();

        foreach (var collation in collations)
        {
            conn.CreateCollation(collation, string.CompareOrdinal);
        }

        if (SqliteReplay.CreateOriginals(conn, [table]).Count > 0)
        {
            return true;
        }

        foreach (var collation in collations)
        {
            conn.CreateCollation(collation, null);
        }

        // 確かめる表の名前から作るので、その表とは重ならない
        var other = SqliteIdentifier.QuoteSimple(table.Name + "_other");
        var renamed = SqliteIdentifier.QuoteSimple(table.Name + "_renamed");

        return !SqliteLiveDependentCheck.TryRun(
            conn,
            "PRAGMA foreign_keys=OFF; PRAGMA legacy_alter_table=ON; "
                + $"CREATE TABLE {other} (a); ALTER TABLE {other} RENAME TO {renamed};"
        );
    }
}
