using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：FlowDiagrams（docs のグラフ保存の流れの図と早見表を、断る例外と答えの登録に照らす）</summary>
/// <remarks>
/// <para>
/// 図は、英日の構造（箱の Id・矢印・色）の一致と、断る箱と実行時に断る例外の 2 方向の一致を確かめる。箱の文は対訳なので比べない。
/// </para>
/// <para>
/// 早見表は、マスの頭の決まった語を答えとして読み、<see cref="GraphSaveAnswerTables"/> の答えと英日のそれぞれで照らす。登録の答えは
/// <see cref="GraphSaveAnswerTablesTests"/> が実際に保存して確かめるので、docs の表は実際の動作と一致する。
/// </para>
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> FlowDiagrams() =>
        [
            new(
                "flow-diagram-markers",
                "docs の流れの図の目印（<!-- flow-diagram: 名前 -->）は登録とちょうど一致する（登録の無い図は照合されない）",
                ParityCompare.Multiset,
                () => GraphSaveDocs.RegisteredMarkers(GraphSaveDocs.Diagrams),
                () => GraphSaveDocs.FoundMarkers("flow-diagram")
            )
            {
                MinimumCanon = 6,
            },
            .. GraphSaveDocs.Diagrams.Select(name => new ParityRow(
                $"flow-diagram-{name}-ja-matches-en",
                $"docs の図 {name} は、英語版と日本語版で箱の Id・矢印・色が同じ（引用符の中の文だけが対訳）",
                ParityCompare.Sequence,
                () => GraphSaveDocs.Structure(GraphSaveDocs.Diagram(GraphSaveDocs.English, name)),
                () => GraphSaveDocs.Structure(GraphSaveDocs.Diagram(GraphSaveDocs.Japanese, name))
            )
            {
                MinimumCanon = 15,
            }),
            new(
                "flow-diagram-graph-save-refusals",
                "グラフ保存が断る例外（The graph cannot be saved・The save cannot be completed）は、どれも図の断る箱 1 つに当たる（例外を足して図に箱を足し忘れない）",
                ParityCompare.Multiset,
                GraphSaveDocs.ThrownRefusals,
                GraphSaveDocs.RegisteredRefusals
            )
            {
                MinimumCanon = 10,
            },
            new(
                "flow-diagram-graph-save-refused-boxes",
                "図の断る箱（refused の色）は、断る例外の登録と、DB が断る箱だけ（例外の無い箱を図に残さない）",
                ParityCompare.Multiset,
                GraphSaveDocs.RegisteredBoxes,
                () =>
                    [
                        .. GraphSaveDocs.Diagrams.SelectMany(name =>
                            GraphSaveDocs
                                .BoxesOf(
                                    GraphSaveDocs.Diagram(GraphSaveDocs.English, name),
                                    "refused"
                                )
                                .Select(box => $"{name}: {box}")
                        ),
                    ]
            )
            {
                MinimumCanon = 11,
            },
            new(
                "save-table-markers",
                "docs の早見表の目印（<!-- save-table: 名前 -->）は登録とちょうど一致する（登録の無い表は照合されない）",
                ParityCompare.Multiset,
                () => GraphSaveDocs.RegisteredMarkers(GraphSaveDocs.TableNames),
                () => GraphSaveDocs.FoundMarkers("save-table")
            )
            {
                MinimumCanon = 12,
            },
            .. GraphSaveAnswerTables.All.SelectMany(table =>
                new[] { GraphSaveDocs.English, GraphSaveDocs.Japanese }.Select(file =>
                {
                    var japanese = file == GraphSaveDocs.Japanese;

                    return new ParityRow(
                        $"save-table-{table.Name}-{(japanese ? "ja" : "en")}",
                        $"{file} の早見表 {table.Name} は、行と列の見出しの並びとどのマスの答えも、実際に保存して確かめた登録と一致する"
                            + "（空きのマス・決まった語で始まらないマスは答えが読めず食い違う）",
                        ParityCompare.Sequence,
                        () => GraphSaveDocs.RegisteredCells(table, japanese),
                        () =>
                            GraphSaveDocs.DocumentedCells(
                                GraphSaveDocs.Table(file, table.Name),
                                table,
                                japanese
                            )
                    )
                    {
                        MinimumCanon = table.Cells.Count,
                    };
                })
            ),
            new(
                "graph-save-docs-probe",
                "自己検査の行：図の矢印・色の違いを構造が出し文だけの違いを出さないこと、早見表の空きのマス・違う答え・抜けた行・"
                    + "登録に無い列を名指しすること、1 つの箱にも当たらない例外と、文に出る行を一覧に渡さない例外を名指しすること",
                ParityCompare.Sequence,
                () => GraphSaveDocsProbes.Expected,
                GraphSaveDocsProbes.Actual
            )
            {
                MinimumCanon = 8,
            },
        ];
}

