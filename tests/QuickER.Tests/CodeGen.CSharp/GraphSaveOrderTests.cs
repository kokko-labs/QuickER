using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using AwesomeAssertions;
using QuickER.Runtime;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>
/// ランタイムパッケージの <see cref="GraphSavePlan"/> が、値を作る行・手放す行・消す行の前後だけを決め、ほかは素の並び
/// （新しい行と更新をグラフの順に、続けて削除を子から）のまま残すことを検証するテストクラス
/// </summary>
/// <remarks>
/// 実装先ごとの書く順は実行時のテスト（実装先の一致の graph-* のシナリオ）が、通る順を見つけるかは書く順の網
/// （<see cref="GraphSaveOrderGridTests"/>）が見る。ここでは規則そのもの（どの値を消す行の値として数えるか・どう突き合わせるか・
/// 並びをどれだけ動かすか）を、手書きのエンティティで直接確かめる。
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

        [NavigationReference("parents", "parent_id", "children", "parent_id", false, false, true)]
        public ParentEntity? Parent { get; set; }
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

        [NavigationReference(
            "parents",
            "parent_id",
            "code_children",
            "parent_id",
            false,
            false,
            true
        )]
        public ParentEntity? Parent { get; set; }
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

        [NavigationReference("parents", "parent_id", "parts", "parent_id", false, false, true)]
        public ParentEntity? Parent { get; set; }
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

        [Column("link_id")]
        public int? LinkId { get; set; }

        [NavigationReference("nodes", "node_id", "nodes", "above_id", true, true, false)]
        public List<NodeEntity> Below { get; set; } = [];

        [NavigationReference("nodes", "node_id", "nodes", "above_id", false, false, true)]
        public NodeEntity? Above { get; set; }

        [NavigationReference("nodes", "node_id", "nodes", "link_id", false, false, true)]
        public NodeEntity? Link { get; set; }
    }

    /// <summary>主キーが外部キーを兼ねる 1 対 1 の子（段が 2 つ）を持つ表</summary>
    [Table("owners")]
    [UniqueConstraint("Name", Name = "UQ_owners_name")]
    private sealed class OwnerEntity : EntityBaseCore
    {
        [Key]
        [Column("owner_id")]
        public int OwnerId { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [NavigationReference("owners", "owner_id", "details", "detail_id", false, true, false)]
        public DetailEntity? Detail { get; set; }

        [NavigationReference("owners", "owner_id", "notes", "owner_id", true, true, false)]
        public List<NoteEntity> Notes { get; set; } = [];
    }

    [Table("details")]
    private sealed class DetailEntity : EntityBaseCore
    {
        [Key]
        [Column("detail_id")]
        public int DetailId { get; set; }

        [NavigationReference("details", "detail_id", "extras", "extra_id", false, true, false)]
        public ExtraEntity? Extra { get; set; }

        [NavigationReference("owners", "owner_id", "details", "detail_id", false, false, true)]
        public OwnerEntity? Owner { get; set; }
    }

    [Table("extras")]
    private sealed class ExtraEntity : EntityBaseCore
    {
        [Key]
        [Column("extra_id")]
        public int ExtraId { get; set; }

        [NavigationReference("details", "detail_id", "extras", "extra_id", false, false, true)]
        public DetailEntity? Detail { get; set; }
    }

    [Table("notes")]
    [UniqueConstraint("DetailId", Name = "UQ_notes_detail_id")]
    [UniqueConstraint("ExtraId", Name = "UQ_notes_extra_id")]
    private sealed class NoteEntity : EntityBaseCore
    {
        [Key]
        [Column("note_id")]
        public int NoteId { get; set; }

        [Column("owner_id")]
        public int OwnerId { get; set; }

        [Column("detail_id")]
        public int? DetailId { get; set; }

        [Column("extra_id")]
        public int? ExtraId { get; set; }

        [NavigationReference("details", "detail_id", "notes", "detail_id", false, false, true)]
        public DetailEntity? Detail { get; set; }

        [NavigationReference("extras", "extra_id", "notes", "extra_id", false, false, true)]
        public ExtraEntity? Extra { get; set; }

        [NavigationReference("owners", "owner_id", "notes", "owner_id", false, false, true)]
        public OwnerEntity? Owner { get; set; }
    }

    /// <summary>主キーが、同じ表の行を指す外部キーを兼ねる表（親参照だけで輪を作れる）</summary>
    [Table("rings")]
    private sealed class RingEntity : EntityBaseCore
    {
        [Key]
        [Column("ring_id")]
        public int RingId { get; set; }

        [NavigationReference("rings", "ring_id", "rings", "ring_id", false, false, true)]
        public RingEntity? Partner { get; set; }
    }

    /// <summary>文字列の主キーを子が参照する表</summary>
    [Table("code_parents")]
    private sealed class CodeParentEntity : EntityBaseCore
    {
        [Key]
        [Column("code")]
        public string Code { get; set; } = string.Empty;

        [NavigationReference("code_parents", "code", "code_kids", "parent_code", true, true, false)]
        public List<CodeKidEntity> Kids { get; set; } = [];
    }

    [Table("code_kids")]
    private sealed class CodeKidEntity : EntityBaseCore
    {
        [Key]
        [Column("kid_id")]
        public int KidId { get; set; }

        [Column("parent_code")]
        public string ParentCode { get; set; } = string.Empty;

        [NavigationReference(
            "code_parents",
            "code",
            "code_kids",
            "parent_code",
            false,
            false,
            true
        )]
        public CodeParentEntity? Parent { get; set; }
    }

    /// <summary>一意な値を 2 つ持ち、その片方を同じ表の行が文字列の外部キー（DB の外部キーと論理の関係）で参照する表</summary>
    [Table("folders")]
    [UniqueConstraint("Code", Name = "UQ_folders_code")]
    [UniqueConstraint("Name", Name = "UQ_folders_name")]
    private sealed class FolderEntity : EntityBaseCore
    {
        [Key]
        [Column("folder_id")]
        public int FolderId { get; set; }

        [Column("code")]
        public string? Code { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [Column("upper_id")]
        public int? UpperId { get; set; }

        [Column("peer_code")]
        public string? PeerCode { get; set; }

        [Column("logical_code")]
        public string? LogicalCode { get; set; }

        [NavigationReference("folders", "folder_id", "folders", "upper_id", true, true, false)]
        public List<FolderEntity> Below { get; set; } = [];

        [NavigationReference("folders", "folder_id", "folders", "upper_id", false, false, true)]
        public FolderEntity? Upper { get; set; }

        [NavigationReference("folders", "code", "folders", "peer_code", false, false, true)]
        public FolderEntity? Peer { get; set; }

        [NavigationReference(
            "folders",
            "code",
            "folders",
            "logical_code",
            false,
            false,
            true,
            IsLogical = true
        )]
        public FolderEntity? LogicalPeer { get; set; }
    }

    /// <summary>消す行の一意な値・消す行への外部キー・新しい行への外部キーが、別々の表にまたがる 3 つの表</summary>
    [Table("areas")]
    [UniqueConstraint("Name", Name = "UQ_areas_name")]
    private sealed class AreaEntity : EntityBaseCore
    {
        [Key]
        [Column("area_id")]
        public int AreaId { get; set; }

        [Column("name")]
        public string Name { get; set; } = "";
    }

    [Table("desks")]
    private sealed class DeskEntity : EntityBaseCore
    {
        [Key]
        [Column("desk_id")]
        public int DeskId { get; set; }

        [Column("area_id")]
        public int? AreaId { get; set; }

        [NavigationReference("areas", "area_id", "desks", "area_id", false, false, true)]
        public AreaEntity? Area { get; set; }
    }

    [Table("seats")]
    private sealed class SeatEntity : EntityBaseCore
    {
        [Key]
        [Column("seat_id")]
        public int SeatId { get; set; }

        [Column("area_id")]
        public int? AreaId { get; set; }

        [Column("desk_id")]
        public int? DeskId { get; set; }

        [NavigationReference("areas", "area_id", "seats", "area_id", false, false, true)]
        public AreaEntity? Area { get; set; }

        [NavigationReference("desks", "desk_id", "seats", "desk_id", false, false, true)]
        public DeskEntity? Desk { get; set; }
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

    /// <summary>
    /// 書く順の行：行 Id・子も保存するか・消す行の子も消すか・書く順（文を流す行の名前。d で始まる行は消す行）
    /// </summary>
    public static TheoryData<string, bool, bool, string> WriteOrderRows =>
        new()
        {
            { "write-order-without-deletion", true, true, "new,updated" },
            { "write-order-deletions-after-the-other-rows", true, true, "updated,new,d,takes" },
            { "write-order-only-takers-wait", true, true, "other,d,name,updated,key" },
            {
                "write-order-text-ignores-case-and-null-matches-nothing",
                true,
                true,
                "null,d,upper,d-null"
            },
            { "write-order-text-ignores-trailing-spaces", true, true, "d,padded" },
            { "write-order-counts-the-rows-below-a-deleted-row", true, true, "y,d-x,x,d" },
            { "write-order-keeps-the-rows-below-without-cascade-delete", true, false, "x,y,d" },
            { "write-order-reaches-a-removed-child", true, true, "d" },
            { "write-order-stops-at-the-root-without-cascade-save", false, true, "" },
            { "write-order-does-not-match-across-types", true, true, "child,d" },
            { "write-order-deletion-below-a-waiting-row", true, true, "d,taker,d-a,a" },
            { "write-order-child-waits-for-a-parent-without-a-key", true, true, "d,taker,child" },
            { "write-order-kept-value-waits-for-nobody", true, true, "kept,released" },
            {
                "write-order-later-parent-without-a-key-before-the-row-below",
                true,
                true,
                "parent,filled"
            },
            { "write-order-unset-foreign-key-names-no-row", true, true, "child,parent" },
        };

    /// <summary>消す行が手放す値を取る行だけが、その行を消した後へ回る（ほかの行は素の並びのまま）</summary>
    [Theory(DisplayName = "GraphSavePlan: 書く順の行（消す行の値を取る行だけが待つ）")]
    [MemberData(nameof(WriteOrderRows))]
    public void Deletions_LetTheTakingRowWait(
        string id,
        bool cascadeSave,
        bool cascadeDelete,
        string expected
    )
    {
        var names = new Dictionary<EntityBaseCore, string>(ReferenceEqualityComparer.Instance);

        T Row<T>(string name, T row)
            where T : EntityBaseCore
        {
            names[row] = name;
            return row;
        }

        EntityBaseCore[] roots = id switch
        {
            "write-order-without-deletion" =>
            [
                Row("new", Parent(1, "A", RowState.Added)),
                Row("updated", Parent(2, "B", RowState.Updated)),
            ],
            "write-order-deletions-after-the-other-rows" =>
            [
                Row("d", Parent(1, "A", RowState.Removed)),
                Row("takes", Parent(4, "A", RowState.Added)),
                Row("updated", Parent(2, "B", RowState.Updated)),
                Row("new", Parent(3, "C", RowState.Added)),
            ],
            "write-order-only-takers-wait" =>
            [
                Row("d", Parent(1, "Dan", RowState.Removed)),
                Row("name", Parent(2, "Dan", RowState.Added)),
                Row("other", Parent(3, "Eve", RowState.Added)),
                Row("updated", Parent(4, "Dan", RowState.Updated)),
                Row("key", Parent(1, "Other", RowState.Added)),
            ],
            "write-order-text-ignores-case-and-null-matches-nothing" =>
            [
                Row("d", Parent(1, "dan", RowState.Removed)),
                Row("d-null", Parent(2, null, RowState.Removed)),
                Row("upper", Parent(3, "DAN", RowState.Added)),
                Row("null", Parent(4, null, RowState.Added)),
            ],
            "write-order-text-ignores-trailing-spaces" =>
            [
                Row("d", Parent(1, "dan", RowState.Removed)),
                Row("padded", Parent(2, "dan  ", RowState.Added)),
            ],
            // 消す親の下の既存の子は一緒に消えて値を空け、新しい子は保存先に行を持たない
            "write-order-counts-the-rows-below-a-deleted-row"
            or "write-order-keeps-the-rows-below-without-cascade-delete" =>
            [
                Above(
                    Row("d", Node(1, "A", RowState.Removed)),
                    Row("d-x", Node(10, "x", RowState.Unchanged)),
                    Row("d-y", Node(11, "y", RowState.Added))
                ),
                Above(
                    Node(2, "B", RowState.Unchanged),
                    Row("x", Node(20, "x", RowState.Added)),
                    Row("y", Node(21, "y", RowState.Added))
                ),
            ],
            "write-order-reaches-a-removed-child"
            or "write-order-stops-at-the-root-without-cascade-save" =>
            [
                With(
                    Parent(1, "A", RowState.Unchanged),
                    Row("d", Child(10, 1, "x", RowState.Removed))
                ),
            ],
            "write-order-does-not-match-across-types" =>
            [
                Row("d", Parent(1, "A", RowState.Removed)),
                With(
                    Parent(2, "B", RowState.Unchanged),
                    Row("child", Child(1, 2, "z", RowState.Added))
                ),
            ],
            "write-order-deletion-below-a-waiting-row" =>
            [
                Row("d", Parent(1, "Dan", RowState.Removed)),
                With(
                    Row("taker", Parent(2, "Dan", RowState.Updated)),
                    Row("d-a", Child(10, 2, "a", RowState.Removed)),
                    Row("a", Child(11, 2, "a", RowState.Added))
                ),
            ],
            // DB が主キーを採番する親は、書くまでキーが未設定なので、子の外部キーの値からは親が分からない
            "write-order-child-waits-for-a-parent-without-a-key" =>
            [
                Row("d", Parent(1, "Dan", RowState.Removed)),
                With(
                    Row("taker", Parent(0, "Dan", RowState.Added)),
                    Row("child", Child(0, 0, "a", RowState.Added))
                ),
            ],
            // 名前を変えない行は、綴りだけ違う名前を手放す行を待たない
            "write-order-kept-value-waits-for-nobody" =>
            [
                Row("kept", Parent(1, "DAN-BEFORE", RowState.Updated)),
                Row("released", Parent(2, "dan", RowState.Updated)),
            ],
            // 自己参照の表の、キーが未設定の 2 行（値は自分のキーとも同じなので、前後を決めるのは親参照だけ）
            "write-order-later-parent-without-a-key-before-the-row-below" => FilledByLaterParent(),
            // 未設定（0）の外部キーと、まだ採番されていない主キーは、同じ 0 でも同じ値ではない
            "write-order-unset-foreign-key-names-no-row" =>
            [
                Row("child", Child(10, 0, "a", RowState.Added)),
                Row("parent", Parent(0, "A", RowState.Added)),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
        };

        string.Join(
                ',',
                PlannedSave
                    .OrderOf(roots, Read, cascadeSave, cascadeDelete)
                    .Select(row => names[row])
            )
            .Should()
            .Be(expected, id);

        // 更新する行は、kept のほかは名前を手元の値へ変える（保存先は別の名前を持つ）
        object?[] Read(GraphSavePlan.StoredRow request) =>
            [
                .. PlannedSave
                    .AsHeld(request)
                    .Select(value =>
                        value is string text
                        && request.Row.IsUpdated
                        && names[request.Row] != "kept"
                            ? $"{text}-before"
                            : value
                    ),
            ];

        EntityBaseCore[] FilledByLaterParent()
        {
            var parent = Row("parent", Node(0, "p", RowState.Added));
            var filled = Row("filled", Node(0, "f", RowState.Added));
            filled.Link = parent;
            return [filled, parent];
        }

        static ParentEntity With(ParentEntity parent, params ChildEntity[] children)
        {
            parent.Children.AddRange(children);
            return parent;
        }

        static NodeEntity Above(NodeEntity above, params NodeEntity[] below)
        {
            Array.ForEach(below, row => row.AboveId = above.NodeId);
            above.Below.AddRange(below);
            return above;
        }
    }

    /// <summary>保存先から読まない外部キーは手元の値で並べるが、輪になればその前後だけをあきらめる</summary>
    /// <remarks>
    /// 消す机は、手元では消す区画 1 を、保存先では別の区画を指す。手元の値を保存先の値と同じ強さで守ると、
    /// 消す区画 → 新しい区画（名前を取る）→ 席（新しい区画を指し、机を離れる）→ 消す机 → 消す区画 の輪になり、
    /// 席が離れるより先に机を消す。
    /// </remarks>
    [Fact(
        DisplayName = "GraphSavePlan: 保存先から読まない外部キーは、読んだ値で決まる前後を崩さない"
    )]
    public void UnreadForeignKey_GivesWayInARing()
    {
        var desk = new DeskEntity
        {
            DeskId = 10,
            AreaId = 1,
            RowState = RowState.Removed,
        };
        var removed = new AreaEntity
        {
            AreaId = 1,
            Name = "Dan",
            RowState = RowState.Removed,
        };
        var added = new AreaEntity
        {
            AreaId = 2,
            Name = "Dan",
            RowState = RowState.Added,
        };
        var seat = new SeatEntity
        {
            SeatId = 20,
            AreaId = 2,
            RowState = RowState.Updated,
        };
        EntityBaseCore[] roots = [added, seat, desk, removed];

        PlannedSave.RowsToRead(roots).Select(request => request.Row).Should().NotContain(desk);
        PlannedSave
            .OrderOf(
                roots,
                request =>
                    request.Row == seat
                        ? [.. request.Properties.Select(DeskOnly)]
                        : PlannedSave.AsHeld(request)
            )
            .Should()
            .Equal(removed, added, seat, desk);

        // 席は、保存先では区画を持たず、机 10 を指す
        static object? DeskOnly(PropertyInfo property) =>
            property.Name == nameof(SeatEntity.DeskId) ? 10 : null;
    }

    /// <summary>一括の連鎖の削除は、上の表を通して行を絞り込むので、外部キーの無い上の表もその文より後に消す</summary>
    /// <remarks>
    /// 机は、席の外部キーが指すので席の後まで待つ。机の上の表（外部キーでは机とつながらない）を待たせないと、
    /// その表が先に消え、机の文がどの行も見つけない。
    /// </remarks>
    [Fact(
        DisplayName = "GraphSavePlan: 一括の連鎖の削除は、待たせた表の上の表も、その後まで待たせる"
    )]
    public void BulkDeletions_KeepTheTableAboveUntilItsRowsAreFound() =>
        GraphSavePlan
            .ArrangeDeletions([
                (typeof(DeskEntity), 1),
                (typeof(OwnerEntity), 3),
                (typeof(SeatEntity), 3),
                (typeof(AreaEntity), -1),
            ])
            .Should()
            .Equal(2, 0, 1, 3);

    /// <summary>消す行を指す行の断りの行：行 Id・書く前に断るか</summary>
    public static TheoryData<string, bool> DeletedReferenceRows =>
        new()
        {
            { "deleted-reference-by-the-key-of-an-updated-row", false },
            { "deleted-reference-by-the-key-of-a-new-row", true },
            { "deleted-reference-to-the-stored-code", true },
            { "deleted-reference-to-a-code-only-in-hand", false },
        };

    /// <summary>
    /// 前から指しているかは、主キーを兼ねる外部キーなら保存先を読まずに分かり、消す行の代替キーは保存先の値で決まる
    /// </summary>
    /// <remarks>
    /// 主キーは保存で変わらないので、それを兼ねる外部キーを持つ更新する行は、前から指している。知らない値として扱うと、
    /// 明細を更新して親を消す保存を、参照アクションに任せずに断る。
    /// </remarks>
    [Theory(
        DisplayName = "GraphSaveDeletedReferences: 断りの行（主キーを兼ねる外部キー・消す行の代替キー）"
    )]
    [MemberData(nameof(DeletedReferenceRows))]
    public void DeletedReferences_AreJudgedByTheStoredValues(string id, bool refused)
    {
        EntityBaseCore[] roots = id switch
        {
            "deleted-reference-by-the-key-of-an-updated-row" =>
            [
                Part(1, 1, RowState.Updated),
                Parent(1, "A", RowState.Removed),
            ],
            "deleted-reference-by-the-key-of-a-new-row" =>
            [
                Part(1, 1, RowState.Added),
                Parent(1, "A", RowState.Removed),
            ],
            "deleted-reference-to-the-stored-code" => NamesFolder("stored"),
            "deleted-reference-to-a-code-only-in-hand" => NamesFolder("hand"),
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
        };

        var save = () => PlannedSave.OrderOf(roots, Read);

        if (refused)
        {
            save.Should()
                .Throw<InvalidOperationException>(id)
                .WithMessage("The graph cannot be saved: *which the same save deletes*");
        }
        else
        {
            save.Should().NotThrow(id);
        }

        // 消すフォルダの代替キーは、保存先では stored、手元では hand
        static object?[] Read(GraphSavePlan.StoredRow request) =>
            [
                .. PlannedSave
                    .AsHeld(request)
                    .Select(value => value is "hand" && request.Row.IsRemoved ? "stored" : value),
            ];

        static EntityBaseCore[] NamesFolder(string code) =>
            [
                new FolderEntity
                {
                    FolderId = 2,
                    PeerCode = code,
                    RowState = RowState.Added,
                },
                new FolderEntity
                {
                    FolderId = 1,
                    Code = "hand",
                    RowState = RowState.Removed,
                },
            ];
    }

    /// <summary>フックの後に読み足す行は、先に読んだ列も名指しする</summary>
    /// <remarks>読んだ値は後の一覧で置き換わるので、先の列を落とすと、一意な値の受け渡しを手元の値で並べる。</remarks>
    [Fact(
        DisplayName = "GraphSaveDeletedReferences: 読み足す行は、先に読んだ列と、読んでいない外部キーの両方を名指しする"
    )]
    public void UnreadForeignKeys_KeepThePropertiesReadBefore()
    {
        var writer = new FolderEntity
        {
            FolderId = 2,
            Name = "W",
            UpperId = 1,
            RowState = RowState.Updated,
        };
        var other = new FolderEntity
        {
            FolderId = 3,
            Name = "O",
            RowState = RowState.Updated,
        };
        var removed = new FolderEntity { FolderId = 1, RowState = RowState.Removed };
        GraphSavePlan.Row[] rows = [new(writer, RowState.Updated), new(other, RowState.Updated)];

        var read = GraphSavePlan.StoredRowsToRead(rows);
        var before = read.Single(request => request.Row == writer).Properties;
        before.Select(property => property.Name).Should().Contain(nameof(FolderEntity.Name));

        GraphSaveDeletedReferences
            .UnreadForeignKeys([.. rows, new(removed, RowState.Removed)], read)
            .Should()
            .ContainSingle(request => request.Row == writer)
            .Which.Properties.Select(property => property.Name)
            .Should()
            .Equal([.. before.Select(property => property.Name), nameof(FolderEntity.UpperId)]);
    }

    /// <summary>書く順で、消す行の後に書くか</summary>
    private static bool IsWrittenAfter(
        IReadOnlyList<EntityBaseCore> order,
        EntityBaseCore row,
        EntityBaseCore deleted
    )
    {
        var rows = order.ToList();
        rows.Should().Contain(row).And.Contain(deleted);
        return rows.IndexOf(row) > rows.IndexOf(deleted);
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
    /// EF Core 版は、外部キーを埋める前に、消す行の値を取る行を拾う（<see cref="GraphSavePlan.ValuesTakenFromDeletedRows"/>）。
    /// 親のキーを親の Before フックが決める形は、その時点で値が分からないので数えない（docs の制限）。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "GraphSavePlan: 書く順の判定の行（一意制約の形 × 外部キー × 親）")]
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
        EntityBaseCore removed;
        List<EntityBaseCore> roots = [holder];
        var newParent = Parent(3, "C", RowState.Added);

        if (parent == "new")
        {
            roots.Add(newParent);
        }

        var target = parent == "existing" ? holder : newParent;

        if (shape == "with-fk")
        {
            var old = Child(10, 1, "x", RowState.Removed);
            holder.Children.Add(old);
            removed = old;
            var child = Child(20, setKey, "x", RowState.Added);
            target.Children.Add(child);
            added = child;
        }
        else
        {
            var old = CodeChild(10, 1, "x", RowState.Removed);
            holder.CodeChildren.Add(old);
            removed = old;
            var child = CodeChild(20, setKey, "x", RowState.Added);
            target.CodeChildren.Add(child);
            added = child;
        }

        // 埋める前に、消す行の値を取る行だけを拾う（書く順は、埋めた後に決める）
        GraphSavePlan
            .ValuesTakenFromDeletedRows(
                [new(added, RowState.Added), new(removed, RowState.Removed)],
                [],
                GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true)
            )
            .Select(value => value.Row)
            .Should()
            .Equal(heldBack ? [added] : [], id);
        IsWrittenAfter(PlannedSave.OrderOf(roots, PlannedSave.AsHeld), added, removed)
            .Should()
            .Be(heldBack, id);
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
    [Theory(DisplayName = "GraphSavePlan: 主キーの形の行（主キーは全部の列の組で比べる）")]
    [MemberData(nameof(CompositeKeyHoldBackRows))]
    public void HoldBack_ComparesTheWholeKey(string id, string shape, bool heldBack)
    {
        var holder = Parent(10, "A", RowState.Unchanged);
        EntityBaseCore added;
        EntityBaseCore removed;

        if (shape == "single")
        {
            var old = Child(10, 10, "x", RowState.Removed);
            holder.Children.Add(old);
            removed = old;
            var child = Child(10, 10, "y", RowState.Added);
            holder.Children.Add(child);
            added = child;
        }
        else
        {
            var old = Part(10, 1, RowState.Removed);
            holder.Parts.Add(old);
            removed = old;
            var part = Part(10, shape == "composite-all-same" ? 1 : 2, RowState.Added);
            holder.Parts.Add(part);
            added = part;
        }

        IsWrittenAfter(PlannedSave.OrderOf([holder], PlannedSave.AsHeld), added, removed)
            .Should()
            .Be(heldBack, id);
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
    /// 位置の行（release-chain-below-*・release-roots-cross-below・release-new-parent-*・release-swap-beside-*・release-keeps-*）は、
    /// 手放す行が別の取る行の下にある形と、取る行を下げても新しい行の前後（親の後に子・指す行の前に指される行）を崩さない形。
    /// </para>
    /// <para>
    /// 形は、取る行と手放す行の並び（根どうし・同じ親の子どうし・取る行が手放す行の祖先）× 連鎖の長さ（2・3 行）× 並びの向き
    /// （手放す行が先・取る行が先・混ざる）× 取る行（更新する行・新しい行）と、素の並びのままの形（入れ替え・回転・新しい行が自分の
    /// 下の行の値を取る・保存先に行が無い・大文字小文字だけ違う値）と、大文字小文字だけ違う値を取る行と、削除を含む保存（手放す行が消す行の前・取る行が消す行の後）。
    /// </para>
    /// <para>
    /// 保存先の値は行ごとに手で書き、<see cref="GraphSavePlan.StoredRowsToRead"/> が並べた行にだけ渡す（実装先の読み方は
    /// 実装先の一致のシナリオ graph-updated-rows-take-unique-values-* が見る）。
    /// </para>
    /// </remarks>
    public static TheoryData<string, string> ReleaseOrderRows =>
        new()
        {
            { "release-roots-releaser-first-keeps-order", "r,t" },
            { "release-roots-taker-first", "r,t" },
            { "release-chain-of-three-reversed", "r1,t2,t3" },
            { "release-chain-of-three-mixed", "r1,t2,t3" },
            { "release-siblings-taker-first", "c2,c1" },
            { "release-row-moving-to-another-parent-releaser-first", "r,t" },
            { "release-row-moving-to-another-parent-taker-first", "r,t" },
            { "release-row-moving-to-another-parent-new-taker-first", "r,t" },
            { "release-root-takes-from-child", "n2,n1" },
            { "release-swap-keeps-order", "a,b" },
            { "release-rotation-keeps-order", "a,b,c" },
            { "release-new-row-taker-first", "r,t" },
            { "release-new-row-above-releaser-keeps-order", "n1,n2" },
            { "release-gone-row-releases-nothing", "t,r" },
            { "release-case-only-difference-releases-nothing", "t,r" },
            { "release-taker-differs-only-in-case-taker-first", "r,t" },
            { "release-first-stage-before-deletions", "r,t,d" },
            { "release-third-stage-below-held-back-row", "d,h,c2,c1" },
            { "release-chain-below-the-taker", "n3,n2,n1" },
            { "release-roots-cross-below", "ca,b,cb,a" },
            { "release-new-parent-below-the-taker", "p,r,t" },
            { "release-swap-beside-a-late-pair", "a,b,r,t" },
            { "release-keeps-new-row-before-the-row-that-links-to-it", "x,r,t" },
            { "release-keeps-new-row-before-the-row-filled-from-it", "x,n,r,t" },
            { "release-writes-a-later-new-row-before-the-row-that-links-to-it", "x,r,t,a" },
            { "release-leaves-a-row-below-its-waiting-parent", "r,s,a,c" },
            { "release-rows-around-a-swap", "b,r,t,a,c,d" },
            { "release-follows-a-reference-in-other-case", "r,t,new,k" },
            { "release-follows-a-reference-that-two-new-rows-match", "x,r,t,new,k" },
            { "release-ignores-a-logical-reference", "k,r,t,new" },
            { "release-follows-a-reference-to-a-key-that-is-filled", "r,t,detail,k" },
            { "release-ring-writes-the-named-value-before-the-taken-one", "a,b" },
            { "release-ring-writes-the-value-again-before-the-row-that-gives-it-up", "b,a" },
            { "release-ring-writes-a-named-value-after-both-of-its-holders", "z,y,x" },
        };

    /// <summary>
    /// 更新する行が手放す一意な値を取る行は、手放す行の後に書く。待つ行だけが後ろへ下がり、入れ替え・回転・手放さない値の保存は
    /// 素の並びを変えない
    /// </summary>
    [Theory(DisplayName = "GraphSavePlan: 手放す値の行（取る行を手放す行の後に書く）")]
    [MemberData(nameof(ReleaseOrderRows))]
    public void Releases_WriteTheTakingRowAfterTheGivingRow(string id, string expected)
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
            "release-row-moving-to-another-parent-releaser-first" =>
            [
                Destination(),
                Origin(RowState.Updated),
            ],
            "release-row-moving-to-another-parent-taker-first" =>
            [
                Origin(RowState.Updated),
                Destination(),
            ],
            "release-row-moving-to-another-parent-new-taker-first" =>
            [
                Origin(RowState.Added),
                Destination(),
            ],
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
            "release-chain-below-the-taker" =>
            [
                Upper("n1", 1, "k", "j", Below("n2", 2, 1, "m", "k"), Below("n3", 3, 1, "z", "m")),
            ],
            "release-roots-cross-below" =>
            [
                Upper("a", 1, "y", "a-old", Below("ca", 3, 1, "z1", "x")),
                Upper("b", 2, "x", "b-old", Below("cb", 4, 2, "z2", "y")),
            ],
            // 新しい行 p の下の行が手放すので、取る行 t は p とその下の行の後へ下がる
            "release-new-parent-below-the-taker" =>
            [
                Upper("t", 1, "x", "t-old", NewParent("p", 2, 1, Below("r", 3, 2, "z", "x"))),
            ],
            "release-swap-beside-a-late-pair" =>
            [
                Upper("a", 1, "y", "x"),
                Upper("b", 2, "x", "y"),
                Upper("t", 3, "free", "t-old"),
                Upper("r", 4, "z", "free"),
            ],
            // r は新しい行 x を指すので、x・r・t の順に書く
            "release-keeps-new-row-before-the-row-that-links-to-it" =>
            [
                Upper(
                    "t",
                    1,
                    "free",
                    "t-old",
                    Row(
                        "x",
                        new NodeEntity
                        {
                            NodeId = 5,
                            Name = "x",
                            AboveId = 1,
                            RowState = RowState.Added,
                        },
                        null
                    ),
                    Linked("r", 2, 5, "z", "free")
                ),
            ],
            "release-keeps-new-row-before-the-row-filled-from-it" => [FilledFromNewRow()],
            // a は、後ろにある新しい行 x と、値を取る t を指すので、どちらよりも後に書く
            "release-writes-a-later-new-row-before-the-row-that-links-to-it" =>
            [
                Linked("a", 6, 5, "a", "a"),
                Row("x", Node(5, "x", RowState.Added), null),
                Upper("t", 1, "free", "t-old"),
                Upper("r", 2, "z", "free"),
            ],
            // c の待つ r を書いても、上の a が s を待つ間は c だけを先に書かない
            "release-leaves-a-row-below-its-waiting-parent" =>
            [
                Upper("r", 1, "z", "k1"),
                Upper("a", 2, "k2", "a-old", Below("c", 3, 2, "k1", "c-old")),
                Upper("s", 4, "y", "k2"),
            ],
            // a と b の入れ替えの前後につながる受け渡し（r → t → a → c → d）は、輪の外なので並べる
            "release-rows-around-a-swap" =>
            [
                Folder("d", 1, "k3", "d", "d-old", "d"),
                Folder("c", 2, "c-new", "n2", "k3", "n3"),
                Folder("a", 3, "B", "n1", "A", "n2"),
                Folder("b", 4, "A", "b", "B", "b"),
                Folder("t", 5, "k1", "t-new", "t-old", "n1"),
                Folder("r", 6, "r-new", "r", "k1", "r"),
            ],
            "release-follows-a-reference-in-other-case" => ReferringFolders(logical: false),
            // 大文字小文字だけ違う新しい行 x（abc）と t の下の行（ABC）のどちらも、k の指す行になりうる
            "release-follows-a-reference-that-two-new-rows-match" =>
            [
                Row(
                    "x",
                    new FolderEntity
                    {
                        FolderId = 5,
                        Code = "abc",
                        Name = "x5",
                        RowState = RowState.Added,
                    },
                    null
                ),
                .. ReferringFolders(logical: false, code: "ABC"),
            ],
            "release-ignores-a-logical-reference" => ReferringFolders(logical: true),
            // k の指す detail のキーは、保存が上の t のキーで埋める
            "release-follows-a-reference-to-a-key-that-is-filled" =>
            [
                Row(
                    "t",
                    new OwnerEntity
                    {
                        OwnerId = 2,
                        Name = "free",
                        Detail = Row(
                            "detail",
                            new DetailEntity { RowState = RowState.Added },
                            null
                        ),
                        RowState = RowState.Updated,
                    },
                    "t-old"
                ),
                Row(
                    "k",
                    new NoteEntity
                    {
                        NoteId = 9,
                        OwnerId = 1,
                        DetailId = 2,
                        RowState = RowState.Updated,
                    },
                    null
                ),
                Row(
                    "r",
                    new OwnerEntity
                    {
                        OwnerId = 3,
                        Name = "z",
                        RowState = RowState.Updated,
                    },
                    "free"
                ),
            ],
            // a は b の名前を取り、b は a の新しいキーを指す（どの順も通らない）。指す値を先に作れば、DB が名前の重複で断る
            "release-ring-writes-the-named-value-before-the-taken-one" =>
            [
                Referring(Folder("b", 2, "kb", "free", "kb", "nb"), "kn"),
                Folder("a", 1, "kn", "nb", "ka", "na"),
            ],
            // a は手放したキー ka を指し、ka は b が取って、b は a の新しいキーを指す。先に書いた a は、b でなく自分を指して残る
            "release-ring-writes-the-value-again-before-the-row-that-gives-it-up" =>
            [
                Referring(Folder("a", 1, "kf", "na", "ka", "na"), "ka"),
                Referring(Folder("b", 2, "ka", "nb", "kb", "nb"), "kf"),
            ],
            // x の指す kv は y が手放して z が作る。y より先に書いた x は、y の新しいキーへ付いていく
            "release-ring-writes-a-named-value-after-both-of-its-holders" =>
            [
                Referring(Folder("x", 1, "kx", "nx", "kx", "nx"), "kv"),
                Referring(Folder("y", 2, "kf", "ny", "kv", "ny"), "kv"),
                Folder("z", 3, "kv", "nz", "kz", "nz"),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
        };

        var names = rows.ToDictionary(
            pair => pair.Value,
            pair => pair.Key,
            (IEqualityComparer<EntityBaseCore>)ReferenceEqualityComparer.Instance
        );
        string.Join(',', PlannedSave.OrderOf(roots, Read).Select(row => names[row]))
            .Should()
            .Be(expected, id);

        // 手で書いた値は一意な列の順で、外部キーは手元の値のまま（保存先に無い行は、どの値も無い）
        object?[]? Read(GraphSavePlan.StoredRow request)
        {
            if (stored.GetValueOrDefault(request.Row) is not { } values)
            {
                return null;
            }

            var unique = request
                .Row.GetType()
                .GetCustomAttributes(typeof(UniqueConstraintAttribute), inherit: false)
                .Cast<UniqueConstraintAttribute>()
                .OrderBy(constraint => constraint.Name, StringComparer.Ordinal)
                .SelectMany(constraint => constraint.PropertyNames)
                .ToList();
            unique.Should().HaveCount(values.Length);
            return
            [
                .. request.Properties.Select(property =>
                    unique.IndexOf(property.Name) is var at and >= 0
                        ? values[at]
                        : property.GetValue(request.Row)
                ),
            ];
        }

        ParentEntity Siblings()
        {
            var root = Row("root", Parent(1, "p", RowState.Unchanged), null);
            root.CodeChildren.Add(Row("c1", CodeChild(10, 1, "k", RowState.Updated), "j"));
            root.CodeChildren.Add(Row("c2", CodeChild(11, 1, "m", RowState.Updated), "k"));
            return root;
        }

        // 一意な値（親の外部キー, code）の code は変えずに、親 1 から移る r が手放す
        ParentEntity Destination()
        {
            var parent = Row("p2", Parent(2, "p2", RowState.Unchanged), null);
            parent.Children.Add(Row("r", Child(11, 2, "x", RowState.Updated), null));
            stored[rows["r"]] = [1, "x"];
            return parent;
        }

        // 親 1 の下で、r の手放す値 (1, "x") を取る
        ParentEntity Origin(RowState taking)
        {
            var parent = Row("p1", Parent(1, "p1", RowState.Unchanged), null);
            parent.Children.Add(Row("t", Child(10, 1, "x", taking), null));

            if (taking == RowState.Updated)
            {
                stored[rows["t"]] = [1, "w"];
            }

            return parent;
        }

        NodeEntity Upper(
            string label,
            int key,
            string name,
            string storedName,
            params NodeEntity[] below
        )
        {
            var node = Row(label, Node(key, name, RowState.Updated), storedName);
            node.Below.AddRange(below);
            return node;
        }

        NodeEntity Below(string label, int key, int above, string name, string storedName)
        {
            var node = Row(label, Node(key, name, RowState.Updated), storedName);
            node.AboveId = above;
            return node;
        }

        NodeEntity NewParent(string label, int key, int above, NodeEntity below)
        {
            var node = Row(label, Node(key, label, RowState.Added), null);
            node.AboveId = above;
            node.Below.Add(below);
            return node;
        }

        NodeEntity Linked(string label, int key, int link, string name, string storedName)
        {
            var node = Below(label, key, 1, name, storedName);
            node.LinkId = link;
            return node;
        }

        // 新しい行 n の外部キーは未設定で、保存が新しい行 x のキーで埋める。n の下の r が手放すので、x・n・t の順に書く
        NodeEntity FilledFromNewRow()
        {
            var added = Row("x", Node(5, "x", RowState.Added), null);
            added.AboveId = 1;
            var filled = NewParent("n", 6, 1, Below("r", 2, 6, "z", "free"));
            filled.Link = added;
            return Upper("t", 1, "free", "t-old", added, filled);
        }

        FolderEntity Folder(
            string label,
            int key,
            string code,
            string name,
            string storedCode,
            string storedName
        )
        {
            var folder = new FolderEntity
            {
                FolderId = key,
                Code = code,
                Name = name,
                RowState = RowState.Updated,
            };
            rows[label] = folder;
            stored[folder] = [storedCode, storedName];
            return folder;
        }

        static FolderEntity Referring(FolderEntity folder, string peerCode)
        {
            folder.PeerCode = peerCode;
            return folder;
        }

        // t の下の新しい行 abc（code）を、k が外部キー ABC（logical なら abc の論理の関係）で指す
        EntityBaseCore[] ReferringFolders(bool logical, string code = "abc")
        {
            var taker = Folder("t", 1, "t", "free", "t", "t-old");
            taker.Below.Add(
                Row(
                    "new",
                    new FolderEntity
                    {
                        FolderId = 2,
                        Code = code,
                        Name = "x",
                        UpperId = 1,
                        RowState = RowState.Added,
                    },
                    null
                )
            );
            var referring = Folder("k", 3, "k", "k", "k", "k");
            referring.PeerCode = logical ? null : "ABC";
            referring.LogicalCode = logical ? "abc" : null;
            return [taker, referring, Folder("r", 4, "r", "z", "r", "free")];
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
            // h は削除する d の名前を取るので d の後へ下がり、その下の子どうしで c1 が c2 の手放す値を取る
            var deletedRow = Row("d", Parent(9, "held", RowState.Removed), "held");
            var heldBack = Row("h", Parent(2, "held", RowState.Updated), null);
            heldBack.Children.Add(Row("c1", Child(10, 2, "x", RowState.Updated), null));
            heldBack.Children.Add(Row("c2", Child(11, 2, "y", RowState.Updated), null));
            stored[rows["c1"]] = [2, "w"];
            stored[rows["c2"]] = [2, "x"];
            return [deletedRow, heldBack];
        }
    }

    /// <summary>
    /// 保存先の値を読む行は、一意な値（主キーを除く）を持つ型の、同じ型の行を 2 行以上書く保存の更新する行と、同じ型の新しい行か
    /// 更新する行を持つ保存の削除する行（連鎖の下の既存の行を含む）と、指す先の型の行を消す保存の、外部キーを持つ更新する行だけ
    /// （新しい行・変更の無い行は読まない。主キーの一部の外部キーも読まない）
    /// </summary>
    [Fact(
        DisplayName = "GraphSavePlan: 保存先の値を読む行は、値を受け渡しうる更新する行と削除する行だけ"
    )]
    public void StoredRowsToRead_ListsRowsThatCanHandAValueOver()
    {
        var alone = Parent(1, "a", RowState.Updated);
        PlannedSave.RowsToRead([alone]).Should().BeEmpty("同じ型の行が 1 行だけ");

        var updated = Parent(2, "b", RowState.Updated);
        var added = Parent(3, "c", RowState.Added);
        var unchanged = Parent(4, "d", RowState.Unchanged);
        var removed = Parent(5, "e", RowState.Removed);
        removed.CodeChildren.Add(CodeChild(50, 5, "z", RowState.Updated));
        removed.CodeChildren.Add(CodeChild(51, 5, "y", RowState.Updated));
        unchanged.Parts.Add(Part(4, 1, RowState.Updated));
        unchanged.Parts.Add(Part(4, 2, RowState.Updated));

        var requests = PlannedSave.RowsToRead([updated, added, unchanged, removed]);

        requests
            .Select(request => request.Row)
            .Should()
            .Equal(
                [updated, removed],
                "削除する行の下の行の型には、値を取りうる新しい行も更新する行も無い"
            );
        requests[0].Properties.Select(property => property.Name).Should().Equal("Name");

        var kept = Parent(7, "g", RowState.Unchanged);
        kept.CodeChildren.Add(CodeChild(70, 7, "x", RowState.Updated));
        kept.Parts.Add(Part(7, 1, RowState.Updated));
        var moved = PlannedSave
            .RowsToRead([kept, Parent(8, "h", RowState.Removed)])
            .Should()
            .ContainSingle(
                "消す親から移ってきた行は外部キーを読み、主キーの一部の外部キーは変わらない"
            )
            .Subject;
        moved.Row.Should().BeSameAs(kept.CodeChildren[0]);
        moved.Properties.Select(property => property.Name).Should().Equal("ParentId");
        PlannedSave
            .RowsToRead([updated, Parent(6, "f", RowState.Updated)], cascadeSave: false)
            .Should()
            .HaveCount(2);
    }

    /// <summary>
    /// 削除する行の値の行：行 Id・削除する行の在りか（root＝根・child＝削除する親の下の既存の行・added＝削除する親の下の新しい行）・
    /// 削除が連鎖するか・保存先の値（null は保存先に行が無い）・取る行の状態・取る値・保存先を読むか・取る行を後回しにするか。
    /// 削除する行の今の値はどれも "edited"
    /// </summary>
    public static TheoryData<
        string,
        string,
        bool,
        string?,
        RowState,
        string,
        bool,
        bool
    > DeletedValueRows =>
        new()
        {
            {
                "deleted-value-root-stored-new",
                "root",
                true,
                "old",
                RowState.Added,
                "old",
                true,
                true
            },
            {
                "deleted-value-root-stored-updated",
                "root",
                true,
                "old",
                RowState.Updated,
                "old",
                true,
                true
            },
            {
                "deleted-value-root-edited-new",
                "root",
                true,
                "old",
                RowState.Added,
                "edited",
                true,
                false
            },
            {
                "deleted-value-root-gone-new",
                "root",
                true,
                null,
                RowState.Added,
                "edited",
                true,
                false
            },
            {
                "deleted-value-root-taker-unchanged",
                "root",
                true,
                "old",
                RowState.Unchanged,
                "old",
                false,
                false
            },
            {
                "deleted-value-child-stored-new",
                "child",
                true,
                "old",
                RowState.Added,
                "old",
                true,
                true
            },
            {
                "deleted-value-child-stored-updated",
                "child",
                true,
                "old",
                RowState.Updated,
                "old",
                true,
                true
            },
            {
                "deleted-value-child-not-cascading",
                "child",
                false,
                "old",
                RowState.Added,
                "old",
                false,
                false
            },
            {
                "deleted-value-added-below-deleted",
                "added",
                true,
                "old",
                RowState.Added,
                "edited",
                false,
                false
            },
        };

    /// <summary>
    /// 削除する行の一意な値は、書き換えた今の値でなく保存先に残る値で読む（保存先の行が削除まで持つのは元の値）
    /// </summary>
    [Theory(DisplayName = "GraphSavePlan: 削除する行の値の行（一意な値は保存先の値で読む）")]
    [MemberData(nameof(DeletedValueRows))]
    public void HoldBack_ReadsStoredValuesOfDeletedRows(
        string id,
        string place,
        bool cascadeDelete,
        string? storedCode,
        RowState takerState,
        string takes,
        bool read,
        bool heldBack
    )
    {
        var deleted = CodeChild(
            10,
            1,
            "edited",
            place switch
            {
                "root" => RowState.Removed,
                "child" => RowState.Updated,
                _ => RowState.Added,
            }
        );
        var taker = CodeChild(20, 2, takes, takerState);
        EntityBaseCore start = deleted;

        if (place != "root")
        {
            var holder = Parent(1, "A", RowState.Removed);
            holder.CodeChildren.Add(deleted);
            start = holder;
        }

        EntityBaseCore[] roots = [taker, start];
        PlannedSave
            .RowsToRead(roots, cascadeDelete: cascadeDelete)
            .Any(request => ReferenceEquals(request.Row, deleted))
            .Should()
            .Be(read, id);

        var order = PlannedSave.OrderOf(
            roots,
            request =>
                !ReferenceEquals(request.Row, deleted) ? ["taker-old"]
                : storedCode is null ? null
                : [storedCode],
            cascadeDelete: cascadeDelete
        );

        // 文を流さない行（変更の無い取る行・消す親の下の新しい行）には前後が無い
        (order.Contains(taker) && order.Contains(deleted) && IsWrittenAfter(order, taker, deleted))
            .Should()
            .Be(heldBack, id);
    }

    [Fact(
        DisplayName = "GraphSavePlan: 保存先に無い削除する行の主キーを取る新しい行は、後回しのまま（先に書くと削除がその行を消す）"
    )]
    public void HoldBack_CountsTheKeyOfADeletedRowThatIsGone()
    {
        var deleted = CodeChild(10, 1, "a", RowState.Removed);
        var replacement = CodeChild(10, 1, "b", RowState.Added);
        EntityBaseCore[] roots = [replacement, deleted];
        PlannedSave.OrderOf(roots, _ => null).Should().Equal(deleted, replacement);
    }

    /// <summary>
    /// 埋める外部キーの行：行 Id・新しい行 note が指す親（detail＝主キーが owner の外部キーを兼ねる・extra＝主キーが detail の
    /// 外部キーを兼ねる＝2 段）・親を持つ根を先に渡すか
    /// </summary>
    public static TheoryData<string, string, bool> FillThroughKeyRows =>
        new()
        {
            { "fill-through-key-one-level-holder-first", "detail", true },
            { "fill-through-key-one-level-holder-last", "detail", false },
            { "fill-through-key-two-levels-holder-first", "extra", true },
            { "fill-through-key-two-levels-holder-last", "extra", false },
        };

    /// <summary>
    /// 新しい行の未設定の外部キーは、親のキー自身がまだ埋まっていない外部キーなら、その埋める値で埋める（根の順と、親を埋めたかに
    /// 依らない）。書く順の判定も同じ値で読む
    /// </summary>
    [Theory(
        DisplayName = "GraphConsistency: 埋める外部キーの行（主キーが外部キーを兼ねる親 × 段の数 × 根の順）"
    )]
    [MemberData(nameof(FillThroughKeyRows))]
    public void Fill_ReadsAParentKeyThatIsFilledItself(string id, string parent, bool holderFirst)
    {
        (NoteEntity Note, OwnerEntity[] Roots) Build()
        {
            var extra = new ExtraEntity { RowState = RowState.Added };
            var detail = new DetailEntity { Extra = extra, RowState = RowState.Added };
            var note = new NoteEntity { NoteId = 5, RowState = RowState.Added };

            if (parent == "detail")
            {
                note.Detail = detail;
            }
            else
            {
                note.Extra = extra;
            }

            var noteOwner = new OwnerEntity
            {
                OwnerId = 1,
                Notes = [note],
                RowState = RowState.Added,
            };
            var holder = new OwnerEntity
            {
                OwnerId = 2,
                Detail = detail,
                RowState = RowState.Added,
            };
            return (note, holderFirst ? [holder, noteOwner] : [noteOwner, holder]);
        }

        int? Filled(NoteEntity note) => parent == "detail" ? note.DetailId : note.ExtraId;

        // 保存の全部の行を書く順に埋める
        var (all, allRoots) = Build();
        FillAll(GraphConsistency.Check(allRoots, cascadeSave: true, cascadeDelete: true), allRoots);
        Filled(all).Should().Be(2, id);
        all.OwnerId.Should().Be(1, id);
        var filledDetail = allRoots.Single(root => root.OwnerId == 2).Detail!;
        filledDetail.DetailId.Should().Be(2, id);
        filledDetail.Extra!.ExtraId.Should().Be(2, id);

        // その行だけを埋める（親はまだ埋まっていない）
        var (one, oneRoots) = Build();
        GraphConsistency.Check(oneRoots, cascadeSave: true, cascadeDelete: true).Fill(one);
        Filled(one).Should().Be(2, id);

        // 書く順の判定：削除する行の一意な値（同じ外部キー）を取る行として後回しにする
        var (taker, takerRoots) = Build();
        var removed = new NoteEntity
        {
            NoteId = 9,
            OwnerId = 1,
            DetailId = parent == "detail" ? 2 : null,
            ExtraId = parent == "extra" ? 2 : null,
            RowState = RowState.Removed,
        };
        IsWrittenAfter(
                PlannedSave.OrderOf([.. takerRoots, removed], PlannedSave.AsHeld),
                taker,
                removed
            )
            .Should()
            .BeTrue(id);
    }

    [Fact(
        DisplayName = "GraphConsistency: 親の Before が決めたキーで埋め、親は書き換えない。互いのキーを指す未設定の輪は未設定のまま終わる"
    )]
    public void Fill_KeepsAKeyTheParentHookAssigned_AndStopsAtARing()
    {
        var detail = new DetailEntity { RowState = RowState.Added };
        var note = new NoteEntity
        {
            NoteId = 5,
            Detail = detail,
            RowState = RowState.Added,
        };
        var owner = new OwnerEntity
        {
            OwnerId = 2,
            Detail = detail,
            Notes = [note],
            RowState = RowState.Added,
        };
        var consistency = GraphConsistency.Check([owner], cascadeSave: true, cascadeDelete: true);
        detail.DetailId = 77;
        consistency.Fill(note);
        note.DetailId.Should().Be(77);
        detail.DetailId.Should().Be(77);

        var left = new RingEntity { RowState = RowState.Added };
        var right = new RingEntity { Partner = left, RowState = RowState.Added };
        left.Partner = right;
        FillAll(
            GraphConsistency.Check([left, right], cascadeSave: true, cascadeDelete: true),
            [left, right]
        );
        left.RingId.Should().Be(0);
        right.RingId.Should().Be(0);
    }

    /// <summary>グラフの新しい行の未設定の外部キーを、親から子の順に埋める</summary>
    private static void FillAll(GraphConsistency consistency, IEnumerable<EntityBaseCore> roots)
    {
        var walk = new GraphSaveWalk();
        var pending = new Queue<EntityBaseCore>(roots);

        while (pending.TryDequeue(out var row))
        {
            if (row.IsAdded)
            {
                consistency.Fill(row);
            }

            foreach (var child in walk.ChildrenOf(row))
            {
                pending.Enqueue(child);
            }
        }
    }

    /// <summary>
    /// 削除する親の下の行と、同じキーのほかの行の状態の行：行 Id・主キーの形（single・composite）・削除する親の下の行の状態・
    /// ほかの行の状態（並び）・断るか・EF Core が追跡しない行の番号（ほかの行の並びの中・無ければ -1）
    /// </summary>
    public static TheoryData<string, string, RowState, RowState[], bool, int> BelowDeletedRows
    {
        get
        {
            var rows = new TheoryData<string, string, RowState, RowState[], bool, int>();

            foreach (var key in new[] { "single", "composite" })
            {
                // 新しい行は書かないので数えない
                Add(RowState.Added, "removed", false, -1, RowState.Removed);
                Add(RowState.Added, "updated", false, -1, RowState.Updated);
                Add(RowState.Added, "added", false, -1, RowState.Added);
                Add(RowState.Added, "unchanged", false, -1, RowState.Unchanged);
                Add(
                    RowState.Added,
                    "unchanged-twice",
                    false,
                    1,
                    RowState.Unchanged,
                    RowState.Unchanged
                );
                Add(RowState.Added, "removed-twice", true, -1, RowState.Removed, RowState.Removed);
                Add(
                    RowState.Added,
                    "removed-and-updated",
                    true,
                    -1,
                    RowState.Removed,
                    RowState.Updated
                );
                // 更新する行は、更新でなく削除 1 回と数える
                Add(RowState.Updated, "unchanged", false, 0, RowState.Unchanged);
                Add(RowState.Updated, "added", false, -1, RowState.Added);
                Add(RowState.Updated, "updated", true, -1, RowState.Updated);
                Add(RowState.Updated, "removed", true, -1, RowState.Removed);

                void Add(
                    RowState below,
                    string name,
                    bool refused,
                    int untracked,
                    params RowState[] others
                ) =>
                    rows.Add(
                        $"{(below == RowState.Added ? "added" : "updated")}-below-deleted-{key}-{name}",
                        key,
                        below,
                        others,
                        refused,
                        untracked
                    );
            }

            return rows;
        }
    }

    /// <summary>
    /// 削除する親の下の新しい行には DELETE を送らないので、同じキーのほかの行の変更と合わせて「2 回書く」とは数えない。更新する行は
    /// 削除 1 回と数える。ほかの行どうしが同じ行を 2 回書く形は断る
    /// </summary>
    [Theory(DisplayName = "GraphConsistency: 削除する親の下の行と、同じキーのほかの行の状態の行")]
    [MemberData(nameof(BelowDeletedRows))]
    public void SameRows_DoNotCountANewRowBelowADeletedOne(
        string id,
        string key,
        RowState below,
        RowState[] others,
        bool refused,
        int untracked
    )
    {
        EntityBaseCore Instance(int parentId, RowState state) =>
            key == "single" ? Child(10, parentId, "x", state) : Part(parentId, 1, state);

        ParentEntity Holder(int parentId, RowState state, EntityBaseCore row)
        {
            var holder = Parent(parentId, null, state);

            if (row is ChildEntity child)
            {
                holder.Children.Add(child);
            }
            else
            {
                holder.Parts.Add((PartEntity)row);
            }

            return holder;
        }

        // 複合主キーは親のキーを含むので、ほかの行は根として渡す
        var otherParent = key == "single" ? 2 : 1;
        var instances = others.Select(state => Instance(otherParent, state)).ToArray();
        EntityBaseCore deleted = Holder(1, RowState.Removed, Instance(1, below));

        foreach (var deletedFirst in new[] { true, false })
        {
            EntityBaseCore[] roots = deletedFirst ? [deleted, .. Rooted()] : [.. Rooted(), deleted];
            var check = () => GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true);

            if (refused)
            {
                check
                    .Should()
                    .Throw<InvalidOperationException>(id)
                    .WithMessage("*and 2 of them have changes*");
                continue;
            }

            var consistency = check.Should().NotThrow(id).Subject;
            instances
                .Select(consistency.IsUntracked)
                .Should()
                .Equal(instances.Select((_, index) => index == untracked), id);
        }

        // 変更の無い行は、変更のある根の下に置いて保存の範囲に入れる（複合主キーの親は、消す親と同じキーになるので名前だけの別の行の下）
        IEnumerable<EntityBaseCore> Rooted() =>
            key == "single"
                ? instances.Select(
                    (row, index) => WithChange(Holder(2, RowState.Unchanged, row), index)
                )
                : instances.Select(
                    (row, index) =>
                        (EntityBaseCore)WithChange(Holder(1, RowState.Unchanged, row), index)
                );

        ParentEntity WithChange(ParentEntity holder, int index)
        {
            holder.CodeChildren.Add(
                CodeChild(500 + index, holder.ParentId, $"c{index}", RowState.Updated)
            );
            return holder;
        }
    }

    /// <summary>
    /// 外部キーの綴りの行：行 Id・親のキー・子の外部キー・子の状態・断るか
    /// </summary>
    /// <remarks>
    /// 保存先の行（新しい行でない）の外部キーは、照合順序が等しいとみなす綴り（大文字小文字・末尾の半角の空白）の違いを同じ値と読む。
    /// 新しい行は保存先が等しいとみなした証拠が無いので、綴りまでそろえる。
    /// </remarks>
    public static TheoryData<string, string, string, RowState, bool> ForeignKeySpellingRows =>
        new()
        {
            { "foreign-key-spelling-case-unchanged", "ABC", "abc", RowState.Unchanged, false },
            { "foreign-key-spelling-case-updated", "ABC", "aBc", RowState.Updated, false },
            { "foreign-key-spelling-case-added", "ABC", "abc", RowState.Added, true },
            {
                "foreign-key-spelling-trailing-space-unchanged",
                "ABC",
                "ABC  ",
                RowState.Unchanged,
                false
            },
            {
                "foreign-key-spelling-trailing-space-of-parent",
                "ABC ",
                "ABC",
                RowState.Unchanged,
                false
            },
            {
                "foreign-key-spelling-case-and-trailing-space",
                "ABC",
                "abc ",
                RowState.Updated,
                false
            },
            { "foreign-key-spelling-trailing-space-added", "ABC", "ABC ", RowState.Added, true },
            { "foreign-key-spelling-leading-space", "ABC", " ABC", RowState.Unchanged, true },
            { "foreign-key-spelling-inner-space", "AB C", "AB  C", RowState.Unchanged, true },
            { "foreign-key-spelling-trailing-tab", "ABC", "ABC\t", RowState.Unchanged, true },
            { "foreign-key-spelling-other-value", "ABC", "ABD", RowState.Unchanged, true },
        };

    /// <summary>
    /// 保存先の子の外部キーは、照合順序だけで等しい綴りなら親を指すと読み、値は書き換えず、EF Core に見せない組として
    /// （親の一覧が持つ子・子の親参照が持つ親を）名指しする
    /// </summary>
    [Theory(DisplayName = "GraphConsistency: 外部キーの綴りの行（照合順序だけで等しい綴り）")]
    [MemberData(nameof(ForeignKeySpellingRows))]
    public void Pairs_AcceptASpellingOnlyTheCollationSeesAsEqual(
        string id,
        string parentCode,
        string childCode,
        RowState state,
        bool refused
    )
    {
        // 変更の無い根は保存が辿らないので、親参照の向きは変更のある子だけで組む
        foreach (
            var byReference in state == RowState.Unchanged ? new[] { false } : new[] { false, true }
        )
        {
            var kid = new CodeKidEntity
            {
                KidId = 1,
                ParentCode = childCode,
                RowState = state,
            };
            var parent = new CodeParentEntity { Code = parentCode, RowState = RowState.Updated };

            if (byReference)
            {
                kid.Parent = parent;
            }
            else
            {
                parent.Kids.Add(kid);
            }

            EntityBaseCore[] roots = byReference ? [parent, kid] : [parent];
            var check = () => GraphConsistency.Check(roots, cascadeSave: true, cascadeDelete: true);

            if (refused)
            {
                check
                    .Should()
                    .Throw<InvalidOperationException>(id)
                    .WithMessage(
                        $"*its ParentCode is '{childCode}' while CodeParentEntity.Code is*"
                    );
                continue;
            }

            var consistency = check.Should().NotThrow(id).Subject;
            FillAll(consistency, roots);
            kid.ParentCode.Should().Be(childCode, id);
            var (owner, navigation, held) = consistency
                .SpelledApart.Should()
                .ContainSingle(id)
                .Subject;
            owner.Should().BeSameAs(byReference ? kid : parent, id);
            navigation.Name.Should().Be(byReference ? "Parent" : "Kids", id);
            held.Should().BeSameAs(byReference ? parent : kid, id);
        }
    }

    /// <summary>
    /// 計画の手数は行の数に比例する（行の数を 4 倍にしても、計画が確保する量は 5 倍を超えない）
    /// </summary>
    /// <remarks>
    /// 時間は機械で変わるので、確保した量で見る。行の組ごとに矢印を持つか、行の数だけ全部を見直すと、4 倍の行で 16 倍になる。
    /// 形は、値を 1 つずつずらす行（根どうし・同じ親の下・深い 1 本の鎖）、同じ値を大勢が指す行（同じ親から移る行）、
    /// 輪になる行（端の行が先頭の値を取る回転）、消す行の値を 1 つずつ取る新しい行（どれも残る 1 行を指す）。
    /// </remarks>
    [Theory(DisplayName = "GraphSavePlan: 計画の手数は行の数に比例する")]
    [InlineData("roots")]
    [InlineData("children")]
    [InlineData("deep")]
    [InlineData("moving-away")]
    [InlineData("ring")]
    [InlineData("replaced")]
    public void Releases_WalkEachRowAFixedNumberOfTimes(string shape)
    {
        Measure(shape, 250);
        var few = Measure(shape, 250);
        var many = Measure(shape, 1000);

        many.Should()
            .BeLessThan(5 * few, $"{shape}: 250 行で {few} バイト、1000 行で {many} バイト");

        static long Measure(string shape, int count)
        {
            var rows = Enumerable
                .Range(1, count)
                .Select(id => Node(id, $"s{id + 1}", RowState.Updated))
                .ToArray();
            NodeEntity[] roots = rows;

            switch (shape)
            {
                case "children":
                    var parent = Node(count + 1, "parent", RowState.Unchanged);
                    parent.Below = [.. rows];
                    Array.ForEach(rows, row => row.AboveId = parent.NodeId);
                    roots = [parent];
                    break;
                case "deep":
                    for (var index = 1; index < count; index++)
                    {
                        rows[index].AboveId = rows[index - 1].NodeId;
                        rows[index - 1].Below = [rows[index]];
                    }

                    roots = [rows[0]];
                    break;
                case "moving-away":
                    Array.ForEach(rows, row => row.Name = $"s{row.NodeId}");
                    roots = [Node(count + 1, "gone", RowState.Removed), .. rows];
                    break;
                case "ring":
                    rows[^1].Name = "s1";
                    break;
                case "replaced":
                    Array.ForEach(rows, row => row.RowState = RowState.Removed);
                    roots =
                    [
                        .. rows,
                        .. rows.Select(row =>
                        {
                            var taker = Node(
                                count + 1 + row.NodeId,
                                $"s{row.NodeId}",
                                RowState.Added
                            );
                            taker.AboveId = count + 1;
                            return taker;
                        }),
                    ];
                    break;
            }

            var operations = PlannedSave.Ask(roots);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var stored = operations.StoredRowsToRead();

            foreach (var request in stored)
            {
                request.Values =
                [
                    .. request.Properties.Select(property =>
                        property.Name == nameof(NodeEntity.Name)
                            ? $"s{((NodeEntity)request.Row).NodeId}"
                            : (object?)(count + 1)
                    ),
                ];
            }

            operations.Arrange(stored);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            var order = operations.Operations.Select(operation => operation.Entity).ToList();

            if (shape == "replaced")
            {
                order.Should().HaveCount(2 * count);
                order
                    .Zip(order.Skip(1))
                    .Count(pair =>
                        pair.First.IsRemoved
                        && ((NodeEntity)pair.Second).Name == $"s{((NodeEntity)pair.First).NodeId}"
                    )
                    .Should()
                    .Be(count, "値を取る行は、手放す行のすぐ後ろに書く");
            }
            else if (shape is "moving-away" or "ring")
            {
                order.Should().Equal(shape == "ring" ? rows : [.. rows, roots[0]]);
            }
            else
            {
                order.Should().Equal(rows.Reverse(), "最後の行から逆の順に書く");
            }

            return allocated;
        }
    }

    /// <summary>
    /// 4 行までの木の全部の形 × 行の状態（更新・新しい）× 一意な値の受け渡しを総当たりし、正しい順が 1 つでもあれば計画がそれを
    /// 見つけることを確かめる。グラフの順のままで書ける保存は並びを変えず、どの計画も全部の行をちょうど 1 回書く
    /// </summary>
    /// <remarks>
    /// 判定役は製品の関数を呼ばない：順を、一意な値の表（同じ値を 2 行が持てない）と、新しい行の下の行はその行の後、という 2 つの
    /// 決まりで流し、計画の順が断られたときだけ全部の順（最大 4!）を試す。
    /// </remarks>
    [Theory(DisplayName = "GraphSavePlan: 小さい木の総当たり（正しい順が 1 つでもあれば見つける）")]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Releases_FindAnOrderWheneverOneExists(int count)
    {
        var permutations = Permutations([.. Enumerable.Range(0, count)]).ToArray();
        var cases = 0;
        var reordered = 0;
        var impossible = 0;

        foreach (var above in Shapes(count))
        {
            for (var added = 0; added < 1 << count; added++)
            {
                foreach (var takes in Handovers(count, added))
                {
                    cases++;
                    var nodes = Enumerable
                        .Range(0, count)
                        .Select(index =>
                            Node(
                                index + 1,
                                takes[index] < 0 ? $"free{index}" : $"s{takes[index]}",
                                IsAdded(index) ? RowState.Added : RowState.Updated
                            )
                        )
                        .ToArray();

                    for (var index = 0; index < count; index++)
                    {
                        if (above[index] >= 0)
                        {
                            nodes[index].AboveId = above[index] + 1;
                            nodes[above[index]].Below.Add(nodes[index]);
                        }
                    }

                    var roots = nodes.Where((_, index) => above[index] < 0).ToArray();
                    var walked = Walked(roots);
                    int[] planned =
                    [
                        .. PlannedSave
                            .OrderOf(roots, request => [$"s{((NodeEntity)request.Row).NodeId - 1}"])
                            .Select(row => ((NodeEntity)row).NodeId - 1),
                    ];
                    var label =
                        $"above=[{string.Join(',', above)}] added={added:b} takes=[{string.Join(',', takes)}] order=[{string.Join(',', planned)}]";

                    if (planned.Length != count || planned.Distinct().Count() != count)
                    {
                        Assert.Fail($"each row once: {label}");
                    }

                    if (Accepted(walked))
                    {
                        if (!planned.SequenceEqual(walked))
                        {
                            Assert.Fail($"the graph order fits: {label}");
                        }
                    }
                    else if (Accepted(planned))
                    {
                        reordered++;
                    }
                    else if (permutations.FirstOrDefault(Accepted) is { } fitting)
                    {
                        Assert.Fail($"[{string.Join(',', fitting)}] fits: {label}");
                    }
                    else
                    {
                        impossible++;
                    }

                    bool Accepted(IReadOnlyList<int> order)
                    {
                        var held = Enumerable
                            .Range(0, count)
                            .Select(index => IsAdded(index) ? null : $"s{index}")
                            .ToArray();
                        var written = new bool[count];

                        foreach (var row in order)
                        {
                            var name = nodes[row].Name;

                            if (
                                Enumerable
                                    .Range(0, count)
                                    .Any(other => other != row && held[other] == name)
                                || (above[row] >= 0 && IsAdded(above[row]) && !written[above[row]])
                            )
                            {
                                return false;
                            }

                            held[row] = name;
                            written[row] = true;
                        }

                        return true;
                    }
                }

                bool IsAdded(int index) => (added & (1 << index)) != 0;
            }
        }

        cases.Should().BeGreaterThan(0);
        reordered.Should().BeGreaterThan(0, "並べ替えて書ける保存を作っている");
        impossible.Should().BeGreaterThan(0, "どの順でも書けない保存（入れ替えなど）を作っている");

        // グラフの順（親が子より先の、深さ優先）
        static List<int> Walked(IEnumerable<NodeEntity> starts)
        {
            var order = new List<int>();

            foreach (var start in starts)
            {
                Walk(start);
            }

            return order;

            void Walk(NodeEntity node)
            {
                order.Add(node.NodeId - 1);
                node.Below.ForEach(Walk);
            }
        }

        // 行ごとの親（-1 は根。親は番号の小さい行）
        static IEnumerable<int[]> Shapes(int count) =>
            Enumerable
                .Range(0, count)
                .Aggregate(
                    (IEnumerable<int[]>)
                        [
                            [],
                        ],
                    (shapes, index) =>
                        shapes.SelectMany(shape =>
                            Enumerable
                                .Range(-1, index + 1)
                                .Select(parent => (int[])[.. shape, parent])
                        )
                );

        // 行ごとに取る値の持ち主（-1 は空いている値。2 行が同じ値を取らず、値の持ち主は保存先にある行）
        static IEnumerable<int[]> Handovers(int count, int added) =>
            Enumerable
                .Range(0, count)
                .Aggregate(
                    (IEnumerable<int[]>)
                        [
                            [],
                        ],
                    (handovers, _) =>
                        handovers.SelectMany(handover =>
                            Enumerable
                                .Range(-1, count + 1)
                                .Where(owner =>
                                    owner < 0
                                    || ((added & (1 << owner)) == 0 && !handover.Contains(owner))
                                )
                                .Select(owner => (int[])[.. handover, owner])
                        )
                );

        static IEnumerable<int[]> Permutations(int[] items) =>
            items.Length <= 1
                ? [items]
                : items.SelectMany(item =>
                    Permutations([.. items.Where(other => other != item)])
                        .Select(rest => (int[])[item, .. rest])
                );
    }
}
