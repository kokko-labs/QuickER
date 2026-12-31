using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>種まき・挿入に使う 1 行の値（実装先ごとに新しいエンティティを組み立てる）</summary>
public abstract record ParityRow
{
    /// <summary>この値で新しいエンティティを組み立てる（RowState は既定のまま）</summary>
    public abstract EntityBaseCore Build();
}

/// <summary>
/// 顧客の行（<paramref name="Referrer"/> は紹介者＝自己参照の親の顧客。<paramref name="Code"/> は一意な顧客コード＝連絡先の
/// customer_code が参照する代替キーで、省略すると <c>K{Id}</c>）
/// </summary>
public sealed record CustomerRow(
    int Id,
    string Name,
    string? Note = null,
    int? Referrer = null,
    string? Code = null
) : ParityRow
{
    /// <summary>省略したときの顧客コード</summary>
    public static string DefaultCode(int id) => $"K{id}";

    public override EntityBaseCore Build() =>
        new CustomerEntity
        {
            CustomerId = CustomerIdValue.Create(Id),
            Name = NameValue.Create(Name),
            Note = Note is null ? null : NoteValue.Create(Note),
            ReferrerId = Referrer is null ? null : CustomerIdValue.Create(Referrer.Value),
            Code = CodeValue.Create(Code ?? DefaultCode(Id)),
        };
}

/// <summary>
/// 連絡先の行（顧客を参照する外部キーを参照アクションごとに持つ：<paramref name="Owner"/>＝必須 × NO ACTION・
/// <paramref name="Watcher"/>＝任意 × NO ACTION・<paramref name="Backup"/>＝任意 × SET NULL・<paramref name="Fallback"/>＝
/// 任意 × SET DEFAULT・<paramref name="CustomerCode"/>＝一意な顧客コードを参照する任意 × NO ACTION）
/// </summary>
public sealed record ContactRow(
    int Id,
    string Label,
    int Owner,
    int? Watcher = null,
    int? Backup = null,
    int? Fallback = null,
    string? CustomerCode = null
) : ParityRow
{
    public override EntityBaseCore Build() =>
        new ContactEntity
        {
            ContactId = ContactIdValue.Create(Id),
            Label = LabelValue.Create(Label),
            OwnerId = CustomerIdValue.Create(Owner),
            WatcherId = Watcher is null ? null : CustomerIdValue.Create(Watcher.Value),
            BackupId = Backup is null ? null : CustomerIdValue.Create(Backup.Value),
            FallbackId = Fallback is null ? null : CustomerIdValue.Create(Fallback.Value),
            CustomerCode = CustomerCode is null ? null : CodeValue.Create(CustomerCode),
        };
}

/// <summary>
/// 注文の行（除外 blob は挿入で書く値。<c>Thumb</c> は NOT NULL）。<paramref name="UnsetBlobs"/> のときは除外 blob を
/// 未取得状態（<c>Payload</c>＝null・<c>Thumb</c>＝空の値）で組み立てる＝UPDATE の経路へ回す根はこの形にする
/// （QuickER 版は、除外列に値の入った行の UPDATE を断る＝docs に書いてある契約）
/// </summary>
public sealed record OrderRow(
    int Id,
    int Customer,
    decimal Amount,
    string? Memo = null,
    byte[]? Payload = null,
    byte[]? Thumb = null,
    DateTime? At = null,
    bool Paid = false,
    bool UnsetBlobs = false
) : ParityRow
{
    public override EntityBaseCore Build() =>
        new OrderEntity
        {
            OrderId = OrderIdValue.Create(Id),
            CustomerId = CustomerIdValue.Create(Customer),
            Amount = AmountValue.Create(Amount),
            Memo = Memo is null ? null : MemoValue.Create(Memo),
            OrderedAt = At is null ? null : OrderedAtValue.Create(At.Value),
            IsPaid = IsPaidValue.Create(Paid),
            Payload = UnsetBlobs || Payload is null ? null : PayloadValue.Create(Payload),
            Thumb = ThumbValue.Create(UnsetBlobs ? [] : Thumb ?? [0xEE]),
        };
}

/// <summary>
/// NOT NULL の列 1 つを null にした注文の行（<paramref name="Column"/> は <see cref="Columns"/> のどれか。ほかの列は正しい値）。
/// DB は挿入を断り、インメモリは NOT NULL を検査せずに挿入する（受け入れた手の差 <see cref="ParityDeviation.NullIntoNotNull"/>）
/// </summary>
public sealed record NullColumnOrderRow(int Id, int Customer, string Column) : ParityRow
{
    /// <summary>null にする列（除外した blob の thumb・普通の列の amount）</summary>
    public static readonly string[] Columns = ["thumb", "amount"];

    public override EntityBaseCore Build() =>
        new OrderEntity
        {
            OrderId = OrderIdValue.Create(Id),
            CustomerId = CustomerIdValue.Create(Customer),
            Amount = Column == "amount" ? null! : AmountValue.Create(1m),
            IsPaid = IsPaidValue.Create(false),
            Thumb = Column == "thumb" ? null! : ThumbValue.Create([0xEE]),
        };
}

/// <summary>明細の行</summary>
public sealed record LineRow(int Id, int Order, string Item, int Qty, decimal? Discount = null)
    : ParityRow
{
    public override EntityBaseCore Build() =>
        new OrderLineEntity
        {
            LineId = LineIdValue.Create(Id),
            OrderId = OrderIdValue.Create(Order),
            Item = ItemValue.Create(Item),
            Quantity = QuantityValue.Create(Qty),
            Discount = Discount is null ? null : DiscountValue.Create(Discount.Value),
        };
}

/// <summary>
/// 一致テストの 1 つの操作。実装先ごとに同じ順で流し、戻り値（または例外）を文字列で返す
/// </summary>
/// <remarks>
/// 実装先に無い操作（リモートの <c>Query()</c>・インメモリの生 SQL・EF Core の blob の Stream）は
/// <see cref="Supports"/> が false を返し、その操作を含むシナリオはその実装先で流さない（docs に書いてある違い）。
/// </remarks>
public abstract record ParityOp
{
    /// <summary>違いの署名に使う操作の名前</summary>
    public virtual string Name => GetType().Name.Replace("Op", "", StringComparison.Ordinal);

    /// <summary>この実装先にある操作か</summary>
    public virtual bool Supports(ParityBackendKind kind) => true;

    /// <summary>操作を流し、戻り値を文字列で返す（例外は呼び出し側が整える）</summary>
    public abstract Task<string> RunAsync(ParityBackend backend, CancellationToken ct);

    /// <summary>根の型に合うリモート面のリポジトリで、単一のグラフ保存を呼ぶ</summary>
    protected static async Task<int> SaveRootAsync(
        ParityBackend backend,
        EntityBaseCore root,
        ParitySaveOptions options,
        CancellationToken ct
    )
    {
        ParityHookRecorder.BeginSave(backend.Hooks);
        var saveOptions = options.ToSaveOptions();

        var saved = await (
            root switch
            {
                CustomerEntity c => backend.Customers.SaveAsync(c, saveOptions, ct),
                OrderEntity o => backend.Orders.SaveAsync(o, saveOptions, ct),
                OrderLineEntity l => backend.Lines.SaveAsync(l, saveOptions, ct),
                ContactEntity c => backend.Contacts.SaveAsync(c, saveOptions, ct),
                EmployeeEntity e => backend
                    .Remote<IEmployeeRemoteRepository>()
                    .SaveAsync(e, saveOptions, ct),
                _ => throw new ArgumentException(root.GetType().Name, nameof(root)),
            }
        );

        return backend.Record(saved);
    }

