using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using static QuickER.Tests.Provider.DdlModel;
using E = QuickER.Tests.Provider.DialectDdlElements;
using F = QuickER.Tests.Provider.DialectDdlFacets;
using O = QuickER.Tests.Provider.DialectDdlOutputs;
using P = QuickER.Tests.Provider.DialectDdlPaths;

namespace QuickER.Tests.Provider;

/// <summary>
/// 同期スクリプトに書く表のスキーマ：DB にもうある表も、同期が作る表も、修飾の無い名前なら <c>dbo</c>・<c>public</c> を付けて
/// 書く（既定のスキーマの名前を図が持たない方言は、どの表にも付けない）
/// </summary>
internal static partial class DialectDdlRows
{
    /// <summary>修飾の無い表の、同期スクリプトの構造の行での名前</summary>
    private static string TsWritten(string dialect, string table) =>
        dialect switch
        {
            DialectNames.SqlServer => $"dbo.{table}",
            DialectNames.PostgreSql => $"public.{table}",
            _ => table,
        };

    /// <summary>修飾の無い表の、構造の行での名前（DDL は図の綴りのまま、同期スクリプトは既定のスキーマを付けて書く）</summary>
    private static string TsName(bool sync, string dialect, string table) =>
        sync ? TsWritten(dialect, table) : table;

    /// <summary>修飾の無い表の、同期スクリプトの文字列での名前</summary>
    private static string TsWrittenQuoted(string dialect, string table) =>
        dialect switch
        {
            DialectNames.SqlServer => $"[dbo].{CvQuote(dialect, table)}",
            DialectNames.PostgreSql => $"\"public\".{CvQuote(dialect, table)}",
            _ => CvQuote(dialect, table),
        };

    /// <summary>親 p（id）と子 c（id・v・w）</summary>
    private static (Entity Parent, Entity Child) TsTables(string dialect, string prefix = "") =>
        (
            Table(prefix + "p", Pk("id", IntType[dialect])),
            Table(
                prefix + "c",
                Pk("id", IntType[dialect]),
                Col("v", IntType[dialect], nullable: false),
                Col("w", IntType[dialect], nullable: false)
            )
        );

