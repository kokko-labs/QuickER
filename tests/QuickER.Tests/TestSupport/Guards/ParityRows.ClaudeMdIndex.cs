using System.IO;
using System.Text;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：ClaudeMdIndex（ルートの CLAUDE.md の「設計判断と不変条件の索引」の行の字数と書き方）</summary>
/// <remarks>
/// 正本＝索引のすべての行（と書式の違反の行）・写し＝上限を満たす行・比べ方 Multiset。違反した行は「正本だけにある」として、
/// 行・先頭・測った値で名指しされる（<c>changelog-unreleased-entries-within-limits</c> と同じ形）。
/// 自己検査の行は、合成の CLAUDE.md で期待する違反の並び（正本）と、読み取りが返す違反の並び（写し）を比べる。
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> ClaudeMdIndex() =>
        [
            new(
                "claude-md-index-lines-within-limits",
                "ルートの CLAUDE.md の索引の行は「- **何を守るか**：壊すと何が起きるか。→ 詳細の場所」の 1 行で、上限の字数に収まり、"
                    + "ガード（「ガード：」）を書かない（ルートは要求のたびに読まれるので、ガードの一覧と細目は詳細の CLAUDE.md に書く。"
                    + "文章だけの規則では、不変条件を足すたびに 1 行が伸び続ける）",
                ParityCompare.Multiset,
                () => ClaudeMdIndexLines.DescribeAll(ClaudeMdIndexLines.ReadRoot()),
                () => ClaudeMdIndexLines.DescribeWithinLimits(ClaudeMdIndexLines.ReadRoot())
            )
            {
                // 索引は 30 を超える節に 370 行ほどある。読み取りが空振りしていないことを示す下限
                MinimumCanon = 300,
            },
            new(
                "claude-md-index-limits-probe",
                "自己検査の行：合成の CLAUDE.md で、601 字の行・「ガード：」を含む行・折り返した続きの行・太字で始まらない行を名指しし、"
                    + "600 字の行・索引の前置きの段落・索引の外の長い行と「ガード：」・次の「## 」の節の行を通す",
                ParityCompare.Sequence,
                () => ClaudeMdIndexProbes.Expected,
                () => ClaudeMdIndexLines.ViolationKeys(ClaudeMdIndexProbes.Text())
            )
            {
                MinimumCanon = 5,
            },
        ];
}

/// <summary>ルートの CLAUDE.md の索引の行を読み、字数と書き方を上限と照らす</summary>
/// <remarks>
/// 上限の 600 字は、ガードを外して細目を詳細の側へ任せた後の分布（90% 点 372 字・95% 点 455 字・最大 600 字）から決めた。
/// 90% 点の約 1.6 倍で、外れ値だった 8 行（631〜931 字）を詳細の側へ寄せて収めた値。
/// </remarks>
internal static class ClaudeMdIndexLines
{
    /// <summary>索引の行の字数の上限</summary>
    internal const int LineLimit = 600;

    /// <summary>索引の節の見出し</summary>
    internal const string IndexHeading = "## 設計判断と不変条件の索引";

    private const string ItemPrefix = "- **";
    private const string GuardLabel = "ガード：";
    private const int HeadLength = 40;

    /// <summary>ルートの CLAUDE.md の本文</summary>
    internal static string ReadRoot() =>
        File.ReadAllText(Path.Combine(LicenseDocumentParityTests.Root, "CLAUDE.md"), Encoding.UTF8);

    /// <summary>索引のすべての行と書式の違反の行の名指し（照合の正本）</summary>
    internal static IReadOnlyList<string> DescribeAll(string text) =>
        [.. Parse(text).Select(line => line.Describe())];

    /// <summary>索引の、上限を満たす行の名指し（照合の写し）</summary>
    internal static IReadOnlyList<string> DescribeWithinLimits(string text) =>
        [.. Parse(text).Where(line => line.Problems.Count == 0).Select(line => line.Describe())];

    /// <summary>合成の CLAUDE.md の違反を「行:種類」の並びで返す（自己検査の写し）</summary>
    internal static IReadOnlyList<string> ViolationKeys(string text) =>
        [
            .. Parse(text)
                .Where(line => line.Problems.Count > 0)
                .Select(line => $"{line.Line}:{string.Join("+", line.Problems)}"),
        ];