    /// <summary>スロットの根を返す（無ければテストの書き誤り）</summary>
    protected static EntityBaseCore Root(ParityBackend backend, string slot) =>
        backend.Slots.TryGetValue(slot, out var root)
            ? root
            : throw new InvalidOperationException($"Slot '{slot}' is empty.");

    /// <summary>スロットのグラフから、キーが一致する行を探す（根から子への方向）</summary>
    protected static EntityBaseCore Find(ParityBackend backend, string slot, string key)
    {
        var stack = new Stack<EntityBaseCore>([Root(backend, slot)]);

        while (stack.Count > 0)
        {
            var entity = stack.Pop();

            if (ParityFormat.KeyOf(entity) == key)
            {
                return entity;
            }

            foreach (var child in entity.EnumerateCascadeChildren())
            {
                stack.Push(child);
            }
        }

        throw new InvalidOperationException($"'{key}' is not in slot '{slot}'.");
    }
}

/// <summary>グラフ保存の引数</summary>
public sealed record ParitySaveOptions(
    bool CascadeSave = true,
    bool CascadeDelete = true,
    bool InsertWhenUpdateMissing = false,
    ConcurrencyMode Mode = ConcurrencyMode.Optimistic,
    bool RequireAllOperations = false
)
{
    /// <summary>生成の保存の引数へ写したもの</summary>
    public SaveOptions ToSaveOptions() =>
        new()
        {
            CascadeSave = CascadeSave,
            CascadeDelete = CascadeDelete,
            InsertWhenUpdateMissing = InsertWhenUpdateMissing,
            Mode = Mode,
            RequireAllOperations = RequireAllOperations,
        };
}

/// <summary>種まき（ほかの書き手が挿入する。比べる対象の操作ではない）</summary>
public sealed record SeedOp(ParityRow Row) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        switch (Row.Build())
        {
            case CustomerEntity c:
                await backend.Outside.Customers.InsertAsync(c, ct);
                break;
            case OrderEntity o:
                await backend.Outside.Orders.InsertAsync(o, ct);
                break;
            case OrderLineEntity l:
                await backend.Outside.Lines.InsertAsync(l, ct);
                break;
            case ContactEntity c:
                await backend.Outside.Contacts.InsertAsync(c, ct);
                break;
            case EmployeeEntity e:
                await backend.Outside.Employees.InsertAsync(e, ct);
                break;
            case DepotEntity d:
                await backend.Outside.Depots.InsertAsync(d, ct);
                break;
            case DepotVisitEntity v:
                await backend.Outside.DepotVisits.InsertAsync(v, ct);
                break;
            case CustomerNoteEntity n:
                await backend.Outside.CustomerNotes.InsertAsync(n, ct);
                break;
            case CustomerProfileEntity p:
                await backend.Outside.CustomerProfiles.InsertAsync(p, ct);
                break;
            case AnchorCodeEntity c:
                await backend.Outside.AnchorCodes.InsertAsync(c, ct);
                break;
            case AnchorEntity a:
                await backend.Outside.Anchors.InsertAsync(a, ct);
                break;
            case FolderEntity f:
                await backend.Outside.Folders.InsertAsync(f, ct);
                break;
            case FolderItemEntity i:
                await backend.Outside.FolderItems.InsertAsync(i, ct);

                // 計算列の値は INSERT が書かない（この DB の列は図の DDL の普通の列）ので、DB が作った値の代わりを後から置く
                if (i.ScanDigest is { } digest && backend.Kind != ParityBackendKind.InMemory)
                {
                    await backend.Outside.FolderItems.ExecuteSqlAsync(
                        "UPDATE folder_items SET scan_digest = @Digest WHERE folder_item_id = @Id",
                        new { Digest = digest.Value, Id = i.FolderItemId.Value },
                        ct
                    );
                }

                break;
            case var other:
                throw new ArgumentException(
                    $"No seed path for {other.GetType().Name}.",
                    nameof(Row)
                );
        }

        return "ok";
    }
}

/// <summary>リモート面の <c>InsertAsync</c></summary>
public sealed record InsertOp(ParityRow Row) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        switch (Row.Build())
        {
            case CustomerEntity c:
                await backend.Customers.InsertAsync(c, ct);
                return ParityFormat.Graph(c)[0];
            case OrderEntity o:
                await backend.Orders.InsertAsync(o, ct);
                return ParityFormat.Graph(o)[0];
            case OrderLineEntity l:
                await backend.Lines.InsertAsync(l, ct);
                return ParityFormat.Graph(l)[0];
            case ContactEntity c:
                await backend.Contacts.InsertAsync(c, ct);
                return ParityFormat.Graph(c)[0];
            case EmployeeEntity e:
                await backend.Remote<IEmployeeRemoteRepository>().InsertAsync(e, ct);
                return ParityFormat.Graph(e)[0];
            case CustomerNoteEntity n:
                await backend.Remote<ICustomerNoteRemoteRepository>().InsertAsync(n, ct);
                return ParityFormat.Graph(n)[0];
            case CustomerProfileEntity p:
                await backend.Remote<ICustomerProfileRemoteRepository>().InsertAsync(p, ct);
                return ParityFormat.Graph(p)[0];
            default:
                throw new InvalidOperationException();
        }
    }
}

/// <summary>リモート面の <c>GetByIdAsync</c> で 1 行を読み、スロットへ置く（行が無ければスロットを空にする）</summary>
public sealed record LoadOp(string Slot, string Table, int Id) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        EntityBaseCore? entity = Table switch
        {
            "customers" => await backend.Customers.GetByIdAsync(CustomerIdValue.Create(Id), ct),
            "orders" => await backend.Orders.GetByIdAsync(OrderIdValue.Create(Id), ct),
            "order_lines" => await backend.Lines.GetByIdAsync(LineIdValue.Create(Id), ct),
            "contacts" => await backend.Contacts.GetByIdAsync(ContactIdValue.Create(Id), ct),
            "employees" => await backend
                .Remote<IEmployeeRemoteRepository>()
                .GetByIdAsync(IdValue.Create(Id), ct),
            _ => throw new ArgumentException(Table),
        };

        if (entity is null)
        {
            backend.Slots.Remove(Slot);

            return "null";
        }

        backend.Slots[Slot] = entity;

        return "loaded";
    }
}

/// <summary>全機能面で注文を明細ごと Include して読み、スロットへ置く（リモートには無い）</summary>
public sealed record LoadOrderWithLinesOp(string Slot, int Id) : ParityOp
{
    public override bool Supports(ParityBackendKind kind) => !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = await backend
            .FullOrders.Query()
            .Include(o => o.OrderLines)
            .GetByIdAsync(OrderIdValue.Create(Id), ct);

        if (order is null)
        {
            backend.Slots.Remove(Slot);

            return "null";
        }

        // 子をキーの順に並べ直す（Include が返す子の並びは、SQL でも ORDER BY が無ければ決まらず、インメモリは削除の後で
        // 並びが変わる。並びのまま保存するとフックの順序まで変わるので、比べる前に操作の側でそろえる）
        var lines = order.OrderLines.OrderBy(l => l.LineId.Value).ToList();
        order.OrderLines.Clear();

        foreach (var line in lines)
        {
            order.OrderLines.Add(line);
        }

        backend.Slots[Slot] = order;

