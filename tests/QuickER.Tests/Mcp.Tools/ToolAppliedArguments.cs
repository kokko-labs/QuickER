using System.Text.Json.Nodes;
using QuickER.Model;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>成功と答えた呼び出しの引数が図に入ったかの照合（図の意味モデルだけを読む）</summary>
/// <remarks>知らない引数は例外にする（スキーマに引数を足したときに、照合を黙って抜けない）。</remarks>
internal static class ToolAppliedArguments
{
    /// <summary>渡したのに図に入っていない引数の名前</summary>
    /// <param name="tool">ツール</param>
    /// <param name="args">渡した引数</param>
    /// <param name="before">呼び出しの前の図</param>
    /// <param name="after">呼び出しの後の図</param>
    public static List<string> NotApplied(
        string tool,
        JsonObject args,
        ErDiagram before,
        ErDiagram after
    ) =>
        [
            .. args.Where(pair => !IsApplied(tool, args, pair.Key, pair.Value!, after))
                .Select(pair => pair.Key),
        ];

    /// <summary>答えが知らせるべきなのに知らせない変化（外部キーが作られない・種別の変更で外れたもの）</summary>
    public static List<string> Unreported(
        string tool,
        JsonObject args,
        ErDiagram before,
        ErDiagram after,
        string answer
    )
    {
        var problems = new List<string>();

        if (tool is not ("add_relationship" or "set_relationship_property"))
        {
            return problems;
        }

        var current = after.Relationships[^1];
        var touchesPairs =
            tool == "add_relationship"
            || args.ContainsKey("relationship_type")
            || args.ContainsKey("source_columns");

        if (
            touchesPairs
            && current.Type != RelationshipType.ManyToMany
            && current.ColumnPairs.Count == 0
            && !answer.Contains("source_columns", StringComparison.Ordinal)
        )
        {
            problems.Add(
                $"列の対応が無いことと直し方（source_columns）を知らせない（答え: {answer}）"
            );
        }

        if (
            args["source_columns"] is JsonArray columns
            && columns[0]!.GetValue<string>() == "Name"
            && current is { Type: not RelationshipType.ManyToMany, IsLogical: false }
            && !answer.Contains("key", StringComparison.OrdinalIgnoreCase)
        )
        {
            problems.Add($"親のキーでない列を参照したことを知らせない（答え: {answer}）");
        }

        if (
            current.IsLogical
            && (
                answer.Contains("DDL", StringComparison.Ordinal)
                || answer.Contains("FOREIGN KEY", StringComparison.Ordinal)
            )
        )
        {
            problems.Add($"論理のリレーションに、DDL の外部キーの話をした（答え: {answer}）");
        }

        if (tool == "set_relationship_property")
        {
            var old = before.Relationships[^1];

            if (
                old.ColumnPairs.Count > 0
                && current.ColumnPairs.Count == 0
                && !answer.Contains("CustomerId", StringComparison.Ordinal)
            )
            {
                problems.Add($"外した列の対応を名指ししない（答え: {answer}）");
            }

            if (
                old.OnDelete != current.OnDelete
                && !args.ContainsKey("on_delete")
                && !answer.Contains("SET NULL", StringComparison.OrdinalIgnoreCase)
            )
            {
                problems.Add($"外した参照アクションを名指ししない（答え: {answer}）");
            }
        }

        return problems;
    }

    private static bool IsApplied(
        string tool,
        JsonObject args,
        string name,
        JsonNode value,
        ErDiagram after
    ) =>
        tool switch
        {
            "add_entity" or "set_entity_property" => EntityHas(args, name, value, after),
            "add_column" or "set_column_property" => ColumnHas(args, name, value, after),
            "add_relationship" or "set_relationship_property" => RelationshipHas(
                name,
                value,
                after
            ),
            "set_primary_key" => name == "table_name"
                || Same(
                    value,
                    Entity(after, args).GetPrimaryKeyColumnsInOrder().Select(column => column.Name)
                ),
            "set_unique_constraint" => UniqueConstraintHas(args, name, value, after),
            "set_query" => QueryHas(name, value, after),
            _ => throw new ArgumentOutOfRangeException(
                nameof(tool),
                tool,
                "照合を書いていないツール"
            ),
        };

    private static Entity Entity(ErDiagram schema, JsonObject args)
    {
        var name = (args["new_table_name"] ?? args["table_name"])!.GetValue<string>();

        return schema.Entities.Single(entity => entity.TableName == name);
    }

    private static bool EntityHas(JsonObject args, string name, JsonNode value, ErDiagram after)
    {
        var entity = Entity(after, args);

        return name switch
        {
            "table_name" or "new_table_name" => true,
            "memo" => entity.Memo == value.GetValue<string>(),
            "description" => entity.Description == value.GetValue<string>(),
            "exclude_from_sync" => entity.ExcludeFromSync == value.GetValue<bool>(),
            _ => throw Unknown(name),
        };
    }

