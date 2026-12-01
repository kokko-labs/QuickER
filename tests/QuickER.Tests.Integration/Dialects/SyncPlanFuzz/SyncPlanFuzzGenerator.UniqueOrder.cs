using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、一意制約の列の並びの水準（乱数の列 <c>UniqueOrderSeed</c>）
/// </summary>
/// <remarks>
/// <para>
/// 5 方言とも、列の並びだけが違う一意制約と、主キーと並びの違う一意制約を別の制約として持つ（製品は「DB の同じ制約か」を列の並びで比べる＝
/// <c>src/QuickER.Provider/CLAUDE.md</c>「一意制約の差分」）。DB 側に行 0 の部品の表を 1 つ置き、目標の図で次の形のどれかを組む。
/// </para>
/// <list type="bullet">
/// <item>名前の無い並び替え（<see cref="FuzzShape.UniqueReorderUnnamed"/>）：DB の名前つきの一意制約 (c, d) を、目標の図で名前の無い (d, c) にする
/// （差分は既定で選ばない作り直し 1 項目）。</item>
/// <item>並び違いの双子の追加（<see cref="FuzzShape.ReorderedUniqueTwinAdd"/>）：DB の (c, d) を残し、名前つきの (d, c) を足す（計画は残る
/// (c, d) を前提に外さない＝静的な規則 W4 が外しすぎを見る）。</item>
/// <item>主キーと並びの違う一意制約（<see cref="FuzzShape.UniqueReorderedFromPrimaryKey"/>）：主キー (b, a) の表に、名前の無い (a, b) を足す
/// （主キーと同じ並びの一意制約を持てない方言でも省かない）。</item>
/// </list>
/// <para>
/// この列だけから引き、既存の 12 本の列も本流の乱数も引かない（水準が出なかった種は足す前と同じケース）。引く回数は種に依らず同じ。
/// 部品の表を足した種は、本流の表ごとの並べ替えの引く回数も変わる（除外の連鎖の水準と同じ）。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>一意制約の列の並びの形</summary>
    private enum UniqueOrderForm
    {
        None,

        /// <summary>DB の名前つきの (c, d) を、目標の図で名前の無い (d, c) にする</summary>
        ReorderUnnamed,

        /// <summary>DB の (c, d) を残し、名前つきの (d, c) を足す</summary>
        ReorderedTwinAdd,

        /// <summary>主キー (b, a) の表に名前の無い (a, b) を足す</summary>
        ReorderedFromPrimaryKey,
    }

    /// <summary>この種で組んだ一意制約の列の並びの形</summary>
    private UniqueOrderForm _uniqueOrderForm;

    /// <summary>一意制約の列の並びの部品（表・DB の一意制約の名前。主キーの形は一意制約を持たない）</summary>
    private (string Table, string? Unique)? _uniqueOrderParts;

    /// <summary>
    /// 一意制約の列の並びの水準の乱数の列の種（<see cref="OtherSchemaConstraintSeed"/> から決定的に作る）
    /// </summary>
    /// <remarks>既存の 12 本の列と分けて、それらの引き方を変えない（種の指紋は、この列の水準が図を変えた種だけ変わる）。</remarks>
    private static int UniqueOrderSeed(int seed) =>
        (int)(unchecked((uint)OtherSchemaConstraintSeed(seed) * 2246822519u) ^ 0x0DE7A1Bu)
        & int.MaxValue;

    /// <summary>
    /// DB 側の図：種の 8 分の 1 で、行 0 の部品の表を置く。一意制約の 2 つの形は、整数の主キー id と NOT NULL の整数の列 c・d と名前つきの
    /// 一意制約 (c, d)、主キーの形は NOT NULL の整数の列 a・b の主キー (b, a)
    /// </summary>
    private void AddUniqueOrderLive(FuzzLiveSchema live)
    {
        if (uniqueOrderRng is null)
        {
            return;
        }

        // 引く回数は種と方言に依らず同じ
        var pick = uniqueOrderRng.Next(8);
        var form = uniqueOrderRng.Next(3);

        if (pick != 0)
        {
            return;
        }

        _uniqueOrderForm = form switch
        {
            0 => UniqueOrderForm.ReorderUnnamed,
            1 => UniqueOrderForm.ReorderedTwinAdd,
            _ => UniqueOrderForm.ReorderedFromPrimaryKey,
        };
        var table = UnusedTableName(live.Diagram.Entities, "uo_t");
        var entity = new Entity { TableName = table };
        live.RowCounts[table] = 0;

        if (_uniqueOrderForm == UniqueOrderForm.ReorderedFromPrimaryKey)
        {
            var a = AddColumn(live, entity, "a", FuzzTypeKind.Int, 0, false, r => Int(r), pk: true);
            var b = AddColumn(live, entity, "b", FuzzTypeKind.Int, 0, false, r => Int(r), pk: true);
            entity.PrimaryKeyColumnIds = [b.Id, a.Id];
            live.Diagram.Entities.Add(entity);
            _uniqueOrderParts = (table, null);
            return;
        }

        AddColumn(live, entity, "id", FuzzTypeKind.Int, 0, false, r => Int(r), pk: true);
        var c = AddColumn(live, entity, "c", FuzzTypeKind.Int, 0, false, r => Int(r));
        var d = AddColumn(live, entity, "d", FuzzTypeKind.Int, 0, false, r => Int(r));
        var unique = UnusedConstraintName(
            "UQ_uo_cd",
            live.Diagram.Entities,
            live.Diagram.Relationships
        );
        entity.UniqueConstraints.Add(
            new UniqueConstraint { Name = unique, ColumnIds = [c.Id, d.Id] }
        );
        live.Diagram.Entities.Add(entity);
        _uniqueOrderParts = (table, unique);
    }

    /// <summary>
    /// 目標の図：DB 側の部品に形の変更を加える（本流の変更が部品の表・列・一意制約・主キーを変えていたら加えない）
    /// </summary>
    private void ApplyUniqueOrderLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (
            _uniqueOrderParts is not { } parts
            || FindTable(entities, parts.Table) is not { } entity
        )
        {
            return;
        }

        if (_uniqueOrderForm == UniqueOrderForm.ReorderedFromPrimaryKey)
        {
            var a = PartColumn(entity, "a");
            var b = PartColumn(entity, "b");

            if (
                a is null
                || b is null
                || entity.UniqueConstraints.Count > 0
                || !entity.GetPrimaryKeyColumnsInOrder().SequenceEqual([b, a])
            )
            {
                return;
            }

            entity.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [a.Id, b.Id] });
            Mutations.Add($"add unique {entity.TableName}(a, b)");
            live.Shapes.Add(FuzzShape.UniqueReorderedFromPrimaryKey);
            return;
        }

        var c = PartColumn(entity, "c");
        var d = PartColumn(entity, "d");
        var unique = entity.UniqueConstraints.SingleOrDefault(u =>
            u.Name is not null && SchemaNames.AreSame(u.Name, parts.Unique)
        );

        if (
            c is null
            || d is null
            || unique is null
            || entity.UniqueConstraints.Count != 1
            || !unique.ColumnIds.SequenceEqual([c.Id, d.Id])
        )
        {
            return;
        }

        if (_uniqueOrderForm == UniqueOrderForm.ReorderUnnamed)
        {
            unique.Name = null;
            unique.ColumnIds = [d.Id, c.Id];
            Mutations.Add($"change unique {entity.TableName} {parts.Unique} -> (d, c) unnamed");
            live.Shapes.Add(FuzzShape.UniqueReorderUnnamed);
            return;
        }

        entity.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = UnusedConstraintName("UQ_uo_dc", entities, relationships),
                ColumnIds = [d.Id, c.Id],
            }
        );
        Mutations.Add($"add unique {entity.TableName}(d, c) named");
        live.Shapes.Add(FuzzShape.ReorderedUniqueTwinAdd);
    }

    /// <summary>部品の表の、計算列でない NOT NULL の整数の列（無ければ null）</summary>
    private Column? PartColumn(Entity entity, string name) =>
        entity.Columns.SingleOrDefault(c =>
            SchemaNames.AreSame(c.Name, name)
            && !c.IsComputed
            && !c.IsNullable
            && string.Equals(
                c.DataType,
                dialect.TypeName(FuzzTypeKind.Int, 0),
                StringComparison.OrdinalIgnoreCase
            )
        );
}
