using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：src・ワークフロー・スクリプト・生成テンプレートが名指すテストの名前と行 Id の実在</summary>
/// <remarks>
/// <para>
/// CLAUDE.md の名指しは <see cref="ClaudeMdReferenceTests"/> が照合するが、src の XmlDoc・コメントやワークフロー・スクリプトの
/// 名指しはテストの改名・表の行への移し替えで古いまま残る（テストのクラスを表の行へ移したとき、src の XmlDoc 5 か所が消えたクラスを
/// 名指ししたまま残っていた）。読み方は <see cref="ClaudeMdReferenceTests.FindMissingTestNames"/>・
/// <see cref="ClaudeMdReferenceTests.FindMissingRowIds"/>（書式の契約）をそのまま使い、写しを作らない。
/// </para>
/// <para>
/// C# のソースはコメント（<c>//</c>・<c>///</c>・<c>/* */</c>。条件コンパイルのどの分岐も読む）だけを読む。ワークフロー・スクリプト・
/// 生成テンプレートは本文の全部を読む（コメントのほか、テストの絞り込みの文字列もテストの名前を書くので、実在しなければ同じく古い）。
/// 行 Id は「行」の直後に書いたもの（<c>行 xxx-yyy</c>・<c>行 &lt;c&gt;xxx-yyy&lt;/c&gt;</c>・<c>行 `xxx-yyy`</c>）だけを拾う。
/// </para>
/// </remarks>
internal static partial class SourceRules
{
    /// <summary>名指しの規則が守ること</summary>
    private const string StaleTestNameBecause =
        "コメント・文書・ワークフローが名指すテストの名前と行 Id は実在する（改名・表の行への移し替えに追従する）";

    /// <summary>「行」の直後の行 Id（囲みは無し・&lt;c&gt;・バッククォート）</summary>
    private static readonly Regex RowIdAfterRowWord = new(
        "行\\s*(?:<c>|`)?([a-z][0-9a-z]*-[-0-9a-z*]*[0-9a-z*])",
        RegexOptions.CultureInvariant
    );

