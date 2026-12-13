using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AwesomeAssertions;
using Xunit.Sdk;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// <see cref="PhysicalInputKeys"/> の待ち（ボタンか修飾キーが押されている間は待って経過を書き、離されたら進む・安全の上限と CI で
/// 失敗する）を、キーの状態・時計・待ち方・報告先を差し替えて検証し、合成の入力の間のスコープ（<see cref="PhysicalInputKeys.Isolate"/>）が
/// キーの状態の表のボタンと修飾キーを固定して戻すことを、本物の WPF のボタンと KeyBinding で検証するテストクラス
/// </summary>
/// <remarks>
/// スコープの自己検査はキー入力とフォーカスに左右されるので、並列に走らせない（<see cref="WindowActivationTestCollection"/>）。
/// </remarks>
[Collection(WindowActivationTestCollection.Name)]
public sealed class PhysicalInputKeysTests
{
    /// <summary>手元の方針（安全の上限 5 分・5 秒ごとに経過を書く）</summary>
    private static readonly PhysicalInputKeys.WaitPolicy Local =
        PhysicalInputKeys.WaitPolicy.ForEnvironment(_ => null);

    /// <summary>見直すたびに 1 秒進む偽の時計で待つ（実時間では待たない）</summary>
    private sealed class FakeClock
    {
        public TimeSpan Now { get; private set; }

        public int Waits { get; private set; }

        public void Wait()
        {
            Waits++;
            Now += TimeSpan.FromSeconds(1);
        }
    }

    [Fact(DisplayName = "ボタンが押されている間は待ち、離されたら進んで待った時間を返す")]
    public void WaitsWhilePressed_ProceedsOnceReleased()
    {
        var polls = 0;
        var clock = new FakeClock();

        var waited = PhysicalInputKeys.WaitUntilReleased(
            () => ++polls <= 3 ? "左ボタン" : null,
            Local,
            () => clock.Now,
            clock.Wait,
            _ => { }
        );

        polls.Should().Be(4, "押されていた 3 回と、離されたのを見た 1 回");
        clock.Waits.Should().Be(3);
        waited.Should().Be(TimeSpan.FromSeconds(3));
    }

    [Fact(DisplayName = "離されていれば待たずに進み、待った時間は 0")]
    public void ProceedsImmediately_WhenReleased()
    {
        var clock = new FakeClock();

        var waited = PhysicalInputKeys.WaitUntilReleased(
            () => null,
            Local,
            () => clock.Now,
            clock.Wait,
            _ => { }
        );

        clock
            .Waits.Should()
            .Be(0, "待たないので、離されている通常の実行では結果も時間も変わらない");
        waited.Should().Be(TimeSpan.Zero);
    }

    /// <summary>
    /// 全件の最中に利用者がボタンを押し続けても（以前の上限 10 秒を超えて）、離されれば失敗せずに進み、待っている間は
    /// 間隔ごとに経過を報告する（黙って待たない）
    /// </summary>
    [Fact(DisplayName = "安全の上限より短い長押しは失敗せずに進み、間隔ごとに経過を報告する")]
    public void LongPressShorterThanSafetyLimit_ProceedsAndReportsEveryInterval()
    {
        var polls = 0;
        var clock = new FakeClock();
        var reports = new List<string>();

        var waited = PhysicalInputKeys.WaitUntilReleased(
            () => ++polls <= 20 ? "左ボタン" : null,
            Local,
            () => clock.Now,
            clock.Wait,
            reports.Add
        );

        waited.Should().Be(TimeSpan.FromSeconds(20));
        reports
            .Should()
            .Equal(
                "実際のマウスのボタンか修飾キーが押されている間は待っている（左ボタン・経過 5 秒・300 秒で失敗）",
                "実際のマウスのボタンか修飾キーが押されている間は待っている（左ボタン・経過 10 秒・300 秒で失敗）",
                "実際のマウスのボタンか修飾キーが押されている間は待っている（左ボタン・経過 15 秒・300 秒で失敗）"
            );
    }

