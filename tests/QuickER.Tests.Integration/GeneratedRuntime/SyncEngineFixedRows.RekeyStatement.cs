using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 表「新しいエンジンの決まった形の行」のうち、品目の主キーの付け替えと blob の書き込みの文の組み立て方ごとに、blob を運ぶ同期が
/// 新しいキーへ届ける blob の行（写し待ち〔なし・あり〕× 文の組み立て方 4 つ）
/// </summary>
/// <remarks>
/// 写し待ちは、前の実行の写しが失敗した形（行の状態に写し待ちを入れ、端末の列を空にする＝記録させずに書く）で作る。端末が付け替えの
/// 前（同じ文を含む）か後に blob を書いた行は、端末の blob をサーバーの新しいキーへ送る。書いていない写し待ちの行は、サーバーの元の
/// キーの blob（動かした行の本当の blob）を新しいキーへ写して送る。トリガーの記録の形は、記録の表の主キーの変更の行
/// （<see cref="SyncTriggerRecordingRows.PrimaryKeyChangeRows"/>）が付け替えの形 4 つで持つ。
/// </remarks>
internal static partial class SyncEngineFixedRows
{
    private static IEnumerable<ScenarioRow<SyncEngineFixedCase>> RekeyStatementRows()
    {
        foreach (var owed in new[] { false, true })
        {
            foreach (
                var statement in System.Enum.GetValues<SyncTriggerRecordingRows.RekeyStatement>()
            )
            {
                var slug = statement switch
                {
                    SyncTriggerRecordingRows.RekeyStatement.KeyOnly => "key-only",
                    SyncTriggerRecordingRows.RekeyStatement.BlobThenKey => "blob-then-key",
                    SyncTriggerRecordingRows.RekeyStatement.KeyAndBlobInOneStatement =>
                        "key-and-blob-in-one-statement",
                    _ => "key-then-blob",
                };
                var wrote = statement != SyncTriggerRecordingRows.RekeyStatement.KeyOnly;
                yield return Row(
                    $"rekey-{(owed ? "owed-blob" : "blob")}-{slug}-delivers-{(wrote ? "device-blob" : "row-blob")}",
                    $"{(owed ? "写し待ちの blob を持つ" : "blob を持っている")}品目の主キーを {slug} の文の組み立て方で変えた後、"
                        + "blob を運ぶ同期は競合なしに新しいキーへ"
                        + (
                            wrote
                                ? "端末が書いた blob を届ける"
                                : "動かした行の blob（サーバーの元のキーの blob）を届ける"
                        ),
                    (h, ct) => RekeyWithStatementAsync(h, owed, statement, ct)
                );
            }
        }
    }

    private static async Task RekeyWithStatementAsync(
        SyncEngineFixedHarness h,
        bool owed,
        SyncTriggerRecordingRows.RekeyStatement statement,
        CancellationToken ct
    )
    {
        await SeedPendingAsync(h, ct);

        if (owed)
        {
            // 前の実行の写しが失敗した形：行の状態に写し待ちを入れ、端末の列は仮の値（空）にする（記録させずに書く）
            await h.ExecuteUntrackedAsync(
                "UPDATE quicker_sync_row SET blob_owed = 'Payload' WHERE table_name = 'model_items' AND \"key\" = 2; "
                    + "UPDATE model_items SET payload = X'' WHERE item_id = 2",
                ct
            );
        }

        switch (statement)
        {
            case SyncTriggerRecordingRows.RekeyStatement.KeyOnly:
                await h.ExecuteLocalAsync(
                    "UPDATE model_items SET item_id = 12 WHERE item_id = 2",
                    ct
                );
                break;
            case SyncTriggerRecordingRows.RekeyStatement.BlobThenKey:
                await h.ExecuteLocalAsync(
                    "UPDATE model_items SET payload = X'0707' WHERE item_id = 2",
                    ct
                );
                await h.ExecuteLocalAsync(
                    "UPDATE model_items SET item_id = 12 WHERE item_id = 2",
                    ct
                );
                break;
            case SyncTriggerRecordingRows.RekeyStatement.KeyAndBlobInOneStatement:
                await h.ExecuteLocalAsync(
                    "UPDATE model_items SET item_id = 12, payload = X'0707' WHERE item_id = 2",
                    ct
                );
                break;
            default:
                await h.ExecuteLocalAsync(
                    "UPDATE model_items SET item_id = 12 WHERE item_id = 2",
                    ct
                );
                await h.ExecuteLocalAsync(
                    "UPDATE model_items SET payload = X'0707' WHERE item_id = 12",
                    ct
                );
                break;
        }

        var stateBefore = await h.ScalarAsync(
            "SELECT blob_owed || '|' || blob_columns || '|' || COALESCE(owed_key, 'null') FROM quicker_sync_row "
                + "WHERE table_name = 'model_items' AND \"key\" = 12",
            ct
        );
        var result = await h.SyncAsync(WithBlobs, ct);
        var local = await h.ReadLocalAsync(ct);
        var server = await h.ReadServerAsync(ct);
        var observed =
            $"同期の前の新しいキーの状態（owed|columns|owed_key）={stateBefore}・端末 12="
            + (local.Items.TryGetValue(12, out var l) ? l.PayloadHex : "なし")
            + "・サーバー 12="
            + (server.Items.TryGetValue(12, out var s) ? s.PayloadHex : "なし");
        var expected =
            statement == SyncTriggerRecordingRows.RekeyStatement.KeyOnly ? "0A0B0002" : "0707";

        result.Conflicts.Should().BeEmpty(observed);
        server.Items.Should().NotContainKey(2, "古いキーはサーバーから消える（" + observed + "）");
        server
            .Items[12]
            .PayloadHex.Should()
            .Be(expected, "サーバーの新しいキーの blob（" + observed + "）");
        local
            .Items[12]
            .PayloadHex.Should()
            .Be(expected, "端末の新しいキーの blob（" + observed + "）");
        await ShouldMatchServerWithNothingPendingAsync(h, "端末とサーバーがそろう", ct);
    }
}
