using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Restore;

/// <summary>制約 1 つを付け直す計画</summary>
/// <param name="Constraint">付け直す制約</param>
/// <param name="Plan">付ける文 1 つだけの計画（方言の同期スクリプトへそのまま渡せる）</param>
public sealed record ConstraintRestorePlan(SchemaConstraint Constraint, SyncPlan Plan);

/// <summary>無くなった制約を付け直す計画を作る</summary>
/// <remarks>
/// <para>
/// 文は同期が制約を付けるときと同じ型で作り、表のスキーマも同じ関数（<see cref="StepPlanner.WithTableSchemas"/>）で付ける。SQL は同期の
/// スクリプトと同じ部品が組むので、戻すための SQL の写しを持たない。
/// </para>
/// <para>
/// 1 制約に 1 つの計画に分ける。1 つが断られても、残りを流せるようにするため。並びは主キー → 一意制約 → 外部キー（外部キーは参照先の
/// キーが要る）。同じ種類の中は渡された並びのまま。
/// </para>
/// <para>
/// 外部キーの列の組は、参照先のキーの今の並びで書く（<see cref="ForeignKeyColumnOrder.ArrangeToKey"/>。並びの一致を求める方言だけ）。
/// 主キーの列の並びを変える同期が途中で止まると、同期の前の並びのままでは DB に断られる。
/// </para>
/// </remarks>
public static class ConstraintRestorePlans
{
    /// <summary>制約ごとの計画を、流す順に作る</summary>
    /// <param name="constraints">付け直す制約</param>
    /// <param name="present">DB に今在る制約（<see cref="MissingConstraintTracker.Present"/>）</param>
    /// <param name="capabilities">同期先の方言の宣言</param>
    public static IReadOnlyList<ConstraintRestorePlan> Of(
        IEnumerable<SchemaConstraint> constraints,
        IReadOnlyList<SchemaConstraint> present,
        SyncDialectCapabilities capabilities
    )
    {
        ArgumentNullException.ThrowIfNull(constraints);
        ArgumentNullException.ThrowIfNull(present);
        ArgumentNullException.ThrowIfNull(capabilities);

        var restored = constraints.OrderBy(c => OrderOf(c.Kind)).ToList();
        var keys = present
            .Concat(restored)
            .Where(c => c.Kind != ConstraintNameKind.ForeignKey)
            .OrderBy(c => OrderOf(c.Kind))
            .ToList();

        return
        [
            .. restored.Select(c => new ConstraintRestorePlan(
                c,
                new SyncPlan
                {
                    Steps = StepPlanner.WithTableSchemas(
                        [StepOf(c, ColumnPairsOf(c))],
                        capabilities.UnqualifiedTableSchema
                    ),
                }
            )),
        ];

        IReadOnlyList<ForeignKeyColumnNamePair> ColumnPairsOf(SchemaConstraint constraint) =>
            constraint.ParentTable is { } parent
            && capabilities.ReferencedKeyRequiresSameColumnOrder
                ? ForeignKeyColumnOrder.ArrangeToKey(
                    [.. constraint.ColumnPairs],
                    keys.Where(k => SchemaNames.AreSame(k.Table, parent)).Select(k => k.Columns)
                )
                : [.. constraint.ColumnPairs];
    }

    private static int OrderOf(ConstraintNameKind kind) =>
        kind switch
        {
            ConstraintNameKind.PrimaryKey => 0,
            ConstraintNameKind.UniqueConstraint => 1,
            _ => 2,
        };

    private static SyncStep StepOf(
        SchemaConstraint constraint,
        IReadOnlyList<ForeignKeyColumnNamePair> columnPairs
    )
    {
        var origin = new RestoreOrigin();

        return constraint.Kind switch
        {
            ConstraintNameKind.PrimaryKey => new AddPrimaryKeyStep(
                origin,
                constraint.Table,
                constraint.Name,
                constraint.Columns
            ),
            ConstraintNameKind.UniqueConstraint => new AddUniqueConstraintStep(
                origin,
                constraint.Table,
                constraint.Name,
                constraint.Columns
            ),
            _ => new AddForeignKeyStep(
                origin,
                constraint.Table,
                constraint.ParentTable!,
                constraint.Name,
                columnPairs,
                constraint.OnDelete,
                constraint.OnUpdate
            ),
        };
    }
}
