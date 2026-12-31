# 生成コードのランタイムの機能 × 実装先の行列

<!-- 生成物（RuntimeTestMatrixTests が宣言から作る）。手で直さない。書き直し（リポジトリ直下・PowerShell）：$env:QUICKER_REGEN_FIXTURES=1; dotnet test tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj --filter "FullyQualifiedName~RuntimeMatrixDrift"; $env:QUICKER_REGEN_FIXTURES=$null -->

生成コードのランタイムのテスト（tests/QuickER.Tests.Integration）を、機能ごとに実装先ごとの担当のテストのクラス・エンジンと、担当でないセルの理由で並べる。
出どころはテストのクラスの RuntimeCell 属性・実装先を比べるエンジンの登録（RuntimeMatrixEngines）・行の表（RuntimeMatrixRows）。

## 実装先

| 実装先 | 見出し | 生成の実装 | 方言 |
|---|---|---|---|
| `AdoSqlServer` | QuickER 版 SQL Server | QuickER 版 Repository（ADO.NET を直接使う生成の実装） | sqlserver |
| `AdoSqlite` | QuickER 版 SQLite | QuickER 版 Repository（ADO.NET を直接使う生成の実装） | sqlite |
| `EfCoreSqlServer` | EF Core SQL Server | EF Core 版 Repository | sqlserver |
| `EfCoreSqlite` | EF Core SQLite | EF Core 版 Repository | sqlite |
| `EfCorePostgreSql` | EF Core PostgreSQL | EF Core 版 Repository | postgresql |
| `EfCoreMySql` | EF Core MySQL | EF Core 版 Repository | mysql |
| `EfCoreOracle` | EF Core Oracle | EF Core 版 Repository | oracle |
| `InMemory` | インメモリ | インメモリ Repository | — |
| `Remote` | リモート | HTTP クライアント＋生成サーバー（in-process の Kestrel） | — |

## セルの語

| 語 | 意味 |
|---|---|
| 担当 | 担当のテストのクラスかエンジンがある |
| 担当（サーバー：…） | リモートの担当。HTTP クライアントの裏のサーバーの実装先を並べる（リポジトリなし＝転送だけのスタブ・HTTP を使わない検査） |
| 担当（作らない形 n） | 担当だが、生成器が作らないと宣言した形（作らない形の宣言）が n 個このセルの守りを外す。直す区切りのある形があれば「作らない形 n・Pending m」と数を分ける。詳細の節で形を名指す |
| 空き（区切り） | まだ検証していない。括弧は直す区切り（決まっていなければきっかけ待ち） |
| 割り切り | 意図して検証しない（根拠の docs か CLAUDE.md の見出しを添える） |
| 非該当 | その組み合わせが原理的に成り立たない |

## 行列

| 機能 | QuickER 版 SQL Server | QuickER 版 SQLite | EF Core SQL Server | EF Core SQLite | EF Core PostgreSQL | EF Core MySQL | EF Core Oracle | インメモリ | リモート |
|---|---|---|---|---|---|---|---|---|---|
| `CrudParity` | 担当 | 担当 | 担当 | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `Concurrency` | 担当 | 非該当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 担当 | 担当（サーバー：QuickER 版 SQL Server・インメモリ・リポジトリなし） |
| `EditModelSave` | 担当 | 非該当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 担当 | 担当（サーバー：QuickER 版 SQL Server・インメモリ） |
| `ConcurrencyVo` | 担当 | 非該当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 担当 | 担当（サーバー：QuickER 版 SQL Server・EF Core SQL Server・インメモリ） |
| `SaveHook` | 担当 | 担当 | 担当 | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQL Server・QuickER 版 SQLite・EF Core SQLite） |
| `BinaryColumn` | 担当 | 担当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQL Server・EF Core SQLite・リポジトリなし） |
| `BinaryColumnEditModel` | 空き（きっかけ待ち） | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 担当 | 非該当 |
| `UniquenessCheck` | 担当 | 担当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite） |
| `UniquenessEnforcement` | 非該当 | 担当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `ReferenceCheck` | 担当 | 担当 | 担当 | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `IncludeGraph` | 担当 | 担当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 非該当 |
| `GraphSave` | 担当 | 担当（作らない形 1・Pending 1） | 担当 | 担当（作らない形 1・Pending 1） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当（作らない形 1・Pending 1） | 担当（サーバー：QuickER 版 SQL Server・QuickER 版 SQLite・EF Core SQL Server・EF Core SQLite／作らない形 1・Pending 1） |
| `BackendParity` | 担当（作らない形 11・Pending 1） | 担当（作らない形 21・Pending 2） | 担当（作らない形 11・Pending 1） | 担当（作らない形 21・Pending 2） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当（作らない形 23・Pending 2） | 担当（サーバー：QuickER 版 SQL Server・QuickER 版 SQLite・EF Core SQL Server・EF Core SQLite／作らない形 29・Pending 2） |
| `EfCoreExecutionStrategy` | 非該当 | 非該当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 非該当 | 非該当 |
| `HeldBackOwnership` | 非該当 | 非該当 | 担当 | 担当 | 担当 | 担当 | 担当 | 非該当 | 非該当 |
| `IgnoredWrite` | 非該当 | 担当 | 非該当 | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 非該当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `UserTrigger` | 担当 | 担当 | 担当 | 担当 | 担当 | 担当 | 担当 | 非該当 | 担当（サーバー：QuickER 版 SQL Server・QuickER 版 SQLite・EF Core SQL Server・EF Core SQLite） |
| `IncludeGraphSelfReference` | 担当 | 担当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 非該当 |
| `NamedQuery` | 担当（作らない形 6・Pending 1） | 担当（作らない形 7） | 担当（作らない形 7・Pending 1） | 担当（作らない形 9） | 担当（作らない形 9） | 担当（作らない形 7） | 担当（作らない形 6） | 担当（作らない形 6） | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `NamedQueryInclude` | 担当 | 担当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `NamedQueryOptionalParameter` | 担当 | 担当 | 担当 | 担当 | 担当 | 担当 | 担当 | 担当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `NamedQueryRawSql` | 担当 | 担当 | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 非該当 | 担当（サーバー：QuickER 版 SQLite・EF Core SQLite） |
| `RawSqlBinding` | 担当 | 担当 | 担当 | 担当 | 担当 | 担当 | 担当 | 非該当 | 非該当 |
| `TranslatorOperator` | 担当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 |
| `ValueObjectStringMatch` | 担当 | 担当 | 空き（きっかけ待ち） | 担当 | 担当 | 担当 | 担当 | 担当 | 非該当 |
| `TranslatorParity` | 担当（作らない形 13・Pending 9） | 担当（作らない形 11・Pending 7） | 担当（作らない形 13・Pending 9） | 担当（作らない形 11・Pending 7） | 担当（作らない形 11・Pending 7） | 担当（作らない形 12・Pending 7） | 担当（作らない形 12・Pending 7） | 担当（作らない形 11・Pending 7） | 非該当 |
| `SchemaBootstrap` | 担当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 |
| `MultiTarget` | 担当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） |
| `MultiTargetRowVersion` | 担当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） |
| `ComputedColumn` | 担当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 空き（きっかけ待ち） |
| `IdentityColumn` | 担当 | 非該当 | 担当 | 非該当 | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 非該当 | 担当（サーバー：EF Core SQL Server） |
| `ColumnTypeRole` | 空き（きっかけ待ち） | 担当（作らない形 3） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当（作らない形 4） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当（作らない形 1） | 空き（きっかけ待ち） |
| `ConditionRewrite` | 担当（作らない形 4） | 担当（作らない形 3） | 担当（作らない形 3） | 担当（作らない形 4） | 担当（作らない形 3） | 担当（作らない形 3） | 担当（作らない形 3） | 担当（作らない形 3） | 非該当 |
| `SyncSupport` | 担当（作らない形 22・Pending 3） | 担当（作らない形 19・Pending 3） | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 担当（サーバー：QuickER 版 SQL Server・QuickER 版 SQLite・リポジトリなし／作らない形 20・Pending 3） |
| `SyncRefresh` | 担当（作らない形 2） | 担当（作らない形 2） | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 担当（サーバー：QuickER 版 SQLite／作らない形 2） |
| `DialectPortability` | 非該当 | 非該当 | 空き（きっかけ待ち） | 担当 | 担当 | 担当 | 担当 | 非該当 | 非該当 |
| `EditModelValidateUniqueness` | 担当 | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite） |
| `EditModelCheckReferences` | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite） |
| `EditModelCollectionUniqueness` | 空き（きっかけ待ち） | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 担当 | 担当（サーバー：QuickER 版 SQLite） |
| `RemoteContract` | 割り切り | 担当 | 割り切り | 担当 | 割り切り | 割り切り | 割り切り | 割り切り | 非該当 |
| `RemoteTransport` | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 担当（サーバー：QuickER 版 SQL Server・QuickER 版 SQLite・リポジトリなし） |
| `Connectivity` | 担当 | 非該当 | 担当 | 非該当 | 担当 | 担当 | 担当 | 非該当 | 担当（サーバー：QuickER 版 SQL Server・EF Core SQL Server） |
| `SqlExecutorInjection` | 割り切り | 担当 | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 空き（きっかけ待ち） | 非該当 | 非該当 |
| `ForeignKeyDefault` | 非該当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 |
| `BusyTimeoutDefault` | 非該当 | 担当 | 非該当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 |
| `ValueConversion` | 非該当 | 担当 | 非該当 | 担当 | 非該当 | 非該当 | 非該当 | 非該当 | 非該当 |

## 機能ごとの詳細

### `CrudParity`

CRUD・グラフ保存・Query() の共通シナリオ（パリティ基底が同一シナリオを各実装へ掛ける）

- QuickER 版 SQL Server：担当＝`CrudParityAdoSqlServerCodePageTextRuntimeTests`・`CrudParityAdoSqlServerPlainQueryRuntimeTests`・`CrudParityAdoSqlServerQueryPipelineRuntimeTests`・`CrudParityAdoSqlServerRuntimeTests`・`CrudParityAdoSqlServerTextParameterRuntimeTests`・`CrudParitySchemaQualifiedTableRuntimeTests`
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 CrudParityRemote）・`CrudParityAdoSqliteRuntimeTests`
- EF Core SQL Server：担当＝`CrudParityEfCoreSqlServerCommandTimeoutRuntimeTests`・`CrudParityEfCoreSqlServerRuntimeTests`・`CrudParityEfCoreSqlServerSpecificRuntimeTests`・`CrudParitySchemaQualifiedTableRuntimeTests`
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 CrudParityRemote）・`CrudParityEfCoreSqliteExecuteDeleteRuntimeTests`・`CrudParityEfCoreSqliteKeyParameterRuntimeTests`・`CrudParityEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 CrudParityRemote）・`CrudParityInMemoryRuntimeTests`
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 CrudParityRemote）・`CrudParityRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）・`CrudParityRemoteEfCoreSqliteRuntimeTests`（サーバー：EF Core SQLite）
- リモートの足りないサーバー：QuickER 版 SQL Server（きっかけ待ち）＝CRUD の照合のシナリオの群（RemoteServiceRuntimeTestsBase）は RemoteServiceFixture（SQLite 方言だけ）に固定で、サーバーが QuickER 版 SQL Server のリモートは実装先どうしの一致の SQL Server の系統（BackendParitySqlServerRuntimeTests）の代替キー・書く列を持たない表・キーと表名の形の系統だけが流す

