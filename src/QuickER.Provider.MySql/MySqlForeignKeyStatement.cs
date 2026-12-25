using System.Text;

namespace QuickER.Provider.MySql;

/// <summary>外部キーを足す文の組み立て（DDL 生成と同期スクリプトの共有）</summary>
/// <remarks>
/// <para>
/// MySQL は、修飾の無い参照先の表を接続先の DB でなく子の表の DB から探す。子の表だけが別の DB の名前で修飾された組をそのまま書くと、
/// 別の DB に同じ名前の表が在れば黙ってその表を指す外部キーになり、無ければ文が断られる。図の修飾の無い名前はどれも接続先の DB の表なので、
/// この組だけは、流すときの DB の名前（<c>DATABASE()</c>）を親の表に付けて流す。
/// </para>
/// <para>
/// DB の名前は文を書き出すときには分からないので、実行時に組み立てる（プリペアド文）。DB を選んでいない接続では親の表が決まらないので、
/// 実行できない文を組み立てて必ず失敗させる。ほかの組は、ただの <c>ALTER TABLE</c> 1 文のまま。
/// </para>
/// </remarks>
internal static class MySqlForeignKeyStatement
{
    /// <summary>文を書き出す</summary>
    /// <param name="sb">書き出し先</param>
    /// <param name="childTable">子の表の名前（DB の名前で修飾されうる）</param>
    /// <param name="constraintName">外部キーの名前</param>
    /// <param name="childColumns">子の列の並び（クォート済み）</param>
    /// <param name="parentTable">親の表の名前（DB の名前で修飾されうる）</param>
    /// <param name="parentColumns">親の列の並び（クォート済み）</param>
    /// <param name="referentialActions">参照アクションの句（前置スペース込み。無ければ空）</param>
    public static void Append(
        StringBuilder sb,
        string childTable,
        string constraintName,
        string childColumns,
        string parentTable,
        string parentColumns,
        string referentialActions
    )
    {
        var head =
            $"ALTER TABLE {MySqlIdentifier.Quote(childTable)} ADD CONSTRAINT `{MySqlIdentifier.Escape(constraintName)}` "
            + $"FOREIGN KEY ({childColumns}) REFERENCES ";
        var tail = $"{MySqlIdentifier.Quote(parentTable)} ({parentColumns}){referentialActions}";

        if (
            MySqlIdentifier.SchemaNameOnly(childTable) is null
            || MySqlIdentifier.SchemaNameOnly(parentTable) is not null
        )
        {
            sb.AppendLine($"{head}{tail};");
            return;
        }

        // 失敗文の本文（固定文は英語が正本）
        var failure = MySqlIdentifier.EscapeStringLiteral(
            $"QuickER: select the database of {parentTable} first"
        );
        sb.AppendLine(
            $"SET @sql = IFNULL(CONCAT('{MySqlIdentifier.EscapeStringLiteral(head)}`', "
                + $"REPLACE(DATABASE(), '`', '``'), '`.{MySqlIdentifier.EscapeStringLiteral(tail)}'), '{failure}');"
        );
        MySqlPreparedStatement.AppendExecute(sb);
    }
}
