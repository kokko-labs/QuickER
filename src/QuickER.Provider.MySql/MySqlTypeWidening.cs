using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace QuickER.Provider.MySql;

/// <summary>
/// MySQL の列の型の変更（<c>MODIFY COLUMN</c>）が、行のある列でも必ず通ると型だけで言い切れるか
/// （<see cref="SyncDialectCapabilities.WidensType"/> の MySQL の答え）と、足した NOT NULL の列の埋め方
/// </summary>
/// <remarks>
/// <para>
/// MySQL は、入っている値が新しい型に入らなければ断る（1264・1265・1406 など）。どの値も入ると言い切れる組だけを真にし、測っていない組は
/// 偽（言い切れない）にする。
/// </para>
/// <para>
/// 文字集合を変えうる変更（括弧の後ろの指定が違う型）と、知らない語の付いた型への変更は言い切らない。<c>national</c> の綴りは、
/// 同期スクリプトが列の今の照合順序を保って <c>national</c> の付かない型で書くので、文字集合を変えない。
/// </para>
/// <para>
/// <c>date</c>・<c>datetime</c>・<c>timestamp</c> の型の変更は、桁を増やすだけでも言い切らない。使えない日付 <c>0000-00-00</c> を持つ列は、
/// 既定の設定が断る（1292）。
/// </para>
/// <para>
/// 新しい型の長さ・桁が方言の上限（<see cref="MySqlTypeCatalog.ExceedsLimits"/>）を超えれば、行の値に依らず断られるので言い切らない。
/// <c>varchar</c> の上限は <c>utf8mb4</c> の文字数で、1 文字が短い文字集合の列では、通る変更も言い切らない。
/// </para>
/// </remarks>
internal static partial class MySqlTypeWidening
{
    /// <summary>整数型の下限と上限（符号つき・符号なし）</summary>
    private static readonly Dictionary<
        string,
        (decimal Min, decimal Max, decimal UnsignedMax)
    > IntegerRanges = new(StringComparer.Ordinal)
    {
        ["tinyint"] = (sbyte.MinValue, sbyte.MaxValue, byte.MaxValue),
        ["smallint"] = (short.MinValue, short.MaxValue, ushort.MaxValue),
        ["mediumint"] = (-8388608, 8388607, 16777215),
        ["int"] = (int.MinValue, int.MaxValue, uint.MaxValue),
        ["bigint"] = (long.MinValue, long.MaxValue, ulong.MaxValue),
    };

    /// <summary>長さを書かない文字列・バイト列の型（系統ごとに、入る長さの順）</summary>
    private static readonly string[][] SizeOrders =
    [
        ["tinytext", "text", "mediumtext", "longtext"],
        ["tinyblob", "blob", "mediumblob", "longblob"],
    ];

    /// <summary>空間の型（<c>geometry</c> のほかは、どれも <c>geometry</c> に入る）</summary>
    private static readonly HashSet<string> SpatialTypes = new(StringComparer.Ordinal)
    {
        "geometry",
        "point",
        "linestring",
        "polygon",
        "multipoint",
        "multilinestring",
        "multipolygon",
        "geometrycollection",
        "geomcollection",
    };

    /// <summary>行のある表へ足した、既定値の無い NOT NULL の列の埋め方</summary>
    /// <remarks>
    /// <c>date</c>・<c>datetime</c> は使えない日付 <c>0000-00-00</c> を既定の設定が断り（1292）、空間の型は埋める値が無くて断られる。
    /// <c>timestamp</c> だけは断られずに <c>0000-00-00 00:00:00</c> で埋まる（設定によっては現在の日時）。
    /// </remarks>
    /// <param name="type">足す列の型</param>
    public static AddedNotNullColumnFill FillOfAddedNotNullColumn(string type)
    {
        var name = Parts(type).Name;

        return name switch
        {
            "date" or "datetime" => AddedNotNullColumnFill.Refused,
            "timestamp" => AddedNotNullColumnFill.UnusableDate,
            _ when SpatialTypes.Contains(name) => AddedNotNullColumnFill.Refused,
            _ => AddedNotNullColumnFill.TypeDefault,
        };
    }

    /// <summary>表の行を写し直すときに、使えない日付 <c>0000-00-00</c> を確かめ直して断りうる型か</summary>
    /// <param name="type">列の型</param>
    public static bool RevalidatesOnRowCopy(string type) =>
        Parts(type).Name is "date" or "datetime" or "timestamp";

    /// <summary>どの値も新しい型へ入ると言い切れるか</summary>
    /// <param name="oldType">DB の今の型</param>
    /// <param name="newType">変えた後の型</param>
    public static bool Widens(string oldType, string newType)
    {
        var (o, n) = (Parts(oldType), Parts(newType));

        if (MySqlTypeCatalog.ExceedsLimits(TypeNotationParts.Compose(n.Name, n.Args)))
        {
            return false;
        }

        if (
            TypeWidening.ShortensString(
                MySqlTypeNotation.Normalize(oldType),
                MySqlTypeNotation.Normalize(newType)
            ) is
            { } shortens
        )
        {
            return !shortens;
        }

        return WidensNumber(o, n)
            || o.Tail == n.Tail
                && (
                    WidensSize(o.Name, n.Name)
                    || WidensMembers(o, n)
                    || n.Name == "geometry" && SpatialTypes.Contains(o.Name)
                    || o.Name == n.Name
                        && n.Name is "bit" or "time"
                        && (DigitsOf(n.Args) ?? 0) >= (DigitsOf(o.Args) ?? 0)
                );
    }

