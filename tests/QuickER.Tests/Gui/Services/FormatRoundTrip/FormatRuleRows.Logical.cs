using ClosedXML.Excel;
using QuickER.Resources;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>Excel 定義書の論理の制約（リレーション一覧の DB の制約の列・キー欄の <c>LUQ{n}</c>）の取込の規則の行</summary>
internal static partial class FormatRuleRows
{
    private static IEnumerable<ScenarioRow<FormatRule>> ExcelLogicalRules() =>
        [
            ExcelRule(
                    "excel-rule-logical-cell-is-read-ignoring-case",
                    "Excel 取込: リレーション一覧の DB の制約の列の語は大文字小文字を区別せずに読む（logical は DB に作らない・PHYSICAL は DB に作るリレーション）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                        {
                            DbConstraintCell(workbook, "FK_Child_Parent_Logical").Value = "logical";
                            DbConstraintCell(workbook, "FK_Child_Parent_Backup").Value = "PHYSICAL";
                        },
                        diagram: FormatShapeRows.LogicalRelationshipDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Count("Relationship *", 2)
                        .Single("LogicalRelationship *")
                        .Single("ConstraintName * = FK_Child_Parent_Logical")
                ),
            // 空欄は Physical と同じ。キー欄も FK{n} に揃えた手書きの変更（キー欄だけ LFK{n} のままなら食い違いとして断る）
            ExcelRule(
                    "excel-rule-cleared-logical-cell-reads-real-relationship",
                    "Excel 取込: DB の制約の列を空欄にし、キー欄を FK{n} に揃えたリレーションは DB に作るリレーションとして読む"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                        {
                            DbConstraintCell(workbook, "FK_Child_Parent_Logical").Value =
                                string.Empty;
                            KeyCell(workbook, "Child", "ParentId").Value = "FK1";
                        },
                        diagram: FormatShapeRows.LogicalRelationshipDiagram
                    )
                )
                .Expect(e => e.Imported.Count("Relationship *", 2).None("LogicalRelationship *")),
            ExcelRule(
                    "excel-rule-unknown-db-constraint-value-is-rejected",
                    "Excel 取込: DB の制約の列の空欄でも Physical・Logical でもない値は、関係の表記と同じく行を名指しして断る"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            DbConstraintCell(workbook, "FK_Child_Parent_Logical").Value = "Yes",
                        diagram: FormatShapeRows.LogicalRelationshipDiagram
                    )
                )
                .Rejects(
                    InvalidData(
                        string.Format(
                            Strings.TableDoc_RelUnknownConstraintKind,
                            TableDefinitionDocumentLayout.RelationshipDataStartRow,
                            "Yes"
                        )
                    )
                ),
            ExcelRule(
                    "excel-rule-luq-label-reads-logical-unique",
                    "Excel 取込: キー欄の LUQ{n} は DB に作らない一意制約として読む（手で UQ1 を LUQ1 へ書き換えた定義書）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => CustomerKeyCell(workbook, "Code").Value = "LUQ1",
                        diagram: FormatShapeRows.LogicalUniqueDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Count("UniqueSet *", 3)
                        .Count("LogicalUnique *", 3)
                        .Single("LogicalUnique Customer(Code)")
                ),
            ExcelRule(
                    "excel-rule-uq-after-other-letter-is-not-read",
                    "Excel 取込: 前に文字が続く UQ{n}（XUQ1）は一意制約のラベルとして読まない（LUQ1 の中の UQ1 を本物の一意制約として読まないのと同じ判定）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => CustomerKeyCell(workbook, "Code").Value = "XUQ1",
                        diagram: FormatShapeRows.LogicalUniqueDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Count("UniqueSet *", 2)
                        .None("UniqueSet Customer(Code)")
                        .Count("LogicalUnique *", 2)
                ),
            ExcelRule(
                    "excel-rule-same-number-as-uq-and-luq-is-rejected",
                    "Excel 取込: 同じ番号を UQ{n} と LUQ{n} の両方で書いた一意制約は、DB に作るかを決められないので断る"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => CustomerKeyCell(workbook, "Region").Value = "UQ3",
                        diagram: FormatShapeRows.LogicalUniqueDiagram
                    )
                )
                .Rejects(
                    InvalidData(
                        string.Format(Strings.TableDoc_UniqueConstraintMixedLogical, "Customer", 3)
                    )
                ),
            ExcelRule(
                    "excel-rule-lfk-label-with-real-relationship-is-rejected",
                    "Excel 取込: DB に作るリレーションしか無い子の列のキー欄の LFK{n} は、リレーション一覧と食い違うのでテーブル・行・ラベルを名指しして断る"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => KeyCell(workbook, "Child", "BackupParentId").Value = "LFK2",
                        diagram: FormatShapeRows.LogicalRelationshipDiagram
                    )
                )
                .Rejects(
                    InvalidData(
                        string.Format(
                            Strings.TableDoc_ForeignKeyLogicalMismatch,
                            "Child",
                            TableDefinitionDocumentLayout.DetailColumnDataStartRow + 2,
                            "LFK2"
                        )
                    )
                ),
            ExcelRule(
                    "excel-rule-fk-label-with-only-logical-relationship-is-rejected",
                    "Excel 取込: DB に作らないリレーションしか無い子の列のキー欄の FK{n} は、リレーション一覧と食い違うのでテーブル・行・ラベルを名指しして断る"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => KeyCell(workbook, "Child", "ParentId").Value = "FK1",
                        diagram: FormatShapeRows.LogicalRelationshipDiagram
                    )
                )
                .Rejects(
                    InvalidData(
                        string.Format(
                            Strings.TableDoc_ForeignKeyLogicalMismatch,
                            "Child",
                            TableDefinitionDocumentLayout.DetailColumnDataStartRow + 1,
                            "FK1"
                        )
                    )
                ),
            ExcelRule(
                    "excel-rule-lfk-label-without-relationship-reads-foreign-key-marker",
                    "Excel 取込: リレーションの無い列のキー欄の LFK{n} は、番号なしの FK と同じく外部キーの印だけとして読み、検査しない"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook => CustomerKeyCell(workbook, "Region").Value = "LFK9/LUQ3",
                        diagram: FormatShapeRows.LogicalUniqueDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Single("ForeignKeyMarker Customer.Region")
                        .Single("LogicalUnique Customer(Name,Region)")
                        .None("Relationship *")
                ),
            ExcelRule(
                    "excel-rule-fk-after-other-letter-is-not-read",
                    "Excel 取込: 前に文字が続く FK{n}（XFK1）・LFK{n}（XLFK2）は外部キーのラベルとして読まず、食い違いの検査に数えない（LFK1 の中の FK1 を本物のラベルとして読まないのと同じ判定）"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                        {
                            KeyCell(workbook, "Child", "ParentId").Value = "XFK1";
                            KeyCell(workbook, "Child", "BackupParentId").Value = "XLFK2";
                        },
                        diagram: FormatShapeRows.LogicalRelationshipDiagram
                    )
                )
                .Expect(e =>
                    e.Imported.Count("Relationship *", 2)
                        .Single("LogicalRelationship *")
                        .Single("ForeignKeyMarker Child.ParentId")
                        .Single("ForeignKeyMarker Child.BackupParentId")
                ),
        ];

    /// <summary>リレーション一覧で制約名が指定の名前の行の、DB の制約の列のセル</summary>
    private static IXLCell DbConstraintCell(XLWorkbook workbook, string constraintName) =>
        RelationshipRow(workbook, constraintName)
            .Cell(TableDefinitionDocumentLayout.RelationshipDbConstraintColumn);

    /// <summary>詳細シート Customer の、指定のカラムの行のキー欄（6 列目）のセル（書き換える前の値があることを確かめる）</summary>
    private static IXLCell CustomerKeyCell(XLWorkbook workbook, string columnName) =>
        KeyCell(workbook, "Customer", columnName);

    /// <summary>指定の詳細シートの、指定のカラムの行のキー欄（6 列目）のセル（書き換える前の値があることを確かめる）</summary>
    private static IXLCell KeyCell(XLWorkbook workbook, string sheetName, string columnName)
    {
        var sheet = workbook.Worksheet(sheetName);

        for (var row = TableDefinitionDocumentLayout.DetailColumnDataStartRow; ; row++)
        {
            var name = sheet.Cell(row, 2).GetString();

            if (name.Length == 0)
            {
                throw new InvalidOperationException($"カラム {columnName} の行が無い");
            }

            if (name == columnName)
            {
                var cell = sheet.Cell(row, 6);

                if (cell.GetString().Length == 0)
                {
                    throw new InvalidOperationException("書き換える前はキー欄に値が入っている");
                }

                return cell;
            }
        }
    }
}
