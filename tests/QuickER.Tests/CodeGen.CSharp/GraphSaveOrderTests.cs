using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AwesomeAssertions;
using QuickER.Runtime;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>
/// ランタイムパッケージの <see cref="GraphSaveOrder"/> が、削除を含む保存を「削除しない書き込み → 削除 → 後回しの行」の
/// 3 段に分け、削除する行の値を取る行だけを後回しにすることを検証するテストクラス
/// </summary>
/// <remarks>
/// 実装先ごとの書く順は実行時のテスト（実装先の一致の graph-* のシナリオ）が見る。ここでは規則そのもの
/// （段の始点の並び・どの値を削除する行の値として集めるか・どう突き合わせるか・どの行を飛ばすか）を、手書きのエンティティで
/// 直接確かめる。
/// </remarks>
public class GraphSaveOrderTests
{
    [Table("parents")]
    [UniqueConstraint("Name", Name = "UQ_parents_name")]
    private sealed class ParentEntity : EntityBaseCore
    {
        [Key]
        [Column("parent_id")]
        public int ParentId { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [NavigationReference("parents", "parent_id", "children", "parent_id", true, true, false)]
        public List<ChildEntity> Children { get; set; } = [];

        [NavigationReference(
            "parents",
            "parent_id",
            "code_children",
            "parent_id",
            true,
            true,
            false
        )]
        public List<CodeChildEntity> CodeChildren { get; set; } = [];

        [NavigationReference("parents", "parent_id", "parts", "parent_id", true, true, false)]
        public List<PartEntity> Parts { get; set; } = [];
    }

    [Table("children")]
    [UniqueConstraint("ParentId", "Code", Name = "UQ_children_parent_id_code")]
    private sealed class ChildEntity : EntityBaseCore
    {
        [Key]
        [Column("child_id")]
        public int ChildId { get; set; }

        [Column("parent_id")]
        public int ParentId { get; set; }

        [Column("code")]
        public string Code { get; set; } = string.Empty;
    }

    [Table("code_children")]
    [UniqueConstraint("Code", Name = "UQ_code_children_code")]
    private sealed class CodeChildEntity : EntityBaseCore
    {
        [Key]
        [Column("code_child_id")]
        public int CodeChildId { get; set; }

        [Column("parent_id")]
        public int ParentId { get; set; }

        [Column("code")]
        public string Code { get; set; } = string.Empty;
    }

    [Table("parts")]
    private sealed class PartEntity : EntityBaseCore
    {
        [Key]
        [Column("parent_id")]
        public int ParentId { get; set; }

        [Key]
        [Column("part_no")]
        public int PartNo { get; set; }

        [Column("label")]
        public string Label { get; set; } = string.Empty;
    }

    [Table("nodes")]
    [UniqueConstraint("Name", Name = "UQ_nodes_name")]
    private sealed class NodeEntity : EntityBaseCore
    {
        [Key]
        [Column("node_id")]
        public int NodeId { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [Column("above_id")]
        public int? AboveId { get; set; }

        [NavigationReference("nodes", "node_id", "nodes", "above_id", true, true, false)]
        public List<NodeEntity> Below { get; set; } = [];
    }

    private static NodeEntity Node(int id, string name, RowState state) =>
        new()
        {
            NodeId = id,
            Name = name,
            RowState = state,
        };

    private static ParentEntity Parent(int id, string? name, RowState state) =>
        new()
        {
            ParentId = id,
            Name = name,
            RowState = state,
        };

    private static ChildEntity Child(int id, int parentId, string code, RowState state) =>
        new()
        {
            ChildId = id,
            ParentId = parentId,
            Code = code,
            RowState = state,
        };

    private static CodeChildEntity CodeChild(int id, int parentId, string code, RowState state) =>
        new()
        {
            CodeChildId = id,
            ParentId = parentId,
            Code = code,
            RowState = state,
        };

    private static PartEntity Part(int parentId, int partNo, RowState state) =>
        new()
        {
            ParentId = parentId,
            PartNo = partNo,
            Label = $"{parentId}-{partNo}",
            RowState = state,
        };

