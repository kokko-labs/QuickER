using System.Collections;
using System.Reflection;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：名前付きクエリの省略できるパラメータ（<see cref="QueryParameter.OmitWhen"/>）。印のあるパラメータは null 許容の型になり、
/// その項はパラメータごとの if で値があるときだけ足す。印のあるクエリはクエリを局所変数に置いて Where を全部足した後に Include・並び・
/// ページング・終端を書き、印の無いクエリは今の 1 本の鎖（Include が Where の前）のまま
/// </summary>
/// <remarks>
/// 配置の規則（最も外側の AND の項と、項になっている OR 群の選択肢）は <c>QueryConditionParserTests</c> と <c>ToolScenarioRows.Query.Rejections</c> が保存の判定を、
/// ここの diag の行が生成の入口を見る。実行時の答え（4 つの実装先とリモート・実 DB）は DSL の総当たりと実装先どうしの一致のエンジンが見る。
/// 呼び出しの順（<see cref="CallOrder"/>）は構文木の前順で数えるので、鎖は外側の呼び出し（終端）から内側（<c>Query()</c>）へ並ぶ。
/// </remarks>
internal static partial class CodegenCases
{
    private static Guid QueryOptionalCustomerOrders => new("c7200000-0000-0000-0000-000000000001");

    /// <summary>表 Order の 3 つの実装先の Repository（QuickER 版 SQL Server・EF Core・インメモリ）</summary>
    private static IReadOnlyList<string> QueryOptional_OrderRepositories =>
        ["OrderRepository", "EfCoreOrderRepository", "InMemoryOrderRepository"];

