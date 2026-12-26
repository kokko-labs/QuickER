using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace QuickER.Provider.Oracle;

/// <summary>
/// Oracle の列の型の変更（<c>MODIFY</c>）が、行のある列でも必ず通ると型だけで言い切れるか
/// （<see cref="SyncDialectCapabilities.WidensType"/> の Oracle の答え）
/// </summary>
/// <remarks>
/// <para>
/// 数・日時・期間の変更は、入っている値を見ずに型だけで断る（ORA-01440・ORA-30082・ORA-01439）。文字列とバイト列は入っている値で断る
/// （ORA-01441）。どの答えも実 DB で測った組だけを真にし、測っていない組は偽（言い切れない）にする。
/// </para>
/// <para>
/// 各国語の文字の型の長さは UTF-16 の単位で数える。<c>CHAR</c> と <c>VARCHAR2</c> からの変更は、バイトの長さからは数を下げなければ、文字の
/// 長さからは 2 倍以上なら言い切る（1 文字は、単位の数が UTF-8 のバイト数を超えず、多くて 2 単位）。可変長から固定長への変更
/// （<c>VARCHAR2</c> → <c>NCHAR</c>）は言い切らない。
/// </para>
/// <para>
/// 新しい型の長さ・桁が方言の上限（<see cref="OracleTypeCatalog.ExceedsLimits"/>）を超えれば、行の値に依らず断られるので言い切らない。
/// 上限は <c>MAX_STRING_SIZE = STANDARD</c> の値で、広げた設定の DB では、通る変更も言い切らない。
/// </para>
/// </remarks>
internal static partial class OracleTypeWidening
{
    /// <summary>精度の <c>*</c> を、変える前の列の側で読む桁</summary>
    private const int MaxNumberPrecision = 38;

    /// <summary>どの値も新しい型へ入ると言い切れるか</summary>
    /// <param name="oldType">DB の今の型</param>
    /// <param name="newType">変えた後の型</param>
    public static bool Widens(string oldType, string newType)
    {
        var o = OracleTypeNotation.Normalize(oldType);
        var n = OracleTypeNotation.Normalize(newType);

        return !OracleTypeCatalog.ExceedsLimits(n)
            && (
                WidensString(o, n)
                || WidensToNational(o, n)
                || WidensNumber(o, n)
                || WidensTime(o, n)
                || WidensInterval(o, n)
            );
    }

    /// <summary>同じ系統の文字列・バイト列で長さを下げないか（バイトの長さから文字の長さへは、数を下げなければ広がる）</summary>
    private static bool WidensString(string oldType, string newType)
    {
        if (TypeWidening.ShortensString(oldType, newType) is { } shortens)
        {
            return !shortens;
        }

        var o = CharacterPattern().Match(oldType);
        var n = CharacterPattern().Match(newType);

        return o.Success
            && n.Success
            && !o.Groups["unit"].Success
            && n.Groups["unit"].Success
            && NumberOf(n, "n") >= NumberOf(o, "n");
    }

    /// <summary>
    /// 文字の型を、どの値も入る長さの各国語の文字の型にするか（長さは UTF-16 の単位。可変長から固定長への変更は偽）
    /// </summary>
    private static bool WidensToNational(string oldType, string newType)
    {
        var o = CharacterPattern().Match(oldType);
        var n = NationalPattern().Match(newType);

        return o.Success
            && n.Success
            && (o.Groups["fixed"].Success || !n.Groups["fixed"].Success)
            && NumberOf(n, "n") >= (o.Groups["unit"].Success ? 2 : 1) * NumberOf(o, "n");
    }

