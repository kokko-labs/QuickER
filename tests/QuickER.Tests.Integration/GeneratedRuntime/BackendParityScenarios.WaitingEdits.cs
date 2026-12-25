using System.Collections.Generic;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// リモートの保存の応答を待つ間に行を変えて、もう 1 度保存するシナリオ（<c>waiting-edit-*</c>）。待つ間の変更は次の保存が 1 回だけ書き、
/// 書いた行を挿入し直したり、別の行を黙って書いたりしない
/// </summary>
/// <remarks>
/// 直結の実装先は、保存の直後に同じ変更をする（<see cref="ParityBackend.EditWhileWaitingAsync"/>）ので、次の保存の答えがそろう。
/// </remarks>
public static partial class BackendParityScenarios
{
    private static IEnumerable<ParityScenario> WaitingEditScenarios()
    {
        foreach (var state in new[] { RowState.Added, RowState.Updated })
        {
            yield return WaitingLineEdit(
                state,
                "quantity",
                ParityWaitingEdit.Quantity,
                [
                    ParityExpect.Outcome("waiting-edit-second-save", "rows=1"),
                    ParityExpect.StateRow("waiting-edit-stored", "order_lines/103", "qty=9"),
                ]
            );
            // 状態の印に触らず列だけを変えた行も、書いた行として次の保存が更新する（新しい行を挿入し直さない）
            yield return WaitingLineEdit(
                state,
                "quantity-keeping-state",
                ParityWaitingEdit.QuantityKeepingState,
                [
                    ParityExpect.Outcome("waiting-edit-second-save", "rows=1"),
                    ParityExpect.StateRow("waiting-edit-stored", "order_lines/103", "qty=9"),
                ]
            );
            yield return WaitingLineEdit(
                state,
                "remove",
                ParityWaitingEdit.Remove,
                [
                    ParityExpect.Outcome("waiting-edit-second-save", "rows=1"),
                    ParityExpect.NoStateRow("waiting-edit-deleted", "order_lines/103"),
                ]
            );
            // 主キーの変更は、保存した行の更新では表せない。新しいキーの行が無いので競合になり、どちらのキーの行も書かない
            yield return WaitingLineEdit(
                state,
                "key",
                ParityWaitingEdit.Key,
                [
                    ParityExpect.Throws(
                        "waiting-edit-second-save",
                        "SaveConflictException reason=NotFound"
                    ),
                    ParityExpect.StateRow("waiting-edit-old-key-stays", "order_lines/103"),
                    ParityExpect.NoStateRow("waiting-edit-no-new-key", "order_lines/903"),
                ]
            );
        }

        // 消した行の印を待つ間に外しても、次の保存は挿入し直さない
        yield return WaitingUnmark(
            "updated",
            ParityWaitingEdit.RemovedToUpdated,
            ParityExpect.Throws("waiting-edit-second-save", "SaveConflictException reason=NotFound")
        );
        yield return WaitingUnmark(
            "unchanged",
            ParityWaitingEdit.RemovedToUnchanged,
            ParityExpect.Outcome("waiting-edit-second-save", "rows=0")
        );
        yield return WaitingUnmarkChild();
    }

    /// <summary>注文 11 の下の明細 103（挿入か更新）を、待つ間に変える</summary>
    private static ParityScenario WaitingLineEdit(
        RowState state,
        string name,
        ParityWaitingEdit edit,
        ParityOp[] expectations
    ) =>
        new(
            $"waiting-edit-{(state == RowState.Added ? "added" : "updated")}-line-{name}",
            state == RowState.Added
                ? Basic
                : [.. Basic, new SeedOp(new LineRow(103, 11, "cup", 1))],
            [
                new LoadOp(S, "orders", 11),
                new AddChildOp(S, "orders/11", new LineRow(103, 11, "cup", 2), state),
                new SaveEditedWhileWaitingOp(S, "order_lines/103", edit),
                ParityExpect.Outcome("waiting-edit-first-save", "rows=1"),
                new SaveOp(S),
                .. expectations,
            ]
        );

    /// <summary>注文 11 を消す保存の応答を待つ間に、その印を外す</summary>
    private static ParityScenario WaitingUnmark(
        string name,
        ParityWaitingEdit edit,
        ParityOp secondSave
    ) =>
        new(
            $"waiting-edit-removed-root-to-{name}",
            Basic,
            [
                new LoadOp(S, "orders", 11),
                new MarkRemovedOp(S, "orders/11"),
                new SaveEditedWhileWaitingOp(S, "orders/11", edit),
                ParityExpect.Outcome("waiting-edit-first-save", "rows=1"),
                new SaveOp(S),
                secondSave,
                ParityExpect.NoStateRow("waiting-edit-not-inserted-again", "orders/11"),
            ]
        );

    /// <summary>
    /// 明細 103 を消す保存の応答を待つ間に、その印を外して更新にする。直結の保存はもう明細を外しているが、リモートでは注文の下に残り、次の
    /// 保存が競合を知らせる
    /// </summary>
    private static ParityScenario WaitingUnmarkChild() =>
        new(
            "waiting-edit-removed-line-to-updated",
            [.. Basic, new SeedOp(new LineRow(103, 11, "cup", 1))],
            [
                new LoadOp(S, "orders", 11),
                new AddChildOp(S, "orders/11", new LineRow(103, 11, "cup", 1), RowState.Removed),
                new SaveEditedWhileWaitingOp(
                    S,
                    "order_lines/103",
                    ParityWaitingEdit.RemovedToUpdated
                ),
                ParityExpect.Outcome("waiting-edit-first-save", "rows=1"),
                new SaveOp(S),
                ParityExpect.ForKind(
                    ParityBackendKind.Ado,
                    ParityExpect.Outcome("waiting-edit-second-save-direct", "rows=0")
                ),
                ParityExpect.ForKind(
                    ParityBackendKind.Remote,
                    ParityExpect.Throws(
                        "waiting-edit-second-save-remote",
                        "SaveConflictException reason=NotFound"
                    )
                ),
                ParityExpect.ForKind(
                    ParityBackendKind.RemoteEfCoreOnly,
                    ParityExpect.Throws(
                        "waiting-edit-second-save-remote-ef-core",
                        "SaveConflictException reason=NotFound"
                    )
                ),
                ParityExpect.NoStateRow("waiting-edit-not-inserted-again", "order_lines/103"),
            ],
            CompareWithBaseline: false
        );
}