        return "loaded";
    }
}

/// <summary>明細をリモート面で 1 行読み、スロットの根（注文）のコレクションへ足す（リモートでもグラフを作れる形）</summary>
public sealed record AttachLineOp(string Slot, int LineId) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var line = await backend.Lines.GetByIdAsync(LineIdValue.Create(LineId), ct);

        if (line is null)
        {
            return "null";
        }

        ((OrderEntity)Root(backend, Slot)).OrderLines.Add(line);

        return "attached";
    }
}

/// <summary>新しいエンティティを組み立て、指定の状態にしてスロットの根に置く</summary>
public sealed record NewRootOp(string Slot, ParityRow Row, RowState State) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var entity = Row.Build();
        ApplyState(entity, State);
        backend.Slots[Slot] = entity;

        return Task.FromResult("built");
    }

    /// <summary>RowState を公開の Mark 系メソッドで立てる</summary>
    internal static void ApplyState(EntityBaseCore entity, RowState state)
    {
        switch (state)
        {
            case RowState.Added:
                entity.MarkAdded();
                break;
            case RowState.Updated:
                entity.MarkUpdated();
                break;
            case RowState.Removed:
                entity.MarkRemoved();
                break;
            case RowState.Unchanged:
                entity.MarkUnchanged();
                break;
        }
    }
}

/// <summary>新しい明細を Added でスロットの根（注文）のコレクションへ足す</summary>
public sealed record AddLineOp(string Slot, LineRow Row) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var line = Row.Build();
        line.MarkAdded();
        ((OrderEntity)Root(backend, Slot)).OrderLines.Add((OrderLineEntity)line);

        return Task.FromResult("added");
    }
}

/// <summary>顧客をリモート面で 1 行読み、スロットの根（顧客）の紹介先のコレクションへ足す</summary>
public sealed record AttachChildCustomerOp(string Slot, int CustomerId) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var child = await backend.Customers.GetByIdAsync(CustomerIdValue.Create(CustomerId), ct);

        if (child is null)
        {
            return "null";
        }

        ((CustomerEntity)Root(backend, Slot)).Customers.Add(child);

        return "attached";
    }
}

/// <summary>新しい顧客を Added でスロットの根（顧客）の紹介先のコレクションへ足す</summary>
public sealed record AddChildCustomerOp(string Slot, CustomerRow Row) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var child = (CustomerEntity)Row.Build();
        child.MarkAdded();
        ((CustomerEntity)Root(backend, Slot)).Customers.Add(child);

        return Task.FromResult("added");
    }
}

/// <summary>
/// 行を組み立てて指定の状態にし、スロットのグラフの行（<paramref name="ParentKey"/>）の子のコレクションへ足す
/// （顧客の下の顧客・顧客の下の注文・注文の下の明細）。保存先の行を読まずに組み立てるので、付け替えた子の元の親は
/// 保存先にしか無い（リモートや切り離したエンティティの形）
/// </summary>
/// <param name="Relation">連絡先を足すときの、顧客から連絡先へのコレクション（ほかの行では使わない）</param>
public sealed record AddChildOp(
    string Slot,
    string ParentKey,
    ParityRow Row,
    RowState State,
    ParityContactRelation Relation = ParityContactRelation.Owner
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var child = Row.Build();
        NewRootOp.ApplyState(child, State);

        switch (Find(backend, Slot, ParentKey), child)
        {
            case (CustomerEntity parent, CustomerEntity customer):
                parent.Customers.Add(customer);
                break;
            case (CustomerEntity parent, OrderEntity order):
                parent.Orders.Add(order);
                break;
            case (OrderEntity parent, OrderLineEntity line):
                parent.OrderLines.Add(line);
                break;
            case (CustomerEntity parent, ContactEntity contact):
                ParityContactRelations.CollectionOf(parent, Relation).Add(contact);
                break;
            default:
                throw new InvalidOperationException(
                    $"'{ParentKey}' cannot hold {child.GetType().Name}."
                );
        }

        return Task.FromResult("added");
    }
}

/// <summary>スロットのグラフの注文のメモを書き換え、Updated にする（Added のままの行は Added のまま）</summary>
public sealed record EditMemoOp(string Slot, int OrderId, string? Memo) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = (OrderEntity)Find(backend, Slot, $"orders/{OrderId}");
        order.Memo = Memo is null ? null : MemoValue.Create(Memo);

        if (order.RowState != RowState.Added)
        {
            order.MarkUpdated();
        }

        return Task.FromResult("edited");
    }
}

/// <summary>スロットのグラフの明細の数量を書き換え、Updated にする</summary>
public sealed record EditQuantityOp(string Slot, int LineId, int Qty) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var line = (OrderLineEntity)Find(backend, Slot, $"order_lines/{LineId}");
        line.Quantity = QuantityValue.Create(Qty);

        if (line.RowState != RowState.Added)
        {
            line.MarkUpdated();
        }

        return Task.FromResult("edited");
    }
}

/// <summary>カスケードのコレクションの形（<see cref="ReplaceLinesWithReadOnlyOp"/> が差し替える形）</summary>
public enum ParityCollectionShape
{
    /// <summary>要素を外せる List（対照）</summary>
    List,

    /// <summary>固定長の配列（<c>ICollection&lt;T&gt;.IsReadOnly</c> が真）</summary>
    Array,

    /// <summary>読み取り専用の ReadOnlyCollection</summary>
    ReadOnly,
}

/// <summary>
/// スロットのグラフの注文の明細のコレクションを、同じ明細を同じ順に持つ別の形（List・配列・ReadOnlyCollection）へ差し替える
/// （利用者が読み取り専用のコレクションを代入した形。行の状態は変えない）
/// </summary>
public sealed record ReplaceLinesWithReadOnlyOp(
    string Slot,
    int OrderId,
    ParityCollectionShape Shape
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = (OrderEntity)Find(backend, Slot, $"orders/{OrderId}");
        var lines = order.OrderLines.ToList();
        order.OrderLines = Shape switch
        {
            ParityCollectionShape.List => lines,
            ParityCollectionShape.Array => lines.ToArray(),
            ParityCollectionShape.ReadOnly =>
                new System.Collections.ObjectModel.ReadOnlyCollection<OrderLineEntity>(lines),
            _ => throw new ArgumentOutOfRangeException(nameof(Shape)),
        };

        return Task.FromResult("replaced");
    }
}

/// <summary>スロットのグラフの行に削除の印を付ける</summary>
public sealed record MarkRemovedOp(string Slot, string Key) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        Find(backend, Slot, Key).MarkRemoved();

        return Task.FromResult("marked");
    }
}

/// <summary>
/// 乱数の列の途中のグラフ保存が持つ形（外部キーが同じ保存のほかの行も指すのにナビゲーションは 1 本だけ・同じ保存の行が手放す
/// 一意な名前を取る。生成器がモデルから決めて保存の手に書く。網羅の計数が読むだけで、流し方は変えない）
/// </summary>
[Flags]
public enum ParityGraphShape
{
    /// <summary>どの形も無い</summary>
    None = 0,

    /// <summary>連絡先が、持たれている顧客のほかに、同じ保存の別の顧客も外部キーで指す（ナビゲーションのコレクションには片方だけにある）</summary>
    ContactOtherParent = 1,

    /// <summary>連絡先が、持たれている顧客を 2 本以上の外部キーで指す（ナビゲーションのコレクションには 1 つだけにある）</summary>
    ContactSameParentTwice = 2,

