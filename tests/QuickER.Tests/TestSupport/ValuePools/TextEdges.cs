using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.TestSupport.ValuePools;

/// <summary>
/// ASCII の外の文字の部品（エンジン・表のテストのソースが非 ASCII の文字列を直に書かずに引く正本。文字はコードポイントのエスケープで書く）
/// </summary>
/// <remarks>
/// 文字列は部品の連結で組む（<c>"a" + TextEdges.KanjiNichi</c>）。連結はコンパイル時の定数で、元のリテラルと同じ文字列になる。
/// どの部品も水準 <c>str-non-ascii</c>（ASCII の外の文字を含む）に当たり、U+00FF を超える文字を含む部品は <c>str-non-latin1</c>、
/// サロゲートペアの部品は <c>str-surrogate</c> にも当たる。
/// </remarks>
public static class TextEdges
{
    /// <summary>é（U+00E9）。コードページ 1252 が表せ、Unicode でない列でも保てる非 ASCII</summary>
    public const string LatinSmallEAcute = "é";

    /// <summary>ä（U+00E4）。大文字小文字・アクセントの畳み込みで答えが割れる（Ä と対）</summary>
    public const string LatinSmallAUmlaut = "ä";

    /// <summary>Ä（U+00C4）。ä と大文字小文字だけが違う</summary>
    public const string LatinCapitalAUmlaut = "Ä";

    /// <summary>ß（U+00DF）。大文字小文字を畳む変換（ss）で長さの変わる文字</summary>
    public const string LatinSmallSharpS = "ß";

    /// <summary>€（U+20AC）。コードページ 1252 が表せ（0x80）、Latin-1 の範囲を超える</summary>
    public const string EuroSign = "€";

    /// <summary>ÿ（U+00FF）。コードページ 1252 が表せる非 ASCII のうち、Latin-1 の最後の文字</summary>
    public const string LatinSmallYDiaeresis = "ÿ";

    /// <summary>ñ（U+00F1）。コードページ 1252 が表せる非 ASCII</summary>
    public const string LatinSmallNTilde = "ñ";

    /// <summary>Ā（U+0100）。コードページ 1252 では近い文字（A）へ置き換わる</summary>
    public const string LatinCapitalAMacron = "Ā";

    /// <summary>ō（U+014D）。コードページ 1252 では近い文字（o）へ置き換わる</summary>
    public const string LatinSmallOMacron = "ō";

    /// <summary>Ł（U+0141）。コードページ 1252 では近い文字（L）へ置き換わる</summary>
    public const string LatinCapitalLStroke = "Ł";

    /// <summary>日（U+65E5）。コードページ 1252 が表せず近い文字も無い（Unicode でない列では ? に化ける）</summary>
    public const string KanjiNichi = "日";

    /// <summary>本（U+672C）。コードページ 1252 が表せず近い文字も無い</summary>
    public const string KanjiHon = "本";

    /// <summary>語（U+8A9E）。コードページ 1252 が表せず近い文字も無い</summary>
    public const string KanjiGo = "語";

    /// <summary>ア（U+30A2）。コードページ 1252 が表せず近い文字も無い</summary>
    public const string KatakanaA = "ア";

    /// <summary>読点（U+3001）。コードページ 1252 では ? に化け、日本語の照合順序では ? より前に並ぶ</summary>
    public const string IdeographicComma = "\u3001";

    /// <summary>句点（U+3002）。読点と ? の間に並ぶ</summary>
    public const string IdeographicFullStop = "\u3002";

    /// <summary>Ж（U+0416）。コードページ 1251 が表し、1252 では ? に化ける</summary>
    public const string CyrillicCapitalZhe = "\u0416";

    /// <summary>Я（U+042F）。コードページ 1251 が表し、1252 では ? に化ける</summary>
    public const string CyrillicCapitalYa = "\u042F";

    /// <summary>№（U+2116）。コードページ 1251 が表し、1252 では ? に化ける</summary>
    public const string NumeroSign = "\u2116";

    /// <summary>日本（U+65E5 U+672C）。Unicode でない列で ? に化け、列の長さの数え方（文字数・バイト数）も割れる</summary>
    public const string KanjiNihon = KanjiNichi + KanjiHon;

    /// <summary>ソフトハイフン（U+00AD）。文字列比較でカルチャが無視する文字で、序数比較では別の文字</summary>
    public const string SoftHyphen = "­";

    /// <summary>改行しない空白（U+00A0）。半角の空白（U+0020）ではない空白類で、末尾の空白の判定が割れる</summary>
    public const string NoBreakSpace = " ";

