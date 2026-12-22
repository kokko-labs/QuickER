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
            // remarks の段落（remarks の直下の para）は文章なので、末尾に 。を付ける（ルートの CLAUDE.md の「コーディング規約」）。
            // 例外は 2 つ（FindRemarksParagraphsWithoutPeriod の remarks）。段落に分けない remarks の文は読まない
            SourceRule.Forbid(
                "doc-comment-remarks-para-period-src",
                RemarksParagraphPeriodBecause,
                ExceptGenerated(Src),
                GuardFinder.File(GuardReader.Tokens, FindRemarksParagraphsWithoutPeriod)
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindRemarksParagraphs),
                    1300,
                    RemarksParagraphsWhat
                ),
            },
            SourceRule.Forbid(
                "doc-comment-remarks-para-period-tests",
                RemarksParagraphPeriodBecause,
                ExceptGenerated(SourceScope.Under("tests")),
                GuardFinder.File(GuardReader.Tokens, FindRemarksParagraphsWithoutPeriod)
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindRemarksParagraphs),
                    1800,
                    RemarksParagraphsWhat
                ),
            },
            // remarks を段落（para）に分けずに直に書いた本文も文章なので、末尾に 。を付ける（ルートの CLAUDE.md の「コーディング規約」）。
            // 本文は para・list・code の要素で切った塊ごとに読み、例外は 1 つ（FindRemarksLooseChunksWithoutPeriod の remarks）
            SourceRule.Forbid(
                "doc-comment-remarks-loose-period-src",
                RemarksLoosePeriodBecause,
                ExceptGenerated(Src),
                GuardFinder.File(GuardReader.Tokens, FindRemarksLooseChunksWithoutPeriod)
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindRemarksLooseChunks),
                    1850,
                    RemarksLooseChunksWhat
                ),
            },
            SourceRule.Forbid(
                "doc-comment-remarks-loose-period-tests",
                RemarksLoosePeriodBecause,
                ExceptGenerated(SourceScope.Under("tests")),
                GuardFinder.File(GuardReader.Tokens, FindRemarksLooseChunksWithoutPeriod)
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindRemarksLooseChunks),
                    1700,
                    RemarksLooseChunksWhat
                ),
            },
        ];

    /// <summary>remarks の直書きの本文の末尾の句点の規則が守ること</summary>
    private const string RemarksLoosePeriodBecause =
        "XmlDoc の remarks を段落（para）に分けずに直に書いた本文も文章なので末尾に 。を付ける（para・list・code の要素で切った塊ごと。後ろの list・code を導く「：」・「:」は除く）";

    /// <summary>remarks の直書きの本文の末尾の句点の規則の、拾う出現の名前</summary>
    private const string RemarksLooseChunkWithoutPeriodWhat =
        "<remarks> の直書きの本文の末尾に 。が無い";

    /// <summary>remarks の直書きの本文の末尾の句点の規則の、空振りの検知の候補の名前</summary>
    private const string RemarksLooseChunksWhat = "XmlDoc の remarks の直書きの本文";

    /// <summary>remarks の直下で本文を切る要素（段落と、段落の外に置くブロック）</summary>
    private static readonly HashSet<string> RemarksBlockElements = new(
        ["para", "list", "code"],
        StringComparer.Ordinal
    );

    /// <summary>remarks の段落の末尾の句点の規則が守ること</summary>
    private const string RemarksParagraphPeriodBecause =
        "XmlDoc の remarks の段落（para）は文章なので末尾に 。を付ける（後ろの list・code を導く「：」・「:」と、list で終わる段落は除く）";

    /// <summary>remarks の段落の末尾の句点の規則の、拾う出現の名前</summary>
    private const string RemarksParagraphWithoutPeriodWhat = "<remarks> の段落の末尾に 。が無い";

    /// <summary>remarks の段落の末尾の句点の規則の、空振りの検知の候補の名前</summary>
    private const string RemarksParagraphsWhat = "XmlDoc の remarks の段落";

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

    /// <summary>ドキュメントコメント（全組み合わせの構文木で、同じコメントは 1 回だけ）の見出しの要素ごとの、名前・内容の最後の文字・その文字の行（内容が空白と <c>///</c> だけの要素は返さない）</summary>
    private static IEnumerable<(string Name, char Last, int Line)> DocCommentHeadings(
        GuardFile file
    ) =>
        DocCommentElements(file)
            .Where(element => DocCommentHeadingElements.Contains(NameOf(element)))
            .Select(element => (Name: NameOf(element), Content: LastContentCharacter(element)))
            .Where(heading => heading.Content is not null)
            .Select(heading =>
                (heading.Name, heading.Content!.Value.Last, heading.Content.Value.Line)
            );

    /// <summary>remarks の段落のうち、末尾に 。が無く例外にも当たらないもの（行はその段落の最後の文字の行）</summary>
    /// <remarks>
    /// <para>
    /// 例外は 2 つで、どちらも段落が後ろの塊の見出しか入れ物になっていて、文の終わりが段落の中に無い形。
    /// 1 つめは、最後の文字が「：」か半角の「:」で、remarks の中の次の要素（空白だけの本文を飛ばす）が <c>&lt;list&gt;</c> か
    /// <c>&lt;code&gt;</c> の段落（「次の 3 つ：」のように後ろの一覧・コードを導く文。句点を付けると導く形が崩れる）。
    /// 2 つめは、最後の要素（空白だけの本文を飛ばす）が <c>&lt;list&gt;</c> の段落（段落の中で一覧を導いて閉じる形。
    /// 一覧の項目は見出しの形で書くので、段落の末尾は一覧の終わりになる）。
    /// </para>
    /// <para>
    /// 「：」・「:」で終わっても後ろが一覧・コードでない段落と、一覧の後ろに文が続いて 。で終わらない段落は拾う（例外を広げない）。
    /// 入れ子の段落（段落の中の <c>&lt;para&gt;</c>）は外の段落の最後の文字が <c>&gt;</c> になるので拾う（段落は remarks の直下に並べる）。
    /// </para>
    /// </remarks>
    private static IEnumerable<GuardFinding> FindRemarksParagraphsWithoutPeriod(GuardFile file) =>
        RemarksParagraphs(file)
            .Where(paragraph =>
                paragraph.Content.Last != '。'
                && !IntroducesFollowingBlock(paragraph.Element, paragraph.Content.Last)
                && !EndsWithList(paragraph.Element)
            )
            .Select(paragraph => new GuardFinding(
                RemarksParagraphWithoutPeriodWhat,
                paragraph.Content.Line
            ));

    /// <summary>remarks の段落の全部（空振りの検知の候補）</summary>
    private static IEnumerable<GuardFinding> FindRemarksParagraphs(GuardFile file) =>
        RemarksParagraphs(file)
            .Select(paragraph => new GuardFinding("<para>", paragraph.Content.Line));

    /// <summary>remarks の直下の段落ごとの、要素と内容の最後の文字とその行（内容が空白と <c>///</c> だけの段落は返さない）</summary>
    private static IEnumerable<(
        XmlElementSyntax Element,
        (char Last, int Line) Content
    )> RemarksParagraphs(GuardFile file) =>
        DocCommentElements(file)
            .Where(element =>
                NameOf(element) == "para"
                && element.Parent is XmlElementSyntax parent
                && NameOf(parent) == "remarks"
            )
            .Select(element => (Element: element, Content: LastContentCharacter(element)))
            .Where(paragraph => paragraph.Content is not null)
            .Select(paragraph => (paragraph.Element, paragraph.Content!.Value));

    /// <summary>remarks の直書きの本文の塊のうち、末尾に 。が無く例外にも当たらないもの（行はその塊の最後の文字の行）</summary>
    /// <remarks>
    /// <para>
    /// 塊は、remarks の直下の内容を <c>&lt;para&gt;</c>・<c>&lt;list&gt;</c>・<c>&lt;code&gt;</c> の要素で切った残りの連なり
    /// （空白と <c>///</c> だけの連なりは除く）。<c>&lt;see/&gt;</c>・<c>&lt;c&gt;</c> などの文の中の要素は塊の本文として読むので、
    /// それで終わる塊の最後の文字は <c>&gt;</c> になって拾う。
    /// </para>
    /// <para>
    /// 例外は段落の規則の 1 つめと同じで、最後の文字が「：」か半角の「:」で、remarks の中の次の要素（空白だけの本文を飛ばす）が
    /// <c>&lt;list&gt;</c> か <c>&lt;code&gt;</c> の塊（後ろの一覧・コードを導く文）。段落の規則の 2 つめ（list で終わる段落）は、
    /// list で塊が切れるので要らない。
    /// </para>
    /// </remarks>
    private static IEnumerable<GuardFinding> FindRemarksLooseChunksWithoutPeriod(GuardFile file) =>
        RemarksLooseChunks(file)
            .Where(chunk =>
                chunk.Content.Last != '。'
                && !(
                    chunk.Content.Last is '：' or ':'
                    && FollowedByBlock(chunk.Remarks, chunk.LastNode)
                )
            )
            .Select(chunk => new GuardFinding(
                RemarksLooseChunkWithoutPeriodWhat,
                chunk.Content.Line
            ));

    /// <summary>remarks の直書きの本文の塊の全部（空振りの検知の候補）</summary>
    private static IEnumerable<GuardFinding> FindRemarksLooseChunks(GuardFile file) =>
        RemarksLooseChunks(file)
            .Select(chunk => new GuardFinding("<remarks> の本文", chunk.Content.Line));

    /// <summary>remarks の直書きの本文の塊ごとの、remarks の要素と塊の最後の節と内容の最後の文字とその行（内容が空白と <c>///</c> だけの塊は返さない）</summary>
    private static IEnumerable<(
        XmlElementSyntax Remarks,
        XmlNodeSyntax LastNode,
        (char Last, int Line) Content
    )> RemarksLooseChunks(GuardFile file)
    {
        foreach (var remarks in DocCommentElements(file).Where(e => NameOf(e) == "remarks"))
        {
            var chunk = new List<XmlNodeSyntax>();

            // 末尾の null は最後の塊を閉じる印
            foreach (var node in remarks.Content.Cast<XmlNodeSyntax?>().Append(null))
            {
                if (node is not null && !IsRemarksBlock(node))
                {
                    chunk.Add(node);
                    continue;
                }

                if (chunk.Count > 0)
                {
                    var content = LastCharacterIn(
                        remarks,
                        chunk[0].FullSpan.Start,
                        chunk[^1].FullSpan.End - 1
                    );

                    if (content is not null)
                    {
                        yield return (remarks, chunk[^1], content.Value);
                    }

                    chunk.Clear();
                }
            }
        }
    }

    /// <summary>remarks の直下で本文を切る要素か（para・list・code）</summary>
    private static bool IsRemarksBlock(XmlNodeSyntax node) =>
        node is XmlElementSyntax element && RemarksBlockElements.Contains(NameOf(element));

    /// <summary>段落が後ろの一覧・コードを導くか（最後の文字が「：」か「:」で、remarks の中の次の要素が list か code）</summary>
    private static bool IntroducesFollowingBlock(XmlElementSyntax paragraph, char last) =>
        last is '：' or ':'
        && paragraph.Parent is XmlElementSyntax parent
        && FollowedByBlock(parent, paragraph);

    /// <summary>親の内容で節の次の要素（空白だけの本文を飛ばす）が list か code か</summary>
    private static bool FollowedByBlock(XmlElementSyntax parent, XmlNodeSyntax node)
    {
        var next = parent
            .Content.SkipWhile(sibling => sibling.FullSpan != node.FullSpan)
            .Skip(1)
            .FirstOrDefault(sibling => !IsBlankText(sibling));

        return next is XmlElementSyntax element && NameOf(element) is "list" or "code";
    }

    /// <summary>段落の最後の要素が list か（空白だけの本文を飛ばす）</summary>
    private static bool EndsWithList(XmlElementSyntax paragraph) =>
        paragraph.Content.LastOrDefault(node => !IsBlankText(node)) is XmlElementSyntax element
        && NameOf(element) == "list";

    /// <summary>XmlDoc の本文の節が空白と行頭の <c>///</c> だけか</summary>
    private static bool IsBlankText(XmlNodeSyntax node) =>
        node is XmlTextSyntax text
        && text.TextTokens.All(token => string.IsNullOrWhiteSpace(token.Text));

    /// <summary>XmlDoc の要素の名前</summary>
    private static string NameOf(XmlElementSyntax element) =>
        element.StartTag.Name.LocalName.ValueText;

    /// <summary>ドキュメントコメント（全組み合わせの構文木で、同じコメントは 1 回だけ）の XmlDoc の要素の全部（入れ子の要素も含む）</summary>
    private static IEnumerable<XmlElementSyntax> DocCommentElements(GuardFile file)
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

                foreach (var element in comment.DescendantNodes().OfType<XmlElementSyntax>())
                {
                    yield return element;
                }
            }
        }
    }

    /// <summary>XmlDoc の要素の内容の最後の文字とその文字の行（内容が空白と <c>///</c> だけなら null）</summary>
    /// <remarks>
    /// <para>
    /// 内容は開始タグの終わりから終了タグの先行トリビアの前まで（終了タグを独立の行に書いたときの <c>///</c> は終了タグの先行トリビア）。
    /// 内容の中の行頭の <c>///</c>（<see cref="SyntaxKind.DocumentationCommentExteriorTrivia"/>）と空白を後ろから飛ばし、最初に当たった
    /// 文字を最後の文字とする。
    /// </para>
    /// <para>
    /// 入れ子の要素（<c>&lt;see cref="X"/&gt;</c>・<c>&lt;para&gt;</c>）も本文の文字として読むので、
    /// <c>&lt;see cref="X"/&gt;。</c> の最後の文字は 。、<c>&lt;para&gt;…。&lt;/para&gt;</c> の最後の文字は <c>&gt;</c>。
    /// </para>
    /// </remarks>
    private static (char Last, int Line)? LastContentCharacter(XmlElementSyntax element) =>
        LastCharacterIn(element, element.StartTag.Span.End, element.EndTag.FullSpan.Start - 1);

    /// <summary>XmlDoc の要素の中の範囲の最後の文字とその文字の行（範囲が空白と <c>///</c> だけなら null）</summary>
    /// <param name="element">範囲を含む要素（行頭の <c>///</c> をその子孫のトリビアから引く）</param>
    /// <param name="start">範囲の始まりの位置</param>
    /// <param name="end">範囲の最後の文字の位置</param>
    private static (char Last, int Line)? LastCharacterIn(
        XmlElementSyntax element,
        int start,
        int end
    )
    {
        var text = element.SyntaxTree.GetText();
        var exteriors = element
            .DescendantTrivia()
            .Where(inner => inner.IsKind(SyntaxKind.DocumentationCommentExteriorTrivia))
            .Select(inner => inner.Span)
            .ToList();
        var position = end;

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

        return position >= start
            ? (text[position], text.Lines.GetLineFromPosition(position).LineNumber + 1)
            : null;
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
    internal static bool IsComment(SyntaxTrivia trivia) =>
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
