# Repositories and queries

*English | [日本語](code-generation-queries.ja.md)*

This page is part of [Using the generated code](code-generation.md) and covers the following sections.

- [QuickER Repository](#quicker-repository)
- [Queries (expression tree → SQL)](#queries-expression-tree--sql)
- [Graph fetch (`IncludeGraph`)](#graph-fetch-includegraph)
- [Raw SQL escape hatch](#raw-sql-escape-hatch)

## QuickER Repository

A lightweight repository with minimal dependencies (ADO only).
The supported dialects are SQL Server (plain SELECT, and `FOR JSON` for a query with `Include`) and SQLite (plain SELECT plus multi-query), and the DI-registration extensions are generated with per-engine names (`AddGeneratedSqlServerRepositories` / `AddGeneratedSqliteRepositories`).

```csharp
// DI registration (the generated extension method; choose SqlServer / Sqlite by dialect)
var provider = new ServiceCollection()
    .AddGeneratedSqliteRepositories(connectionString)
    .BuildServiceProvider();

var customers = provider.GetRequiredService<ICustomerRepository>();
```

The registration also wires up `ISqlExecutor`, the entity-independent raw SQL executor, and hands it to every repository it registers.
Registering your own implementation after the generated extension therefore makes the repositories' raw SQL methods go through it as well, which is how you add logging, metrics, or retries around raw SQL.
A repository constructed by hand takes the executor as an optional third argument and builds the default one when it is omitted.

### Connections and schema bootstrapping

The generated `SqlConnectionFactory` is what opens every connection, and on **SQLite it enables foreign key enforcement by default**.
SQLite checks foreign keys only when a connection asks it to, so without this the foreign keys in the generated DDL would be silently inert: a child row could reference a parent that does not exist, and deleting a parent would leave its children behind.
Since the schema declares the constraints, enforcing them is the correct default.
An explicit `Foreign Keys` keyword in the connection string is honored exactly as written, so `Foreign Keys=False` restores the provider's own behavior.

For creating a schema from the DDL QuickER generates, `SqliteSchemaBootstrap.ApplyDdlAsync` / `SqlServerSchemaBootstrap.ApplyDdlAsync` open a connection and run the whole script in one call.

```csharp
var ddl = await File.ReadAllTextAsync("Shop.sql");
await SqliteSchemaBootstrap.ApplyDdlAsync(connectionString, ddl);

// A large script on a slow machine may need longer than the provider's default command timeout
await SqliteSchemaBootstrap.ApplyDdlAsync(connectionString, ddl, TimeSpan.FromMinutes(5));
```

This is a bootstrap convenience for development, tests, and samples, not schema management.
It knows nothing about versions, about what already exists, or about rolling back, so anything that outlives a throwaway database wants a migration tool instead.
EF Core mode draws the same line: it connects to an existing schema, and Migrations are out of scope.

Every time it opens a connection, including a pooled one coming back, the SQLite factory also sets SQLite's busy timeout to the connection string's `Default Timeout` (30 seconds unless you set it), so a statement that finds the database locked by another connection waits instead of failing at once.
The provider itself retries a locked database only on a statement's first step, and a write that commits on a later step, such as an `INSERT`, `UPDATE` or `DELETE` with `RETURNING` passed to `QueryBySqlAsync` / `QueryProjectionBySqlAsync` / `ExecuteScalarSqlAsync` / `ExecuteSqlAsync` outside a transaction, would otherwise fail with "database is locked" whenever another connection was reading.
`Default Timeout=0` means no limit, as it does for the provider's own commands.
Three things follow from this:

- While SQLite waits, the cancellation token is not observed; a cancelled call returns only when the lock is released or the timeout runs out.
- The wait applies only to connections that the generated `SqlConnectionFactory` opens.
  A repository given your own `ISqlConnectionFactory` does not get it unless your factory sets the busy timeout itself.
  The EF Core repositories get the same wait from an interceptor (see [EF Core mode](code-generation-backends.md#ef-core-mode-generateefcorerepositories)).
- The connection string has no keyword for the busy timeout.
  To use another value, run `PRAGMA busy_timeout` on the opened connection; the value you set last replaces the factory's for that connection until it opens again.

### Basic operations

```csharp
await customers.InsertAsync(new CustomerEntity { CustomerId = 1, Name = "Alice" });
var one  = await customers.GetByIdAsync(1);
var all  = await customers.GetAllAsync();
one!.Name = "Alice (renamed)";
await customers.UpdateAsync(one);
await customers.DeleteAsync(1);
await customers.BulkInsertAsync(manyCustomers);   // bulk insert
```

`BulkInsertAsync` keeps the same contract on every backend.
A `null` element is skipped, as it is in a graph save's list, and the return value counts only the rows actually inserted.
An empty collection returns 0 without opening a connection, and a cancellation already requested on entry throws before anything is written.
Each row is written with the foreign keys it carries, and the navigations of the entities are neither read nor changed.
A row whose navigation points at another row of the same batch keeps its own foreign key, and the caller's entities keep the navigations and foreign keys they had.
The QuickER Repository inserts the rows in the order given, so pass a self-referencing parent before the rows that refer to it.
EF Core sorts the statements by their dependencies and the in-memory repository does not check foreign keys, so parents first is the order that works on every backend.

On SQL Server the bulk insert runs through `SqlBulkCopy` with `CheckConstraints` always on.
Foreign key and CHECK constraints are honored, so a row the row-at-a-time `InsertAsync` would reject fails the copy too.
`SqlBulkCopy` skips those checks unless asked, which would otherwise let a bulk insert write rows the rest of the API refuses.
`FireTriggers` is always on too, so the table's insert triggers run as they run for `InsertAsync` (see [Tables with triggers](code-generation-columns.md#tables-with-triggers)).
`KeepNulls` is always on as well, so a `null` is stored as NULL even in a column with a DEFAULT, as `InsertAsync` stores it.
The copy times out after the connection string's `Command Timeout` (30 seconds unless it says otherwise).

The server fits each value of a row-at-a-time `InsertAsync` to its column, while `SqlBulkCopy` fits the values on the client, so the QuickER Repository fits them the server's way before the copy.
Fractional seconds beyond the scale of a `datetime2(n)`, `time(n)`, or `datetimeoffset(n)` column are rounded, a half rounding up and the date carrying over.
A value that would round past the end of the type's range stops at the last value at that scale (`DateTime.MaxValue` is stored as 9999-12-31 23:59:59.99 in a `datetime2(2)` column).
A string longer than its column whose excess is only spaces (U+0020), and a binary value whose excess is only `0x00` bytes, are cut to the column's length, as the server does on an `InsertAsync`.
A non-Unicode column converts a character to its code page before the server looks at the trailing spaces, so a value whose excess the column's code page turns into spaces (an ideographic space in a column of code page 1252, for one) is stored by `InsertAsync` and refused by `BulkInsertAsync` alone.
A column whose code page has that character, such as one with a Japanese collation, refuses the value on both paths.
A value outside the column's range, such as a string with other characters in its excess or a `decimal` too large for its precision, is refused on every path.
The type and message of the exception differ by path (`SqlBulkCopy` checks lengths on the client and throws an `InvalidOperationException`, for one), so do not branch on the exception type.

On SQL Server, a string with a character outside ASCII is sent as Unicode text (`nvarchar`) even to a `varchar`, `char` or `text` column, and the server converts it to the column's own code page.
This keeps the characters that the column can hold even when its collation differs from the database's default one; a character that the column's code page does not have is still stored as `?` or a similar character.
A key in a `WHERE` is sent the same way, so a key stored with `?` in place of a character is not found by its original text.
Declare the column as `nvarchar` to store such keys, and correct the keys of rows that are already stored that way.
On a `varchar` key column whose collation name starts with `SQL_`, looking up such a key may scan the index instead of seeking in it.

## Queries (expression tree → SQL)

```csharp
var result = await customers.Query()
    .Where(c => c.Name.Contains("Ali") && c.Balance >= 1000m)   // LIKE escapes wildcards automatically
    .OrderBy(c => c.CustomerId)
    .Skip(20).Take(10)                                          // paging
    .Include(c => c.Orders)                                     // parent → child collection
        .ThenInclude(o => o.OrderLines)                         // load recursively
    .ToListAsync();
```

`Query()` is part of the Repository shared contracts, so every repository has it: the QuickER Repository, EF Core and in-memory (the remote surface does not).
The translation rules in this section are those of the QuickER Repository's translator.
The EF Core Repository leaves translation to EF Core itself, and the in-memory repository evaluates the expression tree as C#.
The same split applies to a projection (`ToProjectionListAsync`, and a named query that returns a projection) whose columns can be pruned.
EF Core translates the whole selector into SQL, so a computation inside it follows the database's rules: `x.Code.Length` becomes `LEN` on SQL Server, which ignores trailing blanks, `x.Name.ToUpper()` follows the collation, and `ToString()` uses the database's text format.
The QuickER and in-memory repositories fetch the columns the selector references and run the selector in C#.
Keep such computations out of the selector, or run them on the fetched values, when the result has to be the same on every backend.

`OrderBy` and `OrderByDescending` add an ordering after the ones already added, as LINQ's `ThenBy` does, on every repository.
They do not replace the earlier ordering as LINQ's `OrderBy` does.
A key that is already in the ordering cannot change the order again, so the QuickER Repository leaves it out of the SQL.

`Include` / `ThenInclude` calls naming the same navigation are merged into one node.
The same branching idiom as EF Core therefore writes multiple branches under `Orders`: `Include(c => c.Orders).ThenInclude(o => o.OrderLines)` followed by `Include(c => c.Orders).ThenInclude(o => o.Customer)`.
No repository links loaded rows to each other automatically.
A reference to a parent, such as the `Customer` of each order, is therefore filled only when you `Include` it, and the second branch above is what fills it.
The EF Core Repository queries without tracking and puts back the links EF Core makes on its own outside the `Include` tree, so it returns the same graph.
It cannot take this branch, though: EF Core rejects the query with an `InvalidOperationException` ("results in a cycle") when it runs.
A branch that follows the inverse of the navigation before it (here `Orders` → `Customer`) therefore works only on the QuickER Repository and the in-memory repository.
A self reference followed in the same direction again, such as `Include(c => c.Children).ThenInclude(c => c.Children)`, is not affected and works on the EF Core Repository too.

Supported: equality, comparison, `&&`/`||`, `Contains`/`StartsWith`/`EndsWith` (LIKE), `Contains` on a list (IN), date parts (`Year`, etc.), `string.IsNullOrEmpty` and `string.IsNullOrWhiteSpace`, and value-object comparison.
The item of an IN search can be a date part too (`days.Contains(x.ShippedAt.Value.Date)`).
A nullable column can be read through `.Value` (`x.ShippedAt != null && x.ShippedAt.Value.Year == 2024`).
That includes a nullable `bool` column written as a bare condition (`x.IsShipped != null && x.IsShipped.Value`) and an ordering key (`OrderBy(x => x.IsShipped!.Value)`), where a `NULL` row sorts as SQL sorts `NULL` while C# would throw on it.
A part of the predicate that reads no column, such as a closure variable, a constant, or a comparison between them, is evaluated before translation and becomes a constant condition.
`&&` and `||` stop at the left operand when it settles the result, as C# does, so `filter == null || x.Name == filter` filters nothing when `filter` is null.
The pattern of a string match follows the same rule: `filter == null || x.Name.Contains(filter)` filters nothing and `filter != null && x.Name.Contains(filter)` matches no row when `filter` is null.
In `test ? a : b` whose test reads no column, only the branch that C# picks is checked, so `filter == null ? true : x.Name.Contains(filter)` filters nothing on EF Core and the in-memory store (the QuickER Repository does not translate the conditional operator).
A `null` pattern that C# would evaluate throws `ArgumentNullException` on every backend.
Projection (Select), GroupBy, Join, and arithmetic expressions are not supported and throw at runtime; work around them with raw SQL or EF Core.

**Navigation properties cannot appear in a predicate or an ordering key.**
`Where(o => o.Customer == null)` throws `NotSupportedException`.
A navigation has no column of its own, so filter on the foreign-key column instead (`Where(o => o.CustomerId == null)`).
The in-memory backend refuses it in the same way, because the rows it stores carry no navigations to evaluate.
EF Core translates such a predicate into a join of its own, so there the limitation does not apply.

**`Skip` and `Take` apply to `CountAsync` and `AnyAsync` as they do to a fetch.**
`CountAsync` returns the number of rows `ToListAsync` would fetch for the same query, and `AnyAsync` whether it would fetch any.
A query with `Skip` or `Take` cannot run `ExecuteDeleteAsync`: a bulk delete removes every row the conditions match, so it is refused with `NotSupportedException` before any statement runs.
Narrow the rows with a condition instead, or fetch the page and delete those rows.
The remote surface has no `Query()`, and a named query's count takes no paging, so neither is affected.

**`ExecuteDeleteAsync` deletes the rows the conditions match.**
With `cascadeDelete: true` it deletes their descendants along the cascade first, and the number it returns counts every row it deleted, the matching rows and their descendants together.
The rows it deletes are the ones the conditions match at the start.
When a database trigger rewrites a column of the condition as the descendants are deleted, the rows matched at the start are still deleted, and a row that comes to match later is not.
The QuickER Repository keeps their keys in a temporary table, `quicker_deleted_keys`, and drops it afterwards; a table whose cascade reaches no child does not use it.
On SQL Server the whole cascade runs as one command, so `CommandTimeout` covers the entire deletion.
A cyclic cascade is refused with `NotSupportedException` before any statement runs.
Every table the cascade reaches needs a single-column primary key: a child table with a composite primary key, or with none, makes the cascading delete fail with `InvalidOperationException` on every backend.
A graph save that writes or deletes such a child fails the same way on the QuickER and in-memory repositories, which handle only rows with a single-column primary key.
On EF Core, where a condition may read a navigation, the keys of the matching rows are read first and the deletes go by those keys, so a condition such as `o => o.OrderLines.Any()` deletes the matching rows together with their descendants (the conditions are not evaluated again once the descendants are gone).

### Null compensation

Nulls in an equality comparison and in an IN search are compensated so that every backend agrees with C# and EF Core.

| What you write | The SQL it becomes |
|---|---|
| `col == null` (also when a variable or expression evaluates to null) | `col IS NULL` |
| `col != null` (same) | `col IS NOT NULL` |
| `col != value`, value non-null | `(col <> @p OR col IS NULL)` |
| `a == b`, column to column | `(a = b OR (a IS NULL AND b IS NULL))` |
| `a != b`, column to column | `(a <> b OR (a IS NULL AND b IS NOT NULL) OR (a IS NOT NULL AND b IS NULL))` |
| `list.Contains(col)`, list holds a null | `(col IN (@p0) OR col IS NULL)` |
| `!list.Contains(col)`, list holds a null | `(col NOT IN (@p0) AND col IS NOT NULL)` |
| `!list.Contains(col)`, no nulls in the list | `(col NOT IN (@p0, @p1) OR col IS NULL)` |

The reason is that a bare comparison such as `col <> @p` or `a = b` drops `NULL` rows as UNKNOWN, while C# and EF Core both read `NULL` as different from a non-null value and two `NULL` sides as the same.
Binding a null as an ordinary parameter would leave `col = @p`, which SQL's three-valued logic makes false for every row.
Whether a column allows `NULL` cannot be decided reliably from the expression tree, so the column side is compensated unconditionally; on a column that is never `NULL` the added disjunct simply never holds.

**Some combinations are deliberately left alone.**
A column compared against a value needs nothing on the `==` side, where SQL and C# already agree that a `NULL` column does not match a non-null value.
The relational operators (`<` `<=` `>` `>=`) still bind the null as a parameter, because they have no null-aware SQL counterpart.
On the QuickER Repository, the ordering operators of a value object are the exception, because they treat `null` as the smallest value.
`col < null` matches no row, `col <= null` the rows whose column is `NULL`, `col > null` the other rows, and `col >= null` every row.
Against a non-null value, `col < v` and `col <= v` also match the rows whose column is `NULL`, and two value-object columns are compared in the same order.
This applies to the operators the generated value objects declare; an ordering operator a hand-written value object or partial class declares is refused like a user-defined `operator !` (below).

An IN search has a few cases the table does not cover.

- A null mixed into the collection is not bound as an element; it folds into an `IS NULL` test on the column.
  SQL's `IN` never matches a value against `NULL`, so binding it would never reach a row whose column is `NULL`, while C# and EF Core both read a list containing null as matching such a row.
- A list without nulls keeps the plain `col IN (...)`.
  Only its negation is compensated, for exactly the reason the column side of `!=` is: C# and EF Core both count null as *not* contained in a list of non-null values and so read the negation as true, while the bare `NOT IN` is UNKNOWN for those rows and drops them.
- A list of nothing but nulls has no value left to compare against once the nulls are folded out, so it becomes `IS NULL` / `IS NOT NULL` on its own.
- An empty list matches no row for `IN` and every row for `NOT IN` (`IN ()` is invalid SQL, so it becomes a constant condition).
  Both agree with C#'s `Contains`.

A `Contains` whose collection compares with a comparer other than the default one is refused with a `NotSupportedException` that names the comparer.
That covers a `HashSet` built with a comparer, the keys of a dictionary built with one, and `Contains` given a comparer.
Every comparer other than the default instance is refused, including one that compares as the default does (`StringComparer.Ordinal`), because the database compares by its collation and nothing guarantees that it agrees with the comparer.
In C# the comparer decides which values are equal, while `IN` compares the values themselves by the database's rules.
A `null` comparer and `EqualityComparer<T>.Default` are translated as a plain `IN`.
`Comparer<T>.Default` is translated as a plain `IN` only when it orders by the value itself: the numeric types, `char`, `bool`, enums, `DateTime`, `DateTimeOffset`, `TimeSpan`, `DateOnly`, `TimeOnly`, and `Guid`.
`Comparer<T>.Default` of any other type is refused, nullable forms included, because it runs the type's own `CompareTo`.
That covers `Comparer<string>.Default` (the comparer of a `SortedSet<string>` built without one), which compares by the current culture, `Comparer<object>.Default`, which runs the `CompareTo` of each element, and the default comparer of a value object or a type of your own.
A `Contains` over value objects whose type overrides `Equals` is refused for the same reason, because the default equality runs that override.
A `Contains` whose receiver answers by key but does not enumerate those keys (an `ILookup`, a `KeyedCollection`, or a non-generic dictionary such as `Hashtable`) cannot be read as a list of values and is refused.

A `Contains` becomes an `IN` only when the collection's own `Contains` is known to compare by the default equality or by a comparer that can be read.
Arrays, `List<T>`, `LinkedList<T>`, `Queue<T>`, `Stack<T>`, `ArraySegment<T>`, `ImmutableArray<T>`, `ImmutableList<T>`, the values of a dictionary, and `ArrayList` compare by the default equality.
A `Contains` over the result of a LINQ operator (`Select`, `Where`, `Distinct`, `Concat`, and the others) is refused with a `NotSupportedException` that names the type of the result.
How such a `Contains` compares is decided by .NET, which may hand the call to the comparer of the source collection or enumerate with the default equality, and the answer can change between .NET versions.
Sets and the keys of dictionaries (`HashSet<T>`, `SortedSet<T>`, `FrozenSet<T>`, the immutable sets, and the keys of `Dictionary`, `SortedDictionary` and `SortedList`) are judged by their comparer, as above.
A wrapper (`Collection<T>`, `ObservableCollection<T>`, `ReadOnlyCollection<T>`, `ReadOnlySet<T>`, and the keys and values of `ReadOnlyDictionary`) is judged by the collection it wraps.
Any other `Contains`, such as one of a collection type of your own, is refused with a `NotSupportedException` that names the type, because it may compare by anything.
A type is judged by the `Contains` it actually runs, so a subclass of a listed type that overrides or re-implements `Contains` is refused too.
A static `Contains` becomes an `IN` only when it is `Enumerable.Contains` or `MemoryExtensions.Contains`.
An extension method of your own named `Contains` and `Queryable.Contains` are refused with a `NotSupportedException` that names the method or its declaring type.
Pass the values as a list instead (`.ToList()` or `.ToArray()`).

Negation flips the operator instead of wrapping the comparison in `NOT (...)`.
`!(a == b)` and `!(a != b)` therefore get exactly the compensation the opposite operator gets on its own.
A negated `Contains` is folded into the IN clause the same way, emitting the `NOT IN` forms above.
A negated ordering of value objects is flipped to its complement in their order (`!(col > v)` becomes `col <= v`).
A negated ordering of other values keeps the rows where a side is `NULL`, because C# reads the comparison as false there and its negation as true.
`!(col > v)` becomes `(NOT (col > @p) OR col IS NULL)`, two columns get the disjunct for each, and against a `null` value the negation matches every row.
A negated negation cancels out, so `!(!(a != b))` is translated as `a != b` with its compensation intact, and any deeper stack of negations collapses the same way.
Negating anything other than an equality, an ordering, or an IN search produces `NOT (...)`.
A user-defined `operator !` (one a hand-written value object declares) is refused with a `NotSupportedException` that names the type, because SQL cannot run it; write the negation on the value instead (`!x.IsActive.Value`).
A user-defined `==`, `!=` or `Equals` overload or override (one a hand-written value object or a partial class of a generated one declares) is refused with a `NotSupportedException` that names the member, for the same reason.
Compare the values instead (`x.Code.Value == code`).
A substring match between two columns (`!x.Name.Contains(x.Other)`) is one of them: it becomes `NOT (... LIKE ...)`, and a row where either column is `NULL` matches neither the match nor its negation (C# throws on such a row, so guard it with `!= null`).

`col.Equals(value)` with the `object` overload is false in C# when the value's runtime type differs from the column's (`x.Id.Equals(10L)` on an `int` column), so it is translated as a condition that matches no row, and its negation as one that matches every row.
`col.Equals(value)` with a non-null value of the column's own type is translated as `col == value`, so it takes every compensation `==` takes, its negation included.
`col.Equals(value)` with `null` (the `null` constant or a variable holding `null`) is not bound as a parameter: it matches the rows whose column is `NULL` when the receiver is a nullable value type (`x.Amount.Equals(null)`), no row for any other receiver (a string, a value object, a non-nullable value type), and its negation becomes `col IS NOT NULL`, with `StringComparison` or without.
On the QuickER Repository, `Equals` is translated only when it is called on the column (`x.Col.Equals(value)`): the static `string.Equals(x.Col, value)` and an `Equals` called on the value (`value.Equals(x.Col)`) are refused with a `NotSupportedException`.
On a value object whose type overrides `Equals` (a partial class of a generated value object that overrides `Equals(object)` or the typed `Equals`, even one that only calls the base), `==`, `!=`, `Equals` and `IN` are refused with a `NotSupportedException` that names the override, because the comparison runs that code.
A date part can be the receiver or the argument (`x.At.Value.Date.Equals(day)`, `x.Day.Equals(x.At.Value.Date)`).
`col.Equals(other)` with another column or date part of the same type is translated as `col == other`, so a row where both are `NULL` matches, and its negation takes the compensation `!=` takes.
A negated `Equals` with `StringComparison.OrdinalIgnoreCase` takes the same compensation as `!=`: against a value it keeps the rows whose column is `NULL`, and between two columns it keeps a row where only one side is `NULL`.
A `Contains` over a list of `object` skips the elements whose runtime type is not the column's type, since the `Equals(object)` of .NET and of the generated code makes such an element equal to no row.
An element whose type overrides `Equals(object)` in your own code is refused with a `NotSupportedException` that names the override, because C# calls that override to decide whether the list contains the row's value.
An `==` or `!=` with an operand of static type `object` (`(object)x.Id == (object)value`, `x.Name == (object)value`) is a reference comparison in C#, so it is refused with a `NotSupportedException` unless the other side is the `null` constant (the EF Core Repository compares the values instead).

> **Known limitation**: the flip only applies when the `!` sits directly on a comparison.
> `!(a == b && c)` is not rewritten by De Morgan's laws: it becomes `NOT (...)` around individually compensated operands, and `NOT (UNKNOWN)` is still UNKNOWN, so a row that a `NULL` made UNKNOWN inside the parentheses is dropped where C# and the in-memory and EF Core backends would have kept it.
> Where a `NULL` is possible, write the negation on the comparison itself (`a != b || !c`), which takes the flip and agrees with them.

The mini DSL's `NOT` does not run into this limitation: the code generator pushes every `NOT` down to the individual comparisons by De Morgan's laws before it writes the C#, so `NOT (qty < 10 OR name = 'x')` is generated as `!(e.Qty < 10) && e.Name != "x"` and never reaches the translator as `!(... || ...)`.
The rule fits in one sentence: `NOT` and `<>` mean the same as C#'s negation, so a `NULL` row matches them, and only string matching keeps a `NULL` row out in both directions.
An ordered comparison (`<` `<=` `>` `>=`) on a nullable column is negated with an explicit "the column is `NULL`" disjunct, so `NOT qty < 10` is generated as `(e.Qty == null || !(e.Qty < 10))`, because SQL's `NOT (qty < @p)` alone would drop a `NULL` row as UNKNOWN.

> **Known limitation**: a parameter typed by a value-object column can be passed `null`.
> The QuickER Repository compares it in the value object's order (see the combinations left alone above), but the EF Core Repository leaves the comparison to EF Core, where a negated ordered comparison against that `null` is not checked against that order.

String matching in the mini DSL (`LIKE` / `CONTAINS` / `STARTSWITH` / `ENDSWITH`) is emitted against a nullable column with an explicit "the column is not `NULL`" conjunct.
`NOT LIKE` sits inside the same premise, so a `NULL` row matches in neither direction.
SQL's `LIKE` already drops `NULL` rows as UNKNOWN, so nothing changes on the SQL side.
The in-memory backend, however, compiles the expression tree and actually evaluates it, where the missing premise would raise a `NullReferenceException` on a `NULL` row.

### Limits of the simple DSL and named queries

A named query becomes a method of its table's repository, so it is generated only for a table that gets a repository.
A table whose primary key is not a single column (a composite key or no key) gets no repository, and its queries are not generated.
QuickER warns once per query, naming the query and the table.
A setup that generates no repository at all (no QuickER Repository, EF Core, or in-memory repository) generates no named query either.
It warns about neither the tables nor the queries, since the setup has chosen to have no repositories.

A query whose simple DSL condition is invalid is skipped with a warning that names it, and the rest of the code is generated.
That covers a syntax error, a column or parameter that does not exist (such as a column deleted after the query was written), and an `IS NULL` on a column that does not allow NULL.
The query definition dialog and `set_query` check the condition before saving, so this happens when the diagram changes later or the file is edited by hand.

As in SQL, `NOT` binds more tightly than `AND` in a DSL condition, and `AND` more tightly than `OR`.
`a = 1 OR b = 2 AND NOT c = 3` reads as `a = 1 OR (b = 2 AND (NOT c = 3))`.
Use parentheses to group the condition another way.
Keywords (`AND`, `OR`, `NOT`, `IS`, `NULL`, `LIKE`, `IN`, `CONTAINS`, `STARTSWITH`, `ENDSWITH`) are not case-sensitive, and `!=` means the same as `<>`.
A single quote inside a string literal is written twice (`name = 'O''Brien'` compares with `O'Brien`).

In a DSL `LIKE` literal, only a leading or trailing `%` is read as a pattern (a `%` or `_` in the middle is a validation error).
Character classes such as SQL Server's `[...]` get no special treatment: they match as strings that contain the brackets themselves.
Write a raw SQL query when you need pattern syntax.

A named query that returns a single row (`single`) and is implemented in raw SQL reads every row its SQL returns and keeps the first.
Limit the SQL yourself when it can return many rows: `TOP 1` on SQL Server, `LIMIT 1` on SQLite (with an `ORDER BY` when it matters which row comes first).

An integer literal in a DSL condition has to fit the type of the column it is compared with (for a value object column, the type the object wraps).
`tinyint_col = 256`, `smallint_col = 32768`, `unsigned_col = -1`, and an integer larger than `ulong` are not accepted: QuickER warns and skips that query instead of generating it.
Generated as written, such a comparison is always false (or always true) and the C# compiler reports CS0652.

A literal with a decimal point compared with an integer column is compared as a number, as C# compares an integer with a `double`: `qty < 1.5` holds for 1 and below, and `qty = 1.5` holds for no row.
A value object column that wraps an integer does not accept such a literal, because the object's `Create` takes an integer: QuickER warns and skips that query.

> **Known limitation**: hand-written LINQ is not checked.
> `Query().Where(x => x.Tiny == 256)` compiles with the CS0652 warning and, as in C#, matches no row.

> **Known limitation**: a literal compared with a value object column is passed to the object's `Create`, which applies the object's own rules (maximum length, digits and scale).
> The generator checks only the range of an integer literal, not these rules, so a literal that breaks one throws `ValueObjectValidationException` each time the generated method runs.
> Keep the literal within the column's definition.

A DSL string match cannot be used on a GuidKey column: `CONTAINS`, `STARTSWITH`, `ENDSWITH`, and a `LIKE` with a leading or trailing `%`.
A value object limited to the shape of a GUID has no partial-match method, and a partial match on it means little.
QuickER warns and skips that query.
An exact `LIKE` (no `%`) and `=` work.

A DSL condition on a `bool` or binary (`byte[]`) column can use only `=`, `<>`, `IN`, and `IS [NOT] NULL` against a parameter.
The DSL has no literal for these types, and QuickER warns and skips a query that uses an ordering comparison (`<` and the like) on them.
A DSL condition on a `TimeSpan` column can use comparisons against a parameter (ordering comparisons included), `IN`, and `IS [NOT] NULL`.
The DSL has no `TimeSpan` literal either.
A DSL condition on a `DateTimeOffset` column can use the same forms, and the DSL has no `DateTimeOffset` literal.
A DSL condition on a floating-point (`float` or `double`) column can use comparisons against a number literal or a parameter (ordering comparisons included), `IN`, and `IS [NOT] NULL`.
A literal compared with a `float` column is read as a C# `float` literal (`f = 0.1` compares with `0.1f`).
The DSL has no exponent notation (`1e10`).

QuickER warns and skips a query that compares a `DateTimeOffset` column with a `DateTime` parameter or list, or a `DateTime` column with a `DateTimeOffset` one.
C# converts the `DateTime` to a `DateTimeOffset` with the time zone of the machine running the code, so the answer would depend on that machine.
Declare the parameter with the column's type (the type name `datetimeoffset`, or `datetime` for a `DateTime` column), or type it by the column.

A parameter typed by a column takes the generated type of that column: its value object when value objects are on, its C# type otherwise.
The column can belong to any table in the diagram, not only the query's own table, so a query on `orders` can type `customerId` by `customers.customer_id`.
In the query definition dialog, the column list of a parameter shows the query's own columns first and then the columns of the other tables as `table.column` in table name order, and changing the query's table keeps the column a parameter takes its type from.
A projection field and an ordering name a column of the query's own table only.
A condition that compares a column with a parameter of a different value object (`memo = @regionCode`, with `regionCode` typed by `regions.region_code`) is a type mismatch, so QuickER warns and skips that query.
A parameter whose column is no longer in the diagram skips the query with a warning that names the query and the parameter.
Removing that column or its table does not change the query: the GUI status bar and the `remove_column` and `remove_entity` tools name the queries that take a parameter type from it, as `table.query`.

The result type name of a projection becomes a class in the generated namespace, so it must not collide with another type there.
QuickER refuses a name that is a generated class or interface (`OrderEntity`, `IOrderRepository`, a value object such as `AmountValue`), a runtime type, or a library type the generated code uses by its simple name (`Task`, `Expression`, and the like).
It also refuses `_` and `notnull`, which C# gives a meaning of their own where the generated code uses them.
The words the generated namespaces use (`EntityFrameworkCore`, `InMemory`, `Repositories`, `SqlServer`, `Sqlite` and `Sync`) are refused whatever the output settings are.
A name that matches a namespace of your own is a generation error only when the output you chose could not compile with it (see [Names generation refuses](code-generation.md#names-generation-refuses)).
The error names the query and the type.
The GUI's query definition dialog and `set_query` run the same check before saving.

> **Known limitation**: a parameter named like a value object class (`CustomerIdValue`, say) hides the class inside the generated condition, and the generated code does not compile.
> The class names depend on the diagram and the generation options, so the parameter name check does not cover them.
> Name parameters in camelCase.

### Type names

In a named query, a parameter or projection field that does not take its type from a column, and a scalar result, name their type with one of the names in this table.
The names are the same for every DBMS and are written in lowercase.
A DB type name (`int`, `nvarchar(100)`) or a C# type name (`DateTime`) is not one of them.
Each cell shows the C# type the name becomes on that DBMS, and "—" means the DBMS cannot use the type.

<!-- dialect-table: query-type-tokens -->

| Type | SQL Server | PostgreSQL | MySQL | Oracle | SQLite |
|---|---|---|---|---|---|
| `boolean` | `bool` | `bool` | `bool` | `bool` | `bool` |
| `tinyint` | `byte` | `short` | `byte` | `byte` | `byte` |
| `smallint` | `short` | `short` | `short` | `short` | `short` |
| `int32` | `int` | `int` | `int` | `int` | `int` |
| `int64` | `long` | `long` | `long` | `long` | `long` |
| `decimal` | `decimal` (precision required) | `decimal` | `decimal` (precision required) | `decimal` | `decimal` |
| `money` | `decimal` | `decimal` | `decimal` | `decimal` | `decimal` |
| `float32` | `float` | `float` | `float` | `float` | `double` |
| `float64` | `double` | `double` | `double` | `double` | `double` |
| `string`, `ansistring`, `xml`, `json` | `string` | `string` | `string` | `string` | `string` |
| `fixedstring`, `ansifixedstring` | `string` (length required) | `string` | `string` (length required) | `string` (length required) | `string` |
| `binary` | `byte[]` | `byte[]` | `byte[]` | `byte[]` | `byte[]` |
| `fixedbinary` | `byte[]` (length required) | `byte[]` | `byte[]` (length required) | `byte[]` (length required) | `byte[]` |
| `date`, `datetime` | `DateTime` | `DateTime` | `DateTime` | `DateTime` | `DateTime` |
| `time` | `TimeSpan` | `TimeSpan` | `TimeSpan` | — | `TimeSpan` |
| `datetimeoffset` | `DateTimeOffset` | `DateTimeOffset` | `DateTime` | `DateTimeOffset` | `DateTimeOffset` |
| `guid` | `Guid` | `Guid` | `Guid` | `byte[]` | `Guid` |
| `rowversion` | `byte[]` | — | — | — | `byte[]` |

The string and binary types take a length (`string(50)`), and `decimal` takes a precision and a scale (`decimal(18,2)`).
`time`, `datetime` and `datetimeoffset` can take the number of fractional second digits (`datetime(3)`).
A length or precision outside the range of the DBMS cannot be used: `string(5000)` works on PostgreSQL but not on SQL Server, whose limit is 4,000 (leave the length out for a longer string).

In the query definition dialog, choose a type from the list or type one in.
The list holds the types the diagram's target DBMS can use, with a sample length or precision where one is required.
When a type cannot be used, the dialog shows the reason under the field, with the type to use instead when it can tell.
You can still click OK, and the query is saved as entered.
`set_query` saves such a query too, and reports the type in a warning.
**Code generation stops with an error until the type is fixed.**

The dialog and `set_query` check a type against the diagram's target DBMS.
If you generate code for another DBMS (the CLI's `--provider`), generation checks it against that one, so the answer can differ.

### Optional parameters

A parameter of a simple DSL named query can drop the condition terms that use it when no argument is given.
This lets one query filter by only the fields a user filled in, as on a search screen.
Choose one of the following for each parameter: the choice on the parameter's row in the query definition dialog, or `omit_when` in the `parameters` of the MCP `set_query`.

| Choice | `omit_when` | The terms are dropped when |
| --- | --- | --- |
| Always use (default) | not written | never |
| Drop if null | `null` | the argument is `null` |
| Drop if null or empty | `null_or_empty` | the argument is `null` or an empty string |

The dropped terms are all the terms joined by the outermost `AND` that use the parameter.
A term inside a parenthesized `AND` counts as a term of the outermost `AND`.
When a term is a group joined by `OR`, only the alternatives that use a dropped parameter are dropped, and the group is dropped when all of its alternatives are.
With `order_id >= @minId AND (customer_id IN @customerIds OR memo = @memo)`, passing `null` for `memo` leaves `order_id >= @minId AND customer_id IN @customerIds`, and passing `null` for both leaves `order_id >= @minId`.
When every term is dropped, the query matches every row, and only the ordering and paging apply.

With the condition `order_id >= @minId AND customer_id IN @customerIds AND memo = @memo`, where `customerIds` is set to "Drop if null" and `memo` to "Drop if null or empty", the generator writes this method.

```csharp
Task<IReadOnlyList<OrderEntity>> SearchAsync(int minId, IReadOnlyList<int>? customerIds, string? memo, int take, int skip = 0, CancellationToken cancellationToken = default);

// filters by order_id >= minId only
var orders = await repository.SearchAsync(1, null, "", 20);
```

A parameter with a choice other than "Always use" takes a type that accepts `null` in the generated method (`int?` for a value type, `IReadOnlyList<int>?` for a list).
The generated method filters by the other terms with `Where`, and adds each optional parameter's terms with `Where` only when its argument is given.
An `OR` group whose alternatives use different parameters is added as one `Where` built from the alternatives whose arguments are given.
Every implementation returns the same rows as a hand-written `if` that adds a `Where`.

The choice follows these rules.

- An optional parameter can be used only in a term of the outermost `AND`, or in an alternative of an `OR` group that is such a term.
  Every alternative of that group must use exactly one parameter, and that parameter must be optional.
  Dropping an alternative keeps the meaning only between alternatives that can be dropped: dropping `b` from `a OR b`, where `a` cannot be dropped, would leave `a` alone, and dropping a term under `NOT` turns its direction around.
- Only a simple DSL query can have optional parameters.
  Raw SQL and manual queries cannot split their condition into terms.
- "Drop if null or empty" can be chosen only for a string parameter that is not a list.
  Only strings have an empty value.
  A string of only spaces is not empty, so it does not drop the terms.
- An empty list does not drop the terms.
  An empty list given to `IN` matches no row.
  Pass `null` to drop the list's condition.

The query definition dialog and `set_query` refuse, before saving, an optional parameter used under `NOT` or in an `OR` group that breaks the rule above, and "Drop if null or empty" on a list.
`set_query` refuses an optional parameter in a raw SQL or manual query before saving.
The query definition dialog does not show the choice for a raw SQL or manual query, and does not save it.
"Drop if null or empty" on a parameter that is not a string can be saved, but generation skips only that query with a warning that names it.
The query definition dialog shows the reason under the field, and `set_query` reports it as a warning.
Both check the C# type for the diagram's target DBMS, so after you change the target DBMS, reopen the dialog or check the generation warnings.
When the diagram changes later, or the file is edited by hand, an optional parameter in a raw SQL or manual query and "Drop if null or empty" on a list are generation errors, and an optional parameter used under `NOT` or in such an `OR` group skips only that query with a warning.

With remote services, the request body can leave out the property of an optional parameter.
The server reads a missing property as `null`, and the description ([OpenAPI description](code-generation-remote.md#openapi-description---generate-openapi)) does not make the property required.

### Parameters that accept null (raw SQL and manual)

A parameter of a raw SQL or manual query can be marked "Allow null" instead of choosing when to drop terms: the check box on the parameter's row in the query definition dialog, or `allow_null` in the `parameters` of the MCP `set_query`.
The argument of the generated method then takes a type that accepts `null` (`int?` for a value type, `string?` for a reference type).
The raw SQL or your manual implementation decides what `null` means.
QuickER does not split raw SQL into terms, so with a `null` argument it runs the SQL as written and binds `NULL` to the parameter.

```sql
SELECT * FROM orders WHERE (@memo IS NULL OR memo = @memo)
```

With "Allow null" on `memo` in a query with this SQL, the generator writes `SearchAsync(string? memo, ...)`, and passing `null` returns every row.

"Allow null" follows these rules.

- Only raw SQL and manual queries can use it.
  A simple DSL query drops terms with the choice of [optional parameters](#optional-parameters).
- A list parameter cannot use it.
  A `null` list cannot be expanded for `IN`, so `(@p IS NULL OR ...)` cannot be written.

`set_query` refuses "Allow null" in a simple DSL query and on a list parameter before saving.
The query definition dialog does not show "Allow null" for a simple DSL query, and does not save it.
The dialog refuses "Allow null" on a list parameter before confirming.
When the diagram changes later, or the file is edited by hand, these are generation errors.

With remote services, the request body can also leave out the property of an "Allow null" parameter.
The server reads a missing property as `null`, and the description does not make the property required.

### Query list of the query definition dialog

The query definition dialog groups the queries by table and sorts the groups by table name.
Table names are compared ignoring case first, and then with case.
The table choices and the other tables in a parameter's column list follow the same order.
Queries that point to a table not in the diagram (a hand-edited diagram) come first.

Within a table, the queries keep the diagram's order, which is also the order of the generated methods.
The "↑" and "↓" buttons under the list swap the selected query with the previous or next query of the same table.
A query at either end of its table cannot move past that end.
Clicking OK saves the new order to the diagram.
The order of the other tables' queries does not change.

"Add" opens a new query without a table on the right.
Until you choose a table, the query is not in the list and the fields other than the table are unavailable.
Once you choose a table, the query goes to the end of that table's queries.
If, before choosing a table, you select another query in the list, click "Add" again, or click "Remove" or OK, the new query is discarded without being saved.
"Add" is unavailable when the diagram has no tables.
A query that points to a table not in the diagram also keeps the fields other than the table unavailable until you choose a table.

### Fields shown in the query definition dialog

The query definition dialog shows only the fields that the implementation and the return type can use.

| Field | Shown when |
| --- | --- |
| Condition | simple DSL |
| Raw SQL | raw SQL |
| Parameter choice to drop terms | simple DSL |
| Parameter "Allow null" | raw SQL or manual |
| Order by | simple DSL, and the return type is a list, a single row, or a projection |
| Include (load together) and "Load the aggregate (IncludeGraph)" | simple DSL, and the return type is a list or a single row |
| Paging | the return type is a list or a projection |
| Projection fields and result type name | the return type is a projection |
| Scalar type | the return type is a scalar |

The dialog does not save the value of a field it does not show.
The value you entered stays on the screen, so switching the implementation or the return type back shows it again.
For example, a simple DSL list with an ordering can be switched to a manual count and confirmed: the ordering is not saved.

### Order of parameters, projection fields and orderings

In the query definition dialog, the "↑" and "↓" buttons on a row move a parameter, a projection field or an ordering up or down by one.
The parameters become the arguments of the generated method in this order, and the projection fields become the properties of the result type.
The first ordering is the main sort key, and each later one sorts the rows that are equal so far.

Changing the order of the parameters changes the signature of the generated method, so update the code that calls it.
**Swapping two parameters of the same type causes no compile error**: a call that passes them by position keeps compiling with the values swapped.

### Navigations loaded with a named query

A named query can name navigations to load together with its rows: "Include (load together)" in the query definition dialog, or `includes` of the MCP `set_query`.
Each one is a relationship of the query's table and one of its ends.
The parent end loads the parent reference of each row (`order.Customer`).
The child end loads the child collection (`order.OrderLines`), or the single child of a one-to-one relationship.
A self-referencing relationship has both ends on the query's table: the parent end loads `employee.Manager`, the child end loads `employee.Employees`, and a query can name both.
The depth is one: the navigations of the loaded rows are not followed further.
Write the chain yourself on `Query()` (`Include(...).ThenInclude(...)`) when you need more.

A named query can also load the aggregate that graph save writes: "Load the aggregate (IncludeGraph)" in the query definition dialog, or `include_graph` of the MCP `set_query`.
The generated method calls `.IncludeGraph()` right after `Query()` and then its navigations, so it loads every child collection that graph save writes, down to the grandchildren, and the navigations add to that ([Graph fetch](#graph-fetch-includegraph)).
A navigation the aggregate already loads merges into it.
Pick a parent reference, or a child that graph save does not write, as a navigation to load it as well.
The mark follows the same rule as navigations: a query of another shape gets one warning and is generated without it.

Only a query that returns entity rows (`list` or `single`) and is implemented with the simple DSL can load navigations.
Raw SQL cannot, because the SQL Server repository reads an `Include` in one SQL statement that QuickER builds itself.
The generated method calls `.Include(x => x.Navigation)` right after `Query()`, so it returns the same rows as the hand-written chain, on every implementation.
The SQL Server repository still reads them in one statement.

A navigation the generator cannot use is left out with a warning that names the query and the relationship, and the rest of the query is generated.
That covers a relationship no longer in the diagram, an end without a navigation (many-to-many, a composite key, or unresolved columns), an end that cannot be reached because the query's table is not at the other end of the relationship, and the same navigation given twice.
It also covers an end whose table (the child table of a child end, the parent table of a parent end) does not have a single-column primary key: the generated repositories and the in-memory store read the rows a navigation reaches by a single key.
A query of another shape (a count, a projection, raw SQL, and so on) gets one warning and none of its navigations.
The dialog and `set_query` refuse these before saving, so the warnings come from a diagram that changed later or a file edited by hand.
A merge import (a database, C# code, or an Excel definition) keeps the id of a relationship it finds again: the same parent and child tables and the same column pairs.
A navigation picked for a query therefore survives a re-import.

The other end of a loaded navigation is not filled in, on any implementation.
A loaded parent's child collection stays empty, and a loaded child's parent reference stays null.
The EF Core Repository puts back what EF Core links on its own outside the `Include` tree, so it returns the same graph as the other repositories.
Do not rely on whether two rows that share a parent get one parent instance or one each: it depends on the implementation.

A mapper loads a loaded parent into the parent edit model (`orderEditModel.Customer`).
The parent reference property raises a change notification when a different parent edit model is set, so loading the same edit model again updates a bound display to the new parent.
Within one load (one call of `CreateEditModels`, `CreateEditModel` or `ApplyToEditModel`), rows that share a parent share one parent edit model.
A parent table with a single-column primary key is matched by that key, whichever column the relationship references, so two relationships that point at the same parent row give one parent edit model.
A parent table without a single-column primary key is matched by the column the relationship references, so two relationships that point at the same row give one parent edit model each.
Parents of parents (an order line's order, and that order's customer) are loaded the same way.
When the same parent arrives both with and without its own parent loaded, the missing one is filled in from the one that has it.
Pass the same `EditModelLoadContext` to several calls to share parents across them.
When entities linked by their foreign keys put a row below itself (a self-referencing table), the load does not show that row again below itself.
Column values are never changed, so foreign keys that form a ring load as they are, and you can correct them by editing the foreign key.
The parent edit model is for display alongside the row.
Saving the row does not write it: `ApplyToEntity` leaves the entity's parent reference alone, and an edit to the parent is saved only through the parent's own repository.

To show edit models through code that reads entities (a report, or a grid bound to entity types), convert them with the mapper's `CreateDisplayEntity` or `CreateDisplayEntities`.
Each call builds new entities from the confirmed values.
A parent reference is set when the edit model holds a parent edit model and the row's foreign key matches the parent's key; otherwise it is null.
Parents of parents are converted the same way (an order line's order, and that order's customer).
The children a graph save follows are converted as rows of their own, but a parent's own children are not.
Within one conversion, one parent row becomes one entity: the same instance, or, for a row that is not new, the same single-column primary key.
In a self-referencing table the same row can be both a row of the list and the parent another row holds, as two edit models.
The entity then takes its columns and parent references from the row of the list, so an edit to a manager's row shows on every employee under that manager, wherever the manager stands in the list.
Pass the same `DisplayEntityContext` to several calls to share parents across them.
The collection form leaves out rows marked for removal and rows taken out with `Remove`; a removed row passed on its own is converted.
The mapper's `OnDisplayEntityApplied` hook runs once for each entity a conversion builds, and `OnEntityApplied` does not run.
An entity built first as a parent may get its children later in the conversion, after the hook has run.
A display entity is for display only.
Do not pass it to a repository or to `AcceptSaved`; save through `ApplyToEntity` or `CreateEntity`, which never write parent references.

Over remote services, only the response of a query with navigations carries parent references.
It is written with `RemoteJson.WithParentReferences`, and the generated client reads it with the same settings.
Only the parents the query loaded travel: a parent reference that is null is not written, and the receiver reads it as null.
The generic endpoints (`GetAll`, `GetById`, and the rest) and save requests carry no parent references.
A hand-written endpoint returns parents the same way: pass `RemoteJson.WithParentReferences` to `RemoteServerEngine.ExecuteAsync(context, handler, resultOptions)` on the server, and to `InvokeAsync` / `InvokeNullableAsync` (`responseOptions`) in a hand-written client.

A navigation that is not in the diagram can be written by hand in an entity's partial class, with the `[NavigationReference]` attribute.
The runtime reads `PrincipalColumn`, `DependentColumn`, `IsCollection`, `Cascade` and `IsParentReference`.
It does not read the table names, `ConstraintName`, `OnDelete` or `OnUpdate`.
Mark a parent reference with `IsParentReference` and `[JsonIgnore]`, as the generated ones are, and leave `Cascade` off unless the graph save should cascade over the navigation.
The EF Core Repository also needs the relationship configured in the model (`OnModelCreatingPartial`).
Such a navigation is not in the diagram, so a named query cannot load it: load it with `Query().Include(...)`, and return it from a hand-written endpoint with the settings above.
If the relationship is added to the diagram later, the regenerated entity declares the same navigation and the build fails on the duplicate member; delete the hand-written one then.

### Letter case, whitespace, and date parts

How a string match treats letter case is left to the store, because the `LIKE` is emitted unqualified: no `LOWER`, no `COLLATE`.
And the stores disagree.

| Backend | How `Contains` / `StartsWith` / `EndsWith` decide |
|---|---|
| SQL Server | Follows the column's collation. The usual `..._CI_AS` default ignores letter case and the difference between full-width and half-width forms, so the full-width space counts as a space. On a non-Unicode column (`char`, `varchar`), trailing blanks in the column's value are not counted, while blanks in the pattern are |
| SQLite | The built-in `LIKE` folds case for ASCII letters only, so `A` matches `a` but `Á` does not match `á` |
| EF Core | Hands the call to its provider and gets that same store-dependent answer |
| EF Core on PostgreSQL | Case matters under the database's default collation, a deterministic one such as `en_US.utf8` |
| EF Core on MySQL | The default collation `utf8mb4_0900_ai_ci` ignores letter case, accents, and the difference between full-width and half-width forms (the full-width space counts as a space), matches a precomposed letter with its decomposed form, and matches `ß` with `ss`. On a value object column all three calls follow it. On a plain string column `StartsWith` and `EndsWith` are the exception: case matters, and trailing blanks in the pattern are not counted |
| EF Core on Oracle | Case matters under the default binary comparison (`NLS_COMP=BINARY`) |
| In-memory | Compiles the expression and evaluates it in C#, so the comparison is ordinal and case matters, on a plain string column and on a value object alike |

On the QuickER Repository, `Equals(..., StringComparison.OrdinalIgnoreCase)` is translated as `LOWER(col) = LOWER(@p)` and folds by the engine's own rules, ASCII-only on SQLite included.
`Equals(..., StringComparison.Ordinal)` is translated as `==` is, so it compares under the column's collation.
The culture values (`CurrentCulture`, `CurrentCultureIgnoreCase`, `InvariantCulture`, and `InvariantCultureIgnoreCase`) are refused with a `NotSupportedException` that names the value, because the culture's rules decide which strings are equal (an ignorable character such as a soft hyphen, a precomposed letter and its decomposed form), and the database's collation does not follow them.
The EF Core Repository refuses the same values in a `Query()` predicate (a named query, hand-written LINQ, `ExecuteDeleteAsync`) on every provider, with an `InvalidOperationException` that names the value, for `Equals`, `string.Equals`, `Contains`, `StartsWith`, `EndsWith`, `IndexOf`, and `string.Compare`.
A query written on `QuickErDbContext` directly, the `WHERE` of an `ExecuteUpdate`, and an ordering key are not checked, and there the provider decides: MySQL compares under its own rules without an error, and the other providers refuse the call.

This is worth knowing wherever one predicate has to hold across backends.
A hybrid build runs the identical predicate on two engines, so a search that is case-insensitive on the server can be case-sensitive on the local side.
Multi-target generation is one such build; a remote repository against the server with a local one against the copy is another.

On MySQL the collation decides equality as well.
`x.Name == "a"`, `x.Name != "a"`, and an `IN` list treat `a`, `A`, `á`, and the full-width `ａ` as the same value, as a string match does, while C# and the in-memory backend compare them ordinally.
MySQL's default collation compares trailing spaces too, so `a` and `a ` are different values, while `a ` and `a　` ending in a full-width space are the same value.
SQL Server also compares equality under the column's collation, and its default ignores letter case and the difference between full-width and half-width forms, and ignores trailing spaces.
The full-width space counts as a space, so a trailing full-width space is ignored as well, and `a`, `a `, and `a　` are the same value.
PostgreSQL and Oracle compare equality ordinally under their defaults.

In a `Query()` predicate, `string.IsNullOrEmpty` and `string.IsNullOrWhiteSpace` hold for `NULL` too and give the C# answer on both SQL engines.
SQL Server measures emptiness with `DATALENGTH`, because `= ''` ignores trailing blanks and would call a value of blanks empty.
`IsNullOrWhiteSpace` counts every character `char.IsWhiteSpace` accepts, including the tab, the newline, and the non-breaking and full-width spaces.
On SQL Server the test does not depend on the column's collation, because it compares under a binary collation.
A value made only of characters a collation gives no weight to (an emoji, say) is therefore not blank, as in C#.

A fixed-length column (`nchar(n)`, `char(n)`) on SQL Server holds its value padded with blanks and returns it padded.
On an `nchar(n)` column, `EndsWith` therefore compares against the padded value, which is also what C# gives on the value the repository reads back.
On a non-Unicode column (`char(n)`, `varchar(n)`), a string match does not count the trailing blanks of the column's value, so `EndsWith("a")` holds for `a   ` in a `char(4)` column and for `a ` in a `varchar` column, while C# on the value read back says no.
The in-memory backend stores the value unpadded and compares it as it is, so its answer can differ.

On PostgreSQL, a `char(n)` column also returns its value padded, and `=`, `IN`, and a `LIKE` without wildcards ignore the trailing blanks.
`x.Code == "a"` therefore holds for a row that C# reads back as `a` followed by blanks.
On MySQL, a `char(n)` column returns its value with the trailing blanks removed, so a value written as `a ` reads back as `a`.

Oracle stores an empty string as `NULL`.
An empty string written to a column reads back as `null`, and a `NOT NULL` column refuses it.
A comparison with an empty string held in a variable (`var empty = "";`) compares with `NULL`: `x.Name != empty` matches no row, and an `IN` or `NOT IN` list holding `""` behaves as if it held `NULL`.
The same comparison written with a literal in hand-written LINQ is translated otherwise: `x.Name == ""` becomes `IS NULL` and matches the rows holding `NULL`, while `x.Name == empty` with a variable matches no row.
`string.IsNullOrEmpty` gives the C# answer on the value read back.
A string literal in a mini DSL condition is generated as a variable, so a named query compares as a variable does.

Equality and `IN` on a binary (`byte[]`) column compare the bytes.
The in-memory implementation does the same: it compares the contents of the arrays, not the references.
So do `Contains` on an array, `Equals`, and a `Contains` given `null` or the default comparer.
A `Contains` given any other comparer compares with that comparer.
SQL Server treats two values that differ only in trailing `0x00` bytes as equal, because it pads the shorter value with `0x00` before comparing.
A fixed-length column (`binary(n)`) stores a value padded with `0x00` to `n` bytes and returns it padded.
The QuickER Repository on SQL Server compares the lengths as well, so on a variable-length column `0x01` and `0x0100` are different values, as they are to C# on the value read back.
Against a fixed-length column, it first turns the compared value into the value the column would store, then compares the lengths as well.
A shorter value is padded with `0x00` to `n` bytes, and a longer value whose excess is only `0x00` bytes is cut to `n` bytes (`0x01` and `0x0100000000` compared with a `binary(4)` column both match a row holding `0x01000000`).
A value whose excess holds a byte other than `0x00` cannot be stored in the column, so it equals no row.
A variable-length column with a declared length (`varbinary(n)`) also cuts a longer value whose excess is only `0x00` bytes to `n` bytes when it stores it, so the compared value is cut the same way (`0x0100000000` compared with a `varbinary(4)` column matches a row holding `0x01000000`).
A shorter value is compared as it is.

> **Known limitation**: the EF Core Repository on SQL Server keeps the SQL Server comparison and, on a variable-length column, treats values that differ only in trailing `0x00` bytes as equal (`x.Data == value` with `value` holding `0x01` also matches a row holding `0x0100`).
> EF Core writes the comparison itself, and QuickER has no way to change the form of the SQL it emits.
> A comparison with a fixed-length column gives the same answer as the QuickER Repository.

> **Known limitation**: the EF Core Repository on MySQL stores a `binary(n)` value padded with `0x00`, but compares the compared value as written, byte for byte.
> A shorter value written to a `binary(n)` column is therefore not found by the value written, only by the padded value (`0x01` written to a `binary(4)` column matches only a comparison with `0x01000000`).

Oracle stores an empty binary value as `NULL`, as it does an empty string.
A comparison with an empty `byte[]` compares with `NULL`: `x.Data != empty` matches no row, and an `IN` or `NOT IN` list holding an empty array behaves as if it held `NULL`.

A comparison on a `TimeSpan` column compares the lengths of the values, as C# does.
The column types hold a limited range: SQL Server's `time` holds 0 to under 24 hours, PostgreSQL's `time` holds 0 to 24 hours, and MySQL's `time` holds ±838:59:59 (PostgreSQL's `interval` holds negative values and values of a day or more).
The QuickER Repository on SQL Server replaces a comparison between a `time` column and a value outside its range (a negative value or a value of a day or more) with a condition that gives the C# answer.
An equality matches no row, `<>` matches every row including the rows holding `NULL`, and `x.Clock < oneDay` matches every row not holding `NULL`.
An element of an `IN` list outside the range matches no row.
The EF Core Repository on PostgreSQL compares a `time` column with a value outside its range in a query (a named query, `Query()` with hand-written LINQ, the elements of an `IN` list) and gives the C# answer.
It does not write such a value: `InsertAsync`, `UpdateAsync`, `BulkInsertAsync` and a graph save fail with PostgreSQL's `22008: time out of range`, rather than storing the value without its days.

> **Known limitation**: the EF Core Repository on PostgreSQL refuses a value outside the range of a `time` column in the condition of `ExecuteDeleteAsync` without `cascadeDelete`, and in the condition of `ExecuteUpdate` written on `QuickErDbContext` (`22008: time out of range`).
> EF Core reports both commands the same way, so the value keeps the column's type there.
> With `cascadeDelete: true`, `ExecuteDeleteAsync` reads the keys of the matching rows with a query first and gives the C# answer.

> **Known limitation**: the EF Core Repository on SQL Server cannot send a `TimeSpan` outside the range of a `time` column it is compared with, and SqlClient refuses it with an `OverflowException`.
> EF Core sends the value as the column's type (`time`), and SQL Server has no other type that compares with a `time` column as it is.

> **Known limitation**: the EF Core Repository on MySQL compares a `time` column with a value outside ±838:59:59 as if the value were the nearest end of the range (838:59:59).
> It gives an answer different from C# without an exception, so keep the compared values within that range.

> **Known limitation**: SQLite stores a `TimeSpan` as text (`hh:mm:ss.fffffff`, and `d.hh:mm:ss` from a day on).
> Equality and `IN` give the C# answer for any value, but an ordering comparison (`<` and the like) and sorting follow the order of the text, and give the C# answer only between values from 0 to under 24 hours.
> The EF Core Repository refuses an ordering comparison and sorting on a `TimeSpan` column (a limitation of the EF Core SQLite provider).

> **Known limitation**: when another program has stored a time of 24 hours or more without its days in a SQLite `TimeSpan` column, such as `30:10:00`, reading that row throws an exception.
> Store it with the days, as `1.06:10:00`.
> Only when the EF Core Repository reads an entity does the provider read it as 30 days and 10 hours.

A comparison on a `DateTimeOffset` column compares instants, as C# does.
Two values with different offsets that mark the same instant are equal (`2024-01-01 12:00 +09:00` equals `2024-01-01 03:00 +00:00`), and `<` orders by the instant, not by the local time.

> **Known limitation**: SQLite stores a `DateTimeOffset` as text (`yyyy-MM-dd HH:mm:ss.FFFFFFF+hh:mm`) and compares it as text.
> Equality, `IN`, an ordering comparison, and sorting give the C# answer only between values with the same offset.
> Values with different offsets compare by their text, so the same instant with another offset is not equal.
> The EF Core Repository refuses an ordering comparison and sorting on a `DateTimeOffset` column (a limitation of the EF Core SQLite provider).

> **Known limitation**: a value without an offset in a SQLite `DateTimeOffset` column, the form SQL's `CURRENT_TIMESTAMP` and `datetime()` write, is read as UTC (offset 0).
> A condition compares text that carries the offset, so using the value you read as a condition does not find that row.

> **Known limitation**: on the EF Core Repository, a PostgreSQL `timestamp with time zone` (`timestamptz`) column takes only UTC values (offset 0).
> Npgsql refuses to write a `DateTimeOffset` with another offset, or to send one as a compared value, with an `ArgumentException`, so convert the value with `ToUniversalTime()` first.
> A value read back has offset 0.

> **Known limitation**: a PostgreSQL `time with time zone` (`timetz`) column holds a time of day and an offset, without a date.
> PostgreSQL compares two values by their time of day in UTC and then by their offsets, so two values that mark the same instant with different offsets are not equal, unlike in C#.
> Npgsql writes no date and reads a value back with the date 0001-01-02.

> **Known limitation**: hand-written LINQ that compares a `DateTimeOffset` column with a `DateTime` (`Query().Where(x => x.At == dateTime)`) compiles, because C# converts the `DateTime` with the time zone of the machine running the code.
> The mini DSL refuses this comparison, but QuickER does not check hand-written LINQ, so pass a `DateTimeOffset`.

Comparing a `DateTime` column with a `DateTimeOffset` value makes C# convert the column's value with the time zone of the machine, which SQL cannot repeat, so the QuickER Repository refuses it with a `NotSupportedException` that names the conversion.
The same holds for any other conversion on the column side that is not a numeric conversion, such as a conversion operator of your own (`(string)x.Code`).
Compare the column without the conversion and convert the value side instead.

A comparison on a floating-point column compares binary floating-point values, as C# does.
Comparing a `float` column with a `double` value widens the column's value to `double`, as C# does, so a row holding `0.1f` does not equal `0.1`.
Comparing an integer column with a floating-point value converts the column's value to that type, as C# does: a `float` rounds an integer beyond 2^24, and a `double` one beyond 2^53 (`x.Qty == 16777216f` holds for a row holding 16777217).
The SQLite QuickER Repository makes this comparison as a `REAL` (`CAST(col AS REAL)`), as the EF Core Repository does.
The SQL Server QuickER Repository writes a cast of an integer column to `float` as `CAST(col AS real)`, so the column's value is rounded to single precision as C# rounds it.
`-0.0` and `0.0` are equal, and SQLite, MySQL, and Oracle read `-0.0` back as `0.0`.

> **Known limitation**: QuickER does not handle NaN or infinity.
> SQL Server, MySQL, and the SQLite EF Core Repository cannot write them or compare with them, and PostgreSQL and Oracle treat NaN as equal to itself and greater than every other value.

> **Known limitation**: a MySQL `float` column reads a value back rounded to six significant digits (`16777216` comes back as `16777200`) and cannot store the largest and smallest `float` values.
> Equality and `IN` do not match a value that rounds in single precision, such as `0.1`, whether it is a literal or a parameter.
> Compare such a column with a range (`<`, `>`), or use a `double` column.

> **Known limitation**: the MySQL EF Core Repository compares an integer column with a floating-point value without rounding the column (C# rounds an integer beyond 2^24 for a `float` and beyond 2^53 for a `double`).

> **Known limitation**: the EF Core Repository writes a value of an Oracle `FLOAT` column (a `NUMBER` type) through `decimal`, so the value is rounded to 15 significant digits, a subnormal value becomes 0, and a value outside the range of `decimal` cannot be written.
> Use `BINARY_DOUBLE` to keep the binary value.

> **Known limitation**: SQLite has no single-precision type, so hand-written LINQ that compares an integer column with a `float` does not round the column as C# does.
> A named query cannot make this comparison on SQLite, where the type name `float32` becomes a `double` too.
> The SQLite QuickER Repository refuses a cast to `double` of that cast to `float` (`(double)(float)x.Qty`) with a `NotSupportedException`, because SQLite cannot round the column's value to `float` before widening it.
> Compare the column without the cast to `float`, or convert the value side instead.

Date parts (`Year`, `Month`, …) are translated only when the member is read from a `DateTime`, `DateOnly`, or `DateTimeOffset` column, nullable forms included.
A property of the same name on any other type is not a date part, such as one added to a value object through a partial declaration.
It fails with `NotSupportedException` instead of silently becoming `YEAR([col])`.
The date parts of a `DateTimeOffset` column are taken in the offset the value carries, as C# does (`2024-01-01 05:00 +09:00` is year 2024, hour 5).

On SQL Server, the QuickER Repository and the EF Core Repository bind a compared value with the column's type only when the value fits that type.
A value that does not fit is bound with its own type, so the comparison answers as C# does: a fraction or an integer out of range against an integer column (`x.Qty < 1.5`, `x.Tiny < 300`), any `float` or `double` value against an integer column, a `double` that a `real` column cannot hold exactly (`x.Ratio == 0.1` against a `float` property), a decimal with more digits than the column's precision and scale, a number outside the range or beyond the four fractional digits of a `money` or `smallmoney` column (`x.Price == 1.23456m`), a time of day against a `date` column, a value that is not a whole minute or lies outside the range of a `smalldatetime` column, a value a `datetime` column cannot read back (see the next paragraph), and a character outside ASCII against a non-Unicode column (`varchar`, `char`).
The server then converts the column for that comparison, so an index on the column may not be used for it.
A `datetime` column holds steps of 1/300 of a second and reads them back as whole milliseconds ending in 0, 3, or 7 (`.000`, `.003`, `.007`), and C# compares those read-back values.
A value a `datetime` column cannot read back (`.004`, a sub-millisecond value, or a value outside 1753-01-01 to 9999-12-31 23:59:59.997) is sent as `datetime2` after being moved to 1 ms after the last read-back value at or before it.
From compatibility level 130, SQL Server compares a `datetime` column with a `datetime2` value using the exact steps (`.0033333`), so without the move a value such as `.0031`, between a read-back value and its step, would answer differently from C#; the moved value answers as C# does at any compatibility level.
On the EF Core Repository this covers every parameter of a query (a named query, `Query()` with hand-written LINQ, the elements of an IN list, the pattern of `Contains`) and the condition of `ExecuteDeleteAsync` (see [EF Core mode](code-generation-backends.md#ef-core-mode-generateefcorerepositories)).
On PostgreSQL, the EF Core Repository does the same for a `DateTime` with a time of day compared with a `date` column, which it sends as a `timestamp`, and, in a query, for a `TimeSpan` outside the range of a `time` column, which it sends as an `interval`.
A date part (`x.At.Value.Date == day`) has no column type to take, so the QuickER Repository on SQL Server sends a `DateTime` compared with it as `datetime2`, the elements of an IN list included.

> **Known limitation**: on the EF Core Repository, a constant written in hand-written LINQ is not a parameter.
> EF Core writes it into the SQL, and writes a string constant compared with a non-Unicode column as non-Unicode text, so a character outside ASCII turns into `?` and the comparison matches the rows that hold `?` (`Query().Where(x => x.Code == "日本")`).
> Pass such a value in a variable, which EF Core sends as a parameter.
> A string literal in a mini DSL condition is generated as a variable, so a named query answers as C# does.
> In the same way, a `DateTime` constant compared with a `datetime` or `smalldatetime` column on SQL Server is written as a literal of the column's type, so a value the column cannot hold is rounded to the column's precision before the comparison (`x.At == new DateTime(2024, 1, 1, 10, 0, 40)` against a `smalldatetime` column matches 10:01); a value the column holds compares as C# does.
> On SQL Server and PostgreSQL, a `DateTime` constant compared with a `date` column is written as a `date` literal, so its time of day is dropped before the comparison (`x.Day < new DateTime(2024, 1, 1, 12, 0, 0)` misses the rows of January 1).
> EF Core also writes the value of a method call that reads no column (`x.Day < Today()`) as a constant, so these notes apply to such a call as well.
> On PostgreSQL, comparing a list or an array of `DateTime` constants with a `timestamp` column (`new[] { new DateTime(2024, 1, 1) }.Contains(x.At)`) fails with a `NotSupportedException`.
> Put the list in a variable, which EF Core sends as a parameter.
> The mini DSL has no date literal and passes an IN list as a parameter, so a named query is not affected.

> **Known limitation**: on the EF Core Repository on SQL Server, PostgreSQL, and Oracle, comparing an integer column with a decimal column (`Query().Where(x => x.Qty > x.Price)`) can fail with an arithmetic overflow.
> EF Core casts the integer column to the type of the decimal column (`decimal(10,2)`, say), so one row whose integer has more integral digits than that type holds makes the whole query fail.
> The QuickER Repository and the EF Core Repository on MySQL compare the two columns without failing.
> On the EF Core Repository, a narrowing cast written on a column (`Query().Where(x => (short)x.Id == -1)`) does not wrap around as it does in C# (SQL Server, PostgreSQL, and Oracle can fail on a row whose value lies outside the target type, and SQLite and MySQL compare the column as if there were no cast), so compare the column without the cast and widen the value side instead.
> A cast that only changes the sign (`(uint)x.Id`, `(ulong)x.Id`) does not wrap a negative value around as C# does either, so on a column with negative values the answer differs or the query fails, depending on the provider.
> Compare the column without the cast and convert the value side instead.
> Such a cast in a sort key (`OrderBy(x => (uint)x.Id)`, `OrderBy(x => (int)x.Ratio)`) does not order as C# does either: the rows follow the database's own conversion (MySQL orders by the value before the cast), and the EF Core SQLite provider refuses a sort key cast to `ulong`.
> Sort by the column without the cast instead.
> A mini DSL condition compares a column with a value only, so a named query does not meet this.

> **Known limitation**: the EF Core Repository sends a `char` value compared with an `int` column (`Query().Where(x => x.Id > letter)` with `letter` a `char`) as text instead of the number C# compares.
> Compared with a `bigint` column, the value is sent as the number.
> Depending on the provider and the shape of the condition, the query fails (PostgreSQL, SQL Server, Oracle, and a MySQL `ExecuteDeleteAsync`), or the answer differs without an error (SQLite in an `ExecuteDeleteAsync` and in an `ExecuteUpdate` written on `QuickErDbContext`, MySQL in a query).
> Pass the value as a number instead: `(int)letter`, or an `int` variable.
> The QuickER Repository binds the number.

> **Known limitation**: the QuickER Repository refuses a cast written on a column that can change the column's value in a way SQL cannot repeat, with a `NotSupportedException` that names the cast.
> These are a narrowing cast (`Query().Where(x => (short)x.Id == -1)`), `(int)x.Amount` on a decimal column, a cast to `ulong` (`(ulong)x.Id`), and a cast from an unsigned type to the signed type of the same size (`(int)x.Count` on a `uint` property).
> C# wraps the value of each row around or drops its fraction before comparing, and no SQL `CAST` does the same, so compare the column without the cast and convert the value side instead.
> A cast to `ulong` is refused because its wrapped value does not fit a `bigint`.
> The value side may be cast freely (`x.Id == (int)ratio`): the cast is applied as C# applies it before the value is bound.

A cast on a column that only changes the sign of a signed integer of 32 bits or less to an unsigned type that holds it (`(uint)x.Id`, `(ushort)x.Small`, `(byte)x.Tiny`) is translated and answers as C# does.
A negative value is wrapped around by adding 2^n of the target type (`CASE WHEN [Id] < 0 THEN CAST([Id] AS bigint) + 4294967296 ELSE [Id] END`), and a NULL column stays NULL.
On SQL Server, an unsigned value compared with such a column is sent as a `bigint`.
On SQLite, which stores a hand-written `ulong` property marked `[Column]` (or a value object holding a `ulong`) as the `long` of the same bits, the QuickER Repository compares such a column for equality as it is stored.
Reading the entity or its key turns the stored value back into the same `ulong`, while a raw SQL projection or single value read as a `ulong` refuses a value stored as a negative number.
It refuses an ordering comparison (`x.Huge > value`) and a comparison or `Contains` that C# makes in `float` or `double` (`x.Huge > 0.5`) with a `NotSupportedException`.
Sorting by such a column (`OrderBy(x => x.Huge)`) orders the rows by the unsigned value, as C# does.
The EF Core Repository refuses an ordering comparison and sorting on such a column (a limitation of the EF Core SQLite provider).
A `ulong` value beyond the range of `long` compared with a `decimal` column is sent as that `decimal`, which SQLite compares as a `REAL`, so values near 2^64 that differ only in their last digits compare as equal.

> **Known limitation**: PostgreSQL and MySQL keep a date and time to the microsecond, and their drivers drop the part of a compared value finer than that before sending it.
> A `DateTime`, `DateTimeOffset`, or `TimeSpan` with a fraction finer than a microsecond (a tick is 100 nanoseconds) therefore compares as the value cut to the microsecond, so `x.At == value` can hold where C# says no.
> On a row whose column is NULL, `x.At ?? value` inside a `Select` also returns the value cut to the microsecond.
> SQL Server and Oracle keep as many fractional digits as the value has, up to their own limits, and compare as C# does.

> **Known limitation**: on the EF Core Repository on PostgreSQL, a value compared with a `money` column is sent as `money`, which keeps two fractional digits.
> A compared value with more fractional digits is rounded first, so `x.Price == 1.234m` matches a row that holds `1.23`, where C# says no.
> On a row whose column is NULL, `x.Price ?? value` inside a `Select` also returns the value rounded to two fractional digits.
> PostgreSQL has no comparison between `money` and `numeric`, so the value cannot be sent with its own type.
> A value with two fractional digits or fewer compares as C# does.
> A value outside the range of `money` (±92,233,720,368,547,758.07) makes Npgsql throw `OverflowException` when it binds the value, so the query fails instead of returning different rows.
> PostgreSQL refuses a condition that compares a `money` column with a negative number written as a literal (`x.Price < -1m` in hand-written LINQ, or `price < -1` in a mini DSL condition) with `operator does not exist: - money`.
> Npgsql writes such a constant as `-1::money`, and PostgreSQL has no minus sign for `money`.
> Pass a negative value as a parameter instead (a variable in hand-written LINQ, or a parameter of the named query).

`Contains` on a list expands to one bind variable per element and is not chunked.
A very large list therefore runs into the dialect's bind-variable or IN-list limit and fails at runtime (SQL Server's 2100 parameters, SQLite's historical 999).
For a large set of keys, stage them in a temporary table and join, or use raw SQL.

## Graph fetch (IncludeGraph)

```csharp
var fetched = await orders.Query()
    .Where(o => o.CustomerId == 1)
    .IncludeGraph()                 // Includes the same cascade the graph save follows
    .ToListAsync();

var one = await orders.Query().IncludeGraph().GetByIdAsync(1000);   // one row, whole graph, by key
```

This is the fetch-side counterpart of the graph save (`SaveAsync`).
`IncludeGraph()` is sugar that expands the same child-direction cascade navigations the save follows, all the way down, into an `Include` tree.
The result is the same as spelling out `Include(...).ThenInclude(...)` by hand.
It is always generated as a per-entity extension method and composes freely with `Where` / `OrderBy` / paging / `FirstOrDefaultAsync`.

Add a child table to the diagram and regenerate, and `IncludeGraph()` follows automatically.
A hand-written `Include` chain does not, and the "aggregate" it fetches silently becomes incomplete.
Preventing that is the main point of this method.

The query-side `GetByIdAsync` is a terminal sugar with the primary-key predicate baked in, equivalent to `Where(x => x.OrderId == id).FirstOrDefaultAsync()` and null when there is no match.
Its key takes the same type as the contract method of the same name, and without `Include` / `IncludeGraph` it returns the same result as `repo.GetByIdAsync(id)`.
It can also be called from the middle of a manual `Include(...)` chain.

The fetched graph comes back with `RowState = Unchanged`, so the fetch, edit, save round trip works as is.

- **A navigation pointing back to a table already on the path from the root is not followed.**
  Self references (`Category.Children` and the like) and mutual references cannot be mapped onto a finite `Include` tree, so those edges are skipped and called out in an Info diagnostic at generation time.
  A skipped navigation comes back empty; fetch recursive structures with manual `Include` to whatever depth you need.
  Additional `Include` calls can be stacked after `IncludeGraph()` (`Query().IncludeGraph().Include(x => x.Customer).GetByIdAsync(id)`).
  Adding parent references or skipped navigations is the typical use, and re-including a child-direction navigation the closure already covers is safe: it merges into the node the closure already has, which is useful for hanging a `ThenInclude` branch below it.
  A `ThenInclude` branch that follows the inverse of the navigation above it (a parent reference below a child collection, for example) works only on the QuickER Repository and the in-memory repository: the EF Core Repository rejects it with the same `InvalidOperationException` ("results in a cycle").
  The save side walks the instance graph, which is finite, and therefore saves to any depth.
  This asymmetry between fetch and save is by design.
- The method is generated for entities without any cascade child too, where it is a no-op that returns the query unchanged.
- On a deep or wide diagram the fetch is correspondingly large.
  SQL Server fetches the whole graph as one nested JSON query (SQLite splits it into one query per level), so when only some children are needed, narrow the fetch with manual `Include`.
- It cannot be combined with `WithUnboundedBinary()` (the same exclusion as `Include`).
  The remote face (`I{Entity}RemoteRepository`) has no `Query()`; to fetch the graph remotely, give a named query the IncludeGraph mark ([Navigations loaded with a named query](#navigations-loaded-with-a-named-query)).

> **Note**: the cascade is an application-side notion, independent of the database's referential actions.
> Every child-direction navigation belongs to the cascade closure, whether the foreign key says `ON DELETE CASCADE`, `NO ACTION`, or nothing at all.
> The aggregate this fetches and the aggregate `SaveAsync` cascades over are the same one, and the database's action is not consulted for either.
>
> `MarkRemoved()` on a root fetched with `IncludeGraph()` followed by `SaveAsync` therefore deletes every descendant with explicit DELETE statements, even where the foreign keys are `NO ACTION` and the delete would otherwise have been refused.
> On a diagram where a master table is the parent of transaction tables, deleting one master row that way reaches all the data below it.
> Fetch only what should be saved together (narrow with manual `Include`), or delete through `DeleteAsync(id)`, which is a single-row delete and lets the database's own referential action have the last word.
>
> A relationship excluded from graph save is not part of the closure (see [Children the graph save does not follow](code-generation-saving.md#children-the-graph-save-does-not-follow)), so this fetch and the save stop at it.

## Raw SQL escape hatch

When a query cannot be expressed with an expression tree, you can always drop down to raw SQL.
Parameters are an anonymous object.

```csharp
// Strict full-column mapping (restore into the Entity)
var rows = await customers.QueryBySqlAsync(
    "SELECT * FROM customers WHERE balance >= @min", new { min = 1000m });

// Projection / single value (also available on the entity-independent ISqlExecutor)
var names = await executor.QueryProjectionBySqlAsync<string>("SELECT name FROM customers", null);
var total = await orders.ExecuteScalarSqlAsync<decimal>(
    "SELECT SUM(quantity * unit_price) FROM order_lines WHERE order_id = @id", new { id = 1000 });

// Mutations (return the affected row count)
var affected = await customers.ExecuteSqlAsync("UPDATE customers SET balance = 0", null);
```

A parameter whose value is a collection (anything enumerable except `string` and `byte[]`) is expanded for `IN`.
Write it inside parentheses as `IN (@ids)`.
Each element is bound as `@ids0, @ids1, ...`, and the `@ids` in the SQL is rewritten to match.
When one of those names is already taken, by another parameter, by a variable written in the SQL (such as `DECLARE @ids0`) or by another collection's expansion, the elements are named `@ids_0, @ids_1, ...` instead, with as many underscores as it takes.
Names are compared ignoring case.

```csharp
var rows = await customers.QueryBySqlAsync(
    "SELECT * FROM customers WHERE customer_id IN (@ids)", new { ids = new[] { 1, 2, 3 } });
```

Two things to know about the expansion:

- **An empty collection expands to `(NULL)`.**
  For `IN` that is right, because nothing matches.
  For `NOT IN (@ids)` it is a trap: `x NOT IN (NULL)` is UNKNOWN for every row, so no row matches, which is the opposite of what an empty exclusion list should mean.
  Branch to a different statement when the collection can be empty.
- **The rewrite is textual.**
  It replaces `@name` anywhere in the command text, including inside a string literal or a comment, so do not write the parameter's own name in those places.
  It replaces whole parameter names only, in one pass, so the text it writes is not rewritten again.
  Names that merely start the same (`@idsSuffix`, `@ids0`, or a name that goes on with a letter of any script) and system variables that merely end the same (`@@ids`) are left alone.

**Values are bound by their own type.**
Raw SQL has no column context, so each value (and each element of a collection) is bound with the type of the value.
On SQL Server, a `DateTime` is bound as `datetime2`, and an `sbyte` or an unsigned integer as `bigint` (as `decimal` beyond the range of `bigint`), because SqlClient would round a `DateTime` to 1/300 of a second and refuses the unsigned types.
A `datetime2` parameter compared with a `datetime` column is compared at the precision of `datetime2`, so a value read back from a `datetime` column, such as `23:59:59.997`, may not equal the stored value.
To compare at the column's precision, convert the parameter in the SQL, as in `at = CAST(@at AS datetime)`.
A `null` is bound by the declared type of its property, so on SQL Server declare a `null` for a binary column as `byte[]`; one declared as `object` is sent as text and refused.
On SQLite, a `ulong` beyond the range of `long` is refused with `NotSupportedException`, because SQLite would bind it as a negative number.
For a column that stores a `ulong` as the `long` of the same bits, pass `unchecked((long)value)`; for any other column, pass the value as a string or a `decimal` and `CAST` it in the SQL.

**On Oracle, write the parameters as `:name`.**
The raw SQL of the EF Core repositories on Oracle uses Oracle's own marker, and `@name` is left as it is (it is a database link there).
A parameter is bound by its name, ignoring case, so the order of the properties does not matter and the same name can appear more than once.
A property whose name does not appear in the SQL is not sent, and a name in the SQL that has no property fails with an Oracle error.
A collection expands the same way inside `IN (:ids)`, but string literals, quoted identifiers and comments are left alone.
A quoted marker (`:"name"`) is not supported.

**When a result has two columns with the same name, the first one is used.**
This happens with `SELECT a.*, b.*`, for example, and holds for entities and projections alike.
A column spelled exactly as the mapped name wins over one that differs only in letter case; give the columns different names with `AS` to choose one yourself.

**The SQLite executor can run several statements as one transaction.**
It also implements `ISqlBatchExecutor`, whose `ExecuteSqlBatchAsync(statements)` runs fixed statements in order on one connection inside one transaction.
Either every statement takes effect or none does, and the connection never goes back to the pool with the transaction still open.
Use it instead of passing `BEGIN` and `COMMIT` to `ExecuteSqlAsync`: when a statement fails that way, the transaction and its lock stay on the pooled connection, and other connections' writes fail with "database is locked".
The statements take no parameters, so never build one by concatenating values into it.
