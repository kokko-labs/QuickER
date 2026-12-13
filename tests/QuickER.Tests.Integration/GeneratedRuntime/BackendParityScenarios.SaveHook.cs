using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// Save フック（<c>ISaveHook</c>）のシナリオ：Before のスキップ（新しい行・更新・子・削除の根）・直接の書き込みが素通りすること・
/// 複数形の保存の発火・After が context で書く除外 blob と生 SQL・After の例外での巻き戻り
/// </summary>
/// <remarks>
/// 生成コードのランタイムテスト（SaveHook の系統）から移した。元の図（BinaryFixture の documents → document_notes）は、
/// 注文 → 明細（除外 blob の payload・thumb を持つ根と子）と顧客（新しい行のスキップ）へ写した。
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary><see cref="Basic"/> の注文 10 の除外 blob（payload・thumb）の 16 進</summary>
    private const string Order10Blobs = "payload=0102 thumb=0A";

    /// <summary>After が context で書いた除外 blob の 16 進（<see cref="ParityHookRecorder.HookPayload"/>・HookThumb）</summary>
    private static string HookBlobs =>
        $"payload={Convert.ToHexString(ParityHookRecorder.HookPayload)} thumb={Convert.ToHexString(ParityHookRecorder.HookThumb)}";

    /// <summary>Before が飛ばすときに返す理由の水準（名前と値。null は理由なし＝元の行の名前のまま）</summary>
    private static (string Name, string? Value)[] SkipReasons => ParitySkipReasons.All;

    /// <summary>理由の水準の行の名前（理由なしは元の名前のまま）</summary>
    private static string WithReason(string name, string reasonName) =>
        reasonName == "none" ? name : $"{name}-reason-{reasonName}";

    /// <summary>飛ばす呼び出しに理由つきの Skip の規則を当てる設定</summary>
    private static ParityBackendOptions SkipWithReason(string target, string? reason) =>
        new(HookRules: [new ParityHookRule(target, ParityHookBehavior.Skip, reason)]);

    private static IEnumerable<ParityScenario> SaveHookRuntimeScenarios()
    {
        foreach (var (reasonName, reason) in SkipReasons)
        {
            yield return SkipInsertOthersSaved(reasonName, reason);
            yield return SkipUpdateKeepsStoredRow(reasonName, reason);
            yield return SkipRootDeleteChildrenDeleted(reasonName, reason);
        }

        // カスケードの子（新しい明細）だけが飛ばされても、親は保存され Unchanged・子は Added のまま（リモートでも応答の走査が
        // カスケードをたどる）
        yield return new(
            "hook-skip-new-child-keeps-it-added",
            Basic,
            [
                new NewRootOp(S, new OrderRow(30, 1, 1m), RowState.Added),
                new AddLineOp(S, new LineRow(300, 30, "x", 1)),
                new KeepOp(S, "order_lines/300", "held"),
                new SaveOp(S),
                ParityExpect.Succeeds("skip-child-save-succeeds"),
                ParityExpect.Skipped(
                    "skip-child-reported",
                    ParitySkip.Line("OrderLineEntity", "300", SaveOperation.Insert, null)
                ),
                ParityExpect.RootState("skip-child-parent-unchanged", S, RowState.Unchanged),
                ParityExpect.RootState("skip-child-stays-added", "held", RowState.Added),
                ParityExpect.StateKeys(
                    "skip-child-rows",
                    "customers/1",
                    "customers/2",
                    "orders/10",
                    "orders/11",
                    "orders/12",
                    "orders/30",
                    "order_lines/100",
                    "order_lines/101",
                    "order_lines/102"
                ),
            ],
            new ParityBackendOptions(SkipBefore: ["Insert:order_lines/300"])
        );

        // 根を残して子 1 つだけを削除する保存で、その子の削除を Before が飛ばすと、子は保存先に残って Removed のまま・ほかの子は
        // 変わらず、結果は飛ばした子の削除だけを報告する（根の削除を飛ばす行と対になる、子の側の削除の飛ばし）
        yield return new(
            "hook-skip-child-delete-keeps-child",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new AttachLineOp(S, 101),
                new KeepOp(S, "order_lines/100", "held"),
                new MarkRemovedOp(S, "order_lines/100"),
                new SaveOp(S),
                ParityExpect.Succeeds("skip-child-delete-succeeds"),
                ParityExpect.Outcome("skip-child-delete-saves-nothing", "rows=0"),
                ParityExpect.Skipped(
                    "skip-child-delete-reported",
                    ParitySkip.Line("OrderLineEntity", "100", SaveOperation.Delete, null)
                ),
                ParityExpect.Hooks("skip-child-delete-before", "Before", "Delete:order_lines/100"),
                ParityExpect.Hooks("skip-child-delete-after", "After"),
                ParityExpect.RootState("skip-child-delete-stays-removed", "held", RowState.Removed),
                ParityExpect.StateKeys("skip-child-delete-rows", LeftAfter(lines: [100, 101, 102])),
            ],
            new ParityBackendOptions(SkipBefore: ["Delete:order_lines/100"])
        );

        // 新しい親の挿入を Before が飛ばし、新しい子だけを保存すると、外部キーに断られて全体が巻き戻る（インメモリは外部キーを検査
        // しない＝受け入れた差で打ち切る）
        yield return new(
            "hook-skip-parent-orphans-child",
            Basic,
            [
                new NewRootOp(S, new OrderRow(50, 1, 1m), RowState.Added),
                new AddLineOp(S, new LineRow(500, 50, "orphan", 1)),
                new DeviatingOp(new SaveOp(S), ParityDeviation.OrphanInsert),
                ParityExpect.Throws("skip-parent-fk-rejected", "store-rejected"),
                ParityExpect.StateKeys(
                    "skip-parent-rolled-back",
                    LeftAfter(lines: [100, 101, 102])
                ),
            ],
            new ParityBackendOptions(SkipBefore: ["Insert:orders/50"])
        );

        foreach (var scenario in SaveHookFiringScenarios())
        {
            yield return scenario;
        }
    }

    /// <summary>
    /// Before が飛ばした新しい行は保存されず Added のまま・After も走らず、同じ複数形の保存の他の行は保存され Unchanged になる
    /// （リモートでもサーバーのスキップが応答で戻り、クライアントの Save は成功する）。結果は飛ばした挿入を理由つきで報告する
    /// </summary>
    private static ParityScenario SkipInsertOthersSaved(string reasonName, string? reason) =>
        new(
            WithReason("hook-skip-insert-others-saved", reasonName),
            Basic,
            [
                new NewRootOp("A", new CustomerRow(9, "Ivy"), RowState.Added),
                new NewRootOp("B", new CustomerRow(10, "Jo"), RowState.Added),
                new SaveManyCustomersOp(["A", "B"]),
                ParityExpect.Succeeds("skip-insert-save-succeeds"),
                ParityExpect.Outcome("skip-insert-saves-one-row", "rows=1"),
                ParityExpect.Skipped(
                    "skip-insert-reported",
                    ParitySkip.Line("CustomerEntity", "9", SaveOperation.Insert, reason)
                ),
                ParityExpect.RootState("skip-insert-skipped-stays-added", "A", RowState.Added),
                ParityExpect.RootState("skip-insert-saved-is-unchanged", "B", RowState.Unchanged),
                ParityExpect.Hooks(
                    "skip-insert-before",
                    "Before",
                    "Insert:customers/9",
                    "Insert:customers/10"
                ),
                ParityExpect.Hooks("skip-insert-after", "After", "Insert:customers/10"),
                ParityExpect.StateKeys("skip-insert-rows", KeysWithCustomers(1, 2, 10)),
            ],
            SkipWithReason("Insert:customers/9", reason)
        );

    /// <summary>
    /// Before が更新を飛ばすと、保存先は元の値のまま・渡した行は Updated のまま。結果は飛ばした更新を理由つきで報告する
    /// </summary>
    private static ParityScenario SkipUpdateKeepsStoredRow(string reasonName, string? reason) =>
        new(
            WithReason("hook-skip-update-keeps-stored-row", reasonName),
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new EditMemoOp(S, 10, "changed"),
                new SaveOp(S),
                ParityExpect.Succeeds("skip-update-save-succeeds"),
                ParityExpect.Skipped(
                    "skip-update-reported",
                    ParitySkip.Line("OrderEntity", "10", SaveOperation.Update, reason)
                ),
                ParityExpect.RootState("skip-update-stays-updated", S, RowState.Updated),
                ParityExpect.StateRow("skip-update-stored-row", "orders/10", "memo='first'"),
                ParityExpect.Hooks("skip-update-after", "After"),
            ],
            SkipWithReason("Update:orders/10", reason)
        );

    /// <summary>
    /// 根ごと削除する保存で、根の削除だけを Before が飛ばすと、子ごとに Before / After（Delete）が走って子は消え、根は Before だけが
    /// 走って残る（削除フックは子孫から順＝F5）。結果は根の削除だけを理由つきで報告し、消えた子の削除は報告しない
    /// </summary>
    private static ParityScenario SkipRootDeleteChildrenDeleted(
        string reasonName,
        string? reason
    ) =>
        new(
            WithReason("hook-skip-root-delete-children-deleted", reasonName),
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new AttachLineOp(S, 100),
                new AttachLineOp(S, 101),
                new MarkRemovedOp(S, "orders/10"),
                new SaveOp(S),
                ParityExpect.Succeeds("skip-root-delete-succeeds"),
                ParityExpect.Skipped(
                    "skip-root-delete-reported",
                    ParitySkip.Line("OrderEntity", "10", SaveOperation.Delete, reason)
                ),
                ParityExpect.Hooks(
                    "skip-root-delete-before",
                    "Before",
                    "Delete:order_lines/100",
                    "Delete:order_lines/101",
                    "Delete:orders/10"
                ),
                ParityExpect.Hooks(
                    "skip-root-delete-after",
                    "After",
                    "Delete:order_lines/100",
                    "Delete:order_lines/101"
                ),
                ParityExpect.RootState("skip-root-delete-root-stays-removed", S, RowState.Removed),
                ParityExpect.StateKeys("skip-root-delete-rows", LeftAfter(lines: [102])),
            ],
            SkipWithReason("Delete:orders/10", reason)
        );

    /// <summary>
    /// Save フックの発火の範囲のシナリオ：複数形の保存の発火・直接の書き込みが素通りすること・After が context で書く除外 blob と
    /// 生 SQL・After の例外での巻き戻り
    /// </summary>
    private static IEnumerable<ParityScenario> SaveHookFiringScenarios()
    {
        // 複数形の保存（SaveAsync(IEnumerable)）は、行ごとに Before と After を 1 回ずつ、Before を自分の After より先に走らせる
        yield return new(
            "hook-save-many-fires-each-entity",
            Basic,
            [
                new NewRootOp("A", new CustomerRow(70, "Ann"), RowState.Added),
                new NewRootOp("B", new CustomerRow(71, "Ben"), RowState.Added),
                new SaveManyCustomersOp(["A", "B"]),
                ParityExpect.Succeeds("save-many-hooks-succeeds"),
                ParityExpect.Hooks(
                    "save-many-hooks-before",
                    "Before",
                    "Insert:customers/70",
                    "Insert:customers/71"
                ),
                ParityExpect.Hooks(
                    "save-many-hooks-after",
                    "After",
                    "Insert:customers/70",
                    "Insert:customers/71"
                ),
                ParityExpect.HooksOncePerEntity(
                    "save-many-hooks-each-once-before-after",
                    "Insert:customers/70",
                    "Insert:customers/71"
                ),
                ParityExpect.StateKeys("save-many-hooks-rows", KeysWithCustomers(1, 2, 70, 71)),
            ]
        );

        // 直接の Insert・Update・Delete は Save フックを素通りする（グラフ保存だけが契約）
        yield return new(
            "hook-direct-crud-does-not-fire",
            Basic,
            [
                new InsertOp(new OrderRow(40, 1, 1m, "direct-insert")),
                ParityExpect.Hooks("direct-insert-no-before", "Before"),
                ParityExpect.Hooks("direct-insert-no-after", "After"),
                new LoadOp(S, "orders", 40),
                new EditMemoOp(S, 40, "direct-update"),
                new UpdateOrderOp(S),
                ParityExpect.Outcome("direct-update-updated", "updated=True"),
                ParityExpect.Hooks("direct-update-no-before", "Before"),
                ParityExpect.Hooks("direct-update-no-after", "After"),
                new DeleteOp("orders", 40),
                ParityExpect.Outcome("direct-delete-deleted", "deleted=True"),
                ParityExpect.Hooks("direct-delete-no-before", "Before"),
                ParityExpect.Hooks("direct-delete-no-after", "After"),
            ]
        );

        // BulkInsert も Save フックを素通りする（全機能面だけ＝リモートには無い）
        yield return new(
            "hook-bulk-insert-does-not-fire",
            Basic,
            [
                new BulkInsertOp([new OrderRow(41, 1, 1m, "bulk")]),
                ParityExpect.Outcome("bulk-insert-inserted", "inserted=1"),
                ParityExpect.Hooks("bulk-insert-no-before", "Before"),
                ParityExpect.Hooks("bulk-insert-no-after", "After"),
                ParityExpect.StateRow("bulk-insert-row", "orders/41", "memo='bulk'"),
            ]
        );

        // After が context で除外 blob（payload は Stream・thumb はファイル糖衣）を書くと、同じトランザクションで書かれ、保存の
        // 更新と一緒に保存先に残り、Stream アクセサ（リモートはバイナリの GET）で読める。更新と挿入の両方（EF Core の実装先は
        // context の blob を持たない＝下のシナリオ）
        yield return new(
            "hook-after-writes-blobs",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new EditMemoOp(S, 10, "hooked"),
                new SaveOp(S),
                ParityExpect.Outcome("after-blob-update-rows", "rows=1"),
                ParityExpect.StateRow(
                    "after-blob-update-stored",
                    "orders/10",
                    "memo='hooked'",
                    HookBlobs
                ),
                new ReadBlobOp(10, "payload"),
                ParityExpect.Outcome(
                    "after-blob-update-payload-read",
                    $"read=True bytes={Convert.ToHexString(ParityHookRecorder.HookPayload)}"
                ),
                new ReadBlobOp(10, "thumb"),
                ParityExpect.Outcome(
                    "after-blob-update-thumb-read",
                    $"read=True bytes={Convert.ToHexString(ParityHookRecorder.HookThumb)}"
                ),
                new NewRootOp("B", new OrderRow(13, 1, 5m), RowState.Added),
                new SaveOp("B"),
                ParityExpect.Outcome("after-blob-insert-rows", "rows=1"),
                ParityExpect.StateRow("after-blob-insert-stored", "orders/13", HookBlobs),
                new ReadBlobOp(13, "payload"),
                ParityExpect.Outcome(
                    "after-blob-insert-payload-read",
                    $"read=True bytes={Convert.ToHexString(ParityHookRecorder.HookPayload)}"
                ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:orders/10", ParityHookBehavior.AfterWriteBlob),
                    new ParityHookRule("Insert:orders/13", ParityHookBehavior.AfterWriteBlob),
                ]
            )
        );

        // 同じ形を全実装先で：EF Core の context の blob の書き込みは NotSupportedException（文言で名指しする）で保存ごと巻き戻り、
        // EF Core 単独のサーバーは 500 になる（docs に書いてある違い＝基準と比べず、実装先ごとの期待で書く）
        yield return new(
            "hook-after-write-blob-not-supported-on-ef-core",
            Basic,
            [
                new LoadOp(S, "orders", 10),
                new EditMemoOp(S, 10, "hooked"),
                new MessageOp(new SaveOp(S)),
                ParityExpect.OutcomeByKind(
                    "after-blob-outcome",
                    "rows=1",
                    efCore: "throws NotSupportedException",
                    remoteEfCoreOnly: ParityStep.StoreRejected
                ),
                ParityExpect.Message(
                    "after-blob-ef-core-message",
                    ParityBackendKind.EfCore,
                    "Writing excluded binary columns from a save hook (WriteBinaryColumnAsync) is not available in EF Core mode."
                ),
                ParityExpect.Either(
                    "after-blob-stored",
                    ParityBackendKinds.HasBlobStream,
                    ParityExpect.StateRow("written", "orders/10", "memo='hooked'", HookBlobs),
                    ParityExpect.StateRow("rolled-back", "orders/10", "memo='first'", Order10Blobs)
                ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:orders/10", ParityHookBehavior.AfterWriteBlob),
                ]
            ),
            CompareWithBaseline: false
        );

        // context の WriteBinaryColumnAsync が書けるのは除外した無制限バイナリ列だけ（上の hook-after-writes-blobs が対照）。
        // 除外していない列（memo）と注文に無いプロパティ名へ書くと、QuickER 版・インメモリ（とリモートのサーバー）は何も書かずに
        // ArgumentException で断り、保存ごと巻き戻る。EF Core の context は blob を書かない（NotSupportedException）
        foreach (
            var (id, behavior) in new[]
            {
                (
                    "hook-after-write-binary-to-non-excluded-column-is-refused",
                    ParityHookBehavior.AfterWriteNonExcludedColumn
                ),
                (
                    "hook-after-write-binary-to-unknown-column-is-refused",
                    ParityHookBehavior.AfterWriteUnknownColumn
                ),
            }
        )
        {
            yield return new(
                id,
                Basic,
                [
                    new LoadOp(S, "orders", 10),
                    new EditMemoOp(S, 10, "hooked"),
                    new MessageOp(new SaveOp(S)),
                    ParityExpect.OutcomeByKind(
                        "write-binary-refused",
                        "throws ArgumentException param=propertyName",
                        efCore: "throws NotSupportedException",
                        remote: ParityStep.StoreRejected,
                        remoteEfCoreOnly: ParityStep.StoreRejected
                    ),
                    ParityExpect.Message(
                        "write-binary-refused-message",
                        ParityBackendKind.Ado,
                        "OrderEntity has no excluded unbounded binary column with the property name"
                    ),
                    ParityExpect.Message(
                        "write-binary-refused-message-in-memory",
                        ParityBackendKind.InMemory,
                        "OrderEntity has no excluded unbounded binary column with the property name"
                    ),
                    ParityExpect.StateRow(
                        "write-binary-refused-rolled-back",
                        "orders/10",
                        "memo='first'",
                        Order10Blobs
                    ),
                ],
                new ParityBackendOptions(
                    HookRules: [new ParityHookRule("Update:orders/10", behavior)]
                ),
                CompareWithBaseline: false
            );
        }

        // 前の行の After が除外 blob を書き、後の行の After が投げると、行の更新も blob も巻き戻る（EF Core は blob の書き込みで
        // NotSupportedException になり、同じく巻き戻る。リモートは 500）
        yield return new(
            "hook-after-writes-blob-then-later-after-throws",
            Basic,
            [
                new LoadOp("A", "orders", 10),
                new EditMemoOp("A", 10, "doomed"),
                new LoadOp("B", "orders", 12),
                new EditMemoOp("B", 12, "doomed"),
                new SaveManyOrdersOp(["A", "B"]),
                ParityExpect.OutcomeByKind(
                    "after-blob-then-throw-fails",
                    ParityStep.HookFailure,
                    efCore: "throws NotSupportedException",
                    remote: ParityStep.StoreRejected,
                    remoteEfCoreOnly: ParityStep.StoreRejected
                ),
                ParityExpect.StateRow(
                    "after-blob-then-throw-row-and-blob-rolled-back",
                    "orders/10",
                    "memo='first'",
                    Order10Blobs
                ),
                ParityExpect.StateRow(
                    "after-blob-then-throw-later-row-rolled-back",
                    "orders/12",
                    "memo=null"
                ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:orders/10", ParityHookBehavior.AfterWriteBlob),
                    new ParityHookRule("Update:orders/12", ParityHookBehavior.ThrowAfter),
                ]
            ),
            CompareWithBaseline: false
        );

        // After が context の生 SQL で別の表の行を書くと、同じトランザクションで書かれて残る（インメモリの context は生 SQL を
        // 持たず NotSupportedException で保存ごと巻き戻る）
        yield return new(
            "hook-after-executes-sql",
            Basic,
            [
                new LoadOp(S, "orders", 11),
                new EditMemoOp(S, 11, "hooked"),
                new SaveOp(S),
                ParityExpect.OutcomeByKind(
                    "after-sql-outcome",
                    "rows=1",
                    inMemory: "throws NotSupportedException"
                ),
                ParityExpect.Either(
                    "after-sql-stored",
                    kind => kind != ParityBackendKind.InMemory,
                    ParityExpect.StateRow("written", "customers/2", "note='audit'"),
                    ParityExpect.StateRow("rolled-back", "customers/2", "note=null")
                ),
                ParityExpect.Either(
                    "after-sql-row",
                    kind => kind != ParityBackendKind.InMemory,
                    ParityExpect.StateRow("written", "orders/11", "memo='hooked'"),
                    ParityExpect.StateRow("rolled-back", "orders/11", "memo=null")
                ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:orders/11", ParityHookBehavior.AfterExecuteSql),
                ]
            ),
            CompareWithBaseline: false
        );

        // 前の行の After が生 SQL で別の表の行を書き、後の行の After が投げると、行の更新も生 SQL の行も巻き戻る（インメモリは生 SQL
        // で NotSupportedException になり、同じく巻き戻る。リモートは 500）
        yield return new(
            "hook-after-sql-then-later-after-throws",
            Basic,
            [
                new LoadOp("A", "orders", 11),
                new EditMemoOp("A", 11, "doomed"),
                new LoadOp("B", "orders", 12),
                new EditMemoOp("B", 12, "doomed"),
                new SaveManyOrdersOp(["A", "B"]),
                ParityExpect.OutcomeByKind(
                    "after-sql-then-throw-fails",
                    ParityStep.HookFailure,
                    inMemory: "throws NotSupportedException",
                    remote: ParityStep.StoreRejected,
                    remoteEfCoreOnly: ParityStep.StoreRejected
                ),
                ParityExpect.StateRow(
                    "after-sql-then-throw-sql-row-rolled-back",
                    "customers/2",
                    "note=null"
                ),
                ParityExpect.StateRow(
                    "after-sql-then-throw-row-rolled-back",
                    "orders/11",
                    "memo=null"
                ),
                ParityExpect.StateRow(
                    "after-sql-then-throw-later-row-rolled-back",
                    "orders/12",
                    "memo=null"
                ),
            ],
            new ParityBackendOptions(
                HookRules:
                [
                    new ParityHookRule("Update:orders/11", ParityHookBehavior.AfterExecuteSql),
                    new ParityHookRule("Update:orders/12", ParityHookBehavior.ThrowAfter),
                ]
            ),
            CompareWithBaseline: false
        );
    }
}

