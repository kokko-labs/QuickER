using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// Save フックが、同じ保存の中のほかの行（自分も含む）を書き換える保存を軸から組んだシナリオ
/// （<c>hook-edit-{段}-{書き換える先}-{その行の状態}</c>）：段（Before・After）× 書き換える先（自分・親・子・先の兄弟・後の兄弟）×
/// その行の状態（変更なし・更新・新しい・削除・フックが飛ばす）
/// </summary>
/// <remarks>
/// <para>
/// 書き換えるフックは注文 11 の更新にだけ当てる。注文 11 は顧客 1 の 2 番目の注文で、前に注文 13、後に注文 14、下に明細 103 を持つので、
/// 親と先の兄弟は歩き終えた行、子と後の兄弟はまだ歩いていない行になる。
/// </para>
/// <para>
/// どの行も、「<c>Unchanged</c> の行の列の値は保存先の行と同じ」（<see cref="ParityExpect.UnchangedRowsMatchStore"/>）を表明する。保存が
/// 書かなかった値を「保存済み」と見せると、次の保存がその変更を送らず、知らせなしに失う。
/// </para>
/// <para>
/// Before が書き換えた変更なしの行は、同じ保存が書く（その行の Before も 1 回呼ぶ）。After が書き換えた行は、この保存が書いた行ならコミットの
/// 前にもう 1 度書き、書かなかった行なら更新の印のまま残る。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>書き換える先の水準</summary>
    internal static IReadOnlyList<string> HookEditTargets =>
        ["self", "parent", "child", "earlier-sibling", "later-sibling"];

    /// <summary>書き換える先の行の状態の水準</summary>
    internal static IReadOnlyList<string> HookEditStates =>
        ["unchanged", "updated", "added", "removed", "skipped"];

    /// <summary>
    /// 作る組か：自分は更新の行だけ（フックは更新に当てる）。親は、新しい顧客の下には既存の注文を置けず、消す顧客の下の注文は更新されないので、
    /// 変更なし・更新・飛ばす行だけ
    /// </summary>
    internal static bool HookEditBuilt(string target, string state) =>
        target switch
        {
            "self" => state == "updated",
            "parent" => state is not ("added" or "removed"),
            _ => true,
        };

    /// <summary>軸から組んだシナリオと、軸に載らない形</summary>
    private static IEnumerable<ParityScenario> HookEditScenarios()
    {
        foreach (var before in new[] { true, false })
        {
            foreach (var target in HookEditTargets)
            {
                foreach (var state in HookEditStates)
                {
                    if (HookEditBuilt(target, state))
                    {
                        yield return HookEdit(before, target, state);
                    }
                }
            }
        }

        yield return HookEditChain();
        yield return HookMarksRowMovedOffDeletedParent();
        yield return HookMarksRowReleasingAUniqueValue();
        yield return HookEditSkippedAfterwards();
        yield return HookRemovesWrittenRow();
        yield return HookEditedRowsAreSavedAgain();
        yield return AfterChangesKey();
        yield return AfterAddsLine();
        yield return AfterTakesLinesOut(
            "hook-after-takes-lines-out",
            ParityHookBehavior.AfterTakeLinesOut
        );
        yield return AfterTakesLinesOut(
            "hook-after-replaces-lines",
            ParityHookBehavior.AfterReplaceLines
        );

        foreach (var fails in new[] { false, true })
        {
            yield return AfterChangesLines(
                "adds-line",
                ParityHookBehavior.AfterAddLine,
                fails,
                103,
                104,
                304
            );
            yield return AfterChangesLines(
                "takes-lines-out",
                ParityHookBehavior.AfterTakeLinesOut,
                fails
            );
            yield return AfterChangesLines(
                "replaces-lines",
                ParityHookBehavior.AfterReplaceLines,
                fails
            );
            yield return AfterChangesLines(
                "reorders-lines",
                ParityHookBehavior.AfterReorderLines,
                fails,
                104,
                103,
                104
            );
            yield return AfterAddsLineBesideDeleted(fails);
            yield return AfterAddsContact(
                "beside-foreign-key-only",
                fails,
                ownerOnly: [700],
                byCode: [],
                spelledApart: null
            );
            yield return AfterAddsContact(
                "behind-spelled-apart-first",
                fails,
                ownerOnly: [],
                byCode: [700, 701],
                spelledApart: 700
            );
            yield return AfterAddsContact(
                "behind-spelled-apart-middle",
                fails,
                ownerOnly: [],
                byCode: [700, 701, 702],
                spelledApart: 701
            );
        }

        foreach (
            var (name, options) in new (string, ParitySaveOptions?)[]
            {
                ("default", null),
                ("force-overwrite", new(Mode: ConcurrencyMode.ForceOverwrite)),
                ("insert-when-missing", new(InsertWhenUpdateMissing: true)),
            }
        )
        {
            yield return AfterDeletesRow(name, options);
        }
    }

    /// <summary><see cref="Basic"/> に、顧客 1 の注文 13・14 と注文 11 の明細 103 を足した種まき</summary>
    private static ParityOp[] HookEditSeeds =>
        [
            .. Basic,
            new SeedOp(new OrderRow(13, 1, 20m)),
            new SeedOp(new OrderRow(14, 1, 30m)),
            new SeedOp(new LineRow(103, 11, "cup", 1)),
        ];

    /// <summary>書き換えるフックを当てる呼び出し</summary>
    private const string HookEditCall = "Update:orders/11";

    /// <summary>
    /// 顧客 1（<paramref name="root"/>）→ 注文 13（<paramref name="earlier"/>）・注文 11（更新）→ 明細 103（<paramref name="child"/>）・
    /// 注文 14（<paramref name="later"/>）のグラフを組む手。新しい行は保存先に無いキー（33・34・303）にする
    /// </summary>
    private static ParityOp[] HookEditGraph(
        RowState root,
        RowState earlier = RowState.Unchanged,
        RowState child = RowState.Unchanged,
        RowState later = RowState.Unchanged
    ) =>
        [
            new NewRootOp(S, new CustomerRow(1, "Alice", "vip"), root),
            earlier == RowState.Added
                ? new AddChildOp(
                    S,
                    "customers/1",
                    // もう一度更新できるように、除外 blob を持たせない（値の入った行の UPDATE は断られる）
                    new OrderRow(33, 1, 20m, UnsetBlobs: true),
                    earlier
                )
                : new AttachOrderOp(S, "customers/1", 13, earlier),
            new AttachOrderOp(S, "customers/1", 11, RowState.Unchanged),
            new EditMemoOp(S, 11, "mine"),
            new AddChildOp(
                S,
                "orders/11",
                new LineRow(child == RowState.Added ? 303 : 103, 11, "cup", 1),
                child
            ),
            later == RowState.Added
                ? new AddChildOp(S, "customers/1", new OrderRow(34, 1, 30m), later)
                : new AttachOrderOp(S, "customers/1", 14, later),
        ];

    /// <summary>1 つの組のシナリオ</summary>
    private static ParityScenario HookEdit(bool before, string target, string state)
    {
        var name = $"hook-edit-{(before ? "before" : "after")}-{target}-{state}";
        var added = state == "added";
        var rowState = state switch
        {
            "unchanged" => RowState.Unchanged,
            "added" => RowState.Added,
            "removed" => RowState.Removed,
            _ => RowState.Updated,
        };
        var key = target switch
        {
            "self" => "orders/11",
            "parent" => "customers/1",
            "child" => added ? "order_lines/303" : "order_lines/103",
            "earlier-sibling" => added ? "orders/33" : "orders/13",
            _ => added ? "orders/34" : "orders/14",
        };
        var column = target switch
        {
            "parent" => "note=",
            "child" => "discount=",
            _ => "memo=",
        };
        var change = before ? ParityHookRowChange.EditBefore : ParityHookRowChange.EditAfter;
        var edited =
            target == "child"
                ? column + ParityFormat.Number(ParityHookRowValues.Number(change))
                : column + ParityFormat.Text(ParityHookRowValues.Text(change));
        var original = column + (target == "parent" ? "'vip'" : "null");

        // 顧客 1 は、書き換える先でなければ更新にする（リモートのサーバーのフックは、呼ばれた行とその下の行しか知らないので、
        // 兄弟を名指しするには親のフックが先に呼ばれている必要がある）
        var ops = new List<ParityOp>(
            target switch
            {
                "parent" => HookEditGraph(rowState),
                "child" => HookEditGraph(RowState.Updated, child: rowState),
                "earlier-sibling" => HookEditGraph(RowState.Updated, earlier: rowState),
                "later-sibling" => HookEditGraph(RowState.Updated, later: rowState),
                _ => HookEditGraph(RowState.Updated),
            }
        );
        // 変更なしの親は、サーバーのフックに見えない
        var directOnly = state == "unchanged" && target == "parent";
        ops.Add(directOnly ? new DirectOnlyOp(new SaveOp(S)) : new SaveOp(S));
        ops.Add(ParityExpect.Succeeds($"{name}-saves"));
        ops.Add(ParityExpect.UnchangedRowsMatchStore($"{name}-unchanged-rows-are-stored", S));

        var operation = rowState switch
        {
            RowState.Added => "Insert",
            RowState.Removed => "Delete",
            _ => "Update",
        };

        switch (state)
        {
            case "removed":
                ops.Add(ParityExpect.NoStateRow($"{name}-deleted", key));
                break;
            case "skipped":
                ops.Add(ParityExpect.StateRow($"{name}-not-stored", key, original));
                ops.Add(ParityExpect.SlotRowState($"{name}-stays", S, key, RowState.Updated));
                ops.Add(ParityExpect.SlotRow($"{name}-keeps-edit", S, key, edited));
                break;
            case "unchanged" when !before:
                ops.Add(ParityExpect.StateRow($"{name}-not-stored", key, original));
                ops.Add(ParityExpect.SlotRowState($"{name}-left", S, key, RowState.Updated));
                break;
            default:
                ops.Add(ParityExpect.StateRow($"{name}-stored", key, edited));
                ops.Add(ParityExpect.SlotRowState($"{name}-saved", S, key, RowState.Unchanged));
                ops.Add(ParityExpect.SlotRow($"{name}-holds-edit", S, key, edited));
                break;
        }

        if (state != "skipped")
        {
            // 顧客 1 の更新・注文 11 の更新・書き換える先（この保存が書かない行は除く）。どれも Before と After を 1 回ずつ受ける
            string[] calls =
            [
                .. target == "parent" ? Array.Empty<string>() : ["Update:customers/1"],
                HookEditCall,
                .. state == "unchanged" && !before ? Array.Empty<string>() : [$"{operation}:{key}"],
            ];
            ops.Add(ParityExpect.HooksOncePerEntity($"{name}-hooks-once", [.. calls.Distinct()]));
        }

        var rule = new ParityHookRule(
            HookEditCall,
            before ? ParityHookBehavior.EditRowThenContinue : ParityHookBehavior.AfterEditRow
        )
        {
            Row = key,
        };

        return new(
            name,
            HookEditSeeds,
            ops,
            new ParityBackendOptions(
                HookRules: state == "skipped"
                    ? [rule, new ParityHookRule($"Update:{key}", ParityHookBehavior.Skip)]
                    : [rule]
            )
        );
    }

    /// <summary>
    /// 後から聞かれた行の Before が、さらに歩き終えた変更なしの行を書き換える：注文 11 が注文 13 を、注文 13 が注文 14 と明細 103 の間の行を
    /// 書き換え、どの行も 1 回ずつ Before を受けて書かれる
    /// </summary>
    private static ParityScenario HookEditChain() =>
        new(
            "hook-edit-before-chain",
            HookEditSeeds,
            [
                .. HookEditGraph(RowState.Updated),
                new SaveOp(S),
                ParityExpect.Outcome("hook-edit-chain-saves-five-rows", "rows=5"),
                ParityExpect.HooksOncePerEntity(
                    "hook-edit-chain-hooks-once",
                    "Update:customers/1",
                    "Update:orders/11",
                    "Update:orders/13",
                    "Update:order_lines/103",
                    "Update:orders/14"
                ),
                ParityExpect.UnchangedRowsMatchStore("hook-edit-chain-stored", S),
                ParityExpect.StateRow(
                    "hook-edit-chain-last",
                    "order_lines/103",
                    "discount="
                        + ParityFormat.Number(
                            ParityHookRowValues.Number(ParityHookRowChange.EditBefore)
                        )
                ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    EditRow("Update:orders/11", "orders/13"),
                    EditRow("Update:orders/13", "orders/14"),
                    EditRow("Update:orders/14", "order_lines/103"),
                ]
            )
        );

    /// <summary>名指しした行を Before が書き換える規則</summary>
    private static ParityHookRule EditRow(string call, string row) =>
        new(call, ParityHookBehavior.EditRowThenContinue) { Row = row };

    /// <summary>
    /// 印を付けずに付け替えてあった行（紹介者 4 → 新しい 7）を Before が更新にし、同じ保存が元の紹介者を消す：付け替えを先に書く。
    /// フックの前の保存は挿入と削除だけにする（フックの前の印だけで決めると、EF Core 版は付け替えを知らずに、まだ指されている行を
    /// 先に消す）
    /// </summary>
    private static ParityScenario HookMarksRowMovedOffDeletedParent() =>
        new(
            "hook-edit-before-marks-row-moved-off-deleted-parent",
            [
                .. Basic,
                new SeedOp(new CustomerRow(4, "Dan")),
                new SeedOp(new CustomerRow(5, "Eve", Referrer: 4)),
            ],
            [
                new NewRootOp(S, new CustomerRow(7, "Gil"), RowState.Added),
                new AddChildOp(
                    S,
                    "customers/7",
                    new CustomerRow(5, "Eve", Referrer: 7),
                    RowState.Unchanged
                ),
                new NewRootOp("D", new CustomerRow(4, "Dan"), RowState.Removed),
                new SaveManyCustomersOp([S, "D"]),
                ParityExpect.Outcome("hook-marks-moved-row-saves-three-rows", "rows=3"),
                ParityExpect.StateRow("hook-marks-moved-row-stored", "customers/5", "referrer=7"),
                ParityExpect.NoStateRow("hook-marks-moved-row-parent-deleted", "customers/4"),
                ParityExpect.UnchangedRowsMatchStore("hook-marks-moved-row-unchanged-stored", S),
            ],
            new ParityBackendOptions(HookRules: [EditRow("Insert:customers/7", "customers/5")])
        );

    /// <summary>
    /// 印を付けずに名前を変えてあった行（6：Fay → Zed）を Before が更新にし、同じ保存の下の行（5）がその名前を取る：手放す行を先に書く
    /// （フックの前の印だけで決めると、EF Core 版はキーの順に書いて一意制約に断られる）
    /// </summary>
    private static ParityScenario HookMarksRowReleasingAUniqueValue() =>
        new(
            "hook-edit-before-marks-row-releasing-unique-value",
            [
                .. Basic,
                new SeedOp(new CustomerRow(6, "Fay")),
                new SeedOp(new CustomerRow(5, "Eve", Referrer: 6)),
                new SeedOp(new OrderRow(15, 6, 20m)),
            ],
            [
                new NewRootOp(S, new CustomerRow(6, "Zed"), RowState.Unchanged),
                new AttachOrderOp(S, "customers/6", 15, RowState.Unchanged),
                new EditMemoOp(S, 15, "mine"),
                new AddChildOp(
                    S,
                    "customers/6",
                    new CustomerRow(5, "Fay", Referrer: 6),
                    RowState.Updated
                ),
                // 変更なしの親は、サーバーのフックに見えない
                new DirectOnlyOp(new SaveOp(S)),
                ParityExpect.Outcome("hook-marks-releasing-row-saves-three-rows", "rows=3"),
                ParityExpect.StateRow(
                    "hook-marks-releasing-row-released",
                    "customers/6",
                    "name=Zed"
                ),
                ParityExpect.StateRow("hook-marks-releasing-row-taken", "customers/5", "name=Fay"),
                ParityExpect.UnchangedRowsMatchStore("hook-marks-releasing-row-unchanged", S),
            ],
            new ParityBackendOptions(HookRules: [EditRow("Update:orders/15", "customers/6")])
        );

    /// <summary>後から聞かれた行の Before が飛ばす：その行は書かれず、書き換えと更新の印を持ったまま残り、飛ばした操作として報告される</summary>
    private static ParityScenario HookEditSkippedAfterwards() =>
        new(
            "hook-edit-before-then-skipped",
            HookEditSeeds,
            [
                .. HookEditGraph(RowState.Updated),
                new SaveOp(S),
                ParityExpect.Outcome("hook-edit-then-skipped-saves-two-rows", "rows=2"),
                ParityExpect.Skipped(
                    "hook-edit-then-skipped-reported",
                    ParitySkip.Line("OrderEntity", "13", SaveOperation.Update, null)
                ),
                ParityExpect.SlotRowState(
                    "hook-edit-then-skipped-stays-updated",
                    S,
                    "orders/13",
                    RowState.Updated
                ),
                ParityExpect.StateRow(
                    "hook-edit-then-skipped-not-stored",
                    "orders/13",
                    "memo=null"
                ),
                ParityExpect.UnchangedRowsMatchStore("hook-edit-then-skipped-stored", S),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    EditRow(HookEditCall, "orders/13"),
                    new ParityHookRule("Update:orders/13", ParityHookBehavior.Skip),
                ]
            )
        );

    /// <summary>
    /// Before が、もう更新として聞き終えた行に削除の印を付ける：その行は聞いたとおり更新として書かれ、削除の印は次の保存に残る（消していない行はコレクションからも外れない）
    /// </summary>
    private static ParityScenario HookRemovesWrittenRow() =>
        new(
            "hook-before-removes-row-already-asked",
            HookEditSeeds,
            [
                .. HookEditGraph(RowState.Updated, earlier: RowState.Updated),
                new SaveOp(S),
                ParityExpect.Outcome("hook-removes-asked-row-saves-three-rows", "rows=3"),
                ParityExpect.StateRow("hook-removes-asked-row-kept", "orders/13", "memo=null"),
                ParityExpect.SlotRowState(
                    "hook-removes-asked-row-stays-removed",
                    S,
                    "orders/13",
                    RowState.Removed
                ),
                new SaveOp(S),
                ParityExpect.Outcome("hook-removes-asked-row-next-save", "rows=1"),
                ParityExpect.NoStateRow("hook-removes-asked-row-next-save-deletes", "orders/13"),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(HookEditCall, ParityHookBehavior.RemoveRowThenContinue)
                    {
                        Row = "orders/13",
                    },
                ]
            )
        );

    /// <summary>After が書き換えた新しい行と更新した行を、続けてもう一度編集して保存できる（書き直しの後の行が、次の保存の基準になる）</summary>
    private static ParityScenario HookEditedRowsAreSavedAgain() =>
        new(
            "hook-edit-after-then-saved-again",
            HookEditSeeds,
            [
                .. HookEditGraph(RowState.Updated, earlier: RowState.Added),
                new SaveOp(S),
                ParityExpect.UnchangedRowsMatchStore("hook-edit-saved-again-first", S),
                new EditMemoOp(S, 33, "again"),
                new SaveOp(S),
                ParityExpect.Outcome("hook-edit-saved-again-writes-one-row", "rows=1"),
                ParityExpect.StateRow("hook-edit-saved-again-stored", "orders/33", "memo='again'"),
                ParityExpect.UnchangedRowsMatchStore("hook-edit-saved-again-second", S),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Insert:orders/33", ParityHookBehavior.AfterEditRow)
                    {
                        Row = "orders/33",
                    },
                    new ParityHookRule(HookEditCall, ParityHookBehavior.AfterEditRow)
                    {
                        Row = "orders/33",
                    },
                ]
            )
        );

    /// <summary>After が書き終えた行の主キーを書き換えると、保存は断られて何も残らない（どの行の値か決められなくなるため）</summary>
    private static ParityScenario AfterChangesKey() =>
        new(
            "hook-after-changes-key-rejected",
            HookEditSeeds,
            [
                .. HookEditGraph(RowState.Updated),
                new SaveOp(S),
                ParityExpect.ThrowsAnything("hook-after-changes-key-throws"),
                ParityExpect.StateRow(
                    "hook-after-changes-key-rolled-back",
                    "orders/11",
                    "memo=null"
                ),
                ParityExpect.RootState("hook-after-changes-key-root-stays", S, RowState.Updated),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(HookEditCall, ParityHookBehavior.AfterChangeRowKey)
                    {
                        Row = "orders/11",
                    },
                ]
            ),
            // サーバーの例外は、リモートでは 500 の RemoteRepositoryException になる
            CompareWithBaseline: false
        );

    /// <summary>
    /// After が注文に新しい明細を足す：この保存は書かないので <c>Added</c> のまま残り、次の保存が書く（サーバーのフックが足した行は
    /// クライアントのグラフに無いので、直接の接続だけで流す）
    /// </summary>
    private static ParityScenario AfterAddsLine() =>
        new(
            "hook-after-adds-line",
            HookEditSeeds,
            [
                .. HookEditGraph(RowState.Updated),
                new DirectOnlyOp(new SaveOp(S)),
                ParityExpect.Outcome("hook-after-adds-line-saves-two-rows", "rows=2"),
                ParityExpect.NoStateRow("hook-after-adds-line-not-stored", "order_lines/304"),
                ParityExpect.SlotRowState(
                    "hook-after-adds-line-stays-added",
                    S,
                    "order_lines/304",
                    RowState.Added
                ),
                new DirectOnlyOp(new SaveOp(S)),
                ParityExpect.Outcome("hook-after-adds-line-next-save", "rows=1"),
                ParityExpect.StateRow(
                    "hook-after-adds-line-next-save-stores",
                    "order_lines/304",
                    "item=added"
                ),
                ParityExpect.UnchangedRowsMatchStore("hook-after-adds-line-unchanged", S),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(HookEditCall, ParityHookBehavior.AfterAddLine)
                    {
                        Row = "orders/11",
                    },
                ]
            )
        );

    /// <summary>
    /// After が注文のコレクションから明細を外すか、コレクションを空の物へ差し替える：印の無い行を外しただけなので DB の行は残り、保存の後のグラフにも戻らない（直接の接続だけで
    /// 流す）
    /// </summary>
    private static ParityScenario AfterTakesLinesOut(string name, ParityHookBehavior behavior) =>
        new(
            name,
            HookEditSeeds,
            [
                .. HookEditGraph(RowState.Updated),
                new DirectOnlyOp(new SaveOp(S)),
                ParityExpect.Outcome($"{name}-saves-two-rows", "rows=2"),
                ParityExpect.StateRow($"{name}-kept", "order_lines/103", "item=cup"),
            ],
            new ParityBackendOptions(
                HookRules: [new ParityHookRule(HookEditCall, behavior) { Row = "orders/11" }]
            )
        );

    /// <summary>
    /// After が注文 11 の明細のコレクションに加えた変更は、保存が成功しても、後ろの注文 14 の After が投げて失敗しても、順と重なりのまま
    /// 残る（直接の接続だけで流す）
    /// </summary>
    /// <param name="name">変更の名前</param>
    /// <param name="behavior">変更</param>
    /// <param name="fails">後ろの行の After が投げるか</param>
    /// <param name="lines">保存の後に注文 11 が持つ明細のキーの並び</param>
    private static ParityScenario AfterChangesLines(
        string name,
        ParityHookBehavior behavior,
        bool fails,
        params int[] lines
    )
    {
        var id = $"hook-after-{name}-{(fails ? "then-fails" : "in-order")}";

        return new(
            id,
            [.. HookEditSeeds, new SeedOp(new LineRow(104, 11, "lid", 1))],
            [
                .. HookEditGraph(RowState.Updated, later: RowState.Updated),
                new AddChildOp(S, "orders/11", new LineRow(104, 11, "lid", 1), RowState.Unchanged),
                new DirectOnlyOp(new SaveOp(S)),
                fails
                    ? ParityExpect.ThrowsAnything($"{id}-throws")
                    : ParityExpect.Outcome($"{id}-saves-three-rows", "rows=3"),
                ParityExpect.LineOrder($"{id}-lines", S, "orders/11", lines),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(HookEditCall, behavior) { Row = "orders/11" },
                    .. fails
                        ? new[]
                        {
                            new ParityHookRule("Update:orders/14", ParityHookBehavior.ThrowAfter),
                        }
                        : [],
                ]
            )
        );
    }

    /// <summary>
    /// 明細 104 を同じ保存で消す注文 11 に、After が明細を足す。成功すれば消した明細だけが外れ、後ろの注文 14 の After が投げれば、消す印の
    /// 明細も元の位置に残る
    /// </summary>
    /// <param name="fails">後ろの行の After が投げるか</param>
    private static ParityScenario AfterAddsLineBesideDeleted(bool fails)
    {
        var id = $"hook-after-adds-line-beside-deleted-{(fails ? "then-fails" : "in-order")}";

        return new(
            id,
            [
                .. HookEditSeeds,
                new SeedOp(new LineRow(104, 11, "lid", 1)),
                new SeedOp(new LineRow(105, 11, "tray", 1)),
            ],
            [
                .. HookEditGraph(RowState.Updated, later: RowState.Updated),
                new AddChildOp(S, "orders/11", new LineRow(104, 11, "lid", 1), RowState.Removed),
                new AddChildOp(S, "orders/11", new LineRow(105, 11, "tray", 1), RowState.Unchanged),
                new DirectOnlyOp(new SaveOp(S)),
                fails
                    ? ParityExpect.ThrowsAnything($"{id}-throws")
                    : ParityExpect.Outcome($"{id}-saves-four-rows", "rows=4"),
                ParityExpect.LineOrder(
                    $"{id}-lines",
                    S,
                    "orders/11",
                    fails ? [103, 104, 105, 304] : [103, 105, 304]
                ),
            ],
            AfterAdds(HookEditCall, "orders/11", fails)
        );
    }

    /// <summary>
    /// 顧客 1 の顧客コードの関係に、After が連絡先を足す。保存がその関係へ加えていた変更（外部キーだけで指す行を足す・綴りだけが違う行を
    /// 外す）は残らず、呼び出し側が置いた行が元の位置にあり、足した行がその後ろに続く
    /// </summary>
    /// <param name="name">形の名前</param>
    /// <param name="fails">注文 14 の After が投げるか</param>
    /// <param name="ownerOnly">owner_id の関係にだけ置き、顧客コードでも顧客 1 を指す連絡先</param>
    /// <param name="byCode">顧客コードの関係に置く連絡先</param>
    /// <param name="spelledApart">顧客コードの綴りだけが違う連絡先</param>
    private static ParityScenario AfterAddsContact(
        string name,
        bool fails,
        int[] ownerOnly,
        int[] byCode,
        int? spelledApart
    )
    {
        var id = $"hook-after-adds-contact-{name}-{(fails ? "then-fails" : "in-order")}";

        return new(
            id,
            [
                .. HookEditSeeds,
                .. ownerOnly
                    .Concat(byCode)
                    .Select(contact => new SeedOp(
                        new ContactRow(
                            contact,
                            "old",
                            1,
                            CustomerCode: contact == spelledApart ? "k1" : "K1"
                        )
                    )),
            ],
            [
                new LoadOp(S, "customers", 1),
                .. ownerOnly.Select(contact => new AttachContactOp(
                    S,
                    "customers/1",
                    contact,
                    ParityContactRelation.Owner
                )),
                .. byCode.Select(contact => new AttachContactOp(
                    S,
                    "customers/1",
                    contact,
                    ParityContactRelation.CustomerCode
                )),
                new EditCustomerOp(S, 1, NewName: "Alice2"),
                new AttachOrderOp(S, "customers/1", 14, RowState.Updated),
                new DirectOnlyOp(new SaveOp(S)),
                fails
                    ? ParityExpect.ThrowsAnything($"{id}-throws")
                    : ParityExpect.Outcome($"{id}-saves-two-rows", "rows=2"),
                ParityExpect.CodeContactOrder(
                    $"{id}-contacts",
                    S,
                    "customers/1",
                    [.. byCode, ParityHookRowValues.AddedLineKey]
                ),
            ],
            AfterAdds("Update:customers/1", "customers/1", fails) with
            {
                CaseInsensitiveCustomerCode = true,
            }
        );
    }

    /// <summary>After が <paramref name="row"/> へ子を足し、<paramref name="fails"/> なら後ろの注文 14 の After が投げる構成</summary>
    private static ParityBackendOptions AfterAdds(string call, string row, bool fails) =>
        new(
            HookRules:
            [
                new ParityHookRule(call, ParityHookBehavior.AfterAddLine) { Row = row },
                .. fails
                    ? new[]
                    {
                        new ParityHookRule("Update:orders/14", ParityHookBehavior.ThrowAfter),
                    }
                    : [],
            ]
        );

    /// <summary>
    /// After が SQL で消した行を書き換えると、もう 1 度書く UPDATE が当たる行が無いので、行が無い競合で保存全体が巻き戻る（強制上書きでも
    /// 「無ければ挿入」でも同じ。フックが消した行を挿入し直さない）
    /// </summary>
    private static ParityScenario AfterDeletesRow(string name, ParitySaveOptions? options) =>
        new(
            $"hook-after-deletes-row-then-edits-{name}",
            Basic,
            [
                new LoadOp(S, "orders", 11),
                new EditMemoOp(S, 11, "mine"),
                new WithoutInMemoryOp(new SaveOp(S, options)),
                ParityExpect.Throws(
                    $"hook-after-deletes-row-{name}-not-found",
                    "SaveConflictException reason=NotFound key=11"
                ),
                ParityExpect.StateRow(
                    $"hook-after-deletes-row-{name}-kept",
                    "orders/11",
                    "memo=null"
                ),
                ParityExpect.RootState(
                    $"hook-after-deletes-row-{name}-updated",
                    S,
                    RowState.Updated
                ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule(HookEditCall, ParityHookBehavior.AfterDeleteRowThenEdit)
                    {
                        Row = "orders/11",
                    },
                ]
            )
        );
}
