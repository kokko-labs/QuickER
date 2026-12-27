using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QuickER.ViewModels;

namespace QuickER.Views;

/// <summary>一括の置換の一覧（変更前後の名前とチェック）を確かめて確定するモーダルダイアログ</summary>
/// <remarks>名前を当てるのは呼び出し側（<see cref="MainViewModel"/>）で、このダイアログは選択だけを決める。</remarks>
public partial class ReplaceNamesDialog : Window
{
    /// <summary>一覧の左右の枠と余白に取られる幅</summary>
    private const double RowsChromeWidth = 14;

    /// <summary>一覧の、幅を変えない列（チェックと種類）の数</summary>
    private const int FixedColumnCount = 2;

    /// <summary>残りの幅を分け合う列の、XAML に書いた幅（分け合う比率）</summary>
    private readonly double[] _columnRatios;

    /// <summary>一覧を受け取ってダイアログを初期化する</summary>
    /// <param name="viewModel">一覧</param>
    public ReplaceNamesDialog(ReplaceNamesDialogViewModel viewModel)
    {
        InitializeComponent();

        DataContext = viewModel;
        _columnRatios = RowsView
            .Columns.Skip(FixedColumnCount)
            .Select(column => column.Width)
            .ToArray();
    }

    /// <summary>一覧の列の定義</summary>
    private GridView RowsView => (GridView)RowsListView.View;

    /// <summary>一覧の幅が変わったら、固定の列を除いた残りの幅を比率で分ける</summary>
    /// <remarks>
    /// 列が一覧の幅からはみ出すと、置けない理由を書く最後の列が横スクロールの先に隠れる。
    /// 縦のスクロールバーの幅は、出ていないときも空けておく。
    /// </remarks>
    private void OnRowsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var columns = RowsView.Columns;
        var shared =
            e.NewSize.Width
            - RowsChromeWidth
            - SystemParameters.VerticalScrollBarWidth
            - columns.Take(FixedColumnCount).Sum(column => column.Width);

        for (var i = 0; i < _columnRatios.Length; i++)
        {
            columns[FixedColumnCount + i].Width = Math.Max(
                0,
                shared * _columnRatios[i] / _columnRatios.Sum()
            );
        }
    }

    /// <summary>置換ボタンの押下で、選んだ行を確定して閉じる</summary>
    private void OnReplaceClick(object sender, RoutedEventArgs e) => DialogResult = true;

    /// <summary>Space で、選択中の行のチェックを切り替える（選べない行は変えない）</summary>
    /// <remarks>チェックボックスにフォーカスがあるときは、そのまま標準の動作に任せる。</remarks>
    private void OnRowsPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (
            e.Key != Key.Space
            || e.OriginalSource is CheckBox
            || RowsListView.SelectedItems.Count == 0
        )
        {
            return;
        }

        ((ReplaceNamesDialogViewModel)DataContext).Toggle([
            .. RowsListView.SelectedItems.Cast<ReplaceNamesRowViewModel>(),
        ]);
        e.Handled = true;
    }
}
