using System.Windows;

namespace QuickER.Db.UI;

/// <summary>DB スキーマ同期ダイアログのコードビハインド</summary>
public partial class SchemaSyncDialog : Window
{
    /// <summary>このダイアログの ViewModel</summary>
    public SchemaSyncDialogViewModel ViewModel { get; }

    /// <summary>ダイアログを生成し、表示時に差分を自動取得する</summary>
    public SchemaSyncDialog(SchemaSyncDialogViewModel vm)
    {
        InitializeComponent();
        ViewModel = vm;
        var confirmed = false;
        ViewModel.CloseAction = result =>
        {
            confirmed = true;
            DialogResult = result;
            Close();
        };

        DataContext = ViewModel;

        // × ボタン・Esc・Alt+F4 でも、閉じるボタンと同じ条件で止める（ViewModel から閉じるときは確かめ終わっているので、2 度聞かない）
        Closing += (_, e) => e.Cancel = !confirmed && !ViewModel.ConfirmClose();

        // 表示完了時点で DB との差分を取得し、初期表示に反映する
        Loaded += async (_, _) => await ViewModel.RefreshCommand.ExecuteAsync(null);
    }
}
