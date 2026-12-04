using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：テストが書く「既知の乖離」と「保守側」の名指し</summary>
/// <remarks>
/// <para>
/// テストのコメント・文字列が「既知の乖離」「既知の割り切り」「既知の制限」（英語は known divergence・known limitation）と書くとき、
/// 同じ塊に根拠の名指しを 1 つ以上書く。名指しは docs の節（<c>docs/{ファイル}.md「見出し」</c>＝見出しがファイルにちょうど 1 つあり、
/// その節〔見出しから同じか上の段の次の見出しまで・下の段の見出しを含む〕が既知の割り切りの段落か、既知の乖離の見出しを持つ）か、
/// 分岐の軸の台帳の Accepted（<c>ledger:{項目}/{軸}/{水準}</c>＝入れない水準・<c>ledger:{項目}/range/{名前}</c>＝照らす範囲に入れない名前）。
/// 名指しの無い書きぶりは、製品の誤りを正として固定していても既知の乖離に見え、修正の区切りが見落とす（6 回目の効果測定の 6XTA1）。
/// </para>
/// <para>
/// 「保守側」は、どの判断にとっての保守側かで向きが逆になる（同じ「断られるとみなす」が、前寄せでは文を先頭へ移す側、除外では
/// 項目を外す側に倒れる）。だから
/// 「保守側（前寄せ）」の形で、判断の語を正本の一覧 <see cref="ConservativeDecisions"/> から書く（6PE1）。
/// </para>
/// <para>
/// 塊は、続いたコメントの行（<c>//</c> の行どうし・1 つのドキュメントコメント・<c>/* */</c>。空の行で切る）か、1 つの文字列（<c>+</c> の連結と
/// 括弧を含む式の中の文字列のリテラルと補間の文字の部分をつないだもの）。条件コンパイルのどの分岐も読む。台帳の宣言と作らない形の宣言の
/// ファイルは範囲から外す（理由の文の指紋が減るだけの写しに載っており、書き換えると写しを失う。宣言の範囲は根拠の範囲の照合が受ける）。
/// </para>
/// </remarks>
internal static partial class SourceRules
{
    /// <summary>既知の乖離の名指しの規則が守ること</summary>
    private const string KnownDivergenceBecause =
        "テストが既知の乖離・既知の割り切り・既知の制限と書くときは、同じ塊に docs の節か台帳の Accepted を名指す（名指しの無い書きぶりは製品の誤りを正として固定しうる）";

    /// <summary>保守側の判断の規則が守ること</summary>
    private const string ConservativeSideBecause =
        "テストが保守側と書くときは、どの判断にとっての保守側かを「保守側（判断）」の形で書く（判断で向きが逆になる）";

    /// <summary>既知の乖離を表す語（英語は大文字小文字を区別しない・複数形を含む）</summary>
    internal static IReadOnlyList<string> KnownDivergenceWords { get; } =
    ["既知の乖離", "既知の割り切り", "既知の制限", "known divergence", "known limitation"];

    /// <summary>保守側の判断の語の正本の一覧</summary>
    internal static IReadOnlyList<string> ConservativeDecisions { get; } =
    ["前寄せ", "除外", "警告", "名指し", "取込", "断り", "外し直し"];

    /// <summary>docs の節の名指し（<c>docs/{ファイル}.md「見出し」</c>）</summary>
    private static readonly Regex DocsNamingPattern = new(
        "(?<path>docs/[A-Za-z0-9._/-]+\\.md)「(?<heading>[^「」\\n]+)」",
        RegexOptions.CultureInvariant
    );

    /// <summary>台帳の名指し（<c>ledger:{項目}/{軸}/{水準}</c>・<c>ledger:{項目}/range/{名前}</c>）</summary>
    private static readonly Regex LedgerNamingPattern = new(
        "ledger:(?<item>[A-Za-z0-9-]+)/(?<axis>[A-Za-z0-9-]+)/(?<level>[A-Za-z0-9._-]+)",
        RegexOptions.CultureInvariant
    );

