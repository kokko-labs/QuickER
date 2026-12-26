using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Tests.TestSupport.Engines;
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
    }

    /// <summary>名指しした操作の Before で、名指しした行に更新の印を付けるフック（呼び出しを順に控える）</summary>
    private sealed class MarkingHook(string call, NodeEntity target)
        : ISaveHookRegistry,
            ISaveHookInvoker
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
                target.MarkUpdated();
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
        var hook = new MarkingHook(call, shared);
        var operations = await GraphSaveOperations.CollectAsync(
            roots,
            cascadeSave: true,
            cascadeDelete: true,
            GraphSaveOrder.For(roots, cascadeSave: true, cascadeDelete: true, []),
            GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true),
            new SaveHookSession(hook, _ => null!, requireAllOperations: false),
            TestContext.Current.CancellationToken
        );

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

    /// <summary>値の比べ方の行の既知の失敗</summary>
    private static readonly KnownCaseLedger SameValues = new(
        nameof(GraphSaveOperationsTests),
        [
            KnownCaseLedger.Case(
                "written-offset-only",
                "R2EN8",
                "round2-fixes",
                "written-offset-only"
            ),
        ]
    );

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
        SameValues.Run(id, () => after.HasSameValues(before).Should().Be(expected.Length == 0, id));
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
