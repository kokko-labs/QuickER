using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using QuickER.Provider;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>組の図の DDL（DB が値を作る列だけ、試験用の定義へ書き換える）</summary>
/// <remarks>
/// <para>
/// 図は計算の式と採番の定義を持たないので、製品の DDL はその列を普通の列として作る。DB が値を作る列の組は、製品の DDL の対象の列の
/// 1 行だけを式か採番つきの定義へ書き換えて流す（製品の DDL をそのまま流した組ではない。
/// <see cref="ColumnTypeRoleNotGenerated"/> の <c>database-made-column-from-diagram-ddl</c>）。
/// </para>
/// <para>
/// 採番の役割の綴り（<see cref="ColumnTypeSpelling.Identity"/>）が PostgreSQL の <c>serial</c> の仲間の組は、型の綴りだけで DB が
/// 採番するので、製品の DDL をそのまま流す。
/// </para>
/// </remarks>
internal static class ColumnTypeRoleSchema
{
    /// <summary>列の定義の行（制約の行は引用符で始まらない）</summary>
    private static readonly Regex ColumnLine = new(
        "^(?<indent>[ \t]*)\"(?<name>[^\"]+)\" (?<type>[^\r\n]*?)(?: NOT)?(?: NULL)?(?<comma>,?)[ \t]*(?=\r?$)",
        RegexOptions.Multiline | RegexOptions.CultureInvariant
    );

    /// <summary>SQLite の DDL</summary>
    /// <param name="generator">SQLite の DDL の生成器</param>
    /// <param name="cell">組</param>
    public static string ForSqlite(IDdlGenerator generator, ColumnRoleCell cell)
    {
        var ddl = WithOtherComputed(generator.Build(ColumnRoleGrid.Diagram(cell)), cell);

        return cell.Role.ValueSource == ColumnValueSource.Computed
            ? Replace(
                ddl,
                ColumnRoleGrid.ValueColumn,
                type => ComputedDefinition(cell, type, SqliteLiteral)
            )
            : ddl;
    }

    /// <summary>PostgreSQL の DDL</summary>
    /// <param name="generator">PostgreSQL の DDL の生成器</param>
    /// <param name="cell">組</param>
    public static string ForPostgreSql(IDdlGenerator generator, ColumnRoleCell cell)
    {
        var ddl = WithOtherComputed(generator.Build(ColumnRoleGrid.Diagram(cell)), cell);

        return cell.Role.ValueSource switch
        {
            ColumnValueSource.Computed => Replace(
                ddl,
                ColumnRoleGrid.ValueColumn,
                type => ComputedDefinition(cell, type, value => PostgreSqlLiteral(type, value))
            ),
            ColumnValueSource.Identity when !IsSerial(cell.Spelling) => Replace(
                ddl,
                ColumnRoleGrid.ValueColumn,
                type => $"{type} GENERATED ALWAYS AS IDENTITY NOT NULL"
            ),
            _ => ddl,
        };
    }

    /// <summary>採番の役割の綴りが、型の綴りだけで DB が採番する <c>serial</c> の仲間か</summary>
    private static bool IsSerial(ColumnTypeSpelling spelling) =>
        spelling.Identity is { } identity && identity.EndsWith("serial", StringComparison.Ordinal);

    /// <summary>別の計算列を持つ役割では、その列を行番号から決まる式へ書き換える</summary>
    private static string WithOtherComputed(string ddl, ColumnRoleCell cell) =>
        cell.Role.HasOtherComputed
            ? Replace(
                ddl,
                ColumnRoleGrid.OtherComputedColumn,
                type =>
                    $"{type} GENERATED ALWAYS AS (\"{ColumnRoleGrid.RowNumberColumn}\" * 10) STORED NOT NULL"
            )
            : ddl;

    private static string ComputedDefinition(
        ColumnRoleCell cell,
        string type,
        Func<object, string> literal
    )
    {
        var values = ColumnTypeRoleValues.Of(cell);

        return $"{type} GENERATED ALWAYS AS (CASE \"{ColumnRoleGrid.RowNumberColumn}\" WHEN 1 THEN "
            + $"{literal(values.ComputedAt(1))} ELSE {literal(values.ComputedAt(2))} END) STORED NOT NULL";
    }

    private static string Replace(string ddl, string column, Func<string, string> definition)
    {
        var lines = ColumnLine.Matches(ddl).Count(match => match.Groups["name"].Value == column);

        return lines == 1
            ? ColumnLine.Replace(
                ddl,
                match =>
                    match.Groups["name"].Value == column
                        ? $"{match.Groups["indent"].Value}\"{column}\" {definition(match.Groups["type"].Value)}{match.Groups["comma"].Value}"
                        : match.Value
            )
            : throw new InvalidOperationException(
                $"列 {column} の定義の行が {lines} 個（ちょうど 1 つに決まること）:\n{ddl}"
            );
    }

    /// <summary>SQLite のドライバが値を保存するときと同じ形のリテラル（ドライバが受けない型は綴りの文字列）</summary>
    private static string SqliteLiteral(object value)
    {
        if (!IsStorable(value))
        {
            return $"'{ColumnTypeRoleValues.Text(value)}'";
        }

        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT quote($value)";
        command.Parameters.AddWithValue("$value", value);

        return (string)command.ExecuteScalar()!;
    }

    private static bool IsStorable(object value) =>
        value is byte[] || value.GetType().Namespace == nameof(System) && value is not Array;

    private static string PostgreSqlLiteral(string type, object value)
    {
        var text = value switch
        {
            byte[] bytes => $"\\x{Convert.ToHexString(bytes)}",
            int[] numbers => $"{{{string.Join(",", numbers)}}}",
            DateTime time => time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            DateTimeOffset time => time.ToString(
                "yyyy-MM-dd HH:mm:sszzz",
                CultureInfo.InvariantCulture
            ),
            _ => ColumnTypeRoleValues.Text(value),
        };

        return $"'{text}'::{type}";
    }
}
