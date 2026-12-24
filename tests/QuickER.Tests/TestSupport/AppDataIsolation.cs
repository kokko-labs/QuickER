using System.IO;
using System.Runtime.CompilerServices;
using QuickER.Platform;

namespace QuickER.Tests.TestSupport;

/// <summary>テストのプロセスの保存先（<see cref="AppDataPaths.LocalRoot"/>）を、作れない場所へ差し替える</summary>
/// <remarks>
/// <para>
/// 保存先を渡し忘れたテストも、この PC の QuickER の自動保存・設定・API キーを読み書きしない。
/// </para>
/// <para>
/// 作れない場所にするのは、一時フォルダだと、渡し忘れたテストどうしが並列で同じファイルを読み書きするため。
/// 読むといつも「無い」、書くといつも失敗になるので、保存した中身を確かめるテストは自分の一時フォルダを渡す。
/// </para>
/// </remarks>
internal static class AppDataIsolation
{
    /// <summary>テストが 1 件も始まる前に差し替え、効いたことを確かめる</summary>
    /// <remarks>
    /// モジュールの初期化どうしの順は決まっていない。ほかの初期化が先に保存先を読んでいれば、差し替えが例外を投げ、
    /// テストは 1 件も始まらない。
    /// </remarks>
    [ModuleInitializer]
    internal static void Redirect()
    {
        AppDataPaths.RedirectLocalRootForTests(
            Path.Combine(typeof(AppDataIsolation).Assembly.Location, "no-app-data")
        );
        AppDataIsolationFixture.EnsureIsolated();
    }
}
