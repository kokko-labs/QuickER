using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、外す一意制約と作る一意制約が同じ列の集合を持つ変更の水準（乱数の列 <c>UniqueRenameSeed</c>・網でだけ）
/// </summary>
/// <remarks>
/// <para>
/// 行 0 の部品の表 <c>uqr_c</c> の一意制約の名前をずらし、作る側が計画から外れる理由を重ねる（どれも <see cref="FuzzShape.UniqueReplacement"/>）。
/// 古い名前の一意制約は別の列へ作り直しになるので、作る側だけが外れた計画は、元の列の一意性を失う。
/// </para>
/// <list type="bullet">
/// <item>形（<see cref="UniqueRenameShape"/>）：1 本をずらす・2 本の鎖・列の並びも変える・同じ列の 2 本を両方とも外す・主キーが同じ列を覆う・
/// 主キーを一意制約へ替える・一意制約を主キーへ替える・主キーと一意制約の列を入れ替える</item>
/// <item>理由（<see cref="UniqueRenameBlocker"/>）：無し・別の表に足す一意制約・別の表の残る一意制約・同じ表の残る外部キーが、作る側の名前を持つ。
/// 一意制約を主キーへ替える形では、残る制約が既定の主キー名を持つか、新しい主キーの列が計算列</item>
/// <item>既定の主キー名の取り合い（<c>UsesDefaultKeyName</c>）：主キーを一意制約へ替える形と入れ替える形の半分で、DB の主キーが既定名でない名前を持ち、
/// 別の表に既定の主キー名の一意制約を足す。主キーの変更が後から外れると、その名前は空いたまま残る（外しすぎは静的な規則 W5 が見る）</item>
/// </list>
/// <para>
/// 種の 3 分の 2 は、部品の表の項目を選び方に依らず全部選ぶ（名前を持つ制約の削除と、主キーが同じ列を覆う形の主キーの変更だけは選ばない）。
/// 差分の既定の選び方は作り直しと削除を選ばないため。
/// </para>
/// <para>
/// 一意制約の名前を保存しない方言（SQLite）では、差分が名前を見ず列の集合だけで組むので、外す側と作る側の組が差分に出ない。作らない。
/// </para>
/// <para>
/// 実 DB の種では作らない（引く回数は同じ）。種の指紋は実 DB の種で取るので変わらない。実 DB は期待の行 <c>plan-unique-replacement-*</c> の
/// 実 DB の段が受け持つ。一意性を失う形・外しすぎの形は、静的な規則 W8 が見る。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>外す一意制約と作る一意制約の組の形</summary>
    private enum UniqueRenameShape
    {
        /// <summary>名前をずらす（<c>uqr_a(v)</c> → <c>uqr_a(w)</c>・<c>uqr_n(v)</c>）</summary>
        Shifted,

        /// <summary>2 本の名前をずらす（<c>uqr_a(v)</c>・<c>uqr_b(w)</c> → <c>uqr_a(w)</c>・<c>uqr_b(x)</c>・<c>uqr_n(v)</c>）</summary>
        Chained,

        /// <summary>ずらした先の列の並びも変える（<c>uqr_a(v, w)</c> → <c>uqr_a(x)</c>・<c>uqr_n(w, v)</c>）</summary>
        Reordered,

        /// <summary>同じ列の 2 本を両方ともほかの列へ移す（<c>uqr_a(v)</c>・<c>uqr_b(v)</c> → <c>uqr_a(w)</c>・<c>uqr_b(x)</c>・<c>uqr_n(v)</c>）</summary>
        Twins,

        /// <summary>主キーと同じ列（<c>uqr_a(id)</c> → <c>uqr_a(w)</c>・<c>uqr_n(id)</c>。主キーを v へ移す変更は選ばない）</summary>
        PrimaryKeyCovered,

        /// <summary>主キーを一意制約へ替える（主キー id → 主キー v・<c>uqr_n(id)</c>）</summary>
        KeyToUnique,

        /// <summary>一意制約を主キーへ替える（主キー id・<c>uqr_a(v)</c> → 主キー v）</summary>
        UniqueToKey,

        /// <summary>主キーと一意制約の列を入れ替える（主キー id・<c>uqr_a(v)</c> → 主キー v・<c>uqr_n(id)</c>）</summary>
        KeyAndUniqueSwapped,
    }

    /// <summary>作る側の一意制約が計画から外れる理由</summary>
    private enum UniqueRenameBlocker
    {
        /// <summary>無し（組の両方が計画に残る）</summary>
        None,

        /// <summary>
        /// 同じ同期が別の表に足す一意制約が、同じ名前を使う。一意制約を主キーへ替える形では、新しい主キーの列が計算列（主キーを作る文は
        /// 一意制約を作る文より先に流れるので、名前は主キーが取る）
        /// </summary>
        NameTaken,

        /// <summary>別の表の一意制約が名前を持ち、その削除を選ばない</summary>
        HeldByUnique,

        /// <summary>同じ表の外部キーが名前を持ち、その削除を選ばない</summary>
        HeldByForeignKey,
    }

    private const string UniqueRenameTable = "uqr_c";

    /// <summary>作る側の名前を持つ物を置く表（同じ同期が作る名前の重なりは、表の名前の順で先のほうが残る）</summary>
    private const string UniqueRenameOther = "uqr_base";
    private const string UniqueRenameCreated = "uqr_n";

    /// <summary>この種で組む形（組まない種は null）</summary>
    private sealed record UniqueRenameForm(
        UniqueRenameShape Shape,
        UniqueRenameBlocker Blocker,
        bool Reversed,
        bool ForcesSelection,
        bool UsesDefaultKeyName
    )
    {
        /// <summary>DB の一意制約（名前・列）</summary>
        public IReadOnlyList<(string Name, string[] Columns)> Live =>
            Shape switch
            {
                UniqueRenameShape.Chained => [("uqr_a", ["v"]), ("uqr_b", ["w"])],
                UniqueRenameShape.Reordered => [("uqr_a", ["v", "w"])],
                UniqueRenameShape.Twins => [("uqr_a", ["v"]), ("uqr_b", ["v"])],
                UniqueRenameShape.PrimaryKeyCovered => [("uqr_a", ["id"])],
                UniqueRenameShape.KeyToUnique => [],
                _ => [("uqr_a", ["v"])],
            };

        /// <summary>目標の図の一意制約（名前・列）</summary>
        public IReadOnlyList<(string Name, string[] Columns)> Target =>
            Shape switch
            {
                UniqueRenameShape.Chained or UniqueRenameShape.Twins =>
                [
                    ("uqr_a", ["w"]),
                    ("uqr_b", ["x"]),
                    (UniqueRenameCreated, ["v"]),
                ],
                UniqueRenameShape.Reordered =>
                [
                    ("uqr_a", ["x"]),
                    (UniqueRenameCreated, ["w", "v"]),
                ],
                UniqueRenameShape.PrimaryKeyCovered =>
                [
                    ("uqr_a", ["w"]),
                    (UniqueRenameCreated, ["id"]),
                ],
                UniqueRenameShape.KeyToUnique or UniqueRenameShape.KeyAndUniqueSwapped =>
                [
                    (UniqueRenameCreated, ["id"]),
                ],
                UniqueRenameShape.UniqueToKey => [],
                _ => [("uqr_a", ["w"]), (UniqueRenameCreated, ["v"])],
            };

        /// <summary>目標の図で主キーを v へ移すか</summary>
        public bool MovesPrimaryKey =>
            Shape
                is UniqueRenameShape.PrimaryKeyCovered
                    or UniqueRenameShape.KeyToUnique
                    or UniqueRenameShape.UniqueToKey
                    or UniqueRenameShape.KeyAndUniqueSwapped;

        /// <summary>新しい主キーの列 v を計算列にするか</summary>
        public bool ComputesNewKey =>
            Shape == UniqueRenameShape.UniqueToKey && Blocker == UniqueRenameBlocker.NameTaken;
    }

    private UniqueRenameForm? _uniqueRename;

    /// <summary>部品の表の既定の主キー名</summary>
    private string UniqueRenameDefaultKeyName =>
        ConstraintNames.PrimaryKey(
            UniqueRenameTable,
            dialect.Provider.GetSyncCapabilities(null).IdentifierLengthLimit
        );

    /// <summary>作る側の制約の名前（一意制約を主キーへ替える形は、部品の表の既定の主キー名）</summary>
    private string UniqueRenameHeldName(UniqueRenameForm form) =>
        form.Shape == UniqueRenameShape.UniqueToKey
            ? UniqueRenameDefaultKeyName
            : UniqueRenameCreated;

    /// <summary>目標の図へ変更を当てたか（選び方を決める段が読む）</summary>
    private bool _appliesUniqueRename;

    /// <summary>
    /// 外す一意制約と作る一意制約の組の水準の乱数の列の種（<see cref="ForeignKeyRenameSeed"/> から決定的に作る）
    /// </summary>
    /// <remarks>既存の 17 本の列と分けて、それらの引き方を変えない。</remarks>
    private static int UniqueRenameSeed(int seed) =>
        (int)(unchecked((uint)ForeignKeyRenameSeed(seed) * 2654435761u) ^ 0x15A9E7C3u)
        & int.MaxValue;

    /// <summary>DB 側の図：種の 6 分の 1 で形を決め（網でだけ）、部品の表と一意制約を置く</summary>
    private void AddUniqueRenameLive(FuzzLiveSchema live)
    {
        if (uniqueRenameRng is null)
        {
            return;
        }

        // 引く回数は種・方言・実 DB かに依らず同じ
        var pick = uniqueRenameRng.Next(6);
        var shape = (UniqueRenameShape)uniqueRenameRng.Next(8);
        var blocker = (UniqueRenameBlocker)uniqueRenameRng.Next(4);
        var reversed = uniqueRenameRng.Next(2) == 0;
        var forcesSelection = uniqueRenameRng.Next(3) != 0;
        var usesDefaultKeyName = uniqueRenameRng.Next(2) == 0;

        if (
            pick != 0
            || realDatabase
            || dialect.PlansTableRebuilds
            || live.Diagram.Entities.Any(e =>
                e.TableName.StartsWith("uqr_", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            return;
        }

        // 同じ列の一意制約を 2 つ持てない方言と、主キーと同じ列の一意制約を持てない方言は、1 本をずらす形へ寄せる
        if (
            shape == UniqueRenameShape.Twins && !dialect.AllowDuplicateUniqueConstraints
            || shape == UniqueRenameShape.PrimaryKeyCovered
                && !dialect.Provider.GetSyncCapabilities(null).SupportsUniqueConstraintOnPrimaryKey
        )
        {
            shape = UniqueRenameShape.Shifted;
        }

        var form = new UniqueRenameForm(
            shape,
            blocker,
            reversed,
            forcesSelection,
            usesDefaultKeyName
                && shape is UniqueRenameShape.KeyToUnique or UniqueRenameShape.KeyAndUniqueSwapped
        );
        _uniqueRename = form;

        var table = NewHeldNamePart(live, UniqueRenameTable, primaryKey: true);
        AddColumn(live, table, "w", FuzzTypeKind.Int, 0, false, r => Int(r));
        AddColumn(live, table, "x", FuzzTypeKind.Int, 0, false, r => Int(r));
        AddColumn(live, table, "y", FuzzTypeKind.Int, 0, false, r => Int(r));
        var other = NewHeldNamePart(live, UniqueRenameOther, primaryKey: true);

        // 計算列の印は図にだけ付ける（本流の計算列のように列の情報へ付けると、網が取込の結果として同じ列をもう 1 本足す）
        if (form.ComputesNewKey)
        {
            var key = table.Columns.Single(c => c.Name == "v");
            key.IsComputed = true;
            key.IsNullable = true;
        }

        foreach (var (name, columns) in form.Live)
        {
            AddDiagramNameUnique(table, name, columns);
        }

        // 既定の主キー名はほかの制約が持つ（か、同じ同期が別の表に足す）ので、DB の今の主キーは別の名前を持つ
        if (form.Shape == UniqueRenameShape.UniqueToKey || form.UsesDefaultKeyName)
        {
            live.PrimaryKeyNames[UniqueRenameTable] = "uqr_key";
        }

        switch (form.Blocker)
        {
            case UniqueRenameBlocker.HeldByUnique:
                AddDiagramNameUnique(other, UniqueRenameHeldName(form), "v");
                break;
            case UniqueRenameBlocker.HeldByForeignKey:
                AddForeignKeyRename(
                    live.Diagram.Relationships,
                    other,
                    table,
                    UniqueRenameHeldName(form),
                    "y"
                );
                break;
        }
    }

    /// <summary>目標の図：一意制約の名前をずらし、作る側が外れる理由を足す（本流の変更が部品の表を変えていたら加えない）</summary>
    private void ApplyUniqueRenameLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (
            _uniqueRename is not { } form
            || UnchangedUniqueRenamePart(UniqueRenameTable) is not { } table
            || UnchangedUniqueRenamePart(UniqueRenameOther) is not { } other
        )
        {
            return;
        }

        table.UniqueConstraints.Clear();

        foreach (var (name, columns) in form.Reversed ? form.Target.Reverse() : form.Target)
        {
            AddDiagramNameUnique(table, name, columns);
            Mutations.Add(
                name == UniqueRenameCreated
                    ? $"add unique {table.TableName}({string.Join(", ", columns)}) named"
                    : $"change unique {table.TableName} {name} -> ({string.Join(", ", columns)})"
            );
        }

        foreach (
            var (name, _) in form.Live.Where(old => form.Target.All(kept => kept.Name != old.Name))
        )
        {
            Mutations.Add($"drop unique {table.TableName} {name}");
        }

        if (form.MovesPrimaryKey)
        {
            SetPrimaryKey(table, [table.Columns.Single(c => c.Name == "v")]);
            Mutations.Add($"move pk {table.TableName} -> v{ReferencingTag(table, relationships)}");
        }

        switch (form.Blocker)
        {
            case UniqueRenameBlocker.NameTaken when !form.ComputesNewKey:
                AddDiagramNameUnique(other, UniqueRenameCreated, "v");
                Mutations.Add($"add unique {other.TableName}(v) named");
                break;
            case UniqueRenameBlocker.HeldByUnique:
                other.UniqueConstraints.Clear();
                Mutations.Add($"drop unique {other.TableName} {UniqueRenameHeldName(form)}");
                break;
            case UniqueRenameBlocker.HeldByForeignKey:
                relationships.RemoveAll(r => r.TargetEntityId == table.Id);
                Mutations.Add(
                    $"drop fk {table.TableName} -> {other.TableName} ({UniqueRenameHeldName(form)})"
                );
                break;
        }

        if (form.UsesDefaultKeyName)
        {
            AddDiagramNameUnique(other, UniqueRenameDefaultKeyName, "id", "v");
            Mutations.Add($"add unique {other.TableName}(id, v) named as the default pk");
        }

        _appliesUniqueRename = true;
        live.Shapes.Add(FuzzShape.UniqueReplacement);

        if (form.MovesPrimaryKey && form.Shape != UniqueRenameShape.PrimaryKeyCovered)
        {
            live.Shapes.Add(FuzzShape.PrimaryKeyReplacement);
        }

        // 部品の表が DB 側と同じ列・主キー・一意制約・外部キーのままなら、その表
        Entity? UnchangedUniqueRenamePart(string name)
        {
            var before = FindTable(live.Diagram.Entities, name)!;

            return
                FindTable(entities, name) is { } part
                && IsUnchangedHeldNamePart(
                    part,
                    before,
                    relationships,
                    live.Diagram.Relationships.Count(r =>
                        r.SourceEntityId == before.Id || r.TargetEntityId == before.Id
                    )
                )
                && ForeignKeyTexts(part, relationships)
                    .SequenceEqual(ForeignKeyTexts(before, live.Diagram.Relationships))
                ? part
                : null;
        }
    }

    /// <summary>
    /// 部品の表の項目を全部選び、作る側の名前を持つ制約の削除と、主キーが同じ列を覆う形の主キーの変更だけを選ばない（乱数を引かない）
    /// </summary>
    private void SelectUniqueRename(IReadOnlyList<SchemaDiffItem> items)
    {
        if (!_appliesUniqueRename || _uniqueRename is not { ForcesSelection: true } form)
        {
            return;
        }

        foreach (
            var item in items.Where(i =>
                i.IsSelectable && i.TableName.StartsWith("uqr_", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            item.IsSelected = item.Kind switch
            {
                SchemaDiffKind.DropUniqueConstraint => item.UniqueConstraintName
                    != UniqueRenameHeldName(form),
                SchemaDiffKind.AlterPrimaryKey => form.Shape != UniqueRenameShape.PrimaryKeyCovered,
                SchemaDiffKind.DropForeignKey => false,
                _ => true,
            };
        }
    }
}
