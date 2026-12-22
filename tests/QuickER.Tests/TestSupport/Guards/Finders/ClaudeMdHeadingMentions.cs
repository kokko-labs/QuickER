using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>
/// CLAUDE.md の外（C# のコメント・文字列リテラル・ワークフロー・スクリプト）が書いた CLAUDE.md と詳細のファイルへの名指しのうち、
/// ファイルか見出しが実在しないものの見つけ方
/// </summary>
/// <remarks>
/// <para>
/// 名指しはパスの後に「見出し」を続けた形（見出しは続けて何個でも書ける）。パスはルートからの相対パスで、フォルダを書かない
/// <c>CLAUDE.md</c> はルートの CLAUDE.md だけを指す（領域のファイルの見出しをフォルダなしで書くと、読み手がどのファイルか分からず、
/// 見出しの改名にも気付けない）。実在は、名指しを CLAUDE.md の書式へ組み直して <see cref="ClaudeMdReferenceTests.FindBrokenLinks"/> に渡して
/// 確かめる（書式の契約と見出しの一致の決まりの写しを作らない）。
/// </para>
/// <para>
/// パスと見出しの間に置けるのは、閉じの囲み（バッククォート・<c>&lt;/c&gt;</c>・括弧）・空白・改行・短い括弧書き・「の」と短い修飾
/// （「の不変条件」など。助詞で終わる修飾は、見出しでない引用が続くので読まない）。見出しの中の改行は、詰めた形と空白 1 つの形の
/// どちらかで実在すればよい。
/// </para>
/// <para>
/// 見出しとして読まないもの：「：」で終わる引用（「ガード：」のような行の札の名前）、<c>・</c> で並べた 2 つめの引用、パスより前に書いた
/// 引用、コメントの種類をまたぐ続き、補間の穴をまたぐ続き。見出しの無い名指しは、フォルダを書いたものだけファイルの実在を見る。
/// </para>
/// </remarks>
internal static class ClaudeMdHeadingMentions
{
    /// <summary>架空の名指しを自己検査の入力に書くファイルの、文字列の規則が返す出現の名前</summary>
    public const string FictitiousInput = "自己検査の入力の架空の名指し";

    /// <summary>自己検査の入力に架空の名指しを書くファイルと、その件数と理由（文字列リテラルだけ。コメントはほかのファイルと同じに読む）</summary>
    public static IReadOnlyDictionary<
        string,
        (int Count, string Reason)
    > FictitiousInputFiles { get; } =
        new Dictionary<string, (int Count, string Reason)>(StringComparer.Ordinal)
        {
            ["tests/QuickER.Tests/Docs/ClaudeMdReferenceTests.cs"] = (
                21,
                "CLAUDE.md の照合の自己検査が、無いファイルと無い見出しの名指しを入力と期待に書く"
            ),
            ["tests/QuickER.Tests/TestSupport/BranchAxisLedgerChecksTests.cs"] = (
                2,
                "分岐の軸の台帳の根拠の自己検査が、無いファイルと無い見出しを根拠に書く"
            ),
            ["tests/QuickER.Tests/TestSupport/EngineRegistryChecksTests.cs"] = (
                1,
                "登録簿のパスの自己検査が、`..` を含むパスを書く"
            ),
            ["tests/QuickER.Tests/TestSupport/Guards/ParityRows.ClaudeMdIndex.cs"] = (
                7,
                "索引の行の上限の自己検査が、合成の索引のファイルを書く"
            ),
            ["tests/QuickER.Tests/TestSupport/Guards/ParityRows.ClaudeMdSplit.cs"] = (
                47,
                "CLAUDE.md の字数と見出しの対の自己検査が、合成のファイルの組を書く"
            ),
            ["tests/QuickER.Tests/TestSupport/Guards/SourceRuleProbes.ClaudeMdHeadings.cs"] = (
                67,
                "この見つけ方の自己検査が、無いファイルと無い見出しの名指しを入力と期待に書く"
            ),
        };

    /// <summary>全 CLAUDE.md と詳細のファイル（ルートからの相対パス → 本文）</summary>
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Files = new(
        ClaudeMdReferenceTests.ClaudeMdFiles
    );

    /// <summary>名指し（パスと、続けて書いた見出し）</summary>
    private static readonly Regex Mention = new(
        @"(?<![A-Za-z0-9_./*-])(?<path>(?:[A-Za-z0-9_.-]+/)*CLAUDE(?:\.[a-z0-9-]+)?\.md)(?![A-Za-z0-9_])"
            + @"(?:[`)）\s]*(?:（[^（）「」\n]{0,12}）\s*)?(?:の[^「」、。，．・/／()（）`]{0,14}(?<![はをがにともでへ、\s])\s*)?"
            + @"(?:\s*「(?<heading>(?:[^「」]|「[^「」]*」)+(?<!：))」)+)?",
        RegexOptions.CultureInvariant
    );

