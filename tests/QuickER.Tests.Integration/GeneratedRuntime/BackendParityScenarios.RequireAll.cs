using System.Collections.Generic;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 全件必須の保存（<c>SaveOptions.RequireAllOperations</c>）のシナリオ：Before が操作を断ると、保存は最初に断られた操作を名指しした
/// <c>SaveOperationRejectedException</c> で止まり、保存先も渡したグラフの状態も保存の前のまま
/// </summary>
/// <remarks>
/// <para>
/// 形は飛ばしの行（<see cref="SaveHookRuntimeScenarios"/>）と同じ 5 つ（複数形の保存の 2 番目の新しい行・更新・根の削除・新しい
/// 子・子の削除）。断られた操作は飛ばした操作と同じ観点（<c>skipped</c>）で比べ、リモートはフックの型の名前を運ばない
/// （<see cref="ParityStep.SameSkipsExceptRemoteHookType"/>）。断られた行の位置は、複数形の保存の 2 番目の根（位置 1）・1 つの
/// グラフの子（位置 1）・根（位置 0）を通る。
/// </para>
/// <para>
/// 断った保存の後に同じグラフを全件必須なしでもう一度保存し、飛ばしの行と同じ結果になることも見る（渡したグラフの状態が保存の
/// 前のままでなければ、2 回目の保存の結果が食い違う）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>全件必須の保存の引数</summary>
    private static ParitySaveOptions RequireAll => new(RequireAllOperations: true);

    /// <summary>全件必須で断られた保存の例外の型の名前</summary>
    private const string Rejected = "SaveOperationRejectedException";

    private static IEnumerable<ParityScenario> RequireAllScenarios()
    {
        foreach (var (reasonName, reason) in SkipReasons)
        {
            yield return RequireAllInsertRejected(reasonName, reason);
            yield return RequireAllUpdateRejected(reasonName, reason);
        }

        // 根の削除を断ると、先に Before を通った子の削除も書かれない（QuickER 版は子の削除と After を走らせてから巻き戻す）
        yield return new(
            "hook-require-all-root-delete-rejected",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new AttachLineOp(S, 101),
                new MarkRemovedOp(S, "orders/10"),
                new SaveOp(S, RequireAll),
                ParityExpect.Throws("require-all-root-delete-throws", Rejected),
                ParityExpect.Skipped(
                    "require-all-root-delete-names-root",
                    ParitySkip.Line("OrderEntity", "10", SaveOperation.Delete, null)
                ),
                ParityExpect.Hooks(
                    "require-all-root-delete-before",
                    "Before",
                    "Delete:order_lines/100",
                    "Delete:order_lines/101",
                    "Delete:orders/10"
                ),
                ParityExpect.RootState(
                    "require-all-root-delete-stays-removed",
                    S,
                    RowState.Removed
                ),
                ParityExpect.StateKeys(
                    "require-all-root-delete-keeps-everything",
                    LeftAfter(lines: [100, 101, 102])
                ),
            ],
            new ParityBackendOptions(SkipBefore: ["Delete:orders/10"])
        );

        // 新しい子の挿入を断ると、先に書いた新しい親も残らず、親も子も Added のまま
        yield return new(
            "hook-require-all-new-child-rejected",
            Basic,
            [
                new NewRootOp(S, new OrderRow(30, 1, 1m), RowState.Added),
                new AddLineOp(S, new LineRow(300, 30, "x", 1)),
                new KeepOp(S, "order_lines/300", "held"),
                new SaveOp(S, RequireAll),
                ParityExpect.Throws("require-all-new-child-throws", Rejected),
                ParityExpect.Skipped(
                    "require-all-new-child-names-child",
                    ParitySkip.Line("OrderLineEntity", "300", SaveOperation.Insert, null)
                ),
                ParityExpect.RootState(
                    "require-all-new-child-parent-stays-added",
                    S,
                    RowState.Added
                ),
                ParityExpect.RootState("require-all-new-child-stays-added", "held", RowState.Added),
                ParityExpect.StateKeys(
                    "require-all-new-child-writes-nothing",
                    LeftAfter(lines: [100, 101, 102])
                ),
                new SaveOp(S),
                ParityExpect.Skipped(
                    "require-all-new-child-resave-skips-child",
                    ParitySkip.Line("OrderLineEntity", "300", SaveOperation.Insert, null)
                ),
                ParityExpect.RootState(
                    "require-all-new-child-resave-saves-parent",
                    S,
                    RowState.Unchanged
                ),
            ],
            new ParityBackendOptions(SkipBefore: ["Insert:order_lines/300"])
        );

        // 子の削除を断ると、子は保存先に残って Removed のまま
        yield return new(
            "hook-require-all-child-delete-rejected",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new AttachLineOp(S, 101),
                new KeepOp(S, "order_lines/100", "held"),
                new MarkRemovedOp(S, "order_lines/100"),
                new SaveOp(S, RequireAll),
                ParityExpect.Throws("require-all-child-delete-throws", Rejected),
                ParityExpect.Skipped(
                    "require-all-child-delete-names-child",
                    ParitySkip.Line("OrderLineEntity", "100", SaveOperation.Delete, null)
                ),
                ParityExpect.RootState(
                    "require-all-child-delete-stays-removed",
                    "held",
                    RowState.Removed
                ),
                ParityExpect.StateKeys(
                    "require-all-child-delete-keeps-child",
                    LeftAfter(lines: [100, 101, 102])
                ),
            ],
            new ParityBackendOptions(SkipBefore: ["Delete:order_lines/100"])
        );

        // 対照：どの操作も断られなければ、全件必須の保存は普通に保存する
        yield return new(
            "hook-require-all-without-skip-saves",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new EditMemoOp(S, 10, "changed"),
                new SaveOp(S, RequireAll),
                ParityExpect.Succeeds("require-all-without-skip-succeeds"),
                ParityExpect.Skipped("require-all-without-skip-reports-nothing"),
                ParityExpect.RootState("require-all-without-skip-unchanged", S, RowState.Unchanged),
                ParityExpect.StateRow(
                    "require-all-without-skip-stored",
                    "orders/10",
                    "memo='changed'"
                ),
            ]
        );

        // D5：全件必須の保存では、行を消さなかった削除も NotFound の競合（既定の「行なし削除」の黙認＝F4 の差を使わない）。
        // 外した子への参照を持ったまま、その子を全件必須で直接もう一度保存する
        yield return new(
            "hook-require-all-removed-child-again-not-found",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new KeepOp(S, "order_lines/100", "held100"),
                new MarkRemovedOp(S, "order_lines/100"),
                new SaveOp(S),
                new SaveMemberOp("held100", "order_lines/100", RequireAll),
                ParityExpect.Throws(
                    "require-all-removed-child-again-not-found",
                    "SaveConflictException reason=NotFound"
                ),
                ParityExpect.RootState(
                    "require-all-removed-child-again-stays-removed",
                    "held100",
                    RowState.Removed
                ),
            ]
        );

        // 根の削除：読んだ後にほかの者が行を消した根を、全件必須で消す
        yield return new(
            "hook-require-all-root-delete-row-gone-not-found",
            Basic,
            [
                new LoadOp(S, "orders", 11),
                new OutsideDeleteOp("orders", 11),
                new MarkRemovedOp(S, "orders/11"),
                new SaveOp(S, RequireAll),
                ParityExpect.Throws(
                    "require-all-root-delete-row-gone-not-found",
                    "SaveConflictException reason=NotFound"
                ),
                ParityExpect.RootState(
                    "require-all-root-delete-row-gone-stays-removed",
                    S,
                    RowState.Removed
                ),
            ]
        );

        // カスケードの子の削除：読んだ後にほかの者が子を 1 つ消した根を、子ごと全件必須で消す。根も残りの子も消えない。
        // フックは付けない。DML の途中で止まった保存の Before の列は、QuickER 版が行ごとに Before → DML と並べ、EF Core 版と
        // インメモリが Before を先に全部流すので割れる（docs/code-generation-saving.md の「Differences by implementation target」の表。
        // 既知の違いの理由 HookStageOrderReason と同じ根拠）。この行が見るのは削除の結果
        yield return new(
            "hook-require-all-cascade-child-gone-not-found",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new AttachLineOp(S, 101),
                new OutsideDeleteOp("order_lines", 101),
                new MarkRemovedOp(S, "orders/10"),
                new SaveOp(S, RequireAll),
                ParityExpect.Throws(
                    "require-all-cascade-child-gone-not-found",
                    "SaveConflictException reason=NotFound"
                ),
                ParityExpect.RootState(
                    "require-all-cascade-child-gone-stays-removed",
                    S,
                    RowState.Removed
                ),
                ParityExpect.StateKeys(
                    "require-all-cascade-child-gone-keeps-rest",
                    LeftAfter(lines: [100, 102])
                ),
            ],
            new ParityBackendOptions(WithHooks: false)
        );
    }

    /// <summary>
    /// 複数形の保存の 2 番目の新しい行（位置 1）の挿入を断ると、1 番目の行も書かれず、どちらも Added のまま。同じ 2 行を
    /// 全件必須なしで保存し直すと、飛ばしの行と同じく 1 番目だけが保存される
    /// </summary>
    private static ParityScenario RequireAllInsertRejected(string reasonName, string? reason) =>
        new(
            WithReason("hook-require-all-insert-rejected", reasonName),
            Basic,
            [
                new NewRootOp("A", new CustomerRow(9, "Ivy"), RowState.Added),
                new NewRootOp("B", new CustomerRow(10, "Jo"), RowState.Added),
                new SaveManyCustomersOp(["A", "B"]) { Options = RequireAll },
                ParityExpect.Throws("require-all-insert-throws", Rejected),
                ParityExpect.Skipped(
                    "require-all-insert-names-second-row",
                    ParitySkip.Line("CustomerEntity", "10", SaveOperation.Insert, reason)
                ),
                ParityExpect.Hooks(
                    "require-all-insert-before",
                    "Before",
                    "Insert:customers/9",
                    "Insert:customers/10"
                ),
                ParityExpect.RootState("require-all-insert-first-stays-added", "A", RowState.Added),
                ParityExpect.RootState(
                    "require-all-insert-second-stays-added",
                    "B",
                    RowState.Added
                ),
                ParityExpect.StateKeys(
                    "require-all-insert-writes-nothing",
                    KeysWithCustomers(1, 2)
                ),
                new SaveManyCustomersOp(["A", "B"]),
                ParityExpect.Outcome("require-all-insert-resave-saves-one-row", "rows=1"),
                ParityExpect.RootState(
                    "require-all-insert-resave-first-saved",
                    "A",
                    RowState.Unchanged
                ),
                ParityExpect.StateKeys(
                    "require-all-insert-resave-rows",
                    KeysWithCustomers(1, 2, 9)
                ),
            ],
            SkipWithReason("Insert:customers/10", reason)
        );

    /// <summary>更新を断ると、保存先は元の値のまま・渡した行は Updated のまま</summary>
    private static ParityScenario RequireAllUpdateRejected(string reasonName, string? reason) =>
        new(
            WithReason("hook-require-all-update-rejected", reasonName),
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new EditMemoOp(S, 10, "changed"),
                new SaveOp(S, RequireAll),
                ParityExpect.Throws("require-all-update-throws", Rejected),
                ParityExpect.Skipped(
                    "require-all-update-names-row",
                    ParitySkip.Line("OrderEntity", "10", SaveOperation.Update, reason)
                ),
                ParityExpect.RootState("require-all-update-stays-updated", S, RowState.Updated),
                ParityExpect.StateRow("require-all-update-stored-row", "orders/10", "memo='first'"),
            ],
            SkipWithReason("Update:orders/10", reason)
        );
}
