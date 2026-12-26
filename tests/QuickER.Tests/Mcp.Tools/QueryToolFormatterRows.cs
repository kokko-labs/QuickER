using System.Text.Json;
using QuickER.AI.Chat;
using QuickER.Mcp.Tools;
using QuickER.Model;
using QuickER.Tests.GeneratedQueryFixture;
using QuickER.Tests.TestSupport;
using Xunit.Sdk;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>名前付きクエリのツールの結果の整形器（と UI の言語）</summary>
public enum QueryToolFormatterKind
{
    /// <summary>MCP 面の英語の整形器（<see cref="QueryToolEnglishFormatter"/>・UI の言語に依らない）</summary>
    English,

    /// <summary>内蔵チャット面の整形器（<see cref="QueryToolLocalizedFormatter"/>）を UI の言語 en で</summary>
    LocalizedEn,

    /// <summary>内蔵チャット面の整形器（<see cref="QueryToolLocalizedFormatter"/>）を UI の言語 ja で</summary>
    LocalizedJa,
}

/// <summary>整形器の入口（set_query・remove_query・list_queries の結果と、一覧だけ）</summary>
/// <param name="SetQuery">set_query の結果の整形</param>
/// <param name="RemoveQuery">remove_query の結果の整形</param>
/// <param name="ListQueries">list_queries の結果の整形</param>
/// <param name="Listing">list_queries の一覧の整形</param>
internal sealed record QueryToolFormatter(
    Func<QueryToolOutcome, string> SetQuery,
    Func<QueryToolOutcome, string> RemoveQuery,
    Func<QueryToolOutcome, string> ListQueries,
    Func<QueryListing, string> Listing
)
{
    /// <summary>英語の整形器</summary>
    public static QueryToolFormatter English { get; } =
        new(
            QueryToolEnglishFormatter.FormatSetQuery,
            QueryToolEnglishFormatter.FormatRemoveQuery,
            QueryToolEnglishFormatter.FormatListQueries,
            QueryToolEnglishFormatter.FormatListing
        );

    /// <summary>UI の言語に追従する整形器</summary>
    public static QueryToolFormatter Localized { get; } =
        new(
            QueryToolLocalizedFormatter.FormatSetQuery,
            QueryToolLocalizedFormatter.FormatRemoveQuery,
            QueryToolLocalizedFormatter.FormatListQueries,
            QueryToolLocalizedFormatter.FormatListing
        );
}

/// <summary>整形の行の観測（応答の文と、同じ入力でもう一度整形する処理）</summary>
/// <param name="Text">応答の文</param>
/// <param name="Render">同じ整形器・同じ UI の言語でもう一度整形する（書式のカルチャを替えて比べる期待が使う）</param>
internal sealed record QueryFormatterObservation(string Text, Func<string> Render);

/// <summary>整形の行の期待 1 つ</summary>
/// <param name="Description">何を見るか（失敗の文に出す）</param>
/// <param name="Verify">合っていれば null・違えば理由</param>
internal sealed record QueryFormatterCheck(
    string Description,
    Func<QueryFormatterObservation, string?> Verify
);

/// <summary>整形の行 1 つ（入力の結果を 1 つの整形器で整形し、応答の文を照合する）</summary>
/// <param name="Id">行の Id</param>
/// <param name="Description">何を確かめるか（元のテストの DisplayName）</param>
/// <param name="Formatter">整形器（と UI の言語）</param>
/// <param name="Status">入力の結果の状態（網羅の計数が読む）</param>
/// <param name="Render">入力の結果を作って整形する</param>
/// <param name="Checks">期待（全行に共通の「改行は LF だけ」はランナーが足す）</param>
internal sealed record QueryFormatterRow(
    string Id,
    string Description,
    QueryToolFormatterKind Formatter,
    QueryToolStatus Status,
    Func<QueryToolFormatter, string> Render,
    IReadOnlyList<QueryFormatterCheck> Checks
)
{
    public override string ToString() => Id;
}

/// <summary>
/// 名前付きクエリのツールの結果の整形（MCP の英語・内蔵チャットの UI の言語）の表。流すのは <see cref="QueryToolFormatterTests"/>
/// </summary>
/// <remarks>
/// <para>
/// 行は 1 つの整形器で 1 つの結果を整形し、全文一致・前方一致・含む・含まないを書く。全行に共通で、応答に CR を含まない
/// （改行は LF だけ）ことを見る。入力の結果は元のテストのとおり組み立てるか、共有コアを実際に呼んで作る。
/// </para>
/// <para>
/// 結果の状態（<see cref="QueryToolStatus"/>）× 整形器の全組に行があることを網羅の Fact が確かめる。行の要らない組は
/// <see cref="Excluded"/> に理由つきで載せる。
/// </para>
/// </remarks>
internal static class QueryToolFormatterRows
{
    /// <summary>行の要らない組（状態・整形器・理由）</summary>
    public static IReadOnlyList<(
        QueryToolStatus Status,
        QueryToolFormatterKind Formatter,
        string Reason
    )> Excluded => [];

