using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 期待の行の図を組み立てる部品（DB 側の図と目標の図の両方に使う。型の表記は自由に書ける）
/// </summary>
/// <remarks>
/// 期待の行の主題ごとのファイル（<c>SyncPlanExpectationRows.*.cs</c>）は、表・列・外部キー・一意制約をこの部品だけで組み、
/// 主題ごとに組み立ての写しを持たない。表・列は名前で引く（大文字小文字を無視）。
/// </remarks>
internal sealed class ExpectationSchema
{
    /// <summary>表</summary>
    public List<Entity> Entities { get; } = [];

    /// <summary>外部キー（リレーション）</summary>
    public List<Relationship> Relationships { get; } = [];

    /// <summary>
    /// 取込が持ち帰らない一意でない索引（表と列の並び。実 DB の段は DDL の後に生の文で作り、静的な規則へ DB の事実として渡す。製品の計画は
    /// 知らない）
    /// </summary>
    public List<(string Table, IReadOnlyList<string> Columns)> UnimportedIndexes { get; } = [];

    /// <summary>取込が持ち帰らない一意でない索引を宣言する（<see cref="UnimportedIndexes"/>）</summary>
    public void UnimportedIndex(string table, params string[] columns) =>
        UnimportedIndexes.Add((table, columns));

