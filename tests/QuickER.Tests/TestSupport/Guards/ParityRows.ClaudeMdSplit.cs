using System.Text.RegularExpressions;
using QuickER.Tests.Docs;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：ClaudeMdSplit（CLAUDE.md と詳細のファイルの字数の上限・索引と詳細の見出しの対）</summary>
/// <remarks>
/// <para>
/// フォルダの CLAUDE.md は、エージェントがそのフォルダのファイルを読むたびに自動で読まれ、上限を超えると後ろが切られる。そこで
/// 大きいフォルダの CLAUDE.md は索引にし、節の本文は自動では読まれない詳細のファイル <c>CLAUDE.話題.md</c> に置く。
/// </para>
/// <para>自己検査の行は、合成のファイルの組で期待する問題（正本）と、照合が返す問題（写し）を比べる。</para>
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> ClaudeMdSplit() =>
        [
            new(
                "claude-md-files-within-limits",
                "CLAUDE.md とその詳細のファイルは、種類ごとの字数の上限に収まる（フォルダの CLAUDE.md は自動の読み込みで後ろが切られず、"
                    + "詳細のファイルは 1 回の読み取りで最後まで読める）。超えているものは、字数の天井と理由つきの既知の一覧にあるものだけ",
                ParityCompare.Multiset,
                () =>
                    ClaudeMdFileLimits.DescribeAll(
                        ClaudeMdReferenceTests.ClaudeMdFiles(),
                        ClaudeMdFileLimits.Known
                    ),
                () =>
                    ClaudeMdFileLimits.DescribeWithinLimits(
                        ClaudeMdReferenceTests.ClaudeMdFiles(),
                        ClaudeMdFileLimits.Known
                    )
            )
            {
                MinimumCanon = 40,
            },
            new(
                "claude-md-file-limits-probe",
                "自己検査の行：合成のファイルの組で、上限を 1 字超えたファイル・改行を CRLF で数えると超えるファイル・天井を超えた既知・"
                    + "上限以下に減った既知・無いファイルの既知・理由の無い既知・詳細のファイルに使えない名前を名指しし、上限と天井ちょうどを通す",
                ParityCompare.Sequence,
                () => ClaudeMdSplitProbes.ExpectedLimitProblems,
                () =>
                    ClaudeMdFileLimits.ProblemKeys(
                        ClaudeMdSplitProbes.LimitFiles(),
                        ClaudeMdSplitProbes.KnownLimits
                    )
            )
            {
                MinimumCanon = 11,
            },
            new(
                "claude-md-split-headings-match-index",
                "詳細のファイルの見出しと、同じフォルダの索引が「→」で指す見出しは過不足なく一致し、索引を持つフォルダはルートの索引の入口の行"
                    + "（見出しを付けずにその CLAUDE.md を指す行）から指される（自動では読まれないファイルが、どこからも指されずに見えなくならない）",
                ParityCompare.Multiset,
                () => ClaudeMdSplitFiles.DetailHeadings(ClaudeMdReferenceTests.ClaudeMdFiles()),
                () => ClaudeMdSplitFiles.IndexedHeadings(ClaudeMdReferenceTests.ClaudeMdFiles())
            )
            {
                MinimumCanon = 40,
            },
            new(
                "claude-md-split-headings-probe",
                "自己検査の行：合成のファイルの組で、索引が指さない見出しと詳細のファイル・詳細に無い見出し・重なった見出し・入口の行の無い索引・"
                    + "索引の節の外とほかのフォルダの索引からだけ指す見出しを名指しし、コードの囲みの中の # の行を見出しと数えない",
                ParityCompare.Sequence,
                () => ClaudeMdSplitProbes.ExpectedHeadingProblems,
                () => ClaudeMdSplitFiles.HeadingProblems(ClaudeMdSplitProbes.HeadingFiles())
            )
            {
                MinimumCanon = 9,
            },
        ];
}

/// <summary>CLAUDE.md とその詳細のファイルの字数を上限と照らす</summary>
/// <remarks>
/// <para>
/// 字数は、改行を CRLF にそろえた本文の <c>string.Length</c>（チェックアウトの改行の設定で答えが変わらない）。
/// </para>
/// <para>
/// 上限を超えるファイルは既知の一覧（<see cref="Known"/>）に天井つきで置く。天井を超えて増えても、上限以下に減っても赤になるので、
/// 一覧は減るだけになる。
/// </para>
/// </remarks>
internal static class ClaudeMdFileLimits
{
    /// <summary>
    /// フォルダの CLAUDE.md の字数の上限（文脈の窓が 20 万トークンのモデルで、Claude Code が自動で読み込むファイルを切る値。
    /// 窓の小さいモデルのサブエージェントでも最後まで読まれる）
    /// </summary>
    internal const int FolderLimit = 40_000;