### `Concurrency`

rowversion による楽観排他（版ガード・SaveConflictException の分類）

- QuickER 版 SQL Server：担当＝`ConcurrencyAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：非該当＝SQLite 単独の図に rowversion 列は生まれない（timestamp は日時の別名へ解決される）ため、版ガードの対象そのものが存在しない。マルチターゲットでの非対称は MultiTargetRowVersion 行が持つ
- EF Core SQL Server：担当＝`ConcurrencyEfCoreSqlServerRuntimeTests`
- EF Core SQLite：非該当＝SQLite 単独の図に rowversion 列は生まれない（timestamp は日時の別名へ解決される）ため、版ガードの対象そのものが存在しない。マルチターゲットでの非対称は MultiTargetRowVersion 行が持つ
- EF Core PostgreSQL：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- EF Core MySQL：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- EF Core Oracle：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- インメモリ：担当＝`ConcurrencyInMemoryRuntimeTests`・`ConcurrencySaveConflictDetailsRuntimeTests`
- リモート：担当＝`ConcurrencyRemoteAdoSqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`ConcurrencyRemoteInMemoryRuntimeTests`（サーバー：インメモリ）・`ConcurrencySaveConflictDetailsRuntimeTests`（サーバー：リポジトリなし）

### `EditModelSave`

EditModel の保存の受け入れ（AcceptSaved＝版・DB とフックが書いた値の読み戻し・フックが飛ばした行・足して消した子）

- QuickER 版 SQL Server：担当＝`EditModelSaveAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：非該当＝シナリオは rowversion 列の版を読み戻す形で、SQLite 単独の図に rowversion 列は生まれない。読み戻しの処理は実装先に依らない（マッパーの共通部）
- EF Core SQL Server：担当＝`EditModelSaveEfCoreSqlServerRuntimeTests`
- EF Core SQLite：非該当＝シナリオは rowversion 列の版を読み戻す形で、SQLite 単独の図に rowversion 列は生まれない。読み戻しの処理は実装先に依らない（マッパーの共通部）
- EF Core PostgreSQL：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- EF Core MySQL：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- EF Core Oracle：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- インメモリ：担当＝`EditModelSaveInMemoryRuntimeTests`
- リモート：担当＝`EditModelSaveRemoteAdoSqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`EditModelSaveRemoteInMemoryRuntimeTests`（サーバー：インメモリ）

### `ConcurrencyVo`

楽観排他 × 値オブジェクト（版プロパティが VO 型になる経路の Wrap/Unwrap）

- QuickER 版 SQL Server：担当＝`ConcurrencyVoAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：非該当＝Concurrency 行と同じ理由（SQLite 単独図に rowversion 列が無い）
- EF Core SQL Server：担当＝`ConcurrencyVoEfCoreSqlServerRuntimeTests`
- EF Core SQLite：非該当＝Concurrency 行と同じ理由（SQLite 単独図に rowversion 列が無い）
- EF Core PostgreSQL：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- EF Core MySQL：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- EF Core Oracle：非該当＝rowversion 型は SQL Server だけにあり（src/QuickER.Runtime/CLAUDE.md「rowversion による楽観排他」の既知の制限。docs/code-generation-columns.ja.md「rowversion 列と楽観排他」）、PostgreSQL・MySQL・Oracle の図に版の列が生まれないため、版ガードの対象そのものが存在しない
- インメモリ：担当＝`ConcurrencyVoInMemoryRuntimeTests`
- リモート：担当＝`ConcurrencyVoRemoteAdoSqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`ConcurrencyVoRemoteEfCoreSqlServerRuntimeTests`（サーバー：EF Core SQL Server）・`ConcurrencyVoRemoteInMemoryRuntimeTests`（サーバー：インメモリ）

### `SaveHook`

ISaveHook（Before のスキップ・After のトランザクション参加）

- QuickER 版 SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`SaveHookAdoSqlServerBinaryWriteRuntimeTests`・`SaveHookAdoSqlServerRuntimeTests`・`SaveHookSqlServerGridRuntimeTests`
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 SaveHook・SaveHookFullSurface・SaveHookBlobStream・SaveHookForeignKey・SaveHookWriteBack）・`SaveHookAdoSqliteBinaryWriteRuntimeTests`・`SaveHookAdoSqliteRuntimeTests`
- EF Core SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`CrudParityEfCoreSqlServerCommandTimeoutRuntimeTests`・`SaveHookSqlServerGridRuntimeTests`
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 SaveHook・SaveHookFullSurface・SaveHookBlobStream・SaveHookForeignKey・SaveHookWriteBack）・`SaveHookEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 SaveHook・SaveHookFullSurface・SaveHookBlobStream・SaveHookForeignKey・SaveHookWriteBack）・`SaveHookInMemoryRegistrationRuntimeTests`・`SaveHookInMemoryRuntimeTests`
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 SaveHook・SaveHookFullSurface・SaveHookBlobStream・SaveHookForeignKey・SaveHookWriteBack）・`BackendParitySqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`SaveHookRemoteAdoSqlServerAddedRowsRuntimeTests`（サーバー：QuickER 版 SQL Server）・`SaveHookRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）

### `BinaryColumn`

無制限バイナリ列の除外・WithUnboundedBinary・Stream アクセサ

- QuickER 版 SQL Server：担当＝`BinaryColumnAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 BinaryColumn・BinaryColumnFullSurface・BinaryColumnRawSql・BinaryColumnBlobStream・BinaryColumnBlobStreamFullSurface）・`BinaryColumnAdoSqliteRuntimeTests`・`BinaryColumnAdoSqliteTableFormRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 BinaryColumn・BinaryColumnFullSurface・BinaryColumnRawSql・BinaryColumnBlobStream・BinaryColumnBlobStreamFullSurface）・`BinaryColumnEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 BinaryColumn・BinaryColumnFullSurface・BinaryColumnRawSql・BinaryColumnBlobStream・BinaryColumnBlobStreamFullSurface）・`BinaryColumnInMemoryRuntimeTests`
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 BinaryColumn・BinaryColumnFullSurface・BinaryColumnRawSql・BinaryColumnBlobStream・BinaryColumnBlobStreamFullSurface）・`BinaryColumnRemoteAdoSqliteLengthRuntimeTests`（サーバー：QuickER 版 SQLite）・`BinaryColumnRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）・`BinaryColumnRemoteEfCoreSqlServerRuntimeTests`（サーバー：EF Core SQL Server）・`BinaryColumnRemoteEfCoreSqliteRuntimeTests`（サーバー：EF Core SQLite）・`BinaryColumnRemoteRequestMarkRuntimeTests`（サーバー：リポジトリなし）・`BinaryColumnRemoteTransferResponseRuntimeTests`（サーバー：リポジトリなし）

### `BinaryColumnEditModel`

無制限バイナリ除外 × 値オブジェクト × EditModel / Mapper の往復（未取得の除外列を素通しする保存）

- QuickER 版 SQL Server：空き（きっかけ待ち）＝EditModel / Mapper は方言に依らない生成物で、SQL Server の側の除外（INSERT は全列・SELECT と UPDATE は縮小列・値を残した更新の断り）の実 DB 検証は BinaryColumn 行（BinaryColumnAdoSqlServerRuntimeTests）が持つ。流すには BinaryVoFixture を SQL Server 方言でも生成する必要がある
- QuickER 版 SQLite：担当＝`BinaryColumnEditModelAdoSqliteRuntimeTests`
- EF Core SQL Server：非該当＝EF Core は列選択を自身が行うため除外が非適用＝除外列が未取得になる状況が発生しない
- EF Core SQLite：非該当＝EF Core は列選択を自身が行うため除外が非適用＝除外列が未取得になる状況が発生しない
- EF Core PostgreSQL：非該当＝EF Core は列選択を自身が行うため除外が非適用＝除外列が未取得になる状況が発生しない
- EF Core MySQL：非該当＝EF Core は列選択を自身が行うため除外が非適用＝除外列が未取得になる状況が発生しない
- EF Core Oracle：非該当＝EF Core は列選択を自身が行うため除外が非適用＝除外列が未取得になる状況が発生しない
- インメモリ：担当＝`BinaryColumnEditModelInMemoryRuntimeTests`
- リモート：非該当＝EditModel / Mapper はクライアント側の型でリモート面を経由しない

### `UniquenessCheck`

UNIQUE 制約の事前チェック（重複検出・自分自身の除外）

- QuickER 版 SQL Server：担当＝`UniquenessCheckAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`UniquenessCheckAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`UniquenessCheckEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`UniquenessCheckInMemoryRuntimeTests`
- リモート：担当＝`UniquenessCheckRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）

### `UniquenessEnforcement`

書き込み時の UNIQUE 制約強制（インメモリが実 DB の制約の代役を務める。実 DB の実装先は、DB の拒否が呼び出し側へ同じ形で届き何も書かないことを実装先の一致が比べる。論理の一意制約はどの実装先も強制しない）

- QuickER 版 SQL Server：非該当＝実 DB では制約が DDL の実体として存在し、拒否するのは DB 自身＝生成コードの挙動ではない（SQLite の実装先の拒否の届き方は実装先の一致が比べ、SQL Server 方言の実装先の一致は版の系統だけを持つ）
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 UniquenessEnforcement）
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 UniquenessEnforcement）
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 UniquenessEnforcement）・`UniquenessEnforcementInMemoryRuntimeTests`
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 UniquenessEnforcement）

### `ReferenceCheck`

削除の前の参照の照会（CheckReferencesAsync＝図の外部キーの子の行の有無・削除の動作・複合の外部キーの全列一致・NULL を含む値の外部キーを照会しない・自己参照で自分の行を数えない・拡張点のフックの参照の合流）

- QuickER 版 SQL Server：担当＝`BackendParitySqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 ReferenceCheck）
- EF Core SQL Server：担当＝`BackendParitySqlServerRuntimeTests`
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 ReferenceCheck）
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 ReferenceCheck）
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 ReferenceCheck）

### `IncludeGraph`

グラフ取得糖衣（IncludeGraph＝カスケード閉包の Include ツリー）

