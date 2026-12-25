using System.Collections.Generic;
using System.Linq;
using System.Text;
using QuickER.Model;
using QuickER.Platform;
using QuickER.Provider;

namespace QuickER.Provider.MySql;

/// <summary>カタログが正しく返さない列の定義の事実（<see cref="SchemaImportResult.ColumnRewriteCheck"/>）</summary>
/// <remarks>
/// <para>
/// enum・set の選択肢は、基本多言語面の外の文字が <c>?</c> で返る（<c>SHOW CREATE TABLE</c> も同じ）。本当の <c>?</c> と区別できないので、
/// <c>?</c> を含む選択肢の列は全部、書き直すと選択肢が壊れうる列に数える。図に本当の選択肢を書いた型の変更は、図の表記を書くので壊れない。
/// </para>
/// <para>
/// 既定値の式と生成列の式は、バイトを 1 文字ずつにして返る（<see cref="RestoreExpression"/> が戻す）。戻せない式を持つ列は、どの変更も
/// 式を書き直すので、全部の変更を数える。
/// </para>
/// </remarks>
/// <param name="members">選択肢に <c>?</c> を含む列（表・列・カタログが返した型の表記）</param>
/// <param name="expressions">元の式へ戻せない式を持つ列（表・列・カタログが返した式）</param>
public sealed class MySqlColumnRewriteCheck(
    IReadOnlyList<(string Table, string Column, string Definition)> members,
    IReadOnlyList<(string Table, string Column, string Definition)> expressions
) : IColumnRewriteCheck
{
    /// <inheritdoc/>
    public string? UnreadablePartOfTypeChange(
        string tableName,
        string columnName,
        string writtenType
    ) =>
        Find(expressions, tableName, columnName)
        ?? (writtenType.Contains('?') ? Find(members, tableName, columnName) : null);

    /// <inheritdoc/>
    public string? UnreadablePartOfRewrite(
        string tableName,
        string columnName,
        string? writtenType
    ) =>
        Find(expressions, tableName, columnName)
        ?? (
            writtenType is null ? Find(members, tableName, columnName)
            : HasUnreadableMembers(writtenType) || writtenType.Any(char.IsSurrogate) ? writtenType
            : null
        );

    /// <summary>カタログが返した型の表記に、本当の文字か分からない <c>?</c> があるか（型の表記で <c>?</c> を書けるのは選択肢だけ）</summary>
    public static bool HasUnreadableMembers(string type) => type.Contains('?');

    /// <summary>
    /// カタログが 1 バイト 1 文字にして返した式を、元の式へ戻す（1 バイトに収まらない文字があるか、UTF-8 として読めなければ <c>null</c>）
    /// </summary>
    /// <remarks>
    /// 同期スクリプトは同じ条件で、実行時に戻す（<see cref="MySqlSyncScriptBuilder"/>）。条件がずれると、計画が残した変更が実行時に止まる。
    /// </remarks>
    /// <param name="expression">カタログが返した式</param>
    public static string? RestoreExpression(string expression)
    {
        if (expression.Any(c => c > byte.MaxValue))
        {
            return null;
        }

        try
        {
            // 誤りのバイトを別の文字へ置き換えずに例外にする
            return TextEncodings.Utf8NoBom.GetString(Encoding.Latin1.GetBytes(expression));
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static string? Find(
        IReadOnlyList<(string Table, string Column, string Definition)> facts,
        string tableName,
        string columnName
    ) =>
        facts
            .FirstOrDefault(fact =>
                SchemaNames.AreSame(fact.Table, tableName)
                && SchemaNames.AreSame(fact.Column, columnName)
            )
            .Definition;
}
