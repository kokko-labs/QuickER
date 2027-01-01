using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>保存の途中で行が書かれる網の実装先</summary>
public enum TriggerGridBackend
{
    /// <summary>QuickER 版</summary>
    Ado,

    /// <summary>EF Core 版</summary>
    EfCore,

    /// <summary>サーバーが QuickER 版のリモート</summary>
    RemoteAdo,

    /// <summary>サーバーが EF Core 版のリモート</summary>
    RemoteEfCore,
}

/// <summary>1 組を続けて 2 回書いた答え</summary>
/// <param name="First">1 回目の答え（書いた行の数か真偽。断られたら例外の型と理由）</param>
/// <param name="State">1 回目の後の、きっかけの行の状態</param>
/// <param name="Stored">1 回目の後の DB の行</param>
/// <param name="Second">残った行を全部直した 2 回目の答え（書く行が無ければ null）</param>
/// <param name="StoredAfterSecond">2 回目の後の DB の行（2 回目が無ければ null）</param>
public sealed record TriggerGridRun(
    string First,
    string State,
    string Stored,
    string? Second,
    string? StoredAfterSecond
);

/// <summary>外のトランザクションの中で書き、外を閉じた後に同じ書き込みをもう一度流した答え</summary>
/// <param name="First">外の中の答え</param>
/// <param name="Stored">外を閉じた後の DB の行</param>
/// <param name="Again">もう一度流した答え</param>
/// <param name="StoredAfterAgain">もう一度流した後の DB の行</param>
public sealed record OuterTransactionRun(
    string First,
    string Stored,
    string Again,
    string StoredAfterAgain
);

/// <summary>保存の途中で行が書かれる網と、外のトランザクションの組を、SQL Server へ流す世界（実装先とフックの有無ごとに 1 つ作る）</summary>
/// <remarks>
/// 表は ConcurrencyFixture の <c>gadgets</c>・<c>gadget_notes</c>（行バージョンあり）と <c>kits</c>・<c>kit_parts</c>（部品は行バージョンなし）。
/// 1 組ごとに行を入れ直し、書き手は 1 回目の書き込みの間だけ働かせる。
/// </remarks>
public sealed partial class TriggerGridWorld : IAsyncDisposable
{
    private const int Target = 10;
    private const int Sibling = 11;
    private const string TriggerName = "user_writer";

    private readonly SqlServerContainerFixture _fixture;
    private readonly ServiceProvider _client;
    private readonly InProcessRemoteServer? _server;
    private readonly WriterHook? _hook;
    private readonly CancellationToken _cancellationToken;

    private TriggerGridWorld(
        SqlServerContainerFixture fixture,
        ServiceProvider client,
        InProcessRemoteServer? server,
        WriterHook? hook,
        CancellationToken cancellationToken
    )
    {
        _fixture = fixture;
        _client = client;
        _server = server;
        _hook = hook;
        _cancellationToken = cancellationToken;
    }