- QuickER 版 SQL Server：担当＝`IncludeGraphAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`IncludeGraphAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`IncludeGraphEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`IncludeGraphInMemoryRuntimeTests`
- リモート：非該当＝Query() はリモート面に無く、Include ツリーは転送されない

### `GraphSave`

グラフ保存がカスケードの閉包だけを保存する（親への逆参照を辿らない・削除の根の子孫。グラフ保存の外の印のリレーションを辿らないことは、SQLite の 2 つ・インメモリ・リモートの決まった形のシナリオだけが流し、SQL Server の列の担当は流さない）

- QuickER 版 SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`GraphSaveReplacedKeySqlServerRuntimeTests`・`GraphSaveSqlServerKeyOrderRuntimeTests`・`GraphSaveSqlServerOrderRuntimeTests`
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 GraphSaveOrder・GraphSaveRuntime・GraphSaveRuntimeRemote）・`GraphSaveAdoSqliteRuntimeTests`。作らない形＝`UserTriggerSqlServerGrid/outer-transaction-not-enlisting`（Pending：グラフ保存の作り直しの区切り 2）
- EF Core SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`GraphSaveEfCoreSqlServerRuntimeTests`・`GraphSaveReplacedKeySqlServerRuntimeTests`・`GraphSaveSqlServerKeyOrderRuntimeTests`・`GraphSaveSqlServerOrderRuntimeTests`
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 GraphSaveOrder・GraphSaveRuntime・GraphSaveRuntimeRemote）・`GraphSaveEfCoreSqliteRuntimeTests`・`GraphSaveEfCoreSqliteStatementsRuntimeTests`。作らない形＝`UserTriggerSqlServerGrid/outer-transaction-not-enlisting-efcore`（Pending：グラフ保存の作り直しの区切り 3）
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 GraphSaveOrder・GraphSaveRuntime・GraphSaveRuntimeRemote）。作らない形＝`UserTriggerSqlServerGrid/outer-transaction-not-enlisting`（Pending：グラフ保存の作り直しの区切り 2）
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 GraphSaveOrder・GraphSaveRuntime・GraphSaveRuntimeRemote）・`BackendParitySqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`GraphSaveSqlServerOrderRuntimeTests`（サーバー：QuickER 版 SQL Server・EF Core SQL Server）。作らない形＝`UserTriggerSqlServerGrid/outer-transaction-not-enlisting`（Pending：グラフ保存の作り直しの区切り 2）

### `BackendParity`

実装先どうしの一致（同じ操作の列を流し、戻り値・保存先・呼び出し側のグラフ・Save フックを QuickER 版と比べる）

- QuickER 版 SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`BackendParitySqlServerValueRuntimeTests`。作らない形＝`BackendParityGenerator/other-dialects`（Pending：きっかけ待ち（実装先の一致の SQL Server の乱数の列））・`BackendParitySqlServerSaveGenerator/delete-gone-row`（Accepted）・`BackendParitySqlServerSaveGenerator/first-stage-releaser-parts`（Accepted）・`BackendParitySqlServerSaveGenerator/gone-part-delete`（Accepted）・`BackendParitySqlServerSaveGenerator/gone-part-in-refused-save`（Accepted）・`BackendParitySqlServerSaveGenerator/part-stale`（Accepted）・`BackendParitySqlServerSaveGenerator/part-to-taker-of-its-code`（Accepted）・`BackendParitySqlServerSaveGenerator/referenced-code-change`（Accepted）・`BackendParitySqlServerSaveGenerator/skipped-kitless-target`（Accepted）・`BackendParitySqlServerValueGenerator/utf8-collation-varchar`（Accepted）・`BackendParitySqlServerValueGenerator/varchar-excess-mapped-to-space`（Accepted）
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（全シナリオ）。作らない形＝`BackendParityGenerator/added-under-removed-parent`（Accepted）・`BackendParityGenerator/cascade-options`（Accepted）・`BackendParityGenerator/composite-key-cascade-child`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/delete-missing-or-added-row`（Accepted）・`BackendParityGenerator/fixed-shape-surfaces`（Accepted）・`BackendParityGenerator/foreign-key-navigation-mismatch`（Accepted）・`BackendParityGenerator/foreign-key-spelled-apart`（Accepted）・`BackendParityGenerator/graph-row-below-itself`（Accepted）・`BackendParityGenerator/graph-save-excluded-relationship`（Accepted）・`BackendParityGenerator/hook-write-key-of-other-type`（Accepted）・`BackendParityGenerator/logical-reference-delete`（Accepted）・`BackendParityGenerator/mid-sequence-deviations`（Accepted）・`BackendParityGenerator/one-to-one-child-outside-profile-tail`（Accepted）・`BackendParityGenerator/own-alternate-key-reference`（Accepted）・`BackendParityGenerator/rebuilt-row-update`（Accepted）・`BackendParityGenerator/require-all-outside-hook-tail`（Accepted）・`BackendParityGenerator/row-version-guard`（Accepted）・`BackendParityGenerator/unique-child-unfilled-foreign-key`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/user-triggers`（Accepted）・`BackendParityHookAssignedKeys/contacts`（Accepted）・`BackendParityHookAssignedKeys/new-customers-as-referred-children`（Accepted）
- EF Core SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`BackendParitySqlServerValueRuntimeTests`。作らない形＝`BackendParityGenerator/other-dialects`（Pending：きっかけ待ち（実装先の一致の SQL Server の乱数の列））・`BackendParitySqlServerSaveGenerator/delete-gone-row`（Accepted）・`BackendParitySqlServerSaveGenerator/first-stage-releaser-parts`（Accepted）・`BackendParitySqlServerSaveGenerator/gone-part-delete`（Accepted）・`BackendParitySqlServerSaveGenerator/gone-part-in-refused-save`（Accepted）・`BackendParitySqlServerSaveGenerator/part-stale`（Accepted）・`BackendParitySqlServerSaveGenerator/part-to-taker-of-its-code`（Accepted）・`BackendParitySqlServerSaveGenerator/referenced-code-change`（Accepted）・`BackendParitySqlServerSaveGenerator/skipped-kitless-target`（Accepted）・`BackendParitySqlServerValueGenerator/utf8-collation-varchar`（Accepted）・`BackendParitySqlServerValueGenerator/varchar-excess-mapped-to-space`（Accepted）
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（全シナリオ）。作らない形＝`BackendParityGenerator/added-under-removed-parent`（Accepted）・`BackendParityGenerator/cascade-options`（Accepted）・`BackendParityGenerator/composite-key-cascade-child`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/delete-missing-or-added-row`（Accepted）・`BackendParityGenerator/fixed-shape-surfaces`（Accepted）・`BackendParityGenerator/foreign-key-navigation-mismatch`（Accepted）・`BackendParityGenerator/foreign-key-spelled-apart`（Accepted）・`BackendParityGenerator/graph-row-below-itself`（Accepted）・`BackendParityGenerator/graph-save-excluded-relationship`（Accepted）・`BackendParityGenerator/hook-write-key-of-other-type`（Accepted）・`BackendParityGenerator/logical-reference-delete`（Accepted）・`BackendParityGenerator/mid-sequence-deviations`（Accepted）・`BackendParityGenerator/one-to-one-child-outside-profile-tail`（Accepted）・`BackendParityGenerator/own-alternate-key-reference`（Accepted）・`BackendParityGenerator/rebuilt-row-update`（Accepted）・`BackendParityGenerator/require-all-outside-hook-tail`（Accepted）・`BackendParityGenerator/row-version-guard`（Accepted）・`BackendParityGenerator/unique-child-unfilled-foreign-key`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/user-triggers`（Accepted）・`BackendParityHookAssignedKeys/contacts`（Accepted）・`BackendParityHookAssignedKeys/new-customers-as-referred-children`（Accepted）
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（全シナリオ）。作らない形＝`BackendParityGenerator/added-under-removed-parent`（Accepted）・`BackendParityGenerator/cascade-options`（Accepted）・`BackendParityGenerator/composite-key-cascade-child`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/delete-missing-or-added-row`（Accepted）・`BackendParityGenerator/fixed-shape-surfaces`（Accepted）・`BackendParityGenerator/foreign-key-navigation-mismatch`（Accepted）・`BackendParityGenerator/foreign-key-spelled-apart`（Accepted）・`BackendParityGenerator/graph-row-below-itself`（Accepted）・`BackendParityGenerator/graph-save-excluded-relationship`（Accepted）・`BackendParityGenerator/hook-write-key-of-other-type`（Accepted）・`BackendParityGenerator/inmemory-other-writer-deletes-replaced-row`（Accepted）・`BackendParityGenerator/inmemory-other-writer-during-blob-write`（Accepted）・`BackendParityGenerator/logical-reference-delete`（Accepted）・`BackendParityGenerator/mid-sequence-deviations`（Accepted）・`BackendParityGenerator/one-to-one-child-outside-profile-tail`（Accepted）・`BackendParityGenerator/own-alternate-key-reference`（Accepted）・`BackendParityGenerator/rebuilt-row-update`（Accepted）・`BackendParityGenerator/require-all-outside-hook-tail`（Accepted）・`BackendParityGenerator/row-version-guard`（Accepted）・`BackendParityGenerator/unique-child-unfilled-foreign-key`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/user-triggers`（Accepted）・`BackendParityHookAssignedKeys/contacts`（Accepted）・`BackendParityHookAssignedKeys/new-customers-as-referred-children`（Accepted）
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／全シナリオ）・`BackendParitySqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server・EF Core SQL Server）。作らない形＝`BackendParityGenerator/added-under-removed-parent`（Accepted）・`BackendParityGenerator/cascade-options`（Accepted）・`BackendParityGenerator/composite-key-cascade-child`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/delete-missing-or-added-row`（Accepted）・`BackendParityGenerator/fixed-shape-surfaces`（Accepted）・`BackendParityGenerator/foreign-key-navigation-mismatch`（Accepted）・`BackendParityGenerator/foreign-key-spelled-apart`（Accepted）・`BackendParityGenerator/graph-row-below-itself`（Accepted）・`BackendParityGenerator/graph-save-excluded-relationship`（Accepted）・`BackendParityGenerator/hook-write-key-of-other-type`（Accepted）・`BackendParityGenerator/logical-reference-delete`（Accepted）・`BackendParityGenerator/mid-sequence-deviations`（Accepted）・`BackendParityGenerator/one-to-one-child-outside-profile-tail`（Accepted）・`BackendParityGenerator/own-alternate-key-reference`（Accepted）・`BackendParityGenerator/rebuilt-row-update`（Accepted）・`BackendParityGenerator/require-all-outside-hook-tail`（Accepted）・`BackendParityGenerator/row-version-guard`（Accepted）・`BackendParityGenerator/unique-child-unfilled-foreign-key`（Pending：後の区切り（BackendParity の世界の拡張））・`BackendParityGenerator/user-triggers`（Accepted）・`BackendParityHookAssignedKeys/contacts`（Accepted）・`BackendParityHookAssignedKeys/new-customers-as-referred-children`（Accepted）・`BackendParitySqlServerSaveGenerator/delete-gone-row`（Accepted）・`BackendParitySqlServerSaveGenerator/first-stage-releaser-parts`（Accepted）・`BackendParitySqlServerSaveGenerator/gone-part-delete`（Accepted）・`BackendParitySqlServerSaveGenerator/gone-part-in-refused-save`（Accepted）・`BackendParitySqlServerSaveGenerator/part-stale`（Accepted）・`BackendParitySqlServerSaveGenerator/part-to-taker-of-its-code`（Accepted）・`BackendParitySqlServerSaveGenerator/referenced-code-change`（Accepted）・`BackendParitySqlServerSaveGenerator/skipped-kitless-target`（Accepted）

### `EfCoreExecutionStrategy`

