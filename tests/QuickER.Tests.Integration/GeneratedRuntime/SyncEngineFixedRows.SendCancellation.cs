using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 表「同期のエンジンの決まった形の行」のうち、サーバーへの書き込みが取り消しの例外で失敗する行（4 回目の効果測定の 4B8）。
/// 例外の形の水準：頼んでいない取り消し（HttpClient の時間切れの形の <see cref="TaskCanceledException"/>）× 断られた理由をサーバーの
/// 状態が説明する／しない、と、呼び出し側が頼んだ取り消し。普通の例外の形は既存の行（失敗の注入 ServerWrite）が持つ
/// </summary>
/// <remarks>
/// 頼んでいない取り消しは、ほかの書き込みの失敗と同じく断られた理由をサーバーの状態で確かめる：説明がつけば（一意な値を他者が持つ）
/// 競合として報告して同期を続け、つかなければ元の例外で同期を終える。頼んだ取り消しは理由を確かめずにその場で同期を抜ける。
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> SendCancellationRows() =>
        [
            Row(
                "send-unrequested-cancellation-explained-by-server-is-reported-as-conflict",
                "端末が品目 1 の code をサーバーの品目 2 がもう持つ値へ変え、その書き込みが頼んでいない取り消し（時間切れの形）で失敗すると、"
                    + "同期は抜けずに断られた理由を確かめ、UniqueValueTakenOnServer の競合として報告して終わる（品目 1 は未送信のまま）",
                (h, ct) => SendCancellationAsync(h, SendCancellationShape.UnrequestedExplained, ct),
                RowTag.Ledger("4b8")
            ),
            Row(
                "send-unrequested-cancellation-unexplained-ends-with-it",
                "品目 1 の題名の書き込みが頼んでいない取り消しで失敗し、サーバーの状態が断られた理由を説明しないと、同期は理由を確かめた後に"
                    + "元の取り消しの例外で終わる。品目 1・2 は未送信のまま残り、次の同期が送る",
                (h, ct) =>
                    SendCancellationAsync(h, SendCancellationShape.UnrequestedUnexplained, ct),
                RowTag.Ledger("4b8")
            ),
            Row(
                "send-requested-cancellation-leaves-at-once",
                "品目 1 の code の書き込み（サーバーの品目 2 がもう持つ値）の最中に呼び出し側が取り消すと、同期は理由を確かめずにその場で"
                    + "取り消しの例外で抜け、何も報告しない。品目 1 は未送信のまま残る",
                (h, ct) => SendCancellationAsync(h, SendCancellationShape.Requested, ct),
                RowTag.Ledger("4b8")
            ),
        ];

    /// <summary>サーバーへの書き込みの取り消しの形</summary>
    private enum SendCancellationShape
    {
        /// <summary>頼んでいない取り消し・断られた理由をサーバーの状態が説明する</summary>
        UnrequestedExplained,

        /// <summary>頼んでいない取り消し・説明しない</summary>
        UnrequestedUnexplained,

        /// <summary>呼び出し側が頼んだ取り消し（説明できる形で）</summary>
        Requested,
    }

    private static async Task SendCancellationAsync(
        SyncEngineFixedHarness h,
        SendCancellationShape shape,
        CancellationToken ct
    )
    {
        await SeedPendingAsync(h, ct);

        if (shape == SendCancellationShape.UnrequestedUnexplained)
        {
            await SetLocalTitleAsync(h, 1, "local-1", ct);
            await SetLocalTitleAsync(h, 2, "local-2", ct);
        }
        else
        {
            // サーバーの他者が品目 2 の code を c-x に変え、端末は品目 1 の code を c-x にする（サーバーでは一意制約が断る値）
            await SetServerCodeAsync(h, 2, "c-x", ct);
            await h.ExecuteLocalAsync("UPDATE model_items SET code = 'c-x' WHERE item_id = 1", ct);
        }

        using var caller = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var attempts = 0;
        h.Faults.ServerWriteFailure = (type, key) =>
        {
            if (type != typeof(ModelItemEntity) || !Equals(key, 1))
            {
                return null;
            }

            attempts++;

            if (shape != SendCancellationShape.Requested)
            {
                return new TaskCanceledException("The request timed out.");
            }

            caller.Cancel();
            return new OperationCanceledException(caller.Token);
        };

        if (shape == SendCancellationShape.Requested)
        {
            // 頼んだ取り消しの後に断られた理由を確かめに行くと、その最初の読み取りがこの例外で失敗して AggregateException になる
            // （確かめに行かないことの見張り。品目 1 の書き込みの前にサーバーの行の読み取りは無い）
            h.Faults.FailNextServerRead(() =>
                new InvalidOperationException(
                    "The refusal must not be explained after the caller cancelled."
                )
            );
        }

        SyncResult? result = null;
        Exception? thrown;

        try
        {
            thrown = await Record.ExceptionAsync(async () =>
                result = await h.SyncAsync(WithoutBlobs, caller.Token)
            );
        }
        finally
        {
            h.Faults.ServerWriteFailure = null;
            h.Faults.FailNextServerRead(null!);
        }

        var server = await h.ReadServerAsync(ct);
        attempts.Should().Be(1, "品目 1 の書き込みは 1 回だけ試す");
        server.Items[1].Title.Should().Be("t1", "品目 1 はサーバーへ届かない");
        server.Items[1].Code.Should().Be("c-1");
        var pending = await PendingAsync(h, ct);

        switch (shape)
        {
            case SendCancellationShape.UnrequestedExplained:
                thrown
                    .Should()
                    .BeNull($"説明のつく断りは競合として報告し、同期は抜けない（例外：{thrown}）");
                result!
                    .Conflicts.Select(c => (c.TableName, c.KeyText, c.Reason))
                    .Should()
                    .Equal(
                        [(ModelTables.Items, "1", SyncConflictReason.UniqueValueTakenOnServer)],
                        "品目 1 は一意な値を他者が持つ競合"
                    );
                pending.Select(p => p.Key).Should().Equal(["1"], "品目 1 は未送信のまま残る");
                break;

            case SendCancellationShape.UnrequestedUnexplained:
                thrown
                    .Should()
                    .BeOfType<TaskCanceledException>(
                        $"説明のつかない失敗は元の例外で終わる（例外：{thrown}）"
                    );
                pending.Should().HaveCount(2, "品目 1・2 は未送信のまま残る");
                (await h.SyncAsync(WithoutBlobs, ct)).Conflicts.Should().BeEmpty();
                await ShouldMatchServerWithNothingPendingAsync(
                    h,
                    "次の同期で両方が上がってそろう",
                    ct
                );
                break;

            default:
                thrown
                    .Should()
                    .BeAssignableTo<OperationCanceledException>(
                        $"頼んだ取り消しはその場で抜ける（例外：{thrown}）"
                    );
                pending.Select(p => p.Key).Should().Equal(["1"], "品目 1 は未送信のまま残る");
                break;
        }
    }
}
