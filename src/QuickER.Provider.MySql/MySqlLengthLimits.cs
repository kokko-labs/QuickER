using System;
using System.Globalization;

namespace QuickER.Provider.MySql;

/// <summary>MySQL（InnoDB）の索引のキーと 1 行の長さ（<see cref="SyncDialectCapabilities.LengthLimits"/> の MySQL の答え）</summary>
/// <remarks>
/// <para>
/// キーの上限は列の合計に掛かり、超えると断られる（1071）。長さの頭と NULL の印は数えない。
/// </para>
/// <para>
/// キーの上限は、行の形式が <c>DYNAMIC</c>（既定）か <c>COMPRESSED</c> で、ページが 16 KB のときの値。<c>COMPACT</c>・<c>REDUNDANT</c> の表
/// （767 バイト）と小さいページのサーバーでは、これより短いキーも断られるが、取込は行の形式を持ち帰らないので計画は知らせない。
/// </para>
/// <para>
/// 行の上限（<see cref="MySqlTypeCatalog.MaxRowBytes"/>。超えると 1118）は、<c>char</c>・<c>varchar</c>・<c>binary</c>・<c>varbinary</c> だけを数える。
/// 数・日時・<c>text</c>・<c>blob</c> の列と、長さの頭・NULL の印は 0 とみなすので、合計が上限をわずかに下回る行は、断られても計画は知らせない。
/// </para>
/// </remarks>
internal static class MySqlLengthLimits
{
    /// <summary>キーの列の合計のバイト数の上限</summary>
    private const int MaxKeyBytes = 3072;

    /// <summary>10 進の 9 桁に満たない端数が占めるバイト数（添字は桁の数）</summary>
    private static readonly int[] DecimalRemainderBytes = [0, 1, 1, 2, 2, 3, 3, 4, 4];

    /// <summary>方言の宣言に渡す答え</summary>
    public static LengthLimits Declaration { get; } =
        new(MaxKeyBytes, MySqlTypeCatalog.MaxRowBytes, BytesOf, RowBytesOf);

    /// <summary>列が行の中で占めるバイト数（文字とバイト列の型だけ。ほかの型は 0）</summary>
    /// <param name="type">数える型</param>
    /// <param name="liveType">DB の今の型（足す列なら null）</param>
    /// <param name="liveOctetLength">DB の今の列の最大バイト数（取込の事実。無ければ null）</param>
    private static long RowBytesOf(string type, string? liveType, long? liveOctetLength) =>
        MySqlTypeWidening.Parts(type).Name is "char" or "varchar" or "binary" or "varbinary"
            ? BytesOf(type, liveType, liveOctetLength) ?? 0
            : 0;

    /// <summary>列がキーの中で占めるバイト数（知らない型と、長さだけの索引しか作れない <c>text</c>・<c>blob</c> は null）</summary>
    /// <param name="type">数える型</param>
    /// <param name="liveType">DB の今の型（足す列なら null）</param>
    /// <param name="liveOctetLength">DB の今の列の最大バイト数（取込の事実。無ければ null）</param>
    private static long? BytesOf(string type, string? liveType, long? liveOctetLength)
    {
        var parts = MySqlTypeWidening.Parts(type);
        var length = NumberOf(parts.Args);

        return parts.Name switch
        {
            "char" or "varchar" => length * BytesPerCharacter(parts, liveType, liveOctetLength),
            "binary" or "varbinary" => length,
            "tinyint" or "year" => 1,
            "smallint" => 2,
            "mediumint" or "date" => 3,
            "int" => 4,
            "bigint" or "double" => 8,
            "float" => parts.Args is null ? 4 : 8,
            "decimal" => DecimalBytes(parts.Args),
            "bit" => (length + 7) / 8,
            "time" => 3 + FractionBytes(length),
            "timestamp" => 4 + FractionBytes(length),
            "datetime" => 5 + FractionBytes(length),
            // 選択肢の数で決まる長さの、いちばん長い場合
            "enum" => 2,
            "set" => 8,
            _ => null,
        };
    }

    /// <summary>
    /// 1 文字の最大バイト数。文字集合の指定が DB の今の列と同じなら「今の最大バイト数 ÷ 今の長さ」、ほかは最大の値
    /// </summary>
    private static long BytesPerCharacter(
        TypeNotationParts parts,
        string? liveType,
        long? liveOctetLength
    )
    {
        if (
            liveType is null
            || liveOctetLength is not { } octets
            || MySqlTypeWidening.Parts(liveType) is not { Name: "char" or "varchar" } live
            || live.Tail != parts.Tail
            || NumberOf(live.Args) is not (> 0 and var length)
        )
        {
            return MySqlTypeCatalog.MaxBytesPerCharacter;
        }

        return octets % length == 0 ? octets / length : MySqlTypeCatalog.MaxBytesPerCharacter;
    }

    /// <summary><c>decimal</c> のバイト数（整数部と小数部を別に、9 桁ごとに 4 バイト）</summary>
    private static long? DecimalBytes(string? args)
    {
        if (
            args?.Split(',') is not [var p, var s]
            || NumberOf(p) is not { } precision
            || NumberOf(s) is not { } scale
            || scale > precision
        )
        {
            return null;
        }

        return PartBytes(precision - scale) + PartBytes(scale);

        static long PartBytes(long digits) => digits / 9 * 4 + DecimalRemainderBytes[digits % 9];
    }

    /// <summary>秒の小数部のバイト数（桁を省けば 0）</summary>
    private static long FractionBytes(long? digits) => ((digits ?? 0) + 1) / 2;

    /// <summary>引数 1 つの数（数でなければ null）</summary>
    private static long? NumberOf(string? args) =>
        long.TryParse(args, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
}
