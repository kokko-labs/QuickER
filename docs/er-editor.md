# ER diagram editing

*English | [日本語](er-editor.ja.md)*

QuickER's main window has three panes.
On the left is the "Toolbox" (creating and listing tables and relationships), in the middle the canvas, and on the right the "Properties" panel (editing the selected element); drag the boundary on either side of the canvas to resize the panels.
In QuickER, a "table" on the diagram is what ER modeling calls an entity.
Editing an element opens no dialog: you select it and edit it in the properties panel.
Both side panels collapse from the toolbar (F9 / F10), so you can hide them and keep only the canvas when you want a wide view of the diagram.

## Tables

### Creating and deleting

"Add Table" in the toolbox adds a new table to the canvas (created as `NewTable` with a PK column `ID`, and selected).
Delete with the "Delete Table" button or the Delete key.
With multiple tables selected, this becomes a bulk delete, and the connected relationships go with them.
The named queries defined on a deleted table are deleted with it, and undoing the delete brings them back.

Tables move by dragging.
Copy and paste with Ctrl+C / Ctrl+V, and duplicate with Ctrl+D (or "Duplicate" on the toolbar).
The copy is named `{original}_Copy` (numbered from `_Copy2` when that is taken), and the end of a long original name is cut to fit.

### Editing properties

Select a table and the properties panel lets you edit the following.