    /// <summary>社員が、持たれている社員のほかに、同じ保存の別の社員をもう 1 本の自己参照の外部キーで指す</summary>
    EmployeeOtherParent = 4,

    /// <summary>社員の部下と指導の 2 本の自己参照の外部キーが、同じ持ち主の社員を指す（コレクションには片方だけにある）</summary>
    EmployeeSameParentTwice = 8,

    /// <summary>根の顧客の紹介者が、同じ保存の別の顧客を指す（その顧客の紹介先のコレクションには無い）</summary>
    ReferrerHeld = 16,

    /// <summary>名前を変える顧客が、同じ保存で書く順（グラフの順）が前の顧客の手放す一意な名前を取る</summary>
    TakesReleasedName = 32,

    /// <summary>名前を変える顧客が、同じ保存で書く順（グラフの順）が後ろの顧客の手放す一意な名前を取る（どの実装先も手放す顧客を先に書く）</summary>
    TakesReleasedNameEarly = 64,

    /// <summary>顧客の根が 1 対 1 の子（プロフィール）をナビゲーションに置いている（新しい行・変更なし・変更・削除の印のどれも）</summary>
    OneToOneChild = 128,

    /// <summary>顧客（新しい行か名前を変える行）が、同じ保存で名前を変えてから削除の印を付けた顧客の、保存先にまだある一意な名前を取る</summary>
    TakesDeletedName = 256,
}

/// <summary>スロットの根を、根の型のリポジトリでグラフ保存する</summary>
public sealed record SaveOp(string Slot, ParitySaveOptions? Options = null) : ParityOp
{
    /// <summary>保存するグラフの形（乱数の列の途中の保存だけが書く）</summary>
    public ParityGraphShape Shape { get; init; }

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        $"rows={await SaveRootAsync(backend, Root(backend, Slot), Options ?? new(), ct)}";
}

/// <summary>保存の応答を待つ間に、スロットの中の 1 行にすること</summary>
public enum ParityWaitingEdit
{
    /// <summary>明細の数量を変えて、更新にする</summary>
    Quantity,

    /// <summary>明細の数量を変え、変更なしのときだけ更新にする（新しい行は新しい行のまま）</summary>
    QuantityKeepingState,

    /// <summary>明細の主キーを変えて、更新にする</summary>
    Key,

    /// <summary>消す印を付ける</summary>
    Remove,

    /// <summary>送った消す印を外して、更新にする</summary>
    RemovedToUpdated,

    /// <summary>送った消す印を外して、変更なしにする</summary>
    RemovedToUnchanged,
}

/// <summary>スロットの根をグラフ保存し、応答を待つ間に中の 1 行を変える（<see cref="ParityBackend.EditWhileWaitingAsync"/>）</summary>
public sealed record SaveEditedWhileWaitingOp(string Slot, string Key, ParityWaitingEdit Edit)
    : ParityOp
{
    public override string Name => $"SaveEditedWhileWaiting:{Edit}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        // 直結の保存は、消した行をコレクションから外す
        var row = Find(backend, Slot, Key);

        return await backend.EditWhileWaitingAsync(
            async () => $"rows={await SaveRootAsync(backend, Root(backend, Slot), new(), ct)}",
            () => Apply(row)
        );
    }

    private void Apply(EntityBaseCore row)
    {
        switch (Edit)
        {
            case ParityWaitingEdit.Quantity:
                ((OrderLineEntity)row).Quantity = QuantityValue.Create(9);
                break;
            case ParityWaitingEdit.QuantityKeepingState:
                ((OrderLineEntity)row).Quantity = QuantityValue.Create(9);
                row.MarkUpdated();
                return;
            case ParityWaitingEdit.Key:
                ((OrderLineEntity)row).LineId = LineIdValue.Create(903);
                break;
            case ParityWaitingEdit.Remove:
                row.MarkRemoved();
                return;
        }

        row.MarkUnchanged();

        if (Edit != ParityWaitingEdit.RemovedToUnchanged)
        {
            row.MarkUpdated();
        }
    }
}

/// <summary>スロットの中の 1 行（根でなくてよい）を、その型のリポジトリから直接グラフ保存する</summary>
public sealed record SaveMemberOp(string Slot, string Key, ParitySaveOptions? Options = null)
    : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        $"rows={await SaveRootAsync(backend, Find(backend, Slot, Key), Options ?? new(), ct)}";
}

/// <summary>複数のスロットの根（すべて注文）を、注文のリポジトリの複数形のグラフ保存で 1 回に保存する</summary>
public sealed record SaveManyOrdersOp(
    IReadOnlyList<string> SlotNames,
    ParitySaveOptions? Options = null
) : ParityOp
{
    public override string Name => "SaveManyOrders";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var options = Options ?? new();
        var roots = SlotNames.Select(s => (OrderEntity)Root(backend, s)).ToList();
        ParityHookRecorder.BeginSave(backend.Hooks);
        var rows = await backend.Orders.SaveAsync(roots, options.ToSaveOptions(), ct);

        return $"rows={backend.Record(rows)}";
    }
}

/// <summary>複数のスロットの根（すべて顧客）を、顧客のリポジトリの複数形のグラフ保存で 1 回に保存する</summary>
public sealed record SaveManyCustomersOp(IReadOnlyList<string> SlotNames) : ParityOp
{
    /// <summary>保存するグラフの形（乱数の列の途中の保存だけが書く）</summary>
    public ParityGraphShape Shape { get; init; }

    /// <summary>保存の引数（null は既定。乱数の生成器は列の末尾の Save フックの手の全件必須だけを書く）</summary>
    /// <remarks>
    /// 公開のプロパティにしないのは、種の指紋の要約（公開のプロパティを名前の順に書く）を変えないため。乱数の生成器が書く全件必須は、
    /// 同じ種の Save フックの規則の理由と同じ別の乱数の列から引くので、要約に載らなくても本流の列の変化は指紋に出る。
    /// </remarks>
    internal ParitySaveOptions? Options { get; init; }

    public override string Name => "SaveManyCustomers";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var roots = SlotNames.Select(s => (CustomerEntity)Root(backend, s)).ToList();
        ParityHookRecorder.BeginSave(backend.Hooks);
        var rows = await backend.Customers.SaveAsync(
            roots,
            Options?.ToSaveOptions(),
            cancellationToken: ct
        );

        return $"rows={backend.Record(rows)}";
    }
}

/// <summary>スロットの根（注文）を <c>UpdateAsync</c> で更新する</summary>
public sealed record UpdateOrderOp(string Slot, ConcurrencyMode Mode = ConcurrencyMode.Optimistic)
    : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        $"updated={await backend.Orders.UpdateAsync((OrderEntity)Root(backend, Slot), Mode, ct)}";
}

/// <summary>
/// 受け入れた手の差（<see cref="BackendParityKnownDifferences.AcceptedDeviations"/>）を持つ手の印。中の手をそのまま流し、
/// 名前・流せる実装先も中の手のもの（印を付けた手だけが種の指紋の要約で変わる）
/// </summary>
public sealed record DeviatingOp(ParityOp Inner, ParityDeviation Deviation) : ParityOp
{
    public override string Name => Inner.Name;

    public override bool Supports(ParityBackendKind kind) => Inner.Supports(kind);

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        Inner.RunAsync(backend, ct);
}