    /// <summary>索引（見出しの次の行から、次の <c>## </c> で始まる行の前まで）の行を読む</summary>
    /// <remarks>
    /// 読むのは最初の領域の見出し（<c>### </c>）より後ろの、空行・見出し以外の行。<c>- **</c> で始まらない行は書式の違反
    /// （2 行目へ折り返した続きの行や下の箇条で 1 行の上限を素通りしないため）。最初の領域の見出しの前の前置きの段落は読まない。
    /// 索引の見出しが無ければ例外（読み取りの失敗を空の索引として通さない）。
    /// </remarks>
    internal static IReadOnlyList<ClaudeMdIndexLine> Parse(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var start = Array.FindIndex(lines, line => line == IndexHeading);

        if (start < 0)
        {
            throw new InvalidOperationException(
                $"CLAUDE.md に索引の見出し「{IndexHeading}」が見つからない"
            );
        }

        var result = new List<ClaudeMdIndexLine>();
        var inSection = false;

        for (var index = start + 1; index < lines.Length; index++)
        {
            var line = lines[index];

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                inSection = true;
                continue;
            }

            if (!inSection || line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            result.Add(Measure(index + 1, line));
        }

        return result;
    }

    private static ClaudeMdIndexLine Measure(int lineNumber, string line)
    {
        var problems = new List<string>();

        if (!line.StartsWith(ItemPrefix, StringComparison.Ordinal))
        {
            problems.Add("format");
        }

        if (line.Contains(GuardLabel, StringComparison.Ordinal))
        {
            problems.Add("guard");
        }

        if (line.Length > LineLimit)
        {
            problems.Add("length");
        }

        return new(lineNumber, Head(line), line.Length, problems);
    }

    private static string Head(string text) =>
        text.Length <= HeadLength ? text : text[..HeadLength] + "…";
}

/// <summary>索引の行 1 つ</summary>
/// <param name="Line">行（1 始まり）</param>
/// <param name="Head">行の先頭</param>
/// <param name="Length">行の字数</param>
/// <param name="Problems">違反の種類（format・guard・length）</param>
internal sealed record ClaudeMdIndexLine(
    int Line,
    string Head,
    int Length,
    IReadOnlyList<string> Problems
)
{
    /// <summary>照合の報告に出す名指し</summary>
    public string Describe() =>
        Problems.Count == 0
            ? $"CLAUDE.md:{Line}「{Head}」{Length} 字"
            : $"CLAUDE.md:{Line}「{Head}」{Length} 字（上限 {ClaudeMdIndexLines.LineLimit}）{string.Join("・", Problems)}";
}

/// <summary>索引の行の長さのガードの自己検査の合成の入力</summary>
/// <remarks>
/// 行の長さは上限の定数から作らず数値で書く（定数から作ると、上限を緩めたときに入力も一緒に伸びて赤にならない）。
/// 上限を変えるときは、ここの数値と期待の並びも一緒に直す。
/// </remarks>
internal static class ClaudeMdIndexProbes
{
    /// <summary>合成の入力で期待する違反（行:種類）</summary>
    internal static readonly string[] Expected =
    [
        "10:length",
        "11:guard",
        "12:format",
        "13:format",
        "14:guard+length",
    ];

    /// <summary>合成の CLAUDE.md（行の番号は期待の並びと対）</summary>
    internal static string Text() =>
        Lines(
            "# CLAUDE.md",
            "",
            Padded("- 索引の外の長い行で、ガード：を含む。", 700, 'あ'),
            "",
            "## 設計判断と不変条件の索引",
            "",
            Padded("前置きの段落は読まない。", 700, 'い'),
            "",
            "### 領域",
            Padded("- **601 字の行**：壊れる。→ 詳細", 601, 'う'),
            "- **ガードを書いた行**：壊れる。ガード：`SomeTests`。→ 詳細",
            "  2 行目へ折り返した続きの行",
            "- 太字で始まらない行",
            Padded("- **2 つの違反**：壊れる。ガード：`SomeTests`。", 601, 'え'),
            Padded("- **600 字の行**：壊れる。→ 詳細", 600, 'お'),
            "",
            "## コーディング規約",
            "",
            Padded("- 次の節の長い行で、ガード：を含む。", 700, 'か')
        );

    private static string Lines(params string[] lines) => string.Join("\n", lines);

    /// <summary>行の字数がちょうど <paramref name="length"/> になるまで <paramref name="fill"/> で埋める</summary>
    private static string Padded(string prefix, int length, char fill) =>
        prefix.Length >= length
            ? throw new ArgumentException($"合成の行の前置きが長すぎる: {prefix}", nameof(prefix))
            : prefix + new string(fill, length - prefix.Length);
}
