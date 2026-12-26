using System.Globalization;
using System.Text;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Mcp;
using QuickER.Model;

namespace QuickER.Mcp.Tools;

/// <summary>
/// 名前付きクエリツールの構造化結果（<see cref="QueryToolOutcome"/>）を英語テキストへ整形する MCP 面フォーマッタ
/// </summary>
/// <remarks>
/// 外部 AI エージェント向け MCP サーバの応答は中立言語（英語）が正本＝ヘッドレス実行の応答は UI 言語に
/// 依らず英語で固定する（DSL パーサ・生 SQL アナライザ由来の診断も
/// <see cref="QuickER.CodeGen.CSharp.Queries.QueryDiagnosticText.FormatEnglish"/> で英語描画する）。
/// 内蔵チャット面は対の日本語版フォーマッタ（<c>QueryToolLocalizedFormatter</c>）が UI 言語追従で描画する。
/// 本クラスの出力は分離前の <c>DocumentErDiagramToolHost.Queries</c> と
/// バイト等価（既存テストが文言をアサートしている）。<c>list_queries</c> のファイル由来の前置き
/// （新フォーマット警告）はファイル IO 層の責務のため、ホスト側が本体へ前置する。
/// </remarks>
public static class QueryToolEnglishFormatter
{
    /// <summary>使えない型の警告の後ろに付ける、保存したことと直すまでの影響</summary>
    private const string TypeUnusableConsequence =
        "The query was saved, but C# code generation stops with an error until the type is fixed.";

    /// <summary>set_query の結果を英語テキスト化する</summary>
    public static string FormatSetQuery(QueryToolOutcome outcome)
    {
        switch (outcome.Status)
        {
            case QueryToolStatus.Success:
                var result = new StringBuilder();
                result.Append(
                    $"{(outcome.WasUpdate ? "Updated" : "Added")} query '{outcome.QueryName}' on table '{outcome.TableName}' (returns {Lower(outcome.Returns!.Value)}, {Lower(outcome.Implementation!.Value)})."
                );

                foreach (var warning in outcome.Warnings)
                {
                    result.Append($"\n  Warning: {Describe(warning)}");
                }

                foreach (var note in outcome.Notes)
                {
                    result.Append($"\n  Note: {Describe(note)}");
                }

                return result.ToString();

            case QueryToolStatus.ValidationFailed:
                var sb = new StringBuilder();
                sb.Append(
                        $"Cannot set query '{outcome.QueryName}': validation failed. The file was not modified."
                    )
                    .Append('\n');

                foreach (var error in outcome.Errors)
                {
                    sb.Append($"  - {Describe(error)}").Append('\n');
                }

                return sb.ToString().TrimEnd();

            default:
                return FormatCommonFailure(outcome);
        }
    }

    /// <summary>remove_query の結果を英語テキスト化する</summary>
    public static string FormatRemoveQuery(QueryToolOutcome outcome)
    {
        return outcome.Status switch
        {
            QueryToolStatus.Success when outcome.RemovedOrphans == 1 =>
                $"Removed query '{outcome.QueryName}', which belonged to a table that is no longer in the diagram.",
            QueryToolStatus.Success when outcome.RemovedOrphans > 1 =>
                $"Removed {outcome.RemovedOrphans} queries named '{outcome.QueryName}', which belonged to tables that are no longer in the diagram.",
            QueryToolStatus.Success =>
                $"Removed query '{outcome.QueryName}' from table '{outcome.TableName}'.",
            _ => FormatCommonFailure(outcome),
        };
    }

    /// <summary>list_queries の結果を英語テキスト化する（新フォーマット警告はホストが前置する）</summary>
    public static string FormatListQueries(QueryToolOutcome outcome) =>
        outcome.Listing is { } listing ? FormatListing(listing) : FormatCommonFailure(outcome);

