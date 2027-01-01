# 影響の地図

<!-- 生成物（ImpactMapDriftTests が宣言から作る）。手で直さない。書き直し（リポジトリ直下・PowerShell）：$env:QUICKER_REGEN_FIXTURES=1; dotnet test tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj --filter "FullyQualifiedName~ProtectionSnapshotDrift"; dotnet test tests/QuickER.Tests/QuickER.Tests.csproj --filter "FullyQualifiedName~ImpactMapDrift"; $env:QUICKER_REGEN_FIXTURES=$null -->

src の単位（プロジェクトと、その直下のフォルダ）ごとに、それを守るテストのエンジンの部分・単体の表・範囲を絞った規則を並べる。
出どころはエンジンの台帳（EngineRegistry の Covers）・単体の表の台帳（TableRegistry）・規則の範囲（SourceRules の Scope）・Integration の台帳の写し（protection-registry.json）。

| 名前の形 | 守りの種類 |
|---|---|
| `{エンジンの ID}/{部分}` | エンジンの部分 |
| `table:{名前}` | 単体の表 |
| `rule:{Id}` | ソースの規則 |
| `parity:{Id}` | 照合の表の行 |
| `english:{Id}` | 英語の文言の表の行 |
| `phrase:{Id}` | 必須の文言の表の行 |

## 単位の表

| 単位 | 状態 | 守り |
|---|---|---|
| `src/QuickER.AI` | 全体 | `Ai/Attachments`・`Ai/ChatEngines`・`Ai/Drivers`・`OsBoundary/Containment`・`OsBoundary/ProcessLaunch`・`OsBoundary/ShellPermission`・`rule:chat-engine-tool-invocation-copies`・`rule:chat-engine-tool-invocation-uses` |
| `src/QuickER.AI.Chat` | 一部 | `Ai/ChatDialog`・`DiagramEdit/ToolArgument`・`DiagramEdit/Tools`・`OsBoundary/FeatureModules`・`table:QueryToolFormatter` |
| `src/QuickER.AI.Mock` | 一部 | `Ai/MockAgents`・`Ai/MockBuildBoundary`・`Ai/MockDialog`・`Ai/MockFolder`・`Ai/MockOutputs`・`Ai/MockRegeneration`・`Ai/MockRunner`・`Ai/MockScaffold`・`DiagramEdit/ToolArgument`・`OsBoundary/Containment`・`OsBoundary/FeatureModules`・`OsBoundary/PathEntrances`・`OsBoundary/Segments` |
| `src/QuickER.AI.UI` | 一部 | `Ai/ApiKeyStore`・`Ai/Attachments`・`Ai/ConnectionSettings`・`Ai/MarkdownRender`・`OsBoundary/ProcessLaunch`・`table:Converters` |
| `src/QuickER.Cli` | 一部 | `CodegenConfig/Cases`・`CodegenConfig/Errors`・`CodegenConfig/Success`・`DiagramEdit/ToolArgument`・`table:DdlEntrances` |
| `src/QuickER.CodeGen.CSharp` | 全体 | `CodegenConfig/Cases`・`CodegenConfig/ColumnRoles`・`CodegenConfig/Errors`・`CodegenConfig/FixedNames`・`CodegenConfig/Success`・`Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/EditModelAccepts`・`GeneratedRuntime/EditModelAwayTouches`・`GeneratedRuntime/EditModelAways`・`GeneratedRuntime/EditModelMoves`・`GeneratedRuntime/EditModelOps`・`GeneratedRuntime/EditModelOrigins`・`GeneratedRuntime/EditModelPlaces`・`GeneratedRuntime/EditModelRowIdentity`・`GeneratedRuntime/ForeignKeyFill`・`GeneratedRuntime/GraphSaveOrder`・`GeneratedRuntime/Parity`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`Name/Entrances`・`Name/InputRefusals`・`OsBoundary/Segments`・`SyncModel/Config`・`SyncModel/Random`・`rule:mutation-safe-mode-jump-guards`・`rule:reference-check-foreign-key-set-calls`・`rule:sync-auxiliary-names-in-template`・`rule:sync-auxiliary-names-not-rebuild-prefix`・`rule:sync-auxiliary-trigger-names-in-template`・`rule:sync-dedicated-connection-openers`・`table:ConnectivityFailure`・`table:DatabaseConnectivity`・`table:DatabaseStatement`・`table:DecimalRanges`・`table:EditModelRepositoryCheck`・`table:EditModelScenarios`・`table:GraphSaveSqlServerOrder`・`table:HeldBackOwnership`・`table:JsonRoundTrips`・`table:NamedQueryRawSql`・`table:PostgreSqlQueryParameters`・`table:RawSqlBinding`・`table:RawSqlCommand`・`table:SqlServerCodePageText`・`table:SqlServerQueryParameters`・`table:SqlServerTextParameter`・`table:SqlServerTriggerCommands`・`table:SqliteBinaryStream`・`table:SqliteColumnEdge`・`table:SqliteStoredText`・`table:StringMatchGuard`・`table:SyncEngineFixed`・`table:SyncKeyPaging`・`table:SyncTriggerGuard`・`table:SyncTriggerRecording`・`table:TranslatorConversions`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid`・`table:ValueConversionGrid`・`table:ValueObjectScenarios` |
| `src/QuickER.CodeGen.CSharp/Queries` | 全体 | `CodegenConfig/Cases`・`CodegenConfig/ColumnRoles`・`CodegenConfig/Errors`・`CodegenConfig/FixedNames`・`CodegenConfig/Success`・`Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`Name/Entrances`・`rule:mutation-safe-mode-jump-guards`・`rule:reference-check-foreign-key-set-calls` |
| `src/QuickER.CodeGen.CSharp/Templates` | 全体 | `CodegenConfig/Cases`・`CodegenConfig/ColumnRoles`・`CodegenConfig/Errors`・`CodegenConfig/FixedNames`・`CodegenConfig/Success`・`Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/EditModelAccepts`・`GeneratedRuntime/EditModelAwayTouches`・`GeneratedRuntime/EditModelAways`・`GeneratedRuntime/EditModelMoves`・`GeneratedRuntime/EditModelOps`・`GeneratedRuntime/EditModelOrigins`・`GeneratedRuntime/EditModelPlaces`・`GeneratedRuntime/EditModelRowIdentity`・`GeneratedRuntime/ForeignKeyFill`・`GeneratedRuntime/GraphSaveOrder`・`GeneratedRuntime/Parity`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`Name/Entrances`・`SyncModel/Config`・`SyncModel/Random`・`rule:mutation-safe-mode-jump-guards`・`rule:reference-check-foreign-key-set-calls`・`rule:sync-auxiliary-names-in-template`・`rule:sync-auxiliary-names-not-rebuild-prefix`・`rule:sync-auxiliary-trigger-names-in-template`・`rule:sync-dedicated-connection-openers`・`table:ConnectivityFailure`・`table:DatabaseConnectivity`・`table:DatabaseStatement`・`table:DecimalRanges`・`table:EditModelRepositoryCheck`・`table:EditModelScenarios`・`table:GraphSaveSqlServerOrder`・`table:HeldBackOwnership`・`table:JsonRoundTrips`・`table:NamedQueryRawSql`・`table:PostgreSqlQueryParameters`・`table:RawSqlBinding`・`table:RawSqlCommand`・`table:SqlServerCodePageText`・`table:SqlServerQueryParameters`・`table:SqlServerTextParameter`・`table:SqlServerTriggerCommands`・`table:SqliteBinaryStream`・`table:SqliteColumnEdge`・`table:SqliteStoredText`・`table:StringMatchGuard`・`table:SyncEngineFixed`・`table:SyncKeyPaging`・`table:SyncTriggerGuard`・`table:SyncTriggerRecording`・`table:TranslatorConversions`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid`・`table:ValueConversionGrid`・`table:ValueObjectScenarios` |
| `src/QuickER.CodeGen.UI` | 全体 | `CodegenConfig/Cases`・`CodegenConfig/Errors`・`CodegenConfig/Success`・`Name/Entrances`・`OsBoundary/FeatureModules`・`OsBoundary/PathEntrances`・`rule:dialog-owner-resolve-uses` |
| `src/QuickER.CodeReverse.CSharp` | 全体 | `FormatRoundTrip/Merge`・`FormatRoundTrip/NameForms`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Db.UI` | 一部 | `Ai/DbConnectionDialog`・`Ai/DbImportSync`・`OsBoundary/FeatureModules`・`OsBoundary/PathEntrances`・`OsBoundary/ProfileStore`・`rule:dialog-owner-resolve-uses` |
| `src/QuickER.Dialects` | 全体 | `CodegenConfig/FixedNames`・`Dialect/Identifiers`・`Name/DdlRoundTrip`・`rule:dialects-project-references` |
| `src/QuickER.Document` | 全体 | `DocumentFile/Format`・`DocumentFile/Random`・`DocumentFile/Scenarios`・`FormatRoundTrip/NameForms` |
| `src/QuickER.Extensibility` | 一部 | `OsBoundary/FeatureModules` |
| `src/QuickER.Gui` | 一部 | `DiagramEdit/CanvasInput`・`DiagramEdit/Layout`・`DiagramEdit/Selection`・`DiagramEdit/ToolNameForms`・`DiagramEdit/Tools`・`DiagramEdit/Undo`・`DiagramEdit/UndoOps`・`DocumentFile/Random`・`DocumentFile/Scenarios`・`FormatRoundTrip/ExcelEdits`・`FormatRoundTrip/Merge`・`FormatRoundTrip/NameForms`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules`・`Name/Entrances`・`Name/InputRefusals`・`OsBoundary/Lifecycle`・`OsBoundary/PostExitExhaustive`・`rule:app-feature-module-shutdown-bypasses`・`rule:app-feature-module-shutdown-uses`・`rule:app-main-window-assignment`・`rule:app-shutdown-mode-declaration`・`rule:app-shutdown-mode-overrides`・`rule:app-ui-crash-handler-bypasses`・`rule:app-ui-crash-handler-uses`・`rule:dialog-owner-resolve-uses`・`rule:program-single-instance-bypasses`・`rule:program-single-instance-uses`・`table:Converters`・`table:DatabaseObjectCard`・`table:DdlEntrances`・`table:DiagramList`・`table:DiagramListWindow`・`table:NameReplacement`・`table:RelationshipLaneGeometry`・`table:RelationshipLaneHitTest` |
| `src/QuickER.Gui.Abstractions` | 一部 | `OsBoundary/Lifecycle`・`OsBoundary/ShutdownChainExhaustive` |
| `src/QuickER.Gui.Common` | 一部 | `rule:dialog-owner-resolve-uses`・`rule:file-dialog-ownerless-shows`・`rule:message-box-owner-resolver-copies` |
| `src/QuickER.Gui/Behaviors` | 一部 | `DiagramEdit/CanvasInput` |
| `src/QuickER.Gui/Converters` | 一部 | `table:Converters`・`table:DatabaseObjectCard` |
| `src/QuickER.Gui/Services` | 全体 | `DiagramEdit/Layout`・`DiagramEdit/ToolNameForms`・`DiagramEdit/Tools`・`DocumentFile/Random`・`DocumentFile/Scenarios`・`FormatRoundTrip/ExcelEdits`・`FormatRoundTrip/Merge`・`FormatRoundTrip/NameForms`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules`・`Name/Entrances`・`Name/InputRefusals`・`OsBoundary/Lifecycle`・`OsBoundary/PostExitExhaustive`・`rule:dialog-owner-resolve-uses`・`table:DdlEntrances`・`table:NameReplacement` |
| `src/QuickER.Gui/UndoRedo` | 全体 | `DiagramEdit/Undo`・`DiagramEdit/UndoOps` |
| `src/QuickER.Gui/ViewModels` | 全体 | `DiagramEdit/Selection`・`DiagramEdit/Undo`・`DiagramEdit/UndoOps`・`DocumentFile/Random`・`DocumentFile/Scenarios`・`Name/Entrances`・`Name/InputRefusals`・`OsBoundary/Lifecycle`・`table:DatabaseObjectCard`・`table:DiagramList`・`table:NameReplacement`・`table:RelationshipLaneGeometry`・`table:RelationshipLaneHitTest` |
| `src/QuickER.Gui/Views` | 守りの無い領域（Accepted） | （なし） |
| `src/QuickER.Mcp` | 一部 | `DiagramEdit/ToolArgument`・`DiagramEdit/Tools`・`rule:tool-argument-parsing-owners` |
| `src/QuickER.Mcp.Tools` | 全体 | `DiagramEdit/ToolArgument`・`DiagramEdit/ToolNameForms`・`DiagramEdit/Tools`・`Name/Entrances`・`Name/InputRefusals`・`rule:mcp-tools-column-nullability-raw-reads`・`table:QueryToolFormatter` |
| `src/QuickER.Model` | 全体 | `DiagramEdit/ToolNameForms`・`DiagramEdit/Tools`・`Dialect/DdlText`・`Name/Entrances`・`SyncPlan/HistoryRows`・`rule:model-dialect-lookups`・`rule:mutation-safe-mode-jump-guards`・`rule:tool-argument-parsing-owners`・`table:ForeignKeyReferentialActions`・`table:RelationshipSameForeignKey` |
| `src/QuickER.Platform` | 一部 | `Ai/MarkdownRender`・`OsBoundary/AtomicFile`・`OsBoundary/Containment`・`OsBoundary/PathEntrances`・`OsBoundary/ProcessLaunch`・`OsBoundary/Segments` |
| `src/QuickER.Provider` | 全体 | `Ai/DbImportSync`・`CodegenConfig/Cases`・`CodegenConfig/ColumnRoles`・`CodegenConfig/Errors`・`CodegenConfig/Success`・`Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/ImportWarnings`・`Dialect/Types`・`Dialect/TypesRealDb`・`FormatRoundTrip/Merge`・`FormatRoundTrip/MergeOwnership`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules`・`Name/DdlRoundTrip`・`Name/Entrances`・`SyncPlan/CapabilityNet`・`SyncPlan/ColumnChanges`・`SyncPlan/Fuzz`・`SyncPlan/HistoryRows`・`SyncPlan/LossMatrix`・`SyncPlan/ShapeRows`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sql-name-text-name-sources`・`rule:sync-assessment-builds-warnings-only`・`rule:sync-assessment-rule-callers`・`rule:sync-auxiliary-name-prefix-copies`・`rule:sync-capabilities-initializers`・`rule:sync-exclusions-inside-stable-loop`・`rule:sync-live-schema-single-source`・`rule:sync-name-comparison-tokens`・`rule:sync-plan-mark-owners`・`rule:sync-post-sync-schema-single-source`・`rule:sync-scheduling-builds-steps-only`・`rule:sync-selected-foreign-key-names`・`rule:sync-type-deciding-column-copies`・`table:DatabaseObjectCard`・`table:DatabaseObjectImport`・`table:DdlEntrances`・`table:FreshContextStatics`・`table:SyncPlanExpectations` |
| `src/QuickER.Provider.MySql` | 全体 | `CodegenConfig/ColumnRoles`・`Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`SyncPlan/ColumnChanges`・`SyncPlan/Fuzz`・`SyncPlan/LossMatrix`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:sync-auxiliary-name-prefix-copies`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.Oracle` | 全体 | `CodegenConfig/ColumnRoles`・`Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`SyncPlan/ColumnChanges`・`SyncPlan/Fuzz`・`SyncPlan/LossMatrix`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:sync-auxiliary-name-prefix-copies`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.PostgreSql` | 全体 | `CodegenConfig/ColumnRoles`・`Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`SyncPlan/Fuzz`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:schema-sync-rollback-helper-uses`・`rule:sync-auxiliary-name-prefix-copies`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.SqlServer` | 全体 | `CodegenConfig/ColumnRoles`・`Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`GeneratedRuntime/ParityValuesSqlServer`・`Name/DdlRoundTrip`・`SyncPlan/Fuzz`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:schema-sync-rollback-helper-uses`・`rule:sync-auxiliary-name-prefix-copies`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.Sqlite` | 全体 | `CodegenConfig/ColumnRoles`・`Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`Name/Entrances`・`SyncPlan/Fuzz`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:schema-sync-rollback-helper-uses`・`rule:sqlite-file-connection-attach-limit`・`rule:sqlite-file-connection-pooling-off`・`rule:sync-auxiliary-name-prefix-copies`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider/Sync` | 全体 | `Ai/DbImportSync`・`Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/ImportWarnings`・`Dialect/Types`・`SyncPlan/CapabilityNet`・`SyncPlan/ColumnChanges`・`SyncPlan/Fuzz`・`SyncPlan/LossMatrix`・`SyncPlan/ShapeRows`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sync-assessment-builds-warnings-only`・`rule:sync-assessment-rule-callers`・`rule:sync-auxiliary-name-prefix-copies`・`rule:sync-exclusions-inside-stable-loop`・`rule:sync-live-schema-single-source`・`rule:sync-name-comparison-tokens`・`rule:sync-plan-mark-owners`・`rule:sync-post-sync-schema-single-source`・`rule:sync-scheduling-builds-steps-only`・`rule:sync-selected-foreign-key-names`・`rule:sync-type-deciding-column-copies`・`table:SyncPlanExpectations` |
| `src/QuickER.Runtime` | 全体 | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/EditModelAccepts`・`GeneratedRuntime/EditModelAwayTouches`・`GeneratedRuntime/EditModelAways`・`GeneratedRuntime/EditModelMoves`・`GeneratedRuntime/EditModelOps`・`GeneratedRuntime/EditModelOrigins`・`GeneratedRuntime/EditModelPlaces`・`GeneratedRuntime/EditModelRowIdentity`・`GeneratedRuntime/ForeignKeyFill`・`GeneratedRuntime/GraphSaveOrder`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParityOutcomes`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/ParityValuesSqlServer`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:ConnectivityFailure`・`table:DatabaseConnectivity`・`table:DatabaseStatement`・`table:DecimalRanges`・`table:EditModelRepositoryCheck`・`table:EditModelScenarios`・`table:GraphSaveSqlServerOrder`・`table:JsonRoundTrips`・`table:NamedQueryRawSql`・`table:RawSqlBinding`・`table:RawSqlCommand`・`table:SqliteStoredText`・`table:SyncKeyPaging`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid`・`table:ValueConversionGrid`・`table:ValueObjectScenarios` |
| `src/QuickER.Runtime.AspNetCore` | 全体 | `GeneratedRuntime/Parity`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`rule:runtime-row-equality-lookups`・`table:GraphSaveSqlServerOrder`・`table:UserTriggerSqlServerGrid` |
| `src/QuickER.Runtime.EntityFrameworkCore` | 全体 | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/ParityValuesSqlServer`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:DatabaseStatement`・`table:GraphSaveSqlServerOrder`・`table:HeldBackOwnership`・`table:NamedQueryRawSql`・`table:PostgreSqlQueryParameters`・`table:RawSqlBinding`・`table:SqlServerQueryParameters`・`table:SqlServerTriggerCommands`・`table:SqliteColumnEdge`・`table:SqliteStoredText`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid` |
| `src/QuickER.Runtime.InMemory` | 全体 | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/ForeignKeyFill`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:TranslatorParityPredicates` |
| `src/QuickER.Runtime.SqlServer` | 全体 | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValuesSqlServer`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:DatabaseStatement`・`table:GraphSaveSqlServerOrder`・`table:NamedQueryRawSql`・`table:RawSqlBinding`・`table:SqlServerCodePageText`・`table:SqlServerTextParameter`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid` |
| `src/QuickER.Runtime.Sqlite` | 全体 | `CodegenConfig/FixedNames`・`Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParityOutcomes`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:NamedQueryRawSql`・`table:RawSqlBinding`・`table:SqliteBinaryStream`・`table:SqliteColumnEdge`・`table:SqliteStoredText`・`table:SyncEngineFixed`・`table:SyncTriggerGuard`・`table:TranslatorParityPredicates` |
| `src/QuickER.Runtime.Sync` | 全体 | `SyncModel/Config`・`SyncModel/Outcomes`・`SyncModel/Random`・`rule:runtime-row-equality-lookups`・`table:SyncEngineFixed`・`table:SyncKeyPaging`・`table:SyncTriggerGuard`・`table:SyncTriggerRecording` |
| `src/QuickER.Settings` | 全体 | `DocumentFile/Settings` |

## 範囲の表

守りの範囲（宣言されたパス）ごとの守り。パスの属する範囲は、パスそのものか祖先の行。

