using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 関係 N7：必ず断られる変更に添える「一緒に選べば通る変更」（<see cref="SyncPlanner.ExplainRefusedChanges"/>）を選んで流せば、その変更は断られず、
/// 1 つ足すだけで通る変更があるのに「無い」と答えない
/// </summary>
/// <remarks>
/// <para>
/// 答えを実際に選んで製品の入口から計画を作り直し、変更が断られも外されもしないこと、添えた変更と、ほかの変更に新しい断りが出ないことを見る。
/// 作り直した計画は静的な規則 W9 にも渡し、断られないという答えを、製品と別の状態で確かめる。2 つ以上を添えた答えは、どの 1 つを除いても
/// 通らないことも見る。
/// </para>
/// <para>
/// 答えが空のときは、選んでいない変更を全部 1 つずつ足して計画し直し、どれを足しても通らないことを見る（2 つ以上を足して初めて通る形は見ない）。
/// </para>
/// <para>
/// 調べていないという答え（<c>null</c>）は、選んだ変更が <see cref="LargeSelection"/> 件以上の図でだけ受け、断られる変更の全部がそうであることを見る。
/// </para>
/// </remarks>
internal static class SyncPassingCompanionRelation
{
    /// <summary>関係 N7 の違反の頭</summary>
    public const string Prefix = "relation N7: ";

    /// <summary>調べていないという答えを受ける、選んだ変更の数の下限（製品の手間の上限から作らない）</summary>
    private const int LargeSelection = 100;

    /// <summary>1 ケースの結果</summary>
    /// <param name="Problems">違反の文</param>
    /// <param name="Refused">断られる変更の数</param>
    /// <param name="Answered">一緒に選べば通る変更を添えた変更の数</param>
    /// <param name="Several">2 つ以上を添えた変更の数</param>
    /// <param name="Skipped">調べていないと答えた変更の数</param>
    public sealed record Result(
        IReadOnlyList<string> Problems,
        int Refused = 0,
        int Answered = 0,
        int Several = 0,
        int Skipped = 0
    );

