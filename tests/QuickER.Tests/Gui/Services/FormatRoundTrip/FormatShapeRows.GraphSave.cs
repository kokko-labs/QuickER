using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// グラフ保存の対象にしないリレーションの形の行（Excel 定義書と C# リバースは運び、DBML・Mermaid は印を落として告知する。src/QuickER.Gui/Services/CLAUDE.md「グラフ保存の対象にしない印（Excel 定義書）」）
/// </summary>
internal static partial class FormatShapeRows
{
    private static IEnumerable<ScenarioRow<FormatShape>> GraphSaveRows() =>
        [
            Shape(
                    "graph-save-exclusion-carried-by-excel-reported-by-dbml-mermaid",
                    "グラフ保存の対象にしないリレーション: Excel 定義書はリレーション一覧の最後の列に Excluded と書いて読み戻し、C# リバースは子の側のナビゲーションの cascade の false から読み戻し、DBML・Mermaid は印を落として告知する（対象のリレーションの列は空欄）"
                )
                .Build(GraphSaveExclusionDiagram)
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Relationship *", 2).Single("GraphSaveExcluded *");
                        e.Output.Contains("!L4=Excluded")
                            .Absent("!L5=Excluded")
                            .That(
                                "リレーション一覧の見出し行の最後のセルの列が TableDefinitionDocumentLayout.RelationshipGraphSaveColumn",
                                LastUsedColumnIs(
                                    "Relationship List",
                                    TableDefinitionDocumentLayout.RelationshipHeaderRow,
                                    TableDefinitionDocumentLayout.RelationshipGraphSaveColumn
                                )
                            );
                    },
                    nameof(DiagramExportFormat.Excel)
                )
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Relationship *", 2).Single("GraphSaveExcluded *");
                        // 子の側のナビゲーションの cascade は、印のリレーションだけ false、印の無いリレーションは true
                        e.Output.Contains("\"ParentId\", true, false, false")
                            .Contains("\"BackupParentId\", true, true, false");
                    },
                    CSharpReverseAdapter.Value
                )
                .Expect(
                    e =>
                    {
                        e.OmissionsInclude.Add(ExportOmissionKind.GraphSaveExclusion);
                        e.Imported.Count("Relationship *", 2).None("GraphSaveExcluded *");
                    },
                    nameof(DiagramExportFormat.Dbml),
                    nameof(DiagramExportFormat.Mermaid)
                ),
        ];

    /// <summary>
    /// <see cref="LogicalRelationshipDiagram"/> の 2 本を本物のリレーションにし、ParentId → Id（FK_Child_Parent_Logical）だけを
    /// グラフ保存の対象にしない図
    /// </summary>
    internal static ErDiagram GraphSaveExclusionDiagram()
    {
        var diagram = LogicalRelationshipDiagram();

        foreach (var relationship in diagram.Relationships)
        {
            relationship.IsLogical = false;
        }

        diagram.Relationships[0].ExcludeFromGraphSave = true;
        return diagram;
    }
}
