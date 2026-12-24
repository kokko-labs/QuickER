using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-ring：自己参照の表（<c>nodes</c>）で、行が自分の下に来る形（輪）。読み込みは、すでに上にある行を子として読まずに木で止まり、
/// EditModel の側は、行を自分の下へ入れる手を入れる時点で断る
/// </summary>
/// <remarks>
/// <para>
/// 輪の上の EditModel は、検証・変更の判定・保存の組み立て・受け入れのどの歩きも終わらない（プロセスごと落ちる）ので、輪は作らせない。
/// 1 対 1 の子・足した子（<c>RegisterExtraChildren</c>）・値オブジェクトなしの構成は <c>CodegenCaseTests</c> の行 <c>exec-edit-model-rings*</c> が見る。
/// </para>
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static readonly RowTag LoadRingTag = RowTag.Ledger("editmodel-load-ring");

    private static readonly RowTag RefuseRingTag = RowTag.Ledger("editmodel-refuse-ring");

    /// <summary>em-ring：輪の読み込みと、輪を作る手の断り</summary>
    internal static ScenarioTable<EditModelRingCase> Rings =>
        new(EngineIds.GeneratedRuntime, [.. LoadRingRows(), .. RefuseRingRows()]);

    private static IEnumerable<ScenarioRow<EditModelRingCase>> LoadRingRows() =>
        [
            LoadRingRow("load-ring-one", "自分を子に持つ行は、子の無い行として読む", 1),
            LoadRingRow("load-ring-two", "2 行の輪は、2 段の木で止まる", 2),
            LoadRingRow("load-ring-three", "3 行の輪は、3 段の木で止まる", 3),
            LoadRow(
                "load-ring-changed-inside",
                "輪の中だけを変更した実体を読むと、変更の印はその行に残る",
                () =>
                {
                    var rows = RingEntities(3);
                    rows[2].MarkUpdated();

                    var model = new NodeMapper().CreateEditModel(rows[0]);

                    Tree(model).Should().Be("1(2(3))");
                    model.IsUpdated.Should().BeFalse();
                    model.Nodes[0].Nodes[0].IsUpdated.Should().BeTrue();
                    model.HasGraphChanges().Should().BeTrue();
                }
            ),
            LoadRow(
                "load-shared-row-not-ring",
                "輪でない共有（2 つの一覧に入った同じ実体）は、どちらの下にも読む",
                () =>
                {
                    var shared = Node(9, 2);

                    var model = new NodeMapper().CreateEditModel(
                        Node(1, null, Node(2, 1, shared), Node(3, 1, shared))
                    );

                    Tree(model).Should().Be("1(2(9),3(9))");
                }
            ),
            LoadRow(
                "load-parent-returns-to-root",
                "子の親参照が根へ戻る形では、親参照の下の子の一覧から、今読んでいる行が消えない（親参照の下は、読んでいる行の下ではない）",
                () =>
                {
                    var root = Node(1, null, Node(2, 1), Node(3, 1));

                    foreach (var child in root.Nodes)
                    {
                        child.ParentNode = root;
                    }

                    var model = new NodeMapper().CreateEditModel(root);

                    Tree(model).Should().Be("1(2,3)");
                    Tree(model.Nodes[0].ParentNode!).Should().Be("1(2,3)");
                    model.Nodes[1].ParentNode.Should().BeSameAs(model.Nodes[0].ParentNode);

                    // 親参照を読み終えたら、元の道へ戻る（続く兄弟の下の輪も止まる）
                    var ring = Node(1, 3, Node(2, 1), Node(3, 1));
                    ring.Nodes.First().ParentNode = Node(1, 3);
                    ring.Nodes.Last().Nodes.Add(ring);

                    Tree(new NodeMapper().CreateEditModel(ring)).Should().Be("1(2,3)");
                }
            ),
            LoadRow(
                "load-ring-failed-load-leaves-no-trace",
                "途中で例外になった読み込みと同じ EditModelLoadContext で読み直しても、前に読みかけた行が抜けない",
                () =>
                {
                    var context = new EditModelLoadContext();
                    var middle = Node(2, 1, Node(3, 2));
                    var root = Node(1, null, middle);
                    middle.Nodes.Add(null!);
                    var failing = () => new NodeMapper().CreateEditModel(root, context);
                    failing.Should().Throw<Exception>();
                    middle.Nodes.Remove(null!);

                    Tree(new NodeMapper().CreateEditModel(root, context)).Should().Be("1(2(3))");
                }
            ),
            new(
                "load-ring-round-trip",
                null,
                "輪の行を読む → 変更なし → 両端を編集 → 保存 → 受け入れ → もう一度保存。外部キーは DB の値のまま変わらない",
                new(async () =>
                {
                    await using var provider = RingServices();
                    var repository = provider.GetRequiredService<INodeRepository>();
                    await StoreNodesAsync(repository, (1, 3), (2, 1), (3, 2));
                    var rows = await StoredNodesAsync(repository);
                    LinkRing(rows);
                    var mapper = new NodeMapper();

                    var model = mapper.CreateEditModel(rows[0]);
                    model.HasGraphChanges().Should().BeFalse("読んだだけでは変更にならない");
                    model.BindingLabel = "first";
                    model.Nodes[0].Nodes[0].BindingLabel = "last";
                    await SaveAndAcceptAsync(repository, model);

                    (await DescribeAsync(repository)).Should().Be("1<3:first 2<1:n2 3<2:last");
                    model.HasGraphChanges().Should().BeFalse();

                    model.Nodes[0].BindingLabel = "middle";
                    await SaveAndAcceptAsync(repository, model);

                    (await DescribeAsync(repository)).Should().Be("1<3:first 2<1:middle 3<2:last");
                })
            )
            {
                Tag = LoadRingTag,
            },
        ];

    private static IEnumerable<ScenarioRow<EditModelRingCase>> RefuseRingRows() =>
        [
            RefuseRow(
                "ring-refused-by-entry",
                "行を自分の下へ入れる手（Add・Insert・AddRange・InsertRange・インデクサ・一覧の差し替え）はどれも断り、木・親・状態・一覧のインスタンスは前のまま",
                () =>
                {
                    foreach (var depth in new[] { 1, 2 })
                    {
                        foreach (var (entry, put) in RingEntries)
                        {
                            var root = LoadedTree(
                                Node(1, null, Node(2, 1, Node(3, 2, Node(4, 3))))
                            );
                            var holder = depth == 1 ? root.Nodes[0] : root.Nodes[0].Nodes[0];
                            var list = holder.Nodes;
                            var because = $"入口 {entry}・深さ {depth}";

                            Refused(() => put(holder, root), because);

                            Tree(root).Should().Be("1(2(3(4)))", because);
                            holder.Nodes.Should().BeSameAs(list, because);
                            list.RemovedItems.Should().BeEmpty(because);
                            root.ParentModel.Should().BeNull(because);
                            // 差し替えの手は、断られる前に自分で作った一覧へ入れている
                            (root.ParentCollection is null)
                                .Should()
                                .Be(entry != "SetList", because);
                            list[0].ParentModel.Should().BeSameAs(holder, because);
                            root.HasGraphChanges().Should().BeFalse(because);
                        }
                    }
                }
            ),
            RefuseRow(
                "ring-refused-self",
                "どこにも入っていない行を、自分の一覧へ入れる手はどの入口も断る（子の無い行でも）",
                () =>
                {
                    foreach (var (entry, put) in RingEntries)
                    {
                        var row = LoadedTree(Node(1, null));

                        if (entry == "Indexer")
                        {
                            row.Nodes.Add(LoadedTree(Node(2, 1)));
                        }

                        var before = Tree(row);
                        Refused(() => put(row, row), $"入口 {entry}");
                        Tree(row).Should().Be(before, $"入口 {entry}");
                    }
                }
            ),
            RefuseRow(
                "ring-refused-through-shared-row",
                "2 つの一覧に入った行の下へは、どちらの一覧の持ち主も入れられない（ParentModel は後の持ち主だけを指すので、上へ辿る判定では見えない）",
                () =>
                {
                    var first = LoadedTree(Node(1, null));
                    var second = LoadedTree(Node(2, null));
                    var shared = LoadedTree(Node(9, 1));
                    first.Nodes.Add(shared);
                    second.Nodes.Add(shared);

                    Refused(() => shared.Nodes.Add(first), "先の持ち主");
                    Refused(() => shared.Nodes.Add(second), "後の持ち主");
                }
            ),
            RefuseRow(
                "ring-refused-made-during-a-range",
                "AddRange の途中の CollectionChanged の手が、残りの行の下へ持ち主を入れたら、その行を入れる番で断る",
                () =>
                {
                    var owner = LoadedTree(Node(1, null));
                    var first = LoadedTree(Node(2, 1));
                    var second = LoadedTree(Node(3, 1));
                    owner.Nodes.CollectionChanged += (_, _) =>
                    {
                        if (second.Nodes.Count == 0)
                        {
                            second.Nodes.Add(owner);
                        }
                    };

                    Refused(() => owner.Nodes.AddRange([first, second]), "範囲の途中");
                    Tree(owner).Should().Be("1(2)");
                }
            ),
            RefuseRow(
                "ring-refused-through-removed",
                "Remove で外した行（次の保存で削除する行）の下へも、元の持ち主を入れられない。外した行を持つ一覧への差し替えも同じ",
                () =>
                {
                    var root = LoadedTree(Node(1, null, Node(2, 1, Node(3, 2))));
                    var taken = root.Nodes[0];
                    root.Nodes.Remove(taken);

                    Refused(() => taken.Nodes.Add(root), "直に外した行の下");
                    Refused(() => taken.Nodes[0].Nodes.Add(root), "外した行の子の下");
                    root.Nodes.RemovedItems.Should().Equal(taken);
                    taken.IsRemoved.Should().BeTrue();

                    // 保存用に組み立てた後に外した新しい行も、保存が受け入れられるまでは外した行として残る
                    var upper = NewNode(1, "upper");
                    var lower = NewNode(2, "lower");
                    upper.Nodes.Add(lower);
                    new NodeMapper().CreateEntity(upper, includeRemoved: true);
                    upper.Nodes.Remove(lower);
                    Refused(() => lower.Nodes.Add(upper), "組み立ての後に外した新しい行の下");

                    var top = LoadedTree(Node(5, null, Node(6, 5)));
                    var list = new NodeMapper().CreateEditModels([Node(7, 6)]);
                    list.Add(top);
                    list.Remove(top);
                    var held = top.Nodes[0].Nodes;

                    Refused(() => top.Nodes[0].Nodes = list, "外した行を持つ一覧への差し替え");
                    top.Nodes[0].Nodes.Should().BeSameAs(held);
                    list[0].ParentModel.Should().BeNull("断った一覧の要素は引き取らない");

                    // 外した行だけを持つ（要素の無い）一覧を引き取った行も、外した行の上にある
                    var emptied = new NodeMapper().CreateEditModels([Node(8, null)]);
                    var gone = emptied[0];
                    emptied.Remove(gone);
                    var holder = LoadedTree(Node(9, null));
                    holder.Nodes = emptied;
                    Refused(() => gone.Nodes.Add(holder), "外した行だけを持つ一覧を引き取った行");
                }
            ),
            RefuseSaveRow(
                "ring-refused-then-put-back",
                "入れ替えを断られた後、外した行を元の一覧へ Add で戻すと変更なしになり、保存しても DB は変わらない",
                async (repository, root) =>
                {
                    var taken = SwapRefused(root);

                    root.Nodes.Add(taken);

                    Tree(root).Should().Be("1(2(3))");
                    taken.RowState.Should().Be(RowState.Unchanged);
                    root.HasGraphChanges().Should().BeFalse();
                    await SaveAndAcceptAsync(repository, root);
                    (await DescribeAsync(repository)).Should().Be("1<-:n1 2<1:n2 3<2:n3");
                }
            ),
            RefuseSaveRow(
                "ring-refused-then-saved",
                "入れ替えを断られた後、戻さずに保存すると、外した行は削除される（例外の文が知らせる削除待ち）",
                async (repository, root) =>
                {
                    var taken = SwapRefused(root);

                    root.HasGraphChanges().Should().BeTrue();
                    taken.IsRemoved.Should().BeTrue();
                    await SaveAndAcceptAsync(repository, root);

                    (await StoredNodesAsync(repository))
                        .Select(row => row.NodeId.Value)
                        .Should()
                        .Contain(1)
                        .And.NotContain(2);

                    // 削除を保存し終えた行はもう誰の下にも無いので、その下へ入れられる
                    taken.Nodes.Add(root);
                    root.ParentModel.Should().BeSameAs(taken);
                }
            ),
            new(
                "ring-move-by-foreign-key",
                null,
                "上下の入れ替えは、全部の行を 1 つの一覧で読み、外部キーを変えて保存する（docs と例外の文の書き方）",
                new(async () =>
                {
                    await using var provider = RingServices();
                    var repository = provider.GetRequiredService<INodeRepository>();
                    await StoreNodesAsync(repository, (1, null), (2, 1), (3, 2));
                    var mapper = new NodeMapper();
                    var models = mapper.CreateEditModels(await StoredNodesAsync(repository));

                    models[1].BindingParentNodeId = "";
                    models[0].BindingParentNodeId = "2";
                    var entities = mapper.CreateEntities(models, includeRemoved: true);
                    await repository.SaveAsync(
                        entities,
                        cancellationToken: TestContext.Current.CancellationToken
                    );
                    mapper.AcceptSaved(models, entities);

                    (await DescribeAsync(repository)).Should().Be("1<2:n1 2<-:n2 3<2:n3");
                    models.HasChanges.Should().BeFalse();
                })
            )
            {
                Tag = RefuseRingTag,
            },
            RefuseRow(
                "ring-new-row-swap-allowed",
                "輪にならない手は通る：保存していない新しい行の上下の入れ替え・外した行を兄弟の下へ移す手・上の行の兄弟を下へ入れる手",
                () =>
                {
                    var upper = NewNode(1, "upper");
                    var lower = NewNode(2, "lower");
                    upper.Nodes.Add(lower);
                    upper.Nodes.Remove(lower);

                    lower.Nodes.Add(upper);

                    Tree(lower).Should().Be("2(1)");
                    lower.Validate().Should().BeTrue();

                    var root = LoadedTree(Node(1, null, Node(2, 1), Node(3, 1, Node(4, 3))));
                    var moved = root.Nodes[0];
                    root.Nodes.Remove(moved);
                    root.Nodes[0].Nodes[0].Nodes.Add(moved);
                    root.Nodes[0].Nodes.Add(LoadedTree(Node(5, null, Node(6, 5))));

                    Tree(root).Should().Be("1(3(4(2),5(6)))");
                }
            ),
        ];

    /// <summary>行 <c>row</c> を <c>holder</c> の子の一覧へ入れる入口</summary>
    private static IReadOnlyList<(
        string Entry,
        Action<NodeEditModel, NodeEditModel> Put
    )> RingEntries =>
        [
            ("Add", (holder, row) => holder.Nodes.Add(row)),
            ("Insert", (holder, row) => holder.Nodes.Insert(0, row)),
            ("AddRange", (holder, row) => holder.Nodes.AddRange([NewNode(8, "new"), row])),
            ("InsertRange", (holder, row) => holder.Nodes.InsertRange(0, [NewNode(8, "new"), row])),
            ("Indexer", (holder, row) => holder.Nodes[0] = row),
            (
                "SetList",
                (holder, row) =>
                    holder.Nodes = new EditModelCollection<NodeEditModel>([NewNode(8, "new"), row])
            ),
        ];

    /// <summary>輪の読み込みの行：段の数ごとに、どの入口から読んでも木で止まり、値と外部キーはそのまま</summary>
    private static ScenarioRow<EditModelRingCase> LoadRingRow(
        string id,
        string description,
        int depth
    ) =>
        LoadRow(
            id,
            description
                + "（CreateEditModel・CreateEditModels・ApplyToEditModel・親参照の読み込み）",
            () =>
            {
                var expected = string.Concat(
                    Enumerable
                        .Range(1, depth)
                        .Select(number => number == 1 ? "1" : $"({number}")
                        .Append(new string(')', depth - 1))
                );
                var mapper = new NodeMapper();
                var applied = mapper.CreateEditModel(Node(9, null));
                mapper.ApplyToEditModel(RingEntities(depth)[0], applied);

                foreach (
                    var model in new[]
                    {
                        mapper.CreateEditModel(RingEntities(depth)[0]),
                        mapper.CreateEditModels([RingEntities(depth)[0]])[0],
                        applied,
                        mapper.LoadParentEditModel(
                            RingEntities(depth)[0],
                            nameof(NodeEntity.NodeId),
                            static row => row.NodeId,
                            new EditModelLoadContext()
                        )!,
                    }
                )
                {
                    Tree(model).Should().Be(expected);
                    model.ParentNodeId!.Value.Should().Be(depth, "外部キーは読んだ値のまま");
                    model.HasGraphChanges().Should().BeFalse();
                    model.Validate().Should().BeTrue();
                    Tree(mapper.CreateEditModel(mapper.CreateEntity(model, includeRemoved: true)))
                        .Should()
                        .Be(expected);
                }
            }
        );

    private static ScenarioRow<EditModelRingCase> LoadRow(
        string id,
        string description,
        Action run
    ) => new(id, null, description, Synchronous(run)) { Tag = LoadRingTag };

    private static ScenarioRow<EditModelRingCase> RefuseRow(
        string id,
        string description,
        Action run
    ) => new(id, null, description, Synchronous(run)) { Tag = RefuseRingTag };

    /// <summary>1 の下に 2、2 の下に 3 を持つ保存済みの行を根から読み、手と保存を行う行</summary>
    private static ScenarioRow<EditModelRingCase> RefuseSaveRow(
        string id,
        string description,
        Func<INodeRepository, NodeEditModel, Task> run
    ) =>
        new(
            id,
            null,
            description,
            new(async () =>
            {
                await using var provider = RingServices();
                var repository = provider.GetRequiredService<INodeRepository>();
                await StoreNodesAsync(repository, (1, null), (2, 1), (3, 2));
                var rows = await StoredNodesAsync(repository);
                rows[0].Nodes = [rows[1]];
                rows[1].Nodes = [rows[2]];

                await run(repository, new NodeMapper().CreateEditModel(rows[0]));
            })
        )
        {
            Tag = RefuseRingTag,
        };

    private static EditModelRingCase Synchronous(Action run) =>
        new(() =>
        {
            run();
            return Task.CompletedTask;
        });

    /// <summary>根の最初の子を外し、その下へ根を入れる手を断らせる（返すのは外した行）</summary>
    private static NodeEditModel SwapRefused(NodeEditModel root)
    {
        var taken = root.Nodes[0];
        root.Nodes.Remove(taken);
        Refused(() => taken.Nodes.Add(root), "入れ替え");

        return taken;
    }

    /// <summary>手が、輪になることと、外した行の削除待ち・移し方を書いた例外で断られることを確かめる</summary>
    private static void Refused(Action put, string because) =>
        put.Should()
            .Throw<InvalidOperationException>(because)
            .Which.Message.Should()
            .ContainAll(
                nameof(NodeEditModel),
                "below itself",
                "still waits to be deleted by the next save",
                "add it back where it was",
                "change their foreign keys"
            );

    private static NodeEditModel LoadedTree(NodeEntity root) =>
        new NodeMapper().CreateEditModel(root);

    /// <summary>1 → 2 → … → 1 の輪の実体（番号の順。外部キーも輪）</summary>
    private static List<NodeEntity> RingEntities(int depth)
    {
        var rows = Enumerable
            .Range(1, depth)
            .Select(number => Node(number, number == 1 ? depth : number - 1))
            .ToList();
        LinkRing(rows);

        return rows;
    }

    private static void LinkRing(IReadOnlyList<NodeEntity> rows)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            rows[index].Nodes = [rows[(index + 1) % rows.Count]];
        }
    }

    /// <summary>子の一覧の木の形（<c>1(2(3),4)</c>。輪が残っていても止まるように 9 段で打ち切る）</summary>
    private static string Tree(NodeEditModel model, int depth = 0)
    {
        if (depth == 9)
        {
            return "...";
        }

        var children = string.Join(",", model.Nodes.Select(child => Tree(child, depth + 1)));

        return children.Length == 0
            ? $"{model.BindingNodeId}"
            : $"{model.BindingNodeId}({children})";
    }

    private static ServiceProvider RingServices() =>
        new ServiceCollection()
            .AddGeneratedInMemoryRepositories(seedSampleData: false)
            .BuildServiceProvider();

    private static async Task StoreNodesAsync(
        INodeRepository repository,
        params (int Id, int? Parent)[] nodes
    )
    {
        foreach (var (id, parent) in nodes)
        {
            await repository.InsertAsync(Node(id, parent), TestContext.Current.CancellationToken);
        }
    }

    private static async Task<List<NodeEntity>> StoredNodesAsync(INodeRepository repository) =>
        [
            .. (await repository.GetAllAsync(TestContext.Current.CancellationToken)).OrderBy(row =>
                row.NodeId.Value
            ),
        ];

    private static async Task SaveAndAcceptAsync(INodeRepository repository, NodeEditModel model)
    {
        var mapper = new NodeMapper();
        var entity = mapper.CreateEntity(model, includeRemoved: true);
        await repository.SaveAsync(
            entity,
            cancellationToken: TestContext.Current.CancellationToken
        );
        mapper.AcceptSaved(model, entity);
    }

    /// <summary>保存先の行（<c>番号&lt;親の番号:名前</c>）</summary>
    private static async Task<string> DescribeAsync(INodeRepository repository) =>
        string.Join(
            " ",
            (await StoredNodesAsync(repository)).Select(row =>
                $"{row.NodeId.Value}<{row.ParentNodeId?.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"}:{row.Label.Value}"
            )
        );
}

/// <summary>em-ring の入力（行ごとの手順と表明）</summary>
/// <param name="Run">手順と表明</param>
internal sealed record EditModelRingCase(Func<Task> Run);
