using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQL Server で、Before の Save フックが足した子に別のフックが答える形を、直結とリモートで検証するテストクラス</summary>
/// <remarks>
/// 足す時点・置く所・行の状態・実装先の総当たりは <c>SaveHookAddedRowsTests</c> が SQLite とインメモリで流す。ここは、サーバーが
/// SQL Server のリモートでも同じ答えになるかだけを見る（EF Core 版は流さない）。新しい根は同じグラフを 3 回送り、行が増えないことも見る
/// （SQLite とインメモリは <c>SaveHookResentRowsTests</c>）。
/// </remarks>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.SaveHook, RuntimeTarget.Remote, Server = RuntimeTarget.AdoSqlServer)]
public sealed class SaveHookRemoteAdoSqlServerAddedRowsRuntimeTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>新しい根の主キーを決める所</summary>
    private enum KeySource
    {
        Hook,
        Client,
    }

    [Fact(
        DisplayName = "[SaveHook/SqlServer] Before が足した子を別のフックが通しても飛ばしても、直結とリモートで同じ行が書かれる"
    )]
    public async Task AddedChild_IsAnsweredTheSameOnEveryBackend()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var failures = new List<string>();

        foreach (var remote in new[] { false, true })
        {
            foreach (var skips in new[] { false, true })
            {
                var id = $"{(remote ? "remote" : "direct")} × {(skips ? "Skip" : "Proceed")}";
                var actual = await RunAsync(remote, skips);
                var expected = skips ? "g1=edited" : "g1=edited n10=added";
                output.WriteLine($"{id}：{actual}");

                if (actual != expected)
                {
                    failures.Add($"{id}：期待 {expected}・実際 {actual}");
                }
            }
        }

        foreach (var remote in new[] { false, true })
        {
            foreach (var source in Enum.GetValues<KeySource>())
            {
                var id = $"{(remote ? "remote" : "direct")} × 送り直し {source}";
                var actual = await RunAsync(remote, skips: true, source);
                var expected = source == KeySource.Hook ? "g1=stored g100=new" : "g1=stored g7=new";
                output.WriteLine($"{id}：{actual}");

                if (actual != expected)
                {
                    failures.Add($"{id}：期待 {expected}・実際 {actual}");
                }
            }
        }

        failures.Should().BeEmpty();
    }

    /// <summary>グラフ保存を流し、DB の行（断られたら、行の前に例外の型と文）を返す</summary>
    /// <param name="remote">リモートで保存するか</param>
    /// <param name="skips">足した子を飛ばすか</param>
    /// <param name="newRoot">null なら保存済みの親を更新する。値があれば、主キーをそこで決める新しい親を、同じグラフのまま 3 回保存する</param>
    private async Task<string> RunAsync(bool remote, bool skips, KeySource? newRoot = null)
    {
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        await fixture.ExecuteAsync(
            "INSERT INTO gadgets (gadget_id, name) VALUES (1, N'stored');",
            Ct
        );

        await using var server = remote
            ? await InProcessRemoteServer.StartAsync(
                Register,
                app => app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous),
                Ct
            )
            : null;
        var services = new ServiceCollection();

        if (server is null)
        {
            Register(services);
        }
        else
        {
            services.AddGeneratedHttpRemoteRepositories(
                server.BaseAddress(RemotePaths.DefaultPrefix)
            );
        }

        await using var client = services.BuildServiceProvider();
        var gadgets = client.GetRequiredService<IGadgetRemoteRepository>();
        GadgetEntity gadget;

        if (newRoot is { } source)
        {
            gadget = new GadgetEntity
            {
                GadgetId = GadgetIdValue.Create(source == KeySource.Client ? 7 : 0),
                Name = NameValue.Create("new"),
            };
            gadget.MarkAdded();
        }
        else
        {
            gadget = (await gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct))!;
            gadget.Name = NameValue.Create("edited");
            gadget.MarkUpdated();
        }

        var refused = "";

        for (var attempt = 0; attempt < (newRoot is null ? 1 : 3); attempt++)
        {
            try
            {
                await gadgets.SaveAsync(gadget, cancellationToken: Ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                refused += $"{exception.GetType().Name}: {exception.Message} ";
            }
        }

        await using var connection = await fixture.OpenConnectionAsync(Ct);
        await using var command = new SqlCommand(
            "SELECT STRING_AGG(x, N' ') WITHIN GROUP (ORDER BY x) FROM ("
                + "SELECT CONCAT(N'g', gadget_id, N'=', name) AS x FROM gadgets "
                + "UNION ALL SELECT CONCAT(N'n', note_id, N'=', note) FROM gadget_notes) d",
            connection
        );
        return refused + (string)(await command.ExecuteScalarAsync(Ct))!;

        void Register(IServiceCollection target)
        {
            target.AddGeneratedSqlServerRepositories(fixture.ConnectionString);
            target.AddSaveHook(new AddingHook(newRoot == KeySource.Hook));

            if (skips)
            {
                target.AddSaveHook(new SkippingHook());
            }
        }
    }

    /// <summary>親の Before で子を 1 つ足すフック</summary>
    /// <param name="numbersKeys">新しい親の主キーも振るか</param>
    private sealed class AddingHook(bool numbersKeys) : ISaveHook<GadgetEntity>
    {
        private int _next = 100;

        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (numbersKeys)
            {
                entity.GadgetId = GadgetIdValue.Create(_next++);
            }

            var note = new GadgetNoteEntity
            {
                NoteId = NoteIdValue.Create(10),
                GadgetId = entity.GadgetId,
                Note = NoteValue.Create("added"),
            };
            note.MarkAdded();
            entity.GadgetNotes.Add(note);

            return Task.FromResult(SaveHookDecision.Proceed);
        }
    }

    /// <summary>子を飛ばすフック</summary>
    private sealed class SkippingHook : ISaveHook<GadgetNoteEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetNoteEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(SaveHookDecision.Skip("skipped"));
    }
}