    /// <summary>
    /// 修飾キーの長押しも、ボタンと同じく待ちに数える（利用者がほかのアプリで Ctrl などを押している間は合成のキーを流さない）。
    /// 待っている間は間隔ごとに修飾キーを名指しして経過を書き、離されたら進む
    /// </summary>
    [Fact(DisplayName = "修飾キーが押されている間も待ち、名指しして経過を報告し、離されたら進む")]
    public void LongModifierPress_WaitsAndReportsTheKey()
    {
        var polls = 0;
        var clock = new FakeClock();
        var reports = new List<string>();

        var waited = PhysicalInputKeys.WaitUntilReleased(
            () => ++polls <= 6 ? "左 Ctrl" : null,
            Local,
            () => clock.Now,
            clock.Wait,
            reports.Add
        );

        waited.Should().Be(TimeSpan.FromSeconds(6));
        reports
            .Should()
            .Equal(
                "実際のマウスのボタンか修飾キーが押されている間は待っている（左 Ctrl・経過 5 秒・300 秒で失敗）"
            );
    }

    /// <summary>
    /// 待ちが見るキーの名指し：押されているキーを決まった順に「・」で並べ、どれも離されていれば null。左右の Shift・Ctrl・Alt と
    /// 左右のボタンを見て、Windows キー・総称の修飾キー・中ボタン・ほかのキーは見ない（総称は左右のどちらかと同時に立つので、
    /// 左右だけで名指しできる）
    /// </summary>
    [Theory(DisplayName = "待ちは押されているボタンと左右の修飾キーを名指しし、ほかのキーは見ない")]
    [InlineData(new int[0], null)]
    [InlineData(new[] { 0x01 }, "左ボタン")]
    [InlineData(new[] { 0x02 }, "右ボタン")]
    [InlineData(new[] { 0xA0 }, "左 Shift")]
    [InlineData(new[] { 0xA1 }, "右 Shift")]
    [InlineData(new[] { 0xA2 }, "左 Ctrl")]
    [InlineData(new[] { 0xA3 }, "右 Ctrl")]
    [InlineData(new[] { 0xA4 }, "左 Alt")]
    [InlineData(new[] { 0xA5 }, "右 Alt")]
    [InlineData(new[] { 0xA3, 0x01 }, "左ボタン・右 Ctrl")]
    [InlineData(new[] { 0x5B, 0x5C, 0x10, 0x11, 0x12, 0x04, 0x41 }, null)]
    public void DescribePressed_NamesButtonsAndSidedModifiers(int[] down, string? expected) =>
        PhysicalInputKeys.DescribePressed(down.Contains).Should().Be(expected);

    [Fact(
        DisplayName = "安全の上限を過ぎても押されたままなら、押されているボタンを名指しして失敗する"
    )]
    public void FailsAtSafetyLimit_NamingTheButton()
    {
        var clock = new FakeClock();

        var act = () =>
            PhysicalInputKeys.WaitUntilReleased(
                () => "右ボタン",
                Local,
                () => clock.Now,
                clock.Wait,
                _ => { }
            );

        act.Should()
            .Throw<FailException>()
            .Which.Message.Should()
            .Contain("実際のマウスのボタンか修飾キーが押されたまま 300 秒を過ぎた")
            .And.Contain("右ボタン");
        clock.Now.Should().Be(PhysicalInputKeys.SafetyLimit, "上限までは待つ");
    }

    [Theory(DisplayName = "CI では待たず、押されていればその場で名指しして失敗する")]
    [InlineData("CI")]
    [InlineData("GITHUB_ACTIONS")]
    public void Ci_DoesNotWait_AndFailsAtOnce(string variable)
    {
        var policy = PhysicalInputKeys.WaitPolicy.ForEnvironment(name =>
            name == variable ? "true" : null
        );
        var clock = new FakeClock();

        var act = () =>
            PhysicalInputKeys.WaitUntilReleased(
                () => "左ボタン",
                policy,
                () => clock.Now,
                clock.Wait,
                _ => { }
            );

        policy.Limit.Should().Be(TimeSpan.Zero);
        act.Should()
            .Throw<FailException>()
            .Which.Message.Should()
            .Contain("CI では待たない")
            .And.Contain("左ボタン");
        clock.Waits.Should().Be(0, "CI では 1 回も待たない");
    }