    /// <summary>全行</summary>
    public static IReadOnlyList<QueryFormatterRow> All { get; } = [.. Rows()];

    private static IEnumerable<QueryFormatterRow> Rows() =>
        [
            .. SetQueryRows(),
            .. RemoveQueryRows(),
            .. ListingRows(),
            .. CommonFailureRows(),
            .. LineEndingRows(),
        ];

    // ---------------- set_query ----------------

    private static IEnumerable<QueryFormatterRow> SetQueryRows()
    {
        var added = new QueryToolOutcome
        {
            Status = QueryToolStatus.Success,
            WasUpdate = false,
            TableName = "Order",
            QueryName = "GetById",
            Returns = QueryReturnShape.Single,
            Implementation = QueryImplementationKind.Dsl,
        };

        yield return Row(
                "formatter-set-query-added-localized-en",
                "set_query 成功（追加）を日英で整形する",
                QueryToolFormatterKind.LocalizedEn,
                f => f.SetQuery(added)
            )
            .Exact("Added query 'GetById' on table 'Order' (returns single, dsl).");
        yield return Row(
                "formatter-set-query-added-localized-ja",
                "set_query 成功（追加）を日英で整形する",
                QueryToolFormatterKind.LocalizedJa,
                f => f.SetQuery(added)
            )
            .Exact("テーブル 'Order' にクエリ 'GetById' を追加しました（戻り形 single、dsl）。");

        var updated = new QueryToolOutcome
        {
            Status = QueryToolStatus.Success,
            WasUpdate = true,
            TableName = "Order",
            QueryName = "Search",
            Returns = QueryReturnShape.List,
            Implementation = QueryImplementationKind.Dsl,
            Warnings =
            [
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.ParameterUnusedInCondition,
                    Name: "keyword"
                ),
            ],
        };

        yield return Row(
                "formatter-set-query-updated-with-warning-localized-en",
                "set_query 成功（更新＋警告）を日英で整形する",
                QueryToolFormatterKind.LocalizedEn,
                f => f.SetQuery(updated)
            )
            .StartsWith("Updated query 'Search' on table 'Order' (returns list, dsl).")
            .Contains("Warning: Parameter 'keyword' is declared but not used in the condition.");
        yield return Row(
                "formatter-set-query-updated-with-warning-localized-ja",
                "set_query 成功（更新＋警告）を日英で整形する",
                QueryToolFormatterKind.LocalizedJa,
                f => f.SetQuery(updated)
            )
            .StartsWith("テーブル 'Order' のクエリ 'Search' を更新しました")
            .Contains("警告: パラメータ 'keyword' は宣言されていますが条件で使用されていません。");

