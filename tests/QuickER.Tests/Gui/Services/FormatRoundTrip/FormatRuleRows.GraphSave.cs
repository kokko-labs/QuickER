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
                    "Excel 取込: リレーション一覧のグラフ保存の列の語は大文字小文字を区別せずに読む（excluded は対象にしない・INCLUDED は対象にするリレーション）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                        {
                            GraphSaveCell(workbook, "FK_Child_Parent_Logical").Value = "excluded";
                            GraphSaveCell(workbook, "FK_Child_Parent_Backup").Value = "INCLUDED";
                        },
                        diagram: FormatShapeRows.GraphSaveExclusionDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Count("Relationship *", 2)
                        .Single("GraphSaveExcluded *")
                        .Single("ConstraintName * = FK_Child_Parent_Logical")
                ),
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
                    "excel-rule-hand-written-excluded-on-many-to-many-is-read",
                    "Excel 取込: 多対多の行に手で書いた Excluded は印として読む（出力は多対多の欄を空欄で書くが、取込は多対多でも語を読み捨てない）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            GraphSaveCell(workbook, "FK_Child_Parent_Backup").Value = "Excluded",
                        diagram: FormatShapeRows.GraphSaveExclusionOnManyToManyDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Count("ManyToMany *", 1).Single("GraphSaveExcludedManyToMany *")
                ),
            ExcelRule(
                    "excel-rule-unknown-graph-save-value-is-rejected",
                    "Excel 取込: グラフ保存の列の空欄でも Included・Excluded でもない値は、DB の制約の列と同じく行を名指しして断る"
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
