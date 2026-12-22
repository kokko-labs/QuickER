using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：WorkflowPaths（ワークフローの <c>paths-ignore</c> の読み取りの自己検査）</summary>
/// <remarks>
/// 本物の ci.yml の照合は <c>WorkflowGuardTests.PathsIgnore_DoesNotSkipFilesTheGuardsRead</c>。ここの行は、その読み取り
/// （<see cref="WorkflowPathFilters"/>）が項目を黙って読み飛ばさないことを合成のワークフローで固定する。
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> WorkflowPaths() =>
        [
            new(
                "ci-paths-ignore-forms-probe",
                "自己検査の行：paths-ignore の項目の書き方ごとに、読む（二重引用符・一重引用符・引用符なし・行末のコメント・空の行と"
                    + "コメントの行をまたぐ続き・キーと同じ深さの項目）か、読めない行として名指しする（[ ] の一覧・キーと同じ行の値・別名と"
                    + "アンカー・\\ の入った二重引用符・続きの行・入れ子・扱わないパターンの文字・行の途中のキー・paths）かの"
                    + "どちらかになる（黙って読み飛ばすと、その項目が除外するファイルを照合が見ない）",
                ParityCompare.Sequence,
                () => [.. WorkflowPathProbes.Forms.Select(form => $"{form.Name}: {form.Expected}")],
                () =>
                    [
                        .. WorkflowPathProbes.Forms.Select(form =>
                            $"{form.Name}: {WorkflowPathProbes.Describe(form.Workflow)}"
                        ),
                    ]
            )
            {
                MinimumCanon = 20,
            },
            new(
                "ci-paths-ignore-globs-probe",
                "自己検査の行：paths-ignore のパターンが当たるパス（* は / を越えず、** は越え、**/ は 0 個のフォルダにも当たる。"
                    + "ほかの文字は書いたとおり）",
                ParityCompare.Sequence,
                () => [.. WorkflowPathProbes.Globs.Select(glob => glob.Expected)],
                () => [.. WorkflowPathProbes.Globs.Select(WorkflowPathProbes.Describe)]
            ),
        ];
}

/// <summary><c>paths-ignore</c> の読み取りの自己検査の入力</summary>
internal static class WorkflowPathProbes
{
    /// <summary>書き方（名前・ワークフローの本文・期待＝一覧ごとの項目と、読めない行）</summary>
    public static IReadOnlyList<(string Name, string Workflow, string Expected)> Forms { get; } =
    [
        ("二重引用符", List("- \"docs/**\"", "- \"*.md\""), "[docs/**, *.md]"),
        ("一重引用符", List("- 'docs/**'", "- 'it''s.md'"), "[docs/**, it's.md]"),
        (
            "引用符なし",
            List("- docs/**", "- .github/a b.yml", "- a#b"),
            "[docs/**, .github/a b.yml, a#b]"
        ),
        (
            "行末のコメント",
            List("- \"a/**\" # 理由", "- 'b/**' # 理由", "- c/** # 理由"),
            "[a/**, b/**, c/**]"
        ),
        ("行末の空白", List("- \"a/**\"  ", "- b/**  "), "[a/**, b/**]"),
        (
            "空の行とコメントの行をまたぐ",
            List("- \"a/**\"", "", "# 説明", "- \"b/**\"") + "# 浅いコメント\n      - \"c/**\"\n",
            "[a/**, b/**, c/**]"
        ),
        (
            "キーと同じ深さの項目",
            "on:\n  push:\n    paths-ignore:\n    - \"a/**\"\n    - b/**\n    branches: [main]\n",
            "[a/**, b/**]"
        ),
        (
            "2 つの一覧と一覧の終わり",
            List("- \"a/**\"")
                + "    branches:\n      - main\n"
                + List("- 'b/**'")
                + "jobs:\n  - c\n",
            "[a/**] [b/**]"
        ),
        ("キーの引用符とコメント", "on:\n  \"paths-ignore\": # 理由\n    - a\n", "[a]"),
        (
            "[ ] の一覧",
            "on:\n  paths-ignore: [\"docs/**\"]\n",
            "[] 読めない行 2: paths-ignore: [\"docs/**\"]"
        ),
        ("同じ行の値", "on:\n  paths-ignore: docs/**\n", "[] 読めない行 2: paths-ignore: docs/**"),
        (
            "キーのアンカー",
            "on:\n  paths-ignore: &ignored\n    - a\n",
            "[a] 読めない行 2: paths-ignore: &ignored"
        ),
        (
            "キーの別名",
            "on:\n  paths-ignore: *ignored\n",
            "[] 読めない行 2: paths-ignore: *ignored"
        ),
        ("項目の別名", List("- a", "- *ignored"), "[a] 読めない行 5: - *ignored"),
        ("項目のアンカー", List("- &docs docs/**"), "[] 読めない行 4: - &docs docs/**"),
        ("項目のタグ", List("- !!str docs/**"), "[] 読めない行 4: - !!str docs/**"),
        ("二重引用符の中の \\", List("- \"docs\\x2f**\""), "[] 読めない行 4: - \"docs\\x2f**\""),
        ("続きの行", List("- docs/", "  guide.md"), "[docs/] 読めない行 5: guide.md"),
        ("折りたたみ", List("- >-", "  docs/**"), "[] 読めない行 4: - >- 読めない行 5: docs/**"),
        ("入れ子の一覧", List("- a", "  - b"), "[a] 読めない行 5: - b"),
        ("入れ子の対応", List("- a: b"), "[] 読めない行 4: - a: b"),
        ("空の項目", List("-", "- \"\""), "[] 読めない行 4: - 読めない行 5: - \"\""),
        ("項目の後の余分", List("- \"a\" b"), "[] 読めない行 4: - \"a\" b"),
        (
            "扱わないパターンの文字",
            List("- \"doc?/**\"", "- doc+", "- 'doc[s]/**'", "- \"!docs/**\""),
            "[] 読めない行 4: - \"doc?/**\" 読めない行 5: - doc+ 読めない行 6: - 'doc[s]/**' 読めない行 7: - \"!docs/**\""
        ),
        (
            "行の途中のキー",
            "on:\n  push: { paths-ignore: [docs/**] }\n",
            "読めない行 2: push: { paths-ignore: [docs/**] }"
        ),
        (
            "対象を絞る paths",
            "on:\n  push:\n    paths:\n      - src/**\n  pull_request: { paths: [src/**] }\n",
            "読めない行 3: paths: 読めない行 5: pull_request: { paths: [src/**] }"
        ),
    ];

