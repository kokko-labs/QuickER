using System;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;
using IsolationLevel = System.Transactions.IsolationLevel;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// DB に届いた後の失敗（文の段）に対する、直結の書き込みの結果不明の包みと届かない判定を検証するテストの共通基底
/// </summary>
/// <remarks>
/// <para>
/// 行は <see cref="DatabaseStatementRows"/>。派生はドライバごと（MySQL は中継を通す行と通さない行で 2 つ）で、行の Theory と、
/// コンテナの DB（<see cref="StatementDatabase"/>）と判定の口だけを差し込む。操作は <see cref="DatabaseStatementTargets"/> が生成の
/// Repository で流す。
/// </para>
/// <para>
/// 起こし方：ロック待ちの行は、別の接続（持ち主）が鍵の行を入れたトランザクションを開いたまま操作を流し、待っているセッションが
/// 見えてから中継の両側をリセットするか、そのセッションを殺す（時間切れの行はコマンドのタイムアウト 1 秒に任せる）。トリガーの行は、
/// トリガーの待ちが見えてから中継をリセットする。COMMIT の行は、中継がクライアントの側を閉じてから COMMIT の塊を上流へ送り、
/// 送った直後に上流の側を閉じる（COMMIT は DB に届き、応答はドライバへ届かない。Oracle はインターセプターの合成）。
/// </para>
/// <para>
/// 行の目印：操作の接続には行ごとに一意の目印を付け、待つセッションの観測はその目印のセッションだけを見る（付けられる DB だけ。
/// <see cref="StatementDatabase"/>）。待つセッションが見えないまま操作が終わったときと、見えたのに中継にリセットする接続が無い
/// ときは、行の誤りとして名指しで止める。行の終わりには、表を空にする前に目印のセッションでサーバーに残っているものを殺す
/// （中継で切った接続のサーバー側のセッションが次の行の鍵で待ち続けないようにする）。
/// </para>
/// <para>
/// 上限：どの行も 30 秒で打ち切る。止まった操作を見捨てるときは、先に持ち主を巻き戻してから、10 秒の上限で決着を待つ（持ち主を
/// 巻き戻す前に止まった接続を破棄すると、破棄が走っている文を待って長く止まる）。行の数は、持ち主を巻き戻した 3 秒後（トリガーの
/// 行は待ちが終わった 3 秒後）に数える。
/// </para>
/// </remarks>
public abstract class DatabaseStatementRuntimeTestsBase(ITestOutputHelper output)
{
    /// <summary>行ごとの上限</summary>
    private static readonly TimeSpan RowLimit = TimeSpan.FromSeconds(30);

    /// <summary>待っているセッションが見えるまでの上限</summary>
    private static readonly TimeSpan SessionLimit = TimeSpan.FromSeconds(15);

    /// <summary>見捨てた操作の決着を待つ上限（持ち主を巻き戻した後）</summary>
    private static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(10);

    /// <summary>持ち主を巻き戻した後（トリガーの待ちが終わった後）に行を数えるまでの待ち</summary>
    private static readonly TimeSpan CountDelay = TimeSpan.FromSeconds(3);

    /// <summary>セッションを見に行く間隔</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>時間切れの行のコマンドのタイムアウト（秒）</summary>
    private const int LockTimeoutSeconds = 1;

    /// <summary>コンテナの DB</summary>
    private protected abstract StatementDatabase Database { get; }

    /// <summary>判定の口</summary>
    protected abstract ConnectivityJudge Judge { get; }

    /// <summary>行を流して表明する</summary>
    /// <param name="id">行の Id</param>
    protected async Task RunRowAsync(string id)
    {
        var input = DatabaseStatementRows.Table[id].Input;
        var ct = TestContext.Current.CancellationToken;
        Assert.SkipUnless(Database.IsAvailable, Database.UnavailableReason);
        await Database.CreateTablesAsync(ct);
        var marker = StatementDatabase.NewMarker();

        try
        {
            await RunCoreAsync(id, input, marker, ct);
        }
        finally
        {
            // 表を空にする前に、この行の操作の接続のセッションでサーバーに残っているものを終わらせる（次の行へ残さない）
            try
            {
                await Database
                    .EndMarkedSessionsAsync(marker, CancellationToken.None)
                    .WaitAsync(RowLimit, ct);
            }
            catch (Exception failure)
            {
                // 片付けの失敗は行の結果にしない（次の行の観測は自分の目印のセッションだけを見る）
                output.WriteLine(
                    $"{id}: 目印のセッションの片付けに失敗した {ConnectivityRuntimeTestsBase.Describe(failure)}（{failure.Message}）"
                );
            }

            try
            {
                await Database.ResetAsync(CancellationToken.None).WaitAsync(RowLimit, ct);
            }
            catch (Exception failure)
            {
                // 片付けの失敗は行の結果にしない（次の行もスキーマを空にしてから始める）
                output.WriteLine(
                    $"{id}: 片付けに失敗した {ConnectivityRuntimeTestsBase.Describe(failure)}"
                );
            }
        }
    }