/// <summary>docs のグラフ保存の図と早見表の読み取り</summary>
internal static class GraphSaveDocs
{
    /// <summary>英語版の docs</summary>
    public const string English = "docs/code-generation-saving.md";

    /// <summary>日本語版の docs</summary>
    public const string Japanese = "docs/code-generation-saving.ja.md";

    /// <summary>断る文の始まり（行を書く前に断る文・行を書いた後に断る文）</summary>
    private static readonly string[] RefusalStarts =
    [
        "The graph cannot be saved: ",
        "The save cannot be completed: ",
    ];

    /// <summary>断る例外の型（リモートが、名指しした行から、文を外へ出してよいかを決める）</summary>
    private const string RefusalType = "SaveRefusedException";
    private const string BeforeHooks = "graph-save-before-hooks";
    private const string AfterHooks = "graph-save-after-hooks";

    /// <summary>登録した図の名前</summary>
    public static readonly string[] Diagrams = ["graph-save-flow", BeforeHooks, AfterHooks];

    /// <summary>断る例外の文の一節 → それを示す図の箱（箱が 2 つの図にあるときは 2 つとも）</summary>
    /// <remarks>1 つの箱が 2 つの例外を示すときは、例外ごとに 1 行を持つ。</remarks>
    private static readonly (string Passage, string[] Boxes)[] Refusals =
    [
        (
            "and it has changes, so the save would write it more than once",
            [$"{BeforeHooks}: twice"]
        ),
        ("and both paths would write it or rows below it", [$"{BeforeHooks}: twice"]),
        ("of them have changes, so the row would be written", [$"{BeforeHooks}: two_changed"]),
        ("is held by a second", [$"{BeforeHooks}: two_parents"]),
        ("Make the foreign key name the row the navigation holds", [$"{BeforeHooks}: mismatch"]),
        (
            "the save cannot take it out of after deleting it",
            [$"{BeforeHooks}: fixed_list", $"{AfterHooks}: fixed_list_after"]
        ),
        ("a save hook took the", [$"{AfterHooks}: unmarked"]),
        ("a save hook changed the primary key of the stored", [$"{AfterHooks}: rekeyed"]),
        ("with the marks the save hooks made, the save would run both", [$"{AfterHooks}: both"]),
        ("which the same save deletes", [$"{AfterHooks}: names_deleted"]),
        ("was changed after the save began to write its rows", [$"{AfterHooks}: changed_in_after"]),
        ("AfterSaveAsync assigned another value to", [$"{AfterHooks}: changed_in_after"]),
    ];

    /// <summary>この文を持たない断りの箱（DB の断り・行の衝突・After の例外）</summary>
    private const string RefusedWhileWriting = $"{AfterHooks}: failed";

    private static readonly Regex Quoted = new("\"[^\"]*\"", RegexOptions.CultureInvariant);

    private static readonly Regex Separator = new(@"^:?-+:?$", RegexOptions.CultureInvariant);

