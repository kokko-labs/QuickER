using System.IO;
using System.Text.RegularExpressions;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：RefusedNames（docs の「生成が断る名前」の 2 つの表と、生成が実際に出す診断）</summary>
/// <remarks>
/// <para>
/// 正本は名簿でなく、名前を置いた図を生成へ流して出た診断。名簿から作ると、名簿と断る条件の食い違いが docs にも写る。
/// 候補の名前は、名前 × 出どころの総当たり（<see cref="FixedNameGrid"/>）が集めた列とテーブルの名前の全部。
/// </para>
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> RefusedNames() =>
        [
            new(
                "docs-refused-names-single",
                "docs の「1 つだけで断る名前」の表は、条件を 1 つずつ満たした図で生成が実際に断る名前とちょうど一致する"
                    + "（項目は 対象 | 名前 | 断るとき。断る名前が増えても減っても、条件が変わっても赤）",
                ParityCompare.Multiset,
                RefusedNameDocs.RefusedByCondition,
                () => RefusedNameDocs.SingleRows(RefusedNameDocs.English)
            )
            {
                MinimumCanon = 25,
            },
            new(
                "docs-refused-names-every-condition",
                "全部の条件を同時に満たし、値オブジェクトも生成する図で断る名前は、docs の表の名前とちょうど一致する"
                    + "（表に無い条件でだけ断る名前を見つける）",
                ParityCompare.Set,
                RefusedNameDocs.RefusedUnderEveryCondition,
                () => RefusedNameDocs.SingleNames()
            )
            {
                MinimumCanon = 25,
            },
            new(
                "docs-refused-names-spellings",
                "docs の表の名前は、パスカルケースの綴りと、テーブルなら複数形でも、同じ条件で断る",
                ParityCompare.Multiset,
                () => [.. RefusedNameDocs.Spellings().Select(entry => entry.ToString())],
                RefusedNameDocs.RefusedSpellings
            )
            {
                MinimumCanon = 25,
            },
            new(
                "docs-refused-names-single-ja-matches-en",
                "docs の「1 つだけで断る名前」の表は、英語版と日本語版で、対象・名前・断るときが同じ順に並ぶ",
                ParityCompare.Sequence,
                () => RefusedNameDocs.SingleRows(RefusedNameDocs.English),
                () => RefusedNameDocs.SingleRows(RefusedNameDocs.Japanese)
            )
            {
                MinimumCanon = 25,
            },
            new(
                "docs-refused-names-combinations",
                "docs の「組み合わせで断る名前」の表の例は、片方だけなら診断なしで通り、両方を置くと、書いてある名前を"
                    + "名指しするエラーか警告になる",
                ParityCompare.Multiset,
                RefusedNameDocs.CombinationOutcomes,
                () => RefusedNameDocs.CombinationRows(RefusedNameDocs.English)
            )
            {
                MinimumCanon = 19,
            },
            new(
                "docs-refused-names-combinations-cover-tables",
                "テーブル order から作るクラスの名前とぶつかるテーブルのうち、生成が断るものは、どれも docs の"
                    + "「組み合わせで断る名前」の「重なる名前」に載っているクラスとぶつかる",
                ParityCompare.Multiset,
                () => RefusedNameDocs.RefusedTablePairs(documentedOnly: false),
                () => RefusedNameDocs.RefusedTablePairs(documentedOnly: true)
            )
            {
                MinimumCanon = 8,
            },
            new(
                "docs-refused-names-combinations-ja-matches-en",
                "docs の「組み合わせで断る名前」の表は、英語版と日本語版で、同じ例・同じ名前・同じ結果が同じ順に並ぶ",
                ParityCompare.Sequence,
                () => RefusedNameDocs.CombinationRows(RefusedNameDocs.English),
                () => RefusedNameDocs.CombinationRows(RefusedNameDocs.Japanese)
            )
            {
                MinimumCanon = 19,
            },
        ];
}

/// <summary>docs の「生成が断る名前」の表の読み取りと、生成が実際に断る名前の割り出し</summary>
internal static partial class RefusedNameDocs
{
    /// <summary>1 つの表に置く列の数の上限（増やしすぎると、1 つのクラスの検査が遅くなる）</summary>
    private const int ColumnsPerTable = 20;