/// <summary>
/// 中の手を直接の接続の実装先（QuickER 版・インメモリ・EF Core 版）だけで流す（リモートの応答が運ばない違いの上に立つシナリオ）。名前は
/// 中の手のもの
/// </summary>
public sealed record DirectOnlyOp(ParityOp Inner) : ParityOp
{
    public override string Name => Inner.Name;

    public override bool Supports(ParityBackendKind kind) =>
        kind is not (ParityBackendKind.Remote or ParityBackendKind.RemoteEfCoreOnly)
        && Inner.Supports(kind);

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        Inner.RunAsync(backend, ct);
}

/// <summary>中の手を EF Core のサーバーと直結以外で流す（EF Core 版だけが断る保存）。名前は中の手のもの</summary>
public sealed record WithoutEfCoreOp(ParityOp Inner) : ParityOp
{
    public override string Name => Inner.Name;

    public override bool Supports(ParityBackendKind kind) =>
        kind is not (ParityBackendKind.EfCore or ParityBackendKind.RemoteEfCoreOnly)
        && Inner.Supports(kind);

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        Inner.RunAsync(backend, ct);
}

/// <summary>中の手をインメモリ以外で流す（フックの context の生 SQL を使うシナリオ。docs に書いてある違い）。名前は中の手のもの</summary>
public sealed record WithoutInMemoryOp(ParityOp Inner) : ParityOp
{
    public override string Name => Inner.Name;

    public override bool Supports(ParityBackendKind kind) =>
        kind != ParityBackendKind.InMemory && Inner.Supports(kind);

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        Inner.RunAsync(backend, ct);
}

/// <summary>リモート面の <c>DeleteAsync(id)</c></summary>
public sealed record DeleteOp(string Table, int Id) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var deleted = Table switch
        {
            "customers" => await backend.Customers.DeleteAsync(CustomerIdValue.Create(Id), ct),
            "orders" => await backend.Orders.DeleteAsync(OrderIdValue.Create(Id), ct),
            "order_lines" => await backend.Lines.DeleteAsync(LineIdValue.Create(Id), ct),
            "contacts" => await backend.Contacts.DeleteAsync(ContactIdValue.Create(Id), ct),
            _ => throw new ArgumentException(Table),
        };

        return $"deleted={deleted}";
    }
}

/// <summary>ほかの書き手が行を消す（同じ保存先・Save フックなし）</summary>
public sealed record OutsideDeleteOp(string Table, int Id) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var deleted = Table switch
        {
            "customers" => await backend.Outside.Customers.DeleteAsync(
                CustomerIdValue.Create(Id),
                ct
            ),
            "orders" => await backend.Outside.Orders.DeleteAsync(OrderIdValue.Create(Id), ct),
            "order_lines" => await backend.Outside.Lines.DeleteAsync(LineIdValue.Create(Id), ct),
            "contacts" => await backend.Outside.Contacts.DeleteAsync(ContactIdValue.Create(Id), ct),
            _ => throw new ArgumentException(Table),
        };

        return $"deleted={deleted}";
    }
}

/// <summary>全機能面の生 SQL で注文を読み、最初の行をスロットへ置く（QuickER 版と EF Core だけ）</summary>
public sealed record QueryOrdersBySqlOp(string Slot, string Sql) : ParityOp
{
    public override bool Supports(ParityBackendKind kind) =>
        kind is ParityBackendKind.Ado or ParityBackendKind.EfCore;

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var rows = await backend.FullOrders.QueryBySqlAsync(Sql, cancellationToken: ct);

        if (rows.Count == 0)
        {
            backend.Slots.Remove(Slot);

            return "rows=0";
        }

        backend.Slots[Slot] = rows[0];

        return $"rows={rows.Count}";
    }
}

/// <summary><c>ExecuteDeleteAsync</c> の条件</summary>
public enum ParityOrderPredicate
{
    /// <summary>列だけを読む条件（<c>amount &gt;= 100</c>）</summary>
    AmountAtLeast100,

    /// <summary>カスケードのナビゲーションを読む条件（<c>OrderLines.Any()</c>）</summary>
    HasLines,

    /// <summary>
    /// 主キーの値オブジェクトの等値（<c>OrderId == 10</c>）。<c>.Value</c> を読まないので、値オブジェクトの翻訳を登録しない EF Core の
    /// 構成（再試行の構成＝自前の内部サービスプロバイダ）でも翻訳できる
    /// </summary>
    OrderIs10,
}

/// <summary>リモート面の <c>GetByIdAsync</c> か <c>DeleteAsync</c> を、null のキーで呼ぶ</summary>
public sealed record NullKeyOp(string Table, bool Delete) : ParityOp
{
    public override string Name => $"NullKey:{Table}:{(Delete ? "Delete" : "GetById")}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        (Table, Delete) switch
        {
            ("customers", false) =>
                $"found={await backend.Customers.GetByIdAsync(null!, ct) is not null}",
            ("customers", true) => $"deleted={await backend.Customers.DeleteAsync(null!, ct)}",
            ("orders", false) =>
                $"found={await backend.Orders.GetByIdAsync(null!, ct) is not null}",
            ("orders", true) => $"deleted={await backend.Orders.DeleteAsync(null!, ct)}",
            _ => throw new ArgumentException(Table),
        };
}

/// <summary>
/// 注文の除外 blob の Stream アクセサ（とファイル糖衣）を、null のキーで呼ぶ（EF Core は Stream アクセサを持たない＝NotSupported）
/// </summary>
public sealed record NullKeyBlobOp(bool Write, bool ViaFile) : ParityOp
{
    public override string Name =>
        $"NullKeyBlob:{(Write ? "Write" : "Read")}{(ViaFile ? ":File" : "")}";

    public override bool Supports(ParityBackendKind kind) => ParityBackendKinds.HasBlobStream(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        // ファイル糖衣は、ファイルに触れる前に断る（書き込み元のファイルが無くても、null のキーを先に報告する）
        var missing = Path.Combine(Path.GetTempPath(), $"quicker-null-key-{Guid.NewGuid():N}.bin");

        return (Write, ViaFile) switch
        {
            (false, false) =>
                $"read={await backend.Orders.ReadPayloadAsync(null!, new MemoryStream(), ct)}",
            (true, false) =>
                $"written={await backend.Orders.WritePayloadAsync(null!, new MemoryStream([1, 2]), null, ct)}",
            (false, true) =>
                $"read={await backend.Orders.ReadPayloadToFileAsync(null!, missing, ct)}",
            (true, true) =>
                $"written={await backend.Orders.WritePayloadFromFileAsync(null!, missing, ct)}",
        };
    }
}

/// <summary>ほかの操作を、取り消し済みのトークンで流す</summary>
public sealed record CanceledOp(ParityOp Inner) : ParityOp
{
    public override string Name => "Canceled:" + Inner.Name;

    public override bool Supports(ParityBackendKind kind) => Inner.Supports(kind);

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        Inner.RunAsync(backend, new CancellationToken(canceled: true));
}

/// <summary>ページングした <c>Query()</c> の終端</summary>
public enum ParityPagedTerminal
{
    /// <summary><c>ToListAsync</c>（読んだ行の数を返す）</summary>
    Fetch,

    /// <summary><c>CountAsync</c></summary>
    Count,

    /// <summary><c>AnyAsync</c></summary>
    Any,

    /// <summary><c>ExecuteDeleteAsync</c>（カスケードなし）</summary>
    Delete,

    /// <summary><c>ExecuteDeleteAsync</c>（カスケードあり）</summary>
    CascadeDelete,
}

