using System.Text.RegularExpressions;

namespace QuickER.Tests.Docs;

/// <summary>ワークフローの <c>paths-ignore</c> の読み取り</summary>
/// <remarks>
/// <para>
/// 一覧の項目として読むのは、1 行に 1 つの二重引用符・一重引用符・引用符なしの文字列（行末のコメントを付けてよい）だけ。YAML として
/// 正しくてもそれ以外の書き方（<c>[ ]</c> の一覧・キーと同じ行の値・アンカーと別名・<c>\</c> の入った二重引用符・次の行への続き・入れ子）と、
/// <see cref="ToRegex"/> が扱わない文字を含むパターンは、行の番号つきで「読めない行」に返す。黙って読み飛ばすと、その項目が除外する
/// ファイルを照合が見ないまま緑になる。
/// </para>
/// <para>
/// 一覧の終わりは字下げで決める（キーより浅い行と、キーと同じ深さの <c>-</c> で始まらない行）。空の行とコメントの行では終わらない。
/// </para>
/// </remarks>
internal static class WorkflowPathFilters
{
    /// <summary>1 つの <c>paths-ignore</c> の一覧</summary>
    /// <param name="Patterns">読めた項目（引用符を外した値・書いた順）</param>
    public sealed record IgnoreList(IReadOnlyList<string> Patterns);

    /// <summary>読み取りの結果</summary>
    /// <param name="Lists">一覧（出てくる順）</param>
    /// <param name="Unreadable">読めない行（「行 番号: 本文」）と、一覧の外の <c>paths</c> の行</param>
    public sealed record Result(IReadOnlyList<IgnoreList> Lists, IReadOnlyList<string> Unreadable);

    private static readonly Regex KeyLine = new(
        @"^(?<indent> *)(?<quote>[""']?)paths-ignore\k<quote>\s*:(?<rest>.*)$",
        RegexOptions.CultureInvariant
    );

    /// <summary>除外でなく対象を絞る <c>paths</c> のキー（絞ると、書き忘れたファイルの変更でガードが走らない）</summary>
    private static readonly Regex PathsKey = new(
        @"(?:^|[{,\s])[""']?paths[""']?\s*:",
        RegexOptions.CultureInvariant
    );

    /// <summary>一覧の 1 項目（二重引用符・一重引用符・引用符なし）と行末のコメント</summary>
    private static readonly Regex ItemLine = new(
        @"^ *- +(?:""(?<double>[^""\\]+)""|'(?<single>(?:[^']|'')+)'"
            + @"|(?<plain>[^\s""'&*!|>@`%#{}\[\],?:-](?:(?! #|: |:$)[^\t])*?))(?: +#.*| *)$",
        RegexOptions.CultureInvariant
    );

    /// <summary><see cref="ToRegex"/> が扱わない文字を持つパターン（<c>?</c>・<c>+</c>・<c>[ ]</c>・<c>\</c> と、先頭の <c>!</c>）</summary>
    private static readonly Regex UnsupportedGlob = new(
        @"^!|[?+\[\]\\]",
        RegexOptions.CultureInvariant
    );

    /// <summary>ワークフローの全部の <c>paths-ignore</c> を読む</summary>
    /// <param name="workflow">ワークフローの本文</param>
    public static Result Read(string workflow)
    {
        var lists = new List<IgnoreList>();
        var unreadable = new List<string>();
        List<string>? current = null;
        var keyIndent = 0;
        int? itemIndent = null;
        var number = 0;

        foreach (var line in workflow.Split('\n').Select(line => line.TrimEnd('\r')))
        {
            number++;

            var trimmed = line.TrimStart(' ');

            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            if (KeyLine.Match(line) is { Success: true } key)
            {
                current = [];
                lists.Add(new IgnoreList(current));
                keyIndent = key.Groups["indent"].Length;
                itemIndent = null;

                // キーと同じ行に書けるのはコメントだけ（[ ] の一覧・別名・1 つの値は読めない行）
                if (!Regex.IsMatch(key.Groups["rest"].Value, @"^(?: +#.*| *)$"))
                {
                    AddUnreadable();
                }

                continue;
            }

            var indent = line.Length - trimmed.Length;

            if (
                current is not null
                && (indent < keyIndent || (indent == keyIndent && !trimmed.StartsWith('-')))
            )
            {
                current = null;
            }

            if (current is null)
            {
                // { paths-ignore: … } のように行の途中に書いたキーと、対象を絞る paths
                if (
                    line.Contains("paths-ignore", StringComparison.Ordinal)
                    || PathsKey.IsMatch(line)
                )
                {
                    AddUnreadable();
                }

                continue;
            }

            var item = ItemLine.Match(line);
            itemIndent ??= indent;

            if (!item.Success || indent != itemIndent)
            {
                AddUnreadable();
                continue;
            }

            var pattern =
                item.Groups["double"].Success ? item.Groups["double"].Value
                : item.Groups["single"].Success
                    ? item.Groups["single"].Value.Replace("''", "'", StringComparison.Ordinal)
                : item.Groups["plain"].Value;

            if (UnsupportedGlob.IsMatch(pattern))
            {
                AddUnreadable();
                continue;
            }

            current.Add(pattern);

            void AddUnreadable() => unreadable.Add($"行 {number}: {trimmed}");
        }

        return new Result(lists, unreadable);
    }

    /// <summary>GitHub Actions のパスのパターンを正規表現へ変える（<c>**</c> と <c>*</c> だけを扱う）</summary>
    /// <remarks>
    /// <c>*</c> は <c>/</c> を越えず、<c>**</c> は越える。区切りの直後か先頭の <c>**/</c> は 0 個のフォルダにも当たる
    /// （<c>**/README.md</c> はルート直下の README.md にも当たる）。
    /// </remarks>
    /// <param name="pattern">パターン</param>
    public static Regex ToRegex(string pattern)
    {
        var body = Regex.Replace(
            pattern,
            @"(?<folders>(?<=^|/)\*\*/)|(?<any>\*\*)|(?<name>\*)|(?<text>[^*]+)",
            match =>
                match.Groups["folders"].Success ? "(?:.*/)?"
                : match.Groups["any"].Success ? ".*"
                : match.Groups["name"].Success ? "[^/]*"
                : Regex.Escape(match.Value)
        );

        return new Regex($"^{body}$", RegexOptions.CultureInvariant);
    }
}
