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
    /// <summary>直す区切り</summary>
    private const string FixedIn = "round2-fixes";

    /// <summary>主キーの重複の断りの断片</summary>
    private const string DuplicateKey = "with the same primary key already exists";

    /// <summary>項目と、当たる列の本数と集まりの要約値</summary>
    private static readonly IReadOnlyList<Known> Entries = [.. Moves(), .. Accepts()];

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(EngineIds.GeneratedRuntime, [.. Entries.Select(known => known.Entry)]);

    /// <summary>範囲の項目ごとの、当たった列の本数か集まりが宣言と違うもの（全部が宣言どおりなら空）</summary>
    /// <param name="scope">範囲</param>
    /// <param name="matched">既知として数えた失敗</param>
    public static IReadOnlyList<string> Mismatches(
        string scope,
        IReadOnlyList<KnownMatchResult> matched
    )
    {
        var problems = new List<string>();

        foreach (var (known, index) in Entries.Select((known, index) => (known, index)))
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
    private static string DigestOf(IEnumerable<EngineFailure> failures)
    {
        var lines = failures
            .Select(failure => (PlOutcome)failure.Source!)
            .Select(outcome => $"{outcome.Run.Id}|{outcome.Evidence}")
            .Order(StringComparer.Ordinal);

        return Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..8]
            .ToLowerInvariant();
    }

    /// <summary>族「移動」の項目</summary>
    private static IEnumerable<Known> Moves() =>
        [
            // 新しい親の下へ移した保存済みの行は、その親を消しても店に残る
            .. Pending(
                "R2MC6",
                PlFamilies.Moves,
                [
                    ("order", 1260, "89594d3c"),
                    ("order-with-lines", 1260, "02b86ce6"),
                    ("line", 1080, "2e415046"),
                    ("self-reference", 1080, "78b5f870"),
                    ("profile", 168, "b7326c12"),
                ],
                outcome =>
                    outcome[PlFamilies.Destination] == "new"
                    && outcome[PlFamilies.After]
                        is "parent-remove"
                            or "parent-mark"
                            or "row-out-parent-remove"
                    && outcome.Has(PlSymptom.Remained)
            ),
            // 削除を保存に出した親（保存済みの親・印を付けた新しい親）の下へ後から移した行は、親を戻さずに保存しても店に残る
            .. Pending(
                "row-moved-below-deleted-parent",
                PlFamilies.Moves,
                [
                    ("order", 1320, "7f7fbe03"),
                    ("order-with-lines", 1320, "beeae8c8"),
                    ("line", 1080, "382f1c1f"),
                    ("self-reference", 1080, "b2b4fb5a"),
                    ("profile", 144, "f6f105e9"),
                ],
                outcome =>
                    outcome[PlFamilies.Destination] is "deleted" or "discarded"
                    && outcome[PlFamilies.After] != "revive"
                    && outcome.Has(PlSymptom.Remained)
            ),
            // 保存と受け入れの間に、残る親の一覧を削除した親へ渡すと、店にある行が新しい行になる
            .. Pending(
                "R2MC13",
                PlFamilies.Moves,
                [
                    ("order", 6, "99b4f283"),
                    ("order-with-lines", 6, "697bca9a"),
                    ("self-reference", 6, "d51d2cf7"),
                ],
                outcome =>
                    GivesWholeList(outcome)
                    && outcome[PlFamilies.Destination] == "deleted"
                    && outcome[PlFamilies.When] == "before-accept"
                    && outcome[PlFamilies.After] == "revive"
                    && outcome.Has(PlSymptom.Refused),
                DuplicateKey
            ),
            // 元の側を先に空にした移動は、外部キーの直し忘れを断らない
            .. Pending(
                "R2MC10",
                PlFamilies.Moves,
                [
                    ("order", 108, "7fcf32f1"),
                    ("order-with-lines", 108, "e204150f"),
                    ("line", 108, "de9a7efc"),
                    ("self-reference", 108, "e697e053"),
                    ("profile", 54, "7e12f538"),
                ],
                outcome =>
                    outcome[PlFamilies.Entrance]
                        is "clear-add-range"
                            or "list-take-first"
                            or "single-take-first"
                    && outcome.Has(PlSymptom.Succeeded)
            ),
            // 保存と受け入れの間の移動は、受け入れが変更の印を消し、外部キーの直し忘れを断らない
            .. Pending(
                "R2MA2",
                PlFamilies.Moves,
                [
                    ("order", 42, "5f596987"),
                    ("order-with-lines", 42, "7966ff7f"),
                    ("line", 42, "d43e0d9b"),
                    ("self-reference", 42, "0b7725a3"),
                    ("profile", 6, "1db500ec"),
                ],
                outcome =>
                    outcome[PlFamilies.When] == "before-accept" && outcome.Has(PlSymptom.Succeeded)
            ),
        ];

    /// <summary>族「受け入れの入口」の項目</summary>
    private static IEnumerable<Known> Accepts() =>
        [
            // 削除した根の AcceptChanges が、店に無い下の行を Unchanged にする
            .. Pending(
                "R2MA4",
                PlFamilies.Accepts,
                [
                    ("customer", 30, "747744b7"),
                    ("customer-with-profile", 24, "11fbf8d0"),
                    ("order", 30, "74a9be60"),
                ],
                outcome =>
                    outcome[PlFamilies.Accept].Contains("AcceptChanges", StringComparison.Ordinal)
                    && outcome.Has(PlSymptom.State),
                "が Unchanged だが、店に無い"
            ),
            // 子の無い根の削除を受け入れた後に移した保存済みの行を、MarkAdded が新しい行にする
            .. Pending(
                "R2MC8",
                PlFamilies.Accepts,
                [("customer-childless", 2, "6cb82cca")],
                outcome =>
                    outcome[PlFamilies.Below] == "move-in"
                    && outcome[PlFamilies.Restore] == "mark-added"
                    && outcome.Has(PlSymptom.Refused),
                DuplicateKey
            ),
            .. Pending(
                "row-moved-below-deleted-parent",
                PlFamilies.Accepts,
                [
                    ("customers", 10, "447af142"),
                    ("customers-childless", 10, "5b71a9e8"),
                    ("customers-with-profile", 10, "a6b3f418"),
                    ("customer-childless", 3, "9bb6884c"),
                ],
                outcome =>
                    outcome[PlFamilies.Below] == "move-in"
                    && outcome[PlFamilies.Restore] == "none"
                    && outcome.Has(PlSymptom.Remained)
            ),
        ];

    /// <summary>直す区切りのある項目を、範囲ごとに作る</summary>
    private static IEnumerable<Known> Pending(
        string finding,
        PlFamily family,
        IReadOnlyList<(string Level, int Count, string Digest)> scopes,
        Func<PlOutcome, bool> matches,
        string? contains = null
    ) =>
        scopes.Select(scope => new Known(
            new KnownEntry(
                finding,
                KnownKind.Pending,
                FixedIn,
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
    private sealed record Known(KnownEntry Entry, int Count, string Digest);

    /// <summary>一覧ごと別の親へ渡す入口か</summary>
    private static bool GivesWholeList(PlOutcome outcome) =>
        outcome[PlFamilies.Entrance] is "list-give-first" or "list-take-first";
}
