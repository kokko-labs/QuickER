using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、計算列を主キーへ入れる水準（乱数の列 <c>ComputedKeySeed</c>）と、別のスキーマの名前つきの制約の水準
/// （乱数の列 <c>OtherSchemaConstraintSeed</c>）
/// </summary>
/// <remarks>
/// <para>
/// 計算列を主キーへ入れる水準：DB 側の計算列が目標の図でも計算列のまま残る表の主キーへ、その計算列を足す（形
/// <see cref="FuzzShape.PrimaryKeyOntoComputed"/>）。本流の主キーの変更は計算列を候補から外すので、この列だけが作る。SQL Server は NULL 許容の
/// 計算列の NOT NULL 化（ALTER COLUMN）を Msg 4928 で、MySQL は仮想の生成列を含む主キーを 3106 で断る（静的な規則 R14）。
/// </para>
/// <para>
/// 別のスキーマの名前つきの制約の水準：既定のスキーマの表と別のスキーマの表（どちらも行 0）を置き、片方に名前つきの一意制約と自己参照の
/// 外部キーを持たせ、目標の図でもう片方（か、もう片方のスキーマに足す新しい表）に同じ名前の一意制約と外部キーを足す（形
/// <see cref="FuzzShape.OtherSchemaNamedConstraint"/>）。名前の範囲はスキーマの中だけなので、DB はどの方言でも受ける。別のスキーマは
/// <see cref="SyncPlanFuzzDialect.OtherSchema"/>（SQL Server・実 DB の種でも作る）か、網でだけ <see cref="SyncPlanFuzzDialect.NetOtherSchema"/>
/// （PostgreSQL・MySQL・Oracle。実 DB の取込は既定のスキーマだけを読むので実 DB の種では作らない）。
/// </para>
/// <para>
/// どちらもこの列だけから引き、既存の 10 本の列も本流の乱数も引かない（水準が出なかった種は足す前と同じケース）。引く回数は種に依らず同じ
/// （別のスキーマの水準は、実 DB の種で作らない方言でも同じ回数を引く）。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>別のスキーマの名前つきの制約の形</summary>
    private enum OtherSchemaConstraintForm
    {
        None,

        /// <summary>DB 側は既定のスキーマの表が制約を持ち、目標の図で別のスキーマの表へ同じ名前の制約を足す</summary>
        AddToOtherSchema,

        /// <summary>DB 側は別のスキーマの表が制約を持ち、目標の図で既定のスキーマの表へ同じ名前の制約を足す</summary>
        AddToDefaultSchema,

        /// <summary>DB 側は既定のスキーマの表が制約を持ち、目標の図で別のスキーマへ同じ名前の制約を持つ新しい表を足す</summary>
        NewTableInOtherSchema,
    }

    /// <summary>この種で組んだ別のスキーマの名前つきの制約の形</summary>
    private OtherSchemaConstraintForm _otherSchemaForm;

    /// <summary>別のスキーマの名前つきの制約の部品（既定のスキーマの表・別のスキーマの表・一意制約の名前・外部キーの名前）</summary>
    private (
        string DefaultTable,
        string OtherTable,
        string Unique,
        string ForeignKey
    )? _otherSchemaParts;

    /// <summary>
    /// 目標の図：種の 8 分の 1 で、DB 側の計算列が目標の図でも計算列のまま残る表の主キーへその計算列を足す。表は主キーを持ち、ほかの表にも
    /// 自分にも参照されない（主キーを参照する外部キーの候補キーの喪失を持ち込まない）。行のある表は、計算列が読む列が NULL を含まないときだけ
    /// （計算列の NULL で主キーの付与をデータで断らせない）
    /// </summary>
    private void ApplyComputedKeyLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (computedKeyRng is null || computedKeyRng.Next(8) != 0)
        {
            return;
        }

        var candidates = entities
            .Where(e =>
                e.GetPrimaryKeyColumnsInOrder().Count > 0
                && !relationships.Any(r => r.SourceEntityId == e.Id)
                && e.Columns.FirstOrDefault(c => Info(live, e, c) is { Pinned: true }) is { } source
                && !source.IsComputed
                && (RowCount(live, e) == 0 || Info(live, e, source)!.HasNoNull)
            )
            .SelectMany(e =>
                e.Columns.Where(c =>
                        c.IsComputed && !c.IsPrimaryKey && Info(live, e, c) is { Computed: true }
                    )
                    .Select(c => (Entity: e, Column: c))
            )
            .ToList();

        if (candidates.Count == 0)
        {
            return;
        }

        var (entity, column) = candidates[computedKeyRng.Next(candidates.Count)];
        SetPrimaryKey(entity, [.. entity.GetPrimaryKeyColumnsInOrder(), column]);
        live.Shapes.Add(FuzzShape.PrimaryKeyOntoComputed);
        Mutations.Add(
            $"extend pk {entity.TableName} + {column.Name}{ReferencingTag(entity, relationships)}"
        );

        // 半分の種で、同じ計算列の型も変える（形 FuzzShape.ComputedTypeChangeOntoKey）。計算列の型の変更の項目の列が図の主キーの印を持つと、
        // 選んでいない NOT NULL 化を流す（夜間 46325350292 の MySQL の実 DB の種 1338・静的な規則 U1）。本流の変更（ChangeComputed）と重なる
        // 確率では網の普段の 5000 種に MySQL の 1 種しか出なかったので、この列が作る。本流の変更が型を変えていれば変えない
        var bigint = dialect.TypeName(FuzzTypeKind.BigInt, 0);

        if (computedKeyRng.Next(2) == 0 && column.DataType != bigint)
        {
            column.DataType = bigint;
            live.Shapes.Add(FuzzShape.ComputedTypeChangeOntoKey);
            Mutations.Add($"computed type {entity.TableName}.{column.Name} -> {column.DataType}");
        }
    }

    /// <summary>
    /// DB 側の図：種の 8 分の 1 で、既定のスキーマの表と別のスキーマの表（どちらも行 0・整数の主キー id と NULL 許容の整数の列 u・p）を置き、
    /// 形に応じて片方に名前つきの一意制約（u）と自己参照の名前つきの外部キー（p → id）を持たせる
    /// </summary>
    private void AddOtherSchemaConstraintLive(FuzzLiveSchema live)
    {
        if (otherSchemaConstraintRng is null)
        {
            return;
        }

        // 引く回数は種と方言に依らず同じ（実 DB の種で作らない方言でも引く）
        var pick = otherSchemaConstraintRng.Next(8);
        var form = otherSchemaConstraintRng.Next(3);
        var schema = dialect.OtherSchema ?? (realDatabase ? null : dialect.NetOtherSchema);

        if (pick != 0 || schema is null)
        {
            return;
        }

        _otherSchemaForm = form switch
        {
            0 => OtherSchemaConstraintForm.AddToOtherSchema,
            1 => OtherSchemaConstraintForm.AddToDefaultSchema,
            _ => OtherSchemaConstraintForm.NewTableInOtherSchema,
        };
        // 既定のスキーマの名前を図が持たない方言（Oracle・MySQL）は、修飾の無い名前がどのスキーマか決まらないので、既定の側の表も
        // 別のスキーマ（NetDefaultSideSchema）で修飾する
        var defaultEntity = NewOtherSchemaPart(
            live,
            UnusedTableName(
                live.Diagram.Entities,
                dialect.NetDefaultSideSchema is { } defaultSide ? $"{defaultSide}.osc_d" : "osc_d"
            )
        );
        var otherEntity = NewOtherSchemaPart(
            live,
            UnusedTableName(live.Diagram.Entities, $"{schema}.osc_o")
        );
        var unique = UnusedConstraintName(
            "UQ_osc_shared",
            live.Diagram.Entities,
            live.Diagram.Relationships
        );
        var foreignKey = UnusedConstraintName(
            "FK_osc_shared",
            live.Diagram.Entities,
            live.Diagram.Relationships
        );
        AddSharedConstraints(
            _otherSchemaForm == OtherSchemaConstraintForm.AddToDefaultSchema
                ? otherEntity
                : defaultEntity,
            live.Diagram.Relationships,
            unique,
            foreignKey
        );
        _otherSchemaParts = (defaultEntity.TableName, otherEntity.TableName, unique, foreignKey);
    }

    /// <summary>行 0 の部品の表（整数の主キー id・NULL 許容の整数の列 u・p）を DB 側の図に足す</summary>
    private Entity NewOtherSchemaPart(FuzzLiveSchema live, string table)
    {
        var entity = new Entity { TableName = table };
        live.RowCounts[table] = 0;
        AddColumn(live, entity, "id", FuzzTypeKind.Int, 0, false, r => Int(r), pk: true);
        AddColumn(live, entity, "u", FuzzTypeKind.Int, 0, true, _ => null);
        AddColumn(live, entity, "p", FuzzTypeKind.Int, 0, true, _ => null);
        live.Diagram.Entities.Add(entity);
        return entity;
    }

    /// <summary>表に名前つきの一意制約（u）と自己参照の名前つきの外部キー（p → id）を張る</summary>
    private static void AddSharedConstraints(
        Entity entity,
        List<Relationship> relationships,
        string unique,
        string foreignKey
    )
    {
        var id = entity.Columns.Single(c => SchemaNames.AreSame(c.Name, "id"));
        var u = entity.Columns.Single(c => SchemaNames.AreSame(c.Name, "u"));
        var p = entity.Columns.Single(c => SchemaNames.AreSame(c.Name, "p"));
        p.IsForeignKey = true;
        entity.UniqueConstraints.Add(new UniqueConstraint { Name = unique, ColumnIds = [u.Id] });
        relationships.Add(NewRelationship(entity, entity, [(id, p)], name: foreignKey));
    }

    /// <summary>
    /// 目標の図：DB 側の部品を組んだ形の、同じ名前の一意制約と外部キーを足す（本流の変更が部品の表・列・制約を変えていたら加えない）
    /// </summary>
    private void ApplyOtherSchemaConstraintLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (_otherSchemaParts is not { } parts)
        {
            return;
        }

        var defaultEntity = FindTable(entities, parts.DefaultTable);
        var otherEntity = FindTable(entities, parts.OtherTable);
        var holder =
            _otherSchemaForm == OtherSchemaConstraintForm.AddToDefaultSchema
                ? otherEntity
                : defaultEntity;
        var receiver =
            _otherSchemaForm == OtherSchemaConstraintForm.AddToDefaultSchema
                ? defaultEntity
                : otherEntity;

        if (
            holder is null
            || receiver is null
            || !holder.UniqueConstraints.Any(u =>
                u.Name is not null && SchemaNames.AreSame(u.Name, parts.Unique)
            )
            || !relationships.Any(r =>
                r.ConstraintName is not null
                && SchemaNames.AreSame(r.ConstraintName, parts.ForeignKey)
                && r.SourceEntityId == holder.Id
                && r.TargetEntityId == holder.Id
            )
            || !HasPlainPartColumns(receiver)
            || receiver.UniqueConstraints.Count > 0
            || relationships.Any(r =>
                r.SourceEntityId == receiver.Id || r.TargetEntityId == receiver.Id
            )
        )
        {
            return;
        }

        if (_otherSchemaForm == OtherSchemaConstraintForm.NewTableInOtherSchema)
        {
            // 別のスキーマへ、同じ名前の制約を持つ新しい表を足す（DB 側の別のスキーマの表は使わない）
            var schema = SchemaQualifiedName.Split(parts.OtherTable).Schema!;
            var table = UnusedTableName(entities, $"{schema}.osc_new");
            var entity = new Entity { TableName = table };
            entity.Columns.Add(
                new Column
                {
                    Name = "id",
                    DataType = dialect.TypeName(FuzzTypeKind.Int, 0),
                    IsPrimaryKey = true,
                    IsNullable = false,
                }
            );
            entity.PrimaryKeyColumnIds.Add(entity.Columns[0].Id);
            entity.Columns.Add(
                new Column { Name = "u", DataType = dialect.TypeName(FuzzTypeKind.Int, 0) }
            );
            entity.Columns.Add(
                new Column { Name = "p", DataType = dialect.TypeName(FuzzTypeKind.Int, 0) }
            );
            entities.Add(entity);
            live.RowCounts[table] = 0;
            AddSharedConstraints(entity, relationships, parts.Unique, parts.ForeignKey);
            Mutations.Add($"add table {table} (named like {holder.TableName})");
        }
        else
        {
            AddSharedConstraints(receiver, relationships, parts.Unique, parts.ForeignKey);
            Mutations.Add($"add unique {receiver.TableName}(u) named");
            Mutations.Add($"add fk {receiver.TableName}.p -> {receiver.TableName}");
        }

        live.Shapes.Add(FuzzShape.OtherSchemaNamedConstraint);
    }

    /// <summary>部品の表が、整数の主キー id だけを主キーに持ち、計算列でない整数の列 u・p を持つか</summary>
    private bool HasPlainPartColumns(Entity entity)
    {
        var intType = dialect.TypeName(FuzzTypeKind.Int, 0);
        var id = entity.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, "id"));

        return id is not null
            && entity.GetPrimaryKeyColumnsInOrder().SequenceEqual([id])
            && new[] { "id", "u", "p" }.All(name =>
                entity.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, name))
                    is { IsComputed: false } column
                && string.Equals(column.DataType, intType, StringComparison.OrdinalIgnoreCase)
            );
    }
}