    /// <summary>list_queries の一覧本体を英語テキスト化する</summary>
    public static string FormatListing(QueryListing listing)
    {
        var sb = new StringBuilder();
        sb.Append($"Queries: {listing.TotalCount}").Append('\n');

        foreach (var group in listing.Groups)
        {
            sb.Append('\n');
            sb.Append(ToolResponseText.ToSingleLine($"[{group.TableName ?? "(unknown table)"}]"))
                .Append('\n');

            foreach (var query in group.Queries)
            {
                AppendQuerySummary(
                    sb,
                    query,
                    listing.IncludesSqlBodies,
                    isTableKnown: group.TableName is not null
                );
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>複数ツール共通の失敗（引数欠落・戻り形／実装方式不正・テーブル不在）を英語テキスト化する</summary>
    private static string FormatCommonFailure(QueryToolOutcome outcome)
    {
        return outcome.Status switch
        {
            QueryToolStatus.MissingArgument => "table_name and query_name are required.",
            QueryToolStatus.InvalidReturns =>
                "Invalid or missing 'returns' (must be one of: list, single, count, scalar, projection).",
            QueryToolStatus.InvalidImplementation =>
                "Invalid 'implementation' (must be one of: dsl, sql, manual).",
            QueryToolStatus.TableNotFound => $"Table '{outcome.TableName}' not found.",
            QueryToolStatus.QueryNotFound =>
                $"Query '{outcome.QueryName}' not found on table '{outcome.TableName}'.",
            QueryToolStatus.ListQueryRequiresTable =>
                "query_name requires table_name (query names are unique only within a table).",
            _ => $"Unexpected query tool status: {outcome.Status}",
        };
    }

    /// <summary>診断 1 件（エラー／警告共通）を英語メッセージへ整形する</summary>
    private static string Describe(QueryToolDiagnostic d)
    {
        return d.Code switch
        {
            QueryToolDiagnosticCode.ParameterMissingName =>
                "A parameter is missing its required 'name'.",
            QueryToolDiagnosticCode.ParameterTypeSourceExclusive =>
                $"Parameter '{d.Name}' must specify exactly one of 'type' or 'source_column'.",
            QueryToolDiagnosticCode.ParameterSourceColumnNotFound =>
                $"Parameter '{d.Name}': source_column '{d.Column}' not found in table '{d.Table}'.",
            QueryToolDiagnosticCode.ParameterSourceTableNotFound =>
                $"Parameter '{d.Name}': source_table '{d.Table}' not found.",
            QueryToolDiagnosticCode.ParameterSourceTableWithoutColumn =>
                $"Parameter '{d.Name}': source_table requires source_column.",
            QueryToolDiagnosticCode.ParameterInvalidOmitWhen =>
                $"Parameter '{d.Name}': omit_when must be 'null' or 'null_or_empty' (got '{d.Detail}').",
            QueryToolDiagnosticCode.ScalarRequiresScalarType =>
                "returns=scalar requires 'scalar_type'.",
            QueryToolDiagnosticCode.ProjectionRequiresResultTypeName =>
                "returns=projection requires 'result_type_name'.",
            QueryToolDiagnosticCode.ProjectionRequiresFields =>
                "returns=projection requires at least one entry in 'fields'.",
            QueryToolDiagnosticCode.OrderByInvalidForReturnShape =>
                $"order_by is only valid when returns is 'list', 'single', or 'projection' (got '{d.Detail}').",
            QueryToolDiagnosticCode.OrderByMissingColumn =>
                "An order_by entry is missing its required 'column'.",
            QueryToolDiagnosticCode.OrderByColumnNotFound =>
                $"order_by column '{d.Column}' not found in table '{d.Table}'.",
            QueryToolDiagnosticCode.ProjectionFieldMissingName =>
                "A projection field is missing its required 'name'.",
            QueryToolDiagnosticCode.ProjectionFieldTypeSourceExclusive =>
                $"Projection field '{d.Name}' must specify exactly one of 'type' or 'source_column'.",
            QueryToolDiagnosticCode.ProjectionFieldSourceColumnNotFound =>
                $"Projection field '{d.Name}': source_column '{d.Column}' not found in table '{d.Table}'.",
            QueryToolDiagnosticCode.ProjectionFieldSourceTableNotAccepted =>
                $"Projection field '{d.Name}': source_table is not accepted; a projection field takes a column of the query's own table.",
            QueryToolDiagnosticCode.UnknownSqlDialect =>
                $"Unknown SQL dialect '{d.Dialect}' (must be one of: {string.Join(", ", DialectNames.All)}).",
            QueryToolDiagnosticCode.SqlDialectNotString =>
                $"SQL for dialect '{d.Dialect}' must be a string.",
            // DSL パーサ・生 SQL アナライザの診断は、UI 言語に依らず中立言語（英語）で描画する
            QueryToolDiagnosticCode.ConditionDiagnostic =>
                $"Condition: {d.DetailText?.FormatEnglish()}",
            QueryToolDiagnosticCode.RawSqlDiagnostic =>
                $"{d.Dialect}: {d.DetailText?.FormatEnglish()}",
            QueryToolDiagnosticCode.ParameterUnusedInCondition =>
                $"Parameter '{d.Name}' is declared but not used in the condition.",
            QueryToolDiagnosticCode.ParameterTypeUnusable => ToolResponseText.ToSingleLine(
                $"Parameter '{d.Name}': {d.DetailText?.FormatEnglish()} {TypeUnusableConsequence}"
            ),
            QueryToolDiagnosticCode.ProjectionFieldTypeUnusable => ToolResponseText.ToSingleLine(
                $"Projection field '{d.Name}': {d.DetailText?.FormatEnglish()} {TypeUnusableConsequence}"
            ),
            QueryToolDiagnosticCode.ScalarTypeUnusable => ToolResponseText.ToSingleLine(
                $"scalar_type: {d.DetailText?.FormatEnglish()} {TypeUnusableConsequence}"
            ),
            QueryToolDiagnosticCode.ParameterEmptyOmissionUnusable =>
                $"Parameter '{d.Name}': omit_when 'null_or_empty' works only for a string, but this parameter's C# type is '{d.Detail}'; use omit_when 'null'. The query was saved, but C# code generation skips it until this is fixed.",
            // 生成時診断と同じ文言（規則と対象のクエリ名・名前を含む）を中立言語（英語）で描画する
            QueryToolDiagnosticCode.GenerationRule => d.DetailText?.FormatEnglish() ?? string.Empty,
            QueryToolDiagnosticCode.SqlIgnoredForImplementation =>
                $"'sql' is used only when implementation is 'sql' (got '{d.Detail}'); the SQL was not saved.",
            QueryToolDiagnosticCode.ConditionIgnoredForImplementation =>
                $"'condition' is used only when implementation is 'dsl' (got '{d.Detail}'); the condition was not saved.",
            QueryToolDiagnosticCode.SqlImplementationWithoutSql =>
                "implementation is 'sql' but no SQL was given for any dialect, so the generated code leaves the method to be written by hand (partial class) for every dialect.",
            QueryToolDiagnosticCode.OrderByRequiresDsl =>
                $"'order_by' is allowed only when implementation is 'dsl' (got '{d.Detail}').",
            QueryToolDiagnosticCode.ScalarTypeRequiresScalar =>
                $"'scalar_type' is allowed only when returns is 'scalar' (got '{d.Detail}').",
            QueryToolDiagnosticCode.ProjectionFieldsRequireProjection =>
                $"'fields' and 'result_type_name' are allowed only when returns is 'projection' (got '{d.Detail}').",
            QueryToolDiagnosticCode.SqlDialectNotImplemented =>
                $"The code generator implements raw SQL only for {string.Join(", ", CodeGenerationOptions.SupportedRepositoryDialects)}; the SQL for '{d.Dialect}' was saved, but for that dialect the method is generated as a contract to write by hand (partial class).",
            QueryToolDiagnosticCode.SqlDialectDuplicate =>
                $"'sql' gives dialect '{d.Detail}' more than once (keys that differ only in letter case, such as '{d.Dialect}'); give each dialect once.",
            QueryToolDiagnosticCode.SavedSqlDiagnostic =>
                $"The saved SQL for '{d.Dialect}', which this call did not give, does not fit the new definition: {d.DetailText?.FormatEnglish()} Give the parameters and paging it uses, give new SQL for '{d.Dialect}' in 'sql', or give an empty string there to remove it.",
            QueryToolDiagnosticCode.SqlDialectsKept => ToolResponseText.ToSingleLine(
                $"Kept the saved SQL that this call did not give: {d.Detail}."
            ),
            QueryToolDiagnosticCode.SqlDialectsRemoved => ToolResponseText.ToSingleLine(
                $"Removed the saved SQL: {d.Detail}."
            ),
            QueryToolDiagnosticCode.OmittedItemsRemoved =>
                $"Removed because this call did not give them: {d.Detail}. Only 'implementation' and 'sql' are kept when omitted; give the others again to keep them.",
            QueryToolDiagnosticCode.IncludeMissingTable =>
                "An includes entry is missing its required 'table'.",
            QueryToolDiagnosticCode.IncludeTableNotFound =>
                $"includes table '{d.Table}' not found in the diagram.",
            QueryToolDiagnosticCode.IncludeRelationshipNotFound => d.Detail is null
                ? $"includes table '{d.Table}' is not directly related to this table by a relationship that has a navigation (many-to-many and composite-key relationships have none)."
                : $"includes table '{d.Table}' has no relationship with constraint name '{d.Detail}' that this table can navigate.",
            QueryToolDiagnosticCode.IncludeInvalidEnd =>
                $"includes table '{d.Table}': end must be 'parent' or 'child' (got '{d.Detail}').",
            QueryToolDiagnosticCode.IncludeEndMismatch =>
                $"includes table '{d.Table}' is not a {d.Detail} of this table (the relationship runs the other way); omit 'end' or give the other value.",
            QueryToolDiagnosticCode.IncludeAmbiguous =>
                $"includes table '{d.Table}' is related to this table by more than one relationship ({d.Detail}); give 'constraint_name' to choose one.",
            QueryToolDiagnosticCode.IncludeUnsupportedShape =>
                $"'includes' is allowed only when returns is 'list' or 'single' and implementation is 'dsl' (got {d.Detail}).",
            QueryToolDiagnosticCode.IncludeGraphUnsupportedShape =>
                $"'include_graph' is allowed only when returns is 'list' or 'single' and implementation is 'dsl' (got {d.Detail}).",
            QueryToolDiagnosticCode.IncludeRelatedKeyNotSingle =>
                $"includes table '{d.Table}' does not have a single-column primary key; the generated repositories and the in-memory store read the rows an Include reaches by a single key, so it cannot be included.",
            QueryToolDiagnosticCode.IncludeDuplicate =>
                $"includes names the navigation to table '{d.Table}' more than once.",
            _ => $"Unexpected diagnostic: {d.Code}",
        };
    }

    /// <summary>クエリ 1 件の要約（戻り形・実装方式・条件／SQL・パラメータ等）をテキスト化する</summary>
    /// <remarks>
    /// <para>
    /// 1 行が 1 つの項目で、どの行も <c>Line</c> を通して利用者の文の改行を残さない（続きが行頭に出ると、偽のクエリや項目に読める）。
    /// 説明と条件は <c>set_query</c> で全体を書き戻すので、改行を含めば JSON の文字列で書く。名前・型の改行は手で編集した図に
    /// だけ現れるので、空白へ畳む。
    /// </para>
    /// <para>印・端・SQL の本文は、表示言語に依らず引数の綴りで書く（<see cref="QueryListingText"/>）。</para>
    /// </remarks>
    /// <param name="sb">書き込む先</param>
    /// <param name="query">クエリ</param>
    /// <param name="includesSqlBodies">SQL の本文を書くか（書かなければ方言と文字数）</param>
    /// <param name="isTableKnown">クエリの表が図にあるか（無ければ、表の名前で指せないので本文の読み方を案内しない）</param>
    private static void AppendQuerySummary(
        StringBuilder sb,
        QueryListingItem query,
        bool includesSqlBodies,
        bool isTableKnown
    )
    {
        Line($"  - {query.Name}: {Lower(query.Returns)}, {Lower(query.Implementation)}");

        if (query.Description is not null)
        {
            Line($"      description: {ToolResponseText.ToSingleLineOrJson(query.Description)}");
        }

        if (query.Returns == QueryReturnShape.Scalar && query.ScalarType is not null)
        {
            Line($"      scalar type: {query.ScalarType}");
        }

        if (query.Implementation == QueryImplementationKind.Dsl && query.Condition is not null)
        {
            Line($"      condition: {ToolResponseText.ToSingleLineOrJson(query.Condition)}");
        }
        else if (query.Implementation == QueryImplementationKind.Sql && query.Sql.Count > 0)
        {
            if (includesSqlBodies)
            {
                foreach (var sql in query.Sql)
                {
                    Line("      " + QueryListingText.SqlBody(sql));
                }
            }
            else
            {
                Line("      " + DescribeSqlSizes(query.Sql, isTableKnown));
            }
        }

        if (query.Parameters.Count > 0)
        {
            var parts = string.Join(", ", query.Parameters.Select(DescribeParameter));
            Line($"      parameters: {parts}");
        }

        if (query.OrderBy.Count > 0)
        {
            var parts = string.Join(", ", query.OrderBy.Select(DescribeOrdering));
            Line($"      order by: {parts}");
        }

        if (query.HasPaging)
        {
            Line("      paging: yes");
        }

        if (query.Includes.Count > 0)
        {
            var parts = string.Join(", ", query.Includes.Select(DescribeInclude));
            Line($"      includes: {parts}");
        }

        if (query.IncludeGraph)
        {
            Line("      include graph: yes");
        }

        if (query.Returns == QueryReturnShape.Projection)
        {
            Line($"      result type: {query.ResultTypeName}");

            if (query.Fields.Count > 0)
            {
                var parts = string.Join(", ", query.Fields.Select(DescribeField));
                Line($"      fields: {parts}");
            }
        }

        void Line(string text) => sb.Append(ToolResponseText.ToSingleLine(text)).Append('\n');
    }

    /// <summary>方言ごとの SQL の文字数と、本文の読み方の案内</summary>
    private static string DescribeSqlSizes(IReadOnlyList<QueryListingSql> sql, bool isTableKnown)
    {
        var sizes = string.Join(
            ", ",
            sql.Select(item =>
                $"{item.Dialect} ({item.Body.Length.ToString(CultureInfo.InvariantCulture)} chars)"
            )
        );

        return isTableKnown
            ? $"sql: {sizes}; pass table_name and query_name to read the SQL"
            : $"sql: {sizes}";
    }

    /// <summary>パラメータ 1 件を「名前: 型（または列参照）」と印に整形する</summary>
    private static string DescribeParameter(QueryListingParameter parameter)
    {
        // ほかの表の列から借りたパラメータは「表.列」で書く（クエリの表の列は列名だけ）
        var table = parameter.SourceTableName is { } source ? source + "." : string.Empty;
        var typeText = parameter.IsColumnReference
            ? $"column {table}{parameter.ColumnName ?? "(unknown)"}"
            : parameter.Type ?? "(untyped)";

        return $"{parameter.Name}: {typeText}{QueryListingText.ParameterMarks(parameter)}";
    }

    /// <summary>並び順 1 件を「列名 [desc]」に整形する</summary>
    private static string DescribeOrdering(QueryListingOrder ordering) =>
        (ordering.ColumnName ?? "(unknown)") + QueryListingText.Direction(ordering);

    /// <summary>Include 1 件を「表 (parent|child, 制約名)」に整形する（図に無いリレーションは表名の代わりにその旨）</summary>
    private static string DescribeInclude(QueryListingInclude include)
    {
        var table = include.TableName ?? "(missing relationship)";
        var end = QueryListingText.End(include);

        return include.ConstraintName is null
            ? $"{table} ({end})"
            : $"{table} ({end}, {include.ConstraintName})";
    }

    /// <summary>射影フィールド 1 件を「名前: 型（または列参照）」と NULL の指定に整形する</summary>
    private static string DescribeField(QueryListingField field)
    {
        var typeText = field.IsColumnReference
            ? $"column {field.ColumnName ?? "(unknown)"}"
            : field.Type ?? "(untyped)";

        return $"{field.Name}: {typeText}{QueryListingText.FieldMarks(field)}";
    }

    /// <summary>列挙値を小文字表記へ（戻り形・実装方式の表示・応答用。言語非依存トークン）</summary>
    private static string Lower<TEnum>(TEnum value)
        where TEnum : struct, Enum => value.ToString().ToLowerInvariant();
}
