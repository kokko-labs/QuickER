using System.Windows;
using System.Windows.Media;

namespace QuickER.Services;

/// <summary>ER 図のカラム行左端に表示するキー標識の種類</summary>
/// <remarks>
/// 1 カラムが主キー・外部キー・一意制約の構成列を兼ねることはあるため、
/// 表示は <c>PK &gt; FK &gt; UQ</c> の優先度で 1 つに畳む（欄幅を増やさないための割り切り）。
/// </remarks>
public enum ColumnKeyMark
{
    /// <summary>標識なし</summary>
    None,

    /// <summary>主キー</summary>
    PrimaryKey,

    /// <summary>外部キー</summary>
    ForeignKey,

    /// <summary>一意制約（UNIQUE）の構成列</summary>
    Unique,
}

/// <summary>キー標識の判定と表示（表示文字・配色・論理の装い）を 1 箇所へ集約する共通ヘルパー</summary>
/// <remarks>
/// <para>
/// キャンバス XAML・ベクタ印刷（<see cref="DiagramVectorRenderer"/>）・SVG 出力
/// （<see cref="ImageExportService"/>）・寸法計測（<see cref="DiagramMetricsService"/>）の
/// 4 箇所が同じ規則を共有するため、判定と配色をここへ 1 本化する。
/// </para>
/// <para>
/// DB に作らない論理の制約だけを表す標識（<see cref="IsLogical"/>）は、標識の色の破線の下線で描く。破線の形は論理の
/// リレーションの線と同じ <see cref="RelationLineDash"/> で、「破線＝DB に作らない」を線と標識でそろえる。下線は
/// ベースラインの <see cref="LogicalUnderlineOffset"/> 下に引き、行の高さの内側に収まるので、カードの寸法は変えない。
/// </para>
/// </remarks>
public static class ColumnKeyMarkPalette
{
    /// <summary>論理の標識の下線の太さ（px）</summary>
    public const double LogicalUnderlineThickness = 1;

    /// <summary>論理の標識の下線をベースラインから下へずらす量（px）</summary>
    public const double LogicalUnderlineOffset = 2;

    /// <summary>外部キーの標識の文字の幅（太字の Segoe UI 13px の「FK」）</summary>
    public const double ForeignKeyTextWidth = 15.2;

    /// <summary>一意制約の標識の文字の幅（太字の Segoe UI 13px の「UQ」）</summary>
    public const double UniqueTextWidth = 19.26;

    private static readonly Pen ForeignKeyUnderlinePen = CreateUnderlinePen(ForeignKeyColor);

    private static readonly Pen UniqueUnderlinePen = CreateUnderlinePen(UniqueColor);

    private static readonly TextDecorationCollection ForeignKeyUnderline = CreateUnderline(
        ForeignKeyUnderlinePen
    );

    private static readonly TextDecorationCollection UniqueUnderline = CreateUnderline(
        UniqueUnderlinePen
    );

    /// <summary>主キー標識の色</summary>
    public const string PrimaryKeyColor = "#D93025";

    /// <summary>外部キー標識の色</summary>
    public const string ForeignKeyColor = "#1A73E8";

    /// <summary>一意制約標識の色</summary>
    public const string UniqueColor = "#188038";

    /// <summary>標識なしの既定色（表示文字が空のため実際には見えないが、束縛先の型を満たすために用いる）</summary>
    public const string DefaultColor = "#374151";

    /// <summary>カラムの各フラグから表示するキー標識を決める（PK &gt; FK &gt; UQ の優先度）</summary>
    /// <param name="isPrimaryKey">主キーかどうか</param>
    /// <param name="isForeignKey">外部キーかどうか</param>
    /// <param name="isUniqueConstraintMember">いずれかの一意制約の構成列かどうか</param>
    public static ColumnKeyMark Resolve(
        bool isPrimaryKey,
        bool isForeignKey,
        bool isUniqueConstraintMember
    )
    {
        if (isPrimaryKey)
        {
            return ColumnKeyMark.PrimaryKey;
        }

        if (isForeignKey)
        {
            return ColumnKeyMark.ForeignKey;
        }

        return isUniqueConstraintMember ? ColumnKeyMark.Unique : ColumnKeyMark.None;
    }

    /// <summary>キー標識の表示文字を返す（いずれも 2 文字＝キー欄の幅は標識の種類に依らない）</summary>
    public static string GetText(ColumnKeyMark mark) =>
        mark switch
        {
            ColumnKeyMark.PrimaryKey => "PK",
            ColumnKeyMark.ForeignKey => "FK",
            ColumnKeyMark.Unique => "UQ",
            _ => string.Empty,
        };

    /// <summary>キー標識の表示色（#RRGGBB）を返す</summary>
    public static string GetColor(ColumnKeyMark mark) =>
        mark switch
        {
            ColumnKeyMark.PrimaryKey => PrimaryKeyColor,
            ColumnKeyMark.ForeignKey => ForeignKeyColor,
            ColumnKeyMark.Unique => UniqueColor,
            _ => DefaultColor,
        };

    /// <summary>簡易表示（PK/FK カラムのみ）で行を表示するかどうかを判定する</summary>
    /// <remarks>
    /// UQ 行は簡易表示で畳む（カード高さの意味論を PK/FK 時代から変えないため）。
    /// 主キー・外部キーを兼ねる一意制約構成列は <see cref="Resolve"/> の優先度により表示側へ残る。
    /// </remarks>
    public static bool IsVisibleInCompactView(ColumnKeyMark mark) =>
        mark is ColumnKeyMark.PrimaryKey or ColumnKeyMark.ForeignKey;

