using System.Text;
using QuickER.AI.Chat.Resources;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Mcp;
using QuickER.Mcp.Tools;
using QuickER.Model;

namespace QuickER.AI.Chat;

/// <summary>
/// 名前付きクエリツールの構造化結果（<see cref="QueryToolOutcome"/>）を、UI カルチャに追従する
/// テキストへ整形する内蔵チャット面のフォーマッタ
/// </summary>
/// <remarks>
/// <para>
/// MCP 面の英語専用フォーマッタ（<see cref="QueryToolEnglishFormatter"/>）と対を成す。文言は AI.Chat の
/// resx（中立＝英語 / <c>ja</c> サテライト＝日本語）から解決するため、アプリの表示言語に追従する。
/// 構造（インデント・戻り形／実装方式の小文字トークン）は言語非依存のためコード側にリテラルで残す。
/// </para>
/// <para>
/// DSL パーサ・生 SQL アナライザの診断（<see cref="QueryToolDiagnostic.DetailText"/>）は描画前の
/// 資源キー＋書式引数で届くため、本フォーマッタは UI 言語（カルチャ未指定＝現在の UI 言語）で描画する。
/// 同じ診断を MCP 面は英語固定で描画する。
/// </para>
/// </remarks>
public static class QueryToolLocalizedFormatter
{
    /// <summary>set_query の結果をローカライズテキスト化する</summary>
    public static string FormatSetQuery(QueryToolOutcome outcome)
    {
        switch (outcome.Status)
        {
            case QueryToolStatus.Success:
                var result = new StringBuilder();
                var template = outcome.WasUpdate
                    ? Strings.QueryTool_SetSuccessUpdated
                    : Strings.QueryTool_SetSuccessAdded;
                result.Append(
                    string.Format(
                        template,
                        outcome.QueryName,
                        outcome.TableName,
                        Lower(outcome.Returns!.Value),
                        Lower(outcome.Implementation!.Value)
                    )
                );

                foreach (var warning in outcome.Warnings)
                {
                    result.Append(
                        "\n  " + string.Format(Strings.QueryTool_Warning, Describe(warning))
                    );
                }

                return result.ToString();

            case QueryToolStatus.ValidationFailed:
                var sb = new StringBuilder();
                sb.Append(string.Format(Strings.QueryTool_SetValidationFailed, outcome.QueryName))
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

    /// <summary>remove_query の結果をローカライズテキスト化する</summary>
    public static string FormatRemoveQuery(QueryToolOutcome outcome)
    {
        return outcome.Status switch
        {
            QueryToolStatus.Success when outcome.RemovedOrphans == 1 => string.Format(
                Strings.QueryTool_RemoveOrphanSuccess,
                outcome.QueryName
            ),
            QueryToolStatus.Success when outcome.RemovedOrphans > 1 => string.Format(
                Strings.QueryTool_RemoveOrphansSuccess,
                outcome.RemovedOrphans,
                outcome.QueryName
            ),
            QueryToolStatus.Success => string.Format(
                Strings.QueryTool_RemoveSuccess,
                outcome.QueryName,
                outcome.TableName
            ),
            QueryToolStatus.QueryNotFound => string.Format(
                Strings.QueryTool_QueryNotFound,
                outcome.QueryName,
                outcome.TableName
            ),
            _ => FormatCommonFailure(outcome),
        };
    }

    /// <summary>list_queries の一覧本体をローカライズテキスト化する</summary>
    public static string FormatListing(QueryListing listing)
    {
        var sb = new StringBuilder();
        sb.Append(string.Format(Strings.QueryTool_ListHeader, listing.TotalCount)).Append('\n');

        foreach (var group in listing.Groups)
        {
            sb.Append('\n');
            sb.Append(
                    ToolResponseText.ToSingleLine(
                        $"[{group.TableName ?? Strings.QueryTool_UnknownEntity}]"
                    )
                )
                .Append('\n');

            foreach (var query in group.Queries)
            {
                AppendQuerySummary(sb, query);
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>複数ツール共通の失敗（引数欠落・戻り形／実装方式不正・テーブル不在）をローカライズテキスト化する</summary>
    private static string FormatCommonFailure(QueryToolOutcome outcome)
    {
        return outcome.Status switch
        {
            QueryToolStatus.MissingArgument => Strings.QueryTool_MissingArgument,
            QueryToolStatus.InvalidReturns => Strings.QueryTool_InvalidReturns,
            QueryToolStatus.InvalidImplementation => Strings.QueryTool_InvalidImplementation,
            QueryToolStatus.TableNotFound => string.Format(
                Strings.QueryTool_TableNotFound,
                outcome.TableName
            ),
            _ => string.Format(Strings.QueryTool_UnexpectedStatus, outcome.Status),
        };
    }

    /// <summary>診断 1 件（エラー／警告共通）をローカライズメッセージへ整形する</summary>
    private static string Describe(QueryToolDiagnostic d)
    {
        return d.Code switch
        {
            QueryToolDiagnosticCode.ParameterMissingName =>
                Strings.QueryTool_Diag_ParameterMissingName,
            QueryToolDiagnosticCode.ParameterTypeSourceExclusive => string.Format(
                Strings.QueryTool_Diag_ParameterTypeSourceExclusive,
                d.Name
            ),
            QueryToolDiagnosticCode.ParameterSourceColumnNotFound => string.Format(
                Strings.QueryTool_Diag_ParameterSourceColumnNotFound,
                d.Name,
                d.Column,
                d.Table
            ),
            QueryToolDiagnosticCode.ParameterSourceTableNotFound => string.Format(
                Strings.QueryTool_Diag_ParameterSourceTableNotFound,
                d.Name,
                d.Table
            ),
            QueryToolDiagnosticCode.ParameterSourceTableWithoutColumn => string.Format(
                Strings.QueryTool_Diag_ParameterSourceTableWithoutColumn,
                d.Name
            ),
            QueryToolDiagnosticCode.ParameterInvalidOmitWhen => string.Format(
                Strings.QueryTool_Diag_ParameterInvalidOmitWhen,
                d.Name,
                d.Detail
            ),
            QueryToolDiagnosticCode.ScalarRequiresScalarType =>
                Strings.QueryTool_Diag_ScalarRequiresScalarType,
            QueryToolDiagnosticCode.ProjectionRequiresResultTypeName =>
                Strings.QueryTool_Diag_ProjectionRequiresResultTypeName,
            QueryToolDiagnosticCode.ProjectionRequiresFields =>
                Strings.QueryTool_Diag_ProjectionRequiresFields,
            QueryToolDiagnosticCode.OrderByInvalidForReturnShape => string.Format(
                Strings.QueryTool_Diag_OrderByInvalidForReturnShape,
                d.Detail
            ),
            QueryToolDiagnosticCode.OrderByMissingColumn =>
                Strings.QueryTool_Diag_OrderByMissingColumn,
            QueryToolDiagnosticCode.OrderByColumnNotFound => string.Format(
                Strings.QueryTool_Diag_OrderByColumnNotFound,
                d.Column,
                d.Table
            ),
            QueryToolDiagnosticCode.ProjectionFieldMissingName =>
                Strings.QueryTool_Diag_ProjectionFieldMissingName,
            QueryToolDiagnosticCode.ProjectionFieldTypeSourceExclusive => string.Format(
                Strings.QueryTool_Diag_ProjectionFieldTypeSourceExclusive,
                d.Name
            ),
            QueryToolDiagnosticCode.ProjectionFieldSourceColumnNotFound => string.Format(
                Strings.QueryTool_Diag_ProjectionFieldSourceColumnNotFound,
                d.Name,
                d.Column,
                d.Table
            ),
            QueryToolDiagnosticCode.ProjectionFieldSourceTableNotAccepted => string.Format(
                Strings.QueryTool_Diag_ProjectionFieldSourceTableNotAccepted,
                d.Name
            ),
            QueryToolDiagnosticCode.UnknownSqlDialect => string.Format(
                Strings.QueryTool_Diag_UnknownSqlDialect,
                d.Dialect,
                string.Join(", ", DialectNames.All)
            ),
            QueryToolDiagnosticCode.SqlDialectNotString => string.Format(
                Strings.QueryTool_Diag_SqlDialectNotString,
                d.Dialect
            ),
            // DSL パーサ・生 SQL アナライザの診断は、内蔵チャット面では UI 言語に追従して描画する
            QueryToolDiagnosticCode.ConditionDiagnostic => string.Format(
                Strings.QueryTool_Diag_Condition,
                d.DetailText?.Format(null)
            ),
            QueryToolDiagnosticCode.RawSqlDiagnostic => string.Format(
                Strings.QueryTool_Diag_RawSql,
                d.Dialect,
                d.DetailText?.Format(null)
            ),
            QueryToolDiagnosticCode.ParameterUnusedInCondition => string.Format(
                Strings.QueryTool_Diag_ParameterUnusedInCondition,
                d.Name
            ),
            QueryToolDiagnosticCode.ParameterTypeUnusable => ToolResponseText.ToSingleLine(
                string.Format(
                    Strings.QueryTool_Diag_ParameterTypeUnusable,
                    d.Name,
                    d.DetailText?.Format(null)
                )
            ),
            QueryToolDiagnosticCode.ParameterEmptyOmissionUnusable => string.Format(
                Strings.QueryTool_Diag_ParameterEmptyOmissionUnusable,
                d.Name,
                d.Detail
            ),
            QueryToolDiagnosticCode.ProjectionFieldTypeUnusable => ToolResponseText.ToSingleLine(
                string.Format(
                    Strings.QueryTool_Diag_ProjectionFieldTypeUnusable,
                    d.Name,
                    d.DetailText?.Format(null)
                )
            ),
            QueryToolDiagnosticCode.ScalarTypeUnusable => ToolResponseText.ToSingleLine(
                string.Format(Strings.QueryTool_Diag_ScalarTypeUnusable, d.DetailText?.Format(null))
            ),
            // 生成時診断と同じ文言（規則と対象のクエリ名・名前を含む）を UI 言語で描画する
            QueryToolDiagnosticCode.GenerationRule => d.DetailText?.Format(null) ?? string.Empty,
            QueryToolDiagnosticCode.SqlIgnoredForImplementation => string.Format(
                Strings.QueryTool_Diag_SqlIgnoredForImplementation,
                d.Detail
            ),
            QueryToolDiagnosticCode.ConditionIgnoredForImplementation => string.Format(
                Strings.QueryTool_Diag_ConditionIgnoredForImplementation,
                d.Detail
            ),
            QueryToolDiagnosticCode.SqlImplementationWithoutSql =>
                Strings.QueryTool_Diag_SqlImplementationWithoutSql,
            QueryToolDiagnosticCode.ScalarTypeRequiresScalar => string.Format(
                Strings.QueryTool_Diag_ScalarTypeRequiresScalar,
                d.Detail
            ),
            QueryToolDiagnosticCode.ProjectionFieldsRequireProjection => string.Format(
                Strings.QueryTool_Diag_ProjectionFieldsRequireProjection,
                d.Detail
            ),
            QueryToolDiagnosticCode.OrderByRequiresDsl => string.Format(
                Strings.QueryTool_Diag_OrderByRequiresDsl,
                d.Detail
            ),
            QueryToolDiagnosticCode.SqlDialectNotImplemented => string.Format(
                Strings.QueryTool_Diag_SqlDialectNotImplemented,
                string.Join(", ", CodeGenerationOptions.SupportedRepositoryDialects),
                d.Dialect
            ),
            QueryToolDiagnosticCode.SqlDialectDuplicate => string.Format(
                Strings.QueryTool_Diag_SqlDialectDuplicate,
                d.Detail,
                d.Dialect
            ),
            QueryToolDiagnosticCode.IncludeMissingTable =>
                Strings.QueryTool_Diag_IncludeMissingTable,
            QueryToolDiagnosticCode.IncludeTableNotFound => string.Format(
                Strings.QueryTool_Diag_IncludeTableNotFound,
                d.Table
            ),
            QueryToolDiagnosticCode.IncludeRelationshipNotFound => d.Detail is null
                ? string.Format(Strings.QueryTool_Diag_IncludeRelationshipNotFound, d.Table)
                : string.Format(
                    Strings.QueryTool_Diag_IncludeRelationshipNotFoundByName,
                    d.Table,
                    d.Detail
                ),
            QueryToolDiagnosticCode.IncludeInvalidEnd => string.Format(
                Strings.QueryTool_Diag_IncludeInvalidEnd,
                d.Table,
                d.Detail
            ),
            QueryToolDiagnosticCode.IncludeEndMismatch => string.Format(
                Strings.QueryTool_Diag_IncludeEndMismatch,
                d.Table,
                d.Detail
            ),
            QueryToolDiagnosticCode.IncludeAmbiguous => string.Format(
                Strings.QueryTool_Diag_IncludeAmbiguous,
                d.Table,
                d.Detail
            ),
            QueryToolDiagnosticCode.IncludeUnsupportedShape => string.Format(
                Strings.QueryTool_Diag_IncludeUnsupportedShape,
                d.Detail
            ),
            QueryToolDiagnosticCode.IncludeGraphUnsupportedShape => string.Format(
                Strings.QueryTool_Diag_IncludeGraphUnsupportedShape,
                d.Detail
            ),
            QueryToolDiagnosticCode.IncludeRelatedKeyNotSingle => string.Format(
                Strings.QueryTool_Diag_IncludeRelatedKeyNotSingle,
                d.Table
            ),
            QueryToolDiagnosticCode.IncludeDuplicate => string.Format(
                Strings.QueryTool_Diag_IncludeDuplicate,
                d.Table
            ),
            _ => string.Format(Strings.QueryTool_Diag_Unexpected, d.Code),
        };
    }

    /// <summary>クエリ 1 件の要約（戻り形・実装方式・条件／SQL・パラメータ等）をテキスト化する</summary>
    /// <remarks>名前・説明・条件は利用者の文なので、改行を空白へ畳んで 1 行に収める（続きが行頭に出て偽の項目に読めないように。英語の整形と同じ）。</remarks>
    private static void AppendQuerySummary(StringBuilder sb, QueryListingItem query)
    {
        sb.Append(
                ToolResponseText.ToSingleLine(
                    $"  - {query.Name}: {Lower(query.Returns)}, {Lower(query.Implementation)}"
                )
            )
            .Append('\n');

        if (query.Description is not null)
        {
            sb.Append(
                    $"      {string.Format(Strings.QueryTool_ListDescription, ToolResponseText.ToSingleLine(query.Description))}"
                )
                .Append('\n');
        }

        if (query.Returns == QueryReturnShape.Scalar && query.ScalarType is not null)
        {
            sb.Append($"      {string.Format(Strings.QueryTool_ListScalarType, query.ScalarType)}")
                .Append('\n');
        }

        if (query.Implementation == QueryImplementationKind.Dsl && query.Condition is not null)
        {
            sb.Append(
                    $"      {string.Format(Strings.QueryTool_ListCondition, ToolResponseText.ToSingleLine(query.Condition))}"
                )
                .Append('\n');
        }
        else if (query.Implementation == QueryImplementationKind.Sql && query.SqlDialects.Count > 0)
        {
            sb.Append(
                    $"      {string.Format(Strings.QueryTool_ListSqlDialects, string.Join(", ", query.SqlDialects))}"
                )
                .Append('\n');
        }

        if (query.Parameters.Count > 0)
        {
            var parts = query.Parameters.Select(DescribeParameter);
            sb.Append(
                    $"      {string.Format(Strings.QueryTool_ListParameters, string.Join(", ", parts))}"
                )
                .Append('\n');
        }

        if (query.OrderBy.Count > 0)
        {
            var parts = query.OrderBy.Select(DescribeOrdering);
            sb.Append(
                    $"      {string.Format(Strings.QueryTool_ListOrderBy, string.Join(", ", parts))}"
                )
                .Append('\n');
        }

        if (query.HasPaging)
        {
            sb.Append($"      {Strings.QueryTool_ListPaging}").Append('\n');
        }

        if (query.Includes.Count > 0)
        {
            var parts = query.Includes.Select(DescribeInclude);
            sb.Append(
                    ToolResponseText.ToSingleLine(
                        $"      {string.Format(Strings.QueryTool_ListIncludes, string.Join(", ", parts))}"
                    )
                )
                .Append('\n');
        }

        if (query.IncludeGraph)
        {
            sb.Append($"      {Strings.QueryTool_ListIncludeGraph}").Append('\n');
        }

        if (query.Returns == QueryReturnShape.Projection)
        {
            sb.Append(
                    $"      {string.Format(Strings.QueryTool_ListResultType, query.ResultTypeName)}"
                )
                .Append('\n');

            if (query.Fields.Count > 0)
            {
                var parts = query.Fields.Select(DescribeField);
                sb.Append(
                        $"      {string.Format(Strings.QueryTool_ListFields, string.Join(", ", parts))}"
                    )
                    .Append('\n');
            }
        }
    }

    /// <summary>パラメータ 1 件を「名前: 型（または列参照）［(list)］」に整形する</summary>
    private static string DescribeParameter(QueryListingParameter parameter)
    {
        // ほかの表の列から借りたパラメータは「表.列」で書く（クエリの表の列は列名だけ）
        var typeText = parameter.IsColumnReference
            ? string.Format(
                Strings.QueryTool_ColumnRef,
                (parameter.SourceTableName is { } table ? table + "." : string.Empty)
                    + (parameter.ColumnName ?? Strings.QueryTool_Unknown)
            )
            : parameter.Type ?? Strings.QueryTool_Untyped;
        var list = parameter.IsList ? Strings.QueryTool_ListSuffix : string.Empty;
        var omission = parameter.OmitWhen switch
        {
            QueryParameterOmission.WhenNull => Strings.QueryTool_OmitWhenNullSuffix,
            QueryParameterOmission.WhenNullOrEmpty => Strings.QueryTool_OmitWhenNullOrEmptySuffix,
            _ => string.Empty,
        };
        var allowNull = parameter.AllowNull ? Strings.QueryTool_AllowNullSuffix : string.Empty;

        return $"{parameter.Name}: {typeText}{list}{omission}{allowNull}";
    }

    /// <summary>並び順 1 件を「列名 [desc]」に整形する</summary>
    private static string DescribeOrdering(QueryListingOrder ordering)
    {
        var name = ordering.ColumnName ?? Strings.QueryTool_Unknown;

        return ordering.Descending ? string.Format(Strings.QueryTool_OrderDesc, name) : name;
    }

    /// <summary>Include 1 件を「表 (親|子, 制約名)」に整形する（図に無いリレーションは表名の代わりにその旨）</summary>
    private static string DescribeInclude(QueryListingInclude include)
    {
        var end =
            include.End == QueryIncludeEnd.Parent
                ? Strings.QueryTool_IncludeParent
                : Strings.QueryTool_IncludeChild;
        var table = include.TableName ?? Strings.QueryTool_IncludeMissingRelationship;

        return include.ConstraintName is null
            ? $"{table} ({end})"
            : $"{table} ({end}, {include.ConstraintName})";
    }

    /// <summary>射影フィールド 1 件を「名前: 型（または列参照）」に整形する</summary>
    private static string DescribeField(QueryListingField field)
    {
        var typeText = field.IsColumnReference
            ? string.Format(
                Strings.QueryTool_ColumnRef,
                field.ColumnName ?? Strings.QueryTool_Unknown
            )
            : field.Type ?? Strings.QueryTool_Untyped;

        return $"{field.Name}: {typeText}";
    }

    /// <summary>列挙値を小文字表記へ（戻り形・実装方式の表示・応答用。言語非依存トークン）</summary>
    private static string Lower<TEnum>(TEnum value)
        where TEnum : struct, Enum => value.ToString().ToLowerInvariant();
}