| 範囲 | 守り |
|---|---|
| `src/QuickER.AI` | `Ai/ChatEngines` |
| `src/QuickER.AI.Chat/AiChatDialogViewModel.cs` | `Ai/ChatDialog` |
| `src/QuickER.AI.Chat/AiChatFeatureModule.cs` | `OsBoundary/FeatureModules` |
| `src/QuickER.AI.Chat/ErDiagramHostChatAdapter.cs` | `DiagramEdit/ToolArgument`・`DiagramEdit/Tools` |
| `src/QuickER.AI.Chat/QueryToolLocalizedFormatter.cs` | `table:QueryToolFormatter` |
| `src/QuickER.AI.Mock/ApiKeyMockProjectAgent.cs` | `Ai/MockAgents`・`Ai/MockRegeneration`・`Ai/MockScaffold`・`DiagramEdit/ToolArgument`・`OsBoundary/PathEntrances` |
| `src/QuickER.AI.Mock/ClaudeCodeMockProjectAgent.cs` | `Ai/MockAgents` |
| `src/QuickER.AI.Mock/CodexMockProjectAgent.cs` | `Ai/MockAgents` |
| `src/QuickER.AI.Mock/CopilotMockProjectAgent.cs` | `Ai/MockAgents` |
| `src/QuickER.AI.Mock/DotnetBuildRunner.cs` | `Ai/MockBuildBoundary` |
| `src/QuickER.AI.Mock/IMockProjectGenerator.cs` | `Ai/MockRegeneration` |
| `src/QuickER.AI.Mock/MockBundleExporter.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.Mock/MockContentValidator.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.Mock/MockDesignDocExporter.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.Mock/MockDesignDocFile.cs` | `Ai/MockDialog` |
| `src/QuickER.AI.Mock/MockFolderDesignSession.cs` | `Ai/MockFolder`・`DiagramEdit/ToolArgument` |
| `src/QuickER.AI.Mock/MockFolderDesignTools.cs` | `DiagramEdit/ToolArgument` |
| `src/QuickER.AI.Mock/MockFolderStore.cs` | `Ai/MockFolder`・`Ai/MockOutputs`・`OsBoundary/Segments` |
| `src/QuickER.AI.Mock/MockGenerationDialogViewModel.cs` | `Ai/MockDialog`・`OsBoundary/PathEntrances` |
| `src/QuickER.AI.Mock/MockGenerationFeatureModule.cs` | `OsBoundary/FeatureModules` |
| `src/QuickER.AI.Mock/MockGenerationRecordStore.cs` | `Ai/MockRegeneration` |
| `src/QuickER.AI.Mock/MockGenerationStartReview.cs` | `Ai/MockRegeneration` |
| `src/QuickER.AI.Mock/MockHtmlParts.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.Mock/MockManifest.cs` | `Ai/MockFolder` |
| `src/QuickER.AI.Mock/MockPreviewPanel.xaml.cs` | `OsBoundary/Containment`・`OsBoundary/PathEntrances` |
| `src/QuickER.AI.Mock/MockProjectAgentRunner.cs` | `Ai/MockBuildBoundary`・`Ai/MockRegeneration`・`Ai/MockRunner` |
| `src/QuickER.AI.Mock/MockProjectBuildBoundary.cs` | `Ai/MockBuildBoundary`・`Ai/MockRegeneration` |
| `src/QuickER.AI.Mock/MockProjectConfirmation.cs` | `Ai/MockRegeneration` |
| `src/QuickER.AI.Mock/MockProjectEmitTools.cs` | `DiagramEdit/ToolArgument`・`OsBoundary/Containment`・`OsBoundary/PathEntrances`・`OsBoundary/Segments` |
| `src/QuickER.AI.Mock/MockProjectFiles.cs` | `Ai/MockBuildBoundary`・`Ai/MockScaffold`・`OsBoundary/Containment` |
| `src/QuickER.AI.Mock/MockProjectOverwriteScanner.cs` | `Ai/MockBuildBoundary` |
| `src/QuickER.AI.Mock/MockProjectScaffoldService.cs` | `Ai/MockScaffold`・`OsBoundary/Segments` |
| `src/QuickER.AI.Mock/MockResumePrompt.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.Mock/MockSchemaMismatch.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.Mock/MockScreenLinks.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.Mock/MockScriptNames.cs` | `Ai/MockOutputs` |
| `src/QuickER.AI.UI/ApiKeyConnection.cs` | `Ai/ConnectionSettings` |
| `src/QuickER.AI.UI/ApiKeyStore.cs` | `Ai/ApiKeyStore` |
| `src/QuickER.AI.UI/AssistantMessageView.cs` | `Ai/MarkdownRender` |
| `src/QuickER.AI.UI/AttachmentListViewModel.cs` | `Ai/Attachments` |
| `src/QuickER.AI.UI/BackendConnectionChecks.cs` | `Ai/ConnectionSettings` |
| `src/QuickER.AI.UI/BackendTabSelection.cs` | `Ai/ConnectionSettings` |
| `src/QuickER.AI.UI/BoolToVisibilityConverter.cs` | `table:Converters` |
| `src/QuickER.AI.UI/ChatConnectionSettingsViewModel.cs` | `Ai/ApiKeyStore`・`Ai/ConnectionSettings` |
| `src/QuickER.AI.UI/ChatMarkdownRenderer.cs` | `Ai/MarkdownRender` |
| `src/QuickER.AI.UI/SavedApiKey.cs` | `Ai/ApiKeyStore` |
| `src/QuickER.AI.UI/ShellChatLinkOpener.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.AI/AnthropicChatTurnDriver.cs` | `Ai/Drivers` |
| `src/QuickER.AI/ChatAttachment.cs` | `Ai/Attachments` |
| `src/QuickER.AI/ChatCompletionsTurnDriver.cs` | `Ai/Drivers` |
| `src/QuickER.AI/ChatResponseFailures.cs` | `Ai/Drivers` |
| `src/QuickER.AI/ChatTurnEngine.cs` | `rule:chat-engine-tool-invocation-copies`・`rule:chat-engine-tool-invocation-uses` |
| `src/QuickER.AI/ClaudeCodeChatEngine.cs` | `rule:chat-engine-tool-invocation-copies`・`rule:chat-engine-tool-invocation-uses` |
| `src/QuickER.AI/ClaudeCodeClient.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.AI/CodexAppServerClient.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.AI/CodexChatEngine.cs` | `rule:chat-engine-tool-invocation-copies`・`rule:chat-engine-tool-invocation-uses` |
| `src/QuickER.AI/CodexCliLocator.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.AI/CopilotChatEngine.cs` | `rule:chat-engine-tool-invocation-copies`・`rule:chat-engine-tool-invocation-uses` |
| `src/QuickER.AI/CopilotCliLocator.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.AI/CopilotWorkspacePermissionPolicy.cs` | `OsBoundary/Containment`・`OsBoundary/ShellPermission` |
| `src/QuickER.AI/OpenAiResponsesTurnDriver.cs` | `Ai/Drivers` |
| `src/QuickER.Cli/CliApp.cs` | `table:DdlEntrances` |
| `src/QuickER.Cli/CodeGenToolSet.cs` | `CodegenConfig/Cases`・`CodegenConfig/Errors`・`CodegenConfig/Success`・`DiagramEdit/ToolArgument`・`table:DdlEntrances` |
| `src/QuickER.Cli/DdlDialectSwitchOutput.cs` | `table:DdlEntrances` |
| `src/QuickER.Cli/GenerationConfigLoader.cs` | `CodegenConfig/Cases`・`CodegenConfig/Errors`・`CodegenConfig/Success` |
| `src/QuickER.Cli/GenerationExecutor.cs` | `CodegenConfig/Cases`・`CodegenConfig/Errors`・`CodegenConfig/Success` |
| `src/QuickER.CodeGen.CSharp` | `CodegenConfig/Cases`・`CodegenConfig/ColumnRoles`・`CodegenConfig/Errors`・`CodegenConfig/FixedNames`・`CodegenConfig/Success`・`GeneratedRuntime/ColumnTypeRole`・`Name/Entrances`・`rule:mutation-safe-mode-jump-guards`・`rule:reference-check-foreign-key-set-calls` |
| `src/QuickER.CodeGen.CSharp/CSharpCodeGenerationService.cs` | `OsBoundary/Segments` |
| `src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.OpenApi.cs` | `table:DecimalRanges` |
| `src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.SampleData.cs` | `table:DecimalRanges` |
| `src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.Sync.cs` | `table:SyncKeyPaging` |
| `src/QuickER.CodeGen.CSharp/GeneratedFileWriter.cs` | `OsBoundary/Segments` |
| `src/QuickER.CodeGen.CSharp/NameInputMessages.cs` | `Name/InputRefusals` |
| `src/QuickER.CodeGen.CSharp/NameInputRules.cs` | `Name/InputRefusals` |
| `src/QuickER.CodeGen.CSharp/Queries` | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime` | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/Parity`・`table:GraphSaveSqlServerOrder`・`table:UserTriggerSqlServerGrid` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_01_ValueObjects.scriban` | `table:DecimalRanges`・`table:JsonRoundTrips`・`table:SqliteStoredText`・`table:ValueConversionGrid`・`table:ValueObjectScenarios` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban` | `GeneratedRuntime/ForeignKeyFill`・`GeneratedRuntime/GraphSaveOrder`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`table:JsonRoundTrips` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban` | `GeneratedRuntime/EditModelAccepts`・`GeneratedRuntime/EditModelAwayTouches`・`GeneratedRuntime/EditModelAways`・`GeneratedRuntime/EditModelMoves`・`GeneratedRuntime/EditModelOps`・`GeneratedRuntime/EditModelOrigins`・`GeneratedRuntime/EditModelPlaces`・`GeneratedRuntime/EditModelRowIdentity`・`table:EditModelRepositoryCheck`・`table:EditModelScenarios`・`table:ValueConversionGrid` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban` | `table:DatabaseStatement`・`table:NamedQueryRawSql`・`table:RawSqlBinding`・`table:RawSqlCommand`・`table:SqliteBinaryStream`・`table:SqliteColumnEdge`・`table:SyncKeyPaging`・`table:SyncTriggerGuard` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_05_QueryPipeline.scriban` | `GeneratedRuntime/TranslatorParityBindings`・`table:StringMatchGuard`・`table:TranslatorConversions`・`table:TranslatorParityPredicates` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban` | `GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`table:ConnectivityFailure`・`table:DatabaseConnectivity`・`table:JsonRoundTrips`・`table:RawSqlBinding`・`table:SqlServerCodePageText`・`table:SqlServerTextParameter`・`table:SqliteColumnEdge`・`table:SqliteStoredText`・`table:TranslatorConversions` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban` | `GeneratedRuntime/TranslatorParityBindings`・`table:DatabaseStatement`・`table:HeldBackOwnership`・`table:PostgreSqlQueryParameters`・`table:RawSqlBinding`・`table:SqlServerQueryParameters`・`table:SqlServerTriggerCommands`・`table:TranslatorParityPredicates` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_09_RemoteServer.scriban` | `table:DatabaseConnectivity` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban` | `SyncModel/Config`・`SyncModel/Random`・`rule:sync-auxiliary-names-in-template`・`rule:sync-auxiliary-names-not-rebuild-prefix`・`rule:sync-auxiliary-trigger-names-in-template`・`rule:sync-dedicated-connection-openers`・`table:SyncEngineFixed`・`table:SyncKeyPaging`・`table:SyncTriggerGuard`・`table:SyncTriggerRecording` |
| `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_11_OpenApi.scriban` | `table:DecimalRanges` |
| `src/QuickER.CodeGen.CSharp/ToolNameInputs.cs` | `Name/InputRefusals` |
| `src/QuickER.CodeGen.UI` | `CodegenConfig/Cases`・`CodegenConfig/Errors`・`CodegenConfig/Success`・`Name/Entrances` |
| `src/QuickER.CodeGen.UI/CSharpGenerationDialogViewModel.cs` | `OsBoundary/PathEntrances` |
| `src/QuickER.CodeGen.UI/CodeGenerationFeatureModule.cs` | `OsBoundary/FeatureModules` |
| `src/QuickER.CodeGen.UI/ICSharpGenerationDialogPresenter.cs` | `rule:dialog-owner-resolve-uses` |
| `src/QuickER.CodeGen.UI/IQueryDefinitionDialogPresenter.cs` | `rule:dialog-owner-resolve-uses` |
| `src/QuickER.CodeReverse.CSharp` | `FormatRoundTrip/Merge`・`FormatRoundTrip/NameForms`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Db.UI/ConstraintRestoreViewModel.cs` | `Ai/DbImportSync` |
| `src/QuickER.Db.UI/ConstraintText.cs` | `Ai/DbImportSync` |
| `src/QuickER.Db.UI/DbConnectionDialogViewModel.cs` | `Ai/DbConnectionDialog`・`OsBoundary/PathEntrances` |
| `src/QuickER.Db.UI/DbImportCommandService.cs` | `Ai/DbImportSync` |
| `src/QuickER.Db.UI/DbSyncCommandService.cs` | `Ai/DbImportSync` |
| `src/QuickER.Db.UI/DbToolsFeatureModule.cs` | `OsBoundary/FeatureModules` |
| `src/QuickER.Db.UI/IDbConnectionDialogPresenter.cs` | `rule:dialog-owner-resolve-uses` |
| `src/QuickER.Db.UI/ISchemaSyncDialogPresenter.cs` | `rule:dialog-owner-resolve-uses` |
| `src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs` | `Ai/DbImportSync` |
| `src/QuickER.Db.UI/SqlConnectionProfileStore.cs` | `OsBoundary/ProfileStore` |
| `src/QuickER.Db.UI/SqlFileSaver.cs` | `Ai/DbImportSync` |
| `src/QuickER.Dialects` | `Dialect/Identifiers` |
| `src/QuickER.Dialects/IdentifierLengthLimit.cs` | `Name/DdlRoundTrip` |
| `src/QuickER.Dialects/PortableNameLimits.cs` | `CodegenConfig/FixedNames` |
| `src/QuickER.Dialects/QuickER.Dialects.csproj` | `rule:dialects-project-references` |
| `src/QuickER.Document` | `DocumentFile/Format`・`FormatRoundTrip/NameForms` |
| `src/QuickER.Document/JsonStorageService.cs` | `DocumentFile/Random`・`DocumentFile/Scenarios` |
| `src/QuickER.Extensibility/IFeatureModule.cs` | `OsBoundary/FeatureModules` |
| `src/QuickER.Gui.Abstractions/ShutdownSteps.cs` | `OsBoundary/Lifecycle`・`OsBoundary/ShutdownChainExhaustive` |
| `src/QuickER.Gui.Common/MessageBoxDialogService.cs` | `rule:dialog-owner-resolve-uses`・`rule:message-box-owner-resolver-copies` |
| `src/QuickER.Gui.Common/WpfFileDialogService.cs` | `rule:dialog-owner-resolve-uses`・`rule:file-dialog-ownerless-shows` |
| `src/QuickER.Gui/App.xaml` | `rule:app-shutdown-mode-declaration` |
| `src/QuickER.Gui/App.xaml.cs` | `rule:app-feature-module-shutdown-bypasses`・`rule:app-feature-module-shutdown-uses`・`rule:app-main-window-assignment`・`rule:app-shutdown-mode-overrides`・`rule:app-ui-crash-handler-bypasses`・`rule:app-ui-crash-handler-uses`・`rule:dialog-owner-resolve-uses` |
| `src/QuickER.Gui/Behaviors/BehaviorInput.cs` | `DiagramEdit/CanvasInput` |
| `src/QuickER.Gui/Behaviors/CanvasViewportBehavior.cs` | `DiagramEdit/CanvasInput` |
| `src/QuickER.Gui/Behaviors/DataGridRowReorderBehavior.cs` | `DiagramEdit/CanvasInput` |
| `src/QuickER.Gui/Behaviors/DragBehavior.cs` | `DiagramEdit/CanvasInput` |
| `src/QuickER.Gui/Behaviors/RubberBandBehavior.cs` | `DiagramEdit/CanvasInput` |
| `src/QuickER.Gui/Behaviors/VisualAncestors.cs` | `DiagramEdit/CanvasInput` |
| `src/QuickER.Gui/Converters/CountToVisibilityConverter.cs` | `table:Converters` |
| `src/QuickER.Gui/Converters/DatabaseObjectCardConverter.cs` | `table:DatabaseObjectCard` |
| `src/QuickER.Gui/Converters/NullToBooleanConverter.cs` | `table:Converters` |
| `src/QuickER.Gui/Converters/NullToVisibilityConverter.cs` | `table:Converters` |
| `src/QuickER.Gui/MainWindow.DiagramList.cs` | `table:DiagramListWindow` |
| `src/QuickER.Gui/MainWindow.xaml` | `table:DatabaseObjectCard`・`table:DiagramListWindow`・`table:RelationshipLaneHitTest` |
| `src/QuickER.Gui/Program.cs` | `rule:program-single-instance-bypasses`・`rule:program-single-instance-uses` |
| `src/QuickER.Gui/Services` | `FormatRoundTrip/NameForms`・`Name/Entrances` |
| `src/QuickER.Gui/Services/AutoLayoutService.cs` | `DiagramEdit/Layout` |
| `src/QuickER.Gui/Services/CrashHandlingService.cs` | `OsBoundary/Lifecycle` |
| `src/QuickER.Gui/Services/CrashLogShutdownFailureReporter.cs` | `OsBoundary/Lifecycle` |
| `src/QuickER.Gui/Services/DbmlExporter.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/DbmlImporter.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/DbmlLiteral.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/DiagramExportService.cs` | `table:DdlEntrances` |
| `src/QuickER.Gui/Services/DocumentContentHash.cs` | `DocumentFile/Random`・`DocumentFile/Scenarios` |
| `src/QuickER.Gui/Services/ErDiagramDynamicTools.cs` | `DiagramEdit/ToolNameForms`・`DiagramEdit/Tools`・`Name/InputRefusals` |
| `src/QuickER.Gui/Services/ExportTextSanitizer.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/FeatureModuleShutdown.cs` | `OsBoundary/Lifecycle` |
| `src/QuickER.Gui/Services/IAppDialogService.cs` | `rule:dialog-owner-resolve-uses` |
| `src/QuickER.Gui/Services/LayoutGeometry.cs` | `DiagramEdit/Layout` |
| `src/QuickER.Gui/Services/MermaidExporter.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/MermaidImporter.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/NameReplacement.cs` | `table:NameReplacement` |
| `src/QuickER.Gui/Services/PostExitActions.cs` | `OsBoundary/Lifecycle`・`OsBoundary/PostExitExhaustive` |
| `src/QuickER.Gui/Services/RenameLeftovers.cs` | `table:NameReplacement` |
| `src/QuickER.Gui/Services/TableDefinitionDocumentExporter.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs` | `FormatRoundTrip/ExcelEdits`・`FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/TableDefinitionDocumentLayout.cs` | `FormatRoundTrip/ExcelEdits` |
| `src/QuickER.Gui/Services/TableDefinitionHtmlExporter.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/TableDefinitionMergePostProcessor.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Gui/Services/TreeLayout.cs` | `DiagramEdit/Layout` |
| `src/QuickER.Gui/Services/UpdateFeed.cs` | `OsBoundary/Lifecycle` |
| `src/QuickER.Gui/Services/UpdateService.cs` | `OsBoundary/Lifecycle` |
| `src/QuickER.Gui/UndoRedo` | `DiagramEdit/Undo`・`DiagramEdit/UndoOps` |
| `src/QuickER.Gui/ViewModels` | `DiagramEdit/Selection`・`DiagramEdit/UndoOps`・`Name/Entrances`・`Name/InputRefusals` |
| `src/QuickER.Gui/ViewModels/DatabaseObjectCard.cs` | `table:DatabaseObjectCard` |
| `src/QuickER.Gui/ViewModels/LanguageSwitchViewModel.cs` | `OsBoundary/Lifecycle` |
| `src/QuickER.Gui/ViewModels/MainViewModel.DiagramList.cs` | `table:DiagramList` |
| `src/QuickER.Gui/ViewModels/MainViewModel.ImportExport.cs` | `DocumentFile/Random`・`DocumentFile/Scenarios` |
| `src/QuickER.Gui/ViewModels/MainViewModel.cs` | `table:RelationshipLaneGeometry` |
| `src/QuickER.Gui/ViewModels/RelationshipListItem.cs` | `table:DiagramList` |
| `src/QuickER.Gui/ViewModels/RelationshipViewModel.cs` | `DiagramEdit/Undo`・`table:RelationshipLaneGeometry`・`table:RelationshipLaneHitTest` |
| `src/QuickER.Gui/ViewModels/ReplaceNamesDialogViewModel.cs` | `table:NameReplacement` |
| `src/QuickER.Mcp.Tools` | `DiagramEdit/ToolArgument`・`DiagramEdit/ToolNameForms`・`DiagramEdit/Tools`・`Name/Entrances`・`Name/InputRefusals`・`rule:mcp-tools-column-nullability-raw-reads` |
| `src/QuickER.Mcp.Tools/QueryToolEnglishFormatter.cs` | `table:QueryToolFormatter` |
| `src/QuickER.Mcp/ErDiagramToolCatalog.cs` | `DiagramEdit/ToolArgument`・`DiagramEdit/Tools` |
| `src/QuickER.Mcp/McpToolSet.cs` | `DiagramEdit/ToolArgument` |
| `src/QuickER.Mcp/ToolArgumentShape.cs` | `DiagramEdit/ToolArgument` |
| `src/QuickER.Mcp/ToolArguments.cs` | `DiagramEdit/ToolArgument`・`rule:tool-argument-parsing-owners` |
| `src/QuickER.Model` | `Dialect/DdlText`・`rule:model-dialect-lookups`・`rule:mutation-safe-mode-jump-guards` |
| `src/QuickER.Model/ConstraintNames.cs` | `SyncPlan/HistoryRows` |
| `src/QuickER.Model/DiagramNameDuplicates.cs` | `Name/Entrances` |
| `src/QuickER.Model/ForeignKeyReferentialAction.cs` | `table:ForeignKeyReferentialActions` |
| `src/QuickER.Model/Relationship.cs` | `rule:tool-argument-parsing-owners`・`table:RelationshipSameForeignKey` |
| `src/QuickER.Model/RelationshipSelectionNames.cs` | `DiagramEdit/ToolNameForms`・`DiagramEdit/Tools` |
| `src/QuickER.Model/RelationshipType.cs` | `rule:tool-argument-parsing-owners` |
| `src/QuickER.Model/SchemaNames.cs` | `Name/Entrances` |
| `src/QuickER.Platform/AtomicFile.cs` | `OsBoundary/AtomicFile` |
| `src/QuickER.Platform/BatchShimProcessGuard.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.Platform/ExternalLauncher.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.Platform/PathContainment.cs` | `OsBoundary/Containment`・`OsBoundary/PathEntrances` |
| `src/QuickER.Platform/PathExecutableResolver.cs` | `OsBoundary/ProcessLaunch` |
| `src/QuickER.Platform/PathSegments.cs` | `OsBoundary/PathEntrances`・`OsBoundary/Segments` |
| `src/QuickER.Platform/UrlPolicy.cs` | `Ai/MarkdownRender`・`OsBoundary/ProcessLaunch` |
| `src/QuickER.Provider` | `Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/ImportWarnings`・`Dialect/Types`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sync-assessment-rule-callers`・`rule:sync-auxiliary-name-prefix-copies`・`rule:sync-exclusions-inside-stable-loop`・`rule:sync-plan-mark-owners`・`rule:sync-post-sync-schema-single-source` |
| `src/QuickER.Provider.MySql` | `Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`SyncPlan/ColumnChanges`・`SyncPlan/Fuzz`・`SyncPlan/LossMatrix`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sync-auxiliary-name-prefix-copies` |
| `src/QuickER.Provider.MySql/MySqlCSharpTypeMapper.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.MySql/MySqlDatabaseObjectReader.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.MySql/MySqlSchemaImporter.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses` |
| `src/QuickER.Provider.MySql/MySqlSchemaSyncExecutor.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks` |
| `src/QuickER.Provider.MySql/MySqlTypeNotation.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.Oracle` | `Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`SyncPlan/ColumnChanges`・`SyncPlan/Fuzz`・`SyncPlan/LossMatrix`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sync-auxiliary-name-prefix-copies` |
| `src/QuickER.Provider.Oracle/OracleCSharpTypeMapper.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.Oracle/OracleDatabaseObjectReader.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.Oracle/OracleSchemaImporter.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses` |
| `src/QuickER.Provider.Oracle/OracleSchemaSyncExecutor.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks` |
| `src/QuickER.Provider.Oracle/OracleTypeNotation.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.PostgreSql` | `Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`SyncPlan/Fuzz`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sync-auxiliary-name-prefix-copies` |
| `src/QuickER.Provider.PostgreSql/PostgreSqlCSharpTypeMapper.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.PostgreSql/PostgreSqlDatabaseObjectReader.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.PostgreSql/PostgreSqlSchemaImporter.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses` |
| `src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:schema-sync-rollback-helper-uses` |
| `src/QuickER.Provider.PostgreSql/PostgreSqlTypeNotation.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.SqlServer` | `Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`GeneratedRuntime/ParityValuesSqlServer`・`Name/DdlRoundTrip`・`SyncPlan/Fuzz`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sync-auxiliary-name-prefix-copies` |
| `src/QuickER.Provider.SqlServer/SqlServerCSharpTypeMapper.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.SqlServer/SqlServerDatabaseObjectReader.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.SqlServer/SqlServerSchemaImporter.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses` |
| `src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:schema-sync-rollback-helper-uses` |
| `src/QuickER.Provider.SqlServer/SqlServerTypeNotation.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.Sqlite` | `Dialect/BlankNames`・`Dialect/DdlText`・`Dialect/Identifiers`・`Dialect/Types`・`Dialect/TypesRealDb`・`Name/DdlRoundTrip`・`Name/Entrances`・`SyncPlan/Fuzz`・`rule:database-objects-not-read`・`rule:logical-constraint-reads`・`rule:mutation-safe-mode-jump-guards`・`rule:provider-column-nullability-raw-reads`・`rule:sync-auxiliary-name-prefix-copies` |
| `src/QuickER.Provider.Sqlite/SqliteCSharpTypeMapper.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider.Sqlite/SqliteFileConnections.cs` | `rule:sqlite-file-connection-attach-limit`・`rule:sqlite-file-connection-pooling-off` |
| `src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`table:DatabaseObjectImport` |
| `src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs` | `rule:schema-command-bypasses`・`rule:schema-command-helper-uses`・`rule:schema-sync-raw-rollbacks`・`rule:schema-sync-rollback-helper-uses` |
| `src/QuickER.Provider.Sqlite/SqliteTypeAlias.cs` | `CodegenConfig/ColumnRoles` |
| `src/QuickER.Provider/CanonicalTypeToken.cs` | `table:FreshContextStatics` |
| `src/QuickER.Provider/ConstraintRestoreScriptFile.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/DatabaseObjectCollector.cs` | `table:DatabaseObjectImport` |
| `src/QuickER.Provider/DatabaseObjectText.cs` | `table:DatabaseObjectCard` |
| `src/QuickER.Provider/DdlGeneratorBase.cs` | `Name/DdlRoundTrip` |
| `src/QuickER.Provider/DdlScriptFile.cs` | `table:DdlEntrances` |
| `src/QuickER.Provider/DiagramCodeGenerator.cs` | `CodegenConfig/Cases`・`CodegenConfig/ColumnRoles`・`CodegenConfig/Errors`・`CodegenConfig/Success` |
| `src/QuickER.Provider/DiagramDialectSwitch.cs` | `table:DdlEntrances` |
| `src/QuickER.Provider/DiagramMergeReconciler.cs` | `FormatRoundTrip/Merge`・`FormatRoundTrip/MergeOwnership`・`FormatRoundTrip/Omissions`・`FormatRoundTrip/RoundTrip`・`FormatRoundTrip/Rules` |
| `src/QuickER.Provider/NameMatching.cs` | `rule:sync-name-comparison-tokens` |
| `src/QuickER.Provider/SchemaDiffService.cs` | `Name/DdlRoundTrip`・`SyncPlan/CapabilityNet`・`SyncPlan/Fuzz`・`SyncPlan/HistoryRows`・`SyncPlan/ShapeRows`・`rule:sync-name-comparison-tokens`・`table:SyncPlanExpectations` |
| `src/QuickER.Provider/SchemaTableEntry.cs` | `table:FreshContextStatics` |
| `src/QuickER.Provider/SqlNameDuplicates.cs` | `Name/Entrances` |
| `src/QuickER.Provider/SqlNameText.cs` | `Name/DdlRoundTrip`・`rule:sql-name-text-name-sources` |
| `src/QuickER.Provider/SqlTypeText.cs` | `Dialect/TypesRealDb`・`table:FreshContextStatics` |
| `src/QuickER.Provider/Sync` | `SyncPlan/CapabilityNet`・`SyncPlan/ColumnChanges`・`SyncPlan/Fuzz`・`SyncPlan/LossMatrix`・`SyncPlan/ShapeRows`・`rule:sync-live-schema-single-source`・`rule:sync-name-comparison-tokens`・`rule:sync-selected-foreign-key-names`・`rule:sync-type-deciding-column-copies`・`table:SyncPlanExpectations` |
| `src/QuickER.Provider/Sync/Assessment` | `rule:sync-assessment-builds-warnings-only` |
| `src/QuickER.Provider/Sync/Restore/ConstraintMatching.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/Sync/Restore/ConstraintRestorePlans.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/Sync/Restore/DetachedConstraintNotice.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/Sync/Restore/MissingConstraintTracker.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/Sync/Restore/PlannedConstraintChanges.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/Sync/Restore/SchemaConstraint.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/Sync/Scheduling` | `rule:sync-scheduling-builds-steps-only` |
| `src/QuickER.Provider/Sync/State/ConstraintState.cs` | `rule:sync-assessment-builds-warnings-only` |
| `src/QuickER.Provider/Sync/StepPlanner.cs` | `rule:sync-assessment-builds-warnings-only` |
| `src/QuickER.Provider/Sync/TableRebuilds` | `rule:sync-scheduling-builds-steps-only` |
| `src/QuickER.Provider/SyncDialectCapabilities.cs` | `SyncPlan/CapabilityNet`・`SyncPlan/Fuzz`・`rule:sync-capabilities-initializers` |
| `src/QuickER.Provider/SyncPlan.cs` | `SyncPlan/CapabilityNet`・`SyncPlan/Fuzz`・`table:SyncPlanExpectations` |
| `src/QuickER.Provider/SyncPlanContext.cs` | `SyncPlan/CapabilityNet`・`SyncPlan/Fuzz`・`SyncPlan/ShapeRows`・`rule:sync-live-schema-single-source`・`rule:sync-name-comparison-tokens`・`rule:sync-selected-foreign-key-names`・`rule:sync-type-deciding-column-copies`・`table:SyncPlanExpectations` |
| `src/QuickER.Provider/SyncPlanner.cs` | `SyncPlan/CapabilityNet`・`SyncPlan/Fuzz`・`SyncPlan/ShapeRows`・`rule:sync-live-schema-single-source`・`rule:sync-name-comparison-tokens`・`rule:sync-selected-foreign-key-names`・`rule:sync-type-deciding-column-copies`・`table:SyncPlanExpectations` |
| `src/QuickER.Provider/SyncScriptBuilderBase.cs` | `SyncPlan/Fuzz` |
| `src/QuickER.Provider/SyncScriptBuilderHelper.cs` | `SyncPlan/Fuzz` |
| `src/QuickER.Provider/SyncScriptFile.cs` | `Ai/DbImportSync` |
| `src/QuickER.Provider/TableRebuildAttributeDetector.cs` | `table:FreshContextStatics` |
| `src/QuickER.Provider/UniqueConstraintNaming.cs` | `rule:sync-name-comparison-tokens` |
| `src/QuickER.Runtime` | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/EditModelAccepts`・`GeneratedRuntime/EditModelAwayTouches`・`GeneratedRuntime/EditModelAways`・`GeneratedRuntime/EditModelMoves`・`GeneratedRuntime/EditModelOps`・`GeneratedRuntime/EditModelOrigins`・`GeneratedRuntime/EditModelPlaces`・`GeneratedRuntime/EditModelRowIdentity`・`GeneratedRuntime/ForeignKeyFill`・`GeneratedRuntime/GraphSaveOrder`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParityOutcomes`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/ParityValuesSqlServer`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:ConnectivityFailure`・`table:DatabaseConnectivity`・`table:DatabaseStatement`・`table:DecimalRanges`・`table:EditModelRepositoryCheck`・`table:EditModelScenarios`・`table:GraphSaveSqlServerOrder`・`table:JsonRoundTrips`・`table:NamedQueryRawSql`・`table:RawSqlBinding`・`table:RawSqlCommand`・`table:SqliteStoredText`・`table:SyncKeyPaging`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid`・`table:ValueConversionGrid`・`table:ValueObjectScenarios` |
| `src/QuickER.Runtime.AspNetCore` | `GeneratedRuntime/Parity`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`rule:runtime-row-equality-lookups`・`table:GraphSaveSqlServerOrder`・`table:UserTriggerSqlServerGrid` |
| `src/QuickER.Runtime.EntityFrameworkCore` | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/ParityValuesSqlServer`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:DatabaseStatement`・`table:GraphSaveSqlServerOrder`・`table:HeldBackOwnership`・`table:NamedQueryRawSql`・`table:PostgreSqlQueryParameters`・`table:RawSqlBinding`・`table:SqlServerQueryParameters`・`table:SqlServerTriggerCommands`・`table:SqliteColumnEdge`・`table:SqliteStoredText`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid` |
| `src/QuickER.Runtime.InMemory` | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/ForeignKeyFill`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:TranslatorParityPredicates` |
| `src/QuickER.Runtime.SqlServer` | `Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/ParitySqlServerSaves`・`GeneratedRuntime/ParityValuesSqlServer`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:DatabaseStatement`・`table:GraphSaveSqlServerOrder`・`table:NamedQueryRawSql`・`table:RawSqlBinding`・`table:SqlServerCodePageText`・`table:SqlServerTextParameter`・`table:TranslatorParityPredicates`・`table:UserTriggerSqlServerGrid` |
| `src/QuickER.Runtime.Sqlite` | `CodegenConfig/FixedNames`・`Dsl/MySql`・`Dsl/Oracle`・`Dsl/PostgreSql`・`Dsl/SqlServer`・`Dsl/SqliteMySql`・`GeneratedRuntime/ColumnTypeRole`・`GeneratedRuntime/ConditionRewrites`・`GeneratedRuntime/Parity`・`GeneratedRuntime/ParityOutcomes`・`GeneratedRuntime/ParityValues`・`GeneratedRuntime/SaveHookAddedRows`・`GeneratedRuntime/SaveHookMoves`・`GeneratedRuntime/SaveHookUnmarks`・`GeneratedRuntime/TranslatorParityBindings`・`rule:runtime-row-equality-lookups`・`table:NamedQueryRawSql`・`table:RawSqlBinding`・`table:SqliteBinaryStream`・`table:SqliteColumnEdge`・`table:SqliteStoredText`・`table:SyncEngineFixed`・`table:SyncTriggerGuard`・`table:TranslatorParityPredicates` |
| `src/QuickER.Runtime.Sync` | `SyncModel/Config`・`SyncModel/Outcomes`・`SyncModel/Random`・`rule:runtime-row-equality-lookups`・`table:SyncEngineFixed`・`table:SyncKeyPaging`・`table:SyncTriggerGuard`・`table:SyncTriggerRecording` |
| `src/QuickER.Settings` | `DocumentFile/Settings` |