| Item | Contents |
|---|---|
| Table Name | The physical name of the table. Surrounding spaces are removed, and a name that matches another table's name ignoring letter case is rejected (see "Names" below) |
| Description | The table description. It syncs with the database's description on every DBMS except SQLite (on SQL Server, the MS_Description extended property; see [Description sync](database.md#description-sync)) |
| Title Background | The card's title color (Blue / Green / Yellow / Purple / Pink / Gray) |
| Columns | The column list (next section) |
| Notes | A free-form field that goes neither to the database nor to the generated code. It is written out to the Excel and HTML definition documents, and re-importing an Excel definition document restores it |
| Exclude from sync | Marks the table as one the two-way sync of the generated code leaves out. It has no effect on DDL generation or schema sync (the database gets the table the same as one without the mark). It is written to the "Sync" column of the table list in the Excel and HTML definition documents, and re-importing an Excel definition document restores it. The generated sync code leaves the table out and drops the triggers an earlier generation put on it (see [Excluding tables from sync](code-generation-sync.md#excluding-tables-from-sync)). One Undo reverts the change |

### Editing columns

Columns are edited inline in the "Columns" grid of the properties panel.

- **Add / delete**: add a column with the "+" at the top right of the grid (created with the current target DB's default type); delete with the "−" or the delete button at the end of a row
- **Editable items**: the PK / FK / NULL checkboxes, the column name, the type (choose from the target DB's type list, or type freely), and the description
- **Reordering**: drag rows to change the order
- **Copy / paste**: Ctrl+C / Ctrl+V work per column on the grid

Deleting a column does not change the named queries that refer to it, and the status bar names those queries.
The queries keep their references to the column (parameters, sort order, projection fields, and the column name in a simple DSL condition), so undoing the delete brings the references back.
Until you fix them, the query definition dialog names the broken reference and does not accept OK.
Code generation warns and skips a query that refers to a deleted column, whether through a parameter, the sort order, a projection field, or the simple DSL condition, and generates everything else.

When an edit to the diagram makes an include of a named query (a navigation loaded together with it) unusable, the include is not changed, and the status bar names the query and the table it reaches.
An include becomes unusable when you delete the relationship or table it follows or a column of its column pair, change the relationship type to many-to-many, or give the table it reaches a primary key that is not a single column.
Undoing the edit makes the include usable again, and nothing is reported then.
Replacing the whole diagram by opening, reloading or importing a file reports nothing either.
Code generation warns and removes only the unusable include, and still generates the query.

### Primary key order

Express a composite primary key by checking PK on several columns.
Which columns make up the key is always the PK checkbox's business; the key's own column order is edited separately, in a "Primary key order" card that the properties panel places between the column grid and the unique constraints.
The card appears only while the selected table has two or more primary key columns, and holds one row per column in key order, with ↑ / ↓ to move a row (the buttons are disabled at the ends).
That order is the order of the generated `PRIMARY KEY` constraint and of the index behind it.
One move is one undo step.

Until the order has been stated explicitly it follows the column order in the grid, so in a diagram built in the editor you drag rows and the key follows.
Stating it once pins it, whether by moving a row in the card, by the `set_primary_key` AI tool, or by importing the table from a database.
From then on, reordering columns in the grid no longer changes the key's order, and a column whose PK checkbox you tick afterwards joins the key at the end (a column that was part of the pinned order before returns to its old place instead).

### Unique constraints

Below the column grid, the properties panel has a "Unique Constraints" card per table.
The card body is collapsible: it opens automatically when the selected table has constraints (or when you add one) and stays collapsed otherwise, with a toggle in the header.
Add a constraint with the "+" button, then build it up one column row at a time.
The "+" under the constraint appends an empty row, and picking a column from its drop-down commits it (one column makes that column unique, several make the combination unique, and the row order is the declaration order).
A drop-down offers only the columns that the other rows of the same constraint do not already use, so you cannot pick the same column twice.
"×" takes a row back out.

Leave the name empty and `UQ_{table}_{columns}` is synthesized at DDL generation time (while the box is empty it shows that synthesized name as its placeholder).
When another constraint in the diagram already has that name, a number is added (`_2`, then the next free one).
Dots and spaces in the names become `_`, and leading or trailing spaces are dropped.
A name imported from a database is kept as it is.
Deleting a column deletes the constraints that include it, together with the column, so a constraint is never silently narrowed to its remaining columns.
Every operation is undoable.

The "Logical only (not created in the database)" checkbox on a constraint makes it a logical unique constraint: it stays in the diagram and in the generated C# code, but DDL generation and schema sync never create it in the database (see [Logical constraints](database.md#logical-constraints)).
Toggling it is one undo step.

On the canvas, a column that belongs to a constraint is marked `UQ` in the key column.
One column can be a primary key, a foreign key, and part of a unique constraint at once, so the marker is folded to a single one in the order `PK` > `FK` > `UQ`.
When the constraints behind the marker shown are all logical (for `FK`, every relationship that has the column as a child column is logical; for `UQ`, every unique constraint that contains the column is logical), the marker gets a dashed underline in the marker's color, and hovering it shows a note such as "Foreign key not created in the database (logical only)".
One real constraint is enough to drop the underline, and `PK` is never underlined.
Print and PNG / SVG export draw the same underline, and the card keeps its size.

### Database-only settings

When a table imported from a database has settings the diagram cannot hold, such as indexes, triggers, `CHECK` constraints, and default values, a "Database-only settings" card appears below the "Unique Constraints" card.
Its title shows the count, and the button to the left of the title expands or collapses it.
The list is for reference only, so you cannot edit or delete anything in it.

Deleting the table removes the list, and Undo brings both back.
Duplicating a table does not copy the list.
A table without the card either has no such settings or has not been read from the database yet, and the screen does not tell the two apart.
For what is listed, what is not, and when the list is updated, see [Database-only settings](database.md#database-only-settings).

## Relationships

### Creating

Press "One-to-One," "One-to-Many," or "Many-to-Many" in the toolbox to enter creation mode, then click the two tables in turn to commit it.
Clicking the same table twice creates a self-referencing relationship.

While creation mode is active the toolbox says so and offers a "Cancel" button for it.
Collapsing the toolbox during creation mode also cancels the mode, because neither the notice nor the cancel button is visible once the panel is gone.

You can create several relationships between the same start and end points, as long as their column pairs differ (for example, `EntryUserId` and `UpdateUserId` on Order, both referencing User).
For the second and later relationships, the automatic column pairs use only target columns that no other relationship into the same target already uses.
With two columns ending in `UserId`, the first relationship gets one of them and the second gets the other.
When no column is left to match, the relationship is created with no column pairs, so choose them in the properties panel.
Two relationships between the same start and end points cannot have the same set of column pairs (row order does not matter).
An edit in the column pair rows that would make such a duplicate is rejected, and the status bar names the other relationship.
A relationship in the opposite direction (B → A next to A → B) is a different foreign key and is never a duplicate.
While you build a composite foreign key one row at a time, an intermediate set of rows can match the column pairs of another relationship, and that row is rejected.
In that case, choose the rows in a different order.

#### Column pairs and constraint name on creation

On creation, **every primary key column of the source is paired with a matching column on the target**, each looked up by name.
A source column with no matching target column stays out of the mapping (fill it in from the properties panel).
No target column is used twice, and a target column that another relationship into the same target already uses is not chosen.
A target primary key column is paired only in one of these cases:

- Its name is the one derived from the source table (`OrderId` / `order_id` for `Orders`)
- The source key is composite, and it has the same name as a source key column other than a lone `id`

As a result, an identifying relationship such as order lines keyed by `(OrderId, LineNo)` gets its `OrderId` pair, while an `id` in the target's primary key is never paired with the source's `id` (each table's `id` is that table's own key, so for a source `Projects(TenantId, Id)` the source's `Id` pairs with the target's `ProjectId`).
A self-reference never pairs a primary key column.

The constraint name is generated in the form `FK_<target>_<source>`.
Dots and spaces in the table names become `_` and leading or trailing spaces are dropped, the same rule DDL generation uses for a foreign key that has no name.
A relationship added by the AI chat or the MCP tools gets the same name.

### Editing properties

Select a relationship and the properties panel lets you edit the following.

| Item | Contents |
|---|---|
| Type | One-to-one / one-to-many / many-to-many (changeable later) |
| Constraint Name | The FK constraint name |
| Key Columns | Rows of column pairs. Each row pairs a referenced column on the source side (primary key columns and unique-constraint columns are the candidates) with a foreign key column on the target side. "+" adds a row, "×" removes one, and a row takes effect once both sides are chosen. Two or more rows make a composite foreign key, and the row order is the column order of the constraint |
| ON DELETE / ON UPDATE | Referential actions: NoAction / Cascade / SetNull / SetDefault |
| Logical only (not created in the database) | Makes the relationship a logical foreign key: it is kept in the diagram only, and DDL generation and schema sync never create it in the database (see [Logical constraints](database.md#logical-constraints)). Toggling it is one undo step |
| Exclude from graph save (load with Include only) | Generated code still loads the child navigation with `Include`, but graph save, `IncludeGraph()` and cascade delete do not follow it (see [Children the graph save does not follow](code-generation-saving.md#children-the-graph-save-does-not-follow)). The database's referential actions are not affected. Disabled for many-to-many, which generates no navigation; the value is kept if the type changes back. Toggling it is one undo step |

- **Many-to-many does not auto-generate a junction table.**
  A many-to-many line represents the concept of "a design that goes through a junction table," and the FK column and referential-action settings are disabled for it.
  To bring it down to a physical design, add the junction table yourself and express it as two one-to-many relationships
- **A relationship holds an ordered list of column pairs.**
  Composite (multi-column) foreign keys are represented as they are and survive import, DDL generation, and schema sync.
  Note that C# code generation (navigation properties and EF Core) targets single-column foreign keys only; a composite one is skipped there with a warning
- **Several relationships between the same two tables are drawn side by side.**
  The lines are shifted apart in parallel, in either direction, and each line keeps its own label and markers.
  A relationship added later is drawn on the right-hand side as seen from the parent to the child of the first relationship (below it when the parent is on the left and the child on the right).
  On a narrow table the spacing shrinks so that every line still ends on the table's border.
  Several self-references on one table are drawn as nested loops.
  A single relationship between two tables is drawn as before
- **A logical relationship is drawn as a dashed line.**
  The self-reference loop is dashed too, and so are the line in print and the line in PNG / SVG export.
  The minimap keeps solid lines

## Names

The names kept in a diagram (tables, columns, constraints, named queries, their parameters and projection fields) follow one rule:

- **Surrounding spaces are removed** when a name enters the diagram, from every route (the properties panel, the AI tools, imports, a diagram file you edited by hand). The spelling, including upper and lower case, is kept as typed.
- **Two names are the same name** when they match ignoring letter case, after the surrounding spaces are removed. A diagram never holds two tables with the same name, or two columns of one table with the same name.
- **A name you cannot use is refused as you enter it** (see [Names the diagram refuses](#names-the-diagram-refuses)): the name goes back to what it was, the status bar gives the reason, and nothing is added to Undo.

The name is not a database identifier you have to match exactly: when you [sync](database.md) with a database, a table or column whose name differs only in letter case counts as the same element (see the sync notes).

### Names the diagram refuses

Tables, columns, foreign keys and unique constraints take only names that every target DB can create and that C# code generation accepts.
The current target DB and the code generation settings make no difference, so a name you entered keeps working when you change them later.
The properties panel, the name replacement, the AI chat and the [MCP server](mcp.md) all refuse these names:

| Kind | Refused name |
|---|---|
| All | Longer than 63 UTF-8 bytes (21 characters in Japanese). In a table name with a schema, the schema and the table part are counted separately |
| All | Contains a line break or another control character, or a character MySQL cannot store, such as an emoji |
| Tables and columns | Empty |
| Tables and columns | The generated C# name would clash (see [Names generation refuses](code-generation.md#names-generation-refuses)). A name that clashes only with certain settings or table shapes is refused in every case |
| Tables | The same as another table |
| Tables | Empty before or after its first `.` (such as `dbo.`) |
| Tables | Starts with `quicker_sync_` (used by the two-way sync) |
| Tables | Has so many symbols that it exceeds MySQL's file name limit (see [Identifier length limits](database.md#identifier-length-limits)) |
| Tables | Its primary key name `PK_{table}` would match the primary key name of another table or a constraint in the diagram |
| Columns | The same as another column of the table |
| Foreign keys and unique constraints | The same as another constraint in the diagram (the primary key names `PK_{table}` count too) |

- **Imported names are accepted as they are.**
  This covers names imported from a database or a file, names in a diagram file you edited by hand, and names in a diagram you saved earlier.
  You can edit everything else about such a table or column as long as you leave the name alone.
  When you do change the name, the new name must follow the table above.
  DDL generation and sync refuse a name the target DB does not accept, and code generation refuses a name that clashes in C#
- **Duplicating and pasting are never refused.**
  When no usable name can be made from the original, QuickER gives the copy another name
- **Changing a relationship is not refused either, but you are told about a clash.**
  Drawing, deleting or changing a relationship, and deleting a foreign key column, change the names of navigation properties, which can then clash with a column or another name.
  The change goes through, and the status bar names the clash.
  Code generation stops with an error until you rename the column or a table

### Replacing part of a name

The search can also replace the text it found in table and column names.
Open the replacement box with Ctrl+H, or with "⇄" to the left of the search box, and type the new text into it.
Leaving the box empty deletes the matched text.
Descriptions, notes, types, constraint names, query names and SQL are not searched and not changed.

| | One at a time | From a list |
|---|---|---|
| How | "Replace" replaces the current match and moves to the next one, and "Next" skips it | "Replace all..." lists the names before and after, and replaces the ones you leave checked |
| What one step changes | One match (a name with two matches takes two steps) | Every match in the checked names |
| Undo | One Undo per match | One Undo brings back every name |
| Enter in the replacement box | Works as "Replace" | — |

A name that cannot be used is never skipped silently.
When the new name is one [the diagram refuses](#names-the-diagram-refuses), "Replace" leaves the name as it is and shows the reason, and the list shows the reason beside a name you cannot check.

- **Schema sync treats a renamed table or column as a drop and an add.**
  Synchronizing an existing database after replacing names can lose the data in the old table or column (see [Detected differences](database.md#detected-differences))
- **Constraint names and the SQL of queries are not rewritten.**
  Foreign key names, unique constraint names and query SQL where the old name may remain are reported after the replacement: on the status bar for one at a time, and in a dialog for the list
- **Column names in the simple DSL conditions of queries follow the new name**, the same as when you rename a column in the properties panel.
  When the new name cannot be written in a condition (a name that starts with a digit, for example), the condition is left as it is, and the old name in it is reported in the same way.
  If another column in the same list would then take that old name, the condition would point to the wrong column, so the list does not let you check that column
- **When a condition still has the name of a column that no longer exists and you rename another column to that name, the condition refers to that column from then on.**
  The new name is accepted, and the queries whose conditions now refer to the column are reported in the same way, on the status bar or in the dialog.
  Renaming a column in the properties panel reports them on the status bar too

## Display and navigation

- **Zoom**: the "−" and "+" on the status bar, click the percentage for 100%, and "⛶" to fit the whole diagram.
  The shortcuts Ctrl+- / Ctrl++ / Ctrl+0 / Ctrl+Shift+0 also work
- **Minimap**: enabled with the status-bar toggle.
  Shown at the bottom right when the diagram does not fit in the viewport; click / drag to move the view
- **Search**: Ctrl+F searches table and column names by partial match (case-insensitive unless you turn on "Aa").
  A name that contains the text twice counts as two matches.
  Enter moves to the next match, clicking a candidate jumps to it, and Esc closes the search.
  Ctrl+H also opens the replacement box (see [Replacing part of a name](#replacing-part-of-a-name))
- **Relationship highlighting**: selecting a table or relationship emphasizes the connected elements and dims the unrelated ones
- **Lists**: the "Tables" and "Relationships" tabs of the left panel list what is on the diagram (see the next section)

### Table and relationship lists

The left panel has three tabs: "Tools", "Tables" and "Relationships".
The "Tables" and "Relationships" tabs list what is on the diagram in name order and show the count.

| Tab | Shown in a row | Text the filter looks at |
|---|---|---|
| Tables | Table name, description | Table name, description |
| Relationships | Parent and child table names, type symbol, logical mark, constraint name | Parent and child table names, constraint name |

- **Navigating**: clicking a row selects the element on the diagram and centers the view on it.
  Clicking the selected row again brings the view back to it.
  Selecting an element on the diagram also selects its row
- **Filtering**: only the rows that contain the text you type are shown (case-insensitive).
  Both tabs share the text, and the "×" in the box or Esc clears it.
  The selection on the diagram stays the same even when the filter hides its row
- **Constraint names**: a relationship you have not named shows the name the DDL gives it, in parentheses.
  An unnamed relationship for which the DDL creates no foreign key shows "(no name)"
- **Keyboard**: in a list, the up and down keys move between rows, and Enter centers the view on the selected row again.
  The down key in the filter box moves into the list

The lists are for finding and jumping; you edit in the properties panel on the right.
Pressing Delete on a row does not delete the table or relationship.
Clicking a row while you are creating a relationship does not pick it as the start or the end.

### Display toggles

"View" on the toolbar opens a popup with six toggles.
The popup stays open as you flip them and closes when you click outside it.

| Toggle | Key | Effect | Next launch |
|---|---|---|---|
| Toolbox | F9 | Collapses or shows the left panel | Restored |
| Property panel | F10 | Collapses or shows the right panel | Restored |
| Descriptions | — | Shows column descriptions in the ER diagram | Restored |
| Nullability | — | Shows column nullability in the ER diagram | Restored |
| Compact | — | Collapses column rows other than PK / FK | Restored |
| Full screen | F11 | Hides the window frame and fills the screen | Not restored |

- **Panels**: the canvas takes over the space, and if you have resized a panel by dragging, that width comes back when you show it again.
  Both panels restore their width on the next launch, and the left panel also restores its open tab.
  If the right panel extends past the window and you cannot see the buttons at its right edge, drag the divider between the canvas and the panel to the right.
  Selecting a table while the panel is hidden does not reopen it
- **Full screen**: the toolbar and status bar stay, so combining it with the panel toggles leaves you with just the canvas.
  Exit with F11 or the same toggle in the "View" group.
  Since the title bar is hidden, an "Exit" button appears at the right end of the toolbar in its place (it closes the app exactly as the title bar's close button does: no confirmation, auto-save first)

### Auto-arrange

| Button | What it does |
|---|---|
| Grid | Places tables in a grid, searching for an arrangement with fewer crossing relationship lines |
| Tree | Places tables in rows, with each parent (the referenced table) above its children |
| Free | Places tables with a force-directed model, arranging them so that relationship lines come close to horizontal or vertical |
| Auto Width | Adjusts widths so column names and types do not overlap |

The search in "Grid" has a cap on how many checks it may make and **stops early on large diagrams**, so that a diagram with hundreds of tables does not keep you waiting.
The cap counts checks rather than time, so the same diagram always comes out the same way.
At sizes where it stops early (measured from around 300 tables) more crossings remain, so move things by hand afterwards if that bothers you.

"Tree" puts every parent above its children, except where relationships form a cycle: there, one line has to point the other way.
For a many-to-many relationship, the table you drew the line from goes above, unless that contradicts the other relationships.
Tables with no relationships come last.
Relationship lines are straight, so a line that skips a row can still pass over a table.
"Grid" and "Free" ignore which table is the parent, so use "Tree" when you want to see tables in parent-child order.

## Multi-select and bulk operations

- **Ctrl+click**: toggles the selection.
- **Dragging on the canvas**: makes a rubber-band selection (elements intersecting the rectangle).
- **Ctrl+A**: selects all tables (any relationship selection is cleared).
- **Esc**: clears the table selection (a relationship selection, and a relationship creation still in progress, are kept).

With two or more elements selected, the properties panel switches to a bulk-operations card.

- Bulk change of the title background color
- Delete everything selected
- Group move by dragging

Each of these is undone with a single Undo.

## Undo / Redo

Ctrl+Z / Ctrl+Y ("Undo" and "Redo" on the toolbar) cover the individual editing operations on the diagram's contents.

| Operation | History |
|---|---|
| Adding, deleting, and changing tables, columns, and relationships; moving; duplicating; color changes; switching the target DB; the AI chat's individual edits | Recorded, so Undo brings them back |
| Operations that swap out the whole diagram (importing a file, importing from a database, and having the AI generate an entire diagram) | Clear the history, so Undo cannot bring them back |
| Operations that only change how things look (selection state, zoom and pan, minimap visibility) | Not recorded |

## Switching the target DB

The "Target DB:" combo on the right of the toolbar switches the diagram's target DBMS at any time.
Existing column types convert automatically to the new dialect's types, and columns that could not be converted are listed in a warning dialog (keeping their original types).
The switch can be undone.
See [Database round-tripping](database.md) for details.

## File operations and auto-save

New (Ctrl+N), open (Ctrl+O), save (Ctrl+S), save as (Ctrl+Shift+S).
The save format is a single JSON file that keeps the semantic model (table definitions) separate from the visual information (coordinates and colors), which makes it well suited to diff review in git.

When the window is closed normally, the work in progress is auto-saved and the next launch restores it.
That does not cover a forced termination or a failed write, so save explicitly at each milestone.

When the file of the open diagram is modified externally (by the MCP server or another program), the GUI detects the change and picks it up.
With no unsaved changes it reloads automatically (keeping the zoom and scroll position) and shows an unobtrusive status-bar notification.
Only when there are unsaved changes does it ask whether to reload (discarding the changes) or keep going.

## Keyboard shortcuts

| Key | Action |
|---|---|
| Ctrl+N / Ctrl+O / Ctrl+S | New / open / save |
| Ctrl+Shift+S | Save as |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Ctrl+C / Ctrl+V | Copy / paste a table (on the column grid, copy / paste a column) |
| Ctrl+D | Duplicate the table |
| Ctrl+A | Select all tables |
| Delete | Delete the selection (does nothing on the lists in the left panel) |
| Esc | Clear the table selection / close the search |
| Ctrl+F | Search |
| Ctrl+H | Search and replace |
| Ctrl+P | Print |
| F9 / F10 | Show or hide the toolbox / property panel |
| F11 | Toggle full screen |
| Ctrl+0 / Ctrl+Shift+0 | Zoom 100% / fit to window |
| Ctrl++ / Ctrl+- | Zoom in / zoom out |

While a text box has focus, the control's standard behavior takes precedence.
For example, Ctrl+Z in the search box or the replacement box undoes your typing, not the last change to the diagram.

## Related pages

- [Database round-tripping](database.md): DB import, diff sync, DDL generation, dialect switching
- [Import and export](import-export.md): DBML / Mermaid / definition documents / images / printing
- [Configuring AI chat](ai-chat.md): creating and editing diagrams in conversation
