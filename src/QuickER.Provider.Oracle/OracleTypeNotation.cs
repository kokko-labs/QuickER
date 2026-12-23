using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace QuickER.Provider.Oracle;

/// <summary>
/// Oracle の型表記を「その表記で宣言した列を取り込むと返る表記」へ寄せる
/// </summary>
/// <remarks>
/// <para>
/// Oracle は宣言の綴りをそのまま保存しない。<c>user_tab_cols</c> から読めるのは型名と精度・スケール・長さで、
/// 取込（<see cref="OracleSchemaImporter.FormatDataType"/>）はそこから表記を組み立て直す。そのため同じ型の
/// 別の綴り（<c>TIMESTAMP</c> と <c>TIMESTAMP(6)</c>、<c>INTEGER</c> と <c>NUMBER(*,0)</c>）を図に書くと、
/// 取り込んだ表記と食い違い、適用しても消えない <c>ALTER COLUMN</c> が差分に出続ける。
/// </para>
/// <para>
/// 表記を型名・引数・括弧の後ろの語へ 1 回だけ分けてから（分け方と空白のそろえ方は <see cref="TypeNotationParts"/>）、次の規則を当てる。
/// いずれも既定値の補い・省略と、DB が覚えていない別名の置き換えで、意味は変わらない。
/// </para>
/// <list type="bullet">
///   <item>型名の別名は <see cref="TypeNameAliases"/> の名前と引数にする（<see cref="ResolveAlias"/>）</item>
///   <item><c>TIMESTAMP</c>（<c>WITH TIME ZONE</c> / <c>WITH LOCAL TIME ZONE</c> を含む）の精度なし → <c>(6)</c>（既定の小数秒の桁数）</item>
///   <item><c>NUMBER(p,0)</c> → <c>NUMBER(p)</c>（スケール 0 は精度だけの宣言と区別して保存されない）</item>
///   <item><c>NUMBER(*)</c> → <c>NUMBER</c>（精度もスケールも持たない＝素の <c>NUMBER</c> と同じ）</item>
///   <item><c>FLOAT</c> → <c>FLOAT(126)</c>（既定の 2 進精度）</item>
///   <item>長さの無い <c>CHAR</c> / <c>NCHAR</c> → <c>(1)</c></item>
///   <item><c>CHAR(n BYTE)</c> / <c>VARCHAR2(n BYTE)</c> → <c>(n)</c>（<c>NLS_LENGTH_SEMANTICS</c> の既定。<c>CHAR</c> の単位語は
///   長さの意味が違うので残す）</item>
///   <item><c>INTERVAL</c> の省いた桁 → 年・日は <c>(2)</c>、秒は <c>(6)</c></item>
/// </list>
/// <para>
/// 照合は大文字小文字を区別しない。規則で書き換えた表記は大文字で返し（取込は大文字で返す）、ほかの表記は綴りを変えずに空白だけを
/// そろえる。型名・引数・後ろの語へ分けられない表記（区切り識別子など）は前後の空白を落とすだけにする。
/// </para>
/// <para>
/// 取込もこの関数を通す（<see cref="OracleSchemaImporter.FormatDataType"/>）ので、取込の出力は不動点になる。
/// 選択肢・<c>TryFormat</c> の全表記・別名の表の全部が取込と一致することは <c>OracleTypeNotationIntegrationTests</c> が
/// 実 DB で固定する。
/// </para>
/// </remarks>
public static partial class OracleTypeNotation
{
    /// <summary>精度なし・スケール 0 の <c>NUMBER</c> の引数</summary>
    private const string IntegerArgs = "*,0";

    /// <summary>
    /// 型名の別名と、その別名が指す型の名前・引数を省いたときの引数の対応（引数を省いた形が別の意味を持たなければ null）
    /// </summary>
    /// <remarks>
    /// 型カタログ・型マッパー・正規化は、別名をこの表だけから引く（<see cref="ResolveAlias"/>）。照合は大文字小文字を区別しない。
    /// </remarks>
    public static IReadOnlyDictionary<
        string,
        (string Name, string? DefaultArgs)
    > TypeNameAliases { get; } =
        new Dictionary<string, (string Name, string? DefaultArgs)>(StringComparer.OrdinalIgnoreCase)
        {
            ["INTEGER"] = ("NUMBER", IntegerArgs),
            ["INT"] = ("NUMBER", IntegerArgs),
            ["SMALLINT"] = ("NUMBER", IntegerArgs),
            ["DECIMAL"] = ("NUMBER", IntegerArgs),
            ["NUMERIC"] = ("NUMBER", IntegerArgs),
            ["DEC"] = ("NUMBER", IntegerArgs),
            ["REAL"] = ("FLOAT", "63"),
            ["DOUBLE PRECISION"] = ("FLOAT", "126"),
            ["VARCHAR"] = ("VARCHAR2", null),
            ["CHARACTER VARYING"] = ("VARCHAR2", null),
            ["CHAR VARYING"] = ("VARCHAR2", null),
            ["CHARACTER"] = ("CHAR", null),
            ["NATIONAL CHARACTER"] = ("NCHAR", null),
            ["NATIONAL CHAR"] = ("NCHAR", null),
            ["NATIONAL CHARACTER VARYING"] = ("NVARCHAR2", null),
            ["NATIONAL CHAR VARYING"] = ("NVARCHAR2", null),
            ["NCHAR VARYING"] = ("NVARCHAR2", null),
            ["LONG VARCHAR"] = ("LONG", null),
        };

