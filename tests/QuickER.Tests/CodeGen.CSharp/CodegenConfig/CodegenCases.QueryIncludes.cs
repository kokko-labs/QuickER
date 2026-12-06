using System.Text.Json;
using System.Text.Json.Nodes;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：名前付きクエリの「一緒に取るナビゲーション」（Include）。判定の違反 5 種は Warning でその Include だけを外し
/// （クエリは生成する）、使える Include は 3 つの実装先（QuickER 版・EF Core・インメモリ）の本体に同じ数だけ出る。リモートは
/// Include のあるクエリだけクライアントとサーバーが <c>RemoteJson.WithParentReferences</c> を渡す
/// </summary>
/// <remarks>
/// 判定の正本は <see cref="QueryIncludeRules"/>（GUI のダイアログ・<c>set_query</c> と共有）。ここは生成の入口の行で、MCP の
/// 入口は <c>ToolScenarioRows.Query.Includes</c>。実行時の答えは実装先どうしの一致のエンジン（<c>named-query-include-*</c>）が見る。
/// </remarks>
internal static partial class CodegenCases
{
    private static Guid QueryIncludeCustomerOrders => new("c7100000-0000-0000-0000-000000000001");
    private static Guid QueryIncludeApproverOrders => new("c7100000-0000-0000-0000-000000000002");
    private static Guid QueryIncludeOrderLines => new("c7100000-0000-0000-0000-000000000003");
    private static Guid QueryIncludeOrderNote => new("c7100000-0000-0000-0000-000000000004");
    private static Guid QueryIncludeParentOrder => new("c7100000-0000-0000-0000-000000000005");
    private static Guid QueryIncludeOrderTags => new("c7100000-0000-0000-0000-000000000006");
    private static Guid QueryIncludeOrderItems => new("c7100000-0000-0000-0000-000000000007");
    private static Guid QueryIncludeOrderExtra => new("c7100000-0000-0000-0000-000000000008");
    private static Guid QueryIncludeOrderLogs => new("c7100000-0000-0000-0000-000000000009");
    private static Guid QueryIncludeRegionOrders => new("c7100000-0000-0000-0000-00000000000a");
    private static Guid QueryIncludeCodeOrders => new("c7100000-0000-0000-0000-00000000000b");

    /// <summary>主キーが 1 列でない表へのリレーション（<see cref="QueryInclude_AddKeylessRelated"/> が足す）</summary>
    private static IReadOnlyList<Guid> QueryIncludeKeylessRelationships =>
        [
            QueryIncludeOrderItems,
            QueryIncludeOrderExtra,
            QueryIncludeOrderLogs,
            QueryIncludeRegionOrders,
        ];

    private static Guid QueryIncludeMissingRelationship =>
        new("c7100000-0000-0000-0000-0000000000ff");

    /// <summary>表 orders の 3 つの実装先の Repository（QuickER 版 SQL Server・EF Core・インメモリ）</summary>
    private static IReadOnlyList<string> QueryInclude_OrderRepositories =>
        ["OrderRepository", "EfCoreOrderRepository", "InMemoryOrderRepository"];

