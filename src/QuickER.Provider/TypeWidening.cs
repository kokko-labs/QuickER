using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace QuickER.Provider;

/// <summary>
/// 列の型の変更が、どの値も新しい型へ入ると型だけで言い切れるかの証明のうち、方言をまたいで使う部分
/// </summary>
/// <remarks>
/// <para>
/// 方言の宣言（<see cref="SyncDialectCapabilities.WidensType"/>）がここから組み合わせる。言い切れない組は「言い切れない」と答え、計画は
/// 既存の行で断られうる文として名指しする（知らない型の組を黙って通さない）。
/// </para>
/// <para>どの関数も、方言の正規化（<see cref="SyncDialectCapabilities.NormalizeTypeNotation"/>）を通した表記を受ける。</para>
/// </remarks>
public static partial class TypeWidening
{
    /// <summary>
    /// 文字列・バイト列の長さ、整数の幅、数値・日時の精度のどれかで、広げるか同じと言い切れるか（型の名前だけで桁の意味が決まる方言の証明）
    /// </summary>
    /// <param name="oldType">DB の今の型</param>
    /// <param name="newType">変えた後の型</param>
    public static bool WidensCommonTypes(string oldType, string newType) =>
        ShortensString(oldType, newType) is false
        || WidensInteger(oldType, newType)
        || KeepsPrecision(oldType, newType);

    /// <summary>
    /// 同じ系統の文字列型どうしの変更なら長さを下げるか（系統が違うか文字列型でなければ null）
    /// </summary>
    /// <remarks>
    /// 系統は、固定長と可変長の文字列（<c>char</c> / <c>varchar</c> / <c>varchar2</c>）・各国語文字列（<c>nchar</c> / <c>nvarchar</c> /
    /// <c>nvarchar2</c>）・バイト列（<c>binary</c> / <c>varbinary</c> / <c>raw</c>）の 3 つ。Oracle の長さの単位語と括弧の後ろの指定が同じであること。
    /// </remarks>
    /// <param name="oldType">DB の今の型</param>
    /// <param name="newType">変えた後の型</param>
    public static bool? ShortensString(string oldType, string newType)
    {
        var o = StringLengthPattern().Match(oldType);
        var n = StringLengthPattern().Match(newType);

        if (
            !o.Success
            || !n.Success
            || StringFamily(o.Groups["base"].Value) != StringFamily(n.Groups["base"].Value)
            || !AreSameWord(o.Groups["unit"].Value, n.Groups["unit"].Value)
            || !AreSameWord(o.Groups["rest"].Value.Trim(), n.Groups["rest"].Value.Trim())
        )
        {
            return null;
        }

        return LengthOf(n) < LengthOf(o);

        // 文字列型の系統（固定長と可変長を同じ系統にまとめる）
        static string StringFamily(string baseName) =>
            baseName.ToUpperInvariant() switch
            {
                "CHAR" or "VARCHAR" or "VARCHAR2" => "char",
                "NCHAR" or "NVARCHAR" or "NVARCHAR2" => "nchar",
                _ => "binary",
            };

        // 文字列型の長さ（max は上限なし）
        static long LengthOf(Match match) =>
            AreSameWord(match.Groups["len"].Value, "max")
                ? long.MaxValue
                : long.Parse(match.Groups["len"].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>どちらも幅の決まった整数型で、幅を下げないか</summary>
    private static bool WidensInteger(string oldType, string newType) =>
        IntegerDigits(oldType) is { } oldDigits
        && IntegerDigits(newType) is { } newDigits
        && newDigits >= oldDigits;

    /// <summary>整数型の 10 進の桁（整数型でなければ null）</summary>
    private static int? IntegerDigits(string type) =>
        type.Trim().ToUpperInvariant() switch
        {
            "SMALLINT" or "INT2" => 5,
            "INT" or "INTEGER" or "INT4" => 10,
            "BIGINT" or "INT8" => 19,
            _ => null,
        };

    /// <summary>
    /// 同じ基本の名前の数値・日時の型で（括弧の後ろの指定も同じ）、精度・スケール・整数部の桁のどれも減らないか（精度なしは上限なしと読む）
    /// </summary>
    private static bool KeepsPrecision(string oldType, string newType)
    {
        var o = PrecisionTypePattern().Match(oldType);
        var n = PrecisionTypePattern().Match(newType);

        if (
            !o.Success
            || !n.Success
            || !AreSameWord(o.Groups["base"].Value, n.Groups["base"].Value)
            || !AreSameWord(o.Groups["rest"].Value.Trim(), n.Groups["rest"].Value.Trim())
        )
        {
            return false;
        }

        if (NumberOf(n, "p") is not { } newPrecision)
        {
            return true;
        }

        var oldScale = NumberOf(o, "s") ?? 0;
        var newScale = NumberOf(n, "s") ?? 0;

        return NumberOf(o, "p") is { } oldPrecision
            && newPrecision >= oldPrecision
            && newScale >= oldScale
            && newPrecision - newScale >= oldPrecision - oldScale;
    }

    /// <summary>一致した組の数（組が無いか、数でなければ null）</summary>
    private static int? NumberOf(Match match, string group) =>
        int.TryParse(
            match.Groups[group].Value,
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out var number
        )
            ? number
            : null;

    private static bool AreSameWord(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>長さ（数か <c>max</c>）を持つ文字列型の表記（基本の型・長さ・Oracle の単位語・括弧の後ろの指定）</summary>
    [GeneratedRegex(
        @"^\s*(?<base>char|varchar|nchar|nvarchar|binary|varbinary|varchar2|nvarchar2|raw)\s*\(\s*(?<len>[0-9]+|max)\s*(?<unit>char|byte)?\s*\)(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline
    )]
    internal static partial Regex StringLengthPattern();

    /// <summary>精度を持つ数値・日時の型の表記（基本の型・精度・スケール・括弧の後ろの指定）</summary>
    [GeneratedRegex(
        @"^\s*(?<base>numeric|decimal|dec|timestamp|time|datetimeoffset|datetime2|datetime)\s*(?:\(\s*(?<p>[0-9]+)\s*(?:,\s*(?<s>-?[0-9]+)\s*)?\))?(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline
    )]
    private static partial Regex PrecisionTypePattern();
}
