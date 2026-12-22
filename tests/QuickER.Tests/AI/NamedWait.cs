namespace QuickER.Tests.AI;

/// <summary>
/// 実プロセスを相手にするテストの待ちに上限を付け、過ぎたら何を待っていたかを書いてテストの失敗にする補助
/// </summary>
/// <remarks>
/// 上限の無い待ちが 1 つでも残ると、相手が答えないときにテストが終わらず、CI のジョブの上限で打ち切られて、どのテストの
/// どの待ちかが分からない。起動・破棄・後始末を含む全部の待ちを通す。
/// </remarks>
internal static class NamedWait
{
    /// <summary>待ちの上限</summary>
    /// <remarks>
    /// 壊れたときだけ待つ値で、遅いだけの実行を失敗にしない長さにする。開発機でスレッドプールを塞いだまま流すと、クライアントの
    /// 停止は 4.6〜5.6 秒、開始は 60 秒を超えることがあった（塞ぐのをやめれば数秒で終わる）。その 3 倍で、CI のジョブの上限
    /// （30 分）より十分短い。
    /// </remarks>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    /// <summary>処理が終わるまで待つ（処理の失敗はそのまま投げる）</summary>
    /// <param name="task">待つ処理</param>
    /// <param name="what">待っているもの（上限を過ぎたときの文に出す）</param>
    public static async Task ForAsync(Task task, string what)
    {
        try
        {
            await task.WaitAsync(Limit);
        }
        catch (TimeoutException) when (!task.IsCompleted)
        {
            throw Exceeded(what);
        }
    }

    /// <summary>
    /// 処理を専用のスレッドで始めて、終わるまで待つ（最初の await より前や、ハンドルを閉じる所で同期に止まっても上限が効く）
    /// </summary>
    /// <param name="start">始める処理</param>
    /// <param name="what">待っているもの（上限を過ぎたときの文に出す）</param>
    public static Task ForAsync(Func<Task> start, string what) =>
        ForAsync(
            Task.Factory.StartNew(
                    start,
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default
                )
                .Unwrap(),
            what
        );

    /// <summary>条件が成り立つまで待つ</summary>
    /// <param name="condition">待つ条件</param>
    /// <param name="what">待っているもの（上限を過ぎたときの文に出す）</param>
    public static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Limit;

        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw Exceeded(what);
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>上限を過ぎた待ちの失敗</summary>
    private static Xunit.Sdk.XunitException Exceeded(string what) =>
        new($"待ちの上限（{Limit.TotalSeconds:0} 秒）を過ぎました: {what}");
}
