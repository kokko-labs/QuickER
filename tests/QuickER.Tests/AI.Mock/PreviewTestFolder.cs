using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.AI.Mock;

/// <summary>実際の WebView2 でプレビューを表示するテストの一時フォルダと、ブラウザプロセスの後始末</summary>
/// <remarks>
/// <para>
/// プレビュー（<see cref="MockPreviewPanel"/>）を表示するテストは、必ずこのフォルダの下をユーザーデータの置き場所に渡す。
/// 渡さないと置き場所は <see cref="AppDataIsolation"/> の作れない場所になり、WebView2 がエラーの窓を画面に出して、
/// 閉じられるまで待ち続ける。
/// </para>
/// <para>
/// ブラウザプロセスはユーザーデータを掴んでいるので、終了を待ってから消す。どちらも非同期に待ち、テストのスレッドを止めない。
/// </para>
/// </remarks>
internal sealed class PreviewTestFolder : IAsyncDisposable
{
    private readonly TestTempFolder _temp = new();

    /// <summary>このテストが起こした WebView2 のブラウザプロセス（終了を待ってからユーザーデータを消す）</summary>
    private readonly List<Process> _browsers = [];

    /// <summary>一時フォルダのフルパス</summary>
    public string Path => _temp.Path;

    /// <summary>ユーザーデータの既定の置き場所（一時フォルダの下）</summary>
    public string UserData => System.IO.Path.Combine(Path, "userdata");

    /// <summary>
    /// WebView2 のコントロールを破棄してからウィンドウを閉じ、ブラウザプロセスを後片付けへ渡す（STA の中で呼ぶ）
    /// </summary>
    /// <remarks>
    /// ウィンドウを閉じるだけではコントロールは破棄されず、ブラウザプロセスがユーザーデータを掴んだまま残る。
    /// STA の中では待たない（終了は <see cref="DisposeAsync"/> が非同期に待つ）。
    /// </remarks>
    public void CloseAndRelease(MockPreviewPanel panel, Window window)
    {
        TrackBrowser(panel);
        panel.WebView.Dispose();
        window.Close();
        WpfApplicationTestSupport.DoEvents();
    }

    /// <summary>プレビューのブラウザプロセスを後片付けへ渡す（コントロールを破棄する前に、STA の中で呼ぶ）</summary>
    /// <remarks>プロセスは破棄の前に開いておく（ID の再利用で別のプロセスを待たない）。</remarks>
    public void TrackBrowser(MockPreviewPanel panel)
    {
        try
        {
            if (panel.WebView.CoreWebView2 is { } core)
            {
                _browsers.Add(Process.GetProcessById((int)core.BrowserProcessId));
            }
        }
        catch (Exception ex)
            when (ex
                    is InvalidOperationException
                        or ArgumentException
                        or System.Runtime.InteropServices.COMException
            )
        {
            // 初期化に失敗した・止めた後のコアは ID を読めないことがある（もう終わっていれば待つ相手が無い）
        }
    }

    /// <summary>ブラウザプロセスの終了を待ってから一時フォルダを消す（どちらも非同期に待ち、テストのスレッドを止めない）</summary>
    public async ValueTask DisposeAsync()
    {
        // ブラウザプロセスはユーザーデータを掴んでいる（テストごとに別のユーザーデータなので、コントロールを破棄すれば終わる）
        foreach (var browser in _browsers)
        {
            using (browser)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

                try
                {
                    await browser.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    // 上限を過ぎたら待つのをやめる（下の削除は残せば残すだけ）
                }
            }
        }

        await DeleteFolderWithRetryAsync();
        _temp.Dispose();
    }

    /// <summary>一時フォルダを、掴んでいるプロセスが手放すまで短く何度か試して消す</summary>
    private async Task DeleteFolderWithRetryAsync()
    {
        // 描画・GPU の子プロセスがユーザーデータを手放すのは少し遅れることがあるので、短く何度か試す
        var watch = Stopwatch.StartNew();

        while (true)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception ex)
                when ((ex is IOException or UnauthorizedAccessException)
                    && watch.Elapsed < TimeSpan.FromSeconds(10)
                )
            {
                await Task.Delay(100);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 後始末はベストエフォート（上限を過ぎても消せなければ残す）
                return;
            }
        }
    }

    /// <summary>ディスパッチャを回しながら条件を待つ</summary>
    public static void Pump(Func<bool> done, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();

        while (!done() && watch.Elapsed < timeout)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(50),
                DispatcherPriority.Background,
                (sender, _) =>
                {
                    ((DispatcherTimer)sender!).Stop();
                    frame.Continue = false;
                },
                Dispatcher.CurrentDispatcher
            );
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
