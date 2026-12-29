using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using QuickER.Model;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>DB の取り直しで、値をどちらから採るか</summary>
internal enum MergeOwner
{
    /// <summary>DB が決める（図の値は取込の値に置き換わる）</summary>
    Database,

    /// <summary>図が持つ（DB に現れないので、取り直しの後も残るか、消えると名指しする）</summary>
    Diagram,

    /// <summary>方言の DB が持てない値だけ図が持つ（持てる値は DB が決める）</summary>
    DiagramWhenDatabaseCannotHold,

    /// <summary>ほかの値から導く（それ自体を利用者が失うことはない）</summary>
    Derived,
}

/// <summary>図の型の公開プロパティ 1 つの持ち主</summary>
/// <param name="Type">図の型</param>
/// <param name="Property">プロパティの名前</param>
/// <param name="Owner">持ち主</param>
/// <param name="Reason">その持ち主とする理由</param>
/// <param name="Facets">値が残ることを流して確かめる面（図が持つなら 1 つ以上）</param>
internal sealed record MergeOwnership(
    Type Type,
    string Property,
    MergeOwner Owner,
    string Reason,
    params MergeFacet[] Facets
);

/// <summary>図の型の公開プロパティの全部の、DB の取り直しでの持ち主の宣言</summary>
/// <remarks>
/// 図の型にプロパティを足すと、ここに持ち主を書くまで <see cref="MergeOwnershipTests"/> が赤になる。図が持つと答えたら、
/// 値が残ることを確かめる面（<see cref="MergeFacet"/>）も要る。
/// </remarks>
internal static class MergeOwnershipDeclarations
{
    /// <summary>照合する図の型</summary>
    public static IReadOnlyList<Type> Types { get; } =
    [
        typeof(ErDiagram),
        typeof(Entity),
        typeof(Column),
        typeof(UniqueConstraint),
        typeof(Relationship),
        typeof(RelationshipColumnPair),
    ];

