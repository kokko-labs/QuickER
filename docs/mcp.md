# MCP server (quicker mcp)

*English | [日本語](mcp.ja.md)*

`quicker mcp` starts a [Model Context Protocol](https://modelcontextprotocol.io) server over the stdio transport (stdin/stdout, JSON-RPC).
It exposes tools for editing ER diagrams and generating code, so an external AI agent (Claude Code, Codex, and so on) can build and evolve a QuickER diagram as part of its own workflow.
The agent launches `quicker mcp` as a child process and talks to it over stdin/stdout.

The server is **stateless**: it takes no options and keeps no in-memory diagram.
Nearly every tool takes the target diagram file as its `file` argument, and what a call does with that file depends on the kind of tool.

| Kind | Tools | `file` argument | What happens to the file |
|---|---|---|---|
| Editing | Every tool other than the three kinds below | Taken | A whole "load → modify → save" cycle in the single call (`create_diagram` is the exception: it writes a new file without reading an existing one) |
| Read-only | `get_diagram_summary` / `list_queries` | Taken | The tool loads it without saving it |
| Generation | `generate_csharp` / `generate_ddl` | Taken | The tool leaves the diagram untouched and writes its output to a separate destination |
| Information | `get_generation_config_schema` | Not taken | — |

Concurrent agents (or a single agent working on several diagrams) simply pass different `file` paths.
Two processes writing the same file are last-write-wins, and the earlier changes are lost without any report (see [Concurrent editing](#concurrent-editing)).

## Setup

### Claude Code

Add the server to your project's `.mcp.json`:

```json
{
  "mcpServers": {
    "quicker": {
      "command": "quicker",
      "args": ["mcp"]
    }
  }
}
```

Or register it from the command line:

```powershell
claude mcp add quicker -- quicker mcp
```

### Other stdio clients

Any MCP client that supports the stdio transport can use the server.
Configure it to launch the command `quicker` with the single argument `mcp` (Codex, for example, takes the same command/args pair in its own MCP-server configuration).
This requires the `quicker` command to be on `PATH`, so see [installing the CLI](cli.md).
To run from source instead, build the CLI once (`dotnet build QuickER.slnx`) and point the command at the built assembly (`command: "dotnet"`, `args: ["<repo>/src/QuickER.Cli/bin/Debug/net10.0/QuickER.Cli.dll", "mcp"]`).
Do not use `dotnet run` here: its build output goes to stdout, which is the JSON-RPC protocol channel.

## Tools

The server exposes 20 tools: 14 for ER diagram editing, 3 for named queries, and 3 for code generation.
**Every tool requires a `file` argument** (the path to the diagram JSON, that is the GUI save format `DiagramDocument`).
The one exception is `get_generation_config_schema`, the only information-only tool, which takes no arguments at all.
The tables below list the other arguments, with required ones marked ✅.

Arguments are checked against each tool's schema before the tool runs.
A required argument that is missing or `null`, and an argument of the wrong JSON type (a number where a string is expected, `"true"` where a boolean is expected, an array element that is not an object where objects are expected, and so on), refuse the call and change nothing; the message names the argument.
Arguments whose whole value is not a JSON object (an array, a string, a number, a boolean or `null`) are refused the same way, naming `(arguments)`.
An optional argument given as `null` counts as omitted.
The values of an enumeration such as `relationship_type` are not checked at this stage: each tool matches them ignoring case and lists the accepted values when one does not match.

### ER diagram editing

| Tool | Arguments | Description |
|---|---|---|
| `create_diagram` | `target_dbms` ✅ (`sqlserver` / `postgresql` / `mysql` / `oracle` / `sqlite`) | Create a new, empty diagram file for the given target DBMS. Fails if the file already exists (this tool only creates new diagrams), and also if the parent directory does not exist (directories are never created) |
| `get_diagram_summary` | — | Return a text listing of the tables, columns, unique constraints, and relationships in the diagram. [Details](#get_diagram_summary) |
| `add_entity` | `table_name` ✅, `description` | Add a new table (no columns are created). A name you cannot use is an error (see [Arguments that set a name](#arguments-that-set-a-name)) |
| `remove_entity` | `table_name` ✅ | Remove a table, along with its relationships and the named queries defined on it. The result names the removed queries. No tool brings them back, and adding a table with the same name again does not restore them (in the GUI, Undo restores the table and its queries together). Named queries on other tables whose parameters take their type from a column of the removed table are not changed: the response names each one, so fix it with `set_query` or remove it with `remove_query` |
| `add_column` | `table_name` ✅, `column_name` ✅, `data_type` ✅, `is_primary_key`, `is_nullable`, `description` | Add a column to a table. [Details](#add_column) |
| `remove_column` | `table_name` ✅, `column_name` ✅ | Remove a column from a table. A UNIQUE constraint that includes the column is removed together with it (a constraint is never silently narrowed to its remaining columns). A relationship that uses the column on either end loses all its column pairs, so it creates no foreign key until you give it column pairs again with `set_relationship_property`: the response names each such relationship by the name to pass as `constraint_name`. Named queries that refer to the column are not changed: the response names each one with what refers to the column, including named queries on other tables whose parameters take their type from the column (as `table.query`), so fix it with `set_query` or remove it with `remove_query` |
| `set_entity_property` | `table_name` ✅, `new_table_name`, `memo`, `description`, `exclude_from_sync` | Change a table's name, memo, description, or sync exclusion (specify at least one). A `new_table_name` you cannot use is an error (see [Arguments that set a name](#arguments-that-set-a-name)); changing only the letter case of the table's own name is allowed. A call that fails changes none of the given properties |
| `set_column_property` | `table_name` ✅, `column_name` ✅, `description`, `data_type`, `is_nullable` | Change a column's description, data type, or nullability (specify at least one). [Details](#set_column_property) |
| `add_relationship` | `source_table` ✅, `target_table` ✅, `relationship_type` ✅ (`OneToOne` / `OneToMany` / `ManyToMany`), `source_columns`, `target_columns`, `constraint_name`, `is_logical`, `exclude_from_graph_save`, `on_delete`, `on_update` | Add a foreign key between two tables. [Details](#add_relationship) |
| `remove_relationship` | `source_table` ✅, `target_table` ✅, `constraint_name` | Remove the relationship between two tables. [Details](#remove_relationship) |
| `set_relationship_property` | `source_table` ✅, `target_table` ✅, `constraint_name`, `relationship_type`, `source_columns`, `target_columns`, `on_delete`, `on_update`, `is_logical`, `exclude_from_graph_save`, `new_constraint_name` | Change an existing relationship. [Details](#set_relationship_property) |
| `set_primary_key` | `table_name` ✅, `columns` ✅ (an array of column names, in key order) | Set the primary key of a table. [Details](#set_primary_key) |
| `set_unique_constraint` | `table_name` ✅, `columns` ✅ (an array of column names, in declaration order), `name`, `is_logical` | Define or replace (upsert) a UNIQUE constraint on a table. [Details](#set_unique_constraint) |
| `remove_unique_constraint` | `table_name` ✅, `columns` ✅ | Remove a UNIQUE constraint, identified by its set of columns (order and letter case do not matter). Fails if the table has no constraint over exactly those columns |

#### Arguments that set a name

An argument that sets a name is checked by the same rules as the properties panel.
A name you cannot use is refused with the reason, and the diagram does not change (see [Names the diagram refuses](er-editor.md#names-the-diagram-refuses)).
The rules apply to these arguments:

- `table_name` of `add_entity`, and `new_table_name` of `set_entity_property`
- `column_name` of `add_column`
- `constraint_name` of `add_relationship`, and `new_constraint_name` of `set_relationship_property`
- `name` of `set_unique_constraint`

A call that gives the name the item already has is not refused, so you can still change the rest of a table or constraint that was imported with an unusable name.
When adding, removing or changing a relationship, or removing a foreign key column, makes generated C# names clash, the call goes through and a `Note:` in the response names the clash.

#### `get_diagram_summary`

The first line names the target DBMS (`Target DBMS: sqlserver`).
Each relationship line shows its column pairs and constraint name (`Customer → Order (OneToMany, FK: (CustomerId → CustomerId)) [FK_Order_Customer]`), so a composite foreign key is listed with every pair in declaration order.
A referential action other than `NO ACTION` adds `, on delete …` or `, on update …` after the column pairs (`Customer → Order (OneToMany, FK: (CustomerId → CustomerId), on delete CASCADE) [FK_Order_Customer]`).
A logical relationship adds `, logical` and a relationship excluded from graph save adds `, no-graph-save` inside the parentheses.
The name in the square brackets is what you pass as `constraint_name` to pick that relationship.
A foreign key with no stored name shows the name the generated DDL gives it, followed by `(default name)`.
A relationship that has no stored name and defines no foreign key (logical, many-to-many, or without column pairs) shows a name to select it with, as in `(unnamed; select it with "unnamed-7ac1b8d7")`.
That name belongs to the one relationship: it stays the same when other relationships are removed, and it is never written to the diagram or the DDL.
A unique constraint with no stored name also shows its synthesized name followed by `(default name)`.
A table excluded from sync adds ` (no-sync)` after its heading line (`[table name]`).
When a composite primary key's own column order differs from the table's column order, the entity block adds a `Primary key order: …` line (omitted when the two agree).

#### `add_column`

Give each table exactly one primary key column: the tool does not reject a second one, but the code generator does not support composite primary keys.
A column added with `is_primary_key=true` is always NOT NULL; the result says so when `is_nullable=true` was ignored.
To declare a composite key, or to change the key of an existing table, use `set_primary_key`.
An empty `data_type`, or a column name that matches another column of the same table ignoring case, is an error.

#### `set_column_property`

A primary key column stays NOT NULL whatever `is_nullable` says (the same normalization as `add_column` and `set_primary_key`); take the column out of the key first if it really has to be nullable.
When `is_nullable` = `true` is ignored this way, the call still succeeds and its result says so.
An empty `data_type` is an error, and a call that fails changes none of the given properties.

#### `add_relationship`

`source_columns` and `target_columns` are parallel arrays of column names: entry *i* of `source_columns` (the parent's referenced column) is referenced by entry *i* of `target_columns` (the child's foreign key column), the two must have the same length, and their order is the declaration order of the foreign key.
One entry each is the usual single-column foreign key; two or more entries define a composite one.
Giving only one of the two arrays, a length mismatch, an unknown column name, or the same column twice is an error.

When the parent columns you name are neither the parent's primary key (all of its columns, in any order) nor the columns of one of its unique constraints, the relationship is still added, and the result adds a note: most databases reject such a `FOREIGN KEY` when the DDL is applied (MySQL accepts it on indexed columns).
A logical unique constraint of the parent does not count here, because the database never has it.

**When both arrays are omitted**, every primary key column of the parent is paired with a child column inferred from the column names (same defaulting as the GUI's relationship-creation flow, including a child primary key column named after the parent, as in an identifying relationship); a parent column whose counterpart cannot be inferred is simply left out, and you can then give the column pairs with `set_relationship_property`.
The call still succeeds then, and its result adds a note saying how many of the parent's key columns were paired (or that the parent has no primary key): the generated DDL has no `FOREIGN KEY` for a relationship without column pairs, and an incomplete one when only some key columns are paired.

A many-to-many relationship never carries column pairs (it stands for a design that goes through a junction table), so giving `source_columns` or `target_columns` with `ManyToMany` is an error.
A second relationship between the same parent and child over the same column pairs (in any order) is an error, because it would be the same foreign key again.
`relationship_type` is matched ignoring case, and any other value is an error.

The relationship gets a constraint name that no other constraint in the diagram uses: `FK_{child}_{parent}` by default, with the child's foreign key column names appended (and then a number) when that name is taken, so a second foreign key between the same two tables, such as a billing and a shipping customer, gets a distinct name.
To choose the name yourself, give `constraint_name`; a name already used by a foreign key, primary key or unique constraint, ignoring case, is an error.
The result reports the name, which `remove_relationship` accepts.
A selection name shown by the summary (`unnamed-…`) is an error as a new constraint name.

Give `is_logical` = `true` to add a logical relationship: the diagram and the generated C# code treat it as a foreign key, but the generated DDL and schema sync never create it in the database (see [Logical constraints](database.md#logical-constraints)).
A logical relationship without `constraint_name` stays unnamed (the result shows the name to select it with), and its result adds no note about the parent's key.
Names of logical constraints still count as taken, so another constraint cannot reuse them.

Give `exclude_from_graph_save` = `true` to leave the child table out of graph saves: the generated C# code still loads the children with `Include`, but graph save, `IncludeGraph()` and cascade delete neither write nor delete them (see [Children the graph save does not follow](code-generation-saving.md#children-the-graph-save-does-not-follow)).
A `ManyToMany` relationship generates no navigation, so `exclude_from_graph_save` = `true` is an error for it.

`on_delete` and `on_update` set the referential actions (`NO ACTION`, `CASCADE`, `SET NULL` or `SET DEFAULT`, matched ignoring case, spaces, `_` and `-`); an omitted one is `NO ACTION`.
A `ManyToMany` relationship has no foreign key for them to act on, so any other value is an error for it.
The generated DDL writes an action only where the dialect supports it, as for a relationship made in the GUI (see [Referential actions](database.md#referential-actions)).

To change a relationship later, use `set_relationship_property` instead of removing and adding it again: removing it makes the named queries that include it unusable.

#### `remove_relationship`

Only one relationship is removed per call.
When several relationships run in the same direction between the same pair of tables, pass `constraint_name` to pick one; without it the call fails and lists the candidate constraint names instead of silently removing the first match (`get_diagram_summary` shows the names too).

A relationship with no stored name (from an import, an older file or a hand edit) is picked by the name the generated DDL gives its foreign key, which `get_diagram_summary` and the candidate list show followed by `(default name)`.
A relationship that has no stored name and defines no foreign key is picked by the selection name (`unnamed-…`) shown in the same places.

The result shows the name and the column pairs of the removed relationship, and the current names of the relationships that remain in the same direction.
Default names depend on the order of the relationships, so removing one can hand its name over to another.
When that happens, the result of any tool adds a note saying which relationship the name now selects.
To remove more, use the names in the result, not the ones you read earlier: sending the same call again can remove another relationship.

A child column that no longer belongs to any relationship loses its foreign key marker, as in the GUI; the same happens when `remove_entity` or `remove_column` takes a relationship away.
A marker on a column that belongs to no relationship, such as one set by a DB import, is kept.

#### `set_relationship_property`

Changes only the properties you give, and keeps the others; a call that gives none of them is an error.
The relationship is picked as in `remove_relationship`: by `source_table` and `target_table`, and by `constraint_name` (the name `get_diagram_summary` shows) when several run in the same direction between the same tables.
The result shows the name and the column pairs after the change.

- `relationship_type`: changing it to `ManyToMany` also clears the column pairs and sets both referential actions to `NO ACTION`, as in the GUI (the result names what was cleared).
  Changing it to `OneToOne` or `OneToMany` without column pairs adds a note that the generated DDL has no foreign key for it.
- `source_columns` and `target_columns`: the new column pairs, given as in `add_relationship` (both arrays are needed).
  The new child columns get the foreign key marker, and a column that is no longer a child column of any relationship loses it.
- `on_delete` and `on_update`: as in `add_relationship`.
- `is_logical` and `exclude_from_graph_save`: as in `add_relationship`.
- `new_constraint_name`: the new name.
  An empty or blank value removes the stored name, so the generated DDL gives the default name.

The checks are those of `add_relationship`: `exclude_from_graph_save` = `true`, a referential action other than `NO ACTION`, and column pairs are errors for a `ManyToMany` relationship, a change that makes the relationship the same foreign key as another one between the same tables is an error, and so is a new name already used by another constraint.
A call that fails changes nothing.
In the GUI, one call is one step that a single Undo reverts.

#### `set_primary_key`

Matched by `table_name` alone, because a table has at most one primary key, so the call always replaces the current one: the listed columns become the key in the order given, and every other column of the table stops being part of it.
Column order matters (unlike `set_unique_constraint`): it is the order of the generated `PRIMARY KEY` constraint, and `get_diagram_summary` reports it whenever it differs from the table's column order.
The listed columns are made NOT NULL; a column dropped from the key keeps the nullability it had.
Nothing is checked against relationships: dropping a column that a relationship references leaves that foreign key pointing at a column no key or unique constraint covers, and the generated DDL then fails when applied, so keep such a column in the key or cover it with `set_unique_constraint`.
At least one column is required, so the tool cannot drop a table's primary key altogether.

#### `set_unique_constraint`

A `name` already used by a foreign key, primary key or unique constraint of the diagram, ignoring case, is an error (a constraint keeps its own name when you redefine it).
Matched by (`table_name`, set of columns): if a constraint over the same columns exists it is redefined (its id is preserved; the name and column order come from this call), otherwise a new one is added.
Omitting `name` when you redefine a constraint removes its stored name, and the result shows the name it removed.
Column order and letter case affect neither the matching nor the meaning of the constraint.
Omit `name` and the DDL generator synthesizes `UQ_{table}_{columns}`, adding a number (`_2` or the next free one) when another constraint in the diagram already has that name.
The primary key already enforces uniqueness of its own columns, so a constraint over exactly those columns is normally unnecessary.

Give `is_logical` = `true` for a logical unique constraint: the diagram and the generated C# code treat it as unique, but the generated DDL and schema sync never create it in the database.
A new constraint is logical only when `is_logical` is `true`.
When the call redefines a constraint, omitting `is_logical` keeps the constraint's current setting, and giving the setting it already has changes nothing.

### Named queries

Named queries are stored on the diagram and become Repository methods when C# code is generated (see [using the generated code](code-generation.md)).
Entities and columns are referenced by name and resolved when the tool runs.

| Tool | Arguments | Description |
|---|---|---|
| `set_query` | `table_name` ✅, `query_name` ✅, `returns` ✅ (`list` / `single` / `count` / `scalar` / `projection`), `description`, `scalar_type`, `implementation` (`dsl` / `sql` / `manual`, default `dsl` for a new query), `condition`, `sql`, `parameters`, `order_by`, `paging`, `result_type_name`, `fields`, `includes`, `include_graph` | Define or replace (upsert) a query on a table. Matched by (`table_name`, `query_name`): if a query already exists it is replaced (its id is preserved); otherwise a new one is added. Of the items you omit when replacing, only `implementation` and `sql` are kept and the rest are removed (the result names the SQL it kept and the items it removed). The definition is validated before saving; on any error the file is left unchanged |
| `list_queries` | `table_name`, `query_name` | List the queries in the diagram, grouped by table, with each query's return shape, implementation, condition, parameters, the navigations it loads, and so on. With `table_name`, only the queries of that table are listed; with `query_name` as well, only that query, together with its SQL. `query_name` without `table_name` fails |
| `remove_query` | `table_name` ✅, `query_name` ✅ | Remove a single query. Fails if no such query exists. A query whose table is no longer in the diagram (`list_queries` shows it under `(unknown table)`) is removed by its `query_name` when `table_name` names no table; every such query with that name is removed |

To change one part of a query, read it with `list_queries` and give `set_query` the items you want to keep as well.
The marks and the ends in the list are spelled as in the arguments of `set_query`, so you can write back what you read.
For a raw SQL query, the list shows only the dialects and the length of the SQL.
Give `table_name` and `query_name` to get the SQL itself, as a JSON string (`sql sqlite: "SELECT ..."`).
A description or a condition is also shown as a JSON string when it contains a line break or starts with `"`.

`set_query`'s nested arguments:

- `scalar_type`: required when `returns` = `scalar`; a dialect-neutral type name, for example `decimal(12,2)` (see [Type names](code-generation-queries.md#type-names)).
  Give string and binary types a length (for example `string(50)`).
  A fixed-length type (`fixedstring`, `ansifixedstring`, `fixedbinary`) without one cannot be used on SQL Server, MySQL and Oracle.
  A variable-length type (`string`, `ansistring`, `binary`) without one is treated as unbounded.
- `condition`: a mini-DSL search condition (comparisons, `AND`/`OR`/`NOT`, parentheses, `IS [NOT] NULL`, `[NOT] LIKE`, `[NOT] IN`, `CONTAINS`/`STARTSWITH`/`ENDSWITH`), used when `implementation` = `dsl` (omit for no filter).
  Column names refer to the table's columns; `@name` refers to a declared parameter.
- `sql`: an object mapping a dialect name (`sqlserver` / `postgresql` / `mysql` / `oracle` / `sqlite`) to a raw SQL string, used when `implementation` = `sql`.
  For an existing query, only the dialects you give change: the SQL of the other dialects is kept, and an empty string removes the SQL of that dialect.
  The SQL that is kept is validated against the new definition too, so the call is refused if that SQL uses a parameter you no longer declare.
  The code generator implements raw SQL only for `sqlserver` and `sqlite`: SQL for `postgresql`, `mysql` or `oracle` is saved, and a warning says that for that dialect the method is generated as a contract to write by hand.
  With `returns` = `single`, the generated method reads every row the SQL returns and keeps the first, so limit the SQL yourself (`TOP 1` / `LIMIT 1`).
- `parameters`: an array of `{ name` ✅ `, type, source_column, source_table, is_list, omit_when, allow_null }`.
  Give exactly one of `type` (a dialect-neutral type name, as in `scalar_type`) or `source_column` (a column whose generated type is used).
  `source_column` names a column of this table, or of the table named by `source_table` when the parameter takes its type from a column of another table, such as the primary key of the table this one references.
  `source_table` requires `source_column`, and `list_queries` shows such a parameter as `column Customer.Id`; see [Limits of the simple DSL and named queries](code-generation-queries.md#limits-of-the-simple-dsl-and-named-queries).
  `omit_when` drops the condition terms that use the parameter when the argument is `null` (`null`), or `null` or an empty string (`null_or_empty`, only for a string that is not a list); see [Optional parameters](code-generation-queries.md#optional-parameters).
  Leave it out to always use the parameter.
  It is allowed only with `implementation` = `dsl`, and only in terms of the outermost `AND` or in alternatives of an `OR` group that is such a term.
  `list_queries` adds the same value to such a parameter, as in `(omit_when: null)`.
  `allow_null` is a Boolean; when true, the argument of the generated method takes a type that accepts `null`; see [Parameters that accept null (raw SQL and manual)](code-generation-queries.md#parameters-that-accept-null-raw-sql-and-manual).
  The raw SQL or the manual implementation decides what `null` means.
  It is allowed only with `implementation` = `sql` or `manual`, and only on a parameter that is not a list.
  `list_queries` adds `(allow_null)` to such a parameter.
- `order_by`: an array of `{ column` ✅ `, descending }` (valid only when `returns` is `list`, `single`, or `projection`; with `single` it selects the first row).
  It is allowed only with `implementation` = `dsl` (the GUI's query definition dialog does not show the ordering field for `sql` or `manual`).
- `paging`: a boolean; when true, `take`/`skip` parameters are added (applies to `list` and `projection`).
- `result_type_name` / `fields`: required when `returns` = `projection`.
  They are allowed only with `returns` = `projection`, and `scalar_type` only with `returns` = `scalar`.
  `fields` is an array of `{ name` ✅ `, type, source_column, is_nullable }` (again, exactly one of `type` or `source_column`).
  A field projects a column of this table, so it does not accept `source_table`.
- `includes`: an array of `{ table` ✅ `, constraint_name, end }` naming navigations to load together with the result rows, at depth 1 (see [Navigations loaded with a named query](code-generation-queries.md#navigations-loaded-with-a-named-query)).
  It is allowed only with `returns` = `list` or `single` and `implementation` = `dsl`.
  `table` names a table directly related to this one: a parent table loads the parent reference, and a child table loads the child collection (or the single child of a one-to-one relationship).
  For a self-referencing relationship, name this table itself: it loads the children, and `end` = `parent` loads the parent reference instead (give two entries to load both).
  `end` is `parent` or `child`, the side the named table is on, and can be left out for every other relationship.
  Give `constraint_name` when two or more relationships connect the same two tables.
  When a tool call that changes the diagram makes a usable include unusable (removing the relationship or table it follows, removing a column of its column pair, giving the table it reaches a primary key that is not a single column, and so on), the include is not changed and the end of the response names the query, the include and the reason (fix it with `set_query`).
- `include_graph`: a boolean; when true, the generated method also loads the aggregate that graph save writes, down to the grandchildren, and `includes` adds to it (see [Navigations loaded with a named query](code-generation-queries.md#navigations-loaded-with-a-named-query)).
  It is allowed only with `returns` = `list` or `single` and `implementation` = `dsl`.
  `list_queries` shows `include graph: yes` for such a query.

Validation is strict about anything that would fail at runtime and lenient about hygiene warnings.

| Input | Result |
|---|---|
| A mini-DSL syntax error, an unknown column or undeclared `@parameter`, an undeclared parameter in raw SQL, or a structural mismatch (missing `scalar_type`/`fields`, both or neither of a parameter's `type`/`source_column`, or misused `order_by`) | Refuses the save |
| `order_by` with `implementation` = `sql` or `manual`, `scalar_type` with a `returns` other than `scalar`, or `fields` or `result_type_name` with a `returns` other than `projection` | Refuses the save |
| An `omit_when` other than `null` or `null_or_empty`, a parameter with `omit_when` used under `NOT` or in an `OR` group that breaks the rule for alternatives, `omit_when` in a query that is not `dsl`, or `null_or_empty` on a list parameter | Refuses the save |
| `allow_null` in a `dsl` query, or `allow_null` on a list parameter | Refuses the save |
| An `includes` entry without a table, with a table that does not exist or is not related to this table, with an `end` other than `parent` and `child` or one the relationship does not have for that table, that matches two or more relationships without `constraint_name`, or that repeats another entry, and `includes` or `include_graph` with another `returns` or `implementation` | Refuses the save |
| A problem in `sql` itself: an unknown dialect, a value that is not a string, or the same dialect given twice with keys that differ only in letter case | Refused with `implementation` = `sql`. With another implementation the SQL is not used, so the same problems are only warnings |
| An unused parameter or a multi-statement SQL | Reported as a warning, and the save proceeds. With `implementation` = `dsl` and no `condition`, every declared parameter is reported as unused |
| A type that the diagram's target DBMS cannot use, in a parameter, a projection field or `scalar_type` | Reported as a warning that names the place, the reason and, when it is clear, the type to use, and the save proceeds. Code generation stops with an error until the type is fixed |
| `null_or_empty` on a parameter whose type is not a string | Reported as a warning that names the parameter and its C# type, and the save proceeds. Code generation skips only that query until it is fixed |
| An input that the chosen `implementation` does not use: `sql` with `dsl` or `manual`, and `condition` with `sql` or `manual` | Reported as a warning, and not saved (for the SQL, as in the GUI's query definition dialog) |
| `implementation` = `sql` with no SQL for any dialect | A warning says that the generated method is left to be written by hand in every dialect |
| A `sql` value that is empty or only spaces | Counts as no SQL for that dialect and is not saved |

A definition that code generation always rejects is refused with the generator's own message, by the same checks the generator runs.
These definitions are:

- A query name that does not make a method name
- A query name whose method name (the name in PascalCase with `Async`) is a standard repository member such as `GetByIdAsync` or matches another query on the same table
- A parameter, field or result type name that is not a C# identifier
- A result type name that C# does not accept as a type name (`closed`, `extension`, `file`, `record`, `required` or `scoped`)
- A parameter named `await`
- A parameter whose name with the first letter capitalized is a member name the remote request record cannot have (`ToString`, `Equals`, `GetHashCode`, `GetType`, `MemberwiseClone`, `ReferenceEquals`, `EqualityContract`, `PrintMembers` or `Deconstruct`; this applies even without remote services)
- A parameter named like the field that holds a `dsl` projection's selector (`_` plus the method name starting in lower case plus `Selector`, such as `_findRowsAsyncSelector`)
- A parameter named `cancellationToken`, or `take`/`skip` with paging
- The same parameter or field name twice
- A result type name already used by another query
- A result type name that is a word the generated namespaces use (`EntityFrameworkCore`, `InMemory`, `Repositories`, `SqlServer`, `Sqlite` or `Sync`)
- A result type name that collides with a type of the generated code (a generated class or interface such as `OrderEntity` or `IOrderRepository`, a runtime type, or a library type the generated code uses by its simple name, such as `Task`)
- `scalar` with `dsl`
- `paging` outside `list` and `projection`
- With `dsl`, a projection field without a `source_column`

The GUI's query definition dialog runs the same checks before it lets you confirm.
The dialog does not show or save a field that cannot be used (ordering outside `dsl`, paging outside `list` and `projection`, and so on), so those combinations do not arise there; see [Fields shown in the query definition dialog](code-generation-queries.md#fields-shown-in-the-query-definition-dialog).

The type consistency of a DSL condition against the columns (`name > 'M'`, a `CONTAINS` on a numeric column, and the like) is not checked here.
It depends on the generation settings as well (whether a column becomes a value object, for example), and `set_query` sees only the diagram.
Such a condition therefore saves here and is caught at generation time, where the query is skipped with a warning that names it (the other queries and the rest of the generation are unaffected).

### Code generation

| Tool | Arguments | Description |
|---|---|---|
| `generate_csharp` | `out_dir` ✅, `config`, `provider`, `force` | Generate C# code (Entity / EditModel / Mapper / Repository, etc.) into an output directory, using the same pipeline as `quicker generate`. `config` is the **path** to an existing generation settings JSON file, not its contents (same semantics as `quicker generate --config`; a path that does not exist fails; see [CLI reference](cli.md#settings-file-quickerjson)). Call `get_generation_config_schema` for the full list of `config` keys. If a `.g.cs` about to be replaced has been edited by hand since it was generated, the call writes nothing and fails with the list of edited files; pass `force: true` to overwrite them (see [The generated file header](code-generation.md#the-generated-file-header)) |
| `generate_ddl` | `out_file` ✅, `provider` | Generate a DDL (CREATE TABLE / foreign key) SQL script and write it to a `.sql` file |
| `get_generation_config_schema` | *(none)* | Return a machine-readable JSON catalog of every key valid in the settings JSON (`quicker.json`) that `generate_csharp`'s `config` accepts: each key's name, type, default, category, allowed values, and description, plus cross-key rules and an example. Lets an agent write a config without external docs. This is the only tool that takes no `file` argument |

For the two file-based generation tools (`generate_csharp` / `generate_ddl`), `provider` is optional: when omitted it defaults to the diagram's target DBMS (or `sqlserver` if the diagram has none).
Its accepted values are the same five dialects as `create_diagram`'s `target_dbms`.
When `generate_ddl` is given a `provider` that differs from the diagram's target DBMS, it converts the column types in a copy of the diagram the same way as switching the target DBMS in the GUI, and writes the DDL of the copy; the diagram file is not changed.
Its result then begins with a warning that names the columns that could not be converted, the columns converted to a 38-digit decimal, the row version columns written as nullable plain columns, the columns whose numbering marks were removed, and the columns written as `serial`, which lose their automatic numbering (see [Dialect switching](database.md#dialect-switching)).
The DDL is the same bytes the GUI and the CLI's `quicker ddl` write for that dialect, and a diagram whose target DBMS QuickER does not support is refused because its types cannot be converted.
`generate_csharp` accepts a `provider` that differs from the diagram's target DBMS, but the result begins with a warning: column types are not converted and are read as written under that dialect's rules (to change the dialect, switch the target DBMS in the GUI, which converts the types first).
When that dialect cannot have columns the database numbers (`mysql` / `sqlite`), the same warning also names the marked columns (see [columns the database numbers](code-generation-columns.md#columns-the-database-numbers)).
The results of both tools are in English whatever the OS language, like every other tool on this server.

The two tools treat their destinations differently on purpose.

| Item | `generate_ddl` | `generate_csharp` |
|---|---|---|
| Destination | `out_file` (must end in `.sql`) | `out_dir` |
| Missing directory | Fails (the tool does not create directories; the parent directory of `out_file` must already exist) | Created |
| Writing | Atomic | Not atomic |

## Typical flow

A diagram is built up one file-level call at a time.
For example, to design a customer / order schema for SQLite and generate its DDL and C# code:

1. `create_diagram`: `file` = `shop.json`, `target_dbms` = `sqlite`
2. `add_entity`: `table_name` = `Customer`; then `add_column` for `CustomerId` (`data_type` = `integer`, `is_primary_key` = true) and the remaining columns
3. `add_entity`: `table_name` = `Order`; then `add_column` for `OrderId` (PK), `CustomerId`, and so on
4. `add_relationship`: `source_table` = `Customer`, `target_table` = `Order`, `relationship_type` = `OneToMany`, `source_columns` = `["CustomerId"]`, `target_columns` = `["CustomerId"]`
5. `generate_ddl`: `out_file` = `shop.sql`, and/or `generate_csharp` with `out_dir` = `./Generated`

Call `get_diagram_summary` at any point to read back the current tables and relationships.
Before writing a `config` for `generate_csharp`, call `get_generation_config_schema` to discover the available keys and their defaults.

## Concurrent editing

Each call reads the file, changes what it was asked to change, and writes the whole document back.

```mermaid
sequenceDiagram
    participant A as Agent
    participant S as quicker mcp
    participant F as Diagram file
    participant G as GUI
    A->>S: Tool call (file)
    S->>F: Load
    S->>S: Modify
    S->>F: Write the whole document back
    F-->>G: Detect the change
    G->>F: Reload (no confirmation without unsaved changes)
```

Within one server, calls that arrive at the same time are handled one at a time, so tool calls an agent sends in parallel never lose each other's changes.
Statelessness has a price between processes, though: **two processes writing the same file are last-write-wins.**
No lock or version check spans processes, so a call that loaded the file before another process saved it overwrites that save entirely: the other side's changes are gone, and nothing reports it.
Only `create_diagram` refuses to overwrite, and only because the file must not already exist; it creates the file without replacing one, so it fails even when another process creates the same file at the same moment.
An editing call that changes nothing (for example, setting a value the diagram already has) does not write the file at all.
A read that collides with another process saving the same file is retried briefly before it fails.
This applies to two servers on the same file and to the server and the GUI, which reloads a file changed underneath it, silently when it has no unsaved changes of its own.
A diagram open in the GUI and edited over MCP at the same time can therefore lose whichever side saved first.
Have one writing process at a time on a given diagram.

## Notes

- **The GUI follows external changes.**
  When the server writes a diagram that is open in the GUI, the GUI detects the change and follows it.
  If the GUI has no unsaved edits and the new content is readable, it reloads the file automatically (zoom and scroll position are preserved) and shows a brief status note.
  Content it cannot load (malformed JSON, something that is not a `DiagramDocument`, or a newer format version) is not loaded: the GUI keeps what it has and reports the problem.
  The confirmation dialog appears only when the GUI itself has unsaved changes and something else writes the file; in that case the GUI asks whether to reload (discarding your unsaved edits) or keep editing.
  Further writes while that dialog is open do not stack another confirmation: after it closes, the GUI checks the file once more.
  If the folder holding the diagram becomes briefly unreachable (a dropped network share or USB drive), the GUI keeps retrying the watch and, once the folder is back, picks up any change made in the meantime (the status bar says once that watching stopped and once that it resumed).
  A mouse gesture in progress (moving or resizing a table, or a rubber-band selection) is cancelled back to where it started on either path.
  Dialogs that are already open (database sync and so on) are **not** closed, however: they still show the diagram as it was when they opened, so confirming one after a reload can act on stale content.
  The confirmations of a target DBMS switch and of an import (a file, a database, or C# code), and the query definitions dialog, are the exception: if the diagram changed while one was open, confirming it does nothing, and QuickER says so (the switch in the status bar, the others in a dialog).
  Confirming the query definitions dialog without changing any query does nothing, and says nothing.
  Run it again.
  Keeping diagram files under git is still recommended so changes stay reviewable.
- **DiagramDocument validation.**
  The editing tools refuse a file that does not exist, JSON that is not a `DiagramDocument` (an object with `Version` and `Schema`), and documents saved in a newer format version than this tool supports (to avoid discarding unknown data).
  A file that declares a newer version and contains data this version cannot read (a new kind of value, for example) is reported as saved by a newer version of QuickER, not as broken JSON, and a `Version` below 1 is reported with its value.
  It also refuses two kinds of damage that only a hand-edited diagram can carry: the same identifier (`Id`) used by more than one table, column or relationship, and an explicit `null` where a required string belongs (a table name, a column name, a column type, a query name).
  Both are refused by name and location; neither is repaired, because guessing a value would change what the diagram means.
  A `null` in an optional string such as a description or a memo is read as empty text.
  `get_diagram_summary` still reads a newer-format document, with a warning.
- **Names cannot contain line breaks or control characters.**
  A table name, column name, unique constraint name, relationship constraint name, query name or data type that contains a line break or a control character (U+0000 to U+001F, U+007F, U+0085, U+2028, U+2029) is refused before anything changes, and the error names the argument and the characters.
  The DDL and sync script generators and the C# code generator refuse the same characters, so the tools no longer accept a name that generation refuses later.
  Descriptions, memos, query conditions and SQL may contain line breaks.
- **The working folder's settings are not read.**
  `quicker mcp` does not load `appsettings.json` from the folder it is started in (the agent's project, usually) and does not watch it, so a broken or unrelated settings file there does not stop the server.
- **Design defaults via server instructions.**
  On initialization the server sends MCP instructions carrying default design guidelines: PascalCase singular table names unless the user asks for a different convention (matching the existing diagram's style when there is one), exactly one primary-key column per table (the diagram and the generated DDL do support a composite key, and only the C# code generator does not; `set_primary_key` is how to declare one and its column order when the user asks for it), the foreign-key workflow, and the note that unique constraints are for columns other than the primary key.
  Clients that support instructions, such as Claude Code, surface these to the agent automatically.
  They are guidance, not enforcement: the tools still accept diagrams that follow other conventions.
- **Layout is not written by the server.**
  A newly created file contains schema only (no coordinates), so opening it in the GUI auto-arranges all tables.
  Tables added to an existing file are placed in free space the next time it is opened in the GUI.
  Columns added to an existing table simply appear inside that table's card, and the table itself is not moved.

## Related

- [CLI reference (generate / scaffold / reverse, quicker.json)](cli.md): the `quicker generate` pipeline that the code generation tools reuse
- [Configuring AI chat](ai-chat.md): the in-app AI chat, which edits the currently open diagram inside the GUI (in contrast to this external MCP server, which agents drive over stdio)

## License note

The external MCP server ships as part of the CLI (`QuickER.Cli`), and its file-based tool-execution host (`QuickER.Mcp.Tools`) is likewise covered by [PolyForm Noncommercial 1.0.0](../LICENSE-NC.md) **plus additional grants**; thanks to those grants, **the current releases are free for everyone, including commercial use**.
The `QuickER.Mcp` project, which contains the tool-definition catalog and the stdio host, is MIT-licensed.
Eight projects in total are NC-covered; for the full mapping and the licensing and distribution policy, see the [licensing guide](../LICENSING.md).

**Code that these tools generate is your work product**, granted to you perpetually and irrevocably for any purpose, with no attribution required.
