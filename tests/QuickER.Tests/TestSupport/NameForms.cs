namespace QuickER.Tests.TestSupport;

/// <summary>図に入っている名前の形（名前の無い書き方と、ほかの名前と重なりうる書き方）</summary>
/// <remarks>
/// 名前を選ぶ入口（図のツール）と書き出す入口（DDL・同期・形式の出力・図ファイルの読込）の総当たりが、同じ一覧から水準を引く。
/// 形を足すと、どの総当たりも足した形を流す。2 つの名前が同じかの判定の総当たり（大文字小文字・空白・Unicode）は
/// <see cref="NameFuzz"/> が受け持つ。
/// </remarks>
internal enum NameForm
{
    /// <summary>無し（<c>null</c>）</summary>
    Absent,

    /// <summary>空の文字列</summary>
    Empty,

    /// <summary>空白だけ</summary>
    Blank,

    /// <summary>名前の無い物に製品が付ける既定の名前と同じ</summary>
    SameAsDefault,

    /// <summary>既定の名前と大文字小文字だけが違う</summary>
    DefaultInOtherCase,

    /// <summary>ふつうの名前</summary>
    Ordinary,
}

/// <summary>名前の形から名前を作る</summary>
internal static class NameForms
{
    /// <summary>名前を持たない形（<c>null</c>・空・空白だけ）か</summary>
    public static bool IsBlank(NameForm form) =>
        form is NameForm.Absent or NameForm.Empty or NameForm.Blank;

    /// <summary>名前を書く</summary>
    /// <param name="form">形</param>
    /// <param name="defaultName">製品が付ける既定の名前（呼び出し側が文字で書く。製品の関数で求めない）</param>
    /// <param name="ordinary">ふつうの名前</param>
    public static string? Write(NameForm form, string defaultName, string ordinary) =>
        form switch
        {
            NameForm.Absent => null,
            NameForm.Empty => string.Empty,
            NameForm.Blank => "  ",
            NameForm.SameAsDefault => defaultName,
            NameForm.DefaultInOtherCase => defaultName.ToLowerInvariant(),
            NameForm.Ordinary => ordinary,
            _ => throw new ArgumentOutOfRangeException(nameof(form), form, "知らない名前の形"),
        };
}
