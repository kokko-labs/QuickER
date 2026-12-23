using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-display：EditModel を表示用の Entity へ変換する（Mapper の <c>CreateDisplayEntity</c>・<c>CreateDisplayEntities</c>）。
/// 親参照は、EditModel が親の EditModel を持ち外部キーが親のキーと合うときだけ書き、1 回の変換の中で同じ親は 1 つの Entity になる
/// </summary>
/// <remarks>
/// <para>
/// 軸は 5 つ：段（子 → 親 → 親の親・親から親の子へ戻らない・根の子の親参照が根へ戻る）× 外部キーの一致（合う・編集で外れる・
/// 親を読んでいない）× 共有（同じインスタンス・別のインスタンスの同じキー・別々の変換・新しい行・先に親として組んだ行を後で行として
/// 変換する〔インスタンスとキーの 2 つの分岐〕）× 削除の印（一覧は外す・単独の根は変換する・子の一覧から外す）× 保存の変換
/// （表示用の変換は保存の記録を置き換えない・保存の変換は親参照を書かない＝em-parent の行 <c>parent-child-save-does-not-write-parent</c>）。
/// </para>
/// <para>
/// 鍵の形（整数の幅の違う外部キー・バイナリのキー・値オブジェクトの無い構成）と、木の外の表から木の節を指す親参照は
/// <c>CodegenCaseTests</c> の行 <c>exec-mapper-display-entity-*</c> が見る（このフィクスチャは値オブジェクトの int のキーだけ）。
/// </para>
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-display：表示用の変換の親参照・共有・削除の印</summary>
    internal static ScenarioTable<EditModelParentCase> Displays =>
        new(EngineIds.GeneratedRuntime, DisplayRows());

    /// <summary>新機能の行の札（この表の行はどれも新しく足した表示用の変換を確かめる）</summary>
    private static readonly RowTag DisplayTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "Mapper の表示用の変換（CreateDisplayEntity・CreateDisplayEntities＝親参照を外部キーが合うときだけ書き、1 回の変換で共有する）を足した区切りの行"
    );

    private static IEnumerable<ScenarioRow<EditModelParentCase>> DisplayRows() =>
        [
            DisplayRow(
                "display-parent-set-from-edited-parent",
                "外部キーが親のキーと合う親参照は、親の EditModel の確定値（編集した値）で組んだ新しい Entity になり、読んだ実体も EditModel も変えない",
                () =>
                {
                    var alice = ParentCustomer(1, "Alice");
                    var model = new OrderMapper().CreateEditModel(ParentOrder(10, alice));
                    model.Customer!.BindingName = "Changed";

                    var entity = new OrderMapper().CreateDisplayEntity(model);

                    entity.Customer.Should().NotBeNull().And.NotBeSameAs(alice);
                    entity.Customer.Name.Value.Should().Be("Changed");
                    entity.Customer.IsUpdated.Should().BeTrue("親の RowState を写す");
                    alice.Name.Value.Should().Be("Alice");
                    model
                        .Customer.HasChanges.Should()
                        .BeTrue("表示用の変換は EditModel を変えない");
                }
            ),
            DisplayRow(
                "display-parent-null-when-not-loaded",
                "親参照を読んでいない EditModel（親が null）の Entity の親参照は null",
                () =>
                {
                    var model = new OrderMapper().CreateEditModel(ParentOrder(10, null));

                    new OrderMapper().CreateDisplayEntity(model).Customer.Should().BeNull();
                }
            ),
            DisplayRow(
                "display-parent-null-when-foreign-key-edited",
                "外部キーを編集して親の EditModel のキーと合わなくなった行の親参照は null（外部キーの値は編集した値）",
                () =>
                {
                    var model = new OrderMapper().CreateEditModel(
                        ParentOrder(10, ParentCustomer(1, "Alice"))
                    );
                    model.BindingCustomerId = "2";

                    var entity = new OrderMapper().CreateDisplayEntity(model);

                    entity.Customer.Should().BeNull();
                    entity.CustomerId.Value.Should().Be(2);
                }
            ),
            DisplayRow(
                "display-nested-levels-shared-each-level",
                "入れ子の親（明細 → 注文 → 顧客）も 1 回の変換で段ごとに共有され、同じ注文を指す明細は同じ注文の Entity、2 つの注文は同じ顧客の Entity を持つ",
                () =>
                {
                    var lines = NestedLines();

                    var entities = new OrderLineMapper().CreateDisplayEntities(lines);

                    entities[0].Order.Should().NotBeNull().And.BeSameAs(entities[1].Order);
                    entities[2].Order.Should().NotBeNull().And.NotBeSameAs(entities[0].Order);
                    entities[0]
                        .Order.Customer.Should()
                        .NotBeNull()
                        .And.BeSameAs(entities[2].Order.Customer);
                    entities[0].Order.Customer.Name.Value.Should().Be("Alice");
                }
            ),
            DisplayRow(
                "display-parent-children-not-built",
                "親として組んだ Entity は親の子の一覧を組まない（注文の明細・顧客の注文は空。親から子へ戻らない）",
                () =>
                {
                    var lines = NestedLines();
                    lines[0]
                        .Order!.OrderLines.Should()
                        .NotBeEmpty("読み込んだ注文の EditModel は明細を持つ");

                    var entities = new OrderLineMapper().CreateDisplayEntities(lines);

                    entities[0].Order.OrderLines.Should().BeEmpty();
                    entities[0].Order.Customer.Orders.Should().BeEmpty();
                }
            ),
            DisplayRow(
                "display-separate-conversions-not-shared",
                "別々の変換（CreateDisplayEntity を 2 回）では、同じ親の EditModel でも別の Entity になる",
                () =>
                {
                    var models = new OrderMapper().CreateEditModels([
                        ParentOrder(10, ParentCustomer(1, "Alice")),
                        ParentOrder(11, ParentCustomer(1, "Alice")),
                    ]);
                    var mapper = new OrderMapper();

                    mapper
                        .CreateDisplayEntity(models[0])
                        .Customer.Should()
                        .NotBeSameAs(mapper.CreateDisplayEntity(models[1]).Customer);
                }
            ),
            DisplayRow(
                "display-shared-by-key-first-wins",
                "別々に読んだ同じキーの親（別のインスタンス）も 1 回の変換では 1 つの Entity になり、列は先に変換した方の値",
                () =>
                {
                    var mapper = new OrderMapper();
                    var first = mapper.CreateEditModel(ParentOrder(10, ParentCustomer(1, "Alice")));
                    var second = mapper.CreateEditModel(
                        ParentOrder(11, ParentCustomer(1, "Alice"))
                    );
                    second.Customer!.BindingName = "Alicia";
                    first.Customer.Should().NotBeSameAs(second.Customer);

                    var entities = mapper.CreateDisplayEntities([first, second]);

                    entities[0].Customer.Should().BeSameAs(entities[1].Customer);
                    entities[0].Customer.Name.Value.Should().Be("Alice");
                }
            ),
            DisplayRow(
                "display-shared-with-explicit-context",
                "呼び出し側が同じ DisplayEntityContext を渡した変換どうしは親を共有する（変換の範囲は引数だけが決める）",
                () =>
                {
                    var mapper = new OrderMapper();
                    var first = mapper.CreateEditModel(ParentOrder(10, ParentCustomer(1, "Alice")));
                    var second = mapper.CreateEditModel(
                        ParentOrder(11, ParentCustomer(1, "Alice"))
                    );
                    var context = new DisplayEntityContext();

                    mapper
                        .CreateDisplayEntity(first, context)
                        .Customer.Should()
                        .BeSameAs(mapper.CreateDisplayEntity(second, context).Customer);
                }
            ),
            DisplayRow(
                "display-parent-first-then-row-same-instance",
                "先に親として組んだ顧客（子なし）を、同じ変換で同じインスタンスを行として変換すると、同じ Entity に注文の子が組まれる",
                () =>
                {
                    var customer = CustomerWithOrders("Alice");
                    var order = OrderPointingAt(customer);
                    var context = new DisplayEntityContext();

                    var parent = new OrderMapper().CreateDisplayEntity(order, context).Customer;
                    parent.Orders.Should().BeEmpty("親として組んだときは子を組まない");

                    var row = new CustomerMapper().CreateDisplayEntity(customer, context);

                    row.Should().BeSameAs(parent);
                    row.Orders.Should().ContainSingle().Which.OrderId.Value.Should().Be(10);
                }
            ),
            DisplayRow(
                "display-parent-first-then-row-same-key",
                "先に親として組んだ顧客を、同じ変換で同じキーの別のインスタンスを行として変換すると、同じ Entity に後の方の注文の子が組まれ、列は先の方の値",
                () =>
                {
                    var asParent = CustomerWithOrders("Alice");
                    var asRow = CustomerWithOrders("Alice");
                    asRow.BindingName = "Alicia";
                    asParent.Orders.Clear();
                    var order = OrderPointingAt(asParent);
                    var context = new DisplayEntityContext();

                    var parent = new OrderMapper().CreateDisplayEntity(order, context).Customer;
                    var row = new CustomerMapper().CreateDisplayEntity(asRow, context);

                    row.Should().BeSameAs(parent);
                    row.Orders.Should().ContainSingle("子を求めて来た後のインスタンスの子");
                    row.Name.Value.Should().Be("Alice");
                }
            ),
            DisplayRow(
                "display-root-child-parent-ends-at-root",
                "根の子の親参照が根（同じキー）を指す読み込みは、子の親参照が根の Entity になって止まる",
                () =>
                {
                    var customer = CustomerWithOrders("Alice");

                    var entity = new CustomerMapper().CreateDisplayEntity(customer);

                    entity.Orders.Should().ContainSingle().Which.Customer.Should().BeSameAs(entity);
                }
            ),
            DisplayRow(
                "display-removed-rows-left-out",
                "一覧の変換は削除の印の行と Remove で外した行を変換せず、根の子の一覧からも削除の印の子を外す",
                () =>
                {
                    var models = new OrderMapper().CreateEditModels([
                        ParentOrder(10, ParentCustomer(1, "Alice")),
                        ParentOrder(11, ParentCustomer(1, "Alice")),
                        ParentOrder(12, ParentCustomer(1, "Alice")),
                    ]);
                    models[1].MarkRemoved();
                    models.Remove(models[2]);
                    models.RemovedItems.Should().ContainSingle();

                    new OrderMapper()
                        .CreateDisplayEntities(models)
                        .Select(entity => entity.OrderId.Value)
                        .Should()
                        .Equal(10);

                    var customer = CustomerWithOrders("Alice", 10, 11);
                    customer.Orders[1].MarkRemoved();

                    new CustomerMapper()
                        .CreateDisplayEntity(customer)
                        .Orders.Select(order => order.OrderId.Value)
                        .Should()
                        .Equal(10);
                }
            ),
            DisplayRow(
                "display-removed-root-single-converted",
                "単独で渡した削除の印の根はそのまま変換する（Entity は Removed）",
                () =>
                {
                    var model = new OrderMapper().CreateEditModel(
                        ParentOrder(10, ParentCustomer(1, "Alice"))
                    );
                    model.MarkRemoved();

                    new OrderMapper().CreateDisplayEntity(model).IsRemoved.Should().BeTrue();
                }
            ),
            DisplayRow(
                "display-added-parents-shared-by-instance-only",
                "新しい行（Added）の親は、同じインスタンスなら 1 つの Entity、同じキーの別のインスタンスなら別の Entity",
                () =>
                {
                    var shared = NewCustomer(5, "New");
                    var other = NewCustomer(5, "Other");
                    var orders = new[]
                    {
                        NewOrderOf(20, shared),
                        NewOrderOf(21, shared),
                        NewOrderOf(22, other),
                    };

                    var entities = new OrderMapper().CreateDisplayEntities(orders);

                    entities[0].Customer.Should().NotBeNull().And.BeSameAs(entities[1].Customer);
                    entities[2].Customer.Should().NotBeNull().And.NotBeSameAs(entities[0].Customer);
                    entities[2].Customer.Name.Value.Should().Be("Other");
                }
            ),
            DisplayRow(
                "display-required-input-missing-throws",
                "必須の列に入力の無い EditModel の変換は、保存の変換と同じく InvalidOperationException",
                () =>
                {
                    var model = new OrderMapper().CreateEditModel();
                    model.BindingCustomerId = "1";

                    var convert = () => new OrderMapper().CreateDisplayEntity(model);

                    convert.Should().Throw<InvalidOperationException>();
                }
            ),
            DisplayRow(
                "display-does-not-replace-save-build",
                "保存の変換の後に表示用の変換をしても、保存の結果の受け入れは保存の変換の Entity を受け、表示用の Entity は断る",
                () =>
                {
                    var mapper = new OrderMapper();
                    var model = mapper.CreateEditModel(ParentOrder(10, ParentCustomer(1, "Alice")));
                    model.BindingMemo = "edited";
                    var saved = mapper.CreateEntity(model, includeRemoved: true);

                    var display = mapper.CreateDisplayEntity(model);

                    var acceptDisplay = () => mapper.AcceptSaved(model, display);
                    acceptDisplay.Should().Throw<InvalidOperationException>();
                    saved.MarkUnchanged();
                    mapper.AcceptSaved(model, saved);
                    model.HasChanges.Should().BeFalse();
                }
            ),
            DisplayRow(
                "display-self-reference-tree-children",
                "自己参照の木（節 → 子の節 → 孫の節）は子の方向に全段を組む（親を読んでいないので親参照は null）",
                () =>
                {
                    var root = Node(1, null, Node(2, 1, Node(3, 2)), Node(4, 1));
                    var model = new NodeMapper().CreateEditModel(root);

                    var entity = new NodeMapper().CreateDisplayEntity(model);

                    entity.Nodes.Select(node => node.NodeId.Value).Should().Equal(2, 4);
                    entity
                        .Nodes.First()
                        .Nodes.Should()
                        .ContainSingle()
                        .Which.NodeId.Value.Should()
                        .Be(3);
                    entity.Nodes.First().ParentNode.Should().BeNull();
                }
            ),
            .. SelfReferenceDisplayRows(),
        ];

    private static ScenarioRow<EditModelParentCase> DisplayRow(
        string id,
        string description,
        Action run
    ) => new(id, null, description, new(run)) { Tag = DisplayTag };

    /// <summary>明細 100・101（注文 10）と 102（注文 11）の EditModel。注文はどちらも顧客 1（Alice）を指す</summary>
    private static EditModelCollection<OrderLineEditModel> NestedLines()
    {
        var alice = ParentCustomer(1, "Alice");
        var order10 = ParentOrder(10, alice);
        var order11 = ParentOrder(11, alice);
        var line100 = ParentLine(100, order10);
        var line101 = ParentLine(101, order10);
        order10.OrderLines.Add(line100);
        order10.OrderLines.Add(line101);
        return new OrderLineMapper().CreateEditModels([line100, line101, ParentLine(102, order11)]);
    }

    /// <summary>顧客 1 と、その顧客を親参照に持つ注文の子（既定は注文 10 だけ）を読み込んだ EditModel</summary>
    private static CustomerEditModel CustomerWithOrders(string name, params int[] orderIds)
    {
        var customer = ParentCustomer(1, name);

        foreach (var orderId in orderIds.Length == 0 ? [10] : orderIds)
        {
            customer.Orders.Add(ParentOrder(orderId, customer));
        }

        return new CustomerMapper().CreateEditModel(customer);
    }

    /// <summary>顧客の EditModel を親参照に置いた注文 11 の EditModel（外部キーは顧客のキー）</summary>
    private static OrderEditModel OrderPointingAt(CustomerEditModel customer)
    {
        var order = new OrderMapper().CreateEditModel(ParentOrder(11, null));
        order.Customer = customer;
        return order;
    }

    private static CustomerEditModel NewCustomer(int id, string name)
    {
        var customer = new CustomerMapper().CreateEditModel();
        customer.BindingCustomerId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        customer.BindingName = name;
        return customer;
    }

    private static OrderEditModel NewOrderOf(int id, CustomerEditModel customer)
    {
        var order = new OrderMapper().CreateEditModel();
        order.BindingOrderId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        order.BindingCustomerId = customer.BindingCustomerId;
        order.BindingAmount = "1";
        order.Customer = customer;
        return order;
    }

    private static NodeEntity Node(int id, int? parentId, params NodeEntity[] children)
    {
        var node = new NodeEntity
        {
            NodeId = NodeIdValue.Create(id),
            ParentNodeId = parentId is { } parent ? NodeIdValue.Create(parent) : null,
            Label = LabelValue.Create("n" + id),
        };

        foreach (var child in children)
        {
            node.Nodes.Add(child);
        }

        node.MarkUnchanged();
        return node;
    }
}
