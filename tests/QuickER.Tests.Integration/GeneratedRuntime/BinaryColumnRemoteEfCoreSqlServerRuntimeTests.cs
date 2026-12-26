using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// サーバーの実体が EF Core のリモートで、版の古い ForceOverwrite の更新がやり直しの後も、未取得の除外した無制限バイナリ列を書かず、
/// フックが値を入れた列は書くことを、実 SQL Server（ConcurrencyFixture の gadgets.attachment・manuals.body）で検証する
/// </summary>
/// <remarks>
/// 版の古い ForceOverwrite は、EF Core の UPDATE が 0 行になった後、保存先の値を元の値として取り込み
/// （<c>OriginalValues.SetValues</c>）、やり直す。取り込みで除外列の元の値が保存先の blob になるので、変更の検出が除外列を
/// 書き換えた列として扱い、未取得のまま送られた値（NULL）を書く。やり直しの前にも除外列を書かない状態へ戻すことを、
/// 単一の更新とグラフ保存の 2 つの経路で確かめる（rowversion を採番する SQL Server でしかこの経路を通らない）。
/// </remarks>
[Trait("Category", "Integration")]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(
    RuntimeFeatures.BinaryColumn,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.EfCoreSqlServer
)]
public sealed class BinaryColumnRemoteEfCoreSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : IAsyncLifetime
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly byte[] StoredAttachment = [1, 2, 3];
    private readonly SqlServerContainerFixture _fixture = fixture;
    private ServiceProvider? _ado;
    private InProcessRemoteServer? _server;
    private ServiceProvider? _client;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.UnavailableReason);

        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);

        _ado = new ServiceCollection()
            .AddGeneratedSqlServerRepositories(_fixture.ConnectionString)
            .BuildServiceProvider();
        await Gadgets()
            .InsertAsync(
                new GadgetEntity
                {
                    GadgetId = GadgetIdValue.Create(1),
                    Name = NameValue.Create("seed"),
                    Attachment = AttachmentValue.Create(StoredAttachment),
                },
                Ct
            );
    }

    /// <summary>サーバーの実体が EF Core のリモートを、渡した Save フックつきで立てる</summary>
    private async Task StartAsync(params object[] hooks)
    {
        _server = await InProcessRemoteServer.StartAsync(
            services =>
            {
                services.AddGeneratedEfCoreRepositories(options =>
                    options
                        .UseSqlServer(_fixture.ConnectionString)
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
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        _ado?.Dispose();
    }

    private IGadgetRepository Gadgets() => _ado!.GetRequiredService<IGadgetRepository>();

    private IGadgetRemoteRepository Remote() =>
        _client!.GetRequiredService<IGadgetRemoteRepository>();

    /// <summary>別の利用者の更新（版を進める）</summary>
    private Task OtherWriterUpdatesAsync() =>
        Gadgets()
            .ExecuteSqlAsync("UPDATE gadgets SET name = N'other' WHERE gadget_id = 1", null, Ct);

    /// <summary>保存先の行を、除外列も含めて生 SQL で読む</summary>
    private async Task<GadgetEntity> StoredAsync()
    {
        var rows = await Gadgets()
            .QueryBySqlAsync("SELECT * FROM gadgets WHERE gadget_id = 1", null, Ct);
        return rows.Single();
    }

    [Fact(
        DisplayName = "[Remote/EF Core] 版の古い ForceOverwrite の UpdateAsync は、やり直しの後も除外列を書かない"
    )]
    public async Task StaleForceOverwriteUpdate_KeepsAttachment()
    {
        await StartAsync();
        var loaded = await Remote().GetByIdAsync(GadgetIdValue.Create(1), Ct);
        loaded!.Attachment.Should().BeNull("リモートは除外列を運ばない");
        await OtherWriterUpdatesAsync();
        loaded.Name = NameValue.Create("mine");

        (await Remote().UpdateAsync(loaded, ConcurrencyMode.ForceOverwrite, Ct)).Should().BeTrue();

        var stored = await StoredAsync();
        stored.Name.Value.Should().Be("mine");
        stored.Attachment!.Value.Should().Equal(StoredAttachment);
    }

    [Fact(
        DisplayName = "[Remote/EF Core] 版の古い ForceOverwrite のグラフ保存は、やり直しの後も除外列を書かない"
    )]
    public async Task StaleForceOverwriteSave_KeepsAttachment()
    {
        await StartAsync();
        var loaded = await Remote().GetByIdAsync(GadgetIdValue.Create(1), Ct);
        await OtherWriterUpdatesAsync();
        loaded!.Name = NameValue.Create("saved");
        loaded.MarkUpdated();

        await Remote()
            .SaveAsync(
                loaded,
                new SaveOptions { Mode = ConcurrencyMode.ForceOverwrite },
                cancellationToken: Ct
            );

        var stored = await StoredAsync();
        stored.Name.Value.Should().Be("saved");
        stored.Attachment!.Value.Should().Equal(StoredAttachment);
    }

    /// <summary>
    /// サーバーのフックが入れた除外列の値は、版の古い ForceOverwrite のやり直し（保存先の値を元の値として取り込む）の後も書かれ、進んだ版が
    /// クライアントへ届く
    /// </summary>
    [Theory(
        DisplayName = "[Remote/EF Core] フックが除外列へ入れた値は、版の古い ForceOverwrite のやり直しの後も書かれ、進んだ版が届く"
    )]
    [InlineData(false, ConcurrencyMode.Optimistic)]
    [InlineData(false, ConcurrencyMode.ForceOverwrite)]
    [InlineData(true, ConcurrencyMode.ForceOverwrite)]
    public async Task HookAssignedAttachment_IsWrittenAlsoAfterTheRetry(
        bool stale,
        ConcurrencyMode mode
    )
    {
        await StartAsync(new AssignBlobs());
        var loaded = await Remote().GetByIdAsync(GadgetIdValue.Create(1), Ct);

        if (stale)
        {
            await OtherWriterUpdatesAsync();
        }

        loaded!.Name = NameValue.Create("saved");
        loaded.MarkUpdated();

        var result = await Remote()
            .SaveAsync(loaded, new SaveOptions { Mode = mode }, cancellationToken: Ct);

        result.Count.Should().Be(1);
        var stored = await StoredAsync();
        stored.Name.Value.Should().Be("saved");
        stored.Attachment!.Value.Should().Equal(AssignBlobs.Value);
        loaded.RowVer.Value.Should().Equal(stored.RowVer.Value);
    }

    /// <summary>
    /// 代替キーと除外列だけの表の更新は、フックが除外列へ値を入れたか、代替キーが変わったかに依らず 1 行と数え、入れた値を書く（入れて
    /// いなければ保存先の値を残す）
    /// </summary>
    /// <remarks>
    /// EF Core は代替キーを UPDATE に載せないので、保存が自分で書く。除外列に値があると SaveChanges も同じ行を書くので、両方で数えると 2 行に
    /// なる。
    /// </remarks>
    [Theory(
        DisplayName = "[Remote/EF Core] 代替キーと除外列だけの表の更新は、フックが除外列へ値を入れても 1 行と数え、入れた値を書く"
    )]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ExcludedOnlyTable_UpdateIsCountedOnce(bool assigns, bool changesCode)
    {
        var direct = _ado!.GetRequiredService<IManualRepository>();
        await direct.InsertAsync(
            new ManualEntity
            {
                ManualId = ManualIdValue.Create(1),
                Code = CodeValue.Create("M1"),
                Body = BodyValue.Create(StoredAttachment),
            },
            Ct
        );
        await StartAsync(assigns ? [new AssignBlobs()] : []);
        var manuals = _client!.GetRequiredService<IManualRemoteRepository>();
        var loaded = (await manuals.GetByIdAsync(ManualIdValue.Create(1), Ct))!;

        if (changesCode)
        {
            loaded.Code = CodeValue.Create("M9");
        }

        loaded.MarkUpdated();

        (await manuals.SaveAsync(loaded, cancellationToken: Ct)).Count.Should().Be(1);

        var stored = (
            await direct.QueryBySqlAsync("SELECT * FROM manuals WHERE manual_id = 1", null, Ct)
        ).Single();
        stored.Code.Value.Should().Be(changesCode ? "M9" : "M1");
        stored.Body!.Value.Should().Equal(assigns ? AssignBlobs.Value : StoredAttachment);
    }

    /// <summary>更新の前に、除外列へ <see cref="Value"/> を入れるサーバーの Save フック</summary>
    private sealed class AssignBlobs : ISaveHook<GadgetEntity>, ISaveHook<ManualEntity>
    {
        /// <summary>入れる値</summary>
        public static byte[] Value => [7, 8, 9, 10];

        public Task<SaveHookDecision> BeforeSaveAsync(
            GadgetEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            entity.Attachment = AttachmentValue.Create(Value);

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task<SaveHookDecision> BeforeSaveAsync(
            ManualEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            entity.Body = BodyValue.Create(Value);

            return Task.FromResult(SaveHookDecision.Proceed);
        }
    }
}
