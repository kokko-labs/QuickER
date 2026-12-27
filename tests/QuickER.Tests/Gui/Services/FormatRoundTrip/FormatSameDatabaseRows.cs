using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>「DB が図と同じなら、取り直しは図を変えない」を当てる図</summary>
/// <remarks>
/// 図は、形の行・マージの行の現在の図の全部と、DB が運べないものを持つ図（<see cref="Table"/>）。どの図も
/// <see cref="FormatSameDatabase.Dialects"/> の全方言で流す。DB に作れない図と、同じ列の外部キーが 2 本ある図だけを <see cref="NotInDatabase"/> で外す。
/// </remarks>
internal static class FormatSameDatabaseRows
{
    private const string SameTableTwice = "2 つの名前が DB の同じ表を指す図は、DB に作れない";

    private const string SameForeignKeyTwice =
        "同じ列ペアの外部キーが 2 本ある図は、DB に 2 本あれば取込でできる。マージはどちらの線かを推測で選ばず Id を引き継がないので、図は同じにならない。失われる値は MergeOwnershipGrid の水準 Twin が受け持つ";

    /// <summary>DB に作れない図と、取り直しで同じ図にならないと分かっている図（図の Id → 理由）</summary>
    public static IReadOnlyDictionary<string, string> NotInDatabase { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["dbml-unresolvable-pair-omitted"] =
                "列ペアが図に無い列を指す図は、ファイルから開けない",
            ["merge-reconcile-two-current-same-relationships-keep-imported-id"] =
                SameForeignKeyTwice,
            ["mermaid-unnamed-relationships-not-reported"] = SameForeignKeyTwice,
            ["mermaid-plain-constraint-name-not-read-back-duplicate"] = SameForeignKeyTwice,
            ["merge-reconcile-empty-current-no-matches"] =
                "表が 1 つも無い図のクエリは、指す表が無い",
            ["merge-reconcile-ambiguous-table-name-not-matched"] =
                "同じ名前の表が 2 つある図は、DB に作れない",
            ["merge-reconcile-ambiguous-column-name-not-matched"] =
                "同じ名前の列が 2 つある表は、DB に作れない",
            ["merge-reconcile-sqlserver-both-qualified-and-plain-name-qualified-first"] =
                SameTableTwice,
            ["merge-reconcile-sqlserver-both-qualified-and-plain-name-plain-first"] =
                SameTableTwice,
            ["merge-reconcile-postgresql-both-qualified-and-plain-name-qualified-first"] =
                SameTableTwice,
            ["merge-reconcile-postgresql-both-qualified-and-plain-name-plain-first"] =
                SameTableTwice,
        };

    /// <summary>流す図の全部（Id と、図を組む関数）</summary>
    public static IEnumerable<(string Id, Func<ErDiagram> Build)> All() =>
        FormatShapeRows
            .Table.Select(row => (row.Id, row.Input.Build))
            .Concat(FormatMergeRows.Table.Select(row => (row.Id, row.Input.Current)))
            .Concat(Table.Select(row => (row.Id, row.Input)));

    /// <summary>DB が運べないもの（多対多・列ペアの無い線・論理の制約・印・説明・制約名・修飾した名前）を持つ図</summary>
    public static ScenarioTable<Func<ErDiagram>> Table { get; } =
        new(EngineIds.FormatRoundTrip, Rows());

