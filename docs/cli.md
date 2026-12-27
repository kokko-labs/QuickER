# CLI reference (quicker)

*English | [日本語](cli.ja.md)*

The QuickER CLI provides subcommands for generating code (`generate` / `scaffold`), writing the DDL of a diagram (`ddl`), reverse-engineering a diagram from generated C# (`reverse`), and running an MCP server for AI agents (`mcp`, see [MCP server](mcp.md)).

| Command | Input | Output |
|---|---|---|
| `quicker generate` | ER diagram JSON (the GUI save format) | C# code |
| `quicker scaffold` | Database connection string (imports the schema directly) | C# code |
| `quicker ddl` | ER diagram JSON (the GUI save format) | DDL SQL script (`.sql`) |
| `quicker reverse` | Generated C# source (a `.g.cs` produced with `IncludeDataAnnotations` enabled) | Schema-only ER diagram JSON |

The CLI display language follows the OS language setting (Japanese / English).
See [Exit codes](#exit-codes) for the exit codes.

Install it with `dotnet tool install --global QuickER.Cli`.
To run from source instead:

```powershell
dotnet run --project src/QuickER.Cli -- generate --schema diagram.json --out ./Generated
```

## quicker generate

Generates C# code (Entity / EditModel / Mapper / Repository, and so on) from an ER diagram JSON.

```powershell
quicker generate --schema diagram.json --out ./Generated --provider sqlserver --config quicker.json
```

| Option | Required | Description |
|---|:-:|---|
| `--schema <file>` | ✅ | The input ER diagram JSON file (the application's save format) |
| `--out <dir>` | ✅ | The output folder for the generated code |
| `--provider <name>` | | Target database type. `sqlserver` / `postgresql` / `mysql` / `oracle` / `sqlite`. Defaults to the diagram's target DBMS (`TargetDbms`), or `sqlserver` when the diagram has none. A value that differs from the diagram's target DBMS prints a warning on stderr: column types are not converted and are read as written under that dialect's rules (to change the dialect, switch the target DBMS in the GUI, which converts the types first). When that dialect cannot have columns the database numbers (`mysql` / `sqlite`), the warning also names the marked columns (a dialect that can have them gets a note on those columns in the generated DDL instead, so no warning is given; see [columns the database numbers](code-generation-columns.md#columns-the-database-numbers)) |
| `--config <file>` | | Generation option settings file (quicker.json). See below |
| `--force` | | Overwrite generated files even if they have been edited by hand since they were generated |

In addition to these, **every key in the settings file (quicker.json) can be specified as a same-named kebab-case flag**, and such flags take precedence over the settings file (priority: **CLI flag > settings file > default**).
A flag name is the mechanical kebab-case conversion of the key; for example `rootNamespace` → `--root-namespace`, `generateRepositories` → `--generate-repositories`, `splitFilesByCategory` → `--split-files-by-category`, `outputPath` → `--output-path`.
Bool keys are **three-valued**: `--flag` (no value) = `true`, `--flag false` = `false`, and omitting it = the value from the settings file.
For the meaning of each key, see the "Settings file" table below (`--repository-dialects` is a comma-separated list of dialects; omit the option to derive a single dialect from the `--provider` dialect, and note that giving it a value that names no dialect is an error).

The mechanical conversion has the following exceptions.
The three API-reference keys and the code subfolder key use shorter flags, and the canonical key `OutputFileName` has no flag of its own.

| Key | Flag |
|---|---|
| `ApiDocsLanguage` | `--api-docs-lang` |
| `ApiDocsSubdirectory` | `--api-docs-subdir` |
| `ApiDocsFileName` | `--api-docs-file` |
| `CodeSubdirectory` | `--code-subdir` |
| `OutputFileName` | No flag of its own; use `--output-path`, of which only the file-name part is used |

If a `.g.cs` about to be replaced has been edited by hand since it was generated, `generate` writes nothing, lists the edited files on stderr and exits with code `2` (other failures exit with `1`).
Move the edits into a separate file, such as a `partial` class, or run again with `--force` to discard them.
See [The generated file header](code-generation.md#the-generated-file-header) for what counts as an edit.

## quicker scaffold

Connects directly to a database, imports the schema, and generates code.
The options are shared with `generate`; instead of `--schema`, you specify `--connection`.

```powershell
quicker scaffold --connection "Server=.;Database=Shop;Integrated Security=true;TrustServerCertificate=true" --out ./Generated --provider sqlserver
```

| Option | Required | Description |
|---|:-:|---|
| `--connection <string>` | ✅ | The connection string (the format follows the DBMS of `--provider`) |
| `--command-timeout <seconds>` | | The timeout for each statement the schema import runs (default `60`; `0` means no limit) |

The other options (`--out` / `--config` / `--provider` / `--force`, and the kebab-case flags named after the settings keys) are the same as for `generate`.
No diagram is given to read the dialect from, so `--provider` defaults to `sqlserver`.

## quicker ddl

Writes the DDL (CREATE TABLE and foreign keys) of an ER diagram JSON to a SQL script file.

```powershell
quicker ddl --schema diagram.json --out schema.sql --provider sqlite
```

| Option | Required | Description |
|---|:-:|---|
| `--schema <file>` | ✅ | The input ER diagram JSON file (the application's save format) |
| `--out <file>` | ✅ | The output SQL script file. It must have the `.sql` extension (in any case). Missing parent directories are created |
| `--provider <name>` | | Target database type, with the same default as for `generate` (the diagram's target DBMS, or `sqlserver` when the diagram has none). A value that differs from the diagram's target DBMS converts the column types first (see below) |
| `--force` | | Overwrite the output file even if it is not a DDL generated by QuickER |

The script is the same one the GUI's DDL export and the MCP tool `generate_ddl` write: for the same diagram, dialect and OS, all three write the same bytes (UTF-8 with a BOM).
When `--provider` differs from the diagram's target DBMS, `ddl` converts the column types in a copy of the diagram the same way as switching the target DBMS in the GUI, and writes the DDL of the copy; the diagram file is not changed.
The script is then the same bytes the GUI writes after switching the target DBMS to that dialect.
A warning on stderr says that the types were converted, and names the columns that could not be converted (written as they are), the columns converted to a 38-digit decimal, the row version columns written as nullable plain columns, the columns whose numbering marks were removed, and the columns written as `serial`, which lose their automatic numbering (see [Dialect switching](database.md#dialect-switching)).
A diagram without a target DBMS is read as `sqlserver`, so its types are converted from SQL Server.
When the diagram's target DBMS is not one QuickER supports, the types cannot be converted: `ddl` writes nothing and exits with code `1`.
The script does not record when it was generated, so regenerating an unchanged diagram leaves the file unchanged and a diff shows only real schema changes.
Line endings are those of the OS that generates the script.

If `--out` names a file that already exists, `ddl` overwrites it only when the file's first line is `-- DDL auto-generated by QuickER` (the line every generated DDL starts with; a BOM and trailing spaces are ignored).
Any other file, including an empty one, is taken as a SQL file someone wrote by hand: `ddl` writes nothing and exits with code `2` unless `--force` is given.
The check reads only that first line, so a generated DDL edited by hand after generation is still overwritten; keep hand-written SQL in a file of its own.

When the diagram cannot be written as DDL (for example a table without columns, or two tables with the same name), `ddl` names the problem on stderr, leaves the output file as it was and exits with code `1`.

## quicker reverse

Recovers an ER diagram from C# code that QuickER generated, and writes it out as a schema-only diagram JSON. The input must be the `.g.cs` that holds the generated entities (`Entities.g.cs` with split or layered output, the single output file otherwise), generated with `IncludeDataAnnotations` enabled: the entity classes are the ones that carry `[Table]`, and the DB-definition meta attributes (`[DbTableMeta]` / `[DbColumnMeta]`) are what carry the schema information. Hand-written POCOs are out of scope.

```powershell
quicker reverse --source ./Generated/QuickEREntities.g.cs --out diagram.json --provider sqlserver
```

| Option | Required | Description |
|---|:-:|---|
| `--source <file>` | ✅ | The input C# source file (the `.g.cs` holding the entities, generated with `IncludeDataAnnotations` enabled) |
| `--out <file>` | ✅ | The output ER diagram JSON file (schema only; no `layout` key). Missing parent directories are created |
| `--provider <name>` | | The dialect used to expand column types, and the `TargetDbms` recorded in the diagram. `sqlserver` (default) / `postgresql` / `mysql` / `oracle` / `sqlite` |
| `--force` | | Overwrite the output file if it already exists, including a diagram saved in a newer format than this version supports |

The result is written as a new diagram; it is never merged into an existing one.
If `--out` names a file that already exists, `reverse` writes nothing and exits with code `2` unless `--force` is given.
The result is a new schema-only diagram, so overwriting an existing diagram drops its layout, named queries and IDs, and a diagram saved in a newer format also loses the data this version cannot represent.
Non-fatal findings are reported as warnings on standard error, and the command fails when the source contains no eligible class.

## quicker mcp

Starts a stdio MCP (Model Context Protocol) server that exposes ER diagram editing and code generation tools to AI agents (Claude Code, Codex, and so on).
It takes no options and is stateless.
Each tool takes the target diagram file as its `file` argument, except `get_generation_config_schema`, the one information-only tool, which takes no `file`.

```powershell
quicker mcp
```

The agent launches this as a child process and communicates over stdin/stdout (JSON-RPC). For the full tool list, client setup, and notes, see [MCP server](mcp.md).

## Exit codes

| Code | Meaning | Commands |
|---|---|---|
| `1` | A failure other than `2` and `130` below | All |
| `2` | Wrote nothing because someone edited a `.g.cs` it would replace after generation (`--force` overwrites it) | `generate` / `scaffold` |
| `2` | Wrote nothing because `--out` names a file that already exists (`--force` overwrites it) | `reverse` |
| `2` | Wrote nothing because `--out` names an existing file whose first line is not the QuickER DDL header (`--force` overwrites it) | `ddl` |
| `130` | Interrupted with Ctrl+C (no further output) | All |

## Settings file (quicker.json)

The JSON passed via `--config` lets you specify generation options in bulk. It uses the **same schema** as the GUI's settings save file (`codegen-settings.json`) (the GUI writes it in camelCase, but the CLI reads keys case-insensitively, so you can pass it as is; the GUI reads keys the same way, so **Load Settings** in the code generation dialog also accepts a `quicker.json` written in PascalCase, except for the CLI-only `OutputFileName`). **Each key in the table below can also be specified from the CLI as a same-named kebab-case flag, which takes precedence over the settings file** (priority: CLI flag > settings file > default; bool keys are three-valued: `--flag` / `--flag false`).

The keys are ordered by category (output mode → namespaces → generation targets → value objects → DB access → remote support → runtime & documentation → attributes → output path).

```json
{
  "SplitFilesByCategory": false,
  "RootNamespace": "MyApp.Generated",
  "GenerateEditModels": true,
  "GenerateMappers": true,
  "GenerateValueObjects": false,
  "GenerateRepositories": true,
  "GenerateEfCoreRepositories": false,
  "IncludeDataAnnotations": true,
  "OutputPath": "MyAppEntities.g.cs"
}
```

The main keys, by category (the default is in parentheses):

### Output mode

| Key | Description |
|---|---|
| `SplitFilesByCategory` (`false`) | Output each category in a separate file and namespace. You can specify namespaces individually with `EntityNamespace` / `RepositoryNamespace`, and so on |
| `LayeredOutput` (`false`) | Sort the split files into layer subfolders (domain / presentation / infrastructure / server) under the output directory, so each layer can be its own project. Implies `SplitFilesByCategory` (see [Using the generated code](code-generation.md#layered-folder-output---layered-output)) |
| `DomainLayerDirectory` / `PresentationLayerDirectory` / `InfrastructureLayerDirectory` / `ServerLayerDirectory` (`Domain` / `Presentation` / `Infrastructure` / `Server`) | The per-layer folders for `LayeredOutput`, as relative paths under the output directory; several segments are allowed (`MyApp.Domain/Generated`). `ServerLayerDirectory` is used only with `GenerateRemoteServices` |
| `CodeSubdirectory` (unspecified = no subfolder) | Output subfolder for the generated code (`*.g.cs`): one level below the layer folder with `LayeredOutput`, otherwise below the output directory (for example `Generated`; several segments allowed). Works in every output mode and **never affects namespaces**, so it does not have to be a valid C# identifier. Absolute paths and `..` are rejected. The API reference Markdown does not follow it (corresponds to the CLI's `--code-subdir`) |

- With `LayeredOutput`, blank namespace keys also derive their defaults from the layer folders, keeping folders and namespaces aligned
- These values for a layer folder are rejected as a generation error, and the error names the rule; a blank value falls back to the default
  - Absolute paths and drive letters
  - `.` and `..`, and empty segments
  - Characters not allowed in file names
  - Whitespace at the start of a segment, and a `.` or whitespace at the end of a segment
  - `~`
  - Reserved device names (`CON` and so on)
  - Segments longer than 255 characters

### Namespaces

| Key | Description |
|---|---|
| `RootNamespace` (`Generated`) | The root namespace of the generated code |

### Generation targets

| Key | Description |
|---|---|
| `GenerateEditModels` / `GenerateMappers` (both `true`) | Whether to generate each category. **Entity classes are always generated**, and there is no dedicated key for them |

### Value objects

| Key | Description |
|---|---|
| `GenerateValueObjects` (`false`) | Generate a per-column value object type (such as `CustomerIdValue`) (see [Using the generated code](code-generation-extending.md#value-objects-generatevalueobjects)) |
| `UseGuidKeyForStringPrimaryKey` (`false`) | Make a string primary key a GUID value object (only when `GenerateValueObjects` is enabled) |

### Data access

| Key | Description |
|---|---|
| `GenerateRepositories` (`false`) | Generate a QuickER Repository (a lightweight mini-ORM). **By default, no DB-access code is generated** (the same default as the GUI) |
| `RepositoryDialects` (unspecified) | The multi-target dialect list for the QuickER Repository (for example `["sqlserver", "sqlite"]`). Only `sqlserver` and `sqlite` are supported; combining any other dialect with `GenerateRepositories` fails before generation |
| `ExcludeUnboundedBinaryColumns` (`false`) | Exclude unbounded binary columns from the QuickER Repository's SELECT / UPDATE (corresponds to the CLI's `--exclude-unbounded-binary-columns`; see [Using the generated code](code-generation-columns.md#excluding-unbounded-binary-columns-excludeunboundedbinarycolumns)) |
| `GenerateEfCoreRepositories` (`false`) | Generate the `QuickErDbContext` for EF Core plus EF Core Repository implementations. Cannot be combined with multi-targeting (two or more effective dialects) |
| `GenerateInMemoryRepositories` (`false`) | Generate an in-memory Repository implementation for testing |
| `GenerateSyncSupport` (`false`) | Generate the bidirectional sync support for a server (SQL Server) plus local (SQLite) build. Requires `GenerateRepositories` with exactly the two dialects `sqlserver` and `sqlite`, and at least one table with a single primary-key column (a `rowversion` column decides how a table is synced, not whether it is). Can be combined with `ExcludeUnboundedBinaryColumns`, in which case the excluded columns are carried only when `SyncOptions.IncludeUnboundedBinary` is set (corresponds to the CLI's `--generate-sync-support`; see [Using the generated code](code-generation-sync.md#bidirectional-sync-support---generate-sync-support)) |

- When `RepositoryDialects` is unspecified, the effective value is resolved in this order: `--repository-dialects` > this key in the settings file > a single dialect derived from `--provider`.
  A null or empty array in the settings file falls through to that derivation, but passing `--repository-dialects` a value that names no dialect (commas or spaces only) is an error rather than a fallback

### Remote support

| Key | Description |
|---|---|
| `GenerateRemoteContracts` (`false`) | Additionally generate the remote-operation interface `I{Entity}RemoteRepository` (corresponds to the CLI's `--generate-remote-contracts`; requires a QuickER Repository, an EF Core Repository, or an in-memory Repository, that is `GenerateRepositories`, `GenerateEfCoreRepositories`, or `GenerateInMemoryRepositories`; see [Using the generated code](code-generation-remote.md#remote-capable-interfaces---generate-remote-contracts)) |
| `GenerateRemoteServices` (`false`) | Generate HTTP client/server implementations for the remote surface (automatically implies `GenerateRemoteContracts`; corresponds to the CLI's `--generate-remote-services`; see [Using the generated code](code-generation-remote.md#remote-services---generate-remote-services)) |
| `GenerateOpenApi` (`false`) | Generate transforms that make the ASP.NET Core OpenAPI description match the wire (requires `GenerateRemoteServices`; corresponds to the CLI's `--generate-openapi`; see [Using the generated code](code-generation-remote.md#openapi-description---generate-openapi)) |

### Runtime and documentation

| Key | Description |
|---|---|
| `UseRuntimePackages` (`false`) | Do not emit the fixed runtime code; provide it via NuGet package references instead (see [Using the generated code](code-generation.md)) |
| `GenerateApiDocs` (`false`) | Additionally output an API reference Markdown in the language chosen by `ApiDocsLanguage` (corresponds to the CLI's `--generate-api-docs`; see [Using the generated code](code-generation.md)) |
| `ApiDocsLanguage` (`English`) | Language of the API reference Markdown: `English` writes `{base name}.g.md`, `Japanese` writes only `{base name}.ja.g.md`, `Both` writes the two. The value is a name and is case-insensitive (requires `GenerateApiDocs`; corresponds to the CLI's `--api-docs-lang`) |
| `ApiDocsSubdirectory` (unspecified = the output directory itself) | Output subfolder for the API reference Markdown, relative to the output directory (for example `docs`; several segments allowed; absolute paths and `..` are rejected). Requires `GenerateApiDocs`; independent of `LayeredOutput` (corresponds to the CLI's `--api-docs-subdir`) |
| `ApiDocsFileName` (unspecified = the derived name) | File name for the API reference Markdown (the extension is normalized to `.g.md`; the Japanese version reuses the base name as `.ja.g.md`). Unspecified means the derived name (the output file base name, or `ApiDocs.g.md` when files are split). Only a file name is accepted; path separators are rejected (the folder is `ApiDocsSubdirectory`'s job). Requires `GenerateApiDocs` (corresponds to the CLI's `--api-docs-file`) |

### Attributes

| Key | Description |
|---|---|
| `IncludeDataAnnotations` (`true`) | Apply the documentation and validation attributes (`[Table]` / `[Key]` / `[Required]` / `[MaxLength]`) and the DB-definition meta attributes (`[DbTableMeta]` / `[DbColumnMeta]`). `[Column]` is outside this key and is always applied |
| `IncludeJsonIgnoreOnParentNavigation` (`true`) | Apply `[JsonIgnore]` to parent-reference navigations (to guard against circular references during JSON serialization) |

### Output path

| Key | Description |
|---|---|
| `OutputFileName` (`QuickEREntities.g.cs`; the alias `OutputPath` is also accepted) | The file name for single-file output (`.g.cs` is appended when missing; ignored when `SplitFilesByCategory` is true) |

- The canonical key is `OutputFileName`, which is what `get_generation_config_schema` reports.
  `OutputPath` is its alias, and only its file-name part is used (the output directory is always `--out`).
  In the GUI, `OutputPath` may hold the full output path (a file when not split, a folder when split), but the CLI interprets it by the same rule
- **This is the one exception to "CLI flag > settings file"**: `--output-path` only takes effect when the settings file does not already define `OutputFileName`; if it does, the settings file's `OutputFileName` wins

## Regenerating the bundled sample

```powershell
dotnet run --project src/QuickER.Cli -- generate `
  --schema samples/ec-order/EcOrder.json `
  --out samples/ec-order/EcOrderSample/Generated `
  --provider sqlite `
  --config samples/ec-order/quicker.json `
  --generate-api-docs
```

With `--generate-api-docs`, an API reference Markdown named `EcOrder.g.md` (English canonical) is also produced alongside the generated code `EcOrder.g.cs`, sharing the same base name (checked in and subject to drift detection).
To get the Japanese version `{base name}.ja.g.md` instead, add `--api-docs-lang Japanese`; `--api-docs-lang Both` writes both (either requires `--generate-api-docs`).

## License note

The CLI (`QuickER.Cli`), the code generation engine, and the MCP tool-execution host (`QuickER.Mcp.Tools`) are licensed under [PolyForm Noncommercial 1.0.0](../LICENSE-NC.md) **plus additional grants**; thanks to those grants, **the current releases are free for everyone, including commercial use**.
The tool-definition catalog and stdio hosting project (`QuickER.Mcp`) is MIT.
Eight projects in total are NC-covered; for the full mapping and the licensing and distribution policy, see the [licensing guide](../LICENSING.md).

**Code that is generated is your work product.**
[LICENSE-NC.md](../LICENSE-NC.md) grants everyone a perpetual, irrevocable license to use, modify, distribute, and sell generated output for any purpose, with no attribution required.
