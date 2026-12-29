using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期スクリプトの静的な規則 Q1：修飾の無い表の名前を書く文が無い（SQL Server・PostgreSQL。DB にもうある表にも、同期が作る表にも、
/// 既定のスキーマを付けて書く）
/// </summary>
/// <remarks>
/// <para>
/// 修飾の無い名前は、接続の利用者の既定のスキーマ（PostgreSQL は <c>search_path</c>）に先に着く。取込は SQL Server なら <c>dbo</c>、
/// PostgreSQL なら <c>public</c> の表だけを修飾の無い名前で返すので、既定のスキーマがほかにある利用者が修飾の無い文を流すと、比べた表と
/// 違う同じ名前の表を変えるか、作った表が次の比較で図と合わない（SQL Server では図に無い表に見え、PostgreSQL では取込が返さない）。
/// 総当たりの DB は既定のスキーマが <c>dbo</c>・<c>public</c> なので、結果からは見えない。
/// </para>
/// <para>
/// 名前が現れた所は、列・制約の位置と分かるものを除いて、どれも表を指すとみなす（知らない書き方は違反の側へ倒す）。
/// 期待のスキーマは製品の宣言（<c>UnqualifiedTableSchema</c>）から引かず、ここに値で書く。
/// </para>
/// </remarks>
internal static class SyncPlanTableQualification
{
    /// <summary>規則 Q1 の違反の頭</summary>
    public const string Prefix = "static Q1:";

    /// <summary>方言ごとの、取込が修飾の無い名前で返す表のスキーマ（ほかの 3 方言は図がスキーマの名前を持たないので見ない）</summary>
    private static string? SchemaOf(string dialect) =>
        dialect switch
        {
            DialectNames.SqlServer => "dbo",
            DialectNames.PostgreSql => "public",
            _ => null,
        };

    /// <summary>
    /// 名前の直前がこの形で終わるなら、その名前は列か制約（<c>COMMENT ON COLUMN</c> の直後だけは表）
    /// </summary>
    private static readonly Regex ColumnOrConstraintBefore = new(
        @"(?:(?<!COMMENT ON )\bCOLUMN |\bCONSTRAINT (?:IF EXISTS )?|\bADD |\bFOR |\bUSING |\(|\([^()]*, |(?:^|\n) {4})$",
        RegexOptions.CultureInvariant
    );

    /// <summary>計画と、その同期スクリプトの違反を返す</summary>
    /// <param name="dialect">方言名（能力の組の名前なら違反なし）</param>
    /// <param name="script">同期スクリプト</param>
    /// <param name="liveTables">DB の今の表（取込が返した名前）</param>
    /// <param name="plan">計画（作る表の名前を読む）</param>
    /// <param name="tableSchema">図のスキーマの名前（指定が無ければ null）</param>
    public static IEnumerable<string> Problems(
        string dialect,
        string script,
        IEnumerable<Entity> liveTables,
        SyncPlan plan,
        string? tableSchema
    ) =>
        Problems(
            dialect,
            script,
            liveTables,
            plan.Steps.OfType<CreateTableStep>().Select(step => step.TableName),
            tableSchema
        );

    /// <summary>同期スクリプトの違反を返す</summary>
    /// <param name="dialect">方言名（能力の組の名前なら違反なし）</param>
    /// <param name="script">同期スクリプト</param>
    /// <param name="liveTables">DB の今の表（取込が返した名前）</param>
    /// <param name="createdTables">同期が作る表の、図の綴りの名前</param>
    /// <param name="tableSchema">図のスキーマの名前（指定が無ければ null）</param>
    public static IEnumerable<string> Problems(
        string dialect,
        string script,
        IEnumerable<Entity> liveTables,
        IEnumerable<string> createdTables,
        string? tableSchema
    )
    {
        if (SchemaOf(dialect) is not { } defaultSchema)
        {
            yield break;
        }

        var schema = tableSchema ?? defaultSchema;

        // 作る表の名前をスクリプトの CREATE TABLE から拾うと、その文の書き方を読み違えたときに表ごと見失うので、計画の文から受け取る
        var allNames = liveTables
            .Select(t => t.TableName)
            .Concat(createdTables)
            .Select(name => name.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var names = allNames.Where(name => name.Length > 0 && !name.Contains('.')).ToList();

        foreach (var table in names)
        {
            var quoted = Quote(dialect, table);

            // 図のスキーマの指定があるとき、修飾の無い表を方言の既定のスキーマで書くと、同じ名前の別の表へ当たる
            var wrongSchema =
                schema != defaultSchema
                && !allNames.Contains($"{defaultSchema}.{table}", StringComparer.OrdinalIgnoreCase)
                    ? Quote(dialect, defaultSchema) + "."
                    : null;

            // 動的 SQL の文字列リテラルの中では ' が二重になる
            foreach (var form in new[] { quoted, Literal(quoted) }.Distinct(StringComparer.Ordinal))
            {
                foreach (var at in Occurrences(script, form))
                {
                    var before = script[Math.Max(0, at - 400)..at];

                    if (
                        wrongSchema is not null
                        && before.EndsWith(wrongSchema, StringComparison.Ordinal)
                    )
                    {
                        yield return $"{Prefix} the script refers to {defaultSchema}.{table} instead of {schema}.{table}: {LineAt(script, at)}";
                    }

                    if (!before.EndsWith('.') && !ColumnOrConstraintBefore.IsMatch(before))
                    {
                        yield return $"{Prefix} the script refers to the table {schema}.{table} without its schema: {LineAt(script, at)}";
                    }
                }
            }

            // SQL Server の説明の文は、スキーマと表を文字列の引数に分けて渡す
            foreach (var at in Occurrences(script, $"@level1name=N'{Literal(table)}'"))
            {
                var line = LineAt(script, at);

                if (!line.Contains($"@level0name=N'{schema}'", StringComparison.Ordinal))
                {
                    yield return $"{Prefix} the description statement refers to the table {schema}.{table} without its schema: {line}";
                }
            }
        }
    }

    private static string Quote(string dialect, string name) =>
        dialect == DialectNames.SqlServer
            ? $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]"
            : $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private static string Literal(string text) => text.Replace("'", "''", StringComparison.Ordinal);

    private static IEnumerable<int> Occurrences(string script, string text)
    {
        for (
            var at = script.IndexOf(text, StringComparison.Ordinal);
            at >= 0;
            at = script.IndexOf(text, at + text.Length, StringComparison.Ordinal)
        )
        {
            yield return at;
        }
    }

    private static string LineAt(string script, int at)
    {
        var start = script.LastIndexOf('\n', Math.Max(0, at - 1)) + 1;
        var end = script.IndexOf('\n', at);

        return script[start..(end < 0 ? script.Length : end)].Trim();
    }
}
