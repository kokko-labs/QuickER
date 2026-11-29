using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 表「新しいエンジンの決まった形の行」のうち、ServerWins の決着で端末の変更を捨てた行の状態の行（捨てる道 × サーバーの行 ×
/// 捨てた変更 × その後）
/// </summary>
/// <remarks>
/// <para>
/// 端末とサーバーの品目 1・2 をそろえてから、端末が品目 2 を消すか題名を変え、サーバーの他者は品目 2 を残すか消す。捨てる道
/// （捨てる口の後の Collect の同期・Versioned の ServerWins の同期・ServerWins の受信なしの実行）で端末の変更を捨てた後：
/// 端末にもサーバーにも行が無ければ、行の状態の行は丸ごと消える（写し待ち・写す元のキー・捨てる印ごと。消えることを確かめる
/// ため、サーバーが消した形では決着の前に写し待ちと写す元のキーを記録させずに入れておく）。サーバーに行があれば、端末の行は
/// サーバーの内容に戻り、状態は未送信の無いサーバーが知る行になる。
/// </para>
/// <para>
/// その後の手は 2 つ。同じキーで書く（行が無ければ挿入・あれば更新）と、次の Collect の同期が競合なしに上げる（4 回目の効果測定の
/// 4B1 (b)。状態が残ると挿入が版で守る更新として送られ MissingOnServer）。品目の表を 1 つの文で空にすると、続く 2 回の同期が断られ
/// ない（4B1 (a)。状態が残ると 2 回目が SyncLocalTableEmptiedException）。
/// </para>
/// <para>
/// 全積から外す組：ServerWins の受信なしの実行 × 捨てた更新 × サーバーが消した行（受信なしの実行は削除を伝搬しないので端末の行が
/// 残り、その後の手が違う。専用の行 <c>discard-update-by-serverwins-upload-only-gone-on-server-keeps-row-until-next-download</c> が持つ＝4 回目の効果測定の 4C9）。決着の前に書く・空にする時点は、Versioned の
/// ServerWins の同期の 2 行（<c>discard-gone-*-before-settle-*</c>）が持つ。
/// </para>
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    /// <summary>端末の変更を捨てる道</summary>
    private enum DiscardRoute
    {
        /// <summary>捨てる口（DiscardPendingChangesAsync）の後の Collect の同期</summary>
        DiscardCall,

        /// <summary>Versioned の ServerWins の同期</summary>
        ServerWinsSync,

        /// <summary>ServerWins の受信なしの実行（UploadAsync）</summary>
        ServerWinsUploadOnly,
    }

    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> DiscardGoneRows()
    {
        foreach (var route in System.Enum.GetValues<DiscardRoute>())
        {
            foreach (var serverDeleted in new[] { true, false })
            {
                foreach (var discardedDelete in new[] { true, false })
                {
                    if (
                        route == DiscardRoute.ServerWinsUploadOnly
                        && serverDeleted
                        && !discardedDelete
                    )
                    {
                        continue;
                    }

                    foreach (var emptyAfter in new[] { false, true })
                    {
                        var routeSlug = route switch
                        {
                            DiscardRoute.DiscardCall => "discard-call",
                            DiscardRoute.ServerWinsSync => "serverwins-sync",
                            _ => "serverwins-upload-only",
                        };
                        var id =
                            $"discard-{(discardedDelete ? "delete" : "update")}-by-{routeSlug}-"
                            + $"{(serverDeleted ? "gone-on-server" : "kept-on-server")}-then-"
                            + (emptyAfter ? "empty-table-syncs" : "write-same-key-uploads");
                        var description =
                            $"端末の品目 2 の{(discardedDelete ? "削除" : "更新")}を {routeSlug} で捨てた後"
                            + $"（サーバーは品目 2 を{(serverDeleted ? "消した" : "残した")}）、"
                            + (
                                emptyAfter
                                    ? "品目の表を空にして同期を 2 回流しても断られない"
                                    : "同じキーで書いた品目を次の Collect の同期が競合なしに上げる"
                            );
                        var (r, s, d, e) = (route, serverDeleted, discardedDelete, emptyAfter);
                        yield return Row(
                            id,
                            description,
                            (h, ct) => DiscardGoneAsync(h, r, s, d, e, ct)
                        );
                    }
                }
            }
        }

        yield return Row(
            "discard-update-by-serverwins-sync-without-propagation-gone-on-server-keeps-row-then-edit-reports-missing",
            "削除伝搬を切った ServerWins の同期で、サーバーが消した品目 2 の端末の更新を捨てると、端末の行は残り状態も残る"
                + "（サーバーが知っていた行）。端末がその行をまた編集すると、次の Collect の同期は MissingOnServer を報告する",
            DiscardUpdateWithoutPropagationAsync
        );
        yield return Row(
            "discard-update-by-serverwins-upload-only-gone-on-server-keeps-row-until-next-download",
            "ServerWins の受信なしの実行（UploadAsync）で、サーバーが消した品目 2 の端末の更新を捨てると、削除伝搬を流さないので端末の行は"
                + "残り（未送信は外れ、状態はサーバーが知っていた行のまま）、次の同期の削除伝搬が消してそろう（4 回目の効果測定の 4C9）",
            DiscardUpdateByUploadOnlyGoneOnServerAsync,
            RowTag.Ledger("4c9")
        );
        yield return Row(
            "discard-gone-reinsert-before-settle-is-discarded-then-insert-uploads",
            "端末とサーバーが品目 2 を消し、端末が同じキーで作り直してから ServerWins の同期で捨てると、品目 2 はどちらにも無く"
                + "状態も残らず、その後に作った品目 2 は Collect の同期が競合なしに上げる",
            DiscardGoneReinsertBeforeSettleAsync
        );
        yield return Row(
            "discard-gone-empty-table-before-settle-then-empty-again-syncs",
            "端末が品目の表を空にし、サーバーが品目 2 を消した後の ServerWins の同期は品目 1 を戻して品目 2 の状態を消し、"
                + "もう一度表を空にした後の 2 回の同期は断られない",
            DiscardGoneEmptyBeforeSettleAsync
        );
    }

    private static async Task DiscardGoneAsync(
        SyncEngineFixedHarness h,
        DiscardRoute route,
        bool serverDeleted,
        bool discardedDelete,
        bool emptyAfter,
        CancellationToken ct
    )
    {
        await SeedPendingAsync(h, ct);

        if (discardedDelete)
        {
            await h.ExecuteLocalAsync("DELETE FROM model_items WHERE item_id = 2", ct);
        }
        else
        {
            await SetLocalTitleAsync(h, 2, "local-edit", ct);
        }

        if (serverDeleted)
        {
            (await h.Server.Items.DeleteAsync(2, ct)).Should().BeTrue();

            // 状態の行が丸ごと消えることを確かめるため、エンジンだけが書く列（写し待ち・写す元のキー）に値を入れておく
            await h.ExecuteUntrackedAsync(
                "UPDATE quicker_sync_row SET blob_owed = 'Payload', owed_key = 99 "
                    + "WHERE table_name = 'model_items' AND \"key\" = 2",
                ct
            );
        }

        var serverWins = new SyncOptions
        {
            IncludeUnboundedBinary = true,
            ConflictPolicy = SyncConflictPolicy.ServerWins,
        };

        switch (route)
        {
            case DiscardRoute.DiscardCall:
                (
                    await h.Engine.DiscardPendingChangesAsync(
                        [await PendingRowAsync(h, ModelTables.Items, "2", ct)],
                        ct
                    )
                )
                    .Should()
                    .Be(1);
                (await h.SyncAsync(WithBlobs, ct)).Conflicts.Should().BeEmpty();
                break;
            case DiscardRoute.ServerWinsSync:
                (await h.SyncAsync(serverWins, ct)).Conflicts.Should().BeEmpty();
                break;
            default:
                await h.Engine.UploadAsync(serverWins, new List<SyncConflict>(), ct);
                break;
        }

        var stateRows = await h.ScalarAsync(
            "SELECT count(*) FROM quicker_sync_row WHERE table_name = 'model_items' AND \"key\" = 2",
            ct
        );
        var local = await h.ReadLocalAsync(ct);
        var server = await h.ReadServerAsync(ct);

        if (serverDeleted)
        {
            local.Items.Should().NotContainKey(2, "端末の品目 2 は無い");
            server.Items.Should().NotContainKey(2, "サーバーの品目 2 は無い");
            stateRows
                .Should()
                .Be(
                    "0",
                    "どちらにも無い行の状態の行は、写し待ち・写す元のキー・捨てる印ごと丸ごと消える"
                );
        }
        else
        {
            local
                .Items[2]
                .Title.Should()
                .Be(server.Items[2].Title, "端末の品目 2 はサーバーの内容に戻る");
            (
                await h.ScalarAsync(
                    "SELECT dirty || '|' || known FROM quicker_sync_row WHERE table_name = 'model_items' AND \"key\" = 2",
                    ct
                )
            )
                .Should()
                .Be("0|1", "サーバーの内容に戻った品目 2 は、未送信の無いサーバーが知る行");
        }

        (await h.Engine.GetPendingChangesAsync(ct)).Should().BeEmpty("捨てた後は未送信が残らない");

        if (emptyAfter)
        {
            await h.ExecuteLocalAsync("DELETE FROM model_items", ct);
            var act = async () =>
            {
                await h.SyncAsync(WithBlobs, ct);
                await h.SyncAsync(WithBlobs, ct);
            };
            await act.Should()
                .NotThrowAsync("品目の表は同期で空にした（状態の行の数=" + stateRows + "）");
            (await h.ReadServerAsync(ct)).Items.Should().BeEmpty("端末の削除がサーバーへ届く");
            (await h.ReadLocalAsync(ct)).Items.Should().BeEmpty();
        }
        else
        {
            if (serverDeleted)
            {
                await h.ExecuteLocalAsync(
                    "INSERT INTO model_items (item_id, folder_id, code, title, payload) VALUES (2, 1, 'c-new', 'new', X'0102')",
                    ct
                );
            }
            else
            {
                await SetLocalTitleAsync(h, 2, "new", ct);
            }

            var next = await h.SyncAsync(WithBlobs, ct);
            next.Conflicts.Should()
                .BeEmpty(
                    "同じキーで書いた品目は競合なしに上がる（決着の後の状態の行の数="
                        + stateRows
                        + "）"
                );
            (await h.ReadServerAsync(ct)).Items[2].Title.Should().Be("new");
            await ShouldMatchServerWithNothingPendingAsync(h, "端末とサーバーがそろう", ct);
        }
    }

    /// <summary>
    /// 削除伝搬を切った同期の捨てた更新：端末の行が残るので状態も残し（端末の行のある捨てる行は状態を消さない）、その行のまた
    /// の編集はサーバーが消した行への更新として MissingOnServer になる
    /// </summary>
    private static async Task DiscardUpdateWithoutPropagationAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await SeedPendingAsync(h, ct);
        await SetLocalTitleAsync(h, 2, "local-edit", ct);
        (await h.Server.Items.DeleteAsync(2, ct)).Should().BeTrue();

        (
            await h.SyncAsync(
                new SyncOptions
                {
                    IncludeUnboundedBinary = true,
                    ConflictPolicy = SyncConflictPolicy.ServerWins,
                    PropagateDeletes = false,
                },
                ct
            )
        ).Conflicts.Should().BeEmpty();
        (await h.ReadLocalAsync(ct))
            .Items.Should()
            .ContainKey(2, "削除伝搬を切った同期は端末の行を残す");
        (
            await h.ScalarAsync(
                "SELECT dirty || '|' || known FROM quicker_sync_row WHERE table_name = 'model_items' AND \"key\" = 2",
                ct
            )
        )
            .Should()
            .Be("0|1", "端末の行が残る捨てた行は、未送信を外すだけで状態を残す");

        await SetLocalTitleAsync(h, 2, "again", ct);
        var next = await h.SyncAsync(
            new SyncOptions { IncludeUnboundedBinary = true, PropagateDeletes = false },
            ct
        );
        next.Conflicts.Should()
            .ContainSingle(conflict =>
                conflict.TableName == ModelTables.Items
                && conflict.KeyText == "2"
                && conflict.Reason == SyncConflictReason.MissingOnServer
            );
    }

    /// <summary>
    /// 受信なしの実行の捨てた更新：サーバーに行が無いので戻すものが無く、削除伝搬も流さないので端末の行が残る（未送信は外れ、状態は
    /// サーバーが知っていた行のまま）。次の同期の削除伝搬が端末の行を消し、どちらにも無い行の状態も残らない
    /// </summary>
    private static async Task DiscardUpdateByUploadOnlyGoneOnServerAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await SeedPendingAsync(h, ct);
        await SetLocalTitleAsync(h, 2, "local-edit", ct);
        (await h.Server.Items.DeleteAsync(2, ct)).Should().BeTrue();

        var conflicts = new List<SyncConflict>();
        await h.Engine.UploadAsync(
            new SyncOptions
            {
                IncludeUnboundedBinary = true,
                ConflictPolicy = SyncConflictPolicy.ServerWins,
            },
            conflicts,
            ct
        );
        conflicts.Should().BeEmpty();

        (await h.ReadLocalAsync(ct))
            .Items.Should()
            .ContainKey(2, "受信なしの実行は削除伝搬を流さないので、端末の行は残る");
        (await h.Engine.GetPendingChangesAsync(ct))
            .Should()
            .BeEmpty("捨てた更新は未送信に残らない");
        (
            await h.ScalarAsync(
                "SELECT dirty || '|' || known FROM quicker_sync_row WHERE table_name = 'model_items' AND \"key\" = 2",
                ct
            )
        )
            .Should()
            .Be("0|1", "端末の行が残る捨てた行は、未送信を外すだけで状態を残す");

        (await h.SyncAsync(WithBlobs, ct)).Conflicts.Should().BeEmpty();
        (await h.ReadLocalAsync(ct))
            .Items.Should()
            .NotContainKey(2, "次の同期の削除伝搬が端末の行を消す");
        (
            await h.ScalarAsync(
                "SELECT count(*) FROM quicker_sync_row WHERE table_name = 'model_items' AND \"key\" = 2",
                ct
            )
        )
            .Should()
            .Be("0", "どちらにも無い行の状態は残らない");
        await ShouldMatchServerWithNothingPendingAsync(h, "端末とサーバーがそろう", ct);
    }

    /// <summary>決着の前に同じキーで作り直す：ServerWins は作り直しも捨て、状態は残らない</summary>
    private static async Task DiscardGoneReinsertBeforeSettleAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await SeedPendingAsync(h, ct);
        await h.ExecuteLocalAsync("DELETE FROM model_items WHERE item_id = 2", ct);
        (await h.Server.Items.DeleteAsync(2, ct)).Should().BeTrue();
        await h.ExecuteLocalAsync(
            "INSERT INTO model_items (item_id, folder_id, code, title, payload) VALUES (2, 1, 'c-again', 'again', X'0101')",
            ct
        );

        var settle = await h.SyncAsync(
            new SyncOptions
            {
                IncludeUnboundedBinary = true,
                ConflictPolicy = SyncConflictPolicy.ServerWins,
            },
            ct
        );
        settle.Conflicts.Should().BeEmpty();
        (await h.ReadLocalAsync(ct))
            .Items.Should()
            .NotContainKey(2, "ServerWins は作り直しも捨てる");
        (
            await h.ScalarAsync(
                "SELECT count(*) FROM quicker_sync_row WHERE table_name = 'model_items' AND \"key\" = 2",
                ct
            )
        )
            .Should()
            .Be("0", "どちらにも無い行の状態は残らない");

        await h.ExecuteLocalAsync(
            "INSERT INTO model_items (item_id, folder_id, code, title, payload) VALUES (2, 1, 'c-new', 'new', X'0102')",
            ct
        );
        (await h.SyncAsync(WithBlobs, ct))
            .Conflicts.Should()
            .BeEmpty("後で作った品目は挿入として上がる");
        await ShouldMatchServerWithNothingPendingAsync(h, "端末とサーバーがそろう", ct);
    }

    /// <summary>決着の前に表を空にする：ServerWins はサーバーにある品目 1 を戻し、どちらにも無い品目 2 の状態を消す</summary>
    private static async Task DiscardGoneEmptyBeforeSettleAsync(
        SyncEngineFixedHarness h,
        CancellationToken ct
    )
    {
        await SeedPendingAsync(h, ct);
        await h.ExecuteLocalAsync("DELETE FROM model_items", ct);
        (await h.Server.Items.DeleteAsync(2, ct)).Should().BeTrue();

        (
            await h.SyncAsync(
                new SyncOptions
                {
                    IncludeUnboundedBinary = true,
                    ConflictPolicy = SyncConflictPolicy.ServerWins,
                },
                ct
            )
        )
            .Conflicts.Should()
            .BeEmpty();
        var local = await h.ReadLocalAsync(ct);
        local.Items.Should().ContainKey(1, "サーバーにある品目 1 は戻る");
        local.Items.Should().NotContainKey(2);
        (
            await h.ScalarAsync(
                "SELECT count(*) FROM quicker_sync_row WHERE table_name = 'model_items' AND \"key\" = 2",
                ct
            )
        )
            .Should()
            .Be("0", "どちらにも無い品目 2 の状態は残らない");

        await h.ExecuteLocalAsync("DELETE FROM model_items", ct);
        var act = async () =>
        {
            await h.SyncAsync(WithBlobs, ct);
            await h.SyncAsync(WithBlobs, ct);
        };
        await act.Should().NotThrowAsync("品目の表は同期で空にした");
        (await h.ReadServerAsync(ct)).Items.Should().BeEmpty();
    }
}
