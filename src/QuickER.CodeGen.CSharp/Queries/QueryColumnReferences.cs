using QuickER.Model;

namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>名前付きクエリが列を参照している箇所の種類</summary>
public enum QueryColumnUsageKind
{
    /// <summary>パラメータの型の参照元（<see cref="QueryParameter.SourceColumnId"/>）</summary>
    Parameter,

    /// <summary>並び順（<see cref="QueryOrdering.ColumnId"/>）</summary>
    SortOrder,

    /// <summary>射影フィールドの参照元（<see cref="ProjectionField.SourceColumnId"/>）</summary>
    Field,

    /// <summary>簡易 DSL の条件の中の列名（<see cref="QueryDefinition.Condition"/>）</summary>
    Condition,
}

/// <summary>名前付きクエリが列を参照している箇所 1 つ</summary>
/// <param name="Kind">参照の種類</param>
/// <param name="Name">パラメータ名・フィールド名（並び順と条件は null）</param>
public sealed record QueryColumnUsage(QueryColumnUsageKind Kind, string? Name);

/// <summary>列を参照している名前付きクエリ 1 本と、その参照の箇所</summary>
/// <param name="Query">クエリ</param>
/// <param name="Usages">参照の箇所（パラメータ・並び順・射影フィールド・条件の順。並び順と条件は多くとも 1 つ）</param>
public sealed record QueryColumnReference(
    QueryDefinition Query,
    IReadOnlyList<QueryColumnUsage> Usages
);

/// <summary>
/// 名前付きクエリの中の列の参照を探す（列の削除で参照が切れるクエリを知らせる・列名の変更で条件を追従させる）
/// </summary>
/// <remarks>
/// <para>
/// 列の削除はクエリを書き換えない。パラメータ・射影フィールドを消すとメソッドの引数・DTO の形が変わり、条件から列を外すと
/// 条件の意味が変わるため（名前の変更の追従が「条件式で読める名前のときだけ書き換える」のと同じ考え方）。代わりに、
/// 切れる参照をツールの応答（<see cref="DescribeRemovedColumn"/>）と GUI のステータスバーで名指しする。列が Undo で
/// 戻れば、Id も名前も同じなので参照はそのまま生き返る。
/// </para>
/// <para>
/// パラメータはほかの表の列から型を借りられる（<see cref="QueryParameterSources"/>）ので、列の削除はほかの表のクエリの
/// パラメータも数え、表の削除（<see cref="FindForRemovedTables"/>・<see cref="DescribeRemovedTable"/>）はほかの表の
/// クエリが借りていたパラメータを名指しする。並び順・射影フィールド・条件はクエリの表の列だけを指すので、ほかの表の
/// クエリでは数えない。
/// </para>
/// <para>
/// 条件の中の列名の読み方（<see cref="FindInCondition"/>）は名前の変更の追従（<see cref="QueryConditionRenamer"/>）と
/// 共有する。写しを作ると、追従が書き換える参照と削除で名指しする参照が食い違う。
/// </para>
/// </remarks>
public static class QueryColumnReferences
{
    /// <summary>
    /// 条件式（簡易 DSL）の中で、指定した列名を指す列参照（名前の同一性は <see cref="SchemaNames.AreSame"/>）を返す。
    /// パース不能な条件は列参照の位置が信用できないので null を返す
    /// </summary>
    /// <param name="conditionText">簡易 DSL の条件式</param>
    /// <param name="columnName">列名</param>
    /// <remarks>パラメータ（<c>@名前</c>）と文字列リテラルの中の同じ綴りは列参照ではないので含まない。</remarks>
    public static IReadOnlyList<ColumnReference>? FindInCondition(
        string conditionText,
        string columnName
    )
    {
        ArgumentNullException.ThrowIfNull(conditionText);
        ArgumentNullException.ThrowIfNull(columnName);

        var parsed = QueryConditionParser.Parse(conditionText);

        if (parsed.Root is null)
        {
            return null;
        }

        return parsed
            .ColumnReferences.Where(reference => SchemaNames.AreSame(reference.Text, columnName))
            .ToList();
    }