    /// <summary>保守側の後ろの判断の語（<c>（前寄せ）</c>・<c>（除外・警告）</c>）</summary>
    private static readonly Regex ConservativeSidePattern = new(
        "保守側(?:（(?<decision>[^（）]*)）)?",
        RegexOptions.CultureInvariant
    );

    /// <summary>docs の節の名指しの判定の覚え（相対パスと見出し → 問題。問題が無ければ null）</summary>
    private static readonly ConcurrentDictionary<string, string?> DocsNamingProblems = new(
        StringComparer.Ordinal
    );

    /// <summary>規則の範囲（tests/ の C# から、生成物・宣言のファイル・この規則とその自己検査を外す）</summary>
    private static SourceScope ClaimScope =>
        SourceFiles
            .Enumerate("tests")
            .Select(file => file.AreaRelativePath)
            .Where(path =>
                NotGeneratedGuard.IsDeclarationFileName(Path.GetFileName(path))
                || BranchAxisLedgerChecks.IsDeclarationFileName(Path.GetFileName(path))
            )
            .Order(StringComparer.Ordinal)
            .Aggregate(
                ExceptGenerated(SourceScope.Under("tests"))
                    .Except(
                        "QuickER.Tests/TestSupport/Guards/SourceRules.Claims.cs",
                        "規則そのものは語と名指しの形を定義として書く"
                    )
                    .Except(
                        "QuickER.Tests/TestSupport/Guards/SourceRuleProbes.Claims.cs",
                        "規則の自己検査は拾う形と拾わない形を合成のソースとして書く"
                    ),
                (scope, path) =>
                    scope.Except(
                        path,
                        "台帳と作らない形の宣言の理由の文は減るだけの写しの指紋に載り、根拠の範囲の照合（EvidenceScopes.ClaimProblems）が受ける"
                    )
            );

