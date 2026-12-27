using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>置き換えで値の変わる列（前の 4 つは代替キーを持つ顧客・後の 2 つは代替キーの無い注文）</summary>
internal enum ReplacedColumn
{
    /// <summary>制約の無い列（<c>note</c>）</summary>
    Note,

    /// <summary>一意な列（<c>name</c>）</summary>
    Name,

    /// <summary>外部キー（<c>referrer_id</c>）</summary>
    Referrer,

    /// <summary>外部キーに参照される一意な列（<c>code</c>）</summary>
    Code,

    /// <summary>注文の制約の無い列（<c>memo</c>）</summary>
    Memo,

    /// <summary>注文の必須の外部キー（<c>customer_id</c>）</summary>
    Buyer,
}

/// <summary>同じキーの置き換えで消す行が、手元に持つ値</summary>
internal enum RemovedRowValue
{
    /// <summary>保存先のまま</summary>
    AsStored,

    /// <summary>消す前に、新しい行と同じ値へ変えた</summary>
    ChangedFirst,

    /// <summary>読んだ後に、他者が保存先のその列だけを変えた（新しい行はその列を変えず、別の列を変える）</summary>
    StoreChanged,

    /// <summary>空にできる列を取得していない（新しい行のその列は空）</summary>
    NotFetched,
}

