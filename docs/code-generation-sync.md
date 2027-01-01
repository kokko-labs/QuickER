# Bidirectional sync

*English | [日本語](code-generation-sync.ja.md)*

This page is part of [Using the generated code](code-generation.md) and covers the following sections.

- [Bidirectional sync support (`--generate-sync-support`)](#bidirectional-sync-support---generate-sync-support)

## Bidirectional sync support (--generate-sync-support)

The [multi-target build](code-generation-backends.md#multi-target-repositories-sqlserver--sqlite) gives a local copy a place to mirror the server's version.
`--generate-sync-support` generates the machinery that actually keeps the two in step, with the server as the source of truth (`GenerateSyncSupport` in quicker.json, or the "Generate bidirectional sync support" checkbox in the GUI, shown once both target databases are selected).

It has three prerequisites, and generation fails with an error when one is missing.

- Exactly the two dialects `sqlserver` (the server) and `sqlite` (the local database)
- The QuickER Repository implementations
- At least one table that can sync at all, meaning one a repository contract is generated for, with a single primary-key column

**Every such table takes part, and what the `rowversion` column decides is not membership but the mode.**
A table with the column syncs incrementally under version guards, which is the default story this section tells.
A table without one takes part only in [last-write-wins runs](#versionless-tables-and-last-write-wins-syncmodelastwritewins).
The tables picked up are listed in an Info diagnostic at generation time, in foreign-key order, with the versionless ones named as such.
What the column means on each of the two sides is described under [Row version columns in a multi-target build](code-generation-backends.md#row-version-columns-in-a-multi-target-build); this section is about the machinery built on top of it.

**A table whose name is schema-qualified (contains a `.`) is left out and named in a Warning.**
On SQLite such a table belongs to another database, where the triggers that record its changes cannot be put.
A table the diagram marks "Exclude from sync" is left out too and named in an Info diagnostic (see [Excluding tables from sync](#excluding-tables-from-sync)).
When no table is left to sync, generation fails with the error above.
A PostgreSQL array, `inet` or `cidr` primary key makes generation fail with an error that names the table, because neither SQL Server nor SQLite has such a type.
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

Combining `--generate-sync-support` with [`--generate-remote-services`](code-generation-remote.md#remote-services---generate-remote-services) adds a client that reaches the server over HTTP instead of a database connection.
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
A client that also works against the server through the remote repositories registers those under `"server"`, as [Switching the backend in a desktop app](code-generation-backends.md#switching-the-backend-in-a-desktop-app) shows.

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

The sync requests and the blob copies follow the same HttpClient settings as every other request of the generated client, so HTTP/2 set up as described under [Using HTTP/2](code-generation-remote.md#using-http2) applies to them too.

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
Renaming an [unbounded binary column](#unbounded-binary-columns) drops the record of the contents the device has not received yet along with the old name and leaves the column empty, so run a refresh with `IncludeUnboundedBinary` set once.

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

**A sync does not start inside a `TransactionScope`.**
The local SQLite database takes no part in the scope, so after a rollback it would hold changes as sent that the server does not have.
Every entry point therefore fails at its start with an `InvalidOperationException`.
Call it outside the scope, or inside one created with `TransactionScopeOption.Suppress`.

A read-only connection from the wrapped connection factory opens as long as the change tracking is in place.
The one exception is a database in which a committed write left the flag the triggers check set, since clearing it takes a write.

An entity read before a download and saved after it is covered in [Saving an entity read before a download](#saving-an-entity-read-before-a-download).

### Unbounded binary columns

Combining `--generate-sync-support` with [`--exclude-unbounded-binary-columns`](code-generation-columns.md#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns) is allowed, and the excluded columns of a synchronized table are named in an Info diagnostic at generation time.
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
This is worth knowing when the blobs are sensitive: it is the one place where they land on disk unencrypted without the caller choosing where, unlike the file convenience methods of the [streaming accessors](code-generation-columns.md#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns).
Over HTTP it reuses the existing `GET`/`PUT`/`DELETE {prefix}/{entity}/{column}?id=` endpoints, the ones the [streaming accessors](code-generation-columns.md#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns) already use, so nothing new is mapped.

**A computed unbounded binary column is not carried in either direction.**
The column stays empty on the device, so read the value from the server when you need it.
A value that code generated by 0.10.0 or earlier brought down to the device is no longer updated, and it stays through later syncs and refreshes.
To clear it, set the column to NULL on the device right after a sync (the next sync then sends that row).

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
| `UniqueValueTakenOnServer` | Writing the row failed and the server's uniqueness check, asked with the local row, finds another row holding one of its unique values: another device took the value meanwhile, or the row deleted here to free it is still there because the delete did not go through. When the server is SQL Server, a NULL counts as a value, so a second row holding NULL in the same unique members is reported this way too (see [Uniqueness pre-check](code-generation-saving.md#uniqueness-pre-check-checkuniquenessasync)). `LocalWins` reports it too, rather than taking the value from the other row. It is reported only once no write of the run goes through any more, since an update of another row may free the value | Change the value, or run with `ServerWins` (in either mode) |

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
- **The local side has no version guard**, as under [Row version columns in a multi-target build](code-generation-backends.md#row-version-columns-in-a-multi-target-build).
  Two local writers overwrite each other, and the engine's conflict detection is about the server's version, not theirs.
- **Runs on one local database are serialized only within one process.**
  Two processes syncing the same local database file at the same time are not kept apart; run the sync from one process (see [Writing while a run is in flight](#writing-while-a-run-is-in-flight)).
- **Keys are matched as text, ordinally.**
  The engine matches a server row with the local row and its row state by the key's text form (a `byte[]` key as uppercase hex, a `Guid` by `ToString()`, a `DateTime` key in round-trip form without its kind, since neither database keeps the kind, and a `decimal` key in fixed-point form without trailing zeros or an exponent, since SQL Server returns a value at the scale the column declares), and every comparison it makes, the server's key set in delete propagation included, is ordinal and case-sensitive.
  The server, by contrast, looks its rows up with ordinary SQL equality on the key column, under that column's collation.
  On a case-insensitive column, then, `ABC` and `abc` are one row to the server and two different keys to the engine.
  Keep the case of a text key stable, the same way [GUID keys](code-generation-extending.md#guid-keys-for-string-primary-keys-useguidkeyforstringprimarykey) have to be.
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
