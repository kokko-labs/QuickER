# Using the generated code

*English | [日本語](code-generation.ja.md)*

This document describes the structure of the C# code QuickER generates and how to use it.
It assumes you write .NET and know your way around C# and either ADO.NET or EF Core.
For how to run generation, see the [CLI reference](cli.md); for a working example, see [samples/ec-order](../samples/ec-order).

## Contents

The first group (basics) is meant to be read in order.
It covers what you need to use the generated code.
Read only the sections you need from the other groups.
Value objects and the options that add capabilities or change the shape of the output are all off by default, so you can skip the sections for the options you do not turn on.

**Basics (read in order)**

1. [What gets generated](#what-gets-generated)
2. [Edit model save workflow](#edit-model-save-workflow)
3. [QuickER Repository](#quicker-repository)
4. [Queries (expression tree → SQL)](#queries-expression-tree--sql)
5. [Graph fetch (`IncludeGraph`)](#graph-fetch-includegraph)
6. [Graph save (save parent and children in one call)](#graph-save-save-parent-and-children-in-one-call)
7. [Save hooks (`ISaveHook`)](#save-hooks-isavehook)
8. [Raw SQL escape hatch](#raw-sql-escape-hatch)
9. [Uniqueness pre-check (`CheckUniquenessAsync`)](#uniqueness-pre-check-checkuniquenessasync)
10. [Reference pre-check (`CheckReferencesAsync`)](#reference-pre-check-checkreferencesasync)
11. [EF Core mode (`GenerateEfCoreRepositories`)](#ef-core-mode-generateefcorerepositories)
12. [In-memory repositories for tests (`GenerateInMemoryRepositories`)](#in-memory-repositories-for-tests-generateinmemoryrepositories)

**Handling each kind of column**

- [Comparing columns whose values the database produces](#comparing-columns-whose-values-the-database-produces)
- [rowversion columns and optimistic concurrency](#rowversion-columns-and-optimistic-concurrency)
- [Computed / generated columns](#computed--generated-columns)
- [Columns the database numbers](#columns-the-database-numbers)

**Types and extension**

- [Value objects (`GenerateValueObjects`)](#value-objects-generatevalueobjects)
- [partial extension points](#partial-extension-points)
- [Extending the generated base classes](#extending-the-generated-base-classes)

**Options that add capabilities**

- [Excluding unbounded binary columns (`ExcludeUnboundedBinaryColumns`)](#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns)
- [Multi-target repositories (sqlserver + sqlite)](#multi-target-repositories-sqlserver--sqlite)
- [Bidirectional sync support (`--generate-sync-support`)](#bidirectional-sync-support---generate-sync-support)
- [Remote-capable interfaces (`--generate-remote-contracts`)](#remote-capable-interfaces---generate-remote-contracts)
- [Remote services (`--generate-remote-services`)](#remote-services---generate-remote-services)
- [Switching the backend in a desktop app](#switching-the-backend-in-a-desktop-app)

**Options that change the shape of the output**

- [Runtime package reference mode (`--use-runtime-packages`)](#runtime-package-reference-mode---use-runtime-packages)
- [Layered folder output (`--layered-output`)](#layered-folder-output---layered-output)
- [The generated-code subfolder (`--code-subdir`)](#the-generated-code-subfolder---code-subdir)
- [API reference (`.g.md`)](#api-reference-gmd)

**Regeneration and coexistence**

- [The generated file header](#the-generated-file-header)
- [Coexisting with an existing codebase](#coexisting-with-an-existing-codebase)
- [License note](#license-note)

## What gets generated

| Category | Contents |
|---|---|
| Entity | A POCO that corresponds to a table. UI-framework independent (no dependency on CommunityToolkit or the like). Carries `RowState` (Unchanged / Added / Updated / Removed), state-transition methods such as `MarkAdded()`, and navigation properties (parent reference / child collection). |
| EditModel | A model for screen editing, plus conversion to and from the Entity. Every column keeps two representations: the committed value and the on-screen input string (`BindingXxx`). |
| Mapper | A converter for Entity ⇄ EditModel. Loading is lossless (see below). |
| Value objects (optional) | A per-column value-object type such as `CustomerIdValue`. Emitted only when `GenerateValueObjects` is enabled (see [Value objects](#value-objects-generatevalueobjects)). |
| Repository shared contracts | `IRepository<TEntity, TKey>` and a per-entity interface such as `ICustomerRepository`. Both the QuickER Repository and the EF Core Repository implement the same contracts. |
| QuickER Repository implementation | Lightweight per-dialect implementations (SQL Server / SQLite) plus DI-registration extensions. |
| EF Core Repository | `QuickErDbContext` (including the Fluent configuration) plus the EF Core Repository plus DI-registration extensions. |
| Runtime | The fixed code the above relies on (inlined into the output by default; a package-reference mode is also available). |

```mermaid
flowchart LR
  ui["Screen"] <-->|BindingXxx| em["EditModel"]
  em <--> mp["Mapper"] <--> en["Entity"]
  en -->|fetch and save| ct["Repository shared contracts"]
  q["QuickER Repository implementation"] -->|implements| ct
  ef["EF Core Repository"] -->|implements| ct
  vo["Value objects (optional)"] -.->|column types| en
  rt["Runtime"] -.->|fixed code| q
  rt -.->|fixed code| ef
```

> **Prerequisite**: Repository generation targets a single primary key with application-assigned keys (tables with a composite key or DB auto-numbering can only use the Entity / EditModel).

> **Target framework**: The generated code is developed and verified on .NET 10.
> It also builds on .NET 8 as things stand, but that is not guaranteed.
> The runtime NuGet packages target `net10.0` only, so package-reference mode requires .NET 10.

### Mapper loading is lossless

The mapper copies committed values straight from the entity, and the `BindingXxx` strings are derived from them purely for display.
It never rebuilds a committed value by parsing an input string.
Only the fields the user actually edits take on the precision of their input string, so simply loading a row never drops what the display format cannot express, such as the sub-second part of a `DateTime` or its `DateTimeKind`.

Binary columns are copied defensively, so editing the loaded model never writes into the entity it was loaded from.
A `date` column (as opposed to `datetime`) is displayed with the culture's short date pattern, without a "0:00:00" tail.

### Generated type names

A table's types are named after the table in the singular with a suffix: `order_items` gives `OrderItemEntity`, `OrderItemEditModel`, `OrderItemMapper`, `IOrderItemColumns` and repository types such as `IOrderItemRepository`.
The suffix is added only when the name does not already end with it.
Value object types are named after the column (`customer_id` gives `CustomerIdValue`), and columns spelled the same way in different tables share one type.

When type names clash, generation reports it as follows.

| Clash | Example | Generation |
|---|---|---|
| Two tables or columns would give the same type name | `customer` and `customers` (both give `CustomerEntity`), `order_edit_model` (gives `OrderEditModel`, the edit model of `order`), `i_order` (gives `IOrderRepository`, the repository contract of `order`) | Stops with an error that names the tables and columns |
| A table or column would give the name of a type the generated code already uses | Table `raw_sql` (`RawSqlMapper`), table `sync_binaries` (`ISyncBinaryColumns`), column `sql_parameter` (`SqlParameterValue`) | Stops |
| The names of the remote endpoints (the entity class name without `Entity`) differ only in case | `order_item` and `orderitem` (`OrderItem` and `Orderitem`) | Stops, whether or not remote services are generated |
| Other generated type names differ only in case | Columns `user_id` and `userid` of two tables (`UserIdValue` and `UseridValue`) | Reports a warning; the generated code works as it is, and spelling the names the same way removes the warning |

The check covers every name the generator can emit, whatever the options and the output layout, so turning on an option never breaks a diagram that generated before.
In return, a diagram is refused even where the clash would not have come up in your configuration.

Type names are compared with case, as C# compares them.
The endpoint names are the exception because routing ignores case.

### Entity member names

An entity's properties are named after its columns in Pascal case: `user_id` gives `UserId`.
Generation stops with an error that names the table and columns when two columns of one table give the same property name, as `user-id`, `user_id` and `USER_ID` all do.

It also stops when two member names of one entity differ only in case.
The members compared are the column properties, the navigation properties and `RowState`, which every entity inherits.
The other inherited members (`IsAdded`, `IsUpdated`, `IsRemoved`, `HasChanges` and `DisplayName`) are computed and not written to JSON, so a column such as `isadded` does not collide with them.
For example, columns `user_id` and `userid` of one table give `UserId` and `Userid`, a column `rowstate` gives `Rowstate` next to `RowState`, and a column `orderlines` gives `Orderlines` next to the navigation `OrderLines` to a child table `order_lines`.
Such code compiles, but the JSON that reads and writes entities (remote services and SQL Server `Include` loading) matches property names ignoring case, so it fails at run time.
The check applies whatever the options, so turning on remote services never breaks a diagram that generated before.
Edit models are not read or written as JSON, so their members are compared with case.

### Navigation property names

A navigation property is named after the table at the other end.
A logical relationship gets its navigations like a real one (see [Logical constraints](#logical-constraints)).
The parent side gets the plural of the child table (`Orders`), or the singular for a one-to-one relationship, and the child side gets the singular of the parent table (`Customer`).

When two or more relationships join the same parent table and child table, every relationship between them is named after its foreign-key column instead.
Table names alone would give the class two members with the same name.
The role name is the foreign-key column in PascalCase without its trailing `Id`, so `ship_customer_id` becomes `ShipCustomer`.
A column that does not end in `Id`, or is `id` itself, gets the parent table's singular appended, so `shipper` becomes `ShipperCustomer`.
The child side is the role name (`order.ShipCustomer`).
The parent side is `{child plural}By{role}` (`customer.OrdersByShipCustomer`), or `{child singular}By{role}` for a one-to-one relationship.
A table that references itself twice follows the same rule and gets only the parent-side navigations, such as `NodesByParent` and `NodesByOrigin`.
Adding a second relationship between two tables therefore renames the navigations of the first one.

Relationships in both directions between two tables keep their table-based names unless those names would clash in one class.
For example, a one-to-one relationship from `customers` to `profiles` and another from `profiles` to `customers` would both give `customers` a member `Profile`.
Only then are all the relationships between the two tables named after their foreign-key columns, in both directions (`customer.Profile` and `customer.ProfileByCustomer`).
Two one-to-many relationships in opposite directions do not clash and keep their names (`customer.Profiles` and `customer.Profile`).

Two foreign keys that join the same child column to the same parent column are the same foreign key defined twice, and role names cannot tell them apart.
Generation stops with an error that names both constraints; delete one of them.

The XML documentation comment of a navigation property shows the description of the table at the other end, or `The {table} table` when that table has none, followed by the kind of navigation in parentheses.
When a table has two or more navigations to the same table, the parentheses also name the foreign-key column, as in `The users table (reference to the parent side, linked by the entry_user_id column)`.

### Logical constraints

A relationship or unique constraint marked logical in the diagram (see [Logical constraints](database.md#logical-constraints)) is generated like a real one: it gets the same navigations, `Include` and graph save.
The difference is that the database does not hold it.

- The attributes carry the flag: `[NavigationReference(..., IsLogical = true)]` on both navigations of a logical relationship, and `[UniqueConstraint(..., IsLogical = true)]` on a logical unique constraint.
  C# reverse reads the flag back (see [Import and export](import-export.md#c-code-cs)).
- Only the application checks a logical unique constraint.
  `CheckUniquenessAsync`, the duplicate check inside an edit model's collection and `ValidateUniquenessAsync` count it, while the database accepts a duplicate.
  The in-memory store accepts a duplicate too, as the database would.
- `CheckReferencesAsync` counts a logical foreign key, since its child rows still use the row's values (see [Reference pre-check](#reference-pre-check-checkreferencesasync)).
- A synchronization run does not explain a refused write by a logical constraint (see [Conflicts](#conflicts)).

> **Known limitation**: the generated `QuickErDbContext` configures a logical relationship (`HasOne` / `HasMany` with `HasForeignKey`) and a logical unique constraint (`HasIndex(...).IsUnique()`) as it does a real one, because navigations, `Include` and the ordering of a save need them.
> EF Core cannot keep a relationship without its foreign key, so `EnsureCreated` and migrations, which QuickER does not use, would create both constraints in the database.
> When a foreign key refers to a column that only a logical unique constraint makes unique, EF Core treats the column as an alternate key: tracking two rows with the same value fails, while the QuickER and in-memory repositories accept them.
> Generation names such a foreign key in a warning.

### Database types and C# types

Some DB types map to a C# type that the type name alone does not suggest.

<!-- dialect-table: csharp-types -->

| DBMS | DB type | C# type | Edit model and value object |
|---|---|---|---|
| SQL Server | `real`, `float(1)` to `float(24)` | `float` | As usual |
| SQL Server | `float`, `float(25)`, `float(53)` | `double` | As usual |
| PostgreSQL | `integer[]` and other arrays | `int[]` (an array of the element type) | Left out |
| PostgreSQL | `interval` | `TimeSpan` | As usual |
| PostgreSQL | `cidr` | `System.Net.IPNetwork` | As usual |
| PostgreSQL | `inet` | `System.Net.IPAddress` | Left out |
| PostgreSQL | `time with time zone`, `timetz` | `DateTimeOffset` | As usual |
| MySQL | `tinyint` | `sbyte` | As usual |
| MySQL | `tinyint unsigned` / `smallint unsigned` / `mediumint unsigned` / `int unsigned` / `bigint unsigned` | `byte` / `ushort` / `uint` / `uint` / `ulong` | As usual |
| MySQL | `tinyint(1)`, `bit(1)`, `boolean` | `bool` | As usual |
| MySQL | `bit(8)` and any other width above 1 | `ulong` | As usual |
| MySQL | `year` | `int` | As usual |
| MySQL | `timestamp` | `DateTime` | As usual |
| MySQL | `char(36)` | `Guid` | As usual |
| Oracle | `NUMBER(1)` / `NUMBER(3)` / `NUMBER(5)` / `NUMBER(10)` / `NUMBER(19)` | `bool` / `byte` / `short` / `int` / `long` | As usual |
| Oracle | `INTEGER`, `SMALLINT`, `NUMBER(*,0)` | `decimal` | As usual |
| Oracle | `TIMESTAMP WITH LOCAL TIME ZONE` | `DateTime` | As usual |
| SQLite | `REAL`, `FLOAT`, `DOUBLE` | `double` | As usual |
| Any | `geometry`, `hierarchyid`, `sql_variant` | `string` | As usual |

The last row is a fallback: a DB type the type catalog cannot parse becomes `string` so that generation keeps going.
The generated code does not show that it happened, so generation names those columns in an information diagnostic, each written as table.column followed by its original type text in parentheses.
Change the column's type in the diagram if `string` is not what you meant.

MySQL's unsigned integers map to unsigned C# types because those are the CLR types the driver and the EF Core provider return, so values beyond the signed range can be read.
The boolean convention (`tinyint(1)` as `bool`) applies to signed columns only.

MySQL's `timestamp` maps to `DateTime`, the type both MySQL drivers return.
MySQL keeps no offset with the value, which is the time in the session's time zone.
`char(36)` maps to `Guid`: it is how QuickER writes a `Guid` column for MySQL, and both drivers return such a column as `Guid` by default.
**A `char(36)` column that holds values other than UUIDs cannot be read.**
MySqlConnector refuses those values, and MySql.Data returns them as strings, which a `Guid` property cannot take.
Give such a column another type in the diagram, such as `varchar(36)`.
A `Guid` is written as 36 lowercase characters, so an uppercase UUID in the column comes back lowercase once the row is saved.

PostgreSQL array columns are **left out of edit models and value objects**.
An edit model is one text input per column and has no notation for an array, and a value object would compare arrays by reference, so two arrays with the same contents would not be equal.
**The length of an array's elements is not carried into the generated code either**: the 20 in `varchar(20)[]` is the length of an element, while `[MaxLength]` on an array means the number of elements, so no such (wrong) check is declared.
Generation names the affected columns.
**A UNIQUE constraint that contains an array column is left out of the edit model's duplicate check** as well: the check reads each member as an edit-model property, and an array column is not there to read.
The repository checks it before saving, and the constraint itself exists in the database.
Generation names those constraints too.
Entity properties, EF Core, the in-memory repository and remote transfer handle them as usual.

SQLite's REAL affinity (`REAL`, `FLOAT`, `DOUBLE` and the other type names SQLite treats that way) holds an 8-byte double, so a single-precision `float` would drop the low digits of the value on every read and write.

A SQLite `decimal` column maps to `decimal` with its precision and scale, but SQLite holds the values in NUMERIC affinity.
A value with more than about 15 significant digits is stored rounded, and a value near the end of the `decimal` range cannot be read back once stored (see [SQLite decimal columns](database.md#sqlite-decimal-columns)).

PostgreSQL's `interval`, `cidr` and `inet` map to the types the driver (Npgsql) returns.
It cannot read them as strings.
**Reading an `inet` value as `IPAddress` drops its netmask** (the `/24` in `192.168.0.1/24`), as Npgsql does by default.
**`inet` columns are left out of edit models and value objects** (an edit model is one text input per column and has no way to build an `IPAddress` from the input).
As with array columns, generation names those columns, and a UNIQUE constraint that contains one is left out of the edit model's duplicate check.

PostgreSQL's `date`, `timestamp`, `time with time zone`, `json`, `jsonb` and `xml` columns, and arrays of them, get their column type declared in EF Core mode, so EF Core can write them (see [EF Core mode](#ef-core-mode-generateefcorerepositories)).

**A primary key column is generated as NOT NULL whatever its nullable mark in the diagram**, as the generated DDL already declares it.
Its property gets a non-nullable type like any other primary key, and generation names the columns it read this way in an information diagnostic.
Clear the nullable mark in the diagram to make the diagram and the generated code agree.

### DB-definition metadata attributes

By default, an Entity is decorated with DataAnnotations and DB-definition metadata attributes (`[DbTableMeta]` / `[DbColumnMeta]`) that record a dialect-neutral type token (`string(50)` / `decimal(10,2)`, and so on) and a description.
The generated code therefore doubles as a self-describing document of the DB definition.

For some columns the token does not reproduce the DB type spelling: `numeric` collapses onto `decimal`, and `datetime` onto `datetime2`.
For those columns, `[DbColumnMeta]` also records the original text as `NativeType`, and an information diagnostic names them at generation time.
That record is what lets C# reverse engineering restore the column type exactly as the diagram spelled it.

Whether the attributes are applied is controlled by `IncludeDataAnnotations` (default ON).
It cannot be turned off in a configuration that generates the QuickER Repository, EF Core Repository, or in-memory Repository contracts, which is a diagnostic error.
The runtime reads `[Table]` and `[Key]` through reflection.
`[Column]` sits outside that option and is always applied: it is the persistence mapping itself, and the generated runtime treats a property without it as not being a column.

## Edit model save workflow

An edit model is what the screen binds to; the entity is what gets saved.
The mapper moves values between them, and the round trip is always the same four steps:

```mermaid
sequenceDiagram
  participant App as Application
  participant UI as Screen
  participant EM as EditModel
  participant Map as Mapper
  participant Repo as Repository
  App->>Repo: 1. GetByIdAsync
  Repo-->>App: Entity
  App->>Map: CreateEditModel(entity)
  Map-->>App: EditModel
  UI->>EM: 2. Write BindingXxx (converted to committed values)
  App->>EM: 3. Validate()
  App->>Map: 4. ApplyToEntity(editModel, entity, includeRemoved: true)
  App->>Repo: SaveAsync(entity)
  App->>Map: AcceptSaved(editModel, entity)
```

```csharp
var mapper = new CustomerMapper();

// 1. Fetch, and turn the entity into an edit model (loading is lossless)
var entity = await customers.GetByIdAsync(1);
var editModel = mapper.CreateEditModel(entity!);

// 2. The screen writes the BindingXxx strings; each one commits to the typed value
editModel.BindingName = "Alice";
editModel.Orders[0].BindingAmount = "1200";

// 3. Validate the whole graph (required inputs, conversion failures, duplicates among siblings)
if (!editModel.Validate())
{
    foreach (var error in editModel.CollectErrors())
    {
        Console.WriteLine($"{error.Path}.{error.Property}: {error.Message}");
    }

    return;
}

// 4. Write the committed values back and save (pass includeRemoved: true when saving)
mapper.ApplyToEntity(editModel, entity!, includeRemoved: true);
await customers.SaveAsync(entity!);

// The save succeeded, so take its result back into the edit model
mapper.AcceptSaved(editModel, entity!);
```

For a brand-new row, build the entity instead of applying to one.
Use `mapper.CreateEntity(editModel, includeRemoved: true)`, or `CreateEntities(collection, includeRemoved: true)` for a whole collection.
After the save, pass the same edit model and entity, or the same collection and entities, to `AcceptSaved`:

```csharp
var newEntity = mapper.CreateEntity(newModel, includeRemoved: true);
await customers.SaveAsync(newEntity);
mapper.AcceptSaved(newModel, newEntity);

var entities = mapper.CreateEntities(editModels, includeRemoved: true);
await customers.SaveAsync(entities);
mapper.AcceptSaved(editModels, entities);
```

**`AcceptSaved` takes the outcome of the save back into the edit model.**
It looks at each entity the mapper built, and at its state after the save:

- A row the save wrote has its column values read back from the entity and becomes Unchanged.
  That brings back the new row version, values the database produced that the backend wrote back to the entity, and values a Before hook set, such as a key.
  The next save then updates the right row with the right version.
  Child collections are not rebuilt, so the screen's selection stays.
- An excluded unbounded binary column depends on the repositories you generate.
  Without the EF Core repositories, it is read back as not fetched, and the entity's column is set back to not fetched too, so the next save of either one leaves the stored blob alone.
  With the EF Core repositories, which read and write every column, the edit model keeps the blob it holds, and the next EF Core save writes it.
  When the QuickER repositories are generated alongside them, a QuickER save of an edit model that holds a blob is refused by the update guard; fetch the row again before that save, or write the column with raw SQL.
- A row a Save hook skipped keeps its state and its values, so the next save tries it again.
- A child deletion a hook skipped stays pending: a `Remove()` row stays in the deletion tracking, and a `MarkRemoved()` row stays in the collection.
- A deleted row is cleaned up as described in [Removing rows](#removing-rows-remove-versus-markremoved).
  A deleted root stays `Removed`, and so does a deleted single cascade child.
- The entity of a root does not show whether a hook skipped its deletion.
  Pass `deletionSkipped: true` to `AcceptSaved(editModel, entity, deletionSkipped)` when it did, and a predicate to `AcceptSaved(editModels, entities, deletionSkipped)` for the elements of a root collection whose deletion it skipped.
  Without the argument, every deletion counts as done.

**Changes made while the save runs stay pending.**
An edit, a `MarkRemoved()` or a `Remove()` made after the graph was built and before `AcceptSaved` is not part of that save.
Accepting the save keeps it, and the next save writes it.
An edited value survives the read-back and its row becomes Updated, unless `ShouldMarkUpdated` leaves every edited column out, as it does for an edit outside a save.
An input typed afterwards survives too when it converts to the current value, and so does one that cannot be converted, which keeps its conversion error.
An input that could not be converted when the graph was built stays too, with its conversion error.
The save wrote the value it had, and an input without a converted value has nothing to lose to.
An input that converts to a different value loses to the value: the value stays, and the input shows it again.
This happens when a Save hook wrote another value into the column, or when a later edit changed the value without changing the input.
A row marked afterwards stays `Removed`, and a row removed afterwards stays in the deletion tracking.
A value counts as edited when it differs from the value at the build, compared the way the property setter compares.
A single cascade child that was swapped out after the build is accepted too, since the save wrote it.
A deletion undone after the build is the exception, since the save still deleted the row.
A row added back to its collection, or one whose `MarkRemoved()` a `CancelEdit` undid, becomes `Added` with the rows below it, and the next save inserts them again.
This holds for a root, a root collection, a child collection and a single cascade child alike, unless a hook skipped the deletion.

> **Known limitation**: a single cascade child whose deletion a hook skipped is accepted as deleted, since its parent's entity does not show the skip.
> When that deletion was undone after the build, the child becomes `Added`, and the next save tries to insert a row that is still stored and fails on the primary key.
> The deletion tracking below that child is released as well, so a row set aside under it by `Remove()` becomes `Added` and fails the same way.

The edit model's own `AcceptChanges()` accepts the edit model without looking at the save.
It marks every row Unchanged, rows a hook skipped included, and reads nothing back.
A root whose deletion was saved becomes Unchanged too, although its row is gone, since a root has no collection to leave.
Use `AcceptSaved` after a save.

**Loading, accepting or removing an edit model ends a row edit in progress.**
An edit model is an `IEditableObject`: a `DataGrid` row edit copies the values at `BeginEdit`, and `CancelEdit` puts the copy back.
`IsEditing` tells whether a row edit is in progress, and raises `PropertyChanged` when it changes.
A load (`ApplyToEditModel`), `AcceptSaved` for a row the save wrote, and `AcceptChanges()` end the row edit without restoring anything, since the copy no longer describes the row.
`AcceptSaved` for a row whose saved deletion was undone ends the row edits of that row and the rows below it the same way, since the save deleted them.
Taking a row out of its collection ends its row edit too: `Remove`, replacing it through the indexer, and `Clear`.
A `DataGrid` or a `CollectionView` cancels the edit of a row after removing it, and the cancel would otherwise undo the removal.
A `CancelEdit` that arrives afterwards does nothing.

**Loading into an edit model rebuilds its child collections.**
`mapper.ApplyToEditModel(entity, editModel)` replaces the previous collection instances with new ones.
That call is the load `CreateEditModel` performs, and it is also how a screen refreshes a model it already holds.
View state tied to the old instance goes with them, the selected item for one.
Event subscriptions on the old collection (CollectionChanged and the like) go with them too, so re-subscribe on the new instance.
The removals the collection was tracking for the next save go with them as well.
Reload only when discarding pending child edits is what you mean.

**Pass `includeRemoved: true` whenever the result is going to be saved.**
`includeRemoved` has no default: it is a required argument, so every call site states whether it is building a graph to save (`true`) or to display (`false`).
`false` is for display purposes, such as a report or a preview.
It leaves out the rows that are being tracked for deletion, so the resulting entity graph carries no deletions and the save silently keeps the rows the user removed.
`AcceptSaved` accepts the outcome of saving the last graph built with `includeRemoved: true`.
A build for display does not change which graph that is, but a second build for saving replaces the first.
Passing an entity other than the one last built for saving makes `AcceptSaved` throw `InvalidOperationException` and accept nothing.
Build the graph to save once, save it, then accept it.

### Removing rows: `Remove()` versus `MarkRemoved()`

Deleting a child row takes one of two forms, which differ only in where the row lives afterwards:

| Call | Where the row goes | Typical use |
|---|---|---|
| `collection.Remove(item)` | Out of the collection, into its deletion tracking (`RemovedItems`); the row is marked `Removed` | The row disappears from the screen |
| `item.MarkRemoved()` | Stays in the collection, marked `Removed` | The row stays on screen, struck through or greyed out, until the save |
| `collection.Clear()` | Everything leaves the collection and nothing is tracked for deletion; rows an earlier `Remove()` had set aside are restored to the state they held before removal and released | Rebuilding the list on screen (after a reload) |

Either way the row is deleted on save, as long as you passed `includeRemoved: true`, and either way only its key takes part in the delete.
Adding the very same instance back cancels the deletion tracking and restores the state the row had before it was removed.
A collection holds an instance once.
Adding an instance it already holds, or assigning one to another position, throws an `InvalidOperationException` and changes nothing, while assigning an element to its own position is allowed.
`AddRange`, `InsertRange` and the constructor check the whole list first, and refuse it without inserting anything when one of its instances is already held or listed twice.
An edit made while the row was out counts as it would on screen, here and in `Clear()`: a row that comes back `Unchanged` comes back `Updated` instead, so the next save writes the edit.

`Clear()` is the exception: it is a wipe of the display, not a delete, so it also **drops the deletions that were pending**.
Rows set aside by an earlier `Remove()` no longer reach the save.
Releasing the tracking list without restoring them would be worse: they would stay marked `Removed` with nothing left to undo it, and adding such an instance back would put a silent deletion target into the collection.
To delete every row, remove or mark each one rather than clearing.

A row that is about to be deleted contributes nothing but its key.
**Rows marked for deletion are therefore left out of `Validate()`, `CollectErrors()`, and the uniqueness checks**, both among the siblings and against the database, subtree and all.
An unfinished, unconvertible, or duplicate value on a row the user has deleted cannot block the save.
The mapper follows the same rule and skips a removed row's absent non-key values instead of requiring them.
The errors themselves stay registered on the row, so a per-row display (`HasErrors` / `GetErrors`, that is `INotifyDataErrorInfo`) keeps showing them, and putting the row back brings them straight back into the validation.

The cleanup after a confirmed save (`mapper.AcceptSaved` or `AcceptChanges()`) is automatic.

- Rows set aside by `Remove()` leave the tracking list and become Added again, subtree and all.
  Their stored rows are gone together with their cascade descendants, so adding the same instance back means inserting the whole graph as new rows.
  Descendants marked with `MarkRemoved()` stay out of that graph: they are dropped like a new row removed before it was saved.
  The rows below such a descendant become Added the same way, so marking it with `MarkAdded()` afterwards inserts it together with them.
- Rows left in the collection by `MarkRemoved()` leave the collection.
  A deleted row must not come back as an ordinary one.
  The departed row stays `Removed`, and adding it back does not make it a deletion target: it is left out of the save like a new row removed before it was saved.
  `MarkAdded()` inserts it together with the rows below it, except descendants marked with `MarkRemoved()`, since its deletion took their stored rows too.
- Under a row whose deletion was saved, the deletion tracking below it is released the same way, since the deletion took those rows with it.
  Rows set aside by `Remove()` under a deleted root, a deleted element or a deleted single child leave the tracking list and become Added, subtree and all, unless a hook skipped that deletion.

A single cascade child is the one exception, because it has no collection to leave.
A `MarkRemoved()` single child stays on the navigation property, still `Removed`.
Assign null to it once the save is confirmed.
Left in place, the next save attempts the same delete again.
A no-row delete is silently accepted by the QuickER repositories but throws in an EF Core graph save, a known asymmetry, so nulling it out is the safe move.

**A new row removed before it was ever saved is simply dropped.**
It has no stored row to delete, so the mapper leaves it out of the entity graph, and its key does not need to be filled in.
Accepting the save takes it out of its collection.
A new row removed after it was built for a save, and before that save is accepted, is tracked for deletion until the acceptance, since the save may insert it.
If the save inserted it, it stays tracked and the next save deletes it; otherwise accepting drops it.
Under a row whose deletion was part of the save, nothing was inserted, so accepting drops it, even when a hook skipped that deletion.
If that save throws instead, the row stays in `RemovedItems` and keeps `HasChanges` true.
The next build for saving leaves it out, and accepting that save drops it.
A single cascade child of this kind stays on its navigation, still `Removed`, as above.

### View-only items

A screen sometimes needs an input that has no column in the table, such as a confirmation field.
Add it to the edit model's column table through the partial hook `CollectViewOnlyColumns`, and it is checked like a column.

```csharp
public sealed partial class CustomerEditModel
{
    private string? _confirmation;
    private string _bindingConfirmation = string.Empty;

    public string? Confirmation
    {
        get => _confirmation;
        internal set => SetProperty(ref _confirmation, value);
    }

    public string BindingConfirmation
    {
        get => _bindingConfirmation;
        set => SetTextInput(ref _bindingConfirmation, value);
    }

    static partial void CollectViewOnlyColumns(List<EditModelColumn<CustomerEditModel>> columns)
    {
        columns.Add(
            new(
                nameof(Confirmation),
                nameof(BindingConfirmation),
                IsRequired: true,
                IsRequiredWhenAdded: false,
                DisplayName: static () => "Confirmation",
                GetValue: static model => model.Confirmation,
                SetValue: static (model, value) => model.Confirmation = (string?)value,
                ToInput: static model => model.Confirmation ?? string.Empty,
                SetInput: static (model, input) => model.BindingConfirmation = input,
                GetInput: static model => model.BindingConfirmation
            )
        );
    }
}
```

The hook receives an empty list, so it can only add items after the columns; it cannot remove or reorder a column.
The base marks every item the hook adds with `EditModelColumn.IsViewOnly`, so an item needs no mark of its own.
A property name or a binding property name that is already in the table is refused with `InvalidOperationException`.
The check runs while the edit model's type is initialized, so the exception surfaces wrapped in `TypeInitializationException` on the first use of the type.

A view-only item takes part in what concerns the screen:

- the required check of `Validate()`
- `RevertInput()`, which writes the confirmed value back to the input and clears its input errors
- the row edit (`BeginEdit` / `CancelEdit`)
- the duplicate-value errors, which land on its binding property like those of a column

It takes no part in what concerns the stored row.
Editing it does not mark the row `Updated`, the reference check does not build its entity from it, and the read-back after a save does not touch it.
The mapper never writes it either: a load and a save read-back keep its value, its input string and its errors.
Loading another row into the same edit model therefore leaves a view-only item as it was.
Call `RevertInput()` to put its input back to the confirmed value, and set the property in your own code to clear the value itself.

### One-line binding setters

The setter of a binding string can be one line, for a view-only item or a handwritten edit model.
Each helper accepts the input, converts it, writes the confirmed value, and clears or registers the conversion error.
The value, the error slots and the messages are those of a generated setter of the same conversion.

| Helper | Converts the input to |
|---|---|
| `SetTextInput(ref field, value)` | A string (empty becomes null) |
| `SetParsedInput<TValue>(ref field, value)` | A value parsed with the type's own `TryParse` and the current culture |
| `SetBinaryInput(ref field, value)` | Bytes decoded from Base64 |
| `SetValueObjectInput<TVo>(ref field, value)` | A string-valued value object |
| `SetParsedValueObjectInput<TVo, TValue>(ref field, value)` | A value object over a parsable type |
| `SetBinaryValueObjectInput<TVo>(ref field, value)` | A binary value object |

The value-object helpers are generated when value objects are, and always in package-reference mode.
The binding property name defaults to the calling member, so call the helper from the setter itself.
A name that is not a binding property name in the column table throws `InvalidOperationException` before the input is stored, because there is no confirmed value to write.
Add the item to the table first, a view-only item through `CollectViewOnlyColumns`.

An input that cannot be parsed keeps the confirmed value and registers the `EditModelMessages.ParseFailed` message.
Its type name is the C# keyword for a built-in type (`int`), the type name for a type of the System namespace (`DateTime`), `byte[]` for Base64, and the full name otherwise.
A value the value object rejects registers its joined validation errors.

### Rules shared by the entity and the edit model: `I{Name}Columns`

When edit models are generated, each table gets a read-only interface named after its entity: `CustomerEntity` gives `ICustomerColumns`.
Both the entity and its edit model implement it, so a rule written once against the columns serves the screen and the stored row alike.

```csharp
// Next to the generated entity, in the same namespace
public partial interface ICustomerColumns
{
    string Label => $"{CustomerId}:{Name}";
}

static string Describe(ICustomerColumns row) => $"{row.Label} ({row.IsActive})";

// The same rule for the stored row and for the screen
Describe(entity);
Describe(mapper.CreateEditModel(entity));
```

A member has the edit model's confirmed-value type, which is nullable even for a NOT NULL column, since a new row has no value yet.
The entity implements a member explicitly when its own property has a different type, which happens for a NOT NULL value-type column.
That member is not public and carries no `[Column]`, so EF Core, the JSON of remote services, and C# reverse engineering do not see it.

The interface lists the columns the edit model has.
It has no navigations and no view-only items, and it leaves out the array and `inet` columns the edit model leaves out.
It is declared `public partial`, so a partial of your own can add members with a default implementation, which are reached through the interface.
It lives with the entity, in the domain layer under `--layered-output`.

A column whose property name equals the interface name stops generation, since a member cannot have the name of its enclosing type.
A table whose interface name is already a type of the generated code stops generation too: `sync_binary` and `sync_binaries` give `ISyncBinaryColumns`, which the sync support declares.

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
  The EF Core repositories get the same wait from an interceptor (see [EF Core mode](#ef-core-mode-generateefcorerepositories)).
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
`FireTriggers` is always on too, so the table's insert triggers run as they run for `InsertAsync` (see [Tables with triggers](#tables-with-triggers)).
`KeepNulls` is always on as well, so a `null` is stored as NULL even in a column with a DEFAULT, as `InsertAsync` stores it.
The copy times out after the connection string's `Command Timeout` (30 seconds unless it says otherwise).

The server fits each value of a row-at-a-time `InsertAsync` to its column, while `SqlBulkCopy` fits the values on the client, so the QuickER Repository fits them the server's way before the copy.
Fractional seconds beyond the scale of a `datetime2(n)`, `time(n)`, or `datetimeoffset(n)` column are rounded, a half rounding up and the date carrying over.
A value that would round past the end of the type's range stops at the last value at that scale (`DateTime.MaxValue` is stored as 9999-12-31 23:59:59.99 in a `datetime2(2)` column).
A string longer than its column whose excess is only spaces (U+0020), and a binary value whose excess is only `0x00` bytes, are cut to the column's length, as the server does on an `InsertAsync`.
A non-Unicode column converts a character to its code page before the server looks at the trailing spaces, so a value whose excess the code page turns into spaces (an ideographic space, for one) is stored by `InsertAsync` and refused by `BulkInsertAsync` alone.
A value outside the column's range, such as a string with other characters in its excess or a `decimal` too large for its precision, is refused on every path.
The type and message of the exception differ by path (`SqlBulkCopy` checks lengths on the client and throws an `InvalidOperationException`, for one), so do not branch on the exception type.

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
Declare the parameter with the column's type (the `datetimeoffset` type token, or a `datetime` one for a `DateTime` column), or type it by the column.

A parameter typed by a column takes the generated type of that column: its value object when value objects are on, its C# type otherwise.
The column can belong to any table in the diagram, not only the query's own table, so a query on `orders` can type `customerId` by `customers.customer_id`.
In the query definition dialog, the column list of a parameter shows the query's own columns first and then the columns of the other tables as `table.column` in table name order, and changing the query's table keeps the column a parameter takes its type from.
A projection field and an ordering name a column of the query's own table only.
A condition that compares a column with a parameter of a different value object (`memo = @regionCode`, with `regionCode` typed by `regions.region_code`) is a type mismatch, so QuickER warns and skips that query.
A parameter whose column is no longer in the diagram skips the query with a warning that names the query and the parameter.
Removing that column or its table does not change the query: the GUI status bar and the `remove_column` and `remove_entity` tools name the queries that take a parameter type from it, as `table.query`.

The result type name of a projection becomes a class in the generated namespace, so it must not collide with another type there.
QuickER refuses a name that is a generated class or interface (`OrderEntity`, `IOrderRepository`, a value object such as `AmountValue`), a runtime type, or a library type the generated code uses by its simple name (`Task`, `Expression`, and the like).
The error names the query and the type.
The GUI's query definition dialog and `set_query` run the same check before saving.

> **Known limitation**: a parameter named like a value object class (`CustomerIdValue`, say) hides the class inside the generated condition, and the generated code does not compile.
> The class names depend on the diagram and the generation options, so the parameter name check does not cover them.
> Name parameters in camelCase.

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
"Drop if null or empty" on a parameter that is not a string can be saved.
The C# type of a parameter comes from the type mapping of the dialect being generated, so it is not known when the query is saved.
Generation skips only that query with a warning that names it.
When the diagram changes later, or the file is edited by hand, an optional parameter in a raw SQL or manual query and "Drop if null or empty" on a list are generation errors, and an optional parameter used under `NOT` or in such an `OR` group skips only that query with a warning.

With remote services, the request body can leave out the property of an optional parameter.
The server reads a missing property as `null`, and the description ([OpenAPI description](#openapi-description---generate-openapi)) does not make the property required.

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

### Navigations loaded with a named query

A named query can name navigations to load together with its rows: "Include (load together)" in the query definition dialog, or `includes` of the MCP `set_query`.
Each one is a relationship of the query's table and one of its ends.
The parent end loads the parent reference of each row (`order.Customer`).
The child end loads the child collection (`order.OrderLines`), or the single child of a one-to-one relationship.
A self-referencing relationship has only the child end.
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
That covers a relationship no longer in the diagram, an end without a navigation (many-to-many, a composite key, unresolved columns, or the parent end of a self-reference), an end that cannot be reached because the query's table is not at the other end of the relationship, and the same navigation given twice.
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
Pass the same `EditModelLoadContext` to several calls to share parents across them.
The parent edit model is for display alongside the row.
Saving the row does not write it: `ApplyToEntity` leaves the entity's parent reference alone, and an edit to the parent is saved only through the parent's own repository.

To show edit models through code that reads entities (a report, or a grid bound to entity types), convert them with the mapper's `CreateDisplayEntity` or `CreateDisplayEntities`.
Each call builds new entities from the confirmed values.
A parent reference is set when the edit model holds a parent edit model and the row's foreign key matches the parent's key; otherwise it is null.
Parents of parents are converted the same way (an order line's order, and that order's customer).
The children a graph save follows are converted as rows of their own, but a parent's own children are not.
A self-referencing relationship generates no parent reference, so a tree is built in the child direction only.
Within one conversion, one parent row becomes one entity: the same instance, or, for a row that is not new, the same single-column primary key.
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

A comparison on a `DateTimeOffset` column compares instants, as C# does.
Two values with different offsets that mark the same instant are equal (`2024-01-01 12:00 +09:00` equals `2024-01-01 03:00 +00:00`), and `<` orders by the instant, not by the local time.

> **Known limitation**: SQLite stores a `DateTimeOffset` as text (`yyyy-MM-dd HH:mm:ss.FFFFFFF+hh:mm`) and compares it as text.
> Equality, `IN`, an ordering comparison, and sorting give the C# answer only between values with the same offset.
> Values with different offsets compare by their text, so the same instant with another offset is not equal.
> The EF Core Repository refuses an ordering comparison and sorting on a `DateTimeOffset` column (a limitation of the EF Core SQLite provider).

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
> A named query cannot make this comparison on SQLite, where the `float32` type token is a `double` too.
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
On the EF Core Repository this covers every parameter of a query (a named query, `Query()` with hand-written LINQ, the elements of an IN list, the pattern of `Contains`) and the condition of `ExecuteDeleteAsync` (see [EF Core mode](#ef-core-mode-generateefcorerepositories)).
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
It refuses an ordering comparison (`x.Huge > value`) and a comparison or `Contains` that C# makes in `float` or `double` (`x.Huge > 0.5`) with a `NotSupportedException`.
Sorting by such a column (`OrderBy(x => x.Huge)`) orders the rows by the unsigned value, as C# does.
A `ulong` value beyond the range of `long` compared with a `decimal` column is sent as that `decimal`, which SQLite compares as a `REAL`, so values near 2^64 that differ only in their last digits compare as equal.

> **Known limitation**: PostgreSQL and MySQL keep a date and time to the microsecond, and their drivers drop the part of a compared value finer than that before sending it.
> A `DateTime`, `DateTimeOffset`, or `TimeSpan` with a fraction finer than a microsecond (a tick is 100 nanoseconds) therefore compares as the value cut to the microsecond, so `x.At == value` can hold where C# says no.
> SQL Server and Oracle keep as many fractional digits as the value has, up to their own limits, and compare as C# does.

> **Known limitation**: on the EF Core Repository on PostgreSQL, a value compared with a `money` column is sent as `money`, which keeps two fractional digits.
> A compared value with more fractional digits is rounded first, so `x.Price == 1.234m` matches a row that holds `1.23`, where C# says no.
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
> A relationship excluded from graph save is not part of the closure (see [Children the graph save does not follow](#children-the-graph-save-does-not-follow)), so this fetch and the save stop at it.

## Graph save (save parent and children in one call)

```csharp
var order = new OrderEntity { OrderId = 1000, CustomerId = 1 };
order.OrderLines.Add(new OrderLineEntity { OrderLineId = 5000, OrderId = 1000, ProductId = 100, Quantity = 2 });

order.MarkAdded(includeChildren: true);         // Marks the whole aggregate: the same cascade the save follows

var result = await orders.SaveAsync(order);     // Runs INSERT / UPDATE / DELETE per RowState in one transaction
```

`SaveAsync` returns a `SaveResult`: `Count` is the number of rows the save wrote, and `Skipped` lists the operations a save hook skipped (see [Before and skip semantics](#before-and-skip-semantics)).
A deletion that found no row is not counted.
The optional second argument is a `SaveOptions`, whose properties decide how the save cascades and how it handles a missing row, a concurrent modification and a skipped operation: `CascadeSave` and `CascadeDelete` (both `true` by default), `InsertWhenUpdateMissing`, `Mode` and `RequireAllOperations`.
Passing `null` uses `SaveOptions.Default`, and an instance is immutable once built, so one instance can serve every save.

```csharp
var keepChildren = new SaveOptions { CascadeDelete = false };
await orders.SaveAsync(order, keepChildren);
```

`MarkAdded(includeChildren: true)` walks the cascade navigations a graph save follows, all the way down.
A freshly built aggregate is therefore marked in one call instead of one call per node; build the graph first, then mark it.

Only `MarkAdded` offers the cascading form.
Marking a whole graph for update would rewrite every row including the untouched ones, and marking a whole graph for removal is what the graph save's `SaveOptions.CascadeDelete` already does from the root alone.

**A child the save deleted leaves its parent's collection.**
After a successful save, a child marked `Removed` is taken out of the collection of a parent the save kept, and stays `Removed` itself, so a reference you held to it can still tell it was deleted.
Left in the collection, it would be deleted again by the next save of the same graph.
A kept parent that holds a deleted child in a collection that cannot remove items, such as an array or a `ReadOnlyCollection<T>`, is refused with an `InvalidOperationException` before anything is written; hold such children in a `List<T>`.
A child a save hook skipped was not deleted, so it stays in the collection.
A single cascade child has no collection to leave, so it stays on its navigation, still `Removed`; assign null to it once the save is confirmed.
The descendants of a deleted root are left as they are, since the whole subtree went with it.
Every backend behaves the same way, and so does an edit model when the mapper's `AcceptSaved` accepts the save (see [Removing rows](#removing-rows-remove-versus-markremoved)).

**The navigations and the foreign keys must agree.**
Before it writes anything or runs a save hook, a graph save checks the rows it saves: the roots, their cascade children, and every row below a deleted row when `CascadeDelete` is on.
A child held in a parent's collection or single cascade child, and a child whose parent reference points at a row of the save, must carry that parent's key in its foreign key.
A disagreement is refused with an `InvalidOperationException` that names the row, the navigation and both values, whatever the row's state, an unchanged row included, and nothing is written.
A deleted child is not checked.
A new child (`Added`) whose foreign key is unset (null, zero, an empty string, or a value object holding one of them) takes its parent's key instead.
The key is filled just before the child's Before hook, after the parent's, so a key a parent's hook assigns reaches the child.
A child held by two parents with its foreign key unset is refused, since the save cannot tell which one it belongs to.

**A row changed through two instances is refused.**
A graph can hold the same row twice, for example when two Includes each load it.
When two of those instances carry changes that would write the row twice, the save is refused with an `InvalidOperationException`.
Deleting one instance and adding another with the same key is a replacement and goes on.
When only one instance carries changes, the save writes that one, and EF Core leaves the unchanged instances untracked.

**One instance with changes reached through two paths is refused.**
The same instance can sit in two collections of the save, or be passed twice in the list of a save of many roots.
When that instance carries changes of its own (new, updated or deleted), the save is refused with an `InvalidOperationException` that names the row, since it would write the row once per path.
In EF Core mode this is the shape a graph takes when two navigations that hold the same row are both included: EF Core resolves the row to one instance in both collections.
Take the row out of one of the collections before you save it.
An instance without changes reached twice goes on, unless a row below it carries changes: each path walks below the instance again and would write that row once per path, so the save is refused the same way.
When both paths delete the instance (it sits, for example, in a collection of a deleted parent twice), the save is refused as well, since it would write the deletion twice.

Every backend runs these checks; a remote client runs them before it sends the graph.

**A save that deletes rows writes in three stages.**
A graph save that deletes no row walks each root in graph order: a new or updated row is written before its children.
A save that deletes rows runs in three stages:

1. the new and updated rows, walking each root in graph order;
2. the deletions, in the order the walk reached them, each deleting its subtree children first;
3. the rows held back, with the rows below them, in the order the walk reached them.

```mermaid
flowchart TD
  q{"Does the save delete rows?"}
  q -- "No" --> g["Walk each root in graph order, writing a new or updated row before its children"]
  q -- "Yes" --> s1["1. The new and updated rows, walking each root in graph order"]
  s1 --> s2["2. The deletions, in the order the walk reached them (each subtree children first)"]
  s2 --> s3["3. The rows held back, with the rows below them, in the order the walk reached them"]
```

A new row (`Added`) below a deleted row was never stored, so the deletion sends nothing for it: a delete by its key could remove another row that holds the same key.
Its save hooks run as they do for the other deleted rows.

A row is held back when it takes a value that a row the same save deletes still holds: a new row that takes the primary key or a unique value of a deleted row, or an updated row that takes a unique value (other than the primary key) of one.
A row can therefore move away from a parent the same save deletes, and take a deleted row's value, wherever the rows sit in the collection or in the list of roots.
Text is compared without regard to case, and a value with a null part takes nothing.
Under SQLite's default collation, which tells the cases apart, two values that differ only in case do not collide in the database, yet the save still orders the two rows, and fires their save hooks, as if one took the other's value.
An unset foreign key of a new row counts as its parent's key here, since the save fills it in before writing the row.
A parent key that the parent's own Before hook assigns is not known yet when the save plans the order, so that part still counts as unset.
SQL Server is the exception: its unique constraint allows a single NULL, so a new row that takes the NULL of a row the same save deletes is not held back and can be refused there.
For a key, removing a row and adding a new row with the same key in one save replaces the row, whichever comes first.
Where no row with that key exists, the deletion does nothing and the new row stays; an EF Core graph save reports that deletion as a conflict instead, the no-row delete asymmetry described in [Removing rows](#removing-rows-remove-versus-markremoved).
An EF Core graph save counts the replacement as one row, where the other backends count the deletion and the insert.
Within a stage, rows keep graph order, so a row that refers to a new row is written after it.
Every backend fires the save hooks in this order, and the QuickER and in-memory repositories also write the rows in it.
EF Core orders the statements of its single `SaveChanges` itself; how it follows the same rules is described in [EF Core mode](#ef-core-mode-generateefcorerepositories).
Swapping unique values between two rows in one save is refused by the database at the first update; the in-memory repository accepts it.
When a row of the save takes a unique value, an alternate key (a unique column a foreign key references) included, that an updated row of the same save gives up, every backend writes the row that gives the value up first, whichever of the two is passed first.
The row that takes it may be a new row, a row `InsertWhenUpdateMissing` inserts in place of one another writer deleted, or an updated row.
This also holds along a chain of such rows, and when the row that takes the value is above the row that gives it up in the graph.
A new row is written before the rows below it, so it cannot take a value a row below it gives up; the QuickER repositories refuse that save, and the EF Core repositories refuse it as a circular dependency (`InvalidOperationException`).
To know which values a row gives up, every backend reads the stored row of every updated row whose type has two or more rows written in the save.
The save hooks follow the same order on every backend, so the row that gives a value up fires its hooks before the row that takes it.
A row written before the deletions is not moved behind them, so it cannot take a value from a row the save holds back until after the deletions; the QuickER repositories refuse that save.
The order is the other way round for a row that refers to such a value.
When a save changes an alternate key and, in the same save, points the rows that refer to its old value at another row, the backends differ.
The QuickER repositories write in graph order, so the save succeeds when the rows that change their foreign key are passed before the row that changes its alternate key, and is refused by the foreign key otherwise.
The EF Core repositories write the changed alternate key before every other statement, so the foreign key refuses the save whatever the order.
To change such a value on every backend, point the referring rows elsewhere in one save and change the value in the next.
When a save is refused on every backend, for example because two rows swap their values, and it also holds a row another writer deleted, the backends may report different failures.
The QuickER repositories report the first failure in graph order, which can be a `SaveConflictException` for the deleted row.
The EF Core repositories write the changed alternate keys first, so they report the database's refusal.
Either way the save writes nothing, and it cannot succeed until the cause of the refusal is fixed.

One shape cannot be saved in a single call: deleting a row, adding a new row that takes its unique value, and pointing the rows that referred to the deleted row at the new one, such as moving the children of a parent under its replacement.
With a `NO ACTION` foreign key, writing the new row first is refused by the unique constraint, and deleting the old row first is refused by the foreign key of the rows that still point to it.
Split it into three saves around a temporary value: add the new row with a temporary value and point the rows at it, then delete the old row, then give the new row its value.
The in-memory repository accepts the single save, as it does not check foreign keys (see [In-memory repositories for tests](#in-memory-repositories-for-tests-generateinmemoryrepositories)).

### Children the graph save does not follow

A relationship can be excluded from graph save with "Exclude from graph save (load with Include only)" in its properties panel (see [ER diagram editing](er-editor.md#relationships)).
The child navigation is still generated and `Include` still loads it, but its attribute carries `cascade: false`, so nothing that walks the cascade follows it.

- `SaveAsync` does not write the rows below it: a child marked `Added`, `Updated` or `Removed` there is neither inserted, updated nor deleted, nor counted in the result.
  The child keeps its `RowState`, since the save did not write it: `AcceptChanges`, the mapper's `AcceptSaved` and the removal of deleted children leave it as it is.
  Save such children through their own repository.
- `IncludeGraph()` does not load them, and `MarkAdded(includeChildren: true)` does not mark them.
- Neither `SaveOptions.CascadeDelete` in a graph save nor `cascadeDelete` in `ExecuteDeleteAsync` deletes them.
  When the parent row is deleted or its key changes, the database's own referential action decides what happens to them: `NO ACTION` refuses the delete and the save rolls back, `CASCADE` deletes them, and `SET NULL` / `SET DEFAULT` clear their foreign key.
  A foreign key with `ON DELETE CASCADE` therefore still deletes them in the database.
  A logical foreign key has no action in the database, so the child rows stay and keep the old value.
- Before deleting such a parent, call `CheckReferencesAsync`: it counts this foreign key and logical foreign keys too (see [Reference pre-check](#reference-pre-check-checkreferencesasync)).

The flag works only on a relationship that generates navigations.
A many-to-many relationship generates none, so the flag has no effect there, and generation reports nothing.

Edit models do not get the excluded navigation, for two reasons.
An edit model mirrors one save unit of a screen, so a child the save never writes must not look editable there.
A read-only copy would add generated code that still looks like an editable edit model, and the mapper's change tracking and `AcceptSaved` would have to treat it as a third kind of navigation.
Read such children through the entity's navigation after an `Include`.

For the same reason, the parent of an excluded relationship never becomes the child edit model's `ParentModel`.
The typed `ParentModel` of a concrete edit model counts only the parents that own the row in graph save.
A line that belongs to one invoice and also references a tax code through an excluded relationship gets a typed `ParentModel` of the invoice's edit model type.
An edit model whose only parent relationship is excluded gets no typed `ParentModel`.

## Save hooks (ISaveHook)

A mechanism that inserts processing before and after each operation of a graph save (`SaveAsync`).
The main use cases are a single-row skip based on a state check in the before-step, and registering file data within the same transaction in the after-step, which makes the save and the blob write atomic.
Hooks are always generated; if none are registered they are a complete no-op.

Implement `ISaveHook<TEntity>` and register it in DI.
Both methods have a default implementation, so you can write only the one you need.

```csharp
public sealed class DocumentSaveHook : ISaveHook<DocumentEntity>
{
    // Just before the operation. SaveHookDecision.Skip skips this one row (the default proceeds)
    public Task<SaveHookDecision> BeforeSaveAsync(
        DocumentEntity entity, SaveOperation operation, CancellationToken ct = default)
    {
        // Example: only approved documents may be deleted (other deletes are skipped)
        if (operation == SaveOperation.Delete && !entity.IsApproved)
            return Task.FromResult(SaveHookDecision.Skip("The document is not approved."));

        return Task.FromResult(SaveHookDecision.Proceed);
    }

    // Just after the operation, before commit. The context joins the same transaction
    public async Task AfterSaveAsync(
        DocumentEntity entity, SaveOperation operation, ISaveHookContext context,
        CancellationToken ct = default)
    {
        if (operation == SaveOperation.Insert)
        {
            // Stream into the excluded (blob) column, in the same transaction as the save
            await context.WriteBinaryColumnFromFileAsync(
                nameof(DocumentEntity.Payload), entity.DocumentId, "/tmp/upload.bin", ct);
            // Leave an audit row through raw SQL, also in the same transaction
            await context.ExecuteSqlAsync(
                "INSERT INTO audit (note) VALUES (@note)", new { note = $"created {entity.DocumentId}" }, ct);
        }
    }
}
```

```csharp
// DI registration (Singleton or Scoped; use Scoped when the hook consumes scoped services)
services.AddSingleton<ISaveHook<DocumentEntity>, DocumentSaveHook>();

// The entity types can also be derived from the instance itself: this registers the hook for
// every ISaveHook<TEntity> it implements, so one hook can cover several tables without a line each
services.AddSaveHook(new AuditSaveHook());
```

Without a DI container, build a `SaveHookRegistry` and hand it to the repository constructor.
Hooks fire in the order they were added, exactly as with the DI-backed registry.

```csharp
var hooks = new SaveHookRegistry()
    .Add<DocumentEntity>(new DocumentSaveHook())
    .Add<OrderEntity>(new OrderSaveHook());

var documents = new DocumentRepository(connectionFactory, hooks);
```

Building the registry is not thread-safe, so add every hook before handing it to a repository.
Resolution afterwards is read-only.

You can register multiple hooks for the same entity type.
Before runs in registration order and short-circuits the moment one returns `SaveHookDecision.Skip`: the remaining Before hooks are not called, and that row is skipped.
After also runs in registration order.
An exception thrown by Before or After propagates as-is and rolls back the entire save.
A target with a real transaction rolls the transaction back, and in-memory never published the writes in the first place (see below).

**Only `SaveAsync` is targeted**, in both the single and the multiple form.
Direct calls to the low-level APIs `InsertAsync` / `UpdateAsync` / `DeleteAsync`, and `BulkInsertAsync`, bypass the hooks and do not fire them.

### Before and skip semantics

`SaveHookDecision.Skip` skips only that entity's single operation; other rows proceed.
The save reports each skipped operation in `SaveResult.Skipped`, in the order the hooks were called, as a `SkippedOperation`: the entity, its key, the operation, the reason passed to `Skip` (unchanged, or `null` when none was given), and the type name of the hook that declined.
A remote repository does not carry the hook's type name, so `HookTypeName` is `null` there.
There is no conversion from `bool`, so a hook written for an earlier version stops compiling instead of skipping every row.
A skipped row does not get an After call, and its `RowState` is left unchanged.
A value Before wrote to the entity stays on it when the row is skipped, and when it is deleted, on every backend and over the remote services alike.
The mapper's `AcceptSaved` therefore keeps the edit model of a skipped insert or update as it was, and the next save tries it again (see [Edit model save workflow](#edit-model-save-workflow)).
A skipped deletion of a child in a collection also stays pending, because the child stays in its parent's collection.
A skipped deletion of a root or of a single cascade child cannot be told apart from a deletion that ran: both leave the entity `Removed`.
`AcceptSaved` treats it as deleted and leaves the edit model `Removed`, unless you pass `deletionSkipped` for a root or a root collection.

Because a skip is isolated, consistency is the hook author's responsibility.
In particular, deletes run children-first, so **skipping only the root of a subtree delete leaves the children deleted and the root behind**.
Every backend runs the delete hooks of a deleted entity's descendants children first, and runs them for an `Added` descendant too, although it has no row to delete.
When a save deletes rows, the hooks follow its three stages: the hooks of the new and updated rows, then those of the deletions, then those of the rows held back and the rows below them (see [Graph save](#graph-save-save-parent-and-children-in-one-call)).
To stop the parent, the children's hooks must also skip.
An inconsistent skip, such as skipping a new parent while saving a new child, falls to the safe side through an FK constraint violation, an exception, and a full rollback, provided the FK constraint is actually defined in the database.

### Requiring every operation (RequireAllOperations)

When a save must either do everything or nothing, set `SaveOptions.RequireAllOperations`.
The first operation a Before hook skips then stops the whole save with a `SaveOperationRejectedException` instead of being left out, and the exception's `Rejected` names that operation as a `SkippedOperation`.

```csharp
try
{
    await documents.SaveAsync(documentsToSave, new SaveOptions { RequireAllOperations = true });
}
catch (SaveOperationRejectedException ex)
{
    // Nothing was saved; ex.Rejected.Entity, .Operation and .Reason say which row the hook declined and why
}
```

Nothing the save wrote is kept: the repository rolls its transaction back, and in-memory never publishes the writes.
The entities keep their `RowState`, so the same graph can be saved again once the cause has been dealt with.
Unlike a `SaveConflictException`, reading the rows again does not change the outcome.
The Before hooks called ahead of the declining one have run, and the QuickER Repository has also run the After hooks of the rows it wrote before that one.
What those hooks wrote through their context rolls back with the save, what they did outside the database does not, and the values they assigned to an entity stay on it.

The same option also turns a deletion that finds no row into a failure.
By default the QuickER Repository and in-memory treat deleting a row another writer already deleted as done, while EF Core reports it (see the known limitations of [Optimistic concurrency (rowversion)](#optimistic-concurrency-rowversion)).
With `RequireAllOperations`, every backend reports it as a `SaveConflictException` with `Reason` `NotFound`, for a deleted root and for a cascade child alike.
The `Added` descendants of a deleted row have no row to delete and are never written, so they do not count.

Over a remote repository the server answers with HTTP 422, and the client throws the same exception naming its own entity (see [How errors are classified](#how-errors-are-classified)).

**Only some exceptions say for certain that the save was rolled back.**

| Exception | What the save left behind |
|---|---|
| `SaveOperationRejectedException` | Nothing: the save was rolled back |
| `SaveConflictException` | Nothing: the save was rolled back |
| `RemoteRepositoryException` with `StatusCode` 400 | Nothing: the server refused the request before it saved |
| `WriteOutcomeUnknownException` | Unknown: the save was sent and its answer was lost |
| Any other exception, such as a 500, a timeout, a cancellation or a dropped connection | Unknown: the save may have committed before the failure reached the caller |

After an exception of the last two kinds, read the rows again before deciding to save them again (see [Unreachable servers and writes of unknown outcome](#unreachable-servers-and-writes-of-unknown-outcome)).

### After and the context

After receives an `ISaveHookContext` that joins the in-flight transaction, just after the operation and before commit.
Calling the repository's ordinary APIs from within the hook would contend for locks on a separate connection, so use the operations exposed through `context`.
Because throwing from After rolls back the whole save, the half-finished state of "the row exists but the file is not registered" is structurally impossible.
In-memory gives the same guarantee by staging its writes and publishing them only once every phase has succeeded.

The context provides two operations and does not expose raw handles.

- `WriteBinaryColumnAsync(propertyName, key, stream, length?)`, and the file convenience method `WriteBinaryColumnFromFileAsync(propertyName, key, path)`.
  Both stream-write to an excluded column (when `ExcludeUnboundedBinaryColumns` is enabled); name the column with `nameof`.
  A property that is not an excluded column, or no column at all, is refused with `ArgumentException` and nothing is written.
- `ExecuteSqlAsync(sql, parameters)` for arbitrary DML, such as an audit row or a write to a related table.

A write that fails leaves the column as it was, even when the hook catches the exception and the save goes on to commit.
On SQLite the write runs inside a savepoint and rolls back to it; on SQL Server it is a single statement.

To change a value of a row the save writes, set the entity's property in Before rather than writing the row with SQL in After.
SQL in After suits writes to other tables, such as an audit row; a saved row it writes has to be read again before its next save (see [Optimistic concurrency (rowversion)](#optimistic-concurrency-rowversion)).

`operation` receives the operation that actually happened.
If `InsertWhenUpdateMissing` is set and no update target is found so it switches to INSERT, Before is called once with `Update` and After is called with the actual `Insert`.

### Differences by implementation target

| Target | How hooks run | `WriteBinaryColumnAsync` | `ExecuteSqlAsync` |
|---|---|---|---|
| QuickER Repository (SQL Server / SQLite) | Full support; After fires right after each operation | Supported | Supported |
| EF Core Repository (`GenerateEfCoreRepositories`) | Supported; every Before runs before `SaveChanges`, and After fires in a batch after it. Under a retrying execution strategy, Before and After run once per attempt. Running `SaveChanges` again after a statement that matched no row does not run them again | Throws `NotSupportedException` | Supported |
| In-memory (`GenerateInMemoryRepositories`) | Supported (pseudo transaction). Every Before runs first, then the writes, then every After in the order the operations ran; they are not interleaved row by row as in the QuickER Repository | Writes to the store | Throws `NotSupportedException` |
| Remote (`--generate-remote-services`) | A hook registered in the server-side DI fires | Follows the server-side real implementation | Follows the server-side real implementation |

The in-memory store has no real transaction, but the save unit is all-or-nothing through copy-on-write: every write is staged and published as one unit only after the last phase succeeds, so nothing a failed save wrote (including a blob written by After) is ever visible, and a concurrent writer's changes cannot be trampled by the failure.

With remote services, a row the server skipped in Before travels back in the save response, so the client-side `RowState` is left untouched as well (the row stays pending and is retried on the next save), exactly as on a direct connection.
The values a Before hook set on the rows the server saved travel back too.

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

**The SQLite executor can run several statements as one transaction.**
It also implements `ISqlBatchExecutor`, whose `ExecuteSqlBatchAsync(statements)` runs fixed statements in order on one connection inside one transaction.
Either every statement takes effect or none does, and the connection never goes back to the pool with the transaction still open.
Use it instead of passing `BEGIN` and `COMMIT` to `ExecuteSqlAsync`: when a statement fails that way, the transaction and its lock stay on the pooled connection, and other connections' writes fail with "database is locked".
The statements take no parameters, so never build one by concatenating values into it.

## Uniqueness pre-check (CheckUniquenessAsync)

A table's UNIQUE constraints are stamped on its generated Entity class as `[UniqueConstraint("PropA", "PropB", Name = "UQ_...")]`, next to `[DbTableMeta]` / `[DbColumnMeta]`.
Like those, it is definition metadata that makes the entity a self-describing document of the DB definition, and the checks below read none of it, being plain generated code.
The one part that does read it is the in-memory store, which has no database behind it and enforces the constraint from this declaration.
The attribute type is emitted when at least one table has a constraint to declare, and whenever the in-memory repository is generated.
C# reverse reads the attribute back, so the constraints round-trip (see [Import and export](import-export.md)).

Every repository contract carries a bulk check driven by the diagram's UNIQUE constraints.
It is declared once on the common surface `IRemoteRepository<TEntity, TKey>`, so every `I{Entity}Repository` (and `I{Entity}RemoteRepository`) provides it through inheritance, whether or not the table has any constraint.

```csharp
Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(
    TEntity entity, CancellationToken cancellationToken = default);
```

For each UNIQUE constraint of the table it asks whether a row with the same value tuple already exists, excluding rows that share this entity's primary key.
Because the same-key row is excluded, the same call is correct both before an insert and before an update.
When the primary key can be null (a value object or `string` key) and has not been assigned yet, which is the normal state of a new row, the exclusion is left out entirely and the check really does search every row.
A value tuple that contains a `null` is checked by the rule of the store's UNIQUE constraint.

| Target | A value tuple that contains `null` |
|---|---|
| The QuickER Repository for SQL Server | Compares NULL as a value, as a SQL Server UNIQUE constraint does: a row that holds NULL in the same members, with the other members equal, is reported as a duplicate, and so is a row whose members are all NULL like this entity's |
| The QuickER Repository for SQLite, EF Core and the in-memory store | Skips the tuple, since SQLite and most other databases accept any number of rows holding NULL. EF Core skips it on SQL Server too, so with EF Core the check does not report a second NULL that SQL Server refuses |

A diagram that declares a UNIQUE constraint the database implements as a filtered unique index (`WHERE col IS NOT NULL`), which accepts any number of NULLs, makes the QuickER Repository for SQL Server report a second NULL that the database would accept.
Import does not produce that diagram, since it reads only true UNIQUE constraints.

> **Note**: the result is advisory.
> The definitive guarantee is the database's own UNIQUE constraint: a concurrent insert between the check and the save can still make the save fail (TOCTOU).
> Use the check to give a friendly message, and keep handling the save exception.

The implementation lives on each backend's repository base class and runs the same expression-tree query (QuickER Repository for each dialect, EF Core, and in-memory), so all of them behave the same.
What a generated repository adds is its constraint table and the bridge to the hook below.

```csharp
var violations = await orders.CheckUniquenessAsync(order);

foreach (var violation in violations)
{
    // ConstraintName = the DDL name (a synthesized UQ_{table}_{columns} name when the diagram sets none, numbered when taken)
    // PropertyNames  = the entity property names that make up the constraint (declaration order)
    Console.WriteLine($"{violation.ConstraintName}: {string.Join(", ", violation.PropertyNames)}");
}
```

### User-defined checks

Rules the diagram cannot express, such as a conditional uniqueness or a cross-table rule, are added through an optional partial method generated on every repository implementation.
While it is unimplemented the call is erased at no cost.

```csharp
public sealed partial class OrderRepository
{
    partial void CollectCustomUniquenessChecks(ref List<UniquenessCheck<OrderEntity>>? checks) =>
        (checks ??= []).Add(static async (entity, cancellationToken) =>
            await SomeLookupAsync(entity, cancellationToken)
                ? new UniquenessViolation("UQ_custom_rule", [nameof(OrderEntity.Code)], "This code is reserved.")
                : null);
}
```

The generated checks run first, then the collected delegates in registration order, and every non-null result joins the returned list.
With remote services the whole check, hooks included, runs in the server-side repository; the HTTP client only forwards the call.

### Edit models: duplicates inside a collection

An edit model whose table declares UNIQUE constraints also declares them in generated code, as a `static readonly` table of `EditModelUniquenessConstraint` (constraint name, member property names, and a compiled accessor for their values) published through the `UniquenessConstraints` property.
`EditModelCollection<T>.Validate()` reads that table and flags values duplicated among the elements themselves, registering an error on the binding property of every member of each duplicated group.
No reflection is involved, exactly like the generated required-field checks.
Value tuples containing a `null` are skipped and deletion targets (`RowState.Removed`) are excluded, matching the database check.

For a root-level list that is not an `EditModelCollection<T>`, call the same helper directly.

```csharp
var valid = EditModelUniquenessValidator.Validate(models);
```

By default the values are compared ordinally (structural equality on the CLR values), so `ABC` and `abc` are not duplicates here even when the database's collation ignores case and refuses the second row on save.
Set `EditModelUniquenessValidator.ValueComparer` once at startup to compare every constraint differently, and override `GetUniquenessValueComparer` in an edit model's partial class to choose a comparer per constraint and per member.
`EditModelUniquenessValueComparer.ForStrings` builds a comparer that compares text, the underlying string of a value object included, with the string comparer you pass, and every other value as before.

```csharp
// Every edit model: compare text without regard to case
EditModelUniquenessValidator.ValueComparer =
    EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase);

// One edit model: the code column tells case apart, the name column does not
public sealed partial class ProductEditModel
{
    protected override IEqualityComparer<object?>? GetUniquenessValueComparer(
        EditModelUniquenessConstraint constraint,
        int memberIndex
    ) =>
        constraint.PropertyNames[memberIndex] == nameof(Name)
            ? EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase)
            : null;   // null: the default structural equality
}
```

A comparer receives each member's confirmed value as it is (the value object itself for a value object column, never a `null`), and its `GetHashCode` has to agree with its `Equals`.
No comparer reproduces a collation exactly: SQL Server ignores trailing spaces when it compares, for one, and a culture-aware comparer differs from it in other details, so the database check and the UNIQUE constraint still have the last word.
The comparer applies to this check only: the in-memory repository's `CheckUniquenessAsync` and its unique constraints on save keep comparing ordinally.

Validating the parent covers the collection.
`parent.Validate(includeChildren: true)` delegates each registered child collection to `EditModelCollection<T>.Validate()`, so the duplicate check among the siblings runs from the root call as well, and `parent.CollectErrors()` returns the duplicate-value errors along with the rest, each under its `Orders[i]` path.
A child collection that a mapper load replaces wholesale is picked up too, because the cascade registry resolves the collection through an accessor at every use rather than capturing the instance it was registered with.

Duplicate-value errors live in a store of their own, separate from input errors (required, conversion, value object, `OnValidate`).
Registering or clearing one kind never touches the other, so a property can carry a conversion error and a duplicate-value error at the same time, and `GetErrors` returns both.
In particular, resolving a duplication and re-validating does not silently drop the "cannot be converted" error left on the same field.
That error only ever comes back through the binding setter, so clearing it would leave an invalid input on screen with `Validate` reporting success.
`HasErrors` covers both stores.

Every error is owned by the check that registered it, and a check only ever adds or removes its own.
A property holds one input-error slot per check (conversion, required, `OnValidate`), so withdrawing one never removes another.

- **The binding setter** owns conversion and value-object errors (`SetConversionError`).
  It is the only thing that can produce them again, so nothing else clears them.
  An input that converts withdraws the setter's error, and when the converted value is not null it withdraws the required check's error as well, because that finding rests on the column's value alone.
  An error the `OnValidate` hook registered stays until the hook runs again, since its condition may span several columns.
  A blank input is never a conversion error: it sets the confirmed value to null and withdraws the setter's own error, and whether null is acceptable is the required check's call.
  This rule holds regardless of value objects and of the column's type (numeric, date/time, bool, binary, string), so a nullable column can be set back to NULL from the screen.
  A new row reads its empty values the same way.
  When the mapper loads an entity that is `Added`, an empty string or an empty byte array of a column that is not a value object becomes null.
  A new row nobody typed into therefore fails the required check instead of saving the entity's initial empty value, and new rows left blank are not reported as duplicates of each other.
  An empty string an `OnEntityCreated` hook sets is read the same way, nullable columns included, and is saved as NULL.
  A stored row's empty values are loaded as they are.
  An excluded unbounded binary column keeps its empty array, which lets a new row be inserted empty and written with a stream afterwards.
- **The required-field check** (generated `ValidateSelf`) registers its missing-input error in its own slot.
  While the property also carries a conversion error, the missing-input error is not reported, so a field that holds unconvertible text never has its message silently relabelled to "is required" instead.
  It clears its own error as soon as the value is present, even when the value was assigned straight to the committed property rather than typed.
- **The two uniqueness checks** each have their own slot on a property, addressed by `DuplicateErrorSource` (`Siblings` for the check among the elements of a collection, `Database` for the check against the stored rows).
  Neither overwrites nor clears the other's slot, so a value that is a duplicate both among its siblings and in the database reports both findings, each disappearing when its own check stops reporting it.
  Validating the graph before a save therefore does not discard what the database check has just reported, and vice versa.
- **Changing a committed value withdraws the `Database` findings** of that edit model, because the check compared the values it held before the edit.
  All of them go, since a composite constraint's verdict rests on every column it covers.
  The `Siblings` findings are left for the next validation to decide.
- **`OnValidate`** owns whatever it registers, in a slot of its own.
  Register an error with `SetValidationError(name, message)` and clear it with `ClearValidationError(name)` (or a null message) once its condition no longer holds.
  Neither touches the conversion error or the missing-input error on the same property, and none of the generated checks clears the hook's error.

When a property carries several errors, `GetErrors` and `CollectErrors` report the conversion error, then the missing-input error, then the hook's error, then the duplicate-value errors.
`ErrorsChanged` is raised only when a message actually changes, so registering the same message again does not redraw the field.

`RevertInput()` rebuilds the input strings and clears every input-error slot (conversion, required, and `OnValidate`) only.
A mapper load goes further and clears the duplicate-value errors of both checks as well, because the values they judged are gone.

### Edit models: checking against the database

When edit models and a repository contract are both generated, each edit model also gets a convenience wrapper.

```csharp
// The repository parameter is I{Entity}RemoteRepository when remote contracts are generated, I{Entity}Repository otherwise
if (await editModel.ValidateUniquenessAsync(repository) != UniquenessCheckResult.Unique)
{
    // Duplicate: the errors are already registered on the binding properties (INotifyDataErrorInfo shows them in the UI)
    // NotConfirmed: the values changed while the query was out; check again after the last edit
}
```

The result is one of three values.
`Unique` means the values were checked and violate no constraint.
`Duplicate` means a violation was found and registered as an error.
`NotConfirmed` means nothing was registered because the values were not confirmed (see below).
Save only after `Unique`.

It builds an entity from the edit model's confirmed values, calls `CheckUniquenessAsync`, and maps each violation's `PropertyNames` back to the binding properties.
Every confirmed value goes onto the entity, so a user-defined check sees the whole row, not only the constraint's columns.
A property with no input that the entity cannot leave empty cannot reach the entity: a value type would hold the CLR default, and a text or binary column that is not nullable would hold its empty initial value.
Neither can a column the edit model leaves out (array and `inet` columns).
A violation that names such a property is dropped, so a constraint over it is not checked, while every other constraint still is.
A violation with no property names, or with names that do not belong to the edit model, becomes a model-level error registered under the empty property name, which `GetErrors(null)` returns.
The duplicate-value errors registered by the previous call are cleared first, so re-checking never leaves stale errors; it clears its own findings only, so what the check among the siblings reported stays.
A model marked for removal returns `Unique` without querying at all, in line with every other read of the validation state.
If a confirmed value is edited, the model is reloaded, or another check starts while the query is out, the call registers nothing and returns `NotConfirmed`: what it found is about values the model no longer holds, so the current values were not confirmed unique.
Run the check again after the last edit.

The errors are registered after the `await`, which puts them on a thread pool thread rather than the caller's, and `ErrorsChanged` fires on that same thread.
A WPF binding marshals the notification back to the UI thread by itself, so the ordinary case needs nothing from you.
A subscriber that updates UI state directly has to marshal it at the call site.

The message comes from `EditModelMessages.DuplicateValue`, a `static Func` taking the constraint's member property names and their display names, both in declaration order.
Branch on the property names to single out one constraint.
A `UniquenessViolation.Message` supplied by a user-defined check wins over it.

### Edit models: checking a whole collection against the database

An `EditModelCollection<T>` of such edit models checks all its rows with one call.

```csharp
var result = await order.Lines.ValidateUniquenessAsync(lineRepository);
```

The rows checked are the ones in the collection when the call starts that are not marked for removal.
Each is checked with its own `ValidateUniquenessAsync`, one at a time and in order, so a row's findings land on that row as above.
The result reads the collection after the last row.
It is `Duplicate` when a row that is still in the collection and not marked for removal keeps a duplicate it registered.
Otherwise it is `NotConfirmed` when such a row was not confirmed: its check returned `NotConfirmed`, it was edited after its check, or it was not checked at all because it was added, or its removal undone, while the rows were being checked.
Otherwise it is `Unique`.
A cancellation or an exception from the repository is thrown as it is, and the rows checked before it keep what they registered.

The rows are compared with the stored rows only, one query per row.
Duplicates among the rows themselves are the job of the [check inside the collection](#edit-models-duplicates-inside-a-collection), so run both before a save.

> **Note**: await the call.
> Between rows it resumes on the caller's context, so waiting for the result synchronously on the UI thread (`.Result`, `.Wait()`) blocks that thread for good.

The edit model's `ValidateUniquenessAsync` and its reference check (see [Checking from edit models](#checking-from-edit-models)) are declared on `IEditModelRepositoryChecks<TRepository>`, which every generated edit model with a repository implements, so a caller that holds edit models of several tables can run them without knowing the concrete types.

### Related pre-checks with the existing API

Uniqueness and references are the pre-checks with generated support (for references, see [Reference pre-check](#reference-pre-check-checkreferencesasync)).
The neighbouring validations are one-liners over the existing API.

```csharp
// Primary key already taken (before an insert)
var taken = await orders.GetByIdAsync(order.OrderId) is not null;

// Foreign key target exists (before saving a child)
var parentExists = await customers.GetByIdAsync(order.CustomerId) is not null;
```

Like the uniqueness check these are advisory: the database's own constraints remain the final authority.

## Reference pre-check (CheckReferencesAsync)

Every repository contract also carries a check that tells whether child rows still use an entity's values, which is what a delete of that row runs into.
It is declared on the common surface next to `CheckUniquenessAsync`, so every `I{Entity}Repository` (and `I{Entity}RemoteRepository`) provides it, whether or not any foreign key references the table.

```csharp
Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(
    TEntity entity, CancellationToken cancellationToken = default);
```

It takes the entity rather than its key, because a foreign key can reference a unique column other than the primary key, and a composite foreign key references several columns.
A caller that holds only the key reads the row with `GetByIdAsync` first.
The values come from the entity as passed, so an entity that has not been saved is checked by its values too.

For each foreign key whose parent is this table, it asks whether a child row holds the entity's values.
It returns one `ForeignKeyReference` per foreign key that has such rows, in diagram order, and an empty list when nothing references the entity.

| Case | Rule |
|---|---|
| ON DELETE action | Every foreign key is checked, whatever its action. `OnDelete` reports the action the diagram declares (`NoAction`, `Cascade`, `SetNull`, `SetDefault`), as written in the diagram and not folded to what the dialect supports |
| Composite foreign key | A child row counts only when it holds the entity's values in every column pair |
| A child column holding NULL | The child row does not count, since it references nothing |
| A referenced value that is null | The foreign key is not checked, since no child row can reference a value tuple that contains null |
| Self-referencing foreign key | The entity's own row does not count, since deleting the row removes its reference to itself. A new row whose primary key is not set yet excludes nothing |

Values are compared by the store, as `CheckUniquenessAsync` compares them.
The QuickER Repository and EF Core use the database's `=` (its collation, and SQL Server ignoring trailing spaces), and the in-memory store compares ordinally.

```csharp
var references = await customers.CheckReferencesAsync(customer);

foreach (var reference in references)
{
    // ConstraintName     = the foreign key's DDL name (null for a foreign key that has no name in the database)
    // ChildTableName     = the child table that holds the referencing rows
    // ChildPropertyNames = the child's foreign key properties; PropertyNames = this entity's referenced properties (column-pair order)
    // OnDelete           = the ON DELETE action the diagram declares
    Console.WriteLine($"{reference.ChildTableName} ({reference.ConstraintName}): {reference.OnDelete}");
}
```

`ConstraintName` is the name DDL gives the foreign key, a default name when the diagram sets none.
It is null for a foreign key that has no name in the database, so tell such a reference apart by `ChildTableName` and `ChildPropertyNames`.

> **Note**: the result is advisory.
> The definitive guarantee is the database's own foreign key: a child row inserted between the check and the delete still makes the delete fail (TOCTOU).
> Keep handling the save exception.

A reference does not always mean the delete fails.
The database refuses the delete only for `NoAction`.
With `Cascade` it deletes the child rows together with the row, and with `SetNull` or `SetDefault` it clears the child's foreign key columns.
A logical foreign key has no action in the database: `OnDelete` reports the action the diagram declares, but the delete goes through and the child rows keep the values.
Read `OnDelete` to decide whether to refuse the delete, ask the user to confirm it, or let it go through.

The save does not run this check: neither `DeleteAsync` nor a graph save with a removed row calls it.
The database's foreign key already refuses a delete it cannot accept, and the check would add one query per foreign key for every deleted row.
Call it yourself before `DeleteAsync`, or before marking the row with `MarkRemoved()` and calling `SaveAsync`.

The implementation lives on each backend's repository base class and runs the same expression-tree query over each child table (the QuickER Repository for each dialect, EF Core, and in-memory).
What a generated repository adds is its foreign-key table and the bridge to the hook below.
With remote services the whole check runs in the server-side repository; the HTTP client only forwards the call.

### Checking from edit models

When edit models are generated too, each edit model gets the same check, and so does a collection of them.

```csharp
// Before deleting one row
var references = await customerModel.CheckReferencesAsync(customerRepository);

// Before saving a collection with removals: one entry per row that has references
foreach (var entry in await customerModels.CheckReferencesAsync(customerRepository))
{
    Console.WriteLine($"{entry.Model.BindingName}: {entry.References.Count} reference(s)");
}
```

The edit model builds the entity from the values of the stored row, not from its confirmed values.
The rows that reference it hold what is stored, and an edit of the key, or of an alternate key a foreign key references, has not reached the store yet.
Every column the edit model has is copied, so a user-defined check sees the whole stored row.

The stored values are remembered at three points, each when the model holds what the store holds: the mapper's load, the read-back in the mapper's `AcceptSaved`, and `AcceptChanges()`.
They are forgotten when the deletion of the row is saved and when the model becomes a row to insert again.
An edit model keeps them as one array per row next to its confirmed values, so a loaded collection holds one extra array for each row.

| Model | Result |
|---|---|
| Loaded (or saved and accepted) | The references to the stored row, as the repository returns them |
| Loaded and marked for removal | Checked as usual: that is the row whose references matter before the deletion is saved |
| New, created with `new` and never loaded, or whose deletion was saved | An empty list, without a query, since no row can reference a row that is not stored |

Nothing is registered as an error, so decide yourself what to do with the references.
An exception or a cancellation of the query propagates.

The collection's `CheckReferencesAsync` asks about the rows a save would delete.
It takes the rows marked for removal that the collection still lists, in the collection's order, then the rows it set aside with `Remove` (`RemovedItems`), in the order they were removed.
It returns an `EditModelReferences<T>` (the model and its references) for each row that has references, and no partial result when the repository throws.
Rows not marked for removal are not asked about; ask a single row with its own check.
Like the collection's uniqueness check it resumes on the caller's context between rows, so await it rather than waiting for the result synchronously on the UI thread.

The result stays advisory: the database's foreign key remains the final authority.

### User-defined reference checks

References the diagram does not declare, such as a table in another database or a rule over several tables, are added through an optional partial method generated on every repository implementation.
While it is unimplemented the call is erased at no cost.

```csharp
public sealed partial class CustomerRepository
{
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<CustomerEntity>>? checks) =>
        (checks ??= []).Add(static async (entity, cancellationToken) =>
            await HasInvoicesAsync(entity, cancellationToken)
                ? new ForeignKeyReference(
                    null, "invoices", [], [nameof(CustomerEntity.CustomerId)],
                    Message: "This customer has invoices.")
                : null);
}
```

The diagram's foreign keys are checked first, then the collected delegates in registration order, and every non-null result joins the returned list after the diagram's references.
A reference a user-defined check returns leaves `OnDelete` null unless the check sets one, so a null `OnDelete` tells it apart from a diagram foreign key.

### Foreign keys that are not counted

A relationship that has no foreign key to check is not checked either: a many-to-many relationship, one without column pairs, and one whose columns are not in the diagram.
A logical relationship is checked, since its child rows still use the row's values though the database does not hold the foreign key, and so is a relationship excluded from graph save.
Generation also leaves out two kinds of foreign key and reports each with a warning that names it, because the implementation targets could not give the same answer.

- The child table does not have a single-column primary key (a composite key or none). The QuickER Repository and the in-memory store handle only rows with a single-column key.
- A column pair whose child column and referenced column have different C# types. The comparison would need a type conversion, which the translator refuses when it lands on the column and which can match other rows when it narrows the value.

Add such a reference through `CollectCustomReferenceChecks` when you need it.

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
  EF Core fixes up the references and collections of the entities it tracks, and the save puts them back afterwards, whether it succeeds or fails (a navigation a save hook changes during the save is put back as well).
  A bulk insert leaves the navigations alone as well and writes each row's own foreign keys (see the `BulkInsertAsync` contract under [QuickER Repository](#quicker-repository)).
  Including two navigations that hold the same row gives one instance in both collections, and a save of that graph with the row changed is refused; take the row out of one of the collections first (see [Graph save](#graph-save-save-parent-and-children-in-one-call)).
- The generated `DbContext` gives every relationship except `ON DELETE CASCADE` the delete behavior `ClientNoAction`.
  EF Core then leaves the tracked children of a deleted parent alone and sends the parent's `DELETE` only, so the database's referential action decides the result, as with the QuickER repositories: `NO ACTION` refuses the deletion, and `SET NULL` and `SET DEFAULT` change the children in the database.
- Optimistic concurrency is at parity: `ConcurrencyMode` selects the policy, EF Core's `DbUpdateConcurrencyException` is converted to `SaveConflictException`, and the refreshed concurrency token is left on the entity (see [Optimistic concurrency (rowversion)](#optimistic-concurrency-rowversion)).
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
- On SQL Server, a compared value that does not fit the type EF Core gave its parameter is sent with its own type, as the QuickER Repository sends it (see [Queries](#queries-expression-tree--sql)).
  EF Core gives a parameter the type of the column it is compared with, and SqlClient converts the value to that type before sending it: `1.234` against a `decimal(10,2)` column becomes `1.23`, a value beyond the precision throws `ArgumentException`, a `money` or `smallmoney` column rounds a value to four fractional digits and throws `OverflowException` for a value outside its range, and a character outside ASCII against a non-Unicode column becomes `?`.
  `SqlServerQueryParameterInterceptor` drops the precision and scale of such a decimal parameter, sends such a `money` or `smallmoney` value as a decimal, and sends such text as Unicode text; a value that fits keeps the column's type, so the SQL and the use of an index on the column stay as they were.
  It changes the commands of LINQ queries and of `ExecuteDelete` / `ExecuteUpdate` only: `SaveChanges` sends its values as before, so a value that does not fit is stored as the column converts it.
  A value compared with a `datetime` or `smalldatetime` column that the column cannot hold is sent as `datetime2`, moved as described in [Queries](#queries-expression-tree--sql) for a `datetime` column, in LINQ queries and in the condition of `ExecuteDelete` only.
  EF Core reports an `ExecuteDelete` command like an `ExecuteUpdate` one, so the interceptor tells them apart by the command text (a `DELETE` after any `TagWith` comment lines).
  `AddGeneratedEfCoreRepositories` adds it to the DbContext options after your configuration.
  When you build `DbContextOptions` yourself, add `SqlServerQueryParameterInterceptor.Instance` with `AddInterceptors`.
  Connections of other providers are left untouched.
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
  It changes the commands of LINQ queries only: the condition of `ExecuteDelete` / `ExecuteUpdate` keeps the type `time` (see the known limitation on `time` under [Letter case, whitespace, and date parts](#letter-case-whitespace-and-date-parts)), and `SaveChanges` writes the value as `time`, which PostgreSQL refuses.
- On PostgreSQL, an IN over a value-object column whose values hold `null` (`list.Contains(x.Code)` with a `null` in `list`) is rewritten before EF Core translates the condition.
  Npgsql sends the values as one array parameter and converts each element with the value object's converter, which throws `NullReferenceException` on a `null` element.
  The rewrite sends the values without `null`, and adds `x.Code == null` when the values held one, which is the meaning C# gives the condition.
  It applies to the conditions of `Query()` (a named query, hand-written LINQ, `ExecuteDeleteAsync`); a query written on `QuickErDbContext` directly is not rewritten.
- A `money` or `smallmoney` column on SQL Server, and a `money` column on PostgreSQL, is configured with `HasColumnType`.
  Without it, EF Core gives the `decimal` property its default type: SQL Server stores `1.2345` in a `money` column as `1.23` (`decimal(18,2)`), and PostgreSQL refuses a condition on the column (`operator does not exist: money = numeric`).
  With it, SQL Server stores the four fractional digits the column keeps, and PostgreSQL compares the column with a `money` value (see the known limitation on `money` under [Letter case, whitespace, and date parts](#letter-case-whitespace-and-date-parts)).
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
- The MySQL mappings (`timestamp` as `DateTime`, `char(36)` as `Guid`, see [Database types and C# types](#database-types-and-c-types)) were checked with MySql.EntityFrameworkCore, whose driver is MySql.Data.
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
  This includes a value whose referring rows the same save points at another row: the changed value is written before those rows, so the QuickER repositories accept a save the EF Core repositories refuse (see [Graph save](#graph-save-save-parent-and-children-in-one-call)).
  A value a save hook's Before sets is written the same way.
  An `UpdateAsync` of such a table runs in a transaction inside the execution strategy, like a graph save.
  A row that takes the alternate key of a row the same save deletes is written after the deletion, as in the QuickER repositories: the held-back rows (and the rows below them) are saved by a second `SaveChanges` on a second context that shares the connection and the transaction, after their keys are written.
  Because the changed alternate keys are written first, a row the save inserts can take the alternate key that an updated row passed after it gives up; the QuickER repositories write the row that gives it up first instead (see [Graph save](#graph-save-save-parent-and-children-in-one-call)).
  For the same reason, a save that the database refuses on every backend reports that refusal even when a row passed earlier was deleted by another writer, where the QuickER repositories report a `SaveConflictException` for that row.
  The other unique values are ordered by `SaveChanges`: an updated row that takes a unique value an updated row passed before it gives up is written after that row, along a chain of such rows too, and two rows swapping their values are refused by the database at the first update, as on the QuickER repositories (see [Graph save](#graph-save-save-parent-and-children-in-one-call)).
  For the same reason, a row the QuickER repositories write before the deletions can take a unique value that a row they hold back until after the deletions gives up: the EF Core repositories accept that save, and the QuickER repositories refuse it (see \[Graph\ save\]\(\#graph\-save\-save\-parent\-and\-children\-in\-one\-call\)).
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
  One rule is stricter: with [unbounded binary columns excluded](#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns), a raw SQL entity query (`QueryBySqlAsync`) must select the excluded columns too.
  EF Core writes every column when it saves an entity, so an entity read without them would have the stored values overwritten by its next save; a result set that leaves one out is refused with `InvalidOperationException` naming the column.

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
  A SQL Server UNIQUE constraint instead treats NULLs as equal and allows only one NULL row, and the in-memory store does not reproduce that SQL Server behavior (the QuickER Repository for SQL Server checks by that rule, see [Uniqueness pre-check](#uniqueness-pre-check-checkuniquenessasync)).
  A bulk insert is validated in full before any of it is applied, and a graph save is judged by the state it would leave behind, so it can free a value on one row and take it on another within the same save, and a violation drops the save whole.
  The violation is an `InvalidOperationException`, as a duplicate primary key is, whereas a real database raises its provider's own exception (`SqlException` with error 2627, for one), so a test that branches on the exception type is not backed by the database.
  A logical unique constraint (see [Logical constraints](#logical-constraints)) is not enforced either, as the database does not hold it.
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
- **Changing an entity's RowState from a Before hook takes effect here and nowhere else.**
  This backend reads the state again when it carries the operation out, so a `BeforeSaveAsync` that turns `Modified` into `Added` changes what happens.
  The QuickER Repository and EF Core have chosen the statement by then, and the change is ignored.
  The hook contract promises neither behaviour, so do not rewrite RowState from a hook; return `SaveHookDecision.Skip` to skip the row instead.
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
  Keys and condition values are compared as the column would store them, so the shorter value and the padded one find the same row (the binary paragraph of "Letter case, whitespace, and date parts").
  A `varchar` or `char` column keeps the characters its code page can hold (code page 1252 under the default collation) and turns any other character into `?` or a similar character (`Ā` into `A`).
  The QuickER Repository and EF Core store the same value on every path, `BulkInsertAsync` included.
  A test that relies on such a value staying as written is not evidence about SQL Server.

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
  See [Multi-target repositories](#multi-target-repositories-sqlserver--sqlite).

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
  A multi-target build that includes `sqlserver` does share the column with the other dialects, but only the SQL Server engine guards with it (see [Multi-target repositories](#multi-target-repositories-sqlserver--sqlite)).
- `BulkInsertAsync` uses `SqlBulkCopy`, which cannot return generated values, so the entities keep whatever version they had.
  Re-read them when a later update needs the version.
- Deleting a row that is already gone is asymmetric between the backends.
  The QuickER Repository tolerates it silently, while a graph save on EF Core reports it as `SaveConflictException`.
  That includes a delete the same save follows with an insert of the same key: when another writer removed the row first, the QuickER Repository and the in-memory repository write the new row, and EF Core reports `NotFound`.
  A save with `SaveOptions.RequireAllOperations` reports it as `SaveConflictException` with `Reason` `NotFound` on every backend (see [Requiring every operation](#requiring-every-operation-requirealloperations)).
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
- **EF Core mode adds `ValueGeneratedOnAddOrUpdate()` to the Fluent configuration.**
  The diagram has no expression, so `HasComputedColumnSql` cannot be emitted
- **The in-memory repository computes nothing.**
  With no expression to evaluate, the property is an ordinary column that keeps whatever value was assigned
- **The edit model does not require an input.**
  Saving without one keeps the entity's current value (the column is left out of the write either way)
- **A diagram whose primary key is a computed column fails generation.**
  The generated INSERT could not send the key column, and row identity would ride on the expression's result
- **C# reverse engineering round-trips it through `[ComputedColumn]`.**
  DBML / Mermaid / Excel do not carry this information
- **A multi-target SQLite mirror never receives the value.**
  The mirror column (created by QuickER's DDL) is an ordinary column, but the write exclusion applies on every dialect, so even a bidirectional-sync download does not copy it.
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
On a synchronised SQLite database, see [How local edits are captured](#how-local-edits-are-captured) for triggers of your own on the synced tables.

## Value objects (GenerateValueObjects)

This option generates columns as a per-column value-object type (`CustomerIdValue` / `NameValue`, and so on) instead of a raw type such as `int` or `string` (default OFF; CLI `--generate-value-objects` / `GenerateValueObjects` in quicker.json / the "Turn all columns into value objects" checkbox in the "Value Objects" row of the GUI).
It can be chosen regardless of the DB-access selection (None / QuickER Repository / EF Core Repository), and it combines with multi-target, in-memory, and remote.

When ON, the columns of every table are grouped globally by column name, and one value-object type is generated per column name.
A foreign-key column that shares a name with a primary key shares the same type, so mixing up IDs becomes a compile error.
Entity properties and repository key types also become value objects.

```csharp
// ICustomerRepository : IRepository<CustomerEntity, CustomerIdValue>
var customer = await customers.GetByIdAsync(CustomerIdValue.Create(1));

// orders.GetByIdAsync(customer.CustomerId) is a compile error because it is not an OrderIdValue
```

The types of same-named columns and foreign-key columns are decided as follows.

| Case | Result |
|---|---|
| Same-named columns disagree on length or precision | A Warning diagnostic, and the definitions are unified into a single type by preferring the primary key's definition, or the widest definition when there is no primary key |
| Same-named columns disagree on the underlying C# type itself (a `varbinary` column and a `varchar` column, for example) | A generation-time error |
| A foreign-key column's name differs from the referenced column's | It shares the referenced (principal) column's value-object type, so `orders.ship_customer_id` becomes `CustomerIdValue` rather than `ShipCustomerIdValue`; columns whose type was shared are listed in an Info diagnostic at generation time |
| A foreign key of a foreign key | It resolves to the type at the end of the reference chain |
| A column caught in a mutual-reference cycle | It keeps its own name-derived type |
| One column references multiple principals that resolve to different types | A generation-time error |
| A pair whose underlying C# types disagree | Not shared: the column keeps its name-derived type |

A difference in the underlying C# type is an error because different value types cannot fold into one value object.
Align the column types in the ER diagram or rename the columns so they stay apart.
A foreign-key column shares the referenced type because the rule expresses "the same identifier is the same value type" in the type system, and it also satisfies EF Core's requirement that a foreign key and the principal key have matching CLR types.
A differently named foreign key, inevitable in a self-referencing table's `parent_node_id → node_id`, would fail EF Core's model validation under per-column-name typing.
Columns whose type was shared are listed because their name-derived type name changes.

### Generated types and validation

Each value object is a `sealed partial class` whose constructor is private and which can only be created through a static factory.
Validation code is generated automatically from the column definition in the diagram: maximum length for strings, and precision and scale for `decimal`, where out-of-range values are rejected rather than rounded.

A column with a **negative scale** (`numeric(10,-2)` on PostgreSQL, `NUMBER(10,-2)` on Oracle) is the exception: it gets no digit validation.
Such a column is written to make the database round to hundreds, and rejecting the values it rounds would block that very use.
Generation lists these columns as a note (Info); `[SqlColumnType]` carries no Precision / Scale for them and the EF Core model no `HasPrecision`.
The database rounds the value (`numeric(10,-2)` stores 1234 as 1200).

```csharp
var name = NameValue.Create("Alice");   // A validation violation throws ValueObjectValidationException

if (NameValue.TryCreate(input, out var vo, out var errors))   // Validate without throwing
{
    entity.Name = vo!;
}

var errorList = new List<string>();
NameValue.Validate(input, errorList);      // Validate without creating the value object
```

`Validate` adds any violations to the collection you pass, so it suits collecting the errors of several values in one place.
It returns true when *that call* found no violation, which stays meaningful even when the collection already holds errors from earlier values.

The base class is chosen according to the value type.
In addition to value-based equality (`==` / `Equals`), numeric and date/time types get comparison operators (`<` / `>=`, and so on), and strings get `Contains` / `StartsWith` / `EndsWith`.

### Integration with each feature (transparent support)

Value objects can be handled transparently throughout the generated code.
You rarely need to unwrap them to the raw value by hand.

| Feature | Behavior |
|---|---|
| QuickER Repository | SQL parameters are automatically converted to the wrapped value before binding, and reads restore the value object via `Create`. |
| `Query()` (expression tree) | Value-object comparisons, string `Contains`, and so on are translated directly to SQL. |
| EF Core mode | The Fluent configuration automatically applies a value conversion (`HasConversion`) and a translation plugin (server-side translation of string methods and `.Value` references). |
| Named query | Method parameters stay the raw type. The generated condition expression is converted to value-object comparisons automatically (IN lifts the list). |
| EditModel | The committed-value property is a value object such as `NameValue?`. The screen-binding property `BindingXxx` (string) validates with `TryCreate` and surfaces errors through `INotifyDataErrorInfo`. |
| JSON (`ToJson` / `Clone` / remote transfer) | Serialized **as the wrapped value** (`{"customerId": 1}`. The value object's wrapper structure does not appear in the JSON). |

> **Note**: reads from the DB or from JSON are also validated through `Create`.
> If existing data holds a value that does not pass validation, a read from the DB throws `InvalidOperationException` naming the column (the `ValueObjectValidationException` is its inner exception) and a read from JSON throws `ValueObjectValidationException`, so keep the extra validation you add in `OnValidate` consistent with existing data.

### GUID keys for string primary keys (UseGuidKeyForStringPrimaryKey)

Turning on `UseGuidKeyForStringPrimaryKey` (CLI `--use-guid-key-for-string-primary-key` / the GUI's "Use GuidKey for string primary keys") together with `GenerateValueObjects` makes the value object of a string primary key derive from a GUID-generating base class (`ValueObjectGuidKeyBase`).
A parameterless `Create()` then mints a new key.

```csharp
// When document_id is a string primary key
var id = DocumentIdValue.Create();   // A new key wrapping Guid.NewGuid() as a string
```

This lets you satisfy the "primary keys are application-assigned" prerequisite of repository generation without writing any key-generation logic.

Length validation still applies, exactly as it does for any other string value object.
The value object carries the column's declared width, so `Create` and `TryCreate` reject a value longer than it.
The generator leaves `[MaxLength]` off the entity property precisely because the value object owns that check.

The parameterless `Create()` always mints 36 characters (`Guid.NewGuid().ToString()`).
The option applies to every string primary key in the diagram, so it also turns a deliberately short key into a GUID key, a five-character code column for instance.
Generation warns by name for any such column narrower than 36 characters and then continues.
Auto-numbering on that column always fails length validation at run time, while assigning a short key explicitly keeps working.

Keys compare ordinally, so the comparison is case-sensitive.
QuickER never generates a `DEFAULT` clause, but if you add `DEFAULT NEWID()` to the column outside QuickER, SQL Server stores uppercase GUIDs while the application mints lowercase ones.
Mixing the two breaks key matching.

### Hand-written value objects

The bodies of `Create` / `TryCreate` / `Validate` live once on `ValueObjectBaseCore<TSelf, TValue>`, because an inherited static method satisfies a `static abstract` interface member.
A value object with no diagram column behind it, such as a mail address, a period, or a unit, is therefore written with three members: a private constructor, `New`, and `ValidateCore`.

```csharp
public sealed class ContactMailValue
    : ValueObjectStringBase<ContactMailValue>,
        IValueObject<ContactMailValue, string>
{
    private ContactMailValue(string value) : base(value) { }

    static ContactMailValue IValueObject<ContactMailValue, string>.New(string value) => new(value);

    static void IValueObject<ContactMailValue, string>.ValidateCore(
        string value, ref List<string>? errors)
    {
        if (!value.Contains('@'))
        {
            (errors ??= new List<string>()).Add("Mail address must contain '@'.");
        }
    }
}
```

- The shape is exactly what the generator emits, so `ContactMailValue.Create(...)` / `TryCreate` / `Validate` work as usual, and JSON conversion, SQL parameter binding, and row materialization treat the type like any generated value object.
- A value object without rules can omit `ValidateCore` entirely and needs only two members (the interface's default implementation validates nothing).
- `ValidateCore` receives the error list by reference and unallocated.
  Allocate it only when adding the first violation (`(errors ??= new List<string>()).Add(...)`), so creating a valid value allocates nothing.
- For a reference-typed value (`string` / `byte[]`), reject `null` in `ValidateCore` when the input is not trusted.
  A value object never wraps null, since a nullable column keeps the property itself null, and the generated ones report a null input as a validation error.
  `ValueObjectRules.ValidateRequired(value, DisplayName, ref errors)`, the very call the generated ones make, does it for you and returns false when the rules that follow must be skipped.
- `New` and `ValidateCore` are explicit implementations, so they stay off the type's public surface.
  Calling `TVo.New` through a generic type parameter would skip validation, so never call `New` yourself: validation belongs to `Create` / `TryCreate`.
  `New` receives only values that have passed validation, and every creation path reaches it after the declared instances have been looked up.
  A direct call therefore skips that lookup too: for a type with `[DeclaredInstance]` fields it returns a new instance instead of the declared one, carrying only what `New` passes to the constructor, and it builds a value outside the declared set.
  So a hand-written `New` can be reached, and its comments should not say otherwise.
  `New` is hidden from IntelliSense when the runtime comes from the package (`[EditorBrowsable(EditorBrowsableState.Never)]`); with the inline runtime in the same project, it still shows.
- Pick the base by value type: `ValueObjectStringBase` (string), `ValueObjectOrderedBase<TSelf, TValue>` (numbers and date/time), `ValueObjectBooleanBase`, `ValueObjectBinaryBase`, `ValueObjectGuidKeyBase` (GUID-as-string keys), or `ValueObjectBase<TSelf, TValue>` directly for anything else.

### Creating from a raw value (CSV and spreadsheet imports)

`TryCreateFrom` and `CreateFrom` build a value object from a value that is not already the underlying type, such as a CSV field, a spreadsheet cell, or a form field.

```csharp
// Read the cell (a string, a double, a DateTime - whatever it holds) in a given culture
if (QuantityValue.TryCreateFrom(cell, culture, out var quantity, out var errors))
{
    entity.Quantity = quantity;      // a blank cell leaves quantity null, and that is not an error
}

var amount = AmountValue.CreateFrom(cell, culture);   // throwing version; a blank cell returns null
```

`IValueObject<TSelf>` does not name the underlying type, so import code needs no branch per value object.

```csharp
private static T? ReadCell<T>(IXLTableRow row, int column, IFormatProvider? culture, List<string> errors)
    where T : class, IValueObject<T>
{
    if (T.TryCreateFrom(row.Cell(column).Value, culture, out var value, out var messages))
    {
        return value;
    }

    errors.Add(BuildCellErrorMessage(row, column, messages));

    return null;
}
```

- **A blank cell is not a violation.**
  `null`, `DBNull`, and an empty string mean "not filled in": the call returns `true` with a null result and adds no errors, matching the rule that a nullable column keeps the property itself null.
  Whether the field is required is the edit model's required check to decide.
  A type can claim absent inputs as a value of its own through the `ConvertAbsentInput` hook described below, in which case the result is that instance instead of null.
  A whitespace-only string is not absent and goes through the ordinary conversion.
- **The culture is the caller's.**
  `null` means the invariant culture.
  To read a date a person wrote (`28/08/2026`), pass the culture it was written in.
- **Numeric text may carry group separators.**
  A spreadsheet hands back `1,234` for a column formatted that way, so numeric targets are parsed with an explicit `NumberStyles`.
  An integral target still rejects a decimal point, so `1,234.5` does not pass as an `int`.
  A number that is not text is held to the same rule: an integral target (an enum included) rejects a `double`, `float` or `decimal` with a fractional part instead of rounding it.
  A whole number such as `2.0`, the shape a spreadsheet's numeric cell arrives in, still passes.
- **Binary text is read as Base64**, the same notation the edit models' binding input accepts, so the screen and an import never disagree on the spelling.
  A `byte[]` value passes through as is.
- Past the conversion this is the ordinary `TryCreate`, so the type's own validation applies unchanged: maximum length, precision, and `OnValidate`.
- The message for a value that could not be converted is `ValueObjectValidationMessages.InputNotConvertible`.
- Overloads without the culture (`TryCreateFrom(raw, out var value, out var errors)` and `CreateFrom(raw)`) use the invariant culture, which is what machine-produced data wants, such as a serialized payload or a fixed export format.
  Text a person wrote or a spreadsheet formatted belongs to a culture, so pass one: `CreateFrom(raw, provider)` / `TryCreateFrom(raw, provider, ...)`.

### Accepting only declared instances (enumeration-like value objects)

A concept whose values are a closed set, such as a mode, a category, or a status, can be a value object that only ever hands back the instances it declares as `static readonly`.

#### Declaring instances with attributes

The declarative form is an attribute on the fields.

```csharp
// Extend the generated StatusValue (an int column) into an enumeration - no other code needed
public sealed partial class StatusValue
{
    [DeclaredInstance, Display(Name = "Preparing")]
    public static readonly StatusValue Preparing = new(1);

    [DeclaredInstance, Display(Name = "In progress")]
    public static readonly StatusValue InProgress = new(2);

    [DeclaredInstance, Display(Name = "Completed")]
    public static readonly StatusValue Completed = new(9);

    public override string DisplayValue => DeclaredDisplayName ?? base.DisplayValue;
}
```

The marked fields form the type's whole set of values.

- **Every creation path returns the declared instance itself**, whether through `Create` / `TryCreate`, a database read, or a JSON restore.
- **Any other value is rejected as a validation error.**
  The wording is replaceable through `ValueObjectValidationMessages.ValueNotDeclared`, where the display name and the rejected value arrive as arguments like every other message.
- `StatusValue.GetDeclaredInstances()` lists the instances in declaration order, a ready-made source for a selection list.
- A `[Display(Name = ...)]` on the field is available as the protected `DeclaredDisplayName`, which makes the `DisplayValue` override above a one-liner.
- A convenience constant the set should not contain is simply left unmarked.

The fields have to take a particular shape.
Each one must be `public static readonly` of the declaring type, and it must be initialized with the private constructor (`new(...)`, which the partial class can reach) rather than `Create`.
`Create` validates, and validation consults the declared set that is still being built at that point.
A field of any other shape, and a duplicate value, are reported on first use.

One shape cannot be detected, though.
**A field left without an initializer, and therefore permanently null, cannot be told apart from a field whose initialization is still running**, so the set silently stays inactive and every creation rescans.
The compiler flags such a field (CS8618 / CS0649); do not leave those warnings unresolved.

The attribute works on a hand-written value object the same way, and it is not supported on a binary (`byte[]`) value object.

A declared instance can also claim its input notation.
`InputText` reads that exact string input as the instance, and `ClaimsAbsent` claims the absent input (null, `DBNull`, an empty string).
A notation like "a mark or a blank cell" therefore closes in two declarations, reading (input) and display (`[Display]`) together.

```csharp
// A flag column written as "○" or a blank cell: ○ → Marked, blank → Unmarked, display via [Display]
public sealed partial class MarkValue
{
    [DeclaredInstance(InputText = "○"), Display(Name = "○")]
    public static readonly MarkValue Marked = new(true);

    [DeclaredInstance(ClaimsAbsent = true), Display(Name = "")]
    public static readonly MarkValue Unmarked = new(false);

    public override string DisplayValue => DeclaredDisplayName ?? base.DisplayValue;
}
```

- Matching is exact and ordinal (no trimming, no case folding, no culture) and applies to string inputs only, ahead of the ordinary conversion.
  A non-string input (`true`, `9`) and a convertible string (`"True"` / `"9"`) take the ordinary conversion and resolve to the same declared instance.
- The notations apply to `TryCreateFrom` / `CreateFrom` only; an edit model's blank input and a database NULL are unchanged.
- A `[Display]` name is display-only and is never read as input, since an accepted notation is declared explicitly with `InputText`.
- At most one field may declare `ClaimsAbsent`.
  A duplicate `InputText`, and an empty `InputText`, are reported on first use.
  An empty one can never match, because an empty input is absent first, and `ClaimsAbsent` is what was meant.
- The hooks below (`ConvertCustomInput` / `ConvertAbsentInput`) win over the declared notations.
  Normalization, aliases, and anything an exact match cannot express stay their territory.

#### Extending with hooks

The hooks in this section remain for the shapes the attribute cannot express, such as a lookup with logic of its own (normalization, aliases) or a per-type error wording, and they compose with it.
`GetDefinedInstance` is consulted ahead of the declared set, and an `OnValidate` runs in addition to the membership check.
A generated type's `New` cannot be replaced and its `TryGetDefined` is already emitted as a bridge, so the extension goes into the partial methods the bridges consult.
That keeps it self-contained in the user's partial, with no generator option involved.

```csharp
// Extend the generated ModeValue (an int column) into an enumeration through the hooks alone
// (the table, the lookup and the rejection are all yours)
public sealed partial class ModeValue
{
    public static readonly ModeValue List = new(1) { ModeName = "List" };
    public static readonly ModeValue Edit = new(2) { ModeName = "Edit" };

    // Built once: the hooks below run on every creation (per column per row when rows are read), so keep them allocation-free
    private static readonly Dictionary<int, ModeValue> Defined =
        new[] { List, Edit }.ToDictionary(x => x.Value);

    public string ModeName { get; private init; } = string.Empty;

    public static IEnumerable<ModeValue> GetList() => Defined.Values;

    static partial void GetDefinedInstance(int value, ref ModeValue? defined) =>
        defined = Defined.GetValueOrDefault(value);

    // GetDefinedInstance alone does not reject an undefined value - it only falls through to New. Write the pair
    static partial void OnValidate(int value, ref List<string>? errors)
    {
        if (!Defined.ContainsKey(value))
        {
            (errors ??= new List<string>()).Add($"Screen mode {value} is not defined.");
        }
    }
}
```

> **Note**: built from hooks, the rejection does not come for free.
> `GetDefinedInstance` only decides what to return for a value that already passed validation, so without the `OnValidate` above a value outside the set quietly falls through to `New` and "only declared instances" no longer holds.
> And never call `Create` / `TryCreate` / `TryCreateFrom` from inside a hook: every creation path runs through it, so the call recurses with no way to catch the resulting stack overflow.

Like the attribute, the hooks sit on the `Create` / `TryCreate` side.
A row read from the database and a value restored from JSON therefore return the declared instance too, and an instance missing its extra state (`ModeName` here) never gets into circulation.

A hand-written value object has no partial hooks; it implements the corresponding interface hooks directly.
`GetDefinedInstance` maps to `TryGetDefined`, `OnValidate` to `ValidateCore` (that one is the validation body itself), and, below, `ConvertCustomInput` to `TryConvertCustomInput` and `ConvertAbsentInput` to `TryConvertAbsentInput`.
Only the hook names differ; the content and the warnings are the same.

To create from a name instead of the value, implement the `ConvertCustomInput` partial hook.
`TryCreateFrom` / `CreateFrom` consult it ahead of the ordinary conversion, on every call shape: the generic import path and a call spelled with the concrete type name alike.
Set the result to claim the value; anything left null falls through to the ordinary conversion, which keeps `2` working.
For the fixed one-string-per-instance case, the declarative `InputText` above does the same without a hook, and the hook is for matching that needs logic.

```csharp
static partial void ConvertCustomInput(object raw, IFormatProvider? provider, ref ModeValue? result)
{
    if (raw is string name)
    {
        result = GetList().FirstOrDefault(x => x.ModeName == name);
    }
}
```

The generic import code from [Creating from a raw value](#creating-from-a-raw-value-csv-and-spreadsheet-imports) (`ReadCell<ModeValue>`) now accepts both `"Edit"` and `2`.
A hand-written value object implements the interface hook `TryConvertCustomInput` directly, per the mapping above.
In either form, do not call `TryCreateFrom` / `CreateFrom` from inside, because they consult the hook and the call would recurse.
Do not throw either: `TryCreateFrom` reports failures through its return value, so an exception would ride straight through that contract.

Implement the hook only, never `TryCreateFrom` itself, on generated and hand-written types alike.
Re-implementing `TryCreateFrom` compiles, but a call spelled with the concrete type name binds to the shared base implementation and silently skips it on that call shape, which is exactly why the extension point is the hook.

An absent input (`null`, `DBNull`, an empty string) never reaches `ConvertCustomInput`, because `TryCreateFrom` answers "success with a null result" before consulting it.
A type whose notation writes one of its values as a blank, such as a flag written as a mark or nothing, claims the blank half of that notation through the `ConvertAbsentInput` partial hook instead.
A hand-written type implements the interface hook `TryConvertAbsentInput` directly, the same split as above, and for a fixed blank-means-this-instance rule the declarative `ClaimsAbsent` above does the same, with the hook winning when both are present.
The culture is passed for symmetry, but an absent input carries no text, so implementations usually ignore it.

```csharp
// The notation writes the flag as "○" or a blank cell: ConvertCustomInput claims the mark,
// and ConvertAbsentInput claims the blank - imported as False instead of null
static partial void ConvertAbsentInput(IFormatProvider? provider, ref MarkValue? result) =>
    result = False;
```

The hook applies to `TryCreateFrom` / `CreateFrom` only.
An edit model's blank input leaves the confirmed value null and is reported by its required check, and a database NULL reads back as a null property.
The hook decides what a blank import cell means, not what null means everywhere.
The warnings above apply unchanged: never call `TryCreateFrom` / `CreateFrom` from inside, and do not let an exception escape.

`TryCreateFrom` / `CreateFrom` consult the input in this order:

```mermaid
flowchart TD
  raw["The value passed to TryCreateFrom / CreateFrom"] --> blank{"Is it absent (null / DBNull / an empty string)?"}
  blank -- "Yes" --> ab{"Does ConvertAbsentInput (hook) claim it?"}
  ab -- "Claims it" --> r1["The instance the hook returned"]
  ab -- "Does not" --> ca{"Is a field declared with ClaimsAbsent?"}
  ca -- "Yes" --> r2["That instance"]
  ca -- "No" --> nul["Success with null"]
  blank -- "No" --> cu{"Does ConvertCustomInput (hook) handle it?"}
  cu -- "Handles it" --> r3["The instance the hook set"]
  cu -- "Does not" --> it{"Is it a string that exactly matches an InputText?"}
  it -- "Yes" --> r4["That instance"]
  it -- "No" --> conv["Ordinary conversion, then the same validation as TryCreate"]
```

### Validation rules you can call yourself

The rules the generated `ValidateCore` runs are public static methods on the fixed infra, and so are four more that no column declaration can express.
Call them from `OnValidate`.
Each one takes the error list by reference and possibly unallocated, so a value that passes still allocates nothing.

```csharp
public sealed partial class ContactMailValue
{
    static partial void OnValidate(string value, ref List<string>? errors) =>
        ValueObjectStringRules.ValidateEmailAddress(value, DisplayName, ref errors);
}

public sealed partial class ProductCodeValue
{
    static partial void OnValidate(string value, ref List<string>? errors)
    {
        // ASCII letters and digits, plus the two symbols this code allows
        ValueObjectStringRules.ValidateAsciiAlphanumeric(value, "-_", DisplayName, ref errors);
    }
}

public sealed partial class QuantityValue
{
    static partial void OnValidate(int value, ref List<string>? errors)
    {
        ValueObjectNumberRules.ValidateRange(value, 1, 999, DisplayName, ref errors);   // closed interval
        ValueObjectNumberRules.ValidateMaxDigits(value, 3, DisplayName, ref errors);    // sign not counted; 0 is one digit
    }
}
```

| Rule | What it rejects |
|---|---|
| `ValueObjectRules.ValidateRequired(value, displayName, ref errors)` | `null`. Returns false so the caller can stop, because every rule after it dereferences the value |
| `ValueObjectStringRules.ValidateMaxLength(value, maxLength, displayName, ref errors)` | Longer than the limit in UTF-16 code units (`string.Length`). A database may count differently, as Oracle's BYTE semantics do |
| `ValueObjectStringRules.ValidateAsciiAlphanumeric(value, allowedSymbols, displayName, ref errors)` | Anything but ASCII letters and digits, plus the characters in `allowedSymbols` (pass `""` for none). A full-width letter or digit is rejected |
| `ValueObjectStringRules.ValidateAsciiAlphanumeric(value, displayName, ref errors)` | Anything but ASCII letters and digits; no symbols at all |
| `ValueObjectStringRules.ValidateAsciiVisible(value, displayName, ref errors)` | Anything outside the printable ASCII range U+0021 to U+007E: a space, a control character, a full-width character, half-width katakana, an emoji |
| `ValueObjectStringRules.ValidatePattern(value, pattern, displayName, ref errors)` | A value the `Regex` does not match as a whole: the first match has to start at the beginning and reach the end. Write the pattern anchored (`^...$` or `\A...\z`); see below |
| `ValueObjectStringRules.ValidateEmailAddress(value, displayName, ref errors)` | Text that is not shaped like an address: exactly one `@`, a non-empty part on each side, no whitespace. Deliberately not RFC 5322. `MailAddress` is not used either, because it also parses the `Name <a@b>` form |
| `ValueObjectNumberRules.ValidateMaxDigits(value, maxDigits, displayName, ref errors)` | An integer written with more digits than the limit (the sign does not count; zero is one digit) |
| `ValueObjectNumberRules.ValidateRange(value, minimum, maximum, displayName, ref errors)` | A value outside the closed interval; any `IComparable<T>`, so dates work too |
| `ValueObjectDecimalRules.Validate(value, precision, scale, displayName, ref errors)` | More decimal places than `scale`, or more integer digits than `precision - scale`. Never rounds; trailing zeros count toward the scale |

`ValidatePattern` judges by the first match the pattern finds, so write the pattern for the whole value.
Without anchors, an alternation such as `a|ab` rejects `ab`, because its first match is `a`; `^(?:a|ab)$` accepts it.
A match that stops before the end is rejected too, including the one `$` finds just before a trailing line break.
Build the `Regex` once with `[GeneratedRegex]`; there is no overload that takes the pattern as a string.
A timeout declared on the pattern is not caught: the `RegexMatchTimeoutException` comes out of `Create` rather than becoming a validation error.
The default message does not show the pattern; `ValueObjectValidationMessages.PatternMismatch` receives it, so a replacement can describe each pattern in its own words.

## partial extension points

Every generated class offers two ways to customize messages and display names, and the rule is the same across every static class and every generation mode (inline or package-reference).

- **Bulk**: replace a static settable `Func` on the fixed infra at app startup.
  It applies everywhere.
- **Per-type**: branch inside the replacement you installed.
  Every value object message takes the value object's display name as its first argument, every edit model message takes the confirmed-value property name, and `GeneratedDisplayNames.Resolve` takes the member name, so one replacement covers both the "all types" case and the "this type only" case.

```csharp
// Bulk, at startup: localize messages, and stop using descriptions for display names
ValueObjectValidationMessages.ValueRequired = static _ => "値を入力してください。";
EditModelMessages.Required = static (_, displayName) => $"{displayName}は必須です。";
GeneratedDisplayNames.Resolve = static (name, _) => name;   // ignore descriptions; use the member name
```

```csharp
// Per-type display name: branch on the member name the resolver is given.
// nameof keeps the branch compiling against the generated code, so a renamed column is a build error.
GeneratedDisplayNames.Resolve = static (memberName, description) =>
    memberName == nameof(CustomerEntity.Name) ? "Full name" : description ?? memberName;

// Per-type message: branch on that type's own DisplayName, which follows the resolver above.
ValueObjectValidationMessages.MaxLengthExceeded = static (displayName, maxLength, actualLength) =>
    displayName == NameValue.DisplayName
        ? $"A name is at most {maxLength} characters ({actualLength} given)."
        : $"Enter at most {maxLength} characters. (currently {actualLength} characters)";
```

```csharp
public sealed partial class NameValue
{
    // Additional validation (called after the auto-generated validation). The list arrives unallocated;
    // allocate it only when adding the first violation, so a value that passes allocates nothing.
    static partial void OnValidate(string value, ref List<string>? errors)
    {
        if (value.Contains(' '))
        {
            (errors ??= new List<string>()).Add("Whitespace is not allowed.");
        }
    }
}
```

```csharp
// Per-property message tweak: the resolver receives the confirmed-value property name first,
// so a branch can be written with nameof and stops compiling if that property is renamed away.
EditModelMessages.ParseFailed = static (propertyName, displayName, inputValue, typeName) =>
    propertyName == nameof(CustomerEditModel.Age)
        ? $"'{inputValue}' is not a valid age."
        : $"'{inputValue}' cannot be converted to {typeName}.";
```

The replacements live on three static classes.
In package-reference mode, all three ship inside the `QuickER.Runtime` package.

| Static class | Members | First argument |
|---|---|---|
| `ValueObjectValidationMessages` | `MaxLengthExceeded` / `ScaleExceeded` / `PrecisionExceeded` / `ValueRequired` / `DigitsExceeded` / `OutOfRange` / `InvalidCharacters` / `InvalidEmailAddress` / `InputNotConvertible` / `ValueNotDeclared` | The display name |
| `EditModelMessages` | `Required` / `ParseFailed` / `DuplicateValue` / `JoinValueObjectErrors` | The confirmed-value property name, or the list of them, on the first three |
| `GeneratedDisplayNames` | `Resolve` | The member name (it resolves the display name of entities, edit-model properties, and value objects alike) |

The per-type partials are `OnValidate` on a value object, plus `GetDefinedInstance` / `ConvertCustomInput` covered above.
An edit model has the semantic hooks only (`OnValidate`, `OnBeginEdit` / `OnEndEdit` / `OnCancelEdit`, `On{Property}Changing` / `Changed`, and `CollectViewOnlyColumns` for [view-only items](#view-only-items)), since wording and display names are resolved centrally.
An entity has none, for the same reason.

An entity's `DisplayName` is resolved through `GeneratedDisplayNames.Resolve`, which receives the runtime class name and the table description, so branch on the class name there to substitute one (`static (memberName, description) => memberName == nameof(CustomerEntity) ? "Customer" : description ?? memberName;`).
The default resolver prefers the table description, so writing the display name into the diagram is often all it takes.

A value object's display string `DisplayValue` (virtual) can also be overridden.
Value objects implement `IFormattable` as well: `price.ToString("N2")`, and the culture-taking overload, formats the underlying value.
A format specifier in string interpolation, `string.Format`, or a WPF binding's StringFormat reaches the underlying value the same way.
Without a format specifier the result is always `ToString()`, so an override of `ToString()` (a handwritten one, or the Base64 form of binary value objects) also governs unformatted interpolation.
The same applies when the underlying value is not formattable (a string, a byte array, a bool): the format is ignored.
`DisplayValue` is the type's own display form, and `ToString(format)` renders whatever format the caller asks for.

## Extending the generated base classes

Every base the generated code inherits or implements comes in two layers, across entities, edit models, value objects, repository contracts, backend implementations, and mappers.

- **`*Core`**: the fixed runtime, which holds the implementation.
  It is emitted inline by default and ships inside the `QuickER.Runtime*` packages under `--use-runtime-packages`.
- **The plainly named type**: a `partial` that QuickER emits as source, alongside the per-type code, in every output mode (`EntityBase`, `EditModelBase<TSelf>`, `ValueObjectBase<TSelf, TValue>`, `ValueObjectStringBase<TSelf>`, `IValueObject`, `IRepository<TEntity, TKey>`, `SqlServerRepository<TEntity, TKey>`, `MapperBase<TEntity, TEditModel>`, and so on).
  This is the surface you extend.

The three diagrams below show these layers for value objects, for entities, edit models, and mappers, and for repositories.
Each box carries a stereotype.
`<<runtime>>` is a type of the fixed runtime, `<<extension>>` is a plainly named `partial` you can extend, and `<<generated>>` is a type generated for each table or column.
A box without a stereotype is a .NET type.
The arrows come in four kinds.
A solid line ending in a hollow triangle points from a type to the class or interface it inherits, and a dotted line ending in a hollow triangle points from a class to an interface it implements.
A dotted arrow labelled with a type parameter points to that parameter's constraint, and a solid arrow labelled with a name points from a type to the type of its property of that name.
The per-table types are examples for a `customers` table.

Value objects.
A generated value object implements `New` and `ValidateCore` of `IValueObject<TSelf, TValue>` explicitly (`NameValue` implements them for `IValueObject<NameValue, string>`).

<!-- class-diagram: value-objects -->
```mermaid
classDiagram
class IValueObjectCore {
  <<runtime>>
}
class IValueObjectOfSelf["IValueObject#lt;TSelf#gt;"] {
  <<runtime>>
}
class IValueObjectOfSelfValue["IValueObject#lt;TSelf, TValue#gt;"] {
  <<runtime>>
  New(TValue value)$ TSelf
  ValidateCore(TValue value, errors)$
}
class IStringMatchValueObject~TSelf~ {
  <<runtime>>
}
class ValueObjectBaseCore~TSelf, TValue~ {
  <<runtime>>
}
class IValueObject {
  <<extension>>
}
class ValueObjectBase~TSelf, TValue~ {
  <<extension>>
}
class ValueObjectOrderedBase~TSelf, TValue~ {
  <<extension>>
}
class ValueObjectDateTimeBase~TSelf~ {
  <<extension>>
}
class ValueObjectStringBase~TSelf~ {
  <<extension>>
}
class ValueObjectBooleanBase~TSelf~ {
  <<extension>>
}
class ValueObjectBinaryBase~TSelf~ {
  <<extension>>
}
class ValueObjectGuidKeyBase~TSelf~ {
  <<extension>>
}
class NameValue {
  <<generated>>
  New(string value)$ NameValue
  ValidateCore(string value, errors)$
}
IValueObjectCore <|-- IValueObjectOfSelf
IValueObjectOfSelf <|-- IValueObjectOfSelfValue
IValueObjectCore <|-- IValueObject
IValueObjectCore <|.. ValueObjectBaseCore
ValueObjectBaseCore <|-- ValueObjectBase
IValueObject <|.. ValueObjectBase
ValueObjectBase <|-- ValueObjectOrderedBase
ValueObjectOrderedBase <|-- ValueObjectDateTimeBase
ValueObjectBase <|-- ValueObjectStringBase
ValueObjectBase <|-- ValueObjectBooleanBase
ValueObjectBase <|-- ValueObjectBinaryBase
ValueObjectBase <|-- ValueObjectGuidKeyBase
IStringMatchValueObject <|.. ValueObjectStringBase
ValueObjectStringBase <|-- NameValue
IValueObjectOfSelfValue <|.. NameValue
```

Entities, edit models, and mappers.
`CustomerMapper` derives from `MapperBase<CustomerEntity, CustomerEditModel>`, and the `Orders` property of `CustomerEditModel` holds the child rows as an `EditModelCollection<OrderEditModel>`.

<!-- class-diagram: entity-edit-model-mapper -->
```mermaid
classDiagram
class EntityBaseCore {
  <<runtime>>
}
class EntityBase {
  <<extension>>
}
class CustomerEntity {
  <<generated>>
}
class ICustomerColumns {
  <<generated>>
}
class INotifyPropertyChanged
class INotifyDataErrorInfo
class IEditableObject
class EditModelBaseCore {
  <<runtime>>
}
class EditModelBaseCoreOfSelf["EditModelBaseCore#lt;TSelf#gt;"] {
  <<runtime>>
}
class EditModelBase~TSelf~ {
  <<extension>>
}
class IEditModelRepositoryChecks~TRepository~ {
  <<runtime>>
}
class CustomerEditModel {
  <<generated>>
}
class ObservableCollection~T~
class EditModelCollection~T~ {
  <<runtime>>
}
class MapperBaseCore~TEntity, TEditModel~ {
  <<runtime>>
}
class MapperBase~TEntity, TEditModel~ {
  <<extension>>
}
class CustomerMapper {
  <<generated>>
}
EntityBaseCore <|-- EntityBase
EntityBase <|-- CustomerEntity
ICustomerColumns <|.. CustomerEntity
INotifyPropertyChanged <|.. EditModelBaseCore
INotifyDataErrorInfo <|.. EditModelBaseCore
IEditableObject <|.. EditModelBaseCore
EditModelBaseCore <|-- EditModelBaseCoreOfSelf
EditModelBaseCoreOfSelf <|-- EditModelBase
EditModelBase <|-- CustomerEditModel
IEditModelRepositoryChecks <|.. CustomerEditModel
ICustomerColumns <|.. CustomerEditModel
ObservableCollection <|-- EditModelCollection
EditModelBaseCore <.. EditModelCollection : T
EditModelCollection <-- CustomerEditModel : Orders
MapperBaseCore <|-- MapperBase
MapperBase <|-- CustomerMapper
EntityBaseCore <.. MapperBaseCore : TEntity
EditModelBaseCore <.. MapperBaseCore : TEditModel
```

Repositories.
The five implementation bases, one per engine, share no common parent.
In this example `CustomerRepository` is the SQLite one, and `HttpCustomerRemoteRepository` is the HTTP client of the remote surface.

<!-- class-diagram: repositories -->
```mermaid
classDiagram
direction RL
class IRemoteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class IRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class IRemoteRepository~TEntity, TKey~ {
  <<extension>>
}
class IRepository~TEntity, TKey~ {
  <<extension>>
}
class ICustomerRemoteRepository {
  <<generated>>
}
class ICustomerRepository {
  <<generated>>
}
class SqlServerRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class SqliteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class EfCoreRepositoryCore~TEntity, TKey, TContext~ {
  <<runtime>>
}
class InMemoryRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class HttpRemoteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class SqlServerRepository~TEntity, TKey~ {
  <<extension>>
}
class SqliteRepository~TEntity, TKey~ {
  <<extension>>
}
class EfCoreRepository~TEntity, TKey, TContext~ {
  <<extension>>
}
class InMemoryRepository~TEntity, TKey~ {
  <<extension>>
}
class HttpRemoteRepository~TEntity, TKey~ {
  <<extension>>
}
class CustomerRepository {
  <<generated>>
}
class HttpCustomerRemoteRepository {
  <<generated>>
}
IRemoteRepositoryCore <|-- IRepositoryCore
IRemoteRepositoryCore <|-- IRemoteRepository
IRepositoryCore <|-- IRepository
IRemoteRepository <|-- IRepository
IRemoteRepository <|-- ICustomerRemoteRepository
ICustomerRemoteRepository <|-- ICustomerRepository
IRepository <|-- ICustomerRepository
IRepositoryCore <|.. SqlServerRepositoryCore
IRepositoryCore <|.. SqliteRepositoryCore
IRepositoryCore <|.. EfCoreRepositoryCore
IRepositoryCore <|.. InMemoryRepositoryCore
IRemoteRepositoryCore <|.. HttpRemoteRepositoryCore
SqlServerRepositoryCore <|-- SqlServerRepository
SqliteRepositoryCore <|-- SqliteRepository
EfCoreRepositoryCore <|-- EfCoreRepository
InMemoryRepositoryCore <|-- InMemoryRepository
HttpRemoteRepositoryCore <|-- HttpRemoteRepository
SqliteRepository <|-- CustomerRepository
ICustomerRepository <|.. CustomerRepository
HttpRemoteRepository <|-- HttpCustomerRemoteRepository
ICustomerRemoteRepository <|.. HttpCustomerRemoteRepository
```

Because the extension surface is always source, the same `partial` compiles whether the runtime is inlined or referenced as a package.
**Turning `--use-runtime-packages` on or off never makes you rewrite an extension.**
Writing a `partial` against a `*Core` type is the one thing that does not carry over, since those are compiled assembly types in package-reference mode.

The per-type classes at the bottom of each chain (entities, edit models, value objects, mappers, repository implementations) are `sealed`.
Extend one type through its own `partial` class, and every type through the plainly named base; deriving from a generated class is not supported.
`QuickErDbContext` is the exception: it is not sealed, so you can derive from it to add configuration or build a test double.

What each extension surface reaches and what you can add to it:

| Extension surface | Reaches | What you can add | Kind |
|---|---|---|---|
| `EntityBase` | Every entity | Members and interfaces (an added property is not a column) | Class |
| `EditModelBase<TSelf>` | Every edit model | Members and interfaces (can refer to `TSelf`) | Class |
| `ValueObjectBase<TSelf, TValue>` | Every value object | Members (can refer to `Value` and `TSelf`) | Class |
| The class for each value shape (`ValueObjectStringBase<TSelf>` and so on) | The value objects of that shape | Members | Class |
| `IValueObject` | Every value object | Members with a default implementation, and interfaces | Interface (marker) |
| `IRepository<TEntity, TKey>` | Every repository (the full surface) | Members with a default implementation only | Interface |
| `IRemoteRepository<TEntity, TKey>` | Every repository (the remote surface) | Members with a default implementation only | Interface |
| The backend implementation bases (five) | The repositories of that engine only | Shared `protected` helpers and the like | Class |
| `MapperBase<TEntity, TEditModel>` | Every mapper | Members | Class |

### Adding members to every entity or edit model

Put the file in the same namespace as the generated types (`{RootNamespace}.Entities` in split output; the entity extension surface lands in the domain layer and the edit model one in the presentation layer under `--layered-output`).

```csharp
public interface IAuditable
{
    string AuditLabel { get; }
}

// Reaches every generated entity in the diagram.
public partial class EntityBase : IAuditable
{
    public string DescribeRow() => $"{GetType().Name}/{RowState}";

    string IAuditable.AuditLabel => $"{DisplayName} ({RowState})";
}
```

`EditModelBase<TSelf>` works the same way and additionally sees the concrete type through `TSelf`.
Repeat the type parameter list on your part (`public abstract partial class EditModelBase<TSelf>`); constraints may be omitted, because the generated part already declares them.

The edit model surface is the generic layer alone.
The non-generic plumbing underneath it is typed as the runtime base, so a reference it hands back does not see a member you added, the untyped `ParentModel` for one, and reaching it needs a cast to the concrete edit model.
Concrete edit models generate a typed `ParentModel` that hides the untyped one wherever the type of the parent that owns the row in graph save is unambiguous (see [Children the graph save does not follow](#children-the-graph-save-does-not-follow)), so this comes up mainly in code written against the base.

A read-write instance property added to the `EntityBase` partial is **not a column** for the QuickER repositories, the in-memory store, and the value comparisons.
A property is a column only when it carries `[Column]`, which the generator puts on every generated column property.
An added property therefore stays out of the SQL statements, out of `HasSameValues`, and out of the column copy the in-memory store makes.
A `Query()` predicate that references one fails on the SQL dialect backends with `NotSupportedException` rather than emitting a column that does not exist; the in-memory backend evaluates the predicate as ordinary C#.

Two paths look at the public properties themselves and need their own opt-out.
The JSON path (`ToJson`, `Clone`, and the remote transfer) is kept out with `[JsonIgnore]`.
EF Core maps every public read-write property including inherited ones, so under `GenerateEfCoreRepositories` an added property needs `[NotMapped]`.

To make an added property a column, give it the standard `[Column("<an existing column>")]`.
That is the opt-in, and the name has to be a column the table really has but **no generated property already maps**.
Naming a column a generated property covers puts the same column into the statements twice and fails at the database.

### Adding a member or an interface to every value object

`IValueObject` is the marker every value object implements, so it is the single place that reaches all of them regardless of value shape.

```csharp
// Injecting an interface with a default implementation means no value object writes anything itself.
public partial interface IValueObject : IAuditable
{
    string IAuditable.AuditLabel => $"{DisplayValue}";
}

// Extension methods on the marker reach all of them for the same reason.
public static class ValueObjectExtensions
{
    public static bool IsBlank(this IValueObject value) => value.UnderlyingValue is null or "";
}
```

`ValueObjectBase<TSelf, TValue>` is the class-side counterpart.
Every value object derives from it whatever its value shape, so a member added there reaches all of them, and unlike the marker it can see `Value` and `TSelf`.
Repeat the type parameter list on your part (`public partial class ValueObjectBase<TSelf, TValue>`); constraints may be omitted, because the generated part already declares them.

To reach one shape only, every string value object say, put the member on that shape's class instead (`public abstract partial class ValueObjectStringBase<TSelf> { … }`).
Those classes are generated as well, and each of them is a `partial` you may extend.

The two surfaces play different roles.
The class root `ValueObjectBase<TSelf, TValue>` is where members normally go: it is typed, and a variable of a concrete type such as `NameValue` sees it directly.
The `IValueObject` partial suits two things.
One is a default implementation that individual value objects may override with an explicit implementation, for code that handles value objects through the `IValueObject` type; the `IAuditable` example above is exactly that shape.
The other is making every value object implement an interface you use in a constraint or a DI registration.
A default interface implementation is only callable through a variable of the interface type, and a `NameValue` variable does not see it, so put anything you want to call from the concrete type on the class root.

**The generic contracts `IValueObject<TSelf>` and `IValueObject<TSelf, TValue>` are not extension surfaces**, and neither is `IStringMatchValueObject<TSelf>`.
The first two are the static-factory contract; the third is how each engine's query translator recognises the substring match of a string value object.
All three live in the runtime, so a `partial` written against them is a `partial` against a package type in package-reference mode.
Extend the non-generic `IValueObject` marker or the generated classes instead.

### Adding a member to every repository (the contract side)

`IRepository<TEntity, TKey>` is the full-featured surface every generated `I{Entity}Repository` inherits, and `IRemoteRepository<TEntity, TKey>` is the remote surface, limited to operations that cross a network boundary.
Both are extension surfaces, so a member with a default implementation added there is callable through any repository reference you resolve from DI.
That holds whatever the entity, and whatever the backend behind it: the QuickER engines, EF Core, in-memory, or the HTTP client.

```csharp
// Reaches every repository in the diagram.
public partial interface IRepository<TEntity, TKey>
{
    async Task<TEntity> GetRequiredAsync(TKey id, CancellationToken cancellationToken = default) =>
        await GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"{typeof(TEntity).Name} '{id}' was not found.");
}
```

```csharp
ICustomerRepository customers = provider.GetRequiredService<ICustomerRepository>();
var customer = await customers.GetRequiredAsync(1);
```

**Only members that carry a default implementation may be added.**
A member without a body breaks every generated repository implementing that interface, because QuickER does not generate an implementation for it.

Default implementations dispatch virtually, so they keep working when a repository is wrapped in a decorator.
The `GetByIdAsync` call inside `GetRequiredAsync` above is an interface call on `this` and lands on whatever the decorator supplies.

`IRepository<TEntity, TKey>` also inherits the remote surface `IRemoteRepository<TEntity, TKey>`.
A member added to the remote surface is visible through the full-featured one as well, and additionally through code that depends on `I{Entity}RemoteRepository` alone, the HTTP client implementations included.
Put members that need expression-tree queries or raw SQL on the full-featured surface, and members that only need CRUD and save on the remote one.

### Adding a member to a backend repository base (the implementation side)

The per-backend repository bases are extension surfaces too: `SqlServerRepository<TEntity, TKey>`, `SqliteRepository<TEntity, TKey>`, `EfCoreRepository<TEntity, TKey, TContext>`, `InMemoryRepository<TEntity, TKey>`, and `HttpRemoteRepository<TEntity, TKey>`.
They are five independent branches with no shared parent, since their implementations differ all the way down.
A member added to one therefore reaches only that engine's repositories, and a solution using several engines adds it once per engine it uses.

What fits here is a `protected` helper shared by the handwritten `partial` of each `{Entity}Repository`, such as the manual implementations of named queries.
It removes the duplication without widening the surface callers see.

```csharp
public abstract partial class SqlServerRepository<TEntity, TKey>
{
    /// <summary>Boilerplate the manual query implementations share (called from each {Entity}Repository partial).</summary>
    protected Task<int?> CountBySqlAsync(string sql, object? parameters = null) =>
        ExecuteScalarSqlAsync<int?>(sql, parameters);
}
```

### Adding a member to every mapper

`MapperBase<TEntity, TEditModel>` is the base of every generated `{Entity}Mapper`, and an extension surface as well.
Repeat the type parameter list on your part (`public partial class MapperBase<TEntity, TEditModel>`); constraints may be omitted, because the generated part already declares them.

### Which surfaces have an interface, and which do not

Among the extension surfaces, only the repository contracts (`IRepository` / `IRemoteRepository`) and the value object marker (`IValueObject`) are interfaces.
Repositories are reached through an interface to begin with, and value objects need one non-generic type to gather an open generic root (`ValueObjectBase<TSelf, TValue>`) under.
Entities, edit models, and mappers are single implementations held as concrete classes, so QuickER declares no interface for them; extend the class `partial` instead.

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
  EF Core writes every column on save, so its raw SQL entity query requires the excluded columns instead of leaving them unread (see [EF Core mode](#ef-core-mode-generateefcorerepositories)).
- **The remote services do not carry them as values**, whatever the repository behind the server reads.
  The server returns entities with the excluded columns not fetched, and the client sends them that way on an update; a blob travels through the [binary transfer endpoints](#binary-transfer-endpoints-stream-accessors-for-unbounded-binary-columns) only.
  An EF Core repository behind the server, which writes every column of an update on its own, leaves the excluded columns of an updated row as they are stored while it serves a remote request, so an update sent without them keeps the stored blobs.
  An insert writes the values that were sent.
  A named-query projection that references an excluded column still carries its value, because a projection is not an entity.
- The in-memory repository (`GenerateInMemoryRepositories`) has parity with a real DB, that is, the same exclusion behavior.
- **Bidirectional sync leaves them out too**, and copies them separately when asked to: see [Unbounded binary columns](#unbounded-binary-columns) under the sync support.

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
  Enabling remote services (`--generate-remote-services`) lets them transfer over HTTP (see "Binary transfer endpoints" below).

Choosing between it and `WithUnboundedBinary()`:

| | `WithUnboundedBinary()` | Stream accessor |
|---|---|---|
| Unit | Entity shape (multiple columns, multiple rows, no Include) | Read/write of a single column |
| Memory | Moderate (bulk `byte[]`) | **Bounded**: constant regardless of blob size (O(chunks)) |
| Use case | You temporarily want an entity including the excluded columns | Transfer a huge blob between the DB and a file or stream |
| Write | Not possible (fetch only; update with raw SQL) | Can write per column with `Write{Column}Async` |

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
Generation refuses single-precision `real` and `float(1)` to `float(24)` columns in a multi-target build.
They are `float` on SQL Server, but SQLite's `REAL` is a double-precision `double`.
Use `float(53)` (`FLOAT` in a SQLite diagram) for a multi-target build.
SQLite-only type names such as `BLOB`, `BOOLEAN`, `INTEGER`, and `DOUBLE` are refused too, because they aren't SQL Server types.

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

Keeping the mirror in step is a job you can write yourself against these two repositories, or hand to [Bidirectional sync support](#bidirectional-sync-support---generate-sync-support), which generates it.

## Bidirectional sync support (--generate-sync-support)

The multi-target build above gives a local copy a place to mirror the server's version.
`--generate-sync-support` generates the machinery that actually keeps the two in step, with the server as the source of truth (`GenerateSyncSupport` in quicker.json, or the "Generate bidirectional sync support" checkbox in the GUI, shown once both target databases are selected).

It has three prerequisites, and generation fails with an error when one is missing.

- Exactly the two dialects `sqlserver` (the server) and `sqlite` (the local database)
- The QuickER Repository implementations
- At least one table that can sync at all, meaning one a repository contract is generated for, with a single primary-key column

**Every such table takes part, and what the `rowversion` column decides is not membership but the mode.**
A table with the column syncs incrementally under version guards, which is the default story this section tells.
A table without one takes part only in [last-write-wins runs](#versionless-tables-and-last-write-wins-syncmodelastwritewins).
The tables picked up are listed in an Info diagnostic at generation time, in foreign-key order, with the versionless ones named as such.
What the column means on each of the two sides is described under [Row version columns in a multi-target build](#row-version-columns-in-a-multi-target-build); this section is about the machinery built on top of it.

**A table whose name is schema-qualified (contains a `.`) is left out and named in a Warning.**
On SQLite such a table belongs to another database, where the triggers that record its changes cannot be put.
A table the diagram marks "Exclude from sync" is left out too and named in an Info diagnostic (see [Excluding tables from sync](#excluding-tables-from-sync)).
When no table is left to sync, generation fails with the error above.
A primary key of a fixed-length string type (`nchar` / `char`) is named in a Warning that recommends a variable-length type (see [Known limitations](#known-limitations)).

### Overview

What sits on the local and server sides, and what flows between them (see [What it puts where](#what-it-puts-where) for details):

```mermaid
flowchart LR
  app["Application (repositories, raw SQL)"]
  subgraph loc["Local (SQLite)"]
    rows["Rows of the synced tables"]
    trg["Triggers on the synced tables"]
    st["State tables: quicker_sync_state, quicker_sync_row (row states), quicker_sync_table (resume points)"]
  end
  eng["Sync engine"]
  subgraph srv["Server (SQL Server): no extra schema"]
    sv["Synced tables"]
  end
  app -->|writes| rows
  rows -->|every write fires| trg
  trg -->|records the change| st
  st -->|unsent changes| eng
  eng -->|upload| sv
  sv -->|download| eng
  eng -->|"applies the server rows (not recorded)"| rows
  eng -->|row states and resume points| st
```

One `SyncAsync` run goes like this (see [Wiring it up](#wiring-it-up) and [Conflicts](#conflicts) for details, and [Large downloads](#large-downloads) for a download applied a chunk at a time):

```mermaid
flowchart TD
  up["1. Upload (inserts and updates from parent tables, deletes from child tables, in rounds)"]
  fetch["2. Fetch (one change ceiling shared by the tables)"]
  subgraph apply["3. Apply in one local transaction"]
    direction TB
    prop["Delete propagation in every table (with PropagateDeletes)"] --> write["Write the server rows"] --> fk["Check the foreign keys"] --> anchor["Save each table's resume point"]
  end
  blob["4. Copy the unbounded binary columns (only when the run carries them)"]
  up --> fetch --> apply --> blob
```

### What it puts where

The server gets no extra schema at all.
The local database gets three state tables and the triggers on the synced tables, put in place the first time a connection opens through the connection factory the registration wraps (see [How local edits are captured](#how-local-edits-are-captured)).

| Object | What it holds |
|---|---|
| `quicker_sync_state` | One row: the format version, an id of this database, the flag the engine sets while it applies, and the counter that numbers the changes |
| `quicker_sync_row` | One row for each row with a state: whether it holds an unsent change and whether that change is a delete, the unbounded binary columns it wrote, its change number, the server version it was last in step with, whether the server knows the row, and the unbounded binary columns it still has to copy down from the server, with the server key it copies them from when the row moved to another key |
| `quicker_sync_table` | One row for each synced table: its resume point |
| Triggers | On each synced table, one for inserts, one for updates, one for deletes, and one more for each excluded unbounded binary column, which record the change in `quicker_sync_row` |

QuickER's schema import and diff sync on SQLite leave out the tables whose names start with `quicker_sync_`: they are not imported into the diagram and never show up as tables to drop (see [What the import looks at](database.md#what-the-import-looks-at)).
`quicker_sync_` is a reserved prefix, so do not use it for the names of your own tables.

**The resume point is stored per table, not derived from the local rows.**
Both a sync and a refresh write it, in the same transaction as the rows they apply.
It never moves past a row the apply held back, so that row comes down again on the next fetch.

The upper bound of a fetch is `MIN_ACTIVE_ROWVERSION()`, taken once per fetch and shared by every table of the run.
A row committed later can carry a lower version than one committed earlier, so reading up to "the current maximum" would step over rows that are still uncommitted and never come back for them.

### Wiring it up

```csharp
services.AddGeneratedSqlServerRepositories(serviceKey: "server", sqlServerConn);
services.AddGeneratedSqliteRepositories(serviceKey: "local", sqliteConn);
services.AddGeneratedSyncSupport(serverServiceKey: "server", localServiceKey: "local");

// The local repositories are used as before; the triggers record what they write to the synced tables
var local = provider.GetRequiredKeyedService<ICustomerRepository>("local");

using var scope = provider.CreateScope();
var result = await scope.ServiceProvider.GetRequiredService<SyncEngine>().SyncAsync(cancellationToken: ct);

if (result.HasConflicts)
{
    foreach (var conflict in result.Conflicts)
    {
        // conflict carries the table, the key, the operation, the reason, and both sides' rows
    }
}
```

The registration comes in two halves, and which server half you combine with the local one is the only thing that decides how the server is reached.

| Call | What it registers |
|---|---|
| `AddGeneratedSyncEngine(localServiceKey, excludeFromSync)` | The local half: it wraps the local connection factory so that every connection that opens checks the triggers and the state tables and puts them in place if missing, and registers the engine over the per-table descriptors |
| `AddGeneratedDirectSyncSources(serverServiceKey)` | The server half over a database connection this process holds |
| `AddGeneratedHttpSyncSources(baseAddress)` / `(httpClientFactory)` | The server half over HTTP (see below) |
| `AddGeneratedSyncSupport(serverServiceKey, localServiceKey, excludeFromSync)` | The two halves above for the all-direct setup, the common case when both databases are reachable from the same process |

**Register the local repositories before `AddGeneratedSyncEngine`.**
It replaces the last registration of the local connection factory under that key with the wrapped one, keeping the way the original registration builds it and its lifetime.
Without a local connection factory registered, it throws at registration, naming the key.
A connection factory registered again after it is refused with `InvalidOperationException` when the engine is resolved, because its connections would open without the check and the local changes would go unrecorded.
`excludeFromSync` names the entity types this registration leaves out on top of the tables the diagram excludes (see [Excluding tables from sync](#excluding-tables-from-sync)).

Every key argument accepts `null`, which means the ordinary non-keyed registration rather than a key whose value is null.
A keyed registration cannot be made with a null key, so the two never collide.
Registering the local half without a server half is not a silent failure: resolving the engine then fails on the missing source.

A run uploads first and downloads second, and visits tables in foreign-key order, parents first when rows are written and children first when rows are deleted.
`SyncOptions` is what you turn.

| Option | Default | Meaning |
|---|---|---|
| `Mode` | `Versioned` | The run's semantics. The default syncs the versioned tables incrementally under version guards and leaves the versionless ones alone; `LastWriteWins` is [last-write-wins](#versionless-tables-and-last-write-wins-syncmodelastwritewins) |
| `ExcludedEntityTypes` | empty | Entity types this run leaves out. Recording continues, and the next run that covers them sends what accumulated (excluding a table for good is the diagram's "Exclude from sync" mark, or `excludeFromSync` for one setup, both of which also stop the recording). A type the engine does not synchronize is rejected with `ArgumentException` |
| `DownloadBatchSize` | 500 | How many rows one request to the server fetches |
| `DownloadRowLimit` | 300,000 | How many rows one fetch may bring down while the run's tables hold unsent changes. Above it the run applies nothing and throws `SyncDownloadTooLargeException` (see [Large downloads](#large-downloads)) |
| `PropagateDeletes` | `true` | Whether to delete local rows whose key no longer exists on the server. The check compares the full key set, which costs a key-only pass over each server table for every fetch and apply; turn it off and run it on a slower schedule when the tables are large. A row with an unsent change is spared, and so is a row a local row refers to, as described below. The triggers record a write to a synced table whichever entry point makes it, so rows the local database is meant to keep to itself belong in a table the diagram excludes from sync |
| `ConflictPolicy` | `Collect` | How a local change that collides with the server is treated (see [Conflicts](#conflicts)) |
| `IncludeUnboundedBinary` | `false` | Whether to carry the unbounded binary columns the row transfer leaves out (see [Unbounded binary columns](#unbounded-binary-columns)). Nothing changes for a build without such columns |

`SyncResult` reports what the run did.

| Member | Meaning |
|---|---|
| `Uploaded` | Local changes that reached the server |
| `Downloaded` | Server rows applied locally |
| `DeletedLocally` | Local rows removed because the server no longer has that key |
| `Discarded` | Changes dropped without being sent: a change with nothing left to send, a change `ServerWins` discards, or a change marked to be discarded |
| `Conflicts` / `HasConflicts` | The local changes that could not be sent; they stay unsent |
| `Truncations` / `HasTruncations` | The server rows the download held back instead of writing them: a row whose parent is missing, a row whose unique value cannot be placed, or a row whose key holds a row this device created that the server does not know yet (see [Conflicts](#conflicts)) |
| `LocalRowChanges` | The local rows whose changes the run discarded, each with the reason (below) |

**`LocalRowChanges` names the local rows whose changes a run discarded.**
The count in `Discarded` says how many changes were dropped, not which rows, and those rows are changed without a server change coming down for them.
Each row is listed once per reason, as a `SyncLocalRowChange` (table, key in its text form, reason), and the count in `Discarded` includes them.

| `SyncLocalRowChangeReason` | What the run did |
|---|---|
| `DiscardedByServerWins` | The run discarded the row's unsent change and put the server's content back (or left the row to delete propagation when the server no longer has it). This covers a `ServerWins` run, a row marked by the [discard calls](#listing-and-discarding-unsent-changes), and a `ServerWins` decision carried over from an earlier run (see [Conflicts](#conflicts)) |

Only `SyncAsync` fills it; `UploadAsync` and `DownloadAsync` return counts only, without the list.
A `SyncAsync` that throws has still done what it did up to that point, and hands the rows it had changed on in the exception's `Data`, under `SyncEngine.LocalRowChangesDataKey`, as an `IReadOnlyList<SyncLocalRowChange>`; the exception's type is the same as without it.

**A row is settled the moment the server takes it**, one row at a time rather than all of them at the end of the run.
The version the server wrote back becomes the row's base version, and the local row's version column takes the server's version on the spot.
The row stops being unsent only when its change number is still the one read before it was sent, so a change the application wrote while the row was on its way stays unsent.
An upload interrupted part way keeps the rows it had settled; a row the server took that the run did not settle yet stays unsent, and the next run sends it again under its old base version (see [Known limitations](#known-limitations)).

**Delete propagation spares the rows that still hold an unsent change.**
A row with an unsent change is left alone, including one this same run has just reported as a conflict.
That is what keeps `Collect` from resolving a "the server no longer has this row" conflict in the server's favour by deleting the row.
Once the change is settled, whether uploaded or discarded, delete propagation treats the row like any other.
The triggers record every write to a synced table, whichever entry point makes it, so the protection covers rows written by raw SQL as well.

**Delete propagation removes only the rows nothing local refers to.**
A row missing from the server stays while a local row points at it.
The referring row can be a row of the same table or of another table, synchronized or not.
A row kept this way keeps its own parents in turn, and goes on a later run, once nothing refers to it any more.
A chain of parents and children in one table that the server deleted together goes in one run.
The propagation runs inside the apply transaction, in every table, before the server rows are written.
A row the server deleted is then gone before the server's rows go in, so a row the server recreated under another key with the same unique value does not collide with the old one here.

**The upload reorders what the foreign keys and the unique constraints need.**
Inserts and updates go parents first and deletes children first, table by table.
Within a table the rows go in the order of their changes, which is not parent first in a table that refers to itself.
The upload therefore goes in rounds.
A write the server refuses for a foreign key or a unique value is sent again in the next round, as long as some write of the round before went through, in any table and at any stage.
That write may be what freed the way, such as an update that gives up the unique value an earlier row takes, or the move of the last child of a row whose delete was refused.
A run where nothing is refused has one round.
Only what is still refused when no write goes through any more is reported (or, in a last-write-wins `ServerWins` run, settled).

Sending one change has three outcomes, not two, and `Uploaded` / `Discarded` / `Conflicts` are exactly those three: sent, nothing to send, refused.
Folding the middle one into either of the others would report a change as delivered when nothing crossed the wire.
`Uploaded` and `Discarded` count rows, since a row edited several times offline is one unsent row holding its latest content.

### Excluding tables from sync

**The way to keep a table out of sync is the diagram's "Exclude from sync" mark** (see [Editing properties](er-editor.md#editing-properties)).
A marked table is left out of the sync support of every build generated from the diagram, and an Info diagnostic names it at generation time.
It is still generated as an ordinary table, and DDL generation and schema sync create it the same as an unmarked one.
It gets no descriptor, so no run uploads it, downloads it, propagates deletes into it, or rebuilds it in a refresh.
It gets no triggers either, so none of its writes are recorded, whichever repository makes them.
A graph save through it still records the synced rows the save cascades into, such as a child added under a marked parent, because the child's table has its triggers.
Its local rows still count when they refer to a synced table: a refresh that would remove the rows they refer to is refused (see [Rebuilding the local database](#rebuilding-the-local-database-refreshasync)).
A synced table that refers to a marked table with a foreign key the database enforces is named in a Warning: the parent rows do not travel, so each device and the server have to hold them by other means.

**Marking a table that synced before cleans up after it.**
The first connection that opens through the wrapped connection factory drops the triggers whose names start with `quicker_sync_trg_` from the marked tables, together with the row states and resume points recorded for them, so their unsent changes go too.
Triggers of your own on those tables stay.
Once the cleanup is done, later connections take the fast path as before.

**`excludeFromSync` leaves a table out of one setup without changing the diagram.**
Use it when one of several applications that share the generated code keeps a table to itself while the others synchronize it.

```csharp
services.AddGeneratedSyncSupport("server", "local", excludeFromSync: [typeof(LocalCacheEntity)]);
```

A table excluded this way is left out of the runs and gets no triggers, the same as a marked one.
The difference is that triggers an earlier registration put on it stay, because another setup may still synchronize the table.
They keep recording its writes, and those changes are never sent.
They count nowhere else: the download row limit and a refresh count the unsent changes of the tables in scope only, and the pending list and the discard methods cover the engine's tables only.
To stop the recording, drop those triggers (see [How local edits are captured](#how-local-edits-are-captured)).
A type that is not a synchronized entity type, a type the diagram already excludes, and an exclusion that leaves no table at all are rejected at registration with `ArgumentException` rather than discovered at the first run.
`SyncOptions.ExcludedEntityTypes` sits at a different altitude: it takes a table out of one run, while the triggers keep recording and the next covering run sends the backlog.

### Reaching the server over HTTP

Combining `--generate-sync-support` with [`--generate-remote-services`](#remote-services---generate-remote-services) adds a client that reaches the server over HTTP instead of a database connection.
Swapping one for the other is a change of one registration line and of nothing else, because the engine resolves the same `ISyncServerSource<TEntity, TKey>` either way.

```csharp
// Client: the local half is the same as with a DB connection; only the server half speaks HTTP
services.AddGeneratedSqliteRepositories(serviceKey: "local", sqliteConn);
services.AddGeneratedHttpSyncSources("https://example.com/quicker");   // or an HttpClient factory
services.AddGeneratedSyncEngine(localServiceKey: "local");

// Server: the ordinary repositories, the sources the endpoints answer from, and the endpoint group
services.AddGeneratedSqlServerRepositories(sqlServerConn);
services.AddGeneratedDirectSyncSources(serverServiceKey: null);
app.MapGeneratedRemoteEndpoints(RemoteAccess.RequireAuthorization);
```

Nothing on the client's server side has a key here, unlike the `"server"` repositories of the direct setup: the client registers only the sync sources, which have no keyed form, because a container holds one engine.
A client that also works against the server through the remote repositories registers those under `"server"`, as [Switching the backend in a desktop app](#switching-the-backend-in-a-desktop-app) shows.

Four endpoints join the existing group under `POST {prefix}/{entity}/…`: `SyncCeiling`, `SyncChanges`, and `SyncKeys`, plus `SyncPage`, which is mapped only for versionless tables and serves their key-ordered scan.
They are a thin remoting of the differential source, where each handler resolves `ISyncServerSource<,>` from DI and calls it, so the meaning lives in one implementation that both transports share.
`MapGeneratedRemoteEndpoints` checks that registration for every synchronized table while it maps them.
A server that forgot `AddGeneratedDirectSyncSources` therefore fails at startup naming the sources it lacks, rather than starting, answering every CRUD call, and failing only when a client first syncs.
Being group members, they are covered by the `RemoteAccess.RequireAuthorization` chosen at mapping time, and by any policy added to the group afterwards.
Uploads add nothing new: they go through the ordinary CRUD and save endpoints, which already carry `ConcurrencyMode` and already turn a version conflict into a 409.

The server keeps no per-client state.
The resume point travels as the request's anchor and the upper bound as its ceiling.
The flip side is that the bound is the caller's value, so the guarantee behind the resume point holds only as long as you send back the ceiling `SyncCeiling` returned for that same fetch.
A hand-made larger ceiling permanently skips the rows of transactions running below it.
A batch size of zero or less is refused with 400, and there is no upper limit, because what stops a client from asking for everything is the group's authorization.

The sync requests and the blob copies follow the same HttpClient settings as every other request of the generated client, so HTTP/2 set up as described under [Using HTTP/2](#using-http2) applies to them too.

A failed run reports the failure as the transport raised it, never a `WriteOutcomeUnknownException`: when a write's answer was lost, the engine keeps the change unsent and reports the inner failure, so `RemoteConnectivity.IsUnreachable` tells whether the server could not be reached.
Running the sync again after any failure does not write a change twice: the change stays unsent and is sent again by the same rules as any other, so a change the server had already taken is reported or settled as described under [Conflicts](#conflicts).

### How local edits are captured

**Triggers on the synced tables record every local write.**
The change tracking (the triggers `AddGeneratedSyncEngine` puts on the synced tables, described in [What it puts where](#what-it-puts-where)) records a write whichever entry point makes it: the repository's direct writes, graph saves, `BulkInsertAsync`, the streaming accessors, and raw SQL, `ExecuteSqlAsync` and `Query().ExecuteDeleteAsync` included.
A row changed any of these ways reaches the server on the next run.

**The record commits and rolls back with the write.**
A trigger runs inside the statement that makes the write, so the record is part of the same transaction.
A write that fails leaves no record behind.

A graph save records as deletes only the rows it removed from the database.
The DELETE of a new child the save never wrote touches no row, so no trigger fires for it.

An update that changes the primary key records both keys: the row under its new key, and a delete under the old key.
The new key names every excluded unbounded binary column, so the row's blobs go with it, except the columns the old key still had to copy down from the server and this device had not written since: those move to the new key as still owed, with the key to copy them from (see [Unbounded binary columns](#unbounded-binary-columns)).

One write is not recorded: the delete of another row that a `REPLACE` (`INSERT OR REPLACE`, `UPDATE OR REPLACE`) removes for a unique constraint.
SQLite fires no delete trigger for that row while `recursive_triggers` is off, as it is by default.

**The triggers are put in place when a connection from the wrapped connection factory opens.**
`AddGeneratedSyncEngine` wraps the local connection factory, and every connection it hands out checks the triggers as it opens, putting them in place when they are missing; when they are already there, the check is one quick read.
A connection opened another way, through an `ISqlExecutor` of your own or outside the generated code, does not check, though its writes are recorded as long as the triggers are there.
An engine put together by hand calls `SyncLocalTracking.Ensure` before its first run.

A table created through a wrapped connection and written on that same connection is not recorded: its triggers are put in place when the next connection opens, and its writes are recorded from that connection on.
In the same way, after a synced table is recreated, writes made from outside before a wrapped connection opens again are not recorded.

**The apply does not run local save hooks.**
The engine writes the server's rows without going through the repositories, so no local save hook runs for a row a sync brings down.
Do what those rows need after the sync.

**Triggers of your own on a synced table also fire for the engine's writes.**
A trigger that writes to a synced table, or changes the row it fires for, does so while the engine writes the rows a sync or a refresh brings down and the rows `SyncLocalTracking.WriteUntrackedAsync` writes.
Those writes are not recorded, so what such a trigger writes then stays on this device and never reaches the server.
The engine sets the column `applying` of the state table `quicker_sync_state` to 1 for the length of those writes, and every other write sees 0.
The column is a stable contract for your triggers: a trigger that should react only to the application's writes checks it in `WHEN`.

```sql
CREATE TRIGGER items_audit AFTER UPDATE ON items
WHEN (SELECT applying FROM quicker_sync_state) = 0
BEGIN
    INSERT INTO item_audit (item_id, changed_at) VALUES (NEW.id, CURRENT_TIMESTAMP);
END;
```

The check that runs as a connection opens replaces only triggers whose names start with `quicker_sync_trg_`, so your own triggers stay in place.

**A table the diagram excludes from sync gets no triggers, and loses the ones an earlier generation left.**
Each connection that opens checks for triggers named `quicker_sync_trg_…` on those tables and for row states recorded for them, and drops them (see [Excluding tables from sync](#excluding-tables-from-sync)).

**A table excluded where the engine is put together gets no triggers.**
A table named in the `excludeFromSync` argument of `AddGeneratedSyncEngine` is not tracked.
Triggers an earlier registration put on it stay, and they keep recording, but no run reads what they record, and neither the [list of unsent changes](#listing-and-discarding-unsent-changes) nor the discard methods show it.
To stop them, drop them with `DROP TRIGGER`; their names start with `quicker_sync_trg_`.

**Renaming a synced table calls for a refresh.**
The triggers move to the table under its new name, but what was recorded stays under the old name.
This holds for a rename that changes only the letter case too.
The unsent changes recorded under the old name are neither listed nor sent, and until the refresh, each sync writes the server's rows over those rows and its delete propagation removes the unsent inserts, without reporting a conflict.
After renaming a synced table, run a [refresh](#rebuilding-the-local-database-refreshasync) once.

### Writing without recording it

**`SyncLocalTracking.WriteUntrackedAsync` writes to the synced tables without the change tracking recording it.**
It takes an open connection outside any transaction and runs everything in one transaction on it: it sets the flag the triggers check, runs `write`, clears the flag, and commits.
What `write` writes is not an unsent change, and what was recorded before (the unsent rows and their change numbers) stays as it is.

```csharp
// localConnectionFactory: the local database's ISqlConnectionFactory, resolved from DI
await using var connection = new SqliteLocalRowStore(localConnectionFactory).CreateDedicatedConnection();
await connection.OpenAsync(ct);

await SyncLocalTracking.WriteUntrackedAsync(
    connection,
    async (c, token) =>
    {
        await using var command = c.CreateCommand();
        command.CommandText = "UPDATE notes SET body = 'imported' WHERE id = 1";
        await command.ExecuteNonQueryAsync(token);
    },
    ct);
```

No other connection ever sees the flag set.
Until the commit, its reads see the database as it was, without waiting, and its writes wait for the commit (as long as their busy timeout allows) and are then recorded as usual.

When `write` throws or is cancelled, or the commit fails, the transaction is rolled back before the exception leaves, so nothing it wrote stays.
A pooled connection may be passed, but a connection from `ILocalRowStore.CreateDedicatedConnection` (not pooled) is the safer choice: should the rollback itself fail, closing that connection releases the write lock.

Inside `write`:

- Write only through the given connection, with SQL or with an `ILocalRowStore`.
  A generated repository or an `ISqlExecutor` opens a connection of its own, and its write waits for the lock this transaction holds until its busy timeout runs out, then fails.
- Do not begin, commit, or roll back a transaction (a savepoint started and ended with SQL is fine).
- Do not close the connection.
- Do not call `WriteUntrackedAsync` again, and do not run a sync.

Foreign keys are checked as the connection is set to check them.

`WriteUntrackedAsync` throws `InvalidOperationException` when the connection is not open or is already inside a transaction (nothing has been changed), when the change tracking is not set up in the database, or when `write` closed the connection (nothing has been committed).

A row written this way whose key the server does not have is removed by the next run that propagates deletes.
A row written this way that the server also holds has no row state until the first sync or refresh gives it one (see [Known limitations](#known-limitations)).

### Writing while a run is in flight

The application can keep writing to the local database while a sync run is in flight, for example a screen that stays editable while the sync runs in the background.
The engine keeps no write lock of its own in the process.
Writes wait on SQLite's file lock and on each connection's busy timeout, which the generated connection factory sets every time a connection opens.

**The engine holds the write lock only inside its transactions.**
It takes the lock for the apply (one transaction when a download is applied in one go), for the settling of each sent row, for the copy of each row's blobs, and for marking discarded rows.
Between those transactions it holds no lock, so while the run waits for the server, other writes do not wait.

A write that arrives during one of these transactions waits for it to end.
Applying a download in one go holds the lock for a time proportional to the rows it brings down.
A larger download without unsent changes is applied a chunk at a time, and a write then waits for about one chunk's transaction (see [Large downloads](#large-downloads)).

**A row the application writes during a run stays unsent.**
The engine tells such a write apart by the row's change number.
An edit made while the row is being sent is not lost, and a row created or edited between the fetch and the apply keeps its local content and is not removed by delete propagation.

**Runs over the same database go one at a time within the process.**
`SyncAsync`, `RefreshAsync`, `UploadAsync`, `DownloadAsync`, and the discard methods take a lock per database file, and the one that arrives later waits.
Listing unsent changes does not wait for a run (see [Listing and discarding unsent changes](#listing-and-discarding-unsent-changes)).
Runs in another process are not lined up with these (see [Known limitations](#known-limitations)).

**Do not start a sync from inside a save hook.**
The save holds the write lock while its hooks run, so the sync's first write waits for that lock until the connection's busy timeout runs out, then fails and leaves nothing behind.
The generated connection factory takes the busy timeout from the connection string's `Default Timeout`, 30 seconds unless you set it.
Start the sync after the save returns.

A read-only connection from the wrapped connection factory opens as long as the change tracking is in place.
The one exception is a database in which a committed write left the flag the triggers check set, since clearing it takes a write.

An entity read before a download and saved after it is covered in [Saving an entity read before a download](#saving-an-entity-read-before-a-download).

### Unbounded binary columns

Combining `--generate-sync-support` with [`--exclude-unbounded-binary-columns`](#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns) is allowed, and the excluded columns of a synchronized table are named in an Info diagnostic at generation time.
They need saying, because the row a run reads and writes does not contain them: the differential SELECT lists the remaining columns explicitly, and an UPDATE never touches an excluded column.

By default (`IncludeUnboundedBinary = false`) that has three consequences, and the third is the one that surprises.

- A row **downloaded** from the server arrives without its blob.
- A row **uploaded** to the server is sent without its blob.
- A blob **already stored** on the receiving side survives, because an update does not touch the column.
  **But a row that is new to that side has nothing to keep and arrives with the column empty.**
  "The blob is preserved" is true of rows that are already there and false of rows that have just arrived, so a first sync into an empty local database leaves every blob empty.

Setting `SyncOptions.IncludeUnboundedBinary` copies each such column separately after its row has been transferred, in both directions.

```csharp
var result = await engine.SyncAsync(new SyncOptions { IncludeUnboundedBinary = true }, ct);
```

The copy streams through a temporary file, so neither side holds the blob in memory.
The read pushes bytes into a stream and the write pulls them out of one, and the file is what joins the two while also supplying the length the write needs up front.
That file is created in the operating system's temporary folder (`Path.GetTempPath()`) and deleted once the column has been written.
This is worth knowing when the blobs are sensitive: it is the one place where they land on disk unencrypted without the caller choosing where, unlike the file convenience methods of the [streaming accessors](#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns).
Over HTTP it reuses the existing `GET`/`PUT`/`DELETE {prefix}/{entity}/{column}?id=` endpoints, the ones the [streaming accessors](#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns) already use, so nothing new is mapped.

Two details follow from copying columns separately.

- **A NULL source clears the destination.**
  The point of carrying these columns is that both sides end up alike, so a row whose server copy has no blob loses the local one rather than keeping a stale copy.
- **After a blob is sent, the server's version is read again.**
  Writing a blob is a write to the row, so the server moves the version on past the one the insert or update handed back.
  The run takes the version it reads back as the row's base version, so the row that comes down later is recognized as this device's own write rather than applied, blob copied back down, as if the server had changed it.

**A blob written on its own is recorded.**
The triggers record a blob written through `Write{Column}Async`, the file convenience method, or a raw SQL `UPDATE` of the column, like every other write, so an offline edit that changes nothing but a blob still reaches the server.
The recording does not depend on `IncludeUnboundedBinary`, because what to send is decided when sending, not when generating.
A run left at the default uploads the row without the blob, and settling the row forgets which columns were written, so a later run that carries the columns does not send them.

**Only the columns this device wrote are sent.**
The row state records which unbounded binary columns were written since the row was last sent: an insert names all of them, a write of one column names that column, and an update of the ordinary columns names none.
A run that carries the columns sends only those the row names.
A row that came down in a run that did not carry them has no blob here, and an edit to its ordinary columns does not send that empty column over the server's blob.
A row the server takes as an insert is the exception, and every column of it is sent, as an ordinary insert writes them: an offline insert, or a row a local edit puts back after the server deleted it (`LocalWins`, last-write-wins).
Otherwise the server would create the row with its blobs empty.
Should sending them fail after the row has gone in, they stay owed: the row is made to name every column first, so the next run, which finds the row on the server and updates it, still sends them all.

**A row moved to another key sends its blobs under the new key.**
An update that changes the primary key names every column at the new key, since the server's row under that key, if there is one, holds another row's blobs.
A column the moved row still owed from the server (its copy had not come down yet) holds none of the row's content here, so it moves to the new key still owed, together with the server key it is owed from.
A run that carries the columns copies such a column from the server's row under the old key before it sends anything, while that row is still there, and then sends it under the new key.
A copy that fails ends the run before anything is sent, and a later run copies again.
With no server row left under the old key, the local value is sent.
A run that does not carry the columns does not copy them (see [Known limitations](#known-limitations)).

**An overwrite that skips the version guard owes a copy of the blobs it did not send.**
`LocalWins` and a last-write-wins run overwrite the server's row without its version guard, and an update leaves the server's blobs in place, which may be another writer's, newer than the ones here.
The row that then comes down is this device's own echo, which the download takes the version from and nothing else.
Each column the overwrite did not send is therefore recorded as an owed copy (below), and the next run that carries the columns brings the server's blob down, unless a later local write stored a value in that column.

**A copy that fails is made later, not lost.**
In a run that carries the columns, the apply records in the row state table that each row it writes owes its blobs from the server, and the run copies them after the apply, each row in a short transaction of its own, clearing the record once done.
The apply has already moved the resume point past those rows, so the record is what keeps a failed copy from being lost: it stays, and the next run that carries the columns makes the copy before its download.
That copy is decided per row and column: a row that is gone here has nothing to copy into, a row no longer on the server has nothing to copy from (it is left to the delete propagation), and a column an unsent local change wrote holds a blob written here since, which the server's copy must not replace; in all three cases the owed record is dropped.
Otherwise, including a row whose unsent change touched only its ordinary columns, the server's blob is copied down.
A refresh that discards the local blobs (`DiscardLocalUnboundedBinaries`) drops the owed copies of its tables.

How a run that carries the columns settles an owed copy:

```mermaid
flowchart TD
  rec["An owed copy recorded in the row state table (per row and column; a run that carries the columns decides it before its download and after its apply)"] --> here{"Is the row here?"}
  here -- "No" --> d1["Drop the record (nothing to copy into)"]
  here -- "Yes" --> srv{"Is the row on the server?"}
  srv -- "No" --> d2["Drop the record (the row is left to the delete propagation)"]
  srv -- "Yes" --> pend{"Did an unsent local change write that column?"}
  pend -- "Yes" --> d3["Drop the record (the blob written here since stays)"]
  pend -- "No (including a change to ordinary columns only)" --> cp["Copy the server's blob down and remove the record"]
```

On the way up, the version the row's write returned is recorded before the blobs are sent.
A blob that fails to go therefore leaves the row unsent but guarded by that version: the next run sends it against the version the server took, not as a conflict with this device's own write.

**A NOT NULL value-object column is filled with an empty value when the engine inserts a row.**
A row is read for a run without its unbounded binary columns, so such a column of a value-object entity holds nothing, which a NOT NULL column refuses.
Both the download's inserts and the upload's inserts on the server put an empty value in, the same thing a row new to a side holds when the run does not carry the columns.

A row the apply deletes and inserts again to rotate a unique value keeps the blobs this device holds.

The cost is one round trip per column per changed row, which is why it is off by default.
A table of large blobs whose rows change often pays for it on every run.

**Choose once per device whether to carry the columns, and keep to it.**
A run that does not carry them owes nothing for the rows it moves, apart from the copies an overwrite owes (above): a row that came down without its blob is not recorded as owing a copy, and a row sent without one is not either.
A later run that carries the columns copies only the rows that change from then on, so the blobs of rows moved in between stay different between the two sides for good.
A device that starts carrying the columns, or that has run without them for a while, should run `RefreshAsync` with `IncludeUnboundedBinary` set to start from a complete copy.

### Conflicts

Nothing is resolved silently.
Under the default policy (`Collect`) a local change that collides with the server stays unsent and comes back in `SyncResult.Conflicts` with the table, the key, the operation, the reason, and both sides' rows attached.
The local row stays where it is, including when the reason is `MissingOnServer`: the download does not overwrite a row that has an unsent change, and delete propagation does not remove it.

**A row with an unsent change keeps its local content, and the rows after it still come down.**
A table's resume point stops only before a row the download cannot place yet, and each such row is reported in `SyncResult.Truncations`.
The other rows of the table are written, and only that table's resume point stops; the tables after it go on.
A row cannot be placed yet for one of three reasons.

- It refers to a parent the local database does not have once the server's rows are written.
  `MissingParentTableName` names the parent's table.
- It collides on a unique value with local rows, and not even a rotation of the rows left can place it.
- Its key holds a row this device created that the server does not know yet.
  The local row stays, and the server's row comes down once the local row is settled.

```csharp
foreach (var stop in result.Truncations)
{
    // stop.TableName: the table whose resume point stopped
    // stop.PendingKeyText: the row it stopped before
    // and, when the row was held back for a parent it could not have:
    //   stop.MissingParentTableName: the parent's table
}
```

**When a fetch holds rows back, the run fetches once more.**
It takes the change ceiling again and fetches and applies once more from the resume points, so a parent written on the server between two tables' fetches comes down in the same run.
What is still held back after that is reported, and those rows come down on a later run.

**Rows that swapped or rotated unique values come down in one apply.**
Delete propagation runs first in the same apply, so the unique values of the rows the server deleted are free for the rows that come down.
Within the rows fetched, a row that collides on a unique value goes after the others as long as the others make progress, and rows that hold each other's values are rotated: deleted and inserted again.
The engine does not read rows outside the fetch to make room for a value.

| `SyncConflictPolicy` | What happens |
|---|---|
| `Collect` (default) | The change stays unsent and is reported; re-run after deciding |
| `ServerWins` | A `Versioned` run sends nothing, discards every unsent change of the tables it covers, and puts the server's row back over each of those rows (a row the server no longer has is left to the delete propagation). A `LastWriteWins` run uploads as it always does and discards only the changes the server refuses |
| `LocalWins` | The change is resent with `ConcurrencyMode.ForceOverwrite`, overwriting the server row, and inserted again when the server has no such row, so a row deleted on the server is resurrected by a local edit (the same resolution applies to a key the server already holds under a local insert) |

Three more reasons come from the server refusing a write, two for its foreign keys and one for its unique constraints, and no policy resolves them by writing rows this device did not change.
`ServerWins` settles them by giving up the local change, in a last-write-wins run as well.
They are reported only after a write to the server has failed, by looking up the state the failure would follow from, so a run where nothing goes wrong makes no extra call.
A failure they do not explain, such as a dropped connection, is thrown back to the caller unchanged.
The lookup counts only constraints the database holds: a logical parent, a logical foreign key that refers to the row and a logical unique constraint do not explain a refusal, so such a failure is thrown back unchanged as well.
A violation that a user-defined uniqueness check (`CollectCustomUniquenessChecks`) reports under the name of a logical unique constraint is not counted either.
When the lookup fails in turn, the run throws an `AggregateException` holding the write's failure first and the lookup's second; the change stays unsent, and the next run sends it again.

| `SyncConflictReason` | When | Ways out |
|---|---|---|
| `ParentMissingOnServer` | Writing the row failed and a parent it points at is gone from the server (deleted there while the row was edited here). `LocalWins` reports it too, rather than bringing the parent back, and so does last-write-wins under any other policy | Run with `ServerWins` (in either mode), point the row at another parent, or edit the parent locally so it has a change of its own |
| `DeleteRefusedOnServer` | Deleting the row failed while the server still holds it and a row the server holds points at it, typically because another device has added one. The rows looked at are the server rows of the synchronized tables that refer to the row through a foreign key the engine knows. A referring table outside that reach is not asked: when no such row points at it, the failure is thrown back unchanged. The change stays unsent and the next run tries again | Run with `ServerWins` (in either mode), which brings the row back together with what now points at it |
| `UniqueValueTakenOnServer` | Writing the row failed and the server's uniqueness check, asked with the local row, finds another row holding one of its unique values: another device took the value meanwhile, or the row deleted here to free it is still there because the delete did not go through. When the server is SQL Server, a NULL counts as a value, so a second row holding NULL in the same unique members is reported this way too (see [Uniqueness pre-check](#uniqueness-pre-check-checkuniquenessasync)). `LocalWins` reports it too, rather than taking the value from the other row. It is reported only once no write of the run goes through any more, since an update of another row may free the value | Change the value, or run with `ServerWins` (in either mode) |

Put together, the two tables above settle each combination of policy and kind of conflict as follows.
The three columns from `Collect` to `LocalWins` are default `Versioned` runs, and the last column is a last-write-wins run.

| Kind of conflict | `Collect` | `ServerWins` | `LocalWins` | `LastWriteWins` |
|---|---|---|---|---|
| The row changed on the server meanwhile (`ModifiedOnServer`) | Leaves the change unsent and reports it | Discards the change and puts the server's row back over the local row | Sends it again with `ConcurrencyMode.ForceOverwrite`, overwriting the server row | Does not occur (overwrites without reading the version) |
| The row to update is gone from the server (`MissingOnServer`) | Leaves the change unsent and reports it | Discards the change (nothing to put back; left to the delete propagation) | Inserts it again (the row comes back) | Does not occur (inserts when the row is missing, so the row comes back) |
| A row created locally has a key the server already holds (`DuplicateOnServer`) | Leaves the change unsent and reports it | Discards the change and puts the server's row back over the local row | Settles it by overwriting | Does not occur (updates with `ForceOverwrite`) |
| The server refused the write (`ParentMissingOnServer` / `DeleteRefusedOnServer` / `UniqueValueTakenOnServer`) | Leaves the change unsent and reports it | Discards the change and puts the row back from the server's content | Reports it (does not write a row this device did not change to settle it) | Settles it under `ServerWins`; reports it under any other policy |

**`ServerWins` puts the rows back rather than leaving them to the download.**
The download carries a row only when its version has moved since this device last saw it, so a local edit to a row nobody else has touched would otherwise outlive the run that was told to discard it.
Each discarded row therefore takes the server's row: from the rows fetched when the download brings it, or read from the server by key when it does not.
This also brings back a row that was deleted locally.
A key the server no longer holds has nothing to put back: the change is discarded and the row is left to the delete propagation, so with `PropagateDeletes` turned off such a row stays where it is.
`UploadAsync` on its own runs no delete propagation either, so such a row stays until a run that downloads.
The rows are put back in the same apply as the download, and the version column of each row put back takes the server's version.
A change written while the run is in flight is not one the run was told to discard, so that row keeps its local content and its change stays unsent.
When `UploadAsync` is called on its own, with no download to follow, the rows are put back there instead, each read from the server by key.

**A row `ServerWins` cannot put back keeps its change, and the decision is carried over.**
A row held back for a parent or a unique value cannot take the server's row in this run.
Its change stays unsent, marked so that a later run covering its table puts the server's row back without sending it.
Writing the row again cancels the decision, and the next run sends what was written.
`GetPendingChangesAsync` lists such a row with `IsDiscarded` set (see [Listing and discarding unsent changes](#listing-and-discarding-unsent-changes)).

**A run that fails after the server took a write and before the device settled it leaves the change unsent.**
The next `Collect` run then reports `ModifiedOnServer` for that row on every run, against the content this device wrote itself.
A `LocalWins` sync settles it.

### Saving an entity read before a download

**An entity read before a sync brought down another writer's content is recognized when it is saved after that sync.**
Saving it through the SQLite repository writes the older version back into the local row's version column, since the local repository does not check versions.
A versioned upload finds that version older than the version of the content the engine last applied to the row and sends it as the original version, so the server reports `ModifiedOnServer`.
The other writer's content is not overwritten without a conflict.

How the run settles it follows the policy.

- `Collect` reports the conflict and leaves the change unsent.
- `ServerWins` discards the change and puts the server's content and version back.
- `LocalWins` overwrites the server row, and saving the same old entity again after that is not a conflict.
- A last-write-wins run does not tell it apart and overwrites.

Only content another writer made counts.
Saving an entity after this device's own upload, or after a refresh rewrote the row with the content this device had uploaded, is not a conflict.

**Some saves are not told apart.**
A delete, a save in a last-write-wins run, a save to a versionless table, and a save from an entity that carries no version (one created on the device and kept, or one built from its key alone) are not recognized.
Such a save goes up without a conflict and overwrites the other writer's content.
After a run that failed between the server write and settling (see [Conflicts](#conflicts)), saving an entity read before `ServerWins` put the row back is reported as `ModifiedOnServer`, even when the server's content is this device's own.

**Read the entities you hold again after a sync before you edit them.**
Read a newly created entity again after the first sync as well, so that it carries the version the server gave it.

### Listing and discarding unsent changes

**`GetPendingChangesAsync` lists the unsent changes of the engine's tables, in the order of the changes.**
Each row comes back as a `SyncPendingRow`.

| Member | Meaning |
|---|---|
| `TableName` | The synchronized table the row belongs to |
| `KeyText` | The row's key as text, in the same form as `SyncConflict.KeyText` |
| `IsDelete` | Whether the row's latest change deleted it |
| `KnownToServer` | Whether the server is known to hold the row |
| `IsDiscarded` | Whether the row's change is to be discarded and no run has carried that out yet (also set for a row whose `ServerWins` decision was carried over) |
| `ChangeNumber` | The number of the row's latest change when the list was read |

The list does not wait for a run on the same local database to end; a list read while a run is going on shows the state committed up to that point.
Only rows of the tables the engine was put together with are listed, so a table excluded at construction does not appear.

**Three methods discard unsent changes.**
`DiscardPendingChangesAsync(rows)` takes rows from the list and discards each only while it is still unsent and its change number is still the one listed.
`DiscardPendingChangesAsync(entityType)` discards every unsent change of one table, and `DiscardAllPendingChangesAsync()` every unsent change of the engine's tables, at the change numbers the rows have when the call runs.
Each returns how many rows are marked to be discarded after the call, counting the rows that were already marked.
Discarding only marks the rows: their content stays as it is, and they stay unsent.
The call waits for a run on the same local database in this process to end, as the runs wait for each other.
A row of a table the engine does not synchronize, or a type it does not synchronize, is refused with `ArgumentException`, and nothing is changed.

```csharp
var pending = await engine.GetPendingChangesAsync(ct);
var drafts = pending.Where(row => row.TableName == "orders" && !row.KnownToServer).ToList();
var marked = await engine.DiscardPendingChangesAsync(drafts, ct);
var result = await engine.SyncAsync(cancellationToken: ct);
```

**The next run that covers the table carries the discard out.**
`SyncAsync`, `UploadAsync` or `DownloadAsync` does not send the row, whatever its conflict policy, and puts the server's row back over it, reading it from the server by key when the download does not bring it.
A row the server does not hold loses its change, and the delete propagation removes the row.
After `UploadAsync` on its own, which runs no delete propagation, the row stays until a run that downloads.
`SyncAsync` lists the row in `LocalRowChanges` with `DiscardedByServerWins`.
A run that leaves the table out of its scope leaves the row as it is, still to be discarded.

**A refresh replaces a discarded row without `Force`.**
A refresh does not count a row to be discarded as an unsent change: forced or not, it replaces the row with the server's row, and a row the server does not hold goes from the device (see [Rebuilding the local database (RefreshAsync)](#rebuilding-the-local-database-refreshasync)).

**A row written again keeps its change.**
A row written after it was listed is not discarded.
Writing a row again after the discard moves its change number on, so the discard no longer applies and what was written is sent.
Such a row counts as unsent for a refresh as well.

### Versionless tables and last-write-wins (SyncMode.LastWriteWins)

A table without a `rowversion` column has no change stream to scan and no original version to guard with.
Last-write-wins mode is the answer for when such a table should sync anyway, such as a small, rarely changing master table you want to distribute without adding a column to the server.

```csharp
var result = await engine.SyncAsync(new SyncOptions { Mode = SyncMode.LastWriteWins }, ct);
```

**A default (`Versioned`) run never touches a versionless table**: no download, no upload, no delete propagation.
The triggers keep recording its changes, and a last-write-wins run sends what accumulated.
Adding a versionless table to a diagram therefore leaves the default runs syncing the versioned tables only.

A `LastWriteWins` run covers every table and gives the whole run one semantics.

- **Uploads are uniform across all tables**: update with `ForceOverwrite`, insert when the update finds no row, delete unconditionally.
  No version is read, no existence is probed, and nothing is reported as a conflict except the three reasons under [Conflicts](#conflicts) for a write the server refuses.
  `ConflictPolicy` is ignored, with one exception: `ServerWins` settles those three reasons instead of reporting them.
  The changes are discarded and the row takes the server's content, as in a versioned `ServerWins` run, and they are counted in `Discarded`.
  No versioned run reaches such a row of a versionless table, so a last-write-wins run settles it: under `ServerWins`, or after its change is discarded (see [Listing and discarding unsent changes](#listing-and-discarding-unsent-changes)).
  Versioned tables overwrite without their guards too.
  The version the server stamps goes into the local row when the upload settles, so the same run's download recognizes the row as its own echo and skips it.
- **The winner is whoever uploads last, not whoever edited last.**
  An update lost to the crossing is neither detected nor reported, and that is the trade this mode names.
- **A delete crossed with an edit resurrects the row.**
  A row deleted on the server while it was being edited offline comes back when the upload's update finds nothing and inserts.
  A local delete likewise removes whatever the server did to the row meanwhile.
  Consistent, as last-write-wins goes.
- **The row is the unit that wins.**
  An upload sends the whole row, so a device that changed only a blob also sends the ordinary columns it holds, and a change another device made to them since goes back to the older values.
  The same holds for `LocalWins` in a versioned run.
  Columns of one row are not merged.
- **A versionless table downloads as a full key-ordered scan on every run** (`SELECT TOP … WHERE key > @afterKey ORDER BY key` paging, plus the ordinary delete propagation).
  The cost is O(table) per run, which is why this mode is meant for small, rarely changing tables, and why a large or busy table is better served by adding a rowversion column and riding the incremental side.
  Versioned tables download incrementally in this mode too; the result is the same, the transfer just smaller.
  A row with an unsent change keeps its local content, and a row the scan cannot place, for a parent it cannot have or a unique value, is reported in `Truncations`; neither stops the scan.

A table that should never sync, holding local-only data, is marked "Exclude from sync" in the diagram rather than left out per run (see [Excluding tables from sync](#excluding-tables-from-sync)).

One topological note.
A versionless table referencing a versioned one is kept consistent inside a single last-write-wins run by the foreign-key ordering.
**But a foreign key between a construction-excluded table and a synchronized one is nobody's job to protect.**
An application may legitimately maintain the excluded side by hand, so this is a documented caution rather than a block.
A refresh is the exception: it refuses to rebuild a synchronized table that a local row of an excluded table refers to (see [Rebuilding the local database (RefreshAsync)](#rebuilding-the-local-database-refreshasync)).

### Rebuilding the local database (RefreshAsync)

`SyncEngine.RefreshAsync` rebuilds the synchronized tables as a copy of the server's.
It is for building the local database the first time, recovering one that was lost or corrupted, and starting over when a database has fallen so far behind that catching up row by row is not worth it.
It is also the step to take after renaming a synchronized table (see [How local edits are captured](#how-local-edits-are-captured)) and after upgrading from an earlier version (see [Upgrading from an earlier version](#upgrading-from-an-earlier-version)).
It is not for the incremental case, which is what `SyncAsync` is for.

```csharp
var refreshed = await engine.RefreshAsync(new SyncRefreshOptions { BatchSize = 2000 }, ct);

// refreshed.Tables holds per-table Deleted / Inserted counts in the order rows were written;
// refreshed.Deleted / .Inserted are the totals, and .Elapsed is the wall time of the run
```

**A refresh replaces rows instead of emptying the tables.**
It writes every server row below one change ceiling over the local row with the same key, and removes the local rows the server does not hold.
`Deleted` counts the local rows it removed, and `Inserted` the server rows it wrote, inserted or overwritten.
It also records each table's resume point, so the next sync fetches only what changed after it.

**The refusals come first, and none of them changes anything.**
They are checked in this order: the arguments (a batch size or a download row limit that is not greater than zero, an excluded type the engine does not synchronize), local blobs that would be lost (`SyncUnboundedBinaryLossException`), local rows outside the refresh that refer to rows inside it (`SyncRefreshScopeException`), and unsent changes (`SyncPendingChangesException`).
The refusals `Force` cannot get past come before the one it can.
A table emptied outside the sync is not refused, because a refresh is what rebuilds it.

Local blobs are refused rather than lost.
When a table of the refresh has [unbounded binary columns](#unbounded-binary-columns), which the row transfer leaves out so the rebuild does not bring them back, the run throws `SyncUnboundedBinaryLossException`, naming the columns per table.
The check looks at the tables alone, without reading the database.
Two flags in the table below answer it, and one of them has to be set.

Rows outside the refresh that refer to the tables it rebuilds are refused rather than lost.
When a local row of a table the run leaves out refers to a row of a table the run rebuilds, the run throws `SyncRefreshScopeException`, naming each referring table and the table it refers to (`References`).
That covers a table narrowed away by `Mode` or `ExcludedEntityTypes`, one the diagram excludes from sync, one excluded with `excludeFromSync`, and one the engine does not synchronize at all.
Removing the rows the server does not hold would otherwise take that row along under `ON DELETE CASCADE`, with any unsent edit of it, or fail on the local foreign key.
The check looks at the rows, so a table left out that holds no such row does not stand in the way, and a table the local database does not have is not asked.
A foreign key that refers to a unique constraint, or spans several columns, cannot be asked which rows it refers to, so such a table refuses the run whenever the local database has it.
`Force` does not get past this refusal: bring the referring table into the refresh, or remove the referring rows first.

Unsent local changes are refused rather than lost.
When the tables of the refresh hold unsent changes, the run throws `SyncPendingChangesException` with a per-table breakdown (`PendingChanges`, `PendingCount`), so the caller can upload them with `SyncAsync` first and refresh afterwards.
`SyncRefreshOptions.Force` is the explicit request to discard them instead.
Rows marked with `DiscardPendingChangesAsync` are not counted as unsent, and the refresh replaces them with the server's rows without `Force` (see [Listing and discarding unsent changes](#listing-and-discarding-unsent-changes)).

| `SyncRefreshOptions` | Default | Meaning |
|---|---|---|
| `Mode` | `LastWriteWins` | Which tables the refresh covers. **The default takes everything**: a refresh rebuilds the local database as a copy of the server's, and leaving the versionless tables out would leave their rows referring to parents the refresh removes. `Versioned` narrows it to the versioned tables; while a local versionless row refers to a versioned table, the run refuses with `SyncRefreshScopeException`. The unsent-changes refusal and the forced discard follow the scope |
| `ExcludedEntityTypes` | empty | Entity types this refresh leaves out (the same per-run scope as on `SyncOptions`). A left-out table whose local rows refer to a table the run rebuilds makes it refuse with `SyncRefreshScopeException` |
| `BatchSize` | `2000` | How many rows one request to the server returns, several times the `DownloadBatchSize` of an ordinary run. Over HTTP it is how many rows one response carries |
| `DownloadRowLimit` | `300000` | How many rows one fetch may bring down while unsent changes written during the refresh exist (see [Large downloads](#large-downloads)) |
| `Force` | `false` | Discard the unsent changes of the refresh's tables instead of refusing |
| `IncludeUnboundedBinary` | `false` | Copy each excluded column down after its row has been written, making the rebuilt database a complete copy at the cost of one round trip per column per row |
| `DiscardLocalUnboundedBinaries` | `false` | Accept the loss, the right answer when the blobs are a local cache that can be rebuilt. It permits the loss; it does not reload anything |

A versionless table reloads in ascending key order rather than version order, the same paging its download uses.

**`SyncRefreshResult.DiscardedChanges` is the number of rows whose unsent change the refresh actually discarded.**
That is the rows it put the server's row over, and the rows the server no longer holds that only lost their change.
A row written again on the device during the refresh keeps its change and is not counted.

**Rows written on the device during a refresh stay.**
`Force` discards a row only while it is as it was when the refresh decided to discard it.
A row written on the device during the refresh keeps its local content and stays unsent, and an unsent new row the server does not have is not removed.

A refresh that gives up the blobs (`DiscardLocalUnboundedBinaries` without `IncludeUnboundedBinary`) empties the excluded columns of every row of its tables that it does not leave unsent: a NOT NULL column gets the empty value, any other column `NULL`.
A row being discarded whose server row cannot be put in place, because a local row the refresh does not replace holds its unique value, is left as it is: it stays unsent with its local content, its blobs included.

A row that neither the device nor the server holds any longer is forgotten, so a row created later under the same key is uploaded as an insert.

**Below the chunk threshold, a refresh is one transaction.**
When the fetch stays at or under about 20,000 rows, the refresh applies every row in one local transaction, and a refresh whose fetch fails leaves the device as it was.
Rows held back are fetched once more from the resume points, and the run throws `InvalidOperationException` when some are still held back.
A larger refresh is committed a chunk at a time and is not all or nothing: a refresh that fails keeps what it committed, and running it again finishes the rebuild (see [Large downloads](#large-downloads)).

**It is not a cheaper `SyncAsync`.**
It transfers every row of every synchronized table, so over a slow link and a large table the transfer dominates, and an ordinary run, which carries only what changed, is the cheaper one from the second run onwards.
Tables the local database keeps for itself, the ones the diagram excludes from sync and anything excluded with `excludeFromSync` where the engine was put together, are not part of it and are left exactly as they were.

A refresh takes its change ceiling when it starts fetching, as an ordinary run does.
A row of a versioned table written to the server while the refresh is running carries a version above that ceiling, so the refresh may not bring it down and the local database may lack it right afterwards.
The next sync brings it down; nothing is skipped.

### Large downloads

**`DownloadRowLimit` caps the rows one fetch brings down while unsent changes exist.**
It is on both `SyncOptions` and `SyncRefreshOptions`, and defaults to 300,000 rows.
The fetched rows are held in memory until they are applied, and the engine counts them across every table of the run.
When the count goes over the limit and the tables of the run hold unsent local changes, the run applies nothing and throws `SyncDownloadTooLargeException`, with the rows fetched (`FetchedRowCount`), the limit (`RowLimit`) and the unsent changes per table (`PendingChanges`, `PendingCount`).
The local rows, the row state and the resume points are left unchanged, so the unsent changes are still there to send and the next run fetches the same rows again.
A fetch of exactly the limit is not refused, and unsent changes of tables outside the run are not counted.

There are three ways out: send the changes first with `UploadAsync` (and resolve any conflicts it reports), raise `DownloadRowLimit`, or, when the local changes may be discarded, refresh with `SyncRefreshOptions.Force`.

`SyncAsync` uploads before it downloads, so what counts is what is still unsent when the download goes over the limit, such as a change the upload reported as a conflict.
A sync also counts as unsent the changes its `ServerWins` policy would discard.
A refresh does not count the rows it discards with `Force`, or the rows marked with `DiscardPendingChangesAsync`, unless they were written again on the device after the refresh decided to discard them.

**A large download without unsent changes is committed a chunk at a time.**
When a fetch goes over about 20,000 rows and the tables of the run hold no unsent change (for a refresh, none apart from the rows it discards), `SyncAsync`, `DownloadAsync` and `RefreshAsync` stop applying it as one transaction.
They first run the delete propagation of every table in one transaction, then commit each table's rows in transactions of about 10,000 rows.
Rows a chunk cannot place yet, because the parent or the unique value they need arrives in a later chunk, are kept in memory and written together in one last transaction.
The engine leaves a short pause between chunks, so another connection's write waits for about one transaction; in return, a large refresh or sync takes longer.
None of these values can be set.

What other connections see differs from one transaction.
The state between chunks is visible to them, and at no point does it break a foreign key.
A run that fails part way keeps the chunks it committed, and the next run continues from the resume points; a refresh run again finishes the rebuild.
A few rows can stay on the device until the next run (see [Known limitations](#known-limitations)).

**A sync with unsent changes does not take the chunked route.**
It applies the whole download in one transaction, up to the limit, and holds the local write lock for a time proportional to the rows it brings down, which can reach several seconds near the default limit.
Other connections' writes wait meanwhile.
Sending the changes first lets a large download take the chunked route.

A differential source that answers that there is more but does not move the resume point stops the run with an `InvalidOperationException` that names the table.

### Upgrading from an earlier version

The engine does not read the auxiliary tables a device database got from QuickER 0.4.0 or earlier (`quicker_sync_journal`, `quicker_sync_ack`, `quicker_sync_blob_pending` and `quicker_sync_row_pending`).
Unsent changes recorded there are not carried over.
Upgrade each device in two steps:

1. Before upgrading, sync with the earlier version until no unsent change is left.
2. After upgrading, before writing to the device's tables, run a refresh (`RefreshAsync`) once, or build the device database again.

The second step gives every existing row its row state.
A write to an existing row before the first sync or refresh finds no state for it: an update is reported as a `DuplicateOnServer` conflict, and a delete is undone by the next sync (the same case as the first item under [Known limitations](#known-limitations)).

The old auxiliary tables are left in place and can be dropped.

A refresh fetches every row again, so a large database can go over `DownloadRowLimit`; following the two steps, no unsent change exists, and the refresh is committed a chunk at a time instead of being refused (see [Large downloads](#large-downloads)).

### Known limitations

- **A row that got into the local database without the change tracking has no row state until the first sync or refresh.**
  Such a row, present on the device and on the server alike, is one written with [`SyncLocalTracking.WriteUntrackedAsync`](#writing-without-recording-it) or kept from an earlier version (see [Upgrading from an earlier version](#upgrading-from-an-earlier-version)).
  Written before that first run, its upload is not decided correctly: an update is recorded as a change of a row the server does not know, so a `Collect` sync reports `DuplicateOnServer` on every run, and a delete is not sent, so the next sync brings the server's row back without reporting a conflict.
  Run a sync or a refresh once before writing such rows; later edits upload without a conflict.
- **Last-write-wins does not detect lost updates.**
  A crossing is silently won by whoever uploads last, and a delete crossed with an edit resurrects the row.
  Give a table a rowversion column when its conflicts should be detected (see [Versionless tables and last-write-wins](#versionless-tables-and-last-write-wins-syncmodelastwritewins)).
- **Unbounded binary columns are not carried unless you ask for them** (`SyncOptions.IncludeUnboundedBinary`), and carrying them costs one round trip per column per changed row.
  See [Unbounded binary columns](#unbounded-binary-columns).
- **A key change sent by a run that does not carry the unbounded binary columns loses the moved blob.**
  Such a run sends the moved row without its blobs, together with the delete of the old key, which takes the server's blob with it.
  The new key keeps the local copy, or the blob the server held under that key before.
  On a device that changes the primary keys of rows with such columns, carry the columns on every run.
- **A key change made while a run copies a moved row's blobs can put the wrong blob under that key.**
  The copy reads the blob from the server before it writes it to the local row.
  If, in between, the device moves another row that still owes its blobs onto the same key, the blob read for the first row is written to the second, and the second no longer owes its own.
  Do not change primary keys while a sync is running.
- **A device database whose row state table lacks a column of this version is not upgraded in place.**
  The engine creates its state tables when they are missing and does not add columns to an existing one, so a row state table created before the column `owed_key` was added makes the first read fail with SQLite's `no such column`, and the run is rolled back.
  Build the device database again.
- **A foreign key that refers to a unique constraint, or spans several columns, cannot be asked which rows it refers to.**
  A local table with such a foreign key to a table a refresh rebuilds makes that refresh refuse whenever the table exists locally, without looking at its rows.
  When the server refuses a delete because of such a foreign key, or of a table the engine does not synchronize, the delete is not reported as `DeleteRefusedOnServer`: the engine looks only at the server rows of the synchronized tables, through the foreign keys it knows, and finding none, it throws the original failure back unchanged.
  When the server changes a value that a local row still refers to through a foreign key to a unique constraint (a row of a table the engine does not synchronize, of a table the run excludes, or an unsent row), the download holds the parent row back instead of stopping.
  The parent keeps its old content, the other rows come down, and the parent is reported in `SyncResult.Truncations`.
  The parent comes down on the first run after the local row stops referring to the old value, so until then it does not catch up with the server.
- **A local table whose foreign keys SQLite cannot check stops a download only when it touches the synchronized tables.**
  The apply checks the foreign keys of every table in the local database one table at a time, and SQLite refuses to check a table with a foreign key to parent columns that are neither the primary key nor unique ("foreign key mismatch").
  When the refused table is a synchronized table, or has a foreign key to one, the run applies nothing and throws `InvalidOperationException` naming that table.
  Any other refused table is skipped, and its foreign keys are not checked.
  Give the parent columns a primary key or a unique index, and the next run brings the changes down.
- **Cannot be combined with the EF Core Repository**, since the sync support requires a multi-target build and that combination is already exclusive.
- **The HTTP transport requires `--generate-remote-services`.**
  Without it the direct sources are generated and the engine still works, but there is no client or endpoint to reach the server with.
- **The local side has no version guard**, as under [Row version columns in a multi-target build](#row-version-columns-in-a-multi-target-build).
  Two local writers overwrite each other, and the engine's conflict detection is about the server's version, not theirs.
- **Runs on one local database are serialized only within one process.**
  Two processes syncing the same local database file at the same time are not kept apart; run the sync from one process (see [Writing while a run is in flight](#writing-while-a-run-is-in-flight)).
- **Keys are matched as text, ordinally.**
  The engine matches a server row with the local row and its row state by the key's text form (a `byte[]` key as uppercase hex, a `Guid` by `ToString()`, a `DateTime` key in round-trip form without its kind, since neither database keeps the kind, and a `decimal` key in fixed-point form without trailing zeros or an exponent, since SQL Server returns a value at the scale the column declares), and every comparison it makes, the server's key set in delete propagation included, is ordinal and case-sensitive.
  The server, by contrast, looks its rows up with ordinary SQL equality on the key column, under that column's collation.
  On a case-insensitive column, then, `ABC` and `abc` are one row to the server and two different keys to the engine.
  Keep the case of a text key stable, the same way [GUID keys](#guid-keys-for-string-primary-keys-useguidkeyforstringprimarykey) have to be.
- **Whether two unique values are the same is decided by the server's collation.**
  The local SQLite database compares a text unique value exactly, while SQL Server's default collation ignores letter case, the difference between full-width and half-width forms, and trailing spaces (a full-width space included).
  A device can therefore hold `ABC`, or `abc` followed by a space, next to another row's `abc`, and the server refuses that row with `UniqueValueTakenOnServer`, just as it refuses the identical value.
  It is settled the same way too: `Collect` and `LocalWins` report it again on every run, and a `ServerWins` run drops the change.
- **A fixed-length string primary key (`nchar(n)` / `char(n)`) does not keep its local spelling.**
  SQL Server pads such a value with spaces to the declared length, so a row created locally under `cd` comes back as `cd` followed by eight spaces after a sync, and the local row is replaced by the padded one.
  A local child row that refers to the unpadded key keeps the old row in place, so the device holds both rows and they do not converge.
  Code generation names such a key with a warning; use a variable-length type (`nvarchar` / `varchar`) for the primary key of a synchronized table.
- **A download committed a chunk at a time can leave a few rows on the device until the next run** (see [Large downloads](#large-downloads)).
  A row the server deletes after the run has fetched that table's keys, and before it fetches its rows, stays on the device until the next run's delete propagation removes it.
  A parent the delete stage keeps because a local child still refers to it, while the child's new parent arrives in a later chunk, stays until the next run removes it.
  The rows a chunk cannot place yet are held in memory until the last transaction, with no cap on their number.
- **A sync with unsent changes holds the local write lock for the whole download**, for a time proportional to the rows it brings down (see [Large downloads](#large-downloads)).
- **A failure between the server accepting an upload and the device settling it is reported until `LocalWins`.**
  The change stays unsent, and the next `Collect` run reports `ModifiedOnServer` against the row this device itself wrote.
  Resolving it with `LocalWins` sends the same local content again, and the device converges.
- **The version read back after a blob upload can be another device's.**
  After sending the blobs, the engine reads the row's version back from the server and takes it as the row's base version.
  A write another device makes to the row in between is then taken as this device's own: the download recognizes the row as an echo and does not apply the other device's content, and a later local edit overwrites it.
  This is a narrow window.
- **Some saves from an entity read before a download are not caught.**
  A delete, and a save from an entity that carries no version (one created on the device and kept, or built from its key alone), upload without a conflict and overwrite the other writer's content.
  Read your entities again after a sync before you edit them (see [Saving an entity read before a download](#saving-an-entity-read-before-a-download)).
- **A table excluded with `excludeFromSync` keeps the triggers an earlier registration put on it** (a table the diagram excludes from sync does not: the registration drops them).
  They go on recording writes, which are never sent and affect nothing else: refreshes, the download row limit and the list of unsent changes do not count them.
  To stop the recording, drop the triggers with `DROP TRIGGER` (their names start with `quicker_sync_trg_` followed by the table name).
- The runtime package for this is `QuickER.Runtime.Sync`.

## Remote-capable interfaces (--generate-remote-contracts)

`I{Entity}Repository` is a full-featured interface that, in addition to CRUD, save, and named queries, has every method including `Query()` (expression-tree query), raw SQL, and bulk insert.
Specifying `--generate-remote-contracts` additionally generates an interface for remote operations (`GenerateRemoteContracts` in quicker.json, or the "Generate Repository interfaces for remote operations" checkbox in the GUI's "Remote" row).

| Surface | Interface | Operations included |
|---|---|---|
| Remote surface (additionally generated) | `I{Entity}RemoteRepository` | CRUD (GetById / GetAll / Insert / Update / Delete), graph save (Save), named queries |
| Full-featured surface | `I{Entity}Repository` (inherits the remote surface) | The above plus `Query()` (expression tree), the three raw-SQL variants, bulk insert |

Every method of the remote surface has arguments and return values composed purely of data (entities, primary keys, counts), so it can in principle cross a network boundary.
If you keep the application body dependent only on the remote surface, the compiler catches any use of an operation that cannot cross the boundary, even when you later swap the repository's implementation for a web-service-backed remote one.
Processing that needs an expression tree or raw SQL just uses `I{Entity}Repository`, so "this part needs a direct DB connection" is readable from the type.

```csharp
// The application body depends only on the remote surface (the part that can later be swapped for a remote implementation)
public sealed class OrderService(IOrderRemoteRepository orders)
{
    public Task<IReadOnlyList<OrderEntity>> GetByCustomerAsync(int customerId, CancellationToken ct) =>
        orders.GetByCustomerAsync(customerId, ct);   // A named query is on the remote surface
}

// Processing that needs raw SQL or an expression-tree query requests the full-featured surface (the type makes the direct-DB requirement explicit)
public sealed class OrderMaintenance(IOrderRepository orders)
{
    public Task<int> ArchiveAsync(CancellationToken ct) =>
        orders.ExecuteSqlAsync("UPDATE orders SET archived = 1 WHERE ...", cancellationToken: ct);
}
```

This option is purely additive.
Turning it ON leaves `I{Entity}Repository`, the implementation classes, and the DI implementation registrations unchanged.
The remote surface is merely added to DI as a forward to the same instance, so you can enable it at any time without breaking existing code, and `AddGenerated*Repositories` resolves either surface.

## Remote services (--generate-remote-services)

Specifying `--generate-remote-services` generates a client and server implementation that provides the remote surface over the network using HTTP + JSON (`GenerateRemoteServices` in quicker.json, or the "Generate HTTP client / server implementations" checkbox in the GUI's "Remote" row).
The remote surface `--generate-remote-contracts` is enabled automatically.

| Output | Location | Contents |
|---|---|---|
| HTTP client implementation | Bundled into the main output (the only dependency is the BCL `HttpClient`) | `Http{Entity}RemoteRepository` (implements `I{Entity}RemoteRepository`) plus `AddGeneratedHttpRemoteRepositories` |
| Server implementation | `{baseName}.RemoteServer.g.cs` (a separate file) | `MapGeneratedRemoteEndpoints` (Minimal API; `POST {prefix}/{entity}/{operation}`; prefix default `/quicker`) |

The recommended project layout is a shared class library, holding the main output of entities, contracts, and the client implementation, referenced by both the server (ASP.NET Core) and the client app (WPF, for instance), with only the server file placed in the server project.

```csharp
// ---- Server (ASP.NET Core, Microsoft.NET.Sdk.Web) ----
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGeneratedSqliteRepositories(connectionString);   // The real implementation can be the QuickER Repository or the EF Core Repository

var app = builder.Build();
// Whether the group requires authorization is stated explicitly - the RemoteAccess argument has no
// default (see the notes below). 500 responses hide the server-side error detail unless you say
// otherwise; passing IsDevelopment() gives you the real message while developing and the generic one
// in production
app.MapGeneratedRemoteEndpoints(
    RemoteAccess.RequireAuthorization,
    exposeErrorDetails: app.Environment.IsDevelopment()
);
app.Run();

// ---- Client app (switch direct ⇔ remote with one DI-registration line) ----
// Direct: services.AddGeneratedSqliteRepositories(connectionString);
// Remote: services.AddGeneratedHttpRemoteRepositories("https://server:5001/quicker");
// The application body injects and uses IOrderRemoteRepository either way (no code change)
```

A working example is in the repository at [samples/ec-order-remote](../samples/ec-order-remote/README.md).
It runs exactly this recommended layout as three projects across two real processes, and it also demonstrates remote transfer of named queries and type restoration of `SaveConflictException`.

### Authorization and the network boundary

**The generated endpoints assume a trusted network.**
Authorization covers the group as a whole and nothing finer: there is no per-row or per-tenant filtering anywhere in the generated code.
Any caller that gets past `RemoteAccess` can read, write and delete every row of every table a repository is generated for, which is every single-primary-key table of the diagram.
Narrowing that down, to one tenant's rows or to the rows a user owns, is yours to add, as a policy layered onto the returned `RouteGroupBuilder` or as your own endpoints in front of the generated ones.

The amplification to weigh while you do is `Save`.
A graph whose root carries `RowState.Removed` deletes the descendants loaded with it, whatever state *they* carry, when `CascadeDelete` is on, which it is by default.
Nothing in the generated code caps how many nodes one request may carry, so a single request can empty out everything under a master row.
Treat the server as an internal service behind authentication rather than as a public API.

Authentication and TLS are out of scope.
Whether the endpoints demand authorization is a required argument, `RemoteAccess`, with no default.
The wire format accepts every column an entity has, the primary key included, so the endpoints can read, write and delete any row a caller can name, and a surface with that power should not be opened or closed by a value nobody wrote, in either direction.

- `RemoteAccess.RequireAuthorization` applies the host's default authorization policy to the whole group, the health endpoint included.
  The generated code can only **demand** authorization, never **provide** it, so the host must have authentication and authorization configured or every request fails.
- `RemoteAccess.AllowAnonymous` states that this mapping itself demands nothing and attaches no metadata at all.
  It deliberately does not attach `[AllowAnonymous]`, so a host-level fallback authorization policy that secures everything by default keeps covering the generated surface.
  Use it for local development, or when authorization is layered on elsewhere.
- An undefined value fails fast at mapping time with `ArgumentOutOfRangeException`.

On the client, configure an authentication-handler-equipped HttpClient via `AddGeneratedHttpRemoteRepositories(Func<IServiceProvider, HttpClient>)`.

**The policy covering the group as a whole rather than hand-picked endpoints is deliberate**, because `Save` is as powerful as `Delete`.
A graph whose nodes carry `RowState.Removed` deletes those rows, so a policy that guards `Delete` and leaves `Save` open guards nothing.
Further policies can be layered onto the returned `RouteGroupBuilder`.

### What travels over the wire

Serialization uses the same semantics as the entity's JSON round trip (`ToJson` / `Clone`): a value object as the wrapped value, RowState included, and parent-reference navigation that does not cycle.
The client and server share `RemoteJson.Options`.

**An enum travels by its declared name only.**
`RowState` and `ConcurrencyMode` are the enums on the wire, written as `"Added"` or `"Optimistic"`.
Only the exact declared name is read: a number, a name in another case, a name with surrounding spaces and a comma-separated combination are answered with HTTP 400.
`ToJson` and `Clone` write the number.
The computed members of an entity (`IsAdded`, `IsUpdated`, `IsRemoved`, `HasChanges` and `DisplayName`) are not on the wire.
A cycle cannot arise in the generated model, since parent-reference navigations carry `[JsonIgnore]`.
Should one arise anyway, with `IncludeJsonIgnoreOnParentNavigation` turned off or a navigation of your own that closes a loop, `RemoteJson.Options` sets `ReferenceHandler.IgnoreCycles`, which writes `null` where the cycle closes rather than throwing.
The transfer then succeeds with that navigation silently missing on the receiving side.

**A `DateTime` travels without its kind.**
`RemoteJson.Options` writes a `DateTime` in the round-trip form with no offset and no `Z`, and reads it back with the same ticks as `DateTimeKind.Unspecified` (a `DateTime?` and a `DateTime` inside a value object too).
This is the form in which the database backends read a `DateTime` back, so a client and a server in different time zones send and store the same time, and a `Local` value at either end of the calendar travels too.
A `DateTimeOffset` keeps its offset.

Named queries can all be called through the remote surface regardless of implementation method (simple DSL, raw SQL, or manual implementation), and the real implementation lives in the server-side repository.
A named query's arguments travel as an object whose property names are the parameter names starting with a capital letter, such as `{"CustomerId":1,"Take":20,"Skip":0}`.
The server reads the names in any case.
The response of a named query that loads navigations also carries the parent references it loaded, written with `RemoteJson.WithParentReferences`; a parent reference that is null is not written (see [Navigations loaded with a named query](#navigations-loaded-with-a-named-query)).

After a successful graph save (Save), the local RowState is also committed, the same behavior as the direct case.

**Optimistic concurrency travels over the wire.**
The `ConcurrencyMode` argument is part of the Update / Save request, and the Insert / Update / Save responses carry the row versions the save assigned among the column values described below, which the client writes back onto the local graph.
A remote client therefore ends up holding the same versions a direct connection would, and can keep saving the same entities without re-reading them.

**What the server set travels back too.**
The Insert / Update / Save responses also carry the column values the server's entities hold after the save, which the client writes onto its own entities.
That covers a value a server-side save hook set, such as an audit column or a key it assigned, and a value the server's repository wrote back after the save, such as one the database generated that an EF Core repository reads back.
A Save response matches the values to the rows by their position in the graph as it was sent, walking the rows that are not deleted in cascade order, rather than by key, so a key a hook assigned still reaches the right row.
The server lists the rows before the save, so what the save does to the collections (taking deleted children out, or EF Core moving a child into its parent's collection) does not shift the positions.
A row a hook skipped and a deleted row get the values back as well, without a change to their `RowState`, so what a server-side hook's Before wrote to them reaches the client as it reaches the entity on a direct connection.
The response also lists the operations the server's hooks skipped, by position and with the reasons the hooks gave, so the client's `SaveResult.Skipped` names its own entities.
A save the server refuses returns an error instead of a response, so what a server-side hook wrote before the refusal does not reach the client, whereas on a direct connection it stays on the entity.
An excluded unbounded binary column is never carried, so the client's update guard keeps applying.
The client refuses a response without the values, or with a number of values that does not match the rows it sent, with an `InvalidOperationException`: such a response comes from a server generated by another version of QuickER.
The save has committed on the server by then, so generate the server and the client from the same version of QuickER.
Because a Save response carries every column of every saved row, a large SaveMany gets a response roughly as large as its request.

### How errors are classified

Each kind of response is handled as follows; the paragraphs after the table give the details.

| Response | When | On the client |
|---|---|---|
| 400 | The request cannot be interpreted (malformed JSON, a missing required field, an undefined `ConcurrencyMode`, paging arguments, a binary endpoint's `?id=`, and so on) | `RemoteRepositoryException` with `StatusCode` 400, carrying the request-reading failure verbatim; the server neither logs it nor raises `OnServerError` |
| 404 | A binary endpoint finds no row or a NULL (with a `RemoteError` body of type `"NotFound"`) | `false` |
| A bare 404 | A base address or prefix that does not match the server's, a route that no longer exists, or a proxy answering on its own | `RemoteRepositoryException` |
| 409 | The server threw `SaveConflictException` | `SaveConflictException`, with `Reason` / `EntityType` / `Key` |
| 422 | A save hook declined an operation of a save with `RequireAllOperations` | `SaveOperationRejectedException`, whose `Rejected` names the client's own entity through the row's position in the graph as sent (with `HookTypeName` `null`); the server neither logs it nor raises `OnServerError` |
| 411 | A binary PUT without `Content-Length` (chunked) | Does not occur: the generated client always sends `Content-Length` |
| 413 | A binary PUT declares a length over the effective limit, or the server infrastructure rejects the body for exceeding its size limit (`BadHttpRequestException`) | `RemoteRepositoryException` with status 413 (a binary PUT gets it before sending the body) |
| 500 | Any other server exception | `RemoteRepositoryException`; by default a fixed message and a `CorrelationId` (the message passes through with `exposeErrorDetails: true`); the server logs it and raises `OnServerError` |
| 503 | The server could not use its database: it could not reach it, got no answer from it, or does not know whether a write was made | A read: `RemoteRepositoryException` with status 503; a write: `WriteOutcomeUnknownException`; the body is like a 500's, with the fixed message `The database is unavailable.`; the server logs it and raises `OnServerError` |
| The timeout status code (504 by default) | The host's request timeout (`RequestTimeouts`) cut the request off | `RemoteRepositoryException` with that status code |
| No response | The client has gone | Nothing reaches the client; the server records one Debug line, with no Error log and no `OnServerError` |
| A success status whose body is not the expected JSON | Most often a proxy's or a portal's 200 page; includes a `null` body on an operation whose result is never null | `RemoteRepositoryException` |

**Exception types are restored.**
The server's `SaveConflictException` is thrown on the client as `SaveConflictException` too, via HTTP 409, so the same catch as in the direct case works.
Other server exceptions become `RemoteRepositoryException`, preserving the status code; what happens to the message is described below.

Two more cases are classified the same way.

- **A success response whose body is not the expected JSON.**
  Something other than the generated endpoint answered, most often a proxy's or a portal's 200 page, and that is a transport failure.
  It therefore belongs in the same catch as every other remote failure rather than surfacing as a raw `JsonException`.
- **A body that is the JSON literal `null`**, on every operation whose result is never null (`GetAll`, the save operations, the list and count queries).
  `null` is valid JSON, so without the check it would slip through and surface later as an obscure `NullReferenceException` far from the call.
  A 200 carrying `null` from an operation whose result is legitimately null (`GetById`, a single-row query, a nullable scalar query) means no such row.

**A request the server cannot interpret is answered with 400, not 500.**
Anything that fails while the request itself is being read is a fault in what the client sent, so it returns HTTP 400 with a `RemoteError` of type `"BadRequest"`, and the client throws `RemoteRepositoryException` with `StatusCode` 400.
That covers a malformed or empty JSON body, a body sent without a `Content-Type` header, a type mismatch, a value that fails value-object validation, a body that omits a required field (`{}` sent to `Insert` / `Update` / `Save` / `SaveMany`, or a reference-type key omitted from `GetById` / `Delete`), an enum (`ConcurrencyMode`, an entity's `RowState`) not written by its declared name, a named query's paging arguments outside what the query pipeline accepts (`take` of zero or less, a negative `skip`), and a missing or unrestorable `?id=` key on the binary endpoints.
A body sent with a `Content-Type` other than JSON never reaches the request-reading step.
Each endpoint declares that it accepts `application/json` (the same declaration gives the OpenAPI document its `requestBody`), so routing answers such a request with 415 Unsupported Media Type and no body.

Neither the server-side logging nor the `OnServerError` hook runs for a 400, since both are reserved for 500 and 503.
**The message is not redacted the way a 500's is: `exposeErrorDetails` covers 500 and 503 only.**
What it carries is whatever the request-reading step failed with, verbatim.
For a malformed body that is the serializer's own text, the JSON path and byte position where it gave up, plus the name of the .NET type when the failure is a type mismatch; for a value-object violation it is that validation message.
Those describe the caller's payload rather than the server's state, but they do name internals, which is one more reason this surface belongs on a trusted network.
A request rejected by the server infrastructure (`BadHttpRequestException`, for example when the request body size limit is exceeded) keeps the status code it carries, such as 413.

The generated client never produces the paging form of that 400.
It rejects the same values up front, with the `ArgumentOutOfRangeException` a direct implementation raises (`SqlQuery.Skip` / `Take`, parameter `count`), so switching between the two implementations does not change the exception a caller catches.
The server-side 400 remains for hand-written callers.
The rejection applies to every named query with paging, whatever its implementation method: a raw-SQL or manually implemented query could reasonably read `take: 0` as a "no rows" request, but the remote surface answers 400 for it uniformly, exactly as the direct path raises `ArgumentOutOfRangeException` for it uniformly.

**What a 400 covers is the shape of the request, not the content of the entity.**
An entity body that deserializes cleanly is not validated on the way in.
A payload like `{"Entity":{}}` passes the envelope check, because the `Entity` field is present, reaches the repository with its non-null properties unset, and fails as a database constraint violation, which is a 500.
That is like every other content fault the server can only learn from the database: a foreign key pointing at a missing parent, a unique-constraint collision, an overflowing value.
This line is deliberate.
Classifying a missing property alone as 400 would split that class in two, and validating content up front would duplicate the database's rules on the server, including the columns where an unset value is legitimate, such as an excluded binary column or a rowversion.
Generated clients always serialize every property, so only a hand-written caller can produce such a payload in the first place.

**A 500 response hides the server-side error detail by default.**
The body carries a fixed message (`An unexpected error occurred on the server.`) plus a `CorrelationId`, which the client surfaces as `RemoteRepositoryException.CorrelationId`.
The full exception, including the stack trace, always goes to the server side through `ILoggerFactory` (category `QuickER.RemoteServer`, a no-op when the host has no logging provider), with the same correlation id in the log line.
A caller who reports the id therefore lets you find the complete record without the internal message, such as table and column names, connection strings, or file paths, ever crossing the trust boundary.

Pass `MapGeneratedRemoteEndpoints(exposeErrorDetails: true)` to send the message verbatim instead, in which case `CorrelationId` is null.
The idiomatic form is `exposeErrorDetails: app.Environment.IsDevelopment()`, which is why it is a runtime argument rather than a generation-time option: one set of generated code covers both environments.
The switch changes only what the client sees on a 500 or a 503.
Server-side logging and the `OnServerError` hook always receive the exception itself, and the classified responses are unaffected: a 400 carries the request-reading failure verbatim, as above, and the conflict detail on a 409 (`Reason` / `EntityType` / `Key`) is the material a reload-and-retry loop is built on, so both keep their own messages in either mode.
The binary transfer endpoints follow the same switch.

### Unreachable servers and writes of unknown outcome

**`RemoteConnectivity.IsUnreachable(exception)` tells whether a failed call got no answer.**
It answers `true` when nothing was sent (the connection was refused, the name did not resolve, the connection attempt timed out) and when the answer did not arrive (the connection was reset or ended, the response was not HTTP, the `HttpClient` timeout ran out, a gateway answered 502, 503 or 504, or a 2xx came back whose body was not the endpoint's answer).
It answers `false` for the caller's own cancellation, for every status the server answered with (400, 404, 409, 422, 500), for an error the database answered with, such as a constraint violation, and for `WriteOutcomeUnknownException`.
The same rule reads the failures of a direct repository: a database connection that could not be opened or was dropped, and a command timeout, are unreachable.
An `AggregateException` is unreachable only when every exception it holds is.
The database rule is checked against SqlClient, Npgsql, MySql.Data, MySqlConnector and ODP.NET; other drivers go through the same rule but are not promised.

A desktop app can use it to fall back to its local database when the server cannot be reached:

```csharp
try
{
    orders = await remoteOrders.GetAllAsync();
}
catch (Exception ex) when (RemoteConnectivity.IsUnreachable(ex))
{
    orders = await localOrders.GetAllAsync();
}
```

**A change whose answer was lost is raised as `WriteOutcomeUnknownException`.**
The remote repository wraps the failure of `InsertAsync`, `UpdateAsync`, `DeleteAsync`, both `SaveAsync` overloads and the writes of an unbounded binary column when the request may have reached the server and its answer did not arrive.
The server may have committed the change, and a write carries no idempotency key, so writing it again blindly could apply it twice.
`Operation` names the call, the original failure is the `InnerException`, and `IsUnreachable` answers `false` for the wrapper, so a fallback like the one above does not repeat the write.
Read the row back to see whether the change was made before trying again.
A failure before anything was sent is not wrapped, and reads are never wrapped.

A direct repository wraps the same way where the database may have committed a write whose answer was lost: the QuickER repository on SQL Server, and the EF Core repository on any provider.
It wraps a failure `IsUnreachable` answers `true` for in an auto-commit statement or in the COMMIT of the call's own transaction, for `InsertAsync`, `UpdateAsync`, `DeleteAsync`, `BulkInsertAsync`, both `SaveAsync` overloads, `ExecuteDeleteAsync`, the writes of an unbounded binary column and `ExecuteSqlAsync`.
It does not wrap a failure while the connection is being opened, a failure inside the call's transaction before its COMMIT, which rolls the transaction back, or a call that takes part in an outer transaction (a save hook's context, or a `TransactionScope` the connection enlisted in), whose outcome the outer commit decides.
SQLite and the in-memory store run in the process and never raise it.

**The generated server answers 503 when it could not use its database.**
A failure that holds a database exception `IsUnreachable` answers `true` for, and a `WriteOutcomeUnknownException` from the server's own repository, are answered with 503 instead of 500.
The server logs it and raises `OnServerError` as for a 500, and `exposeErrorDetails` decides the message the same way.
Every other failure stays a 500, including a network failure that holds no database exception (an HTTP call made by a hook or a hand-written partial), so that a fault in the server does not look like a temporary outage.
The client takes a 503 as an answer that did not come: a read fails with a `RemoteRepositoryException` that `IsUnreachable` answers `true` for, and a write is raised as `WriteOutcomeUnknownException`.
The OpenAPI document lists 503 on every operation, and a request timeout stays a 504.

**Limitations**

- A driver that does not honour its timeouts can keep the call from returning, so nothing is judged until it does.
  MySql.Data waits for the server's handshake past its connection timeout, and neither MySql.Data nor ODP.NET stops a statement that waits for a lock at its `CommandTimeout`; on MySQL the auto-commit statement then committed after the client had given up.
  Bound such calls with a `CancellationToken`.
- An `HttpClient.Timeout` shorter than the operating system's connection timeout ends a connection attempt as a timeout, which cannot be told apart from a timeout after the request was sent, so a write that was never sent is raised as `WriteOutcomeUnknownException`.
- Whether such a write was made depends on the database and on timing.
  On SQL Server, a connection reset while an auto-commit statement waits for a lock races with the release of the lock, so the row may or may not be written; PostgreSQL and Oracle wrote it.
  A connection cut while the COMMIT's answer is on its way is wrapped by the same rule, but it cannot be caused on purpose, so it is checked only with a failure put in its place.
- When the connection is cut while a failed write ends its transaction, the generated code ignores the failure of the rollback and of the disposal and reports the original failure; the database rolls the transaction back when its session ends.
- The database rule is checked on Windows and on Linux (the CI's Ubuntu runner, against real databases in containers).
  ODP.NET reports a closed port with different error numbers on the two.
  Windows refuses the connection after about 2 seconds, and ODP.NET reports that no listener answered (12541).
  When the connection timeout (50000) or the connect descriptor's TRANSPORT_CONNECT_TIMEOUT (12170) is shorter than that, ODP.NET reports the timeout that ran out first.
  Linux refuses the connection at once, and ODP.NET reports the refused TCP connection (50232).
  The rule reads every one of them as a failure that got no answer.
  Other operating systems are not checked.
- The database rule reads the error number of MySQL and Oracle drivers by reflection.
  In an app published with trimming, the property can be trimmed away, and such a failure is then judged as answered; the runtime packages are not annotated for trimming.
- EF Core's retrying execution strategy (`EnableRetryOnFailure`) can retry a COMMIT whose answer was lost, so the write can be made twice.
  QuickER sees only the failure of the last attempt.
- When the caller hands the EF Core context a connection it opened itself, the repository leaves that connection open after the write and never closes it; only a successful write on such a connection is checked.

### Client registration and HttpClient

**Both registration overloads have a keyed form, for holding more than one back end at once.**
`AddGeneratedHttpRemoteRepositories(serviceKey, baseAddress)` and `AddGeneratedHttpRemoteRepositories(serviceKey, httpClientFactory)` register `I{Entity}RemoteRepository` under a service key, pairing with the keyed form the dialect extensions already have (`AddGeneratedSqliteRepositories(serviceKey, connectionString)`).
That is how a hybrid app is wired: the server over HTTP under one key, a local database under another, with each consumer asking for the side it wants.

```csharp
services.AddGeneratedHttpRemoteRepositories("server", "https://server:5001/quicker");
services.AddGeneratedSqliteRepositories("local", localConnectionString);

// Constructor parameters:
//   [FromKeyedServices("server")] IOrderRemoteRepository remote
//   [FromKeyedServices("local")]  IOrderRepository       local
```

The shared HttpClient the base-address form creates is registered under the same key, so it collides with neither the non-keyed registration nor another key's, and it stays owned by the container just as in the non-keyed form.
Keyed and non-keyed registrations are separate name lists, since a keyed one answers only `GetRequiredKeyedService`, and registering the same key twice leaves the last registration in effect.
[Switching the backend in a desktop app](#switching-the-backend-in-a-desktop-app) builds a whole app on these keys, with a setting that picks how the server is reached.

**The HttpClient returned by the factory overload is owned by the caller.**
`AddGeneratedHttpRemoteRepositories(Func<IServiceProvider, HttpClient>)` invokes the factory every time a repository is resolved, once per scope and per entity, and the returned HttpClient is disposed by neither the generated code nor the DI container.
Return a shared instance, or one managed by `IHttpClientFactory`; creating a new HttpClient on every call exhausts sockets.
The base-address overload creates a single shared instance that the container owns, so the client is disposed together with the `ServiceProvider`, and a repository resolved from an already disposed provider therefore throws `ObjectDisposedException` on use.

**The client the base-address overload builds has no timeout of its own and recycles pooled connections every five minutes.**
`PooledConnectionLifetime` (a `SocketsHttpHandler`) is what makes a long-lived singleton follow DNS changes rather than pin the address it first resolved.
`Timeout` is `Timeout.InfiniteTimeSpan` because `HttpClient.Timeout` covers a whole request including the body, and the 100-second default would cut off a large blob transfer part-way through.
**Bound each call with the `CancellationToken` you already pass to it**; that token is the timeout.
If you would rather have a finite client-wide deadline, use the factory overload and hand in an HttpClient configured your way, which stays yours and whose settings the generated code does not touch.

### Using HTTP/2

**The generated client speaks whatever HTTP version its HttpClient is set to, and stays on HTTP/1.1 by default.**
Every request it sends follows the HttpClient's `DefaultRequestVersion` and `DefaultVersionPolicy`: the JSON requests, the blob reads, writes and deletes, and the requests and blob copies of [bidirectional sync](#reaching-the-server-over-http).

The usual setup leaves the server alone and opts in on the client.

- **Server**: serve the endpoints over HTTPS with Kestrel's default protocols, which accept both HTTP/1.1 and HTTP/2 and let each connection settle the version through ALPN.
- **Client**: register with the factory overload and hand in an HttpClient with `DefaultRequestVersion = HttpVersion.Version20` and `DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower`.
  A server that cannot speak HTTP/2 then gets HTTP/1.1 instead of a failure.

```csharp
services.AddGeneratedHttpRemoteRepositories(_ => sharedHttp2Client);

// sharedHttp2Client, created once:
//   new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
//   {
//       BaseAddress = new Uri("https://server:5001/quicker/"),
//       DefaultRequestVersion = HttpVersion.Version20,
//       DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
//   }
```

Over plain HTTP there is no negotiation, so HTTP/2 needs both sides set to it from the start: Kestrel's endpoint limited to `HttpProtocols.Http2`, and the client using `HttpVersionPolicy.RequestVersionExact`.
A client left on HTTP/1.1 cannot reach such a server.

**HTTP/2 helps when one client keeps many requests in flight at once, or sends many small requests with large headers such as authentication tokens.**
It multiplexes requests over one connection and compresses headers.
A browser front end or a stream of notifications benefits from it as well, since browsers open only a few HTTP/1.1 connections to one host.

**HTTP/1.1 is the better default in several common setups.**

- The server runs over plain HTTP, where both sides would have to be switched to HTTP/2 together.
- A reverse proxy talks HTTP/1.1 to the server behind it, so HTTP/2 only reaches as far as the proxy.
- Network equipment inspects TLS traffic and may not handle HTTP/2 correctly.
- Large blobs travel often over links with high latency, where HTTP/2's per-stream flow control can make a single transfer slower.
- The traffic is mostly bidirectional sync, which sends its requests one table at a time and leaves little to multiplex.

The generated client sends everything through one HttpClient, so one version setting covers every request.
To send blobs over HTTP/1.1 while the JSON requests use HTTP/2, add a `DelegatingHandler` to that HttpClient that sets each request's version; it is rarely worth it unless a measurement shows the need.

Two behaviours carry over unchanged: an upload larger than the server's limit is refused with 413 as on HTTP/1.1, and a stream the client resets part-way through the body can be recorded as a failure (see [Operational notes](#operational-notes)).

### The health endpoint

`MapGeneratedRemoteEndpoints` also maps `GET {prefix}/health`, which answers 200 with an empty body as soon as the server is listening.
It deliberately does not touch the database, so it says only that the process is up and the endpoints are mapped.

On the client, `Http{Entity}RemoteRepository.PingAsync` calls it and returns `false`, rather than throwing, for every flavor of "not reachable": connection refused, DNS or TLS failure, the HttpClient's own timeout, any non-success status.
That makes it usable as the condition of a wait-for-startup loop, and cancelling the token you pass throws, so your own timeout stays distinguishable from a server that is down.

"The HttpClient's own timeout" is not a path the default registration reaches, though.
The client the base-address overload builds has `Timeout.InfiniteTimeSpan` (above), so a host that accepts the connection and then never answers leaves `PingAsync` waiting rather than returning `false`.
Give the call a `CancellationToken` with a deadline of its own, or register through the factory overload with an HttpClient whose `Timeout` you set.

The endpoint is a member of the group, so authorization applied to the group covers it too.
The prefix and the health route are exposed as the constants `RemotePaths.DefaultPrefix` (`"/quicker"`) and `RemotePaths.HealthRoute`, which both sides read so the value is written down once.

### Server-side setup and extension

The server file requires the ASP.NET Core FrameworkReference (`Microsoft.AspNetCore.App`), and no extra setup is needed if the project's SDK is `Microsoft.NET.Sdk.Web`.
Its fixed engine is shared code, so under `--use-runtime-packages` it comes from `QuickER.Runtime.AspNetCore`, and only the project hosting the server file references that package (see [Runtime package reference mode](#runtime-package-reference-mode---use-runtime-packages)).

**The generated server class is extensible.**
`GeneratedRemoteEndpoints` is a `partial` class, so your own endpoint helpers can live alongside the generated ones.
You can also implement the `static partial void OnServerError(HttpContext, Exception)` hook in another part of the class to add custom handling whenever an endpoint responds with HTTP 500, such as notifications, metrics, or extra logging.
It runs after the built-in logging, and when you do not implement it the compiler removes the call itself.
An exception thrown inside the hook is isolated: it is written to the server log and swallowed, so it never gets in the way of the original error response.
Additional endpoints under the same prefix can also be mapped directly onto the `RouteGroupBuilder` returned by `MapGeneratedRemoteEndpoints()`.

### Operational notes

**The wire format is not promised to be stable while QuickER is at 0.x, so regenerate the client and the server together** and deploy them together.
A server updated on its own does not report the mismatch as a version error: a request its newer endpoints no longer recognize comes back as an ordinary transport failure, a 404 or a 400.
That is also why the binary endpoints mark the 404 they produce themselves (see below) instead of letting the client read every 404 as a "no data" answer.

**Do not put an HTTP-level retry policy (Polly and the like) on the mutating operations**: `Insert`, `Update`, `Save`, `SaveMany`, `Delete`.
They carry no idempotency key, so a request that in fact succeeded and lost its response on the way back would be applied a second time, producing a duplicate insert, or a second version bump that turns the next save into a spurious conflict.
Retrying the read-only operations (`GetById`, `GetAll`, the named queries) and the health endpoint is safe, so scope the policy to those rather than to the whole client.

**A request whose client has gone gets no response, and is not recorded as a server failure.**
A connection the client reset or that was aborted is recognized by its exception type.
Once the request's `RequestAborted` token has been signalled, a cancellation, an I/O failure, or a database exception (a driver reports the cancellation of its command in a type of its own, as SqlClient's `SqlException` does) counts as well.
Such a request is recorded once at Debug level in the `QuickER.RemoteServer` category, and neither the error log nor the `OnServerError` hook hears of it.
Any other failure stays a server failure (500, logged, hook raised) even when the client has gone: a client that gives up on a slow request is ordinary, and a fault on that slow path must still be seen.

**On HTTP/2, a client that resets the stream part-way through the request body can still be recorded as a failure.**
HTTP/2 reports the reset as a plain `IOException` with no type of its own, so it is recognized only when the request token has already been signalled.
Under load the token can be signalled after the failure is classified, and the request is then answered as a 400 or a 500 with an Error log entry.
HTTP/1.1 has no such gap, since its reset carries its own exception type.

**A request the host's request timeout cuts short is answered with 504.**
With the `RequestTimeouts` middleware (`AddRequestTimeouts`, `UseRequestTimeouts`, and `WithRequestTimeout` on the returned group), the failure the timeout causes is handed back to the middleware as a cancellation, and the middleware answers with its timeout status (504 by default).
The client raises `RemoteRepositoryException` with that status, so a write that timed out is never reported as done.
Once the response has started, the host drops the connection instead, and the client sees a truncated response rather than a complete one.
When an upload times out while its body is still arriving, Kestrel records one Error in the `Microsoft.AspNetCore.Server.Kestrel` category ("automatic draining of the request body failed").
That is Kestrel's cleanup of the body read the timeout cancelled, outside the generated endpoints, and the 504 still reaches the client.
Middleware that replaces `RequestAborted` with a linked token of its own, rather than `RequestTimeouts`, cannot be told apart from a client that went away, and such a request ends without a response.

### Binary transfer endpoints (Stream accessors for unbounded binary columns)

When combined with unbounded-binary exclusion (`--exclude-unbounded-binary-columns`), the excluded column's Stream accessors (`Read/Write{Column}Async`) are streamed over HTTP.
Because a JSON envelope (`POST` + Base64) cannot avoid the memory inflation of a huge blob, these intentionally use a second, REST-style form: verb separation, raw body, `application/octet-stream`.
The following three endpoints are generated per excluded column, where `{column}` is the C# property name.

| Verb / URL | Meaning | Response |
|---|---|---|
| `GET {prefix}/{entity}/{column}?id=` | Download (stream the body to the destination) | 200 + `application/octet-stream` (an empty blob is also 200) / no row or NULL is **404** (`false` on the client) / a missing or malformed `id` is **400** |
| `PUT {prefix}/{entity}/{column}?id=` | Upload (raw body, `Content-Length` required) | Success **204** / no row **404** (`false`) / missing `Content-Length` (chunked) is **411** / a declared `Content-Length` above the endpoint's limit is **413** / a missing or malformed `id` is **400** |
| `DELETE {prefix}/{entity}/{column}?id=` | Set the column to `NULL` (equivalent to `Write(id, null)`) | Success 204 / no row 404 / a missing or malformed `id` is **400** |

- **The 404 these endpoints produce themselves carries a `RemoteError` body of type `"NotFound"`**, and only a 404 with that marker becomes `false` on the client.
  A bare 404, from a base address or prefix that does not match the server's, a route that no longer exists, or a proxy answering on its own, would otherwise be indistinguishable from a "no data" answer.
  The client raises `RemoteRepositoryException` for it instead of hiding the misconfiguration behind an empty result.
  The 411 carries a `RemoteError` body as well, of type `"BadRequest"` like the other classified rejections.
- **The key is carried in the URL query `?id=`**, because the body is used for the blob itself.
  A VO key is serialized by the same rule as the JSON envelope, as the wrapped value.
- **A 0-byte PUT (empty body) and setting to `NULL` (DELETE) are structurally distinguished**: the former makes `Read` return `true` and empty, the latter `false`.
- **The declared length is checked before the body is read.**
  A write reserves storage for the declared `Content-Length` before reading anything, since SQLite allocates a `zeroblob` of that size first, while the host's own limit only fires once the body is actually read.
  The declaration is therefore compared against the endpoint's effective limit up front, and an oversized one is rejected with 413 without the write ever running.
  The effective limit is the endpoint's own size-limit metadata when it has any, which is how the opt-in below lifts it, otherwise the limit the host publishes.
  Where the host publishes none, as in an out-of-process IIS deployment, Kestrel's default of 30,000,000 bytes stands in, so a deployment that cannot report its limit still rejects the same declarations rather than accepting any size.
  A host that lifts its limit globally without the opt-in is measured against that same default; use the opt-in, or attach size-limit metadata to the group, to lift it for these endpoints.
  The `?id=` key is restored before the length is looked at, so a request that both carries a malformed key and declares no length (411) or an oversized one (413) is answered with the 400 for the key.
- **Lifting the request-size limit on binary PUT is opt-in**: `MapGeneratedRemoteEndpoints(access, prefix, exposeErrorDetails, allowUnboundedUploads)`.
  It defaults to `false`, so the limit above applies to these endpoints and a larger upload is rejected with 413.
  Pass `allowUnboundedUploads: true` to stream GB-scale blobs, and **pair it with `RemoteAccess.RequireAuthorization`, because an endpoint that accepts a body of any size is a denial-of-service surface**.
  The opt-in also removes the declared-length check, so a caller can make the server reserve storage for an arbitrary declared length on every request without sending a single byte of it; the reservation is rolled back when the request fails, but the I/O is spent regardless.
  Only the binary PUT endpoints are affected, since JSON endpoints always keep the host limit.
  The opt-in cannot be capped again from the returned `RouteGroupBuilder`: it is attached to the upload endpoints themselves, which take precedence over the group.
  To set a limit of a different size, leave the opt-in off and attach size-limit metadata (such as `RequestSizeLimitAttribute`) to the returned group.
- **A host that buffers request bodies (`EnableBuffering`) is supported.**
  The upload reads the body forward from where it stands, for exactly the declared `Content-Length`, whatever length the buffered stream reports.
  Middleware that reads part of the body before the endpoint must set `Request.Body.Position` back to 0, or the upload receives fewer bytes than declared and fails.
- The client (`Http{Entity}RemoteRepository`) receives `GET` with `ResponseHeadersRead` and copies to the destination in O(chunks), and sends `PUT` with `Content-Length`.
  If you do not pass `length` for a non-seekable Stream, it throws `ArgumentException` before sending, which is the same length contract as the direct path.
  The body is read with the same exact-length check as the direct path: a stream that ends before `length` or goes on past it throws `ArgumentException` (`ParamName` is `length`) before the whole declared body has been sent, so the server stores nothing.
  When the HTTP layer sends the body again to follow a redirect, a seekable stream is read again from where the first send began.
  A stream that cannot seek cannot be sent twice, so following a redirect with one fails with `HttpRequestException`.
  **The Stream you pass in stays yours**: the client neither closes nor disposes it, exactly as a direct connection does not, so switching between the two implementations does not change what happens to the stream.
- **The client accepts only the success response the endpoint answers with**: `GET` succeeds on 200 with `application/octet-stream`, and `PUT` and `DELETE` on 204.
  Any other success response throws `RemoteRepositoryException` with its status code, and `GET` then writes nothing to the destination.
  Such a response comes from something in front of the endpoint, such as an authentication proxy that sends an expired session to its sign-in page.
  Read as success, it would store that page as the blob, or report as stored a write that never reached the server.
  The JSON operations refuse a success response whose body is not the expected JSON for the same reason.
  The blob copy of bidirectional sync over HTTP goes through the same client, so it follows the same rule.
- **The `PUT` carries `Expect: 100-continue`.**
  The client holds the body back until the server has seen the headers, so an upload whose declared length is over the limit gets the 413 as a `RemoteRepositoryException` before any of the body is sent.
  Without it, the server would close the connection without reading the body, and the reset that follows can discard the 413 and surface as a connection error.
  The client waits for the server's `100 Continue` for the handler's `Expect100ContinueTimeout`, which is 1 second by default, and then sends the body anyway.
  Behind a proxy that does not answer `100 Continue`, each upload therefore waits up to that long.
  To change the wait, register the client with the `HttpClient` factory overload and set the timeout on its `SocketsHttpHandler`.
  Behind a proxy that rejects the `Expect` header with 417, the upload fails with a `RemoteRepositoryException` of status 417.
- **Making `WithUnboundedBinary()` / `Query()` / raw SQL remote is out of scope**.

### OpenAPI description (--generate-openapi)

The generated endpoints carry the metadata the ASP.NET Core OpenAPI package (`Microsoft.AspNetCore.OpenApi`) reads.
Each operation has a tag (the entity's route name), its request and response types, and its status codes: 400 and 500 on every operation, 409 on `Update`, `Save` and `SaveMany`, 422 on `Save` and `SaveMany`, and 404, 411 and 413 where the binary endpoints answer them.
The graph save operations also carry a description.
Nothing is described until the host calls `AddOpenApi` and `MapOpenApi`, and the generated code does not reference the package.
The health endpoint and the sync endpoints are left out of the description: they are for the generated clients, not a contract.

**Without the transforms, the schemas do not match the wire.**
The package writes the schemas with the host's JSON settings, which describe camelCase names, a value object as `{value, displayValue}` and an enum as a number, while the wire carries none of these (see [What travels over the wire](#what-travels-over-the-wire)).
Without the transforms, the operations have no `operationId` either.

`--generate-openapi` (in the generation dialog: Generate an OpenAPI description) adds the transforms.
It needs the HTTP server to be generated, and without it generation stops with an error.
It writes `{base name}.OpenApi.g.cs` next to the server file (`OpenApi.g.cs` in the server layer with split or layered output), which holds the extension method `AddGeneratedRemoteOpenApi`.
The project that hosts the server references `Microsoft.AspNetCore.OpenApi` itself.
Reference the version with the same major as the target framework (10.0.x on `net10.0`, 11.0.x on `net11.0`) and do not reference `Microsoft.OpenApi` directly: 10.0.x brings Microsoft.OpenApi 2.x, and 11.0.x brings 3.x.
The same generated file compiles with either, and describes the same shapes.
QuickER's tests build and check the description only with 2.x; with 3.x they check only that the file compiles, not the description the host writes.

```csharp
builder.Services.AddOpenApi(options => options.AddGeneratedRemoteOpenApi());

var app = builder.Build();
app.MapGeneratedRemoteEndpoints(RemoteAccess.RequireAuthorization);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // GET /openapi/v1.json
}
```

The transforms make the description match what travels:

- Property names are the C# names (PascalCase), and so are the required names.
- A value object is described as its wrapped value, with the limits the generator knows: the maximum length of a string, and the range a decimal's precision and scale allow.
  The rules you write in `OnValidate` are not described.
- `RowState` and `ConcurrencyMode` are strings limited to their declared names.
- A generated type allows no other properties (`additionalProperties: false`).
- Each operation's `operationId` is `{tag}_{operation}`, such as `Customer_GetById`.
- The column values in the `Insert`, `Update` and `Save` responses are described per entity (`{entity}Values`), and the `Saved` and `Unsaved` lists of a graph save list the rows of every entity the save can reach.
- The rows of a named query that loads parent references are described by a component of the operation (`{tag}_{query}Row`): the entity's schema plus each loaded parent reference, as the parent's schema or `null`.
  A parent reference is not required, since a null one is not written.
- The body of `GetById`, and of a named query that returns a single row or a nullable value, may be `null`.
- An excluded unbounded binary column may be `null`, as it never travels as a value.
- A `DateTime` has no `date-time` format, since it travels without an offset.
  A `DateTimeOffset` keeps the format.
- A row of a `SaveMany` request may be `null`: the server skips it and answers it with `null` at the same position.

**Serve the description only while developing.**
The generated endpoints are meant for a trusted network (see [Authorization and the network boundary](#authorization-and-the-network-boundary)), and the description lists every table and column they reach.

**A client generated from the description still needs to know three things the schemas cannot say.**

- Large numbers: a `long` beyond 2^53 and a `decimal` travel as JSON numbers, and a JavaScript client that reads them as `number` loses digits.
- `DateTime`: it travels without an offset or `Z`, and the server stores it as written.
- Graph saves: the meaning of `RowState` and matching the `Saved` and `Unsaved` rows to the sent rows by position are described in [What travels over the wire](#what-travels-over-the-wire), and the 409 a conflict answers with, which a client reloads and retries after, in [How errors are classified](#how-errors-are-classified).
  The description of the graph save operations says the same in short.

**Mapping the endpoints twice in one app puts the same `operationId` on two operations.**
The routing does not mind, since the generated endpoints carry no endpoint name.
To keep each description unique, give each prefix a document of its own:

```csharp
builder.Services.AddOpenApi("internal", options =>
{
    options.AddGeneratedRemoteOpenApi();
    options.ShouldInclude = description =>
        description.RelativePath?.StartsWith("internal/", StringComparison.Ordinal) == true;
});
```

A page to try the operations out, such as Scalar or Swagger UI, is a package of its own: point it at the URL `MapOpenApi` serves.

#### Known limitations

- An endpoint of your own that returns a generated type shares its schema, so it is described in the wire form as well.
- The order of the components follows the server's culture, since the package sorts them that way.

## Switching the backend in a desktop app

A desktop app can pick where its data lives from a setting, using only the registrations the generated code already has.
This section builds one with three modes: the server over HTTP, a direct connection to SQL Server, and the local SQLite database alone.
In every mode, [bidirectional sync](#bidirectional-sync-support---generate-sync-support) keeps the local SQLite database in step with the server.
The build is a multi-target one (`--repository-dialects sqlserver,sqlite`) with `--generate-sync-support` and `--generate-remote-services`.
The example uses the QuickER repositories, because the registrations of the EF Core and in-memory repositories have no keyed form.

### Which type to depend on

**Code that should work in every mode depends on `I{Entity}RemoteRepository`.**
The HTTP client registers only that contract.
The SQL Server and SQLite registrations register `I{Entity}Repository` and hand back the same instance as `I{Entity}RemoteRepository` within a scope.
What `I{Entity}Repository` adds (`Query()`, raw SQL, and bulk insert) does not cross the network (see [Remote-capable interfaces](#remote-capable-interfaces---generate-remote-contracts)), so code that needs it works against the local database, under its own key.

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
`AddGeneratedSyncEngine` wraps the connection factory registered under the local key, so that registration has to be there already (see [Wiring it up](#wiring-it-up)).
The keys are the ones the other examples on this page use: `"server"` for the side the app works against, `"local"` for the SQLite database that sync keeps.
The sync sources and `SyncEngine` have no key, because a container holds one engine.

**The consumers do not see the mode.**
A screen that works against the server asks for `[FromKeyedServices("server")] I{Entity}RemoteRepository`, and in local-only mode it gets the local database through the same type.
A screen that reads the synced data on the device asks for `[FromKeyedServices("local")] I{Entity}Repository`.

**In local-only mode, `"server"` opens its connections through the local connection factory.**
That is the factory `AddGeneratedSyncEngine` wraps: every connection it hands out, as it opens, puts the sync triggers in place and clears the flag the triggers check if it was left set (see [How local edits are captured](#how-local-edits-are-captured)).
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

## Runtime package reference mode (--use-runtime-packages)

By default, the generated code is self-contained inline output that includes the runtime, meaning the schema-independent fixed code.
Specifying `--use-runtime-packages` omits the fixed code and relies instead on references to the following NuGet packages.
The required PackageReference is described in the generation header and the CLI output; add it to the csproj by hand.

| Package | Contents | Third-party dependencies |
|---|---|---|
| `QuickER.Runtime` | Shared foundation and dialect-neutral contracts | None |
| `QuickER.Runtime.SqlServer` | QuickER's SQL Server dialect engine | Microsoft.Data.SqlClient |
| `QuickER.Runtime.Sqlite` | QuickER's SQLite dialect engine | Microsoft.Data.Sqlite, SQLitePCLRaw.bundle_e_sqlite3 |
| `QuickER.Runtime.EntityFrameworkCore` | EF Core shared parts | Microsoft.EntityFrameworkCore.Relational |
| `QuickER.Runtime.InMemory` | The in-memory engine (for tests) | None |
| `QuickER.Runtime.AspNetCore` | The fixed server-side engine behind the generated remote endpoints | ASP.NET Core (a `FrameworkReference`, not a NuGet dependency) |
| `QuickER.Runtime.Sync` | The bidirectional sync engine (change tracking, table descriptors, conflict types) | None |

Every package except `QuickER.Runtime` also declares a dependency on `QuickER.Runtime` itself, so that is what nuget.org shows alongside the third-party packages above.

The package version and the tool version are published in lockstep, at the same version, so use the same version for both.
While the project is on 0.x, compatibility between minor versions is not promised (see the versioning policy in [CONTRIBUTING](../CONTRIBUTING.md)).
Schema-dependent items such as the DI-registration extensions, `QuickErDbContext`, and per-entity implementations are always emitted on the generation side, even in this mode.

### How generated files map to the packages (split output)

With file splitting, the fixed runtime and the schema-dependent code go into separate files, and the fixed-runtime files correspond one-to-one with the packages.
The naming follows a single rule: the file name and the namespace suffix are the suffix of the package name (`Runtime.SqlServer.g.cs` → namespace `{Runtime}.SqlServer` → package `QuickER.Runtime.SqlServer`).
`{Runtime}` below is the runtime namespace, `{RootNamespace}.Runtime` by default.

| Generated file (namespace) | Corresponding package | Contents |
|---|---|---|
| `Runtime.g.cs` (`{Runtime}`) | `QuickER.Runtime` | The shared foundation (base classes, attributes, VO bases, JSON converters) plus the dialect-neutral contracts (`IRepository`, the query pipeline, the remote client fixed part) |
| `Runtime.SqlServer.g.cs` / `Runtime.Sqlite.g.cs` (`{Runtime}.{dialect}`) | `QuickER.Runtime.SqlServer` / `QuickER.Runtime.Sqlite` | The dialect engine (repository base, expression-tree translation, executor, connection factory) |
| `Runtime.EntityFrameworkCore.g.cs` (`{Runtime}.EntityFrameworkCore`) | `QuickER.Runtime.EntityFrameworkCore` | EF Core shared parts (the `TContext : DbContext` generic repository base, VO translation plugins) |
| `Runtime.InMemory.g.cs` (`{Runtime}.InMemory`) | `QuickER.Runtime.InMemory` | The in-memory foundation (store, repository base, save staging) |
| `Runtime.AspNetCore.g.cs` (`{Runtime}.AspNetCore`) | `QuickER.Runtime.AspNetCore` | The fixed server-side engine (`RemoteServerEngine`: request reading, error classification, the error-detail exposure policy, the binary streaming helpers, and the generic endpoint mapping for CRUD, the graph saves, the uniqueness pre-check, and each binary column) |
| `Runtime.Sync.g.cs` (`{Runtime}.Sync`) | `QuickER.Runtime.Sync` | The sync engine (`SyncEngine`, `SyncTable<,>`, `SyncTableDescriptor<,>`, the change tracking `SyncLocalTracking` and `SyncLocalTrackingGuard`, the options, results, and conflict types; with remote services, the sync envelopes and the HTTP source) |
| `Repositories.g.cs`, `Repositories.SqlServer.g.cs` / `Repositories.Sqlite.g.cs` / `Repositories.EntityFrameworkCore.g.cs` / `Repositories.InMemory.g.cs` / `Repositories.Sync.g.cs` / `Repositories.Http.g.cs`, `RemoteServer.g.cs` | None; always generated | Schema-dependent code only: per-entity contracts and implementations, DI registration, `QuickErDbContext` and its Fluent configuration, projection DTOs, the per-entity endpoints (`GeneratedRemoteEndpoints`), the per-table sync descriptors, differential sources, and sync DI registration. With remote services, the HTTP client (`Http{Entity}RemoteRepository` and its DI registration) is split into its own `Repositories.Http.g.cs`, keeping the contract file pure interfaces, and the namespace stays the contract namespace, so type names do not change |

`Runtime.g.cs` is always there, while the files below it are emitted only for a feature you actually enabled.
The dialect files come with the QuickER Repository, the EF Core file with `GenerateEfCoreRepositories`, the in-memory file with `GenerateInMemoryRepositories`, the ASP.NET Core file with `GenerateRemoteServices`, and the sync file with `GenerateSyncSupport`.
That is exactly the same set of packages you would have to reference.

Because of this layout, `--use-runtime-packages` means exactly one thing.
**No `Runtime*.g.cs` is emitted at all, and the `using` directives in the generated code point at the fixed package namespaces (`QuickER.Runtime`, `QuickER.Runtime.SqlServer`, and so on) instead of `{Runtime}…`.**
The `Repositories*` files are the same either way, since turning the mode on or off does not change their contents.

Note that the file and namespace suffix `EntityFrameworkCore` is about matching the package name.
The C# type names are not aligned with it: `EfCore{Entity}Repository`, `QuickErDbContext`, `AddGeneratedEfCoreRepositories`.

`Entities.g.cs`, `ValueObjects.g.cs`, `EditModels.g.cs`, and `Mappers.g.cs` are schema-dependent in their entirety and are unchanged by this mode.
`RemoteServer.g.cs` is schema-dependent too.
With split output the fixed engine behind it lives in `Runtime.AspNetCore.g.cs`, or in `QuickER.Runtime.AspNetCore` in package mode, and the file itself holds only the per-entity endpoints and the `OnServerError` hook.
With non-split inline output the engine is embedded in `RemoteServer.g.cs` itself.
Either way it stays a separate file, because it needs the ASP.NET Core `FrameworkReference`, while all the other files above are concatenated into one with non-split generation.

## Layered folder output (--layered-output)

`--layered-output` (config key `LayeredOutput`, default OFF) sorts the split files into layer subfolders under the output directory, so that each layer can be its own project.
That is a DDD-style domain, presentation, and infrastructure split, plus a server project when remote services are generated.
It implies `SplitFilesByCategory`, because a single file cannot be split across folders.

The bucket-to-layer mapping is fixed.

| Layer (default folder) | Files |
|---|---|
| Domain (`Domain/`) | `Entities.g.cs`, `ValueObjects.g.cs`, `Repositories.g.cs` (the contracts), `Runtime.g.cs` (inline runtime) |
| Presentation (`Presentation/`) | `EditModels.g.cs`, `Mappers.g.cs` |
| Infrastructure (`Infrastructure/`) | `Repositories.SqlServer.g.cs` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.Sync` / `.Http` and the matching `Runtime.{...}.g.cs` fixed-infrastructure files |
| Server (`Server/`) | `RemoteServer.g.cs`, `Runtime.AspNetCore.g.cs` (they need the ASP.NET Core `FrameworkReference`, so they cannot live in a plain class library) |
| Output directory root | The API reference (`*.g.md`), which belongs to no csproj. `--api-docs-subdir` can move it into a subfolder such as `docs`, independently of the layers |

Each layer's folder can be overridden with `--domain-layer-dir` / `--presentation-layer-dir` / `--infrastructure-layer-dir` / `--server-layer-dir` (config keys `DomainLayerDirectory`, `PresentationLayerDirectory`, `InfrastructureLayerDirectory`, `ServerLayerDirectory`).
A value is a relative path under the output directory and may have several segments (`MyApp.Domain/Generated`), so you can point the output directory at your solution's source folder and generate straight into the layer projects.
Absolute paths, drive letters, `.` and `..`, empty segments, characters not allowed in file names, whitespace at the start of a segment, a `.` or whitespace at the end of a segment, `~`, reserved device names (`CON` and so on), and segments longer than 255 characters are rejected as a generation error (the error names the rule), and a blank value falls back to the default folder name.

**The default namespaces follow the layer folders**, so folders and namespaces stay aligned.
Each layer's namespace root is its folder path with the separators turned into dots (folder `MyApp.Domain/Generated` gives the root `MyApp.Domain.Generated`), which matches the "project folder name = RootNamespace" csproj convention.
The buckets hang under it as `{root}.{suffix}`.

| Layer (folder `MyApp.Domain` etc.) | Namespaces |
|---|---|
| Domain | `MyApp.Domain.Entities` / `.ValueObjects` / `.Repositories` (contracts) / `.Runtime` |
| Presentation | `MyApp.Presentation.EditModels` / `.Mappers` |
| Infrastructure | `MyApp.Infrastructure.SqlServer` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.Sync` / `.Http`, where the fixed-infrastructure file (`Runtime.SqlServer.g.cs` etc.) and the per-entity file (`Repositories.SqlServer.g.cs` etc.) of each family share one namespace |
| Server | `MyApp.Server.RemoteServer` / `.AspNetCore` |

The explicit namespace options (`EntityNamespace`, `RepositoryNamespace`, and so on) win over the derivation.
A layer folder that cannot form a C# namespace, one with a hyphen for instance, is a generation error, unless every namespace in that layer is set explicitly.
In plain split output the dialect implementations hang under the contract namespace (`{contracts}.SqlServer`), a domain namespace, even when they live in another project.
With layered output they sit under the infrastructure root instead.
In layered output, `RootNamespace` does not appear in the derived defaults, since the layer folders take its place.

Points worth knowing about layered output:

- **Only namespaces, file placement, and the fixed runtime's visibility change.**
  Apart from the `namespace` declarations and `using` directives, the schema-dependent code is identical to plain split output, and the API reference (`.g.md`) shows the actual, derived namespaces.
  The fixed runtime (`Runtime*.g.cs`) is emitted with `public` visibility, because the layers are separate assemblies, so the runtime surface follows the same rule as the NuGet packages, which publish the same types as `public` for the same reason.
  The generated projects therefore build with plain project references, and no `InternalsVisibleTo` is needed.
- The repository contracts sit in the domain layer as DDD-style ports.
  The presentation project, where edit models check uniqueness through `I{Entity}Repository`, only needs a reference to the domain project, and infrastructure implements the domain's contracts.
  The resulting project references are `presentation → domain ← infrastructure ← server`, and the server project also references infrastructure to wire up DI.
- The inline runtime (`Runtime.g.cs`) goes into the domain layer, mirroring package mode.
  With `--use-runtime-packages` the domain project references `QuickER.Runtime` instead, and the other layers see the runtime transitively either way.
- Switching the mode, or renaming a layer folder or the subfolder, does not delete files written to the previous location; remove them yourself.

The project references between the layers run like this:

```mermaid
flowchart LR
  pres["Presentation (edit models, mappers)"] --> dom["Domain (entities, value objects, repository contracts, inline runtime)"]
  infra["Infrastructure (repository implementations and fixed infrastructure)"] --> dom
  srv["Server (RemoteServer.g.cs, Runtime.AspNetCore.g.cs)"] --> infra
  srv --> dom
```

## The generated-code subfolder (--code-subdir)

`--code-subdir` (config key `CodeSubdirectory`, unset by default) puts the generated code (`.g.cs`) one level deeper: below the layer folder with layered output, and below the output directory without it.
It works in every output mode (single file, split, layered) and exists to keep generated and hand-written code apart inside one project.

**It never affects namespaces.**
Unlike a layer folder, this value does not feed the namespace derivation, which is what lets a hand-written partial class sit in the parent folder under the same namespace as the generated one.

```
MyApp.Domain/                        <- --domain-layer-dir
  Generated/                         <- --code-subdir
    Entities.g.cs                    namespace MyApp.Domain.Entities
    Repositories.g.cs                namespace MyApp.Domain.Repositories
  OrderEntity.Rules.cs               namespace MyApp.Domain.Entities (hand-written partial)
  Services/                          <- hand-written
MyApp.Infrastructure/
  Generated/
    Repositories.SqlServer.g.cs      namespace MyApp.Infrastructure.SqlServer
    Runtime.SqlServer.g.cs
EcOrder.g.md                         <- does not follow the subfolder (see below)
```

SDK-style projects glob `**/*.cs`, so digging a subfolder needs no csproj change.
What you gain is folder-level handling: wiping and regenerating in one go, or excluding the folder from analyzers.

The value may have several segments (`Generated/QuickER`).
The same forms as for the layer folders are a generation error, but **it does not have to be a valid C# identifier** because it never reaches a namespace, so `generated-code` works.
The API reference (`.g.md`) does not follow it, because the only thing that decides where the documentation goes is `--api-docs-subdir`.

In the GUI it sits in the generation dialog's "Output destination" card, on the row right below the output path, as the "Subfolder" box.
It is independent of the output mode and the layered-output checkbox.

## API reference (.g.md)

You can additionally output an API-reference Markdown that shares the base name of the generated code.
Enable it with the "Output an API reference (.g.md)" checkbox in the GUI's generation dialog, or the CLI's `--generate-api-docs` flag (default OFF).
It can always be chosen independently of the DB-access selection (None / QuickER Repository / EF Core Repository).

When enabled, the Markdown shares the base name of the `.g.cs`: the English version is `.g.md` and the Japanese version is `.ja.g.md`, so `EcOrder.g.cs` gives `EcOrder.g.md` / `EcOrder.ja.g.md`.
In per-category split mode they become the fixed names `ApiDocs.g.md` / `ApiDocs.ja.g.md`, in the same style as the fixed names such as `Entities.g.cs`.
The contents are as follows.

- A list of entities and, for each entity, a property table including the DB type token, such as `string(50)` / `decimal(10,2)`
- The repository contracts (`IRepository<TEntity, TKey>` and the per-entity interfaces), included only in a configuration that generates the Repository contracts
- Usage examples of DI registration, CRUD, and queries, likewise included only in a configuration that generates the Repository contracts (these sections are omitted when DB access is "None")
- A generated-file layout table

The language is chosen with the GUI's "Language" option (English / Japanese / Both), or the CLI's `--api-docs-lang` flag (config key `ApiDocsLanguage`, values `English` / `Japanese` / `Both`, default `English`, requires `--generate-api-docs`).

| `ApiDocsLanguage` | Files written |
|---|---|
| `English` | `EcOrder.g.md` |
| `Japanese` | `EcOrder.ja.g.md` |
| `Both` | `EcOrder.g.md` and `EcOrder.ja.g.md` |

The Japanese version keeps the `.ja.g.md` name even when it is the only one written, so switching the language never renames a file.
Both versions have the same structure and contents; only the headings and prose differ.
In the settings file the value is a name and is case-insensitive (`"ApiDocsLanguage": "Japanese"`).

By default the Markdown lands in the output directory itself.
`--api-docs-subdir` (config key `ApiDocsSubdirectory`) moves it into a subfolder, as a relative path under the output directory, such as `docs`; several segments are allowed, and absolute paths and `..` are rejected.
This works in every output mode, and with layered output it keeps the documentation out of the layer projects.

The file name can be changed with `--api-docs-file` (config key `ApiDocsFileName`), so `--api-docs-file Api.md` yields `Api.g.md`, and `Api.ja.g.md` for the Japanese version.
The extension is normalized to `.g.md`, so `Api`, `Api.md`, and `Api.g.md` all give the same result; overwriting is restricted to `.g.md` / `.g.cs`, so the extension is not left to the input.
An explicit name wins in every output mode, and when it is blank you get the derived name: the output file base name, or `ApiDocs.g.md` when files are split.
Only a file name is accepted, and a value containing path separators is a generation error, because choosing the folder is `--api-docs-subdir`'s job.
In the GUI it is the "Output file name" box below the "Output subfolder" box, and when that box is empty, the name that will actually be used is shown in grey, following the output file name, the output mode, and the language.

`.g.md` / `.ja.g.md` are auto-generated files.
They are overwritten on regeneration, so do not edit them directly.

## The generated file header

Every generated `.g.cs` file starts with three lines:

```csharp
// <auto-generated />
// Generated by QuickER 0.2.0
// Content hash: sha256:3f7a…
```

The first line tells the compiler, analyzers and formatters (CSharpier among them) to leave the file alone.
The second records the QuickER version that produced the file, and the API reference carries the same line as an HTML comment.
The third lets QuickER tell whether the file has been edited by hand since it was generated.

### Regenerating over edited files

Before writing, QuickER checks every `.g.cs` it is about to replace.
If any of them has been edited by hand, nothing is written until you decide:

| Entry point | When edited files exist | To overwrite them |
|---|---|---|
| GUI | A confirmation lists the edited files; Cancel writes nothing | Choose OK |
| CLI (`generate` / `scaffold`) | The edited files are listed on stderr, nothing is written, and the exit code is `2` | Add `--force` |
| MCP (`generate_csharp`) | The call fails and lists the edited files | Pass `force: true` |

To keep a change, put it in a separate file rather than in the `.g.cs` itself: a `partial` class next to the generated one.

### What counts as an edit

The hash is computed over the file with three things removed:

1. The version and hash lines
2. Whitespace, line endings, and a byte-order mark
3. A comma directly before `}`, `)` or `]`

Reformatting (CSharpier, the IDE's Format Document, git's line-ending conversion) and upgrading QuickER are therefore not edits.
It follows that a change touching only whitespace, including whitespace inside a string literal, is not detected either.

A file without a hash line is not checked and is overwritten, such as one generated by an earlier QuickER or one whose header was removed.
The API reference (`.g.md`) is not checked.
The hash is there to catch accidents, not tampering: anyone can recompute it.

## Coexisting with an existing codebase

A running system already has entity and data-access assets, hand-written or scaffolded.
After you get a diagram via DB import, there are stages of pairing those assets with the generated code, and **stopping at any stage is a valid setup**.

- **Coexistence without generation**: use the diagram only for review, definition-document output, and diff sync, and never touch the code.
  Your existing data layer stays as it is.
  The value of a single source of truth for the schema is already available even at this stage: definition documents you can regenerate from the diagram whenever it changes, and diff detection against the DB.
- **Coexistence with basic generation only**: generate just Entity / EditModel / Mapper with DB access "None" and use them around your screens.
  Data access remains your existing asset, and the generated code takes no part in reads or writes.
- **Gradual adoption starting from new features**: use the generated QuickER Repository (or the EF Core Repository) only for newly built features, and migrate existing code when you touch it.
  The generated code is plain ADO or EF Core access to the same schema, so it can share the database with your existing data layer; designing the transaction boundaries and connection management across the two remains your responsibility.
  If your system is EF Core code-first, the generated `QuickErDbContext` connects to the existing schema only and takes no part in migrations, so it can live alongside your existing DbContext, the common pattern of multiple contexts over one database.

Two practical notes for coexistence:

- **Separate by namespace**: keep `RootNamespace`, and if needed the output project, apart from your existing code, and same-named classes can coexist.
  Where you use both, distinguish them with a namespace qualification or a `using` alias.
- **The way to bring existing assets into a diagram is DB import**: the GUI's "Import Code" (C# reverse) only accepts a `.g.cs` that QuickER generated with `IncludeDataAnnotations` ON, and hand-written POCOs are not eligible.
  Bring the structure of existing assets in from the live database, not from the code (see [Database round-tripping](database.md)).

## License note

The code-generation engine (`QuickER.CodeGen.CSharp` / `CodeGen.UI` / `Cli`) is covered by [PolyForm Noncommercial 1.0.0](../LICENSE-NC.md) plus additional grants.
Thanks to those grants, **the current releases are free for everyone, including commercial use**.
For the licensing and distribution policy, including possible future paid licensing, see the [licensing guide](../LICENSING.md).

**The generated code and the runtime packages (MIT) belong to you as part of your deliverable.**
[LICENSE-NC.md](../LICENSE-NC.md) grants everyone a perpetual, irrevocable license to use, modify, distribute, and sell generated output for any purpose, with no attribution required.
