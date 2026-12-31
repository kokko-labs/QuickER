using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>流す前の知らせ（<see cref="DetachedConstraintNotice"/>）を、テストが比べる形へ写す</summary>
/// <remarks>
/// 知らせが正しいかは関係 N8（<see cref="SyncDetachNoticeRelation"/>）が独立に確かめる。ここは、ほかの照合（期待の行・表明 1b・規則 L1・
/// 静的な規則 D9）が、知らせが名指しする制約を引くための読み口。
/// </remarks>
internal static class SyncDetachNoticeText
{
    /// <summary>主キーの名前の代わりの語（DB が付けた主キーの名前は、行の期待に書かない）</summary>
    private const string PrimaryKey = "PRIMARY KEY";

    /// <summary>知らせる制約（文の順）</summary>
    /// <param name="plan">計画</param>
    /// <param name="before">同期の前の取込の結果</param>
    /// <param name="capabilities">方言の宣言</param>
    public static IReadOnlyList<PlannedConstraintDrop> Of(
        SyncPlan plan,
        SchemaImportResult before,
        SyncDialectCapabilities capabilities
    ) =>
        DetachedConstraintNotice.Of(
            PlannedConstraintChanges.Of(
                plan,
                SchemaConstraints.Of(before, capabilities),
                capabilities
            ),
            capabilities
        );

    /// <summary>網の DB の図で組んだ計画が知らせる制約（文の順）</summary>
    /// <param name="dialect">方言名か能力の組の名前</param>
    /// <param name="world">DB の今の図</param>
    /// <param name="plan">計画</param>
    public static IReadOnlyList<PlannedConstraintDrop> Of(
        string dialect,
        ExpectationWorld world,
        SyncPlan plan
    ) =>
        Of(
            plan,
            ImportOf(
                dialect,
                world.Live.Entities,
                world.Live.Relationships,
                world.Live.PrimaryKeyNames,
                world.Live.AutoIncrementColumns
            ),
            world.Capabilities
        );

    /// <summary>期待の行の 1 行（<c>{行き先}({表}): {制約の名前か PRIMARY KEY}</c>）</summary>
    /// <param name="drop">知らせる制約</param>
    public static string Line(PlannedConstraintDrop drop) =>
        $"{drop.Kind}({drop.Constraint.Table}): {NameOf(drop.Constraint)}";

    /// <summary>実 DB の表明 1b の照合キー（主キーは表・一意制約は表と列の集合・外部キーは表と名前。小文字）</summary>
    /// <param name="drops">知らせる制約</param>
    public static HashSet<string> KeysOf(IEnumerable<PlannedConstraintDrop> drops) =>
        drops
            .Select(d => d.Constraint)
            .Select(c =>
                c.Kind switch
                {
                    ConstraintNameKind.PrimaryKey => $"PK|{Lower(c.Table)}",
                    ConstraintNameKind.UniqueConstraint =>
                        $"UQ|{Lower(c.Table)}|{string.Join(",", c.Columns.Select(Lower).Order(StringComparer.Ordinal))}",
                    _ => $"FK|{Lower(c.Table)}|{Lower(c.Name ?? string.Empty)}",
                }
            )
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>静的な規則の身元（<c>PK 表</c>・<c>UQ 表.名前</c>・<c>FK 表.名前</c>。小文字）</summary>
    /// <param name="drops">知らせる制約</param>
    public static HashSet<string> IdentitiesOf(IEnumerable<PlannedConstraintDrop> drops) =>
        drops
            .Select(d => d.Constraint)
            .Select(c =>
                c.Kind switch
                {
                    ConstraintNameKind.PrimaryKey => $"PK {Lower(c.Table)}",
                    ConstraintNameKind.UniqueConstraint =>
                        $"UQ {Lower(c.Table)}.{Lower(c.Name ?? string.Empty)}",
                    _ => $"FK {Lower(c.Table)}.{Lower(c.Name ?? string.Empty)}",
                }
            )
            .ToHashSet(StringComparer.Ordinal);

    private static string Lower(string text) => text.Trim().ToLowerInvariant();

    /// <summary>名前の表記（主キーは <c>PRIMARY KEY</c>・名前の無い制約は空）</summary>
    /// <param name="constraint">制約</param>
    public static string NameOf(SchemaConstraint constraint) =>
        constraint.Kind == ConstraintNameKind.PrimaryKey
            ? PrimaryKey
            : constraint.Name ?? string.Empty;

    /// <summary>図の組から、知らせが読む取込の結果を作る（DB を使わない網のため）</summary>
    /// <param name="dialect">方言名か能力の組の名前</param>
    /// <param name="entities">DB の今の表</param>
    /// <param name="relationships">DB の今の外部キー</param>
    /// <param name="primaryKeyNames">既定名と違う名前を持つ主キー（キーは表名）</param>
    /// <param name="autoIncrementColumns">自動採番の列</param>
    public static SchemaImportResult ImportOf(
        string dialect,
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        IReadOnlyDictionary<string, string>? primaryKeyNames = null,
        IReadOnlyList<SchemaAutoIncrementColumn>? autoIncrementColumns = null
    ) =>
        new()
        {
            Entities = [.. entities],
            Relationships = [.. relationships],
            PrimaryKeyNames = SyncPlanFuzzDialect.PrimaryKeyNames(
                dialect,
                entities,
                primaryKeyNames ?? new Dictionary<string, string>()
            ),
            AutoIncrementColumns = [.. autoIncrementColumns ?? []],
            DatabaseObjects = [],
        };
}
