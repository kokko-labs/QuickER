# QuickER.Runtime.Sync の詳細：生成・診断・ガードの一覧

索引は `src/QuickER.Runtime.Sync/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 正本と生成物の置き場

- `Runtime.Sync.g.cs` は `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban` から再生成するパッケージ用ソースで、手編集しない。
- 固定のエンジンはこのパッケージ（Core への ProjectReference のみ・PackageReference ゼロ）。分割生成では `Runtime.Sync.g.cs`。
  - 公開の型：同期のエンジン `SyncEngine`（`SyncAsync`・`UploadAsync`・`DownloadAsync`・`RefreshAsync`・`GetPendingChangesAsync`・`DiscardPendingChangesAsync` の 2 つ・`DiscardAllPendingChangesAsync`・定数 `LocalRowChangesDataKey`）・`SyncTable`（抽象の基底・外のアセンブリから派生できない）・`SyncTable<TEntity, TKey>`・記述子 `SyncTableDescriptor<,>` と `ISyncTableDescriptor`・差分ソース `ISyncServerSource<,>` と `DirectSyncSource<,>` / `VersionlessDirectSyncSource<,>` / `HttpSyncServerSource<,>`（リモートサービス併用時）・記録の部品 `SyncLocalTracking` / `SyncLocalTrackingGuard`・結果と例外の型。
  - 状態の表の読み書きは internal の `SyncState` の 1 か所にある（エンジンの本体と表の側に SQL の写しを置かない）。未送信の行は `SyncUnsentRow`、行の状態は `SyncRowState`、適用の計画は `SyncApplyPlan`、捨てる行は `SyncDiscard`、取得の道は `SyncDownloadRoute`（どれも internal）。
- 表ごとのコード（記述子・直結／HTTP 差分ソース・DI 登録）は生成側の `Repositories.Sync.g.cs`。
- 固定型は記述子を受け取る形にしてある：表ごとの生成物は `SyncTableDescriptor<TEntity,TKey>`（テーブル名・ルート名・SQL・キー／版の読み書き・バイナリ列・親の参照）をデータとして持ち、振る舞いは sealed の `SyncTable<,>` と差分ソースの固定クラスにある。
- ローカルの変更はローカルの SQLite の中のトリガーが記録する（「ローカルの変更の記録（SyncLocalTracking）」）。どの入口（Repository・生 SQL）の書き込みも同じに記録される。

## 生成の条件と診断

- bool オプション `GenerateSyncSupport`（既定 false。CLI `--generate-sync-support`／GUI「双方向同期の支援コードを生成する」＝QuickER 版 Repository を生成し、対象 DB が両方言のときだけ表示する）。
- 対象は Repository 契約を持つ全テーブル（単一主キー）。rowversion の有無は対象でなくモードを決める（版あり＝増分＋競合検出／版なし＝後勝ち・全量スキャン）。
- 生成時エラーは 3 つ：実効方言が sqlserver+sqlite のちょうど 2 つでない／`GenerateRepositories` が false／同期できる表が 0 件（`CodeGen_Error_SyncSupportRequiresEligibleTables`）。ガード：`CodegenCaseTests` の行 `diag-sync-requires-both-dialects-sqlite`・`diag-sync-requires-both-dialects-sqlserver`・`diag-sync-requires-repository-implementations`・`diag-sync-requires-an-eligible-table`。
- 対象一覧は Info 診断 `CodeGen_Info_SyncSupportTables` で FK 順のまま通知する（ガード：`CodegenCaseTests` の行 `diag-sync-target-tables-info-in-foreign-key-order`）。
- **名前がスキーマ修飾の表（`SchemaQualifiedName.TrySplit` が真）は同期の対象から外し、Warning `CodeGen_Warning_SyncSchemaQualifiedTables` で名指しする**。SQLite ではその表が別の DB の表になり、`main` の状態の表へ書くトリガーを付けられないため。参照元（`LocalReferences`・`UnlistedReferencingTableNames`）にも数えない。同期できる表が 1 つも残らなければ、上の「0 件」の生成時エラー。
  - 判定の正本は `CSharpGenerationModelBuilder.IsSchemaQualifiedTable`（同期できる表の判定もこれを通す）。
  - 外さないと、トリガーを張れない表を記述子に持つエンジンが生成され、実行時に初めて止まる。
  - ガード：`CodegenCaseTests` の行 `diag-sync-schema-qualified-table-excluded-with-warning`・`diag-sync-only-schema-qualified-tables-is-error`・`diag-sync-schema-qualified-table-without-sync-support-no-warning`。
- **図で同期の対象にしない印（`Entity.ExcludeFromSync`）の表は同期の対象から外し、Info `CodeGen_Info_SyncFlaggedTables` で名指しする**（スキーマ修飾の Warning には数えない）。印の表は記述子を持たないが、main の DB にあるので参照元（`LocalReferences`・`UnlistedReferencingTableNames`）には数える。同期する表が DB の持つ外部キーで印の表を参照すれば Warning `CodeGen_Warning_SyncReferencesFlaggedParent` で「子 → 親」を名指しする（親の行は運ばれない。論理の外部キーは名指ししない）。判定の正本と生成物の形は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の対象の判定」、実行時の片付けは「図で同期の対象にしない表の片付け」。
- 主キーの列に NULL 許容の印がある表も対象にする。C# 生成は主キーの列を NOT NULL とみなすので、記述子の `ReadKey` はほかの表と同じく NULL を許さないキーの型を読む（正本は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「主キーの列の NULL 許容」。ガード：`CodegenCaseTests` の行 `compile-nullable-primary-key-sync` / `compile-nullable-primary-key-sync-string-value-objects`）。
- 同期対象の表の主キーが固定長の文字列（nchar / char）なら `CodeGen_Warning_SyncFixedLengthStringPrimaryKeys` で「表.列（型）」を名指しし、可変長の型を勧める。
  - 理由：SQL Server は値を宣言長まで空白で詰めて返すので、ローカルで作った行のキーが同期の後に空白詰めのキーへ置き換わり、詰めていないキーを参照する子の行があると 2 行のまま収束しない（キーの序数照合では直せない）。
  - 判定は型名の文字列でなく正規型の種類（`FixedString` / `AnsiFixedString`）。`CanonicalTypeTokenAttacher` が `CSharpTypeInfo.IsFixedLengthString` を立てる。正本は `CSharpCodeGenerationService.BuildSyncFixedLengthKeyLines`。
  - ガード：`CodegenCaseTests` の行 `diag-sync-fixed-length-key-warning-nchar` / `diag-sync-fixed-length-key-warning-char` / `diag-sync-fixed-length-key-variable-nvarchar-no-warning` / `diag-sync-fixed-length-key-variable-varchar-no-warning` / `diag-sync-fixed-length-key-without-sync-support-no-warning` / `diag-sync-fixed-length-non-key-column-no-warning`（mutation 実証済み）・`CodegenConfig/Cases`。
- サーバー側の追加スキーマはゼロ。ローカルには `SyncLocalTracking` が状態の表 3 つ（`quicker_sync_state`・`quicker_sync_row`・`quicker_sync_table`）とトリガーを作る（「ローカルの変更の記録（SyncLocalTracking）」）。
  - エンジンが端末の DB に作る物（表・一時表・トリガー）の名前は `quicker_sync_` で始める（スキーマ同期の SQLite の取込がこの前置きで補助の表を外す。前置きの正本は `SyncAuxiliaryNames`・`src/QuickER.Dialects/CLAUDE.md`「双方向同期の補助の物の名前（SyncAuxiliaryNames）」）。テンプレートの名前は `SourceRuleTests` の規則 `sync-auxiliary-names-in-template`（表・索引）と `sync-auxiliary-trigger-names-in-template`（トリガー）が固定する。読めた `CREATE` の数の下限は規則ごとに持つので、種類ごとに規則を分けてある（合算すると、トリガーを読めなくなっても表の数で満たしてしまう）。
- 生成の固定：`SyncSupportGenerationTests`（経路の文字列・差分 SQL の方言ごとのクォート・混在図の版なしの表の生成形・除外列のコピー面）と `CodegenCaseTests` の行 `code-sync-on-emits-engine-and-per-entity-code`・`code-sync-off-emits-no-sync-types`・`exec-sync-descriptors-carry-parent-references-and-referencing-tables`・`exec-sync-parent-references-self-reference-and-unkeyable-skipped`。

## FK 順

- テーブルは図から求めたトポロジカル順（親→子）。送信の挿入・更新は親から、削除は子から送る。
- 循環参照で行き詰まったら、循環に属するテーブルを宣言順で 1 つだけ先に出して続ける（循環の外の子は親の後ろに保たれる）。
- ガード：`CodegenCaseTests` の行 `code-sync-tables-registered-in-foreign-key-order`・`code-sync-cycle-keeps-outside-child-after-parent`。

## 生成と DI

- DI は「ローカル半分」と「サーバー半分」に分かれ、転送経路の選択は 1 行の差：`AddGeneratedSyncEngine(localKey, excludeFromSync:)`＋`AddGeneratedDirectSyncSources(serverKey)` または `AddGeneratedHttpSyncSources(baseAddress ｜ HttpClient ファクトリ)`（`AddGeneratedSyncSupport` は全直結構成のための合成）。キー引数の `null` は非 keyed 登録。
- **`AddGeneratedSyncEngine` がエンジンを組む**：
  - 除外していない記述子で `SyncLocalTrackingGuard` を 1 つ作る。
  - ローカルの `ISqlConnectionFactory` の最後の登録（そのキーで）を、開くたびの確認つきの `ObservedSqlConnectionFactory` で包む登録に置き換える（`ObserveLocalConnections`）。内側は元の登録の作り方のまま作る（`LocalConnectionFactoryOf`＝factory の登録はその factory・インスタンスの登録はそのインスタンス・型の登録は登録時に 1 回作る `ActivatorUtilities.CreateFactory`）。寿命も元の登録のまま。ローカルの接続ファクトリの登録が無ければ、その場で名指しの `InvalidOperationException`。
  - スコープの `SyncEngine` を、包んだ接続ファクトリの `SqliteLocalRowStore` と、外部キーの順の `SyncTable<,>`（記述子と DI から引く差分ソース）で組む。差分ソースの登録を忘れると、エンジンの解決が無い差分ソースで失敗する。
  - **`AddGeneratedSyncEngine` の後でローカルの接続ファクトリを登録し直した構成は、エンジンを組むときに名指しの `InvalidOperationException`**（`ObservedLocalConnectionFactory`）。登録し直した接続ファクトリの接続は確認を通らず、ローカルの変更が記録されないまま同期が成功し続けるため。
  - ほかのキーの接続ファクトリを、包んだローカルの接続ファクトリへ向け直す登録（docs の「Switching the backend in a desktop app」の端末だけのモードの "server"）は、`AddGeneratedSyncEngine` の前でも後でもよい。向け直しはコンテナを組んだ後に解決され、エンジンが断るのはローカルのキーの登録し直しだけのため。向け直したキーの Repository と実行器の接続も開くたびの確認を通るので、トリガーを張り、残った適用中の印を戻してから書く。
  - 図で同期の対象にしない表はそもそも記述子が無く、登録はその表のローカルの名前（`DiagramExcludedTableNames`）をガードの 2 つめの引数に渡す（「図で同期の対象にしない表の片付け」）。
  - 構築時の除外（`excludeFromSync`）は図を変えずにある構成だけで外す宣言：その表はエンジンの表に入らず（どの実行も降ろさず・削除を伝搬せず・洗い替えで置き換えない）、トリガーを張らないので行は記録されない。前の登録が張ったトリガーは外さない（記録は続くが送られない）。同期しない型の名前・図で同期の対象にしない型（`DiagramExcludedEntityTypes`。先に断り、メッセージで型を名指す）・全部の表を除外する指定は、登録時に `ArgumentException` で断る（判定は `ValidatedSyncExclusions` の 1 か所）。ラン単位の除外は `SyncOptions.ExcludedEntityTypes` で別物。
- keyed の Repository の登録（`AddGenerated{方言}Repositories` の keyed 版）の `SqlExecutor` と Repository は、接続ファクトリを DI から引く（`GetRequiredKeyedService<ISqlConnectionFactory>(key)`）。包んだ接続ファクトリが keyed の Repository の書き込みにも効くための前提（`_06` の側の事実）。ガード：`CodegenCaseTests` の行 `exec-keyed-repositories-use-connection-factory-registered-later`。
- 表ごとの DI は型引数付きヘルパー（`AddDirectSource` / `AddHttpSource` の 1 行／エンティティ）。
- ガード：`table:SyncTriggerGuard`（行 `di-unkeyed-registration-records-repository-writes`・`di-keyed-registration-records-repository-writes`・`di-local-only-server-key-writes-through-local-factory`・`di-instance-registered-connection-factory-is-wrapped`・`di-connection-factory-registered-after-sync-engine-is-refused`・`di-no-local-connection-factory-is-refused`・`di-excluded-table-gets-no-trigger-and-is-not-recorded`・`di-excluded-table-rows-referring-to-scope-refuse-refresh`・`di-excluding-everything-is-refused`・`di-unknown-exclusion-is-refused`・`di-tables-created-on-first-connection-are-recorded-from-next-connection`・`di-sync-through-registered-engine-uploads-and-downloads`）と、構成の行列（`SyncSupportConfigMatrixRuntimeTests`・影響の地図の名前 `SyncModel/Config`＝非 keyed と keyed・インスタンスの登録を含む登録の形と除外の組み合わせ）。

## 既知の限界

- 同じ DB へ 2 つのプロセスから同時に同期する形は直列にしない（ロックはプロセスの中だけ）。
- エンジンの列の足りない状態の表（`quicker_sync_row`）を持つ DB には、列を足さない。エンジンの最初の読み取りが SQLite の `no such column` の例外で止まる（適用は巻き戻る）。列 `owed_key` を足す前の作り直しのエンジンが作った状態の表もこれに当たる（docs の既知の制限）。
- 無制限バイナリ列を運ばない実行は送る前に写さないので、写し待ちの行の付け替えをその実行が送ると、移した blob は失われる（元のキーの削除がサーバーの blob を消し、付け替え先には端末の値かサーバーに前からあった blob が残る）。docs の既知の制限。ガード：作らない形の宣言 rekey-owed-rows-moved-with-runs-not-carrying-blobs（Accepted）。
- 送信の前の写しの最中（サーバーから blob を読んでからローカルの行へ書くまで）に、端末が同じキーへ写し待ちを持つ別の行を付け替えると、前の写す元の blob が後の行へ書かれ、後の行の写し待ちは消える。docs の既知の制限。割り込みの点は blob の読み出しに無く、守りは無い（作らない形の宣言 rekey-onto-key-during-pre-upload-copy＝Pending・直す区切りは未起動）。
- 1 回で全部の道（取得した行が閾値以下か、範囲の表に未送信がある実行）は、適用を 1 つのトランザクションで流し、その間書き込みのロックを持つ。ロックの時間は降ろす行の数に比例する（i7-13700K の P コアで 1 行あたり約 35 µs。閾値の 2 万行で約 0.7 秒）。未送信のある同期は降ろす行の上限（`DownloadRowLimit`・既定 30 万行）まで塊に入らないので、上限近くでは約 10 秒ロックを持ち、ほかの接続の書き込みはその間待つ（25 万行で 8.4〜8.8 秒を実測。失敗にはならない）。隙間（「塊ごとに確定する経路」の `ChunkWriteGap`）はこの道に効かない。
- 塊ごとに確定する経路は、入口の時点で行を取り終えていない表のサーバーのキーを、行より先に取る（削除の段が全部の表のキーを使うため）。キーを取った後・その表の行を取る前にサーバーで消えた行は、その実行では端末に残り、次の実行の削除伝搬で消える。ガード：`SyncEngineFixedRows`（行 `chunk-row-gone-after-keys-stays-until-next-sync`）。
- 塊ごとに確定する経路の削除の段は、塊より前に流れる。サーバーに無い親を消すと、端末の子（サーバーでは別の親へ付け替わっているが、その行は後の塊で降りる）が外部キーの違反になる形では、親を残す。1 回で全部の道なら同じ適用で消える親が、その実行の後も端末に残り、次の実行の削除伝搬で消える。ガード：同期のモデルの決定的なシナリオ（`SyncModelRuntimeTests` の行 `chunk-delete-stage-parent-gone-after-next-sync`。小さい塊の端末と直結の Theory の違いは `SyncModelSmallChunkScenarioDifferences` が理由つきで宣言する）。
- 塊ごとに確定する経路の持ち越しの行は、最後の段まで全部メモリに持つ（数の上限は無い）。
- 記録の仕組みを通らずに入った行（端末にもサーバーにも同じ行があるが、行の状態の表に状態が無い行）は、最初の同期か洗い替えが状態を付ける前に書くと、送信が正しく決まらない。更新は、サーバーが知らない行の未送信として記録され、Collect の同期が毎回 `DuplicateOnServer` の競合を報告する。削除は送られず、次の同期でサーバーの行が端末へ戻る（競合の報告は無い）。書く前に同期か洗い替えを 1 回流せば、その後の編集は競合なしに上がる。ガード：`SyncEngineFixedRows`（行 `stateless-row-update-before-first-sync-is-reported-as-duplicate-on-server`・`stateless-row-delete-before-first-sync-comes-back`・`stateless-rows-take-state-from-first-sync-then-edit-uploads-*` の 2 行＝同期と洗い替え）。
- サーバーへの書き込みが通った後に決着が失敗すると、次の Collect は自分が書いた行を相手に ModifiedOnServer を報告し続け、LocalWins の同期で収束する（docs の既知の制限）。ガード：`SyncEngineFixedRows`（行 `failure-after-server-write-before-settle-is-reported-until-local-wins`）。

## ガードテストの一覧

- 決定的なシナリオは同期のモデル（`SyncModelRuntimeTests`＝直結・`SyncModelHttpRuntimeTests`＝HTTP・`SyncModelSqlServerRuntimeTests`＝実 SQL Server・`SyncSupportRemoteAdoSqlServerRuntimeTests`＝HTTP × 実 SQL Server、SQL Server だけの既知の失敗は `SyncModelEngineTransports.SqlServerOnly`）が流す。転送の軸の目印は `ISyncModelTransportTests`。行の分割は `SyncModelRuntimeTests.ScenarioParts_CoverEveryScenarioOncePerTransport`、割り込みのシナリオの全積は `SyncModelRuntimeTests.InterruptScenarios_CoverEveryPointAndShape`、乱数の種の照合の正規化は `SyncModelRuntimeTests.Family`。仕組みは `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期のモデル（SyncModelRuntimeTests）」。
- 直結の乱数の種・小さい塊の端末・決まった形の行の表 `SyncEngineFixedRows`（影響の地図の名前 `table:SyncEngineFixed`）は `SyncSupportAdoSqliteEngineRuntimeTests`（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期のエンジンの決まった形の行」）。
- 差分ソースの HTTP の往復（アンカーの Base64・続きの有無・上限・全キー・400 の拒否・サーバー不在）は `SyncSupportRemoteAdoSqliteHttpSourceRuntimeTests`（in-process Kestrel）。NULL 許容の計算列・サーバーで NULL になった blob・一覧に載らない参照は `SyncEngineFixedRows` の行 `sync-fixture-nullable-computed-column-downloads-and-stays-null`・`sync-fixture-blob-cleared-on-server-is-cleared-locally`・`refresh-unlisted-referring-table-refuses-while-present-locally`。
- 実 SQL Server の固有は `SyncSupportAdoSqlServerFixtureRuntimeTests`（NULL を許す一意制約）と `SyncSupportRemoteAdoSqlServerFixtureRuntimeTests`。
- 値オブジェクト×同期は `SyncEngineFixedRows` の行 `sync-vo-new-row-with-excluded-not-null-blob-downloads`・`sync-vo-local-insert-without-version-uploads`・`sync-vo-server-version-written-back-through-value-object`・`sync-vo-serverwins-restores-row-with-server-version`（SyncVoFixture の端末）と、`table:SyncTriggerRecording`（行 `graph-save-delete-closure-value-object-key`＝キーだけのスタブのグラフ削除の記録）。
- エンジンがローカルの行を読み書きする口 `ILocalRowStore`（Core）と SQLite の実装 `SqliteLocalRowStore` は `CodegenCaseTests` の行 `exec-sync-local-row-store-*`（`src/QuickER.Runtime.Sqlite/CLAUDE.md`「ローカルの行を読み書きする口（SqliteLocalRowStore）」）。
- ローカルの変更の記録と開くたびの確認と DI の登録は `SyncSupportAdoSqliteTriggerRuntimeTests`（行の表 `SyncTriggerRecordingRows`・`SyncTriggerGuardRows`。コンテナなし。端末の組み立ては `SyncTriggerHarness`。仕組みは `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期のトリガーのテスト」）。
- 構成の行列は `SyncSupportConfigMatrixRuntimeTests`（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期の構成の行列」）、キーのテキストは `SyncSupportAdoSqliteKeyTextRuntimeTests`・`CodegenCaseTests` の行 `probe-sync-key-text-decimal-key`、生成は `SyncSupportGenerationTests`・`CodegenCaseTests` の行 `diag-sync-*`・`code-sync-*`。
