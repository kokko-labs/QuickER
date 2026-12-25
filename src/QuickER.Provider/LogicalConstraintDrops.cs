using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>図の論理の制約と同じ列の DB の制約（差分が削除を出さない制約）の照合</summary>
/// <remarks>
/// <para>
/// 差分（<see cref="SchemaDiffService.Compute"/>）は図から論理の制約を取り除いて比べる（<see cref="LogicalConstraints.ForDatabase(IReadOnlyList{Entity}, IReadOnlyList{Relationship})"/>）。
/// そのままでは、論理にした制約と同じ DB の制約が「図に無い制約」として削除の項目になる。
/// 論理の制約は「DB で制約を作らない・消さない」の意味なので、DB の同じ列の制約の純粋な削除（外部キー・一意制約）を外す。
/// </para>
/// <para>
/// 照らすのは列だけで、名前・参照アクションは見ない。外部キーは子の表・親の表・列ペアの集合、一意制約は表と列の集合（並びを問わない）。
/// 並びを問わないのは、論理にしただけで DB の制約が消えるのを防ぐ側（消さない側）に合わせるため。名前だけ合う別の列の制約は今どおり削除を出す。
/// 名前は <see cref="SchemaNames.Key"/> で畳んで比べる（差分が表と列を組む <see cref="NameLookup{T}"/> と同じ同一性）。
/// </para>
/// <para>
/// 作り直し（<see cref="SchemaDiffKind.AlterForeignKey"/>・<see cref="SchemaDiffKind.AlterUniqueConstraint"/>）は外さない。
/// 図の本物の制約がその名前を使うので、DB の制約は外れないと付けられない。差分が作り直しへ畳んだ後に、純粋な削除だけを外す。
/// </para>
/// <para>
/// Provider の中で <c>IsLogical</c> を読むのは、ここと取込のマージ（<see cref="DiagramMergeReconciler"/>）と図の構造の指紋（<see cref="SchemaSignature"/>）だけ。
/// 計画器（<c>SyncPlanner</c> 以降）は外した項目を知らず、残る DB の制約を在るものとして数える。
/// </para>
/// </remarks>
internal sealed class LogicalConstraintDrops
{
    private readonly HashSet<string> _foreignKeys;
    private readonly HashSet<string> _uniqueConstraints;

    private LogicalConstraintDrops(HashSet<string> foreignKeys, HashSet<string> uniqueConstraints)
    {
        _foreignKeys = foreignKeys;
        _uniqueConstraints = uniqueConstraints;
    }

    /// <summary>図の論理の制約から照合のキーを集める</summary>
    /// <param name="entities">図の表（論理の制約を取り除く前）</param>
    /// <param name="relationships">図のリレーション（論理の制約を取り除く前）</param>
    /// <param name="defaultSchema">DB の取込が表の名前から省く既定のスキーマ（宣言しない方言は <c>null</c>。差分の項目は DB の綴りで表を書く）</param>
    /// <remarks>
    /// 親子・列を解決できない論理のリレーション（多対多・列ペア 0 件を含む）と、構成列を解決できない論理の一意制約は数えない
    /// （DB の外部キー・一意制約と同じ列を持つと言えない）。
    /// </remarks>
    public static LogicalConstraintDrops Collect(
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        string? defaultSchema
    )
    {
        // 鍵は SchemaNames.Key で正規化した名前から組むので、集合は序数で比べる
        var foreignKeys = new HashSet<string>(StringComparer.Ordinal);
        var uniqueConstraints = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var fk in ForeignKeyColumnPairResolver.ResolveAll(
                relationships.Where(r => r.IsLogical),
                entities
            )
        )
        {
            foreignKeys.Add(
                ForeignKeyKey(
                    DefaultSchemaTables.WithoutDefaultSchema(fk.Child.TableName, defaultSchema),
                    DefaultSchemaTables.WithoutDefaultSchema(fk.Parent.TableName, defaultSchema),
                    fk.ColumnPairs
                )
            );
        }

        foreach (var entity in entities)
        {
            foreach (var constraint in entity.UniqueConstraints)
            {
                if (
                    constraint.IsLogical
                    && constraint.TryResolveColumnNames(entity, out var columns)
                )
                {
                    uniqueConstraints.Add(
                        UniqueConstraintKey(
                            DefaultSchemaTables.WithoutDefaultSchema(
                                entity.TableName,
                                defaultSchema
                            ),
                            columns
                        )
                    );
                }
            }
        }

        return new LogicalConstraintDrops(foreignKeys, uniqueConstraints);
    }

    /// <summary>
    /// 項目が論理の制約と同じ列の DB の制約の純粋な削除か（<see cref="SchemaDiffKind.DropForeignKey"/> か
    /// <see cref="SchemaDiffKind.DropUniqueConstraint"/> で、列が論理の制約と合う）
    /// </summary>
    /// <param name="item">差分の項目</param>
    public bool Covers(SchemaDiffItem item) =>
        item.Kind switch
        {
            SchemaDiffKind.DropForeignKey => item.ChildEntity is { } child
                && item.ParentEntity is { } parent
                && _foreignKeys.Contains(
                    ForeignKeyKey(child.TableName, parent.TableName, item.ForeignKeyColumnPairs)
                ),
            SchemaDiffKind.DropUniqueConstraint => _uniqueConstraints.Contains(
                UniqueConstraintKey(item.TableName, item.UniqueConstraintColumns)
            ),
            _ => false,
        };

    /// <summary>外部キーの照合のキー（子の表・親の表・列ペアの集合）</summary>
    private static string ForeignKeyKey(
        string childTable,
        string parentTable,
        IEnumerable<ForeignKeyColumnNamePair> pairs
    ) =>
        SignatureText.Part(SchemaNames.Key(childTable))
        + SignatureText.Part(SchemaNames.Key(parentTable))
        + string.Concat(
            pairs
                .Select(pair =>
                    SignatureText.Part(SchemaNames.Key(pair.ChildColumn))
                    + SignatureText.Part(SchemaNames.Key(pair.ParentColumn))
                )
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        );

    /// <summary>一意制約の照合のキー（表と列の集合）</summary>
    private static string UniqueConstraintKey(string table, IEnumerable<string> columns) =>
        SignatureText.Part(SchemaNames.Key(table))
        + string.Concat(
            columns
                .Select(column => SignatureText.Part(SchemaNames.Key(column)))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        );
}