再試行する実行戦略のもとで、自前のトランザクションを開く経路（フックありの保存・カスケードの一括削除）を試行ごとに組み直す

- QuickER 版 SQL Server：非該当＝実行戦略は EF Core の機構
- QuickER 版 SQLite：非該当＝実行戦略は EF Core の機構
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 EfCoreExecutionStrategy（EfCore の実装先だけを数える））
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：非該当＝実行戦略は EF Core の機構
- リモート：非該当＝実行戦略は EF Core の機構

### `HeldBackOwnership`

保存が後回しの行を書く 2 つめの文脈を共有の接続へ差し替えて戻した後に、同じファクトリが貸し出す文脈の接続が使え、利用者の接続を破棄しない（DB に接続しない）

- QuickER 版 SQL Server：非該当＝2 つめの文脈は EF Core 版 Repository の部品で、QuickER 版・インメモリは DbContext のファクトリを持たない。リモートのクライアントもファクトリを持たず、サーバーの裏が EF Core 版なら EF Core の列が受け持つ
- QuickER 版 SQLite：非該当＝2 つめの文脈は EF Core 版 Repository の部品で、QuickER 版・インメモリは DbContext のファクトリを持たない。リモートのクライアントもファクトリを持たず、サーバーの裏が EF Core 版なら EF Core の列が受け持つ
- EF Core SQL Server：担当＝`HeldBackOwnershipRuntimeTests`
- EF Core SQLite：担当＝`HeldBackOwnershipRuntimeTests`
- EF Core PostgreSQL：担当＝`HeldBackOwnershipRuntimeTests`
- EF Core MySQL：担当＝`HeldBackOwnershipRuntimeTests`
- EF Core Oracle：担当＝`HeldBackOwnershipRuntimeTests`
- インメモリ：非該当＝2 つめの文脈は EF Core 版 Repository の部品で、QuickER 版・インメモリは DbContext のファクトリを持たない。リモートのクライアントもファクトリを持たず、サーバーの裏が EF Core 版なら EF Core の列が受け持つ
- リモート：非該当＝2 つめの文脈は EF Core 版 Repository の部品で、QuickER 版・インメモリは DbContext のファクトリを持たない。リモートのクライアントもファクトリを持たず、サーバーの裏が EF Core 版なら EF Core の列が受け持つ

### `IgnoredWrite`

版の無い表で競合以外の理由により更新が当たらないときの扱い（行なしとして報告・やり直さない）

- QuickER 版 SQL Server：非該当＝SQL Server では行を読めるまま UPDATE が 0 行を報告する形を作れない（何も書かない INSTEAD OF UPDATE トリガーでも影響行数は対象の行の数で報告される＝実測 1・行レベルセキュリティの FILTER 述語は同じ利用者の SELECT からも行を隠す）。版の無い表の 0 行は実在を確かめない道で、他者が消した行と同じになる
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 IgnoredWrite）
- EF Core SQL Server：非該当＝SQL Server では行を読めるまま UPDATE が 0 行を報告する形を作れない（何も書かない INSTEAD OF UPDATE トリガーでも影響行数は対象の行の数で報告される＝実測 1・行レベルセキュリティの FILTER 述語は同じ利用者の SELECT からも行を隠す）。版の無い表の 0 行は実在を確かめない道で、他者が消した行と同じになる
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 IgnoredWrite）
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：非該当＝インメモリにはトリガー・行レベルセキュリティが無く、文が当たらない状況が生まれない
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 IgnoredWrite）

### `UserTrigger`

利用者のトリガー（監査・書き換え）のある表への直接の CRUD・グラフ保存・一括挿入と一括削除の戻り値と、トリガーが行ごとに 1 回動くこと

- QuickER 版 SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`SyncSupportAdoSqlServerTriggerRuntimeTests`・`UserTriggerSqlServerGridRuntimeTests`
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 UserTrigger）
- EF Core SQL Server：担当＝`BackendParitySqlServerRuntimeTests`・`UserTriggerSqlServerGridRuntimeTests`
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 UserTrigger）
- EF Core PostgreSQL：担当＝`DialectPortabilityEfCorePostgreSqlRuntimeTests`
- EF Core MySQL：担当＝`DialectPortabilityEfCoreMySqlRuntimeTests`
- EF Core Oracle：担当＝`DialectPortabilityEfCoreOracleRuntimeTests`
- インメモリ：非該当＝インメモリの保存先にはトリガーが無い
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 UserTrigger）・`BackendParitySqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server・EF Core SQL Server）・`UserTriggerSqlServerGridRuntimeTests`（サーバー：QuickER 版 SQL Server・EF Core SQL Server）

### `IncludeGraphSelfReference`

IncludeGraph の edge-skip（自己参照ナビを展開しない）

- QuickER 版 SQL Server：担当＝`IncludeGraphSelfReferenceAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`IncludeGraphSelfReferenceAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`IncludeGraphSelfReferenceEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`IncludeGraphSelfReferenceInMemoryRuntimeTests`
- リモート：非該当＝Query() はリモート面に無く、Include ツリーは転送されない

### `NamedQuery`

名前付きクエリ（簡易 DSL・射影・手動実装）

- QuickER 版 SQL Server：担当＝`NamedQueryDslConditionFuzzSqlServerRuntimeTests`（実装先の軸 ado・efcore（方言 sqlserver））。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/legacy-datetime-value-objects`（Pending：きっかけ待ち（SQL Server の datetime・smalldatetime の値オブジェクトの単位））・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）
- QuickER 版 SQLite：担当＝`NamedQueryAdoSqliteRuntimeTests`・`NamedQueryRawSqlAdoSqliteRuntimeTests`。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/datetimeoffset-offsets-beyond-dialect`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）・`DslFuzzGenerator/timespan-beyond-column-range`（Accepted）
- EF Core SQL Server：担当＝`NamedQueryDslConditionFuzzSqlServerRuntimeTests`（実装先の軸 ado・efcore（方言 sqlserver））。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/legacy-datetime-value-objects`（Pending：きっかけ待ち（SQL Server の datetime・smalldatetime の値オブジェクトの単位））・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）・`DslFuzzGenerator/timespan-beyond-column-range`（Accepted）
- EF Core SQLite：担当＝`NamedQueryRawSqlEfCoreSqliteRuntimeTests`。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/datetimeoffset-offsets-beyond-dialect`（Accepted）・`DslFuzzGenerator/efcore-sqlite-datetimeoffset-ordering`（Accepted）・`DslFuzzGenerator/efcore-sqlite-timespan-ordering`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）・`DslFuzzGenerator/timespan-beyond-column-range`（Accepted）
- EF Core PostgreSQL：担当＝`NamedQueryDslConditionFuzzPostgreSqlRuntimeTests`（実装先の軸 efcore（方言 postgresql））。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/datetimeoffset-offsets-beyond-dialect`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/postgresql-money-negative-literal`（Accepted）・`DslFuzzGenerator/postgresql-timetz-columns`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）・`DslFuzzGenerator/timespan-beyond-column-range`（Accepted）
- EF Core MySQL：担当＝`NamedQueryDslConditionFuzzMySqlRuntimeTests`（実装先の軸 efcore（方言 mysql））。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/mysql-float-inexact-values`（Accepted）・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）・`DslFuzzGenerator/timespan-beyond-column-range`（Accepted）
- EF Core Oracle：担当＝`NamedQueryDslConditionFuzzOracleRuntimeTests`（実装先の軸 efcore（方言 oracle））。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/oracle-number-float-columns`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）
- インメモリ：担当＝`NamedQueryInMemoryRuntimeTests`。作らない形＝`DslFuzzGenerator/binary-ordering-columns`（Accepted）・`DslFuzzGenerator/floating-nan-infinity`（Accepted）・`DslFuzzGenerator/name-variety`（Accepted）・`DslFuzzGenerator/rejected-integer-literal-in-composite`（Accepted）・`DslFuzzGenerator/string-order-columns`（Accepted）・`DslFuzzGenerator/timespan-beyond-column-range`（Accepted）
- リモート：担当＝`CrudParityRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）・`CrudParityRemoteEfCoreSqliteRuntimeTests`（サーバー：EF Core SQLite）

### `NamedQueryInclude`

名前付きクエリの一緒に取るナビゲーション（Include）の答え（グラフ保存の外の印のリレーションも辿る。印のリレーションは、SQLite の 2 つ・インメモリ・リモートの決まった形のシナリオだけが流し、SQL Server の列の担当は流さない）と、リモートの応答が親参照を運び除外列を運ばないこと

- QuickER 版 SQL Server：担当＝`NamedQueryIncludeAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 NamedQueryInclude）
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 NamedQueryInclude）
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 NamedQueryInclude）
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 NamedQueryInclude）

### `NamedQueryOptionalParameter`

名前付きクエリの省略できるパラメータ（null・空なら項を外す）の答えと、リモートで省いた引数を null と同じに読むこと

- QuickER 版 SQL Server：担当＝`NamedQueryDslConditionFuzzSqlServerRuntimeTests`（実装先の軸 ado・efcore（方言 sqlserver））
- QuickER 版 SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 NamedQueryOptionalParameter）
- EF Core SQL Server：担当＝`NamedQueryDslConditionFuzzSqlServerRuntimeTests`（実装先の軸 ado・efcore（方言 sqlserver））
- EF Core SQLite：担当＝`BackendParityRuntimeTests`（シナリオの群 NamedQueryOptionalParameter）
- EF Core PostgreSQL：担当＝`NamedQueryDslConditionFuzzPostgreSqlRuntimeTests`（実装先の軸 efcore（方言 postgresql））
- EF Core MySQL：担当＝`NamedQueryDslConditionFuzzMySqlRuntimeTests`（実装先の軸 efcore（方言 mysql））
- EF Core Oracle：担当＝`NamedQueryDslConditionFuzzOracleRuntimeTests`（実装先の軸 efcore（方言 oracle））
- インメモリ：担当＝`BackendParityRuntimeTests`（シナリオの群 NamedQueryOptionalParameter）
- リモート：担当＝`BackendParityRuntimeTests`（サーバー：QuickER 版 SQLite・EF Core SQLite／シナリオの群 NamedQueryOptionalParameter）

### `NamedQueryRawSql`

名前付きクエリの生 SQL 実装（戻り形・パラメータ展開）

- QuickER 版 SQL Server：担当＝`NamedQueryRawSqlAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`NamedQueryRawSqlAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`NamedQueryRawSqlEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：非該当＝生 SQL の実装先を持たないインメモリでは契約宣言のみが生成され、実装は利用者の partial 実装になる（「SQL が与えられていない実装先は手動実装」の統一規則）
- リモート：担当＝`CrudParityRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）・`CrudParityRemoteEfCoreSqliteRuntimeTests`（サーバー：EF Core SQLite）

### `RawSqlBinding`

生 SQL の引数の束縛（名前・一覧の展開・null の型）と結果の読み取り（エンティティ・射影・単一値・実行・保存のフックの文脈）

