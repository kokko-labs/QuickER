# Columns the database fills in

*English | [日本語](code-generation-columns.ja.md)*

This page is part of [Using the generated code](code-generation.md) and covers the following sections.

- [Comparing columns whose values the database produces](#comparing-columns-whose-values-the-database-produces)
- [rowversion columns and optimistic concurrency](#rowversion-columns-and-optimistic-concurrency)
- [Computed / generated columns](#computed--generated-columns)
- [Columns the database numbers](#columns-the-database-numbers)
- [Tables with triggers](#tables-with-triggers)
- [Excluding unbounded binary columns (`ExcludeUnboundedBinaryColumns`)](#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns)

## Comparing columns whose values the database produces

The database produces the values of three kinds of columns, and the generated code handles them as follows.
The three sections after this one describe each kind in detail.

| Item | [rowversion columns](#rowversion-columns-and-optimistic-concurrency) | [Computed / generated columns](#computed--generated-columns) | [Columns the database numbers](#columns-the-database-numbers) |
|---|---|---|---|
| Columns covered | SQL Server `rowversion` / `timestamp` | Computed, generated and virtual columns that DB import brings back | Columns with automatic numbering that refuses given values, marked by DB import |
| Marker attribute | `[StoreGeneratedColumn]` | `[ComputedColumn]` | `[IdentityColumn]` (non-key columns only) |
| QuickER Repository INSERT / BulkInsert / UPDATE | Left out by the SQL Server engine only | Left out on every dialect | Left out on every dialect, except a primary key column |
| SELECT | Read | Read; right after a save the entity keeps its value from before the save | Read; right after a save the entity keeps its value from before the save |
| EF Core mode | `IsRowVersion()` | `ValueGeneratedOnAddOrUpdate()`; read back after the save | `ValueGeneratedOnAddOrUpdate()`; read back after the save |
| In-memory repository | Mimicked with a monotonically increasing 8-byte pseudo version | Not computed (an ordinary column) | Not numbered (an ordinary column) |
| Edit model | Not required | Not required | Not required |
| Primary key | A diagram that makes it the primary key is a generation error | A diagram that makes it the primary key is a generation error | Not left out of writes; a warning names it when you generate repositories |
| C# reverse engineering | Not restored (no `[DbColumnMeta]` token) | Round-trips through `[ComputedColumn]` | Round-trips through `[IdentityColumn]` |
| SQLite mirror in a multi-target build | The SQLite engine writes it as an ordinary binary column | Values are not carried | Values are not carried |
| Optimistic concurrency | Doubles as the concurrency token | — | — |

## rowversion columns and optimistic concurrency

A table with a rowversion column (SQL Server's `rowversion` / `timestamp`) is written differently in two respects.
The database assigns the value, so the repository never writes the column, and the assigned value serves as the concurrency token the save compares against.
Neither has anything to turn on.
A table without such a column gets neither.

### Store-generated columns (rowversion / timestamp)

A column whose value the DB generates gets the marker attribute `[StoreGeneratedColumn]` on its generated Entity property, and is automatically excluded from INSERT / BulkInsert / UPDATE in the QuickER Repository.
The attribute is applied to any column the type mapper recognizes as a row-version column (SQL Server's `rowversion` / `timestamp`), regardless of the generation options.

- **Never written.**
  The DB assigns these columns' values, so the repository writes no explicit value.
  Attempting an explicit insert makes SQL Server return `Cannot insert an explicit value into a timestamp column.`, and the exclusion avoids that runtime error.
- **Read on SELECT.**
  They are included in the results of `GetByIdAsync` / `GetAllAsync` / `Query()`, and you can read their values as a concurrency token.
- **Not applied in EF Core mode.**
  The Fluent configuration's `IsRowVersion()` already treats them as store-generated.
- **They double as the table's concurrency token.**
  Saves compare the version the entity was read with against the current row (see the next section).
- **Not required in edit models.**
  The DB assigns the value, so a new row leaving it empty is normal; saving without input keeps the entity's current value
- **A diagram whose primary key is a rowversion column is a generation error.**
  The column is always left out of INSERT / UPDATE, so the generated INSERT could not send the key, and the row's identity would rest on a value that changes on every update
- **The write exclusion is SQL Server's alone.**
  Only SQL Server assigns the value, so only its engine excludes the column.
  In a multi-target build (`--repository-dialects sqlserver,sqlite`) the SQLite engine writes the same column with INSERT / BulkInsert / UPDATE like any other binary column, which is how a local copy mirrors the version the server assigned.
  See [Multi-target repositories](code-generation-backends.md#multi-target-repositories-sqlserver--sqlite).

### Optimistic concurrency (rowversion)

A table that carries a rowversion column is saved with optimistic concurrency, and there is nothing to turn on.
The version the entity was read with is compared against the current row, and a save that lost the race is rejected instead of silently overwriting someone else's change.

`UpdateAsync` and `SaveAsync` take an optional `ConcurrencyMode`:

| Mode | Behaviour |
| --- | --- |
| `Optimistic` (default) | The write is guarded by the version. A row someone else changed first is rejected with `SaveConflictException`. |
| `ForceOverwrite` | The version guard is dropped (an explicit last-write-wins). |

```csharp
// Guarded by the version the entity was read with; losing the race throws SaveConflictException
await repository.UpdateAsync(order, cancellationToken: ct);

// Explicit last-write-wins
await repository.UpdateAsync(order, ConcurrencyMode.ForceOverwrite, ct);

// A graph save guards the updates and deletes inside the graph the same way
await repository.SaveAsync(order, cancellationToken: ct);
```

`SaveConflictException` carries the material a retry needs, so the message never has to be parsed.
It exposes `Reason` (`NotFound` when the row is gone, `Modified` when the row is there but its version moved on), `EntityTypeName`, and `Key`.
The same details survive the remote transport (HTTP 409), so a caller reads the same properties against a direct and a remote repository.

The usual answer to a conflict is to reload and reapply.

```csharp
try
{
    await repository.UpdateAsync(order, cancellationToken: ct);
}
catch (SaveConflictException ex) when (ex.Reason == SaveConflictReason.Modified)
{
    var current = await repository.GetByIdAsync(order.OrderId, ct);   // Read the version that won
    current!.Memo = order.Memo;                                       // Reapply this user's edit on top of it
    await repository.UpdateAsync(current, cancellationToken: ct);     // Now guarded by the fresh version
}
```

Reload-and-reapply is the honest answer when the two edits can be merged.
`ForceOverwrite` is for when they cannot and this write is meant to win regardless: it skips the guard on the first attempt, so nothing is read back and nothing is merged.

- **A missing row and a stale version are different outcomes.**
  A single `UpdateAsync` returns `false` when the row no longer exists, and throws `SaveConflictException` when the row is still there but its version moved on.
  A graph save's `InsertWhenUpdateMissing` draws the same line: a missing row switches to an INSERT, while a stale version is reported as a conflict, because switching that to an INSERT would turn the conflict into a primary-key violation.
- **A graph save guards deletes as well**, and a single conflict rolls the whole save unit back.
  The in-memory repository reaches the same result differently: it stages its writes and publishes them in one go, so a failed save simply never reaches the store.
- **The in-memory repository verifies again when it publishes.**
  Save hooks run outside the store lock, so a row the save started from may have been written by someone else in the meantime; publishing rejects that with a `SaveConflictException` and leaves the other writer's row untouched.
  A type without a rowversion column is not verified at that point, since without a concurrency token the store's contract stays last-write-wins, and `ForceOverwrite` waives the verification for the same reason.
  A row the save inserts is always verified, because a primary key taken meanwhile is a duplicate key rather than a concurrency decision.
  Whether the row is still *there* is settled before its version is, and independently of both the mode and whether the type carries a version column at all.
  A row deleted meanwhile is reported as `SaveConflictReason.NotFound`, since a version comparison against a row that no longer exists cannot say anything about it, and a staged delete for such a row is not a conflict unless the save requires every operation (`RequireAllOperations`).
- **The new version is written back.**
  After a successful insert, update, or graph save, the entity holds the version the database assigned, so the same instance can be saved again without being re-read.
  A save hook's `AfterSaveAsync` runs before the commit and therefore still sees the old version.
  When an After hook changes a value of a saved row and the save writes that row once more, the entity gets the version of that last write (see [Changing row values in a hook](code-generation-saving.md#changing-row-values-in-a-hook)).
  When an After hook writes an unbounded binary column through its context, the write moves on the version of the row it touches, so the QuickER Repository for SQL Server reads the versions of the rows the save wrote again before the commit and writes those back after it.
  Only the rows the save wrote are read again: a row of the graph the save left alone keeps the version it was read with, so read it again before saving it if a hook wrote it.
  Of those, only the rows a hook wrote a blob to are read again when the table has an integer or `Guid` key; for a text or binary key, which SQL Server compares by collation or pads, every row of that type the save wrote is read again.
  A row read again this way hides a change that raw SQL from the same hook made to it, so the next save of that instance writes over that change.
  Raw SQL from After (`ExecuteSqlAsync`) reads nothing again, since it may have changed any column: when it writes a row the save wrote, the next save of the same instance reports a conflict, so read the row again before saving it.
  On SQLite, which carries no row version, that next save writes over the columns the hook set.
- **Every backend follows the same contract.**
  The QuickER Repository guards the statement with `WHERE ... AND <rowversion> = @original` and reads the new version back in the same transaction as the write.
  EF Core uses its own concurrency token (`IsRowVersion()`) and converts `DbUpdateConcurrencyException` into the same exception.
  The in-memory repository emulates the database with a monotonically increasing 8-byte token.
  The HTTP remote client carries the mode in the request and writes back the versions the response returns.

#### Known limitations

- Only SQL Server has a `rowversion` type, so the QuickER Repository applies this to the `sqlserver` dialect only.
  A diagram targeting SQLite (or another dialect) alone has no such column and is unaffected.
  A multi-target build that includes `sqlserver` does share the column with the other dialects, but only the SQL Server engine guards with it (see [Multi-target repositories](code-generation-backends.md#multi-target-repositories-sqlserver--sqlite)).
- `BulkInsertAsync` uses `SqlBulkCopy`, which cannot return generated values, so the entities keep whatever version they had.
  Re-read them when a later update needs the version.
- Deleting a row that is already gone is asymmetric between the backends.
  The QuickER Repository tolerates it silently, while a graph save on EF Core reports it as `SaveConflictException`.
  That includes a delete the same save follows with an insert of the same key: when another writer removed the row first, the QuickER Repository and the in-memory repository write the new row, and EF Core reports `NotFound`.
  A save with `SaveOptions.RequireAllOperations` reports it as `SaveConflictException` with `Reason` `NotFound` on every backend (see [Requiring every operation](code-generation-saving.md#requiring-every-operation-requirealloperations)).
- A rowversion column carries no `[DbColumnMeta]` token, so C# reverse engineering does not restore it; declare it in the diagram.
- **Deleting by key is not guarded.**
  `DeleteAsync(id)` takes a key rather than an entity, so there is no version to compare it against and the row goes whatever its current version is.
  Where a delete has to lose the race it lost, mark the entity `MarkRemoved()` and save the graph, since a graph save guards its deletes with the version the entity was read with.
- Raw SQL (`ExecuteSqlAsync` and friends) and the stream accessors for unbounded binary columns are direct operations and are not guarded.

## Computed / generated columns

DB import carries a computed column (SQL Server), a generated column (`GENERATED ALWAYS AS` on MySQL / PostgreSQL / SQLite) or a virtual column (Oracle) into the diagram as a read-only column without its expression (see [import warnings](database.md#import-warnings)).
The generated entity property carries the marker attribute `[ComputedColumn]`, and the column is treated as follows.

- **Writes leave it alone.**
  The database derives the value from an expression, so the QuickER Repository excludes the column from INSERT / BulkInsert / UPDATE on every dialect (a real database rejects an explicit write).
  Unlike the rowversion exclusion, this does not depend on the dialect
- **SELECT still fetches it.**
  The derived value is readable on the entity.
  The QuickER Repository does not read the column back after INSERT / UPDATE, though, so right after a save the entity still carries the value it had before the save (the default value for a new row).
  The derived value arrives with the next fetch (EF Core mode does read it back through `ValueGeneratedOnAddOrUpdate`, so the backends differ here)
- **An [excluded unbounded binary column](#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns) that is computed gets the read side only.**
  `Read{Column}Async` and the `GET` endpoint are generated, without `Write{Column}Async`, `PUT` or `DELETE`.
  A row read with `WithUnboundedBinary()` can be updated while it holds the value, and only the other columns are written
- **EF Core mode adds `ValueGeneratedOnAddOrUpdate()` to the Fluent configuration.**
  The diagram has no expression, so `HasComputedColumnSql` cannot be emitted
- **The in-memory repository computes nothing.**
  With no expression to evaluate, the property is an ordinary column that keeps whatever value was assigned.
  The same goes for an excluded unbounded binary column: updating a row that holds a value stores that value
- **The edit model does not require an input.**
  Saving without one keeps the entity's current value (the column is left out of the write either way)
- **A diagram whose primary key is a computed column fails generation.**
  The generated INSERT could not send the key column, and row identity would ride on the expression's result
- **C# reverse engineering round-trips it through `[ComputedColumn]`.**
  DBML / Mermaid / Excel do not carry this information
- **A multi-target SQLite mirror never receives the value.**
  The mirror column (created by QuickER's DDL) is an ordinary column, but the write exclusion applies on every dialect, so even a bidirectional-sync download does not copy it.
  A sync with `IncludeUnboundedBinary` [does not carry a computed unbounded binary column](code-generation-sync.md#unbounded-binary-columns) either.
  Write it with raw SQL when it is needed

Generation emits one Info diagnostic naming the excluded columns, because on the diagram they look no different from ordinary columns.

### A NOT NULL computed column and the mirror database

The diagram does not model expressions, so DDL generated from it creates an ordinary column on every dialect.
On a database that does not evaluate the expression, generated code never writes that column, so **a NOT NULL column makes every insert into that table fail** (the error names the column).
Adding the expression by hand fixes it, and the DDL carries a note next to the column saying so.

This matters for a multi-target build (SQL Server as the server, SQLite locally) and for bidirectional sync.
The mirror database holds the ordinary column QuickER's DDL created, and for something like a SQL Server temporal table the expression **cannot** be added by hand.
Generation warns and names the affected columns.
Either of the following resolves it.

- **Make the column nullable in the diagram.** The mirror keeps NULL for it and inserts succeed.
  A computed column's nullability is left out of the sync comparison, so this never produces an `ALTER COLUMN` against the database the diagram came from.
  The setting lives in the diagram, though, so **replacing the diagram through a DB import brings the original NOT NULL back** (set it again after re-importing)
- **Leave the table out of synchronization.** It is then handled on the server side only

## Columns the database numbers

DB import carries a column numbered by the database that refuses given values into the diagram with a mark, as a column the database numbers, without its numbering definition (seed and increment; see [import warnings](database.md#import-warnings)).

<!-- dialect-table: database-numbering -->

| DBMS | Numbering that refuses given values | Numbering that also accepts given values | Note in generated DDL |
|---|---|---|---|
| SQL Server | ✅ (`IDENTITY`, marked) | — (cannot exist) | ✅ |
| PostgreSQL | ✅ (`GENERATED ALWAYS AS IDENTITY`, marked) | ✅ (`GENERATED BY DEFAULT AS IDENTITY` and `serial`, imported as an ordinary column and warned) | ✅ |
| MySQL | — (cannot exist; a switch removes the mark) | ✅ (`AUTO_INCREMENT`, imported as an ordinary column and warned) | — |
| Oracle | ✅ (`GENERATED ALWAYS AS IDENTITY`, marked) | ✅ (`GENERATED BY DEFAULT AS IDENTITY`, imported as an ordinary column and warned) | ✅ |
| SQLite | — (cannot exist; a switch removes the mark) | ✅ (`AUTOINCREMENT`, imported as an ordinary column and warned) | — |

A marked column that is not part of the primary key carries the marker attribute `[IdentityColumn]` on the generated entity property and is treated like a computed column.

- **Writes leave it alone.**
  The QuickER Repository excludes the column from INSERT / BulkInsert / UPDATE on every dialect (a real database rejects an explicit value)
- **SELECT still fetches it.**
  Right after a save the entity still carries the value it had before the save, and the numbered value arrives with the next fetch (EF Core mode reads it back after the save)
- **EF Core mode adds `ValueGeneratedOnAddOrUpdate()` to the Fluent configuration**
- **The in-memory repository numbers nothing.**
  The property is an ordinary column that keeps whatever value was assigned
- **The edit model does not require an input**
- **C# reverse engineering round-trips it through `[IdentityColumn]`.**
  DBML / Mermaid / Excel do not carry this information (Mermaid and DBML export report it as lost, and an Excel merge import keeps the mark of a matched column from the current diagram)
- **A multi-target SQLite mirror never receives the value**, because the write exclusion applies on every dialect

**A primary key column stays in the writes.**
The generated repositories assign the key in the application and write it.
Such a column is written like an ordinary column, and generation names it in a warning when it generates repositories (QuickER, EF Core or in-memory).
The GUI's code import keeps this mark from the current diagram, since generated code does not carry it (re-importing does not ask for replacement confirmation).
Inserting a row fails unless the database accepts explicit values (for example SQL Server's `IDENTITY_INSERT`).

Generation emits one Info diagnostic naming the excluded columns.

The diagram has no numbering definition, so generated DDL and schema sync (adding a table or a column) create the column as an ordinary column.
Where the table shows a note, a comment next to the column asks you to add the identity property by hand.
For a NOT NULL column outside the primary key, the same comment also says that generated INSERT statements fail on NOT NULL until the property is added.
A PostgreSQL column written as `serial`, `bigserial` or `smallserial` gets no such comment: the notation creates a numbering default, and PostgreSQL refuses an identity property on top of it.

Generated code writes a value to an unmarked column written as `serial`, as it does to any ordinary column.
The database numbers a row only when the INSERT gives the column no value, so your application decides the value of the rows that generated code adds.

Switching the target DBMS of a diagram with marked columns to a DBMS that cannot have such columns lists the marked columns in the confirmation of the switch and removes the mark (a single undo brings back the switch and the marks together).
Generated code then writes those columns again, as ordinary columns.
Generating for such a DBMS through the CLI's `--provider` or MCP's `provider`, without switching the target DBMS, names the marked columns in a warning (DDL creates ordinary columns and generated code does not write them, so their values are never written).
The same holds when the QuickER Repository is generated for SQLite (as the only dialect, or locally in a multi-target build with SQL Server as the server): a NOT NULL marked column outside the primary key makes every insert into SQLite fail on NOT NULL.
Generation names such columns in a warning; make the column nullable in the diagram or give the SQLite column a default value.

## Tables with triggers

QuickER's DDL generation emits no triggers, but the generated repositories write to tables that have triggers added outside QuickER.
Every write path fires the table's triggers, reports the rows its own statement matched, and reads back the values the database produces as it does without triggers.
A value a trigger writes into an ordinary column of the row it fires for is stored but does not come back to the entity; read the row again when you need it.
The in-memory repository has no triggers.

**SQL Server**

- The QuickER Repository reads the new row version back with a `SELECT` after the write instead of an `OUTPUT` clause, which SQL Server rejects on a table with an enabled trigger.
  A call that commits on its own (`InsertAsync`, `UpdateAsync`) runs the write and the read in one transaction of its own, so no other writer gets between them; a graph save and a call inside a `TransactionScope` read inside that transaction.
- The QuickER Repository takes the number of rows a write matched from `@@ROWCOUNT` right after its statement.
  The count SQL Server reports for a command also includes the rows a trigger writes, unless the trigger runs `SET NOCOUNT ON`, so it would make an update or delete of a row that is gone look like it succeeded.
- A graph save of the QuickER Repository does not treat it as a conflict when a trigger fired by its own statements moves on the version of a row it has not written yet.
  The EF Core Repository refuses the save with a `SaveConflictException` and writes nothing.
  In both, a trigger that moves on the version of a row already written leaves the version in your entity stale, so the next save is a conflict.
  Read such a row again before the next save.
- `BulkInsertAsync` fires the insert triggers (`SqlBulkCopyOptions.FireTriggers`), as `InsertAsync` does.
  The trigger runs once for each batch the copy sends, statement by statement rather than row by row, with every row of the batch in `inserted`; QuickER sets no batch size, so that is once for the whole copy.
  Write a trigger for a set of rows, which is what SQL Server expects of any trigger.
- On EF Core, the generated `DbContext` turns off the `OUTPUT` clause for every entity type when the provider is SQL Server (the same as `UseSqlOutputClause(false)`), so `SaveChanges` reads the values the database produces with a `SELECT` after the write.
  For a table without triggers you can turn it on again in `OnModelCreatingPartial`.
- On EF Core, `SqlServerRowCountInterceptor` makes `ExecuteDelete` and `ExecuteUpdate` report the rows their own statement matched, which `DeleteAsync`, `ExecuteDeleteAsync` and the repository's own writes of changed alternate keys rely on.
  Without it, the count includes the rows a trigger writes, and a delete of a row that is gone or a write with a stale row version looks like it succeeded.
  It changes no other command, and connections of other providers are left untouched.
- `AddGeneratedEfCoreRepositories` adds `SqlServerQueryParameterInterceptor` and `SqlServerRowCountInterceptor` to the DbContext options after your configuration.
  When you build `DbContextOptions` yourself, without `AddGeneratedEfCoreRepositories`, neither is added: add `SqlServerQueryParameterInterceptor.Instance` and `SqlServerRowCountInterceptor.Instance` with `AddInterceptors`.
- Raw SQL (`ExecuteSqlAsync` of `ISqlExecutor` and of a save hook's context) returns the count SQL Server reports, which includes the rows a trigger writes unless the trigger runs `SET NOCOUNT ON`.
  It is left as reported because the SQL is yours: a batch of several statements has no single count of its own, and you choose what it counts.
  When you need the rows your statement matched, run `SET NOCOUNT ON` in the trigger, or read `@@ROWCOUNT` right after the statement in your SQL.

**SQLite, PostgreSQL, MySQL and Oracle**

The count a statement returns does not include the rows a trigger writes, and the values the database produces are read back as without triggers, so nothing changes on these databases.
On a synchronised SQLite database, see [How local edits are captured](code-generation-sync.md#how-local-edits-are-captured) for triggers of your own on the synced tables.

## Excluding unbounded binary columns (ExcludeUnboundedBinaryColumns)

This option avoids round-tripping a huge BLOB on every list fetch or update, which protects memory (default OFF; CLI `--exclude-unbounded-binary-columns` / the "Do not fetch unbounded binary columns (varbinary(max) / BLOB)" checkbox in the GUI, shown only when the DB-access selection is QuickER Repository / `ExcludeUnboundedBinaryColumns` in quicker.json).
When ON, the marker attribute `[UnboundedBinaryColumn]` is applied to the Entity property of a binary column with no size limit, and that column is excluded from SELECT / UPDATE in the QuickER Repository.
At generation time, the list of excluded columns is reported through an Info diagnostic (CLI output, or the GUI's generation-result dialog).

The decision is made from the column's declared type.
Types with a declared length, such as `rowversion`, `binary(n)`, or `varbinary(n)`, are not targeted.

<!-- dialect-table: unbounded-binary -->

| Dialect | Excluded | Not excluded (bounded) |
|---|---|---|
| SQL Server | `varbinary(max)` / `image` | `binary(n)` / `varbinary(n)` / `rowversion` |
| PostgreSQL | `bytea` | — |
| MySQL | `BLOB` / `MEDIUMBLOB` / `LONGBLOB` | `TINYBLOB` / `BINARY(n)` / `VARBINARY(n)` |
| Oracle | `BLOB` / `LONG RAW` | `RAW(n)` |
| SQLite | `BLOB` / `BINARY` / `VARBINARY` with no declared length, or with `(MAX)` | `BLOB(n)` / `BINARY(n)` / `VARBINARY(n)` |

The key behaviors are these.

- **Excluded from SELECT.**
  In the results of `GetByIdAsync` / `GetAllAsync` / `Query()`, an excluded column is `null`, because it is not read from the DB.
  That holds unless you opt in with `WithUnboundedBinary()`, described below.
- **Excluded from UPDATE.**
  An excluded column is not in the SET clause of the update SQL.
  Running `UpdateAsync` / `SaveAsync` while an excluded column still holds a value throws a runtime exception rather than silently dropping data.
  A [computed column](#computed--generated-columns) is the exception: it may hold a value, and the database keeps its own.
- **INSERT / BulkInsert keep all columns**, so the first write can pass values as usual.
- **Edit models and mappers read an absent value as "keep what is there" rather than as a null.**
  An excluded column is left out of the required-input check, and the mapper writes it to the entity only when the edit model actually holds a value.
  An ordinary fetch leaves the column unfetched, so the usual round trip (fetch, edit the other columns, `ApplyToEntity`, save) passes validation, leaves the column out of the UPDATE, and keeps the stored blob.
  Fetching with `WithUnboundedBinary()` and then saving through the mapper throws: the entity holds a real value, which is exactly what the UPDATE guard is there to catch.
- **A NOT NULL excluded column is required input while the row is new.**
  "Keep what is there" has nothing to keep on a row that does not exist yet, and INSERT keeps every column, so a missing value goes in as `NULL` and the database rejects it.
  While the edit model is `RowState.Added`, such a column is therefore checked for missing input like any required field, and the error names the column.
  Once the row exists the check withdraws itself, because the column is out of scope for UPDATE again.
  For a new row you can either put the real blob into the edit model, since INSERT keeps every column, or take the two-step route below (insert first, stream the body in afterwards) by putting an empty value in: `editModel.Thumb = ThumbValue.Create([])` with value objects, or `editModel.Thumb = []` without them.
  An empty value is not a missing one, so it passes the check, and it is what the entity of a non-value-object column starts out with anyway.
  The confirmed-value setter is `internal`, so that line belongs in the assembly the generated code lives in; from outside it, build the entity with `mapper.CreateEntity()`, put the empty value on it, and insert that.
- **A named-query projection** that references an excluded column does fetch it, because a projection is an explicit column selection.
- It can be fetched by explicitly SELECTing it in **raw SQL** (see the operational example below).
- **Not applied in EF Core mode** (queries via `DbSet` / `SaveChanges`), because column selection in EF Core is EF Core's responsibility.
  EF Core writes every column on save, so its raw SQL entity query requires the excluded columns instead of leaving them unread (see [EF Core mode](code-generation-backends.md#ef-core-mode-generateefcorerepositories)).
- **The remote services do not carry them as values**, whatever the repository behind the server reads.
  The server returns entities with the excluded columns not fetched, and the client sends them that way on an update; a blob travels through the [binary transfer endpoints](code-generation-remote.md#binary-transfer-endpoints-stream-accessors-for-unbounded-binary-columns) only.
  An EF Core repository behind the server, which writes every column of an update on its own, leaves an excluded column that is `null` or empty as it is stored while it serves a remote request, so an update sent without them keeps the stored blobs.
  An update that carries a value in an excluded column, other than a computed one, is answered with [400](code-generation-remote.md#how-errors-are-classified); write the value through the binary transfer endpoint of the column instead.
  An insert writes the values that were sent.
- **A value a save hook on the server puts into an excluded column of an updated row** is written when the repository behind the server is the EF Core one.
  The QuickER version refuses it with the same `InvalidOperationException` as a direct call, and the server answers 500; write it from After with `WriteBinaryColumnAsync` instead.
  Assigning `null` or an empty array clears nothing on either one, because it looks the same as a column that was not sent.
  To clear a stored blob from a hook, do it in After: pass a `null` stream to `WriteBinaryColumnAsync` on the QuickER version, or run the UPDATE with `ExecuteSqlAsync` of the hook's context on EF Core, which does not support `WriteBinaryColumnAsync`.
- **A named-query projection over the remote services** that references an excluded column still carries its value, because a projection is not an entity.
- The in-memory repository (`GenerateInMemoryRepositories`) has parity with a real DB, that is, the same exclusion behavior.
- **Bidirectional sync leaves them out too**, and copies them separately when asked to: see [Unbounded binary columns](code-generation-sync.md#unbounded-binary-columns) under the sync support.

Read and write an excluded column with raw SQL:

```csharp
// Read the excluded column (an image, etc.) explicitly
var payload = await documents.QueryProjectionBySqlAsync<byte[]>(
    "SELECT payload FROM documents WHERE document_id = @id", new { id = 1 });

// Update the excluded column (it is not included in the UPDATE SET clause automatically, so write it with raw SQL)
await documents.ExecuteSqlAsync(
    "UPDATE documents SET payload = @payload WHERE document_id = @id",
    new { payload = bytes, id = 1 });
```

> **Note**: copying data between databases needs care.
> `GetAllAsync` followed by `BulkInsertAsync` writes the excluded columns exactly as the fetch left them, which is `null`, or an empty array for a non-nullable column.
> Since INSERT keeps every column, nothing throws and the blobs are quietly gone at the destination.
> The UPDATE guard does not cover this: it fires on an excluded column that still holds a value, which is the opposite of what a copy carries.
> Read with `Query().WithUnboundedBinary()` instead, or copy the rows first and then move each blob separately with the `Read/Write{Column}Async` stream accessors.
> The latter is also the only way that does not hold a whole blob in memory.

### Read opt-in: `WithUnboundedBinary()`

Even for a diagram where exclusion is enabled, when you want to fetch the entity including the excluded column for this call only, splice `WithUnboundedBinary()` into the `Query()` chain.
The API always exists, because it is a no-op when there are no excluded columns.
It lets you fetch an ordinary entity (`RowState = Unchanged`, with the excluded column mapped to its real data) without writing a raw-SQL projection.

```csharp
// Fetch the GetById equivalent, including the excluded columns (payload / thumb)
var doc = await documents
    .Query()
    .Where(d => d.DocumentId == 1)
    .WithUnboundedBinary()
    .FirstOrDefaultAsync();
```

Constraints and behavior:

- **Cannot be combined with `Include`**, which throws `InvalidOperationException` when the terminal method runs.
  If you need the unbounded binary column, fetch it with a separate query that has no `Include`.
  SQL Server's `Include` path goes through FOR JSON and Base64, which inflates memory for a huge BLOB by 5 to 6 times at the peak, so this restriction keeps the memory profile predictable for the "handle a huge BLOB" purpose.
  On SQL Server, too, the opt-in fetches with a plain SELECT, as every query without `Include` does.
- The effect applies to the entity-shaped fetches `ToListAsync` / `FirstOrDefaultAsync`, and to `ToProjectionListAsync` when the projection falls back to materializing the entity in full: a selector whose columns cannot be extracted, or one combined with `Include`.
  It does not affect count, existence check, or a projection whose columns are pruned server-side, because that projection already fetches exactly the columns it references, excluded ones included.
- The fetched entity is a legitimate entity, but the fact that the excluded column is out of scope for UPDATE does not change.
  Calling `UpdateAsync` on it as-is throws from the existing guard; update an excluded column with the raw SQL `ExecuteSqlAsync` above.
- In EF Core mode it is a no-op because EF Core reads all columns to begin with.
  Only the `Include`-combination error is thrown identically, for parity.

### Stream accessors: `Read/Write{Column}Async`

When you enable the exclusion option and generate the QuickER Repository, streaming read/write methods are additionally generated per excluded column.
Where they are placed depends on whether remote contracts exist; see below.
They transfer between the DB and a stream (or file) in O(chunks), without loading the entire blob into memory, instead of a bulk `byte[]` read.
Among the generated APIs, this is the option that keeps memory bounded for GB-scale binaries.

```csharp
// Example generated for documents.payload (an excluded column)
Task<bool> ReadPayloadAsync(int id, Stream destination, CancellationToken ct = default);
Task<bool> WritePayloadAsync(int id, Stream? source, long? length = null, CancellationToken ct = default);
// File convenience methods (extension methods; delegate to the Stream version)
Task<bool> ReadPayloadToFileAsync(int id, string path, CancellationToken ct = default);
Task<bool> WritePayloadFromFileAsync(int id, string path, CancellationToken ct = default);
```

Semantics:

- **Return value.**
  `Read` returns `true` once it has written to the destination, and an empty blob is also `true`; no row or a NULL column returns `false` and writes nothing to the destination.
  `Read...ToFileAsync` reads into a temporary file in the same folder and replaces the destination only when `Read` returns `true`, so `false`, an exception or a cancellation leaves an existing file as it was.
  `Write` returns `true` if it could update, `false` if there is no row.
  This matches the bool convention of the existing `UpdateAsync`.
- **`Write(id, null)`** sets the column to `NULL`, which is how an excluded column returns to the "unset" state.
- **Length.**
  It is automatic when `source` is `CanSeek` (`Length - Position`); otherwise the `length` argument is required, and an omission throws `ArgumentException`.
  SQLite's `zeroblob` requires the length before writing, and the contract is unified to be dialect-neutral.
  The stream must yield exactly that many bytes.
  A `length` that differs from what is left in a seekable stream, and a stream that ends before `length` or goes on past it, throw `ArgumentException` and leave the stored value as it was.
- **On SQLite, some shapes load the whole value into memory.**
  SQLite's incremental blob access does not work on them; the result is the same.
  On a column with a UNIQUE constraint, an index, or a foreign key, a write loads the whole value.
  On a table with a generated column, a `WITHOUT ROWID` table, and a table that has columns named `rowid`, `oid`, and `_rowid_` all at once, a read loads it too.
  Keep large blobs out of such columns and tables, in a table of their own.
- **On SQLite, `CHECK` constraints and triggers do not see the content being written.**
  An incremental write first stores zeros of the same length with an `UPDATE`, then copies the content over them.
  A partial index whose condition reads the content of the blob is not updated for the copied value either.
- **Optimistic concurrency (rowversion and the like) is out of scope**, since this is direct column manipulation on par with raw SQL.
  The write still updates the row, so on a table with a row version it moves the row's version on, while the entity you hold keeps the old one.
  Saving that entity next reports a conflict, so read the row again after the write and before saving it.
  A write made from a save's After hook through its context is different: the save reads the versions of the rows it wrote again (see [Optimistic concurrency (rowversion)](#optimistic-concurrency-rowversion)).
- **Keeping the blob in a table of its own is the safest layout.**
  A blob in the same row as data guarded by a row version moves that version on every time it is written.
  Put the blob in a separate table that references the main row, and writing it never touches the main row's version.
- **The generated code has no INSERT-only method.**
  Write a new row in two steps: INSERT with the blob left empty, then stream in the body with `Write{Column}Async`.
  On a nullable column, `null` is what "left empty" means.
  On a NOT NULL column it has to be an actual empty value (`ThumbValue.Create([])` with value objects, `[]` without them), because the database rejects a `null` insert, and that is also what the edit model's required check asks for while the row is new.
- **Cannot be used in EF Core mode** (`NotSupportedException`).
  Because EF Core is dialect-independent by design, it cannot have dialect-specific streaming.
  Use the QuickER Repository, or implement it in a `partial` class; in a configuration that combines `GenerateEfCoreRepositories` with the QuickER Repository, only the EF Core implementation throws.
- **Placement.**
  If remote contracts (`--generate-remote-contracts` / `--generate-remote-services`) are disabled, they sit directly on the full-featured repository interface `I{Entity}Repository`.
  If enabled, they move to the remote surface `I{Entity}RemoteRepository`; the full-featured interface inherits the remote surface, so calling code is the same in either configuration and the change is purely additive.
  The file convenience methods follow the same target interface.
  Enabling remote services (`--generate-remote-services`) lets them transfer over HTTP (see "Binary transfer endpoints" in [Remote access](code-generation-remote.md#binary-transfer-endpoints-stream-accessors-for-unbounded-binary-columns)).

Choosing between it and `WithUnboundedBinary()`:

| | `WithUnboundedBinary()` | Stream accessor |
|---|---|---|
| Unit | Entity shape (multiple columns, multiple rows, no Include) | Read/write of a single column |
| Memory | Moderate (bulk `byte[]`) | **Bounded**: constant regardless of blob size (O(chunks)) |
| Use case | You temporarily want an entity including the excluded columns | Transfer a huge blob between the DB and a file or stream |
| Write | Not possible (fetch only; update with raw SQL) | Can write per column with `Write{Column}Async` |
