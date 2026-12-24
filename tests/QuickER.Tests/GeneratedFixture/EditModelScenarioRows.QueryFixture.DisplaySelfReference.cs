using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>em-display の自己参照（表 <c>nodes</c> の親参照 <c>ParentNode</c>）：同じキーの行と親参照は、どちらに先に着いても行から組む</summary>
/// <remarks>
/// <para>
/// 自己参照の一覧では、行の親参照（別に読んだ写し）と、同じキーの行が 1 つの変換に並ぶ。軸は 4 つ：並び（子が先・親が先・3 段・
/// 輪・自分が親）× 行の置き場所（根の一覧・入れ子の子の一覧）× 一致させない行（外した行・新しい行・null）× 同じキーの行が 2 つ。
/// </para>
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>自己参照の表示用の変換の行の札</summary>
    private static readonly RowTag SelfReferenceDisplayTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "自己参照の表に親参照を生成し、表示用の変換で行を親参照の写しより先に採るようにした区切りの行"
    );

    private static IEnumerable<ScenarioRow<EditModelParentCase>> SelfReferenceDisplayRows() =>
        [
            SelfReferenceDisplayRow(
                "display-self-reference-list-order-independent",
                "3 段の一覧（孫 → 子 → 根）は、行の並びに依らず、親参照が同じ一覧の行の Entity（編集した値・親の親つき）になる",
                () =>
                {
                    foreach (
                        var order in new int[][] { [3, 2, 1], [1, 2, 3], [2, 3, 1], [3, 1, 2] }
                    )
                    {
                        var models = LoadNodes(order, (3, 2), (2, 1), (1, null));

                        foreach (var model in models)
                        {
                            model.BindingLabel = "edited" + model.BindingNodeId;
                        }

                        var entities = new NodeMapper()
                            .CreateDisplayEntities(models)
                            .ToDictionary(entity => entity.NodeId.Value);

                        entities[3].ParentNode.Should().BeSameAs(entities[2]);
                        entities[2].ParentNode.Should().BeSameAs(entities[1]);
                        entities[1].ParentNode.Should().BeNull();
                        entities[1].Label.Value.Should().Be("edited1");
                        entities[2].Label.Value.Should().Be("edited2");
                    }
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-row-in-nested-children",
                "親参照の相手が、後の根の子の一覧にある行（2 段下も）でも、その行の編集した値と子から組む",
                () =>
                {
                    var leaf = LoadNodes([5], (5, 3))[0];
                    var root = new NodeMapper().CreateEditModel(
                        Node(1, null, Node(2, 1, Node(3, 2, Node(4, 3))))
                    );
                    root.Nodes[0].Nodes[0].BindingLabel = "edited";

                    var entities = new NodeMapper().CreateDisplayEntities([leaf, root]);

                    var nested = entities[1].Nodes.Single().Nodes.Single();
                    entities[0].ParentNode.Should().BeSameAs(nested);
                    nested.Label.Value.Should().Be("edited");
                    nested.Nodes.Should().ContainSingle().Which.NodeId.Value.Should().Be(4);
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-single-root-knows-its-children",
                "単独の根の変換でも、根の親参照の相手が根の子の一覧にある行（輪）なら、その行から組む",
                () =>
                {
                    var root = LoadNodes([1], (1, 2))[0];
                    root.Nodes.Add(new NodeMapper().CreateEditModel(Node(2, 1)));
                    root.Nodes[0].BindingLabel = "edited";

                    var entity = new NodeMapper().CreateDisplayEntity(root);

                    entity.ParentNode.Should().BeSameAs(entity.Nodes.Single());
                    entity.ParentNode!.Label.Value.Should().Be("edited");
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-left-out-rows-do-not-give-parent",
                "一覧から外す行（削除の印・捨てた新しい行・null）は親参照の元にならず、親参照は読んだ写しから組む（入れ子の子の一覧の削除の印も）",
                () =>
                {
                    var models = LoadNodes([2, 1], (2, 1), (1, null));
                    models[1].BindingLabel = "edited";
                    models[1].MarkRemoved();
                    var discarded = NewNode(1, "discarded");
                    discarded.MarkRemoved();

                    var entity = new NodeMapper()
                        .CreateDisplayEntities([null!, discarded, .. models])
                        .Should()
                        .ContainSingle()
                        .Subject;

                    entity.ParentNode!.Label.Value.Should().Be("n1");

                    var child = LoadNodes([3], (3, 2))[0];
                    var root = new NodeMapper().CreateEditModel(Node(1, null, Node(2, 1)));
                    root.Nodes[0].BindingLabel = "edited";
                    root.Nodes[0].MarkRemoved();

                    new NodeMapper()
                        .CreateDisplayEntities([child, root])[0]
                        .ParentNode!.Label.Value.Should()
                        .Be("n2");
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-new-rows-not-found-by-key",
                "同じキーの新しい行（Added）と、キーの無い新しい行は、親参照の元にならない",
                () =>
                {
                    var child = LoadNodes([2], (2, 1))[0];
                    var same = NewNode(1, "new");

                    var entities = new NodeMapper().CreateDisplayEntities([child, same]);

                    entities[0].ParentNode!.Label.Value.Should().Be("n1");
                    entities[0].ParentNode.Should().NotBeSameAs(entities[1]);
                    entities[1].Label.Value.Should().Be("new");
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-first-row-of-same-key-wins",
                "同じキーの行が 2 つあれば、先の行の値で 1 つの Entity になる（親参照が先に着いても同じ）",
                () =>
                {
                    var models = LoadNodes([2, 1], (2, 1), (1, null));
                    var second = LoadNodes([1], (1, null))[0];
                    models[1].BindingLabel = "first";
                    second.BindingLabel = "second";

                    var entities = new NodeMapper().CreateDisplayEntities([.. models, second]);

                    entities[0].ParentNode.Should().BeSameAs(entities[1]).And.BeSameAs(entities[2]);
                    entities[1].Label.Value.Should().Be("first");
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-cycles-end",
                "輪（1 → 2 → 1）と自分が親の行は、親参照が同じ一覧の行の Entity を指して止まる",
                () =>
                {
                    var entities = new NodeMapper().CreateDisplayEntities(
                        LoadNodes([1, 2, 3], (1, 2), (2, 1), (3, 3))
                    );

                    entities[0].ParentNode.Should().BeSameAs(entities[1]);
                    entities[1].ParentNode.Should().BeSameAs(entities[0]);
                    entities[2].ParentNode.Should().BeSameAs(entities[2]);
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-foreign-key-edited",
                "外部キーを一覧の別の行へ編集した行の親参照は null（編集した先の行へは付け替えない）",
                () =>
                {
                    var models = LoadNodes([3, 2, 1], (3, 2), (2, 1), (1, null));
                    models[0].BindingParentNodeId = "1";

                    new NodeMapper().CreateDisplayEntities(models)[0].ParentNode.Should().BeNull();
                }
            ),
            SelfReferenceDisplayRow(
                "display-self-reference-enumerated-and-hooked-once",
                "渡した列挙は 1 回だけ回り、フック OnDisplayEntityApplied は組んだ Entity ごとに 1 回、行の EditModel で呼ばれる",
                () =>
                {
                    var models = LoadNodes([3, 2, 1], (3, 2), (2, 1), (1, null));
                    var enumerations = 0;

                    IEnumerable<NodeEditModel> Rows()
                    {
                        enumerations++;

                        foreach (var model in models)
                        {
                            yield return model;
                        }
                    }

                    var applied = NodeMapper.RecordDisplayApplied(() =>
                        new NodeMapper().CreateDisplayEntities(Rows())
                    );

                    enumerations.Should().Be(1);
                    applied
                        .Select(call => call.Entity)
                        .Should()
                        .OnlyHaveUniqueItems()
                        .And.HaveCount(3);
                    applied
                        .Select(call => call.EditModel)
                        .ToHashSet<NodeEditModel>(ReferenceEqualityComparer.Instance)
                        .SetEquals(models)
                        .Should()
                        .BeTrue("フックは親参照の写しでなく行の EditModel を受け取る");
                }
            ),
        ];

    private static ScenarioRow<EditModelParentCase> SelfReferenceDisplayRow(
        string id,
        string description,
        Action run
    ) => new(id, null, description, new(run)) { Tag = SelfReferenceDisplayTag };

    /// <summary>節の一覧を親参照（1 段。行とは別に読んだ写しで、その親参照は読まない）つきで読み込む</summary>
    /// <param name="order">一覧の並び（節の番号）</param>
    /// <param name="nodes">節の番号と親の番号</param>
    private static List<NodeEditModel> LoadNodes(int[] order, params (int Id, int? Parent)[] nodes)
    {
        var parents = nodes.ToDictionary(node => node.Id, node => node.Parent);

        return
        [
            .. new NodeMapper().CreateEditModels(
                order.Select(id =>
                {
                    var node = Node(id, parents[id]);

                    if (parents[id] is { } parent)
                    {
                        node.ParentNode = Node(parent, parents.GetValueOrDefault(parent));
                    }

                    return node;
                })
            ),
        ];
    }

    private static NodeEditModel NewNode(int id, string label)
    {
        var node = new NodeMapper().CreateEditModel();
        node.BindingNodeId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        node.BindingLabel = label;
        return node;
    }
}

/// <summary>表示用の変換と読み込みのフックの呼び出しを記録する NodeMapper の手書き部分</summary>
public sealed partial class NodeMapper
{
    /// <summary>記録中の呼び出し（変換は親と子の Mapper を別に作るので、インスタンスでなくスレッドに置く）</summary>
    [ThreadStatic]
    private static List<(NodeEditModel EditModel, NodeEntity Entity)>? _displayApplied;

    /// <summary>変換の間に呼ばれた <c>OnDisplayEntityApplied</c> の引数を、呼ばれた順に返す</summary>
    internal static IReadOnlyList<(
        NodeEditModel EditModel,
        NodeEntity Entity
    )> RecordDisplayApplied(Action convert)
    {
        var calls = new List<(NodeEditModel EditModel, NodeEntity Entity)>();
        _displayApplied = calls;

        try
        {
            convert();
        }
        finally
        {
            _displayApplied = null;
        }

        return calls;
    }

    partial void OnDisplayEntityApplied(NodeEditModel editModel, NodeEntity entity) =>
        _displayApplied?.Add((editModel, entity));

    /// <summary>記録中の読み込みの呼び出し（置き場所の理由は <see cref="_displayApplied"/> と同じ）</summary>
    [ThreadStatic]
    private static List<NodeEditModel>? _loaded;

    /// <summary>読み込みの間に呼ばれた <c>OnEditModelLoaded</c> の EditModel を、呼ばれた順に返す</summary>
    internal static IReadOnlyList<NodeEditModel> RecordLoaded(Action load)
    {
        var calls = new List<NodeEditModel>();
        _loaded = calls;

        try
        {
            load();
        }
        finally
        {
            _loaded = null;
        }

        return calls;
    }

    partial void OnEditModelLoaded(NodeEntity entity, NodeEditModel editModel) =>
        _loaded?.Add(editModel);
}
