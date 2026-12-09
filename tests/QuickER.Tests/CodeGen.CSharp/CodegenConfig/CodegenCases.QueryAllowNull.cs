using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：名前付きクエリの null を許すパラメータ（<see cref="QueryParameter.AllowNull"/>）。生 SQL・手動実装のクエリで、
/// 印のあるパラメータは生成メソッドの引数を null 許容の型（値型は T?）にし、リモートの要求の record では既定値 null で後ろに並べて
/// <c>Required</c> で包まず、説明書では null を許す。簡易 DSL とリストの印は規則の違反として Error
/// </summary>
/// <remarks>
/// null を受けたときの答え（生 SQL の <c>(@p IS NULL OR ...)</c>）は実 DB の生 SQL の表（<c>NamedQueryRawSqlRows</c> の <c>raw-sql-allow-null-*</c>）が見る。
/// 保存の前の規則の判定は <c>QueryToolGenerationRuleTests</c> と <c>ToolScenarioRows</c> が、ここの diag の行が生成の入口を見る。
/// </remarks>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> QueryAllowNullRows() =>
        [
            // ===== 形：印のあるパラメータは null 許容の型、印の無いパラメータは今のまま =====
            new ScenarioRow<CodegenCase>(
                "text-query-allow-null-contract-type",
                null,
                "生 SQL・手動実装のクエリの印のあるパラメータは null 許容の型（値型は T?・参照型は ?）になり、印の無いパラメータと印の無いクエリの型は変わらない",
                new CodegenCase(
                    () => QueryAllowNull_Diagram(),
                    QueryAllowNull_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([]),
                    Compile: true,
                    ExtraSources: [QueryAllowNull_ManualSource()],
                    Code:
                    [
                        Member(
                            "IOrderRepository",
                            "ListBySqlAllowNullAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListBySqlAllowNullAsync(int minId, string keyword, decimal? maxAmount, string? memo, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "CountByHandAllowNullAsync",
                            "Task<int> CountByHandAllowNullAsync(int? since, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                        Member(
                            "IOrderRepository",
                            "ListPlainAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListPlainAsync(int minId, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                    ]
                )
            ),
            // ===== コンパイル：値オブジェクト（列で型の決まる参照型のパラメータ）・リモートと OpenAPI =====
            QueryAllowNullCompileRow(
                "compile-query-allow-null-value-objects",
                QueryAllowNull_Options() with
                {
                    GenerateValueObjects = true,
                }
            ),
            QueryAllowNullCompileRow(
                "compile-query-allow-null-remote-openapi",
                QueryAllowNull_Options() with
                {
                    GenerateRemoteServices = true,
                    GenerateOpenApi = true,
                },
                openApi3: true
            ),
            QueryAllowNullCompileRow(
                "compile-query-allow-null-remote-openapi-value-objects",
                QueryAllowNull_Options() with
                {
                    GenerateRemoteServices = true,
                    GenerateOpenApi = true,
                    GenerateValueObjects = true,
                },
                openApi3: true
            ),
            // ===== リモート：サーバーは印のあるパラメータを Required で包まない =====
            new ScenarioRow<CodegenCase>(
                "code-query-allow-null-remote-server-does-not-require",
                null,
                "サーバーの要求の record は印のあるパラメータを null 許容の型で後ろに並べて既定値 null を持ち（本文で省ける）、ハンドラは印の無い参照型だけを Required で包む",
                new CodegenCase(
                    () => QueryAllowNull_Diagram(),
                    QueryAllowNull_Options() with
                    {
                        GenerateRemoteServices = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([]),
                    Code:
                    [
                        Member(
                            "Order_ListBySqlAllowNullRequest",
                            ".ctor",
                            "Order_ListBySqlAllowNullRequest(int MinId, string Keyword, decimal? MaxAmount = null, string? Memo = null)"
                        ),
                        Member(
                            "Order_CountByHandAllowNullRequest",
                            ".ctor",
                            "Order_CountByHandAllowNullRequest(int? Since = null)"
                        ),
                        Calls(
                            "GeneratedRemoteEndpoints",
                            "MapOrderEndpoints",
                            "RemoteServerEngine.Required",
                            count: 1
                        ),
                        CallArguments(
                            "GeneratedRemoteEndpoints",
                            "MapOrderEndpoints",
                            "RemoteServerEngine.Required",
                            ["Keyword", "\"Keyword\""]
                        ),
                    ]
                )
            ),
            // ===== OpenAPI：印のあるプロパティは null を許し、印の無いプロパティは許さない =====
            new ScenarioRow<CodegenCase>(
                "exec-query-allow-null-openapi-nullable",
                null,
                "説明書の要求の本文で、null を許すパラメータのプロパティは null を許し、印の無いパラメータのプロパティは null を許さない",
                new CodegenCase(
                    () => QueryAllowNull_Diagram(withManual: false),
                    QueryAllowNull_Options() with
                    {
                        GenerateRemoteServices = true,
                        GenerateOpenApi = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([]),
                    Exec:
                    [
                        QueryOptional_OpenApiNullability(
                            "query-allow-null-openapi-nullable",
                            "Order_ListBySqlAllowNull",
                            [
                                ("MinId", false),
                                ("Keyword", false),
                                ("MaxAmount", true),
                                ("Memo", true),
                            ]
                        ),
                    ]
                )
            ),
            // ===== 規則の違反：簡易 DSL とリストの印は Error =====
            new ScenarioRow<CodegenCase>(
                "diag-query-allow-null-on-dsl-is-error",
                null,
                "簡易 DSL のクエリのパラメータの null を許す印は規則の違反として Error（省略の印と一緒でも、null を許す印の違反を 1 件だけ出す）",
                new CodegenCase(
                    () =>
                        QueryOptional_DiagramWith(
                            QueryAllowNull_Flag(
                                QueryOptional_Query(
                                    "ListByDsl",
                                    QueryReturnShape.List,
                                    "amount >= @minAmount",
                                    QueryOptional_Param("minAmount", "decimal(12,2)")
                                )
                            ),
                            QueryAllowNull_Flag(
                                QueryOptional_Query(
                                    "ListByDslOmittable",
                                    QueryReturnShape.List,
                                    "amount >= @minAmount",
                                    QueryOptional_Param(
                                        "minAmount",
                                        "decimal(12,2)",
                                        QueryParameterOmission.WhenNull
                                    )
                                )
                            )
                        ),
                    QueryAllowNull_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.Error(
                            nameof(Strings.CodeGen_Query_AllowNullRequiresSqlOrManual),
                            "ListByDsl",
                            "minAmount"
                        ),
                        ExpectedDiagnostic.Error(
                            nameof(Strings.CodeGen_Query_AllowNullRequiresSqlOrManual),
                            "ListByDslOmittable",
                            "minAmount"
                        ),
                    ])
                )
            ),
            new ScenarioRow<CodegenCase>(
                "diag-query-allow-null-on-list-is-error",
                null,
                "生 SQL・手動実装のクエリのリストのパラメータの null を許す印は規則の違反として Error（生 SQL の束縛が null のリストを判定できない）",
                new CodegenCase(
                    () =>
                        QueryOptional_DiagramWith(
                            new QueryDefinition
                            {
                                Name = "ListBySqlIds",
                                Returns = QueryReturnShape.List,
                                Implementation = QueryImplementationKind.Sql,
                                Sql =
                                {
                                    ["sqlserver"] =
                                        "SELECT * FROM [orders] WHERE [order_id] IN (@ids)",
                                },
                                Parameters = { QueryAllowNull_Param("ids", "int32", isList: true) },
                            },
                            new QueryDefinition
                            {
                                Name = "ListByHandIds",
                                Returns = QueryReturnShape.List,
                                Implementation = QueryImplementationKind.Manual,
                                Parameters = { QueryAllowNull_Param("ids", "int32", isList: true) },
                            }
                        ),
                    QueryAllowNull_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.Error(
                            nameof(Strings.CodeGen_Query_AllowNullOnList),
                            "ListBySqlIds",
                            "ids"
                        ),
                        ExpectedDiagnostic.Error(
                            nameof(Strings.CodeGen_Query_AllowNullOnList),
                            "ListByHandIds",
                            "ids"
                        ),
                    ])
                )
            ),
        ];

    /// <summary>コンパイルの行（null を許すパラメータの図が、この構成で診断なしに警告 0 でコンパイルできる）</summary>
    private static ScenarioRow<CodegenCase> QueryAllowNullCompileRow(
        string id,
        CodeGenerationOptions options,
        bool openApi3 = false
    ) =>
        new(
            id,
            null,
            $"null を許すパラメータのクエリを持つ図が、この構成で診断なしにコンパイルできる（{id}）",
            new CodegenCase(
                () => QueryAllowNull_Diagram(),
                options,
                DialectNames.SqlServer,
                DiagnosticExpectation.Exact([]),
                Compile: true,
                ExtraSources: [QueryAllowNull_ManualSource()],
                CompileWithOpenApi3: openApi3
            )
        );

    /// <summary>QuickER 版 Repository（SQL Server）だけ（生 SQL を持たない実装先は手動実装になるので EF Core・インメモリを外す）</summary>
    private static CodeGenerationOptions QueryAllowNull_Options() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            IncludeDataAnnotations = true,
        };

    private static QueryParameter QueryAllowNull_Param(
        string name,
        string type,
        bool isList = false
    ) =>
        new()
        {
            Name = name,
            Type = type,
            IsList = isList,
            AllowNull = true,
        };

    /// <summary>クエリのパラメータ全部に null を許す印を付ける</summary>
    private static QueryDefinition QueryAllowNull_Flag(QueryDefinition query)
    {
        foreach (var parameter in query.Parameters)
        {
            parameter.AllowNull = true;
        }

        return query;
    }

    /// <summary>
    /// 形の図：生 SQL の一覧（印の無い値型・印の無い参照型・印のある値型・列で型の決まる印のある参照型）と、
    /// 手動実装の件数（印のある値型。<paramref name="withManual"/> のときだけ）、印の無い対照のクエリ ListPlain
    /// </summary>
    /// <param name="withManual">手動実装のクエリを置くか（手動実装を一緒にコンパイルしない検査は外す）</param>
    private static ErDiagram QueryAllowNull_Diagram(bool withManual = true)
    {
        var (diagram, orders) = QueryOptional_Tables(withCustomer: false);
        var memo = orders.Columns.Single(c => c.Name == "memo");

        foreach (
            var query in new[]
            {
                new QueryDefinition
                {
                    Name = "ListBySqlAllowNull",
                    Returns = QueryReturnShape.List,
                    Implementation = QueryImplementationKind.Sql,
                    Sql =
                    {
                        ["sqlserver"] =
                            "SELECT * FROM [orders] WHERE [order_id] >= @minId AND [memo] <> @keyword"
                            + " AND (@maxAmount IS NULL OR [amount] <= @maxAmount) AND (@memo IS NULL OR [memo] = @memo)",
                    },
                    Parameters =
                    {
                        QueryOptional_Param("minId", "int32"),
                        QueryOptional_Param("keyword", "string(50)"),
                        QueryAllowNull_Param("maxAmount", "decimal(12,2)"),
                        new QueryParameter
                        {
                            Name = "memo",
                            SourceColumnId = memo.Id,
                            AllowNull = true,
                        },
                    },
                },
                new QueryDefinition
                {
                    Name = "CountByHandAllowNull",
                    Returns = QueryReturnShape.Count,
                    Implementation = QueryImplementationKind.Manual,
                    Parameters = { QueryAllowNull_Param("since", "int32") },
                },
                QueryOptional_Query(
                    "ListPlain",
                    QueryReturnShape.List,
                    "order_id >= @minId",
                    QueryOptional_Param("minId", "int32")
                ),
            }
        )
        {
            if (!withManual && query.Implementation == QueryImplementationKind.Manual)
            {
                continue;
            }

            query.EntityId = orders.Id;
            diagram.Queries.Add(query);
        }

        return diagram;
    }

    /// <summary>手動実装のクエリ CountByHandAllowNull を、QuickER 版の Repository へ利用者が書く実装</summary>
    private static GeneratedFile QueryAllowNull_ManualSource() =>
        new()
        {
            FileName = "Manual.OrderRepository.cs",
            Content = """
                namespace Test.Ns
                {
                    partial class OrderRepository
                    {
                        /// <summary>Hand-written implementation of the named query.</summary>
                        /// <param name="since">The lower bound, or null for no bound.</param>
                        /// <param name="cancellationToken">The cancellation token.</param>
                        /// <returns>Zero for null, otherwise the bound.</returns>
                        public global::System.Threading.Tasks.Task<int> CountByHandAllowNullAsync(
                            int? since,
                            global::System.Threading.CancellationToken cancellationToken = default
                        ) => global::System.Threading.Tasks.Task.FromResult(since ?? 0);
                    }
                }
                """,
        };
}
