using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>制約の種類</summary>
internal enum SyncFailureConstraintKind
{
    /// <summary>主キー</summary>
    PrimaryKey,

    /// <summary>一意制約</summary>
    UniqueConstraint,

    /// <summary>外部キー</summary>
    ForeignKey,
}

/// <summary>見立ての DB にある（か、外された）制約 1 つ</summary>
/// <remarks>同じ定義の制約が 2 本あっても別の物として追うので、等値は参照で比べる。</remarks>
internal sealed class SyncFailureConstraint
{
    /// <summary>種類</summary>
    public required SyncFailureConstraintKind Kind { get; init; }

    /// <summary>表（外部キーは子の表）</summary>
    public required string Table { get; init; }

    /// <summary>DB が覚える名前（名前を覚えない方言・主キーに名前の無い方言は <c>null</c>）</summary>
    public required string? Name { get; init; }

    /// <summary>構成列（外部キーは子の列。親の列と同じ位置で対応する）</summary>
    public required IReadOnlyList<string> Columns { get; init; }

    /// <summary>親の表（外部キーだけ）</summary>
    public string? ParentTable { get; init; }

    /// <summary>親の列（外部キーだけ）</summary>
    public IReadOnlyList<string> ParentColumns { get; init; } = [];

    /// <summary>DB で実際に効く ON DELETE</summary>
    public ForeignKeyReferentialAction OnDelete { get; init; }

    /// <summary>DB で実際に効く ON UPDATE</summary>
    public ForeignKeyReferentialAction OnUpdate { get; init; }

    /// <summary>この制約を付けた文の対の印（同期の前から在るか、対の無い文が付けたなら <c>null</c>）</summary>
    public ReaddPair? AddedWith { get; init; }

    /// <summary>この制約を付けた、利用者の選んだ項目（同期の前から在るか、計画器が付けたなら <c>null</c>）</summary>
    public SchemaDiffItem? AddedBy { get; init; }

    /// <summary>この制約を外した文の対の印（外れていないか、対の無い文が外したなら <c>null</c>）</summary>
    public ReaddPair? DroppedWith { get; set; }

    /// <summary>定義の綴り（名前は含まない。外部キーの列の組は並びを問わない）</summary>
    public string Definition =>
        field ??= Kind switch
        {
            SyncFailureConstraintKind.PrimaryKey => $"PRIMARY KEY {Key(Table)} ({Keys(Columns)})",
            SyncFailureConstraintKind.UniqueConstraint => $"UNIQUE {Key(Table)} ({Keys(Columns)})",
            _ => $"FOREIGN KEY {Key(Table)} -> {Key(ParentTable!)} ("
                + string.Join(
                    ", ",
                    Columns
                        .Zip(ParentColumns, (c, p) => $"{Key(c)}>{Key(p)}")
                        .Order(StringComparer.Ordinal)
                )
                + $") {OnDelete}/{OnUpdate}",
        };

    /// <inheritdoc />
    public override string ToString() => $"{Name ?? "(no name)"} {Definition}";

    private static string Key(string name) => SchemaNames.Key(name);

    private static string Keys(IEnumerable<string> names) => string.Join(", ", names.Select(Key));
}

/// <summary>
/// 計画の文を 1 つずつ当てる、DB に見立てた状態（表・列・主キー・一意制約・外部キー）
/// </summary>
/// <remarks>
/// <para>
/// 製品の位置の状態（<c>ConstraintState</c>）と、外れたままの制約の判定を使わない。製品は DB を読み直した結果の名前と定義で組にするが、
/// ここは「どの文がどの制約を外し、どの文が付けたか」を物として追うので、同じ誤りを両方がすることが無い。
/// </para>
/// <para>
/// 表・列の名前は <see cref="SchemaNames"/> で比べる。文の型を足したら <see cref="Apply"/> が例外で名指しする。
/// </para>
/// </remarks>
internal sealed class SyncFailureWorld
{
    private sealed record Table(string Name, List<Column> Columns)
    {
        public string Description { get; set; } = string.Empty;
    }

    private readonly SyncDialectCapabilities _capabilities;
    private readonly List<Table> _tables = [];
    private readonly Dictionary<Relationship, SyncFailureConstraint> _byRelationship = new(
        ReferenceEqualityComparer.Instance
    );

    private SyncFailureWorld(SyncDialectCapabilities capabilities) => _capabilities = capabilities;

    /// <summary>今在る制約（在った順、付いた順）</summary>
    public List<SyncFailureConstraint> Constraints { get; } = [];

