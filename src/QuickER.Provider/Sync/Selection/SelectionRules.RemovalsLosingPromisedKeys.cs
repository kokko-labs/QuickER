using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 選んだ項目が作るはずだった列の集合（<see cref="SelectionContext.PromisedKeys"/>）が同期の後にキーでなくなるなら、その集合のキー（一意制約か
    /// 主キー）を外す項目を 1 つ計画から外し、<see cref="SyncPlanWarningKind.KeyRemovalWithdrawn"/> で名指しする
    /// </summary>
    /// <param name="state">選択済みの項目（一意制約の作り直しは展開前）と同期後の事実</param>
    /// <param name="context">文脈（周の前の選んだ項目から決めた列の集合・DB の今の図・識別子の上限）</param>
    /// <returns>取り下げ（選んだ項目の並びの順）</returns>
    /// <remarks>
    /// <para>
    /// 一意制約の名前をずらす変更は、古い名前の作り直し（別の列へ）と新しい名前の追加（元の列へ）の別々の項目になる。主キーと一意制約の列の
    /// 入れ替わりも、主キーの変更と一意制約の項目に分かれる。作る側だけが外れると、外す側が流れて、図が求めている一意性が DB から消える。
    /// 作る側がなぜ外れたかは、外した規則の警告が名指しする。
    /// </para>
    /// <para>
    /// 一意性は列の集合が同じキーのどれか 1 つが残れば足りるので、項目の組でなく同期の後の状態で決める。外す項目が 2 つ以上あれば、1 つだけを
    /// 残す（項目の並びに依らない）。一意制約を主キーより先に、一意制約どうしは実効名の序数の順で選ぶ（主キーを残すと、新しい主キーを
    /// 前提にする項目まで外れる）。残した項目が作るはずだった別の列の集合もキーを失うなら、次の周が外す。
    /// </para>
    /// <para>
    /// 選んでいない側は数えない。削除だけを選んだ同期は、選んだとおり一意制約を外す。
    /// </para>
    /// <para>
    /// 単調でない（同じ集合を外す別の項目が先に外れていれば、外さなくなる）が、先回りの並び（<see cref="MonotoneRounds"/>）に入れる。名前の重なりの規則が、
    /// この規則の外す主キーの変更を「残る」と数えて、その既定の主キー名を使う別の表の制約を余計に外さないため。先回りが最終の計画を含まなくても
    /// よい理由は <see cref="PlanSelection.SettleMonotoneRules"/> に書く。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeRemovalsLosingPromisedKeys(
        SelectionState state,
        SelectionContext context
    )
    {
        if (context.PromisedKeys.Count == 0)
        {
            return [];
        }

        var postSync = state.ExpandedPostSync;
        var kept = state
            .Items.Select(item => RemovedKeyOf(item, context))
            .OfType<RemovedKey>()
            .Where(r => context.PromisedKeys.Contains(r.Id) && !IsKeyAfterSync(r))
            .GroupBy(r => r.Id)
            .Select(g =>
                g.OrderBy(r => r.IsPrimaryKey).ThenBy(r => r.Name, StringComparer.Ordinal).First()
            )
            .ToDictionary<RemovedKey, SchemaDiffItem>(
                r => r.Item,
                ReferenceEqualityComparer.Instance
            );

        return
        [
            .. state
                .Items.Where(kept.ContainsKey)
                .Select(item => new Withdrawal(
                    item,
                    [
                        new SyncPlanWarning(
                            SyncPlanWarningKind.KeyRemovalWithdrawn,
                            SchemaNames.ToStoredForm(item.TableName),
                            $"{kept[item].Name} ({string.Join(", ", kept[item].Columns)})"
                        ),
                    ]
                )),
        ];

        // 外すキーの列の集合が、同期の後も一意制約か主キーか
        bool IsKeyAfterSync(RemovedKey removed) =>
            postSync.UniqueColumnSets.TryGetValue(removed.Item.TableName, out var uniques)
                && uniques.Contains(removed.Id.Columns)
            || postSync.PrimaryKeyOf(removed.Item.TableName) is { } primaryKey
                && UniqueConstraintNaming.ColumnSetSignature(primaryKey) == removed.Id.Columns;
    }

    /// <summary>項目が外す DB のキー（外さない項目は <c>null</c>。DB に主キーの無い表の主キーの変更は空の集合で、作るはずだった集合に当たらない）</summary>
    private static RemovedKey? RemovedKeyOf(SchemaDiffItem item, SelectionContext context)
    {
        switch (item.Kind)
        {
            case SchemaDiffKind.DropUniqueConstraint:
                return UniqueConstraint(item);

            case SchemaDiffKind.AlterUniqueConstraint
                when item.ReplacedUniqueConstraint is { } replaced:
                return UniqueConstraint(replaced);

            case SchemaDiffKind.AlterPrimaryKey
                when context.LiveSchema is { } schema
                    && schema.Tables.TryGet(item.TableName, out var live):
                return new RemovedKey(
                    item,
                    "PRIMARY KEY",
                    [.. live.GetPrimaryKeyColumnsInOrder().Select(c => c.Name)],
                    true
                );

            default:
                return null;
        }

        RemovedKey UniqueConstraint(SchemaDiffItem removed) =>
            new(
                item,
                UniqueConstraintNaming.Resolve(
                    removed.UniqueConstraintName,
                    removed.TableName,
                    removed.UniqueConstraintColumns,
                    context.Capabilities.IdentifierLengthLimit
                ),
                removed.UniqueConstraintColumns,
                false
            );
    }

    /// <summary>項目が外す DB のキー（項目・名指しに使う名前・DB の列の並び・主キーか）</summary>
    private sealed record RemovedKey(
        SchemaDiffItem Item,
        string Name,
        IReadOnlyList<string> Columns,
        bool IsPrimaryKey
    )
    {
        /// <summary>表と列の集合の識別</summary>
        public KeyColumnsId Id { get; } = KeyColumnsId.Of(Item.TableName, Columns);
    }
}
