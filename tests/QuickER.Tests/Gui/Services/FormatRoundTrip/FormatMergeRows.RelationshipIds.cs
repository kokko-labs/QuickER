using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// リレーションの Id の引き継ぎ（DiagramMergeReconciler.Reconcile）のマージの行。
/// 同じリレーション（表・列の Id を寄せた後の親と子の表と、列ペアの集合が同じ）が現在の図と取込の図にちょうど 1 本ずつ
/// あるときだけ、取込のリレーションが現在の図の Id を引き継ぐ（名前付きクエリの Include がリレーションの Id で指すため）
/// </summary>
internal static partial class FormatMergeRows
{
    private static IEnumerable<ScenarioRow<FormatMerge>> ReconcileRelationshipIdRows() =>
        [
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-same-relationship-adopts-current-id",
                    "親と子の表と列ペアが同じリレーションは、現在の図のリレーションの Id を引き継ぐ"
                )
                .Current(() => ParentChild(Pairs(("Id", "ParentId"))))
                .Imported(() => ParentChild(Pairs(("Id", "ParentId"))))
                .PreserveMemo()
                .Expect(e =>
                    e.Merged.Count("Id relationship *", 1)
                        .Single("Id relationship Parent->Child#0 = current:Parent->Child#0")
                ),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-composite-pairs-in-other-order-adopt-current-id",
                    "複合の列ペアの並びだけが違うリレーションも同じリレーションとして Id を引き継ぐ（並びは見ない）"
                )
                .Current(() => ParentChild(Pairs(("Id", "ParentId"), ("Code", "ParentCode"))))
                .Imported(() => ParentChild(Pairs(("Code", "ParentCode"), ("Id", "ParentId"))))
                .PreserveMemo()
                .Expect(e =>
                    e.Merged.Single("Id relationship Parent->Child#0 = current:Parent->Child#0")
                ),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-relationship-type-change-keeps-current-id",
                    "種類（1 対 1・1 対多）だけを変えたリレーションも Id を引き継ぐ（種類は比べない）"
                )
                .Current(() =>
                    ParentChild(Pairs(("Id", "ParentId")), type: RelationshipType.OneToOne)
                )
                .Imported(() => ParentChild(Pairs(("Id", "ParentId"))))
                .PreserveMemo()
                .Expect(e =>
                    e.Merged.Single("Id relationship Parent->Child#0 = current:Parent->Child#0")
                ),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-different-column-pairs-keep-imported-id",
                    "列ペアの集合が違うリレーションは引き継がない（取込の Id のまま）"
                )
                .Current(() => ParentChild(Pairs(("Id", "ParentId"))))
                .Imported(() => ParentChild(Pairs(("Code", "ParentCode"))))
                .PreserveMemo()
                .Expect(e => e.Merged.Single("Id relationship Parent->Child#0 = imported")),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-two-current-same-relationships-keep-imported-id",
                    "現在の図に同じ署名のリレーションが 2 本あれば、推測で選ばずに引き継がない"
                )
                .Current(() => ParentChild(Pairs(("Id", "ParentId")), Pairs(("Id", "ParentId"))))
                .Imported(() => ParentChild(Pairs(("Id", "ParentId"))))
                .PreserveMemo()
                .Expect(e => e.Merged.Single("Id relationship Parent->Child#0 = imported")),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-two-imported-same-relationships-keep-imported-ids",
                    "取込の図に同じ署名のリレーションが 2 本あれば、どちらも引き継がず、リレーションの Id は一意のまま"
                )
                .Current(() => ParentChild(Pairs(("Id", "ParentId"))))
                .Imported(() => ParentChild(Pairs(("Id", "ParentId")), Pairs(("Id", "ParentId"))))
                .PreserveMemo()
                .Expect(e =>
                {
                    e.Merged.Single("Id relationship Parent->Child#0 = imported")
                        .Single("Id relationship Parent->Child#1 = imported");
                    e.That.Add(
                        (
                            "マージ後のリレーションの Id が重複しない",
                            (_, outcome) =>
                                outcome.Merged.Relationships.Select(r => r.Id).Distinct().Count()
                                == outcome.Merged.Relationships.Count
                        )
                    );
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-pairless-relationship-does-not-take-many-to-many-id",
                    "列ペアの無い取込のリレーションは、現在の図の多対多（列ペアの空の集合どうし）の Id を引き継がない"
                )
                .Current(() => ParentChild(Pairs(), type: RelationshipType.ManyToMany))
                .Imported(() => ParentChild(Pairs()))
                .PreserveMemo()
                .Expect(e => e.Merged.Single("Id relationship Parent->Child#0 = imported")),
        ];

    /// <summary>列ペアの並び（親の列名と子の列名）</summary>
    private static (string Parent, string Child)[] Pairs(
        params (string Parent, string Child)[] pairs
    ) => pairs;

    /// <summary>
    /// 親 Parent（Id・Code）と子 Child（ParentId・ParentCode）の図に、列ペアの並びごとに 1 本ずつリレーションを張る
    /// </summary>
    private static ErDiagram ParentChild(
        (string Parent, string Child)[] first,
        (string Parent, string Child)[]? second = null,
        RelationshipType type = RelationshipType.OneToMany
    )
    {
        var parent = Ent("Parent", Col("Id"), Col("Code"));
        var child = Ent("Child", Col("ParentId"), Col("ParentCode"));
        var diagram = new ErDiagram { Entities = { parent, child } };

        foreach (var pairs in second is null ? [first] : new[] { first, second })
        {
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    Type = type,
                    ColumnPairs = pairs
                        .Select(pair => new RelationshipColumnPair(
                            parent.Columns.Single(c => c.Name == pair.Parent).Id,
                            child.Columns.Single(c => c.Name == pair.Child).Id
                        ))
                        .ToList(),
                }
            );
        }

        return diagram;
    }
}
