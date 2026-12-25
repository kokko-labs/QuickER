using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedSqlServerBinaryFixture;
using QuickER.Tests.TestSupport;
using Xunit;
using Conc = QuickER.Tests.GeneratedConcurrencyFixture;
using SsBin = QuickER.Tests.GeneratedSqlServerBinaryFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// After フックが context で書く無制限バイナリ列の、書いた後の版と失敗した書き込みを、実 SQL Server（SqlServerBinaryFixture＝rowversion 列を持つ）で
/// 検証する
/// </summary>
/// <remarks>
/// SQL Server の書き込みは Stream を UPDATE のパラメータへ流す 1 文なので、失敗した書き込みは文ごと何も変えない。
/// フックが書いた行の版は、保存がコミットの前に読み直す。
/// </remarks>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.SaveHook, RuntimeTarget.AdoSqlServer)]
public sealed class SaveHookAdoSqlServerBinaryWriteRuntimeTests(SqlServerContainerFixture fixture)
    : IAsyncLifetime
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly SqlServerContainerFixture _fixture = fixture;
    private ServiceProvider? _provider;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.UnavailableReason);

        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(SsBin.SqlServerBinaryFixtureDefinition.Build(), Ct);
    }

    public ValueTask DisposeAsync()
    {
        _provider?.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<SsBin.IDocumentRepository> SeededAsync(object hook)
    {
        _provider = new ServiceCollection()
            .AddGeneratedSqlServerRepositories(_fixture.ConnectionString)
            .AddSaveHook(hook)
            .BuildServiceProvider();
        var documents = _provider.GetRequiredService<SsBin.IDocumentRepository>();
        await documents.InsertAsync(
            new SsBin.DocumentEntity
            {
                DocumentId = 1,
                Title = "a",
                Thumb = [1],
                Payload = [1, 2],
            },
            Ct
        );
        return documents;
    }

    /// <summary>
    /// After フックの形ごとに、保存の後の各行の版が DB の版か・次の更新が通るか競合か・最後の DB の値を検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 行の名前は「表-キーの型-フックの形」。保存は blob を書いた行の版だけを読み直す。整数のキー（<c>documents</c>・<c>gadgets</c>）は
    /// 行で絞り、文字列（GuidKey の <c>folios</c>）・<c>byte[]</c>（<c>binary(4)</c> の <c>seals</c>）のキーは、SQL Server の照合順序・末尾の空白・
    /// 0x00 の詰めで序数の照合が書いた行を取りこぼすので、その型の書いた行を全部読み直す（偽の競合を出さない向きに倒す）。
    /// </para>
    /// <para>
    /// 生 SQL で自分の行を変えた行は、読み直さなければ次の保存が <c>SaveConflictException(Modified)</c> になる。読み直しが生 SQL の変更を
    /// 隠す制限は 2 つ：同じ行に blob と生 SQL を書いたとき（<c>gadgets-int-same-row-blob-and-sql</c>）と、文字列・<c>byte[]</c> のキーの同じ型の
    /// 別の行に blob を書いたとき（<c>folios-string-other-row-sql</c>・<c>seals-binary-other-row-sql</c>）。どちらも次の更新が通り、生 SQL の値を
    /// 上書きする今の振る舞いを固定する。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[SaveHook/版] After フックが blob を書いた行だけ版を読み直し、生 SQL で変えたほかの行は次の保存が競合になる"
    )]
    [InlineData("documents-int-same-row-blob")]
    [InlineData("gadgets-int-same-row-blob")]
    [InlineData("gadgets-int-other-row-sql")]
    [InlineData("gadgets-int-other-type-sql")]
    [InlineData("gadgets-int-same-row-blob-and-sql")]
    [InlineData("gadgets-int-same-row-nothing")]
    [InlineData("gadgets-int-same-row-edit")]
    [InlineData("gadgets-int-same-row-blob-and-edit")]
    [InlineData("gadgets-int-same-row-sql-and-edit")]
    [InlineData("gadgets-int-same-row-blob-sql-and-edit")]
    [InlineData("folios-string-same-row-edit")]
    [InlineData("seals-binary-same-row-blob-and-edit")]
    [InlineData("folios-string-same-row-blob")]
    [InlineData("folios-string-other-row-sql")]
    [InlineData("seals-binary-same-row-blob")]
    [InlineData("seals-binary-other-row-sql")]
    public async Task HookWrites_RereadOnlyRowsWithWrittenBlob(string shape)
    {
        var lines = shape switch
        {
            "documents-int-same-row-blob" => await DocumentsSameRowBlobAsync(),
            "gadgets-int-same-row-blob" => await RunConcurrencyAsync(
                Gadgets,
                new() { [1] = HookAct.Blob },
                saveBoth: false
            ),
            "gadgets-int-other-row-sql" => await RunConcurrencyAsync(
                Gadgets,
                new() { [1] = HookAct.Sql, [2] = HookAct.Blob },
                saveBoth: true
            ),
            "gadgets-int-other-type-sql" => await GadgetsOtherTypeSqlAsync(),
            "gadgets-int-same-row-blob-and-sql" => await RunConcurrencyAsync(
                Gadgets,
                new() { [1] = HookAct.Blob | HookAct.Sql },
                saveBoth: false
            ),
            "gadgets-int-same-row-nothing" => await RunEditAsync(Gadgets, HookAct.None),
            "gadgets-int-same-row-edit" => await RunEditAsync(Gadgets, HookAct.Edit),
            "gadgets-int-same-row-blob-and-edit" => await RunEditAsync(
                Gadgets,
                HookAct.Blob | HookAct.Edit
            ),
            "gadgets-int-same-row-sql-and-edit" => await RunEditAsync(
                Gadgets,
                HookAct.Sql | HookAct.Edit
            ),
            "gadgets-int-same-row-blob-sql-and-edit" => await RunEditAsync(
                Gadgets,
                HookAct.Blob | HookAct.Sql | HookAct.Edit
            ),
            "folios-string-same-row-edit" => await RunEditAsync(Folios, HookAct.Edit),
            "seals-binary-same-row-blob-and-edit" => await RunEditAsync(
                Seals,
                HookAct.Blob | HookAct.Edit
            ),
            "folios-string-same-row-blob" => await RunConcurrencyAsync(
                Folios,
                new() { [1] = HookAct.Blob },
                saveBoth: false
            ),
            "folios-string-other-row-sql" => await RunConcurrencyAsync(
                Folios,
                new() { [1] = HookAct.Sql, [2] = HookAct.Blob },
                saveBoth: true
            ),
            "seals-binary-same-row-blob" => await RunConcurrencyAsync(
                Seals,
                new() { [1] = HookAct.Blob },
                saveBoth: false
            ),
            "seals-binary-other-row-sql" => await RunConcurrencyAsync(
                Seals,
                new() { [1] = HookAct.Sql, [2] = HookAct.Blob },
                saveBoth: true
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
        };

        lines.Should().Equal(ExpectedRereadLines(shape));
    }

    /// <summary>フックの形の行の期待（行ごとの版と次の更新、続けて最後の DB の値）</summary>
    private static string[] ExpectedRereadLines(string shape) =>
        shape switch
        {
            "documents-int-same-row-blob" =>
            [
                "documents/1 stored-version=True update=updated=True",
                "documents/1 text=c1",
            ],
            "gadgets-int-same-row-blob" or "gadgets-int-same-row-blob-and-sql" =>
            [
                "gadgets/1 stored-version=True update=updated=True",
                // 同じ行の生 SQL の値（hooked）は読み直しに隠れ、次の更新が上書きする（制限）
                "gadgets/1 text=c1",
            ],
            // After が何も直さない保存は、書いた行へ文を足さない
            "gadgets-int-same-row-nothing" =>
            [
                "gadgets/1 updates=1 saved-text=b1",
                "gadgets/1 stored-version=True update=updated=True",
                "gadgets/1 text=c1",
            ],
            // blob を書いて手元の行の blob の列も直した形は、blob の列を書き直しに含めない
            "gadgets-int-same-row-edit" or "gadgets-int-same-row-blob-and-edit" =>
            [
                "gadgets/1 updates=2 saved-text=edited",
                "gadgets/1 stored-version=True update=updated=True",
                "gadgets/1 text=c1",
            ],
            // 生 SQL が版を進めた行は、書き直した後も保存が返した版のまま（次の保存が競合を知らせる）
            "gadgets-int-same-row-sql-and-edit" =>
            [
                "gadgets/1 updates=3 saved-text=edited",
                "gadgets/1 stored-version=False update=throws SaveConflictException(Modified)",
                "gadgets/1 text=edited",
            ],
            // 同じ行に blob も書くと、版の読み直しが生 SQL の変更を隠す（制限は、行を直さない形と同じ）
            "gadgets-int-same-row-blob-sql-and-edit" =>
            [
                "gadgets/1 updates=3 saved-text=edited",
                "gadgets/1 stored-version=True update=updated=True",
                "gadgets/1 text=c1",
            ],
            "folios-string-same-row-edit" =>
            [
                "folios/1 updates=2 saved-text=edited",
                "folios/1 stored-version=True update=updated=True",
                "folios/1 text=c1",
            ],
            "seals-binary-same-row-blob-and-edit" =>
            [
                "seals/1 updates=2 saved-text=edited",
                "seals/1 stored-version=True update=updated=True",
                "seals/1 text=c1",
            ],
            "gadgets-int-other-row-sql" =>
            [
                "gadgets/1 stored-version=False update=throws SaveConflictException(Modified)",
                "gadgets/2 stored-version=True update=updated=True",
                "gadgets/1 text=hooked",
                "gadgets/2 text=c2",
            ],
            "gadgets-int-other-type-sql" =>
            [
                "gadgets/1 stored-version=True update=updated=True",
                "gadget_notes/10 stored-version=False update=throws SaveConflictException(Modified)",
                "gadgets/1 text=c1",
                "gadget_notes/10 text=hooked",
            ],
            "folios-string-same-row-blob" =>
            [
                "folios/1 stored-version=True update=updated=True",
                "folios/1 text=c1",
            ],
            // 文字列のキーは型単位で読み直すので、生 SQL の値は隠れて次の更新が上書きする（制限）
            "folios-string-other-row-sql" =>
            [
                "folios/1 stored-version=True update=updated=True",
                "folios/2 stored-version=True update=updated=True",
                "folios/1 text=c1",
                "folios/2 text=c2",
            ],
            "seals-binary-same-row-blob" =>
            [
                "seals/1 stored-version=True update=updated=True",
                "seals/1 text=c1",
            ],
            // byte[] のキーも型単位で読み直す（制限）
            "seals-binary-other-row-sql" =>
            [
                "seals/1 stored-version=True update=updated=True",
                "seals/2 stored-version=True update=updated=True",
                "seals/1 text=c1",
                "seals/2 text=c2",
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
        };

    /// <summary>SqlServerBinaryFixture の <c>documents</c> の 1 行に、After フックが同じ行の blob を書く保存を流す</summary>
    private async Task<List<string>> DocumentsSameRowBlobAsync()
    {
        var documents = await SeededAsync(new WritingHook());
        var document = (await documents.GetByIdAsync(1, Ct))!;

        document.Title = "b";
        document.MarkUpdated();
        await documents.SaveAsync(document, cancellationToken: Ct);

        var stored = (await documents.GetByIdAsync(1, Ct))!;
        var lines = new List<string>
        {
            $"documents/1 stored-version={document.RowVer!.SequenceEqual(stored.RowVer!)} "
                + $"update={await UpdateOutcomeAsync(async () =>
                {
                    document.Title = "c1";
                    return await documents.UpdateAsync(document, cancellationToken: Ct);
                })}",
        };
        lines.Add($"documents/1 text={(await documents.GetByIdAsync(1, Ct))!.Title}");
        return lines;
    }

    /// <summary>
    /// ConcurrencyFixture の 1 つの表の行 1・2 を入れ、行 1（<paramref name="saveBoth"/> なら行 1・2）を読んで更新する保存を、
    /// <paramref name="acts"/> の振る舞いのフックの下で流す
    /// </summary>
    private async Task<List<string>> RunConcurrencyAsync<TEntity, TKey>(
        RereadTable<TEntity, TKey> table,
        Dictionary<int, HookAct> acts,
        bool saveBoth
    )
        where TEntity : Conc.EntityBaseCore, new()
    {
        await ResetToConcurrencyAsync();
        _provider = ConcurrencyProvider(table.HookWith(acts));
        var repository = table.Repository(_provider);
        await repository.InsertAsync(table.New(1), Ct);
        await repository.InsertAsync(table.New(2), Ct);

        int[] saved = saveBoth ? [1, 2] : [1];
        var entities = new List<TEntity>();

        foreach (var index in saved)
        {
            var entity = (await repository.GetByIdAsync(table.Key(index), Ct))!;
            table.SetText(entity, $"b{index}");
            entity.MarkUpdated();
            entities.Add(entity);
        }

        await repository.SaveAsync(entities, cancellationToken: Ct);

        var lines = new List<string>();

        for (var i = 0; i < saved.Length; i++)
        {
            lines.Add(await NextUpdateLineAsync(table, repository, entities[i], saved[i]));
        }

        foreach (var index in saved)
        {
            lines.Add(
                $"{table.Name}/{index} text={table.Text((await repository.GetByIdAsync(table.Key(index), Ct))!)}"
            );
        }

        return lines;
    }

    /// <summary>
    /// 行 1 を更新する保存を、After が行 1 に <paramref name="act"/> をするフックの下で流し、行の表への UPDATE の数と保存の直後の値、
    /// 続けて同じインスタンスで更新した結果を並べる
    /// </summary>
    /// <remarks>
    /// UPDATE の数は表の値の列（<c>SET</c> の先）を書く文だけを数える（blob の書き込みは入れない）。フックが手元の行に持たせた blob は、
    /// 保存の後に外す（除外する列に値を持つ更新は、版を比べる前に断られる）。
    /// </remarks>
    private async Task<List<string>> RunEditAsync<TEntity, TKey>(
        RereadTable<TEntity, TKey> table,
        HookAct act
    )
        where TEntity : Conc.EntityBaseCore, new()
    {
        await ResetToConcurrencyAsync();
        _provider = ConcurrencyProvider(table.HookWith(new() { [1] = act }));
        var repository = table.Repository(_provider);
        await repository.InsertAsync(table.New(1), Ct);
        var entity = (await repository.GetByIdAsync(table.Key(1), Ct))!;
        table.SetText(entity, "b1");
        entity.MarkUpdated();
        int updates;

        using (var observer = new SqlCommandObserver(table.Name))
        {
            await repository.SaveAsync(entity, cancellationToken: Ct);
            updates = observer.Commands.Count(text =>
                System.Text.RegularExpressions.Regex.IsMatch(
                    text,
                    $@"UPDATE \[?{table.Name}\]? SET \[?{table.TextColumn}\]? ="
                )
            );
        }

        table.SetBlob?.Invoke(entity, false);
        var saved = table.Text((await repository.GetByIdAsync(table.Key(1), Ct))!);

        return
        [
            $"{table.Name}/1 updates={updates} saved-text={saved}",
            await NextUpdateLineAsync(table, repository, entity, 1),
            $"{table.Name}/1 text={table.Text((await repository.GetByIdAsync(table.Key(1), Ct))!)}",
        ];
    }

    /// <summary>
    /// <c>gadgets</c> の行 1 と子 <c>gadget_notes</c> の行 10 を 1 回のグラフ保存で更新し、フックが gadget に blob を・note に生 SQL を書く
    /// </summary>
    private async Task<List<string>> GadgetsOtherTypeSqlAsync()
    {
        await ResetToConcurrencyAsync();
        _provider = ConcurrencyProvider(
            Gadgets.HookWith(new() { [1] = HookAct.Blob }),
            GadgetNotes.HookWith(new() { [10] = HookAct.Sql })
        );
        var gadgets = Gadgets.Repository(_provider);
        var notes = GadgetNotes.Repository(_provider);
        await gadgets.InsertAsync(Gadgets.New(1), Ct);
        await notes.InsertAsync(GadgetNotes.New(10), Ct);

        var gadget = (await gadgets.GetByIdAsync(Gadgets.Key(1), Ct))!;
        var note = (await notes.GetByIdAsync(GadgetNotes.Key(10), Ct))!;
        Gadgets.SetText(gadget, "b1");
        GadgetNotes.SetText(note, "b10");
        gadget.MarkUpdated();
        note.MarkUpdated();
        gadget.GadgetNotes.Add(note);
        await gadgets.SaveAsync(gadget, cancellationToken: Ct);

        return
        [
            await NextUpdateLineAsync(Gadgets, gadgets, gadget, 1),
            await NextUpdateLineAsync(GadgetNotes, notes, note, 10),
            $"gadgets/1 text={Gadgets.Text((await gadgets.GetByIdAsync(Gadgets.Key(1), Ct))!)}",
            $"gadget_notes/10 text={GadgetNotes.Text((await notes.GetByIdAsync(GadgetNotes.Key(10), Ct))!)}",
        ];
    }

    /// <summary>保存した行の版が DB の版か、続けて読んだインスタンスのまま更新した結果を 1 行にする</summary>
    private static async Task<string> NextUpdateLineAsync<TEntity, TKey>(
        RereadTable<TEntity, TKey> table,
        Conc.IRepository<TEntity, TKey> repository,
        TEntity entity,
        int index
    )
        where TEntity : Conc.EntityBaseCore, new()
    {
        var stored = (await repository.GetByIdAsync(table.Key(index), Ct))!;
        var sameVersion = table.Version(entity).SequenceEqual(table.Version(stored));
        var outcome = await UpdateOutcomeAsync(async () =>
        {
            table.SetText(entity, $"c{index}");
            return await repository.UpdateAsync(entity, cancellationToken: Ct);
        });
        return $"{table.Name}/{index} stored-version={sameVersion} update={outcome}";
    }

    /// <summary>更新の結果（<c>updated=…</c> か、競合なら例外の型と理由）</summary>
    private static async Task<string> UpdateOutcomeAsync(Func<Task<bool>> update)
    {
        try
        {
            return $"updated={await update()}";
        }
        catch (Conc.SaveConflictException ex)
        {
            return $"throws SaveConflictException({ex.Reason})";
        }
        catch (SsBin.SaveConflictException ex)
        {
            return $"throws SaveConflictException({ex.Reason})";
        }
    }

    /// <summary>ConcurrencyFixture の SQL Server の Repository とフックを登録したプロバイダ</summary>
    private ServiceProvider ConcurrencyProvider(params object[] hooks)
    {
        var services =
            Conc.GeneratedSqlServerRepositoryServiceCollectionExtensions.AddGeneratedSqlServerRepositories(
                new ServiceCollection(),
                _fixture.ConnectionString
            );

        foreach (var hook in hooks)
        {
            Conc.SaveHookServiceCollectionExtensions.AddSaveHook(services, hook);
        }

        return services.BuildServiceProvider();
    }

    /// <summary>スキーマを空にして ConcurrencyFixture の図を当てる</summary>
    private async Task ResetToConcurrencyAsync()
    {
        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(Conc.ConcurrencyFixtureDefinition.Build(), Ct);
    }

    /// <summary>フックが 1 行に書くもの（組にしたときは、blob・生 SQL・手元の行の順に書く）</summary>
    [Flags]
    private enum HookAct
    {
        None = 0,

        /// <summary>文脈で blob を書く</summary>
        Blob = 1,

        /// <summary>文脈の生 SQL で行の値の列を書く</summary>
        Sql = 2,

        /// <summary>手元の行の値の列を直して更新の印を付ける（blob も書いたときは、手元の行の blob の列にも同じ値を持たせる）</summary>
        Edit = 4,
    }

    /// <summary>フックの形の行が使う ConcurrencyFixture の 1 つの表（行の作り方・キー・フックが書く blob の列と生 SQL）</summary>
    private sealed class RereadTable<TEntity, TKey>
        where TEntity : Conc.EntityBaseCore, new()
    {
        public required string Name { get; init; }
        public required Func<
            IServiceProvider,
            Conc.IRepository<TEntity, TKey>
        > Repository { get; init; }
        public required Func<int, TEntity> New { get; init; }
        public required Func<int, TKey> Key { get; init; }
        public required Func<TEntity, int> IndexOf { get; init; }
        public required Func<TEntity, object> RawKey { get; init; }
        public required string? BlobProperty { get; init; }
        public required Func<TEntity, (string Sql, object Parameters)> Stamp { get; init; }
        public required Action<TEntity, string> SetText { get; init; }
        public required Func<TEntity, string?> Text { get; init; }
        public required Func<TEntity, byte[]> Version { get; init; }

        /// <summary><see cref="SetText"/> が書く列の名前</summary>
        public required string TextColumn { get; init; }

        /// <summary>手元の行の blob の列に、フックが書いた値を持たせる（true）か、未取得に戻す（false）（blob の列が無い表は null）</summary>
        public Action<TEntity, bool>? SetBlob { get; init; }

        public Conc.ISaveHook<TEntity> HookWith(Dictionary<int, HookAct> acts) =>
            new ActingHook(this, acts);

        private sealed class ActingHook(
            RereadTable<TEntity, TKey> table,
            Dictionary<int, HookAct> acts
        ) : Conc.ISaveHook<TEntity>
        {
            public async Task AfterSaveAsync(
                TEntity entity,
                Conc.SaveOperation operation,
                Conc.ISaveHookContext context,
                CancellationToken cancellationToken = default
            )
            {
                var act = acts.GetValueOrDefault(table.IndexOf(entity));

                if (act.HasFlag(HookAct.Blob))
                {
                    await context.WriteBinaryColumnAsync(
                        table.BlobProperty!,
                        table.RawKey(entity),
                        new MemoryStream([4, 4, 4]),
                        cancellationToken: cancellationToken
                    );
                }

                if (act.HasFlag(HookAct.Sql))
                {
                    var (sql, parameters) = table.Stamp(entity);
                    await context.ExecuteSqlAsync(sql, parameters, cancellationToken);
                }

                if (act.HasFlag(HookAct.Edit))
                {
                    table.SetText(entity, "edited");
                    entity.MarkUpdated();

                    if (act.HasFlag(HookAct.Blob))
                    {
                        table.SetBlob!(entity, true);
                    }
                }
            }
        }
    }

    private static readonly RereadTable<Conc.GadgetEntity, Conc.GadgetIdValue> Gadgets = new()
    {
        Name = "gadgets",
        Repository = services => services.GetRequiredService<Conc.IGadgetRepository>(),
        New = i => new Conc.GadgetEntity
        {
            GadgetId = Conc.GadgetIdValue.Create(i),
            Name = Conc.NameValue.Create($"a{i}"),
        },
        Key = Conc.GadgetIdValue.Create,
        IndexOf = e => e.GadgetId.Value,
        RawKey = e => e.GadgetId.Value,
        BlobProperty = nameof(Conc.GadgetEntity.Attachment),
        Stamp = e =>
            (
                "UPDATE gadgets SET name = N'hooked' WHERE gadget_id = @Id",
                new { Id = e.GadgetId.Value }
            ),
        SetText = (e, text) => e.Name = Conc.NameValue.Create(text),
        Text = e => e.Name?.Value,
        TextColumn = "name",
        SetBlob = (e, written) =>
            e.Attachment = written ? Conc.AttachmentValue.Create([4, 4, 4]) : null,
        Version = e => e.RowVer.Value,
    };

    private static readonly RereadTable<Conc.GadgetNoteEntity, Conc.NoteIdValue> GadgetNotes = new()
    {
        Name = "gadget_notes",
        Repository = services => services.GetRequiredService<Conc.IGadgetNoteRepository>(),
        New = i => new Conc.GadgetNoteEntity
        {
            NoteId = Conc.NoteIdValue.Create(i),
            GadgetId = Conc.GadgetIdValue.Create(1),
            Note = Conc.NoteValue.Create($"a{i}"),
        },
        Key = Conc.NoteIdValue.Create,
        IndexOf = e => e.NoteId.Value,
        RawKey = e => e.NoteId.Value,
        BlobProperty = null,
        Stamp = e =>
            (
                "UPDATE gadget_notes SET note = N'hooked' WHERE note_id = @Id",
                new { Id = e.NoteId.Value }
            ),
        SetText = (e, text) => e.Note = Conc.NoteValue.Create(text),
        Text = e => e.Note?.Value,
        TextColumn = "note",
        Version = e => e.RowVer.Value,
    };

    private static string FolioCode(int index) =>
        $"00000000-0000-0000-0000-{index.ToString("D12", System.Globalization.CultureInfo.InvariantCulture)}";

    private static readonly RereadTable<Conc.FolioEntity, Conc.FolioCodeValue> Folios = new()
    {
        Name = "folios",
        Repository = services => services.GetRequiredService<Conc.IFolioRepository>(),
        New = i => new Conc.FolioEntity
        {
            FolioCode = Conc.FolioCodeValue.Create(FolioCode(i)),
            FolioTitle = Conc.FolioTitleValue.Create($"a{i}"),
        },
        Key = i => Conc.FolioCodeValue.Create(FolioCode(i)),
        IndexOf = e =>
            int.Parse(e.FolioCode.Value[^12..], System.Globalization.CultureInfo.InvariantCulture),
        RawKey = e => e.FolioCode.Value,
        BlobProperty = nameof(Conc.FolioEntity.FolioScan),
        Stamp = e =>
            (
                "UPDATE folios SET folio_title = N'hooked' WHERE folio_code = @Code",
                new { Code = e.FolioCode.Value }
            ),
        SetText = (e, text) => e.FolioTitle = Conc.FolioTitleValue.Create(text),
        Text = e => e.FolioTitle?.Value,
        TextColumn = "folio_title",
        SetBlob = (e, written) =>
            e.FolioScan = written ? Conc.FolioScanValue.Create([4, 4, 4]) : null,
        Version = e => e.RowVer.Value,
    };

    private static byte[] SealHash(int index) => [0xA0, 0x00, 0x00, (byte)index];

    private static readonly RereadTable<Conc.SealEntity, Conc.SealHashValue> Seals = new()
    {
        Name = "seals",
        Repository = services => services.GetRequiredService<Conc.ISealRepository>(),
        New = i => new Conc.SealEntity
        {
            SealHash = Conc.SealHashValue.Create(SealHash(i)),
            SealTitle = Conc.SealTitleValue.Create($"a{i}"),
        },
        Key = i => Conc.SealHashValue.Create(SealHash(i)),
        IndexOf = e => e.SealHash.Value[3],
        RawKey = e => e.SealHash.Value,
        BlobProperty = nameof(Conc.SealEntity.SealImage),
        Stamp = e =>
            (
                "UPDATE seals SET seal_title = N'hooked' WHERE seal_hash = @Hash",
                new { Hash = e.SealHash.Value }
            ),
        SetText = (e, text) => e.SealTitle = Conc.SealTitleValue.Create(text),
        Text = e => e.SealTitle?.Value,
        TextColumn = "seal_title",
        SetBlob = (e, written) =>
            e.SealImage = written ? Conc.SealImageValue.Create([4, 4, 4]) : null,
        Version = e => e.RowVer.Value,
    };

    [Fact(
        DisplayName = "[SaveHook/版] blob を書いた保存の版を読み直した後でコミットが失敗しても、読み直した版はエンティティに残らない"
    )]
    public async Task CommitFailsAfterReread_EntityKeepsLoadedVersion()
    {
        var documents = await SeededAsync(new WritingHook());
        var document = (await documents.GetByIdAsync(1, Ct))!;
        var loaded = document.RowVer!.ToArray();

        // 版を読み直す SELECT（フックの blob の書き込みの後）が値を返した時点で取り消し、コミットを失敗させる
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var armed = false;
        var reread = false;
        using var capture = new SqlCommandObserver(
            "documents",
            afterCommand: text =>
            {
                if (
                    armed
                    && text.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                )
                {
                    reread = true;
                    cts.Cancel();
                }
            }
        );

        document.Title = "b";
        document.MarkUpdated();
        armed = true;
        var act = () => documents.SaveAsync(document, cancellationToken: cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        armed = false;
        reread.Should().BeTrue("取り消したのは版を読み直した後");
        document.RowVer.Should().Equal(loaded, "コミットされなかった保存の版を残さない");
        document.RowState.Should().Be(RowState.Updated);
        (await documents.GetByIdAsync(1, Ct))!
            .RowVer.Should()
            .Equal(loaded, "保存はロールバックされる");
    }

    [Theory(
        DisplayName = "[SaveHook/blob] After フックの書き込みが失敗して握りつぶされても、列は元のまま・保存の残りはコミットされる"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedWriteInHook_LeavesColumnAsItWas(bool throwInTheMiddle)
    {
        var hook = new SwallowingWriteHook(throwInTheMiddle);
        var documents = await SeededAsync(hook);
        var document = (await documents.GetByIdAsync(1, Ct))!;

        document.Title = "b";
        document.MarkUpdated();
        await documents.SaveAsync(document, cancellationToken: Ct);

        hook.Caught.Should().NotBeNull("書き込みは失敗する");
        (
            await documents.ExecuteScalarSqlAsync<byte[]>(
                "SELECT payload FROM documents WHERE document_id = 1",
                cancellationToken: Ct
            )
        )
            .Should()
            .Equal([1, 2], "失敗した書き込みは何も残さない");
        (await documents.GetByIdAsync(1, Ct))!.Title.Should().Be("b", "保存の残りはコミットされる");
    }

    private sealed class SwallowingWriteHook(bool throwInTheMiddle)
        : SsBin.ISaveHook<SsBin.DocumentEntity>
    {
        public Exception? Caught { get; private set; }

        public async Task AfterSaveAsync(
            SsBin.DocumentEntity entity,
            SsBin.SaveOperation operation,
            SsBin.ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            try
            {
                await context.WriteBinaryColumnAsync(
                    nameof(SsBin.DocumentEntity.Payload),
                    entity.DocumentId,
                    new FailingBlobStream([7, 7, 7], throwInTheMiddle),
                    throwInTheMiddle ? 3 + 1 : 10,
                    cancellationToken
                );
            }
            catch (Exception ex)
            {
                Caught = ex;
            }
        }
    }

    private sealed class WritingHook : SsBin.ISaveHook<SsBin.DocumentEntity>
    {
        public Task AfterSaveAsync(
            SsBin.DocumentEntity entity,
            SsBin.SaveOperation operation,
            SsBin.ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) =>
            context.WriteBinaryColumnAsync(
                nameof(SsBin.DocumentEntity.Payload),
                entity.DocumentId,
                new MemoryStream([4, 4, 4]),
                cancellationToken: cancellationToken
            );
    }
}