/// <summary>
/// 全機能面の <c>Query()</c> に、条件（<paramref name="MinAmount"/> 以上の金額）・注文 ID の昇順・Skip・Take を当てて、
/// 終端を呼ぶ（リモートには無い）
/// </summary>
public sealed record PagedOrdersOp(
    ParityPagedTerminal Terminal,
    int? Skip = null,
    int? Take = null,
    decimal? MinAmount = null
) : ParityOp
{
    public override string Name =>
        $"PagedOrders:{Terminal}:skip={Skip?.ToString() ?? "-"}:take={Take?.ToString() ?? "-"}";

    public override bool Supports(ParityBackendKind kind) => !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var query = backend.FullOrders.Query();

        if (MinAmount is { } min)
        {
            query = query.Where(o => o.Amount.Value >= min);
        }

        query = query.OrderBy(o => o.OrderId);

        if (Skip is { } skip)
        {
            query = query.Skip(skip);
        }

        if (Take is { } take)
        {
            query = query.Take(take);
        }

        return Terminal switch
        {
            ParityPagedTerminal.Fetch => $"fetched={(await query.ToListAsync(ct)).Count}",
            ParityPagedTerminal.Count => $"count={await query.CountAsync(ct)}",
            ParityPagedTerminal.Any => $"any={await query.AnyAsync(ct)}",
            ParityPagedTerminal.Delete => $"rows={await query.ExecuteDeleteAsync(false, ct)}",
            ParityPagedTerminal.CascadeDelete => $"rows={await query.ExecuteDeleteAsync(true, ct)}",
            _ => throw new ArgumentOutOfRangeException(nameof(Terminal)),
        };
    }
}

/// <summary>全機能面の <c>Query().Where(…).ExecuteDeleteAsync</c> で注文を消す（リモートには無い）</summary>
public sealed record ExecuteDeleteOrdersOp(ParityOrderPredicate Predicate, bool CascadeDelete)
    : ParityOp
{
    public override bool Supports(ParityBackendKind kind) => !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var query = Predicate switch
        {
            ParityOrderPredicate.AmountAtLeast100 => backend
                .FullOrders.Query()
                .Where(o => o.Amount.Value >= 100m),
            ParityOrderPredicate.HasLines => backend
                .FullOrders.Query()
                .Where(o => o.OrderLines.Any()),
            ParityOrderPredicate.OrderIs10 => OrderIs(backend, OrderIdValue.Create(10)),
            _ => throw new ArgumentOutOfRangeException(nameof(Predicate)),
        };

        return $"rows={await query.ExecuteDeleteAsync(CascadeDelete, ct)}";
    }

    /// <summary>主キーが <paramref name="key"/> の注文（キーは変数で渡す＝EF Core はパラメータにする）</summary>
    private static SqlQuery<OrderEntity> OrderIs(ParityBackend backend, OrderIdValue key) =>
        backend.FullOrders.Query().Where(o => o.OrderId == key);
}

/// <summary>
/// 全機能面の <c>Query().ExecuteDeleteAsync</c> で顧客をすべて消す（リモートには無い）。顧客のカスケードは自己参照を含む
/// ＝循環するので、カスケードありでは全実装先が NotSupportedException で断る
/// </summary>
public sealed record ExecuteDeleteCustomersOp(bool CascadeDelete) : ParityOp
{
    public override bool Supports(ParityBackendKind kind) => !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        $"rows={await backend.FullCustomers.Query().Where(c => c.CustomerId.Value >= 1).ExecuteDeleteAsync(CascadeDelete, ct)}";
}

/// <summary>注文の除外 blob をリモート面の Stream アクセサで書く（EF Core は NotSupported＝docs に書いてある違い）</summary>
public sealed record WriteBlobOp(int OrderId, string Column, byte[]? Data) : ParityOp
{
    public override bool Supports(ParityBackendKind kind) => ParityBackendKinds.HasBlobStream(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        using var source = Data is null ? null : new MemoryStream(Data);
        var id = OrderIdValue.Create(OrderId);
        var written = Column switch
        {
            "payload" => await backend.Orders.WritePayloadAsync(id, source, null, ct),
            "thumb" => await backend.Orders.WriteThumbAsync(id, source, null, ct),
            _ => throw new ArgumentException(Column),
        };

        return $"written={written}";
    }
}

/// <summary>注文の除外 blob をリモート面の Stream アクセサで読む（EF Core は NotSupported）</summary>
public sealed record ReadBlobOp(int OrderId, string Column) : ParityOp
{
    public override bool Supports(ParityBackendKind kind) => ParityBackendKinds.HasBlobStream(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        using var destination = new MemoryStream();
        var id = OrderIdValue.Create(OrderId);
        var read = Column switch
        {
            "payload" => await backend.Orders.ReadPayloadAsync(id, destination, ct),
            "thumb" => await backend.Orders.ReadThumbAsync(id, destination, ct),
            _ => throw new ArgumentException(Column),
        };

        return $"read={read} bytes={Convert.ToHexString(destination.ToArray())}";
    }
}

/// <summary>期待を確かめるときに渡す、実装先と直前の手の観測</summary>
/// <param name="Kind">実装先</param>
/// <param name="Backend">実装先（スロットを読む）</param>
/// <param name="Previous">直前の手（期待の手を除く）の観測（戻り値・保存先・フックの生の呼び出し）</param>
public sealed record ParityExpectation(
    ParityBackendKind Kind,
    ParityBackend Backend,
    ParityStep Previous
);

/// <summary>
/// 決定した振る舞いへの期待。基準の QuickER 版と比べるのでなく、実装先ごとに直接確かめる（基準自身が決定に
/// 追いついていない間も、どちらへそろえるかを取り違えないため）。満たさなければ <see cref="Check"/> が理由を返す
/// </summary>
/// <remarks>流す仕組みが直接評価する（<see cref="RunAsync"/> は呼ばれない）。</remarks>
public sealed record ExpectOp(string Label, Func<ParityExpectation, string?> Check) : ParityOp
{
    /// <summary>期待の手の名前の接頭辞</summary>
    public const string NamePrefix = "Expect:";

    public override string Name => NamePrefix + Label;

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        throw new InvalidOperationException("The runner evaluates expectations directly.");
}

/// <summary>スロットのグラフの中の 1 行への参照を、別のスロットの根として持っておく（保存の後もその行を見るため）</summary>
public sealed record KeepOp(string Slot, string Key, string As) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        backend.Slots[As] = Find(backend, Slot, Key);

        return Task.FromResult("kept");
    }
}

/// <summary>顧客から連絡先へのコレクション（連絡先の外部キーごと）</summary>
public enum ParityContactRelation
{
    /// <summary>owner_id（必須 × NO ACTION）</summary>
    Owner,

    /// <summary>watcher_id（任意 × NO ACTION）</summary>
    Watcher,

    /// <summary>backup_id（任意 × SET NULL）</summary>
    Backup,

    /// <summary>fallback_id（任意 × SET DEFAULT）</summary>
    Fallback,

    /// <summary>customer_code（一意な顧客コードを参照する任意 × NO ACTION）</summary>
    CustomerCode,
}

