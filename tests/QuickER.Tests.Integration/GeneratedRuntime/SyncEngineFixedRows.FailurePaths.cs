using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 同期のエンジンが失敗の途中で取る道の行：断られた書き込みの理由の照会が時間切れになる・書いた直後にサーバーで消えた行の版の
/// 読み戻し・塊の Force の洗い替えで捨てる行が行とキーの取得の間に消える・写し待ちの blob の読み取りが失敗する・サーバーへの
/// 書き込みと取得がサーバーに届かなかったか答えを失った失敗の報告（<c>RemoteConnectivity.IsUnreachable</c> の答え）
/// </summary>
internal static partial class SyncEngineFixedRows
{
    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> FailurePathRows() =>
        [
            Row(
                "refused-write-explanation-lookup-timeout-is-aggregated-with-write-failure",
                "サーバーへの書き込みが失敗し、断られた理由の照会が呼び出し側の取り消しでない取り消し（HttpClient の時間切れの形）で"
                    + "失敗すると、同期は取り消しとして抜けず、書き込みの失敗と照会の失敗をまとめた AggregateException で終わる",
                RefusedWriteLookupTimeoutAsync
            ),
            Row(
                "blob-upload-then-row-deleted-on-server-leaves-change-unsent-and-next-sync-reports-missing",
                "blob を送った直後（版の読み戻しの前）にサーバーで行が消えると、同期は例外にならずにその行を未送信のまま残し、"
                    + "次の同期が MissingOnServer の競合で報告する",
                BlobUploadThenRowDeletedAsync
            ),
            .. new[] { (false, "keep-blobs"), (true, "discard-blobs") }.Select(shape =>
                Row(
                    $"chunk-refresh-force-discard-gone-between-rows-and-keys-counted-once-{shape.Item2}",
                    "塊ごとに確定する Force の洗い替えで、捨てる行の行を取った後・キーを取る前にサーバーでその行が消えても、"
                        + $"捨てた数はその行を 1 回だけ数える（{(shape.Item1 ? "blob を捨てる" : "blob を運ぶ")}洗い替え）",
                    (h, ct) => ChunkRefreshDiscardGoneBetweenRowsAndKeysAsync(h, shape.Item1, ct)
                )
            ),
            Row(
                "refresh-force-second-fetch-does-not-count-unplaced-discard-as-unsent",
                "Force の洗い替えの 1 回目の取得で、捨てる行が親の無い行として保留になり（取得の途中にサーバーが新しいフォルダーを"
                    + "作って品目を移す）、ほかに未送信が無いと、保留を取り直す 2 回目の取得はその捨てる行を未送信に数えず、塊の道を通る",
                RefreshSecondFetchUnplacedDiscardAsync
            ),
            Row(
                "owed-blob-copy-read-failure-closes-temporary-file",
                "降ろした行の写し待ちの blob を読む途中でサーバーの読み取りが失敗すると、同期は例外で終わり、作った一時ファイルは"
                    + "閉じられて残らない",
                OwedBlobCopyReadFailureAsync
            ),
            Row(
                "server-row-write-outcome-unknown-ends-with-inner-unreachable-failure-and-keeps-change-unsent",
                "サーバーへの行の書き込みが答えを失った書き込みの包み（内側は HttpClient の時間切れの形の取り消し）で失敗し、断られた"
                    + "理由の照会が通ると、同期は包みをほどいた内側の例外で終わり、IsUnreachable は真。行は未送信のまま残り、"
                    + "失敗を外した次の同期で競合なしに上がる",
                (h, ct) => OutcomeUnknownWriteAsync(h, blob: false, ct),
                UnreachableOutcomeTag()
            ),
            Row(
                "server-blob-write-outcome-unknown-ends-with-inner-unreachable-failure-and-keeps-change-unsent",
                "サーバーへの無制限バイナリ列の書き込みが答えを失った書き込みの包み（内側は HttpClient の時間切れの形の取り消し）で"
                    + "失敗すると、同期は包みをほどいた内側の例外で終わり、IsUnreachable は真。行は未送信のまま残り、失敗を外した"
                    + "次の同期で競合なしに行と blob が上がる",
                (h, ct) => OutcomeUnknownWriteAsync(h, blob: true, ct),
                UnreachableOutcomeTag()
            ),
            Row(
                "server-row-write-and-lookup-connection-failures-end-with-unreachable-aggregate",
                "サーバーへの行の書き込みと断られた理由の照会がどちらも接続できない HttpRequestException（ConnectionError）で"
                    + "失敗すると、同期は 2 つをまとめた AggregateException で終わり、IsUnreachable は真。行は未送信のまま残る",
                ConnectionFailedWriteAndLookupAsync,
                UnreachableOutcomeTag()
            ),
            Row(
                "server-fetch-response-ended-ends-with-unreachable-failure-and-leaves-device-as-before",
                "サーバーからの取得が応答の途中で切れた HttpRequestException（ResponseEnded）で失敗すると、同期はその例外のまま"
                    + "終わり、IsUnreachable は真。端末の行・行の状態の表・再開点は同期の前のまま残り、次の同期で変更が降りる",
                ResponseEndedFetchAsync,
                UnreachableOutcomeTag()
            ),
            Row(
                "server-row-write-500-unexplained-ends-with-it-and-is-not-unreachable",
                "サーバーへの行の書き込みがサーバーの答えた 500（RemoteRepositoryException）で失敗し、断られた理由の照会が説明"
                    + "しないと、同期はその 500 のまま終わり、IsUnreachable は偽（対照）。行は未送信のまま残る",
                ServerErrorWriteAsync,
                UnreachableOutcomeTag()
            ),
        ];

