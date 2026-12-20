namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>
    /// 成功しても何も変えない呼び出しは図を書かない（GUI は履歴を積まず未保存にもしない・MCP は図のファイルを書き直さない）。
    /// 断る呼び出しは保存の前で戻るので、「書かない」は成功する呼び出しで見る
    /// </summary>
    private static IEnumerable<ToolRow> NoOpRows()
    {
        yield return SqliteParentChildRelated(
                Row(
                    "no-op-set-relationship-property-same-values-does-not-write",
                    "set_relationship_property で今と同じ種別・列ペア・参照アクション・印・制約名を指定しても図を書かない"
                )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("relationship_type", "OneToMany"),
                    ("source_columns", new[] { "CustomerId" }),
                    ("target_columns", new[] { "CustomerId" }),
                    ("on_delete", "no action"),
                    ("on_update", "NO_ACTION"),
                    ("is_logical", false),
                    ("exclude_from_graph_save", false),
                    ("new_constraint_name", " FK_Order_Customer ")
                ),
                e => e.Ok().Unchanged()
            );

        yield return Row(
                "no-op-set-entity-property-same-description-does-not-write",
                "set_entity_property で今と同じ説明を指定しても図を書かない"
            )
            .Base(CustomerOrder)
            .Call(
                "set_entity_property",
                new { table_name = "Customer", description = "" },
                e => e.Ok().Unchanged()
            );

        yield return Row(
                "no-op-set-entity-property-same-sync-flag-does-not-write",
                "set_entity_property で今と同じ exclude_from_sync（false）を指定しても図を書かない"
            )
            .Base(CustomerOrder)
            .Call(
                "set_entity_property",
                new { table_name = "Customer", exclude_from_sync = false },
                e => e.Ok().Unchanged()
            );

        // 印は図に書き込んで置く（GUI のホストは読込の ViewModel の写しを通る）
        yield return Row(
                "no-op-set-entity-property-same-sync-flag-true-from-file-does-not-write",
                "図のファイルが持つ同期の対象にしない印と同じ exclude_from_sync（true）を指定しても図を書かない"
            )
            .Base(CustomerOrder)
            .Seed(
                "Customer に同期の対象にしない印を付ける（図に書き込む）",
                session =>
                    session.EditSchema(diagram =>
                        diagram
                            .Entities.Single(entity => entity.TableName == "Customer")
                            .ExcludeFromSync = true
                    )
            )
            .Call(
                "set_entity_property",
                new { table_name = "Customer", exclude_from_sync = true },
                e => e.Ok().Unchanged()
            );

        yield return Row(
                "no-op-set-column-property-same-data-type-does-not-write",
                "set_column_property で今と同じデータ型を指定しても図を書かない"
            )
            .Base(CustomerOrder)
            .Call(
                "set_column_property",
                new
                {
                    table_name = "Customer",
                    column_name = "Name",
                    data_type = "nvarchar(50)",
                },
                e => e.Ok().Unchanged()
            );

        yield return Row(
                "no-op-set-column-property-nullable-on-primary-key-does-not-write",
                "set_column_property で主キー列へ is_nullable=true を指定しても（無視して注意を添えるだけで）図を書かない"
            )
            .Base(CustomerOrder)
            .Call(
                "set_column_property",
                new
                {
                    table_name = "Customer",
                    column_name = "CustomerId",
                    is_nullable = true,
                },
                e => e.Ok().Unchanged()
            );

        var uniqueName = new
        {
            table_name = "Customer",
            columns = new[] { "Name" },
            name = "UQ_Customer_Name",
        };

        yield return Row(
                "no-op-set-unique-constraint-same-definition-does-not-write",
                "set_unique_constraint で今と同じ定義を指定しても図を書かない"
            )
            .Base(CustomerOrder)
            .Arrange("set_unique_constraint", uniqueName)
            .Call("set_unique_constraint", uniqueName, e => e.Ok().Unchanged());

        var logicalUniqueName = new
        {
            table_name = "Customer",
            columns = new[] { "Name" },
            name = "UQ_Customer_Name",
            is_logical = true,
        };

        // 論理の印も同じ値なら変更なし。印を省いた再定義も今の印を保つので変更なし
        yield return Row(
                "no-op-set-unique-constraint-same-logical-flag-does-not-write",
                "set_unique_constraint で今と同じ論理の印を指定しても、印を省いても図を書かない"
            )
            .Base(CustomerOrder)
            .Arrange("set_unique_constraint", logicalUniqueName)
            .Call("set_unique_constraint", logicalUniqueName, e => e.Ok().Unchanged())
            .Call("set_unique_constraint", uniqueName, e => e.Ok().Unchanged());

        var byCustomer = new
        {
            table_name = "Order",
            query_name = "ByCustomer",
            returns = "list",
            implementation = "dsl",
            condition = "CustomerId = @customerId",
            parameters = new[] { new { name = "customerId", source_column = "CustomerId" } },
        };

        // GUI は内蔵チャットのアダプタが upsert の前後を保存の形で比べる（MCP は図のファイルの前後を比べる）
        yield return Row(
                "no-op-set-query-same-definition-does-not-write",
                "set_query で今と同じ定義を指定しても図を書かない"
            )
            .Base(CustomerOrder)
            .Arrange("set_query", byCustomer)
            .Call("set_query", byCustomer, e => e.Ok().Unchanged());
    }
}