/// <summary>連絡先のコレクションを引く</summary>
public static class ParityContactRelations
{
    /// <summary>顧客の、その関係の連絡先のコレクション</summary>
    public static ICollection<ContactEntity> CollectionOf(
        CustomerEntity customer,
        ParityContactRelation relation
    ) =>
        relation switch
        {
            ParityContactRelation.Owner => customer.ContactsByOwner,
            ParityContactRelation.Watcher => customer.ContactsByWatcher,
            ParityContactRelation.Backup => customer.ContactsByBackup,
            ParityContactRelation.Fallback => customer.ContactsByFallback,
            ParityContactRelation.CustomerCode => customer.ContactsByCustomerCodeCustomer,
            _ => throw new ArgumentOutOfRangeException(nameof(relation)),
        };
}

/// <summary>連絡先をリモート面で 1 行読み、スロットのグラフの顧客（<paramref name="ParentKey"/>）のその関係のコレクションへ足す</summary>
public sealed record AttachContactOp(
    string Slot,
    string ParentKey,
    int ContactId,
    ParityContactRelation Relation
) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var contact = await backend.Contacts.GetByIdAsync(ContactIdValue.Create(ContactId), ct);

        if (contact is null)
        {
            return "null";
        }

        ParityContactRelations
            .CollectionOf((CustomerEntity)Find(backend, Slot, ParentKey), Relation)
            .Add(contact);

        return "attached";
    }
}

/// <summary>
/// スロットのグラフの連絡先（同じインスタンス）を、同じグラフの顧客のその関係のコレクションへも足す（保存が同じインスタンスに
/// 2 つの道で届くグラフを作る。外部キーは変えない）
/// </summary>
public sealed record LinkContactOp(
    string Slot,
    string ParentKey,
    string ContactKey,
    ParityContactRelation Relation
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var parent = (CustomerEntity)Find(backend, Slot, ParentKey);
        var contact = (ContactEntity)Find(backend, Slot, ContactKey);
        ParityContactRelations.CollectionOf(parent, Relation).Add(contact);

        return Task.FromResult("linked");
    }
}

/// <summary>
/// 別のスロット（<paramref name="FromSlot"/>）のグラフの連絡先（同じインスタンス）を、スロットのグラフの顧客の owner のコレクションへも足す
/// （2 つの根のグラフが 1 つの実体を持つ形。外部キーは変えない）
/// </summary>
public sealed record LinkContactFromOp(
    string Slot,
    string ParentKey,
    string FromSlot,
    string ContactKey
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var parent = (CustomerEntity)Find(backend, Slot, ParentKey);
        parent.ContactsByOwner.Add((ContactEntity)Find(backend, FromSlot, ContactKey));

        return Task.FromResult("linked");
    }
}

/// <summary>
/// スロットのグラフの顧客（同じインスタンス）を、同じグラフの顧客の紹介先のコレクションへもう一度足す（保存が同じインスタンスに
/// 2 つの道で届くグラフを作る。外部キーは変えない）
/// </summary>
public sealed record LinkChildCustomerOp(string Slot, string ParentKey, string ChildKey) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var parent = (CustomerEntity)Find(backend, Slot, ParentKey);
        var child = (CustomerEntity)Find(backend, Slot, ChildKey);
        parent.Customers.Add(child);

        return Task.FromResult("linked");
    }
}

/// <summary>
/// 別のスロット（<paramref name="RootSlot"/>）の根の顧客を、スロットのグラフの顧客の紹介先のコレクションへ足す（同じインスタンスを
/// 2 つのグラフに置き、複数形の SaveAsync で 2 つの道から届かせる）
/// </summary>
public sealed record LinkRootCustomerOp(string Slot, string ParentKey, string RootSlot) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var parent = (CustomerEntity)Find(backend, Slot, ParentKey);
        parent.Customers.Add((CustomerEntity)Root(backend, RootSlot));

        return Task.FromResult("linked");
    }
}

/// <summary>
/// スロットのグラフの顧客の列を書き換え、Updated にする（Added のままの行は Added のまま）。null の引数は書き換えない
/// （<paramref name="ClearReferrer"/> のときだけ紹介者を null にする）
/// </summary>
public sealed record EditCustomerOp(
    string Slot,
    int CustomerId,
    string? Note = null,
    string? Code = null,
    int? Referrer = null,
    bool ClearReferrer = false,
    string? NewName = null
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var customer = (CustomerEntity)Find(backend, Slot, $"customers/{CustomerId}");

        if (NewName is not null)
        {
            customer.Name = NameValue.Create(NewName);
        }

        if (Note is not null)
        {
            customer.Note = NoteValue.Create(Note);
        }

        if (Code is not null)
        {
            customer.Code = CodeValue.Create(Code);
        }

        if (Referrer is not null)
        {
            customer.ReferrerId = CustomerIdValue.Create(Referrer.Value);
        }

        if (ClearReferrer)
        {
            customer.ReferrerId = null;
        }

        if (customer.RowState != RowState.Added)
        {
            customer.MarkUpdated();
        }

        return Task.FromResult("edited");
    }
}

/// <summary>連絡先の外部キーの付け替え先（null で外す）</summary>
/// <param name="Relation">付け替える外部キー</param>
/// <param name="Customer">付け替え先の顧客（<see cref="ParityContactRelation.CustomerCode"/> 以外）</param>
/// <param name="Code">付け替え先の顧客コード（<see cref="ParityContactRelation.CustomerCode"/> のとき）</param>
public sealed record ParityContactTarget(
    ParityContactRelation Relation,
    int? Customer,
    string? Code = null
);

/// <summary>スロットのグラフの連絡先のラベルか外部キーを書き換え、Updated にする（Added のままの行は Added のまま）</summary>
public sealed record EditContactOp(
    string Slot,
    int ContactId,
    string? Label = null,
    ParityContactTarget? Target = null
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var contact = (ContactEntity)Find(backend, Slot, $"contacts/{ContactId}");

        if (Label is not null)
        {
            contact.Label = LabelValue.Create(Label);
        }

        if (Target is { } target)
        {
            var id = target.Customer is { } c ? CustomerIdValue.Create(c) : null;

            switch (target.Relation)
            {
                case ParityContactRelation.Owner:
                    contact.OwnerId = id!;
                    break;
                case ParityContactRelation.Watcher:
                    contact.WatcherId = id;
                    break;
                case ParityContactRelation.Backup:
                    contact.BackupId = id;
                    break;
                case ParityContactRelation.Fallback:
                    contact.FallbackId = id;
                    break;
                case ParityContactRelation.CustomerCode:
                    contact.CustomerCode = target.Code is null
                        ? null
                        : CodeValue.Create(target.Code);
                    break;
            }
        }

        if (contact.RowState != RowState.Added)
        {
            contact.MarkUpdated();
        }

        return Task.FromResult("edited");
    }
}

/// <summary>
/// スロットのグラフの連絡先の、その関係の親への参照（ナビゲーション）に、スロットのグラフの顧客を置く（外部キーと状態は変えない＝
/// 外部キーと違う顧客を置けば、親への参照と外部キーが食い違うグラフを作る）。<paramref name="CustomerSlot"/> を渡すと、顧客を
/// その別のスロットのグラフから取る
/// </summary>
public sealed record PointContactAtOp(
    string Slot,
    int ContactId,
    ParityContactRelation Relation,
    int CustomerId,
    string? CustomerSlot = null
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var contact = (ContactEntity)Find(backend, Slot, $"contacts/{ContactId}");
        var customer = (CustomerEntity)Find(
            backend,
            CustomerSlot ?? Slot,
            $"customers/{CustomerId}"
        );

        switch (Relation)
        {
            case ParityContactRelation.Owner:
                contact.Owner = customer;
                break;
            case ParityContactRelation.Watcher:
                contact.Watcher = customer;
                break;
            case ParityContactRelation.Backup:
                contact.Backup = customer;
                break;
            case ParityContactRelation.Fallback:
                contact.Fallback = customer;
                break;
            case ParityContactRelation.CustomerCode:
                contact.CustomerCodeCustomer = customer;
                break;
        }

        return Task.FromResult("pointed");
    }
}

