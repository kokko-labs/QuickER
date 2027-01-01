# Database round-tripping

*English | [日本語](database.ja.md)*

QuickER imports the schema of a live database into a diagram, detects the differences between the diagram and the database and applies a sync script, and generates DDL from the diagram.
Because the diagram and the database round-trip in both directions, running an import and a diff sync lets you see how far the diagram and the live database have drifted apart, and close the gap.

## Supported DBMS

All five dialects support schema import, diff sync, DDL generation and dialect switching.
How diff sync differs between them is listed in [Detected differences](#detected-differences).

| DBMS | Supported versions |
|---|---|
| SQL Server | 2016 and later |
| PostgreSQL | 13 and later |
| MySQL | 8.0 and later (MariaDB is not supported) |
| Oracle | 19c and later |
| SQLite | File DB |

Import and sync against live databases have real-DB integration tests (SQL Server / PostgreSQL / MySQL / Oracle use Testcontainers containers; SQLite uses a real file DB).
The container-based tests are skipped automatically where Docker is unavailable (including the Windows CI job).
The Linux CI job runs them against real containers in strict mode (`QUICKER_REQUIRE_DOCKER=1`), where a container that fails to start fails the test instead of skipping it.
Each DBMS is also verified against one representative version rather than across the whole supported range in the table.

## Schema import (DB → diagram)

The "DB Import" button on the toolbar opens the "Import from Database" connection dialog.

### Specifying the connection

- **Server-type DBMS**: specify the target DB, host, port (leave empty for the default port in the table below), database name, user name, and password.
  Only an empty port means the default; a value that is not a number or is outside 1 to 65535 is rejected by OK, *Test Connection*, and saving a profile (a typo never connects to another instance on the default port).
  With Microsoft Entra ID authentication (formerly Azure AD) on SQL Server, a user name signs in interactively, and leaving it empty uses the default credential chain (environment variables, managed identity and so on).
  The Oracle connection is built as EZConnect `host:port/service`
- **Encryption (SSL Mode)**: for PostgreSQL and MySQL, how strongly the connection requires TLS.
  It defaults to "Unspecified" mode, which leaves the keyword off the connection string and the decision to the driver (see the note below).
  It is saved per connection profile, and a profile without this setting loads as "Unspecified"
- **Command timeout**: how long a single schema-import or sync statement may run.
  It defaults to 60 seconds and applies to every dialect including SQLite; `0` means no limit (the ADO.NET convention).
  A blank field, a non-numeric entry, or a negative value is rejected by OK, *Test Connection*, and saving a profile, so the dialog never falls back to the default behind your back.
  It is saved per connection profile, and a profile without this setting loads with the default
- **Test Connection**: runs a real schema fetch and reports the number of tables detected.
  OK is disabled while a test is running: the test cannot be cancelled, so confirming and closing would leave it holding the connection on its own

<!-- dialect-table: connection-settings -->

| DBMS | Where to connect | Default port | Dialect-specific settings |
| --- | --- | --- | --- |
| SQL Server | Host and database | — (not written: the driver's default or an instance name) | Authentication (Windows / SQL Server / Microsoft Entra ID), TrustServerCertificate |
| PostgreSQL | Host and database | 5432 | Encryption (SSL Mode) |
| MySQL | Host and database | 3306 | Encryption (SSL Mode) |
| Oracle | Host and service name (the database-name field) | 1521 | — (a note that the connection is not encrypted; TLS through `quicker scaffold --connection`) |
| SQLite | File path via "Browse" (import: an existing file; sync: "Create new" also makes one) | — | — |

> **Note:** "Trust the server certificate (TrustServerCertificate)" is checked by default so that local or containerized SQL Server instances with self-signed certificates work out of the box.
> This setting skips server certificate validation, so when connecting to a production or remote server that has a properly issued certificate, uncheck it to keep man-in-the-middle detection effective.
> The setting is saved per connection profile.

#### Encryption in transit, per dialect

Database credentials travel over this connection, so it is worth knowing what each dialect does when you change nothing.

| Dialect | Default when nothing is set | How to require certificate validation |
| --- | --- | --- |
| SQL Server | Encrypted, **certificate not validated** (TrustServerCertificate is checked) | Uncheck "Trust the server certificate" |
| PostgreSQL | Npgsql's own default, which encrypts when the server supports it but **does not validate the certificate** | Set **Encryption (SSL Mode)** to `VerifyCa` or `VerifyFull` |
| MySQL | MySqlConnector's own default, same shape: encrypts when it can, **no validation** | Set **Encryption (SSL Mode)** to `VerifyCa` or `VerifyFull` |
| Oracle | **Plaintext TCP** | Not offered in the dialog (see below) |
| SQLite | Not applicable (a local file) | — |

The **Encryption (SSL Mode)** values mean:

| Value | Encryption | Validates that the certificate chains to a trusted CA | Validates that the certificate belongs to the host you asked for |
| --- | --- | --- | --- |
| `Unspecified` (the default) | Decision left to the driver (no keyword at all in the connection string) | Left to the driver | Left to the driver |
| `Disable` | Never | — | — |
| `Prefer` | When the server supports it | No | No |
| `Require` | Required (refuses to connect unencrypted) | No | No |
| `VerifyCa` | Required | Yes | No |
| `VerifyFull` | Required | Yes | Yes |

`Require` protects against passive eavesdropping only.
Without validation, a man in the middle can present any certificate.
`VerifyFull` is the setting to use against a server that has a properly issued certificate.

**Oracle** is deliberately not offered this choice, because the managed driver's TLS does not have this shape.
It is switched on by the protocol prefix of the data source (`tcps://host:2484/service`) rather than by a connection-string keyword, which means the listener port has to change with it.
TCPS always validates the certificate chain, so there is no equivalent of `Require`, and there is no negotiated mode, so there is no equivalent of `Prefer`.
When you need TLS to an Oracle database, use `quicker scaffold --connection`, which passes the connection string through untouched:

```
quicker scaffold --connection "Data Source=tcps://db.example.com:2484/ORCLPDB1?ssl_server_dn_match=true;User Id=app;Password=***" --out ./Generated --provider oracle
```

On Windows, the trusted CA is taken from the host's own certificate store (the Microsoft certificate store), so an Oracle wallet is not required.
On other platforms the driver falls back to the system OpenSSL trust store, and a wallet may still be needed depending on how the host is set up.
`ssl_server_dn_match=true` is what makes the driver check that the certificate belongs to the server you asked for.
Its default has varied between driver versions (in the versions this was checked against it is off, which makes a bare `tcps://` closer to `VerifyCa` than to `VerifyFull`), so state it explicitly rather than relying on the default, and confirm the behaviour against the driver version you ship.
Oracle's *native network encryption* is a separate mechanism that is configured outside the connection string and authenticates no server, so it is not a substitute.

For `quicker scaffold` against PostgreSQL or MySQL there is no separate option either.
`SSL Mode` is an ordinary connection-string keyword, so put it in `--connection` (`...;SSL Mode=VerifyFull`).

### Connection profiles

Connection settings can be saved under a name and recalled later from the "Saved Connections" list.
Profiles are stored in `%LOCALAPPDATA%\QuickER\connections.json`, and passwords are stored in separate files, **encrypted with Windows DPAPI (CurrentUser scope)**, only when the "Save" checkbox is on and never in plain text under the shipped configuration.
The last-used connection is remembered automatically and restored on the next launch.
The DB Sync dialog fixes the target DB to the diagram's dialect, so a last-used connection recorded for a different dialect is not restored (host, file path, and service name mean different things per dialect, and the restored values would not connect).
For the same reason, the "Saved Connections" list in the DB Sync dialog shows only the profiles for the diagram's dialect.

#### Saving passwords

Saving with the "Save" checkbox on but the password box empty stores the checkbox as off as well, because there is nothing to save: the dialog never shows a password as saved when there is nothing to restore.
When the encrypted file of a saved password cannot be read (another program holding it for an instant, or a file encrypted by another user or machine), the password box is left empty and the status line says so.
Saving over that profile with the password box still empty and the "Save" checkbox on is refused, because saving would delete a password that merely could not be read.
Enter the password again, or clear the "Save" checkbox, and then save.

#### Profile names, overwriting, and renaming

Saving is keyed on the profile name (spaces before and after it are ignored).
A profile with the same name and the same DB kind is overwritten; otherwise a new profile is created.
When the profile that would be overwritten is not the one selected in the list, QuickER asks first, because its connection settings and saved password would be replaced with no way back.
Saving over the profile you loaded is not confirmed.
When another program (such as another QuickER window) has saved a profile with the same name and the same DB kind since the dialog opened, saving and renaming reload the list and ask before overwriting that profile, so two profiles with the same name are never created.
Use the "Rename" button when all you want is a different name.
It changes only the name of the selected profile to the one in the box, keeping its connection settings and its saved password (the encrypted password file is not touched).
Typing a new name and pressing "Save" stores a separate profile instead of renaming.

#### When saving fails

Saving, renaming, and deleting all re-read `connections.json` before writing it back.
When that read fails, for instance because another program is holding the file, the operation is **cancelled without writing anything** and says so in the status line (the saved profiles are left untouched; try again in a moment).
When the dialog cannot read `connections.json` as it opens, it shows an empty "Saved Connections" list, does not restore the last-used connection, and says in the status line that the saved connections could not be read.
In that state, saving reads the file again first and looks for a profile to overwrite only after the read succeeds, so it never creates a second profile with the same name.
When a write fails partway (a full disk, a failure to write or delete an encrypted password file, and so on), the change may have been applied only partly, so the status line says so and the list is reloaded from the file.
A partly applied change never leaves a profile with the saved password of another connection.
The old encrypted password file is removed before `connections.json` is written, and the new one is written after it.
If `connections.json` then cannot be written, the profile keeps its old settings without a saved password, and you enter the password again.
When recording the last connection on OK fails, the connection still goes ahead, and a message tells you that it was not recorded.
When `connections.json` is corrupted as the dialog opens, the "Saved Connections" list is empty, and the status line says that the file is corrupted, where it is, and where its copy will be kept.
If the file turns out to be corrupted, it is moved aside once to `connections.json.corrupt` before being overwritten.

### What gets imported

- Tables (views, materialized views, external tables, child partitions, temporary tables, and the container and log tables behind materialized views are excluded) and columns (type, length, precision, nullability)
- Primary keys, preserving a composite key's own column order.
  `PRIMARY KEY (b, a)` imports as exactly that, and generated DDL emits the constraint's declared order rather than the order the columns happen to appear in the table, so the column order of the backing index survives the round trip
- Foreign keys (including the constraint name and the ON DELETE / ON UPDATE referential actions).
  When the FK columns on the referencing side themselves form that table's primary key or a unique constraint, the relationship is classified as one-to-one.
  A foreign key made up of multiple columns is imported with every column pair, in declaration order.
  SQLite does not persist FK constraint names, so a constraint name is synthesized on import
- Table and column descriptions (where each DBMS keeps them is in the table under [Description sync](#description-sync))
- Two column marks: computed (generated) columns and identity columns that reject explicit values (the expression and the seed are not imported)

On Oracle, a column the user made `INVISIBLE` is imported as well (it is a column deliberately hidden, not a column that does not exist).
Oracle gives such a column no ordinal, so it comes after the visible columns in the diagram, with several such columns in the order they were created.
The diagram does not model the `INVISIBLE` attribute itself, so DDL generated from the diagram declares the column as an ordinary visible column.
The system-generated columns a function-based index adds to the table (`SYS_NC…$`) are not imported.

The diagram has no `RESTRICT` referential action, so a foreign key declared `ON DELETE RESTRICT` or `ON UPDATE RESTRICT` (PostgreSQL, MySQL, SQLite) is imported as `NO ACTION`, without a warning.
On MySQL the two behave the same.
On PostgreSQL and SQLite, `RESTRICT` checks the reference at once, while `NO ACTION` checks it at the end of the statement (or at commit, when the constraint is deferred).
DDL generated from the diagram therefore creates the key as `NO ACTION`, which lets a single statement that breaks and restores the reference succeed where `RESTRICT` refused it.
The diff sees no difference, so a sync leaves the database's `RESTRICT` as it is.
SQL Server and Oracle have no `RESTRICT` action.

Nothing else becomes part of the diagram.
Of the settings the diagram cannot hold, some, such as indexes and triggers, are listed by name in the [Database-only settings](#database-only-settings) card.
See [Modeling fidelity](#modeling-fidelity) for the full boundary and what it means for DDL generation.

#### What the import looks at

Each dialect imports one scope, and objects outside it are not visible to the import at all:

| DBMS | Imported scope |
|---|---|
| SQL Server | Every schema of the connected database |
| PostgreSQL | The `public` schema only |
| MySQL | The connected database (MySQL's "schema" *is* the database) |
| Oracle | The connecting user's own schema (the `USER_*` views) |
| SQLite | The single connected database file |

A foreign key that points outside this scope cannot become a relationship, because its parent table is not in the diagram.
Such a key is skipped and reported (see below) rather than dropped silently.
SQLite does not check that a foreign key's parent table exists when the table is created, so a database can carry keys that point at a table that is not there; those are treated the same way.
MySQL keys whose parent table is not in the connected database (created with `FOREIGN_KEY_CHECKS = 0`, or left behind when the parent table was dropped that way) are treated the same way too.
On SQLite, a key that refers to the table the import left out of two tables whose names differ only in case or surrounding spaces, or to a parent column that does not exist or that the import left out, is skipped and reported the same way.
A table whose name contains a dot is not imported, on SQLite as on the other DBMSs, because the diagram reads the first dot of a table name as a schema qualifier (on SQLite, the name of an attached database).
On SQLite, a table whose name starts with `quicker_sync_` (a table that the [bidirectional sync of generated code](code-generation-sync.md#what-it-puts-where) creates in the device database) is not imported either, and no warning is shown.
Such a table therefore never shows up in the differences of a diff sync, and a sync never drops it.
`quicker_sync_` is a prefix QuickER reserves, so a table of your own whose name starts with it is also left out of a SQLite import.
See the import warnings below.

#### Import warnings

The import always succeeds, but some parts of a schema cannot be carried into the diagram exactly as they were declared.
When that happens the completion dialog lists what was affected (`quicker scaffold` writes the same list to standard error), so the difference is visible instead of silent.
The list has one heading per kind with the count, followed by one line per place.

<!-- dialect-table: import-warnings -->

| Warning | SQL Server | PostgreSQL | MySQL | Oracle | SQLite | In the diagram |
| --- | :-: | :-: | :-: | :-: | :-: | --- |
| Domain or alias type | ✅ (alias type) | ✅ (domain) | — | — | — | Base type |
| Column that declares no type | — | — | — | — | ✅ | `BLOB` |
| Default value | ✅ | ✅ | ✅ | ✅ | ✅ | Not imported |
| Automatic numbering that accepts given values | — | ✅ | ✅ | ✅ | ✅ | Not imported |
| Collation, `INVISIBLE`, `ON UPDATE`, `SRID` | — | — | ✅ | — | — | Not imported |
| Name with spaces around it | ✅ | ✅ | ✅ | ✅ | ✅ | Spaces removed |
| Foreign key outside the import scope | — (every schema is imported) | ✅ | ✅ | ✅ | ✅ | Skipped |
| Disabled constraint | ✅ | — | — | ✅ | — | Skipped |
| Table with no readable column | — | ✅ | ✅ | — | — | Imported without columns |
| Table names differing only in case or surrounding spaces | ✅ | ✅ | ✅ | ✅ | ✅ | One kept |
| Column names differing only in case or surrounding spaces | ✅ | ✅ | ✅ | ✅ | ✅ | One kept |
| Table name containing a dot | ✅ | ✅ | ✅ | ✅ | ✅ | Skipped |
| Computed or generated column | ✅ | ✅ | ✅ | ✅ | ✅ | Read-only column without its expression |
| Automatic numbering that refuses given values | ✅ | ✅ | — | ✅ | — | Marked as a column the database numbers |
| View | ✅ | ✅ | ✅ | ✅ | ✅ | Skipped, listed by name |
| Materialized view | — | ✅ | — | ✅ | — | Skipped, listed by name |
| External table | ✅ | ✅ | — | ✅ | — | Skipped, listed by name |
| Child partition | — | ✅ | — | — | — | Skipped, listed by name |
| Temporary table | — | — | — | ✅ | — | Skipped, listed by name |
| Virtual table | — | — | — | — | ✅ | Skipped, listed by name |
| Temporal history table | ✅ | — | — | — | — | Skipped, listed by name |
| Foreign key to a table the import left out | ✅ | ✅ | ✅ | ✅ | ✅ | Skipped |
| Partitioned table | ✅ | ✅ | ✅ | ✅ | — | Imported unpartitioned |
| Data type that cannot be written into SQL safely | ✅ | ✅ | ✅ | ✅ | ✅ | Kept; DDL and sync refuse the whole diagram |
| Primary key that allows NULL | — | — | — | — | ✅ | Made NOT NULL |
| Stored definition that is not a single `CREATE` statement | — | — | — | — | ✅ | Not run; its table is not rebuilt |
| Column definition the database may return wrongly | — | — | ✅ | — | — | Imported as returned |
| List of what exists only in the database could not be read | ✅ | ✅ | ✅ | ✅ | — | The diagram is imported. A list read earlier is kept |

The table lists every kind; the notes below add what a cell cannot say.
The notes follow the groups of the table's "In the diagram" column.

**Imported in a changed form**

- A PostgreSQL **domain type** column is imported as its base type.
  The diagram has no notion of domains, so the domain's `CHECK` constraint is lost
- A SQLite **column that declares no type** is imported as `BLOB`, and each such column is named.
  SQLite stores values of any type in such a column, while generated code reads it as `byte[]`, so a row holding another kind of value fails to read
- A **name with spaces around it** (a table, column, foreign key or unique constraint name) is imported without the spaces, and each name is reported.
  MySQL does not allow trailing spaces, so only leading ones occur there
- A **computed or generated column** (a SQL Server computed column, `GENERATED ALWAYS AS` on MySQL / PostgreSQL / SQLite, an Oracle virtual column) is imported as a read-only column without its expression.
  The diagram does not model expressions, so generated DDL creates an ordinary column (with a comment asking for the expression to be added by hand).
  Generated code leaves the column out of INSERT / UPDATE (see [the code generation notes](code-generation-columns.md#computed--generated-columns))
- A column with **automatic numbering that refuses given values** (SQL Server `IDENTITY`, PostgreSQL and Oracle `GENERATED ALWAYS AS IDENTITY`) is imported with a mark, as a column the database numbers, without its numbering definition (seed and increment), and is named column by column.
  The diagram does not model the numbering definition, so generated DDL creates an ordinary column (with a comment asking for the identity property to be added by hand).
  Generated code leaves such a column out of INSERT / UPDATE unless it is part of the primary key (see [the code generation notes](code-generation-columns.md#columns-the-database-numbers))
- A **partitioned table** is imported as its parent, and the partitioning itself is not modelled.
  Generated DDL creates the table unpartitioned
- A MySQL **column definition that the catalog may return wrongly** is imported as returned, and each such column is named.
  MySQL returns an emoji in an `enum` or `set` member as `?`, and QuickER cannot tell it from a real `?`, so write the real members in the diagram.
  The sync also leaves out changes that would write such a definition back (see [what MySQL's `MODIFY COLUMN` re-specifies](#what-mysqls-modify-column-re-specifies))
- A SQLite **primary key that allows NULL** is imported as NOT NULL, and the adjusted columns are named.
  In a rowid table, any primary key other than a single column declared exactly `INTEGER` can hold NULL, while the diagram and the editor always treat a primary key as NOT NULL.
  Only the columns actually adjusted are named: a key whose columns are already declared `NOT NULL` is not reported.
  If existing rows carry a NULL primary key, a sync from this diagram (which rebuilds the table) can fail while copying the data across

**Not imported**

- A column's **default value** is not imported, and each such column is named with its default.
  The diagram has no notion of defaults, so generated DDL creates the column without `DEFAULT`.
  A default of `NULL` means the same as having no default and is not reported.
  On Oracle, where an empty string is `NULL`, this includes `DEFAULT ''` and a `NULL` or `''` in parentheses such as `DEFAULT (NULL)`
- **Automatic numbering that also accepts given values** is not imported: MySQL `AUTO_INCREMENT`, PostgreSQL `serial` and `GENERATED BY DEFAULT AS IDENTITY`, Oracle `GENERATED BY DEFAULT AS IDENTITY` and SQLite `AUTOINCREMENT`.
  The column is named once as automatic numbering, not again as a default value
- On MySQL, a column's own **collation** (when it differs from the table default), **`INVISIBLE`**, **`ON UPDATE`** and **`SRID`** are not imported, and each column is named
- A **foreign key that points outside the imported scope** is skipped (on SQLite and MySQL this covers a key whose parent table does not exist)
- **Disabled constraints** (`DISABLE` on Oracle, `NOCHECK CONSTRAINT` on SQL Server) are not imported.
  A disabled constraint enforces nothing, so importing it would make the diagram claim a guarantee the database does not provide.
  On Oracle, even a disabled constraint makes the database refuse dropping some keys and columns, so diff sync can stop partway (see [Changes the database does not accept](#changes-the-database-does-not-accept)).
  A SQL Server foreign key added `WITH NOCHECK` but currently enabled *is* imported, because it is enforced from then on
- A **table whose name contains a dot** is not imported, and each such table is named.
  The diagram reads the first dot of a table name as the separator between a schema and a table, so `Order.Lines` would be read as the table `Lines` in the schema `Order`.
  Imported as it is, the table would be another table to the rest of QuickER: the generated QuickER Repository would report that the table does not exist, and DDL and schema sync would create another table, or fail when that schema does not exist.
  On SQL Server this covers a table in `dbo` whose name contains a dot and every table in a schema whose name contains a dot.
  A dotted table name in another schema reads back as the same table (`a.b.t` is the table `b.t` in the schema `a`), so it is imported

**Only one of them imported**

- One of two tables whose **names differ only in letter case or surrounding spaces** is skipped, because the diagram cannot keep them apart (PostgreSQL and Oracle allow both through quoted identifiers, MySQL does when `lower_case_table_names` is 0, SQL Server does in a database with a case-sensitive collation, and SQLite, which folds only ASCII letters, does for names such as `Äpfel` and `äpfel`)
- Likewise, one of two **columns of a table whose names differ only in letter case or surrounding spaces** is skipped (the later one in declaration order).
  The key flags, descriptions, unique constraints and foreign keys of the skipped column do not attach to the one that is kept (a unique constraint or foreign key that includes the skipped column is not imported)

**Left out and listed by name**

- A SQLite **virtual table** (FTS5, R*Tree and the like) is not imported.
  It cannot be represented as an ordinary table; its shadow tables are excluded along with it, and each virtual table is reported once
- A SQLite object (a table, index, trigger or view) whose **stored definition is not a single `CREATE` statement** is named, and QuickER does not run that definition.
  SQLite reads only the first statement of a stored definition, so a database file whose definitions were edited with `PRAGMA writable_schema` can carry more statements after it, such as an `ATTACH` that writes to another file.
  The table itself is imported from its columns, but the diff sync does not rebuild it (see [SQLite diff sync](#sqlite-diff-sync-table-rebuilds)); recreate the object in the database, then import again
- **Objects the diagram does not hold** are left out and listed by name.
  External tables are PostgreSQL foreign tables, Oracle `ORGANIZATION EXTERNAL` tables and SQL Server external tables, and a PostgreSQL child partition is listed with the parent table it belongs to (the parent itself is imported as described below).
  Objects the database or an extension owns (system tables, the container and log tables behind materialized views, tables an extension installs) are left out without a mention
- A SQL Server **temporal table** is imported as its current-data table only.
  The history table is an attachment the system maintains for it rather than an entity of its own.
  The current table's period columns (`GENERATED ALWAYS AS ROW START / END`) are values the database produces, so they are treated as computed columns, and a `HIDDEN` period column is imported the same way.
  Generated code leaves those columns out of its writes, so inserts and updates against the current table work as they are (see [computed columns](code-generation-columns.md#computed--generated-columns))

**Imported and kept**

- A column whose **data type cannot be written into SQL safely** is named, along with the type text.
  The import keeps it, but DDL generation and schema sync refuse the *whole diagram* until it is corrected, because a type is neither an identifier nor a string literal and there is nowhere to quote it (see [What a data type may contain](#what-a-data-type-may-contain)).
  SQLite stores whatever type text a table was declared with, and PostgreSQL reports a type name that needs quoting with the quotes attached, so either can produce one

When nothing is affected, the completion message is a single line.

#### How imported type names are spelled

The import reads each column's declared type from the database's own catalog and then writes it in QuickER's shorter vocabulary.
Only the spelling changes; the type does not.

<!-- dialect-table: imported-type-spelling -->

| Dialect | Declared as | Imported as |
| --- | --- | --- |
| SQL Server | `datetime2(7)` / `datetime2(3)` | `datetime2` / `datetime2(3)` |
| PostgreSQL | `character varying(50)` / `timestamp(3) with time zone` | `varchar(50)` / `timestamptz(3)` |
| MySQL | `decimal(12)` / `fixed(10,2)` / `int(11)` | `decimal(12,0)` / `decimal(10,2)` / `int` |
| Oracle | `INTEGER` / `SMALLINT` / `NUMBER(*,0)` | `NUMBER(*,0)` |
| SQLite | `VARCHAR(50)` (kept as declared) | `VARCHAR(50)` |

In a diagram imported by an earlier version, columns whose spelling this changed show up once as a type change in the next diff sync.
Import the diagram again, or change the types in the diagram to match the database.

#### Merging the import into the current diagram

The import result is merged into the current diagram.
Tables and columns are matched by name, and matching elements take over the identity of the current diagram's elements, so their layout, width, color, and notes are preserved, along with the named queries that reference them.
A name that differs only in letter case also matches, as long as it is unique on both sides ignoring case (MySQL on Windows, for example, returns table names in lower case); the imported spelling then replaces the diagram's.
When names differing only in case exist side by side, an exact match is taken first, and a name that stays ambiguous is treated as a new table or column.
A table written with `dbo` on SQL Server or `public` on PostgreSQL (`dbo.Orders`) is the same table as `Orders` in the database, and the diagram keeps the schema you wrote.
Only newly imported tables are placed in free space; the whole diagram is auto-arranged only when nothing in the current diagram matches (a completely new import).

What the database does not hold is kept from the current diagram.

- **Many-to-many relationships, relationships without column pairs, and logical constraints** stay as they are.
  Only a relationship whose table or column is not in the database is removed.
  A relationship without column pairs is replaced by the foreign key when the database has a new one between the same parent and child
- **Whether a relationship is one-to-one or one-to-many** is decided again from the keys in the database and the diagram's logical unique constraints
- **SQLite** returns neither descriptions nor constraint names, so the current diagram's descriptions and the names you gave to foreign keys and unique constraints stay

A confirmation appears when the current diagram differs structurally, and also when the import would break named queries, in which case the queries to be removed are listed by name.
It also names the relationships to be removed, the relationships whose type changes, and a table to be removed because another one in the diagram is the same table (one of `dbo.Orders` and `Orders`).

For how to pair your existing entity assets with the generated code after importing, see ["Coexisting with an existing codebase" in Using the generated code](code-generation.md#coexisting-with-an-existing-codebase).

## Modeling fidelity

The diagram is a design model, not a copy of the database.
What it models is exactly what round-trips.

- Tables and columns (type, length, precision, nullability)
- Primary keys, including a composite key's own column order
- Foreign keys with their column pairs, constraint name, and referential actions
- UNIQUE constraints
- Table and column descriptions
- Two column marks: computed (generated) columns and identity columns that reject explicit values (the expression and the seed are not modeled)

Everything else is outside the model.
It is not imported into the diagram, it never appears in generated DDL, and the diff sync neither detects nor touches it.

<!-- dialect-table: modeling-fidelity -->

| Schema element | On import | In generated DDL | In a SQLite table rebuild |
| --- | --- | --- | --- |
| `DEFAULT` | Not imported (named) | Not emitted | Lost |
| `CHECK` constraint | Not imported | Not emitted | Lost |
| `COLLATE` | Not imported (named on MySQL) | Not emitted | Lost |
| Generated / computed column | Imported as a read-only column without its expression, carrying the computed mark, and reported | Emitted as an ordinary column, with a note | Lost (rebuilt as an ordinary column, with a note) |
| Automatic numbering that refuses given values | Imported as the mark of a column the database numbers, and reported (SQL Server, PostgreSQL, Oracle; the numbering definition is lost) | Emitted as an ordinary column, with a note | Not applicable (SQLite has none) |
| Automatic numbering that accepts given values | Not imported (named) | Not emitted | Lost (a primary key whose declared type is `INTEGER` stays a rowid alias, so implicit auto-numbering survives; see the note below) |
| Non-unique index | Not imported | Not emitted | Preserved (captured as its `CREATE` statement and replayed; dropping a column it reads is left out and named) |
| Trigger | Not imported | Not emitted | Preserved (same; a change that would make it fail when it fires is left out and named) |
| Table options after the column list (`WITHOUT ROWID`, `STRICT`) | Not imported | Not emitted | Lost |
| Constraint clauses (`ON CONFLICT`, `DEFERRABLE INITIALLY DEFERRED`) | Not imported | Not emitted | Lost |
| View | Not imported (named) | Not emitted | Preserved (it keeps pointing at the rebuilt table; a change that would leave it unreadable is left out and named) |
| Stored procedure, function, sequence | Not imported | Not emitted | Not applicable |

Outside a SQLite table rebuild, these objects are simply left alone: the diff sync does not diff them, so an index or a `DEFAULT` you created by hand stays in the database.
The rebuild is the one operation that recreates a table from the diagram's definition, which is why it can drop what the diagram cannot express.
QuickER lists the attributes it found on the table in the execution confirmation (see [SQLite diff sync](#sqlite-diff-sync-table-rebuilds)).

**DDL generation creates a new schema from a design; it does not reproduce a database you imported.**
Unless the source database happens to use nothing outside the modeled set above, the generated `CREATE` statements are a different schema: one that shares the tables, columns, keys, and constraints, and has none of the defaults, checks, collations, auto-numbering, indexes, or triggers.
To move an existing database, use its own tooling; use QuickER's DDL to stand up a new one from the design.

### Database-only settings

The import reads the following settings that the diagram cannot hold, and shows them in the "Database-only settings" card of the table's properties panel.
The list is for reference only, so you cannot edit it.
DDL generation and the generated code do not use it.
Diff sync only shows it, in the confirmation before running and in the message when a sync stops partway, and does not use it for the differences or the sync SQL (see [The settings of the tables a sync changes](#the-settings-of-the-tables-a-sync-changes)).

- **Unique indexes and indexes**: the ones behind a primary key or a unique constraint are left out, because the diagram already has them
- **Triggers**: only those on the table itself
- **`CHECK` constraints**: the columns are shown only when the database returns them (on MySQL, and for a table-level constraint on SQL Server, you see the name alone)
- **Columns with a default value**: the column names, without the values
- **Foreign keys from tables outside the import**: keys that refer to this table from a table outside [what the import looks at](#what-the-import-looks-at). Shown on MySQL and Oracle only
- **Disabled constraints**: constraints left out of the diagram because they are disabled. Shown on SQL Server and Oracle only

The count in the card's title is the number of names listed (each column with a default value counts as one).
A partial index is marked "Some rows only", and a disabled index, trigger, or `CHECK` constraint is marked "Disabled".
An index on an expression shows only the word "expression" in place of the column.

The dialects differ as follows.

- **`CHECK` constraints are not read from SQLite.**
  The card says so, but a table with nothing else to list has no card, so the note is not visible there either
- A unique index on MySQL enters the diagram as a unique constraint, so the card lists only those on a column prefix or an expression.
  An index MySQL created for a foreign key cannot be told apart from one you created, so it is listed too
- On MySQL, triggers are missing from the list, without a warning, when the connecting user lacks the `TRIGGER` privilege
- On Oracle, a descending column also shows as "expression", because Oracle stores it as one.
  Indexes and triggers that other users created in their own schemas are not listed

**A table without the card** either has no such settings in the database or has not been read yet (a table you added to the diagram, or one from a diagram imported by a version without this list).
The screen does not tell the two apart.
To find out, import the database again.

The list is updated in these cases.

- You run a **DB import**
- A **diff sync** runs to the end and QuickER can then read the database again.
  The previous list stays when you only look at the differences, use "Save SQL", the run fails partway, or the diagram changes while the dialog is open

The last line of the card shows when the list was read.
Changes made to the database after that do not appear until you import again.
When the list cannot be read, the diagram is still imported, a warning tells you, and a list read earlier is kept.

The list is saved in the diagram file.
**What the file contains** is the kind, name, columns, and marks of each setting, the name of the referencing table, and the time and DBMS type of the read.
**What it does not contain** is trigger bodies, the expressions of `CHECK` constraints and indexes, and default values, none of which appear on the screen either.
Saving the diagram with a version of QuickER without this list removes the list from the file.
Importing again brings it back.

### The SQLite rowid alias

Whether a primary key is a rowid alias depends on the spelling of its declared type, not on the column being an integer.
SQLite treats a primary key as a rowid alias only when its declared type is spelled exactly `INTEGER`.
The table-constraint form is not what decides it (`x INTEGER, PRIMARY KEY (x)` and the form QuickER emits, `x INTEGER NOT NULL, CONSTRAINT PK_t PRIMARY KEY (x)`, are both aliases), but `INT` is not one.
SQLite makes one exception: a column constraint written with `DESC` (`x INTEGER PRIMARY KEY DESC`) is not an alias and can hold NULL, so the import names it as an adjusted primary key, while the table-constraint `PRIMARY KEY (x DESC)` is still an alias.
A diagram imported from SQLite carries the declared types it came with, so the guarantee that the table's "Automatic numbering that accepts given values" row describes holds for it.
A diagram created in QuickER, or one whose dialect was switched away from SQLite and back, emits `INT` for a 32-bit integer and `BIGINT` for a 64-bit one.
A key declared that way is an ordinary column: it has no implicit auto-numbering to preserve, and an insert without a key value stores NULL (QuickER's generated repositories assign keys in the application, so this changes nothing for them).

A rowid alias cannot hold NULL, and SQLite does not refuse one either: it replaces a NULL written to the alias with a new row number, even when the column is declared `NOT NULL`.
A sync can turn a column that is not an alias into one, by making it the primary key (or moving the primary key onto it), by changing its declared type to `INTEGER`, or by shrinking a composite key to it.
The rebuild script then checks that column for NULL before it copies the rows, and if any row holds NULL the sync fails and rolls back, as making a column `NOT NULL` fails in every dialect.
The error names the column as `quicker_rowid_null_guard.<table>.<column>`; fill in or delete the rows that hold NULL and sync again.

### SQLite decimal columns

QuickER declares a `decimal` column in SQLite as `DECIMAL(p,s)`, which SQLite treats as NUMERIC affinity rather than as a type with a precision.
The QuickER Repository and the EF Core repositories send a `decimal` as text, and SQLite stores text that reads as a number as an integer or an 8-byte double.
**A value with more than about 15 significant digits is stored rounded, even when it fits the declared type.**
`1234567890123456.78` written to a `DECIMAL(18,2)` column reads back as `1234567890123456.8`, and `-9999999999999999.99` reads back as `-10000000000000000`.
A value with 15 significant digits or fewer reads back as it was written, so a column whose precision is 15 or less keeps every value of its declared range.
A raw SQL projection or single value (`QueryProjectionBySqlAsync`, `ExecuteScalarSqlAsync`) is rounded to 15 significant digits when it is read, so for a longer value it can differ in the last digits from the one an entity holds.
SQLite neither rounds a value to the declared scale nor checks it against the declared precision: `1.2345` written to a `DECIMAL(12,3)` column reads back as `1.2345`, and a value with too many integral digits is stored as it is.
**A value near the end of the `decimal` range (about 7.9 × 10^28), outside every declared type, is stored without an error, and reading its row then throws an `OverflowException`.**
Every query that reads that row fails until the row is changed or deleted.
Use another database for columns that need more than 15 significant digits.

## Logical constraints

A relationship (foreign key) or a unique constraint can be marked "Logical only (not created in the database)" in the properties panel.
A logical constraint lives only in the diagram: it is drawn, it is generated into C# code like any other constraint, and it is never created in the database.
Use it for a relationship the database does not enforce, such as one between tables in different databases or one the application keeps by itself.

- **DDL generation** omits logical constraints in all five dialects.
  The names of the real constraints do not change because a logical one exists
- **Diff sync** never adds a logical constraint.
  A database constraint on the same columns as a logical constraint is not dropped, because the logical one stands in for it.
  A database constraint whose name matches but whose columns differ is handled as before
- **Import** keeps the current diagram's logical constraints when the result is merged (see [Merging the import into the current diagram](#merging-the-import-into-the-current-diagram)).
  An imported constraint that matches a logical one keeps the flag, and a logical constraint that the database lacks is added back when its tables and columns resolve
- **Export and import formats**: the Excel definition document carries the flag, while DBML and Mermaid write a logical constraint as a real one (see [Import and export](import-export.md#information-each-format-carries))
- **C# code generation** generates a logical constraint like a real one and marks it in the attributes, so only the application checks it (see [Logical constraints](code-generation.md#logical-constraints) in the code generation guide)

Whether graph save follows a relationship is a separate setting of the relationship, "Exclude from graph save (load with Include only)", which changes only the generated C# code and nothing in the database (see [Children the graph save does not follow](code-generation-saving.md#children-the-graph-save-does-not-follow)).

## Diff sync (diagram → DB)

The "DB Sync" button on the toolbar opens the "DB Schema Sync (Apply Diff)" dialog.
It compares the current state of the database with the contents of the diagram, shows the list of differences and a preview of the generated SQL, and executes only the items you select.

### Detected differences

- Adding and dropping tables
- Adding, altering (type, nullability), and dropping columns
- Adding, dropping, and recreating foreign keys (a foreign key whose referential actions, column pairs, or referenced table alone changed)
- Adding, dropping, and recreating unique constraints (a named unique constraint whose columns alone changed)
- Changing the primary key (adding or removing it, or changing its column set or column order)
- Setting, updating, and removing table and column descriptions
- Changes to the column order

The following table summarizes how the dialects differ, and the subsections below explain each part.

<!-- dialect-table: sync-capabilities -->

| | SQL Server | PostgreSQL | MySQL | Oracle | SQLite |
| --- | :-: | :-: | :-: | :-: | :-: |
| Column order can be synced | — | — | ✅ (`MODIFY … AFTER`) | — | ✅ (rebuild) |
| A computed column's type change can be selected | — | ✅ | ✅ | — | — |
| A unique constraint on the primary key's columns in the same order is kept | ✅ | ✅ | ✅ | — (left out with a note) | — (left out with a note) |
| `CREATE TABLE` drops a unique constraint on the same column list as the primary key or an earlier unique constraint | — | ✅ (added with `ALTER TABLE` after the table) | — | — (ORA-02261) | ✅ (one index) |
| A table name with a dot is a schema-qualified name | ✅ | ✅ | ✅ | ✅ | — (an attached database) |
| A foreign key can reference a table in another schema | ✅ | ✅ | ✅ | ✅ | — (left out with a note) |
| Foreign key names are stored | ✅ | ✅ | ✅ | ✅ | — (synthesized on import) |
| Descriptions are synced | ✅ | ✅ | ✅ | ✅ | — |
| A failed script rolls back | ✅ | ✅ | — | — | ✅ |
| Changes to an existing table run as statements | ✅ | ✅ | ✅ | ✅ | — (the table is rebuilt) |
| A single-column `INTEGER` primary key turns NULL into a row number | — | — | — | — | ✅ (rowid alias; the sync refuses NULL first) |
| Foreign key names are unique across the schema | ✅ | — (within the table) | ✅ | ✅ | — (names are not stored) |
| Primary key and unique constraint names are unique across the schema | ✅ | ✅ | — (within the table) | ✅ | — (names are not stored) |
| A foreign key and a unique constraint of the same table cannot share a name | ✅ | ✅ | ✅ (the foreign key's index takes the name) | ✅ | — |
| Constraint names that differ only in letter case are different names | — | ✅ | — | ✅ | — (names are not stored) |
| Two foreign keys with the same columns and referenced table can be kept | ✅ | ✅ | ✅ | — (ORA-02275) | ✅ |

#### Comparing names and types

Elements with the same name are treated as the same element, so a rename is detected as "drop + add."
A table or column whose name differs from the database's only in letter case is the same element too, as long as it is unique on both sides ignoring case, and the script then writes the database's spelling.
This matters where quoted names are case-sensitive: Oracle stores a table created without quotes as `ORDERS` and PostgreSQL as `orders`, so a diagram's `Orders` would otherwise name a table that does not exist.
A table or column that exists only in the diagram is created with the diagram's spelling.
A foreign key of an unnamed relationship is matched by the same default name the DDL gives it (`FK_{child table}_{parent table}`).

SQLite reads a table name with a dot such as `a.b` as table b in an attached database a, so the DDL and the sync for that table fail unless that database is attached.
The DDL adds a comment before the table, and the sync lists such tables in the confirmation dialog.
A foreign key between tables of the same database is written with the parent's table part alone (`REFERENCES "b"`), because SQLite looks for the parent in the child's database, and a table without a dot belongs to `main`.
A foreign key between tables of different databases cannot exist in SQLite, so the DDL and the sync leave it out and write a comment before the child table.

Column types are compared after bringing both sides to the spelling the database stores.
A database does not always remember a declaration as written: a column declared `numeric(18,0)` comes back as `numeric(18)`.
Two spellings of the same type are therefore not a difference.

<!-- dialect-table: same-type-spellings -->

| Dialect | Treated as the same type | Still a difference |
| --- | --- | --- |
| SQL Server | `numeric(18,0)` = `numeric(18)`, `datetime2(7)` = `datetime2`, `float(24)` = `real`, `float(53)` = `float`, `rowversion` = `timestamp`, `integer` = `int`, `dec(10,2)` = `decimal(10,2)`, `national character varying(50)` = `nvarchar(50)` | `datetime2(3)` and `datetime2` |
| PostgreSQL | `timestamp` = `timestamp(6)`, `timestamp(7)` = `timestamp(6)`, `numeric(18,0)` = `numeric(18)`, `int4` = `integer`, `float` = `double precision`, `character varying(50)` = `varchar(50)` | `bpchar` and `char` |
| MySQL | `decimal(12)` = `decimal(12,0)`, `decimal` = `decimal(10,0)`, `datetime(0)` = `datetime`, `fixed(10,2)` = `decimal(10,2)`, `boolean` = `tinyint(1)`, `int(11)` = `int`, `int8` = `bigint`, `national character(10)` = `char(10)` | `tinyint(1)` and `tinyint` |
| Oracle | `TIMESTAMP` = `TIMESTAMP(6)`, `INTEGER` = `NUMBER(*,0)`, `DECIMAL(10,2)` = `NUMBER(10,2)`, `DOUBLE PRECISION` = `FLOAT(126)`, `VARCHAR(50)` = `VARCHAR2(50)` | `NUMBER` and `NUMBER(*,0)` |
| SQLite | (compared as declared) | |

Only omitted defaults, and aliases, display widths and spacing the database does not remember, are aligned; types that differ in meaning (`datetime2(3)` and `datetime2`) are a difference.
PostgreSQL accepts more than 6 fractional-second digits and stores 6, so those declarations compare equal to 6 digits.

#### Table names without a schema

On SQL Server and PostgreSQL, a table name without a schema in the diagram goes to a different place in diff sync and in DDL generation.

- **Diff sync** compares it with the table in `dbo` on SQL Server and in `public` on PostgreSQL, and writes that schema in the sync SQL.
  A new table the sync creates also goes to `dbo` or `public`, whatever the default schema of the connecting user is
- **DDL generation** writes the table name as it is in the diagram, without a schema.
  The table goes to the default schema of the user who runs the DDL

To create a table with diff sync, you need permission to create tables in `dbo` or `public`.
Without it, the database refuses the statement and the whole sync is rolled back.
In a database created on PostgreSQL 15 or later, ordinary users have no permission to create tables in `public` by default.

To create a table in a schema other than `dbo` on SQL Server, write the schema in the diagram's table name, as in `app.Orders`.
The import writes tables outside `dbo` the same way, so the next diff sees the same table.
Write the schema as well when a user whose default schema is not `dbo` runs the DDL; otherwise the table goes to that user's schema, and the next diff adds the diagram's `Orders` and drops `app.Orders`.

On PostgreSQL, diff sync cannot be used for schemas other than `public`.
The import reads only `public`, so a table written as `app.Orders` would be added again in the next diff.
To create a table outside `public`, generate the DDL from a diagram that says `app.Orders` and run it.

A table written as `dbo.Orders` (`public.Orders` on PostgreSQL) is the same table as `Orders` for diff sync.
When the diagram has both `dbo.Orders` and `Orders`, diff sync names the two and refuses the diagram (see [Tables and columns with the same name](#tables-and-columns-with-the-same-name)).

#### Referential actions

<!-- dialect-table: referential-actions -->

| Dialect | `ON UPDATE` | `SET DEFAULT` | `SET NULL` on a NOT NULL referencing column | In the diff |
| --- | --- | --- | --- | --- |
| SQL Server | ✅ | ✅ (a NOT NULL referencing column needs a DEFAULT constraint) | — (cannot be created; error 1761) | As declared |
| PostgreSQL | ✅ | ✅ | ✅ (deleting or updating a referenced parent row fails) | As declared |
| MySQL | ✅ | — (accepted but not applied; left out with a note) | — (cannot be created; error 1830) | `SET DEFAULT` compared as `NO ACTION` |
| Oracle | — (left out with a note) | — (left out with a note) | ✅ (`ON DELETE` only; deleting a referenced parent row fails) | `ON UPDATE` and `SET DEFAULT` compared as `NO ACTION` |
| SQLite | ✅ | ✅ | ✅ (deleting or updating a referenced parent row fails) | As declared |

Where the table shows an action is missing or not applied, the diff compares it as `NO ACTION`, and the DDL and the sync script create the foreign key without the clause and add a comment saying so.
MySQL (InnoDB) accepts `SET DEFAULT` in `ON DELETE` and `ON UPDATE` but does not apply it: deleting the parent row fails, as with `NO ACTION`.
SQL Server cannot create a `SET DEFAULT` foreign key when a NOT NULL referencing column has no DEFAULT constraint (error 1762).
The diagram does not carry column defaults, so the DDL adds a comment before such a foreign key.
The sync does not warn about such a foreign key beforehand.
If the column has a DEFAULT constraint in the database, the foreign key is created; if not, the sync stops and the whole script rolls back.
A `SET NULL` foreign key on a NOT NULL referencing column cannot set the column to NULL.
SQL Server and MySQL refuse to create it (errors 1761 and 1830).
Adding such a foreign key is unselected at first, and if you select it, the dialog tells you that the sync will stop (see [Changes the database does not accept](#changes-the-database-does-not-accept)).
The sync does not drop and re-add such a foreign key that the database already has.
In MySQL, a column change that makes the referencing column of such a foreign key NOT NULL then fails before any foreign key is dropped.
In SQL Server, that column change goes through, and deleting or updating a referenced parent row then fails.
PostgreSQL, Oracle and SQLite create the foreign key, but deleting or updating a referenced parent row fails.
In every dialect, the DDL adds a comment before such a foreign key, and the sync names it in the confirmation dialog.

#### Column definition changes

On PostgreSQL, a type change that crosses type families (`varchar` to `integer`, `text` to `date`, `integer` to `boolean` and the like) is written with `USING column::new_type`, so it goes through when every value converts.
A change to a string type is written without it, so a value too long for a shorter `varchar(n)` makes the sync fail instead of being cut off.
A type the import cannot classify (PostGIS types, user-defined types) is also written without it.

<!-- dialect-table: column-alteration -->

| | SQL Server | PostgreSQL | MySQL | Oracle | SQLite |
| --- | :-: | :-: | :-: | :-: | :-: |
| Altering a column reads the collation back and writes it again | ✅ | ✅ (only when it differs from the type's default) | ✅ (from the live definition) | — | — (lost in the table rebuild) |
| Altering a column keeps the `DEFAULT` | ✅ (dropped and added back under the same name) | ✅ (kept by the database) | ✅ (from the live definition) | ✅ (kept by the database) | — (lost in the table rebuild) |
| Changing the kind of type of a column with a default is confirmed | ✅ | ✅ | ✅ | ✅ | — |

Where the table above says so, altering a column writes the collation back when the new type is a string type, because without it the column goes back to the database's default collation.
On SQL Server, the DEFAULT constraint is dropped and added back around a type change because keeping it would make the change fail with error 5074.
Dropping a column on SQL Server drops its DEFAULT constraint first, for the same reason.
A CHECK constraint or an index of your own that refers to the column is not dropped: the diagram does not carry them, so the drop fails with error 5074 and the sync is rolled back.
A sync that changes the kind of type of a column with a default value is shown in the confirmation dialog where the table above says so.
When the default does not fit the new type, the sync fails on PostgreSQL and Oracle, the sync fails with error 1067 on MySQL, and an insert that uses the default fails on SQL Server.
When the sync fails on MySQL or Oracle, DDL is not rolled back, so the statements before it stay applied.

#### Recreated items

Recreating a foreign key or a unique constraint is a single diff item that combines the drop and the add, and it is unselected by default.

| Recreated item | When it appears | Why |
| --- | --- | --- |
| Foreign key | Its referential actions, column pairs, or referenced table alone changed | It drops the foreign key and adds it back under the same name, so on MySQL / Oracle a failed re-add can leave the foreign key missing |
| Unique constraint | It keeps its name (or the generated name `UQ_{table}_{columns}` matches the database's name) but its columns change | Adding a constraint under the name the database already uses would fail, and re-adding it can fail on duplicate values |

Unique constraints are paired in two steps.

1. First, each unique constraint you named in the diagram is paired with the database's constraint of the same name.
   The same columns in the same order make no difference, and other columns make a recreate
2. The remaining constraints are then paired by their columns in order, so a unique constraint without a name in the diagram matches a database constraint on the same columns in the same order whatever its name

Every dialect keeps unique constraints that differ only in column order as separate constraints, so the order is compared in both steps.
When the order alone differs, the constraint becomes one recreate, which is not selected by default.
Names generated for unnamed constraints are not used in the first step.
A constraint without a name in the database (SQLite) is paired by its columns only.

#### Column order of composite foreign keys

On every dialect, a composite foreign key whose column pairs differ only in their order is not a difference, because the pairs map parent columns to child columns and their order carries no meaning (Oracle does not even keep the declared order and returns the pairs in the order of the referenced key).
SQL Server and MySQL require the referencing columns to follow the order of the referenced key, so the DDL writes the pairs in the order of the referenced key (the primary key, or else a unique constraint).
The sync also writes every foreign key it adds or re-adds in the order of the referenced key as it will be after the sync.
Changing only the column order of a referenced composite primary key therefore re-adds its foreign keys in the new order.

#### Column order

Column order is compared as the relative order of the columns common to both sides, excluding additions and deletions.
Adding a column in the middle is therefore not a column-order difference by itself: the new column goes to the end of the table, and the next sync shows the order difference.
When existing columns are reordered at the same time, a single sync also puts the new column in place.
Where the table at the top of this section shows that column order can be synced, it is a selectable diff item (unselected by default), and MySQL moves as few columns as possible.
MySQL's `MODIFY` re-specifies the column from the live catalog, so moving a column keeps its attributes and its comment (see [what MySQL's `MODIFY COLUMN` re-specifies](#what-mysqls-modify-column-re-specifies)).
On the other dialects it is shown for information only and is not synced.

#### Computed columns and unique constraints on the primary key columns

The nullability of a computed column in the database is never compared, because the database derives it from the expression and the diagram does not hold the expression.
The type change of a computed column in the database can be selected where the table at the top of this section shows it, and selecting it never changes the column's nullability.
A column that is computed only in the diagram (an ordinary column in the database) is compared as an ordinary column for both type and nullability, and those changes can be selected, because DDL creates a computed column as an ordinary column.
PostgreSQL's `ALTER COLUMN ... TYPE` keeps the expression, and MySQL's `MODIFY` writes the expression and the `VIRTUAL` or `STORED` kind back from the live catalog.
On the other dialects it is shown for information only, because the type cannot be changed without the expression (SQL Server rejects the change and a SQLite rebuild would drop the expression).
Where the table at the top of this section shows that a unique constraint on the primary key's columns in the same order is not kept, such a constraint is not compared and does not become a diff item.
SQLite merges such a constraint into the primary key's index, and Oracle rejects it; the primary key already guarantees uniqueness.
A unique constraint on the same columns in a different order is a separate constraint on every dialect, so it is compared and created as usual.
The DDL and the tables the sync creates leave that unique constraint out and add a comment saying so.
PostgreSQL keeps such a constraint, and a second unique constraint on the same columns in the same order, only when it is added to an existing table, because `CREATE TABLE` drops it without an error.
The DDL and the tables the sync creates on PostgreSQL therefore add it with `ALTER TABLE` right after `CREATE TABLE`.
On Oracle, a sync that moves the primary key onto the columns of a unique constraint the database already has, in the same order, drops that unique constraint first, even when dropping it is not selected, because Oracle cannot keep both (ORA-02261); the confirmation names it, and the new primary key keeps the values unique.
A foreign key that refers to that unique constraint is dropped and re-created on the new primary key.

### Safety by design

#### Script order

The generated script is ordered by dependency as in the following figure, with a heading comment per section.

```mermaid
flowchart LR
  subgraph drop["Drops"]
    direction TB
    a1["Drop FKs"] --> a2["Drop unique constraints"] --> a3["Drop tables"]
  end
  subgraph add["Additions"]
    direction TB
    b1["Add tables"] --> b2["Add columns"]
  end
  subgraph pk["Primary key swap and column alterations"]
    direction TB
    c1["Drop old primary keys"] --> c2["Alter columns"] --> c3["Add new primary keys"]
  end
  subgraph last["Column drops, constraint additions, descriptions"]
    direction TB
    d1["Drop columns"] --> d2["Add unique constraints"] --> d3["Add FKs"] --> d4["Descriptions"]
  end
  a3 --> b1
  b2 --> c1
  c3 --> d1
```

Tables are dropped before tables are added, so a table you rename in the diagram can keep the unique constraint names of the old table when you select dropping the old table too.
With only the addition, the old table keeps the names; where such names are unique (see [Detected differences](#detected-differences)), the addition of the new table is unselected at first, and it is selected together with the drop of the old table.
On MySQL and Oracle, where DDL is committed implicitly, the old table stays dropped if adding the new one fails.
Running the sync again adds it.
Among the column drops, the computed columns of a table go first, because the database refuses to drop a column that an expression still uses.
SQLite rebuilds tables and uses its own order.

#### Changes that depend on each other

- A foreign-key addition whose FK column cannot be resolved is emitted as a skip comment instead of invalid DDL
- Dropping a table or a column also drops every foreign key that loses its table or column, even when dropping that foreign key is not selected (on SQLite the surviving child table is rebuilt without it).
  This also lets a parent table and its child be dropped together whatever order they are listed in
- Dropping a column also drops every unique constraint that uses the column, even when dropping that constraint is not selected, and the confirmation names each one.
  The constraint is not re-created on the remaining columns, so add a unique constraint to the diagram if you still need one
- A selected change that needs a change you did not select (a new table or column, or a primary key change) is left out of the script, and the confirmation names it together with what it needs.
  Dropping a column of the primary key needs the primary key change that removes the column.
  A foreign key you add or change needs the primary key change when it refers to the parent's new primary key, and that key is neither the primary key nor a unique constraint without the change.
  A unique constraint you add or change needs the change of a unique constraint in the database when both have the same columns in the same order and you selected neither dropping nor changing the one in the database (for example, you move a named unique constraint to other columns, add an unnamed one on its old columns, and select only the addition).
  QuickER does not select the needed change for you
- A change the database does not accept, such as an addition whose name a remaining constraint uses, is not left out of the script.
  Such an addition is unselected at first, and the dialog tells you that the sync will stop if you select it (see [Changes the database does not accept](#changes-the-database-does-not-accept))
- When you select both a change that drops a foreign key and one that creates a foreign key with the same columns and referenced table (for example, you only rename a foreign key), leaving one of them out of the script leaves out the other too.
  Running only one of them would remove the foreign key from the database or leave two copies of it.
  The confirmation names the table and the foreign key
- When you select both a change that drops a unique constraint or primary key and one that creates a unique constraint or primary key on the same columns, leaving out the one that creates it leaves out the drop too (for example, you move a named unique constraint to other columns and add one with a new name on its old columns, or swap the columns of the primary key and a unique constraint).
  Running only the drop would leave the database without uniqueness on those columns.
  The confirmation names the unique constraint or primary key that stays in the database.
  The drop still runs when another unique constraint or primary key on the same columns remains
- In both cases, another note in the confirmation gives the reason the other change was left out, so fix the diagram and sync again.
  When you select only the drop, it runs as selected
- When the selected column drops would leave a table without any column, those column drops are left out of the script, and the confirmation names the table and the columns.
  A database table needs at least one column (SQL Server, MySQL and Oracle refuse to drop the last one, and a PostgreSQL table without columns cannot be imported back), so delete the table from the diagram and select dropping the table instead.
  Removing the primary key and dropping unique constraints of that table still run
- Adding a table that has no columns in the diagram is left out of the script, and the confirmation names the table (see [Tables without columns](#tables-without-columns)).
  A change that needs that table, such as its description, is left out and named with it, and the other changes still run
- Except on SQLite, adding or changing a column that has no data type in the diagram, and adding a table that has such a column, is left out of the script, and the confirmation names the table and the column (see [Columns without a data type](#columns-without-a-data-type)).
  A change that needs that column or table is left out and named with it, and the other changes still run
- Composite (multi-column) foreign keys are handled as first-class: a relationship holds an ordered list of column pairs, so import, DDL generation, and sync all carry every pair.
  That includes the implicit drop-and-recreate triggered by a primary-key change and SQLite's table rebuilds, and a composite foreign key is never silently narrowed to a single column

#### Changes the database does not accept

QuickER does not leave a change out of the script only because the database is certain to refuse it.
Instead, additions that would be refused are unselected at first, and the dialog tells you while such a change is selected.

The following additions are unselected at first.
The diff list shows the reason below each one, and the changes to select together with it.

| Reason | Example |
| --- | --- |
| A constraint that stays in the database uses the name | You moved a foreign key or unique constraint to another table under the same name, or renamed a table that keeps the names of its unique constraints |
| A foreign key with the same columns and referenced table stays (Oracle only, ORA-02275) | You only renamed a foreign key |
| The database refuses the types on the two ends of the foreign key | `varchar(50)` and `varchar(100)` on SQL Server |
| The foreign key can be created, but rows with the same value as the parent may be refused | See the list below |
| The referencing column of a `SET NULL` foreign key cannot be NULL (SQL Server and MySQL) | See [Referential actions](#referential-actions) |

- When you select every change that an addition waits for, the addition is selected too (selecting the drop of a foreign key's old name selects the addition of its new name, for example).
  An addition you deselected yourself is not selected, and deselecting a change does not deselect the addition
- Names are compared within the scope shown in [Detected differences](#detected-differences).
  Names that differ only in letter case count as the same name on SQL Server and MySQL, and as different names on PostgreSQL and Oracle.
  A constraint with the same name in another schema is not counted.
  A table name without a schema is in `dbo` on SQL Server and in `public` on PostgreSQL.
  On MySQL and Oracle the diagram does not hold the name of the connected schema, so such a table name counts as being in every schema.
  Schema names are compared ignoring case
- These pairs of types can be created but may refuse rows with the same value as the parent:
  - MySQL: decimals with different digits, date and time types with different fractional seconds, `datetime` and `timestamp`, `binary` of different lengths, `binary` and `varbinary`, a `varchar` that refers to a `char`, and `enum` with different members
  - Oracle: two `CHAR` or two `NCHAR` columns that differ in length or length unit
- On MySQL, `enum` columns whose members are in a different order may refuse a row even when the value is the same.
  Two `enum` columns that start with the same members, where one only has more, do work, but they are unselected at first too.
  Select the addition to create the foreign key

When a selected change is certain to be refused, the dialog lists it with the reason under "The sync will stop if you run it as it is".
Besides the additions above (except those that only may refuse rows), these changes are listed:

- A change that creates a second constraint with a name the diagram uses twice (selected at first, because only fixing the diagram helps; see [Tables and columns with the same name](#tables-and-columns-with-the-same-name))
- A change that puts in a primary key a computed column the database cannot have there (see [Primary key sync](#primary-key-sync))
- On MySQL and Oracle, a column change that a foreign key kept by the sync blocks
- On MySQL, a change that drops a primary key referenced by a foreign key kept by the sync, when the database has no other index that can take its place.
  When another index starts with a primary key column, or an expression index exists, QuickER cannot tell beforehand whether the database refuses the change, so it is not listed even if it is refused

Changes that are not listed can be refused too.
Examples are adding a foreign key whose referenced columns are not exactly the primary key or a unique constraint, and dropping a unique constraint used by a foreign key that the sync keeps.
Changes refused because of these constraints, which the diagram does not show, are not listed either.

- Disabled constraints of Oracle: the database refuses to drop a key, column, or table that a disabled foreign key refers to, to drop a column of a disabled constraint that has two or more columns, and to add a constraint with the same definition as a disabled one
- Foreign keys that refer to a table of this diagram from a table in another schema (Oracle) or another database (MySQL): the database refuses to drop the key, column, or table they refer to.
  MySQL also refuses to change the type of a column they refer to

In both cases, drop that constraint in the database, then sync again.
What happens when a change is refused is the same as when you run a listed change, described below.
On Oracle, a sync can move a unique constraint to another column and add one with a different name on the original column.
When a disabled constraint on the original column makes the database refuse that addition, the lost uniqueness of the original column does not appear in the list of constraints left dropped.
The unique constraint that was to be added appears in the next diff.

When selecting other changes as well would make it go through, those changes are named too.
For a very large diff they are not named, because finding them takes too long.
The confirmations for running and for saving the SQL show the same list first.
The list only informs you, so you can still run or save the script.

- On SQL Server and PostgreSQL, running it rolls the whole script back
- On MySQL and Oracle, changes made before the sync stops stay in the database.
  A foreign key addition that will be refused is therefore placed after the other foreign key additions, and any other refused change is placed first in the script.
  When the new side of a recreated constraint will be refused, the old constraint is not dropped
- SQLite rebuilds the table to add constraints, so nothing is listed.
  If a change is refused, the whole script rolls back

For some pairs of types QuickER cannot tell in advance whether the database accepts them (`cidr` and `inet` on PostgreSQL, for example).
Adding such a foreign key is selected at first, and the confirmation before running says that it may be refused.

#### Running the script

- On SQL Server, PostgreSQL, and SQLite the script runs in a transaction and rolls back on failure.
  On MySQL / Oracle, DDL is implicitly committed by design, so a warning explains that a mid-script failure can leave changes partially applied.
  Constraints that stay dropped after such a failure are listed, and you can restore them (see [Restoring constraints after a sync stops partway](#restoring-constraints-after-a-sync-stops-partway)).
  On these dialects a statement that the sync knows will be refused (a column change, a primary key drop, or a unique constraint drop that a foreign key kept by the sync blocks; when the sync drops every key that can support such a foreign key, those drops) runs first, so the database stays unchanged.
  A column change that the database accepts with the foreign key in place (lengthening a variable-length column where the table below says so) is not counted as refused.
  On MySQL this depends on the column's maximum length in bytes, which the sync reads on import.
  A column without that fact, or a change of character set, counts as refused.
  The sync does not read the rows, so it cannot tell beforehand whether the rows refuse a statement, and the confirmation does not say so.
  Rows can refuse, for example, a primary key or unique constraint on columns with duplicate values, `NOT NULL` on a column that holds NULL, a type that does not fit the values, a `NOT NULL` column added to a table that has rows (where the table below says so), a change to or a drop of a column that a computed column uses, and a foreign key on values that the parent does not have.
  To find out beforehand, run the script once on a copy of the production data.
  MySQL refuses a change that copies the rows of the table (such as changing a column type, adding a foreign key, or dropping the primary key) even when only a column that does not change holds the date `0000-00-00` (error 1292).
  Fix the rows that hold that date before you sync (set another date, or NULL if the column allows it).
  The sync does not check the length limits of MySQL beforehand either.
  MySQL refuses a statement that makes the columns of a primary key, unique constraint, or foreign key longer than 3,072 bytes in total (error 1071), or the columns of one row longer than 65,535 bytes in total (error 1118), even when the table has no rows.
  The sync changes columns before it drops columns, so a column that the same sync drops still counts toward the length of a row.
  If MySQL refuses the statement, shorten the columns in the diagram or take them out of the key.
  When foreign key checks (`foreign_key_checks`) are turned off on MySQL, the sync script turns them on only around the statements that drop a table and the statements that change the type of a column that a foreign key of another database refers to, and then restores the previous value.
  With the checks off, the database would not refuse those statements and would leave the foreign key of the other database broken.
  For a column type change, the sync cannot turn the checks on when the connected user has no privileges on the table in the other database, because the foreign key is not visible.
  Among the drops run together, the drops of a unique constraint that is re-created (a named constraint whose columns change) and of a primary key that is replaced run last, so a refused sync leaves that key in its old form.
  When two or more of those keys are re-created, one of them would be lost whatever the order, so one unique constraint re-creation is left out of the script and named in the confirmation; the unique constraint left in place keeps supporting the foreign key, and the other changes still run.
  Some statements may be refused because of a foreign key the sync keeps, but the sync cannot tell beforehand.
  On Oracle, they are a column change to a pair of types QuickER has not checked and dropping a key when the import did not read which key the foreign key is bound to; on MySQL, they are dropping a key on the child table of a foreign key (an index the import does not read may still support the foreign key).
  The sync treats such a statement as refused, but it can run only one of them first.
  When that statement needs drops that come before it (a foreign key that uses the same key or column), the drops you selected move to the front with it.
  When one of those drops belongs to a constraint that is added back, the statement is not moved.
  Foreign key additions run in this order: foreign keys re-added as they were dropped, foreign keys re-created with only other referential actions, foreign keys re-created with another referenced table or other column pairs, new foreign keys, and those whose referenced columns are not proven to be a key, so a foreign key that existing rows refuse does not stop the re-adds before it
- On SQL Server, PostgreSQL, MySQL, and Oracle, the sync does not check the views in the database (views are not part of the diagram), and the confirmation does not name them.
  What happens to a view that reads a column or table the sync drops depends on the database.
  PostgreSQL refuses the drop, and also a type change of a column the view reads, so the sync fails and rolls back.
  SQL Server, MySQL, and Oracle run the drop, and the view fails the next time it is queried (SQL Server refuses the drop, and also a type change of a column the view reads, only for a view created `WITH SCHEMABINDING`).
  Before syncing such a change, change or drop the view in the database.
  On SQLite, a change that would leave a view unreadable is left out and named (see [SQLite diff sync](#sqlite-diff-sync-table-rebuilds))
- The Oracle script and DDL can also be run by hand in SQL*Plus.
  Ordinary statements end with `;`, and a `/` line follows only a PL/SQL block, so each statement runs exactly once (SQL*Plus runs the previous statement again on a `/` line)

#### The notice of constraints a sync removes

On MySQL and Oracle, the confirmation before running names every primary key, unique constraint, and foreign key that may stay removed if the sync stops partway.
On SQL Server, PostgreSQL, and SQLite, a sync that stops rolls back as a whole, so this notice is not shown.

| Group | Constraints in it |
|---|---|
| Added back later | Constraints removed to change a column type or a key, and added back with the same definition |
| Added back with a new name or definition | Constraints whose name, columns, referenced table, or referential actions you changed in the diagram, and a primary key whose columns changed |
| Not added back | Constraints that go away with their column or table, and unique constraints that the new primary key replaces |

- The notice always names all of them, whether or not the database is likely to refuse something.
  If the sync runs to the end, the constraints end up as you selected
- Constraints you chose to drop are not in the notice
- "Save SQL" shows the same confirmation, and the comment at the top of the file holds the notice too.
  QuickER cannot tell you what is missing when a script you run by hand stops partway, so also save the restore script with "[Save Restore SQL](#saving-the-restore-sql)" before you run it

When a sync you run in QuickER stops partway, the constraints that stayed removed are listed and you can restore them (see [Restoring constraints after a sync stops partway](#restoring-constraints-after-a-sync-stops-partway)).

#### The settings of the tables a sync changes

When the tables a sync changes have [database-only settings](#database-only-settings), the confirmation before running lists them by table at the end of its details.
Indexes, triggers, and the like are not in the diagram, so the list of differences does not show them.
The database can refuse to change or drop a column because an index or a constraint uses it, so check the list before you run the sync.

- The list covers only the tables that the selected changes alter.
  When you only add or drop a foreign key, it covers the table that holds the foreign key
- Nothing is listed when the tables have no such settings.
  When QuickER cannot read the settings, the confirmation says so, which does not mean there are none
- `CHECK` constraints are not read from SQLite, so they are not listed
- When the database refuses the SQL and the sync stops partway, QuickER reads the database again and shows the list in the failure message too.
  It covers every table the sync changes, not only the table that caused the failure.
  It is not shown when QuickER cannot read the database again, for example after the connection drops
- The confirmation for "Save SQL" and the saved file do not have the list

#### How the dialog behaves

- **Destructive differences (drops and type changes) are unselected by default**, and executing them shows a confirmation stating that destructive changes are included.
  The names of the tables and columns to drop appear in full in a scrollable details area of the confirmation
- A SQLite run that involves rebuilds shows a dedicated confirmation listing the tables to be rebuilt.
  When the run also includes destructive differences, the same confirmation says so.
  The list of tables to rebuild and notes such as recreated foreign keys appear in full in the details area too
- A change you deselect stays deselected until you close the dialog, even when the diff is recalculated or re-read after a run.
  A difference that is unselected by default is unselected again after a re-read, even if you had selected it
- Additions that the database refuses are unselected at first, with the reason below them.
  While a change that will be refused is selected, it is listed under "The sync will stop if you run it as it is" (see [Changes the database does not accept](#changes-the-database-does-not-accept))
- When every selected change is left out of the script and there is no SQL to run, the status line shows the changes left out and the reasons
- When the initial diff detection finds no differences at all, the dialog reports that and stays open.
  Once a sync has been applied, it re-reads the diff and closes automatically if no differences remain.
  After a failed run the diff is also re-read automatically, so it reflects any partially applied changes (relevant on MySQL / Oracle).
  If re-reading the diff itself fails (for example, the connection drops), the diff and the script are cleared and nothing can be run until a recalculation succeeds, so a stale script is never run
- While the diff is being recalculated or the script is running, Recalculate Diff, Execute, Save SQL, Select All, and Deselect All are disabled, and the selection in the list cannot be changed.
  While the sync script is running or constraints are being restored, the dialog cannot be closed either, because the run would carry on outside the dialog.
  It can be closed during a recalculation

#### Restoring constraints after a sync stops partway

To change a column type or a key, the sync sometimes drops a primary key, unique constraint, or foreign key and adds it back later.
On MySQL and Oracle, a sync that stops in between leaves those constraints dropped.
When a sync stops, QuickER reads the database again, and the failure message lists the constraints that existed before the sync and are now missing.
Constraints you chose to drop are not listed.
On SQL Server, PostgreSQL, and SQLite the whole sync rolls back, so no constraints are missing.

- Click OK in the message to add the listed constraints back one at a time, with the name and definition they had before the sync.
  When the database refuses one, QuickER goes on with the rest and then shows the ones it could not restore, with the reasons
- Click Cancel to leave the database as it is.
  The list stays in a band at the top of the dialog, where you can click Restore at any time.
  Remove from List only takes a constraint you do not need off the list, and does not change the database.
  A constraint you removed is listed again if it comes back and then goes missing again
- To finish the sync, fix the cause, select the changes to run again, and then click Execute.
  The confirmation before the run also lists the missing constraints.
  A constraint that the next sync adds with the definition in the diagram leaves the list.
  A sync does not bring back a constraint that is not in the diagram, so use Restore for it
- When you add a constraint with another tool, click Recalculate Diff to take it off the list

The list is lost when you close the dialog, so a confirmation appears first if constraints are still missing.
The list is also lost if QuickER exits while the sync is running.
To prepare for that, save the SQL with [Save Restore SQL](#saving-the-restore-sql) before you run the sync.

In the following cases, a constraint cannot be added back or something is not restored.

| What happens | When | How to fix it |
|---|---|---|
| MySQL refuses to add a constraint with `Incorrect date value` (error 1292) | A row of the table holds `0000-00-00` in a date column | Fix the date in that row (set another date, or NULL if the column allows it), and then click Restore |
| Oracle refuses to add a foreign key with ORA-02270 | The referenced columns have no primary key or unique constraint | Add the referenced key first, and then click Restore |
| Oracle refuses to add a foreign key with ORA-02298 | The original foreign key was `NOVALIDATE`, and some rows have no parent | Fix those rows and click Restore, or run your own SQL with `ENABLE NOVALIDATE` |
| `AUTO_INCREMENT` of a MySQL column is not restored | The sync stopped after it removed `AUTO_INCREMENT` from the column | After restoring the primary key, add `AUTO_INCREMENT` with `ALTER TABLE … MODIFY COLUMN` to the column named in the message |

#### What changes in a re-added constraint

A constraint that the sync drops and adds back keeps its name, columns, and referential actions.
QuickER does not read the following settings, so they change to the default.
This applies to a sync that runs to the end and to Restore alike.

| Dialect | What changes | To get the original setting back |
|---|---|---|
| SQL Server | A `NONCLUSTERED` primary key becomes `CLUSTERED` when the table has no other clustered index | Drop the primary key and add it with `PRIMARY KEY NONCLUSTERED` |
| Oracle | A `DEFERRABLE` foreign key becomes `NOT DEFERRABLE` | Drop the foreign key and add it with `DEFERRABLE` |
| Oracle | A `NOVALIDATE` foreign key becomes `VALIDATE` (rows without a parent make Oracle refuse it with ORA-02298) | Drop the foreign key and add it with `ENABLE NOVALIDATE` |

### Saving the SQL and applying it by hand

The "Save SQL" button in the preview heading writes the SQL on screen to a file.
It does not change the database.
Use it when someone else runs the script or when it runs later, such as when you apply a definition changed in development to production.

You can save the script only before you run it.
After a successful run the diff is read again and the SQL in the preview changes, so save the SQL before running it if you want to keep it.

If the selected changes include table rebuilds, destructive changes, changes the database does not accept, constraints that the notice names, or warnings, a confirmation shows the same details as a run before the file is saved, without [the settings of the tables a sync changes](#the-settings-of-the-tables-a-sync-changes).
The changes that will be refused, the constraints that the notice names, and the warnings are also written, in English, in the comment at the top of the file.
That comment also holds the dialect, the name of the database that was compared, and notes for the dialect.
It does not hold the server name, the user name, or the password.
The SQL after the comment is the same as the SQL on screen.

#### Applying the script to production

The saved SQL fits the definition of the database it was compared with.
SQL saved from a comparison with a development database fails on production, or gives a different result, unless both have the same definition.

1. Connect to a database with the same definition as production (production itself, or a copy restored from it) and compare it with the diagram
2. Select the changes to apply, and write them out with "Save SQL"
3. Read the comment at the top of the file, and check the warnings and notes
4. Run the script once on a copy of the production data, and check that it runs to the end.
   The sync does not read the rows, so a statement that existing rows refuse is found only by running it
5. Back up production, and run the script following the notes in the table below
6. Compare production with the diagram again, and check that no differences remain

If the production definition changes after step 2, do not use the saved SQL; start again from step 1.

#### Notes on running the script

What QuickER does when it runs the script itself (the transaction, the rollback on failure, and the checks after the run) is not in the file.

| Dialect | How to run it | When a statement fails |
|---|---|---|
| SQL Server | `sqlcmd -I -b -i schema-sync.sql` | Everything rolls back if you put the whole script in one transaction. Otherwise the changes before the failed part stay |
| PostgreSQL | `psql -1 -v ON_ERROR_STOP=1 -f schema-sync.sql` | Everything rolls back, and the database stays unchanged |
| MySQL | `mysql --default-character-set=utf8mb4 -e "source schema-sync.sql" database_name` | Each DDL statement is committed on its own, so the changes before the failed statement stay |
| Oracle | In SQL*Plus, run `SET DEFINE OFF` and `WHENEVER SQLERROR EXIT FAILURE`, and then `@schema-sync.sql` | Each DDL statement is committed on its own, so the changes before the failed statement stay |
| SQLite | `sqlite3 -bail app.db ".read schema-sync.sql"` | The changes before the failed statement stay. If you do not stop, all rows of a rebuilt table can be lost |

The commands leave out the server and the user.
Each command stops at the first error, so keep the options.
The file is UTF-8 with a BOM.

- On SQL Server, add `BEGIN TRANSACTION;` and `GO` at the top of the script and `GO` and `COMMIT;` at the end to run it all in one transaction.
  Without `-I`, changing a table that has an index on a computed column can be refused
- On PostgreSQL, set the environment variable `PGCLIENTENCODING` to `UTF8`.
  If the client connects with another encoding, as it can on a Japanese Windows, the first statement can be refused
- On MySQL, remove `NO_BACKSLASH_ESCAPES` from the `sql_mode` of the session if it is there.
  If you leave it on, descriptions that contain `\` or quotes are refused or stored with different text.
  The SQL in the file starts with `SET NAMES utf8mb4;`, which switches the connection to UTF-8. Do not remove it.
  On a connection that is not UTF-8, non-ASCII text in an expression default can turn into `?` without an error.
  When a statement is refused partway, foreign key checks (`foreign_key_checks`) can stay turned on for that connection, so run the rest on a new connection
- On Oracle, set the character set in the environment variable `NLS_LANG` to `AL32UTF8` (`.AL32UTF8`).
  Without `SET DEFINE OFF`, an `&` in a name is read as a substitution variable.
  SQL*Plus may report `SP2-0734` for the first line, but because of the BOM it only skips that comment line

On SQLite, always back up the database file before you run the script.

- Do not put `BEGIN` and `COMMIT` around the script; inside `BEGIN`, the script's `PRAGMA foreign_keys=OFF` has no effect.
  On a connection that enforces foreign keys, rebuilding a table then deletes the rows that reference it with `ON DELETE CASCADE`, or clears their references with `ON DELETE SET NULL`.
  Neither raises an error
- A rebuild copies the rows and then drops the original table.
  If the copy fails because existing rows do not fit the new definition and the script goes on, the original table is dropped with its rows
- Only QuickER checks foreign keys, views, and triggers when it runs the script itself.
  After running the file, check each child table with `PRAGMA foreign_key_check(table);`

#### Saving the restore SQL

When a sync script you run by hand stops partway, QuickER cannot tell you which constraints are missing.
The "Save Restore SQL" button in the preview heading writes a file (`schema-restore.sql` by default) with the SQL that adds back the constraints the next sync drops.
Save it together with the sync script, and run it only if the sync stops partway.

- Constraints you chose to drop are not in the file.
  The button is disabled when the sync drops no constraint
- The same file works wherever the sync stopped.
  For a constraint that is still there, the database only refuses the statement because the name exists
- Statements for constraints whose name or definition the sync changes, or that go away with a column or table, are written as comments.
  Uncomment one only after you check that neither the old constraint nor its replacement exists
- When the list of missing constraints is shown after a sync, the "Save Restore SQL" button in that band saves the SQL for only the constraints that are missing now
- On SQLite the button is not shown.
  If a script you run by hand stops partway, go back to the backup you made before running it

Unlike the sync script, run this file to the end even when a statement is refused.

| Dialect | How to run it |
|---|---|
| SQL Server | `sqlcmd -I -i schema-restore.sql` (without `-b`) |
| PostgreSQL | `psql -f schema-restore.sql` (without `-1` and `ON_ERROR_STOP`) |
| MySQL | `mysql --default-character-set=utf8mb4 -e "source schema-restore.sql" --force database_name` (put `--force` after `-e`; before it, the option has no effect and the client stops at the first refused statement) |
| Oracle | In SQL*Plus, run `SET DEFINE OFF` and then `@schema-restore.sql` (without `WHENEVER SQLERROR EXIT`) |

The notes on character sets are the same as [for the sync script](#notes-on-running-the-script).
After running the file, compare the diagram with the database and check that the constraints are all there.

### Primary key sync

Changing a table's primary key in the diagram (adding or removing it, or changing the set or order of its key columns) is detected as a single per-table diff item, unselected by default.
The old primary-key constraint is located by querying the database catalog at run time, so imported databases with arbitrary constraint names work.
The script drops the old key first, applies any selected column alterations, and then adds the new key, so a change that also makes the old key column nullable succeeds in one sync.
A column that joins the new key becomes `NOT NULL` as part of the primary-key change, even when that column's own change is not selected (its type stays as it is in the database).
A computed (generated) column that joins the new key is not altered, though.
SQL Server cannot alter a computed column, and PostgreSQL and Oracle make the column `NOT NULL` when they add the primary key.
SQL Server refuses a computed column that allows NULL in a primary key, and MySQL refuses a virtual generated column.
When you select a primary key change that puts such a column in the new key, the dialog tells you that the sync will stop (see [Changes the database does not accept](#changes-the-database-does-not-accept)).
A stored generated column can be part of a primary key on MySQL.

Foreign keys that rely on the changed primary key (they refer to the same columns as the old key) are dropped and re-created automatically around the change, while foreign keys that refer to a unique constraint are left alone.

<!-- dialect-table: foreign-key-rebuilds -->

| | SQL Server | PostgreSQL | MySQL | Oracle | SQLite |
| --- | :-: | :-: | :-: | :-: | :-: |
| Altering a column drops and re-adds its foreign keys | ✅ | — (only when both ends change and the ends in between do not match) | ✅ | — (only when both ends change and the ends in between do not match) | — (the table is rebuilt) |
| Altering a key column drops and re-adds the primary key and unique constraints | ✅ | — | — | — | — (the table is rebuilt) |
| A foreign key resting on the index of a dropped primary key or unique constraint is re-added | — | — | ✅ | — | — |
| Referencing columns must follow the order of the referenced key | ✅ | — | ✅ | — | — |
| String types differing only in length are allowed on the two ends | — (error 1753) | ✅ | ✅ | ✅ (same length unit) | ✅ |
| Integer types differing only in width are allowed on the two ends | — (error 1778) | ✅ | — (error 3780) | ✅ (`NUMBER` without decimals) | ✅ |
| A variable-length column can be lengthened with its foreign key in place | — (error 5074) | ✅ | ✅ (while the length prefix stays 1 byte up to 255 bytes, or 2 bytes from 256) | ✅ | ✅ |
| A failed re-add can leave the foreign key dropped | — | — | ✅ | ✅ | — |
| Changing the type kind of a column needs the column to be empty | — | — | — | ✅ (ORA-01439) | — |
| Lowering the precision, scale or fractional seconds of a column needs the column to be empty | — | — | — | ✅ (ORA-01440, ORA-30082) | — |
| Adding a `NOT NULL` column needs the table to be empty | ✅ | ✅ | — (filled with the type's implicit default; by default, refused for `date`, `datetime`, and spatial types) | ✅ (ORA-01758) | ✅ |
| Changing a column that a computed column uses is refused | ✅ | ✅ (type changes) | — | ✅ (ORA-54031) | — (the table is rebuilt) |

On MySQL, adding a `NOT NULL` `timestamp` column fills the existing rows with `0000-00-00 00:00:00` without an error under the default settings (or with the current date and time, depending on the settings).
The confirmation before running names that column (a column of a new table is not named, because the table has no rows).
To avoid it, add the column as nullable, fill in the values, and then make it `NOT NULL`.

A primary key dropped by a key column change (see the table above) is added back with its original name.
When the primary key itself changes, the new primary key also gets the name of the old one.
A primary key added to a table that had none is named `PK_{table}`.
The database refuses a change that gives another constraint the name a primary key keeps (see [Tables and columns with the same name](#tables-and-columns-with-the-same-name)).
Some settings other than the name can change (see [What changes in a re-added constraint](#what-changes-in-a-re-added-constraint)).
On MySQL, a foreign key of the table whose primary key changes is also dropped and re-created when its columns lead the old primary key, because the primary key cannot be dropped while it is the only index supporting that foreign key.
The same applies when dropping a unique constraint whose index is the only one supporting a foreign key (MySQL refuses with error 1553 otherwise).
When a change leaves the two ends of a foreign key in the database with types that do not match after the sync (altering the type of only one side, for example), the foreign key is not dropped and re-added, and the column change fails as it is (the database stays unchanged).
The confirmation names such a foreign key on every dialect, also on PostgreSQL and Oracle, which change the column with the foreign key in place.
When the sync changes both ends to types that match, PostgreSQL and Oracle still drop the foreign key and re-add it after the column changes if the ends do not match while only one of them has changed, because the database refuses the first column change otherwise.
The column changes that the table above allows only on an empty column are a change of the type kind (the base type name, such as `NUMBER` to `NVARCHAR2`), lowering the precision, scale or fractional seconds, and adding or removing the time zone part.
Swapping a fixed-length and a variable-length string of the same family (`CHAR` and `VARCHAR2`, `NCHAR` and `NVARCHAR2`) without making it shorter is not counted as a change of the type kind there, because Oracle accepts it on a column that holds values.
If the column has data, the change fails, and the constraints dropped before it stay dropped (see [The notice of constraints a sync removes](#the-notice-of-constraints-a-sync-removes)).
QuickER treats such a type difference as one that can make re-adding the foreign key fail, and on MySQL / Oracle a failed re-add leaves the foreign key missing.
Integer types that differ only in width are not a mismatch where the table above allows them on the two ends.
Other pairs of different types that the database accepts, along with rows that have the same value as the parent, are not a mismatch either, and the foreign key is dropped and re-added as usual (decimal precisions on PostgreSQL and Oracle, integers referring to decimals on PostgreSQL, and a `char` that refers to a `varchar` on PostgreSQL and MySQL, for example).
A pair that can be created but may refuse existing rows counts as a mismatch, so that a foreign key already in place is not lost when it is re-added (the MySQL pairs listed in [Changes the database does not accept](#changes-the-database-does-not-accept)).
A sync that can change the column with the foreign key in place goes through when the database accepts the types.
A sync that has to drop and re-add a mismatched foreign key, such as one that changes the primary key the foreign key refers to, stops at that step, because QuickER does not drop such a foreign key.
Only a change of type counts, pair by pair: a column pair whose two ends already have different types that the database accepts is not counted when the sync changes only the nullability of its columns, the primary key it refers to, or the types of another pair of the same foreign key.
An addition or a recreate of a foreign key is not left out of the script.
An addition whose types are not accepted is unselected at first, and the dialog tells you that the sync will stop if you select it (see [Changes the database does not accept](#changes-the-database-does-not-accept)).
A column pair that no foreign key in the database has yet is checked even when the sync changes neither column, because the database has never accepted its types.
On MySQL and Oracle, a recreate whose new side will be refused does not drop the old foreign key, so the foreign key keeps its current definition.
SQLite rebuilds the table and does not check the types of a foreign key, so it applies the addition or the recreate as selected.
String types that differ only in length (`varchar(50)` and `varchar(100)`, for example) are not a mismatch where the table above allows them on the two ends; on Oracle the length unit (`CHAR` / `BYTE`) must be the same on both ends.
Changing the length of one end drops and re-adds the foreign key as usual.
SQL Server cannot create a foreign key whose ends differ in length (error 1753), so the DDL adds a comment before such a foreign key.
The confirmation dialog lists those foreign keys so that you can change both ends to the same type.
The other foreign keys are still dropped and re-added as usual, so the script contains those statements.
Where the table above says DDL is committed implicitly, the change that the remaining foreign key refuses is placed first in the script, so the sync fails before anything is dropped.
A column change that the database accepts with the foreign key in place is not placed first.
A foreign key re-created with another referenced table or other column pairs is refused when rows hold values that the new parent does not have.
The database refuses a foreign key that the sync re-adds, adds or changes when its referenced columns are not exactly the primary key or a unique constraint after the sync.
The confirmation dialog does not warn about this beforehand.
The whole script then rolls back, or, where the table above says so, foreign keys dropped earlier can stay dropped (see [The notice of constraints a sync removes](#the-notice-of-constraints-a-sync-removes)).
Such foreign keys run after every other foreign key addition, so no other foreign key is left dropped.
They are written in the diagram's column order, because there is no key to follow.
Only the set of referenced columns is compared, so a different column order alone is not refused: where the table above says the referencing columns must follow the order of the referenced key, the sync writes them in that order.

### Description sync

Table and column descriptions sync on the four dialects that have a description mechanism.

<!-- dialect-table: descriptions -->

| Dialect | Imported from | Written with | Characters outside the Basic Multilingual Plane |
| --- | --- | --- | --- |
| SQL Server | `MS_Description` extended properties | `MS_Description` extended properties (the sync checks for an existing one to choose between add and update) | ✅ |
| PostgreSQL | `obj_description` / `col_description` | `COMMENT ON` | ✅ |
| MySQL | `TABLE_COMMENT` / `COLUMN_COMMENT` | `COMMENT` clauses | — (saved as `?`) |
| Oracle | `user_tab_comments` / `user_col_comments` | `COMMENT ON` | ✅ |
| SQLite | — (no description mechanism) | — (the DDL writes comment lines; not diffed or synced) | |

Where the table shows `COMMENT ON` or `COMMENT` clauses, the sync simply re-runs the statement or clause, which is idempotent in itself.
Clearing a description in the diagram removes it.
A description made only of spaces counts as no description: the DDL does not write it, the diff treats it as empty, and syncing it removes the description from the database.
A description is written only by its own description item, so adding a column does not set the column's description unless that item is selected too (on every dialect, including MySQL).
Where the table shows a character outside the Basic Multilingual Plane (such as an emoji) is saved as `?`, the comparison turns those characters in the diagram's description into `?` first, so syncing or applying the DDL does not leave a difference behind.
The sync confirmation names each such description, and the DDL writes a note before it.

On SQL Server, the description of a table without a schema goes to the schema the table itself goes to.
That is `dbo` in diff sync, and in the DDL the default schema of the user who runs it (taken from `SCHEMA_NAME()`); see [Table names without a schema](#table-names-without-a-schema).

### What MySQL's `MODIFY COLUMN` re-specifies

MySQL has no statement that changes only a column's comment, and none that changes only its position.
Both go through `ALTER TABLE ... MODIFY COLUMN`, which re-states the **whole** column definition: whatever the new definition leaves out is dropped from the column.
MySQL commits DDL implicitly, so there is no rolling that back.

QuickER therefore rebuilds the definition from `information_schema.COLUMNS` at execution time and replaces only what the change is about.

- **Description sync and column-order sync** replace only the trailing clause they exist to change (the comment, or `AFTER` / `FIRST`), and **altering a column** (a type or nullability change) replaces only the type and the nullability.
  Everything the diagram does not model is carried over untouched: `DEFAULT` (literal and expression, `BIT` and binary literals included), `AUTO_INCREMENT`, the collation and with it the character set, `ON UPDATE CURRENT_TIMESTAMP`, `INVISIBLE`, a spatial `SRID`, and generated (`VIRTUAL` / `STORED`) columns.
  Column-order sync and altering a column preserve the column's existing comment as well (changing it is the job of the description sync item).
- **Altering a column** writes the collation only when the new type is a string type (`JSON` and some other types do not accept `COLLATE`).
  Changing a string column to an `nchar` or `nvarchar` spelling keeps its current character set, although those spellings stand for `utf8mb3` when the column is created.
  When the new type itself names a character set or a collation (`varchar(30) CHARACTER SET latin1`), that one is used.
  The import does not bring the character set back, so such a type keeps showing up as a difference after the sync.
  When the new type is `datetime` or `timestamp`, a `CURRENT_TIMESTAMP` default and `ON UPDATE CURRENT_TIMESTAMP` are written with the fractional-second digits of the new type, because MySQL requires them to match.
  When a kept attribute does not fit the new type (a default of `'abc'` kept while changing to `int`, for example), the change fails with a MySQL error.
  Such diffs are unselected by default.
- **Changing the primary key** removes `AUTO_INCREMENT` from an old primary key column when it drops the key, because MySQL refuses to drop it otherwise (error 1075).
  When another index starts with that column, MySQL accepts the drop, so `AUTO_INCREMENT` stays.
  When it is removed, `AUTO_INCREMENT` is not added back because the diagram cannot represent it (the comment, default, and other attributes are carried over from the live definition).
  `ADD PRIMARY KEY` makes the columns of the new key `NOT NULL`.
  The column definition is not re-stated for that, so members, defaults and collations stay as they are.
- **Dropping a unique constraint** is not offered when it is the last index that starts with an `AUTO_INCREMENT` column, even when the diagram does not have the constraint (the index of a `serial` column, for example).
  MySQL refuses to drop the last index that starts with such a column (error 1075).
  When the sync drops the column too, `AUTO_INCREMENT` is removed together with the index, so both can be dropped.
  Re-creating that last unique constraint on other columns is still offered, and it fails with error 1075 when you select it.
- **Dropping a foreign key** also drops a non-unique index with the same name as the foreign key, unless another foreign key needs it.
  MySQL creates such an index for a foreign key that has no suitable index and keeps it after the foreign key is dropped, so re-creating a foreign key of the same name on other columns would fail (error 1061).
  When another foreign key needs the index, the index is renamed instead, so that its name is free again.
  The new name is that of a foreign key of the same table that needs the index, or `ix_{table}_{hash}` when that name is taken or only a foreign key that refers to this table needs the index.
  An index you created yourself with the same name as the foreign key is dropped or renamed too, because the catalog cannot tell the two apart.
  A unique index is never dropped this way.
  When two foreign keys of the same table are dropped, the index they share is checked again after both are dropped, because the other foreign key still uses it when the first one is dropped.
  Re-adding them in another column order then does not fail with error 1061.

The catalog returns some definitions with other characters than the ones they were written with, and writing those back would damage a column you did not change.
QuickER handles them as follows.

- A literal default of a `binary` or `varbinary` column, and a string default that contains an emoji, are read from the column itself instead of the catalog.
  This read needs the `SELECT` privilege on the table.
  Without it, the sync stops with an error before it changes that column.
- An expression default and a generated-column expression that contain non-ASCII characters are converted back to the original text before they are written.
- An emoji in an `enum` or `set` member comes back as `?`, and the real character cannot be read anywhere.
  An expression can also hold bytes that cannot be converted back (a `_latin1 x'E9'` literal, for example).
  The sync leaves out changes that would write such a definition back (the type, the description or the column order), and the confirmation names the column and the definition.
  For a column of a new table, the table is created and only the description of the column is left out.
  The same goes for a member that contains a real `?`.

To change a column whose members contain an emoji, write the real members in its data type in the diagram.
The type change is then applied, but the next comparison shows the same difference again, because the import still reads the emoji as `?`.
To change its description or its position, run your own `ALTER TABLE ... MODIFY COLUMN` with the full definition.

Two more things do not come through the rebuild, both because the catalog does not record them the way they were written:

- `COLUMN_FORMAT` and `STORAGE` (NDB Cluster) have no `information_schema` column to read them from, so they cannot be carried over.
- A character-set introducer on a string literal inside a generated-column expression (`_latin1'x'`) is re-parsed and written back under the connection's character set (`_utf8mb4'x'`).
  The expression still means the same thing; only the text the catalog records for it changes.

For description sync and column-order sync, if the column no longer exists when the script runs, its statement folds into a no-op, and the run is still reported as successful, since nothing failed.
Altering a column fails when the column does not exist, because a selected change that silently does nothing would be wrong.
If the column does exist but its definition cannot be rebuilt, the statement fails instead, so a half-applied column order is never reported as a success.

Before running the script, the sync clears `NO_BACKSLASH_ESCAPES` from its own session's `sql_mode`; the global setting is not touched.
QuickER escapes the literals it writes under MySQL's default rule, and under that mode the same text would be stored with its backslashes doubled.

The live rebuild is one more reason MariaDB is out of scope.
It records `COLUMN_DEFAULT` with different semantics, so a definition rebuilt from its catalog cannot be guaranteed to reproduce the column.

### SQLite diff sync (table rebuilds)

Because SQLite's `ALTER TABLE` supports only limited changes, a table is rebuilt when the sync changes or drops one of its columns, changes its primary key, adds or drops a unique constraint or a foreign key, or reorders its columns.
Adding a column runs as `ALTER TABLE ADD COLUMN` when nothing else in the same sync rebuilds that table, and otherwise the new column becomes part of the rebuild.
A new table is created from the combined definition of "the database's current state + the selected differences," the data is migrated, the old table is swapped out, and auxiliary objects such as indexes are recreated.
The new table is first created under the name `quicker_sync_rebuild_{table}`.
That name starts with the prefix QuickER reserves (see [What the import looks at](#what-the-import-looks-at)), so it does not clash with the names of your tables.
Before creating it, the script drops a table with that name if one exists (`DROP TABLE IF EXISTS`), so a table left behind by a sync script you ran by hand that failed partway is removed by the next rebuild of the same table.
The rows are kept even when none of the old columns remain (all of them are dropped and new columns are added): the new columns are NULL, as on the other dialects.
A new `NOT NULL` column makes the rebuild fail on a table with rows, and the sync rolls back; a new `INTEGER PRIMARY KEY` column is filled with row numbers instead, where the other dialects refuse to add a `NOT NULL` key column to a table with rows.
The rebuild runs inside a transaction, and before committing it checks foreign-key integrity (`PRAGMA foreign_key_check`); if the sync added violations it rolls back and reports the violating tables.
SQLite does not check foreign keys by default, so databases that hold child rows without a parent are common, and violations that existed before the sync do not make it fail.
The check runs per child table (`PRAGMA foreign_key_check(table)`), because the database-wide check fails as a whole when any foreign key references a parent column that is not unique or does not exist ("foreign key mismatch").
The check of a child table also fails when the parent's key (primary key, unique constraint or unique index) uses a collation the application registered outside the database, because QuickER's connection does not have that collation ("no such collation sequence").
SQLite also cannot check a foreign key when the only unique index on the parent columns uses a collation other than the default of its column, even a built-in one ("foreign key mismatch").
If the sync adds such a foreign key, or moves the parent's key off the referenced columns, the check after the sync fails, so the sync rolls back and names the child table.
For a child table whose check already fails before the sync, QuickER instead compares, before and after the sync, whether each foreign key has a key to refer to.
Such a key is an integer primary key, or a primary key, unique constraint or unique index on exactly the referenced columns in which every column uses its default collation.
If the sync adds to the foreign keys without such a key, it rolls back and names them.
Rows without a parent in that child table are not caught, whether they were there before or the sync created them.
To add a foreign key that was rolled back, change the parent key in the database to use the default collation of its column, with a built-in collation as that default, then import again.
The sync script does not contain the database-wide check; if you run the script by hand (see [Saving the SQL and applying it by hand](#saving-the-sql-and-applying-it-by-hand)), check each child table with `PRAGMA foreign_key_check(table);` afterwards.
A view that refers to a rebuilt table does not stop the rebuild, and it keeps pointing at the rebuilt table (`PRAGMA legacy_alter_table` is turned on for the duration).
A change that would leave a view unreadable is left out of the script beforehand (see below).
If the sync still breaks a view, for example one that refers to a dropped column, it rolls back and names the view.
A trigger that refers to a rebuilt table also stays, and the rebuild recreates the table's own triggers from their `CREATE` statements.
It recreates them in the order they were created, so triggers that fire on the same event keep their firing order.
SQLite does not check a trigger's body during the rebuild, so a change that removes a column or table a trigger uses would otherwise commit and make the trigger fail the next time it fires.
A change that would do that is left out of the script beforehand as well (see below).
If the sync still leaves a trigger that can no longer fire, it rolls back and names the trigger.
An index that reads a dropped column cannot be recreated, so dropping such a column is left out of the script beforehand as well (see below).
QuickER runs the definitions it read from the database only when each one is a single `CREATE` statement, and its SQLite connections refuse `ATTACH`, so a database file whose definitions were edited cannot make the import or the sync write to another file.
A table with such a definition is not rebuilt, and the execution confirmation names it.

```mermaid
flowchart TD
  q{"Does the same sync change or drop a column of the table, change its primary key, add or drop a unique constraint or foreign key, or reorder its columns?"}
  q -- "No (only columns are added)" --> add["ALTER TABLE ADD COLUMN"]
  q -- "Yes" --> n1
  subgraph tx["Transaction"]
    direction TB
    n1["Create a new table from the database's current state + the selected differences"] --> n2["Migrate the data"] --> n3["Swap out the old table"] --> n4["Recreate auxiliary objects such as indexes"] --> chk{"Did the sync add foreign key violations, break a view, or leave a trigger that cannot fire?"}
  end
  chk -- "Yes" --> rb["Roll back and report the violating tables, views, or triggers"]
  chk -- "No" --> ok["Commit"]
```

The rebuilt table is created from the diagram's definition, so anything outside [what the diagram models](#modeling-fidelity) is **not** reproduced and is silently lost.
That covers every element the table there marks as lost in a rebuild, which is exactly why the `DEFAULT` values you set outside QuickER disappear after a rebuild.
Implicit auto-numbering is also safe as long as the diagram's declared type is `INTEGER`, because such a primary key stays a rowid alias in the rebuilt table (a key declared `INT`, which is what a diagram created in QuickER or converted through another dialect holds, was never an alias to begin with; see [the SQLite rowid alias](#the-sqlite-rowid-alias)).
A column that the sync turns into the rowid alias must not hold NULL; if it does, the sync fails and rolls back instead of numbering those rows (see the same section).

To make the loss visible, QuickER reads the live `CREATE TABLE` statement of every table it is about to rebuild and lists the attributes it found in the execution-confirmation dialog.
If the table needs those attributes, re-apply them yourself after the sync, or run the change as hand-written SQL.
A table that depends on `WITHOUT ROWID` or `STRICT` comes back as an ordinary rowid, non-strict table, so do not sync it through a rebuild; apply the change as hand-written SQL instead.
Adding a column to a `STRICT` table does not rebuild it, and SQLite refuses the column unless its declared type is `INT`, `INTEGER`, `REAL`, `TEXT`, `BLOB` or `ANY` (in any case, without arguments; `INT(10)` is refused).
Adding any other column stops the sync and rolls it back.
To add it, change the column's type in the diagram to one of those types.
When another selected change rebuilds the same table, the rebuild adds the column, because it creates the table without `STRICT`.
`NOT DEFERRABLE` and `DEFERRABLE INITIALLY IMMEDIATE` check immediately, the same as the default, so losing them changes nothing and they are not listed.

A table that holds something the import left out of the diagram (the second of two columns whose names differ only in case or surrounding spaces, a foreign key to a table that is not in the diagram or does not exist, a disabled constraint, and so on, each named by an import warning) is not rebuilt.
A rebuild would silently drop what the import left out, together with its data.
The changes that would rebuild that table (altering or dropping columns, changing primary keys, unique constraints or foreign keys, and reordering columns) are left out of the script, together with drops of the tables and columns its foreign keys refer to, and the confirmation names the table and what the import left out.
Adding columns and dropping the table still run.
To sync the table, fix what the import warning names in the database (rename the column, drop the foreign key, and so on) and import it again.

Views are not part of the diagram, and the sync does not change them, so a change that removes what a view reads would, if it ran as is, leave the view unreadable.
Before building the script, QuickER copies the database's tables and views, without their rows, into an in-memory database, applies the selected changes to that copy, and asks SQLite whether each view can still be read.
A change that would leave a view unreadable is left out of the script, and the confirmation names the table and the views.
Only dropping a column, adding a column, and dropping a table can do that, so the other changes to the same table still run.
A view that reads a dropped column or table is named, and so is a view that uses `SELECT *` with an explicit column list when a column is added.
A `SELECT *` view without a column list keeps working with fewer columns, so dropping a column it does not name does not stop the sync.
To apply such a change, first change or drop the view in the database, then import again.
A view over a table that the copy cannot recreate (one that uses a collation or virtual table module registered outside the database) is not checked when the script is built, and neither is a view that uses a function registered by an application.
If such a view breaks, the check after the rebuild rolls the sync back and names the view, as described above.

Triggers are not part of the diagram either, and they are checked the same way.
The in-memory copy also holds the triggers and indexes, and for each trigger QuickER asks SQLite to prepare, without running them, the inserts, updates, and deletes that would fire it.
A change that would make a trigger fail when it fires is left out of the script, and the confirmation names the table and the triggers.
Again, only dropping a column, adding a column, and dropping a table can do that, and changing a column's type does not.
A trigger that uses a dropped column or table is named, whether it belongs to the rebuilt table, another table, or a view (`INSTEAD OF`), and so is a trigger that inserts into the table without a column list when a column is added.
A trigger on a dropped table goes away with the table and is not named, and neither is a trigger on `UPDATE OF` a dropped column, which simply never fires again.
To apply such a change, first change or drop the trigger in the database, then import again.
The copy keeps the primary key and unique constraints whose columns remain, but not the key changes that the same sync makes.
A trigger whose `ON CONFLICT` target the same sync removes is therefore not caught when the script is built, and the check after the rebuild rolls the sync back and names the trigger.
A trigger over a table that the copy cannot recreate (one that uses a collation or virtual table module registered outside the database) is not checked when the script is built.
A trigger that uses a function registered by an application cannot be prepared outside that application, so QuickER does not check it.

Some views and triggers read or write columns by position rather than by name: a `SELECT *` view with an explicit column list, a trigger that inserts without a column list, and a trigger that runs `INSERT … SELECT *`.
A change that keeps the number of columns but moves the remaining ones (reordering columns, or renaming a column in the middle, which is a drop and an add) leaves them readable, but they then read or write another column.
QuickER adds a column at the end of the table in the in-memory copy and treats the views and triggers that stop working as the ones that use positions.
For such a table, dropping, adding, and reordering its columns are left out of the script, and the confirmation names the table and the views and triggers.
A view that reads several tables can also read another column when one table loses a column and another gains one, even though the remaining columns of each table keep their positions.
QuickER applies all the selected changes to the copy and compares, for each output column of each view, the table and column it reads before and after (output columns are matched by name and by their order among columns of the same name).
For a view that starts reading another column, the changes to the tables it reads by position are left out and named.
If it reads no table by position (a `SELECT *` view without a column list over two tables, where one table gains a column with the same name as a column of the other), the changes to every changed table it reads are left out.
Triggers that write across tables this way are not checked, because a trigger shows which column it writes only when it fires.
To apply such a change, first change or drop the view or trigger in the database, then import again.

Indexes are not part of the diagram either, and the rebuild recreates the table's indexes from their `CREATE` statements.
An index that reads a dropped column, whether in its column list, in an expression, or in the `WHERE` clause of a partial index, cannot be recreated, so the sync would fail at that statement and roll back.
The in-memory copy also recreates the indexes, and QuickER counts an index that the copy could create before the change but not after it.
For such a table, dropping its columns is left out of the script, and the confirmation names the table and the indexes.
Every column drop on that table is left out, including drops of columns the index does not read, the same table-wide rule as for views and triggers.
Adding columns, changing types, and dropping the table itself still run, because they do not break an index (dropping a table drops its indexes with it).
Renaming a column is a drop and an add, so only the drop is left out: after the sync the table holds both the old column and the new one.
Once you drop or change the index in the database and import again, the next sync runs the remaining drop.
An index that uses a collation or function registered outside the database cannot be created in the copy, so it is not counted as an index that a column drop breaks; the next paragraph covers it.

Objects that use a collation or function registered outside the database, for example by an application, cannot be recreated or read over QuickER's connection, because that connection does not have them registered.
Rebuilding a table that has either of the following ends with the whole sync rolled back:

- an index that uses such a collation or function, because it cannot be recreated
- a virtual generated column (`VIRTUAL`) that uses such a function, because it cannot be read during the copy
- a primary key of a `WITHOUT ROWID` table that uses such a collation, even one inherited from its column, because the copy reads the rows through the primary key

In addition, a single index that uses such a collation makes the rebuild of every other table fail too, when the rename (`RENAME`) reads the whole schema again.
This also applies to an index that does not name the collation itself but inherits it from its column.
A collation written in the column list of a primary key or unique constraint (`UNIQUE (code COLLATE name)`) makes the rebuild of every other table fail as well.
QuickER finds these objects at import and leaves out of the script the changes that rebuild those tables (for a collation index or constraint, every other table), with the same scope as for content the import dropped, and the confirmation names the tables and the objects.
Adding columns, dropping tables, and creating new tables do not rebuild a table, so they still run.
To sync, drop the index in the database or change it to a built-in collation (`BINARY`, `NOCASE`, `RTRIM`) or built-in functions, then import again.
For a virtual generated column, drop the column or make it a regular column, then import again.
A table with a virtual generated column that uses such a function skips every rebuild, including a change that drops that column, because QuickER does not check whether the copy reads the column; this is a deliberate choice on the safe side.
A `STORED` generated column copies its stored value, so its table can be rebuilt, and a constraint (such as `UNIQUE`) that only inherits such a collation from its column does not block other tables, so neither is left out.

The sync-target SQLite file can also be created fresh with the "Create new" button in the connection dialog.
Apply the whole diagram to an empty database to set it up from scratch.

## Dialect switching

The "Target DB:" combo on the right of the toolbar switches the diagram's target DBMS at any time.

- Each column type is converted automatically along the path "source dialect → neutral canonical type → new dialect" where a mapping exists
- Columns that could not be converted keep their original types and are listed in a warning dialog
- The switch and the type conversions are undone together with a single Undo

The CLI's `quicker ddl` and the MCP tool `generate_ddl`, given a dialect other than the diagram's, apply the same conversion to a copy of the diagram and write the DDL of the copy, leaving the diagram file as it is (see [quicker ddl](cli.md#quicker-ddl)).

Before the switch, a confirmation dialog lists the following:

- Types that cannot be converted (see [Unconvertible types](#unconvertible-types) and [Limits of the target dialect](#limits-of-the-target-dialect))
- Columns with no precision limit and a scale of 0, converted to a 38-digit decimal (see [Unconvertible types](#unconvertible-types))
- Names the target dialect refuses, and the marks of columns the database numbers that the switch removes (see [Names the target refuses and numbering marks](#names-the-target-refuses-and-numbering-marks))
- Columns written as `serial`, which lose their automatic numbering (see the same section)

### Unconvertible types

The columns in this table convert only to some dialects, or convert with a change noted in the cell.
A column marked ✅ is converted (a column already in the target's dialect stays as it is), and the others are listed as unconvertible.

<!-- dialect-table: unconvertible-types -->

| Column in the source diagram | SQL Server | PostgreSQL | MySQL | Oracle | SQLite |
| --- | :-: | :-: | :-: | :-: | :-: |
| Negative scale (PostgreSQL `numeric(10,-2)`, Oracle `NUMBER(10,-2)`) | — | ✅ | — | ✅ | — |
| String or binary without a length (PostgreSQL `varchar`, SQLite `VARCHAR` / `VARBINARY`) | — | ✅ | — | — | ✅ |
| `decimal` without a precision (Oracle `NUMBER`, PostgreSQL `numeric`) | — | ✅ | — | ✅ | ✅ |
| No precision limit with a nonzero scale (Oracle `NUMBER(*,2)`) | — | — | — | ✅ | ✅ |
| No precision limit with a scale of 0 (Oracle `INTEGER`, `SMALLINT`, `NUMBER(*,0)`) | ✅ (`decimal(38,0)`, up to 38 digits) | ✅ (`numeric(38,0)`, up to 38 digits) | ✅ (`decimal(38,0)`, up to 38 digits) | ✅ | ✅ |
| Row version (SQL Server `rowversion` / `timestamp`) | ✅ | — | — | — | ✅ (`BLOB`, NOT NULL lifted) |

- A negative scale rounds the value, to hundreds for `-2`.
  SQL Server and MySQL reject it outright, and SQLite's `DECIMAL` is an affinity that carries no rounding at all, so such a column is reported as unconvertible rather than written out as DDL that will not run
- MySQL and Oracle reject a `varchar` / `VARCHAR2` with no length, and SQL Server quietly creates a **one-character** column when the length is omitted.
  Give the column a length in the source diagram before switching
- A bare `decimal` means `decimal(18,0)` on SQL Server and `decimal(10,0)` on MySQL, a column that quietly rounds away the fractional part
- Oracle's `INTEGER` and `SMALLINT` are a `NUMBER(*,0)`, an integer with no precision limit.
  A dialect that cannot declare it without a precision gets a 38-digit decimal, and the confirmation lists the column, because a value of more than 38 digits no longer fits
- PostgreSQL's `numeric` cannot declare a scale without a precision, and a bare `numeric` would drop the scale
- On SQLite, SQL Server's `rowversion` / `timestamp` loses its NOT NULL, because SQLite assigns nothing, so a locally created row has no version until a sync writes one.
  The conversion is one-way: converting that `BLOB` back to SQL Server yields `varbinary(max)`, not a row version.
  See [Multi-target repositories](code-generation-backends.md#multi-target-repositories-sqlserver--sqlite) for what the column means on each side, and [Bidirectional sync support](code-generation-sync.md#bidirectional-sync-support---generate-sync-support) for generating the code that keeps the two databases in step

### Limits of the target dialect

A length or precision beyond the target's limit is listed as unconvertible, because writing it out as is would make the DDL fail when applied.

<!-- dialect-table: target-limits -->

| Dialect | Strings and binaries | Decimal precision | Decimal scale | Fractional seconds |
| --- | --- | --- | --- | --- |
| SQL Server | `nvarchar` / `nchar` 4000, `varchar` / `char` / `binary` / `varbinary` 8000 | 38 | 0 to the precision | 7 |
| PostgreSQL | `varchar` / `char` 10,485,760 | 1000 | -1000 to 1000 | 6 |
| MySQL | `char` / `binary` 255, `varchar` 16,383, `varbinary` 65,532 | 65 | 0 to 30 | 6 |
| Oracle (`MAX_STRING_SIZE = STANDARD`) | `NVARCHAR2` 2000, `VARCHAR2` 4000, `NCHAR` 1000, `CHAR` / `RAW` 2000 | 38 | -84 to 127 | 9 |

- PostgreSQL accepts fractional seconds beyond 6 places (`timestamp(7)`) but rounds them to 6, so they are listed as well
- MySQL's `varchar` limit is that of `utf8mb4` (16,383 characters), and for generated DDL, MySQL decides whether the whole row fits in 65,535 bytes when the DDL is applied (for the sync, see [Running the script](#running-the-script))
- Oracle's limits for strings and `RAW` are those of `MAX_STRING_SIZE = STANDARD`, the default.
  QuickER does not know the connected database's setting, so a column beyond these limits is listed as unconvertible even for a `MAX_STRING_SIZE = EXTENDED` database

### MySQL integers

A MySQL integer is converted by the range of values it holds, sign included.
A signed `tinyint` (-128 to 127) becomes a 16-bit integer, because the 8-bit integer the other dialects share is unsigned (0 to 255, like SQL Server's `tinyint`).
A `tinyint(1)` is read as a Boolean, since that is how MySQL usually declares one.

<!-- dialect-table: mysql-integers -->

| MySQL | Neutral type | SQL Server |
| --- | --- | --- |
| `tinyint unsigned` | 8-bit integer (unsigned) | `tinyint` |
| `tinyint` | 16-bit integer | `smallint` |
| `smallint unsigned` | 32-bit integer | `int` |
| `mediumint`, `mediumint unsigned` | 32-bit integer | `int` |
| `int unsigned` | 64-bit integer | `bigint` |
| `bigint unsigned` | `decimal(20,0)` | `decimal(20,0)` |
| `tinyint(1)` | Boolean | `bit` |

### Names the target refuses and numbering marks

- A name that the target dialect would refuse (longer than its limit, or holding a character it cannot store) is not changed by the switch.
  The confirmation dialog lists such names, with their place and the reason, together with the columns above, because DDL generation and sync stop on them until they are changed.
  See [Identifier length limits](#identifier-length-limits)
- The mark of a column the database numbers (automatic numbering that refuses given values) is removed when the target dialect cannot hold such a column.
  The confirmation lists those columns, and the single Undo brings the marks back as well.
  See [Columns the database numbers](code-generation-columns.md#columns-the-database-numbers)
- `serial` on PostgreSQL and MySQL (`bigserial` and `smallserial` as well) creates a column and its automatic numbering in one notation.
  For another dialect only the column's type is converted (PostgreSQL's `serial` becomes SQL Server's `int`), and the confirmation lists those columns.
  After the switch, give the column a value when you insert a row

## DDL generation

Choose SQL DDL from "Export" on the toolbar to output the full set of CREATE statements in the diagram's target dialect.
Table and column descriptions are included in the DDL as well.
The mechanism differs per dialect: sp_addextendedproperty on SQL Server, COMMENT ON for PostgreSQL and Oracle, COMMENT clauses on MySQL, and comment lines on SQLite.
On SQL Server and PostgreSQL, a table without a schema goes to the default schema of the user who runs the DDL.
Diff sync puts it elsewhere (see [Table names without a schema](#table-names-without-a-schema)).
For export operations in general, see [Import and export](import-export.md).

On MySQL, a table name without a database name is a table of the connected database.
MySQL itself looks for an unqualified referenced table in the database of the child table, so when only the child table has a database name (`other.orders` referring to `customers`), the DDL and the sync script add the name of the connected database to the referenced table when they run.
That foreign key is written as a prepared statement, which fails if no database is selected.

The DDL file for MySQL starts with `SET NAMES utf8mb4;`, which switches the connection to UTF-8.
Do not remove this statement.
On a connection that is not UTF-8, non-ASCII text in names, descriptions and `enum` members can turn into other characters without an error.

## Checks before output (DDL and sync)

Both DDL generation and the generation of diff sync scripts run the following checks before writing anything.

### What a data type may contain

A column's data type is written into the SQL exactly as the diagram holds it, because a type is neither an identifier nor a string literal and there is nowhere to quote it.
Both DDL generation and diff sync therefore accept only a plain type expression, and refuse the whole output when a column holds anything else, naming the `table.column` and the type text.
A type may contain:

- A name: any one word made of letters, digits, `_`, and `$`, or one of the built-in names of two or more words.
  Examples of one word: `int`, `citext`, `my_type`.
  The built-in names are `double precision`, `long raw`, `long varchar`, `long varbinary`, and the standard spellings built from `char`, `character`, `nchar`, `national`, `binary`, `bit`, `varying`, `varchar`, and `text`, such as `national character varying` and `bit varying`
- Parenthesised arguments after the name. An argument is a number, a word (letters, digits, `_`), or `*`, one or two of them, optionally followed by Oracle's unit keyword.
  Examples: `nvarchar(max)`, `decimal(10,2)`, `decimal(10,-2)`, `NUMBER(*,2)`, `VARCHAR2(50 CHAR)`, and PostGIS's `geometry(Point,4326)` / `geography(MultiPolygon)`
- One of the endings below after the name and its arguments:
  - `unsigned`, `signed`, `zerofill`, or `zerofill` together with one of the other two
  - `with time zone`, `without time zone`, `with local time zone`
  - The range of an `interval`, such as `year to month` or `day(2) to second(6)`
  - `byte`, `binary`, `ascii`, `unicode`, and `character set`, `char set` or `charset` followed by the name of the character set and an optional `binary`
  - `array`, on its own or after any of the endings above
- A trailing `[]` for a PostgreSQL array, repeatable for more dimensions and with an optional size: `integer[]`, `integer[][]`, `integer[3]`
- A MySQL value list: `enum('a','b')`, `set('x','y')`

These forms are the same for SQL Server, PostgreSQL, MySQL, and Oracle; a name that your database does not have is reported by the database.
Three dialects differ:

- **PostgreSQL** also takes a type in another schema, written as `schema.type`: `sales.status`, `gis.geometry(Point,4326)`, `sales.status[]`.
  Only parenthesised arguments and `[]` can follow it.
  Schema import returns this form only for a type whose schema is not on the connection's `search_path`.
  A type in `public`, for example, comes back as the type name alone, so `public.status` in the diagram stays in the diff even after a sync.
  Write only the type name there.
  A name that needs quotes, such as `"Sales".status`, is not accepted
- **SQLite** takes any words separated by single spaces, each optionally with arguments, because a declared type there is free text: `UNSIGNED BIG INT`, `my custom type`.
  QuickER writes a type of two or more words in double quotes; the database keeps the same text and the same type affinity
- **Oracle** cannot take a word that starts a column clause, such as `SORT`, as the type name

A type may be at most 200 characters long.
Only a MySQL value list has no length limit, because an `enum` with many values can exceed 200 characters and is a real declaration.

Everything the five dialect catalogues offer, and every built-in type that schema import reads from a live database, is inside this.
What falls outside it:

- A type of two or more words that is not in the list above, on a dialect other than SQLite: `int COMMENT note`, `point SRID 4326`, `REF person_t`.
  This also happens when you switch a SQLite diagram to another dialect.
  Replace the type with one that the new dialect has
- A type carrying `;`, a quote, a backtick, a backslash, a comment marker (`--`, `/*`, or MySQL's `#`), or a line break.
  None of them is needed by any dialect, and each would change the statement rather than the column: MySQL's `#` comments out the rest of the line and would silently swallow the `NOT NULL`, `COMMENT` or `AFTER` that follows a type in `MODIFY COLUMN`
- A type with leading or trailing whitespace.
  What is validated has to be exactly what is written out, and trimming first breaks that: `"\nGO\n"` reads as the single word `GO` once trimmed, but written out it can trip SQL Server's batch splitting.
  An empty or whitespace-only type means "not set" and passes
- A type that contains a column clause keyword outside parenthesised arguments: `NOT`, `NULL`, `DEFAULT`, `PRIMARY`, `KEY`, `REFERENCES`, `CHECK`, `GENERATED`, `IDENTITY`, `COLLATE`, `UNIQUE`, `ON`, `AS`, `AUTO_INCREMENT`, `AUTOINCREMENT`, `INVISIBLE`, `VISIBLE`, `CONSTRAINT`, `DEFERRABLE`.
  A type is interpolated into the middle of a column definition, so `int NOT NULL` or `varchar(50) COLLATE Latin1_General_BIN` produces perfectly valid DDL whose nullability, default or collation disagrees with what the diagram declares, and no syntax error tells you.
  The same goes for `int AS (price)` (the short form of a generated column) or `int AUTO_INCREMENT`: a column the diagram says is neither computed nor auto-numbered becomes one in the database, and the generated code's INSERT fails at run time.
  On a dialect that lets a column omit its type, the same happens with the first word: SQLite creates a foreign key for a column whose type is written as `REFERENCES p`.
  As the first word only, `KEY`, `GENERATED`, `IDENTITY`, `AUTO_INCREMENT` and `AUTOINCREMENT` are accepted, because they can name a user-defined type and no dialect reads them as a clause there.
  None of these words appears in any real type notation the catalogues or schema import produce

A few exclusions are worth naming because a database can produce them.
PostgreSQL's one-byte `"char"` type (quoted, which the SQL it would land in cannot carry), the placeholder `user-defined` that import falls back to when it cannot resolve a type name, and an Oracle user-defined type whose name contains a space.
The check rejects them at generation time with the column named.
Once you change the type of such a column in an imported diagram, the column shows up as a difference from the database.
To keep the type in the database, clear that change when you sync.

One more edge comes from SQLite, which accepts any words as a declared type and hands them back verbatim on import.
A SQLite database created with SQL Server-flavoured DDL can carry a declaration like `INT IDENTITY(1,1)`, whose second word is on the clause-keyword list above and is refused, again by name, at generation time.

This is separate from whether QuickER *understands* a type.
A type the dialect catalogue cannot parse is still carried as it is; it simply gets no neutral type token and does not convert on a dialect switch.

### Line breaks and control characters in names

A table, column or constraint name holding a line break or a control character is refused by DDL generation and by schema-sync script generation, which name the place (`TABLE 'x'`, `COLUMN 'x'.'y'`) and produce nothing.
Schema sync checks only the names its script writes, so a name that the selected changes do not write does not stop the script, while DDL generation checks every name in the diagram.
The set is the C0 controls, DEL, and the three Unicode line separators U+0085, U+2028 and U+2029.
C# code generation reports the same names as a pre-generation error.

Quote characters are deliberately fine: `"`, `'`, `]` and backticks occur in real databases and are escaped where they are written.
Descriptions are not refused either, because a line break in one is legitimate and is folded to a space where it lands in a `--` comment line.

### Blank names

Only SQLite can create a table or a column whose name is empty or only spaces.
On SQL Server, PostgreSQL, MySQL and Oracle, DDL generation and schema-sync script generation refuse such a name, name the place (`TABLE ''`, `COLUMN 'x'.''`), and produce nothing.
A schema-qualified table name needs a name on both sides of the first `.`.
Names such as `app.` and `.orders` are refused on SQLite too.

A constraint name can be blank (it is written with the default name).
As with line breaks and control characters, schema sync checks only the names its script writes.

The diagram trims the spaces around a name, so a column in the database whose name is only spaces is imported with an empty name.
A sync that drops the column is refused, so deselect that change to run the rest.
The unique constraints and foreign keys on the column can be dropped.

### Tables without columns

A table with no columns would be written as `CREATE TABLE t ( );`.
SQL Server, MySQL, Oracle and SQLite refuse that statement, and PostgreSQL creates a table without columns that cannot be imported back into a diagram.
QuickER therefore treats such a table the same way on all five dialects.

- DDL generation refuses the whole diagram, names the table (`TABLE 'x'`), and produces nothing
- Diff sync leaves adding the table out of the script and names it in the confirmation, as described in [Changes that depend on each other](#changes-that-depend-on-each-other)

A diagram can hold such a table for a while: the MCP tool `add_entity` creates a table without columns, and a table can lose its last column in the editor or come from an import that restored none of its columns.
Add at least one column to it before generating DDL or syncing it.

### Columns without a data type

A diagram can hold a column without a data type (for example, one imported from DBML or an Excel definition document without the type, or one you are still editing).
SQLite can create such a column, but SQL Server, PostgreSQL, MySQL and Oracle refuse it as a syntax error.
These four dialects therefore treat it as follows.

- DDL generation refuses the whole diagram, names every column without a data type (`'table.column'`), and produces nothing
- Diff sync leaves adding or changing the column, and adding a table that has it, out of the script and names them in the confirmation, as described in [Changes that depend on each other](#changes-that-depend-on-each-other)

Set the data type in the diagram before generating DDL or syncing.
On SQLite, the column is written without a data type as it is.

### Tables and columns with the same name

Two tables with the same name, or two columns with the same name in one table, would be created twice by the DDL, and the database would refuse the second one partway through.
A diff could not tell which of the two tables matches the database table and would offer to add both.
QuickER therefore refuses such a diagram the same way on all five dialects.

- DDL generation refuses the whole diagram, names the tables or columns (`TABLE 'x' and TABLE 'X'`, `COLUMN 'x'.'y' and COLUMN 'x'.'Y'`), and produces nothing
- Diff sync refuses to compute the diff and shows the same message in the status line of the sync dialog

Names that differ only in letter case or in leading and trailing spaces count as the same name, as everywhere else in a diagram.
The editor, the tools and the importers refuse such names, so only a hand-edited diagram file can hold them (C# reverse import accepts two tables with the same name and warns).
Rename one of them in the diagram before generating DDL or syncing.

`dbo.Orders` and `Orders` on SQL Server, and `public.Orders` and `Orders` on PostgreSQL, are the same table for diff sync.
When the diagram has both, diff sync names the two and does not compute the diff.
DDL generation does not refuse them, because the connection that runs the DDL decides where the table without a schema goes.
Keep only one of them in the diagram.

DDL generation and diff sync also check the constraints of the diagram for names that clash with each other.
They compare the names of primary keys, unique constraints and foreign keys (logical constraints are not compared, because they are not created in the database).
The table in [Detected differences](#detected-differences) shows the scope in which a name must be unique.
Names that differ only in letter case count as the same name on SQL Server and MySQL, and as different names on PostgreSQL and Oracle.
The diagram does not store primary key names, and each primary key is named `PK_{table}` with spaces and `.` turned into `_`, so `Order Items` and `Order_Items` both get `PK_Order_Items`.
Primary key names are not compared on MySQL, where they are always `PRIMARY`, and no names are compared on SQLite, which does not store constraint names.
On MySQL, a foreign key and a unique constraint of the same table clash only when the foreign key creates an index with its own name.
When a primary key or unique constraint starts with the foreign key columns, MySQL uses that index and the names do not clash.
Another foreign key on the same columns does not prevent the clash, because MySQL recreates the index with the name of the later foreign key.

DDL generation names the clashing constraints and their tables (`PRIMARY KEY 'PK_Order_Items' of TABLE 'Order Items' and PRIMARY KEY 'PK_Order_Items' of TABLE 'Order_Items'`) and produces nothing.
Rename the unique constraint or foreign key, or rename the table for a primary key.
Only tables whose names have the same schema part are compared.
A schema-qualified name and an unqualified one (`dbo.Orders` and `dbo_Orders` on SQL Server) are not refused, and the database refuses the second table when you run the DDL.

When constraints that the same sync creates have clashing names, diff sync does not leave changes out of the script.
It lists the change that creates the later one under "The sync will stop if you run it as it is", and names the table of the constraint that uses the name first (see [Changes the database does not accept](#changes-the-database-does-not-accept)).
For a primary key that is already in the database, it compares the current name, which the primary key keeps, instead of `PK_{table}`.
Deselecting either change lets the sync through, but to create both, fix the name clash in the diagram.
Unlike DDL generation, the sync also pairs a schema-qualified name with an unqualified one in the default schema (`dbo.Orders` and `dbo_Orders` on SQL Server, `public.Orders` and `public_Orders` on PostgreSQL).
On Oracle, the diagram does not hold the name of the connected schema, so an unqualified name is also paired with a qualified one in any schema (`sa.Orders` and `sa_Orders`).
On MySQL, whether a foreign key and a unique constraint of the same table can have the same name depends on the indexes in the database, so the confirmation before running only names them.

Diff sync also compares the names of the constraints it creates with those of the constraints in the database that the diagram does not show.
These are primary keys (the diagram does not store their names), disabled constraints, and foreign keys that refer to tables that are not imported.
When a constraint with the same name stays within the scope shown in [Detected differences](#detected-differences), adding the table, unique constraint or foreign key is unselected at first, and the diff list shows the constraint and the database table that has it.
If you select it anyway, or select a primary key change that gets such a name, the dialog tells you that the sync will stop.
A primary key keeps its name even when a column change drops and re-adds it, so the same goes for a change that gives that name to another constraint.
Rename the table or constraint in the diagram, or rename the constraint in the database, then compare again.
A table that uses the name of a primary key this sync can remove cannot be added in the same sync either, because tables are added before primary keys are dropped.
Sync the change that removes the primary key first, then compare again and add the table.
On Oracle, if an index with that name remains after the primary key is dropped, the database refuses the table in the next sync too.
The names of indexes, CHECK constraints and default constraints, and those of constraints on tables that are not imported, are not compared, so the database refuses such a statement while the script runs.

### Identifier length limits

Each dialect caps how long a table, column or constraint name may be, and the unit it counts in differs.

<!-- dialect-table: identifier-length-limits -->

| Dialect | Limit | Counted in | Characters it cannot store | A longer name is |
| --- | --- | --- | --- | --- |
| SQL Server | 128 | UTF-16 code units | — | Rejected |
| PostgreSQL | 63 | UTF-8 bytes | — | Silently cut |
| MySQL | 64 (a table name is also limited to 251 bytes as a file name, see below) | characters | Outside the Basic Multilingual Plane (replaced with `?`) | Rejected |
| Oracle | 128 (12.2 or later) | UTF-8 bytes | — | Rejected |
| SQLite | none | | — | |

- **Names QuickER assigns** (`PK_{table}`, `FK_{child}_{parent}`, `UQ_{table}_{columns}` and the numbered names that keep them unique) are kept within the limit by the target dialect.
  A name already within the limit is unchanged.
  A longer one is cut and ends with `_` and 8 hex digits taken from the full name, so two names that differ only after the cut stay different.
  The result is the same every time.
  A PostgreSQL foreign key whose name is the full default name cut at 63 bytes is not treated as the same foreign key as one in the diagram.
  The differences show the foreign key added under the shortened name and the one with the cut name dropped; select both and sync once
- **Names given to tables, columns and constraints in the diagram** are never shortened.
  DDL generation and schema-sync script generation refuse a name beyond the limit, naming the place and the limit (`TABLE 'x' is longer than the limit of 63 UTF-8 bytes`), and produce nothing.
  Schema sync refuses only a name its script writes, so leaving the addition of a column with too long a name unselected lets the other changes to that table through.
  Without this check the DDL either fails when it is applied or, where the table above shows the name is silently cut, the table you import back has a different name.
  Two names that differ only beyond the cut would even collapse into one
- **The editor and the AI tools refuse such a name as you enter it.**
  Whatever the target dialect is, they take only names that every dialect accepts (at most 63 UTF-8 bytes; see [Names the diagram refuses](er-editor.md#names-the-diagram-refuses)).
  The check at generation and sync is for names imported from a database or a file, and names in a diagram you saved earlier
- **MySQL cannot store a character outside the Basic Multilingual Plane** (emoji and some rare kanji).
  QuickER treats it the same as a name that is too long, and refuses it both as you enter it and when it generates DDL or a sync script
- **A MySQL table name is limited a second time, as a file name.**
  InnoDB stores each table in its own file named after the table, with every character other than ASCII letters, digits and `_` written as an escape (3 bytes for letters such as `Ä`, 5 bytes for most others, including all kanji).
  The file name may be at most 251 bytes, so a table name made of kanji can be at most 50 characters although 64 are allowed for a column.
  This applies when `innodb_file_per_table` is on (the default); QuickER always applies it
- **Oracle before 12.2** (a database whose `COMPATIBLE` is below 12.2) limits names to 30 bytes.
  QuickER does not know the connected database's setting and checks against 128 bytes, so shorten names yourself for such a database

## Related pages

- [Tutorial (from design to running code)](getting-started.md)
- [Import and export](import-export.md)
- [CLI reference](cli.md): `quicker scaffold` (generating code directly from a DB)