    [Fact(
        DisplayName = "GraphSaveOrder: 行を削除しない保存は計画を作らない（グラフの順のまま保存する）"
    )]
    public void For_WithoutDeletion_ReturnsNull()
    {
        var roots = new[] { Parent(1, "A", RowState.Added), Parent(2, "B", RowState.Updated) };

        GraphSaveOrder
            .For(roots, cascadeSave: true, cascadeDelete: true, storedRows: [])
            .Should()
            .BeNull();
    }

    [Fact(
        DisplayName = "GraphSaveOrder: 削除を含む保存は、削除しない書き込み・削除・後回しの行の順に段の始点を並べる"
    )]
    public void For_OrdersStartingPointsInThreeStages()
    {
        var deleted = Parent(1, "A", RowState.Removed);
        var updated = Parent(2, "B", RowState.Updated);
        var added = Parent(3, "C", RowState.Added);
        var takesValue = Parent(4, "A", RowState.Added);

        var order = GraphSaveOrder.For(
            [deleted, takesValue, updated, added],
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;

        order.StartingPoints.Should().Equal(updated, added, deleted, takesValue);
        order.Deletions.Should().Equal(deleted);
        order.HeldBack.Should().Equal(takesValue);
    }

    [Fact(
        DisplayName = "GraphSaveOrder: 削除する行の主キー・一意な値を取る新しい行と、一意な値（主キーを除く）を取る更新する行を後回しにし、拾った順に並べる"
    )]
    public void For_HoldsBackOnlyRowsThatTakeDeletedValues()
    {
        var deleted = Parent(1, "Dan", RowState.Removed);
        var takesName = Parent(2, "Dan", RowState.Added);
        var takesKey = Parent(1, "Other", RowState.Added);
        var unrelated = Parent(3, "Eve", RowState.Added);
        var updatedTakesName = Parent(4, "Dan", RowState.Updated);
        var order = GraphSaveOrder.For(
            [deleted, takesName, unrelated, updatedTakesName, takesKey],
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;

        order
            .HeldBack.Should()
            .Equal(
                [takesName, updatedTakesName, takesKey],
                "値が重ならない行と、主キーが重なるだけの更新する行は並びどおり"
            );
        order.Defers(unrelated).Should().BeFalse();
        order
            .TakesDeletedValue(Parent(1, "Zed", RowState.Updated), ["ParentId", "Name"])
            .Should()
            .BeFalse(
                "更新する行の主キーは数えない（同じキーの更新する行を同じグラフに置くと、同じ行を 2 回書く形として整合の検査が断る）"
            );
    }

    [Fact(
        DisplayName = "GraphSaveOrder: 文字列は大文字小文字を区別せずに突き合わせ、null を含む値は何にも重ならない"
    )]
    public void For_MatchesTextIgnoringCase_AndNullMatchesNothing()
    {
        var upperCase = Parent(3, "DAN", RowState.Added);
        var withoutName = Parent(4, null, RowState.Added);

        var order = GraphSaveOrder.For(
            [
                Parent(1, "dan", RowState.Removed),
                Parent(2, null, RowState.Removed),
                upperCase,
                withoutName,
            ],
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;

        order.HeldBack.Should().Equal(upperCase);
        order.Defers(withoutName).Should().BeFalse();
    }

    [Fact(
        DisplayName = "GraphSaveOrder: 削除が連鎖するときは、削除する行の下の既存の行の値も集める（新しい行の値は集めない）"
    )]
    public void For_CollectsTheSubtreeOfADeletedRow_WhenDeletionCascades()
    {
        GraphSaveOrder Plan(
            bool cascadeDelete,
            out ChildEntity takesExisting,
            out ChildEntity takesNew
        )
        {
            var deleted = Parent(1, "A", RowState.Removed);
            deleted.Children.Add(Child(10, 1, "x", RowState.Unchanged));
            deleted.Children.Add(Child(11, 1, "y", RowState.Added));
            // 削除する親と同じキーの、変更の無い別のインスタンス（子の外部キーとナビゲーションをそろえる）
            var other = Parent(1, "A", RowState.Unchanged);
            takesExisting = Child(20, 1, "x", RowState.Added);
            takesNew = Child(21, 1, "y", RowState.Added);
            other.Children.Add(takesExisting);
            other.Children.Add(takesNew);

            return GraphSaveOrder.For(
                [deleted, other],
                cascadeSave: true,
                cascadeDelete,
                storedRows: []
            )!;
        }

        var cascading = Plan(cascadeDelete: true, out var existing, out var added);
        cascading
            .HeldBack.Should()
            .Equal([existing], "既存の子の値は削除で空き、新しい子は保存先に行を持たない");
        cascading.Defers(added).Should().BeFalse();

        var notCascading = Plan(cascadeDelete: false, out existing, out _);
        notCascading.HeldBack.Should().BeEmpty("子は削除されない");
        notCascading.Defers(existing).Should().BeFalse();
    }

    [Fact(DisplayName = "GraphSaveOrder: カスケードの子をたどらない保存は、子の削除の印を数えない")]
    public void For_WithoutCascadeSave_IgnoresRemovedChildren()
    {
        var root = Parent(1, "A", RowState.Unchanged);
        var removed = Child(10, 1, "x", RowState.Removed);
        root.Children.Add(removed);

        GraphSaveOrder
            .For([root], cascadeSave: false, cascadeDelete: true, storedRows: [])
            .Should()
            .BeNull();

        var order = GraphSaveOrder.For(
            [root],
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;
        order.StartingPoints.Should().Equal(root, removed);
        order.Defers(removed).Should().BeTrue("子の削除は 2 段目の始点になる");
    }

    [Fact(DisplayName = "GraphSaveOrder: 型の違う行どうしは、主キーの値が同じでも重ならない")]
    public void For_DoesNotMatchAcrossEntityTypes()
    {
        var root = Parent(2, "B", RowState.Unchanged);
        var child = Child(1, 2, "z", RowState.Added);
        root.Children.Add(child);

        var order = GraphSaveOrder.For(
            [Parent(1, "A", RowState.Removed), root],
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;

        order.HeldBack.Should().BeEmpty();
        order.Defers(child).Should().BeFalse();
    }

    [Fact(
        DisplayName = "GraphSaveOrder: 後回しの行の下の削除は 2 段目へ回し、後回しの行の下の行は個別には後回しにしない"
    )]
    public void For_DeletionsBelowAHeldBackRowGoToTheSecondStage()
    {
        var deleted = Parent(1, "Dan", RowState.Removed);
        var heldBack = Parent(2, "Dan", RowState.Updated);
        var removedChild = Child(10, 2, "a", RowState.Removed);
        var addedChild = Child(11, 2, "a", RowState.Added);
        heldBack.Children.Add(removedChild);
        heldBack.Children.Add(addedChild);

        var order = GraphSaveOrder.For(
            [deleted, heldBack],
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;

        order.StartingPoints.Should().Equal(deleted, removedChild, heldBack);
        order.Defers(heldBack).Should().BeTrue();
        order.Defers(removedChild).Should().BeTrue("削除は 2 段目で済ませ、3 段目の歩きでは飛ばす");
        order
            .Defers(addedChild)
            .Should()
            .BeFalse("後回しの行の下の行は、後回しの行と一緒に 3 段目で書く");
    }

    /// <summary>
    /// 書く順の判定の行（一意制約の形 × 新しい行の外部キー × 親・分岐の軸の台帳の項目 m6api-a1-hold-back-unfilled-fk が照らす行）：行 Id・一意制約の形（with-fk＝親の外部キーと code の組・
    /// without-fk＝code だけ）・外部キー（unset＝未設定で親の値で埋める・set＝設定済み）・親（existing＝変更の無い既存の親・
    /// new＝新しい親）・後回しにするか
    /// </summary>
    public static TheoryData<string, string, string, string, bool> HoldBackRows =>
        new()
        {
            {
                "hold-back-unfilled-fk-with-fk-unset-existing",
                "with-fk",
                "unset",
                "existing",
                true
            },
            { "hold-back-unfilled-fk-with-fk-set-existing", "with-fk", "set", "existing", true },
            { "hold-back-unfilled-fk-with-fk-unset-new", "with-fk", "unset", "new", false },
            { "hold-back-unfilled-fk-with-fk-set-new", "with-fk", "set", "new", false },
            {
                "hold-back-unfilled-fk-without-fk-unset-existing",
                "without-fk",
                "unset",
                "existing",
                true
            },
            {
                "hold-back-unfilled-fk-without-fk-set-existing",
                "without-fk",
                "set",
                "existing",
                true
            },
            { "hold-back-unfilled-fk-without-fk-unset-new", "without-fk", "unset", "new", true },
            { "hold-back-unfilled-fk-without-fk-set-new", "without-fk", "set", "new", true },
        };

    /// <summary>
    /// 新しい子が、同じ保存の削除する子（親 1 の code "x"）の一意な値を取るときだけ後回しにし、未設定の外部キーは
    /// 書く前に埋める親の値で読む
    /// </summary>
    /// <remarks>
    /// <para>
    /// 削除する子は変更の無い親 1 の下にある。existing は新しい子を同じ親 1 の下に、new は新しい親 3 の下に置く。外部キーを含む
    /// 一意制約（with-fk）では、親 1 の下の新しい子だけが値 (1, "x") を取る（未設定の外部キーを 0 のまま読むと取らないとみなし、
    /// 削除より先に挿入して一意制約に断られる）。code だけの一意制約（without-fk）は親に依らず値 "x" を取る（対照）。
    /// </para>
    /// <para>
    /// 親のキーを親の Before フックが決める形は、計画の時点で値が分からないので数えない（docs の制限）。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "GraphSaveOrder: 書く順の判定の行（一意制約の形 × 外部キー × 親）")]
    [MemberData(nameof(HoldBackRows))]
    public void HoldBack_ReadsUnsetForeignKeyFromParent(
        string id,
        string shape,
        string foreignKey,
        string parent,
        bool heldBack
    )
    {
        var holder = Parent(1, "A", RowState.Unchanged);
        var parentId = parent == "existing" ? 1 : 3;
        var setKey = foreignKey == "set" ? parentId : 0;
        EntityBaseCore added;
        List<EntityBaseCore> roots = [holder];
        var newParent = Parent(3, "C", RowState.Added);

        if (parent == "new")
        {
            roots.Add(newParent);
        }

        var target = parent == "existing" ? holder : newParent;

        if (shape == "with-fk")
        {
            holder.Children.Add(Child(10, 1, "x", RowState.Removed));
            var child = Child(20, setKey, "x", RowState.Added);
            target.Children.Add(child);
            added = child;
        }
        else
        {
            holder.CodeChildren.Add(CodeChild(10, 1, "x", RowState.Removed));
            var child = CodeChild(20, setKey, "x", RowState.Added);
            target.CodeChildren.Add(child);
            added = child;
        }

        var order = GraphSaveOrder.For(
            roots,
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;

        order.Defers(added).Should().Be(heldBack, id);
        order.HeldBack.Contains(added).Should().Be(heldBack, id);
    }

    /// <summary>
    /// 主キーの形の行（書く順・分岐の軸の台帳の項目 m6api-a1-composite-key-shape が照らす行）：行 Id・形（single＝1 列の主キーの同じキー・composite-first-only＝複合の主キーの最初の列だけ同じ・
    /// composite-all-same＝複合の主キーの全部の列が同じ）・新しい行を後回しにするか
    /// </summary>
    public static TheoryData<string, string, bool> CompositeKeyHoldBackRows =>
        new()
        {
            { "composite-key-hold-back-single", "single", true },
            { "composite-key-hold-back-composite-first-only", "composite-first-only", false },
            { "composite-key-hold-back-composite-all-same", "composite-all-same", true },
        };

    /// <summary>
    /// 削除する行の主キーを取る新しい行だけを後回しにし、複合の主キーは全部の列の組で比べる（最初の列だけ同じ行は取らない）
    /// </summary>
    [Theory(DisplayName = "GraphSaveOrder: 主キーの形の行（主キーは全部の列の組で比べる）")]
    [MemberData(nameof(CompositeKeyHoldBackRows))]
    public void HoldBack_ComparesTheWholeKey(string id, string shape, bool heldBack)
    {
        var holder = Parent(10, "A", RowState.Unchanged);
        EntityBaseCore added;

        if (shape == "single")
        {
            holder.Children.Add(Child(10, 10, "x", RowState.Removed));
            var child = Child(10, 10, "y", RowState.Added);
            holder.Children.Add(child);
            added = child;
        }
        else
        {
            holder.Parts.Add(Part(10, 1, RowState.Removed));
            var part = Part(10, shape == "composite-all-same" ? 1 : 2, RowState.Added);
            holder.Parts.Add(part);
            added = part;
        }

        var order = GraphSaveOrder.For(
            [holder],
            cascadeSave: true,
            cascadeDelete: true,
            storedRows: []
        )!;

        order.Defers(added).Should().Be(heldBack, id);
    }

    /// <summary>
    /// 主キーの形の行（整合の検査）：行 Id・形（single-same＝1 列の主キーの同じキー・single-other＝1 列の別のキー・
    /// composite-first-only・composite-all-same）・断るときの文のキー（断らなければ null）
    /// </summary>
    public static TheoryData<string, string, string?> CompositeKeyConsistencyRows =>
        new()
        {
            { "composite-key-same-rows-single-same", "single-same", "10" },
            { "composite-key-same-rows-single-other", "single-other", null },
            { "composite-key-same-rows-composite-first-only", "composite-first-only", null },
            { "composite-key-same-rows-composite-all-same", "composite-all-same", "(10, 1)" },
        };

    /// <summary>
    /// 2 つのインスタンスを両方更新するグラフは、全部の主キーの列が同じ（同じ行）ときだけ断り、文にキーの組を書く
    /// </summary>
    [Theory(
        DisplayName = "GraphConsistency: 主キーの形の行（同じ行かは全部の主キーの列の組で決める）"
    )]
    [MemberData(nameof(CompositeKeyConsistencyRows))]
    public void SameRows_CompareTheWholeKey(string id, string shape, string? refusedKey)
    {
        EntityBaseCore[] roots = shape switch
        {
            "single-same" =>
            [
                Child(10, 1, "x", RowState.Updated),
                Child(10, 1, "y", RowState.Updated),
            ],
            "single-other" =>
            [
                Child(10, 1, "x", RowState.Updated),
                Child(11, 1, "y", RowState.Updated),
            ],
            "composite-first-only" =>
            [
                Part(10, 1, RowState.Updated),
                Part(10, 2, RowState.Updated),
            ],
            _ => [Part(10, 1, RowState.Updated), Part(10, 1, RowState.Updated)],
        };

        var check = () => GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true);

        if (refusedKey is null)
        {
            check.Should().NotThrow(id);
        }
        else
        {
            check
                .Should()
                .Throw<InvalidOperationException>(id)
                .WithMessage($"*with key {refusedKey} is reached through 2 instances*");
        }
    }

    /// <summary>
    /// 手放す値の行（同じ保存の更新する行が手放す一意な値を取る新しい行・更新する行の書く順）：行 Id・始点の並び（計画を作らない
    /// ときは null）・ほかの歩きへ回す行（ラベルをカンマで区切る）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 形は、取る行と手放す行の並び（根どうし・同じ親の子どうし・取る行が手放す行の祖先）× 連鎖の長さ（2・3 行）× 並びの向き
    /// （手放す行が先・取る行が先・混ざる）× 取る行（更新する行・新しい行）と、並べ替えない形（入れ替え・回転・新しい行が自分の
    /// 下の行の値を取る・保存先に行が無い・大文字小文字だけ違う値）と、大文字小文字だけ違う値を取る行と、削除を含む保存（1 段目と 3 段目）。
    /// </para>
    /// <para>
    /// 保存先の値は行ごとに手で書き、<see cref="GraphSaveOrder.StoredRowsToRead"/> が並べた行にだけ渡す（実装先の読み方は
    /// 実装先の一致のシナリオ graph-updated-rows-take-unique-values-* が見る）。
    /// </para>
    /// </remarks>
    public static TheoryData<string, string?, string> ReleaseOrderRows =>
        new()
        {
            { "release-roots-releaser-first-keeps-order", null, "" },
            { "release-roots-taker-first", "r,t", "" },
            { "release-chain-of-three-reversed", "r1,t2,t3", "" },
            { "release-chain-of-three-mixed", "r1,t2,t3", "" },
            { "release-siblings-taker-first", "root,c1", "c1" },
            { "release-root-takes-from-child", "n2,n1", "n2" },
            { "release-swap-keeps-order", null, "" },
            { "release-rotation-keeps-order", null, "" },
            { "release-new-row-taker-first", "r,t", "" },
            { "release-new-row-above-releaser-keeps-order", null, "" },
            { "release-gone-row-releases-nothing", null, "" },
            { "release-case-only-difference-releases-nothing", null, "" },
            { "release-taker-differs-only-in-case-taker-first", "r,t", "" },
            { "release-first-stage-before-deletions", "r,t,d", "d" },
            { "release-third-stage-below-held-back-row", "d,h,c1", "d,h,c1" },
        };

    /// <summary>
    /// 更新する行が手放す一意な値を取る更新する行は、手放す行の後に書く（取る行を部分木ごと後ろの歩きへ回し、取る行が祖先なら
    /// 手放す行へ下る子を前の歩きへ回す）。入れ替え・回転・新しい行・手放さない値の保存は並びを変えず、計画も作らない
    /// </summary>
    [Theory(DisplayName = "GraphSaveOrder: 手放す値の行（取る行を手放す行の後に書く）")]
    [MemberData(nameof(ReleaseOrderRows))]
    public void Releases_WriteTheTakingRowAfterTheGivingRow(
        string id,
        string? startingPoints,
        string deferred
    )
    {
        var rows = new Dictionary<string, EntityBaseCore>();
        var stored = new Dictionary<EntityBaseCore, object?[]?>(ReferenceEqualityComparer.Instance);

        T Row<T>(string label, T row, string? storedName)
            where T : EntityBaseCore
        {
            rows[label] = row;

            if (storedName is not null)
            {
                stored[row] = [storedName];
            }

            return row;
        }

        ParentEntity Updated(string label, int key, string name, string? storedName) =>
            Row(label, Parent(key, name, RowState.Updated), storedName);

        EntityBaseCore[] roots = id switch
        {
            "release-roots-releaser-first-keeps-order" =>
            [
                Updated("r", 1, "n1", "free"),
                Updated("t", 2, "free", "t-old"),
            ],
            "release-roots-taker-first" =>
            [
                Updated("t", 2, "free", "t-old"),
                Updated("r", 1, "n1", "free"),
            ],
            "release-chain-of-three-reversed" =>
            [
                Updated("t3", 3, "b", "c"),
                Updated("t2", 2, "a", "b"),
                Updated("r1", 1, "n", "a"),
            ],
            "release-chain-of-three-mixed" =>
            [
                Updated("t2", 2, "a", "b"),
                Updated("r1", 1, "n", "a"),
                Updated("t3", 3, "b", "c"),
            ],
            "release-siblings-taker-first" => [Siblings()],
            "release-root-takes-from-child" => [Ancestor()],
            "release-new-row-above-releaser-keeps-order" => [Ancestor(RowState.Added)],
            "release-swap-keeps-order" => [Updated("a", 1, "y", "x"), Updated("b", 2, "x", "y")],
            "release-rotation-keeps-order" =>
            [
                Updated("a", 1, "z", "x"),
                Updated("b", 2, "x", "y"),
                Updated("c", 3, "y", "z"),
            ],
            "release-new-row-taker-first" =>
            [
                Row("t", Parent(2, "free", RowState.Added), null),
                Updated("r", 1, "n1", "free"),
            ],
            "release-gone-row-releases-nothing" =>
            [
                Updated("t", 2, "free", "t-old"),
                Row("r", Parent(1, "n1", RowState.Updated), null),
            ],
            "release-case-only-difference-releases-nothing" =>
            [
                Updated("t", 2, "free", "t-old"),
                Updated("r", 1, "FREE", "free"),
            ],
            "release-taker-differs-only-in-case-taker-first" =>
            [
                Updated("t", 2, "FREE", "t-old"),
                Updated("r", 1, "n1", "free"),
            ],
            "release-first-stage-before-deletions" =>
            [
                Row("d", Parent(9, "gone", RowState.Removed), null),
                Updated("t", 2, "free", "t-old"),
                Updated("r", 1, "n1", "free"),
            ],
            "release-third-stage-below-held-back-row" => ThirdStage(),
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
        };

        var requests = GraphSaveOrder.StoredRowsToRead(roots, cascadeSave: true);

        foreach (var request in requests)
        {
            request.Values = stored.GetValueOrDefault(request.Row);
        }

        var order = GraphSaveOrder.For(roots, cascadeSave: true, cascadeDelete: true, requests);

        if (startingPoints is null)
        {
            order.Should().BeNull(id);
            return;
        }

        order.Should().NotBeNull(id);
        order!
            .StartingPoints.Should()
            .Equal(startingPoints.Split(',').Select(label => rows[label]), id);

        foreach (var (label, row) in rows)
        {
            order.Defers(row).Should().Be(deferred.Split(',').Contains(label), $"{id}: {label}");
        }

        ParentEntity Siblings()
        {
            var root = Row("root", Parent(1, "p", RowState.Unchanged), null);
            root.CodeChildren.Add(Row("c1", CodeChild(10, 1, "k", RowState.Updated), "j"));
            root.CodeChildren.Add(Row("c2", CodeChild(11, 1, "m", RowState.Updated), "k"));
            return root;
        }

        NodeEntity Ancestor(RowState upperState = RowState.Updated)
        {
            var upper = Row(
                "n1",
                Node(1, "k", upperState),
                upperState == RowState.Added ? null : "j"
            );
            var lower = Row("n2", Node(2, "m", RowState.Updated), "k");
            lower.AboveId = 1;
            upper.Below.Add(lower);
            return upper;
        }

        EntityBaseCore[] ThirdStage()
        {
            // h は削除する d の名前を取るので 3 段目へ回り、その下の子どうしで c1 が c2 の手放す値を取る
            var deletedRow = Row("d", Parent(9, "held", RowState.Removed), null);
            var heldBack = Row("h", Parent(2, "held", RowState.Updated), null);
            heldBack.Children.Add(Row("c1", Child(10, 2, "x", RowState.Updated), null));
            heldBack.Children.Add(Row("c2", Child(11, 2, "y", RowState.Updated), null));
            stored[rows["c1"]] = [2, "w"];
            stored[rows["c2"]] = [2, "x"];
            return [deletedRow, heldBack];
        }
    }

    /// <summary>
    /// 保存先の値を読む行は、一意な値（主キーを除く）を持つ型の更新する行で、その型の行を 2 行以上書く保存のときだけ（削除する行と
    /// その下の行・新しい行・変更の無い行・一意制約の無い型は読まない）
    /// </summary>
    [Fact(
        DisplayName = "GraphSaveOrder: 保存先の値を読む行は、同じ型の行を 2 行以上書く保存の更新する行だけ"
    )]
    public void StoredRowsToRead_ListsUpdatedRowsOfSharedTypesOnly()
    {
        var alone = Parent(1, "a", RowState.Updated);
        GraphSaveOrder
            .StoredRowsToRead([alone], cascadeSave: true)
            .Should()
            .BeEmpty("同じ型の行が 1 行だけ");

        var updated = Parent(2, "b", RowState.Updated);
        var added = Parent(3, "c", RowState.Added);
        var unchanged = Parent(4, "d", RowState.Unchanged);
        var removed = Parent(5, "e", RowState.Removed);
        removed.CodeChildren.Add(CodeChild(50, 5, "z", RowState.Updated));
        removed.CodeChildren.Add(CodeChild(51, 5, "y", RowState.Updated));
        unchanged.Parts.Add(Part(4, 1, RowState.Updated));
        unchanged.Parts.Add(Part(4, 2, RowState.Updated));

        var requests = GraphSaveOrder.StoredRowsToRead(
            [updated, added, unchanged, removed],
            cascadeSave: true
        );

        requests.Select(request => request.Row).Should().Equal(updated);
        requests[0].Properties.Select(property => property.Name).Should().Equal("Name");
        GraphSaveOrder
            .StoredRowsToRead([updated, Parent(6, "f", RowState.Updated)], cascadeSave: false)
            .Should()
            .HaveCount(2);
    }
}