    /// <summary>コメントの行頭の印（<c>///</c>・<c>//</c>・<c>/*</c>・続きの行の <c>*</c>）</summary>
    private static readonly Regex CommentLead = new(
        @"^\s*(?:///?|/\*+|\*(?!/))?\s*",
        RegexOptions.CultureInvariant
    );

    /// <summary>ワークフロー・スクリプトの行頭の <c>#</c></summary>
    private static readonly Regex HashLead = new(@"^\s*#*\s*", RegexOptions.CultureInvariant);

    /// <summary>C# のコメント（条件コンパイルのどの分岐も読む）の、実在しない名指し</summary>
    public static IEnumerable<GuardFinding> FindBrokenInComments(GuardFile file) =>
        CommentBlocks(file).SelectMany(Broken);

    /// <summary>C# のコメントの、見出しを持つ名指し（空振りの検知の候補）</summary>
    public static IEnumerable<GuardFinding> FindHeadedInComments(GuardFile file) =>
        CommentBlocks(file).SelectMany(Headed);

    /// <summary>C# の文字列リテラル（条件コンパイルのどの分岐も読む）の、実在しない名指し</summary>
    public static IEnumerable<GuardFinding> FindBrokenInStrings(GuardFile file)
    {
        var broken = StringBlocks(file).SelectMany(Broken);

        return FictitiousInputFiles.ContainsKey(file.RelativePath)
            ? broken.Select(finding => finding with { What = FictitiousInput })
            : broken;
    }

    /// <summary>C# の文字列リテラルの、見出しを持つ名指し（空振りの検知の候補）</summary>
    public static IEnumerable<GuardFinding> FindHeadedInStrings(GuardFile file) =>
        StringBlocks(file).SelectMany(Headed);

    /// <summary>ワークフロー・スクリプトの本文の、実在しない名指し</summary>
    public static IEnumerable<GuardFinding> FindBrokenInText(GuardFile file) =>
        Broken(TextBlock(file));

    /// <summary>ワークフロー・スクリプトの本文の、見出しを持つ名指し（空振りの検知の候補）</summary>
    public static IEnumerable<GuardFinding> FindHeadedInText(GuardFile file) =>
        Headed(TextBlock(file));

    /// <summary>塊の、実在しない名指し（見出しごと。ファイルが無ければパスだけを 1 回）</summary>
    private static IEnumerable<GuardFinding> Broken(Block block)
    {
        foreach (Match match in Mention.Matches(block.Text))
        {
            var path = match.Groups["path"].Value;
            var headings = match.Groups["heading"].Captures;
            var line = block.LineAt(match.Index);

            if (headings.Count == 0 && !path.Contains('/'))
            {
                continue;
            }

            if (!Files.Value.ContainsKey(path))
            {
                yield return new GuardFinding(path, line);
                continue;
            }

            foreach (Capture heading in headings)
            {
                // 見出しの中の改行は、詰めた形（和文の途中の折り返し）と空白 1 つの形（語の切れ目の折り返し）の両方を試す
                var joined = heading.Value.Replace("\n", "", StringComparison.Ordinal);
                var spaced = heading.Value.Replace('\n', ' ');

                if (!IsReal(path, joined) && !IsReal(path, spaced))
                {
                    yield return new GuardFinding($"{path}「{joined}」", line);
                }
            }
        }
    }

    /// <summary>塊の、見出しを持つ名指し（見出しごと）</summary>
    private static IEnumerable<GuardFinding> Headed(Block block) =>
        Mention
            .Matches(block.Text)
            .SelectMany(match =>
                match
                    .Groups["heading"]
                    .Captures.Select(heading => new GuardFinding(
                        $"{match.Groups["path"].Value}「{heading.Value}」",
                        block.LineAt(match.Index)
                    ))
            );

    /// <summary>見出しが指す先のファイルにあるか</summary>
    private static bool IsReal(string path, string heading) =>
        ClaudeMdReferenceTests.FindBrokenLinks($"`{path}`「{heading}」", Files.Value).Count == 0;

    /// <summary>コメントの塊（続いた <c>//</c> の行は 1 つの塊・ドキュメントとブロックのコメントは 1 つずつ。全組み合わせの構文木で、同じコメントは 1 回だけ）</summary>
    private static IEnumerable<Block> CommentBlocks(GuardFile file)
    {
        var seen = new HashSet<int>();

        foreach (var token in file.Tokens)
        {
            foreach (var trivia in new[] { token.LeadingTrivia, token.TrailingTrivia })
            {
                var lines = new BlockBuilder();
                var lineBreaks = 0;

                foreach (var item in trivia)
                {
                    if (item.IsKind(SyntaxKind.WhitespaceTrivia))
                    {
                        continue;
                    }

                    if (item.IsKind(SyntaxKind.EndOfLineTrivia))
                    {
                        lineBreaks++;
                        continue;
                    }

                    var isLine = item.IsKind(SyntaxKind.SingleLineCommentTrivia);

                    // 空の行・ほかの種類のコメント・ディレクティブで塊を切る
                    if (!isLine || lineBreaks > 1)
                    {
                        if (lines.TryBuild(out var before))
                        {
                            yield return before;
                        }
                    }

                    lineBreaks = 0;

                    if (!SourceRules.IsComment(item) || !seen.Add(item.SpanStart))
                    {
                        continue;
                    }

                    var line = item.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

                    foreach (var text in item.ToFullString().Split('\n'))
                    {
                        lines.AddLine(Plain(CommentLead.Replace(text, "")), line++);
                    }

                    if (!isLine && lines.TryBuild(out var single))
                    {
                        yield return single;
                    }
                }

                if (lines.TryBuild(out var last))
                {
                    yield return last;
                }
            }
        }
    }

