using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-parent の、親の親の補い：1 回の読み込みで同じ親が、親の親を持つ実体と持たない実体の両方で届いても、共有する EditModel は
/// 読んだ親の親を持つ
/// </summary>
/// <remarks>
/// 1 本のクエリの Include が 2 段以上だと、同じ親が経路ごとに別の実体で届き、親の親を持つのは片方だけになる。補うのは、まだ null の
/// 親参照だけで、共有する EditModel の列と子は最初に読んだ実体のまま。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static readonly RowTag ParentFillTag = RowTag.Ledger("editmodel-parent-fill");

    private static IEnumerable<ScenarioRow<EditModelParentCase>> ParentFillRows() =>
        [
            ParentFillRow(
                "parent-grandparent-any-order",
                "親の親を持つ実体が先でも後でも、どちらの行の親からも親の親が見える（3 段でも、途中の親まで読んであっても）",
                () =>
                {
                    foreach (var deepFirst in new[] { true, false })
                    {
                        var deep = ParentOrder(10, ParentCustomer(1, "Alice"));
                        var shallow = ParentOrder(10, null);
                        var models = new OrderLineMapper().CreateEditModels([
                            ParentLine(100, deepFirst ? deep : shallow),
                            ParentLine(101, deepFirst ? shallow : deep),
                        ]);

                        models[0].Order.Should().BeSameAs(models[1].Order);
                        (models[0].Order!.Customer?.Name?.Value).Should().Be("Alice");
                    }

                    // 4 行が同じ親 4 を指し、読んだ段数だけが違う
                    foreach (var order in new int[][] { [0, 1, 2, 3], [3, 2, 1, 0], [1, 3, 0, 2] })
                    {
                        var models = new NodeMapper().CreateEditModels(
                            order.Select((above, index) => NodeUnder(10 + index, 4, above))
                        );

                        foreach (var model in models)
                        {
                            Ancestors(model)
                                .Should()
                                .Be("4 3 2 1", $"読んだ段数の並び {string.Join(",", order)}");
                        }
                    }
                }
            ),
            ParentFillRow(
                "parent-grandparent-rings-end",
                "親どうしが互いを親に持つ形でも、補いは止まる",
                () =>
                {
                    var context = new EditModelLoadContext();
                    var mapper = new NodeMapper();
                    var shallow = Node(10, 1);
                    shallow.ParentNode = Node(1, 2);
                    var deep = Node(11, 1);
                    var (first, second) = (Node(1, 2), Node(2, 1));
                    (first.ParentNode, second.ParentNode) = (second, first);
                    deep.ParentNode = first;

                    var model = mapper.CreateEditModel(shallow, context);
                    mapper.CreateEditModel(deep, context);

                    (model.ParentNode!.ParentNode?.NodeId?.Value).Should().Be(2);
                    model.ParentNode.ParentNode!.ParentNode.Should().BeSameAs(model.ParentNode);
                }
            ),
            ParentFillRow(
                "parent-unkeyed-rings-end",
                "キーがまだ無い新しい親と子を両方向につないだ実体も、親どうしの輪も、読み込みは終わり、同じ実体は 1 つの EditModel になる",
                () =>
                {
                    var order = new OrderEntity { Amount = AmountValue.Create(1m) };
                    var line = new OrderLineEntity { Order = order };
                    order.OrderLines.Add(line);

                    var fromLine = new OrderLineMapper().CreateEditModel(line);
                    fromLine.Order!.OrderLines.Should().ContainSingle();
                    fromLine.Order.OrderLines[0].Order.Should().BeSameAs(fromLine.Order);
                    new OrderMapper().CreateEditModel(order).OrderLines.Should().ContainSingle();

                    var (first, second) = (
                        new NodeEntity { Label = LabelValue.Create("a") },
                        new NodeEntity { Label = LabelValue.Create("b") }
                    );
                    (first.ParentNode, second.ParentNode) = (second, first);

                    var node = new NodeMapper().CreateEditModel(first);
                    node.ParentNode!.Label!.Value.Should().Be("b");
                    node.ParentNode.ParentNode!.Label!.Value.Should().Be("a");
                    node.ParentNode.ParentNode.ParentNode.Should().BeSameAs(node.ParentNode);
                }
            ),
            ParentFillRow(
                "parent-unkeyed-shared-by-instance",
                "キーがまだ無い親は実体ごとに共有する：同じ実体を指す行は同じ親、違う実体を指す行は別の親を見る",
                () =>
                {
                    var shared = new OrderEntity { Amount = AmountValue.Create(1m) };
                    var other = new OrderEntity { Amount = AmountValue.Create(1m) };
                    var models = new OrderLineMapper().CreateEditModels([
                        new OrderLineEntity { Order = shared },
                        new OrderLineEntity { Order = shared },
                        new OrderLineEntity { Order = other },
                    ]);

                    models[0].Order.Should().BeSameAs(models[1].Order);
                    models[2].Order.Should().NotBeNull().And.NotBeSameAs(models[0].Order);
                }
            ),
            ParentFillRow(
                "parent-grandparent-filled-during-own-load",
                "共有する親を読んでいる途中（子の一覧の読み込みの中）で補った親の親は、その親の読み込みの残りが null で消さない。読み直した行の古い親参照は消える",
                () =>
                {
                    var mapper = new NodeMapper();
                    var start = Node(10, 4);
                    var sibling = Node(20, 4);
                    sibling.ParentNode = Node(4, 3);
                    sibling.ParentNode.ParentNode = Node(3, null);
                    start.ParentNode = Node(4, 3, sibling);

                    var model = mapper.CreateEditModel(start);
                    Ancestors(model).Should().Be("4 3");

                    mapper.ApplyToEditModel(Node(10, 4), model);
                    model.ParentNode.Should().BeNull("読み直した実体は親を持たない");
                }
            ),
            ParentFillRow(
                "parent-grandparent-foreign-key-changed",
                "共有する親の外部キーを変えた後は、前の親の親を補わない（外部キーの指す先と親参照が食い違わない）",
                () =>
                {
                    var context = new EditModelLoadContext();
                    var mapper = new OrderLineMapper();
                    var first = mapper.CreateEditModel(
                        ParentLine(100, ParentOrder(10, null)),
                        context
                    );
                    first.Order!.BindingCustomerId = "2";

                    mapper.CreateEditModel(
                        ParentLine(101, ParentOrder(10, ParentCustomer(1, "Alice"))),
                        context
                    );

                    first.Order.Customer.Should().BeNull();
                }
            ),
            ParentFillRow(
                "parent-grandparent-hook-once",
                "補いは読み込みではない：フック OnEditModelLoaded は同じ親に 1 回だけ・親は変更なしのまま・親参照の通知は 1 回・もう入っている親参照は替えない・同じ実体からは 1 回しか補わない",
                () =>
                {
                    var context = new EditModelLoadContext();
                    var mapper = new NodeMapper();
                    var notified = new List<string?>();
                    NodeEditModel? parent = null;

                    var loaded = NodeMapper.RecordLoaded(() =>
                    {
                        parent = mapper.CreateEditModel(NodeUnder(10, 4, 0), context).ParentNode!;
                        parent.PropertyChanged += (_, args) => notified.Add(args.PropertyName);
                        mapper.CreateEditModels(
                            [NodeUnder(11, 4, 1), NodeUnder(12, 4, 2)],
                            context
                        );
                    });

                    Ancestors(parent!).Should().Be("3 2");
                    loaded.Count(model => ReferenceEquals(model, parent)).Should().Be(1);
                    loaded.Should().OnlyHaveUniqueItems();
                    notified.Should().Equal(nameof(NodeEditModel.ParentNode));
                    parent!.HasGraphChanges().Should().BeFalse();

                    var chosen = mapper.CreateEditModel(Node(3, 2));
                    parent.ParentNode = chosen;
                    mapper.CreateEditModel(NodeUnder(13, 4, 3), context);

                    parent.ParentNode.Should().BeSameAs(chosen);

                    // 同じ実体を読み直しても、利用者が外した親参照は戻らない（最初に組んだ実体も、補った実体も）
                    var deep = NodeUnder(14, 5, 1);
                    var first = mapper.CreateEditModel(deep, context).ParentNode!;
                    first.ParentNode = null;
                    mapper.CreateEditModel(deep, context).ParentNode.Should().BeSameAs(first);
                    first.ParentNode.Should().BeNull();
                }
            ),
            ParentFillRow(
                "parent-children-stay-first",
                "補うのは親参照だけ：共有する親の列の値と子の一覧は、最初に読んだ実体のまま",
                () =>
                {
                    var shallow = Node(10, 4);
                    shallow.ParentNode = Node(4, 3);
                    var deep = Node(11, 4);
                    deep.ParentNode = Node(4, 3, Node(20, 4));
                    deep.ParentNode.Label = LabelValue.Create("later");
                    deep.ParentNode.ParentNode = Node(3, null);

                    var parent = new NodeMapper().CreateEditModels([shallow, deep])[0].ParentNode!;

                    parent.Label!.Value.Should().Be("n4");
                    parent.Nodes.Should().BeEmpty();
                    Ancestors(parent).Should().Be("3");
                }
            ),
        ];

    private static ScenarioRow<EditModelParentCase> ParentFillRow(
        string id,
        string description,
        Action run
    ) => new(id, null, description, new(run)) { Tag = ParentFillTag };

    /// <summary>親 <paramref name="parent"/> を持つ節（親の実体は新しく作り、その上は <paramref name="above"/> 段だけ読む。親の番号は 1 つずつ減る）</summary>
    private static NodeEntity NodeUnder(int id, int parent, int above)
    {
        var node = Node(id, parent);
        var current = node;

        for (var number = parent; number >= parent - above && number >= 1; number--)
        {
            current.ParentNode = Node(number, number == 1 ? null : number - 1);
            current = current.ParentNode;
        }

        return node;
    }

    /// <summary>親参照を辿った番号の並び（近い順）</summary>
    private static string Ancestors(NodeEditModel model)
    {
        var numbers = new List<int>();

        for (var row = model.ParentNode; row is not null && numbers.Count < 9; row = row.ParentNode)
        {
            numbers.Add(row.NodeId!.Value);
        }

        return string.Join(" ", numbers);
    }
}
