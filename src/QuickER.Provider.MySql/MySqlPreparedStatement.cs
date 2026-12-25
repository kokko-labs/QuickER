using System.Text;

namespace QuickER.Provider.MySql;

/// <summary>ユーザー変数に組み立てた文を流す SQL の書き方の正本（DDL と同期スクリプトが使う）</summary>
internal static class MySqlPreparedStatement
{
    /// <summary><c>@sql</c> に組み立てた文をプリペアド実行して解放する 3 文を書き出す</summary>
    /// <remarks>
    /// <c>PREPARE</c> は文を接続の文字集合へ変換してから読むので、接続は UTF-8 であることを前提にする（QuickER の接続は UTF-8 で開き、
    /// 保存した同期スクリプトは先頭の <c>SET NAMES</c> でそろえる）。
    /// </remarks>
    /// <param name="sb">書き出し先</param>
    public static void AppendExecute(StringBuilder sb)
    {
        sb.AppendLine("PREPARE stmt FROM @sql;");
        sb.AppendLine("EXECUTE stmt;");
        sb.AppendLine("DEALLOCATE PREPARE stmt;");
    }
}
