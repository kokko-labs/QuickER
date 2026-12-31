# Backends

*English | [日本語](code-generation-backends.ja.md)*

This page is part of [Using the generated code](code-generation.md) and covers the following sections.

- [EF Core mode (`GenerateEfCoreRepositories`)](#ef-core-mode-generateefcorerepositories)
- [In-memory repositories for tests (`GenerateInMemoryRepositories`)](#in-memory-repositories-for-tests-generateinmemoryrepositories)
- [Multi-target repositories (sqlserver + sqlite)](#multi-target-repositories-sqlserver--sqlite)
- [Switching the backend in a desktop app](#switching-the-backend-in-a-desktop-app)

## EF Core mode (GenerateEfCoreRepositories)

Generates a `QuickErDbContext` that puts the existing Entity onto EF Core as-is, plus an EF Core implementation of the same repository interfaces.
The dialect is the one your `Use*` call chooses; the context declares a column type only where the provider's default mapping cannot write the column (see Column and type configuration below).
Migrations are out of scope, and schema creation remains the responsibility of DDL generation (EF Core connects only to an existing schema).

```csharp
// Swappable with the QuickER Repository by changing one DI-registration line
services.AddGeneratedEfCoreRepositories(options => options.UseSqlServer(connectionString));
// For SQLite / PostgreSQL / MySQL / Oracle, specify the corresponding EF Core provider's Use*
```

**Saving**

- Save is a disconnected-graph save that converts `RowState` to EF Core's state.
  Like the QuickER repositories, it registers only the entities the cascade reaches from the root.
  A parent reference (such as `line.Order`) is not followed, so a parent loaded with `Include` is neither written nor deleted.
  The save leaves the navigations of the entities as it found them, as the QuickER repositories do: the one change is that the children it deleted leave the cascade collections of a parent it kept.
  EF Core fixes up the references and collections of the entities it tracks, and the save puts them back afterwards, whether it succeeds or fails (a navigation a save hook changes in Before is put back as well, and one it changes in After stays).
  A bulk insert leaves the navigations alone as well and writes each row's own foreign keys (see the `BulkInsertAsync` contract under [QuickER Repository](code-generation-queries.md#quicker-repository)).
  The `Include` of a repository gives a separate instance per collection when two navigations hold the same row, as in the QuickER repositories.
  A tracking query of your own `DbContext` gives one instance in both collections, and a save of that graph with the row changed is refused; take the row out of one of the collections first (see [Graph save](code-generation-saving.md#graph-save-save-parent-and-children-in-one-call)).
- The generated `DbContext` gives every relationship except `ON DELETE CASCADE`, and every [logical relationship](code-generation.md#logical-constraints), the delete behavior `ClientNoAction`.
  EF Core then leaves the tracked children of a deleted parent alone and sends the parent's `DELETE` only, so the database's referential action decides the result, as with the QuickER repositories: `NO ACTION` refuses the deletion, and `SET NULL` and `SET DEFAULT` change the children in the database.
  A logical foreign key has no action in the database, so the child rows stay as they are.
- Optimistic concurrency is at parity: `ConcurrencyMode` selects the policy, EF Core's `DbUpdateConcurrencyException` is converted to `SaveConflictException`, and the refreshed concurrency token is left on the entity (see [Optimistic concurrency (rowversion)](code-generation-columns.md#optimistic-concurrency-rowversion)).
  When one save has several rows that each conflict on their own (one another writer deleted, another whose version moved on), which of them the `SaveConflictException` names depends on the order the statements run.
  The QuickER repositories run them in graph-save order, while EF Core orders the statements of one `SaveChanges` itself, so the two can name different rows; the save is rolled back as a whole either way.
- EF Core sends no `UPDATE` for a row of a table whose columns other than the keys are all produced by the database (a row version, a computed or an identity column), such as a key-only table or one with a key and a row version.
  The repository writes such a row itself, as the QuickER Repository does (its primary key set to itself, or its changed alternate key), in the save's transaction before `SaveChanges`.
  A row that is gone and a stale row version are therefore reported as for any other row, the version the database produced reaches the entity after the commit, and the row counts among the rows a graph save returns.
- An update of a table without a rowversion column that matches no row (a trigger or row-level security discarded it) is reported as a missing row, as the QuickER Repository does: `UpdateAsync` returns `false` and a graph save fails with `SaveConflictException` (`NotFound`).
  A row whose statement keeps matching no row although the stored values were taken over (`ForceOverwrite`) is attempted at most 10 times and then fails with `SaveConflictException`.
  The limit is per row and applies after the row is found to be still there: a save of many rows that each need resolving runs to the end, and a row found gone is reported as gone however many attempts the save has made.
- Each unique constraint of the diagram is declared as a unique index (`HasIndex(...).IsUnique()`) in the generated `DbContext`.
  EF Core orders the statements of one `SaveChanges` itself, and the index lets it run a deletion that frees a unique value before the update or insert that takes the value.
  Nothing is created in the database: the schema comes from DDL generation, and Migrations and `EnsureCreated` are not used.
- A graph save that deletes rows reads the stored foreign keys of the rows it updates before each `SaveChanges`, in the same transaction.
  EF Core then knows that a row moved away from a parent the save deletes, and updates it before the deletion.
  Without the read, an entity built outside the context looks as if it had always pointed at its new parent.

**Column and type configuration**

- A value-object column carries its length and precision (`HasMaxLength` / `HasPrecision`) like any other column, so a value that fits it is sent with the column's own type, and a condition on `.Value` casts to that type, rather than to EF Core's defaults (`nvarchar(max)`, `decimal(18,2)`).
- A non-Unicode string column (`varchar`, `char` or `text` on SQL Server, `VARCHAR2`, `CHAR` or `CLOB` on Oracle) is configured with `IsUnicode(false)`, so its parameters are sent as non-Unicode text and the database can compare the column without converting it.
  The configuration follows the diagram's dialect, so a diagram meant to run on several databases keeps its string columns Unicode (`nvarchar` and the like).
  On SQL Server, such a parameter goes through the code page of the database's default collation, so a column with another collation stores a character outside that code page as `?`; declare the column as `nvarchar` to keep such characters.
- On SQL Server and Oracle, the generated `QuickErDbContext` makes EF Core convert an expression to `decimal(38,19)` (`NUMBER(38,19)` on Oracle) when the conversion has no column to take its type from.
  C# widens an integer to `decimal` when it is compared with one (`x.Id > 1.5m`), and EF Core writes that as `CAST([id] AS decimal(…))`.
  With EF Core's default `decimal(18,2)`, a `bigint` value with more than 16 integral digits overflows the cast, and the whole query fails with an overflow error (an arithmetic overflow on SQL Server, ORA-01438 on Oracle), whatever value it is compared with.
  `decimal(38,19)` holds every `long` in its 19 integral digits and keeps 19 fractional digits.
  On SQL Server, a compared value with more digits than that is sent with its own type (see the item on `SqlServerQueryParameterInterceptor` below).
  The type of every property stays as it is, with or without a precision.
  A parameter compared with a column still takes the column's type.
  The same conversion in a projection or a calculation (`Select(x => x.Qty / 3m)`) also uses `decimal(38,19)`, so its result carries more fractional digits than with EF Core's default.
  Other providers keep EF Core's default.
  The generated context overrides `ConfigureConventions` for this.
  To add conventions of your own, implement the partial method `ConfigureConventionsPartial(ModelConfigurationBuilder)` in another part of `QuickErDbContext`.
- On SQLite, an equality or an IN between an integer and a `decimal` (`x.Qty == 10m`, or `Contains` over `decimal` values) is rewritten into a comparison of integers before EF Core translates the condition.
  EF Core's SQLite provider stores a `decimal` as text and writes such an equality as a comparison of text (`CAST("qty" AS TEXT) = '10.0'`), so an integer value would never match.
  The rewrite keeps the meaning C# gives the condition: a fraction or a value outside `long` matches no row, and `null` matches a `NULL` row.
  It applies to the conditions of `Query()` (a named query, hand-written LINQ, `ExecuteDeleteAsync`).
  A `Contains` is rewritten only when EF Core turns it into an IN itself (`Enumerable.Contains`, `MemoryExtensions.Contains`, and the `Contains` of an array or a collection of `decimal`).
  A user type with a `Contains` of its own answers with that method, so it is not rewritten, and EF Core cannot translate it and refuses it.
  Ordering comparisons, and comparisons of a `decimal` column, are not rewritten and are translated by EF Core as they were.
- On SQL Server, a compared value that does not fit the type EF Core gave its parameter is sent with its own type, as the QuickER Repository sends it (see [Queries](code-generation-queries.md#queries-expression-tree--sql)).
  EF Core gives a parameter the type of the column it is compared with, and SqlClient converts the value to that type before sending it: `1.234` against a `decimal(10,2)` column becomes `1.23`, a value beyond the precision throws `ArgumentException`, a `money` or `smallmoney` column rounds a value to four fractional digits and throws `OverflowException` for a value outside its range, and a character outside ASCII against a non-Unicode column becomes `?`.
  `SqlServerQueryParameterInterceptor` drops the precision and scale of such a decimal parameter, sends such a `money` or `smallmoney` value as a decimal, and sends such text as Unicode text; a value that fits keeps the column's type, so the SQL and the use of an index on the column stay as they were.
  It changes the commands of LINQ queries and of `ExecuteDelete` / `ExecuteUpdate` only: `SaveChanges` sends its values as before, so a value that does not fit is stored as the column converts it.
  A value compared with a `datetime` or `smalldatetime` column that the column cannot hold is sent as `datetime2`, moved as described in [Queries](code-generation-queries.md#queries-expression-tree--sql) for a `datetime` column, in LINQ queries and in the condition of `ExecuteDelete` only.
  EF Core reports an `ExecuteDelete` command like an `ExecuteUpdate` one, so the interceptor tells them apart by the command text (a `DELETE` after any `TagWith` comment lines).
  `AddGeneratedEfCoreRepositories` adds it to the DbContext options after your configuration.
  When you build `DbContextOptions` yourself, add `SqlServerQueryParameterInterceptor.Instance` with `AddInterceptors`.
  Connections of other providers are left untouched.
- A condition that EF Core cannot translate to SQL fails with EF Core's `InvalidOperationException` ("could not be translated") instead of returning different rows.
  Examples are the `Equals` of a comparer (such as `EqualityComparer<string>.Default.Equals(x.Name, value)`), `string.CompareOrdinal`, and a query inside the condition that reads a navigation of a list outside the row.
  Write the condition with an operator (such as `==`), or put the list in a variable first.
- On MySQL and Oracle, a condition that holds `EF.Parameter(list).Contains(x.Price)` throws an `InvalidOperationException` that says it could not be translated, because the EF Core providers for these databases have no way to send a list as one parameter.
  Inside a `Select`, it can throw an `InvalidCastException` instead.
  Pass the list without `EF.Parameter` (`list.Contains(x.Price)`).
  On Oracle, when you configure `UseParameterizedCollectionMode` to send every list as one parameter, `Any` and `All` over a list compared with a `byte`, `sbyte`, `short`, `ushort`, or `char` column also fail to translate.
- On SQL Server, a list sent as one parameter (`EF.Parameter(list).Contains(x.Price)`, or every list when you configure `UseParameterizedCollectionMode`) is compared as C# compares it.
  EF Core sends the values as one JSON parameter and reads them with `OPENJSON` `WITH` the column's type, so SQL Server converts each element to that type: an element the column cannot hold is rounded onto another row or fails to convert, and EF Core writes a `DateTime` of `DateTimeKind.Local` or `DateTimeKind.Utc` with an offset that a `datetime` or `smalldatetime` column cannot read.
  `SqlServerQueryParameterInterceptor` drops from the JSON the elements the column cannot hold when the list is only tested for membership (`Contains` or its negation; such an element matches no row in C#), writes a `DateTime` element without its offset, and reads a list compared with a non-Unicode column as the Unicode type of the same length (`nvarchar(max)` beyond 4,000 characters) when the list holds a character outside ASCII.
  A list whose values are compared or aggregated (`Any`, `All`, `Count`, `Max`, or `Contains` after `Where`) cannot lose such an element without changing the answer, so a query or `ExecuteDeleteAsync` throws an `InvalidOperationException` that names the list and the element, and the `WHERE` of an `ExecuteUpdate` sends the element as EF Core does.
  When such a list holds `null`, EF Core leaves the column's type out of `OPENJSON` and SQL Server converts the elements from text, so the condition of `Query()` (a named query, hand-written LINQ, `ExecuteDeleteAsync`) is rewritten before EF Core translates it: the values are sent without `null`, and `x.Price == null` is added when the values held one, which is the meaning C# gives the condition.
  A query written on `QuickErDbContext` directly is not rewritten, and the `WHERE` of an `ExecuteUpdate` is left as described in the known limitation below.
- On PostgreSQL, a `DateTime` with a time of day compared with a `date` column keeps its time of day.
  EF Core gives the parameter the column's type `date`, and Npgsql drops the time of day before sending it, so `x.Day < noon` misses the rows of that day and `x.Day == noon` matches them.
  `PostgreSqlQueryParameterInterceptor` sends such a value as `timestamp`, so PostgreSQL compares the date with the whole value, as C# does; a value at midnight keeps the type `date`.
  An `IN` list for a `date` column (`dates.Contains(x.Day)`) that holds such a value is sent as an array of timestamps in the same way.
  Like the SQL Server interceptor, it changes the commands of LINQ queries and of `ExecuteDelete` / `ExecuteUpdate` only; a value an `ExecuteUpdate` writes to a `date` column is stored as its date.
  `AddGeneratedEfCoreRepositories` adds it to the DbContext options after your configuration.
  When you build `DbContextOptions` yourself, add `PostgreSqlQueryParameterInterceptor.Instance` with `AddInterceptors`.
  Connections of other providers are left untouched.
- On PostgreSQL, a `DateTime` of `DateTimeKind.Utc` or `DateTimeKind.Local` compared with a `date` or `timestamp` column answers as C# does: C# compares two `DateTime` values by their ticks and ignores their kinds.
  Npgsql refuses to send a `DateTime` of `DateTimeKind.Utc` as a `timestamp`, so the comparison would otherwise throw `ArgumentException`.
  `PostgreSqlQueryParameterInterceptor` sends such a value, and each element of such an `IN` list, with the same ticks and the kind `DateTimeKind.Unspecified`.
  For a `timestamp` column it does so only in the commands of LINQ queries and of `ExecuteDelete`, told apart by the command text as on SQL Server.
  The values of an `UPDATE` are left as they are, because its `SET` values cannot be told apart from its `WHERE` values, so a Utc value in the `WHERE` of an `ExecuteUpdate` you write on `QuickErDbContext` is refused, as a value it writes is.
  A `timestamp with time zone` parameter is left as it is.
- On PostgreSQL, a `TimeSpan` outside the range of a `time` column (a negative value or one beyond 24 hours) compared in a LINQ query is sent as an `interval`.
  EF Core gives the parameter the column's type `time`, which PostgreSQL refuses for such a value.
  `PostgreSqlQueryParameterInterceptor` drops that type, also for an `IN` list holding such a value, and PostgreSQL compares the column with the interval as C# does; a value within the range keeps the type `time`.
  It changes the commands of LINQ queries only: the condition of `ExecuteDelete` / `ExecuteUpdate` keeps the type `time` (see the known limitation on `time` under [Letter case, whitespace, and date parts](code-generation-queries.md#letter-case-whitespace-and-date-parts)), and `SaveChanges` writes the value as `time`, which PostgreSQL refuses.
- On PostgreSQL, an IN over a value-object column whose values hold `null` (`list.Contains(x.Code)` with a `null` in `list`) is rewritten before EF Core translates the condition.
  Npgsql sends the values as one array parameter and converts each element with the value object's converter, which throws `NullReferenceException` on a `null` element.
  The rewrite sends the values without `null`, and adds `x.Code == null` when the values held one, which is the meaning C# gives the condition.
  It applies to the conditions of `Query()` (a named query, hand-written LINQ, `ExecuteDeleteAsync`); a query written on `QuickErDbContext` directly is not rewritten.
- A `money` or `smallmoney` column on SQL Server, and a `money` column on PostgreSQL, is configured with `HasColumnType`.
  Without it, EF Core gives the `decimal` property its default type: SQL Server stores `1.2345` in a `money` column as `1.23` (`decimal(18,2)`), and PostgreSQL refuses a condition on the column (`operator does not exist: money = numeric`).
  With it, SQL Server stores the four fractional digits the column keeps, and PostgreSQL compares the column with a `money` value (see the known limitation on `money` under [Letter case, whitespace, and date parts](code-generation-queries.md#letter-case-whitespace-and-date-parts)).
- A `datetime` or `smalldatetime` column on SQL Server is configured with `HasColumnType`.
  Without it, EF Core sends a `DateTime` as `datetime2` and the server converts it on its own terms: a `smalldatetime` column stores 29.999 seconds rounded down, and a `datetime` column stores a value that rounds beyond 9999-12-31 23:59:59.997 as that last value.
  With it, SqlClient converts the value as it does for the QuickER Repository: a `smalldatetime` value is rounded up from 29.999 seconds, a `datetime` value is rounded to 1/300 of a second, and a value that rounds outside the type's range is refused.
- A PostgreSQL column that EF Core's Npgsql provider cannot write correctly with its default mapping for the property type is configured with `HasColumnType`: `date`, `timestamp`, `time`, `time with time zone`, `json`, `jsonb` and `xml`, and arrays of them (`date[]` and the like).
  Without it, the provider sends a `DateTime` as `timestamp with time zone` and refuses a value of `DateTimeKind.Unspecified`, sends a `DateTimeOffset` the same way and refuses an offset other than UTC, and sends a string as `text`, which PostgreSQL refuses for a JSON or XML column.
  It sends a `TimeSpan` as an `interval`, and PostgreSQL stores a value outside the range of a `time` column without its days and without an error (`1.01:00:00` as `01:00:00`, `-01:00:00` as `23:00:00`).
  With the column type, PostgreSQL refuses such a value.
  A `DateTime` of `DateTimeKind.Utc` cannot be written to a `timestamp` column (with `SaveChanges` or the `SET` of an `ExecuteUpdate`), and a `timestamptz` column takes a UTC offset only (both are Npgsql's rules).
  A compared value passed in a variable answers as C# does whatever its kind (see the item on `DateTimeKind.Utc` above), but a Utc `DateTime` written as a constant and compared with a `timestamp` column is refused: EF Core writes a constant, and the value of a call that does not depend on the row, into the SQL as a literal, which Npgsql cannot build from a Utc value, so pass the value in a variable.
  No other column gets a column type apart from `money` and, on SQL Server, `datetime` and `smalldatetime` (the previous items), so a diagram of types every dialect maps to the same C# type generates the same code whatever its dialect.
- The MySQL mappings (`timestamp` as `DateTime`, `char(36)` as `Guid`, see [Database types and C# types](code-generation.md#database-types-and-c-types)) were checked with MySql.EntityFrameworkCore, whose driver is MySql.Data.
  Pomelo was not checked.
- A single-column integer primary key, or another single-column key EF Core cannot generate a value for, is configured with `ValueGeneratedNever()`, so EF Core sends the key the application set, `0` included, as the QuickER Repository does.
  Without it, EF Core treats an integer key as one the database generates, and leaves out a key of `0`.
  A primary key marked as an identity column keeps EF Core's convention, so the database assigns it.
  A `Guid` primary key keeps EF Core's convention too: EF Core generates a value when the key is `Guid.Empty`, where the QuickER Repository writes `Guid.Empty` as it is.
- A relationship whose referenced (principal) column is not the primary key, such as a UNIQUE column or one column of a composite primary key, is configured with an explicit `HasPrincipalKey`.
  The foreign key then joins to that column just as the QuickER Repository does, where EF Core's default would silently join it to the primary key.
  EF Core cannot express a foreign key to a column that is not unique (one column of a composite primary key without a unique constraint of its own, which only MySQL accepts): `HasPrincipalKey` makes EF Core treat the column as unique, and tracking two rows with the same value fails.
  Generation names such a foreign key with a Warning; give the referenced column a unique constraint, or refer to the primary key.
- EF Core treats such a referenced column as an alternate key and never writes it in its own `UPDATE`, so the repository writes a changed value itself, as the QuickER Repository does.
  For each updated row of a table that has an alternate key, `UpdateAsync` and a graph save first read the row's stored key and row version (one extra query per row), then write a changed value with one more statement in the save's transaction, before `SaveChanges`.
  The write follows the same rules as the rest of the row: under `Optimistic` a stale row version leaves it unwritten and the save fails with `SaveConflictException`, and `ForceOverwrite` writes it anyway.
  A value another row still references is refused by the database (`NO ACTION`), and the save writes nothing.
  This includes a value whose referring rows the same save points at another row: the changed value is written before those rows, so the QuickER repositories accept a save the EF Core repositories refuse (see [Graph save](code-generation-saving.md#graph-save-save-parent-and-children-in-one-call)).
  A row that refers to its own value in a self-referencing table can change that value, as in the QuickER repositories, as long as the save also moves its foreign key off the old value.
  One case is refused only on EF Core: the foreign key column is `NOT NULL` or unique, another foreign key uses the same column, and the save points it at a row the same save inserts.
  Insert that row in an earlier save.
  A value a save hook's Before sets is written the same way.
  An `UpdateAsync` of such a table runs in a transaction inside the execution strategy, like a graph save.
  A row that takes the alternate key of a row the same save deletes is written after the deletion, as in the QuickER repositories: the held-back rows (and the rows below them) are saved by a second `SaveChanges` on a second context that shares the connection and the transaction, after their keys are written.
  Because the changed alternate keys are written first, a row the save inserts can take the alternate key that an updated row passed after it gives up; the QuickER repositories write the row that gives it up first instead (see [Graph save](code-generation-saving.md#graph-save-save-parent-and-children-in-one-call)).
  For the same reason, a save that the database refuses on every backend reports that refusal even when a row passed earlier was deleted by another writer, where the QuickER repositories report a `SaveConflictException` for that row.
  The other unique values are ordered by `SaveChanges`: an updated row that takes a unique value an updated row passed before it gives up is written after that row, along a chain of such rows too, and two rows swapping their values are refused by the database at the first update, as on the QuickER repositories (see [Graph save](code-generation-saving.md#graph-save-save-parent-and-children-in-one-call)).
  For the same reason, a row the QuickER repositories write before the deletions can take a unique value that a row they hold back until after the deletions gives up: the EF Core repositories accept that save, and the QuickER repositories refuse it (see [Graph save](code-generation-saving.md#graph-save-save-parent-and-children-in-one-call)).
  The second context gives its own connection back afterwards, so a pooled context leases the next save as it was.
  `AddGeneratedEfCoreRepositories` adds `HeldBackConnectionInterceptor` to the DbContext options after your configuration.
  While the second context switches to the shared connection, it keeps EF Core from disposing the context's own connection, and the context gets that same connection back, owned as before: a connection string with its password, a data source's settings, and a connection passed with `contextOwnsConnection: true` all survive.
  When you build `DbContextOptions` yourself, add `HeldBackConnectionInterceptor.Instance` with `AddInterceptors`.
  It leaves the disposals of other contexts, and of the same context at any other time, as they are.

> **Known limitation**: without `HeldBackConnectionInterceptor`, the second context rebuilds what EF Core disposed when it switched connections.
> A context built from a connection string gets back the connection string it held, including one the factory set with `SetConnectionString`, and creates a new connection when it is next used; a setting the connection string does not carry is lost.
> A connection passed in the options (`UseSqlServer(connection)`) is given back owned as the options say, and a connection the factory attached at run time with `SetDbConnection` is given back as not owned, so the context never disposes it.
> A connection passed with `contextOwnsConnection: true` is disposed by EF Core when the second context switches connections, so do not pool or reuse such a context.
> Npgsql and ODP.NET do not report the disposal of a connection the context created at run time (from a data source, or from a connection string set with `SetConnectionString`) or attached as owned, so a pooled context gets that disposed connection back.

> **Known limitation**: on SQL Server, the `WHERE` of an `ExecuteUpdate` you write on `QuickErDbContext` yourself sends a `datetime` or `smalldatetime` value the column cannot hold with the column's type, so it is rounded before the comparison.
> The same holds for a value compared with the date part of such a column (`x.At.Value.Date == value`): EF Core types the value like the column, so a value the column cannot hold is rounded or refused.
> A list holding `null` in that `WHERE`, or in a query you write on `QuickErDbContext` directly, is read without the column's type, and SQL Server compares each element after converting it from text.
> `SqlServerQueryParameterInterceptor` leaves the `datetime` and `smalldatetime` parameters of an `UPDATE` command as they are, because it cannot tell its `SET` values from its `WHERE` values, and retyping a `SET` value would change what is stored.
> The generated repositories do not expose `ExecuteUpdate`, so generated code is not affected.

**Raw SQL**

- The raw-SQL APIs are at full parity, including the conversion of the values a driver returns in its own storage type (SQLite returns an `int` column as `long`, Oracle a `NUMBER` as `decimal`).
  One rule is stricter: with [unbounded binary columns excluded](code-generation-columns.md#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns), a raw SQL entity query (`QueryBySqlAsync`) must select the excluded columns too.
  EF Core writes every column when it saves an entity, so an entity read without them would have the stored values overwritten by its next save; a result set that leaves one out is refused with `InvalidOperationException` naming the column.
- On Oracle, write the parameters as `:name` (see [Raw SQL escape hatch](code-generation-queries.md#raw-sql-escape-hatch)).

**Connections and retries**

- A retrying execution strategy (such as SQL Server's `EnableRetryOnFailure`) is supported.
  A graph save and a cascading `ExecuteDeleteAsync` run inside the strategy, and every attempt starts over from scratch.
  With save hooks, Before and After run once per attempt: their database writes roll back with the failed attempt, but a side effect outside the database is repeated.
  A statement that matched no row is a different retry, which stays inside one attempt: the save resolves it (taking over the stored values, or switching to an INSERT) and runs `SaveChanges` again in a new transaction, while Before has already run and After runs once, after the `SaveChanges` that succeeded.
- On SQLite, a write waits for a lock held by another connection up to the command timeout, as with the QuickER Repository.
  EF Core writes updates and deletes as `UPDATE … RETURNING 1` / `DELETE … RETURNING 1`, and the provider retries a locked database only on a statement's first step, so without a busy timeout these writes would fail with "database is locked" whenever another connection was reading.
  `AddGeneratedEfCoreRepositories` adds `SqliteBusyTimeoutInterceptor` to the DbContext options after your configuration.
  On each connection EF Core opens, it sets SQLite's busy timeout to the context's command timeout, or to the connection string's `Default Timeout` when the context sets none (30 seconds unless you set it, and `0` for no limit).
  The value is set when the connection opens, so a timeout changed with `Database.SetCommandTimeout` while the connection is open applies from the next connection.
  When you build `DbContextOptions` yourself, add `SqliteBusyTimeoutInterceptor.Instance` with `AddInterceptors`.
  While SQLite waits, the cancellation token is not observed.
  Connections of other providers are left untouched.

**DbSet names**

- A DbSet is named after the plural form of its table name.
  When two tables give the same name (`movie` and `movies`), only one of them uses it, the other becomes `{Entity class name}Set` (`MovieEntitySet`), and a Warning diagnostic names the table.
  The table written in that plural form uses the name. If neither is, the table whose name comes first in ordinal order uses it.
  A table whose DbSet would be named like a member of `QuickErDbContext` itself (`configure_conventions`) also becomes `{Entity class name}Set`.

**Tables left out of the DbContext**

- A table without a primary key is **excluded from the DbContext** (no DbSet, no Fluent configuration, and navigations to it are ignored via an explicit `modelBuilder.Ignore<T>()`), and a Warning diagnostic names the table.
  EF Core requires a key on every mapped entity type, and one keyless type in the model makes the whole DbContext throw on first use.
  This is the same line the QuickER Repository draws, whose generation skips such tables too.

Combined generation with the QuickER Repository (both ON) is for parity verification and can only be specified through the CLI or the config file; the GUI is an exclusive choice.
The EF Core Repository and multi-target QuickER Repositories (below) cannot be combined either, which is a diagnostic error.

## In-memory repositories for tests (GenerateInMemoryRepositories)

You can additionally generate an in-memory implementation for unit testing without a DB.
It implements the same contract, and unsupported operations throw `NotSupportedException` with guidance to switch to the real-DB repository.
It honors the cancellation token as the real-DB repositories do: an operation called with a cancelled token throws `OperationCanceledException` and changes nothing.

### Known divergences from a real database

The in-memory store evaluates queries with LINQ-to-Objects rather than SQL, so a few semantics are its own rather than the database's.
They are worth knowing when a test passes in memory and fails against the real thing.

- **A key passed as `object` is matched by value, and a key of another kind is refused.**
  `InMemoryDataStore.Find` and a Save hook's `WriteBinaryColumnAsync` find the row of a numeric key whichever numeric type you pass.
  A key of another kind, such as a string for a numeric column, throws `ArgumentException`; some databases convert it and accept it, so the store is stricter there.
- **String comparison and ordering are ordinal.**
  Filtering (`Where`) and `OrderBy` both compare strings ordinally, so `"B"` sorts before `"a"`.
  SQL Server's default collation is case-insensitive and orders by the collation's rules instead, so a test that depends on case or accent handling is not evidence about the database.
- **Ordering treats `null` as the smallest value.**
  A `null` sorts first in ascending order and last in descending order.
  SQLite, SQL Server and MySQL place it the same way.
  PostgreSQL and Oracle treat `null` as the largest value, sorting it last in ascending order and first in descending order (EF Core follows the database it connects to).
  A test that depends on where the `null` values land is not evidence about PostgreSQL or Oracle.
- **UNIQUE constraints are enforced, but the exception type is not the database's.**
  A direct insert, update or bulk insert, and a graph save, are rejected when they would leave two rows holding the same values on a constraint the diagram declares.
  The rules are `CheckUniquenessAsync`'s: a value tuple containing a `null` is not compared, and the row being written is excluded by its primary key.
  Skipping null tuples follows the ANSI semantics most dialects use, where SQLite, PostgreSQL and others accept any number of NULL rows.
  A SQL Server UNIQUE constraint instead treats NULLs as equal and allows only one NULL row, and the in-memory store does not reproduce that SQL Server behavior (the QuickER Repository for SQL Server checks by that rule, see [Uniqueness pre-check](code-generation-saving.md#uniqueness-pre-check-checkuniquenessasync)).
  A bulk insert is validated in full before any of it is applied, and a graph save is judged by the state it would leave behind, so it can free a value on one row and take it on another within the same save, and a violation drops the save whole.
  The violation is an `InvalidOperationException`, as a duplicate primary key is, whereas a real database raises its provider's own exception (`SqlException` with error 2627, for one), so a test that branches on the exception type is not backed by the database.
  A logical unique constraint (see [Logical constraints](code-generation.md#logical-constraints)) is not enforced either, as the database does not hold it.
  The user-defined checks added through `CollectCustomUniquenessChecks` are not enforced, being rules of the application rather than constraints the database holds, and neither is seeding through `InMemoryDataStore.Put` / `InMemorySampleData.Seed`.
- **Foreign keys are not enforced, and referential actions are not reproduced.**
  The store keeps rows and nothing else, so an insert or update may leave a child pointing at a parent that does not exist, and `DeleteAsync(id)` removes the parent alone, leaving its children behind whatever the foreign key's `ON DELETE` says.
  A real database refuses the first, and refuses the second or (with `ON DELETE CASCADE`) deletes the children along with the parent.
  A graph save with `cascadeDelete` and a cascading `ExecuteDeleteAsync` behave as they do elsewhere, since they delete the descendants themselves rather than relying on the database's action.
- **NOT NULL is not enforced.**
  An insert or a graph save stores a row whose NOT NULL column is `null` as it is.
  Writing `null` through the Stream accessor of an excluded unbounded binary column (`Write{Column}Async(id, null)`) stores `null` even in a NOT NULL column, and a later read returns no data.
  A real database refuses all of these.
  A test that depends on writing `null` to a NOT NULL column is not evidence about the database.
- **A `SaveConflictException` can surface after the After hooks have already run.**
  Writes are staged and published as one unit, and the publish re-verifies the rows the save started from.
  That happens after `AfterSaveAsync`, since the hooks run outside the store lock.
  A real database has taken its locks long before that point, so a test that asserts "the After hook ran, therefore the save is done" holds against a database and not here.
- **Types without a rowversion column are last-write-wins under concurrent saves.**
  The publish verification only covers types that carry a concurrency token, so two saves racing on the same versionless row leave the later one's values.
  Last-write-wins stops short of resurrection, though.
  If another writer deleted the row in the meantime, the save that was updating it fails with `SaveConflictException` (`SaveConflictReason.NotFound`) rather than putting the stale snapshot back.
  A real database's UPDATE would simply affect no rows, and dropping the write silently would report a saved row that is not there.
  A staged delete for such a row is not a conflict, since deleting a row that is already gone is the same no-op it is against a database.
  A save with `SaveOptions.RequireAllOperations` reports such a delete as `SaveConflictReason.NotFound`, though.
  Both of those rules apply to versioned types as well, because existence is settled before the version is compared.
  A save that deletes a row and adds a new row with the same key is the exception: when another writer removed the old row meanwhile, the delete finds no row and the new row is still written, as a database's DELETE and INSERT would do.
  Last-write-wins is per column, here and under `ForceOverwrite`.
  The columns the save did not write keep what the store holds when the save publishes: an excluded unbounded binary column that an update carried over, or the rest of a row whose only write was an After hook's blob.
  So another writer's blob or column written meanwhile is not put back to an older value, while a column both of them wrote keeps the save's value.
- **`InsertWhenUpdateMissing` does not cover the publish window.**
  The choice between an UPDATE and the fallback INSERT is made during the save phase, while the store lock is held.
  If another writer deletes the row after that, the save is left holding a staged update, and the publish verification reports `SaveConflictException` (`SaveConflictReason.NotFound`) instead of turning the write into an insert.
  A real database has no such window, since its statement sees the row's absence at the moment it writes, so a test that relies on `InsertWhenUpdateMissing` surviving a concurrent delete is testing this backend only.
- **A `DateTime` keeps its kind and a `decimal` keeps its scale, where a database returns them in its own form.**
  The in-memory store returns the values as they were written: the `DateTimeKind` of a `DateTime`, and the scale of a `decimal` (the digits after the point, trailing zeros included).
  The database repositories (the QuickER Repository, EF Core, and the remote services in front of them) read a `DateTime` back as `DateTimeKind.Unspecified`, on SQL Server and on SQLite alike.
  The ticks stay as written in a `datetime2` column and in SQLite, which keeps seven fractional digits.
  A `decimal` comes back at the scale the column declares on SQL Server (`1.1` in a `decimal(10,2)` column reads back as `1.10`) and without trailing zeros on SQLite (`1.10` reads back as `1.1`).
  The values compare equal across the backends, since `DateTime` equality ignores the kind and `decimal` equality ignores the scale, so a test that compares them with `==` holds on every backend.
  A test that reads `Kind`, formats the value, or compares its text is testing this backend only.
- **SQL Server changes some values as it stores them, where the in-memory store keeps them as written.**
  A `decimal` with more fractional digits than its column is rounded to the column's scale, a half rounding away from zero (`1.245` in a `decimal(10,2)` column is stored as `1.25`).
  Fractional seconds beyond the scale of a `datetime2(n)`, `time(n)`, or `datetimeoffset(n)` column are rounded too, a half rounding up, and a `date` column keeps only the date of a `DateTime`.
  An `nchar(n)` value comes back padded with spaces to `n` characters.
  A shorter value written to a `binary(n)` column comes back padded with `0x00` bytes to `n` bytes (`0x09` in a `binary(4)` key reads back as `0x09000000`).
  Keys and condition values are compared as the column would store them, so the shorter value and the padded one find the same row (the binary paragraph of ["Letter case, whitespace, and date parts"](code-generation-queries.md#letter-case-whitespace-and-date-parts)).
  A `varchar` or `char` column keeps the characters its code page can hold (code page 1252 under the default collation) and turns any other character into `?` or a similar character (`Ā` into `A`).
  The QuickER Repository and EF Core store the same value on every path, `BulkInsertAsync` included.
  A test that relies on such a value staying as written is not evidence about SQL Server.

## Multi-target repositories (sqlserver + sqlite)

Specifying `--repository-dialects sqlserver,sqlite` outputs the neutral contracts once and the per-dialect implementations into the `.SqlServer` / `.Sqlite` sub-namespaces, letting you write to multiple DBs from the same process with keyed DI.

```csharp
services.AddGeneratedSqlServerRepositories(serviceKey: "server", sqlServerConn);
services.AddGeneratedSqliteRepositories(serviceKey: "local", sqliteConn);

// The resolving side picks the same contract type by key
var server  = provider.GetRequiredKeyedService<ICustomerRepository>("server");
var local   = provider.GetRequiredKeyedService<ICustomerRepository>("local");
```

The shared Entity can only have one type, so each column type must map to the same C# type on both SQL Server and SQLite; when they differ, generation stops with an error that names the column.
SQLite treats the SQL Server types `smalldatetime`, `smallmoney`, and `image` the same as `datetime`, `money`, and `blob` (SQLite keeps `smalldatetime` values without rounding them to the minute).
It also reads `dec` as `decimal` and `binary varying` as `varbinary`.
Generation refuses single-precision `real` and `float(1)` to `float(24)` columns in a multi-target build.
They are `float` on SQL Server, but SQLite's `REAL` is a double-precision `double`.
Use `float(53)` (`FLOAT` in a SQLite diagram) for a multi-target build.
SQLite-only type names such as `BLOB`, `BOOLEAN`, and `DOUBLE` are refused too, because they aren't SQL Server types.
`INTEGER` is refused as well, because it is a 4-byte `int` on SQL Server and an integer of up to 8 bytes on SQLite.

### Row version columns in a multi-target build

A `rowversion` column resolves to different C# types per dialect (`byte[]` on SQL Server, a date/time or an unknown type on SQLite), and the shared Entity can only have one.
QuickER unifies it to the row-version resolution, `byte[]` with `[StoreGeneratedColumn]`, and reports the columns it unified through an Info diagnostic instead of failing with a type-mismatch error.
The two sides then mean different things, and that difference is the point.

| Side | What the column is | Writes | Version guard |
|---|---|---|---|
| SQL Server (server) | A concurrency token the database assigns | Excluded from INSERT / BulkInsert / UPDATE; the assigned version is read back onto the entity | Yes: a stale version raises `SaveConflictException` |
| SQLite (local copy) | An ordinary binary column | Written by INSERT / BulkInsert / UPDATE like any other column | **No**: the write goes through whatever the entity holds |

That makes the column the natural place for a local copy to mirror the server's version.
Read a row from the server, version included, store it locally as-is, and later send the mirrored version back as the guard value of the server-side update.
A row created locally simply has no version yet, which is why the dialect switch also lifts NOT NULL on that column (see [Dialect switching](database.md#dialect-switching)).

```mermaid
sequenceDiagram
  participant App as Application
  participant S as SQL Server (server)
  participant L as SQLite (local)
  App->>S: Read a row, version included
  S-->>App: The row (with its version)
  App->>L: Store it as-is (the version too)
  App->>L: Later, read the row
  L-->>App: The row (the mirrored version)
  App->>S: Update with that version as the guard
  alt The version is stale
    S-->>App: Refused as a conflict (SaveConflictException)
  end
```

#### Known limitations

- **The local side is not protected.**
  SQLite runs no version guard, so two local writers overwrite each other.
  The version is data there, not a lock.
- **Nothing keeps the mirror fresh.**
  The column holds whatever was written last.
  If a sync is skipped, a later push using that value is rejected by the server as a conflict, which is the intended outcome: reload and reapply.
- **`ForceOverwrite` is a no-op on the local side**, since there is no guard to waive.
- The EF Core Repository cannot be combined with a multi-target build (a diagnostic error), so the mirroring described here applies to the QuickER Repository.

Keeping the mirror in step is a job you can write yourself against these two repositories, or hand to [Bidirectional sync support](code-generation-sync.md#bidirectional-sync-support---generate-sync-support), which generates it.

## Switching the backend in a desktop app

A desktop app can pick where its data lives from a setting, using only the registrations the generated code already has.
This section builds one with three modes: the server over HTTP, a direct connection to SQL Server, and the local SQLite database alone.
In every mode, [bidirectional sync](code-generation-sync.md#bidirectional-sync-support---generate-sync-support) keeps the local SQLite database in step with the server.
The build is a multi-target one (`--repository-dialects sqlserver,sqlite`) with `--generate-sync-support` and `--generate-remote-services`.
The example uses the QuickER repositories, because the registrations of the EF Core and in-memory repositories have no keyed form.

### Which type to depend on

**Code that should work in every mode depends on `I{Entity}RemoteRepository`.**
The HTTP client registers only that contract.
The SQL Server and SQLite registrations register `I{Entity}Repository` and hand back the same instance as `I{Entity}RemoteRepository` within a scope.
What `I{Entity}Repository` adds (`Query()`, raw SQL, and bulk insert) does not cross the network (see [Remote-capable interfaces](code-generation-remote.md#remote-capable-interfaces---generate-remote-contracts)), so code that needs it works against the local database, under its own key.

### Registering each mode

```csharp
using Sqlite = MyApp.Repositories.Sqlite;   // the namespace of the SQLite repositories in your build

public enum BackendMode { Http, SqlServer, LocalOnly }

public sealed record BackendSettings(
    BackendMode Mode,
    string LocalConnectionString,
    string ServerAddress,
    string SqlServerConnectionString);

public static class BackendRegistration
{
    public static IServiceCollection AddBackend(this IServiceCollection services, BackendSettings settings)
    {
        // 1. The local database first: the sync engine wraps the connection factory registered under "local"
        services.AddGeneratedSqliteRepositories(serviceKey: "local", settings.LocalConnectionString);

        // 2. The server side under "server", with the sync source that reaches it
        switch (settings.Mode)
        {
            case BackendMode.Http:
                services.AddGeneratedHttpRemoteRepositories("server", settings.ServerAddress);
                services.AddGeneratedHttpSyncSources(settings.ServerAddress);
                break;

            case BackendMode.SqlServer:
                services.AddGeneratedSqlServerRepositories(serviceKey: "server", settings.SqlServerConnectionString);
                services.AddGeneratedDirectSyncSources(serverServiceKey: "server");
                break;

            case BackendMode.LocalOnly:
                // "server" works on the local database and opens its connections through the local connection factory
                services.AddGeneratedSqliteRepositories(serviceKey: "server", settings.LocalConnectionString);
                services.AddKeyedSingleton<Sqlite.ISqlConnectionFactory>(
                    "server",
                    (provider, _) => provider.GetRequiredKeyedService<Sqlite.ISqlConnectionFactory>("local"));
                break;
        }

        // 3. The sync engine last
        return services.AddGeneratedSyncEngine(localServiceKey: "local");
    }
}
```

| Key | `Http` | `SqlServer` | `LocalOnly` |
|---|---|---|---|
| `"local"` | The SQLite repositories, which sync keeps | The same | The same |
| `"server"` | `I{Entity}RemoteRepository` over HTTP | The SQL Server repositories | The SQLite repositories on the local database |
| No key | The HTTP sync sources and `SyncEngine` | The direct sync sources and `SyncEngine` | `SyncEngine`, which is not resolved in this mode |

**Register the local database first, the server side next, and `AddGeneratedSyncEngine` last.**
`AddGeneratedSyncEngine` wraps the connection factory registered under the local key, so that registration has to be there already (see [Wiring it up](code-generation-sync.md#wiring-it-up)).
The keys are the ones the other examples on this page, in [Remote access](code-generation-remote.md), and in [Bidirectional sync](code-generation-sync.md) use: `"server"` for the side the app works against, `"local"` for the SQLite database that sync keeps.
The sync sources and `SyncEngine` have no key, because a container holds one engine.

**The consumers do not see the mode.**
A screen that works against the server asks for `[FromKeyedServices("server")] I{Entity}RemoteRepository`, and in local-only mode it gets the local database through the same type.
A screen that reads the synced data on the device asks for `[FromKeyedServices("local")] I{Entity}Repository`.

**In local-only mode, `"server"` opens its connections through the local connection factory.**
That is the factory `AddGeneratedSyncEngine` wraps: every connection it hands out, as it opens, puts the sync triggers in place and clears the flag the triggers check if it was left set (see [How local edits are captured](code-generation-sync.md#how-local-edits-are-captured)).
Writes made in local-only mode are therefore recorded as unsent changes, and the first sync after switching to another mode sends them.
A `"server"` registration that kept a connection factory of its own would open its connections without that check.
The replacement may also come after `AddGeneratedSyncEngine`.
It looks up the local connection factory only when the container builds it, so it gets the wrapped one in either order, and the engine refuses only a connection factory registered again under its own local key.

**Local-only mode registers no sync source, so the app does not resolve `SyncEngine` in that mode.**
Resolving the engine there fails on the missing source.

**An app that never syncs again can leave `AddGeneratedSyncEngine` out of local-only mode.**
Nothing then puts the triggers in place or checks them as connections open, so a write made meanwhile is recorded only if triggers left by an earlier sync are still on its table.
Switching that database back to sync therefore does not send every change made without the engine.

### One scope per operation

**Open a scope for each operation, and resolve the repositories and the engine inside it.**
The repositories, `SyncEngine`, and the sync sources are registered as Scoped, and the connection factories, the SQL executors, and the shared HttpClients as singletons.
A desktop app has no request to bound a scope, so it opens one for each command and disposes it when the command ends.

```csharp
public sealed class CustomerListViewModel(IServiceScopeFactory scopeFactory)
{
    public async Task<bool> UpdateAsync(CustomerEntity customer, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredKeyedService<ICustomerRemoteRepository>("server");

        return await customers.UpdateAsync(customer, cancellationToken: ct);
    }

    public async Task<SyncResult> SyncAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<SyncEngine>().SyncAsync(cancellationToken: ct);
    }
}
```

A Scoped service resolved from the root provider lives until the provider is disposed, together with what it resolved, such as your save hooks, and a container that validates scopes refuses the call.
A view model that lives as long as its window therefore takes `IServiceScopeFactory` rather than the repositories.
A scope opens no connection of its own: a QuickER repository opens a connection for each call and closes it when the call ends.

### Containers without keyed services

The generated registrations go into an `IServiceCollection`, and their factories call `GetRequiredKeyedService`.
A container that builds from them needs the following.

- Keyed registrations (`ServiceDescriptor.IsKeyedService`) and `IKeyedServiceProvider`, for the generated factories and for `[FromKeyedServices]`
- The Scoped lifetime and `IServiceScopeFactory`
- Disposal of the singletons it created, which is what closes the shared HttpClients

A container without them can leave the generated registrations to a Microsoft.Extensions.DependencyInjection `ServiceProvider` built from the same `IServiceCollection`.
Give the app's container only that provider's `IServiceScopeFactory`, resolve the repositories and the engine inside the scopes it opens, and dispose the provider when the app closes.
