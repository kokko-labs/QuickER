using System.Text.Json;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.Dialects;
using QuickER.Model;
using static QuickER.Mcp.ToolArguments;
using static QuickER.Mcp.Tools.SchemaLookup;

namespace QuickER.Mcp.Tools;

/// <summary>
/// 名前付きクエリツール（set_query / list_queries / remove_query）の実行コア
/// </summary>
/// <remarks>
/// <para>
/// 面（MCP ファイルホスト / 内蔵チャット）に依らない共有部品。入力は意味モデル（<see cref="ErDiagram"/>）と
/// 引数 JSON、出力は表示文字列を含まない構造化結果（<see cref="QueryToolOutcome"/>）。文字列化・ファイル IO は
/// 面側の責務で、本コアは <see cref="ErDiagram.Queries"/> の更新までを担う（成功時のみ変更・失敗時は無変更）。
/// </para>
/// <para>
/// 検証の意味論は生成側（<c>QuickER.CodeGen.CSharp</c> の <c>CSharpGenerationModelBuilder.Queries</c>）・
/// GUI のクエリ定義ダイアログと揃える：DSL は <see cref="QueryConditionParser"/>、生 SQL は
/// <see cref="RawSqlAnalyzer"/> を用い、未宣言パラメータは保存拒否・未使用パラメータ／複文は警告のみ。
/// 生成で必ずエラーになる構造規則（メソッド名・予約名・重複・識別子・戻り形と実装方式・ページングの整合）は
/// 生成器と同じ <see cref="QueryDefinitionRules.Validate"/> を通し、違反があれば保存しない。
/// 型トークンが図の方言で使えるかは、面が渡す <see cref="IQueryTypeTokenResolver"/> に聞いて警告だけを出す（保存は断らない。
/// 確定を止めない GUI のクエリ定義ダイアログと同じ）。文字列でない型の <c>null_or_empty</c> も、同じ口で型を引いて警告だけを出す。
/// 条件と列の型の整合は見ず、生成時の検証に任せる。
/// </para>
/// </remarks>
public static class QueryToolCore
{
    /// <summary>クエリ定義を upsert するツールの名前（正本は <see cref="ErDiagramToolNames"/>）</summary>
    public const string SetQueryToolName = ErDiagramToolNames.SetQuery;

    /// <summary>クエリ定義を一覧するツール（読み取り系）の名前（正本は <see cref="ErDiagramToolNames"/>）</summary>
    public const string ListQueriesToolName = ErDiagramToolNames.ListQueries;

    /// <summary>クエリ定義を 1 件削除するツールの名前（正本は <see cref="ErDiagramToolNames"/>）</summary>
    public const string RemoveQueryToolName = ErDiagramToolNames.RemoveQuery;

    // ---------------- set_query ----------------

    /// <summary>
    /// 名前付きクエリ定義を 1 件 upsert する。(<c>table_name</c>, <c>query_name</c>) で照合し、既存があれば
    /// 置き換え（<see cref="QueryDefinition.Id"/> は温存）、なければ追加する。検証エラー時は図を変更しない
    /// </summary>
    /// <remarks>
    /// 既存のクエリで省いた項目のうち、実装方式と SQL（方言ごと）だけを据え置く。SQL は長くて一覧に本文が出ないので、渡し忘れで
    /// 消すと戻せない。ほかの項目は消え、答えが名指しする（<see cref="QueryRewriteOmissions"/>）。
    /// </remarks>
    /// <param name="diagram">更新する図</param>
    /// <param name="args">ツールの引数</param>
    /// <param name="typeTokens">型トークンの判定（省略できない。省略できる形にすると、渡し忘れた面だけ警告が黙って消える）</param>
    public static QueryToolOutcome SetQuery(
        ErDiagram diagram,
        JsonElement args,
        IQueryTypeTokenResolver typeTokens
    )
    {
        ArgumentNullException.ThrowIfNull(typeTokens);

        var tableName = GetString(args, "table_name");
        var queryName = GetString(args, "query_name");

        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(queryName))
        {
            return new QueryToolOutcome { Status = QueryToolStatus.MissingArgument };
        }

        // クエリ名は保存する形（前後の空白を除いた形）で扱う（上書きの照合・応答・保存が同じ名前になる）
        queryName = SchemaNames.ToStoredForm(queryName);
        var entity = FindEntity(diagram, tableName);

        if (entity is null)
        {
            return new QueryToolOutcome
            {
                Status = QueryToolStatus.TableNotFound,
                TableName = tableName,
                QueryName = queryName,
            };
        }

        // 戻り形（必須）・実装方式（既定 dsl）を先に確定する（以降の構造検証がこれらに依存するため）
        var returnsInput = GetString(args, "returns");

        if (!TryParseReturnShape(returnsInput, out var returns))
        {
            return new QueryToolOutcome
            {
                Status = QueryToolStatus.InvalidReturns,
                TableName = tableName,
                QueryName = queryName,
            };
        }

        // ---- upsert の相手。省いた実装方式と SQL を据え置くので、検証より前に引く ----
        var existing = diagram.Queries.FirstOrDefault(query =>
            query.EntityId == entity.Id && SchemaNames.AreSame(query.Name, queryName)
        );

        if (
            !TryParseImplementation(
                GetString(args, "implementation"),
                existing?.Implementation ?? QueryImplementationKind.Dsl,
                out var implementation
            )
        )
        {
            return new QueryToolOutcome
            {
                Status = QueryToolStatus.InvalidImplementation,
                TableName = tableName,
                QueryName = queryName,
            };
        }

        var description = GetString(args, "description") ?? string.Empty;
        // 型トークンの前後の空白は除いて扱う（GUI のクエリ定義ダイアログと同じ）
        var scalarType = GetString(args, "scalar_type")?.Trim();
        var condition = GetString(args, "condition");
        var resultTypeName = GetString(args, "result_type_name");
        var paging = GetBool(args, "paging") ?? false;
        var includeGraph = GetBool(args, "include_graph") ?? false;

        var errors = new List<QueryToolDiagnostic>();
        var warnings = new List<QueryToolDiagnostic>();

        var parameters = BuildParameters(args, diagram, entity, tableName, errors);
        var orderBy = BuildOrderBy(args, entity, tableName, errors);
        var fields = BuildFields(args, entity, tableName, errors);
        var givenSql = ReadSql(args, implementation, errors, warnings);
        var merged = MergeSql(existing, givenSql, implementation);
        var includes = BuildIncludes(args, diagram, entity, errors);

        // ---- DSL 構文・参照検証（implementation=dsl） ----
        if (implementation == QueryImplementationKind.Dsl)
        {
            AddDslDiagnostics(condition, entity, parameters, errors, warnings);
        }