    /// <summary>英語版の docs</summary>
    public static Language English { get; } =
        new(
            "docs/code-generation.md",
            "Table",
            "Column",
            "Stops",
            "Warns",
            condition => condition.English,
            combination => combination.English
        );

    /// <summary>日本語版の docs</summary>
    public static Language Japanese { get; } =
        new(
            "docs/code-generation.ja.md",
            "テーブル",
            "列",
            "止まる",
            "警告で知らせる",
            condition => condition.Japanese,
            combination => combination.Japanese
        );

    /// <summary>断る条件（docs の語・図の形・生成のオプション）。先頭は条件なし</summary>
    /// <remarks>条件ごとに、それだけを足した図と、足さない図（<c>Without</c>）で断る名前の差を取る。</remarks>
    private static IReadOnlyList<Condition> Conditions { get; } =
    [
        new("Always", "いつも", null, (_, _) => { }, false, false),
        new(
            "Repositories are generated",
            "Repository を生成するとき",
            "Always",
            (_, _) => { },
            true,
            false
        ),
        new(
            "Two-way sync is generated",
            "双方向同期を生成するとき",
            "Repositories are generated",
            (_, _) => { },
            true,
            true
        ),
        new(
            "The table has a unique constraint",
            "テーブルに一意制約があるとき",
            "Always",
            (_, table) => AddUniqueConstraint(table),
            false,
            false
        ),
        new(
            "The table has a child table",
            "テーブルに子テーブルがあるとき",
            "Always",
            AddChild,
            false,
            false
        ),
        new(
            "The table has exactly one parent table",
            "親テーブルが 1 つだけのとき",
            "Always",
            AddParent,
            false,
            false
        ),
        new(
            "The table has a description",
            "テーブルに説明があるとき",
            "Always",
            (_, table) => table.Description = "Holder of one name.",
            false,
            false
        ),
    ];

    /// <summary>組み合わせの行（docs の語と、例の 2 つの名前の置き方）</summary>
    private static IReadOnlyList<Combination> Combinations { get; } =
    [
        new("Two tables with the same singular", "単数形が同じ 2 つのテーブル", TwoTables),
        new(
            "A table and the edit model of another table",
            "テーブルと、ほかのテーブルの EditModel",
            TwoTables
        ),
        new(
            "A table and the repository contract of another table",
            "テーブルと、ほかのテーブルの Repository 契約",
            TwoTables
        ),
        new(
            "A table and the entity class of another table",
            "テーブルと、ほかのテーブルのエンティティ",
            TwoTables
        ),
        new(
            "A table and the mapper of another table",
            "テーブルと、ほかのテーブルの Mapper",
            TwoTables
        ),
        new(
            "A table and the remote contract of another table",
            "テーブルと、ほかのテーブルのリモートの契約",
            TwoTables
        ),
        new(
            "A table and the remote client of another table",
            "テーブルと、ほかのテーブルのリモートのクライアント",
            TwoTables
        ),
        new(
            "A table and the in-memory repository of another table",
            "テーブルと、ほかのテーブルのインメモリの Repository",
            TwoTables
        ),
        new(
            "A table and the EF Core repository of another table",
            "テーブルと、ほかのテーブルの EF Core の Repository",
            TwoTables
        ),
        new(
            "Two tables whose generated names differ only in case",
            "作られる名前が大文字小文字だけ違う 2 つのテーブル",
            TwoTables
        ),
        new(
            "Two columns of one table that give the same name",
            "作られる名前が同じになる、1 つのテーブルの 2 つの列",
            TwoColumns
        ),
        new(
            "Two columns of one table whose generated names differ only in case",
            "作られる名前が大文字小文字だけ違う、1 つのテーブルの 2 つの列",
            TwoColumns
        ),
        new(
            "A column and the input property of another column",
            "列と、ほかの列の画面入力用のプロパティ",
            TwoColumns
        ),
        new(
            "A column and the change hook of another column",
            "列と、ほかの列の変更のフック",
            TwoColumns
        ),
        new("A column and the class of its table", "列と、そのテーブルのクラス", TableAndColumn),
        new(
            "A column and a navigation property",
            "列と、ナビゲーションプロパティ",
            ParentAndColumn
        ),
        new(
            "A column and a navigation property whose generated names differ only in case",
            "作られる名前が大文字小文字だけ違う、列とナビゲーションプロパティ",
            ParentAndColumn
        ),
        new(
            "Two table names without a letter or digit",
            "文字も数字も含まない 2 つのテーブル名",
            TwoTables
        ),
        new(
            "Columns of different tables whose generated names differ only in case",
            "作られる名前が大文字小文字だけ違う、別々のテーブルの列",
            ColumnsOfTwoTables
        ),
    ];