## 守りの一覧

範囲を持つ守り（エンジンの部分・単体の表・範囲を絞った規則）。

### `Dsl/SqliteMySql`

- 名前：簡易 DSL の条件の総当たり（SQLite の 3 実装先・MySQL のインメモリ）
- テストのソース：`tests/QuickER.Tests/TestSupport/DslFuzz.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzDimensions.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzGenerator.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzKnownFailures.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzUnits.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzExecution.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzRunner.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslConditionFuzzTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Queries`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`

### `Name/Entrances`

- 名前：名前の総当たり（GUI・ツール・取込・クエリ定義・C# 生成・DDL と差分の入口）
- テストのソース：`tests/QuickER.Tests/TestSupport/NameFuzz.cs`・`tests/QuickER.Tests/TestSupport/NameFuzzDimensions.cs`・`tests/QuickER.Tests/TestSupport/NameFuzzKnownFailures.cs`・`tests/QuickER.Tests/CodeGen.CSharp/NameIdentityGenerationFuzzTests.cs`・`tests/QuickER.Tests/CodeGen.UI/NameIdentityQueryDialogFuzzTests.cs`・`tests/QuickER.Tests/Gui/Services/NameIdentityImportFuzzTests.cs`・`tests/QuickER.Tests/Gui/ViewModels/NameIdentityViewModelFuzzTests.cs`・`tests/QuickER.Tests/Mcp.Tools/NameIdentityToolFuzzTests.cs`・`tests/QuickER.Tests/Provider.Sqlite/NameIdentitySqliteImportFuzzTests.cs`・`tests/QuickER.Tests/Provider/NameIdentityDdlFuzzTests.cs`
- 範囲：`src/QuickER.Model/SchemaNames.cs`・`src/QuickER.Model/DiagramNameDuplicates.cs`・`src/QuickER.Provider/SqlNameDuplicates.cs`・`src/QuickER.Mcp.Tools`・`src/QuickER.Gui/ViewModels`・`src/QuickER.Gui/Services`・`src/QuickER.CodeGen.UI`・`src/QuickER.CodeGen.CSharp`・`src/QuickER.Provider.Sqlite`

### `Name/InputRefusals`

- 名前：名前を入力する入口 × 断る理由の総当たり（画面の欄・置換・内蔵チャットと MCP のツール。取り込んだ使えない名前を持つ図の編集を止めないことも）
- テストのソース：`tests/QuickER.Tests/TestSupport/NameInputEntrances.cs`・`tests/QuickER.Tests/TestSupport/NameInputEntranceDimensions.cs`・`tests/QuickER.Tests/Gui/ViewModels/NameInputEntranceTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/NameInputRules.cs`・`src/QuickER.CodeGen.CSharp/NameInputMessages.cs`・`src/QuickER.CodeGen.CSharp/ToolNameInputs.cs`・`src/QuickER.Gui/ViewModels`・`src/QuickER.Gui/Services/ErDiagramDynamicTools.cs`・`src/QuickER.Mcp.Tools`

### `DiagramEdit/ToolArgument`

- 名前：ツールの引数の形の総当たり（MCP・内蔵チャット・コード生成・モック生成の会話と提出）
- テストのソース：`tests/QuickER.Tests/TestSupport/ToolArgumentFuzz.cs`・`tests/QuickER.Tests/TestSupport/ToolArgumentFuzzDimensions.cs`・`tests/QuickER.Tests/TestSupport/ToolArgumentFuzzSeed.cs`・`tests/QuickER.Tests/TestSupport/ToolArgumentShapeFuzzKnownFailures.cs`・`tests/QuickER.Tests/TestSupport/ToolArgumentShapeFuzzRunner.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolArgumentShapeFuzzTests.cs`・`tests/QuickER.Tests/AI.Chat/ChatToolArgumentShapeFuzzTests.cs`・`tests/QuickER.Tests/Cli/CodeGenToolArgumentShapeFuzzTests.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockToolArgumentShapeFuzzTests.cs`・`tests/QuickER.Tests/AI.Mock/MockEmitToolArgumentShapeFuzzTests.cs`
- 範囲：`src/QuickER.Mcp/ToolArgumentShape.cs`・`src/QuickER.Mcp/ToolArguments.cs`・`src/QuickER.Mcp/McpToolSet.cs`・`src/QuickER.Mcp/ErDiagramToolCatalog.cs`・`src/QuickER.Mcp.Tools`・`src/QuickER.AI.Chat/ErDiagramHostChatAdapter.cs`・`src/QuickER.Cli/CodeGenToolSet.cs`・`src/QuickER.AI.Mock/MockFolderDesignTools.cs`・`src/QuickER.AI.Mock/MockFolderDesignSession.cs`・`src/QuickER.AI.Mock/MockProjectEmitTools.cs`・`src/QuickER.AI.Mock/ApiKeyMockProjectAgent.cs`

### `DiagramEdit/Undo`

- 名前：リレーションの種別変更の Undo（全組合せ）
- テストのソース：`tests/QuickER.Tests/Gui/UndoRedo/RelationshipTypeChangeDimensions.cs`・`tests/QuickER.Tests/Gui/UndoRedo/TrackedPropertyUndoExhaustiveTests.cs`・`tests/QuickER.Tests/Gui/UndoRedo/UndoKnownFailures.cs`
- 範囲：`src/QuickER.Gui/ViewModels/RelationshipViewModel.cs`・`src/QuickER.Gui/UndoRedo`

### `Dialect/Types`

- 名前：方言の型の表（解析・書き出しの境界・正規化・マッパー・方言切替・型トークン・型の表記の安全性）
- テストのソース：`tests/QuickER.Tests/Provider/DialectTypeAdapters.cs`・`tests/QuickER.Tests/Provider/DialectTypeCase.cs`・`tests/QuickER.Tests/Provider/DialectTypeRunner.cs`・`tests/QuickER.Tests/Provider/DialectTypeRows.cs`・`tests/QuickER.Tests/Provider/DialectTypeDimensions.cs`・`tests/QuickER.Tests/Provider/DialectTypeMultiTarget.cs`・`tests/QuickER.Tests/Provider/DialectTypeTableTests.cs`
- 範囲：`src/QuickER.Provider`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.Sqlite`

### `Dialect/Identifiers`

- 名前：方言の識別子の表（クォート・分割・エスケープ・動的 SQL 用のクォート・生成ランタイムの引用・スキーマ修飾名の分け方）
- テストのソース：`tests/QuickER.Tests/Provider/DialectDdlAdapters.cs`・`tests/QuickER.Tests/Provider/DialectIdentifierCase.cs`・`tests/QuickER.Tests/Provider/DialectIdentifierRows.cs`・`tests/QuickER.Tests/Provider/DialectIdentifierDimensions.cs`・`tests/QuickER.Tests/Provider/DialectIdentifierTableTests.cs`
- 範囲：`src/QuickER.Dialects`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.Sqlite`

### `Dialect/DdlText`

- 名前：方言の DDL の表（DDL・同期スクリプトの文の形・識別子・制約名・注記・扱い・固定文の英語・カルチャ）
- テストのソース：`tests/QuickER.Tests/Provider/DialectDdlAdapters.cs`・`tests/QuickER.Tests/Provider/DialectDdlCase.cs`・`tests/QuickER.Tests/Provider/DialectDdlReader.cs`・`tests/QuickER.Tests/Provider/DialectDdlRunner.cs`・`tests/QuickER.Tests/Provider/DialectDdlRows.cs`・`tests/QuickER.Tests/Provider/DialectDdlDimensions.cs`・`tests/QuickER.Tests/Provider/DialectDdlTableTests.cs`
- 範囲：`src/QuickER.Provider`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.Sqlite`・`src/QuickER.Model`

### `Dialect/ImportWarnings`

- 名前：取込警告の表（全種別の文言を英日で整形できる・見出しは件数を含む）
- テストのソース：`tests/QuickER.Tests/Provider/DialectImportWarningRows.cs`・`tests/QuickER.Tests/Provider/DialectImportWarningDimensions.cs`・`tests/QuickER.Tests/Provider/DialectImportWarningTableTests.cs`
- 範囲：`src/QuickER.Provider`

### `CodegenConfig/Errors`

- 名前：生成の構成の網羅の配列（全組。生成時エラーの組を含め、診断の予測を照合する）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenConfigDimensions.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRow.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenSuccessDomain.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/ShapeDiagram.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenEntrances.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRunner.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenMatrixTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp`・`src/QuickER.CodeGen.UI`・`src/QuickER.Provider/DiagramCodeGenerator.cs`・`src/QuickER.Cli/GenerationExecutor.cs`・`src/QuickER.Cli/GenerationConfigLoader.cs`・`src/QuickER.Cli/CodeGenToolSet.cs`

### `CodegenConfig/Success`

- 名前：生成の構成の網羅の配列（生成が通る構成。コンパイル・意味・探針・関係を数える）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenConfigDimensions.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRow.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenSuccessDomain.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/ShapeDiagram.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenEntrances.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRunner.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenMatrixTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp`・`src/QuickER.CodeGen.UI`・`src/QuickER.Provider/DiagramCodeGenerator.cs`・`src/QuickER.Cli/GenerationExecutor.cs`・`src/QuickER.Cli/GenerationConfigLoader.cs`・`src/QuickER.Cli/CodeGenToolSet.cs`

### `CodegenConfig/Cases`

