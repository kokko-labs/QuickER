using ClosedXML.Excel;
using QuickER.Resources;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>Excel 定義書の同期の対象にしない印（テーブル一覧の同期の列）の取込の規則の行</summary>
internal static partial class FormatRuleRows
{
    private static IEnumerable<ScenarioRow<FormatRule>> ExcelSyncExclusionRules() =>
        [
            ExcelRule(
                    "excel-rule-sync-cell-is-read-ignoring-case",
                    "Excel 取込: テーブル一覧の同期の列の語は大文字小文字を区別せずに読む（excluded は対象にしない・INCLUDED は対象にする表）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                        {
                            SyncCell(workbook, "Parent").Value = "excluded";
                            SyncCell(workbook, "Child").Value = "INCLUDED";
                        },
                        diagram: FormatShapeRows.SyncExclusionDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Count("Structure table *", 2)
                        .Single("SyncExcluded *")
                        .Single("SyncExcluded Parent")
                ),
            ExcelRule(
                    "excel-rule-cleared-sync-cell-reads-included-table",
                    "Excel 取込: 同期の列を空欄にした表は同期の対象として読む"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => SyncCell(workbook, "Parent").Value = string.Empty,
                        diagram: FormatShapeRows.SyncExclusionDiagram
                    )
                )
                .Expect(e => e.Imported.Count("Structure table *", 2).None("SyncExcluded *")),
            ExcelRule(
                    "excel-rule-unknown-sync-value-is-rejected",
                    "Excel 取込: 同期の列の空欄でも Included・Excluded でもない値は、行と値を名指しして断る（読み捨てると同期の対象にしないつもりの表を同期する）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => SyncCell(workbook, "Parent").Value = "No",
                        diagram: FormatShapeRows.SyncExclusionDiagram
                    )
                )
                .Rejects(
                    InvalidData(
                        string.Format(
                            Strings.TableDoc_SummaryUnknownSync,
                            TableDefinitionDocumentLayout.SummaryDataStartRow + 1,
                            "No"
                        )
                    )
                ),
        ];

    /// <summary>テーブル一覧でテーブル名が指定の名前の行の、同期の列のセル</summary>
    private static IXLCell SyncCell(XLWorkbook workbook, string tableName)
    {
        var sheet = RoleSheet(workbook, TableDefinitionDocumentLayout.SummaryDefinedName);
        var last = sheet.LastRowUsed()?.RowNumber() ?? 0;

        for (var row = TableDefinitionDocumentLayout.SummaryDataStartRow; row <= last; row++)
        {
            if (
                sheet.Cell(row, TableDefinitionDocumentLayout.SummaryTableNameColumn).GetString()
                == tableName
            )
            {
                return sheet.Cell(row, TableDefinitionDocumentLayout.SummarySyncColumn);
            }
        }

        throw new InvalidOperationException($"テーブル {tableName} の行が無い");
    }
}
