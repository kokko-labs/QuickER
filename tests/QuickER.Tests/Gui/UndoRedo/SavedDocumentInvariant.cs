using System.IO;
using QuickER.Documents;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;
using Xunit.Sdk;

namespace QuickER.Tests.Gui.UndoRedo;

/// <summary>今の図を保存したファイルを、開く入口（<see cref="JsonStorageService.TryLoad(string, out DiagramDocument?, out DocumentLoadError, out Exception?)"/>）が受け付ける不変条件</summary>
/// <remarks>
/// <para>
/// 図に無い列を指す列ペアのように、画面の表示が隠す壊れ方は、写しどうしの比較では見えない（操作の後と Redo の後の写しが
/// 同じ壊れ方をしていれば一致する）。保存は成功し、次に開くときに初めて断られて利用者が図を失うので、各段で開けることを確かめる。
/// 操作の往復の表（<see cref="UndoOperationRunner"/>）の各段が当てる。
/// </para>
/// </remarks>
internal static class SavedDocumentInvariant
{
    /// <summary>保存したファイルを開けなければ、断られた理由を添えて赤にする</summary>
    /// <param name="vm">対象の図</param>
    /// <param name="where">失敗の文に添える場所</param>
    public static void Assert(MainViewModel vm, string where)
    {
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, "saved.json");
        File.WriteAllText(path, JsonStorageService.ToJson(vm.ToDocument()));

        if (!JsonStorageService.TryLoad(path, out _, out var error, out var exception))
        {
            throw new XunitException(
                $"{where}: 今の図を保存したファイルを開けない（{error}）: {exception?.Message}"
            );
        }
    }
}