    private static IEnumerable<ScenarioRow<Func<ErDiagram>>> Rows()
    {
        yield return Row(
            "same-db-many-to-many",
            "多対多の線",
            () => Diagram(Line(RelationshipType.ManyToMany, "Link"))
        );
        yield return Row(
            "same-db-many-to-many-beside-foreign-key",
            "同じ 2 表の間の、多対多の線と外部キー",
            () =>
                Diagram(
                    Line(RelationshipType.ManyToMany),
                    Line(RelationshipType.OneToMany, pairs: 1)
                )
        );
        yield return Row(
            "same-db-many-to-many-both-directions",
            "向きの違う 2 本の多対多の線",
            () =>
                Diagram(
                    Line(RelationshipType.ManyToMany),
                    Line(RelationshipType.ManyToMany, reverse: true)
                )
        );
        yield return Row(
            "same-db-many-to-many-logical",
            "論理の印の付いた多対多の線",
            () => Diagram(Line(RelationshipType.ManyToMany, logical: true))
        );

        foreach (var type in new[] { RelationshipType.OneToMany, RelationshipType.OneToOne })
        {
            var slug = type == RelationshipType.OneToOne ? "one-to-one" : "one-to-many";

            yield return Row(
                $"same-db-pairless-{slug}",
                "列ペアの無い線",
                () => Diagram(Line(type, "Link"))
            );
            yield return Row(
                $"same-db-pairless-{slug}-beside-foreign-key",
                "同じ親子の、列ペアの無い線と外部キー",
                () => Diagram(Line(type), Line(RelationshipType.OneToMany, pairs: 1))
            );
            yield return Row(
                $"same-db-logical-relationship-{slug}",
                "論理のリレーションの線と、子の列の外部キーの印",
                () => Diagram(Line(type, "Link", pairs: 1, logical: true))
            );
        }

        foreach (var count in new[] { 1, 2 })
        {
            yield return Row(
                $"same-db-one-to-one-by-logical-unique-{count}-columns",
                "論理の一意制約を根拠にした 1 対 1 の外部キー",
                () =>
                {
                    var diagram = Diagram(Line(RelationshipType.OneToOne, pairs: count));
                    AddUnique(diagram, logical: true, name: "UQ_Link", count);

                    return diagram;
                }
            );
        }

        yield return Row(
            "same-db-one-to-one-by-logical-unique-in-other-order",
            "列の並びが外部キーと違う論理の一意制約を根拠にした 1 対 1 の外部キー",
            () =>
            {
                var diagram = Diagram(Line(RelationshipType.OneToOne, pairs: 2));
                AddUnique(diagram, logical: true, name: null, 2);
                diagram.Entities[1].UniqueConstraints[0].ColumnIds.Reverse();

                return diagram;
            }
        );
        yield return Row(
            "same-db-one-to-many-beside-wider-logical-unique",
            "外部キーの列より広い論理の一意制約は、1 対 1 の根拠にならない",
            () =>
            {
                var diagram = Diagram(Line(RelationshipType.OneToMany, pairs: 1));
                AddUnique(diagram, logical: true, name: null, 2);

                return diagram;
            }
        );
        yield return Row(
            "same-db-one-to-one-by-real-unique-with-names",
            "本物の一意制約を根拠にした 1 対 1 の外部キー（どちらも名前つき）",
            () =>
            {
                var diagram = Diagram(Line(RelationshipType.OneToOne, "Link", pairs: 1));
                AddUnique(diagram, logical: false, name: "Only one", 1);

                return diagram;
            }
        );
        yield return Row(
            "same-db-names-on-several-constraints",
            "同じ 2 表の間の、名前つきの外部キー 2 本と名前つきの一意制約 2 つ",
            () =>
            {
                var diagram = Diagram(
                    Line(RelationshipType.OneToMany, "First link", pairs: 1),
                    Line(RelationshipType.OneToMany, "Second link", pairs: 2)
                );
                AddUnique(diagram, logical: false, name: "First key", 2);
                diagram
                    .Entities[1]
                    .UniqueConstraints.Add(
                        new UniqueConstraint
                        {
                            Name = "Second key",
                            ColumnIds = [diagram.Entities[1].Columns[3].Id],
                        }
                    );

                return diagram;
            }
        );
        yield return Row(
            "same-db-descriptions-memo-and-marks",
            "説明・メモ・同期の対象にしない印・グラフ保存の対象にしない印",
            () =>
            {
                var diagram = Diagram(Line(RelationshipType.OneToMany, pairs: 1));
                diagram.Relationships[0].ExcludeFromGraphSave = true;
                diagram.Entities[0].Description = "parent table";
                diagram.Entities[0].Memo = "parent memo";
                diagram.Entities[1].ExcludeFromSync = true;
                diagram.Entities[1].Columns[1].Description = "child column";

                return diagram;
            }
        );

        // 既定のスキーマを付けた名前：親・子のどちらか・両方・大文字小文字違い。残りに「.」がある名前・ほかのスキーマは対照
        foreach (
            var (slug, parent, child) in new[]
            {
                ("dbo-parent", "dbo.Parent", "Child"),
                ("dbo-child", "Parent", "dbo.Child"),
                ("dbo-both", "dbo.Parent", "dbo.Child"),
                ("dbo-other-case", "DBO.Parent", "Dbo.Child"),
                ("public-parent", "public.parent", "child"),
                ("public-child", "parent", "public.child"),
                ("public-both", "public.parent", "public.child"),
                ("other-schema", "app.Parent", "app.Child"),
                ("extra-dot", "dbo.a.Parent", "public.a.Child"),
            }
        )
        {
            yield return Row(
                $"same-db-qualified-{slug}",
                "既定のスキーマを付けて書いた表の名前と、その表を指す外部キー・多対多の線・論理の一意制約・印",
                () =>
                {
                    var diagram = Diagram(
                        Line(RelationshipType.OneToMany, "Link", pairs: 1),
                        Line(RelationshipType.ManyToMany)
                    );
                    diagram.Entities[0].TableName = parent;
                    diagram.Entities[1].TableName = child;
                    diagram.Entities[1].ExcludeFromSync = true;
                    AddUnique(diagram, logical: true, name: null, 2);

                    return diagram;
                }
            );
        }
    }