    /// <summary>詳細のファイルの字数の上限（読み取り 1 回の上限の 25,000 トークンに収まる値）</summary>
    internal const int DetailLimit = 30_000;

    /// <summary>ルートの CLAUDE.md の字数の上限（切られないが、要求のたびに読まれる）</summary>
    internal const int RootLimit = 72_000;

    private const string NotSplitYet =
        "索引と詳細のファイルにまだ分けていない。分けたらこの行を消す";

    /// <summary>上限を超えている既知のファイル（パス・天井・理由）</summary>
    internal static readonly IReadOnlyList<ClaudeMdKnownLimit> Known =
    [
        new("src/QuickER.CodeGen.CSharp/CLAUDE.md", 64_780, NotSplitYet),
    ];

    private static readonly Regex DetailName = new(
        "^CLAUDE\\.[a-z0-9]+(?:-[a-z0-9]+)*\\.md$",
        RegexOptions.CultureInvariant
    );

    /// <summary>すべてのファイルと既知の一覧の名指し（照合の正本）</summary>
    /// <param name="files">全 CLAUDE.md と詳細のファイル（ルートからの相対パス → 本文）</param>
    /// <param name="known">既知の一覧</param>
    internal static IReadOnlyList<string> DescribeAll(
        IReadOnlyDictionary<string, string> files,
        IReadOnlyList<ClaudeMdKnownLimit> known
    ) => [.. Measure(files, known).Select(entry => entry.Describe())];

    /// <summary>上限か天井に収まるファイルの名指し（照合の写し）</summary>
    /// <param name="files">全 CLAUDE.md と詳細のファイル（ルートからの相対パス → 本文）</param>
    /// <param name="known">既知の一覧</param>
    internal static IReadOnlyList<string> DescribeWithinLimits(
        IReadOnlyDictionary<string, string> files,
        IReadOnlyList<ClaudeMdKnownLimit> known
    ) =>
        [
            .. Measure(files, known)
                .Where(entry => entry.Problems.Count == 0)
                .Select(entry => entry.Describe()),
        ];

    /// <summary>問題のあるファイルを「パス:種類」の並びで返す（自己検査の写し）</summary>
    /// <param name="files">合成のファイル（パス → 本文）</param>
    /// <param name="known">合成の既知の一覧</param>
    internal static IReadOnlyList<string> ProblemKeys(
        IReadOnlyDictionary<string, string> files,
        IReadOnlyList<ClaudeMdKnownLimit> known
    ) =>
        [
            .. Measure(files, known)
                .Where(entry => entry.Problems.Count > 0)
                .Select(entry => $"{entry.Path}:{string.Join("+", entry.Problems)}"),
        ];

    /// <summary>ファイルごとの字数と問題（パスの序数順。無いファイルの既知は最後に並べる）</summary>
    /// <remarks>
    /// 問題の種類は、length（上限か天井を超えた）・known（上限以下に減ったか、ファイルの無い既知）・reason（既知の理由が空か具体的でない）・
    /// name（詳細のファイルの名前が <c>CLAUDE.話題.md</c>〔話題は小文字・数字・ハイフン〕でない、Claude Code が自動で読む名前の
    /// <c>CLAUDE.local.md</c>、ルートの直下）。
    /// </remarks>
    private static IEnumerable<ClaudeMdFileSize> Measure(
        IReadOnlyDictionary<string, string> files,
        IReadOnlyList<ClaudeMdKnownLimit> known
    )
    {
        foreach (var (path, text) in files.OrderBy(file => file.Key, StringComparer.Ordinal))
        {
            var length = text.ReplaceLineEndings("\r\n").Length;
            var limit = LimitOf(path);
            var ceiling = known.SingleOrDefault(entry => entry.Path == path);
            var problems = new List<string>();

            if (length > (ceiling?.Ceiling ?? limit))
            {
                problems.Add("length");
            }

            if (ceiling is not null && length <= limit)
            {
                problems.Add("known");
            }

            if (ceiling is not null && FactorInventoryGuard.IsVagueReason(ceiling.Reason.Trim()))
            {
                problems.Add("reason");
            }

            if (ClaudeMdSplitFiles.IsDetail(path) && !IsValidDetailPath(path))
            {
                problems.Add("name");
            }

            yield return new(path, length, ceiling?.Ceiling ?? limit, problems);
        }

        foreach (var entry in known.Where(entry => !files.ContainsKey(entry.Path)))
        {
            yield return new(entry.Path, 0, entry.Ceiling, ["known"]);
        }
    }

