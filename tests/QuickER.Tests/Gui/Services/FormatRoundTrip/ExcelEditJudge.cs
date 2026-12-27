using System.Text.RegularExpressions;
using QuickER.Model;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>表 1 つの中身</summary>
internal sealed record ExcelTable(
    string Name,
    string Description,
    bool IsExcluded,
    string Memo,
    IReadOnlyList<string> Columns,
    IReadOnlyList<string> Uniques
);

/// <summary>リレーション 1 本の中身</summary>
/// <param name="Name">制約名（空なら、取込が付けた名前と比べない）</param>
/// <param name="Rest">制約名のほかの全部</param>
internal sealed record ExcelRelation(string Name, string Rest);

/// <summary>定義書の中身（運ぶ物だけ）</summary>
internal sealed record ExcelContents(
    IReadOnlyList<ExcelTable> Tables,
    IReadOnlyList<ExcelRelation> Relations
)
{
    /// <summary>図の中身</summary>
    public static ExcelContents Of(ErDiagram diagram)
    {
        var tables = diagram.Entities.ToDictionary(e => e.Id);

        return new(
            [
                .. diagram
                    .Entities.Select(e => new ExcelTable(
                        e.TableName,
                        e.Description,
                        e.ExcludeFromSync,
                        e.Memo,
                        [
                            .. e.Columns.Select(c =>
                                Column(
                                    c.Name,
                                    c.Description,
                                    c.DataType,
                                    c.IsNullable && !c.IsPrimaryKey,
                                    c.IsPrimaryKey,
                                    c.IsForeignKey
                                )
                            ),
                        ],
                        [
                            .. e
                                .UniqueConstraints.Select(u =>
                                    Unique(
                                        u.ColumnIds.Select(id =>
                                            e.Columns.Single(c => c.Id == id).Name
                                        ),
                                        u.IsLogical
                                    )
                                )
                                .Order(StringComparer.Ordinal),
                        ]
                    ))
                    .OrderBy(t => t.Name, StringComparer.Ordinal),
            ],
            [
                .. diagram.Relationships.Select(r => new ExcelRelation(
                    r.ConstraintName ?? "",
                    Relation(
                        tables[r.TargetEntityId].TableName,
                        r.ColumnPairs.Select(p =>
                            tables[r.TargetEntityId]
                                .Columns.Single(c => c.Id == p.TargetColumnId)
                                .Name
                        ),
                        tables[r.SourceEntityId].TableName,
                        r.ColumnPairs.Select(p =>
                            tables[r.SourceEntityId]
                                .Columns.Single(c => c.Id == p.SourceColumnId)
                                .Name
                        ),
                        r.Type,
                        r.OnDelete,
                        r.OnUpdate,
                        r.IsLogical,
                        r.ExcludeFromGraphSave
                    )
                )),
            ]
        );
    }

    /// <summary>この中身を正として、別の図の中身が同じか</summary>
    public bool Matches(ExcelContents actual) =>
        Tables.Count == actual.Tables.Count
        && Tables
            .Zip(actual.Tables)
            .All(pair =>
                pair.First.Name == pair.Second.Name
                && pair.First.Description == pair.Second.Description
                && pair.First.IsExcluded == pair.Second.IsExcluded
                && pair.First.Memo == pair.Second.Memo
                && pair.First.Columns.SequenceEqual(pair.Second.Columns)
                && pair.First.Uniques.SequenceEqual(pair.Second.Uniques)
            )
        && Relations.Count == actual.Relations.Count
        && Relations
            .Zip(actual.Relations)
            .All(pair =>
                pair.First.Rest == pair.Second.Rest
                && (pair.First.Name.Length == 0 || pair.First.Name == pair.Second.Name)
            );

    /// <summary>列 1 つを 1 行で書く</summary>
    public static string Column(
        string name,
        string description,
        string type,
        bool allowsNull,
        bool isKey,
        bool isForeignKey
    ) => $"{name}|{description}|{type}|null={allowsNull}|pk={isKey}|fk={isForeignKey}";

    /// <summary>一意制約 1 つを 1 行で書く（構成列の順序は運ばない）</summary>
    public static string Unique(IEnumerable<string> columns, bool isLogical) =>
        $"{string.Join(",", columns.Order(StringComparer.Ordinal))}|logical={isLogical}";

    /// <summary>リレーションの、制約名のほかを 1 行で書く</summary>
    public static string Relation(
        string child,
        IEnumerable<string> childColumns,
        string parent,
        IEnumerable<string> parentColumns,
        RelationshipType type,
        ForeignKeyReferentialAction onDelete,
        ForeignKeyReferentialAction onUpdate,
        bool isLogical,
        bool isExcluded
    ) =>
        $"{child}({string.Join(",", childColumns)})->{parent}({string.Join(",", parentColumns)})|{type}|{onDelete}|{onUpdate}|logical={isLogical}|excluded={isExcluded}";
}

