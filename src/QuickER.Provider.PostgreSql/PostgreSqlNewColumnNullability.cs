using System.Text;
using QuickER.Model;

namespace QuickER.Provider.PostgreSql;

/// <summary>
/// 新しく作る列の NULL 許容の書き方（DDL・同期の表の作成・同期の列の追加が共有する）
/// </summary>
/// <remarks>
/// <para>
/// 採番の略記（<c>serial</c> とその仲間）は NOT NULL を兼ね、PostgreSQL は <c>serial NULL</c> と書いた列を断る（42601）。
/// NULL 許容の略記の列は句を書かずに作り、作った直後に NOT NULL を外す。図の NULL 許容と DB の列が一致するので、差分は残らない。
/// </para>
/// <para>
/// NOT NULL の列・主キーの列（<see cref="ColumnNullability.AllowsNull"/> が偽）と、略記でない型の列は、句を書くだけで作れる。
/// </para>
/// </remarks>
internal static class PostgreSqlNewColumnNullability
{
    /// <summary>列の定義に書く NULL 許容の句（前置スペース込み。書けない列は空）</summary>
    /// <param name="column">作る列</param>
    public static string Clause(Column column) =>
        ImpliesUnwantedNotNull(column)
            ? string.Empty
            : $" {SyncScriptBuilderHelper.GetNullabilityClause(column)}";

    /// <summary>略記が付けた NOT NULL を外す文を書き出す（外す必要の無い列では何もしない）</summary>
    /// <param name="sb">書き出し先</param>
    /// <param name="quotedTable">文に書く表の名前（クォート済み）</param>
    /// <param name="column">作った列</param>
    public static void AppendDropNotNull(StringBuilder sb, string quotedTable, Column column)
    {
        if (!ImpliesUnwantedNotNull(column))
        {
            return;
        }

        sb.AppendLine(
            $"ALTER TABLE {quotedTable} ALTER COLUMN {PgIdentifier.QuoteSimple(column.Name)} DROP NOT NULL;"
        );
    }

    /// <summary>型の綴りが NOT NULL を兼ね、図の列は NULL 許容か</summary>
    private static bool ImpliesUnwantedNotNull(Column column) =>
        ColumnNullability.AllowsNull(column)
        && PostgreSqlTypeNotation.IsAutoNumber(column.DataType);
}