- QuickER 版 SQL Server：担当＝`RawSqlBindingAdoSqlServerRuntimeTests`・`RawSqlBindingCommandRuntimeTests`
- QuickER 版 SQLite：担当＝`RawSqlBindingAdoSqliteRuntimeTests`・`RawSqlBindingCommandRuntimeTests`
- EF Core SQL Server：担当＝`RawSqlBindingEfCoreSqlServerRuntimeTests`
- EF Core SQLite：担当＝`RawSqlBindingEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：担当＝`RawSqlBindingCommandRuntimeTests`・`RawSqlBindingEfCorePostgreSqlRuntimeTests`
- EF Core MySQL：担当＝`RawSqlBindingCommandRuntimeTests`・`RawSqlBindingEfCoreMySqlRuntimeTests`
- EF Core Oracle：担当＝`RawSqlBindingCommandRuntimeTests`・`RawSqlBindingEfCoreOracleRuntimeTests`
- インメモリ：非該当＝インメモリに生 SQL 経路が無い
- リモート：非該当＝生 SQL はリモート面に無い

### `TranslatorOperator`

式木 → SQL 翻訳の演算子分岐（NULL 意味論の補償・bool 列の短縮形）

- QuickER 版 SQL Server：担当＝`TranslatorParityAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`TranslatorParityAdoSqliteRuntimeTests`
- EF Core SQL Server：非該当＝EF Core は式木を Where へ直接渡し、翻訳は EF Core の LINQ プロバイダが行う（SqlExpressionTranslator を通らない）
- EF Core SQLite：非該当＝EF Core は式木を Where へ直接渡し、翻訳は EF Core の LINQ プロバイダが行う（SqlExpressionTranslator を通らない）
- EF Core PostgreSQL：非該当＝EF Core は式木を Where へ直接渡し、翻訳は EF Core の LINQ プロバイダが行う（SqlExpressionTranslator を通らない）
- EF Core MySQL：非該当＝EF Core は式木を Where へ直接渡し、翻訳は EF Core の LINQ プロバイダが行う（SqlExpressionTranslator を通らない）
- EF Core Oracle：非該当＝EF Core は式木を Where へ直接渡し、翻訳は EF Core の LINQ プロバイダが行う（SqlExpressionTranslator を通らない）
- インメモリ：非該当＝インメモリは式木をコンパイルして C# 意味論で評価する（SQL を組み立てない）
- リモート：非該当＝Query() はリモート面に無く、式木は転送されない

### `ValueObjectStringMatch`

値オブジェクトの文字列一致（Contains / StartsWith / EndsWith）の判定を、具象の値オブジェクト型から引いた MethodInfo でも同じにする

- QuickER 版 SQL Server：担当＝`ValueObjectStringMatchAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`ValueObjectStringMatchAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core SQLite：担当＝`ValueObjectStringMatchEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：担当＝`ValueObjectStringMatchEfCorePostgreSqlRuntimeTests`
- EF Core MySQL：担当＝`ValueObjectStringMatchEfCoreMySqlRuntimeTests`
- EF Core Oracle：担当＝`ValueObjectStringMatchEfCoreOracleRuntimeTests`
- インメモリ：担当＝`ValueObjectStringMatchInMemoryRuntimeTests`
- リモート：非該当＝Query() はリモート面に無く、式木は転送されない

### `TranslatorParity`

式木の翻訳・識別子の引用・Include の照合・UPDATE 文の組み立てを C# の意味論と突き合わせる共通シナリオ

- QuickER 版 SQL Server：担当＝`TranslatorParityAdoSqlServerRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/datetime2-finer-than-column-scale`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/utf8-collation-varchar-column`（Pending：区切り「SQL Server の照合順序の列の水準」）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- QuickER 版 SQLite：担当＝`TranslatorParityAdoSqliteRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- EF Core SQL Server：担当＝`TranslatorParityEfCoreSqlServerRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/datetime2-finer-than-column-scale`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/efcore-sqlserver-narrowing-cast-equality-plan-dependent`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- EF Core SQLite：担当＝`TranslatorParityEfCoreSqliteRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- EF Core PostgreSQL：担当＝`TranslatorParityEfCorePostgreSqlRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- EF Core MySQL：担当＝`TranslatorParityEfCoreMySqlRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/efcore-money-value-object-beyond-decimal-19-4`（Accepted）・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- EF Core Oracle：担当＝`TranslatorParityEfCoreOracleRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/efcore-money-value-object-beyond-decimal-19-4`（Accepted）・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- インメモリ：担当＝`TranslatorParityInMemoryRuntimeTests`。作らない形＝`TranslatorParityBindingRows/ansi-value-object-column`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/boxed-datetime-other-type`（Accepted）・`TranslatorParityBindingRows/boxed-string-other-type`（Pending：きっかけ待ち）・`TranslatorParityBindingRows/column-types-outside-binding-table`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/date-part-other-than-date`（Accepted）・`TranslatorParityBindingRows/integer-column-compared-with-double`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）・`TranslatorParityBindingRows/lambda-aggregate-over-captured-collection`（Accepted）・`TranslatorParityBindingRows/nullable-column-negated-ordering`（Pending：区切り「台帳の EF Core の Pending の解除」）・`TranslatorParityBindingRows/sign-only-cast-over-narrow-integer-column`（Pending：値の束縛の列の型の拡張（未起動））・`TranslatorParityBindingRows/sign-only-cast-with-decimal-beyond-int`（Accepted）・`TranslatorParityBindingRows/value-object-value-on-left`（Pending：区切り「値の束縛と翻訳器の直し残し（4 回目の効果測定）」）
- リモート：非該当＝Query() はリモート面に無く、式木は転送されない

### `SchemaBootstrap`

生成 DDL の適用ヘルパー（ApplyDdlAsync）

- QuickER 版 SQL Server：担当＝`SchemaBootstrapAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`SchemaBootstrapAdoSqliteRuntimeTests`
- EF Core SQL Server：非該当＝スキーマ作成は DDL 生成の責務で、EF Core は既存スキーマへの接続専用
- EF Core SQLite：非該当＝スキーマ作成は DDL 生成の責務で、EF Core は既存スキーマへの接続専用
- EF Core PostgreSQL：非該当＝スキーマ作成は DDL 生成の責務で、EF Core は既存スキーマへの接続専用
- EF Core MySQL：非該当＝スキーマ作成は DDL 生成の責務で、EF Core は既存スキーマへの接続専用
- EF Core Oracle：非該当＝スキーマ作成は DDL 生成の責務で、EF Core は既存スキーマへの接続専用
- インメモリ：非該当＝インメモリにスキーマの概念が無い
- リモート：非該当＝スキーマ適用はサーバー側の運用作業でリモート面に無い

### `MultiTarget`

マルチターゲット生成（中立契約 1 回＋方言別実装・keyed DI）

- QuickER 版 SQL Server：担当＝`MultiTargetRepositoryRuntimeTests`
- QuickER 版 SQLite：担当＝`MultiTargetAdoSqliteRuntimeTests`・`MultiTargetRepositoryRuntimeTests`
- EF Core SQL Server：非該当＝マルチターゲットと EF Core は生成時に排他（診断エラー）
- EF Core SQLite：非該当＝マルチターゲットと EF Core は生成時に排他（診断エラー）
- EF Core PostgreSQL：非該当＝マルチターゲットと EF Core は生成時に排他（診断エラー）
- EF Core MySQL：非該当＝マルチターゲットと EF Core は生成時に排他（診断エラー）
- EF Core Oracle：非該当＝マルチターゲットと EF Core は生成時に排他（診断エラー）
- インメモリ：空き（きっかけ待ち）＝インメモリとの併用はコンパイル行列で押さえているが、keyed DI に方言実装とインメモリを同居させる実行時テストは無い。MultiTargetPortableFixture にインメモリを足して別の区切りで流す見込みで、インメモリの登録を方言実装と keyed で同居させられるかが未確定（できなければ非該当へ宣言し直す）
- リモート：空き（きっかけ待ち）＝リモート面との併用は直交だが、実行時の組合せ検証は無い。MultiTargetPortableFixture にリモートサービスを足して別の区切りで流す見込み

### `MultiTargetRowVersion`

マルチターゲット × rowversion（SQL Server は書き込み除外＋版ガード・SQLite は通常列）

- QuickER 版 SQL Server：担当＝`MultiTargetRowVersionRuntimeTests`
- QuickER 版 SQLite：担当＝`MultiTargetRowVersionAdoSqliteRuntimeTests`・`MultiTargetRowVersionRuntimeTests`
- EF Core SQL Server：非該当＝マルチターゲットと EF Core は生成時に排他
- EF Core SQLite：非該当＝マルチターゲットと EF Core は生成時に排他
- EF Core PostgreSQL：非該当＝マルチターゲットと EF Core は生成時に排他
- EF Core MySQL：非該当＝マルチターゲットと EF Core は生成時に排他
- EF Core Oracle：非該当＝マルチターゲットと EF Core は生成時に排他
- インメモリ：空き（きっかけ待ち）＝インメモリは擬似版を採番する SQL Server の代役として振る舞う（案 B のスコープ外）。ハイブリッド構成での併用は未検証。MultiTargetRowVersionFixture にインメモリを足して別の区切りで流す見込みで、インメモリの登録を方言実装と keyed で同居させられるかが未確定（できなければ非該当へ宣言し直す）
- リモート：空き（きっかけ待ち）＝ミラー列をリモート面越しに往復させる専用テストは無い（HTTP 越しに実 rowversion を運ぶ経路自体は SyncSupport 行が押さえている）。MultiTargetRowVersionFixture にリモートサービスを足し、サーバーが QuickER 版 SQLite と SQL Server のリモートで別の区切りで流す見込み

### `ComputedColumn`

計算列・生成列（[ComputedColumn] による INSERT / UPDATE 除外・SELECT では読む）

- QuickER 版 SQL Server：担当＝`ComputedColumnAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`ComputedColumnAdoSqliteDiagramDdlRuntimeTests`・`ComputedColumnAdoSqliteRuntimeTests`
- EF Core SQL Server：非該当＝計算列フィクスチャはマルチターゲットで、EF Core とは生成時に排他。Fluent の ValueGeneratedOnAddOrUpdate は生成テキストの両アームテストが固定する
- EF Core SQLite：非該当＝計算列フィクスチャはマルチターゲットで、EF Core とは生成時に排他。Fluent の ValueGeneratedOnAddOrUpdate は生成テキストの両アームテストが固定する
- EF Core PostgreSQL：非該当＝計算列フィクスチャはマルチターゲットで、EF Core とは生成時に排他。Fluent の ValueGeneratedOnAddOrUpdate は生成テキストの両アームテストが固定する
- EF Core MySQL：非該当＝計算列フィクスチャはマルチターゲットで、EF Core とは生成時に排他。Fluent の ValueGeneratedOnAddOrUpdate は生成テキストの両アームテストが固定する
- EF Core Oracle：非該当＝計算列フィクスチャはマルチターゲットで、EF Core とは生成時に排他。Fluent の ValueGeneratedOnAddOrUpdate は生成テキストの両アームテストが固定する
- インメモリ：非該当＝インメモリは式を評価しない＝計算列も普通のプロパティとして値を保つ（意図的な割り切り）
- リモート：空き（きっかけ待ち）＝リモート面越しの専用テストは無い（除外は転送経路でなく EntitySaveMetadata の側で効くが、保存の応答が計算列の値をクライアントへ書き戻すことはリモートの経路にだけある）。ComputedColumnFixture にリモートサービスを足して別の区切りで流す見込み

