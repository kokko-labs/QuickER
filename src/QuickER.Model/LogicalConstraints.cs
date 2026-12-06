namespace QuickER.Model;

/// <summary>論理の制約（DB に作らない外部キー・一意制約）を取り除いた「DB の図」を作る関数の正本</summary>
/// <remarks>
/// <para>
/// 論理の制約は <see cref="Relationship.IsLogical"/> / <see cref="UniqueConstraint.IsLogical"/> が真の制約で、図の上と生成コードでは
/// 本物の制約と同じに扱い、DB には作らない。DDL 生成の入口（Provider の <c>DdlGeneratorBase.Build</c>・<c>SqliteDdlGenerator.Build</c>）と
/// 差分の入口（<c>SchemaDiffService.Compute</c>）がここで DB の図を 1 回だけ作り、その先の DDL・差分・同期の計画は論理の制約を見ない。
/// 名前の解決（<see cref="ConstraintNames.ResolveForeignKeyNames"/>・<see cref="ConstraintNames.ResolveUniqueConstraintNames"/>）も、
/// 本物の制約の名前をこの図で決める（論理の制約があってもなくても本物の制約の名前が変わらない）。
/// </para>
/// <para>
/// 図は書き換えない。論理の制約を持たない表・図は元のインスタンスをそのまま返す（論理の制約を使わない図の出力は変わらず、複製の費用も無い）。
/// 論理の一意制約を持つ表は <see cref="Entity.WithUniqueConstraints"/> の浅い複製（列は同じインスタンス）にする。
/// </para>
/// </remarks>
public static class LogicalConstraints
{
    /// <summary>図から論理の外部キー・一意制約を取り除いた DB の図を返す（論理の制約が無ければ同じインスタンス）</summary>
    /// <param name="diagram">図</param>
    public static ErDiagram ForDatabase(ErDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        var (entities, relationships) = ForDatabase(diagram.Entities, diagram.Relationships);

        if (
            ReferenceEquals(entities, diagram.Entities)
            && ReferenceEquals(relationships, diagram.Relationships)
        )
        {
            return diagram;
        }

        return diagram.WithEntities(entities.ToList()).WithRelationships(relationships.ToList());
    }

    /// <summary>
    /// 表とリレーションの一覧から論理の外部キー・一意制約を取り除いた一覧を返す（論理の制約が無い一覧は同じインスタンス）
    /// </summary>
    /// <param name="entities">表</param>
    /// <param name="relationships">リレーション</param>
    public static (
        IReadOnlyList<Entity> Entities,
        IReadOnlyList<Relationship> Relationships
    ) ForDatabase(IReadOnlyList<Entity> entities, IReadOnlyList<Relationship> relationships)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(relationships);

        IReadOnlyList<Entity> databaseEntities = entities.Any(HasLogicalUniqueConstraint)
            ? entities.Select(WithoutLogicalUniqueConstraints).ToList()
            : entities;
        IReadOnlyList<Relationship> databaseRelationships = relationships.Any(relationship =>
            relationship.IsLogical
        )
            ? relationships.Where(relationship => !relationship.IsLogical).ToList()
            : relationships;

        return (databaseEntities, databaseRelationships);
    }

    /// <summary>図が論理の制約を持つか（論理のリレーションか、論理の一意制約を持つ表がある）</summary>
    /// <param name="diagram">図</param>
    /// <remarks>
    /// 論理の印を書けない形式（DBML・Mermaid）の欠落の告知（<c>DetectOmissions</c>）が、図の中身から判定するのに使う。
    /// </remarks>
    public static bool HasAny(ErDiagram diagram) =>
        diagram.Relationships.Any(relationship => relationship.IsLogical)
        || diagram.Entities.Any(HasLogicalUniqueConstraint);

    /// <summary>表が論理の一意制約を持つか</summary>
    private static bool HasLogicalUniqueConstraint(Entity entity) =>
        entity.UniqueConstraints.Any(constraint => constraint.IsLogical);

    /// <summary>論理の一意制約を除いた表（論理の一意制約が無ければ同じインスタンス）</summary>
    /// <param name="entity">表</param>
    /// <remarks>
    /// <para>
    /// 表 1 つの DB の形。<see cref="ForDatabase(ErDiagram)"/> が表ごとに通すのと同じ関数で、図全体を作らずに
    /// 表 1 つだけを DB の形で読みたい所（ツールの <c>add_relationship</c> が、参照先の列が DB で候補キーかを
    /// <see cref="Entity.IsCandidateKey"/> で判定する所＝MCP のホストと内蔵チャットのホストの 2 か所）が呼ぶ。
    /// </para>
    /// <para>
    /// 論理の一意制約だけで一意になる列は DB では一意でないので、本物の外部キーの参照先として DB が断る。
    /// 判定を元の表で行うと、その形に注意文が付かない。
    /// </para>
    /// </remarks>
    public static Entity WithoutLogicalUniqueConstraints(Entity entity) =>
        HasLogicalUniqueConstraint(entity)
            ? entity.WithUniqueConstraints(
                entity.UniqueConstraints.Where(constraint => !constraint.IsLogical).ToList()
            )
            : entity;
}
