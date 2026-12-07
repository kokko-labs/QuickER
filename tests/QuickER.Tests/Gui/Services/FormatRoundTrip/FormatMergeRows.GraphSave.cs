using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// グラフ保存の対象にしない印のマージの行（DB 取込は現在の図の印を保ち、Excel 定義書は取込の印を採る。C# リバースの行は FormatMergeRows.CSharpReverseFlags.cs。src/QuickER.Provider/CLAUDE.md「論理の制約と差分」）
/// </summary>
internal static partial class FormatMergeRows
{
    private static IEnumerable<ScenarioRow<FormatMerge>> ReconcileGraphSaveRows() =>
        [
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-graph-save-flag-kept-on-same-pair",
                    "取込が同じリレーションを持ち帰ると、Id を引き継いだそのリレーションに現在の図のグラフ保存の対象にしない印を付ける（構造の指紋は現在の図と同じ）"
                )
                .Current(() => GraphSaveParentChild(excluded: true))
                .Imported(() => GraphSaveParentChild(excluded: false))
                .Expect(e =>
                {
                    e.Merged.Count("Relationship *", 1)
                        .Single("GraphSaveExcluded relationship Parent->Child#0")
                        .Single("Id relationship Parent->Child#0 = current:Parent->Child#0");
                    e.That.Add(("構造の指紋が現在の図と同じ", SameSignature));
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-graph-save-flag-kept-on-logical-relationship-added-back",
                    "取込に無い論理のリレーションを足し戻すと、足した複製もグラフ保存の対象にしない印を持つ"
                )
                .Current(() => GraphSaveParentChild(excluded: true, logical: true))
                .Imported(() => LogicalParentChild(withRelationship: false, logical: false))
                .Expect(e =>
                {
                    e.Merged.Count("Relationship *", 1)
                        .Single("Logical relationship Parent->Child#0")
                        .Single("GraphSaveExcluded relationship Parent->Child#0");
                    e.That.Add(("構造の指紋が現在の図と同じ", SameSignature));
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-graph-save-flag-not-added-to-unflagged-relationship",
                    "現在の図で印の無いリレーションには、印を運ばない取込でも印を付けない"
                )
                .Current(() => GraphSaveParentChild(excluded: false))
                .Imported(() => GraphSaveParentChild(excluded: false))
                .Expect(e =>
                    e.Merged.Count("Relationship *", 1).None("GraphSaveExcluded relationship *")
                ),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-graph-save-flag-from-carrying-import-replaces-current",
                    "図だけの印を運ぶ取込（Excel 定義書）はグラフ保存の対象にしない印も取込の印を採り、現在の図の印を保たない（構造の指紋は印の違いだけでも数える）"
                )
                .Current(() => GraphSaveParentChild(excluded: true))
                .Imported(() => GraphSaveParentChild(excluded: false))
                .ImportCarriesDiagramOnlyFlags()
                .Expect(e =>
                {
                    e.Merged.Count("Relationship *", 1).None("GraphSaveExcluded relationship *");
                    e.That.Add(
                        (
                            "構造の指紋が現在の図と違う",
                            (current, outcome) => !SameSignature(current, outcome)
                        )
                    );
                }),
            // 製品の Excel のマージ取込（DiagramImportService.MergeTableDefinition）が図だけの印を運ぶ取込として Reconcile を呼び、
            // 定義書がリレーション一覧のグラフ保存の列（Excluded）で印を運ぶこと
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-graph-save-flag-carried-by-workbook-is-kept",
                    "Excel のマージ取込: グラフ保存の対象にしないリレーションを持つ図を書き出した定義書を取り込み直すと、印がそのまま残る"
                )
                .Current(() => GraphSaveParentChild(excluded: true))
                .Imported(() => GraphSaveParentChild(excluded: true))
                .Expect(e =>
                    e.Merged.Count("Relationship *", 1)
                        .Single("GraphSaveExcluded relationship Parent->Child#0")
                ),
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-graph-save-flag-cleared-in-workbook-replaces-current",
                    "Excel のマージ取込: Excluded を消した定義書を取り込むと、現在の図の印を保たずに取込の印を採る"
                )
                .Current(() => GraphSaveParentChild(excluded: true))
                .Imported(() => GraphSaveParentChild(excluded: false))
                .Expect(e =>
                    e.Merged.Count("Relationship *", 1).None("GraphSaveExcluded relationship *")
                ),
        ];

    /// <summary>
    /// 表 Parent（Id）と Child（ParentId）と ParentId → Id のリレーション（<see cref="LogicalParentChild"/> の図）。
    /// リレーションに <paramref name="excluded"/> のグラフ保存の対象にしない印を付ける
    /// </summary>
    /// <param name="excluded">グラフ保存の対象にしないか</param>
    /// <param name="logical">リレーションを論理にするか</param>
    private static ErDiagram GraphSaveParentChild(bool excluded, bool logical = false)
    {
        var diagram = LogicalParentChild(withRelationship: true, logical: logical);
        diagram.Relationships[0].ExcludeFromGraphSave = excluded;

        return diagram;
    }
}
