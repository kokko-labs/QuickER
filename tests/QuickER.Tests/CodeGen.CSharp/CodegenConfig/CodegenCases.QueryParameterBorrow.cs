using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：名前付きクエリのパラメータが型をほかの表の列から借りる（<see cref="QueryParameter.SourceColumnId"/> が
/// クエリの表でない列を指す）。パラメータはその列の生成型（値オブジェクトが有効なら値オブジェクト・無効ならプリミティブ）で宣言され、
/// 簡易 DSL・生 SQL・リスト・省略できるパラメータ・リモートと OpenAPI・EF Core とインメモリ・Repository の無い表の列で生成できる
/// </summary>
/// <remarks>
/// <para>
/// 借りられる列の範囲は <c>QueryParameterSources</c> の 1 か所が決める。クエリの表の列に戻すと、ここの行は参照元列の警告で
/// クエリが飛ばされて赤になる。図に無い列を指すパラメータの警告は <c>diag-query-dangling-references-warn-and-skip</c> の行が見る。
/// </para>
/// <para>
/// 借りた値オブジェクトと比べる列の値オブジェクトが違えば、型の検査が警告でそのクエリだけ飛ばす（行
/// <c>diag-query-type-check-rejects-bad-borrowed-vo-param</c>）。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> QueryParameterBorrowRows() =>
        [
            // ===== 形：借りた列の生成型で引数を宣言する（値オブジェクトあり・なし） =====
            new ScenarioRow<CodegenCase>(
                "code-query-parameter-borrows-other-table-column-value-objects",
                null,
                "値オブジェクトが有効な図で、ほかの表の列（外部キーの親の主キー・関係の無い表の主キー・Repository の無い表の列）から型を借りたパラメータは、"
                    + "その列の値オブジェクトで宣言され、診断なしにコンパイルできる",
                new CodegenCase(
                    () => QueryParameterBorrow_Diagram(),
                    QueryParameterBorrow_Options() with
                    {
                        GenerateValueObjects = true,
                    },
                    DialectNames.SqlServer,
                    QueryParameterBorrow_Diagnostics,
                    Compile: true,
                    Code:
                    [
                        Member(
                            "IOrderRepository",
                            "ListByCustomerAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByCustomerAsync(CustomerIdValue customerId, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByCustomersAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByCustomersAsync(IReadOnlyList<CustomerIdValue> customerIds, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByCustomerOptionalAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByCustomerOptionalAsync(CustomerIdValue? customerId, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByRegionAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByRegionAsync(RegionCodeValue regionCode, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByActorAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByActorAsync(ActorValue actor, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                    ]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "code-query-parameter-borrows-other-table-column-primitives",
                null,
                "値オブジェクトが無効な図で、ほかの表の列から型を借りたパラメータは、その列のプリミティブの型で宣言され、診断なしにコンパイルできる",
                new CodegenCase(
                    () => QueryParameterBorrow_Diagram(),
                    QueryParameterBorrow_Options(),
                    DialectNames.SqlServer,
                    QueryParameterBorrow_Diagnostics,
                    Compile: true,
                    Code:
                    [
                        Member(
                            "IOrderRepository",
                            "ListByCustomerAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByCustomerAsync(int customerId, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByCustomersAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByCustomersAsync(IReadOnlyList<int> customerIds, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByCustomerOptionalAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByCustomerOptionalAsync(int? customerId, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByRegionAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByRegionAsync(string regionCode, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListByActorAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByActorAsync(string actor, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                    ]
                )
            ),
            // ===== コンパイル：リモートと OpenAPI（借りた値オブジェクトを要求の record と説明書が運ぶ）・EF Core とインメモリ =====
            new ScenarioRow<CodegenCase>(
                "compile-query-parameter-borrows-other-table-column-remote-openapi",
                null,
                "ほかの表の列から型を借りたパラメータのクエリを持つ図が、値オブジェクト・リモート・OpenAPI の構成で診断なしにコンパイルできる",
                new CodegenCase(
                    () => QueryParameterBorrow_Diagram(),
                    QueryParameterBorrow_Options() with
                    {
                        GenerateValueObjects = true,
                        GenerateRemoteServices = true,
                        GenerateOpenApi = true,
                    },
                    DialectNames.SqlServer,
                    QueryParameterBorrow_Diagnostics,
                    Compile: true,
                    CompileWithOpenApi3: true
                )
            ),
            new ScenarioRow<CodegenCase>(
                "compile-query-parameter-borrows-other-table-column-efcore-inmemory",
                null,
                "ほかの表の列から型を借りた簡易 DSL のパラメータは、EF Core とインメモリの実装でも値オブジェクトのまま診断なしにコンパイルできる",
                new CodegenCase(
                    () => QueryParameterBorrow_Diagram(withSql: false),
                    QueryParameterBorrow_Options() with
                    {
                        GenerateValueObjects = true,
                        GenerateEfCoreRepositories = true,
                        GenerateInMemoryRepositories = true,
                    },
                    DialectNames.SqlServer,
                    QueryParameterBorrow_Diagnostics,
                    Compile: true,
                    Code:
                    [
                        Member("EfCoreOrderRepository", "ListByCustomerAsync"),
                        Member("InMemoryOrderRepository", "ListByCustomerAsync"),
                    ]
                )
            ),
            // ===== 型の検査：借りた値オブジェクトと比べる列の値オブジェクトが違えば、そのクエリだけ飛ばす =====
            new ScenarioRow<CodegenCase>(
                "diag-query-type-check-rejects-bad-borrowed-vo-param",
                null,
                "ほかの表の列から借りた値オブジェクト（RegionCodeValue）を、値オブジェクトの違う列（memo）と比べる簡易 DSL のクエリは、"
                    + "型の検査が警告してそのクエリだけ飛ばし、同じ値オブジェクトを借りた対照のクエリは生成してコンパイルできる",
                new CodegenCase(
                    () =>
                        QueryParameterBorrow_DiagramWith(
                            (tables, orders) =>
                                [
                                    new QueryDefinition
                                    {
                                        EntityId = orders.Id,
                                        Name = "ListByMemoRegion",
                                        Condition = "memo = @regionCode",
                                        Parameters =
                                        {
                                            new QueryParameter
                                            {
                                                Name = "regionCode",
                                                SourceColumnId = tables.RegionCode.Id,
                                            },
                                        },
                                    },
                                    QueryParameterBorrow_ListByCustomer(tables, orders),
                                ]
                        ),
                    QueryParameterBorrow_Options() with
                    {
                        GenerateValueObjects = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        .. QueryParameterBorrow_TableDiagnostics,
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionOperandTypeMismatch),
                            "ListByMemoRegion"
                        ),
                    ]),
                    Compile: true,
                    Code:
                    [
                        Text_NoTypeDeclaring("ListByMemoRegionAsync"),
                        Member("OrderRepository", "ListByCustomerAsync"),
                    ]
                )
            ),
        ];

    /// <summary>借りる図の表の診断（主キーが 2 列の表 audit_entries の 2 つの警告）</summary>
    private static IReadOnlyList<ExpectedDiagnostic> QueryParameterBorrow_TableDiagnostics =>
        [
            ExpectedDiagnostic.WarningMentioning(
                nameof(Strings.CodeGen_Warning_CompositeKey),
                "audit_entries"
            ),
            ExpectedDiagnostic.WarningMentioning(
                nameof(Strings.CodeGen_Warning_RepositorySingleKeyOnly),
                "audit_entries"
            ),
        ];

    /// <summary>借りる図の診断（表の警告だけで、クエリの警告は無い）</summary>
    private static DiagnosticExpectation QueryParameterBorrow_Diagnostics =>
        DiagnosticExpectation.Exact(QueryParameterBorrow_TableDiagnostics);

    /// <summary>QuickER 版 Repository（SQL Server）だけ</summary>
    private static CodeGenerationOptions QueryParameterBorrow_Options() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            IncludeDataAnnotations = true,
        };

    /// <summary>借りる列の置き場の表と列</summary>
    /// <param name="CustomerId">customers の主キー（orders.customer_id の外部キーの親）</param>
    /// <param name="RegionCode">regions の主キー（orders と関係の無い表の文字列の列）</param>
    /// <param name="Actor">audit_entries（主キーが 2 列＝Repository の無い表）の列</param>
    private sealed record QueryParameterBorrow_Columns(
        Column CustomerId,
        Column RegionCode,
        Column Actor
    );

    /// <summary>
    /// 借りる図：customers（主キー customer_id）・orders（customer_id で customers を参照）・regions（主キー region_code）・
    /// audit_entries（主キーが 2 列）。クエリは orders に置く
    /// </summary>
    /// <param name="queries">表と orders からクエリを作る</param>
    private static ErDiagram QueryParameterBorrow_DiagramWith(
        Func<QueryParameterBorrow_Columns, Entity, IEnumerable<QueryDefinition>> queries
    )
    {
        var customers = new Entity { TableName = "customers" };
        var customerKey = new Column
        {
            Name = "customer_id",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        customers.Columns.Add(customerKey);
        customers.Columns.Add(new Column { Name = "name", DataType = "nvarchar(50)" });

        var orders = new Entity { TableName = "orders" };
        orders.Columns.Add(
            new Column
            {
                Name = "order_id",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        var orderCustomer = new Column
        {
            Name = "customer_id",
            DataType = "int",
            IsNullable = false,
        };
        orders.Columns.Add(orderCustomer);
        orders.Columns.Add(new Column { Name = "memo", DataType = "nvarchar(200)" });

        var regions = new Entity { TableName = "regions" };
        var regionCode = new Column
        {
            Name = "region_code",
            DataType = "nvarchar(10)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        regions.Columns.Add(regionCode);

        var audit = new Entity { TableName = "audit_entries" };
        audit.Columns.Add(
            new Column
            {
                Name = "entry_no",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        var actor = new Column
        {
            Name = "actor",
            DataType = "nvarchar(40)",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        audit.Columns.Add(actor);

        var diagram = new ErDiagram { Entities = { customers, orders, regions, audit } };
        diagram.Relationships.Add(
            new Relationship
            {
                Type = RelationshipType.OneToMany,
                SourceEntityId = customers.Id,
                TargetEntityId = orders.Id,
                ColumnPairs = [new(customerKey.Id, orderCustomer.Id)],
                ConstraintName = "FK_orders_customers",
            }
        );

        foreach (
            var query in queries(
                new QueryParameterBorrow_Columns(customerKey, regionCode, actor),
                orders
            )
        )
        {
            diagram.Queries.Add(query);
        }

        return diagram;
    }

    /// <summary>
    /// 形の図：簡易 DSL の一覧・リストの IN・省略できるパラメータ（customers.customer_id を借りる）と、
    /// 生 SQL の一覧（regions.region_code・audit_entries.actor を借りる。<paramref name="withSql"/> のときだけ）
    /// </summary>
    /// <param name="withSql">生 SQL のクエリを置くか（生 SQL を持たない実装先＝EF Core・インメモリでは手動実装になるので外す）</param>
    private static ErDiagram QueryParameterBorrow_Diagram(bool withSql = true) =>
        QueryParameterBorrow_DiagramWith(
            (tables, orders) =>
            {
                var list = new List<QueryDefinition>
                {
                    QueryParameterBorrow_ListByCustomer(tables, orders),
                    new()
                    {
                        EntityId = orders.Id,
                        Name = "ListByCustomers",
                        Condition = "customer_id IN @customerIds",
                        Parameters =
                        {
                            new QueryParameter
                            {
                                Name = "customerIds",
                                SourceColumnId = tables.CustomerId.Id,
                                IsList = true,
                            },
                        },
                    },
                    new()
                    {
                        EntityId = orders.Id,
                        Name = "ListByCustomerOptional",
                        Condition = "customer_id = @customerId",
                        Parameters =
                        {
                            new QueryParameter
                            {
                                Name = "customerId",
                                SourceColumnId = tables.CustomerId.Id,
                                OmitWhen = QueryParameterOmission.WhenNull,
                            },
                        },
                    },
                };

                if (withSql)
                {
                    list.Add(
                        QueryParameterBorrow_SqlQuery(
                            orders,
                            "ListByRegion",
                            "regionCode",
                            tables.RegionCode
                        )
                    );
                    list.Add(
                        QueryParameterBorrow_SqlQuery(orders, "ListByActor", "actor", tables.Actor)
                    );
                }

                return list;
            }
        );

    /// <summary>customers.customer_id を借りたパラメータで orders を引く簡易 DSL の一覧</summary>
    private static QueryDefinition QueryParameterBorrow_ListByCustomer(
        QueryParameterBorrow_Columns tables,
        Entity orders
    ) =>
        new()
        {
            EntityId = orders.Id,
            Name = "ListByCustomer",
            Condition = "customer_id = @customerId",
            Parameters =
            {
                new QueryParameter { Name = "customerId", SourceColumnId = tables.CustomerId.Id },
            },
        };

    /// <summary>借りた列のパラメータを memo と比べる生 SQL の一覧</summary>
    private static QueryDefinition QueryParameterBorrow_SqlQuery(
        Entity orders,
        string name,
        string parameter,
        Column source
    ) =>
        new()
        {
            EntityId = orders.Id,
            Name = name,
            Returns = QueryReturnShape.List,
            Implementation = QueryImplementationKind.Sql,
            Sql = { ["sqlserver"] = $"SELECT * FROM [orders] WHERE [memo] = @{parameter}" },
            Parameters =
            {
                new QueryParameter { Name = parameter, SourceColumnId = source.Id },
            },
        };
}
