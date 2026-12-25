using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// DB の取り直しで、DB と図の中身が違うときのマージの行（同じときは <see cref="FormatSameDatabaseRows"/>。
/// 線を保つ・保たない境目と、同じ表を指す 2 つの名前）
/// </summary>
internal static partial class FormatMergeRows
{
    private static IEnumerable<ScenarioRow<FormatMerge>> DatabaseViewRows()
    {
        foreach (var type in Enum.GetValues<RelationshipType>())
        {
            var slug = type switch
            {
                RelationshipType.ManyToMany => "many-to-many",
                RelationshipType.OneToOne => "pairless-one-to-one",
                _ => "pairless-one-to-many",
            };

            foreach (var missing in new[] { "Parent", "Child" })
            {
                yield return Merge(
                        FormatMergePath.Reconcile,
                        $"merge-reconcile-{slug}-dropped-when-{missing.ToLowerInvariant()}-missing",
                        "DB に外部キーとして現れない線は、端の表が DB に無ければ落とす"
                    )
                    .Current(() => LinkedPair(type, withPair: false))
                    .Imported(() =>
                    {
                        var diagram = LinkedPair(null, withPair: false);
                        diagram.Entities.RemoveAll(entity => entity.TableName == missing);

                        return diagram;
                    })
                    .PreserveMemo()
                    .Expect(e =>
                        e.Merged.Count("Structure table *", 1)
                            .None("Relationship *")
                            .None("ManyToMany *")
                    )
                    .Row();
            }

            // 列ペアの無い線は、DB に同じ親子の外部キーが新しくできていれば、その外部キーに代わる。多対多は別の線なので残る
            var kept = type == RelationshipType.ManyToMany;

            yield return Merge(
                    FormatMergePath.Reconcile,
                    $"merge-reconcile-{slug}-with-new-foreign-key-on-same-tables",
                    "DB に同じ親子の外部キーが新しくできたら、列ペアの無い線は外部キーに代わり、多対多の線は残る"
                )
                .Current(() => LinkedPair(type, withPair: false))
                .Imported(() => LinkedPair(RelationshipType.OneToMany, withPair: true))
                .PreserveMemo()
                .Expect(e =>
                    e.Merged.Count("Relationship *", 1)
                        .Single("ColumnPairs Parent->Child#* = Id>ParentId")
                        .Count("ManyToMany *", kept ? 1 : 0)
                )
                .Row();
        }

        // 同じ表を指す 2 つの名前が図にあれば、綴りどおりの名前が DB の表と組む。修飾した名前の表は、DB に無い表として消える
        foreach (
            var (dbms, schema, table) in new[]
            {
                (DialectNames.SqlServer, "dbo", "Orders"),
                (DialectNames.PostgreSql, "public", "orders"),
            }
        )
        {
            foreach (var qualifiedFirst in new[] { true, false })
            {
                yield return Merge(
                        FormatMergePath.Reconcile,
                        $"merge-reconcile-{dbms}-both-qualified-and-plain-name-{(qualifiedFirst ? "qualified" : "plain")}-first",
                        "既定のスキーマを付けた名前と付けない名前の両方が図にあれば、DB の表は付けない名前の表と組む"
                    )
                    .Current(() =>
                    {
                        var names = new[] { $"{schema}.{table}", table };
                        var diagram = new ErDiagram { TargetDbms = dbms };
                        diagram.Entities.AddRange(
                            (qualifiedFirst ? names : names.Reverse()).Select(name =>
                                Ent(name, Col("Id"))
                            )
                        );

                        return diagram;
                    })
                    .Imported(() =>
                        new ErDiagram { TargetDbms = dbms, Entities = { Ent(table, Col("Id")) } }
                    )
                    .TargetDbms(dbms)
                    .PreserveMemo()
                    .Expect(e =>
                        e.Merged.Count("Structure table *", 1)
                            .Single($"Id table {table} = current:{table}")
                    )
                    .Row();
            }
        }

        // 既定のスキーマを付けた形に見えても別の表：名前の後ろが同じでも組まず、DB の表を新しい表として入れる
        foreach (
            var (slug, dbms, diagramName, databaseName) in new[]
            {
                ("other-schema-in-diagram", DialectNames.SqlServer, "app.Orders", "Orders"),
                ("other-schema-in-diagram", DialectNames.PostgreSql, "app.orders", "orders"),
                ("other-schema-in-database", DialectNames.SqlServer, "Orders", "app.Orders"),
                ("other-schema-in-database", DialectNames.PostgreSql, "orders", "app.orders"),
                ("default-schema-in-database", DialectNames.SqlServer, "Orders", "dbo.Orders"),
                (
                    "default-schema-of-other-dialect",
                    DialectNames.SqlServer,
                    "public.Orders",
                    "Orders"
                ),
                (
                    "default-schema-of-other-dialect",
                    DialectNames.PostgreSql,
                    "dbo.orders",
                    "orders"
                ),
                ("dialect-without-default-schema", DialectNames.MySql, "dbo.orders", "orders"),
                ("dialect-without-default-schema", DialectNames.Oracle, "public.ORDERS", "ORDERS"),
                ("dialect-without-default-schema", DialectNames.Sqlite, "dbo.Orders", "Orders"),
                ("dot-after-default-schema", DialectNames.SqlServer, "dbo.a.Orders", "a.Orders"),
                (
                    "dot-after-default-schema",
                    DialectNames.PostgreSql,
                    "public.a.orders",
                    "a.orders"
                ),
            }
        )
        {
            yield return Merge(
                    FormatMergePath.Reconcile,
                    $"merge-reconcile-{dbms}-{slug}-is-another-table",
                    "既定のスキーマを付けた名前でなければ、名前の後ろが同じ DB の表とは組まない"
                )
                .Current(() =>
                    new ErDiagram { TargetDbms = dbms, Entities = { Ent(diagramName, Col("Id")) } }
                )
                .Imported(() =>
                    new ErDiagram { TargetDbms = dbms, Entities = { Ent(databaseName, Col("Id")) } }
                )
                .TargetDbms(dbms)
                .PreserveMemo()
                .Expect(e =>
                    e.Merged.Count("Structure table *", 1)
                        .Single($"Id table {databaseName} = imported")
                )
                .Row();
        }

        // 外部キーの名前を返す DB では、DB の側で変わった名前を採る
        foreach (
            var dbms in new[]
            {
                DialectNames.SqlServer,
                DialectNames.PostgreSql,
                DialectNames.MySql,
                DialectNames.Oracle,
            }
        )
        {
            yield return Merge(
                    FormatMergePath.Reconcile,
                    $"merge-reconcile-{dbms}-foreign-key-renamed-in-database-takes-database-name",
                    "外部キーの名前を返す DB の取り直しは、図の名前でなく DB の今の名前を採る"
                )
                .Current(() => TwoReferences(dbms, first: "FK_old", second: null))
                .Imported(() => TwoReferences(dbms, first: "FK_new", second: null))
                .TargetDbms(dbms)
                .PreserveMemo()
                .Expect(e =>
                    e.Merged.Count("ConstraintName *", 1).Single("ConstraintName * = FK_new")
                )
                .Row();
        }

        // 名前を返さない DB（SQLite）の取込が組んだ名前が、保った図の名前と重なれば、組んだ側の名前を外す
        yield return Merge(
                FormatMergePath.Reconcile,
                "merge-reconcile-sqlite-composed-name-gives-way-to-kept-foreign-key-name",
                "図の外部キーの名前を保ったとき、新しい外部キーに取込が組んだ同じ名前は外して既定の名前に任せる"
            )
            .Current(() =>
                TwoReferences(DialectNames.Sqlite, first: "FK_Child_Parent_2", second: null)
            )
            .Imported(() =>
                TwoReferences(
                    DialectNames.Sqlite,
                    first: "FK_Child_Parent",
                    second: "FK_Child_Parent_2"
                )
            )
            .TargetDbms(DialectNames.Sqlite)
            .PreserveMemo()
            .Expect(e =>
                e.Merged.Count("ConstraintName *", 2)
                    .Single("ConstraintName * = FK_Child_Parent_2")
                    .Single("ConstraintName * = -")
            )
            .Row();

        yield return Merge(
                FormatMergePath.Reconcile,
                "merge-reconcile-sqlite-twin-unique-constraints-keep-both-names",
                "同じ列の並びで名前の違う一意制約が 2 本あれば、名前の無い取込の 2 本へ 1 つずつ付ける"
            )
            .Current(() => TwinUniques("uq_a", "uq_b"))
            .Imported(() => TwinUniques(null, null))
            .TargetDbms(DialectNames.Sqlite)
            .PreserveMemo()
            .Expect(e =>
                e.Merged.Count("UniqueName *", 2)
                    .Single("UniqueName * = uq_a")
                    .Single("UniqueName * = uq_b")
            )
            .Row();

        // 論理の線は列ペアを持つので、同じ親子の別の列に外部キーが新しくできても、別の線として残る
        yield return Merge(
                FormatMergePath.Reconcile,
                "merge-reconcile-logical-relationship-with-new-foreign-key-on-other-columns-of-same-tables",
                "論理のリレーションは、同じ親子の別の列に外部キーが新しくできても、その外部キーの隣に残る"
            )
            .Current(() =>
            {
                var diagram = TwoReferences(DialectNames.SqlServer, first: "FK_a", second: null);
                diagram.Relationships[0].IsLogical = true;

                return diagram;
            })
            .Imported(() => TwoReferences(DialectNames.SqlServer, first: null, second: "FK_b"))
            .TargetDbms(DialectNames.SqlServer)
            .PreserveMemo()
            .Expect(e =>
                e.Merged.Count("Relationship *", 2)
                    .Count("Logical relationship *", 1)
                    .Single("ColumnPairs * = Id>AId")
                    .Single("ColumnPairs * = Id>BId")
            )
            .Row();

        // 定義書は書かれた名前をそのまま運ぶので、既定のスキーマを読み替えない
        yield return Merge(
                FormatMergePath.Excel,
                "merge-excel-default-schema-in-name-is-not-read-through",
                "Excel のマージ取込: 既定のスキーマを付けた名前は、付けない名前の表と組まない"
            )
            .Current(() => new ErDiagram { Entities = { Ent("Orders", Col("Id")) } })
            .Imported(() => new ErDiagram { Entities = { Ent("dbo.Orders", Col("Id")) } })
            .Expect(e => e.Merged.Single("Id table dbo.Orders = imported"))
            .Row();
    }

