using ClosedXML.Excel;
using QuickER.Resources;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>Excel 定義書のグラフ保存の対象にしない印（リレーション一覧のグラフ保存の列）の取込の規則の行</summary>
internal static partial class FormatRuleRows
{
    private static IEnumerable<ScenarioRow<FormatRule>> ExcelGraphSaveRules() =>
        [
            ExcelRule(
                    "excel-rule-graph-save-cell-is-read-ignoring-case",
                    "Excel 取込: リレーション一覧のグラフ保存の列の語は大文字小文字を区別せずに読む（excluded もグラフ保存の対象にしないリレーション）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            GraphSaveCell(workbook, "FK_Child_Parent_Logical").Value = "excluded",
                        diagram: FormatShapeRows.GraphSaveExclusionDiagram
                    )
                )
                .Expect(e => e.Imported.Count("Relationship *", 2).Single("GraphSaveExcluded *")),
            ExcelRule(
                    "excel-rule-cleared-graph-save-cell-reads-included-relationship",
                    "Excel 取込: グラフ保存の列を空欄にしたリレーションはグラフ保存の対象として読む"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            GraphSaveCell(workbook, "FK_Child_Parent_Logical").Value = string.Empty,
                        diagram: FormatShapeRows.GraphSaveExclusionDiagram
                    )
                )
                .Expect(e => e.Imported.Count("Relationship *", 2).None("GraphSaveExcluded *")),
            ExcelRule(
                    "excel-rule-workbook-without-graph-save-column-reads-included-relationships",
                    "Excel 取込: グラフ保存の列を持たない書式のブック（見出しも値も無い）は、書式バージョンが同じまま、どのリレーションもグラフ保存の対象として読む"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            RoleSheet(
                                    workbook,
                                    TableDefinitionDocumentLayout.RelationshipsDefinedName
                                )
                                .Column(TableDefinitionDocumentLayout.RelationshipGraphSaveColumn)
                                .Clear(),
                        diagram: FormatShapeRows.GraphSaveExclusionDiagram
                    )
                )
                .Expect(e => e.Imported.Count("Relationship *", 2).None("GraphSaveExcluded *")),
            ExcelRule(
                    "excel-rule-unknown-graph-save-value-is-rejected",
                    "Excel 取込: グラフ保存の列の空欄でも Excluded でもない値は、DB の制約の列と同じく行を名指しして断る"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            GraphSaveCell(workbook, "FK_Child_Parent_Logical").Value = "Logical",
                        diagram: FormatShapeRows.GraphSaveExclusionDiagram
                    )
                )
                .Rejects(
                    InvalidData(
                        string.Format(
                            Strings.TableDoc_RelUnknownGraphSave,
                            TableDefinitionDocumentLayout.RelationshipDataStartRow,
                            "Logical"
                        )
                    )
                ),
        ];

    /// <summary>リレーション一覧で制約名が指定の名前の行の、グラフ保存の列のセル</summary>
    private static IXLCell GraphSaveCell(XLWorkbook workbook, string constraintName) =>
        RelationshipRow(workbook, constraintName)
            .Cell(TableDefinitionDocumentLayout.RelationshipGraphSaveColumn);
}