        // ---- 生 SQL 静的検証（implementation=sql）。未宣言＝拒否・未使用／複文＝警告のみ ----
        if (implementation == QueryImplementationKind.Sql)
        {
            AddSqlDiagnostics(merged, parameters, paging, errors, warnings);
        }

        // ---- 実装方式に合わない入力（拒否はせず、使わないことを警告で知らせる） ----
        // GUI のクエリ定義ダイアログと同じく、sql 方式以外では SQL を保存しない（condition は従来から dsl のときだけ保存）
        var implementationText = implementation.ToString().ToLowerInvariant();

        if (
            implementation != QueryImplementationKind.Sql
            && givenSql.Values.Any(body => !string.IsNullOrWhiteSpace(body))
        )
        {
            warnings.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.SqlIgnoredForImplementation,
                    Detail: implementationText
                )
            );
        }

        // ---- 戻り形・実装方式で使わない欄（断る） ----
        // GUI のクエリ定義ダイアログはこれらの欄を表示せず書き出さないので、図の中身をそろえ、入力の誤りを知らせる。
        // sql・condition は警告で保存しないが、こちらは includes と同じく断る
        if (implementation != QueryImplementationKind.Dsl && orderBy.Count > 0)
        {
            errors.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.OrderByRequiresDsl,
                    Detail: implementationText
                )
            );
        }

        if (returns != QueryReturnShape.Scalar && !string.IsNullOrWhiteSpace(scalarType))
        {
            errors.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.ScalarTypeRequiresScalar,
                    Detail: returnsInput
                )
            );
        }

        if (
            returns != QueryReturnShape.Projection
            && (fields.Count > 0 || !string.IsNullOrWhiteSpace(resultTypeName))
        )
        {
            errors.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.ProjectionFieldsRequireProjection,
                    Detail: returnsInput
                )
            );
        }

        if (implementation != QueryImplementationKind.Dsl && !string.IsNullOrWhiteSpace(condition))
        {
            warnings.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.ConditionIgnoredForImplementation,
                    Detail: implementationText
                )
            );
        }

        // 中身のある SQL が 1 方言も無ければ、生成は全方言で手動実装（partial）になる
        if (implementation == QueryImplementationKind.Sql && merged.Sql.Count == 0)
        {
            warnings.Add(
                new QueryToolDiagnostic(QueryToolDiagnosticCode.SqlImplementationWithoutSql)
            );
        }

        var definition = new QueryDefinition
        {
            Id = existing?.Id ?? Guid.NewGuid(),
            EntityId = entity.Id,
            Name = queryName,
            Description = description,
            Returns = returns,
            ScalarType = string.IsNullOrWhiteSpace(scalarType) ? null : scalarType,
            Parameters = parameters,
            Condition =
                implementation == QueryImplementationKind.Dsl
                && !string.IsNullOrWhiteSpace(condition)
                    ? condition
                    : null,
            OrderBy = orderBy,
            HasPaging = paging,
            Implementation = implementation,
            Sql = merged.Sql,
            ResultTypeName = string.IsNullOrWhiteSpace(resultTypeName) ? null : resultTypeName,
            Fields = fields,
            Includes = includes,
            IncludeGraph = includeGraph,
        };

        // ---- 生成器と同じ構造規則（生成で必ずエラーになる定義を保存しない）。置き換える既存の定義は比較から外す ----
        var otherQueries = diagram.Queries.Where(query => !ReferenceEquals(query, existing));

        foreach (
            var violation in QueryDefinitionRules.Validate(
                entity,
                definition,
                otherQueries,
                diagram.Entities
            )
        )
        {
            errors.AddRange(ToToolDiagnostics(violation, definition, returnsInput!));
        }

        // ---- Include の使える形と重複（生成器・GUI のクエリ定義ダイアログと同じ判定）。違反は保存しない ----
        AddIncludeViolations(
            diagram,
            entity,
            definition,
            returnsInput!,
            implementationText,
            errors
        );

        if (errors.Count > 0)
        {
            return new QueryToolOutcome
            {
                Status = QueryToolStatus.ValidationFailed,
                TableName = tableName,
                QueryName = queryName,
                Errors = errors,
            };
        }

        AddTypeTokenWarnings(diagram, definition, typeTokens, warnings);
        AddEmptyOmissionWarnings(diagram, definition, typeTokens, warnings);

        bool wasUpdate;

        if (existing is not null)
        {
            diagram.Queries[diagram.Queries.IndexOf(existing)] = definition;
            wasUpdate = true;
        }
        else
        {
            diagram.Queries.Add(definition);
            wasUpdate = false;
        }

        return new QueryToolOutcome
        {
            Status = QueryToolStatus.Success,
            TableName = tableName,
            QueryName = queryName,
            WasUpdate = wasUpdate,
            Returns = returns,
            Implementation = implementation,
            Warnings = warnings,
            Notes = existing is null
                ? []
                : DescribeRewrite(entity, existing, definition, merged, args),
        };
    }

    /// <summary>書き換えで据え置いた SQL・消した SQL・渡さなかったために消えた項目の知らせを組む</summary>
    private static List<QueryToolDiagnostic> DescribeRewrite(
        Entity entity,
        QueryDefinition before,
        QueryDefinition after,
        MergedSql merged,
        JsonElement args
    )
    {
        var notes = new List<QueryToolDiagnostic>();

        Add(QueryToolDiagnosticCode.SqlDialectsKept, merged.Kept);
        Add(QueryToolDiagnosticCode.SqlDialectsRemoved, merged.Removed);
        Add(
            QueryToolDiagnosticCode.OmittedItemsRemoved,
            QueryRewriteOmissions.Find(entity, before, after, args)
        );

        return notes;

        void Add(QueryToolDiagnosticCode code, IReadOnlyList<string> names)
        {
            if (names.Count > 0)
            {
                notes.Add(new QueryToolDiagnostic(code, Detail: string.Join(", ", names)));
            }
        }
    }

    /// <summary>保存する SQL の静的検査と、生成器が実装を作らない方言の警告を積む</summary>
    /// <remarks>
    /// 渡さずに据え置いた SQL も、今のパラメータで検査する（検査しないと、パラメータを外した書き換えが、生成で飛ぶクエリを残す）。
    /// 手で編集した図の未知の方言は、生成が読まず、引数でも直せないので見ない。
    /// </remarks>
    private static void AddSqlDiagnostics(
        MergedSql merged,
        List<QueryParameter> parameters,
        bool paging,
        List<QueryToolDiagnostic> errors,
        List<QueryToolDiagnostic> warnings
    )
    {
        var declared = parameters.Select(parameter => parameter.Name).ToList();

        // ページングのパラメータ名は生成器と同じ正本から足す
        if (paging)
        {
            declared.AddRange(QueryDefinitionRules.PagingParameterNames);
        }

        foreach (var (dialect, sqlText) in merged.Sql)
        {
            if (DialectNames.Find(dialect) is not { } canonical)
            {
                continue;
            }

            if (!CodeGenerationOptions.SupportedRepositoryDialects.Contains(canonical))
            {
                warnings.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.SqlDialectNotImplemented,
                        Dialect: canonical
                    )
                );
            }

            // 未宣言＝拒否・未使用／複文＝警告のみ
            foreach (var finding in RawSqlAnalyzer.Analyze(sqlText, declared))
            {
                var isError = finding.Kind == RawSqlAnalyzer.RawSqlIssueKind.UndeclaredParameter;

                (isError ? errors : warnings).Add(
                    new QueryToolDiagnostic(
                        isError && merged.Kept.Contains(dialect)
                            ? QueryToolDiagnosticCode.SavedSqlDiagnostic
                            : QueryToolDiagnosticCode.RawSqlDiagnostic,
                        Dialect: dialect,
                        DetailText: RawSqlAnalyzer.DescribeText(finding)
                    )
                );
            }
        }
    }

    /// <summary>図の方言で使えない型トークンの警告を積む（パラメータ・射影のフィールド・スカラーの戻り値）</summary>
    /// <remarks>
    /// 列から型を借りるものは見ない。図の方言を判定できないときは、文が無いので何も積まない。
    /// </remarks>
    private static void AddTypeTokenWarnings(
        ErDiagram diagram,
        QueryDefinition definition,
        IQueryTypeTokenResolver typeTokens,
        List<QueryToolDiagnostic> warnings
    )
    {
        foreach (var parameter in definition.Parameters.Where(item => item.SourceColumnId is null))
        {
            Add(QueryToolDiagnosticCode.ParameterTypeUnusable, parameter.Name, parameter.Type);
        }

        foreach (var field in definition.Fields.Where(item => item.SourceColumnId is null))
        {
            Add(QueryToolDiagnosticCode.ProjectionFieldTypeUnusable, field.Name, field.Type);
        }

        if (definition.ScalarType is { } scalarType)
        {
            Add(QueryToolDiagnosticCode.ScalarTypeUnusable, null, scalarType);
        }

        void Add(QueryToolDiagnosticCode code, string? name, string? token)
        {
            if (typeTokens.Resolve(diagram.TargetDbms, token).Message is { } message)
            {
                warnings.Add(new QueryToolDiagnostic(code, Name: name, DetailText: message));
            }
        }
    }

    /// <summary>文字列でない型のパラメータに付けた「null・空なら外す」の警告を積む</summary>
    /// <remarks>
    /// 型を引けないもの（使えない型トークン・図の方言を判定できない）は何も積まない。使えない型トークンは
    /// <see cref="AddTypeTokenWarnings"/> が知らせるので、二重に出さない。
    /// </remarks>
    private static void AddEmptyOmissionWarnings(
        ErDiagram diagram,
        QueryDefinition definition,
        IQueryTypeTokenResolver typeTokens,
        List<QueryToolDiagnostic> warnings
    )
    {
        foreach (
            var parameter in definition.Parameters.Where(item =>
                item.OmitWhen == QueryParameterOmission.WhenNullOrEmpty
            )
        )
        {
            var typeName = parameter.SourceColumnId is { } columnId
                ? typeTokens.FindColumnTypeName(diagram, columnId)
                : typeTokens.Resolve(diagram.TargetDbms, parameter.Type).Type?.TypeName;

            if (
                QueryDefinitionRules.IsEmptyOmissionUnusable(
                    parameter.OmitWhen,
                    parameter.IsList,
                    typeName
                )
            )
            {
                warnings.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.ParameterEmptyOmissionUnusable,
                        Name: parameter.Name,
                        Detail: typeName
                    )
                );
            }
        }
    }

    /// <summary>簡易 DSL の条件の診断を積む（構文・参照のエラーと、条件で使わないパラメータの警告）</summary>
    /// <remarks>
    /// 条件を書かないクエリで宣言したパラメータも、条件で使わないパラメータと同じく警告する（生成メソッドの
    /// 使われない引数になり、全行が返る）。
    /// </remarks>
    private static void AddDslDiagnostics(
        string? condition,
        Entity entity,
        List<QueryParameter> parameters,
        List<QueryToolDiagnostic> errors,
        List<QueryToolDiagnostic> warnings
    )
    {
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(condition))
        {
            var parsed = QueryConditionParser.ParseAndValidate(condition, entity, parameters);

            if (!parsed.Success)
            {
                foreach (var diagnostic in parsed.Diagnostics)
                {
                    errors.Add(
                        new QueryToolDiagnostic(
                            QueryToolDiagnosticCode.ConditionDiagnostic,
                            DetailText: diagnostic.Text
                        )
                    );
                }

                return;
            }

            referenced.UnionWith(
                parsed.ParameterReferences.Select(reference =>
                    reference.ResolvedName ?? reference.Text
                )
            );
        }

        // 宣言済みだが条件で使わないパラメータは警告（生成メソッドの使われない引数になる）
        foreach (var parameter in parameters)
        {
            if (!referenced.Contains(parameter.Name))
            {
                warnings.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.ParameterUnusedInCondition,
                        Name: parameter.Name
                    )
                );
            }
        }
    }

    /// <summary>構造規則の違反を、ツールの引数名で言う診断へ写す（写せない種別は生成時診断と同じ文言のまま）</summary>
    /// <remarks>
    /// 判定は <see cref="QueryDefinitionRules.Validate"/> だけが行い、ここは文言を選ぶだけ（ツールで同じ判定を
    /// 書き直さない）。射影の見出しの違反は、欠けているものを名指しする 2 つの診断へ分ける。
    /// </remarks>
    private static IEnumerable<QueryToolDiagnostic> ToToolDiagnostics(
        QueryRuleViolation violation,
        QueryDefinition definition,
        string returnsInput
    )
    {
        switch (violation.Kind)
        {
            case QueryRuleKind.ScalarRequiresType:
                yield return new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.ScalarRequiresScalarType
                );
                break;
            case QueryRuleKind.ProjectionRequiresFields:
                if (string.IsNullOrWhiteSpace(definition.ResultTypeName))
                {
                    yield return new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.ProjectionRequiresResultTypeName
                    );
                }

                if (definition.Fields.Count == 0)
                {
                    yield return new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.ProjectionRequiresFields
                    );
                }

                break;
            case QueryRuleKind.OrderByRequiresList:
                yield return new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.OrderByInvalidForReturnShape,
                    Detail: returnsInput
                );
                break;
            default:
                yield return new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.GenerationRule,
                    Detail: violation.Kind.ToString(),
                    DetailText: violation.Text
                );
                break;
        }
    }

    /// <summary>パラメータ・射影フィールドの要素 1 つの読み取り結果（名前・型トークン・列参照）</summary>
    private readonly record struct TypedItem(string Name, string? Type, Guid? SourceColumnId);

    /// <summary>パラメータ・射影フィールドの診断の種別（要素の種類ごとに違う）</summary>
    private readonly record struct TypedItemCodes(
        QueryToolDiagnosticCode MissingName,
        QueryToolDiagnosticCode TypeSourceExclusive,
        QueryToolDiagnosticCode SourceColumnNotFound
    );

    /// <summary>
    /// name と、type / source_column のどちらか一方を持つ要素を読む（パラメータと射影フィールドが共有する規則）
    /// </summary>
    /// <remarks>
    /// source_table はパラメータだけが持つ（<paramref name="sourceTables"/> が null の射影フィールドは断る）。省略はクエリの表で、
    /// 書けば source_column をその表の列として引く（パラメータはほかの表の列から型を借りられる。範囲の正本は
    /// <see cref="QueryParameterSources"/>）。表名の照合はクエリの表の <c>table_name</c> と同じ <see cref="SchemaLookup.FindEntity"/>。
    /// </remarks>
    /// <param name="item">要素</param>
    /// <param name="entity">クエリの表</param>
    /// <param name="tableName">クエリの表の名前（入力の綴り）</param>
    /// <param name="codes">診断の種別</param>
    /// <param name="errors">エラーを積む先</param>
    /// <param name="sourceTables">source_table を引く図（射影フィールドは null）</param>
    /// <returns>読めた要素。規則に合わなければ診断を積んで null</returns>
    private static TypedItem? ReadTypedItem(
        JsonElement item,
        Entity entity,
        string tableName,
        TypedItemCodes codes,
        List<QueryToolDiagnostic> errors,
        ErDiagram? sourceTables
    )
    {
        var name = GetString(item, "name");

        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add(new QueryToolDiagnostic(codes.MissingName));
            return null;
        }

        var type = GetString(item, "type");
        var sourceColumn = GetString(item, "source_column");
        var sourceTable = GetString(item, "source_table");
        var hasType = !string.IsNullOrWhiteSpace(type);
        var hasSource = !string.IsNullOrWhiteSpace(sourceColumn);
        var hasSourceTable = !string.IsNullOrWhiteSpace(sourceTable);

        // 射影フィールドはクエリの表の列だけを写すので、source_table を受けない
        if (hasSourceTable && sourceTables is null)
        {
            errors.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.ProjectionFieldSourceTableNotAccepted,
                    Name: name
                )
            );
            return null;
        }

        // type と source_column はどちらか一方（両方指定・両方欠落はエラー）
        if (hasType == hasSource)
        {
            errors.Add(new QueryToolDiagnostic(codes.TypeSourceExclusive, Name: name));
            return null;
        }

        if (!hasSource)
        {
            // source_table は source_column の表を決めるだけなので、type と組めない
            if (hasSourceTable)
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.ParameterSourceTableWithoutColumn,
                        Name: name
                    )
                );
                return null;
            }

            // 型トークンの前後の空白は除いて保存する（GUI のクエリ定義ダイアログと同じ）
            return new TypedItem(name, type!.Trim(), null);
        }

        var sourceEntity = entity;
        var sourceTableName = tableName;

        if (hasSourceTable)
        {
            if (FindEntity(sourceTables!, sourceTable!) is not { } borrowed)
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.ParameterSourceTableNotFound,
                        Name: name,
                        Table: sourceTable
                    )
                );
                return null;
            }

            sourceEntity = borrowed;
            sourceTableName = sourceTable!;
        }

        if (FindColumn(sourceEntity, sourceColumn!) is not { } column)
        {
            errors.Add(
                new QueryToolDiagnostic(
                    codes.SourceColumnNotFound,
                    Name: name,
                    Column: sourceColumn,
                    Table: sourceTableName
                )
            );
            return null;
        }

        // 列参照は列由来で型が決まるため型トークンは保存しない（モデルの規約に合わせる）
        return new TypedItem(name, null, column.Id);
    }

    /// <summary>パラメータ配列を読み、モデル化する（type / source_column は排他・source_column は source_table の表〔省略はクエリの表〕の列）</summary>
    private static List<QueryParameter> BuildParameters(
        JsonElement args,
        ErDiagram diagram,
        Entity entity,
        string tableName,
        List<QueryToolDiagnostic> errors
    )
    {
        var parameters = new List<QueryParameter>();

        if (
            !args.TryGetProperty("parameters", out var array)
            || array.ValueKind != JsonValueKind.Array
        )
        {
            return parameters;
        }

        var codes = new TypedItemCodes(
            QueryToolDiagnosticCode.ParameterMissingName,
            QueryToolDiagnosticCode.ParameterTypeSourceExclusive,
            QueryToolDiagnosticCode.ParameterSourceColumnNotFound
        );

        foreach (var item in array.EnumerateArray())
        {
            if (ReadTypedItem(item, entity, tableName, codes, errors, diagram) is { } read)
            {
                var omitWhenInput = GetString(item, "omit_when");

                if (!TryParseOmitWhen(omitWhenInput, out var omitWhen))
                {
                    errors.Add(
                        new QueryToolDiagnostic(
                            QueryToolDiagnosticCode.ParameterInvalidOmitWhen,
                            Name: read.Name,
                            Detail: omitWhenInput
                        )
                    );
                }

                parameters.Add(
                    new QueryParameter
                    {
                        Name = read.Name,
                        Type = read.Type,
                        IsList = GetBool(item, "is_list") ?? false,
                        SourceColumnId = read.SourceColumnId,
                        OmitWhen = omitWhen,
                        AllowNull = GetBool(item, "allow_null") ?? false,
                    }
                );
            }
        }

        return parameters;
    }

    /// <summary>パラメータの omit_when の入力（null / null_or_empty）を列挙値へ解釈する（未指定・空は外さない）</summary>
    private static bool TryParseOmitWhen(string? value, out QueryParameterOmission omission)
    {
        omission = QueryParameterOmission.Never;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case "null":
                omission = QueryParameterOmission.WhenNull;
                return true;
            case "null_or_empty":
                omission = QueryParameterOmission.WhenNullOrEmpty;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 一緒に取るナビゲーションの配列を読み、モデル化する（相手の表と制約名 → リレーションと端。形との整合は
    /// <see cref="QueryIncludeRules.Resolve"/> が見る）
    /// </summary>
    /// <remarks>
    /// 候補は生成器と同じ <see cref="QueryIncludeRules.Navigations"/>（クエリの表から直接たどれるナビゲーション。辿った先の
    /// 表の主キーの形を問わない＝主キーが 1 列でない表への指定は <see cref="QueryIncludeRules.Resolve"/> の違反で名指しする）。相手の表の名前で引き、同じ 2 表の間に候補が 2 つ以上あれば <c>constraint_name</c> で
    /// 絞る。制約名は要約が見せる名前（保存された名前、無ければ DDL が付ける名前）で照合する。
    /// <para>
    /// 自己参照は 1 本のリレーションが親と子の 2 つの候補を持つので、<c>end</c>（<c>parent</c> / <c>child</c>）で端を選ぶ。
    /// 省けば自己参照は子の端、ほかのリレーションは表の名前で決まる端になる。自己参照でない相手に合わない端を付けた指定は、
    /// 黙って読み替えずに断る。
    /// </para>
    /// </remarks>
    private static List<QueryInclude> BuildIncludes(
        JsonElement args,
        ErDiagram diagram,
        Entity entity,
        List<QueryToolDiagnostic> errors
    )
    {
        var includes = new List<QueryInclude>();

        if (
            !args.TryGetProperty("includes", out var array)
            || array.ValueKind != JsonValueKind.Array
            || array.GetArrayLength() == 0
        )
        {
            return includes;
        }

        var candidates = QueryIncludeRules.Navigations(
            diagram.Entities,
            diagram.Relationships,
            entity
        );
        var selectionNames = RelationshipSelectionNames.Resolve(
            diagram,
            IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms)
        );

        foreach (var item in array.EnumerateArray())
        {
            var tableName = GetString(item, "table");

            if (string.IsNullOrWhiteSpace(tableName))
            {
                errors.Add(new QueryToolDiagnostic(QueryToolDiagnosticCode.IncludeMissingTable));
                continue;
            }

            if (FindEntity(diagram, tableName) is null)
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.IncludeTableNotFound,
                        Table: tableName
                    )
                );
                continue;
            }

            var endInput = GetString(item, "end");

            if (!TryParseIncludeEnd(endInput, out var end))
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.IncludeInvalidEnd,
                        Table: tableName,
                        Detail: endInput
                    )
                );
                continue;
            }

            var constraintName = GetString(item, "constraint_name");
            var reachable = candidates
                .Where(candidate =>
                    SchemaNames.AreSame(candidate.Related.TableName, tableName)
                    && (
                        string.IsNullOrWhiteSpace(constraintName)
                        || selectionNames.Selects(candidate.Relationship.Id, constraintName)
                    )
                )
                .ToList();
            var matches = reachable
                .Where(candidate =>
                    end is { } chosen ? candidate.End == chosen : !IsSelfReferenceParent(candidate)
                )
                .ToList();

            if (matches.Count == 0 && reachable.Count > 0)
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.IncludeEndMismatch,
                        Table: tableName,
                        Detail: end == QueryIncludeEnd.Parent ? "parent" : "child"
                    )
                );
                continue;
            }

            if (matches.Count == 0)
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.IncludeRelationshipNotFound,
                        Table: tableName,
                        Detail: string.IsNullOrWhiteSpace(constraintName) ? null : constraintName
                    )
                );
                continue;
            }

            if (matches.Count > 1)
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.IncludeAmbiguous,
                        Table: tableName,
                        Detail: string.Join(
                            ", ",
                            matches.Select(match => selectionNames.NameOf(match.Relationship.Id))
                        )
                    )
                );
                continue;
            }

            includes.Add(
                new QueryInclude
                {
                    RelationshipId = matches[0].Relationship.Id,
                    End = matches[0].End,
                }
            );
        }

        return includes;
    }

    /// <summary>自己参照の親の端か（<c>end</c> を省いた指定が選ばない端）</summary>
    private static bool IsSelfReferenceParent(QueryIncludeTarget target) =>
        target.End == QueryIncludeEnd.Parent
        && target.Relationship.SourceEntityId == target.Relationship.TargetEntityId;

    /// <summary>includes の要素の end の入力（parent / child）を端へ解釈する（未指定・空は null）</summary>
    private static bool TryParseIncludeEnd(string? value, out QueryIncludeEnd? end)
    {
        end = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case "parent":
                end = QueryIncludeEnd.Parent;
                return true;
            case "child":
                end = QueryIncludeEnd.Child;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Include の判定の正本（<see cref="QueryIncludeRules.Resolve"/>）の違反を診断へ写す。使えない形は 1 件、
    /// 主キーが 1 列でない表と重複は Include ごとに 1 件（ナビゲーションから引いた Include なので、ほかの違反の種類は起きない）
    /// </summary>
    private static void AddIncludeViolations(
        ErDiagram diagram,
        Entity entity,
        QueryDefinition definition,
        string returnsInput,
        string implementationText,
        List<QueryToolDiagnostic> errors
    )
    {
        var resolution = QueryIncludeRules.Resolve(
            diagram.Entities,
            diagram.Relationships,
            entity,
            definition
        );
        var entitiesById = diagram
            .Entities.GroupBy(e => e.Id)
            .ToDictionary(g => g.Key, g => g.First());

        if (resolution.Violations.Any(v => v.Kind == QueryIncludeViolationKind.UnsupportedShape))
        {
            errors.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.IncludeUnsupportedShape,
                    Detail: $"returns={returnsInput}, implementation={implementationText}"
                )
            );
        }

        if (resolution.IncludeGraphRefused)
        {
            errors.Add(
                new QueryToolDiagnostic(
                    QueryToolDiagnosticCode.IncludeGraphUnsupportedShape,
                    Detail: $"returns={returnsInput}, implementation={implementationText}"
                )
            );
        }

        foreach (var violation in resolution.Violations)
        {
            if (violation.Kind == QueryIncludeViolationKind.UnsupportedShape)
            {
                continue;
            }

            var related = violation.Relationship is { } relationship
                ? entitiesById
                    .GetValueOrDefault(
                        violation.Include.End == QueryIncludeEnd.Parent
                            ? relationship.SourceEntityId
                            : relationship.TargetEntityId
                    )
                    ?.TableName
                : null;

            errors.Add(
                new QueryToolDiagnostic(
                    violation.Kind switch
                    {
                        QueryIncludeViolationKind.Duplicate =>
                            QueryToolDiagnosticCode.IncludeDuplicate,
                        QueryIncludeViolationKind.RelatedKeyNotSingle =>
                            QueryToolDiagnosticCode.IncludeRelatedKeyNotSingle,
                        _ => QueryToolDiagnosticCode.IncludeRelationshipNotFound,
                    },
                    Table: related ?? "?"
                )
            );
        }
    }

    /// <summary>並び順配列を読み、モデル化する（列名 → 列 ID 解決。戻り形との整合は構造規則が見る）</summary>
    private static List<QueryOrdering> BuildOrderBy(
        JsonElement args,
        Entity entity,
        string tableName,
        List<QueryToolDiagnostic> errors
    )
    {
        var orderBy = new List<QueryOrdering>();

        if (
            !args.TryGetProperty("order_by", out var array)
            || array.ValueKind != JsonValueKind.Array
            || array.GetArrayLength() == 0
        )
        {
            return orderBy;
        }

        foreach (var item in array.EnumerateArray())
        {
            var columnName = GetString(item, "column");

            if (string.IsNullOrWhiteSpace(columnName))
            {
                errors.Add(new QueryToolDiagnostic(QueryToolDiagnosticCode.OrderByMissingColumn));
                continue;
            }

            var column = FindColumn(entity, columnName);

            if (column is null)
            {
                errors.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.OrderByColumnNotFound,
                        Column: columnName,
                        Table: tableName
                    )
                );
                continue;
            }

            orderBy.Add(
                new QueryOrdering
                {
                    ColumnId = column.Id,
                    Descending = GetBool(item, "descending") ?? false,
                }
            );
        }

        return orderBy;
    }

    /// <summary>射影フィールド配列を読み、モデル化する（type / source_column は排他・source_column は所属エンティティの列に限る）</summary>
    private static List<ProjectionField> BuildFields(
        JsonElement args,
        Entity entity,
        string tableName,
        List<QueryToolDiagnostic> errors
    )
    {
        var fields = new List<ProjectionField>();

        if (!args.TryGetProperty("fields", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return fields;
        }

        var codes = new TypedItemCodes(
            QueryToolDiagnosticCode.ProjectionFieldMissingName,
            QueryToolDiagnosticCode.ProjectionFieldTypeSourceExclusive,
            QueryToolDiagnosticCode.ProjectionFieldSourceColumnNotFound
        );

        foreach (var item in array.EnumerateArray())
        {
            if (
                ReadTypedItem(item, entity, tableName, codes, errors, sourceTables: null) is
                { } read
            )
            {
                fields.Add(
                    new ProjectionField
                    {
                        Name = read.Name,
                        Type = read.Type,
                        SourceColumnId = read.SourceColumnId,
                        // 省略時は null（＝自動: 列参照は列の NULL 許容に従い、自由フィールドは常に NULL 許容）
                        IsNullable = GetBool(item, "is_nullable"),
                    }
                );
            }
        }

        return fields;
    }

    /// <summary>引数の方言別 SQL を読む（キーは正規の方言名・空と空白だけの値もそのまま返す）</summary>
    /// <remarks>
    /// <para>
    /// 未知の方言・文字列でない値・大文字小文字だけ違う同じ方言のキーは、SQL を使う実装（sql）ではエラー、
    /// 使わない実装では警告にする（使われない入力の誤りで、正しい定義の保存を止めない）。
    /// </para>
    /// <para>
    /// 生成器が生 SQL の実装を作らない方言（<see cref="CodeGenerationOptions.SupportedRepositoryDialects"/> の外）の SQL は、
    /// 保存したうえで、その方言ではメソッドが手動実装の契約になることを警告する（生成のたびに分かるのでは遅い。
    /// <see cref="AddSqlDiagnostics"/>）。空・空白だけの SQL は「その方言の SQL を消す」指定で、保存しない
    /// （<see cref="MergeSql"/>。保存すると生成器が空の SQL を実行する実装を作り、手動実装（partial）にならない）。
    /// </para>
    /// </remarks>
    private static Dictionary<string, string> ReadSql(
        JsonElement args,
        QueryImplementationKind implementation,
        List<QueryToolDiagnostic> errors,
        List<QueryToolDiagnostic> warnings
    )
    {
        var sql = new Dictionary<string, string>();

        if (!args.TryGetProperty("sql", out var obj) || obj.ValueKind != JsonValueKind.Object)
        {
            return sql;
        }

        var usesSql = implementation == QueryImplementationKind.Sql;
        var problems = usesSql ? errors : warnings;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in obj.EnumerateObject())
        {
            if (DialectNames.Find(property.Name) is not { } canonical)
            {
                problems.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.UnknownSqlDialect,
                        Dialect: property.Name
                    )
                );
                continue;
            }

            if (!seen.Add(canonical))
            {
                problems.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.SqlDialectDuplicate,
                        Dialect: property.Name,
                        Detail: canonical
                    )
                );
                continue;
            }

            if (property.Value.ValueKind != JsonValueKind.String)
            {
                problems.Add(
                    new QueryToolDiagnostic(
                        QueryToolDiagnosticCode.SqlDialectNotString,
                        Dialect: property.Name
                    )
                );
                continue;
            }

            sql[canonical] = property.Value.GetString()!;
        }

        return sql;
    }

    /// <summary>保存する SQL と、書き換えで据え置いた方言・消した方言</summary>
    /// <param name="Sql">保存する方言別の SQL</param>
    /// <param name="Kept">渡されずに据え置いた方言</param>
    /// <param name="Removed">消した方言</param>
    private readonly record struct MergedSql(
        Dictionary<string, string> Sql,
        IReadOnlyList<string> Kept,
        IReadOnlyList<string> Removed
    );

    /// <summary>保存済みの SQL へ、渡された方言の SQL を重ねる（渡されない方言は据え置き、空の値は消す）</summary>
    /// <remarks>
    /// 方言名の大文字小文字の違いは同じ方言とみなす（手で編集した図のキー）。実装方式が sql でなければ何も残さない。
    /// 図の写しはクエリの定義をホストと共有しうるので、保存済みの辞書は書き換えずに新しく作る。
    /// </remarks>
    private static MergedSql MergeSql(
        QueryDefinition? existing,
        Dictionary<string, string> given,
        QueryImplementationKind implementation
    )
    {
        var saved = existing?.Sql ?? [];

        if (implementation != QueryImplementationKind.Sql)
        {
            return new MergedSql([], [], [.. saved.Keys.Order(StringComparer.Ordinal)]);
        }

        var sql = new Dictionary<string, string>();
        var kept = new List<string>();
        var removed = new List<string>();

        // 保存済みの並びを保つ（同じ定義の書き戻しで図の中身が変わらないように）
        foreach (var (dialect, body) in saved)
        {
            var canonical = DialectNames.Find(dialect) ?? dialect;

            if (!given.TryGetValue(canonical, out var replacement))
            {
                sql[dialect] = body;
                kept.Add(dialect);
            }
            else if (string.IsNullOrWhiteSpace(replacement))
            {
                removed.Add(dialect);
            }
            else
            {
                sql[canonical] = replacement;
            }
        }

        foreach (var (dialect, body) in given.Where(pair => !string.IsNullOrWhiteSpace(pair.Value)))
        {
            sql[dialect] = body;
        }

        kept.Sort(StringComparer.Ordinal);
        removed.Sort(StringComparer.Ordinal);

        return new MergedSql(sql, kept, removed);
    }

    // ---------------- list_queries ----------------

    /// <summary>図の名前付きクエリをエンティティ別にまとめた構造化一覧を返す（列参照は名前へ解決済み）</summary>
    /// <param name="diagram">図</param>
    /// <param name="args">
    /// ツールの引数。<c>table_name</c> はその表のクエリに絞り、<c>query_name</c> も渡すと 1 つのクエリに絞って SQL の本文を付ける
    /// （全部の本文を返すと、一覧を見るたびに長い SQL が AI の文脈に入る）
    /// </param>
    public static QueryToolOutcome ListQueries(ErDiagram diagram, JsonElement args)
    {
        var tableName = GetString(args, "table_name");
        var queryName = GetString(args, "query_name");

        if (string.IsNullOrWhiteSpace(tableName))
        {
            return string.IsNullOrWhiteSpace(queryName)
                ? Listed(ListAll(diagram), includesSqlBodies: false)
                : new QueryToolOutcome { Status = QueryToolStatus.ListQueryRequiresTable };
        }

        var entity = FindEntity(diagram, tableName);

        if (entity is null)
        {
            return new QueryToolOutcome
            {
                Status = QueryToolStatus.TableNotFound,
                TableName = tableName,
            };
        }

        var groups = ListAll(diagram, entity);

        if (string.IsNullOrWhiteSpace(queryName))
        {
            return Listed(groups, includesSqlBodies: false);
        }

        queryName = SchemaNames.ToStoredForm(queryName);
        var queries = groups
            .SelectMany(group => group.Queries)
            .Where(query => SchemaNames.AreSame(query.Name, queryName))
            .ToList();

        return queries.Count == 0
            ? new QueryToolOutcome
            {
                Status = QueryToolStatus.QueryNotFound,
                TableName = tableName,
                QueryName = queryName,
            }
            : Listed([new QueryListingGroup(entity.TableName, queries)], includesSqlBodies: true);

        static QueryToolOutcome Listed(List<QueryListingGroup> groups, bool includesSqlBodies) =>
            new()
            {
                Status = QueryToolStatus.Success,
                Listing = new QueryListing(
                    groups.Sum(group => group.Queries.Count),
                    groups,
                    includesSqlBodies
                ),
            };
    }

    /// <summary>クエリをエンティティ別にまとめる</summary>
    /// <param name="diagram">図</param>
    /// <param name="only">絞る表（null なら全部の表と、参照先の表が図に無いクエリ）</param>
    private static List<QueryListingGroup> ListAll(ErDiagram diagram, Entity? only = null)
    {
        var groups = new List<QueryListingGroup>();
        var describeIncludes = IncludeDescriber(diagram);
        var parameterSources = QueryParameterSources.Of(diagram.Entities);
        var queriesByEntity = diagram.Queries.ToLookup(query => query.EntityId);

        // エンティティ順に、そのエンティティ配下のクエリを列挙する（表ごとに全クエリを走査しない）
        foreach (var entity in only is null ? diagram.Entities : [only])
        {
            var entityQueries = queriesByEntity[entity.Id].ToList();

            if (entityQueries.Count == 0)
            {
                continue;
            }

            var columnNames = entity.Columns.ToDictionary(
                column => column.Id,
                column => column.Name
            );
            groups.Add(
                new QueryListingGroup(
                    entity.TableName,
                    entityQueries
                        .Select(query =>
                            BuildListingItem(columnNames, parameterSources, query, describeIncludes)
                        )
                        .ToList()
                )
            );
        }

        if (only is not null)
        {
            return groups;
        }

        // 参照先エンティティが消えたダングリングクエリも見えるようにする
        var knownEntityIds = diagram.Entities.Select(entity => entity.Id).ToHashSet();
        var orphans = diagram
            .Queries.Where(query => !knownEntityIds.Contains(query.EntityId))
            .ToList();

        if (orphans.Count > 0)
        {
            groups.Add(
                new QueryListingGroup(
                    null,
                    orphans
                        .Select(query =>
                            BuildListingItem(null, parameterSources, query, describeIncludes)
                        )
                        .ToList()
                )
            );
        }

        return groups;
    }

    /// <summary>
    /// Include を要約へ写す関数を作る（相手の表は端で決め、名前は要約と同じ、選ぶ名前。図に無いリレーションは表名なし）
    /// </summary>
    private static Func<QueryInclude, QueryListingInclude> IncludeDescriber(ErDiagram diagram)
    {
        var relationshipsById = diagram
            .Relationships.GroupBy(relationship => relationship.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var tableNames = diagram
            .Entities.GroupBy(entity => entity.Id)
            .ToDictionary(group => group.Key, group => group.First().TableName);
        var selectionNames = RelationshipSelectionNames.Resolve(
            diagram,
            IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms)
        );

        return include =>
        {
            if (!relationshipsById.TryGetValue(include.RelationshipId, out var relationship))
            {
                return new QueryListingInclude(null, include.End, null);
            }

            var relatedId =
                include.End == QueryIncludeEnd.Parent
                    ? relationship.SourceEntityId
                    : relationship.TargetEntityId;

            return new QueryListingInclude(
                tableNames.GetValueOrDefault(relatedId),
                include.End,
                selectionNames.NameOf(relationship.Id)
            );
        };
    }

    /// <summary>クエリ 1 件を要約データへ変換する（射影フィールド・並び順は所属エンティティの列名、パラメータは図全体の列で解決する）</summary>
    /// <param name="columnNames">所属エンティティの列 ID → 列名（所属エンティティが無ければ null）</param>
    /// <param name="parameterSources">パラメータが型を借りる列の引き当て（図全体）</param>
    /// <param name="query">クエリ</param>
    /// <param name="describeIncludes">Include を要約へ写す関数（<see cref="IncludeDescriber"/>）</param>
    private static QueryListingItem BuildListingItem(
        IReadOnlyDictionary<Guid, string>? columnNames,
        QueryParameterSources parameterSources,
        QueryDefinition query,
        Func<QueryInclude, QueryListingInclude> describeIncludes
    )
    {
        var parameters = query
            .Parameters.Select(parameter =>
            {
                string? columnName = null;
                string? sourceTableName = null;

                // ほかの表の列から借りたときだけ表名を添える（クエリの表の列は列名だけ）
                if (
                    parameter.SourceColumnId is { } columnId
                    && parameterSources.TryFind(
                        columnId,
                        out var sourceEntity,
                        out var sourceColumn
                    )
                )
                {
                    columnName = sourceColumn.Name;
                    sourceTableName =
                        sourceEntity.Id == query.EntityId ? null : sourceEntity.TableName;
                }

                return new QueryListingParameter(
                    parameter.Name,
                    parameter.Type,
                    parameter.SourceColumnId is not null,
                    columnName,
                    parameter.IsList,
                    parameter.OmitWhen,
                    parameter.AllowNull,
                    sourceTableName
                );
            })
            .ToList();

        var orderBy = query
            .OrderBy.Select(ordering => new QueryListingOrder(
                ResolveColumnName(columnNames, ordering.ColumnId),
                ordering.Descending
            ))
            .ToList();

        var fields = query
            .Fields.Select(field => new QueryListingField(
                field.Name,
                field.Type,
                field.SourceColumnId is not null,
                field.SourceColumnId is { } columnId
                    ? ResolveColumnName(columnNames, columnId)
                    : null,
                field.IsNullable
            ))
            .ToList();

        var sql = query
            .Sql.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new QueryListingSql(pair.Key, pair.Value))
            .ToList();

        return new QueryListingItem(
            query.Name,
            query.Returns,
            query.Implementation,
            string.IsNullOrWhiteSpace(query.Description) ? null : query.Description,
            string.IsNullOrWhiteSpace(query.ScalarType) ? null : query.ScalarType,
            string.IsNullOrWhiteSpace(query.Condition) ? null : query.Condition,
            sql,
            parameters,
            orderBy,
            query.HasPaging,
            query.ResultTypeName,
            fields,
            query.Includes.Select(describeIncludes).ToList(),
            query.IncludeGraph
        );
    }

    // ---------------- remove_query ----------------

    /// <summary>テーブル名＋クエリ名で 1 件削除する（不在はエラー）。成功時のみ図を変更する</summary>
    public static QueryToolOutcome RemoveQuery(ErDiagram diagram, JsonElement args)
    {
        var tableName = GetString(args, "table_name");
        var queryName = GetString(args, "query_name");

        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(queryName))
        {
            return new QueryToolOutcome { Status = QueryToolStatus.MissingArgument };
        }

        queryName = SchemaNames.ToStoredForm(queryName);
        var entity = FindEntity(diagram, tableName);

        if (entity is null)
        {
            return RemoveOrphanQueries(diagram, tableName, queryName);
        }

        var query = diagram.Queries.FirstOrDefault(candidate =>
            candidate.EntityId == entity.Id && SchemaNames.AreSame(candidate.Name, queryName)
        );

        if (query is null)
        {
            return new QueryToolOutcome
            {
                Status = QueryToolStatus.QueryNotFound,
                TableName = tableName,
                QueryName = queryName,
            };
        }

        diagram.Queries.Remove(query);

        return new QueryToolOutcome
        {
            Status = QueryToolStatus.Success,
            TableName = tableName,
            QueryName = queryName,
        };
    }

    /// <summary>
    /// どのテーブルにも属さないクエリ（属していたテーブルが図に無い）を、クエリ名で探して消す。
    /// 見つからなければテーブルが無いことを返す
    /// </summary>
    /// <remarks>
    /// そうしたクエリは list_queries で見えるのに、テーブル名で照合する remove_query から消せなかった
    /// （古いファイルや手編集で残る。今の remove_entity はテーブルのクエリも消す）。属していたテーブルの名前は図に
    /// 残っていないので、テーブル名ではなくクエリ名で照合する。同じ名前が複数あれば全部消す
    /// （どれも引数で選び分けられず、生成器も読み飛ばしている）。
    /// </remarks>
    private static QueryToolOutcome RemoveOrphanQueries(
        ErDiagram diagram,
        string tableName,
        string queryName
    )
    {
        var entityIds = diagram.Entities.Select(entity => entity.Id).ToHashSet();
        var orphans = diagram
            .Queries.Where(query =>
                !entityIds.Contains(query.EntityId) && SchemaNames.AreSame(query.Name, queryName)
            )
            .ToList();

        if (orphans.Count == 0)
        {
            return new QueryToolOutcome
            {
                Status = QueryToolStatus.TableNotFound,
                TableName = tableName,
                QueryName = queryName,
            };
        }

        diagram.Queries.RemoveAll(orphans.Contains);

        return new QueryToolOutcome
        {
            Status = QueryToolStatus.Success,
            TableName = tableName,
            QueryName = queryName,
            RemovedOrphans = orphans.Count,
        };
    }

    // ---------------- helpers ----------------

    /// <summary>列 ID から列名を引く（未解決は null＝面側で表示トークンを決める）</summary>
    private static string? ResolveColumnName(
        IReadOnlyDictionary<Guid, string>? columnNames,
        Guid columnId
    ) => columnNames is not null && columnNames.TryGetValue(columnId, out var name) ? name : null;

    /// <summary>戻り形の入力文字列（list/single/count/scalar/projection）を列挙値へ解釈する</summary>
    private static bool TryParseReturnShape(string? value, out QueryReturnShape shape)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "list":
                shape = QueryReturnShape.List;
                return true;
            case "single":
                shape = QueryReturnShape.Single;
                return true;
            case "count":
                shape = QueryReturnShape.Count;
                return true;
            case "scalar":
                shape = QueryReturnShape.Scalar;
                return true;
            case "projection":
                shape = QueryReturnShape.Projection;
                return true;
            default:
                shape = QueryReturnShape.List;
                return false;
        }
    }

    /// <summary>実装方式の入力文字列（dsl/sql/manual）を列挙値へ解釈する（未指定・空は既定）</summary>
    /// <param name="value">入力</param>
    /// <param name="omitted">未指定のときの実装方式（既存のクエリは今の方式・新しいクエリは dsl）</param>
    /// <param name="kind">実装方式</param>
    private static bool TryParseImplementation(
        string? value,
        QueryImplementationKind omitted,
        out QueryImplementationKind kind
    )
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            kind = omitted;
            return true;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case "dsl":
                kind = QueryImplementationKind.Dsl;
                return true;
            case "sql":
                kind = QueryImplementationKind.Sql;
                return true;
            case "manual":
                kind = QueryImplementationKind.Manual;
                return true;
            default:
                kind = QueryImplementationKind.Dsl;
                return false;
        }
    }
}
