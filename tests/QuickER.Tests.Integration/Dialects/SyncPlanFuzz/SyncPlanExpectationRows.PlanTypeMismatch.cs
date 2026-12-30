using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using C = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.SyncPlanExpectationCapabilities;
using I = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationItems;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段の期待の行（外部キーの両端の型の食い違い：外し直さずに警告する・選んだ外部キーの作り直しと追加を外す・
/// 方言の型の正規化と文字列の長さだけの違い・暗黙コミットの方言で必ず断られる文を先頭へ）
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>主キーの変更で付け直す外部キーの片側の長さだけを変える形（形, 方言, 両端の型, 子の新しい型, 外し直すか）</summary>
    private static (
        string Shape,
        string Dialect,
        string KeyType,
        string NewChildType,
        bool Rebuilds
    )[] StringLengthOnlyForeignKeyShapes =>
        [
            ("sqlserver", DialectNames.SqlServer, "varchar(10)", "varchar(20)", false),
            ("postgresql", DialectNames.PostgreSql, "varchar(10)", "varchar(20)", true),
            ("mysql", DialectNames.MySql, "varchar(10)", "varchar(20)", true),
            ("oracle-char", DialectNames.Oracle, "VARCHAR2(10 CHAR)", "VARCHAR2(20 CHAR)", true),
            ("oracle-byte", DialectNames.Oracle, "VARCHAR2(10)", "VARCHAR2(20 CHAR)", true),
            ("sqlite", DialectNames.Sqlite, "VARCHAR(10)", "VARCHAR(20)", true),
        ];

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PlanTypeMismatchRows() =>
        [
            .. new[] { ("child", "orders", "customer_id"), ("parent", "customer", "id") }.Select(
                side =>
                    (ScenarioRow<SyncPlanExpectationInput>)
                        Row(
                                $"plan-type-mismatch-one-side-warns-and-does-not-inject-{side.Item1}",
                                "型の食い違い: 片側だけの型変更では外部キーを外し直さず警告する",
                                DialectNames.MySql
                            )
                            .Live(s => ExpectationScenarios.CustomerOrders(s))
                            .Items(_ =>
                                [
                                    new SchemaDiffItem
                                    {
                                        Kind = SchemaDiffKind.AlterColumn,
                                        TableName = side.Item2,
                                        ColumnName = side.Item3,
                                        Column = S.Nullable(side.Item3, "BIGINT"),
                                        IsSelected = true,
                                    },
                                ]
                            )
                            .Expect(e =>
                                e.Sections.Exact("AlterColumn: *")
                                    .Warnings.Count("ForeignKeyColumnTypeMismatch*", 1)
                                    .Warnings.Single(
                                        "ForeignKeyColumnTypeMismatch(orders): FK_orders_customer"
                                    )
                            )
            ),
            .. RespelledForeignKeyRows(),
            .. SerialAlterColumnRows(),
            .. SerialNewColumnRows(),
            Row(
                    "plan-type-mismatch-equivalent-notation-uses-dialect-normalization",
                    "型の食い違い: 綴りだけ違う同じ型は方言の正規化を通して一致とみなす",
                    DialectNames.SqlServer,
                    C.FkRebuild
                )
                .Live(s => ExpectationScenarios.CustomerOrders(s))
                // 両端の型は SQL Server の numeric(18,0) と numeric(18)（綴りだけ違う同じ型）
                .Items(_ =>
                    [
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AlterColumn,
                            TableName = "orders",
                            ColumnName = "customer_id",
                            Column = S.Nullable("customer_id", "numeric(18,0)"),
                            IsSelected = true,
                        },
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AlterColumn,
                            TableName = "customer",
                            ColumnName = "id",
                            Column = S.Nullable("id", "numeric(18)"),
                            IsSelected = true,
                        },
                    ]
                )
                // 正規化を通さない能力では食い違いとして警告する（対照）
                .Expect(e =>
                    e.For(
                            DialectNames.SqlServer,
                            x =>
                                x.Warnings.Empty()
                                    .Sections.Contains("DropForeignKey: *", "AddForeignKey: *")
                        )
                        .For(C.FkRebuild, x => x.Warnings.Count("ForeignKeyColumnTypeMismatch*", 1))
                ),
            Row(
                    "plan-type-mismatch-string-length-one-side-rebuilds-where-allowed",
                    "型の食い違い: 文字列型の長さの違いを許す方言では、片側の長さだけの変更でも外し直す",
                    DialectNames.MySql,
                    C.MySqlLike
                )
                .Live(s =>
                {
                    ExpectationScenarios.CustomerOrders(s);
                    s.Col("customer", "id").DataType = "varchar(50)";
                    s.Col("orders", "customer_id").DataType = "varchar(50)";
                })
                .Items(_ =>
                    [
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AlterColumn,
                            TableName = "orders",
                            ColumnName = "customer_id",
                            Column = S.Nullable("customer_id", "varchar(100)"),
                            IsSelected = true,
                        },
                    ]
                )
                // 長さの違いを許さない方言では従来どおり食い違いとして警告する（対照）
                .Expect(e =>
                    e.For(
                            DialectNames.MySql,
                            x =>
                                x.Warnings.Empty()
                                    .Sections.Exact(
                                        "DropForeignKey: *",
                                        "AlterColumn: *",
                                        "AddForeignKey: *"
                                    )
                        )
                        .For(C.MySqlLike, x => x.Warnings.Count("ForeignKeyColumnTypeMismatch*", 1))
                ),
            .. StringLengthOnlyForeignKeyShapes.Select(shape =>
                (ScenarioRow<SyncPlanExpectationInput>)
                    Row(
                            $"plan-type-mismatch-pk-change-string-length-only-fk-{shape.Shape}",
                            "型の食い違い: 長さだけ違う外部キーの付け直しは SQL Server 以外の方言で許す（Oracle は単位語の違いも許す）",
                            shape.Dialect
                        )
                        .Live(s =>
                        {
                            ExpectationScenarios.CustomerOrders(s);
                            s.Col("customer", "id").DataType = shape.KeyType;
                            s.Col("orders", "customer_id").DataType = shape.KeyType;
                            s["customer"].Columns.Add(S.NotNull("code", "INT"));
                            // 主キーを外しても外部キーの参照先が候補キーのまま残るよう、id に一意制約を置く
                            s.Unique("customer", "UQ_customer_id", "id");
                        })
                        .Items(w =>
                        {
                            var target = w.Live["customer"].Clone(preserveId: true);
                            target.Columns[0].IsPrimaryKey = false;
                            target.Columns.Single(c => c.Name == "code").IsPrimaryKey = true;
                            return
                            [
                                I.AlterPk("customer", target),
                                new SchemaDiffItem
                                {
                                    Kind = SchemaDiffKind.AlterColumn,
                                    TableName = "orders",
                                    ColumnName = "customer_id",
                                    Column = S.Nullable("customer_id", shape.NewChildType),
                                    IsSelected = true,
                                },
                            ];
                        })
                        .Expect(e =>
                            StringLengthOnlyForeignKeyExpectation(e, shape.Dialect, shape.Rebuilds)
                        )
            ),
            .. new[] { false, true }.Select(childChangedToo =>
                (ScenarioRow<SyncPlanExpectationInput>)
                    Row(
                            $"plan-type-mismatch-selected-fk-alter-{(childChangedToo ? "child-changed-too-is-kept" : "child-kept-is-named")}",
                            "型の食い違い: 選んだ外部キーの作り直しは、親の列だけを違う型へ変えても計画に残り、DB が断ると分かっている方言（SQL Server・MySQL）で断られると名指しする",
                            AllDialects
                        )
                        // 別の表の外部キー FK_invoice_customer（子の列も同じ型へ変えるので同期後に型が揃う）。列の変更で
                        // 外部キーを外し直す方言（SQL Server・MySQL）では暗黙に外して付け直す（食い違う外部キーがあっても、それだけを
                        // 外さず、この外部キーは外して付け直す）。食い違わせる行は整数と小数（整数の幅の違いは、宣言で許す方言では
                        // 食い違いでない）、子の列も変える行は整数の幅（列の変更で外し直さない方言は外部キーを張ったまま両端を
                        // 1 列ずつ変えるので、途中の両端も並べられる型にする）
                        .Live(CustomerOrdersAndInvoice)
                        .TargetWith(w =>
                        {
                            var newType = childChangedToo ? "BIGINT" : "DECIMAL(12,2)";
                            w.Target.Entities.AddRange(
                                w.Live.Entities.Select(e => e.Clone(preserveId: true))
                            );
                            w.Target["customer"].Columns[0].DataType = newType;
                            w.Target["invoice"].Columns[1].DataType = newType;

                            if (childChangedToo)
                            {
                                w.Target.Col("orders", "customer_id").DataType = newType;
                            }

                            var rel = w.Live.Relationships[0];
                            w.Target.Relationships.Add(
                                new Relationship
                                {
                                    SourceEntityId = rel.SourceEntityId,
                                    TargetEntityId = rel.TargetEntityId,
                                    ColumnPairs = [.. rel.ColumnPairs.Select(p => p.Clone())],
                                    ConstraintName = rel.ConstraintName,
                                    OnDelete = ForeignKeyReferentialAction.Cascade,
                                }
                            );
                            w.Target.Relationships.Add(w.Live.Relationships[1]);
                        })
                        .Select(SelectAll)
                        .Expect(e => SelectedForeignKeyAlterMismatchExpectation(e, childChangedToo))
                        .Tagged(RefusedSelectionTag)
            ),
            Row(
                    "plan-type-mismatch-selected-fk-add",
                    "型の食い違い: 選んだ外部キーの追加は、同期後の両端の型を DB が断ると分かっている方言（SQL Server・MySQL）で断られると名指しする",
                    AllDialects
                )
                .Live(s =>
                {
                    s.Tbl("customer", ("id", "INT", true));
                    s.Tbl("orders", ("id", "INT", true), ("customer_id", "INT", false));
                })
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    w.Target["customer"].Columns[0].DataType = "DECIMAL(12,2)";
                    w.Target.Fk("customer", "orders", "FK_orders_customer", ("id", "customer_id"));
                })
                .Select(SelectAll)
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (C.Get(dialect).ColumnReorder == ColumnReorderMode.Rebuild)
                                {
                                    // テーブル再構築の方言（SQLite）は追加をそのまま再構築へ畳む
                                    x.Refused.Empty().Rebuilds.Contains("*");
                                    return;
                                }

                                x.Refused.Exact(
                                        dialect is DialectNames.SqlServer or DialectNames.MySql
                                            ?
                                            [
                                                "AddForeignKey orders*: TypesRefused FK_orders_customer (*",
                                            ]
                                            : []
                                    )
                                    .Excluded.Empty()
                                    // SQL Server は、親の主キーの列の型を変えるために主キーを外して付け直す
                                    .Sections.Exact(
                                        dialect == DialectNames.SqlServer
                                            ?
                                            [
                                                "AlterPrimaryKey/Drop: *",
                                                "AlterColumn: *",
                                                "AlterPrimaryKey/Add: *",
                                                "AddForeignKey: *",
                                            ]
                                            : ["AlterColumn: *", "AddForeignKey: *"]
                                    );
                            }
                        );
                    }
                })
                .Tagged(RefusedSelectionTag),
            Row(
                    "plan-type-mismatch-live-types-only-fk-alter-is-kept",
                    "型の食い違い: 構成列の型を変えない外部キーの作り直しは、live の型が食い違って見えても外さない",
                    DialectNames.PostgreSql
                )
                // PostgreSQL は int の列から bigint の列への外部キーを作れる（参照アクションだけを変える正当な作り直し）
                .Live(s =>
                {
                    ExpectationScenarios.CustomerOrders(s);
                    s.Col("customer", "id").DataType = "BIGINT";
                })
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    var rel = w.Live.Relationships[0];
                    w.Target.Relationships.Add(
                        new Relationship
                        {
                            SourceEntityId = rel.SourceEntityId,
                            TargetEntityId = rel.TargetEntityId,
                            ColumnPairs = [.. rel.ColumnPairs.Select(p => p.Clone())],
                            ConstraintName = rel.ConstraintName,
                            OnDelete = ForeignKeyReferentialAction.Cascade,
                        }
                    );
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Warnings.Empty().Sections.Exact("DropForeignKey: *", "AddForeignKey: *")
                ),
            Row(
                    "plan-type-mismatch-both-sides-same-type-rebuilds-without-warning",
                    "型の食い違い: 両端を同じ型へ変えれば外し直して警告しない",
                    DialectNames.MySql
                )
                .Live(s => ExpectationScenarios.CustomerOrders(s))
                // 大文字小文字の違いは同じ型
                .Items(_ =>
                    [
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AlterColumn,
                            TableName = "orders",
                            ColumnName = "customer_id",
                            Column = S.Nullable("customer_id", "bigint"),
                            IsSelected = true,
                        },
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AlterColumn,
                            TableName = "customer",
                            ColumnName = "id",
                            Column = S.Nullable("id", "BIGINT"),
                            IsSelected = true,
                        },
                    ]
                )
                .Expect(e =>
                    e.Sections.Exact("DropForeignKey: *", "AlterColumn: *", "AddForeignKey: *")
                        .Warnings.Empty()
                ),
            Row(
                    "plan-type-mismatch-both-sides-kind-change-rebuilds-and-warns-where-declared",
                    "型の食い違い: 両端を同じ別の種類へ変える外部キーは、どの逐次 DDL の方言でも外して付け直し、列が空でないと型の種類を変えられない方言だけ警告する",
                    AllDialects
                )
                // 外部キーを張ったまま片側だけ変えた途中の状態（int と varchar）は、どの方言でも並べられない
                .Live(s => ExpectationScenarios.CustomerOrders(s))
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    w.Target.Col("customer", "id").DataType = "VARCHAR(10)";
                    w.Target.Col("orders", "customer_id").DataType = "VARCHAR(10)";
                    w.Target.Relationships.Add(w.Live.Relationships[0]);
                })
                .Select(SelectAll)
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        var capabilities = C.Get(dialect);
                        e.For(
                            dialect,
                            x =>
                            {
                                x.Warnings.Absent("ForeignKeyColumnTypeMismatch*");

                                if (capabilities.ColumnReorder == ColumnReorderMode.Rebuild)
                                {
                                    x.Warnings.Absent("ConstraintRebuildAroundEmptyColumnChange*")
                                        .Rebuilds.Contains("*");
                                    return;
                                }

                                // SQL Server は主キーの列の変更で主キーも外して付け直す（Contains で外部キーの文だけを見る）
                                x.Sections.Contains(
                                    "DropForeignKey: DropForeignKey orders fk=FK_orders_customer",
                                    "AddForeignKey: AddForeignKey orders.customer_id fk=FK_orders_customer"
                                );

                                if (capabilities.TypeKindChangeRequiresEmptyColumn)
                                {
                                    x.Warnings.Single(
                                        "ConstraintRebuildAroundEmptyColumnChange(orders): FK_orders_customer (*"
                                    );
                                }
                                else
                                {
                                    x.Warnings.Absent("ConstraintRebuildAroundEmptyColumnChange*");
                                }
                            }
                        );
                    }
                }),
            // 途中の状態の片側だけが並べられない形：子 char(10) → varchar(10)・親 varchar(10) → varchar(20)。同期後の両端
            // （varchar(10) と varchar(20)）と、先に子を変えた途中の状態（varchar(10) と varchar(10)）は並べられるが、先に親を変えた
            // 途中の状態（char(10) と varchar(20)）は並べられない。列の変更の順はどちらもありうるので、外して付け直す
            Row(
                    "plan-type-mismatch-one-intermediate-state-incompatible-rebuilds-fk",
                    "型の食い違い: 両端の型を変える外部キーは、片側だけ変えた途中の状態のどちらか一方でも並べられなければ外して付け直す",
                    DialectNames.PostgreSql
                )
                .Live(s =>
                {
                    s.Tbl("customer", ("id", "varchar(10)", true));
                    s.Tbl("orders", ("id", "INT", true), ("customer_id", "char(10)", false));
                    s.Fk("customer", "orders", "FK_orders_customer", ("id", "customer_id"));
                })
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    w.Target.Col("customer", "id").DataType = "varchar(20)";
                    w.Target.Col("orders", "customer_id").DataType = "varchar(10)";
                    w.Target.Relationships.Add(w.Live.Relationships[0]);
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "DropForeignKey: DropForeignKey orders fk=FK_orders_customer",
                            "AlterColumn: *",
                            "AddForeignKey: AddForeignKey orders.customer_id fk=FK_orders_customer"
                        )
                        .Warnings.Empty()
                ),
            // 同じ列 orders.customer_id に外部キーが 2 本あり、FK_b（親 other.id は INT のまま）だけが同期後に食い違う。
            // 付け直せない FK_b だけを外さずに名指しし、食い違わない FK_a は外して付け直す。FK_b に阻まれて必ず断られる
            // orders.customer_id の変更は、暗黙コミットの能力では計画の先頭へ移す（何も外れる前に失敗する）
            Row(
                    "plan-type-mismatch-same-column-mismatched-sibling-rebuilds-only-the-matching-fk",
                    "型の食い違い: 同じ列の外部キーの片方だけが食い違うなら、食い違う外部キーだけを外さず、もう片方は外して付け直す",
                    C.MySqlLike,
                    C.NonTransactionalOrdered
                )
                .Live(s => ExpectationScenarios.TwoForeignKeysOnSameColumn(s, true))
                .Items(_ =>
                    [AlterToBigint("orders", "customer_id"), AlterToBigint("customer", "id")]
                )
                .Expect(e =>
                    e.Warnings.Count("ForeignKeyColumnTypeMismatch*", 1)
                        .Warnings.Single("ForeignKeyColumnTypeMismatch(*): FK_b")
                        .Items.Absent("* fk=FK_b *")
                        // トランザクションの能力は並びを変えない（失敗すれば外したものごと戻る）
                        .For(
                            C.MySqlLike,
                            x =>
                                x.Sections.Exact(
                                    "DropForeignKey: DropForeignKey orders fk=FK_a",
                                    "AlterColumn: #0 AlterColumn orders.customer_id; #1 AlterColumn customer.id",
                                    "AddForeignKey: AddForeignKey orders.customer_id fk=FK_a"
                                )
                        )
                        // 暗黙コミットの能力は、FK_b に阻まれる列の変更を FK_a を外すより前（計画の先頭）へ移す
                        .For(
                            C.NonTransactionalOrdered,
                            x =>
                                x.Sections.Exact(
                                    "AlterColumn: #0 AlterColumn orders.customer_id",
                                    "DropForeignKey: DropForeignKey orders fk=FK_a",
                                    "AlterColumn: #1 AlterColumn customer.id",
                                    "AddForeignKey: AddForeignKey orders.customer_id fk=FK_a"
                                )
                        )
                ),
            // 上の形に、食い違わない別の表の外部キー FK_c（items.customer_ref → customer.id）を足す。付け直せない FK_b だけを
            // 外さず、FK_a と FK_c は外して付け直す（全体の抑止は無い）
            Row(
                    "plan-type-mismatch-mismatched-fk-stays-and-other-fks-are-rebuilt",
                    "型の食い違い: 食い違う外部キーがあっても、それだけを外さず、ほかの外部キーは外して付け直す",
                    C.MySqlLike,
                    C.NonTransactionalOrdered
                )
                .Live(s =>
                {
                    ExpectationScenarios.TwoForeignKeysOnSameColumn(s, true);
                    s.Tbl("items", ("id", "INT", true), ("customer_ref", "INT", false));
                    s.Fk("customer", "items", "FK_c", ("id", "customer_ref"));
                })
                .Items(_ =>
                    [
                        AlterToBigint("orders", "customer_id"),
                        AlterToBigint("customer", "id"),
                        AlterToBigint("items", "customer_ref"),
                    ]
                )
                .Expect(e =>
                    e.Warnings.Count("ForeignKeyColumnTypeMismatch*", 1)
                        .Warnings.Single("ForeignKeyColumnTypeMismatch(*): FK_b")
                        .Items.Absent("* fk=FK_b *")
                        .For(
                            C.MySqlLike,
                            x =>
                                x.Sections.Exact(
                                    "DropForeignKey: DropForeignKey orders fk=FK_a; DropForeignKey items fk=FK_c",
                                    "AlterColumn: #0 AlterColumn orders.customer_id; #1 AlterColumn customer.id; #2 AlterColumn items.customer_ref",
                                    "AddForeignKey: AddForeignKey orders.customer_id fk=FK_a; AddForeignKey items.customer_ref fk=FK_c"
                                )
                        )
                        // 暗黙コミットの能力は、FK_b に阻まれる列の変更を計画の先頭へ移す
                        .For(
                            C.NonTransactionalOrdered,
                            x =>
                                x.Sections.Exact(
                                    "AlterColumn: #0 AlterColumn orders.customer_id",
                                    "DropForeignKey: DropForeignKey orders fk=FK_a; DropForeignKey items fk=FK_c",
                                    "AlterColumn: #1 AlterColumn customer.id; #2 AlterColumn items.customer_ref",
                                    "AddForeignKey: AddForeignKey orders.customer_id fk=FK_a; AddForeignKey items.customer_ref fk=FK_c"
                                )
                        )
                ),
            // 複合外部キーの 1 組が DB の受け入れている型の違い（子 INT → 親 DECIMAL(12,2)）を持ち、別の組の両端を同じ型へ変える。
            // 型の決まらない組は数えない（DB が今受け入れている）ので、外し直して警告しない（P5-2 の試運転の 2 回目の V1。
            // 外部キー単位で数えると偽の型の食い違いになり、外し直さずに列の変更・主キーの解除で失敗した）。
            // 列の変更で外し直す方言の形（MySQL に近い宣言＝実 DB はこの外部キーを作れないので網だけ）
            Row(
                    "plan-type-mismatch-composite-undecided-pair-is-not-counted-alter-column",
                    "型の食い違い: 複合外部キーの型の決まらない組の違いは数えず、ほかの組の両端を同じ型へ変えれば外し直す",
                    C.MySqlLike
                )
                .Live(CompositeForeignKeyWithAcceptedMismatch)
                .Items(_ =>
                    [
                        new SchemaDiffItem
                        {
                            Kind = SchemaDiffKind.AlterColumn,
                            TableName = "parent",
                            ColumnName = "id",
                            Column = S.Pk("id", "BIGINT"),
                            IsSelected = true,
                        },
                        AlterToBigint("child", "parent_id"),
                    ]
                )
                .Expect(e =>
                    e.Warnings.Absent("ForeignKeyColumnTypeMismatch*")
                        .Sections.Exact(
                            "DropForeignKey: *",
                            "AlterColumn: #0 AlterColumn parent.id; #1 AlterColumn child.parent_id",
                            "AddForeignKey: *"
                        )
                ),
            // 同じ形で親の主キーを並べ替える（主キーの変更で付け直す経路・PostgreSQL と Oracle は子 INT → 親の小数の外部キーを作れる）
            Row(
                    "plan-type-mismatch-composite-undecided-pair-is-not-counted-pk-change",
                    "型の食い違い: 主キーの変更で付け直す複合外部キーも、型の決まらない組の違いを数えずに外し直す",
                    DialectNames.PostgreSql,
                    DialectNames.Oracle
                )
                .Live(CompositeForeignKeyWithAcceptedMismatch)
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    w.Target.Col("parent", "id").DataType = "BIGINT";
                    w.Target.Col("child", "parent_id").DataType = "BIGINT";
                    w.Target.PrimaryKeyOrder("parent", "code", "id");
                    w.Target.Relationships.AddRange(w.Live.Relationships);
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Warnings.Absent("ForeignKeyColumnTypeMismatch*")
                        .Sections.Contains("DropForeignKey: *", "AddForeignKey: *")
                ),
            .. new[] { false, true }.Select(sibling =>
                (ScenarioRow<SyncPlanExpectationInput>)
                    Row(
                            $"plan-type-mismatch-pk-change-rebuilt-fk-warns-without-rebuild-{(sibling ? "with-sibling" : "alone")}",
                            "型の食い違い: 主キーの変更で付け直す外部キーも、型が食い違うなら外さずに警告する（暗黙コミットの方言は主キーの解除を先頭へ）",
                            DialectNames.SqlServer,
                            DialectNames.PostgreSql,
                            DialectNames.MySql,
                            DialectNames.Oracle
                        )
                        .Live(s =>
                        {
                            if (sibling)
                            {
                                CustomerOrdersAndInvoice(s);
                            }
                            else
                            {
                                ExpectationScenarios.CustomerOrders(s);
                            }

                            s["customer"].Columns.Add(S.NotNull("code", "INT"));
                        })
                        // 主キーを code へ付け替え、id に一意制約を足して候補キーを保つ（兄弟の外部キーは付け直せる）。
                        // orders の子の列だけ型を変える
                        .TargetWith(w =>
                        {
                            w.Target.Entities.AddRange(
                                w.Live.Entities.Select(e => e.Clone(preserveId: true))
                            );
                            w.Target.Col("customer", "id").IsPrimaryKey = false;
                            w.Target.Col("customer", "code").IsPrimaryKey = true;
                            w.Target.Unique("customer", "UQ_customer_id", "id");
                            w.Target.Col("orders", "customer_id").DataType = "VARCHAR(10)";
                            w.Target.Relationships.AddRange(w.Live.Relationships);
                        })
                        .Select(SelectAll)
                        .Expect(e => MismatchedRebuiltForeignKeyExpectation(e, sibling))
            ),
            // 外部キーの親の表だけを変え、新しい親の列の型だけを変える（子の列の型の変更は選ばない）。同期後の組が並べられないので、計画は
            // 作り直しを外して名指しする。警告はその項目の新しい組（新しい親）を名指しするので、静的な規則 W1 も外した項目の組で判定する
            // （DB にある同じ名前の外部キーの組＝古い親では、型を変える列が無く偽の警告に見える）
            Row(
                    "plan-type-mismatch-parent-retargeted-alter-is-named",
                    "型の食い違い: 親の表だけを変える外部キーの作り直しで、新しい親の列だけ型を変えると、作り直しが断られると名指しする",
                    DialectNames.SqlServer,
                    DialectNames.MySql
                )
                .Live(s =>
                {
                    s.Tbl("p_old", ("id", "int", true));
                    s.Tbl("p_new", ("id", "int", true));
                    s.Tbl("c", ("id", "int", true), ("pid", "int", false));
                    s.Fk("p_old", "c", "fk_x", ("id", "pid"));
                })
                .Target(s =>
                {
                    s.Tbl("p_old", ("id", "int", true));
                    s.Tbl("p_new", ("id", "bigint", true));
                    s.Tbl("c", ("id", "int", true), ("pid", "int", false));
                    s.Fk("p_new", "c", "fk_x", ("id", "pid"));
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Excluded.Empty()
                        .Refused.Exact(
                            "AlterForeignKey c*: TypesRefused fk_x (c.pid * > p_new.id *)"
                        )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("failed: *");
                        e.After.Single("fk c fk_x *");
                    })
                )
                .Tagged(
                    RefusedSelectionTag
                        .Except(
                            DialectNames.PostgreSql,
                            "整数の幅の違う組を DB が受けるので断られない（断る組は plan-fk-addition-retargeted-* の行が 5 方言で受ける）"
                        )
                        .Except(
                            DialectNames.Oracle,
                            "整数の幅の違う組を DB が受けるので断られない（断る組は plan-fk-addition-retargeted-* の行が 5 方言で受ける）"
                        )
                        .Except(
                            DialectNames.Sqlite,
                            "整数の幅の違う組を DB が受けるので断られない（断る組は plan-fk-addition-retargeted-* の行が 5 方言で受ける）"
                        )
                ),
            // 両端の型を必ず断られる外部キーの作り直しと、その古い外部キーと同じ定義の外部キーの追加。DDL が暗黙コミットされ、同じ定義の外部キーを
            // 2 本持てない方言（Oracle の ORA-02275）では、断られる作り直しの古い外部キーを残すので、追加も断られると名指しする
            Row(
                    "plan-type-mismatch-refused-alter-keeps-live-fk-with-same-definition-as-added-fk",
                    "型の食い違い: 断られる作り直しの古い外部キーと同じ定義の外部キーの追加も、同じ定義を 2 本持てない方言では断られると名指しする",
                    DialectNames.Oracle
                )
                .Live(s =>
                {
                    s.Tbl("p_old", ("id", "NUMBER(10)", true));
                    s.Tbl("p_new", ("id", "NUMBER(10)", true));
                    s.Tbl("c", ("id", "NUMBER(10)", true), ("pid", "NUMBER(10)", false));
                    s.Fk("p_old", "c", "fk_x", ("id", "pid"));
                })
                .Target(s =>
                {
                    s.Tbl("p_old", ("id", "NUMBER(10)", true));
                    s.Tbl("p_new", ("id", "VARCHAR2(10)", true));
                    s.Tbl("c", ("id", "NUMBER(10)", true), ("pid", "NUMBER(10)", false));
                    s.Fk("p_new", "c", "fk_x", ("id", "pid"));
                    s.Fk("p_old", "c", "fk_y", ("id", "pid"));
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Excluded.Empty()
                        .Refused.Unordered(
                            "AlterForeignKey c*: TypesRefused fk_x (c.pid * > p_new.id *)",
                            "AddForeignKey c*: SameForeignKeyExists fk_y (c.fk_x)"
                        )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("failed: *");
                        e.After.Count("fk *", 1);
                        e.After.Single("fk c fk_x *");
                    })
                )
                .Tagged(
                    RefusedSelectionTag
                        .Except(
                            DialectNames.SqlServer,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                        .Except(
                            DialectNames.PostgreSql,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                        .Except(
                            DialectNames.MySql,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                        .Except(
                            DialectNames.Sqlite,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                ),
            // 上と同じ形で、足す外部キーが SET NULL・子の列が NOT NULL。SET NULL を作れる方言（Oracle）は断られる理由に数えず、警告だけを出す
            Row(
                    "plan-type-mismatch-refused-add-with-same-definition-for-set-null",
                    "型の食い違い: 断られる作り直しの古い外部キーと同じ定義の、SET NULL の外部キーの追加は、同じ定義の外部キーがあることだけを断られる理由に挙げる",
                    DialectNames.Oracle
                )
                .Live(s =>
                {
                    s.Table("p_old", S.Pk("id", "NUMBER(10)"));
                    s.Table("p_new", S.Pk("id", "NUMBER(10)"));
                    s.Table("c", S.Pk("id", "NUMBER(10)"), S.NotNull("pid", "NUMBER(10)"));
                    s.Fk("p_old", "c", "fk_x", ("id", "pid"));
                })
                .Target(s =>
                {
                    s.Table("p_old", S.Pk("id", "NUMBER(10)"));
                    s.Table("p_new", S.Pk("id", "VARCHAR2(10)"));
                    s.Table("c", S.Pk("id", "NUMBER(10)"), S.NotNull("pid", "NUMBER(10)"));
                    s.Fk("p_new", "c", "fk_x", ("id", "pid"));
                    s.Fk("p_old", "c", "fk_y", ("id", "pid")).OnDelete =
                        ForeignKeyReferentialAction.SetNull;
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Excluded.Empty()
                        .Refused.Unordered(
                            "AlterForeignKey c*: TypesRefused fk_x (c.pid * > p_new.id *)",
                            "AddForeignKey c*: SameForeignKeyExists fk_y (c.fk_x)"
                        )
                        .Warnings.Single("SetNullOnNotNullColumn(c): fk_y (pid)")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("failed: *");
                        e.After.Count("fk *", 1);
                        e.After.Single("fk c fk_x *");
                    })
                )
                .Tagged(
                    RefusedSelectionTag
                        .Except(
                            DialectNames.SqlServer,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                        .Except(
                            DialectNames.PostgreSql,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                        .Except(
                            DialectNames.MySql,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                        .Except(
                            DialectNames.Sqlite,
                            "DDL を文ごとに確定し、同じ定義の外部キーを 2 本持てないのは Oracle だけ（ほかの方言は fk-addition・kept-old-side の行が受ける）"
                        )
                ),
            // 両端の変更の組：DB は宣言では並べられない型の組（子 bigint・親 int）の外部キーを持つ（DB が受け入れている）。両端をそれぞれ
            // 相手の今の型へ寄せると（子 → int・親 → bigint）、どちらの変更も単独では今の相手の端と並べられるが、同期後の両端は並べられない
            // ので外部キーは外し直さずに残る。列の変更で外部キーを外し直さない暗黙コミットの能力では、先の変更が通った後に後の変更が断られる
            // ので、2 つの列の変更を計画の順のまま先頭へ移す（一意制約の削除より前）。実方言の Oracle では、この形に当たる組（NUMBER どうし・
            // 文字列の単位語の違い）を DB がどれも受け入れ、静的な規則 M1 が「断られない文の前寄せ」と数えるので、合成の能力で流す
            Row(
                    "plan-move-first-pair-changes-of-both-ends-oracle-like",
                    "前寄せ: 残す外部キーの両端を互いに並べられない型へ寄せる 2 つの列の変更は、計画の順のまま先頭へ移す（列の変更で外部キーを外し直さない暗黙コミットの能力）",
                    C.NeutralNonTransactional
                )
                .Live(s =>
                {
                    s.Tbl("p", ("id", "int", true));
                    s.Tbl("c", ("id", "int", true), ("p_id", "bigint", false));
                    s.Tbl("x", ("id", "int", true), ("v", "int", false));
                    s.Unique("x", "uq_x", "v");
                    s.Fk("p", "c", "FK_c_p", ("id", "p_id"));
                })
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    w.Target.Col("p", "id").DataType = "bigint";
                    w.Target.Col("c", "p_id").DataType = "int";
                    w.Target["x"].UniqueConstraints.Clear();
                    w.Target.Relationships.Add(w.Live.Relationships[0]);
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "AlterColumn: AlterColumn p.id; AlterColumn c.p_id",
                            "DropUniqueConstraint: *"
                        )
                        .Warnings.Single("ForeignKeyColumnTypeMismatch(c): FK_c_p")
                ),
            // 4PE2：前寄せの型の判定は、宣言（IncompatibleForeignKeyTypeVerdict）を子の型・親の型の向きで読む。合成の能力は子が decimal で親が
            // bigint の組だけを断るので、子の列の変更（decimal へ）は先頭へ移し、親の列の変更（decimal へ）は移さず、両端の変更の組は組の新しい
            // 型どうしで断られるときだけ移す。一意制約の削除（種類の順で列の変更より前）が前寄せの有無を見せる
            .. DirectedForeignKeyTypeRows(),
            // SET NULL でない残す外部キーの子の列の NOT NULL 化は前寄せしない：外部キー（NO ACTION）は親の列の型の変更で同期後に
            // 食い違うので外し直さずに残る。計画の順で先の子の列の NOT NULL 化は SET NULL の外部キーに阻まれないので移さず、親の列の型の
            // 変更（外部キーに阻まれて必ず断られる）を先頭へ移す
            Row(
                    "plan-move-first-not-null-on-child-of-retained-non-set-null-fk-stays-mysql",
                    "前寄せ: 残す外部キーが SET NULL でなければ、子の列の NOT NULL 化は先頭へ移さず、外部キーに阻まれる型の変更を移す（MySQL）",
                    DialectNames.MySql
                )
                .Live(s =>
                {
                    s.Tbl("c", ("id", "int", true), ("p_id", "int", false));
                    s.Tbl("p", ("id", "int", true));
                    s.Fk("p", "c", "FK_c_p", ("id", "p_id"));
                })
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    w.Target.Col("c", "p_id").IsNullable = false;
                    w.Target.Col("p", "id").DataType = "varchar(10)";
                    w.Target.Relationships.Add(w.Live.Relationships[0]);
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "AlterColumn: AlterColumn p.id",
                            "AlterColumn: AlterColumn c.p_id"
                        )
                        .Warnings.Contains("ForeignKeyColumnTypeMismatch(c): FK_c_p")
                ),
        ];

    /// <summary>差分の項目をすべて選ぶ</summary>
    private static void SelectAll(IReadOnlyList<SchemaDiffItem> items)
    {
        foreach (var item in items)
        {
            item.IsSelected = true;
        }
    }

    /// <summary>列の型を BIGINT（NULL 許容）へ変える列の変更の項目</summary>
    private static SchemaDiffItem AlterToBigint(string table, string column) =>
        new()
        {
            Kind = SchemaDiffKind.AlterColumn,
            TableName = table,
            ColumnName = column,
            Column = S.Nullable(column, "BIGINT"),
            IsSelected = true,
        };

    /// <summary>
    /// customer(id) ← orders(customer_id) に、customer を参照する別の表 invoice(id, customer_id) と外部キー FK_invoice_customer を足す
    /// </summary>
    /// <summary>
    /// 複合外部キー parent(id, code) ← child(parent_id, order_no)。組 (code, order_no) は親 DECIMAL(12,2)・子 INT の型の違い
    /// （PostgreSQL・Oracle が受け入れる）
    /// </summary>
    private static void CompositeForeignKeyWithAcceptedMismatch(ExpectationSchema s)
    {
        s.Tbl("parent", ("id", "INT", true), ("code", "DECIMAL(12,2)", true));
        s.Tbl(
            "child",
            ("id", "INT", true),
            ("parent_id", "INT", false),
            ("order_no", "INT", false)
        );
        s.Fk("parent", "child", "FK_child_parent", ("id", "parent_id"), ("code", "order_no"));
    }

    private static void CustomerOrdersAndInvoice(ExpectationSchema s)
    {
        ExpectationScenarios.CustomerOrders(s);
        s.Tbl("invoice", ("id", "INT", true), ("customer_id", "INT", false));
        s.Fk("customer", "invoice", "FK_invoice_customer", ("id", "customer_id"));
    }

    /// <summary>長さだけ違う外部キーの付け直しの期待（方言の能力の宣言で分ける）</summary>
    private static void StringLengthOnlyForeignKeyExpectation(
        ExpectationBuilder e,
        string dialect,
        bool rebuilds
    )
    {
        if (rebuilds && C.Get(dialect).ColumnReorder == ColumnReorderMode.Rebuild)
        {
            // テーブル再構築の方言（SQLite）は、外部キーを子表の作り直しで外して付け直す
            e.Warnings.Empty().Rebuilds.Contains("*");
        }
        else if (rebuilds && C.Get(dialect).TransactionalDdl)
        {
            e.Warnings.Empty().Sections.Contains("DropForeignKey: *", "AddForeignKey: *");
        }
        else if (rebuilds)
        {
            // 暗黙コミットの方言は、主キーを live のキーで一意と証明できない列（code）へ移す付与が行で断られうるので、その前で外す
            // 外部キーと主キーを名指しする（長さだけの違いは食い違いとしない）
            e.Warnings.Exact(
                    "ConstraintRebuildAroundRowDependentChange(orders): FK_orders_customer (PRIMARY KEY customer (code))",
                    "ConstraintRebuildAroundRowDependentChange(customer): PRIMARY KEY (PRIMARY KEY customer (code))"
                )
                .Sections.Contains("DropForeignKey: *", "AddForeignKey: *");
        }
        else
        {
            e.Sections.Absent("DropForeignKey: *")
                .Warnings.Count("ForeignKeyColumnTypeMismatch*", 1);
        }
    }

    /// <summary>
    /// 前寄せの型の判定が、DB が必ず断る型の組の宣言を子の型・親の型の向きで読む行（合成の能力 <see cref="C.NeutralNonTransactionalDirectedForeignKeyTypes"/>）。
    /// 外部キー FK_c_p（c.p_id → p.id）は同期後に両端が食い違うので外し直さずに残り、x の一意制約の削除（種類の順で列の変更より前）の前へ
    /// 移るかで前寄せを見る
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DirectedForeignKeyTypeRows()
    {
        // (行の Id の後ろ, DB の親の型, DB の子の型, 目標の親の型, 目標の子の型, 前寄せの後のセクション)
        (
            string Suffix,
            string Parent,
            string Child,
            string NewParent,
            string NewChild,
            string[] Sections
        )[] shapes =
        [
            // 子を decimal にする：相手の端（親）の DB の型 bigint との組 (decimal, bigint) を断るので先頭へ
            (
                "child-change-to-refused-pair-moves-first",
                "bigint",
                "bigint",
                "bigint",
                "decimal(12,2)",
                ["AlterColumn: AlterColumn c.p_id", "DropUniqueConstraint: *"]
            ),
            // 親を decimal にする：組は (子 bigint, 親 decimal) で断らないので移さない（向きを取り違えると (decimal, bigint) で移す）
            (
                "parent-change-to-accepted-pair-stays",
                "bigint",
                "bigint",
                "decimal(12,2)",
                "bigint",
                ["DropUniqueConstraint: *", "AlterColumn: AlterColumn p.id"]
            ),
            // 両端を変える：新しい型どうしの組は (子 bigint, 親 decimal) で、並べられない（宣言 AreForeignKeyCompatibleTypes が偽）が DB は断らない
            // ので移さない（並べられないだけで数えるか、向きを取り違えると移す）
            (
                "pair-change-to-accepted-pair-stays",
                "int",
                "int",
                "decimal(12,2)",
                "bigint",
                ["DropUniqueConstraint: *", "AlterColumn: AlterColumn p.id; AlterColumn c.p_id"]
            ),
            // 両端を変える：どちらも DB の相手の端の int とは断られず、新しい型どうしの組 (decimal, bigint) を断るので両方を計画の順に先頭へ
            (
                "pair-change-to-refused-pair-moves-both",
                "int",
                "int",
                "bigint",
                "decimal(12,2)",
                ["AlterColumn: AlterColumn p.id; AlterColumn c.p_id", "DropUniqueConstraint: *"]
            ),
        ];

        foreach (var shape in shapes)
        {
            yield return Row(
                    $"plan-move-first-directed-fk-types-{shape.Suffix}",
                    "前寄せ: 外部キーの両端の型の組を DB が必ず断るかを、子の型・親の型の向きで判定する（列の変更で外部キーを外し直さない暗黙コミットの能力）",
                    C.NeutralNonTransactionalDirectedForeignKeyTypes
                )
                .Live(s =>
                {
                    s.Tbl("p", ("id", shape.Parent, true));
                    s.Tbl("c", ("id", "int", true), ("p_id", shape.Child, false));
                    s.Tbl("x", ("id", "int", true), ("v", "int", false));
                    s.Unique("x", "uq_x", "v");
                    s.Fk("p", "c", "FK_c_p", ("id", "p_id"));
                })
                .TargetWith(w =>
                {
                    w.Target.Entities.AddRange(
                        w.Live.Entities.Select(e => e.Clone(preserveId: true))
                    );
                    w.Target.Col("p", "id").DataType = shape.NewParent;
                    w.Target.Col("c", "p_id").DataType = shape.NewChild;
                    w.Target["x"].UniqueConstraints.Clear();
                    w.Target.Relationships.Add(w.Live.Relationships[0]);
                })
                .Select(SelectAll)
                .Expect(e =>
                    e.Sections.Exact(shape.Sections)
                        .Warnings.Single("ForeignKeyColumnTypeMismatch(c): FK_c_p")
                )
                .Tagged(RowTag.Ledger("m4-pe2"));
        }
    }

    /// <summary>選んだ外部キーの作り直しが同期後に両端の型の食い違いになるときの期待（方言の能力の宣言で分ける）</summary>
    private static void SelectedForeignKeyAlterMismatchExpectation(
        ExpectationBuilder e,
        bool childChangedToo
    )
    {
        foreach (var dialect in AllDialects)
        {
            var capabilities = C.Get(dialect);
            e.For(
                dialect,
                x =>
                {
                    if (capabilities.ColumnReorder == ColumnReorderMode.Rebuild)
                    {
                        // テーブル再構築の方言（SQLite）は外部キーの型を確かめず、作り直しを再構築へ畳む
                        x.Refused.Empty().Rebuilds.Contains("*");
                        return;
                    }

                    if (childChangedToo)
                    {
                        // 子の列も同じ型へ変えれば食い違わないので、作り直しを残して警告しない
                        x.Refused.Empty()
                            .Sections.Count("AddForeignKey: *", 1)
                            .Items.Contains(
                                "AddForeignKey > * fk=FK_orders_customer sel=* del=Cascade *"
                            );
                        return;
                    }

                    x.Items.Contains(
                        "AlterColumn > AlterColumn customer.id *",
                        "AddForeignKey > * fk=FK_orders_customer sel=* del=Cascade *"
                    );

                    // 両端を同じ型へ変える FK_invoice_customer は、どの方言でも外して付け直す（列の変更で外し直す方言は
                    // 列の変更のため、外し直さない方言は片側だけ変えた途中の状態＝整数と小数が宣言で並べられないため。
                    // 宣言は保守側（外し直し）＝DB が受け入れる組でも付け直す）。食い違う外部キーがほかの外部キーの外し直しを止めることは無い
                    const string dropped =
                        "DropForeignKey: DropForeignKey invoice fk=FK_invoice_customer";
                    const string changed =
                        "AlterColumn: AlterColumn customer.id; AlterColumn invoice.customer_id";
                    const string rebuilt = "AddForeignKey orders.customer_id fk=FK_orders_customer";
                    const string readded =
                        "AddForeignKey invoice.customer_id fk=FK_invoice_customer";

                    // DDL が暗黙コミットされる方言のうち、作り直しを断る MySQL は、古い外部キーを残し、同じ名前の追加を計画の先頭へ移して、
                    // 何も変えずに失敗させる（ほかの外部キーを外す文より前）。作り直しを受ける Oracle は、付け直す外部キーを作り直しより先に
                    // 付ける。トランザクションの方言は並びを変えない
                    x.Sections.Exact(
                        dialect switch
                        {
                            DialectNames.MySql =>
                            [
                                $"AddForeignKey: {rebuilt}",
                                dropped,
                                changed,
                                $"AddForeignKey: {readded}",
                            ],
                            DialectNames.Oracle =>
                            [
                                $"{dropped}; DropForeignKey orders fk=FK_orders_customer",
                                changed,
                                $"AddForeignKey: {readded}; {rebuilt}",
                            ],
                            DialectNames.SqlServer =>
                            [
                                $"{dropped}; DropForeignKey orders fk=FK_orders_customer",
                                "AlterPrimaryKey/Drop: AlterPrimaryKey customer",
                                changed,
                                "AlterPrimaryKey/Add: AlterPrimaryKey customer",
                                $"AddForeignKey: {rebuilt}; {readded}",
                            ],
                            _ => new[]
                            {
                                $"{dropped}; DropForeignKey orders fk=FK_orders_customer",
                                changed,
                                $"AddForeignKey: {rebuilt}; {readded}",
                            },
                        }
                    );
                }
            );
        }
    }

    /// <summary>主キーの変更で付け直す外部キーの両端の型が食い違うときの期待（方言の能力の宣言で分ける）</summary>
    /// <param name="e">期待</param>
    /// <param name="sibling">同じ主キーを参照する兄弟の外部キー（型を変えない）を持つか</param>
    private static void MismatchedRebuiltForeignKeyExpectation(ExpectationBuilder e, bool sibling)
    {
        foreach (
            var dialect in new[]
            {
                DialectNames.SqlServer,
                DialectNames.PostgreSql,
                DialectNames.MySql,
                DialectNames.Oracle,
            }
        )
        {
            var capabilities = C.Get(dialect);
            e.For(
                dialect,
                x =>
                {
                    // 付け直せない FK_orders_customer だけを外さない（外す文も付け直す文も無い）
                    x.Warnings.Count("ForeignKeyColumnTypeMismatch*", 1)
                        .Warnings.Single("ForeignKeyColumnTypeMismatch(*): FK_orders_customer")
                        .Items.Absent("* > DropForeignKey orders *", "* > DropForeignKey orders.*")
                        .Items.Absent("* fk=FK_orders_customer *");

                    // 兄弟の外部キー（型を変えない）は、どの方言でも主キーの変更で外して付け直す（列の変更で外部キーを
                    // 外し直す方言でも、食い違う外部キーがほかの外部キーの外し直しを止めることは無い）
                    var siblingRebuilt = sibling;

                    if (sibling)
                    {
                        x.Sections.Contains(
                            "DropForeignKey: DropForeignKey invoice fk=FK_invoice_customer",
                            "AddForeignKey: AddForeignKey invoice.customer_id fk=FK_invoice_customer"
                        );
                    }

                    if (capabilities.TransactionalDdl)
                    {
                        // 巻き戻る方言は固定順のまま（兄弟の外部キーの解除が主キーの解除より前）
                        x.Sections.Exact([
                            .. siblingRebuilt ? new[] { "DropForeignKey: *" } : [],
                            "AlterPrimaryKey/Drop: *",
                            "AlterColumn: *",
                            "AlterPrimaryKey/Add: *",
                            "AddUniqueConstraint: *",
                            .. siblingRebuilt ? new[] { "AddForeignKey: *" } : [],
                        ]);
                        return;
                    }

                    // 暗黙コミットの方言：食い違う外部キーに阻まれる主キーの解除を、兄弟の外部キーを外すより前（計画の先頭）へ移す
                    x.Sections.Exact([
                        "AlterPrimaryKey/Drop: AlterPrimaryKey customer",
                        .. siblingRebuilt ? new[] { "DropForeignKey: *" } : [],
                        "AlterColumn: *",
                        "AlterPrimaryKey/Add: *",
                        "AddUniqueConstraint: *",
                        .. siblingRebuilt ? new[] { "AddForeignKey: *" } : [],
                    ]);
                }
            );
        }
    }

    /// <summary>
    /// 片端の綴りだけが違う同じ型の列への外部キーの追加（方言, 行の形, DB の両端の型, 図の子の列の綴り）。どれも取り込むと同じ表記になる
    /// </summary>
    private static (
        string Dialect,
        string Shape,
        string Type,
        string Spelled
    )[] RespelledForeignKeyShapes =>
        [
            (DialectNames.PostgreSql, "pg-numeric-spaced", "numeric(10,2)", "numeric(10, 2)"),
            (DialectNames.PostgreSql, "pg-char-bpchar", "char(10)", "bpchar(10)"),
            (DialectNames.PostgreSql, "pg-integer-int4", "integer", "int4"),
            (DialectNames.PostgreSql, "pg-integer-serial", "integer", "serial"),
            (DialectNames.PostgreSql, "pg-bigint-bigserial", "bigint", "bigserial"),
            (DialectNames.MySql, "mysql-binary-spaced", "binary(16)", "binary (16)"),
            (DialectNames.MySql, "mysql-varchar-spaced", "varchar(10)", "varchar( 10 )"),
            (DialectNames.MySql, "mysql-int-int4", "int", "int4"),
            (DialectNames.MySql, "mysql-bigint-unsigned-serial", "bigint unsigned", "serial"),
            (DialectNames.Oracle, "oracle-number-scale-zero", "NUMBER(10)", "NUMBER(10,0)"),
            (DialectNames.Oracle, "oracle-varchar2-byte", "VARCHAR2(50)", "VARCHAR2(50 BYTE)"),
            (DialectNames.Oracle, "oracle-number-decimal", "NUMBER(10)", "DECIMAL(10)"),
            (DialectNames.SqlServer, "sqlserver-varchar-bare", "varchar(1)", "varchar"),
            (DialectNames.SqlServer, "sqlserver-varchar-spaced", "varchar(10)", "varchar (10)"),
            (DialectNames.SqlServer, "sqlserver-int-integer", "int", "integer"),
            (DialectNames.SqlServer, "sqlserver-decimal-dec", "decimal(10,2)", "dec(10,2)"),
        ];

    /// <summary>綴りだけ違う同じ型の両端へは、列を変えず警告も出さずに外部キーを張る</summary>
    private static IEnumerable<ExpectationRow> RespelledForeignKeyRows() =>
        RespelledForeignKeyShapes.Select(shape =>
            Row(
                    $"realdb-fk-add-respelled-type-{shape.Shape}",
                    "型の食い違い: 綴りだけ違う同じ型の両端は一致とみなし、外部キーを外さずに張る",
                    shape.Dialect
                )
                .Live(s =>
                {
                    s.Table("tn_p", S.Pk("id", shape.Type));
                    s.Table("tn_c", S.Pk("id", "int"), S.Nullable("p_id", shape.Type));
                })
                .TargetFromLive(s =>
                {
                    s.Col("tn_c", "p_id").DataType = shape.Spelled;
                    s.Fk("tn_p", "tn_c", "fk_tn_c", ("id", "p_id"));
                })
                .Select(SelectAll)
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Diff.Absent("AlterColumn *");
                        e.Diff.Single("AddForeignKey *");
                        e.Warnings.Empty();
                        e.Outcome.Exact("committed");
                        e.After.Single("fk tn_c fk_tn_c (p_id) -> tn_p(id) *");
                    })
                )
                .Tagged(RespelledTypeTag(shape.Dialect))
        );

    /// <summary>
    /// 文字列の列を採番の略記（serial）へ変える列の変更（方言, 行の形, DB の型, 図の綴り, 変更の後の型）
    /// </summary>
    /// <remarks>
    /// 略記は列を作る文にだけ書ける（PostgreSQL の <c>ALTER … TYPE</c> の型でなく、MySQL の <c>MODIFY</c> では NOT NULL・採番・一意の索引を
    /// 兼ねる）ので、列の変更は DB が作る整数の型で書く。NULL 許容は図のままにする。
    /// </remarks>
    private static (
        string Dialect,
        string Shape,
        string LiveType,
        string Spelled,
        string Plain
    )[] SerialAlterColumnShapes =>
        [
            (DialectNames.PostgreSql, "pg-text-serial", "text", "serial", "integer"),
            (DialectNames.PostgreSql, "pg-integer-bigserial", "integer", "bigserial", "bigint"),
            (
                DialectNames.MySql,
                "mysql-varchar-serial",
                "varchar(20)",
                "serial",
                "bigint unsigned"
            ),
        ];

    /// <summary>採番の略記への列の変更は、DB が作る整数の型で書き、流した後に差分を残さない</summary>
    private static IEnumerable<ExpectationRow> SerialAlterColumnRows() =>
        SerialAlterColumnShapes.Select(shape =>
            Row(
                    $"realdb-alter-column-to-serial-{shape.Shape}",
                    "型の綴り: 採番の略記への列の変更は、DB が作る整数の型で書く",
                    shape.Dialect
                )
                .Live(s => s.Table("tn_s", S.Pk("id", "int"), S.Nullable("c", shape.LiveType)))
                .TargetFromLive(s => s.Col("tn_s", "c").DataType = shape.Spelled)
                .Select(SelectAll)
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Diff.Single("AlterColumn *");
                        e.Script.Absent("*serial*");
                        e.Outcome.Exact("committed");
                        e.After.Single($"col tn_s.c {shape.Plain} null");
                    })
                )
                .Tagged(RespelledTypeTag(shape.Dialect))
        );

    /// <summary>採番の略記の列を作る経路（DDL・同期の表の作成・同期の列の追加）</summary>
    private static string[] SerialNewColumnPaths => ["ddl", "add-table", "add-column"];

    /// <summary>
    /// 採番の略記の列は、図の NULL 許容のとおりに作り、作った直後に差分を残さない（作る経路 3 つ × 略記 3 つ × NULL 許容の有無）
    /// </summary>
    /// <remarks>
    /// 略記は NOT NULL を兼ねるので、PostgreSQL は <c>serial NULL</c> と書いた列を断る（42601）。図の列の既定は NULL 許容なので、型に略記を
    /// 書いただけの列がこの形になる。
    /// </remarks>
    private static IEnumerable<ExpectationRow> SerialNewColumnRows() =>
        from path in SerialNewColumnPaths
        from spelling in new[]
        {
            ("smallserial", "smallint"),
            ("serial", "integer"),
            ("bigserial", "bigint"),
        }
        from nullable in new[] { true, false }
        select SerialNewColumnRow(path, spelling.Item1, spelling.Item2, nullable);

    /// <summary>採番の略記の列を 1 つ作る行</summary>
    /// <param name="path">列を作る経路（<see cref="SerialNewColumnPaths"/>）</param>
    /// <param name="spelled">図の綴り</param>
    /// <param name="plain">DB が作る型</param>
    /// <param name="nullable">図の列が NULL 許容か</param>
    private static ExpectationRow SerialNewColumnRow(
        string path,
        string spelled,
        string plain,
        bool nullable
    ) =>
        Row(
                $"realdb-new-serial-column-{path}-{spelled}-{(nullable ? "nullable" : "not-null")}",
                "型の綴り: 採番の略記の列は、図の NULL 許容のとおりに作り、差分を残さない",
                DialectNames.PostgreSql
            )
            .Live(s =>
            {
                s.Table("tn_base", S.Pk("id", "integer"));

                if (path == "ddl")
                {
                    s.Table("tn_s", S.Pk("id", "integer"), SerialColumn(spelled, nullable));
                }
                else if (path == "add-column")
                {
                    s.Table("tn_s", S.Pk("id", "integer"));
                }
            })
            .TargetFromLive(s =>
            {
                if (path == "add-table")
                {
                    s.Table("tn_s", S.Pk("id", "integer"), SerialColumn(spelled, nullable));
                }
                else if (path == "add-column")
                {
                    s["tn_s"].Columns.Add(SerialColumn(spelled, nullable));
                }
            })
            .Select(SelectAll)
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    if (path == "ddl")
                    {
                        e.Diff.Empty();
                    }
                    else
                    {
                        e.Diff.Single(path == "add-table" ? "AddTable *" : "AddColumn *");
                    }

                    e.Outcome.Exact("committed");
                    e.After.Single($"col tn_s.c {plain} {(nullable ? "null" : "notnull")}*");
                    e.AfterDiff.Empty();
                })
            )
            .Tagged(RespelledTypeTag(DialectNames.PostgreSql));

    /// <summary>採番の略記の列</summary>
    private static Column SerialColumn(string spelled, bool nullable) =>
        nullable ? S.Nullable("c", spelled) : S.NotNull("c", spelled);

    /// <summary>型の別の綴りの行の札（綴りの規則は方言ごとに違うので、行は 1 つの方言の綴りだけを流す）</summary>
    /// <param name="dialect">行が流す方言</param>
    private static RowTag RespelledTypeTag(string dialect) =>
        DialectNames
            .All.Where(other => other != dialect)
            .Aggregate(
                RowTag.Ledger("tn-type-spelling"),
                (tag, other) =>
                    tag.Except(
                        other,
                        "型の別名と綴りの規則は方言ごとに違う（行は 1 つの方言の綴りだけを流し、ほかの方言の綴りは型の表の正規化の行と閉包が流す）"
                    )
            );
}
