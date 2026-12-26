using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedBinaryFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// サーバーの実体が EF Core のリモートで、除外した無制限バイナリ列を値として運ばず、未取得のまま送った更新が
/// 保存済みの blob を消さず、サーバーのコードが入れた除外列の値は書くことを、BinaryFixture（SQLite の EF Core）で検証する
/// </summary>
/// <remarks>
/// <para>
/// リモートの通信では除外列を値として運ばない（blob はバイナリのエンドポイントだけで運ぶ）。サーバーの応答は
/// エンティティの除外列を未取得の値へ戻し、EF Core のリポジトリはリモートの要求の中に限り、更新で未取得（null か空）の除外列を
/// 書かない。直結の EF Core は全列を読み書きする（対照）。
/// </para>
/// <para>
/// 射影の DTO（名前付きクエリの射影が除外列を参照するもの）はエンティティでないので戻さない。
/// </para>
/// <para>
/// GetById・GetAll の読み取り・読んで編集した更新・挿入は実装先の一致のシナリオ
/// （<c>blob-excluded-columns-read-and-write-guard</c>）が、未取得のまま組み立てた行の UpdateAsync（Optimistic と ForceOverwrite）と
/// グラフ保存（単数形と複数形）は <c>blob-unset-update-from-new-entity-keeps-blobs</c> が、EF Core 単独で生成したサーバーの
/// リモート（RemoteEfCoreOnly）を含む 5 つの実装先で見る。フックが保存中の行へ入れた値は
/// <c>blob-hook-assigns-excluded-on-update-*</c> が見る。ここには、その図で作れない形だけを残す：名前付きクエリ、同じプロセスで直結の
/// EF Core を続けて呼ぶ形、フックが同じ要求の中でほかの行を更新する形、写した古い blob と版の競合、除外列と版だけの表
/// （<c>scans</c>）、それに代替キーを足した表の After のフック（<c>labels</c>）。
/// </para>
/// </remarks>
[RuntimeCell(
    RuntimeFeatures.BinaryColumn,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.EfCoreSqlite
)]
public sealed class BinaryColumnRemoteEfCoreSqliteRuntimeTests : IAsyncLifetime
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly byte[] StoredPayload = [9, 9, 9];
    private static readonly byte[] StoredThumb = [7];
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();
    private InProcessRemoteServer? _server;
    private ServiceProvider? _client;

    public async ValueTask InitializeAsync()
    {
        await _db.ApplyDdlAsync(BinaryFixtureDefinition.Build(), Ct);

        await InsertDocumentAsync(1);
    }

    /// <summary>文書を、除外列に値を入れて保存先へ挿入する（題は <c>t1</c> の形）</summary>
    private async Task InsertDocumentAsync(int id)
    {
        using var ado = Ado();
        await ado.GetRequiredService<IDocumentRepository>()
            .InsertAsync(
                new DocumentEntity
                {
                    DocumentId = id,
                    Title = $"t{id}",
                    Payload = StoredPayload,
                    Thumb = StoredThumb,
                },
                Ct
            );
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        _db.Dispose();
    }

    private ServiceProvider Ado() =>
        new ServiceCollection()
            .AddGeneratedSqliteRepositories(_db.ReadWriteCreateConnectionString)
            .BuildServiceProvider();

    private ServiceProvider EfCore() =>
        new ServiceCollection()
            .AddGeneratedEfCoreRepositories(options =>
                options
                    .UseSqlite(_db.ReadWriteCreateConnectionString)
                    .IgnoreServiceProviderCacheLimit()
            )
            .BuildServiceProvider();

    /// <summary>サーバーの実体が EF Core のリモートを立て、クライアントの Repository を返す</summary>
    private async Task<IDocumentRemoteRepository> RemoteAsync(params object[] hooks)
    {
        _server = await InProcessRemoteServer.StartAsync(
            services =>
            {
                services.AddGeneratedEfCoreRepositories(options =>
                    options
                        .UseSqlite(_db.ReadWriteCreateConnectionString)
                        .IgnoreServiceProviderCacheLimit()
                );

                foreach (var hook in hooks)
                {
                    services.AddSaveHook(hook);
                }
            },
            app => app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous),
            Ct
        );
        _client = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(_server.BaseAddress(RemotePaths.DefaultPrefix))
            .BuildServiceProvider();
        return _client.GetRequiredService<IDocumentRemoteRepository>();
    }

    /// <summary>保存先の行を、除外列も含めて生 SQL で読む（SELECT に含めた除外列は取得される）</summary>
    private async Task<DocumentEntity> StoredAsync(int id)
    {
        using var ado = Ado();
        var rows = await ado.GetRequiredService<IDocumentRepository>()
            .QueryBySqlAsync($"SELECT * FROM documents WHERE document_id = {id}", null, Ct);
        return rows.Single();
    }

    [Fact(DisplayName = "EF Core のサーバー: 名前付きクエリの一覧は除外列を運ばない")]
    public async Task NamedQueryList_DoesNotCarryExcludedColumns()
    {
        var documents = await RemoteAsync();

        var byTitle = await documents.GetByTitleAsync("t1", Ct);
        byTitle.Should().ContainSingle().Which.Payload.Should().BeNull();
        byTitle[0].Thumb.Should().BeEmpty();
    }

    /// <remarks>
    /// EF Core のサーバーは親も全列で読むので、応答の親（Include で一緒に読んだ documents）の除外列を取り除かないと、
    /// 汎用の口では運ばない blob が Include のクエリでだけ運ばれる（クライアントには取得していない状態で届くこと）。
    /// </remarks>
    [Fact(DisplayName = "EF Core のサーバー: Include で一緒に読んだ親も除外列を運ばない")]
    public async Task IncludedParent_DoesNotCarryExcludedColumns()
    {
        using (var ado = Ado())
        {
            await ado.GetRequiredService<IDocumentNoteRepository>()
                .InsertAsync(
                    new DocumentNoteEntity
                    {
                        NoteId = 10,
                        DocumentId = 1,
                        Note = "n1",
                    },
                    Ct
                );
        }

        await RemoteAsync();
        var notes = await _client!
            .GetRequiredService<IDocumentNoteRemoteRepository>()
            .GetByDocumentWithDocumentAsync(1, Ct);

        var parent = notes.Should().ContainSingle().Which.Document;
        parent.Should().NotBeNull();
        parent.Title.Should().Be("t1");
        parent.Payload.Should().BeNull();
        parent.Thumb.Should().BeEmpty();
    }

    [Fact(DisplayName = "EF Core のサーバー: 除外列を参照する射影の DTO は値を運ぶ")]
    public async Task Projection_StillCarriesExcludedColumnValue()
    {
        var documents = await RemoteAsync();

        var rows = await documents.GetPayloadsAsync(Ct);

        rows.Should().ContainSingle().Which.Payload.Should().Equal(StoredPayload);
    }

    [Fact(DisplayName = "EF Core のサーバーへの要求の後も、直結の EF Core の更新は全列を書く")]
    public async Task DirectEfCoreUpdate_AfterRemoteRequest_StillWritesAllColumns()
    {
        var documents = await RemoteAsync();
        (await documents.GetByIdAsync(1, Ct)).Should().NotBeNull();

        using var efCore = EfCore();
        var direct = new DocumentEntity { DocumentId = 1, Title = "direct" };

        (
            await efCore
                .GetRequiredService<IDocumentRepository>()
                .UpdateAsync(direct, ConcurrencyMode.ForceOverwrite, Ct)
        )
            .Should()
            .BeTrue();

        var stored = await StoredAsync(1);
        stored.Title.Should().Be("direct");
        stored.Payload.Should().BeNull();
        stored.Thumb.Should().BeEmpty();
    }

    /// <summary>サーバーの Save フックが、同じ要求の中で別の文書（2）をリポジトリで更新する形</summary>
    public enum NestedWrite
    {
        /// <summary>新しいエンティティに除外列の値を入れて <c>UpdateAsync</c></summary>
        NewRowWithValues,

        /// <summary>全列で読んだ行の題だけを変えて <c>UpdateAsync</c></summary>
        ReadRow,

        /// <summary>全列で読んだ行の除外列の値を入れ替えて <c>UpdateAsync</c></summary>
        ReadRowWithValues,

        /// <summary>除外列が未取得の新しいエンティティで <c>UpdateAsync</c></summary>
        NewRowUnset,

        /// <summary>新しいエンティティに除外列の値を入れてグラフ保存</summary>
        SaveNewRowWithValues,
    }

    /// <summary>サーバーの側のコードが入れた除外列の値は書かれ、未取得のままの列は保存先の blob を残す（要求が運んだ行と別の行でも）</summary>
    [Theory(
        DisplayName = "EF Core のサーバー: フックが同じ要求の中でほかの行を更新しても、入れた除外列の値は書かれ、未取得の列は残る"
    )]
    [InlineData(NestedWrite.NewRowWithValues, true)]
    [InlineData(NestedWrite.ReadRow, false)]
    [InlineData(NestedWrite.ReadRowWithValues, true)]
    [InlineData(NestedWrite.NewRowUnset, false)]
    [InlineData(NestedWrite.SaveNewRowWithValues, true)]
    public async Task NestedUpdateInHook_WritesTheValuesTheHookAssigned(
        NestedWrite write,
        bool writesValues
    )
    {
        await InsertDocumentAsync(2);
        using var efCore = EfCore();
        var nested = efCore.GetRequiredService<IDocumentRepository>();
        var documents = await RemoteAsync(
            new BeforeHook<DocumentEntity>(
                async (_, ct) =>
                {
                    var row = write is NestedWrite.ReadRow or NestedWrite.ReadRowWithValues
                        ? (await nested.GetByIdAsync(2, ct))!
                        : new DocumentEntity { DocumentId = 2 };
                    row.Title = "nested";

                    if (writesValues)
                    {
                        row.Payload = [1, 2];
                        row.Thumb = [3];
                    }

                    if (write == NestedWrite.SaveNewRowWithValues)
                    {
                        row.MarkUpdated();
                        await nested.SaveAsync(row, cancellationToken: ct);
                    }
                    else
                    {
                        await nested.UpdateAsync(row, ConcurrencyMode.ForceOverwrite, ct);
                    }
                }
            )
        );

        var sent = (await documents.GetByIdAsync(1, Ct))!;
        sent.Title = "outer";
        sent.MarkUpdated();
        await documents.SaveAsync(sent, cancellationToken: Ct);

        var outer = await StoredAsync(1);
        outer.Title.Should().Be("outer");
        outer.Payload.Should().Equal(StoredPayload);
        outer.Thumb.Should().Equal(StoredThumb);
        var stored = await StoredAsync(2);
        stored.Title.Should().Be("nested");
        stored.Payload.Should().Equal(writesValues ? [1, 2] : StoredPayload);
        stored.Thumb.Should().Equal(writesValues ? [3] : StoredThumb);
    }

    /// <summary>フックが保存先の行を全列で読んで除外列へ写した後にほかの書き手が blob を替えたら、版のある表では競合になる</summary>
    /// <remarks>写した blob で上書きすると、ほかの書き手の blob が知らせなしに消える。</remarks>
    [Fact(
        DisplayName = "EF Core のサーバー: フックが写した古い blob は、版が進んでいれば競合として断られ、ほかの書き手の blob を消さない"
    )]
    public async Task CopiedStoredBlob_IsRefusedAsConflictWhenTheVersionMovedOn()
    {
        await _db.ApplyDdlAsync("UPDATE documents SET row_ver = X'01' WHERE document_id = 1", Ct);
        using var efCore = EfCore();
        var direct = efCore.GetRequiredService<IDocumentRepository>();
        var documents = await RemoteAsync(
            new BeforeHook<DocumentEntity>(
                async (entity, ct) =>
                {
                    var stored = (await direct.GetByIdAsync(1, ct))!;
                    entity.Payload = stored.Payload;
                    entity.Thumb = stored.Thumb;
                    await _db.ApplyDdlAsync(
                        "UPDATE documents SET payload = X'0808', row_ver = X'02' WHERE document_id = 1",
                        Ct
                    );
                }
            )
        );
        var sent = (await documents.GetByIdAsync(1, Ct))!;
        sent.Title = "copied";
        sent.MarkUpdated();

        var act = async () => await documents.SaveAsync(sent, cancellationToken: Ct);

        (await act.Should().ThrowAsync<SaveConflictException>())
            .Which.Reason.Should()
            .Be(SaveConflictReason.Modified);
        var row = await StoredAsync(1);
        row.Title.Should().Be("t1");
        row.Payload.Should().Equal(8, 8);
    }

    /// <summary>フックの null の代入では消えない blob を、After のフックの生 SQL が同じ保存の中で消せる</summary>
    [Fact(
        DisplayName = "EF Core のサーバー: After のフックの生 SQL は、更新した行の除外列を NULL にできる"
    )]
    public async Task AfterHookSql_ClearsTheStoredBlob()
    {
        var documents = await RemoteAsync(new ClearPayloadOnAfter());
        var sent = (await documents.GetByIdAsync(1, Ct))!;
        sent.Title = "cleared";
        sent.MarkUpdated();

        await documents.SaveAsync(sent, cancellationToken: Ct);

        var stored = await StoredAsync(1);
        stored.Title.Should().Be("cleared");
        stored.Payload.Should().BeNull();
        stored.Thumb.Should().Equal(StoredThumb);
    }

    /// <summary>クライアントが送る <c>scans</c> の行と、保存先の行の関係</summary>
    public enum SentScan
    {
        /// <summary>読んだときの版のまま</summary>
        Fresh,

        /// <summary>読んだ後に、ほかの書き手が版を進めた</summary>
        Stale,

        /// <summary>読んだ後に、ほかの書き手が版を進め、画像をフックが入れる値と同じにした</summary>
        StaleWithTheAssignedImage,

        /// <summary>読んだ後に、ほかの書き手が行を消した</summary>
        Gone,
    }

    /// <summary>除外列と版だけの表の更新（フックが値を入れるか × 送る行の古さ × 並行性の扱いの全積）</summary>
    public static TheoryData<bool, SentScan, ConcurrencyMode> ScanUpdates()
    {
        var rows = new TheoryData<bool, SentScan, ConcurrencyMode>();

        foreach (var assigns in new[] { true, false })
        {
            foreach (var sent in Enum.GetValues<SentScan>())
            {
                foreach (var mode in Enum.GetValues<ConcurrencyMode>())
                {
                    rows.Add(assigns, sent, mode);
                }
            }
        }

        return rows;
    }

    /// <summary>
    /// 除外列と版のほかに書く列を持たない表の更新は、フックが値を入れたかに依らず、1 行と数え、版を確かめ、進んだ版をクライアントへ返す
    /// </summary>
    /// <remarks>
    /// 版はトリガーで進める（SQLite は <c>rowversion</c> を採番しない）。値を入れないと SaveChanges は UPDATE を送らず保存が自分で行を書き、
    /// 値を入れると SaveChanges が書く。両方が書くと、行を 2 回数えるか、進んだ後の古い版で比べて偽の競合になる。
    /// </remarks>
    [Theory(
        DisplayName = "EF Core のサーバー: 除外列と版だけの表の更新は、フックが値を入れても入れなくても 1 行と数え、版を確かめて進んだ版を返す"
    )]
    [MemberData(nameof(ScanUpdates))]
    public async Task ExcludedOnlyTable_UpdateIsCountedOnceAndGuardedByVersion(
        bool assigns,
        SentScan sent,
        ConcurrencyMode mode
    )
    {
        await InsertScanAsync();
        await RemoteAsync(
            new BeforeHook<ScanEntity>(
                (entity, _) =>
                {
                    if (assigns)
                    {
                        entity.ScanImage = [4, 4];
                    }

                    return Task.CompletedTask;
                }
            )
        );
        var scans = _client!.GetRequiredService<IScanRemoteRepository>();
        var row = (await scans.GetByIdAsync(1, Ct))!;
        row.RowVer.Should().Equal(1);
        row.MarkUpdated();

        if (sent != SentScan.Fresh)
        {
            await _db.ApplyDdlAsync(OtherWriterSql(sent), Ct);
        }

        var before = await StoredScanAsync();
        var act = async () => await scans.SaveAsync(row, new SaveOptions { Mode = mode }, Ct);

        if (sent == SentScan.Gone || IsStaleConflict(sent, mode))
        {
            (await act.Should().ThrowAsync<SaveConflictException>())
                .Which.Reason.Should()
                .Be(
                    sent == SentScan.Gone
                        ? SaveConflictReason.NotFound
                        : SaveConflictReason.Modified
                );
            (await StoredScanAsync()).Should().Be(before, "断った保存は行を変えない");
            return;
        }

        (await act()).Count.Should().Be(1);
        var after = await StoredScanAsync();
        after!.Value.Image.Should().Be(assigns ? "0404" : before!.Value.Image);
        after.Value.Version.Should().NotBe(before!.Value.Version, "更新は版を進める");
        Convert.ToHexString(row.RowVer!).Should().Be(after.Value.Version, "進んだ版が届く");
    }

    /// <summary>
    /// 除外列と版だけの表を、フックが同じ要求の中の <c>UpdateAsync</c> で書く形（値を入れるか × 渡す行の古さ × 並行性の扱いの全積）。値を
    /// 入れたかに依らず、行の有無を返し、版を確かめ、進んだ版をエンティティへ入れる
    /// </summary>
    /// <remarks>
    /// <c>UpdateAsync</c> は、保存が自分で書く行かどうかでグラフ保存と別の経路を選ぶ。値のある除外列を選び方が見落とすと、値を捨てるか、
    /// 同じ行を 2 回書く。
    /// </remarks>
    [Theory(
        DisplayName = "EF Core のサーバー: フックが除外列と版だけの表を UpdateAsync で書くと、値を入れても入れなくても、版を確かめて進んだ版を受け取る"
    )]
    [MemberData(nameof(ScanUpdates))]
    public async Task ExcludedOnlyTable_NestedUpdateIsGuardedByVersion(
        bool assigns,
        SentScan sent,
        ConcurrencyMode mode
    )
    {
        await InsertScanAsync();

        if (sent != SentScan.Fresh)
        {
            await _db.ApplyDdlAsync(OtherWriterSql(sent), Ct);
        }

        var before = await StoredScanAsync();
        var row = new ScanEntity
        {
            ScanId = 1,
            ScanImage = assigns ? [4, 4] : null,
            RowVer = [1],
        };
        var answer = "not called";
        using var efCore = EfCore();
        var nested = efCore.GetRequiredService<IScanRepository>();
        var documents = await RemoteAsync(
            new BeforeHook<DocumentEntity>(
                async (_, ct) =>
                {
                    try
                    {
                        answer = (await nested.UpdateAsync(row, mode, ct)).ToString();
                    }
                    catch (SaveConflictException ex)
                    {
                        answer = ex.Reason.ToString();
                    }
                }
            )
        );
        var document = (await documents.GetByIdAsync(1, Ct))!;
        document.MarkUpdated();
        await documents.SaveAsync(document, cancellationToken: Ct);

        var after = await StoredScanAsync();

        if (sent == SentScan.Gone || IsStaleConflict(sent, mode))
        {
            answer
                .Should()
                .Be(sent == SentScan.Gone ? bool.FalseString : nameof(SaveConflictReason.Modified));
            after.Should().Be(before, "書かなかった更新は行を変えない");
            return;
        }

        answer.Should().Be(bool.TrueString);
        after!.Value.Image.Should().Be(assigns ? "0404" : before!.Value.Image);
        after.Value.Version.Should().NotBe(before!.Value.Version, "更新は版を進める");
        Convert.ToHexString(row.RowVer!).Should().Be(after.Value.Version, "進んだ版が届く");
    }

    /// <summary>
    /// 要求の外（直結の EF Core）の更新は全列を書くので、除外列と版だけの表でも、null をそのまま書き、1 行と数え、進んだ版をエンティティへ
    /// 入れる
    /// </summary>
    /// <remarks>
    /// 未取得の除外列を残すのは、リモートの要求の中だけ。要求の外でも残す列とみなすと、保存が自分で書いた行を SaveChanges ももう 1 度書く。
    /// </remarks>
    [Theory(
        DisplayName = "[EF Core] 除外列と版だけの表の更新は、要求の外では null も書き、1 行と数え、進んだ版を受け取る"
    )]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExcludedOnlyTable_DirectUpdateWritesTheUnsetColumn(bool assigns, bool graph)
    {
        await InsertScanAsync();
        using var efCore = EfCore();
        var scans = efCore.GetRequiredService<IScanRepository>();
        var row = new ScanEntity
        {
            ScanId = 1,
            ScanImage = assigns ? [4, 4] : null,
            RowVer = [1],
        };
        row.MarkUpdated();

        if (graph)
        {
            (await scans.SaveAsync(row, cancellationToken: Ct)).Count.Should().Be(1);
        }
        else
        {
            (await scans.UpdateAsync(row, cancellationToken: Ct)).Should().BeTrue();
        }

        var after = (await StoredScanAsync())!.Value;
        after.Image.Should().Be(assigns ? "0404" : "");
        after.Version.Should().NotBe("01", "更新は版を進める");
        Convert.ToHexString(row.RowVer!).Should().Be(after.Version, "進んだ版が届く");
    }

    /// <summary>
    /// 保存が書いた行の代替キーを After のフックが変えると、フックが除外列の値を変えたかに依らず、もう 1 度の書き込みで進んだ版が
    /// クライアントへ届き、同じ実体の次の保存が偽の競合にならない
    /// </summary>
    /// <remarks>
    /// <para>
    /// 書き直しは、保存が返した版と保存先の版が同じときだけ、進んだ版をエンティティへ入れる。保存が返した版は、保存が自分で書いた行
    /// （Before で除外列が未取得）と SaveChanges が書いた行（Before が値を入れた）で、エントリの別の値にある。
    /// </para>
    /// <para>
    /// どちらが書いたかは、書いたときの記録で決める。After の後の行の値で決めると、After が除外列の値を変えた行で答えが逆になる。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[Remote/EF Core] 代替キーと除外列と版だけの表で、After のフックが代替キーを変えると、進んだ版が届き、次の保存が競合しない"
    )]
    [MemberData(nameof(LabelEdits))]
    public async Task AlternateKeyTable_AfterHookEditDeliversTheVersionOfTheRewrite(
        bool beforeAssigns,
        bool afterChangesCode,
        bool afterChangesImage,
        bool many
    )
    {
        var code = afterChangesCode ? "L1+" : "L1";
        await _db.ApplyDdlAsync(
            """
            INSERT INTO labels (label_id, code, label_image, row_ver) VALUES (1, 'L1', X'0909', X'01');
            CREATE TRIGGER labels_version AFTER UPDATE OF label_id, code, label_image ON labels
            BEGIN
                UPDATE labels SET row_ver = randomblob(8) WHERE label_id = NEW.label_id;
            END
            """,
            Ct
        );
        await RemoteAsync(new EditLabel(beforeAssigns, afterChangesCode, afterChangesImage));
        var labels = _client!.GetRequiredService<ILabelRemoteRepository>();
        var row = (await labels.GetByIdAsync(1, Ct))!;
        (await SaveAsync()).Count.Should().Be(1);

        var stored = await StoredLabelAsync();
        stored.Code.Should().Be(code, "After が変えた代替キーをもう 1 度の書き込みが書く");
        stored
            .Image.Should()
            .Be(beforeAssigns ? "0404" : "0909", "After が変えた除外列は書き直さない");
        row.Code.Should().Be(code);
        Convert.ToHexString(row.RowVer!).Should().Be(stored.Version, "進んだ版が届く");

        (await SaveAsync()).Count.Should().Be(1);
        (await StoredLabelAsync()).Code.Should().Be(afterChangesCode ? "L1++" : "L1");

        Task<SaveResult> SaveAsync()
        {
            row.MarkUpdated();

            return many
                ? labels.SaveAsync([row], cancellationToken: Ct)
                : labels.SaveAsync(row, cancellationToken: Ct);
        }
    }

    /// <summary>
    /// <c>labels</c> の行（Before が除外列へ値を入れるか × After が代替キーを変えるか × After が除外列を変えるか × 複数形の保存か）
    /// </summary>
    public static TheoryData<bool, bool, bool, bool> LabelEdits()
    {
        var rows = new TheoryData<bool, bool, bool, bool>();

        for (var bits = 0; bits < 16; bits++)
        {
            rows.Add((bits & 8) != 0, (bits & 4) != 0, (bits & 2) != 0, (bits & 1) != 0);
        }

        return rows;
    }

    /// <summary>保存先の <c>labels</c> の行 1 の代替キー・画像・版（画像と版は 16 進）</summary>
    private async Task<(string Code, string Image, string Version)> StoredLabelAsync()
    {
        await using var connection = new SqliteConnection(_db.ReadWriteCreateConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT code, hex(label_image), hex(row_ver) FROM labels WHERE label_id = 1";
        await using var reader = await command.ExecuteReaderAsync(Ct);
        (await reader.ReadAsync(Ct)).Should().BeTrue();

        return (reader.GetString(0), reader.GetString(1), reader.GetString(2));
    }

    /// <summary>
    /// 更新の前に除外列へ 0404 を入れ（<paramref name="beforeAssigns"/>）、更新の後に代替キーへ + を足し
    /// （<paramref name="afterChangesCode"/>）、除外列の有無を逆にする（<paramref name="afterChangesImage"/>）サーバーの Save フック
    /// </summary>
    private sealed class EditLabel(
        bool beforeAssigns,
        bool afterChangesCode,
        bool afterChangesImage
    ) : ISaveHook<LabelEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            LabelEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (beforeAssigns)
            {
                entity.LabelImage = [4, 4];
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            LabelEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (afterChangesCode)
            {
                entity.Code += "+";
            }

            if (afterChangesImage)
            {
                entity.LabelImage = beforeAssigns ? null : [5, 5];
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>行を読んだ後にほかの書き手が流す SQL</summary>
    private static string OtherWriterSql(SentScan sent) =>
        sent switch
        {
            SentScan.Stale => "UPDATE scans SET scan_image = X'0707' WHERE scan_id = 1",
            SentScan.StaleWithTheAssignedImage =>
                "UPDATE scans SET scan_image = X'0404' WHERE scan_id = 1",
            SentScan.Gone => "DELETE FROM scans WHERE scan_id = 1",
            _ => throw new ArgumentOutOfRangeException(nameof(sent), sent, null),
        };

    /// <summary>更新の答えが競合になるか（楽観の並行性で、ほかの書き手が版を進めた）</summary>
    private static bool IsStaleConflict(SentScan sent, ConcurrencyMode mode) =>
        mode == ConcurrencyMode.Optimistic
        && sent is SentScan.Stale or SentScan.StaleWithTheAssignedImage;

    /// <summary><c>scans</c> の行 1（画像 0909・版 01）と、更新のたびに版を進めるトリガーを置く</summary>
    private Task InsertScanAsync() =>
        _db.ApplyDdlAsync(
            """
            INSERT INTO scans (scan_id, scan_image, row_ver) VALUES (1, X'0909', X'01');
            CREATE TRIGGER scans_version AFTER UPDATE OF scan_id, scan_image ON scans
            BEGIN
                UPDATE scans SET row_ver = randomblob(8) WHERE scan_id = NEW.scan_id;
            END
            """,
            Ct
        );

    /// <summary>保存先の <c>scans</c> の行 1 の画像と版（16 進。行が無ければ null）</summary>
    private async Task<(string Image, string Version)?> StoredScanAsync()
    {
        await using var connection = new SqliteConnection(_db.ReadWriteCreateConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT hex(scan_image), hex(row_ver) FROM scans WHERE scan_id = 1";
        await using var reader = await command.ExecuteReaderAsync(Ct);

        return await reader.ReadAsync(Ct) ? (reader.GetString(0), reader.GetString(1)) : null;
    }

    /// <summary>更新した文書の payload を、After で生 SQL の NULL にするフック（Before の null の代入も当てる）</summary>
    private sealed class ClearPayloadOnAfter : ISaveHook<DocumentEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            entity.Payload = null;

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) =>
            context.ExecuteSqlAsync(
                "UPDATE documents SET payload = NULL WHERE document_id = @Id",
                new { Id = entity.DocumentId },
                cancellationToken
            );
    }

    /// <summary>どの操作の前にも <paramref name="before"/> を走らせて続けるサーバーの Save フック</summary>
    private sealed class BeforeHook<TEntity>(Func<TEntity, CancellationToken, Task> before)
        : ISaveHook<TEntity>
        where TEntity : EntityBaseCore
    {
        public async Task<SaveHookDecision> BeforeSaveAsync(
            TEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            await before(entity, cancellationToken);

            return SaveHookDecision.Proceed;
        }
    }
}
