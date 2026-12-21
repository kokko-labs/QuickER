using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 選んだ外部キーの追加・作り直しのうち、同期の実行器の接続では外部キーの検査が断られる親のキー（取込の事実
    /// <see cref="SyncPlanContext.UncheckableParentKeys"/>）を参照するものを計画から外し、
    /// <see cref="SyncPlanWarningKind.ForeignKeyToUncheckableParentKey"/> で名指しする
    /// </summary>
    /// <param name="state">選択済みの項目（外部キーの作り直しは展開前）</param>
    /// <param name="context">文脈（取込の事実・DB の今の外部キー・識別子の上限）</param>
    /// <returns>取り下げ（外部キーの項目の並びの順。表の追加は、その表の最初の外部キーの位置）</returns>
    /// <remarks>
    /// <para>
    /// 対象は、選んだ外部キーの追加（<see cref="SchemaDiffKind.AddForeignKey"/>）と作り直し（<see cref="SchemaDiffKind.AlterForeignKey"/>＝
    /// 新しい側の親と列）のうち、親の表と参照する親の列の集合が事実の表と列の集合に一致するもの（名前は <see cref="SchemaNames"/> の規則、
    /// 列は集合で比べる）。実行器は同期の後に子の表の <c>PRAGMA foreign_key_check</c> を流すので、こうした外部キーを足すと検査が
    /// 「no such collation sequence」で断られ、名指しなしに同期全体が巻き戻る。
    /// </para>
    /// <para>
    /// 子の表が DB にあり、その表が検査の断られる親のキー（事実のどれでも。足す外部キーの親と同じでなくてよい）を参照する外部キーを
    /// DB で既に持つときは外さない。実行器は同期の前から検査が断られる子の表を表ごと比べないので、外部キーを足しても後の検査で断られない。
    /// </para>
    /// <para>
    /// 子の表がこの同期で足す表なら、外部キーの項目でなく表の追加の項目を外す（警告はその表の対象の外部キーごとに 1 件で、1 つの取り下げに
    /// まとめる）。実行器は同期で作った表も検査するので、外部キーを足したまま表を作ると後の検査で断られる。外部キーだけを外すと、
    /// 図が求める外部キーの無い表が黙って作られる（部分的な定義のまま成功する）。外した表の外部キーの項目は、規則の表でこの規則より前の
    /// 依存の除外（<see cref="ExcludeItemsRequiringUnselected"/>）が次の周で <see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/> で外す。
    /// </para>
    /// <para>
    /// 親の表を同じ同期で作り直すときも外す（保守側）。作り直しは列の照合順序を落とすので検査は通りうるが、作り直しが外れるかは
    /// ほかの規則に依り、この規則は親の表の作り直しを読まない。
    /// </para>
    /// <para>
    /// 取込の事実と項目そのもの（と DB の今の外部キー）だけで外すので、ほかの項目が外れても外す項目は変わらない（単調）。だから
    /// 先回りの並び（<see cref="MonotoneRounds"/>）に入る。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludeForeignKeysToUncheckableParentKeys(
        SelectionState state,
        SelectionContext context
    )
    {
        var facts = context.PlanContext?.UncheckableParentKeys ?? [];

        if (facts.Count == 0)
        {
            return [];
        }

        var limit = context.Capabilities.IdentifierLengthLimit;
        var liveForeignKeys = context.LiveSchema?.ForeignKeys ?? [];
        var addedTables = state
            .Items.Where(i => i.Kind == SchemaDiffKind.AddTable)
            .GroupBy(i => SchemaNames.ToStoredForm(i.TableName), SchemaNames.Comparer)
            .ToDictionary(g => g.Key, g => g.First(), SchemaNames.Comparer);

        // 取り下げる項目（外部キーの項目か表の追加の項目）ごとの警告を、最初に現れた順に持つ
        var targets = new List<SchemaDiffItem>();
        var warningsByTarget = new Dictionary<SchemaDiffItem, List<SyncPlanWarning>>(
            ReferenceEqualityComparer.Instance
        );

        foreach (
            var item in state.Items.Where(i =>
                i.Kind is SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey
                && i.ChildEntity is not null
                && i.ParentEntity is not null
            )
        )
        {
            var childTable = SchemaDiffService.NormalizeTable(item.ChildEntity!);
            var parentTable = SchemaDiffService.NormalizeTable(item.ParentEntity!);
            var parentColumns = ForeignKeyColumnPairResolver
                .ParentColumns(SyncScriptBuilderHelper.ResolveColumnPairs(item))
                .ToHashSet(SchemaNames.Comparer);
            var fact = facts.FirstOrDefault(key => IsSameKey(key, parentTable, parentColumns));

            if (fact is null)
            {
                continue;
            }

            // 子の表が検査の断られる親のキー（どれでも）への外部キーを DB で既に持てば、実行器は同期の前から子の表の検査を比べない
            if (
                liveForeignKeys.Any(fk =>
                    SchemaNames.AreSame(SchemaDiffService.NormalizeTable(fk.Child), childTable)
                    && facts.Any(key =>
                        IsSameKey(
                            key,
                            SchemaDiffService.NormalizeTable(fk.Parent),
                            ForeignKeyColumnPairResolver
                                .ParentColumns(fk.ColumnPairs)
                                .ToHashSet(SchemaNames.Comparer)
                        )
                    )
                )
            )
            {
                continue;
            }

            var target = addedTables.GetValueOrDefault(childTable) ?? item;
            var warning = new SyncPlanWarning(
                SyncPlanWarningKind.ForeignKeyToUncheckableParentKey,
                childTable,
                $"{PlanIdentity.SelectedForeignKeyName(item, limit)} ({parentTable}: {fact.Detail})"
            );

            if (!warningsByTarget.TryGetValue(target, out var warnings))
            {
                warnings = [];
                warningsByTarget[target] = warnings;
                targets.Add(target);
            }

            warnings.Add(warning);
        }

        return [.. targets.Select(target => new Withdrawal(target, warningsByTarget[target]))];
    }

    /// <summary>親の表と参照する親の列の集合が、外部キーの検査が断られる親のキーと同じか</summary>
    private static bool IsSameKey(
        UncheckableParentKey key,
        string parentTable,
        HashSet<string> parentColumns
    ) =>
        SchemaNames.AreSame(key.Table, parentTable)
        && parentColumns.Count > 0
        && parentColumns.SetEquals(key.Columns);
}