    /// <summary>1 つだけで断る名前の表の項目（1 つの名前が 1 項目。語は英語へそろえる）</summary>
    /// <param name="language">読む docs</param>
    public static IReadOnlyList<string> SingleRows(Language language) =>
        [.. Entries(language).Select(entry => entry.ToString())];

    /// <summary>1 つだけで断る名前の表の、対象と名前だけ（条件を外す）</summary>
    public static IReadOnlyList<string> SingleNames() =>
        [.. Entries(English).Select(entry => $"{Kind(entry.IsTable)} | {entry.Name}")];

    /// <summary>条件を 1 つずつ満たした図で、生成が断る名前（その条件が無くても断る名前は除く）</summary>
    public static IReadOnlyList<string> RefusedByCondition()
    {
        var refused = Conditions.ToDictionary(
            condition => condition.English,
            condition =>
                // テーブルには表の形を足さないので、生成のオプションが同じ条件の図は、条件なしの図と同じ
                (
                    condition.Without == Conditions[0].English && !condition.HasRepositories
                        ? new[] { false }
                        : [true, false]
                )
                    .SelectMany(isTable =>
                        WithoutPlurals(
                                isTable,
                                RefusedCandidates(condition, isTable, withValueObjects: false)
                            )
                            .Select(name => (IsTable: isTable, Name: name))
                    )
                    .ToHashSet()
        );

        return
        [
            .. Conditions.SelectMany(condition =>
                refused[condition.English]
                    .Where(entry =>
                        condition.Without is null || !refused[condition.Without].Contains(entry)
                    )
                    .Select(entry =>
                        new Entry(entry.IsTable, entry.Name, condition.English).ToString()
                    )
            ),
        ];
    }

    /// <summary>全部の条件を満たし、値オブジェクトも生成する図で、生成が断る名前（対象と名前だけ）</summary>
    public static IReadOnlyList<string> RefusedUnderEveryCondition()
    {
        var every = new Condition(
            "every",
            "every",
            null,
            (diagram, table) =>
            {
                foreach (var condition in Conditions)
                {
                    condition.Shape(diagram, table);
                }
            },
            true,
            true
        );

        return
        [
            .. new[] { true, false }.SelectMany(isTable =>
                WithoutPlurals(isTable, RefusedCandidates(every, isTable, withValueObjects: true))
                    .Select(name => $"{Kind(isTable)} | {name}")
            ),
        ];
    }

    /// <summary>docs の表の名前の、別の綴り（パスカルケースと、テーブルの複数形）</summary>
    public static IReadOnlyList<Entry> Spellings() =>
        [
            .. Entries(English)
                .SelectMany(entry =>
                    entry.IsTable
                        ? new[]
                        {
                            entry with
                            {
                                Name = Pascal(entry.Name),
                            },
                            entry with
                            {
                                Name = entry.Name.EndsWith('y')
                                    ? entry.Name[..^1] + "ies"
                                    : entry.Name + "s",
                            },
                        }
                        : [entry with { Name = Pascal(entry.Name) }]
                ),
        ];

