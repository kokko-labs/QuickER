using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>ツールの答えの文を、書き戻しの引数として読めなかったことを知らせる例外</summary>
/// <param name="message">読めなかった所</param>
internal sealed class ToolAnswerUnreadableException(string message) : Exception(message);

/// <summary>
/// 図を読む 2 つのツール（<c>get_diagram_summary</c>・<c>list_queries</c>）の答えの文だけを読み、書き込むツールの引数を組む読み手
/// </summary>
/// <remarks>
/// <para>
/// AI が見るのは答えの文だけなので、製品の整形も構造の結果も使わない。両ホストを同じ読み手で読む（内蔵チャットは中立の表示言語で流す）。
/// </para>
/// <para>
/// 読めない行・読めない印は黙って飛ばさず <see cref="ToolAnswerUnreadableException"/> にする。飛ばすと、文に出ている値を
/// 書き戻しで落としたことが、製品の欠けと見分けられない。
/// </para>
/// </remarks>
internal static partial class ToolAnswerReader
{
    /// <summary>一覧の文から、クエリごとの <c>set_query</c> の引数を組む</summary>
    /// <param name="listing"><c>list_queries</c> の答え</param>
    /// <remarks>SQL の本文は <c>sql {方言}: "…"</c>（JSON の文字列）の行だけから読む。方言名だけの行からは <c>sql</c> を組まない。</remarks>
    public static List<JsonObject> Queries(string listing)
    {
        var queries = new List<JsonObject>();
        string? table = null;
        JsonObject? query = null;

        foreach (var line in listing.Split('\n').Skip(1).Where(line => line.Length > 0))
        {
            if (line.StartsWith('['))
            {
                table = line[1..^1];
                query = null;
            }
            else if (line.StartsWith("  - ", StringComparison.Ordinal))
            {
                var match = QueryHeader().Match(line);

                if (!match.Success || table is null)
                {
                    throw Unreadable(line);
                }

                query = new JsonObject
                {
                    ["table_name"] = table,
                    ["query_name"] = match.Groups["name"].Value,
                    ["returns"] = match.Groups["returns"].Value,
                    ["implementation"] = match.Groups["implementation"].Value,
                };
                queries.Add(query);
            }
            else if (query is null || !line.StartsWith("      ", StringComparison.Ordinal))
            {
                throw Unreadable(line);
            }
            else
            {
                ReadQueryLine(query, line[6..]);
            }
        }

        return queries;
    }

    /// <summary>要約の文から、テーブル・列・主キー・一意制約・リレーションを書き戻す呼び出しを組む（要約の並び）</summary>
    /// <param name="summary"><c>get_diagram_summary</c> の答え</param>
    public static List<(string Tool, JsonObject Args)> Diagram(string summary)
    {
        var calls = new List<(string, JsonObject)>();
        var table = string.Empty;
        var keyColumns = new List<string>();
        JsonObject? entity = null;
        var inRelationships = false;

        foreach (var line in summary.Split('\n').Where(line => line.Length > 0))
        {
            if (inRelationships)
            {
                calls.Add(("set_relationship_property", ReadRelationship(line)));
            }
            else if (line == "Relationships:")
            {
                FlushKey();
                inRelationships = true;
            }
            else if (line.StartsWith('['))
            {
                FlushKey();
                var excluded = line.EndsWith("] (no-sync)", StringComparison.Ordinal);
                table = line[1..line.LastIndexOf(']')];
                entity = new JsonObject
                {
                    ["table_name"] = table,
                    ["description"] = string.Empty,
                    ["exclude_from_sync"] = excluded,
                };
                calls.Add(("set_entity_property", entity));
            }
            else if (line.StartsWith("  description: ", StringComparison.OrdinalIgnoreCase))
            {
                entity!["description"] = line["  description: ".Length..];
            }
            else if (line.StartsWith("  Primary key order: ", StringComparison.Ordinal))
            {
                keyColumns = [.. line["  Primary key order: ".Length..].Split(", ")];
            }
            else if (line.StartsWith("    - ", StringComparison.Ordinal))
            {
                calls.Add(("set_unique_constraint", ReadUniqueConstraint(table, line)));
            }
            else if (line.StartsWith("  - ", StringComparison.Ordinal))
            {
                calls.Add(("set_column_property", ReadColumn(table, line, keyColumns)));
            }
            else if (!SummaryHeading().IsMatch(line))
            {
                throw Unreadable(line);
            }
        }

        FlushKey();

        return calls;

        void FlushKey()
        {
            if (keyColumns.Count > 0)
            {
                calls.Add(
                    (
                        "set_primary_key",
                        new JsonObject { ["table_name"] = table, ["columns"] = Array(keyColumns) }
                    )
                );
                keyColumns = [];
            }
        }
    }

