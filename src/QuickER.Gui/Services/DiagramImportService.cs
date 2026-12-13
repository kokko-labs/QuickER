using System.IO;
using ClosedXML.Excel;
using QuickER.Gui.Abstractions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Resources;

namespace QuickER.Services;

/// <summary>
/// インポートコマンドの実行サービス（ファイル選択→形式解決→確認→置換／マージ取込→完了通知）
/// </summary>
/// <remarks>
/// <para>
/// MainViewModel.ImportExport から抽出したもので、新しい取込形式の追加・確認規則の変更が
/// VM へ触れずに済む分離点。VM の能力は <see cref="IDiagramTransferHost"/> 経由で借りる。
/// </para>
/// <para>
/// 確認の規則は移設元のとおり: 失うものが無ければ無確認・失うもの（クエリ・未保存編集・
/// 説明/Memo の上書き・壊れクエリ）は内訳を付加し、未保存変更があるときは警告水準
/// （<see cref="DialogServiceExtensions.ConfirmDiscard"/>）で確認する。完了は外部形式の
/// 取込としてモーダルで通知する（CLAUDE.md「完了通知の提示先」節）。
/// </para>
/// </remarks>
internal sealed class DiagramImportService(
    IDiagramTransferHost host,
    IDialogService dialogs,
    IFileDialogService files
)
{
    /// <summary>ファイル選択ダイアログで選択したファイルの形式に応じて ER 図を取り込む（失敗はエラーダイアログで報告する）</summary>
    public void Import()
    {
        var picked = files.PickOpenFile(
            "Mermaid Diagram (*.mmd;*.mermaid)|*.mmd;*.mermaid|DBML Diagram (*.dbml)|*.dbml|Excel Workbook (*.xlsx)|*.xlsx"
        );

        if (picked is null)
        {
            return;
        }

        var format = ResolveFormat(picked.Path, picked.FilterIndex);

        try
        {
            ImportDiagramFile(format, picked.Path);
        }
        catch (Exception ex)
        {
            dialogs.ShowError(
                Strings.Import_Failed + Environment.NewLine + ex.Message,
                Strings.Common_Error
            );
        }
    }

    /// <summary>ファイル拡張子を優先し、無ければフィルター選択から取込形式を判定する</summary>
    internal static DiagramImportFormat ResolveFormat(string path, int filterIndex)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();

        return extension switch
        {
            ".mmd" => DiagramImportFormat.Mermaid,
            ".mermaid" => DiagramImportFormat.Mermaid,
            ".dbml" => DiagramImportFormat.Dbml,
            ".xlsx" => DiagramImportFormat.Excel,
            _ => filterIndex switch
            {
                1 => DiagramImportFormat.Mermaid,
                2 => DiagramImportFormat.Dbml,
                3 => DiagramImportFormat.Excel,
                _ => throw new InvalidOperationException(Strings.Import_FormatUndetermined),
            },
        };
    }

    /// <summary>指定形式のダイアグラムファイルを読み込み、確認のうえ現在の図を置換する</summary>
    internal void ImportDiagramFile(DiagramImportFormat format, string path)
    {
        // Excel 定義書は再取込のマージ（Guid 引継＝クエリ定義・手配置レイアウトの温存）に対応する。
        // Mermaid / DBML は方言情報を持たず定義書用途でもないため、丸ごと置換（クエリ消滅・全体整列）。
        if (format == DiagramImportFormat.Excel)
        {
            using var workbook = new XLWorkbook(path);
            ImportExcelMerging(
                TableDefinitionDocumentImporter.Load(workbook, host.BuildModel().TargetDbms),
                TableDefinitionDocumentImporter.ReadTargetDbms(workbook),
                Strings.Format_DefinitionDocument
            );
            return;
        }

        // 丸ごと置換でも対象 DBMS は現在の図のまま（取込の名前はその上限で付ける）
        var targetDbms = host.BuildModel().TargetDbms;
        var diagram = format switch
        {
            DiagramImportFormat.Mermaid => MermaidImporter.Load(path, targetDbms),
            DiagramImportFormat.Dbml => DbmlImporter.Load(path, targetDbms),
            _ => throw new InvalidOperationException(Strings.Import_FormatUndetermined),
        };

        var displayName = format switch
        {
            DiagramImportFormat.Mermaid => Strings.Format_Mermaid,
            DiagramImportFormat.Dbml => Strings.Format_Dbml,
            _ => Strings.Format_File,
        };

        var revision = host.DiagramRevision;

        if (!ConfirmDiagramReplacement(string.Format(Strings.Import_ReplaceConfirm, displayName)))
        {
            return;
        }

        if (AbandonIfChangedDuringConfirm(revision, displayName))
        {
            return;
        }

        host.ReplaceWholesale(diagram.Entities, diagram.Relationships);
        dialogs.ShowInformation(
            string.Format(Strings.Import_Completed, displayName),
            Strings.Common_Complete
        );
    }

    /// <summary>Excel 定義書から復元した図を現在の図へマージした結果</summary>
    /// <remarks>
    /// <para>
    /// 一致エンティティの Memo は取込値を正とし（<c>preserveExistingMemo: false</c>）、論理の制約の印とグラフ保存の対象にしない印も
    /// 取込の印を採る（定義書は図だけの印を運ぶ＝<c>importCarriesDiagramOnlyFlags: true</c>）。
    /// テーブルの同期の対象にしない印も、テーブル一覧の同期の列から取込の印を採る（<c>importCarriesSyncExclusion: true</c>）。
    /// </para>
    /// <para>
    /// 続けて、定義書が運べない計算列の指定と一意制約の順序・名前と主キーの順序を現在の図から引き継ぐ（<see cref="TableDefinitionMergePostProcessor"/>）。
    /// 置換の確認（構造の同一判定）より前に行うので、書き出して読み戻しただけの定義書で確認を出さない。
    /// </para>
    /// <para>
    /// 製品のマージ取込と、形式の往復のエンジンの Excel のマージ（テストのアダプタ）が同じこの関数を通す（写しを置くと、引数を変えた製品の誤りをエンジンが見ない）。
    /// </para>
    /// </remarks>
    /// <param name="current">現在の図</param>
    /// <param name="imported">定義書から復元した図</param>
    internal static DiagramMergeResult MergeTableDefinition(ErDiagram current, ErDiagram imported)
    {
        var merged = DiagramMergeReconciler.Reconcile(
            current,
            imported.Entities,
            imported.Relationships,
            preserveExistingMemo: false,
            importCarriesDiagramOnlyFlags: true,
            importCarriesSyncExclusion: true
        );
        TableDefinitionMergePostProcessor.Apply(current, merged.Entities);

        return merged;
    }

    /// <summary>Excel 定義書をマージ取込する（Guid 引継でクエリ定義・レイアウトを温存する）</summary>
    /// <remarks>
    /// 取込結果の Id を現在図へ寄せ、生存クエリ・レイアウト引継をホストのマージ置換
    /// （<see cref="IDiagramTransferHost.ReplaceMerged"/>）に委ねる。Excel 定義書は Memo を保持するため、
    /// 一致エンティティの Memo は取込値を正とする（<c>preserveExistingMemo: false</c>）。
    /// 定義書が運ばない計算列の指定と一意制約の順序・名前と主キーの順序は現在図から引き継ぐ（<see cref="TableDefinitionMergePostProcessor"/>）。
    /// 壊れクエリがあれば確認メッセージへ削除対象名を付加する。
    /// </remarks>
    /// <param name="diagram">定義書から復元した図</param>
    /// <param name="declaredTargetDbms">
    /// 定義書が宣言している対象 DBMS（<see cref="TableDefinitionDocumentImporter.ReadTargetDbms"/>）。
    /// 宣言が無いときは null で、現在の図の方言を保つ（既定の方言へ黙って切り替えない）
    /// </param>
    /// <param name="displayName">確認・完了の文言に使う形式名</param>
    private void ImportExcelMerging(
        ErDiagram diagram,
        string? declaredTargetDbms,
        string displayName
    )
    {
        var revision = host.DiagramRevision;
        var current = host.BuildModel();
        var merged = MergeTableDefinition(current, diagram);

        if (
            !ConfirmMergedReplacement(
                current,
                merged,
                string.Format(Strings.Import_ReplaceConfirm, displayName)
            )
        )
        {
            return;
        }

        if (AbandonIfChangedDuringConfirm(revision, displayName))
        {
            return;
        }

        // Excel 定義書は対象 DBMS を保持しているため方言も復元する（マージ置換内で採用）。
        // 宣言の無い定義書は方言が分からないので現在の図の方言を保つ。
        // 生存クエリのみを引き継ぐ（壊れクエリは確認のうえ削除済み）。
        var mergedDiagram = new ErDiagram
        {
            Entities = merged.Entities.ToList(),
            Relationships = merged.Relationships.ToList(),
            TargetDbms = declaredTargetDbms ?? current.TargetDbms,
            Queries = merged.SurvivingQueries.ToList(),
        };
        host.ReplaceMerged(mergedDiagram);

        dialogs.ShowInformation(
            string.Format(Strings.Import_Completed, displayName),
            Strings.Common_Complete
        );
    }

    /// <summary>確認の間に図が変わっていたら取込を取りやめ、その旨をダイアログで知らせる</summary>
    /// <remarks>
    /// 確認の入れ子のメッセージループの中で外部変更の自動再読込や AI のツールの編集が走ると、確認の前の図から作った
    /// マージ結果（または確認した内容）が今の図と食い違う。そのまま置き換えると、その間の変更を黙って捨てる
    /// （自動再読込の後なら、次の上書き保存が外部の変更を消す）ので、何もせずに取りやめる
    /// </remarks>
    /// <param name="revision">確認の前に読んだ図の世代</param>
    /// <param name="displayName">取込の形式名（知らせの文言に使う）</param>
    /// <returns>取りやめた場合 true</returns>
    private bool AbandonIfChangedDuringConfirm(long revision, string displayName)
    {
        if (host.DiagramRevision == revision)
        {
            return false;
        }

        dialogs.ShowInformation(
            string.Format(Strings.Import_DiagramChangedDuringConfirm, displayName),
            Strings.Common_Confirm
        );

        return true;
    }

    /// <summary>置換で失うものがある場合のみ確認ダイアログを表示する（Mermaid / DBML の丸ごと置換用）</summary>
    /// <remarks>
    /// 確認なしで続行するのは失うものが無い（<see cref="IDiagramTransferHost.HasNothingToLose"/>）ときだけ。
    /// 丸ごと置換は取り込んだ図を新しい Id で全体自動整列するため、構造が同じ図を取り込み直しても
    /// 手配置のレイアウト・色・Memo（Mermaid は説明も）と Undo 履歴を必ず失う。構造署名
    /// （<see cref="DiagramReplacementCheck.HasSameStructure"/>）の一致で確認を省けるのは、レイアウトを
    /// 引き継ぐマージ取込（<see cref="ConfirmMergedReplacement"/>）だけである。
    /// クエリがある場合は削除件数を確認メッセージへ付加する（マージ取込の壊れクエリ列挙と同じ流儀）。
    /// </remarks>
    /// <returns>置換を続行してよい場合 true</returns>
    private bool ConfirmDiagramReplacement(string message)
    {
        if (host.HasNothingToLose)
        {
            return true;
        }

        // Mermaid / DBML はクエリ定義を持たないため、置換すると現在のクエリはすべて失われる
        var fullMessage =
            host.QueryCount > 0
                ? message
                    + Environment.NewLine
                    + Environment.NewLine
                    + string.Format(Strings.Import_QueriesRemovedWarning, host.QueryCount)
                : message;

        // 未保存変更があるときは置換で編集内容が失われるため警告水準（Warning）で確認する
        return dialogs.ConfirmDiscard(host.IsDirty, fullMessage, Strings.Common_Confirm);
    }

    /// <summary>マージ取込用の置換確認（構造同一かつ失うものが無ければ無確認・失うものは内訳を付加する）</summary>
    /// <remarks>
    /// マージ取込はクエリ・レイアウトを温存するため、構造が同一なら「クエリ・レイアウトは失われない」。
    /// 確認を省く条件は DB 取込・C# コードの取込と共有の <see cref="DiagramReplacementCheck.CanSkipConfirmation"/>
    /// （構造署名は説明・Memo を含まないため、説明・Memo の上書き件数も見る）。
    /// </remarks>
    /// <param name="current">現在の図（呼び出し側が組み立てたもの）</param>
    /// <param name="merged">マージ結果</param>
    /// <param name="message">確認の本文</param>
    /// <returns>置換を続行してよい場合 true</returns>
    private bool ConfirmMergedReplacement(
        ErDiagram current,
        DiagramMergeResult merged,
        string message
    )
    {
        if (
            DiagramReplacementCheck.CanSkipConfirmation(
                host.HasNothingToLose,
                current,
                merged,
                merged.Relationships
            )
        )
        {
            return true;
        }

        // 失うものがあれば内訳（削除対象のクエリ名・上書き件数）を確認メッセージへ付加する（キャンセルで取込中止）
        var fullMessage = ReplacementLossMessage.Build(
            message,
            merged.BrokenQueries.Select(query => query.Name).ToList(),
            merged.DescriptionOverwriteCount,
            new ReplacementLossTexts(
                Strings.Import_BrokenQueriesWarning,
                Strings.Import_DescriptionOverwriteWarning,
                Strings.Common_MoreItems
            )
        );

        // 未保存変更があるときは置換で編集内容が失われるため警告水準（Warning）で確認する
        return dialogs.ConfirmDiscard(host.IsDirty, fullMessage, Strings.Common_Confirm);
    }
}