    /// <summary>別の綴りのうち、生成が同じ条件で断るもの</summary>
    public static IReadOnlyList<string> RefusedSpellings() =>
        [
            .. Spellings()
                .GroupBy(entry => (entry.IsTable, entry.When))
                .SelectMany(group =>
                    Refused(
                            Conditions.Single(condition => condition.English == group.Key.When),
                            group.Key.IsTable,
                            [.. group.Select(entry => entry.Name)],
                            withValueObjects: false
                        )
                        .Select(name =>
                            new Entry(group.Key.IsTable, name, group.Key.When).ToString()
                        )
                ),
        ];

    /// <summary>組み合わせの表の項目（語は英語へそろえる）</summary>
    /// <param name="language">読む docs</param>
    public static IReadOnlyList<string> CombinationRows(Language language) =>
        [
            .. Table(language.File, "combinations")
                .Select(row =>
                    Outcome(
                        Lookup(Combinations, language.CombinationText, row[0]).English,
                        CodeSpans(row[1]),
                        CodeSpans(row[2]),
                        row[3] == language.Stops ? "stops"
                            : row[3] == language.Warns ? "warns"
                            : throw new InvalidDataException($"知らない結果の語: {row[3]}")
                    )
                ),
        ];

    /// <summary>組み合わせの表の例（英語版）を生成へ流した結果</summary>
    public static IReadOnlyList<string> CombinationOutcomes()
    {
        var rows = Table(English.File, "combinations");

        return
        [
            .. Combinations.Select(combination =>
            {
                var row = rows.Single(row => row[0] == combination.English);
                var names = CodeSpans(row[1]);
                var clashes = CodeSpans(row[2]);

                foreach (var alone in names.Select(name => names.Select(n => n == name)))
                {
                    var diagram = combination.Build(names, [.. alone]);

                    if (Generate(diagram, Conditions[1], true, true).Diagnostics is [var stray, ..])
                    {
                        return $"{combination.English}: 片方だけでも診断が出る（{stray.Message}）";
                    }
                }

                var diagnostics = Generate(
                    combination.Build(names, [true, true]),
                    Conditions[1],
                    true,
                    everyOutput: true
                ).Diagnostics;
                var named = diagnostics.Select(NamedItems).ToList();
                var found = clashes.Where(clash => named.Any(items => Mentions(items, clash)));
                return Outcome(
                    combination.English,
                    names,
                    [.. found],
                    diagnostics.Any(diagnostic => IsError(diagnostic)) ? "stops"
                        : diagnostics.Count > 0 ? "warns"
                        : "passes"
                );
            }),
        ];
    }

    /// <summary>組み合わせの表の例（英語版）を 2 つとも置いた図と、生成が止まると書いてあるか</summary>
    /// <remarks>書いてある結果と実際の生成は <see cref="CombinationOutcomes"/> が照合する。</remarks>
    public static IEnumerable<(
        string Combination,
        ErDiagram Diagram,
        IReadOnlyList<string> Names,
        bool Stops
    )> CombinationExamples()
    {
        var rows = Table(English.File, "combinations");

        return Combinations.Select(combination =>
        {
            var row = rows.Single(row => row[0] == combination.English);
            var names = CodeSpans(row[1]);
            return (
                combination.English,
                combination.Build(names, [true, true]),
                names,
                row[3] == English.Stops
            );
        });
    }