/// <summary>
/// 保存先の行を消し、同じキーの新しい行を足す 1 回の保存（<c>graph-replace-same-key-{列}-{消す行の手元の値}-{根の並び}</c>）：
/// 列（<see cref="ReplacedColumn"/>）× 消す行の手元の値（<see cref="RemovedRowValue"/>）× 根の並び
/// </summary>
/// <remarks>
/// 消す行の手元の値は DB へ届かないので、どの組も新しい行の値が残る。EF Core は同じキーの削除と挿入を 1 つの UPDATE に畳むので、
/// 消す行の手元の値を保存先の値と取り違えると、変わった列を書かずに成功を返す。
/// 一意な列 × 保存先のままの組は、決まった形のシナリオ <c>graph-remove-and-add-same-key-roots-*</c> が持つ。
/// 取得していない組は、空にできる列（制約の無い列・外部キー）と、除外した blob（注文の表。消す行はいつも取得していない）だけを流す：
/// 必須の列は空にできないので、取得していなければ新しい行の値といつも違う。
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>除外した blob の組の名前の、列の部分</summary>
    private const string ReplacedBlob = "blob";

    /// <summary>軸から組んだシナリオの名前</summary>
    internal static IEnumerable<string> ReplaceSameKeyNames =>
        Enum.GetValues<RemovedRowValue>().SelectMany(ReplaceSameKeyNamesOf);

    /// <summary>そのうち、消す行の手元の値が <paramref name="removed"/> のシナリオの名前</summary>
    internal static IEnumerable<string> ReplaceSameKeyNamesOf(RemovedRowValue removed) =>
        ReplaceSameKeyScenariosOf(removed).Select(scenario => scenario.Name);

    private static IEnumerable<ParityScenario> ReplaceSameKeyScenarios() =>
        Enum.GetValues<RemovedRowValue>().SelectMany(ReplaceSameKeyScenariosOf);

    private static IEnumerable<ParityScenario> ReplaceSameKeyScenariosOf(RemovedRowValue removed) =>
        from addedFirst in new[] { true, false }
        from scenario in ReplacedColumnsOf(removed)
            .Select(column =>
                IsOrderColumn(column)
                    ? ReplaceSameKeyOrder(column, removed, addedFirst)
                    : ReplaceSameKey(column, removed, addedFirst)
            )
            .Concat(
                removed == RemovedRowValue.NotFetched
                    ? [ReplaceSameKeyClearingBlobs(addedFirst)]
                    : []
            )
        select scenario;

    private static IEnumerable<ReplacedColumn> ReplacedColumnsOf(RemovedRowValue removed) =>
        Enum.GetValues<ReplacedColumn>()
            .Where(column =>
                removed switch
                {
                    RemovedRowValue.AsStored => column != ReplacedColumn.Name,
                    RemovedRowValue.NotFetched => column
                        is ReplacedColumn.Note
                            or ReplacedColumn.Referrer
                            or ReplacedColumn.Memo,
                    _ => true,
                }
            );

    private static bool IsOrderColumn(ReplacedColumn column) =>
        column is ReplacedColumn.Memo or ReplacedColumn.Buyer;

    private static string ReplaceSameKeyName(
        string column,
        RemovedRowValue removed,
        bool addedFirst
    ) =>
        $"graph-replace-same-key-{column}-{removed switch
        {
            RemovedRowValue.AsStored => "as-stored",
            RemovedRowValue.ChangedFirst => "changed-first",
            RemovedRowValue.StoreChanged => "store-changed",
            RemovedRowValue.NotFetched => "not-fetched",
            _ => throw new ArgumentOutOfRangeException(nameof(removed)),
        }}-{(addedFirst ? "added-first" : "removed-first")}";

    private static ParityScenario ReplaceSameKey(
        ReplacedColumn column,
        RemovedRowValue removed,
        bool addedFirst
    )
    {
        var read = new CustomerRow(4, "Dan", "old", Referrer: 1);
        var changed = column switch
        {
            ReplacedColumn.Note => read with { Note = "new" },
            ReplacedColumn.Name => read with { Name = "Dana" },
            ReplacedColumn.Referrer => read with { Referrer = 2 },
            ReplacedColumn.Code => read with { Code = "N4" },
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };

        // 保存先の行・消す行の手元の値・新しい行。他者が変えた組では、保存先だけが変わった値を持つ
        (CustomerRow Stored, CustomerRow Local, CustomerRow Replacing) rows = removed switch
        {
            RemovedRowValue.AsStored => (read, read, changed),
            RemovedRowValue.ChangedFirst => (read, changed, changed),
            RemovedRowValue.StoreChanged => (
                changed,
                read,
                column == ReplacedColumn.Note
                    ? read with
                    {
                        Name = "Dora",
                    }
                    : read with
                    {
                        Note = "mine",
                    }
            ),
            RemovedRowValue.NotFetched => (
                read,
                read with
                {
                    Note = null,
                    Referrer = null,
                },
                column == ReplacedColumn.Note
                    ? read with
                    {
                        Note = null,
                    }
                    : read with
                    {
                        Referrer = null,
                    }
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(removed)),
        };
        var replacing = rows.Replacing;

        return new(
            ReplaceSameKeyName(column.ToString().ToLowerInvariant(), removed, addedFirst),
            [.. Basic, new SeedOp(rows.Stored)],
            [
                new NewRootOp("A", replacing, RowState.Added),
                new NewRootOp("B", rows.Local, RowState.Removed),
                new SaveManyCustomersOp(addedFirst ? ["A", "B"] : ["B", "A"]),
                ReplacedRowCount(),
                ParityExpect.StateRow(
                    "replace-same-key-row",
                    "customers/4",
                    $"name={replacing.Name} ",
                    replacing.Note is null ? "note=null" : $"note='{replacing.Note}'",
                    $"code='{replacing.Code ?? CustomerRow.DefaultCode(4)}'",
                    replacing.Referrer is null ? "referrer=null" : $"referrer={replacing.Referrer}"
                ),
            ]
        );
    }

    /// <summary>代替キーの無い表（注文）の、同じキーの置き換え</summary>
    private static ParityScenario ReplaceSameKeyOrder(
        ReplacedColumn column,
        RemovedRowValue removed,
        bool addedFirst
    )
    {
        var read = new OrderRow(14, 1, 5m, "old", UnsetBlobs: true);
        var changed =
            column == ReplacedColumn.Memo ? read with { Memo = "new" } : read with { Customer = 2 };
        var other = read with { Amount = 6m };
        (OrderRow Stored, OrderRow Local, OrderRow Replacing) rows = removed switch
        {
            RemovedRowValue.AsStored => (read, read, changed),
            RemovedRowValue.ChangedFirst => (read, changed, changed),
            RemovedRowValue.StoreChanged => (changed, read, other),
            RemovedRowValue.NotFetched => (
                read,
                read with
                {
                    Memo = null,
                },
                read with
                {
                    Memo = null,
                }
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(removed)),
        };

        return new(
            ReplaceSameKeyName(column.ToString().ToLowerInvariant(), removed, addedFirst),
            [.. Basic, new SeedOp(rows.Stored)],
            [
                new NewRootOp("A", rows.Replacing, RowState.Added),
                new NewRootOp("B", rows.Local, RowState.Removed),
                new SaveManyOrdersOp(addedFirst ? ["A", "B"] : ["B", "A"]),
                ReplacedRowCount(),
                StoredOrder(rows.Replacing),
            ]
        );
    }

    /// <summary>注文 14 の保存先の行が、新しい行のとおりか</summary>
    private static ParityOp StoredOrder(OrderRow replacing) =>
        ParityExpect.StateRow(
            "replace-same-key-row",
            "orders/14",
            FormattableString.Invariant(
                $"customer={replacing.Customer} amount={replacing.Amount:0} "
            ),
            replacing.Memo is null ? "memo=null" : $"memo='{replacing.Memo}'"
        );

    /// <summary>
    /// 置き換えの、値の組のほかの形：全部の列が同じ・保存先の行が無い・子の置き方・参照される値を変えて古い値を指す子も消す保存と、
    /// 置き換える代わりに更新する保存
    /// </summary>
    private static IEnumerable<ParityScenario> ReplaceSameKeyShapeScenarios() =>
        [
            .. from addedFirst in new[] { true, false }
            from gone in new[] { false, true }
            select ReplaceSameKeyEqualOrder(gone, addedFirst),
            .. from child in Enum.GetValues<ReplacedRowChild>()
            from parentReference in child == ReplacedRowChild.NotLoaded
                ? new[] { false }
                : [false, true]
            select ReplaceSameKeyWithLine(child, parentReference),
            .. from childTableFirst in new[] { true, false }
            select ReplaceReferencedCode(childTableFirst),
            UpdateInsteadOfReplace(),
            .. from parentReference in new[] { false, true }
            select UpdateInsteadOfReplaceWithLine(parentReference),
        ];

    /// <summary>代替キーの値を変える置き換えと、古い値を指す子の削除を 1 回で保存するシナリオの名前（親の表名が前）</summary>
    internal const string ReplaceReferencedCodeParentFirst =
        "graph-replace-same-key-referenced-code-parent-table-first";

    /// <summary>
    /// 代替キーの値を変える置き換えと、古い値を指す子の削除を 1 回で保存する（子の削除を、置き換えより先に流すしかない）
    /// </summary>
    /// <param name="childTableFirst">子の表の名前が親の表の名前より前か（EF Core が順を付けない 2 文は、表の名前の順に流れる）</param>
    private static ParityScenario ReplaceReferencedCode(bool childTableFirst) =>
        new(
            childTableFirst
                ? "graph-replace-same-key-referenced-code-child-table-first"
                : ReplaceReferencedCodeParentFirst,
            [
                .. Basic,
                new SeedOp(new AnchorCodeRow("C1")),
                new SeedOp(new AnchorCodeRow("C2")),
                new SeedOp(new AnchorRow(1)),
                new SeedOp(new AnchorRow(2)),
            ],
            [
                new ReplaceReferencedCodeOp(childTableFirst),
                ParityExpect.OutcomeByKind("replace-same-key-code", "code=N9 children=0"),
            ]
        );

    /// <summary>
    /// 代替キーを持つ表の置き換えの代わりに、読んだ行の値を変えて更新する（読んだ後に他者が変えた列も、手元の値で書く）
    /// </summary>
    private static ParityScenario UpdateInsteadOfReplace()
    {
        var wanted = new CustomerRow(4, "Dana", "mine", Referrer: 2, Code: "N4");

        return new(
            "graph-replace-same-key-update-instead",
            [.. Basic, new SeedOp(new CustomerRow(4, "Dora", "theirs", Referrer: 1))],
            [
                new NewRootOp(S, wanted, RowState.Updated),
                new SaveManyCustomersOp([S]),
                ParityExpect.StateRow(
                    "update-instead-row",
                    "customers/4",
                    "name=Dana",
                    "note='mine'",
                    "code='N4'",
                    "referrer=2"
                ),
            ]
        );
    }

    /// <summary>
    /// DB が連鎖して消す子を持つ注文の置き換えの代わりに、読んだ注文と明細の値を変えて、付けたまま更新する
    /// </summary>
    private static ParityScenario UpdateInsteadOfReplaceWithLine(bool parentReference) =>
        new(
            $"graph-replace-same-key-update-instead-line{(parentReference ? "-with-parent" : "")}",
            [
                .. Basic,
                new SeedOp(new OrderRow(14, 1, 5m, "old", UnsetBlobs: true)),
                new SeedOp(new LineRow(140, 14, "nib", 1)),
            ],
            [
                new UpdateOrderWithLineOp(parentReference),
                ParityExpect.Outcome("update-instead-rows", "rows=2"),
                ParityExpect.StateRow(
                    "update-instead-order",
                    "orders/14",
                    "customer=1 amount=5 ",
                    "memo='new'"
                ),
                ParityExpect.StateRow(
                    "update-instead-line",
                    "order_lines/140",
                    "order=14 item=nib qty=9 "
                ),
            ]
        );

    /// <summary>
    /// 全部の列が同じ注文での置き換え。保存先の行を、読んだ後にほかの書き手が消していたとき（<paramref name="gone"/>）、EF Core は行なしを
    /// 知らせる（docs の違い）
    /// </summary>
    private static ParityScenario ReplaceSameKeyEqualOrder(bool gone, bool addedFirst)
    {
        var row = new OrderRow(14, 1, 5m, "same", UnsetBlobs: true);

        return new(
            $"graph-replace-same-key-{(gone ? "gone" : "equal")}-{(addedFirst ? "added-first" : "removed-first")}",
            [.. Basic, new SeedOp(row)],
            [
                new NewRootOp("A", row, RowState.Added),
                new NewRootOp("B", row, RowState.Removed),
                .. gone ? new ParityOp[] { new OutsideDeleteOp("orders", 14) } : [],
                new SaveManyOrdersOp(addedFirst ? ["A", "B"] : ["B", "A"]),
                gone
                    ? ParityExpect.OutcomeByKind(
                        "replace-same-key-gone",
                        "rows=1",
                        efCore: "throws SaveConflictException reason=NotFound",
                        remoteEfCoreOnly: "throws SaveConflictException reason=NotFound"
                    )
                    : ReplacedRowCount(),
                .. gone ? [] : new[] { StoredOrder(row) },
            ]
        );
    }

    /// <summary>明細を持つ注文の置き換えのシナリオの名前</summary>
    internal static string ReplaceSameKeyLineName(ReplacedRowChild child, bool parentReference) =>
        $"graph-replace-same-key-line-{child.ToString().ToLowerInvariant()}{(parentReference ? "-with-parent" : "")}";

    /// <summary>DB が連鎖して消す子（<c>CASCADE</c> の明細）を持つ注文の置き換え</summary>
    /// <remarks>
    /// QuickER 版は DELETE を流すので、消す行の子は DB の連鎖で消え、変えた子の更新は当たらない。インメモリは外部キーを見ないので、
    /// 子が残る。EF Core 版は 1 つの UPDATE で書き、付けた子が残るかは子から親への参照の有無と経路で割れる。どちらにそろえるかは
    /// グラフ保存の作り直しで決めるので、ここでは期待を置かず、基準との違いを既知の違いが持つ。
    /// </remarks>
    private static ParityScenario ReplaceSameKeyWithLine(
        ReplacedRowChild child,
        bool parentReference
    )
    {
        var kept = "order_lines/140 order=14 item=nib qty=1 ";
        var changed = "order_lines/140 order=14 item=nib qty=9 ";
        var added = "order_lines/141 order=14 item=cap qty=2 ";
        (string Rows, string[] Lines) deletes = child switch
        {
            ReplacedRowChild.NotLoaded or ReplacedRowChild.Kept => ("rows=2", []),
            ReplacedRowChild.Changed => (
                "throws SaveConflictException reason=NotFound key=140",
                [kept]
            ),
            ReplacedRowChild.Added => ("rows=3", [added]),
            _ => ("rows=3", []),
        };
        (int Children, string[] Lines) updates = child switch
        {
            ReplacedRowChild.NotLoaded or ReplacedRowChild.Kept => (0, [kept]),
            ReplacedRowChild.Changed => (1, [changed]),
            ReplacedRowChild.Added => (1, [kept, added]),
            _ => (1, []),
        };

        return new(
            ReplaceSameKeyLineName(child, parentReference),
            [
                .. Basic,
                new SeedOp(new OrderRow(14, 1, 5m, "old", UnsetBlobs: true)),
                new SeedOp(new LineRow(140, 14, "nib", 1)),
            ],
            [
                new ReplaceOrderWithLineOp(child, parentReference),
                new ExpectOp(
                    "replace-same-key-lines",
                    e =>
                    {
                        if (
                            e.Kind is ParityBackendKind.EfCore or ParityBackendKind.RemoteEfCoreOnly
                        )
                        {
                            return null;
                        }

                        var (outcome, lines) =
                            e.Kind == ParityBackendKind.InMemory
                                ? ($"rows={2 + updates.Children}", updates.Lines)
                                : deletes;
                        var stored = e
                            .Previous.State.Where(row =>
                                row.StartsWith("order_lines/14", StringComparison.Ordinal)
                            )
                            .ToList();

                        return
                            e.Previous.Outcome == outcome
                            && stored.Count == lines.Length
                            && stored
                                .Zip(lines)
                                .All(pair =>
                                    pair.First.StartsWith(pair.Second, StringComparison.Ordinal)
                                )
                            ? null
                            : $"outcome {e.Previous.Outcome} lines [{string.Join(", ", stored)}], expected {outcome} [{string.Join(", ", lines)}]";
                    }
                ),
            ]
        );
    }

    /// <summary>blob を持つ注文を、blob の無い同じキーの新しい注文で置き換える（消す行は blob を取得していない）</summary>
    private static ParityScenario ReplaceSameKeyClearingBlobs(bool addedFirst)
    {
        var stored = new OrderRow(14, 1, 5m, Payload: [1, 2, 3], Thumb: [4, 5]);
        var unfetched = stored with { UnsetBlobs = true };

        return new(
            ReplaceSameKeyName(ReplacedBlob, RemovedRowValue.NotFetched, addedFirst),
            [.. Basic, new SeedOp(stored)],
            [
                new NewRootOp("A", unfetched, RowState.Added),
                new NewRootOp("B", unfetched, RowState.Removed),
                new SaveManyOrdersOp(addedFirst ? ["A", "B"] : ["B", "A"]),
                ReplacedRowCount(),
                ParityExpect.StateRow(
                    "replace-same-key-row",
                    "orders/14",
                    "payload=null",
                    "thumb=empty"
                ),
            ]
        );
    }

    /// <summary>置き換えの行数（EF Core 版は削除と挿入を 1 行と数える）</summary>
    private static ParityOp ReplacedRowCount() =>
        ParityExpect.OutcomeByKind(
            "replace-same-key-rows",
            "rows=2",
            efCore: "rows=1",
            remoteEfCoreOnly: "rows=1"
        );
}

