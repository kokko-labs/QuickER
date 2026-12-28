using System.Text.RegularExpressions;

namespace QuickER.AI.Mock;

/// <summary>2 つ以上の画面のスクリプトが最上位で宣言していて、単一 HTML ではぶつかる名前</summary>
/// <param name="Name">名前</param>
/// <param name="Files">宣言している画面のファイル名（渡した順）</param>
internal sealed record MockScriptNameCollision(string Name, IReadOnlyList<string> Files);

/// <summary>単一 HTML で 1 つのページにまとまる、別々の画面のスクリプトの名前のぶつかりを探す</summary>
/// <remarks>
/// <para>
/// 画面ごとのファイルでは別々のページだが、単一 HTML では全画面のスクリプトが 1 つの全域を共有する。同じ名前を宣言すると、
/// どちらかが <c>const</c>・<c>let</c>・<c>class</c> なら後ろのスクリプトが構文エラーで 1 行も動かず、<c>var</c> と関数だけなら
/// 後の宣言が前の画面の物を置き換える（前の画面のボタンが、後の画面の関数を呼ぶ）。どちらも画面が壊れるので分けずに数える。
/// </para>
/// <para>
/// スクリプトを関数で包んで分けることはしない（<c>onclick</c> から呼ぶ関数が見えなくなる）。見つけて知らせるだけなので、
/// JavaScript のパーサは使わず、文字列とコメントを除いて括弧の深さ 0 の宣言を拾う。1 つの文で宣言した 2 つ目以降の名前と
/// 分割代入は拾わない。
/// </para>
/// </remarks>
internal static class MockScriptNames
{
    /// <summary>コメントと文字列</summary>
    private static readonly Regex CommentsAndStrings = new(
        @"//[^\r\n]*|/\*[\s\S]*?\*/|""(?:\\[\s\S]|[^""\\\r\n])*""|'(?:\\[\s\S]|[^'\\\r\n])*'|`(?:\\[\s\S]|[^`\\])*`",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>括弧と、宣言の語に続く名前</summary>
    private static readonly Regex BracketsAndDeclarations = new(
        @"(?<open>[{(\[])|(?<close>[})\]])|(?<![\w$.])(?:const|let|class|var|function)\b\s*\*?\s*(?<name>[\p{L}_$][\p{L}\p{N}_$]*)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>開始タグの <c>type</c>（群 1＝値）</summary>
    private static readonly Regex TypeAttribute = new(
        @"\btype\s*=\s*[""']?([^""'\s>]*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>ぶつかる名前を探す</summary>
    /// <param name="screens">画面のファイル名と HTML</param>
    public static IReadOnlyList<MockScriptNameCollision> FindCollisions(
        IEnumerable<(string File, string Html)> screens
    ) =>
        screens
            .SelectMany(screen =>
                TopLevelNames(screen.Html).Select(name => (screen.File, Name: name))
            )
            .GroupBy(declared => declared.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => new MockScriptNameCollision(
                group.Key,
                group.Select(declared => declared.File).ToList()
            ))
            .ToList();

    /// <summary>画面のスクリプトが最上位で宣言する名前</summary>
    private static HashSet<string> TopLevelNames(string html)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match element in MockHtmlParts.Elements.Matches(html))
        {
            if (!element.Groups["script"].Success || !IsClassic(element.Groups["attributes"].Value))
            {
                continue;
            }

            var code = CommentsAndStrings.Replace(element.Groups["code"].Value, " ");
            var depth = 0;

            foreach (Match token in BracketsAndDeclarations.Matches(code))
            {
                if (token.Groups["open"].Success)
                {
                    depth++;
                }
                else if (token.Groups["close"].Success)
                {
                    depth--;
                }
                else if (depth == 0)
                {
                    names.Add(token.Groups["name"].Value);
                }
            }
        }

        return names;
    }

    /// <summary>全域を共有するスクリプトか（モジュールと、JavaScript でないデータは共有しない）</summary>
    private static bool IsClassic(string attributes) =>
        TypeAttribute.Match(attributes) is not { Success: true } type
        || type.Groups[1].Value.Length == 0
        || type.Groups[1].Value.EndsWith("javascript", StringComparison.OrdinalIgnoreCase);
}