    private static int LimitOf(string path) =>
        path == ClaudeMdSplitFiles.RootPath ? RootLimit
        : ClaudeMdSplitFiles.IsDetail(path) ? DetailLimit
        : FolderLimit;

    private static bool IsValidDetailPath(string path)
    {
        var slash = path.LastIndexOf('/');
        var name = path[(slash + 1)..];

        return slash > 0 && DetailName.IsMatch(name) && name != "CLAUDE.local.md";
    }
}

/// <summary>上限を超えている既知のファイル</summary>
/// <param name="Path">ルートからの相対パス</param>
/// <param name="Ceiling">字数の天井（これを超えて増やさない）</param>
/// <param name="Reason">上限を超えている理由</param>
internal sealed record ClaudeMdKnownLimit(string Path, int Ceiling, string Reason);

/// <summary>字数を測ったファイル 1 つ</summary>
/// <param name="Path">ルートからの相対パス</param>
/// <param name="Length">字数</param>
/// <param name="Limit">上限（既知なら天井）</param>
/// <param name="Problems">問題の種類（length・known・reason・name）</param>
internal sealed record ClaudeMdFileSize(
    string Path,
    int Length,
    int Limit,
    IReadOnlyList<string> Problems
)
{
    /// <summary>照合の報告に出す名指し</summary>
    public string Describe() =>
        Problems.Count == 0
            ? $"{Path} {Length} 字"
            : $"{Path} {Length} 字（上限 {Limit}）{string.Join("・", Problems)}";
}

/// <summary>フォルダの索引と詳細のファイルの見出しの対を読む</summary>
/// <remarks>
/// 索引は <see cref="ClaudeMdIndexLines.IndexHeading"/> の節（ルートと同じ見出し・同じ書き方）。索引の行の
/// <c>`フォルダ/CLAUDE.話題.md`「見出し」「見出し」</c> を、指す見出しとして読む。
/// </remarks>
internal static class ClaudeMdSplitFiles
{
    /// <summary>ルートの CLAUDE.md のパス</summary>
    internal const string RootPath = "CLAUDE.md";

    private const string EntryPrefix = "入口 ";

    private static readonly Regex Pointer = new(
        @"`([^`\s]+/CLAUDE(?:\.[^`\s/]+)?\.md)`(?:「([^」]+)」)*",
        RegexOptions.CultureInvariant
    );

    /// <summary>詳細のファイルか（<c>CLAUDE.話題.md</c>）</summary>
    /// <param name="path">ルートからの相対パス</param>
    internal static bool IsDetail(string path) => path[(path.LastIndexOf('/') + 1)..] != RootPath;

    /// <summary>索引を読む CLAUDE.md（索引の見出しを持つものと、詳細のファイルを持つフォルダのもの。パスの序数順）</summary>
    /// <remarks>詳細のファイルを持つのに CLAUDE.md が無いフォルダは例外（詳細だけが残って見えなくなるのを止める）。</remarks>
    /// <param name="files">全 CLAUDE.md と詳細のファイル（ルートからの相対パス → 本文）</param>
    internal static IReadOnlyList<string> IndexPaths(IReadOnlyDictionary<string, string> files)
    {
        var withHeading = files
            .Where(file =>
                !IsDetail(file.Key)
                && file.Value.ReplaceLineEndings("\n")
                    .Split('\n')
                    .Contains(ClaudeMdIndexLines.IndexHeading)
            )
            .Select(file => file.Key);
        var paths = withHeading
            .Concat(files.Keys.Where(IsDetail).Select(IndexOf))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        var missing = paths.Where(path => !files.ContainsKey(path)).ToList();

        return missing.Count == 0
            ? paths
            : throw new InvalidOperationException(
                $"詳細のファイルを持つフォルダに CLAUDE.md が無い: {string.Join("・", missing)}"
            );
    }

    /// <summary>詳細のファイルとその見出し（ファイルの題の <c># </c> を除く）と、索引を持つフォルダの入口（照合の正本）</summary>
    /// <param name="files">全 CLAUDE.md と詳細のファイル（ルートからの相対パス → 本文）</param>
    internal static IReadOnlyList<string> DetailHeadings(
        IReadOnlyDictionary<string, string> files
    ) =>
        [
            .. files
                .Where(file => IsDetail(file.Key))
                .SelectMany(file =>
                    Headings(file.Value)
                        .Select(heading => Describe(file.Key, heading))
                        .Prepend(file.Key)
                ),
            .. IndexPaths(files).Where(path => path != RootPath).Select(path => EntryPrefix + path),
        ];

