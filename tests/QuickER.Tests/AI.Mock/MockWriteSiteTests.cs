using System.IO;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.AI.Mock;

/// <summary>AI モック生成がファイルを書く場所の全部が、利用者のファイルを上書きしない決まりの持ち主を宣言しているかを検証するテストクラス</summary>
/// <remarks>
/// 書く場所を足すと数が合わずに赤になる。そのとき、同名の利用者のファイルがあったときの答え（断る・確認する・自分だけが書く名前）を
/// 決めて、確かめる行を足す。
/// </remarks>
public sealed partial class MockWriteSiteTests
{
    /// <summary>ファイル → （書く呼び出しの数, 利用者のファイルを上書きしないことを確かめる場所）</summary>
    private static readonly Dictionary<string, (int Count, string Owner)> Sites = new(
        StringComparer.Ordinal
    )
    {
        ["MockFolderStore.cs"] = (
            4,
            "mock.json の作成（create-new-keeps-foreign-manifest-written-after-check）と更新・画面の HTML（ownership-screen-*）・共有 CSS（ownership-css-*）"
        ),
        ["MockGenerationDialogViewModel.cs"] = (
            1,
            "単一 HTML（保存先を選ぶダイアログが上書きを聞く）"
        ),
        ["MockDesignDocFile.cs"] = (2, "設計書のボタンと自動の更新（designdoc-*）"),
        ["ApiKeyMockProjectAgent.cs"] = (
            1,
            "モックプロジェクトの生成（作り直しの前の確認＝MockRegenerationRows）"
        ),
        ["MockGenerationRecordStore.cs"] = (
            1,
            "アプリの保存先の記録（利用者のファイルが無い場所）"
        ),
        ["MockProjectAgentRunner.cs"] = (1, "生成の実行ログ（QuickER だけが書く名前）"),
        ["MockProjectScaffoldService.cs"] = (
            2,
            "モックプロジェクトの土台（作り直しの前の確認＝MockBuildBoundaryRows.Files）"
        ),
    };

    [Fact(
        DisplayName = "モック生成がファイルを書く場所は、どれも上書きの決まりの持ち主を宣言している"
    )]
    public void WriteSites_AreDeclared() =>
        SourceFiles
            .Enumerate("src/QuickER.AI.Mock")
            .Select(entry =>
                (
                    Name: entry.AreaRelativePath,
                    Count: File.ReadLines(entry.FullPath)
                        .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                        .Sum(line => WriteCall().Count(line))
                )
            )
            .Where(site => site.Count > 0)
            .Should()
            .BeEquivalentTo(Sites.Select(site => (Name: site.Key, site.Value.Count)));

    [GeneratedRegex(
        @"\bAtomicFile\.(Write|Create)\w+\(|\bFile\.(WriteAll|AppendAll|Copy|Move|Create|OpenWrite|Replace)\w*\(|\bnew StreamWriter\("
    )]
    private static partial Regex WriteCall();
}