### `IdentityColumn`

非主キーの自動採番列（[IdentityColumn] による INSERT / UPDATE 除外・EF Core の ValueGeneratedOnAddOrUpdate・SELECT では読む）

- QuickER 版 SQL Server：担当＝`IdentityColumnSqlServerRuntimeTests`
- QuickER 版 SQLite：非該当＝自動採番列を持つ図は SQL Server 方言の図で、SQLite 単独の図に IDENTITY の概念が無い（除外は列自身の事実で方言に依らないため、SQL Server の実 DB で代表させている）
- EF Core SQL Server：担当＝`IdentityColumnSqlServerRuntimeTests`
- EF Core SQLite：非該当＝自動採番列を持つ図は SQL Server 方言の図で、SQLite 単独の図に IDENTITY の概念が無い（除外は列自身の事実で方言に依らないため、SQL Server の実 DB で代表させている）
- EF Core PostgreSQL：担当＝`IdentityColumnEfCorePostgreSqlRuntimeTests`
- EF Core MySQL：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- EF Core Oracle：空き（きっかけ待ち）＝この機能を EF Core 版のこの方言の実 DB で流すテストは無い（EF Core の列を方言ごとに分けて見えた空き）
- インメモリ：非該当＝インメモリは採番を行わない＝自動採番列も普通のプロパティとして値を保つ（意図的な割り切り）
- リモート：担当＝`IdentityColumnRemoteEfCoreSqlServerRuntimeTests`（サーバー：EF Core SQL Server）

### `ColumnTypeRole`

列の型 × 列の役割（主キー・一意・参照される列・採番・計算と、その重なり）の総当たりで、保存・取得・並べ替え・事前チェック・複製・転送の往復・EditModel・無制限バイナリの Stream が期待どおりに動くこと

- QuickER 版 SQL Server：空き（きっかけ待ち）＝組の生成とコンパイルは SQL Server の方言の出力で確かめるが、実 DB では流していない。ColumnTypeRoleRuntimeTestsBase の派生を 1 つ足せば流れる
- QuickER 版 SQLite：担当＝`ColumnTypeRoleAdoSqliteRuntimeTests`。作らない形＝`ColumnTypeRoleCells/database-made-column-from-diagram-ddl`（Accepted）・`ColumnTypeRoleCells/refused-by-generator`（Accepted）・`ColumnTypeRoleCells/sqlite-non-key-identity`（Accepted）
- EF Core SQL Server：空き（きっかけ待ち）＝組の EF Core のモデルは図の方言のプロバイダで接続なしに組むが、実 DB では PostgreSQL だけを流す。ColumnTypeRoleRuntimeTestsBase の派生を 1 つ足せば流れる
- EF Core SQLite：空き（きっかけ待ち）＝組の EF Core のモデルは図の方言のプロバイダで接続なしに組むが、実 DB では PostgreSQL だけを流す。ColumnTypeRoleRuntimeTestsBase の派生を 1 つ足せば流れる
- EF Core PostgreSQL：担当＝`ColumnTypeRoleEfCorePostgreSqlRuntimeTests`。作らない形＝`ColumnTypeRoleCells/database-made-column-from-diagram-ddl`（Accepted）・`ColumnTypeRoleCells/postgresql-missing-type`（Accepted）・`ColumnTypeRoleCells/postgresql-non-integer-identity`（Accepted）・`ColumnTypeRoleCells/refused-by-generator`（Accepted）
- EF Core MySQL：空き（きっかけ待ち）＝組の EF Core のモデルは図の方言のプロバイダで接続なしに組むが、実 DB では PostgreSQL だけを流す。ColumnTypeRoleRuntimeTestsBase の派生を 1 つ足せば流れる
- EF Core Oracle：空き（きっかけ待ち）＝組の EF Core のモデルは図の方言のプロバイダで接続なしに組むが、実 DB では PostgreSQL だけを流す。ColumnTypeRoleRuntimeTestsBase の派生を 1 つ足せば流れる
- インメモリ：担当＝`ColumnTypeRoleInMemoryRuntimeTests`。作らない形＝`ColumnTypeRoleCells/refused-by-generator`（Accepted）
- リモート：空き（きっかけ待ち）＝転送の形（RemoteJson の往復）はどの組でも確かめるが、HTTP のサーバーとクライアントを通した操作は流していない。組ごとにサーバーを立てる派生が要る

### `ConditionRewrite`

同じ意味の条件を別の書き方（列の側の変換・値の出どころ・比べ方・一覧の作り方・混ぜ方）で書いても、列の型と使う場所のどれでも C# と同じ行が返ること

- QuickER 版 SQL Server：担当＝`ConditionRewriteAdoSqlServerRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/unreadable-column-type`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- QuickER 版 SQLite：担当＝`ConditionRewriteAdoSqliteRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- EF Core SQL Server：担当＝`ConditionRewriteEfCoreSqlServerRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- EF Core SQLite：担当＝`ConditionRewriteEfCoreSqliteRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/process-crash-outside-windows`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- EF Core PostgreSQL：担当＝`ConditionRewriteEfCorePostgreSqlRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- EF Core MySQL：担当＝`ConditionRewriteEfCoreMySqlRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- EF Core Oracle：担当＝`ConditionRewriteEfCoreOracleRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- インメモリ：担当＝`ConditionRewriteInMemoryRuntimeTests`。作らない形＝`ConditionRewriteCells/arithmetic-condition`（Accepted）・`ConditionRewriteCells/navigation-condition`（Accepted）・`ConditionRewriteCells/value-object-column`（Accepted）
- リモート：非該当＝Query() はリモート面に無く、式木は転送されない

### `SyncSupport`

双方向同期支援（差分ダウンロード・トリガーの記録・削除伝搬・競合収集・適用中の印）

- QuickER 版 SQL Server：担当＝`SyncModelSqlServerRuntimeTests`・`SyncSupportAdoSqlServerComputedBinaryRuntimeTests`・`SyncSupportAdoSqlServerFixtureRuntimeTests`・`SyncSupportAdoSqlServerKeyCollationRuntimeTests`・`SyncSupportAdoSqlServerKeyPagingRuntimeTests`・`SyncSupportAdoSqlServerScenarioPart2RuntimeTests`・`SyncSupportAdoSqlServerSmallChunkRuntimeTests`・`SyncSupportAdoSqlServerTriggerRuntimeTests`・`SyncSupportConfigMatrixRuntimeTests`。作らない形＝`SyncModelGenerator/delete-all-rows-of-items-folders-labels`（Accepted）・`SyncModelGenerator/empty-blobs`（Accepted）・`SyncModelGenerator/existing-violation-in-unnumbered-child`（Pending：区切り H（特別な列））・`SyncModelGenerator/failing-writes`（Accepted）・`SyncModelGenerator/four-or-more-devices`（Accepted）・`SyncModelGenerator/mirror-import-events`（Accepted）・`SyncModelGenerator/mode-policy-switch-within-seed`（Accepted）・`SyncModelGenerator/multiple-unbounded-binary-columns-per-table`（Pending：きっかけ待ち（除外した無制限バイナリ列を 2 本以上持つ表の同期））・`SyncModelGenerator/null-unique-values`（Accepted）・`SyncModelGenerator/pending-discard`（Accepted）・`SyncModelGenerator/refresh-interrupt-apply-skip`（Accepted）・`SyncModelGenerator/rekey-onto-key-during-pre-upload-copy`（Pending：（未起動））・`SyncModelGenerator/rekey-owed-rows-moved-with-runs-not-carrying-blobs`（Accepted）・`SyncModelGenerator/rekey-rows-with-children`（Accepted）・`SyncModelGenerator/rekey-rows-with-owed-blobs`（Accepted）・`SyncModelGenerator/reused-event-keys`（Accepted）・`SyncModelGenerator/server-extras`（Accepted）・`SyncModelGenerator/server-instead-of-triggers`（Accepted）・`SyncModelGenerator/server-rewrite-triggers`（Accepted）・`SyncModelGenerator/small-download-row-limit`（Accepted）・`SyncModelGenerator/stale-entity-saves`（Accepted）・`SyncModelGenerator/transport-wide-seed-mode-policy`（Accepted）
- QuickER 版 SQLite：担当＝`SyncModelRuntimeTests`・`SyncSupportAdoSqliteEngineRuntimeTests`・`SyncSupportAdoSqliteKeyTextRuntimeTests`・`SyncSupportAdoSqliteScenarioPart2RuntimeTests`・`SyncSupportAdoSqliteTriggerRuntimeTests`。作らない形＝`SyncModelGenerator/delete-all-rows-of-items-folders-labels`（Accepted）・`SyncModelGenerator/empty-blobs`（Accepted）・`SyncModelGenerator/existing-violation-in-unnumbered-child`（Pending：区切り H（特別な列））・`SyncModelGenerator/failing-writes`（Accepted）・`SyncModelGenerator/four-or-more-devices`（Accepted）・`SyncModelGenerator/mirror-import-events`（Accepted）・`SyncModelGenerator/mode-policy-switch-within-seed`（Accepted）・`SyncModelGenerator/multiple-unbounded-binary-columns-per-table`（Pending：きっかけ待ち（除外した無制限バイナリ列を 2 本以上持つ表の同期））・`SyncModelGenerator/null-unique-values`（Accepted）・`SyncModelGenerator/pending-discard`（Accepted）・`SyncModelGenerator/refresh-interrupt-apply-skip`（Accepted）・`SyncModelGenerator/rekey-onto-key-during-pre-upload-copy`（Pending：（未起動））・`SyncModelGenerator/rekey-owed-rows-moved-with-runs-not-carrying-blobs`（Accepted）・`SyncModelGenerator/rekey-rows-with-children`（Accepted）・`SyncModelGenerator/rekey-rows-with-owed-blobs`（Accepted）・`SyncModelGenerator/reused-event-keys`（Accepted）・`SyncModelGenerator/server-extras`（Accepted）・`SyncModelGenerator/small-download-row-limit`（Accepted）・`SyncModelGenerator/stale-entity-saves`（Accepted）
- EF Core SQL Server：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core SQLite：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core PostgreSQL：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core MySQL：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core Oracle：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- インメモリ：非該当＝同期はサーバー DB とローカル DB の 2 つの実 DB の間の話で、インメモリにはミラーすべきサーバー版を採番する主体が居ない
- リモート：担当＝`SyncModelHttpRuntimeTests`（サーバー：QuickER 版 SQLite）・`SyncSupportConfigMatrixRuntimeTests`（サーバー：QuickER 版 SQL Server）・`SyncSupportRemoteAdoSqlServerFixtureRuntimeTests`（サーバー：QuickER 版 SQL Server）・`SyncSupportRemoteAdoSqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`SyncSupportRemoteAdoSqliteHttpSourceRuntimeTests`（サーバー：QuickER 版 SQLite）・`SyncSupportRemoteAdoSqliteScenarioPart2RuntimeTests`（サーバー：QuickER 版 SQLite）・`SyncSupportRemoteAdoSqliteScenarioPart3RuntimeTests`（サーバー：QuickER 版 SQLite）・`SyncSupportRemoteAdoSqliteScenarioPart4RuntimeTests`（サーバー：QuickER 版 SQLite）・`SyncSupportRemoteAdoSqliteSmallChunkRuntimeTests`（サーバー：QuickER 版 SQLite）・`SyncSupportRemoteBinaryTransferResponseRuntimeTests`（サーバー：リポジトリなし）・`SyncSupportRemoteEndpointRegistrationRuntimeTests`（サーバー：リポジトリなし）。作らない形＝`SyncModelGenerator/delete-all-rows-of-items-folders-labels`（Accepted）・`SyncModelGenerator/empty-blobs`（Accepted）・`SyncModelGenerator/existing-violation-in-unnumbered-child`（Pending：区切り H（特別な列））・`SyncModelGenerator/failing-writes`（Accepted）・`SyncModelGenerator/four-or-more-devices`（Accepted）・`SyncModelGenerator/mirror-import-events`（Accepted）・`SyncModelGenerator/mode-policy-switch-within-seed`（Accepted）・`SyncModelGenerator/multiple-unbounded-binary-columns-per-table`（Pending：きっかけ待ち（除外した無制限バイナリ列を 2 本以上持つ表の同期））・`SyncModelGenerator/null-unique-values`（Accepted）・`SyncModelGenerator/pending-discard`（Accepted）・`SyncModelGenerator/refresh-interrupt-apply-skip`（Accepted）・`SyncModelGenerator/rekey-onto-key-during-pre-upload-copy`（Pending：（未起動））・`SyncModelGenerator/rekey-owed-rows-moved-with-runs-not-carrying-blobs`（Accepted）・`SyncModelGenerator/rekey-rows-with-children`（Accepted）・`SyncModelGenerator/rekey-rows-with-owed-blobs`（Accepted）・`SyncModelGenerator/reused-event-keys`（Accepted）・`SyncModelGenerator/server-extras`（Accepted）・`SyncModelGenerator/small-download-row-limit`（Accepted）・`SyncModelGenerator/stale-entity-saves`（Accepted）・`SyncModelGenerator/transport-wide-seed-mode-policy`（Accepted）

