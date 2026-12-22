using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace QuickER.CodeGen.UI;

/// <summary>名前付きクエリ定義エディタのコードビハインド</summary>
/// <remarks>
/// 画面制御（DataContext 結線・閉じる要求の受け・一覧のエンティティ別グループ化）のみを担い、
/// 操作ロジックは ViewModel に置く。
/// </remarks>
public partial class QueryDefinitionDialog : Window
{
    /// <summary>このダイアログの ViewModel</summary>
    public QueryDefinitionDialogViewModel ViewModel { get; }

    /// <summary>注入された ViewModel を結び付けてダイアログを生成する</summary>
    public QueryDefinitionDialog(QueryDefinitionDialogViewModel viewModel)
    {
        InitializeComponent();

        ViewModel = viewModel;
        ViewModel.CloseAction = result =>
        {
            DialogResult = result;
            Close();
        };

        DataContext = ViewModel;

        // クエリ一覧を表ごとにグループ表示し、表の名前の順に並べる（同じ表の中は一覧の並び）。
        // グループの鍵は表の Id（見出しは表の名前）で、同じ名前の 2 つの表のクエリを 1 つのグループに混ぜない。
        // 並べるのは表示だけで、Queries そのものの並び（OK で書き戻す並び）は変えない。
        // クエリの表を変えると、ライブグループが項目を変えた先のグループへ入れ直し、入れる位置は CustomSort で決まる。
        // 並べ方の鍵（表の順位と一覧の位置）が変わるのは表の変更か Queries の Move だけなので、ライブの並べ替えは使わない
        // （Move は並べ替え中の表示へその場で映る）。
        var view = CollectionViewSource.GetDefaultView(ViewModel.Queries);
        view.GroupDescriptions.Clear();
        view.GroupDescriptions.Add(
            new PropertyGroupDescription(nameof(QueryItemViewModel.EntityId))
        );

        if (view is ListCollectionView liveView)
        {
            liveView.CustomSort = ViewModel.QueryListOrder;
            liveView.IsLiveGrouping = true;
            liveView.LiveGroupingProperties.Add(nameof(QueryItemViewModel.EntityId));
        }

        // エンティティ変更（EntityId 変更）でライブグループが項目を別グループへ移動すると、
        // ListBox の選択が解除され SelectedQuery が null になる（編集中のフォームが消える）。
        // 項目自体は一覧に残っているため、再配置による選択解除を検出して選択を復元する。
        // 単一選択の ListBox はユーザー操作で「選択なし」にはならない。選択が無くなるのは、
        // 「追加」が作成中のクエリを置いて選択を外したときだけなので、作成中のクエリがある間は戻さない
        // （戻すと前のクエリが選ばれ、作成中のクエリが捨てられる）。
        QueryList.SelectionChanged += (_, e) =>
        {
            if (
                QueryList.SelectedItem is null
                && ViewModel.DraftQuery is null
                && e.RemovedItems.Count == 1
                && e.RemovedItems[0] is QueryItemViewModel item
                && ViewModel.Queries.Contains(item)
            )
            {
                // その場で選択を戻す（単一選択の ListBox は SelectionChanged 内の再選択を許容する）
                QueryList.SelectedItem = item;
            }
        };
    }

    /// <summary>型の欄の候補の一覧を開いたとき、一覧の選択を今の文字に合わせる（文字は変えない）</summary>
    /// <remarks>
    /// 手で打ち替えても一覧の選択は前に選んだ候補のまま残るので、そのままでは同じ候補を選び直しても選択が変わらず、
    /// 値にならない。選択を外すと ComboBox が文字を空にするので、文字を戻す。
    /// </remarks>
    private void OnTypeInputDropDownOpened(object sender, EventArgs e)
    {
        if (sender is not ComboBox input)
        {
            return;
        }

        var text = input.Text;
        input.SelectedIndex = input.Items.IndexOf(text);

        if (input.Text != text)
        {
            input.SetCurrentValue(ComboBox.TextProperty, text);
        }
    }

    /// <summary>型の欄の候補の一覧を閉じている間、ホイールを欄に渡さず外側のスクロールへ回す</summary>
    /// <remarks>ComboBox は一覧を閉じていてもホイールで候補を選ぶので、渡すと手で入れた型が画面を送っただけで変わる。</remarks>
    private void OnTypeInputPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (
            sender is not ComboBox { IsDropDownOpen: false } input
            || VisualTreeHelper.GetParent(input) is not UIElement parent
        )
        {
            return;
        }

        e.Handled = true;
        parent.RaiseEvent(
            new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = MouseWheelEvent,
                Source = input,
            }
        );
    }
}
