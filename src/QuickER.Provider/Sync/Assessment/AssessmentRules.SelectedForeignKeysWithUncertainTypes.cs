using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Assessment;

internal static partial class AssessmentRules
{
    /// <summary>
    /// 選んだ外部キーの追加（作り直しは展開後の追加）のうち、同期後の両端の型の組を DB が受けるとも必ず断るとも言えないものを
    /// <see cref="SyncPlanWarningKind.SelectedForeignKeyTypesUncertain"/> で名指しする
    /// </summary>
    /// <param name="facts">計画の事実（<see cref="AssessmentFacts.PostSync"/>・<see cref="AssessmentFacts.Live"/>・<see cref="AssessmentFacts.Capabilities"/>）</param>
    /// <returns>名指しの警告（外部キーごとに 1 件）</returns>
    /// <remarks>
    /// 測っていない組と、付いても行を断ることがある組（<see cref="ForeignKeyAdditions.TypedPairs"/> の答え）。必ず断る組は
    /// <see cref="RefusedChanges"/> が挙げる。テーブル再構築の方言と DB の今の図の無い計画では何も返さない。
    /// </remarks>
    public static IEnumerable<SyncPlanWarning> WarnSelectedForeignKeysWithUncertainTypes(
        AssessmentFacts facts
    )
    {
        if (facts.IsTableRebuildDialect || facts.Live is null)
        {
            yield break;
        }

        foreach (
            var add in facts.PostSync.Items.Where(i =>
                i.Kind == SchemaDiffKind.AddForeignKey
                && i.ChildEntity is not null
                && i.ParentEntity is not null
            )
        )
        {
            var childTable = SchemaDiffService.NormalizeTable(add.ChildEntity!);
            var uncertain = ForeignKeyAdditions
                .TypedPairs(
                    childTable,
                    SchemaDiffService.NormalizeTable(add.ParentEntity!),
                    SyncScriptBuilderHelper.ResolveColumnPairs(add),
                    add.ChildEntity!,
                    add.ParentEntity!,
                    facts.PostSync,
                    facts.Live,
                    facts.Capabilities
                )
                .Where(pair =>
                    pair.Verdict
                        is not (
                            ForeignKeyAdditionVerdict.Accepts
                            or ForeignKeyAdditionVerdict.Refuses
                        )
                )
                .Select(pair =>
                    $"{pair.Child.Column} {pair.Child.DataType} → {pair.Parent.Column} {pair.Parent.DataType}"
                )
                .ToList();

            if (uncertain.Count > 0)
            {
                yield return new SyncPlanWarning(
                    SyncPlanWarningKind.SelectedForeignKeyTypesUncertain,
                    childTable,
                    $"{PlanIdentity.SelectedForeignKeyName(add, facts.Capabilities.IdentifierLengthLimit)} ({string.Join(", ", uncertain)})"
                );
            }
        }
    }
}