/// <summary>
/// 子に参照される一意な値を変える置き換えと、その子の削除を 1 回で保存する。戻り値は、保存先の新しい値と、残った子の数
/// </summary>
/// <param name="ChildTableFirst">
/// true なら顧客（<c>customers.code</c>）と連絡先（<c>contacts</c>）、false なら <c>anchor_codes.code_tag</c> と <c>anchors</c>
/// </param>
public sealed record ReplaceReferencedCodeOp(bool ChildTableFirst) : ParityOp
{
    public override string Name => "ReplaceReferencedCode";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        if (ChildTableFirst)
        {
            var customers = backend.Remote<ICustomerRemoteRepository>();
            var row = new CustomerRow(4, "Dan", Code: "K4");
            await customers.InsertAsync((CustomerEntity)row.Build(), ct);
            await backend
                .Remote<IContactRemoteRepository>()
                .InsertAsync(
                    (ContactEntity)new ContactRow(9, "c", Owner: 1, CustomerCode: "K4").Build(),
                    ct
                );
            var oldCustomer = (CustomerEntity)row.Build();
            var contact = (ContactEntity)
                new ContactRow(9, "c", Owner: 1, CustomerCode: "K4").Build();
            var newCustomer = (CustomerEntity)(row with { Code = "N9" }).Build();
            oldCustomer.MarkRemoved();
            contact.MarkRemoved();
            newCustomer.MarkAdded();
            oldCustomer.ContactsByCustomerCodeCustomer.Add(contact);
            ParityHookRecorder.BeginSave(backend.Hooks);
            backend.Record(
                await customers.SaveAsync([oldCustomer, newCustomer], cancellationToken: ct)
            );
            var stored = await backend.Outside.Customers.GetByIdAsync(
                CustomerIdValue.Create(4),
                ct
            );

            return $"code={stored?.Code.Value} children={(await backend.Outside.Contacts.GetAllAsync(ct)).Count}";
        }

