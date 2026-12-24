using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-parent：一緒に読んだ親参照を EditModel へ読み込む（Mapper の <c>LoadParentEditModel</c>）。1 回の読み込み
/// （<c>CreateEditModels</c>・<c>CreateEditModel</c> の 1 回の呼び出し）の中で同じ鍵の列・同じキーの親は 1 つの EditModel を共有し、
/// 読み込みの間の表は呼び出しの引数（<c>EditModelLoadContext</c>）だけが持つ。子の保存は親を書かない
/// </summary>
/// <remarks>
/// 名前付きクエリの Include は親を読んだ実体を返すので、画面はこの読み込みで親を子と並べて表示する。共有の表をスレッドや
/// 静的な場所に置くと、例外で終わった読み込みの表が次の読み込みへ残る（<c>parent-exception-leaves-nothing</c> が見る）。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-parent：親参照の EditModel の共有と、子の保存が親を書かないこと</summary>
    internal static ScenarioTable<EditModelParentCase> Parents =>
        new(EngineIds.GeneratedRuntime, ParentRows());

    private static IEnumerable<ScenarioRow<EditModelParentCase>> ParentRows() =>
        [
            new(
                "parent-shared-within-one-load",
                null,
                "1 回の CreateEditModels の中で同じキーの親は 1 つの EditModel、違うキーの親は別の EditModel になり、親の値が読み込まれる",
                new(() =>
                {
                    var alice = ParentCustomer(1, "Alice");
                    var bob = ParentCustomer(2, "Bob");
                    var models = new OrderMapper().CreateEditModels([
                        ParentOrder(10, alice),
                        ParentOrder(11, alice),
                        ParentOrder(12, bob),
                    ]);

                    models[0].Customer.Should().BeSameAs(models[1].Customer);
                    models[2].Customer.Should().NotBeSameAs(models[0].Customer);
                    models[0].Customer!.Name!.Value.Should().Be("Alice");
                    models[2].Customer!.Name!.Value.Should().Be("Bob");
                    models[0].Customer!.HasChanges.Should().BeFalse("読み込んだ親は変更なし");
                })
            ),
            new(
                "parent-shared-by-key-across-instances",
                null,
                "同じキーの親が別々のインスタンスでも（実装先ごとに親を共有するか写すかが違う）、1 回の読み込みでは 1 つの EditModel になる",
                new(() =>
                {
                    var models = new OrderMapper().CreateEditModels([
                        ParentOrder(10, ParentCustomer(1, "Alice")),
                        ParentOrder(11, ParentCustomer(1, "Alice")),
                    ]);

                    models[0].Customer.Should().BeSameAs(models[1].Customer);
                })
            ),
            new(
                "parent-not-loaded-is-null",
                null,
                "親参照を読んでいない実体（ナビゲーションが null）の EditModel の親は null",
                new(() =>
                {
                    var model = new OrderMapper().CreateEditModel(ParentOrder(10, null));

                    model.Customer.Should().BeNull();
                })
            ),
            new(
                "parent-separate-loads-are-not-shared",
                null,
                "別々の読み込み（CreateEditModel を 2 回）では、同じキーの親でも別の EditModel になる",
                new(() =>
                {
                    var alice = ParentCustomer(1, "Alice");
                    var mapper = new OrderMapper();
                    var first = mapper.CreateEditModel(ParentOrder(10, alice));
                    var second = mapper.CreateEditModel(ParentOrder(11, alice));

                    first.Customer.Should().NotBeSameAs(second.Customer);
                })
            ),
            new(
                "parent-nested-load-shares-each-level",
                null,
                "入れ子の親（明細 → 注文 → 顧客）も 1 回の読み込みで段ごとに共有され、注文の親の EditModel は同じ顧客の EditModel を持つ",
                new(() =>
                {
                    var alice = ParentCustomer(1, "Alice");
                    var order10 = ParentOrder(10, alice);
                    var order11 = ParentOrder(11, alice);
                    var models = new OrderLineMapper().CreateEditModels([
                        ParentLine(100, order10),
                        ParentLine(101, order10),
                        ParentLine(102, order11),
                    ]);

                    models[0].Order.Should().BeSameAs(models[1].Order);
                    models[2].Order.Should().NotBeSameAs(models[0].Order);
                    models[0].Order!.Customer.Should().BeSameAs(models[2].Order!.Customer);
                    models[0].Order!.Customer!.Name!.Value.Should().Be("Alice");
                })
            ),
            new(
                "parent-shared-with-explicit-context",
                null,
                "呼び出し側が同じ EditModelLoadContext を渡した読み込みどうしは親を共有する（読み込みの範囲は引数だけが決める）",
                new(() =>
                {
                    var context = new EditModelLoadContext();
                    var mapper = new OrderMapper();
                    var first = mapper.CreateEditModel(
                        ParentOrder(10, ParentCustomer(1, "Alice")),
                        context
                    );
                    var second = mapper.CreateEditModel(
                        ParentOrder(11, ParentCustomer(1, "Alice")),
                        context
                    );

                    first.Customer.Should().BeSameAs(second.Customer);
                })
            ),
            new(
                "parent-exception-leaves-nothing",
                null,
                "例外で終わった読み込みの後の読み込みは、例外の前に作った親の EditModel を使い回さない（共有の表は呼び出しの中だけにある）",
                new(() =>
                {
                    var alice = ParentCustomer(1, "Alice");
                    var mapper = new OrderMapper();
                    var context = new EditModelLoadContext();
                    var before = mapper.CreateEditModel(ParentOrder(9, alice), context);

                    // null の要素で 2 つめの読み込みを例外で終わらせる（1 つめの要素の親はもう表に入っている）
                    var failing = () => mapper.CreateEditModels([ParentOrder(10, alice), null!]);
                    failing.Should().Throw<Exception>();

                    var after = mapper.CreateEditModels([
                        ParentOrder(11, alice),
                        ParentOrder(12, alice),
                    ]);

                    after[0].Customer.Should().BeSameAs(after[1].Customer);
                    after[0].Customer.Should().NotBeSameAs(before.Customer);
                })
            ),
            new(
                "parent-equal-values-of-different-key-columns-not-shared",
                null,
                "違う鍵の列（主キーと一意な列への 2 本の関係）の値が偶然等しい別の親の行は、1 回の読み込みでも別の EditModel になる",
                new(() =>
                {
                    var context = new EditModelLoadContext();
                    var mapper = new CustomerMapper();
                    var viaPrimaryKey = mapper.LoadParentEditModel(
                        ParentCustomer(5, "A", balance: 1m),
                        "CustomerId",
                        static parent => parent.CustomerId.Value,
                        context
                    );
                    var viaUniqueColumn = mapper.LoadParentEditModel(
                        ParentCustomer(7, "B", balance: 5m),
                        "Balance",
                        static parent => (int)parent.Balance!.Value,
                        context
                    );

                    viaUniqueColumn.Should().NotBeSameAs(viaPrimaryKey);
                    viaUniqueColumn!.Name!.Value.Should().Be("B");
                })
            ),
            new(
                "parent-same-key-column-shared",
                null,
                "同じ鍵の列で同じ値の親は、別の関係から読んでも 1 つの EditModel になる（生成の Mapper は主キーが 1 列の親を主キーで引く）",
                new(() =>
                {
                    var context = new EditModelLoadContext();
                    var mapper = new CustomerMapper();
                    var first = mapper.LoadParentEditModel(
                        ParentCustomer(5, "A", balance: 1m),
                        "CustomerId",
                        static parent => parent.CustomerId.Value,
                        context
                    );
                    var second = mapper.LoadParentEditModel(
                        ParentCustomer(5, "A", balance: 1m),
                        "CustomerId",
                        static parent => parent.CustomerId.Value,
                        context
                    );

                    second.Should().BeSameAs(first);
                })
            ),
            new(
                "parent-child-save-does-not-write-parent",
                null,
                "親と親の親の EditModel を編集しても、子の ApplyToEntity・CreateEntity は実体の親参照を書かない（親は親のリポジトリでだけ保存する。表示用の変換の後も同じ）",
                new(() =>
                {
                    var alice = ParentCustomer(1, "Alice");
                    var order = ParentOrder(10, alice);
                    var model = new OrderMapper().CreateEditModel(order);

                    model.Customer!.BindingName = "Changed";
                    model.Customer.HasChanges.Should().BeTrue();
                    new OrderMapper().ApplyToEntity(model, order, includeRemoved: false);

                    order.Customer.Should().BeSameAs(alice);
                    alice.Name.Value.Should().Be("Alice");
                    alice.IsUpdated.Should().BeFalse();
                    model.HasChanges.Should().BeFalse("親の編集は子の変更に数えない");

                    // 2 段上（明細 → 注文 → 顧客）：表示用の変換で親参照を組んだ後でも、保存の変換は親参照を書かない
                    var line = ParentLine(100, ParentOrder(11, ParentCustomer(2, "Bob")));
                    var lineModel = new OrderLineMapper().CreateEditModel(line);
                    lineModel.Order!.BindingMemo = "changed";
                    lineModel.Order.Customer!.BindingName = "Changed";
                    new OrderLineMapper().CreateDisplayEntity(lineModel).Order.Should().NotBeNull();

                    new OrderLineMapper()
                        .CreateEntity(lineModel, includeRemoved: true)
                        .Order.Should()
                        .BeNull();
                    new OrderLineMapper().ApplyToEntity(lineModel, line, includeRemoved: true);
                    line.Order.Memo.Should().BeNull();
                    line.Order.Customer.Name.Value.Should().Be("Bob");
                })
            ),
            new(
                "parent-reload-raises-change-notification",
                null,
                "同じ EditModel へ別の親・親の無い実体を読み直すと、親参照のプロパティの通知が 1 回ずつ出て、新しい親（null）が入る",
                new(() =>
                {
                    var mapper = new OrderMapper();
                    var model = mapper.CreateEditModel(ParentOrder(10, ParentCustomer(1, "Alice")));
                    var before = model.Customer;
                    var notified = new List<string?>();
                    model.PropertyChanged += (_, args) => notified.Add(args.PropertyName);

                    mapper.ApplyToEditModel(ParentOrder(10, ParentCustomer(2, "Bob")), model);

                    model.Customer.Should().NotBeSameAs(before);
                    model.Customer!.Name!.Value.Should().Be("Bob");
                    notified.Count(name => name == nameof(OrderEditModel.Customer)).Should().Be(1);

                    notified.Clear();
                    mapper.ApplyToEditModel(ParentOrder(10, null), model);

                    model.Customer.Should().BeNull();
                    notified.Count(name => name == nameof(OrderEditModel.Customer)).Should().Be(1);
                })
            )
            {
                Tag = ParentNotifyTag,
            },
            new(
                "parent-same-instance-raises-no-change-notification",
                null,
                "親参照へ同じインスタンスを代入しても通知は出ない（違うインスタンスなら 1 回出る。単数の子の setter と同じ形）",
                new(() =>
                {
                    var model = new OrderMapper().CreateEditModel(
                        ParentOrder(10, ParentCustomer(1, "Alice"))
                    );
                    var parent = model.Customer;
                    var notified = new List<string?>();
                    model.PropertyChanged += (_, args) => notified.Add(args.PropertyName);

                    model.Customer = parent;

                    notified.Should().NotContain(nameof(OrderEditModel.Customer));

                    model.Customer = new CustomerEditModel();

                    notified.Count(name => name == nameof(OrderEditModel.Customer)).Should().Be(1);
                    model.ParentModel.Should().BeNull("親参照の代入は ParentModel を書かない");
                })
            )
            {
                Tag = ParentNotifyTag,
            },
            .. ParentFillRows(),
        ];

    /// <summary>親参照の通知の行の札（台帳の答えだけの項目）</summary>
    private static readonly RowTag ParentNotifyTag = RowTag.Ledger("editmodel-parent-nav-notify");

    private static CustomerEntity ParentCustomer(int id, string name, decimal? balance = null)
    {
        var customer = new CustomerEntity
        {
            CustomerId = CustomerIdValue.Create(id),
            Name = NameValue.Create(name),
            Balance = balance is { } value ? BalanceValue.Create(value) : null,
        };
        customer.MarkUnchanged();
        return customer;
    }

    private static OrderEntity ParentOrder(int id, CustomerEntity? customer)
    {
        var order = new OrderEntity
        {
            OrderId = OrderIdValue.Create(id),
            CustomerId = CustomerIdValue.Create(customer?.CustomerId.Value ?? 1),
            Amount = AmountValue.Create(10m),
            Customer = customer!,
        };
        order.MarkUnchanged();
        return order;
    }

    private static OrderLineEntity ParentLine(int id, OrderEntity order)
    {
        var line = new OrderLineEntity
        {
            LineId = LineIdValue.Create(id),
            OrderId = OrderIdValue.Create(order.OrderId.Value),
            ItemName = ItemNameValue.Create("pen"),
            Quantity = QuantityValue.Create(1),
            Order = order,
        };
        line.MarkUnchanged();
        return line;
    }
}

/// <summary>em-parent の入力（行ごとの手順と表明）</summary>
/// <param name="Run">読み込みと表明</param>
internal sealed record EditModelParentCase(Action Run);