/// <summary>シートの値を見出しの文字で読んだ結果</summary>
/// <param name="HasHeaders">運ぶ列の見出しが全部、1 つの行にそろっているか</param>
/// <param name="Contents">読んだ中身（読めない値・名前の無い行・図に無い名前があれば <c>null</c>＝断るのが正しい）</param>
internal sealed record ExcelReading(bool HasHeaders, ExcelContents? Contents);

/// <summary>定義書を、列の位置でなく見出しの文字で読む判定役</summary>
/// <remarks>
/// 製品の取込は列と表の始まりを位置（<c>TableDefinitionDocumentLayout</c>）で決める。判定役はその定数も取込の関数も使わず、
/// 見出しの行と列を文字で探し、見出しの下の値のある行を全部読む。見出しの文字はこのファイルに書き、製品の出力との一致は、
/// 手を入れていないブックを読む自己検査が確かめる。
/// </remarks>
internal static partial class ExcelEditJudge
{
    private static readonly string[][] SummaryHeaders =
    [
        ["Table Name", "Description", "Sync", "Memo"],
        ["テーブル名", "説明", "同期", "備考"],
    ];

    private static readonly string[][] DetailHeaders =
    [
        ["Column Name", "Description", "Data Type", "Required", "Key"],
        ["カラム名", "説明", "データ型", "必須", "キー"],
    ];

    private static readonly string[][] RelationHeaders =
    [
        [
            "Constraint Name",
            "Source Table",
            "Source Column",
            "Target Table",
            "Target Column",
            "Relation",
            "ON DELETE",
            "ON UPDATE",
            "DB constraint",
            "Graph save",
        ],
        [
            "制約名",
            "参照元テーブル",
            "参照元カラム",
            "参照先テーブル",
            "参照先カラム",
            "関係",
            "ON DELETE",
            "ON UPDATE",
            "DB の制約",
            "グラフ保存",
        ],
    ];

    /// <summary>ブックの値を読む</summary>
    /// <param name="summary">テーブル一覧の値</param>
    /// <param name="relations">リレーション一覧の値</param>
    /// <param name="details">詳細シートの名前（表の名前と同じ）と値</param>
    public static ExcelReading Read(
        string[,] summary,
        string[,] relations,
        IReadOnlyList<(string Name, string[,] Cells)> details
    )
    {
        var summaryRows = Rows(summary, SummaryHeaders);
        var relationRows = Rows(relations, RelationHeaders);
        var detailRows = details.Select(d => (d.Name, Rows: Rows(d.Cells, DetailHeaders))).ToList();

        if (summaryRows is null || relationRows is null || detailRows.Any(d => d.Rows is null))
        {
            return new(false, null);
        }

        try
        {
            return new(
                true,
                Contents(summaryRows, relationRows, [.. detailRows.Select(d => (d.Name, d.Rows!))])
            );
        }
        catch (UnreadableException)
        {
            return new(true, null);
        }
    }

    private static ExcelContents Contents(
        List<string[]> summary,
        List<string[]> relations,
        List<(string Name, List<string[]> Rows)> details
    )
    {
        Require(summary.All(row => row[0].Length > 0) && IsDistinct(summary.Select(row => row[0])));
        Require(
            summary
                .Select(row => row[0])
                .Order(StringComparer.Ordinal)
                .SequenceEqual(details.Select(d => d.Name).Order(StringComparer.Ordinal))
        );
        var columns = details.ToDictionary(d => d.Name, d => d.Rows.Select(row => row[0]).ToList());
        Require(columns.Values.All(names => names.All(n => n.Length > 0) && IsDistinct(names)));
        var foreignKeys = new HashSet<(string Table, string Column)>();
        var lines = relations.Select(row => ReadRelation(row, columns, foreignKeys)).ToList();

        return new(
            [
                .. summary
                    .Select(row => new ExcelTable(
                        row[0],
                        row[1],
                        Flag(row[2], "Included", "Excluded"),
                        row[3],
                        [
                            .. details
                                .Single(d => d.Name == row[0])
                                .Rows.Select(c =>
                                    ExcelContents.Column(
                                        c[0],
                                        c[1],
                                        c[2],
                                        c[3].Length == 0 && !Labels(c[4]).Contains("PK"),
                                        Labels(c[4]).Contains("PK"),
                                        foreignKeys.Contains((row[0], c[0]))
                                            || Labels(c[4]).Any(l => ForeignKey().IsMatch(l))
                                    )
                                ),
                        ],
                        Uniques(details.Single(d => d.Name == row[0]).Rows)
                    ))
                    .OrderBy(t => t.Name, StringComparer.Ordinal),
            ],
            lines
        );
    }

