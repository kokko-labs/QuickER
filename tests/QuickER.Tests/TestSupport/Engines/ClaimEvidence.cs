using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.TestSupport.Engines;

/// <summary>
/// 否定の答えの証拠の照合：証拠を求める領域（<see cref="StandardAxisArea.RequiresEvidence"/>）の「関係ない」「入れない」の答えが、流した行か
/// ソースの規則を名指ししているか
/// </summary>
/// <remarks>
/// <para>
/// 根拠の範囲（<see cref="EvidenceScope"/>）は、どこまで確かめたと主張するかを書く欄で、何で確かめたかは持たない。コードを読んだだけの
/// 答えが範囲の全体を覆って通ると、隣の枝の欠陥をその答えが隠す。証拠は、流した行の名前か、コードがその値を読まないことを見る規則の
/// Id で書く。
/// </para>
/// <para>
/// 証拠の無い既存の答えは、範囲の無い主張と同じ減るだけの写しに載っている間だけ通る（種類 <see cref="ScopeClaimKinds.Unevidenced"/>）。
/// </para>
/// </remarks>
public static class ClaimEvidence
{
    /// <summary>ソースの規則を名指す証拠の表の名前（行の名前は規則の Id）</summary>
    public const string SourceRuleTable = "SourceRules";

    /// <summary>ソースの規則を名指す証拠</summary>
    /// <param name="ruleId">規則の Id</param>
    public static RowRef SourceRule(string ruleId) => new(SourceRuleTable, ruleId);

    /// <summary>証拠を求める領域の否定の答えのうち、証拠を書いていないもの（写しの行の元）</summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    /// <remarks>
    /// 数えるのは、関係ない答え（部分だけ関係ない答えを含む）・Accepted の入れない水準・Accepted の照らす範囲に入れない名前。Pending は
    /// 確かめていないと書く理由なので数えない。
    /// </remarks>
    public static IEnumerable<ScopeClaim> UnevidencedClaims(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);

        var requiring = areas
            .Where(area => area?.RequiresEvidence == true)
            .Select(area => area.Id)
            .ToHashSet(StringComparer.Ordinal);

        return NegativeAnswers(items)
            .Where(answer =>
                requiring.Contains(answer.Area) && !answer.Pending && answer.Evidence.Count == 0
            )
            .Select(answer => new ScopeClaim(
                ScopeClaimKinds.Unevidenced,
                $"ledger/{answer.Where}",
                answer.Reason
            ));
    }

    /// <summary>書いた証拠の問題（交差させる答え・Pending が持つ証拠、重複、名指した先が無い）</summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="problemOf">名指した先の問題（無ければ null。ほかのアセンブリが照らす表も null にする）</param>
    public static IEnumerable<string> Problems(
        IReadOnlyList<BranchAxisItem> items,
        Func<RowRef, string?> problemOf
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(problemOf);

        foreach (var item in items.Where(item => item is not null))
        {
            foreach (
                var answer in (item.Answers ?? []).Where(answer =>
                    answer is { Crosses: true, Evidence.Count: > 0 }
                )
            )
            {
                yield return $"{item.Id}/{answer.Axis}: 交差させる答えは証拠を持たない（証拠は入れない水準の理由に書く）";
            }
        }

        foreach (var answer in NegativeAnswers(items).Where(answer => answer.Evidence.Count > 0))
        {
            if (answer.Pending)
            {
                yield return $"{answer.Where}: Pending は証拠を持たない（確かめたなら Accepted にする）";
            }

            foreach (
                var duplicate in answer
                    .Evidence.GroupBy(evidence => evidence)
                    .Where(group => group.Count() > 1)
            )
            {
                yield return $"{answer.Where}: 証拠 {duplicate.Key} が重複している";
            }

            foreach (var problem in answer.Evidence.Select(problemOf).OfType<string>())
            {
                yield return $"{answer.Where}: {problem}";
            }
        }
    }

    /// <summary>台帳の否定の答えの全部（置き場所の名前は <see cref="BranchAxisLedgerChecks.NamedReasons"/> と同じ形）</summary>
    private static IEnumerable<(
        string Area,
        string Where,
        string Reason,
        bool Pending,
        IReadOnlyList<RowRef> Evidence
    )> NegativeAnswers(IReadOnlyList<BranchAxisItem> items)
    {
        foreach (var item in items.Where(item => item is not null))
        {
            foreach (var answer in (item.Answers ?? []).Where(answer => answer is not null))
            {
                if (!answer.Crosses)
                {
                    yield return (
                        item.Area,
                        $"{item.Id}/{answer.Axis}",
                        answer.Reason ?? "",
                        false,
                        answer.Evidence
                    );
                }

                foreach (
                    var excluded in (answer.Excluded ?? []).Where(entry =>
                        entry?.Reason is not null
                    )
                )
                {
                    yield return (
                        item.Area,
                        $"{item.Id}/{answer.Axis}/{excluded.Level}",
                        excluded.Reason.Reason,
                        excluded.Reason.Kind == LevelReasonKind.Pending,
                        excluded.Reason.Evidence
                    );
                }
            }

            foreach (
                var excluded in (item.RangeExclusions ?? []).Where(entry =>
                    entry?.Reason is not null
                )
            )
            {
                yield return (
                    item.Area,
                    $"{item.Id}/range/{excluded.Target}",
                    excluded.Reason.Reason,
                    excluded.Reason.Kind == LevelReasonKind.Pending,
                    excluded.Reason.Evidence
                );
            }
        }
    }
}