    private static IEnumerable<ScenarioRow<CodegenCase>> QueryIncludeRows() =>
        [
            // ===== 診断：違反 5 種。どれも Warning がちょうど 1 件（クエリと関係を名指し）で、違反したクエリの本体に Include が無く、
            // 同じ図の使える Include は残り、コンパイルできる =====
            QueryIncludeDiagRow(
                "diag-query-include-unsupported-shape",
                "数を返すクエリの Include は、使えない形としてクエリにつき 1 件で名指しし、Include をすべて外す",
                () =>
                    new QueryDefinition
                    {
                        Name = "CountWithCustomer",
                        Returns = QueryReturnShape.Count,
                        Includes =
                        {
                            QueryInclude_Parent(QueryIncludeCustomerOrders),
                            QueryInclude_Parent(QueryIncludeApproverOrders),
                        },
                    },
                [
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeUnsupportedShape),
                        "CountWithCustomer",
                        "2"
                    ),
                ]
            ),
            QueryIncludeDiagRow(
                "diag-query-include-unknown-relationship",
                "図に無いリレーションの Include は Id で名指しして外す",
                () =>
                    QueryInclude_List(
                        "ListUnknown",
                        QueryInclude_Parent(QueryIncludeMissingRelationship)
                    ),
                [
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeUnknownRelationship),
                        "ListUnknown",
                        QueryIncludeMissingRelationship.ToString()
                    ),
                ]
            ),
            QueryIncludeDiagRow(
                "diag-query-include-not-navigable",
                "ナビゲーションの無い端（自己参照の親の端・多対多）の Include は名指しして外す",
                () =>
                    QueryInclude_List(
                        "ListWithParentOrderAndTags",
                        QueryInclude_Parent(QueryIncludeParentOrder),
                        QueryInclude_Child(QueryIncludeOrderTags)
                    ),
                [
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeNotNavigable),
                        "ListWithParentOrderAndTags",
                        "orders → orders (FK_orders_parent)"
                    ),
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeNotNavigable),
                        "ListWithParentOrderAndTags",
                        "orders → tags (orders_tags)"
                    ),
                ]
            ),
            // 端が合わない警告の文言と端の語は、分岐の軸の台帳の項目 m6-ni2 の照らす先
            QueryIncludeDiagRow(
                "diag-query-include-end-mismatch",
                "クエリの表がその端にいない Include（orders のクエリで customers → orders の子の端）は名指しして外す",
                () =>
                    QueryInclude_List(
                        "ListWrongEnd",
                        QueryInclude_Child(QueryIncludeCustomerOrders)
                    ),
                [
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeEndMismatch),
                        "ListWrongEnd",
                        "customers → orders (FK_orders_customers)",
                        Strings.CodeGen_Query_IncludeEndChild,
                        "orders"
                    ),
                ]
            ),
            QueryIncludeDiagRow(
                "diag-query-include-duplicate",
                "同じリレーションの同じ端を 2 回指した Include は 2 つめだけを名指しして外す（1 つめは残る）",
                () =>
                    QueryInclude_List(
                        "ListTwice",
                        QueryInclude_Parent(QueryIncludeCustomerOrders),
                        QueryInclude_Parent(QueryIncludeCustomerOrders)
                    ),
                [
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeDuplicate),
                        "ListTwice",
                        "customers → orders (FK_orders_customers)",
                        Strings.CodeGen_Query_IncludeEndParent
                    ),
                ],
                violatingIncludes: 1
            ),
            QueryIncludeDiagRow(
                "diag-query-include-related-key-not-single",
                "辿った先の表の主キーが 1 列でない Include（複合主キーの子の一覧・複合主キーの単一の子・主キーの無い子の一覧・"
                    + "一意な列で張った複合主キーの親への親参照）は、端ごとに名指しして外す",
                () =>
                    QueryInclude_List(
                        "ListWithKeylessRelated",
                        QueryInclude_Child(QueryIncludeOrderItems),
                        QueryInclude_Child(QueryIncludeOrderExtra),
                        QueryInclude_Child(QueryIncludeOrderLogs),
                        QueryInclude_Parent(QueryIncludeRegionOrders)
                    ),
                [
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeRelatedKeyNotSingle),
                        "ListWithKeylessRelated",
                        "orders → order_items (FK_order_items_orders)",
                        Strings.CodeGen_Query_IncludeEndChild
                    ),
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeRelatedKeyNotSingle),
                        "ListWithKeylessRelated",
                        "orders → order_extras (FK_order_extras_orders)",
                        Strings.CodeGen_Query_IncludeEndChild
                    ),
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeRelatedKeyNotSingle),
                        "ListWithKeylessRelated",
                        "orders → order_logs (FK_order_logs_orders)",
                        Strings.CodeGen_Query_IncludeEndChild
                    ),
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Query_IncludeRelatedKeyNotSingle),
                        "ListWithKeylessRelated",
                        "regions → orders (FK_orders_regions)",
                        Strings.CodeGen_Query_IncludeEndParent
                    ),
                ]
            ),
            // ===== 本体：形ごとの Include の数が 3 つの実装先で同じ =====
            new ScenarioRow<CodegenCase>(
                "code-query-include-shapes-across-implementations",
                null,
                "親参照 2 本（役割名）・子の一覧と 1 対 1 の子と自己参照の子の一覧・親の表からの子の一覧が、QuickER 版・EF Core・インメモリの本体に同じ数だけ出て、Include の無いクエリには出ない",
                new CodegenCase(
                    QueryInclude_ShapesDiagram,
                    QueryInclude_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact(QueryInclude_Baseline(valueObjects: false)),
                    Compile: true,
                    Code:
                    [
                        .. QueryInclude_OrderRepositories.SelectMany(repository =>
                            new[]
                            {
                                Calls(
                                    repository,
                                    "ListWithCustomerAndApproverAsync",
                                    "Include",
                                    count: 2
                                ),
                                Calls(
                                    repository,
                                    "FindWithLinesNoteAndChildrenAsync",
                                    "Include",
                                    count: 3
                                ),
                                Calls(repository, "ListPlainAsync", "Include", count: 0),
                            }
                        ),
                        .. new[]
                        {
                            "CustomerRepository",
                            "EfCoreCustomerRepository",
                            "InMemoryCustomerRepository",
                        }.Select(repository =>
                            Calls(repository, "ListWithOrdersAsync", "Include", count: 1)
                        ),
                    ]
                )
            ),
            // ===== コンパイル：構成ごと =====
            QueryIncludeCompileRow(
                "compile-query-include-value-objects",
                QueryInclude_Options() with
                {
                    GenerateValueObjects = true,
                }
            ),
            QueryIncludeCompileRow(
                "compile-query-include-runtime-packages",
                QueryInclude_Options() with
                {
                    UseRuntimePackages = true,
                    SplitFilesByCategory = true,
                }
            ),
            QueryIncludeCompileRow(
                "compile-query-include-layered",
                QueryInclude_Options() with
                {
                    LayeredOutput = true,
                }
            ),
            QueryIncludeCompileRow(
                "compile-query-include-multitarget",
                QueryInclude_Options() with
                {
                    GenerateEfCoreRepositories = false,
                    RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                }
            ),
            QueryIncludeCompileRow(
                "compile-query-include-remote-openapi",
                QueryInclude_Options() with
                {
                    GenerateEfCoreRepositories = false,
                    GenerateRemoteServices = true,
                    GenerateOpenApi = true,
                    GenerateValueObjects = true,
                },
                openApi3: true
            ),
            // ===== リモート：Include のクエリだけが設定を渡す =====
            new ScenarioRow<CodegenCase>(
                "code-query-include-remote-passes-parent-reference-options",
                null,
                "Include のあるクエリだけ、クライアントが応答を RemoteJson.WithParentReferences で読み、サーバーが同じ設定で書く（Include の無いクエリは従来の多重定義）",
                new CodegenCase(
                    QueryInclude_ShapesDiagram,
                    QueryInclude_Options() with
                    {
                        GenerateEfCoreRepositories = false,
                        GenerateRemoteServices = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact(QueryInclude_Baseline(valueObjects: false)),
                    Code:
                    [
                        CallArguments(
                            "HttpOrderRemoteRepository",
                            "ListWithCustomerAndApproverAsync",
                            "InvokeAsync",
                            [
                                "\"ListWithCustomerAndApprover\"",
                                "?",
                                "RemoteJson.WithParentReferences",
                                "cancellationToken",
                            ]
                        ),
                        CallArguments(
                            "HttpOrderRemoteRepository",
                            "FindWithLinesNoteAndChildrenAsync",
                            "InvokeNullableAsync",
                            [
                                "\"FindWithLinesNoteAndChildren\"",
                                "?",
                                "RemoteJson.WithParentReferences",
                                "cancellationToken",
                            ]
                        ),
                        CallArguments(
                            "HttpOrderRemoteRepository",
                            "ListPlainAsync",
                            "InvokeAsync",
                            ["\"ListPlain\"", "?", "cancellationToken"]
                        ),
                        CallArguments(
                            "GeneratedRemoteEndpoints",
                            "MapOrderEndpoints",
                            "ExecuteAsync",
                            ["context", "?", "RemoteJson.WithParentReferences"],
                            count: 2
                        ),
                        CallArguments(
                            "GeneratedRemoteEndpoints",
                            "MapCustomerEndpoints",
                            "ExecuteAsync",
                            ["context", "?", "RemoteJson.WithParentReferences"],
                            count: 1
                        ),
                    ]
                )
            ),
            // ===== 公開の JSON の設定 =====
            new ScenarioRow<CodegenCase>(
                "exec-remote-json-with-parent-references",
                null,
                "RemoteJson.WithParentReferences は親参照を書いて読み、RemoteJson.Options は書かず読まない。列挙・日時の書き方は同じで、循環しても投げない（値オブジェクトなし）",
                new CodegenCase(
                    QueryInclude_ParentDiagram,
                    QueryInclude_RemoteJsonOptions(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec: [QueryInclude_WithParentReferencesCheck(valueObjects: false)]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "exec-remote-json-with-parent-references-value-objects",
                null,
                "同じ（値オブジェクトありの RemoteJson の枝）",
                new CodegenCase(
                    QueryInclude_ParentDiagram,
                    QueryInclude_RemoteJsonOptions() with
                    {
                        GenerateValueObjects = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec: [QueryInclude_WithParentReferencesCheck(valueObjects: true)]
                )
            ),
            // ===== 一緒に読んだ親の EditModel をまとめる鍵（Mapper の CompleteLoad） =====
            new ScenarioRow<CodegenCase>(
                "code-editmodel-parent-key-by-primary-key",
                null,
                "親参照の EditModel は、親の表の主キーが 1 列なら関係の列に依らず主キーとその名前で引き（主キーへの 2 本の関係と一意な列への関係の 3 本とも CustomerId）、主キーが 1 列でない親（regions）は関係の親側の列で引く",
                new CodegenCase(
                    () =>
                    {
                        var diagram = QueryInclude_Diagram(
                            includeTags: false,
                            orderQueries: [QueryInclude_List("ListPlain")]
                        );
                        QueryInclude_AddKeylessRelated(diagram);
                        QueryInclude_AddUniqueCodeReference(diagram);
                        return diagram;
                    },
                    QueryInclude_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        .. QueryInclude_Baseline(valueObjects: false),
                        .. QueryInclude_KeylessRelatedBaseline,
                    ]),
                    Compile: true,
                    Code:
                    [
                        CallArguments(
                            "OrderMapper",
                            "CompleteLoad",
                            "LoadParentEditModel",
                            ["Customer", "\"CustomerId\"", "?", "context"]
                        ),
                        CallArguments(
                            "OrderMapper",
                            "CompleteLoad",
                            "LoadParentEditModel",
                            ["Approver", "\"CustomerId\"", "?", "context"]
                        ),
                        CallArguments(
                            "OrderMapper",
                            "CompleteLoad",
                            "LoadParentEditModel",
                            ["CustomerCodeCustomer", "\"CustomerId\"", "?", "context"]
                        ),
                        CallArguments(
                            "OrderMapper",
                            "CompleteLoad",
                            "LoadParentEditModel",
                            ["Region", "\"RegionCode\"", "?", "context"]
                        ),
                    ]
                )
            ),
        ];

    /// <summary>customers に一意な列 code を足し、orders.customer_code がそれを参照する 3 本目の customers → orders の関係を足す</summary>
    private static void QueryInclude_AddUniqueCodeReference(ErDiagram diagram)
    {
        var customers = diagram.Entities.Single(entity => entity.TableName == "customers");
        var orders = diagram.Entities.Single(entity => entity.TableName == "orders");
        var code = new Column
        {
            Name = "code",
            DataType = "int",
            IsNullable = false,
        };
        customers.Columns.Add(code);
        customers.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = { code.Id } });
        var customerCode = QueryInclude_Reference(orders, "customer_code", nullable: true);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = QueryIncludeCodeOrders,
                Type = RelationshipType.OneToMany,
                SourceEntityId = customers.Id,
                TargetEntityId = orders.Id,
                ColumnPairs = [new(code.Id, customerCode.Id)],
                ConstraintName = "FK_orders_customer_code",
            }
        );
    }

    /// <summary>
    /// 違反の行：図（<see cref="QueryInclude_ShapesDiagram"/> の表と関係）に、使える Include のクエリ <c>ListWithCustomer</c> と
    /// 違反したクエリ <paramref name="violating"/> を置き、警告の完全一致・3 つの実装先の本体の Include の数・コンパイルを見る
    /// </summary>
    private static ScenarioRow<CodegenCase> QueryIncludeDiagRow(
        string id,
        string description,
        Func<QueryDefinition> violating,
        IReadOnlyList<ExpectedDiagnostic> warnings,
        int violatingIncludes = 0
    )
    {
        var sample = violating();
        var usesTags = sample.Includes.Any(include =>
            include.RelationshipId == QueryIncludeOrderTags
        );
        var usesKeyless = sample.Includes.Any(include =>
            QueryIncludeKeylessRelationships.Contains(include.RelationshipId)
        );
        IReadOnlyList<ExpectedDiagnostic> tagWarnings = usesTags
            ?
            [
                ExpectedDiagnostic.Warning(
                    nameof(Strings.CodeGen_Warning_ManyToManySkipped),
                    "orders → tags"
                ),
            ]
            : [];
        return new(
            id,
            null,
            description,
            new CodegenCase(
                () =>
                {
                    var diagram = QueryInclude_Diagram(
                        includeTags: usesTags,
                        orderQueries:
                        [
                            QueryInclude_List(
                                "ListWithCustomer",
                                QueryInclude_Parent(QueryIncludeCustomerOrders)
                            ),
                            violating(),
                        ]
                    );

                    if (usesKeyless)
                    {
                        QueryInclude_AddKeylessRelated(diagram);
                    }

                    return diagram;
                },
                QueryInclude_Options(),
                DialectNames.SqlServer,
                DiagnosticExpectation.Exact([
                    .. tagWarnings,
                    .. warnings,
                    .. QueryInclude_Baseline(valueObjects: false),
                    .. usesKeyless ? QueryInclude_KeylessRelatedBaseline : [],
                ]),
                Compile: true,
                Code:
                [
                    .. QueryInclude_OrderRepositories.SelectMany(repository =>
                        new[]
                        {
                            Calls(
                                repository,
                                sample.Name + "Async",
                                "Include",
                                count: violatingIncludes
                            ),
                            Calls(repository, "ListWithCustomerAsync", "Include", count: 1),
                        }
                    ),
                ]
            )
        );
    }

    /// <summary>コンパイルの行（形の図で、診断なしにコンパイルできる）</summary>
    private static ScenarioRow<CodegenCase> QueryIncludeCompileRow(
        string id,
        CodeGenerationOptions options,
        bool openApi3 = false
    ) =>
        new(
            id,
            null,
            $"Include のクエリを持つ図が、この構成で診断なしにコンパイルできる（{id}）",
            new CodegenCase(
                QueryInclude_ShapesDiagram,
                options,
                DialectNames.SqlServer,
                DiagnosticExpectation.Exact(QueryInclude_Baseline(options.GenerateValueObjects)),
                Compile: true,
                CompileWithOpenApi3: openApi3
            )
        );

    /// <summary>
    /// 形の図が Include に依らず出す診断：自己参照の注文（orders.parent_order_id）は IncludeGraph の辿らない辺の Info を出し、
    /// 値オブジェクトありでは外部キーの列が参照先の型を共有する Info を出す
    /// </summary>
    private static IReadOnlyList<ExpectedDiagnostic> QueryInclude_Baseline(bool valueObjects) =>
        valueObjects
            ?
            [
                ExpectedDiagnostic.Info(
                    nameof(Strings.CodeGen_Info_IncludeGraphSkippedNavigations)
                ),
                ExpectedDiagnostic.Info(nameof(Strings.CodeGen_Info_ValueObjectForeignKeyUnified)),
            ]
            :
            [
                ExpectedDiagnostic.Info(
                    nameof(Strings.CodeGen_Info_IncludeGraphSkippedNavigations)
                ),
            ];

    /// <summary>QuickER 版 Repository（SQL Server）＋EF Core＋インメモリ</summary>
    private static CodeGenerationOptions QueryInclude_Options() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            GenerateEfCoreRepositories = true,
            GenerateInMemoryRepositories = true,
            IncludeDataAnnotations = true,
        };

    /// <summary>リモートの転送の設定を読む行のオプション</summary>
    private static CodeGenerationOptions QueryInclude_RemoteJsonOptions() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            GenerateRemoteServices = true,
        };

    private static QueryInclude QueryInclude_Parent(Guid relationship) =>
        new() { RelationshipId = relationship, End = QueryIncludeEnd.Parent };

    private static QueryInclude QueryInclude_Child(Guid relationship) =>
        new() { RelationshipId = relationship, End = QueryIncludeEnd.Child };

    private static QueryDefinition QueryInclude_List(string name, params QueryInclude[] includes)
    {
        var query = new QueryDefinition
        {
            Name = name,
            Returns = QueryReturnShape.List,
            Parameters =
            {
                new QueryParameter { Name = "minId", Type = "int32" },
            },
            Condition = "order_id >= @minId",
        };
        query.Includes.AddRange(includes);
        return query;
    }

    /// <summary>
    /// 形の図：使える Include のクエリ 3 本（orders の親参照 2 本・orders の子の 3 種・customers の子の一覧）と Include の無いクエリ
    /// </summary>
    private static ErDiagram QueryInclude_ShapesDiagram() =>
        QueryInclude_Diagram(
            includeTags: false,
            orderQueries:
            [
                QueryInclude_List(
                    "ListWithCustomerAndApprover",
                    QueryInclude_Parent(QueryIncludeCustomerOrders),
                    QueryInclude_Parent(QueryIncludeApproverOrders)
                ),
                new QueryDefinition
                {
                    Name = "FindWithLinesNoteAndChildren",
                    Returns = QueryReturnShape.Single,
                    Parameters =
                    {
                        new QueryParameter { Name = "orderId", Type = "int32" },
                    },
                    Condition = "order_id = @orderId",
                    Includes =
                    {
                        QueryInclude_Child(QueryIncludeOrderLines),
                        QueryInclude_Child(QueryIncludeOrderNote),
                        QueryInclude_Child(QueryIncludeParentOrder),
                    },
                },
                QueryInclude_List("ListPlain"),
            ],
            customerQueries:
            [
                new QueryDefinition
                {
                    Name = "ListWithOrders",
                    Returns = QueryReturnShape.List,
                    Parameters =
                    {
                        new QueryParameter { Name = "minId", Type = "int32" },
                    },
                    Condition = "customer_id >= @minId",
                    Includes = { QueryInclude_Child(QueryIncludeCustomerOrders) },
                },
            ]
        );

    /// <summary>JSON の設定を読む行の図：customers → orders の 1 本だけ（ナビゲーションは Customer と Orders）</summary>
    private static ErDiagram QueryInclude_ParentDiagram()
    {
        var customers = QueryInclude_Table("customers", "customer_id");
        customers.Columns.Add(new Column { Name = "name", DataType = "nvarchar(50)" });
        var orders = QueryInclude_Table("orders", "order_id");
        var customerFk = QueryInclude_Reference(orders, "customer_id", nullable: false);
        var diagram = new ErDiagram { Entities = { customers, orders } };
        diagram.Relationships.Add(
            QueryInclude_Relationship(
                QueryIncludeCustomerOrders,
                customers,
                orders,
                customerFk,
                "FK_orders_customers"
            )
        );
        return diagram;
    }

    /// <summary>
    /// 表 customers・orders（顧客と承認者の 2 本の外部キー＝役割名・自己参照の親の注文）・order_lines（1 対多）・order_notes（1 対 1）と、
    /// 求めれば tags（orders との多対多）
    /// </summary>
    private static ErDiagram QueryInclude_Diagram(
        bool includeTags,
        IReadOnlyList<QueryDefinition> orderQueries,
        IReadOnlyList<QueryDefinition>? customerQueries = null
    )
    {
        var customers = QueryInclude_Table("customers", "customer_id");
        customers.Columns.Add(new Column { Name = "name", DataType = "nvarchar(50)" });
        var orders = QueryInclude_Table("orders", "order_id");
        var customerFk = QueryInclude_Reference(orders, "customer_id", nullable: false);
        var approverFk = QueryInclude_Reference(orders, "approver_id", nullable: true);
        var parentFk = QueryInclude_Reference(orders, "parent_order_id", nullable: true);
        var lines = QueryInclude_Table("order_lines", "line_id");
        var lineOrderFk = QueryInclude_Reference(lines, "order_id", nullable: false);
        var notes = QueryInclude_Table("order_notes", "note_id");
        var noteOrderFk = QueryInclude_Reference(notes, "order_id", nullable: false);
        var diagram = new ErDiagram { Entities = { customers, orders, lines, notes } };
        diagram.Relationships.Add(
            QueryInclude_Relationship(
                QueryIncludeCustomerOrders,
                customers,
                orders,
                customerFk,
                "FK_orders_customers"
            )
        );
        diagram.Relationships.Add(
            QueryInclude_Relationship(
                QueryIncludeApproverOrders,
                customers,
                orders,
                approverFk,
                "FK_orders_approver"
            )
        );
        diagram.Relationships.Add(
            QueryInclude_Relationship(
                QueryIncludeParentOrder,
                orders,
                orders,
                parentFk,
                "FK_orders_parent"
            )
        );
        diagram.Relationships.Add(
            QueryInclude_Relationship(
                QueryIncludeOrderLines,
                orders,
                lines,
                lineOrderFk,
                "FK_order_lines_orders"
            )
        );
        var note = QueryInclude_Relationship(
            QueryIncludeOrderNote,
            orders,
            notes,
            noteOrderFk,
            "FK_order_notes_orders"
        );
        note.Type = RelationshipType.OneToOne;
        diagram.Relationships.Add(note);

        if (includeTags)
        {
            var tags = QueryInclude_Table("tags", "tag_id");
            diagram.Entities.Add(tags);
            diagram.Relationships.Add(
                new Relationship
                {
                    Id = QueryIncludeOrderTags,
                    Type = RelationshipType.ManyToMany,
                    SourceEntityId = orders.Id,
                    TargetEntityId = tags.Id,
                    ConstraintName = "orders_tags",
                }
            );
        }

        foreach (var query in orderQueries)
        {
            query.EntityId = orders.Id;
            diagram.Queries.Add(query);
        }

        foreach (var query in customerQueries ?? [])
        {
            query.EntityId = customers.Id;
            diagram.Queries.Add(query);
        }

        return diagram;
    }

    /// <summary>
    /// 主キーが 1 列でない表を足す：order_items（複合主キー (order_id, item_no) の 1 対多の子）・order_extras（複合主キーの 1 対 1 の子）・
    /// order_logs（主キーの無い 1 対多の子）・regions（複合主キー＋一意な列 region_code。orders.region_code が参照する親）
    /// </summary>
    private static void QueryInclude_AddKeylessRelated(ErDiagram diagram)
    {
        var orders = diagram.Entities.Single(entity => entity.TableName == "orders");

        Column KeyPart(string name) =>
            new()
            {
                Name = name,
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            };

        Relationship ChildOf(Guid id, Entity child, Column childColumn, string name) =>
            QueryInclude_Relationship(id, orders, child, childColumn, name);

        var itemOrder = KeyPart("order_id");
        var items = new Entity
        {
            TableName = "order_items",
            Columns = { itemOrder, KeyPart("item_no") },
        };
        var extraOrder = KeyPart("order_id");
        var extras = new Entity
        {
            TableName = "order_extras",
            Columns = { extraOrder, KeyPart("extra_no") },
        };
        var logs = new Entity { TableName = "order_logs" };
        var logOrder = QueryInclude_Reference(logs, "order_id", nullable: false);
        var regionCode = new Column
        {
            Name = "region_code",
            DataType = "int",
            IsNullable = false,
        };
        var regions = new Entity
        {
            TableName = "regions",
            Columns = { KeyPart("region_a"), KeyPart("region_b"), regionCode },
            UniqueConstraints = { new UniqueConstraint { ColumnIds = { regionCode.Id } } },
        };
        var orderRegion = QueryInclude_Reference(orders, "region_code", nullable: true);
        diagram.Entities.AddRange([items, extras, logs, regions]);
        diagram.Relationships.Add(
            ChildOf(QueryIncludeOrderItems, items, itemOrder, "FK_order_items_orders")
        );
        var extra = ChildOf(QueryIncludeOrderExtra, extras, extraOrder, "FK_order_extras_orders");
        extra.Type = RelationshipType.OneToOne;
        diagram.Relationships.Add(extra);
        diagram.Relationships.Add(
            ChildOf(QueryIncludeOrderLogs, logs, logOrder, "FK_order_logs_orders")
        );
        diagram.Relationships.Add(
            new Relationship
            {
                Id = QueryIncludeRegionOrders,
                Type = RelationshipType.OneToMany,
                SourceEntityId = regions.Id,
                TargetEntityId = orders.Id,
                ColumnPairs = [new(regionCode.Id, orderRegion.Id)],
                ConstraintName = "FK_orders_regions",
            }
        );
    }

    /// <summary><see cref="QueryInclude_AddKeylessRelated"/> の表が Include に依らず出す診断（Repository を作らない表・複合主キー・EF Core から外す主キーなしの表）</summary>
    private static IReadOnlyList<ExpectedDiagnostic> QueryInclude_KeylessRelatedBaseline =>
        [
            .. new[] { "order_items", "order_extras", "regions" }.Select(table =>
                ExpectedDiagnostic.Warning(nameof(Strings.CodeGen_Warning_CompositeKey), table)
            ),
            .. new[] { "order_items", "order_extras", "order_logs", "regions" }.Select(table =>
                ExpectedDiagnostic.Warning(
                    nameof(Strings.CodeGen_Warning_RepositorySingleKeyOnly),
                    table
                )
            ),
            ExpectedDiagnostic.Warning(
                nameof(Strings.CodeGen_Warning_EfCoreKeylessTableExcluded),
                "order_logs"
            ),
            // 主キーが 1 列でない子（複合主キー・主キーなし）は orders の参照の事前チェックが数えない
            .. new[] { "order_items", "order_extras", "order_logs" }.Select(table =>
                ExpectedDiagnostic.Warning(
                    nameof(Strings.CodeGen_Warning_ReferenceCheckChildWithoutSingleKey),
                    $"orders → {table} (FK_{table}_orders)",
                    table,
                    "orders"
                )
            ),
        ];

    private static Entity QueryInclude_Table(string name, string key)
    {
        var table = new Entity { TableName = name };
        table.Columns.Add(
            new Column
            {
                Name = key,
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        return table;
    }

    private static Column QueryInclude_Reference(Entity table, string name, bool nullable)
    {
        var column = new Column
        {
            Name = name,
            DataType = "int",
            IsForeignKey = true,
            IsNullable = nullable,
        };
        table.Columns.Add(column);
        return column;
    }

    private static Relationship QueryInclude_Relationship(
        Guid id,
        Entity parent,
        Entity child,
        Column childColumn,
        string name
    ) =>
        new()
        {
            Id = id,
            Type = RelationshipType.OneToMany,
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            ColumnPairs = [new(parent.Columns[0].Id, childColumn.Id)],
            ConstraintName = name,
        };

    /// <summary>
    /// <c>RemoteJson.WithParentReferences</c> は親参照（<c>OrderEntity.Customer</c>）を書いて読み戻せ、<c>RemoteJson.Options</c> は
    /// 書かず読まない。親参照のほか（列挙の RowState・列）の書き方は 2 つの設定で同じ。親と子が互いを指しても投げない
    /// </summary>
    private static ExecCheck QueryInclude_WithParentReferencesCheck(bool valueObjects) =>
        new(
            valueObjects
                ? "remote-json-with-parent-references-value-objects"
                : "remote-json-with-parent-references",
            assembly =>
            {
                var problems = new List<string>();
                var remoteJson = ProbeKit.Type(assembly, "RemoteJson");
                var options = (JsonSerializerOptions)ProbeKit.GetStatic(remoteJson, "Options")!;
                var withParents = (JsonSerializerOptions)
                    ProbeKit.GetStatic(remoteJson, "WithParentReferences")!;
                var orderType = ProbeKit.Type(assembly, "OrderEntity");
                var customerType = ProbeKit.Type(assembly, "CustomerEntity");
                var customer = ProbeKit.Create(customerType);
                QueryInclude_SetKey(customer, "CustomerId", 7);
                var order = ProbeKit.Create(orderType);
                QueryInclude_SetKey(order, "OrderId", 1);
                QueryInclude_SetKey(order, "CustomerId", 7);
                ProbeKit.Set(order, "Customer", customer);

                var plain = JsonNode
                    .Parse(JsonSerializer.Serialize(order, orderType, options))!
                    .AsObject();
                var carried = JsonNode
                    .Parse(JsonSerializer.Serialize(order, orderType, withParents))!
                    .AsObject();

                if (QueryInclude_Find(plain, "Customer") is not null)
                {
                    problems.Add($"RemoteJson.Options が親参照を書いた：{plain.ToJsonString()}");
                }

                if (QueryInclude_Find(carried, "Customer") is not JsonObject parent)
                {
                    problems.Add(
                        $"RemoteJson.WithParentReferences が親参照を書かなかった：{carried.ToJsonString()}"
                    );
                    return problems;
                }

                if (QueryInclude_Find(parent, "CustomerId")?.ToJsonString() is not "7")
                {
                    problems.Add($"親参照の中身が親の列でない：{parent.ToJsonString()}");
                }

                // 親参照のほかは同じ書き方（列挙・列の変換器を共有する）
                carried.Remove(
                    carried
                        .First(pair =>
                            string.Equals(pair.Key, "Customer", StringComparison.OrdinalIgnoreCase)
                        )
                        .Key
                );

                if (carried.ToJsonString() != plain.ToJsonString())
                {
                    problems.Add(
                        $"親参照のほかの書き方が食い違う：{carried.ToJsonString()} と {plain.ToJsonString()}"
                    );
                }

                var json = JsonSerializer.Serialize(order, orderType, withParents);
                var read = JsonSerializer.Deserialize(json, orderType, withParents)!;

                if (ProbeKit.Get(read, "Customer") is not { } readParent)
                {
                    problems.Add($"RemoteJson.WithParentReferences が親参照を読まなかった：{json}");
                }
                else if (
                    ProbeKit.Get(readParent, "CustomerId")?.ToString()
                    != ProbeKit.Get(customer, "CustomerId")?.ToString()
                )
                {
                    problems.Add($"読んだ親のキーが違う：{json}");
                }

                if (
                    ProbeKit.Get(JsonSerializer.Deserialize(json, orderType, options)!, "Customer")
                    is not null
                )
                {
                    problems.Add($"RemoteJson.Options が親参照を読んだ：{json}");
                }

                // 読んでいない（null の）親参照は書かない（子の一覧の行が空の親参照を運ばない）
                var orphan = ProbeKit.Create(orderType);
                QueryInclude_SetKey(orphan, "OrderId", 2);
                QueryInclude_SetKey(orphan, "CustomerId", 7);
                var orphanJson = JsonNode
                    .Parse(JsonSerializer.Serialize(orphan, orderType, withParents))!
                    .AsObject();

                if (
                    QueryInclude_Find(orphanJson, "Customer") is not null
                    || orphanJson.Any(pair =>
                        string.Equals(pair.Key, "Customer", StringComparison.OrdinalIgnoreCase)
                        && pair.Value is null
                    )
                )
                {
                    problems.Add($"読んでいない親参照を書いた：{orphanJson.ToJsonString()}");
                }

                // 親の子の一覧が子を指しても（循環）投げない
                ProbeKit.Call(ProbeKit.Get(customer, "Orders")!, "Add", order);

                try
                {
                    JsonSerializer.Serialize(order, orderType, withParents);
                }
                catch (JsonException ex)
                {
                    problems.Add($"循環で投げた：{ex.Message}");
                }

                return problems;
            }
        );

    /// <summary>キーの列に整数を入れる（値オブジェクトなら型の <c>Create</c> を通す）</summary>
    private static void QueryInclude_SetKey(object entity, string property, int value)
    {
        var type = entity.GetType().GetProperty(property)!.PropertyType;
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        ProbeKit.Set(
            entity,
            property,
            underlying == typeof(int) ? value : ProbeKit.CallStatic(underlying, "Create", value)
        );
    }

    /// <summary>JSON のオブジェクトから名前（大文字小文字を区別しない）でプロパティを引く</summary>
    private static JsonNode? QueryInclude_Find(JsonObject json, string name) =>
        json.FirstOrDefault(pair =>
            string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)
        ).Value;
}
