using QuickER.Tests.TestSupport;
using GuiStrings = QuickER.Resources.Strings;

namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>get_diagram_summary の外部キーの列ペアと制約名、主キーの順序の注記</summary>
    private static IEnumerable<ToolRow> SummaryRows()
    {
        yield return Row(
                "summary-shows-foreign-key-column-pairs-sqlserver",
                "get_diagram_summary は外部キーの列ペアを表示する"
            )
            .Base(TenantTables("TenantRef", "RegionRef"))
            .Arrange(
                "add_relationship",
                RelationshipArgs(
                    "TenantRegion",
                    "TenantUser",
                    ["TenantId", "RegionCode"],
                    ["TenantRef", "RegionRef"]
                )
            )
            .Call(
                "get_diagram_summary",
                new { },
                e => e.Ok().Result.Contains("FK: (TenantId → TenantRef, RegionCode → RegionRef)")
            );

        yield return SqliteParentChild(
                Row(
                    "summary-shows-foreign-key-column-pairs-and-constraint-name-sqlite",
                    "get_diagram_summary は外部キーの列ペアと制約名を表示する"
                )
            )
            .Arrange("add_relationship", RelationshipArgs("Customer", "Order"))
            .Call(
                "get_diagram_summary",
                new { },
                e => e.Ok().Result.Contains("FK: (CustomerId → CustomerId)", "[FK_Order_Customer]")
            );

        // 列の NOT NULL は実効値（ColumnNullability.AllowsNull）で示す。主キーの列に NULL 許容の印を手で付けた図でも NOT NULL
        // （GUI は読込で実効値へそろえるので、MCP が印をそのまま読むと 2 つのホストの要約が食い違う）
        yield return Row(
                "summary-primary-key-column-flagged-nullable-shows-not-null",
                "get_diagram_summary は主キーの列に NULL 許容の印があっても NOT NULL と示す"
            )
            .Base(CustomerOrder)
            .Seed(
                "主キーの列 Customer.CustomerId に NULL 許容の印を付ける（手で編集した図）",
                session =>
                    session.EditSchema(diagram =>
                        diagram
                            .Entities.Single(entity => entity.TableName == "Customer")
                            .Columns.Single(column => column.Name == "CustomerId")
                            .IsNullable = true
                    )
            )
            .Call(
                "get_diagram_summary",
                new { },
                e => e.Ok().Result.Contains("\n  - CustomerId: int (PK, NOT NULL)\n")
            );

        // 主キーの順序の注記は、列宣言順と食い違うときだけ出る（GUI の文言は resx・MCP は英語の固定文）
        foreach (var reversed in new[] { true, false })
        {
            var shape = reversed ? "reordered" : "natural";

            yield return PrimaryKeyOrderSummary(
                    Row(
                        $"summary-primary-key-order-note-only-when-it-differs-{shape}-sqlserver",
                        "get_diagram_summary は主キー順が列宣言順と食い違うときだけ注記する"
                    ),
                    reversed,
                    withChild: false
                )
                .Call("get_diagram_summary", new { }, e => PrimaryKeyOrderNote(e.Ok(), reversed));

            yield return PrimaryKeyOrderSummary(
                    Row(
                            $"summary-primary-key-order-note-only-when-it-differs-{shape}-sqlite",
                            "get_diagram_summary は主キー順が列宣言順と食い違うときだけ注記する"
                        )
                        .Dialect("sqlite"),
                    reversed,
                    withChild: true
                )
                .Call("get_diagram_summary", new { }, e => PrimaryKeyOrderNote(e.Ok(), reversed));
        }

        // 論理の制約は要約の行に印 logical を付ける（リレーションは種別の括弧の中・一意制約は行の末尾）。
        // 本物の制約の行には付けない（対照）。名前の無い論理のリレーションは DDL が名前を付けないので名前を示さない
        yield return SqliteParentChild(
                Row(
                    "summary-marks-logical-relationship-and-unique-constraint-sqlite",
                    "get_diagram_summary は論理のリレーション・一意制約の行に logical の印を付ける"
                )
            )
            .Arrange("add_column", ColumnArgs("Order", "BillingCustomerId", "int", nullable: false))
            .Arrange(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    is_logical = true,
                }
            )
            .Arrange(
                "add_relationship",
                RelationshipArgs("Customer", "Order", ["CustomerId"], ["BillingCustomerId"])
            )
            .Arrange(
                "set_unique_constraint",
                new
                {
                    table_name = "Order",
                    columns = new[] { "CustomerId" },
                    is_logical = true,
                }
            )
            .Arrange(
                "set_unique_constraint",
                new { table_name = "Order", columns = new[] { "BillingCustomerId" } }
            )
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "\n  Customer → Order (OneToMany, FK: (CustomerId → CustomerId), logical) [(unnamed; select it with \"unnamed-",
                            "\n  Customer → Order (OneToMany, FK: (CustomerId → BillingCustomerId)) [FK_Order_Customer]\n",
                            "\n    - UQ_Order_CustomerId (default name) (CustomerId) (logical)\n",
                            "\n    - UQ_Order_BillingCustomerId (default name) (BillingCustomerId)\n"
                        )
            );

        // グラフ保存の対象にしないリレーションは種別の括弧の中に no-graph-save を付ける（論理の印の後ろ）。印の無い行には付けない
        yield return SqliteParentChild(
                Row(
                    "summary-marks-relationship-excluded-from-graph-save-sqlite",
                    "get_diagram_summary はグラフ保存の対象にしないリレーションの行に no-graph-save の印を付ける"
                )
            )
            .Arrange("add_column", ColumnArgs("Order", "BillingCustomerId", "int", nullable: false))
            .Arrange(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    is_logical = true,
                    exclude_from_graph_save = true,
                }
            )
            .Arrange(
                "add_relationship",
                RelationshipArgs("Customer", "Order", ["CustomerId"], ["BillingCustomerId"])
            )
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "\n  Customer → Order (OneToMany, FK: (CustomerId → CustomerId), logical, no-graph-save) [(unnamed; select it with \"unnamed-",
                            "\n  Customer → Order (OneToMany, FK: (CustomerId → BillingCustomerId)) [FK_Order_Customer]\n"
                        )
            );
    }

    /// <summary>同期の対象にしない印のテーブルの見出しの印（印の無いテーブルの見出しには付けない）</summary>
    private static IEnumerable<ToolRow> SyncExclusionSummaryRows()
    {
        yield return SqliteParentChild(
                Row(
                    "summary-marks-table-excluded-from-sync-sqlite",
                    "get_diagram_summary は同期の対象にしないテーブルの見出しに (no-sync) を付ける"
                )
            )
            .Arrange("set_entity_property", new { table_name = "Order", exclude_from_sync = true })
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok()
                        .Result.Contains("\n[Order] (no-sync)\n")
                        .Result.Absent("[Customer] (no-sync)")
            );
    }

    /// <summary>
    /// 複合主キーの親 TenantRegion（列宣言順 TenantId, RegionCode）の図。<paramref name="reversed"/> が真なら主キーの実効順を
    /// 列宣言順の逆へ宣言し、<paramref name="withChild"/> が真なら同名の外部キー列候補を持つ子 TenantUser も作る
    /// </summary>
    private static ToolRow PrimaryKeyOrderSummary(ToolRow row, bool reversed, bool withChild)
    {
        row.Base(TenantTables());

        if (withChild)
        {
            row.Arrange("add_column", ColumnArgs("TenantUser", "TenantId", "int", nullable: false))
                .Arrange(
                    "add_column",
                    ColumnArgs("TenantUser", "RegionCode", "nvarchar(10)", nullable: false)
                );
        }

        if (reversed)
        {
            row.Arrange(
                "set_primary_key",
                new { table_name = "TenantRegion", columns = new[] { "RegionCode", "TenantId" } }
            );
        }

        return row;
    }

    /// <summary>主キー順の注記があるか（<paramref name="reversed"/>）・無いかを、ホストごとの文言で表明する</summary>
    private static ToolExpect PrimaryKeyOrderNote(ToolExpect expect, bool reversed) =>
        reversed
            ? expect
                .ForHost(
                    ToolHostKind.Gui,
                    "GUI の応答は resx（UI の言語）・MCP は英語の固定文",
                    gui =>
                        gui.Result.Contains(
                            string.Format(
                                GuiStrings.Tool_Summary_PrimaryKeyOrder,
                                "RegionCode, TenantId"
                            )
                        )
                )
                .ForHost(
                    ToolHostKind.File,
                    "GUI の応答は resx（UI の言語）・MCP は英語の固定文",
                    file => file.Result.Contains("Primary key order: RegionCode, TenantId")
                )
            : expect
                .ForHost(
                    ToolHostKind.Gui,
                    "GUI の応答は resx（UI の言語）・MCP は英語の固定文",
                    gui =>
                        gui.Result.Absent(
                            GuiStrings
                                .Tool_Summary_PrimaryKeyOrder.Replace("{0}", string.Empty)
                                .Trim()
                        )
                )
                .ForHost(
                    ToolHostKind.File,
                    "GUI の応答は resx（UI の言語）・MCP は英語の固定文",
                    file => file.Result.Absent("Primary key order")
                );
}
