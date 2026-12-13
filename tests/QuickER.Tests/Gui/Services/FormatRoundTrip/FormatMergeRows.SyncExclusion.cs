using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// 同期の対象にしない表の印のマージの行（DB 取込と C# リバースは現在の図の印を保ち、Excel 定義書は取込の印を採る。
/// src/QuickER.Provider/CLAUDE.md「論理の制約と差分」）
/// </summary>
internal static partial class FormatMergeRows
{
    private static IEnumerable<ScenarioRow<FormatMerge>> SyncExclusionMergeRows() =>
        [
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-sync-exclusion-flag-kept-on-same-table",
                    "印を運ばない取込（DB 取込）が同じ表を持ち帰ると、Id を引き継いだその表に現在の図の同期の対象にしない印を付ける（構造の指紋は現在の図と同じ）"
                )
                .Current(() => SyncDiagram(excluded: true))
                .Imported(() => SyncDiagram(excluded: false))
                .Expect(e =>
                {
                    e.Merged.Count("SyncExcluded *", 1)
                        .Single("SyncExcluded Parent")
                        .Single("Id table Parent = current:Parent");
                    e.That.Add(("構造の指紋が現在の図と同じ", SameSignature));
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-sync-exclusion-flag-not-added-to-unflagged-table",
                    "現在の図で印の無い表には、印を運ばない取込でも印を付けない"
                )
                .Current(() => SyncDiagram(excluded: false))
                .Imported(() => SyncDiagram(excluded: false))
                .Expect(e => e.Merged.None("SyncExcluded *")),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-diagram-only-flags-import-keeps-sync-exclusion",
                    "論理の印とグラフ保存の印を運ぶ取込でも、同期の対象にしない印を運ばない取込（C# リバース）は現在の図の印を保つ（2 つの引数は別々に効く）"
                )
                .Current(() => SyncDiagram(excluded: true))
                .Imported(() => SyncDiagram(excluded: false))
                .ImportCarriesDiagramOnlyFlags()
                .Expect(e => e.Merged.Single("SyncExcluded Parent")),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-sync-exclusion-flag-from-carrying-import-replaces-current",
                    "同期の対象にしない印を運ぶ取込（Excel 定義書）は取込の印を採り、現在の図の印を保たない（構造の指紋は印の違いだけでも数える）"
                )
                .Current(() => SyncDiagram(excluded: true))
                .Imported(() => SyncDiagram(excluded: false))
                .ImportCarriesSyncExclusion()
                .Expect(e =>
                {
                    e.Merged.None("SyncExcluded *");
                    e.That.Add(
                        (
                            "構造の指紋が現在の図と違う",
                            (current, outcome) => !SameSignature(current, outcome)
                        )
                    );
                }),
            // 製品の Excel のマージ取込（DiagramImportService.MergeTableDefinition）が同期の対象にしない印を運ぶ取込として Reconcile を呼び、
            // 定義書がテーブル一覧の同期の列（Excluded）で印を運ぶこと
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-sync-exclusion-carried-by-workbook-is-kept",
                    "Excel のマージ取込: 同期の対象にしない表を持つ図を書き出した定義書を取り込み直すと、印がそのまま残る"
                )
                .Current(() => SyncDiagram(excluded: true))
                .Imported(() => SyncDiagram(excluded: true))
                .Expect(e => e.Merged.Count("SyncExcluded *", 1).Single("SyncExcluded Parent")),
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-sync-exclusion-cleared-in-workbook-replaces-current",
                    "Excel のマージ取込: Excluded を消した定義書を取り込むと、現在の図の印を保たずに取込の印を採る"
                )
                .Current(() => SyncDiagram(excluded: true))
                .Imported(() => SyncDiagram(excluded: false))
                .Expect(e => e.Merged.None("SyncExcluded *")),
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-sync-exclusion-set-in-workbook-is-taken",
                    "Excel のマージ取込: 現在の図で印の無い表に Excluded を書いた定義書を取り込むと、取込の印を採る"
                )
                .Current(() => SyncDiagram(excluded: false))
                .Imported(() => SyncDiagram(excluded: true))
                .Expect(e => e.Merged.Single("SyncExcluded Parent")),
            // 製品の C# リバース（CodeReverseCommandService）が同期の対象にしない印を運ばない取込として Reconcile を呼ぶこと
            Merge(
                    FormatMergePath.CSharpReverse,
                    "merge-csharp-sync-exclusion-flag-kept-from-current",
                    "C# リバースのマージ取込: 生成コードは同期の対象にしない印を刻まないので、取り込んでも現在の図の印を保つ"
                )
                .Current(() => SyncDiagram(excluded: true))
                .Imported(() => SyncDiagram(excluded: true))
                .Expect(e => e.Merged.Count("SyncExcluded *", 1).Single("SyncExcluded Parent")),
        ];

    /// <summary>表 Parent と Child の図（<see cref="FormatShapeRows.SyncExclusionDiagram"/>）。Parent に <paramref name="excluded"/> の同期の対象にしない印を付ける</summary>
    /// <param name="excluded">Parent を同期の対象にしないか</param>
    private static ErDiagram SyncDiagram(bool excluded)
    {
        var diagram = FormatShapeRows.SyncExclusionDiagram();
        diagram.Entities.Single(e => e.TableName == "Parent").ExcludeFromSync = excluded;

        return diagram;
    }
}
