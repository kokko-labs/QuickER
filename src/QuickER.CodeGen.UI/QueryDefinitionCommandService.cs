using QuickER.CodeGen.UI.Resources;
using QuickER.Extensibility;
using QuickER.Gui.Abstractions;

namespace QuickER.CodeGen.UI;

/// <summary>
/// 名前付きクエリ定義エディタを開き、確定結果で現在の図のクエリを置き換えるコマンドサービス
/// </summary>
/// <remarks>
/// <para>
/// 編集はダイアログ側の複製に対して行われ、OK 確定時のみ結果が返る（キャンセルは無影響）。
/// 置換後の自動保存は <see cref="IErDiagramHost.ReplaceQueries"/> のホスト実装が担う。
/// </para>
/// <para>
/// 確定の結果は、図に保存する形（<see cref="IErDiagramHost.QueriesSavedForm"/>）で開く前のクエリと同じなら当てない
/// （<see cref="IErDiagramHost.ReplaceQueries"/> は呼ばれるたびに図を未保存にするので、何も変えない OK で未保存にしない）。
/// 変えた結果は、開いている間に図が変わっていれば（ダイアログの入れ子のメッセージループの中で走った外部変更の自動再読込・
/// 内蔵チャットのツールの編集など）当てずに取りやめて知らせる。開く前の図から作った一覧で、変わった後の図のクエリを
/// 置き換えないため。同じ判定は取込の入口にもある（<see cref="CodeReverseCommandService"/>）。
/// </para>
/// </remarks>
public sealed class QueryDefinitionCommandService
{
    /// <summary>ER 図の取得・クエリ差し替えを提供するホスト契約</summary>
    private readonly IErDiagramHost _host;

    /// <summary>名前付きクエリ定義エディタの提示シーム</summary>
    private readonly IQueryDefinitionDialogPresenter _presenter;

    /// <summary>取りやめの知らせの表示先</summary>
    private readonly IDialogService _dialogs;

    /// <summary>依存を注入して生成する</summary>
    public QueryDefinitionCommandService(
        IErDiagramHost host,
        IQueryDefinitionDialogPresenter presenter,
        IDialogService dialogs
    )
    {
        _host = host;
        _presenter = presenter;
        _dialogs = dialogs;
    }

    /// <summary>名前付きクエリ定義エディタを開き、確定結果で現在の図のクエリを置き換える（ツールバーボタンから実行）</summary>
    public void Run()
    {
        // 世代は図を読む直前に控え、開く前のクエリは値（保存する形）で控える。
        // 図のクエリの定義はホストの図と同じインスタンスで、開いている間に列の名前の変更の追従がその場で書き換えうる
        var revision = _host.DiagramRevision;
        var diagram = _host.GetDiagram();
        var before = _host.QueriesSavedForm(diagram.Queries);

        // 図の方言の型カタログ（列で型付けした行を「なし」へ戻したとき、列の型を中立の型トークンへ変換するのに使う）
        var typeCatalog = _host.Providers.TryGet(diagram.TargetDbms, out var provider)
            ? provider.TypeCatalog
            : null;
        var result = _presenter.Show(diagram, typeCatalog);

        if (result is null)
        {
            return;
        }

        // 何も変えない OK は、開いている間に図が変わっていても黙って何もしない（捨てる編集が無く、今の図がそのまま残る）
        if (string.Equals(_host.QueriesSavedForm(result), before, StringComparison.Ordinal))
        {
            return;
        }

        if (_host.DiagramRevision != revision)
        {
            _dialogs.ShowInformation(
                Strings.QueryDialog_DiagramChangedWhileOpen,
                Strings.Common_Confirm
            );

            return;
        }

        _host.ReplaceQueries(result);
    }
}