        // 使えない型の警告（3 つの置き場所）
        foreach (
            var (formatter, suffix, lines) in new[]
            {
                (
                    QueryToolFormatterKind.English,
                    "english",
                    new[]
                    {
                        "\n  Warning: Parameter 'p': 'int' is not a type you can use in a SQL Server diagram. Use 'int32' instead. The query was saved, but C# code generation stops with an error until the type is fixed.",
                        "\n  Warning: Projection field 'F': 'no such' is not a type you can use in a SQL Server diagram. Choose another type. The query was saved, but C# code generation stops with an error until the type is fixed.",
                        "\n  Warning: scalar_type: 'fixedstring' cannot be used as written in a SQL Server diagram. Check its length or precision (for example, 'fixedstring(10)'). The query was saved, but C# code generation stops with an error until the type is fixed.",
                    }
                ),
                (
                    QueryToolFormatterKind.LocalizedEn,
                    "localized-en",
                    new[]
                    {
                        "\n  Warning: Parameter 'p': 'int' is not a type you can use in a SQL Server diagram. Use 'int32' instead. The query was saved, but C# code generation stops with an error until the type is fixed.",
                        "\n  Warning: Projection field 'F': 'no such' is not a type you can use in a SQL Server diagram. Choose another type. The query was saved, but C# code generation stops with an error until the type is fixed.",
                        "\n  Warning: scalar_type: 'fixedstring' cannot be used as written in a SQL Server diagram. Check its length or precision (for example, 'fixedstring(10)'). The query was saved, but C# code generation stops with an error until the type is fixed.",
                    }
                ),
                (
                    QueryToolFormatterKind.LocalizedJa,
                    "localized-ja",
                    new[]
                    {
                        "\n  警告: パラメータ 'p': 'int' は SQL Server の図では使えない型です。'int32' を使ってください。クエリは保存しましたが、型を直すまで C# コードの生成がエラーで止まります。",
                        "\n  警告: 射影フィールド 'F': 'no such' は SQL Server の図では使えない型です。別の型を選んでください。クエリは保存しましたが、型を直すまで C# コードの生成がエラーで止まります。",
                        "\n  警告: scalar_type: 'fixedstring' は SQL Server の図ではこのままでは使えません。長さか精度を見直してください（例: 'fixedstring(10)'）。クエリは保存しましたが、型を直すまで C# コードの生成がエラーで止まります。",
                    }
                ),
            }
        )
        {
            yield return Row(
                    $"formatter-set-query-unusable-types-{suffix}",
                    "使えない型の警告を、場所・理由・直し方・保存したことの 1 行に整形する",
                    formatter,
                    f => f.SetQuery(UnusableTypesOutcome("int", "no such", "fixedstring")),
                    QueryToolStatus.Success
                )
                .Contains(lines);
        }

        // 型の綴りの改行は、どの置き場所でも空白へ畳む（続きが偽の行に読めるのを防ぐ）
        foreach (
            var (formatter, suffix, parameter, field) in new[]
            {
                (QueryToolFormatterKind.English, "english", "Parameter", "Projection field"),
                (
                    QueryToolFormatterKind.LocalizedEn,
                    "localized-en",
                    "Parameter",
                    "Projection field"
                ),
                (
                    QueryToolFormatterKind.LocalizedJa,
                    "localized-ja",
                    "パラメータ",
                    "射影フィールド"
                ),
            }
        )
        {
            yield return Row(
                    $"formatter-set-query-unusable-types-fold-line-breaks-{suffix}",
                    "使えない型の警告は、型の綴りの改行を空白へ畳む",
                    formatter,
                    f => f.SetQuery(UnusableTypesOutcome("a\r\nb", "c\nd", "e\r\nf")),
                    QueryToolStatus.Success
                )
                .Contains($"{parameter} 'p': 'a b'", $"{field} 'F': 'c d'", "scalar_type: 'e f'");
        }

        foreach (
            var (formatter, suffix, line) in new[]
            {
                (
                    QueryToolFormatterKind.English,
                    "english",
                    "Parameter 'p': omit_when 'null_or_empty' works only for a string, but this parameter's C# type is 'int'; use omit_when 'null'. The query was saved, but C# code generation skips it until this is fixed."
                ),
                (
                    QueryToolFormatterKind.LocalizedEn,
                    "localized-en",
                    "Parameter 'p': omit_when 'null_or_empty' works only for a string, but this parameter's C# type is 'int'; use omit_when 'null'. The query was saved, but C# code generation skips it until this is fixed."
                ),
                (
                    QueryToolFormatterKind.LocalizedJa,
                    "localized-ja",
                    "パラメータ 'p': omit_when の 'null_or_empty' は文字列だけで使えます（このパラメータの C# の型は 'int'）。omit_when を 'null' にしてください。クエリは保存しましたが、直すまで C# コードの生成はこのクエリを飛ばします。"
                ),
            }
        )
        {
            yield return Row(
                    $"formatter-set-query-empty-omission-unusable-{suffix}",
                    "文字列でない型の null_or_empty の警告を、場所・理由・直し方・保存したことの 1 行に整形する",
                    formatter,
                    f =>
                        f.SetQuery(
                            new QueryToolOutcome
                            {
                                Status = QueryToolStatus.Success,
                                TableName = "Order",
                                QueryName = "Search",
                                Returns = QueryReturnShape.List,
                                Implementation = QueryImplementationKind.Dsl,
                                Warnings =
                                [
                                    new QueryToolDiagnostic(
                                        QueryToolDiagnosticCode.ParameterEmptyOmissionUnusable,
                                        Name: "p",
                                        Detail: "int"
                                    ),
                                ],
                            }
                        ),
                    QueryToolStatus.Success
                )
                .Contains(line);
        }

