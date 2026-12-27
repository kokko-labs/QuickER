using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>手を入れるシート</summary>
internal enum ExcelEditSheet
{
    /// <summary>テーブル一覧</summary>
    Summary,

    /// <summary>リレーション一覧</summary>
    Relationship,

    /// <summary>詳細シート</summary>
    Detail,
}

/// <summary>利用者の手</summary>
internal enum ExcelEditOperation
{
    /// <summary>行を消す</summary>
    DeleteRow,

    /// <summary>行の前に空の行を足す</summary>
    InsertRow,

    /// <summary>列を消す</summary>
    DeleteColumn,

    /// <summary>列の前に空の列を足す</summary>
    InsertColumn,

    /// <summary>セルを消して上へ詰める</summary>
    DeleteCellUp,

    /// <summary>セルを消して左へ詰める</summary>
    DeleteCellLeft,

    /// <summary>空のセルを足して下へずらす</summary>
    InsertCellDown,

    /// <summary>空のセルを足して右へずらす</summary>
    InsertCellRight,

    /// <summary>セルの中身だけを消す</summary>
    ClearCell,
}

/// <summary>1 組</summary>
/// <param name="IsFilled">説明・備考・印が全部ある図か（偽なら、どれも空か既定の図）</param>
/// <param name="Sheet">手を入れるシート</param>
/// <param name="Operation">手</param>
/// <param name="Row">行（1 始まり。列の手は 0）</param>
/// <param name="Column">列（1 始まり。行の手は 0）</param>
internal sealed record ExcelEditCase(
    bool IsFilled,
    ExcelEditSheet Sheet,
    ExcelEditOperation Operation,
    int Row,
    int Column
)
{
    public override string ToString() =>
        $"{(IsFilled ? "値のある図" : "空の図")} × {Sheet} × {Operation} R{Row}C{Column}";
}

/// <summary>食い違い 1 件</summary>
/// <param name="Case">組</param>
/// <param name="Detail">食い違いの中身</param>
internal sealed record ExcelEditProblem(ExcelEditCase Case, string Detail);

/// <summary>書き出した定義書に利用者が手を入れた形の総当たり（行・列・セルを消す・足す × シート × 位置）</summary>
/// <remarks>
/// <para>
/// 期待：断るか、見出しの文字で読んだ中身（<see cref="ExcelEditJudge"/>）と同じ図になる。見出しがそろわなくなった手と、
/// 見出しから上の行だけが変わってデータの動かない手は、元の図のままでもよい。列を消しても、その列に既定のほかの値が
/// 無ければ元の図のままになる。
/// </para>
/// <para>
/// 手はシートの値の表の上で行い、値だけをブックへ書き戻す（取込は値・シートの役割の名前・カスタムプロパティだけを読む）。
/// 役割の名前は A1 を指すので、A1 を消す手では Excel と同じく名前を無効にする。
/// </para>
/// </remarks>
internal static class ExcelEditGrid
{
    /// <summary>次元表と台帳の範囲</summary>
    public const string Scope = "excel-edits";

    private const int HeaderRow = 3;
    private const int LastRow = 6;

    /// <summary>書き戻す範囲（足した行と列が収まる大きさ）</summary>
    private const int GridRows = 9;
    private const int GridColumns = 14;

