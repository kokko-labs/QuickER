using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 同期する表に利用者が張ったトリガー：状態の表の適用中の印（<c>quicker_sync_state.applying</c>）を読むトリガーは、エンジンが端末へ
/// 書く行（同期の適用・洗い替え・記録しない書き込み）では動かず、アプリの書き込みでは動く。開くたびの確認がトリガーを張り直しても、
/// 利用者のトリガーは残る
/// </summary>
/// <remarks>
/// <para>
/// 印は <c>SyncLocalTracking</c> の XmlDoc が利用者のトリガーに読ませる契約として宣言する（docs の同期の節の WHEN の例）。行は印を
/// 読むトリガーと読まないトリガー（対照）を同じ表に張り、対照が同じ手で動くことで、エンジンの書き込みがトリガーの張られた表へ届いた
/// ことを確かめる（対照が動かなければ、印を読むトリガーが動かないことは何も示さない）。
/// </para>
/// <para>
/// 降ろす道は 2 つ（降ろす行が閾値以下の 1 回の道と、閾値を超えて未送信の無いときの塊ごとに確定する道）で、どちらの道も印を立てた
/// トランザクションの中で書く。行は道ごとに 1 本で、どちらの道を通ったかを観測で表明する。
/// </para>
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    /// <summary>利用者のトリガーが書き込む監査の表</summary>
    private const string UserAuditTable = "user_audit";

    /// <summary>利用者のトリガーの名前（印を読む挿入・更新と、読まない挿入・更新）</summary>
    private static readonly string[] UserTriggerNames =
    [
        "user_items_ai_gated",
        "user_items_ai_all",
        "user_items_au_gated",
        "user_items_au_all",
    ];

    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> UserTriggerRows()
    {
        yield return Row(
            "user-trigger-reads-applying-flag-single-route",
            "同期する表に、状態の表の適用中の印が 0 のときだけ動く利用者のトリガーと印を読まないトリガーを張ると、1 回の道の同期の適用・"
                + "洗い替え・記録しない書き込みでは印を読むトリガーだけが動かず、端末の書き込みではどちらも動く。開くたびの確認が"
                + "同期のトリガーを張り直しても、利用者のトリガーは残る",
            (h, ct) => UserTriggersReadApplyingFlagAsync(h, chunked: false, ct),
            RowTag.Reason(
                RowTagKind.NewFeature,
                "適用中の印を利用者のトリガーに読ませる契約（区切り db-triggers の D7）を、エンジンの実際の適用で確かめる行"
            )
        );
        yield return Row(
            "user-trigger-reads-applying-flag-chunked-route",
            "同じトリガーを張った端末で、降ろす行が塊へ入る閾値を超える同期と洗い替え（塊ごとに確定する道）でも、印を読むトリガーは"
                + "動かず、読まないトリガーは動く",
            (h, ct) => UserTriggersReadApplyingFlagAsync(h, chunked: true, ct),
            RowTag.Reason(
                RowTagKind.NewFeature,
                "適用中の印を利用者のトリガーに読ませる契約（区切り db-triggers の D7）を、塊ごとに確定する道で確かめる行"
            )
        );
    }

    /// <summary>
    /// 利用者のトリガーを張り、降ろす・洗い替え・記録しない書き込み・端末の書き込み・張り直しを順に流して、印を読むトリガーと読まない
    /// トリガーの動き方を表明する
    /// </summary>
    private static async Task UserTriggersReadApplyingFlagAsync(
        SyncEngineFixedHarness h,
        bool chunked,
        CancellationToken ct
    )
    {
        var engine = h.CreateEngine();

        if (chunked)
        {
            SmallChunks(engine);
        }

        var expectedRoute = chunked ? SyncDownloadRoute.Chunked : SyncDownloadRoute.Single;
        var routes = new List<SyncDownloadRoute>();
        engine.DownloadRouteObserved = routes.Add;
        await CreateUserTriggersAsync(h, ct);

        // 降ろす：フォルダー 1 と品目 1・2（閾値 2 を超える 3 行）
        await SeedItemsAsync(h, ct);
        await h.SyncAsync(WithBlobs, ct, engine);
        routes.Should().Equal([expectedRoute], "最初の同期の降ろす道");
        (await UserAuditAsync(h, "gated", ct))
            .Should()
            .BeEmpty("印を読むトリガーは、同期が降ろした行の挿入では動かない");
        (await UserAuditAsync(h, "all", ct))
            .Should()
            .Contain(
                ["insert:1", "insert:2"],
                "印を読まないトリガーは、同期が降ろした行の挿入でも動く（対照）"
            );

        // 端末の書き込みは、どちらのトリガーも動かし、同期で送る
        await SetLocalTitleAsync(h, 1, "local-edit", ct);
        (await UserAuditAsync(h, "gated", ct))
            .Should()
            .Equal(["update:1"], "印を読むトリガーは端末の書き込みで動く");
        await h.SyncAsync(WithBlobs, ct, engine);

        // サーバーの変更を降ろす（未送信が無く、降ろす 3 行は閾値を超える）
        var allBefore = (await UserAuditAsync(h, "all", ct)).Count;
        await SetServerTitleAsync(h, 2, "server-edit", ct);
        await InsertServerItemsAsync(h, ct, 3, 4);
        routes.Clear();
        await h.SyncAsync(WithBlobs, ct, engine);
        routes.Should().Equal([expectedRoute], "サーバーの変更を降ろす同期の道");
        (await UserAuditAsync(h, "gated", ct))
            .Should()
            .Equal(["update:1"], "印を読むトリガーは、同期が降ろした行の更新・挿入では動かない");
        (await UserAuditAsync(h, "all", ct))
            .Skip(allBefore)
            .Should()
            .Contain(
                ["update:2", "insert:3", "insert:4"],
                "印を読まないトリガーは、同期が降ろした行の更新・挿入でも動く（対照）"
            );

        // 記録しない書き込み
        allBefore = (await UserAuditAsync(h, "all", ct)).Count;
        await h.ExecuteUntrackedAsync(
            "UPDATE model_items SET title = 'untracked' WHERE item_id = 1",
            ct
        );
        (await UserAuditAsync(h, "gated", ct))
            .Should()
            .Equal(["update:1"], "印を読むトリガーは、記録しない書き込みでは動かない");
        (await UserAuditAsync(h, "all", ct))
            .Skip(allBefore)
            .Should()
            .Equal(["update:1"], "印を読まないトリガーは、記録しない書き込みでも動く（対照）");

        // 洗い替え（未送信が無く、置き換える 3 行は閾値を超える）
        foreach (var key in new[] { 2, 3, 4 })
        {
            await SetServerTitleAsync(h, key, $"refreshed-{key}", ct);
        }

        allBefore = (await UserAuditAsync(h, "all", ct)).Count;
        routes.Clear();
        await h.RefreshAsync(RefreshWithBlobs, ct, engine);
        routes.Should().Equal([expectedRoute], "洗い替えの降ろす道");
        (await UserAuditAsync(h, "gated", ct))
            .Should()
            .Equal(["update:1"], "印を読むトリガーは、洗い替えが置き換えた行では動かない");
        (await UserAuditAsync(h, "all", ct))
            .Skip(allBefore)
            .Select(entry => entry[(entry.IndexOf(':') + 1)..])
            .Should()
            .Contain(
                ["2", "3", "4"],
                "印を読まないトリガーは、洗い替えが置き換えた行でも動く（対照）"
            );

        // 開くたびの確認が同期のトリガーを張り直しても、利用者のトリガーは残る
        var trackedTrigger = SyncLocalTracking
            .TriggersFor(GeneratedSyncTables.All.Single(t => t.TableName == "model_items"))
            .Select(t => t.Name)
            .First();
        await h.ExecuteLocalAsync($"DROP TRIGGER \"{trackedTrigger}\"", ct);
        await h.SyncAsync(WithBlobs, ct, engine);
        (await TriggerNamesAsync(h, ct))
            .Should()
            .Contain(trackedTrigger, "開くたびの確認が落とした同期のトリガーを張り直す")
            .And.Contain(UserTriggerNames, "張り直しは利用者のトリガーを落とさない");

        await SetLocalTitleAsync(h, 2, "local-after-repair", ct);
        (await UserAuditAsync(h, "gated", ct))
            .Should()
            .Equal(
                ["update:1", "update:2"],
                "張り直しの後も、印を読むトリガーは端末の書き込みで動く"
            );
        await h.SyncAsync(WithBlobs, ct, engine);
        await ShouldMatchServerWithNothingPendingAsync(
            h,
            "利用者のトリガーのある端末も、同期の後にサーバーと同じ",
            ct
        );
    }

    /// <summary>監査の表と、品目の表の利用者のトリガー 4 つ（印を読む・読まない × 挿入・更新）を張る</summary>
    private static async Task CreateUserTriggersAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await h.ExecuteLocalAsync(
            $"CREATE TABLE {UserAuditTable} (seq INTEGER PRIMARY KEY, kind TEXT NOT NULL, op TEXT NOT NULL, "
                + "item_id INTEGER NOT NULL)",
            ct
        );

        foreach (
            var (name, timing, op, gated) in new[]
            {
                (UserTriggerNames[0], "INSERT", "insert", true),
                (UserTriggerNames[1], "INSERT", "insert", false),
                (UserTriggerNames[2], "UPDATE", "update", true),
                (UserTriggerNames[3], "UPDATE", "update", false),
            }
        )
        {
            var when = gated
                ? $" WHEN (SELECT applying FROM {SyncLocalTracking.StateTableName}) = 0"
                : "";
            var kind = gated ? "gated" : "all";
            await h.ExecuteLocalAsync(
                $"CREATE TRIGGER {name} AFTER {timing} ON model_items{when} BEGIN "
                    + $"INSERT INTO {UserAuditTable} (kind, op, item_id) VALUES ('{kind}', '{op}', NEW.item_id); END",
                ct
            );
        }
    }

    /// <summary>監査の表の、指定した種類のトリガーが書いた行（「操作:キー」を書いた順に）</summary>
    private static async Task<List<string>> UserAuditAsync(
        SyncEngineFixedHarness h,
        string kind,
        CancellationToken ct
    )
    {
        var joined = await h.ScalarAsync(
            "SELECT group_concat(entry, ',') FROM (SELECT op || ':' || item_id AS entry FROM "
                + $"{UserAuditTable} WHERE kind = '{kind}' ORDER BY seq)",
            ct
        );

        return joined is null ? [] : [.. joined.Split(',')];
    }

    /// <summary>品目の表に今あるトリガーの名前</summary>
    private static async Task<List<string>> TriggerNamesAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        var joined = await h.ScalarAsync(
            "SELECT group_concat(name, ',') FROM sqlite_master WHERE type = 'trigger' AND tbl_name = 'model_items'",
            ct
        );

        return joined is null ? [] : [.. joined.Split(',')];
    }

    /// <summary>サーバーのフォルダー 1 に品目を足す（blob つき）</summary>
    private static async Task InsertServerItemsAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct,
        params int[] keys
    )
    {
        foreach (var key in keys)
        {
            await h.Server.Items.InsertAsync(
                new ModelItemEntity
                {
                    ItemId = key,
                    FolderId = 1,
                    Code = $"c-{key}",
                    Title = $"t{key}",
                    Payload = [0x0C, (byte)key],
                },
                ct
            );
        }
    }
}