    /// <summary>テーブル <c>order</c> と並べると生成が断るテーブル名（<c>order</c> から作るクラスの名前へ寄せて作る）</summary>
    /// <remarks>
    /// 候補は、クラス名の型紙（<see cref="FixedNameLevels.TableTemplates"/>。生成物の宣言と照合済み）から作る。<c>order</c> の
    /// クラスの名前そのものと、それを別の型紙で読んだ語幹（<c>IOrderRepository</c> の <c>i_order</c>）の全部。
    /// 出力を足して新しいクラスができると候補も増えるので、docs の行の足し忘れが赤になる。
    /// </remarks>
    /// <param name="documentedOnly">docs の「重なる名前」のどれかを診断が名指しするものだけにするか</param>
    public static IReadOnlyList<string> RefusedTablePairs(bool documentedOnly)
    {
        const string Stem = "Order";
        var classes = FixedNameLevels.TableTemplates.Select(template =>
            template.Replace("{0}", Stem, StringComparison.Ordinal)
        );
        var documented = Table(English.File, "combinations")
            .SelectMany(row => CodeSpans(row[2]))
            .ToList();

        return
        [
            .. classes
                .SelectMany(name =>
                    FixedNameLevels
                        .TableTemplates.Select(template => template.Split("{0}"))
                        .Where(parts =>
                            name.Length > parts[0].Length + parts[1].Length
                            && name.StartsWith(parts[0], StringComparison.Ordinal)
                            && name.EndsWith(parts[1], StringComparison.Ordinal)
                        )
                        .Select(parts => name[parts[0].Length..^parts[1].Length])
                        .Append(name)
                )
                .Where(name => name != Stem)
                .Distinct(StringComparer.Ordinal)
                .Where(name =>
                {
                    var messages = Generate(
                        TwoTables([Stem, name], [true, true]),
                        Conditions[1],
                        true,
                        everyOutput: true
                    )
                        .Diagnostics.Where(IsError)
                        .Select(NamedItems)
                        .ToList();
                    return messages.Count > 0
                        && (
                            !documentedOnly
                            || messages.Any(message =>
                                documented.Any(clash => Mentions(message, clash))
                            )
                        );
                }),
        ];
    }

    private static string Outcome(
        string combination,
        IEnumerable<string> names,
        IEnumerable<string> clashes,
        string result
    ) => $"{combination} | {string.Join(", ", names)} | {string.Join(", ", clashes)} | {result}";

    private static IReadOnlyList<Entry> Entries(Language language) =>
        [
            .. Table(language.File, "single")
                .SelectMany(row =>
                {
                    var isTable =
                        row[0] == language.TableWord
                        || (
                            row[0] == language.ColumnWord
                                ? false
                                : throw new InvalidDataException($"知らない対象の語: {row[0]}")
                        );
                    var when = Lookup(Conditions, language.ConditionText, row[2]).English;
                    return CodeSpans(row[1]).Select(name => new Entry(isTable, name, when));
                }),
        ];

