# Import and export

*English | [日本語](import-export.ja.md)*

Diagram input and output run from the "Import" and "Export" buttons on the toolbar.
Importing from a live database is the one exception, on its own "DB Import" button (see [Database round-tripping](database.md)).

| Format | Import | Export |
|---|:-:|:-:|
| Live databases (5 dialects) | ✅ | — (written back via diff sync / DDL) |
| C# code (generated `.g.cs`) | ✅ | — (written out by code generation) |
| SQL DDL | — | ✅ |
| DBML | ✅ | ✅ |
| Mermaid (erDiagram) | ✅ | ✅ |
| Excel definition documents | ✅ | ✅ |
| HTML definition documents | — | ✅ |
| Schema JSON (no layout) | — | ✅ |
| PNG / SVG | — | ✅ |
| Print / PDF | — | ✅ |

## Information each format carries

The table shows whether each piece of the diagram survives an export followed by a re-import.
For C# code, see [C# code](#c-code-cs).

| Diagram information | DBML | Mermaid | Excel definition document | Schema JSON |
|---|---|---|---|---|
| Table and column descriptions | ✅ | Dropped with a notice | ✅ | ✅ |
| Table memos | Dropped with a notice | Dropped with a notice | ✅ | ✅ |
| Nullability | ✅ | Dropped with a notice | ✅ | ✅ |
| Primary keys | ✅ | ✅ | ✅ | ✅ |
| Composite primary key order | ✅ | Dropped with a notice (back in column order) | Taken over by the merge import | ✅ |
| Single-column unique constraints | ✅ | ✅ (one on a primary key or foreign key column is dropped with a notice) | ✅ | ✅ |
| Composite unique constraints | ✅ | Dropped with a notice | ✅ (the column order is taken over by the merge import) | ✅ |
| Unique constraint names | ✅ | Dropped with a notice | Taken over by the merge import | ✅ |
| Foreign key column mappings | ✅ (a relationship without a column mapping is not written, with a notice) | Dropped with a notice (the import infers them from the parent's primary key) | ✅ | ✅ |
| Referential actions | ✅ (`restrict` becomes `NO ACTION`) | Dropped with a notice | ✅ | ✅ |
| Foreign key constraint names | ✅ | Kept only for labels that qualify (the rest with a notice) | ✅ | ✅ |
| Logical-only flag of relationships and unique constraints | Dropped with a notice (written as real constraints) | Dropped with a notice (written as real constraints) | ✅ | ✅ |
| Graph-save exclusion of relationships | Dropped with a notice (imported as included in graph save) | Dropped with a notice (imported as included in graph save) | ✅ | ✅ |
| Sync exclusion of tables | Dropped with a notice (imported as included in sync) | Dropped with a notice (imported as included in sync) | ✅ | ✅ |
| Computed column setting | Dropped with a notice (becomes an ordinary column) | Dropped with a notice | Taken over by the merge import | ✅ |
| Settings of columns the database numbers (identity columns) | Dropped with a notice (becomes an ordinary column) | Dropped with a notice | Taken over by the merge import | ✅ |
| Named queries | Dropped with a notice | Dropped with a notice | Preserved by the merge import | ✅ |
| Target DBMS | Kept as before the import | Kept as before the import | ✅ | ✅ |
| Layout (coordinates and colors) | Dropped (auto-arranged) | Dropped (auto-arranged) | Preserved by the merge import | Dropped (auto-arranged on open) |

- ✅: round-trips through export and import
- Dropped with a notice: the export completion dialog reports it (see [Information a format cannot carry](#information-a-format-cannot-carry))
- Taken over or preserved by the merge import: the document does not carry it, and the value in the current diagram you import into stays (see [Excel definition documents](#excel-definition-documents-xlsx))

## Import

Choosing a file from the "Import" button brings the contents into the diagram.

| Format | Effect on the diagram | Auto-arrange | Confirmation |
|---|---|---|---|
| DBML, Mermaid | Replaces the whole diagram | Runs after the import | Asks before replacing a diagram that is not empty |
| Excel definition document | **Merge import** (matching tables and columns take over the identity of the current diagram's elements) | Does not run | Continues without asking when the current diagram is empty, or when its structure is identical and the import overwrites no description or memo and breaks no named query |

DBML and Mermaid ask because the replacement re-creates the tables and arranges them again, so the hand-placed layout, colors, memos (and, for Mermaid, descriptions) and the undo history are lost even when the structure is identical.
The merge import of an Excel definition document preserves the named-query definitions and the hand-placed layout.

### Rules shared by the formats

In DBML, Mermaid and the Excel definition document, two tables with the same name, or two columns of one table with the same name, are an import error that names the table (and column).
Names are compared ignoring letter case and surrounding spaces.

A relationship without a name stays without one and gets the default `FK_{child}_{parent}` from the DDL.
When that name is already taken, for example by a second unnamed relationship between the same two tables (a second row in an Excel definition document), the import gives it the child's foreign key column names appended, or a number when that is taken too.
What each format imports as a relationship without a name:

- DBML: a `Ref` without a name (an inline reference has no name either)
- Mermaid: a relationship whose label is not taken as its constraint name (see [Mermaid](#mermaid-mmd--mermaid) for when it is)
- Excel definition document: a relationship whose constraint name cell is empty
- C# code: an unnamed foreign key (see [C# code](#c-code-cs) for when the code writes a name)

### DBML (.dbml)

Imports DBML consisting of `Table` blocks and `Ref` lines.
The supported syntax is the subset that QuickER's DBML export writes, and both the syntax and the relationships' column mapping round-trip: the column names written on a `Ref` line are taken as they are, so a relationship comes back connecting exactly the columns the file names.

#### What is read

- Column settings: `pk` (or `primary key`) / `unique` / `null` / `not null` / `note: '...'`, and an inline reference (`ref: > users.id`, see below).
  Other settings, including a `ref` without a target, are skipped; a column is marked as a foreign key by being on the child side of a relationship, not by a setting
- Table description: a `Note: '...'` line inside the `Table` block (the standard DBML form, so descriptions are restored from files written by other tools too)
- Unique constraints: the `unique` column setting (a constraint over that one column) and `unique` indexes in an `Indexes` block (`(col, …) [unique, name: '…']`, for composite and named constraints).
  Indexes that are neither `unique` nor `pk` are skipped
- Primary keys: the `pk` column setting and a `pk` index in an `Indexes` block (`(col, …) [pk]`), which also states the key's own column order.
  A `pk` index creates no unique constraint (a primary key is unique on its own), and its name is discarded (the diagram keeps no primary key constraint name).
  Files written by other tools that declare the key this way are read as well.
  A table that marks columns `pk` and also has a `pk` index must name the same columns in both, and the index then decides the order.
  A different set of columns, a second `pk` index, or a column listed twice in the index is rejected at that line rather than guessed at
- Relationships: DBML's short form `Ref: Parent.a < Child.x`, or `Ref name: Parent.a < Child.x` with a name.
  The symbols are `-` (one-to-one), `<` (one-to-many), `>` (many-to-one, read as one-to-many with the two sides swapped), and `<>` (many-to-many).
  On a one-to-one line, the second column is the foreign key.
  An endpoint can be a single column (`Parent.a`) or the composite Ref syntax (`Parent.(a, b)`), which restores a composite foreign key with its pairs in order.
  A line whose two endpoints list a different number of columns, or that names a column the table does not have, keeps the relationship but drops its column mapping (it can be completed in the properties panel)
- Constraint name and referential actions: the constraint name is the name of a named `Ref` (`Ref FK_name: …`, or `Ref "FK name": …` when it needs quotes), and the referential actions come from the settings block after the endpoints (`[delete: cascade, update: set null]`).
  DBML's `restrict` has no counterpart in QuickER, so it is imported as `NO ACTION`.
  For a `Ref` without a name, see [Rules shared by the formats](#rules-shared-by-the-formats)
- Inline references: a column setting `ref: <symbol> table.column` is read as the `Ref` line with that column on the left (`user_id integer [ref: > users.id]` is the same as `Ref: posts.user_id > users.id`).
  The exception is one-to-one (`-`): following DBML's rule, the column that carries the `ref` is the foreign key, which is the opposite of a `Ref` line.
  An inline reference has no name and no referential actions.
  A reference that cannot be read, such as a schema-qualified `ref: > public.users.id`, is reported with its line number
- Quoted identifiers: a table or column name written as `"Order Details"` is read with the quotes removed, and a type written the same way (`"double precision"`, `"integer[]"`) likewise.
  `\"` and `\` inside the quotes are unescaped.
  An empty quoted type (`id "" [pk]`) is read as a column without a type, while a line with no type at all is an import error
- Comments: `//` to the end of the line, and `/* ... */` including across several lines.
  Neither is treated as a comment inside a string, so a description may contain a URL
- Keywords are not case-sensitive (`Table` and `table`, `Ref:` and `ref:` are both read)

A `Ref` line or an inline reference may appear before the `Table` block it points at; they are resolved once every table has been read, and the relationships keep the order they are written in.
Tables with no columns get a default PK column (`ID int`).
DBML carries no dialect information, so the diagram's target DB stays as it was before the import.

#### What is skipped

The `Project` / `Enum` / `TableGroup` / `TablePartial` / `Note` / `records` blocks, and table settings written after a table name (`Table users [owner: 'x'] {`), are skipped.
These carry only information QuickER cannot represent, so the block is passed over and the rest of the file is imported.

#### What is an import error

These are reported with the line number rather than skipped:

- A relationship written as the block form `Ref { ... }` or `Ref name { ... }`, or as a `Ref` line whose settings block comes before the endpoints (skipping either would lose the relationship)
- A table alias (`Table t as U {`)
- A `~partial` injection
- A `Note` spanning several lines inside a `Table` block
- Any other line that cannot be interpreted
- A line that references a table defined nowhere
- Tables or columns with the same name (see [Rules shared by the formats](#rules-shared-by-the-formats))

### Mermaid (.mmd / .mermaid)

Imports the `erDiagram` notation.
Like DBML it carries no dialect information, so the target DB is kept.
A column name cannot contain spaces or symbols (an attribute line separates type, name and marker by spaces).
Export folds them to `_` and reports that it did among the information the format cannot carry.
If folding collides with another column in the same table, the name that needs no folding keeps its spelling and the folded one gets a number (`_2`, `_3`, …).
A table name that Mermaid cannot write bare, such as one with a space or parentheses, is written in double quotes (`"Order Details"`), and the import removes the quotes, on relationship lines as well.
A `"`, `%` or `\`, which cannot appear even inside the quotes, is folded to `_` and reported, with a number added if folding collides with another table.
A type is written as a Mermaid type word: spaces and symbols other than `-`, `[`, `]`, `.` and `*` are folded to `_`, and the import turns a trailing `_10_2` back into `(10,2)`.
A type the import cannot restore, such as `nvarchar(max)` or `double precision`, is reported.
A column without a type is written with the type `_`, which the import reads back as no type.
A `UK` key marker is imported as a unique constraint over that single column (Mermaid has no syntax for grouping several columns, so composite unique constraints cannot be expressed).
Mermaid has no syntax for a foreign key's column mapping, so the import infers it: for every primary key column of the parent it pairs a child column found by name and marks that column as a foreign key, the same rule the GUI uses when you create a relationship.
It does so for a relationship that had no column mapping too, so export reports the column mappings whenever the import would give such a relationship one.
A primary key column's foreign key marker cannot be written (the column's one marker is `PK`), so it comes back only when the import infers that column as a relationship's child; export reports it otherwise.
A many-to-many relationship carries no column mapping.
A table without columns gets a default primary key column (`ID int`), as in DBML.
A relationship line must carry a label, so export writes the constraint name there, or `relates` for a relationship without a name.
A name Mermaid cannot write bare, such as one with a space or a symbol, is written in double quotes, with a `"` folded to `_`.
On import, a label becomes the constraint name only when it is a single word without quotes, is not `relates`, appears on no other relationship, and is not the name of a primary key or unique constraint.
Labels such as `has` that other tools repeat are therefore not taken as names, and neither is a constraint that is actually named `relates`.
Export reports any relationship constraint name that would not come back this way.
For a relationship whose label is not taken, see [Rules shared by the formats](#rules-shared-by-the-formats).

### Excel definition documents (.xlsx)

Definition documents exported by QuickER can be re-imported.
In the key column, `UQ{n}` marks unique constraints and the same number means the same constraint, so the columns sharing a number are restored as one constraint (the constraint name is not carried by the document, so it is left unset and synthesized at DDL generation time).
The document carries neither the order of a constraint's columns, nor which columns are computed or numbered by the database, nor the order of a composite primary key, so the merge import takes them from the current diagram: a unique constraint over the same set of columns as one in the current diagram keeps that constraint's column order and, if it has one, its name, and a matching column keeps its computed setting and its setting as a column the database numbers.
When the primary key has the same set of column names as in the current diagram, the key keeps the order the current diagram set explicitly (the same rule as the merge import of C# code).
For a relationship whose constraint name cell is empty, see [Rules shared by the formats](#rules-shared-by-the-formats).
The columns of the relationship list and the values they hold are described under [exporting Excel definition documents](#excel-definition-documents-xlsx-1).
The "DB constraint" column reads an empty cell and `Physical` as a constraint created in the database, and `Logical` as one not created in the database (in any letter case).
The "Graph save" column reads an empty cell and `Included` as a relationship included in graph save, and `Excluded` as one excluded from it (in any letter case).
The "ON DELETE" and "ON UPDATE" columns read an empty cell as NO ACTION, and read `NO ACTION`, `CASCADE`, `SET NULL` and `SET DEFAULT` in any letter case and with `_`, `-` or a space between the words.
In all three, any other value is refused with the row named, because reading a typo as the default would make a constraint you did not mean, such as a foreign key meant to CASCADE that silently becomes NO ACTION.
The "Sync" column of the table list reads an empty cell and `Included` as a table included in sync, and `Excluded` as one excluded from sync (in any letter case), and any other value is refused with the row named.
The import takes the flags the workbook carries, so a constraint missing from the workbook is treated as deleted.
The merge import takes the logical flags, the graph-save flags and the sync exclusion from the workbook as well.
On a detail sheet, the key labels `LFK{n}` and `FK{n}` must agree with the "DB constraint" column of the relationship list.
A key cell that says `LFK{n}` while no logical relationship has the column as a child column, or says `FK{n}` while no relationship created in the database does, is refused with the table, the row and the label named, because a workbook where only one side was edited would create a constraint other than the one the key column shows.
On a column that no relationship uses, `FK{n}` and `LFK{n}` are read only as the foreign key marker.
A sheet that writes the same number as both `UQ{n}` and `LUQ{n}` is refused too.
The import reads rows from top to bottom, so a workbook sorted with the autofilter comes in in the sorted order (sorting a detail sheet changes the column order of that table).
Sheet roles are identified by hidden definition tags, so the sheets can be renamed or translated and still import.
**Excel files created by other applications cannot be imported directly**, though: to migrate definition documents you already have, transcribe them into QuickER's document format once.
The target DBMS is embedded in the document and restored, dialect and all, on import.
A document that has lost it (another application that saves the workbook again can drop it) keeps the current diagram's target DBMS.
The format version is embedded too, and only documents in this version's format (version 3) are imported.
A document written in a newer format than this version supports is not imported, so information this version cannot read is never silently dropped, and you are asked to update QuickER.
A document in an older format (version 1 or 2) or with no version has its table-list or relationship-list columns in other places, and reading it would take values from one column as another, so it is not imported and you are asked to export it again.
Another application that saves the workbook again can drop the format version, and such a document cannot be imported either.
Export it again from the diagram in QuickER.
Count mismatches, duplicate tables or columns, and references to undefined tables are import errors.
Each relationship row is read as a relationship of its own, even when another row has the same pair of tables and the same columns, so every diagram the export writes round-trips, including one with two foreign keys over the same columns.
For such a row whose constraint name cell is empty, see [Rules shared by the formats](#rules-shared-by-the-formats).
The import marks the referencing columns of a relationship as foreign keys, as the DBML import does.
A one-to-one or one-to-many row whose referencing and referenced column cells are both empty is a relationship without a column mapping (the export writes such rows), and a row with only one of the two cells empty is an import error.
A column whose data type cell is empty is read as a column without a type (the export writes such a column with an empty cell).
A column whose required cell is empty is read as nullable, except a primary key column, which is read as NOT NULL (the DDL and the generated code treat primary key columns as NOT NULL).
A detail sheet with no column rows is a table without columns.
The rows of the table list, the relationship list and the columns on a detail sheet end at the first row whose name cell is empty.
A value left in that row or in any row below it is an import error that names the sheet and the row (the No. column and values to the right of the table's columns are not counted).
To remove a row, delete the whole row, not only its contents.

The import has no size limit of its own: every worksheet other than the two role sheets is read as a table-detail sheet, and rows are checked down to the last one with a value.
It also runs on the UI thread, so a very large workbook leaves the window unresponsive until it finishes, with nothing to cancel it.

### C# code (.cs)

From the "Import Code" button on the code-generation toolbar, choose the `.g.cs` that holds the generated entities (`Entities.g.cs` with split or layered output, the single output file otherwise), generated **with `IncludeDataAnnotations` ON**.
The diagram is recovered using Roslyn syntax analysis only (no compilation, no assembly loading) and merge-imported into the current diagram.
Only classes that carry `[Table]` are considered; infrastructure classes such as Repository, EditModel, and Mapper never carry it, and hand-written POCOs are ignored (when no such class is found, an error suggests choosing the `.g.cs` that holds the entities).

Each part of the diagram comes from a specific attribute.

| Diagram information | Source |
|---|---|
| Table name | `[Table]` |
| Column name | `[Column]` |
| Column type and description | `[DbColumnMeta]` |
| Table description | `[DbTableMeta]` |
| Primary key | `[Key]` |
| Composite primary key order | `PrimaryKeyOrder` of `[DbTableMeta]` (written only when it differs from the declaration order) |
| Nullability | Whether the property type is `?` (`[Required]` is not used at all; a primary key column is NOT NULL even when its type is `?`) |
| UNIQUE constraints | The class-level `[UniqueConstraint]` |
| Computed column setting | `[ComputedColumn]` |
| Setting of a column the database numbers | `[IdentityColumn]` |
| Relationships | `[NavigationReference]` |

**Everything that is lost or changed is reported as a warning**, listed after the import completes.
A column property without `[DbColumnMeta]` is skipped, with a dedicated warning when it is the primary key, because the table then comes back without one.
A table whose columns could none of them be restored is imported **with no columns** rather than dropped, so that the relationships touching it do not disappear along with it.
A relationship whose endpoint column cannot be resolved is restored **without a column pair** (it then takes no part in DDL generation or schema diffs) and is named in a warning.
The same goes for a relationship whose endpoint table is not in the file at all, and for a `[NavigationReference]` whose endpoint arguments cannot be read (missing, not string literals, or `name:` arguments in another order).
A `[Table]` or `[Column]` whose name is not a string literal (a constant or `nameof`, for example) cannot be read either, so that class or column is skipped and named in a warning.
When not a single `[Table]` name can be read, the import stops with the same error as when no class is found.
Duplicate table names and duplicate column names are accepted as they are and reported.
When one class is split into several `partial` declarations **inside the same file**, only the part carrying `[Table]` is read, and the number of column properties left behind in the other parts is reported, so that you can move them into the part that carries `[Table]`.

**UNIQUE constraints and FK metadata round-trip.**
A constraint is restored from `[UniqueConstraint("PropA", "PropB", Name = "UQ_...")]` by mapping each property name back to its `[Column]`; the member order is the declaration order, and a missing `Name` means "synthesize at DDL generation time" instead.
Code generation writes the synthesized name into `Name` even for a constraint without a name, though, so a constraint imported from generated code has that synthesized name as its name.
A constraint that refers to a property which could not be restored (or that declares no member) is skipped **as a whole**, never narrowed into a different constraint, and reported as a warning.
The FK constraint name and the referential actions are restored from the named arguments `ConstraintName` / `OnDelete` / `OnUpdate` of `[NavigationReference]`; they are only written out when they differ from the defaults, and an unrecognized action token is warned about and treated as unspecified.

**The logical flags and the graph-save exclusion round-trip as well.**
A unique constraint with `IsLogical = true` comes back as a logical unique constraint, and a relationship comes back as logical when either of its navigations has `IsLogical = true`.
A relationship comes back as excluded from graph save when its child-side navigation (the one whose `isParentReference` is `false`) has `cascade` written as `false`.
Only the literals `true` and `false` are read: an expression that is not a literal, and the older five-argument form of `[NavigationReference]` without `cascade` and `isParentReference`, read as a relationship without the flag.
Unlike the other FK metadata, the merge import takes these flags from the code, so a flag removed in the code is removed from the diagram too (an import from a database keeps the current diagram's flags, since a database carries neither).

**The sync exclusion of tables round-trips too.**
A class with `[ExcludedFromSync]` comes back as a table excluded from sync, and one without it as a table included in sync.
The merge import takes the mark from the code as well, so a mark removed in the code is removed from the diagram too (an import from a database keeps the current diagram's mark).

**A composite primary key's own column order round-trips too.**
When the key order differs from the order the key properties are declared in, code generation writes it as `[DbTableMeta(PrimaryKeyOrder = new[] { "B", "A" })]`.
The values are property names, resolved back through `[Column]` the same way as `[UniqueConstraint]`.
A table whose key follows the declaration order gets no such argument, so its generated code does not change.
An order that does not name exactly the key columns (an unknown property, a column that is not part of the key, a duplicate, or a missing key column) is not adopted: a warning names the table, and the key comes back in declaration order.
`[DbTableMeta]` is written only when data annotations are generated (`IncludeDataAnnotations`), as with the descriptions, so code generated without them cannot carry the order.

Column types are expanded from the dialect-neutral tokens into the current diagram's native types (tokens that cannot be expanded are adopted as-is with a warning).
A token carries the meaning of a type only, so several spellings of one meaning (`numeric` and `decimal`, `ntext` and `nvarchar(max)`, `datetime` and `datetime2`) collapse onto a single representative.
For the columns where that would change the spelling, code generation therefore records the original text in `[DbColumnMeta]` as well (`NativeType`), and names those columns in an information diagnostic.
The import adopts the recorded text whenever parsing it in the current dialect yields the same type as the token, so **a `datetime` column comes back as `datetime`** instead of turning into `datetime2` and making the next database sync emit an `ALTER COLUMN`.
When the two disagree, because the file was hand-edited or generated for another dialect, the token wins and a warning says so.
**Because the code is dialect-neutral, the diagram's target DB stays as it was before the import.**

Many-to-many relationships do not exist in code, so a merge import into an existing diagram preserves the many-to-many relationships whose two endpoints both survive (ordinary relationships that disappeared from the code disappear from the diagram too).
For FK metadata the merge is **fallback-only**: for relationships whose endpoints (table and column names on both ends) match, only the fields the code did not specify are filled in from the current diagram, and code that does specify a value wins.
This also covers code generated by an older version, which has no named arguments at all: every field counts as unspecified and the current diagram's values are preserved.
The composite primary key's own column order follows the same rule.
When the code states no order, as code generated by an older version cannot, the current diagram's order is kept as long as the key still consists of the same columns.
A column type that differs from the current diagram's only in letter case or surrounding spaces keeps the current diagram's spelling.
Code generation records no such spelling (the SQLite dialect writes types in upper case, and recording every column would rewrite the whole generated code), so without this the import would turn `int` into `INT` and ask to confirm the replacement.
**UNIQUE constraints, by contrast, are owned by the code**, and nothing is preserved from the current diagram, because an absent attribute cannot be told apart from a "this table has no constraint" declaration, and preserving it would make a constraint you deleted in code impossible to remove.
As with the other imports, a replacement confirmation appears when there are structural differences or named queries that would break.

**What code cannot say.**
A description that spans several lines is folded into single spaces when the code is generated (a `///` summary and an attribute literal cannot carry the line breaks), so the import restores the folded text and the original layout of the description is gone.
The FK constraint name and the referential actions are written out only when they differ from the defaults, so an unnamed constraint with `NO ACTION` on both sides is indistinguishable from "not stated": a merge import keeps whatever the current diagram holds for those fields, and the CLI reverse leaves them at their defaults.
When two unnamed foreign keys connect the same two tables, their default names would be the same, so the import names the one whose default name is taken, as the other imports do (see [Rules shared by the formats](#rules-shared-by-the-formats)).
Code generation skips a composite foreign key (two or more column pairs), so it does not appear in the generated code.
The merge import keeps only many-to-many relationships from the current diagram, so importing C# code drops composite foreign keys from the diagram.
Entities declared as `record` are not analysed (generated entities are always `class`), and the `Schema` argument of `[Table]` is not read (generation does not write it; a schema-qualified table name lives in the table name itself).

The CLI's `quicker reverse` writes a fresh, merge-free diagram (schema-only JSON) using the same analysis, and creates the parent directory of `--out` when it is missing (see the [CLI reference](cli.md)).

## Export

Choose a format from the "Export" button.
The diagram file that is open cannot be the target, whatever the format: the export writes nothing and says so (use Save for the diagram itself).
Writes are atomic: the export writes everything to a temporary file in the same folder and then swaps it in, so a failure partway leaves the existing file intact.
While it writes, a `name.<GUID>.tmp` file appears briefly in the target folder (a tool that watches the folder for changes may notice it).
If the target is a symbolic link to a file, the link itself is replaced by a regular file instead of the file it points to.

### SQL DDL (.sql)

Outputs the full set of CREATE statements in the diagram's target dialect.

### Schema JSON (.json)

Outputs the save format (see [ER diagram editing](er-editor.md)) minus the layout information (coordinates, colors, and so on), leaving only the schema definition and the named-query definitions (`{ "Version": 1, "Schema": { ... } }`; the keys start with an uppercase letter and are case-sensitive).
An enum value, such as a relationship type or a referential action, is written as its declared name (a difference only in case is accepted), and an integer, a numeric string, a comma list, a name with surrounding spaces, or an unknown name is refused, naming the location and the value.
With no layout, the diff stays stable, which suits reviewing and versioning the table definitions themselves.
The file can be loaded with "Open" in QuickER; having no layout, the whole diagram is auto-arranged (the schema and the named-query definitions round-trip, but the coordinates and colors are not restored).
Use it, separately from a normal save (a `.json` with layout), when you want to share just the schema without layout churn.

### DBML / Mermaid

Writes out the text formats.

#### DBML

The DBML output is the same subset as the import above (`Table` blocks + `Ref` lines), uses only standard DBML syntax, and the written file can be re-imported with the relationships' column mapping intact.
That includes composite foreign keys, which are written with DBML's composite Ref syntax (`Ref: Parent.(a, b) < Child.(x, y)`; single-column foreign keys keep the plain `Parent.a < Child.x` form).
A constraint name is written as the name of a named `Ref` (`Ref FK_Child_Parent: Parent.a < Child.x`), and referential actions other than `NO ACTION` as a settings block after the endpoints (`[delete: cascade]`).
A column's foreign key marker is carried only by the `Ref` line it is the child side of, since DBML has no setting that marks a column on its own.
A one-to-one or one-to-many relationship without a column mapping, or whose mapping names a column the table no longer has, is not written: DBML expresses a relationship only through its columns, and placeholder columns would come back on import as a foreign key that was never defined.
A many-to-many relationship is written with each table's first column, which the import does not read, unless one of the tables has no columns, in which case it is not written either.
Unique constraints are written as the `unique` column setting for unnamed single-column constraints, and as an `Indexes` block (`(col, …) [unique, name: '…']`) for composite and named ones.
When a composite primary key's own column order differs from the table's column order, the key is written as a `(col, …) [pk]` index at the top of the `Indexes` block instead of the `pk` column setting, so the order round-trips (a table whose key follows the column order uses the `pk` column setting).
A table, column or constraint name that is not made only of ASCII letters, digits and underscores is written as a DBML quoted identifier (`"Order Details"`, and likewise a Japanese name), as is a type that contains a space, brackets or a double quote (`"double precision"`, `"integer[]"`, `"\"MyType\""`).
Without the quotes such a name or type cannot be read back, and DBML tools reject a bare name with other characters, Japanese included.
A column without a type is written with an empty quoted type (`id "" [pk, not null]`), which the import reads back as no type.
DBML also writes table descriptions as `Note:` lines and foreign key referential actions in the settings block of the `Ref:` line (`delete` / `update`; the default `NO ACTION` is not written), so those round-trip as well.
DBML is useful for working with DBML tools such as dbdiagram.org.

#### Mermaid

Mermaid's key column holds a single marker per column, so it is folded to `PK` > `FK` > `UK`, and **`UK` is written only for the columns of single-column constraints** (splitting a composite constraint per column would come back on import as N separate single-column constraints, which means something else, so composite ones are not written).
Mermaid is useful for working with GitHub and documentation tools that render it.
Mermaid has no syntax for a composite primary key's own column order, since each key column simply carries its `PK` marker, so a key whose order differs from the table's column order comes back in column order on re-import.

#### Information a format cannot carry

Information the chosen format cannot represent is listed in the completion dialog (once per format per session, so it does not become noise).
Mermaid cannot express descriptions, memos, nullability (the import makes only primary key columns NOT NULL), composite unique constraints, unique constraint names, foreign key column mappings, referential actions, named queries, computed columns, settings of columns the database numbers (identity columns), a single-column unique constraint on a primary key or foreign key column (the column's one marker is `PK` or `FK`), or a composite primary key order that differs from the column order, so it reports whichever of those the diagram actually contains, along with column names, types and table names it had to rewrite, relationship constraint names the import would not read back, column mappings the import would infer for a relationship that had none, and primary key columns' foreign key markers the import would not infer back.
For DBML only table memos, named queries, computed columns and settings of columns the database numbers (both come back as ordinary columns), foreign key markers on columns that are not the child side of any relationship, and relationships left out because their columns cannot be written are reported (`Note` is used for the description, so carrying a memo would need a non-standard extension, and interoperability with other tools was given priority).
Both also report logical relationships and logical unique constraints, which neither format can mark: they are written as real constraints, and an import reads them as real ones.
Relationships excluded from graph save are reported the same way: neither format can mark them, so an import reads them as included in graph save.
Tables excluded from sync are reported the same way: neither format can mark them, so an import reads them as included in sync.
SQL DDL and the definition documents report nothing, because the only things they drop are the ones that format is not meant to carry.

### Excel definition documents (.xlsx)

Outputs a definition document consisting of a table list, a relationship list, and per-table detail sheets (column types, required flags, keys, descriptions).
Besides `PK` and `FK{n}`, the key column shows unique constraints as `UQ{n}` (combined as in `PK/UQ1` or `FK1/UQ2`).
`PK` carries no ordinal, so a composite primary key's own column order is not carried by the document either: a merge import keeps the current diagram's order when the key has the same set of columns, and any other import restores the key in column order.
`n` follows the order the constraints appear in, and **the same number means the same constraint**, so a composite constraint puts the same number on every column it covers (a composite foreign key works the same way).
A logical foreign key is written `LFK{n}` instead of `FK{n}`, and a logical unique constraint `LUQ{n}` instead of `UQ{n}` (numbered in the same sequence as the real ones).

The table list has these columns in order: No., Table Name, Description, Sync, Memo.
The "Sync" column holds `Included` for a table included in sync and `Excluded` for one excluded from sync.
The relationship list has these columns in order: No., Constraint Name, Source Table, Source Column, Target Table, Target Column, Relation, ON DELETE, ON UPDATE, DB constraint, Graph save, Memo.
Relation is written `1:1`, `N:1` (one-to-many) or `N:N` (many-to-many), and ON DELETE and ON UPDATE as `NO ACTION`, `CASCADE`, `SET NULL` or `SET DEFAULT`.
The "DB constraint" column holds `Physical` for a relationship created in the database and `Logical` for a logical one that is not.
The "Graph save" column holds `Included` for a relationship included in graph save and `Excluded` for one excluded from it, and stays empty for many-to-many (the flag has no effect there).
The values of these two columns and of the "Sync" column of the table list are English words whatever the display language.

The Relation, ON DELETE, ON UPDATE, DB constraint and Graph save columns of the relationship list and the Sync column of the table list carry data validation lists with only the values the import reads.
A value outside the list cannot be entered, and an empty cell can.
The Required column of each detail sheet carries a list with the required mark of the output language (`Yes` in English, `〇` in Japanese).
The import reads any non-empty value as required, so another mark can still be entered after the warning.
The validation reaches the last row of the sheet, so it keeps working on rows you add.
The Relation column is formatted as text, because under the General format Excel turns `1:1` into a time.
The table list, the relationship list and the detail sheets carry an autofilter from the header row.
For importing a sorted workbook, see [importing Excel definition documents](#excel-definition-documents-xlsx).

Another application that saves the workbook again can drop what QuickER embedded, such as the data validation, the format version and the target DBMS.
A document that has lost the format version cannot be imported, so when you edit a workbook you plan to import in another application, check that it still imports after saving.

The relationship list keeps one row per relationship: a composite foreign key lists its columns comma-separated in the referencing and referenced column cells, in declaration order (`TenantRef, RegionRef` / `TenantId, RegionCode`).
Re-importing splits them back into column pairs, and both sides must list the same number of columns.
The target DBMS is embedded in the file, so this document can be turned back into a diagram by re-importing it into QuickER.

Every cell is written as a text value, and QuickER never writes a formula.
A table or column name that begins with `=` therefore stays literal text in the workbook, and Excel does not evaluate it on open.
QuickER has no CSV output at all, but converting a document to CSV yourself needs care.
A spreadsheet opening a CSV *does* read a leading `=`, `+`, `-` or `@` as the start of a formula, so quote such values as you convert.

### HTML definition documents (.html)

Outputs a self-contained single HTML file with no external references and no JavaScript.
It holds the following.

- A sidebar navigation
- An overview (target DBMS, table count, relationship count)
- A table list (including Sync, with the same columns and values as the Excel definition document)
- A relationship list (including ON DELETE / ON UPDATE, DB constraint and Graph save, with the same columns and values as the Excel definition document but no Memo column)
- Per-table details (the key column uses the same labels as the Excel definition document)

It can be viewed with nothing but a browser, which makes it a good handout for non-developer stakeholders.

Fix the diagram and re-export the documents, and they are up to date again.
Build the re-export into your workflow and the state where "only the documentation is stale" becomes much easier to avoid.

### PNG / SVG (images)

Outputs the whole diagram as an image.
Neither format is affected by the on-screen zoom level.

| Item | PNG | SVG |
|---|---|---|
| How it is drawn | Rasterizes the canvas as it is drawn | Drawn directly from the diagram's model |
| Selection state (selection frames and the dimming from relationship highlighting) and grid background | Captured | Not included |
| Size cap | 100 million pixels in total (see below) | None |

Clear the selection before exporting a PNG.
A logical relationship is drawn as a dashed line in both formats and in print.

Very large diagrams are scaled down before they are rasterized.
PNG is capped at 100 million pixels in total (width x height); above that the image is shrunk to fit, keeping its aspect ratio, and the completion dialog reports the full size and the size that was actually saved.
The cap exists because the rasterizer fails outright past its own limit: without it, a large enough diagram cannot be exported at all.
SVG has no such cap, so export SVG when you need the full resolution.

Every name and description the SVG carries is XML-escaped, so nothing written in the diagram can break out of the markup.
Characters XML does not allow in content (control characters such as a line break pasted from Word) are written as a space, so the file always opens.

### Print / PDF

"Print" on the toolbar (Ctrl+P) opens the print options dialog.

- **Diagram Title**: the title printed in the header
- **Print size**: "Scale to fit one page" (default) / "Print at actual size" (match the paper size to the diagram's real size; good for PDF output)
- **Print the timestamp in the header**: on by default. It is written as `yyyy/MM/dd HH:mm` in the Gregorian calendar, whatever the system's regional settings

Choose a PDF printer such as Microsoft Print to PDF and the print becomes a PDF export.

At actual size the paper is the diagram itself, so a large diagram means a large page.
A page is capped at 200 inches on a side (the limit PDF and XPS can handle); above that, QuickER reports the actual size and offers to print the diagram scaled to fit one page instead.
Cancelling prints nothing.
An auto-arranged diagram of 1,000 tables measures 100 x 61 inches, so the cap is reached only by diagrams whose tables are placed far apart.

## Related pages

- [Database round-tripping](database.md): importing from live DBs and diff sync
- [ER diagram editing](er-editor.md): the save format (git-manageable JSON)
