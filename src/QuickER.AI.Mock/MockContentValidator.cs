using System.Text.RegularExpressions;

namespace QuickER.AI.Mock;

/// <summary>
/// 画面 HTML・共有 CSS に対する軽量な機械検証。オフライン完結・共有 CSS・リンク整合の規約逸脱を検知する
/// </summary>
/// <remarks>
/// 返す診断は<b>すべて警告（英語文字列）で保存は拒否しない</b>。正規表現ベースの単純検出で、
/// HTML パーサは導入しない（過剰検出は許容）。空/非 HTML の拒否は呼び出し側（<see cref="MockFolderStore"/>）の責務。
/// </remarks>
public static class MockContentValidator
{
    /// <summary>src= / href= 属性内の絶対 URL（http/https）</summary>
    private static readonly Regex ExternalAttributeUrl = new(
        "(?:src|href)\\s*=\\s*[\"']?\\s*(https?://[^\"'\\s>]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>CSS の url(...) 内の絶対 URL（@import url(...) も含む）</summary>
    private static readonly Regex ExternalCssUrl = new(
        "url\\(\\s*[\"']?\\s*(https?://[^\"')\\s]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>@import "..."（url() を伴わない形）内の絶対 URL</summary>
    private static readonly Regex ExternalImportUrl = new(
        "@import\\s+[\"'](https?://[^\"']+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>style.css への link 参照</summary>
    private static readonly Regex StylesheetLink = new(
        "href\\s*=\\s*[\"'][^\"']*style\\.css[\"']",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>
    /// 画面 HTML を検証し警告一覧を返す。外部参照・未解決リンク・単一 HTML で移れない書き方・遷移宣言のリンク欠落・
    /// 共有 CSS 未参照を検知する
    /// </summary>
    /// <param name="file">検証対象の画面ファイル名</param>
    /// <param name="html">画面 HTML 全体</param>
    /// <param name="transitions">この画面を起点として宣言された遷移（To は「予告済み」リンクとして扱う）</param>
    /// <param name="knownScreenFiles">既知の画面ファイル名集合（保存後のフォルダ内 HTML ＋マニフェスト宣言）</param>
    /// <param name="declaredTransitionTargets">
    /// マニフェストのすべての遷移の To（他の画面が宣言したものを含む・保存後の状態）。リンク先の検査でだけ
    /// 「予告済み」として扱う（共通のナビゲーションから、まだ作っていない画面へリンクしても、どこかの画面で
    /// 遷移を宣言していれば警告しない）。遷移宣言と実装の乖離を見る後段の検査には使わない。
    /// 省略時は空（この画面自身の遷移だけを予告として扱う）
    /// </param>
    /// <returns>英語の警告文字列一覧（問題なしなら空）</returns>
    public static IReadOnlyList<string> ValidateScreen(
        string file,
        string html,
        IReadOnlyList<MockTransition> transitions,
        IReadOnlyCollection<string> knownScreenFiles,
        IReadOnlyCollection<string>? declaredTransitionTargets = null
    )
    {
        var warnings = new List<string>();

        // 外部参照（オフライン完結の規約違反）
        warnings.AddRange(DetectExternalReferences(html));

        // 予告済みリンク先の集合（既知画面 ∪ マニフェスト全体の遷移 To ∪ この画面の遷移 To ∪ 自分自身）を
        // 大文字小文字無視で組む
        var known = new HashSet<string>(knownScreenFiles, StringComparer.OrdinalIgnoreCase)
        {
            file,
        };

        foreach (var target in declaredTransitionTargets ?? Array.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(target))
            {
                known.Add(target);
            }
        }

        foreach (var transition in transitions)
        {
            if (!string.IsNullOrWhiteSpace(transition.To))
            {
                known.Add(transition.To);
            }
        }

        // HTML 内リンク先の実在チェック（既知にも予告にも無ければ前方参照の取りこぼしとして警告）
        var linkedTargets = ExtractHtmlLinkTargets(html);

        foreach (var target in linkedTargets)
        {
            if (!known.Contains(target))
            {
                warnings.Add(
                    $"Link target '{target}' does not exist as a screen and is not declared in the manifest or transitions."
                );
            }
        }

        foreach (var target in FindUnmovableTargets(html, known))
        {
            warnings.Add(
                $"The single-file HTML export cannot follow this reference to '{target}'. "
                    + "Write it as a quoted href (or location.href = \"...\" in a script) without joining strings."
            );
        }

        // 遷移宣言の To が、既存画面にも HTML 内リンクにも無ければ警告（宣言と実装の乖離）
        var linkedSet = new HashSet<string>(linkedTargets, StringComparer.OrdinalIgnoreCase);
        var existingScreens = new HashSet<string>(
            knownScreenFiles,
            StringComparer.OrdinalIgnoreCase
        );

        foreach (var transition in transitions)
        {
            if (string.IsNullOrWhiteSpace(transition.To))
            {
                continue;
            }

            if (!existingScreens.Contains(transition.To) && !linkedSet.Contains(transition.To))
            {
                warnings.Add(
                    $"Transition target '{transition.To}' is neither an existing screen nor linked from the HTML."
                );
            }
        }

        // 共有 CSS の参照が無ければ規約逸脱として警告
        if (!StylesheetLink.IsMatch(html))
        {
            warnings.Add(
                $"The screen does not reference the shared stylesheet ('{MockManifest.StylesheetFileName}')."
            );
        }

        return warnings;
    }

    /// <summary>
    /// 保存した画面のスクリプトが最上位で宣言した名前のうち、ほかの画面と単一 HTML でぶつかる物の警告を返す
    /// </summary>
    /// <param name="file">保存した画面のファイル名</param>
    /// <param name="screens">全画面のファイル名と HTML（保存した画面を含む）</param>
    /// <returns>英語の警告文字列一覧（問題なしなら空）</returns>
    internal static IReadOnlyList<string> DetectScriptNameCollisions(
        string file,
        IEnumerable<(string File, string Html)> screens
    ) =>
        MockScriptNames
            .FindCollisions(screens)
            .Where(collision => collision.Files.Contains(file, StringComparer.OrdinalIgnoreCase))
            .Select(collision =>
                $"'{collision.Name}' is declared at the top level of the scripts of several screens ({string.Join(", ", collision.Files)}). "
                + "The single-file HTML export puts all screens in one page, where a repeated name stops the later script or replaces the earlier declaration. "
                + "Use a name that no other screen uses (for example, one that starts with the screen name)."
            )
            .ToList();

    /// <summary>共有 CSS を検証し警告一覧を返す（外部参照の検知のみ）</summary>
    /// <param name="css">CSS 全体</param>
    /// <returns>英語の警告文字列一覧（問題なしなら空）</returns>
    public static IReadOnlyList<string> ValidateStylesheet(string css)
    {
        return DetectExternalReferences(css);
    }

    /// <summary>src=/href=/url(...)/@import 内の絶対 URL を検出し、見つかったものを警告文字列にする</summary>
    private static IReadOnlyList<string> DetectExternalReferences(string content)
    {
        var found = new List<string>();

        CollectMatches(ExternalAttributeUrl, content, found);
        CollectMatches(ExternalCssUrl, content, found);
        CollectMatches(ExternalImportUrl, content, found);

        if (found.Count == 0)
        {
            return Array.Empty<string>();
        }

        // 重複を畳んで 1 件ずつの警告にする（オフライン完結規約の逸脱）
        var distinct = found.Distinct(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();

        foreach (var url in distinct)
        {
            warnings.Add($"External reference detected (offline-only mock): {url}");
        }

        return warnings;
    }

    /// <summary>正規表現のキャプチャ 1 群目を収集する</summary>
    private static void CollectMatches(Regex regex, string content, List<string> sink)
    {
        foreach (Match match in regex.Matches(content))
        {
            sink.Add(match.Groups[1].Value);
        }
    }

    /// <summary>
    /// 単一 HTML では移れない書き方で参照している画面を返す（引用符の無い href・<c>form</c> の <c>action</c>・
    /// 文字列の連結など。書き換えられるリンクは除く）
    /// </summary>
    /// <remarks>
    /// 移れない書き方を並べて探さず、書き換えられるリンクを除いた残りに画面のファイル名が出るかで見る（並べ忘れた書き方を
    /// 黙って通さないため）。見るのはタグの属性とスクリプトの中だけで、画面に見せる文・コメント・スタイルは見ない。
    /// </remarks>
    /// <param name="html">画面 HTML 全体</param>
    /// <param name="screens">画面のファイル名（リンク切れの検査と同じ集合）</param>
    private static IReadOnlyList<string> FindUnmovableTargets(
        string html,
        IReadOnlyCollection<string> screens
    )
    {
        var rest = string.Join(
            '\n',
            MockHtmlParts
                .ElementsAndTags.Matches(html)
                .Where(part => part.Groups["script"].Success || part.Groups["tag"].Success)
                .Select(part =>
                    MockScreenLinks.RelativeScreenLink.Replace(
                        part.Value,
                        link => MockScreenLinks.IsMovable(link, out _) ? " " : link.Value
                    )
                )
        );

        return screens
            .Where(screen =>
                screen.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                && MentionsScreen(rest, screen)
            )
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>テキストに画面のファイル名が出るか（ほかの名前の一部と、絶対 URL の一部は除く）</summary>
    private static bool MentionsScreen(string text, string screen)
    {
        for (
            var index = text.IndexOf(screen, StringComparison.OrdinalIgnoreCase);
            index >= 0;
            index = text.IndexOf(screen, index + 1, StringComparison.OrdinalIgnoreCase)
        )
        {
            var end = index + screen.Length;
            var isWholeName =
                (index == 0 || !IsNameCharacter(text[index - 1]))
                && (end == text.Length || !IsNameCharacter(text[end]));
            var start = text.LastIndexOfAny(UrlDelimiters, index) + 1;

            if (isWholeName && !text[start..index].Contains("://", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>属性値・スクリプトの中で URL を区切る文字</summary>
    private static readonly char[] UrlDelimiters =
    [
        '"',
        '\'',
        '`',
        '=',
        '(',
        ')',
        ',',
        ';',
        ' ',
        '\t',
        '\r',
        '\n',
    ];

    private static bool IsNameCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is '_' or '-' or '.';

    /// <summary>
    /// HTML 内の相対 <c>*.html</c> リンク先ファイル名を抽出する（外部 URL は除外）。
    /// 抽出の規則は単一 HTML のリンク書き換えと共有する（<see cref="MockScreenLinks"/>）
    /// </summary>
    private static IReadOnlyList<string> ExtractHtmlLinkTargets(string html)
    {
        var targets = new List<string>();

        foreach (Match match in MockScreenLinks.RelativeScreenLink.Matches(html))
        {
            if (MockScreenLinks.TryGetScreenFile(match.Groups[2].Value, out var fileName))
            {
                targets.Add(fileName);
            }
        }

        return targets;
    }
}
