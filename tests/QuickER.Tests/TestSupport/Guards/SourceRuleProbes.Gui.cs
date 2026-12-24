namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：アプリ（App・Program の配線・ダイアログ・XAML）</summary>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> Gui() =>
        [
            // 名前空間の接頭辞を問わず DataGrid の要素を拾い、2 属性のどちらかが "False" の明示でないもの（属性なし・True・
            // 小文字の false）を拾う。2 属性とも "False" のものと、名前が DataGrid で始まる別の要素は拾わない
            new SourceRuleProbe(
                "datagrid-row-edits-forms",
                "datagrid-row-edits",
                [
                    new ProbeFile(
                        "Probe.xaml",
                        """
                        <UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                     xmlns:c="clr-namespace:Controls">
                          <StackPanel>
                            <DataGrid x:Name="Ok" CanUserAddRows="False" CanUserDeleteRows="False" />
                            <DataGrid x:Name="NoDelete" CanUserAddRows="False" />
                            <DataGrid x:Name="AddTrue" CanUserAddRows="True" CanUserDeleteRows="False" />
                            <c:DataGrid CanUserAddRows="false" CanUserDeleteRows="False" />
                            <DataGridTextColumn Header="x" />
                          </StackPanel>
                        </UserControl>
                        """,
                        "行の追加・削除を切っていない DataGrid（x:Name=NoDelete）",
                        "行の追加・削除を切っていない DataGrid（x:Name=AddTrue）",
                        "行の追加・削除を切っていない DataGrid（x:Name=）"
                    ),
                ]
            ),
            // 呼び出しの形（括弧つき）を 1 出現 1 件拾い、cref の名前（括弧なし）は拾わない
            new SourceRuleProbe(
                "dialog-owner-resolve-uses-forms",
                "dialog-owner-resolve-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        /// <see cref="DialogOwner.Resolve"/>
                        internal static class Probe
                        {
                            public static object? A() => DialogOwner.Resolve();
                            public static object? B() => DialogOwner.Resolve() ?? DialogOwner.Resolve();
                        }
                        """,
                        "DialogOwner.Resolve()",
                        "DialogOwner.Resolve()",
                        "DialogOwner.Resolve()"
                    ),
                ]
            ),
            // 受け手の書き方を問わず読み取りを 1 出現 1 件拾う（変数に取ってから親にする形・別の変数の受け手・裸の名前・パターン）。
            // 代入の左辺・同じ名前の型・コメントと文字列の中・名前の一部は拾わない
            new SourceRuleProbe(
                "application-main-window-reads-forms",
                "application-main-window-reads",
                [
                    new ProbeFile(
                        "Direct.cs",
                        """
                        internal static class Probe
                        {
                            public static object A() => new Dialog { Owner = Application.Current?.MainWindow };
                            public static void B(Dialog dialog) => dialog.Owner = Application.Current!.MainWindow;
                            public static object C() => Create<MainWindow>() ?? (object)typeof(MainWindow);
                            public static bool D(object value) => value is MainWindow;
                            // Owner = Application.Current?.MainWindow
                            public static string E() => "Application.Current.MainWindow";
                            public static object F(Shell shell) => shell.OldMainWindow;
                        }
                        """,
                        "Application.MainWindow の読み取り",
                        "Application.MainWindow の読み取り"
                    ),
                    new ProbeFile(
                        "ThroughVariable.cs",
                        """
                        internal sealed class Probe : Application
                        {
                            public void A(Dialog dialog)
                            {
                                var owner = Application.Current?.MainWindow;

                                if (owner is not null && owner.IsLoaded)
                                {
                                    dialog.Owner = owner;
                                }
                            }

                            public void B(Application app, Dialog dialog)
                            {
                                var owner = app.MainWindow;
                                dialog.Owner = owner;
                            }

                            public void C(Dialog dialog)
                            {
                                var owner = MainWindow;
                                dialog.Owner = owner;
                            }

                            public void D(Dialog dialog)
                            {
                                if (Application.Current is { MainWindow: { } owner })
                                {
                                    dialog.Owner = owner;
                                }
                            }

                            public void E(Window window) => MainWindow = window;

                            public void F(Window window) => this.MainWindow = window;
                        }
                        """,
                        "Application.MainWindow の読み取り",
                        "Application.MainWindow の読み取り",
                        "Application.MainWindow の読み取り",
                        "Application.MainWindow の読み取り"
                    ),
                ]
            ),
            // オーナーなしの表示（== の前の空白・改行を問わない）を拾い、オーナーを渡す表示と条件演算子の分岐は拾わない
            new SourceRuleProbe(
                "file-dialog-ownerless-shows-forms",
                "file-dialog-ownerless-shows",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static bool A(Dialog dialog) => dialog.ShowDialog() == true;
                            public static bool B(Dialog dialog) => dialog.ShowDialog()
                                == true;
                            public static bool C(Dialog dialog, object owner) => dialog.ShowDialog(owner) == true;
                            public static bool D(Dialog dialog, object? owner) =>
                                (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true;
                        }
                        """,
                        "dialog.ShowDialog() ==",
                        "dialog.ShowDialog() =="
                    ),
                ]
            ),
            // 自前の解決の宣言を拾い、共有の解決の呼び出しは拾わない
            new SourceRuleProbe(
                "message-box-owner-resolver-copies-forms",
                "message-box-owner-resolver-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            private static Window? ResolveOwner() => null;
                            private static Window? Owner() => DialogOwner.Resolve();
                        }
                        """,
                        "private static Window? ResolveOwner"
                    ),
                ]
            ),
            // XAML を文字列で読み、宣言の表記を拾う。別の値・空白の入った表記は拾わない
            new SourceRuleProbe(
                "app-shutdown-mode-declaration-forms",
                "app-shutdown-mode-declaration",
                [
                    new ProbeFile(
                        "App.xaml",
                        """
                        <Application x:Class="QuickER.App" ShutdownMode="OnMainWindowClose">
                          <!-- ShutdownMode="OnLastWindowClose" / ShutdownMode = "OnMainWindowClose" -->
                        </Application>
                        """,
                        "ShutdownMode=\"OnMainWindowClose\""
                    ),
                ]
            ),
            // コードでの代入（空白の有無を問わない）を拾い、= の続かない参照は拾わない。比較（==）も拾う
            // （元の正規表現のまま。取りこぼさない側）
            new SourceRuleProbe(
                "app-shutdown-mode-overrides-forms",
                "app-shutdown-mode-overrides",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal sealed class Probe : Application
                        {
                            public void A() => ShutdownMode = ShutdownMode.OnLastWindowClose;
                            public void B() => this.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                            public bool C() => ShutdownMode == ShutdownMode.OnMainWindowClose;
                            public object D() => DefaultShutdownMode;
                        }
                        """,
                        "ShutdownMode =",
                        "ShutdownMode =",
                        "ShutdownMode ="
                    ),
                ]
            ),
            // MainWindow への window の代入（空白を問わない・this. つきも）を拾い、別の変数・別の名前の代入は拾わない
            new SourceRuleProbe(
                "app-main-window-assignment-forms",
                "app-main-window-assignment",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal sealed class Probe : Application
                        {
                            public void A(Window window) => MainWindow = window;
                            public void B(Window window) => this.MainWindow  =  window ;
                            public void C(Window other) => MainWindow = other;
                            public void D(Window window) => OldMainWindow = window;
                        }
                        """,
                        "MainWindow = window;",
                        "MainWindow = window;"
                    ),
                ]
            ),
            // 2 つの表記を本文の順に拾い、整形の違う表記は拾わない（文字列で一字一句を見る）
            new SourceRuleProbe(
                "app-feature-module-shutdown-uses-forms",
                "app-feature-module-shutdown-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        var featureModuleShutdown = new FeatureModuleShutdownOnce(modules, reporter);
                        window.Closing += (_, _) => featureModuleShutdown.CloseAll();
                        window.Closing += (_, _) =>featureModuleShutdown.CloseAll();
                        """,
                        "new FeatureModuleShutdownOnce(",
                        "window.Closing += (_, _) => featureModuleShutdown.CloseAll();"
                    ),
                ]
            ),
            // 直接の呼び出し（括弧の前の空白を問わない）を拾い、共有の部品の呼び出しは拾わない
            new SourceRuleProbe(
                "app-feature-module-shutdown-bypasses-forms",
                "app-feature-module-shutdown-bypasses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        module.OnMainWindowClosing();
                        module.OnMainWindowClosing (window);
                        featureModuleShutdown.CloseAll();
                        """,
                        ".OnMainWindowClosing(",
                        ".OnMainWindowClosing("
                    ),
                ]
            ),
            // 2 つの並びを本文の順に拾う（トークンの間の空白・改行は問わない）。null 条件でない呼び出しとコメントの中は拾わない
            new SourceRuleProbe(
                "app-ui-crash-handler-uses-forms",
                "app-ui-crash-handler-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        CrashHandlingService.HandleUiCrash(e.Exception, () => _featureModuleShutdown?.CloseAll());
                        _featureModuleShutdown.CloseAll();
                        CrashHandlingService
                            .HandleUiCrash(e.Exception, cleanup);
                        // CrashHandlingService.HandleUiCrash(e.Exception, () => _featureModuleShutdown?.CloseAll());
                        """,
                        "CrashHandlingService.HandleUiCrash(",
                        "_featureModuleShutdown?.CloseAll()",
                        "CrashHandlingService.HandleUiCrash("
                    ),
                ]
            ),
            // 呼び出しをコメントアウトした（コメントの中だけにある）ソースでは何も拾わない＝必須の規則が赤になる
            // （文字列で読んでいたときはコメントの中の表記でも満たされた）
            new SourceRuleProbe(
                "app-ui-crash-handler-uses-comment-only",
                "app-ui-crash-handler-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static void Main()
                            {
                                // CrashHandlingService.HandleUiCrash(e.Exception, () => _featureModuleShutdown?.CloseAll());
                                /* _featureModuleShutdown?.CloseAll() */
                            }
                        }
                        """
                    ),
                ]
            ),
            // トークンで読むので、条件コンパイルの外れる分岐の中の並びも拾う
            new SourceRuleProbe(
                "app-ui-crash-handler-uses-inactive-branch",
                "app-ui-crash-handler-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static void Main()
                            {
                        #if QUICKER_PROBE_BRANCH
                                CrashHandlingService.HandleUiCrash(e.Exception, cleanup);
                        #endif
                            }
                        }
                        """,
                        "CrashHandlingService.HandleUiCrash("
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 再入を判断しない HandleCrash と行頭の Environment.Exit を拾い、HandleUiCrash と行の途中の Exit は拾わない
            new SourceRuleProbe(
                "app-ui-crash-handler-bypasses-forms",
                "app-ui-crash-handler-bypasses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        CrashHandlingService.HandleCrash(e.Exception);
                            Environment.Exit(1);
                        CrashHandlingService.HandleUiCrash(e.Exception, cleanup);
                        if (handled) Environment.Exit(1);
                        """,
                        "CrashHandlingService.HandleCrash(",
                        "行頭の Environment.Exit("
                    ),
                ]
            ),
            // 文字列で読む規則は、条件コンパイルの外れる分岐の中の表記も拾う
            new SourceRuleProbe(
                "app-ui-crash-handler-bypasses-inactive-branch",
                "app-ui-crash-handler-bypasses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static void OnCrash()
                            {
                        #if QUICKER_PROBE_BRANCH
                                Environment.Exit(1);
                        #endif
                            }
                        }
                        """,
                        "行頭の Environment.Exit("
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 3 つの表記を本文の順に拾う
            new SourceRuleProbe(
                "program-single-instance-uses-forms",
                "program-single-instance-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        if (outcome == SingleInstanceOutcome.Inaccessible) { Report(); }
                        actions.ReleaseSingleInstanceBeforeRelaunch(singleInstance.Dispose);
                        actions.RelaunchWith(WpfApplicationRestartService.StartNewInstance);
                        actions.RelaunchWith(Restart);
                        if (outcome != SingleInstanceOutcome.Inaccessible) { }
                        Pending.RelaunchWith(
                            WpfApplicationRestartService.StartNewInstance
                        );
                        // actions.ReleaseSingleInstanceBeforeRelaunch(singleInstance.Dispose);
                        """,
                        "outcome == SingleInstanceOutcome.Inaccessible",
                        "ReleaseSingleInstanceBeforeRelaunch(singleInstance.Dispose)",
                        "RelaunchWith(WpfApplicationRestartService.StartNewInstance)",
                        "RelaunchWith(WpfApplicationRestartService.StartNewInstance)"
                    ),
                ]
            ),
            // 呼び出しと比較をコメントアウトした（コメントの中だけにある）ソースでは何も拾わない＝必須の規則が赤になる
            // （文字列で読んでいたときはコメントの中の表記でも満たされた）
            new SourceRuleProbe(
                "program-single-instance-uses-comment-only",
                "program-single-instance-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static void Main()
                            {
                                // if (outcome == SingleInstanceOutcome.Inaccessible) { Report(); }
                                // actions.ReleaseSingleInstanceBeforeRelaunch(singleInstance.Dispose);
                                /* actions.RelaunchWith(WpfApplicationRestartService.StartNewInstance); */
                            }
                        }
                        """
                    ),
                ]
            ),
            // 構文の節で読む（条件コンパイルのどの分岐も読む）ので、外れる分岐の中の呼び出しも拾う
            new SourceRuleProbe(
                "program-single-instance-uses-inactive-branch",
                "program-single-instance-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static void Main()
                            {
                        #if QUICKER_PROBE_BRANCH
                                actions.ReleaseSingleInstanceBeforeRelaunch(singleInstance.Dispose);
                        #endif
                            }
                        }
                        """,
                        "ReleaseSingleInstanceBeforeRelaunch(singleInstance.Dispose)"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 結果を受け取らない形を拾い、引数を渡す形は拾わない
            new SourceRuleProbe(
                "program-single-instance-bypasses-forms",
                "program-single-instance-bypasses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using var guard = SingleInstanceGuard.TryAcquire();
                        using var other = SingleInstanceGuard.TryAcquire(Activate, out var outcome);
                        """,
                        "SingleInstanceGuard.TryAcquire()"
                    ),
                ]
            ),
            // WPF のマウスのボタン・位置・修飾キー・ドラッグ＆ドロップの開始を、受け手の書き方（引数・静的な型・デバイス）と
            // メソッドグループに依らず拾う。同じ名前の自前の読み口・列挙値・イベント名は拾わない
            new SourceRuleProbe(
                "behavior-input-reads-forms",
                "behavior-input-reads",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.Windows;
                        using System.Windows.Input;

                        internal static class Reader
                        {
                            public static MouseButtonState LeftButton(MouseEventArgs e) => MouseButtonState.Released;
                            public static ModifierKeys Modifiers => ModifierKeys.None;
                            public static Point GetPosition(MouseEventArgs e, IInputElement? to) => default;
                        }

                        internal static class Probe
                        {
                            public static void Hits(MouseEventArgs e, MouseButtonEventArgs b, DependencyObject d, KeyboardDevice k)
                            {
                                _ = e.LeftButton;
                                _ = e.MiddleButton;
                                _ = b.ButtonState;
                                _ = e.GetPosition(null);
                                Func<IInputElement, Point> get = e.GetPosition;
                                _ = Mouse.LeftButton;
                                _ = e.MouseDevice.LeftButton;
                                _ = Keyboard.Modifiers;
                                _ = k.Modifiers;
                                DragDrop.DoDragDrop(d, "x", DragDropEffects.Move);
                            }

                            public static void Misses(MouseEventArgs e, MouseButtonEventArgs b)
                            {
                                _ = Reader.LeftButton(e);
                                _ = Reader.Modifiers;
                                _ = Reader.GetPosition(e, null);
                                _ = MouseButtonState.Pressed;
                                _ = b.ChangedButton == MouseButton.Left;
                                _ = UIElement.MouseLeftButtonDownEvent;
                                _ = ModifierKeys.Control;
                            }
                        }
                        """,
                        "MouseEventArgs.LeftButton",
                        "MouseEventArgs.MiddleButton",
                        "MouseButtonEventArgs.ButtonState",
                        "MouseEventArgs.GetPosition",
                        "MouseEventArgs.GetPosition",
                        "Mouse.LeftButton",
                        "MouseDevice.LeftButton",
                        "Keyboard.Modifiers",
                        "KeyboardDevice.Modifiers",
                        "DragDrop.DoDragDrop"
                    ),
                ]
            ),
            // 視覚・論理ツリーの親をたどる呼び出しを、受け手の書き方（型名・using static）に依らず拾い、同名の自前のメソッドは拾わない
            new SourceRuleProbe(
                "behavior-visual-ancestor-copies-forms",
                "behavior-visual-ancestor-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Windows;
                        using System.Windows.Media;
                        using VTH = System.Windows.Media.VisualTreeHelper;

                        internal static class Tree
                        {
                            public static DependencyObject? GetParent(DependencyObject node) => null;
                        }

                        internal static class Probe
                        {
                            public static void Walk(DependencyObject node)
                            {
                                _ = VisualTreeHelper.GetParent(node);
                                _ = VTH.GetParent(node);
                                _ = LogicalTreeHelper.GetParent(node);
                                _ = Tree.GetParent(node);
                            }
                        }
                        """,
                        "VisualTreeHelper.GetParent",
                        "VisualTreeHelper.GetParent",
                        "LogicalTreeHelper.GetParent"
                    ),
                ]
            ),
            new SourceRuleProbe(
                "behavior-visual-ancestor-copies-inactive-branch",
                "behavior-visual-ancestor-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Windows;
                        using System.Windows.Media;

                        internal static class Probe
                        {
                            public static DependencyObject? Up(DependencyObject node)
                            {
                        #if QUICKER_PROBE_BRANCH
                                return VisualTreeHelper.GetParent(node);
                        #else
                                return null;
                        #endif
                            }
                        }
                        """,
                        "VisualTreeHelper.GetParent"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // シンボルの走査は条件コンパイルの変種も読むので、外れる分岐の中の読み方も拾う
            new SourceRuleProbe(
                "behavior-input-reads-inactive-branch",
                "behavior-input-reads",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Windows.Input;

                        internal static class Probe
                        {
                            public static bool Pressed(MouseEventArgs e)
                            {
                        #if QUICKER_PROBE_BRANCH
                                return e.LeftButton == MouseButtonState.Pressed;
                        #else
                                return false;
                        #endif
                            }
                        }
                        """,
                        "MouseEventArgs.LeftButton"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
        ];
}