    /// <summary>数値の型で、符号と桁のどちらも値を落とさないか（新しい型に符号の指定のほかの語が付いていれば、言い切らない）</summary>
    private static bool WidensNumber(TypeNotationParts o, TypeNotationParts n)
    {
        if (!HasOnlySign(n))
        {
            return false;
        }

        var oldUnsigned = IsUnsigned(o);
        var newUnsigned = IsUnsigned(n);

        if (
            IntegerRanges.TryGetValue(o.Name, out var oldRange)
            && IntegerRanges.TryGetValue(n.Name, out var newRange)
        )
        {
            return (newUnsigned ? 0 : newRange.Min) <= (oldUnsigned ? 0 : oldRange.Min)
                && (newUnsigned ? newRange.UnsignedMax : newRange.Max)
                    >= (oldUnsigned ? oldRange.UnsignedMax : oldRange.Max);
        }

        // 負の値は符号なしの型に入らない
        if (newUnsigned && !oldUnsigned)
        {
            return false;
        }

        return (o.Name, n.Name) switch
        {
            ("decimal", "decimal") => DecimalPattern().Match(o.Args ?? "")
                is { Success: true } oldDigits
                && DecimalPattern().Match(n.Args ?? "") is { Success: true } newDigits
                && Scale(newDigits) >= Scale(oldDigits)
                && Precision(newDigits) - Scale(newDigits)
                    >= Precision(oldDigits) - Scale(oldDigits),
            ("float", "double") => n.Args is null,
            // 同じ型のまま桁の指定を付けても縮めても、既にある値は確かめられない
            ("float", "float") or ("double", "double") => true,
            _ => false,
        };

        static int Precision(Match match) =>
            int.Parse(match.Groups["p"].Value, CultureInfo.InvariantCulture);

        static int Scale(Match match) =>
            int.Parse(match.Groups["s"].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>長さを書かない文字列・バイト列の型で、入る長さを下げないか</summary>
    private static bool WidensSize(string oldName, string newName) =>
        SizeOrders.Any(order =>
            Array.IndexOf(order, oldName) is >= 0 and var from
            && Array.IndexOf(order, newName) >= from
        );

    /// <summary><c>enum</c>・<c>set</c> で、今の選択肢が全部新しい側にあるか（値は番号でなく文字で写るので、並びは問わない）</summary>
    private static bool WidensMembers(TypeNotationParts o, TypeNotationParts n) =>
        o.Name == n.Name
        && n.Name is "enum" or "set"
        && Members(n).ToHashSet(StringComparer.Ordinal).IsSupersetOf(Members(o));

    /// <summary>値リストの選択肢（引用符つきの綴りのまま）</summary>
    private static IEnumerable<string> Members(TypeNotationParts parts) =>
        MemberPattern().Matches(parts.Args ?? "").Select(match => match.Value);

    /// <summary>後ろの語が、符号の指定（正規化した表記の <c>unsigned</c> と <c>unsigned zerofill</c>）だけか</summary>
    private static bool HasOnlySign(TypeNotationParts parts) =>
        parts.Tail is "" or "unsigned" or "unsigned zerofill";

    private static bool IsUnsigned(TypeNotationParts parts) =>
        parts.Tail.Contains("unsigned", StringComparison.Ordinal);

    private static int? DigitsOf(string? args) =>
        int.TryParse(args, NumberStyles.None, CultureInfo.InvariantCulture, out var digits)
            ? digits
            : null;

    /// <summary>正規化した表記を、小文字の型名・引数・小文字の後ろの語に分ける（括弧の無い数値の型の <c>unsigned</c> も後ろの語へ移す）</summary>
    internal static TypeNotationParts Parts(string type)
    {
        var normalized = MySqlTypeNotation.Normalize(type);
        var parts = TypeNotationParts.Split(normalized);

        if (parts is null)
        {
            return new TypeNotationParts(normalized.ToLowerInvariant(), null, "");
        }

        var name = parts.Name.ToLowerInvariant();
        var space = name.IndexOf(' ', StringComparison.Ordinal);

        return parts.Args is null && space >= 0
            ? new TypeNotationParts(name[..space], null, name[(space + 1)..])
            : new TypeNotationParts(name, parts.Args, parts.Tail.ToLowerInvariant());
    }

    // decimal の引数（正規化した後は、必ず精度とスケールの 2 つ）
    [GeneratedRegex(@"^(?<p>[0-9]{1,9}),(?<s>[0-9]{1,9})$", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalPattern();

    // 値リストの選択肢 1 つ
    [GeneratedRegex(@"'(?:[^']|'')*'", RegexOptions.CultureInvariant)]
    private static partial Regex MemberPattern();
}
