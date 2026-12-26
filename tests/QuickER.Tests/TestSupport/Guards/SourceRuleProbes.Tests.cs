namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：テストの土台（tests のソースの書き方）</summary>
/// <remarks>
/// このファイルも tests を文字列で読む規則（プロバイダの指定・フォーカス依存の目印・MainWindow の生成）の範囲に入る。
/// 拾わせたい綴りは割った定数から補間で組み立て、このファイルの本文には現れないようにする。
/// </remarks>
internal static partial class SourceRuleProbes
{
    /// <summary>プロバイダを指定する呼び出しの前半（綴りを割る）</summary>
    private const string ProviderUse = ".Use";

    /// <summary>フォーカス依存の目印（綴りを割る）</summary>
    private const string KeyboardFocusMarker = "IsKeyboard" + "Focus";

    private const string PrimaryDeviceMarker = "Keyboard." + "PrimaryDevice";

    private const string KeyboardFocusCallMarker = "Keyboard." + "Focus(";

    private const string MoveFocusMarker = "Move" + "Focus(";

    private const string DeactivatedMarker = "Deac" + "tivated";

    /// <summary>実際の外部変更の監視を作る目印（綴りを割る）</summary>
    private const string WatcherMarker = "new Document" + "FileWatcher(";

    /// <summary>スレッドプールで届くアクティブ化の合図・エンジンの破棄・強制クローズの目印（綴りを割る）</summary>
    private const string ListenMarker = "ListenFor" + "Activation(";

    private const string DisposeAllMarker = "EngineShutdown." + "DisposeAll(";

    private const string ForceCloseMarker = ".Force" + "Close()";

    private const string ShutdownEnginesMarker = "Shutdown" + "Engines(";

    /// <summary>合成の入力の目印と、実際のマウスのボタンを混ぜない部品の呼び出し（綴りを割る）</summary>
    private const string ProcessInputMarker = "InputManager.Current." + "ProcessInput";

    private const string MouseButtonArgsMarker = "new Mouse" + "ButtonEventArgs(";

    private const string MouseArgsMarker = "new Mouse" + "EventArgs(";

    private const string MouseWheelArgsMarker = "new Mouse" + "WheelEventArgs(";

    private const string KeyArgsMarker = "new Key" + "EventArgs(";

    private const string InputIsolationCall = "PhysicalInputKeys." + "Isolate(";

    /// <summary>MainWindow の生成（綴りを割る）</summary>
    private const string MainWindowCreation = "new MainWindow" + "(";

    /// <summary>テストの一時フォルダの親の名前（綴りを割る）</summary>
    private const string TestTempRoot = "QuickER" + "Tests";

    /// <summary>TEMP の直下に一時フォルダを作る BCL の呼び出し（綴りを割る）</summary>
    private const string CreateTempSubdirectory = "CreateTemp" + "Subdirectory";

