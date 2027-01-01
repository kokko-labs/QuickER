using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>After フックが書いた行の値を直した保存の後の版（SQL Server の系統）</summary>
/// <remarks>
/// <para>
/// 直した列は、保存がコミットの前にもう 1 度書く。その書き込みが版をもう 1 つ進めるので、手元の行の版が保存先とそろわなければ、
/// 同じ行の次の保存が自分の書き込みを競合とみなす。EF Core 版が保存の返した版を持つ場所は書き方で 2 つに分かれ
/// （<c>SaveChanges</c> が書いた行は今の値、自分で書いた更新の行は元の値）、取り違えると片方の表だけが赤になる。
/// </para>
/// <para>
/// フックが自分の SQL でも同じ行を書いた形は、保存が返した版のまま残り、次の保存が競合を知らせる（保存が書いていない変更を隠さない）。
/// </para>
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>After フックが行の値を直すケース</summary>
    /// <param name="Table"><c>gadgets</c>（SaveChanges が名前を書く）か <c>tags</c>（EF Core 版が代替キーを自分で書く）</param>
    /// <param name="Inserts">1 度目の保存が挿入か（でなければ更新）</param>
    /// <param name="WritesSql">フックが、直す前に自分の SQL でも同じ列を書くか</param>
    /// <param name="FromEarlierRow">同じ保存が先に書く行 2 の After が直すか（でなければ、直す行 1 の After）</param>
    private sealed record HookEditCase(
        string Table,
        bool Inserts,
        bool WritesSql,
        bool FromEarlierRow
    )
    {
        public string Name =>
            $"hook-edit-sqlserver-{Table}-{(Inserts ? "insert" : "update")}{(WritesSql ? "-after-own-sql" : "")}{(FromEarlierRow ? "-from-earlier-row" : "")}";

        public static IReadOnlyList<HookEditCase> All { get; } =
        [
            .. from table in new[] { "gadgets", "tags" }
            from inserts in new[] { true, false }
            from writesSql in new[] { false, true }
            from fromEarlierRow in new[] { false, true }
            select new HookEditCase(table, inserts, writesSql, fromEarlierRow),
        ];

        public static HookEditCase? Find(string name) =>
            All.FirstOrDefault(hookEditCase => hookEditCase.Name == name);
    }

    /// <summary>基準の行</summary>
    private static string[] HookEditExpectedLines(HookEditCase hookEditCase)
    {
        var saved = $"rows={(hookEditCase.FromEarlierRow ? 2 : 1)} edited";
        return hookEditCase.WritesSql
            ? [$"{saved} stored-version=False", ConflictLine, "stored edited"]
            : [$"{saved} stored-version=True", "rows=1", "stored again"];
    }

    /// <summary>保存が書いていない変更を見つけた競合の行</summary>
    private const string ConflictLine = "throws SaveConflictException reason=Modified";

    /// <summary>行 1 をフックの下で保存し、手元の版を保存先と比べてから、フックを止めて同じ実体をもう 1 度保存する</summary>
    private async Task<IReadOnlyList<string>> HookEditAsync(
        bool efCore,
        HookEditCase hookEditCase,
        RemoteServer? remote = null
    )
    {
        if (remote is not null)
        {
            await _fixture.ResetSchemaAsync(Ct);
            await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        }

        var hook = new EditOnAfter(hookEditCase.WritesSql, hookEditCase.FromEarlierRow);
        await using var host = remote is { } server
            ? await CompanionHost.RemoteAsync(server, _fixture.ConnectionString, [hook])
            : new CompanionHost(Build(efCore, withHooks: false, hooks: [hook]), null);

        return hookEditCase.Table == "gadgets"
            ? await HookEditRowAsync(
                hook,
                hookEditCase.Inserts,
                host.Client.GetRequiredService<IGadgetRemoteRepository>(),
                GadgetIdValue.Create(1),
                NewGadget(1, "first"),
                hookEditCase.FromEarlierRow ? NewGadget(2, "earlier") : null,
                gadget => gadget.Name.Value,
                (gadget, text) => gadget.Name = NameValue.Create(text),
                gadget => gadget.RowVer?.Value
            )
            : await HookEditRowAsync(
                hook,
                hookEditCase.Inserts,
                host.Client.GetRequiredService<ITagRemoteRepository>(),
                TagIdValue.Create(1),
                new TagEntity { TagId = TagIdValue.Create(1), Code = CodeValue.Create("first") },
                hookEditCase.FromEarlierRow
                    ? new TagEntity
                    {
                        TagId = TagIdValue.Create(2),
                        Code = CodeValue.Create("earlier"),
                    }
                    : null,
                tag => tag.Code.Value,
                (tag, text) => tag.Code = CodeValue.Create(text),
                tag => tag.RowVer?.Value
            );
    }

    private static async Task<IReadOnlyList<string>> HookEditRowAsync<TEntity, TKey>(
        EditOnAfter hook,
        bool inserts,
        IRemoteRepository<TEntity, TKey> repository,
        TKey key,
        TEntity row,
        TEntity? earlier,
        Func<TEntity, string> text,
        Action<TEntity, string> setText,
        Func<TEntity, byte[]?> version
    )
        where TEntity : EntityBase, new()
    {
        if (inserts)
        {
            row.MarkAdded();
        }
        else
        {
            await repository.InsertAsync(row, Ct);
            row = (await repository.GetByIdAsync(key, Ct))!;
            setText(row, "changed");
            row.MarkUpdated();
        }

        earlier?.MarkAdded();
        hook.IsArmed = true;
        var outcome = await OutcomeAsync(() =>
            earlier is null
                ? repository.SaveAsync(row, cancellationToken: Ct)
                : repository.SaveAsync([earlier, row], cancellationToken: Ct)
        );
        hook.IsArmed = false;
        var stored = (await repository.GetByIdAsync(key, Ct))!;
        List<string> lines =
        [
            $"{outcome} {text(row)} stored-version={version(stored)!.SequenceEqual(version(row) ?? [])}",
        ];

        setText(row, "again");
        row.MarkUpdated();
        lines.Add(await OutcomeAsync(() => repository.SaveAsync(row, cancellationToken: Ct)));
        lines.Add($"stored {text((await repository.GetByIdAsync(key, Ct))!)}");

        return lines;
    }

    /// <summary>行を書いた後に、行 1 の値を直して更新の印を付けるフック（自分の SQL でも書く形は、先に SQL を流す）</summary>
    /// <param name="writesSql">直す前に自分の SQL でも同じ列を書くか</param>
    /// <param name="fromEarlierRow">行 2 の After で直すか（でなければ行 1 の After）</param>
    private sealed class EditOnAfter(bool writesSql, bool fromEarlierRow)
        : ISaveHook<GadgetEntity>,
            ISaveHook<TagEntity>
    {
        /// <summary>直す行の直し方（リモートのサーバーでは組み立て直した実体なので、Before で控える）</summary>
        private Action? _edit;

        /// <summary>働くか（準備の挿入と 2 度目の保存では止める）</summary>
        public bool IsArmed { get; set; }

        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) =>
            NoteAsync(
                entity.GadgetId.Value,
                () => entity.Name = NameValue.Create("edited"),
                entity
            );

        public Task<SaveHookDecision> BeforeSaveAsync(
            TagEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => NoteAsync(entity.TagId.Value, () => entity.Code = CodeValue.Create("edited"), entity);

        public Task AfterSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) =>
            EditAsync(
                context,
                "UPDATE gadgets SET name = N'sql' WHERE gadget_id = 1",
                entity.GadgetId.Value,
                cancellationToken
            );

        public Task AfterSaveAsync(
            TagEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) =>
            EditAsync(
                context,
                "UPDATE tags SET code = N'sql' WHERE tag_id = 1",
                entity.TagId.Value,
                cancellationToken
            );

        private Task<SaveHookDecision> NoteAsync(int key, Action edit, EntityBase entity)
        {
            if (key == 1)
            {
                _edit = () =>
                {
                    edit();
                    entity.MarkUpdated();
                };
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        private async Task EditAsync(
            ISaveHookContext context,
            string sql,
            int key,
            CancellationToken cancellationToken
        )
        {
            if (!IsArmed || key != (fromEarlierRow ? 2 : 1))
            {
                return;
            }

            if (writesSql)
            {
                await context.ExecuteSqlAsync(sql, null, cancellationToken);
            }

            _edit!();
        }
    }
}