    private static IEnumerable<ScenarioRow<CodegenCase>> QueryOptionalRows() =>
        [
            // ===== 形：印のあるクエリ × Include あり／なしと、印の無いクエリ × Include =====
            QueryOptionalCodeRow(
                "text-query-optional-include-list",
                "印のあるパラメータは null 許容の型（値型は T?・リストと文字列は ?）になり、印の無い項は var query = this.Query().Where(…)、"
                    + "印のある項はパラメータごとの if（同じパラメータの 2 つの項は同じ if）で足し、Include・並び・ページング・終端は最後の鎖に置く",
                [
                    Member(
                        "IOrderRepository",
                        "ListFilteredAsync",
                        "Task<IReadOnlyList<OrderEntity>> ListFilteredAsync(int minId, decimal? minAmount, IReadOnlyList<int>? customerIds, "
                            + "string? keyword, string? memoExact, int take, int skip = 0, "
                            + QueryOptional_Cancellation
                            + ")"
                    ),
                    .. QueryOptional_OrderRepositories.SelectMany(repository =>
                        new[]
                        {
                            CallOrder(
                                repository,
                                "ListFilteredAsync",
                                [
                                    "Where",
                                    "Query",
                                    "Where",
                                    "Where",
                                    "Where",
                                    "Where",
                                    "Take",
                                    "Skip",
                                    "OrderByDescending",
                                    "Include",
                                ]
                            ),
                            // 印の無い項 1 つ＋印のあるパラメータ 4 つ（minAmount の 2 つの項は 1 つの if）
                            Calls(repository, "ListFilteredAsync", "Where", count: 5),
                        }
                    ),
                ]
            ),
            QueryOptionalCodeRow(
                "text-query-optional-no-include",
                "全部の項が印つきで Include の無いクエリは var query = this.Query();（Where なし）から始め、if で項を足して最後の鎖で終端を呼ぶ",
                [
                    Member(
                        "IOrderRepository",
                        "CountFilteredAsync",
                        "Task<int> CountFilteredAsync(decimal? minAmount, IReadOnlyList<int>? customerIds, "
                            + QueryOptional_Cancellation
                            + ")"
                    ),
                    .. QueryOptional_OrderRepositories.Select(repository =>
                        CallOrder(
                            repository,
                            "CountFilteredAsync",
                            ["Query", "Where", "Where", "CountAsync"]
                        )
                    ),
                ]
            ),
            QueryOptionalCodeRow(
                "text-query-optional-absent-unchanged",
                "印の無いクエリは今の 1 本の鎖のまま（Include が Query() の直後・Where の前）で、印を付けても項に使わないパラメータは型だけが null 許容になる",
                [
                    .. QueryOptional_OrderRepositories.SelectMany(repository =>
                        new[]
                        {
                            CallOrder(
                                repository,
                                "ListPlainAsync",
                                ["ToListAsync", "Where", "Include", "Query"]
                            ),
                            CallOrder(
                                repository,
                                "ListUnusedFlagAsync",
                                ["ToListAsync", "Where", "Query"]
                            ),
                        }
                    ),
                    Member(
                        "IOrderRepository",
                        "ListUnusedFlagAsync",
                        "Task<IReadOnlyList<OrderEntity>> ListUnusedFlagAsync(int minId, int? extra, "
                            + QueryOptional_Cancellation
                            + ")"
                    ),
                ]
            ),
            QueryOptionalCodeRow(
                "text-query-optional-single-include",
                "全部の項が印つき × Include × 単一：Where の後に Include して FirstOrDefaultAsync",
                [
                    Member(
                        "IOrderRepository",
                        "FindFirstByPrefixAsync",
                        "Task<OrderEntity?> FindFirstByPrefixAsync(string? prefix, "
                            + QueryOptional_Cancellation
                            + ")"
                    ),
                    .. QueryOptional_OrderRepositories.Select(repository =>
                        CallOrder(
                            repository,
                            "FindFirstByPrefixAsync",
                            [
                                "Query",
                                "Where",
                                "StartsWith",
                                "FirstOrDefaultAsync",
                                "OrderBy",
                                "Include",
                            ]
                        )
                    ),
                ]
            ),
            QueryOptionalCodeRow(
                "text-query-optional-local-names-avoid-parameters",
                "クエリの変数と値の変数は、引数名（query・minAmountValue）とぶつかると _ を後置する（予約するパラメータ名を増やさない）",
                [
                    .. QueryOptional_OrderRepositories.Select(repository =>
                        CallArguments(
                            repository,
                            "ListNameClashAsync",
                            "Where",
                            ["?"],
                            receiver: "query_",
                            count: 3
                        )
                    ),
                ]
            ),
            // ===== 形：OR 群の選択肢の省略 =====
            QueryOptionalCodeRow(
                "text-query-optional-or-group-list",
                "2 つ以上の印のあるパラメータを選択肢に持つ OR 群は、値のある選択肢だけを拡張メソッド QueryPredicates.OrAlternative で anyOf へ溜めてから 1 つの Where で足し、"
                    + "どの選択肢も同じパラメータを使う OR 群はそのパラメータの if の 1 つの Where（OR で結んだもの）で足す。ブロックは項の順に並ぶ",
                [
                    Member(
                        "IOrderRepository",
                        "ListAnyOfAsync",
                        "Task<IReadOnlyList<OrderEntity>> ListAnyOfAsync(int minId, decimal? minAmount, IReadOnlyList<int>? customerIds, "
                            + "string? keyword, string? prefix, "
                            + QueryOptional_Cancellation
                            + ")"
                    ),
                    .. QueryOptional_OrderRepositories.SelectMany(repository =>
                        new[]
                        {
                            CallOrder(
                                repository,
                                "ListAnyOfAsync",
                                [
                                    "Where",
                                    "Query",
                                    "QueryPredicates.OrAlternative",
                                    "QueryPredicates.OrAlternative",
                                    "QueryPredicates.OrAlternative",
                                    "Where",
                                    "Where",
                                    "StartsWith",
                                    "EndsWith",
                                    "ToListAsync",
                                    "OrderBy",
                                    "Include",
                                ]
                            ),
                            CallArguments(
                                repository,
                                "ListAnyOfAsync",
                                "QueryPredicates.OrAlternative",
                                ["?"],
                                receiver: "anyOf",
                                count: 3
                            ),
                            CallArguments(
                                repository,
                                "ListAnyOfAsync",
                                "Where",
                                ["anyOf"],
                                receiver: "query"
                            ),
                            // 印の無い項 1 つ＋OR 群 1 つ＋prefix の OR 群（同じパラメータ）1 つ
                            Calls(repository, "ListAnyOfAsync", "Where", count: 3),
                        }
                    ),
                ]
            ),
            QueryOptionalCodeRow(
                "text-query-optional-or-group-local-names",
                "OR 群の述語の変数は anyOf・anyOf2 と数え、引数名とぶつかると _ を後置する。同じパラメータを 2 つの OR 群で使うと値の変数も別の名前になる",
                [
                    .. QueryOptional_OrderRepositories.SelectMany(repository =>
                        new[]
                        {
                            CallArguments(
                                repository,
                                "CountAnyOfTwiceAsync",
                                "QueryPredicates.OrAlternative",
                                ["?"],
                                receiver: "anyOf",
                                count: 2
                            ),
                            CallArguments(
                                repository,
                                "CountAnyOfTwiceAsync",
                                "QueryPredicates.OrAlternative",
                                ["?"],
                                receiver: "anyOf2",
                                count: 2
                            ),
                            CallArguments(
                                repository,
                                "CountAnyOfTwiceAsync",
                                "Where",
                                ["anyOf2"],
                                receiver: "query"
                            ),
                            CallArguments(
                                repository,
                                "ListAnyOfNameClashAsync",
                                "QueryPredicates.OrAlternative",
                                ["?"],
                                receiver: "anyOf_",
                                count: 2
                            ),
                            CallArguments(
                                repository,
                                "ListAnyOfNameClashAsync",
                                "Where",
                                ["anyOf_"],
                                receiver: "query"
                            ),
                        }
                    ),
                ]
            ),
            // ===== コンパイル：条件 1 の 4 つの組（全部が印つき × Include × 一覧／単一・Include なし × 件数／射影）を構成ごとに =====
            QueryOptionalCompileRow("compile-query-optional-parameters", QueryOptional_Options()),
            QueryOptionalCompileRow(
                "compile-query-optional-parameters-value-objects",
                QueryOptional_Options() with
                {
                    GenerateValueObjects = true,
                }
            ),
            QueryOptionalCompileRow(
                "compile-query-optional-parameters-remote-openapi",
                QueryOptional_Options() with
                {
                    GenerateEfCoreRepositories = false,
                    GenerateRemoteServices = true,
                    GenerateOpenApi = true,
                },
                openApi3: true
            ),
            QueryOptionalCompileRow(
                "compile-query-optional-parameters-remote-openapi-value-objects",
                QueryOptional_Options() with
                {
                    GenerateEfCoreRepositories = false,
                    GenerateRemoteServices = true,
                    GenerateOpenApi = true,
                    GenerateValueObjects = true,
                },
                openApi3: true
            ),
            QueryOptionalCompileRow(
                "compile-query-optional-parameters-multitarget-sync",
                QueryOptional_Options() with
                {
                    GenerateEfCoreRepositories = false,
                    RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                }
            ),
            // ===== リモート：サーバーは印のあるパラメータを Required で包まない =====
            new ScenarioRow<CodegenCase>(
                "code-query-optional-remote-server-does-not-require",
                null,
                "サーバーの要求の record は印のあるパラメータを null 許容の型で後ろに並べて既定値 null を持ち（本文で省ける）、ハンドラは印の無い参照型だけを Required で包む",
                new CodegenCase(
                    () => QueryOptional_Diagram(withCustomer: true),
                    QueryOptional_Options() with
                    {
                        GenerateEfCoreRepositories = false,
                        GenerateRemoteServices = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([]),
                    Code:
                    [
                        Member(
                            "Order_ListFilteredRequest",
                            ".ctor",
                            "Order_ListFilteredRequest(int MinId, int Take, int Skip, decimal? MinAmount = null, IReadOnlyList<int>? CustomerIds = null, string? Keyword = null, string? MemoExact = null)"
                        ),
                        Member(
                            "Order_ListPlainRequest",
                            ".ctor",
                            "Order_ListPlainRequest(int MinId)"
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
                            ["Memo", "\"Memo\""]
                        ),
                    ]
                )
            ),
            // ===== OpenAPI：印のあるプロパティは null を許し、印の無いプロパティは許さない =====
            new ScenarioRow<CodegenCase>(
                "exec-query-optional-openapi-nullable",
                null,
                "説明書の要求の本文で、印のあるパラメータのプロパティは null を許し、印の無いパラメータのプロパティは null を許さない",
                new CodegenCase(
                    () => QueryOptional_Diagram(withCustomer: true),
                    QueryOptional_Options() with
                    {
                        GenerateEfCoreRepositories = false,
                        GenerateRemoteServices = true,
                        GenerateOpenApi = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([]),
                    Exec:
                    [
                        QueryOptional_OpenApiNullability(
                            "query-optional-openapi-nullable",
                            "Order_ListFiltered",
                            [
                                ("MinId", false),
                                ("MinAmount", true),
                                ("CustomerIds", true),
                                ("Keyword", true),
                                ("MemoExact", true),
                            ]
                        ),
                    ]
                )
            ),
            // ===== SQLite の実行：null・空文字列・空のリスト・値の答え =====
            new ScenarioRow<CodegenCase>(
                "exec-query-optional-sqlite-answers",
                null,
                "SQLite の QuickER 版で、null は項を外し、「空」の印の空文字列も外し、空のリストは外さず 0 行、値は条件として効く",
                new CodegenCase(
                    QueryOptional_SqliteDiagram,
                    QueryText_SqliteOptions(),
                    DialectNames.Sqlite,
                    DiagnosticExpectation.Exact([]),
                    Exec: [QueryOptional_SqliteAnswers()]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "exec-query-optional-or-group-answers",
                null,
                "SQLite の QuickER 版とインメモリで、OR 群は値のある選択肢だけの OR として効き、全部の選択肢が外れたら項ごと外れる（空のリストの選択肢は外さず偽）",
                new CodegenCase(
                    QueryOptional_SqliteDiagram,
                    QueryText_SqliteOptions() with
                    {
                        GenerateInMemoryRepositories = true,
                    },
                    DialectNames.Sqlite,
                    DiagnosticExpectation.Exact([]),
                    Exec:
                    [
                        QueryOptional_OrGroupAnswers(
                            "query-optional-or-group-sqlite-answers",
                            (assembly, run) =>
                                ProbeKit.WithSqlite(
                                    assembly,
                                    QueryOptional_SqliteDiagram(),
                                    (provider, _) => run(provider)
                                )
                        ),
                        QueryOptional_OrGroupAnswers(
                            "query-optional-or-group-inmemory-answers",
                            (assembly, run) =>
                            {
                                using var provider =
                                    Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(
                                        ProbeKit.Services(
                                            assembly,
                                            "AddGeneratedInMemoryRepositories",
                                            false
                                        )
                                    );
                                return run(provider).GetAwaiter().GetResult().ToList();
                            }
                        ),
                    ]
                )
            ),
            // ===== 診断 =====
            new ScenarioRow<CodegenCase>(
                "diag-query-optional-outside-top-level-and-warns-and-skips",
                null,
                "印のあるパラメータを NOT ( ) の下で使うクエリ（NOT が OR 群を包む形を含む）は、条件の検証の失敗として Warning でそのクエリだけ飛ばし、"
                    + "ほかのクエリは生成してコンパイルできる",
                new CodegenCase(
                    () =>
                        QueryOptional_DiagramWith(
                            QueryOptional_Query(
                                "ListNot",
                                QueryReturnShape.List,
                                "NOT (memo CONTAINS @keyword)",
                                QueryOptional_Param(
                                    "keyword",
                                    "string(50)",
                                    QueryParameterOmission.WhenNullOrEmpty
                                )
                            ),
                            QueryOptional_Query(
                                "ListNotAnyOf",
                                QueryReturnShape.List,
                                "NOT (amount >= @minAmount OR memo CONTAINS @keyword)",
                                QueryOptional_Param(
                                    "minAmount",
                                    "decimal(12,2)",
                                    QueryParameterOmission.WhenNull
                                ),
                                QueryOptional_Param(
                                    "keyword",
                                    "string(50)",
                                    QueryParameterOmission.WhenNullOrEmpty
                                )
                            )
                        ),
                    QueryOptional_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionInvalid),
                            "ListNot",
                            "@keyword"
                        ),
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionInvalid),
                            "ListNotAnyOf",
                            "@minAmount"
                        ),
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionInvalid),
                            "ListNotAnyOf",
                            "@keyword"
                        ),
                    ]),
                    Compile: true,
                    Code:
                    [
                        NoMember("IOrderRepository", "ListNotAsync"),
                        NoMember("IOrderRepository", "ListNotAnyOfAsync"),
                        Member("IOrderRepository", "ListPlainAsync"),
                    ]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "diag-query-optional-or-alternative-without-omittable-warns-and-skips",
                null,
                "印のあるパラメータを使う OR 群に、印のあるパラメータを使わない選択肢（印の無いパラメータ・リテラルだけ）があるクエリは、"
                    + "その選択肢の最初の列を名指しする Warning でそのクエリだけ飛ばす",
                new CodegenCase(
                    () =>
                        QueryOptional_DiagramWith(
                            QueryOptional_Query(
                                "ListOrPlainParameter",
                                QueryReturnShape.List,
                                "order_id >= @minId OR amount >= @minAmount",
                                QueryOptional_Param("minId", "int32"),
                                QueryOptional_Param(
                                    "minAmount",
                                    "decimal(12,2)",
                                    QueryParameterOmission.WhenNull
                                )
                            ),
                            QueryOptional_Query(
                                "ListOrLiteral",
                                QueryReturnShape.List,
                                "amount >= @minAmount OR customer_id < 5",
                                QueryOptional_Param(
                                    "minAmount",
                                    "decimal(12,2)",
                                    QueryParameterOmission.WhenNull
                                )
                            )
                        ),
                    QueryOptional_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionInvalid),
                            "ListOrPlainParameter",
                            "@minAmount",
                            "'order_id'"
                        ),
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionInvalid),
                            "ListOrLiteral",
                            "@minAmount",
                            "'customer_id'"
                        ),
                    ]),
                    Compile: true,
                    Code:
                    [
                        NoMember("IOrderRepository", "ListOrPlainParameterAsync"),
                        NoMember("IOrderRepository", "ListOrLiteralAsync"),
                        Member("IOrderRepository", "ListPlainAsync"),
                    ]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "diag-query-optional-or-alternative-multiple-parameters-warns-and-skips",
                null,
                "印のあるパラメータを使う OR 群に、2 つ以上のパラメータ（印の無いもの・印のあるもの）を使う選択肢があるクエリは、"
                    + "使うパラメータを並べて名指しする Warning でそのクエリだけ飛ばす",
                new CodegenCase(
                    () =>
                        QueryOptional_DiagramWith(
                            QueryOptional_Query(
                                "ListOrWithPlain",
                                QueryReturnShape.List,
                                "amount >= @minAmount OR (memo CONTAINS @keyword AND order_id >= @minId)",
                                QueryOptional_Param("minId", "int32"),
                                QueryOptional_Param(
                                    "minAmount",
                                    "decimal(12,2)",
                                    QueryParameterOmission.WhenNull
                                ),
                                QueryOptional_Param(
                                    "keyword",
                                    "string(50)",
                                    QueryParameterOmission.WhenNullOrEmpty
                                )
                            ),
                            QueryOptional_Query(
                                "ListOrTwoOmittable",
                                QueryReturnShape.List,
                                "amount >= @minAmount OR (memo CONTAINS @keyword AND amount < @minAmount)",
                                QueryOptional_Param(
                                    "minAmount",
                                    "decimal(12,2)",
                                    QueryParameterOmission.WhenNull
                                ),
                                QueryOptional_Param(
                                    "keyword",
                                    "string(50)",
                                    QueryParameterOmission.WhenNullOrEmpty
                                )
                            )
                        ),
                    QueryOptional_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionInvalid),
                            "ListOrWithPlain",
                            "@keyword, @minId"
                        ),
                        ExpectedDiagnostic.WarningMentioning(
                            nameof(Strings.CodeGen_Query_ConditionInvalid),
                            "ListOrTwoOmittable",
                            "@keyword, @minAmount"
                        ),
                    ]),
                    Compile: true,
                    Code:
                    [
                        NoMember("IOrderRepository", "ListOrWithPlainAsync"),
                        NoMember("IOrderRepository", "ListOrTwoOmittableAsync"),
                        Member("IOrderRepository", "ListPlainAsync"),
                    ]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "diag-query-optional-empty-on-non-string-column-warns-and-skips",
                null,
                "列で型が決まる文字列でないパラメータ（int の列・decimal の列の値オブジェクト）に「空」の印を付けたクエリは Warning でそのクエリだけ飛ばし、"
                    + "文字列の列（値オブジェクトを含む）は生成してコンパイルできる",
                new CodegenCase(
                    () => QueryOptional_EmptyOnColumnDiagram(),
                    QueryOptional_Options() with
                    {
                        GenerateValueObjects = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.Warning(
                            nameof(Strings.CodeGen_Query_EmptyOmissionRequiresString),
                            "ListByCustomerEmpty",
                            "customerId",
                            "CustomerIdValue"
                        ),
                        ExpectedDiagnostic.Warning(
                            nameof(Strings.CodeGen_Query_EmptyOmissionRequiresString),
                            "ListByAmountEmpty",
                            "amount",
                            "AmountValue"
                        ),
                    ]),
                    Compile: true,
                    Code:
                    [
                        NoMember("IOrderRepository", "ListByCustomerEmptyAsync"),
                        NoMember("IOrderRepository", "ListByAmountEmptyAsync"),
                        Member(
                            "IOrderRepository",
                            "ListByMemoEmptyAsync",
                            "Task<IReadOnlyList<OrderEntity>> ListByMemoEmptyAsync(MemoValue? memo, "
                                + QueryOptional_Cancellation
                                + ")"
                        ),
                    ]
                )
            ),
            new ScenarioRow<CodegenCase>(
                "diag-query-optional-on-sql-and-manual-is-error",
                null,
                "生 SQL・手動実装のクエリのパラメータの印は規則の違反として Error（保存の前の判定と同じ）",
                new CodegenCase(
                    () =>
                        QueryOptional_DiagramWith(
                            new QueryDefinition
                            {
                                Name = "ListBySql",
                                Returns = QueryReturnShape.List,
                                Implementation = QueryImplementationKind.Sql,
                                Sql =
                                {
                                    ["sqlserver"] =
                                        "SELECT * FROM [orders] WHERE [amount] >= @minAmount",
                                },
                                Parameters =
                                {
                                    QueryOptional_Param(
                                        "minAmount",
                                        "decimal(12,2)",
                                        QueryParameterOmission.WhenNull
                                    ),
                                },
                            },
                            new QueryDefinition
                            {
                                Name = "ListByHand",
                                Returns = QueryReturnShape.List,
                                Implementation = QueryImplementationKind.Manual,
                                Parameters =
                                {
                                    QueryOptional_Param(
                                        "keyword",
                                        "string(50)",
                                        QueryParameterOmission.WhenNullOrEmpty
                                    ),
                                },
                            }
                        ),
                    QueryOptional_Options(),
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.Error(
                            nameof(Strings.CodeGen_Query_OmissionRequiresDsl),
                            "ListBySql",
                            "minAmount"
                        ),
                        ExpectedDiagnostic.Error(
                            nameof(Strings.CodeGen_Query_OmissionRequiresDsl),
                            "ListByHand",
                            "keyword"
                        ),
                    ])
                )
            ),
        ];

    private const string QueryOptional_Cancellation =
        "CancellationToken cancellationToken = default(CancellationToken)";

    /// <summary>形の行（形の図・QuickER 版＋EF Core＋インメモリで、診断なしにコンパイルでき、宣言の期待を満たす）</summary>
    private static ScenarioRow<CodegenCase> QueryOptionalCodeRow(
        string id,
        string description,
        IReadOnlyList<CodeRule> code
    ) =>
        new(
            id,
            null,
            description,
            new CodegenCase(
                () => QueryOptional_Diagram(withCustomer: true),
                QueryOptional_Options(),
                DialectNames.SqlServer,
                DiagnosticExpectation.Exact([]),
                Compile: true,
                Code: code
            )
        );

    /// <summary>コンパイルの行（形の図が、この構成で診断なしに警告 0 でコンパイルできる）</summary>
    private static ScenarioRow<CodegenCase> QueryOptionalCompileRow(
        string id,
        CodeGenerationOptions options,
        bool openApi3 = false
    ) =>
        new(
            id,
            null,
            $"省略できるパラメータのクエリを持つ図が、この構成で診断なしにコンパイルできる（{id}）",
            new CodegenCase(
                () => QueryOptional_Diagram(withCustomer: true),
                options,
                DialectNames.SqlServer,
                DiagnosticExpectation.Exact([]),
                Compile: true,
                CompileWithOpenApi3: openApi3
            )
        );

    /// <summary>QuickER 版 Repository（SQL Server）＋EF Core＋インメモリ</summary>
    private static CodeGenerationOptions QueryOptional_Options() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            GenerateEfCoreRepositories = true,
            GenerateInMemoryRepositories = true,
            IncludeDataAnnotations = true,
        };

    private static QueryParameter QueryOptional_Param(
        string name,
        string type,
        QueryParameterOmission omitWhen = QueryParameterOmission.Never,
        bool isList = false
    ) =>
        new()
        {
            Name = name,
            Type = type,
            OmitWhen = omitWhen,
            IsList = isList,
        };

    private static QueryDefinition QueryOptional_Query(
        string name,
        QueryReturnShape returns,
        string condition,
        params QueryParameter[] parameters
    )
    {
        var query = new QueryDefinition
        {
            Name = name,
            Returns = returns,
            Condition = condition,
        };
        query.Parameters.AddRange(parameters);
        return query;
    }

    /// <summary>表 orders（order_id・customer_id・amount・memo）と、求めれば customers と customers → orders の外部キー</summary>
    private static (ErDiagram Diagram, Entity Orders) QueryOptional_Tables(bool withCustomer)
    {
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
        var customerId = new Column
        {
            Name = "customer_id",
            DataType = "int",
            IsNullable = false,
        };
        orders.Columns.Add(customerId);
        orders.Columns.Add(
            new Column
            {
                Name = "amount",
                DataType = "decimal(12,2)",
                IsNullable = false,
            }
        );
        orders.Columns.Add(new Column { Name = "memo", DataType = "nvarchar(200)" });
        var diagram = new ErDiagram { Entities = { orders } };

        if (withCustomer)
        {
            var customers = new Entity { TableName = "customers" };
            var key = new Column
            {
                Name = "customer_id",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            };
            customers.Columns.Add(key);
            customers.Columns.Add(new Column { Name = "name", DataType = "nvarchar(50)" });
            diagram.Entities.Insert(0, customers);
            diagram.Relationships.Add(
                new Relationship
                {
                    Id = QueryOptionalCustomerOrders,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = customers.Id,
                    TargetEntityId = orders.Id,
                    ColumnPairs = [new(key.Id, customerId.Id)],
                    ConstraintName = "FK_orders_customers",
                }
            );
        }

        return (diagram, orders);
    }

    /// <summary>表 orders に <paramref name="queries"/> と対照の印の無いクエリ ListPlain を置いた図（customers なし）</summary>
    private static ErDiagram QueryOptional_DiagramWith(params QueryDefinition[] queries)
    {
        var (diagram, orders) = QueryOptional_Tables(withCustomer: false);

        foreach (
            var query in queries.Append(
                QueryOptional_Query(
                    "ListPlain",
                    QueryReturnShape.List,
                    "order_id >= @minId",
                    QueryOptional_Param("minId", "int32")
                )
            )
        )
        {
            query.EntityId = orders.Id;
            diagram.Queries.Add(query);
        }

        return diagram;
    }

    /// <summary>
    /// 形の図：印のある一覧（Include・並び・ページング・印の無い項と文字列のリテラル・同じパラメータの 2 つの項・列で型の決まる「空」の印）、
    /// 全部が印つきの件数・単一（Include）・射影、印の無い一覧（Include）、印を付けても項に使わないパラメータ、局所変数の名前のぶつかり、OR 群（3 つのパラメータの選択肢・同じパラメータの選択肢・2 つの OR 群・名前のぶつかり）
    /// </summary>
    private static ErDiagram QueryOptional_Diagram(bool withCustomer)
    {
        var (diagram, orders) = QueryOptional_Tables(withCustomer);
        var column = (string name) => orders.Columns.Single(c => c.Name == name);
        var include = withCustomer
            ? new QueryInclude[]
            {
                new()
                {
                    RelationshipId = QueryOptionalCustomerOrders,
                    End = QueryIncludeEnd.Parent,
                },
            }
            : [];

        var listFiltered = QueryOptional_Query(
            "ListFiltered",
            QueryReturnShape.List,
            "order_id >= @minId AND amount >= @minAmount AND customer_id IN @customerIds AND memo CONTAINS @keyword "
                + "AND memo <> 'x' AND memo = @memoExact AND amount <> @minAmount",
            QueryOptional_Param("minId", "int32"),
            QueryOptional_Param("minAmount", "decimal(12,2)", QueryParameterOmission.WhenNull),
            QueryOptional_Param(
                "customerIds",
                "int32",
                QueryParameterOmission.WhenNull,
                isList: true
            ),
            QueryOptional_Param("keyword", "string(50)", QueryParameterOmission.WhenNullOrEmpty),
            new QueryParameter
            {
                Name = "memoExact",
                SourceColumnId = column("memo").Id,
                OmitWhen = QueryParameterOmission.WhenNullOrEmpty,
            }
        );
        listFiltered.OrderBy.Add(
            new QueryOrdering { ColumnId = column("amount").Id, Descending = true }
        );
        listFiltered.HasPaging = true;
        listFiltered.Includes.AddRange(include);

        var findFirst = QueryOptional_Query(
            "FindFirstByPrefix",
            QueryReturnShape.Single,
            "memo STARTSWITH @prefix",
            QueryOptional_Param("prefix", "string(50)", QueryParameterOmission.WhenNullOrEmpty)
        );
        findFirst.OrderBy.Add(new QueryOrdering { ColumnId = column("order_id").Id });
        findFirst.Includes.AddRange(include);

        var project = QueryOptional_Query(
            "ProjectByAmount",
            QueryReturnShape.Projection,
            "amount >= @minAmount",
            QueryOptional_Param("minAmount", "decimal(12,2)", QueryParameterOmission.WhenNull)
        );
        project.ResultTypeName = "OrderAmountRow";
        project.Fields.Add(
            new ProjectionField { Name = "OrderId", SourceColumnId = column("order_id").Id }
        );
        project.Fields.Add(
            new ProjectionField { Name = "Amount", SourceColumnId = column("amount").Id }
        );

        var plain = QueryOptional_Query(
            "ListPlain",
            QueryReturnShape.List,
            "order_id >= @minId",
            QueryOptional_Param("minId", "int32")
        );
        plain.Includes.AddRange(include);

        // OR 群（印のあるパラメータ 3 つ・選択肢の中の AND とリテラル）と、どの選択肢も同じパラメータを使う OR 群
        var listAnyOf = QueryOptional_Query(
            "ListAnyOf",
            QueryReturnShape.List,
            "order_id >= @minId AND (amount >= @minAmount OR customer_id IN @customerIds OR (memo CONTAINS @keyword AND memo <> 'x')) "
                + "AND (memo STARTSWITH @prefix OR memo ENDSWITH @prefix)",
            QueryOptional_Param("minId", "int32"),
            QueryOptional_Param("minAmount", "decimal(12,2)", QueryParameterOmission.WhenNull),
            QueryOptional_Param(
                "customerIds",
                "int32",
                QueryParameterOmission.WhenNull,
                isList: true
            ),
            QueryOptional_Param("keyword", "string(50)", QueryParameterOmission.WhenNullOrEmpty),
            QueryOptional_Param("prefix", "string(50)", QueryParameterOmission.WhenNullOrEmpty)
        );
        listAnyOf.OrderBy.Add(new QueryOrdering { ColumnId = column("order_id").Id });
        listAnyOf.Includes.AddRange(include);

        QueryDefinition[] queries =
        [
            listFiltered,
            QueryOptional_Query(
                "CountFiltered",
                QueryReturnShape.Count,
                "amount >= @minAmount AND customer_id IN @customerIds",
                QueryOptional_Param("minAmount", "decimal(12,2)", QueryParameterOmission.WhenNull),
                QueryOptional_Param(
                    "customerIds",
                    "int32",
                    QueryParameterOmission.WhenNull,
                    isList: true
                )
            ),
            findFirst,
            project,
            plain,
            // 印の無い参照型のパラメータ（サーバーが Required で包む対照）
            QueryOptional_Query(
                "ListByMemo",
                QueryReturnShape.List,
                "memo = @memo",
                QueryOptional_Param("memo", "string(50)")
            ),
            QueryOptional_Query(
                "ListUnusedFlag",
                QueryReturnShape.List,
                "order_id >= @minId",
                QueryOptional_Param("minId", "int32"),
                QueryOptional_Param("extra", "int32", QueryParameterOmission.WhenNull)
            ),
            QueryOptional_Query(
                "ListNameClash",
                QueryReturnShape.List,
                "memo ENDSWITH @query AND amount >= @minAmount AND amount <= @minAmountValue",
                QueryOptional_Param("query", "string(50)", QueryParameterOmission.WhenNullOrEmpty),
                QueryOptional_Param("minAmount", "decimal(12,2)", QueryParameterOmission.WhenNull),
                QueryOptional_Param(
                    "minAmountValue",
                    "decimal(12,2)",
                    QueryParameterOmission.WhenNull
                )
            ),
            listAnyOf,
            QueryOptional_Query(
                "CountAnyOfTwice",
                QueryReturnShape.Count,
                "(amount >= @minAmount OR memo CONTAINS @keyword) AND (amount <= @minAmount OR memo ENDSWITH @keyword)",
                QueryOptional_Param("minAmount", "decimal(12,2)", QueryParameterOmission.WhenNull),
                QueryOptional_Param("keyword", "string(50)", QueryParameterOmission.WhenNullOrEmpty)
            ),
            QueryOptional_Query(
                "ListAnyOfNameClash",
                QueryReturnShape.List,
                "(amount >= @anyOf OR memo CONTAINS @keyword) AND memo <> @keywordValue",
                QueryOptional_Param("anyOf", "decimal(12,2)", QueryParameterOmission.WhenNull),
                QueryOptional_Param(
                    "keyword",
                    "string(50)",
                    QueryParameterOmission.WhenNullOrEmpty
                ),
                QueryOptional_Param(
                    "keywordValue",
                    "string(50)",
                    QueryParameterOmission.WhenNullOrEmpty
                )
            ),
        ];

        foreach (var query in queries)
        {
            query.EntityId = orders.Id;
            diagram.Queries.Add(query);
        }

        return diagram;
    }

    /// <summary>列で型が決まるパラメータに「空」の印を付けた 3 本（int の列・decimal の列・文字列の列）の図</summary>
    private static ErDiagram QueryOptional_EmptyOnColumnDiagram()
    {
        var (diagram, orders) = QueryOptional_Tables(withCustomer: false);
        var column = (string name) => orders.Columns.Single(c => c.Name == name);

        QueryDefinition ByColumn(string name, string parameter, string columnName, string op) =>
            new()
            {
                Name = name,
                Returns = QueryReturnShape.List,
                EntityId = orders.Id,
                Condition = $"{columnName} {op} @{parameter}",
                Parameters =
                {
                    new QueryParameter
                    {
                        Name = parameter,
                        SourceColumnId = column(columnName).Id,
                        OmitWhen = QueryParameterOmission.WhenNullOrEmpty,
                    },
                },
            };

        diagram.Queries.Add(ByColumn("ListByCustomerEmpty", "customerId", "customer_id", "="));
        diagram.Queries.Add(ByColumn("ListByAmountEmpty", "amount", "amount", ">="));
        diagram.Queries.Add(ByColumn("ListByMemoEmpty", "memo", "memo", "="));
        return diagram;
    }

    /// <summary>SQLite の実行の図：表 Order（QueryText の行と同じ）に、印のある 3 つのパラメータの一覧 ListOptional（AND の項）と ListAnyOf（OR 群の選択肢）を置く</summary>
    private static ErDiagram QueryOptional_SqliteDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "ListOptional",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            QueryOptional_Param(
                                "minAmount",
                                "decimal(12,2)",
                                QueryParameterOmission.WhenNull
                            ),
                            QueryOptional_Param(
                                "customerIds",
                                "int32",
                                QueryParameterOmission.WhenNull,
                                isList: true
                            ),
                            QueryOptional_Param(
                                "keyword",
                                "string(50)",
                                QueryParameterOmission.WhenNullOrEmpty
                            ),
                        },
                        Condition =
                            "Amount >= @minAmount AND CustomerId IN @customerIds AND Memo CONTAINS @keyword",
                        OrderBy =
                        {
                            new QueryOrdering { ColumnId = Dialects_Column(order, "OrderId").Id },
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "ListAnyOf",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            QueryOptional_Param(
                                "minAmount",
                                "decimal(12,2)",
                                QueryParameterOmission.WhenNull
                            ),
                            QueryOptional_Param(
                                "customerIds",
                                "int32",
                                QueryParameterOmission.WhenNull,
                                isList: true
                            ),
                            QueryOptional_Param(
                                "keyword",
                                "string(50)",
                                QueryParameterOmission.WhenNullOrEmpty
                            ),
                        },
                        Condition =
                            "Amount >= @minAmount OR CustomerId IN @customerIds OR Memo STARTSWITH @keyword OR Memo ENDSWITH @keyword",
                        OrderBy =
                        {
                            new QueryOrdering { ColumnId = Dialects_Column(order, "OrderId").Id },
                        },
                    },
                ]
        );

    /// <summary>
    /// 実装先の DI に <see cref="QueryOptional_SqliteAnswers"/> と同じ 3 行を入れ、OR 群の一覧 ListAnyOf の答えを引数の組ごとに比べる
    /// </summary>
    /// <remarks>
    /// SQLite の QuickER 版の翻訳器はラムダの引数を見分けずに列として読むので、選択肢のラムダの引数を 1 つへ付け直さない
    /// <c>QueryPredicates.OrAlternative</c> でも答えが合う。式木をコンパイルして評価するインメモリでも流して、付け直しを見る。
    /// </remarks>
    /// <param name="name">確かめの名前</param>
    /// <param name="withProvider">読み込んだ生成物から実装先の DI を組み、確かめを流して問題を返す</param>
    private static ExecCheck QueryOptional_OrGroupAnswers(
        string name,
        Func<
            Assembly,
            Func<IServiceProvider, Task<IEnumerable<string>>>,
            IReadOnlyList<string>
        > withProvider
    ) =>
        new(
            name,
            assembly =>
                withProvider(
                    assembly,
                    async provider =>
                    {
                        await QueryText_InsertOrdersAsync(
                            assembly,
                            provider,
                            QueryText_NewOrder(assembly, 1, "apple", customerId: 1, amount: 10m),
                            QueryText_NewOrder(assembly, 2, "banana", customerId: 2, amount: 20m),
                            QueryText_NewOrder(assembly, 3, null, customerId: 1, amount: 30m)
                        );

                        (
                            string Case,
                            object? MinAmount,
                            int[]? CustomerIds,
                            string? Keyword,
                            int[] Expected
                        )[] cases =
                        [
                            ("全部 null は項ごと外す", null, null, null, [1, 2, 3]),
                            ("minAmount だけ", 25m, null, null, [3]),
                            ("リストだけ", null, [2], null, [2]),
                            ("文字列だけ", null, null, "app", [1]),
                            ("同じパラメータの 2 つの選択肢は OR", null, null, "na", [2]),
                            ("2 つの選択肢の OR", 25m, [2], null, [2, 3]),
                            ("空のリストの選択肢は外さず偽", null, [], null, []),
                            ("空のリストと値の OR", null, [], "app", [1]),
                            ("「空」の印の空文字列だけは項ごと外す", null, null, "", [1, 2, 3]),
                            ("空文字列の選択肢を外して残りの OR", 15m, null, "", [2, 3]),
                            ("3 つとも値", 25m, [2], "app", [1, 2, 3]),
                        ];
                        var problems = new List<string>();

                        foreach (var (name, minAmount, customerIds, keyword, expected) in cases)
                        {
                            var actual = QueryText_OrderIds(
                                QueryText_CallQuery(
                                    assembly,
                                    provider,
                                    "ListAnyOfAsync",
                                    minAmount,
                                    customerIds,
                                    keyword
                                )
                            );

                            if (!actual.SequenceEqual(expected))
                            {
                                problems.Add(
                                    $"{name}：結果が [{string.Join(",", actual)}]（期待 [{string.Join(",", expected)}]）"
                                );
                            }
                        }

                        return problems;
                    }
                )
        );

    /// <summary>
    /// SQLite で 3 行（(1, apple, 顧客 1, 10)・(2, banana, 顧客 2, 20)・(3, NULL, 顧客 1, 30)）を入れ、ListOptional の答えを引数の組ごとに比べる
    /// </summary>
    private static ExecCheck QueryOptional_SqliteAnswers() =>
        new(
            "query-optional-sqlite-answers",
            assembly =>
                ProbeKit.WithSqlite(
                    assembly,
                    QueryOptional_SqliteDiagram(),
                    async (provider, _) =>
                    {
                        await QueryText_InsertOrdersAsync(
                            assembly,
                            provider,
                            QueryText_NewOrder(assembly, 1, "apple", customerId: 1, amount: 10m),
                            QueryText_NewOrder(assembly, 2, "banana", customerId: 2, amount: 20m),
                            QueryText_NewOrder(assembly, 3, null, customerId: 1, amount: 30m)
                        );

                        (
                            string Case,
                            object? MinAmount,
                            int[]? CustomerIds,
                            string? Keyword,
                            int[] Expected
                        )[] cases =
                        [
                            ("全部 null", null, null, null, [1, 2, 3]),
                            ("minAmount だけ", 15m, null, null, [2, 3]),
                            ("空のリストは外さない", null, [], null, []),
                            ("リストの値", null, [1], null, [1, 3]),
                            ("「空」の印の空文字列は外す", null, null, "", [1, 2, 3]),
                            ("文字列の値", null, null, "an", [2]),
                            ("3 つとも値", 15m, [1], "", [3]),
                        ];
                        var problems = new List<string>();

                        foreach (var (name, minAmount, customerIds, keyword, expected) in cases)
                        {
                            var actual = QueryText_OrderIds(
                                QueryText_CallQuery(
                                    assembly,
                                    provider,
                                    "ListOptionalAsync",
                                    minAmount,
                                    customerIds,
                                    keyword
                                )
                            );

                            if (!actual.SequenceEqual(expected))
                            {
                                problems.Add(
                                    $"{name}：結果が [{string.Join(",", actual)}]（期待 [{string.Join(",", expected)}]）"
                                );
                            }
                        }

                        return problems;
                    }
                )
        );

    /// <summary>説明書の操作 <paramref name="operationId"/> の要求の本文のプロパティが、null を許すと宣言したものだけ null を許す</summary>
    /// <param name="name">検査の名前</param>
    /// <param name="operationId">説明書の操作の Id</param>
    /// <param name="expected">プロパティ名と、null を許すか</param>
    private static ExecCheck QueryOptional_OpenApiNullability(
        string name,
        string operationId,
        IReadOnlyList<(string Name, bool AcceptsNull)> expected
    ) =>
        new(
            name,
            assembly =>
            {
                using var document = System.Text.Json.JsonDocument.Parse(
                    FeatureText_OpenApiDocument(assembly)
                );
                var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
                var problems = new List<string>();
                System.Text.Json.JsonElement? request = null;

                foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
                {
                    foreach (var operation in path.Value.EnumerateObject())
                    {
                        if (
                            operation.Value.ValueKind == System.Text.Json.JsonValueKind.Object
                            && operation.Value.TryGetProperty("operationId", out var id)
                            && id.GetString() == operationId
                            && operation.Value.TryGetProperty("requestBody", out var body)
                        )
                        {
                            request = body.GetProperty("content")
                                .GetProperty("application/json")
                                .GetProperty("schema");
                        }
                    }
                }

                if (request is not { } schema)
                {
                    return [$"{operationId} の要求の本文が説明書に無い"];
                }

                if (schema.TryGetProperty("$ref", out var reference))
                {
                    schema = schemas.GetProperty(reference.GetString()!.Split('/')[^1]);
                }

                bool AcceptsNull(System.Text.Json.JsonElement property)
                {
                    if (property.TryGetProperty("$ref", out var inner))
                    {
                        return AcceptsNull(schemas.GetProperty(inner.GetString()!.Split('/')[^1]));
                    }

                    return (
                            property.TryGetProperty("type", out var type)
                            && (
                                type.ValueKind == System.Text.Json.JsonValueKind.Array
                                    ? type.EnumerateArray().Any(t => t.GetString() == "null")
                                    : type.GetString() == "null"
                            )
                        )
                        || (
                            property.TryGetProperty("oneOf", out var alternatives)
                            && alternatives.EnumerateArray().Any(AcceptsNull)
                        )
                        || (
                            property.TryGetProperty("anyOf", out var any)
                            && any.EnumerateArray().Any(AcceptsNull)
                        );
                }

                var properties = schema.GetProperty("properties");

                foreach (var (propertyName, optional) in expected)
                {
                    if (!properties.TryGetProperty(propertyName, out var property))
                    {
                        problems.Add($"要求の本文にプロパティ {propertyName} が無い");
                    }
                    else if (AcceptsNull(property) != optional)
                    {
                        problems.Add(
                            $"要求の本文のプロパティ {propertyName} が null を{(optional ? "許さない（印あり）" : "許す（印なし）")}"
                        );
                    }
                }

                return problems;
            }
        );
}