    /// <summary>数の型で、整数部の桁とスケールのどちらも減らないか</summary>
    /// <remarks>
    /// 精度の <c>*</c> は、変える前の側では 38 桁、変えた後の側では上限なしと読む。引数の無い <c>NUMBER</c> は、変えた後の側ならどの数も入り、
    /// 変える前の側なら引数の無い <c>NUMBER</c> だけに入る。<c>FLOAT</c> は 2 進の精度を比べる。
    /// </remarks>
    private static bool WidensNumber(string oldType, string newType)
    {
        var oldFloat = FloatPattern().Match(oldType);
        var newFloat = FloatPattern().Match(newType);

        if (oldFloat.Success && newFloat.Success)
        {
            return NumberOf(newFloat, "p") >= NumberOf(oldFloat, "p");
        }

        var o = NumberPattern().Match(oldType);
        var n = NumberPattern().Match(newType);

        if (!n.Success || (!o.Success && !oldFloat.Success))
        {
            return false;
        }

        if (!n.Groups["p"].Success)
        {
            return true;
        }

        if (oldFloat.Success || !o.Groups["p"].Success)
        {
            return false;
        }

        var oldScale = NumberOf(o, "s");
        var newScale = NumberOf(n, "s");
        var oldPrecision = o.Groups["p"].Value == "*" ? MaxNumberPrecision : NumberOf(o, "p");

        return newScale >= oldScale
            && (
                n.Groups["p"].Value == "*" || NumberOf(n, "p") - newScale >= oldPrecision - oldScale
            );
    }

    /// <summary><c>TIMESTAMP</c> で時間帯の語が同じまま桁を下げないか、<c>DATE</c> を時間帯の無い <c>TIMESTAMP</c> にするか</summary>
    private static bool WidensTime(string oldType, string newType)
    {
        var o = TimestampPattern().Match(oldType);
        var n = TimestampPattern().Match(newType);

        if (!n.Success)
        {
            return false;
        }

        return o.Success
            ? AreSameWord(o.Groups["zone"].Value, n.Groups["zone"].Value)
                && NumberOf(n, "p") >= NumberOf(o, "p")
            : AreSameWord(oldType, "DATE") && n.Groups["zone"].Value.Length == 0;
    }

    /// <summary>同じ種類の <c>INTERVAL</c> で、どの桁も下げないか</summary>
    private static bool WidensInterval(string oldType, string newType)
    {
        var o = IntervalPattern().Match(oldType);
        var n = IntervalPattern().Match(newType);

        return o.Success
            && n.Success
            && o.Groups["s"].Success == n.Groups["s"].Success
            && NumberOf(n, "p") >= NumberOf(o, "p")
            && NumberOf(n, "s") >= NumberOf(o, "s");
    }

    /// <summary>一致した組の数（組が無ければ 0）</summary>
    private static int NumberOf(Match match, string group) =>
        match.Groups[group].Success
            ? int.Parse(
                match.Groups[group].Value,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture
            )
            : 0;

    private static bool AreSameWord(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // CHAR(n) / VARCHAR2(n) と、文字で数える CHAR(n CHAR) / VARCHAR2(n CHAR)
    [GeneratedRegex(
        @"^(?:(?<fixed>CHAR)|VARCHAR2)\((?<n>[0-9]{1,9})(?<unit> CHAR)?\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex CharacterPattern();

    // NCHAR(n) / NVARCHAR2(n)
    [GeneratedRegex(
        @"^(?:(?<fixed>NCHAR)|NVARCHAR2)\((?<n>[0-9]{1,9})\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex NationalPattern();

    // NUMBER / NUMBER(p) / NUMBER(p,s) / NUMBER(*,s)
    [GeneratedRegex(
        @"^NUMBER(?:\((?<p>[0-9]{1,9}|\*)(?:,(?<s>[+-]?[0-9]{1,9}))?\))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex NumberPattern();

    // FLOAT(p)
    [GeneratedRegex(
        @"^FLOAT\((?<p>[0-9]{1,9})\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex FloatPattern();

    // TIMESTAMP(p) と、時間帯の語（無ければ空）
    [GeneratedRegex(
        @"^TIMESTAMP\((?<p>[0-9]{1,9})\)(?<zone>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex TimestampPattern();

    // INTERVAL DAY(p) TO SECOND(s) / INTERVAL YEAR(p) TO MONTH
    [GeneratedRegex(
        @"^INTERVAL (?:DAY\((?<p>[0-9])\) TO SECOND\((?<s>[0-9])\)|YEAR\((?<p>[0-9])\) TO MONTH)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex IntervalPattern();
}