    private async Task RunCoreAsync(
        string id,
        DatabaseStatementCase input,
        string marker,
        CancellationToken ct
    )
    {
        TcpRelay? relay = null;
        DbConnection? owner = null;
        DbTransaction? ownerTransaction = null;
        DbConnection? user = null;
        Task? operation = null;
        var finished = false;
        Exception? thrown = null;
        var userStillOpen = false;
        var rolledBack = Stopwatch.StartNew();

        try
        {
            var (upstreamHost, upstreamPort) = Database.Upstream;

            if (input.UsesRelay)
            {
                relay = await TcpRelay.StartAsync(
                    upstreamHost,
                    upstreamPort,
                    input.Shape == DatabaseStatementShape.ResetOnCommit
                        ? Database.CommitMatcher
                        : null,
                    ct
                );
            }

            var (host, port) = relay is null
                ? (upstreamHost, upstreamPort)
                : ("127.0.0.1", relay.Port);

            if (input.Shape == DatabaseStatementShape.ResetDuringTrigger)
            {
                await Database.CreateWaitTriggerAsync(ct);
            }

            if (input.Shape == DatabaseStatementShape.UniqueViolation)
            {
                await using var first = await Database.OpenDirectAsync(ct);
                await ExecuteAsync(first, null, Database.OwnerInsertSql, ct);
            }

            if (input.WaitsOnLock)
            {
                owner = await Database.OpenDirectAsync(ct);
                ownerTransaction = await owner.BeginTransactionAsync(
                    System.Data.IsolationLevel.ReadCommitted,
                    ct
                );
                await ExecuteAsync(owner, ownerTransaction, Database.OwnerInsertSql, ct);
            }

            int? commandTimeout =
                input.Shape == DatabaseStatementShape.LockTimeout ? LockTimeoutSeconds : null;
            var connectionString = Database.ConnectionString(host, port, commandTimeout, marker);

            if (input.Shape == DatabaseStatementShape.UserOpenedConnection)
            {
                user = Database.CreateConnection(connectionString);
                await user.OpenAsync(ct);
            }

            var target = new StatementTarget(
                connectionString,
                commandTimeout,
                () => relay?.ResetAll(),
                user,
                marker,
                input.FailsCommitByInterceptor
            );
            operation = Task.Run(
                () =>
                    input.Shape == DatabaseStatementShape.AmbientTransaction
                        ? RunInAmbientTransactionAsync(id, input, target, ct)
                        : DatabaseStatementTargets.RunAsync(input, target, ct),
                ct
            );

            await CauseFailureAsync(id, input, marker, operation, relay, ct);
            finished = await Task.WhenAny(operation, Task.Delay(RowLimit, ct)) == operation;

            if (finished)
            {
                thrown = await Record.ExceptionAsync(() => operation);
            }

            userStillOpen = user?.State == ConnectionState.Open;
        }
        finally
        {
            // 見捨てた操作の決着より先に、ロックの持ち主を巻き戻す
            if (ownerTransaction is not null)
            {
                try
                {
                    await ownerTransaction.RollbackAsync(CancellationToken.None);
                    await ownerTransaction.DisposeAsync();
                }
                catch (Exception failure)
                {
                    // 持ち主の巻き戻しの失敗は出力へ書き、接続の破棄で巻き戻す
                    output.WriteLine(
                        $"{id}: 持ち主の巻き戻しが失敗した {ConnectivityRuntimeTestsBase.Describe(failure)}"
                    );
                }

                rolledBack.Restart();
            }

            if (owner is not null)
            {
                await owner.DisposeAsync();
            }

            if (operation is not null && !operation.IsCompleted)
            {
                await Task.WhenAny(operation, Task.Delay(SettleLimit, CancellationToken.None));
                output.WriteLine(
                    operation.IsCompleted
                        ? $"{id}: 見捨てた操作は持ち主を巻き戻した後に終わった"
                        : $"{id}: 見捨てた操作は持ち主を巻き戻した後も {SettleLimit.TotalSeconds} 秒の間に終わらなかった"
                );
            }

            if (user is not null)
            {
                await user.DisposeAsync();
            }

            if (relay is not null)
            {
                await relay.DisposeAsync();
            }
        }

        finished.Should().BeTrue($"{id} は {RowLimit.TotalSeconds} 秒の間に終わるはず");

        if (relay is not null && input.Shape == DatabaseStatementShape.ResetOnCommit)
        {
            relay
                .MatchedChunks.Should()
                .Be(1, $"{id}：中継は COMMIT の塊を 1 回見分けてリセットするはず");
        }

        await WaitBeforeCountAsync(input, marker, rolledBack, ct);
        var (table, keyColumn) =
            input.Operation == DatabaseStatementOperation.HookWriteBinary
                ? ("value_probes", "probe_id")
                : ("customers", "customer_id");
        var rows = await Database.CountAsync(table, keyColumn, ct);
        output.WriteLine(
            $"{id}: {(thrown is null ? "成功" : $"{ConnectivityRuntimeTestsBase.Describe(thrown)}（{thrown.Message}）")}・行 {rows}"
        );

        if (input.ExpectsSuccess)
        {
            thrown.Should().BeNull($"{id} は成功するはず");
            userStillOpen
                .Should()
                .BeTrue($"{id}：EF Core は自分で開いていない接続を書き込みの後も閉じない");
        }
        else
        {
            thrown.Should().NotBeNull($"{id} は失敗するはず");
            AssertJudged(id, input, thrown!);
        }

        if (input.ExpectedRows is { } expected)
        {
            rows.Should().Be(expected, $"{id}：失敗の後に残る鍵の行の数");
        }
    }