    [Theory(
        DisplayName = "CI の印が無いか true でなければ、手元の方針（安全の上限まで待つ）になる"
    )]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("")]
    public void NotCi_UsesSafetyLimit(string? value)
    {
        var policy = PhysicalInputKeys.WaitPolicy.ForEnvironment(_ => value);

        policy.Limit.Should().Be(PhysicalInputKeys.SafetyLimit);
        policy.ReportInterval.Should().Be(PhysicalInputKeys.ReportInterval);
    }

    [Fact(
        DisplayName = "スコープの待ちは、実際に待った回数と時間だけを数え、待った後に表を固定する"
    )]
    public void Isolation_CountsOnlyActualWaits()
    {
        const int Left = 0x01;

        RunSta(() =>
        {
            var original = PinnedInputKeyState.Capture();

            try
            {
                var results = new Queue<TimeSpan>([TimeSpan.Zero, TimeSpan.FromSeconds(2)]);

                using var isolation = PhysicalInputKeys.Isolate();
                isolation.Wait = results.Dequeue;

                PinnedInputKeyState.SetForTests(Left, true);
                isolation.WaitAndPin();
                PinnedInputKeyState.IsDown(Left).Should().BeFalse("待った後に固定する");

                PinnedInputKeyState.SetForTests(Left, true);
                isolation.WaitAndPin();

                isolation.WaitedCount.Should().Be(1, "待たなかった回（0）は数えない");
                isolation.Waited.Should().Be(TimeSpan.FromSeconds(2));
                PinnedInputKeyState.IsDown(Left).Should().BeFalse();
            }
            finally
            {
                original.Restore();
            }
        });
    }

    /// <summary>
    /// スコープの固定の自己検査：キーの状態の表の左ボタンを押下にしてから、固定して Space の押下と解放を流すと、WPF の
    /// ボタンは Click しチェックボックスは切り替わる。固定を外すと Click も切り替えも起きない（押下が WPF に届く形を作れていて、
    /// 自己検査が効いていることの確かめ）。破棄で表のボタンを作る前の値へ戻し（成功・例外の 2 つの道）、ほかのキーに触らない。
    /// 固定ありの本体は途中で表が同期し直されて目印のキーが消えたら、固定を外した対照は途中の本物のクリックで表の押下が消えたら、
    /// 名指しして流し直す（<see cref="PhysicalInputKeys.RunWrittenTableCheck"/>）
    /// </summary>
    [Fact(
        DisplayName = "スコープは表のボタンを離れているに固定して Space で押せるようにし、破棄で元へ戻す"
    )]
    public void Isolation_PinsButtonsForSyntheticSpaceAndRestores()
    {
        const int Left = 0x01;
        const int Marker = PhysicalInputKeys.TableCheck.MarkerVirtualKey;

        RunSta(() =>
        {
            var original = PinnedInputKeyState.Capture();
            var markerOriginal = PinnedInputKeyState.IsDown(Marker);
            var button = new Button { Content = "Button" };
            var checkBox = new CheckBox { Content = "CheckBox" };
            var panel = new StackPanel();
            panel.Children.Add(button);
            panel.Children.Add(checkBox);
            var window = new Window
            {
                Content = panel,
                Width = 200,
                Height = 200,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
            };
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            GuiFailureDiagnostics.Track(window);

            try
            {
                window.Show();
                DoEvents();

                // 固定あり：押下が表にあっても、固定すれば Space で押せる。破棄で表の左ボタンを作る前の値（押下）へ戻し、
                // ボタンでないキー（目印）には触らない。途中で表が同期し直されて目印が消えたら、名指しして流し直す
                // （RunWrittenTableCheck。毎回、目印と押下を書き直し、チェックを外す）
                var pinned = PhysicalInputKeys.RunWrittenTableCheck(
                    PhysicalInputKeys.TableCheck.MarkerKey,
                    () =>
                    {
                        PinnedInputKeyState.SetForTests(Marker, true);
                        PinnedInputKeyState.SetForTests(Left, true);
                        checkBox.IsChecked = false;
                        var clicksBefore = clicks;

                        using (var isolation = PhysicalInputKeys.Isolate())
                        {
                            PressSpace(isolation, button);
                            PressSpace(isolation, checkBox);
                        }

                        var missed = new List<string>();

                        if (clicks - clicksBefore != 1)
                        {
                            missed.Add(
                                $"Click {clicks - clicksBefore} 回（固定すれば、ボタンは Space の解放で 1 回 Click する）"
                            );
                        }

                        if (checkBox.IsChecked != true)
                        {
                            missed.Add(
                                "チェックボックスが切り替わらない（固定すれば Space で切り替わる）"
                            );
                        }

                        if (!PinnedInputKeyState.IsDown(Left))
                        {
                            missed.Add("破棄の後に表の左ボタンが作る前の値（押下）へ戻っていない");
                        }

                        var kept = PinnedInputKeyState.IsDown(Marker);
                        return new(
                            missed.Count == 0 && kept,
                            kept,
                            missed.Count == 0 ? null : string.Join("・", missed)
                        );
                    },
                    PhysicalInputKeys.TableCheckAttemptLimit,
                    PhysicalInputKeys.ReportTableCheckRetry
                );

                // 固定ありの本体を流した回数は、緑の回でもテストの出力へ書く（流し直したことを黙らせない）
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"固定ありの本体を {pinned.Attempts} 回流した（目印が消えて流し直した {pinned.Disturbed} 回）"
                );
                pinned
                    .Problem.Should()
                    .BeNull(
                        "固定すれば Space で押せ、破棄で表を戻し、ボタンでないキーには触らない"
                    );

                // 固定なし（対照）：表の押下が WPF に届き、Click も切り替えも起きない。途中の本物のクリックで表の押下が
                // 消えたら、名指しして流し直す（RunWrittenTableCheck。毎回、表に押下を書き直し、チェックを戻す）
                var control = PhysicalInputKeys.RunWrittenTableCheck(
                    PhysicalInputKeys.TableCheck.PressedControl,
                    () =>
                    {
                        PinnedInputKeyState.SetForTests(Left, true);
                        checkBox.IsChecked = true;
                        var clicksBefore = clicks;
                        bool kept;

                        using (var isolation = PhysicalInputKeys.Isolate())
                        {
                            isolation.Pins = false;
                            PressSpace(isolation, button);
                            PressSpace(isolation, checkBox);
                            kept = PinnedInputKeyState.IsDown(Left);
                        }

                        Mouse.Capture(null);
                        return new(clicks == clicksBefore && checkBox.IsChecked == true, kept);
                    },
                    PhysicalInputKeys.TableCheckAttemptLimit,
                    PhysicalInputKeys.ReportTableCheckRetry
                );

                // 対照を流した回数は、緑の回でもテストの出力へ書く（流し直したことを黙らせない）
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"固定を外した対照を {control.Attempts} 回流した（外からの乱れで流し直した {control.Disturbed} 回）"
                );
                control
                    .Problem.Should()
                    .BeNull(
                        "固定を外すと押下が WPF に届き、Click も切り替えも起きない（自己検査が効いている）"
                    );

                // 例外の道：使う途中で投げても破棄で戻す
                var act = () =>
                {
                    using var isolation = PhysicalInputKeys.Isolate();
                    isolation.Pin();
                    throw new InvalidOperationException("途中で投げる");
                };

                act.Should().Throw<InvalidOperationException>();
                PinnedInputKeyState.IsDown(Left).Should().BeTrue("例外の後も戻す");
            }
            finally
            {
                window.Close();
                original.Restore();
                PinnedInputKeyState.SetForTests(Marker, markerOriginal);
                DoEvents();
            }
        });
    }

    /// <summary>
    /// スコープの修飾キーの固定の自己検査：キーの状態の表の修飾キーを押下にしてから、固定して Delete の押下と解放を流すと、
    /// 修飾キーなしの <c>KeyBinding</c>（列一覧の Delete と同じ形）が 1 回だけ実行される。固定を外すと実行されない（表の修飾キーが
    /// 照合に届く形を作れていて、自己検査が効いていることの確かめ）。破棄で表の修飾キーを作る前の値（押下）へ戻し、固定するキーでない
    /// キー（目印）に触らない。途中で表が同期し直されて書いた値が消えたら、名指しして流し直す
    /// （<see cref="PhysicalInputKeys.RunWrittenTableCheck"/>）
    /// </summary>
    [Theory(
        DisplayName = "スコープは表の修飾キーを離れているに固定して修飾キーなしの KeyBinding を一致させ、破棄で元へ戻す"
    )]
    [InlineData(0xA0)]
    [InlineData(0xA1)]
    [InlineData(0xA2)]
    [InlineData(0xA3)]
    [InlineData(0xA4)]
    [InlineData(0xA5)]
    public void Isolation_PinsModifiersForKeyBindingAndRestores(int modifier)
    {
        const int Marker = PhysicalInputKeys.TableCheck.MarkerVirtualKey;

        RunSta(() =>
        {
            var original = PinnedInputKeyState.Capture();
            var markerOriginal = PinnedInputKeyState.IsDown(Marker);
            var command = new RoutedCommand();
            var executed = 0;
            var target = new Button { Content = "Target" };
            target.CommandBindings.Add(new CommandBinding(command, (_, _) => executed++));
            target.InputBindings.Add(new KeyBinding(command, Key.Delete, ModifierKeys.None));
            var window = new Window
            {
                Content = target,
                Width = 200,
                Height = 200,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
            };
            GuiFailureDiagnostics.Track(window);

            try
            {
                window.Show();
                DoEvents();

                // 固定あり：表に修飾キーの押下があっても、固定すれば修飾キーなしの束縛が一致する。破棄で表の修飾キーを作る前の
                // 値（押下）へ戻し、目印には触らない。途中で目印が消えたら名指しして流し直す（毎回、目印と押下を書き直す）
                var pinned = PhysicalInputKeys.RunWrittenTableCheck(
                    PhysicalInputKeys.TableCheck.MarkerKey,
                    () =>
                    {
                        PinnedInputKeyState.SetForTests(Marker, true);
                        PinnedInputKeyState.SetForTests(modifier, true);
                        var executedBefore = executed;

                        using (var isolation = PhysicalInputKeys.Isolate())
                        {
                            PressDelete(isolation, target);
                        }

                        var missed = new List<string>();

                        if (executed - executedBefore != 1)
                        {
                            missed.Add(
                                $"束縛の実行 {executed - executedBefore} 回（固定すれば、修飾キーなしの Delete の束縛は 1 回実行される）"
                            );
                        }

                        if (!PinnedInputKeyState.IsDown(modifier))
                        {
                            missed.Add("破棄の後に表の修飾キーが作る前の値（押下）へ戻っていない");
                        }

                        var kept = PinnedInputKeyState.IsDown(Marker);
                        return new(
                            missed.Count == 0 && kept,
                            kept,
                            missed.Count == 0 ? null : string.Join("・", missed)
                        );
                    },
                    PhysicalInputKeys.TableCheckAttemptLimit,
                    PhysicalInputKeys.ReportTableCheckRetry
                );

                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"固定ありの本体を {pinned.Attempts} 回流した（目印が消えて流し直した {pinned.Disturbed} 回）"
                );
                pinned
                    .Problem.Should()
                    .BeNull(
                        "固定すれば修飾キーなしの束縛が一致し、破棄で表を戻し、固定するキーでないキーには触らない"
                    );

                // 固定なし（対照）：表の修飾キーが照合に届き、修飾キーなしの束縛は実行されない。途中で表の押下が消えたら
                // 名指しして流し直す（毎回、表に押下を書き直す）
                var control = PhysicalInputKeys.RunWrittenTableCheck(
                    PhysicalInputKeys.TableCheck.PressedModifierControl,
                    () =>
                    {
                        PinnedInputKeyState.SetForTests(modifier, true);
                        var executedBefore = executed;
                        bool kept;

                        using (var isolation = PhysicalInputKeys.Isolate())
                        {
                            isolation.Pins = false;
                            PressDelete(isolation, target);
                            kept = PinnedInputKeyState.IsDown(modifier);
                        }

                        return new(executed == executedBefore, kept);
                    },
                    PhysicalInputKeys.TableCheckAttemptLimit,
                    PhysicalInputKeys.ReportTableCheckRetry
                );

                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"固定を外した対照を {control.Attempts} 回流した（外からの乱れで流し直した {control.Disturbed} 回）"
                );
                control
                    .Problem.Should()
                    .BeNull(
                        "固定を外すと表の修飾キーが照合に届き、修飾キーなしの束縛は実行されない（自己検査が効いている）"
                    );
            }
            finally
            {
                window.Close();
                original.Restore();
                PinnedInputKeyState.SetForTests(Marker, markerOriginal);
                DoEvents();
            }
        });
    }

    /// <summary>
    /// 表に書いた値を確かめる自己検査の流し直しの判定（窓なし）：1 回の結果の並び（R＝合格・K＝合格せず書いた値が表に残った・
    /// L＝合格せず書いた値が表から消えた・D＝K に外れた表明を添えた）を確かめの種類ごとに差し替えて、合格か・流した回数・
    /// 流し直しの報告・失敗の文を見る。乱れ（L）だけを流し直し、乱れなしの失敗（K・D）は 1 回で赤、上限まで乱れたら名指しの赤
    /// （上限を超えて流さない）。押下は固定を外した対照の押下、修飾キーは修飾キーの固定を外した対照の押下、目印は固定ありの本体の固定するキーでないキーの目印
    /// </summary>
    [Theory(
        DisplayName = "表に書いた値を確かめる自己検査は、書いた値が消えた回だけ名指しして流し直す"
    )]
    [InlineData("押下", "R", true, 1, 0, null)]
    [InlineData("押下", "LR", true, 2, 1, null)]
    [InlineData("押下", "K", false, 1, 0, "外からの乱れなし")]
    [InlineData("押下", "LK", false, 2, 1, "外からの乱れなし")]
    [InlineData("押下", "LLL", false, 3, 3, "対照を 3 回流したが")]
    [InlineData("修飾キー", "R", true, 1, 0, null)]
    [InlineData("修飾キー", "LR", true, 2, 1, null)]
    [InlineData("修飾キー", "K", false, 1, 0, "修飾キーなしの KeyBinding が合成のキーに一致した")]
    [InlineData("修飾キー", "LK", false, 2, 1, "外からの乱れなし")]
    [InlineData("修飾キー", "LLL", false, 3, 3, "修飾キーの対照を 3 回流したが")]
    [InlineData("目印", "R", true, 1, 0, null)]
    [InlineData("目印", "LR", true, 2, 1, null)]
    [InlineData("目印", "K", false, 1, 0, "目印のキーは表に残っていたのに")]
    [InlineData("目印", "LK", false, 2, 1, "外からの乱れなし")]
    [InlineData("目印", "LD", false, 2, 1, "外からの乱れなし）：Click 0 回")]
    [InlineData("目印", "LLL", false, 3, 3, "固定ありの本体を 3 回流したが")]
    public void WrittenTableCheck_RetriesOnlyWhenTheWrittenValueWasLost(
        string kind,
        string results,
        bool passed,
        int attempts,
        int reports,
        string? problem
    )
    {
        var (check, retryText) = kind switch
        {
            "押下" => (
                PhysicalInputKeys.TableCheck.PressedControl,
                "キーの状態の表に書いた押下が消えた（外からの乱れ）"
            ),
            "修飾キー" => (
                PhysicalInputKeys.TableCheck.PressedModifierControl,
                "表に書いた修飾キーの押下が消えた（外からの乱れ）"
            ),
            _ => (
                PhysicalInputKeys.TableCheck.MarkerKey,
                "表に書いた目印のキーが消えた（外からの乱れ）"
            ),
        };
        var queue = new Queue<char>(results);
        var reported = new List<string>();

        var run = PhysicalInputKeys.RunWrittenTableCheck(
            check,
            () =>
                queue.Dequeue() switch
                {
                    'R' => new(true, true),
                    'K' => new(false, true),
                    'D' => new(false, true, "Click 0 回"),
                    _ => new(false, false),
                },
            PhysicalInputKeys.TableCheckAttemptLimit,
            reported.Add
        );

        run.Passed.Should().Be(passed);
        run.Attempts.Should().Be(attempts);
        run.Disturbed.Should().Be(reports);
        queue.Should().BeEmpty("上限を超えて、また結果が決まった後に流さない");
        reported.Should().HaveCount(reports);
        reported.Should().AllSatisfy(text => text.Should().Contain(retryText));

        if (problem is null)
        {
            run.Problem.Should().BeNull();
        }
        else
        {
            run.Problem.Should().Contain(problem);
        }
    }

    /// <summary>要素へフォーカスを移し、スコープの固定の後に Space の押下と解放を続けて流す（間にメッセージを処理させない）</summary>
    private static void PressSpace(PhysicalInputKeys.Isolation isolation, UIElement element)
    {
        element.Focus();
        DoEvents();
        var source = PresentationSource.FromVisual(element)!;
        isolation.Wait = () => TimeSpan.Zero;
        isolation.WaitAndPin();
        SendKey(source, down: true);
        isolation.Pin();
        SendKey(source, down: false);
        DoEvents();
    }

    /// <summary>要素へフォーカスを移し、スコープの固定の後に Delete の押下と解放を続けて流す（間にメッセージを処理させない）</summary>
    private static void PressDelete(PhysicalInputKeys.Isolation isolation, UIElement element)
    {
        element.Focus();
        DoEvents();
        var source = PresentationSource.FromVisual(element)!;
        isolation.Wait = () => TimeSpan.Zero;
        isolation.WaitAndPin();
        SendKey(source, down: true, Key.Delete);
        isolation.Pin();
        SendKey(source, down: false, Key.Delete);
        DoEvents();
    }

    private static void SendKey(PresentationSource source, bool down, Key key = Key.Space) =>
        InputManager.Current.ProcessInput(
            new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
            {
                RoutedEvent = down ? Keyboard.PreviewKeyDownEvent : Keyboard.PreviewKeyUpEvent,
            }
        );
}
