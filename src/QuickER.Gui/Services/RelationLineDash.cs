using System.Globalization;
using System.Windows.Media;
using QuickER.ViewModels;

namespace QuickER.Services;

/// <summary>破線で描くリレーションの線（<see cref="RelationshipViewModel.IsLineDashed"/>）の破線の形</summary>
/// <remarks>
/// <para>
/// 画面のキャンバス（MainWindow.xaml の線と自己参照のループ）・印刷（<see cref="DiagramVectorRenderer"/>）・
/// SVG 出力（<see cref="ImageExportService.BuildSvg"/>）が同じ形を共有する。PNG 出力は画面のキャンバスをそのまま描く。
/// 破線にするかの判定は <see cref="RelationshipViewModel.IsLineDashed"/> の 1 か所だけが持ち、ここは形だけを持つ。
/// </para>
/// <para>
/// 破線は線の形だけを変え、線の経路・位置・太さ・端点の印・ラベルは変えない。線の端は平ら
/// （WPF の <see cref="PenLineCap.Flat"/>・SVG の既定の butt）で、破片の長さに端の飾りを足さない。
/// </para>
/// </remarks>
public static class RelationLineDash
{
    /// <summary>破片と隙間の長さ（線の太さを 1 とする。WPF の <c>StrokeDashArray</c>・<see cref="DashStyle"/> と同じ単位）</summary>
    private static readonly double[] Lengths = [4, 3];

    /// <summary>画面の線（Shape の <c>StrokeDashArray</c>）に当てる破線の並び</summary>
    public static DoubleCollection StrokeDashArray { get; } = CreateStrokeDashArray();

    /// <summary>印刷の線（<see cref="Pen.DashStyle"/>）に当てる破線の形</summary>
    public static DashStyle DashStyle { get; } = CreateDashStyle();

    /// <summary>SVG の <c>stroke-dasharray</c> の値（線の太さを掛けた長さ・不変カルチャ）</summary>
    /// <param name="strokeThickness">線の太さ</param>
    public static string SvgDashArray(double strokeThickness) =>
        string.Join(
            " ",
            Lengths.Select(length =>
                (length * strokeThickness).ToString("0.##", CultureInfo.InvariantCulture)
            )
        );

    private static DoubleCollection CreateStrokeDashArray()
    {
        var collection = new DoubleCollection(Lengths);
        collection.Freeze();

        return collection;
    }

    private static DashStyle CreateDashStyle()
    {
        var style = new DashStyle(Lengths, 0);
        style.Freeze();

        return style;
    }
}
