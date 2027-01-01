using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 利用者のトリガーのある表への書き込み（区切り db-triggers のトリガーの世界の SQLite の系統）：直接の CRUD・グラフ保存・一括挿入と
/// 一括削除を、トリガーの種類（<see cref="UserTriggerWorld.SqliteKinds"/>）ごとに流すシナリオ
/// </summary>
/// <remarks>
/// <para>
/// どのシナリオも、種まきの後の最初の手でトリガーを張り（<see cref="OutsideSqlOp"/>）、戻り値（更新・削除の成否・保存した行の数・
/// 挿入と削除の件数）がトリガーの無い表と同じであることを期待の手で表明する。監査の種類は最後に監査の表を読み（トリガーがどの行で
/// 何回動いたか）、書き換えの種類は書き換えた memo を保存先の行で見る。
/// </para>
/// <para>
/// インメモリの保存先はトリガーを持たないので流さない（<see cref="OutsideSqlOp"/> の <c>Supports</c>）。SQL Server の系統
/// （QuickER 版と EF Core 版。OUTPUT 句・<c>@@ROWCOUNT</c>・SqlBulkCopy の FireTriggers が分岐する所）と EF Core の
/// PostgreSQL・MySQL・Oracle は、Docker で流す段（0.9.0 の後の段 A）で足す。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    private static IEnumerable<ParityScenario> TriggerScenarios()
    {
        foreach (var kind in UserTriggerWorld.SqliteKinds)
        {
            var slug = UserTriggerWorld.Slug(kind);
            var install = UserTriggerWorld
                .SqliteDdl(kind)
                .Select(ddl => (ParityOp)new OutsideSqlOp(ddl))
                .ToList();

            yield return new(
                $"user-trigger-{slug}-direct-crud",
                Basic,
                [.. install, .. DirectCrudOps(kind)],
                new ParityBackendOptions(WithHooks: false)
            );

            yield return new(
                $"user-trigger-{slug}-graph-save",
                Basic,
                [.. install, .. GraphSaveOps(kind)],
                new ParityBackendOptions(WithHooks: false)
            );

            yield return new(
                $"user-trigger-{slug}-bulk-insert-and-execute-delete",
                Basic,
                [.. install, .. BulkOps(kind)],
                new ParityBackendOptions(WithHooks: false)
            );
        }

        foreach (var scenario in ConditionColumnTriggerScenarios())
        {
            yield return scenario;
        }

        foreach (var scenario in OwnDeleteTriggerScenarios())
        {
            yield return scenario;
        }
    }

    /// <summary>
    /// カスケードの一括削除の条件の列（注文の金額）を、明細の削除のトリガーが書き換える表：消すと決めた注文は、明細を消した後に条件から
    /// 外れても消える（注文と明細が、全部消えるか全部残るか）
    /// </summary>
    /// <remarks>
    /// 行は、条件に合う注文（消した件数はトリガーの書いた行も、キーを控えた行も数えない）・続けてもう 1 度流す（控えたキーが次の削除へ
    /// 残らない）・0 件・途中の失敗（注文の削除をトリガーが断ると、明細も残る。その後の削除は普通に通る）・カスケードなしの削除。
    /// </remarks>
    private static IEnumerable<ParityScenario> ConditionColumnTriggerScenarios()
    {
        var cascade = new ExecuteDeleteOrdersOp(
            ParityOrderPredicate.AmountAtLeast100,
            CascadeDelete: true
        );
        string[] rest = ["customers/1", "customers/2", "orders/11", "orders/12", "order_lines/102"];

        yield return new(
            "user-trigger-condition-column-cascade-delete",
            Basic,
            [
                new OutsideSqlOp(UserTriggerWorld.SqliteConditionColumnDdl),
                cascade,
                ParityExpect.Outcome("trigger-condition-column-counts-rows", "rows=3"),
                ParityExpect.StateKeys("trigger-condition-column-deletes-all", rest),
                new InsertOp(new OrderRow(10, 1, 500m)),
                new InsertOp(new LineRow(100, 10, "pen", 1)),
                cascade,
                ParityExpect.Outcome("trigger-condition-column-second-counts-rows", "rows=2"),
                ParityExpect.StateKeys("trigger-condition-column-second-deletes-all", rest),
                cascade,
                ParityExpect.Outcome("trigger-condition-column-nothing-left", "rows=0"),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

        yield return new(
            "user-trigger-condition-column-cascade-delete-fails",
            Basic,
            [
                new OutsideSqlOp(UserTriggerWorld.SqliteConditionColumnDdl),
                new OutsideSqlOp(UserTriggerWorld.SqliteRefuseOrderDeleteDdl),
                cascade,
                ParityExpect.Throws("trigger-refused-cascade-delete-throws", "store-rejected"),
                ParityExpect.StateKeys(
                    "trigger-refused-cascade-delete-keeps-all",
                    LeftAfter(lines: [100, 101, 102])
                ),
                ParityExpect.StateRow(
                    "trigger-refused-cascade-delete-keeps-amount",
                    "orders/10",
                    "amount=100"
                ),
                new OutsideSqlOp(UserTriggerWorld.SqliteAllowOrderDeleteDdl),
                cascade,
                ParityExpect.Outcome("trigger-allowed-cascade-delete-counts-rows", "rows=3"),
                ParityExpect.StateKeys("trigger-allowed-cascade-delete-deletes-all", rest),
            ],
            new ParityBackendOptions(WithHooks: false)
        );
    }

    /// <summary>
    /// 全件必須の保存が消す行を、同じ保存の先の削除のトリガーが先に消す表：保存の始めに行があったことを確かめているので、行が無い競合にしない。
    /// 消さずに断ったトリガーの行と、保存の前にほかの者が消した行は、競合のまま。先に消えた行は、始めに行を確かめた全件必須の保存だけが数える
    /// </summary>
    private static IEnumerable<ParityScenario> OwnDeleteTriggerScenarios()
    {
        ParityOp[] removeBoth =
        [
            new LoadOp(S, "orders", 10),
            new AttachLineOp(S, 100),
            new AttachLineOp(S, 101),
            new MarkRemovedOp(S, "order_lines/100"),
            new MarkRemovedOp(S, "order_lines/101"),
        ];

        yield return new(
            "user-trigger-deletes-sibling-require-all",
            Basic,
            [
                new OutsideSqlOp(UserTriggerWorld.SqliteDeleteSiblingLineDdl),
                .. removeBoth,
                new SaveOp(S, RequireAll),
                ParityExpect.Outcome("trigger-deleted-sibling-counts-both", "rows=2"),
                ParityExpect.StateKeys("trigger-deleted-sibling-rows", LeftAfter(lines: [102])),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

        yield return new(
            "user-trigger-deletes-sibling-without-require-all",
            Basic,
            [
                new OutsideSqlOp(UserTriggerWorld.SqliteDeleteSiblingLineDdl),
                .. removeBoth,
                new SaveOp(S),
                ParityExpect.Outcome("trigger-deleted-sibling-default-counts", "rows=1"),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

        yield return new(
            "user-trigger-ignores-delete-require-all",
            Basic,
            [
                new OutsideSqlOp(UserTriggerWorld.SqliteIgnoreLineDeleteDdl),
                .. removeBoth,
                new SaveOp(S, RequireAll),
                ParityExpect.Throws(
                    "trigger-ignored-delete-not-found",
                    "SaveConflictException reason=NotFound key=101"
                ),
                ParityExpect.StateKeys(
                    "trigger-ignored-delete-keeps-all",
                    LeftAfter(lines: [100, 101, 102])
                ),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

        yield return new(
            "user-trigger-row-gone-before-save-require-all",
            Basic,
            [
                new OutsideSqlOp(UserTriggerWorld.SqliteDeleteSiblingLineDdl),
                .. removeBoth,
                new OutsideDeleteOp("order_lines", 101),
                new SaveOp(S, RequireAll),
                ParityExpect.Throws(
                    "row-gone-before-save-not-found",
                    "SaveConflictException reason=NotFound key=101"
                ),
            ],
            new ParityBackendOptions(WithHooks: false)
        );
    }

    /// <summary>
    /// 直接の CRUD：挿入・更新・行の無い更新（ほかの書き手が消した行）・削除・行の無い削除。トリガーの書いた行を数えず、戻り値は
    /// トリガーの無い表と同じ
    /// </summary>
    private static IEnumerable<ParityOp> DirectCrudOps(UserTriggerKind kind)
    {
        yield return new InsertOp(new OrderRow(20, 2, 5m, "new"));
        yield return new LoadOp(S, "orders", 10);
        yield return new EditMemoOp(S, 10, "edited");
        yield return new UpdateOrderOp(S);
        yield return ParityExpect.Outcome("trigger-update-is-true", "updated=True");
        yield return new InsertOp(new OrderRow(21, 2, 6m));
        yield return new LoadOp("B", "orders", 21);
        yield return new OutsideDeleteOp("orders", 21);
        yield return new EditMemoOp("B", 21, "gone");
        yield return new UpdateOrderOp("B");
        yield return ParityExpect.Outcome("trigger-update-of-gone-row-is-false", "updated=False");
        yield return new DeleteOp("orders", 11);
        yield return ParityExpect.Outcome("trigger-delete-is-true", "deleted=True");
        yield return new DeleteOp("orders", 99);
        yield return ParityExpect.Outcome(
            "trigger-delete-of-missing-row-is-false",
            "deleted=False"
        );

        if (UserTriggerWorld.Audits(kind))
        {
            yield return new OutsideScalarOp("audit", UserTriggerWorld.AuditReadSql);
            yield return ParityExpect.Outcome(
                "trigger-direct-crud-audited-once-per-row",
                "audit=orders:D:11,orders:D:21,orders:I:20,orders:I:21,orders:U:10"
            );
        }
        else
        {
            yield return ParityExpect.StateRow(
                "trigger-direct-crud-rewrote-updated-row",
                "orders/10",
                "memo='edited+'"
            );
            yield return ParityExpect.StateRow(
                "trigger-direct-crud-rewrote-inserted-row",
                "orders/20",
                "memo='new+'"
            );
        }
    }

    /// <summary>
    /// グラフ保存：新しい注文と明細の挿入、読んだ注文の更新・明細の更新と削除。保存した行の数はトリガーの書いた行を数えない
    /// </summary>
    private static IEnumerable<ParityOp> GraphSaveOps(UserTriggerKind kind)
    {
        yield return new NewRootOp(S, new OrderRow(22, 2, 7m, "graph"), RowState.Added);
        yield return new AddLineOp(S, new LineRow(110, 22, "cap", 1));
        yield return new SaveOp(S);
        yield return ParityExpect.Outcome("trigger-graph-insert-saves-two-rows", "rows=2");
        yield return new LoadOp("B", "orders", 10);
        yield return new AttachLineOp("B", 100);
        yield return new AttachLineOp("B", 101);
        yield return new EditMemoOp("B", 10, "edited");
        yield return new EditQuantityOp("B", 100, 9);
        yield return new MarkRemovedOp("B", "order_lines/101");
        yield return new SaveOp("B");
        yield return ParityExpect.Outcome("trigger-graph-update-saves-three-rows", "rows=3");

        if (UserTriggerWorld.Audits(kind))
        {
            yield return new OutsideScalarOp("audit", UserTriggerWorld.AuditReadSql);
            yield return ParityExpect.Outcome(
                "trigger-graph-save-audited-once-per-row",
                "audit=order_lines:D:101,order_lines:I:110,order_lines:U:100,orders:I:22,orders:U:10"
            );
        }
        else
        {
            yield return ParityExpect.StateRow(
                "trigger-graph-save-rewrote-updated-row",
                "orders/10",
                "memo='edited+'"
            );
            yield return ParityExpect.StateRow(
                "trigger-graph-save-rewrote-inserted-row",
                "orders/22",
                "memo='graph+'"
            );
        }
    }

    /// <summary>
    /// 一括挿入（行ごとにトリガーが動く）と、カスケードの一括削除（明細から消す）。件数はトリガーの書いた行を数えない
    /// （リモート面には無いので、QuickER 版と EF Core だけで流れる）
    /// </summary>
    private static IEnumerable<ParityOp> BulkOps(UserTriggerKind kind)
    {
        yield return new BulkInsertOp([
            new OrderRow(30, 2, 200m, "bulk"),
            new OrderRow(31, 2, 1m, "bulk"),
        ]);
        yield return ParityExpect.Outcome("trigger-bulk-insert-counts-rows", "inserted=2");
        yield return new ExecuteDeleteOrdersOp(
            ParityOrderPredicate.AmountAtLeast100,
            CascadeDelete: true
        );
        yield return ParityExpect.Outcome("trigger-execute-delete-counts-rows", "rows=4");

        if (UserTriggerWorld.Audits(kind))
        {
            yield return new OutsideScalarOp("audit", UserTriggerWorld.AuditReadSql);
            yield return ParityExpect.Outcome(
                "trigger-bulk-audited-once-per-row",
                "audit=order_lines:D:100,order_lines:D:101,orders:D:10,orders:D:30,orders:I:30,orders:I:31"
            );
        }
        else
        {
            yield return ParityExpect.StateRow(
                "trigger-bulk-insert-rewrote-each-row",
                "orders/31",
                "memo='bulk+'"
            );
        }
    }
}