- 名前：生成の構成の決まった行（元のテストの図・オプション・期待）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenConfigDimensions.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRow.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenSuccessDomain.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/ShapeDiagram.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenEntrances.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRunner.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenCases.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenCaseTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp`・`src/QuickER.CodeGen.UI`・`src/QuickER.Provider/DiagramCodeGenerator.cs`・`src/QuickER.Cli/GenerationExecutor.cs`・`src/QuickER.Cli/GenerationConfigLoader.cs`・`src/QuickER.Cli/CodeGenToolSet.cs`

### `CodegenConfig/ColumnRoles`

- 名前：列の型 × 列の役割の総当たり（断る組・コンパイル・図の方言のプロバイダでの EF Core のモデル・同期のキーのテキスト形の往復）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/ColumnRoles`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRunner.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/DiagnosticMatcher.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/ExecCheck.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/Probes.cs`
- 範囲：`src/QuickER.CodeGen.CSharp`・`src/QuickER.Provider/DiagramCodeGenerator.cs`・`src/QuickER.Provider.SqlServer/SqlServerCSharpTypeMapper.cs`・`src/QuickER.Provider.SqlServer/SqlServerTypeNotation.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlCSharpTypeMapper.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlTypeNotation.cs`・`src/QuickER.Provider.MySql/MySqlCSharpTypeMapper.cs`・`src/QuickER.Provider.MySql/MySqlTypeNotation.cs`・`src/QuickER.Provider.Oracle/OracleCSharpTypeMapper.cs`・`src/QuickER.Provider.Oracle/OracleTypeNotation.cs`・`src/QuickER.Provider.Sqlite/SqliteCSharpTypeMapper.cs`・`src/QuickER.Provider.Sqlite/SqliteTypeAlias.cs`

### `CodegenConfig/FixedNames`

- 名前：生成コードが使う名前 × 図の中の出どころの総当たり（断る組・警告 0 のコンパイル・rowid の別名の名前の列の blob の読み書き）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/FixedNames`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CodegenRunner.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/Judges/DiagnosticMatcher.cs`
- 範囲：`src/QuickER.CodeGen.CSharp`・`src/QuickER.Dialects/PortableNameLimits.cs`・`src/QuickER.Runtime.Sqlite`

### `DiagramEdit/Tools`

- 名前：ER 図のツールの決定的な行（両ホスト）
- テストのソース：`tests/QuickER.Tests/Mcp.Tools/ToolScenario.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolScenarioDimensions.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolScenarioRows.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolScenarioTests.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolAnswerReader.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolAppliedArguments.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolRoundTripKnownFailures.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolRoundTripRefusals.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolRoundTripRows.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolRoundTripSettledLosses.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolRoundTripTests.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolSchemaProjection.cs`・`tests/QuickER.Tests/TestSupport/TwoHostToolHarness.cs`
- 範囲：`src/QuickER.Gui/Services/ErDiagramDynamicTools.cs`・`src/QuickER.Mcp/ErDiagramToolCatalog.cs`・`src/QuickER.Mcp.Tools`・`src/QuickER.AI.Chat/ErDiagramHostChatAdapter.cs`・`src/QuickER.Model/RelationshipSelectionNames.cs`

### `DiagramEdit/ToolNameForms`

- 名前：ツールがリレーションを名指しする名前の総当たり（2 本の線の種類 × 保存名の形 × 向き × 名前を受けるツール・両ホスト）
- テストのソース：`tests/QuickER.Tests/Mcp.Tools/ToolNameFormGrid.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolNameFormGridNotGenerated.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolNameFormKnownFailures.cs`・`tests/QuickER.Tests/Mcp.Tools/ToolNameFormTests.cs`・`tests/QuickER.Tests/TestSupport/NameForms.cs`
- 範囲：`src/QuickER.Model/RelationshipSelectionNames.cs`・`src/QuickER.Gui/Services/ErDiagramDynamicTools.cs`・`src/QuickER.Mcp.Tools`

### `Dialect/BlankNames`

- 名前：空の名前の総当たり（5 方言 × 名前を持つ物 × 名前の形 × DDL と同期の入口 × ほかの制約の付け直し）
- テストのソース：`tests/QuickER.Tests/Provider/BlankNameGrid.cs`・`tests/QuickER.Tests/Provider/BlankNameGrid.Cases.cs`・`tests/QuickER.Tests/Provider/BlankNameKnownFailures.cs`・`tests/QuickER.Tests/Provider/BlankNameTests.cs`・`tests/QuickER.Tests/TestSupport/NameForms.cs`
- 範囲：`src/QuickER.Provider`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.Sqlite`

### `DiagramEdit/UndoOps`

- 名前：VM の操作の往復の行（入口 × 積む履歴の型・並びまで戻る）
- テストのソース：`tests/QuickER.Tests/Gui/UndoRedo/UndoOperation.cs`・`tests/QuickER.Tests/Gui/UndoRedo/UndoOperationDimensions.cs`・`tests/QuickER.Tests/Gui/UndoRedo/UndoOperationRows.cs`・`tests/QuickER.Tests/Gui/UndoRedo/UndoOperationTests.cs`・`tests/QuickER.Tests/Gui/UndoRedo/SelectionInvariant.cs`
- 範囲：`src/QuickER.Gui/UndoRedo`・`src/QuickER.Gui/ViewModels`

### `DiagramEdit/Selection`

- 名前：選択の不変条件の行（外れ得るもの × 外れ方）
- テストのソース：`tests/QuickER.Tests/Gui/UndoRedo/SelectionInvariant.cs`・`tests/QuickER.Tests/Gui/UndoRedo/SelectionInvariantDimensions.cs`・`tests/QuickER.Tests/Gui/UndoRedo/SelectionInvariantRows.cs`・`tests/QuickER.Tests/Gui/UndoRedo/SelectionInvariantScenario.cs`・`tests/QuickER.Tests/Gui/UndoRedo/SelectionInvariantTests.cs`
- 範囲：`src/QuickER.Gui/ViewModels`

### `DiagramEdit/Layout`

- 名前：自動整列の全組の共通の性質と行の指標（図の形 × 整列の種類）
- テストのソース：`tests/QuickER.Tests/Gui/Services/AutoLayoutScenario.cs`・`tests/QuickER.Tests/Gui/Services/AutoLayoutScenarioRows.cs`・`tests/QuickER.Tests/Gui/Services/AutoLayoutScenarioTests.cs`・`tests/QuickER.Tests/Gui/Services/AutoLayoutDimensions.cs`
- 範囲：`src/QuickER.Gui/Services/AutoLayoutService.cs`・`src/QuickER.Gui/Services/TreeLayout.cs`・`src/QuickER.Gui/Services/LayoutGeometry.cs`

### `DiagramEdit/CanvasInput`

- 名前：キャンバスの入力の列の状態機械（本物の MainWindow へキー・マウスの手の列を流し、各手の後に不変条件を表明する。Space の押下の次元表と左ボタンの押下の次元表）
- テストのソース：`tests/QuickER.Tests/Gui/Behaviors/CanvasInputDimensions.cs`・`tests/QuickER.Tests/Gui/Behaviors/CanvasInputGenerator.cs`・`tests/QuickER.Tests/Gui/Behaviors/CanvasInputHarness.cs`・`tests/QuickER.Tests/Gui/Behaviors/CanvasInputKnownFailures.cs`・`tests/QuickER.Tests/Gui/Behaviors/CanvasInputRows.cs`・`tests/QuickER.Tests/Gui/Behaviors/CanvasInputSteps.cs`・`tests/QuickER.Tests/Gui/Behaviors/CanvasInputTests.cs`
- 範囲：`src/QuickER.Gui/Behaviors/BehaviorInput.cs`・`src/QuickER.Gui/Behaviors/CanvasViewportBehavior.cs`・`src/QuickER.Gui/Behaviors/DataGridRowReorderBehavior.cs`・`src/QuickER.Gui/Behaviors/DragBehavior.cs`・`src/QuickER.Gui/Behaviors/RubberBandBehavior.cs`・`src/QuickER.Gui/Behaviors/VisualAncestors.cs`

### `DocumentFile/Scenarios`

- 名前：文書の状態機械の決まった形のシナリオ（元の単発のテストの手の列）
- テストのソース：`tests/QuickER.Tests/Gui/ViewModels/DocumentFileDimensions.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileGenerator.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileHarness.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileInvariants.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileModel.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileOps.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileProbe.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileRunner.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.Document.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.ExternalChange.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.HashRace.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.OverwriteGuard.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileTests.cs`
- 範囲：`src/QuickER.Gui/ViewModels/MainViewModel.ImportExport.cs`・`src/QuickER.Gui/Services/DocumentContentHash.cs`・`src/QuickER.Document/JsonStorageService.cs`

### `DocumentFile/Random`

- 名前：文書の状態機械の乱数の手の列（種ごとの手の列を VM と参照モデルで流す）
- テストのソース：`tests/QuickER.Tests/Gui/ViewModels/DocumentFileDimensions.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileGenerator.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileHarness.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileInvariants.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileModel.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileOps.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileProbe.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileRunner.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.Document.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.ExternalChange.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.HashRace.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileScenarios.OverwriteGuard.cs`・`tests/QuickER.Tests/Gui/ViewModels/DocumentFileTests.cs`
- 範囲：`src/QuickER.Gui/ViewModels/MainViewModel.ImportExport.cs`・`src/QuickER.Gui/Services/DocumentContentHash.cs`・`src/QuickER.Document/JsonStorageService.cs`

### `DocumentFile/Format`

- 名前：図ファイルの形式の表（段 × 結果の種類）
- テストのソース：`tests/QuickER.Tests/Document/DocumentFormatDimensions.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.AtomicSave.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.DatabaseObjects.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.IdIntegrity.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.NullAndOmitted.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.Persistence.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.RequiredText.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.RoundTrip.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.TargetDbms.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.TryLoadClassification.cs`・`tests/QuickER.Tests/Document/DocumentFormatRows.Version.cs`・`tests/QuickER.Tests/Document/DocumentFormatTests.cs`
- 範囲：`src/QuickER.Document`

### `DocumentFile/Settings`

- 名前：設定 JSON ストアの操作列の表（手 × 手の前のファイルの状態）
- テストのソース：`tests/QuickER.Tests/Settings/SettingsStoreDimensions.cs`・`tests/QuickER.Tests/Settings/SettingsStoreRows.cs`・`tests/QuickER.Tests/Settings/SettingsStoreRows.NullAndCase.cs`・`tests/QuickER.Tests/Settings/SettingsStoreRows.Recovery.cs`・`tests/QuickER.Tests/Settings/SettingsStoreRows.Unavailable.cs`・`tests/QuickER.Tests/Settings/SettingsStoreRows.UnknownKeys.cs`・`tests/QuickER.Tests/Settings/SettingsStoreTests.cs`
- 範囲：`src/QuickER.Settings`

### `FormatRoundTrip/RoundTrip`

- 名前：形の行 × 形式の往復・告知・注入・マージの共通の表明とカルチャの代表の形
- テストのソース：`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatAdapters.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatFacet.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatSchemaProjection.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripRunner.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripCaseTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripDimensions.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatShapeRows.cs`
- 範囲：`src/QuickER.Gui/Services/DbmlExporter.cs`・`src/QuickER.Gui/Services/DbmlImporter.cs`・`src/QuickER.Gui/Services/DbmlLiteral.cs`・`src/QuickER.Gui/Services/MermaidExporter.cs`・`src/QuickER.Gui/Services/MermaidImporter.cs`・`src/QuickER.Gui/Services/ExportTextSanitizer.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs`・`src/QuickER.Gui/Services/TableDefinitionHtmlExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionMergePostProcessor.cs`・`src/QuickER.CodeReverse.CSharp`・`src/QuickER.Provider/DiagramMergeReconciler.cs`

### `FormatRoundTrip/Omissions`

- 名前：告知する形式 × 告知の種類（形の行のケースで告知された種類）
- テストのソース：`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatAdapters.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatFacet.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatSchemaProjection.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripRunner.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripCaseTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripDimensions.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatShapeRows.cs`
- 範囲：`src/QuickER.Gui/Services/DbmlExporter.cs`・`src/QuickER.Gui/Services/DbmlImporter.cs`・`src/QuickER.Gui/Services/DbmlLiteral.cs`・`src/QuickER.Gui/Services/MermaidExporter.cs`・`src/QuickER.Gui/Services/MermaidImporter.cs`・`src/QuickER.Gui/Services/ExportTextSanitizer.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs`・`src/QuickER.Gui/Services/TableDefinitionHtmlExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionMergePostProcessor.cs`・`src/QuickER.CodeReverse.CSharp`・`src/QuickER.Provider/DiagramMergeReconciler.cs`

### `FormatRoundTrip/Rules`

- 名前：形式の規則の行（取込の受理・拒否・警告と不動点）
- テストのソース：`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatAdapters.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatFacet.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatSchemaProjection.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripRunner.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripCaseTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripDimensions.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRuleRows.cs`
- 範囲：`src/QuickER.Gui/Services/DbmlExporter.cs`・`src/QuickER.Gui/Services/DbmlImporter.cs`・`src/QuickER.Gui/Services/DbmlLiteral.cs`・`src/QuickER.Gui/Services/MermaidExporter.cs`・`src/QuickER.Gui/Services/MermaidImporter.cs`・`src/QuickER.Gui/Services/ExportTextSanitizer.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs`・`src/QuickER.Gui/Services/TableDefinitionHtmlExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionMergePostProcessor.cs`・`src/QuickER.CodeReverse.CSharp`・`src/QuickER.Provider/DiagramMergeReconciler.cs`

### `FormatRoundTrip/Merge`

- 名前：マージの行（現在の図と取込の図 → マージ後の図・Id の引き継ぎ・クエリ）と、形の行のマージで戻る面の表明
- テストのソース：`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatAdapters.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatFacet.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatSchemaProjection.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripRunner.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripCaseTests.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatRoundTripDimensions.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatMerge.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatMergeRows.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatSameDatabase.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatSameDatabaseRows.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatSameDatabaseTests.cs`
- 範囲：`src/QuickER.Gui/Services/DbmlExporter.cs`・`src/QuickER.Gui/Services/DbmlImporter.cs`・`src/QuickER.Gui/Services/DbmlLiteral.cs`・`src/QuickER.Gui/Services/MermaidExporter.cs`・`src/QuickER.Gui/Services/MermaidImporter.cs`・`src/QuickER.Gui/Services/ExportTextSanitizer.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs`・`src/QuickER.Gui/Services/TableDefinitionHtmlExporter.cs`・`src/QuickER.Gui/Services/TableDefinitionMergePostProcessor.cs`・`src/QuickER.CodeReverse.CSharp`・`src/QuickER.Provider/DiagramMergeReconciler.cs`

### `FormatRoundTrip/MergeOwnership`

- 名前：取り直しの総当たり（図が持つ値の面 × 5 方言 × 隣の外部キー・列・表の形 × 列の対応の無い線の本数）と、図の型の公開プロパティの持ち主の宣言
- テストのソース：`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/MergeOwnershipDimensions.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/MergeOwnershipDeclarations.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/MergeOwnershipGrid.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/MergeOwnershipKnownFailures.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/MergeOwnershipTests.cs`
- 範囲：`src/QuickER.Provider/DiagramMergeReconciler.cs`

### `FormatRoundTrip/NameForms`

- 名前：名前の形の往復の総当たり（形式と図のファイル × 名前を持つ物 × 名前の形）
- テストのソース：`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatNameFormGrid.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatNameFormKnownFailures.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/FormatNameFormTests.cs`・`tests/QuickER.Tests/Provider/BlankNameGrid.cs`・`tests/QuickER.Tests/TestSupport/NameForms.cs`
- 範囲：`src/QuickER.Gui/Services`・`src/QuickER.CodeReverse.CSharp`・`src/QuickER.Document`

### `FormatRoundTrip/ExcelEdits`

- 名前：利用者が手を入れた定義書の総当たり（行・列・セルを消す・足す手 × シート × 位置 × 値のある図と空の図）
- テストのソース：`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditGrid.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditJudge.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditKnownFailures.cs`・`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/ExcelEditTests.cs`
- 範囲：`src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs`・`src/QuickER.Gui/Services/TableDefinitionDocumentLayout.cs`

### `Ai/ChatEngines`

- 名前：チャットエンジンの契約の網（エンジン 4 種 × 契約の行）
- テストのソース：`tests/QuickER.Tests/AI/ChatEngines/ApiKeyChatEngineAdapter.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineAdapter.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContract.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Attachment.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Cancel.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Conversation.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Dispose.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Failure.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Late.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Ready.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Tool.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractRows.Turn.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineContractTests.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineDimensions.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineKnownFailures.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatEngineRig.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatTurnScript.cs`・`tests/QuickER.Tests/AI/ChatEngines/ClaudeCodeChatEngineAdapter.cs`・`tests/QuickER.Tests/AI/ChatEngines/CodexChatEngineAdapter.cs`・`tests/QuickER.Tests/AI/ChatEngines/CodexTurnIdentityTests.cs`・`tests/QuickER.Tests/AI/ChatEngines/CopilotChatEngineAdapter.cs`
- 範囲：`src/QuickER.AI`

### `Ai/Drivers`

- 名前：API キー接続のドライバの表（ドライバ 3 つ × 形〔発話の添付の組み合わせ・ツールの往復・要求の形・接続先の切り替え・応答の終わり方・途中の失敗と中断・HTTP のエラー〕）
- テストのソース：`tests/QuickER.Tests/AI/ChatEngines/ChatDriverAdapters.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatDriverConversation.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatDriverDimensions.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatDriverRows.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatDriverSse.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatDriverTests.cs`・`tests/QuickER.Tests/AI/ChatEngines/ChatRequestShape.cs`
- 範囲：`src/QuickER.AI/AnthropicChatTurnDriver.cs`・`src/QuickER.AI/ChatCompletionsTurnDriver.cs`・`src/QuickER.AI/ChatResponseFailures.cs`・`src/QuickER.AI/OpenAiResponsesTurnDriver.cs`

### `Ai/Attachments`

- 名前：添付リストの表（受け付ける範囲 × ファイルの種類・操作の列）
- テストのソース：`tests/QuickER.Tests/AI.UI/AttachmentListDimensions.cs`・`tests/QuickER.Tests/AI.UI/AttachmentListRows.cs`・`tests/QuickER.Tests/AI.UI/AttachmentListTests.cs`
- 範囲：`src/QuickER.AI.UI/AttachmentListViewModel.cs`・`src/QuickER.AI/ChatAttachment.cs`

### `Ai/ConnectionSettings`

- 名前：接続設定の操作の列の表（面 × 手の種類・不変条件 4 つ）
- テストのソース：`tests/QuickER.Tests/AI.UI/ConnectionSettingsDimensions.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsHarness.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.ApiKey.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.Codex.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.Copilot.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.Failure.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.Fields.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.KeySequences.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.Persistence.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsRows.Tabs.cs`・`tests/QuickER.Tests/AI.UI/ConnectionSettingsTests.cs`
- 範囲：`src/QuickER.AI.UI/ChatConnectionSettingsViewModel.cs`・`src/QuickER.AI.UI/ApiKeyConnection.cs`・`src/QuickER.AI.UI/BackendTabSelection.cs`・`src/QuickER.AI.UI/BackendConnectionChecks.cs`

### `Ai/ApiKeyStore`

- 名前：保存した API キーの表（入口 × 暗号ファイルの状態。QuickER.AI.UI の ApiKeyStore と接続設定の VM の保存のオン／オフ）
- テストのソース：`tests/QuickER.Tests/AI.UI/ApiKeyStoreDimensions.cs`・`tests/QuickER.Tests/AI.UI/ApiKeyStoreRows.cs`・`tests/QuickER.Tests/AI.UI/ApiKeyStoreTests.cs`
- 範囲：`src/QuickER.AI.UI/ApiKeyStore.cs`・`src/QuickER.AI.UI/SavedApiKey.cs`・`src/QuickER.AI.UI/ChatConnectionSettingsViewModel.cs`

### `Ai/MarkdownRender`

- 名前：AI の回答の Markdown 表示の表（要素 × 入力の形。リンクは http / https だけ・画像を読み込まない・HTML を解釈しない・入れ子の上限でテキスト表示へ）
- テストのソース：`tests/QuickER.Tests/AI.UI/ChatMarkdownDimensions.cs`・`tests/QuickER.Tests/AI.UI/ChatMarkdownRows.cs`・`tests/QuickER.Tests/AI.UI/ChatMarkdownRows.Blocks.cs`・`tests/QuickER.Tests/AI.UI/ChatMarkdownRendererTests.cs`
- 範囲：`src/QuickER.AI.UI/ChatMarkdownRenderer.cs`・`src/QuickER.AI.UI/AssistantMessageView.cs`・`src/QuickER.Platform/UrlPolicy.cs`

### `Ai/ChatDialog`

- 名前：チャットのダイアログの操作の列の表（状態 × 手の種類・不変条件 3 つ）
- テストのソース：`tests/QuickER.Tests/AI.Chat/ChatDialogDimensions.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogHarness.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogRows.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogRows.Attachment.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogRows.Backend.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogRows.Connect.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogRows.Persist.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogRows.Shutdown.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogRows.Turn.cs`・`tests/QuickER.Tests/AI.Chat/ChatDialogTests.cs`
- 範囲：`src/QuickER.AI.Chat/AiChatDialogViewModel.cs`

### `OsBoundary/ProcessLaunch`

