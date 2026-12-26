using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedSyncFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 同期の差分ソースの <b>HTTP</b> の往復を確かめる（サーバー役を in-process Kestrel の向こうへ置く）
/// </summary>
/// <remarks>
/// <para>
/// サーバー側は生成された <c>MapGeneratedRemoteEndpoints</c>（同期専用エンドポイントを含む）で、その背後に
/// SyncFixture の SQLite のサーバー役（<see cref="SyncFixtureTestServer"/>）の差分ソースを DI 登録する。クライアント側は生成された
/// <c>AddGeneratedHttpSyncSources</c> の <c>Http{Entity}SyncSource</c> だけを使い、アンカーの Base64 の往復・続きの有無・
/// 上限・全キー・400 の拒否を差分ソースの面で直接見る。同期のエンジン越しの HTTP の振る舞いは、同期のモデルの HTTP の転送
/// （<see cref="SyncModelHttpRuntimeTests"/>）が持つ。
/// </para>
/// <para>
/// アップロードが使う既存の CRUD／保存エンドポイントの面には、版を採番するサーバー役のリポジトリを登録する
/// （版なしのメモは採番なし＝素のリポジトリへ委譲するだけのアダプタ）。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.SyncSupport, RuntimeTarget.Remote, Server = RuntimeTarget.AdoSqlite)]
public sealed class SyncSupportRemoteAdoSqliteHttpSourceRuntimeTests : IAsyncLifetime
{
    /// <summary>テスト全体で使うキャンセルトークン</summary>
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private SyncFixtureTestServer? _server;
    private InProcessRemoteServer? _remoteServer;
    private ServiceProvider? _clientProvider;

    /// <summary>答えずに打ち切る要求（<c>POST パス</c>。null なら打ち切らない）</summary>
    private volatile string? _cutRequest;

    /// <summary>サーバーに届いた要求（<c>POST パス</c>）と、処理の後の状態コード・応答が始まっていたか</summary>
    private readonly ConcurrentQueue<(string Request, int Status, bool Started)> _requests = new();

    /// <summary>クライアント側（HTTP）の注文差分ソース</summary>
    private ISyncServerSource<SyncOrderEntity, int> HttpOrderSource =>
        _clientProvider!.GetRequiredService<ISyncServerSource<SyncOrderEntity, int>>();

    /// <summary>サーバー役を作り、Kestrel の向こうへ差分ソースとリモート面を置き、クライアントの HTTP の差分ソースを組む</summary>
    public async ValueTask InitializeAsync()
    {
        var server = await SyncFixtureTestServer.CreateAsync(Ct);
        _server = server;

        _remoteServer = await InProcessRemoteServer.StartAsync(
            services =>
            {
                // 同期エンドポイントが答える実体＝サーバー役の差分ソース
                services.AddSingleton(server.Sources.Orders);
                services.AddSingleton(server.Sources.Lines);
                services.AddSingleton(server.Sources.Notes);
                services.AddSingleton(server.Sources.Markers);

                // アップロード（既存の CRUD／保存エンドポイント）が使う面。版採番ラッパーを噛ませる
                services.AddScoped<ISyncOrderRemoteRepository>(
                    _ => new SyncTestOrderRemoteRepository(
                        server.Orders,
                        server.OrdersRaw,
                        server.OrderBlobs
                    )
                );
                services.AddScoped<ISyncOrderLineRemoteRepository>(
                    _ => new SyncTestOrderLineRemoteRepository(server.Lines)
                );
                services.AddScoped<ISyncNoteRemoteRepository>(_ => new SyncTestNoteRemoteRepository(
                    server.Notes
                ));
            },
            app =>
            {
                app.Use(CutBeforeResponseAsync);
                app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous);
            },
            Ct
        );