    /// <summary>計画の必ず断られる変更の全部を照合する</summary>
    /// <param name="items">差分の項目（選び方は計画を作ったときのまま。照合の後は元へ戻す）</param>
    /// <param name="plan">製品の計画</param>
    /// <param name="capabilities">計画と同じ能力</param>
    /// <param name="context">計画と同じ文脈</param>
    /// <param name="judge">選んだ項目と計画から、静的な規則の違反を返す関数（実方言でなければ <c>null</c>）</param>
    public static Result Run(
        IReadOnlyList<SchemaDiffItem> items,
        SyncPlan plan,
        SyncDialectCapabilities capabilities,
        SyncPlanContext? context,
        Func<IReadOnlyList<SchemaDiffItem>, SyncPlan, IEnumerable<string>>? judge
    )
    {
        if (plan.RefusedChanges.Count == 0)
        {
            return new Result([]);
        }

        var planner = new SyncPlanner();
        var selected = items.Where(i => i.IsSelected).ToList();
        var changes = planner.ExplainRefusedChanges(plan, items, capabilities, context);
        var problems = new List<string>();

        if (!items.Where(i => i.IsSelected).SequenceEqual(selected))
        {
            problems.Add($"{Prefix}the explanation changed the selection");
        }

        if (
            !changes
                .Select(c => c.Item)
                .SequenceEqual(plan.RefusedChanges.Select(r => r.Item).Distinct())
            || changes.Sum(c => c.Reasons.Count) != plan.RefusedChanges.Count
        )
        {
            problems.Add($"{Prefix}the explanation does not cover every refused change once");
        }

        var refusedItems = plan.RefusedChanges.Select(r => r.Item).ToHashSet();
        var unselected = items.Where(i => !i.IsSelected && i.IsSelectable).ToList();

        if (changes.Any(c => c.PassesWith is null))
        {
            if (selected.Count < LargeSelection || changes.Any(c => c.PassesWith is not null))
            {
                problems.Add(
                    $"{Prefix}the explanation skipped the search for {changes.Count(c => c.PassesWith is null)} of {changes.Count} changes with {selected.Count} changes selected"
                );
            }

            return new Result(problems, changes.Count, Skipped: changes.Count);
        }

        foreach (var change in changes.Select(c => (c.Item, PassesWith: c.PassesWith ?? [])))
        {
            if (change.PassesWith.Any(i => !unselected.Contains(i)))
            {
                problems.Add(
                    $"{Prefix}{Describe(change.Item)} names a change that is selected or cannot be selected"
                );
                continue;
            }

            if (change.PassesWith.Count == 0)
            {
                problems.AddRange(
                    unselected
                        .Where(i => Failure(change.Item, [i]).Reason is null)
                        .Select(i =>
                            $"{Prefix}{Describe(change.Item)} passes together with {Describe(i)}, but the explanation names nothing"
                        )
                );
                continue;
            }

            var (reason, extended) = Failure(change.Item, change.PassesWith);

            if (reason is not null)
            {
                problems.Add(
                    $"{Prefix}{Describe(change.Item)} does not pass together with {string.Join(" + ", change.PassesWith.Select(Describe))}: {reason}"
                );
            }
            else if (
                change.PassesWith.Count > 1
                && change.PassesWith.FirstOrDefault(i =>
                    Failure(change.Item, [.. change.PassesWith.Where(p => p != i)]).Reason is null
                )
                    is { } spare
            )
            {
                problems.Add(
                    $"{Prefix}{Describe(change.Item)} passes without {Describe(spare)}, but the explanation names it"
                );
            }
            else if (judge is not null)
            {
                problems.AddRange(
                    judge([.. selected, .. change.PassesWith], extended)
                        .Where(v =>
                            v.StartsWith(SyncPlanStaticRules.W9Prefix, StringComparison.Ordinal)
                        )
                        .Select(v =>
                            $"{Prefix}with {string.Join(" + ", change.PassesWith.Select(Describe))}: {v}"
                        )
                );
            }
        }

        return new Result(
            problems,
            changes.Count,
            changes.Count(c => c.PassesWith!.Count > 0),
            changes.Count(c => c.PassesWith!.Count > 1)
        );

        // 変更を足して計画し直し、通らない理由（通れば null）と計画を返す
        (string? Reason, SyncPlan Plan) Failure(
            SchemaDiffItem item,
            IReadOnlyList<SchemaDiffItem> added
        )
        {
            foreach (var change in added)
            {
                change.IsSelected = true;
            }

            try
            {
                var again = planner.BuildPlan(items, capabilities, context);
                var refused = again.RefusedChanges.Select(r => r.Item).ToHashSet();
                var broken = added.Append(item).ToList();

                return (
                    broken.FirstOrDefault(refused.Contains) is { } still
                        ? $"{Describe(still)} is refused"
                    : broken.FirstOrDefault(i => again.ExcludedItems.Contains(i)) is { } left
                        ? $"{Describe(left)} is excluded"
                    : refused.FirstOrDefault(i => !refusedItems.Contains(i)) is { } other
                        ? $"{Describe(other)} becomes refused"
                    : null,
                    again
                );
            }
            finally
            {
                foreach (var change in added)
                {
                    change.IsSelected = false;
                }
            }
        }
    }

    /// <summary>数の 1 行（空振りを出力で見分ける）</summary>
    public static string DescribeCounts(IEnumerable<Result> results)
    {
        var all = results.ToList();
        return $"relation N7 on {all.Sum(r => r.Refused)} refused changes: passes together with one change {all.Sum(r => r.Answered - r.Several)}, "
            + $"with several {all.Sum(r => r.Several)}, nothing to select {all.Sum(r => r.Refused - r.Answered - r.Skipped)}, not searched {all.Sum(r => r.Skipped)}";
    }

    private static string Describe(SchemaDiffItem item) => $"{item.Kind} {item.Description}";
}