- 名前：起動の表（入口 × 入力の形 → 結果。シムのガード・実行ファイルの解決・外部の起動）
- テストのソース：`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchDimensions.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchRows.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchRows.Shim.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchRows.Resolve.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchRows.External.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchRows.Filled.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchRows.Gaps.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ProcessLaunchTests.cs`
- 範囲：`src/QuickER.Platform/BatchShimProcessGuard.cs`・`src/QuickER.Platform/PathExecutableResolver.cs`・`src/QuickER.Platform/ExternalLauncher.cs`・`src/QuickER.Platform/UrlPolicy.cs`・`src/QuickER.AI/CopilotCliLocator.cs`・`src/QuickER.AI/CodexCliLocator.cs`・`src/QuickER.AI/ClaudeCodeClient.cs`・`src/QuickER.AI/CodexAppServerClient.cs`・`src/QuickER.AI.UI/ShellChatLinkOpener.cs`

### `OsBoundary/ShellPermission`

- 名前：シェル許可の表（許可要求 → 自動承認してよいか。QuickER.AI の CopilotWorkspacePermissionPolicy）
- テストのソース：`tests/QuickER.Tests/Platform/OsBoundary/ShellPermissionDimensions.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ShellPermissionRows.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ShellPermissionRows.Filled.cs`・`tests/QuickER.Tests/Platform/OsBoundary/ShellPermissionTests.cs`
- 範囲：`src/QuickER.AI/CopilotWorkspacePermissionPolicy.cs`

### `OsBoundary/PathEntrances`

- 名前：パスの入口の表（入口 × 入力の形 → 結果。モックのプレビュー・提出パス・画面のファイル名・利用者が手で打つパスの欄）
- テストのソース：`tests/QuickER.Tests/Platform/OsBoundary/PathEntranceDimensions.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathEntranceRows.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathEntranceRows.Preview.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathEntranceRows.Emit.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathEntranceRows.Screen.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathEntranceRows.Folders.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathEntranceTests.cs`
- 範囲：`src/QuickER.AI.Mock/MockPreviewPanel.xaml.cs`・`src/QuickER.AI.Mock/MockProjectEmitTools.cs`・`src/QuickER.AI.Mock/ApiKeyMockProjectAgent.cs`・`src/QuickER.AI.Mock/MockGenerationDialogViewModel.cs`・`src/QuickER.CodeGen.UI/CSharpGenerationDialogViewModel.cs`・`src/QuickER.Db.UI/DbConnectionDialogViewModel.cs`・`src/QuickER.Platform/PathContainment.cs`・`src/QuickER.Platform/PathSegments.cs`

### `OsBoundary/AtomicFile`

- 名前：原子的な書き込みの表（操作 × 保存先の形 × 失敗 → 結果。QuickER.Platform の AtomicFile）
- テストのソース：`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileDimensions.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Write.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Forms.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Read.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Names.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Metadata.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Access.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.LostTarget.cs`・`tests/QuickER.Tests/Platform/OsBoundary/AtomicFileTableTests.cs`
- 範囲：`src/QuickER.Platform/AtomicFile.cs`

### `OsBoundary/Containment`

- 名前：包含の判定の表（呼び出し元 × パスの形。PathContainment を直接と呼び出し元の 5 か所から）
- テストのソース：`tests/QuickER.Tests/Platform/PathContainmentTests.cs`・`tests/QuickER.Tests/Platform/PathContainmentCallerFuzzTests.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathTableDimensions.cs`
- 範囲：`src/QuickER.Platform/PathContainment.cs`・`src/QuickER.AI/CopilotWorkspacePermissionPolicy.cs`・`src/QuickER.AI.Mock/MockProjectFiles.cs`・`src/QuickER.AI.Mock/MockPreviewPanel.xaml.cs`・`src/QuickER.AI.Mock/MockProjectEmitTools.cs`

### `OsBoundary/Segments`

- 名前：名前の判定の表（入口 × 当たった規則。PathSegments の判定 2 つと、名前を受け取る 9 つの入口）
- テストのソース：`tests/QuickER.Tests/Platform/PathSegmentsTests.cs`・`tests/QuickER.Tests/Platform/PathSegmentEntranceFuzzTests.cs`・`tests/QuickER.Tests/Platform/PathSegmentForms.cs`・`tests/QuickER.Tests/Platform/OsBoundary/PathTableDimensions.cs`
- 範囲：`src/QuickER.Platform/PathSegments.cs`・`src/QuickER.CodeGen.CSharp/CSharpCodeGenerationService.cs`・`src/QuickER.CodeGen.CSharp/GeneratedFileWriter.cs`・`src/QuickER.AI.Mock/MockFolderStore.cs`・`src/QuickER.AI.Mock/MockProjectScaffoldService.cs`・`src/QuickER.AI.Mock/MockProjectEmitTools.cs`

### `OsBoundary/Lifecycle`

- 名前：アプリの一生の表（入口 × 段の失敗・前提の形。終了の連鎖・クラッシュ・更新・正常終了の最後の処理・言語の切替）
- テストのソース：`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleDimensions.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleRows.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleRows.Shutdown.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleRows.Faults.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleRows.Crash.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleRows.Update.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleRows.PostExit.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleRows.Language.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/LifecycleTests.cs`
- 範囲：`src/QuickER.Gui.Abstractions/ShutdownSteps.cs`・`src/QuickER.Gui/Services/FeatureModuleShutdown.cs`・`src/QuickER.Gui/Services/PostExitActions.cs`・`src/QuickER.Gui/Services/CrashHandlingService.cs`・`src/QuickER.Gui/Services/CrashLogShutdownFailureReporter.cs`・`src/QuickER.Gui/Services/UpdateFeed.cs`・`src/QuickER.Gui/Services/UpdateService.cs`・`src/QuickER.Gui/ViewModels/LanguageSwitchViewModel.cs`

### `OsBoundary/PostExitExhaustive`

- 名前：終了の最後の処理の総当たり（更新 × 再起動の要求 × 起動処理 × 座の手放し・全 60 組）
- テストのソース：`tests/QuickER.Tests/Gui/Services/Lifecycle/PostExitExhaustiveDimensions.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/PostExitExhaustiveRows.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/PostExitExhaustiveTests.cs`
- 範囲：`src/QuickER.Gui/Services/PostExitActions.cs`

### `OsBoundary/ShutdownChainExhaustive`

- 名前：終了の連鎖の総当たり（4 段 × 記録先・全 32 組）
- テストのソース：`tests/QuickER.Tests/Gui/Services/Lifecycle/ShutdownChainExhaustiveDimensions.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/ShutdownChainExhaustiveRows.cs`・`tests/QuickER.Tests/Gui/Services/Lifecycle/ShutdownChainExhaustiveTests.cs`
- 範囲：`src/QuickER.Gui.Abstractions/ShutdownSteps.cs`

### `OsBoundary/FeatureModules`

- 名前：機能モジュールの契約の表（モジュール × 契約・AI チャット・モック生成・コード生成・DB ツール）
- テストのソース：`tests/QuickER.Tests/Extensibility/FeatureModuleContractDimensions.cs`・`tests/QuickER.Tests/Extensibility/FeatureModuleContractRows.cs`・`tests/QuickER.Tests/Extensibility/FeatureModuleContractTests.cs`
- 範囲：`src/QuickER.Extensibility/IFeatureModule.cs`・`src/QuickER.AI.Chat/AiChatFeatureModule.cs`・`src/QuickER.AI.Mock/MockGenerationFeatureModule.cs`・`src/QuickER.CodeGen.UI/CodeGenerationFeatureModule.cs`・`src/QuickER.Db.UI/DbToolsFeatureModule.cs`

### `OsBoundary/ProfileStore`

- 名前：接続プロファイルの保存の表（入口 × connections.json の状態 × 暗号ファイルの状態 × 暗号フォルダの状態。QuickER.Db.UI の SqlConnectionProfileStore）
- テストのソース：`tests/QuickER.Tests/Db.UI/ProfileStoreDimensions.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.Basic.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.Conflict.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.Legacy.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.Tls.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.Unreadable.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.Pairing.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreRows.Sweep.cs`・`tests/QuickER.Tests/Db.UI/ProfileStoreTests.cs`
- 範囲：`src/QuickER.Db.UI/SqlConnectionProfileStore.cs`

### `Ai/MockAgents`

- 名前：モックプロジェクト生成の実行器の網（実行器 4 種 × 契約の行）
- テストのソース：`tests/QuickER.Tests/AI.Mock/Agents/ApiKeyMockAgentAdapter.cs`・`tests/QuickER.Tests/AI.Mock/Agents/ApiKeyMockMaterials.cs`・`tests/QuickER.Tests/AI.Mock/Agents/ClaudeCodeMockAgentAdapter.cs`・`tests/QuickER.Tests/AI.Mock/Agents/CodexMockAgentAdapter.cs`・`tests/QuickER.Tests/AI.Mock/Agents/CopilotMockAgentAdapter.cs`・`tests/QuickER.Tests/AI.Mock/Agents/MockAgentAdapter.cs`・`tests/QuickER.Tests/AI.Mock/Agents/MockAgentContract.cs`・`tests/QuickER.Tests/AI.Mock/Agents/MockAgentContractRows.cs`・`tests/QuickER.Tests/AI.Mock/Agents/MockAgentContractTests.cs`・`tests/QuickER.Tests/AI.Mock/Agents/MockAgentDimensions.cs`・`tests/QuickER.Tests/AI.Mock/Agents/MockAgentRig.cs`・`tests/QuickER.Tests/AI.Mock/Agents/MockAgentScript.cs`・`tests/QuickER.Tests/AI.Mock/Agents/QueueBuildRunner.cs`
- 範囲：`src/QuickER.AI.Mock/ApiKeyMockProjectAgent.cs`・`src/QuickER.AI.Mock/ClaudeCodeMockProjectAgent.cs`・`src/QuickER.AI.Mock/CodexMockProjectAgent.cs`・`src/QuickER.AI.Mock/CopilotMockProjectAgent.cs`

### `Ai/MockRunner`

- 名前：モックプロジェクト生成のランナーの流れの表（実行器 → 成果物 → 画面の数 → 最終ビルド → 結果の分類）
- テストのソース：`tests/QuickER.Tests/AI.Mock/Runner/MockRunnerContext.cs`・`tests/QuickER.Tests/AI.Mock/Runner/MockRunnerDimensions.cs`・`tests/QuickER.Tests/AI.Mock/Runner/MockRunnerFakes.cs`・`tests/QuickER.Tests/AI.Mock/Runner/MockRunnerRows.cs`・`tests/QuickER.Tests/AI.Mock/Runner/MockRunnerTests.cs`
- 範囲：`src/QuickER.AI.Mock/MockProjectAgentRunner.cs`

### `Ai/MockBuildBoundary`

- 名前：モックプロジェクトの最終ビルドの境界の表（変更検知・ビルド出力の削除・成果物の探索・上書きの走査・最終ビルドの引数 × 種別）
- テストのソース：`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryContext.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryDimensions.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryRows.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryRows.Arguments.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryRows.Clear.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryRows.Files.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryRows.Kinds.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockBuildBoundaryTests.cs`
- 範囲：`src/QuickER.AI.Mock/MockProjectBuildBoundary.cs`・`src/QuickER.AI.Mock/MockProjectFiles.cs`・`src/QuickER.AI.Mock/MockProjectOverwriteScanner.cs`・`src/QuickER.AI.Mock/MockProjectAgentRunner.cs`・`src/QuickER.AI.Mock/DotnetBuildRunner.cs`

### `Ai/MockRegeneration`

- 名前：モックプロジェクトを同じ出力フォルダへ続けて生成する表（前の回の終わり方 × 次の回の接続方式 × ターゲットと、残り・利用者のファイル・フォルダの指し方の行）
- テストのソース：`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationContext.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationDimensions.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationRows.cs`・`tests/QuickER.Tests/AI.Mock/BuildBoundary/MockRegenerationTests.cs`
- 範囲：`src/QuickER.AI.Mock/IMockProjectGenerator.cs`・`src/QuickER.AI.Mock/MockGenerationRecordStore.cs`・`src/QuickER.AI.Mock/MockGenerationStartReview.cs`・`src/QuickER.AI.Mock/MockProjectConfirmation.cs`・`src/QuickER.AI.Mock/MockProjectAgentRunner.cs`・`src/QuickER.AI.Mock/MockProjectBuildBoundary.cs`・`src/QuickER.AI.Mock/ApiKeyMockProjectAgent.cs`

### `Ai/MockScaffold`

- 名前：モックプロジェクトのスキャフォールドの表（ターゲット × 方言 × 出力フォルダの状態。構成物・名前空間の案内・プロジェクト名・作り直し）
- テストのソース：`tests/QuickER.Tests/AI.Mock/Scaffold/MockScaffoldContext.cs`・`tests/QuickER.Tests/AI.Mock/Scaffold/MockScaffoldDimensions.cs`・`tests/QuickER.Tests/AI.Mock/Scaffold/MockScaffoldRows.cs`・`tests/QuickER.Tests/AI.Mock/Scaffold/MockScaffoldRows.Regeneration.cs`・`tests/QuickER.Tests/AI.Mock/Scaffold/MockScaffoldTests.cs`
- 範囲：`src/QuickER.AI.Mock/MockProjectScaffoldService.cs`・`src/QuickER.AI.Mock/MockProjectFiles.cs`・`src/QuickER.AI.Mock/ApiKeyMockProjectAgent.cs`

### `Ai/MockFolder`

- 名前：モックフォルダの保存単位の操作の列（ストアとセッションの手・どの手の後にも不変条件を見張る）
- テストのソース：`tests/QuickER.Tests/AI.Mock/Folder/MockFolderDimensions.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockFolderHarness.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockFolderRows.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockFolderRows.Omissions.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockFolderRows.Ownership.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockFolderRows.Session.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockFolderScenario.cs`・`tests/QuickER.Tests/AI.Mock/Folder/MockFolderTests.cs`
- 範囲：`src/QuickER.AI.Mock/MockFolderStore.cs`・`src/QuickER.AI.Mock/MockFolderDesignSession.cs`・`src/QuickER.AI.Mock/MockManifest.cs`

### `Ai/MockOutputs`

- 名前：モックフォルダの出力の入力→出力の表（リンクの表記と画面 ID を検証器・単一 HTML・設計書へ流す・再開のプロンプト・スキーマの食い違い・読み込みの検証）
- テストのソース：`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsContext.cs`・`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsDimensions.cs`・`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsRows.cs`・`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsRows.Doc.cs`・`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsRows.LinkPlaces.cs`・`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsRows.Prompt.cs`・`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsRows.ScriptNames.cs`・`tests/QuickER.Tests/AI.Mock/Outputs/MockOutputsTests.cs`
- 範囲：`src/QuickER.AI.Mock/MockScreenLinks.cs`・`src/QuickER.AI.Mock/MockContentValidator.cs`・`src/QuickER.AI.Mock/MockHtmlParts.cs`・`src/QuickER.AI.Mock/MockScriptNames.cs`・`src/QuickER.AI.Mock/MockBundleExporter.cs`・`src/QuickER.AI.Mock/MockDesignDocExporter.cs`・`src/QuickER.AI.Mock/MockResumePrompt.cs`・`src/QuickER.AI.Mock/MockSchemaMismatch.cs`・`src/QuickER.AI.Mock/MockFolderStore.cs`

### `Ai/MockDialog`

- 名前：モック生成のダイアログの操作の列の表（状態 × 手の種類・どの手の後にも不変条件 12 個を見張る）
- テストのソース：`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogConnectionPanelTests.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogConnectionProbe.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogDimensions.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogFakes.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogHarness.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Backend.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Connection.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Conversation.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.DesignDoc.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Folder.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Generate.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Knowledge.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Screen.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.Shutdown.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogRows.StateGaps.cs`・`tests/QuickER.Tests/AI.Mock/Dialog/MockDialogTests.cs`
- 範囲：`src/QuickER.AI.Mock/MockGenerationDialogViewModel.cs`・`src/QuickER.AI.Mock/MockDesignDocFile.cs`

### `Ai/DbConnectionDialog`

- 名前：接続ダイアログの操作の列の表（状態 × 手の種類・どの手の後にも不変条件 14 個を見張る）
- テストのソース：`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogDimensions.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogFakes.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogHarness.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Corrupt.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Failure.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Ok.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Open.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Profile.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Sqlite.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Stale.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.Sweep.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogRows.SweepFailure.cs`・`tests/QuickER.Tests/Db.UI/ConnectionDialog/ConnectionDialogTests.cs`
- 範囲：`src/QuickER.Db.UI/DbConnectionDialogViewModel.cs`

### `Ai/DbImportSync`

- 名前：DB 取込・DB 同期のコマンドと同期のダイアログの操作の列の表（状態 × 手の種類・どの手の後にも不変条件 27 個を見張る）
- テストのソース：`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncDimensions.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncFakes.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncHarness.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncHarness.Selection.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.Import.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncCommand.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncExecute.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncPreview.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncSave.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncSelection.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncWaiting.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncDestructive.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncDefaultSchema.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncHarness.Restore.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncRestore.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncRestoreList.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncRestoreScript.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.SyncDetached.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.ImportLoss.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncRows.DatabaseObjects.cs`・`tests/QuickER.Tests/Db.UI/ImportSync/ImportSyncTests.cs`
- 範囲：`src/QuickER.Db.UI/DbImportCommandService.cs`・`src/QuickER.Db.UI/DbSyncCommandService.cs`・`src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs`・`src/QuickER.Db.UI/ConstraintRestoreViewModel.cs`・`src/QuickER.Db.UI/ConstraintText.cs`・`src/QuickER.Db.UI/SqlFileSaver.cs`・`src/QuickER.Provider/SyncScriptFile.cs`・`src/QuickER.Provider/ConstraintRestoreScriptFile.cs`・`src/QuickER.Provider/Sync/Restore/ConstraintMatching.cs`・`src/QuickER.Provider/Sync/Restore/ConstraintRestorePlans.cs`・`src/QuickER.Provider/Sync/Restore/DetachedConstraintNotice.cs`・`src/QuickER.Provider/Sync/Restore/MissingConstraintTracker.cs`・`src/QuickER.Provider/Sync/Restore/PlannedConstraintChanges.cs`・`src/QuickER.Provider/Sync/Restore/SchemaConstraint.cs`

### `GeneratedRuntime/EditModelOps`

- 名前：EditModel の操作の列（段 1〜4 の手の全積・インメモリ・判定役は画面の意図のモデル）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelOpSequenceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpSequenceNotGenerated.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpKnownFailures.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpDimensions.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpSequence.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpOracle.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpRunner.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpGroups.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.ConcurrencyFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.InMemoryFixture.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/GraphSaveOrder`

- 名前：グラフ保存の書く順（行の操作 × 親と元の親 × 名前の受け渡し × 外部キーの規則・判定役は小さい店と全部の並び）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridBackendTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridBackends.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridSiblings.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridDeepBulk.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridRingTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveCodeGrid.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveCodeGridTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGrid.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridCauses.cs`・`tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridDimensions.cs`・`tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridNotGenerated.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/SaveHookMoves`

- 名前：Save フックが行を変える形（時点 × 手 × 操作 × 場所 × 隣の行・手で入れた形とほかの実装先と続けた保存を比べる）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGrid.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridWorld.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridJudge.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridCauses.cs`・`tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridDimensions.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridNotGenerated.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.AspNetCore`

### `GeneratedRuntime/SaveHookAddedRows`

- 名前：Save フックの足した行に、ほかのフックが答える形（足す行の印 × 答え × 登録の順 × 全部必須 × 時点と場所）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/SaveHookAddedRowsTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookAddedRowsJudge.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookAddedRows.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGrid.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridWorld.cs`・`tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridNotGenerated.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.AspNetCore`

### `GeneratedRuntime/SaveHookUnmarks`

- 名前：Save フックが行の印を外す形（外す印 × 操作 × 場所 × 隣の行 × その行を飛ばすか）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/SaveHookUnmarksTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookUnmarks.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGrid.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridWorld.cs`・`tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs`・`tests/QuickER.Tests/CodeGen.CSharp/SaveHookGridNotGenerated.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.AspNetCore`

### `GeneratedRuntime/EditModelRowIdentity`

- 名前：EditModel の一覧の中の行の操作（操作 × 位置 × 同じキーの行の並び・等しさを変えない型と比べる）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/EditModelRowIdentityTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/ForeignKeyFill`

- 名前：グラフ保存が未設定の外部キーを親のキーで埋める形（キーの型 × 外部キーの値 × 子の持ち方）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/ForeignKeyFillTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.InMemory`

### `GeneratedRuntime/EditModelPlaces`

- 名前：EditModel の居場所の列：持ち主（1 つの行が居る一覧の数 × 外す手の順 × 片づけの全積・インメモリ）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntranceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntrances.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceNotGenerated.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceKnownFailures.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Owners.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Moves.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Accepts.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Aways.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.AwayTouches.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Origins.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceSteps.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceOracle.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceRunner.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.SelfReference.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelAnswers.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/EditModelMoves`

- 名前：EditModel の居場所の列：移動（保存済みの行を移す入口 × 先の親の状態 × 移した後の手の全積・インメモリ）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntranceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntrances.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceNotGenerated.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceKnownFailures.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Owners.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Moves.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Accepts.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Aways.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.AwayTouches.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Origins.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceSteps.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceOracle.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceRunner.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.SelfReference.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelAnswers.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/EditModelAccepts`

- 名前：EditModel の居場所の列：受け入れの入口（消した行を受け入れる口 × 下の行への手 × 戻しの全積・インメモリ）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntranceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntrances.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceNotGenerated.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceKnownFailures.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Owners.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Moves.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Accepts.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Aways.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.AwayTouches.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Origins.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceSteps.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceOracle.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceRunner.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.SelfReference.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelAnswers.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/EditModelAways`