        var validationFailed = new QueryToolOutcome
        {
            Status = QueryToolStatus.ValidationFailed,
            TableName = "Order",
            QueryName = "Bad",
            Errors = [new QueryToolDiagnostic(QueryToolDiagnosticCode.ScalarRequiresScalarType)],
        };

        yield return Row(
                "formatter-set-query-validation-failed-localized-en",
                "set_query 検証失敗を日英で整形する",
                QueryToolFormatterKind.LocalizedEn,
                f => f.SetQuery(validationFailed)
            )
            .Contains(
                "Cannot set query 'Bad': validation failed. The diagram was not modified.",
                "returns=scalar requires 'scalar_type'."
            );
        yield return Row(
                "formatter-set-query-validation-failed-localized-ja",
                "set_query 検証失敗を日英で整形する",
                QueryToolFormatterKind.LocalizedJa,
                f => f.SetQuery(validationFailed)
            )
            .Contains(
                "クエリ 'Bad' を設定できません: 検証に失敗しました。図は変更していません。",
                "returns=scalar には 'scalar_type' が必要です。"
            );

        var tableNotFound = new QueryToolOutcome
        {
            Status = QueryToolStatus.TableNotFound,
            TableName = "Ghost",
        };

        yield return Row(
                "formatter-set-query-table-not-found-localized-en",
                "テーブル不在の失敗を日英で整形する",
                QueryToolFormatterKind.LocalizedEn,
                f => f.SetQuery(tableNotFound)
            )
            .Exact("Table 'Ghost' not found.");
        yield return Row(
                "formatter-set-query-table-not-found-localized-ja",
                "テーブル不在の失敗を日英で整形する",
                QueryToolFormatterKind.LocalizedJa,
                f => f.SetQuery(tableNotFound)
            )
            .Exact("テーブル 'Ghost' が見つかりません。");

        // 表に無かった組（英語の整形器のテーブル不在）を足す
        yield return Row(
                "formatter-set-query-table-not-found-english",
                "テーブル不在の失敗を英語で整形する",
                QueryToolFormatterKind.English,
                f => f.SetQuery(tableNotFound)
            )
            .Exact("Table 'Ghost' not found.");