    /// <summary>断る文が型の名前を出す行の変数</summary>
    private static readonly Regex NamedRow = new(
        @"\{(\w+)\.GetType\(\)\.Name\}",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex Identifier = new(@"\w+", RegexOptions.CultureInvariant);

    /// <summary>マスの頭の決まった語（長いものから当てる）</summary>
    private static readonly (GraphSaveAnswer Answer, string Japanese, string English)[] Words =
    [
        (GraphSaveAnswer.Saved, "✓", "✓"),
        (
            GraphSaveAnswer.SavedWithoutChild,
            "✓ 親を消す。**新しい子は書かない**",
            "✓ Deletes the parent. **The new child is not written**"
        ),
        (
            GraphSaveAnswer.KeptForNextSave,
            "→ 削除の印は次の保存まで残る",
            "→ The deletion waits for the next save"
        ),
        (
            GraphSaveAnswer.FollowsOnDelete,
            "△ 外部キーの `ON DELETE` のとおり",
            "△ As the `ON DELETE` of the foreign key says"
        ),
        (
            GraphSaveAnswer.Differs,
            "△ 外部キーと実装先で違う",
            "△ Depends on the foreign key and the backend"
        ),
        (GraphSaveAnswer.RefusedBeforeHooks, "✕ フックの前", "✕ Before the hooks"),
        (GraphSaveAnswer.RefusedAfterHooks, "✕ Before の後", "✕ After the Before hooks"),
        (GraphSaveAnswer.RefusedBeforeWriting, "✕ 書く前", "✕ Before writing"),
        (GraphSaveAnswer.RefusedByDatabase, "✕ DB が断る", "✕ By the database"),
    ];

    /// <summary>登録した早見表の名前</summary>
    public static IReadOnlyList<string> TableNames =>
        [.. GraphSaveAnswerTables.All.Select(table => table.Name)];

    /// <summary>登録の目印（英日の「ファイル#名前」）</summary>
    public static IReadOnlyList<string> RegisteredMarkers(IReadOnlyList<string> names) =>
        [.. names.SelectMany(name => new[] { $"{English}#{name}", $"{Japanese}#{name}" })];

    /// <summary>docs の Markdown で見つけた目印（「ファイル#名前」）</summary>
    public static IReadOnlyList<string> FoundMarkers(string kind)
    {
        var marker = new Regex($"^<!-- {kind}: (.+) -->$", RegexOptions.CultureInvariant);

        return
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(LicenseDocumentParityTests.Root, "docs"),
                    "*.md",
                    SearchOption.AllDirectories
                )
                .Order(StringComparer.Ordinal)
                .SelectMany(path =>
                    File.ReadAllLines(path, Encoding.UTF8)
                        .Select(line => marker.Match(line))
                        .Where(match => match.Success)
                        .Select(match =>
                            $"{Path.GetRelativePath(LicenseDocumentParityTests.Root, path).Replace('\\', '/')}#{match.Groups[1].Value}"
                        )
                ),
        ];
    }

    /// <summary>図のブロックの行（目印の後の ```mermaid から閉じの ``` の前まで）</summary>
    public static IReadOnlyList<string> Diagram(string file, string name)
    {
        var after = AfterMarker(file, $"<!-- flow-diagram: {name} -->");

        if (after.FirstOrDefault() != "```mermaid" || !after.Skip(1).Contains("```"))
        {
            throw new InvalidOperationException(
                $"{file} の図 {name} の目印の次に、閉じた ```mermaid のブロックが無い"
            );
        }

        return [.. after.Skip(1).TakeWhile(line => line != "```")];
    }

    /// <summary>早見表の行（目印の次の Markdown の表）</summary>
    public static IReadOnlyList<string> Table(string file, string name) =>
        [
            .. AfterMarker(file, $"<!-- save-table: {name} -->")
                .TakeWhile(line => line.StartsWith('|')),
        ];

    /// <summary>図の構造（引用符の中の文を空にした行）</summary>
    public static IReadOnlyList<string> Structure(IReadOnlyList<string> lines) =>
        [.. lines.Select(line => Quoted.Replace(line, "\"\""))];

    /// <summary>図で、決めた色を付けた箱の Id</summary>
    public static IReadOnlyList<string> BoxesOf(IReadOnlyList<string> lines, string color) =>
        [
            .. lines
                .Select(line => line.Trim().Split(' '))
                .Where(words => words is ["class", _, _] && words[2] == color)
                .SelectMany(words => words[1].Split(',')),
        ];

    /// <summary>断る例外の登録の一節（例外 1 つに 1 つ）</summary>
    public static IReadOnlyList<string> RegisteredRefusals() =>
        [.. Refusals.Select(refusal => refusal.Passage)];

    /// <summary>断る箱の登録</summary>
    public static IReadOnlyList<string> RegisteredBoxes() =>
        [.. Refusals.SelectMany(refusal => refusal.Boxes).Distinct(), RefusedWhileWriting];

    /// <summary>生成テンプレートの断る例外が当たる一節</summary>
    public static IReadOnlyList<string> ThrownRefusals()
    {
        var templates = Path.Combine(
            LicenseDocumentParityTests.Root,
            "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime"
        );

        return
        [
            .. Directory
                .EnumerateFiles(templates, "*.scriban")
                .Order(StringComparer.Ordinal)
                .Select(path => File.ReadAllLines(path, Encoding.UTF8))
                .SelectMany(lines =>
                    lines
                        .Select(
                            (line, index) =>
                                (
                                    Line: line,
                                    Thrown: index == 0 ? "" : lines[index - 1],
                                    Rows: index + 1 == lines.Length ? "" : lines[index + 1]
                                )
                        )
                        .Where(at =>
                            RefusalStarts.Any(start =>
                                at.Line.Contains(start, StringComparison.Ordinal)
                            )
                        )
                        .Select(at =>
                            at.Thrown.Contains(RefusalType, StringComparison.Ordinal)
                                ? RefusalOf(at.Line, at.Rows)
                                : $"{RefusalType} でない例外で断る: {at.Line.Trim()}"
                        )
                ),
        ];
    }

    /// <summary>断る例外の文が当たる一節（文が型を出す行が、例外へ渡す行の一覧に無ければ、その行を名指しする）</summary>
    /// <remarks>
    /// サーバーは、一覧の行が全部クライアントの送った行のときだけ文を返す。一覧に無い行は、送っていない行でも文に出る。
    /// </remarks>
    /// <param name="message">文の行</param>
    /// <param name="rows">次の行（例外へ渡す行の一覧）</param>
    public static string RefusalOf(string message, string rows)
    {
        var handed = Identifier.Matches(rows).Select(match => match.Value).ToHashSet();
        var leftOut = NamedRow
            .Matches(message)
            .Select(match => match.Groups[1].Value)
            // 外せないコレクションの型の名前は、行ではない
            .Where(name => name != "children" && !handed.Contains(name))
            .Distinct()
            .ToArray();

        return leftOut.Length == 0
            ? PassageOf(message)
            : $"文に出る行が一覧に無い（{string.Join("・", leftOut)}）: {message.Trim()}";
    }

    /// <summary>断る例外の文が当たる一節（ちょうど 1 つに当たらなければ、その文を名指しする）</summary>
    public static string PassageOf(string message)
    {
        var hits = Refusals
            .Where(refusal => message.Contains(refusal.Passage, StringComparison.Ordinal))
            .Select(refusal => refusal.Passage)
            .ToArray();

        return hits.Length == 1 ? hits[0] : $"{hits.Length} つの一節に当たる: {message.Trim()}";
    }

    /// <summary>登録のマス（「行 | 列 = 答え」。行ごとに左から）</summary>
    public static IReadOnlyList<string> RegisteredCells(GraphSaveAnswerTable table, bool japanese)
    {
        return
        [
            .. from row in table.Rows
            from column in table.Columns
            let cell = table.Cells.Single(at => at.Row == row.Id && at.Column == column.Id)
            select $"{Label(row)} | {Label(column)} = {cell.Answer}",
        ];

        string Label(GraphSaveLabel label) => japanese ? label.Japanese : label.English;
    }

    /// <summary>docs の表のマス（「行 | 列 = 答え」）</summary>
    /// <remarks>
    /// 登録に無い列は、右端の注（<see cref="GraphSaveAnswerTable.HasRemarks"/>）だけを読み飛ばし、ほかはマスとして出す。
    /// </remarks>
    public static IReadOnlyList<string> DocumentedCells(
        IReadOnlyList<string> lines,
        GraphSaveAnswerTable table,
        bool japanese
    )
    {
        var rows = lines.Select(CellsOf).ToList();

        if (rows.Count < 3 || !rows[1].All(cell => Separator.IsMatch(cell)))
        {
            throw new InvalidOperationException($"早見表 {table.Name} が Markdown の表でない");
        }

        var columns = rows[0].Skip(1).ToArray();

        if (table.HasRemarks)
        {
            columns = columns[..^1];
        }

        return
        [
            .. rows.Skip(2)
                .SelectMany(row =>
                    columns.Select(
                        (column, index) =>
                            $"{row[0]} | {column} = {AnswerOf(row.ElementAtOrDefault(index + 1) ?? "", japanese)}"
                    )
                ),
        ];
    }

    private static string AnswerOf(string cell, bool japanese) =>
        Words
            .Select(word => (word.Answer, Text: Plain(japanese ? word.Japanese : word.English)))
            .Where(word => cell.StartsWith(word.Text, StringComparison.Ordinal))
            .OrderByDescending(word => word.Text.Length)
            .Select(word => word.Answer.ToString())
            .FirstOrDefault()
        ?? $"読めない「{cell}」";

    private static string[] CellsOf(string line) =>
        [.. line.Trim().Trim('|').Split('|').Select(cell => Plain(cell.Trim()))];

    private static string Plain(string text) => text.Replace("**", "", StringComparison.Ordinal);

    private static IReadOnlyList<string> AfterMarker(string file, string marker)
    {
        var lines = File.ReadAllText(
                Path.Combine(LicenseDocumentParityTests.Root, file),
                Encoding.UTF8
            )
            .ReplaceLineEndings("\n")
            .Split('\n');
        var at = Array.IndexOf(lines, marker);

        if (at < 0)
        {
            throw new InvalidOperationException($"{file} に目印「{marker}」が無い");
        }

        return [.. lines.Skip(at + 1).SkipWhile(line => line.Length == 0)];
    }
}

