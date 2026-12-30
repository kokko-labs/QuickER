using System.Collections.Generic;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Assessment;

internal static partial class AssessmentRules
{
    /// <summary>
    /// DB にある外部キーのうち、この同期の列の変更で同期後に両端の型が並べられなくなるものを、
    /// <see cref="SyncPlanWarningKind.ForeignKeyColumnTypeMismatch"/> で名指しする（明示的に外す外部キーは除く）
    /// </summary>
    /// <param name="facts">計画の事実（<see cref="AssessmentFacts.PostSync"/>・<see cref="AssessmentFacts.Live"/>・<see cref="AssessmentFacts.Capabilities"/>）</param>
    /// <returns>名指しの警告（DB の今の図の外部キーの並び。Detail は制約の実効名）</returns>
    /// <remarks>
    /// <para>
    /// 逐次 DDL の方言（どの方言も）で名指しする。計画は、付け直せると言い切れない外部キー
    /// （<see cref="PlanFacts.CannotReaddWithPostSyncTypes"/>）を外し直さないので、外部キーを張ったまま列を変え、DB が断れば列の変更が何も
    /// 変えずに失敗する。Oracle の固定長の長さ違いのように、付けられるが後の行を断ることがある組は、外し直す外部キーもここで名指しする。
    /// 判定は <see cref="PlanFacts.HasPostSyncTypeMismatch"/>（DB が受け入れている組は数えない）。
    /// </para>
    /// <para>
    /// テーブル再構築の方言（<see cref="AssessmentFacts.IsTableRebuildDialect"/>）では何も返さない。再構築の方言は外部キーを外し直さず、
    /// 子の表の外部キーの宣言を残したまま表ごと作り直すので、外し直さない外部キーとして名指しする対象が無い。DB の今の図が無くても
    /// 何も返さない。
    /// </para>
    /// </remarks>
    public static IEnumerable<SyncPlanWarning> WarnLiveForeignKeysWithPostSyncTypeMismatch(
        AssessmentFacts facts
    )
    {
        var postSync = facts.PostSync;
        var capabilities = facts.Capabilities;
        var liveSchema = facts.Live;
        var warnings = new List<SyncPlanWarning>();

        if (facts.IsTableRebuildDialect || liveSchema is null)
        {
            return warnings;
        }

        var limit = capabilities.IdentifierLengthLimit;
        var typeDecidingColumns = postSync.TypeDecidingColumns;
        var explicitlyDropped = postSync.DroppedForeignKeys;

        foreach (var fk in liveSchema.ForeignKeys)
        {
            var childTable = SchemaDiffService.NormalizeTable(fk.Child);
            var parentTable = SchemaDiffService.NormalizeTable(fk.Parent);

            if (
                !explicitlyDropped.Contains(
                    PlanIdentity.ForeignKeyKey(
                        childTable,
                        parentTable,
                        fk.ColumnPairs,
                        fk.Relationship,
                        limit
                    )
                )
                && PlanFacts.HasPostSyncTypeMismatch(
                    fk,
                    childTable,
                    parentTable,
                    typeDecidingColumns,
                    capabilities
                )
            )
            {
                warnings.Add(
                    new SyncPlanWarning(
                        SyncPlanWarningKind.ForeignKeyColumnTypeMismatch,
                        childTable,
                        PlanIdentity.ResolveForeignKeyName(
                            fk.Relationship,
                            childTable,
                            parentTable,
                            limit,
                            liveSchema
                        )
                    )
                );
            }
        }

        return warnings;
    }
}
