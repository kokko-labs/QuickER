using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：DocLinks（Markdown のリンクと docs への名指しが、実在するファイル・見出しを指すか）</summary>
/// <remarks>
/// 正本＝リンクと名指しのすべて（と指す先の無いもの）・写し＝指す先のあるもの・比べ方 Multiset。指す先の無いものは
/// 「正本だけにある」として、ファイル・行・指す先・理由で名指しされる（<c>claude-md-index-lines-within-limits</c> と同じ形）。
/// 自己検査の行は、合成のファイルの組で期待する違反の並び（正本）と、読み取りが返す違反の並び（写し）を比べる。
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> DocLinks() =>
        [
            new(
                "doc-links-resolve",
                "Markdown のリンク（相対パスの .md と # だけのもの）・docs のファイルへの名指し・GitHub の main の .md への URL は、"
                    + "実在するファイルを指し、アンカーはそのファイルの見出しから GitHub と同じ規則で作るものに一致し、"
                    + "直後の「」の見出しはそのファイルの見出しに一致する（docs を分けたり見出しを変えたりすると、"
                    + "リンクと名指しが黙って見出しに着かなくなる）",
                ParityCompare.Multiset,
                () => DocLinkChecks.DescribeAll(DocLinkChecks.Repository.Value),
                () => DocLinkChecks.DescribeResolved(DocLinkChecks.Repository.Value)
            )
            {
                // リンクと名指しは 1,000 を超える。読み取りが空振りしていないことを示す下限
                MinimumCanon = 1000,
            },
            new(
                "doc-links-probe",
                "自己検査の行：合成のファイルの組で、無いファイル・無いアンカー（重なった見出しの番号の外・大文字・コードの囲みの中の見出し）・"
                    + "無い見出しの「」（ほかの docs への名指しも）・無い URL・逆斜線でリンクにならない形を名指しし、記号・矢印・バッククォート・全角の括弧と中黒の見出しの"
                    + "アンカー・重なった見出しの番号・# だけのリンク・上の階層へのリンク・外の URL・インラインのコードとコードの囲みの中の"
                    + "リンク・生成物の .g.md と上の階層からの名指しを通す",
                ParityCompare.Sequence,
                () => DocLinkProbes.Expected,
                () => DocLinkChecks.ViolationKeys(DocLinkChecks.Check(DocLinkProbes.Files()))
            )
            {
                MinimumCanon = 10,
            },
        ];
}

/// <summary>リポジトリのファイルの組（すべてのファイルのパスと、本文の読み方）</summary>
/// <param name="Paths">リポジトリのルートからの相対パス（区切りは <c>/</c>）</param>
/// <param name="Read">相対パスの本文</param>
internal sealed record DocFileSet(IReadOnlySet<string> Paths, Func<string, string> Read);

/// <summary>リンクか名指し 1 つ</summary>
/// <param name="Source">書いたファイル（ルートからの相対パス）</param>
/// <param name="Line">行（1 始まり）</param>
/// <param name="Kind">種類（link・mention・url）</param>
/// <param name="Target">指す先（書いたまま。「」の見出しがあれば添える）</param>
/// <param name="Problem">指す先に着かない理由（file・anchor・heading が無い・escaped＝逆斜線でリンクにならない。着けば null）</param>
internal sealed record DocLinkFinding(
    string Source,
    int Line,
    string Kind,
    string Target,
    string? Problem
)
{
    /// <summary>照合の報告に出す名指し</summary>
    public string Describe() =>
        Problem switch
        {
            null => $"{Source}:{Line} {Kind} {Target}",
            "escaped" => $"{Source}:{Line} {Kind} {Target}（逆斜線でリンクにならない）",
            _ => $"{Source}:{Line} {Kind} {Target}（{Problem} が無い）",
        };
}

