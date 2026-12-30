using QuickER.Gui.Abstractions;

namespace QuickER.Tests.TestDoubles;

/// <summary>
/// UI を表示せずダイアログ呼び出しを記録する <see cref="IDialogService"/> のテスト用スタブ
/// 確認系の応答を <see cref="ConfirmResult"/> で切り替えることで OK / キャンセル両分岐を検証できる
/// </summary>
public sealed class StubDialogService : IDialogService
{
    /// <summary>Confirm / ConfirmWarning が返す固定応答（既定は true = OK）</summary>
    public bool ConfirmResult { get; set; } = true;

    /// <summary>Confirm に渡されたメッセージの記録</summary>
    public List<string> ConfirmMessages { get; } = new();

    /// <summary>ConfirmWarning に渡されたメッセージの記録</summary>
    public List<string> WarningConfirmMessages { get; } = new();

    /// <summary>ConfirmWarningDetails に渡された (要約, 詳細, タイトル) の記録</summary>
    public List<(
        string Message,
        string Details,
        string Title
    )> WarningConfirmDetailsMessages { get; } = new();

    /// <summary>
    /// <see cref="ShowInformation"/> / <see cref="ShowError"/> / <see cref="ShowErrorDetails"/> の呼び出し直前に実行するフック（既定は無し）。
    /// モーダルを出す時点の呼び出し側の状態を観測するために使う（例: 実行中フラグが解除済みか）
    /// </summary>
    public Action? OnBeforeShow { get; set; }

    /// <summary>ShowInformation に渡されたメッセージの記録</summary>
    public List<string> InformationMessages { get; } = new();

    /// <summary>ShowError に渡されたメッセージの記録</summary>
    public List<string> ErrorMessages { get; } = new();

    /// <summary>ShowInformationDetails に渡された (要約, 詳細, タイトル) の記録</summary>
    public List<(
        string Message,
        string Details,
        string Title
    )> InformationDetailsMessages { get; } = new();

    /// <summary>ShowErrorDetails に渡された (要約, 詳細, タイトル) の記録</summary>
    public List<(string Message, string Details, string Title)> ErrorDetailsMessages { get; } =
        new();

    /// <summary>
    /// <see cref="Confirm"/> の記録の直後・応答を返す前に実行するフック（既定は無し）。
    /// 本物のダイアログが回す入れ子のメッセージループの最中に起きる処理（外部変更の自動再読込など）を模すために使う
    /// </summary>
    public Action? OnConfirm { get; set; }

    /// <summary>メッセージを記録し <see cref="ConfirmResult"/> を返す</summary>
    public bool Confirm(string message, string title)
    {
        ConfirmMessages.Add(message);
        OnConfirm?.Invoke();
        return ConfirmResult;
    }

    /// <summary>
    /// <see cref="ConfirmWarning"/> の記録の直後・応答を返す前に実行するフック（既定は無し）。
    /// 本物のダイアログが回す入れ子のメッセージループの最中に起きる処理（再入）を模すために使う
    /// </summary>
    public Action? OnConfirmWarning { get; set; }

    /// <summary>メッセージを記録し <see cref="ConfirmResult"/> を返す</summary>
    public bool ConfirmWarning(string message, string title)
    {
        WarningConfirmMessages.Add(message);
        OnConfirmWarning?.Invoke();
        return ConfirmResult;
    }

    /// <summary>
    /// <see cref="ConfirmWarningDetails"/> の記録の直後・応答を返す前に実行するフック（既定は無し）。
    /// 本物のダイアログが回す入れ子のメッセージループの最中に起きる処理を模すために使う
    /// </summary>
    public Action? OnConfirmWarningDetails { get; set; }

    /// <summary>(要約, 詳細, タイトル) を記録し <see cref="ConfirmResult"/> を返す</summary>
    public bool ConfirmWarningDetails(string message, string details, string title)
    {
        WarningConfirmDetailsMessages.Add((message, details, title));
        OnConfirmWarningDetails?.Invoke();
        return ConfirmResult;
    }

    /// <summary>情報メッセージを記録する</summary>
    public void ShowInformation(string message, string title)
    {
        OnBeforeShow?.Invoke();
        InformationMessages.Add(message);
    }

    /// <summary>エラーメッセージを記録する</summary>
    public void ShowError(string message, string title)
    {
        OnBeforeShow?.Invoke();
        ErrorMessages.Add(message);
    }

    /// <summary>要約＋詳細の情報表示を (要約, 詳細, タイトル) として記録する</summary>
    public void ShowInformationDetails(string message, string details, string title) =>
        InformationDetailsMessages.Add((message, details, title));

    /// <summary>要約＋詳細のエラー表示を (要約, 詳細, タイトル) として記録する</summary>
    public void ShowErrorDetails(string message, string details, string title)
    {
        OnBeforeShow?.Invoke();
        ErrorDetailsMessages.Add((message, details, title));
    }
}
