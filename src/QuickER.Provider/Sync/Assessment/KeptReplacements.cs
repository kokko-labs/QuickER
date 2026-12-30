using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Assessment;

/// <summary>
/// 作り直しのうち、新しい側が断られるので古い側を外さずに残すものの判定（DDL が暗黙コミットされる方言）
/// </summary>
/// <remarks>
/// <para>
/// 外してから新しい側が断られると、古い制約が DB から消えたまま残る。残せば、同期は新しい側の文で止まるだけで、制約を失わない。
/// </para>
/// <list type="bullet">
/// <item>
/// 新しい側が必ず断られる（<see cref="RefusedChanges"/>）作り直し。判定は古い側を外した後の状態で行うので、古い側を外せば通る形（同じ名前・
/// 同じ定義）はここに入らず、今までどおり外して付ける。
/// </item>
/// <item>
/// 新しい側が通ると言い切れず（<see cref="SyncDialectCapabilities.CanReaddForeignKeyTypes"/> が偽の組がある）、古い側も同期後の型では付け直せず
/// （<see cref="PlanFacts.CannotReaddWithPostSyncTypes"/>）、2 つの名前が重なる外部キーの作り直し。残した古い側の名前が新しい側を必ず断らせる
/// ので、答えが「止まります」に決まる。名前が重ならなければ、残すと 2 本になるので外す。
/// </item>
/// </list>
/// </remarks>
internal static class KeptReplacements
{
    /// <summary>古い側を外さない作り直しの項目（既に残すと決めた項目は返さない）</summary>
    /// <param name="walk">前寄せを当てる前の文の並びを歩いた結果</param>
    /// <param name="refused">その並びの必ず断られる変更</param>
    /// <param name="facts">計画の事実（DB の今の図があること）</param>
    /// <param name="kept">既に残すと決めた項目</param>
    public static IReadOnlyList<SchemaDiffItem> Find(
        PlanWalk walk,
        IReadOnlyList<RefusedChange> refused,
        AssessmentFacts facts,
        IReadOnlySet<SchemaDiffItem> kept
    ) =>
        [
            .. refused
                .Select(r => r.Item)
                .Concat(
                    walk.Positions.Select(p => p.Step)
                        .OfType<AddForeignKeyStep>()
                        .Where(add => MayLoseBothSides(add, facts))
                        .Select(add => ((SelectedOrigin)add.Origin).Item)
                )
                .Where(item =>
                    item.ReplacedForeignKey is not null || item.ReplacedUniqueConstraint is not null
                )
                .Where(item => !kept.Contains(item))
                .Distinct(ReferenceEqualityComparer.Instance)
                .Cast<SchemaDiffItem>(),
        ];

    /// <summary>新しい側が通ると言い切れず、断られると古い側も戻せない、名前の重なる作り直しか</summary>
    private static bool MayLoseBothSides(AddForeignKeyStep add, AssessmentFacts facts)
    {
        if (
            add.Origin is not SelectedOrigin(var item)
            || item.ReplacedForeignKey is not { } replaced
            || item.ChildEntity is not { } child
            || item.ParentEntity is not { } parent
            || facts.Live!.ForeignKeys.FirstOrDefault(fk =>
                ReferenceEquals(fk.Relationship, replaced.Relationship)
            )
                is not { } old
        )
        {
            return false;
        }

        var capabilities = facts.Capabilities;
        var limit = capabilities.IdentifierLengthLimit;
        var oldChild = SchemaDiffService.NormalizeTable(old.Child);
        var childTable = SchemaNames.ToStoredForm(add.ChildTable);

        return ForeignKeyAdditions
                .TypedPairs(
                    childTable,
                    SchemaNames.ToStoredForm(add.ParentTable),
                    add.ColumnPairs,
                    child,
                    parent,
                    facts.PostSync,
                    facts.Live,
                    capabilities
                )
                .Any(pair =>
                    !capabilities.CanReaddForeignKeyTypes(pair.Child.DataType, pair.Parent.DataType)
                )
            && PlanFacts.CannotReaddWithPostSyncTypes(
                old,
                oldChild,
                SchemaDiffService.NormalizeTable(old.Parent),
                facts.PostSync.TypeDecidingColumns,
                capabilities
            )
            && capabilities.ConstraintNamesCollide(
                new ConstraintNameUse(
                    ForeignKeyStepNames.Added(add, limit),
                    childTable,
                    ConstraintNameKind.ForeignKey
                ),
                new ConstraintNameUse(
                    facts.Live.ForeignKeyNames(limit)[old.Relationship],
                    oldChild,
                    ConstraintNameKind.ForeignKey
                )
            );
    }
}