/// <summary>Markdown のリンクと docs への名指しを読み、指す先のファイル・アンカー・見出しと照らす</summary>
/// <remarks>
/// <para>
/// 読むのは 3 つ。Markdown のファイルのインラインのリンクのうち、相対パスの <c>.md</c> と <c>#</c> だけのもの（コードの囲みと
/// インラインのコードの中は読まない）と、角括弧か丸括弧の前の逆斜線でリンクにならない形（指す先に依らず断る）。Markdown・C#・Scriban・ワークフロー・PowerShell の本文の、ルートからのパスで書いた
/// docs のファイルへの名指し（直前が英数字・<c>/</c>・<c>.</c>・<c>-</c> のものと、生成物の <c>.g.md</c> は読まない）。
/// 同じ本文の GitHub の main の <c>.md</c> への URL。
/// </para>
/// <para>
/// アンカーは指す先の見出し（コードの囲みの外の <c>#</c> の行）から GitHub と同じ規則で作る：バッククォート・<c>**</c>・リンクの
/// 書式を外し、小文字にし、文字・結合文字・数字・<c>_</c>・空白・<c>-</c> のほかを消し、空白を <c>-</c> にする。同じアンカーの
/// 2 つめからは <c>-1</c>・<c>-2</c> を付ける。名指しの直後の「」（間に閉じのバッククォート・括弧・<c>&lt;/c&gt;</c>・「の」を
/// 置いてよい）は、指す先のどれかの見出しと、バッククォートと <c>**</c> を外して一致する。
/// </para>
/// <para>
/// ファイルの実在はリポジトリのファイルのパスの序数の一致で見る（Windows の大文字小文字を区別しない実在の判定で通さない。
/// GitHub は区別する）。
/// </para>
/// </remarks>
internal static class DocLinkChecks
{
    /// <summary>走査するファイルの拡張子</summary>
    private static readonly string[] ScannedExtensions =
    [
        ".md",
        ".cs",
        ".scriban",
        ".yml",
        ".yaml",
        ".ps1",
    ];