    private static IEnumerable<SourceRule> Claims() =>
        [
            SourceRule.Forbid(
                "known-divergence-named",
                KnownDivergenceBecause,
                ClaimScope,
                GuardFinder.File(GuardReader.Tokens, FindUnnamedKnownDivergences),
                new GuardKnown(
                    "tests/QuickER.Tests.Integration/Dialects/DialectTypeRealDbRows.cs",
                    "known divergence に名指しが無い",
                    1,
                    "docs の見出しを DocsBasis の引数（ファイル名・英語の見出し・日本語の見出し）で名指す実 DB の表（英語の見出しの文字列そのものが語を含み、名指しの形が「パス「見出し」」と違う）"
                ),
                new GuardKnown(
                    "tests/QuickER.Tests.Integration/Dialects/DialectTypeRealDbRows.cs",
                    "既知の乖離 に名指しが無い",
                    1,
                    "同じ DocsBasis の呼び出しの日本語の見出しの引数（見出しの文字列そのものが語を含む）"
                ),
                new GuardKnown(
                    "tests/QuickER.Tests/Provider/DialectDdlRows.Coverage.Names.cs",
                    "既知の割り切り に名指しが無い",
                    1,
                    "行の説明が src/QuickER.Provider.Sqlite/CLAUDE.md の節を名指し、その見出しそのものが語（再構築の一時表をスキーマ修飾名の表と同じスキーマに置く設計で、利用者向けの docs に名指せる節が無い）"
                )
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindKnownDivergenceBlocks),
                    60,
                    "既知の乖離の語を持つ塊"
                ),
            },
            SourceRule.Forbid(
                "conservative-side-names-decision",
                ConservativeSideBecause,
                ClaimScope,
                GuardFinder.File(GuardReader.Tokens, FindConservativeSidesWithoutDecision)
            ) with
            {
                Floor = new(
                    GuardFinder.File(GuardReader.Tokens, FindConservativeSides),
                    20,
                    "保守側の語"
                ),
            },
        ];

    /// <summary>既知の乖離の語を持ち、正しい名指しを 1 つも持たない塊（何かは最初の語・行は塊の最初の行）</summary>
    private static IEnumerable<GuardFinding> FindUnnamedKnownDivergences(GuardFile file)
    {
        foreach (var block in ClaimBlocks(file))
        {
            var word = FirstKnownDivergenceWord(block.Text);

            if (word is null || HasValidNaming(block.Text))
            {
                continue;
            }

            yield return new GuardFinding($"{word} に名指しが無い", block.Line);
        }
    }

    /// <summary>既知の乖離の語を持つ塊の全部（空振りの検知の候補）</summary>
    private static IEnumerable<GuardFinding> FindKnownDivergenceBlocks(GuardFile file) =>
        ClaimBlocks(file)
            .Where(block => FirstKnownDivergenceWord(block.Text) is not null)
            .Select(block => new GuardFinding("既知の乖離の語", block.Line));

    /// <summary>判断の語の無い「保守側」（行は塊の中の行。文字列の塊は塊の最初の行）</summary>
    private static IEnumerable<GuardFinding> FindConservativeSidesWithoutDecision(GuardFile file) =>
        ConservativeSides(file)
            .Where(side => !side.Named)
            .Select(side => new GuardFinding("保守側（判断の語が無い）", side.Line));

    /// <summary>「保守側」の全部（空振りの検知の候補）</summary>
    private static IEnumerable<GuardFinding> FindConservativeSides(GuardFile file) =>
        ConservativeSides(file).Select(side => new GuardFinding("保守側", side.Line));

    /// <summary>塊の中の「保守側」と、判断の語が正本の一覧から書いてあるか</summary>
    private static IEnumerable<(int Line, bool Named)> ConservativeSides(GuardFile file)
    {
        foreach (var block in ClaimBlocks(file))
        {
            foreach (Match match in ConservativeSidePattern.Matches(block.Text))
            {
                var decision = match.Groups["decision"];
                var named =
                    decision.Success
                    && decision.Value.Length > 0
                    && decision
                        .Value.Split('・')
                        .All(word => ConservativeDecisions.Contains(word, StringComparer.Ordinal));
                var line = block.LinesFollowText
                    ? block.Line + block.Text.AsSpan(0, match.Index).Count('\n')
                    : block.Line;

                yield return (line, named);
            }
        }
    }

    /// <summary>本文の最初の既知の乖離の語（日本語は序数・英語は大文字小文字を無視）。無ければ null</summary>
    internal static string? FirstKnownDivergenceWord(string text) =>
        KnownDivergenceWords
            .Select(word =>
                (
                    Word: word,
                    Index: text.IndexOf(
                        word,
                        word[0] < 0x80
                            ? StringComparison.OrdinalIgnoreCase
                            : StringComparison.Ordinal
                    )
                )
            )
            .Where(found => found.Index >= 0)
            .OrderBy(found => found.Index)
            .Select(found => found.Word)
            .FirstOrDefault();

    /// <summary>本文が正しい名指しを 1 つ以上持つか（docs の節か台帳の Accepted）</summary>
    private static bool HasValidNaming(string text)
    {
        var plain = text.Replace("<c>", "", StringComparison.Ordinal)
            .Replace("</c>", "", StringComparison.Ordinal)
            .Replace("`", "", StringComparison.Ordinal);

        return DocsNamingPattern
                .Matches(plain)
                .Any(match =>
                    DocsNamingProblem(match.Groups["path"].Value, match.Groups["heading"].Value)
                        is null
                )
            || LedgerNamingPattern
                .Matches(plain)
                .Any(match =>
                    LedgerNamingProblem(
                        match.Groups["item"].Value,
                        match.Groups["axis"].Value,
                        match.Groups["level"].Value
                    )
                        is null
                );
    }

    /// <summary>docs の節の名指しの問題（無ければ null）</summary>
    /// <param name="path">リポジトリの相対パス</param>
    /// <param name="heading">見出し</param>
    internal static string? DocsNamingProblem(string path, string heading) =>
        DocsNamingProblems.GetOrAdd(
            path + "「" + heading + "」",
            _ => ComputeDocsNamingProblem(SourceFiles.RepositoryRoot, path, heading)
        );

    /// <summary>docs の節の名指しの問題を求める（無ければ null）</summary>
    /// <param name="repositoryRoot">リポジトリの根</param>
    /// <param name="path">リポジトリの相対パス</param>
    /// <param name="heading">見出し</param>
    internal static string? ComputeDocsNamingProblem(
        string repositoryRoot,
        string path,
        string heading
    )
    {
        var full = Path.Combine(repositoryRoot, path);

        if (!File.Exists(full))
        {
            return $"{path} が無い";
        }

        var lines = File.ReadAllLines(full);
        var headings = lines
            .Select((line, index) => (Line: line, Index: index))
            .Where(entry => HeadingLevel(entry.Line) > 0)
            .ToList();
        var matches = headings
            .Where(entry =>
                string.Equals(entry.Line.TrimStart('#').Trim(), heading, StringComparison.Ordinal)
            )
            .ToList();

        if (matches.Count != 1)
        {
            return matches.Count == 0
                ? $"{path} に見出し「{heading}」が無い"
                : $"{path} の見出し「{heading}」が {matches.Count} つある（ちょうど 1 つの見出しを名指す）";
        }

        var start = matches[0].Index;
        var level = HeadingLevel(lines[start]);
        var end = headings
            .Where(entry => entry.Index > start && HeadingLevel(entry.Line) <= level)
            .Select(entry => entry.Index)
            .DefaultIfEmpty(lines.Length)
            .First();

        for (var index = start; index < end; index++)
        {
            var line = lines[index];

            if (
                (HeadingLevel(line) > 0 && FirstKnownDivergenceWord(line) is not null)
                || line.Contains("**既知の割り切り**", StringComparison.Ordinal)
                || line.Contains("**Known limitation", StringComparison.Ordinal)
            )
            {
                return null;
            }
        }

        return $"{path}「{heading}」の節に既知の割り切りの段落も既知の乖離の見出しも無い";
    }

    /// <summary>Markdown の見出しの段（見出しでなければ 0）</summary>
    private static int HeadingLevel(string line)
    {
        var level = 0;

        while (level < line.Length && line[level] == '#')
        {
            level++;
        }

        return level > 0 && level < line.Length && line[level] == ' ' ? level : 0;
    }

    /// <summary>台帳の名指しの問題（無ければ null）</summary>
    /// <param name="item">項目の Id</param>
    /// <param name="axis">軸の Id か <c>range</c></param>
    /// <param name="level">水準の Id か照らす範囲の名前</param>
    internal static string? LedgerNamingProblem(string item, string axis, string level) =>
        LedgerNamingProblem(BranchAxisLedgerEntries.Items, item, axis, level);

    /// <summary>台帳の名指しの問題（無ければ null）</summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="item">項目の Id</param>
    /// <param name="axis">軸の Id か <c>range</c></param>
    /// <param name="level">水準の Id か照らす範囲の名前</param>
    internal static string? LedgerNamingProblem(
        IReadOnlyList<BranchAxisItem> items,
        string item,
        string axis,
        string level
    )
    {
        var found = items.FirstOrDefault(candidate => candidate.Id == item);

        if (found is null)
        {
            return $"台帳に項目 {item} が無い";
        }

        var reason =
            axis == "range"
                ? found.RangeExclusions.FirstOrDefault(excluded => excluded.Target == level)?.Reason
                : found
                    .Answers.Where(answer => answer.Axis == axis)
                    .SelectMany(answer => answer.Excluded ?? [])
                    .FirstOrDefault(excluded => excluded.Level == level)
                    ?.Reason;

        return reason is null ? $"台帳の {item}/{axis}/{level} が無い"
            : reason.Kind != LevelReasonKind.Accepted
                ? $"台帳の {item}/{axis}/{level} が Accepted でない"
            : null;
    }

    /// <summary>
    /// ファイルの塊（コメントの塊と文字列の塊）。<c>LinesFollowText</c> は本文の改行がファイルの行と一致するか（コメントの塊だけ）
    /// </summary>
    private static IEnumerable<(string Text, int Line, bool LinesFollowText)> ClaimBlocks(
        GuardFile file
    ) => [.. CommentBlocks(file), .. StringBlocks(file)];

    /// <summary>コメントの塊（全組み合わせの構文木で、同じ塊は 1 回だけ）</summary>
    /// <remarks>
    /// <para>
    /// トークンは組み合わせごとの構文木を全部歩く（<see cref="GuardFile.Tokens"/> を使わない）。<see cref="GuardFile.Tokens"/> は種類・範囲・文字が同じトークンを
    /// 最初の組み合わせの 1 つにまとめるので、コメントだけの外れる分岐（<c>#if</c> の中にトークンが無い）は、そのコメントを持つ組み合わせのトークンが
    /// まとめて捨てられて読まれない。同じ塊は始まりの位置で 1 回だけにする。
    /// </para>
    /// </remarks>
    private static IEnumerable<(string Text, int Line, bool LinesFollowText)> CommentBlocks(
        GuardFile file
    )
    {
        var seen = new HashSet<int>();

        foreach (var token in file.Variants.SelectMany(tree => tree.GetRoot().DescendantTokens()))
        {
            foreach (var list in new[] { token.LeadingTrivia, token.TrailingTrivia })
            {
                var text = new StringBuilder();
                var start = -1;
                var line = 0;
                var newlines = 0;

                foreach (var trivia in list)
                {
                    if (IsComment(trivia))
                    {
                        if (start < 0)
                        {
                            start = trivia.SpanStart;
                            line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        }

                        text.Append(trivia.ToFullString());
                        newlines = 0;
                    }
                    else if (trivia.IsKind(SyntaxKind.EndOfLineTrivia))
                    {
                        newlines++;

                        if (newlines >= 2 && start >= 0)
                        {
                            if (seen.Add(start))
                            {
                                yield return (text.ToString(), line, true);
                            }

                            text.Clear();
                            start = -1;
                        }
                        else if (start >= 0)
                        {
                            text.Append('\n');
                        }
                    }
                    else if (!trivia.IsKind(SyntaxKind.WhitespaceTrivia))
                    {
                        if (start >= 0 && seen.Add(start))
                        {
                            yield return (text.ToString(), line, true);
                        }

                        text.Clear();
                        start = -1;
                        newlines = 0;
                    }
                }

                if (start >= 0 && seen.Add(start))
                {
                    yield return (text.ToString(), line, true);
                }
            }
        }
    }

    /// <summary>文字列の塊（全組み合わせの構文木で、同じ塊は 1 回だけ）</summary>
    private static IEnumerable<(string Text, int Line, bool LinesFollowText)> StringBlocks(
        GuardFile file
    )
    {
        var seen = new HashSet<(int, int)>();

        foreach (var token in file.Tokens)
        {
            if (!IsStringText(token) || token.Parent is null)
            {
                continue;
            }

            SyntaxNode unit = token.Parent is InterpolatedStringTextSyntax interpolated
                ? interpolated.Parent ?? interpolated
                : token.Parent;

            while (
                unit.Parent
                    is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression }
                        or ParenthesizedExpressionSyntax
            )
            {
                unit = unit.Parent;
            }

            if (!seen.Add((unit.SpanStart, unit.Span.Length)))
            {
                continue;
            }

            var text = string.Concat(
                unit.DescendantTokens().Where(IsStringText).Select(inner => inner.ValueText)
            );

            yield return (text, GuardFile.LineOf(unit), false);
        }
    }

    /// <summary>文字列のリテラルか補間の文字の部分のトークンか</summary>
    private static bool IsStringText(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken)
        || token.IsKind(SyntaxKind.InterpolatedStringTextToken)
        || token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.Utf8StringLiteralToken);
}
