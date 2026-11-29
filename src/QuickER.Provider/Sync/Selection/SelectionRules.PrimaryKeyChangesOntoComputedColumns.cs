using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 選んだ主キーの変更（<see cref="SchemaDiffKind.AlterPrimaryKey"/>）のうち、DB が主キーへ入れられない計算列を新しい主キーへ入れるものを
    /// 計画から外し、<see cref="SyncPlanWarningKind.PrimaryKeyOnComputedColumn"/> で名指しする（方言の宣言
    /// <see cref="SyncDialectCapabilities.ComputedColumnInPrimaryKey"/>）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 数える列は、新しい主キーの列のうち、DB の今の表で計算列で、DB の今の主キーに無い列（既に主キーにある計算列は DB が持てている）。
    /// <see cref="ComputedColumnInPrimaryKey.Refused"/> の方言はどの計算列も、<see cref="ComputedColumnInPrimaryKey.RefusedWhenNullable"/> の方言は
    /// DB で NULL 許容の計算列だけを数える（計算列の NULL 許容は式が決め、同期では変えられない）。
    /// </para>
    /// <para>
    /// 外さないと、主キーの解除の後に付与が断られる（SQL Server 8111・MySQL 3106）。暗黙コミットの方言（MySQL）では主キーが消えたまま残る。
    /// 規則の表では周の前の表（<see cref="BeforeRounds"/>）に置く。判定が選んだ項目と DB の今の図だけで決まり（ほかの規則が外す項目で答えが
    /// 変わらない）、外した主キーの変更を前提にする項目（新しい主キーを参照する外部キーの追加など）は周の中の依存の除外
    /// （<see cref="ExcludeItemsRequiringUnselected"/>）が外せるため。
    /// Detail は数えた計算列の名前（DB の綴り）をカンマ区切りで並べたもの。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludePrimaryKeyChangesOntoComputedColumns(
        SelectionState state,
        SelectionContext context
    )
    {
        var treatment = context.Capabilities.ComputedColumnInPrimaryKey;

        if (context.LiveSchema is null || treatment == ComputedColumnInPrimaryKey.Accepted)
        {
            return [];
        }

        var withdrawals = new List<Withdrawal>();

        foreach (
            var change in state.Items.Where(i =>
                i.Kind == SchemaDiffKind.AlterPrimaryKey && i.Entity is not null
            )
        )
        {
            var table = SchemaNames.ToStoredForm(change.TableName);

            if (!context.LiveSchema.Tables.TryGet(table, out var live))
            {
                continue;
            }

            var livePrimaryKey = live.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();
            var refused = change
                .Entity!.GetPrimaryKeyColumnsInOrder()
                .Select(key =>
                    live.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, key.Name))
                )
                .OfType<Column>()
                .Where(c =>
                    c.IsComputed
                    && !livePrimaryKey.Any(name => SchemaNames.AreSame(name, c.Name))
                    && (
                        treatment == ComputedColumnInPrimaryKey.Refused
                        || ColumnNullability.AllowsNull(c)
                    )
                )
                .Select(c => c.Name)
                .ToList();

            if (refused.Count == 0)
            {
                continue;
            }

            var warning = new SyncPlanWarning(
                SyncPlanWarningKind.PrimaryKeyOnComputedColumn,
                table,
                string.Join(", ", refused)
            );
            withdrawals.Add(new Withdrawal(change, [warning]));
        }

        return withdrawals;
    }
}