    /// <summary>宣言の全部</summary>
    public static IReadOnlyList<MergeOwnership> All { get; } =
    [
        new(
            typeof(ErDiagram),
            nameof(ErDiagram.TargetDbms),
            MergeOwner.Database,
            "取り込んだ DB の方言になる（マージの結果は方言を持たず、呼び出し側が決める）"
        ),
        new(
            typeof(ErDiagram),
            nameof(ErDiagram.TableSchema),
            MergeOwner.Derived,
            "取り直しで読むスキーマを決める図の値で、入口が同じ値を取り込んだ図へ書く（マージは値を受け取らない。行 import-passes-table-schema-to-import-and-diagram）"
        ),
        new(
            typeof(ErDiagram),
            nameof(ErDiagram.Entities),
            MergeOwner.Database,
            "表の有無は DB が決める（同じ DB の表を指す 2 つの名前の片方は DroppedDuplicateTables が名指しする）"
        ),
        new(
            typeof(ErDiagram),
            nameof(ErDiagram.Relationships),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "本物の外部キーの有無は DB が決め、DB に作らない線は図が持つ",
            MergeFacet.LogicalRelationship,
            MergeFacet.ManyToMany,
            MergeFacet.PairlessLine
        ),
        new(
            typeof(ErDiagram),
            nameof(ErDiagram.Queries),
            MergeOwner.Diagram,
            "名前付きクエリは DB に現れない（表と列を引けなくなったクエリは BrokenQueries が名指しする）",
            MergeFacet.Query,
            MergeFacet.QueryInclude
        ),
        new(
            typeof(Entity),
            nameof(Entity.Id),
            MergeOwner.Derived,
            "名前で組んだ表の Id を引き継ぐ",
            MergeFacet.Ids
        ),
        new(
            typeof(Entity),
            nameof(Entity.TableName),
            MergeOwner.Database,
            "綴りは DB が決める（既定のスキーマを付けた書き方だけは図に合わせる＝行 same-db-qualified-*）"
        ),
        new(
            typeof(Entity),
            nameof(Entity.Memo),
            MergeOwner.Diagram,
            "メモは DB に現れない",
            MergeFacet.Memo
        ),
        new(
            typeof(Entity),
            nameof(Entity.Description),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "説明を持てない方言では図が持つ",
            MergeFacet.Description
        ),
        new(
            typeof(Entity),
            nameof(Entity.Columns),
            MergeOwner.Database,
            "列の有無と並びは DB が決める"
        ),
        new(
            typeof(Entity),
            nameof(Entity.UniqueConstraints),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "本物の一意制約の有無は DB が決め、論理の一意制約は図が持つ",
            MergeFacet.LogicalUnique
        ),
        new(
            typeof(Entity),
            nameof(Entity.PrimaryKeyColumnIds),
            MergeOwner.Database,
            "主キーの順序は DB が持つ（Id の置き換えに追従しないと図の宣言順へ戻る）",
            MergeFacet.PrimaryKeyOrder
        ),
        new(
            typeof(Entity),
            nameof(Entity.ExcludeFromSync),
            MergeOwner.Diagram,
            "同期の対象にしない印は DB に現れない",
            MergeFacet.SyncMark
        ),
        new(
            typeof(Column),
            nameof(Column.Id),
            MergeOwner.Derived,
            "名前で組んだ列の Id を引き継ぐ",
            MergeFacet.Ids
        ),
        new(typeof(Column), nameof(Column.Name), MergeOwner.Database, "綴りは DB が決める"),
        new(typeof(Column), nameof(Column.DataType), MergeOwner.Database, "型の表記は DB が決める"),
        new(
            typeof(Column),
            nameof(Column.IsPrimaryKey),
            MergeOwner.Database,
            "主キーは DB が決める"
        ),
        new(
            typeof(Column),
            nameof(Column.IsForeignKey),
            MergeOwner.Derived,
            "外部キーと論理のリレーションの子の列に付く"
        ),
        new(
            typeof(Column),
            nameof(Column.IsNullable),
            MergeOwner.Database,
            "NULL 許容は DB が決める"
        ),
        new(
            typeof(Column),
            nameof(Column.Description),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "説明を持てない方言では図が持つ",
            MergeFacet.Description
        ),
        new(
            typeof(Column),
            nameof(Column.IsComputed),
            MergeOwner.Database,
            "計算列かは DB が決める"
        ),
        new(
            typeof(Column),
            nameof(Column.IsIdentity),
            MergeOwner.Database,
            "採番列かは DB が決める"
        ),
        new(
            typeof(UniqueConstraint),
            nameof(UniqueConstraint.Id),
            MergeOwner.Derived,
            "どこからも指されない"
        ),
        new(
            typeof(UniqueConstraint),
            nameof(UniqueConstraint.Name),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "名前を返さない方言では図が持つ",
            MergeFacet.UniqueName
        ),
        new(
            typeof(UniqueConstraint),
            nameof(UniqueConstraint.ColumnIds),
            MergeOwner.Database,
            "本物の一意制約の列と並びは DB が決める"
        ),
        new(
            typeof(UniqueConstraint),
            nameof(UniqueConstraint.IsLogical),
            MergeOwner.Diagram,
            "論理の印は DB に現れない",
            MergeFacet.LogicalUnique
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.Id),
            MergeOwner.Derived,
            "同じ線の Id を引き継ぐ（引き継げないと、線を指す Include と印が切れる）",
            MergeFacet.QueryInclude
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.SourceEntityId),
            MergeOwner.Database,
            "外部キーの親は DB が決める"
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.TargetEntityId),
            MergeOwner.Database,
            "外部キーの子は DB が決める"
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.Type),
            MergeOwner.Derived,
            "DB のキーと論理の一意制約から決まる（変わる線は RetypedRelationships が名指しする）。多対多は図が持つ",
            MergeFacet.OneToOne,
            MergeFacet.ManyToMany
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.ColumnPairs),
            MergeOwner.Database,
            "本物の外部キーの列の対応は DB が決める"
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.ConstraintName),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "外部キーの名前を返さない方言では図が持つ",
            MergeFacet.ForeignKeyName
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.OnDelete),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "DB が持てない参照アクションは、DDL と差分が NO ACTION とみなす値なので、図が持つ",
            MergeFacet.OnDeleteCascade,
            MergeFacet.OnDeleteSetNull,
            MergeFacet.OnDeleteSetDefault
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.OnUpdate),
            MergeOwner.DiagramWhenDatabaseCannotHold,
            "DB が持てない参照アクションは、DDL と差分が NO ACTION とみなす値なので、図が持つ",
            MergeFacet.OnUpdateCascade,
            MergeFacet.OnUpdateSetNull,
            MergeFacet.OnUpdateSetDefault
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.IsLogical),
            MergeOwner.Diagram,
            "論理の印は DB に現れない",
            MergeFacet.LogicalRelationship
        ),
        new(
            typeof(Relationship),
            nameof(Relationship.ExcludeFromGraphSave),
            MergeOwner.Diagram,
            "グラフ保存の対象にしない印は DB に現れない",
            MergeFacet.GraphSaveMarkOnForeignKey,
            MergeFacet.GraphSaveMarkOnPairless,
            MergeFacet.GraphSaveMarkOnLogical
        ),
        new(
            typeof(RelationshipColumnPair),
            nameof(RelationshipColumnPair.SourceColumnId),
            MergeOwner.Database,
            "外部キーの親の列は DB が決める"
        ),
        new(
            typeof(RelationshipColumnPair),
            nameof(RelationshipColumnPair.TargetColumnId),
            MergeOwner.Database,
            "外部キーの子の列は DB が決める"
        ),
    ];

    /// <summary>宣言と図の型の食い違い（空なら一致）</summary>
    public static IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        var actual = Types
            .SelectMany(type =>
                type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Select(property => $"{type.Name}.{property.Name}")
            )
            .ToHashSet(StringComparer.Ordinal);
        var declared = All.Select(d => $"{d.Type.Name}.{d.Property}").ToList();
        problems.AddRange(
            actual.Except(declared).Select(name => $"{name}：取り直しでの持ち主の宣言が無い")
        );
        problems.AddRange(
            declared.Except(actual).Select(name => $"{name}：宣言にあるが、図の型に無い")
        );
        problems.AddRange(
            declared
                .GroupBy(name => name, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => $"{group.Key}：宣言が 2 つある")
        );
        problems.AddRange(
            All.Where(d =>
                    d.Owner is MergeOwner.Diagram or MergeOwner.DiagramWhenDatabaseCannotHold
                    && d.Facets.Length == 0
                )
                .Select(d =>
                    $"{d.Type.Name}.{d.Property}：図が持つのに、残ることを確かめる面が無い"
                )
        );
        problems.AddRange(
            Enum.GetValues<MergeFacet>()
                .Except(All.SelectMany(d => d.Facets))
                .Select(facet => $"{facet}：どのプロパティの宣言も指さない面")
        );

        return problems;
    }
}