    /// <summary>候補の名前（テーブルは、総当たりが置く複数形の綴りを、末尾の s を外した綴りでも置く）</summary>
    private static IReadOnlyList<string> Candidates(bool isTable) =>
        [
            .. FixedNameGrid
                .CasesOf(isTable ? FixedNameSource.Table : FixedNameSource.Column)
                .SelectMany(entry =>
                    isTable && entry.Text.Length > 1 && entry.Text.EndsWith('s')
                        ? new[] { entry.Text[..^1], entry.Text }
                        : [entry.Text]
                )
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

    /// <summary>候補の名前の、区切りを外して小文字にした綴り（<c>row_state</c> の <c>rowstate</c>）</summary>
    /// <remarks>
    /// C# では大文字小文字だけ違う別の名前（<c>Rowstate</c>）になるので、もとの名前とは断るかどうかが別に決まる。
    /// もとの名前と同じ図に置くと候補どうしが大文字小文字だけ違う名前でぶつかるので、分けて流す。
    /// </remarks>
    private static IReadOnlyList<string> JoinedCandidates(bool isTable) =>
        [
            .. Candidates(isTable)
                .Where(name => name.Trim('_').Contains('_'))
                .Select(name => name.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant())
                .Except(Candidates(isTable), StringComparer.OrdinalIgnoreCase),
        ];

    /// <summary>候補の 2 つの綴り（そのままと、区切りを外した小文字）のうち、その条件の図で生成が断る名前</summary>
    private static IReadOnlyList<string> RefusedCandidates(
        Condition condition,
        bool isTable,
        bool withValueObjects
    ) =>
        [
            .. Refused(condition, isTable, Candidates(isTable), withValueObjects),
            .. Refused(condition, isTable, JoinedCandidates(isTable), withValueObjects),
        ];

    /// <summary>断る名前のうち、末尾の s を外した綴りも断るテーブル名を除く（docs は単数形だけを載せる）</summary>
    private static IEnumerable<string> WithoutPlurals(
        bool isTable,
        IReadOnlyCollection<string> refused
    ) => refused.Where(name => !isTable || !name.EndsWith('s') || !refused.Contains(name[..^1]));

    /// <summary>候補のうち、その条件の図で生成が断る名前</summary>
    /// <remarks>
    /// まとめて 1 つの図に置き、診断が名指しした名前を外して、エラーが無くなるまで流す。外した名前は 1 つずつの図で流し直し、
    /// そこでも断られたものだけを数える（候補どうしのぶつかりを数えない）。警告でも外し、候補を名指ししない診断なら、名指しした表の
    /// 候補を全部外す。表示名の仕組みを省く警告（<c>display_name</c>）は表だけを名指しし、同じ表のほかの名前
    /// （<c>default_display_name</c>）を断る理由を消すため。
    /// </remarks>
    private static IReadOnlyList<string> Refused(
        Condition condition,
        bool isTable,
        IReadOnlyList<string> candidates,
        bool withValueObjects
    )
    {
        var suspects = new List<string>();
        var remaining = candidates.ToList();

        while (remaining.Count > 0)
        {
            var diagnostics = Generate(
                Diagram(condition, isTable, remaining),
                condition,
                withValueObjects
            ).Diagnostics;
            var named = diagnostics
                .Select(NamedItems)
                .SelectMany(items =>
                {
                    var direct = remaining.Where(name => Mentions(items, name)).ToList();
                    return direct.Count > 0 || isTable
                        ? direct
                        : remaining
                            .Chunk(ColumnsPerTable)
                            .Where((_, index) => Mentions(items, Holder(index)))
                            .SelectMany(chunk => chunk);
                })
                .ToHashSet(StringComparer.Ordinal);

            if (named.Count == 0)
            {
                if (diagnostics.FirstOrDefault(IsError) is { } stray)
                {
                    throw new InvalidDataException($"候補を名指ししないエラー: {stray.Message}");
                }

                break;
            }

            suspects.AddRange(named);
            remaining.RemoveAll(named.Contains);
        }

        return
        [
            .. suspects.Where(name =>
                Generate(Diagram(condition, isTable, [name]), condition, withValueObjects)
                    .Diagnostics.Any(diagnostic => IsError(diagnostic))
            ),
        ];
    }

    private static ErDiagram Diagram(Condition condition, bool isTable, IReadOnlyList<string> names)
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };

        if (isTable)
        {
            // 関係の相手に置くと、断られるのは相手の表のナビゲーションになる（列の行が受け持つ）ので、表の形は足さない
            foreach (var name in names)
            {
                AddTable(diagram, name);
            }

            return diagram;
        }

        foreach (var (chunk, index) in names.Chunk(ColumnsPerTable).Select((c, i) => (c, i)))
        {
            var table = AddTable(diagram, Holder(index));

            foreach (var name in chunk)
            {
                FixedNameContext.AddColumn(table, name, "int", isNullable: true);
            }

            condition.Shape(diagram, table);
        }