        var codes = backend.Remote<IAnchorCodeRemoteRepository>();
        var anchors = backend.Remote<IAnchorRemoteRepository>();
        var anchor = (await anchors.GetByIdAsync(AnchorIdValue.Create(2), ct))!;
        anchor.TagCode = CodeTagValue.Create("C2");
        await anchors.UpdateAsync(anchor, cancellationToken: ct);
        var oldCode = (AnchorCodeEntity)new AnchorCodeRow("C2").Build();
        var newCode = (AnchorCodeEntity)new AnchorCodeRow("C2").Build();
        newCode.CodeTag = CodeTagValue.Create("N9");
        oldCode.MarkRemoved();
        anchor.MarkRemoved();
        newCode.MarkAdded();
        oldCode.AnchorsByTagCodeAnchorCode.Add(anchor);
        ParityHookRecorder.BeginSave(backend.Hooks);
        backend.Record(await codes.SaveAsync([oldCode, newCode], cancellationToken: ct));
        var storedCode = await backend.Outside.AnchorCodes.GetByIdAsync(
            AnchorCodeValue.Create("C2"),
            ct
        );

        return $"code={storedCode?.CodeTag.Value} children={(await backend.Outside.Anchors.GetAllAsync(ct)).Count - 1}";
    }
}

/// <summary>置き換える注文の明細の置き方</summary>
public enum ReplacedRowChild
{
    /// <summary>グラフに載せない</summary>
    NotLoaded,