    /// <summary>Child の列 AId・BId から Parent への外部キー（名前が null の側は線を作らない）</summary>
    private static ErDiagram TwoReferences(string dbms, string? first, string? second)
    {
        var parent = Ent("Parent", Col("Id"));
        var child = Ent("Child", Col("Id"), Col("AId"), Col("BId"));
        var diagram = new ErDiagram { TargetDbms = dbms, Entities = { parent, child } };

        foreach (var (name, column) in new[] { (first, 1), (second, 2) })
        {
            if (name is not null)
            {
                diagram.Relationships.Add(
                    new Relationship
                    {
                        SourceEntityId = parent.Id,
                        TargetEntityId = child.Id,
                        Type = RelationshipType.OneToMany,
                        ConstraintName = name,
                        ColumnPairs =
                        [
                            new RelationshipColumnPair(
                                parent.Columns[0].Id,
                                child.Columns[column].Id
                            ),
                        ],
                    }
                );
            }
        }

        return diagram;
    }

    /// <summary>同じ列 Code に一意制約を 2 本持つ表の図（SQLite）</summary>
    private static ErDiagram TwinUniques(string? first, string? second)
    {
        var item = Ent("Item", Col("Id"), Col("Code"));
        item.UniqueConstraints.AddRange(
            new[] { first, second }.Select(name => new UniqueConstraint
            {
                Name = name,
                ColumnIds = [item.Columns[1].Id],
            })
        );

        return new ErDiagram { TargetDbms = DialectNames.Sqlite, Entities = { item } };
    }

    /// <summary>Parent と Child と、1 本の線（<paramref name="type"/> が null なら線なし）の図</summary>
    private static ErDiagram LinkedPair(RelationshipType? type, bool withPair)
    {
        var parent = Ent("Parent", Col("Id"));
        var child = Ent("Child", Col("Id"), Col("ParentId"));
        var diagram = new ErDiagram { Entities = { parent, child } };

        if (type is { } lineType)
        {
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    Type = lineType,
                    ColumnPairs = withPair
                        ? [new RelationshipColumnPair(parent.Columns[0].Id, child.Columns[1].Id)]
                        : [],
                }
            );
        }

        return diagram;
    }
}
