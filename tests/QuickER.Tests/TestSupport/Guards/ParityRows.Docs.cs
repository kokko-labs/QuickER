using System.IO;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：Docs（ライセンス文書の列挙と公開パッケージのライセンスメタデータ）</summary>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> Docs() =>
        [
            LicensingMitRow("licensing-mit-row", "LICENSING.md"),
            LicensingMitRow("licensing-ja-mit-row", "LICENSING.ja.md"),
            new(
                "license-nc-scope-holds-nc-packages",
                "LICENSE-NC.md のスコープ列挙は、PackageLicenseFile でライセンス文書を同梱する公開パッケージをすべて載せる"
                    + "（スコープ外は MIT 扱いになるため、同梱した条件が及ばない）",
                ParityCompare.CanonWithinCopy,
                () =>
                    [
                        .. LicenseDocumentParityTests
                            .PublishedPackages()
                            .Where(package => !package.IsMit)
                            .Select(package => package.ScopePath),
                    ],
                NcScopeDirectories
            ),
            new(
                "license-nc-scope-lists-existing-non-mit-projects",
                "LICENSE-NC.md が列挙するのは、実在する src のプロジェクトで、MIT で公開するパッケージではないものだけ"
                    + "（改名・削除したらライセンス文書の列挙も更新する。MIT のものが載ると、商用利用できるはずのものを利用者が諦める）",
                ParityCompare.CopyWithinCanon,
                () =>
                {
                    var mit = LicenseDocumentParityTests
                        .PublishedPackages()
                        .Where(package => package.IsMit)
                        .Select(package => package.ScopePath)
                        .ToHashSet(StringComparer.Ordinal);

                    return
                    [
                        .. Directory
                            .GetDirectories(Path.Combine(LicenseDocumentParityTests.Root, "src"))
                            .Select(directory => "src/" + Path.GetFileName(directory))
                            .Where(scope => !mit.Contains(scope)),
                    ];
                },
                NcScopeDirectories
            ),
            new(
                "docs-er-editor-entity-wording",
                "docs/er-editor の英日は、図の上のテーブルを「テーブル」「table」と呼ぶ。「エンティティ」「entity」を含む行は、"
                    + "ER 図の用語との対応を説明する一文の 1 行ずつだけ（言い直すときはここも直す。項目はファイル: 行の全文）",
                ParityCompare.Multiset,
                () =>
                    [
                        "docs/er-editor.md: In QuickER, a \"table\" on the diagram is what ER modeling calls an entity.",
                        "docs/er-editor.ja.md: QuickER の図では、ER 図の用語でいうエンティティを「テーブル」と呼びます。",
                    ],
                () =>
                    [
                        .. new[] { "docs/er-editor.md", "docs/er-editor.ja.md" }.SelectMany(file =>
                            File.ReadLines(Path.Combine(LicenseDocumentParityTests.Root, file))
                                .Where(line => EntityWord.IsMatch(line))
                                .Select(line => $"{file}: {line}")
                        ),
                    ]
            ),
            SaveHookHistoryExample("save-hook-history-example-en", GraphSaveDocs.English),
            SaveHookHistoryExample("save-hook-history-example-ja", GraphSaveDocs.Japanese),
        ];

    /// <summary>docs の Save フックの履歴の例の照合（正本はテストが動かすフック）</summary>
    private static ParityRow SaveHookHistoryExample(string id, string file) =>
        new(
            id,
            $"{file} の履歴の例（DocumentHistoryHook）は、テストが実際に保存して確かめるフックと同じコード"
                + "（コメントと空白は比べない。docs だけを直すと、確かめていないコードを利用者が写す）",
            ParityCompare.Sequence,
            () =>
                HistoryExampleCode(
                    "tests/QuickER.Tests.Integration/GeneratedRuntime/DocumentHistoryHook.cs"
                ),
            () => HistoryExampleCode(file)
        )
        {
            MinimumCanon = 10,
        };

    /// <summary>ファイルの中の <c>DocumentHistoryHook</c> の宣言から最後（docs はコードブロックの終わり）までの文（コメントと空白を除く）</summary>
    private static IReadOnlyList<string> HistoryExampleCode(string file)
    {
        var lines = File.ReadLines(Path.Combine(LicenseDocumentParityTests.Root, file))
            .SkipWhile(line =>
                !line.StartsWith(
                    "public sealed class DocumentHistoryHook(",
                    StringComparison.Ordinal
                )
            )
            .TakeWhile(line => !line.StartsWith("```", StringComparison.Ordinal))
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal));
        var code = string.Concat(lines.SelectMany(line => line).Where(c => !char.IsWhiteSpace(c)));

        return code.Split([';', '{', '}'], StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>LICENSING の MIT 行の照合（正本は MIT で公開する公開パッケージ）</summary>
    private static ParityRow LicensingMitRow(string id, string fileName) =>
        new(
            id,
            $"{fileName} の MIT 行は、PackageLicenseExpression が MIT の公開パッケージを過不足なく並べる"
                + "（読者はこの行で自分のパッケージが MIT かを確認する）",
            ParityCompare.Multiset,
            () =>
                [
                    .. LicenseDocumentParityTests
                        .PublishedPackages()
                        .Where(package => package.IsMit)
                        .Select(package => package.PackageId),
                ],
            () =>
                LicenseDocumentParityTests.ExpandPackageNames(
                    LicenseDocumentParityTests.FindMitRow(fileName)
                        ?? throw new InvalidOperationException(
                            $"{fileName} に MIT のパッケージを並べた表の行（`QuickER.Runtime` を含み `| MIT |` で終わる行）が"
                                + "見つからない。表の書き方を変えたなら、変更後の記述が実際のライセンスメタデータと"
                                + "一致することを確かめたうえで行の読み取りを更新すること"
                                + "（見つからないときに照合を飛ばすと、行を書き換えた瞬間にこのガードが静かに無効化される）"
                        )
                )
        );

    /// <summary>LICENSE-NC.md のスコープ列挙（読めなければ例外）</summary>
    private static IReadOnlyList<string> NcScopeDirectories()
    {
        var scope = LicenseDocumentParityTests.NcScopeDirectories();

        return scope.Count > 0
            ? scope
            : throw new InvalidOperationException(
                "LICENSE-NC.md の冒頭にスコープの箇条書きが見つからない"
            );
    }
}
