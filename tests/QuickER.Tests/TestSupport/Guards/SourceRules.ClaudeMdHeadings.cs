namespace QuickER.Tests.TestSupport.Guards;

/// <summary>
/// ソースの規則の表：src・tests のコメント、tests の文字列リテラル、ワークフロー、スクリプトが名指す CLAUDE.md と詳細のファイルの見出しの実在
/// </summary>
/// <remarks>
/// <para>
/// CLAUDE.md どうしの名指しは <see cref="QuickER.Tests.Docs.ClaudeMdReferenceTests"/> が照合するが、CLAUDE.md の外の名指しは、節を詳細のファイルへ
/// 移したり見出しを変えたりしたときに古いまま残る。名指しの読み方は <see cref="ClaudeMdHeadingMentions"/>。
/// </para>
/// <para>
/// 範囲に入れないもの：src の文字列リテラル（製品の文言はリポジトリの中の文書を指さない）と、生成テンプレート（コメントが生成出力そのもので、
/// 同じ理由で指さない）。
/// </para>
/// </remarks>
internal static partial class SourceRules
{
    /// <summary>CLAUDE.md の見出しへの名指しの規則が守ること</summary>
    private const string ClaudeMdHeadingBecause =
        "CLAUDE.md の外が名指す CLAUDE.md と詳細のファイルは、ルートからのパスで書き、ファイルと見出しが実在する（フォルダを書かない CLAUDE.md はルートだけを指す）";

    private static IEnumerable<SourceRule> ClaudeMdHeadings() =>
        [
            ClaudeMdHeadingRule(
                "comment-claude-md-headings-src",
                Src,
                GuardReader.Tokens,
                ClaudeMdHeadingMentions.FindBrokenInComments,
                ClaudeMdHeadingMentions.FindHeadedInComments
            ),
            ClaudeMdHeadingRule(
                "comment-claude-md-headings-tests",
                SourceScope.Under("tests"),
                GuardReader.Tokens,
                ClaudeMdHeadingMentions.FindBrokenInComments,
                ClaudeMdHeadingMentions.FindHeadedInComments
            ),
            // 架空の名指しを自己検査に書くファイルは、件数で厳密に照合する（本物の名指しが切れて増えても、入力が無くなって減っても赤）
            ClaudeMdHeadingRule(
                "string-claude-md-headings-tests",
                SourceScope.Under("tests"),
                GuardReader.Tokens,
                ClaudeMdHeadingMentions.FindBrokenInStrings,
                ClaudeMdHeadingMentions.FindHeadedInStrings,
                [
                    .. ClaudeMdHeadingMentions.FictitiousInputFiles.Select(file => new GuardKnown(
                        file.Key,
                        ClaudeMdHeadingMentions.FictitiousInput,
                        file.Value.Count,
                        file.Value.Reason
                    )),
                ]
            ),
            ClaudeMdHeadingRule(
                "comment-claude-md-headings-workflows",
                SourceScope.Under(".github/workflows", ".yml"),
                GuardReader.Text,
                ClaudeMdHeadingMentions.FindBrokenInText,
                ClaudeMdHeadingMentions.FindHeadedInText
            ),
            ClaudeMdHeadingRule(
                "comment-claude-md-headings-scripts",
                SourceScope.Under("scripts", ".ps1"),
                GuardReader.Text,
                ClaudeMdHeadingMentions.FindBrokenInText,
                ClaudeMdHeadingMentions.FindHeadedInText
            ),
        ];

    /// <summary>名指しの規則の 1 行（空振りの検知＝見出しを持つ名指しが 1 つ以上ある、を付ける）</summary>
    /// <param name="id">規則の Id</param>
    /// <param name="scope">範囲</param>
    /// <param name="reader">読み方の種類</param>
    /// <param name="broken">実在しない名指しの見つけ方</param>
    /// <param name="headed">見出しを持つ名指しの見つけ方</param>
    /// <param name="known">既知の一覧</param>
    private static SourceRule ClaudeMdHeadingRule(
        string id,
        SourceScope scope,
        GuardReader reader,
        Func<GuardFile, IEnumerable<GuardFinding>> broken,
        Func<GuardFile, IEnumerable<GuardFinding>> headed,
        params GuardKnown[] known
    ) =>
        SourceRule.Forbid(
            id,
            ClaudeMdHeadingBecause,
            scope,
            GuardFinder.File(reader, broken),
            known
        ) with
        {
            Floor = new(GuardFinder.File(reader, headed), 1, "CLAUDE.md の見出しへの名指し"),
        };
}