    /// <summary>変えずに新しい注文へ付けたまま</summary>
    Kept,

    /// <summary>値を変えて新しい注文へ付けた</summary>
    Changed,

    /// <summary>新しい明細を新しい注文へ付けた</summary>
    Added,

    /// <summary>消す注文の下で消した</summary>
    Removed,

    /// <summary>変えずに消す注文の下へ残した</summary>
    LeftUnderRemoved,
}

/// <summary>明細 140 を持つ注文 14 を消し、同じキーの新しい注文を足す 1 回の保存</summary>
/// <param name="Child">明細の置き方</param>
/// <param name="ParentReference">明細に、付けた注文への参照も入れるか</param>
public sealed record ReplaceOrderWithLineOp(ReplacedRowChild Child, bool ParentReference) : ParityOp
{
    public override string Name => "ReplaceOrderWithLine";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var removed = (OrderEntity)new OrderRow(14, 1, 5m, "old", UnsetBlobs: true).Build();
        var added = (OrderEntity)new OrderRow(14, 1, 5m, "new", UnsetBlobs: true).Build();
        removed.MarkRemoved();
        added.MarkAdded();

        if (Child != ReplacedRowChild.NotLoaded)
        {
            var line =
                Child == ReplacedRowChild.Added
                    ? (OrderLineEntity)new LineRow(141, 14, "cap", 2).Build()
                    : (await backend.Lines.GetByIdAsync(LineIdValue.Create(140), ct))!;
            var holder = Child is ReplacedRowChild.Removed or ReplacedRowChild.LeftUnderRemoved
                ? removed
                : added;

            switch (Child)
            {
                case ReplacedRowChild.Changed:
                    line.Quantity = QuantityValue.Create(9);
                    line.MarkUpdated();
                    break;
                case ReplacedRowChild.Added:
                    line.MarkAdded();
                    break;
                case ReplacedRowChild.Removed:
                    line.MarkRemoved();
                    break;
            }

            holder.OrderLines.Add(line);
            line.Order = ParentReference ? holder : null!;
        }

        ParityHookRecorder.BeginSave(backend.Hooks);

        return $"rows={backend.Record(await backend.Orders.SaveAsync([removed, added], cancellationToken: ct))}";
    }
}

/// <summary>読んだ注文 14 と明細 140 の値を変え、明細を注文に付けたまま更新する 1 回の保存</summary>
/// <param name="ParentReference">明細に、付けた注文への参照も入れるか</param>
public sealed record UpdateOrderWithLineOp(bool ParentReference) : ParityOp
{
    public override string Name => "UpdateOrderWithLine";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = (await backend.Orders.GetByIdAsync(OrderIdValue.Create(14), ct))!;
        var line = (await backend.Lines.GetByIdAsync(LineIdValue.Create(140), ct))!;
        order.Memo = MemoValue.Create("new");
        order.MarkUpdated();
        line.Quantity = QuantityValue.Create(9);
        line.MarkUpdated();
        order.OrderLines.Add(line);
        line.Order = ParentReference ? order : null!;
        ParityHookRecorder.BeginSave(backend.Hooks);

        return $"rows={backend.Record(await backend.Orders.SaveAsync([order], cancellationToken: ct))}";
    }
}
