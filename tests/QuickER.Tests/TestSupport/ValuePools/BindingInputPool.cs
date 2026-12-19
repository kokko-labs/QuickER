using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuickER.Tests.TestSupport.ValuePools;

/// <summary>
/// EditModel の入力の文字列のプール：画面の欄へ書く文字列の端（空・空白だけ・前後の空白・空白以外の空白類・ASCII の外の文字・変換できない文字列）と、
/// 型の値のプールの値を入力の書式にした文字列
/// </summary>
/// <remarks>
/// <para>
/// 入力の変換は、前後の空白類の除去（全角の空白・タブを含む）→ 空なら未入力 → 型の解析・Base64・値オブジェクトの検証の順に分岐する。
/// プールの値はその分岐の端で、どの変換にも同じ名前で置く（変換ごとに違うのは、正しい値と変換できない値だけ）。
/// </para>
/// <para>
/// 型の値は今のカルチャの書式で文字列にする（生成の setter は型の TryParse を今のカルチャで呼ぶ）。
/// </para>
/// </remarks>
public static class BindingInputPool
{
    /// <summary>空の入力</summary>
    public const string Empty = "input-empty";

    /// <summary>半角の空白だけの入力（除去すると空）</summary>
    public const string Blank = "input-blank";

    /// <summary>空白以外の空白類だけの入力（全角の空白とタブ。除去すると空）</summary>
    public const string OtherWhitespaceBlank = "input-other-whitespace-blank";

    /// <summary>変換できる入力</summary>
    public const string Valid = "input-valid";

    /// <summary>変換できる入力の前後に半角の空白を付けた入力</summary>
    public const string Padded = "input-padded";

    /// <summary>変換できる入力の前に全角の空白、後ろにタブを付けた入力</summary>
    public const string OtherWhitespacePadded = "input-other-whitespace-padded";

    /// <summary>ASCII の外の文字だけの入力（数・Base64 には変換できず、文字列にはそのまま入る）</summary>
    public const string NonAscii = "input-non-ascii";

    /// <summary>変換できない ASCII の入力</summary>
    public const string Unconvertible = "input-unconvertible";

    /// <summary>プールの値（宣言の順）</summary>
    /// <param name="valid">変換できる入力（前後に空白類を持たない）</param>
    /// <param name="unconvertible">変換できない ASCII の入力（どの入力も変換できる変換＝文字列では null）</param>
    /// <exception cref="ArgumentException">変換できる入力が空か、前後に空白類を持つ</exception>
    public static IReadOnlyList<PoolValue<string>> Around(string valid, string? unconvertible)
    {
        if (valid.Length == 0 || valid.Trim().Length != valid.Length)
        {
            throw new ArgumentException("空でなく前後に空白類を持たない入力でない", nameof(valid));
        }

        List<PoolValue<string>> values =
        [
            new(Empty, string.Empty, "空の入力（未入力＝確定値は null）"),
            new(Blank, "  ", "半角の空白だけの入力（前後の空白の除去で空になり、未入力と同じ）"),
            new(
                OtherWhitespaceBlank,
                TextEdges.IdeographicSpace + TextEdges.Tab,
                "全角の空白とタブだけの入力（除去が半角の空白だけだと空にならず、変換できない入力になる）"
            ),
            new(Valid, valid, "変換できる入力（確定値になる）"),
            new(
                Padded,
                " " + valid + " ",
                "前後に半角の空白を付けた入力（除去してから変換し、入力の欄は除去した値になる）"
            ),
            new(
                OtherWhitespacePadded,
                TextEdges.IdeographicSpace + valid + TextEdges.Tab,
                "前に全角の空白・後ろにタブを付けた入力（除去が半角の空白だけだと変換できない）"
            ),
            new(
                NonAscii,
                TextEdges.KanjiNihon,
                "ASCII の外の文字だけの入力（数・Base64 には変換できず、文字列はそのまま確定値になる）"
            ),
        ];

        if (unconvertible is not null)
        {
            values.Add(
                new(
                    Unconvertible,
                    unconvertible,
                    "変換できない ASCII の入力（変換のエラーになり、確定値は前のまま）"
                )
            );
        }

        return values;
    }

    /// <summary>型の値のプールの値を、今のカルチャの書式の入力にしたもの（名前と理由は元の値のまま）</summary>
    /// <typeparam name="T">値の型</typeparam>
    /// <param name="value">型の値のプールの値</param>
    public static PoolValue<string> Formatted<T>(PoolValue<T> value)
        where T : IFormattable =>
        new(value.Name, value.Value.ToString(null, CultureInfo.CurrentCulture), value.Why);

    /// <summary>長さちょうどのバイト列の Base64 の入力（バイトは 1 から始まる並び）</summary>
    /// <param name="length">バイト列の長さ</param>
    public static PoolValue<string> Base64OfLength(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        var bytes = new byte[length];

        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)(i + 1);
        }

        return new(
            $"input-base64-length-{length}",
            Convert.ToBase64String(bytes),
            "長さを決めたバイト列の Base64（列の長さちょうどと 1 つ長いもので、長さの検証の境目に当たる）"
        );
    }
}
