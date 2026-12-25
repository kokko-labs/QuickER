using ClosedXML.Excel;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// Excel 定義書の取込の規則の行：一覧の途中の行を消した形（シート 3 × 消し方 3 × 位置 3）と、表の下・右に書いた値
/// </summary>
/// <remarks>
/// どの行も「断るか、残りの行が全部読める」のどちらかになる。空の行を表の終わりとみなして下の行を黙って捨てると、
/// 1 行の中身を消しただけで、その下のリレーション・カラムが図から消える。
/// </remarks>
internal static partial class FormatRuleRows
{
    /// <summary>行を持つ 3 つのシート</summary>
    private enum ExcelListSheet
    {
        /// <summary>テーブル一覧</summary>
        Summary,

        /// <summary>テーブル T1 の詳細シート</summary>
        Detail,

        /// <summary>リレーション一覧</summary>
        Relationship,
    }

    /// <summary>行の消し方</summary>
    private enum ExcelRowBlanking
    {
        /// <summary>名前だけを消す（ほかのセルは残る）</summary>
        NameOnly,

        /// <summary>すべてのセルを消す</summary>
        WholeRow,

        /// <summary>No. だけを残す</summary>
        NumberKept,
    }

    /// <summary>どのシートも行が 3 つ</summary>
    private const int ExcelListRowCount = 3;

    /// <summary>シートのデータの開始行・表の列の数・名前の列</summary>
    private static (int Start, int Columns, int[] Names) ExcelListLayout(ExcelListSheet sheet) =>
        sheet switch
        {
            ExcelListSheet.Summary => (4, 5, [2]),
            ExcelListSheet.Detail => (4, 8, [2]),
            ExcelListSheet.Relationship => (4, 12, [3, 5]),
            _ => throw new ArgumentOutOfRangeException(nameof(sheet), sheet, null),
        };

    private static IEnumerable<ScenarioRow<FormatRule>> ExcelBlankedRowRules()
    {
        foreach (var sheet in Enum.GetValues<ExcelListSheet>())
        {
            var (start, columns, names) = ExcelListLayout(sheet);
            var slug = sheet.ToString().ToLowerInvariant();

            foreach (var blanking in Enum.GetValues<ExcelRowBlanking>())
            {
                for (var index = 0; index < ExcelListRowCount; index++)
                {
                    var row = start + index;
                    var rule = ExcelRule(
                            $"excel-rule-{slug}-row-{ExcelBlankingId(blanking)}-{index + 1}-of-{ExcelListRowCount}",
                            "一覧の行を消したブックは、断るか、残りの行を全部読む"
                        )
                        .Workbook(
                            ExcelSampleWorkbook(
                                workbook =>
                                {
                                    var target = ExcelSheetOf(workbook, sheet);
                                    var cleared = blanking switch
                                    {
                                        ExcelRowBlanking.NameOnly => names,
                                        ExcelRowBlanking.WholeRow => Enumerable.Range(1, columns),
                                        _ => Enumerable.Range(2, columns - 1),
                                    };

                                    foreach (var column in cleared)
                                    {
                                        target.Cell(row, column).Value = Blank.Value;
                                    }
                                },
                                ExcelThreeRowsDiagram
                            )
                        );

                    if (blanking == ExcelRowBlanking.NameOnly)
                    {
                        // 名前の無い行を名指しする
                        rule.Rejects(InvalidData($"Row {row} of *"));
                    }
                    else if (index < ExcelListRowCount - 1)
                    {
                        // 空の行と、その下で最初に値のある行を名指しする
                        rule.Rejects(ExcelGapRejection(sheet, row, row + 1));
                    }
                    else if (sheet == ExcelListSheet.Summary)
                    {
                        // 最後の行を消すと、詳細シートだけが残る
                        rule.Rejects(InvalidData(Strings.TableDoc_CountMismatch));
                    }
                    else
                    {
                        ExcelExpectRows(rule, sheet, ExcelListRowCount - 1);
                    }

                    yield return rule.Row();
                }
            }

            var last = start + ExcelListRowCount - 1;

            yield return ExcelRule(
                    $"excel-rule-{slug}-value-below-table-is-rejected",
                    "表の下に 1 行空けて、表の列の範囲に値を書いたブックは断る"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            ExcelSheetOf(workbook, sheet).Cell(last + 2, columns).Value = "x",
                        ExcelThreeRowsDiagram
                    )
                )
                .Rejects(ExcelGapRejection(sheet, last + 1, last + 2))
                .Row();

            yield return ExcelRule(
                    $"excel-rule-{slug}-value-below-two-empty-rows-is-rejected",
                    "表の下に 2 行空けて値を書いたブックも断り、値のある行を名指しする"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            ExcelSheetOf(workbook, sheet).Cell(last + 3, columns).Value = "x",
                        ExcelThreeRowsDiagram
                    )
                )
                .Rejects(ExcelGapRejection(sheet, last + 1, last + 3))
                .Row();

