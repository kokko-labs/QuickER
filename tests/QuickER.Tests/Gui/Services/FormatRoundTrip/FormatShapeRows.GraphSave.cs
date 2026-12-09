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
                    "グラフ保存の対象にしないリレーション: Excel 定義書はリレーション一覧のグラフ保存の列（11 列目）に Excluded と書いて読み戻し、HTML 定義書も同じ語を書き、C# リバースは子の側のナビゲーションの cascade の false から読み戻し、DBML・Mermaid は印を落として告知する（対象のリレーションは Included）"
                )
                .Build(GraphSaveExclusionDiagram)
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Relationship *", 2).Single("GraphSaveExcluded *");
                        e.Output.Contains("!K4=Excluded")
                            .Contains("!K5=Included")
                            .Contains("!J4=Physical")
                            .That(
                                "TableDefinitionDocumentLayout.RelationshipGraphSaveColumn が 11 列目（K 列）",
                                _ => TableDefinitionDocumentLayout.RelationshipGraphSaveColumn == 11
                            )
                            .That(
                                "リレーション一覧の見出し行の最後のセルの列が備考の列（TableDefinitionDocumentLayout.RelationshipMemoColumn）",
                                LastUsedColumnIs(
                                    "Relationship List",
                                    TableDefinitionDocumentLayout.RelationshipHeaderRow,
                                    TableDefinitionDocumentLayout.RelationshipMemoColumn
                                )
                            );
                    },
                    nameof(DiagramExportFormat.Excel)
                )
                .Expect(
                    e =>
                        e.Output.Contains("<td>Excluded</td>")
                            .Contains("<td>Included</td>")
                            .That(
                                "リレーション一覧の見出しは ON UPDATE・DB の制約・グラフ保存の順",
                                HtmlTextsInOrder(
                                    "<th>ON UPDATE</th>",
                                    "<th>DB constraint</th>",
                                    "<th>Graph save</th>"
                                )
                            ),
                    nameof(DiagramExportFormat.Html)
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
            Shape(
                    "graph-save-exclusion-on-many-to-many-is-blank-in-excel",
                    "多対多のリレーションが保つグラフ保存の印: 多対多では印が効かないので、Excel・HTML 定義書はグラフ保存の欄を空欄で書き（Excel の往復で印が消える）、多対多でないリレーションは Included と書く"
                )
                .Build(GraphSaveExclusionOnManyToManyDiagram)
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Relationship *", 1)
                            .Count("ManyToMany *", 1)
                            .None("GraphSaveExcludedManyToMany *");
                        e.Output.Contains("!K4=Included")
                            .That(
                                "多対多の行（5 行目）のグラフ保存の欄（K5）が空",
                                CellIsEmpty("Relationship List", "K5")
                            );
                    },
                    nameof(DiagramExportFormat.Excel)
                )
                .Expect(
                    e =>
                        e.Output.Contains("<td>Included</td>")
                            .Absent("<td>Excluded</td>")
                            .That(
                                "多対多の行の最後のセル（グラフ保存）が空",
                                lines =>
                                    System.Text.RegularExpressions.Regex.IsMatch(
                                        lines[0],
                                        @"<td>N:N</td>(\s*<td>[^<]*</td>){3}\s*<td></td>\s*</tr>"
                                    )
                            ),
                    nameof(DiagramExportFormat.Html)
                ),
        ];

    /// <summary>
    /// <see cref="LogicalRelationshipDiagram"/> の 2 本を本物のリレーションにし、2 本目（BackupParentId → Id）を多対多へ変えて
    /// グラフ保存の対象にしない印を付けた図（多対多のリレーションは列ペアを持たない）
    /// </summary>
    internal static ErDiagram GraphSaveExclusionOnManyToManyDiagram()
    {
        var diagram = LogicalRelationshipDiagram();

        foreach (var relationship in diagram.Relationships)
        {
            relationship.IsLogical = false;
        }

        var manyToMany = diagram.Relationships[1];
        manyToMany.Type = RelationshipType.ManyToMany;
        manyToMany.ColumnPairs = [];
        manyToMany.ExcludeFromGraphSave = true;
        diagram.Entities[1].Columns[2].IsForeignKey = false;
        return diagram;
    }

    /// <summary>HTML の出力で、文字列がこの順に現れる（どれも現れる）</summary>
    private static Func<IReadOnlyList<string>, bool> HtmlTextsInOrder(params string[] texts) =>
        lines =>
        {
            var position = -1;

            foreach (var text in texts)
            {
                position = lines[0].IndexOf(text, position + 1, StringComparison.Ordinal);

                if (position < 0)
                {
                    return false;
                }
            }

            return true;
        };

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