    /// <summary>索引が指す同じフォルダの詳細のファイルと見出しと、ルートの索引の入口の行が指す CLAUDE.md（照合の写し。重なりは 1 つ）</summary>
    /// <remarks>
    /// 入口の行は、フォルダの CLAUDE.md を見出しを付けずに指すルートの索引の行。見出しを付けた行は 1 つの規則の行き先なので、
    /// 領域の入口に数えない（入口の行を消しても、ほかの領域の行 1 つが指すだけで通るのを止める）。索引を持たないフォルダへの入口は数えない。
    /// </remarks>
    /// <param name="files">全 CLAUDE.md と詳細のファイル（ルートからの相対パス → 本文）</param>
    internal static IReadOnlyList<string> IndexedHeadings(IReadOnlyDictionary<string, string> files)
    {
        var indexes = IndexPaths(files);
        var result = new List<string>();

        foreach (var index in indexes)
        {
            var pointers = ClaudeMdIndexLines
                .Parse(index, files[index])
                .SelectMany(line => Pointer.Matches(line.Text));

            foreach (var pointer in pointers)
            {
                var path = pointer.Groups[1].Value;
                var headings = pointer.Groups[2].Captures.Select(capture => capture.Value).ToList();

                if (IsDetail(path) && IndexOf(path) == index)
                {
                    result.Add(path);
                    result.AddRange(headings.Select(heading => Describe(path, heading)));
                }
                else if (index == RootPath && headings.Count == 0 && indexes.Contains(path))
                {
                    result.Add(EntryPrefix + path);
                }
            }
        }

        return [.. result.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>食い違いを「詳細だけ: …」「索引だけ: …」の並びで返す（自己検査の写し）</summary>
    /// <param name="files">合成のファイル（パス → 本文）</param>
    internal static IReadOnlyList<string> HeadingProblems(IReadOnlyDictionary<string, string> files)
    {
        var details = DetailHeadings(files).ToList();
        var indexed = IndexedHeadings(files).ToList();

        foreach (var heading in indexed.ToList())
        {
            if (details.Remove(heading))
            {
                indexed.Remove(heading);
            }
        }

        return
        [
            .. details.Select(heading => $"詳細だけ: {heading}"),
            .. indexed.Select(heading => $"索引だけ: {heading}"),
        ];
    }

    private static string IndexOf(string path) => path[..(path.LastIndexOf('/') + 1)] + RootPath;

    private static string Describe(string path, string heading) => $"{path}「{heading}」";

    /// <summary>コードの囲みの外の、題（<c># </c>）でない見出し</summary>
    private static IEnumerable<string> Headings(string text)
    {
        var inFence = false;

        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (!inFence && Regex.Match(line, @"^#{2,6}\s+(.*\S)") is { Success: true } match)
            {
                yield return match.Groups[1].Value;
            }
        }
    }
}

/// <summary>CLAUDE.md の字数と、索引と詳細の見出しの対の自己検査の合成の入力</summary>
/// <remarks>
/// 字数は上限の定数から作らず数値で書く（定数から作ると、上限を緩めたときに入力も一緒に伸びて赤にならない）。
/// 上限を変えるときは、ここの数値も一緒に直す。
/// </remarks>
internal static class ClaudeMdSplitProbes
{
    private const string Reason = "合成の入力で、天井の判定を確かめるための既知";

    /// <summary>合成の既知の一覧</summary>
    internal static readonly IReadOnlyList<ClaudeMdKnownLimit> KnownLimits =
    [
        new("known-at/CLAUDE.md", 50_000, Reason),
        new("known-over/CLAUDE.md", 50_000, Reason),
        new("known-shrunk/CLAUDE.md", 50_000, Reason),
        new("known-vague/CLAUDE.md", 50_000, "後で"),
        new("known-gone/CLAUDE.md", 50_000, Reason),
    ];

    /// <summary>合成の入力で期待する字数と名前の問題（パス:種類）</summary>
    internal static readonly string[] ExpectedLimitProblems =
    [
        "CLAUDE.md:length",
        "CLAUDE.topic.md:name",
        "known-over/CLAUDE.md:length",
        "known-shrunk/CLAUDE.md:known",
        "known-vague/CLAUDE.md:reason",
        "lf/CLAUDE.md:length",
        "names/CLAUDE.Upper.md:name",
        "names/CLAUDE.local.md:name",
        "over/CLAUDE.md:length",
        "over/CLAUDE.topic.md:length",
        "known-gone/CLAUDE.md:known",
    ];

