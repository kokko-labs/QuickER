using System.Windows.Controls;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.Mock;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.AI.Mock.Dialog;

/// <summary>
/// <see cref="MockGenerationDialog"/> の API キー接続の設定のパネルが、会話のターンの実行中だけ無効になることを検証するテストクラス
/// </summary>
/// <remarks>
/// VM の操作の列の表（<see cref="MockDialogTests"/>）では XAML の束縛の漏れが見えないので、実の XAML を読み込んでパネルの
/// 有効・無効を見る。束縛は論理ツリーで届くので、ダイアログは画面に出さない（プレビューの WebView2 を起こさない）。
/// </remarks>
public sealed class MockDialogConnectionPanelTests
{
    [Fact(
        DisplayName = "モック生成のダイアログの API キー接続の設定のパネルは、ターンの実行中だけ無効になる"
    )]
    public void ApiKeyPanel_DisabledDuringTurn_AndReenabledAfter() =>
        WpfApplicationTestSupport.RunSta(CheckPanel);

    private static void CheckPanel()
    {
        WpfApplicationTestSupport.EnsureApplicationResources();

        using var harness = new MockDialogHarness();
        var vm = harness.Create();
        var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
            new MockGenerationDialog(
                vm,
                new RecordingShutdownFailureReporter(),
                new FakeCodexAppServerClient(),
                new DisposeTrackingClaudeCodeClient(),
                new FakeCopilotRuntimeClient()
            )
        );
        WpfApplicationTestSupport.DoEvents();

        var tabs = dialog.FindName("BackendTabs") as TabControl;
        tabs.Should().NotBeNull("接続方式のタブがある");
        var panel =
            tabs!
                .Items.OfType<TabItem>()
                .SingleOrDefault(tab => tab.Tag is ErChatBackendKind.ApiKey)
                ?.Content as StackPanel;
        panel.Should().NotBeNull("API キーのタブの中身は設定のパネル");
        panel!.IsEnabled.Should().BeTrue("ターンの外では編集できる");

        vm.IsTurnInProgress = true;
        WpfApplicationTestSupport.DoEvents();
        panel.IsEnabled.Should().BeFalse("ターンの実行中は API キー接続の設定のパネルを無効にする");

        vm.IsTurnInProgress = false;
        WpfApplicationTestSupport.DoEvents();
        panel.IsEnabled.Should().BeTrue("ターンが終われば編集できる");
    }
}