    private static IEnumerable<DialectDdlRow> TableSchemaRows() =>
        [
            DialectDdlRow
                .SyncDiff(
                    "sync-existing-table-schema-beside-new-table",
                    "同期: 同期が作る表と、DB にある表の間の外部キーは、親も子もスキーマ付きで書く。名前の無い外部キー・一意制約の既定名は表名だけから作る",
                    P.SyncOther,
                    E.ForeignKey,
                    F.Quote,
                    d =>
                    {
                        var (liveParent, liveChild) = TsTables(d);
                        var (parent, child) = TsTables(d);
                        var added = Table(
                            "n",
                            Pk("id", IntType[d]),
                            Col("p_id", IntType[d], nullable: false)
                        );
                        added.Description = "added table";
                        child.Description = "existing table";
                        child.Columns.Add(Col("note", IntType[d]));
                        child.UniqueConstraints.Add(
                            new UniqueConstraint { ColumnIds = [child.Columns[1].Id] }
                        );
                        return CvDiff(
                            [liveParent, liveChild],
                            [],
                            [parent, child, added],
                            [
                                CvLink(parent, added, 1, null),
                                CvLink(added, child, 1, null),
                                CvLink(parent, child, 2, null),
                            ]
                        );
                    }
                )
                .ExpectWithDialect(
                    [Ss, Pg, My, Or],
                    (d, e) =>
                        e.Lines(
                                $"table {TsWritten(d, "n")}",
                                $"fk {TsWritten(d, "n")} FK_n_p (p_id) -> {TsWritten(d, "p")} (id)*",
                                $"fk {TsWritten(d, "c")} FK_c_n (v) -> {TsWritten(d, "n")} (id)*",
                                $"fk {TsWritten(d, "c")} FK_c_p (w) -> {TsWritten(d, "p")} (id)*",
                                $"uq {TsWritten(d, "c")} UQ_c_v (v)*"
                            )
                            .Text($"ALTER TABLE {TsWrittenQuoted(d, "c")} ADD *note*")
                            .NoText("*dbo_*", "*public_*")
                )
                .Expect(
                    Ss,
                    e =>
                        e.Text(
                                "CREATE TABLE [dbo].[n] (",
                                "*@level0name=N'dbo', @level1type=N'TABLE',  @level1name=N'n'*",
                                "*@level0name=N'dbo', @level1type=N'TABLE',  @level1name=N'c'*"
                            )
                            .NoText("*@default_schema*", "*SCHEMA_NAME()*")
                )
                .Expect(
                    Pg,
                    e =>
                        e.Text(
                            "CREATE TABLE \"public\".\"n\" (",
                            "COMMENT ON TABLE \"public\".\"n\" IS *",
                            "COMMENT ON TABLE \"public\".\"c\" IS *"
                        )
                )
                .Expect([My, Or], e => e.NoText("*dbo*", "*public*")),
            DialectDdlRow
                .SyncDiff(
                    "sync-existing-table-schema-beside-same-name-in-other-schema",
                    "同期: 別のスキーマの同じ名前の表は図のスキーマのまま、既定のスキーマの表はスキーマを足して書く",
                    P.SyncAddColumn,
                    E.Table,
                    F.Quote,
                    d =>
                    {
                        var (liveParent, liveChild) = TsTables(d);
                        var (otherLiveParent, otherLiveChild) = TsTables(d, "app.");
                        var (parent, child) = TsTables(d);
                        var (otherParent, otherChild) = TsTables(d, "app.");
                        child.Columns.Add(Col("own", IntType[d]));
                        otherChild.Columns.Add(Col("other", IntType[d]));
                        return CvDiff(
                            [liveParent, liveChild, otherLiveParent, otherLiveChild],
                            [],
                            [parent, child, otherParent, otherChild],
                            [CvLink(parent, otherChild, 1, "FK_x")]
                        );
                    }
                )
                .ExpectWithDialect(
                    [Ss, Pg, My, Or],
                    (d, e) =>
                        e.Text(
                            $"ALTER TABLE {TsWrittenQuoted(d, "c")} ADD *own*",
                            $"ALTER TABLE {CvQuote(d, "app")}.{CvQuote(d, "c")} ADD *other*"
                        )
                )
                .ExpectWithDialect(
                    [Ss, Pg, Or],
                    (d, e) => e.Lines($"fk app.c FK_x (v) -> {TsWritten(d, "p")} (id)*")
                )
                // MySQL は修飾の無い親の表を子の表の DB から探すので、親には流すときの接続先の DB の名前を付ける
                .Expect(
                    My,
                    e =>
                        e.Text(
                            "SET @sql = IFNULL(CONCAT('ALTER TABLE `app`.`c` ADD CONSTRAINT `FK_x` FOREIGN KEY (`v`) REFERENCES `', REPLACE(DATABASE(), '`', '``'), '`.`p` (`id`)'), 'QuickER: select the database of p first');"
                        )
                ),
            DialectDdlRow
                .SyncDiff(
                    "sync-existing-table-schema-primary-key-default-name",
                    "同期: 主キーを付け直す文は表をスキーマ付きで書き、主キーの既定名は表名だけから作る",
                    P.SyncOther,
                    E.PrimaryKey,
                    F.ConstraintName,
                    d =>
                    {
                        var (_, live) = TsTables(d);
                        var (_, target) = TsTables(d);
                        target.Columns[1].IsPrimaryKey = true;

                        return CvDiff([live], [], [target], []);
                    }
                )
                .ExpectWithDialect(
                    [Ss, Pg, Or],
                    (d, e) =>
                        e.Text(
                                $"ALTER TABLE {TsWrittenQuoted(d, "c")} ADD CONSTRAINT {CvQuote(d, "PK_c")} PRIMARY KEY*"
                            )
                            .NoText("*PK_dbo*", "*PK_public*")
                ),
            DialectDdlRow
                .SyncItems(
                    "sync-existing-table-schema-unnamed-constraint-lookup",
                    "同期: 名前の分からない外部キーの名前をカタログから引く文も、DB にある表をスキーマ付きで指す",
                    P.SyncOther,
                    E.ForeignKey,
                    F.Quote,
                    d =>
                    {
                        var (parent, child) = TsTables(d);
                        return CvLiveItems(
                            [parent, child],
                            [CvLink(parent, child, 1, null)],
                            new SchemaDiffItem
                            {
                                Kind = SchemaDiffKind.DropForeignKey,
                                TableName = "c",
                                ParentEntity = parent,
                                ChildEntity = child,
                                Relationship = CvLink(parent, child, 1, null),
                                ForeignKeyColumnPairs = [new("id", "v")],
                                IsSelected = true,
                            }
                        );
                    }
                )
                .Expect(
                    Ss,
                    e =>
                        e.Text(
                            "*fk.parent_object_id = OBJECT_ID(N'[dbo].[c]')*",
                            "*fk.referenced_object_id = OBJECT_ID(N'[dbo].[p]')*",
                            "*N'ALTER TABLE [dbo].[c] DROP CONSTRAINT '*"
                        )
                )
                .Expect(
                    Pg,
                    e =>
                        e.Text(
                            "*con.conrelid = to_regclass('\"public\".\"c\"')*",
                            "*con.confrelid = to_regclass('\"public\".\"p\"')*",
                            "*EXECUTE 'ALTER TABLE \"public\".\"c\" DROP CONSTRAINT '*"
                        )
                ),
        ];
}
