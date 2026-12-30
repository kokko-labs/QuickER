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
    /// <summary>店の行と食い違う答えを直す区切り（新しい親を消した行・削除を保存した行・一度も保存していない行）</summary>
    private const string AnswersSlice = "row-state-answers";

    /// <summary>項目と、当たる列の本数と集まりの要約値</summary>
    private static readonly IReadOnlyList<Known> Entries =
    [
        .. Moves(),
        .. Accepts(),
        .. Aways(),
        .. Origins(),
    ];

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
                AnswersSlice,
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
                AnswersSlice,
                PlFamilies.Moves,
                [
                    ("order", 1260, "b03b7625"),
                    ("order-with-lines", 1260, "a3bc1d6e"),
                    ("line", 1020, "76fec384"),
                    ("self-reference", 1020, "723686a0"),
                    ("profile", 144, "f6f105e9"),
                ],
                outcome =>
                    outcome[PlFamilies.Destination] is "deleted" or "discarded"
                    && outcome[PlFamilies.After] is not ("revive" or "back")
                    && !IsTakenOutOfDiscarded(outcome)
                    && outcome.Has(PlSymptom.Remained)
            ),
            // 捨てた新しい親の下から外した保存済みの行が、新しい行になる。行をまだ見せている一覧の保存は、主キーの重複で断られる
            .. Pending(
                "moved-row-taken-out-of-discarded-parent",
                AnswersSlice,
                PlFamilies.Moves,
                [
                    ("order", 60, "8b37f119"),
                    ("order-with-lines", 60, "f8d15aea"),
                    ("line", 60, "070e534a"),
                    ("self-reference", 60, "7c07edbf"),
                ],
                outcome => IsTakenOutOfDiscarded(outcome) && outcome.Has(PlSymptom.StoredRow)
            ),
            // 保存の後・受け入れの前に、一覧ごと消した親へ渡した行を元の親へ戻しても、消した親の受け入れが、渡した一覧の行を店から消えたとみなす
            .. Pending(
                "rows-back-from-list-given-to-deleted-parent",
                AnswersSlice,
                PlFamilies.Moves,
                [
                    ("order", 24, "0a576e7b"),
                    ("order-with-lines", 24, "16a85b7b"),
                    ("line", 12, "6674ce3d"),
                    ("self-reference", 24, "eb8bed1d"),
                ],
                outcome =>
                    outcome[PlFamilies.Destination] is "deleted" or "discarded"
                    && outcome[PlFamilies.After] == "back"
                    && outcome.Has(PlSymptom.Refused)
            ),
        ];

    /// <summary>保存した後・受け入れの前に、捨てる新しい親の下へ移した行を、そこから外した列か</summary>
    private static bool IsTakenOutOfDiscarded(PlOutcome outcome) =>
        outcome[PlFamilies.Destination] == "discarded"
        && outcome[PlFamilies.After] == "row-out"
        && outcome[PlFamilies.When] == "before-accept";

    /// <summary>族「受け入れの入口」の項目</summary>
    private static IEnumerable<Known> Accepts() =>
        [
            // 削除した根の AcceptChanges が、店に無い下の行を Unchanged にする
            .. Pending(
                "R2MA4",
                AnswersSlice,
                PlFamilies.Accepts,
                [
                    ("customer", 72, "660c9acb"),
                    ("customer-with-profile", 24, "78094b60"),
                    ("order", 72, "3ba48bed"),
                ],
                outcome =>
                    outcome[PlFamilies.Accept].Contains("AcceptChanges", StringComparison.Ordinal)
                    && outcome.Has(PlSymptom.State),
                "が Unchanged だが、店に無い"
            ),
            // 同じく Unchanged になった、子の無い根の下へ、親を付けずに読み込んだ行を入れると、根と一緒に消えずに店に残る
            .. Pending(
                "R2MA4",
                AnswersSlice,
                PlFamilies.Accepts,
                [("customer-childless", 3, "303e771f")],
                outcome =>
                    outcome[PlFamilies.Accept].Contains("AcceptChanges", StringComparison.Ordinal)
                    && outcome[PlFamilies.Below] == "load-in"
                    && outcome.Has(PlSymptom.Remained)
            ),
            // 削除を保存した親の下へ後から移した行は、移す前の親を含む保存でも、消えずに店に残る
            .. Pending(
                "row-moved-below-deleted-parent",
                AnswersSlice,
                PlFamilies.Accepts,
                [
                    ("customers", 20, "5d1b6199"),
                    ("customers-childless", 10, "d359d54b"),
                    ("customers-with-profile", 10, "8319c90a"),
                ],
                outcome =>
                    outcome[PlFamilies.Below] == "move-in"
                    && outcome[PlFamilies.Restore] == "none"
                    && outcome.Has(PlSymptom.Remained)
            ),
            // 削除を保存した根の下へ後から移した行を、移す前の親を含まない保存が消すか、外部キーを書き換える
            .. Pending(
                "row-moved-below-deleted-root",
                AnswersSlice,
                PlFamilies.Accepts,
                [
                    ("customer", 4, "71a26297"),
                    ("customer-childless", 5, "7243e95f"),
                    ("customer-with-profile", 2, "9b18e83e"),
                    ("order", 4, "f5458800"),
                ],
                outcome =>
                    outcome[PlFamilies.Below] == "move-in"
                    && outcome[PlFamilies.Restore] == "none"
                    && (outcome.Has(PlSymptom.Vanished) || outcome.Has(PlSymptom.Changed))
            ),
            // まだ保存していない行を捨てるか外すと、一緒に捨てるはずの新しい明細を、明細だけを見せる一覧の保存が挿入する
            .. Pending(
                "new-row-below-discarded-in-another-list",
                AnswersSlice,
                PlFamilies.Accepts,
                [
                    ("customers", 4, "4a6a2ab1"),
                    ("customer", 2, "e15d53d1"),
                    ("order", 1, "3600f16f"),
                ],
                outcome =>
                    outcome[PlFamilies.LinesView] == "shown"
                    && outcome[PlFamilies.Below] is "mark" or "remove"
                    && outcome.Has(PlSymptom.Remained)
            ),
        ];

    /// <summary>族「外している間の手」の項目</summary>
    private static IEnumerable<Known> Aways() =>
        [
            // 削除を保存し、受け入れた行に MarkUnchanged か代入か AcceptChanges を当てると、店に無いのに保存済みの行として扱う。
            // 言い切った行の下の行も、同じく保存済みと読む。答えは直す区切りで「何もしない」になる
            .. Pending(
                "state-asserted-after-saved-deletion",
                AnswersSlice,
                PlFamilies.Aways,
                [
                    ("order", 156, "7897b237"),
                    ("root", 210, "affbaa4a"),
                    ("self-reference", 156, "7f4bf45f"),
                ],
                outcome =>
                    AssertsStored(outcome)
                    && (
                        outcome[PlFamilies.SaveAt] == "accepted-away"
                        || (
                            outcome[PlFamilies.SaveAt] == "row-saved-away"
                            && outcome[PlFamilies.Hand] != "accept-changes"
                        )
                    )
            ),
            // 外してあるか、削除の印のある、一度も保存していない行に MarkUnchanged か代入か AcceptChanges を当てると、店に無いのに保存済みの行として扱う
            .. Pending(
                "state-asserted-on-unsaved-row",
                AnswersSlice,
                PlFamilies.Aways,
                [("new-order", 135, "fdc6cc82")],
                outcome =>
                    AssertsStored(outcome)
                    && (
                        outcome[PlFamilies.SaveAt]
                            is not ("built-before-out" or "accepted-before-back")
                        || outcome[PlFamilies.Before] == "marked"
                    )
            ),
            // 削除の印を付けて 1 つだけ保存した行の AcceptChanges が、店に無い行と下の行を Unchanged にする
            .. Pending(
                "R2MA4",
                AnswersSlice,
                PlFamilies.Aways,
                [("root", 9, "ae2dcf39")],
                outcome =>
                    outcome[PlFamilies.SaveAt] == "row-saved-away"
                    && outcome[PlFamilies.Out] == "row-remove-shown-released"
                    && outcome[PlFamilies.Hand] == "accept-changes"
                    && outcome.Has(PlSymptom.State),
                "が Unchanged だが、店に無い"
            ),
            // 削除を保存した行の行の編集の中で MarkAdded すると、編集がそこで終わり、後の CancelEdit が何も戻さずに、次の保存が行を店へ戻す
            .. Pending(
                "mark-added-ends-row-edit-of-deleted-row",
                AnswersSlice,
                PlFamilies.Aways,
                [("root", 7, "05ab861a")],
                outcome =>
                    outcome[PlFamilies.SaveAt] == "row-saved-away"
                    && outcome[PlFamilies.Hand] == "edit-mark-added-cancel-back"
                    && outcome.Has(PlSymptom.Remained)
            ),
        ];

    /// <summary>族「移す前の側」の項目（新しい親を消しても、下へ移した保存済みの行が店に残る）</summary>
    private static IEnumerable<Known> Origins() =>
        Pending(
            "R2MC6",
            AnswersSlice,
            PlFamilies.Origins,
            [("same-customer", 40, "13365bca"), ("other-customer", 40, "2d4b012e")],
            outcome => outcome.Has(PlSymptom.Remained)
        );

    /// <summary>行が店にあると言い切る手か（<c>Unchanged</c> か <c>Updated</c>）</summary>
    private static bool AssertsStored(PlOutcome outcome) =>
        outcome[PlFamilies.Hand]
            is "mark-unchanged"
                or "assign-unchanged"
                or "assign-updated"
                or "accept-changes";

    /// <summary>直す区切りのある項目を、範囲ごとに作る</summary>
    private static IEnumerable<Known> Pending(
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
    private sealed record Known(KnownEntry Entry, int Count, string Digest);
}
