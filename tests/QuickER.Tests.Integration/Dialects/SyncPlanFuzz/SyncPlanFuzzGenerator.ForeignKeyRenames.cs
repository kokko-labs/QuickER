using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、外す外部キーと作る外部キーが同じ定義を持つ変更の水準（乱数の列 <c>ForeignKeyRenameSeed</c>・網でだけ）
/// </summary>
/// <remarks>
/// <para>
/// 行 0 の部品の表 <c>fkr_c</c>（子）・<c>fkr_p</c>（親）の外部キーの名前を変え、作る側が計画から外れる理由を重ねる（どれも
/// <see cref="FuzzShape.ForeignKeyReplacement"/>）。片方だけが外れた計画は、外部キーを失うか、同じ定義の外部キーを 2 本にする。
/// </para>
/// <list type="bullet">
/// <item>形（<see cref="ForeignKeyRenameShape"/>）：1 本の改名・名前をずらす 2 本の改名・2 本の名前の入れ替え・同じ列の組の 2 本を 1 本へ・
/// 同じ列の組の 2 本の片方だけの改名。外部キーの名前を保存しない方言（SQLite）は、親のキーが揃わない 2 本の作り直しと、削除と作り直しの組。</item>
/// <item>作る側が外れる理由（<see cref="ForeignKeyRenameBlocker"/>）：無し・子の列の型・親の列の型・同じ同期が足す一意制約の名前・DB に残る
/// 一意制約の名前。</item>
/// <item>理由を掛ける外部キー（2 本の形で、2 本のどちらか）。</item>
/// <item>参照アクションも変わるか（参照アクションを変える方言だけ）。</item>
/// <item>目標の図での外部キーの並び。</item>
/// </list>
/// <para>
/// 種の 3 分の 2 は、部品の表の項目を選び方に依らず全部選ぶ（相手を前提にする形の、前提になる項目だけは選ばない）。差分の既定の選び方は削除を
/// 選ばず、両方を選ぶ選び方が少ないため。
/// </para>
/// <para>
/// 実 DB の種では作らない（引く回数は同じ）。種の指紋は実 DB の種で取るので変わらない。実 DB は期待の行 <c>plan-fk-replacement-*</c> の実 DB の段が
/// 受け持つ。外し足りない形・外しすぎの形（片方だけが計画に残る）は、静的な規則 W7 が見る。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>外す外部キーと作る外部キーの組の形</summary>
    private enum ForeignKeyRenameShape
    {
        /// <summary>1 本の名前だけを変える（<c>fkr_a(v)</c> → <c>fkr_n(v)</c>）</summary>
        Renamed,

        /// <summary>名前をずらす（<c>fkr_a(v)</c>・<c>fkr_b(w)</c> → <c>fkr_b(v)</c>・<c>fkr_n(w)</c>）</summary>
        Shifted,

        /// <summary>名前を入れ替える（<c>fkr_a(v)</c>・<c>fkr_b(w)</c> → <c>fkr_b(v)</c>・<c>fkr_a(w)</c>）</summary>
        Swapped,

        /// <summary>同じ列の組の 2 本を、別の名前の 1 本にする（<c>fkr_a(v)</c>・<c>fkr_b(v)</c> → <c>fkr_n(v)</c>）</summary>
        TwoToOne,

        /// <summary>同じ列の組の 2 本の、片方の名前だけを変える（<c>fkr_a(v)</c>・<c>fkr_b(v)</c> → <c>fkr_a(v)</c>・<c>fkr_n(v)</c>）</summary>
        OneOfTwo,

        /// <summary>
        /// 名前を保存しない方言：<c>fkr_p</c> への 1 本と <c>fkr_q</c> の一意制約への 1 本を両方とも作り直し、<c>fkr_q</c> の主キーをその列へ移して
        /// 一意制約を外す
        /// </summary>
        RebuiltPair,

        /// <summary>名前を保存しない方言：<see cref="RebuiltPair"/> の、<c>fkr_p</c> への 1 本を目標の図で消す形</summary>
        DroppedAndRebuilt,
    }

    /// <summary>作る側の外部キーが計画から外れる理由</summary>
    private enum ForeignKeyRenameBlocker
    {
        /// <summary>無し（組の両方が計画に残る）</summary>
        None,

        /// <summary>子の列の型が親と食い違う</summary>
        ChildType,

        /// <summary>親の列の型が子と食い違う</summary>
        ParentType,

        /// <summary>同じ同期が足す一意制約が、作る外部キーの名前を使う</summary>
        NameTaken,

        /// <summary>DB の一意制約が作る外部キーの名前を持ち、その削除を選ばない</summary>
        NameHeld,
    }

    private const string ForeignKeyRenameChild = "fkr_c";
    private const string ForeignKeyRenameParent = "fkr_p";
    private const string ForeignKeyRenameOtherParent = "fkr_q";

    /// <summary>この種で組む形（組まない種は null）</summary>
    private sealed record ForeignKeyRenameForm(
        ForeignKeyRenameShape Shape,
        ForeignKeyRenameBlocker Blocker,
        bool BlocksSecond,
        bool ChangesAction,
        bool Reversed,
        bool ForcesSelection
    )
    {
        /// <summary>DB の外部キー（名前・子の列）</summary>
        public IReadOnlyList<(string Name, string Column)> Live =>
            Shape switch
            {
                ForeignKeyRenameShape.Renamed => [("fkr_a", "v")],
                ForeignKeyRenameShape.Shifted or ForeignKeyRenameShape.Swapped =>
                [
                    ("fkr_a", "v"),
                    ("fkr_b", "w"),
                ],
                _ => [("fkr_a", "v"), ("fkr_b", "v")],
            };

        /// <summary>目標の図の外部キー（名前・子の列。名前を保存しない方言の形は使わない）</summary>
        public IReadOnlyList<(string Name, string Column)> Target =>
            Shape switch
            {
                ForeignKeyRenameShape.Shifted => [("fkr_b", "v"), ("fkr_n", "w")],
                ForeignKeyRenameShape.Swapped => [("fkr_b", "v"), ("fkr_a", "w")],
                ForeignKeyRenameShape.OneOfTwo => [("fkr_a", "v"), ("fkr_n", "v")],
                _ => [("fkr_n", "v")],
            };

        /// <summary>理由を掛ける、目標の図の外部キー</summary>
        public (string Name, string Column) Blocked =>
            Target[BlocksSecond || Shape == ForeignKeyRenameShape.OneOfTwo ? Target.Count - 1 : 0];

        /// <summary>名前を保存しない方言の形か（2 本が別の親を参照する）</summary>
        public bool UsesTwoParents =>
            Shape is ForeignKeyRenameShape.RebuiltPair or ForeignKeyRenameShape.DroppedAndRebuilt;
    }

    private ForeignKeyRenameForm? _foreignKeyRename;

    /// <summary>目標の図へ変更を当てたか（選び方を決める段が読む）</summary>
    private bool _appliesForeignKeyRename;

    /// <summary>
    /// 外す外部キーと作る外部キーの組の水準の乱数の列の種（<see cref="DiagramNameSeed"/> から決定的に作る）
    /// </summary>
    /// <remarks>既存の 16 本の列と分けて、それらの引き方を変えない。</remarks>
    private static int ForeignKeyRenameSeed(int seed) =>
        (int)(unchecked((uint)DiagramNameSeed(seed) * 2246822519u) ^ 0x0F4E1A3Eu) & int.MaxValue;

    /// <summary>DB 側の図：種の 6 分の 1 で形を決め（網でだけ）、部品の表と外部キーを置く</summary>
    private void AddForeignKeyRenameLive(FuzzLiveSchema live)
    {
        if (foreignKeyRenameRng is null)
        {
            return;
        }

        // 引く回数は種・方言・実 DB かに依らず同じ
        var pick = foreignKeyRenameRng.Next(6);
        var shape = foreignKeyRenameRng.Next(5);
        var blocker = (ForeignKeyRenameBlocker)foreignKeyRenameRng.Next(5);
        var blocksSecond = foreignKeyRenameRng.Next(2) == 0;
        var changesAction = foreignKeyRenameRng.Next(2) == 0;
        var reversed = foreignKeyRenameRng.Next(2) == 0;
        var forcesSelection = foreignKeyRenameRng.Next(3) != 0;

        if (
            pick != 0
            || realDatabase
            || live.Diagram.Entities.Any(e =>
                e.TableName.StartsWith("fkr_", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            return;
        }

        var form = new ForeignKeyRenameForm(
            PickForeignKeyRenameShape(shape),
            blocker,
            blocksSecond,
            changesAction && dialect.AllowCascade,
            reversed,
            forcesSelection
        );
        _foreignKeyRename = form;

        var parent = NewHeldNamePart(live, ForeignKeyRenameParent, primaryKey: true);
        var child = NewHeldNamePart(live, ForeignKeyRenameChild, primaryKey: true);
        AddColumn(live, child, "w", FuzzTypeKind.Int, 0, false, r => Int(r));
        AddColumn(live, child, "x", FuzzTypeKind.Int, 0, false, r => Int(r));

        if (form.UsesTwoParents)
        {
            // 主キー v・一意制約 (id) の表。目標の図は主キーを id へ移し、一意制約を外す
            var other = NewHeldNamePart(live, ForeignKeyRenameOtherParent, primaryKey: false);
            SetPrimaryKey(other, [other.Columns[1]]);
            AddDiagramNameUnique(other, "fkr_uq", "id");
            AddForeignKeyRename(live.Diagram.Relationships, parent, child, "fkr_a", "v");
            AddForeignKeyRename(live.Diagram.Relationships, other, child, "fkr_b", "v");
            return;
        }

        foreach (var (name, column) in form.Live)
        {
            AddForeignKeyRename(live.Diagram.Relationships, parent, child, name, column);
        }

        if (form.Blocker == ForeignKeyRenameBlocker.NameHeld)
        {
            AddDiagramNameUnique(child, HeldUniqueName(form), "x");
        }
    }

    /// <summary>方言が DB に作れる形を選ぶ（同じ列の組の 2 本を持てない方言は、1 本の改名へ寄せる）</summary>
    private ForeignKeyRenameShape PickForeignKeyRenameShape(int shape)
    {
        if (!dialect.Provider.GetSyncCapabilities(null).PersistsForeignKeyConstraintNames)
        {
            return shape % 2 == 0
                ? ForeignKeyRenameShape.RebuiltPair
                : ForeignKeyRenameShape.DroppedAndRebuilt;
        }

        var picked = (ForeignKeyRenameShape)shape;

        return
            picked is ForeignKeyRenameShape.TwoToOne or ForeignKeyRenameShape.OneOfTwo
            && !dialect.AllowDuplicateForeignKeys
            ? ForeignKeyRenameShape.Renamed
            : picked;
    }

    /// <summary>
    /// DB の一意制約が持つ、作る外部キーの名前（作る名前を DB の外部キーも持つ形〔入れ替え・ずらす改名の片方〕は、DB の中で名前が重なるので
    /// 別の名前にする＝作る側が外れない）
    /// </summary>
    private static string HeldUniqueName(ForeignKeyRenameForm form) =>
        form.Live.Any(k => k.Name == form.Blocked.Name) ? "fkr_free" : form.Blocked.Name;

    /// <summary>目標の図：外部キーの名前を変え、作る側が外れる理由を足す（本流の変更が部品の表を変えていたら加えない）</summary>
    private void ApplyForeignKeyRenameLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (
            _foreignKeyRename is not { } form
            || UnchangedForeignKeyRenamePart(ForeignKeyRenameChild) is not { } child
            || UnchangedForeignKeyRenamePart(ForeignKeyRenameParent) is not { } parent
        )
        {
            return;
        }

        if (form.UsesTwoParents)
        {
            if (UnchangedForeignKeyRenamePart(ForeignKeyRenameOtherParent) is not { } other)
            {
                return;
            }

            ApplyRebuiltPair(form, other, child, relationships);
        }
        else
        {
            ApplyForeignKeyNames(form, parent, child, relationships);
            ApplyForeignKeyRenameBlocker(form, parent, child, relationships);
        }

        _appliesForeignKeyRename = true;
        live.Shapes.Add(FuzzShape.ForeignKeyReplacement);

        // 部品の表が DB 側と同じ列・主キー・一意制約・外部キーのままなら、その表
        Entity? UnchangedForeignKeyRenamePart(string name)
        {
            var before = FindTable(live.Diagram.Entities, name)!;

            return
                FindTable(entities, name) is { } table
                && IsUnchangedHeldNamePart(
                    table,
                    before,
                    relationships,
                    live.Diagram.Relationships.Count(r =>
                        r.SourceEntityId == before.Id || r.TargetEntityId == before.Id
                    )
                )
                && ForeignKeyTexts(table, relationships)
                    .SequenceEqual(ForeignKeyTexts(before, live.Diagram.Relationships))
                ? table
                : null;
        }
    }

    /// <summary>子の表の外部キーを、目標の図の名前と列で置き直す</summary>
    private void ApplyForeignKeyNames(
        ForeignKeyRenameForm form,
        Entity parent,
        Entity child,
        List<Relationship> relationships
    )
    {
        relationships.RemoveAll(r => r.TargetEntityId == child.Id);

        foreach (var (name, column) in form.Reversed ? form.Target.Reverse() : form.Target)
        {
            AddForeignKeyRename(relationships, parent, child, name, column);

            if (form.ChangesAction)
            {
                relationships[^1].OnDelete = ForeignKeyReferentialAction.Cascade;
            }

            Mutations.Add($"retarget fk {child.TableName}.{column} -> {parent.TableName} ({name})");
        }
    }

    /// <summary>作る側の外部キーが計画から外れる理由を、目標の図へ足す</summary>
    private void ApplyForeignKeyRenameBlocker(
        ForeignKeyRenameForm form,
        Entity parent,
        Entity child,
        List<Relationship> relationships
    )
    {
        switch (form.Blocker)
        {
            case ForeignKeyRenameBlocker.ChildType:
                WidenForeignKeyRenameColumn(child, form.Blocked.Column);
                break;
            case ForeignKeyRenameBlocker.ParentType:
                WidenForeignKeyRenameColumn(parent, "id");
                break;
            case ForeignKeyRenameBlocker.NameTaken:
                AddDiagramNameUnique(child, form.Blocked.Name, "x");
                Mutations.Add($"add unique {child.TableName}(x) named");
                break;
            case ForeignKeyRenameBlocker.NameHeld:
                child.UniqueConstraints.Clear();
                Mutations.Add($"drop unique {child.TableName} {HeldUniqueName(form)}");
                break;
        }

        void WidenForeignKeyRenameColumn(Entity table, string name)
        {
            var column = table.Columns.Single(c => c.Name == name);
            column.DataType = dialect.TypeName(FuzzTypeKind.BigInt, 0);
            Mutations.Add(
                $"alter type {table.TableName}.{name} -> {column.DataType}{TypeTag(FuzzTypeKind.BigInt, 0)}"
            );
        }
    }

    /// <summary>名前を保存しない方言の形：2 本を作り直し（片方は消し）、2 つ目の親の主キーを参照する列へ移して一意制約を外す</summary>
    private void ApplyRebuiltPair(
        ForeignKeyRenameForm form,
        Entity other,
        Entity child,
        List<Relationship> relationships
    )
    {
        var pair = relationships.Where(r => r.TargetEntityId == child.Id).ToList();

        if (form.Reversed)
        {
            relationships.RemoveAll(pair.Contains);
            pair.Reverse();
            relationships.AddRange(pair);
        }

        foreach (var foreignKey in pair)
        {
            var parentName = foreignKey.SourceEntityId == other.Id ? "fkr_q" : "fkr_p";

            if (
                form.Shape == ForeignKeyRenameShape.DroppedAndRebuilt
                && foreignKey.SourceEntityId != other.Id
            )
            {
                relationships.Remove(foreignKey);
                Mutations.Add(
                    $"drop fk {child.TableName} -> {parentName} ({foreignKey.ConstraintName})"
                );
                continue;
            }

            foreignKey.OnDelete = ForeignKeyReferentialAction.Cascade;
            Mutations.Add($"fk action {child.TableName} -> {parentName} ON DELETE Cascade");
        }

        if (form.Blocker != ForeignKeyRenameBlocker.None)
        {
            SetPrimaryKey(other, [other.Columns[0]]);
            other.UniqueConstraints.Clear();
            Mutations.Add($"move pk {other.TableName} -> id{ReferencingTag(other, relationships)}");
            Mutations.Add($"drop unique {other.TableName} fkr_uq");
        }
    }

    /// <summary>部品の表の外部キーを足す（親の列は id）</summary>
    private static void AddForeignKeyRename(
        List<Relationship> relationships,
        Entity parent,
        Entity child,
        string name,
        string column
    )
    {
        var childColumn = child.Columns.Single(c => c.Name == column);
        childColumn.IsForeignKey = true;
        relationships.Add(
            NewRelationship(parent, child, [(parent.Columns[0], childColumn)], name: name)
        );
    }

    /// <summary>
    /// 部品の表の項目を全部選び、作る側の外部キーの前提になる項目（DB に残る一意制約の削除・2 つ目の親の主キーの変更）だけを選ばない
    /// （乱数を引かない）
    /// </summary>
    private void SelectForeignKeyRename(IReadOnlyList<SchemaDiffItem> items)
    {
        if (!_appliesForeignKeyRename || _foreignKeyRename is not { ForcesSelection: true } form)
        {
            return;
        }

        foreach (
            var item in items.Where(i =>
                i.IsSelectable && i.TableName.StartsWith("fkr_", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            item.IsSelected = item.Kind switch
            {
                SchemaDiffKind.DropUniqueConstraint => form.Blocker
                    != ForeignKeyRenameBlocker.NameHeld
                    || form.UsesTwoParents,
                SchemaDiffKind.AlterPrimaryKey => false,
                _ => true,
            };
        }
    }
}
