using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>グラフ保存の書く順（削除を含む保存で、新しい行を後回しにしない形）のシナリオ</summary>
public static partial class BackendParityScenarios
{
    /// <summary>
    /// 削除を含む保存で、削除する行と値の重ならない新しい行は後回しにせず、グラフの順のまま書く。後回しにすると、元の親の削除が
    /// 子の付け替え（UPDATE）より先に走るか、新しい行を指す更新が新しい行の挿入より先に走り、NO ACTION の外部キーに阻まれる。
    /// 種はどれも顧客 Dan(4)・Eve(5) と、Dan を紹介者に持つ Fay(6)
    /// </summary>
    private static IEnumerable<ParityScenario> GraphSaveOrderScenarios()
    {
        // 子を新しい親（Added）へ付け替えてから元の親を消す
        yield return new(
            "graph-move-child-to-new-parent-and-delete-old-parent",
            MoveSeeds,
            [
                new NewRootOp("B", new CustomerRow(7, "Gil"), RowState.Added),
                new AddChildOp(
                    "B",
                    "customers/7",
                    new CustomerRow(6, "Fay", Referrer: 7),
                    RowState.Updated
                ),
                new NewRootOp("A", new CustomerRow(4, "Dan"), RowState.Removed),
                new SaveManyCustomersOp(["B", "A"]),
                ParityExpect.Succeeds("order-move-to-new-parent-succeeds"),
                ParityExpect.StateKeys(
                    "order-move-to-new-parent-rows",
                    KeysWithCustomers(1, 2, 5, 6, 7)
                ),
                ParityExpect.StateRow(
                    "order-move-to-new-parent-referrer",
                    "customers/6",
                    "referrer=7"
                ),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

        // 新しい親と、それを指すよう更新した別の根（子を新しい親のコレクションに入れない）を、行の削除と一緒に保存する。
        // 消すのは元の親 Dan(4) か、関係のない Eve(5)。どちらも新しい親とは値が重ならない
        yield return NewRowReferencedByAnotherRoot(
            "graph-new-row-referenced-by-another-root-deletes-old-parent",
            new CustomerRow(4, "Dan")
        );
        yield return NewRowReferencedByAnotherRoot(
            "graph-new-row-referenced-by-another-root-deletes-unrelated-row",
            new CustomerRow(5, "Eve")
        );

        // 同じ保存で消す行を、新しい行か、この保存で外部キーを変えた行が指す
        yield return NewReferenceToDeletedRow(
            "graph-new-row-names-deleted-row",
            new CustomerRow(7, "Gil", Referrer: 5),
            RowState.Added
        );
        yield return NewReferenceToDeletedRow(
            "graph-changed-foreign-key-names-deleted-row",
            new CustomerRow(6, "Fay", Referrer: 5),
            RowState.Updated
        );

        // 削除する親の下の新しい行（同じキーの行の在りか × 根の並び）
        foreach (var place in DeleteAddedUnderRemovedPlaces)
        {
            foreach (var removedFirst in new[] { true, false })
            {
                yield return DeleteAddedUnderRemoved(place, removedFirst);
            }
        }

        // 削除の印の子を持つカスケードのコレクションの形（List・配列・ReadOnlyCollection）× 子の状態
        foreach (var shape in Enum.GetValues<ParityCollectionShape>())
        {
            foreach (var removedChild in new[] { true, false })
            {
                yield return ReadOnlyCollectionWithChild(shape, removedChild);
            }
        }
    }

    /// <summary>
    /// 削除する親の下の新しい行と同じキーの行の在りか（別の親の下の新しい行・グラフの外の既存の行・無し＝対照・別の親の下の
    /// 既存の行〔変更なし・更新・削除〕）
    /// </summary>
    internal static IReadOnlyList<string> DeleteAddedUnderRemovedPlaces =>
        [
            "other-parent-added",
            "existing-outside-graph",
            "none",
            "other-parent-unchanged",
            "other-parent-updated",
            "other-parent-removed",
        ];

    /// <summary>
    /// 注文 10（明細 100・101）に新しい明細を足してから削除の印を付け、別の注文のメモを書き換えて、2 つの根を 1 回で保存する。
    /// 新しい明細は保存先に行を持たないので、削除の歩きは DELETE を送らず（フックは Before・After とも鳴る）、同じキーの行
    /// （注文 11 の下の新しい明細 104・グラフの外の既存の明細 102・注文 12 の下の既存の明細 102）を消さない。注文 12 の下の明細に
    /// 変更があっても、同じ行を 2 回書く保存とは数えず、その変更だけを書く。<paramref name="removedFirst"/> は削除する根を
    /// 先に渡すか（分岐の軸の台帳の項目 m6api-a1-delete-added-under-removed が照らす行）
    /// </summary>
    private static ParityScenario DeleteAddedUnderRemoved(string place, bool removedFirst)
    {
        var name =
            $"graph-delete-added-under-removed-{place}-{(removedFirst ? "removed-first" : "removed-last")}";
        // 同じキーの行が既存の行なら、明細 102（注文 12 の下）を指す
        var held =
            place is "other-parent-unchanged" or "other-parent-updated" or "other-parent-removed";
        var key = held || place == "existing-outside-graph" ? 102 : 104;
        var other = held ? 12 : 11;
        List<ParityOp> ops =
        [
            new LoadOp(S, "orders", 10),
            new AttachLineOp(S, 100),
            new AttachLineOp(S, 101),
            new AddLineOp(S, new LineRow(key, 10, "new", 1)),
            new MarkRemovedOp(S, "orders/10"),
            new LoadOp("B", "orders", other),
            new EditMemoOp("B", other, "kept"),
        ];

        if (place == "other-parent-added")
        {
            ops.Add(new AddLineOp("B", new LineRow(104, 11, "kept", 2)));
        }

        if (held)
        {
            ops.Add(new AttachLineOp("B", 102));
        }

        if (place == "other-parent-updated")
        {
            ops.Add(new EditQuantityOp("B", 102, 77));
        }
        else if (place == "other-parent-removed")
        {
            ops.Add(new MarkRemovedOp("B", "order_lines/102"));
        }

        ops.Add(new SaveManyOrdersOp(removedFirst ? [S, "B"] : ["B", S]));
        ops.Add(ParityExpect.Succeeds($"{name}-saves"));
        ops.Add(
            ParityExpect.StateKeys(
                $"{name}-rows",
                [
                    "customers/1",
                    "customers/2",
                    "orders/11",
                    "orders/12",
                    .. place == "other-parent-removed"
                        ? System.Array.Empty<string>()
                        : new[] { "order_lines/102" },
                    .. place == "other-parent-added"
                        ? new[] { "order_lines/104" }
                        : System.Array.Empty<string>(),
                ]
            )
        );

        switch (place)
        {
            case "other-parent-added":
                ops.Add(ParityExpect.StateRow($"{name}-other-row", "order_lines/104", "order=11"));
                break;
            case "existing-outside-graph":
                ops.Add(
                    ParityExpect.StateRow($"{name}-existing-row", "order_lines/102", "order=12")
                );
                break;
            case "other-parent-unchanged":
                ops.Add(ParityExpect.StateRow($"{name}-held-row", "order_lines/102", "order=12"));
                break;
            case "other-parent-updated":
                ops.Add(ParityExpect.StateRow($"{name}-held-row", "order_lines/102", "qty=77"));
                break;
        }

        ops.Add(
            HooksBeforeAndAfter(
                $"{name}-hooks",
                DeleteAddedUnderRemovedHooks(place, key, removedFirst)
            )
        );

        return new ParityScenario(name, Basic, ops);
    }

    /// <summary>
    /// 削除する親の下の新しい行の保存の Save フックの呼び出し（Before の列と After の列のそれぞれの順）。削除の歩きが新しい
    /// 行の DELETE を送らなくても変わらない（新しい行の Before・After の Delete は鳴る）。削除しない根が先に、削除が後に走る。
    /// 根を渡す順が変えるのは、2 つの根の下の削除の前後だけ
    /// </summary>
    private static string[] DeleteAddedUnderRemovedHooks(string place, int key, bool removedFirst)
    {
        string[] writes = place switch
        {
            "other-parent-added" => ["Update:orders/11", "Insert:order_lines/104"],
            "other-parent-updated" => ["Update:orders/12", "Update:order_lines/102"],
            "other-parent-unchanged" or "other-parent-removed" => ["Update:orders/12"],
            _ => ["Update:orders/11"],
        };
        string[] rootDeletion =
        [
            "Delete:order_lines/100",
            "Delete:order_lines/101",
            $"Delete:order_lines/{key}",
            "Delete:orders/10",
        ];
        string[] otherDeletion = place == "other-parent-removed" ? ["Delete:order_lines/102"] : [];

        return removedFirst
            ? [.. writes, .. rootDeletion, .. otherDeletion]
            : [.. writes, .. otherDeletion, .. rootDeletion];
    }

    /// <summary>
    /// 直前の手の Save フックの Before の列と After の列が、どちらも <paramref name="calls"/> の順と回数にちょうど一致する
    /// （Before と After の混ざり方は、比べ方の前提のテストが見る）
    /// </summary>
    private static ExpectOp HooksBeforeAndAfter(string label, string[] calls) =>
        new(
            label,
            e =>
            {
                var raw = e.Previous.RawHooks;
                var before = raw.Where(h => h.StartsWith("Before:", StringComparison.Ordinal))
                    .Select(h => h["Before:".Length..]);
                var after = raw.Where(h => h.StartsWith("After:", StringComparison.Ordinal))
                    .Select(h => h["After:".Length..]);

                return
                    raw.Count == calls.Length * 2
                    && before.SequenceEqual(calls, StringComparer.Ordinal)
                    && after.SequenceEqual(calls, StringComparer.Ordinal)
                    ? null
                    : $"hooks [{string.Join(", ", raw)}], expected Before and After each [{string.Join(", ", calls)}]";
            }
        );

    /// <summary>
    /// 注文 10 の明細 100・101 を読み、100 に削除の印を付けるか数量を書き換え、明細のコレクションを <paramref name="shape"/> へ
    /// 差し替えて保存する。削除の印の子を読み取り専用・固定長のコレクションが持つと、保存の後に削除した子をコレクションから
    /// 外せないので、どの実装先も書く前に <c>InvalidOperationException</c> で断り、フックも鳴らない。List と、更新だけの子は断らない
    /// （分岐の軸の台帳の項目 m6api-a1-readonly-collection-removed が照らす行）
    /// </summary>
    private static ParityScenario ReadOnlyCollectionWithChild(
        ParityCollectionShape shape,
        bool removedChild
    )
    {
        var name =
            $"graph-readonly-collection-{shape.ToString().ToLowerInvariant()}-{(removedChild ? "removed-child" : "updated-child")}";
        var refused = removedChild && shape != ParityCollectionShape.List;
        List<ParityOp> ops =
        [
            new LoadOp(S, "orders", 10),
            new AttachLineOp(S, 100),
            new AttachLineOp(S, 101),
            removedChild ? new MarkRemovedOp(S, "order_lines/100") : new EditQuantityOp(S, 100, 9),
            new ReplaceLinesWithReadOnlyOp(S, 10, shape),
            new SaveOp(S),
        ];

        if (refused)
        {
            ops.Add(ParityExpect.Throws($"{name}-refused", "InvalidOperationException"));
            ops.Add(ParityExpect.RawHooks($"{name}-fires-no-hook", []));
            ops.Add(
                ParityExpect.StateKeys($"{name}-writes-nothing", LeftAfter(lines: [100, 101, 102]))
            );
        }
        else
        {
            ops.Add(ParityExpect.Succeeds($"{name}-saves"));
            ops.Add(
                ParityExpect.StateKeys(
                    $"{name}-rows",
                    removedChild ? LeftAfter(lines: [101, 102]) : LeftAfter(lines: [100, 101, 102])
                )
            );

            if (removedChild)
            {
                ops.Add(ParityExpect.ChildrenOf($"{name}-child-taken-out", S, 101));
            }
        }

        return new ParityScenario(name, Basic, ops);
    }

    /// <summary>
    /// 顧客 Eve(5) の名前を Zoe に書き換えてから削除し（<paramref name="below"/> のときは紹介者 Dan(4) の根ごと削除する）、
    /// 別の根（新しい Gil(7) か、保存済みの Fay(6)）が Eve の名前を取る。保存先の Eve は削除まで元の名前を持つので、
    /// どの実装先も取る行を削除の後に書く
    /// </summary>
    private static ParityScenario TakesStoredValueOfEditedDeletedRow(
        bool below,
        RowState taker,
        bool takerFirst
    )
    {
        var name =
            $"graph-edited-then-deleted-{(below ? "child" : "root")}-value-taken-by-{(taker == RowState.Added ? "new" : "updated")}-{(takerFirst ? "taker-first" : "deleted-first")}";
        var takerId = taker == RowState.Added ? 7 : 6;
        List<ParityOp> ops = [];

        if (below)
        {
            ops.Add(new NewRootOp("D", new CustomerRow(4, "Dan"), RowState.Unchanged));
            ops.Add(
                new AddChildOp(
                    "D",
                    "customers/4",
                    new CustomerRow(5, "Eve", Referrer: 4),
                    RowState.Unchanged
                )
            );
            ops.Add(new EditCustomerOp("D", 5, NewName: "Zoe"));
            ops.Add(new MarkRemovedOp("D", "customers/4"));
        }
        else
        {
            ops.Add(new NewRootOp("D", new CustomerRow(5, "Eve", Referrer: 4), RowState.Unchanged));
            ops.Add(new EditCustomerOp("D", 5, NewName: "Zoe"));
            ops.Add(new MarkRemovedOp("D", "customers/5"));
        }

        ops.Add(new NewRootOp("T", new CustomerRow(takerId, "Eve"), taker));
        ops.Add(new SaveManyCustomersOp(takerFirst ? ["T", "D"] : ["D", "T"]));
        ops.Add(ParityExpect.Succeeds($"{name}-succeeds"));
        ops.Add(
            ParityExpect.StateKeys(
                $"{name}-rows",
                (below, taker) switch
                {
                    (true, RowState.Added) => KeysWithCustomers(1, 2, 6, 7),
                    (true, _) => KeysWithCustomers(1, 2, 6),
                    (false, RowState.Added) => KeysWithCustomers(1, 2, 4, 6, 7),
                    (false, _) => KeysWithCustomers(1, 2, 4, 6),
                }
            )
        );
        ops.Add(ParityExpect.StateRow($"{name}-taken", $"customers/{takerId}", "name=Eve"));

        return new ParityScenario(
            name,
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve", Referrer: 4)),
                new SeedOp(new CustomerRow(6, "Fay")),
            ],
            ops
        );
    }

    /// <summary>付け替えのシナリオの種（<see cref="Basic"/>＋Dan(4)・Eve(5)・Dan を紹介者に持つ Fay(6)）</summary>
    private static IReadOnlyList<ParityOp> MoveSeeds =>
        [
            .. Basic,
            new SeedOp(new CustomerRow(4, "Dan")),
            new SeedOp(new CustomerRow(5, "Eve")),
            new SeedOp(new CustomerRow(6, "Fay", Referrer: 4)),
        ];

    /// <summary>顧客 <paramref name="customers"/> と、<see cref="Basic"/> の注文・明細が残った保存先のキー</summary>
    private static string[] KeysWithCustomers(params int[] customers) =>
        [
            .. customers.Select(id => $"customers/{id}"),
            "orders/10",
            "orders/11",
            "orders/12",
            "order_lines/100",
            "order_lines/101",
            "order_lines/102",
        ];

    /// <summary>
    /// 同じ保存で消す Eve(5) を、書く行 <paramref name="writer"/> の外部キーが新しく指す。どの実装先も書く前に断り、何も書かない
    /// （サーバーの側で断るので、リモートは 500）
    /// </summary>
    private static ParityScenario NewReferenceToDeletedRow(
        string name,
        CustomerRow writer,
        RowState state
    ) =>
        new(
            name,
            MoveSeeds,
            [
                new NewRootOp("W", writer, state),
                new NewRootOp("X", new CustomerRow(5, "Eve"), RowState.Removed),
                new SaveManyCustomersOp(["W", "X"]),
                ParityExpect.OutcomeByKind(
                    $"{name}-refused",
                    "throws InvalidOperationException",
                    remote: ParityStep.StoreRejected,
                    remoteEfCoreOnly: ParityStep.StoreRejected
                ),
                ParityExpect.StateKeys($"{name}-rows", KeysWithCustomers(1, 2, 4, 5, 6)),
                ParityExpect.StateRow($"{name}-referrer", "customers/6", "referrer=4"),
            ],
            new ParityBackendOptions(WithHooks: false),
            CompareWithBaseline: false
        );

    /// <summary>新しい親 Gil(7)・それを指す Fay(6)・消す行 <paramref name="deleted"/> を、別々の根として 1 回で保存する</summary>
    private static ParityScenario NewRowReferencedByAnotherRoot(string name, CustomerRow deleted) =>
        new(
            name,
            MoveSeeds,
            [
                new NewRootOp("D", new CustomerRow(7, "Gil"), RowState.Added),
                new NewRootOp("C", new CustomerRow(6, "Fay", Referrer: 7), RowState.Updated),
                new NewRootOp("X", deleted, RowState.Removed),
                new SaveManyCustomersOp(["D", "C", "X"]),
                ParityExpect.Succeeds("order-referenced-new-row-succeeds"),
                ParityExpect.StateKeys(
                    "order-referenced-new-row-rows",
                    deleted.Id == 4
                        ? KeysWithCustomers(1, 2, 5, 6, 7)
                        : KeysWithCustomers(1, 2, 4, 6, 7)
                ),
                ParityExpect.StateRow(
                    "order-referenced-new-row-referrer",
                    "customers/6",
                    "referrer=7"
                ),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

    /// <summary>
    /// グラフ保存が書くのはカスケードの閉包だけで、親への逆参照（<c>line.Order</c>・<c>order.Customer</c>）は辿らない。
    /// 逆参照まで辿ると、子を 1 件削除したときに親と兄弟まで削除し、別インスタンスの
    /// 同じ親を 2 つ持つグラフで追跡が衝突し、保存を頼んでいない親を書く。EF Core が逆参照を埋める形（Include で読む＝fix-up）に
    /// しないと EF Core が TrackGraph へ戻った退行を捕まえないので、読みは Include の手（全機能面・リモートなし）にする。
    /// 元のテストは Save フックを登録しないので、フックなしで流す
    /// </summary>
    private static IEnumerable<ParityScenario> GraphSaveRuntimeScenarios()
    {
        var noHooks = new ParityBackendOptions(WithHooks: false);

        // 親のコレクション経由で読んだ明細 1 件を、明細のリポジトリから直接保存すると、その 1 行だけが消える
        yield return new(
            "graph-include-delete-child-saved-from-child",
            Basic,
            [
                new LoadOrderWithLinesOp(S, 10),
                new MarkRemovedOp(S, "order_lines/100"),
                new SaveMemberOp(S, "order_lines/100"),
                ParityExpect.Outcome("include-child-saved-from-child-rows", "rows=1"),
                ParityExpect.StateKeys(
                    "include-child-saved-from-child-left",
                    LeftAfter(lines: [101, 102])
                ),
            ],
            noHooks
        );

        // 親を Include して読んだ明細を削除して保存しても、親は消えない
        yield return new(
            "graph-include-delete-child-with-parent-included",
            Basic,
            [
                new LoadWithParentOp(S, "order_lines", 100, ParityParentInclude.LineOrder),
                new MarkRemovedOp(S, "order_lines/100"),
                new SaveOp(S),
                ParityExpect.Outcome("include-child-with-parent-rows", "rows=1"),
                ParityExpect.StateKeys(
                    "include-child-with-parent-left",
                    LeftAfter(lines: [101, 102])
                ),
            ],
            noHooks
        );

        // 注文を根に明細 1 件を削除して保存すると、兄弟の明細は残る
        yield return new(
            "graph-include-delete-child-through-root-keeps-siblings",
            Basic,
            [
                new LoadOrderWithLinesOp(S, 10),
                new MarkRemovedOp(S, "order_lines/101"),
                new SaveOp(S),
                ParityExpect.Outcome("include-child-through-root-rows", "rows=1"),
                ParityExpect.StateKeys(
                    "include-child-through-root-left",
                    LeftAfter(lines: [100, 102])
                ),
            ],
            noHooks
        );

        // 同じ顧客を別インスタンスで持つ注文 2 件をまとめて保存できる（追跡が衝突しない）
        yield return new(
            "graph-include-save-roots-sharing-parent-key",
            Basic,
            [
                new LoadWithParentOp("O1", "orders", 10, ParityParentInclude.OrderCustomer),
                new LoadWithParentOp("O2", "orders", 11, ParityParentInclude.OrderCustomer),
                ParityExpect.DistinctParents(
                    "include-sharing-parent-separate-instances",
                    "O1",
                    "orders/10",
                    "O2",
                    "orders/11"
                ),
                new EditMemoOp("O1", 10, "first-edited"),
                new EditMemoOp("O2", 11, "second-edited"),
                new SaveManyOrdersOp(["O1", "O2"]),
                ParityExpect.Outcome("include-sharing-parent-rows", "rows=2"),
                ParityExpect.StateRow(
                    "include-sharing-parent-first",
                    "orders/10",
                    "memo='first-edited'"
                ),
                ParityExpect.StateRow(
                    "include-sharing-parent-second",
                    "orders/11",
                    "memo='second-edited'"
                ),
            ],
            noHooks
        );

        // Include した親の変更は書かず、親の RowState も触らない
        yield return new(
            "graph-include-save-child-does-not-write-parent",
            Basic,
            [
                new LoadWithParentOp(S, "orders", 10, ParityParentInclude.OrderCustomer),
                new EditIncludedParentOp(S, "orders/10", "changed"),
                new EditMemoOp(S, 10, "edited"),
                new SaveOp(S),
                ParityExpect.Outcome("include-parent-not-written-rows", "rows=1"),
                ParityExpect.RootState(
                    "include-parent-not-written-root-unchanged",
                    S,
                    RowState.Unchanged
                ),
                ParityExpect.ParentRowState(
                    "include-parent-not-written-parent-updated",
                    S,
                    "orders/10",
                    RowState.Updated
                ),
                ParityExpect.StateRow(
                    "include-parent-not-written-memo",
                    "orders/10",
                    "memo='edited'"
                ),
                ParityExpect.StateRow(
                    "include-parent-not-written-parent-note",
                    "customers/1",
                    "note='vip'"
                ),
            ],
            noHooks
        );

        // cascadeSave=false でも、削除の根の子孫は cascadeDelete で子から消える（Include で読んだ形と、リモートでも組める形）
        yield return new(
            "graph-include-delete-root-without-cascade-save",
            Basic,
            [
                new LoadOrderWithLinesOp(S, 10),
                new MarkRemovedOp(S, "orders/10"),
                new SaveOp(S, new ParitySaveOptions(CascadeSave: false, CascadeDelete: true)),
                ParityExpect.Outcome("delete-root-without-cascade-save-rows", "rows=3"),
                ParityExpect.StateKeys(
                    "delete-root-without-cascade-save-left",
                    "customers/1",
                    "customers/2",
                    "orders/11",
                    "orders/12",
                    "order_lines/102"
                ),
            ],
            noHooks
        );
        yield return new(
            "graph-delete-root-without-cascade-save-attached",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new AttachLineOp(S, 101),
                new MarkRemovedOp(S, "orders/10"),
                new SaveOp(S, new ParitySaveOptions(CascadeSave: false, CascadeDelete: true)),
                ParityExpect.Outcome("delete-attached-root-without-cascade-save-rows", "rows=3"),
                ParityExpect.StateKeys(
                    "delete-attached-root-without-cascade-save-left",
                    "customers/1",
                    "customers/2",
                    "orders/11",
                    "orders/12",
                    "order_lines/102"
                ),
            ],
            noHooks
        );

        // 注文を別の顧客へ付け替えて元の顧客を削除する（顧客 → 注文は CASCADE。削除が先に走ると付け替えた注文まで消える）
        yield return MoveOrderAndDeleteOldCustomer(
            "graph-move-order-and-delete-old-customer-removed-first",
            ["A", "B"]
        );
        yield return MoveOrderAndDeleteOldCustomer(
            "graph-move-order-and-delete-old-customer-kept-first",
            ["B", "A"]
        );

        // J3：削除する行の一意な値（顧客の name）を別の行の更新が取る。削除する顧客は子（注文と明細）を持つ
        yield return UpdatedTakesUniqueValueOfDeletedRowWithChildren(
            "graph-updated-row-takes-unique-value-of-deleted-row-with-children-updated-first",
            ["U", "R"]
        );
        yield return UpdatedTakesUniqueValueOfDeletedRowWithChildren(
            "graph-updated-row-takes-unique-value-of-deleted-row-with-children-removed-first",
            ["R", "U"]
        );

        // 4HB4：同じ保存の更新が手放した一意な値（顧客の name）を、後ろの更新が取る連鎖。書く順は A(4)・B(6)・C(5) で、
        // B は A の手放す Dan を、C は B の手放す Fay を取る。C のキーは B より小さいので、同じ表の更新をキーの順に並べる
        // EF Core では、連鎖の 2 段目（C が B の値を取る）を手放す側より先に書かないことをこの形だけが確かめる
        yield return new(
            "graph-updated-rows-take-unique-values-released-in-chain-against-keys",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
                new SeedOp(new CustomerRow(6, "Fay")),
            ],
            [
                new NewRootOp("A", new CustomerRow(4, "Zed"), RowState.Updated),
                new NewRootOp("B", new CustomerRow(6, "Dan"), RowState.Updated),
                new NewRootOp("C", new CustomerRow(5, "Fay"), RowState.Updated),
                new SaveManyCustomersOp(["A", "B", "C"]),
                ParityExpect.Succeeds("released-chain-succeeds"),
                ParityExpect.Outcome("released-chain-rows", "rows=3"),
                ParityExpect.StateRow("released-chain-first", "customers/4", "name=Zed"),
                ParityExpect.StateRow("released-chain-second", "customers/6", "name=Dan"),
                ParityExpect.StateRow("released-chain-third", "customers/5", "name=Fay"),
            ],
            noHooks
        );

        // 4HB4：同じ連鎖を、取る行を手放す行より前に渡す（C・B・A の順）。どの実装先も A → B → C の順に書いて通り、After も
        // その順に鳴る（GraphSavePlan が取る行を手放す行の後ろへ送る）
        yield return new(
            "graph-updated-rows-take-unique-values-released-taker-first",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
                new SeedOp(new CustomerRow(6, "Fay")),
            ],
            [
                new NewRootOp("C", new CustomerRow(5, "Fay"), RowState.Updated),
                new NewRootOp("B", new CustomerRow(6, "Dan"), RowState.Updated),
                new NewRootOp("A", new CustomerRow(4, "Zed"), RowState.Updated),
                new SaveManyCustomersOp(["C", "B", "A"]),
                ParityExpect.Succeeds("taker-first-chain-succeeds"),
                ParityExpect.Outcome("taker-first-chain-rows", "rows=3"),
                ParityExpect.StateRow("taker-first-chain-first", "customers/4", "name=Zed"),
                ParityExpect.StateRow("taker-first-chain-second", "customers/6", "name=Dan"),
                ParityExpect.StateRow("taker-first-chain-third", "customers/5", "name=Fay"),
            ]
        );

        // 7EN2：根が紹介先の手放す名前を、その紹介先が別の紹介先の手放す名前を取る（連鎖が取る行の下にある）
        yield return new(
            "graph-updated-root-takes-unique-value-released-in-chain-below",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve", Referrer: 4)),
                new SeedOp(new CustomerRow(6, "Fay", Referrer: 4)),
            ],
            [
                new NewRootOp("A", new CustomerRow(4, "Eve"), RowState.Updated),
                new AddChildOp(
                    "A",
                    "customers/4",
                    new CustomerRow(5, "Fay", Referrer: 4),
                    RowState.Updated
                ),
                new AddChildOp(
                    "A",
                    "customers/4",
                    new CustomerRow(6, "Gil", Referrer: 4),
                    RowState.Updated
                ),
                new SaveOp("A"),
                ParityExpect.Succeeds("chain-below-taker-succeeds"),
                ParityExpect.Outcome("chain-below-taker-rows", "rows=3"),
                ParityExpect.StateRow("chain-below-taker-root", "customers/4", "name=Eve"),
                ParityExpect.StateRow("chain-below-taker-middle", "customers/5", "name=Fay"),
                ParityExpect.StateRow("chain-below-taker-last", "customers/6", "name=Gil"),
            ]
        );