- 名前：EditModel の居場所の列：外している間の手（行の前の状態 × 外す手 × 行へ当てる手 × 戻す先 × 保存の時期の全積・インメモリ）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntranceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntrances.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceNotGenerated.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceKnownFailures.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Owners.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Moves.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Accepts.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Aways.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.AwayTouches.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Origins.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceSteps.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceOracle.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceRunner.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.SelfReference.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelAnswers.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/EditModelAwayTouches`

- 名前：EditModel の居場所の列：外した行と下の行への手（行のキーか下の行へ当てる手 × 当てる時期 × 行の口 × 戻すか × 保存の時期の全積・インメモリ）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntranceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntrances.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceNotGenerated.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceKnownFailures.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Owners.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Moves.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Accepts.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Aways.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.AwayTouches.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Origins.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceSteps.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceOracle.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceRunner.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.SelfReference.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelAnswers.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `GeneratedRuntime/EditModelOrigins`

- 名前：EditModel の居場所の列：移す前の側（移した先の新しい親の消し方 × 移す前の親の消し方 × 保存する根の全積・インメモリ）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntranceTests.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntrances.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceNotGenerated.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceKnownFailures.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Owners.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Moves.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Accepts.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Aways.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.AwayTouches.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Origins.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceSteps.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceOracle.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceRunner.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.SelfReference.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelAnswers.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `SyncModel/Random`

- 名前：同期のモデル（乱数の操作の列）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelCoverageRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelDeviceFacets.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelDirectRuns.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelExpectationOperations.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelFaults.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelGenerator.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelJudgeBreaks.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelKnownFailures.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelOperations.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRun.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRun.Expect.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRun.Ledger.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarioLedger.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.Blobs.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.Conflicts.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.ForeignKeys.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.PropagationLww.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.Refresh.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Judge.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelServer.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelSmallChunkScenarioRuns.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelTransportRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelTransports.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelWorld.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportAdoSqliteEngineRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportSmallChunkTransportRuntimeTests.cs`
- 範囲：`src/QuickER.Runtime.Sync`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`

### `SyncModel/Outcomes`

- 名前：同期のモデル（乱数の種で同期が返した競合・自分から変えた行の理由）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelOutcomeDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRun.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRuntimeTests.cs`
- 範囲：`src/QuickER.Runtime.Sync`

### `SyncModel/Config`

- 名前：同期の構成の行列（DI の登録の形・転送経路・キーの型・キーを決めるフック・書き込みの経路）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncConfigDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncConfigFixtures.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncConfigIntKeyFixture.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncConfigVoKeyFixture.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportConfigMatrixRuntimeTests.cs`
- 範囲：`src/QuickER.Runtime.Sync`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`

### `SyncPlan/Fuzz`

- 名前：同期計画の総当たり（5 方言の実 DB）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanCoverageRows.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzDialect.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzDimensions.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzGenerator.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzKnownFailures.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzRunner.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzTestsBase.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanScenarios.cs`
- 範囲：`src/QuickER.Provider/SchemaDiffService.cs`・`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/Sync`・`src/QuickER.Provider/SyncPlan.cs`・`src/QuickER.Provider/SyncDialectCapabilities.cs`・`src/QuickER.Provider/SyncScriptBuilderBase.cs`・`src/QuickER.Provider/SyncScriptBuilderHelper.cs`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.Sqlite`

### `SyncPlan/CapabilityNet`

- 名前：同期計画の能力の組の網（5 方言の能力・DB なし）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanCapabilityNet.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncDefaultSelectionRelation.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncDetachNoticeRelation.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPassingCompanionRelation.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncFailureRelation.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncFailureWorld.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanCoverageRows.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanStaticRules.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzGenerator.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanScenarios.cs`
- 範囲：`src/QuickER.Provider/SchemaDiffService.cs`・`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/Sync`・`src/QuickER.Provider/SyncPlan.cs`・`src/QuickER.Provider/SyncDialectCapabilities.cs`

### `SyncPlan/ShapeRows`

- 名前：同期計画の形の行（D4・網羅の配列から作る決定的な行）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanShapeRows.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanScenarios.cs`
- 範囲：`src/QuickER.Provider/SchemaDiffService.cs`・`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/Sync`

### `SyncPlan/HistoryRows`

- 名前：同期計画の来歴の行（DB の来歴 × 子の表名の長さ × 2 本目の外部キー）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanHistoryRows.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanHistories.cs`
- 範囲：`src/QuickER.Provider/SchemaDiffService.cs`・`src/QuickER.Model/ConstraintNames.cs`

### `SyncPlan/ColumnChanges`

- 名前：列の変更の総当たり（MySQL と Oracle の列の型・既定値・行の値ごとに、変えた所だけが変わることを実 DB で確かめる）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeCase.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRunner.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.MySql.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.Oracle.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.Boundaries.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeKnownFailures.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeDimensions.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeTableTests.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeTests.cs`
- 範囲：`src/QuickER.Provider/Sync`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`

### `SyncPlan/LossMatrix`

- 名前：同期が途中で断られたときに消えたまま残る制約の行列（図に入らない物・流す文・消えうる制約の組を計画にし、通ると言い切れない文ごとに名指しを求める）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncFailureReplay.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossDimensions.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossKnownFailures.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossKnownFailures.Table.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossMatrix.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossMatrixTests.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossReplay.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossState.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPassingStatements.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPassingStatements.Evidence.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanLossRules.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncRestoreFileTests.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncStatementRows.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncStatementTests.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncStatementWorld.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncTypeChangeValues.cs`・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncTypeSpellings.cs`
- 範囲：`src/QuickER.Provider/Sync`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`

### `GeneratedRuntime/Parity`

- 名前：実装先どうしの一致（乱数の操作の列）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityBackend.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityCoverageRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.Customers.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.Employees.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.Values.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityKnownDifferences.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityOperations.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityOperations.SelfReference.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityRunner.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityScenarios.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerRuntimeTests.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.AspNetCore`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`

### `GeneratedRuntime/ParityOutcomes`

- 名前：実装先どうしの一致（乱数の操作の列で Save フックが受けた段・操作・規則の振る舞い）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityOutcomeDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityBackend.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityRuntimeTests.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`

### `GeneratedRuntime/ParityValues`

- 名前：実装先どうしの一致（乱数の操作の列が書く値の幅：日時の Kind と端数・decimal の端・blob の長さ・文字列の文字）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityValueDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.Values.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityRuntimeTests.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.AspNetCore`

### `GeneratedRuntime/ParitySqlServerSaves`

- 名前：実装先どうしの一致（SQL Server の系統の乱数の保存）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerSaveComparison.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityRuntimeTests.SqlServerSaveComparison.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerSaveDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerSaveGenerator.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerRuntimeTests.RandomSaves.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.AspNetCore`

### `GeneratedRuntime/ParityValuesSqlServer`

- 名前：実装先どうしの一致（SQL Server の系統の値の往復：小数秒の丸め・decimal の丸めと桁あふれ・文字列とバイナリの長さと文字・BulkInsert を含む書く経路）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerValueDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerValueGenerator.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerValueExpectations.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerValueRuntimeTests.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Provider.SqlServer`

### `GeneratedRuntime/TranslatorParityBindings`

- 名前：値の束縛の生成の表（列の型・列の側の形・比べ方・値の数・値のプール・Kind・値の形・クエリの経路を、QuickER 版・インメモリ・EF Core 版の 5 方言で C# の評価と照らす）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityBindingRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityBindingRun.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityBindingKnownFailures.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityBindingEvidence.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityAdoSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityAdoSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityInMemoryRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreBinding.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCorePostgreSqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreMySqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreOracleRuntimeTests.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/PoolValue.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/DateTimePool.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/IntegerPool.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/DecimalPool.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/NarrowingPool.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/TextPool.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_05_QueryPipeline.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.Sqlite`

### `Dsl/SqlServer`

- 名前：簡易 DSL の条件の総当たり（SQL Server の QuickER 版 Repository と EF Core）
- テストのソース：`tests/QuickER.Tests/TestSupport/DslFuzz.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzDimensions.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzGenerator.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzKnownFailures.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzUnits.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzExecution.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzRunner.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryDslConditionFuzzSqlServerRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Queries`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`

### `Dsl/PostgreSql`

- 名前：簡易 DSL の条件の総当たり（PostgreSQL の EF Core 版）
- テストのソース：`tests/QuickER.Tests/TestSupport/DslFuzz.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzDimensions.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzGenerator.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzKnownFailures.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzUnits.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzExecution.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzRunner.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryDslConditionFuzzPostgreSqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/DslConditionFuzzEfCore.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Queries`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`

### `Dsl/MySql`

- 名前：簡易 DSL の条件の総当たり（MySQL の EF Core 版）
- テストのソース：`tests/QuickER.Tests/TestSupport/DslFuzz.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzDimensions.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzGenerator.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzKnownFailures.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzUnits.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzExecution.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzRunner.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryDslConditionFuzzMySqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/DslConditionFuzzEfCore.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Queries`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`

### `Dsl/Oracle`

- 名前：簡易 DSL の条件の総当たり（Oracle の EF Core 版）
- テストのソース：`tests/QuickER.Tests/TestSupport/DslFuzz.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzDimensions.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzGenerator.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzKnownFailures.cs`・`tests/QuickER.Tests/TestSupport/DslFuzzUnits.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzExecution.cs`・`tests/QuickER.Tests/CodeGen.CSharp/DslFuzzRunner.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryDslConditionFuzzOracleRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/DslConditionFuzzEfCore.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Queries`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`

### `Name/DdlRoundTrip`

- 名前：名前の総当たりの DDL の往復（5 方言の実 DB）
- テストのソース：`tests/QuickER.Tests/TestSupport/NameFuzz.cs`・`tests/QuickER.Tests/TestSupport/NameFuzzDiagrams.cs`・`tests/QuickER.Tests/TestSupport/NameFuzzKnownFailures.cs`・`tests/QuickER.Tests.Integration/Dialects/NameFuzzDdlRoundTripDimensions.cs`・`tests/QuickER.Tests.Integration/Dialects/NameFuzzDdlRoundTripIntegrationTests.cs`
- 範囲：`src/QuickER.Dialects/IdentifierLengthLimit.cs`・`src/QuickER.Provider/SqlNameText.cs`・`src/QuickER.Provider/SchemaDiffService.cs`・`src/QuickER.Provider/DdlGeneratorBase.cs`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.Sqlite`

### `Dialect/TypesRealDb`

- 名前：方言の型の表の実 DB の段（上限の対の DDL の適用と取り込み直し・マッパーとドライバの CLR 型の一致・EF Core の読み書きと書き込みの範囲・型の書き方の総当たり）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/DialectTypeRealDbRows.cs`・`tests/QuickER.Tests.Integration/Dialects/DialectTypeRealDbTests.cs`・`tests/QuickER.Tests.Integration/Dialects/DialectTypeRealDbSpellings.cs`・`tests/QuickER.Tests.Integration/Dialects/DialectTypeStatements.cs`・`tests/QuickER.Tests.Integration/Dialects/DialectTypeStatementsNotGenerated.cs`・`tests/QuickER.Tests.Integration/Dialects/DialectTypeRealDbDimensions.cs`・`tests/QuickER.Tests.Integration/Dialects/DialectTypeRealDbTableTests.cs`・`tests/QuickER.Tests/Provider/DialectTypeRows.cs`
- 範囲：`src/QuickER.Provider/SqlTypeText.cs`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.Sqlite`

### `GeneratedRuntime/ColumnTypeRole`

- 名前：列の型 × 列の役割の総当たりを保存先で動かす（保存・取得・並べ替え・事前チェック・複製・転送の往復・EditModel・無制限バイナリの Stream）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleCells.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleValues.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleSchema.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleScenario.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleKnownFailures.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleNotGenerated.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleInMemoryRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleAdoSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ColumnTypeRoleEfCorePostgreSqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/ColumnTypeRoleGridTests.cs`・`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/ColumnRoles/ColumnRoleGrid.cs`
- 範囲：`src/QuickER.CodeGen.CSharp`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`

### `GeneratedRuntime/ConditionRewrites`

- 名前：同じ意味の条件を機械で別の書き方へ書き換え、列の型・演算子・使う場所ごとに実装先の答えを C# の答えと比べる
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteTable.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteSets.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteSite.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteRules.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteSourceRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteCells.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteExpectation.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteDeclarations.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteRefusals.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteKnownFailures.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreDeclarations.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteContainerDeclarations.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteWraps.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCore.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteNotGenerated.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteDimensions.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteInMemoryRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteAdoSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteAdoSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCorePostgreSqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreMySqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConditionRewriteEfCoreOracleRuntimeTests.cs`・`tests/QuickER.Tests.Integration/ConditionRewriteGridTests.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:EditModelScenarios`

- 名前：生成した EditModel・Mapper の決まった形のシナリオ（書式・空欄・範囲の削除・Removed・Mapper の null・兄弟・DB のエラー・入力のエラーの枠・親参照の読み込み・自己参照の輪・保存に入った行だけの受け入れ・親の間の移動・一覧の作り直しと、同じ行を持つ 2 つ以上の一覧・保存済みの行の主キーの打ち直し・画面専用の項目・setter の助けと生成の setter の一致）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/EditModelScenarios.BinaryVoFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.BinaryVoFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.BinaryVoFixture.Helpers.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.GeneratedFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.InMemoryFixture.Helpers.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.InMemoryFixture.SavedRows.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelHelperParity.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.Parents.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.ParentFill.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.Rings.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.SavedRows.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.RebuiltLists.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.ListPlaces.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.SavedElsewhere.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.StoredKeys.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarioRows.QueryFixture.Display.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarios.GeneratedFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarios.InMemoryFixture.cs`・`tests/QuickER.Tests/GeneratedFixture/EditModelScenarios.QueryFixture.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `table:ValueObjectScenarios`

- 名前：値オブジェクトの決まった形のシナリオ（呼び出し・参照の同一性・等値・初回使用）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.Conversion.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.Creation.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.Declared.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.Defined.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.Equality.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.Formatting.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarioRows.Members.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueObjectScenarios.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_01_ValueObjects.scriban`・`src/QuickER.Runtime`

### `table:ValueConversionGrid`

- 名前：値の変換の表（型 × 文字の形 × 3 つの入口〔値オブジェクトの TryCreateFrom・EditModel の入力欄・DB から読む口〕を、決めた時間帯とカルチャで流す）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/ValueConversionGrid.cs`・`tests/QuickER.Tests/GeneratedFixture/ValueConversionGridTests.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/StoredTextForms.cs`・`tests/QuickER.Tests/TestSupport/LocalTimeZoneScope.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_01_ValueObjects.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `table:DecimalRanges`

- 名前：精度とスケールの関係の表（値オブジェクトの検証・OpenAPI の説明書の範囲・インメモリの見本の値が、列に入る同じ範囲に収まる）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/DecimalRanges/DecimalRangeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_01_ValueObjects.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_11_OpenApi.scriban`・`src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.OpenApi.cs`・`src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.SampleData.cs`・`src/QuickER.Runtime`

### `table:JsonRoundTrips`

- 名前：列の型の全部 × 値の形の JSON の往復の表（エンティティの写しとリモートの通信が同じ値を返す）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/JsonRoundTrips/JsonRoundTripTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_01_ValueObjects.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime`

### `table:ForeignKeyReferentialActions`

- 名前：参照アクションと文字列表現の相互変換の表（SQL 表記の往復・表記ゆれの読み取り）
- テストのソース：`tests/QuickER.Tests/Model/ForeignKeyReferentialActionTests.cs`
- 範囲：`src/QuickER.Model/ForeignKeyReferentialAction.cs`

### `table:RelationshipSameForeignKey`

- 名前：同じ外部キーとみなす判定の契約の表（親と子の向き・列ペアの集合・多対多・列ペアの無い関係・候補そのもの）
- テストのソース：`tests/QuickER.Tests/Model/RelationshipSameForeignKeyTests.cs`
- 範囲：`src/QuickER.Model/Relationship.cs`

### `table:RelationshipLaneGeometry`

- 名前：同じ 2 表の間の線と自己参照のループの幾何の表（並び・表の大きさ・本数と向き・ループの本数）
- テストのソース：`tests/QuickER.Tests/Gui/ViewModels/RelationshipLaneGeometryTests.cs`
- 範囲：`src/QuickER.Gui/ViewModels/RelationshipViewModel.cs`・`src/QuickER.Gui/ViewModels/MainViewModel.cs`

### `table:RelationshipLaneHitTest`

- 名前：同じ 2 表の間の線と自己参照のループを実ウィンドウで 1 本ずつ選ぶ表（図の形 × 線）
- テストのソース：`tests/QuickER.Tests/Gui/Views/RelationshipLaneHitTestTests.cs`
- 範囲：`src/QuickER.Gui/ViewModels/RelationshipViewModel.cs`・`src/QuickER.Gui/MainWindow.xaml`

### `table:DiagramList`

- 名前：左のパネルのテーブルとリレーションの一覧の表（並び・絞り込み・出す制約名）
- テストのソース：`tests/QuickER.Tests/Gui/ViewModels/DiagramListRowTests.cs`
- 範囲：`src/QuickER.Gui/ViewModels/MainViewModel.DiagramList.cs`・`src/QuickER.Gui/ViewModels/RelationshipListItem.cs`

### `table:DiagramListWindow`

- 名前：左のパネルのテーブルとリレーションの一覧を実ウィンドウで見る表（選択・キー・視点・入力途中の値・仮想化）
- テストのソース：`tests/QuickER.Tests/Gui/Views/DiagramListWindowTests.cs`
- 範囲：`src/QuickER.Gui/MainWindow.DiagramList.cs`・`src/QuickER.Gui/MainWindow.xaml`

### `table:DatabaseObjectCard`

- 名前：プロパティパネルの「データベースにだけある設定」のカードの表（種類ごとの並びと行の文・題の件数・日時と DBMS の名前・実ウィンドウでの出す条件と開閉）
- テストのソース：`tests/QuickER.Tests/Gui/Views/DatabaseObjectCardTests.cs`
- 範囲：`src/QuickER.Gui/ViewModels/DatabaseObjectCard.cs`・`src/QuickER.Provider/DatabaseObjectText.cs`・`src/QuickER.Gui/Converters/DatabaseObjectCardConverter.cs`・`src/QuickER.Gui/MainWindow.xaml`

### `table:NameReplacement`

- 名前：名前の置換の判定の表（一括の一覧で選べる行と理由・古い名前が残った箇所）
- テストのソース：`tests/QuickER.Tests/Gui/ViewModels/NameReplacementTests.cs`
- 範囲：`src/QuickER.Gui/Services/NameReplacement.cs`・`src/QuickER.Gui/Services/RenameLeftovers.cs`・`src/QuickER.Gui/ViewModels/ReplaceNamesDialogViewModel.cs`

### `table:Converters`

- 名前：XAML の表示の値のコンバーターの表（反転のパラメーター・件数のしきい値・null の扱い）
- テストのソース：`tests/QuickER.Tests/Gui/Converters/ConverterRows.cs`・`tests/QuickER.Tests/Gui/Converters/ConverterTests.cs`
- 範囲：`src/QuickER.Gui/Converters/CountToVisibilityConverter.cs`・`src/QuickER.Gui/Converters/NullToBooleanConverter.cs`・`src/QuickER.Gui/Converters/NullToVisibilityConverter.cs`・`src/QuickER.AI.UI/BoolToVisibilityConverter.cs`

### `table:QueryToolFormatter`

- 名前：名前付きクエリのツールの結果の整形の表（MCP 面の英語の整形と、内蔵チャット面の UI の言語〔en・ja〕に追従する整形・改行は LF だけ）
- テストのソース：`tests/QuickER.Tests/Mcp.Tools/QueryToolFormatterRows.cs`・`tests/QuickER.Tests/Mcp.Tools/QueryToolFormatterTests.cs`
- 範囲：`src/QuickER.Mcp.Tools/QueryToolEnglishFormatter.cs`・`src/QuickER.AI.Chat/QueryToolLocalizedFormatter.cs`

### `table:FreshContextStatics`

- 名前：Provider の静的な集合の表（再構築で失われる属性の検出の正規表現・型表記の列定義の句の語・表のキーの比較の正規表現・正規型のトークンの種別名を、新しい読み込みの文脈とトルコ語のカルチャで型を初めて使って確かめる。語と種別名の一覧は表が正本で、製品の集合と食い違えば赤）
- テストのソース：`tests/QuickER.Tests/Provider/FreshContextStaticRows.cs`・`tests/QuickER.Tests/Provider/FreshContextStaticTests.cs`
- 範囲：`src/QuickER.Provider/TableRebuildAttributeDetector.cs`・`src/QuickER.Provider/SqlTypeText.cs`・`src/QuickER.Provider/SchemaTableEntry.cs`・`src/QuickER.Provider/CanonicalTypeToken.cs`

### `table:DdlEntrances`

- 名前：DDL をファイルへ書く入口の表（直接・GUI の書き出し・CLI の quicker ddl・MCP の generate_ddl が 5 方言で同じバイトを書き、生成器が断る図では出力先を変えない・図と違う方言を明示した CLI と MCP は GUI で対象 DBMS を切り替えて書き出した DDL と同じバイトを書き、変換を同じ列で名指しする・CLI と MCP の出力先の方針を隣の行で並べる＝拡張子・親フォルダ・1 行目の目印による上書きの判定と --force・図と方言の誤り・終わり方）
- テストのソース：`tests/QuickER.Tests/Cli/DdlEntranceRows.cs`・`tests/QuickER.Tests/Cli/DdlEntranceTests.cs`
- 範囲：`src/QuickER.Provider/DdlScriptFile.cs`・`src/QuickER.Provider/DiagramDialectSwitch.cs`・`src/QuickER.Cli/CliApp.cs`・`src/QuickER.Cli/DdlDialectSwitchOutput.cs`・`src/QuickER.Cli/CodeGenToolSet.cs`・`src/QuickER.Gui/Services/DiagramExportService.cs`

### `table:PostgreSqlQueryParameters`

- 名前：PostgreSQL のクエリのパラメータの束縛し直しの表（date の列と時刻つきの値・time の列と範囲の外の値と IN のリストは値の型へ、入る値と書き込みのコマンド〔SaveChanges・ExecuteUpdate の SET〕と ExecuteDelete の条件は列の型のまま）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/PostgreSqlQueryParameterInterceptorTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:SqlServerQueryParameters`

