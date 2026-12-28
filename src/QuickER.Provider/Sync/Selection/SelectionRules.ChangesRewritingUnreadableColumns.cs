using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Scheduling;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// カタログが正しく返さない定義を書き直して壊す列の変更（列の変更・説明・列順）を計画から外し、
    /// <see cref="SyncPlanWarningKind.ColumnDefinitionUnreadable"/> で名指しする（取込の事実 <see cref="SyncPlanContext.ColumnRewriteCheck"/>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 壊すかの判定は方言の事実（<see cref="IColumnRewriteCheck"/>＝MySQL）が持つ。説明と列順の文は、同じ同期の表の追加・列の追加・列の変更の後に
    /// 流れて列の定義をもう一度読むので、その文が書く型で判定する：図に本当の選択肢を書いた型の変更は残しても、続けて説明を変えると壊れる。
    /// 選択肢のある型をやめる変更が残れば、説明も列順も壊れない。
    /// </para>
    /// <para>
    /// 列順の項目は表に 1 つで、動く列（<see cref="ColumnReorders.BuildReorderPlans"/>）の 1 つでも壊れるなら項目ごと外す。動かない列は
    /// 書き直さないので数えない。Detail は「列名 (カタログが返した定義)」で、壊れる列ごとに 1 件。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeChangesRewritingUnreadableColumns(
        SelectionState state,
        SelectionContext context
    )
    {
        if (context.PlanContext?.ColumnRewriteCheck is not { } check)
        {
            return [];
        }

        var withdrawals = new List<Withdrawal>();

        foreach (var item in state.Items)
        {
            var warnings = UnreadableColumnsOf(item, state, context, check)
                .Select(unreadable => new SyncPlanWarning(
                    SyncPlanWarningKind.ColumnDefinitionUnreadable,
                    SchemaNames.ToStoredForm(item.TableName),
                    $"{unreadable.Column} ({unreadable.Definition})"
                ))
                .ToList();

            if (warnings.Count > 0)
            {
                withdrawals.Add(new Withdrawal(item, warnings));
            }
        }

        return withdrawals;
    }

    /// <summary>項目が書き直して壊す列と、読めない定義の表記</summary>
    private static IEnumerable<(string Column, string Definition)> UnreadableColumnsOf(
        SchemaDiffItem item,
        SelectionState state,
        SelectionContext context,
        IColumnRewriteCheck check
    )
    {
        var table = SchemaNames.ToStoredForm(item.TableName);

        IEnumerable<string> rewritten = item.Kind switch
        {
            SchemaDiffKind.SetColumnDescription when item.Column is { } column => [column.Name],
            SchemaDiffKind.ReorderColumns => ColumnReorders
                .BuildReorderPlans([.. state.Items], context.LiveSchema)
                .Where(plan => plan.SourceItems.Contains(item))
                .SelectMany(plan => plan.Moves)
                .Select(move => move.Column.Name),
            _ => [],
        };

        foreach (var column in rewritten)
        {
            if (
                check.UnreadablePartOfRewrite(table, column, WrittenType(state, table, column)) is
                { } definition
            )
            {
                yield return (column, definition);
            }
        }

        if (
            item is { Kind: SchemaDiffKind.AlterColumn, Column: { } altered }
            && check.UnreadablePartOfTypeChange(table, altered.Name, altered.DataType) is { } part
        )
        {
            yield return (altered.Name, part);
        }
    }

    /// <summary>選んだ表の追加・列の追加・列の変更が書く、その列の型の表記（どれも無ければ <c>null</c>）</summary>
    private static string? WrittenType(SelectionState state, string table, string column) =>
        state
            .Items.Where(i => SchemaNames.AreSame(SchemaNames.ToStoredForm(i.TableName), table))
            .Select(i =>
                i.Kind switch
                {
                    SchemaDiffKind.AddTable => i
                        .Entity?.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, column))
                        ?.DataType,
                    SchemaDiffKind.AddColumn
                    or SchemaDiffKind.AlterColumn
                        when i.Column is { } written && SchemaNames.AreSame(written.Name, column) =>
                        i.Column.DataType,
                    _ => null,
                }
            )
            .FirstOrDefault(type => type is not null);
}
