using QuickER.Dialects;

namespace QuickER.Mcp;

/// <summary>
/// ER 図操作ツールの定義（スキーマ）の正本。エンティティ・カラム・リレーションの追加／削除／変更・
/// 主キーの定義・一意制約の定義／削除・図の要約取得（13 ツール）に加え、名前付きクエリの定義／一覧／削除（set_query /
/// list_queries / remove_query）を含む 16 ツールを、外部 AI エージェント向けの中立言語（英語）で記述する
/// </summary>
/// <remarks>
/// 実行（VM 操作）は app 側が担う。各 LLM SDK 形式（OpenAI / Anthropic）への変換は
/// AI 層の <c>QuickER.AI.ChatToolConverter</c> が本カタログの定義を用いて行う。
/// </remarks>
public static class ErDiagramToolCatalog
{
    /// <summary>
    /// stdio MCP サーバが初期化時にクライアントへ返す使用指針（MCP の instructions フィールド・英語）。
    /// 外部エージェントが「特に指示がない限りの既定ルール」（命名規則・単一 PK・FK 手順など）を知る正式経路。
    /// あくまで誘導であり強制はしない（ルール外の図もツール上は表現できる＝ユーザー指示への柔軟性を残す）
    /// </summary>
    public const string ServerInstructions =
        "QuickER ER-diagram MCP server. The tools edit a diagram JSON file (DiagramDocument format) and generate SQL DDL / C# code from it.\n"
        + "\n"
        + "Design guidelines (defaults - follow the user's explicit instructions when they differ):\n"
        + "- Before modifying an existing diagram, call get_diagram_summary to see its current state (and list_queries when working with named queries).\n"
        + "- Naming: unless the user requests a different convention, use PascalCase singular table names (e.g., Customer, OrderItem). When the diagram already has tables, match their existing naming style (casing and singular/plural) instead.\n"
        + "- Give each table exactly one primary key column, added first with add_column is_primary_key=true (composite primary keys are not supported by the code generator, though the diagram and the generated DDL are). When the user does want a composite key, declare its columns and their order with set_primary_key.\n"
        + "- Add foreign key columns with is_primary_key=false (usually is_nullable=false), then define the reference with add_relationship, giving source_columns and target_columns explicitly. The two arrays are parallel and must have the same length; a single entry each is the usual single-column foreign key, and two or more entries define a composite foreign key. Add foreign keys with different roles as separate relationships.\n"
        + "- Unique constraints: set_unique_constraint is an upsert keyed by (table_name, set of columns); the primary key already enforces uniqueness of its own columns, so add one only for other columns or column combinations that must be unique.\n"
        + "- Logical constraints: is_logical=true on add_relationship or set_unique_constraint defines a foreign key or unique constraint that the diagram and the generated C# code treat as real, but that the generated DDL and schema sync never create in the database.\n"
        + "- To change an existing relationship (type, column pairs, ON DELETE / ON UPDATE, logical, graph save, constraint name), use set_relationship_property instead of removing and adding it again: a re-added relationship is a new one, and named queries that include the old one stop working.\n"
        + "- Named queries: set_query is an upsert keyed by (table_name, query_name); definitions are validated before saving.\n"
        + "- Before writing a generation config for generate_csharp, call get_generation_config_schema to discover the available keys.\n"
        + "- When a tool returns an error, follow the message to correct the call and retry.";

    /// <summary>参照アクションの引数（<c>on_delete</c>・<c>on_update</c>）のスキーマの値の一覧</summary>
    /// <remarks>
    /// このプロジェクトは Model を参照しないので、Model の参照アクションの SQL の表記（<c>ToSqlText</c>）を書き写す。
    /// 2 つのホストは大文字小文字・空白・<c>_</c>・<c>-</c> のゆれを Model の <c>ForeignKeyReferentialActionHelper.TryParse</c> で読む。
    /// 一覧と Model の表記の一致は <c>McpToolStructureGuardTests</c> が見る。
    /// </remarks>
    public static IReadOnlyList<string> ReferentialActionValues { get; } =
    ["NO ACTION", "CASCADE", "SET NULL", "SET DEFAULT"];