    /// <summary>
    /// 標識が DB に作らない論理の制約だけを表すか（主キーは常に偽・外部キーの標識は外部キーの状態・一意制約の標識は一意制約の状態）
    /// </summary>
    /// <param name="mark">表示する標識（<see cref="Resolve"/> の結果）</param>
    /// <param name="isLogicalOnlyForeignKey">列を子の列に持つリレーションが 1 つ以上あり、全部が論理か</param>
    /// <param name="isLogicalOnlyUniqueConstraintMember">列を含む一意制約が 1 つ以上あり、全部が論理か</param>
    /// <remarks>
    /// 表示の優先度（PK &gt; FK &gt; UQ）は変えない。外部キーの標識を出す列が論理の一意制約の構成列でも、外部キーの状態だけで決める
    /// （下位の標識の状態を混ぜると、見えている標識と違う制約の状態を装いが表す）。
    /// </remarks>
    public static bool IsLogical(
        ColumnKeyMark mark,
        bool isLogicalOnlyForeignKey,
        bool isLogicalOnlyUniqueConstraintMember
    ) =>
        mark switch
        {
            ColumnKeyMark.ForeignKey => isLogicalOnlyForeignKey,
            ColumnKeyMark.Unique => isLogicalOnlyUniqueConstraintMember,
            _ => false,
        };

    /// <summary>キャンバスの標識の文字に当てる下線（論理でなければ null）</summary>
    /// <param name="mark">表示する標識</param>
    /// <param name="isLogical">標識が論理か（<see cref="IsLogical"/>）</param>
    public static TextDecorationCollection? GetTextDecorations(
        ColumnKeyMark mark,
        bool isLogical
    ) => isLogical ? UnderlineOf(mark).Decorations : null;

    /// <summary>印刷で論理の標識の下線を引くペン（下線を引かない標識は null）</summary>
    /// <param name="mark">表示する標識</param>
    public static Pen? GetUnderlinePen(ColumnKeyMark mark) => UnderlineOf(mark).Pen;

    /// <summary>論理の標識の下線の幅（標識の文字の幅。下線を引かない標識は 0）</summary>
    /// <param name="mark">表示する標識</param>
    /// <remarks>
    /// 標識の文字は固定の 2 文字なので、幅も定数で持つ（SVG は文字を測れないため。印刷も同じ定数を使い、キャンバスの
    /// 下線＝文字の幅とそろえる）。
    /// </remarks>
    public static double GetUnderlineWidth(ColumnKeyMark mark) =>
        mark switch
        {
            ColumnKeyMark.ForeignKey => ForeignKeyTextWidth,
            ColumnKeyMark.Unique => UniqueTextWidth,
            _ => 0,
        };

    /// <summary>SVG で論理の標識の下線を描く <c>line</c> 要素（論理でなければ null）</summary>
    /// <param name="mark">表示する標識</param>
    /// <param name="isLogical">標識が論理か（<see cref="IsLogical"/>）</param>
    /// <param name="x">標識の文字の左端</param>
    /// <param name="baseline">標識の文字のベースライン</param>
    /// <param name="format">座標を不変カルチャの文字列にする関数</param>
    /// <remarks>
    /// SVG の <c>text-decoration-style</c> はブラウザで効かないので、線の要素で描く。
    /// </remarks>
    public static string? GetSvgUnderline(
        ColumnKeyMark mark,
        bool isLogical,
        double x,
        double baseline,
        Func<double, string> format
    )
    {
        if (!isLogical || GetUnderlineWidth(mark) <= 0)
        {
            return null;
        }

        var y = format(baseline + LogicalUnderlineOffset);

        return $"<line x1=\"{format(x)}\" y1=\"{y}\" x2=\"{format(x + GetUnderlineWidth(mark))}\" y2=\"{y}\""
            + $" stroke=\"{GetColor(mark)}\" stroke-width=\"{format(LogicalUnderlineThickness)}\""
            + $" stroke-dasharray=\"{RelationLineDash.SvgDashArray(LogicalUnderlineThickness)}\"/>";
    }

    private static (TextDecorationCollection? Decorations, Pen? Pen) UnderlineOf(
        ColumnKeyMark mark
    ) =>
        mark switch
        {
            ColumnKeyMark.ForeignKey => (ForeignKeyUnderline, ForeignKeyUnderlinePen),
            ColumnKeyMark.Unique => (UniqueUnderline, UniqueUnderlinePen),
            _ => (null, null),
        };

    private static Pen CreateUnderlinePen(string hexColor)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexColor));
        brush.Freeze();
        // 破片の端は平ら（リレーションの破線・SVG の既定の butt とそろえ、破片の長さに端の飾りを足さない）
        var pen = new Pen(brush, LogicalUnderlineThickness)
        {
            DashStyle = RelationLineDash.DashStyle,
            DashCap = PenLineCap.Flat,
        };
        pen.Freeze();

        return pen;
    }

    private static TextDecorationCollection CreateUnderline(Pen pen)
    {
        // ベースラインを基準にずらす（フォントの下線の位置に任せると、印刷・SVG の位置とそろわない）
        var decoration = new TextDecoration(
            TextDecorationLocation.Baseline,
            pen,
            LogicalUnderlineOffset,
            TextDecorationUnit.Pixel,
            TextDecorationUnit.Pixel
        );
        var collection = new TextDecorationCollection { decoration };
        collection.Freeze();

        return collection;
    }
}