    private static List<string> Uniques(List<string[]> rows)
    {
        var groups = rows.SelectMany(row =>
                Labels(row[4])
                    .Select(label => Unique().Match(label))
                    .Where(match => match.Success)
                    .Select(match =>
                        (
                            Column: row[0],
                            IsLogical: match.Groups[1].Length > 0,
                            Number: match.Groups[2].Value
                        )
                    )
            )
            .GroupBy(item => item.Number)
            .ToList();
        Require(groups.All(group => group.Select(item => item.IsLogical).Distinct().Count() == 1));

        return
        [
            .. groups
                .Select(group =>
                    ExcelContents.Unique(group.Select(i => i.Column), group.First().IsLogical)
                )
                .Order(StringComparer.Ordinal),
        ];
    }

    private static ExcelRelation ReadRelation(
        string[] row,
        Dictionary<string, List<string>> columns,
        HashSet<(string Table, string Column)> foreignKeys
    )
    {
        var (child, parent) = (row[1], row[3]);
        Require(columns.ContainsKey(child) && columns.ContainsKey(parent));
        RelationshipType type = row[5] switch
        {
            "1:1" => RelationshipType.OneToOne,
            "N:1" => RelationshipType.OneToMany,
            "N:N" => RelationshipType.ManyToMany,
            _ => throw new UnreadableException(),
        };
        string[] childColumns = [];
        string[] parentColumns = [];

        if (type != RelationshipType.ManyToMany)
        {
            childColumns = Split(row[2]);
            parentColumns = Split(row[4]);
            Require(
                childColumns.Length == parentColumns.Length
                    && childColumns.All(columns[child].Contains)
                    && parentColumns.All(columns[parent].Contains)
            );
            foreignKeys.UnionWith(childColumns.Select(name => (child, name)));
        }

        return new(
            row[0],
            ExcelContents.Relation(
                child,
                childColumns,
                parent,
                parentColumns,
                type,
                Action(row[6]),
                Action(row[7]),
                Flag(row[8], "Physical", "Logical"),
                Flag(row[9], "Included", "Excluded")
            )
        );
    }

    private static ForeignKeyReferentialAction Action(string text) =>
        text switch
        {
            "" or "NO ACTION" => ForeignKeyReferentialAction.NoAction,
            "CASCADE" => ForeignKeyReferentialAction.Cascade,
            "SET NULL" => ForeignKeyReferentialAction.SetNull,
            "SET DEFAULT" => ForeignKeyReferentialAction.SetDefault,
            _ => throw new UnreadableException(),
        };

    private static bool Flag(string text, string off, string on) =>
        text.Length == 0 || text == off ? false
        : text == on ? true
        : throw new UnreadableException();

    private static string[] Labels(string key) =>
        key.Split(['/', ','], StringSplitOptions.RemoveEmptyEntries);

    private static string[] Split(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool IsDistinct(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return names.All(seen.Add);
    }

    private static void Require(bool condition)
    {
        if (!condition)
        {
            throw new UnreadableException();
        }
    }

    /// <summary>見出しの下の、値のある行（見出しの順に並べた値）。見出しが 1 つの行にそろっていなければ <c>null</c></summary>
    private static List<string[]>? Rows(string[,] cells, string[][] languages)
    {
        for (var row = 0; row < cells.GetLength(0); row++)
        {
            var texts = Enumerable
                .Range(0, cells.GetLength(1))
                .Select(column => cells[row, column])
                .ToList();

            foreach (var headers in languages)
            {
                var positions = headers.Select(header => texts.IndexOf(header)).ToArray();

                if (positions.Any(position => position < 0))
                {
                    continue;
                }

                return
                [
                    .. Enumerable
                        .Range(row + 1, cells.GetLength(0) - row - 1)
                        .Select(r => positions.Select(c => cells[r, c]).ToArray())
                        .Where(values => values.Any(value => value.Length > 0)),
                ];
            }
        }

        return null;
    }

    [GeneratedRegex("^L?FK[0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ForeignKey();

    [GeneratedRegex("^(L?)UQ([0-9]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Unique();

    /// <summary>見出しはそろうが、値を図として読めない</summary>
    private sealed class UnreadableException : Exception;
}