    /// <summary>同期の前に在った制約</summary>
    public IReadOnlyList<SyncFailureConstraint> Before { get; private set; } = [];

    /// <summary>文を当てられなかった理由（在るはずの制約・表が無かった）</summary>
    public List<string> Problems { get; } = [];

    /// <summary>取込の結果から作る（名前の無い制約には、DDL が付ける名前を付ける）</summary>
    /// <param name="import">同期の前の取込の結果</param>
    /// <param name="capabilities">方言の宣言</param>
    public static SyncFailureWorld Of(
        SchemaImportResult import,
        SyncDialectCapabilities capabilities
    )
    {
        var world = new SyncFailureWorld(capabilities);
        var limit = capabilities.IdentifierLengthLimit;
        var uniqueNames = ConstraintNames.ResolveUniqueConstraintNames(
            import.Entities,
            import.Relationships,
            limit
        );
        var foreignKeyNames = ConstraintNames.ResolveForeignKeyNames(
            import.Entities,
            import.Relationships,
            limit
        );

        foreach (var entity in import.Entities)
        {
            world.AddTable(
                entity.TableName,
                entity,
                uniqueNames,
                import
                    .PrimaryKeyNames.FirstOrDefault(n =>
                        SchemaNames.AreSame(n.Table, entity.TableName)
                    )
                    .Name
            );
        }

        var byId = import.Entities.ToDictionary(e => e.Id);

        foreach (var relationship in import.Relationships)
        {
            if (
                relationship.IsLogical
                || relationship.Type == RelationshipType.ManyToMany
                || relationship.ColumnPairs.Count == 0
                || !byId.TryGetValue(relationship.SourceEntityId, out var parent)
                || !byId.TryGetValue(relationship.TargetEntityId, out var child)
            )
            {
                continue;
            }

            var constraint = world.ForeignKey(
                child.TableName,
                parent.TableName,
                foreignKeyNames.GetValueOrDefault(relationship),
                [
                    .. relationship.ColumnPairs.Select(p => new ForeignKeyColumnNamePair(
                        parent.Columns.Single(c => c.Id == p.SourceColumnId).Name,
                        child.Columns.Single(c => c.Id == p.TargetColumnId).Name
                    )),
                ],
                relationship.OnDelete,
                relationship.OnUpdate
            );
            world.Constraints.Add(constraint);
            world._byRelationship[relationship] = constraint;
        }

        world.Before = [.. world.Constraints];
        return world;
    }

    /// <summary>今の状態の写し（同期の前の制約は同じ物を指す。写しへ文を当てても、元は変わらない）</summary>
    public SyncFailureWorld Fork()
    {
        var fork = new SyncFailureWorld(_capabilities) { Before = Before };
        fork._tables.AddRange(
            _tables.Select(t => new Table(
                t.Name,
                [.. t.Columns.Select(c => c.Clone(preserveId: true))]
            )
            {
                Description = t.Description,
            })
        );
        fork.Constraints.AddRange(Constraints);
        return fork;
    }

    /// <summary>同期の前の制約はこの状態のまま、今の状態を読み直した DB にしたもの</summary>
    /// <param name="after">読み直した取込の結果</param>
    public SyncFailureWorld Reread(SchemaImportResult after)
    {
        var world = Of(after, _capabilities);
        world.Before = Before;
        return world;
    }

    /// <summary>製品の記述を、見立ての制約の綴りにする（一覧どうしを比べるため）</summary>
    /// <param name="constraint">製品の一覧の制約</param>
    public static string Describe(SchemaConstraint constraint) =>
        new SyncFailureConstraint
        {
            Kind = constraint.Kind switch
            {
                ConstraintNameKind.PrimaryKey => SyncFailureConstraintKind.PrimaryKey,
                ConstraintNameKind.UniqueConstraint => SyncFailureConstraintKind.UniqueConstraint,
                _ => SyncFailureConstraintKind.ForeignKey,
            },
            Table = constraint.Table,
            Name = constraint.Name,
            Columns = constraint.Columns,
            ParentTable = constraint.ParentTable,
            ParentColumns = constraint.ParentColumns,
            OnDelete = constraint.OnDelete,
            OnUpdate = constraint.OnUpdate,
        }.ToString();

    /// <summary>取込の結果のリレーションが表す、同期の前の外部キー（無ければ <c>null</c>）</summary>
    public SyncFailureConstraint? BeforeOf(Relationship relationship) =>
        _byRelationship.GetValueOrDefault(relationship);