    /// <summary>表を作り直し、実装先のリポジトリを用意する</summary>
    /// <param name="fixture">SQL Server のコンテナ</param>
    /// <param name="backend">実装先</param>
    /// <param name="withHook">メモと部品の Save フックを登録するか（EF Core 版は、フックがあると別の経路で保存する）</param>
    /// <param name="cancellationToken">取り消し</param>
    public static async Task<TriggerGridWorld> CreateAsync(
        SqlServerContainerFixture fixture,
        TriggerGridBackend backend,
        bool withHook,
        CancellationToken cancellationToken
    )
    {
        await fixture.ResetSchemaAsync(cancellationToken);
        await fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), cancellationToken);
        var hook = withHook ? new WriterHook() : null;

        if (backend is TriggerGridBackend.Ado or TriggerGridBackend.EfCore)
        {
            var services = new ServiceCollection();
            Register(services, backend == TriggerGridBackend.EfCore);
            return new(fixture, services.BuildServiceProvider(), null, hook, cancellationToken);
        }

        var server = await InProcessRemoteServer.StartAsync(
            services => Register(services, backend == TriggerGridBackend.RemoteEfCore),
            app => app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous),
            cancellationToken
        );
        var client = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(server.BaseAddress(RemotePaths.DefaultPrefix))
            .BuildServiceProvider();
        return new(fixture, client, server, hook, cancellationToken);

        void Register(IServiceCollection services, bool efCore)
        {
            _ = efCore
                ? services.AddGeneratedEfCoreRepositories(options =>
                    options.UseSqlServer(fixture.ConnectionString).IgnoreServiceProviderCacheLimit()
                )
                : services.AddGeneratedSqlServerRepositories(fixture.ConnectionString);

            if (hook is not null)
            {
                services.AddSaveHook(hook);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }
    }

    /// <summary>行を入れ直し、1 組を続けて 2 回書く</summary>
    /// <param name="gridCase">組</param>
    /// <param name="writes">書き手を働かせるか（偽は、同じ手を書き手なしで流す基準）</param>
    public async Task<TriggerGridRun> RunAsync(TriggerGridCase gridCase, bool writes)
    {
        await SeedAsync(gridCase);

        if (writes)
        {
            await StartWriterAsync(gridCase);
        }

        return gridCase switch
        {
            { IsOwn: false } => await RunGraphAsync(gridCase),
            { Versioned: true } => await RunOwnAsync(
                gridCase,
                _client.GetRequiredService<IGadgetNoteRemoteRepository>(),
                gridCase.Statement == SaveOperation.Insert
                    ? NewNote(Target)
                    : await NoteAsync(Target),
                (note, text) => note.Note = NoteValue.Create(text)
            ),
            _ => await RunOwnAsync(
                gridCase,
                _client.GetRequiredService<IKitPartRemoteRepository>(),
                gridCase.Statement == SaveOperation.Insert
                    ? new KitPartEntity { PartId = PartIdValue.Create(Target) }
                    : (
                        await _client
                            .GetRequiredService<IKitPartRemoteRepository>()
                            .GetByIdAsync(PartIdValue.Create(Target), _cancellationToken)
                    )!,
                (part, text) => part.KitCode = CodeValue.Create(text)
            ),
        };
    }

    /// <summary>書き手が自分の行を書く組を流す（1 行だけを書く）</summary>
    private async Task<TriggerGridRun> RunOwnAsync<TEntity, TKey>(
        TriggerGridCase gridCase,
        IRemoteRepository<TEntity, TKey> repository,
        TEntity row,
        Action<TEntity, string> change
    )
        where TEntity : EntityBase, new()
    {
        var options = new SaveOptions { InsertWhenUpdateMissing = gridCase.Upsert };
        change(row, "first");
        var first = await OutcomeAsync(async () =>
        {
            switch (gridCase.Entry, gridCase.Statement)
            {
                case (TriggerGridEntry.Bulk, _):
                    return $"{await ((IRepository<TEntity, TKey>)repository).BulkInsertAsync([row], _cancellationToken)}";
                case (TriggerGridEntry.Direct, SaveOperation.Insert):
                    await repository.InsertAsync(row, _cancellationToken);
                    return "inserted";
                case (TriggerGridEntry.Direct, _):
                    return $"{await repository.UpdateAsync(row, cancellationToken: _cancellationToken)}";
                case (_, SaveOperation.Insert):
                    row.MarkAdded();
                    break;
                default:
                    row.MarkUpdated();
                    break;
            }

            return $"{(await repository.SaveAsync(row, options, _cancellationToken)).Count}";
        });
        var (state, stored) = (row.RowState.ToString(), await StoredAsync());

        // 一括挿入は版を手元へ返さないので、続けて直せない
        if (gridCase.Entry == TriggerGridEntry.Bulk || IsRefused(first))
        {
            return new(first, state, stored, null, null);
        }

        await StopWriterAsync();
        change(row, "again");
        var second = await OutcomeAsync(async () =>
        {
            if (gridCase.Entry == TriggerGridEntry.Direct)
            {
                return $"{await repository.UpdateAsync(row, cancellationToken: _cancellationToken)}";
            }

            row.MarkUpdated();
            return $"{(await repository.SaveAsync(row, options, _cancellationToken)).Count}";
        });
        return new(first, state, stored, second, await StoredAsync());
    }

    /// <summary>書き手がほかの行を書く組を流す（親とメモのグラフ）</summary>
    private async Task<TriggerGridRun> RunGraphAsync(TriggerGridCase gridCase)
    {
        var gadgets = _client.GetRequiredService<IGadgetRemoteRepository>();
        var root = await GadgetAsync(1);
        var note =
            gridCase.Statement == SaveOperation.Insert ? NewNote(Target) : await NoteAsync(Target);
        List<GadgetNoteEntity> notes = [note];

        switch (gridCase.Statement)
        {
            case SaveOperation.Insert:
                note.MarkAdded();
                break;
            case SaveOperation.Update:
                note.Note = NoteValue.Create("first");
                note.MarkUpdated();
                break;
            default:
                note.MarkRemoved();
                break;
        }

        switch (gridCase.Target)
        {
            case TriggerGridTarget.ParentUpdated:
                root.Name = NameValue.Create("first");
                root.MarkUpdated();
                break;
            case TriggerGridTarget.ParentRemoved:
                root.MarkRemoved();
                break;
            default:
                var sibling = await NoteAsync(Sibling);
                notes.Add(sibling);

                if (gridCase.Target == TriggerGridTarget.SiblingUpdated)
                {
                    sibling.Note = NoteValue.Create("first");
                    sibling.MarkUpdated();
                }
                else
                {
                    sibling.MarkRemoved();
                }

                break;
        }

        foreach (var row in notes)
        {
            root.GadgetNotes.Add(row);
        }

        var live = notes.Where(row => row.RowState != RowState.Removed).ToList();
        var isRootEdited = root.RowState == RowState.Updated;
        var first = await SaveAsync();
        var (state, stored) = (note.RowState.ToString(), await StoredAsync());

        if (IsRefused(first) || (live.Count == 0 && !isRootEdited))
        {
            return new(first, state, stored, null, null);
        }

        await StopWriterAsync();

        if (isRootEdited)
        {
            root.Name = NameValue.Create("again");
            root.MarkUpdated();
        }

        foreach (var row in live)
        {
            row.Note = NoteValue.Create("again");
            row.MarkUpdated();
        }

        return new(first, state, stored, await SaveAsync(), await StoredAsync());

        Task<string> SaveAsync() =>
            OutcomeAsync(async () =>
                $"{(await gadgets.SaveAsync(root, cancellationToken: _cancellationToken)).Count}"
            );
    }

    /// <summary>行を入れ直し、外のトランザクションの中で書いて、外を閉じた後に同じ書き込みをもう一度流す</summary>
    public async Task<OuterTransactionRun> RunOuterAsync(
        OuterOperation operation,
        OuterTransaction outer
    )
    {
        await _fixture.ExecuteAsync(
            ClearSql
                + "INSERT INTO gadgets (gadget_id, name) VALUES (1, N'stored'), (2, N'stored'); "
                + "INSERT INTO gadget_notes (note_id, gadget_id, note) VALUES (10, 1, N'stored'); "
                + "INSERT INTO kits (kit_id, code, name) VALUES (1, N'first', N'k'); "
                + $"INSERT INTO kit_parts (part_id, kit_code) VALUES ({Target}, NULL)",
            _cancellationToken
        );
        var write = await WriteOfAsync(operation);
        var first = await OuterScope.RunAsync(outer, () => OutcomeAsync(write), _cancellationToken);
        var stored = await StoredAsync();
        return new(first, stored, await OutcomeAsync(write), await StoredAsync());
    }

    /// <summary>書き込みの手（同じエンティティのまま何度でも呼べる。印は最初に 1 度だけ付ける）</summary>
    private async Task<Func<Task<string>>> WriteOfAsync(OuterOperation operation)
    {
        var gadgets = _client.GetRequiredService<IGadgetRemoteRepository>();

        if (operation is OuterOperation.Add or OuterOperation.AddThenUpdate)
        {
            var addedName = NameValue.Create("first");
            var addedText = NoteValue.Create("first");
            var added = new GadgetEntity { GadgetId = GadgetIdValue.Create(3), Name = addedName };
            var addedNote = new GadgetNoteEntity
            {
                NoteId = NoteIdValue.Create(30),
                GadgetId = GadgetIdValue.Create(3),
                Note = addedText,
            };
            added.MarkAdded();
            addedNote.MarkAdded();
            added.GadgetNotes.Add(addedNote);

            if (operation == OuterOperation.Add)
            {
                return () => Save(added);
            }

            return async () =>
            {
                // もう一度流すときは、巻き戻った行（新しい行の印）か、確定した行（印なし）から始まる
                added.Name = addedName;
                addedNote.Note = addedText;
                var saved = await Save(added);
                added.Name = NameValue.Create("again");
                addedNote.Note = NoteValue.Create("again");
                added.MarkUpdated();
                addedNote.MarkUpdated();
                return $"{saved} {await Save(added)}";
            };
        }

        var root = await GadgetAsync(1);
        var other = await GadgetAsync(2);
        var note = await NoteAsync(Target);
        root.GadgetNotes.Add(note);
        var unsaved = new GadgetEntity
        {
            GadgetId = GadgetIdValue.Create(3),
            Name = NameValue.Create("first"),
        };

        switch (operation)
        {
            case OuterOperation.Update:
                root.Name = NameValue.Create("first");
                note.Note = NoteValue.Create("first");
                root.MarkUpdated();
                note.MarkUpdated();
                return () => Save(root);
            case OuterOperation.RemoveChild:
                note.MarkRemoved();
                return () => Save(root);
            case OuterOperation.RemoveRoot:
                note.MarkRemoved();
                root.MarkRemoved();
                return () => Save(root);
            case OuterOperation.SaveMany:
                root.Name = NameValue.Create("first");
                other.Name = NameValue.Create("first");
                root.MarkUpdated();
                other.MarkUpdated();
                return () => Save(root, other);
            case OuterOperation.UpdateAndRemoveChild:
                root.Name = NameValue.Create("first");
                root.MarkUpdated();
                note.MarkRemoved();
                return () => Save(root);
            case OuterOperation.DirectInsert:
                return async () =>
                {
                    await gadgets.InsertAsync(unsaved, _cancellationToken);
                    return "inserted";
                };
            case OuterOperation.BulkInsert:
                return async () =>
                    $"{await ((IRepository<GadgetEntity, GadgetIdValue>)gadgets).BulkInsertAsync([unsaved], _cancellationToken)}";
            case OuterOperation.DirectDelete:
                return async () =>
                    $"{await _client.GetRequiredService<IGadgetNoteRemoteRepository>().DeleteAsync(note.NoteId, _cancellationToken)}";
            case OuterOperation.UnversionedUpdate:
                var parts = _client.GetRequiredService<IKitPartRemoteRepository>();
                var part = (
                    await parts.GetByIdAsync(PartIdValue.Create(Target), _cancellationToken)
                )!;
                part.KitCode = CodeValue.Create("first");
                return async () =>
                    $"{await parts.UpdateAsync(part, cancellationToken: _cancellationToken)}";
            case OuterOperation.DirectUpdate:
                root.Name = NameValue.Create("first");
                return async () =>
                    $"{await gadgets.UpdateAsync(root, cancellationToken: _cancellationToken)}";
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }

        async Task<string> Save(params GadgetEntity[] roots) =>
            $"{(await gadgets.SaveAsync(roots, cancellationToken: _cancellationToken)).Count}";
    }

    private const string ClearSql =
        $"DROP TRIGGER IF EXISTS {TriggerName}; "
        + "DELETE FROM gadget_notes; DELETE FROM gadgets; DELETE FROM kit_parts; DELETE FROM kits; ";

    private async Task SeedAsync(TriggerGridCase gridCase)
    {
        _hook?.Disarm();
        var sql =
            ClearSql
            + "INSERT INTO gadgets (gadget_id, name) VALUES (1, N'stored'); "
            + "INSERT INTO kits (kit_id, code, name) VALUES (1, N'first', N'k'), (2, N'again', N'k'), (3, N'written', N'k'); ";

        if (gridCase.Statement != SaveOperation.Insert)
        {
            sql += gridCase.Versioned
                ? $"INSERT INTO gadget_notes (note_id, gadget_id, note) VALUES ({Target}, 1, N'stored'); "
                : $"INSERT INTO kit_parts (part_id, kit_code) VALUES ({Target}, NULL); ";
        }

        if (gridCase.Target is TriggerGridTarget.SiblingUpdated or TriggerGridTarget.SiblingRemoved)
        {
            sql +=
                $"INSERT INTO gadget_notes (note_id, gadget_id, note) VALUES ({Sibling}, 1, N'stored'); ";
        }

        await _fixture.ExecuteAsync(sql, _cancellationToken);
    }

    /// <summary>書き手の文（きっかけの行 10 に当たった保存の途中で、1 度だけ流れる）</summary>
    /// <remarks>ほかの行を書く形は値を変えない（変わるのは行バージョンだけ）ので、DB の行は書き手の無い保存と同じになる。</remarks>
    private static string WriterSql(TriggerGridCase gridCase) =>
        (gridCase.Target, gridCase.Versioned) switch
        {
            (TriggerGridTarget.OwnRewrite, true) =>
                $"UPDATE gadget_notes SET note = N'written' WHERE note_id = {Target}",
            (TriggerGridTarget.OwnRewrite, false) =>
                $"UPDATE kit_parts SET kit_code = N'written' WHERE part_id = {Target}",
            (TriggerGridTarget.OwnDelete, true) =>
                $"DELETE FROM gadget_notes WHERE note_id = {Target}",
            (TriggerGridTarget.OwnDelete, false) =>
                $"DELETE FROM kit_parts WHERE part_id = {Target}",
            (TriggerGridTarget.ParentUpdated or TriggerGridTarget.ParentRemoved, _) =>
                "UPDATE gadgets SET name = name WHERE gadget_id = 1",
            _ => $"UPDATE gadget_notes SET note = note WHERE note_id = {Sibling}",
        };

    private async Task StartWriterAsync(TriggerGridCase gridCase)
    {
        if (gridCase.Writer == TriggerGridWriter.AfterHook)
        {
            _hook!.Arm(WriterSql(gridCase), gridCase.Statement);
            return;
        }

        var (table, key) = gridCase.Versioned
            ? ("gadget_notes", "note_id")
            : ("kit_parts", "part_id");
        var rows = gridCase.Statement == SaveOperation.Delete ? "deleted" : "inserted";
        await _fixture.ExecuteAsync(
            $"CREATE TRIGGER {TriggerName} ON {table} AFTER {gridCase.Statement.ToString().ToUpperInvariant()} AS BEGIN SET NOCOUNT ON; "
                + $"IF EXISTS (SELECT 1 FROM {rows} WHERE {key} = {Target}) {WriterSql(gridCase)}; END",
            _cancellationToken
        );
    }

    private async Task StopWriterAsync()
    {
        _hook?.Disarm();
        await _fixture.ExecuteAsync($"DROP TRIGGER IF EXISTS {TriggerName}", _cancellationToken);
    }

    /// <summary>DB の行（行バージョンは比べない）</summary>
    private async Task<string> StoredAsync()
    {
        await using var connection = await _fixture.OpenConnectionAsync(_cancellationToken);
        await using var command = new SqlCommand(
            "SELECT STRING_AGG(x, N' ') WITHIN GROUP (ORDER BY x) FROM ("
                + "SELECT CONCAT(N'g', gadget_id, N'=', name) AS x FROM gadgets "
                + "UNION ALL SELECT CONCAT(N'n', note_id, N'@', gadget_id, N'=', note) FROM gadget_notes "
                + "UNION ALL SELECT CONCAT(N'p', part_id, N'=', kit_code) FROM kit_parts) d",
            connection
        );
        return await command.ExecuteScalarAsync(_cancellationToken) as string ?? "";
    }

    /// <summary>断られた答えか</summary>
    private static bool IsRefused(string outcome) =>
        outcome.StartsWith("throws ", StringComparison.Ordinal);

    /// <summary>書き込みの答え（断られたら例外の型と、競合の理由）</summary>
    private static async Task<string> OutcomeAsync(Func<Task<string>> write)
    {
        try
        {
            return await write();
        }
        catch (SaveConflictException conflict)
        {
            return $"throws {nameof(SaveConflictException)} {conflict.Reason}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"throws {ex.GetType().Name}: {ex.Message.Split('\n')[0].Trim()}";
        }
    }

    private async Task<GadgetEntity> GadgetAsync(int id) =>
        (
            await _client
                .GetRequiredService<IGadgetRemoteRepository>()
                .GetByIdAsync(GadgetIdValue.Create(id), _cancellationToken)
        )!;

    private async Task<GadgetNoteEntity> NoteAsync(int id) =>
        (
            await _client
                .GetRequiredService<IGadgetNoteRemoteRepository>()
                .GetByIdAsync(NoteIdValue.Create(id), _cancellationToken)
        )!;

    private static GadgetNoteEntity NewNote(int id) =>
        new()
        {
            NoteId = NoteIdValue.Create(id),
            GadgetId = GadgetIdValue.Create(1),
            Note = NoteValue.Create("first"),
        };

    /// <summary>きっかけの行の After で、保存と同じトランザクションの文を流すフック（文が無ければ何もしない）</summary>
    private sealed class WriterHook : ISaveHook<GadgetNoteEntity>, ISaveHook<KitPartEntity>
    {
        private string? _sql;
        private SaveOperation _statement;

        public void Arm(string sql, SaveOperation statement) =>
            (_sql, _statement) = (sql, statement);

        public void Disarm() => _sql = null;

        Task ISaveHook<GadgetNoteEntity>.AfterSaveAsync(
            GadgetNoteEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken
        ) => WriteAsync(entity.NoteId.Value, operation, context, cancellationToken);

        Task ISaveHook<KitPartEntity>.AfterSaveAsync(
            KitPartEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken
        ) => WriteAsync(entity.PartId.Value, operation, context, cancellationToken);

        private Task WriteAsync(
            int key,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken
        ) =>
            _sql is { } sql && key == Target && operation == _statement
                ? context.ExecuteSqlAsync(sql, cancellationToken: cancellationToken)
                : Task.CompletedTask;
    }
}
