using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// 同期の対象にしない表の形の行（Excel 定義書は運び、HTML 定義書は同じ語を書き、DBML・Mermaid は印を落として告知し、C# リバースは [ExcludedFromSync] で運ぶ。src/QuickER.Gui/Services/CLAUDE.md「同期の対象にしない印（Excel 定義書）」）
/// </summary>
internal static partial class FormatShapeRows
{
    private static IEnumerable<ScenarioRow<FormatShape>> SyncExclusionRows() =>
        [
            Shape(
                    "sync-exclusion-carried-by-excel-reported-by-dbml-mermaid",
                    "同期の対象にしない表: Excel 定義書はテーブル一覧の同期の列（4 列目・備考の前）に Excluded と書いて読み戻し、HTML 定義書も同じ語を書き、DBML・Mermaid は印を落として告知し、C# リバースはエンティティクラスの [ExcludedFromSync] で読み戻す（対象の表は Included）"
                )
                .Build(SyncExclusionDiagram)
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Structure table *", 2).Single("SyncExcluded *");
                        // 表はテーブル名の順に並ぶ（Child が 4 行目、Parent が 5 行目）
                        e.Output.Contains("Table List!D4=Included")
                            .Contains("Table List!D5=Excluded")
                            .Contains("Table List!D3=Sync")
                            .Contains("Table List!E3=Memo")
                            .That(
                                "TableDefinitionDocumentLayout.SummarySyncColumn が 4 列目（D 列）で、備考の列の直前",
                                _ =>
                                    TableDefinitionDocumentLayout.SummarySyncColumn == 4
                                    && TableDefinitionDocumentLayout.SummaryMemoColumn
                                        == TableDefinitionDocumentLayout.SummarySyncColumn + 1
                            )
                            .That(
                                "テーブル一覧の見出し行の最後のセルの列が備考の列（TableDefinitionDocumentLayout.SummaryMemoColumn）",
                                LastUsedColumnIs(
                                    "Table List",
                                    TableDefinitionDocumentLayout.SummaryHeaderRow,
                                    TableDefinitionDocumentLayout.SummaryMemoColumn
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
                                "テーブル一覧の見出しは説明・同期・備考の順",
                                HtmlTextsInOrder(
                                    "<th>Description</th>",
                                    "<th>Sync</th>",
                                    "<th>Memo</th>"
                                )
                            ),
                    nameof(DiagramExportFormat.Html)
                )
                .Expect(
                    e => e.Imported.Count("Structure table *", 2).Single("SyncExcluded Parent"),
                    CSharpReverseAdapter.Value
                )
                .Expect(
                    e =>
                    {
                        e.OmissionsInclude.Add(ExportOmissionKind.SyncExclusion);
                        e.Imported.Count("Structure table *", 2).None("SyncExcluded *");
                    },
                    nameof(DiagramExportFormat.Dbml),
                    nameof(DiagramExportFormat.Mermaid)
                ),
        ];

    /// <summary>
    /// <see cref="LogicalRelationshipDiagram"/> の 2 本を本物のリレーションにし、表 Parent だけを同期の対象にしない図
    /// </summary>
    internal static ErDiagram SyncExclusionDiagram()
    {
        var diagram = LogicalRelationshipDiagram();

        foreach (var relationship in diagram.Relationships)
        {
            relationship.IsLogical = false;
        }

        diagram.Entities.Single(e => e.TableName == "Parent").ExcludeFromSync = true;
        return diagram;
    }
}