    private static ScenarioRow<Func<ErDiagram>> Row(
        string id,
        string description,
        Func<ErDiagram> build
    ) => new(id, null, description, build);

    /// <summary>線の宣言（列ペアの数は、親の主キーの列の頭からの数。0 なら列ペアの無い線）</summary>
    private sealed record LineSpec(
        RelationshipType Type,
        string? Name,
        int Pairs,
        bool Logical,
        bool Reverse
    );

    private static LineSpec Line(
        RelationshipType type,
        string? name = null,
        int pairs = 0,
        bool logical = false,
        bool reverse = false
    ) => new(type, name, pairs, logical, reverse);

    /// <summary>Parent と Child（子の列 a・b が親の a・b を指せる）と、宣言した線の図</summary>
    private static ErDiagram Diagram(params LineSpec[] lines)
    {
        var parent = new Entity
        {
            TableName = "Parent",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Name = "a",
                    DataType = "int",
                    IsNullable = false,
                },
                new Column
                {
                    Name = "b",
                    DataType = "int",
                    IsNullable = false,
                },
            },
        };
        parent.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_Parent_a", ColumnIds = { parent.Columns[1].Id } }
        );
        parent.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "UQ_Parent_a_b",
                ColumnIds = { parent.Columns[1].Id, parent.Columns[2].Id },
            }
        );
        var child = new Entity
        {
            TableName = "Child",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column { Name = "a", DataType = "int" },
                new Column { Name = "b", DataType = "int" },
                new Column { Name = "c", DataType = "int" },
            },
        };
        var diagram = new ErDiagram { Entities = { parent, child } };

        foreach (var line in lines)
        {
            var pairs = Enumerable
                .Range(1, line.Pairs)
                .Select(i => new RelationshipColumnPair(parent.Columns[i].Id, child.Columns[i].Id))
                .ToList();

            for (var i = 1; i <= line.Pairs; i++)
            {
                child.Columns[i].IsForeignKey = true;
            }

            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = line.Reverse ? child.Id : parent.Id,
                    TargetEntityId = line.Reverse ? parent.Id : child.Id,
                    Type = line.Type,
                    ConstraintName = line.Name,
                    IsLogical = line.Logical,
                    ColumnPairs = pairs,
                }
            );
        }

        return diagram;
    }

    /// <summary>子の表に、列 a から数えて <paramref name="count"/> 列の一意制約を足す</summary>
    private static void AddUnique(ErDiagram diagram, bool logical, string? name, int count) =>
        diagram
            .Entities[1]
            .UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = name,
                    IsLogical = logical,
                    ColumnIds = diagram
                        .Entities[1]
                        .Columns.Skip(1)
                        .Take(count)
                        .Select(column => column.Id)
                        .ToList(),
                }
            );
}