- 名前：SQL Server のクエリのパラメータの束縛し直しの表（decimal の列の桁の外・Unicode でない列と ASCII の外の文字・datetime と smalldatetime の読み戻せない値と範囲の外は値の型へ、入る値と SaveChanges と ExecuteUpdate の値は列の型のまま）
- テストのソース：`tests/QuickER.Tests/CodeGen.CSharp/SqlServerQueryParameterInterceptorTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:SqlServerTriggerCommands`

- 名前：トリガーのある表への EF Core の書き込みのコマンドの形の表（SQL Server の SaveChanges は OUTPUT を使わず書き込みの後の SELECT で版を読み戻し、ExecuteDelete・ExecuteUpdate は行数のインターセプターで文そのものの行数を返し、ほかのプロバイダ・生 SQL のコマンドは変えない）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/SqlServerTriggerCommandTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:TranslatorConversions`

- 名前：翻訳器の変換の表（QuickER 版の式の翻訳器が比べる 2 つの側に書いた変換を両方言でどう扱うか＝列の側の値を変えうる数の変換は名指しで断り、値の側は変換を当てて束縛する・日付部品の IN・列名の無い値の束縛の型）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/SqlExpressionTranslatorConversionTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_05_QueryPipeline.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`

### `table:StringMatchGuard`

- 名前：文字列一致のガードの表（共有ガードが C# の評価する位置の null のパターンだけを断るか＝短絡の右の項・条件演算子の枝・短絡の無い形・左が列を読む形・ガードの外の 2 引数の多重定義・DSL の生成メソッドを、投げるかどうかで C# と突き合わせる）
- テストのソース：`tests/QuickER.Tests/GeneratedFixture/QueryStringMatchGuardTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_05_QueryPipeline.scriban`

### `table:UserTriggerSqlServerGrid`

- 名前：SQL Server の保存の途中でトリガーか After フックの SQL が行を書く組と、保存を外のトランザクションで囲む組の全部（QuickER 版・EF Core 版と、それぞれのリモート）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/UserTriggerSqlServerGrid.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/UserTriggerSqlServerGridCauses.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/UserTriggerSqlServerGridNotGenerated.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/UserTriggerSqlServerGridRestored.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/UserTriggerSqlServerGridRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/UserTriggerSqlServerGridWorld.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/OuterScope.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.AspNetCore`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`

### `table:GraphSaveSqlServerOrder`

- 名前：子が 2 つの表に分かれるグラフの書く順の形（SQL Server の QuickER 版・EF Core 版と、それぞれのリモート）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/GraphSaveSqlServerOrderRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/GraphSaveSqlServerOrderWorld.cs`
- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.AspNetCore`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`

### `table:TranslatorParityPredicates`

- 名前：式の翻訳の述語の表（SQL Server・SQLite・インメモリと SQL Server・SQLite の EF Core 版の結果を C# の意味論と突き合わせる）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityPredicateRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityInMemoryRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityAdoSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityAdoSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/TranslatorParityEfCoreSqliteRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_05_QueryPipeline.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.Sqlite`

### `table:NamedQueryRawSql`

- 名前：名前付きクエリの自由 SQL の戻り形の表（QuickER 版と EF Core 版の SQLite・QuickER 版の SQL Server が同じ行を流す。SQL Server だけの行は生 SQL のバインダの IN の展開の置換の境界）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryRawSqlRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryRawSqlRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryRawSqlAdoSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryRawSqlEfCoreSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/NamedQueryRawSqlAdoSqlServerRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:RawSqlBinding`

- 名前：生 SQL の引数の束縛と結果の読み取りの表（QuickER 版の SQL Server・SQLite と EF Core 版の 5 方言が、目印・引用・型だけを差し替えて同じ行を流す）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingSqliteBackend.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingSqlServerBackend.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingPortableBackend.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingAdoSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingAdoSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingEfCoreSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingEfCoreSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingEfCorePostgreSqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingEfCoreMySqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingEfCoreOracleRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:RawSqlCommand`

- 名前：生 SQL の引数がドライバのコマンドになる形の表（文の書き換えの境界と、ドライバごとの名前・型。接続を開かない）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlCommandRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RawSqlBindingCommandRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.Runtime`

### `table:SqliteColumnEdge`

- 名前：SQLite の列の端の値の表（15 桁を超える decimal と long を超える ulong を、GetById・GetAll・Query・主キーの一覧・生 SQL のどの口でも同じ値に読む。QuickER 版の値オブジェクトあり・なしと EF Core 版が同じ行を流す）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SqliteColumnEdgeRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ValueConversionAdoSqliteColumnEdgePlainRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ValueConversionAdoSqliteColumnEdgeRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ValueConversionEfCoreSqliteColumnEdgeRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:SqliteStoredText`

- 名前：SQLite の列に文字列で保存された日時と経過時間の表（時差の無い日時は UTC と読み、日の区切りの無い 24 時以上の時刻は断る。エンティティ・射影・単一値のどの口でも、流した機械の時差に依らず同じ値に読む。QuickER 版と EF Core 版の、値オブジェクトあり・なしが同じ行を流す）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SqliteStoredTextRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SqliteStoredTextRuntimeTests.cs`・`tests/QuickER.Tests/TestSupport/ValuePools/StoredTextForms.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_01_ValueObjects.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:SqliteBinaryStream`

- 名前：SQLite の無制限バイナリ列の Stream の表（行の番号の別名と同じ名前の列 × 表の形 × 列に入っている値の種類ごとに、リポジトリ・Save フック・ローカルの行の口の読み書きが、名指した行だけに届くか）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SqliteBinaryStreamRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SqliteBinaryStreamScenario.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BinaryColumnAdoSqliteTableFormRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.Runtime.Sqlite`

### `table:SqlServerTextParameter`

- 名前：SQL Server の文字列の列の値を送るパラメータの型の表（ASCII の外の文字を含む値だけ nvarchar で送る。接続を開かない）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SqlServerCodePageTextRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/CrudParityAdoSqlServerTextParameterRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime.SqlServer`

### `table:SqlServerCodePageText`

- 名前：SQL Server の照合順序ごとの文字列の書き込みの表（日本語と UTF-8 の照合順序の列へ、書く口ごとに書いた文字がそのまま残り、その文字のキーで引ける）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SqlServerCodePageTextRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/CrudParityAdoSqlServerCodePageTextRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime.SqlServer`

### `table:SyncTriggerRecording`

- 名前：同期のトリガーの記録の表（ローカルの SQLite のトリガーが、書き込みの道ごとに行の状態の表へ何を残すか）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncTriggerRecordingRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncTriggerHarness.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportAdoSqliteTriggerRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`・`src/QuickER.Runtime.Sync`

### `table:SyncTriggerGuard`

- 名前：同期のトリガーの確認の表（包んだ接続ファクトリで開いて使う DB に外から何かが起きた後、次に開いた接続で確認のガードが何をするかと、生成された DI の登録 AddGeneratedSyncEngine が接続ファクトリを確認つきで包んで新しいエンジンを組むこと）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncTriggerGuardRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncTriggerGuardDiRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncTriggerHarness.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncEngineFixtureDevices.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportAdoSqliteTriggerRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.Sync`

### `table:SyncEngineFixed`

- 名前：新しいエンジンの決まった形の行（同じ DB の実行の直列化・保存フックの中の同期・空にした表・引数の検査と、主キーを変えた行と一意な値の回転の blob の運び方と、送信の決着の前の失敗の後の同期と、洗い替えの取得の失敗と、洗い替えと同期の後の再開点）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncEngineFixedRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncEngineFixedHarness.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncEngineFixtureDevices.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportAdoSqliteEngineRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`・`src/QuickER.Runtime.Sync`・`src/QuickER.Runtime.Sqlite`

### `table:SyncKeyPaging`

- 名前：版なしの同期の表のキー順ページングの表（主キーの型 × ページの境目の値ごとに、生成の直結の差分ソースが実 SQL Server の全行を順に 1 回ずつ読むか）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncKeyPagingRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportAdoSqlServerKeyPagingRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.Sync.cs`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.Sync`

### `table:SyncPlanExpectations`

- 名前：同期の差分と計画の期待の行（SyncPlan のエンジン〔SyncPlan/Fuzz・SyncPlan/CapabilityNet〕が流す。方言ごとの期待と実 DB の段の汎用の表明）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanExpectationRows.cs`
- 範囲：`src/QuickER.Provider/SchemaDiffService.cs`・`src/QuickER.Provider/SyncPlan.cs`・`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/Sync`

### `table:HeldBackOwnership`

- 名前：EF Core 版 Repository の 2 つめの文脈を戻した後の接続の持ち主の表（ドライバ × 文脈の作り方 × 貸し出しの形。DB に接続しない）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/HeldBackOwnershipRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/HeldBackOwnershipRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:EditModelRepositoryCheck`

- 名前：EditModel の参照チェック（1 行とコレクション）とコレクションの一括の一意性検証の表（保存先の行の値で組んだ Entity を、QuickER 版 SQLite・インメモリ・リモートの Repository が数える答え）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/EditModelRepositoryCheckRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/EditModelValidateUniquenessRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/EditModelValidateUniquenessQueryFixtureRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/EditModelValidateUniquenessAdoSqliteRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/EditModelValidateUniquenessInMemoryRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/EditModelValidateUniquenessRemoteAdoSqliteRuntimeTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban`・`src/QuickER.Runtime`

### `table:ConnectivityFailure`

- 名前：サーバーに届かない判定（RemoteConnectivity.IsUnreachable）とリモートの変更系の操作の結果不明の包み（WriteOutcomeUnknownException）の表（転送の失敗の起こし方 × 操作と、組み立てた例外の判定。DB に接続しない）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityFailureRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/RemoteTransportRemoteConnectivityRuntimeTests.cs`・`tests/QuickER.Tests.Integration/MisbehavingHttpServer.cs`・`tests/QuickER.Tests.Integration/ReservedClosedPort.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.Runtime`

### `table:DatabaseConnectivity`

- 名前：DB に届かない失敗（接続を開く段）に対する判定 RemoteConnectivity.IsUnreachable の表（ドライバ × 起こし方 × 操作と、ドライバが番号だけで知らせる失敗の番号の表 DatabaseConnectionErrors の見張り。DB のコンテナを使わない）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/DatabaseConnectivityRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityTargets.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityAdoSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCoreSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCorePostgreSqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCoreMySqlRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCoreOracleRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityRemoteRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityRemoteAdoSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityRemoteEfCoreSqlServerRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ServerErrorHookLog.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConcurrencyFixtureServerErrorHook.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityEfCoreOnlyFixtureServerErrorHook.cs`・`tests/QuickER.Tests.Integration/MisbehavingHttpServer.cs`・`tests/QuickER.Tests.Integration/ReservedClosedPort.cs`・`tests/QuickER.Tests.Integration/ReservedClosedPortTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_09_RemoteServer.scriban`・`src/QuickER.Runtime`

### `table:DatabaseStatement`

- 名前：DB に届いた後の失敗（文の段）に対する直結の書き込みの結果不明の包み WriteOutcomeUnknownException と判定 RemoteConnectivity.IsUnreachable と残る行の数の表（ドライバ × 起こし方 × 操作。DB のコンテナと TCP の中継を使う）
- テストのソース：`tests/QuickER.Tests.Integration/GeneratedRuntime/DatabaseStatementRows.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/DatabaseStatementDatabases.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/DatabaseStatementTargets.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/DatabaseStatementRuntimeTestsBase.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityAdoSqlServerStatementRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCoreSqlServerStatementRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCorePostgreSqlStatementRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCoreMySqlStatementRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCoreMySqlRelayRuntimeTests.cs`・`tests/QuickER.Tests.Integration/GeneratedRuntime/ConnectivityEfCoreOracleStatementRuntimeTests.cs`・`tests/QuickER.Tests.Integration/TcpRelay.cs`・`tests/QuickER.Tests.Integration/TcpRelayTests.cs`
- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban`・`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban`・`src/QuickER.Runtime`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.EntityFrameworkCore`

### `table:DatabaseObjectImport`

- 名前：取込が読む「データベースにだけある物」の表（物の形 × 5 方言。どの組も、出る物か出ない理由のちょうど一方を持ち、式と本文は一覧にも保存した図のファイルにも現れない）
- テストのソース：`tests/QuickER.Tests.Integration/Dialects/DatabaseObjectImportCell.cs`・`tests/QuickER.Tests.Integration/Dialects/DatabaseObjectImportRows.cs`・`tests/QuickER.Tests.Integration/Dialects/DatabaseObjectImportTests.cs`
- 範囲：`src/QuickER.Provider/DatabaseObjectCollector.cs`・`src/QuickER.Provider.SqlServer/SqlServerDatabaseObjectReader.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlDatabaseObjectReader.cs`・`src/QuickER.Provider.MySql/MySqlDatabaseObjectReader.cs`・`src/QuickER.Provider.Oracle/OracleDatabaseObjectReader.cs`・`src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs`

### `rule:reference-check-foreign-key-set-calls`

- 範囲：`src/QuickER.CodeGen.CSharp`

### `rule:model-dialect-lookups`

- 範囲：`src/QuickER.Model`

### `rule:sync-capabilities-initializers`

- 範囲：`src/QuickER.Provider/SyncDialectCapabilities.cs`

### `rule:dialects-project-references`

- 範囲：`src/QuickER.Dialects/QuickER.Dialects.csproj`

### `rule:schema-command-bypasses`

- 範囲：`src/QuickER.Provider.SqlServer/SqlServerSchemaImporter.cs`・`src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlSchemaImporter.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs`・`src/QuickER.Provider.MySql/MySqlSchemaImporter.cs`・`src/QuickER.Provider.MySql/MySqlSchemaSyncExecutor.cs`・`src/QuickER.Provider.Oracle/OracleSchemaImporter.cs`・`src/QuickER.Provider.Oracle/OracleSchemaSyncExecutor.cs`・`src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs`・`src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs`・`src/QuickER.Provider.SqlServer/SqlServerDatabaseObjectReader.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlDatabaseObjectReader.cs`・`src/QuickER.Provider.MySql/MySqlDatabaseObjectReader.cs`・`src/QuickER.Provider.Oracle/OracleDatabaseObjectReader.cs`

### `rule:schema-command-helper-uses`

- 範囲：`src/QuickER.Provider.SqlServer/SqlServerSchemaImporter.cs`・`src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlSchemaImporter.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs`・`src/QuickER.Provider.MySql/MySqlSchemaImporter.cs`・`src/QuickER.Provider.MySql/MySqlSchemaSyncExecutor.cs`・`src/QuickER.Provider.Oracle/OracleSchemaImporter.cs`・`src/QuickER.Provider.Oracle/OracleSchemaSyncExecutor.cs`・`src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs`・`src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs`・`src/QuickER.Provider.SqlServer/SqlServerDatabaseObjectReader.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlDatabaseObjectReader.cs`・`src/QuickER.Provider.MySql/MySqlDatabaseObjectReader.cs`・`src/QuickER.Provider.Oracle/OracleDatabaseObjectReader.cs`

### `rule:schema-sync-raw-rollbacks`

- 範囲：`src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs`・`src/QuickER.Provider.MySql/MySqlSchemaSyncExecutor.cs`・`src/QuickER.Provider.Oracle/OracleSchemaSyncExecutor.cs`・`src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs`

### `rule:schema-sync-rollback-helper-uses`

- 範囲：`src/QuickER.Provider.SqlServer/SqlServerSchemaSyncExecutor.cs`・`src/QuickER.Provider.PostgreSql/PostgreSqlSchemaSyncExecutor.cs`・`src/QuickER.Provider.Sqlite/SqliteSchemaSyncExecutor.cs`

### `rule:sync-name-comparison-tokens`

- 範囲：`src/QuickER.Provider/SchemaDiffService.cs`・`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/NameMatching.cs`・`src/QuickER.Provider/UniqueConstraintNaming.cs`・`src/QuickER.Provider/Sync`

### `rule:sync-type-deciding-column-copies`

- 範囲：`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/Sync`

### `rule:sync-selected-foreign-key-names`

- 範囲：`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/Sync`

### `rule:sync-exclusions-inside-stable-loop`

- 範囲：`src/QuickER.Provider`

### `rule:sync-plan-mark-owners`

- 範囲：`src/QuickER.Provider`

### `rule:sync-live-schema-single-source`

- 範囲：`src/QuickER.Provider/SyncPlanner.cs`・`src/QuickER.Provider/SyncPlanContext.cs`・`src/QuickER.Provider/Sync`

### `rule:sync-post-sync-schema-single-source`

- 範囲：`src/QuickER.Provider`

### `rule:provider-column-nullability-raw-reads`

- 範囲：`src/QuickER.Provider`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.Sqlite`

### `rule:logical-constraint-reads`

- 範囲：`src/QuickER.Provider`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.Sqlite`

### `rule:sqlite-file-connection-pooling-off`

- 範囲：`src/QuickER.Provider.Sqlite/SqliteFileConnections.cs`

### `rule:sqlite-file-connection-attach-limit`

- 範囲：`src/QuickER.Provider.Sqlite/SqliteFileConnections.cs`

### `rule:sql-name-text-name-sources`

- 範囲：`src/QuickER.Provider/SqlNameText.cs`

### `rule:sync-auxiliary-names-in-template`

- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`

### `rule:sync-auxiliary-trigger-names-in-template`

- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`

### `rule:sync-auxiliary-names-not-rebuild-prefix`

- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`

### `rule:sync-dedicated-connection-openers`

- 範囲：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban`

### `rule:sync-auxiliary-name-prefix-copies`

- 範囲：`src/QuickER.Provider`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.Sqlite`

### `rule:sync-scheduling-builds-steps-only`

- 範囲：`src/QuickER.Provider/Sync/Scheduling`・`src/QuickER.Provider/Sync/TableRebuilds`

### `rule:sync-assessment-rule-callers`

- 範囲：`src/QuickER.Provider`

### `rule:sync-assessment-builds-warnings-only`

- 範囲：`src/QuickER.Provider/Sync/Assessment`・`src/QuickER.Provider/Sync/StepPlanner.cs`・`src/QuickER.Provider/Sync/State/ConstraintState.cs`

### `rule:runtime-row-equality-lookups`

- 範囲：`src/QuickER.Runtime`・`src/QuickER.Runtime.AspNetCore`・`src/QuickER.Runtime.EntityFrameworkCore`・`src/QuickER.Runtime.InMemory`・`src/QuickER.Runtime.SqlServer`・`src/QuickER.Runtime.Sqlite`・`src/QuickER.Runtime.Sync`

### `rule:mutation-safe-mode-jump-guards`

- 範囲：`src/QuickER.CodeGen.CSharp`・`src/QuickER.Model`・`src/QuickER.Provider`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.Sqlite`

### `rule:dialog-owner-resolve-uses`

- 範囲：`src/QuickER.Gui.Common/WpfFileDialogService.cs`・`src/QuickER.Gui.Common/MessageBoxDialogService.cs`・`src/QuickER.Gui/Services/IAppDialogService.cs`・`src/QuickER.CodeGen.UI/ICSharpGenerationDialogPresenter.cs`・`src/QuickER.CodeGen.UI/IQueryDefinitionDialogPresenter.cs`・`src/QuickER.Db.UI/IDbConnectionDialogPresenter.cs`・`src/QuickER.Db.UI/ISchemaSyncDialogPresenter.cs`・`src/QuickER.Gui/App.xaml.cs`

### `rule:file-dialog-ownerless-shows`

- 範囲：`src/QuickER.Gui.Common/WpfFileDialogService.cs`

### `rule:message-box-owner-resolver-copies`

- 範囲：`src/QuickER.Gui.Common/MessageBoxDialogService.cs`

### `rule:app-shutdown-mode-declaration`

- 範囲：`src/QuickER.Gui/App.xaml`

### `rule:app-shutdown-mode-overrides`

- 範囲：`src/QuickER.Gui/App.xaml.cs`

### `rule:app-main-window-assignment`

- 範囲：`src/QuickER.Gui/App.xaml.cs`

### `rule:app-feature-module-shutdown-uses`

- 範囲：`src/QuickER.Gui/App.xaml.cs`

### `rule:app-feature-module-shutdown-bypasses`

- 範囲：`src/QuickER.Gui/App.xaml.cs`

### `rule:app-ui-crash-handler-uses`

- 範囲：`src/QuickER.Gui/App.xaml.cs`

### `rule:app-ui-crash-handler-bypasses`

- 範囲：`src/QuickER.Gui/App.xaml.cs`

### `rule:program-single-instance-uses`

- 範囲：`src/QuickER.Gui/Program.cs`

### `rule:program-single-instance-bypasses`

- 範囲：`src/QuickER.Gui/Program.cs`

### `rule:tool-argument-parsing-owners`

- 範囲：`src/QuickER.Mcp/ToolArguments.cs`・`src/QuickER.Model/RelationshipType.cs`・`src/QuickER.Model/Relationship.cs`

### `rule:mcp-tools-column-nullability-raw-reads`

- 範囲：`src/QuickER.Mcp.Tools`

### `rule:chat-engine-tool-invocation-uses`

