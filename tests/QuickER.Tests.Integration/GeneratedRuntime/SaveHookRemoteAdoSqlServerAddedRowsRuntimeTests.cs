using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQL Server で、Before の Save フックが足した子に別のフックが答える形を、直結とリモートで検証するテストクラス</summary>
/// <remarks>
/// 足す時点・置く所・行の状態・実装先の総当たりは <c>SaveHookAddedRowsTests</c> が SQLite とインメモリで流す。ここは、サーバーが
/// SQL Server のリモートでも同じ答えになるかだけを見る（EF Core 版は流さない）。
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
    private const string Scope = "save-hook-added-rows-sql-server";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>既知の失敗（同じ欠陥を <c>SaveHookAddedRowsKnownFailures</c> も持つ）</summary>
    private static KnownFailureSet Known { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new KnownEntry(
                    "S2RS1",
                    KnownKind.Pending,
                    GraphSaveRedesignSlices.Record,
                    null,
                    Scope,
                    KnownMatch.ExactSignature,
                    Signature: "remote × Skip"
                ),
            ]
        );

    [Fact(
        DisplayName = "[SaveHook/SqlServer] Before が足した子を別のフックが通しても飛ばしても、直結とリモートで同じ行が書かれる"
    )]
    public async Task AddedChild_IsAnsweredTheSameOnEveryBackend()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var failures = new List<EngineFailure>();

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
                    failures.Add(new EngineFailure(Scope, id, $"期待 {expected}・実際 {actual}"));
                }
            }
        }

        Known
            .Classify(failures, scope => scope == Scope)
            .AssertClean(
                "SQL Server のフックの足した子",
                new EngineReport(EngineIds.GeneratedRuntime)
            );
    }

    /// <summary>親を更新するグラフ保存を流し、DB の行（断られたら例外の型と文）を返す</summary>
    private async Task<string> RunAsync(bool remote, bool skips)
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
        var gadget = (await gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct))!;
        gadget.Name = NameValue.Create("edited");
        gadget.MarkUpdated();

        try
        {
            await gadgets.SaveAsync(gadget, cancellationToken: Ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return $"{exception.GetType().Name}: {exception.Message}";
        }

        await using var connection = await fixture.OpenConnectionAsync(Ct);
        await using var command = new SqlCommand(
            "SELECT STRING_AGG(x, N' ') WITHIN GROUP (ORDER BY x) FROM ("
                + "SELECT CONCAT(N'g', gadget_id, N'=', name) AS x FROM gadgets "
                + "UNION ALL SELECT CONCAT(N'n', note_id, N'=', note) FROM gadget_notes) d",
            connection
        );
        return (string)(await command.ExecuteScalarAsync(Ct))!;

        void Register(IServiceCollection target)
        {
            target.AddGeneratedSqlServerRepositories(fixture.ConnectionString);
            target.AddSaveHook(new AddingHook());

            if (skips)
            {
                target.AddSaveHook(new SkippingHook());
            }
        }
    }

    /// <summary>親の Before で子を 1 つ足すフック</summary>
    private sealed class AddingHook : ISaveHook<GadgetEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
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
