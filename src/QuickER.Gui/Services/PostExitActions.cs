using QuickER.Gui.Abstractions;

namespace QuickER.Services;

/// <summary>
/// アプリの正常終了の最後（<c>Application.Exit</c>）に行う処理＝更新の適用と再起動を 1 か所で決めるクラス
/// </summary>
/// <remarks>
/// <para>
/// どちらも<b>通常の終了経路を通った後</b>でしか行わない。メインウィンドウの <c>Closing</c>
/// （自動保存・機能モジュールの終了連鎖）が済んでから走るので、編集内容は復旧用の自動保存に残り、
/// AI の子プロセスも止まっている。終了がキャンセルされた場合と、クラッシュ経路
/// （<see cref="Environment.Exit(int)"/>）では <see cref="Run"/> が呼ばれないため、何も起きない。
/// 登録はその次の正常終了まで残る。
/// </para>
/// <para>
/// 更新の適用と再起動の要求が両方あるときは、<b>更新プログラムに再起動まで任せ、自分では起動しない</b>。
/// 更新プログラムはこのプロセスの終了を待ってから適用し、適用の前にインストール先で動いている
/// QuickER を止めるため、こちらで先に新しいインスタンスを起動すると、それが止められて再起動が失われる。
/// 登録の順序（どちらが先に要求されたか）には依らない。
/// </para>
/// <para>
/// 再起動の<b>要求</b>（言語切替の <see cref="RequestRelaunch"/>・更新の「今すぐ再起動」）と、
/// 新しいインスタンスを<b>起動する処理</b>（<see cref="RelaunchWith"/>＝起動時に 1 回だけ登録）を分けて持つ。
/// どの経路で再起動を求めても、自分で起動するときは同じ起動処理を通る。分けないと、起動処理を持たない経路
/// （更新の「今すぐ再起動」）で更新プログラムの起動に失敗したとき、代わりに起動する手段が無く QuickER が戻ってこない。
/// </para>
/// </remarks>
public sealed class PostExitActions
{
    /// <summary>終了の最後に呼ぶ更新の適用（引数＝適用後に再起動するか。未要求なら null）</summary>
    private Action<bool>? _applyUpdate;

    /// <summary>終了の最後に QuickER を起動し直すよう求められているか（言語切替・更新の「今すぐ再起動」）</summary>
    private bool _relaunchRequested;

    /// <summary>新しいインスタンスを起動する処理（未登録なら null＝自分では起動できない）</summary>
    private Action? _startNewInstance;

    /// <summary>自分で再起動する直前に、単一インスタンスの座を手放す処理（未登録なら null）</summary>
    private Action? _releaseSingleInstance;

    /// <summary>自分で再起動する直前に呼ぶ、単一インスタンスの座を手放す処理を登録する</summary>
    /// <param name="release">座（名前付き Mutex）を手放す処理</param>
    /// <remarks>
    /// 再起動はこのプロセスの終了処理の途中（<c>Application.Exit</c>）で行うため、座はまだこのプロセスが持っている。
    /// 手放さずに起動すると、新しいインスタンスが先に座を取りに来たとき「既に起動中」と判断して黙って終わり、
    /// 再起動が失われる。更新プログラムに再起動を任せる経路では呼ばない（更新プログラムはこのプロセスの終了を待つ）。
    /// </remarks>
    public void ReleaseSingleInstanceBeforeRelaunch(Action release)
    {
        _releaseSingleInstance = release;
    }

    /// <summary>自分で再起動するときに、新しいインスタンスを起動する処理を登録する（起動時に 1 回だけ呼ぶ）</summary>
    /// <param name="startNewInstance">新しいインスタンスを起動する処理</param>
    /// <remarks>
    /// 再起動の要求（<see cref="RequestRelaunch"/>・<see cref="ScheduleUpdateApply"/> の <c>restart</c>）とは別に持つ。
    /// 未登録のまま再起動が求められたときは、自分では起動しない（更新プログラムに任せる経路は従来どおり）。
    /// </remarks>
    public void RelaunchWith(Action startNewInstance)
    {
        _startNewInstance = startNewInstance;
    }

    /// <summary>正常終了の最後に更新を適用するよう登録する</summary>
    /// <param name="applyOnExit">
    /// 更新を適用する処理（引数＝適用後に再起動するか）。このプロセスの終了を待って適用する
    /// 更新プログラムを起動するだけで、呼び出しから戻ること
    /// </param>
    /// <param name="restart">適用後に QuickER を再起動するか</param>
    /// <remarks>
    /// 重ねて登録したときは後の処理を採り、再起動はどちらかが求めていれば行う。
    /// <paramref name="restart"/> は <see cref="RequestRelaunch"/> と同じ要求として扱う
    /// （適用に失敗したときは、登録済みの起動処理で自分で起動し直す）。
    /// </remarks>
    public void ScheduleUpdateApply(Action<bool> applyOnExit, bool restart)
    {
        _applyUpdate = applyOnExit;
        _relaunchRequested |= restart;
    }

    /// <summary>正常終了の最後に QuickER を起動し直すよう求める</summary>
    /// <remarks>起動に使う処理は <see cref="RelaunchWith"/> で登録したもの。</remarks>
    public void RequestRelaunch()
    {
        _relaunchRequested = true;
    }

    /// <summary>DI コンテナの破棄から登録された処理の実行までの、正常終了の最後の連鎖を行う</summary>
    /// <param name="reporter">失敗の記録先（各段を終了の連鎖の 1 段として扱う）</param>
    /// <param name="disposeServices">DI コンテナを破棄する処理</param>
    /// <remarks>
    /// 破棄も 1 段として受け止める。破棄が投げても後段（更新の適用・再起動）へ必ず届かせるため。
    /// </remarks>
    public void CompleteExit(IShutdownFailureReporter reporter, Action disposeServices)
    {
        ShutdownSteps.Run(reporter, "App.DisposeServices", disposeServices);
        Run(reporter);
    }

    /// <summary>登録された処理を実行する（正常終了の最後に 1 回だけ呼ぶ）</summary>
    /// <param name="reporter">失敗の記録先（終了の連鎖の 1 段として扱う）</param>
    /// <remarks>
    /// 更新の適用が失敗した（更新プログラムを起動できなかった）ときは、再起動の要求があれば自分で起動する。
    /// 適用が始まらない以上、起動したインスタンスが止められることもなく、任せた再起動が失われるだけになるため。
    /// 要求がどの経路から来たか（言語切替・更新の「今すぐ再起動」）には依らない。
    /// </remarks>
    public void Run(IShutdownFailureReporter reporter)
    {
        var applyUpdate = _applyUpdate;
        var restart = _relaunchRequested;
        _applyUpdate = null;
        _relaunchRequested = false;

        if (applyUpdate is not null)
        {
            // 再起動の要求があれば更新プログラムに任せる（自分で起動したインスタンスは適用の前に止められる）
            var applied = false;

            ShutdownSteps.Run(
                reporter,
                "Update.ApplyOnExit",
                () =>
                {
                    applyUpdate(restart);
                    applied = true;
                }
            );

            if (applied)
            {
                return;
            }
        }

        if (restart && _startNewInstance is { } relaunch)
        {
            // 新しいインスタンスが座を取れるよう、起動の直前に手放す（手放しの失敗でも起動は試みる）
            if (_releaseSingleInstance is { } release)
            {
                ShutdownSteps.Run(reporter, "App.ReleaseSingleInstance", release);
            }

            ShutdownSteps.Run(reporter, "App.Relaunch", relaunch);
        }
    }
}
