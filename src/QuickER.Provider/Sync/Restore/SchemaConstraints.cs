using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Restore;

/// <summary>取込の結果と計画の文から、制約の記述（<see cref="SchemaConstraint"/>）を作る</summary>
public static class SchemaConstraints
{
    /// <summary>DB に在る制約の全部（表ごとに主キー・一意制約、その後に外部キー）</summary>
    /// <param name="import">取込の結果</param>
    /// <param name="capabilities">方言の宣言</param>
    public static IReadOnlyList<SchemaConstraint> Of(
        SchemaImportResult import,
        SyncDialectCapabilities capabilities
    )
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(capabilities);

        var live = LiveSchema.From(SyncPlanContext.FromImport(import))!;
        var limit = capabilities.IdentifierLengthLimit;
        var uniqueNames = ConstraintNames.ResolveUniqueConstraintNames(
            live.Entities,
            live.Relationships,
            limit
        );
        var foreignKeyNames = live.ForeignKeyNames(limit);
        var constraints = new List<SchemaConstraint>();

        foreach (var entity in live.Entities)
        {
            var primaryKey = entity.GetPrimaryKeyColumnsInOrder();

            if (primaryKey.Count > 0)
            {
                constraints.Add(
                    Key(
                        ConstraintNameKind.PrimaryKey,
                        entity.TableName,
                        live.PrimaryKeyName(entity.TableName),
                        [.. primaryKey.Select(c => c.Name)]
                    )
                );
            }

            foreach (var unique in entity.UniqueConstraints)
            {
                if (unique.TryResolveColumnNames(entity, out var columns))
                {
                    constraints.Add(
                        Key(
                            ConstraintNameKind.UniqueConstraint,
                            entity.TableName,
                            unique.Name ?? uniqueNames.GetValueOrDefault(unique),
                            columns
                        )
                    );
                }
            }
        }

        constraints.AddRange(
            live.ForeignKeys.Select(fk =>
                ForeignKey(
                    fk.Child.TableName,
                    fk.Parent.TableName,
                    foreignKeyNames.GetValueOrDefault(fk.Relationship),
                    fk.ColumnPairs,
                    fk.Relationship.OnDelete,
                    fk.Relationship.OnUpdate,
                    capabilities
                )
            )
        );
        return constraints;
    }

    /// <summary>付ける文が作る制約（ほかの文は <c>null</c>）</summary>
    /// <param name="step">文</param>
    /// <param name="capabilities">方言の宣言</param>
    internal static SchemaConstraint? AddedBy(
        SyncStep step,
        SyncDialectCapabilities capabilities
    ) =>
        step switch
        {
            AddPrimaryKeyStep s => Key(
                ConstraintNameKind.PrimaryKey,
                s.TableName,
                s.Name,
                s.Columns
            ),
            AddUniqueConstraintStep s => Key(
                ConstraintNameKind.UniqueConstraint,
                s.TableName,
                s.Name,
                s.Columns
            ),
            AddForeignKeyStep s => ForeignKey(
                s.ChildTable,
                s.ParentTable,
                s.Name,
                s.ColumnPairs,
                s.OnDelete,
                s.OnUpdate,
                capabilities
            ),
            _ => null,
        };

    /// <summary>表の定義と外部キーが持つ制約（表の作り直しの新しい定義）</summary>
    /// <param name="rebuild">作り直しの中身</param>
    /// <param name="capabilities">方言の宣言</param>
    internal static IEnumerable<SchemaConstraint> Of(
        TableRebuildPlan rebuild,
        SyncDialectCapabilities capabilities
    )
    {
        var primaryKey = rebuild.NewDefinition.GetPrimaryKeyColumnsInOrder();

        if (primaryKey.Count > 0)
        {
            yield return Key(
                ConstraintNameKind.PrimaryKey,
                rebuild.TableName,
                null,
                [.. primaryKey.Select(c => c.Name)]
            );
        }

        foreach (var unique in rebuild.NewDefinition.UniqueConstraints)
        {
            if (unique.TryResolveColumnNames(rebuild.NewDefinition, out var columns))
            {
                yield return Key(
                    ConstraintNameKind.UniqueConstraint,
                    rebuild.TableName,
                    unique.Name,
                    columns
                );
            }
        }

        foreach (var fk in rebuild.ForeignKeys)
        {
            yield return ForeignKey(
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
                fk.OnUpdate,
                capabilities
            );
        }
    }

    private static SchemaConstraint Key(
        ConstraintNameKind kind,
        string table,
        string? name,
        IReadOnlyList<string> columns
    ) =>
        new()
        {
            Kind = kind,
            Table = table,
            Name = name,
            Columns = columns,
        };

    private static SchemaConstraint ForeignKey(
        string child,
        string parent,
        string? name,
        IReadOnlyList<ForeignKeyColumnNamePair> pairs,
        ForeignKeyReferentialAction onDelete,
        ForeignKeyReferentialAction onUpdate,
        SyncDialectCapabilities capabilities
    ) =>
        new()
        {
            Kind = ConstraintNameKind.ForeignKey,
            Table = child,
            Name = name,
            Columns = [.. pairs.Select(p => p.ChildColumn)],
            ParentTable = parent,
            ParentColumns = [.. pairs.Select(p => p.ParentColumn)],
            OnDelete = capabilities.EffectiveOnDelete(onDelete),
            OnUpdate = capabilities.EffectiveOnUpdate(onUpdate),
        };
}
