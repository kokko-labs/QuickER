using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using static QuickER.Tests.Provider.DdlModel;
using E = QuickER.Tests.Provider.DialectDdlElements;
using F = QuickER.Tests.Provider.DialectDdlFacets;
using P = QuickER.Tests.Provider.DialectDdlPaths;

namespace QuickER.Tests.Provider;

/// <summary>DB に作らない論理の制約（DDL と同期の表の追加は論理の外部キー・一意制約を出さず、実の制約の名前を左右しない）</summary>
internal static partial class DialectDdlRows
{
    /// <summary>
    /// 親 customers（id）と子 orders（id・customer_id・ref_id）。実の外部キー（名前なし・customer_id）と、
    /// 論理の外部キー FK_orders_ref（ref_id）・実の一意制約 UQ_orders_customer（customer_id）・論理の一意制約（名前なし・ref_id）
    /// </summary>
    /// <param name="dialect">方言</param>
    private static (List<Entity> Tables, List<Relationship> Links) LgOrders(string dialect)
    {
        var customers = Table("customers", Pk("id", IntType[dialect]));
        var orders = Table(
            "orders",
            Pk("id", IntType[dialect]),
            Col("customer_id", IntType[dialect], nullable: false),
            Col("ref_id", IntType[dialect], nullable: false)
        );
        orders.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_orders_customer", ColumnIds = [orders.Columns[1].Id] }
        );
        orders.UniqueConstraints.Add(
            new UniqueConstraint { ColumnIds = [orders.Columns[2].Id], IsLogical = true }
        );

        return (
            [customers, orders],
            [
                LgLink(customers, orders, orders.Columns[1], name: null, logical: false),
                LgLink(customers, orders, orders.Columns[2], "FK_orders_ref", logical: true),
            ]
        );
    }

    /// <summary>親の主キー id を子の列が参照するリレーション</summary>
    private static Relationship LgLink(
        Entity parent,
        Entity child,
        Column childColumn,
        string? name,
        bool logical
    ) =>
        new()
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            ColumnPairs = [new RelationshipColumnPair(parent.Columns[0].Id, childColumn.Id)],
            ConstraintName = name,
            IsLogical = logical,
        };

    /// <summary>実の制約は出し、論理の外部キー・一意制約はどの方言も出さない</summary>
    private static DialectDdlRow LgOrdersExpect(this DialectDdlRow row, bool sync) =>
        row.ExpectWithDialect(
            DialectNames.All,
            (d, e) =>
                e.Lines(
                        $"fk {TsName(sync, d, "orders")} FK_orders_customers (customer_id) -> {TsName(sync, d, "customers")} (id)*",
                        $"uq {TsName(sync, d, "orders")} UQ_orders_customer (customer_id)*"
                    )
                    .NoLines(
                        $"fk {TsName(sync, d, "orders")} * (ref_id) *",
                        $"uq {TsName(sync, d, "orders")} * (ref_id)*"
                    )
                    .NoText("*FK_orders_ref*", "*UQ_orders_ref_id*")
        );

    private static IEnumerable<DialectDdlRow> LogicalRows() =>
        [
            DialectDdlRow
                .Ddl(
                    "ddl-logical-constraints-omitted",
                    "DDL: 論理の外部キー・一意制約は出さず、実の外部キー・一意制約だけを出す（src/QuickER.Model/CLAUDE.md「論理の制約（LogicalConstraints）」）",
                    E.ForeignKey,
                    F.Omit,
                    d =>
                    {
                        var (tables, links) = LgOrders(d);
                        return new ErDiagram { Entities = tables, Relationships = links };
                    }
                )
                .LgOrdersExpect(sync: false),
            DialectDdlRow
                .Ddl(
                    "ddl-logical-names-do-not-shift-real-names",
                    "DDL: 先に並ぶ名前なしの論理の外部キー・一意制約は、同じ組・同じ列の実の制約の既定名・合成名をずらさない（論理の制約を除いた図と同じ名前）",
                    E.Unique,
                    F.ConstraintName,
                    d =>
                    {
                        var customers = Table("customers", Pk("id", IntType[d]));
                        var orders = Table(
                            "orders",
                            Pk("id", IntType[d]),
                            Col("c1", IntType[d], nullable: false),
                            Col("c2", IntType[d], nullable: false)
                        );

                        // 論理の一意制約を先に並べる（数えると実の一意制約が UQ_orders_c2_2 になる）
                        orders.UniqueConstraints.Add(
                            new UniqueConstraint
                            {
                                ColumnIds = [orders.Columns[2].Id],
                                IsLogical = true,
                            }
                        );
                        orders.UniqueConstraints.Add(
                            new UniqueConstraint { ColumnIds = [orders.Columns[2].Id] }
                        );

                        // 論理の外部キーを先に並べる（数えると実の外部キーが同じ組の 2 本目の FK_orders_customers_c2 になる）
                        return new ErDiagram
                        {
                            Entities = [customers, orders],
                            Relationships =
                            [
                                LgLink(customers, orders, orders.Columns[1], null, logical: true),
                                LgLink(customers, orders, orders.Columns[2], null, logical: false),
                            ],
                        };
                    }
                )
                .ExpectAll(e =>
                    e.Lines(
                            "fk orders FK_orders_customers (c2) -> customers (id)*",
                            "uq orders UQ_orders_c2 (c2)*"
                        )
                        .NoLines("fk orders * (c1) *", "uq orders UQ_orders_c2_2 *")
                        .NoText("*FK_orders_customers_c2*")
                ),
            DialectDdlRow
                .SyncDiff(
                    "sync-add-table-logical-constraints-omitted",
                    "同期: 表の追加は論理の外部キー・一意制約を出さない（差分の入口が論理の制約を取り除く。src/QuickER.Provider/CLAUDE.md「論理の制約と差分」）",
                    P.SyncAddTable,
                    E.ForeignKey,
                    F.Omit,
                    d =>
                    {
                        var (tables, links) = LgOrders(d);
                        return new DdlSyncDiff([], [], tables, links);
                    }
                )
                .LgOrdersExpect(sync: true),
        ];
}
