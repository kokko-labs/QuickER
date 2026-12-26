using System.Text.Json;
using QuickER.Model;

namespace QuickER.Mcp.Tools;

/// <summary>
/// <c>set_query</c> で既存のクエリを書き換えたときに、渡さなかったために消えた項目を、引数の綴りで挙げる
/// </summary>
/// <remarks>
/// <para>
/// 据え置くのは実装方式と SQL だけで（<see cref="QueryToolCore.SetQuery"/>）、ほかの項目は渡さなければ消える。消えたことを答えが
/// 名指ししないと、説明だけを直すつもりの呼び出しが、並び順や印を黙って消す。
/// </para>
/// <para>
/// 空の値を明示して渡した項目（<c>""</c>・<c>[]</c>・<c>false</c>）は、消すつもりの指定なので挙げない。
/// </para>
/// </remarks>
internal static class QueryRewriteOmissions
{
    /// <summary>消えた項目の引数の名前（配列の要素の中の印は <c>parameters[].omit_when</c> の形・重複なし）</summary>
    /// <param name="entity">クエリの表</param>
    /// <param name="before">書き換える前の定義</param>
    /// <param name="after">書き換えた後の定義（<paramref name="args"/> の検証を通ったもの＝配列の要素の並びが引数と同じ）</param>
    /// <param name="args">ツールの引数</param>
    public static IReadOnlyList<string> Find(
        Entity entity,
        QueryDefinition before,
        QueryDefinition after,
        JsonElement args
    )
    {
        var dropped = new List<string>();

        Add("description", HasText(before.Description) && !HasText(after.Description));
        Add("scalar_type", HasText(before.ScalarType) && !HasText(after.ScalarType));
        Add("condition", HasText(before.Condition) && !HasText(after.Condition));
        Add("parameters", before.Parameters.Count > 0 && after.Parameters.Count == 0);
        Add("order_by", before.OrderBy.Count > 0 && after.OrderBy.Count == 0);
        Add("paging", before.HasPaging && !after.HasPaging);
        Add("result_type_name", HasText(before.ResultTypeName) && !HasText(after.ResultTypeName));
        Add("fields", before.Fields.Count > 0 && after.Fields.Count == 0);
        Add("includes", before.Includes.Count > 0 && after.Includes.Count == 0);
        Add("include_graph", before.IncludeGraph && !after.IncludeGraph);

        foreach (var (item, now) in Items(args, "parameters").Zip(after.Parameters))
        {
            if (
                before.Parameters.Find(old => SchemaNames.AreSame(old.Name, now.Name))
                is not { } old
            )
            {
                continue;
            }

            AddMark(item, "parameters", "is_list", old.IsList && !now.IsList);
            AddMark(
                item,
                "parameters",
                "omit_when",
                old.OmitWhen != QueryParameterOmission.Never
                    && now.OmitWhen == QueryParameterOmission.Never
            );
            AddMark(item, "parameters", "allow_null", old.AllowNull && !now.AllowNull);
            // 表の名前を省くとクエリの表の列を引くので、同じ名前の列があると、借りる列が黙って替わる
            AddMark(
                item,
                "parameters",
                "source_table",
                old.SourceColumnId is { } oldColumn
                    && now.SourceColumnId is { } newColumn
                    && !IsOwnColumn(oldColumn)
                    && IsOwnColumn(newColumn)
            );
        }

        foreach (var (item, now) in Items(args, "order_by").Zip(after.OrderBy))
        {
            AddMark(
                item,
                "order_by",
                "descending",
                !now.Descending
                    && before.OrderBy.Exists(old => old.ColumnId == now.ColumnId && old.Descending)
            );
        }

        foreach (var (item, now) in Items(args, "fields").Zip(after.Fields))
        {
            AddMark(
                item,
                "fields",
                "is_nullable",
                now.IsNullable is null
                    && before.Fields.Exists(old =>
                        SchemaNames.AreSame(old.Name, now.Name) && old.IsNullable is not null
                    )
            );
        }

        foreach (var (item, now) in Items(args, "includes").Zip(after.Includes))
        {
            // 端を省いた自己参照は子の側を読むので、親を読んでいた Include が黙って替わる
            AddMark(
                item,
                "includes",
                "end",
                now.End == QueryIncludeEnd.Child
                    && Reads(before, now.RelationshipId, QueryIncludeEnd.Parent)
                    && !Reads(after, now.RelationshipId, QueryIncludeEnd.Parent)
            );
        }

        return dropped;

        void Add(string name, bool isDropped)
        {
            if (isDropped && IsOmitted(args, name))
            {
                dropped.Add(name);
            }
        }

        void AddMark(JsonElement item, string array, string name, bool isDropped)
        {
            var path = $"{array}[].{name}";

            if (isDropped && IsOmitted(item, name) && !dropped.Contains(path))
            {
                dropped.Add(path);
            }
        }

        bool IsOwnColumn(Guid columnId) => entity.Columns.Exists(column => column.Id == columnId);
    }

    private static bool Reads(QueryDefinition query, Guid relationshipId, QueryIncludeEnd end) =>
        query.Includes.Exists(include =>
            include.RelationshipId == relationshipId && include.End == end
        );

    /// <summary>渡していないか（<c>null</c> は省略と同じ）</summary>
    private static bool IsOmitted(JsonElement item, string name) =>
        !item.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null;

    private static IEnumerable<JsonElement> Items(JsonElement args, string name) =>
        args.TryGetProperty(name, out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray()
            : [];

    private static bool HasText(string? text) => !string.IsNullOrWhiteSpace(text);
}
