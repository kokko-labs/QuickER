using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 生成したリモートサーバー（SQL Server の QuickER 版 Repository）で、クエリの実行中にクライアントが要求を取り消したときの
/// 扱いを、実 SQL Server（Testcontainers・Docker 依存）で確かめるテスト
/// </summary>
/// <remarks>
/// <para>
/// 要求のトークンが取り消されると、SqlClient は実行中のコマンドを取り消し、その取り消しを自分の型の例外
/// （<see cref="SqlException"/>「Operation cancelled by user」）で報告する。応答の相手はもういないので、サーバーの障害
/// （Error のログ・500 のフック）として扱ってはいけない。
/// </para>
/// <para>
/// 一方で、取り消しと重なっただけの別の失敗（DB の例外でないもの）と、取り消していない要求の DB のエラーは、
/// 今までどおりサーバーの障害として記録されなければならない（取り消しの扱いが本物の障害を隠さないことの対照）。
/// </para>
/// <para>
/// 取り消しは時間で掛けず、サーバーが見たい点に来た合図（SELECT がロックの待ちに入った・Save フックに入った）を
/// 見てから掛ける。時間で掛けると、混んだ機械では取り消しがサーバーのその点より前（要求を送る前・本文を読む前・
/// コマンドを送る前）に届き、表明が見たい形が起きずに全件の実行でだけ落ちる。合図が上限の間に届かなければ、
/// 何が起きなかったかを名指しして失敗する。
/// </para>
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(
    RuntimeFeatures.RemoteTransport,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlServer
)]
public sealed class RemoteTransportRemoteAdoSqlServerRuntimeTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
) : IAsyncLifetime
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly RecordingLoggerProvider _log = new();
    private readonly ConcurrentQueue<Exception> _hooks = new();
    private readonly SemaphoreSlim _completed = new(0);
    private InProcessRemoteServer? _server;
    private ServiceProvider? _client;

    /// <summary>テストごとに差し込む、サーバー側のゲジェットの Save フック</summary>
    private ISaveHook<GadgetEntity>? _saveHook;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        await fixture.ResetSchemaAsync(Ct);
        await fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync();
        }

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }
    }

    /// <summary>サーバーを立て、クライアントの DI を組む</summary>
    private async Task StartAsync()
    {
        _server = await InProcessRemoteServer.StartAsync(
            services =>
            {
                services.AddGeneratedSqlServerRepositories(fixture.ConnectionString);

                if (_saveHook is not null)
                {
                    services.AddSingleton(_saveHook);
                }
            },
            app =>
            {
                app.Use(
                    async (context, next) =>
                    {
                        try
                        {
                            await next(context);
                        }
                        finally
                        {
                            _completed.Release();
                        }
                    }
                );
                app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous)
                    .WithMetadata(
                        new RemoteErrorDetailPolicy(false, (_, ex) => _hooks.Enqueue(ex))
                    );
            },
            Ct,
            builder =>
            {
                builder.Logging.AddProvider(_log);
                builder.Logging.SetMinimumLevel(LogLevel.Debug);
            }
        );
        _client = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(_server.BaseAddress(RemotePaths.DefaultPrefix))
            .BuildServiceProvider();
    }

    private IGadgetRemoteRepository Gadgets =>
        _client!.GetRequiredService<IGadgetRemoteRepository>();

    /// <summary>サーバーが要求を処理し終えるのを待つ（Insert などの先行の要求の分も数える）</summary>
    private async Task WaitCompletedAsync(int requests = 1)
    {
        for (var i = 0; i < requests; i++)
        {
            (await _completed.WaitAsync(TimeSpan.FromSeconds(30), Ct)).Should().BeTrue();
        }
    }

    /// <summary>合図を待つ上限（混んだ機械でも届く長さ。届かなければ名指しで失敗する）</summary>
    private static readonly TimeSpan SignalLimit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 要求の処理が、指定のセッションのロックを待つ SQL Server の要求になるまで待つ（取り消す時点の合図）
    /// </summary>
    /// <remarks>
    /// <para>
    /// サーバーの SELECT がロックの待ちに入ったことを <c>sys.dm_exec_requests</c> の <c>blocking_session_id</c> で見る。
    /// この時点で SqlClient はコマンドを実行しているので、取り消しは実行中のコマンドの取り消しとして報告される。
    /// </para>
    /// <para>
    /// 要求が先に終わったか、上限の間に待ちに入らなければ、何が起きたかを名指しして失敗する（黙って時間で取り消さない）。
    /// </para>
    /// </remarks>
    private async Task WaitUntilBlockedByAsync(int blockingSessionId, Task pending)
    {
        await using var watcher = new SqlConnection(fixture.ConnectionString);
        await watcher.OpenAsync(Ct);
        await using var probe = watcher.CreateCommand();
        probe.CommandText =
            "SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id = @blocker";
        probe.Parameters.AddWithValue("@blocker", blockingSessionId);
        var deadline = DateTime.UtcNow + SignalLimit;

        while (true)
        {
            if (pending.IsCompleted)
            {
                await pending;
                Assert.Fail("サーバーの SELECT がロックの待ちに入る前に要求が終わった");
            }

            if ((int)(await probe.ExecuteScalarAsync(Ct))! > 0)
            {
                return;
            }

            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail(
                    $"サーバーの SELECT が {SignalLimit.TotalSeconds} 秒の間にロックの待ちに入らなかった"
                );
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), Ct);
        }
    }

    /// <summary>サーバーの合図を待つ（要求が先に終わったか、上限の間に届かなければ名指しで失敗する）</summary>
    private static async Task WaitForSignalAsync(Task signal, Task pending, string failure)
    {
        var first = await Task.WhenAny(signal, pending, Task.Delay(SignalLimit, Ct));

        if (first == signal)
        {
            return;
        }

        if (first == pending)
        {
            await pending;
            Assert.Fail($"{failure}（合図の前に要求が終わった）");
        }

        Assert.Fail($"{failure}（{SignalLimit.TotalSeconds} 秒の間に合図が届かなかった）");
    }

    /// <summary>エンジンのログとフックを出力へ書く（報告用）</summary>
    private void Describe(string label, Exception? failure)
    {
        output.WriteLine($"{label}: failure={failure?.GetType().Name ?? "-"} {failure?.Message}");

        foreach (var entry in _log.Entries.Where(e => e.Category == "QuickER.RemoteServer"))
        {
            output.WriteLine(
                $"  log {entry.Level}: {entry.Exception?.GetType().FullName} {entry.Exception?.Message}"
            );
        }

        foreach (var hook in _hooks)
        {
            output.WriteLine($"  hook {hook.GetType().FullName}: {hook.Message}");
        }
    }

    [Fact(
        DisplayName = "[RemoteSqlClient] クエリの実行中にクライアントが取り消した要求は、サーバーの障害として記録しない"
    )]
    public async Task ClientCancelDuringQuery_IsNotAFault()
    {
        await StartAsync();

        // 表全体を排他ロックで押さえ、GetAll の SELECT をロックの待ちで止める
        await using var locker = new SqlConnection(fixture.ConnectionString);
        await locker.OpenAsync(Ct);
        await using var transaction = (SqlTransaction)await locker.BeginTransactionAsync(Ct);
        await using (var lockCommand = locker.CreateCommand())
        {
            lockCommand.Transaction = transaction;
            lockCommand.CommandText = "SELECT COUNT(*) FROM gadgets WITH (TABLOCKX, HOLDLOCK)";
            await lockCommand.ExecuteScalarAsync(Ct);
        }

        // 取り消すのは、サーバーの SELECT がロックの待ちに入った（SqlClient がコマンドを実行している）のを見てから。
        // 時間で取り消すと、混んだ機械ではサーバーがコマンドを送る前に取り消しが届き、SqlClient は実行前の取り消しを
        // TaskCanceledException で報告する（この表明が見たい実行中の取り消しの SqlException にならない）
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Exception? failure = null;
        var query = Gadgets.GetAllAsync(cancel.Token);
        await WaitUntilBlockedByAsync(locker.ServerProcessId, query);
        await cancel.CancelAsync();

        try
        {
            await query;
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await WaitCompletedAsync();
        await transaction.RollbackAsync(Ct);
        Describe("cancel during query", failure);

        failure
            .Should()
            .BeAssignableTo<OperationCanceledException>("クライアントは自分で取り消した");
        _log.Engine(LogLevel.Error)
            .Should()
            .BeEmpty("応答の相手のいない取り消しはサーバーの障害ではない");
        _hooks.Should().BeEmpty();
        _log.Engine(LogLevel.Debug)
            .Should()
            .ContainSingle("切断として扱った 1 件は Debug で記録する")
            .Which.Exception.Should()
            .BeOfType<SqlException>();
    }

    [Fact(
        DisplayName = "[RemoteSqlClient] 対照: 取り消しと重なった DB の例外でない失敗は、サーバーの障害として記録する"
    )]
    public async Task NonDatabaseFailureDuringCancel_IsStillAFault()
    {
        var hook = new FailingWhenCancelledHook();
        _saveHook = hook;
        await StartAsync();

        var gadget = new GadgetEntity
        {
            GadgetId = GadgetIdValue.Create(1),
            Name = NameValue.Create("alpha"),
        };
        gadget.MarkAdded();

        // 取り消すのは、サーバーがフックに入ったのを見てから。時間で取り消すと、混んだ機械ではサーバーが要求の本文を
        // 読む前・接続を開く前に取り消しが届き、フックが走らないまま切断として終わる（この対照が見たい失敗が起きない）
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Exception? failure = null;
        var save = Gadgets.SaveAsync(gadget, cancellationToken: cancel.Token);
        await WaitForSignalAsync(hook.Entered.Task, save, "サーバーが Save フックに入らなかった");
        await cancel.CancelAsync();

        try
        {
            await save;
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await WaitCompletedAsync();
        Describe("non-database failure during cancel", failure);

        _log.Engine(LogLevel.Error)
            .Select(entry => entry.Exception?.Message)
            .Should()
            .Contain("failed after the request was cancelled");
        _hooks.Select(ex => ex.Message).Should().Contain("failed after the request was cancelled");
    }

    /// <summary>要求が取り消されるまで待ち、取り消された後に DB の例外でない失敗を投げる Save フック</summary>
    private sealed class FailingWhenCancelledHook : ISaveHook<GadgetEntity>
    {
        /// <summary>サーバーがフックに入った合図（テストはこれを見てから取り消す）</summary>
        public TaskCompletionSource Entered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<SaveHookDecision> BeforeSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            Entered.TrySetResult();

            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // 取り消しと重なった本物の不具合（取り消しの例外を内側に持たない）
                throw new InvalidOperationException("failed after the request was cancelled");
            }

            return SaveHookDecision.Proceed;
        }
    }

    [Fact(
        DisplayName = "[RemoteSqlClient] 対照: 取り消していない要求の DB のエラーは、サーバーの障害として記録する"
    )]
    public async Task DatabaseErrorWithoutCancel_IsAFault()
    {
        await StartAsync();

        await using (var connection = new SqlConnection(fixture.ConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var drop = connection.CreateCommand();
            drop.CommandText = "DROP TABLE gadget_notes";
            await drop.ExecuteNonQueryAsync(Ct);
        }

        Exception? failure = null;

        try
        {
            await _client!.GetRequiredService<IGadgetNoteRemoteRepository>().GetAllAsync(Ct);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await WaitCompletedAsync();
        Describe("database error without cancel", failure);

        failure.Should().BeOfType<RemoteRepositoryException>().Which.StatusCode.Should().Be(500);
        _log.Engine(LogLevel.Error)
            .Should()
            .ContainSingle()
            .Which.Exception.Should()
            .BeOfType<SqlException>();
        _hooks.Should().ContainSingle().Which.Should().BeOfType<SqlException>();
    }
}