    /// <summary>探さないフォルダ（ビルド成果物・git・worktree のコピー・非公開の開発メモ）</summary>
    private static readonly HashSet<string> SkippedDirectories = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        "bin",
        "obj",
        ".git",
        ".vs",
        ".claude",
        "node_modules",
        "TestResults",
        "tasks",
    };

    private static readonly Regex FenceLine = new(@"^\s*(```|~~~)", RegexOptions.CultureInvariant);

    private static readonly Regex HeadingLine = new(
        @"^(#{1,6})\s+(.*?)(?:\s+#+)?\s*$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex InlineCode = new("`[^`]*`", RegexOptions.CultureInvariant);

    /// <summary>リンクの <c>](</c>（括弧の前に逆斜線があれば <c>escaped</c>。GitHub はリンクにせず、書いた文字のまま出す）</summary>
    private static readonly Regex MarkdownLink = new(
        @"(?<escaped>\\)?\](?<escaped>\\)?\((?<target>[^)\s]+)\)",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex LinkMarkup = new(
        @"\[([^\]]*)\]\([^)]*\)",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex Scheme = new(
        "^[A-Za-z][A-Za-z0-9+.-]*:",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex SlugRemoved = new(
        @"[^\p{L}\p{M}\p{N}\p{Pc} \-]",
        RegexOptions.CultureInvariant
    );

    /// <summary>アンカー・「」の見出しの続き（閉じのバッククォート・括弧・&lt;/c&gt;・「の」を挟んでよい）</summary>
    private const string AnchorAndQuote =
        @"(?<anchor>#[^\s)\]`""'<>「」（）、。,]*)?(?:`|）|\)|</c>)*\s*(?:の\s*)?(?:「(?<quote>[^」]*)」)?";

    private static readonly Regex Mention = new(
        @"(?<![A-Za-z0-9_/.\-])(?<path>docs/[A-Za-z0-9_.\-]+\.md)" + AnchorAndQuote,
        RegexOptions.CultureInvariant
    );

    private static readonly Regex Url = new(
        @"https://github\.com/kokko-labs/QuickER/blob/main/(?<path>[A-Za-z0-9_./\-]+\.md)"
            + AnchorAndQuote,
        RegexOptions.CultureInvariant
    );

    /// <summary>リポジトリのリンクと名指し（1 回だけ読む）</summary>
    internal static readonly Lazy<IReadOnlyList<DocLinkFinding>> Repository = new(() =>
        Check(ReadRepository())
    );

    /// <summary>リンクと名指しのすべての名指し（照合の正本）</summary>
    internal static IReadOnlyList<string> DescribeAll(IReadOnlyList<DocLinkFinding> findings) =>
        [.. findings.Select(finding => finding.Describe())];

    /// <summary>指す先のあるリンクと名指しの名指し（照合の写し）</summary>
    internal static IReadOnlyList<string> DescribeResolved(
        IReadOnlyList<DocLinkFinding> findings
    ) =>
        [
            .. findings
                .Where(finding => finding.Problem is null)
                .Select(finding => finding.Describe()),
        ];

    /// <summary>指す先の無いものを「ファイル:行:理由」の並びで返す（自己検査の写し）</summary>
    internal static IReadOnlyList<string> ViolationKeys(IReadOnlyList<DocLinkFinding> findings) =>
        [
            .. findings
                .Where(finding => finding.Problem is not null)
                .Select(finding => $"{finding.Source}:{finding.Line}:{finding.Problem}"),
        ];

    /// <summary>リポジトリのファイルの組</summary>
    internal static DocFileSet ReadRepository()
    {
        var root = LicenseDocumentParityTests.Root;
        var paths = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');

            if (relative.Split('/').SkipLast(1).Any(SkippedDirectories.Contains))
            {
                continue;
            }

            paths.Add(relative);
        }

        return new(
            paths,
            relative => File.ReadAllText(Path.Combine(root, relative), Encoding.UTF8)
        );
    }

    /// <summary>ファイルの組のリンクと名指しを、ファイルの序数の順・行の順に読んで照らす</summary>
    internal static IReadOnlyList<DocLinkFinding> Check(DocFileSet files)
    {
        var anchors = new Dictionary<string, Heading>(StringComparer.Ordinal);
        var result = new List<DocLinkFinding>();

        foreach (
            var source in files
                .Paths.Where(path =>
                    ScannedExtensions.Any(extension =>
                        path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
                    )
                )
                .Order(StringComparer.Ordinal)
        )
        {
            var text = files.Read(source);
            var markdown = source.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

            if (
                !markdown
                && !text.Contains("docs/", StringComparison.Ordinal)
                && !text.Contains("/blob/main/", StringComparison.Ordinal)
            )
            {
                continue;
            }

            var lines = text.ReplaceLineEndings("\n").Split('\n');
            var fenced = false;

            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                var lineNumber = index + 1;

                if (markdown && FenceLine.IsMatch(line))
                {
                    fenced = !fenced;
                }
                else if (markdown && !fenced)
                {
                    foreach (Match link in MarkdownLink.Matches(InlineCode.Replace(line, "")))
                    {
                        var finding = CheckLink(
                            files,
                            anchors,
                            source,
                            lineNumber,
                            link.Groups["target"].Value,
                            link.Groups["escaped"].Success
                        );

                        if (finding is not null)
                        {
                            result.Add(finding);
                        }
                    }
                }

                foreach (Match mention in Mention.Matches(line))
                {
                    if (mention.Groups["path"].Value.EndsWith(".g.md", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    result.Add(CheckNamed(files, anchors, source, lineNumber, "mention", mention));
                }

                foreach (Match url in Url.Matches(line))
                {
                    result.Add(CheckNamed(files, anchors, source, lineNumber, "url", url));
                }
            }
        }

        return result;
    }

    /// <summary>Markdown のリンク 1 つを照らす（逆斜線でリンクにならないものは、指す先に依らず断る。ほかは、相対パスの .md と # だけのもののほかは null）</summary>
    private static DocLinkFinding? CheckLink(
        DocFileSet files,
        Dictionary<string, Heading> anchors,
        string source,
        int line,
        string target,
        bool escaped
    )
    {
        if (escaped)
        {
            return new(source, line, "link", target, "escaped");
        }

        if (Scheme.IsMatch(target))
        {
            return null;
        }

        var hash = target.IndexOf('#', StringComparison.Ordinal);
        var path = hash < 0 ? target : target[..hash];
        var anchor = hash < 0 ? null : target[(hash + 1)..];

        if (path.Length > 0 && !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var resolved = path.Length == 0 ? source : Resolve(source, path);

        return new(source, line, "link", target, Problem(files, anchors, resolved, anchor, null));
    }

    /// <summary>名指しか URL 1 つを照らす</summary>
    private static DocLinkFinding CheckNamed(
        DocFileSet files,
        Dictionary<string, Heading> anchors,
        string source,
        int line,
        string kind,
        Match match
    )
    {
        var path = match.Groups["path"].Value;
        var anchor = match.Groups["anchor"].Success ? match.Groups["anchor"].Value[1..] : null;
        var quote = match.Groups["quote"].Success ? match.Groups["quote"].Value : null;
        var target =
            path + (anchor is null ? "" : "#" + anchor) + (quote is null ? "" : $"「{quote}」");

        return new(source, line, kind, target, Problem(files, anchors, path, anchor, quote));
    }

    /// <summary>指す先が無い理由（file・anchor・heading。あれば null）</summary>
    private static string? Problem(
        DocFileSet files,
        Dictionary<string, Heading> anchors,
        string? path,
        string? anchor,
        string? quote
    )
    {
        if (path is null || !files.Paths.Contains(path))
        {
            return "file";
        }

        if (string.IsNullOrEmpty(anchor) && quote is null)
        {
            return null;
        }

        if (!anchors.TryGetValue(path, out var heading))
        {
            heading = ReadHeadings(files.Read(path));
            anchors[path] = heading;
        }

        if (!string.IsNullOrEmpty(anchor) && !heading.Anchors.Contains(anchor))
        {
            return "anchor";
        }

        if (quote is not null && !heading.Texts.Contains(Plain(quote)))
        {
            return "heading";
        }

        return null;
    }

    /// <summary>書いたファイルからの相対パスをルートからの相対パスにする（ルートの外へ出れば null）</summary>
    private static string? Resolve(string source, string relative)
    {
        var segments = source.Split('/').SkipLast(1).ToList();

        foreach (var segment in relative.Split('/'))
        {
            if (segment is "" or ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return string.Join("/", segments);
    }

    /// <summary>Markdown の見出しのアンカーと、書式を外した見出しの文字列を読む（コードの囲みの中は読まない）</summary>
    private static Heading ReadHeadings(string text)
    {
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        var texts = new HashSet<string>(StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var fenced = false;

        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (FenceLine.IsMatch(line))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced)
            {
                continue;
            }

            var match = HeadingLine.Match(line);

            if (!match.Success)
            {
                continue;
            }

            var heading = match.Groups[2].Value;
            var slug = Slug(heading);
            var count = seen.GetValueOrDefault(slug);
            seen[slug] = count + 1;
            anchors.Add(
                count == 0 ? slug : string.Create(CultureInfo.InvariantCulture, $"{slug}-{count}")
            );
            texts.Add(Plain(heading));
        }

        return new(anchors, texts);
    }

    /// <summary>見出しの GitHub のアンカー</summary>
    internal static string Slug(string heading)
    {
        var text = LinkMarkup.Replace(Plain(heading), "$1").ToLowerInvariant();

        return SlugRemoved.Replace(text, "").Replace(' ', '-');
    }

    /// <summary>バッククォートと <c>**</c> を外した文字列</summary>
    private static string Plain(string text) =>
        text.Replace("`", "", StringComparison.Ordinal).Replace("**", "", StringComparison.Ordinal);

    /// <summary>ファイルの見出し（アンカーと書式を外した文字列）</summary>
    private sealed record Heading(IReadOnlySet<string> Anchors, IReadOnlySet<string> Texts);
}

/// <summary>リンクと名指しのガードの自己検査の合成のファイルの組</summary>
/// <remarks>
/// C# の本文の名指しと URL は、このファイルの本文がリポジトリの照合に拾われないように、docs のフォルダと URL の前置きを
/// 定数に分けて組み立てる（綴りを割る）。
/// </remarks>
internal static class DocLinkProbes
{
    private const string Docs = "docs/";
    private const string Blob = "https://github.com/kokko-labs/QuickER/blob/main/";

    /// <summary>合成の入力で期待する違反（ファイル:行:理由）</summary>
    internal static readonly string[] Expected =
    [
        Docs + "b.md:7:anchor",
        Docs + "b.md:8:anchor",
        Docs + "b.md:9:anchor",
        Docs + "b.md:10:file",
        Docs + "b.md:11:file",
        Docs + "b.md:17:escaped",
        Docs + "b.md:18:escaped",
        Docs + "b.md:19:escaped",
        Docs + "b.md:20:escaped",
        "src/X.cs:2:heading",
        "src/X.cs:4:anchor",
        "src/X.cs:5:file",
        "src/X.cs:8:heading",
        "src/X.cs:11:anchor",
        "src/X.cs:12:file",
    ];

    /// <summary>合成のファイルの組（行の番号は期待の並びと対）</summary>
    internal static DocFileSet Files()
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["README.md"] = Lines("# Readme"),
            [Docs + "a.md"] = Lines(
                "# Title",
                "## Save hooks (`ISaveHook`)",
                "## Queries (expression tree → SQL)",
                "## 計算列・生成列（ComputedColumn）",
                "## Examples",
                "### Examples",
                "```text",
                "## Not a heading",
                "```"
            ),
            [Docs + "db.md"] = Lines("# Database", "## Modeling fidelity"),
            [Docs + "b.md"] = Lines(
                "# B",
                "[ok](a.md#save-hooks-isavehook)",
                "[ok](a.md#queries-expression-tree--sql)",
                "[ok](a.md#計算列生成列computedcolumn)",
                "[ok](a.md#examples-1)",
                "[ok](#b)",
                "[bad](a.md#examples-2)",
                "[bad](a.md#not-a-heading)",
                "[bad](a.md#Save-Hooks-ISaveHook)",
                "[bad](missing.md)",
                "[bad](../../outside.md)",
                "[ok](../README.md) and [ext](https://example.com/x.md)",
                "`[ignored](missing.md)`",
                "```",
                "[ignored](missing.md)",
                "```",
                @"[bad\]\(a.md)",
                @"[bad\](a.md)",
                @"[bad]\(#b)",
                @"[bad\]\(https://example.com/x)",
                @"`[ignored\]\(a.md)`",
                "```",
                @"[ignored\]\(a.md)",
                "```"
            ),
            ["src/X.cs"] = Lines(
                "// " + Docs + "a.md「Save hooks (ISaveHook)」",
                "// " + Docs + "a.md の「Missing heading」",
                "// " + Docs + "a.md#examples-1",
                "// " + Docs + "a.md#nope",
                "// " + Docs + "none.md",
                "// <c>" + Docs + "a.md</c>「計算列・生成列（ComputedColumn）」",
                "// " + Docs + "db.md「Modeling fidelity」",
                "// " + Docs + "db.md「Modelling fidelity」",
                "// " + Docs + "Api.g.md と ../" + Docs + "none.md",
                "// " + Blob + Docs + "a.md#save-hooks-isavehook",
                "// " + Blob + Docs + "a.md#gone",
                "// " + Blob + Docs + "gone.md"
            ),
        };

        return new(files.Keys.ToHashSet(StringComparer.Ordinal), path => files[path]);
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines);
}