    /// <summary>要約のリレーションの行だけを、<c>set_relationship_property</c> の引数として読む（要約の並び）</summary>
    /// <param name="summary"><c>get_diagram_summary</c> の答え</param>
    public static List<JsonObject> Relationships(string summary) =>
        [
            .. Diagram(summary)
                .Where(call => call.Tool == "set_relationship_property")
                .Select(call => call.Args),
        ];

    /// <summary>クエリの 1 行（字下げを除いた「見出し: 値」）を引数へ足す</summary>
    private static void ReadQueryLine(JsonObject query, string line)
    {
        if (SqlBody().Match(line) is { Success: true } sql)
        {
            var bodies = query["sql"] as JsonObject ?? [];
            bodies[sql.Groups["dialect"].Value] = JsonNode
                .Parse(sql.Groups["body"].Value)!
                .GetValue<string>();
            query["sql"] = bodies;

            return;
        }

        var separator = line.IndexOf(": ", StringComparison.Ordinal);
        var label = separator < 0 ? line : line[..separator];
        var value = separator < 0 ? string.Empty : line[(separator + 2)..];

        switch (label)
        {
            case "description":
                query["description"] = TextOf(value);
                break;
            case "scalar type":
                query["scalar_type"] = value;
                break;
            case "condition":
                query["condition"] = TextOf(value);
                break;
            case "sql dialects" or "sql":
                // 方言の名前と長さだけの行（本文は表とクエリを指した一覧が返す）
                break;
            case "parameters":
                query["parameters"] = new JsonArray([
                    .. SplitItems(value).Select(item => ReadTyped(item, isParameter: true)),
                ]);
                break;
            case "order by":
                query["order_by"] = new JsonArray([.. SplitItems(value).Select(ReadOrdering)]);
                break;
            case "paging":
                query["paging"] = value == "yes";
                break;
            case "includes":
                query["includes"] = new JsonArray([.. SplitItems(value).Select(ReadInclude)]);
                break;
            case "include graph":
                query["include_graph"] = value == "yes";
                break;
            case "result type":
                query["result_type_name"] = value;
                break;
            case "fields":
                query["fields"] = new JsonArray([
                    .. SplitItems(value).Select(item => ReadTyped(item, isParameter: false)),
                ]);
                break;
            default:
                throw Unreadable(line);
        }
    }

    /// <summary>説明・条件の文（引用符で始まれば JSON の文字列）</summary>
    private static string TextOf(string value) =>
        value.StartsWith('"') ? JsonNode.Parse(value)!.GetValue<string>() : value;

