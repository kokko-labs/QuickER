using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>リレーションが生成コードのナビゲーションを作れるかの判定の結果</summary>
internal enum NavigableRelationshipKind
{
    /// <summary>ナビゲーションを作る（列ペアがちょうど 1 組で、両端の表と列を解決できる）</summary>
    Navigable,

    /// <summary>多対多（中間テーブルを介する設計のため直接ナビゲーションを作らない）</summary>
    ManyToMany,

    /// <summary>両端の表のどちらかが図に無い</summary>
    EndpointMissing,

    /// <summary>複合外部キー（列ペア 2 組以上。生成 Repository が単一キー前提のため対象外）</summary>
    Composite,

    /// <summary>列ペアが無いか、列ペアの列を解決できない</summary>
    KeyUnknown,
}

/// <summary>ナビゲーションを作れるリレーションの両端（表と列）</summary>
internal sealed record NavigableRelationshipEnds(
    Entity Source,
    Entity Target,
    Column PrincipalColumn,
    Column DependentColumn
);

/// <summary>
/// リレーションが生成コードのナビゲーションを作れるかの判定の正本
/// </summary>
/// <remarks>
/// <para>
/// ナビゲーションの解決（<c>CSharpGenerationModelBuilder.ResolveAllNavigations</c>）・名前付け
/// （<c>ResolveNavigationNames</c>）・名前付きクエリの Include の判定（<see cref="Queries.QueryIncludeRules"/>）が
/// 同じ規則を通す（写しを作ると、Include が指せるナビゲーションと生成されるナビゲーションが食い違う）。
/// 判定の順は多対多 → 両端の表 → 複合 → 列の解決で、生成の警告の種類を決める。
/// 自己参照（親と子が同じ表）は子の一覧のナビゲーションだけを作る（親参照を作らない）。それは
/// <see cref="HasParentReference"/> が答える。
/// </para>
/// </remarks>
internal static class NavigableRelationship
{
    /// <summary>リレーションを判定し、ナビゲーションを作れるなら両端を返す</summary>
    /// <param name="relationship">判定するリレーション</param>
    /// <param name="entitiesById">図の表（Id で引く）</param>
    /// <param name="ends">ナビゲーションを作れるときの両端（作れないときは null）</param>
    /// <returns>判定の結果</returns>
    public static NavigableRelationshipKind Classify(
        Relationship relationship,
        IReadOnlyDictionary<Guid, Entity> entitiesById,
        out NavigableRelationshipEnds? ends
    )
    {
        ends = null;

        if (relationship.Type == RelationshipType.ManyToMany)
        {
            return NavigableRelationshipKind.ManyToMany;
        }

        if (
            !entitiesById.TryGetValue(relationship.SourceEntityId, out var source)
            || !entitiesById.TryGetValue(relationship.TargetEntityId, out var target)
        )
        {
            return NavigableRelationshipKind.EndpointMissing;
        }

        if (relationship.ColumnPairs.Count > 1)
        {
            return NavigableRelationshipKind.Composite;
        }

        // 列ペアが唯一の正本（主キー・IsForeignKey フラグによる推測フォールバックは行わない）
        var columnPair = relationship.ColumnPairs.FirstOrDefault();
        var principalColumn = columnPair is null
            ? null
            : source.Columns.FirstOrDefault(column => column.Id == columnPair.SourceColumnId);
        var dependentColumn = columnPair is null
            ? null
            : target.Columns.FirstOrDefault(column => column.Id == columnPair.TargetColumnId);

        if (principalColumn is null || dependentColumn is null)
        {
            return NavigableRelationshipKind.KeyUnknown;
        }

        ends = new NavigableRelationshipEnds(source, target, principalColumn, dependentColumn);
        return NavigableRelationshipKind.Navigable;
    }

    /// <summary>ナビゲーションを作れるリレーションが、子の表に親参照のナビゲーションを作るか（自己参照は作らない）</summary>
    public static bool HasParentReference(NavigableRelationshipEnds ends) =>
        ends.Source.Id != ends.Target.Id;
}
