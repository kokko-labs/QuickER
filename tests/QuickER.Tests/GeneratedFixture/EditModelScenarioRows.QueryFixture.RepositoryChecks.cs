using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-repository-check：EditModel が Repository へ問い合わせる参照チェック（<c>CheckReferencesAsync</c>）が、保存先の行の値で
/// Entity を組み、保存先の行を持たない EditModel では照会しないこと（覚える・忘れる時点ごと）
/// </summary>
/// <remarks>
/// <para>
/// 保存先は <c>QueryFixture.g.cs</c> のインメモリのストアで、顧客 1（Alice・注文 10 が参照する）と顧客 2（Bob・参照なし）を入れる。
/// Repository は照会に渡された Entity の値を記録する包み（<see cref="RecordingCustomerRepository"/>）で渡し、照会の数と
/// 渡った値を表明する。参照の答えそのものはインメモリの Repository の答え（実装先ごとの答えは Integration の行が見る）。
/// </para>
/// <para>
/// 保存先の値を覚える時点は Mapper の読み込み・保存の読み戻し・<c>AcceptChanges</c>、忘れる時点は保存した削除と、
/// 行が挿入の対象へ戻るとき（<c>MarkSubtreeAdded</c>・<c>MarkDescendantAdded</c>）。<c>BeginEdit</c>・<c>CancelEdit</c> は変えない。
/// </para>
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-repository-check：参照チェックの保存先の値と照会しない行・コレクションの一括の一意性検証と参照チェック</summary>
    internal static ScenarioTable<EditModelRepositoryCheckCase> RepositoryChecks =>
        new(EngineIds.GeneratedRuntime, RepositoryCheckRows().Concat(CollectionCheckRows()));

    /// <summary>新機能の行の札（この表の行はどれも新しく足した参照チェックを確かめる）</summary>
    private static readonly RowTag RepositoryCheckTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "EditModel の CheckReferencesAsync（保存先の行の値で数える・保存先の行の無い EditModel は照会しない）を足した区切り editmodel-refs-unique の行"
    );

    private static IEnumerable<ScenarioRow<EditModelRepositoryCheckCase>> RepositoryCheckRows() =>
        [
            new(
                "stored-key-after-key-edit",
                null,
                "読み込んだ後に主キーを編集しても、読み込んだときの主キーで照会し、そのキーを参照する行が返る",
                new(async world =>
                {
                    var model = world.Load(1);
                    model.BindingCustomerId = "2";

                    var references = await world.ExpectAskedAsync(model, 1, "Alice");
                    references.Should().ContainSingle("注文 10 が顧客 1 を参照する");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "stored-values-after-non-key-edit",
                null,
                "キーでない列を編集しても、照会の Entity の全列は読み込んだときの値",
                new(async world =>
                {
                    var model = world.Load(1);
                    model.BindingName = "Carol";
                    model.BindingBalance = "5";

                    await world.ExpectAskedAsync(model, 1, "Alice", 10m);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "reload-replaces-stored",
                null,
                "同じ EditModel へ別の行を読み込み直すと、後から読み込んだ行の値で照会する",
                new(async world =>
                {
                    var model = world.Load(1);
                    world.Mapper.ApplyToEditModel(
                        world.Entity(2),
                        model,
                        new EditModelLoadContext()
                    );

                    var references = await world.ExpectAskedAsync(model, 2, "Bob");
                    references.Should().BeEmpty("顧客 2 を参照する行は無い");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "reload-with-new-entity-forgets",
                null,
                "読み込んだ EditModel へ新しい行（Added の Entity）を読み込み直すと、前の行の値を忘れる（印を外しても照会しない）",
                new(async world =>
                {
                    var model = world.Load(1);
                    var entity = new CustomerEntity
                    {
                        CustomerId = CustomerIdValue.Create(3),
                        Name = NameValue.Create("Dave"),
                    };
                    entity.MarkAdded();
                    world.Mapper.ApplyToEditModel(entity, model, new EditModelLoadContext());
                    model.MarkUnchanged();

                    await world.ExpectNotAskedAsync(model);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "new-row-not-queried",
                null,
                "新しい行（Added の Entity から読み込んだ EditModel）は照会せずに空を返す",
                new(async world =>
                {
                    var entity = world.Entity(1);
                    entity.MarkAdded();
                    var model = world.Mapper.CreateEditModel(entity);

                    await world.ExpectNotAskedAsync(model);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "never-loaded-not-queried",
                null,
                "Mapper を通さずに new で作った EditModel は、参照される値を入力していても照会しない",
                new(async world =>
                {
                    var model = new CustomerEditModel
                    {
                        BindingCustomerId = "1",
                        BindingName = "Alice",
                    };

                    await world.ExpectNotAskedAsync(model);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "marked-added-after-load-not-queried",
                null,
                "読み込んだ後に挿入の対象（MarkAdded）にした行は照会しない",
                new(async world =>
                {
                    var model = world.Load(1);
                    model.MarkAdded();

                    await world.ExpectNotAskedAsync(model);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "discarded-new-row-not-queried",
                null,
                "挿入の対象に削除の印を付けた行（保存しない新しい行）は照会しない",
                new(async world =>
                {
                    var model = world.Load(1);
                    model.MarkAdded();
                    model.MarkRemoved();

                    await world.ExpectNotAskedAsync(model);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "removed-row-queried",
                null,
                "削除の印の行は保存先の値で照会し、参照する行が返る（削除の前の確認）",
                new(async world =>
                {
                    var model = world.Load(1);
                    model.BindingName = "Carol";
                    model.MarkRemoved();

                    var references = await world.ExpectAskedAsync(model, 1, "Alice");
                    references.Should().ContainSingle();
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "accept-saved-insert-remembers",
                null,
                "挿入を保存して AcceptSaved を通すと、読み戻した値を覚えて照会する（その後の編集は覚えない）",
                new(async world =>
                {
                    var model = world.Mapper.CreateEditModel();
                    model.BindingCustomerId = "3";
                    model.BindingName = "Dave";

                    await world.SaveAsync(model);
                    model.BindingName = "Erin";

                    await world.ExpectAskedAsync(model, 3, "Dave");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "accept-saved-keeps-pre-edit-values",
                null,
                "保存の組み立ての後の編集は、AcceptSaved が確定値へ戻しても保存先の値にしない（保存した値で照会する）",
                new(async world =>
                {
                    var model = world.Load(1);
                    model.BindingName = "Carol";

                    await world.SaveAsync(model, afterBuild: () => model.BindingName = "Erin");

                    model.Name!.Value.Should().Be("Erin", "組み立ての後の編集は残る");
                    await world.ExpectAskedAsync(model, 1, "Carol");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "saved-deletion-forgets",
                null,
                "削除を保存して AcceptSaved を通した行は、削除の印のままでも照会しない（保存先の行が無い）",
                new(async world =>
                {
                    var model = world.Load(2);
                    model.MarkRemoved();

                    await world.SaveAsync(model);

                    model.IsRemoved.Should().BeTrue();
                    await world.ExpectNotAskedAsync(model);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "skipped-deletion-keeps-stored",
                null,
                "保存のフックが削除を飛ばした行は保存先に残るので、覚えた値で照会する",
                new(async world =>
                {
                    var model = world.Load(2);
                    model.MarkRemoved();

                    await world.SaveAsync(model, deletionSkipped: true);

                    await world.ExpectAskedAsync(model, 2, "Bob");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "accept-changes-remembers",
                null,
                "AcceptChanges は今の確定値を保存先の値として覚える（編集した値で照会する）",
                new(async world =>
                {
                    var model = world.Load(1);
                    model.BindingName = "Carol";
                    model.AcceptChanges();

                    await world.ExpectAskedAsync(model, 1, "Carol");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "accept-changes-on-deleted-root-forgets",
                null,
                "削除を組み立てた根の AcceptChanges の後は、根も、その下の行（一覧の要素と孫）も照会しない（保存先の行が無い）",
                new(async world =>
                {
                    var customer = world.Mapper.CreateEditModel(world.Graph(1));
                    var order = customer.Orders.Single();
                    customer.MarkRemoved();
                    world.Mapper.CreateEntity(customer, includeRemoved: true);
                    customer.AcceptChanges();

                    await world.ExpectNotAskedAsync(customer);
                    (
                        await order.CheckReferencesAsync(
                            world.Orders,
                            TestContext.Current.CancellationToken
                        )
                    )
                        .Should()
                        .BeEmpty();
                    world.OrderAsked.Should().Be(0, "子の注文も保存先の行を持たない");
                })
            )
            {
                Tag = RowTag.Ledger("editmodel-saved-deletion-settled"),
            },
            new(
                "accept-changes-on-never-loaded-remembers",
                null,
                "読み込んでいない EditModel も、AcceptChanges の後は今の確定値で照会する",
                new(async world =>
                {
                    var model = new CustomerEditModel
                    {
                        BindingCustomerId = "2",
                        BindingName = "Bob",
                    };
                    model.AcceptChanges();

                    await world.ExpectAskedAsync(model, 2, "Bob");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "cancel-edit-keeps-stored",
                null,
                "行の編集を取り消しても確定しても、覚えた保存先の値は変わらない",
                new(async world =>
                {
                    var cancelled = world.Load(1);
                    cancelled.BeginEdit();
                    cancelled.BindingName = "Carol";
                    cancelled.CancelEdit();

                    await world.ExpectAskedAsync(cancelled, 1, "Alice");

                    var ended = world.Load(1);
                    ended.BeginEdit();
                    ended.BindingName = "Carol";
                    ended.EndEdit();

                    await world.ExpectAskedAsync(ended, 1, "Alice");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "collection-accept-changes-removed-forgets",
                null,
                "コレクションの AcceptChanges が外した削除の印の行は、印を外しても照会しない（保存先の行が無い）",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([world.Entity(1), world.Entity(2)]);
                    var removed = models[1];
                    removed.MarkRemoved();
                    world.Mapper.CreateEntities(models, includeRemoved: true);
                    models.AcceptChanges();
                    removed.MarkUnchanged();

                    await world.ExpectNotAskedAsync(removed);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "collection-saved-deletion-forgets",
                null,
                "コレクションの AcceptSaved が外した、削除を保存した行は、印を外しても照会しない",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([world.Entity(2)]);
                    var removed = models[0];
                    removed.MarkRemoved();

                    await world.SaveAsync(models);
                    models.Should().BeEmpty();
                    removed.MarkUnchanged();

                    await world.ExpectNotAskedAsync(removed);
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
            new(
                "held-removed-saved-forgets",
                null,
                "Remove でコレクションが抱えた行の削除を保存すると、消した行もその子も、MarkUnchanged を呼んでも照会しない",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([world.Graph(1)]);
                    var customer = models[0];
                    var order = customer.Orders.Single();
                    order.MarkRemoved();
                    models.Remove(customer);

                    await world.SaveAsync(models);

                    customer
                        .IsRemoved.Should()
                        .BeTrue("削除を保存した行は、足し直すまで消した行のまま");
                    order
                        .IsDiscardedNewRow.Should()
                        .BeTrue("削除の印の子も、保存しない消した行になる");
                    customer.MarkUnchanged();
                    order.MarkUnchanged();

                    await world.ExpectNotAskedAsync(customer);
                    (
                        await order.CheckReferencesAsync(
                            world.Orders,
                            TestContext.Current.CancellationToken
                        )
                    )
                        .Should()
                        .BeEmpty();
                    world.OrderAsked.Should().Be(0, "子の注文も保存先の行を持たない");
                })
            )
            {
                Tag = RepositoryCheckTag,
            },
        ];
}

/// <summary>em-repository-check の行の入力</summary>
/// <param name="Run">世界を受けて手と表明を流す手順</param>
internal sealed record EditModelRepositoryCheckCase(Func<EditModelRepositoryCheckWorld, Task> Run);

/// <summary>em-repository-check の世界（インメモリのストア・記録する顧客の Repository・Mapper）</summary>
internal sealed class EditModelRepositoryCheckWorld
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly InMemoryDataStore _store = new();
    private readonly RecordingCustomerRepository _recording;
    private readonly RecordingOrderRepository _recordingOrders;

    /// <summary>
    /// 顧客 1（Alice・残高 10・注文 10 が参照する）・顧客 2（Bob・参照なし）・顧客 5（Frank・注文 12 が参照する）を入れた世界を作る
    /// （注文 10 の memo は apple pie、注文 12 は cake）
    /// </summary>
    public EditModelRepositoryCheckWorld()
    {
        Put(
            new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(1),
                Name = NameValue.Create("Alice"),
                Balance = BalanceValue.Create(10m),
            }
        );
        Put(
            new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(2),
                Name = NameValue.Create("Bob"),
            }
        );
        Put(
            new OrderEntity
            {
                OrderId = OrderIdValue.Create(10),
                CustomerId = CustomerIdValue.Create(1),
                Amount = AmountValue.Create(100m),
                Memo = MemoValue.Create("apple pie"),
            }
        );
        Put(
            new CustomerEntity
            {
                CustomerId = CustomerIdValue.Create(5),
                Name = NameValue.Create("Frank"),
            }
        );
        Put(
            new OrderEntity
            {
                OrderId = OrderIdValue.Create(12),
                CustomerId = CustomerIdValue.Create(5),
                Amount = AmountValue.Create(300m),
                Memo = MemoValue.Create("cake"),
            }
        );

        _recording = RecordingCustomerRepository.Wrap(new InMemoryCustomerRepository(_store));
        _recordingOrders = RecordingOrderRepository.Wrap(new InMemoryOrderRepository(_store));
    }

    /// <summary>顧客の Mapper</summary>
    public CustomerMapper Mapper { get; } = new();

    /// <summary>照会を記録する注文の Repository</summary>
    public IOrderRepository Orders => _recordingOrders.Repository;

    /// <summary>注文の参照チェックの照会の数</summary>
    public int OrderAsked => _recordingOrders.Asked;

    /// <summary>注文の一意性の照会の数</summary>
    public int OrderUniqueAsked => _recordingOrders.UniqueAsked;

    /// <summary>注文の一意性の照会が答えを受け取った後に流す手（0 から数えた照会の番号を受ける）</summary>
    public Action<int>? AfterOrderUniqueAnswer
    {
        set => _recordingOrders.AfterUniqueAnswer = value;
    }

    /// <summary>照会を記録する顧客の Repository</summary>
    public ICustomerRepository Customers => _recording.Repository;

    /// <summary>顧客の参照チェックの照会に渡った主キー（照会の順）</summary>
    public IReadOnlyList<int?> AskedCustomerIds =>
        _recording.Asked.Select(asked => asked.CustomerId).ToList();

    /// <summary>顧客の参照チェックの照会を記録した後に流す手（0 から数えた照会の番号を受ける）</summary>
    public Action<int>? BeforeCustomerAnswer
    {
        set => _recording.BeforeAnswer = value;
    }

    /// <summary>入力済みの新しい注文の EditModel（memo は UQ_orders_memo、顧客 1 と金額は UQ_orders_customer_id_amount の構成列）</summary>
    public static OrderEditModel NewOrder(int orderId, string memo) =>
        new()
        {
            BindingOrderId = orderId.ToString(CultureInfo.InvariantCulture),
            BindingCustomerId = "1",
            BindingAmount = (orderId * 10).ToString(CultureInfo.InvariantCulture),
            BindingMemo = memo,
        };

    /// <summary>ストアの顧客を Unchanged の Entity として読む（ナビゲーションなし）</summary>
    public CustomerEntity Entity(int customerId)
    {
        var entity = _store
            .Snapshot<CustomerEntity>()
            .Single(customer => customer.CustomerId.Value == customerId);
        entity.MarkUnchanged();
        return entity;
    }

    /// <summary>ストアの顧客を注文と一緒に Unchanged の Entity として読む</summary>
    public CustomerEntity Graph(int customerId)
    {
        var entity = Entity(customerId);

        foreach (
            var order in _store
                .Snapshot<OrderEntity>()
                .Where(order => order.CustomerId.Value == customerId)
        )
        {
            order.MarkUnchanged();
            entity.Orders.Add(order);
        }

        return entity;
    }

    /// <summary>ストアの顧客を EditModel へ読み込む</summary>
    public CustomerEditModel Load(int customerId) => Mapper.CreateEditModel(Entity(customerId));

    /// <summary>EditModel から保存用の Entity を組んで保存し、AcceptSaved を通す</summary>
    /// <param name="model">保存する EditModel</param>
    /// <param name="afterBuild">組み立ての後・保存の前の手（null は無し）</param>
    /// <param name="deletionSkipped">保存のフックが削除を飛ばしたことにするか（そのときは保存を呼ばないので、Entity に保存の印が付かない）</param>
    public async Task SaveAsync(
        CustomerEditModel model,
        Action? afterBuild = null,
        bool deletionSkipped = false
    )
    {
        var entity = Mapper.CreateEntity(model, includeRemoved: true);
        afterBuild?.Invoke();

        if (!deletionSkipped)
        {
            await new InMemoryCustomerRepository(_store).SaveAsync(entity, cancellationToken: Ct);
        }

        Mapper.AcceptSaved(model, entity);
    }

    /// <summary>コレクションから保存用の Entity を組んで保存し、コレクションの AcceptSaved を通す</summary>
    public async Task SaveAsync(EditModelCollection<CustomerEditModel> models)
    {
        var entities = Mapper.CreateEntities(models, includeRemoved: true);
        await new InMemoryCustomerRepository(_store).SaveAsync(entities, cancellationToken: Ct);
        Mapper.AcceptSaved(models, entities);
    }

    /// <summary>参照チェックが 1 回だけ照会し、渡った Entity の値が期待どおりであることを表明して、答えを返す</summary>
    /// <param name="model">照会する EditModel</param>
    /// <param name="customerId">渡るはずの主キー</param>
    /// <param name="name">渡るはずの名前</param>
    /// <param name="balance">渡るはずの残高（null は表明しない）</param>
    public async Task<IReadOnlyList<ForeignKeyReference>> ExpectAskedAsync(
        CustomerEditModel model,
        int customerId,
        string name,
        decimal? balance = null
    )
    {
        var before = _recording.Asked.Count;
        var references = await model.CheckReferencesAsync(_recording.Repository, Ct);

        _recording.Asked.Count.Should().Be(before + 1, "参照チェックは 1 回照会する");
        var asked = _recording.Asked[^1];
        asked.CustomerId.Should().Be(customerId);
        asked.Name.Should().Be(name);

        if (balance is { } expectedBalance)
        {
            asked.Balance.Should().Be(expectedBalance);
        }

        return references;
    }

    /// <summary>参照チェックが照会せずに空を返すことを表明する</summary>
    public async Task ExpectNotAskedAsync(CustomerEditModel model)
    {
        var before = _recording.Asked.Count;

        (await model.CheckReferencesAsync(_recording.Repository, Ct)).Should().BeEmpty();
        _recording.Asked.Count.Should().Be(before, "保存先の行を持たない EditModel は照会しない");
    }

    private void Put(EntityBaseCore entity)
    {
        entity.MarkAdded();
        _store.Put(entity);
    }
}

/// <summary>参照チェックに渡った顧客の Entity の値</summary>
internal sealed record AskedCustomer(int? CustomerId, string? Name, decimal? Balance);

/// <summary>参照チェックの照会に渡った Entity の値を記録し、手を挟んでから包んだ顧客の Repository へ渡す包み</summary>
public class RecordingCustomerRepository : DispatchProxy
{
    private ICustomerRepository _inner = null!;

    /// <summary>照会に渡った Entity の値（照会の順）</summary>
    internal List<AskedCustomer> Asked { get; } = [];

    /// <summary>照会を記録した後・包んだ Repository へ渡す前に流す手（引数は 0 から数えた照会の番号。null は無し）</summary>
    internal Action<int>? BeforeAnswer { get; set; }

    /// <summary>包んだ Repository</summary>
    public ICustomerRepository Repository { get; private set; } = null!;

    /// <summary>顧客の Repository を包む</summary>
    public static RecordingCustomerRepository Wrap(ICustomerRepository inner)
    {
        var proxy = Create<ICustomerRepository, RecordingCustomerRepository>();
        var recording = (RecordingCustomerRepository)(object)proxy;
        recording._inner = inner;
        recording.Repository = proxy;
        return recording;
    }

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        if (targetMethod.Name == nameof(ICustomerRepository.CheckReferencesAsync))
        {
            var entity = (CustomerEntity)args![0]!;
            Asked.Add(
                new AskedCustomer(
                    entity.CustomerId?.Value,
                    entity.Name?.Value,
                    entity.Balance?.Value
                )
            );
            BeforeAnswer?.Invoke(Asked.Count - 1);
        }

        return targetMethod.Invoke(_inner, args);
    }
}

/// <summary>参照チェックと一意性の照会を数え、一意性の答えの後に手を挟む注文の Repository の包み</summary>
public class RecordingOrderRepository : DispatchProxy
{
    private IOrderRepository _inner = null!;

    /// <summary>参照チェックの照会の数</summary>
    internal int Asked { get; private set; }

    /// <summary>一意性の照会の数</summary>
    internal int UniqueAsked { get; private set; }

    /// <summary>一意性の照会が答えを受け取った後・呼び出し元へ返す前に流す手（引数は 0 から数えた照会の番号。null は無し）</summary>
    internal Action<int>? AfterUniqueAnswer { get; set; }

    /// <summary>包んだ Repository</summary>
    public IOrderRepository Repository { get; private set; } = null!;

    /// <summary>注文の Repository を包む</summary>
    public static RecordingOrderRepository Wrap(IOrderRepository inner)
    {
        var proxy = Create<IOrderRepository, RecordingOrderRepository>();
        var recording = (RecordingOrderRepository)(object)proxy;
        recording._inner = inner;
        recording.Repository = proxy;
        return recording;
    }

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        if (targetMethod.Name == nameof(IOrderRepository.CheckReferencesAsync))
        {
            Asked++;
        }

        if (targetMethod.Name == nameof(IOrderRepository.CheckUniquenessAsync))
        {
            return CheckUniquenessThenHookAsync(
                (OrderEntity)args![0]!,
                (CancellationToken)args[1]!
            );
        }

        return targetMethod.Invoke(_inner, args);
    }

    /// <summary>包んだ Repository で照会し、答えを受け取った後に手を流してから返す</summary>
    private async Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessThenHookAsync(
        OrderEntity entity,
        CancellationToken cancellationToken
    )
    {
        var violations = await _inner.CheckUniquenessAsync(entity, cancellationToken);
        var index = UniqueAsked++;
        AfterUniqueAnswer?.Invoke(index);
        return violations;
    }
}
