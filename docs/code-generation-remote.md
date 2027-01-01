# Remote access

*English | [日本語](code-generation-remote.ja.md)*

This page is part of [Using the generated code](code-generation.md) and covers the following sections.

- [Remote-capable interfaces (`--generate-remote-contracts`)](#remote-capable-interfaces---generate-remote-contracts)
- [Remote services (`--generate-remote-services`)](#remote-services---generate-remote-services)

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
The requests that concern one row (`InsertAsync`, `UpdateAsync`, `CheckUniquenessAsync` and `CheckReferencesAsync`) carry the row's columns only; `SaveAsync` sends the children with it.

**An enum travels by its declared name only.**
`RowState` and `ConcurrencyMode` are the enums on the wire, written as `"Added"` or `"Optimistic"`.
Only the exact declared name is read: a number, a name in another case, a name with surrounding spaces and a comma-separated combination are answered with HTTP 400.

**A PostgreSQL `cidr` or `inet` value travels as text.**
It is written as `"10.0.0.0/8"` or `"10.0.0.1"`, and a shortened address (`"10.1"`) or a `cidr` with a bit set outside the network (`"10.0.0.1/8"`) is answered with HTTP 400.
`ToJson` and `Clone` write the number.
The computed members of an entity (`IsAdded`, `IsUpdated`, `IsRemoved`, `HasChanges` and `DisplayName`) are not on the wire.
Parent-reference navigations carry `[JsonIgnore]`, so the graphs the repositories read have no cycle.
A row of a self-referencing table can still sit below itself (see [Graph save](code-generation-saving.md#graph-save-save-parent-and-children-in-one-call)); `SaveAsync` leaves that place out of the request.
Should another cycle arise, with `IncludeJsonIgnoreOnParentNavigation` turned off or a navigation of your own that closes a loop, `RemoteJson.Options` sets `ReferenceHandler.IgnoreCycles`, which writes `null` where the cycle closes rather than throwing.
The transfer then succeeds with that navigation silently missing on the receiving side.

**A `DateTime` travels without its kind.**
`RemoteJson.Options` writes a `DateTime` in the round-trip form with no offset and no `Z`, and reads it back with the same ticks as `DateTimeKind.Unspecified` (a `DateTime?` and a `DateTime` inside a value object too).
This is the form in which the database backends read a `DateTime` back, so a client and a server in different time zones send and store the same time, and a `Local` value at either end of the calendar travels too.
A `DateTimeOffset` keeps its offset.

Named queries can all be called through the remote surface regardless of implementation method (simple DSL, raw SQL, or manual implementation), and the real implementation lives in the server-side repository.
A named query's arguments travel as an object whose property names are the parameter names starting with a capital letter, such as `{"CustomerId":1,"Take":20,"Skip":0}`.
The server reads the names in any case.
The response of a named query that loads navigations also carries the parent references it loaded, written with `RemoteJson.WithParentReferences`; a parent reference that is null is not written (see [Navigations loaded with a named query](code-generation-queries.md#navigations-loaded-with-a-named-query)).

After a successful graph save (Save), the local RowState is also committed, the same behavior as the direct case.

**Optimistic concurrency travels over the wire.**
The `ConcurrencyMode` argument is part of the Update / Save request, and the Insert / Update / Save responses carry the row versions the save assigned among the column values described below, which the client writes back onto the local graph.
A remote client therefore ends up holding the same versions a direct connection would, and can keep saving the same entities without re-reading them.

**What the server set travels back too.**
The Insert / Update / Save responses also carry the column values the server's entities hold after the save, which the client writes onto its own entities.
That covers a value a server-side save hook set, such as an audit column or a key it assigned, and a value the server's repository wrote back after the save, such as one the database generated that an EF Core repository reads back.
A Save response holds one list (`Rows`) that tells, for each row sent, what the save did with it, the `RowState` it has after the save, and its column values.
The list is matched to the rows by their position in the graph as it was sent, walking every row in cascade order, rather than by key, so a key a hook assigned still reaches the right row.
The server lists the rows before the save, so what the save does to the collections (taking deleted children out, or EF Core moving a child into its parent's collection) does not shift the positions.
A row a hook skipped and a row sent marked for deletion get the values back as well, so what a server-side hook's Before wrote to them reaches the client as it reaches the entity on a direct connection.
So do a row that stays because a server-side hook took its deletion mark off, and the rows below it that the save wrote, their row versions included.
A row the save did not reach, and a row without changes that goes along with its deleted parent, get no values back, so deleting a large graph does not swell the response.
The response also carries the operations the server's hooks skipped, on the rows they belong to and with the reasons the hooks gave, so the client's `SaveResult.Skipped` names its own entities.
A skipped operation of a row that a server-side hook added has no position in the graph as it was sent, so the response only counts it (`SaveResult.UnsentSkippedCount`).
A save the server refuses returns an error instead of a response, so what a server-side hook wrote before the refusal does not reach the client, whereas on a direct connection it stays on the entity.
Because the `RowState` travels too, a row that a server-side hook changed or marked for deletion, and that the save did not write, waits on the client for the next save, as it does on a direct connection.
`SaveResult.Deleted` lists the rows the save deleted, and they leave the collections of the parents the save kept by the same rules as on a direct connection.
Only a row you moved to another state while the response was on its way stays in the collection, even though it was deleted.
The response does not carry what a server-side hook did to a collection either: a row it added or took out does not show in the client's graph.
An instance that the graph holds in two places reaches the server as two rows, and the client's instance takes the change a hook made to either of them.
When the row has no changes of its own, the save writes only the first of the two: the client's instance takes the state a hook gave the second, and the next save writes it.
A save request does not carry parent references, so a server-side hook that follows the reference from a child row to its parent finds null.
A change you make to an entity while the response is on its way stays.
A column whose value you changed is not written back and its row stays `Updated` for the next save, and a row you added or marked for deletion meanwhile waits for the next save too.
If you change the primary key of a row that was sent, or turn a row sent as a deletion back into an update, the database has no such row and the next save throws a `SaveConflictException` with the reason `NotFound`.
An excluded unbounded binary column is never carried, so the client's update guard keeps applying.
The client refuses a response without the list of rows, or with a number of entries that does not match the rows it sent, with an `InvalidOperationException`: such a response comes from a server generated by another version of QuickER.
The save has committed on the server by then, so generate the server and the client from the same version of QuickER.
Because a Save response carries every column of every saved row, a large SaveMany gets a response roughly as large as its request.

### How errors are classified

Each kind of response is handled as follows; the paragraphs after the table give the details.

| Response | When | On the client |
|---|---|---|
| 400 | The request cannot be interpreted (malformed JSON, a missing required field, an undefined `ConcurrencyMode`, paging arguments, a binary endpoint's `?id=`, a value in an excluded binary column of an update, and so on) | `RemoteRepositoryException` with `StatusCode` 400, carrying the request-reading failure verbatim; the server neither logs it nor raises `OnServerError` |
| 404 | A binary endpoint finds no row or a NULL (with a `RemoteError` body of type `"NotFound"`) | `false` |
| A bare 404 | A base address or prefix that does not match the server's, a route that no longer exists, or a proxy answering on its own | `RemoteRepositoryException` |
| 409 | The server threw `SaveConflictException` | `SaveConflictException`, with `Reason` / `EntityType` / `Key` |
| 422 | A save hook declined an operation of a save with `RequireAllOperations` | `SaveOperationRejectedException`, whose `Rejected` names the client's own entity through the row's position in the graph as sent (with `HookTypeName` `null`), or is `null` when a server-side hook added the row; the server neither logs it nor raises `OnServerError` |
| 422 | The save refused the graph (with a `RemoteError` body of `Type` `"SaveRefused"`) | `SaveRefusedException`, whose `Rows` names the rows the message shows by the client's own entities; when the message would show a row a server-side hook added, or the refusal names no row, a fixed text arrives, `Rows` is empty, and the server logs the reason as a warning; `OnServerError` is not raised |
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
That covers a malformed or empty JSON body, a body sent without a `Content-Type` header, a type mismatch, a value that fails value-object validation, a body that omits a required field (`{}` sent to `Insert` / `Update` / `Save` / `SaveMany`, or a reference-type key omitted from `GetById` / `Delete`), an enum (`ConcurrencyMode`, an entity's `RowState`) not written by its declared name, a named query's paging arguments outside what the query pipeline accepts (`take` of zero or less, a negative `skip`), a missing or unrestorable `?id=` key on the binary endpoints, and an update (`Update` / `Save` / `SaveMany`) that carries a value in an [excluded binary column](code-generation-columns.md#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns).
The last one is refused before the repository and the save hooks run, and the message names the column; write the value through the [binary transfer endpoint](#binary-transfer-endpoints-stream-accessors-for-unbounded-binary-columns) of the column.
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
The same goes for a value in an excluded binary column: the generated client raises the `InvalidOperationException` of a direct implementation before it sends anything.
The paging rejection applies to every named query with paging, whatever its implementation method: a raw-SQL or manually implemented query could reasonably read `take: 0` as a "no rows" request, but the remote surface answers 400 for it uniformly, exactly as the direct path raises `ArgumentOutOfRangeException` for it uniformly.

**What a 400 covers is the shape of the request, not the content of the entity.**
An entity body that deserializes cleanly is not validated on the way in, except for the excluded binary columns above.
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
[Switching the backend in a desktop app](code-generation-backends.md#switching-the-backend-in-a-desktop-app) builds a whole app on these keys, with a setting that picks how the server is reached.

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
Every request it sends follows the HttpClient's `DefaultRequestVersion` and `DefaultVersionPolicy`: the JSON requests, the blob reads, writes and deletes, and the requests and blob copies of [bidirectional sync](code-generation-sync.md#reaching-the-server-over-http).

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
Its fixed engine is shared code, so under `--use-runtime-packages` it comes from `QuickER.Runtime.AspNetCore`, and only the project hosting the server file references that package (see [Runtime package reference mode](code-generation.md#runtime-package-reference-mode---use-runtime-packages)).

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
Middleware that replaces `RequestAborted` with a linked token of its own, rather than `RequestTimeouts`, cannot be told apart from a client that went away.
If its token is signalled before the response has started, the endpoint returns without writing anything, so the middleware must set the status code itself (504, for example); left alone, the response is a 200 without a body, which the client reports as a failure.
Once the response has started, the endpoint drops the connection, so a download cut short is never taken for a complete one.

### Binary transfer endpoints (Stream accessors for unbounded binary columns)

When combined with unbounded-binary exclusion (`--exclude-unbounded-binary-columns`), the excluded column's Stream accessors (`Read/Write{Column}Async`) are streamed over HTTP.
Because a JSON envelope (`POST` + Base64) cannot avoid the memory inflation of a huge blob, these intentionally use a second, REST-style form: verb separation, raw body, `application/octet-stream`.
The following three endpoints are generated per excluded column, where `{column}` is the C# property name.
A [computed column](code-generation-columns.md#computed--generated-columns) gets only the `GET`; a `PUT` or `DELETE` for it is answered with 405.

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
- The column values in the `Insert`, `Update` and `Save` responses are described per entity (`{entity}Values`), and the `Rows` list of a graph save lists the rows (`{entity}SavedRow`) of every entity the save can reach.
- The rows of a named query that loads parent references are described by a component of the operation (`{tag}_{query}Row`): the entity's schema plus each loaded parent reference, as the parent's schema or `null`.
  A parent reference is not required, since a null one is not written.
- The body of `GetById`, and of a named query that returns a single row or a nullable value, may be `null`.
- An excluded unbounded binary column may be `null`, as it never travels as a value.
- A `DateTime` has no `date-time` format, since it travels without an offset.
  A `DateTimeOffset` keeps the format.
- A row of a `SaveMany` request may be `null`: the server skips it and answers it with `null` at the same position.

**Serve the description only while developing.**
The generated endpoints are meant for a trusted network (see [Authorization and the network boundary](#authorization-and-the-network-boundary)), and the description lists every table and column they reach.

**A client generated from the description still needs to know four things the schemas cannot say.**

- Large numbers: a `long` beyond 2^53 and a `decimal` travel as JSON numbers, and a JavaScript client that reads them as `number` loses digits.
- `DateTime`: it travels without an offset or `Z`, and the server stores it as written.
- `DateTimeOffset`: always send the offset. Without one, the server takes the time zone of the PC it runs on.
- Graph saves: the meaning of `RowState` and matching `Rows` to the sent rows by position are described in [What travels over the wire](#what-travels-over-the-wire), and the 409 a conflict answers with, which a client reloads and retries after, in [How errors are classified](#how-errors-are-classified).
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