    /// <summary>
    /// QuickER の DDL が付ける既定名と違う名前を持つ DB の主キー（キーは表名。計画の段は文脈へ渡し、実 DB の段は DDL の後に名前を変える）
    /// </summary>
    public Dictionary<string, string> PrimaryKeyNames { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// DB の計算列のうち、永続（STORED）のもの（表と列。MySQL の計画の段は、ほかの計算列を仮想として文脈へ渡す。実 DB の段は取込が読む）
    /// </summary>
    public List<(string Table, string Column)> StoredGeneratedColumns { get; } = [];

    /// <summary>DB の自動採番の列と、その列で始まる索引（計画の段は差分へ渡す。実 DB の段は取込が読む）</summary>
    public List<SchemaAutoIncrementColumn> AutoIncrementColumns { get; } = [];

    /// <summary>
    /// 取込が図へ入れない DB の制約（無効化された制約・範囲の外を参照する外部キー）を名指しする取込の警告
    /// </summary>
    /// <remarks>
    /// 計画の段は、製品と同じ変換（<see cref="SyncPlanContext.FromImport"/>）で名前を引いて文脈へ渡す。実 DB の段は制約を生の文で作り、
    /// 警告は取込が出す。
    /// </remarks>
    public List<SchemaImportWarning> ExcludedConstraints { get; } = [];

    /// <summary>
    /// DB にあって図に入らない制約のうち、キー・表・列の文を断らせるもの（無効化された制約と、ほかのスキーマ・ほかの DB の表の外部キー。
    /// <see cref="ExcludedConstraints"/> の警告が運ばない、列の並びと参照先を持つ）
    /// </summary>
    public List<HiddenConstraint> HiddenConstraints { get; } = [];

    /// <summary>取り込んだ図の表・リレーションをそのまま自分の中身にする（オブジェクトを写さない）</summary>
    public void Adopt(IEnumerable<Entity> entities, IEnumerable<Relationship> relationships)
    {
        Entities.AddRange(entities);
        Relationships.AddRange(relationships);
    }

    /// <summary>名前で表を引く</summary>
    public Entity this[string table] =>
        Entities.Single(e => e.TableName.Equals(table, StringComparison.OrdinalIgnoreCase));

    /// <summary>名前で列を引く</summary>
    public Column Col(string table, string column) =>
        this[table].Columns.Single(c => c.Name.Equals(column, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// (列名, 型, 主キー) の組で表を足す（主キーの列は NOT NULL・ほかは NULL 許容。主キーの順序は宣言しない）
    /// </summary>
    public Entity Tbl(string name, params (string Name, string Type, bool Pk)[] columns)
    {
        var entity = new Entity { TableName = name };

        foreach (var (column, type, pk) in columns)
        {
            entity.Columns.Add(
                new Column
                {
                    Name = column,
                    DataType = type,
                    IsPrimaryKey = pk,
                    IsNullable = !pk,
                }
            );
        }

        Entities.Add(entity);
        return entity;
    }

    /// <summary>列を渡して表を足す</summary>
    public Entity Table(string name, params Column[] columns)
    {
        var entity = new Entity { TableName = name };
        entity.Columns.AddRange(columns);
        Entities.Add(entity);
        return entity;
    }

    /// <summary>表を足す（作ったものをそのまま使う）</summary>
    public Entity Add(Entity entity)
    {
        Entities.Add(entity);
        return entity;
    }

    /// <summary>列を渡して、どの図にも足さない表を作る（手で組む項目の目標の表）</summary>
    public static Entity Detached(string name, params Column[] columns)
    {
        var entity = new Entity { TableName = name };
        entity.Columns.AddRange(columns);
        return entity;
    }

    /// <summary>NULL 許容の INT の列だけの表を、どの図にも足さずに作る（列名の並びのまま）</summary>
    public static Entity DetachedInts(string name, params string[] columns) =>
        Detached(name, [.. columns.Select(c => Nullable(c, "INT"))]);

    /// <summary>NULL 許容の通常の列</summary>
    public static Column Nullable(string name, string type) =>
        new()
        {
            Name = name,
            DataType = type,
            IsNullable = true,
        };

    /// <summary>NOT NULL の通常の列</summary>
    public static Column NotNull(string name, string type) =>
        new()
        {
            Name = name,
            DataType = type,
            IsNullable = false,
        };

    /// <summary>主キーの列（NOT NULL）</summary>
    public static Column Pk(string name, string type) =>
        new()
        {
            Name = name,
            DataType = type,
            IsPrimaryKey = true,
            IsNullable = false,
        };

    /// <summary>主キーの順序を宣言する（列名の並び）</summary>
    public void PrimaryKeyOrder(string table, params string[] columns) =>
        this[table].PrimaryKeyColumnIds = [.. columns.Select(c => Col(table, c).Id)];

    /// <summary>一意制約を足す（名前が null なら名前なし）</summary>
    public UniqueConstraint Unique(string table, string? name, params string[] columns)
    {
        var unique = new UniqueConstraint
        {
            Name = name,
            ColumnIds = [.. columns.Select(c => Col(table, c).Id)],
        };
        this[table].UniqueConstraints.Add(unique);
        return unique;
    }

    /// <summary>外部キーを足す（列ペアは「親の列, 子の列」の並び）</summary>
    public Relationship Fk(
        string parent,
        string child,
        string? name,
        params (string Parent, string Child)[] pairs
    ) => Fk(parent, child, name, ForeignKeyReferentialAction.NoAction, pairs);

    /// <summary>参照アクションつきで外部キーを足す</summary>
    public Relationship Fk(
        string parent,
        string child,
        string? name,
        ForeignKeyReferentialAction onDelete,
        params (string Parent, string Child)[] pairs
    ) => Fk(parent, child, name, onDelete, ForeignKeyReferentialAction.NoAction, pairs);

    /// <summary>参照アクション 2 つつきで外部キーを足す</summary>
    public Relationship Fk(
        string parent,
        string child,
        string? name,
        ForeignKeyReferentialAction onDelete,
        ForeignKeyReferentialAction onUpdate,
        params (string Parent, string Child)[] pairs
    )
    {
        var relationship = new Relationship
        {
            SourceEntityId = this[parent].Id,
            TargetEntityId = this[child].Id,
            Type = RelationshipType.OneToMany,
            ColumnPairs =
            [
                .. pairs.Select(p => new RelationshipColumnPair(
                    Col(parent, p.Parent).Id,
                    Col(child, p.Child).Id
                )),
            ],
            ConstraintName = name,
            OnDelete = onDelete,
            OnUpdate = onUpdate,
        };
        Relationships.Add(relationship);
        return relationship;
    }

    /// <summary>
    /// 多対多のリレーション（列ペアなし・名前なし）を足す（<paramref name="index"/> を渡せばその位置へ入れる。null なら末尾）
    /// </summary>
    public Relationship ManyToMany(string parent, string child, int? index = null)
    {
        var relationship = new Relationship
        {
            SourceEntityId = this[parent].Id,
            TargetEntityId = this[child].Id,
            Type = RelationshipType.ManyToMany,
        };
        Relationships.Insert(index ?? Relationships.Count, relationship);
        return relationship;
    }

    /// <summary>
    /// 別の図の複製を自分の中身にする（<paramref name="preserveIds"/> が偽なら Id を新しくし、外部キーの参照を張り替える）
    /// </summary>
    public void CopyFrom(ExpectationSchema other, bool preserveIds)
    {
        var entityMap = new Dictionary<Guid, Guid>();
        var columnMap = new Dictionary<Guid, Guid>();

        foreach (var entity in other.Entities)
        {
            var clone = entity.Clone(preserveIds);
            entityMap[entity.Id] = clone.Id;

            for (var i = 0; i < entity.Columns.Count; i++)
            {
                columnMap[entity.Columns[i].Id] = clone.Columns[i].Id;
            }

            Entities.Add(clone);
        }

        foreach (var relationship in other.Relationships)
        {
            Relationships.Add(
                new Relationship
                {
                    Id = preserveIds ? relationship.Id : Guid.NewGuid(),
                    SourceEntityId = entityMap[relationship.SourceEntityId],
                    TargetEntityId = entityMap[relationship.TargetEntityId],
                    Type = relationship.Type,
                    ColumnPairs = [.. relationship.ColumnPairs.Select(p => p.Clone(columnMap))],
                    ConstraintName = relationship.ConstraintName,
                    OnDelete = relationship.OnDelete,
                    OnUpdate = relationship.OnUpdate,
                }
            );
        }
    }
}

/// <summary>期待の行 1 回分の世界（能力・DB 側の図・目標の図）</summary>
internal sealed class ExpectationWorld(string capability, SyncDialectCapabilities capabilities)
{
    /// <summary>能力の鍵</summary>
    public string Capability { get; } = capability;

    /// <summary>能力の宣言</summary>
    public SyncDialectCapabilities Capabilities { get; } = capabilities;

    /// <summary>DB 側の図</summary>
    public ExpectationSchema Live { get; } = new();

    /// <summary>目標の図（差分の行だけが使う）</summary>
    public ExpectationSchema Target { get; } = new();

    /// <summary>
    /// <c>TargetFromLive</c> が DB 側の図を同じ Guid のまま写すか（実 DB の段の <c>PreserveIds</c>。網では常に偽＝新しい Guid）
    /// </summary>
    public bool TargetPreservesIds { get; set; }

    /// <summary>DB 側の図と、それを QuickER の DDL で作った DB の外部キーの結び付き先（Oracle の取込の事実の代わり）と文字列の列の最大バイト数（MySQL の取込の事実の代わり）を入れた計画の文脈</summary>
    public SyncPlanContext LiveContext() =>
        new()
        {
            LiveEntities = Live.Entities,
            LiveRelationships = Live.Relationships,
            ColumnByteLengths = SyncPlanFuzzDialect.ColumnByteLengths(Capability, Live.Entities),
            ForeignKeyBindings = SyncPlanFuzzDialect.ForeignKeyBindings(
                Capability,
                Live.Entities,
                Live.Relationships
            ),
            VirtualGeneratedColumns = SyncPlanFuzzDialect.VirtualGeneratedColumns(
                Capability,
                Live.Entities,
                Live.StoredGeneratedColumns
            ),
            IndexLeadingColumns = SyncPlanFuzzDialect.IndexLeadingColumns(
                Capability,
                Live.Entities,
                Live.Relationships,
                Live.UnimportedIndexes
            ),
            UnmodeledConstraintNames = SyncPlanContext
                .FromImport(
                    new SchemaImportResult
                    {
                        AutoIncrementColumns = Live.AutoIncrementColumns,
                        DatabaseObjects = [],
                        PrimaryKeyNames = SyncPlanFuzzDialect.PrimaryKeyNames(
                            Capability,
                            Live.Entities,
                            Live.PrimaryKeyNames
                        ),
                        Warnings = Live.ExcludedConstraints,
                    }
                )
                .UnmodeledConstraintNames,
            UnmodeledConstraints =
            [
                .. Live.HiddenConstraints.Select(hidden => new UnmodeledConstraint(
                    hidden.Kind switch
                    {
                        "PRIMARY KEY" => ConstraintNameKind.PrimaryKey,
                        "UNIQUE" => ConstraintNameKind.UniqueConstraint,
                        "FOREIGN KEY" => ConstraintNameKind.ForeignKey,
                        _ => throw new InvalidOperationException(hidden.Kind),
                    },
                    hidden.OutsideSchema,
                    hidden.Table,
                    hidden.Name,
                    hidden.Columns,
                    hidden.ReferencedTable,
                    hidden.ReferencedColumns
                )),
            ],
        };
}

/// <summary>主題をまたいで使う、同じ形の図を作る関数</summary>
internal static class ExpectationScenarios
{
    /// <summary>
    /// 主キー列 id（int・NULL 許容の宣言のまま主キー）と NULL 許容の列 value（型は指定）の表を足す
    /// </summary>
    public static Entity IdValueTable(ExpectationSchema s, string name, string valueType)
    {
        var id = ExpectationSchema.Nullable("id", "int");
        id.IsPrimaryKey = true;
        return s.Table(name, id, ExpectationSchema.Nullable("value", valueType));
    }

    /// <summary>
    /// customer(id) ← orders(customer_id) の表と外部キー FK_orders_customer を足す（主キー id は INT・customer_id は NULL 許容の INT）
    /// </summary>
    public static Relationship CustomerOrders(ExpectationSchema s)
    {
        s.Tbl("customer", ("id", "INT", true));
        s.Tbl("orders", ("id", "INT", true), ("customer_id", "INT", false));
        return s.Fk("customer", "orders", "FK_orders_customer", ("id", "customer_id"));
    }

    /// <summary>
    /// <see cref="CustomerOrders"/> に、customer の NULL 許容の列 code・kind（INT）と、orders の NULL 許容の列
    /// customer_code・customer_kind（INT）を足す（外部キーの追加の参照先を選ぶ形）
    /// </summary>
    public static void CustomerOrdersWithCodeAndKind(ExpectationSchema s)
    {
        CustomerOrders(s);
        s["customer"].Columns.Add(ExpectationSchema.Nullable("code", "INT"));
        s["customer"].Columns.Add(ExpectationSchema.Nullable("kind", "INT"));
        s["orders"].Columns.Add(ExpectationSchema.Nullable("customer_code", "INT"));
        s["orders"].Columns.Add(ExpectationSchema.Nullable("customer_kind", "INT"));
    }

    /// <summary>
    /// customer(id) と orders(id, customer_id) に、同じ子の列 orders.customer_id の外部キー 2 本を足す：FK_a は customer.id を参照し、
    /// FK_b は <paramref name="otherParent"/> が真なら表 other(id)（customer と orders の間に足す）の id を、偽なら customer.id を参照する
    /// （主キー id は INT・customer_id は NULL 許容の INT）
    /// </summary>
    public static (Relationship A, Relationship B) TwoForeignKeysOnSameColumn(
        ExpectationSchema s,
        bool otherParent
    )
    {
        s.Tbl("customer", ("id", "INT", true));

        if (otherParent)
        {
            s.Tbl("other", ("id", "INT", true));
        }

        s.Tbl("orders", ("id", "INT", true), ("customer_id", "INT", false));
        var a = s.Fk("customer", "orders", "FK_a", ("id", "customer_id"));
        var b = s.Fk(otherParent ? "other" : "customer", "orders", "FK_b", ("id", "customer_id"));
        return (a, b);
    }

    /// <summary>
    /// 複合主キー pair(a, b)（NOT NULL の INT・主キーの順序は宣言しない）を、ref(id, ra, rb) の外部キー FK_ref が (a, b) の並びで
    /// 参照する図を足す（ra・rb は NULL 許容の INT）
    /// </summary>
    public static Relationship PairReference(ExpectationSchema s)
    {
        s.Tbl("pair", ("a", "INT", true), ("b", "INT", true));
        s.Tbl("ref", ("id", "INT", true), ("ra", "INT", false), ("rb", "INT", false));
        return s.Fk("pair", "ref", "FK_ref", ("a", "ra"), ("b", "rb"));
    }

    /// <summary>
    /// 図を、取込が返すのと同じ形の DB 側の図にして足す：同じ表・列（同じ Id）で、外部キーは DB の名前（<paramref name="liveName"/>）を持ち、
    /// 一意制約は DDL が付けた合成名（図の対象 DBMS の上限に収めた名前）を持つ
    /// </summary>
    /// <param name="s">足す先（DB 側の図）</param>
    /// <param name="diagram">DDL で DB を作った図</param>
    /// <param name="liveName">外部キーごとの DB の名前</param>
    public static void AsImported(
        ExpectationSchema s,
        ErDiagram diagram,
        Func<Relationship, string> liveName
    )
    {
        var entities = diagram.Entities.Select(entity => entity.Clone(preserveId: true)).ToList();
        var relationships = diagram
            .Relationships.Select(rel => new Relationship
            {
                SourceEntityId = rel.SourceEntityId,
                TargetEntityId = rel.TargetEntityId,
                Type = rel.Type,
                ColumnPairs = rel.ColumnPairs.ToList(),
                ConstraintName = liveName(rel),
            })
            .ToList();

        foreach (var entity in entities)
        {
            foreach (var constraint in entity.UniqueConstraints)
            {
                var columnNames = constraint.ColumnIds.Select(id =>
                    entity.Columns.Single(column => column.Id == id).Name
                );
                constraint.Name = UniqueConstraint.SynthesizeName(
                    entity.TableName,
                    columnNames,
                    IdentifierLengthLimits.ForDbms(diagram.TargetDbms)
                );
            }
        }

        s.Adopt(entities, relationships);
    }

    /// <summary>
    /// 主キー 2 列（a・b・NOT NULL の INT）と NULL 許容の memo（TEXT）を持つ表 pair を、どの図にも足さずに作る
    /// （<paramref name="pkOrder"/> の列が主キーで、主キーの順序もその並び）
    /// </summary>
    public static Entity PairTable(string[] pkOrder)
    {
        var a = ExpectationSchema.NotNull("a", "INT");
        a.IsPrimaryKey = pkOrder.Contains("a");
        var b = ExpectationSchema.NotNull("b", "INT");
        b.IsPrimaryKey = pkOrder.Contains("b");
        var entity = ExpectationSchema.Detached(
            "pair",
            a,
            b,
            ExpectationSchema.Nullable("memo", "TEXT")
        );
        entity.PrimaryKeyColumnIds =
        [
            .. pkOrder.Select(name => entity.Columns.First(c => c.Name == name).Id),
        ];
        return entity;
    }
}

/// <summary>手で組む項目の部品（計画の段の行が <c>.Items(...)</c> の中で使う）</summary>
internal static class ExpectationItems
{
    /// <summary>種類・選択・表と、文に要るメンバー（表の定義・列・列名。要らない種類では省く）を持つ項目</summary>
    public static SchemaDiffItem Item(
        SchemaDiffKind kind,
        bool selected = true,
        string table = "T",
        Entity? entity = null,
        Column? column = null,
        string? columnName = null
    ) =>
        new()
        {
            Kind = kind,
            TableName = table,
            Entity = entity,
            Column = column,
            ColumnName = columnName,
            IsSelected = selected,
        };

    /// <summary>
    /// 外部キーの追加・削除の項目（表は子の表・親は列を持たない表 P・リレーションは名前も列の組も持たず、親子の表を項目の表に合わせる）
    /// </summary>
    public static SchemaDiffItem ForeignKey(SchemaDiffKind kind, string table = "T")
    {
        var parent = new Entity { TableName = "P" };
        var child = new Entity { TableName = table };

        return new()
        {
            Kind = kind,
            TableName = table,
            ParentEntity = parent,
            ChildEntity = child,
            Relationship = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
            },
            IsSelected = true,
        };
    }

    /// <summary>主キーの変更の項目（<paramref name="target"/> が新しい主キーの構成の源）</summary>
    public static SchemaDiffItem AlterPk(string table, Entity target, bool selected = true) =>
        new()
        {
            Kind = SchemaDiffKind.AlterPrimaryKey,
            TableName = table,
            Entity = target,
            IsSelected = selected,
        };

    /// <summary>列順の変更の項目（<paramref name="target"/> が目標の列順）</summary>
    public static SchemaDiffItem Reorder(string table, Entity target, bool selected = true) =>
        new()
        {
            Kind = SchemaDiffKind.ReorderColumns,
            TableName = table,
            Entity = target,
            IsSelected = selected,
        };

    /// <summary>
    /// 外部キーの追加の項目（表は子の表・リレーションは名前だけを持つ新しいもの・列ペアは「親の列, 子の列」）
    /// </summary>
    public static SchemaDiffItem AddForeignKey(
        Entity parent,
        Entity child,
        string name,
        params ForeignKeyColumnNamePair[] pairs
    ) =>
        new()
        {
            Kind = SchemaDiffKind.AddForeignKey,
            TableName = child.TableName,
            ParentEntity = parent,
            ChildEntity = child,
            Relationship = new Relationship { ConstraintName = name },
            ForeignKeyName = name,
            ForeignKeyColumnPairs = pairs,
            IsSelected = true,
        };

    /// <summary>一意制約の追加・削除の項目</summary>
    public static SchemaDiffItem Unique(
        SchemaDiffKind kind,
        string table,
        string? name,
        string[] columns,
        bool selected = true
    ) =>
        new()
        {
            Kind = kind,
            TableName = table,
            UniqueConstraintName = name,
            UniqueConstraintColumns = columns,
            IsSelected = selected,
        };
}