    /// <summary>名前付きクエリのうち、指定した列を参照しているものを、参照の箇所つきで返す</summary>
    /// <param name="queries">図の名前付きクエリ</param>
    /// <param name="entityId">列が属するテーブルの Id</param>
    /// <param name="columnId">列の Id（パラメータ・並び順・射影フィールドの参照を照合する）</param>
    /// <param name="columnName">列名（条件の中の列名を照合する）</param>
    /// <remarks>
    /// <para>
    /// そのテーブルのクエリはパラメータ・並び順・射影フィールド・条件を数え、ほかのテーブルのクエリは列の Id で型を借りる
    /// パラメータだけを数える（ほかのテーブルの並び順・射影フィールド・条件はそのテーブルの列を指し、同じ名前の列が
    /// あっても数えない）。結果はクエリの並びの順。
    /// </para>
    /// <para>
    /// 条件は実装方式が簡易 DSL のときだけ数える（生 SQL・手動実装では条件を使わず、切れても検証も生成も止まらない）。
    /// パース不能な条件は数えない。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<QueryColumnReference> Find(
        IEnumerable<QueryDefinition> queries,
        Guid entityId,
        Guid columnId,
        string columnName
    )
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(columnName);

        var found = new List<QueryColumnReference>();

        foreach (var query in queries)
        {
            var usages = ParameterUsages(query, id => id == columnId);

            if (query.EntityId != entityId)
            {
                if (usages.Count > 0)
                {
                    found.Add(new QueryColumnReference(query, usages));
                }

                continue;
            }

            if (query.OrderBy.Any(ordering => ordering.ColumnId == columnId))
            {
                usages.Add(new QueryColumnUsage(QueryColumnUsageKind.SortOrder, null));
            }

            usages.AddRange(
                query
                    .Fields.Where(field => field.SourceColumnId == columnId)
                    .Select(field => new QueryColumnUsage(QueryColumnUsageKind.Field, field.Name))
            );

            if (
                query.Implementation == QueryImplementationKind.Dsl
                && query.Condition is { } condition
                && FindInCondition(condition, columnName) is { Count: > 0 }
            )
            {
                usages.Add(new QueryColumnUsage(QueryColumnUsageKind.Condition, null));
            }

            if (usages.Count > 0)
            {
                found.Add(new QueryColumnReference(query, usages));
            }
        }

        return found;
    }

    /// <summary>
    /// 削除するテーブルの外のクエリのうち、削除するテーブルの列から型を借りるパラメータを持つものを、パラメータつきで返す
    /// </summary>
    /// <param name="queries">図の名前付きクエリ</param>
    /// <param name="entityIds">削除するテーブルの Id（そのテーブルのクエリはテーブルと一緒に消えるので数えない）</param>
    /// <param name="columnIds">削除するテーブルの列の Id</param>
    /// <remarks>
    /// <para>
    /// 一緒に削除するテーブルどうしの参照は数えない（まとめて削除したテーブルのクエリが互いの列を借りていても、クエリごと
    /// 消える）。結果はクエリの並びの順。
    /// </para>
    /// <para>
    /// テーブルの削除はクエリを書き換えない（列の削除と同じ）。テーブルを Undo で戻せば列も同じ Id で戻り、参照は生き返る。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<QueryColumnReference> FindForRemovedTables(
        IEnumerable<QueryDefinition> queries,
        IReadOnlySet<Guid> entityIds,
        IReadOnlySet<Guid> columnIds
    )
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentNullException.ThrowIfNull(columnIds);

        var found = new List<QueryColumnReference>();

        foreach (var query in queries.Where(query => !entityIds.Contains(query.EntityId)))
        {
            var usages = ParameterUsages(query, columnIds.Contains);

            if (usages.Count > 0)
            {
                found.Add(new QueryColumnReference(query, usages));
            }
        }

        return found;
    }

    /// <summary>
    /// 列を削除したツールの応答へ足す英語の注意文（参照しているクエリが無ければ null）。MCP のツールホストと内蔵チャットの
    /// ツールが同じ文を返す
    /// </summary>
    /// <param name="tableName">列を削除したテーブル名</param>
    /// <param name="columnName">削除した列名</param>
    /// <param name="entityId">列を削除したテーブルの Id</param>
    /// <param name="references"><see cref="Find"/> の結果（列を削除する前に求めたもの）</param>
    /// <param name="tableNameOf">ほかのテーブルのクエリのテーブル名の引き当て（引けなければクエリ名だけを書く）</param>
    /// <remarks>
    /// そのテーブルのクエリの文は先に置き、ほかのテーブルのクエリ（型を借りたパラメータ）は「テーブル.クエリ」で後ろに
    /// 並べる。そのテーブルのクエリだけなら、そのテーブルの 1 文と直し方の 1 文だけになる。
    /// </remarks>
    public static string? DescribeRemovedColumn(
        string tableName,
        string columnName,
        Guid entityId,
        IReadOnlyList<QueryColumnReference> references,
        Func<Guid, string?> tableNameOf
    )
    {
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(tableNameOf);

        if (references.Count == 0)
        {
            return null;
        }

        var own = references.Where(reference => reference.Query.EntityId == entityId).ToList();
        var others = references.Where(reference => reference.Query.EntityId != entityId).ToList();
        var sentences = new List<string>();

        if (own.Count > 0)
        {
            sentences.Add(
                $"Named queries on table '{tableName}' still refer to the removed column '{columnName}': {DescribeQueries(own, null)}."
            );
        }

        if (others.Count > 0)
        {
            var subject = own.Count > 0 ? "it" : $"the removed column '{tableName}.{columnName}'";
            sentences.Add(
                $"Named queries on other tables use {subject} as a parameter type: {DescribeQueries(others, tableNameOf)}."
            );
        }

        sentences.Add("Fix them with set_query or remove them with remove_query.");
        return string.Join(" ", sentences);
    }

    /// <summary>
    /// テーブルを削除したツールの応答へ足す英語の注意文（ほかのテーブルのクエリが列を借りていなければ null）。MCP のツール
    /// ホストと内蔵チャットのツールが同じ文を返す
    /// </summary>
    /// <param name="tableName">削除したテーブル名</param>
    /// <param name="references"><see cref="FindForRemovedTables"/> の結果（テーブルを削除する前に求めたもの）</param>
    /// <param name="tableNameOf">クエリのテーブル名の引き当て（引けなければクエリ名だけを書く）</param>
    public static string? DescribeRemovedTable(
        string tableName,
        IReadOnlyList<QueryColumnReference> references,
        Func<Guid, string?> tableNameOf
    )
    {
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(tableNameOf);

        if (references.Count == 0)
        {
            return null;
        }

        return $"Named queries on other tables use columns of the removed table '{tableName}' as parameter types: {DescribeQueries(references, tableNameOf)}. Fix them with set_query or remove them with remove_query.";
    }

    /// <summary>
    /// クエリの名指しの名前（<paramref name="tableNameOf"/> でテーブル名を引ければ「テーブル.クエリ」）。GUI のステータスバーもこの名前で並べる
    /// </summary>
    /// <param name="query">クエリ</param>
    /// <param name="tableNameOf">クエリのテーブル名の引き当て（null か引けなければクエリ名だけ）</param>
    public static string QualifiedName(QueryDefinition query, Func<Guid, string?>? tableNameOf)
    {
        ArgumentNullException.ThrowIfNull(query);

        return tableNameOf?.Invoke(query.EntityId) is { } table
            ? $"{table}.{query.Name}"
            : query.Name;
    }

    /// <summary>テーブルの並びからテーブル名の引き当てを作る（同じ Id のテーブルが 2 つあれば先のもの）</summary>
    /// <param name="entities">図のテーブル</param>
    public static Func<Guid, string?> TableNameLookup(IEnumerable<Entity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);

        var names = new Dictionary<Guid, string>();

        foreach (var entity in entities)
        {
            names.TryAdd(entity.Id, entity.TableName);
        }

        return id => names.GetValueOrDefault(id);
    }

    /// <summary>参照の並びの英語の表記（クエリごとに名前と参照の箇所）</summary>
    private static string DescribeQueries(
        IEnumerable<QueryColumnReference> references,
        Func<Guid, string?>? tableNameOf
    ) =>
        string.Join(
            ", ",
            references.Select(reference =>
                $"{QualifiedName(reference.Query, tableNameOf)} ({string.Join(", ", reference.Usages.Select(DescribeUsage))})"
            )
        );

    /// <summary>クエリのパラメータのうち、型を借りる列が条件に合うものの参照の箇所</summary>
    private static List<QueryColumnUsage> ParameterUsages(
        QueryDefinition query,
        Func<Guid, bool> matches
    ) =>
        query
            .Parameters.Where(parameter =>
                parameter.SourceColumnId is { } sourceColumnId && matches(sourceColumnId)
            )
            .Select(parameter => new QueryColumnUsage(
                QueryColumnUsageKind.Parameter,
                parameter.Name
            ))
            .ToList();

    /// <summary>参照の箇所 1 つの英語の表記</summary>
    private static string DescribeUsage(QueryColumnUsage usage) =>
        usage.Kind switch
        {
            QueryColumnUsageKind.Parameter => $"parameter '{usage.Name}'",
            QueryColumnUsageKind.SortOrder => "sort order",
            QueryColumnUsageKind.Field => $"field '{usage.Name}'",
            QueryColumnUsageKind.Condition => "condition",
            _ => throw new ArgumentOutOfRangeException(nameof(usage)),
        };
}