    /// <summary>制約の表と列（外部キーは親も）が今も全部在るか</summary>
    public bool HasTablesAndColumnsOf(SyncFailureConstraint constraint) =>
        HasColumns(constraint.Table, constraint.Columns)
        && (
            constraint.ParentTable is not { } parent || HasColumns(parent, constraint.ParentColumns)
        );

    /// <summary>付ける文が作る制約（ほかの文は <c>null</c>）</summary>
    /// <param name="step">文</param>
    public SyncFailureConstraint? ConstraintAddedBy(SyncStep step) =>
        step switch
        {
            AddPrimaryKeyStep s => PrimaryKey(
                s.TableName,
                DefaultPrimaryKeyName(s.TableName) is { } defaultName
                    ? s.Name ?? defaultName
                    : null,
                s.Columns,
                s
            ),
            AddUniqueConstraintStep s => Unique(
                s.TableName,
                s.Name
                    ?? ConstraintNames.ResolveUniqueConstraintName(
                        null,
                        s.TableName,
                        s.Columns,
                        _capabilities.IdentifierLengthLimit
                    ),
                s.Columns,
                s
            ),
            AddForeignKeyStep s => ForeignKey(
                s.ChildTable,
                s.ParentTable,
                s.Name
                    ?? ConstraintNames.EffectiveForeignKey(
                        null,
                        s.ChildTable,
                        s.ParentTable,
                        _capabilities.IdentifierLengthLimit
                    ),
                s.ColumnPairs,
                s.OnDelete,
                s.OnUpdate,
                s
            ),
            _ => null,
        };

    /// <summary>外部キーの項目（追加・削除）の定義を、見立ての制約の形にする</summary>
    public SyncFailureConstraint ForeignKeyOf(SchemaDiffItem item) =>
        ForeignKey(
            item.ChildEntity!.TableName,
            item.ParentEntity!.TableName,
            // DB 側の図で名前の無い外部キーは、DB が覚える名前で引く（名前の無いままだと、同じ定義の 2 本のどちらを選んだかが分からない）
            item.ForeignKeyName
                ?? _byRelationship.GetValueOrDefault(item.Relationship!)?.Name,
            item.ForeignKeyColumnPairs,
            item.Relationship!.OnDelete,
            item.Relationship.OnUpdate
        );

    /// <summary>一意制約の項目（追加・削除）の定義を、見立ての制約の形にする</summary>
    public SyncFailureConstraint UniqueOf(SchemaDiffItem item) =>
        Unique(item.TableName, item.UniqueConstraintName, item.UniqueConstraintColumns);

    /// <summary>文 1 つを当てる</summary>
    /// <param name="step">文</param>
    /// <exception cref="InvalidOperationException">当て方を書いていない文の型のとき（黙って飛ばさない）</exception>
    public void Apply(SyncStep step)
    {
        switch (step)
        {
            case CreateTableStep s:
                AddTable(
                    s.TableName,
                    s.Definition,
                    s.UniqueConstraintNames,
                    DefaultPrimaryKeyName(s.TableName)
                );
                break;
            case DropTableStep s:
                RemoveTable(s.TableName);
                break;
            case AddColumnStep s:
                Find(s.TableName, step)?.Columns.Add(Stored(s.Column));
                break;
            case AlterColumnStep s:
                Replace(s.TableName, s.Column, step);
                break;
            case DropColumnStep s:
                DropColumn(s);
                break;
            case MoveColumnStep s:
                Move(s);
                break;
            case SetTableDescriptionStep s when Find(s.TableName, step) is { } table:
                table.Description = s.NewDescription ?? string.Empty;
                break;
            case SetColumnDescriptionStep s:
                Describe(s);
                break;
            case DropPrimaryKeyStep s:
                // 主キーの変更は、主キーの無い表でも外す文を持つ（SQL は在るときだけ外す）
                if (
                    Constraints.Find(c =>
                        c.Kind == SyncFailureConstraintKind.PrimaryKey && On(c, s.TableName)
                    ) is
                    { } primaryKey
                )
                {
                    Remove(primaryKey, step);
                }

                break;
            case DropUniqueConstraintStep s:
                Remove(
                    Named(SyncFailureConstraintKind.UniqueConstraint, s.TableName, s.Name)
                        ?? Constraints.Find(c =>
                            c.Definition == Unique(s.TableName, null, s.Columns).Definition
                        ),
                    step
                );
                break;
            case DropForeignKeyStep s:
                Remove(
                    Named(SyncFailureConstraintKind.ForeignKey, s.ChildTable, s.Name)
                        ?? Constraints.Find(c =>
                            c.Definition
                            == ForeignKey(
                                s.ChildTable,
                                s.ParentTable,
                                null,
                                s.ColumnPairs,
                                s.OnDelete,
                                s.OnUpdate
                            ).Definition
                        ),
                    step
                );
                break;
            case AddPrimaryKeyStep s:
                Constraints.Add(ConstraintAddedBy(step)!);
                // 主キーの列は、付けた時点で NOT NULL になる
                SetNotNull(s.TableName, s.Columns);
                break;
            case AddUniqueConstraintStep or AddForeignKeyStep:
                Constraints.Add(ConstraintAddedBy(step)!);
                break;
            case RebuildTableStep s:
                Rebuild(s.Rebuild);
                break;
            case SetTableDescriptionStep:
                break;
            default:
                throw new InvalidOperationException(
                    $"文の型 {step.GetType().Name} を見立ての状態に当てる方法が無い"
                );
        }
    }

