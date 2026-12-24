using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QuickER.ViewModels;

namespace QuickER;

/// <summary>左右のパネルの幅と、テーブルとリレーションの一覧の選択・キーを担う partial</summary>
/// <remarks>
/// <para>
/// 一覧の選択は ViewModel へ束縛しない。図 → 一覧は <see cref="MirrorSelectionToList"/> が映すだけで、
/// 一覧 → 図は利用者が行を選んだときだけ <see cref="ChooseListItem"/> を呼ぶ。
/// 双方向に結ぶと、絞り込みや並び替えで行が動いたときの null が図の選択を外す。
/// </para>
/// </remarks>
public partial class MainWindow
{
    /// <summary>図の選択を一覧へ映している途中か（利用者が行を選んだのではない）</summary>
    private bool _isMirroringSelectionToList;

    /// <summary>左右のパネルの幅を復元し、図の選択を一覧へ映す購読を張る</summary>
    private void InitializeDiagramList()
    {
        // 列を畳む束縛（IsExpanded）はこの後に当たる。畳んだ起動では、ここで書いた幅が退避され、開いたときに戻る
        ToolboxColumnDefinition.Width = new GridLength(_viewModel.ToolboxWidth);
        PropertyPanelColumnDefinition.Width = new GridLength(_viewModel.PropertyPanelWidth);

        _viewModel.PropertyChanged += OnDiagramSelectionChanged;
        _viewModel.DiagramListRefreshed += (_, _) => MirrorSelectionToList();
        _viewModel.ScrollToRelationshipRequested += (_, relationship) =>
            RequestCenterOn(() => new Point(relationship.LabelX, relationship.LabelY));
        MirrorSelectionToList();
    }

    /// <summary>境界のドラッグ（と矢印キー）で変わった左のパネルの幅を、次の起動へ残す</summary>
    /// <remarks>畳むときはパネルを隠すだけで大きさは変わらないので、幅 0 は残らない。</remarks>
    private void ToolboxPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged && _viewModel.IsToolboxVisible)
        {
            _viewModel.ToolboxWidth = e.NewSize.Width;
        }
    }

    /// <summary>境界のドラッグ（と矢印キー）で変わった右のプロパティパネルの幅を、次の起動へ残す</summary>
    /// <remarks>畳んだ幅 0 を残さない理由は <see cref="ToolboxPanel_SizeChanged"/> と同じ。</remarks>
    private void PropertyPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged && _viewModel.IsPropertyPanelVisible)
        {
            _viewModel.PropertyPanelWidth = e.NewSize.Width;
        }
    }

    /// <summary>図の選択が変わったら、一覧へ映す</summary>
    private void OnDiagramSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName
            is nameof(MainViewModel.SelectedEntity)
                or nameof(MainViewModel.SelectedRelationship)
        )
        {
            MirrorSelectionToList();
        }
    }

    /// <summary>開いているタブの一覧（ツールのタブなら null）</summary>
    private ListBox? CurrentDiagramList =>
        _viewModel.ToolboxTab switch
        {
            ToolboxTab.Tables => TableListBox,
            ToolboxTab.Relationships => RelationshipListBox,
            _ => null,
        };

    /// <summary>図の主選択を一覧の行へ映し、選ばれた行が変わったら見える所まで送る</summary>
    /// <remarks>絞り込みで行が出ていないときは、どの行も選ばれていない形にする（図の選択は変えない）。</remarks>
    private void MirrorSelectionToList()
    {
        if (CurrentDiagramList is not { } list)
        {
            return;
        }

        object? item = ReferenceEquals(list, TableListBox)
            ? _viewModel.TableListItems.FirstOrDefault(entity =>
                ReferenceEquals(entity, _viewModel.SelectedEntity)
            )
            : _viewModel.RelationshipListItems.FirstOrDefault(row =>
                ReferenceEquals(row.Relationship, _viewModel.SelectedRelationship)
            );

        if (ReferenceEquals(list.SelectedItem, item))
        {
            return;
        }

        _isMirroringSelectionToList = true;

        try
        {
            list.SelectedItem = item;
        }
        finally
        {
            _isMirroringSelectionToList = false;
        }

        if (item is not null)
        {
            list.ScrollIntoView(item);
        }
    }

    /// <summary>一覧の行を図で選び、その場所を画面の中央へ据える</summary>
    /// <param name="item">一覧の行（<see cref="EntityViewModel"/> か <see cref="RelationshipListItem"/>）</param>
    private void ChooseListItem(object? item)
    {
        switch (item)
        {
            case EntityViewModel entity:
                _viewModel.ChooseTableFromList(entity);
                break;
            case RelationshipListItem row:
                _viewModel.ChooseRelationshipFromList(row.Relationship);
                break;
        }
    }

    /// <summary>行を選び、キーボードのフォーカスをその行へ移す</summary>
    private void ChooseAndFocusListItem(ListBox list, object item)
    {
        ChooseListItem(item);
        list.ScrollIntoView(item);
        list.UpdateLayout();
        (list.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem)?.Focus();
    }

    /// <summary>キーボードで行を移ったら、その行を図で選ぶ</summary>
    /// <remarks>
    /// 行が一覧から消えただけの通知（選ばれた行が無い）では何もしない。図の選択は、絞り込みでは変えない。
    /// </remarks>
    private void DiagramList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isMirroringSelectionToList && e.AddedItems.Count > 0)
        {
            ChooseListItem(e.AddedItems[0]);
        }
    }

    /// <summary>行のクリックで、その行を図で選ぶ（選択中の行をもう一度押したときも、視点を戻す）</summary>
    /// <remarks>
    /// 行の選択を <see cref="ListBox"/> の既定に任せない。フォーカスが移ると入力中のプロパティが確定し、改名なら
    /// クリックの途中で一覧が並び替わるので、押した行を先に控え、フォーカスを移してから選ぶ。
    /// </remarks>
    private void DiagramList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (
            sender is not ListBox list
            || e.OriginalSource is not DependencyObject source
            || ItemsControl.ContainerFromElement(list, source)
                is not ListBoxItem { DataContext: { } item }
        )
        {
            return;
        }

        e.Handled = true;
        list.Focus();
        ChooseAndFocusListItem(list, item);
    }

    /// <summary>一覧の行の上のキー。Enter は視点を戻し、Delete は何もしない</summary>
    /// <remarks>
    /// Delete を止めないと、窓のショートカットが一覧の上でも働き、選んだテーブルを図から消す。
    /// 図の全部を選ぶ Ctrl+A は、1 行だけを選ぶ <see cref="ListBox"/> が自分で受け止めるので、窓へ届かない。
    /// </remarks>
    private void DiagramList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not ListBox list)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            ChooseListItem((e.OriginalSource as ListBoxItem)?.DataContext ?? list.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            e.Handled = true;
        }
    }

    /// <summary>絞り込みの欄のキー。↓ は一覧へ移り、Esc は文字があれば消す（空なら窓のショートカットへ渡す）</summary>
    private void DiagramListFilter_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _viewModel.DiagramListFilter.Length > 0)
        {
            _viewModel.DiagramListFilter = string.Empty;
            e.Handled = true;
        }
        else if (e.Key == Key.Down && CurrentDiagramList is { Items.Count: > 0 } list)
        {
            ChooseAndFocusListItem(list, list.SelectedItem ?? list.Items[0]);
            e.Handled = true;
        }
    }

    /// <summary>絞り込みの文字を消す</summary>
    private void DiagramListClearFilter_Click(object sender, RoutedEventArgs e) =>
        _viewModel.DiagramListFilter = string.Empty;
}
