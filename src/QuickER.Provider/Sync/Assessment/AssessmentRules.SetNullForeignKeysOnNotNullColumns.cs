using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.Selection;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Assessment;

internal static partial class AssessmentRules
{
    /// <summary>
    /// <see cref="SyncDialectCapabilities.SetNullRequiresNullableChildColumn"/> が <c>false</c> の方言（SET NULL を作れる方言）で、
    /// 選んだ外部キーの追加・作り直しのうち、参照アクション <c>SET NULL</c> を使い、子の列が同期後に NOT NULL になるものを、
    /// <see cref="SyncPlanWarningKind.SetNullOnNotNullColumn"/> で名指しする
    /// </summary>
    /// <param name="facts">計画の事実（<see cref="AssessmentFacts.Settled"/>＝除外を終えた選択済みの項目で外部キーの作り直しは展開前と、その同期後の事実）</param>
    /// <returns>名指しの警告（項目の並びの順。子の表・スクリプトが付ける名前・NOT NULL になる子の列つき）</returns>
    /// <remarks>
    /// <para>
    /// 作れない方言では何もしない（必ず断られる変更として <see cref="RefusedChanges"/> が答える）。除外の周
    /// （<see cref="PlanSelection.ExcludeUntilStable"/>）の後に 1 回だけ、周が止まったときの状態で呼ぶ。周の中で積むと、警告した外部キーが後の周で
    /// 別の理由で外れても、計画に無い外部キーの警告が残る。
    /// </para>
    /// <para>
    /// 子の列の同期後の NULL 許容は、選んだ主キーの変更で主キーに入る列は NOT NULL、選んだ列の変更があればその値、live に在る列は live の値、
    /// live に無い列（追加する表・列）は図の値（<see cref="PostSyncSchema.AllowsNull"/>）。参照アクションは方言が書くもの
    /// （<see cref="PlanFacts.UsesSetNull"/>）で見る＝ON UPDATE を持たない方言（Oracle）の ON UPDATE は数えない。
    /// </para>
    /// </remarks>
    public static IEnumerable<SyncPlanWarning> WarnSetNullForeignKeysOnNotNullColumns(
        AssessmentFacts facts
    )
    {
        var state = facts.Settled;
        var capabilities = facts.Capabilities;
        var warnings = new List<SyncPlanWarning>();

        if (capabilities.SetNullRequiresNullableChildColumn)
        {
            return warnings;
        }

        foreach (var item in state.Items)
        {
            if (
                item.Kind is not (SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey)
                || item.Relationship is null
                || item.ChildEntity is null
                || item.ParentEntity is null
                || !PlanFacts.UsesSetNull(item.Relationship, capabilities)
            )
            {
                continue;
            }

            var child = item.ChildEntity;
            var childTable = SchemaDiffService.NormalizeTable(child);
            var notNull = ForeignKeyColumnPairResolver
                .ChildColumns(SyncScriptBuilderHelper.ResolveColumnPairs(item))
                .Where(column => !state.PostSync.AllowsNull(child, childTable, column))
                .ToList();

            if (notNull.Count > 0)
            {
                warnings.Add(
                    PlanFacts.SetNullWarning(
                        childTable,
                        PlanIdentity.SelectedForeignKeyName(
                            item,
                            capabilities.IdentifierLengthLimit
                        ),
                        notNull
                    )
                );
            }
        }

        return warnings;
    }
}