/// <summary>Save フックのシナリオの期待</summary>
public static partial class ParityExpect
{
    /// <summary>
    /// 直前の手の Save フックの呼び出し（Before と After を混ぜた発火順・畳まない）が、指定の呼び出しごとに Before と After を
    /// ちょうど 1 回ずつ、Before を自分の After より先に持ち、ほかの呼び出しを持たない（行をまたいだ順序は見ない＝QuickER 版は
    /// 行ごとに Before→After、EF Core とインメモリは Before を先に全部）
    /// </summary>
    public static ExpectOp HooksOncePerEntity(string label, params string[] calls) =>
        new(
            label,
            e =>
            {
                var raw = e.Previous.RawHooks;

                if (raw.Count != calls.Length * 2)
                {
                    return $"hooks [{string.Join(", ", raw)}], expected one Before and one After for each of [{string.Join(", ", calls)}]";
                }

                foreach (var call in calls)
                {
                    var before = raw.Count(h => h == "Before:" + call);
                    var after = raw.Count(h => h == "After:" + call);

                    if (
                        before != 1
                        || after != 1
                        || raw.ToList().IndexOf("Before:" + call)
                            > raw.ToList().IndexOf("After:" + call)
                    )
                    {
                        return $"hooks [{string.Join(", ", raw)}]: {call} fires Before {before} and After {after} times, or After first";
                    }
                }

                return null;
            }
        );

    /// <summary>
    /// 実装先が <paramref name="when"/> を満たせば <paramref name="then"/>、満たさなければ <paramref name="otherwise"/> の期待を確かめる
    /// （docs に書いてある実装先の違いで結果が 2 つに分かれるシナリオ用）
    /// </summary>
    public static ExpectOp Either(
        string label,
        Func<ParityBackendKind, bool> when,
        ExpectOp then,
        ExpectOp otherwise
    ) =>
        new(
            label,
            e =>
                when(e.Kind)
                    ? then.Check(e) is { } a
                        ? $"{then.Label}: {a}"
                        : null
                    : otherwise.Check(e) is { } b
                        ? $"{otherwise.Label}: {b}"
                        : null
        );
}