    private static bool ColumnHas(JsonObject args, string name, JsonNode value, ErDiagram after)
    {
        var column = Entity(after, args)
            .Columns.Single(candidate => candidate.Name == args["column_name"]!.GetValue<string>());

        return name switch
        {
            "table_name" or "column_name" => true,
            "data_type" => column.DataType == value.GetValue<string>(),
            "description" => column.Description == value.GetValue<string>(),
            "is_primary_key" => column.IsPrimaryKey == value.GetValue<bool>(),
            "is_nullable" => ColumnNullability.AllowsNull(column) == value.GetValue<bool>(),
            _ => throw Unknown(name),
        };
    }

    /// <summary>行の図では、足したリレーションも直したリレーションも並びの最後にある</summary>
    private static bool RelationshipHas(string name, JsonNode value, ErDiagram after)
    {
        var relationship = after.Relationships[^1];
        var parent = after.Entities.Single(entity => entity.Id == relationship.SourceEntityId);
        var child = after.Entities.Single(entity => entity.Id == relationship.TargetEntityId);

        return name switch
        {
            "source_table" or "target_table" => true,
            "relationship_type" => relationship.Type.ToString() == value.GetValue<string>(),
            "source_columns" => Same(
                value,
                relationship.ColumnPairs.Select(pair =>
                    parent.Columns.Single(column => column.Id == pair.SourceColumnId).Name
                )
            ),
            "target_columns" => Same(
                value,
                relationship.ColumnPairs.Select(pair =>
                    child.Columns.Single(column => column.Id == pair.TargetColumnId).Name
                )
            ),
            "constraint_name" or "new_constraint_name" => (
                relationship.ConstraintName ?? string.Empty
            ) == value.GetValue<string>(),
            "on_delete" => relationship.OnDelete.ToSqlText() == value.GetValue<string>(),
            "on_update" => relationship.OnUpdate.ToSqlText() == value.GetValue<string>(),
            "is_logical" => relationship.IsLogical == value.GetValue<bool>(),
            "exclude_from_graph_save" => relationship.ExcludeFromGraphSave
                == value.GetValue<bool>(),
            _ => throw Unknown(name),
        };
    }

    private static bool UniqueConstraintHas(
        JsonObject args,
        string name,
        JsonNode value,
        ErDiagram after
    )
    {
        var entity = Entity(after, args);
        var constraint = entity.UniqueConstraints[^1];

        return name switch
        {
            "table_name" => true,
            "columns" => Same(
                value,
                constraint.ColumnIds.Select(id =>
                    entity.Columns.Single(column => column.Id == id).Name
                )
            ),
            "name" => constraint.Name == value.GetValue<string>(),
            "is_logical" => constraint.IsLogical == value.GetValue<bool>(),
            _ => throw Unknown(name),
        };
    }

    /// <summary>行の値は項目ごとに 1 要素だけなので、最初の要素の全部の欄を比べる</summary>
    private static bool QueryHas(string name, JsonNode value, ErDiagram after)
    {
        var query = after.Queries.Single();

        return name switch
        {
            "table_name" or "query_name" => true,
            "description" => query.Description == value.GetValue<string>(),
            "returns" => Lower(query.Returns) == value.GetValue<string>(),
            "implementation" => Lower(query.Implementation) == value.GetValue<string>(),
            "condition" => query.Condition == value.GetValue<string>(),
            "scalar_type" => query.ScalarType == value.GetValue<string>(),
            "result_type_name" => query.ResultTypeName == value.GetValue<string>(),
            "paging" => query.HasPaging == value.GetValue<bool>(),
            "include_graph" => query.IncludeGraph == value.GetValue<bool>(),
            "sql" => value.AsObject().Count == query.Sql.Count
                && value
                    .AsObject()
                    .All(pair =>
                        query.Sql.GetValueOrDefault(pair.Key) == pair.Value!.GetValue<string>()
                    ),
            "parameters" => query.Parameters is [var parameter]
                && parameter.Name == value[0]!["name"]!.GetValue<string>()
                && parameter.Type == value[0]!["type"]!.GetValue<string>()
                && parameter.IsList == (value[0]!["is_list"]?.GetValue<bool>() ?? false)
                && parameter.AllowNull == (value[0]!["allow_null"]?.GetValue<bool>() ?? false)
                && (parameter.OmitWhen == QueryParameterOmission.WhenNull)
                    == (value[0]!["omit_when"] is not null),
            "order_by" => query.OrderBy is [{ Descending: true }],
            "fields" => query.Fields.Count == value.AsArray().Count
                && query.Fields[0].Name == value[0]!["name"]!.GetValue<string>()
                && query.Fields[0].Type == value[0]!["type"]?.GetValue<string>()
                && query.Fields[0].IsNullable == value[0]!["is_nullable"]?.GetValue<bool>(),
            "includes" => query.Includes.Count == value.AsArray().Count,
            _ => throw Unknown(name),
        };
    }

    private static bool Same(JsonNode expected, IEnumerable<string> actual) =>
        expected.AsArray().Select(item => item!.GetValue<string>()).SequenceEqual(actual);

    private static string Lower<TEnum>(TEnum value)
        where TEnum : struct, Enum => value.ToString().ToLowerInvariant();

    private static ArgumentOutOfRangeException Unknown(string name) =>
        new(nameof(name), name, "照合を書いていない引数");
}
