using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>既知の失敗に当たった組の数と、組と現れ方の集まりの要約値（並びに依らない）</summary>
/// <remarks>
/// 既知の失敗の条件は組の因子で書くので、条件に当たる組の中には、いま正しく通る組もある。その組が壊れても新しい失敗には
/// ならず、同じ数だけ入れ替わると数も変わらないので、当たった組の集まりを要約値で固定する。
/// 現れ方には食い違った行の Id と値も入れる（種類だけだと、同じ組で別の行が消える・残る・値が違う形へ変わっても同じ要約値になる）。
/// 組が毎回同じ範囲（決まった組と、普段の種）だけで使う。
/// </remarks>
/// <param name="Count">組の数</param>
/// <param name="Sum">1 組ごとの要約値の和（あふれは捨てる）</param>
internal readonly record struct KnownSpread(int Count, ulong Sum)
{
    /// <summary>1 組を足す</summary>
    /// <param name="line">組と、食い違った行の Id・値までを含む現れ方を 1 つに決める文字列</param>
    public KnownSpread With(string line) =>
        this
        + new KnownSpread(1, BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(line))));

    public static KnownSpread operator +(KnownSpread left, KnownSpread right) =>
        new(left.Count + right.Count, unchecked(left.Sum + right.Sum));

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Count} 組 {Sum:x16}");

    /// <summary>項目ごとの集まりが、宣言と同じことを確かめる</summary>
    /// <remarks>
    /// 組を足したときと直したときは、失敗の文に出る実際の値へ書き直す。書き直す前に、増減を欠陥で説明できるかを確かめる。
    /// </remarks>
    /// <param name="matched">既知として数えた失敗</param>
    /// <param name="spreadOf">失敗の種類（<see cref="EngineFailure.Signature"/>）ごとの集まり</param>
    /// <param name="declared">項目ごとの宣言（<see cref="ToString"/> の形）</param>
    public static void AssertDeclared(
        IEnumerable<KnownMatchResult> matched,
        IReadOnlyDictionary<string, KnownSpread> spreadOf,
        IReadOnlyDictionary<string, string> declared
    )
    {
        var actual = matched
            .GroupBy(match => match.Entry.Finding)
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .Select(match => spreadOf[match.Failure.Signature])
                        .Aggregate((left, right) => left + right)
                        .ToString()
            );
        var differences = actual
            .Keys.Union(declared.Keys)
            .Where(finding =>
                actual.GetValueOrDefault(finding) != declared.GetValueOrDefault(finding)
            )
            .Select(finding =>
                $"{finding}：宣言 {declared.GetValueOrDefault(finding, "なし")}・実際 {actual.GetValueOrDefault(finding, "なし")}"
            );
        string.Join('\n', differences)
            .Should()
            .BeEmpty("既知の失敗に当たる組が変わったら、条件の中で新しく壊れたか直った組がある");
    }
}
