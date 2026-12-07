using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// 論理の制約のマージの行（DB 取込は現在の図の論理の制約を保ち、Excel 定義書は取込の印を採る。C# リバースの行は FormatMergeRows.CSharpReverseFlags.cs。src/QuickER.Provider/CLAUDE.md「論理の制約と差分」）
/// </summary>
internal static partial class FormatMergeRows
{
    private static IEnumerable<ScenarioRow<FormatMerge>> ReconcileLogicalRows() =>
        [
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-unique-flag-kept-on-same-columns",
                    "取込が同じ構成列の一意制約を持ち帰ると、その一意制約に現在の図の論理の印を付ける（構造の指紋は現在の図と同じ）"
                )
                .Current(() => LogicalCustomer(withUnique: true, logical: true))
                .Imported(() => LogicalCustomer(withUnique: true, logical: false))
                .Expect(e =>
                {
                    e.Merged.Count("UniqueSet *", 1).Single("Logical unique Customer(Code)");
                    e.That.Add(("構造の指紋が現在の図と同じ", SameSignature));
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-unique-added-back-when-missing",
                    "取込に無い現在の図の論理の一意制約は、構成列がそろえば足し戻す"
                )
                .Current(() => LogicalCustomer(withUnique: true, logical: true))
                .Imported(() => LogicalCustomer(withUnique: false, logical: false))
                .Expect(e =>
                {
                    e.Merged.Single("UniqueSet Customer(Code)")
                        .Single("Logical unique Customer(Code)");
                    e.That.Add(("構造の指紋が現在の図と同じ", SameSignature));
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-unique-reordered-live-unique-gets-own-copy",
                    "列の並びの違う一意制約しか取込に無ければ、印を付けずに現在の図の論理の一意制約を足し戻す（並びで比べる）"
                )
                .Current(() =>
                {
                    var entity = Ent("Customer", Col("Id"), Col("A"), Col("B"));
                    entity.UniqueConstraints.Add(
                        new UniqueConstraint
                        {
                            ColumnIds = [entity.Columns[1].Id, entity.Columns[2].Id],
                            IsLogical = true,
                        }
                    );
                    return new ErDiagram { Entities = { entity } };
                })
                .Imported(() =>
                {
                    var entity = Ent("Customer", Col("Id"), Col("A"), Col("B"));
                    entity.UniqueConstraints.Add(
                        new UniqueConstraint
                        {
                            ColumnIds = [entity.Columns[2].Id, entity.Columns[1].Id],
                        }
                    );
                    return new ErDiagram { Entities = { entity } };
                })
                .Expect(e =>
                    e.Merged.Count("UniqueSet *", 2)
                        .Single("Logical unique Customer(A,B)")
                        .None("Logical unique Customer(B,A)")
                ),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-unique-dropped-when-column-missing",
                    "構成列が取込に無い現在の図の論理の一意制約は足し戻さない"
                )
                .Current(() => LogicalCustomer(withUnique: true, logical: true))
                .Imported(() => new ErDiagram { Entities = { Ent("Customer", Col("Id")) } })
                .Expect(e => e.Merged.None("UniqueSet *").None("Logical unique *")),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-relationship-flag-kept-on-same-pair",
                    "取込が同じリレーションを持ち帰ると、Id を引き継いだそのリレーションに現在の図の論理の印を付ける（構造の指紋は現在の図と同じ）"
                )
                .Current(() => LogicalParentChild(withRelationship: true, logical: true))
                .Imported(() => LogicalParentChild(withRelationship: true, logical: false))
                .Expect(e =>
                {
                    e.Merged.Count("Relationship *", 1)
                        .Single("Logical relationship Parent->Child#0")
                        .Single("Id relationship Parent->Child#0 = current:Parent->Child#0");
                    e.That.Add(("構造の指紋が現在の図と同じ", SameSignature));
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-relationship-added-back-when-missing",
                    "取込に無い現在の図の論理のリレーションは、両端の表と列ペアの列がそろえば Id ごと足し戻す"
                )
                .Current(() => LogicalParentChild(withRelationship: true, logical: true))
                .Imported(() => LogicalParentChild(withRelationship: false, logical: false))
                .Expect(e =>
                {
                    e.Merged.Count("Relationship *", 1)
                        .Single("Logical relationship Parent->Child#0")
                        .Single("Id relationship Parent->Child#0 = current:Parent->Child#0")
                        .Single("ColumnPairs Parent->Child#0 = Id>ParentId");
                    e.That.Add(("構造の指紋が現在の図と同じ", SameSignature));
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-relationship-dropped-when-column-missing",
                    "列ペアの列が取込に無い現在の図の論理のリレーションは足し戻さない"
                )
                .Current(() => LogicalParentChild(withRelationship: true, logical: true))
                .Imported(() =>
                    new ErDiagram
                    {
                        Entities = { Ent("Parent", Col("Id")), Ent("Child", Col("Other")) },
                    }
                )
                .Expect(e => e.Merged.None("Relationship *").None("Logical relationship *")),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-relationship-flag-from-carrying-import-replaces-current",
                    "論理の印を運ぶ取込（Excel 定義書）はリレーションの取込の印を採り、現在の図の印を保たない（構造の指紋はリレーションの印の違いだけでも数える）"
                )
                .Current(() => LogicalParentChild(withRelationship: true, logical: true))
                .Imported(() => LogicalParentChild(withRelationship: true, logical: false))
                .ImportCarriesDiagramOnlyFlags()
                .Expect(e =>
                {
                    e.Merged.Count("Relationship *", 1).None("Logical relationship *");
                    e.That.Add(
                        (
                            "構造の指紋が現在の図と違う",
                            (current, outcome) => !SameSignature(current, outcome)
                        )
                    );
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-unique-flag-from-carrying-import-replaces-current",
                    "論理の印を運ぶ取込（Excel 定義書）は一意制約の取込の印を採り、現在の図の印を保たない（構造の指紋は一意制約の印の違いだけでも数える）"
                )
                .Current(() => LogicalCustomer(withUnique: true, logical: true))
                .Imported(() => LogicalCustomer(withUnique: true, logical: false))
                .ImportCarriesDiagramOnlyFlags()
                .Expect(e =>
                {
                    e.Merged.Count("UniqueSet *", 1).None("Logical unique *");
                    e.That.Add(
                        (
                            "構造の指紋が現在の図と違う",
                            (current, outcome) => !SameSignature(current, outcome)
                        )
                    );
                }),
            Merge(
                    FormatMergePath.Reconcile,
                    "merge-reconcile-logical-flags-from-carrying-import-are-taken",
                    "論理の印を運ぶ取込（Excel 定義書）は、現在の図に無い印も取込の印のまま採る"
                )
                .Current(() =>
                    LogicalParentChild(withRelationship: true, logical: false, logicalUnique: false)
                )
                .Imported(() =>
                    LogicalParentChild(withRelationship: true, logical: true, logicalUnique: true)
                )
                .ImportCarriesDiagramOnlyFlags()
                .Expect(e =>
                    e.Merged.Single("Logical relationship Parent->Child#0")
                        .Single("Logical unique Child(ParentId)")
                ),
            // 製品の Excel のマージ取込（DiagramImportService.MergeTableDefinition）が論理の印を運ぶ取込として Reconcile を呼び、
            // 定義書がリレーション一覧の DB の制約の列（Logical）とキー欄の LUQ{n} で印を運ぶこと
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-logical-flags-carried-by-workbook-are-kept",
                    "Excel のマージ取込: 論理の制約を持つ図を書き出した定義書を取り込み直すと、論理のリレーション・一意制約の印がそのまま残る"
                )
                .Current(() =>
                    LogicalParentChild(withRelationship: true, logical: true, logicalUnique: true)
                )
                .Imported(() =>
                    LogicalParentChild(withRelationship: true, logical: true, logicalUnique: true)
                )
                .Expect(e =>
                    e.Merged.Count("Relationship *", 1)
                        .Count("UniqueSet *", 1)
                        .Single("Logical relationship Parent->Child#0")
                        .Single("Logical unique Child(ParentId)")
                ),
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-logical-flags-cleared-in-workbook-replace-current",
                    "Excel のマージ取込: Logical と LUQ{n} を消した定義書（DB に作る制約として書いた定義書）を取り込むと、現在の図の論理の印を保たずに取込の印を採る"
                )
                .Current(() =>
                    LogicalParentChild(withRelationship: true, logical: true, logicalUnique: true)
                )
                .Imported(() =>
                    LogicalParentChild(withRelationship: true, logical: false, logicalUnique: false)
                )
                .Expect(e =>
                    e.Merged.Count("Relationship *", 1)
                        .Count("UniqueSet *", 1)
                        .None("Logical relationship *")
                        .None("Logical unique *")
                ),
            Merge(
                    FormatMergePath.Excel,
                    "merge-excel-logical-flags-set-in-workbook-are-taken",
                    "Excel のマージ取込: 現在の図で DB に作る制約を、定義書で Logical と LUQ{n} にして取り込むと、論理の印を採る"
                )
                .Current(() =>
                    LogicalParentChild(withRelationship: true, logical: false, logicalUnique: false)
                )
                .Imported(() =>
                    LogicalParentChild(withRelationship: true, logical: true, logicalUnique: true)
                )
                .Expect(e =>
                    e.Merged.Single("Logical relationship Parent->Child#0")
                        .Single("Logical unique Child(ParentId)")
                ),
        ];

    /// <summary>表 Customer（Id・Code）。<paramref name="withUnique"/> なら Code の一意制約 UQ_Customer_Code を持つ</summary>
    /// <param name="withUnique">一意制約を持つか</param>
    /// <param name="logical">一意制約を論理にするか</param>
    private static ErDiagram LogicalCustomer(bool withUnique, bool logical)
    {
        var entity = Ent("Customer", Col("Id"), Col("Code"));

        if (withUnique)
        {
            entity.UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = "UQ_Customer_Code",
                    ColumnIds = [entity.Columns[1].Id],
                    IsLogical = logical,
                }
            );
        }

        return new ErDiagram { Entities = { entity } };
    }

    /// <summary>
    /// 表 Parent（Id）と Child（ParentId）。<paramref name="withRelationship"/> なら ParentId → Id のリレーションを持ち、
    /// <paramref name="logicalUnique"/> が null でなければ ParentId の一意制約を持つ
    /// </summary>
    /// <param name="withRelationship">リレーションを持つか</param>
    /// <param name="logical">リレーションを論理にするか</param>
    /// <param name="logicalUnique">一意制約を論理にするか（null なら一意制約を持たない）</param>
    private static ErDiagram LogicalParentChild(
        bool withRelationship,
        bool logical,
        bool? logicalUnique = null
    )
    {
        var parent = Ent("Parent", Col("Id"));
        var child = Ent("Child", Col("ParentId"));
        var diagram = new ErDiagram { Entities = { parent, child } };

        if (logicalUnique is { } uniqueIsLogical)
        {
            child.UniqueConstraints.Add(
                new UniqueConstraint
                {
                    ColumnIds = [child.Columns[0].Id],
                    IsLogical = uniqueIsLogical,
                }
            );
        }

        if (withRelationship)
        {
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    ColumnPairs = [new(parent.Columns[0].Id, child.Columns[0].Id)],
                    IsLogical = logical,
                }
            );
        }

        return diagram;
    }

    /// <summary>マージ後の図の構造の指紋が現在の図と同じか（置き換えの確認を省く判定と同じ指紋）</summary>
    private static bool SameSignature(ErDiagram current, FormatMergeOutcome outcome) =>
        SchemaSignature.Compute(current.Entities, current.Relationships)
        == SchemaSignature.Compute(outcome.Merged.Entities, outcome.Merged.Relationships);
}
