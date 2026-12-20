namespace QuickER.Tests.Mcp.Tools;

internal static partial class ToolScenarioRows
{
    /// <summary>set_relationship_property の引数（Customer → Order。<paramref name="properties"/> を足す）</summary>
    private static Dictionary<string, object> SetRelationshipArgs(
        params (string Name, object Value)[] properties
    )
    {
        var args = new Dictionary<string, object>
        {
            ["source_table"] = "Customer",
            ["target_table"] = "Order",
        };

        foreach (var (name, value) in properties)
        {
            args[name] = value;
        }

        return args;
    }

    /// <summary><see cref="SqliteParentChild"/> の図に Customer → Order の外部キー（既定名 FK_Order_Customer）と子の列 BuyerId を足す</summary>
    private static ToolRow SqliteParentChildRelated(ToolRow row) =>
        SqliteParentChild(row)
            .Arrange("add_column", ColumnArgs("Order", "BuyerId", "int", nullable: false))
            .Arrange("add_relationship", RelationshipArgs("Customer", "Order"));

    /// <summary>
    /// set_relationship_property（既存のリレーションの種別・列ペア・参照アクション・印・制約名の変更）と、
    /// add_relationship の参照アクションの引数
    /// </summary>
    private static IEnumerable<ToolRow> SetRelationshipRows()
    {
        const string Base =
            "rel Customer->Order OneToMany name=FK_Order_Customer del=NoAction upd=NoAction pairs=(CustomerId>CustomerId)";

        // ---------------- 1 つずつ変える ----------------

        yield return SqliteParentChildRelated(
                Row(
                    "relationship-set-property-changes-each-property-alone-sqlite",
                    "set_relationship_property は指定したプロパティだけを変え、ほかの面を保つ"
                )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("on_delete", "CASCADE")),
                e =>
                    e.Ok()
                        .Result.Contains("FK_Order_Customer")
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToMany name=FK_Order_Customer del=Cascade upd=NoAction pairs=(CustomerId>CustomerId)"
                        )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("on_update", "set_null")),
                e => e.Ok().Schema.Kind("rel", "rel Customer->Order * del=Cascade upd=SetNull *")
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("is_logical", true)),
                e => e.Ok().Schema.Kind("rel", "rel Customer->Order * upd=SetNull * logical")
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("exclude_from_graph_save", true)),
                e => e.Ok().Schema.Kind("rel", "rel Customer->Order * logical no-graph-save")
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("new_constraint_name", "FK_Order_Buyer")),
                e =>
                    e.Ok()
                        .Result.Contains("FK_Order_Buyer")
                        .Schema.Kind("rel", "rel Customer->Order OneToMany name=FK_Order_Buyer *")
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("relationship_type", "OneToOne")),
                e =>
                    e.Ok()
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToOne name=FK_Order_Buyer del=Cascade upd=SetNull pairs=(CustomerId>CustomerId) logical no-graph-save"
                        )
            )
            // 列ペアを変えると、新しい子列に外部キーの印が付き、子列でなくなった列の印は外れる
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("source_columns", new[] { "CustomerId" }),
                    ("target_columns", new[] { "BuyerId" })
                ),
                e =>
                    e.Ok()
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToOne name=FK_Order_Buyer del=Cascade upd=SetNull pairs=(CustomerId>BuyerId) logical no-graph-save"
                        )
                        .Schema.Single("col Order.BuyerId * fk *", "col Order.CustomerId * nofk *")
            );

        // ---------------- まとめて変える ----------------

        yield return SqliteParentChildRelated(
                Row(
                    "relationship-set-property-changes-several-properties-at-once-sqlite",
                    "set_relationship_property は 1 回の呼び出しで種別・列ペア・参照アクション・印・制約名をまとめて変える"
                )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("relationship_type", "OneToOne"),
                    ("source_columns", new[] { "CustomerId" }),
                    ("target_columns", new[] { "BuyerId" }),
                    ("on_delete", "SET DEFAULT"),
                    ("on_update", "CASCADE"),
                    ("is_logical", true),
                    ("new_constraint_name", "FK_Order_Buyer")
                ),
                e =>
                    e.Ok()
                        .Result.Contains("FK_Order_Buyer")
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToOne name=FK_Order_Buyer del=SetDefault upd=Cascade pairs=(CustomerId>BuyerId) logical"
                        )
                        .Schema.Single("col Order.BuyerId * fk *", "col Order.CustomerId * nofk *")
            );

        // 多対多へ変えると、列ペアと参照アクションを外す（GUI の種別の切り替えと同じ）。グラフ保存の印は保つ
        yield return SqliteParentChild(
                Row(
                    "relationship-set-property-to-many-to-many-clears-pairs-and-actions-sqlite",
                    "set_relationship_property で多対多へ変えると、列ペアを空・参照アクションを NO ACTION にし、グラフ保存の印は保つ"
                )
            )
            .Arrange(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    on_delete = "CASCADE",
                    exclude_from_graph_save = true,
                }
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("relationship_type", "ManyToMany")),
                e =>
                    e.Ok()
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order ManyToMany name=FK_Order_Customer del=NoAction upd=NoAction pairs=() no-graph-save"
                        )
                        .Schema.Single("col Order.CustomerId * nofk *")
            );

        // 空・空白だけの名前は保存された名前を外し、前後の空白は除いて保存する
        yield return SqliteParentChildRelated(
                Row(
                    "relationship-set-property-empty-new-constraint-name-removes-name-sqlite",
                    "set_relationship_property の new_constraint_name は、空と空白だけなら名前を外し、前後の空白を除いて保存する"
                )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("new_constraint_name", "")),
                e => e.Ok().Schema.Kind("rel", "rel Customer->Order OneToMany name=- *")
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("new_constraint_name", "  FK_Order_Trimmed  ")),
                e =>
                    e.Ok()
                        .Schema.Kind("rel", "rel Customer->Order OneToMany name=FK_Order_Trimmed *")
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("new_constraint_name", "   ")),
                e => e.Ok().Schema.Kind("rel", "rel Customer->Order OneToMany name=- *")
            );

        // ---------------- 選び方（remove_relationship と同じ） ----------------

        yield return TwoUnnamedRelationships(
                Row(
                    "relationship-set-property-selects-like-remove-relationship",
                    "set_relationship_property は remove_relationship と同じく、複数一致を名前で選び、名前の無い複数一致と見つからない名前を断る"
                )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("on_delete", "CASCADE")),
                e =>
                    e.Fails()
                        .Result.Contains("FK_Order_Customer", "FK_Order_Customer_ShipToCustomerId")
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToMany name=- del=NoAction *",
                            "rel Customer->Order OneToMany name=- del=NoAction *"
                        )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("constraint_name", "FK_Order_NoSuch"),
                    ("on_delete", "CASCADE")
                ),
                e => e.Fails().Result.Contains("FK_Order_NoSuch")
            )
            .Call(
                "set_relationship_property",
                new
                {
                    source_table = "Order",
                    target_table = "Customer",
                    on_delete = "CASCADE",
                },
                e => e.Fails().Schema.Kind("rel", "rel * del=NoAction *", "rel * del=NoAction *")
            )
            // 名前の無いリレーションは DDL が付ける名前で選べる
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("constraint_name", "FK_Order_Customer_ShipToCustomerId"),
                    ("on_delete", "CASCADE")
                ),
                e =>
                    e.Ok()
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToMany name=- del=NoAction * pairs=(CustomerId>CustomerId)",
                            "rel Customer->Order OneToMany name=- del=Cascade * pairs=(CustomerId>ShipToCustomerId)"
                        )
            );

        // ---------------- 断る（どれも図を変えない） ----------------

        yield return SqliteParentChildRelated(
                Row(
                    "relationship-set-property-rejections-leave-diagram-unchanged-sqlite",
                    "set_relationship_property は、変えるものが無い・読めない種別と参照アクション・多対多の印と参照アクション・解決できない列・使われている名前を、どの変更よりも前に断る"
                )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(),
                e => e.Fails().Result.Contains("new_constraint_name").Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("relationship_type", "Bogus"), ("on_delete", "CASCADE")),
                e => e.Fails().Result.Contains("Bogus").Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("on_delete", "DROP"), ("is_logical", true)),
                e => e.Fails().Result.Contains("on_delete", "DROP").Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("on_update", "RESTRICT"), ("is_logical", true)),
                e => e.Fails().Result.Contains("on_update", "RESTRICT").Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("relationship_type", "ManyToMany"),
                    ("exclude_from_graph_save", true)
                ),
                e => e.Fails().Result.Contains("exclude_from_graph_save").Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("relationship_type", "ManyToMany"), ("on_delete", "CASCADE")),
                e => e.Fails().Result.Contains("on_delete", "ManyToMany").Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("source_columns", new[] { "CustomerId" }),
                    ("target_columns", new[] { "NoSuchColumn" }),
                    ("on_delete", "CASCADE")
                ),
                e => e.Fails().Result.Contains("NoSuchColumn").Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("target_columns", new[] { "BuyerId" })),
                e => e.Fails().Schema.Kind("rel", Base)
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(("new_constraint_name", "pk_customer"), ("is_logical", true)),
                e => e.Fails().Result.Contains("pk_customer").Schema.Kind("rel", Base)
            );

        // 同じ親子・同じ列ペアの集合の外部キーになる変更は、相手の制約名を名指しして断る（自分自身とは比べない）
        yield return SqliteParentChildRelated(
                Row(
                    "relationship-set-property-to-sibling-column-pairs-is-rejected-sqlite",
                    "set_relationship_property は、同じ親子のほかのリレーションと同じ列ペアの集合になる変更を断り、自分と同じ列ペアは断らない"
                )
            )
            .Arrange(
                "add_relationship",
                RelationshipArgs("Customer", "Order", ["CustomerId"], ["BuyerId"])
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("constraint_name", "FK_Order_Customer_BuyerId"),
                    ("source_columns", new[] { "CustomerId" }),
                    ("target_columns", new[] { "CustomerId" })
                ),
                e =>
                    e.Fails()
                        .Result.Contains("FK_Order_Customer")
                        .Schema.Kind(
                            "rel",
                            Base,
                            "rel Customer->Order OneToMany name=FK_Order_Customer_BuyerId * pairs=(CustomerId>BuyerId)"
                        )
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("constraint_name", "FK_Order_Customer_BuyerId"),
                    ("relationship_type", "OneToOne")
                ),
                e =>
                    e.Ok()
                        .Schema.Kind(
                            "rel",
                            Base,
                            "rel Customer->Order OneToOne name=FK_Order_Customer_BuyerId * pairs=(CustomerId>BuyerId)"
                        )
            );

        // ---------------- add_relationship の参照アクション ----------------

        yield return SqliteParentChild(
                Row(
                    "relationship-add-referential-actions-sqlite",
                    "add_relationship は on_delete・on_update を受け（省略は NO ACTION）、読めない値と多対多の NO ACTION でない値を断る"
                )
            )
            .Arrange("add_column", ColumnArgs("Order", "BuyerId", "int", nullable: false))
            .Call(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    on_delete = "bogus",
                },
                e => e.Fails().Result.Contains("on_delete", "bogus").Schema.Kind("rel")
            )
            .Call(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "ManyToMany",
                    on_update = "CASCADE",
                },
                e => e.Fails().Result.Contains("on_update", "ManyToMany").Schema.Kind("rel")
            )
            .Call(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    on_delete = "cascade",
                    on_update = "SET NULL",
                },
                e =>
                    e.Ok()
                        .Schema.Kind(
                            "rel",
                            "rel Customer->Order OneToMany name=FK_Order_Customer del=Cascade upd=SetNull pairs=(CustomerId>CustomerId)"
                        )
            )
            .Call(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "ManyToMany",
                    on_delete = "NO ACTION",
                },
                e =>
                    e.Ok()
                        .Schema.Contains(
                            "rel Customer->Order ManyToMany * del=NoAction upd=NoAction pairs=()"
                        )
            );

        // ---------------- 要約の参照アクション ----------------

        yield return SqliteParentChildRelated(
                Row(
                    "summary-shows-referential-actions-other-than-no-action-sqlite",
                    "get_diagram_summary はリレーションの行に NO ACTION でない参照アクションだけを書く"
                )
            )
            .Arrange(
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                    source_columns = new[] { "CustomerId" },
                    target_columns = new[] { "BuyerId" },
                    on_update = "SET DEFAULT",
                }
            )
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "(OneToMany, FK: (CustomerId → CustomerId)) [FK_Order_Customer]",
                            "(OneToMany, FK: (CustomerId → BuyerId), on update SET DEFAULT) [FK_Order_Customer_BuyerId]"
                        )
                        .Result.Absent("on delete")
            )
            .Call(
                "set_relationship_property",
                SetRelationshipArgs(
                    ("constraint_name", "FK_Order_Customer"),
                    ("on_delete", "CASCADE")
                ),
                e => e.Ok()
            )
            .Call(
                "get_diagram_summary",
                new { },
                e =>
                    e.Ok()
                        .Result.Contains(
                            "(OneToMany, FK: (CustomerId → CustomerId), on delete CASCADE) [FK_Order_Customer]"
                        )
            );
    }
}
