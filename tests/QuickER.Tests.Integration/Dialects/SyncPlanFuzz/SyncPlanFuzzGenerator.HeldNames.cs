using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、DB にある制約の名前との重なりの水準（乱数の列 <c>HeldNameSeed</c>・網でだけ）
/// </summary>
/// <remarks>
/// <para>
/// DB の行 0 の部品の表 <c>hnd_t</c> の制約 1 つ（相手）と、目標の図が足す制約 1 つの名前の関係を、4 つの因子の組で作る
/// （どれも <see cref="FuzzShape.HeldConstraintName"/>）。
/// </para>
/// <list type="bullet">
/// <item>相手の種類（<see cref="HeldNameHolder"/>）：既定名の主キー・別名の主キー・取込が図へ入れない制約・一意制約・外部キー。</item>
/// <item>相手の行く末（<see cref="HeldNameFate"/>）：残る・外す・主キーの列を替える・表ごと消す。</item>
/// <item>足す制約（<see cref="HeldNameAdded"/>）：表の追加の既定の主キー・DB の主キーの無い表への主キーの付与・一意制約・外部キー・主キーの列の
/// 型の変更（SQL Server は主キーを別名のまま付け直す）。</item>
/// <item>名前の関係（<see cref="HeldNameRelation"/>）：同じ・大文字小文字だけ違う・別。</item>
/// </list>
/// <para>
/// 作らない形：既定名の主キーどうしの大文字小文字だけ違う組（表名の大小が違う組になり、表名を小文字へ畳む関係 N2 が名前の関係まで変える。
/// 大文字小文字の関係は別名の主キーが作る）。列を替える既定名の主キーと足す制約の組は、相手の名前が空いた後に、目標の図の中でも重なる。
/// </para>
/// <para>
/// 実 DB の種では作らない（引く回数は同じ）。種の指紋は実 DB の種で取るので変わらない。実 DB は期待の行
/// <c>plan-held-constraint-name-*</c> の実 DB の段が受け持つ。初めから選ばない追加は関係 N6 が、必ず断られる変更の名指しは
/// 静的な規則 W9 が見る。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>名前を持つ DB の制約（相手）の種類</summary>
    private enum HeldNameHolder
    {
        /// <summary>既定名の主キー（足す側の名前を、この名前に合わせる）</summary>
        DefaultPrimaryKey,

        /// <summary>別名の主キー（<see cref="FuzzLiveSchema.PrimaryKeyNames"/>）</summary>
        AliasedPrimaryKey,

        /// <summary>取込が図へ入れない制約（Oracle は無効化された制約、ほかの方言は範囲の外を参照する外部キー）</summary>
        Excluded,

        /// <summary>一意制約</summary>
        UniqueConstraint,

        /// <summary>外部キー（自己参照）</summary>
        ForeignKey,
    }

    /// <summary>目標の図での相手の行く末</summary>
    private enum HeldNameFate
    {
        /// <summary>変えない</summary>
        Kept,

        /// <summary>制約を外す（取込が図へ入れない制約は外せないので変えない）</summary>
        Dropped,

        /// <summary>主キーの列を替える（主キーでない相手は変えない）</summary>
        KeyMoved,

        /// <summary>表ごと消す</summary>
        TableDropped,
    }

    /// <summary>足す制約</summary>
    private enum HeldNameAdded
    {
        /// <summary>表の追加（既定の主キー名）</summary>
        TablePrimaryKey,

        /// <summary>DB の主キーの無い表への主キーの付与（既定の主キー名）</summary>
        PrimaryKey,

        /// <summary>別の表への名前つきの一意制約</summary>
        UniqueConstraint,

        /// <summary>別の表への名前つきの外部キー</summary>
        ForeignKey,

        /// <summary>別名の主キーを持つ表の、主キーの列の型の変更（SQL Server は主キーを別名のまま付け直す。どの方言も新しい名前を作らない）</summary>
        ReaddedPrimaryKey,
    }

    /// <summary>相手の名前と足す制約の名前の関係</summary>
    private enum HeldNameRelation
    {
        /// <summary>同じ綴り</summary>
        Same,

        /// <summary>大文字小文字だけ違う（既定名の主キーどうしでは別の名前にする）</summary>
        CaseOnly,

        /// <summary>別の名前</summary>
        Different,
    }

    /// <summary>この種で組む形（組まない種は null）</summary>
    private sealed record HeldNameForm(
        HeldNameHolder Holder,
        HeldNameFate Fate,
        HeldNameAdded Added,
        string AddedTable,
        string AddedName
    );

    private const string HeldNameTable = "hnd_t";

    private HeldNameForm? _heldName;

    /// <summary>
    /// DB にある名前との重なりの水準の乱数の列の種（<see cref="PrimaryKeyNameSeed"/> から決定的に作る）
    /// </summary>
    /// <remarks>既存の 14 本の列と分けて、それらの引き方を変えない。</remarks>
    private static int HeldNameSeed(int seed) =>
        (int)(unchecked((uint)PrimaryKeyNameSeed(seed) * 2654435761u) ^ 0x0BADCAFEu) & int.MaxValue;

    /// <summary>DB 側の図：種の 6 分の 1 で形を決め（網でだけ）、相手の制約を持つ部品の表と、足す側の部品の表を置く</summary>
    private void AddHeldNameLive(FuzzLiveSchema live)
    {
        if (heldNameRng is null)
        {
            return;
        }

        // 引く回数は種・方言・実 DB かに依らず同じ
        var pick = heldNameRng.Next(6);
        var holder = (HeldNameHolder)heldNameRng.Next(5);
        var fate = (HeldNameFate)heldNameRng.Next(4);
        var added = (HeldNameAdded)heldNameRng.Next(5);
        var relation = (HeldNameRelation)heldNameRng.Next(3);
        var excluded = heldNameRng.Next(3);

        if (
            pick != 0
            || realDatabase
            || live.Diagram.Entities.Any(e =>
                e.TableName.StartsWith("hnd", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            return;
        }

        var addsPrimaryKey =
            added
            is HeldNameAdded.TablePrimaryKey
                or HeldNameAdded.PrimaryKey
                or HeldNameAdded.ReaddedPrimaryKey;

        string addedTable;
        string addedName;
        string heldName;

        if (holder == HeldNameHolder.DefaultPrimaryKey)
        {
            // 相手の名前は表名で決まるので、足す側の名前を合わせる（主キーを作る側は表名、制約を足す側は制約名）
            heldName = $"PK_{HeldNameTable}";
            addedTable = addsPrimaryKey && relation == HeldNameRelation.Same ? "hnd t" : "hnd_o";
            addedName = addsPrimaryKey
                ? $"PK_{addedTable.Replace(' ', '_')}"
                : relation switch
                {
                    HeldNameRelation.Same => heldName,
                    HeldNameRelation.CaseOnly => heldName.ToUpperInvariant(),
                    _ => "hnd_c",
                };
        }
        else
        {
            addedTable = "hnd_o";
            addedName = addsPrimaryKey ? $"PK_{addedTable}" : "hnd_c";
            heldName = relation switch
            {
                HeldNameRelation.Same => addedName,
                HeldNameRelation.CaseOnly => addedName.ToUpperInvariant(),
                _ => "hnd_h",
            };
        }

        var disabledPrimaryKey =
            holder == HeldNameHolder.Excluded
            && dialect.Name == DialectNames.Oracle
            && excluded == 0;
        var table = NewHeldNamePart(live, HeldNameTable, primaryKey: !disabledPrimaryKey);

        switch (holder)
        {
            case HeldNameHolder.AliasedPrimaryKey:
                live.PrimaryKeyNames[HeldNameTable] = heldName;
                break;
            case HeldNameHolder.Excluded when dialect.Name == DialectNames.Oracle:
                live.ImportWarnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.DisabledConstraintExcluded,
                        HeldNameTable,
                        heldName,
                        excluded switch
                        {
                            0 => "PRIMARY KEY",
                            1 => "UNIQUE",
                            _ => "FOREIGN KEY",
                        }
                    )
                );
                break;
            case HeldNameHolder.Excluded:
                live.ImportWarnings.Add(
                    new SchemaImportWarning(
                        SchemaImportWarningKind.ForeignKeyOutsideScope,
                        HeldNameTable,
                        heldName
                    )
                );
                break;
            case HeldNameHolder.UniqueConstraint:
                table.UniqueConstraints.Add(
                    new UniqueConstraint { Name = heldName, ColumnIds = [table.Columns[1].Id] }
                );
                break;
            case HeldNameHolder.ForeignKey:
                AddHeldNameForeignKey(table, live.Diagram.Relationships, heldName);
                break;
        }

        // 足す側の部品の表（表の追加の形では目標の図が足すので、DB には置かない）
        if (added != HeldNameAdded.TablePrimaryKey)
        {
            NewHeldNamePart(live, addedTable, primaryKey: added != HeldNameAdded.PrimaryKey);
        }

        if (added == HeldNameAdded.ReaddedPrimaryKey)
        {
            live.PrimaryKeyNames[addedTable] = "PK_hnd_old";
        }

        _heldName = new HeldNameForm(holder, fate, added, addedTable, addedName);
    }

    /// <summary>目標の図：相手の行く末を当て、名前の重なる制約を足す（本流の変更が部品の表を変えていたら加えない）</summary>
    private void ApplyHeldNameLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        if (
            _heldName is not { } form
            || FindTable(entities, HeldNameTable) is not { } table
            || !IsUnchangedHeldNamePart(
                table,
                live.Diagram.Entities.Single(e => e.TableName == HeldNameTable),
                relationships,
                form.Holder == HeldNameHolder.ForeignKey ? 1 : 0
            )
        )
        {
            return;
        }

        var addedTable = FindTable(entities, form.AddedTable);

        if (
            form.Added == HeldNameAdded.TablePrimaryKey
                ? addedTable is not null
                : addedTable is null
                    || !IsUnchangedHeldNamePart(
                        addedTable,
                        live.Diagram.Entities.Single(e => e.TableName == form.AddedTable),
                        relationships,
                        0
                    )
        )
        {
            return;
        }

        ApplyHeldNameFate(form, table, entities, relationships);

        switch (form.Added)
        {
            case HeldNameAdded.TablePrimaryKey:
                AddKeyedTable(entities, live, form.AddedTable);
                break;
            case HeldNameAdded.PrimaryKey:
                SetPrimaryKey(addedTable!, [addedTable!.Columns[0]]);
                Mutations.Add(
                    $"extend pk {form.AddedTable} + id{ReferencingTag(addedTable, relationships)}"
                );
                break;
            case HeldNameAdded.UniqueConstraint:
                addedTable!.UniqueConstraints.Add(
                    new UniqueConstraint
                    {
                        Name = form.AddedName,
                        ColumnIds = [addedTable.Columns[1].Id],
                    }
                );
                Mutations.Add($"add unique {form.AddedTable}(v) named");
                break;
            case HeldNameAdded.ForeignKey:
                AddHeldNameForeignKey(addedTable!, relationships, form.AddedName);
                Mutations.Add($"add fk {form.AddedTable}.v -> {form.AddedTable}");
                break;
            case HeldNameAdded.ReaddedPrimaryKey:
                var key = addedTable!.Columns[0];
                key.DataType = dialect.TypeName(FuzzTypeKind.BigInt, 0);
                Mutations.Add(
                    $"alter type {form.AddedTable}.{key.Name} -> {key.DataType}{TypeTag(FuzzTypeKind.BigInt, 0)}"
                );
                break;
        }

        live.Shapes.Add(FuzzShape.HeldConstraintName);
    }

    /// <summary>相手の行く末を目標の図へ当てる</summary>
    private void ApplyHeldNameFate(
        HeldNameForm form,
        Entity table,
        List<Entity> entities,
        List<Relationship> relationships
    )
    {
        var isPrimaryKey =
            form.Holder is HeldNameHolder.DefaultPrimaryKey or HeldNameHolder.AliasedPrimaryKey;

        switch (form.Fate)
        {
            case HeldNameFate.Dropped when isPrimaryKey:
                table.Columns[0].IsPrimaryKey = false;
                table.PrimaryKeyColumnIds.Clear();
                Mutations.Add($"remove pk {table.TableName}{ReferencingTag(table, relationships)}");
                break;
            case HeldNameFate.Dropped when form.Holder == HeldNameHolder.UniqueConstraint:
                Mutations.Add($"drop unique {table.TableName} {table.UniqueConstraints[0].Name}");
                table.UniqueConstraints.Clear();
                break;
            case HeldNameFate.Dropped when form.Holder == HeldNameHolder.ForeignKey:
                var foreignKey = relationships.Single(r => r.TargetEntityId == table.Id);
                Mutations.Add(
                    $"drop fk {table.TableName} -> {table.TableName} ({foreignKey.ConstraintName})"
                );
                relationships.Remove(foreignKey);
                break;
            case HeldNameFate.KeyMoved when isPrimaryKey:
                table.Columns[0].IsPrimaryKey = false;
                SetPrimaryKey(table, [table.Columns[1]]);
                Mutations.Add(
                    $"move pk {table.TableName} -> v{ReferencingTag(table, relationships)}"
                );
                break;
            case HeldNameFate.TableDropped:
                relationships.RemoveAll(r => r.TargetEntityId == table.Id);
                entities.Remove(table);
                Mutations.Add($"drop table {table.TableName}");
                break;
        }
    }

    /// <summary>行 0 の部品の表（NOT NULL の整数の列 id・v）を DB 側の図に足す</summary>
    private Entity NewHeldNamePart(FuzzLiveSchema live, string name, bool primaryKey)
    {
        var entity = new Entity { TableName = name };
        live.RowCounts[name] = 0;
        AddColumn(live, entity, "id", FuzzTypeKind.Int, 0, false, r => Int(r), pk: primaryKey);
        AddColumn(live, entity, "v", FuzzTypeKind.Int, 0, false, r => Int(r));
        live.Diagram.Entities.Add(entity);
        return entity;
    }

    /// <summary>部品の表に自己参照の名前つきの外部キー（v → id）を張る</summary>
    private static void AddHeldNameForeignKey(
        Entity entity,
        List<Relationship> relationships,
        string name
    )
    {
        entity.Columns[1].IsForeignKey = true;
        relationships.Add(
            NewRelationship(entity, entity, [(entity.Columns[0], entity.Columns[1])], name: name)
        );
    }

    /// <summary>目標の図の部品の表が、DB 側の部品の表と同じ列・主キー・一意制約（名前と列）・外部キーの本数のままか</summary>
    private static bool IsUnchangedHeldNamePart(
        Entity target,
        Entity live,
        List<Relationship> relationships,
        int foreignKeys
    ) =>
        target.TableName == live.TableName
        && target
            .Columns.Select(c => (c.Name, c.DataType, c.IsNullable, c.IsPrimaryKey, c.IsComputed))
            .SequenceEqual(
                live.Columns.Select(c =>
                    (c.Name, c.DataType, c.IsNullable, c.IsPrimaryKey, c.IsComputed)
                )
            )
        && UniqueConstraintTexts(target).SequenceEqual(UniqueConstraintTexts(live))
        && relationships.Count(r => r.SourceEntityId == target.Id || r.TargetEntityId == target.Id)
            == foreignKeys;

    /// <summary>表の一意制約の名前と列の並び（比べる用の文字列）</summary>
    private static IEnumerable<string> UniqueConstraintTexts(Entity entity) =>
        entity.UniqueConstraints.Select(u =>
            $"{u.Name}({string.Join(",", u.ColumnIds.Select(id => entity.Columns.Single(c => c.Id == id).Name))})"
        );
}
