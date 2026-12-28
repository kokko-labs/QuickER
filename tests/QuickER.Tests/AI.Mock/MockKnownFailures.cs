using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.Mock;

/// <summary>
/// AI モック生成の 3 つの表（保存単位・ダイアログ・出力）と、パスの入口の表の出力フォルダの欄の既知の失敗
/// （<see cref="KnownCaseLedger.Case"/> で作る項目＝行の Id・期待する失敗の理由の断片）。直したら外す
/// </summary>
internal static class MockKnownFailures
{
    /// <summary>モックフォルダの保存単位の表</summary>
    public static readonly IReadOnlyList<KnownEntry> Folder = [];

    /// <summary>パスの入口の表（モックプロジェクトの出力フォルダの欄）</summary>
    public static readonly IReadOnlyList<KnownEntry> Paths = [];

    /// <summary>モック生成のダイアログの表</summary>
    public static readonly IReadOnlyList<KnownEntry> Dialog = [];

    /// <summary>モックフォルダの出力の表</summary>
    public static readonly IReadOnlyList<KnownEntry> Outputs = [];
}
