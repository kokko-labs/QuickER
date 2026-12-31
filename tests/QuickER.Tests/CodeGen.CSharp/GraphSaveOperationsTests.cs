using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>
/// ランタイムパッケージの <see cref="GraphSaveOperations"/> が書く行の一覧と、<see cref="WrittenRowValues"/> が見つける
/// 「書いた後に変わった列」を検証するテストクラス
/// </summary>
/// <remarks>
/// フックが行を書き換える保存の振る舞いは、実装先の一致の <c>hook-edit-*</c> のシナリオが見る。ここには、シナリオの図とグラフでは
/// 作れない形（同じ行が残す親と消す親の両方の下にある・同じ行の 2 つめのインスタンス・時差と配列の列）だけを置く。
/// 部品は保存の実装先ごとのパッケージが同じ文を持つので、インメモリの 1 本で見る。
/// </remarks>
public class GraphSaveOperationsTests
{
    [Table("nodes")]
    private sealed class NodeEntity : EntityBaseCore
    {
        [Key]
        [Column("node_id")]
        public int NodeId { get; set; }

        [Column("above_id")]
        public int? AboveId { get; set; }

        [Column("moment")]
        public DateTimeOffset Moment { get; set; }

        [Column("bytes")]
        public byte[] Bytes { get; set; } = [];

        [NavigationReference("nodes", "node_id", "nodes", "above_id", true, true, false)]
        public List<NodeEntity> Below { get; set; } = [];

        [NavigationReference("nodes", "node_id", "nodes", "above_id", false, false, true)]
        public NodeEntity? Above { get; set; }
    }

    /// <summary>名指しした操作の Before で、行に印を付けるフック（呼び出しを順に控える）</summary>
    private sealed class MarkingHook(string call, Action mark) : ISaveHookRegistry, ISaveHookInvoker
    {
        public List<string> Calls { get; } = [];

        public ISaveHookInvoker GetInvoker(Type entityType) => this;

        public Task<(SaveHookDecision Decision, Type? DecliningHook)> InvokeBeforeAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken
        )
        {
            var name = $"{operation}:{((NodeEntity)entity).NodeId}";
            Calls.Add(name);

            if (name == call)
            {
                mark();
            }

            return Task.FromResult<(SaveHookDecision, Type?)>((SaveHookDecision.Proceed, null));
        }

        public Task InvokeAfterAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    /// <summary>
    /// 歩き終えた行に、後の Before が更新の印を付けても書かない行：行 Id・2 つめの根の状態・2 つめの根が同じ行の別のインスタンスか
    /// （偽なら、同じインスタンスを下に持つ別の親）・印を付ける呼び出し・書く操作
    /// </summary>
    public static TheoryData<string, RowState, bool, string, string[]> EditedRows =>
        new()
        {
            // 残す親と消す親の両方の下にある行は、消す親と一緒に消す。消す行を更新には加えない
            {
                "operations-row-also-below-a-deleted-one",
                RowState.Removed,
                false,
                "Delete:2",
                ["Update:1", "Delete:3", "Delete:2"]
            },
            // 同じ行の変更の無いインスタンスは、ほかのインスタンスが書くので、印が付いても書かない
            {
                "operations-second-instance",
                RowState.Updated,
                true,
                "Update:1",
                ["Update:1", "Update:3"]
            },
        };

    [Theory(DisplayName = "GraphSaveOperations: 後から更新の印が付いても、もう 1 度は書かない行")]
    [MemberData(nameof(EditedRows))]
    public async Task Collect_DoesNotWriteARowTwice(
        string id,
        RowState other,
        bool sameRow,
        string call,
        string[] expected
    )
    {
        var shared = Node(3, RowState.Unchanged);
        shared.AboveId = 1;
        var holder = Node(1, RowState.Updated);
        holder.Below.Add(shared);
        var second = Node(sameRow ? 3 : 2, other);

        if (sameRow)
        {
            second.AboveId = 1;
        }
        else
        {
            second.Below.Add(shared);
        }

        NodeEntity[] roots = [holder, second];
        var hook = new MarkingHook(call, shared.MarkUpdated);
        var operations = await GraphSaveOperations.AskAsync(
            roots,
            cascadeSave: true,
            cascadeDelete: true,
            GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true),
            new SaveHookSession(hook, requireAllOperations: false),
            TestContext.Current.CancellationToken
        );
        operations.Arrange([]);