    /// <summary>パターンと、当たるはずのパス・当たらないはずのパス</summary>
    public static IReadOnlyList<(string Pattern, string[] Paths, string Expected)> Globs { get; } =
    [
        (
            "guide/**",
            ["guide/a.md", "guide/a/b.md", "guide", "x/guide/a.md"],
            "guide/**: guide/a.md, guide/a/b.md"
        ),
        ("*.md", ["README.md", "guide/a.md", "READMEmd"], "*.md: README.md"),
        ("**/*.md", ["README.md", "guide/a.md", "a.mdx"], "**/*.md: README.md, guide/a.md"),
        ("**", ["README.md", "guide/a.md"], "**: README.md, guide/a.md"),
        (
            "scripts/**/a.ps1",
            ["scripts/a.ps1", "scripts/x/a.ps1", "scripts/xa.ps1"],
            "scripts/**/a.ps1: scripts/a.ps1, scripts/x/a.ps1"
        ),
        (
            ".github/*.md",
            [".github/a.md", ".github/workflows/a.md", "xgithub/a.md"],
            ".github/*.md: .github/a.md"
        ),
    ];

    /// <summary>読み取りの結果の表記（一覧ごとの項目と、読めない行）</summary>
    public static string Describe(string workflow)
    {
        var result = WorkflowPathFilters.Read(workflow);

        return string.Join(
            " ",
            result
                .Lists.Select(list => $"[{string.Join(", ", list.Patterns)}]")
                .Concat(result.Unreadable.Select(line => "読めない" + line))
        );
    }

    /// <summary>パターンが当たったパスの表記</summary>
    public static string Describe((string Pattern, string[] Paths, string Expected) glob)
    {
        var matcher = WorkflowPathFilters.ToRegex(glob.Pattern);

        return $"{glob.Pattern}: {string.Join(", ", glob.Paths.Where(path => matcher.IsMatch(path)))}";
    }

    /// <summary>push の <c>paths-ignore</c>（3 行目）の下に項目の行を並べたワークフロー（項目は 4 行目から）</summary>
    private static string List(params string[] items) =>
        "on:\n  push:\n    paths-ignore:\n"
        + string.Concat(items.Select(item => (item.Length == 0 ? "" : "      " + item) + "\n"));
}