    /// <summary>文字列の塊（<c>+</c> だけでつないだリテラルと補間の本文は 1 つの塊。補間の穴で切る）</summary>
    private static IEnumerable<Block> StringBlocks(GuardFile file)
    {
        var parts = new BlockBuilder();

        foreach (var token in file.Tokens)
        {
            if (IsStringText(token))
            {
                parts.AddPart(
                    token.ValueText,
                    GuardFile.LineOf(token),
                    // 逐語・raw のリテラルは、値の改行がソースの行の改行
                    token.Text.Contains('\n')
                );
            }
            else if (!JoinsStrings(token) && parts.TryBuild(out var block))
            {
                yield return block;
            }
        }

        if (parts.TryBuild(out var last))
        {
            yield return last;
        }
    }

    /// <summary>文字列の本文を持つトークンか</summary>
    private static bool IsStringText(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken)
        || token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.InterpolatedStringTextToken);

    /// <summary>文字列どうしをつなぐトークンか（<c>+</c> と補間の始まり・終わり）</summary>
    private static bool JoinsStrings(SyntaxToken token) =>
        token.IsKind(SyntaxKind.PlusToken)
        || token.IsKind(SyntaxKind.InterpolatedStringStartToken)
        || token.IsKind(SyntaxKind.InterpolatedVerbatimStringStartToken)
        || token.IsKind(SyntaxKind.InterpolatedSingleLineRawStringStartToken)
        || token.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken)
        || token.IsKind(SyntaxKind.InterpolatedStringEndToken)
        || token.IsKind(SyntaxKind.InterpolatedRawStringEndToken);

    /// <summary>ワークフロー・スクリプトの本文の塊（行頭の <c>#</c> を外した全部の行）</summary>
    private static Block TextBlock(GuardFile file)
    {
        var lines = new BlockBuilder();
        var line = 1;

        foreach (var text in file.Text.Split('\n'))
        {
            lines.AddLine(HashLead.Replace(text, "").TrimEnd(), line++);
        }

        return lines.TryBuild(out var block) ? block : new Block("", []);
    }

    /// <summary>コメントの 1 行から囲みの書き方の違いを除く（<c>&lt;c&gt;</c> はバッククォート・実体参照は文字・終わりの <c>*/</c> は空）</summary>
    private static string Plain(string line) =>
        line.Replace("<c>", "`", StringComparison.Ordinal)
            .Replace("</c>", "`", StringComparison.Ordinal)
            .Replace("*/", "", StringComparison.Ordinal)
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal)
            .TrimEnd();

    /// <summary>名指しを読む本文の塊（本文と、本文の位置ごとのファイルの行）</summary>
    /// <param name="Text">本文（行の区切りは LF 1 つ）</param>
    /// <param name="Starts">本文の位置と、そこから後ろのファイルの行（位置の順）</param>
    private sealed record Block(string Text, IReadOnlyList<(int Position, int Line)> Starts)
    {
        /// <summary>本文の位置のファイルの行（1 始まり）</summary>
        public int LineAt(int position) =>
            Starts.LastOrDefault(start => start.Position <= position).Line;
    }

    /// <summary>塊を組む（<see cref="TryBuild"/> で取り出すと空へ戻る）</summary>
    private sealed class BlockBuilder
    {
        private readonly StringBuilder _text = new();
        private List<(int Position, int Line)> _starts = [];

        /// <summary>行を足す（前の行との間に改行を置く）</summary>
        public void AddLine(string text, int line)
        {
            if (_starts.Count > 0)
            {
                _text.Append('\n');
            }

            _starts.Add((_text.Length, line));
            _text.Append(text);
        }

        /// <summary>前の本文にそのまま続く部分を足す</summary>
        /// <param name="text">本文</param>
        /// <param name="line">部分の始まりのファイルの行</param>
        /// <param name="spansLines">本文の改行がファイルの行の改行か</param>
        public void AddPart(string text, int line, bool spansLines)
        {
            _starts.Add((_text.Length, line));

            foreach (var character in text)
            {
                _text.Append(character);

                if (character == '\n' && spansLines)
                {
                    _starts.Add((_text.Length, ++line));
                }
            }
        }

        /// <summary>組んだ塊を取り出す（何も足していなければ偽）</summary>
        public bool TryBuild(out Block block)
        {
            block = new Block(_text.ToString(), _starts);

            if (_starts.Count == 0)
            {
                return false;
            }

            _text.Clear();
            _starts = [];
            return true;
        }
    }
}
