using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuickER.Views;

/// <summary>検索の候補 1 件の文字列を、一致した部分を太字にして 1 行で描く要素</summary>
/// <remarks>
/// <para>
/// 幅に収まらないときは、一致した部分がいつも見えるように前を省く（<c>…</c> で始める）。後ろだけを省くと、長い名前の 2 つ目の
/// 一致が見えず、どの候補も同じ行に見える。前を省かずに一致した部分まで収まるなら、前は省かない。
/// </para>
/// <para>
/// <see cref="TextBlock"/> は後ろしか省けないので、文字列を自分で測って描く。文字の色・フォントは親から継ぐ。
/// </para>
/// </remarks>
public sealed class SearchMatchText : FrameworkElement
{
    /// <summary>省いたことを示す文字</summary>
    private const string Ellipsis = "…";

    /// <summary><see cref="BeforeMatch"/> の依存関係プロパティ</summary>
    public static readonly DependencyProperty BeforeMatchProperty = Register(nameof(BeforeMatch));

    /// <summary><see cref="MatchedText"/> の依存関係プロパティ</summary>
    public static readonly DependencyProperty MatchedTextProperty = Register(nameof(MatchedText));

    /// <summary><see cref="AfterMatch"/> の依存関係プロパティ</summary>
    public static readonly DependencyProperty AfterMatchProperty = Register(nameof(AfterMatch));

    /// <summary>今の幅で描く文字列（まだ測っていなければ null）</summary>
    private FormattedText? _text;

    /// <summary>一致した部分より前の文字列</summary>
    public string BeforeMatch
    {
        get => (string)GetValue(BeforeMatchProperty);
        set => SetValue(BeforeMatchProperty, value);
    }

    /// <summary>一致した部分の文字列</summary>
    public string MatchedText
    {
        get => (string)GetValue(MatchedTextProperty);
        set => SetValue(MatchedTextProperty, value);
    }

    /// <summary>一致した部分より後ろの文字列</summary>
    public string AfterMatch
    {
        get => (string)GetValue(AfterMatchProperty);
        set => SetValue(AfterMatchProperty, value);
    }

    /// <summary>前を省いた後の、一致した部分より前の文字列（テスト用）</summary>
    internal string DisplayedBeforeMatch { get; private set; } = string.Empty;

    /// <summary>描いた文字列の中の、一致した部分の右端の位置（テスト用）</summary>
    internal double MatchRight =>
        Measure(DisplayedBeforeMatch, MatchedText, string.Empty).WidthIncludingTrailingWhitespace;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        DisplayedBeforeMatch = FitBeforeMatch(availableSize.Width);
        _text = Measure(DisplayedBeforeMatch, MatchedText, AfterMatch);

        if (!double.IsInfinity(availableSize.Width))
        {
            _text.MaxTextWidth = Math.Max(1, availableSize.Width);
        }

        _text.MaxLineCount = 1;
        _text.Trimming = TextTrimming.CharacterEllipsis;

        return new Size(Math.Min(_text.Width, availableSize.Width), _text.Height);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_text is null)
        {
            return;
        }

        // 選択中の行では文字の色だけが変わる（測り直しは起きない）ので、色は描くときに当てる
        _text.SetForegroundBrush(TextBlock.GetForeground(this));
        drawingContext.DrawText(_text, new Point(0, 0));
    }

    /// <summary>一致した部分が幅に収まるように、必要な分だけ前を省いた文字列</summary>
    private string FitBeforeMatch(double width)
    {
        // 後ろがあれば、後ろを省く「…」の分も空ける（空けないと一致した部分の終わりが省かれる）
        var tail = AfterMatch.Length == 0 ? string.Empty : Ellipsis;

        if (Fits(BeforeMatch))
        {
            return BeforeMatch;
        }

        // 省く文字数が多いほど短くなるので、収まる最小の文字数を二分探索する（全部省いても収まらなければ全部省く）
        var low = 1;
        var high = BeforeMatch.Length;

        while (low < high)
        {
            var middle = (low + high) / 2;

            if (Fits(Ellipsis + BeforeMatch[middle..]))
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return BeforeMatch.Length == 0 ? string.Empty : Ellipsis + BeforeMatch[low..];

        bool Fits(string before) =>
            Measure(before, MatchedText, tail).WidthIncludingTrailingWhitespace <= width;
    }

    /// <summary>一致した部分だけを太字にした文字列を測る</summary>
    private FormattedText Measure(string before, string matched, string after)
    {
        var text = new FormattedText(
            before + matched + after,
            CultureInfo.CurrentUICulture,
            FlowDirection,
            new Typeface(
                TextBlock.GetFontFamily(this),
                TextBlock.GetFontStyle(this),
                TextBlock.GetFontWeight(this),
                TextBlock.GetFontStretch(this)
            ),
            TextBlock.GetFontSize(this),
            TextBlock.GetForeground(this),
            VisualTreeHelper.GetDpi(this).PixelsPerDip
        );
        text.SetFontWeight(FontWeights.Bold, before.Length, matched.Length);

        return text;
    }

    /// <summary>変わったら測り直して描き直す、文字列の依存関係プロパティを登録する</summary>
    private static DependencyProperty Register(string name) =>
        DependencyProperty.Register(
            name,
            typeof(string),
            typeof(SearchMatchText),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions.AffectsMeasure
                    | FrameworkPropertyMetadataOptions.AffectsRender,
                null,
                (_, value) => value ?? string.Empty
            )
        );
}