    /// <summary>シートの列の数（自己検査が、見出しの行の右端と照合する）</summary>
    public static int ColumnCount(ExcelEditSheet sheet) =>
        sheet switch
        {
            ExcelEditSheet.Summary => 5,
            ExcelEditSheet.Relationship => 12,
            ExcelEditSheet.Detail => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(sheet), sheet, null),
        };

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.FormatRoundTrip,
            [
                new Factor(
                    "Diagram",
                    [new Level("True"), new Level("False")],
                    "値が全部ある図か、どれも空か既定の図か"
                ),
                Levels<ExcelEditSheet>("Sheet", "シート"),
                Levels<ExcelEditOperation>("Operation", "手"),
                new Factor(
                    "Row",
                    [.. Enumerable.Range(0, LastRow + 2).Select(row => new Level($"R{row}"))],
                    "行（見出しは 3 行目・データは 4〜6 行目・R0 は列の手）"
                ),
                new Factor(
                    "Column",
                    [.. Enumerable.Range(0, 14).Select(column => new Level($"C{column}"))],
                    "列（C0 は行の手）"
                ),
            ],
            null,
            IsValid
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.FormatRoundTrip,
            "ExcelEdits",
            "利用者が手を入れた定義書の総当たり（行・列・セルを消す・足す手 × シート × 位置 × 値のある図と空の図）",
            Table,
            0,
            [
                "tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditGrid.cs",
                "tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditJudge.cs",
                "tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditKnownFailures.cs",
                "tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditTests.cs",
            ],
            [
                "src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs",
                "src/QuickER.Gui/Services/TableDefinitionDocumentLayout.cs",
            ]
        );

    /// <summary>全部の組</summary>
    public static IEnumerable<ExcelEditCase> All()
    {
        foreach (var isFilled in new[] { true, false })
        {
            foreach (var sheet in Enum.GetValues<ExcelEditSheet>())
            {
                var columns = ColumnCount(sheet);

                foreach (var operation in Enum.GetValues<ExcelEditOperation>())
                {
                    var (rows, cells) = operation switch
                    {
                        ExcelEditOperation.DeleteRow => (Range(LastRow), [0]),
                        ExcelEditOperation.InsertRow => (Range(LastRow + 1), [0]),
                        ExcelEditOperation.DeleteColumn => ([0], Range(columns)),
                        ExcelEditOperation.InsertColumn => ([0], Range(columns + 1)),
                        _ => (Range(LastRow), Range(columns)),
                    };

                    foreach (var row in rows)
                    {
                        foreach (var column in cells)
                        {
                            yield return new(isFilled, sheet, operation, row, column);
                        }
                    }
                }
            }
        }

        static int[] Range(int count) => [.. Enumerable.Range(1, count)];
    }

    /// <summary>組の因子</summary>
    public static Dictionary<string, string> Assign(ExcelEditCase edit) =>
        new(StringComparer.Ordinal)
        {
            ["Diagram"] = edit.IsFilled.ToString(),
            ["Sheet"] = edit.Sheet.ToString(),
            ["Operation"] = edit.Operation.ToString(),
            ["Row"] = $"R{edit.Row}",
            ["Column"] = $"C{edit.Column}",
        };

    /// <summary>3 つの表・3 つの列・3 本のリレーションを持つ図（詳細シートの手は Invoice に入れる）</summary>
    public static ErDiagram Diagram(bool isFilled)
    {
        var customer = Table("Customer", "Client data", "Memo C", false);
        var invoice = Table("Invoice", "Billing data", "Memo I", true);
        var region = Table("Region", "Area data", "Memo R", false);
        AddColumns(customer, "Id", "Label", "Grade");
        AddColumns(invoice, "Id", "Buyer", "Area");
        AddColumns(region, "Id", "Label", "Rank");

        if (isFilled)
        {
            invoice.UniqueConstraints.Add(
                new UniqueConstraint
                {
                    ColumnIds = { invoice.Columns[1].Id, invoice.Columns[2].Id },
                }
            );
        }

        return new ErDiagram
        {
            TargetDbms = DialectNames.SqlServer,
            Entities = [customer, invoice, region],
            Relationships =
            [
                Link(customer, invoice, 1, "FK_Buyer", r => r.OnDelete = Cascade),
                Link(customer, region, 2, "FK_Rank", r => r.OnUpdate = Cascade),
                Link(
                    region,
                    invoice,
                    2,
                    "FK_Area",
                    r => (r.IsLogical, r.ExcludeFromGraphSave) = (true, true)
                ),
            ],
        };

        Entity Table(string name, string description, string memo, bool isExcluded) =>
            new()
            {
                TableName = name,
                Description = isFilled ? description : "",
                Memo = isFilled ? memo : "",
                ExcludeFromSync = isFilled && isExcluded,
            };

        void AddColumns(Entity entity, params string[] names)
        {
            string[] types = ["int", "bigint", "smallint"];

            for (var i = 0; i < names.Length; i++)
            {
                entity.Columns.Add(
                    new Column
                    {
                        Name = names[i],
                        DataType = types[i],
                        Description = isFilled ? $"{names[i]} text" : "",
                        IsPrimaryKey = i == 0,
                        IsNullable = i == 2,
                    }
                );
            }
        }

        Relationship Link(
            Entity parent,
            Entity child,
            int column,
            string name,
            Action<Relationship> mark
        )
        {
            var relationship = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                ColumnPairs =
                [
                    new RelationshipColumnPair(parent.Columns[0].Id, child.Columns[column].Id),
                ],
            };
            child.Columns[column].IsForeignKey = true;

            if (isFilled)
            {
                relationship.ConstraintName = name;
                mark(relationship);
            }

            return relationship;
        }
    }

    private const ForeignKeyReferentialAction Cascade = ForeignKeyReferentialAction.Cascade;

    /// <summary>手を入れていないシートの、見出しの行で値のある右端の列</summary>
    public static int LastHeaderColumn(ExcelEditSheet sheet)
    {
        using var workbook = TableDefinitionDocumentExporter.BuildWorkbook(
            Diagram(true),
            CultureInfo.GetCultureInfo("en")
        );

        return SheetOf(workbook, sheet).Row(HeaderRow).LastCellUsed()!.Address.ColumnNumber;
    }

    /// <summary>図を書き出し、判定役が読む</summary>
    public static ExcelReading ReadUnedited(bool isFilled, CultureInfo culture)
    {
        using var workbook = TableDefinitionDocumentExporter.BuildWorkbook(
            Diagram(isFilled),
            culture
        );

        return Judge(workbook);
    }

    /// <summary>同じ図の組を続けて流す（ブックは 1 つを使い回し、組ごとに値を書き戻す）</summary>
    public static IEnumerable<(ExcelEditCase Case, string? Problem)> RunAll(bool isFilled)
    {
        var diagram = Diagram(isFilled);
        var original = ExcelContents.Of(diagram);

        foreach (var sheet in Enum.GetValues<ExcelEditSheet>())
        {
            using var workbook = TableDefinitionDocumentExporter.BuildWorkbook(
                diagram,
                CultureInfo.GetCultureInfo("en")
            );
            var worksheet = SheetOf(workbook, sheet);
            var before = Cells(worksheet);
            var names = workbook.DefinedNames.Select(n => (n.Name, n.RefersTo)).ToList();

            foreach (var edit in All().Where(e => e.IsFilled == isFilled && e.Sheet == sheet))
            {
                Write(worksheet, Apply(before, edit));

                if (sheet != ExcelEditSheet.Detail && RemovesFirstCell(edit))
                {
                    workbook.DefinedNames.Delete(
                        names[sheet == ExcelEditSheet.Summary ? 0 : 1].Name
                    );
                }

                yield return (edit, Check(workbook, edit, original));

                foreach (var (name, refersTo) in names)
                {
                    if (!workbook.DefinedNames.Contains(name))
                    {
                        workbook.DefinedNames.Add(name, refersTo);
                    }
                }
            }
        }
    }

    private static string? Check(XLWorkbook workbook, ExcelEditCase edit, ExcelContents original)
    {
        ExcelContents actual;

        try
        {
            actual = ExcelContents.Of(
                TableDefinitionDocumentImporter.Load(workbook, DialectNames.SqlServer)
            );
        }
        catch (InvalidDataException)
        {
            return null;
        }

        var reading = Judge(workbook);

        if (reading.Contents?.Matches(actual) == true)
        {
            return null;
        }

        // 見出しから上の行の横のずれと消去は、データの行を動かさない
        var keepsData =
            edit.Row is >= 1 and <= HeaderRow
            && edit.Operation
                is ExcelEditOperation.DeleteCellLeft
                    or ExcelEditOperation.InsertCellRight
                    or ExcelEditOperation.ClearCell;

        if ((!reading.HasHeaders || keepsData) && original.Matches(actual))
        {
            return null;
        }

        return !reading.HasHeaders ? "見出しの無いまま別の図を読んだ"
            : reading.Contents is null ? "読めない値を断らない"
            : "見出しの下の値と違う図を読んだ";
    }

    private static ExcelReading Judge(XLWorkbook workbook) =>
        ExcelEditJudge.Read(
            Cells(workbook.Worksheet(1)),
            Cells(workbook.Worksheet(2)),
            [.. workbook.Worksheets.Skip(2).Select(sheet => (sheet.Name, Cells(sheet)))]
        );

    private static IXLWorksheet SheetOf(XLWorkbook workbook, ExcelEditSheet sheet) =>
        sheet switch
        {
            ExcelEditSheet.Summary => workbook.Worksheet(1),
            ExcelEditSheet.Relationship => workbook.Worksheet(2),
            _ => workbook.Worksheet("Invoice"),
        };

    private static bool RemovesFirstCell(ExcelEditCase edit) =>
        edit.Operation switch
        {
            ExcelEditOperation.DeleteRow => edit.Row == 1,
            ExcelEditOperation.DeleteColumn => edit.Column == 1,
            ExcelEditOperation.DeleteCellUp or ExcelEditOperation.DeleteCellLeft => edit
                is { Row: 1, Column: 1 },
            _ => false,
        };

    private static string[,] Apply(string[,] before, ExcelEditCase edit)
    {
        var after = new string[GridRows, GridColumns];
        var (row, column) = (edit.Row - 1, edit.Column - 1);

        for (var r = 0; r < GridRows; r++)
        {
            for (var c = 0; c < GridColumns; c++)
            {
                // 手の後のセル (r, c) に来る元のセル（空のセルが入る所は null）
                (int Row, int Column)? source = edit.Operation switch
                {
                    ExcelEditOperation.DeleteRow => (r >= row ? r + 1 : r, c),
                    ExcelEditOperation.InsertRow => r == row ? null : (r > row ? r - 1 : r, c),
                    ExcelEditOperation.DeleteColumn => (r, c >= column ? c + 1 : c),
                    ExcelEditOperation.InsertColumn => c == column
                        ? null
                        : (r, c > column ? c - 1 : c),
                    ExcelEditOperation.DeleteCellUp => (c == column && r >= row ? r + 1 : r, c),
                    ExcelEditOperation.DeleteCellLeft => (r, r == row && c >= column ? c + 1 : c),
                    ExcelEditOperation.InsertCellDown => (r, c) == (row, column)
                        ? null
                        : (c == column && r > row ? r - 1 : r, c),
                    ExcelEditOperation.InsertCellRight => (r, c) == (row, column)
                        ? null
                        : (r, r == row && c > column ? c - 1 : c),
                    ExcelEditOperation.ClearCell => (r, c) == (row, column) ? null : (r, c),
                    _ => throw new ArgumentOutOfRangeException(nameof(edit), edit, null),
                };

                after[r, c] =
                    source is { } cell && cell.Row < GridRows && cell.Column < GridColumns
                        ? before[cell.Row, cell.Column]
                        : "";
            }
        }

        return after;
    }

    private static string[,] Cells(IXLWorksheet sheet)
    {
        var cells = new string[GridRows, GridColumns];

        for (var r = 0; r < GridRows; r++)
        {
            for (var c = 0; c < GridColumns; c++)
            {
                cells[r, c] = sheet.Cell(r + 1, c + 1).GetString();
            }
        }

        return cells;
    }

    private static void Write(IXLWorksheet sheet, string[,] cells)
    {
        for (var r = 0; r < GridRows; r++)
        {
            for (var c = 0; c < GridColumns; c++)
            {
                sheet.Cell(r + 1, c + 1).Value =
                    cells[r, c].Length == 0 ? Blank.Value : cells[r, c];
            }
        }
    }

    /// <summary>因子の組が起こり得るか（行の手は列を、列の手は行を持たず、位置は足す手だけが右端・下端の 1 つ外まで届く）</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        ExcelEditOperation? operation = assignment.TryGetValue("Operation", out var name)
            ? Enum.Parse<ExcelEditOperation>(name)
            : null;
        ExcelEditSheet? sheet = assignment.TryGetValue("Sheet", out var sheetName)
            ? Enum.Parse<ExcelEditSheet>(sheetName)
            : null;
        var row = Position("Row");
        var column = Position("Column");
        var isRow = operation is ExcelEditOperation.DeleteRow or ExcelEditOperation.InsertRow;
        var isColumn =
            operation is ExcelEditOperation.DeleteColumn or ExcelEditOperation.InsertColumn;
        var isCell = operation is not null && !isRow && !isColumn;

        if (isRow && (row == 0 || column > 0) || isColumn && (row > 0 || column == 0))
        {
            return false;
        }

        if (isCell && (row == 0 || column == 0) || row == 0 && column == 0)
        {
            return false;
        }

        // 1 つ外の位置は、行か列を足す手だけが持つ
        if (
            row > LastRow
            && (column > 0 || operation is not (null or ExcelEditOperation.InsertRow))
        )
        {
            return false;
        }

        var columns = sheet is { } known
            ? ColumnCount(known)
            : Enum.GetValues<ExcelEditSheet>().Max(ColumnCount);

        return !(column > columns)
            || (
                column == columns + 1
                && !(row > 0)
                && operation is null or ExcelEditOperation.InsertColumn
            );

        int? Position(string factor) =>
            assignment.TryGetValue(factor, out var level)
                ? int.Parse(level.AsSpan(1), CultureInfo.InvariantCulture)
                : null;
    }

    private static Factor Levels<T>(string name, string description)
        where T : struct, Enum =>
        new(
            name,
            [
                .. Enum.GetValues<T>()
                    .Select(value => new Level(value.ToString(), AxisMember.Of(value))),
            ],
            description
        );
}
