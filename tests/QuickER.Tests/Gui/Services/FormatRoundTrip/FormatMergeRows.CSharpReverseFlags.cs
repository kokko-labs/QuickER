using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// C# リバースのマージ取込が図だけの印（論理の制約の印とグラフ保存の対象にしない印）を取込の印で採る行
/// （生成コードは印を属性に刻むので、製品の CodeReverseCommandService は印を運ぶ取込として Reconcile を呼ぶ。
/// src/QuickER.Provider/CLAUDE.md「論理の制約と差分」）
/// </summary>
internal static partial class FormatMergeRows
{
    private static IEnumerable<ScenarioRow<FormatMerge>> CSharpDiagramOnlyFlagMergeRows() =>
        [
            Merge(
                    FormatMergePath.CSharpReverse,
                    "merge-csharp-diagram-only-flags-carried-by-code-are-kept",
                    "C# リバースのマージ取込: 論理のリレーション・論理の一意制約・グラフ保存の対象にしないリレーションを持つ図の生成コードを取り込み直すと、3 つの印がそのまま残る"
                )
                .Current(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: true,
                        logicalUnique: true,
                        excluded: true
                    )
                )
                .Imported(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: true,
                        logicalUnique: true,
                        excluded: true
                    )
                )
                .Expect(e =>
                {
                    e.Merged.Count("Relationship *", 2)
                        .Count("Logical relationship *", 1)
                        .Count("GraphSaveExcluded relationship *", 1)
                        .Count("UniqueSet *", 1)
                        .Single("Logical unique Child(ParentId)");
                    e.That.Add(FlagsOnFirstRelationship(logical: true, excluded: true));
                }),
            Merge(
                    FormatMergePath.CSharpReverse,
                    "merge-csharp-diagram-only-flags-cleared-in-code-replace-current",
                    "C# リバースのマージ取込: 印を刻まない生成コード（印の無い図から生成したコード）を取り込むと、現在の図の 3 つの印を保たずに取込の印を採る"
                )
                .Current(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: true,
                        logicalUnique: true,
                        excluded: true
                    )
                )
                .Imported(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: false,
                        logicalUnique: false,
                        excluded: false
                    )
                )
                .Expect(e =>
                    e.Merged.Count("Relationship *", 2)
                        .Count("UniqueSet *", 1)
                        .None("Logical relationship *")
                        .None("GraphSaveExcluded relationship *")
                        .None("Logical unique *")
                ),
            Merge(
                    FormatMergePath.CSharpReverse,
                    "merge-csharp-diagram-only-flags-set-in-code-are-taken",
                    "C# リバースのマージ取込: 現在の図に無い 3 つの印を刻んだ生成コードを取り込むと、取込の印を採る"
                )
                .Current(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: false,
                        logicalUnique: false,
                        excluded: false
                    )
                )
                .Imported(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: true,
                        logicalUnique: true,
                        excluded: true
                    )
                )
                .Expect(e =>
                {
                    e.Merged.Count("Logical relationship *", 1)
                        .Count("GraphSaveExcluded relationship *", 1)
                        .Single("Logical unique Child(ParentId)");
                    e.That.Add(FlagsOnFirstRelationship(logical: true, excluded: true));
                }),
            // 印は互いに独立に運ぶ（論理でないグラフ保存の外のリレーション・グラフ保存の対象の論理のリレーション）
            Merge(
                    FormatMergePath.CSharpReverse,
                    "merge-csharp-graph-save-flag-without-logical-is-taken-alone",
                    "C# リバースのマージ取込: グラフ保存の対象にしない印だけを刻んだ生成コードは、論理の印を付けずにグラフ保存の印だけを採る"
                )
                .Current(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: false,
                        logicalUnique: false,
                        excluded: false
                    )
                )
                .Imported(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: false,
                        logicalUnique: false,
                        excluded: true
                    )
                )
                .Expect(e =>
                {
                    e.Merged.Count("GraphSaveExcluded relationship *", 1)
                        .None("Logical relationship *")
                        .None("Logical unique *");
                    e.That.Add(FlagsOnFirstRelationship(logical: false, excluded: true));
                }),
            Merge(
                    FormatMergePath.CSharpReverse,
                    "merge-csharp-logical-flag-without-graph-save-is-taken-alone",
                    "C# リバースのマージ取込: 論理の印だけを刻んだ生成コードは、グラフ保存の印を付けずに論理の印だけを採る"
                )
                .Current(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: false,
                        logicalUnique: false,
                        excluded: false
                    )
                )
                .Imported(() =>
                    CSharpFlagsDiagram(
                        logicalRelationship: true,
                        logicalUnique: false,
                        excluded: false
                    )
                )
                .Expect(e =>
                {
                    e.Merged.Count("Logical relationship *", 1)
                        .None("GraphSaveExcluded relationship *")
                        .None("Logical unique *");
                    e.That.Add(FlagsOnFirstRelationship(logical: true, excluded: false));
                }),
        ];

    /// <summary>
    /// <see cref="FormatShapeRows.LogicalRelationshipDiagram"/> の 2 本のリレーションと Child.ParentId の一意制約を持つ図。
    /// ParentId → Id（FK_Child_Parent_Logical）だけに印を付け、BackupParentId → Id（FK_Child_Parent_Backup）はいつも印を持たない
    /// </summary>
    /// <param name="logicalRelationship">FK_Child_Parent_Logical を論理にするか</param>
    /// <param name="logicalUnique">一意制約を論理にするか</param>
    /// <param name="excluded">FK_Child_Parent_Logical をグラフ保存の対象にしないか</param>
    private static ErDiagram CSharpFlagsDiagram(
        bool logicalRelationship,
        bool logicalUnique,
        bool excluded
    )
    {
        var diagram = FormatShapeRows.LogicalRelationshipDiagram();
        var child = diagram.Entities[1];

        diagram.Relationships[0].IsLogical = logicalRelationship;
        diagram.Relationships[0].ExcludeFromGraphSave = excluded;
        child.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "UQ_Child_ParentId",
                ColumnIds = [child.Columns[1].Id],
                IsLogical = logicalUnique,
            }
        );

        return diagram;
    }

    /// <summary>
    /// マージ後の FK_Child_Parent_Logical が指定の印を持ち、FK_Child_Parent_Backup が印を持たないことの表明
    /// （リレーションの鍵の番号は取込の並びで決まるので、制約名で引く）
    /// </summary>
    /// <param name="logical">FK_Child_Parent_Logical の論理の印</param>
    /// <param name="excluded">FK_Child_Parent_Logical のグラフ保存の対象にしない印</param>
    private static (string, Func<ErDiagram, FormatMergeOutcome, bool>) FlagsOnFirstRelationship(
        bool logical,
        bool excluded
    ) =>
        (
            $"FK_Child_Parent_Logical の印が論理={logical}・グラフ保存の外={excluded}で、FK_Child_Parent_Backup は印を持たない",
            (_, outcome) =>
            {
                var flagged = outcome.Merged.Relationships.Single(r =>
                    r.ConstraintName == "FK_Child_Parent_Logical"
                );
                var plain = outcome.Merged.Relationships.Single(r =>
                    r.ConstraintName == "FK_Child_Parent_Backup"
                );

                return flagged.IsLogical == logical
                    && flagged.ExcludeFromGraphSave == excluded
                    && !plain.IsLogical
                    && !plain.ExcludeFromGraphSave;
            }
        );
}
