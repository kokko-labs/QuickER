using System.Collections.Generic;
using QuickER.Tests.GeneratedSyncModelFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// SyncRuntimeTestsBase から移したシナリオ（競合の収集・ServerWins・LocalWins・着地しなかった削除の記録・掃除の件数・
/// 1 回のランの中のアップロードとダウンロードの噛み合わせ）。表の写し方は <see cref="EngineBasicScenarios"/> の型の注と同じ。
/// </summary>
internal static partial class SyncModelScenarios
{
    private static IEnumerable<SyncModelScenario> EngineConflictsScenarios() =>
        [
            Moved(
                "conflict-collected-by-default-with-both-rows",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Rename(D1, 1, "local-wins?"),
                    Rename(SV, 1, "server-wins?"),
                    Plain(D1),
                    Expect
                        .Result(D1)
                        .Count("conflict *", 1)
                        .Single(
                            $"conflict {F} key=1 op=Upsert reason=ModifiedOnServer "
                                + "local=parent=* name=* server=parent=null name=server-wins?"
                        ),
                    Expect.Pending(D1).Exact($"{F} key=1 row=present"),
                ]
            ),
            Moved(
                "sw-discards-local-change",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Rename(D1, 1, "local-wins?"),
                    Rename(SV, 1, "server-wins"),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Contains("discarded=*").Absent("conflict *", "discarded=0"),
                    Expect.Rows(D1, F).Contains("1 parent=null name=server-wins"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            Moved(
                "sw-removes-local-insert-server-never-received",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Folder(D1, 6, name: "erin"),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect
                        .Result(D1)
                        .Contains("discarded=*", "deleted-locally=1")
                        .Absent("conflict *", "discarded=0"),
                    Expect.Rows(D1, F).Absent("6 *"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            Moved(
                "sw-restores-row-the-server-has-not-changed",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Rename(D1, 1, "local-edit"),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Contains("discarded=1").Absent("conflict *"),
                    Expect.Rows(D1, F).Contains("1 parent=null name=alice"),
                    Expect.Rows(SV, F).Contains("1 parent=null name=alice"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            Moved(
                "sw-restores-row-deleted-locally",
                [.. Seed(1, "alice", 11, "widget"), Line(SV, 12, 1, "gadget")],
                [
                    new DeleteItemOp(D1, Direct, 11),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Absent("conflict *"),
                    Expect.Rows(D1, I).Contains("11 folder=1 label=null code=c-11 title=widget"),
                    Expect.Rows(SV, I).Contains("11 *"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            Moved(
                "sw-removes-row-deleted-on-server",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new UpdateItemOp(D1, Direct, 11, 1, null, "c-11", "local-edit"),
                    new DeleteItemOp(SV, Direct, 11),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Absent("conflict *"),
                    Expect.Rows(D1, I).Absent("11 *"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            Moved(
                "sw-restore-does-not-advance-anchor",
                [.. Seed(1, "alice", 11, "widget"), .. Seed(2, "bob", 12, "gadget")],
                [
                    Rename(SV, 1, "server-p"),
                    Rename(SV, 2, "server-x"),
                    Rename(D1, 2, "local-x"),
                    new CaptureMirrorOp(D1, F, "2", "before"),
                    PlainOnly(D1, ModelSyncKind.Upload, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Contains("uploaded=0", "discarded=1").Absent("conflict *"),
                    Expect.Rows(D1, F).Contains("2 parent=null name=server-x"),
                    // エンジンは再開点を表ごとに別に持ち、戻した行の版の列をサーバーの版にする（続くダウンロードが戻した行より前の
                    // 版のフォルダー 1 を降ろす）
                    Expect.Mirror(D1, F).Contains("key=2 mirror=server before=changed"),
                    PlainOnly(D1, ModelSyncKind.Download, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Contains("downloaded=1"),
                    Expect
                        .Rows(D1, F)
                        .Contains("1 parent=null name=server-p", "2 parent=null name=server-x"),
                    Expect.Mirror(D1, F).Contains("key=2 mirror=server *"),
                ]
            ),
            Moved(
                "lw-overwrites-server-row",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Rename(D1, 1, "local-wins"),
                    Rename(SV, 1, "server-loses"),
                    Plain(D1, policy: SyncConflictPolicy.LocalWins),
                    Expect.Result(D1).Contains("uploaded=1").Absent("conflict *"),
                    Expect.Rows(SV, F).Contains("1 parent=null name=local-wins"),
                ]
            ),
            Moved(
                "lw-overwrites-duplicate-key-on-server",
                [],
                [
                    Folder(SV, 7, name: "server-side"),
                    Folder(D1, 7, name: "local-side"),
                    Plain(D1, policy: SyncConflictPolicy.LocalWins),
                    Expect.Result(D1).Contains("uploaded=1").Absent("conflict *"),
                    Expect.Rows(SV, F).Contains("7 parent=null name=local-side"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            Moved(
                "lw-resurrects-row-missing-on-server",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new DeleteItemOp(SV, Direct, 11),
                    new DeleteFolderOp(SV, Direct, 1),
                    Rename(D1, 1, "alice-local"),
                    Plain(D1, policy: SyncConflictPolicy.LocalWins),
                    Expect
                        .Result(D1)
                        .Contains("uploaded=1", "deleted-locally=1")
                        .Absent("conflict *"),
                    Expect.Rows(SV, F).Contains("1 parent=null name=alice-local"),
                    Expect.Rows(D1, F).Contains("1 *"),
                    Expect.Pending(D1).Empty(),
                    Plain(D1, policy: SyncConflictPolicy.LocalWins),
                    Expect
                        .Result(D1)
                        .Contains("uploaded=0", "downloaded=0", "deleted-locally=0")
                        .Absent("conflict *"),
                ]
            ),
            Moved(
                "ul-settles-more-journal-entries-than-one-in-clause",
                [],
                [
                    new BulkAddFoldersOp(
                        D1,
                        ModelBulkMode.Journaled,
                        ModelIdRanges.Range(1, 600),
                        "customer-"
                    ),
                    Expect.Pending(D1).Count($"{F} key=* row=present", 600),
                    Plain(D1),
                    Expect.Result(D1).Contains("uploaded=600").Absent("conflict *"),
                    Expect.Pending(D1).Empty(),
                    Expect.Rows(SV, F).Count("*", 601),
                ]
            ),
            Moved(
                "conflict-delete-of-row-updated-on-server",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new DeleteItemOp(D1, Direct, 11),
                    new UpdateItemOp(SV, Direct, 11, 1, null, "c-11", "widget-v2"),
                    Plain(D1),
                    Expect
                        .Result(D1)
                        .Count("conflict * op=Delete *", 1)
                        .Contains($"conflict {I} key=11 op=Delete reason=ModifiedOnServer *"),
                    Expect.Rows(SV, I).Contains("11 *"),
                ]
            ),
            // ローカルで作った行のキーがサーバーに既にある（DuplicateOnServer）× ServerWins：サーバーへ書かずに記録を捨て、
            // その行をサーバーから読み直して上書きする（docs のポリシー×競合の種類の表）
            Moved(
                "sw-duplicate-key-on-server-reloads-server-row",
                [],
                [
                    Folder(SV, 8, name: "server-side"),
                    Folder(D1, 8, name: "local-side"),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Contains("discarded=*").Absent("conflict *", "discarded=0"),
                    Expect.Rows(D1, F).Contains("8 parent=null name=server-side"),
                    Expect.Rows(SV, F).Contains("8 parent=null name=server-side"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            // 同じ形を単独の UploadAsync で：後にダウンロードが続かないので、ServerWins が自分でサーバーの行を読み直して上書き
            // する（SyncAsync の形は同じ実行のダウンロードがサーバーの行を降ろすので、読み直しが無くても揃う）
            Moved(
                "sw-duplicate-key-on-server-upload-only-reloads-server-row",
                [],
                [
                    Folder(SV, 6, name: "server-side"),
                    Folder(D1, 6, name: "local-side"),
                    PlainOnly(D1, ModelSyncKind.Upload, policy: SyncConflictPolicy.ServerWins),
                    Expect.Result(D1).Absent("conflict *"),
                    Expect.Rows(D1, F).Contains("6 parent=null name=server-side"),
                    Expect.Rows(SV, F).Contains("6 parent=null name=server-side"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            // 同じ形 × 後勝ち：競合にならず、ForceOverwrite でサーバーの行をローカルの内容へ更新する（docs の同じ表）
            Moved(
                "lww-duplicate-key-on-server-overwrites",
                [],
                [
                    Folder(SV, 9, name: "server-side"),
                    Folder(D1, 9, name: "local-side"),
                    Plain(D1, mode: SyncMode.LastWriteWins),
                    Expect.Result(D1).Contains("uploaded=1").Absent("conflict *"),
                    Expect.Rows(SV, F).Contains("9 parent=null name=local-side"),
                    Expect.Rows(D1, F).Contains("9 parent=null name=local-side"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            Moved(
                "conflict-duplicate-key-on-server-is-reported",
                [],
                [
                    Folder(SV, 7, name: "server-side"),
                    Folder(D1, 7, name: "local-side"),
                    PlainOnly(D1, ModelSyncKind.Upload),
                    Expect
                        .Result(D1)
                        .Count("conflict *", 1)
                        .Single($"conflict {F} key=7 * reason=DuplicateOnServer *"),
                    Expect.Rows(SV, F).Contains("7 parent=null name=server-side"),
                ]
            ),
            // サーバーと同じキーで端末が入れた行（DuplicateOnServer）を、端末が自分で消すと、送るものが無くなる。その行で
            // 止めていたダウンロードは、消した後の同期でサーバーの行を降ろす（同期のたびに先へ進めると、サーバーの行は
            // 二度と降りない）
            Moved(
                "conflict-duplicate-key-then-local-delete-brings-server-row-down",
                [],
                [
                    Folder(SV, 7, name: "server-side"),
                    Folder(D1, 7, name: "local-side"),
                    Plain(D1),
                    Expect
                        .Result(D1)
                        .Count("conflict *", 1)
                        .Single($"conflict {F} key=7 * reason=DuplicateOnServer *"),
                    Expect.Rows(D1, F).Contains("7 parent=null name=local-side"),
                    new DeleteFolderOp(D1, Direct, 7),
                    Plain(D1),
                    Expect.Result(D1).Absent("conflict *"),
                    Expect.Rows(D1, F).Contains("7 parent=null name=server-side"),
                    Expect.Rows(SV, F).Contains("7 parent=null name=server-side"),
                ]
            ),
            Moved(
                "ul-pending-edit-does-not-hide-other-rows-server-change",
                [.. Seed(1, "alice", 11, "widget"), .. Seed(2, "bob", 12, "gadget")],
                [
                    Rename(SV, 2, "bob-server"),
                    Rename(D1, 1, "alice-local"),
                    Plain(D1),
                    Expect.Result(D1).Contains("uploaded=1").Absent("conflict *"),
                    Expect.Rows(SV, F).Contains("1 parent=null name=alice-local"),
                    Expect.Rows(D1, F).Contains("2 parent=null name=bob-server"),
                ]
            ),
            Moved(
                "conflict-collected-row-keeps-local-content",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Rename(D1, 1, "local-edit"),
                    Rename(SV, 1, "server-edit"),
                    Plain(D1),
                    Expect
                        .Result(D1)
                        .Count("conflict *", 1)
                        .Single($"conflict {F} key=1 * reason=ModifiedOnServer *"),
                    Expect.Pending(D1).Exact($"{F} key=1 row=present"),
                    Expect.Rows(D1, F).Contains("1 parent=null name=local-edit"),
                ]
            ),
            Moved(
                "conflict-truncation-continues-following-tables-and-reads-parents",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    .. ConflictWithNewerServerRows(),
                    Plain(D1),
                    Expect
                        .Result(D1)
                        .Count("conflict *", 1)
                        .Single($"conflict {F} *")
                        .Absent("truncation *"),
                    Expect.Rows(D1, F).Contains("1 parent=null name=local-edit", "2 *"),
                    Expect.Rows(D1, I).Contains("12 *"),
                ]
            ),
            Moved(
                "conflict-delete-is-not-resurrected-by-same-run-download",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new DeleteItemOp(D1, Direct, 11),
                    new UpdateItemOp(SV, Direct, 11, 1, null, "c-11", "widget-v2"),
                    Plain(D1),
                    Expect
                        .Result(D1)
                        .Count("conflict *", 1)
                        .Single("conflict * op=Delete *")
                        .Absent("truncation *"),
                    Expect.Rows(D1, I).Absent("11 *"),
                ]
            ),
            Moved(
                "dl-server-update-after-upload-is-still-downloaded",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Rename(D1, 1, "alice-local"),
                    new ArmInterruptOp(
                        D1,
                        ModelInterruptPoint.BeforeServerFetch,
                        Rename(SV, 1, "alice-server-later")
                    ),
                    Plain(D1),
                    Expect.Result(D1).Contains("uploaded=1"),
                    // 上限を実行の始めに固定するサーバー役（実 SQL Server）では、取得の直前に書かれた版は上限より後なので
                    // その同期では降りず、次の同期で降りる
                    new WhenServerFixesCeilingOp(
                        [
                            Expect.Rows(D1, F).Contains("1 parent=null name=alice-local"),
                            Plain(D1),
                            Expect.Result(D1).Contains("downloaded=1"),
                        ],
                        []
                    ),
                    Expect.Rows(D1, F).Contains("1 parent=null name=alice-server-later"),
                ]
            ),
            // サーバーの他者が入れたキーへ、端末が同じキーの品目を入れて実行を挟まずに消す。端末の差し引きは何も書いていないが、
            // エンジンには挿入と削除の記録が残り、ServerWins の同期がその記録を捨ててサーバーの行で戻し、DiscardedByServerWins と
            // 報告する
            Moved(
                "sw-discards-insert-then-delete-on-key-taken-on-server",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    Line(SV, 21, 1, "server-row"),
                    Line(D1, 21, 1, "device-row"),
                    new DeleteItemOp(D1, Direct, 21),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    new ExpectLocalRowChangeOp(
                        D1,
                        I,
                        "21",
                        SyncLocalRowChangeReason.DiscardedByServerWins
                    ),
                    Expect
                        .Rows(D1, I)
                        .Contains("21 folder=1 label=null code=c-21 title=server-row"),
                ]
            ),
            // サーバーの他者が先に消した品目を端末が消し、その削除を送る前に同期がサーバーへの書き込みの失敗で止まる（フォルダーの
            // 編集を先に送るので失敗が確実に当たる）。その後サーバーの他者が同じキーで作り直すと、端末に残った削除の記録が Collect では
            // 削除の競合になり、ServerWins では捨てられて DiscardedByServerWins と報告される
            Moved(
                "sw-discards-delete-left-by-failed-run-after-recreate-elsewhere",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new DeleteItemOp(SV, Direct, 11),
                    new DeleteItemOp(D1, Direct, 11),
                    Rename(D1, 1, "alice-local"),
                    new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                    new ExpectThrowOp(D1),
                    Plain(D1, policy: SyncConflictPolicy.LocalWins),
                    Expect.Result(D1).Contains("exception *"),
                    Line(SV, 11, 1, "recreated"),
                    Plain(D1),
                    Expect
                        .Result(D1)
                        .Contains($"conflict {I} key=11 op=Delete reason=ModifiedOnServer*"),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    new ExpectLocalRowChangeOp(
                        D1,
                        I,
                        "11",
                        SyncLocalRowChangeReason.DiscardedByServerWins
                    ),
                    Expect.Rows(D1, I).Contains("11 folder=1 label=null code=c-11 title=recreated"),
                ]
            ),
            // 端末とサーバーが同じ品目を消し、Versioned × ServerWins の同期が端末の削除を捨てる（どちらにも行が無い）。行の
            // 状態は残らないので、端末が同じキーで作り直した品目は挿入として上がる（4 回目の効果測定の 4B1。状態が残ると版で守る
            // 更新として送られ MissingOnServer）
            Moved(
                "sw-discarded-delete-gone-on-server-then-reinsert-same-key-uploads",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new DeleteItemOp(SV, Direct, 11),
                    new DeleteItemOp(D1, Direct, 11),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Rows(D1, I).Absent("11 *"),
                    Expect.Pending(D1).Empty(),
                    Line(D1, 11, 1, "again"),
                    Plain(D1),
                    Expect.Result(D1).Contains("uploaded=1").Absent("conflict *", "exception *"),
                    Expect.Rows(SV, I).Contains("11 folder=1 label=null code=c-11 title=again"),
                ]
            ),
            // 同じ形で、その品目が表の最後の行だった：次の同期は、表を外で空にしたとみなして断らない（状態が残ると
            // SyncLocalTableEmptiedException）
            Moved(
                "sw-discarded-delete-gone-on-server-last-row-next-sync-runs",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new DeleteItemOp(SV, Direct, 11),
                    new DeleteItemOp(D1, Direct, 11),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Rows(D1, I).Empty(),
                    Plain(D1),
                    Expect.Result(D1).Absent("exception *"),
                ]
            ) with
            {
                OmitsTail = true,
            },
            // 端末の未送信の削除が送られていない実行は、端末とサーバーをそろえない（判定役の根拠の窓を始めない）：端末とサーバーが
            // 同じ品目を消した後、受信だけの実行・品目を除外した同期・送信が失敗した同期のどれかを流しても、端末の未送信の削除は
            // 残る。端末が同じキーで作り直した品目は、サーバーが知っていた行への更新として送られ MissingOnServer になり、その根拠は
            // サーバーの削除（判定役がこの実行で窓を始めると、根拠のない競合と取り違える）
            WindowNotSettled(
                "window-download-only-run-keeps-pending-delete-then-reinsert-reports-missing",
                [PlainOnly(D1, ModelSyncKind.Download)]
            ),
            WindowNotSettled(
                "window-sync-excluding-table-keeps-pending-delete-then-reinsert-reports-missing",
                [Sync(D1, excluded: [I])]
            ),
            WindowNotSettled(
                "window-failed-sync-keeps-pending-delete-then-reinsert-reports-missing",
                [new ArmFaultOp(D1, ModelFaultKind.ServerWrite), new ExpectThrowOp(D1), Plain(D1)]
            ),
            // 消えたキーの使い回しの形（6 本目の乱数の夜間の種で見つけた判定役の取りこぼし。どれも製品の振る舞いは docs どおりで、
            // 判定役が違反なしと答えることを表明する）
            // (1) 端末とサーバーが消したフォルダーを、端末が同じキーで作ってまた消す：その後の同期でも、端末はサーバーがそのキーを
            //     知らないと答える（判定役の観測は、両方に行の無いキーの削除の持ち分を「知らない」へ倒すことと食い違わない。夜間の
            //     種 133）
            Moved(
                "reuse-deleted-folder-key-added-and-deleted-again-server-does-not-know-it",
                [Folder(SV, 50, name: "f50")],
                [
                    new DeleteFolderOp(D1, Direct, 50),
                    new DeleteFolderOp(SV, Direct, 50),
                    Plain(D1, mode: SyncMode.LastWriteWins),
                    Folder(D1, 50, name: "f50-again"),
                    new DeleteFolderOp(D1, Direct, 50),
                    Plain(D1, mode: SyncMode.LastWriteWins),
                    Expect.Rows(D1, F).Absent("50 *"),
                    Expect.Rows(SV, F).Absent("50 *"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            // (2) サーバーに一度も届かなかった端末の行を端末が消した後、サーバーの他者が同じキーで別の行を作る：端末の削除は
            //     サーバーが知らない行の削除として送られずに捨てられ、端末はサーバーの行を受け取る（端末の削除の消失ではない。
            //     夜間の種 343）
            Moved(
                "reuse-key-server-creates-row-after-device-deletes-unknown-row-takes-server-row",
                [Folder(SV, 51, name: "f51")],
                [
                    Folder(D1, 1061, name: "f1061-local"),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins, propagateDeletes: false),
                    Expect.Rows(D1, F).Contains("1061 parent=null name=f1061-local"),
                    new DeleteFolderOp(D1, Direct, 1061),
                    Folder(SV, 1061, name: "f1061-server"),
                    Plain(D1),
                    Expect.Result(D1).Absent("conflict *"),
                    Expect.Rows(D1, F).Contains("1061 parent=null name=f1061-server"),
                    Expect.Pending(D1).Empty(),
                ]
            ),
            // (3) Versioned × ServerWins に品目の編集を捨てられた後、端末がその品目の blob だけを書き直す：blob の書き込みは捨てられた
            //     行の内容を戻さず、次の同期はサーバーの行の内容と端末の blob を上げる（夜間の種 654）
            Moved(
                "sw-discarded-row-edit-then-blob-only-write-uploads-blob-with-server-row",
                [.. Seed(1, "alice", 11, "widget")],
                [
                    new UpdateItemOp(D1, Direct, 11, 1, null, "c-11", "edited"),
                    Plain(D1, policy: SyncConflictPolicy.ServerWins),
                    Expect.Rows(D1, I).Contains("11 folder=1 label=null code=c-11 title=widget"),
                    new WritePayloadOp(D1, 11, "0D0D"),
                    Plain(D1),
                    Expect.Result(D1).Absent("conflict *"),
                    Expect.Rows(SV, I).Contains("11 folder=1 label=null code=c-11 title=widget"),
                    new ExpectPayloadOp(SV, 11, "0D0D"),
                ]
            ),
        ];

    /// <summary>
    /// 端末とサーバーが品目 11 を消し、<paramref name="unsettledRun"/>（端末の未送信の削除を送らない実行）の後に端末が同じキーで
    /// 作り直すと、次の Collect の同期は MissingOnServer を報告し、その後の ServerWins の同期で端末の作り直しは捨てられる
    /// </summary>
    private static SyncModelScenario WindowNotSettled(string name, ModelOp[] unsettledRun) =>
        Moved(
            name,
            [.. Seed(1, "alice", 11, "widget")],
            [
                new DeleteItemOp(SV, Direct, 11),
                new DeleteItemOp(D1, Direct, 11),
                .. unsettledRun,
                Expect.Pending(D1).Exact($"{I} key=11 row=gone"),
                Line(D1, 11, 1, "again"),
                Plain(D1),
                Expect
                    .Result(D1)
                    .Contains($"conflict {I} key=11 op=Upsert reason=MissingOnServer*"),
                Plain(D1, policy: SyncConflictPolicy.ServerWins),
                Expect.Pending(D1).Empty(),
            ]
        );

    /// <summary>
    /// ArrangeOrderConflictWithNewerServerRowsAsync の写し：フォルダー 1 に競合を作り、そのサーバー版より後ろに新しい親と
    /// その親を参照する子を置く
    /// </summary>
    private static ModelWriteOp[] ConflictWithNewerServerRows() =>
        [
            Rename(D1, 1, "local-edit"),
            Rename(SV, 1, "server-edit"),
            Folder(SV, 2, name: "bob"),
            Line(SV, 12, 2, "gizmo"),
        ];
}