    private void AssertJudged(string id, DatabaseStatementCase input, Exception thrown)
    {
        // EF Core は、送った文の失敗を DbUpdateException で包み、接続を開く段の失敗は包まない。包まない行（保存・殺す行）は、
        // 開き終える前に失敗を起こしても判定と行の数が同じになるので、ここで見分ける
        if (input.FailsAfterWaitIsSeen && input.Driver != DatabaseDriver.SqlClientAdo)
        {
            HasDbUpdateException(thrown)
                .Should()
                .BeTrue(
                    $"{id}：待っているのを見てから起こした失敗は文の段の失敗のはず（操作が文を送る前のセッションか、ほかのセッションを待ちと取り違えた。{ConnectivityRuntimeTestsBase.Describe(thrown)}）"
                );
        }

        if (input.ExpectsHookFailure)
        {
            // 巻き戻しとトランザクションの破棄が切れた接続で失敗しても、呼び出し側へ届くのはフックの例外そのもの
            thrown
                .Should()
                .BeOfType<IOException>(
                    $"{id}：破棄の失敗（接続が閉じていることの InvalidOperationException）がフックの例外を置き換えない"
                );
            thrown.Message.Should().Be(DatabaseStatementTargets.HookFailureMessage, id);
        }

        if (input.ExpectsWrap)
        {
            Judge
                .IsOutcomeUnknown(thrown)
                .Should()
                .BeTrue(
                    $"{id}：自分で開いた接続で書き込みを送った後の届かない失敗は結果不明で包む"
                );
            Judge
                .IsUnreachable(thrown)
                .Should()
                .BeFalse(
                    $"{id}：包みそのものは届かない判定にならない（もう一度書くと二重になりうる）"
                );
            thrown.InnerException.Should().NotBeNull(id);
            Judge
                .IsUnreachable(thrown.InnerException!)
                .Should()
                .BeTrue($"{id}：包みの内側は届かない失敗");
            return;
        }

        Judge
            .IsOutcomeUnknown(thrown)
            .Should()
            .BeFalse(
                $"{id}：サーバーが答えた失敗・自分のトランザクションの COMMIT の前の失敗・外のトランザクションと Save フックの文脈の失敗は包まない"
            );
        Judge
            .IsUnreachable(thrown)
            .Should()
            .Be(input.ExpectsUnreachable, $"{id}：届かない判定の答え");
    }

