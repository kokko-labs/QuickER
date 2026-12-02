namespace QuickER.Tests.TestSupport;

/// <summary>
/// スレッドプールで届く仕事（FileSystemWatcher の通知・タイマのコールバック・名前付きイベントの待ちのコールバック・
/// エンジンの破棄）の効果を上限つきで待つテストを、ほかのテストと並列に走らせないためのコレクション
/// </summary>
/// <remarks>
/// <para>
/// 並列の全件実行・変異テストの初回のテストの実行では、ほかのテストがスレッドプールを埋め、通知を運ぶ仕事が数十秒待たされる
/// （同じ実行で、スレッドプールの仕事 1 つを待つだけの行が 13 秒かかり、監視のテストが 30 秒の上限を割って落ちた。
/// 2 つのテストのプロジェクトを同時に流した公開の前のテストでは、エンジンの破棄の仕事が 5 秒・33 秒の間に 1 回も始まらず、
/// アクティブ化の合図が 5 秒届かなかった）。
/// 製品は通知が届くまでの時間の上限を約束していない（エンジンの破棄の上限は、アプリの終了を止めないための待ちの上限で、
/// 破棄が終わることの約束ではない）ので、上限を伸ばすのでなく、スレッドプールを分け合わない形で流す。
/// </para>
/// <para>
/// 同じく単独で走る <see cref="WindowActivationTestCollection"/> に入っているクラスは、こちらへ移さなくてよい
/// （クラスは 1 つのコレクションにしか入れず、どちらでもスレッドプールを分け合わない効き目は同じ）。
/// </para>
/// <para>
/// <c>DisableParallelization</c> のコレクションは、並列のテストが全部終わってから単独で走る。
/// </para>
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ThreadPoolDeliveryTestCollection
{
    /// <summary>コレクション名</summary>
    public const string Name = "ThreadPoolDelivery";
}
