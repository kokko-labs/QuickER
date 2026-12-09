using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：名前付きクエリの集約をまとめて読む印（<see cref="QueryDefinition.IncludeGraph"/>）。使える形では 3 つの実装先の本体が
/// <c>this.Query().IncludeGraph()</c> の後ろに Include を並べ、使えない形は Warning で印だけを外す。印だけのクエリは親参照を運ばないので、
/// リモートは <c>RemoteJson.WithParentReferences</c> を渡さない
/// </summary>
/// <remarks>
/// 判定の正本は <see cref="QueryIncludeRules"/>（形の判定は Include と共有）。図は <c>CodegenCases.QueryIncludes</c> の部品を使う。
/// 実行時の答えは実装先どうしの一致のエンジン（<c>named-query-include-graph-*</c>）が見る。
/// 呼び出しの順（<see cref="CallOrder"/>）は構文木の前順で数えるので、鎖は外側の呼び出し（終端）から内側（<c>Query()</c>）へ並ぶ。
/// </remarks>
internal static partial class CodegenCases
{
    /// <summary>生成メソッドの XmlDoc の summary に足す英文の先頭</summary>
    private const string QueryIncludeGraph_SummaryFragment =
        "Also loads the aggregate that graph save writes (IncludeGraph)";

    private static IEnumerable<ScenarioRow<CodegenCase>> QueryIncludeGraphRows() =>
        [
            // ===== 本体：3 つの実装先で IncludeGraph() が Include の前に 1 回だけ出る =====
            QueryIncludeGraphCodeRow(
                "text-query-include-graph-list-before-include",
                "印のある一覧のクエリは this.Query().IncludeGraph().Include(親参照).Where(…) の 1 本の鎖になり、XmlDoc の summary に IncludeGraph の英文が付く（印の無いクエリには付かない）",
                [
                    .. QueryInclude_OrderRepositories.SelectMany(repository =>
                        new[]
                        {
                            CallOrder(
                                repository,
                                "ListWithGraphAsync",
                                ["ToListAsync", "Where", "Include", "IncludeGraph", "Query"]
                            ),
                            Calls(repository, "ListWithGraphAsync", "IncludeGraph", count: 1),
                            Calls(repository, "ListPlainAsync", "IncludeGraph", count: 0),
                        }
                    ),
                    XmlDocFragment(
                        "IOrderRepository",
                        "ListWithGraphAsync",
                        "summary",
                        QueryIncludeGraph_SummaryFragment
                    ),
                    XmlDocFragment(
                        "IOrderRepository",
                        "ListPlainAsync",
                        "summary",
                        QueryIncludeGraph_SummaryFragment,
                        present: false
                    ),
                ]
            ),
            QueryIncludeGraphCodeRow(
                "text-query-include-graph-single-without-include",
                "Include の無い単一のクエリの印は this.Query().IncludeGraph().Where(…).FirstOrDefaultAsync() になり、Include は出ない",
                [
                    .. QueryInclude_OrderRepositories.SelectMany(repository =>
                        new[]
                        {
                            CallOrder(
                                repository,
                                "FindWithGraphAsync",
                                ["FirstOrDefaultAsync", "Where", "IncludeGraph", "Query"]
                            ),
                            Calls(repository, "FindWithGraphAsync", "Include", count: 0),
                        }
                    ),
                    XmlDocFragment(
                        "IOrderRepository",
                        "FindWithGraphAsync",
                        "summary",
                        QueryIncludeGraph_SummaryFragment
                    ),
                ]
            ),
            QueryIncludeGraphCodeRow(
                "text-query-include-graph-optional-final-chain",
                "省略できるパラメータのクエリは var query = this.Query(); に if で項を足し、IncludeGraph() と Include は最後の鎖（query.IncludeGraph().Include(…)）に置く",
                [
                    .. QueryInclude_OrderRepositories.Select(repository =>
                        CallOrder(
                            repository,
                            "ListWithGraphOptionalAsync",
                            ["Query", "Where", "ToListAsync", "Include", "IncludeGraph"]
                        )
                    ),
                ]
            ),
            QueryIncludeGraphCodeRow(
                "code-query-include-graph-parent-table-across-implementations",
                "親の表（customers）の印のある一覧のクエリも、3 つの実装先の本体に IncludeGraph() がちょうど 1 回出る",
                [
                    .. new[]
                    {
                        "CustomerRepository",
                        "EfCoreCustomerRepository",
                        "InMemoryCustomerRepository",
                    }.SelectMany(repository =>
                        new[]
                        {
                            Calls(repository, "ListWithGraphAsync", "IncludeGraph", count: 1),
                            Calls(repository, "ListWithGraphAsync", "Include", count: 0),
                        }
                    ),
                ]
            ),
            // ===== リモート：印だけのクエリは親参照を運ばない =====
            new ScenarioRow<CodegenCase>(
                "code-query-include-graph-remote-parent-reference-options-follow-includes",
                null,
                "印だけのクエリはクライアントもサーバーも RemoteJson.WithParentReferences を渡さず（親参照を読まない）、印と Include のあるクエリだけが渡す",
                new CodegenCase(
                    QueryIncludeGraph_Diagram,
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
                            "FindWithGraphAsync",
                            "InvokeNullableAsync",
                            ["\"FindWithGraph\"", "?", "cancellationToken"]
                        ),
                        CallArguments(
                            "HttpOrderRemoteRepository",
                            "ListWithGraphAsync",
                            "InvokeAsync",
                            [
                                "\"ListWithGraph\"",
                                "?",
                                "RemoteJson.WithParentReferences",
                                "cancellationToken",
                            ]
                        ),
                        CallArguments(
                            "HttpCustomerRemoteRepository",
                            "ListWithGraphAsync",
                            "InvokeAsync",
                            ["\"ListWithGraph\"", "?", "cancellationToken"]
                        ),
                        // サーバーは印と Include のある 2 本（ListWithGraph・ListWithGraphOptional）だけ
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
                            count: 0
                        ),
                    ]
                )
            ),
            // ===== 診断：使えない形は印だけを外す =====
            new ScenarioRow<CodegenCase>(
                "diag-query-include-graph-unsupported-shape",
                null,
                "数を返すクエリの印は Warning でクエリを名指しして外し（Include は従来どおり別の Warning で外す）、本体に IncludeGraph() が出ず、コンパイルできる",
                new CodegenCase(
                    () =>
                        QueryInclude_Diagram(
                            includeTags: false,
                            orderQueries:
                            [
                                new QueryDefinition
                                {
                                    Name = "CountWithGraph",
                                    Returns = QueryReturnShape.Count,
                                    IncludeGraph = true,
                                    Includes = { QueryInclude_Parent(QueryIncludeCustomerOrders) },
                                },
                            ]
                        ),
                    QueryInclude_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.Warning(
                            nameof(Strings.CodeGen_Query_IncludeGraphUnsupportedShape),
                            "CountWithGraph"
                        ),
                        ExpectedDiagnostic.Warning(
                            nameof(Strings.CodeGen_Query_IncludeUnsupportedShape),
                            "CountWithGraph",
                            "1"
                        ),
                        .. QueryInclude_Baseline(valueObjects: false),
                    ]),
                    Compile: true,
                    Code:
                    [
                        .. QueryInclude_OrderRepositories.Select(repository =>
                            Calls(repository, "CountWithGraphAsync", "IncludeGraph", count: 0)
                        ),
                        XmlDocFragment(
                            "IOrderRepository",
                            "CountWithGraphAsync",
                            "summary",
                            QueryIncludeGraph_SummaryFragment,
                            present: false
                        ),
                    ]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "diag-query-include-graph-unsupported-implementation",
                null,
                "手動実装の一覧のクエリの印も Warning でクエリを名指しして外す（形の判定は戻り形と実装方式の両方を見る）",
                new CodegenCase(
                    () =>
                        QueryInclude_Diagram(
                            includeTags: false,
                            orderQueries:
                            [
                                new QueryDefinition
                                {
                                    Name = "ListManualWithGraph",
                                    Returns = QueryReturnShape.List,
                                    Implementation = QueryImplementationKind.Manual,
                                    IncludeGraph = true,
                                },
                            ]
                        ),
                    QueryInclude_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.Warning(
                            nameof(Strings.CodeGen_Query_IncludeGraphUnsupportedShape),
                            "ListManualWithGraph"
                        ),
                        .. QueryInclude_Baseline(valueObjects: false),
                    ]),
                    Code:
                    [
                        XmlDocFragment(
                            "IOrderRepository",
                            "ListManualWithGraphAsync",
                            "summary",
                            QueryIncludeGraph_SummaryFragment,
                            present: false
                        ),
                    ]
                )
            ),
            // ===== コンパイル：構成ごと（IncludeGraph の拡張メソッドは契約の名前空間にあり、実装先の名前空間から見える） =====
            QueryIncludeGraphCompileRow(
                "compile-query-include-graph-value-objects",
                QueryInclude_Options() with
                {
                    GenerateValueObjects = true,
                }
            ),
            QueryIncludeGraphCompileRow(
                "compile-query-include-graph-runtime-packages",
                QueryInclude_Options() with
                {
                    UseRuntimePackages = true,
                    SplitFilesByCategory = true,
                }
            ),
            QueryIncludeGraphCompileRow(
                "compile-query-include-graph-layered",
                QueryInclude_Options() with
                {
                    LayeredOutput = true,
                }
            ),
            QueryIncludeGraphCompileRow(
                "compile-query-include-graph-multitarget",
                QueryInclude_Options() with
                {
                    GenerateEfCoreRepositories = false,
                    RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                }
            ),
            QueryIncludeGraphCompileRow(
                "compile-query-include-graph-remote-openapi",
                QueryInclude_Options() with
                {
                    GenerateEfCoreRepositories = false,
                    GenerateRemoteServices = true,
                    GenerateOpenApi = true,
                    GenerateValueObjects = true,
                },
                openApi3: true
            ),
        ];

    /// <summary>本体の行（印の図・既定の構成で、診断が形の図と同じでコンパイルできる）</summary>
    private static ScenarioRow<CodegenCase> QueryIncludeGraphCodeRow(
        string id,
        string description,
        IReadOnlyList<CodeRule> code
    ) =>
        new(
            id,
            null,
            description,
            new CodegenCase(
                QueryIncludeGraph_Diagram,
                QueryInclude_Options(),
                DialectNames.SqlServer,
                DiagnosticExpectation.Exact(QueryInclude_Baseline(valueObjects: false)),
                Compile: true,
                Code: code
            )
        );

    /// <summary>コンパイルの行（印の図が、この構成で形の図と同じ診断だけでコンパイルできる）</summary>
    private static ScenarioRow<CodegenCase> QueryIncludeGraphCompileRow(
        string id,
        CodeGenerationOptions options,
        bool openApi3 = false
    ) =>
        new(
            id,
            null,
            $"IncludeGraph の印のクエリを持つ図が、この構成で診断なしにコンパイルできる（{id}）",
            new CodegenCase(
                QueryIncludeGraph_Diagram,
                options,
                DialectNames.SqlServer,
                DiagnosticExpectation.Exact(QueryInclude_Baseline(options.GenerateValueObjects)),
                Compile: true,
                CompileWithOpenApi3: openApi3
            )
        );

    /// <summary>
    /// 印の図：orders に印と親参照の Include の一覧・印だけの単一・印と Include の省略できるパラメータの一覧・印の無い一覧、
    /// customers に印だけの一覧（子の orders から孫の order_lines・order_notes まで辿る）
    /// </summary>
    private static ErDiagram QueryIncludeGraph_Diagram()
    {
        var listWithGraph = QueryInclude_List(
            "ListWithGraph",
            QueryInclude_Parent(QueryIncludeCustomerOrders)
        );
        listWithGraph.IncludeGraph = true;
        var optional = QueryInclude_List(
            "ListWithGraphOptional",
            QueryInclude_Parent(QueryIncludeCustomerOrders)
        );
        optional.IncludeGraph = true;
        optional.Parameters[0].OmitWhen = QueryParameterOmission.WhenNull;
        return QueryInclude_Diagram(
            includeTags: false,
            orderQueries:
            [
                listWithGraph,
                new QueryDefinition
                {
                    Name = "FindWithGraph",
                    Returns = QueryReturnShape.Single,
                    IncludeGraph = true,
                    Parameters =
                    {
                        new QueryParameter { Name = "orderId", Type = "int32" },
                    },
                    Condition = "order_id = @orderId",
                },
                optional,
                QueryInclude_List("ListPlain"),
            ],
            customerQueries:
            [
                new QueryDefinition
                {
                    Name = "ListWithGraph",
                    Returns = QueryReturnShape.List,
                    IncludeGraph = true,
                    Parameters =
                    {
                        new QueryParameter { Name = "minId", Type = "int32" },
                    },
                    Condition = "customer_id >= @minId",
                },
            ]
        );
    }
}