/// <summary>図と早見表の読み取りの自己検査の入力</summary>
internal static class GraphSaveDocsProbes
{
    /// <summary>自己検査の期待</summary>
    public static readonly string[] Expected =
    [
        "text-only:same",
        "arrow:differs",
        "color:differs",
        "boxes:b+c",
        "original:none",
        "empty-cell:Alone | One",
        "other-answer:Alone | One",
        "missing-row:Alone | One",
        "extra-column:Alone | Two",
        "unknown-refusal:0",
        "left-out-row:文に出る行が一覧に無い（owner）",
    ];

    /// <summary>行 2 つの型を出す文の行（コレクションの型は行ではない）</summary>
    private const string Naming =
        "$\"The graph cannot be saved: {dependent.GetType().Name} is held by {owner.GetType().Name} in {children.GetType().Name}\",";

    private static readonly string[] Drawn =
    [
        "flowchart LR",
        "  a[\"A\"]",
        "  a -- \"none\" --> b --> c",
        "  class b,c refused",
    ];

    private static readonly string[] Written =
    [
        "| | One |",
        "|---|---|",
        "| **Alone** | ✕ Before writing |",
    ];

    private static readonly GraphSaveAnswerTable Table = new(
        "probe",
        [new("alone", "単独", "Alone")],
        [new("one", "一つ", "One")],
        [new("alone", "one", GraphSaveAnswer.RefusedBeforeWriting, [])]
    );