    /// <summary>参照アクションの引数の説明文</summary>
    /// <param name="clause">句の名前（<c>ON DELETE</c> か <c>ON UPDATE</c>）</param>
    /// <param name="presence">省略のときの扱い（括弧の中に書く文）</param>
    private static string ReferentialActionDescription(string clause, string presence) =>
        $"Referential action of the foreign key's {clause} clause ({presence}): NO ACTION, CASCADE, SET NULL or SET DEFAULT. Case, spaces, underscores and hyphens are ignored; any other value is rejected. Must be NO ACTION for ManyToMany.";

    /// <summary>全 ER 図操作ツールの定義一覧を返す</summary>
    public static IReadOnlyList<ToolDefinition> GetDefinitions()
    {
        return
        [
            new ToolDefinition
            {
                Name = ErDiagramToolNames.GetDiagramSummary,
                Description =
                    "Returns a text listing of the entities (tables), their unique constraints, and the relationships (foreign keys, each with its constraint name and column pairs) in the current ER diagram. A name followed by (default name) is not stored in the diagram: it is the name the generated DDL gives. A relationship shown as (unnamed; select it with \"...\") has no constraint name; pass the quoted name as constraint_name to select it, but never as a new name.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new { },
                    required = Array.Empty<string>(),
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.AddEntity,
                Description =
                    "Adds a new entity (table) to the ER diagram. No columns are created, so after adding, first define exactly one primary key column with add_column, then define the remaining columns. Unless the user requests a different convention, use PascalCase singular table names (e.g., Customer, OrderItem); if the diagram already has tables, match their existing naming style. The name must not be empty, must not have an empty part before or after its first '.' (as in 'dbo.' or '.Order'), and must not match an existing table's name ignoring case.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new { type = "string", description = "Table name" },
                        description = new
                        {
                            type = "string",
                            description = "Table description (optional)",
                        },
                    },
                    required = new[] { "table_name" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.RemoveEntity,
                Description =
                    "Removes the entity with the specified table name from the ER diagram, together with every relationship that connects to it and every named query defined on it (the result names the removed queries). No tool brings the removed queries back, and adding a table with the same name again does not restore them.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table to remove",
                        },
                    },
                    required = new[] { "table_name" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.AddColumn,
                Description =
                    "Adds a column to the specified table. Give each table exactly one primary key column: a second one is not rejected, and the diagram, the generated DDL and the schema sync all support a composite key, but the C# code generator does not. To declare a composite key - or to change which columns the key is made of, and in which order - call set_primary_key. A primary key column is always NOT NULL, so is_nullable is ignored when is_primary_key=true (to allow NULL, first take the column out of the key with set_primary_key). Columns that point at another table are not part of this table's primary key: add them as ordinary columns with is_primary_key=false and define the reference with add_relationship. data_type must not be empty, and a column whose name matches another column of the same table ignoring case is rejected.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new { type = "string", description = "Table name" },
                        column_name = new { type = "string", description = "Column name" },
                        data_type = new
                        {
                            type = "string",
                            description = "Data type (e.g., int, nvarchar(100), datetime2)",
                        },
                        is_primary_key = new
                        {
                            type = "boolean",
                            description = "Whether the column is a primary key",
                        },
                        is_nullable = new
                        {
                            type = "boolean",
                            description = "Whether NULL is allowed",
                        },
                        description = new
                        {
                            type = "string",
                            description = "Column description (optional)",
                        },
                    },
                    required = new[] { "table_name", "column_name", "data_type" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.RemoveColumn,
                Description =
                    "Removes a column from the specified table. Any UNIQUE constraint that includes the column is removed together with it (a constraint is never silently narrowed to the remaining columns). Named queries that refer to the column are left unchanged, and the result names each of them with what refers to the column.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new { type = "string", description = "Table name" },
                        column_name = new
                        {
                            type = "string",
                            description = "Name of the column to remove",
                        },
                    },
                    required = new[] { "table_name", "column_name" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.SetEntityProperty,
                Description =
                    "Changes an entity's properties (table name, memo, description, exclusion from sync). A new table name must not be empty, must not have an empty part before or after its first '.' (as in 'dbo.' or '.Order'), and must not match another table's name ignoring case (changing only the case of the table's own name is allowed). When the call is rejected, none of the given properties is changed.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table to change",
                        },
                        new_table_name = new
                        {
                            type = "string",
                            description = "New table name (if renaming)",
                        },
                        memo = new { type = "string", description = "Memo (if changing)" },
                        description = new
                        {
                            type = "string",
                            description = "Description (if changing)",
                        },
                        exclude_from_sync = new
                        {
                            type = "boolean",
                            description = "true to leave the table out of the generated two-way sync, false to include it again (if changing). It does not affect DDL.",
                        },
                    },
                    required = new[] { "table_name" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.SetColumnProperty,
                Description =
                    "Changes a column's properties (description, data type, nullability) in the specified table. Specify at least one of description, data_type, or is_nullable. A primary key column is always NOT NULL, so is_nullable is ignored for it (to allow NULL, first take the column out of the key with set_primary_key). An empty data_type is rejected, and then none of the given properties is changed.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table to change",
                        },
                        column_name = new
                        {
                            type = "string",
                            description = "Name of the column to change",
                        },
                        description = new
                        {
                            type = "string",
                            description = "Column description (specify to change)",
                        },
                        data_type = new
                        {
                            type = "string",
                            description = "Data type (specify to change; e.g., int, nvarchar(100), datetime2)",
                        },
                        is_nullable = new
                        {
                            type = "boolean",
                            description = "Nullability flag (specify to change)",
                        },
                    },
                    required = new[] { "table_name", "column_name" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.AddRelationship,
                Description =
                    "Adds a relationship (foreign key) between two tables. To specify the mapping reliably, also provide source_columns (the referenced column names of the parent table) and target_columns (the foreign key column names of the child table). The two arrays are parallel: entry i of source_columns is referenced by entry i of target_columns, they must have the same length, and their order is the declaration order of the foreign key. One entry each is the usual single-column foreign key; two or more entries define a composite foreign key. When both arrays are omitted, every primary key column of the parent table is paired with a child column inferred from the column names (a parent column whose counterpart cannot be inferred is left out of the mapping). Add foreign keys with different roles as separate relationships; a second relationship between the same parent and child over the same column pairs (in any order) is rejected, because it would be the same foreign key again. Each relationship gets a constraint name that no other constraint in the diagram uses: FK_{child}_{parent} by default, with the child's foreign key column names appended (and then a number) when that name is taken, so a second foreign key between the same two tables gets a distinct name. To choose the name yourself, give constraint_name; a name already used by a foreign key, primary key or unique constraint (ignoring case) is rejected. The result reports the name, which remove_relationship accepts. Set is_logical=true for a logical relationship: the diagram and the generated C# code treat it as a real foreign key, but the generated DDL and schema sync never create it in the database. A logical relationship without constraint_name stays unnamed (no default name is assigned; the result shows the name that selects it), and the note about referenced columns that are not a key is not given for it. For a real relationship, logical unique constraints of the parent table do not count as keys in that note, because the database does not have them. Set exclude_from_graph_save=true to leave the child table out of graph saves: in the generated C# code, saving or deleting the parent with the related children (graph save, IncludeGraph, cascade delete) neither writes nor deletes the children of this relationship, while named queries can still load them with Include. It takes effect for a relationship with exactly one column pair and is rejected for ManyToMany. A ManyToMany relationship has no column pairs, so source_columns and target_columns are rejected for it; to store the columns, add a junction table and connect it with two OneToMany relationships. on_delete and on_update set the referential actions of the foreign key (NO ACTION, CASCADE, SET NULL or SET DEFAULT; omitted means NO ACTION); a value other than NO ACTION is rejected for ManyToMany, which has no foreign key. To change any of these later, use set_relationship_property.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        source_table = new
                        {
                            type = "string",
                            description = "Referenced (parent) table name",
                        },
                        source_columns = new
                        {
                            type = "array",
                            description = "Referenced column names in the parent table, in declaration order (usually its primary key columns). Must have the same length as target_columns, and the same column cannot be listed twice. Omit both arrays to derive the mapping from the parent's primary key columns.",
                            items = new { type = "string" },
                        },
                        target_table = new
                        {
                            type = "string",
                            description = "Referencing (child) table name",
                        },
                        target_columns = new
                        {
                            type = "array",
                            description = "Foreign key column names in the child table, in declaration order. Entry i references entry i of source_columns, and the same column cannot be listed twice.",
                            items = new { type = "string" },
                        },
                        relationship_type = new
                        {
                            type = "string",
                            @enum = new[] { "OneToOne", "OneToMany", "ManyToMany" },
                            description = "Relationship type (case is ignored; any other value is rejected)",
                        },
                        constraint_name = new
                        {
                            type = "string",
                            description = "Constraint name of the new foreign key (optional). Must not be used by any other foreign key, primary key or unique constraint in the diagram, ignoring case. Omit it to get FK_{child}_{parent}, made unique automatically when another constraint already has that name (a logical relationship stays unnamed instead).",
                        },
                        is_logical = new
                        {
                            type = "boolean",
                            description = "Whether the relationship is logical (optional, default false): kept in the diagram and the generated C# code, but never created in the database by the generated DDL or schema sync.",
                        },
                        exclude_from_graph_save = new
                        {
                            type = "boolean",
                            description = "Whether the generated C# graph save leaves the children of this relationship out (optional, default false): saving or deleting the parent with its children does not write or delete them, but named queries can still load them with Include. Cannot be true for ManyToMany.",
                        },
                        on_delete = new
                        {
                            type = "string",
                            @enum = ReferentialActionValues,
                            description = ReferentialActionDescription(
                                "ON DELETE",
                                "optional, default NO ACTION"
                            ),
                        },
                        on_update = new
                        {
                            type = "string",
                            @enum = ReferentialActionValues,
                            description = ReferentialActionDescription(
                                "ON UPDATE",
                                "optional, default NO ACTION"
                            ),
                        },
                    },
                    required = new[] { "source_table", "target_table", "relationship_type" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.RemoveRelationship,
                Description =
                    "Removes the relationship between two tables. When several relationships run in the same direction between the same pair of tables, identify the one to remove with constraint_name; without it the call fails and lists the candidate constraint names (get_diagram_summary shows them too). The result names the column pairs of the removed relationship and the current names of the relationships that remain between the two tables: a default name can move to another relationship when one is removed. If you did not receive the result of a call, do not repeat it; check with get_diagram_summary first, because the same call may remove another relationship.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        source_table = new
                        {
                            type = "string",
                            description = "Referenced table name",
                        },
                        target_table = new
                        {
                            type = "string",
                            description = "Referencing table name",
                        },
                        constraint_name = new
                        {
                            type = "string",
                            description = "Constraint name of the relationship to remove (optional; needed only when several relationships connect the same pair of tables in the same direction).",
                        },
                    },
                    required = new[] { "source_table", "target_table" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.SetRelationshipProperty,
                Description =
                    "Changes properties of an existing relationship (foreign key) in place. The relationship keeps its identity, so named queries that include it keep working; removing it and adding it again would break them. Identify it as remove_relationship does: source_table and target_table, plus constraint_name when several relationships connect the same pair of tables in the same direction (a relationship without a stored name is chosen by the name get_diagram_summary shows for it: the default name, or the quoted name of an unnamed relationship). Specify at least one property to change; omitted properties keep their current values. on_delete and on_update take NO ACTION, CASCADE, SET NULL or SET DEFAULT. Changing relationship_type to ManyToMany removes the column pairs and resets on_delete and on_update to NO ACTION, so other referential actions, exclude_from_graph_save=true, source_columns and target_columns are rejected when the relationship is ManyToMany after the call. source_columns and target_columns replace the column pairs and follow the rules of add_relationship: both arrays together, the same length, no column twice, and not the same set of pairs as another relationship between the same parent and child. new_constraint_name renames the foreign key; a name already used by another foreign key, primary key or unique constraint (ignoring case) is rejected, and an empty string removes the stored name, so the generated DDL gives the default name (a logical relationship then stays unnamed). When the call is rejected, nothing is changed.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        source_table = new
                        {
                            type = "string",
                            description = "Referenced (parent) table name of the relationship to change",
                        },
                        target_table = new
                        {
                            type = "string",
                            description = "Referencing (child) table name of the relationship to change",
                        },
                        constraint_name = new
                        {
                            type = "string",
                            description = "Constraint name of the relationship to change (optional; needed only when several relationships connect the same pair of tables in the same direction).",
                        },
                        relationship_type = new
                        {
                            type = "string",
                            @enum = new[] { "OneToOne", "OneToMany", "ManyToMany" },
                            description = "New relationship type (if changing; case is ignored, any other value is rejected)",
                        },
                        source_columns = new
                        {
                            type = "array",
                            description = "New referenced column names in the parent table, in declaration order (if changing the column pairs; give target_columns too).",
                            items = new { type = "string" },
                        },
                        target_columns = new
                        {
                            type = "array",
                            description = "New foreign key column names in the child table, in declaration order. Entry i references entry i of source_columns.",
                            items = new { type = "string" },
                        },
                        on_delete = new
                        {
                            type = "string",
                            @enum = ReferentialActionValues,
                            description = ReferentialActionDescription("ON DELETE", "if changing"),
                        },
                        on_update = new
                        {
                            type = "string",
                            @enum = ReferentialActionValues,
                            description = ReferentialActionDescription("ON UPDATE", "if changing"),
                        },
                        is_logical = new
                        {
                            type = "boolean",
                            description = "Whether the relationship is logical (if changing): kept in the diagram and the generated C# code, but never created in the database by the generated DDL or schema sync.",
                        },
                        exclude_from_graph_save = new
                        {
                            type = "boolean",
                            description = "Whether the generated C# graph save leaves the children of this relationship out (if changing). Cannot be true for ManyToMany.",
                        },
                        new_constraint_name = new
                        {
                            type = "string",
                            description = "New constraint name of the foreign key (if renaming). Must not be used by any other foreign key, primary key or unique constraint in the diagram, ignoring case. An empty string removes the stored name.",
                        },
                    },
                    required = new[] { "source_table", "target_table" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.SetPrimaryKey,
                Description =
                    "Sets the primary key of a table. Matched by table_name alone: a table has at most one primary key, so this call always replaces the current one - the listed columns become the key in the order given, and any other column of the table stops being part of it. Column order matters here (unlike set_unique_constraint): it is the order of the generated PRIMARY KEY constraint and of the index behind it, and get_diagram_summary reports it whenever it differs from the table's column order. The listed columns are also made NOT NULL, because a primary key column cannot be null; a column dropped from the key keeps the nullability it had. Nothing is checked against relationships: dropping a column that a relationship references from the key leaves that foreign key pointing at a column no key or unique constraint covers, and the generated DDL then fails when applied - keep such a column in the key, or cover it with set_unique_constraint. At least one column is required, so this tool cannot leave a table without a primary key. A single-column key needs this tool only to move the key to a different column - add_column is_primary_key=true already defines one.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table whose primary key is set.",
                        },
                        columns = new
                        {
                            type = "array",
                            description = "Names of the columns that make up the primary key, in key order. Every name must be an existing column of this table, and the same column cannot be listed twice.",
                            items = new { type = "string" },
                        },
                    },
                    required = new[] { "table_name", "columns" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.SetUniqueConstraint,
                Description =
                    "Defines or replaces (upsert) a UNIQUE constraint on a table. Matched by (table_name, set of columns): if a constraint over the same columns already exists it is redefined (its id is preserved, and the name and the column order are taken from this call, so omitting name removes the stored name and the result says so), otherwise a new one is added. Column order does not affect matching or the meaning of the constraint. Omit name to let the DDL generator synthesize one (UQ_{table}_{columns}). A single-column constraint makes that column unique; several columns make the combination unique. The primary key already enforces uniqueness of its own columns, so a constraint over exactly the primary key columns is normally unnecessary. Set is_logical=true for a logical unique constraint: the diagram and the generated C# code treat it as real, but the generated DDL and schema sync never create it in the database. When the call redefines an existing constraint, omitting is_logical keeps its current setting.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table the constraint belongs to.",
                        },
                        columns = new
                        {
                            type = "array",
                            description = "Names of the columns that make up the constraint, in declaration order. Every name must be an existing column of this table, and the same column cannot be listed twice.",
                            items = new { type = "string" },
                        },
                        name = new
                        {
                            type = "string",
                            description = "Constraint name (optional; omit to synthesize it from the table and column names at generation time). A name that another constraint in the diagram already uses is refused.",
                        },
                        is_logical = new
                        {
                            type = "boolean",
                            description = "Whether the constraint is logical (optional): kept in the diagram and the generated C# code, but never created in the database by the generated DDL or schema sync. A new constraint defaults to false; when an existing constraint over the same columns is redefined, omitting it keeps the current setting.",
                        },
                    },
                    required = new[] { "table_name", "columns" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.RemoveUniqueConstraint,
                Description =
                    "Removes a UNIQUE constraint from a table. The constraint is identified by its set of columns (order and letter case do not matter), the same way set_unique_constraint matches. Fails if the table has no constraint over exactly those columns.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table the constraint belongs to.",
                        },
                        columns = new
                        {
                            type = "array",
                            description = "Names of the columns that make up the constraint to remove.",
                            items = new { type = "string" },
                        },
                    },
                    required = new[] { "table_name", "columns" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.SetQuery,
                Description =
                    "Defines or replaces (upsert) a named query on a table. Queries become repository methods when C# code is generated. Matched by (table_name, query_name): if one already exists it is replaced (its id is preserved), otherwise it is added. When it replaces an existing query, an omitted implementation and the SQL of every dialect that sql does not give are kept; everything else you omit is removed, and the result names what was kept and what was removed. To change one part of a query, read it with list_queries and give all the other items back. Before saving, the definition is validated (structure, mini-DSL condition syntax and references, and raw-SQL static checks, including the SQL that was kept); on any error the diagram is left unchanged. Raw SQL that uses an undeclared @parameter is refused. A declared parameter that the condition or the SQL does not use, and SQL with more than one statement, are only warnings (the query is saved).",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table the query belongs to.",
                        },
                        query_name = new
                        {
                            type = "string",
                            description = "The meaningful part of the method name (e.g. GetByCustomer); an Async suffix is added at generation time.",
                        },
                        description = new
                        {
                            type = "string",
                            description = "Description of the query (emitted as the method's XML doc summary). Omitting it removes the description of an existing query.",
                        },
                        returns = new
                        {
                            type = "string",
                            @enum = new[] { "list", "single", "count", "scalar", "projection" },
                            description = "Return shape: list of entities, single entity, row count, a scalar value, or a projection DTO list.",
                        },
                        scalar_type = new
                        {
                            type = "string",
                            description = "Required when returns=scalar, and refused otherwise. Dialect-neutral type name (e.g. int32, string(50), decimal(18,2), datetime), not a DB type name such as int or nvarchar(50).",
                        },
                        implementation = new
                        {
                            type = "string",
                            @enum = new[] { "dsl", "sql", "manual" },
                            description = "Implementation kind (default dsl for a new query; omitted for an existing query, its current kind is kept): mini-DSL condition, raw per-dialect SQL, or manual (contract only; you write the body in a partial class). Changing an existing query from sql to another kind removes its SQL.",
                        },
                        condition = new
                        {
                            type = "string",
                            description = "Mini-DSL search condition (used only when implementation=dsl, otherwise not saved; omit for no filter). Supports comparisons, AND/OR/NOT, parentheses, IS [NOT] NULL, [NOT] LIKE, [NOT] IN @param, and CONTAINS/STARTSWITH/ENDSWITH; column names refer to the table's columns and @names refer to declared parameters.",
                        },
                        sql = new
                        {
                            type = "object",
                            description = $"Per-dialect raw SQL (used only when implementation=sql, otherwise not saved). Keys must be dialect names: {string.Join(", ", DialectNames.All)}. For an existing query, only the dialects given here change: a dialect that is not given keeps its saved SQL, and an empty string removes the SQL of that dialect. list_queries returns the saved SQL when you give it table_name and query_name.",
                            additionalProperties = new { type = "string" },
                        },
                        parameters = new
                        {
                            type = "array",
                            description = "Method parameters. Each has a name, exactly one of type (a dialect-neutral type name) or source_column (a column whose generated type is used: a column of this table, or of the table named by source_table), and optional is_list (IN parameter).",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    name = new { type = "string" },
                                    type = new
                                    {
                                        type = "string",
                                        description = "Dialect-neutral type name, as in scalar_type (e.g. int32, string(50)). Mutually exclusive with source_column.",
                                    },
                                    source_column = new
                                    {
                                        type = "string",
                                        description = "Column to derive the parameter type from (its value object when value objects are on). A column of this table, or of source_table when given. Mutually exclusive with type.",
                                    },
                                    source_table = new
                                    {
                                        type = "string",
                                        description = "Table of source_column, when the parameter takes its type from a column of another table (for example the primary key of the referenced table). Omit for a column of this table. Requires source_column.",
                                    },
                                    is_list = new
                                    {
                                        type = "boolean",
                                        description = "Whether the parameter is a list (for IN conditions).",
                                    },
                                    omit_when = new
                                    {
                                        type = "string",
                                        @enum = new[] { "null", "null_or_empty" },
                                        description = "Drop every condition term that uses this parameter when the argument is null (null) or null or an empty string (null_or_empty; not for lists). Omit to always use the parameter. Only for implementation=dsl. The parameter may be used in a term of the outermost AND, or in an OR group that is such a term when every alternative of the group uses exactly one parameter and that parameter has omit_when too (only the alternatives whose argument is missing are dropped). It cannot be used under NOT.",
                                    },
                                    allow_null = new
                                    {
                                        type = "boolean",
                                        description = "Whether the generated method accepts null for this parameter (its type becomes nullable and remote callers may omit it). The raw SQL (for example (@p IS NULL OR ...)) or the manual implementation decides what null means. Only for implementation=sql or manual, and not for lists.",
                                    },
                                },
                                required = new[] { "name" },
                            },
                        },
                        order_by = new
                        {
                            type = "array",
                            description = "Ordering (allowed only when implementation is dsl and returns is list, single, or projection, and refused otherwise; with single it selects the first row). For sql, write ORDER BY in the SQL. Each entry has a column (a column of this table) and optional descending.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    column = new { type = "string" },
                                    descending = new { type = "boolean" },
                                },
                                required = new[] { "column" },
                            },
                        },
                        paging = new
                        {
                            type = "boolean",
                            description = "Enable paging (adds take/skip parameters). Allowed only when returns is list or projection, and refused otherwise.",
                        },
                        result_type_name = new
                        {
                            type = "string",
                            description = "DTO type name for the projection (required when returns=projection, and refused otherwise).",
                        },
                        fields = new
                        {
                            type = "array",
                            description = "Projection output fields (required when returns=projection, and refused otherwise). Each has a name, exactly one of type or source_column, and optional is_nullable.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    name = new { type = "string" },
                                    type = new
                                    {
                                        type = "string",
                                        description = "Dialect-neutral type name, as in scalar_type (e.g. int32, string(50)). Mutually exclusive with source_column.",
                                    },
                                    source_column = new
                                    {
                                        type = "string",
                                        description = "Column of this table to project. Mutually exclusive with type.",
                                    },
                                    is_nullable = new
                                    {
                                        type = "boolean",
                                        description = "Override nullability of the generated DTO property (omit for automatic).",
                                    },
                                },
                                required = new[] { "name" },
                            },
                        },
                        includes = new
                        {
                            type = "array",
                            description = "Navigations to load together with the result rows (the generated method includes them; depth 1). Allowed only when returns is 'list' or 'single' and implementation is 'dsl'. Each entry names a table directly related to this table: a parent table (loads the parent reference) or a child table (loads the child collection, or the single child of a one-to-one). For a self-referencing relationship, name this table itself: it loads the children by default, and end='parent' loads the parent reference (add two entries to load both). Give constraint_name when two or more relationships connect the same two tables.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    table = new
                                    {
                                        type = "string",
                                        description = "Name of the related table (the parent or the child of this table).",
                                    },
                                    constraint_name = new
                                    {
                                        type = "string",
                                        description = "Foreign key constraint name of the relationship, as shown by get_diagram_summary (needed only to choose among several relationships between the same two tables).",
                                    },
                                    end = new
                                    {
                                        type = "string",
                                        @enum = new[] { "parent", "child" },
                                        description = "Which end the related table is on: parent (loads the parent reference) or child (loads the child collection or single child). Needed only to load the parent of a self-referencing relationship; omitted, a self-reference loads the children and any other relationship uses the end the table is on. An end that does not match the relationship is refused.",
                                    },
                                },
                                required = new[] { "table" },
                            },
                        },
                        include_graph = new
                        {
                            type = "boolean",
                            description = "Whether to also load the aggregate that graph save writes: every child collection it cascades to, recursively (default false). Combine with includes to add more navigations, such as a parent reference or a child that graph save does not write; naming a navigation the aggregate already loads merges into it. Allowed only when returns is 'list' or 'single' and implementation is 'dsl'.",
                        },
                    },
                    required = new[] { "table_name", "query_name", "returns" },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.ListQueries,
                Description =
                    "Lists the named queries in the diagram, grouped by table, with each query's return shape, implementation kind, condition, parameters, and other settings. The marks in parentheses and the include ends are spelled as in the arguments of set_query, so a query can be read here and written back. For a raw-SQL query the list shows only the dialects and the length of the SQL; give table_name and query_name to read the SQL of one query. The SQL is returned as a JSON string (decode it to get the exact text), and so are a description and a condition that contain a line break or start with a quotation mark.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table whose queries to list (optional; omit to list the queries of every table).",
                        },
                        query_name = new
                        {
                            type = "string",
                            description = "Name of one query of table_name (optional; requires table_name). Only that query is listed, together with the full SQL of each dialect.",
                        },
                    },
                },
            },
            new ToolDefinition
            {
                Name = ErDiagramToolNames.RemoveQuery,
                Description =
                    "Removes a single named query identified by table_name and query_name. Fails if no such query exists.",
                DeferLoading = false,
                InputSchema = new
                {
                    type = "object",
                    properties = new
                    {
                        table_name = new
                        {
                            type = "string",
                            description = "Name of the table the query belongs to.",
                        },
                        query_name = new
                        {
                            type = "string",
                            description = "Name of the query to remove.",
                        },
                    },
                    required = new[] { "table_name", "query_name" },
                },
            },
        ];
    }
}
