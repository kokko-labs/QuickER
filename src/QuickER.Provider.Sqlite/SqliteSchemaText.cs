using System;

namespace QuickER.Provider.Sqlite;

/// <summary>
/// 利用者の DB の <c>sqlite_master</c> から読んだ物の原文（<c>sql</c> 列）が、QuickER の接続で流してよい 1 つの <c>CREATE</c> 文かを決める唯一の場所
/// </summary>
/// <remarks>
/// <para>
/// SQLite は DB を開くとき、<c>sqlite_master</c> の原文の先頭の 1 文だけを読む。<c>PRAGMA writable_schema</c> で原文の後ろに文
/// （<c>ATTACH</c>・<c>COMMIT</c>・<c>VACUUM INTO</c>・別の表の <c>DROP</c> など）を足した DB も普通に開けるので、その原文を
/// 取込の写し・計画の段の判定・再構築の同期スクリプト・実行器のトリガーの判定でそのまま流すと、足した文が QuickER の接続で実行され、
/// 利用者の DB の外のファイルを作り・書き換える。原文を流す経路はどれも、流す前にこの判定を通す。
/// </para>
/// <para>
/// SQL を自分で解析せず、SQLite 自身の <c>sqlite3_complete</c>（SQLitePCLRaw の <c>SQLitePCL.raw.sqlite3_complete</c>。
/// 文字列・識別子の引用・コメント・トリガーの <c>BEGIN … END</c> の中のセミコロンを文の終わりに数えない）に決めさせる。
/// 1 つの <c>CREATE</c> 文とみなすのは次の 3 つを満たす原文：
/// </para>
/// <list type="number">
/// <item>先頭の空白を除いて <c>CREATE</c> で始まる（SQLite は原文を CREATE から保存する）。</item>
/// <item>本文のどのセミコロンで切っても、そこまでが完結した文にならない（SQLite は原文を文の終わりのセミコロンを含めずに保存する。
/// 完結すれば後ろに何かが続く）。</item>
/// <item>本文の後ろに改行とセミコロンを足すと完結する（閉じていない引用・ブロックコメントで終わる原文を断る。再構築のスクリプトでは後ろの
/// QuickER の文を飲み込み、別の物の原文と組んで文を作れるため。改行を挟むのは、行コメントで終わる正規の原文
/// ＝SQLite はセミコロンの手前のコメントまで保存する、を断らないため）。</item>
/// </list>
/// <para>
/// トリガーの本文の終わりは、<c>sqlite3_complete</c> が「セミコロンの直後の <c>END</c> とその後のセミコロン」で決める。文の途中の識別子
/// <c>end</c>（<c>SELECT 1 AS end;</c>）や <c>CASE … END</c> はセミコロンの直後に来ないので、本文の終わりとみなさない（正規の原文を断らない）。
/// トリガーの本文の文はどれも <c>INSERT</c>・<c>UPDATE</c>・<c>DELETE</c>・<c>SELECT</c>・<c>WITH</c> で始まり、セミコロンの直後に <c>END</c> が来るのは
/// 本文の終わりだけなので、この規則で正規の原文を断る形は見つかっていない（判定に落ちた原文は流さない側＝取込警告で名指しし、その表の作り直しを外す側へ倒れる）。
/// </para>
/// </remarks>
internal static class SqliteSchemaText
{
    /// <summary>原文が、QuickER の接続で流してよい 1 つの <c>CREATE</c> 文か</summary>
    /// <param name="sql"><c>sqlite_master</c> の <c>sql</c> 列の原文</param>
    public static bool IsSingleCreateStatement(string? sql)
    {
        if (
            sql is null
            || !sql.TrimStart().StartsWith("CREATE", StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        EnsureInitialized();

        for (
            var i = sql.IndexOf(';', StringComparison.Ordinal);
            i >= 0;
            i = sql.IndexOf(';', i + 1)
        )
        {
            if (SQLitePCL.raw.sqlite3_complete(sql[..(i + 1)]) != 0)
            {
                return false;
            }
        }

        return SQLitePCL.raw.sqlite3_complete(sql + "\n;") != 0;
    }

    /// <summary>
    /// 1 つの <c>CREATE</c> 文とみなした原文を、スクリプトの 1 文として終える（後ろにセミコロンを足すと完結しない＝行コメントで終わる原文だけ、
    /// 改行を挟んでからセミコロンを書く）
    /// </summary>
    /// <param name="sql"><see cref="IsSingleCreateStatement"/> を満たす原文（前後の空白を除いたもの）</param>
    public static string Terminate(string sql)
    {
        EnsureInitialized();

        return SQLitePCL.raw.sqlite3_complete(sql + ";") != 0 ? sql + ";" : sql + "\n;";
    }

    /// <summary>SQLitePCLRaw の関数を呼ぶ前に、Microsoft.Data.Sqlite と同じ提供元（同梱の e_sqlite3）を登録する（何度呼んでもよい）</summary>
    private static void EnsureInitialized() => SQLitePCL.Batteries_V2.Init();
}