        _clientProvider = new ServiceCollection()
            .AddGeneratedHttpSyncSources(_remoteServer.BaseAddress(RemotePaths.DefaultPrefix))
            .BuildServiceProvider();
    }

    /// <summary>クライアント・Kestrel・サーバー役の一時 DB を破棄する</summary>
    public async ValueTask DisposeAsync()
    {
        _clientProvider?.Dispose();

        if (_remoteServer is not null)
        {
            await _remoteServer.DisposeAsync();
        }

        _server?.Dispose();
    }

    /// <summary>サーバー役へ注文とその明細を 1 件ずつ入れる（版はラッパーが採番する）</summary>
    private async Task SeedServerAsync(int orderId, string customer, int lineId, string product)
    {
        await _server!.Orders.InsertAsync(
            new SyncOrderEntity { OrderId = orderId, CustomerName = customer },
            Ct
        );
        await _server.Lines.InsertAsync(
            new SyncOrderLineEntity
            {
                LineId = lineId,
                OrderId = orderId,
                Product = product,
            },
            Ct
        );
    }

    /// <summary>
    /// アンカー（<c>byte[]</c>）が JSON の Base64 を往復し、サーバー側で版の比較に使われる
    /// </summary>
    /// <remarks>
    /// 版はバイト列なので、転送で 1 バイトでも崩れれば「アンカーより新しい行」の判定が静かにずれる。
    /// ここでは 1 行目の版をアンカーとして明示的に渡し、それより後の行だけが返ることで往復を確かめる
    /// （エンジン経由では「同期が成立した」ことしか見えず、アンカーが素通しされていても気づけない）。
    /// </remarks>
    [Fact(DisplayName = "[Sync/HTTP] アンカー（byte[]）が往復し、それより新しい行だけが返る")]
    public async Task Anchor_RoundTripsAsBase64()
    {
        await SeedServerAsync(1, "alice", 11, "widget");
        await SeedServerAsync(2, "bob", 12, "gadget");
        await SeedServerAsync(3, "carol", 13, "doodad");

        var all = await HttpOrderSource.GetChangesAsync(null, null, 10, Ct);
        all.Rows.Should().HaveCount(3);
        all.HasMore.Should().BeFalse("10 件要求して 3 件なら続きはない");

        var firstVersion = all.Rows[0].RowVer;
        firstVersion.Should().NotBeNull();

        var rest = await HttpOrderSource.GetChangesAsync(firstVersion, null, 10, Ct);

        rest.Rows.Should().HaveCount(2, "アンカーが崩れていれば 3 件（素通し）か 0 件になる");
        rest.Rows.Select(row => row.OrderId).Should().Equal([2, 3]);
    }

    /// <summary>満杯のバッチには「続きがある」が立ち、応答を通してクライアントへ届く</summary>
    [Fact(DisplayName = "[Sync/HTTP] 満杯のバッチは HasMore=true が応答に載って返る")]
    public async Task FullBatch_ReportsHasMoreOverTheWire()
    {
        await SeedServerAsync(1, "alice", 11, "widget");
        await SeedServerAsync(2, "bob", 12, "gadget");

        var batch = await HttpOrderSource.GetChangesAsync(null, null, 1, Ct);

        batch.Rows.Should().ContainSingle();
        batch.HasMore.Should().BeTrue("バッチが満杯なら続きがあり得る＝継続の根拠になる");
    }

    /// <summary>上限（ceiling）の取得はサーバーの答えをそのまま返す（本テスト構成では上限なし＝null）</summary>
    [Fact(DisplayName = "[Sync/HTTP] 上限の取得は null（上限なし）も含めて往復する")]
    public async Task ChangeCeiling_RoundTrips()
    {
        var ceiling = await HttpOrderSource.GetChangeCeilingAsync(Ct);

        ceiling
            .Should()
            .BeNull(
                "サーバー役は SQLite で未コミット書き込みの概念を持たないため上限なし。"
                    + "実 SQL Server の MIN_ACTIVE_ROWVERSION() は SyncSupportRemoteAdoSqlServerFixtureRuntimeTests が見る"
            );
    }

    /// <summary>キー全比較の入力（キーのみ）が HTTP 越しに全件返る</summary>
    [Fact(DisplayName = "[Sync/HTTP] 全キー取得が HTTP 越しに全件返る")]
    public async Task AllKeys_AreReturnedOverHttp()
    {
        await SeedServerAsync(1, "alice", 11, "widget");
        await SeedServerAsync(2, "bob", 12, "gadget");

        var keys = await HttpOrderSource.GetAllKeysAsync(Ct);

        keys.Should().BeEquivalentTo([1, 2]);
    }

    /// <summary>
    /// 0 以下のバッチサイズはサーバーが 400 として拒否し、クライアントは既存の分類で例外化する
    /// </summary>
    /// <remarks>
    /// 生成クライアント経由の同期では <c>SyncTable</c> が先に弾くため到達しないが、値は wire から来るので
    /// 手書きクライアントは送れてしまう。エンドポイントは「解釈できない要求」として 400 を返し、
    /// リモート面と同じ <see cref="RemoteRepositoryException"/> になる。
    /// </remarks>
    [Fact(DisplayName = "[Sync/HTTP] バッチサイズ 0 は 400 として拒否される")]
    public async Task NonPositiveBatchSize_IsRejectedAsBadRequest()
    {
        var act = async () => await HttpOrderSource.GetChangesAsync(null, null, 0, Ct);

        var exception = await act.Should().ThrowAsync<RemoteRepositoryException>();
        exception.Which.StatusCode.Should().Be(400);
    }

    /// <summary>
    /// 要求を記録し、<see cref="_cutRequest"/> に当たる要求では <c>RequestAborted</c> を取り消し済みのトークンへ差し替える
    /// （状態コードは設定しない）
    /// </summary>
    private async Task CutBeforeResponseAsync(HttpContext context, RequestDelegate next)
    {
        var request =
            $"{context.Request.Method} {context.Request.Path.Value![RemotePaths.DefaultPrefix.Length..]}";

        if (request == _cutRequest)
        {
            context.RequestAborted = new CancellationToken(canceled: true);
        }

        await next(context);
        _requests.Enqueue((request, context.Response.StatusCode, context.Response.HasStarted));
    }

    /// <summary>同期の 1 回が使う要求（方式ごと）と、その要求が送る行のキー（注文。サーバーから読む要求は null）</summary>
    /// <remarks>版なしの表（メモ）は、後勝ちの同期だけが読む。</remarks>
    public static TheoryData<SyncMode, string, string?> SyncRequests
    {
        get
        {
            var rows = new TheoryData<SyncMode, string, string?>();

            foreach (var mode in new[] { SyncMode.Versioned, SyncMode.LastWriteWins })
            {
                rows.Add(mode, "POST /SyncOrder/Insert", "1");
                rows.Add(mode, "PUT /SyncOrder/Attachment", "1");
                rows.Add(mode, "POST /SyncOrder/Update", "3");
                rows.Add(
                    mode,
                    mode == SyncMode.Versioned ? "POST /SyncOrder/Save" : "POST /SyncOrder/Delete",
                    "4"
                );
                rows.Add(mode, "POST /SyncOrder/GetById", null);
                rows.Add(mode, "GET /SyncOrder/Attachment", null);
                rows.Add(mode, "POST /SyncOrder/SyncCeiling", null);
                rows.Add(mode, "POST /SyncOrder/SyncChanges", null);
                rows.Add(mode, "POST /SyncOrder/SyncKeys", null);
                rows.Add(mode, "POST /SyncMarker/SyncChanges", null);
                rows.Add(mode, "POST /SyncMarker/SyncKeys", null);
                rows.Add(mode, "POST /SyncOrderLine/SyncChanges", null);
                rows.Add(mode, "POST /SyncOrderLine/SyncKeys", null);
            }

            rows.Add(SyncMode.LastWriteWins, "POST /SyncNote/SyncPage", null);
            rows.Add(SyncMode.LastWriteWins, "POST /SyncNote/SyncKeys", null);

            return rows;
        }
    }

    /// <summary>
    /// 応答の開始前に打ち切られ、誰も状態コードを設定しない 200 は、同期のどの要求でも同期の失敗になり、送る行の未送信の印と
    /// 表の再開点が動かず、次の同期が両側をそろえる
    /// </summary>
    /// <remarks>
    /// 送れたと読むと未送信の印が消えて利用者の変更が失われ、読み終えたと読むと再開点が進んで行が降りてこない。Versioned の blob の
    /// 取得だけは、行を確定して再開点を進めた後に走るので、再開点の代わりに写し待ちの印が残ることを見る。
    /// </remarks>
    [Theory(
        DisplayName = "[Sync/HTTP] 打ち切り: 応答の開始前に打ち切られた本文の無い 200 では、同期が失敗し、未送信の印と再開点が動かない"
    )]
    [MemberData(nameof(SyncRequests))]
    public async Task CutBeforeResponse_FailsTheSyncAndKeepsItsMarks(
        SyncMode mode,
        string request,
        string? sentKey
    )
    {
        var table = TableOf(request);
        using var device = await DeviceWithWorkOnBothSidesAsync();
        var anchor = await AnchorAsync(device, table);
        _cutRequest = request;

        var act = () => device.Engine.SyncAsync(WithBlobs(mode), Ct);

        await act.Should().ThrowAsync<RemoteRepositoryException>();

        if (sentKey is not null)
        {
            (await device.ReadUnsentAsync(Ct))
                .Should()
                .Contain(row => row.Table == table && row.KeyText == sentKey);
        }

        _requests
            .Where(entry => entry.Request == request)
            .Should()
            .Contain((request, StatusCodes.Status200OK, false));

        if (mode == SyncMode.Versioned && request == "GET /SyncOrder/Attachment")
        {
            (
                await device.Local.ScalarOutsideAsync(
                    "SELECT blob_owed FROM quicker_sync_row WHERE table_name = 'sync_orders' AND \"key\" = 2",
                    Ct
                )
            )
                .Should()
                .Be("Attachment", "行を確定して再開点を進めても、写していない blob の列が残る");
        }
        else
        {
            (await AnchorAsync(device, table)).Should().Be(anchor);
        }

        _cutRequest = null;
        await device.Engine.SyncAsync(WithBlobs(mode), Ct);
        await ShouldBeSettledAsync(device);
    }

    /// <summary>打ち切りの行が、同期の 1 回が使う要求をすべて持つ</summary>
    [Theory(DisplayName = "[Sync/HTTP] 打ち切り: 行の表が、同期の 1 回が使う要求とちょうど同じ")]
    [InlineData(SyncMode.Versioned)]
    [InlineData(SyncMode.LastWriteWins)]
    public async Task CutRows_CoverEveryRequestOfASync(SyncMode mode)
    {
        using var device = await DeviceWithWorkOnBothSidesAsync();
        _requests.Clear();

        await device.Engine.SyncAsync(WithBlobs(mode), Ct);

        await ShouldBeSettledAsync(device);
        SyncRequests
            .Where(row => row.Data.Item1 == mode)
            .Select(row => row.Data.Item2)
            .Should()
            .BeEquivalentTo(_requests.Select(entry => entry.Request).Distinct());
    }

    /// <summary>除外した blob も運ぶ同期のオプション</summary>
    private static SyncOptions WithBlobs(SyncMode mode) =>
        new() { Mode = mode, IncludeUnboundedBinary = true };

    /// <summary>要求が読み書きする表の名前</summary>
    private static string TableOf(string request) =>
        request.Split('/')[1] switch
        {
            "SyncOrder" => "sync_orders",
            "SyncOrderLine" => "sync_order_lines",
            "SyncMarker" => "sync_markers",
            "SyncNote" => "sync_notes",
            var other => throw new ArgumentOutOfRangeException(nameof(request), other, null),
        };

    /// <summary>
    /// 1 回同期した後に、端末で注文を足し（1。blob つき）・直し（3）・消し（4）、サーバーで注文と明細とメモを足した（2。注文は blob つき）
    /// 端末を作る
    /// </summary>
    private async Task<SyncFixtureEngineDevice> DeviceWithWorkOnBothSidesAsync()
    {
        await SeedServerAsync(3, "carol", 13, "doodad");
        await _server!.Orders.InsertAsync(
            new SyncOrderEntity { OrderId = 4, CustomerName = "dave" },
            Ct
        );
        var device = await SyncFixtureEngineDevice.CreateAsync(
            SyncFixtureServerSources.Resolve(_clientProvider!),
            Ct
        );
        await device.Engine.SyncAsync(WithBlobs(SyncMode.Versioned), Ct);

        await device.Orders.InsertAsync(
            new SyncOrderEntity { OrderId = 1, CustomerName = "alice" },
            Ct
        );
        await device.Orders.WriteAttachmentAsync(1, new MemoryStream([1, 1]), 2, Ct);
        var edited = (await device.Orders.GetByIdAsync(3, Ct))!;
        edited.CustomerName = "carol+";
        await device.Orders.UpdateAsync(edited, cancellationToken: Ct);
        await device.Orders.DeleteAsync(4, Ct);

        await SeedServerAsync(2, "bob", 12, "gadget");
        await _server.OrderBlobs.WriteUnboundedBinaryAsync(
            "Attachment",
            2,
            new MemoryStream([2, 2]),
            2,
            Ct
        );
        await _server.Notes.InsertAsync(new SyncNoteEntity { NoteId = 22, OrderId = 2 }, Ct);

        return device;
    }

    /// <summary>表の再開点（16 進。まだ無ければ空）</summary>
    private static async Task<string> AnchorAsync(SyncFixtureEngineDevice device, string table) =>
        (string?)
            await device.Local.ScalarOutsideAsync(
                $"SELECT hex(anchor) FROM quicker_sync_table WHERE table_name = '{table}'",
                Ct
            )
        ?? "";

    /// <summary>端末とサーバーの注文と blob が同じで、未送信の行が無い</summary>
    private async Task ShouldBeSettledAsync(SyncFixtureEngineDevice device)
    {
        (await device.ReadUnsentAsync(Ct)).Should().BeEmpty();

        foreach (var orders in new[] { _server!.OrdersRaw, device.Orders })
        {
            (await orders.GetAllAsync(Ct))
                .Select(row => $"{row.OrderId}:{row.CustomerName}")
                .Should()
                .BeEquivalentTo(["1:alice", "2:bob", "3:carol+"]);

            foreach (var id in new[] { 1, 2 })
            {
                using var content = new MemoryStream();
                (await orders.ReadAttachmentAsync(id, content, Ct)).Should().BeTrue();
                content.ToArray().Should().Equal([(byte)id, (byte)id]);
            }
        }

        (await device.Lines.GetByIdAsync(12, Ct)).Should().NotBeNull();
    }

    /// <summary>
    /// サーバーが居なければ、同期はリモート面のどの操作とも同じ形（<see cref="HttpRequestException"/>）で失敗する
    /// </summary>
    /// <remarks>
    /// 接続そのものが張れない失敗は応答を持たないため <see cref="RemoteError"/> による分類の対象外で、
    /// 生成クライアントは HttpClient の例外をそのまま通す（GetById 等と同じ挙動＝同期だけの特別扱いはない）。端末は新しいエンジン
    /// （<see cref="SyncFixtureEngineDevice"/>・HTTP の差分ソース）で、エンジンもその例外を包まずに伝える。
    /// </remarks>
    [Fact(
        DisplayName = "[Sync/HTTP] サーバー不在では HTTP 例外がそのまま伝わる（分類は既存と同じ）"
    )]
    public async Task ServerDown_SurfacesAsHttpRequestException()
    {
        using var device = await SyncFixtureEngineDevice.CreateAsync(
            SyncFixtureServerSources.Resolve(_clientProvider!),
            Ct
        );
        await _remoteServer!.StopAsync(Ct);

        var act = async () => await device.Engine.SyncAsync(null, Ct);

        await act.Should().ThrowAsync<HttpRequestException>();
    }
}