    private static IEnumerable<SourceRuleProbe> Tests() =>
        [
            // 閉じ括弧の直後に共通の設定が無い呼び出しを拾う（引数の中の文字列・文字のリテラルの括弧は数えない・コメントを挟むのも
            // 直後ではない）。直後に続くもの（改行を挟むもの・逐語的文字列の "" を含むもの）と、別の Use の呼び出しは拾わない
            new SourceRuleProbe(
                "ef-core-provider-cache-limit-forms",
                "ef-core-provider-cache-limit",
                [
                    new ProbeFile(
                        "Probe.cs",
                        $$"""
                        internal static class Probe
                        {
                            public static void Hits(DbContextOptionsBuilder b)
                            {
                                b{{ProviderUse}}Sqlite("Data Source=:memory:").EnableSensitiveDataLogging();
                                _ = b{{ProviderUse}}SqlServer(Connection("(", ')')).Options;
                                b{{ProviderUse}}Npgsql(x)
                                    // shared options must follow the call directly
                                    .IgnoreServiceProviderCacheLimit();
                            }

                            public static void Misses(DbContextOptionsBuilder b)
                            {
                                b{{ProviderUse}}Sqlite("a)b").IgnoreServiceProviderCacheLimit();
                                b{{ProviderUse}}Oracle(@"x"")y")
                                    .IgnoreServiceProviderCacheLimit();
                                b{{ProviderUse}}MySql(Pick(')', "(")).IgnoreServiceProviderCacheLimit();
                                b.UseInMemoryDatabase("x");
                            }
                        }
                        """,
                        ProviderUse + "Sqlite(",
                        ProviderUse + "SqlServer(",
                        ProviderUse + "Npgsql("
                    ),
                ]
            ),
            // 文字列で読む規則は、条件コンパイルの外れる分岐の中の呼び出しも拾う
            new SourceRuleProbe(
                "ef-core-provider-cache-limit-inactive-branch",
                "ef-core-provider-cache-limit",
                [
                    new ProbeFile(
                        "Probe.cs",
                        $$"""
                        internal static class Probe
                        {
                            public static object Build(DbContextOptionsBuilder b)
                            {
                        #if QUICKER_PROBE_BRANCH
                                return b{{ProviderUse}}MySQL("x").Options;
                        #else
                                return b;
                        #endif
                            }
                        }
                        """,
                        ProviderUse + "MySQL("
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 目印を含むのに Collection 属性の無いファイルを 1 件拾う（コメントの中の目印・別のコレクションの属性も）。属性
            // （TestSupport. の有無を問わない）のあるファイルと、目印の無いファイルは拾わない
            new SourceRuleProbe(
                "window-activation-collection-forms",
                "window-activation-collection",
                [
                    new ProbeFile(
                        "Hit.cs",
                        $$"""
                        public class FocusTests
                        {
                            public void Check(UIElement element) => _ = element.{{KeyboardFocusMarker}}ed;
                        }
                        """,
                        "Collection 属性の無いフォーカス依存のソース"
                    ),
                    new ProbeFile(
                        "Comment.cs",
                        $$"""
                        // calls {{MoveFocusMarker}}) indirectly
                        public class CommentTests { }
                        """,
                        "Collection 属性の無いフォーカス依存のソース"
                    ),
                    new ProbeFile(
                        "OtherCollection.cs",
                        $$"""
                        [Collection("Other")]
                        public class OtherTests
                        {
                            public void Check() => {{KeyboardFocusCallMarker}}null);
                        }
                        """,
                        "Collection 属性の無いフォーカス依存のソース"
                    ),
                    new ProbeFile(
                        "Marked.cs",
                        $$"""
                        [Collection(TestSupport.WindowActivationTestCollection.Name)]
                        public class MarkedTests
                        {
                            public void Check() => _ = {{PrimaryDeviceMarker}};
                        }
                        """
                    ),
                    new ProbeFile(
                        "MarkedShort.cs",
                        $$"""
                        [Collection(WindowActivationTestCollection.Name)]
                        public class MarkedShortTests
                        {
                            public void Check(Window window) => window.{{DeactivatedMarker}} += (_, _) => { };
                        }
                        """
                    ),
                    new ProbeFile("Plain.cs", "public class PlainTests { }\n"),
                ]
            ),
            // 5 つの目印のどれでも 1 ファイル 1 件拾い（2 つ含んでも 1 件）、目印の無いファイルは拾わない
            new SourceRuleProbe(
                "window-activation-markers-forms",
                "window-activation-markers",
                [
                    new ProbeFile(
                        "A.cs",
                        $"_ = e.{KeyboardFocusMarker}ed;\n",
                        "フォーカス依存の目印"
                    ),
                    new ProbeFile("B.cs", $"_ = {PrimaryDeviceMarker};\n", "フォーカス依存の目印"),
                    new ProbeFile(
                        "C.cs",
                        $"{KeyboardFocusCallMarker}e);\n",
                        "フォーカス依存の目印"
                    ),
                    new ProbeFile("D.cs", $"e.{MoveFocusMarker}r);\n", "フォーカス依存の目印"),
                    new ProbeFile(
                        "E.cs",
                        $"w.{DeactivatedMarker} += h;\nw.{MoveFocusMarker}r);\n",
                        "フォーカス依存の目印"
                    ),
                    new ProbeFile("Plain.cs", "_ = e.IsFocused;\n"),
                ]
            ),
            // スレッドプール待ちの目印（5 つのどれか）を含むのに単独で走るコレクションの属性の無いファイルを 1 件拾う（コメントの
            // 中の目印・並列のコレクションの属性も）。ThreadPoolDelivery か WindowActivation の属性（TestSupport. の有無を
            // 問わない）のあるファイルと、目印の無いファイルは拾わない
            new SourceRuleProbe(
                "thread-pool-delivery-collection-forms",
                "thread-pool-delivery-collection",
                [
                    new ProbeFile(
                        "Hit.cs",
                        $$"""
                        public class WatcherTests
                        {
                            public void Check() => _ = {{WatcherMarker}});
                        }
                        """,
                        "単独で走るコレクションに無いスレッドプール待ちのテスト"
                    ),
                    new ProbeFile(
                        "Comment.cs",
                        $$"""
                        // creates {{WatcherMarker}}) indirectly
                        public class CommentTests { }
                        """,
                        "単独で走るコレクションに無いスレッドプール待ちのテスト"
                    ),
                    new ProbeFile(
                        "Listen.cs",
                        $$"""
                        public class GuardTests
                        {
                            public void Check(Guard g) => g.{{ListenMarker}}() => { });
                        }
                        """,
                        "単独で走るコレクションに無いスレッドプール待ちのテスト"
                    ),
                    new ProbeFile(
                        "DisposeAll.cs",
                        $$"""
                        public class ShutdownTests
                        {
                            public void Check() => {{DisposeAllMarker}}TimeSpan.FromSeconds(5));
                        }
                        """,
                        "単独で走るコレクションに無いスレッドプール待ちのテスト"
                    ),
                    new ProbeFile(
                        "ForceClose.cs",
                        $$"""
                        public class DialogTests
                        {
                            public void Check(Dialog dialog) => dialog{{ForceCloseMarker}};
                        }
                        """,
                        "単独で走るコレクションに無いスレッドプール待ちのテスト"
                    ),
                    new ProbeFile(
                        "ShutdownEngines.cs",
                        $$"""
                        public class RowsTests
                        {
                            public void Check(Vm vm) => vm.{{ShutdownEnginesMarker}}TimeSpan.FromSeconds(60));
                        }
                        """,
                        "単独で走るコレクションに無いスレッドプール待ちのテスト"
                    ),
                    new ProbeFile(
                        "OtherCollection.cs",
                        $$"""
                        [Collection(TestSupport.ProcessWideSettingTestCollection.Name)]
                        public class OtherTests
                        {
                            public void Check() => _ = {{WatcherMarker}}150);
                        }
                        """,
                        "単独で走るコレクションに無いスレッドプール待ちのテスト"
                    ),
                    new ProbeFile(
                        "WindowActivation.cs",
                        $$"""
                        [Collection(TestSupport.WindowActivationTestCollection.Name)]
                        public class FocusedDialogTests
                        {
                            public void Check(Dialog dialog) => dialog{{ForceCloseMarker}};
                        }
                        """
                    ),
                    new ProbeFile(
                        "WindowActivationShort.cs",
                        $$"""
                        [Collection(WindowActivationTestCollection.Name)]
                        public class FocusedShortTests
                        {
                            public void Check() => {{DisposeAllMarker}}TimeSpan.FromSeconds(5));
                        }
                        """
                    ),
                    new ProbeFile(
                        "Marked.cs",
                        $$"""
                        [Collection(TestSupport.ThreadPoolDeliveryTestCollection.Name)]
                        public class MarkedTests
                        {
                            public void Check() => _ = {{WatcherMarker}});
                        }
                        """
                    ),
                    new ProbeFile(
                        "MarkedShort.cs",
                        $$"""
                        [Collection(ThreadPoolDeliveryTestCollection.Name)]
                        public class MarkedShortTests
                        {
                            public void Check() => _ = {{WatcherMarker}}250);
                        }
                        """
                    ),
                    new ProbeFile(
                        "Plain.cs",
                        "public class PlainTests { DocumentFileWatcher? watcher; }\n"
                    ),
                ]
            ),
            // 目印は 1 ファイル 1 件拾い（2 つ含んでも・別の目印を並べても 1 件）、目印ごとに拾い、型・メソッドの名前だけのファイルは拾わない
            new SourceRuleProbe(
                "thread-pool-delivery-markers-forms",
                "thread-pool-delivery-markers",
                [
                    new ProbeFile(
                        "A.cs",
                        $"_ = {WatcherMarker});\n_ = {WatcherMarker}150);\n",
                        "スレッドプール待ちの目印"
                    ),
                    new ProbeFile(
                        "Mixed.cs",
                        $"g.{ListenMarker}a);\n{DisposeAllMarker}t);\n",
                        "スレッドプール待ちの目印"
                    ),
                    new ProbeFile(
                        "F.cs",
                        $"dialog{ForceCloseMarker};\n",
                        "スレッドプール待ちの目印"
                    ),
                    new ProbeFile(
                        "S.cs",
                        $"vm.{ShutdownEnginesMarker}t);\n",
                        "スレッドプール待ちの目印"
                    ),
                    new ProbeFile(
                        "Plain.cs",
                        "DocumentFileWatcher? watcher = null;\nvar m = nameof(Dialog.ForceClose);\nEngineShutdown.Run();\n"
                    ),
                ]
            ),
            // 文字列で読む必須の規則は、条件コンパイルの外れる分岐の中の目印でも満たされる
            new SourceRuleProbe(
                "thread-pool-delivery-markers-inactive-branch",
                "thread-pool-delivery-markers",
                [
                    new ProbeFile(
                        "Probe.cs",
                        $$"""
                        public class WatcherTests
                        {
                        #if QUICKER_PROBE_BRANCH
                            public void Check() => _ = {{WatcherMarker}});
                        #endif
                        }
                        """,
                        "スレッドプール待ちの目印"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 文字列で読む必須の規則は、条件コンパイルの外れる分岐の中の目印でも満たされる
            new SourceRuleProbe(
                "window-activation-markers-inactive-branch",
                "window-activation-markers",
                [
                    new ProbeFile(
                        "Probe.cs",
                        $$"""
                        public class FocusTests
                        {
                        #if QUICKER_PROBE_BRANCH
                            public void Check(Window window) => window.{{DeactivatedMarker}} += (_, _) => { };
                        #endif
                        }
                        """,
                        "フォーカス依存の目印"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 合成の入力の目印を含むのに部品の呼び出しの無いファイルを 1 件拾う（コメントの中の目印も・目印を 2 つ含んでも 1 件）。
            // 部品を呼ぶファイルと、目印の無いファイル（ClickEvent を直接発火するだけ）は拾わない
            new SourceRuleProbe(
                "synthetic-input-isolation-forms",
                "synthetic-input-isolation",
                [
                    new ProbeFile(
                        "Hit.cs",
                        $$"""
                        public class SpaceTests
                        {
                            public void Press(PresentationSource s) =>
                                {{ProcessInputMarker}}({{KeyArgsMarker}}k, s, 0, Key.Space));
                        }
                        """,
                        "実際のマウスのボタン・修飾キーを混ぜるおそれのある合成の入力"
                    ),
                    new ProbeFile(
                        "Comment.cs",
                        $$"""
                        // raises {{MouseWheelArgsMarker}}...) indirectly
                        public class CommentTests { }
                        """,
                        "実際のマウスのボタン・修飾キーを混ぜるおそれのある合成の入力"
                    ),
                    new ProbeFile(
                        "Isolated.cs",
                        $$"""
                        public class DragTests
                        {
                            public void Press(UIElement e)
                            {
                                using var mouse = {{InputIsolationCall}});
                                mouse.WaitAndPin();
                                e.RaiseEvent({{MouseButtonArgsMarker}}Mouse.PrimaryDevice, 0, MouseButton.Left));
                            }
                        }
                        """
                    ),
                    new ProbeFile(
                        "ClickOnly.cs",
                        "public class ClickTests { void C(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); }\n"
                    ),
                ]
            ),
            // 5 つの目印のどれでも 1 ファイル 1 件拾い（2 つ含んでも 1 件）、目印の無いファイルは拾わない
            new SourceRuleProbe(
                "synthetic-input-markers-forms",
                "synthetic-input-markers",
                [
                    new ProbeFile("A.cs", $"{ProcessInputMarker}(e);\n", "合成の入力の目印"),
                    new ProbeFile(
                        "B.cs",
                        $"_ = {MouseButtonArgsMarker}d, 0, b);\n",
                        "合成の入力の目印"
                    ),
                    new ProbeFile("C.cs", $"_ = {MouseArgsMarker}d, 0);\n", "合成の入力の目印"),
                    new ProbeFile(
                        "D.cs",
                        $"_ = {MouseWheelArgsMarker}d, 0, 120);\n",
                        "合成の入力の目印"
                    ),
                    new ProbeFile(
                        "E.cs",
                        $"_ = {KeyArgsMarker}k, s, 0, Key.A);\n{ProcessInputMarker}(e);\n",
                        "合成の入力の目印"
                    ),
                    new ProbeFile("Plain.cs", "_ = new RoutedEventArgs(ButtonBase.ClickEvent);\n"),
                ]
            ),
            // 窓の前面を取りに行く書き方（受け手つき・受け手なしの Activate()・SetForegroundWindow の宣言と呼び出し）を拾い、
            // スレッドの中だけのアクティブ化・引数のある Activate・名前の違う API・文字列とコメントの中の綴りは拾わない
            new SourceRuleProbe(
                "gui-test-foreground-activation-forms",
                "gui-test-foreground-activation",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.Runtime.InteropServices;
                        using System.Windows;

                        internal sealed class ProbeWindow : Window
                        {
                            public void Hits(Window other, IntPtr handle)
                            {
                                other.Activate();
                                Activate();
                                SetForegroundWindow(handle);
                            }

                            public void Misses(Window other, Activator activator)
                            {
                                TestWindowActivation.ActivateWithinThread(other);
                                activator.Activate(other);
                                AllowSetForegroundWindow(-1);
                                _ = "other.Activate()";
                                // other.Activate();
                            }

                            [DllImport("user32.dll")]
                            private static extern bool SetForegroundWindow(IntPtr hWnd);

                            [DllImport("user32.dll")]
                            private static extern bool AllowSetForegroundWindow(int processId);
                        }
                        """,
                        "Window.Activate",
                        "Window.Activate",
                        "SetForegroundWindow",
                        "SetForegroundWindow"
                    ),
                ]
            ),
            // MainWindow の生成をコメントの中も含めて 1 出現 1 件拾い、名前が MainWindow で始まる別の型の生成は拾わない
            new SourceRuleProbe(
                "wpf-main-window-creations-forms",
                "wpf-main-window-creations",
                [
                    new ProbeFile(
                        "Probe.cs",
                        $$"""
                        internal static class Probe
                        {
                            // do not write {{MainWindowCreation}}...) directly
                            public static object Create(object vm) => {{MainWindowCreation}}vm);

                            public static object Misses() => new MainWindowViewModel();
                        }
                        """,
                        MainWindowCreation,
                        MainWindowCreation
                    ),
                ]
            ),
            // 完全修飾・using static・別名の呼び出しも拾い、入口・文字列は拾わない
            new SourceRuleProbe(
                "direct-roslyn-parses-forms",
                "direct-roslyn-parses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using Microsoft.CodeAnalysis.CSharp;
                        using QuickER.Tests.TestSupport;
                        using static Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree;
                        using T = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree;

                        internal static class Probe
                        {
                            public static void Hits(string text)
                            {
                                CSharpSyntaxTree.ParseText(text);
                                Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(text);
                                SyntaxFactory.ParseSyntaxTree(text);
                                ParseText(text);
                                T.ParseText(text);
                            }

                            public static void Misses(string text)
                            {
                                ConditionalSourceParse.Parse(text);
                                Microsoft.CodeAnalysis.Text.SourceText.From(text);
                                _ = "CSharpSyntaxTree.ParseText(text)";
                            }
                        }
                        """,
                        "ParseText",
                        "ParseText",
                        "ParseSyntaxTree",
                        "ParseText",
                        "ParseText"
                    ),
                ]
            ),
            // 構文の規則は、条件コンパイルの外れる分岐の中の呼び出しも拾う
            new SourceRuleProbe(
                "direct-roslyn-parses-inactive-branch",
                "direct-roslyn-parses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using Microsoft.CodeAnalysis.CSharp;

                        internal static class Probe
                        {
                            public static void Parse(string text)
                            {
                        #if QUICKER_PROBE_BRANCH
                                CSharpSyntaxTree.ParseText(text);
                        #endif
                            }
                        }
                        """,
                        "ParseText"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 条件の無い PropertyGroup の中の true（大小・前後の空白を問わない）だけを拾う。コメントの中の表記・false・条件つきの
            // PropertyGroup と要素・PropertyGroup の外の同名の要素は拾わない
            new SourceRuleProbe(
                "test-host-server-gc-forms",
                "test-host-server-gc",
                [
                    new ProbeFile(
                        "Probe.csproj",
                        """
                        <Project Sdk="Microsoft.NET.Sdk">
                          <!-- <PropertyGroup><ServerGarbageCollection>true</ServerGarbageCollection></PropertyGroup> -->
                          <PropertyGroup>
                            <!-- <ServerGarbageCollection>true</ServerGarbageCollection> -->
                            <ServerGarbageCollection>false</ServerGarbageCollection>
                            <ServerGarbageCollection Condition="'$(CI)' == 'true'">true</ServerGarbageCollection>
                            <ServerGarbageCollection> True </ServerGarbageCollection>
                          </PropertyGroup>
                          <PropertyGroup Condition="'$(Configuration)' == 'Release'">
                            <ServerGarbageCollection>true</ServerGarbageCollection>
                          </PropertyGroup>
                          <ItemGroup>
                            <ServerGarbageCollection>true</ServerGarbageCollection>
                          </ItemGroup>
                          <PropertyGroup>
                            <ServerGarbageCollection>true</ServerGarbageCollection>
                          </PropertyGroup>
                        </Project>
                        """,
                        "ServerGarbageCollection=true",
                        "ServerGarbageCollection=true"
                    ),
                ]
            ),
            // 親の名前を含む文字列リテラル（そのもの・前置きの連結・逐語的・生の文字列）と補間の文字の部分、CreateTempSubdirectory の
            // 呼び出し（完全修飾・using static）を拾う。コメント・TestTempFolder の使い方・別の名前・別の呼び出しは拾わない
            new SourceRuleProbe(
                "test-temp-folder-root-copies-forms",
                "test-temp-folder-root-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        $$""""
                        using System.IO;
                        using static System.IO.Directory;

                        internal static class Probe
                        {
                            public static void Hits(string id)
                            {
                                _ = Path.Combine(Path.GetTempPath(), "{{TestTempRoot}}", id);
                                _ = Path.Combine(Path.GetTempPath(), "{{TestTempRoot}}_" + id);
                                _ = $"{{TestTempRoot}}-blocked-{id}";
                                _ = @"C:\{{TestTempRoot}}\x";
                                _ = """{{TestTempRoot}}""";
                                Directory.{{CreateTempSubdirectory}}("quicker-");
                                System.IO.Directory.{{CreateTempSubdirectory}}();
                                {{CreateTempSubdirectory}}("x");
                            }

                            public static void Misses(string id)
                            {
                                // %TEMP%\{{TestTempRoot}}\<guid> is made by TestTempFolder
                                using var temp = new TestTempFolder();
                                _ = Path.Combine(TestTempFolder.Root, "copilot-bin");
                                _ = Path.Combine(temp.Path, "QuickERTest", id);
                                Directory.CreateDirectory(temp.Path);
                                _ = Path.GetTempFileName();
                            }
                        }
                        """",
                        $"\"{TestTempRoot}\"",
                        $"\"{TestTempRoot}\"",
                        $"\"{TestTempRoot}\"",
                        $"\"{TestTempRoot}\"",
                        $"\"{TestTempRoot}\"",
                        CreateTempSubdirectory,
                        CreateTempSubdirectory,
                        CreateTempSubdirectory
                    ),
                ]
            ),
            // 構文の規則は、条件コンパイルの外れる分岐の中のリテラル・呼び出しも拾う
            new SourceRuleProbe(
                "test-temp-folder-root-copies-inactive-branch",
                "test-temp-folder-root-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        $$"""
                        using System.IO;

                        internal static class Probe
                        {
                            public static string Folder()
                            {
                        #if QUICKER_PROBE_BRANCH
                                Directory.{{CreateTempSubdirectory}}("quicker-");
                                return Path.Combine(Path.GetTempPath(), "{{TestTempRoot}}");
                        #else
                                return "";
                        #endif
                            }
                        }
                        """,
                        CreateTempSubdirectory,
                        $"\"{TestTempRoot}\""
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // データベースを作る文を、そのまま・補間・前後の文と 1 つの文字列・連結で切れた語・生の文字列・ひな形・括弧の中・名前だけ変数・
            // 小文字・名前つきの定数で拾い、1 つの式は 1 件に数える。MySQL の文（バッククォートの引用・root の口の引数）・コメント・
            // DROP と ALTER・入口の呼び出し・語の一部は拾わない
            new SourceRuleProbe(
                "sqlserver-create-database-entry-forms",
                "sqlserver-create-database-entry",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """"
                        using System.Threading.Tasks;

                        internal static class Probe
                        {
                            private const string Named = "CREATE DATABASE named";

                            public static async Task Hits(Fixture fixture, string name, string quoted)
                            {
                                await fixture.ExecuteAsync("CREATE DATABASE x");
                                await fixture.ExecuteAsync($"CREATE DATABASE [{name}] COLLATE Latin1_General_100_BIN2;");
                                await fixture.ExecuteAsync($"IF DB_ID(N'{name}') IS NOT NULL DROP DATABASE [{name}]; CREATE DATABASE [{name}]; ALTER DATABASE [{name}] SET RECOVERY SIMPLE;");
                                await fixture.ExecuteAsync("CREATE " + "DATABASE x");
                                await fixture.ExecuteAsync("CREATE DATA" + ("BASE " + name));
                                await fixture.ExecuteAsync(name + "; " + $"CREATE DATABASE [{name}]");
                                await fixture.ExecuteAsync($"""
                                    IF DB_ID(N'{name}') IS NULL
                                    CREATE
                                        DATABASE [{name}];
                                    """);
                                await fixture.ExecuteAsync(string.Format("CREATE DATABASE [{0}]", name));
                                await fixture.ExecuteAsync("CREATE DATABASE " + quoted);
                                await fixture.ExecuteAsync($"create database {quoted}");
                                await fixture.ExecuteAsync(name + (quoted == "" ? "CREATE DATABASE a" : ""));
                            }

                            public static async Task Misses(Fixture fixture, string name)
                            {
                                // CREATE DATABASE x
                                await fixture.CreateDatabaseAsync(name);
                                await fixture.ExecuteAsync($"DROP DATABASE IF EXISTS [{name}]");
                                await fixture.ExecuteAsync($"ALTER DATABASE [{name}] SET RECOVERY SIMPLE");
                                await fixture.ExecuteAsync("CREATE TABLE database_x (id int)");
                                await fixture.ExecuteAsync("CREATE DATABASES");
                                await fixture.ExecuteAsync($"DROP DATABASE IF EXISTS `{name}`;CREATE DATABASE `{name}`;");
                                await fixture.ExecuteAsync("CREATE DATABASE IF NOT EXISTS `x`;" + $"USE `{name}`;");
                                await fixture.ExecuteAsRootAsync($"DROP DATABASE IF EXISTS x; CREATE DATABASE x; GRANT SELECT ON x.* TO '{name}'@'%';");
                            }
                        }
                        """",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE",
                        "CREATE DATABASE"
                    ),
                ]
            ),
            // 構文の規則は、条件コンパイルの外れる分岐の中の文も拾う
            new SourceRuleProbe(
                "sqlserver-create-database-entry-inactive-branch",
                "sqlserver-create-database-entry",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static string Sql(string name)
                            {
                        #if QUICKER_PROBE_BRANCH
                                return $"CREATE DATABASE [{name}]";
                        #else
                                return "";
                        #endif
                            }
                        }
                        """,
                        "CREATE DATABASE"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 値の端の 7 つの形（日時の範囲の端・1 tick・datetime の刻み・TimeSpan の端・浮動小数点の端・2^24 と 2^53・
            // 非 ASCII の短い文字列）を拾う。非 ASCII の文字列は生文字列の中にエスケープの表記で書く（トークンの値で拾う）。
            // 修飾した型の名前・条件付きアクセス・長整数のリテラル・アンダースコア区切りのリテラルも拾う
            new SourceRuleProbe(
                "value-edge-literal-copies-forms",
                "value-edge-literal-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;

                        internal static class Probe
                        {
                            public static void Hits()
                            {
                                var a = new DateTime(1752, 12, 31);
                                var b = new DateTimeOffset(9999, 1, 1, 0, 0, 0, TimeSpan.Zero);
                                var c = new DateOnly(1, 1, 1);
                                var c2 = new System.DateTime(1753, 1, 1);
                                var d = a.AddTicks(-1);
                                var e = a.AddTicks(1);
                                var e2 = a.AddTicks(1L);
                                DateTime? maybe = a;
                                var e3 = maybe?.AddTicks(1);
                                var f = a.AddTicks(31_000);
                                var g = TimeSpan.FromTicks(66667);
                                var h = TimeSpan.TicksPerSecond / 300;
                                var k = TimeSpan.FromDays(1);
                                var l = TimeSpan.MaxValue;
                                var m = TimeSpan.FromHours(838);
                                var n = float.Epsilon;
                                var o = -0.0;
                                var p = -0.0f;
                                var q = -0f;
                                var r = 16777216;
                                var s = 9007199254740993L;
                                var v = "日";
                                var w = "Ｚé";
                                var w2 = "é";
                                var w3 = "Ж";
                                var w4 = "ñ";
                            }
                        }
                        """,
                        "日時の範囲の端",
                        "日時の範囲の端",
                        "日時の範囲の端",
                        "日時の範囲の端",
                        "1 tick の端",
                        "1 tick の端",
                        "1 tick の端",
                        "1 tick の端",
                        "datetime の刻み",
                        "datetime の刻み",
                        "datetime の刻み",
                        "TimeSpan の端",
                        "TimeSpan の端",
                        "TimeSpan の端",
                        "浮動小数点の端",
                        "浮動小数点の端",
                        "浮動小数点の端",
                        "浮動小数点の端",
                        "2^24・2^53 の端",
                        "2^24・2^53 の端",
                        "ASCII の外の文字",
                        "ASCII の外の文字",
                        "ASCII の外の文字",
                        "ASCII の外の文字",
                        "ASCII の外の文字"
                    ),
                ]
            ),
            // ほかの年・±1 でない tick・刻みの値の外の引数・刻みでない位置の同じ数・Unspecified・端でない TimeSpan・通常のゼロ・2^24 の手前・
            // 型の端でない名前・Kind と型の端（BCL の定数が正本なので拾わない）・8 文字以上の非 ASCII の文字列・平仮名と和文の約物を含む短い文言・ASCII の文字列・コメントと文字列の中の形・型を書かない new は拾わない
            new SourceRuleProbe(
                "value-edge-literal-copies-nonforms",
                "value-edge-literal-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;

                        internal static class Probe
                        {
                            // new DateTime(1752, 1, 1) DateTimeKind.Utc long.MaxValue
                            public static void Misses(DateTime a, Settings settings)
                            {
                                var a1 = new DateTime(2024, 1, 1);
                                var a2 = new DateTime(1754, 1, 1);
                                var a3 = new Version(1900, 1);
                                DateTime a4 = new(1900, 1, 1);
                                var b1 = a.AddTicks(2);
                                var b2 = a.AddTicks(-2);
                                var b3 = a.AddTicks(30_000);
                                var c1 = 31_000;
                                var c2 = Math.Max(31000, 1);
                                var c3 = TimeSpan.TicksPerSecond / 3;
                                var d1 = DateTimeKind.Unspecified;
                                var d2 = DateTimeKind.Utc;
                                var d3 = System.DateTimeKind.Local;
                                var e1 = TimeSpan.FromDays(2);
                                var e2 = TimeSpan.FromHours(837);
                                var e3 = TimeSpan.Zero;
                                var f1 = 0.0f;
                                var f2 = -0;
                                var f3 = -1.5;
                                var g1 = 16777215;
                                var g2 = 16777218;
                                var h1 = settings.MaxValue;
                                var h2 = char.MaxValue;
                                var h4 = int.MaxValue;
                                var h5 = System.DateTime.MinValue;
                                var h3 = "new DateTime(1900, 1, 1) int.MaxValue";
                                var i1 = "abc";
                                var i2 = "日本日本日本日";
                                var i3 = "";
                                var i4 = "なし";
                                var i5 = "（行 1）";
                                var i6 = "列・行";
                            }
                        }
                        """
                    ),
                ]
            ),
        ];
}
