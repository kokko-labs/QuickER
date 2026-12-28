using System.Text.RegularExpressions;

namespace QuickER.AI.Mock;

/// <summary>画面 HTML を、コメント・スタイル・スクリプト・タグへ切り分ける正規表現の正本</summary>
/// <remarks>
/// <para>
/// 単一 HTML の結合（<see cref="MockBundleExporter"/>）と保存時の検証（<see cref="MockContentValidator"/>・
/// <see cref="MockScriptNames"/>）が共有する。どれも左から順に最初に始まった物を取るので、コメントの中の
/// <c>&lt;script&gt;</c> はコメントの一部、スクリプトの中のタグの文字列はスクリプトの一部になる。
/// </para>
/// <para>完全な HTML パースは行わない（引用符の閉じ忘れなどの崩れた HTML では取りこぼす）。</para>
/// </remarks>
internal static class MockHtmlParts
{
    /// <summary>コメント（閉じていなければ文書の終わりまで）</summary>
    private const string Comment = @"(?<comment><!--(?:-?>|[\s\S]*?(?:--!?>|\z)))";

    /// <summary>スタイル</summary>
    private const string Style = @"(?<style><style\b[^>]*>[\s\S]*?</style\s*>)";

    /// <summary>スクリプト（開始タグの属性と中身の群つき）</summary>
    private const string Script =
        @"(?<script><script\b(?<attributes>[^>]*)>(?<code>[\s\S]*?)</script\s*>)";

    /// <summary>そのほかの開始タグ（引用符の中の <c>&gt;</c> では終わらない）</summary>
    private const string Tag = @"(?<tag><[a-z](?>""[^""]*""|'[^']*'|[^""'>])*>)";

    private const RegexOptions Options =
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

    /// <summary>コメント・スタイル・スクリプト（群の名前 <c>comment</c>・<c>style</c>・<c>script</c>）</summary>
    internal static readonly Regex Elements = new($"{Comment}|{Style}|{Script}", Options);

    /// <summary><see cref="Elements"/> に、ほかの開始タグ（群の名前 <c>tag</c>）を足したもの</summary>
    internal static readonly Regex ElementsAndTags = new(
        $"{Comment}|{Style}|{Script}|{Tag}",
        Options
    );
}
