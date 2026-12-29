using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using static QuickER.Tests.Provider.DdlModel;
using E = QuickER.Tests.Provider.DialectDdlElements;
using F = QuickER.Tests.Provider.DialectDdlFacets;
using P = QuickER.Tests.Provider.DialectDdlPaths;

namespace QuickER.Tests.Provider;

/// <summary>
/// 図のスキーマの名前：SQL Server・PostgreSQL の DDL と同期スクリプトは、修飾の無い表をそのスキーマの表として書く。スキーマの名前を
/// 持たない方言は読まない
/// </summary>
internal static partial class DialectDdlRows
{
    /// <summary>図のスキーマの名前を読む方言</summary>
    private static string[] DsDialects => [Ss, Pg];

    /// <summary>図のスキーマの名前を持つ図（親 p・子 c・スキーマ hr の表 q。説明・名前の無い一意制約・外部キーつき）</summary>
    private static ErDiagram DsDiagram(string dialect, string? tableSchema)
    {
        var (parent, child) = TsTables(dialect);
        var other = Table("hr.q", Pk("id", IntType[dialect]), Col("p_id", IntType[dialect]));
        parent.Description = "parent table";
        child.Columns[1].Description = "child column";
        child.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [child.Columns[2].Id] });

        return new ErDiagram
        {
            TargetDbms = dialect,
            TableSchema = tableSchema,
            Entities = [parent, child, other],
            Relationships =
            [
                CvLink(parent, child, 1, null),
                CvLink(parent, other, 1, "FK_q"),
                CvLink(other, child, 2, "FK_c_q"),
            ],
        };
    }

    /// <summary>方言の既定のスキーマの名前</summary>
    private static string DsDefault(string dialect) => dialect == Ss ? "dbo" : "public";

    private static IEnumerable<DialectDdlRow> DiagramSchemaRows() =>
        [
            DialectDdlRow
                .Ddl(
                    "ddl-table-schema-every-statement",
                    "Build: 図のスキーマの名前は、修飾の無い表を書く文の全部に付く。修飾した表はそのまま。制約の既定名は図の表の名前から作る",
                    E.SchemaQualified,
                    F.Quote,
                    d => DsDiagram(d, "sales")
                )
                .ExpectWithDialect(
                    DsDialects,
                    (d, e) =>
                        e.Lines(
                                "table sales.p",
                                "table sales.c",
                                "table hr.q",
                                "fk sales.c FK_c_p (v) -> sales.p (id)*",
                                "fk hr.q FK_q (p_id) -> sales.p (id)*",
                                "fk sales.c FK_c_q (w) -> hr.q (id)*",
                                "uq sales.c UQ_c_w (w)*"
                            )
                            .Text(
                                "-- Schema: sales. Create the schema before you run this script.",
                                $"*{CvQuote(d, "PK_p")}*"
                            )
                            .NoText("*sales_*", "*CREATE SCHEMA*")
                )
                .Expect(
                    Ss,
                    e =>
                        e.Text(
                                "*@level0name=N'sales', @level1type=N'TABLE',  @level1name=N'p'*",
                                "*@level0name=N'sales', @level1type=N'TABLE',  @level1name=N'c'*"
                            )
                            .NoText("*SCHEMA_NAME()*", "*@default_schema*")
                )
                .Expect(
                    Pg,
                    e =>
                        e.Text(
                            "COMMENT ON TABLE \"sales\".\"p\" IS *",
                            "COMMENT ON COLUMN \"sales\".\"c\".\"v\" IS *"
                        )
                )
                .Expect([My, Or, Sl], e => e.Lines("table p", "table c").NoText("*sales*")),
            DialectDdlRow
                .Ddl(
                    "ddl-table-schema-nullable-serial",
                    "Build: 表を作った直後に serial の NOT NULL を外す文にも、図のスキーマの名前が付く",
                    E.SchemaQualified,
                    F.Quote,
                    d => new ErDiagram
                    {
                        TargetDbms = d,
                        TableSchema = "sales",
                        Entities = [Table("s", Pk("id", "integer"), Col("n", "serial"))],
                    }
                )
                .Expect(
                    Pg,
                    e =>
                        e.Lines("table sales.s")
                            .Text("ALTER TABLE \"sales\".\"s\" ALTER COLUMN \"n\" DROP NOT NULL;")
                ),
            DialectDdlRow
                .Ddl(
                    "ddl-table-schema-none",
                    "Build: 図のスキーマの名前が無ければ、修飾の無い表は修飾なしで書き、スキーマの注記も出ない",
                    E.SchemaQualified,
                    F.Quote,
                    d => DsDiagram(d, null)
                )
                .ExpectAll(e =>
                    e.Lines("table p", "table c", "table hr.q", "fk c FK_c_p (v) -> p (id)*")
                        .NoText("-- Schema:*", "*dbo*", "*public*")
                ),
            DialectDdlRow
                .Ddl(
                    "ddl-table-schema-explicit-default",
                    "Build: 図に書いた方言の既定のスキーマの名前は、空とは別の値で、文に付く",
                    E.SchemaQualified,
                    F.Quote,
                    d => DsDiagram(d, d == Ss ? "dbo" : "public")
                )
                .ExpectWithDialect(
                    DsDialects,
                    (d, e) =>
                        e.Lines(
                                $"table {DsDefault(d)}.p",
                                $"fk {DsDefault(d)}.c FK_c_p (v) -> {DsDefault(d)}.p (id)*"
                            )
                            .Text($"-- Schema: {DsDefault(d)}. *")
                )
                .Expect([My, Or, Sl], e => e.Lines("table p").NoText("*public*")),
            DialectDdlRow
                .Ddl(
                    "ddl-table-schema-same-table-written-twice",
                    "Build: 図のスキーマで修飾した表と修飾の無い表が同じ表なら断る",
                    E.SchemaQualified,
                    F.Reject,
                    d => new ErDiagram
                    {
                        TargetDbms = d,
                        TableSchema = "sales",
                        Entities =
                        [
                            Table("t", Pk("id", IntType[d])),
                            Table("sales.t", Pk("id", IntType[d])),
                        ],
                    }
                )
                .Expect(DsDialects, e => e.Throws("InvalidOperationException: *sales.t*"))
                .Expect([My, Or, Sl], e => e.NoException()),
            DialectDdlRow
                .Ddl(
                    "ddl-table-schema-constraint-name-shared-with-qualified-table",
                    "Build: 図のスキーマで修飾した表と修飾の無い表の制約は同じスキーマにあるので、同じ名前を断り、両方の表を名指しする",
                    E.Unique,
                    F.Reject,
                    d => DsSameConstraintName(d, "sales")
                )
                .Expect(
                    DsDialects,
                    e =>
                        e.Throws(
                            "InvalidOperationException: *'UQ_same' of TABLE 'a' and *'UQ_same' of TABLE 'sales.b'*"
                        )
                ),
            DialectDdlRow
                .Ddl(
                    "ddl-table-schema-constraint-name-shared-with-other-schema",
                    "Build: ほかのスキーマの表の同じ名前の制約は断らない",
                    E.Unique,
                    F.Reject,
                    d => DsSameConstraintName(d, "app")
                )
                .Expect(DsDialects, e => e.NoException()),
            .. DsNameRows(),
        ];

    /// <summary>同じ名前の一意制約を持つ、修飾の無い表と <c>sales</c> で修飾した表</summary>
    private static ErDiagram DsSameConstraintName(string dialect, string tableSchema)
    {
        var tables = new[] { "a", "sales.b" }
            .Select(name =>
            {
                var table = Table(
                    name,
                    Pk("id", IntType[dialect]),
                    Col("v", IntType[dialect], nullable: false)
                );
                table.UniqueConstraints.Add(
                    new UniqueConstraint { Name = "UQ_same", ColumnIds = [table.Columns[1].Id] }
                );
                return table;
            })
            .ToList();

        return new ErDiagram
        {
            TargetDbms = dialect,
            TableSchema = tableSchema,
            Entities = tables,
        };
    }

    /// <summary>図のスキーマの名前の値 × 出力（DDL・同期スクリプト）</summary>
    /// <remarks>書ける値は引用した形で現れ、書けない値は名指しで断る。どの値も、引用の外の SQL にならない。</remarks>
    private static IEnumerable<DialectDdlRow> DsNameRows()
    {
        foreach (
            var (slug, name, accepted) in ((string, string, bool)[])
                [
                    ("close-bracket", "a]b", true),
                    ("double-quote", "a\"b", true),
                    ("single-quote", "a'b", true),
                    ("dollar-quote", "a$$b", true),
                    ("statement", "x]; DROP TABLE t;--", true),
                    ("newline", "a\nDROP TABLE t;--", false),
                    ("dot", "a.b", false),
                    ("too-long", new string('x', 129), false),
                ]
        )
        {
            var ddl = DialectDdlRow.Ddl(
                $"ddl-table-schema-name-{slug}",
                accepted
                    ? "Build: 図のスキーマの名前は、識別子と文字列の中でエスケープして書く"
                    : "Build: 書けない図のスキーマの名前は断る",
                E.SchemaQualified,
                accepted ? F.Quote : F.Reject,
                d => DsDiagram(d, name)
            );
            var sync = DialectDdlRow.SyncDiff(
                $"sync-table-schema-name-{slug}",
                accepted
                    ? "同期: 図のスキーマの名前は、識別子・文字列・動的 SQL の中でエスケープして書く"
                    : "同期: 書けない図のスキーマの名前は断る",
                P.SyncOther,
                E.SchemaQualified,
                accepted ? F.Quote : F.Reject,
                d => DsChanges(d, name)
            );

            if (!accepted)
            {
                yield return ddl.Expect(DsDialects, e => e.Throws("InvalidOperationException: *"))
                    .Expect([My, Or, Sl], e => e.NoException());
                yield return sync.Expect(DsDialects, e => e.Throws("InvalidOperationException: *"));
                continue;
            }

            var literal = name.Replace("'", "''", StringComparison.Ordinal);
            yield return ddl.ExpectWithDialect(
                    DsDialects,
                    (d, e) =>
                        e.NoException()
                            .Text(
                                $"CREATE TABLE {CvQuote(d, name)}.{CvQuote(d, "p")} (",
                                $"*REFERENCES {CvQuote(d, name)}.{CvQuote(d, "p")} (*"
                            )
                )
                .Expect(Ss, e => e.Text($"*@level0name=N'{literal}'*"))
                .Expect([My, Or, Sl], e => e.NoText($"*{name}*"));
            yield return sync.ExpectWithDialect(
                    DsDialects,
                    (d, e) =>
                        e.NoException()
                            .Text(
                                $"ALTER TABLE {CvQuote(d, name)}.{CvQuote(d, "c")} ADD *note*",
                                $"CREATE TABLE {CvQuote(d, name)}.{CvQuote(d, "n")} ("
                            )
                )
                .Expect(
                    Ss,
                    e =>
                        e.Text(
                            $"*@level0name=N'{literal}'*",
                            $"*OBJECT_ID(N'{CvQuote(Ss, name).Replace("'", "''", StringComparison.Ordinal)}.[c]')*"
                        )
                )
                .Expect(
                    Pg,
                    e =>
                        e.Text(
                            $"*to_regclass('{CvQuote(Pg, name).Replace("'", "''", StringComparison.Ordinal)}.\"c\"')*"
                        )
                );
        }
    }

    /// <summary>列・説明・主キーの変更と新しい表（名前をカタログから引く文と、文字列に名前を書く文が出る）</summary>
    private static DdlSyncDiff DsChanges(string dialect, string tableSchema)
    {
        var (_, live) = TsTables(dialect);
        var (_, target) = TsTables(dialect);
        target.Description = "changed";
        target.Columns[1].IsPrimaryKey = true;
        target.Columns.Add(Col("note", IntType[dialect]));

        return CvDiff([live], [], [target, Table("n", Pk("id", IntType[dialect]))], []) with
        {
            TableSchema = tableSchema,
        };
    }
}
