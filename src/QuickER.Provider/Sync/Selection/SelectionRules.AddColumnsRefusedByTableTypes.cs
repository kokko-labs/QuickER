using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.TableRebuilds;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 選んだ列の追加（<see cref="SchemaDiffKind.AddColumn"/>）のうち、作り直さない DB の表が断る型の列を足すものを計画から外し、
    /// <see cref="SyncPlanWarningKind.AddColumnTypeRefusedByTable"/> で名指しする（取込の事実 <see cref="SyncPlanContext.ColumnTypeRestrictions"/>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 型を断るかの判定は方言の事実（<see cref="ITableColumnTypeRestriction.RefusedTypeOf"/>＝SQLite の STRICT の表）が持ち、規則は写さない。
    /// 作り直す表（<see cref="TableRebuildSynthesis.RebuiltTables"/>＝再構築の組み立てと同じ判定）の列の追加は、作り直しへ畳まれて
    /// <c>ALTER TABLE … ADD COLUMN</c> にならないので外さない。外さないと、その文が断られて同期全体が巻き戻る。
    /// </para>
    /// <para>
    /// 作り直す表は作り直しの展開を含む並び（<see cref="SelectionState.ExpandedPostSync"/>）で求める。周の後に足す暗黙の項目（端が消える
    /// 外部キーの削除）だけで作り直す表は数えないので、その表の列の追加は作り直しが受けるのに外して名指しする（保守側）。
    /// 規則の表では周の中の最後に置く。ほかの規則が項目を外して作り直す表が減ると、この規則の外す項目が増えるだけ（単調）で、外すのは
    /// 列の追加だけなので作り直す表を変えない。Detail は「列名 (表が断る型)」。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeAddColumnsRefusedByTableTypes(
        SelectionState state,
        SelectionContext context
    )
    {
        var restrictions = context.PlanContext?.ColumnTypeRestrictions ?? [];

        if (restrictions.Count == 0 || context.LiveSchema is null)
        {
            return [];
        }

        var rebuilt = context.IsRebuildDialect
            ? TableRebuildSynthesis.RebuiltTables(
                state.ExpandedPostSync,
                context.LiveSchema,
                context.Capabilities
            )
            : EmptyTableSet;
        var withdrawals = new List<Withdrawal>();

        foreach (
            var item in state.Items.Where(i =>
                i.Kind == SchemaDiffKind.AddColumn && i.Column is not null
            )
        )
        {
            var table = SchemaNames.ToStoredForm(item.TableName);

            if (rebuilt.Contains(table))
            {
                continue;
            }

            var restriction = restrictions.FirstOrDefault(r =>
                SchemaNames.AreSame(r.TableName, table)
            );
            var refused = restriction?.RefusedTypeOf(item.Column!);

            if (refused is null)
            {
                continue;
            }

            var warning = new SyncPlanWarning(
                SyncPlanWarningKind.AddColumnTypeRefusedByTable,
                table,
                $"{item.Column!.Name} ({refused})"
            );
            withdrawals.Add(new Withdrawal(item, [warning]));
        }

        return withdrawals;
    }
}