    /// <summary>パラメータか射影のフィールド 1 件（「名前: 型か column 列」と、引数の綴りの印）を読む</summary>
    private static JsonNode ReadTyped(string item, bool isParameter)
    {
        var separator = item.IndexOf(": ", StringComparison.Ordinal);

        if (separator < 0)
        {
            throw Unreadable(item);
        }

        var node = new JsonObject { ["name"] = item[..separator] };
        var text = item[(separator + 2)..];

        while (TrailingMark().Match(text) is { Success: true } mark)
        {
            text = text[..mark.Index];

            switch (mark.Groups["mark"].Value)
            {
                case "list" when isParameter:
                    node["is_list"] = true;
                    break;
                case "omit_when: null" when isParameter:
                    node["omit_when"] = "null";
                    break;
                case "omit_when: null_or_empty" when isParameter:
                    node["omit_when"] = "null_or_empty";
                    break;
                case "allow_null" when isParameter:
                    node["allow_null"] = true;
                    break;
                case "is_nullable: true" when !isParameter:
                    node["is_nullable"] = true;
                    break;
                case "is_nullable: false" when !isParameter:
                    node["is_nullable"] = false;
                    break;
                default:
                    throw new ToolAnswerUnreadableException(
                        $"引数の綴りでない印「{mark.Groups["mark"].Value}」: {item}"
                    );
            }
        }

        if (!text.StartsWith("column ", StringComparison.Ordinal))
        {
            node["type"] = text;

            return node;
        }

        var column = text["column ".Length..];
        var dot = column.LastIndexOf('.');

        if (dot >= 0)
        {
            node["source_table"] = column[..dot];
        }

        node["source_column"] = column[(dot + 1)..];

        return node;
    }

    /// <summary>並び順 1 件（「列」か「列 desc」）を読む</summary>
    private static JsonNode ReadOrdering(string item) =>
        item.EndsWith(" desc", StringComparison.Ordinal)
            ? new JsonObject { ["column"] = item[..^5], ["descending"] = true }
            : new JsonObject { ["column"] = item };

    /// <summary>Include 1 件（「表 (parent|child, 制約名)」）を読む</summary>
    private static JsonNode ReadInclude(string item)
    {
        var match = Include().Match(item);

        if (!match.Success)
        {
            throw Unreadable(item);
        }

        var node = new JsonObject
        {
            ["table"] = match.Groups["table"].Value,
            ["end"] = match.Groups["end"].Value,
        };

        if (match.Groups["name"].Success)
        {
            node["constraint_name"] = match.Groups["name"].Value;
        }

        return node;
    }

    /// <summary>列の行を読む（主キーの列なら <paramref name="keyColumns"/> へ足す）</summary>
    private static JsonObject ReadColumn(string table, string line, List<string> keyColumns)
    {
        var match = ColumnLine().Match(line);

        if (!match.Success)
        {
            throw Unreadable(line);
        }

        var flags = match.Groups["flags"].Value.Split(", ");
        var node = new JsonObject
        {
            ["table_name"] = table,
            ["column_name"] = match.Groups["name"].Value,
            ["data_type"] = match.Groups["type"].Value,
            ["description"] = match.Groups["description"].Value,
        };

        if (flags.Contains("PK"))
        {
            // 主キーの列は NULL 許容を変えられないので渡さない
            keyColumns.Add(match.Groups["name"].Value);
        }
        else
        {
            node["is_nullable"] = !flags.Contains("NOT NULL");
        }

        return node;
    }

    /// <summary>一意制約の行を読む（図に保存していない名前の印 <c>(default name)</c> があれば、名前を渡さない）</summary>
    private static JsonObject ReadUniqueConstraint(string table, string line)
    {
        var match = UniqueConstraintLine().Match(line);

        if (!match.Success)
        {
            throw Unreadable(line);
        }

        var node = new JsonObject
        {
            ["table_name"] = table,
            ["columns"] = Array(match.Groups["columns"].Value.Split(", ")),
            ["is_logical"] = match.Groups["logical"].Success,
        };

        if (!match.Groups["default"].Success)
        {
            node["name"] = match.Groups["name"].Value;
        }

        return node;
    }

