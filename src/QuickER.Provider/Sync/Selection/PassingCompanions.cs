using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

/// <summary>必ず断られる変更と一緒に選ぶと、DB が受けるようになる変更の探し方</summary>
/// <remarks>
/// <para>
/// 断りの理由 1 つずつに、理由を無くしうる候補（<see cref="ReleasingChanges"/>）を短い組から足して計画し直し、その理由が消えて、ほかの変更に
/// 新しい断りが出ない初めの組を採る。変更の理由が全部消えるまで続け、最後に、無くてもよい候補を除く。
/// </para>
/// <para>
/// 答えはどれも計画し直して確かめたもので、確かめられなければ空を返す。「一緒に選べば通る」と誤って勧めないため。
/// </para>
/// </remarks>
internal sealed class PassingCompanions
{
    /// <summary>計画の作り直しに掛ける手間の上限（計画 1 回の手間は（DB の表の数＋50）×（選んだ変更の数＋50））</summary>
    /// <remarks>
    /// 計画 1 回の時間は、表の数と選んだ変更の数の積にほぼ比例する（一番重い MySQL で、表 300・変更 900 の約 100 ミリ秒）。上限は、
    /// その計画で合わせて 1 秒ほど。時間でなく手間で切るのは、同じ図と選択からいつも同じ答えを出すため。
    /// </remarks>
    public const long WorkLimit = 3_000_000;

    private const int BaseSize = 50;

    private readonly IReadOnlyList<SchemaDiffItem> _items;
    private readonly LiveSchema _live;
    private readonly IdentifierLengthLimit _limit;
    private readonly Func<IReadOnlyList<SchemaDiffItem>, SyncPlan> _plan;
    private readonly HashSet<SchemaDiffItem> _refused;
    private long _work;

    /// <summary>手間の上限で探すのをやめたか（真なら、ここまでの答えも使わない）</summary>
    public bool IsCutOff { get; private set; }

    /// <param name="items">差分の項目の全部</param>
    /// <param name="refused">いま選んでいる項目の計画の、必ず断られる変更</param>
    /// <param name="live">DB の今の図</param>
    /// <param name="limit">識別子の長さの上限</param>
    /// <param name="plan">選んだ項目の並びから計画を作る関数</param>
    public PassingCompanions(
        IReadOnlyList<SchemaDiffItem> items,
        IReadOnlyList<RefusedChange> refused,
        LiveSchema live,
        IdentifierLengthLimit limit,
        Func<IReadOnlyList<SchemaDiffItem>, SyncPlan> plan
    )
    {
        _items = items;
        _live = live;
        _limit = limit;
        _plan = plan;
        _refused = [.. refused.Select(r => r.Item)];
    }

    /// <summary>変更と一緒に選ぶと、その変更が断られなくなる変更（無ければ空）</summary>
    /// <param name="item">断られる変更</param>
    /// <param name="reasons">いまの計画がその変更を断られるとする理由</param>
    public IReadOnlyList<SchemaDiffItem> Of(
        SchemaDiffItem item,
        IReadOnlyList<RefusedChange> reasons
    )
    {
        var found = new List<SchemaDiffItem>();
        var left = reasons;

        while (left.Count > 0)
        {
            var next = CandidateSets(item, left[0], found)
                .Select(set => (Set: set, Reasons: ReasonsWith([.. found, .. set], item)))
                .FirstOrDefault(c => c.Reasons is { } rest && !rest.Any(r => IsSame(r, left[0])));

            if (next.Reasons is not { } remaining)
            {
                return [];
            }

            found.AddRange(next.Set);
            left = remaining;
        }

        foreach (var candidate in found.ToList())
        {
            var without = found.Where(f => f != candidate).ToList();

            if (without.Count > 0 && ReasonsWith(without, item) is { Count: 0 })
            {
                found = without;
            }
        }

        return found;
    }

    /// <summary>
    /// 候補を足した計画で、変更に残る断りの理由（変更か候補が計画から外れるか、ほかの変更に新しい断りが出るか、
    /// 手間の上限を超えるなら <c>null</c>）
    /// </summary>
    private IReadOnlyList<RefusedChange>? ReasonsWith(
        IReadOnlyList<SchemaDiffItem> candidates,
        SchemaDiffItem item
    )
    {
        var selected = _items.Where(i => i.IsSelected || candidates.Contains(i)).ToList();
        _work += (long)(_live.Entities.Count + BaseSize) * (selected.Count + BaseSize);

        if (IsCutOff || _work > WorkLimit)
        {
            IsCutOff = true;
            return null;
        }

        var plan = _plan(selected);
        var isBroken =
            plan.ExcludedItems.Any(e => e == item || candidates.Contains(e))
            || plan.RefusedChanges.Any(r => r.Item != item && !_refused.Contains(r.Item));

        return isBroken ? null : [.. plan.RefusedChanges.Where(r => r.Item == item)];
    }

