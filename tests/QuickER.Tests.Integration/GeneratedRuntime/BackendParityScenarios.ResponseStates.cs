using System.Collections.Generic;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 保存の後の行の状態と、消えた行がコレクションから外れることを、リモートの応答が直接の接続と同じに運ぶシナリオ
/// （<c>response-states-*</c>）
/// </summary>
/// <remarks>
/// <para>
/// 待つ間の編集と応答の組は <c>RemoteSaveResponseClientTests</c> が受け持つ。ここは、サーバーが応答に載せる状態と消した行が、直接の接続の
/// 答えと同じになる形だけを置く。
/// </para>
/// <para>
/// 2 か所に置いた 1 つの実体は、リモートのサーバーでは別々の 2 つの実体になる。フックが書き換えるのは先に見えたほう
/// （<see cref="ParityHookRecorder.FirstCopy"/>）。後のほうは保存が書かない（<c>GraphConsistency.IsUntracked</c>）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>保存の後もその行を見るためのスロット</summary>
    private const string Held = "held";

    /// <summary><see cref="HookTakesLineOut"/> の名前</summary>
    internal const string HookTakesLineOutName = "response-states-hook-takes-line-out";

    /// <summary><see cref="HookMovesLineOffDeletedOrder"/> の名前</summary>
    internal const string HookMovesLineName = "response-states-hook-moves-line-off-deleted-order";

    private static IEnumerable<ParityScenario> ResponseStateScenarios() =>
        [
            BelowDeletedOrder(),
            SameRowTwice("edited", ParityHookBehavior.EditRowThenContinue),
            SameRowTwice("removed", ParityHookBehavior.RemoveRowThenContinue),
            DeletedBelowOneParentHeldByAnother(),
            HookAddsDeletedLine(),
            HookKeepsDeletedOrder(cascadeDelete: true),
            HookKeepsDeletedOrder(cascadeDelete: false),
            HookKeepsDeletedHolder(cascadeDelete: true),
            HookKeepsDeletedHolder(cascadeDelete: false),
            DeletedChildSavedAsRoot(),
            HookRemovesSentOrder(cascadeDelete: true),
            HookRemovesSentOrder(cascadeDelete: false),
            HookSkipsOrderDeletion(cascadeDelete: true),
            HookSkipsOrderDeletion(cascadeDelete: false),
            HookTakesLineOut(),
            HookMovesLineOffDeletedOrder(),
        ];

    /// <summary>
    /// 顧客 1 の Before が、更新で送った明細 103 を注文 11 のコレクションから外す：保存は明細に手を付けないので、保存先も手元の状態もそのまま
    /// 残り、「残した」の印も付かない
    /// </summary>
    private static ParityScenario HookTakesLineOut() =>
        new(
            HookTakesLineOutName,
            HookEditSeeds,
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachOrderOp(S, "customers/1", 11, RowState.Updated),
                new AddChildOp(S, "orders/11", new LineRow(103, 11, "mug", 1), RowState.Updated),
                new KeepOp(S, "order_lines/103", Held),
                new SaveOp(S),
                ParityExpect.Outcome("hook-takes-line-out-saves-two-rows", "rows=2"),
                ParityExpect.StateRow("hook-takes-line-out-stored", "order_lines/103", "item=cup"),
                ParityExpect.SlotRowState(
                    "hook-takes-line-out-state",
                    Held,
                    "order_lines/103",
                    RowState.Updated
                ),
                ParityExpect.SlotRowKept("hook-takes-line-out-mark", Held, "order_lines/103", null),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(
                        "Update:customers/1",
                        ParityHookBehavior.TakeLinesOutThenContinue
                    )
                    {
                        Row = "orders/11",
                    },
                ]
            )
        );

    /// <summary>
    /// 削除が子へ広がらない保存で、顧客 1 の Before が、消す注文 13 の下の新しい明細 303 を、残る注文 14 へ移す：明細は注文 14 の下に
    /// 書かれ、手元の実体も新しい外部キーを持つ変更なしの行になる
    /// </summary>
    private static ParityScenario HookMovesLineOffDeletedOrder() =>
        new(
            HookMovesLineName,
            HookEditSeeds,
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachOrderOp(S, "customers/1", 13, RowState.Unchanged),
                new AttachOrderOp(S, "customers/1", 14, RowState.Unchanged),
                new AddChildOp(S, "orders/13", new LineRow(303, 13, "new", 1), RowState.Added),
                new KeepOp(S, "order_lines/303", Held),
                new MarkRemovedOp(S, "orders/13"),
                new SaveOp(S, new(CascadeDelete: false)),
                ParityExpect.Outcome("hook-moves-line-saves-three-rows", "rows=3"),
                ParityExpect.NoStateRow("hook-moves-line-order-gone", "orders/13"),
                ParityExpect.StateRow("hook-moves-line-stored", "order_lines/303", "order=14"),
                ParityExpect.SlotRow("hook-moves-line-value", Held, "order_lines/303", "order=14"),
                ParityExpect.SlotRowState(
                    "hook-moves-line-state",
                    Held,
                    "order_lines/303",
                    RowState.Unchanged
                ),
                ParityExpect.SlotRowKept("hook-moves-line-mark", Held, "order_lines/303", true),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(
                        "Update:customers/1",
                        ParityHookBehavior.MoveLinesThenContinue
                    )
                    {
                        Row = "customers/1",
                    },
                ]
            )
        );

    /// <summary>消す注文 11 の下の、変更なし・更新・新しい明細：注文と一緒に消え、状態はそのまま残る</summary>
    private static ParityScenario BelowDeletedOrder() =>
        new(
            "response-states-below-deleted-parent",
            [.. HookEditSeeds, new SeedOp(new LineRow(104, 11, "lid", 1))],
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachOrderOp(S, "customers/1", 11, RowState.Unchanged),
                new AddChildOp(S, "orders/11", new LineRow(103, 11, "cup", 1), RowState.Unchanged),
                new AddChildOp(S, "orders/11", new LineRow(104, 11, "lid", 2), RowState.Updated),
                new AddChildOp(S, "orders/11", new LineRow(303, 11, "new", 1), RowState.Added),
                new KeepOp(S, "orders/11", Held),
                new MarkRemovedOp(S, "orders/11"),
                new SaveOp(S),
                ParityExpect.Succeeds("below-deleted-saves"),
                ParityExpect.NoStateRow("below-deleted-order-gone", "orders/11"),
                ParityExpect.SlotKeys("below-deleted-order-left-the-graph", S, "customers/1"),
                ParityExpect.RootState("below-deleted-order", Held, RowState.Removed),
                ParityExpect.SlotRowState(
                    "below-deleted-unchanged-line",
                    Held,
                    "order_lines/103",
                    RowState.Unchanged
                ),
                ParityExpect.SlotRowState(
                    "below-deleted-updated-line",
                    Held,
                    "order_lines/104",
                    RowState.Updated
                ),
                ParityExpect.SlotRowState(
                    "below-deleted-new-line",
                    Held,
                    "order_lines/303",
                    RowState.Added
                ),
            ]
        );

    /// <summary>
    /// 連絡先 700 の 1 つの実体を、顧客 1 の 2 つのコレクション（owner・watcher）に変更なしで置き、顧客 1 の Before が書き換えるか、削除の
    /// 印を付ける：書き換えた値と状態が手元の実体へ届き、消えた行は両方のコレクションから外れる
    /// </summary>
    private static ParityScenario SameRowTwice(string change, ParityHookBehavior behavior)
    {
        var name = $"response-states-same-row-twice-{change}";
        var removed = behavior == ParityHookBehavior.RemoveRowThenContinue;
        var before = ParityFormat.Text(ParityHookRowValues.Before);

        return new(
            name,
            [.. HookEditSeeds, new SeedOp(new ContactRow(700, "old", 1, Watcher: 1))],
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachContactOp(S, "customers/1", 700, ParityContactRelation.Owner),
                new LinkContactOp(S, "customers/1", "contacts/700", ParityContactRelation.Watcher),
                new KeepOp(S, "contacts/700", Held),
                new SaveOp(S),
                ParityExpect.Outcome($"{name}-saves-two-rows", "rows=2"),
                removed
                    ? ParityExpect.NoStateRow($"{name}-deleted", "contacts/700")
                    : ParityExpect.StateRow($"{name}-stored", "contacts/700", $"label={before}"),
                ParityExpect.RootState(
                    $"{name}-state",
                    Held,
                    removed ? RowState.Removed : RowState.Unchanged
                ),
                ParityExpect.SlotRow(
                    $"{name}-value",
                    Held,
                    "contacts/700",
                    removed ? "label='old'" : $"label={before}"
                ),
                removed
                    ? ParityExpect.SlotKeys($"{name}-left-both", S, "customers/1")
                    : ParityExpect.SlotKeys(
                        $"{name}-stays-in-both",
                        S,
                        "customers/1",
                        "contacts/700",
                        "contacts/700"
                    ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:customers/1", behavior)
                    {
                        Row = "contacts/700" + ParityHookRecorder.FirstCopy,
                    },
                ]
            )
        );
    }

    /// <summary>
    /// 変更なしの連絡先 700 を、消す顧客 6（owner）と残る顧客 1（watcher）の両方が持つ：顧客 6 と一緒に消えるので、変更なしのままでも
    /// 顧客 1 のコレクションから外れる
    /// </summary>
    private static ParityScenario DeletedBelowOneParentHeldByAnother() =>
        new(
            "response-states-deleted-below-one-parent-held-by-another",
            [
                .. HookEditSeeds,
                new SeedOp(new CustomerRow(6, "Fay")),
                new SeedOp(new ContactRow(700, "old", 6, Watcher: 1)),
            ],
            [
                new NewRootOp("R", new CustomerRow(6, "Fay"), RowState.Removed),
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachContactOp(S, "customers/1", 700, ParityContactRelation.Watcher),
                new LinkContactFromOp("R", "customers/6", S, "contacts/700"),
                new SaveManyCustomersOp(["R", S]),
                ParityExpect.Outcome("held-by-another-saves-three-rows", "rows=3"),
                ParityExpect.NoStateRow("held-by-another-deleted", "contacts/700"),
                ParityExpect.SlotKeys("held-by-another-leaves-the-kept-parent", S, "customers/1"),
            ]
        );

    /// <summary>
    /// Before が注文 11 に、手元に無い明細 1905 を削除の印つきで足す：DB の行は消え、手元のグラフに足すものは無い（リモートの応答に載せる
    /// 位置が無くても、保存は成功する）
    /// </summary>
    private static ParityScenario HookAddsDeletedLine() =>
        new(
            "response-states-hook-adds-deleted-line",
            [.. HookEditSeeds, new SeedOp(new LineRow(1905, 11, "stored", 1))],
            [
                .. HookEditGraph(RowState.Updated),
                new SaveOp(S),
                ParityExpect.Outcome("hook-adds-deleted-line-saves-three-rows", "rows=3"),
                ParityExpect.NoStateRow("hook-adds-deleted-line-deleted", "order_lines/1905"),
                ParityExpect.LineOrder("hook-adds-deleted-line-lines", S, "orders/11", 103),
                ParityExpect.UnchangedRowsMatchStore("hook-adds-deleted-line-unchanged", S),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(
                        "Update:customers/1",
                        ParityHookBehavior.AddRemovedLineThenContinue
                    )
                    {
                        Row = "orders/11",
                    },
                ]
            )
        );

    /// <summary>
    /// 子へ広げない保存に、顧客 1 と、そのコレクションに居る削除の印の顧客 5 を別々の根として渡す：顧客 5 は消えるが、保存は顧客 1 の子を
    /// 歩かないので、コレクションからは外れない
    /// </summary>
    private static ParityScenario DeletedChildSavedAsRoot() =>
        new(
            "response-states-no-cascade-save-deleted-child-as-root",
            [.. Basic, new SeedOp(new CustomerRow(5, "Eve", Referrer: 1))],
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "edited"), RowState.Updated),
                new AddChildOp(
                    S,
                    "customers/1",
                    new CustomerRow(5, "Eve", Referrer: 1),
                    RowState.Removed
                ),
                new KeepOp(S, "customers/5", "child"),
                new SaveManyCustomersOp([S, "child"]) { Options = new(CascadeSave: false) },
                ParityExpect.Outcome("no-cascade-save-child-as-root-saves-two-rows", "rows=2"),
                ParityExpect.NoStateRow("no-cascade-save-child-as-root-deleted", "customers/5"),
                ParityExpect.SlotRowState(
                    "no-cascade-save-child-as-root-stays",
                    S,
                    "customers/5",
                    RowState.Removed
                ),
            ]
        );

    /// <summary>
    /// 更新で送った注文 13 に、顧客 1 の Before が削除の印を付ける：注文は消えてコレクションから外れ、その下の新しい明細 303 は、削除が子へ
    /// 広がってもそうでなくても、書かれずに新しいまま残る
    /// </summary>
    private static ParityScenario HookRemovesSentOrder(bool cascadeDelete)
    {
        var name =
            $"response-states-hook-removes-sent-order{(cascadeDelete ? "" : "-no-cascade-delete")}";

        return new(
            name,
            HookEditSeeds,
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachOrderOp(S, "customers/1", 13, RowState.Updated),
                new AddChildOp(S, "orders/13", new LineRow(303, 13, "new", 1), RowState.Added),
                new KeepOp(S, "orders/13", Held),
                new SaveOp(S, new(CascadeDelete: cascadeDelete)),
                ParityExpect.Succeeds($"{name}-saves"),
                ParityExpect.NoStateRow($"{name}-order-gone", "orders/13"),
                ParityExpect.NoStateRow($"{name}-line-not-stored", "order_lines/303"),
                ParityExpect.SlotKeys($"{name}-left-the-graph", S, "customers/1"),
                ParityExpect.RootState($"{name}-order", Held, RowState.Removed),
                ParityExpect.SlotRowState($"{name}-line", Held, "order_lines/303", RowState.Added),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(
                        "Update:customers/1",
                        ParityHookBehavior.RemoveRowThenContinue
                    )
                    {
                        Row = "orders/13",
                    },
                ]
            )
        );
    }

    /// <summary>
    /// 削除の印の注文 11 を、注文自身の Before が飛ばす：注文は印のまま残り、その下の更新した明細 103 は、削除が子へ広がれば消え、広がら
    /// なければ保存先も手元もそのまま残る
    /// </summary>
    private static ParityScenario HookSkipsOrderDeletion(bool cascadeDelete)
    {
        var name =
            $"response-states-hook-skips-order-deletion{(cascadeDelete ? "" : "-no-cascade-delete")}";

        return new(
            name,
            HookEditSeeds,
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachOrderOp(S, "customers/1", 11, RowState.Unchanged),
                new AddChildOp(S, "orders/11", new LineRow(103, 11, "mug", 1), RowState.Updated),
                new MarkRemovedOp(S, "orders/11"),
                new SaveOp(S, new(CascadeDelete: cascadeDelete)),
                ParityExpect.Succeeds($"{name}-saves"),
                cascadeDelete
                    ? ParityExpect.NoStateRow($"{name}-line-gone", "order_lines/103")
                    : ParityExpect.StateRow($"{name}-line-stored", "order_lines/103", "item=cup"),
                ParityExpect.SlotRowState($"{name}-order", S, "orders/11", RowState.Removed),
                ParityExpect.SlotRowState($"{name}-line", S, "order_lines/103", RowState.Updated),
            ],
            new ParityBackendOptions(
                HookRules: [new ParityHookRule("Delete:orders/11", ParityHookBehavior.Skip)]
            )
        );
    }

    /// <summary>
    /// 削除の印で送った注文 11 を、顧客 1 の Before が更新へ戻す：注文も、その下の更新した明細 103 も更新として書かれ、注文はコレクションに
    /// 残る。注文の Before が書き換えた明細の値も手元へ届く
    /// </summary>
    private static ParityScenario HookKeepsDeletedOrder(bool cascadeDelete)
    {
        var name =
            $"response-states-hook-keeps-deleted-order{(cascadeDelete ? "" : "-no-cascade-delete")}";

        return new(
            name,
            HookEditSeeds,
            [
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachOrderOp(S, "customers/1", 11, RowState.Unchanged),
                new AddChildOp(S, "orders/11", new LineRow(103, 11, "mug", 1), RowState.Updated),
                new MarkRemovedOp(S, "orders/11"),
                new SaveOp(S, new(CascadeDelete: cascadeDelete)),
                ParityExpect.Outcome($"{name}-saves-three-rows", "rows=3"),
                ParityExpect.StateRow($"{name}-line-stored", "order_lines/103", "discount=41.5"),
                ParityExpect.SlotRowState($"{name}-order", S, "orders/11", RowState.Unchanged),
                ParityExpect.SlotRowState($"{name}-line", S, "order_lines/103", RowState.Unchanged),
                ParityExpect.SlotRow($"{name}-line-value", S, "order_lines/103", "discount=41.5"),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:customers/1", ParityHookBehavior.KeepRowThenContinue)
                    {
                        Row = "orders/11",
                    },
                    new ParityHookRule("Update:orders/11", ParityHookBehavior.EditRowThenContinue)
                    {
                        Row = "order_lines/103",
                    },
                ]
            )
        );
    }

    /// <summary>
    /// 連絡先 700 の 1 つの実体を、削除の印で送った顧客 5（owner）と別の根の顧客 1（watcher）に変更なしで置く。顧客 6 の Before が顧客 5 を
    /// 更新へ戻し、顧客 5 の Before が連絡先を書き換える：削除の印の下の場所だけが変わっても、値と状態が手元の実体へ届く
    /// </summary>
    private static ParityScenario HookKeepsDeletedHolder(bool cascadeDelete)
    {
        var name =
            $"response-states-hook-keeps-deleted-holder{(cascadeDelete ? "" : "-no-cascade-delete")}";
        var before = ParityFormat.Text(ParityHookRowValues.Before);

        return new(
            name,
            [
                .. HookEditSeeds,
                new SeedOp(new CustomerRow(6, "Fay")),
                new SeedOp(new CustomerRow(5, "Eve", Referrer: 6)),
                new SeedOp(new ContactRow(700, "old", 5, Watcher: 1)),
            ],
            [
                new NewRootOp("R", new CustomerRow(6, "Fay", "vip"), RowState.Updated),
                new AddChildOp(
                    "R",
                    "customers/6",
                    new CustomerRow(5, "Eve", Referrer: 6),
                    RowState.Removed
                ),
                new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), RowState.Updated),
                new AttachContactOp(S, "customers/1", 700, ParityContactRelation.Watcher),
                new LinkContactFromOp("R", "customers/5", S, "contacts/700"),
                new SaveManyCustomersOp(["R", S]) { Options = new(CascadeDelete: cascadeDelete) },
                ParityExpect.Outcome($"{name}-saves-four-rows", "rows=4"),
                ParityExpect.StateRow($"{name}-stored", "contacts/700", $"label={before}"),
                ParityExpect.SlotRowState($"{name}-holder", "R", "customers/5", RowState.Unchanged),
                ParityExpect.SlotRowState($"{name}-state", S, "contacts/700", RowState.Unchanged),
                ParityExpect.SlotRow($"{name}-value", S, "contacts/700", $"label={before}"),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:customers/6", ParityHookBehavior.KeepRowThenContinue)
                    {
                        Row = "customers/5",
                    },
                    new ParityHookRule("Update:customers/5", ParityHookBehavior.EditRowThenContinue)
                    {
                        Row = "contacts/700" + ParityHookRecorder.FirstCopy,
                    },
                ]
            )
        );
    }
}
