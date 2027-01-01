# Changelog

*English | [日本語](CHANGELOG.ja.md)*

This file records changes that affect QuickER users. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/) (see [CONTRIBUTING.md](CONTRIBUTING.md) for the versioning rules during 0.x and the release procedure).

## [Unreleased]

### Breaking changes

#### Generated code

- **Some MySQL columns generate a different C# type** — `float(p)` with p from 25 to 53 now generates `double` instead of `float`, and `nchar(36)`, `national char(36)` and `character(36)` generate `Guid` instead of `string`. An integer with `zerofill` now generates an unsigned type (`uint` for `int zerofill`), so change the code that uses those properties
- **Columns written as `serial` or with `byte` no longer generate `string`** — PostgreSQL `serial`, `bigserial` and `smallserial` become `int`, `long` and `short`, MySQL `serial` becomes `ulong`, and `varchar(4) byte` becomes `byte[]`. Generated code writes a value to a `serial` column too, so your application decides the value
- **Columns declared with a type alias generate the real C# type instead of `string`** — For example, SQL Server `integer` and `dec`, PostgreSQL `float`, MySQL `int8`, Oracle `DECIMAL(10,2)` and SQLite `dec` become numeric types, SQLite `binary varying` becomes `byte[]`, and MySQL `national character(36)` becomes `Guid`. The type changes when you regenerate, so change the code that uses those properties
- **A self-referencing table now also generates a parent reference** — `parent_id` gives the entity and the edit model `Parent`, or `ParentCategory` when `Parent` is taken, so rename any member of your own partial class that has the same name. When the table already uses both names, generation stops with an error, and renaming one of the columns fixes it
- **The runtime classes `GraphSaveOrder` and `RowVersionCollector` are gone, and `EntityGraphSaver` has changed shape** — Regenerated code needs no rewriting. If your own code calls them, use the repository's `SaveAsync` instead (`GraphSavePlan` now decides the write order inside the save)
- **The response of a remote save is now one list, `Rows`, with the outcome of each row** — Regenerate both the server and the client with the new version, and any client built from the OpenAPI document. If your own code creates a `SaveResult`, pass the list of deleted entities as the third constructor argument
- **Six methods of the runtime class `RemoteEntityGraph`, which built and read the response of a save, are gone** — Regenerated code needs no rewriting. If your own code calls them, build the response with `ToResponse` of the new type `RemoteReceivedGraph`, and pass `WriteColumnValues` the names of the columns to leave alone
- **A graph save of the QuickER Repository calls every Before save hook before it writes the first row** — It used to run Before, the write and After row by row. Change a hook that relies on an earlier row of the same save being in the database, or on the Before of a deleted row running ahead of the inserts and updates
- **After save hooks run once every row is written, and `AcceptSaved` has lost `deletionSkipped`** — An After hook that makes room for a row of the same save, or copies the former values of a row, is now refused or has another result, so change it as [the tables](docs/code-generation-saving.md#after-and-the-context) show. `AcceptSaved` no longer counts a row you deleted with your own SQL or repository as deleted, so call `AcceptChanges()` instead
- **A graph save refuses a save hook that changes the primary key of a stored row** — It could write to another row. To give a row another key, delete it and add a new one (a Before hook can still choose the key of a new row; an After hook cannot assign an excluded unbounded binary column either)
- **A graph save refuses a Before hook that takes the mark off a new or updated row whose own Before has yet to run** — To leave a row out, return `Skip` from the Before hook of that row
- **A graph save refuses to both update and delete one row, now also when a save hook sets the mark** — Keep the changes to a row in one instance. A mark set after the save has passed the row still waits for the next save
- **A graph save refuses, before it writes, a new row or a row with a changed foreign key that references a row the same save deletes** — The save could report success although the cascade had deleted the row it wrote. A row that referenced the deleted row before is still left to `ON DELETE`
- **A graph save writes the rows a Before hook adds to an unchanged root, and the marks it sets on one** — The EF Core Repository could report success without writing them. The other save hooks are asked about an added row too, and the whole save fails if the row is refused
- **A row stays when the Before hook of the row that takes its unique value takes its deletion mark off** — It used to be deleted all the same. The two values now collide, so the database refuses the save
- **A save hook registered for the base type (`ISaveHook<EntityBase>`) is called for the rows of every table** — You could register one before, but it was never called. If your code still registers one, check that it may run
- **The remote server now answers 400 to an update that carries a value in an excluded unbounded binary column** — An EF Core server used to drop the value and answer 200, and the QuickER version answered 500. In a hand-written client, omit the column or send null or empty, and write the value through the binary endpoint of the column
- **The runtime's `ILocalRowStore` has two more methods** — If you implement it yourself, add `FindStoredKeyAsync` and `FindRowNumberNameAsync`. Code that calls `ReferenceChecker.CheckAsync` directly, or the `UniquenessChecker.CheckAsync` overload that takes `nullValuesCollide`, can now pass only types that derive from `EntityBaseCore` and have a parameterless constructor
- **Removing a row from a collection that only shows it (a selection, a filtered list) no longer deletes it when you save the parent** — It is deleted only when you save the collection you removed it from. If you relied on the parent's save, remove the row from the parent's collection or call its `RemoveFromParent()`.
- **A row deleted by a save no longer returns to the database, nor do the rows below it, when you save another collection that holds them** — They stay `Removed` in the other one (the rows below used to be `Added`). To save them again, add the deleted row back to a parent's collection, which inserts it with the rows below it.
- **`AcceptChanges()` of an edit model now throws while a deletion has not been built for a save** — It used to forget the deletion and leave the row in the database. When you save with your own SQL, build with `CreateEntity(editModel, includeRemoved: true)` first; to empty a selection, call `Clear()`.
- **An edit model row whose deletion was saved now stays `Removed` after you accept the save** — It used to go back to `Added` or `Unchanged`. To insert it again, add it back to a parent's collection; on a root or a one-to-one child, call `MarkAdded()`.
- **Dropping a new parent now also deletes the saved rows you moved under it** — The save that includes the old parent deletes them; they used to stay in the database. To keep a row, move it back to its old parent first (see [when a row stays, and when the save is refused](docs/code-generation-saving.md#dropping-the-parent-a-row-moved-to)).
- **Marking an edit model row that you took out of its collection now does nothing** — Call `MarkRemoved()`, `MarkAdded()` or `MarkUnchanged()` after you put the row into a collection. A new row you marked for deletion and took out is silently not inserted when you call `MarkAdded()` before you add it elsewhere; call it afterwards.
- **A mark you set on a row that another collection still shows now stays when you put the row back** — The next save deletes a row marked with `MarkRemoved()` (it used to stay) and refuses one whose state does not match the database, such as a stored row marked with `MarkAdded()`. To keep a row, call `MarkUnchanged()` after you put it back; set `RowState = RowState.Updated` on an edited row, and call `MarkAdded()` on a new one.
- **A save now refuses a moved edit model row that still has its old foreign key, in whatever order you moved it** — A moved row becomes `Updated`, and moving it back before you change its foreign key restores its state. A move that emptied the old collection first, or one between two collections of the same parent, used to succeed without writing anything.
- **The runtime property `EditModelBaseCore.Owner` can only be read now** — Code that assigned it should `Add` the row to that collection instead.
- **A time of 24 hours or more without its days, such as `30:10:00`, is now refused** — It used to be read as 30 days and 10 hours; write `1.06:10:00`. This covers a value object's `TryCreateFrom`, the edit model's input fields and SQLite columns, so reading a row stored in SQLite in this form throws an exception until you correct it
- **A date and time without an offset in a SQLite `DateTimeOffset` column is now read as UTC** — The QuickER Repository and raw SQL used to give it the offset of the PC's time zone. Values written by SQL such as `CURRENT_TIMESTAMP` are affected, and values that two-way sync has already sent to the server are not corrected, so check them
- **A named query's result type can no longer be a word the generated namespaces use** — Rename a result type called `EntityFrameworkCore`, `InMemory`, `Repositories`, `SqlServer`, `Sqlite` or `Sync`, even if your output compiled with it. A type name that clashes with a namespace of your own stops generation only when the output could not compile
- **A large binary that is a computed column no longer gets methods that write it** — With unbounded binary columns excluded, `Write{Column}Async` and the HTTP `PUT` and `DELETE` are gone, and two-way sync with `IncludeUnboundedBinary` no longer carries the column. The database never accepted a value there, so remove the calls from your code ([details](docs/code-generation-columns.md))

#### DB sync & DDL

- **"DB Schema Sync" on SQL Server and PostgreSQL now always creates a table without a schema in `dbo` or `public`** — It used to go to the default schema of the connecting user. You need permission to create tables in `dbo` or `public`, which ordinary users do not have by default in a database created on PostgreSQL 15 or later (DDL generation is unchanged)
- **A column's data type is now a one-word name or a built-in name, with arguments and a fixed set of endings** — On dialects other than SQLite, a diagram with types such as `int COMMENT note`, `point SRID 4326` or Oracle's `REF type` cannot generate DDL or sync until you rewrite them. See [What a data type may contain](docs/database.md#what-a-data-type-may-contain)
- **"DB Schema Sync" no longer leaves out changes that the database refuses** — Additions such as a foreign key whose two ends have types that do not match are unselected at first, and the dialog says that the sync will stop if you select them. If you run it anyway on MySQL or Oracle, changes made before it stops can stay applied
- **The "DB Schema Sync" confirmation no longer warns about foreign keys that might be refused** — This covers foreign keys to columns that match no primary key or unique constraint, changing or dropping a key that a foreign key uses, and `SET DEFAULT` on SQL Server. A refused sync stops: SQL Server, PostgreSQL and SQLite undo everything, and on MySQL and Oracle you can restore the removed constraints from a list
- **"DB Schema Sync" on SQLite now stops on columns and foreign keys that do not fit the database, instead of leaving them out** — These are columns with a type that a `STRICT` table refuses, and foreign keys to a key whose collation cannot be checked. It used to name them and apply the other changes; now the whole sync is undone

#### Diagram editing

- **A name you cannot use is refused as you enter it** — Whatever the target DB and generation settings are, the properties panel, AI chat and MCP refuse a name longer than 63 bytes (21 characters in Japanese) and a name C# generation refuses, such as `row_state` ([list of refused names](docs/er-editor.md#names-the-diagram-refuses)). Imported names and names in saved diagrams keep working

### Added

#### Generated code

- **A named query can load the parent of a self-referencing table** — Pick the parent under "Include" in the query definition dialog, or give `end` = `parent` in `includes` of the MCP `set_query`. An `includes` entry without `end` still loads the children
- **The exception now gives you the rows a graph save refused** — The `Rows` of the new `SaveRefusedException`, which derives from `InvalidOperationException`, holds the rows its message names. Over the remote services, too, you get the reason of the server and your own rows
- **Generation now tells you which PostgreSQL `interval` and array columns can hold values that cannot be read** — Reading a row fails when an `interval` has years or months or an array has two or more dimensions. Columns that keep only years and months and columns such as `integer[][]` get a warning, the others an information diagnostic

#### Code generation dialog

- **The query definition dialog lists the types to choose from and reports a type you cannot use** — For a type the diagram's target DBMS cannot use, it shows the reason and the type to use instead under the field. The C# types in the preview now match the generated code
- **"↑" and "↓" in the query definition dialog move parameters, projection fields and orderings** — The order of the parameters is the order of the generated method's arguments, so update the calling code when you change it

#### Diagram editing

- **The search can replace part of the table and column names it finds** — Press Ctrl+H to replace one match at a time, or pick names from a before-and-after list, where one Undo brings them all back. Schema sync treats a renamed table or column as a drop and an add, and constraint names and query SQL are not rewritten but reported when the old name remains
- **The search can match case** — Turn it on with "Aa" in the search box
- **The left panel lists the tables and relationships on the diagram** — Click a row to select the element and jump to it, and filter by name, description or constraint name. You can also resize the left panel by dragging, and its width and open tab come back on the next launch
- **The properties panel and "DB Schema Sync" show indexes, triggers, CHECK constraints and other settings that exist only in the database** — The diagram file keeps the names and columns a DB import reads, and a sync lists those of the tables it changes before it runs and when it stops partway. Trigger bodies, expressions and default values are not saved, and CHECK constraints are not read from SQLite
- **The right property panel keeps its width on the next launch** — Before, it went back to its original width at every launch
- **You are told when changing a relationship makes names clash so that C# generation would refuse them** — The change goes through, and the clash is shown on the status bar or in the result of the AI chat or MCP tool

#### DB sync & DDL

- **You can save the diff sync SQL to a file without running it** — "Save SQL" in the "DB Schema Sync" dialog shows the tables to be rebuilt and the warnings, then writes the file. A comment at the top holds the same warnings and notes on how to run the script on that dialect
- **"DB Schema Sync" tells you before running which changes will stop the sync** — The dialog lists them under "The sync will stop if you run it as it is", with the reason and the other changes that would make them go through. See [Changes the database does not accept](docs/database.md#changes-the-database-does-not-accept)
- **When "DB Schema Sync" stops partway on MySQL or Oracle, you can restore the constraints it left dropped** — The failure message lists them, and OK adds them all back. See [Restoring constraints after a sync stops partway](docs/database.md#restoring-constraints-after-a-sync-stops-partway) for what is not restored
- **You can save the SQL that adds back the constraints a sync drops before you run the sync** — Write it with "Save Restore SQL", and use it when a saved sync script you run by hand stops partway. The button is not shown on SQLite
- **DDL files and saved sync SQL for MySQL start by switching the connection to UTF-8** — With `SET NAMES utf8mb4;` at the top, non-ASCII names, descriptions, `enum` members and expression defaults no longer turn into other characters when the client connects with another encoding

#### AI chat & MCP

- **`set_query` warns about a type the diagram's target DBMS cannot use** — The query is saved, and the response names the place, the reason and the type to use instead. Before, you found out only when code generation stopped with an error
- **The query definition dialog and `set_query` report "Drop if null or empty" on a parameter that is not a string** — You can still save the query. Before, you found out only when code generation skipped the query with a warning

### Changed

#### Generated code

- **`InsertAsync` and `UpdateAsync` of the EF Core repositories empty the row's navigation properties while they write** — They come back when the call ends, even if it fails. A `SaveChangesInterceptor` or a `SaveChanges` override of yours that reads one, such as `order.Customer.Name` for an audit log, now finds it empty, as it already does with `BulkInsertAsync`
- **`RegisterExtraChildren` of an edit model can now be called as soon as the row is put below another one** — The values of the row may not be set yet, so call `AddChild` and `AddChildren` without a condition and return null from the accessor while there is no child
- **When a raw SQL result has two columns with the same name, the first one is used** — Which one was used depended on the database and on whether you read an entity or a projection. Give the columns different names with `AS` to choose one yourself
- **Raw SQL on Oracle fails when a `:name` in the SQL has no property of that name** — Values were bound by position, so `WHERE k = :p0` with `new { id = 1 }` and the quoted `:"name"` happened to work. Use the same name on both sides and leave the marker unquoted
- **The QuickER repositories refuse a string whose excess over a `varchar` or `char` column is full-width spaces, when the column's collation has that character** — On SQL Server, every write but `BulkInsertAsync` dropped the excess without telling you. A column of code page 1252 still stores the value without the excess
- **Raw SQL on SQLite refuses a `ulong` argument beyond the range of `long`** — It was sent as a negative number and silently matched the wrong rows or none. The message gives the two ways to pass such a value
- **Editing the primary key of a saved row on screen is now refused before the save** — `Validate()` returns false, and building the graph to save throws an `InvalidOperationException`. Before, the save overwrote or deleted another row that had the edited key, so to change a key, delete the row and add a new one
- **The in-memory `Write{Column}Async` now refuses a value that breaks a UNIQUE constraint** — When an unbounded binary column is part of a UNIQUE constraint, the write fails as it does on a real database. It used to succeed, so fix any test that writes a duplicate value

#### Diagram editing

- **The search counts each place that matches** — A name that contains the text twice now gives two matches, and the candidates show the matched part in bold
- **"Tree" auto-arrange now puts parent tables above their children** — Where relationships form a cycle, one line points the other way, and tables with no relationships come last. Running it on an existing diagram gives a different arrangement from before, and relationship lines may cross more often
- **Renaming a column tells you when query conditions still had that name from a column that no longer exists** — Those conditions refer to the renamed column from then on, and the new name is accepted. Replacing names from the search reports it too
- **The UI and error messages now call the tables on a diagram "tables"** — "Entity" remains the name of the generated C# classes. The MCP tool `list_queries` lists queries whose table is not on the diagram under `(unknown table)`

#### DB sync & DDL

- **On MySQL and Oracle, "DB Schema Sync" now names every constraint it removes before you run it** — Any of them may stay removed if the sync stops partway, so "Save SQL" shows the same list and tells you to save the restore script too. The separate notes about statements that existing rows or a length limit might refuse are gone
- **DDL and sync for SQLite now write a type of two or more words in double quotes** — The type text that the database keeps is the same
- **"DB Schema Sync" can create a foreign key whose two ends have different types when the database accepts them** — Decimals with different digits on PostgreSQL and Oracle, for example. On MySQL, a stored generated column can also be put in the primary key
- **A foreign key that may refuse rows with the same value as the parent is no longer selected at first** — For example, `CHAR` or `NCHAR` of different lengths on Oracle, and `binary` of different lengths on MySQL. The diff list shows the reason, and selecting the addition creates the foreign key

#### AI chat & mock generation

- **Three of the suggested AI models move to a newer generation** — OpenAI and Codex list `gpt-6.3-astra`, and Claude with an API key lists `claude-opus-5-6` and `claude-sonnet-5-6` (the default). You can still type the name of a model that left the list, and a model you saved for Codex stays as it is
- **Some of the new models come with conditions set by their providers** — `gpt-6.3-astra` in the Codex CLI signed in with ChatGPT needs CLI version 0.177.1 or later. `claude-opus-5-6` requires 30-day data retention, unless your organization is eligible to use it with zero data retention, and the API returns an error for a request that doesn't meet this
- **AI chat and MCP can now select every relationship without a name, and the results show the names to use next** — The summary gives a name to select logical and many-to-many relationships and those without column pairs. When removing or changing one hands its name over to another relationship, the result says so.
- **AI chat and MCP now reject column pairs for a many-to-many relationship** — Until now, the call reported success and changed nothing.
- **AI chat and MCP no longer silently drop the SQL or the nullability settings of a named query when only part of it is changed** — `set_query` keeps the implementation and the SQL you omit, and names the other items it removed. `list_queries` now shows every item you can write back, and returns the SQL itself when you give it `table_name` and `query_name`.
- **The screen design document is now updated automatically only while `README.md` is exactly what QuickER last wrote** — "Export Design Doc" asks before replacing one you edited or put there yourself. A `README.md` written by version 0.10.0 or earlier is no longer updated automatically either, so click "Export Design Doc" once to start the updates again
- **The output folder of a mock project must now be a full path** — With a relative path, QuickER shows the reason before it starts. Before, generation ran and always failed at the end
- **Regenerating a mock project in the same output folder now asks you, before it starts, about files added or changed since the previous run** — If you cancel, neither the AI nor the build runs. For a folder made with an earlier version, you are asked once about the files in it more broadly
- **The confirmation before a mock project's verification build now also lists folder links that were already there** — With Codex and Copilot, it appears every time the output folder contains a link
- **Generating a mock project now also deletes the project's `obj` and `bin` when it starts** — Before, that happened only right before the final build
- **Generating a mock project no longer runs the Copilot hooks kept in the output folder's repository** — The copilot you use in a terminal is not affected

### Fixed

#### Generated code

- **A graph save no longer refuses a save it can write, or writes it in the wrong order** — It happened when rows hand unique values over, when a row is changed and then deleted, with a new row below a deleted one, when an alternate key changes while its references move to another row (QuickER Repository), and when a parent's key is itself filled in. Planning a save of many rows is also faster
- **A graph save no longer refuses a stored row whose foreign key differs from the parent's key only in case or trailing spaces** — The database's collation sees the two as equal. The foreign key keeps its spelling
- **Values a save hook changes are no longer left out of the save** — The columns After changes are written once more before the commit, so a database trigger runs once more too. When Before changes another row and marks it with `MarkUpdated()`, the same save writes that row
- **A graph save of the QuickER Repository no longer takes a trigger that its own deletions fire for a conflict with another user** — It happened when the trigger moved on the version of a row still to be deleted, or deleted that row first. `SaveResult.Count` also counts a row that a cascade of the same save deleted first
- **When a `TransactionScope` rolls back, your rows return to what they were before the save, in the QuickER Repository for SQL Server** — They used to stay as saved, so the next save did not write the changes. A two-way sync inside a scope is refused at its start with an `InvalidOperationException` ([details](docs/code-generation-saving.md#saves-inside-a-transactionscope))
- **A remote save no longer fails with a 500 after it has written the rows** — It happened when one server-side save hook skipped a row that another hook had added. The save now succeeds and tells the number of skipped rows in `SaveResult.UnsentSkippedCount`
- **The row states that a server-side save hook changes in a remote save now reach the client** — A row the hook changed or marked for deletion, and that the save did not write, used to stay marked as unchanged. The values and row versions below a row whose deletion mark the hook took off arrive too, and so does a change to a row the graph holds in two places
- **A graph you change while a remote save waits for its response no longer loses the change or gets values of another row** — A column you changed keeps your value, and its row stays `Updated` for the next save. A row you added or marked for deletion meanwhile waits for the next save too
- **A graph save of the EF Core Repository no longer undoes what an After save hook does to the navigations** — A row After added to a parent's collection used to disappear from the graph after the save. It now stays, and the next save writes it
- **`AcceptSaved` no longer misreads an entity that changed after the save** — A written row that an After hook or waiting code marked again was accepted as skipped or deleted, and a deleted row whose mark was taken off as kept. The next save then inserted the row twice, failed with a false conflict, or left out a row put back on the screen
- **A failed graph save puts the keys it changed back** — The foreign keys it filled are unset again, and the primary key of a stored row that a save hook changed gets its first value back. They used to stay, so saving again was refused or wrote to another row
- **A graph save of the EF Core Repository starts every retry of the execution strategy from the graph you passed** — The primary keys and marks a save hook had changed and the rows it had added in the attempt before used to stay, so the retry could write to another row or add a row twice
- **`ExecuteDeleteAsync` with `cascadeDelete: true` deletes exactly the rows the conditions matched at the start** — When a database trigger rewrote a column of the condition as the descendants were deleted, the QuickER Repository could delete the descendants and leave the parent
- **A remote save on an EF Core server no longer refuses a row deleted during the save with `NotFound` when `InsertWhenUpdateMissing` is set** — It happened to rows with only a unique column and an excluded unbounded binary column to write. The row is inserted, as the QuickER repositories do.
- **The EF Core repositories can change a unique value that the row itself refers to** — In a self-referencing table whose foreign key refers to a unique column, a row pointing at itself was refused by the foreign key when that value changed. It is now saved, as the QuickER repositories do
- **A remote insert, update or check no longer sends the row's children** — The server never read them, and a row that holds itself among its children sent a `null` element that did not match the OpenAPI document. `SaveAsync` still sends the children
- **Saving a row that sits below itself in a self-referencing table no longer crashes the process** — Linking the rows of one `GetAllAsync` by their parent column gives such a graph, and `MarkAdded(includeChildren: true)` crashed on it as well. A changed row reached through two paths is still refused with an `InvalidOperationException`
- **Columns and child tables named like a base class member of the generated code now work** — names such as `is_added`, `display_name` or `errors` caused build warnings or errors, runtime exceptions, a misread row state, or a column the EF Core version did not save. The property names stay the same
- **Tables named `applied_entity`, `saved_changes` and the like now compile without errors or warnings** — the entity class shared its name with an internal member of the generated code, or the `DbSet` shared its name with a `DbContext` member
- **Edit models of a self-referencing table no longer crash the process when a row sits below itself** — A load does not show the row again below itself, and putting a row below itself throws an `InvalidOperationException`. To swap a parent and a child, load all the rows into one collection and change their foreign keys
- **Edit models no longer miss the parent of a parent after an `Include` of two or more levels** — When the same parent arrived both with and without its own parent, only the one that came first was used
- **The default in-memory registration no longer throws at startup when a string primary key narrower than 36 characters gets generated GUIDs** — The sample keys are now short strings that fit the column. The same goes for sample strings of columns of different lengths that share one value object
- **Raw SQL on Oracle binds its arguments by name** — Arguments in a different order from the SQL gave wrong answers without an error, and an argument the SQL did not use was refused. A collection in `IN (:ids)` now expands as well
- **Raw SQL accepts a `null` `byte[]` on SQL Server and a property redeclared with `new`** — The first was sent as text and refused, and the second was sent twice or left empty in a projection
- **The SQLite repositories read `ulong` and long `decimal` columns alike in every method** — An entity with a `ulong` beyond the range of `long` could not be read, and some methods rounded a `decimal` to 15 digits while `GetByIdAsync` did not
- **The QuickER repositories keep the characters of a `varchar`, `char` or `text` column whose collation differs from the SQL Server database's** — All but `BulkInsertAsync` stored `日本` as `??`. A row whose key is stored as `??` is no longer found by the original text, so correct such keys, and declare the column as `nvarchar` if it has to hold characters outside its code page
- **A condition of a QuickER repository can call `Contains` on a captured array in a part that reads no column** — `x => roles.Contains(role) && x.Id > 1` threw an exception when compiled with C# 14, and so did other calls that take a span, and `EF.Parameter`
- **An edit model row moved to another parent is no longer deleted by the next save** — Taking it out of its collection and adding it to another parent's collection is saved as a move. Change the foreign key column to the new parent's key as well (a save that still holds the old key is refused before anything is written)
- **A later operation no longer cancels the deletion of an edit model row you removed from a collection** — Calling `MarkUnchanged()` or `MarkAdded()` on the removed row, or loading it with `ApplyToEditModel`, made the next save leave the row in the database (loading another row's entity into it now throws). A row removed during a row edit also gets its earlier state back when you cancel the edit and add it back
- **An edit model row moved below a deleted parent is no longer inserted after you accept the save** — When you moved it between saving and accepting the parent's deletion, the next save failed with a duplicate primary key
- **Saving edit models one row at a time no longer loses the pending deletion of another row** — When a new row waiting for its save was removed on screen and the save of a different row was accepted first, the removed row could stay in the database
- **`MarkAdded()` on a root or a one-to-one child whose deletion was saved now inserts the rows below it too** — Before, those rows were not inserted. When the deletion was saved during a row edit, a later `CancelEdit` no longer puts the deleted row back to its saved state
- **New rows below a dropped new row are no longer inserted when you save another collection** — The save used to fail on the foreign key or, without one in the database, leave rows that point to a missing parent
- **Saving a deleted root again no longer deletes a row inserted with the same key since** — The save after the acceptance used to delete that row
- **A root or a one-to-one child whose deletion a hook skipped is no longer accepted as deleted** — It stays `Removed`, and the next save tries the deletion again
- **An edit that changes only the offset of a `DateTimeOffset` column is now saved** — Both values are the same instant, so the edit was dropped as no change
- **Loading a new parent and child without keys that refer to each other into edit models no longer crashes the process** — The same parent shares one edit model even without a key
- **A remote server on EF Core now saves the value a save hook puts into an excluded unbounded binary column of an updated row** — The value used to be dropped while the save reported success. Assigning null or empty still keeps the stored value
- **A remote download the server cuts short is no longer taken for a complete one** — When middleware on the server replaced `RequestAborted` with a token of its own, the client could receive part of the data as if it were all of it
- **Generated code now compiles when a column, table or relationship takes the name of a .NET type** — Names such as `convert` and `array` for a column or a parent table, and `guids` and `date_times` for a table in two-way sync, broke the build although generation reported no errors. Property names stay the same
- **Generated code now compiles when two tables would give the same EF Core `DbSet` name** — With `movie` and `movies`, one gets another name such as `MovieEntitySet`, and a warning tells you. The same applies to a table whose name matches a member of `QuickErDbContext`
- **An edit model now compiles when its parent table is named `get_display_name`** — As with a column of that name, the display name support is left out and a warning tells you
- **A table with a Boolean primary key now works in two-way sync** — The generated code did not compile although generation reported no errors
- **Generation now stops with an error when two-way sync cannot use the type of a primary key** — This applies to PostgreSQL arrays, `inet` and `cidr`. Until now, it wrote code that did not compile
- **Code generation no longer refuses tables named `sqlite`, `sql_server`, `in_memory`, `sync_binary` and the like** — It took them for clashes with runtime types, but they compile in every output layout. The code generation guide has a table of the names it still refuses
- **Generated code now compiles with `System` or `Microsoft` in the middle of its namespace** — `MyApp.System.Domain` is an example. The same applies to a named query whose result type is called `System` or `Microsoft`
- **Generated code now compiles for a named query with a parameter `clone`, or one such as `Code` in a condition on the column `code`** — The second failed with value objects when the parameter had a type of its own and "Drop if null or empty" was on. The unusable result type names `_` and `notnull` are now reported as errors
- **On SQLite, the binary of a table with a column named `rowid`, `oid`, or `_rowid_` is no longer mistaken for another row's** — `Read{Column}Async` and `Write{Column}Async` could take the value of that column for the row number, and read or write a different row
- **On SQLite, `Write{Column}Async` no longer always fails on some columns and tables** — These are columns with a UNIQUE constraint, an index, or a foreign key, tables with a generated column, and `WITHOUT ROWID` tables. On them, a write loads the whole value into memory
- **Two-way sync no longer loses unsent edits in a table that has a column named `rowid` or the like on the device** — When a sync added rows, the edit of another row was overwritten with the server's old value in a table without a row version, and became a false conflict in a table with one
- **Two-way sync can now add rows to a `WITHOUT ROWID` table on the device** — It used to stop with `no such column: rowid`
- **`Clone()` no longer changes the value of a `cidr` column to `0.0.0.0/0`** — It threw an exception for an `inet` column, and neither type could travel through a remote service or `ToJson`. Both now travel as text, such as `"10.0.0.0/8"`
- **A value object for a `cidr` column can now be created from text** — `TryCreateFrom` always failed, and a value stored in a SQLite `cidr` column could not be read. `10.0.0.1/8`, which has a bit set outside the network, is refused
- **`TryCreateFrom` can now create a `DateTimeOffset` value object from a spreadsheet's date cell** — The offset is 0 for a value of `DateTimeKind.Utc`, and that of the time zone of the PC running the code for any other
- **A value object no longer refuses valid values when the column has more decimal places than digits, such as `numeric(2,4)`** — It used to refuse every value, 0 included. The in-memory sample values and the range in the OpenAPI description now fit the column too
- **Split output now compiles when a named query's result type has the name of a .NET type, such as `Version`** — The same applies to the OpenAPI file of a diagram whose column `json` gives the value object `JsonValue`. Split and layered output failed to compile although generation reported no error
- **The edit model now compiles for a diagram such as a table `bindings` with a column `entity`** — The input property `BindingEntity` had the same name as the entity type. Property names do not change
- **The uniqueness and reference pre-checks now check an unbounded binary column that was not fetched by its stored value** — They used to compare an empty value, and missed duplicates and references. Validating a list of edit models no longer reports values that were not fetched as duplicates of each other either
- **Two-way sync now downloads every row of a table whose primary key has a collation other than the SQL Server database's** — In a table with no row version and a `varchar` or `char` key, a sync could stop, miss rows or keep reading the same row. The next sync brings the missing rows
- **Two-way sync with `IncludeUnboundedBinary` no longer fails to upload a table that has a large binary as a computed column** — It tried to write the computed column, and the database refused it every time
- **The EF Core Repository no longer deletes child rows through ON DELETE CASCADE on a logical foreign key** — A save that deleted a parent row also deleted the child rows you passed with it, although the database has no such foreign key. The foreign key of a table created by `EnsureCreated` also becomes NO ACTION
- **`WriteBinaryColumnAsync` in an in-memory save hook now writes when the key is another numeric type** — Passing a `long` for an `int` primary key wrote nothing and returned `false`. A key of another kind, such as a string, is refused with an `ArgumentException`
- **A row read together with a large binary that is a computed column can now be updated** — Saving a row read with `WithUnboundedBinary` was refused because the excluded column had a value

#### Diagram editing

- **Replacing the diagram while you are adding a relationship no longer leaves you in that mode** — It happened when a new diagram, an import, opening a file or an automatic reload replaced the diagram before you picked the first table
- **Dialogs such as the crash report now open in front of the window you are using** — While you used a window such as AI mock generation, they could open behind it
- **A diagram saved after deleting a column you had picked for a new column pair can be opened again** — The deleted column is now cleared from the unfinished pair, so no pair refers to a column that is not in the diagram
- **Editing column pairs no longer fails with an error next to an unnamed logical relationship with the same pairs** — It happened while QuickER was refusing the edit. The status bar now shows the reason
- **Diagram display and panel settings you did not change are no longer overwritten** — Before, they could go back to the defaults when the settings could not be read, or to the values from before you changed them in another open QuickER. Automatic saving now writes only the settings you changed

#### DB sync & DDL

- **Words in a column's data type can no longer slip into the DDL as a constraint or a default** — Types such as `int REFERENCES[]`, or ones that start with `CHECK` or `DEFAULT`, are now refused. On SQLite, a column whose type was written as `REFERENCES p` got a foreign key that is not in the diagram
- **A nullable `serial` column can be created on PostgreSQL** — DDL and sync wrote `serial NULL`, which is a syntax error. A `serial` column marked as numbered by the database also no longer gets a comment whose advice PostgreSQL refuses
- **A `serial` column now converts to an integer column of another DBMS** — The confirmation of the switch and `quicker ddl` name the columns that lose their automatic numbering. They used to stay behind as types that could not be converted
- **"DB Schema Sync" on SQLite no longer rolls back because of some collations registered outside the database** — Collations written in a primary key or unique constraint now count too, and changes that cannot be made are left out
- **"DB Schema Sync" on SQLite no longer applies a change that removes the key a foreign key refers to without an error** — This happened in a table that already had a foreign key SQLite could not check. The whole sync is now undone, and the foreign key is named
- **On PostgreSQL, a column whose type is in another schema no longer stops DDL generation and sync** — A type that the import reads as `sales.status` is now written as it is. Until now, one such column made QuickER refuse the whole output
- **Type aliases and shortened spellings no longer show up as a difference after every sync** — Spellings the database rewrites, such as SQL Server `integer`, PostgreSQL `timestamp(7)`, MySQL `int(11)` and Oracle `VARCHAR(50)`, now compare equal to the imported type. Code generation, importing C# code and dialect switching read an alias as the same type too
- **A sync that changes a column to a type alias keeps the collation and no longer fails** — SQL Server and PostgreSQL keep the collation for spellings such as `national character varying`. MySQL also keeps the current character set when a column changes to `nvarchar` and similar spellings
- **"DB Schema Sync" for Oracle shows the name of the service it connects to** — With a `ServiceName` written in the connection profile file, the confirmation before running and the top of the saved SQL showed a different name
- **Constraint names that differ only in letter case are now different names on PostgreSQL and Oracle** — Sync used to leave out constraints and tables that the database accepts, and DDL generation could refuse them. The diff also no longer mixes up `UQ_A` and `uq_a` on the same table
- **Schema sync no longer fails partway without notice when a primary key, or another constraint the diagram does not show, already has the name of a constraint it adds** — The addition is unselected at first, and the diff list shows the constraint and the table that has it. Disabled constraints and foreign keys to tables that are not imported are compared too
- **Two constraints with the same name in a diagram are now reported before the database refuses them** — DDL generation stops and names the constraints and their tables, and schema sync tells you before running that it will stop. Before, only default primary key names were compared with each other, and other clashes failed partway
- **Renaming a foreign key in a schema sync no longer loses it without notice** — When a name clash or a type mismatch keeps the new foreign key from being created, the dialog tells you before running that the sync will stop. Before, only the new one was left out, and the old one was still dropped
- **Moving a unique constraint to other columns, or swapping its columns with the primary key, no longer loses uniqueness without notice in a schema sync** — When the replacement cannot be created, the current one stays, or the dialog tells you before running that the sync will stop. Before, only the new one was left out, and the old one was still dropped or changed
- **Oracle columns such as `UROWID(100)` are imported with their length** — The length used to be dropped, so the column showed up as a difference after every sync. A diagram imported with an earlier version now shows the length as a difference, so import it again or write the length in the diagram
- **On MySQL, column changes no longer damage defaults, expressions and members that the database returns wrongly** — Changing only the description or order could turn an emoji in a default into `?` or garble a non-ASCII generated column. Emoji in `enum` and `set` members cannot be read back, so such changes are left out and named, and import warns too
- **On MySQL, changing a column to `datetime(3)` or to `varchar(30) CHARACTER SET latin1` no longer fails** — A `CURRENT_TIMESTAMP` default now follows the new number of digits, and the old collation is not added to a type that names its own character set
- **On MySQL, dropping or re-creating a foreign key no longer fails on an index another foreign key uses** — The sync stopped with error 1061 or 1553 and the dropped foreign key stayed missing. The index is now renamed when it is still needed
- **On MySQL, a foreign key from a table in another database refers to the table in the connected database** — When only the child table's name had a database name, DDL and sync failed or pointed the key at a table with the same name in the other database
- **On Oracle, changing only whether a LOB column allows NULL no longer fails** — The sync wrote the type as well, which Oracle refuses for `CLOB`, `NCLOB` and `BLOB` columns, and the changes before it stayed applied
- **On Oracle, two foreign keys with the same columns and referenced table no longer stop a sync partway without notice** — An addition that matches a foreign key in the database is unselected at first. When the diagram has two, the dialog tells you before running that the sync will stop
- **On MySQL and Oracle, a sync no longer stops because a drop you selected came too late** — A key or column change that the sync moves to the front now takes the foreign key drops it needs with it
- **On MySQL and Oracle, when a constraint the diagram does not show stops a schema sync, the foreign keys and other constraints dropped before it can be restored** — This covers the disabled constraints of Oracle and the foreign keys of tables in another schema or database. The refusal is not announced before the sync runs, so drop that constraint first and then sync
- **On MySQL with foreign key checks turned off (`foreign_key_checks`), schema sync no longer breaks the foreign keys of another database** — Dropping a table, or changing the type of a column, that such a foreign key refers to is refused and stops the sync. The sync script turns the checks on only around those statements, then restores the previous value
- **A column without a data type is now reported before the database refuses it** — Except on SQLite, DDL generation names the columns and stops, and schema sync leaves out only the change to that column, or the new table that has it, and names it in the confirmation
- **On MySQL, a sync that adds a `NOT NULL` `timestamp` column now tells you what existing rows get** — By default they get `0000-00-00 00:00:00` without an error. The confirmation names the column and how to avoid this
- **You are told about a table or column with a blank name before the database refuses it** — Except on SQLite, DDL generation and "DB Schema Sync" stop and name the place. The database used to refuse it partway, and on MySQL and Oracle a foreign key dropped before that could stay dropped
- **Dropping a computed column together with the column its expression uses no longer fails** — Every database but SQLite refused it, so the sync now drops the computed column first. On MySQL and Oracle, a foreign key dropped before that could stay dropped
- **On MySQL, adding a column such as an `enum` with an emoji in a member to the primary key no longer fails** — An emoji in an `enum` or `set` member, or a default expression of the form `concat(_latin1 x'E9')`, made MySQL refuse the sync partway and could leave the table without a primary key. The members and the default now stay as they are
- **On MySQL, a sync that creates a table no longer turns an emoji in an `enum` or `set` member into `?`** — Writing the description of such a column after creating the table changed the member. That description is now left out, and the confirmation names it
- **On MySQL, a unique constraint that an `AUTO_INCREMENT` column needs no longer keeps showing up as a difference** — Selecting the drop, for a `serial` column for example, always failed with error 1075. Dropping the constraint together with the column now works
- **Schema sync no longer changes a table of the same name in the connecting user's default schema** — On SQL Server and PostgreSQL, the sync SQL now writes `dbo` or `public`. On SQL Server, syncing descriptions is no longer refused in this case either
- **A table written as `dbo.Orders` or `public.orders` in the diagram is compared with the same table in the database** — It used to show up as one table to add and another to drop. When the diagram also has the table without the schema, schema sync names the two and refuses the diagram
- **On SQL Server, when the schemas `DBO` and `dbo` both have a table of the same name, the one in `dbo` is now always imported** — This happens only in a case-sensitive database. The sort order used to keep the table in `DBO`, and schema sync could then try to create the `dbo` table that already exists
- **Importing a database again no longer removes what only the diagram holds** — Many-to-many relationships, relationships without column pairs, one-to-one relationships based on a logical unique constraint, and descriptions and constraint names on SQLite now stay. The confirmation names each relationship removed because its table or column is gone
- **A change you deselect in "DB Schema Sync" is no longer selected again when the diff is refreshed** — It stays deselected until you close the dialog. The selection cannot be changed while a diff or a sync is running
- **"DB Schema Sync" no longer renames a primary key to `PK_{table}`** — On SQL Server, PostgreSQL and Oracle, a sync that drops and adds a primary key now uses its original name. When a change gives that name to another constraint in the same sync, the dialog tells you before running that the sync will stop
- **On SQL Server, sync SQL no longer stops at a foreign key that is already gone** — When another schema had a foreign key of the same name, the SQL stopped if you ran a saved script again or someone else had dropped the foreign key first
- **The "DB Schema Sync" confirmation now names the tables and columns to drop** — A sync that rebuilds tables on SQLite did not say that it also included drops or type changes. When every selected change is left out and there is no SQL to run, the dialog now shows the reasons

#### Import and export

- **Tables, relationships and columns below a row with an empty name in an Excel definition document no longer disappear silently** — The import now refuses a workbook with values left in or below such a row, and names the sheet and the row. To remove a row, delete the whole row

#### Diagram files

- **You can overwrite a file in a folder where you cannot change file permissions** — Saving was refused in places such as a shared folder that grants only the Modify permission. If the original file is lost partway through a save, QuickER keeps the new contents in a temporary file and tells you where it is

#### AI chat & mock generation

- **OpenAI with an API key now uses the Responses API** — This follows OpenAI's documentation, which requires the Responses API for tool calls with suggested models such as the default `gpt-6.2-sol`. Requests ask OpenAI not to store the conversation
- **OpenAI with an API key now shows refusals and failures in the middle of a response** — Before, a refusal could look like an empty answer, and a response that was cut off could look like a success. Tool calls from a response that was cut off are not run
- **Local LLM connections now report a failure when a response is cut off or the server returns an error partway through** — Before, these looked like a success, and QuickER could change the diagram using incomplete arguments. If your server does not send a finish reason (`finish_reason`), conversations that used to work now fail
- **Claude with an API key and local LLMs no longer run tools from a response that was stopped partway through, for example by a content filter** — Before, a tool could run with incomplete arguments. The response now fails and shows the stop reason
- **With an API key, you can continue a conversation after a message is refused** — Before, once you sent something the model could not read, such as an image, every later message failed too. A message that got no reply is no longer kept in the conversation, so send it again to continue
- **Local LLM connections now wait for a response without a time limit** — Before, a request failed when nothing arrived for 100 seconds. To stop waiting, interrupt the response (a failed request is also no longer sent again automatically)
- **With a local LLM, you can continue a conversation after an interrupted or empty response** — Before, the next message failed on models that refuse an empty response or two user messages in a row
- **OpenAI with an API key and local LLM connections now report a connection failure when the server cannot be reached** — Before, the message said "unexpected error"
- **AI mock generation no longer overwrites a screen HTML file or a `style.css` you put in the folder yourself** — The AI's save is refused, and the AI is told why. Before, your file was replaced without asking
- **AI mock generation no longer silently loses the shared CSS or a screen's description** — A save with missing content is refused, and a description the AI omits is kept. When omitting the transitions removes declared ones, the AI is told
- **When you continue a mock, the AI no longer redoes screens or the shared CSS without knowing what is already there** — It can now read the shared CSS, and after a first turn that was cut off, the conversation continues from what was saved
- **In the single HTML file, links such as `Detail.html?id=1` and scripts written outside the body, such as in `<head>`, now work** — When scripts of several screens declare the same name and behave differently, the export lists the names and screens
- **Interrupting Claude with an API key now works right away even while no data is arriving** — Before, the response kept waiting until more data arrived or the request timed out, and could end with a failure message instead of as an interruption
- **AI connection settings you did not change are no longer overwritten** — Before, they could go back to the defaults when the settings could not be read, or to the values from before you changed them in the other AI window. Closing a window now writes only what you changed, so if you changed nothing, no failure is shown even where the file cannot be written
- **An API key is no longer saved as the key of a different provider** — This happened when saving failed and you then switched the provider. Clearing "Save" also deletes only the key of the provider selected at that moment
- **If you clear the Codex model and close the window, it is still empty the next time** — Before, it went back to the default model. When it is empty, the model in the Codex CLI's own configuration is used
- **The saved Codex provider no longer changes to `openai` when `config.toml` cannot be read** — Before, closing the window in that state lost the provider you had chosen
- **A response no longer ends as a failure while Codex is reconnecting** — The reconnection notice goes to the status text and the response continues. The late end of a previous response no longer ends the next one either
- **Pasting into the message box now inserts the text when you copied both text and an image** — Before, the image was attached
- **Generating a mock project now runs to the end with the connection settings it started with** — Before, changing the model or API key while it ran sent the rest with the new settings. Your changes are used from the next generation, and the settings in the "API Key" tab cannot be changed while a response is in progress

## [0.10.0] - 2026-12-21

Highlights of this release:

- QuickER and EF Core repositories can write to SQL Server tables that have triggers
- Edit models can hold view-only items, and entities and edit models share a columns interface `I{Name}Columns`
- MCP and built-in chat tools change an existing relationship without recreating it, and diagram edits name the named query includes they break
- Check "Breaking changes" before upgrading. Each entry there says what to change

### Breaking changes

#### Generated code

- **The runtime methods `RowVersionConcurrency.UpdateSql`, `GraphSaveOrder.For` and `UnboundedBinaryColumns.PreserveUnset` have changed shape** — Regenerated code needs no rewriting. If your own code calls them, pass `inOwnTransaction` to `UpdateSql` to say whether the call commits on its own, and pass the stored values of the updated rows (read with `GraphSaveOrder.StoredRowsToRead`) to `For`
- **An edit model collection refuses an instance it already holds** — `Add`, `Insert`, the indexer, `AddRange` and the other ways in throw an `InvalidOperationException` and change nothing when the same instance would sit in two places. Code that added the same row twice must add it once
- **An edit model's `ValidateUniqueAsync` is renamed to `ValidateUniquenessAsync`** — The rename covers the edit model, the `EditModelCollection<T>` extension and `IEditModelRepositoryChecks<TRepository>`, and the old name is not kept. Change your calls to the new name
- **Tables named `sync_binary` or `sync_binaries` now stop generation** — So does a column whose property name equals its table's `I{Name}Columns`, whatever the options. Rename the table or the column

### Added

#### Generated code

- **Edit models can hold view-only items, and their partial properties take less code** — Items without a column, added by the partial hook `CollectViewOnlyColumns`, take part in the required check, `RevertInput` and the row edit, and keep their values across load and save. Setters fit on one line with `SetTextInput` and the like, and `OnPropertyChanged` and `SetProperty` can omit the property name
- **Each table gets a read-only interface `I{Name}Columns`** — When edit models are generated, both the entity and the edit model implement it, so a rule written once against the columns serves the stored row and the screen

#### Diagram editing

- **Diagram edits that break a named query's include now name it** — When removing a relationship, changing its type, changing a primary key or a similar edit leaves an include with no path, the GUI names it on the status bar and the MCP and built-in chat tools name it in the response, per query. The queries are not rewritten

#### AI chat & MCP

- **Tools change a relationship without recreating it and set its referential actions** — `set_relationship_property` changes only the given type, column pairs, referential actions, two flags and constraint name, and in the GUI one Undo reverts it. `add_relationship` takes `on_delete` and `on_update`, and `get_diagram_summary` shows referential actions other than NO ACTION

#### Bidirectional sync

- **Your own triggers on a synced table can tell the engine's writes apart** — The column `applying` of `quicker_sync_state` is 1 only while a sync or refresh applies rows and during `WriteUntrackedAsync`. Add `WHEN (SELECT applying FROM quicker_sync_state) = 0` to fire a trigger for device writes only

### Changed

#### Generated code

- **`BulkInsertAsync` on SQL Server now fires insert triggers** — The table's insert triggers run as they do for `InsertAsync`. A trigger fires once for the whole bulk statement, not once per row

#### Documentation

- **The code generation guide is split into an entry page and seven topic pages, and draws the generated base classes as class diagrams** — The entry page `docs/code-generation.md` leads to the sections that moved to `docs/code-generation-{saving,queries,backends,columns,extending,remote,sync}.md`. Links in the generated API reference and code comments point to the new pages

### Fixed

#### Generated code

- **QuickER and EF Core repositories can write to SQL Server tables that have triggers** — Writes used to be refused with Msg 334, or counted the rows the triggers wrote. If you configure the DbContext without `AddGeneratedEfCoreRepositories`, add `SqlServerRowCountInterceptor` too
- **An edit model's parent reference property raises change notifications** — Loading a different parent into the same edit model left a bound display showing the old parent
- **A graph save writes the row that gives up a unique value before the row that takes it** — When the row that takes the value came first, the QuickER repositories were refused by the database. Every backend now writes the row that gives the value up first, and the Save hooks of the row that takes it fire after those of the other row
- **The in-memory repository keeps what another writer wrote during a save hook** — A save that deletes and adds back a row another writer removed meanwhile writes the new row instead of failing with `NotFound`, and a save without a row version or with `ForceOverwrite` no longer puts columns or blobs written meanwhile back to older values
- **Accepting an edit model save handles rows under a saved deletion and inputs that could not be converted** — Rows removed with `Remove()` under a row whose deletion was saved leave the deletion tracking, and a row that left on acceptance can be inserted again with `MarkAdded()`. An input that could not be converted when the graph was built keeps its text and conversion error after acceptance

#### DB sync & DDL

- **DB sync leaves out or names more changes that would be refused partway or roll the whole sync back** — It leaves out and names primary keys sharing the default name `PK_{table}` on SQL Server, PostgreSQL and Oracle, and SQLite foreign keys to a parent key with a collation registered outside the database. On MySQL and Oracle, with two or more statements presumed refused, the confirmation before the sync names the constraints that could stay dropped
- **SQLite table rebuilds no longer fail when the database has a table named `{table}_quicker_rebuild`** — The temporary table now uses the reserved prefix as `quicker_sync_rebuild_{table}`, and the script first drops one left by a sync script that failed partway

#### AI chat & MCP

- **One Undo reverts a built-in chat `set_unique_constraint` that changes a unique constraint's name or flag together with its column order** — It used to push two history entries, so one Undo left a half-applied shape

## [0.9.0] - 2026-12-16

Highlights of this release:

- Tables can be excluded from sync, a save can require every operation, and edit models check references against the stored values and uniqueness across a collection
- The CLI `quicker ddl` writes DDL to a file, and the same diagram now always gives the same DDL bytes
- Generated code tells apart failures that never reached the server or database, and writes whose answer was lost
- Check "Breaking changes" before upgrading. Each entry there says what to change

### Breaking changes

#### Generated code

- **An edit model's `ValidateUniqueAsync` returns `UniquenessCheckResult` instead of `bool`** — Compare a call that was read as a `bool` with `== UniquenessCheckResult.Unique`, and a negated one with `!= UniquenessCheckResult.Unique`
- **`SaveAsync` takes `SaveOptions` and returns `SaveResult`** — Move the cascade, `insertWhenUpdateMissing` and `mode` arguments to properties of `SaveOptions`, and read the saved count from `Count` on the result
- **A save hook's `BeforeSaveAsync` returns `SaveHookDecision` instead of `bool`** — Replace `true` with `SaveHookDecision.Proceed` and `false` with `SaveHookDecision.Skip(reason)`. The reason is reported in `SaveResult.Skipped`
- **`SyncLocalTrackingGuard` takes a second argument, the tables whose sync triggers it drops** — Code that builds the guard by hand passes the local names of the tables the diagram excludes from sync, or an empty list when there are none. Code that uses `AddGeneratedSyncEngine` needs no change
- **A remote or direct write whose answer was lost throws `WriteOutcomeUnknownException`** — This covers a remote change whose answer did not come back and a SQL Server or EF Core write that lost the answer to its auto-commit statement or COMMIT, so read the row back before trying again. The generated server answers 503 instead of 500 when it cannot use its database
- **An edit model's typed `ParentModel` counts only the parents that own the row in graph save** — An edit model whose only parent relationships are excluded from graph save loses the typed version, so read the untyped `ParentModel`. One with an owning parent and an excluded master reference gets a typed version

#### Import and export

- **Excel definition documents move to format version 3, and workbooks of version 2 or older are refused** — The table list gains a Sync column before Memo. A workbook exported by an earlier version cannot be imported, so export it again from QuickER

### Added

#### Diagram editing

- **A table can be marked as excluded from sync** — The property panel, `set_entity_property` (`exclude_from_sync`), Excel definition documents and C# reverse carry the mark, and DBML and Mermaid report it as dropped. The generated sync code leaves a marked table out and drops the triggers an earlier generation put on it

#### Generated code

- **A save can require every operation** — With `SaveOptions.RequireAllOperations`, a save hook skipping an operation throws `SaveOperationRejectedException` and nothing is written. A remote repository gets it as HTTP 422
- **Edit models check references against the stored values, and an edit model collection checks uniqueness in one call** — `CheckReferencesAsync` asks about the values the row was loaded or saved with, not the edited ones. `ValidateUniqueAsync` on an `EditModelCollection<T>` returns `Unique` only when every row was confirmed with no duplicate
- **A named query parameter can take its type from a column of any table** — Pick a column of another table in the query definition dialog, or pass `source_table` with `source_column` to `set_query`, and the argument gets the generated type of that column, value object included. Removing that column or table names the queries that take their type from it
- **`RemoteConnectivity.IsUnreachable` tells whether a failed call got no answer** — It is `true` when the server or the database could not be reached or did not answer, so an app can fall back to a local database. A sync run reports the inner failure rather than the wrapper
- **A mapper converts edit models into entities for display with their parents** — `CreateDisplayEntity` and `CreateDisplayEntities` set a parent reference where the loaded parent's key matches the row's foreign key. The result is for display only, and saving through `ApplyToEntity` still never writes parent references

#### CLI & MCP

- **`quicker ddl` writes DDL to a `.sql` file** — It writes the same script as the GUI's DDL export and `generate_ddl`, converting column types when the dialect differs from the diagram's. An existing file is overwritten only when its first line is `-- DDL auto-generated by QuickER`; otherwise the command exits with code `2` unless `--force` is given

### Changed

#### Diagram editing

- **The GUI creates a second relationship between the same two tables, and refuses only one with the same column pairs** — Lines between the same two tables run in parallel, and self-references nest as loops

#### Generated code

- **The XML documentation comment of a navigation property describes the table at the other end** — It shows that table's description, or `The {table} table`, with the kind of navigation, and also names the foreign-key column when the table has two or more navigations to the same table

#### Code generation dialog

- **The query definition dialog sorts its list by table name, and "↑" and "↓" reorder queries within a table** — OK saves the order to the diagram, which is also the order of the generated methods. A new query stays out of the list until it has a table, and is discarded if you select another query or click OK first

#### DB sync & DDL

- **Generated DDL no longer has the `-- Generated at:` line, and `generate_ddl` converts column types when the dialect differs from the diagram's** — The same diagram always gives the same bytes, so the script can be compared in a diff. The conversion is the same as switching the target DBMS in the GUI, names the changed columns in a warning and leaves the diagram file as it is

### Fixed

#### Code generation dialog

- **OK in the query definition dialog and `set_query` in the built-in chat no longer mark the diagram as changed when no query changed, and the dialog no longer overwrites a diagram that changed while it was open** — If the diagram is reloaded or edited by the built-in chat while the dialog is open, OK keeps the diagram as it is and says that your query changes were not applied

## [0.8.0] - 2026-12-10

Highlights of this release:

- Named queries gain optional parameters in OR groups, parameters that take null for raw SQL and manual queries, and IncludeGraph to load an aggregate
- The key markers of logical constraints get a dashed underline, and Excel definition documents carry data validation and autofilters
- Check "Breaking changes" before upgrading. Each entry there says what to change

### Breaking changes

#### Diagram files

- **Diagram files read enum values only by their declared names** — A diagram file that writes a relationship type, a referential action or another enum value as an integer, a comma list or a name with surrounding spaces is refused, naming the location and the value. Diagram files saved by QuickER open as before, and a hand-written file needs the names instead

#### Import and export

- **Excel definition documents move to format version 2, and older or versionless workbooks are refused** — The columns of the relationship list are reordered, and the DB constraint and Graph save columns also write `Physical` and `Included`. A workbook exported by an earlier version, or one that lost its format version when another application saved it again, cannot be imported, so export it again from QuickER

### Added

#### Diagram editing

- **The key marker of a constraint not created in the database gets a dashed underline** — On a card, an `FK` or `UQ` marker whose constraints are all logical gets a dashed underline and a tooltip, and print and image export show the same underline

#### Import and export

- **Excel definition documents write a logical foreign key as `LFK{n}` and carry data validation and autofilters** — The Relation, referential action, DB constraint, Graph save and Required columns offer their values as a list, and a workbook whose key labels disagree with the relationship list is refused. The HTML relationship list gains the DB constraint and Graph save columns too

#### Generated code

- **An optional parameter can be an alternative of an OR group** — In an `OR` group that is a term of the outermost AND, only the alternatives whose `omit_when` argument is missing are dropped (the whole group when all are). Every alternative must use exactly one parameter, and it must be optional
- **A parameter of a raw SQL or manual query can take null** — With "Allow null" in the query definition dialog or `allow_null` in `set_query`, the generated argument accepts `null`, and the SQL or the manual implementation decides what it means. A list parameter and a simple DSL query cannot use it
- **A named query can load the aggregate that graph save writes** — With "Load the aggregate (IncludeGraph)" in the query definition dialog or `include_graph` in `set_query`, a list or single simple DSL query returns its rows with every child collection that graph save follows, at any depth. The remote face can fetch the graph too
- **The guide shows how a desktop app switches between backends** — A new section of the code generation guide registers HTTP, SQL Server and local-only modes under the same keys, so the app depends only on `I{X}RemoteRepository` and opens one scope per operation. In local-only mode the "server" key opens the device database through the sync engine's connection factory, so its writes are still recorded for the next sync

### Changed

#### CLI & MCP

- **`set_query` refuses fields that the query cannot use** — `order_by` on a raw SQL or manual query, and `scalar_type`, `fields` or `result_type_name` that do not fit the return shape, are refused instead of saved (`order_by` used to be saved with a warning)

### Fixed

#### Code generation dialog

- **The query definition dialog no longer shows or saves fields that cannot be used** — Switching a simple DSL list with an ordering to a manual count used to leave an invisible ordering that blocked OK

#### Import and export

- **Excel definition document import refuses an unreadable ON DELETE or ON UPDATE value, and `1:1` in the Relation column no longer turns into a time** — A typo used to be read silently as NO ACTION, and Excel read a typed `1:1` as a time that the import refused

## [0.7.0] - 2026-12-08

Highlights of this release:

- `CheckReferencesAsync` reports the references to a row before you delete it, and logical constraints, relationships excluded from graph save and optional named query parameters are new
- The QuickER and EF Core repositories no longer return rows that differ from C# for several conditions, and refuse what SQL cannot answer the same way
- Accepting a saved edit model, graph save, and SQLite sync and import are fixed in several places
- Check "Breaking changes" before upgrading. Each entry there says what to change

### Breaking changes

#### Generated code

- **A mapper's `LoadParentEditModel` and `RememberApplied` take one more argument each, and `AcceptSaved` refuses an entity other than the last one built** — Pass the key column name (`keyName`) to `LoadParentEditModel` and `includeRemoved` to `RememberApplied`. Pass `AcceptSaved` the entity last built for saving
- **The QuickER repository refuses a `Contains` whose equality C# code decides** — The result of a System.Linq operator, a `Contains` your own code answers, `Queryable.Contains`, and a set or list whose equality a type's default comparer or `Equals` override decides now throw `NotSupportedException`. Pass the values as a list of the column's type (`.ToList()` or `.ToArray()`)
- **The QuickER and EF Core repositories refuse a string method given a culture comparison** — The QuickER repository throws `NotSupportedException` for `Equals`, and the EF Core repository throws `InvalidOperationException` for `Equals`, `Contains`, `StartsWith` and the others. Use `StringComparison.Ordinal` or `OrdinalIgnoreCase`
- **The QuickER repository refuses comparison operators and `Equals` overrides written on a value object, and `==` or `!=` with an operand of static type `object`** — They now throw `NotSupportedException` (a comparison with the `null` constant is still translated). Remove the cast and compare the values (`x.Code.Value == code`)
- **The QuickER repository on SQLite refuses an ordering comparison of a hand-written `ulong` column** — `x.Huge > value` and a comparison converted to floating point now throw `NotSupportedException`. Equality and sorting still work
- **The EF Core repository on SQLite no longer rewrites an integer column compared with a user type's `Contains` into an IN** — Comparing with a decimal sequence that has its own `Contains` now throws `InvalidOperationException`, as EF Core cannot translate it. Pass the values as an array or a `List<T>`, or write the condition as comparisons
- **The EF Core repository on SQL Server refuses a sequence sent as one JSON parameter outside an IN when it holds an element the column type cannot hold** — Forms such as `Any` or a count now throw an `InvalidOperationException` that names the value. Pass only values the column can hold
- **`IRemoteRepositoryCore` has a new member, `CheckReferencesAsync`** — A class of your own that implements the interface (a hand-written fake or wrapper, for example) must implement `CheckReferencesAsync(entity, cancellationToken)`
- **SQL Server's `RowVersionCollector.RereadAsync` takes a new first parameter `hooks`** — Code that calls this method itself must pass the save's `SaveHookSession`
- **`RawSqlMapper` no longer has the public members `IsCollectionParameter` and `BindCollectionParameter`** — Code that called them should call `RawSqlMapper.BindParameters`, which binds all the parameters in one pass
- **Raw SQL on SQL Server binds a `DateTime` parameter as datetime2** — An equality with a value read back from a `datetime` column (`at = @at`) can miss. To compare at the column's precision, write `CAST(@at AS datetime)` in the SQL

### Added

#### Diagram editing

- **A relationship or unique constraint can be marked logical, so it lives in the diagram only** — It is drawn dashed, generated into C# with `IsLogical = true`, and never created by DDL or schema sync. The Excel definition document and C# reverse carry the mark, while DBML and Mermaid write a real constraint with a notice

#### Generated code

- **Generated repositories can report which foreign keys still reference a row before you delete it** — `CheckReferencesAsync` returns each foreign key whose child rows use the row's values, with its delete action, and every backend including remote gives the same answer. Add your own checks in the partial method `CollectCustomReferenceChecks`
- **A relationship can be excluded from graph save, so its children are loaded with `Include` only** — Graph save, `IncludeGraph()` and cascade delete no longer follow it, while the database's referential actions still apply. Set it in the properties panel or with `exclude_from_graph_save` of `add_relationship`; the Excel definition document and C# reverse carry it
- **A named query parameter can be optional** — Mark a simple DSL parameter with `omit_when` (`null` or `null_or_empty`), and when the argument is null (or an empty string) the query drops the terms of the outermost AND that use it. The generated method takes the argument as `T?`

### Fixed

#### Generated code

- **The generated OpenAPI transforms compile on .NET 11 too, and the description matches the wire** — Referencing `Microsoft.AspNetCore.OpenApi` 11 stopped the build. The operations of a table whose name starts with a digit, a named query's `DateTime` result and the client's `CheckUniquenessAsync` request did not match the description
- **A named query refuses an Include whose table lacks a single-column primary key** — The generator, the query definition dialog and `set_query` name it (the QuickER and in-memory repositories always failed to load it). The warning for an Include end that the query's table cannot reach now says so
- **`AcceptSaved` accepts the edit models after a save correctly** — Edits, deletion marks and `Remove()` made after the build were lost to the read-back, and a row whose deletion was undone was not inserted by the next save. A save built with `includeRemoved: false` left its changes unaccepted, and two parents whose different key columns held the same value shared one edit model
- **A `CancelEdit` no longer undoes the removal of an edit model from its collection, and an edit to a removed row survives adding it back** — After `Remove`, replacing or `Clear`, the `CancelEdit` that a `DataGrid` calls undid the removal. A row taken out by `Remove()` came back Unchanged, so the next save did not write the edit
- **`RevertInput()` clears the errors `OnValidate` registered under names that are not columns** — Such an error stayed behind and kept `HasErrors` true after a load, `CancelEdit` or `AcceptSaved`
- **The generated sync engine no longer stops on an unrelated local table or a deep chain** — An unrelated table whose foreign keys SQLite cannot check stopped downloads, and a chain of discarded unsent changes deeper than 200 stopped every sync
- **The QuickER repository no longer returns rows that differ from C# for several conditions** — These are a negated ordering of a nullable column or a negated case-insensitive `Equals`, `Equals` with null, boxed values, and on SQL Server an integer column cast to `float` and `string.IsNullOrWhiteSpace` on a value of weightless characters. A null string-match pattern is refused only where C# evaluates it
- **The QuickER repository refuses a conversion SQL cannot repeat instead of dropping it** — A user-defined conversion operator on a column, a `DateTime` column compared with a `DateTimeOffset` value, and `(double)(float)x.Id` on SQLite now throw `NotSupportedException`. They were compared as if there were no conversion, or failed with `InvalidCastException` on SQL Server
- **The QuickER repository on SQLite compares and sorts `ulong` as C# does** — A comparison with a value beyond `long`'s range returned no row, and sorting put such values below zero
- **The EF Core repository on SQLite compares an integer-decimal equality inside a conditional expression, and the `.Value` of a decimal or date-time value object, as C# does** — They were compared as text or NUMERIC and returned rows that differ from C#
- **The EF Core repository on SQL Server compares a sequence sent as one JSON parameter as C# does** — With `EF.Parameter(list).Contains(x.Price)` and the sequences of `UseParameterizedCollectionMode`, an element the column cannot hold was rounded onto another row, and characters outside ASCII were mangled
- **EF Core saves no longer fail on self-references and composite-key children** — A child could be reached twice and run its Save hooks twice, a self-referencing one-to-one relationship threw a circular dependency exception, and a composite-key child was told apart by its first key column only, so a valid save was refused
- **EF Core saves write alternate key and unique value changes** — A row that changed only its alternate key and an excluded unbounded binary column lost the alternate key change, an update taking a unique value an earlier row gave up was refused by the database, and a `ForceOverwrite` delete of a row whose alternate key another writer changed threw an exception
- **The EF Core repository gives a reused context its own connection back after a save that writes rows after a deletion** — With Npgsql, ODP.NET or `contextOwnsConnection: true`, the next save got a disposed connection. When you build the options yourself, add `HeldBackConnectionInterceptor`
- **The EF Core repository keeps a conversion written in an ordering key** — Rows for `OrderBy(x => (int)x.Ratio)` and similar keys were ordered by the raw column
- **Graph save handles new rows under a deleted row and unique constraints that include a foreign key filled from the parent** — The QuickER and in-memory repositories deleted an existing row that had a new child's key, and refused a new child whose unique constraint includes the parent's foreign key. A path-order-dependent shape and a read-only collection with a child marked for deletion are refused before writing
- **SQL Server QuickER saves handle the versions of blobs a Save hook writes, and tables with columns named `id` or `original_row_version`** — The save reread every row's version and hid conflicts on other rows the hook changed, and updating such a table was refused with Msg 134. The hook's `WriteBinaryColumnAsync` refuses a column that is not excluded with `ArgumentException`
- **The generated remote client handles excluded columns under a deleted row and a replacement whose insert the server skipped** — Only the remote repository refused an excluded blob on an Updated child under a deleted parent, and when the server's hook skipped the insert of a new row with the same key, the deleted child stayed in the collection
- **The in-memory repository compares `byte[]` by content and counts rows others write during a save in the unique-constraint check** — Array `Contains` and `Equals` compared by reference and missed matching rows, and a duplicate unique value got through
- **Value objects refuse a number with a fractional part for an integral value (enums included) instead of rounding, and refuse `[DeclaredInstance]` on a field that is not public static readonly** — `TryCreateFrom` and `ReadCell` turned `2.5` into `2`, and the mark on a private, internal or instance field silently left the instance out
- **`Read{Column}ToFileAsync` writes to a destination with a long multibyte name on Linux and macOS** — The temporary file's name went over 255 UTF-8 bytes and the write always failed
- **Raw SQL binding no longer rewrites a sibling parameter or a SQL variable when it expands a list into an IN** — On SQL Server, a date before 1753 and a `ulong` are no longer refused

#### DB sync & DDL

- **SQLite sync no longer rolls back on a STRICT table** — It now names and leaves out a column addition that breaks a view or trigger on the table, and an addition of a column type the table does not accept. Both rolled back the whole sync when it ran
- **SQLite sync now names and leaves out changes that move the columns a view or trigger reads or writes by position** — After reordering columns or renaming a middle column, the sync committed while such a view or trigger read or wrote a different column
- **SQLite sync no longer rolls back unrelated changes when a child table's foreign key check already fails** — A foreign key to a non-unique parent column, or one whose parent key uses a collation registered outside the database, made the database-wide check fail
- **SQLite sync now keeps the firing order of a rebuilt table's triggers** — Two triggers on the same event swapped their firing order when their names sorted in the reverse of their creation order
- **MySQL and Oracle DB sync no longer leaves foreign keys dropped before a refused statement** — Sync now moves a key drop or column change the database is sure to refuse to the front, so a refusal stops the sync with nothing changed
- **DDL for SQL Server, PostgreSQL and Oracle now names tables that would get the same primary key name** — With `Order Items` and `Order_Items`, the database refused the second table. Rename one of the tables

#### DB import & connections

- **SQLite import now reports foreign keys to a discarded twin table, an unresolvable parent column or a parent missing from the database correctly** — A sync that rebuilt the table dropped the silently skipped foreign keys from the database. Import now warns, and sync names and leaves out the rebuild of that table

#### Diagram files

- **Saving a diagram file no longer fails on an unexpected error copying file attributes or on a long multibyte name** — In a cloud-synced folder, for example, a failed copy of the attributes and permissions made the save fail, and on Linux and macOS a long multibyte name exceeded the 255-byte limit

#### Import and export

- **C# code import now warns about a `[Table]` or `[Column]` whose name is not a string literal** — Such classes and columns were skipped silently. Bidirectional navigations whose endpoints differ only in letter case now make one relationship instead of two

## [0.6.0] - 2026-12-02

Highlights of this release:

- The generated server endpoints can be described with OpenAPI, and named queries can load navigations together with their rows
- Edit models keep input errors in a slot per check, and gain `IsEditing` and a replaceable comparer for the duplicate check
- The QuickER Repository no longer fails on a repeated ordering key and translates more `Equals` calls, and DB sync compares unique constraints by their column order
- Check "Breaking changes" before upgrading. Regenerate the remote server and client with the same version of QuickER

### Breaking changes

#### Generated code

- **Generated entity and edit model classes are now `sealed`** — If you derived from them, move the added members into a `partial` class of the generated type (or into `EntityBase` / `EditModelBase<TSelf>` for every type), and make the `protected` members declared there `private`
- **The QuickER Repository refuses `Contains` on a collection not known to compare by the default equality** — A collection type of your own, a wrapper around one, and a `ReadOnlySet<T>` or similar over a comparer throw a `NotSupportedException`. Pass the values with `.ToList()` or `.ToArray()` instead
- **An edit model's `OnValidate` adds and clears its errors with `SetValidationError` / `ClearValidationError`** — `SetError` and `ClearErrors` are gone, so rewrite the calls. Clearing a hook's error no longer drops a conversion or missing-input error
- **The remote transport sends enums by their declared names and no longer sends computed properties** — `RowState` and `ConcurrencyMode` are read only as names such as `"Added"`, and a number or a name in another case is answered with 400. Regenerate the remote server and client with the same version of QuickER
- **A mapper's `CompleteLoad` takes an `EditModelLoadContext`** — In a mapper derived from `MapperBase<TEntity, TEditModel>`, add the `EditModelLoadContext context` parameter to the `CompleteLoad` override and pass `context` on to the `CreateEditModels` calls for child collections
- **The EF Core Repository no longer fills navigations a `Query()` did not include** — An order read with its lines included came back with each line's `Order` set. `Include` every navigation the code reads

### Added

#### Generated code

- **The generated server endpoints can be described with OpenAPI** — `--generate-openapi` (`GenerateOpenApi`) adds the transforms `AddGeneratedRemoteOpenApi`, which make the description match the wire
- **Three string rules for value objects** — `ValueObjectStringRules` gains `ValidateAsciiVisible`, `ValidatePattern`, and an overload of `ValidateAsciiAlphanumeric` that allows no symbols
- **The duplicate check inside an edit model collection can compare values your way** — Set `EditModelUniquenessValidator.ValueComparer`, or override `GetUniquenessValueComparer`. `EditModelUniquenessValueComparer.ForStrings` passes a string comparer (the default stays ordinal)
- **Named queries can load navigations together with their rows** — Pick parent references and child collections for a `list` or `single` DSL query in the query definition dialog or with `includes` of `set_query`, and over remote services the response carries the loaded parents. For endpoints of your own, carry parent references with `RemoteJson.WithParentReferences`
- **Edit models expose `IsEditing`** — It is read-only, is true during a row edit, and raises `PropertyChanged` when it changes

### Fixed

#### Generated code

- **The QuickER Repository on SQL Server no longer fails when a `Query()` orders by the same key twice** — It was refused with Msg 169. The repeated key is now left out of the SQL
- **The QuickER Repository translates `Equals` with a column or a date part as the argument as `==`** — `x.Day.Equals(x.At.Value.Date)` no longer throws, and `Equals` between two columns now also matches the rows where both are `NULL`
- **An edit model's `AcceptChanges()` ends a row edit in progress** — A `CancelEdit` that arrived afterwards rolled the values and the row state back to the start of the edit

#### DB sync & DDL

- **DB sync compares unique constraints by their column order** — A unique constraint that differs from the database's only in column order now becomes a recreate that is not selected by default, instead of no difference. Oracle and SQLite DDL and sync left out a unique constraint on the primary key's columns in a different order
- **SQLite sync no longer leaves out an added column for a trigger that the sync does not break** — When a later check called off the table rebuild, the check on triggers still named a trigger and left out the column addition

## [0.5.0] - 2026-11-30

Highlights of this release:

- The bidirectional sync engine is rebuilt, with a list and discard of unsent changes and a cap on the rows a download brings. DB sync on MySQL, Oracle and SQLite leaves even fewer constraints dropped
- GitHub Copilot connects through CLI 1.0.113 and later, and you can choose the Copilot Fusion tier
- Conditions in the QuickER and EF Core repositories now give the C# answer for casts, dates and times, `decimal` and `Equals`, or refuse by name what they cannot translate
- Opening a crafted SQLite file no longer runs statements hidden in its stored definitions
- Check "Breaking changes" before upgrading. For bidirectional sync, send every unsent change before you upgrade and run a refresh afterwards

### Breaking changes

#### Generated code

- **Remote save, insert and update responses now carry row versions only in the column values** — A response without the values, or with a count that does not match the rows, is refused with an `InvalidOperationException`. Regenerate the remote server and client with the same version of QuickER
- **The QuickER Repository refuses a cast on the column side of a `Query()` condition that can change the column's value** — `(short)x.Id == -1` and similar casts throw a `NotSupportedException` naming the cast, and a sign-only cast (`(uint)x.Id`) wraps as in C#. Compare the column without the cast and convert the value side instead
- **The QuickER Repository refuses `Contains` with a comparer other than the default, and `!`, `<`, `<=`, `>`, `>=` that a value object declares by hand** — They were translated as a plain `IN` or comparison whatever they meant. Use a collection with the default equality, or write the condition on the value, such as `!x.IsActive.Value`

#### Bidirectional sync

- **The bidirectional sync engine is rebuilt, and local changes and sync state live in new tables** — The auxiliary tables of 0.4.0 (`quicker_sync_journal` and the others) are not read. Send every unsent change before you upgrade, and rebuild the device with a refresh afterwards
- **The public sync types are trimmed** — `SyncJournal`, `JournalingRepository`, `SyncSession`, `ISyncTable`, `SyncTableBase` and others are gone, and `SyncJournalOperation` is now `SyncOperation`. Rewrite code that uses the removed types (registration such as `AddGeneratedSyncEngine` is unchanged)
- **A download no longer runs the local save hooks** — Do what the downloaded rows need after the sync
- **A table with a schema-qualified name is left out of the sync** — Generation names it in a warning, and fails when no table is left to sync. Keep `.` out of the names of tables you sync
- **Registering the local connection factory again after `AddGeneratedSyncEngine` now throws when the engine is built** — Register the connection factory before `AddGeneratedSyncEngine`
- **Conflicts for saves from stale entities are reported differently** — A save from an entity read before another writer's content came down is reported as `ModifiedOnServer`, while a save from an entity without a version (created on the device and kept, or built from its key alone) overwrites that content without a conflict. Read your entities again after a sync before you edit them
- **A sync is refused with `SyncLocalTableEmptiedException` when a table was emptied outside the sync** — Rebuild an emptied table with a refresh

#### DB sync & DDL

- **On PostgreSQL, a foreign key created with the full default name is no longer treated as the same foreign key as the one in the diagram** — In a database created with the DDL of 0.2.0 or earlier, the differences show the foreign key with the cut name dropped and the one with the shortened name added. Select both and sync once

#### DB import & connections

- **A `connections.json` holding a connection profile without the DBMS type is now treated as a corrupt file** — The file is backed up to `connections.json.corrupt` and the list starts empty. Create the connections again

#### Diagram files

- **An auto-save record without the diagram's hash (written by 0.2.0 or earlier) is no longer trusted** — On the first start after the update, the diagram you had open may be restored as untitled and unsaved. Save it to its file again

### Added

#### Bidirectional sync

- **Unsent changes can be listed and discarded row by row** — `SyncEngine.GetPendingChangesAsync` returns the list, and a row discarded with `DiscardPendingChangesAsync` or `DiscardAllPendingChangesAsync` is put back from the server's row by the next sync or refresh
- **`DownloadRowLimit` caps the rows one run brings down** — The default is 300,000 rows. A run that goes over it while unsent changes exist applies nothing and is refused with `SyncDownloadTooLargeException`
- **`SyncLocalTracking.WriteUntrackedAsync` runs writes that the sync does not send** — Rows written inside its single transaction on the connection you pass are not recorded as unsent

#### AI chat & mock generation

- **GitHub Copilot models now offer each Copilot Fusion tier** — `fusion:standard`, `fusion:high`, and `fusion:max` replace the `auto` candidate. Your Copilot plan decides whether High and Max are available

### Changed

#### Bidirectional sync

- **A download no longer stops at unsent rows or at swapped unique values** — An unsent row keeps the device's content while the rows after it come down, and swapped or rotated unique values come down in one sync. `SyncResult.Truncations` lists only the rows that could not be placed
- **A refresh now replaces the rows of a table instead of emptying it first** — A refresh whose fetch fails leaves the device as it was. A large refresh or sync is committed a chunk at a time, and meanwhile another connection's write waits for about one chunk (around half a second)

#### Generated code

- **The keyed `AddGenerated{Dialect}Repositories` now resolves the connection factory from DI** — An `ISqlConnectionFactory` registered again later under the same key takes effect for the repositories and `SqlExecutor`

#### DB sync & DDL

- **A sync script keeps the other foreign-key rebuilds when one foreign key cannot be re-added** — The confirmation shows the warnings about those re-adds too. The database ends up the same as before
- **A sync script is refused only for the names it writes** — A table with a column or constraint name over the dialect's limit or containing a line break no longer stops a sync whose selected changes do not write that name. DDL generation still checks every name in the diagram

#### AI chat & mock generation

- **The top two OpenAI model candidates are now GPT-6.2** — `gpt-6.2-astra` and `gpt-6.2-sol` take their places, and the default for the API key connection and Codex is now `gpt-6.2-sol`

#### Dependencies

- **The dependencies of the runtime packages and mock projects changed** — They require `Microsoft.Data.SqlClient` 7.1.2, `Microsoft.Data.Sqlite` 10.0.15 and `Microsoft.EntityFrameworkCore.Relational` 10.0.15, and no longer reference `System.Security.Cryptography.Pkcs`. Raise the versions in a project that pins older ones

### Fixed

#### AI chat & mock generation

- **GitHub Copilot can connect through GitHub Copilot CLI 1.0.113 and later** — With these CLI versions, the connection for chat and mock generation failed at startup. GitHub Copilot CLI 1.0.113 or later is required, so update an older CLI with `copilot update`

#### CLI & MCP

- **The ER diagram tools refuse names and data types that contain line breaks or control characters** — They used to put such a name into the diagram, which DDL and code generation refused only later. `remove_column` names the relationships whose column pairs it clears, and `list_queries` and `get_diagram_summary` fold line breaks in names, descriptions and the like into spaces

#### Diagram files

- **An external change to the open diagram file now arrives while another program holds the file open without sharing** — In 0.4.0, a backup or antivirus tool that opened the file right after an external save could make QuickER drop the notice

#### DB sync & DDL

- **SQLite import and diff sync leave out the tables of bidirectional sync** — Selecting everything in a sync could drop the tables whose names start with `quicker_sync_`, losing the unsent changes. `quicker_sync_` is now a reserved prefix, and your own tables whose names start with it are not imported either
- **The warning lists in the sync confirmation are fixed** — The note for dropping a unique constraint a foreign key relies on now matches its list, and warnings for different child tables or foreign keys are no longer merged into one line
- **On MySQL, a sync that rebuilds two or more unique constraints on columns a foreign key references now warns and re-adds foreign keys to match the plan after one rebuild is called off** — Warnings decided before the rebuild was called off stayed, and foreign keys to re-add were placed after new foreign keys
- **Repeated syncs to Oracle in one process no longer hit the open cursor limit (ORA-01000)** — A script could stop partway through its DDL and stay partly applied
- **On MySQL and Oracle, the sync confirmation now names the constraints dropped around statements that existing rows can refuse** — Adding a unique constraint over rows with NULL (Oracle), a primary key change over a computed column with NULL rows (Oracle), and dropping a column of a table with computed columns left constraints dropped without being named
- **On MySQL and Oracle, a sync no longer moves a column change that the database accepts with the foreign key in place to the front of the script** — The change the database refuses runs first, so a failure leaves the database unchanged
- **On SQL Server, making the referencing column of a `SET DEFAULT` foreign key `NOT NULL` now warns that the re-add can fail** — Without a DEFAULT constraint on the column, the re-add is refused with error 1760
- **A sync no longer leaves out additions because of name collisions with constraints that do not stay or that live in another schema** — This hit a unique constraint that a new primary key replaces (Oracle) and a constraint of the same name in another schema
- **A primary key change that adds a computed column is now left out and named on dialects whose database refuses it** — This covers a computed column that allows NULL on SQL Server and any computed column on MySQL. The change was refused without a warning, and on MySQL the primary key was left dropped
- **On MySQL and PostgreSQL, a sync that only changes the type of a computed column the diagram adds to the primary key no longer makes it `NOT NULL`** — The script wrote `NOT NULL` even when the primary key change was not selected
- **On MySQL and Oracle, a recreated foreign key that changes its referenced table or column pairs now runs after the other foreign-key re-adds and is named in the sync confirmation** — When existing rows refused it, the re-adds after it never ran and those foreign keys stayed dropped. A recreation whose column names contain `>` or `,` is ordered the same way
- **On SQLite, a sync no longer leaves out changes because of views and triggers they would not break** — Changes that break a view only with another table's change, column additions, and dropping a parent whose child a trigger writes were left out. Rebuilds that would break an index using a collation or function registered outside the database are named and left out
- **SQLite sync no longer confuses indexes or tables whose names differ only in non-ASCII letter case, or unnamed unique constraints that differ only in column order** — Dropping one of the unique constraints dropped both, and only one of the broken indexes was named
- **On SQLite, a column declared `INTEGER PRIMARY KEY DESC` is no longer taken for a rowid alias** — A sync that rebuilt the table turned its NULL keys into generated numbers and committed

#### Generated code

- **The blob uploads of the generated HTTP client now follow the HttpClient's HTTP version settings** — Even with the HttpClient set to HTTP/2, `Write{Column}Async` and the bidirectional sync's blob uploads went out as HTTP/1.1
- **Saving to and conditions on SQL Server `datetime` and `smalldatetime` columns now match C# in both the QuickER and EF Core repositories** — The EF Core Repository stores the same values as the QuickER Repository and refuses a `datetime` value that rounds outside the range. Conditions compare a value the column cannot hold without rounding it to the column's precision
- **Diagrams with SQL Server `smalldatetime`, `smallmoney`, or `image` columns can now be generated as a multi-target build with SQLite** — In a SQLite diagram, these columns now become `DateTime`, `decimal`, and `byte[]` properties instead of `string`
- **Generating bidirectional sync now names a table that collides with a fixed member of `GeneratedSyncTables`** — The generated code for a table named `all` or `alls` failed to compile. Rename the table
- **Conditions on a date part such as `x.At.Value.Date` are fixed in the QuickER Repository** — On SQL Server the value was rounded to 1/300 second, so the condition matched the wrong rows or failed. `Contains` on a list of date parts is now translated too
- **The QuickER Repository now applies a cast written on the value side of a `Query()` condition** — `x.Qty == (int)ratio` compared the fraction and could match the wrong rows
- **On PostgreSQL, the EF Core Repository now handles dates and times compared with `date` and `timestamp` columns correctly** — Comparing a `DateTimeKind.Utc` value passed in a variable threw `ArgumentException`, and an `IN` list compared with a `date` column dropped the time of day
- **On SQLite, the EF Core Repository now compares an integer column with `decimal` values correctly in equality and `IN`, also for values built with a lambda and for value-type collections** — The condition matched no row or threw `ArgumentException`. The same holds for an `IN` over value objects whose list holds `null` on PostgreSQL
- **The EF Core Repository can now save two or more new rows of one type whose keys a Before save hook assigns** — Their unset keys collided, and the graph save threw `InvalidOperationException`
- **On SQL Server, the QuickER Repository now finds a row of a `varbinary(n)` column by a longer value whose excess is only `0x00` bytes** — The condition matched no row
- **The QuickER Repository now translates a negated substring match between columns, `.Value` of a nullable `bool`, and `col.Equals(value)` with a value of the column's type** — Each threw a `NotSupportedException` or gave an answer different from `==`
- **The QuickER Repository now answers `Equals(object)` with a value of another type and `Contains` over a list of `object` as C# does** — `x.Id.Equals(10L)` on an `int` column matched the row holding 10
- **On SQL Server, the QuickER Repository now sorts a query with `Include` by a `float` or `real` column as numbers** — `OrderBy(x => x.Ratio)` put 10 before 9
- **The QuickER Repository now compares value-object columns with `<`, `<=`, `>`, and `>=` in the order the value object defines** — The condition dropped the rows whose column is `NULL`, and a comparison with `null` or under `!` matched the wrong rows
- **On SQL Server, the QuickER Repository's `BulkInsertAsync` now writes a column whose name starts with `[`** — The bulk insert failed
- **The EF Core Repository no longer fails saves that write alternate keys, or bulk inserts** — Reusing a context whose connection string was set at run time, an alternate key whose `DateTimeOffset` changes only its offset, and bulk inserting rows with array or read-only navigations failed or reported success without writing
- **A graph save that reaches one unchanged instance through two paths that both delete it or have changes below it is now refused on every backend** — The QuickER Repository failed on the primary key, while the EF Core Repository fired the After hook once per path
- **Remote services now carry a `DateTime` value as the same time whatever the time zones of the client and the server** — A server in another time zone stored a shifted time, and a value at either end of the calendar was refused with 400
- **On SQLite, the QuickER Repository now compares an integer column with a `decimal` value as C# does** — Fractions and values outside the `long` range were rounded to REAL before the comparison and matched the wrong rows

#### Bidirectional sync

- **A table without a version column whose primary key is `datetime2` or `date` no longer skips rows on the server** — A page boundary could skip a row, or a key before 1753 could make the sync fail
- **A sync no longer stops when the server changes a unique value that a local row refers to through a foreign key the engine does not know** — The download holds that parent row back and names it in `Truncations`, and brings it down once the local row stops referring to the old value
- **An upload no longer loses a write failure to a cancellation from a timeout** — When the write, or the lookup of why the server refused it, failed with a cancellation such as an HttpClient timeout, the whole run ended as cancelled. It now reports a conflict when the lookup explains the refusal, and throws an `AggregateException` when the lookup fails

### Security

#### DB import & connections

- **Opening a crafted SQLite file no longer runs statements hidden after its stored definitions** — A statement appended to a definition (such as an `ATTACH`) ran on QuickER's connection during sync in 0.1.0 to 0.4.0, and during import too in 0.4.0. Such definitions are now skipped and named in the import warnings, and QuickER's SQLite connections refuse `ATTACH`

## [0.4.0] - 2026-11-16

Highlights of this release:

- A graph save now refuses a graph whose navigations and foreign keys disagree, and the EF Core repositories now write alternate keys, so every backend saves the same rows
- On MySQL and Oracle, a sync the database refuses no longer leaves constraints dropped, and the confirmation names the constraints at risk; a SQLite sync leaves out changes that would break a view, a trigger or an index
- Named queries and LINQ conditions now compare a value the column's type cannot hold as C# does, on SQL Server, PostgreSQL and SQLite
- Fixed more cases where bidirectional sync stopped for good or lost changes
- Check "Breaking changes" before upgrading

### Breaking changes

#### Generated code

- **The generated `DbContext` now gives every relationship except `ON DELETE CASCADE` the delete behavior `ClientNoAction`** — a graph save that deletes a parent still referenced through a `NO ACTION` foreign key by a child in the same save is refused (EF Core used to empty the child's foreign key). Code that uses `QuickErDbContext` directly and relied on that should change the children's foreign keys itself before deleting the parent
- **A graph save now refuses a graph whose navigations and foreign keys disagree, on every backend** — it throws an `InvalidOperationException` before it writes anything. Set the foreign key to the row the navigation holds, or leave it unset on a new row
- **A new child whose foreign key is unset now takes its parent's key in a graph save, on every backend** — the QuickER repositories and the in-memory repository (and the remote services in front of them) used to write the unset value, which the foreign key refused. Code that read the unset value in the child's Before hook now sees the parent's key
- **A graph save now refuses a row changed through two instances, on every backend** — the QuickER repositories and the in-memory repository used to write the row twice (when only one instance carries changes, EF Core now saves it as well). Make the changes on a single instance
- **A graph save now refuses one instance with changes that it reaches through two paths, on every backend** — holding the same instance in two collections of the save, or passing it twice in the list of a save of many roots, now throws an `InvalidOperationException` before anything is written. Take the row out of one of the collections, or pass it once
- **The EF Core repositories now write a changed alternate key (a column a foreign key references other than the primary key) instead of dropping it, and changing one that other rows still reference fails** — each updated row of a table with an alternate key costs one extra query, and `UpdateAsync` of such a table runs in a transaction. To change a value other rows refer to, point those rows at another row in one save and change the value in the next
- **A primary key column is now generated with a non-nullable type (`int`, not `int?`) even when the diagram marks it as nullable** — code that assigns null to the key or reads it through `.Value` or `HasValue` no longer compiles after regenerating (to make the diagram agree, clear the nullable mark on the columns an Info message names). With such a diagram, `AddGeneratedInMemoryRepositories()` no longer throws at startup, and code with bidirectional sync compiles
- **The code generated for a MySQL diagram now types a `timestamp` column as `DateTime` instead of `DateTimeOffset`** — MySql.EntityFrameworkCore used to drop the fractional seconds when reading, and saving the row wrote the truncated value back. The column's property and a named query parameter whose type token is `datetimeoffset` become `DateTime`, so change the code that uses them
- **The code generated for a MySQL diagram now types a `char(36)` column as `Guid` instead of `string`** — a named query parameter whose type token is `guid` becomes `Guid` as well. With MySql.EntityFrameworkCore, a `char(36)` column that holds values other than UUIDs can no longer be read, so change its type in the diagram to `varchar(36)` or another type (an uppercase UUID comes back lowercase once the row is saved)
- **On PostgreSQL, `ExecuteDeleteAsync` of the EF Core repositories now refuses a condition with a `TimeSpan` outside the range of a `time` column** — without `cascadeDelete` it fails with `22008: time out of range`. Pass `cascadeDelete: true`, or keep the compared value within 00:00:00 to 24:00:00
- **The generated `QuickErDbContext` now overrides `ConfigureConventions`** — an override you wrote no longer compiles (CS0111); move its body into `ConfigureConventionsPartial(ModelConfigurationBuilder)`. On SQL Server and Oracle, the EF Core repositories convert an integer in a projection or a calculation to `decimal(38,19)`, so the results have more fractional digits
- **A named query that mixes `DateTimeOffset` and `DateTime` between a column and a parameter or list is now skipped with a warning** — such a query gave answers that depended on the time zone of the machine running it. Its method disappears when you regenerate, so declare the parameter with the type token that matches the column (`datetimeoffset` or `datetime`), or type it by the column

#### Bidirectional sync

- **When a write to the server fails and the lookup of why fails as well, the sync now throws an `AggregateException`** — a connection dropped while uploading often reaches the caller in this form. Catch `AggregateException` too where you catch the exception of a failed connection, and look into its inner exceptions (the write's failure first, the lookup's second)

### Added

#### Generated code

- **`ISqlBatchExecutor` runs several raw SQL statements as one transaction** — `ExecuteSqlBatchAsync` commits when every statement succeeds and rolls back when one fails. The generated SQLite `SqlExecutor` implements it

#### Bidirectional sync

- **`SyncTableDescriptor.CopyUniqueValues` writes the values of a table's unique constraints from one copy of a row into another** — a download uses it to settle rows whose unique values collide. When you build a descriptor yourself, set it together with `LocalUniqueLookups`

### Changed

#### AI chat & mock generation

- **The API key connection to Claude (Anthropic) now uses API version 2026-10-21 instead of 2023-06-01** — the Anthropic SDK moved to 13.3.0
- **The model candidates now include `gpt-6.1-terra` for OpenAI and `claude-fable-5-2` for Claude** — `claude-fable-5-2` replaces `claude-fable-5-1`. The defaults stay `gpt-6.1-sol` and `claude-sonnet-5-5`

#### DB sync & DDL

- **A SQLite sync now leaves out table rebuilds that a collation or function registered outside the database would make fail, and names them in the confirmation** — one index that uses such a collation also leaves out the rebuilds of the other tables. Drop the named index or generated column, or switch it to a built-in collation or function, then import again
- **A SQLite sync now leaves out changes that would break an index, a trigger or a view in the database, and names them** — a change that broke an index or a view used to roll back the whole sync, and one that broke a trigger was committed and failed when the trigger fired. To sync the left-out changes (every column drop on the table, when an index is the cause), change or drop the named object in the database first
- **DDL generation now refuses a diagram that has a table without columns, naming the table, and a sync leaves out adding such a table and names it** — the DDL used to fail with a syntax error on every dialect but PostgreSQL, which created a table that cannot be imported back. Add at least one column to the table in the diagram before generating DDL
- **DDL generation and diff sync now refuse a diagram that has two tables with the same name, or two columns with the same name in one table, naming them** — names that differ only in letter case or in leading and trailing spaces count as the same name. Rename one of them in the diagram

#### Import and export

- **Excel definition document relationship rows that share the same tables and columns are now each read as a relationship instead of being refused as duplicates** — a diagram with two foreign keys over the same columns could not be read back from its export

#### Generated code

- **`[SqlColumnType]` on a `datetime2`, `time`, or `datetimeoffset` column now carries the column's fractional seconds as `Scale`** — regenerating adds `Scale = n` to the attribute (`Scale = 7` when the column declares none)
- **The documentation now states that SQLite stores `decimal` values rounded** — a value with more than about 15 significant digits is stored rounded, and a value near the end of the `decimal` range cannot be read back once stored
- **EF Core generation now warns about a foreign key whose referenced column is neither the primary key nor the only column of a unique constraint** — EF Core fails when it tracks two rows with the same value. Give the column a unique constraint or refer to the primary key
- **A named query that compares a `bigint` (`long`) column with a literal holding a decimal point is now generated instead of skipped with a warning** — a value object column that wraps an integer still refuses the literal with a warning
- **The code generation guide now states how a `DateTimeOffset` column compares** — by the instant, as in C#, but the result can differ on SQLite and with PostgreSQL's `timestamptz` and `timetz`
- **The documentation now states that comparing an integer column with a decimal column in the EF Core repositories on SQL Server, PostgreSQL and Oracle can fail with an arithmetic overflow** — the QuickER repositories and the EF Core repositories on MySQL do not fail

#### Distribution

- **The launcher `QuickER.exe` and `Update.exe` that the installer and the portable zip place next to the app are now x64 instead of x86** — an installed QuickER switches to them when it updates to this version

### Fixed

#### Names in a diagram

- **Duplicating or pasting a table no longer copies the name of a named unique constraint when it collides with another constraint in the diagram** — the DDL created the same constraint name twice, which SQL Server, PostgreSQL and Oracle refused. The copied constraint gets a name made from the new table name
- **The property panel and `set_unique_constraint` now refuse a constraint name that another constraint in the diagram already uses** — the property panel compares unique constraint names and relationship constraint names, ignoring case. When a hand-edited diagram has two unique constraints with the same name, give one of them a free name

#### Diagram editing

- **A table added with the toolbar now gets an ID column of the target DBMS's default type** — the column was always `int`, which Oracle's type catalog does not read (Oracle now gets `NUMBER(10)`)
- **Holding Space to pan the canvas no longer presses a button that gets the focus during the pan** — the key's auto-repeat could press or toggle a button, check box or grid cell the focus moved to, with Tab for example
- **Removing a column that a named query refers to now names the query** — the GUI names it in the status bar, and `remove_column` in MCP and the built-in chat names it in the response. The queries are not rewritten, so undoing the removal in the GUI brings the references back

#### CLI & MCP

- **`get_diagram_summary` now shows a primary key column marked as nullable as `NOT NULL`, and writes a table's or column's description on one line** — only MCP showed such a column differently from the DDL and the built-in chat's summary. In both MCP and the built-in chat, a line break in a description becomes a space

#### AI chat & mock generation

- **GitHub Copilot no longer loses the conversation when the runtime returns an ordinary error** — only a lost connection ends the conversation, and then the message says the next message starts a new conversation
- **With an API key, a response cut off at the output limit no longer runs its unfinished tool call, and a response that ends without any text or tool call now says why** — the tool call ran with incomplete arguments, and the empty response looked like a success
- **With an API key, Claude's output limit is now the model's own limit, up to 64,000 tokens, instead of 8,192** — a long answer such as a mock project page could stop before any text. If the model's limit cannot be read, 8,192 is used as before
- **Mock project generation with an API key now tells the AI the namespaces of the generated data layer, and `README-QuickER.md` names them correctly** — the README pointed to `<project>.Generated`, which declares no types, so the generated pages did not compile
- **Before generating a mock project, QuickER asks for confirmation when the tables in the diagram differ from the tables the mock design was made from** — a screen that uses a table no longer in the diagram was not made, but generation still reported success
- **Mock project generation no longer reports success when screens were not made** — with an API key, a turn that submitted no files fails the run, and for Blazor the `@page` routes are counted against the screens in the design. For WPF a shortfall is only logged as a warning
- **Mock project generation with an API key now passes the text of the additional-instructions field to the AI** — the other backends passed it, but the API key backend silently dropped it
- **With Codex, a request whose message Codex is not reading now ends when you cancel it or when its 30-second timeout passes** — a large message sent while the app was busy could not be cancelled, so the turn or the mock generation waited until Codex itself exited
- **A mock folder whose `mock.json` lists the same screen file twice no longer opens, and the message names the file** — this happens only when `mock.json` is edited by hand. File names that differ only in case count as the same
- **The mock generation dialog no longer writes the design document (`README.md`) into the mock folder while a mock project is being generated** — the button was enabled during generation. Export the design document after generation ends
- **Choosing a mock folder whose contents cannot be listed (for example, a folder whose permissions deny listing) no longer stops the mock generation dialog with an error** — the dialog now says it could not open the folder and does not start the conversation
- **Mock project generation now asks before writing to an output folder that cannot be listed, and its overwrite confirmation lists solutions and projects with the hidden or system attribute** — an output folder that was a reparse point threw an exception before generation started, and a folder whose listing was denied let generation go ahead without asking, even with another project in it
- **A hand-edited `mock.json` now has the entity declarations of its screens normalized when it is opened, and declarations of the same entity on one screen are merged** — before, the CRUD table of the design document could put operations in the wrong column, and the resume prompt passed broken declarations to the AI. `save_screen` also merges an entity declared twice and warns

#### Diagram files

- **A diagram file broken by hand editing is no longer loaded, and the message names where** — this covers cases such as a missing name or type key, a missing table or column identifier, and two relationships that share an identifier, so a file that used to open is now refused. A file with a missing key used to open with defaults or new identifiers in its place, so the original contents or the table's position and colors on the canvas were lost
- **A diagram file in which a relationship, a column pair or a unique constraint refers to a table or column that is not in the diagram is no longer loaded, and the message names the reference and the identifier** — on opening, the relationship or column pair was dropped without a word, and the next save removed it from the file. A broken reference in the primary key order, named queries or canvas layout is still accepted
- **When the open diagram file is written several times in a row from outside (by an MCP tool, for example), the last notice of the change now always carries the final contents** — a notice for earlier contents could arrive later, and QuickER reloaded the diagram once more or asked again whether to discard your unsaved changes

#### Import and export

- **A DBML file or an Excel definition document exported from a diagram with a column that has no type can now be imported** — the import refused the file the export wrote. DBML now writes such a column with an empty quoted type (`id "" [pk, not null]`)
- **The Mermaid export's notices now match what changes on re-import** — it now reports single-column unique constraints on primary key columns, foreign key markers on primary key columns that the import does not infer back, and the foreign key column mappings the import would infer, and it no longer reports nullability when the only NOT NULL columns are primary key columns. The first two disappeared on re-import without a notice
- **Importing C# code into a diagram keeps a column type that differs from the current diagram only in letter case** — on a SQLite diagram, `int` came back as `INT` and every import asked to confirm the replacement
- **Importing an Excel definition document or C# code now reads primary key columns as NOT NULL** — a primary key row with an empty required cell, and a primary key property whose type carries `?`, came into the diagram as a nullable primary key. A merge import into a diagram whose primary key is marked nullable asks to confirm the replacement

#### DB import & connections

- **On Windows, a SQLite database file can now be moved, renamed or deleted right after QuickER creates, imports or syncs it** — these were refused as a sharing violation. This also applies after the connection test
- **The "Saved Connections" list in the DB Sync dialog now shows only the profiles for the diagram's dialect** — after choosing a profile of another dialect, Rename and Delete acted on a profile that was not shown, without asking
- **Saving or renaming a profile in the connection dialog no longer creates a second profile with the same name** — this happened when the dialog could not read `connections.json`, and when another program saved a profile with the same name after the dialog opened. Saving now reads the file again first and asks before overwriting, and the status line says when the file cannot be read
- **When `connections.json` is corrupted, the connection dialog now says so in the status line, with where the file is and where a copy of it is kept** — the dialog opened with an empty list and no message, so the saved connections looked lost

#### DB sync & DDL

- **A sync no longer fails on a new constraint that takes the name of a constraint left in the database** — with the default selection, the addition was refused for a diagram that moved a named foreign key or unique constraint to another table, among others. The sync now leaves such an addition out and names it in the confirmation; select the drop too to apply both
- **On PostgreSQL, the DDL and the tables a sync creates keep a unique constraint on the same columns as the primary key or as another unique constraint** — the table had one constraint fewer than the diagram, and the next comparison showed it as an addition
- **On MySQL and Oracle, the confirmation now names the constraints dropped before a statement the existing rows may refuse** — when a statement such as a primary key or unique constraint on columns with duplicate values or `NOT NULL` was refused, the constraints stayed dropped without a word. On Oracle, this also covers lowering the precision, scale or fractional seconds of a column with rows and changing its type kind (ORA-01440, ORA-30082, ORA-01439)
- **A SQLite sync no longer commits after skipping the rest of the script when a statement is refused** — the sync reported success and committed only the statements before it. It now fails and rolls back the whole script
- **On SQLite, a sync that makes a column holding NULL the primary key no longer replaces the NULL with new row numbers** — when the new primary key was a single column declared `INTEGER`, the sync committed without a warning. The sync now fails and rolls back
- **On MySQL and Oracle, a sync that the database refuses no longer leaves constraints dropped** — constraints were left dropped by, for example, dropping every unique constraint a foreign key refers to (MySQL, 1553). The statement the database refuses now runs first, so the database stays unchanged
- **On SQL Server, dropping one of two unique constraints on the same columns and changing the type of those columns no longer fails**
- **On Oracle, moving the primary key onto the columns of an existing unique constraint no longer fails with ORA-02261 and leaves the table without a primary key** — the sync drops that unique constraint and names it in the confirmation
- **On SQLite, after a sync that changes only one of two foreign keys on the same columns, the diff shows the other one as a change** — the next sync left a single foreign key
- **A sync whose selected column drops would leave a table without any column now leaves those drops out and names the table and the columns in the confirmation** — PostgreSQL created a table without columns that could not be imported back, and the other dialects failed
- **On SQLite, a sync that drops all the old columns of a table and adds new ones no longer deletes every row** — the rows are kept and the new columns are NULL, as on the other dialects
- **On MySQL, a column whose type spells a zero fractional-second precision (`datetime(0)`, `time(0)`, `timestamp(0)`) no longer shows a change that syncing never clears**
- **On PostgreSQL, adding an unnamed foreign key to a table whose name is long no longer fails with 42710 on a database an earlier version created**
- **A unique constraint without a name no longer takes a name another constraint in the diagram already uses** — the generated name could match the name of another constraint, and the DDL and the sync then failed with a duplicate name. The generated name now gets `_2` (or the next free number) only when it is taken
- **When the diff cannot be recomputed after a committed sync, the DB sync dialog no longer closes as if the diagram and the database matched** — it stays open and shows the failure in an error message
- **The warnings in the sync confirmation now name the foreign key you add, not an existing one** — this happened when you added a second unnamed foreign key between the same two tables
- **A foreign key whose two ends have different types that the database accepts is no longer reported as a type mismatch** — a sync that changed only the nullability of its columns, or the type of another pair of a composite foreign key, made a change to the primary key it refers to fail (PostgreSQL 2BP01, Oracle ORA-02273). SQL Server and MySQL still need the same type on both ends
- **On PostgreSQL and Oracle, a column change that leaves a kept foreign key with ends that do not match is now named in the confirmation** — it failed without a warning (PostgreSQL 42804, Oracle ORA-02267), and on Oracle a foreign key the sync re-creates was left dropped. The column change now runs first, so the database stays unchanged
- **On PostgreSQL and Oracle, changing both ends of a foreign key to the same other type no longer fails** — the database refused the first column change (PostgreSQL 42804, Oracle ORA-02267). On Oracle, the confirmation names such a foreign key when the change alters the column's type kind
- **Adding a foreign key between existing columns whose types do not match is now left out of the sync and named in the confirmation** — it failed without a warning (MySQL error 3780, SQL Server Msg 1778, PostgreSQL 42804, Oracle ORA-02267)
- **On MySQL, dropping a unique constraint whose leading columns are the only key a foreign key refers to is now named in the confirmation** — MySQL refuses the drop (1553) while such a foreign key remains. Moving the primary key onto the referenced columns while dropping that unique constraint now re-creates the foreign key on the new primary key
- **On MySQL and Oracle, adding a foreign key that existing rows refuse no longer leaves the foreign keys the sync re-adds dropped** — when rows with values missing from the parent refused a new foreign key (MySQL 1452, Oracle ORA-02298), the re-adds never ran. Re-creating a foreign key whose referenced columns may no longer be a key now runs last and is named; if the database refuses it, only that foreign key is left dropped
- **When table or column names differ only in case between the diagram and the database, foreign keys and unique constraints whose default names are shortened to the identifier limit no longer show up as re-created in the sync diff**
- **The type and nullability changes of a column that is computed only in the diagram can now be selected in the sync** — it was compared as a computed column, so a nullability difference was not shown, and a type change could not be selected on SQL Server, Oracle and SQLite
- **Syncing a diagram that moves a named unique constraint to other columns and adds an unnamed one on its old columns no longer leaves two unique constraints on the same columns with the default selection** — Oracle refused it with ORA-02261. The addition is now left out and named in the confirmation
- **On SQLite, the sync no longer rebuilds a table that holds something the import left out of the diagram** — such columns and foreign keys were dropped together with their data. Fix what the import warning names in the database and import it again to sync the table
- **On MySQL, the sync no longer refuses to reorder the columns of a table that has a column whose imported type cannot be written out**
- **On SQLite, the DDL and the sync now create a foreign key whose parent table name has a dot, when the child is in the same database** — it was a syntax error, so the DDL of such a diagram could not be run. A foreign key between tables of different databases is left out, with a comment before the child table
- **On SQL Server, the warning about a `SET DEFAULT` foreign key on a NOT NULL column now looks at the column as it will be after the sync** — it looked at the diagram, so the database could refuse the foreign key without a warning, or a warning that did not apply was shown

#### Generated code

- **On SQLite, the QuickER repositories now compare an integer column with a floating-point value, and a floating-point column with an integer value, as `REAL` values** — an integer beyond 2^53 gave a different answer from C#
- **A named query that compares a `float` column with a number literal now gives the C# answer on the PostgreSQL EF Core repositories** — the literal was compared as a double-precision number, so some matching rows were missed
- **On SQL Server, the QuickER repositories now compare binary values with their lengths in queries** — values that differed only in trailing `0x00` bytes were treated as equal. The EF Core repositories keep the SQL Server comparison on a variable-length column
- **On SQL Server, the QuickER repositories now compare a `time` column with a `TimeSpan` outside its range (a negative value or a value of a day or more)** — such a comparison failed with an `OverflowException`. The EF Core repositories still fail (a known limitation in the generated code guide)
- **On SQL Server, `BulkInsertAsync` of the QuickER repositories now stores the same fractional seconds as `InsertAsync`** — the fractional seconds were truncated. It now also stores a value whose excess over the column length is only trailing spaces or `0x00` bytes instead of failing the whole copy, and still refuses only an excess that a non-Unicode column's code page turns into spaces
- **On SQL Server, the QuickER repositories now compare a column with a value its type cannot hold as C# does** — a fraction or an out-of-range value against an integer column, a decimal with more digits, a time of day against a `date` column, a character outside ASCII against a `varchar` column, and so on matched other rows or threw an exception. An index on the column may not be used for such a comparison
- **On SQL Server, the EF Core repositories now compare a column with a value its type cannot hold as C# does** — such a value matched other rows, and `ExecuteDeleteAsync` deleted them (a string constant written in hand-written LINQ is not covered). When you build the `DbContextOptions` yourself, add `SqlServerQueryParameterInterceptor.Instance` with `AddInterceptors`
- **On SQL Server and Oracle, the EF Core repositories no longer fail with an overflow when a `bigint` column is compared with a decimal** — one row with more than 16 integral digits made the query fail with an arithmetic overflow (ORA-01438 on Oracle) (see Breaking changes)
- **On PostgreSQL, the EF Core repositories now compare a `date` column with a `DateTime` that has a time of day as C# does** — the time of day was dropped before the comparison. When you build the `DbContextOptions` yourself, add `PostgreSqlQueryParameterInterceptor.Instance` with `AddInterceptors`
- **On PostgreSQL, the EF Core repositories no longer throw a `NullReferenceException` for an IN over a value object column whose values hold `null`** — a query written on `QuickErDbContext` directly is not covered
- **On SQL Server, the EF Core code now stores the four fractional digits of a `money` or `smallmoney` column** — the values were stored rounded to two fractional digits
- **On PostgreSQL, the EF Core repositories can now query a `money` column** — a compared value is rounded to two fractional digits. PostgreSQL refuses a negative number written as a literal against the column, so pass such a value as a parameter
- **On SQLite, the EF Core repositories now find the rows where an integer column equals a decimal holding a whole number, in equalities and IN lists** — the two were compared as text, so `!=` returned every row
- **In a graph save of the EF Core repositories, a row a save hook's Before edits and then declines with `false` is left unwritten with the values the hook wrote, as in the QuickER repositories** — a skipped row had its edits reset, was written as an UPDATE, or failed the whole save
- **In a graph save over the remote services, the values a server-side save hook's Before writes to a skipped or deleted row now reach the client's entities too** — the save response has a new field, `RemoteSaveResult.Unsaved`. A response from an earlier server still brings nothing back for these rows
- **A bulk insert and a graph save of the EF Core repositories no longer change the navigations of the entities they are given** — a bulk insert writes each row's own foreign keys in the order given, so pass a self-referencing parent before the rows that refer to it. As in the QuickER repositories, the one change a graph save makes is that the children it deleted leave the collections of the parents it kept
- **`AddGeneratedInMemoryRepositories()` no longer throws at startup when the diagram has a table whose primary key is not a single column** — sample data no longer goes into such a table, or into any table that refers to it directly or through other tables. `seedSampleData: false` is no longer needed as a workaround
- **Generated code for a diagram with no table that can have a repository (every table has a composite primary key, or none) now compiles** — this happened with the QuickER repositories, the EF Core repositories or the in-memory repository turned on
- **When a named query on a table whose primary key is not a single column (a composite key or no key) is not generated, a warning now names each such query** — only the warning that skips the table's repository was shown, which did not tell that the queries were gone
- **The EF Core code generated for a PostgreSQL diagram can now write `date`, `timestamp`, `time with time zone`, `json`, `jsonb` and `xml` columns, and arrays of them** — a `DateTime` of `DateTimeKind.Utc` still cannot be written to a `timestamp` column
- **The EF Core code generated for a PostgreSQL diagram no longer stores a `TimeSpan` outside the range of a `time` column without its days** — PostgreSQL refuses such a value with `22008: time out of range`, and `ExecuteDeleteAsync` without `cascadeDelete` refuses it as well (see Breaking changes)
- **A named query whose simple DSL condition is invalid is now skipped with a warning instead of stopping C# code generation** — `quicker generate` and `quicker scaffold` finish with exit code 0, so a CI job that relied on the exit code no longer stops. Code that calls the skipped query's method stops compiling instead
- **The EF Core repositories now write a row of a table whose other columns are all produced by the database (a table with only a key, a key and a row version, or an alternate key and a row version)** — `UpdateAsync` returned `true` for a row another writer had deleted, and a stale row version went unnoticed
- **On SQLite, the stream accessors of an excluded unbounded binary column of the QuickER repositories now work on a table whose name has a dot** — they failed with "no such table"

#### Code generation dialog

- **The query definition dialog now names the query whose condition has errors** — when a query referred to a removed column, the dialog refused OK for every query until it was fixed, without saying which query

#### Bidirectional sync

- **A sync no longer stops for good when a local row holds a unique value the server gave to another row** — when the rows keeping the holder have nothing to send, they and the holder are removed and listed in `LocalRowChanges` with the new reason `SyncLocalRowChangeReason.RemovedForUniqueValue`. A download also no longer stops with a unique constraint error after it has read back the holder's new parent
- **A sync no longer stops for good when the server moves a row with children to a new parent and gives the new parent the unique value of the parent it deleted** — a new table, `quicker_sync_row_pending`, is created in the local database, including one from an earlier version. The same holds when the server moves a row to another parent and gives it the unique value of a row it deleted, or, with `ServerWins`, moves and renames rows in a cycle
- **A graph save that removes a saved row together with a new child no longer fails through the journaling decorator** — a new child whose key was not set yet, for example, made it throw a `FormatException`, only with sync support registered. A later sync also no longer deletes a versionless row that another device created on the server under the same key
- **A graph save through the repository of a table excluded with `excludeFromSync` now records the synchronized rows it cascades into** — a child added under an excluded parent was never recorded, and the next sync removed it from the local database without sending it. A graph save through any repository no longer records the rows of an excluded table
- **A change another device made on the server is no longer lost without a conflict after a sync or a refresh that read a row back while applying an older copy of it** — the device kept the batch's older copy, and a later edit overwrote the server's newer content. The next run now brings the newer version down, and an edit made before it is reported as a conflict
- **`AddGeneratedSyncEngine` now works over local repositories registered as singletons, and `AddGeneratedSyncEngine(null)` over ones registered without a key** — with singletons, a provider that validates scopes refused it or one journal was shared across every scope, and without a key it threw. A registration by type or by instance is now wrapped as well
- **`UpdateAsync` through the journaling decorator no longer fails on a row whose key is not set** — recording the update threw before the repository was called. The update now ends with the repository's own result
- **A download batch the local database refused no longer leaves blob copies owed for its rows** — the next run copied the server's blobs into rows that still held their older content
- **With `ServerWins` and delete propagation off, a row put back from the server whose parent stays out for a unique value no longer stops the sync on the local foreign key** — the row is held back with its parent
- **An upload now sends again, in the same run, a write the server refused for a foreign key or a unique value once another write has gone through** — such a write went up only on a later run, or was discarded in a last-write-wins `ServerWins` run
- **A `ServerWins` run that removes rows ahead of the download drops their entries at the same time**
- **A delete that fails is reported as `DeleteRefusedOnServer` only when a row on the server points at it** — a passing failure is now thrown instead of reported as a conflict, and the next run sends the delete again (an `AggregateException` when the check cannot read the server's rows either; see Breaking changes)
- **A new row whose key a Before hook sets while a sync is uploading is no longer dropped from the journal** — the row never reached the server. A graph save of a new row whose value-object key a Before hook sets no longer fails when the repository is wrapped for sync, and with `ServerWins`, `LocalRowChanges` no longer names a row that does not exist
- **A row whose planned delete is recreated under the same key before the upload sends it now goes up as an update** — it was sent as an insert on every run and got a spurious `DuplicateOnServer` (a `ServerWins` run overwrote the recreation instead). A row deleted and recreated, then deleted again while a sync is uploading, is now deleted on the server as well
- **A `ServerWins` run no longer drops the earlier entries of a row the application edits while the run is in flight** — a blob written before the run never reached the server, and a row deleted and recreated before the run was refused as a duplicate on every run
- **A refresh no longer fails on every run when the synchronized tables refer to each other in a foreign key cycle** — with `Force`, the unsent changes were dropped first. The fix covers the generated SQLite executor (see Added); a cycle among tables that use a wrapped executor or an `ISyncTable` of your own still fails as before
- **A sync started from a local save hook that another run fires while applying the server's rows is now refused at once** — it used to fail with `database is locked` after the busy timeout. It now throws `InvalidOperationException`, the run that fired the hook stops with it, and the batch it was applying is rolled back

## [0.3.0] - 2026-10-25

Highlights of this release:

- Names in a diagram (surrounding spaces and letter case) and identifier length limits are now handled the same way across import, editing, DDL and generated code
- DB sync no longer fails on changes you did not select or on foreign keys whose types do not match, and no longer loses foreign keys
- Fixed bidirectional sync stopping again and again on foreign keys and unique values, and losing changes
- The backends of the generated code (QuickER Repository, EF Core repository, in-memory and remote) now give the same results
- Check "Breaking changes" before upgrading

### Breaking changes

#### Code generation dialog & CLI

- **Path names such as the output folders and file names now reject more forms** — reserved device names (`CON` and so on), segments longer than 255 characters, whitespace at the start of a segment, a `.` or whitespace at the end of a segment, and segments containing `~` give an error naming the rule, so rename them
- **An output file name (`OutputFileName`) that is not a single file name now fails before generation** — choose the folder with the output folder and `CodeSubdirectory`
- **`quicker generate` now resolves column types in the diagram's target DBMS when `--provider` is omitted** — generating a Repository for a PostgreSQL, MySQL or Oracle diagram without `--repository-dialects`, and a diagram whose target DBMS names no supported dialect, now fail before generation. Scripts that relied on the old default (`sqlserver`) should pass `--provider sqlserver` explicitly
- **`quicker reverse` no longer overwrites an existing output file without `--force`** — pass `--force` to overwrite
- **A named query whose type token is a fixed-length string or binary without a length now fails generation** — give the token a length, as in `fixedstring(10)`
- **MySQL unsigned integer columns now generate unsigned C# types (`byte`, `ushort`, `uint`, `ulong`)** — a signed `mediumint` also changes from `string` to `int`. Update code that uses the properties of such columns

#### Generated code

- **A diagram whose tables or columns give the same generated type name, or the name of a type the generated code already uses, now stops at generation with an error** — rename the tables or columns it names
- **Two tables whose generated names differ only in case, such as `order_item` and `orderitem`, are now refused** — rename one of the tables
- **Entity member names that differ only in case now stop generation with an error** — rename the columns
- **A graph save now takes the children it deleted out of their parent's collection** — code that looked for the deleted rows in the collection after a save should keep its own reference to them before saving
- **`QueryBySqlAsync` on the EF Core repository now refuses a query that leaves out an excluded unbounded binary column** — select the excluded columns too, or use `SELECT *`
- **A named query whose mini DSL condition compares an integer column with a number outside the column's type is now skipped with a warning** — compare with a value inside the range
- **A projection whose result type name is a type name of the generated code is now refused** — rename the result type
- **A mini DSL string match on a GuidKey column, other than an exact `LIKE` or `=`, is now skipped with a warning** — compare with an exact match
- **PostgreSQL `time with time zone` columns now generate `DateTimeOffset`, and array columns an array of the element type (`integer[]` becomes `int[]`, and so on)** — update code that uses the properties of such columns. To write an offset other than UTC to `timetz`, set the column type in `OnModelCreatingPartial` of `QuickErDbContext`. Array columns are left out of edit models and value objects
- **Oracle `TIMESTAMP WITH LOCAL TIME ZONE` columns now generate `DateTime`** — the property type changes, but reading such a column always failed before
- **Oracle `INTEGER` and `SMALLINT` columns now generate `decimal`** — the property type changes, but reading such a column always failed before
- **PostgreSQL `interval` columns now generate `TimeSpan`, `inet` columns `System.Net.IPAddress`, and `cidr` columns `System.Net.IPNetwork`** — update code that uses the properties of such columns. `inet` columns are left out of edit models and value objects
- **SQLite `REAL` columns (types with REAL affinity) now generate `double`** — change code that uses the `float` properties to `double`
- **SQL Server `float(1)` to `float(24)` columns now generate `float`** — change code that assumes `double` to `float`
- **A stored value a value object rejects is now reported as `InvalidOperationException` naming its column on every read** — code that catches `ValueObjectValidationException` should catch `InvalidOperationException` and look at `InnerException`
- **The in-memory backend now rejects a navigation property in a query condition or ordering with `NotSupportedException`** — filter on the foreign-key column instead
- **`RemoteEntityGraph.CascadeNavigations` was removed from `QuickER.Runtime`** — call `EnumerateCascadeChildren()` on the entity instead
- **`InMemoryCascade`, `IncludeAttacher`, `InMemoryReadScope` and `InMemoryWriteScope` in `QuickER.Runtime.InMemory` are no longer public** — use the generated repositories or `InMemoryDataStore.Put` / `Snapshot` / `Find`
- **`SelectMaterializer` and `MapEntity` were removed from the `EntitySaveMetadata` of `QuickER.Runtime.EntityFrameworkCore` and of code generated for EF Core only** — use `MapEntityFromRawSql` or `ISqlExecutor.QueryBySqlAsync`
- **Type and property names made from a name that mixes kanji or kana with ASCII letters or digits now keep the kanji and kana part (`顧客ID` becomes `顧客Id`)** — update code that uses such names
- **A mini DSL `NOT` now matches a row whose column is `NULL`, as C#'s negation does** — to keep `NULL` rows out, write `qty IS NOT NULL AND qty >= 10`
- **A new row's edit model now reads an empty string or an empty byte array of a column that is not a value object as no input (null)** — a new row with no input stops at the required check of a NOT NULL column, and an empty string an `OnEntityCreated` hook sets is saved as NULL in a nullable column

#### Import and export

- **A DBML line that cannot be interpreted is now reported as an import error with its line number** — the block form `Ref { ... }` is rejected as well. Blocks such as `Project` and `Enum` are still skipped
- **The DBML export now writes standard DBML, and DBML in QuickER's earlier form no longer imports** — for an earlier file, move the settings block after the endpoints and turn `note: 'constraint name'` into `Ref "constraint name": …`

#### DB sync & DDL

- **A `SET NULL` foreign key whose referencing column is NOT NULL after the sync is now left out of the sync on SQL Server and MySQL** — on PostgreSQL, Oracle and SQLite the sync names it in the confirmation, and the DDL adds a comment before it
- **A foreign key addition or recreate whose two ends would have different types after the sync is now left out of the sync (SQL Server, PostgreSQL, MySQL, Oracle)** — make the types of both ends of the foreign key named in the confirmation match
- **On MySQL, one of two foreign keys on the same column can now be moved to another column under the same name** — no action needed
- **A change that needs a change you did not select is now left out of the sync and named in the confirmation** — select the needed change as well to apply it

#### Bidirectional sync

- **The local sync journal table gained a column, and an existing one has to be recreated** — before upgrading, run a sync so the journal is empty, then drop the table with `DROP TABLE quicker_sync_journal`
- **`SyncTableBase.CopyBinaryColumnsUpAsync` now takes the columns to send (`IReadOnlyList<string> columns`)** — code that derives from it and calls it should pass the columns to copy
- **A local save hook that skips rows the sync engine applies now stops that table's download** — return `true` without doing anything while `SyncSession.IsSuppressed` is true

#### Names in a diagram

- **Every name a diagram holds now has its surrounding spaces removed, and names that match ignoring letter case are the same name** — a diagram file with a name that has surrounding spaces is read and saved with the spaces removed
- **The properties panel no longer accepts a name that another table or column already has** — enter a different name
- **DBML, Mermaid and Excel definition document imports now reject two columns of one table with the same name** — rename the columns before importing
- **`set_unique_constraint` rejects a `name` that a constraint of the diagram already uses** — give a different name
- **DDL generation and schema-sync script generation now refuse a name the dialect cannot take (longer than the identifier limit, or on MySQL a character outside the Basic Multilingual Plane)** — shorten the name. See [Identifier length limits](docs/database.md#identifier-length-limits) for details
- **A default constraint name (`PK_`, `FK_`, `UQ_`) now ends in 8 hex digits to fit the dialect's limit, only when it would exceed the limit** — sync with a PostgreSQL database created by an earlier version shows no difference either
- **C# code generation refuses tables, columns of one table and projection fields that differ only in letter case or surrounding spaces, with an error naming them** — rename them

#### AI chat & MCP

- **The ER diagram tools now refuse a missing required argument (`table_name`, `data_type`, `relationship_type` and so on) instead of filling in a default** — pass the required arguments
- **Every tool now refuses an argument of the wrong JSON type (a number where a string is expected, `"true"` where a boolean is expected, and so on)** — pass arguments of the types the schema gives
- **`quicker mcp` no longer reads `appsettings.json` from the folder it is started in** — no action needed

#### DB import & connections

- **DB import no longer imports external tables (Oracle and SQL Server)** — the import warnings name them, and importing again lists them among the tables that would disappear in the replacement confirmation

### Added

#### Code generation dialog & CLI

- **Generation now names the columns whose C# type fell back to `string` (`geometry` and the like) and the columns declared with a negative scale**
- **Generation now warns when a NOT NULL computed column cannot be written on the mirror side (multi-target build, bidirectional sync)**
- **`quicker generate` now warns when `--provider` differs from the diagram's target DBMS**

#### Generated code

- **Generated type names that differ only in case are reported as a warning**
- **A composite primary key's column order is now recorded in `[DbTableMeta(PrimaryKeyOrder = …)]` and round-trips through C# code import and DBML** — the Mermaid export reports it as lost
- **Columns the database numbers and that refuse given values (SQL Server `IDENTITY`, PostgreSQL and Oracle `GENERATED ALWAYS AS IDENTITY`) are now left out of writes with `[IdentityColumn]`** — see [code generation](docs/code-generation-columns.md#columns-the-database-numbers)
- **The generated mappers' `AcceptSaved(editModel, entity)` now takes the result of a save back into the edit model** — call it in place of `AcceptChanges()`, and the next save does not conflict

#### Import and export

- **DBML import now reads inline references, `primary key`, and many-to-one `Ref` lines**

#### AI chat & mock generation

- **AI answers are now shown as formatted Markdown** — the "Markdown" check box switches back to the original text

#### Bidirectional sync

- **Code generation now warns when a synchronized table's primary key is a fixed-length string (SQL Server `nchar` / `char`)**
- **`SyncConflictReason` gains `ParentMissingOnServer`, `DeleteRefusedOnServer` and `UniqueValueTakenOnServer`**
- **`SyncDownloadTruncation.MissingParentTableName` and `SyncResult.LocalRowChanges` were added** — they show the parent's table where the download stopped and the local rows the sync changed on its own

#### DB import & connections

- **A connection profile can now be renamed** — the connection settings and the saved password carry over

### Changed

#### DB import & connections

- **Import warnings are now listed by kind, in the GUI and in `quicker scaffold`** — scripts that matched the old one-line warnings in stderr need updating
- **DB import now names the objects it leaves out of the diagram (such as views) and the definitions it imports in a reduced form (such as default values and automatic numbering)**
- **DB import no longer imports a table whose name contains a dot, and names it**
- **The connection dialog shows each authentication method by name, such as "Windows" and "Microsoft Entra ID"**

#### Code generation dialog & CLI

- **Value object warnings are now shown in a scrollable list**

#### Generated code

- **A graph save that deletes rows now writes the new and updated rows, then the deletions, then the rows held back, and its save hooks fire in that order** — the generated EF Core `DbContext` declares `HasIndex(...).IsUnique()` for each unique constraint
- **`GetByIdAsync`, `DeleteAsync` and the stream accessors now refuse a null key, and `ExecuteDeleteAsync` refuses a query with `Skip` or `Take`** — with `ArgumentNullException` and `NotSupportedException` respectively
- **A named-query parameter can now be named `Query` and the like, and a name that becomes a member of the request record, such as `toString`, is refused**
- **The generated entity's metadata now matches the DDL** — a bare `decimal` (SQL Server, MySQL) records the default precision, and a unique constraint on a schema-qualified table records `UQ_dbo_Orders_code`
- **The in-memory sample data now keeps the diagram's primary keys, unique constraints and foreign keys**
- **Writing an unbounded binary column from a stream now throws `ArgumentException` when the stream does not yield exactly `length` bytes** — a synchronous write to the stream of a binary download follows `AllowSynchronousIO`
- **SQL Server `BulkInsertAsync` now stores `null` even in a column that has a DEFAULT**
- **A SQLite date and time with an offset is now read as UTC on every path, and the in-memory `StartsWith` / `EndsWith` compare ordinally**
- **On SQL Server, `Query()` without `Include` now reads with a plain SELECT** — reading 200,000 rows went from 2.2 s to 0.76 s

#### AI chat & MCP

- **Links in AI answers that carry a user name (`https://user@host/`) are no longer clickable**
- **The AI CLIs are launched differently** — `codex app-server` starts in `%TEMP%\QuickER\codex`, a CLI installed in more than one form in the same folder is picked in `PATHEXT` order, and a `.cmd` shim whose path contains `%` (for Copilot also `!`) is not launched
- **A failed response from Claude Code, Codex or GitHub Copilot now shows a summary and a `Details:` line**
- **The ER diagram tools and `set_query` now note in the result the inputs they ignored or found problematic**
- **The ER diagram tools refuse empty or duplicate names and a second foreign key over the same column pairs, and give the same default constraint name as the GUI**
- **The MCP code generation tools now return results in English, and warn when `provider` differs from the diagram**

#### AI chat & mock generation

- **The mock preview keeps its data in `%LOCALAPPDATA%\QuickER\WebView2`, and a mock project can no longer be named `Design`, `Bin`, `Obj` or `Generated`**
- **In mock generation, Copilot no longer auto-approves a command that references a URL or redirects, and `save_screen` keeps the existing declarations when `entities` is invalid**

#### DB sync & DDL

- **On SQL Server and PostgreSQL, changing a primary key no longer fails on a constraint name containing symbols or on a table with the same name in another schema**
- **On Oracle, DDL and sync scripts with multi-line descriptions now run in SQL*Plus**
- **A computed column's type change can now be selected only on PostgreSQL and MySQL, and its nullability is no longer compared**
- **The sync confirmation shows the tables to rebuild and the notes in a scrollable area**
- **Sync now drops first the foreign keys that lose an end, and a primary key change makes the new primary key columns `NOT NULL`**
- **Changing the columns of a named unique constraint is now one change, and on SQLite and Oracle a unique constraint on exactly the primary key's columns is left out** — on Oracle, a sync that moves the primary key onto the columns of a unique constraint the database already has fails unless that unique constraint is dropped first
- **DDL and sync now name a SQL Server `SET DEFAULT` (1762) and a foreign key whose ends differ in length (1753), an Oracle `ON DELETE SET DEFAULT`, and an SQLite table name with a dot**
- **A composite foreign key whose column pairs differ only in order is no longer a difference, and SQL Server and MySQL write the pairs in the order of the referenced key**
- **On MySQL, altering a column keeps the column attributes the diagram does not model, and dropping a foreign key also drops the index with the same name**
- **A change in the kind of type of a column with a default value is now shown in the sync confirmation (except on SQLite), and a length written with non-ASCII digits (`varchar(５０)`) is refused**

#### Diagram editing

- **Switching the target database converts Oracle `INTEGER` and the like to `decimal(38,0)`, and warns about names the target database would refuse**
- **A new relationship now also pairs the child's primary key column that is the foreign key**
- **Deleting a table also deletes its named queries**
- **Ctrl+clicking a table while creating a relationship now cancels the creation**

#### Import and export

- **Exports, generated code, mock output and saved secrets are now written atomically** — a `name.<GUID>.tmp` file appears briefly in the target folder, and a symbolic link is replaced by a regular file
- **Re-importing from a database or an Excel definition document now keeps a table or column whose name differs only in letter case as the same one**
- **An Excel definition document written in a format this version cannot read is no longer imported**
- **Importing Mermaid or DBML into a diagram that is not empty now always asks first**

#### Diagram files

- **Table names are loaded without leading and trailing spaces, and a diagram file whose required names or types are `null` is no longer loaded**

#### Bidirectional sync

- **A table whose download stops part way no longer holds back the tables after it** — `TruncatedByTableName` is always null
- **A `DateTime` primary key is written to the journal without its kind** — a local database from an earlier version goes on working as it is

#### Settings

- **Choosing the display language that is already shown no longer asks to restart**

#### Dependencies

- **The runtime packages and mock projects require newer versions of the database libraries** — `Microsoft.Data.SqlClient` 7.1.1, `Microsoft.Data.Sqlite` 10.0.13 and `Microsoft.EntityFrameworkCore.Relational` 10.0.13. A project that pins an older version needs to raise it

### Fixed

#### DB sync & DDL

- **On Oracle, changing the primary key of a schema-qualified table, dropping its foreign key, and altering only a column's type no longer fail** — they stopped with ORA-02260, ORA-01442 and similar errors
- **On SQL Server, dropping or changing the type of a column with a DEFAULT constraint, and changing the type of a primary key column, no longer fail** — they were refused with error 5074
- **Dropping a column of a primary key or a unique constraint no longer silently drops or narrows the constraint** — this happened on PostgreSQL, MySQL and SQLite. The confirmation names each unique constraint that is dropped
- **Differences that stayed after the sync no longer appear** — they came from another spelling of the same type, a description made only of spaces, a MySQL description with emoji, an Oracle foreign key with `ON UPDATE`, and similar cases
- **DDL and sync no longer fail on duplicate foreign key names** — this happened with two unnamed relationships and with a foreign key being recreated (the new `AlterForeignKey` item)
- **On SQLite, a view or child rows without a parent no longer make the sync fail**
- **A sync that changes a column's type no longer loses the column's comment (MySQL) or collation (SQL Server, PostgreSQL)**
- **On MySQL, a sync that changes the columns at either end of a foreign key, the primary key, or a unique constraint supporting a foreign key no longer fails** — it stopped with errors 1553, 1075, 1832 and similar
- **Sync no longer drops a foreign key it cannot add back** — a foreign key whose two ends get different types (MySQL) and a change to one of two foreign keys on the same column pair (SQLite) made foreign keys disappear
- **A SQLite rebuild no longer changes a unique constraint or primary key you did not select** — changing a column's type dropped a unique constraint or changed the primary key or its order
- **Switching the target DBMS no longer produces types the DDL fails on or types that cannot hold the values** — lengths beyond the limits and `nchar(max)` are listed as unconvertible, and MySQL's unsigned integers keep their range
- **On PostgreSQL, a sync that changes a column to a type of another family (`varchar` to `integer`, for example) no longer fails**
- **Fixed a sync failure when a table is renamed in the diagram and the new table keeps the unique constraint names (SQL Server, PostgreSQL, Oracle)**
- **Fixed DDL and sync generation stopping for the whole diagram on MySQL when an `enum` / `set` column is longer than 200 characters**
- **After recalculating the diff or running the sync fails, the stale sync script can no longer be run by mistake**
- **A change the SQLite rebuild cannot apply (a unique constraint on a column dropped in the same sync, for example) is no longer reported as done** — it was dropped silently, the sync succeeded, and the same difference came back next time
- 34 more fixes (mainly dialect-specific failures, warnings and display)

#### Diagram editing

- **Delete in the column list no longer removes a column in a way that cannot be undone and does not count as an unsaved change**
- **Switching the target DBMS and importing are now abandoned when the diagram changed while the confirmation was open** — they could discard the changes made in the meantime
- **Large diagrams and long descriptions no longer freeze the window** — "Grid", undo, deleting many tables at once and other operations stalled
- **Fixed the app closing when you redo (Ctrl+Y) the removal of a unique constraint while a relationship that references it is selected**
- **Turning NULL on or off for a column that is not in the primary key can now be undone** — it was not recorded in the history and could be lost without asking, for example by the automatic reload after an outside change
- **A relationship to a table with a composite primary key no longer pairs a key column with the wrong child column** — a foreign key column went missing and the DDL rejected it, or a key column was paired with another column
- **Search no longer selects a deleted or reloaded table from stale matches** — deleting it after a reload also removed the named queries of the table with the same name
- 22 more fixes (mainly undo, creating relationships, and editing operations)

#### Diagram files

- **Restoring the auto-saved diagram no longer leads to overwriting the previous file with another diagram without asking**
- **Saving to a file whose name is 219 to 255 characters long no longer fails**
- **Save no longer overwrites a diagram file changed outside QuickER without asking** — this happened when the file was written while QuickER was reading it, or when it was put back to a version you had chosen to continue over
- 6 more fixes (mainly watching for outside changes and saving)

#### Settings

- **Removing a model from the history with × no longer closes the app when `ai-settings.json` cannot be written**
- **Settings are no longer lost when an older version of QuickER saves them, or reset to their defaults by a momentary read failure**
- 6 more fixes (mainly reporting save failures and reading settings)

#### Distribution

- **Applying an update no longer cuts off a running QuickER without the normal shutdown** — edits were not written to the recovery file, and the AI processes were left running

#### Crash handling

- **A crash now stops the processes started by AI chat and mock generation before exiting**
- 2 more fixes (mainly the crash report dialog and the crash log)

#### Startup & restart

- **QuickER no longer stays closed after you switch the display language or choose "restart now" for an update**
- 2 more fixes (mainly handling the window of a running QuickER)

#### Database import & generated code

- **Bidirectional sync no longer loses a blob a save hook wrote or a row a save hook skipped** — a skipped row stops that table's download and is reported as `SkippedBySaveHook`
- **A remote save no longer loses the values the server set, nor, on a server using the EF Core repository, the excluded blobs**
- **A graph save that deletes rows no longer fails depending on the order of the rows or the backend**
- **Queries no longer return wrong results** — the "no filter when null" condition (SQL Server, SQLite), and `CountAsync` / `AnyAsync` ignoring `Skip` / `Take`
- **Saves in the EF Core repository no longer keep failing** — an insert with key `0`, a retrying execution strategy, and a graph save that resolves 10 or more rows
- **Relationships and computed columns no longer stop generation or produce code that does not compile** — two relationships between the same pair of tables or in both directions, and the mapper for a NOT NULL value-type computed column
- **Named queries no longer produce code that does not compile** — `IN` on a value-object column, an out-of-range integer literal, a name C# cannot use, and more
- **Computed and generated columns, and temporal tables, can now be written to** — the generated INSERT / UPDATE always failed on them
- **The import no longer merges tables of the same name or fails as a whole** — tables whose names differ only in letter case on SQL Server with a case-sensitive collation and on SQLite with non-ASCII names, and SQLite tables whose names contain a dot
- **SQL Server's fractional-second precision and Oracle's `INTEGER` and similar types are now imported correctly** — in a diagram imported by an earlier version, these columns show up as a type change in the next sync
- **Queries and updates no longer always fail on a column named like a keyword (SQL Server) or on a table with no column to update**
- **EF Core no longer rewrites rows or tables outside its target** — a graph save that deleted outside the cascade, an `ExecuteDeleteAsync` that deleted only the lines, and table names with a schema
- **`Read{Column}ToFileAsync` and the HTTP blob transfer no longer damage existing content**
- **SQLite writes no longer fail with "database is locked" while another connection reads**
- **A save whose save hook writes an unbounded binary column no longer makes the next save a conflict (SQL Server) or leaves a half-written column (SQLite)**
- **A SQL Server `Query()` no longer returns `float` / `real` digits and NULL columns differently from `GetByIdAsync` / `GetAllAsync`**
- **`Include` no longer leaves navigations empty** — a primary key and a foreign key with different CLR types (SQLite, in-memory), and a `binary(n)` primary key
- **Conditions no longer give a result different from C#** — a `NOT LIKE` without wildcards and NULL rows, string matches on fixed-length SQL Server columns, SQLite's `.Date`, and `IsNullOrEmpty` / `IsNullOrWhiteSpace`
- **Switching to SQL Server no longer silently turns a string column with no length into a one-character column**
- **A `TimeOnly` value with seconds is no longer cut down to the minute when another field of an edit model is edited and saved**
- **SQLite's `Read{Column}Async` no longer returns another row's blob**
- 65 more fixes (mainly import notices, reading and writing types, and remote responses)

#### Bidirectional sync

- **A narrowed refresh no longer deletes rows outside its scope or fails every time** — it is refused with `SyncRefreshScopeException` before anything is deleted
- **Rows written to the local database while a sync runs are no longer lost to delete propagation or the download**
- **The upload no longer loses changes because of the entries of a failed write or of a row a save hook skipped**
- **A foreign key on the server or in the local database no longer stops every sync run** — this covers deleting and moving parents and children, rows whose parent is not yet in the local database, and self-referencing tables
- **A unique-value collision no longer stops every sync run** — this covers a row recreated with the same value, a value moved to another row on the server, and a second NULL in a SQL Server unique column
- **Syncing with `IncludeUnboundedBinary` no longer clears or empties the server's blobs or fails to bring them down**
- **Tables whose primary key is a `decimal`, a `TimeSpan` or a `varchar` (in a SQL Server versionless table) no longer fail every sync, fail to compile, or skip rows**
- **A delete made with a key-only stub or a stale object is no longer dropped before it reaches the server**
- 8 more fixes (mainly conflict reports, recording speed, and settings validation)

#### Code generation dialog & CLI

- **The app no longer crashes when the code generation dialog cannot save its settings, or when imported C# code has two primary-key properties that map to the same column name**
- **Editing in the query definition dialog no longer loses the PostgreSQL, MySQL or Oracle SQL added with the MCP `set_query` tool**
- 10 more fixes (mainly dialog validation and CLI reports)

#### Import and export

- **Importing an Excel definition document no longer drops columns, computed-column settings, or the order of unique constraints and primary keys** — the columns from a row with an empty column name onward, and the order in a merge import, were lost
- **DBML no longer breaks or loses names and types that contain spaces or symbols, or descriptions that contain `//`, on a round trip**
- **Mermaid no longer breaks its output or drops the rest of a name or type that contains spaces or symbols**
- **Importing Mermaid, DBML, an Excel definition document or C# code no longer gives foreign keys the same constraint name, which made the DDL fail**
- **Exporting onto the open diagram file no longer replaces the diagram with the exported content**
- 12 more fixes (mainly reading back, exporting large diagrams, and notices)

#### DB import & connections

- **A column skipped because its name differs from another only in letter case or surrounding spaces no longer passes its unique constraint or foreign key to the column that is kept**
- **Connection profiles and saved passwords no longer vanish silently when saving under the same name or after a momentary read failure**
- **A password or port is no longer mixed up so that it is sent to, or connects to, a different server**
- **A failure while writing connection profiles, or a hand-edited `connections.json`, no longer closes the app**
- 10 more fixes (mainly import warnings and connection dialog operations)

#### AI chat & MCP

- **MCP tool calls that overlap with each other or with another process no longer lose changes or fail**
- **`add_relationship` no longer gives a second foreign key between the same two tables the same constraint name, which made the DDL fail**
- **`add_relationship` now refuses an unknown `relationship_type` instead of making it one-to-many, and removing a relationship over MCP also clears the foreign key marker on the child column**
- **A saved API key that cannot be read is no longer deleted silently, for example when saving the connection settings**
- **With the API key method, the conversation no longer keeps failing after an interruption or an empty response, and tools no longer run twice**
- **Child processes such as Codex, Copilot and `claude` no longer remain after the app closes or after a failure**
- **Codex, Claude Code and Copilot responses no longer keep waiting or keep failing after a crash or a stall**
- **A failed drop, Ctrl+V or Claude Code "Recheck" no longer closes the app** — an image file larger than 32 MB is refused
- **Switching connection tabs while a response is in progress no longer leaves the window unable to send**
- 42 more fixes (mainly `set_query` checks, connection display, and attachments)

#### AI chat & mock generation

- **`mock.json` is no longer broken by a failed save, and no longer overwrites one created at the same moment**
- **A hand-edited `mock.json` no longer closes the app or makes later steps fail**
- **The mock generation window no longer freezes or closes because of an operation during a response or a failed connection check**
- **Switching mock generation conversations or closing the app no longer leaves AI back-end processes behind**
- **When the first mock generation message fails or is interrupted, the next message starts the conversation again**
- **Links in the single-HTML mock export and the design document no longer break because of screen names or the form of a link**
- **Mock project generation no longer fails with an output folder at the root of a drive (Copilot), a name with surrounding spaces, or regeneration after switching to another database**
- 21 more fixes (mainly the preview, the screen list display, and generation reports)

### Security

#### Distribution

- **The SQL Server and Oracle data access no longer brings in a vulnerable `System.Security.Cryptography.Pkcs`** — `Microsoft.Data.SqlClient` and `Oracle.ManagedDataAccess.Core` bring in versions 9.0.13 and 8.0.1, which have known denial-of-service vulnerabilities (GHSA-846f-f764-76mx, GHSA-2fmv-rv2c-59x7). QuickER, its CLI, and the `QuickER.Runtime.SqlServer` package reference the fixed version 10.0.13 to override them. A mock project for SQL Server with the Blazor target references the same version. A WPF mock project does not need the reference, because its shared framework provides the package

#### AI chat & mock generation

- **The mock project's final build no longer runs build settings the AI wrote without asking, the preview blocks downloads and external resources in embedded frames, and files outside the mock folder are no longer read**

## [0.2.0] - 2026-09-24

Highlights of this release:

- A composite primary key now keeps its own column order across DB import, editing, DDL and generated code
- DB import now carries types and constraints more faithfully, and reports what it could not carry across
- The generated base classes can now be extended with `partial` in every output mode
- Fixed data loss in bidirectional sync, and safety issues in AI CLI launching and mock generation
- Check "Breaking changes" before upgrading (it includes where settings are now stored)

### Breaking changes

#### Distribution & settings

- **Settings and working state moved to `%LOCALAPPDATA%\QuickER`** — the old folder `%APPDATA%\QuickER` is no longer read, so the display language, saved connections (including passwords), API keys, code-generation settings and the recovery snapshot all start from their defaults on first launch. To carry them over, copy the old folder's contents into the new one before the first launch

#### Code generation dialog & CLI

- **The API reference language is now chosen with `ApiDocsLanguage` (CLI: `--api-docs-lang`)** — pick `English` / `Japanese` / `Both`, including a Japanese-only output. The old key `IncludeJapaneseApiDocs` and `--api-docs-ja` are not carried over, so replace them with `"ApiDocsLanguage": "Both"`. If the GUI had the Japanese version turned on as well, choose "Both" again
- **`generate` / `scaffold` and MCP's `generate_csharp` no longer overwrite generated files that were edited by hand** — when a `.g.cs` about to be replaced has been edited since it was generated, the CLI writes nothing, lists the files and exits with code `2`, and `generate_csharp` fails with the same list (the GUI asks instead). Reformatting and line-ending conversion do not count as edits, and files generated before this version are not checked. If a script or CI job rewrites the generated files after generating them, add `--force` (MCP: `force: true`) so regeneration keeps overwriting them. See [docs/code-generation.md](docs/code-generation.md#the-generated-file-header)

#### DB sync & DDL

- **What a column's type and name may contain is now restricted** — DDL generation and schema-sync script generation refuse, naming the place, a type carrying `;`, a quote, a comment marker or a line break, or one smuggling a column clause such as `int NOT NULL`. A line break or control character in a table, column, constraint or query name now stops every generator, including C# generation. Fix the type or the name in the affected diagram

#### Generated code

- **The runtime base types now carry a `Core` suffix** — `EntityBaseCore`, `EditModelBaseCore`, `ValueObjectBaseCore`, `IValueObjectCore`, `IRepositoryCore` / `IRemoteRepositoryCore`, each back end's `…RepositoryCore`, and `MapperBaseCore`. The names the generated code writes (`: EntityBase` and the like) are unchanged. Rename any code of your own that names a runtime type directly — a `where TEntity : EntityBase` constraint, an `is IValueObject` test — to the `Core` form
- **The message and display-name hooks are gone** — the edit model's `Customize…ErrorMessage` / `CustomizePropertyDisplayName`, the value object's `Customize…ErrorMessage` / `CustomizeDisplayName`, and the entity's `CustomizeDisplayName`. Replace wording through `EditModelMessages` / `ValueObjectValidationMessages` and a display name through `GeneratedDisplayNames.Resolve`, branching on the first argument each entry now receives (the property name or the display name) to vary it per type. The default wording is unchanged
- **The mapper's `includeRemoved` argument is now required** — pass `true` when building a graph to save and `false` when building one to display (the old default of `false` left deleted rows out of the save). Code that derived from `MapperBase<,>` by hand and overrode `CreateEntityCore` and the like should move that logic to `LoadColumns` / `CompleteLoad`
- **`CheckUniquenessAsync` is now declared on the common surface `IRemoteRepositoryCore<TEntity, TKey>`** — callers are unaffected. A hand-written test double or adapter implementing a repository contract now has to provide this member
- **With value objects on, same-named columns whose C# types differ are now a generation error** — a diagram where, say, one `payload` column is `varbinary` and another is `varchar` used to unify them into one value object with a warning, which made reading the narrower column throw at run time (or silently changed comparison semantics). Align the column types in the diagram, or rename the columns so they stay apart. A length or precision mismatch alone still warns and unifies as before
- **A column named `row_state` is now a generation error when edit models are generated** — the mapper's state transfer (`entity.RowState = editModel.RowState;`) binds by name, so such a column silently rerouted it to the column property and an edited row was saved as "unchanged". Rename the column in the diagram
- **A named query can no longer take the name of a remote operation** — `SaveMany`, `Ping`, `SyncCeiling` / `SyncChanges` / `SyncKeys` / `SyncPage`, in any letter case; and two queries whose names differ only in case are now rejected as duplicates. The remote endpoints put both on the same route (routes ignore case), so every call to either answered 500. Rename the query in the diagram

#### Bidirectional sync

- **The generated sync classes and interfaces changed shape** — the per-table sync classes (`{Entity}SyncTable` / `{Entity}DirectSyncSource` / `Http{Entity}SyncSource`) are no longer generated; construct the fixed classes instead, passing a descriptor from `GeneratedSyncTables` (no change needed if you use the DI registrations). `SyncTableBase.OnLastWriteWinsUploadedAsync` is gone, and the signatures of `ISyncTable.UploadAsync` and `PropagateDeletesAsync` changed. The local database gains an acknowledgement table, `quicker_sync_ack` (created by `SyncJournal.EnsureCreatedAsync`)
- **A sync download now stops at a row with an unsent local change** — so as not to overwrite it with the server's content. `SyncResult.Truncations` reports where it stopped; resolve the conflict, or drop the entry with `SyncJournal.RemoveTableAsync`, then run the sync again

### Added

#### Diagram editing & files

- **A composite primary key now keeps and can edit its own column order** — schema import for all five dialects reads the order `PRIMARY KEY (b, a)` declares, and DDL, sync scripts and EF Core's `HasKey` emit it in that order too. A table with two or more key columns gets a "Primary key order" card in the properties panel for reordering them, and the AI tools gain `set_primary_key`, which sets the primary key together with its column order. Once a diagram states the order explicitly, reordering columns no longer changes the key's order. The DBML / Mermaid / Excel documents and the C# code import do not carry the order, and opening and saving the diagram with 0.1.0 drops it

- **The side panels can now be collapsed** — "Toolbox" (F9) and "Property panel" (F10), in the toolbar's new "View" group, hide the panels on the left and right so the canvas can use the whole window. A width you set by dragging the property panel's edge comes back when you show it again, and both states are restored on the next launch. Collapsing the toolbox while a relationship is being created also cancels that mode, because its notice and cancel button live in that panel

- **F11 now switches to full screen** — the window frame is hidden and the window fills the screen. The toolbar and status bar stay, so combining it with the panel toggles (F9 / F10) leaves you with just the canvas. It is also in the toolbar's "View" group, and it is the one display state that is not restored on the next launch. With the title bar hidden, an "Exit" button takes its place at the right end of the toolbar

#### DB import & connections

- **PostgreSQL and MySQL connections can ask for a TLS level** — pick one in the connection dialog's "Encryption (SSL Mode)" field. The default, `Unspecified`, connects exactly as before. Both drivers default to encrypting without validating the server certificate, so choose `VerifyCa` or `VerifyFull` to have it checked. What each dialect does, Oracle included, is summarized in [docs/database.md](docs/database.md)

#### Code generation dialog

- **Regenerating asks before overwriting generated files that were edited by hand** — when a `.g.cs` about to be replaced has been edited since it was generated, the dialog lists those files and writes nothing unless you choose OK. Reformatting and line-ending conversion do not count as edits, and files generated before this version are not checked

#### Generated code

- **The generated base classes can now be extended with `partial` in every output mode** — `EntityBase`, `EditModelBase<TSelf>`, the value-object bases and the `IValueObject` marker, the repository contract and implementation bases, and `MapperBase<,>` are all emitted as source, so adding a member or an interface reaches the whole generated output. The same code compiles unchanged when the runtime is referenced as a package. Additions to a repository contract must carry a default implementation. See the "Extending the generated base classes" section of [docs/code-generation-extending.md](docs/code-generation-extending.md) for how to write one
- **An enumeration-like value object is now declared with one attribute (`[DeclaredInstance]`)** — mark the `static readonly` instances of a value object and every creation path, database reads and JSON restore included, returns the declared instances, any other value is rejected as a validation error, and `GetDeclaredInstances()` lists them in declaration order. A `[Display(Name = ...)]` on the field is available as `DeclaredDisplayName`, and adding `InputText` or `ClaimsAbsent` lets a fixed string or a blank cell import as that instance. The hand-written table, `GetDefinedInstance` and the membership `OnValidate` are no longer needed (a hook still wins the lookup when you implement one), and the fields are initialized with `new(...)`, not `Create`. See the value-object section of [docs/code-generation-extending.md](docs/code-generation-extending.md)
- **A value object can claim a blank import cell as a value of its own — the `ConvertAbsentInput` hook** — `TryCreateFrom` / `CreateFrom` still answer "success with null" for a blank input (`null`, `DBNull`, an empty string), but a type whose notation writes one of its values as a blank — a flag written as a mark or nothing, say — can now implement the `ConvertAbsentInput` partial hook (a hand-written type implements `TryConvertAbsentInput` on the interface) to import the blank as an instance such as `False` instead of null. The hook applies to `TryCreateFrom` / `CreateFrom` only — an edit model's blank input and a database NULL are unaffected — and a type that does not implement it behaves exactly as before. See the value-object section of [docs/code-generation-extending.md](docs/code-generation-extending.md)
- **Value objects implement `IFormattable`** — `price.ToString("N2")`, string interpolation, and a WPF binding's StringFormat now reach the underlying value
- **The value object validation rules are now public, and four general-purpose rules were added** — the required, max-length and precision checks the generated code uses can be called from `ValueObjectRules` and the like. For `OnValidate`, digit-count, range, ASCII-alphanumeric and email-address checks were added
- **Each generated file records the QuickER version and a content hash** — every `.g.cs` gains `// Generated by QuickER x.y.z` and `// Content hash: sha256:…` lines after `// <auto-generated />`, and the API reference gains the version line. The first regeneration adds these two lines to every file

#### Distribution & settings

- **The Settings button (⚙) has an About QuickER entry** — it shows the version, the .NET runtime, the copyright and links to the repository and the documentation, and copies the version details for bug reports with one click

### Changed

#### Diagram editing & files

- **The display toggles have moved into a "View" group on the toolbar** — "Descriptions," "Nullability" and "Compact" now live in the popup that button opens, together with the two new panel toggles. The popup stays open while you flip them, so the toolbar stays on one line as more toggles are added

- **Diagrams now open at 100%** — a diagram too large for the window used to be shrunk to 80%, which made the text hard to read. It now stays at actual size and you scroll to the rest. This covers opening, importing, DB import, AI generation and session restore. Rearranging, on the other hand, is about checking the result, so the three arrange commands and "Fit to window" shrink until the whole diagram fits (down to 50%, the same floor as manual zoom; "Fit to window" previously stopped at 80% and did not show all of a large diagram). A diagram that does not fit now starts at its top-left corner instead of its center

#### License

- **The permanent commercial-use grant for the basic generation of Entity / EditModel / Mapper is withdrawn for future versions** — the additional grants in [LICENSE-NC.md](LICENSE-NC.md) (QuickER-specific terms version 2.0) now fold into a single interim grant, so any feature may become paid in a future version. The current release remains free for everyone, commercial use included. QuickER 0.1.0 keeps the version 1.0 terms

#### Distribution & settings

- **The startup update check can now be turned off** — toggle it from the toolbar's Settings button (⚙), which also now holds the language choice. Turning it off means the app never contacts GitHub at startup

#### Code generation dialog

- **The completion dialog now lists the files it wrote**
- **The single-file output mode can now be picked while layer-folder output is still on** — picking it clears the layer-folder checkbox

#### Generated code

- **The in-memory repository now enforces the diagram's UNIQUE constraints** — a write a real database would refuse is now refused in memory too, with an `InvalidOperationException`. The user-defined checks in `CollectCustomUniquenessChecks` and seeding are not covered
- **A NOT NULL excluded binary column is now required input only while the row is new** — the edit model's validation now stops, naming the column, an INSERT that was always going to fail against the database. If you insert and then write the body with `Write{Column}Async`, give the insert an empty value
- **`[Column]` is now emitted regardless of `IncludeDataAnnotations`** — the runtime treats only a property carrying this attribute as a column
- **Repeated query execution is faster** — an expression tree is no longer compiled on every call. Measured against SQLite, a projection query or a query with a value-object condition is now roughly 2.5-3x faster
- **The amount of generated code is reduced** — boilerplate in the edit model and mapper (roughly 30% less), the repository, DI registration, the remote server endpoints and sync moved to the fixed runtime. No observable behavior changes

### Security

#### AI chat & mock generation

- **Launching an AI CLI installed as a `.cmd` shim through npm no longer lets an argument run as a separate command** — each argument is now protected from `cmd.exe`'s interpretation, and an argument carrying `%` or a line break, which cannot be protected, is refused. The CLI and `cmd.exe` are now launched by full path too. Copilot is launched by the SDK itself, so only the resolved executable path can be checked (see the "Notes" section of [docs/ai-chat.md](docs/ai-chat.md))
- **The Codex chat can no longer read the contents of the folder QuickER was started from** — it now gets a throwaway temporary folder, read-only, matching the Claude Code and Copilot chats
- **A Codex sign-in URL is now opened only when it is `http` or `https`** — any other URL no longer starts the default app for it; the chat's status line reports it instead
- **The mock project's final verification build no longer silently runs a build setting the AI left behind** — it now deletes `obj` / `bin` before building and closes further paths MSBuild loads automatically. For Codex and Copilot, if anything outside UI-layer sources and static assets was added or changed, it shows the full list and asks whether to run the build; cancelling finishes with the project unverified
- **What mock generation auto-approves for the AI is narrower now** — for Copilot, a command whose paths cannot be read is approved only when it is entirely `dotnet`, and a declined command is written to the generation log. For the API key method, a path spelled differently (a trailing `.` or space, or a short name such as `GENERA~1`) can no longer write into a protected folder

#### CLI & MCP

- **The MCP `generate_ddl` tool now writes only to a `.sql` file** — its parent folder must already exist too. The write is now atomic

#### Generated code

- **A binary-column upload now rejects an oversized declared length with a 413 before the write runs** — previously, declaring a huge length without sending a body was enough to trigger a storage reservation
- **A form feed character (U+000C) in a table or column description can no longer break the generated code across lines** — it is folded into a space, the same as a line break. It used to survive the folding and become a real newline during rendering, splitting the XmlDoc comment or attribute literal it sat in — which let a description place its own member declarations into the generated code in some configurations

#### Distribution

- **The release-building workflow's actions are now pinned to commit SHAs** — so a moved upstream tag cannot change what the build and publish steps do. The distributed artifacts are unchanged
- **`QUICKER_UPDATE_FEED`, which redirects the update feed, now only works in a Debug build** — a shipped build always reads the official update feed alone

### Fixed

#### Diagram editing & files

- **The open file's external changes are no longer missed or overwritten without asking** — saving now compares the disk content beforehand and asks if it changed externally, and asks as well before writing back over a file saved in a newer format — including when a Schema JSON export targets one. Also fixed: watching stopped after a burst of changes, and an external write landing right after a save could be missed
- **An external change arriving mid-drag no longer corrupts the diagram or the undo history** — an in-progress move, resize or rubber-band selection is now cancelled back to where it started. A dialog that is already open is not closed
- **A diagram file with a duplicated table or column identifier is now refused instead of being loaded** — it used to load but could not be saved, and switching the target DBMS ended the application. The message names the table, the column and the duplicated identifier. A file that cannot be loaded now also reports what kind of problem it has (invalid JSON, for one)
- **A file saved immediately before a power loss no longer comes back empty**
- **Fixed memory use growing and stray items appearing in the undo history each time a diagram was reopened or imported**
- **A failing Undo or Redo no longer removes the operation from history**

#### DB import

- **PostgreSQL import now reads a column's actual declared type** — `numeric(10,-2)`, the length of `bit(8)`, the unit of `interval`, and an array's element type are now imported correctly. A table whose connecting role has no column privileges no longer imports with zero columns, and a partitioned table no longer disappears whole. Affected columns show up once as a change when re-imported into an older diagram
- **Oracle import no longer imports a `DISABLE`d constraint, a temporary table or a materialized view, and now keeps `NUMBER(10,-2)` and `VARCHAR2(50 CHAR)`** — switching a column with a negative scale to SQL Server, MySQL or SQLite reports it as unconvertible
- **A foreign key pointing outside the imported scope, and two same-named tables differing only in letter case, are now handled correctly** — MySQL used to wire an out-of-scope foreign key to a same-named table by mistake, and PostgreSQL / Oracle / MySQL mixed the columns of same-named tables. Both cases are now skipped with a warning instead
- **The DB import now lists at completion what it could not carry across** — a flattened domain type, an out-of-scope foreign key, unreadable columns, a name collision, a lost partition, and a type that cannot be written into DDL. `quicker scaffold` writes the same list to standard error
- **An SQLite composite foreign key that omits its referenced columns is now imported with the correct column pairs**

#### DB sync & DDL

- **Syncing a description or a column order on MySQL no longer wipes the column's other attributes** — `DEFAULT`, `AUTO_INCREMENT`, the collation and the like are now rebuilt from the live definition. A type change you had not selected is no longer applied along with it either
- **A MySQL sync script no longer drops a foreign key nobody asked about**
- **A table created by a schema sync now carries its UNIQUE constraints** (SQL Server / PostgreSQL / MySQL / Oracle)
- **A sync script is no longer split apart by a description containing a line holding only `GO` or `/`** (SQL Server / Oracle)
- **A name containing a symbol or a line break no longer breaks the output** — a table or column name carrying a quote character, `'`, `$$`, `"`, `\`, `<` or a line break used to break DDL, sync scripts, generated code, XML doc comments, and the DBML / Mermaid output. A backslash in DBML now survives the round trip too

#### C# code import

- **What could not be imported is no longer silently dropped** — a table whose columns cannot be restored at all is now kept with zero columns, and dropping a primary key column or a relationship endpoint is now named in a warning. Also fixed: a referential action written as a number was misread, and a many-to-many relationship's metadata could carry over onto a one-to-many
- **A column's type spelling no longer changes across a C# code import round trip** — a type that collapses onto another spelling, such as `datetime` or `numeric`, now also records the original spelling in `[DbColumnMeta]`, and import restores it. It used to be rewritten, and the next DB sync then emitted a needless `ALTER COLUMN`

#### Generated code

- **CRUD against a schema-qualified table (such as `sales.orders`) no longer fails at run time**
- **A property added through `partial` no longer lands in the SQL as a column** — only a property carrying `[Column]` is treated as a column now. In a configuration that uses EF Core, add `[NotMapped]` to an added property
- **A sub-second part of a date/time column is no longer lost when editing a different column** — the edit model's input string now displays it too
- **A blank input now clears a numeric, date/time, bool or binary column without value objects** — the confirmed value becomes null and the required check decides whether that is acceptable, the same rule the value-object columns already followed. It used to become a conversion error (a binary column, an empty array), so a nullable column could not be set back to NULL from the screen
- **A removed row with an empty required field no longer makes the save throw** — the mapper now skips a removed row's absent non-key values instead of requiring them, so `Validate()` returning true and the save agreeing are one and the same. The key is still required: a delete needs it
- **`AcceptChanges` now cleans up after saved deletions** — a row left in the collection by `MarkRemoved()` leaves the collection instead of coming back as an ordinary row, and a row set aside by `Remove()` becomes Added again, cascade descendants included, so adding the same instance back inserts the whole graph (it used to stay Removed and never be saved). A single cascade child stays Removed on the navigation property; assign null to it after the save
- **A reload during a row edit no longer lets `CancelEdit` roll the loaded values back** — the mapper's load abandons an in-progress row edit, so a cancel arriving afterwards is a no-op instead of restoring the stale pre-load snapshot
- **A value object over MySQL's `tinyint` (`sbyte`) now carries the comparison operators** — it used to derive from the equality-only base, so `OrderBy` on such a column threw at run time
- **A binary value object can now be created from a Base64 string through `TryCreateFrom` / `CreateFrom`** — the same notation the edit models accept. A malformed string is an ordinary conversion error, not an exception
- **A diagram with a column named like `foo_snapshot` next to `foo` generates again** — the generator kept reserving a per-column snapshot member that no longer exists (row-edit snapshots live in one base array), so the legitimate pair was refused as a collision
- **`HasErrors` now raises `PropertyChanged`** — a binding to it (a save button's IsEnabled, say) updates together with the errors, the way `HasChanges` always did
- **An edit-model child collection whose accessor returns null counts as empty** — validation, error collection and accepting changes no longer throw while a lazily initialized collection is still null (the same rule a single child always had)
- **`CreateEntity(editModel, includeRemoved: false)` now leaves a removed single cascade child out as null** — collection elements were filtered, a single child was not
- **A culture clone with a customized `LongTimePattern` renders date/time input strings with its own pattern** — the pattern cache is keyed by the pattern text now, so the clone no longer collapses onto the original culture's cached entry
- **`GetDeclaredInstances()` no longer exposes the registry's internal array** — casting the list back to an array and writing into it can no longer corrupt the shared set
- **Fixed a row whose deletion had been undone still being deleted on save after `Clear()` on an edit-model collection**
- **`ValidateUniqueAsync` no longer queries the database for a row marked for removal**
- **An invalid paging argument on a named query is now a 400 instead of a 500**
- **Fixed the server file's name drifting from the main file's when generating remote services with single-file output**
- **A projection query on a table under bidirectional sync no longer breaks the generated code** — the journaling decorator rebuilt the query methods a second time, the projection's DTO name tripped the build-wide duplicate check, and the delegating method silently vanished (CS0535)
- **A foreign key referencing a column that is not the parent's primary key now joins to that column in EF Core too** — the Fluent configuration emits an explicit `HasPrincipalKey`. EF Core's default silently joined it to the primary key: with matching CLR types, `Include` returned wrong rows; with differing types, the whole DbContext failed model validation. The other backends already joined by the column pair
- **A table without a primary key no longer makes the whole EF Core DbContext throw on first use** — it is excluded from the model (no DbSet, and navigations to it are ignored) and a Warning diagnostic names it: the same line the repository generation already draws for such tables
- **Two named queries on different tables can no longer collide on the server-side request record name** — the record is now named `{Repository}_{Operation}Request` (it is private; nothing on the wire changes)
- **`RepositoryDialects` written in a different letter case (`SQLite`) no longer produces uncompilable output** — the spelling is normalized to the canonical one instead of mixing one dialect's base classes with the other's usings without a diagnostic
- **An IN search on a nullable value-type column now compiles** — the parameter list is lifted to the nullable element type once at the start of the method (`IReadOnlyList<int>` against an `int?` column used to be a CS1929 in the generated code)
- **A named query whose DSL condition cannot type-check no longer breaks the whole generated assembly** — a condition whose emitted C# could never compile (`name > 'M'` ordering a string column, a `CONTAINS` on a numeric column, a fractional literal against an integer-backed value object, a parameter typed by a different column's value object, and the like) is now detected at generation time: the query is skipped with a warning naming the query, the table, the column and the offending operand, and every other query and file generates as before — the same treatment a dangling column reference already received. Nothing that used to compile is newly rejected (an integer column compared with `1.5` still widens to double, for instance). The MCP `set_query` tool still saves such a condition — the file-based server has no dialect type mapper to resolve column types with — and the generation-time warning is where it surfaces (noted in [docs/mcp.md](docs/mcp.md))
- **When repositories are not generated, the dialect selection (`RepositoryDialects`) no longer affects the output** — an EF Core-only run now produces byte-identical output with or without dialect dictionaries; `[SqlColumnType]` attributes and type-unification Info diagnostics used to leak in
- **Ordered comparisons (`<` / `<=` / `>` / `>=`) on a nullable value-object column no longer return NULL rows on the in-memory executor** — value-object comparison operators order null as the smallest value, so only the in-memory backend disagreed with SQL and EF Core (where NULL rows drop out); the emitted condition now carries an explicit "column is not null" premise
- **Equality against a `byte[]` column now matches by content (byte-wise) on the in-memory repository** — `Query()` predicates, DSL equality and uniqueness checks over `byte[]` members are covered; reference comparison combined with the store handing out cloned arrays meant nothing ever matched
- **Raw-SQL parameter matching is now case-sensitive (the same rule the runtime binder uses)** — `@CustomerID` used to match a declared `customerId`, so generation passed and every execution failed; it is now reported as undeclared (warning, that query skipped) plus unused (warning only)
- **A wildcard-less `NOT LIKE 'abc'` no longer matches NULL rows** — it used to fold into a negated equality where the column-side NULL compensation applies, departing from LIKE semantics (a NULL row matches in neither direction); chained prefix `NOT`s now also fold by parity
- **`ValidateUniqueAsync` no longer checks the CLR default (0) when a value-type constraint member has no input** — an unset value-type member cannot carry its unset state onto the entity, so the check now answers true without querying (it is advisory while the required check blocks the save)
- **Named-query definitions that would emit uncompilable code are now diagnosed at generation time** — a parameter named after a C# reserved keyword (`class` and the like), a parameter named `Query` (it hides the repository's `Query()` member), and a projection field named after its result type are generation errors; an IN-list lift variable colliding with a parameter name (`idsValues`) is renamed automatically
- **Numeric literals in DSL conditions accept ASCII digits only** — a full-width digit (`５`) used to pass straight into the C# literal and break compilation; it is now a condition validation error. String literals also escape characters the renderer would turn into real line breaks (U+2028 and friends)
- **Referential actions (ON DELETE) now map to EF Core's DeleteBehavior according to measured behavior** — everything but Cascade used to collapse into `Restrict`; now `SET NULL` → `SetNull`, `NO ACTION` → `NoAction` (client behavior identical to Restrict), and `SET DEFAULT` → `ClientNoAction`. On a SET DEFAULT diagram, deleting a parent through EF used to update tracked children's foreign keys to NULL instead of letting the database apply the default
- **A SQL local variable declared with `DECLARE` in raw SQL is no longer reported as an undeclared parameter** — multi-declarations (`DECLARE @a int, @b int`), initializers, and table variables are recognized; valid queries used to be skipped on the false positive
- **A condition or ordering left on a raw-SQL / manual query is now announced with a warning instead of being silently ignored** — the WHERE / ORDER BY belong to the SQL (or the implementation); generation continues
- **Consecutive blank lines inside a raw SQL verbatim literal are no longer rewritten at generation time** — user SQL containing blank lines inside a SQL string literal used to change silently (blank-line runs outside literals still fold to one, as before)
- **An extremely complex condition (more than 200 ANDs / ORs / NOTs / parentheses combined) is now a validation error instead of a process-killing StackOverflow**
- **A DSL projection that declares a non-nullable field over a nullable value-type column no longer breaks the whole generated assembly** — the combination always fails with CS0266, so the query is skipped with a warning (same treatment as the DSL type check)
- **The raw-SQL single-row body's local (`items`) no longer collides with a parameter of the same name** — it is renamed with a trailing `_` when taken
- **API reference (.g.md) table cells no longer show C# literal escapes (`\"` and the like)** — table-name and description cells now carry the diagram's raw values with only Markdown hardening (pipe escaping, newline folding)
- **An unsupported repository dialect combined with layered output is now reported as a diagnostic instead of an exception** (reachable only through direct library calls)
- **An invalid `RepositoryNamespace` no longer blocks generation in single-dialect non-split layouts where it is unused** — category namespaces are validated only in configurations that actually consume them (split mode, or the non-split multi-dialect layout)

#### Bidirectional sync

- **Fixed sync losing server changes or local edits** — an uploaded row's new version could step over an unfetched change, so that change never came down again. Also fixed: the same run's download overwriting the local edit of a row it had just reported as a conflict, and an upload interrupted part way causing a false conflict or overwriting with a stale value
- **`SyncConflictPolicy.ServerWins` now restores a discarded row's content from the server** — a local edit to a row nobody else had touched used to survive being discarded
- **Delete propagation and acknowledgement matching no longer miss rows on tables with a decimal primary key** — the key-to-text conversion now normalizes the scale (no trailing zeros); SQL Server returns `1.50` rescaled to the declared scale while the local SQLite mirror returns `1.5` as written, so the same row counted as two different keys
- **A table name with two schema qualifiers (the `dbo.sync.orders` shape) is now quoted in sync SQL by the same rule as CRUD and DDL (split at the first dot only)**

#### AI chat & mock generation

- **Fixed the Claude Code chat starting a new session on every turn with `claude` installed through npm** — a multi-line system prompt was cut short, taking the `--resume` / `--model` arguments after it with it
- **The AI tools now make a primary key column NOT NULL through every host** — only the external MCP server used to be able to write a nullable primary key column into the diagram
- **Generating a mock project into an output folder that already holds a project now asks before overwriting**
- **Mock project generation now handles interruption, timeout and app exit correctly** — an interruption under Claude Code is now reported as an interruption, and the final verification build is aborted after 10 minutes. Closing the app now interrupts the AI chat and mock generation child processes too
- **Fixed the mock project artifact check and log display** — the check now looks only inside the generated project folder and no longer fails on an unreadable subfolder. The log display no longer slows down during a long generation

#### CLI & MCP

- **A failed MCP tool call is now returned as an error (`isError`)**
- **`quicker reverse` now creates the output folder**
- **`quicker reverse` no longer overwrites a diagram saved in a newer format** — it writes nothing and exits with code `2`; add `--force` to overwrite it anyway

## [0.1.0] - 2026-08-30

Initial public release.

### Added

- **Visual ER design** — crow's foot notation, one-to-one / one-to-many / many-to-many, composite primary keys, FK referential actions, comprehensive undo/redo, and a large-diagram canvas UX (zoom / pan / search / minimap)
- **Multi-DB support** — schema import, diff sync, DDL generation, and automatic type conversion on dialect switch, across five dialects (SQL Server / PostgreSQL / MySQL / Oracle / SQLite)
- **C# code generation** — Entity / EditModel / Mapper, plus a 3-way data-access choice: none / the QuickER Repository / the EF Core Repository (the same interfaces, swappable with a single DI registration line). Value objects, named queries, remote contracts and HTTP + JSON services, and a runtime NuGet package reference mode are optional
- **Bidirectional sync** — optionally generates the engine that keeps a local SQLite copy in step with a SQL Server database, over a direct connection or HTTP, with a fast full reload for the first build and for recovery
- **AI chat and mock generation** — create and edit diagrams in conversation (OpenAI API / Anthropic API / an OpenAI-compatible local LLM / Codex / Claude Code / Copilot), generate web screen mockups from the ER model, and optionally scaffold a runnable Blazor or WPF mock project
- **MCP server** — `quicker mcp` exposes diagram editing and code generation to external AI agents over stdio
- **Import/export** — DBML / Mermaid / Excel definition documents / HTML definition documents / schema JSON / PNG / SVG / vector printing
- **CLI** — `quicker generate` / `quicker scaffold` / `quicker reverse` / `quicker mcp`
- **Working samples** — `samples/ec-order` (SQLite, no external database required) and `samples/ec-order-remote` (three-tier over HTTP + JSON)

Distributed as a GUI (Setup.exe and Portable zip, in a full self-contained channel and a lite framework-dependent one) and as NuGet packages (`QuickER.Cli` as a dotnet tool, plus the runtime packages `QuickER.Runtime` / `.SqlServer` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.AspNetCore` / `.Sync`).

The repository is mixed-license: the core is MIT, while the AI features, the code generation, the CLI, and the MCP tool-execution host (8 projects) are PolyForm Noncommercial 1.0.0 plus additional grants — currently free for everyone including commercial use, with commercial use of the basic code generation granted permanently. The terms are in [LICENSE-NC.md](LICENSE-NC.md); [LICENSING.md](LICENSING.md) explains them in plain language.

[Unreleased]: https://github.com/kokko-labs/QuickER/compare/v0.10.0...HEAD
[0.10.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.10.0
[0.9.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.9.0
[0.8.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.8.0
[0.7.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.7.0
[0.6.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.6.0
[0.5.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.5.0
[0.4.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.4.0
[0.3.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.3.0
[0.2.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.2.0
[0.1.0]: https://github.com/kokko-labs/QuickER/releases/tag/v0.1.0