    /// <summary>例外か内側の例外に、EF Core が送った文の失敗を包む <see cref="DbUpdateException"/> があるか</summary>
    private static bool HasDbUpdateException(Exception thrown)
    {
        for (Exception? current = thrown; current is not null; current = current.InnerException)
        {
            if (current is DbUpdateException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>操作が待っている間に失敗を起こす（ロックの時間切れ・一意制約・COMMIT・Save フック・U1 は何もしない）</summary>
    private async Task CauseFailureAsync(
        string id,
        DatabaseStatementCase input,
        string marker,
        Task operation,
        TcpRelay? relay,
        CancellationToken ct
    )
    {
        switch (input.Shape)
        {
            case DatabaseStatementShape.LockReset or DatabaseStatementShape.AmbientTransaction:
                ResetRelay(
                    id,
                    relay!,
                    await WaitForSessionAsync(id, StatementWait.Lock, marker, operation, ct)
                );
                break;
            case DatabaseStatementShape.ResetDuringTrigger:
                ResetRelay(
                    id,
                    relay!,
                    await WaitForSessionAsync(id, StatementWait.Sleep, marker, operation, ct)
                );
                break;
            case DatabaseStatementShape.SessionKill:
                await Database.KillAsync(
                    await WaitForSessionAsync(id, StatementWait.Lock, marker, operation, ct),
                    ct
                );
                break;
        }
    }

    /// <summary>待っているセッションが見えた後に中継の両側をリセットする（リセットした接続が 0 本なら行の誤りとして投げる）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="relay">中継</param>
    /// <param name="session">見えたセッション</param>
    /// <remarks>
    /// 見えたセッションが操作の接続のものなら、その接続は中継を通っているので、リセットする接続は 1 本以上ある。0 本なのは、
    /// 操作がまだ中継へつながっていないのにほかのセッションを見つけた形で、リセットが空振りして操作が待ち続けるか、つながる前の
    /// 失敗を届いた後の失敗と取り違える。黙って進めず、見えたセッションを名指しして止める。
    /// </remarks>
    private static void ResetRelay(string id, TcpRelay relay, string session)
    {
        if (relay.ResetAll() == 0)
        {
            throw new InvalidOperationException(
                $"{id}：待っているセッション {session} が見えたのに、中継にリセットする接続が無かった（操作の接続でないセッションを見つけた）"
            );
        }
    }

    /// <summary>操作のセッションが待ちに入るのを待つ</summary>
    /// <remarks>
    /// 待ちが見えないまま操作が終わるか、上限を過ぎたら、行の誤りとして投げる。黙って進めると、失敗を起こしていないのに、操作が
    /// ほかの理由で落ちた失敗を、待っている間に起こした失敗として判定してしまう。
    /// </remarks>
    private async Task<string> WaitForSessionAsync(
        string id,
        StatementWait wait,
        string marker,
        Task operation,
        CancellationToken ct
    )
    {
        var elapsed = Stopwatch.StartNew();

        while (!operation.IsCompleted)
        {
            if (await Database.FindWaitingSessionAsync(wait, marker, ct) is { } session)
            {
                return session;
            }

            if (elapsed.Elapsed > SessionLimit)
            {
                throw new InvalidOperationException(
                    $"{id}：操作のセッションが {SessionLimit.TotalSeconds} 秒の間に待ち（{wait}）に入らなかった"
                );
            }

            await Task.Delay(PollInterval, ct);
        }

        var failure = await Record.ExceptionAsync(() => operation);
        throw new InvalidOperationException(
            $"{id}：操作のセッションの待ち（{wait}）が見える前に操作が終わった（{(failure is null ? "成功" : ConnectivityRuntimeTestsBase.Describe(failure))}）",
            failure
        );
    }

    /// <summary>行を数える前に待つ（持ち主の巻き戻しかトリガーの待ちの後に文が確定するかを見るため）</summary>
    private async Task WaitBeforeCountAsync(
        DatabaseStatementCase input,
        string marker,
        Stopwatch rolledBack,
        CancellationToken ct
    )
    {
        if (input.Shape == DatabaseStatementShape.ResetDuringTrigger)
        {
            var elapsed = Stopwatch.StartNew();

            while (
                elapsed.Elapsed < SessionLimit
                && await Database.FindWaitingSessionAsync(StatementWait.Sleep, marker, ct)
                    is not null
            )
            {
                await Task.Delay(PollInterval, ct);
            }

            await Task.Delay(CountDelay, ct);
            return;
        }

        if (input.WaitsOnLock)
        {
            var rest = CountDelay - rolledBack.Elapsed;

            if (rest > TimeSpan.Zero)
            {
                await Task.Delay(rest, ct);
            }

            return;
        }

        if (input.UsesRelay || input.FailsCommitByInterceptor)
        {
            await Task.Delay(CountDelay, ct);
        }
    }

    /// <summary>外のトランザクション（完了しない <see cref="TransactionScope"/>）の中で操作を流す（scope の破棄の失敗は出力へ書き、操作の失敗を投げ直す）</summary>
    private async Task RunInAmbientTransactionAsync(
        string id,
        DatabaseStatementCase input,
        StatementTarget target,
        CancellationToken ct
    )
    {
        var scope = new TransactionScope(
            TransactionScopeOption.Required,
            new TransactionOptions
            {
                IsolationLevel = IsolationLevel.ReadCommitted,
                Timeout = TimeSpan.FromMinutes(1),
            },
            TransactionScopeAsyncFlowOption.Enabled
        );
        Exception? failure = null;

        try
        {
            await DatabaseStatementTargets.RunAsync(input, target, ct);
        }
        catch (Exception caught)
        {
            failure = caught;
        }

        try
        {
            scope.Dispose();
        }
        catch (Exception disposal)
        {
            output.WriteLine(
                $"{id}: scope の破棄が失敗した {ConnectivityRuntimeTestsBase.Describe(disposal)}"
            );
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    private static async Task ExecuteAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        CancellationToken ct
    )
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}