### `SyncRefresh`

洗い替え（全消し＋サーバー全行の流し込み・未送信変更の拒否と force・FK 順・アンカーの継続）

- QuickER 版 SQL Server：担当＝`SyncModelSqlServerRuntimeTests`・`SyncSupportAdoSqlServerSmallChunkRuntimeTests`。作らない形＝`SyncModelGenerator/refresh-interrupt-apply-skip`（Accepted）・`SyncModelGenerator/small-download-row-limit`（Accepted）
- QuickER 版 SQLite：担当＝`SyncModelRuntimeTests`・`SyncSupportAdoSqliteEngineRuntimeTests`。作らない形＝`SyncModelGenerator/refresh-interrupt-apply-skip`（Accepted）・`SyncModelGenerator/small-download-row-limit`（Accepted）
- EF Core SQL Server：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core SQLite：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core PostgreSQL：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core MySQL：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- EF Core Oracle：非該当＝同期支援はマルチターゲット前提で、EF Core とは生成時に排他
- インメモリ：非該当＝洗い替えはサーバー DB の全行でローカル DB を作り直す操作で、インメモリには作り直す先の実 DB が無い
- リモート：担当＝`SyncModelHttpRuntimeTests`（サーバー：QuickER 版 SQLite）・`SyncSupportRemoteAdoSqliteSmallChunkRuntimeTests`（サーバー：QuickER 版 SQLite）。作らない形＝`SyncModelGenerator/refresh-interrupt-apply-skip`（Accepted）・`SyncModelGenerator/small-download-row-limit`（Accepted）

### `DialectPortability`

方言可搬フィクスチャの実 DB 実行（PostgreSQL / MySQL / Oracle / SQLite）

- QuickER 版 SQL Server：非該当＝可搬フィクスチャは EF Core 単独出力で生成しており QuickER 版 Repository を持たない
- QuickER 版 SQLite：非該当＝可搬フィクスチャは EF Core 単独出力で生成しており QuickER 版 Repository を持たない
- EF Core SQL Server：空き（きっかけ待ち）＝可搬フィクスチャを SQL Server の実 DB で流すテストは無い（SQL Server の EF Core 版は SQL Server 方言のフィクスチャで CrudParity 行が持つ）
- EF Core SQLite：担当＝`DialectPortabilityEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：担当＝`DialectPortabilityEfCorePostgreSqlRuntimeTests`
- EF Core MySQL：担当＝`DialectPortabilityEfCoreMySqlRuntimeTests`
- EF Core Oracle：担当＝`DialectPortabilityEfCoreOracleRuntimeTests`
- インメモリ：非該当＝可搬フィクスチャは EF Core 単独出力で生成しており QuickER 版 Repository を持たない（インメモリは方言に依らないため可搬性の検証対象にならない）
- リモート：非該当＝可搬フィクスチャは EF Core 単独出力で生成しており QuickER 版 Repository を持たない

### `EditModelValidateUniqueness`

EditModel.ValidateUniquenessAsync（DB 照合による重複検出）

- QuickER 版 SQL Server：担当＝`UniquenessCheckAdoSqlServerRuntimeTests`
- QuickER 版 SQLite：担当＝`EditModelValidateUniquenessAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝EditModel の照合の検証は QuickER 版（SQLite・SQL Server）とインメモリ・リモートだけ。EF Core 版の照合 SQL は UniquenessCheck 側で通している
- EF Core SQLite：空き（きっかけ待ち）＝EditModel の照合の検証は QuickER 版（SQLite・SQL Server）とインメモリ・リモートだけ。EF Core 版の照合 SQL は UniquenessCheck 側で通している
- EF Core PostgreSQL：空き（きっかけ待ち）＝EditModel の照合の検証は QuickER 版（SQLite・SQL Server）とインメモリ・リモートだけ。EF Core 版の照合 SQL は UniquenessCheck 側で通している
- EF Core MySQL：空き（きっかけ待ち）＝EditModel の照合の検証は QuickER 版（SQLite・SQL Server）とインメモリ・リモートだけ。EF Core 版の照合 SQL は UniquenessCheck 側で通している
- EF Core Oracle：空き（きっかけ待ち）＝EditModel の照合の検証は QuickER 版（SQLite・SQL Server）とインメモリ・リモートだけ。EF Core 版の照合 SQL は UniquenessCheck 側で通している
- インメモリ：担当＝`EditModelValidateUniquenessInMemoryRuntimeTests`
- リモート：担当＝`EditModelValidateUniquenessRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）

### `EditModelCheckReferences`

EditModel.CheckReferencesAsync（保存先の行の値で組んだ Entity の参照の照会）と、コレクションの CheckReferencesAsync（削除の印の行と Remove で抱えた行）

- QuickER 版 SQL Server：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- QuickER 版 SQLite：担当＝`EditModelValidateUniquenessAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core SQLite：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core PostgreSQL：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core MySQL：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core Oracle：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- インメモリ：担当＝`EditModelValidateUniquenessInMemoryRuntimeTests`
- リモート：担当＝`EditModelValidateUniquenessRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）

### `EditModelCollectionUniqueness`

EditModelCollection.ValidateUniquenessAsync（コレクションの全行の保存先との一括の重複検出）

- QuickER 版 SQL Server：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- QuickER 版 SQLite：担当＝`EditModelValidateUniquenessAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core SQLite：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core PostgreSQL：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core MySQL：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- EF Core Oracle：空き（きっかけ待ち）＝EditModel の照会を流す表（EditModelRepositoryCheckRows）は QuickER 版 SQLite・インメモリ・リモートだけで流す。EditModel の側は実装先に依らない共通のコードで、この実装先の Repository の答え（参照の照会・重複チェック）は ReferenceCheck・UniquenessCheck の行が受け持つが、EditModel から呼んだ組は流していない
- インメモリ：担当＝`EditModelValidateUniquenessInMemoryRuntimeTests`
- リモート：担当＝`EditModelValidateUniquenessRemoteAdoSqliteRuntimeTests`（サーバー：QuickER 版 SQLite）

### `RemoteContract`

リモート契約生成（I{Entity}RemoteRepository の面と、その裏に居る直結実装）

- QuickER 版 SQL Server：割り切り＝契約の面はエンジンに依らないため SQLite / EF Core の 2 実装で代表させている（根拠：src/QuickER.CodeGen.CSharp/CLAUDE.md「リモート契約生成」）
- QuickER 版 SQLite：担当＝`RemoteContractRuntimeTests`
- EF Core SQL Server：割り切り＝契約の面はエンジンに依らないため SQLite / EF Core の 2 実装で代表させている（根拠：src/QuickER.CodeGen.CSharp/CLAUDE.md「リモート契約生成」）
- EF Core SQLite：担当＝`RemoteContractRuntimeTests`
- EF Core PostgreSQL：割り切り＝契約の面はエンジンに依らないため SQLite / EF Core の 2 実装で代表させている（根拠：src/QuickER.CodeGen.CSharp/CLAUDE.md「リモート契約生成」）
- EF Core MySQL：割り切り＝契約の面はエンジンに依らないため SQLite / EF Core の 2 実装で代表させている（根拠：src/QuickER.CodeGen.CSharp/CLAUDE.md「リモート契約生成」）
- EF Core Oracle：割り切り＝契約の面はエンジンに依らないため SQLite / EF Core の 2 実装で代表させている（根拠：src/QuickER.CodeGen.CSharp/CLAUDE.md「リモート契約生成」）
- インメモリ：割り切り＝契約の面はエンジンに依らないため SQLite / EF Core の 2 実装で代表させている（根拠：src/QuickER.CodeGen.CSharp/CLAUDE.md「リモート契約生成」）
- リモート：非該当＝契約そのものは HTTP を経由しない（HTTP 側は RemoteTransport 行）

### `RemoteTransport`

HTTP 転送層（health・エラー分類と詳細秘匿・応答本文・VO 本文・keyed 登録・認可の明示選択）