        // 7EN2：2 つの根が、互いに相手の紹介先の手放す名前を取る（取る行と手放す行が 2 本の木に交差する）
        yield return new(
            "graph-updated-roots-take-unique-values-released-below-each-other",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
                new SeedOp(new CustomerRow(6, "Fay", Referrer: 4)),
                new SeedOp(new CustomerRow(7, "Gus", Referrer: 5)),
            ],
            [
                new NewRootOp("A", new CustomerRow(4, "Gus"), RowState.Updated),
                new AddChildOp(
                    "A",
                    "customers/4",
                    new CustomerRow(6, "Hal", Referrer: 4),
                    RowState.Updated
                ),
                new NewRootOp("B", new CustomerRow(5, "Fay"), RowState.Updated),
                new AddChildOp(
                    "B",
                    "customers/5",
                    new CustomerRow(7, "Ivy", Referrer: 5),
                    RowState.Updated
                ),
                new SaveManyCustomersOp(["A", "B"]),
                ParityExpect.Succeeds("crossed-roots-succeeds"),
                ParityExpect.Outcome("crossed-roots-rows", "rows=4"),
                ParityExpect.StateRow("crossed-roots-first", "customers/4", "name=Gus"),
                ParityExpect.StateRow("crossed-roots-second", "customers/5", "name=Fay"),
            ]
        );

        // 7EN3：一意な値（顧客の name）を書き換えてから削除した行の、保存先に残る元の値を、同じ保存の別の行が取る。
        // 消す行の置き場所（根・消す根の下）× 取る行（新しい行・更新する行）× 根の順
        foreach (var below in new[] { false, true })
        {
            foreach (var taker in new[] { RowState.Added, RowState.Updated })
            {
                foreach (var takerFirst in new[] { true, false })
                {
                    yield return TakesStoredValueOfEditedDeletedRow(below, taker, takerFirst);
                }
            }
        }

        // 4HB4：根が自分の紹介先の手放す名前を取る（取る行が手放す行の祖先）。どの実装先も紹介先を先に書き、根を後に書く
        yield return new(
            "graph-updated-root-takes-unique-value-released-by-referral",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve", Referrer: 4)),
            ],
            [
                new NewRootOp("A", new CustomerRow(4, "Eve"), RowState.Updated),
                new AddChildOp(
                    "A",
                    "customers/4",
                    new CustomerRow(5, "Ann", Referrer: 4),
                    RowState.Updated
                ),
                new SaveOp("A"),
                ParityExpect.Succeeds("root-takes-from-referral-succeeds"),
                ParityExpect.Outcome("root-takes-from-referral-rows", "rows=2"),
                ParityExpect.StateRow("root-takes-from-referral-root", "customers/4", "name=Eve"),
                ParityExpect.StateRow(
                    "root-takes-from-referral-referral",
                    "customers/5",
                    "name=Ann"
                ),
            ]
        );

        // 4HB4：紹介先どうしで、前の紹介先が後ろの紹介先の手放す名前を取る。どの実装先も後ろの紹介先を先に書く
        yield return new(
            "graph-updated-referral-takes-unique-value-released-by-later-referral",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve", Referrer: 4)),
                new SeedOp(new CustomerRow(6, "Fay", Referrer: 4)),
            ],
            [
                new NewRootOp("A", new CustomerRow(4, "Dan"), RowState.Unchanged),
                new AddChildOp(
                    "A",
                    "customers/4",
                    new CustomerRow(5, "Fay", Referrer: 4),
                    RowState.Updated
                ),
                new AddChildOp(
                    "A",
                    "customers/4",
                    new CustomerRow(6, "Gus", Referrer: 4),
                    RowState.Updated
                ),
                new SaveOp("A"),
                ParityExpect.Succeeds("referral-takes-from-later-referral-succeeds"),
                ParityExpect.Outcome("referral-takes-from-later-referral-rows", "rows=2"),
                ParityExpect.StateRow(
                    "referral-takes-from-later-referral-first",
                    "customers/5",
                    "name=Fay"
                ),
                ParityExpect.StateRow(
                    "referral-takes-from-later-referral-second",
                    "customers/6",
                    "name=Gus"
                ),
            ]
        );

        // 4HB4：後回しの行（消す顧客 4 の名前 Dan を取る顧客 5）の下で、前の紹介先 6 が後ろの紹介先 7 の手放す名前 Gus を取る。
        // 手放しと取りは削除の後の 3 段目の中で起き、どの実装先も紹介先 7 を 6 より先に書く
        yield return new(
            "graph-held-back-referral-takes-unique-value-released-by-later-referral",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
                new SeedOp(new CustomerRow(6, "Fay", Referrer: 5)),
                new SeedOp(new CustomerRow(7, "Gus", Referrer: 5)),
            ],
            [
                new NewRootOp("U", new CustomerRow(5, "Dan"), RowState.Updated),
                new AddChildOp(
                    "U",
                    "customers/5",
                    new CustomerRow(6, "Gus", Referrer: 5),
                    RowState.Updated
                ),
                new AddChildOp(
                    "U",
                    "customers/5",
                    new CustomerRow(7, "Hal", Referrer: 5),
                    RowState.Updated
                ),
                new NewRootOp("R", new CustomerRow(4, "Dan"), RowState.Removed),
                new SaveManyCustomersOp(["U", "R"]),
                ParityExpect.Succeeds("held-back-referral-takes-succeeds"),
                ParityExpect.Outcome("held-back-referral-takes-rows", "rows=4"),
                ParityExpect.Hooks(
                    "held-back-referral-takes-asked-order",
                    "Before",
                    "Update:customers/5",
                    "Update:customers/6",
                    "Update:customers/7",
                    "Delete:customers/4"
                ),
                ParityExpect.Hooks(
                    "held-back-referral-takes-written-order",
                    "After",
                    "Delete:customers/4",
                    "Update:customers/5",
                    "Update:customers/7",
                    "Update:customers/6"
                ),
                ParityExpect.StateRow("held-back-referral-takes-root", "customers/5", "name=Dan"),
                ParityExpect.StateRow("held-back-referral-takes-taker", "customers/6", "name=Gus"),
                ParityExpect.StateRow(
                    "held-back-referral-takes-releaser",
                    "customers/7",
                    "name=Hal"
                ),
            ]
        );

        // 4HB4：新しい顧客 7 が、後ろに渡した更新する顧客 4 の手放す名前 Dan を取る。どの実装先も顧客 4 を先に書き、
        // 新しい顧客を後に挿入する（Before は渡した順・After は書いた順）
        yield return new(
            "graph-new-row-takes-unique-value-released-by-later-update",
            [.. Basic, new SeedOp(new CustomerRow(4, "Dan"))],
            [
                new NewRootOp("N", new CustomerRow(7, "Dan"), RowState.Added),
                new NewRootOp("A", new CustomerRow(4, "Zed"), RowState.Updated),
                new SaveManyCustomersOp(["N", "A"]),
                ParityExpect.Succeeds("new-row-takes-from-later-update-succeeds"),
                ParityExpect.Outcome("new-row-takes-from-later-update-rows", "rows=2"),
                ParityExpect.Hooks(
                    "new-row-takes-from-later-update-asked-order",
                    "Before",
                    "Insert:customers/7",
                    "Update:customers/4"
                ),
                ParityExpect.Hooks(
                    "new-row-takes-from-later-update-written-order",
                    "After",
                    "Update:customers/4",
                    "Insert:customers/7"
                ),
                ParityExpect.StateRow(
                    "new-row-takes-from-later-update-new",
                    "customers/7",
                    "name=Dan"
                ),
                ParityExpect.StateRow(
                    "new-row-takes-from-later-update-releaser",
                    "customers/4",
                    "name=Zed"
                ),
            ]
        );

        // 名前の受け渡しが 2 つ重なる組：顧客 6 は、顧客 5 の下の顧客 7 が手放す名前 Gus を取り、顧客 5 は、消す顧客 4 の名前 Dan を取る。
        // どの実装先も、手放す行を先に書いて通す
        yield return new(
            "graph-row-takes-unique-value-released-in-held-back-stage",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
                new SeedOp(new CustomerRow(6, "Fay")),
                new SeedOp(new CustomerRow(7, "Gus", Referrer: 5)),
            ],
            [
                new NewRootOp("S", new CustomerRow(6, "Gus"), RowState.Updated),
                new NewRootOp("U", new CustomerRow(5, "Dan"), RowState.Updated),
                new AddChildOp(
                    "U",
                    "customers/5",
                    new CustomerRow(7, "Hal", Referrer: 5),
                    RowState.Updated
                ),
                new NewRootOp("R", new CustomerRow(4, "Dan"), RowState.Removed),
                new SaveManyCustomersOp(["S", "U", "R"]),
                ParityExpect.Outcome("cross-stage-take-outcome", "rows=4"),
                ParityExpect.StateRow("cross-stage-take-taker", "customers/6", "name=Gus"),
                ParityExpect.StateRow("cross-stage-take-releaser", "customers/7", "name=Hal"),
                ParityExpect.StateRow("cross-stage-take-middle", "customers/5", "name=Dan"),
                ParityExpect.NoStateRow("cross-stage-take-deleted", "customers/4"),
            ]
        );

        // 4HB4 の既知の差（新しい行が下の行の手放す値を取る）：新しい顧客 8 の下へ移す顧客 4 が名前 Dan を手放し、顧客 8 が
        // 取る。新しい行は下の行より先に挿入するので、QuickER 版は断る。EF Core は外部キーと一意な値の受け渡しの循環として
        // InvalidOperationException で断り、インメモリは保存が残す状態で判定するので通す
        yield return new(
            "graph-new-row-takes-unique-value-released-below-it",
            [.. Basic, new SeedOp(new CustomerRow(4, "Dan"))],
            [
                new NewRootOp("N", new CustomerRow(8, "Dan"), RowState.Added),
                new AddChildOp(
                    "N",
                    "customers/8",
                    new CustomerRow(4, "Zed", Referrer: 8),
                    RowState.Updated
                ),
                new SaveOp("N"),
                ParityExpect.OutcomeByKind(
                    "new-row-above-releaser-outcome",
                    ParityStep.StoreRejected,
                    efCore: "throws InvalidOperationException",
                    inMemory: "rows=2"
                ),
            ]
        );

        // 削除する行の代替キーの値（顧客の code＝連絡先の customer_code が参照する）を、別の行の更新が取る。どの実装先も削除の後に
        // 代替キーを書いて成立する（EF Core は代替キーを自分で書くので、後回しの行を 2 つめの文脈で削除の後に保存する）
        yield return new(
            "graph-updated-row-takes-alternate-key-of-deleted-row",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
            ],
            [
                new NewRootOp("A", new CustomerRow(5, "Eve", Code: "K4"), RowState.Updated),
                new NewRootOp("B", new CustomerRow(4, "Dan"), RowState.Removed),
                new SaveManyCustomersOp(["A", "B"]),
                ParityExpect.Outcome("alternate-key-taken-saves-two-rows", "rows=2"),
                ParityExpect.StateRow("alternate-key-taken-by-update", "customers/5", "code='K4'"),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

        // 同じ形を、EF Core の DbContext を利用者が持つ 2 本の既存の接続から交互に作るファクトリで流し、続けて同じ実装先で読み、
        // もう 1 回保存する（後回しの行の 2 つめの文脈は、1 つめの接続を借りた後、自分の接続を利用者の持ち物のまま戻す。持ち主と
        // して戻すと、文脈の破棄が利用者の接続を破棄し、その接続を渡された次の文脈が開けない）
        yield return new(
            "graph-updated-row-takes-alternate-key-of-deleted-row-user-connections",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
            ],
            [
                new NewRootOp("A", new CustomerRow(5, "Eve", Code: "K4"), RowState.Updated),
                new NewRootOp("B", new CustomerRow(4, "Dan"), RowState.Removed),
                new SaveManyCustomersOp(["A", "B"]),
                ParityExpect.Outcome("user-connections-saves-two-rows", "rows=2"),
                new LoadOp("C", "customers", 5),
                new NewRootOp("D", new CustomerRow(5, "Eve2", Code: "K4"), RowState.Updated),
                new SaveManyCustomersOp(["D"]),
                ParityExpect.Outcome("user-connections-saves-again", "rows=1"),
                ParityExpect.StateRow(
                    "user-connections-written-again",
                    "customers/5",
                    "name=Eve2",
                    "code='K4'"
                ),
            ],
            new ParityBackendOptions(WithHooks: false),
            EfCoreUserConnections: true
        );

        // 同じ形で、値を取る行の下に、その新しい値を customer_code で参照する新しい連絡先を足す。後回しの行の下の行は、代替キーを
        // 書いた後に書く（EF Core が代替キーを SaveChanges の後に書くと、連絡先の挿入が先に走って外部キーに断られる）。連絡先の
        // watcher は同じ保存の別の根（顧客 1＝EF Core では 1 つめの文脈が追跡する）を指す。2 つめの文脈がその参照を辿って顧客 1 を
        // 追跡すると、顧客 1 を 2 度書くか挿入しようとして断られる
        yield return new(
            "graph-updated-row-takes-alternate-key-of-deleted-row-with-new-dependent",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
            ],
            [
                new NewRootOp("A", new CustomerRow(5, "Eve", Code: "K4"), RowState.Updated),
                new AddChildOp(
                    "A",
                    "customers/5",
                    new ContactRow(600, "n", 5, Watcher: 1, CustomerCode: "K4"),
                    RowState.Added,
                    ParityContactRelation.CustomerCode
                ),
                new NewRootOp("B", new CustomerRow(4, "Dan"), RowState.Removed),
                new NewRootOp("C", new CustomerRow(1, "Alice", "gold"), RowState.Updated),
                new PointContactAtOp("A", 600, ParityContactRelation.Watcher, 1, CustomerSlot: "C"),
                new SaveManyCustomersOp(["A", "B", "C"]),
                ParityExpect.Outcome(
                    "alternate-key-taken-with-dependent-saves-four-rows",
                    "rows=4"
                ),
                ParityExpect.StateRow(
                    "alternate-key-taken-other-root-written-once",
                    "customers/1",
                    "note='gold'"
                ),
                ParityExpect.StateRow(
                    "alternate-key-taken-with-dependent-by-update",
                    "customers/5",
                    "code='K4'"
                ),
                ParityExpect.StateRow(
                    "alternate-key-taken-dependent-refers-new-value",
                    "contacts/600",
                    "customer_code='K4'"
                ),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

        foreach (var contactUpdated in new[] { false, true })
        {
            foreach (var withHooks in new[] { true, false })
            {
                yield return SavesForeignKeySpelledAsStored(
                    contactUpdated,
                    withHooks,
                    byReference: false
                );
                yield return SavesForeignKeySpelledAsStored(
                    contactUpdated,
                    withHooks,
                    byReference: true
                );
            }
        }
    }

    /// <summary>
    /// 照合順序が同じとみなす綴り（K1 と k1）で参照する連絡先を、読んだままの綴りで親の下に置いて保存する（DB が受け入れた行なので
    /// 断らず、綴りも書き換えない）。軸：連絡先の状態（変更なし・更新）× Save フックの有無（EF Core では保存の経路が変わる）×
    /// 綴りの違う関係の持ち方（顧客のコレクション・連絡先の親参照だけ＝連絡先は別の関係のコレクションに置く）
    /// </summary>
    private static ParityScenario SavesForeignKeySpelledAsStored(
        bool contactUpdated,
        bool withHooks,
        bool byReference
    )
    {
        var name =
            $"graph-foreign-key-spelled-as-stored-{(contactUpdated ? "updated" : "unchanged")}{(byReference ? "-by-reference" : "")}{(withHooks ? "" : "-no-hooks")}";

        return new(
            name,
            [.. Basic, new SeedOp(new ContactRow(700, "old", 1, CustomerCode: "k1"))],
            [
                new LoadOp("A", "customers", 1),
                new AttachContactOp(
                    "A",
                    "customers/1",
                    700,
                    byReference ? ParityContactRelation.Owner : ParityContactRelation.CustomerCode
                ),
                .. byReference
                    ? [new PointContactAtOp("A", 700, ParityContactRelation.CustomerCode, 1)]
                    : (ParityOp[])[],
                new EditCustomerOp("A", 1, NewName: "Alice2"),
                .. contactUpdated ? [new EditContactOp("A", 700, Label: "new")] : (ParityOp[])[],
                new SaveOp("A"),
                ParityExpect.Outcome($"{name}-saves", contactUpdated ? "rows=2" : "rows=1"),
                ParityExpect.StateRow($"{name}-customer-written", "customers/1", "name=Alice2"),
                ParityExpect.StateRow(
                    $"{name}-keeps-spelling",
                    "contacts/700",
                    contactUpdated ? "label='new'" : "label='old'",
                    "customer_code='k1'"
                ),
            ],
            new ParityBackendOptions(WithHooks: withHooks, CaseInsensitiveCustomerCode: true)
        );
    }

    /// <summary><see cref="Basic"/> の顧客と注文に、明細 <paramref name="lines"/> だけが残った保存先のキー</summary>
    private static string[] LeftAfter(int[] lines) =>
        [
            "customers/1",
            "customers/2",
            "orders/10",
            "orders/11",
            "orders/12",
            .. lines.Select(id => $"order_lines/{id}"),
        ];

    /// <summary>
    /// 注文 12 を顧客 2 から 3 へ付け替え、顧客 2 を消す（読んだ顧客と読んだ注文で組む）。根の並びは <paramref name="roots"/>
    /// （A＝消す顧客・B＝付け替え先）
    /// </summary>
    private static ParityScenario MoveOrderAndDeleteOldCustomer(
        string name,
        IReadOnlyList<string> roots
    ) =>
        new(
            name,
            [.. Basic, new SeedOp(new CustomerRow(3, "Carol"))],
            [
                new LoadOp("A", "customers", 2),
                new MarkRemovedOp("A", "customers/2"),
                new LoadOp("B", "customers", 3),
                new AttachMovedOrderOp("B", "customers/3", 12, 3),
                new SaveManyCustomersOp(roots),
                ParityExpect.Outcome("move-order-delete-old-customer-rows", "rows=2"),
                ParityExpect.StateKeys(
                    "move-order-delete-old-customer-left",
                    KeysWithCustomers(1, 3)
                ),
                ParityExpect.StateRow(
                    "move-order-delete-old-customer-moved",
                    "orders/12",
                    "customer=3"
                ),
            ],
            new ParityBackendOptions(WithHooks: false)
        );

    /// <summary>
    /// 顧客 5（Eve）の名前を、消す顧客 4（Dan＝注文 13 と明細 103 を持つ）の名前（一意制約）に変える。根の並びは
    /// <paramref name="roots"/>（U＝更新する顧客・R＝消す顧客）。削除は子（明細 → 注文 → 顧客）から順に走るので、EF Core の
    /// 1 回の SaveChanges では、一意インデックス（<c>HasIndex(Name).IsUnique()</c>）が無いと、どの行にも依存しない更新が
    /// 最初の段（明細の削除と同じ段）に並び、顧客 4 の削除より先に走る（子を持たない行どうしなら、同じ表の削除が更新より先に
    /// 並ぶので、一意インデックスが無くても通ってしまう）
    /// </summary>
    private static ParityScenario UpdatedTakesUniqueValueOfDeletedRowWithChildren(
        string name,
        IReadOnlyList<string> roots
    ) =>
        new(
            name,
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve")),
                new SeedOp(new OrderRow(13, 4, 20m)),
                new SeedOp(new LineRow(103, 13, "cap", 1)),
            ],
            [
                new NewRootOp("U", new CustomerRow(5, "Dan"), RowState.Updated),
                new NewRootOp("R", new CustomerRow(4, "Dan"), RowState.Removed),
                new AddChildOp("R", "customers/4", new OrderRow(13, 4, 20m), RowState.Unchanged),
                new AddChildOp(
                    "R",
                    "orders/13",
                    new LineRow(103, 13, "cap", 1),
                    RowState.Unchanged
                ),
                new SaveManyCustomersOp(roots),
                ParityExpect.Succeeds("J3-children-succeeds"),
                ParityExpect.Outcome("J3-children-rows", "rows=4"),
                ParityExpect.StateKeys("J3-children-left", KeysWithCustomers(1, 2, 5)),
                ParityExpect.StateRow("J3-children-taken", "customers/5", "name=Dan"),
            ],
            new ParityBackendOptions(WithHooks: false)
        );
}
