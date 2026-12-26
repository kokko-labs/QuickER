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
    private static readonly IReadOnlyList<Known> Entries = [.. Owners(), .. Moves(), .. Accepts()];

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

    /// <summary>族「持ち主」の項目</summary>
    private static IEnumerable<Known> Owners() =>
        [
            // 外にある間に印を付けた新しい行は、同じ一覧へ戻しても印が残り、保存されない（戻すと外す前の状態に戻るのが決まり）
            .. Pending(
                "new-row-marked-while-out",
                PlFamilies.Owners,
                [("new-order", 35, "aed3d091")],
                outcome =>
                    Hands(outcome)
                        is [
                            "P.Remove"
                            or "P.RemoveAll"
                            or "P.RemoveRange"
                            or "P.SetItem"
                            or "R.RemoveFromParent",
                            "R.MarkRemoved",
                        ]
                    && outcome[PlFamilies.Cleanup] == "P.Add"
                    && outcome.Has(PlSymptom.Vanished)
            ),
            // 見せる一覧の AcceptRemoved が、保存していない削除の予定を新しい行に変える。
            // 原因の読み：R2MC2・R2MC4 と同じで、見せる一覧が行の持ち主になる（直して確かめてはいない）
            .. Pending(
                "view-accept-removed-makes-new-row",
                PlFamilies.Owners,
                [
                    ("order", 228, "05508b41"),
                    ("line", 228, "49b357c6"),
                    ("root", 228, "12142d38"),
                    ("loaded", 357, "58fa4aac"),
                    ("new-order", 6, "883fc053"),
                    ("profile", 124, "259994ed"),
                ],
                outcome =>
                    outcome[PlFamilies.Cleanup] == "V.AcceptRemoved"
                    && TakesOutOfView(outcome)
                    && outcome.Has(PlSymptom.Refused),
                DuplicateKey
            ),
            // 見せる一覧から外した単一の子に印を付けて消すと、受け入れで新しい行になり、次の保存が書き戻す。
            // 原因の読み：R2MC2・R2MC4 と同じで、見せる一覧が行の持ち主になる（直して確かめてはいない）
            .. Pending(
                "deleted-single-child-comes-back",
                PlFamilies.Owners,
                [("profile", 84, "5a0f7222")],
                outcome =>
                    TakesOutOfView(outcome)
                    && Hands(outcome).Contains("R.MarkRemoved")
                    && outcome.Has(PlSymptom.Remained)
                    && !outcome.Has(PlSymptom.Silent)
            ),
            // 見せる一覧から外した新しい行は、RemoveFromParent で親の一覧から外れない。
            // 原因の読み：R2MC2・R2MC4 と同じで、見せる一覧が行の持ち主になる（直して確かめてはいない）
            .. Pending(
                "new-row-stays-after-remove-from-parent",
                PlFamilies.Owners,
                [("new-order", 182, "bfc452e7")],
                outcome =>
                    outcome[PlFamilies.View] != "none"
                    && outcome[PlFamilies.Shown] == "after"
                    && Hands(outcome).Contains("R.RemoveFromParent")
                    && outcome.Has(PlSymptom.Remained)
            ),
            // 2 つの一覧が削除の予定を持つと、片方の片づけがもう片方の予定を残したまま行の状態だけを戻す
            .. Pending(
                "R2MC4",
                PlFamilies.Owners,
                [
                    ("order", 240, "4f0d0c2e"),
                    ("line", 240, "9df60178"),
                    ("root", 295, "353d43ea"),
                    ("loaded", 336, "df0da48c"),
                ],
                outcome =>
                    TakesOutOfView(outcome)
                    && (
                        outcome.Has(PlSymptom.TrackedBeforeSave)
                        || (
                            outcome[PlFamilies.Shown] == "after"
                            && outcome.Has(PlSymptom.Remained)
                            && outcome.Has(PlSymptom.Silent)
                        )
                    )
            ),
            .. Pending(
                "R2MC4",
                PlFamilies.Owners,
                [("profile", 46, "34f8c269")],
                outcome =>
                    TakesOutOfView(outcome)
                    && (outcome.Has(PlSymptom.TrackedBeforeSave) || outcome.Has(PlSymptom.Silent))
            ),
            // 親へ渡す前に見せた一覧が持ち主のまま残り、親の一覧から外した行が削除の予定にならない
            .. Pending(
                "R2MC3",
                PlFamilies.Owners,
                [("loaded", 893, "78738059")],
                outcome => outcome[PlFamilies.Shown] == "before" && outcome.Has(PlSymptom.Remained)
            ),
            // 見せる一覧が後から持ち主になり、そこから外しただけの行が消える
            .. Pending(
                "R2MC2",
                PlFamilies.Owners,
                [
                    ("order", 227, "2a8b3d71"),
                    ("line", 227, "2a3f2dc5"),
                    ("root", 308, "ada69a76"),
                    ("loaded", 406, "b063ba33"),
                    ("profile", 281, "78ce9070"),
                ],
                outcome => TakesOutOfView(outcome) && outcome.Has(PlSymptom.Vanished)
            ),
            // 新しい行は、見せる一覧の 2 つの手（置き換えと RemoveAll）を重ねたときだけ消える
            .. Pending(
                "R2MC2",
                PlFamilies.Owners,
                [("new-order", 20, "88db56b4")],
                outcome =>
                    Hands(outcome) is ["V.SetItem", "V.RemoveAll"]
                    && outcome.Has(PlSymptom.Vanished)
            ),
            // 同じ持ち主の取り違えで、RemoveFromParent が親の一覧でなく見せる一覧から外す
            .. Pending(
                "R2MC2",
                PlFamilies.Owners,
                [
                    ("order", 9, "f2256183"),
                    ("line", 9, "8abc790b"),
                    ("root", 6, "ae10b73f"),
                    ("loaded", 9, "155df890"),
                ],
                outcome =>
                    outcome[PlFamilies.View] != "none"
                    && Hands(outcome).Contains("R.RemoveFromParent")
                    && outcome.Has(PlSymptom.Remained)
            ),
            // 削除の予定にならなかった行は、外にある間の印が戻しても取り消されない
            .. Pending(
                "R2MC3",
                PlFamilies.Owners,
                [("loaded", 12, "c6e78d02")],
                outcome =>
                    outcome[PlFamilies.Shown] == "before"
                    && Hands(outcome).Contains("R.MarkRemoved")
                    && outcome[PlFamilies.Cleanup] == "P.Add"
                    && outcome.Has(PlSymptom.Vanished)
            ),
            // 保存を受け入れた後も、見せる一覧の削除の予定に行が残る。
            // 原因の読み：R2MC2・R2MC4 と同じで、見せる一覧が行の持ち主になる（直して確かめてはいない）
            .. Pending(
                "view-keeps-tracking-after-accept",
                PlFamilies.Owners,
                [
                    ("order", 178, "53e38c3c"),
                    ("line", 178, "25d109cd"),
                    ("root", 178, "aa5e3bb2"),
                    ("loaded", 244, "8ab7d3f9"),
                ],
                outcome =>
                    TakesOutOfView(outcome)
                    && outcome.Broken.All(broken => broken.Symptom == PlSymptom.TrackedAfterAccept)
            ),
        ];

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
            // 見せてから一覧ごと別の親へ渡すと、渡した一覧から外した行が削除の予定にならない
            .. Pending(
                "R2MC3",
                PlFamilies.Moves,
                [
                    ("order", 80, "97bf0b34"),
                    ("order-with-lines", 80, "bd7d9f66"),
                    ("line", 78, "8dd38566"),
                    ("self-reference", 78, "0b01d2e6"),
                ],
                outcome =>
                    GivesWholeList(outcome)
                    && outcome[PlFamilies.View] == "before-move"
                    && outcome[PlFamilies.After] is "row-out" or "row-out-parent-remove"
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
            // 印ごと保存に出した新しい親へ一覧ごと渡した行が、見せる一覧にも居ると、受け入れで新しい行になる（見せなければ起きない）。
            // 原因の読み：見せる一覧が行の持ち主なので、渡した一覧の片づけが「ほかへ移った行」と読む（直して確かめてはいない）
            .. Pending(
                "viewed-row-new-below-discarded-parent",
                PlFamilies.Moves,
                [
                    ("order", 4, "8e5d72b2"),
                    ("order-with-lines", 4, "22e63a38"),
                    ("line", 4, "fdce41f4"),
                    ("self-reference", 4, "0cfd3000"),
                ],
                outcome =>
                    GivesWholeList(outcome)
                    && outcome[PlFamilies.Destination] == "discarded"
                    && outcome[PlFamilies.When] == "before-accept"
                    && outcome[PlFamilies.After] == "revive"
                    && outcome[PlFamilies.View] != "none"
                    && outcome.Has(PlSymptom.Refused),
                DuplicateKey
            ),
            // 元の側を先に空にした移動は、外部キーの直し忘れを断らない
            .. Pending(
                "R2MC10",
                PlFamilies.Moves,
                [
                    ("order", 115, "574f8b0c"),
                    ("order-with-lines", 115, "81c5c061"),
                    ("line", 115, "d6068e9c"),
                    ("self-reference", 115, "2e8dec4e"),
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
                    ("order", 43, "b25554d7"),
                    ("order-with-lines", 43, "0bc90abc"),
                    ("line", 43, "c9d7afa6"),
                    ("self-reference", 43, "58d971e8"),
                    ("profile", 6, "1db500ec"),
                ],
                outcome =>
                    outcome[PlFamilies.When] == "before-accept" && outcome.Has(PlSymptom.Succeeded)
            ),
            // 先に見せた行は元の親の記録を失うので、先へ渡してから元を空ける移動でも直し忘れを断らない
            .. Pending(
                "forgotten-key-after-view",
                PlFamilies.Moves,
                [
                    ("order", 22, "81b32974"),
                    ("order-with-lines", 22, "61c42425"),
                    ("line", 22, "31a8bbde"),
                    ("self-reference", 22, "a58bf5a0"),
                    ("profile", 16, "66a23196"),
                ],
                outcome =>
                    outcome[PlFamilies.Entrance] is "list-give-first" or "single-give-first"
                    && outcome[PlFamilies.View] == "before-move"
                    && outcome.Has(PlSymptom.Succeeded)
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

    /// <summary>外す手の 2 つ</summary>
    private static string[] Hands(PlOutcome outcome) =>
        [outcome[PlFamilies.Out1], outcome[PlFamilies.Out2]];

    /// <summary>見せる一覧から外す手があるか（見せた行の RemoveFromParent は、親の一覧でなく見せる一覧から外す）</summary>
    private static bool TakesOutOfView(PlOutcome outcome) =>
        outcome[PlFamilies.View] != "none"
        && Hands(outcome).Any(hand => hand[0] is 'V' or 'W' || hand == "R.RemoveFromParent");

    /// <summary>一覧ごと別の親へ渡す入口か</summary>
    private static bool GivesWholeList(PlOutcome outcome) =>
        outcome[PlFamilies.Entrance] is "list-give-first" or "list-take-first";
}
