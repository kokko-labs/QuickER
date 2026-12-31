using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の居場所の列のエンジンの既知の失敗の一覧</summary>
/// <remarks>
/// <para>
/// 項目は「因子の水準の条件＋破れた表明の現れ方（<see cref="PlSymptom"/>）」で当てる。どの列も決まった手の並びなので、直って起きなくなれば
/// 「起きなかった項目」として赤になる。先の項目から当たるので、原因の狭い項目を先に置く。
/// </para>
/// <para>
/// 出どころの範囲（<see cref="PlRunner.ScopeOf"/>）ごとに 1 項目にして、1 つの出どころだけが直ったことも見分ける。
/// </para>
/// <para>
/// 全積の決まった列なので、項目 × 範囲ごとに当たる列と、破れ方と、食い違った行（<see cref="PlOutcome.Evidence"/>）は毎回同じ。
/// 本数と、その集まりの要約値を宣言し（<see cref="Mismatches"/>）、増えても減っても、同じ数だけ入れ替わっても、
/// 同じ列の食い違う行だけが変わっても赤にする。
/// 条件は、いまは通る列にも当たる形を含む（壊れれば既知に数える）。要約値が無いと、同じ範囲に同じ現れ方で出た別の欠陥と、
/// 既に赤の列の結果がさらに悪くなる退行が、既知の中に隠れる。例外の文は入れないので、言い回しを直しても要約値は変わらない。
/// </para>
/// <para>
/// 列を足したときと欠陥を直したときは、失敗の文に出る実際の本数と要約値へ書き直す。書き直す前に、増えた列・減った列がその欠陥で説明できるかを確かめる。
/// </para>
/// </remarks>
internal static class EditModelPlaceKnownFailures
{
    /// <summary>項目と、当たる列の本数と集まりの要約値</summary>
    private static readonly IReadOnlyList<Known> Entries = [];

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } = SetOf(Entries);

    /// <summary>項目の並びを、照合する一覧にする</summary>
    /// <param name="entries">項目</param>
    internal static KnownFailureSet SetOf(IEnumerable<Known> entries) =>
        new(EngineIds.GeneratedRuntime, [.. entries.Select(known => known.Entry)]);

    /// <summary>範囲の項目ごとの、当たった列の本数か集まりが宣言と違うもの（全部が宣言どおりなら空）</summary>
    /// <param name="scope">範囲</param>
    /// <param name="matched">既知として数えた失敗</param>
    public static IReadOnlyList<string> Mismatches(
        string scope,
        IReadOnlyList<KnownMatchResult> matched
    ) => Mismatches(scope, matched, Entries);

    /// <inheritdoc cref="Mismatches(string, IReadOnlyList{KnownMatchResult})"/>
    /// <param name="scope">範囲</param>
    /// <param name="matched">既知として数えた失敗</param>
    /// <param name="entries">項目</param>
    internal static IReadOnlyList<string> Mismatches(
        string scope,
        IReadOnlyList<KnownMatchResult> matched,
        IReadOnlyList<Known> entries
    )
    {
        var problems = new List<string>();

        foreach (var (known, index) in entries.Select((known, index) => (known, index)))
        {
            if (known.Entry.Scope != scope)
            {
                continue;
            }

            var hits = matched
                .Where(match => ReferenceEquals(match.Entry, known.Entry))
                .Select(match => match.Failure)
                .ToList();
            var digest = DigestOf(hits);

            if (hits.Count == known.Count && digest == known.Digest)
            {
                continue;
            }

            // 現れ方ごとの本数を添える（要約値だけでは、何が入れ替わったかを読めない）
            var signatures = hits.GroupBy(failure => failure.Signature, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group =>
                    string.Create(CultureInfo.InvariantCulture, $"{group.Key}={group.Count()}")
                );
            problems.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"項目 {index + 1} {known.Entry.Finding}: 宣言 {known.Count} 本 {known.Digest}・実際 {hits.Count} 本 {digest}（{string.Join("・", signatures)}）"
                )
            );
        }

        return problems;
    }

    /// <summary>当たった列の Id・破れ方・食い違った行の集まりの要約値（並びに依らない・UTF-8 の SHA-256 の先頭 8 桁・小文字の 16 進）</summary>
    /// <param name="failures">当たった失敗</param>
    internal static string DigestOf(IEnumerable<EngineFailure> failures)
    {
        var lines = failures
            .Select(failure => (PlOutcome)failure.Source!)
            .Select(outcome => $"{outcome.Run.Id}|{outcome.Evidence}")
            .Order(StringComparer.Ordinal);

        return Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..8]
            .ToLowerInvariant();
    }

    /// <summary>直す区切りのある項目を、範囲ごとに作る</summary>
    /// <param name="finding">欠陥の名前</param>
    /// <param name="fixedIn">直す区切り</param>
    /// <param name="family">族</param>
    /// <param name="scopes">範囲の水準ごとの、当たる列の本数と要約値</param>
    /// <param name="matches">当たる列の条件</param>
    /// <param name="contains">失敗の文に含まれる言葉（見ないなら null）</param>
    internal static IEnumerable<Known> Pending(
        string finding,
        string fixedIn,
        PlFamily family,
        IReadOnlyList<(string Level, int Count, string Digest)> scopes,
        Func<PlOutcome, bool> matches,
        string? contains = null
    ) =>
        scopes.Select(scope => new Known(
            new KnownEntry(
                finding,
                KnownKind.Pending,
                fixedIn,
                Reason: null,
                PlRunner.ScopeOf(family, scope.Level),
                KnownMatch.Predicate,
                Predicate: failure => failure.Source is PlOutcome outcome && matches(outcome),
                ReasonContains: contains
            ),
            scope.Count,
            scope.Digest
        ));

    /// <summary>項目と、当たる列の本数と集まりの要約値</summary>
    /// <param name="Entry">項目</param>
    /// <param name="Count">当たる列の本数</param>
    /// <param name="Digest">当たる列と現れ方の集まりの要約値（<see cref="DigestOf"/>）</param>
    internal sealed record Known(KnownEntry Entry, int Count, string Digest);
}