    /// <summary>今の状態を、取込の結果の形にする（主キーの列は NOT NULL・識別子は新しい Guid）</summary>
    public SchemaImportResult ToImport()
    {
        var entities = new List<Entity>();
        var columnIds = new Dictionary<(string Table, string Column), Guid>();

        foreach (var table in _tables)
        {
            var entity = new Entity
            {
                TableName = table.Name,
                Description = table.Description,
                Columns = [.. table.Columns.Select(c => c.Clone(preserveId: false))],
            };

            foreach (var column in entity.Columns)
            {
                columnIds[(SchemaNames.Key(table.Name), SchemaNames.Key(column.Name))] = column.Id;
            }

            Guid IdOf(string column) =>
                columnIds[(SchemaNames.Key(table.Name), SchemaNames.Key(column))];

            foreach (var constraint in Constraints.Where(c => On(c, table.Name)))
            {
                if (constraint.Kind == SyncFailureConstraintKind.PrimaryKey)
                {
                    entity.PrimaryKeyColumnIds = [.. constraint.Columns.Select(IdOf)];

                    foreach (
                        var column in entity.Columns.Where(c =>
                            entity.PrimaryKeyColumnIds.Contains(c.Id)
                        )
                    )
                    {
                        column.IsPrimaryKey = true;
                        column.IsNullable = false;
                    }
                }
                else if (constraint.Kind == SyncFailureConstraintKind.UniqueConstraint)
                {
                    entity.UniqueConstraints.Add(
                        new UniqueConstraint
                        {
                            Name = constraint.Name,
                            ColumnIds = [.. constraint.Columns.Select(IdOf)],
                        }
                    );
                }
            }

            entities.Add(entity);
        }

        Entity EntityOf(string table) =>
            entities.Single(e => SchemaNames.AreSame(e.TableName, table));

        return new SchemaImportResult
        {
            AutoIncrementColumns = [],
            DatabaseObjects = [],
            Entities = entities,
            Relationships =
            [
                .. Constraints
                    .Where(c => c.Kind == SyncFailureConstraintKind.ForeignKey)
                    .Select(c => new Relationship
                    {
                        SourceEntityId = EntityOf(c.ParentTable!).Id,
                        TargetEntityId = EntityOf(c.Table).Id,
                        ConstraintName = c.Name,
                        OnDelete = c.OnDelete,
                        OnUpdate = c.OnUpdate,
                        ColumnPairs =
                        [
                            .. c.Columns.Zip(
                                c.ParentColumns,
                                (child, parent) =>
                                    new RelationshipColumnPair(
                                        columnIds[
                                            (
                                                SchemaNames.Key(c.ParentTable),
                                                SchemaNames.Key(parent)
                                            )
                                        ],
                                        columnIds[
                                            (SchemaNames.Key(c.Table), SchemaNames.Key(child))
                                        ]
                                    )
                            ),
                        ],
                    }),
            ],
            PrimaryKeyNames =
            [
                .. Constraints
                    .Where(c => c is { Kind: SyncFailureConstraintKind.PrimaryKey, Name: not null })
                    .Select(c => new ConstraintNameUse(
                        c.Name!,
                        c.Table,
                        ConstraintNameKind.PrimaryKey
                    )),
            ],
        };
    }

    private static bool On(SyncFailureConstraint constraint, string table) =>
        SchemaNames.AreSame(constraint.Table, table);