    /// <summary>全角の空白（U+3000）。半角の空白（U+0020）ではない空白類で、末尾の空白の割り切りに入らない</summary>
    public const string IdeographicSpace = "\u3000";

    /// <summary>タブ（U+0009）。半角の空白（U+0020）ではない空白類で、末尾の空白の割り切りに入らない</summary>
    public const string Tab = "\t";

    /// <summary>全角の A（U+FF21）。全角と半角を区別しない照合順序（SQL Server の既定・MySQL の既定）で半角の A と同じ文字になる</summary>
    public const string FullwidthCapitalA = "\uFF21";

    /// <summary>全角の 1（U+FF11）。全角と半角を区別しない照合順序で半角の 1 と同じ文字になる</summary>
    public const string FullwidthDigitOne = "\uFF11";

    /// <summary>😀（U+1F600）。サロゲートペア（UTF-16 で 2 文字）で、文字数・バイト数・列の長さの数え方が割れる</summary>
    public const string GrinningFace = "\U0001F600";

    /// <summary>𠀋（U+2000B）。基本多言語面の外の漢字（サロゲートペア）</summary>
    public const string CjkExtensionBCharacter = "\U0002000B";

    /// <summary>結合用アキュート（U+0301）。前の文字と合わせて 1 つの字になる結合文字</summary>
    public const string CombiningAcuteAccent = "\u0301";

    /// <summary>分解した é（e と U+0301）。合成済みの <see cref="LatinSmallEAcute"/> と正規化で同じ字になり、序数比較では別の値</summary>
    public const string LatinSmallEDecomposedAcute = "e" + CombiningAcuteAccent;

    /// <summary>ルーブルの記号（U+20BD）。SQL Server の照合順序が重みを持たない文字（空文字列と等しく比べる）</summary>
    public const string RubleSign = "\u20BD";

    /// <summary>白い中くらいの星（U+2B50）。SQL Server の照合順序が重みを持たない文字</summary>
    public const string WhiteMediumStar = "\u2B50";

    /// <summary>マラヤーラム文字のドット・レーフ（U+0D4E）。SQL Server の照合順序が重みを持たない文字</summary>
    public const string MalayalamLetterDotReph = "\u0D4E";

    /// <summary>オガム文字の空白（U+1680）。<c>char.IsWhiteSpace</c> が空白とみなす BMP の文字</summary>
    public const string OghamSpaceMark = "\u1680";

    /// <summary>次の行（U+0085）。<c>char.IsWhiteSpace</c> が空白とみなす制御文字</summary>
    public const string NextLine = "\u0085";

    /// <summary>行の区切り（U+2028）。<c>char.IsWhiteSpace</c> が空白とみなす区切り文字</summary>
    public const string LineSeparator = "\u2028";

    /// <summary>段落の区切り（U+2029）。<c>char.IsWhiteSpace</c> が空白とみなす区切り文字</summary>
    public const string ParagraphSeparator = "\u2029";

    /// <summary>狭い改行しない空白（U+202F）。<c>char.IsWhiteSpace</c> が空白とみなす BMP の文字</summary>
    public const string NarrowNoBreakSpace = "\u202F";

    /// <summary>数式の中くらいの空白（U+205F）。<c>char.IsWhiteSpace</c> が空白とみなす BMP の文字</summary>
    public const string MediumMathematicalSpace = "\u205F";

    /// <summary>
    /// SQL Server の照合順序が重みを持たない文字の一覧（サロゲートペアの 😀・U+20BD・U+2B50・U+0D4E・ソフトハイフン）。
    /// これらだけの値は照合順序の比較で空文字列と等しくなる
    /// </summary>
    public static IReadOnlyList<string> CollationWeightlessCharacters { get; } =
    [GrinningFace, RubleSign, WhiteMediumStar, MalayalamLetterDotReph, SoftHyphen];

    /// <summary>
    /// <c>char.IsWhiteSpace</c> が空白とみなす、半角の空白（U+0020）と ASCII の制御文字の外の BMP の文字の一覧
    /// （U+0085・U+00A0・U+1680・U+2000〜U+200A・U+2028・U+2029・U+202F・U+205F・U+3000）
    /// </summary>
    public static IReadOnlyList<string> NonAsciiWhiteSpaceCharacters { get; } =
    [
        NextLine,
        NoBreakSpace,
        OghamSpaceMark,
        .. Enumerable.Range(0x2000, 11).Select(code => ((char)code).ToString()),
        LineSeparator,
        ParagraphSeparator,
        NarrowNoBreakSpace,
        MediumMathematicalSpace,
        IdeographicSpace,
    ];
}