    /// <summary>自己検査の結果</summary>
    public static IReadOnlyList<string> Actual() =>
        [
            $"text-only:{Compare("\"none\"", "\"なし\"")}",
            $"arrow:{Compare("b --> c", "c --> b")}",
            $"color:{Compare("class b,c refused", "class b refused")}",
            $"boxes:{string.Join('+', GraphSaveDocs.BoxesOf(Drawn, "refused"))}",
            $"original:{Read(Written)}",
            $"empty-cell:{Read([Written[0], Written[1], "| **Alone** | |"])}",
            $"other-answer:{Read([Written[0], Written[1], "| **Alone** | ✓ |"])}",
            $"missing-row:{Read([Written[0], Written[1], "| **Other** | ✕ Before writing |"])}",
            $"extra-column:{Read(["| | One | Two |", "|---|---|---|", Written[2] + " ✓ |"])}",
            $"unknown-refusal:{GraphSaveDocs.PassageOf("The graph cannot be saved: something else")[..1]}",
            $"left-out-row:{GraphSaveDocs.RefusalOf(Naming, "[dependent, parent]").Split(':')[0]}",
        ];

    private static string Compare(string from, string to) =>
        GraphSaveDocs
            .Structure(Drawn)
            .SequenceEqual(
                GraphSaveDocs.Structure([
                    .. Drawn.Select(line => line.Replace(from, to, StringComparison.Ordinal)),
                ])
            )
            ? "same"
            : "differs";

    /// <summary>登録と食い違った最初のマス（無ければ none）</summary>
    private static string Read(IReadOnlyList<string> lines)
    {
        var registered = GraphSaveDocs.RegisteredCells(Table, japanese: false);
        var documented = GraphSaveDocs.DocumentedCells(lines, Table, japanese: false);
        var different =
            registered.Except(documented).FirstOrDefault()
            ?? documented.Except(registered).FirstOrDefault();

        return different?.Split(" = ")[0] ?? "none";
    }
}