            var blankBelow = ExcelRule(
                    $"excel-rule-{slug}-blank-text-below-table-is-ignored",
                    "表の下の空白だけの値は、値とみなさずに行を全部読む"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            ExcelSheetOf(workbook, sheet).Cell(last + 2, columns).Value = " ",
                        ExcelThreeRowsDiagram
                    )
                );
            ExcelExpectRows(blankBelow, sheet, ExcelListRowCount);
            yield return blankBelow.Row();

            var rightOfTable = ExcelRule(
                    $"excel-rule-{slug}-value-right-of-table-is-ignored",
                    "表の列より右に書いた値は表の行とみなさず、行を全部読む"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                            ExcelSheetOf(workbook, sheet).Cell(last + 2, columns + 2).Value = "x",
                        ExcelThreeRowsDiagram
                    )
                );
            ExcelExpectRows(rightOfTable, sheet, ExcelListRowCount);
            yield return rightOfTable.Row();

            var numbersBelow = ExcelRule(
                    $"excel-rule-{slug}-numbers-below-table-are-ignored",
                    "表の下に No. だけを振った行は表の終わりとして受け、行を全部読む"
                )
                .Workbook(
                    ExcelSampleWorkbook(
                        workbook =>
                        {
                            for (var offset = 1; offset <= 3; offset++)
                            {
                                ExcelSheetOf(workbook, sheet).Cell(last + offset, 1).Value =
                                    ExcelListRowCount + offset;
                            }
                        },
                        ExcelThreeRowsDiagram
                    )
                );
            ExcelExpectRows(numbersBelow, sheet, ExcelListRowCount);
            yield return numbersBelow.Row();
        }
    }

    private static string ExcelBlankingId(ExcelRowBlanking blanking) =>
        blanking switch
        {
            ExcelRowBlanking.NameOnly => "without-name",
            ExcelRowBlanking.WholeRow => "cleared",
            ExcelRowBlanking.NumberKept => "cleared-except-number",
            _ => throw new ArgumentOutOfRangeException(nameof(blanking), blanking, null),
        };

    /// <summary>空の行の下に値のある行があるときの断り（シート・空の行・値のある行を名指しする）</summary>
    private static string ExcelGapRejection(ExcelListSheet sheet, int emptyRow, int filledRow)
    {
        var sheetName = sheet switch
        {
            ExcelListSheet.Summary => Strings.TableDoc_Sheet_Summary,
            ExcelListSheet.Relationship => Strings.TableDoc_Sheet_Relationships,
            _ => "T1",
        };

        return InvalidData($"*{sheetName}*{emptyRow}*{filledRow}*");
    }

    /// <summary>読んだ行の数を期待する（消したシートの行だけが減り、ほかのシートは 3 行のまま）</summary>
    private static void ExcelExpectRows(FormatRuleBuilder rule, ExcelListSheet sheet, int rows) =>
        rule.Expect(e =>
            e.Imported.Count("Structure table *", ExcelListRowCount)
                .Count(
                    "RelationshipType *",
                    sheet == ExcelListSheet.Relationship ? rows : ExcelListRowCount
                )
                .Single(
                    sheet == ExcelListSheet.Detail && rows < ExcelListRowCount
                        ? "ColumnOrder T1 = Id,Code"
                        : "ColumnOrder T1 = Id,Code,Note"
                )
        );

    private static IXLWorksheet ExcelSheetOf(XLWorkbook workbook, ExcelListSheet sheet) =>
        sheet switch
        {
            ExcelListSheet.Summary => RoleSheet(
                workbook,
                TableDefinitionDocumentLayout.SummaryDefinedName
            ),
            ExcelListSheet.Relationship => RoleSheet(
                workbook,
                TableDefinitionDocumentLayout.RelationshipsDefinedName
            ),
            _ => workbook.Worksheet("T1"),
        };

    /// <summary>表が 3 つ（どれも列 3 つ）・リレーションが 3 本の図（T1 の Code と Note はどのリレーションも使わない）</summary>
    private static ErDiagram ExcelThreeRowsDiagram()
    {
        var tables = Enumerable
            .Range(1, ExcelListRowCount)
            .Select(number => new Entity
            {
                TableName = $"T{number}",
                Columns =
                {
                    new Column
                    {
                        Name = "Id",
                        DataType = "int",
                        IsPrimaryKey = true,
                        IsNullable = false,
                    },
                    new Column { Name = "Code", DataType = "int" },
                    new Column { Name = "Note", DataType = "int" },
                },
            })
            .ToList();
        var diagram = new ErDiagram();
        diagram.Entities.AddRange(tables);

        foreach (
            var (parent, child, column) in new[]
            {
                (tables[0], tables[1], 1),
                (tables[0], tables[2], 1),
                (tables[1], tables[2], 2),
            }
        )
        {
            child.Columns[column].IsForeignKey = true;
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    Type = RelationshipType.OneToMany,
                    ColumnPairs =
                    [
                        new RelationshipColumnPair(parent.Columns[0].Id, child.Columns[column].Id),
                    ],
                }
            );
        }

        return diagram;
    }
}
