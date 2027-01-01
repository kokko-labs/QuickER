using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Assessment;

internal static partial class AssessmentRules
{
    /// <summary>
    /// 選んだ文を流す間、外れていなければならない DB の外部キーのうち、参照アクション <c>SET NULL</c> で、子の列が同期後に NOT NULL に
    /// なるために付け直せないものを、<see cref="SyncPlanWarningKind.SetNullOnNotNullColumn"/> で名指しする
    /// </summary>
    /// <param name="assessment">計画の事実と、組み立ての結果（外し直しの宣言が答えた制約）</param>
    /// <returns>名指しの警告（DB の今の図の外部キーの並び。Detail は「制約名 (同期後に NOT NULL の子の列, …)」）</returns>
    /// <remarks>
    /// <para>
    /// 作れない方言（<see cref="PlanFacts.BlocksSetNullRebuild"/>）だけ。計画はこの外部キーを外さない
    /// （<see cref="Scheduling.UnreaddableConstraints"/>）。明示的に外す外部キーは見ない。
    /// </para>
    /// <para>
    /// この同期が NOT NULL にする子の列は <see cref="WarnSetNullOnNotNullLiveForeignKeys"/> も同じ値で名指しする（1 件に畳む）。
    /// DB の時点で既に NOT NULL の子の列を名指しするのは、この規則だけ。SQL Server は NOT NULL の子の列へ SET NULL の外部キーを
    /// 足せない（1761）が、外部キーを張ったまま子の列を NOT NULL にする変更は受けるので、その形の DB がある。
    /// </para>
    /// </remarks>
    public static IEnumerable<SyncPlanWarning> WarnDetachedSetNullForeignKeys(
        PlanAssessment assessment
    )
    {
        var postSync = assessment.PostSync;
        var capabilities = assessment.Capabilities;
        var liveSchema = assessment.Live;
        var required = assessment.Schedule.Required;
        var warnings = new List<SyncPlanWarning>();

        if (liveSchema is null || required is null)
        {
            return warnings;
        }

        var limit = capabilities.IdentifierLengthLimit;
        var explicitlyDropped = postSync.DroppedForeignKeys;

        foreach (var fk in liveSchema.ForeignKeys)
        {
            if (!required.ForeignKeys.Contains(fk))
            {
                continue;
            }

            var childTable = SchemaDiffService.NormalizeTable(fk.Child);
            var parentTable = SchemaDiffService.NormalizeTable(fk.Parent);

            if (
                explicitlyDropped.Contains(
                    PlanIdentity.ForeignKeyKey(
                        childTable,
                        parentTable,
                        fk.ColumnPairs,
                        fk.Relationship,
                        limit
                    )
                )
            )
            {
                continue;
            }

            var constraintName = PlanIdentity.ResolveForeignKeyName(
                fk.Relationship,
                childTable,
                parentTable,
                limit,
                liveSchema
            );

            if (PlanFacts.BlocksSetNullRebuild(fk, childTable, capabilities, postSync.AllowsNull))
            {
                warnings.Add(
                    PlanFacts.SetNullWarning(
                        childTable,
                        constraintName,
                        PlanFacts.PostSyncNotNullChildColumns(fk, childTable, postSync.AllowsNull)
                    )
                );
            }
        }

        return warnings;
    }
}
