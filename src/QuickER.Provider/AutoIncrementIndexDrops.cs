using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>自動採番の列を支える最後の索引になる一意制約（差分が削除を出さない一意制約）の照合</summary>
/// <remarks>
/// <para>
/// MySQL は、自動採番（<c>AUTO_INCREMENT</c>）の列で始まる索引が 1 つも無い表を許さず、最後の 1 つを外す文をエラー 1075 で断る。
/// 図は自動採番を持たないので、採番のために作った一意制約（<c>serial</c> の列の一意の索引など）は「図に無い制約」として
/// 削除の項目になり、選ぶと必ず断られ、選ばなければ差分に残り続ける。列が図に残る間は、支えになる 1 つの削除を出さない。
/// </para>
/// <para>
/// 支えに数えるのは、取込の事実（<see cref="SchemaAutoIncrementColumn.LeadingIndexes"/>）のうち、同期の後も今の形で残る索引
/// （主キー・図が持たない一意でない索引・削除も作り直しも差分に無い一意制約）。残る索引があれば、削除は通るので全部出す。
/// 無ければ、削除の項目になった一意制約のうち DB の並びで最初の 1 つだけを外し、ほかの削除は出す。
/// 作り直す一意制約を支えに数えないのは、作り直しが先に索引を外すため（支えに数えると、外す文が全部流れて最後の 1 つが断られる）。
/// </para>
/// <para>
/// 列そのものを消す差分があるときは外さない。列と一緒に消える一意制約の削除は通り、採番は外す文が一緒に外す
/// （<see cref="Sync.Steps.DropUniqueConstraintStep.LeadingColumnDropped"/>）。
/// </para>
/// </remarks>
internal static class AutoIncrementIndexDrops
{
    /// <summary>自動採番の列を支える最後の索引になる一意制約の、純粋な削除の項目を差分から外す</summary>
    /// <param name="items">差分の項目（作り直しへ畳み、論理の制約と同じ列の制約の削除を外した後の並び）</param>
    /// <param name="columns">DB の自動採番の列（自動採番の列が索引を要らない方言では空）</param>
    public static void Exclude(
        List<SchemaDiffItem> items,
        IReadOnlyList<SchemaAutoIncrementColumn> columns
    )
    {
        foreach (var column in columns)
        {
            var ofTable = items
                .Where(i =>
                    SchemaNames.AreSame(SchemaNames.ToStoredForm(i.TableName), column.TableName)
                )
                .ToList();

            if (ofTable.Any(i => RemovesColumn(i, column.ColumnName)))
            {
                continue;
            }

            var drops = new List<SchemaDiffItem>();
            var remains = false;

            foreach (var index in column.LeadingIndexes)
            {
                if (Find(ofTable, SchemaDiffKind.DropUniqueConstraint, index) is { } drop)
                {
                    drops.Add(drop);
                }
                else if (Find(ofTable, SchemaDiffKind.AlterUniqueConstraint, index) is null)
                {
                    remains = true;
                }
            }

            if (!remains && drops.Count > 0)
            {
                items.Remove(drops[0]);
            }
        }
    }

    /// <summary>項目が列を消すか</summary>
    private static bool RemovesColumn(SchemaDiffItem item, string column) =>
        item.Kind == SchemaDiffKind.DropColumn && SchemaNames.AreSame(item.ColumnName, column);

    /// <summary>DB の索引の名前が合う項目（作り直しの項目は、外す側の名前で比べる）</summary>
    private static SchemaDiffItem? Find(
        IEnumerable<SchemaDiffItem> items,
        SchemaDiffKind kind,
        string index
    ) =>
        items.FirstOrDefault(i =>
            i.Kind == kind
            && SchemaNames.AreSame((i.ReplacedUniqueConstraint ?? i).UniqueConstraintName, index)
        );
}