        shared.IsUpdated.Should().BeTrue(id);
        operations
            .Operations.Select(operation =>
                $"{operation.Operation}:{((NodeEntity)operation.Entity).NodeId}"
            )
            .Should()
            .Equal(expected, id);
        hook.Calls.Should().Equal(expected, id);
        operations
            .Operations.Where(operation => operation.Operation == SaveOperation.Update)
            .Should()
            .NotContain(operation => ReferenceEquals(operation.Entity, shared), id);
    }

    /// <summary>
    /// Before が、同じ行の変更の無いインスタンスに削除の印を付ける行：行 Id・ほかのインスタンスの状態・印を付けるインスタンスの置き場所
    /// （変更のある根の下か、変更の無い根か）・書く操作。行 Id が <c>-marked-too</c> で終わる行は、ほかのインスタンスにも印を付ける
    /// </summary>
    public static TheoryData<string, RowState[], bool[], string[]> ReplacedRows =>
        new()
        {
            // 手で消して足す置き換えと同じに扱う（消してから足す）
            {
                "replaced-below-a-changed-root",
                [RowState.Added],
                [true],
                ["Update:1", "Delete:3", "Insert:3"]
            },
            {
                "replaced-unchanged-root",
                [RowState.Added],
                [false],
                ["Update:1", "Delete:3", "Insert:3"]
            },
            // 消す行は 1 つなので、印が 2 つに付いても 1 度だけ消す
            {
                "replaced-two-marks",
                [RowState.Added],
                [true, false],
                ["Update:1", "Delete:3", "Insert:3"]
            },
            {
                "replaced-by-hand-already",
                [RowState.Removed, RowState.Added],
                [false],
                ["Update:1", "Delete:3", "Insert:3"]
            },
            // どのインスタンスも書かない行は、印の付いたインスタンスで消す（印が 2 つでも 1 度だけ）
            { "deleted-unchanged-row", [RowState.Unchanged], [false], ["Update:1", "Delete:3"] },
            {
                "deleted-unchanged-row-two-marks",
                [RowState.Unchanged],
                [false, false],
                ["Update:1", "Delete:3"]
            },
            // 印が全部のインスタンスに付いても、行を消すのは 1 度だけ
            {
                "deleted-unchanged-row-marked-too",
                [RowState.Unchanged],
                [false],
                ["Update:1", "Delete:3"]
            },
            {
                "deleted-updated-row-marked-too",
                [RowState.Updated],
                [false],
                ["Update:1", "Delete:3"]
            },
            // 更新する行は消せない（期待が空の行は、保存を断る）
            { "replaced-row-is-updated", [RowState.Updated], [false], [] },
        };

    [Theory(
        DisplayName = "GraphSaveOperations: 変更の無い 2 つめのインスタンスに付いた削除の印は、行を消すか、同じ行を足す保存なら置き換えになる"
    )]
    [MemberData(nameof(ReplacedRows))]
    public async Task Ask_ReplacesTheRowAHookRemoved(
        string id,
        RowState[] others,
        bool[] placesBelow,
        string[] expected
    )
    {
        var holder = Node(1, RowState.Updated);
        var marked = new List<NodeEntity>();
        List<NodeEntity> roots = [holder, .. others.Select(state => Node(3, state))];

        foreach (var isBelow in placesBelow)
        {
            var second = Node(3, RowState.Unchanged);
            marked.Add(second);

            if (isBelow)
            {
                second.AboveId = 1;
                holder.Below.Add(second);
            }
            else
            {
                roots.Add(second);
            }
        }

        if (id.EndsWith("-marked-too", StringComparison.Ordinal))
        {
            marked.AddRange(roots.Skip(1).Take(others.Length));
        }

        var hook = new MarkingHook("Update:1", () => marked.ForEach(row => row.MarkRemoved()));
        var ask = () =>
            GraphSaveOperations.AskAsync(
                roots,
                cascadeSave: true,
                cascadeDelete: true,
                GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true),
                new SaveHookSession(hook, requireAllOperations: false),
                TestContext.Current.CancellationToken
            );

        if (expected.Length == 0)
        {
            await ask.Should()
                .ThrowAsync<InvalidOperationException>(id)
                .WithMessage("*NodeEntity with key 3 *both Update and Delete*");
            return;
        }

        var operations = await ask();
        operations.Arrange([]);

        operations
            .Operations.Select(operation =>
                $"{operation.Operation}:{((NodeEntity)operation.Entity).NodeId}"
            )
            .Should()
            .Equal(expected, id);
        hook.Calls.Should().BeEquivalentTo(expected, id);
    }

    /// <summary>保存は、行の Before が終わった時の子を書く（後の Before がコレクションを変えても、聞き終えた行を落とさず、足した行を書かない）</summary>
    [Fact(
        DisplayName = "GraphSaveOperations: 後の Before が子のコレクションを変えても、書く行は変わらない"
    )]
    public async Task Ask_WritesTheChildrenOfTheMomentTheParentWasAsked()
    {
        var parent = Node(1, RowState.Updated);
        var added = Node(4, RowState.Added);
        parent.Below.Add(Node(2, RowState.Updated));
        parent.Below.Add(Node(3, RowState.Updated));
        parent.Below.ForEach(row => row.AboveId = 1);
        var hook = new MarkingHook(
            "Update:3",
            () =>
            {
                parent.Below.RemoveAt(0);
                parent.Below.Add(added);
            }
        );
        var operations = await GraphSaveOperations.AskAsync(
            [parent],
            cascadeSave: true,
            cascadeDelete: true,
            GraphConsistency.Check([parent], cascadeSave: true, cascadeDelete: true),
            new SaveHookSession(hook, requireAllOperations: false),
            TestContext.Current.CancellationToken
        );
        operations.Arrange([]);

        operations
            .Operations.Select(operation => ((NodeEntity)operation.Entity).NodeId)
            .Should()
            .Equal(1, 2, 3);
        added.IsAdded.Should().BeTrue();
    }

    /// <summary>書いた後に行を変える形の行：行 Id・変え方・見つける列</summary>
    public static TheoryData<string, string, string[]> WrittenRows =>
        new()
        {
            { "written-untouched", "none", [] },
            { "written-offset-only", "offset", [nameof(NodeEntity.Moment)] },
            { "written-array-edited-in-place", "in-place", [nameof(NodeEntity.Bytes)] },
            { "written-array-of-the-same-content", "same-content", [] },
        };

    [Theory(DisplayName = "WrittenRowValues: 書いた値から変わった列（時差だけの違い・配列の中身）")]
    [MemberData(nameof(WrittenRows))]
    public void ChangedRows_ListTheColumnsThatDiffer(string id, string change, string[] expected)
    {
        var node = Node(1, RowState.Updated);
        node.Moment = new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);
        node.Bytes = [1, 2];
        var written = new WrittenRowValues();
        written.KeepKey(node, [typeof(NodeEntity).GetProperty(nameof(NodeEntity.NodeId))!]);
        written.Keep(
            node,
            [
                typeof(NodeEntity).GetProperty(nameof(NodeEntity.Moment))!,
                typeof(NodeEntity).GetProperty(nameof(NodeEntity.Bytes))!,
            ]
        );

        Change(node, change);

        written
            .ChangedRows()
            .SelectMany(row => row.Columns)
            .Select(column => column.Name)
            .Should()
            .Equal(expected, id);
    }

    [Theory(DisplayName = "HasSameValues: 保存が書き直す列の違いがある行を、同じ値と答えない")]
    [MemberData(nameof(WrittenRows))]
    public void HasSameValues_SeesTheSameDifferences(string id, string change, string[] expected)
    {
        var (before, after) = (Node(1, RowState.Updated), Node(1, RowState.Updated));

        foreach (var node in new[] { before, after })
        {
            node.Moment = new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);
            node.Bytes = [1, 2];
        }

        Change(after, change);
        after.HasSameValues(before).Should().Be(expected.Length == 0, id);
    }

    /// <summary>行を、行の変え方（<see cref="WrittenRows"/>）のとおりに変える</summary>
    private static void Change(NodeEntity node, string change)
    {
        switch (change)
        {
            case "offset":
                node.Moment = node.Moment.ToOffset(TimeSpan.FromHours(9));
                break;
            case "in-place":
                node.Bytes[0] = 9;
                break;
            case "same-content":
                node.Bytes = [1, 2];
                break;
        }
    }

    private static NodeEntity Node(int id, RowState state) =>
        new() { NodeId = id, RowState = state };
}