        yield return Row(
                "formatter-set-query-condition-diagnostic-follows-ui-language-localized-en",
                "DSL 条件の診断は UI 言語に追従して整形される",
                QueryToolFormatterKind.LocalizedEn,
                f => f.SetQuery(BrokenConditionOutcome()),
                QueryToolStatus.ValidationFailed
            )
            .Contains("The condition references column 'no_such_column', which does not exist");
        yield return Row(
                "formatter-set-query-condition-diagnostic-follows-ui-language-localized-ja",
                "DSL 条件の診断は UI 言語に追従して整形される",
                QueryToolFormatterKind.LocalizedJa,
                f => f.SetQuery(BrokenConditionOutcome()),
                QueryToolStatus.ValidationFailed
            )
            .Contains("条件式が参照する列 'no_such_column' はテーブル 'orders' に存在しません。");
    }

    /// <summary>SQL Server で使えない型を 3 つの置き場所に置いた結果（判定は本物を通す）</summary>
    /// <param name="parameterType">パラメータの型の綴り</param>
    /// <param name="fieldType">射影のフィールドの型の綴り</param>
    /// <param name="scalarType">スカラーの戻り値の型の綴り</param>
    private static QueryToolOutcome UnusableTypesOutcome(
        string parameterType,
        string fieldType,
        string scalarType
    )
    {
        return new QueryToolOutcome
        {
            Status = QueryToolStatus.Success,
            TableName = "Order",
            QueryName = "Search",
            Returns = QueryReturnShape.Scalar,
            Implementation = QueryImplementationKind.Manual,
            Warnings =
            [
                Warning(QueryToolDiagnosticCode.ParameterTypeUnusable, "p", parameterType),
                Warning(QueryToolDiagnosticCode.ProjectionFieldTypeUnusable, "F", fieldType),
                Warning(QueryToolDiagnosticCode.ScalarTypeUnusable, null, scalarType),
            ],
        };

        static QueryToolDiagnostic Warning(
            QueryToolDiagnosticCode code,
            string? name,
            string token
        ) =>
            new(
                code,
                Name: name,
                DetailText: QueryTypeTokens.All.Resolve("sqlserver", token).Message
            );
    }

    /// <summary>orders（customer_id PK）だけの図で、無い列を参照する条件の set_query を共有コアへ当てた結果</summary>
    private static QueryToolOutcome BrokenConditionOutcome()
    {
        var diagram = new ErDiagram();
        var entity = new Entity { TableName = "orders" };
        entity.Columns.Add(
            new Column
            {
                Name = "customer_id",
                DataType = "int",
                IsPrimaryKey = true,
            }
        );
        diagram.Entities.Add(entity);

        var args = JsonSerializer.Deserialize<JsonElement>(
            JsonSerializer.Serialize(
                new
                {
                    table_name = "orders",
                    query_name = "Broken",
                    returns = "list",
                    condition = "no_such_column = 1",
                }
            )
        );

        return QueryToolCore.SetQuery(diagram, args, QueryTypeTokens.All);
    }

    // ---------------- remove_query ----------------

    private static IEnumerable<QueryFormatterRow> RemoveQueryRows()
    {
        var removed = new QueryToolOutcome
        {
            Status = QueryToolStatus.Success,
            TableName = "Order",
            QueryName = "GetById",
        };
        var notFound = new QueryToolOutcome
        {
            Status = QueryToolStatus.QueryNotFound,
            TableName = "Order",
            QueryName = "Missing",
        };

        yield return Row(
                "formatter-remove-query-success-localized-en",
                "remove_query の成功・不在を日英で整形する",
                QueryToolFormatterKind.LocalizedEn,
                f => f.RemoveQuery(removed)
            )
            .Exact("Removed query 'GetById' from table 'Order'.");
        yield return Row(
                "formatter-remove-query-success-localized-ja",
                "remove_query の成功・不在を日英で整形する",
                QueryToolFormatterKind.LocalizedJa,
                f => f.RemoveQuery(removed)
            )
            .Exact("テーブル 'Order' からクエリ 'GetById' を削除しました。");
        yield return Row(
                "formatter-remove-query-not-found-localized-en",
                "remove_query の成功・不在を日英で整形する",
                QueryToolFormatterKind.LocalizedEn,
                f => f.RemoveQuery(notFound)
            )
            .Exact("Query 'Missing' not found on table 'Order'.");
        yield return Row(
                "formatter-remove-query-not-found-localized-ja",
                "remove_query の成功・不在を日英で整形する",
                QueryToolFormatterKind.LocalizedJa,
                f => f.RemoveQuery(notFound)
            )
            .Exact("テーブル 'Order' にクエリ 'Missing' が見つかりません。");

        // 表に無かった組（英語の整形器のクエリ不在）を足す
        yield return Row(
                "formatter-remove-query-not-found-english",
                "remove_query の不在を英語で整形する",
                QueryToolFormatterKind.English,
                f => f.RemoveQuery(notFound)
            )
            .Exact("Query 'Missing' not found on table 'Order'.");
    }

    // ---------------- list_queries ----------------

    private static IEnumerable<QueryFormatterRow> ListingRows()
    {
        var listing = new QueryListing(
            1,
            [
                new QueryListingGroup(
                    "Order",
                    [
                        new QueryListingItem(
                            "GetById",
                            QueryReturnShape.Single,
                            QueryImplementationKind.Dsl,
                            Description: "Find one order",
                            ScalarType: null,
                            Condition: "OrderId == @id",
                            Sql: [],
                            Parameters:
                            [
                                new QueryListingParameter(
                                    "id",
                                    "int32",
                                    false,
                                    null,
                                    false,
                                    QueryParameterOmission.Never,
                                    false
                                ),
                                new QueryListingParameter(
                                    "since",
                                    "date",
                                    false,
                                    null,
                                    false,
                                    QueryParameterOmission.WhenNull,
                                    false
                                ),
                                new QueryListingParameter(
                                    "keyword",
                                    "string(50)",
                                    false,
                                    null,
                                    false,
                                    QueryParameterOmission.WhenNullOrEmpty,
                                    false
                                ),
                                new QueryListingParameter(
                                    "note",
                                    "string(50)",
                                    false,
                                    null,
                                    false,
                                    QueryParameterOmission.Never,
                                    true
                                ),
                            ],
                            OrderBy: [],
                            HasPaging: false,
                            ResultTypeName: null,
                            Fields: [],
                            Includes: [],
                            IncludeGraph: false
                        ),
                    ]
                ),
            ]
        );

        yield return Row(
                "formatter-listing-localized-en",
                "list_queries の一覧を日英で整形する",
                QueryToolFormatterKind.LocalizedEn,
                f => f.Listing(listing)
            )
            .Contains(
                "Queries: 1",
                "[Order]",
                "GetById",
                "condition: OrderId == @id",
                "parameters: id: int32, since: date (omit_when: null), keyword: string(50) (omit_when: null_or_empty), note: string(50) (allow_null)"
            );
        yield return Row(
                "formatter-listing-localized-ja",
                "list_queries の一覧を日英で整形する",
                QueryToolFormatterKind.LocalizedJa,
                f => f.Listing(listing)
            )
            .Contains(
                "クエリ数: 1",
                "[Order]",
                "GetById",
                "条件: OrderId == @id",
                "パラメータ: id: int32, since: date (omit_when: null), keyword: string(50) (omit_when: null_or_empty), note: string(50) (allow_null)"
            );
        yield return Row(
                "formatter-listing-english-omit-when",
                "list_queries の英語の一覧は、印のあるパラメータに set_query の引数 omit_when の値と allow_null を添え、印の無いパラメータには何も添えない",
                QueryToolFormatterKind.English,
                f => f.Listing(listing)
            )
            .Contains(
                "parameters: id: int32, since: date (omit_when: null), keyword: string(50) (omit_when: null_or_empty), note: string(50) (allow_null)"
            );

        // 集約をまとめて読む印は、印のあるクエリにだけ 1 行で出す（印の無い上の一覧には出ない）
        var graphListing = listing with
        {
            Groups =
            [
                listing.Groups[0] with
                {
                    Queries = [listing.Groups[0].Queries[0] with { IncludeGraph = true }],
                },
            ],
        };

        foreach (
            var (kind, suffix, line) in new[]
            {
                (QueryToolFormatterKind.English, "english", "include graph: yes"),
                (QueryToolFormatterKind.LocalizedEn, "localized-en", "include graph: yes"),
                (QueryToolFormatterKind.LocalizedJa, "localized-ja", "集約をまとめて読む: あり"),
            }
        )
        {
            yield return Row(
                    $"formatter-listing-include-graph-{suffix}",
                    "list_queries は IncludeGraph の印のあるクエリに印の行を出す",
                    kind,
                    f => f.Listing(graphListing)
                )
                .Contains(line);
            yield return Row(
                    $"formatter-listing-without-include-graph-{suffix}",
                    "list_queries は IncludeGraph の印の無いクエリに印の行を出さない",
                    kind,
                    f =>
                        f.Listing(listing).Contains(line, StringComparison.Ordinal)
                            ? line
                            : "absent"
                )
                .Exact("absent");
        }

        yield return Row(
                "formatter-listing-is-culture-invariant-english",
                "名前付きクエリの一覧の応答は、書式のカルチャに依らずインバリアントと同じ",
                QueryToolFormatterKind.English,
                f =>
                {
                    var outcome = QueryToolCore.ListQueries(
                        QueryFixtureDefinition.Build(),
                        default
                    );

                    return f.Listing(
                        outcome.Listing
                            ?? throw new XunitException(
                                "一覧が null（ListQueries が一覧を返さない）"
                            )
                    );
                },
                QueryToolStatus.Success
            )
            .CultureInvariant();
    }

    // ---------------- 共通の失敗（表に無かった組を足す） ----------------

    /// <summary>
    /// 引数の欠落・戻りの形・方式の不正（set_query の共通の失敗）を 3 つの整形器で整形する（元の表に無かった組）
    /// </summary>
    private static IEnumerable<QueryFormatterRow> CommonFailureRows()
    {
        var missingArgument = new QueryToolOutcome { Status = QueryToolStatus.MissingArgument };
        var invalidReturns = new QueryToolOutcome
        {
            Status = QueryToolStatus.InvalidReturns,
            TableName = "Order",
            QueryName = "X",
        };
        var invalidImplementation = new QueryToolOutcome
        {
            Status = QueryToolStatus.InvalidImplementation,
            TableName = "Order",
            QueryName = "X",
        };

        var cases = new (string Shape, QueryToolOutcome Outcome, string English, string Japanese)[]
        {
            (
                "missing-argument",
                missingArgument,
                "table_name and query_name are required.",
                "table_name と query_name は必須です。"
            ),
            (
                "invalid-returns",
                invalidReturns,
                "Invalid or missing 'returns' (must be one of: list, single, count, scalar, projection).",
                "'returns' の指定が無いか不正です（list / single / count / scalar / projection のいずれか）。"
            ),
            (
                "invalid-implementation",
                invalidImplementation,
                "Invalid 'implementation' (must be one of: dsl, sql, manual).",
                "'implementation' の指定が不正です（dsl / sql / manual のいずれか）。"
            ),
        };

        var requiresTable = new QueryToolOutcome
        {
            Status = QueryToolStatus.ListQueryRequiresTable,
        };

        foreach (
            var (formatter, suffix, expected) in new[]
            {
                (
                    QueryToolFormatterKind.English,
                    "english",
                    "query_name requires table_name (query names are unique only within a table)."
                ),
                (
                    QueryToolFormatterKind.LocalizedEn,
                    "localized-en",
                    "query_name requires table_name (query names are unique only within a table)."
                ),
                (
                    QueryToolFormatterKind.LocalizedJa,
                    "localized-ja",
                    "query_name を渡すときは table_name も指定してください（クエリ名はテーブルの中でだけ一意です）。"
                ),
            }
        )
        {
            yield return Row(
                    $"formatter-list-queries-requires-table-{suffix}",
                    "list_queries は、表を指さないクエリ名を断る",
                    formatter,
                    f => f.ListQueries(requiresTable),
                    requiresTable.Status
                )
                .Exact(expected);
        }

        foreach (var (shape, outcome, english, japanese) in cases)
        {
            var description = $"set_query の共通の失敗（{outcome.Status}）を整形する";

            yield return Row(
                    $"formatter-set-query-{shape}-english",
                    description,
                    QueryToolFormatterKind.English,
                    f => f.SetQuery(outcome)
                )
                .Exact(english);
            yield return Row(
                    $"formatter-set-query-{shape}-localized-en",
                    description,
                    QueryToolFormatterKind.LocalizedEn,
                    f => f.SetQuery(outcome)
                )
                .Exact(english);
            yield return Row(
                    $"formatter-set-query-{shape}-localized-ja",
                    description,
                    QueryToolFormatterKind.LocalizedJa,
                    f => f.SetQuery(outcome)
                )
                .Exact(japanese);
        }
    }

    // ---------------- 改行 ----------------

    /// <summary>
    /// 警告つきの成功・失敗・一覧の応答（共有コアを実際に呼んで作る）。改行が LF だけなことは全行に共通の表明が見る
    /// </summary>
    private static IEnumerable<QueryFormatterRow> LineEndingRows()
    {
        const string englishDescription =
            "set_query・list_queries の英語の応答は、成否や警告の有無に依らず改行を LF にそろえる";
        const string localizedDescription =
            "set_query・list_queries のチャットの応答は、成否や警告の有無に依らず改行を LF にそろえる";

        foreach (
            var (formatter, suffix, description, withAmount) in new[]
            {
                (QueryToolFormatterKind.English, "english", englishDescription, true),
                (QueryToolFormatterKind.LocalizedEn, "localized-en", localizedDescription, false),
                (QueryToolFormatterKind.LocalizedJa, "localized-ja", localizedDescription, false),
            }
        )
        {
            yield return Row(
                $"formatter-line-ending-set-query-with-warning-{suffix}",
                description,
                formatter,
                f => f.SetQuery(LineEndingOutcomes(withAmount).WithWarning),
                QueryToolStatus.Success
            );
            yield return Row(
                $"formatter-line-ending-set-query-failed-{suffix}",
                description,
                formatter,
                f => f.SetQuery(LineEndingOutcomes(withAmount).Failed),
                QueryToolStatus.ValidationFailed
            );
            yield return Row(
                $"formatter-line-ending-listing-{suffix}",
                description,
                formatter,
                f => f.Listing(LineEndingOutcomes(withAmount).Listing),
                QueryToolStatus.Success
            );
        }
    }

    /// <summary>
    /// orders（order_id PK・customer_id。<paramref name="withAmount"/> なら amount も）の図へ、警告つきで成功する
    /// set_query と失敗する set_query を当て、その後の一覧を取る（英語の元のテストは amount あり・チャットの元のテストは無し）
    /// </summary>
    private static (
        QueryToolOutcome WithWarning,
        QueryToolOutcome Failed,
        QueryListing Listing
    ) LineEndingOutcomes(bool withAmount)
    {
        var orders = new Entity { TableName = "orders" };
        orders.Columns.Add(
            new Column
            {
                Name = "order_id",
                DataType = "int",
                IsPrimaryKey = true,
            }
        );
        orders.Columns.Add(new Column { Name = "customer_id", DataType = "int" });

        if (withAmount)
        {
            orders.Columns.Add(new Column { Name = "amount", DataType = "decimal(10,2)" });
        }

        var diagram = new ErDiagram { TargetDbms = "sqlite" };
        diagram.Entities.Add(orders);

        var withWarning = QueryToolCore.SetQuery(
            diagram,
            JsonSerializer.SerializeToElement(
                new
                {
                    table_name = "orders",
                    query_name = "ByCustomer",
                    returns = "list",
                    parameters = new[]
                    {
                        new { name = "customerId", source_column = "customer_id" },
                    },
                    condition = "customer_id = 1",
                }
            ),
            QueryTypeTokens.All
        );
        var failed = QueryToolCore.SetQuery(
            diagram,
            JsonSerializer.SerializeToElement(
                new
                {
                    table_name = "orders",
                    query_name = "Broken",
                    returns = "list",
                    condition = "no_such_column = 1 AND",
                }
            ),
            QueryTypeTokens.All
        );

        if (withWarning.Warnings.Count == 0)
        {
            throw new XunitException("警告つきの成功を作れていない");
        }

        if (failed.Success)
        {
            throw new XunitException("失敗を作れていない");
        }

        return (withWarning, failed, QueryToolCore.ListQueries(diagram, default).Listing!);
    }

    // ---------------- 組み立て ----------------

    private static RowBuilder Row(
        string id,
        string description,
        QueryToolFormatterKind formatter,
        Func<QueryToolFormatter, string> render,
        QueryToolStatus? status = null
    ) => new(id, description, formatter, render, status);

    /// <summary>行の組み立て（期待を足し、暗黙の変換で行にする）</summary>
    private sealed class RowBuilder(
        string id,
        string description,
        QueryToolFormatterKind formatter,
        Func<QueryToolFormatter, string> render,
        QueryToolStatus? status
    )
    {
        private readonly List<QueryFormatterCheck> _checks = [];

        public RowBuilder Exact(string expected) =>
            Add(
                $"text == \"{expected}\"",
                observation =>
                    string.Equals(observation.Text, expected, StringComparison.Ordinal)
                        ? null
                        : "全文が違う"
            );

        public RowBuilder StartsWith(string prefix) =>
            Add(
                $"text starts with \"{prefix}\"",
                observation =>
                    observation.Text.StartsWith(prefix, StringComparison.Ordinal)
                        ? null
                        : "始まりが違う"
            );

        public RowBuilder Contains(params string[] fragments)
        {
            foreach (var fragment in fragments)
            {
                Add(
                    $"text contains \"{fragment}\"",
                    observation =>
                        observation.Text.Contains(fragment, StringComparison.Ordinal)
                            ? null
                            : "含まない"
                );
            }

            return this;
        }

        /// <summary>書式のカルチャ（<see cref="CultureScope.Cultures"/>）を替えて整形しても、インバリアントと同じ</summary>
        public RowBuilder CultureInvariant() =>
            Add(
                "text is culture invariant",
                observation =>
                    CultureScope.FindDifferences(observation.Render) is { Count: > 0 } differences
                        ? string.Join("; ", differences)
                        : null
            );

        private RowBuilder Add(string description, Func<QueryFormatterObservation, string?> verify)
        {
            _checks.Add(new QueryFormatterCheck(description, verify));
            return this;
        }

        public static implicit operator QueryFormatterRow(RowBuilder builder) =>
            new(
                builder.Id,
                builder.Description,
                builder.Formatter,
                builder.Status ?? builder.StatusFromRender(),
                builder.RenderWith,
                [.. builder._checks]
            );

        private string Id => id;

        private string Description => description;

        private QueryToolFormatterKind Formatter => formatter;

        private QueryToolStatus? Status => status;

        private Func<QueryToolFormatter, string> RenderWith => render;

        /// <summary>状態を宣言していない行は、整形器へ渡した結果の状態を読む（呼び出しを記録する整形器で 1 回だけ流す）</summary>
        /// <remarks>
        /// 表の静的な初期化で入力の結果を作るので、結果を製品の共有コア（<see cref="QueryToolCore"/>）で作る行は状態を宣言する
        /// （ここで製品のコードを流すと、変異テストで最初に表を触ったときの変異の下の値がプロセスの寿命のあいだ残る）。
        /// </remarks>
        private QueryToolStatus StatusFromRender()
        {
            QueryToolStatus? seen = null;
            var recorder = new QueryToolFormatter(
                outcome =>
                {
                    seen = outcome.Status;
                    return string.Empty;
                },
                outcome =>
                {
                    seen = outcome.Status;
                    return string.Empty;
                },
                outcome =>
                {
                    seen = outcome.Status;
                    return string.Empty;
                },
                _ =>
                {
                    seen = QueryToolStatus.Success;
                    return string.Empty;
                }
            );
            render(recorder);

            return seen
                ?? throw new InvalidOperationException($"行 {id} の整形が結果を渡していない");
        }
    }
}
