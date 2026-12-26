using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 図で型の無い列の追加・変更と、その列を持つ表の追加を計画から外し、<see cref="SyncPlanWarningKind.ColumnWithoutType"/> で名指しする
    /// （<see cref="SyncDialectCapabilities.AllowsColumnWithoutType"/> が <c>false</c> の方言のみ）
    /// </summary>
    /// <remarks>
    /// 型の無い列の文は構文エラーで断られる（判定と理由は <see cref="SqlColumnTypePresence"/>）。図からの DDL は同じ判定で図全体を止めるが、
    /// 同期はその列を書く項目だけを外せばほかの変更を実行できる。名指しは列ごとに 1 件。外した追加を前提にする項目は、後の依存の除外
    /// （<see cref="ExcludeItemsRequiringUnselected"/>）が外す。
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeColumnsWithoutType(
        SelectionState state,
        SelectionContext context
    )
    {
        if (context.Capabilities.AllowsColumnWithoutType)
        {
            return [];
        }

        var withdrawals = new List<Withdrawal>();

        foreach (var item in state.Items)
        {
            IEnumerable<Column> written = item switch
            {
                { Kind: SchemaDiffKind.AddTable, Entity: { } entity } => entity.Columns,
                {
                    Kind: SchemaDiffKind.AddColumn or SchemaDiffKind.AlterColumn,
                    Column: { } column
                } => [column],
                _ => [],
            };
            var warnings = written
                .Where(SqlColumnTypePresence.HasNoType)
                .Select(column => new SyncPlanWarning(
                    SyncPlanWarningKind.ColumnWithoutType,
                    SchemaNames.ToStoredForm(item.TableName),
                    column.Name
                ))
                .ToList();

            if (warnings.Count > 0)
            {
                withdrawals.Add(new Withdrawal(item, warnings));
            }
        }

        return withdrawals;
    }
}
