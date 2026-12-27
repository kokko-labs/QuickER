using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>orders の列 customer と、customers とのリレーションの名前がぶつかる知らせの文（両ホストで同じ英語）</summary>
    private const string CustomerClashNote =
        "Note: Column 'customer' of table 'orders' clashes with Customer, the C# name generated for the relationship with table 'customers'. C# code generation will refuse this diagram until the column or a table is renamed.";

    /// <summary>
    /// customers（id）と orders（id・customer・payer・ship_customer_id・bill_customer_id・payer_id）。リレーションが 1 本だけだと、
    /// その名前 Customer が列 customer とぶつかる
    /// </summary>
    private static IEnumerable<(string Tool, object Args)> ClashTables =>
        [
            ("add_entity", new { table_name = "customers" }),
            KeyColumn("customers", "id"),
            ("add_entity", new { table_name = "orders" }),
            KeyColumn("orders", "id"),
            .. new[]
            {
                "customer",
                "payer",
                "ship_customer_id",
                "bill_customer_id",
                "payer_id",
            }.Select(column =>
                (
                    "add_column",
                    (object)
                        new
                        {
                            table_name = "orders",
                            column_name = column,
                            data_type = "int",
                        }
                )
            ),
        ];

    /// <summary>
    /// リレーションの操作でリレーションから作る C# の名前がぶつかると、呼び出しは成功のまま、両ホストが同じ注意文を添える規則
    /// </summary>
    private static IEnumerable<ToolRow> RelationshipNameClashRows()
    {
        yield return Row(
                "relationship-name-clash-add-is-noted-once",
                "add_relationship でぶつかると注意文を 1 つだけ添え、その後の関わらない呼び出しには添えない"
            )
            .Base(ClashTables)
            .Call(
                "add_relationship",
                ClashRelationshipArgs("ship_customer_id", "FK_ship"),
                e => e.Ok().Result.Contains(CustomerClashNote).Result.Absent("_customer")
            )
            .Call(
                "set_entity_property",
                new { table_name = "customers", memo = "m" },
                e => e.Ok().Result.Absent("C# name")
            );

        yield return Row(
                "relationship-name-clash-pairs-and-remove-are-noted",
                "2 本のリレーションはぶつからず、列ペアの変更と 1 本の削除で新しくできたぶつかりだけを知らせる"
            )
            .Base(ClashTables)
            .Arrange("add_relationship", ClashRelationshipArgs("ship_customer_id", "FK_ship"))
            .Call(
                "add_relationship",
                ClashRelationshipArgs("bill_customer_id", "FK_bill"),
                e => e.Ok().Result.Absent("C# name")
            )
            .Call(
                "set_relationship_property",
                new
                {
                    source_table = "customers",
                    target_table = "orders",
                    constraint_name = "FK_bill",
                    source_columns = new[] { "id" },
                    target_columns = new[] { "payer_id" },
                },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "Note: Column 'payer' of table 'orders' clashes with Payer, the C# name generated for the relationship with table 'customers'."
                        )
            )
            .Call(
                "remove_relationship",
                new
                {
                    source_table = "customers",
                    target_table = "orders",
                    constraint_name = "FK_bill",
                },
                e => e.Ok().Result.Contains(CustomerClashNote).Result.Absent("'payer'")
            );

        yield return Row(
                "relationship-name-clash-type-and-column-removal-are-noted",
                "多対多からの種別の変更と、外部キーの列の削除でできたぶつかりを知らせる"
            )
            .Base(ClashTables)
            .Arrange("add_relationship", ClashRelationshipArgs("ship_customer_id", "FK_ship"))
            .Call(
                "set_relationship_property",
                new
                {
                    source_table = "customers",
                    target_table = "orders",
                    relationship_type = "ManyToMany",
                },
                e => e.Ok().Result.Absent("C# name")
            )
            .Call(
                "set_relationship_property",
                new
                {
                    source_table = "customers",
                    target_table = "orders",
                    relationship_type = "OneToMany",
                    source_columns = new[] { "id" },
                    target_columns = new[] { "ship_customer_id" },
                },
                e => e.Ok().Result.Contains(CustomerClashNote)
            )
            .Call(
                "add_relationship",
                ClashRelationshipArgs("bill_customer_id", "FK_bill"),
                e => e.Ok().Result.Absent("C# name")
            )
            .Call(
                "remove_column",
                new { table_name = "orders", column_name = "bill_customer_id" },
                e => e.Ok().Result.Contains(CustomerClashNote)
            );
    }

    private static object ClashRelationshipArgs(string foreignKey, string name) =>
        new
        {
            source_table = "customers",
            target_table = "orders",
            relationship_type = "OneToMany",
            source_columns = new[] { "id" },
            target_columns = new[] { foreignKey },
            constraint_name = name,
        };
}