    private bool HasColumns(string table, IReadOnlyList<string> columns) =>
        _tables.Find(t => SchemaNames.AreSame(t.Name, table)) is { } found
        && columns.All(name => found.Columns.Any(c => SchemaNames.AreSame(c.Name, name)));

    private Table? Find(string table, SyncStep step)
    {
        var found = _tables.Find(t => SchemaNames.AreSame(t.Name, table));

        if (found is null)
        {
            Problems.Add($"{step.GetType().Name}: the table {table} does not exist");
        }

        return found;
    }

    private SyncFailureConstraint? Named(
        SyncFailureConstraintKind kind,
        string table,
        string? name
    ) =>
        // 名前の大文字小文字を区別する方言では、綴りだけが違う 2 本が在りうるので、綴りまで同じものを先に取る
        name is null
            ? null
            : Constraints.Find(c => c.Kind == kind && On(c, table) && c.Name == name)
                ?? Constraints.Find(c =>
                    c.Kind == kind
                    && On(c, table)
                    && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)
                );

    private void Remove(SyncFailureConstraint? constraint, SyncStep step)
    {
        if (constraint is null)
        {
            Problems.Add($"{step}: the constraint to drop does not exist");
            return;
        }

        constraint.DroppedWith = step.Pair;
        Constraints.Remove(constraint);
    }

    private void RemoveTable(string table)
    {
        _tables.RemoveAll(t => SchemaNames.AreSame(t.Name, table));
        Constraints.RemoveAll(c =>
            On(c, table) || c.ParentTable is { } parent && SchemaNames.AreSame(parent, table)
        );
    }

    private void DropColumn(DropColumnStep step)
    {
        Find(step.TableName, step)
            ?.Columns.RemoveAll(c => SchemaNames.AreSame(c.Name, step.ColumnName));
        Constraints.RemoveAll(c => !HasTablesAndColumnsOf(c));
    }

    private void Replace(string tableName, Column column, SyncStep step)
    {
        if (Find(tableName, step) is not { } table)
        {
            return;
        }

        var index = table.Columns.FindIndex(c => SchemaNames.AreSame(c.Name, column.Name));

        if (index < 0)
        {
            Problems.Add($"{step.GetType().Name}: the column {tableName}.{column.Name} is missing");
            return;
        }

        var current = table.Columns[index];
        var altered = Stored(column);
        altered.IsComputed = current.IsComputed;
        altered.IsIdentity = current.IsIdentity;
        altered.Description = current.Description;
        table.Columns[index] = altered;
    }

    private void Move(MoveColumnStep step)
    {
        if (Find(step.TableName, step) is not { } table)
        {
            return;
        }

        var column = table.Columns.Find(c => SchemaNames.AreSame(c.Name, step.Column.Name))!;
        table.Columns.Remove(column);
        table.Columns.Insert(
            step.AfterColumn is null
                ? 0
                : table.Columns.FindIndex(c => SchemaNames.AreSame(c.Name, step.AfterColumn)) + 1,
            column
        );
    }

    private void Describe(SetColumnDescriptionStep step)
    {
        if (
            Find(step.TableName, step)
                ?.Columns.Find(c => SchemaNames.AreSame(c.Name, step.ColumnName)) is
            { } column
        )
        {
            column.Description = step.NewDescription ?? string.Empty;
        }
    }

    private void SetNotNull(string table, IReadOnlyList<string> columns)
    {
        foreach (
            var column in _tables
                .Where(t => SchemaNames.AreSame(t.Name, table))
                .SelectMany(t => t.Columns)
                .Where(c => columns.Any(name => SchemaNames.AreSame(name, c.Name)))
        )
        {
            column.IsNullable = false;
        }
    }

    private void Rebuild(TableRebuildPlan rebuild)
    {
        _tables.RemoveAll(t => SchemaNames.AreSame(t.Name, rebuild.TableName));
        Constraints.RemoveAll(c => On(c, rebuild.TableName));
        AddTable(rebuild.TableName, rebuild.NewDefinition, null, null);
        Constraints.AddRange(
            rebuild.ForeignKeys.Select(fk =>
                ForeignKey(
                    rebuild.TableName,
                    fk.ParentTable,
                    fk.ConstraintName,
                    [
                        .. fk.ParentColumns.Zip(
                            fk.ChildColumns,
                            (parent, child) => new ForeignKeyColumnNamePair(parent, child)
                        ),
                    ],
                    fk.OnDelete,
                    fk.OnUpdate
                )
            )
        );
    }

    private void AddTable(
        string name,
        Entity definition,
        IReadOnlyDictionary<UniqueConstraint, string>? uniqueNames,
        string? primaryKeyName
    )
    {
        _tables.Add(
            new Table(name, [.. definition.Columns.Select(Stored)])
            {
                Description = definition.Description,
            }
        );
        var primaryKey = definition.GetPrimaryKeyColumnsInOrder();

        if (primaryKey.Count > 0)
        {
            Constraints.Add(PrimaryKey(name, primaryKeyName, [.. primaryKey.Select(c => c.Name)]));
        }

        foreach (var unique in definition.UniqueConstraints.Where(u => !u.IsLogical))
        {
            if (!unique.TryResolveColumnNames(definition, out var columns))
            {
                continue;
            }

            var constraint = Unique(
                name,
                uniqueNames?.GetValueOrDefault(unique)
                    ?? ConstraintNames.ResolveUniqueConstraintName(
                        unique.Name,
                        name,
                        columns,
                        _capabilities.IdentifierLengthLimit
                    ),
                columns
            );

            // 主キーと同じ列の並びの一意制約を持てない方言では、表を作る文が書かない
            if (
                _capabilities.SupportsUniqueConstraintOnPrimaryKey
                || !SameColumns(constraint.Columns, [.. primaryKey.Select(c => c.Name)])
            )
            {
                Constraints.Add(constraint);
            }
        }
    }

    /// <summary>同じ列が同じ並びか（並びだけが違う主キーと一意制約は、どの方言も並んで持てる）</summary>
    public static bool SameColumns(IReadOnlyList<string> first, IReadOnlyList<string> second) =>
        first
            .Select(SchemaNames.Key)
            .SequenceEqual(second.Select(SchemaNames.Key), StringComparer.Ordinal);

    /// <summary>DB が覚える列の形にする（主キーの列は NOT NULL。主キーは制約の側だけが持つ）</summary>
    private static Column Stored(Column column)
    {
        var stored = column.Clone(preserveId: false);
        stored.IsNullable = ColumnNullability.AllowsNull(column);
        stored.IsPrimaryKey = false;
        return stored;
    }

    private string? DefaultPrimaryKeyName(string table) =>
        _capabilities.ConstraintNameScope
            is ConstraintNameScope.None
                or ConstraintNameScope.ForeignKeysInSchemaAnyInTable
            ? null
            : ConstraintNames.PrimaryKey(table, _capabilities.IdentifierLengthLimit);

    /// <summary>主キーの制約を作る</summary>
    /// <param name="table">表</param>
    /// <param name="name">DB が覚える名前</param>
    /// <param name="columns">構成列</param>
    /// <param name="step">付けた文（同期の前から在るなら <c>null</c>）</param>
    public static SyncFailureConstraint PrimaryKey(
        string table,
        string? name,
        IReadOnlyList<string> columns,
        SyncStep? step = null
    ) =>
        new()
        {
            Kind = SyncFailureConstraintKind.PrimaryKey,
            Table = table,
            Name = name,
            Columns = columns,
            AddedWith = step?.Pair,
            AddedBy = (step?.Origin as SelectedOrigin)?.Item,
        };

    private static SyncFailureConstraint Unique(
        string table,
        string? name,
        IReadOnlyList<string> columns,
        SyncStep? step = null
    ) =>
        new()
        {
            Kind = SyncFailureConstraintKind.UniqueConstraint,
            Table = table,
            Name = name,
            Columns = columns,
            AddedWith = step?.Pair,
            AddedBy = (step?.Origin as SelectedOrigin)?.Item,
        };

    private SyncFailureConstraint ForeignKey(
        string child,
        string parent,
        string? name,
        IReadOnlyList<ForeignKeyColumnNamePair> pairs,
        ForeignKeyReferentialAction onDelete,
        ForeignKeyReferentialAction onUpdate,
        SyncStep? step = null
    ) =>
        new()
        {
            Kind = SyncFailureConstraintKind.ForeignKey,
            Table = child,
            Name = name,
            Columns = [.. pairs.Select(p => p.ChildColumn)],
            ParentTable = parent,
            ParentColumns = [.. pairs.Select(p => p.ParentColumn)],
            OnDelete = _capabilities.EffectiveOnDelete(onDelete),
            OnUpdate = _capabilities.EffectiveOnUpdate(onUpdate),
            AddedWith = step?.Pair,
            AddedBy = (step?.Origin as SelectedOrigin)?.Item,
        };
}
