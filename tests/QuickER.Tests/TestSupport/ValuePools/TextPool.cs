using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.TestSupport.ValuePools;

/// <summary>
/// 文字列の値のプール：長さを宣言した列の行に当たる ASCII の値・列の長さちょうどの値・列の長さより 1 文字長い値・ASCII の外の文字を含む値
/// </summary>
/// <remarks>
/// <para>
/// 列の長さちょうどの値（<see cref="ExactLengthOf"/>）は、列の長さより 1 文字長い値の先頭の部分と同じ文字列で、シードの行に置くと、長い値を列の長さで
/// 切ったときだけその行に当たる。ASCII の外の文字を含む値は <see cref="TextEdges.KanjiNihon"/>（Unicode でない列で <c>??</c> に化ける）。
/// </para>
/// <para>末尾の空白で終わる値は置かない（方言ごとの照合順序が末尾の空白を無視するかで答えが割れる。docs/code-generation-queries.md「Letter case, whitespace, and date parts」）。</para>
/// </remarks>
public static class TextPool
{
    /// <summary>列の行に当たる ASCII の値（列の長さより短い）</summary>
    public const string AsciiHit = "text-ascii-hit";

    /// <summary>列の長さちょうどの ASCII の値（長さの判定の境目。シードの行に当たる）</summary>
    public const string ExactLength = "text-exact-length";

    /// <summary>列の長さより 1 文字長い ASCII の値（先頭の列の長さの文字は <see cref="ExactLength"/> と同じ）</summary>
    public const string BeyondLength = "text-beyond-length";

    /// <summary>ASCII の外の文字を含む値</summary>
    public const string NonAscii = "text-non-ascii";

    /// <summary>プールの値の名前（宣言の順）</summary>
    public static IReadOnlyList<string> Names { get; } =
    [AsciiHit, ExactLength, BeyondLength, NonAscii];

    /// <summary>列の長さちょうどの ASCII の値（a から始まる英小文字の並び）</summary>
    /// <param name="length">列の長さ</param>
    public static PoolValue<string> ExactLengthOf(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        return new(
            ExactLength,
            Letters(length),
            "列の長さちょうどの ASCII の値（長さの判定の境目。列の長さで切っても変わらない）"
        );
    }

    /// <summary>プールの値（宣言の順）</summary>
    /// <param name="hit">列の行に当たる ASCII の値（列の長さより短い）</param>
    /// <param name="length">列の長さ</param>
    /// <exception cref="ArgumentException">当たる値が ASCII でないか、列の長さより短くない</exception>
    public static IReadOnlyList<PoolValue<string>> Around(string hit, int length)
    {
        if (hit.Any(c => c > '\u007f') || hit.Length >= length)
        {
            throw new ArgumentException("列の長さより短い ASCII の値でない", nameof(hit));
        }

        var exact = ExactLengthOf(length);

        return
        [
            new(AsciiHit, hit, "列の行にちょうど等しい ASCII の値（列の型のまま束縛してよい対照）"),
            exact,
            new(
                BeyondLength,
                exact.Value + Letters(length + 1)[length],
                "列の長さより 1 文字長い ASCII の値（列の長さで切って束縛すると、長さちょうどの値の行に当たる）"
            ),
            new(
                NonAscii,
                TextEdges.KanjiNihon,
                "ASCII の外の文字を含む値（Unicode でない列の型で束縛すると ? に化け、化けた行に当たる）"
            ),
        ];
    }

    /// <summary>プールの値を名前で引く</summary>
    /// <param name="hit">列の行に当たる ASCII の値</param>
    /// <param name="length">列の長さ</param>
    /// <param name="name">名前</param>
    /// <exception cref="ArgumentException">プールに無い名前</exception>
    public static PoolValue<string> Named(string hit, int length, string name) =>
        Around(hit, length).FirstOrDefault(value => value.Name == name)
        ?? throw new ArgumentException($"文字列の値のプールに {name} が無い", nameof(name));

    /// <summary>a から始まる英小文字を長さの分だけ並べた文字列（z の次は a に戻る）</summary>
    private static string Letters(int length) =>
        string.Concat(Enumerable.Range(0, length).Select(index => (char)('a' + (index % 26))));
}
