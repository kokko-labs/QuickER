# QuickER documentation

*English | [日本語](README.ja.md)*

The order below is a suggested first read.
The two documents under "Start here" cover what QuickER is for and what one full cycle feels like, and the rest is reference material to reach for when you need it.

## Start here

- [Why QuickER uses the ER model as the source of truth](overview.md): the reasoning behind the tool.
  What goes wrong when the same schema is restated in DDL, entity classes and design documents, how this differs from code-first, and where AI fits in.
  Background reading, no procedures.
- [Tutorial (from design to running code)](getting-started.md): one full loop with the bundled EC order sample, from running it as-is, through editing the diagram, writing the DDL and generating the code, to running it again.
  It uses a SQLite file, so you need no database server.

## Working with diagrams

- [ER diagram editing](er-editor.md): the editor itself.
  Entities and columns, relationships, the naming rules, display and navigation, multi-select and bulk edits, undo/redo, switching the target DB, file operations and auto-save, keyboard shortcuts.
- [Database round-tripping](database.md): importing the schema of a live database, syncing the differences back to it, switching dialects, generating DDL, and the checks run before DDL and sync output, across the five supported dialects.
  Includes how faithfully each dialect is modeled.
- [Import and export](import-export.md): the other formats, namely DBML, Mermaid, Excel and HTML definition documents, images, and generated C#.
  Which directions each one supports, and what it carries or drops.
  A table at the top compares the formats.

## Generating code

- [Using the generated code](code-generation.md): the reference for the generated C#, split into the pages below.
  This entry page covers what gets generated, the options that change the shape of the output, the generated file header, and coexisting with an existing codebase.
  Its table of contents lists every section of the other pages.
  Read this page, saving, and repositories and queries through, and reach for the other pages when you use the feature.
  - [Saving: edit models, graph save, hooks, and pre-checks](code-generation-saving.md): the edit model save workflow, graph save, save hooks, and the uniqueness and reference pre-checks.
  - [Repositories and queries](code-generation-queries.md): the QuickER Repository, queries translated from expression trees, graph fetch, and raw SQL.
  - [Backends](code-generation-backends.md): EF Core mode, in-memory repositories for tests, multi-target repositories, and switching the backend in a desktop app.
  - [Columns the database fills in](code-generation-columns.md): rowversion, computed and numbered columns, tables with triggers, and excluding unbounded binary columns.
  - [Value objects and extension](code-generation-extending.md): value objects, partial extension points, and extending the generated base classes.
  - [Remote access](code-generation-remote.md): remote-capable interfaces and remote services.
  - [Bidirectional sync](code-generation-sync.md): bidirectional sync support.
- [CLI reference (quicker)](cli.md): `quicker generate`, `scaffold`, `ddl`, `reverse` and `mcp`, their options, the exit codes, the keys of the `quicker.json` settings file, and regenerating the bundled sample.

## AI integration

- [Configuring AI chat](ai-chat.md): setting up the in-app chat that edits the diagram you have open (four connection tabs, six methods in total), and AI mock generation, which turns the diagram into mockup screens.
- [MCP server (quicker mcp)](mcp.md): running QuickER as a stdio MCP server so an external agent (Claude Code, Codex, and so on) can edit diagrams and generate code as part of its own workflow.
  Setup, the tool list, a typical flow, and editing alongside the GUI.

## Elsewhere in the repository

- [README](../README.md): what QuickER is, with screenshots.
- [The EC order sample](../samples/ec-order/README.md) and [the three-tier sample](../samples/ec-order-remote/README.md): projects you can build and run.
- [Changelog](../CHANGELOG.md), [contributing](../CONTRIBUTING.md), [licensing](../LICENSING.md), [security policy](../SECURITY.md).
