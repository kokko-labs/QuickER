using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>128 文字の親テーブル名（SQL Server の識別子の長さの上限ちょうど）</summary>
    private static string LongParent => new('p', 128);

    /// <summary>128 文字の子テーブル名</summary>
    private static string LongChild => new('c', 128);

    /// <summary>
    /// 子・親の外部キーの既定名を SQL Server の上限で縮めた名前（<see cref="ConstraintNames.ForeignKey"/> が返す値。
    /// 先頭の部分＋<c>_</c>＋縮める前の名前の SHA-256 の先頭 8 桁）
    /// </summary>
    /// <remarks>
    /// この節の名前は製品の関数で求めずに値で書く。表の行は静的な初期化で組むので、そこで製品の関数を呼ぶと、変異テストで最初に表を
    /// 触ったときの変異の下の値（か型の初期化の失敗）がプロセスの寿命のあいだ残るため（tests/QuickER.Tests/TestSupport/CLAUDE.md
    /// 「変異テスト（Stryker.NET）」）。
    /// </remarks>
    private static string ShortenedForeignKey => "FK_" + new string('c', 116) + "_9ed24607";

    /// <summary>子・親の外部キーの縮める前の既定名</summary>
    private static string UnshortenedForeignKey => $"FK_{LongChild}_{LongParent}";

    /// <summary>子の parent_id の一意制約の合成名を SQL Server の上限で縮めた名前（<see cref="UniqueConstraint.SynthesizeName"/> が返す値）</summary>
    private static string ShortenedSynthesizedUnique => "UQ_" + new string('c', 116) + "_240bbb35";

    /// <summary>子の parent_id の一意制約の縮める前の合成名</summary>
    private static string UnshortenedSynthesizedUnique => $"UQ_{LongChild}_parent_id";

    /// <summary>子の主キーの既定名を SQL Server の上限で縮めた名前（<see cref="ConstraintNames.PrimaryKey"/> が返す値）</summary>
    private static string ShortenedPrimaryKey => "PK_" + new string('c', 116) + "_6c8a46e8";

    /// <summary>上限を超える名前（SQL Server は 128 の UTF-16 コード単位）</summary>
    private static string OverLimitName => new('a', 129);

    /// <summary>128 文字の親子テーブル（どちらも主キー id を持ち、子に parent_id を足す）</summary>
    private static IEnumerable<(string Tool, object Args)> LongTables =>
        [
            ("add_entity", new { table_name = LongParent }),
            (
                "add_column",
                new
                {
                    table_name = LongParent,
                    column_name = "id",
                    data_type = "int",
                    is_primary_key = true,
                }
            ),
            ("add_entity", new { table_name = LongChild }),
            (
                "add_column",
                new
                {
                    table_name = LongChild,
                    column_name = "id",
                    data_type = "int",
                    is_primary_key = true,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = LongChild,
                    column_name = "parent_id",
                    data_type = "int",
                }
            ),
        ];

    private static object LongRelationshipArgs(string childColumn) =>
        new
        {
            source_table = LongParent,
            target_table = LongChild,
            relationship_type = "OneToMany",
            source_columns = new[] { "id" },
            target_columns = new[] { childColumn },
        };

    /// <summary>名前の無いリレーション（取込・古いファイル・手編集で生じる）を 1 本持つ 128 文字の親子の図</summary>
    private static ToolRow WithUnnamedLongRelationship(ToolRow row) =>
        row.Base(CustomerOrder)
            .Base(LongTables)
            .Arrange("add_relationship", LongRelationshipArgs("parent_id"))
            .Seed("リレーションの制約名を消す", session => session.ClearConstraintNames());

    /// <summary>
    /// 既定の制約名を図の対象 DBMS の上限に収めること、名前の上限を超える名前への注意文、一意制約の名前の衝突検査、
    /// 名前の無いリレーションの DDL 上の名前
    /// </summary>
    private static IEnumerable<ToolRow> NamesRows()
    {
        // ---------------- 既定名を上限に収める ----------------

        yield return Row(
                "long-default-name-add-relationship-stores-shortened-default",
                "add_relationship: 名前を省くと、図の対象 DBMS の上限に収めた既定名を保存する"
            )
            .Base(CustomerOrder)
            .Base(LongTables)
            .Call(
                "add_relationship",
                LongRelationshipArgs("parent_id"),
                e =>
                    e.Ok()
                        .Schema.Single(
                            $"rel {LongParent}->{LongChild} OneToMany name={ShortenedForeignKey} *"
                        )
                        .Check(
                            "保存した名前が上限に収まる",
                            observation =>
                            {
                                var line = observation.After.Single(line =>
                                    line.StartsWith(
                                        $"rel {LongParent}->{LongChild} ",
                                        StringComparison.Ordinal
                                    )
                                );
                                var start = line.IndexOf(" name=", StringComparison.Ordinal) + 6;
                                var name = line[
                                    start..line.IndexOf(" del=", StringComparison.Ordinal)
                                ];

                                return IdentifierLengthLimits.SqlServer.Fits(name)
                                    ? null
                                    : $"上限を超える名前: {name}";
                            }
                        )
            );

        yield return Row(
                "long-default-name-summary-shows-shortened-synthesized-unique-name",
                "get_diagram_summary: 一意制約の合成名は、図の対象 DBMS の上限に収めた名前（DDL と同じ）を見せる"
            )
            .Base(CustomerOrder)
            .Base(LongTables)
            .Arrange(
                "set_unique_constraint",
                new { table_name = LongChild, columns = new[] { "parent_id" } }
            )
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok()
                        .Result.Contains(ShortenedSynthesizedUnique)
                        .Result.Absent(UnshortenedSynthesizedUnique)
            );

        yield return WithUnnamedLongRelationship(
                Row(
                    "long-default-name-add-relationship-name-equal-to-shortened-default-of-unnamed-is-rejected",
                    "add_relationship: 名前の無い外部キーが持つ、上限で縮めた既定名と同じ constraint_name は断る"
                )
            )
            .Arrange(
                "add_column",
                new
                {
                    table_name = LongChild,
                    column_name = "parent_id2",
                    data_type = "int",
                }
            )
            .Call(
                "add_relationship",
                new
                {
                    source_table = LongParent,
                    target_table = LongChild,
                    relationship_type = "OneToMany",
                    source_columns = new[] { "id" },
                    target_columns = new[] { "parent_id2" },
                    constraint_name = ShortenedForeignKey,
                },
                e => e.Fails().Result.Contains(ShortenedForeignKey).Schema.Kind("rel", "rel *")
            );

        yield return Row(
                "long-default-name-set-unique-constraint-name-equal-to-shortened-primary-key-name-is-rejected",
                "set_unique_constraint: 主キーの、上限で縮めた既定名と同じ name は断る"
            )
            .Base(CustomerOrder)
            .Base(LongTables)
            .Call(
                "set_unique_constraint",
                new
                {
                    table_name = LongChild,
                    columns = new[] { "parent_id" },
                    name = ShortenedPrimaryKey,
                },
                e => e.Fails().Result.Contains(ShortenedPrimaryKey).Schema.Kind("uq")
            );

        yield return WithUnnamedLongRelationship(
                Row(
                    "long-default-name-unnamed-relationship-is-shown-and-removed-by-shortened-default",
                    "名前の無い外部キーは、上限で縮めた既定名（DDL と同じ）で要約に出て、その名前で消せる"
                )
            )
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok().Result.Contains(ShortenedForeignKey).Result.Absent(UnshortenedForeignKey)
            )
            .Call(
                "remove_relationship",
                new
                {
                    source_table = LongParent,
                    target_table = LongChild,
                    constraint_name = ShortenedForeignKey,
                },
                e => e.Ok().Schema.Kind("rel")
            );

        yield return WithUnnamedLongRelationship(
                Row(
                    "long-default-name-add-relationship-duplicate-of-unnamed-names-it-by-shortened-default",
                    "add_relationship: 名前の無い外部キーと同じ列ペアの重複は、上限で縮めた既定名でその外部キーを名指しして断る"
                )
            )
            .Call(
                "add_relationship",
                LongRelationshipArgs("parent_id"),
                e =>
                    e.Fails()
                        .Result.Contains(ShortenedForeignKey)
                        .Result.Absent(UnshortenedForeignKey)
            );

        // ---------------- 名前の上限を超える名前への注意文 ----------------

        yield return Row(
                "name-limit-add-entity-over-limit-appends-note",
                "add_entity: 上限を超えるテーブル名は保存したうえで注意文を添える"
            )
            .Base(CustomerOrder)
            .Call(
                "add_entity",
                new { table_name = OverLimitName },
                e =>
                    e.Ok()
                        .Result.Contains("Note:", OverLimitName, "128 UTF-16 code units")
                        .Schema.Contains($"table {OverLimitName} *")
            );

        yield return Row(
                "name-limit-add-column-over-limit-appends-note",
                "add_column: 上限を超えるカラム名に注意文を添える"
            )
            .Base(CustomerOrder)
            .Call(
                "add_column",
                new
                {
                    table_name = "Customer",
                    column_name = OverLimitName,
                    data_type = "int",
                },
                e => e.Ok().Result.Contains("Note:", "column of 'Customer'", OverLimitName)
            );

        yield return Row(
                "name-limit-rename-table-over-limit-appends-note",
                "set_entity_property: 上限を超えるテーブル名への変更に注意文を添える"
            )
            .Base(CustomerOrder)
            .Call(
                "set_entity_property",
                new { table_name = "Customer", new_table_name = OverLimitName },
                e => e.Ok().Result.Contains("Note:", OverLimitName)
            );

        yield return Row(
                "name-limit-add-relationship-over-limit-constraint-name-appends-note",
                "add_relationship: 上限を超える constraint_name に注意文を添える"
            )
            .Base(CustomerOrder)
            .Call(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    source_columns = new[] { "CustomerId" },
                    target_columns = new[] { "CustomerId" },
                    constraint_name = OverLimitName,
                },
                e => e.Ok().Result.Contains("Note:", "foreign key", OverLimitName)
            );

        yield return Row(
                "name-limit-set-unique-constraint-over-limit-name-appends-note",
                "set_unique_constraint: 上限を超える name に注意文を添える"
            )
            .Base(CustomerOrder)
            .Call(
                "set_unique_constraint",
                new
                {
                    table_name = "Customer",
                    columns = new[] { "Name" },
                    name = OverLimitName,
                },
                e =>
                    e.Ok()
                        .Result.Contains("Note:", "unique constraint of 'Customer'", OverLimitName)
            );

        yield return Row(
                "name-limit-within-limit-adds-no-note-and-existing-violation-is-not-repeated",
                "上限内の名前には注意文を添えず、すでにある違反を次の呼び出しで繰り返さない"
            )
            .Base(CustomerOrder)
            .Call("add_entity", new { table_name = "Product" }, e => e.Ok().Result.Absent("Note:"))
            .Call(
                "add_entity",
                new { table_name = OverLimitName },
                e => e.Ok().Result.Contains("Note:")
            )
            .Call(
                "add_entity",
                new { table_name = "Category" },
                e => e.Ok().Result.Absent("Note:")
            );

        // ---------------- 一意制約の名前の衝突検査 ----------------

        foreach (
            var (shape, secondName) in new[]
            {
                ("same-name", "UQ_Customer_Name"),
                ("case-only-difference", "uq_customer_name"),
                ("padded-name", "  UQ_Customer_Name  "),
            }
        )
        {
            yield return Row(
                    $"unique-constraint-name-repeated-with-own-name-succeeds-{shape}",
                    "set_unique_constraint: 同じ列集合・同じ名前（大文字小文字違いも）で呼び直しても成功し、制約は 1 つのまま"
                )
                .Base(CustomerOrder)
                .Arrange(
                    "set_unique_constraint",
                    new
                    {
                        table_name = "Customer",
                        columns = new[] { "Name" },
                        name = "UQ_Customer_Name",
                    }
                )
                .Call(
                    "set_unique_constraint",
                    new
                    {
                        table_name = "Customer",
                        columns = new[] { "Name" },
                        name = secondName,
                    },
                    e => e.Ok().Schema.Kind("uq", $"uq Customer.{secondName.Trim()} (Name)")
                );
        }

        yield return Row(
                "unique-constraint-name-of-another-constraint-is-rejected",
                "set_unique_constraint: 別の制約が使っている名前は拒否し、図を変えない"
            )
            .Base(CustomerOrder)
            .Arrange(
                "set_unique_constraint",
                new
                {
                    table_name = "Customer",
                    columns = new[] { "Name" },
                    name = "UQ_Customer_Name",
                }
            )
            .Call(
                "set_unique_constraint",
                new
                {
                    table_name = "Order",
                    columns = new[] { "CustomerId" },
                    name = "uq_customer_name",
                },
                e =>
                    e.Fails()
                        .Result.Contains("uq_customer_name")
                        .Schema.Kind("uq", "uq Customer.UQ_Customer_Name (Name)")
            );

        // ---------------- 名前の無いリレーションの DDL 上の名前 ----------------

        // 同じ向きの 2 本は、先の 1 本が既定名を取り、後の 1 本は子の列名を足した名前になる（ConstraintNames.ResolveForeignKeyNames が
        // 付ける名前＝DDL・同期と同じ。値で書く理由は ShortenedForeignKey の remarks）
        const string nameByCustomerId = "FK_Order_Customer";
        const string nameByShipTo = "FK_Order_Customer_ShipToCustomerId";

        yield return TwoUnnamedRelationships(
                Row(
                    "unnamed-relationship-remove-selects-unnamed-by-its-ddl-name",
                    "同じ向きのテーブル対に名前の無いリレーションが 2 本あっても、DDL が付ける名前で 1 本を選んで消せる"
                )
            )
            .Call(
                "remove_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    constraint_name = nameByCustomerId,
                },
                e =>
                    e.Ok()
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToMany name=* del=* upd=* pairs=(CustomerId>ShipToCustomerId)"
                        )
            );

        yield return TwoUnnamedRelationships(
                Row(
                    "unnamed-relationship-summary-shows-ddl-name",
                    "get_diagram_summary は、名前の無いリレーションにも DDL が付ける名前を示す"
                )
            )
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok()
                        .Result.Contains(nameByCustomerId, nameByShipTo)
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToMany name=- *",
                            "rel Customer->Order OneToMany name=- *"
                        )
            );

        // 名前の衝突の判定は論理の制約の名前も数える（図の上では同じ名前の制約を 2 つ持たない）
        yield return Row(
                "logical-constraint-names-are-counted-as-taken",
                "add_relationship・set_unique_constraint は論理の制約の名前とぶつかる名前を断る"
            )
            .Base(CustomerOrder)
            .Arrange(
                "set_unique_constraint",
                new
                {
                    table_name = "Customer",
                    columns = new[] { "Name" },
                    name = "UQ_Logical",
                    is_logical = true,
                }
            )
            .Arrange(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    constraint_name = "FK_Logical",
                    is_logical = true,
                }
            )
            .Call(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    source_columns = new[] { "CustomerId" },
                    target_columns = new[] { "ShipToCustomerId" },
                    relationship_type = "OneToMany",
                    constraint_name = "uq_logical",
                },
                e => e.Fails().Result.Contains("uq_logical").Unchanged()
            )
            .Call(
                "set_unique_constraint",
                new
                {
                    table_name = "Order",
                    columns = new[] { "ShipToCustomerId" },
                    name = "FK_LOGICAL",
                },
                e => e.Fails().Result.Contains("FK_LOGICAL").Unchanged()
            );
    }

    /// <summary>Customer → Order に、CustomerId と ShipToCustomerId の 2 本の名前の無いリレーションを用意する</summary>
    private static ToolRow TwoUnnamedRelationships(ToolRow row)
    {
        row.Base(CustomerOrder);

        foreach (var column in new[] { "CustomerId", "ShipToCustomerId" })
        {
            row.Arrange(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    source_columns = new[] { "CustomerId" },
                    target_columns = new[] { column },
                    relationship_type = "OneToMany",
                }
            );
        }

        return row.Seed("リレーションの制約名を消す", session => session.ClearConstraintNames());
    }
}
