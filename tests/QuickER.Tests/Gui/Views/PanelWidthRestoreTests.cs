using System.Globalization;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Services;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.Gui.Views;

/// <summary>
/// 保存した左右のパネルの幅で開いただけのときに、画面が覚えている幅が復元した値から変わるかを測るテストクラス
/// </summary>
/// <remarks>
/// 幅は、パネルの大きさが変わるたびに実際の幅で書き戻される。レイアウトの丸めで端数がずれるかは画面の拡大率で変わるので、
/// 既定の幅だけを表明し、端数の幅は測った値をテストの出力に書く。
/// </remarks>
[Collection(TestSupport.WindowActivationTestCollection.Name)]
public sealed class PanelWidthRestoreTests(ITestOutputHelper output)
{
    /// <summary>開いて何も操作しないときの幅を測る</summary>
    /// <param name="toolboxWidth">左のパネルの保存した幅</param>
    /// <param name="propertyPanelWidth">右のプロパティパネルの保存した幅</param>
    /// <param name="isExact">復元した値のままだと表明するか</param>
    [Theory(DisplayName = "保存した幅で開いただけのときの、左右のパネルの幅")]
    [InlineData(
        PanelVisibilitySettings.DefaultToolboxWidth,
        PanelVisibilitySettings.DefaultPropertyPanelWidth,
        true
    )]
    [InlineData(283.2, 421.7, false)]
    [InlineData(301.33, 655.55, false)]
    public void OpeningOnly_RestoredWidths(
        double toolboxWidth,
        double propertyPanelWidth,
        bool isExact
    )
    {
        var measured = (Toolbox: double.NaN, PropertyPanel: double.NaN, Scale: double.NaN);

        RunInIsolatedWindow(
            (vm, window) =>
                measured = (
                    vm.ToolboxWidth,
                    vm.PropertyPanelWidth,
                    VisualTreeHelper.GetDpi(window).DpiScaleX
                ),
            seed: folder =>
                new GuiAppSettingsStore(folder).Save(
                    new GuiAppSettings
                    {
                        Panels = new PanelVisibilitySettings
                        {
                            ToolboxWidth = toolboxWidth,
                            PropertyPanelWidth = propertyPanelWidth,
                        },
                    }
                )
        );

        output.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"拡大率 {measured.Scale:R}：左 {toolboxWidth:R} → {measured.Toolbox:R}、右 {propertyPanelWidth:R} → {measured.PropertyPanel:R}"
            )
        );

        if (isExact)
        {
            measured.Toolbox.Should().Be(toolboxWidth, "開いただけでは変わらない");
            measured.PropertyPanel.Should().Be(propertyPanelWidth, "開いただけでは変わらない");
        }
    }
}
