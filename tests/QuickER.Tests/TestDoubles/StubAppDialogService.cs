using QuickER.Services;
using QuickER.ViewModels;

namespace QuickER.Tests.TestDoubles;

/// <summary>
/// 画面を出さず、一括の置換の一覧への答えを差し込める <see cref="IAppDialogService"/> のテスト用スタブ
/// （ほかのダイアログは取り消しとして答える）
/// </summary>
public sealed class StubAppDialogService : IAppDialogService
{
    /// <summary>一括の置換の一覧を受け取り、確定したか（true なら置換・false なら取り消し）を返す手（既定はそのまま確定）</summary>
    public Func<ReplaceNamesDialogViewModel, bool> OnReplaceNames { get; set; } = _ => true;

    /// <summary>一括の置換の一覧を出した回数</summary>
    public int ReplaceNamesDialogCount { get; private set; }

    /// <inheritdoc />
    public PrintOptions? ShowPrintOptionsDialog(string? defaultTitle) => null;

    /// <inheritdoc />
    public void ShowAboutDialog(AboutInfo info) { }

    /// <inheritdoc />
    public bool ShowReplaceNamesDialog(ReplaceNamesDialogViewModel viewModel)
    {
        ReplaceNamesDialogCount++;

        return OnReplaceNames(viewModel);
    }
}