    /// <summary>字数の判定の合成のファイル</summary>
    internal static IReadOnlyDictionary<string, string> LimitFiles() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CLAUDE.md"] = Sized(72_001),
            ["CLAUDE.topic.md"] = Sized(10),
            ["at/CLAUDE.md"] = Sized(40_000),
            ["at/CLAUDE.topic-2.md"] = Sized(30_000),
            ["over/CLAUDE.md"] = Sized(40_001),
            ["over/CLAUDE.topic.md"] = Sized(30_001),
            ["lf/CLAUDE.md"] = Sized(39_999) + "\n",
            ["known-at/CLAUDE.md"] = Sized(50_000),
            ["known-over/CLAUDE.md"] = Sized(50_001),
            ["known-shrunk/CLAUDE.md"] = Sized(40_000),
            ["known-vague/CLAUDE.md"] = Sized(50_000),
            ["names/CLAUDE.Upper.md"] = Sized(10),
            ["names/CLAUDE.local.md"] = Sized(10),
        };

    /// <summary>合成の入力で期待する見出しの対の食い違い</summary>
    internal static readonly string[] ExpectedHeadingProblems =
    [
        "詳細だけ: a/CLAUDE.one.md「重なった見出し」",
        "詳細だけ: a/CLAUDE.one.md「指されない見出し」",
        "詳細だけ: a/CLAUDE.one.md「索引の外からだけ指す見出し」",
        "詳細だけ: a/CLAUDE.one.md「ほかの索引からだけ指す見出し」",
        "詳細だけ: a/CLAUDE.orphan.md",
        "詳細だけ: a/CLAUDE.orphan.md「孤児の見出し」",
        "詳細だけ: 入口 b/CLAUDE.md",
        "索引だけ: a/CLAUDE.one.md「無い見出し」",
        "索引だけ: a/CLAUDE.one.md「囲みの中の見出し」",
    ];

    /// <summary>見出しの対の合成のファイル</summary>
    /// <remarks>
    /// <c>a</c> は入口の行を持ち、<c>b</c> は見出しつきの行からだけ指される。<c>c</c> は索引を持たないので、入口の行があっても数えない。
    /// </remarks>
    internal static IReadOnlyDictionary<string, string> HeadingFiles() =>
        new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["CLAUDE.md"] = Lines(
                "# CLAUDE.md",
                "",
                "索引の外の入口は数えない：`b/CLAUDE.md`",
                "",
                "## 設計判断と不変条件の索引",
                "",
                "### 領域",
                "- **a の入口**：見えなくなる。→ `a/CLAUDE.md`",
                "- **b の 1 つの規則**：壊れる。→ `b/CLAUDE.md`「規則」",
                "- **c の入口**：索引を持たない。→ `c/CLAUDE.md`"
            ),
            ["a/CLAUDE.md"] = Lines(
                "# a",
                "",
                "前置きの名指しは数えない：`a/CLAUDE.one.md`「索引の外からだけ指す見出し」",
                "",
                "## 設計判断と不変条件の索引",
                "",
                "### 規則",
                "- **1 つめ**：壊れる。→ `a/CLAUDE.one.md`「最初の見出し」「続けて指す見出し」「重なった見出し」",
                "- **同じ見出しをもう 1 回**：壊れる。→ `a/CLAUDE.one.md`「最初の見出し」",
                "- **無い見出し**：壊れる。→ `a/CLAUDE.one.md`「無い見出し」・`a/CLAUDE.one.md`「囲みの中の見出し」"
            ),
            ["a/CLAUDE.one.md"] = Lines(
                "# a の詳細",
                "",
                "## 最初の見出し",
                "#### 続けて指す見出し",
                "## 重なった見出し",
                "## 重なった見出し",
                "## 指されない見出し",
                "## 索引の外からだけ指す見出し",
                "## ほかの索引からだけ指す見出し",
                "```powershell",
                "## 囲みの中の見出し",
                "```"
            ),
            ["a/CLAUDE.orphan.md"] = Lines("# 孤児", "", "## 孤児の見出し"),
            ["b/CLAUDE.md"] = Lines(
                "# b",
                "",
                "## 設計判断と不変条件の索引",
                "",
                "### 規則",
                "- **ほかのフォルダの詳細**：壊れる。→ `a/CLAUDE.one.md`「ほかの索引からだけ指す見出し」"
            ),
            ["c/CLAUDE.md"] = Lines("# c", "", "## 索引でない節"),
        };

    private static string Sized(int length) => new('あ', length);

    private static string Lines(params string[] lines) => string.Join("\n", lines);
}