        return diagram;
    }

    private static string Holder(int index) => $"zholder{index}x";

    private static CodeGenerationResult Generate(
        ErDiagram diagram,
        Condition condition,
        bool withValueObjects,
        bool everyOutput = false
    ) =>
        CodegenRunner.Generate(
            diagram,
            DialectNames.SqlServer,
            new CodeGenerationOptions
            {
                RootNamespace = CodegenRunner.RootNamespace,
                GenerateEditModels = true,
                GenerateMappers = true,
                GenerateRepositories = condition.HasRepositories,
                RepositoryDialects = condition.HasSync
                    ? [DialectNames.SqlServer, DialectNames.Sqlite]
                    : [DialectNames.SqlServer],
                GenerateSyncSupport = condition.HasSync,
                GenerateValueObjects = withValueObjects,
                GenerateInMemoryRepositories = everyOutput,
                GenerateEfCoreRepositories = everyOutput,
                GenerateRemoteContracts = everyOutput,
                GenerateRemoteServices = everyOutput,
                UseRuntimePackages = true,
            }
        );

    private static Entity AddTable(ErDiagram diagram, string name)
    {
        var table = new Entity { TableName = name };
        FixedNameContext.AddColumn(table, "zid", "int", isKey: true);
        diagram.Entities.Add(table);
        return table;
    }

    private static void AddUniqueConstraint(Entity table)
    {
        var column = FixedNameContext.AddColumn(table, "zunique", "int", isNullable: true);
        table.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [column.Id] });
    }

    private static void AddChild(ErDiagram diagram, Entity table)
    {
        var child = AddTable(diagram, $"zchild{diagram.Entities.Count}x");
        var link = FixedNameContext.AddColumn(child, "zlink", "int", isNullable: true);
        FixedNameContext.Relate(
            diagram,
            table,
            table.Columns[0],
            child,
            link,
            RelationshipType.OneToMany
        );
    }

    private static void AddParent(ErDiagram diagram, Entity table)
    {
        var parent = AddTable(diagram, $"zparent{diagram.Entities.Count}x");
        var link = FixedNameContext.AddColumn(table, "zlink", "int", isNullable: true);
        FixedNameContext.Relate(
            diagram,
            parent,
            parent.Columns[0],
            table,
            link,
            RelationshipType.OneToMany
        );
    }

    private static ErDiagram TwoTables(IReadOnlyList<string> names, IReadOnlyList<bool> placed)
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };

        foreach (var name in names.Where((_, index) => placed[index]))
        {
            AddTable(diagram, name);
        }

        return diagram;
    }

    private static ErDiagram TwoColumns(IReadOnlyList<string> names, IReadOnlyList<bool> placed) =>
        TableWithColumns("zholder", names.Where((_, index) => placed[index]));

    private static ErDiagram TableAndColumn(
        IReadOnlyList<string> names,
        IReadOnlyList<bool> placed
    ) => TableWithColumns(placed[0] ? names[0] : "zholder", placed[1] ? [names[1]] : []);

    private static ErDiagram ParentAndColumn(
        IReadOnlyList<string> names,
        IReadOnlyList<bool> placed
    )
    {
        var diagram = TableWithColumns("zholder", placed[1] ? [names[1]] : []);

        if (placed[0])
        {
            var parent = AddTable(diagram, names[0]);
            var holder = diagram.Entities[0];

            // 外部キーの列と参照先の列を同じ名前にし、値オブジェクトの型を共有する警告を出さない
            parent.Columns[0].Name = "zlink";
            var link = FixedNameContext.AddColumn(holder, "zlink", "int", isNullable: true);
            FixedNameContext.Relate(
                diagram,
                parent,
                parent.Columns[0],
                holder,
                link,
                RelationshipType.OneToMany
            );
        }

        return diagram;
    }

    private static ErDiagram ColumnsOfTwoTables(
        IReadOnlyList<string> names,
        IReadOnlyList<bool> placed
    )
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };

        for (var index = 0; index < names.Count; index++)
        {
            var table = AddTable(diagram, $"zholder{index}x");

            if (placed[index])
            {
                FixedNameContext.AddColumn(table, names[index], "int", isNullable: true);
            }
        }

        return diagram;
    }

    private static ErDiagram TableWithColumns(string tableName, IEnumerable<string> columns)
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };
        var table = AddTable(diagram, tableName);

        foreach (var column in columns)
        {
            FixedNameContext.AddColumn(table, column, "int", isNullable: true);
        }

        return diagram;
    }

    /// <summary>目印の直後の表の行（見出しと区切りの行を除く）</summary>
    private static IReadOnlyList<IReadOnlyList<string>> Table(string file, string marker)
    {
        var lines = File.ReadAllLines(Path.Combine(LicenseDocumentParityTests.Root, file));
        var at = Array.IndexOf(lines, $"<!-- refused-names: {marker} -->");

        if (at < 0 || at != Array.LastIndexOf(lines, lines[at]))
        {
            throw new InvalidDataException($"{file} に目印 {marker} が 1 つだけ要る");
        }

        return
        [
            .. lines
                .Skip(at + 1)
                .TakeWhile(line => line.StartsWith('|'))
                .Skip(2)
                .Select(line => line.Trim('|').Split('|').Select(cell => cell.Trim()).ToArray()),
        ];
    }

    private static T Lookup<T>(IEnumerable<T> entries, Func<T, string> text, string cell)
        where T : class =>
        entries.SingleOrDefault(entry => text(entry) == cell)
        ?? throw new InvalidDataException($"登録に無い語: {cell}");

    private static IReadOnlyList<string> CodeSpans(string cell) =>
        [.. CodeSpan().Matches(cell).Select(match => match.Groups[1].Value)];

    /// <summary>診断の書式に差し込まれた項目（1 行に 1 つ）</summary>
    /// <remarks>
    /// 文の全部を見ると、書式の決まり文句に例として入っている名前（<c>OrderEditModel</c>・<c>CustomerEntity</c> など）まで、
    /// 診断が名指ししたと数える。
    /// </remarks>
    private static string NamedItems(GenerationDiagnostic diagnostic)
    {
        var identified = DiagnosticMatcher.Identify(diagnostic);
        return identified.Key is null
            ? throw new InvalidDataException($"どの書式にも当たらない診断: {diagnostic.Message}")
            : string.Join('\n', identified.Items);
    }

    // 名前ごとに正規表現を組むのは遅いので、綴りを含まない診断は先に外す
    private static bool Mentions(string message, string name) =>
        message.Contains(name, StringComparison.Ordinal)
        && Regex.IsMatch(
            message,
            $"(?<![\\w-]){Regex.Escape(name)}(?![\\w-])",
            RegexOptions.CultureInvariant
        );

    private static bool IsError(GenerationDiagnostic diagnostic) =>
        diagnostic.Severity == GenerationDiagnosticSeverity.Error;

    private static string Pascal(string name) =>
        string.Concat(name.Split('_').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    private static string Kind(bool isTable) => isTable ? "table" : "column";

    [GeneratedRegex("`([^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex CodeSpan();

    /// <summary>読む docs と、表の語</summary>
    /// <param name="File">リポジトリのルートからのパス</param>
    /// <param name="TableWord">テーブルの語</param>
    /// <param name="ColumnWord">列の語</param>
    /// <param name="Stops">エラーで止まる語</param>
    /// <param name="Warns">警告で知らせる語</param>
    /// <param name="ConditionText">条件の語</param>
    /// <param name="CombinationText">組み合わせの語</param>
    internal sealed record Language(
        string File,
        string TableWord,
        string ColumnWord,
        string Stops,
        string Warns,
        Func<Condition, string> ConditionText,
        Func<Combination, string> CombinationText
    );

    /// <summary>断る条件 1 つ</summary>
    /// <param name="English">英語版の語（条件の名前を兼ねる）</param>
    /// <param name="Japanese">日本語版の語</param>
    /// <param name="Without">差を取る相手の条件（null なら差を取らない）</param>
    /// <param name="Shape">名前を置いた表へ足す形</param>
    /// <param name="HasRepositories">Repository を生成するか</param>
    /// <param name="HasSync">双方向同期を生成するか</param>
    internal sealed record Condition(
        string English,
        string Japanese,
        string? Without,
        Action<ErDiagram, Entity> Shape,
        bool HasRepositories,
        bool HasSync
    );

    /// <summary>組み合わせの行 1 つ</summary>
    /// <param name="English">英語版の語</param>
    /// <param name="Japanese">日本語版の語</param>
    /// <param name="Build">例の 2 つの名前のうち、置くと決めたものだけを置いた図を作る関数</param>
    internal sealed record Combination(
        string English,
        string Japanese,
        Func<IReadOnlyList<string>, IReadOnlyList<bool>, ErDiagram> Build
    );

    /// <summary>1 つだけで断る名前 1 つ</summary>
    /// <param name="IsTable">テーブルの名前か（偽なら列）</param>
    /// <param name="Name">名前</param>
    /// <param name="When">断る条件（英語版の語）</param>
    internal sealed record Entry(bool IsTable, string Name, string When)
    {
        /// <summary>照合の項目の綴り</summary>
        public override string ToString() => $"{Kind(IsTable)} | {Name} | {When}";
    }
}