    /// <summary>届かなかった失敗の報告の行の札（区切り remote-unreachable-outcome の新しい機能）</summary>
    private static RowTag UnreachableOutcomeTag() =>
        RowTag.Reason(
            RowTagKind.NewFeature,
            "区切り remote-unreachable-outcome：同期はサーバーへの書き込みの答えを失った包みをほどいて内側の失敗を出し、"
                + "RemoteConnectivity.IsUnreachable が届かなかった失敗かを答える"
        );

    /// <summary>HttpClient の時間切れの形の取り消し（内側に <see cref="TimeoutException"/>）</summary>
    private static TaskCanceledException HttpClientTimeout() =>
        new(
            "The request was canceled due to the configured HttpClient.Timeout elapsing.",
            new TimeoutException("The operation was canceled.")
        );

    /// <summary>
    /// サーバーとそろえた品目 11 を端末で編集する（<paramref name="blob"/> なら題名と blob、そうでなければ題名だけ。届かなかった
    /// 失敗の報告の行の準備）
    /// </summary>
    private static async Task EditSyncedItemAsync(
        SyncEngineFixedHarness h,
        bool blob,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));
        await h.Server.Items.InsertAsync(
            new ModelItemEntity
            {
                ItemId = 11,
                FolderId = 1,
                Code = "c-11",
                Title = "t11",
                Payload = [0x0A],
            },
            ct
        );
        await h.SyncAsync(blob ? WithBlobs : WithoutBlobs, ct);
        await h.ExecuteLocalAsync(
            blob
                ? "UPDATE model_items SET title = 'local', payload = x'0A0B' WHERE item_id = 11"
                : "UPDATE model_items SET title = 'local' WHERE item_id = 11",
            ct
        );
    }

    /// <summary>
    /// 答えを失った書き込みの包みで行か blob の書き込みが失敗する（<see cref="FailurePathRows"/>）：同期は包みの内側の例外で
    /// 終わり、行は未送信のまま残って、失敗を外した次の同期で上がる
    /// </summary>
    private static async Task OutcomeUnknownWriteAsync(
        SyncEngineFixedHarness h,
        bool blob,
        CancellationToken ct
    )
    {
        await EditSyncedItemAsync(h, blob, ct);
        var options = blob ? WithBlobs : WithoutBlobs;
        WriteOutcomeUnknownException? wrapper = null;

        if (blob)
        {
            // 行の書き込みは通り、blob の書き込みが答えを失う
            h.Faults.ServerFaultException = kind =>
                kind == ModelFaultKind.BlobUpload
                    ? wrapper = new WriteOutcomeUnknownException(
                        "UploadBinary",
                        HttpClientTimeout()
                    )
                    : null;
            h.Faults.Arm(ModelFaultKind.BlobUpload, ModelActor.Device1);
        }
        else
        {
            h.Faults.ServerWriteFailure = (type, key) =>
                type == typeof(ModelItemEntity) && key is 11
                    ? wrapper = new WriteOutcomeUnknownException("Update", HttpClientTimeout())
                    : null;
        }

        Exception? thrown;

        try
        {
            thrown = await Record.ExceptionAsync(() => h.SyncAsync(options, ct));
        }
        finally
        {
            h.Faults.ServerFaultException = null;
            h.Faults.ServerWriteFailure = null;
        }

        wrapper.Should().NotBeNull("失敗の注入が品目 11 の書き込みに当たった（前提）");
        thrown
            .Should()
            .BeSameAs(
                wrapper!.InnerException,
                $"同期は包みをほどいた内側の例外で終わる（例外：{thrown?.GetType().Name}: {thrown?.Message}）"
            );
        RemoteConnectivity
            .IsUnreachable(thrown!)
            .Should()
            .BeTrue("答えを失った内側の失敗は届かなかった失敗");
        (await DirtyCountAsync(h, ct)).Should().Be("1", "品目 11 は未送信のまま残る");

        var next = await h.SyncAsync(options, ct);

        next.Conflicts.Should().BeEmpty("失敗を外した次の同期は競合を報告しない");
        (await DirtyCountAsync(h, ct)).Should().Be("0", "次の同期で品目 11 が上がる");
        var server = (await h.ReadServerAsync(ct)).Items[11];
        server.Title.Should().Be("local", "端末の編集がサーバーへ上がる");

        if (blob)
        {
            server
                .PayloadHex.Should()
                .Be(
                    (await h.ReadLocalAsync(ct)).Items[11].PayloadHex,
                    "端末の blob がサーバーへ上がる"
                );
        }
    }

    /// <summary>
    /// 行の書き込みと断られた理由の照会がどちらも接続できない失敗で終わる（<see cref="FailurePathRows"/>）
    /// </summary>
    private static async Task ConnectionFailedWriteAndLookupAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await EditSyncedItemAsync(h, blob: false, ct);
        HttpRequestException? write = null;
        HttpRequestException? lookup = null;
        h.Faults.ServerWriteFailure = (type, key) =>
            type == typeof(ModelItemEntity) && key is 11
                ? write = new HttpRequestException(
                    HttpRequestError.ConnectionError,
                    "The write could not connect."
                )
                : null;
        h.Faults.FailNextServerRead(() =>
            lookup = new HttpRequestException(
                HttpRequestError.ConnectionError,
                "The lookup could not connect."
            )
        );

        Exception? thrown;

        try
        {
            thrown = await Record.ExceptionAsync(() => h.SyncAsync(WithoutBlobs, ct));
        }
        finally
        {
            h.Faults.ServerWriteFailure = null;
        }

        write.Should().NotBeNull("書き込みの失敗が品目 11 に当たった（前提）");
        lookup.Should().NotBeNull("理由の照会の読み取りが失敗した（前提）");
        var aggregate = thrown
            .Should()
            .BeOfType<AggregateException>(
                $"書き込みの失敗と照会の失敗をまとめる（例外：{thrown?.GetType().Name}: {thrown?.Message}）"
            )
            .Subject;
        aggregate.InnerExceptions.Should().HaveCount(2, "書き込みの失敗と照会の失敗の 2 つ");
        aggregate.InnerExceptions[0].Should().BeSameAs(write, "書き込みの失敗をそのまま運ぶ");
        aggregate.InnerExceptions[1].Should().BeSameAs(lookup, "照会の失敗をそのまま運ぶ");
        RemoteConnectivity
            .IsUnreachable(thrown!)
            .Should()
            .BeTrue("中の失敗がどれも接続できない失敗の AggregateException は届かなかった失敗");
        (await DirtyCountAsync(h, ct)).Should().Be("1", "品目 11 は未送信のまま残る");
    }

    /// <summary>
    /// サーバーからの取得が応答の途中で切れる（<see cref="FailurePathRows"/>）：フォルダー 1 をそろえた後にサーバーがフォルダー 2 を
    /// 作り、次の同期のフォルダーの最初の取得が失敗する
    /// </summary>
    private static async Task ResponseEndedFetchAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));
        await h.SyncAsync(WithoutBlobs, ct);
        await InsertServerFoldersAsync(h, ct, (2, null, "f2"));

        var localBefore = Describe(await h.ReadLocalAsync(ct));
        var stateBefore = await h.ReadStateTablesAsync(ct);
        HttpRequestException? failure = null;
        var engine = h.CreateEngine(call =>
        {
            if (
                failure is null
                && call.Table == ModelTables.Folders
                && call.Call == SyncEngineSourceCall.RowsBefore
            )
            {
                failure = new HttpRequestException(
                    HttpRequestError.ResponseEnded,
                    "The response ended prematurely."
                );

                throw failure;
            }

            return Task.CompletedTask;
        });

        var thrown = await Record.ExceptionAsync(() => h.SyncAsync(WithoutBlobs, ct, engine));

        failure.Should().NotBeNull("フォルダーの取得の失敗が当たった（前提）");
        thrown
            .Should()
            .BeSameAs(
                failure,
                $"同期は取得の失敗のまま終わる（例外：{thrown?.GetType().Name}: {thrown?.Message}）"
            );
        RemoteConnectivity
            .IsUnreachable(thrown!)
            .Should()
            .BeTrue("応答の途中で切れた取得は届かなかった失敗");
        Describe(await h.ReadLocalAsync(ct))
            .Should()
            .Be(localBefore, "端末の行は同期の前のまま（フォルダー 2 は無い）");
        (await h.ReadStateTablesAsync(ct))
            .Should()
            .Equal(stateBefore, "未送信・行の状態の表・再開点は同期の前のまま");

        await h.SyncAsync(WithoutBlobs, ct);

        (await h.ReadLocalAsync(ct))
            .Folders.Keys.Order()
            .Should()
            .Equal([1, 2], "次の同期でフォルダー 2 が降りる");
    }

    /// <summary>
    /// 行の書き込みがサーバーの答えた 500 で失敗し、断られた理由の照会が説明しない（<see cref="FailurePathRows"/>・対照）
    /// </summary>
    private static async Task ServerErrorWriteAsync(SyncEngineFixedHarness h, CancellationToken ct)
    {
        await EditSyncedItemAsync(h, blob: false, ct);
        RemoteRepositoryException? failure = null;
        h.Faults.ServerWriteFailure = (type, key) =>
            type == typeof(ModelItemEntity) && key is 11
                ? failure = new RemoteRepositoryException(500, "Internal Server Error")
                : null;

        Exception? thrown;

        try
        {
            thrown = await Record.ExceptionAsync(() => h.SyncAsync(WithoutBlobs, ct));
        }
        finally
        {
            h.Faults.ServerWriteFailure = null;
        }

        failure.Should().NotBeNull("書き込みの失敗が品目 11 に当たった（前提）");
        thrown
            .Should()
            .BeSameAs(
                failure,
                $"説明のつかない 500 はそのまま投げ直す（例外：{thrown?.GetType().Name}: {thrown?.Message}）"
            );
        RemoteConnectivity
            .IsUnreachable(thrown!)
            .Should()
            .BeFalse("サーバーが答えた 500 は届かなかった失敗でない");
        (await DirtyCountAsync(h, ct)).Should().Be("1", "品目 11 は未送信のまま残る");
    }

    /// <summary>断られた書き込みの理由の照会が時間切れになる（<see cref="FailurePathRows"/>）</summary>
    private static async Task RefusedWriteLookupTimeoutAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));
        await h.Server.Items.InsertAsync(
            new ModelItemEntity
            {
                ItemId = 11,
                FolderId = 1,
                Code = "c-11",
                Title = "t11",
                Payload = [0x0A],
            },
            ct
        );
        await h.SyncAsync(WithoutBlobs, ct);
        await h.ExecuteLocalAsync("UPDATE model_items SET title = 'local' WHERE item_id = 11", ct);

        // 書き込みは注入した失敗で断られ、理由の照会の最初の読み取りは時間切れの形の取り消しで失敗する
        h.Faults.Arm(ModelFaultKind.ServerWrite, ModelActor.Device1);
        h.Faults.FailNextServerRead(() => new TaskCanceledException("The lookup timed out."));

        var thrown = await Record.ExceptionAsync(() => h.SyncAsync(WithoutBlobs, ct));

        thrown
            .Should()
            .BeOfType<AggregateException>(
                $"照会の時間切れは取り消しとして抜けない（例外：{thrown?.GetType().Name}: {thrown?.Message}）"
            )
            .Which.InnerExceptions.Select(inner => inner.GetType())
            .Should()
            .Equal(
                [typeof(InjectedFaultException), typeof(TaskCanceledException)],
                "書き込みの失敗と照会の失敗の両方を運ぶ"
            );
    }

    /// <summary>blob を送った直後にサーバーで行が消える（<see cref="FailurePathRows"/>）</summary>
    private static async Task BlobUploadThenRowDeletedAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));
        await h.Server.Items.InsertAsync(
            new ModelItemEntity
            {
                ItemId = 11,
                FolderId = 1,
                Code = "c-11",
                Title = "t11",
                Payload = [0x0A],
            },
            ct
        );
        await h.SyncAsync(WithBlobs, ct);
        await h.ExecuteLocalAsync(
            "UPDATE model_items SET title = 'local', payload = x'0A0B' WHERE item_id = 11",
            ct
        );

        var deleted = false;
        h.Faults.AfterBlobUpload = async id =>
        {
            if (id == 11 && !deleted)
            {
                deleted = true;
                (await h.Server.Items.DeleteAsync(11, ct)).Should().BeTrue();
            }
        };

        SyncResult? first = null;

        try
        {
            var thrown = await Record.ExceptionAsync(async () =>
                first = await h.SyncAsync(WithBlobs, ct)
            );
            thrown
                .Should()
                .BeNull(
                    $"書いた直後に消えた行の読み戻しで止まらない（例外：{thrown?.GetType().Name}: {thrown?.Message}）"
                );
        }
        finally
        {
            h.Faults.AfterBlobUpload = null;
        }

        deleted.Should().BeTrue("blob を送った直後に行を消した");
        first!.Conflicts.Should().BeEmpty("その実行は競合を報告しない");

        var second = await h.SyncAsync(WithBlobs, ct);
        second
            .Conflicts.Select(conflict =>
                $"{conflict.TableName}/{conflict.KeyText}/{conflict.Reason}"
            )
            .Should()
            .Equal(
                [$"{ModelTables.Items}/11/{SyncConflictReason.MissingOnServer}"],
                "未送信のまま残った行を、次の同期がサーバーに無い行として報告する"
            );
    }

    /// <summary>
    /// 塊の Force の洗い替えで捨てる行が行とキーの取得の間に消える（<see cref="FailurePathRows"/>）：品目 11 を端末で編集し、
    /// 品目の行を取った後・キーを取る前にサーバーが品目 11 を消す
    /// </summary>
    private static async Task ChunkRefreshDiscardGoneBetweenRowsAndKeysAsync(
        SyncEngineFixedHarness h,
        bool discardBlobs,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));

        foreach (var key in new[] { 11, 12, 13 })
        {
            await h.Server.Items.InsertAsync(
                new ModelItemEntity
                {
                    ItemId = key,
                    FolderId = 1,
                    Code = $"c-{key}",
                    Title = $"t{key}",
                    Payload = [0x0A, (byte)key],
                },
                ct
            );
        }

        await h.SyncAsync(WithoutBlobs, ct);
        await h.ExecuteLocalAsync("UPDATE model_items SET title = 'local' WHERE item_id = 11", ct);

        var deleted = false;
        var routes = new List<SyncDownloadRoute>();
        var engine = SmallChunks(
            h.CreateEngine(async call =>
            {
                if (
                    !deleted
                    && call.Table == ModelTables.Items
                    && call.Call == SyncEngineSourceCall.KeysBefore
                )
                {
                    deleted = true;
                    (await h.Server.Items.DeleteAsync(11, ct)).Should().BeTrue();
                }
            })
        );
        engine.DownloadRouteObserved = routes.Add;

        var refreshed = await h.RefreshAsync(
            discardBlobs
                ? new SyncRefreshOptions { Force = true, DiscardLocalUnboundedBinaries = true }
                : new SyncRefreshOptions { Force = true, IncludeUnboundedBinary = true },
            ct,
            engine
        );

        var observed = $"道={string.Join(",", routes)}／捨てた数={refreshed.DiscardedChanges}";
        deleted.Should().BeTrue(observed);
        routes.Should().Contain(SyncDownloadRoute.Chunked, observed);
        refreshed.DiscardedChanges.Should().Be(1, "捨てた行は品目 11 の 1 つ（" + observed + "）");
    }

    /// <summary>
    /// 洗い替えの 2 回目の取得の未送信の数え方（<see cref="FailurePathRows"/>）：端末が品目 11 を編集し、Force の洗い替えのフォルダーの
    /// 取得の後・品目の取得の前に、サーバーがフォルダー 2 を作って品目 11 を移す（1 回目の取得では品目 11 の親が無いので保留＝置けない
    /// 捨てる行）。移した後に品目 12・13 も書き直して品目 11 より後の版にするので、2 回目の取得は保留の行の手前から閾値（2 行）を超える行を取り直す
    /// </summary>
    private static async Task RefreshSecondFetchUnplacedDiscardAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));

        foreach (var key in new[] { 11, 12, 13, 14 })
        {
            await h.Server.Items.InsertAsync(
                new ModelItemEntity
                {
                    ItemId = key,
                    FolderId = 1,
                    Code = $"c-{key}",
                    Title = $"t{key}",
                    Payload = [0x0A, (byte)key],
                },
                ct
            );
        }

        await h.SyncAsync(WithoutBlobs, ct);
        await h.ExecuteLocalAsync("UPDATE model_items SET title = 'local' WHERE item_id = 11", ct);

        var moved = false;
        var routes = new List<SyncDownloadRoute>();
        var engine = SmallChunks(
            h.CreateEngine(async call =>
            {
                if (
                    !moved
                    && call.Table == ModelTables.Items
                    && call.Call == SyncEngineSourceCall.RowsBefore
                )
                {
                    moved = true;
                    await InsertServerFoldersAsync(h, ct, (2, null, "f2"));
                    var item = (await h.Server.Items.GetByIdAsync(11, ct))!;
                    item.FolderId = 2;
                    (await h.Server.Items.UpdateAsync(item, cancellationToken: ct))
                        .Should()
                        .BeTrue();

                    // 品目 12・13 を品目 11 より後の版にする（2 回目の取得が保留の行の手前から取り直す行を閾値より多くする）
                    foreach (var key in new[] { 12, 13 })
                    {
                        var later = (await h.Server.Items.GetByIdAsync(key, ct))!;
                        later.Title = $"t{key}-server";
                        (await h.Server.Items.UpdateAsync(later, cancellationToken: ct))
                            .Should()
                            .BeTrue();
                    }
                }
            })
        );
        engine.DownloadRouteObserved = routes.Add;

        var thrown = await Record.ExceptionAsync(() =>
            h.RefreshAsync(
                new SyncRefreshOptions { Force = true, IncludeUnboundedBinary = true },
                ct,
                engine
            )
        );

        var observed =
            $"例外={thrown?.GetType().Name}: {thrown?.Message}／道={string.Join(",", routes)}／移した={moved}";
        moved.Should().BeTrue(observed);
        routes.Should().HaveCount(2, "保留があるので 2 回取得する（" + observed + "）");
        routes[^1]
            .Should()
            .Be(
                SyncDownloadRoute.Chunked,
                "置けなかった捨てる行は 2 回目の取得の未送信に数えない（" + observed + "）"
            );
    }

    /// <summary>写し待ちの blob の読み取りが失敗する（<see cref="FailurePathRows"/>）</summary>
    private static async Task OwedBlobCopyReadFailureAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await InsertServerFoldersAsync(h, ct, (1, null, "f1"));
        await h.Server.Items.InsertAsync(
            new ModelItemEntity
            {
                ItemId = 11,
                FolderId = 1,
                Code = "c-11",
                Title = "t11",
                Payload = [0x0A, 0x0B],
            },
            ct
        );

        using var temp = new TestTempFolder();
        var engine = h.CreateEngine();
        engine.TemporaryFileFolder = temp.Path;
        h.Faults.Arm(ModelFaultKind.BlobDownload, ModelActor.Device1);

        var thrown = await Record.ExceptionAsync(() => h.SyncAsync(WithBlobs, ct, engine));

        InjectedFaultException
            .IsInjected(thrown)
            .Should()
            .BeTrue($"blob の読み取りの失敗で終わる（例外：{thrown?.Message}）");
        Directory
            .GetFiles(temp.Path)
            .Should()
            .BeEmpty(
                "読み取りが失敗した一時ファイルも閉じられて消える（閉じれば消える一時ファイル）"
            );
    }
}
