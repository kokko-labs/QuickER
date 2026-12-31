# Using the generated code

*English | [日本語](code-generation.ja.md)*

This document describes the structure of the C# code QuickER generates and how to use it.
It assumes you write .NET and know your way around C# and either ADO.NET or EF Core.
For how to run generation, see the [CLI reference](cli.md); for a working example, see [samples/ec-order](../samples/ec-order).

## Contents

This document is split into the pages below.
Start with [What gets generated](#what-gets-generated) on this page, then read the pages on saving, on repositories and queries, and on backends.
Read only the parts you need from the other pages.
Value objects and the options that add capabilities or change the shape of the output are all off by default, so you can skip the sections for the options you do not turn on.

**This page**

- [What gets generated](#what-gets-generated)
- [Runtime package reference mode (`--use-runtime-packages`)](#runtime-package-reference-mode---use-runtime-packages)
- [Layered folder output (`--layered-output`)](#layered-folder-output---layered-output)
- [The generated-code subfolder (`--code-subdir`)](#the-generated-code-subfolder---code-subdir)
- [API reference (`.g.md`)](#api-reference-gmd)
- [The generated file header](#the-generated-file-header)
- [Coexisting with an existing codebase](#coexisting-with-an-existing-codebase)
- [License note](#license-note)

**[Saving: edit models, graph save, hooks, and pre-checks](code-generation-saving.md)**

- [Edit model save workflow](code-generation-saving.md#edit-model-save-workflow)
- [Graph save (save parent and children in one call)](code-generation-saving.md#graph-save-save-parent-and-children-in-one-call)
- [Save hooks (`ISaveHook`)](code-generation-saving.md#save-hooks-isavehook)
- [Uniqueness pre-check (`CheckUniquenessAsync`)](code-generation-saving.md#uniqueness-pre-check-checkuniquenessasync)
- [Reference pre-check (`CheckReferencesAsync`)](code-generation-saving.md#reference-pre-check-checkreferencesasync)

**[Repositories and queries](code-generation-queries.md)**

- [QuickER Repository](code-generation-queries.md#quicker-repository)
- [Queries (expression tree → SQL)](code-generation-queries.md#queries-expression-tree--sql)
- [Graph fetch (`IncludeGraph`)](code-generation-queries.md#graph-fetch-includegraph)
- [Raw SQL escape hatch](code-generation-queries.md#raw-sql-escape-hatch)

**[Backends](code-generation-backends.md)**

- [EF Core mode (`GenerateEfCoreRepositories`)](code-generation-backends.md#ef-core-mode-generateefcorerepositories)
- [In-memory repositories for tests (`GenerateInMemoryRepositories`)](code-generation-backends.md#in-memory-repositories-for-tests-generateinmemoryrepositories)
- [Multi-target repositories (sqlserver + sqlite)](code-generation-backends.md#multi-target-repositories-sqlserver--sqlite)
- [Switching the backend in a desktop app](code-generation-backends.md#switching-the-backend-in-a-desktop-app)

**[Columns the database fills in](code-generation-columns.md)**

- [Comparing columns whose values the database produces](code-generation-columns.md#comparing-columns-whose-values-the-database-produces)
- [rowversion columns and optimistic concurrency](code-generation-columns.md#rowversion-columns-and-optimistic-concurrency)
- [Computed / generated columns](code-generation-columns.md#computed--generated-columns)
- [Columns the database numbers](code-generation-columns.md#columns-the-database-numbers)
- [Tables with triggers](code-generation-columns.md#tables-with-triggers)
- [Excluding unbounded binary columns (`ExcludeUnboundedBinaryColumns`)](code-generation-columns.md#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns)

**[Value objects and extension](code-generation-extending.md)**

- [Value objects (`GenerateValueObjects`)](code-generation-extending.md#value-objects-generatevalueobjects)
- [partial extension points](code-generation-extending.md#partial-extension-points)
- [Extending the generated base classes](code-generation-extending.md#extending-the-generated-base-classes)

**[Remote access](code-generation-remote.md)**

- [Remote-capable interfaces (`--generate-remote-contracts`)](code-generation-remote.md#remote-capable-interfaces---generate-remote-contracts)
- [Remote services (`--generate-remote-services`)](code-generation-remote.md#remote-services---generate-remote-services)

**[Bidirectional sync](code-generation-sync.md)**

- [Bidirectional sync support (`--generate-sync-support`)](code-generation-sync.md#bidirectional-sync-support---generate-sync-support)

## What gets generated

| Category | Contents |
|---|---|
| Entity | A POCO that corresponds to a table. UI-framework independent (no dependency on CommunityToolkit or the like). Carries `RowState` (Unchanged / Added / Updated / Removed), state-transition methods such as `MarkAdded()`, and navigation properties (parent reference / child collection). |
| EditModel | A model for screen editing, plus conversion to and from the Entity. Every column keeps two representations: the committed value and the on-screen input string (`BindingXxx`). |
| Mapper | A converter for Entity ⇄ EditModel. Loading is lossless (see below). |
| Value objects (optional) | A per-column value-object type such as `CustomerIdValue`. Emitted only when `GenerateValueObjects` is enabled (see [Value objects](code-generation-extending.md#value-objects-generatevalueobjects)). |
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

When type names clash, generation reports an error or a warning (see [Names generation refuses](#names-generation-refuses)).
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
Adding a second relationship between two tables therefore renames the navigations of the first one.

A relationship from a table to itself gets both navigations on the same class.
The children follow the rules above: the plural of the table (`category.Categories`), or `NodesByParent` and `NodesByOrigin` when the table references itself twice.
The parent reference is always named after its foreign-key column, even with a single relationship, so `parent_id` becomes `category.Parent`.
When the class already has a member with that name, the table's singular is appended (`ParentCategory`).
A member inherited from a generated base class counts too, so `owner_id` becomes `OwnerCategory` rather than `Owner`.
When both names are taken, generation stops with an error that names the foreign-key column; rename that column or the one it clashes with.

Relationships in both directions between two tables keep their table-based names unless those names would clash in one class.
For example, a one-to-one relationship from `customers` to `profiles` and another from `profiles` to `customers` would both give `customers` a member `Profile`.
Only then are all the relationships between the two tables named after their foreign-key columns, in both directions (`customer.Profile` and `customer.ProfileByCustomer`).
Two one-to-many relationships in opposite directions do not clash and keep their names (`customer.Profiles` and `customer.Profile`).

Two foreign keys that join the same child column to the same parent column are the same foreign key defined twice, and role names cannot tell them apart.
Generation stops with an error that names both constraints; delete one of them.

The XML documentation comment of a navigation property shows the description of the table at the other end, or `The {table} table` when that table has none, followed by the kind of navigation in parentheses.
When a table has two or more navigations to the same table, the parentheses also name the foreign-key column, as in `The users table (reference to the parent side, linked by the entry_user_id column)`.

### Names generation refuses

DDL can be written for the names below, but generating C# code stops with an error.
The error names the table and column; rename it and generate again.
The diagram editor and the AI tools refuse these names as you enter them, whatever the "When" column says (see [Names the diagram refuses](er-editor.md#names-the-diagram-refuses)).
Generation stops for the names that remain: imported names, names in a diagram you saved earlier, and names that a change to a relationship made clash.

Generation refuses each name in this table on its own.
The same applies to another spelling that gives the same C# name (`RawSql`) and to the plural of a table name (`raw_sqls`).

<!-- refused-names: single -->
| Kind | Name | When | Reason |
|---|---|---|---|
| Table | `entity` | Always | Nothing is left to name the repository after the suffix `Entity` is removed |
| Table | `raw_sql`, `raw_sql_mapper` | Always | The mapper takes the name of the runtime type `RawSqlMapper` |
| Table | `all`, `finalize`, `get_hash_code`, `get_type`, `memberwise_clone`, `to_string` | Two-way sync is generated | The class that lists the synchronized tables already has a member of that name |
| Column | `row_state` | Always | It takes the name of the row state, and saving would read the column value as the state |
| Column | `rowstate` | Always | Its name differs from the row state `RowState` only in case, and reading or writing the row as JSON would fail |
| Column | `begin_edit_core`, `collect_view_only_columns`, `edit_model_columns`, `end_edit_core`, `on_begin_edit`, `on_cancel_edit`, `on_cancel_edit_core`, `on_end_edit`, `on_validate`, `validate_self` | Always | Every edit model declares a member of that name |
| Column | `get_next`, `get_previous`, `move_core`, `parent_collection` | Always | It hides the member that an edit model uses for its position in a list, so you could no longer call that member |
| Column | `sql_parameter` | Always | The value object takes the name of the runtime type `SqlParameterValue` |
| Column | `check_references_async`, `validate_uniqueness_async` | Repositories are generated | The edit model declares a pre-check of that name |
| Column | `uniqueness_constraints` | The table has a unique constraint | The edit model declares its list of constraints under that name |
| Column | `register_children` | The table has a child table | The edit model declares the member that registers its children under that name |
| Column | `parent_model` | The table has exactly one parent table | The edit model declares the member that points to its parent under that name |
| Column | `default_display_name` | The table has a description | The entity declares its display name under that name |

A name in a column row is also refused for the table at the other end of a relationship when it gives a navigation property of the same name.
For example, giving the table `row_state` a child table makes the property `RowState` of the child class clash.

Each name in the next table works on its own; the combination gives the same name twice, or two names that differ only in case.
The parentheses in an example say where that name is.

<!-- refused-names: combinations -->
| Combination | Example | Name that clashes | Generation |
|---|---|---|---|
| Two tables with the same singular | `product` and `products` | `ProductEntity` | Stops |
| A table and the edit model of another table | `order` and `order_edit_model` | `OrderEditModel` | Stops |
| A table and the repository contract of another table | `order` and `i_order` | `IOrderRepository` | Stops |
| A table and the entity class of another table | `order` and `order_entity` | `OrderEntity` | Stops |
| A table and the mapper of another table | `order` and `order_mapper` | `OrderMapper` | Stops |
| A table and the remote contract of another table | `order` and `order_remote` | `IOrderRemoteRepository` | Stops |
| A table and the remote client of another table | `order` and `http_order_remote` | `HttpOrderRemoteRepository` | Stops |
| A table and the in-memory repository of another table | `order` and `in_memory_order` | `InMemoryOrderRepository` | Stops |
| A table and the EF Core repository of another table | `order` and `ef_core_order` | `EfCoreOrderRepository` | Stops |
| Two tables whose generated names differ only in case | `order_item` and `orderitem` | `OrderItem` and `Orderitem` | Stops |
| Two columns of one table that give the same name | `user_id` and `user-id` | `UserId` | Stops |
| Two columns of one table whose generated names differ only in case | `user_id` and `userid` | `UserId` and `Userid` | Stops |
| A column and the input property of another column | `name` and `binding_name` | `BindingName` | Stops |
| A column and the change hook of another column | `name` and `on_name_changed` | `OnNameChanged` | Stops |
| A column and the class of its table | `orders` (table) and `order_entity` | `OrderEntity` | Stops |
| A column and a navigation property | `customers` (parent table) and `customer` | `Customer` | Stops |
| A column and a navigation property whose generated names differ only in case | `order_types` (parent table) and `ordertype` | `OrderType` and `Ordertype` | Stops |
| Two table names without a letter or digit | `---` and `***` | `GeneratedEntity` | Stops |
| Columns of different tables whose generated names differ only in case | `user_id` and `userid` | `UserIdValue` and `UseridValue` | Warns |

The code generated for a combination that only warns works as it is.
You can also enter such names in the diagram.
Spelling the names the same way removes the warning.

The columns `display_name` and `get_display_name` do not stop generation.
It leaves the display name support out of that class and reports a warning.
You can enter these two in the diagram as well.

Generation also stops when a type name made from a table, a column or the result type of a named query clashes with a namespace of the output.
This happens only when the output has two or more namespaces.
For example, with `RepositoryNamespace` set to `App.Data` and `EntityNamespace` to `App.Data.Models`, a result type named `Models` and the namespace would both be `App.Data.Models`.
The error names the type and the namespace, so rename one of them.
You can enter such a name, because the answer depends on the output settings.

Each DBMS also has rules for the length and characters of a name (see [Identifier length limits](database.md#identifier-length-limits)).
Table names that start with `quicker_sync_` are for QuickER itself, so the diagram editor and the AI tools refuse them (see [What the import looks at](database.md#what-the-import-looks-at)).

### Logical constraints

A relationship or unique constraint marked logical in the diagram (see [Logical constraints](database.md#logical-constraints)) is generated like a real one: it gets the same navigations, `Include` and graph save.
The difference is that the database does not hold it.

- The attributes carry the flag: `[NavigationReference(..., IsLogical = true)]` on both navigations of a logical relationship, and `[UniqueConstraint(..., IsLogical = true)]` on a logical unique constraint.
  C# reverse reads the flag back (see [Import and export](import-export.md#c-code-cs)).
- Only the application checks a logical unique constraint.
  `CheckUniquenessAsync`, the duplicate check inside an edit model's collection and `ValidateUniquenessAsync` count it, while the database accepts a duplicate.
  The in-memory store accepts a duplicate too, as the database would.
- `CheckReferencesAsync` counts a logical foreign key, since its child rows still use the row's values (see [Reference pre-check](code-generation-saving.md#reference-pre-check-checkreferencesasync)).
- A synchronization run does not explain a refused write by a logical constraint (see [Conflicts](code-generation-sync.md#conflicts)).

> **Known limitation**: the generated `QuickErDbContext` configures a logical relationship (`HasOne` / `HasMany` with `HasForeignKey`) and a logical unique constraint (`HasIndex(...).IsUnique()`) as it does a real one, because navigations, `Include` and the ordering of a save need them.
> EF Core cannot keep a relationship without its foreign key, so `EnsureCreated` and migrations, which QuickER does not use, would create both constraints in the database.
> The logical foreign key they create is `NO ACTION`, whatever action the diagram declares.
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
MySQL makes a `zerofill` column unsigned even without `unsigned`, so such a column maps to an unsigned C# type (`int zerofill` to `uint`, `tinyint(1) zerofill` to `byte`).

PostgreSQL's `serial`, `bigserial` and `smallserial` map to `int`, `long` and `short`, and MySQL's `serial` maps to `ulong`.
Generated code writes a value to such a column too, so your application decides the value (see [Columns the database numbers](code-generation-columns.md#columns-the-database-numbers)).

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

**A row whose array column holds a value with two or more dimensions cannot be read** (Npgsql throws `InvalidCastException`).
The C# type is a one-dimensional array, while PostgreSQL does not hold a column to the number of dimensions it was declared with, so even an `integer[]` column can hold a two-dimensional value.
When the elements are a C# value type (`int`, `DateTime` and the like), a row whose value holds a NULL element cannot be read either.
Arrays of strings and byte arrays (`text[]`, `bytea[]` and the like) can hold NULL elements.
Generation names array columns in an information diagnostic, and columns declared with two or more dimensions (`integer[][]`, `integer[3][3]`) in a warning.
Store data with two or more dimensions in a `jsonb` column.

SQLite's REAL affinity (`REAL`, `FLOAT`, `DOUBLE` and the other type names SQLite treats that way) holds an 8-byte double, so a single-precision `float` would drop the low digits of the value on every read and write.

A SQLite `decimal` column maps to `decimal` with its precision and scale, but SQLite holds the values in NUMERIC affinity.
A value with more than about 15 significant digits is stored rounded, and a value near the end of the `decimal` range cannot be read back once stored (see [SQLite decimal columns](database.md#sqlite-decimal-columns)).

PostgreSQL's `interval`, `cidr` and `inet` map to the types the driver (Npgsql) returns.
It cannot read them as strings.
**A row whose `interval` column holds a value with years or months (`'1 mon'`, `'1 year'`) cannot be read**: a `TimeSpan` has neither, and Npgsql throws `InvalidCastException`.
Values made of days and time only are read and written as usual.
PostgreSQL accepts months even in an `interval day to second` column, so generation names every `interval` column in an information diagnostic.
Columns that keep only years and months (`interval year`, `interval month`, `interval year to month`) are named in a warning.
A row with anything but zero in such a column cannot be read, and a `TimeSpan` you write loses its days and time and is stored as zero without an error.
Keep a number of months in an integer column.
**Reading an `inet` value as `IPAddress` drops its netmask** (the `/24` in `192.168.0.1/24`), as Npgsql does by default.
**`inet` columns are left out of edit models and value objects** (an edit model is one text input per column and has no way to build an `IPAddress` from the input).
As with array columns, generation names those columns, and a UNIQUE constraint that contains one is left out of the edit model's duplicate check.

The QuickER Repository for SQLite cannot write a value to a `cidr`, `inet` or array column (the SQLite driver does not take these types, and the write throws an exception).
A `cidr` column can be saved as NULL and a value already in it can be read, but the duplicate and reference checks of a row that has a value throw an exception.

PostgreSQL's `date`, `timestamp`, `time with time zone`, `json`, `jsonb` and `xml` columns, and arrays of them, get their column type declared in EF Core mode, so EF Core can write them (see [EF Core mode](code-generation-backends.md#ef-core-mode-generateefcorerepositories)).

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
  Apart from the `namespace` declarations, the `using` directives and the namespace of a type written with its full name, the schema-dependent code is identical to plain split output, and the API reference (`.g.md`) shows the actual, derived namespaces.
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