    /// <summary>リレーションの行を読む（選ぶ名前は、保存した名前・DDL が付ける名前・選ぶための名前のどれか）</summary>
    private static JsonObject ReadRelationship(string line)
    {
        var match = RelationshipLine().Match(line);

        if (!match.Success)
        {
            throw Unreadable(line);
        }

        var node = new JsonObject
        {
            ["source_table"] = match.Groups["source"].Value,
            ["target_table"] = match.Groups["target"].Value,
            ["relationship_type"] = match.Groups["type"].Value,
            ["on_delete"] = ActionOr(match.Groups["delete"]),
            ["on_update"] = ActionOr(match.Groups["update"]),
            ["is_logical"] = match.Groups["logical"].Success,
            ["exclude_from_graph_save"] = match.Groups["graph"].Success,
        };

        if (match.Groups["pairs"].Success)
        {
            var pairs = match
                .Groups["pairs"]
                .Value.Split(", ")
                .Select(pair => pair.Split(" → "))
                .ToList();
            node["source_columns"] = Array(pairs.Select(pair => pair[0]));
            node["target_columns"] = Array(pairs.Select(pair => pair[1]));
        }

        var name = match.Groups["name"].Value;

        if (SelectionName().Match(name) is { Success: true } selection)
        {
            node["constraint_name"] = selection.Groups["name"].Value;
        }
        else if (name.EndsWith(" (default name)", StringComparison.Ordinal))
        {
            node["constraint_name"] = name[..^" (default name)".Length];
        }
        else if (name.Length > 0 && name != "(unnamed)")
        {
            node["constraint_name"] = name;
            node["new_constraint_name"] = name;
        }

        return node;

        static string ActionOr(Group group) => group.Success ? group.Value : "NO ACTION";
    }

    /// <summary>「, 」で区切られた項目へ分ける（括弧の中の区切りでは分けない）</summary>
    private static List<string> SplitItems(string text)
    {
        var items = new List<string>();
        var depth = 0;
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0 && i + 1 < text.Length && text[i + 1] == ' ':
                    items.Add(text[start..i]);
                    start = i + 2;
                    break;
            }
        }

        items.Add(text[start..]);

        return items;
    }

    private static JsonArray Array(IEnumerable<string> values) =>
        new([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]);

    private static ToolAnswerUnreadableException Unreadable(string line) =>
        new($"書き戻しの引数として読めない行: {line}");

    [GeneratedRegex(
        "^  - (?<name>.+): (?<returns>list|single|count|scalar|projection), (?<implementation>dsl|sql|manual)$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex QueryHeader();

    [GeneratedRegex("^sql (?<dialect>[a-z]+): (?<body>\".*\")$", RegexOptions.CultureInvariant)]
    private static partial Regex SqlBody();

    [GeneratedRegex(@" \((?<mark>[^()]+)\)$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingMark();

    [GeneratedRegex(
        @"^(?<table>.+) \((?<end>parent|child)(?:, (?<name>.+))?\)$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Include();

    [GeneratedRegex(
        @"^  - (?<name>.+?): (?<type>.*?)(?: \((?<flags>(?:PK|FK|NOT NULL)(?:, (?:PK|FK|NOT NULL))*)\))?(?: // (?<description>.*))?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex ColumnLine();

    [GeneratedRegex(
        @"^    - (?<name>.+?)(?<default> \(default name\))? \((?<columns>[^()]*)\)(?<logical> \(logical\))?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex UniqueConstraintLine();

    [GeneratedRegex(
        @"^  (?<source>.+?) → (?<target>.+?) \((?<type>OneToOne|OneToMany|ManyToMany)(?:, FK: \((?<pairs>.+?)\))?(?:, on delete (?<delete>[A-Z ]+))?(?:, on update (?<update>[A-Z ]+))?(?<logical>, logical)?(?<graph>, no-graph-save)?\)(?: \[(?<name>.*)\])?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex RelationshipLine();

    [GeneratedRegex(
        "^\\(unnamed; select it with \"(?<name>.+)\"\\)$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex SelectionName();

    [GeneratedRegex(
        "^(?:Target DBMS: |Tables: |Relationships: |  Unique constraints:$)",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex SummaryHeading();
}