- 範囲：`src/QuickER.AI/ChatTurnEngine.cs`・`src/QuickER.AI/ClaudeCodeChatEngine.cs`・`src/QuickER.AI/CodexChatEngine.cs`・`src/QuickER.AI/CopilotChatEngine.cs`

### `rule:chat-engine-tool-invocation-copies`

- 範囲：`src/QuickER.AI/ChatTurnEngine.cs`・`src/QuickER.AI/ClaudeCodeChatEngine.cs`・`src/QuickER.AI/CodexChatEngine.cs`・`src/QuickER.AI/CopilotChatEngine.cs`

### `rule:database-objects-not-read`

- 範囲：`src/QuickER.Provider`・`src/QuickER.Provider.MySql`・`src/QuickER.Provider.Oracle`・`src/QuickER.Provider.PostgreSql`・`src/QuickER.Provider.SqlServer`・`src/QuickER.Provider.Sqlite`

## 横断の守り

src 全体か src の外を読む守り。単位の守りには数えない（数えると全単位が守りありになる）。

| 名前 | 読む範囲 |
|---|---|
| `Guard/SourceRules` | src・tests |
| `Guard/Parity` | docs・CHANGELOG.md・CHANGELOG.ja.md・.github/workflows・src |
| `Guard/Phrases` | src・samples |
| `rule:app-data-redirect-in-product` | src/**/*.cs |
| `rule:app-data-isolation-fixture` | tests/QuickER.Tests/**/*.cs |
| `rule:app-data-path-lookups` | src/**/*.cs（除外 1 件） |
| `rule:mock-project-build-calls` | src/**/*.cs（除外 1 件） |
| `rule:path-name-checks` | src/**/*.cs（除外 1 件） |
| `rule:utf8-encoding-creations` | src/**/*.cs（除外 1 件） |
| `rule:path-prefix-comparisons` | src/**/*.cs（除外 1 件） |
| `rule:process-launches` | src/**/*.cs（除外 1 件） |
| `rule:process-launch-create-process-starts` | src/**/*.cs（除外 1 件） |
| `rule:raw-file-writes` | src/**/*.cs（除外 1 件） |
| `rule:constraint-name-safe-rule-copies` | src/**/*.cs（除外 21 件） |
| `rule:constraint-name-default-compositions` | src/**/*.cs（除外 21 件） |
| `rule:unique-constraint-synthesize-name-calls` | src/**/*.cs（除外 20 件） |
| `rule:view-model-name-apply-calls` | src/**/*.cs（除外 20 件） |
| `rule:schema-name-comparisons` | src/**/*.cs（除外 21 件） |
| `rule:dialect-name-literals` | src/**/*.cs（除外 1 件） |
| `rule:schema-qualified-name-dot-splits` | src/**/*.cs（除外 31 件） |
| `rule:name-control-character-copies` | src/**/*.cs（除外 20 件） |
| `rule:column-nullability-copies` | src/**/*.cs（除外 21 件） |
| `rule:numeric-interpolation-culture` | src/**/*.cs（除外 26 件） |
| `rule:sql-comment-unsanitized-holes` | src/**/*.cs（除外 27 件） |
| `rule:schema-import-warning-kind-branches` | src/**/*.cs（除外 1 件） |
| `rule:sqlite-file-connection-creations` | src/**/*.cs（除外 1 件） |
| `rule:sqlite-script-executions` | src/**/*.cs（除外 29 件） |
| `rule:sqlite-master-sql-reads` | src/**/*.cs（除外 29 件） |
| `rule:sync-step-planner-callers` | src/**/*.cs |
| `rule:sync-primary-key-name` | src/**/*.cs |
| `rule:diagram-type-conversion-apply-callers` | src/**/*.cs |
| `rule:template-transaction-using` | src/**/*.scriban |
| `rule:template-cascade-children-callers` | src/**/*.scriban |
| `rule:source-invisible-characters-src` | src/**/*.cs |
| `rule:source-invisible-characters-tests` | tests/**/*.cs |
| `rule:cjk-range-copies` | tests/**/*.cs |
| `rule:regex-ignore-case-culture` | src/**/*.cs |
| `rule:regex-digit-classes` | src/**/*.cs |
| `rule:ef-core-provider-cache-limit` | tests/**/*.cs（除外 40 件） |
| `rule:window-activation-collection` | tests/QuickER.Tests/**/*.cs（除外 3 件） |
| `rule:window-activation-markers` | tests/QuickER.Tests/AI.Chat/AiChatDialogApiKeyBoxTests.cs・tests/QuickER.Tests/Gui/Behaviors/CanvasViewportBehaviorSpaceKeyTests.cs・tests/QuickER.Tests/Gui/Views/PropertyPanelMemoEditTests.cs |
| `rule:thread-pool-delivery-collection` | tests/QuickER.Tests/**/*.cs（除外 8 件） |
| `rule:thread-pool-delivery-markers` | tests/QuickER.Tests/Gui/Services/DocumentFileWatcherTests.cs・tests/QuickER.Tests/Gui/Services/SingleInstanceGuardTests.cs・tests/QuickER.Tests/AI.UI/EngineShutdownTests.cs・tests/QuickER.Tests/AI.Chat/AiChatDialogForceCloseTests.cs・tests/QuickER.Tests/AI.Chat/ChatDialogRows.Shutdown.cs |
| `rule:synthetic-input-isolation` | tests/QuickER.Tests/**/*.cs（除外 4 件） |
| `rule:synthetic-input-markers` | tests/QuickER.Tests/Gui/Behaviors/CanvasInputHarness.cs・tests/QuickER.Tests/Gui/Behaviors/CanvasViewportBehaviorSpaceKeyTests.cs・tests/QuickER.Tests/Gui/Behaviors/DragBehaviorTests.cs・tests/QuickER.Tests/Gui/Views/ColumnGridDeleteKeyTests.cs |
| `rule:gui-test-foreground-activation` | tests/QuickER.Tests/**/*.cs |
| `rule:wpf-main-window-creations` | tests/QuickER.Tests/**/*.cs |
| `rule:direct-roslyn-parses` | tests/**/*.cs |
| `rule:test-host-server-gc` | tests/QuickER.Tests/QuickER.Tests.csproj |
| `rule:test-temp-folder-root-copies` | tests/**/*.cs |
| `rule:sqlserver-create-database-entry` | tests/QuickER.Tests.Integration/**/*.cs |
| `rule:value-edge-literal-copies` | 値を受ける部分（ValuePoolUseDeclarations）のテストのソース |
| `rule:datagrid-row-edits` | src/**/*.xaml |
| `rule:behavior-input-reads` | src/**/*.cs（除外 1 件） |
| `rule:behavior-visual-ancestor-copies` | src/**/*.cs（除外 1 件） |
| `rule:application-main-window-reads` | src/**/*.cs（除外 20 件） |
| `rule:tool-argument-parsing-copies` | src/**/*.cs |
| `rule:tool-relationship-names` | src/**/*.cs |
| `rule:newer-format-warning-text` | src/**/*.cs |
| `rule:comment-test-names-src` | src/**/*.cs |
| `rule:comment-test-names-templates` | src/**/*.scriban |
| `rule:comment-test-names-workflows` | .github/workflows/**/*.yml |
| `rule:comment-test-names-scripts` | scripts/**/*.ps1 |
| `rule:doc-comment-trailing-period-src` | src/**/*.cs（除外 20 件） |
| `rule:doc-comment-trailing-period-tests` | tests/**/*.cs（除外 40 件） |
| `rule:doc-comment-remarks-para-period-src` | src/**/*.cs（除外 20 件） |
| `rule:doc-comment-remarks-para-period-tests` | tests/**/*.cs（除外 40 件） |
| `rule:doc-comment-remarks-loose-period-src` | src/**/*.cs（除外 20 件） |
| `rule:doc-comment-remarks-loose-period-tests` | tests/**/*.cs（除外 40 件） |
| `rule:comment-claude-md-headings-src` | src/**/*.cs |
| `rule:comment-claude-md-headings-tests` | tests/**/*.cs |
| `rule:string-claude-md-headings-tests` | tests/**/*.cs |
| `rule:comment-claude-md-headings-workflows` | .github/workflows/**/*.yml |
| `rule:comment-claude-md-headings-scripts` | scripts/**/*.ps1 |
| `rule:known-divergence-named` | tests/**/*.cs（除外 70 件） |
| `rule:conservative-side-names-decision` | tests/**/*.cs（除外 70 件） |
| `rule:template-sqlite-row-number-alias` | src/**/*.scriban |
| `rule:sync-plan-context-readers` | src/**/*.cs（除外 27 件） |
| `rule:table-schema-diagram-readers` | src/**/*.cs |
| `rule:table-schema-capability-readers` | src/**/*.cs |
| `rule:table-schema-null-arguments` | src/**/*.cs |
| `rule:table-schema-default-name-literals` | src/**/*.cs（除外 1 件） |
| `rule:table-schema-diagram-creations` | src/**/*.cs |
| `parity:licensing-mit-row` | 正本と写しの照合 |
| `parity:licensing-ja-mit-row` | 正本と写しの照合 |
| `parity:license-nc-scope-holds-nc-packages` | 正本と写しの照合 |
| `parity:license-nc-scope-lists-existing-non-mit-projects` | 正本と写しの照合 |
| `parity:docs-er-editor-entity-wording` | 正本と写しの照合 |
| `parity:save-hook-history-example-en` | 正本と写しの照合 |
| `parity:save-hook-history-example-ja` | 正本と写しの照合 |
| `parity:changelog-unreleased-entries-within-limits` | 正本と写しの照合 |
| `parity:changelog-0-4-0-entries-within-limits` | 正本と写しの照合 |
| `parity:changelog-entry-limits-probe-ja` | 正本と写しの照合 |
| `parity:changelog-entry-limits-probe-en` | 正本と写しの照合 |
| `parity:changelog-entry-limits-probe-empty-unreleased` | 正本と写しの照合 |
| `parity:ci-paths-ignore-forms-probe` | 正本と写しの照合 |
| `parity:ci-paths-ignore-globs-probe` | 正本と写しの照合 |
| `parity:ci-test-filters-cover-probe` | 正本と写しの照合 |
| `parity:ci-test-filters-calls-probe` | 正本と写しの照合 |
| `parity:claude-md-index-lines-within-limits` | 正本と写しの照合 |
| `parity:claude-md-index-limits-probe` | 正本と写しの照合 |
| `parity:claude-md-files-within-limits` | 正本と写しの照合 |
| `parity:claude-md-file-limits-probe` | 正本と写しの照合 |
| `parity:claude-md-split-headings-match-index` | 正本と写しの照合 |
| `parity:claude-md-split-headings-probe` | 正本と写しの照合 |
| `parity:doc-links-resolve` | 正本と写しの照合 |
| `parity:doc-links-probe` | 正本と写しの照合 |
| `parity:class-diagram-value-objects-edges` | 正本と写しの照合 |
| `parity:class-diagram-value-objects-runtime-edges` | 正本と写しの照合 |
| `parity:class-diagram-value-objects-uniform` | 正本と写しの照合 |
| `parity:class-diagram-value-objects-nodes` | 正本と写しの照合 |
| `parity:class-diagram-value-objects-constraints-and-members` | 正本と写しの照合 |
| `parity:class-diagram-value-objects-ja-matches-en` | 正本と写しの照合 |
| `parity:class-diagram-entity-edit-model-mapper-edges` | 正本と写しの照合 |
| `parity:class-diagram-entity-edit-model-mapper-runtime-edges` | 正本と写しの照合 |
| `parity:class-diagram-entity-edit-model-mapper-uniform` | 正本と写しの照合 |
| `parity:class-diagram-entity-edit-model-mapper-nodes` | 正本と写しの照合 |
| `parity:class-diagram-entity-edit-model-mapper-constraints-and-members` | 正本と写しの照合 |
| `parity:class-diagram-entity-edit-model-mapper-ja-matches-en` | 正本と写しの照合 |
| `parity:class-diagram-repositories-edges` | 正本と写しの照合 |
| `parity:class-diagram-repositories-runtime-edges` | 正本と写しの照合 |
| `parity:class-diagram-repositories-uniform` | 正本と写しの照合 |
| `parity:class-diagram-repositories-nodes` | 正本と写しの照合 |
| `parity:class-diagram-repositories-constraints-and-members` | 正本と写しの照合 |
| `parity:class-diagram-repositories-ja-matches-en` | 正本と写しの照合 |
| `parity:class-diagram-markers` | 正本と写しの照合 |
| `parity:class-diagram-parse-probe` | 正本と写しの照合 |
| `parity:class-diagram-compare-probe` | 正本と写しの照合 |
| `parity:flow-diagram-markers` | 正本と写しの照合 |
| `parity:flow-diagram-graph-save-flow-ja-matches-en` | 正本と写しの照合 |
| `parity:flow-diagram-graph-save-before-hooks-ja-matches-en` | 正本と写しの照合 |
| `parity:flow-diagram-graph-save-after-hooks-ja-matches-en` | 正本と写しの照合 |
| `parity:flow-diagram-graph-save-refusals` | 正本と写しの照合 |
| `parity:flow-diagram-graph-save-refused-boxes` | 正本と写しの照合 |
| `parity:save-table-markers` | 正本と写しの照合 |
| `parity:save-table-examples-en` | 正本と写しの照合 |
| `parity:save-table-examples-ja` | 正本と写しの照合 |
| `parity:save-table-same-row-en` | 正本と写しの照合 |
| `parity:save-table-same-row-ja` | 正本と写しの照合 |
| `parity:save-table-same-row-marked-by-hook-en` | 正本と写しの照合 |
| `parity:save-table-same-row-marked-by-hook-ja` | 正本と写しの照合 |
| `parity:save-table-parent-and-child-en` | 正本と写しの照合 |
| `parity:save-table-parent-and-child-ja` | 正本と写しの照合 |
| `parity:save-table-deleted-row-named-en` | 正本と写しの照合 |
| `parity:save-table-deleted-row-named-ja` | 正本と写しの照合 |
| `parity:save-table-handover-en` | 正本と写しの照合 |
| `parity:save-table-handover-ja` | 正本と写しの照合 |
| `parity:graph-save-docs-probe` | 正本と写しの照合 |
| `parity:docs-refused-names-single` | 正本と写しの照合 |
| `parity:docs-refused-names-every-condition` | 正本と写しの照合 |
| `parity:docs-refused-names-spellings` | 正本と写しの照合 |
| `parity:docs-refused-names-single-ja-matches-en` | 正本と写しの照合 |
| `parity:docs-refused-names-combinations` | 正本と写しの照合 |
| `parity:docs-refused-names-combinations-cover-tables` | 正本と写しの照合 |
| `parity:docs-refused-names-combinations-ja-matches-en` | 正本と写しの照合 |
| `parity:nightly-actions-pinned-like-other-workflows` | 正本と写しの照合 |
| `parity:nightly-jobs` | 正本と写しの照合 |
| `parity:nightly-job-test-commands` | 正本と写しの照合 |
| `parity:nightly-job-engine-profile` | 正本と写しの照合 |
| `parity:release-vpk-version` | 正本と写しの照合 |
| `parity:release-vpk-pack-runtime` | 正本と写しの照合 |
| `parity:pack-velopack-vpk-pack-runtime` | 正本と写しの照合 |
| `parity:test-projects-run-on-mtp` | 正本と写しの照合 |
| `parity:test-project-files-skip-build-leftovers` | 正本と写しの照合 |
| `parity:workflow-test-commands-use-mtp-options` | 正本と写しの照合 |
| `parity:workflow-test-telemetry-opt-out` | 正本と写しの照合 |
| `parity:mutation-actions-pinned-like-other-workflows` | 正本と写しの照合 |
| `parity:mutation-actions-pinned-by-sha` | 正本と写しの照合 |
| `parity:mutation-targets-match-stryker-configs` | 正本と写しの照合 |
| `parity:stryker-tests-only-solution-projects` | 正本と写しの照合 |
| `parity:stryker-mutate-globs-match-files` | 正本と写しの照合 |
| `parity:stryker-mutate-scopes-cover-each-file-once` | 正本と写しの照合 |
| `parity:stryker-sync-planner-files-run-with-integration` | 正本と写しの照合 |
| `parity:stryker-configs-report-only` | 正本と写しの照合 |
| `parity:stryker-docker-fixtures-honor-skip` | 正本と写しの照合 |
| `parity:mutation-script-variables-match-test-constants` | 正本と写しの照合 |
| `parity:mutation-script-test-namespaces-exist` | 正本と写しの照合 |
| `parity:mutation-script-excluded-test-classes-exist` | 正本と写しの照合 |
| `parity:mutation-static-initialization-scope-matches-stryker` | 正本と写しの照合 |
| `parity:resx-ja-key-sets` | 正本と写しの照合 |
| `parity:resx-ja-satellites` | 正本と写しの照合 |
| `parity:resx-accessor-properties` | 正本と写しの照合 |
| `parity:resx-screen-entity-wording` | 正本と写しの照合 |
| `parity:config-schema-keys-match-options` | 正本と写しの照合 |
| `parity:config-schema-enum-allowed-values` | 正本と写しの照合 |
| `parity:cli-config-keys-match-options` | 正本と写しの照合 |
| `parity:cli-config-keys-match-schema` | 正本と写しの照合 |
| `parity:generation-settings-keys-match-options` | 正本と写しの照合 |
| `parity:mock-project-package-ids` | 正本と写しの照合 |
| `parity:mock-project-package-versions` | 正本と写しの照合 |
| `parity:integration-container-collections-ordered` | 正本と写しの照合 |
| `parity:not-generated-references-are-declared` | 正本と写しの照合 |
| `parity:sync-selection-rules-table-complete` | 正本と写しの照合 |
| `parity:sync-selection-rules-declarations-probe` | 正本と写しの照合 |
| `parity:sync-selection-rules-entries-probe` | 正本と写しの照合 |
| `parity:sync-rebuild-declarations-table-complete` | 正本と写しの照合 |
| `parity:sync-rebuild-declarations-declarations-probe` | 正本と写しの照合 |
| `parity:sync-rebuild-declarations-entries-probe` | 正本と写しの照合 |
| `parity:sync-assessment-rules-table-complete` | 正本と写しの照合 |
| `parity:sync-assessment-rules-declarations-probe` | 正本と写しの照合 |
| `parity:sync-assessment-rules-entries-probe` | 正本と写しの照合 |
| `parity:sync-step-switches-cover-every-step-type` | 正本と写しの照合 |
| `parity:sync-step-switches-declarations-probe` | 正本と写しの照合 |
| `parity:sync-step-switches-entries-probe` | 正本と写しの照合 |
| `parity:sync-step-name-members-declared` | 正本と写しの照合 |
| `parity:sync-step-name-members-probe` | 正本と写しの照合 |
| `parity:sync-plan-context-members-declared` | 正本と写しの照合 |
| `english:neutral-resx-values` | 英語の文言の照合 |
| `english:sample-files` | 英語の文言の照合 |
| `english:tool-definitions-er-diagram-catalog` | 英語の文言の照合 |
| `english:tool-definitions-mock-folder-design` | 英語の文言の照合 |
| `english:tool-definitions-mock-emit-file` | 英語の文言の照合 |
| `english:tool-definitions-codegen-toolset` | 英語の文言の照合 |
| `english:mcp-server-instructions` | 英語の文言の照合 |
| `english:query-tool-english-formatter` | 英語の文言の照合 |
| `english:config-schema-catalog` | 英語の文言の照合 |
| `english:query-tool-localized-formatter-english` | 英語の文言の照合 |
| `english:mock-project-agent-prompts-wpf` | 英語の文言の照合 |
| `english:mock-project-api-key-prompts-wpf` | 英語の文言の照合 |
| `english:mock-project-readme-wpf` | 英語の文言の照合 |
| `english:mock-project-agent-prompts-blazor` | 英語の文言の照合 |
| `english:mock-project-api-key-prompts-blazor` | 英語の文言の照合 |
| `english:mock-project-readme-blazor` | 英語の文言の照合 |
| `english:mock-project-continuation-nudge` | 英語の文言の照合 |
| `english:mock-project-schema-description` | 英語の文言の照合 |
| `phrase:er-design-common-principles-ja` | 必須の文言の照合 |
| `phrase:er-design-common-principles-en` | 必須の文言の照合 |
| `phrase:er-design-chat-instructions-template-en` | 必須の文言の照合 |
| `phrase:er-design-chat-instructions-template-ja` | 必須の文言の照合 |
| `phrase:er-design-response-language-rule-ja` | 必須の文言の照合 |
| `phrase:er-design-response-language-rule-en` | 必須の文言の照合 |
| `phrase:design-guidelines-chat-prompt-en` | 必須の文言の照合 |
| `phrase:design-guidelines-chat-prompt-ja` | 必須の文言の照合 |
| `phrase:design-guidelines-mcp-server-instructions` | 必須の文言の照合 |
| `phrase:mock-folder-design-system-prompt-en` | 必須の文言の照合 |
| `phrase:mock-folder-design-system-prompt-ja` | 必須の文言の照合 |
| `phrase:mock-folder-design-codex-instructions-en` | 必須の文言の照合 |
| `phrase:mock-folder-design-response-language-en` | 必須の文言の照合 |
| `phrase:mock-folder-design-response-language-ja` | 必須の文言の照合 |

## 守りの無い領域

どの守りの範囲にも入らない単位と理由。Pending はエンジン・表で埋める候補、Accepted はエンジン・表で守る対象でないと判断したもの。

| 単位 | 分類 | エンジン・表の外のテスト | 理由 |
|---|---|---|---|
| `src/QuickER.Gui/Views` | Accepted | 単体の手書きのテストだけ（`tests/QuickER.Tests/Gui/Views`） | ダイアログ（バージョン情報・印刷の設定）の code-behind とカードの枠の描画。仕様の軸を持つ状態は ViewModel にあり、エンジンはそちらを守る。画面の振る舞いは手書きの画面のテストが守る |