    /// <summary>型表記の空白をそろえ、型名の別名を解決する（別名でなければ空白をそろえただけの表記）</summary>
    /// <remarks>
    /// 省いた長さは補わない（<c>CHARACTER</c> は <c>CHAR</c>）。型マッパーと型カタログが、長さを書いていない列に長さを読まないため。
    /// </remarks>
    /// <param name="dataType">型表記</param>
    internal static string ResolveAlias(string dataType) =>
        TypeNotationParts.Split(dataType) is { } parts
            ? ResolveAlias(parts).Compose()
            : dataType.Trim();

    /// <summary>分けた型表記の型名の別名を解決する</summary>
    private static TypeNotationParts ResolveAlias(TypeNotationParts parts) =>
        TypeNameAliases.TryGetValue(parts.Name, out var alias)
            ? parts with
            {
                Name = alias.Name,
                // 精度の * は省いたのと同じ（DECIMAL(*) は DECIMAL と同じ NUMBER(*,0)。別名でない NUMBER(*) は素の NUMBER）
                Args = parts.Args is null or "*" ? alias.DefaultArgs ?? parts.Args : parts.Args,
            }
            : parts;

    /// <summary>型表記を取込が返す表記へ寄せる</summary>
    /// <param name="dataType">図・型の選択肢・<c>TryFormat</c>・取込のいずれかの型表記</param>
    /// <returns>取込が返す表記（当てはまる規則が無ければ空白だけをそろえた表記）</returns>
    public static string Normalize(string dataType)
    {
        // 区間は括弧を 2 つ持てるので、1 組の括弧に分ける前に読む
        if (DayToSecondPattern().Match(dataType) is { Success: true } daySecond)
        {
            return $"INTERVAL DAY({DigitsOr(daySecond, "2")}) TO SECOND({DigitsOr(daySecond, "6", "s")})";
        }

        if (YearToMonthPattern().Match(dataType) is { Success: true } yearMonth)
        {
            return $"INTERVAL YEAR({DigitsOr(yearMonth, "2")}) TO MONTH";
        }

        if (TypeNotationParts.Split(dataType) is not { } spelled)
        {
            return dataType.Trim();
        }

        var parts = ResolveAlias(spelled);
        var args = parts.Args;
        // 時間帯の語は括弧の後ろにあっても型名に数える
        var name = TypeNotationParts.Compose(parts.Name, null, parts.Tail).ToUpperInvariant();

        return name switch
        {
            "TIMESTAMP" or "TIMESTAMP WITH TIME ZONE" or "TIMESTAMP WITH LOCAL TIME ZONE" =>
                $"TIMESTAMP({args ?? "6"}){name["TIMESTAMP".Length..]}",
            "NUMBER" when args == "*" => name,
            "NUMBER" when args is not null => args != IntegerArgs
            && args.EndsWith(",0", StringComparison.Ordinal)
                ? $"{name}({args[..^2]})"
                : $"{name}({args})",
            "FLOAT" when args is null => $"{name}(126)",
            "CHAR" or "NCHAR" when args is null => $"{name}(1)",
            "CHAR"
            or "VARCHAR2" when ByteLengthPattern().Match(args ?? "") is { Success: true } length =>
                $"{name}({length.Groups["n"].Value})",
            _ => parts.Compose(),
        };

        static string DigitsOr(Match match, string omitted, string group = "p") =>
            match.Groups[group].Success ? match.Groups[group].Value : omitted;
    }

    // INTERVAL DAY [(p)] TO SECOND [(s)]（大文字小文字・空白の量を問わない）
    [GeneratedRegex(
        @"^\s*INTERVAL\s+DAY(?:\s*\(\s*(?<p>[0-9])\s*\)\s*|\s+)TO\s+SECOND\s*(?:\(\s*(?<s>[0-9])\s*\)\s*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex DayToSecondPattern();

    // INTERVAL YEAR [(p)] TO MONTH（大文字小文字・空白の量を問わない）
    [GeneratedRegex(
        @"^\s*INTERVAL\s+YEAR(?:\s*\(\s*(?<p>[0-9])\s*\)\s*|\s+)TO\s+MONTH\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex YearToMonthPattern();

    // バイト数で数える長さ（空白をそろえた後の引数）
    [GeneratedRegex(
        @"^(?<n>[0-9]+) BYTE$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex ByteLengthPattern();
}