/// <summary>スロットの根（顧客）を <c>UpdateAsync</c> で更新する</summary>
public sealed record UpdateCustomerOp(
    string Slot,
    ConcurrencyMode Mode = ConcurrencyMode.Optimistic
) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        $"updated={await backend.Customers.UpdateAsync((CustomerEntity)Root(backend, Slot), Mode, ct)}";
}

/// <summary>全機能面で顧客を連絡先（全関係）と紹介先ごと Include して読み、スロットへ置く（リモートには無い）</summary>
public sealed record LoadCustomerWithContactsOp(string Slot, int Id) : ParityOp
{
    public override bool Supports(ParityBackendKind kind) => !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var customer = await backend
            .FullCustomers.Query()
            .Include(c => c.ContactsByOwner)
            .Include(c => c.ContactsByWatcher)
            .Include(c => c.ContactsByBackup)
            .Include(c => c.ContactsByFallback)
            .Include(c => c.ContactsByCustomerCodeCustomer)
            .Include(c => c.Customers)
            .GetByIdAsync(CustomerIdValue.Create(Id), ct);

        if (customer is null)
        {
            backend.Slots.Remove(Slot);

            return "null";
        }

        // 子をキーの順に並べ直す（Include が返す子の並びは決まらない＝LoadOrderWithLinesOp と同じ理由）
        foreach (var relation in Enum.GetValues<ParityContactRelation>())
        {
            var collection = ParityContactRelations.CollectionOf(customer, relation);
            var sorted = collection.OrderBy(c => c.ContactId.Value).ToList();
            collection.Clear();

            foreach (var contact in sorted)
            {
                collection.Add(contact);
            }
        }

        var referrals = customer.Customers.OrderBy(c => c.CustomerId.Value).ToList();
        customer.Customers.Clear();

        foreach (var referral in referrals)
        {
            customer.Customers.Add(referral);
        }

        backend.Slots[Slot] = customer;

        return "loaded";
    }
}

/// <summary>
/// ほかの書き手が保存先へ生 SQL を流す（トリガーを張るなど・Save フックなし）。インメモリの保存先は生 SQL を持たないので
/// 流さない（docs に書いてある違い）。種まきの後の最初の手として置く（種まきの段の手は流す実装先を絞らない）
/// </summary>
public sealed record OutsideSqlOp(string Sql) : ParityOp
{
    public override string Name => "OutsideSql";

    public override bool Supports(ParityBackendKind kind) => kind != ParityBackendKind.InMemory;

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        await backend.Outside.Orders.ExecuteSqlAsync(Sql, cancellationToken: ct);

        return "ok";
    }
}

/// <summary>
/// ほかの書き手が保存先へ値を 1 つ返す生 SQL を流し、<c>{Label}={値}</c> を返す（トリガーが書いた表を読むなど）。インメモリの
/// 保存先は生 SQL を持たないので流さない
/// </summary>
public sealed record OutsideScalarOp(string Label, string Sql) : ParityOp
{
    public override string Name => "OutsideScalar";

    public override bool Supports(ParityBackendKind kind) => kind != ParityBackendKind.InMemory;

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct) =>
        $"{Label}={await backend.Outside.Orders.ExecuteScalarSqlAsync<string>(Sql, null, ct)}";
}

/// <summary>
/// ほかの手を流し、例外で終わったらその文言を <see cref="ParityBackend.LastExceptionMessage"/> へ控えてから投げ直す。名前・流せる
/// 実装先・戻り値は中の手のもの（戻り値の書式は文言を比べないので、基準との比較は変わらない）
/// </summary>
public sealed record MessageOp(ParityOp Inner) : ParityOp
{
    public override string Name => Inner.Name;

    public override bool Supports(ParityBackendKind kind) => Inner.Supports(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        backend.LastExceptionMessage = null;

        try
        {
            return await Inner.RunAsync(backend, ct);
        }
        catch (Exception ex)
        {
            backend.LastExceptionMessage = ex.Message;
            throw;
        }
    }
}

/// <summary>スロットのグラフの行（<paramref name="Key"/>）の主キーを書き換える（保存に失敗した新しい行の番号を変えてやり直す形）</summary>
public sealed record RekeyOp(string Slot, string Key, int NewId) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        switch (Find(backend, Slot, Key))
        {
            case OrderEntity order:
                order.OrderId = OrderIdValue.Create(NewId);
                break;
            case OrderLineEntity line:
                line.LineId = LineIdValue.Create(NewId);
                break;
            case var row:
                throw new InvalidOperationException($"No rekey for {row.GetType().Name}.");
        }

        return Task.FromResult("rekeyed");
    }
}

/// <summary>
/// 注文をリモート面で 1 行読み、指定の状態にして、スロットのグラフの顧客（<paramref name="ParentKey"/>）の注文のコレクションへ足す
/// （除外 blob は読んだときのまま保存へ回る）
/// </summary>
public sealed record AttachOrderOp(string Slot, string ParentKey, int OrderId, RowState State)
    : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = await backend.Orders.GetByIdAsync(OrderIdValue.Create(OrderId), ct);

        if (order is null)
        {
            return "null";
        }

        NewRootOp.ApplyState(order, State);
        var parent = (CustomerEntity)Find(backend, Slot, ParentKey);
        parent.Orders.Add(order);

        // Include で読んだときと同じく、子から親への参照も入れる（直接の接続のフックは、これで親の行へ届く）
        order.Customer = parent;

        return "attached";
    }
}

/// <summary>
/// 注文をリモート面で 1 行読み、顧客 <paramref name="Customer"/> へ付け替えて Updated にし、スロットのグラフの顧客
/// （<paramref name="ParentKey"/>）の注文のコレクションへ足す（読んだ行を付け替える形＝除外 blob は読んだときのまま保存へ回る）
/// </summary>
public sealed record AttachMovedOrderOp(string Slot, string ParentKey, int OrderId, int Customer)
    : ParityOp
{
    public override string Name => "AttachMovedOrder";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var order = await backend.Orders.GetByIdAsync(OrderIdValue.Create(OrderId), ct);

        if (order is null)
        {
            return "null";
        }

        order.CustomerId = CustomerIdValue.Create(Customer);
        order.MarkUpdated();
        ((CustomerEntity)Find(backend, Slot, ParentKey)).Orders.Add(order);

        return "attached";
    }
}

/// <summary>
/// スロットのグラフの行（<paramref name="Key"/>）が Include で持つ親の顧客（注文 → 顧客）のメモ（note）を書き換え、Updated にする
/// （親はカスケードの外なので、保存を頼まない親の変更になる。親はスロットに置かない＝比べ方のスロットの列に出さない）
/// </summary>
public sealed record EditIncludedParentOp(string Slot, string Key, string Note) : ParityOp
{
    public override string Name => "EditIncludedParent";

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var parent =
            ((OrderEntity)Find(backend, Slot, Key)).Customer
            ?? throw new InvalidOperationException($"'{Key}' has no included customer.");
        parent.Note = NoteValue.Create(Note);
        parent.MarkUpdated();

        return Task.FromResult("edited");
    }
}