    /// <summary>理由を無くしうる、まだ選んでいない変更の組（1 つずつ、続いて列の変更を全部一緒に）</summary>
    private IEnumerable<IReadOnlyList<SchemaDiffItem>> CandidateSets(
        SchemaDiffItem item,
        RefusedChange reason,
        IReadOnlyList<SchemaDiffItem> found
    )
    {
        var unselected = _items.Where(i => !i.IsSelected && !found.Contains(i)).ToList();
        var ends = ColumnsOf(item, reason).ToList();
        var columns =
            reason.Reason == RefusedChangeReason.ChildColumnNotNullable
                ? ReleasingChanges.OfNullability(unselected, ends)
                : ReleasingChanges.OfColumns(unselected, ends);
        var holders =
            reason.HolderTable.Length == 0
                ? []
                : ReleasingChanges.OfHolder(unselected, reason.HolderTable, _live);

        foreach (var change in columns.Concat(holders))
        {
            yield return [change];
        }

        if (columns.Count > 1)
        {
            yield return columns;
        }
    }

    /// <summary>
    /// 型か NULL の可否を変えると理由が無くなりうる列（理由が名指しする列・相手の外部キーの両端・変更が作る外部キーの両端）
    /// </summary>
    private IEnumerable<(string Table, string Column)> ColumnsOf(
        SchemaDiffItem item,
        RefusedChange reason
    )
    {
        var columns = reason.Columns.Select(c => (c.Table, c.Column));

        // 残した外部キーが相手なら、もう片方の端の列もそろえれば付け直せることがある
        if (
            reason.Reason
            is RefusedChangeReason.ColumnHeldByForeignKey
                or RefusedChangeReason.PrimaryKeyHeldByForeignKey
                or RefusedChangeReason.ReplacedConstraintKept
        )
        {
            columns = columns.Concat(
                _live
                    .ForeignKeys.Where(fk =>
                        SchemaNames.AreSame(
                            SchemaDiffService.NormalizeTable(fk.Child),
                            reason.HolderTable
                        )
                        && _live.ForeignKeyNames(_limit)[fk.Relationship] == reason.HolderName
                    )
                    .SelectMany(fk =>
                        EndsOf(
                            SchemaDiffService.NormalizeTable(fk.Child),
                            SchemaDiffService.NormalizeTable(fk.Parent),
                            fk.ColumnPairs
                        )
                    )
            );

            if (item.ChildEntity is { } child && item.ParentEntity is { } parent)
            {
                columns = columns.Concat(
                    EndsOf(
                        SchemaDiffService.NormalizeTable(child),
                        SchemaDiffService.NormalizeTable(parent),
                        SyncScriptBuilderHelper.ResolveColumnPairs(item)
                    )
                );
            }
        }

        return columns;
    }

    private static IEnumerable<(string Table, string Column)> EndsOf(
        string child,
        string parent,
        IReadOnlyList<ForeignKeyColumnNamePair> pairs
    ) =>
        ForeignKeyColumnPairResolver
            .ChildColumns(pairs)
            .Select(c => (child, c))
            .Concat(ForeignKeyColumnPairResolver.ParentColumns(pairs).Select(c => (parent, c)));

    /// <summary>同じ断りか（列の型は選んだ変更で変わるので比べない）</summary>
    private static bool IsSame(RefusedChange left, RefusedChange right) =>
        RefusalId.Of(left) == RefusalId.Of(right);

    /// <summary>断りの識別（列の型を除いた全部）</summary>
    private readonly record struct RefusalId(
        SchemaDiffItem Item,
        RefusedChangeReason Reason,
        string ConstraintName,
        string HolderTable,
        string HolderName,
        string Columns
    )
    {
        public static RefusalId Of(RefusedChange refused) =>
            new(
                refused.Item,
                refused.Reason,
                refused.ConstraintName,
                refused.HolderTable,
                refused.HolderName,
                string.Join("\n", refused.Columns.Select(c => c.Table + "\t" + c.Column))
            );
    }
}
