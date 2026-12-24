using System.IO;
using QuickER.Platform;
using QuickER.Tests.TestSupport;

[assembly: AssemblyFixture(typeof(AppDataIsolationFixture))]

namespace QuickER.Tests.TestSupport;

/// <summary>この PC の本物の保存先へ書けない状態で、テストを始めるアセンブリのフィクスチャ</summary>
/// <remarks>
/// <para>
/// 差し替えは <see cref="AppDataIsolation"/> が行い、ここは効いているかだけを見る。効いていなければ例外を投げ、
/// 全部のテストを本体が動く前に失敗させる。
/// </para>
/// <para>
/// 2 つのファイルに分けるのは、差し替えの側が丸ごと消えても、ここが残って失敗させるため。
/// </para>
/// </remarks>
public sealed class AppDataIsolationFixture
{
    /// <summary>保存先が作れない場所であることを確かめて生成する</summary>
    public AppDataIsolationFixture() => EnsureIsolated();

    /// <summary>保存先が作れない場所（親がファイル）でなければ例外を投げる</summary>
    /// <exception cref="InvalidOperationException">保存先が、書けるかもしれない場所を指している</exception>
    internal static void EnsureIsolated()
    {
        if (File.Exists(Path.GetDirectoryName(AppDataPaths.LocalRoot)))
        {
            return;
        }

        throw new InvalidOperationException(
            "テストの保存先が差し替わっていない。このまま流すと、この PC の QuickER の自動保存と設定に書く: "
                + AppDataPaths.LocalRoot
        );
    }
}