- QuickER 版 SQL Server：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- QuickER 版 SQLite：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- EF Core SQL Server：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- EF Core SQLite：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- EF Core PostgreSQL：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- EF Core MySQL：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- EF Core Oracle：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- インメモリ：非該当＝転送層はサーバー背後のエンジンに依らない（サーバーの背後が QuickER 版と EF Core の 2 通りでも同じことは、CrudParity 行の RemoteService 系と実装先の一致のリモート 2 つの実装先が見る）
- リモート：担当＝`RemoteTransportRemoteAdoSqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`RemoteTransportRemoteAdoSqliteAccessRuntimeTests`（サーバー：QuickER 版 SQLite）・`RemoteTransportRemoteAdoSqliteErrorDetailRuntimeTests`（サーバー：QuickER 版 SQLite）・`RemoteTransportRemoteAdoSqliteHealthRuntimeTests`（サーバー：QuickER 版 SQLite）・`RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests`（サーバー：QuickER 版 SQLite）・`RemoteTransportRemoteAdoSqliteKeyedRegistrationRuntimeTests`（サーバー：QuickER 版 SQLite）・`RemoteTransportRemoteConnectivityRuntimeTests`（サーバー：リポジトリなし）・`RemoteTransportRemoteResponseBodyRuntimeTests`（サーバー：リポジトリなし）・`RemoteTransportRemoteServerEngineRuntimeTests`（サーバー：リポジトリなし）・`RemoteTransportRemoteValueObjectBodyRuntimeTests`（サーバー：リポジトリなし）

### `Connectivity`

DB に届かない失敗（接続を開く段＝閉じたポート・名前の解決・答えない相手・リセット・EF Core の再試行の戦略）を、生成の判定 RemoteConnectivity.IsUnreachable が真と答え、書き込みも結果不明として包まないこと。リモートは、生成サーバーの裏の DB に届かない失敗をサーバーが 503 で答え、クライアントの読み取りが届かない・書き込みが結果不明になること（DB のコンテナを使わない）

- QuickER 版 SQL Server：担当＝`ConnectivityAdoSqlServerRuntimeTests`・`ConnectivityAdoSqlServerStatementRuntimeTests`
- QuickER 版 SQLite：非該当＝SQLite はファイルの DB でネットワークを使わず、接続を開く段の届かない失敗が起きない
- EF Core SQL Server：担当＝`ConnectivityEfCoreSqlServerRuntimeTests`・`ConnectivityEfCoreSqlServerStatementRuntimeTests`
- EF Core SQLite：非該当＝SQLite はファイルの DB でネットワークを使わず、接続を開く段の届かない失敗が起きない
- EF Core PostgreSQL：担当＝`ConnectivityEfCorePostgreSqlRuntimeTests`・`ConnectivityEfCorePostgreSqlStatementRuntimeTests`
- EF Core MySQL：担当＝`ConnectivityEfCoreMySqlRelayRuntimeTests`・`ConnectivityEfCoreMySqlRuntimeTests`・`ConnectivityEfCoreMySqlStatementRuntimeTests`
- EF Core Oracle：担当＝`ConnectivityEfCoreOracleRuntimeTests`・`ConnectivityEfCoreOracleStatementRuntimeTests`
- インメモリ：非該当＝インメモリに接続が無い
- リモート：担当＝`ConnectivityRemoteAdoSqlServerRuntimeTests`（サーバー：QuickER 版 SQL Server）・`ConnectivityRemoteEfCoreSqlServerRuntimeTests`（サーバー：EF Core SQL Server）

### `SqlExecutorInjection`

DI 登録した ISqlExecutor が生 SQL 経路へ実際に届くこと

- QuickER 版 SQL Server：割り切り＝注入経路はテンプレート上で方言に依らないため SQLite で代表させている（根拠：src/QuickER.CodeGen.CSharp/CLAUDE.md「DB アクセスの排他と単独出力」）
- QuickER 版 SQLite：担当＝`SqlExecutorInjectionAdoSqliteRuntimeTests`
- EF Core SQL Server：空き（きっかけ待ち）＝EF Core 版も同じ省略可能引数を持つが実行時検証は無い
- EF Core SQLite：空き（きっかけ待ち）＝EF Core 版も同じ省略可能引数を持つが実行時検証は無い
- EF Core PostgreSQL：空き（きっかけ待ち）＝EF Core 版も同じ省略可能引数を持つが実行時検証は無い
- EF Core MySQL：空き（きっかけ待ち）＝EF Core 版も同じ省略可能引数を持つが実行時検証は無い
- EF Core Oracle：空き（きっかけ待ち）＝EF Core 版も同じ省略可能引数を持つが実行時検証は無い
- インメモリ：非該当＝インメモリに生 SQL 経路が無い
- リモート：非該当＝生 SQL はリモート面に無い

### `ForeignKeyDefault`

生成 SqlConnectionFactory が FK 検査を既定で有効にすること

- QuickER 版 SQL Server：非該当＝SQL Server は FK を常に検査するため既定の補完という概念が無い
- QuickER 版 SQLite：担当＝`ForeignKeyDefaultAdoSqliteRuntimeTests`
- EF Core SQL Server：非該当＝接続文字列の組み立ては QuickER 版 Repository の責務
- EF Core SQLite：非該当＝接続文字列の組み立ては QuickER 版 Repository の責務
- EF Core PostgreSQL：非該当＝接続文字列の組み立ては QuickER 版 Repository の責務
- EF Core MySQL：非該当＝接続文字列の組み立ては QuickER 版 Repository の責務
- EF Core Oracle：非該当＝接続文字列の組み立ては QuickER 版 Repository の責務
- インメモリ：非該当＝インメモリに接続が無い
- リモート：非該当＝接続はサーバー側の構成

### `BusyTimeoutDefault`

SQLite の接続を開くたびに busy timeout を待ち時間（Default Timeout・EF Core はコマンドタイムアウト）へ合わせること

- QuickER 版 SQL Server：非該当＝SQL Server のロック待ちは CommandTimeout が決め、接続に当てる設定が無い
- QuickER 版 SQLite：担当＝`BusyTimeoutDefaultAdoSqliteRuntimeTests`
- EF Core SQL Server：非該当＝SQL Server のロック待ちは CommandTimeout が決め、接続に当てる設定が無い
- EF Core SQLite：担当＝`BusyTimeoutDefaultEfCoreSqliteRuntimeTests`
- EF Core PostgreSQL：非該当＝busy timeout は SQLite の接続の設定で、PostgreSQL・MySQL・Oracle に当てる設定が無い
- EF Core MySQL：非該当＝busy timeout は SQLite の接続の設定で、PostgreSQL・MySQL・Oracle に当てる設定が無い
- EF Core Oracle：非該当＝busy timeout は SQLite の接続の設定で、PostgreSQL・MySQL・Oracle に当てる設定が無い
- インメモリ：非該当＝インメモリに接続が無い
- リモート：非該当＝接続はサーバー側の構成

### `ValueConversion`

SQLite の格納値から列の型への変換（TEXT から TimeSpan 等・REAL から decimal・long から ulong）

- QuickER 版 SQL Server：非該当＝SQL Server は対応する SQL 型を持ち、この変換経路を通らない
- QuickER 版 SQLite：担当＝`ValueConversionAdoSqliteColumnEdgePlainRuntimeTests`・`ValueConversionAdoSqliteColumnEdgeRuntimeTests`・`ValueConversionAdoSqliteRuntimeTests`・`ValueConversionAdoSqliteStoredTextPlainRuntimeTests`・`ValueConversionAdoSqliteStoredTextRuntimeTests`
- EF Core SQL Server：非該当＝SQL Server は対応する SQL 型を持ち、この変換経路を通らない
- EF Core SQLite：担当＝`ValueConversionEfCoreSqliteColumnEdgeRuntimeTests`・`ValueConversionEfCoreSqliteStoredTextPlainRuntimeTests`・`ValueConversionEfCoreSqliteStoredTextRuntimeTests`
- EF Core PostgreSQL：非該当＝値変換は EF Core の ValueConverter の責務
- EF Core MySQL：非該当＝値変換は EF Core の ValueConverter の責務
- EF Core Oracle：非該当＝値変換は EF Core の ValueConverter の責務
- インメモリ：非該当＝インメモリは CLR 値をそのまま保持する
- リモート：非該当＝転送は JSON で、SQLite の格納表現に依らない

## 方針で作らない形

### QuickER 版を先にする（`quicker-first`）

根拠：tests/QuickER.Tests/TestSupport/CLAUDE.md「作らない形の宣言」。区切り：きっかけ待ち（EF Core だけの空き）。

- 台帳の Pending `fix-0924/column-shape/value-object`
- 台帳の Pending `fix-ct/column-shape/narrowing-cast`
- 台帳の Pending `fix-ct/column-shape/sign-cast`
- 台帳の Pending `fix-ct/column-shape/value-object`
- 台帳の Pending `fix-ct/comparison/equals-method`
- 台帳の Pending `fix-ct/comparison/equals-object`
- 台帳の Pending `fix-ct/value-pool/null-value`
- 台帳の Pending `fix-ct/value-shape/boxed`
- 台帳の Pending `fix-ct/value-shape/comparer-set`
- 台帳の Pending `fix-d3/column-shape/value-object`
- 台帳の Pending `fix-d3/query-path/execute-update`
- 台帳の Pending `fix-d3/value-shape/boxed`
- 台帳の Pending `fix-d3/value-shape/comparer-set`
- 台帳の Pending `fix-d3/value-shape/immutable-array`
- 台帳の Pending `fix-d3/value-shape/method-call`
- 台帳の Pending `ha1/comparison/equals-method`
- 台帳の Pending `ha1/comparison/equals-object`
- 台帳の Pending `ha1/value-shape/boxed`
- 台帳の Pending `ha1/value-shape/comparer-set`
- 台帳の Pending `ha2/comparison/equals-method`
- 台帳の Pending `ha2/comparison/equals-object`
- 台帳の Pending `ha2/value-shape/boxed`
- 台帳の Pending `ha2/value-shape/comparer-set`
- 台帳の Pending `ha3/column-shape/value-object`
- 台帳の Pending `ha3/value-pool/null-value`
- 台帳の Pending `ha3/value-shape/boxed`
- 台帳の Pending `ha3/value-shape/comparer-set`
- 台帳の Pending `ha4/comparison/equals-method`
- 台帳の Pending `ha4/comparison/equals-object`
- 台帳の Pending `ha4/value-pool/null-value`
- 台帳の Pending `ha4/value-shape/boxed`
- 台帳の Pending `ha4/value-shape/comparer-set`
- 台帳の Pending `m6-json-collection/column-shape/value-object`
- 台帳の Pending `m6api-a2-efcore-culture-comparison/query-path/execute-update`
- 台帳の Pending `m7-sm3-sqlserver-code-page-text/range/EfCoreSqlServer`
- 台帳の Pending `old-758cbbf/column-shape/value-object`
- 台帳の Pending `old-758cbbf/value-pool/null-value`
- 台帳の Pending `old-758cbbf/value-shape/boxed`
- 台帳の Pending `old-758cbbf/value-shape/comparer-set`
- 台帳の Pending `old-ac0aecc/column-shape/value-object`
- 台帳の Pending `old-ac0aecc/value-pool/null-value`
- 台帳の Pending `old-ac0aecc/value-shape/boxed`
- 台帳の Pending `old-ac0aecc/value-shape/comparer-set`
- 台帳の Pending `old-ac0aecc/value-shape/constant`
- 台帳の Pending `p1/value-pool/null-value`
- 台帳の Pending `p1/value-shape/boxed`
- 台帳の Pending `p1/value-shape/comparer-set`
- 台帳の Pending `xb3/column-type/floating`
- 台帳の Pending `xb4/value-shape/boxed`
- 台帳の Pending `xb4/value-shape/comparer-set`
- 台帳の Pending `xt2/column-shape/value-object`
- 台帳の Pending `xt5/column-shape/value-object`
