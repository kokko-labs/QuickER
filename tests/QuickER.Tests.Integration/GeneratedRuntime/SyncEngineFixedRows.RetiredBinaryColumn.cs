using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.GeneratedSyncFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 表「新しいエンジンの決まった形の行」のうち、端末の行の状態の表が、今の生成物の知らない除外列の名前を持つ形の行
/// </summary>
/// <remarks>
/// <para>
/// 写し待ち（<c>blob_owed</c>）と端末が書いた列（<c>blob_columns</c>）は、列の名前のまま端末の DB に残る。図から列を消した・改名した・
/// 除外列でなくなった生成物へ入れ替えると、残った名前は今の一覧に無い。サーバーの読み書きの口は一覧に無い名前を断るので、
/// そのまま渡すと同期が毎回止まり、端末の側から抜け出す手が無い。
/// </para>
/// <para>
/// 軸は、残った欄（写し待ち・端末が書いた列・動いた行の写し待ち）× 今の一覧にある列の写し待ちと並ぶか。どの行も、blob を運ぶ同期が
/// 2 回続けて終わり、知らない名前が残らず、並んだ今の列の blob は届くことを見る。
/// </para>
/// <para>
/// 除外列が 1 つも無くなった表は、写し待ちを写す段が表ごと飛ばすので、名前は残り続ける。残っても何も変えないことを、起きること
/// （更新・競合・削除・洗い替え）ごとに、名前の残っていない端末と同じ結果になることで見る。
/// </para>
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    /// <summary>今の生成物の一覧に無い列の名前（前の生成物の除外列）</summary>
    private const string RetiredBinaryColumn = "RetiredScan";

    /// <summary>知らない名前が残る欄</summary>
    private enum RetiredColumnPlace
    {
        /// <summary>写し待ち（サーバーから降ろし終えていない）</summary>
        Owed,

        /// <summary>写し待ちで、写す元が別のキー（主キーを変えた行）</summary>
        MovedOwed,

        /// <summary>端末が書いた列（送る印つき）</summary>
        Written,
    }

    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> RetiredBinaryColumnRows() =>
        from place in Enum.GetValues<RetiredColumnPlace>()
        from withCurrent in new[] { false, true }
        select Row(
            $"retired-binary-column-{(place switch { RetiredColumnPlace.Owed => "owed", RetiredColumnPlace.MovedOwed => "moved-owed", _ => "written" })}"
                + (withCurrent ? "-with-current-column" : "-alone"),
            $"行の状態の表の {place} の欄に、今の生成物に無い除外列の名前が"
                + (withCurrent ? "今の除外列と並んで" : "だけ")
                + "残る端末でも、blob を運ぶ同期は止まらず、知らない名前は残らない"
                + (withCurrent ? "。今の除外列の blob は届く" : ""),
            (_, ct) => RetiredBinaryColumnAsync(place, withCurrent, ct),
            RowTag.Ledger("computed-unbounded-binary-not-synced")
        );

    /// <summary>除外列が 1 つも無くなった表で、残った名前のそばで起きること</summary>
    private enum RetiredColumnEvent
    {
        /// <summary>端末の更新</summary>
        DeviceEdit,

        /// <summary>サーバーの更新</summary>
        ServerEdit,

        /// <summary>両方の更新（競合）</summary>
        BothEdit,

        /// <summary>端末の削除</summary>
        DeviceDelete,

        /// <summary>サーバーの削除</summary>
        ServerDelete,

        /// <summary>サーバーの更新の後の洗い替え</summary>
        Refresh,

        /// <summary>端末の変更を捨てる洗い替え</summary>
        ForcedRefresh,
    }

    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> RetiredBinaryColumnTableRows() =>
        from change in Enum.GetValues<RetiredColumnEvent>()
        select Row(
            $"retired-binary-column-none-left-{(change switch
            {
                RetiredColumnEvent.DeviceEdit => "device-edit",
                RetiredColumnEvent.ServerEdit => "server-edit",
                RetiredColumnEvent.BothEdit => "both-edit",
                RetiredColumnEvent.DeviceDelete => "device-delete",
                RetiredColumnEvent.ServerDelete => "server-delete",
                RetiredColumnEvent.Refresh => "refresh",
                _ => "forced-refresh",
            })}",
            $"除外列が 1 つも無くなった表の行に前の除外列の名前が残っていても、{change} の結果・競合・端末とサーバーの行・未送信は、残っていない端末と同じになる",
            (_, ct) => RetiredBinaryColumnTableAsync(change, ct),
            RowTag.Ledger("computed-unbounded-binary-not-synced")
        );

    private static async Task RetiredBinaryColumnTableAsync(
        RetiredColumnEvent change,
        CancellationToken ct
    )
    {
        var (control, _) = await RunRetiredTableAsync(change, leftover: false, ct);
        var (outcome, left) = await RunRetiredTableAsync(change, leftover: true, ct);

        outcome.Should().Be(control);
        left.Should().BeTrue("名前が残った形で流している（空振りの守り）");

        // 比べた 2 つが、どちらも何も起きなかった形でないこと
        control
            .Should()
            .Contain(
                change switch
                {
                    RetiredColumnEvent.DeviceEdit => "server=1:device",
                    RetiredColumnEvent.ServerEdit => "device=1:server",
                    RetiredColumnEvent.BothEdit => "conflicts=1/",
                    RetiredColumnEvent.DeviceDelete => "server=;",
                    RetiredColumnEvent.ServerDelete => "device=;",
                    RetiredColumnEvent.Refresh => "device=1:server",
                    _ => "device=1:first",
                }
            );
    }

    /// <summary>除外列の無い版ありの表（明細）の 1 行へ、残った名前を入れるか入れずに、同じことを起こして同期する</summary>
    /// <returns>結果・端末とサーバーの行・未送信の写しと、起こす直前に名前が残っていたか</returns>
    private static async Task<(string Outcome, bool Left)> RunRetiredTableAsync(
        RetiredColumnEvent change,
        bool leftover,
        CancellationToken ct
    )
    {
        using var server = await SyncFixtureTestServer.CreateAsync(ct);
        using var device = await SyncFixtureEngineDevice.CreateAsync(server.Sources, ct);
        var blobs = new S.SyncOptions { IncludeUnboundedBinary = true };
        await server.Orders.InsertAsync(
            new S.SyncOrderEntity { OrderId = 1, CustomerName = "alice" },
            ct
        );
        await server.Lines.InsertAsync(
            new S.SyncOrderLineEntity
            {
                LineId = 1,
                OrderId = 1,
                Product = "first",
            },
            ct
        );
        await device.Engine.SyncAsync(blobs, ct);

        if (leftover)
        {
            await device.Local.ExecuteOutsideAsync(
                $"UPDATE quicker_sync_row SET blob_owed = '{RetiredBinaryColumn}', blob_columns = '{RetiredBinaryColumn}' "
                    + "WHERE table_name = 'sync_order_lines' AND \"key\" = 1",
                ct
            );
        }

        var left = (await StoredNamesAsync(device, ct)).Contains(
            RetiredBinaryColumn,
            StringComparison.Ordinal
        );

        if (
            change
            is RetiredColumnEvent.DeviceEdit
                or RetiredColumnEvent.BothEdit
                or RetiredColumnEvent.ForcedRefresh
        )
        {
            var line = (await device.Lines.GetByIdAsync(1, ct))!;
            line.Product = "device";
            (await device.Lines.UpdateAsync(line, cancellationToken: ct)).Should().BeTrue();
        }

        if (
            change
            is RetiredColumnEvent.ServerEdit
                or RetiredColumnEvent.BothEdit
                or RetiredColumnEvent.Refresh
        )
        {
            var line = (await server.Lines.GetByIdAsync(1, ct))!;
            line.Product = "server";
            (await server.Lines.UpdateAsync(line, cancellationToken: ct)).Should().BeTrue();
        }

        if (change == RetiredColumnEvent.DeviceDelete)
        {
            (await device.Lines.DeleteAsync(1, ct)).Should().BeTrue();
        }

        if (change == RetiredColumnEvent.ServerDelete)
        {
            (await server.Lines.DeleteAsync(1, ct)).Should().BeTrue();
        }

        var results = new List<string>();

        if (change is RetiredColumnEvent.Refresh or RetiredColumnEvent.ForcedRefresh)
        {
            var refreshed = await device.Engine.RefreshAsync(
                new S.SyncRefreshOptions
                {
                    IncludeUnboundedBinary = true,
                    Force = change == RetiredColumnEvent.ForcedRefresh,
                },
                ct
            );
            results.Add(
                $"discarded={refreshed.DiscardedChanges} "
                    + string.Join(
                        ",",
                        refreshed.Tables.Select(t => $"{t.TableName}:{t.Deleted}/{t.Inserted}")
                    )
            );
        }

        // 2 回目で、残った名前が後の同期へ持ち越す違いも見る
        for (var i = 0; i < 2; i++)
        {
            var result = await device.Engine.SyncAsync(blobs, ct);
            results.Add(
                $"up={result.Uploaded} down={result.Downloaded} deleted={result.DeletedLocally} "
                    + $"discarded={result.Discarded} conflicts={result.Conflicts.Count}/"
                    + string.Join(",", result.Conflicts.Select(c => $"{c.KeyText}:{c.Reason}"))
            );
        }

        var unsent = await device.ReadUnsentAsync(ct);

        return (
            $"{string.Join(" | ", results)}; device={Lines(await device.Lines.GetAllAsync(ct))}; "
                + $"server={Lines(await server.Lines.GetAllAsync(ct))}; unsent={unsent.Count}",
            left
        );

        static string Lines(IReadOnlyList<S.SyncOrderLineEntity> lines) =>
            string.Join(",", lines.OrderBy(l => l.LineId).Select(l => $"{l.LineId}:{l.Product}"));
    }

    private static async Task RetiredBinaryColumnAsync(
        RetiredColumnPlace place,
        bool withCurrent,
        CancellationToken ct
    )
    {
        using var server = await SyncFixtureTestServer.CreateAsync(ct);
        using var device = await SyncFixtureEngineDevice.CreateAsync(server.Sources, ct);
        var blobs = new S.SyncOptions { IncludeUnboundedBinary = true };

        // 注文 1 は blob つき。動いた行の形は、サーバーの 1 から写す注文 2 を端末に作る
        await server.Orders.InsertAsync(
            new S.SyncOrderEntity { OrderId = 1, CustomerName = "alice" },
            ct
        );

        using (var content = new MemoryStream([1, 2, 3]))
        {
            (await server.OrderBlobs.WriteUnboundedBinaryAsync("Attachment", 1, content, 3, ct))
                .Should()
                .BeTrue();
        }

        (await device.Engine.SyncAsync(blobs, ct)).Conflicts.Should().BeEmpty();
        var key = 1;

        if (place == RetiredColumnPlace.MovedOwed)
        {
            key = 2;
            await device.Orders.InsertAsync(
                new S.SyncOrderEntity { OrderId = 2, CustomerName = "moved" },
                ct
            );
        }

        var names = withCurrent ? $"Attachment,{RetiredBinaryColumn}" : RetiredBinaryColumn;
        var before = place switch
        {
            RetiredColumnPlace.Owed => $"blob_owed = '{names}'",
            // 主キーを動かした行は、写し待ちの列を端末が書いた列から外す（トリガーの記録と同じ形）
            RetiredColumnPlace.MovedOwed => $"blob_owed = '{names}', owed_key = 1, "
                + $"blob_columns = '{(withCurrent ? "" : "Attachment")}'",
            _ => $"blob_columns = '{names}', dirty = 1, change_seq = change_seq + 1",
        };

        if (withCurrent && place == RetiredColumnPlace.Written)
        {
            // 端末が今の列へ書いた形（トリガーが記録する）。その後ろへ知らない名前を足す
            using var written = new MemoryStream([4, 5, 6]);
            (await device.Orders.WriteAttachmentAsync(1, written, 3, ct)).Should().BeTrue();
        }

        await device.Local.ExecuteOutsideAsync(
            $"UPDATE quicker_sync_row SET {before} WHERE table_name = 'sync_orders' AND \"key\" = {key}",
            ct
        );
        (await StoredNamesAsync(device, ct))
            .Should()
            .Contain(RetiredBinaryColumn, "知らない名前を入れた形になっている（空振りの守り）");

        (await device.Engine.SyncAsync(blobs, ct)).Conflicts.Should().BeEmpty();
        (await device.Engine.SyncAsync(blobs, ct)).Conflicts.Should().BeEmpty();

        (await StoredNamesAsync(device, ct))
            .Should()
            .NotContain(RetiredBinaryColumn, "知らない名前は次の同期へ残らない");
        (await device.ReadUnsentAsync(ct)).Should().BeEmpty();

        if (withCurrent)
        {
            byte[] expected = place == RetiredColumnPlace.Written ? [4, 5, 6] : [1, 2, 3];
            (await ReadOrderBlobAsync(device, key, ct)).Should().Equal(expected);

            using var onServer = new MemoryStream();
            (await server.OrdersRaw.ReadAttachmentAsync(key, onServer, ct)).Should().BeTrue();
            onServer.ToArray().Should().Equal(expected, "サーバーと端末の blob がそろう");
        }
    }

    /// <summary>行の状態の表が持つ除外列の名前の全部（写し待ちと端末が書いた列）</summary>
    private static async Task<string> StoredNamesAsync(
        SyncFixtureEngineDevice device,
        CancellationToken ct
    ) =>
        Convert.ToString(
            await device.Local.ScalarOutsideAsync(
                "SELECT COALESCE(group_concat(blob_owed || ',' || blob_columns), '') FROM quicker_sync_row",
                ct
            ),
            System.Globalization.CultureInfo.InvariantCulture
        ) ?? "";
}
