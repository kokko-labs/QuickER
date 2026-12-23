using System.Text.RegularExpressions;

namespace QuickER.Provider;

/// <summary>型表記を型名・括弧の引数・括弧の後ろの語へ 1 回だけ分け、空白をそろえた形で持つ</summary>
/// <param name="Name">型名（語の間の空白は 1 つ。大文字小文字は元の綴りのまま）</param>
/// <param name="Args">括弧の中の引数（前後とカンマの前後の空白は無し）。括弧が無ければ null</param>
/// <param name="Tail">括弧の後ろの語（語の間の空白は 1 つ）。無ければ空文字列</param>
/// <remarks>
/// <para>
/// 方言ごとの <c>*TypeNotation.Normalize</c> が、別名・省いた引数・後ろの語の規則を当てる前に通す。DB は宣言の空白を覚えないので、
/// <c>varchar (10)</c> と <c>varchar(10)</c> は取り込むと同じ表記になる。分け方を方言ごとに書くと、空白のどれかを受けない方言が残り、
/// 同期しても消えない列の変更が差分に出続ける。
/// </para>
/// <para>
/// ここが持つのは分け方と空白だけで、型の名前の意味は知らない（別名の表・既定の引数・修飾語の意味は方言の側が持つ）。
/// </para>
/// </remarks>
public sealed partial record TypeNotationParts(string Name, string? Args, string Tail)
{
    /// <summary>型表記を分ける</summary>
    /// <param name="dataType">型表記（配列の <c>[]</c> は呼び出し側が先に外す）</param>
    /// <returns>
    /// 分けた表記。語の並びと 1 組の括弧の形でなければ null（区切り識別子・入れ子の括弧・引用符の閉じない値リスト・DB が数と読まない
    /// 全角の数字の引数と、引用符の終わりが DB の設定で変わる逆斜線を含む値リスト）
    /// </returns>
    public static TypeNotationParts? Split(string dataType)
    {
        var match = NotationPattern().Match(dataType);

        return match.Success
            ? new TypeNotationParts(
                JoinWords(match.Groups["name"].Value),
                match.Groups["args"].Success ? TightenArgs(match.Groups["args"].Value) : null,
                JoinWords(match.Groups["tail"].Value)
            )
            : null;
    }

    /// <summary>型表記の空白だけをそろえる（分けられない表記は前後の空白を落とすだけ）</summary>
    /// <param name="dataType">型表記</param>
    public static string NormalizeSpacing(string dataType) =>
        Split(dataType)?.Compose() ?? dataType.Trim();

    /// <summary>空白をそろえた表記へ組み直す（大文字小文字は元の綴りのまま）</summary>
    public string Compose() => Compose(Name, Args, Tail);

    /// <summary>型名・引数・後ろの語を表記へ組み立てる</summary>
    /// <param name="name">型名</param>
    /// <param name="args">括弧の中の引数。null なら括弧を書かない</param>
    /// <param name="tail">括弧の後ろの語。空なら書かない</param>
    public static string Compose(string name, string? args, string tail = "")
    {
        var head = args is null ? name : $"{name}({args})";

        return tail.Length == 0 ? head : $"{head} {tail}";
    }

    /// <summary>語の間の空白を 1 つにする</summary>
    private static string JoinWords(string words) =>
        string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>引数の前後とカンマの前後の空白を落とし、残りの空白を 1 つにする（引用符の中は変えない）</summary>
    private static string TightenArgs(string args) =>
        ArgumentSpacingPattern()
            .Replace(
                args.Trim(),
                match =>
                    match.Groups["quoted"].Success ? match.Value
                    : match.Groups["comma"].Success ? ","
                    : " "
            );

    // 語の並び（文字か _ で始まり、数字・_・$・#・. を含む）・1 組の括弧（引用符の外に括弧を含まない）・括弧の後ろの語の並び
    // （引数の並びは後戻りさせない＝閉じない引用符の長い値リストでも時間が文字数に比例する）
    [GeneratedRegex(
        @"^\s*(?<name>[\p{L}_][\p{L}\p{Nd}_$#.]*(?:\s+[\p{L}_][\p{L}\p{Nd}_$#.]*)*)\s*"
            + @"(?:\((?<args>(?>(?:(?>'(?:[^'\\]|'')*')|[^'()\\\p{Nd}]|[0-9])*))\)\s*(?<tail>(?:[\p{L}_][\p{L}\p{Nd}_$#.]*(?:\s+[\p{L}_][\p{L}\p{Nd}_$#.]*)*)?)\s*)?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex NotationPattern();

    // 引用符つきの値・カンマとその前後の空白・そのほかの空白の並び
    [GeneratedRegex(
        @"(?<quoted>'(?:[^']|'')*')|(?<comma>\s*,\s*)|\s+",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex ArgumentSpacingPattern();
}
