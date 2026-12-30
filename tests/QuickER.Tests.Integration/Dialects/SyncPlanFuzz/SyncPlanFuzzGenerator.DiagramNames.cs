using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、目標の図の中の制約名の重なりの水準（乱数の列 <c>DiagramNameSeed</c>・網でだけ）
/// </summary>
/// <remarks>
/// <para>
/// 同じ同期が作る制約 2 つの名前の関係を、5 つの因子の組で作る（どれも <see cref="FuzzShape.DiagramConstraintName"/>）。
/// </para>
/// <list type="bullet">
/// <item>作る側の種類（<see cref="DiagramNameMaker"/>）を 2 つ：足す表の既定の主キー・足す表の一意制約・主キーの付与・主キーの列の型の変更
/// （SQL Server は主キーを別名のまま付け直す）・一意制約と外部キーの追加・作り直し（名前が同じままの形と、外部キーの名前が変わる形）・
/// 一意制約の名前だけの変更。</item>
/// <item>2 つを同じ表に置くか。</item>
/// <item>名前の関係（<see cref="HeldNameRelation"/>）。</item>
/// <item>目標の図での 2 つの表の順（外す側の決まりは図の並びに依らない）。</item>
/// <item>外部キーの列を先頭に持つキーがあるか（MySQL は、あれば外部キーと同じ名前の索引を作らないので、同じ名前の一意制約を受ける）。</item>
/// </list>
/// <para>
/// 作らない形：(1) DB の中で名前が重なる組（名前が同じままの作り直しどうし）。(2) 既定の主キー名どうしの大文字小文字だけ違う組（表名の大小が違う
/// 組になり、表名を小文字へ畳む関係 N2 が名前の関係まで変える）。(3) 足す表と DB の表の部品を同じ表に置く組（足す表の部品へ寄せる）。
/// </para>
/// <para>
/// 実 DB の種では作らない（引く回数は同じ）。種の指紋は実 DB の種で取るので変わらない。実 DB は期待の行
/// <c>plan-diagram-constraint-name-*</c> の実 DB の段が受け持つ。外し足りない形は静的な規則 R4 が、外しすぎは W5 が見る。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>名前を持つ制約を作る変更の種類</summary>
    private enum DiagramNameMaker
    {
        /// <summary>表の追加（既定の主キー名）</summary>
        TablePrimaryKey,

        /// <summary>表の追加（名前つきの一意制約）</summary>
        TableUniqueConstraint,

        /// <summary>DB の主キーの無い表への主キーの付与（既定の主キー名）</summary>
        PrimaryKey,

        /// <summary>別名の主キーを持つ表の、主キーの列の型の変更（SQL Server は主キーを別名のまま付け直す。どの方言も新しい名前を作らない）</summary>
        ReaddedPrimaryKey,

        /// <summary>一意制約の追加</summary>
        UniqueConstraint,

        /// <summary>一意制約の作り直し（名前は同じまま、列を替える）</summary>
        RebuiltUniqueConstraint,

        /// <summary>一意制約の名前だけの変更（差分は名前を比べないので、名前を作らない側）</summary>
        RenamedUniqueConstraint,

        /// <summary>外部キーの追加</summary>
        ForeignKey,

        /// <summary>外部キーの作り直し（名前は同じまま、子の列を替える）</summary>
        RebuiltForeignKey,

        /// <summary>外部キーの作り直し（名前を変える）</summary>
        RenamedForeignKey,
    }

    /// <summary>作る側 1 つ（変更の種類・置く表・作る名前）</summary>
    private sealed record DiagramNamePart(DiagramNameMaker Maker, string Table, string Name);

    /// <summary>この種で組む形（組まない種は null）</summary>
    private sealed record DiagramNameForm(
        DiagramNamePart First,
        DiagramNamePart Second,
        bool Reversed,
        bool Indexed
    );

    private DiagramNameForm? _diagramName;

    /// <summary>
    /// 目標の図の中の制約名の重なりの水準の乱数の列の種（<see cref="HeldNameSeed"/> から決定的に作る）
    /// </summary>
    /// <remarks>既存の 15 本の列と分けて、それらの引き方を変えない。</remarks>
    private static int DiagramNameSeed(int seed) =>
        (int)(unchecked((uint)HeldNameSeed(seed) * 2654435761u) ^ 0x0D1A6A3Eu) & int.MaxValue;

    /// <summary>既定の主キー名を作る側か</summary>
    private static bool MakesDefaultPrimaryKeyName(DiagramNameMaker maker) =>
        maker
            is DiagramNameMaker.TablePrimaryKey
                or DiagramNameMaker.PrimaryKey
                or DiagramNameMaker.ReaddedPrimaryKey;

    /// <summary>表の追加で作る側か</summary>
    private static bool MakesByAddedTable(DiagramNameMaker maker) =>
        maker is DiagramNameMaker.TablePrimaryKey or DiagramNameMaker.TableUniqueConstraint;

    /// <summary>DB にある外部キーを作り直す側か</summary>
    private static bool HasLiveForeignKey(DiagramNameMaker maker) =>
        maker is DiagramNameMaker.RebuiltForeignKey or DiagramNameMaker.RenamedForeignKey;

    /// <summary>名前が同じままの作り直しか（作る名前を DB の制約も持つ）</summary>
    private static bool KeepsItsLiveName(DiagramNameMaker maker) =>
        maker is DiagramNameMaker.RebuiltUniqueConstraint or DiagramNameMaker.RebuiltForeignKey;

    /// <summary>DB 側の図：種の 5 分の 1 で形を決め（網でだけ）、DB にある表の部品を置く</summary>
    private void AddDiagramNameLive(FuzzLiveSchema live)
    {
        if (diagramNameRng is null)
        {
            return;
        }

        // 引く回数は種・方言・実 DB かに依らず同じ
        var pick = diagramNameRng.Next(5);
        var first = (DiagramNameMaker)diagramNameRng.Next(10);
        var second = (DiagramNameMaker)diagramNameRng.Next(10);
        var sameTable = diagramNameRng.Next(3) == 0;
        var relation = (HeldNameRelation)diagramNameRng.Next(3);
        var reversed = diagramNameRng.Next(2) == 0;
        var indexed = diagramNameRng.Next(2) == 0;

        if (
            pick != 0
            || realDatabase
            || live.Diagram.Entities.Any(e =>
                e.TableName.StartsWith("dgn", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            return;
        }

        // DB の中で名前が重なる組は作らない
        if (
            KeepsItsLiveName(first)
            && KeepsItsLiveName(second)
            && relation != HeldNameRelation.Different
        )
        {
            return;
        }

        _diagramName = PickDiagramNameForm(first, second, sameTable, relation)
            is var (firstPart, secondPart)
            ? new DiagramNameForm(firstPart, secondPart, reversed, indexed)
            : null;

        if (_diagramName is not { } form)
        {
            return;
        }

        foreach (var part in (DiagramNamePart[])[form.First, form.Second])
        {
            AddDiagramNamePartLive(live, form, part);
        }
    }

    /// <summary>2 つの作る側の表と名前を決める（作らない形は null）</summary>
    private static (DiagramNamePart First, DiagramNamePart Second)? PickDiagramNameForm(
        DiagramNameMaker first,
        DiagramNameMaker second,
        bool sameTable,
        HeldNameRelation relation
    )
    {
        var firstIsPrimaryKey = MakesDefaultPrimaryKeyName(first);
        var secondIsPrimaryKey = MakesDefaultPrimaryKeyName(second);

        if (firstIsPrimaryKey && secondIsPrimaryKey)
        {
            // 既定の主キー名どうしは表名で決まる（空白と下線だけが違う表名が同じ名前になる）
            var table = relation == HeldNameRelation.Same ? "dgn a" : "dgn_b";
            return (
                new DiagramNamePart(first, "dgn_a", "PK_dgn_a"),
                new DiagramNamePart(second, table, $"PK_{table.Replace(' ', '_')}")
            );
        }

        // 同じ表に置けるのは、どちらも表の追加で作るか、どちらも DB の表で作る組だけ。DB の主キーの無い表は、参照できるキーが無いので
        // DB の外部キーを持てない
        var together =
            sameTable
            && MakesByAddedTable(first) == MakesByAddedTable(second)
            && !(
                (first == DiagramNameMaker.PrimaryKey || second == DiagramNameMaker.PrimaryKey)
                && (HasLiveForeignKey(first) || HasLiveForeignKey(second))
            );
        var secondTable = together ? "dgn_a" : "dgn_b";
        var name =
            firstIsPrimaryKey ? "PK_dgn_a"
            : secondIsPrimaryKey ? $"PK_{secondTable}"
            : "dgn_n";
        var related = relation switch
        {
            HeldNameRelation.Same => name,
            HeldNameRelation.CaseOnly => name.ToUpperInvariant(),
            _ => "dgn_m",
        };

        return (
            new DiagramNamePart(first, "dgn_a", secondIsPrimaryKey ? related : name),
            new DiagramNamePart(second, secondTable, secondIsPrimaryKey ? name : related)
        );
    }

    /// <summary>DB の表で作る側の、行 0 の部品の表（整数の列 id・v・w・y・z）と、作り直す前の制約を置く</summary>
    private void AddDiagramNamePartLive(
        FuzzLiveSchema live,
        DiagramNameForm form,
        DiagramNamePart part
    )
    {
        if (MakesByAddedTable(part.Maker))
        {
            return;
        }

        var table = FindTable(live.Diagram.Entities, part.Table);

        if (table is null)
        {
            var keyless =
                form.First is { Maker: DiagramNameMaker.PrimaryKey } first
                    && first.Table == part.Table
                || form.Second is { Maker: DiagramNameMaker.PrimaryKey } second
                    && second.Table == part.Table;
            table = NewHeldNamePart(live, part.Table, primaryKey: !keyless);
            AddColumn(live, table, "w", FuzzTypeKind.Int, 0, false, r => Int(r));
            AddColumn(live, table, "y", FuzzTypeKind.Int, 0, false, r => Int(r));
            AddColumn(live, table, "z", FuzzTypeKind.Int, 0, false, r => Int(r));
        }

        // 名前が変わる作り直しの、DB での名前（2 つの部品で重ならない）
        var isFirst = ReferenceEquals(part, form.First);
        var oldName = $"dgn_old_{(isFirst ? 1 : 2)}";
        var (before, _) = ForeignKeyColumnsOf(isFirst);

        switch (part.Maker)
        {
            case DiagramNameMaker.ReaddedPrimaryKey:
                live.PrimaryKeyNames[part.Table] = $"PK_{oldName}";
                break;
            case DiagramNameMaker.RebuiltUniqueConstraint:
                AddDiagramNameUnique(table, part.Name, isFirst ? ["v", "w"] : ["id", "v"]);
                break;
            case DiagramNameMaker.RenamedUniqueConstraint:
                AddDiagramNameUnique(table, oldName, isFirst ? ["v"] : ["v", "id"]);
                break;
            case DiagramNameMaker.RebuiltForeignKey:
                AddDiagramNameForeignKey(table, live.Diagram.Relationships, part.Name, before);
                break;
            case DiagramNameMaker.RenamedForeignKey:
                AddDiagramNameForeignKey(table, live.Diagram.Relationships, oldName, before);
                break;
        }
    }

    /// <summary>目標の図：2 つの作る側を当てる（本流の変更が部品の表を変えていたら加えない）</summary>
    private void ApplyDiagramNameLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (_diagramName is not { } form)
        {
            return;
        }

        DiagramNamePart[] parts = form.Reversed
            ? [form.Second, form.First]
            : [form.First, form.Second];

        if (parts.Any(p => !CanApplyDiagramNamePart(p, entities, relationships, live)))
        {
            return;
        }

        // DB の表の部品も、図の並びを水準どおりにする（表の追加はこの順に後ろへ足す）
        foreach (var part in parts.Where(p => !MakesByAddedTable(p.Maker)))
        {
            var table = FindTable(entities, part.Table)!;
            entities.Remove(table);
            entities.Add(table);
        }

        foreach (var part in parts)
        {
            ApplyDiagramNamePart(part, form, entities, relationships, live);
        }

        live.Shapes.Add(FuzzShape.DiagramConstraintName);
    }

    /// <summary>作る側を当てられるか（足す表の名前が空いているか、DB の表の部品が変わっていない）</summary>
    private static bool CanApplyDiagramNamePart(
        DiagramNamePart part,
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        var table = FindTable(entities, part.Table);

        if (MakesByAddedTable(part.Maker))
        {
            return table is null;
        }

        return table is not null
            && FindTable(live.Diagram.Entities, part.Table) is { } before
            && IsUnchangedHeldNamePart(
                table,
                before,
                relationships,
                live.Diagram.Relationships.Count(r => r.TargetEntityId == before.Id)
            )
            && ForeignKeyTexts(table, relationships)
                .SequenceEqual(ForeignKeyTexts(before, live.Diagram.Relationships));
    }

    /// <summary>部品の表の自己参照の外部キーの名前と列の組（並びに依らない、比べる用の文字列）</summary>
    private static IEnumerable<string> ForeignKeyTexts(
        Entity entity,
        List<Relationship> relationships
    ) =>
        relationships
            .Where(r => r.TargetEntityId == entity.Id)
            .Select(r =>
                $"{r.ConstraintName}({string.Join(",", r.ColumnPairs.Select(p => entity.Columns.FirstOrDefault(c => c.Id == p.TargetColumnId)?.Name))})"
            )
            .Order(StringComparer.Ordinal);

    /// <summary>作る側 1 つを目標の図へ当てる</summary>
    private void ApplyDiagramNamePart(
        DiagramNamePart part,
        DiagramNameForm form,
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (MakesByAddedTable(part.Maker) && FindTable(entities, part.Table) is null)
        {
            AddKeyedTable(entities, live, part.Table);
        }

        var table = FindTable(entities, part.Table)!;
        var id = table.Columns[0];

        // 同じ列の並びの一意制約を 2 つ持てない方言があるので、2 つの部品の列の並びを変える（ほかの作る側・索引の並びとも重ねない）
        var isFirst = ReferenceEquals(part, form.First);
        var (_, after) = ForeignKeyColumnsOf(isFirst);

        switch (part.Maker)
        {
            case DiagramNameMaker.TableUniqueConstraint:
                AddDiagramNameUnique(table, part.Name, isFirst ? ["v"] : ["v", "id"]);
                break;
            case DiagramNameMaker.PrimaryKey:
                SetPrimaryKey(table, [id]);
                Mutations.Add($"extend pk {part.Table} + id{ReferencingTag(table, relationships)}");
                break;
            case DiagramNameMaker.ReaddedPrimaryKey:
                id.DataType = dialect.TypeName(FuzzTypeKind.BigInt, 0);
                Mutations.Add(
                    $"alter type {part.Table}.{id.Name} -> {id.DataType}{TypeTag(FuzzTypeKind.BigInt, 0)}"
                );
                break;
            case DiagramNameMaker.UniqueConstraint:
                AddDiagramNameUnique(table, part.Name, isFirst ? ["w"] : ["id", "w"]);
                Mutations.Add($"add unique {part.Table}(w) named");
                break;
            case DiagramNameMaker.RebuiltUniqueConstraint:
                var rebuilt = table.UniqueConstraints.First(u => u.Name == part.Name);
                rebuilt.ColumnIds = isFirst
                    ? [table.Columns[2].Id, id.Id]
                    : [id.Id, table.Columns[1].Id, table.Columns[2].Id];
                Mutations.Add(
                    $"change unique {part.Table} {part.Name} -> {(isFirst ? "(w, id)" : "(id, v, w)")}"
                );
                break;
            case DiagramNameMaker.RenamedUniqueConstraint:
                var renamed = table.UniqueConstraints.First(u =>
                    u.Name == $"dgn_old_{(isFirst ? 1 : 2)}"
                );
                Mutations.Add($"change unique {part.Table} {renamed.Name} -> renamed {part.Name}");
                renamed.Name = part.Name;
                break;
            case DiagramNameMaker.ForeignKey:
                AddDiagramNameForeignKey(table, relationships, part.Name, after);
                Mutations.Add($"add fk {part.Table}.{after} -> {part.Table}");

                if (form.Indexed)
                {
                    AddDiagramNameUnique(table, $"{part.Table}_ix_{after}", after, "id");
                    Mutations.Add($"add unique {part.Table}({after},id) named");
                }

                break;
            case DiagramNameMaker.RebuiltForeignKey or DiagramNameMaker.RenamedForeignKey:
                var keepsName = part.Maker == DiagramNameMaker.RebuiltForeignKey;
                var foreignKey = relationships.First(r =>
                    r.TargetEntityId == table.Id
                    && (
                        keepsName
                            ? r.ConstraintName == part.Name
                            : r.ConstraintName == $"dgn_old_{(isFirst ? 1 : 2)}"
                    )
                );

                if (keepsName)
                {
                    var child = table.Columns.Single(c => c.Name == after);
                    foreignKey.ColumnPairs = [new(id.Id, child.Id)];
                    child.IsForeignKey = true;
                }

                foreignKey.ConstraintName = part.Name;
                Mutations.Add($"retarget fk {part.Table} -> {part.Table} ({part.Name})");
                break;
        }
    }

    /// <summary>
    /// 部品の外部キーの子の列（DB での列・目標の図での列）。同じ列の組の外部キーを 2 本持てない方言があるので、2 つの部品で列を変える
    /// </summary>
    private static (string Before, string After) ForeignKeyColumnsOf(bool isFirst) =>
        isFirst ? ("v", "w") : ("y", "z");

    /// <summary>主キー id への自己参照の外部キーを足す</summary>
    private static void AddDiagramNameForeignKey(
        Entity table,
        List<Relationship> relationships,
        string name,
        string column
    )
    {
        var child = table.Columns.Single(c => c.Name == column);
        child.IsForeignKey = true;
        relationships.Add(NewRelationship(table, table, [(table.Columns[0], child)], name: name));
    }

    /// <summary>名前つきの一意制約を足す</summary>
    private static void AddDiagramNameUnique(Entity table, string name, params string[] columns) =>
        table.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = name,
                ColumnIds = [.. columns.Select(c => table.Columns.Single(x => x.Name == c).Id)],
            }
        );
}