    private static IEnumerable<SourceRule> Comments() =>
        [
            SourceRule.Forbid(
                "comment-test-names-src",
                StaleTestNameBecause,
                Src,
                GuardFinder.File(GuardReader.Tokens, FindStaleNamesInComments)
            ),
            SourceRule.Forbid(
                "comment-test-names-templates",
                StaleTestNameBecause,
                SourceScope.Under("src", ".scriban"),
                GuardFinder.File(GuardReader.Text, FindStaleNamesInText)
            ),
            SourceRule.Forbid(
                "comment-test-names-workflows",
                StaleTestNameBecause,
                SourceScope.Under(".github/workflows", ".yml"),
                GuardFinder.File(GuardReader.Text, FindStaleNamesInText)
            ),
            SourceRule.Forbid(
                "comment-test-names-scripts",
                StaleTestNameBecause,
                SourceScope.Under("scripts", ".ps1"),
                GuardFinder.File(GuardReader.Text, FindStaleNamesInText)
            ),
            // XmlDoc の見出しの要素（summary・param・typeparam・returns・value・exception）は末尾に 。を付けない（ルートの CLAUDE.md の
            // 「コーディング規約」）。ドキュメントコメントのトリビアの構造で読むので、文字列リテラルの中の /// と行コメントは読まない
            SourceRule.Forbid(
                "doc-comment-trailing-period-src",
                DocCommentTrailingPeriodBecause,
                ExceptGenerated(Src),
                GuardFinder.File(GuardReader.Tokens, FindDocCommentTrailingPeriods)
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindDocCommentHeadings),
                    8000,
                    DocCommentHeadingsWhat
                ),
            },
            SourceRule.Forbid(
                "doc-comment-trailing-period-tests",
                DocCommentTrailingPeriodBecause,
                ExceptGenerated(SourceScope.Under("tests")),
                GuardFinder.File(GuardReader.Tokens, FindDocCommentTrailingPeriods)
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindDocCommentHeadings),
                    18000,
                    DocCommentHeadingsWhat
                ),
            },
        ];

    /// <summary>XmlDoc の末尾の句点の規則が守ること</summary>
    private const string DocCommentTrailingPeriodBecause =
        "XmlDoc の summary・param・typeparam・returns・value・exception は末尾に 。を付けない（文が 2 つなら間にだけ付ける。remarks の段落は付ける）";

    /// <summary>XmlDoc の末尾の句点の規則の、空振りの検知の候補の名前</summary>
    private const string DocCommentHeadingsWhat = "XmlDoc の見出しの要素";

    /// <summary>末尾に句点を付けない XmlDoc の要素（見出しの形で書く要素）</summary>
    private static readonly HashSet<string> DocCommentHeadingElements = new(
        ["summary", "param", "typeparam", "returns", "value", "exception"],
        StringComparer.Ordinal
    );

    /// <summary>XmlDoc の見出しの要素のうち、内容の最後の文字が 。のもの（行はその 。の行）</summary>
    private static IEnumerable<GuardFinding> FindDocCommentTrailingPeriods(GuardFile file) =>
        DocCommentHeadings(file)
            .Where(heading => heading.Last == '。')
            .Select(heading => new GuardFinding($"<{heading.Name}> の末尾の 。", heading.Line));

    /// <summary>XmlDoc の見出しの要素の全部（空振りの検知の候補）</summary>
    private static IEnumerable<GuardFinding> FindDocCommentHeadings(GuardFile file) =>
        DocCommentHeadings(file)
            .Select(heading => new GuardFinding($"<{heading.Name}>", heading.Line));

    /// <summary>
    /// ドキュメントコメント（全組み合わせの構文木で、同じコメントは 1 回だけ）の見出しの要素ごとの、名前・内容の最後の文字・その文字の行
    /// （内容が空白と <c>///</c> だけの要素は返さない）
    /// </summary>
    /// <remarks>
    /// 内容は開始タグの終わりから終了タグの先行トリビアの前まで（終了タグを独立の行に書いたときの <c>///</c> は終了タグの先行トリビア）。
    /// 内容の中の行頭の <c>///</c>（<see cref="SyntaxKind.DocumentationCommentExteriorTrivia"/>）と空白を後ろから飛ばし、最初に当たった
    /// 文字を最後の文字とする。入れ子の要素（<c>&lt;see cref="X"/&gt;</c>・<c>&lt;para&gt;</c>）も本文の文字として読むので、
    /// <c>&lt;see cref="X"/&gt;。</c> の最後の文字は 。、<c>&lt;para&gt;…。&lt;/para&gt;</c> の最後の文字は <c>&gt;</c>。
    /// </remarks>
    private static IEnumerable<(string Name, char Last, int Line)> DocCommentHeadings(
        GuardFile file
    )
    {
        var seen = new HashSet<int>();

        foreach (var token in file.Tokens)
        {
            foreach (var trivia in token.LeadingTrivia.Concat(token.TrailingTrivia))
            {
                if (
                    trivia.GetStructure() is not DocumentationCommentTriviaSyntax comment
                    || !seen.Add(trivia.SpanStart)
                )
                {
                    continue;
                }

                var text = comment.SyntaxTree.GetText();

                foreach (var element in comment.DescendantNodes().OfType<XmlElementSyntax>())
                {
                    var name = element.StartTag.Name.LocalName.ValueText;

                    if (!DocCommentHeadingElements.Contains(name))
                    {
                        continue;
                    }

                    var exteriors = element
                        .DescendantTrivia()
                        .Where(inner => inner.IsKind(SyntaxKind.DocumentationCommentExteriorTrivia))
                        .Select(inner => inner.Span)
                        .ToList();
                    var start = element.StartTag.Span.End;
                    var position = element.EndTag.FullSpan.Start - 1;

                    while (position >= start)
                    {
                        if (
                            exteriors.FirstOrDefault(span => span.Contains(position)) is
                            { Length: > 0 } exterior
                        )
                        {
                            position = exterior.Start - 1;
                        }
                        else if (char.IsWhiteSpace(text[position]))
                        {
                            position--;
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (position >= start)
                    {
                        yield return (
                            name,
                            text[position],
                            text.Lines.GetLineFromPosition(position).LineNumber + 1
                        );
                    }
                }
            }
        }
    }

    /// <summary>C# のソースのコメント（全組み合わせの構文木で、同じコメントは 1 回だけ）から、実在しない名指しを拾う</summary>
    private static IEnumerable<GuardFinding> FindStaleNamesInComments(GuardFile file)
    {
        var seen = new HashSet<int>();

        foreach (var token in file.Tokens)
        {
            foreach (var trivia in token.LeadingTrivia.Concat(token.TrailingTrivia))
            {
                if (!IsComment(trivia) || !seen.Add(trivia.SpanStart))
                {
                    continue;
                }

                var firstLine = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

                foreach (var finding in FindStaleNames(trivia.ToFullString(), firstLine))
                {
                    yield return finding;
                }
            }
        }
    }

    /// <summary>本文の全部から、実在しない名指しを拾う</summary>
    private static IEnumerable<GuardFinding> FindStaleNamesInText(GuardFile file) =>
        FindStaleNames(file.Text, 1);

    /// <summary>コメントの種類か（行・ブロック・ドキュメント）</summary>
    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
        || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);

    /// <summary>本文を行ごとに読み、tests/ に実在しないテストの名前と「行」の直後の行 Id を返す</summary>
    /// <param name="text">本文</param>
    /// <param name="firstLine">本文の 1 行目のファイルの中の行（1 始まり）</param>
    private static IEnumerable<GuardFinding> FindStaleNames(string text, int firstLine)
    {
        var sources = ClaudeMdReferenceTests.Sources.Value;
        var lines = text.Split('\n');

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];

            foreach (var name in ClaudeMdReferenceTests.FindMissingTestNames(line, sources))
            {
                yield return new GuardFinding(name, firstLine + index);
            }

            foreach (Match match in RowIdAfterRowWord.Matches(line))
            {
                var id = match.Groups[1].Value;

                if (ClaudeMdReferenceTests.FindMissingRowIds($"`{id}`", sources).Count > 0)
                {
                    yield return new GuardFinding("行 " + id, firstLine + index);
                }
            }
        }
    }
}
