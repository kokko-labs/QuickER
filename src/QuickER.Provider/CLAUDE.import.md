# QuickER.Provider の詳細：取込

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### プロバイダの対称性

- 5 方言は同じ構造を持つ（SchemaImporter／`DdlGeneratorBase` 派生／型マップ／実 DB 統合テスト）。
  - 統合テストは SQL Server・PostgreSQL・MySQL・Oracle が Testcontainers、SQLite は実ファイル DB。
- 方言 SQL の説明コメントは SQL Server 版と同水準に揃える。
- スキーマインポータの基底クラス化は意図的に見送る（方言の差が大きい）。
- 共有部品は `ForeignKeyRelationshipBuilder`／`UniqueConstraintImportBuilder`／`SchemaTableEntry`。

### 取込の原則と取込の範囲

- 取込は「DB が宣言したとおりの型・制約だけを持ち帰り、持ち帰れなかったものは黙らせない」。
- 取込の範囲（方言ごとにどのスキーマを読むか）の正本は `docs/database.md`（.ja）の取込の範囲の節。
- 意味モデルが持たない物（パーティション・ドメイン型など）は、基底の形へ落として取り込み、取込警告で告げる。
- パーティション親（`PartitionDefinitionLost`）は SQL Server・PostgreSQL・MySQL・Oracle が出す。判定はどれもカタログの事実で行い、オプション文字列の部分一致にしない（方言ごとの判定は各方言の CLAUDE.md「取込」）。
- 無効化された制約は取り込まず、方言中立の `DisabledConstraintExcluded` で告げる（出すのは SQL Server と Oracle）。
  - Oracle は、取り込まない代わりに制約の中身を計画の文脈へ持ち帰り（`SchemaImportResult.UnmodeledConstraints`）、計画がその制約に断られる変更を外す（`src/QuickER.Provider/CLAUDE.sync-selection.md`「図に入らない制約に断られる変更」）。
  - 既存クエリの意味は変えず、告知専用の軽いクエリを分ける（除外の実効フィルタは既存クエリ側に残し、名指しだけを別クエリで拾う）。
  - 無効化された制約・テンポラル表・SQLite の PRAGMA の固定は `{SqlServer,Oracle,Sqlite}ImportFidelityIntegrationTests`、パーティションと SQLite の主キーの補正の固定は `{MySql,Sqlite}ImportFidelityIntegrationTests`。
- 型カタログが解析できない DB 型（`geometry`・`hierarchyid`・`sql_variant` など）は 5 方言とも `_ => Reference("string")` の安全側フォールバックへ落とし、`CSharpTypeInfo.IsFallbackType` を立てて生成時 Info 診断で名指しする。
  - 取込警告にはしない（PostGIS の `geometry` のように承知で使う型が取り込むたびに鳴って形骸化するため）。
  - 固定は `DialectTypeTableTests` のマッパーの行（`map-*`）・`CodegenCaseTests` の行 `code-fallback-type-column-is-string-property`・`CodegenCaseTests` の行 `diag-fallback-type-info-names-column`（Info 診断）。

### 計算列と生成列

- 計算列・生成列は `Column.IsComputed` を立てて取り込む。意味モデルは式を持たないので、式の喪失を `ComputedColumnExpressionLost` で告げる。
- 判定はカタログの事実で行い、語彙の部分一致にしない。方言ごとの判定は各方言の CLAUDE.md「取込」（SQL Server・PostgreSQL・MySQL・Oracle・SQLite）。
- 生成コードの書き込み除外と DDL の注意コメントは `src/QuickER.CodeGen.CSharp/CLAUDE.md`「計算列・生成列」。
- 固定は 5 方言の `*ImportFidelityIntegrationTests`。mutation 実証済み。

### 取込警告

- 器は `SchemaImportResult.Warnings`（`SchemaImportWarning`＝Kind / TableName / Subject / Detail の言語中立 record）。種別は `SchemaImportWarningKind`。
- 取り込んだ列の既定値の事実は `SchemaImportResult.ColumnDefaults` に持ち、図には保存しない。
- 取り込んだ文字列・バイト列の列の最大バイト数と文字集合の事実は `SchemaImportResult.ColumnByteLengths`（MySQL だけが `information_schema.COLUMNS` の `CHARACTER_OCTET_LENGTH`・`CHARACTER_SET_NAME` から埋める。ほかの 4 方言は空）に持ち、図には保存しない。同期の計画へ写すのは `SyncPlanContext.FromImport` の 1 か所（「外部キーの暗黙の外し直し」の列を伸ばす変更の判定だけが読む）。
- 書き直すと壊れる列の定義の事実は `SchemaImportResult.ColumnRewriteCheck`（判定器 `IColumnRewriteCheck`。MySQL だけが渡し、ほかの 4 方言は null）に持ち、図には保存しない。`SyncPlanContext.FromImport` が計画へ写す（`src/QuickER.Provider.MySql/CLAUDE.md`「カタログが正しく返さない定義」）。
- 自動採番の列と、その列で始まる索引の名前の事実は `SchemaImportResult.AutoIncrementColumns`（`required`。MySQL だけが埋め、ほかの 4 方言は空）に持ち、図には保存しない。計画の文脈でなく差分（`SchemaDiffService.Compute`）へ渡す（`src/QuickER.Provider/CLAUDE.sync-keys.md`「一意制約の差分」）。
- 文言は Provider の `SchemaImportWarningText` だけが持つ。
  - 取込は箇所ごとに 1 件を返し、`Group` が種別ごとに件数入りの見出しと箇所の項目へまとめる。
  - 図に入らないオブジェクトを外した種別（`SchemaImportWarningKinds.IsAggregated`）の項目は名前だけ、それ以外は箇所ごとの 1 文。
  - 表示側は飾りだけを付ける。GUI の `DbImportCommandService` は `ShowInformationDetails` に見出しと「  • 」の項目（警告ゼロなら `ShowInformation` の単文）、CLI の `quicker scaffold` は stderr へ見出しを `Cli_ImportWarningLine`（「Warning: 」）で包み、項目を「  - 」で字下げする。
  - 未知の種別は `ArgumentOutOfRangeException`。
- Provider の外に種別での分岐が無いことと、全種別 × 英日の文言は `SchemaImportWarningTextTests`（種別での分岐の走査ほか）と `DialectImportWarningTableTests`（全種別の文と見出し）が固定する。
- ガード：`Dialect/ImportWarnings`。

### データベースにだけある物の一覧

- 取込は、図に入らない物の名前と対象の列を `SchemaImportResult.DatabaseObjects` で返す。組み立ては `DatabaseObjectCollector` の 1 か所、カタログの読み方は方言ごとの `*DatabaseObjectReader`（SQLite は、取込が先に読んだ索引・トリガー・既定値をそのまま使う）。
- 画面に出すためだけの情報で、差分・同期の計画・DDL・C# 生成は読まない。計画に要る事実は `SyncPlanContext` の項目に足し、読む規則をガードの表に宣言する。
- 読めないとき（DB が断った・値のあるはずの列が NULL）は、読めた分も捨てて一覧の全体を `null` にし、`DatabaseObjectsUnavailable` で告げて、図の取込は続ける。警告に書くのは DB のエラーの文だけで、流した SQL と接続の情報を書かない。取り消しとプログラムの誤りは伝える。
- 式・本文・既定値の値は `SELECT` しない。式の列は、式があるかだけを DB の側で真偽値にする。
- 物は、取り込んだ表へ綴りまで一致で引いて付ける（`DatabaseObjectCollector.Find`）。大文字小文字だけ違うために捨てた表や、範囲の外の表の物を、残った表へ付けない。
- 図に入っている物は出さない。主キーと一意制約が使うインデックスを除く条件は、方言ごとに次を守る。
  - PostgreSQL は `pg_constraint.conindid` を `contype IN ('p', 'u')` で絞って引く。絞らないと、外部キーに参照される一意のインデックスまで消える（外部キーの行の `conindid` は親のインデックスを指す）。
  - MySQL の一意のインデックスは、一意制約として取り込まなかったもの（前方一致か式を含むもの）だけを出す。
  - Oracle の CHECK は、NOT NULL の分を DB の側で除く。
- MySQL の CHECK は 8.0.16 から問い合わせる（前の版は `ENFORCED` の列が無く、問い合わせが失敗する）。
- 並びはカタログの返す順に依らず、種類 → 一意が先 → 名前（序数）→ 相手の表で決める。照合順序で変わる並びだと、何も変わっていない取り直しで図が未保存になる。
- SQLite の CHECK は、カタログに無く、表の定義の原文を解くことになるので読まない（画面と docs で案内する）。
- 同期の画面は、計画の文が持つ表の名前から `SchemaDatabaseObjects.ForTableNames` で物を引く。綴りまで同じ DB の表、無ければ綴りまで同じ図の表と組になった DB の表で、大文字小文字を畳まない（計画の名前は図か DB の綴りのそのまま）。畳むと、`Dup` と `dup` を両方持つ DB で、`dup` だけを変える同期に `Dup` の物を出す。
  - ガード：`ImportSyncTests`（行 `sync-dialog-objects-lookup-*`）。mutation 実証済み。
- ガード：`table:DatabaseObjectImport`（物の形 × 5 方言。出る物か出ない理由のどちらかを必ず持つ）・`DatabaseObjectCollectorTests`・`rule:database-objects-not-read`・`rule:sync-plan-context-readers`・`parity:sync-plan-context-members-declared`。

### 範囲外を参照する外部キー

- 範囲外を参照する外部キーは親が図に無いのでリレーションにできない。除外して `ForeignKeyOutsideScope` で告げる。
- 範囲外の外部キーの告知は、取り込んだ子表の分だけにする（捨てた表の外部キーを名指ししない＝`TryGetExact` で引く）。
- 方言ごとの判定（MySQL の `= DATABASE()`・SQLite の参照先不在）は各方言の CLAUDE.md「取込」。

### 大文字小文字だけ違うテーブル名

- テーブル辞書は 5 方言共通で大文字小文字を区別しない（`SchemaTableEntry.KeyComparer`＝`SchemaNames` の規則に前後の空白の除去と SQL Server の `[schema].[name]` の角括弧の内側の空白を足したもの）。
  - 前後の空白だけ違うテーブル名も衝突として捨てる。
- 引用識別子などで `"Dup"` と `dup` が共存する DB では、後着を捨てて `TableNameCollision` で告げる。
  - 辞書の照合を序数一致へは変えない（`UniqueConstraintImportBuilder` が返す辞書も `OrdinalIgnoreCase` で、Ordinal 化しても一意制約の付け替えが残るため片肺になる）。
- 捨てるだけでは足りない。衝突して捨てた表の行（列・PK・説明・一意制約・FK）を素の `TryGetValue` で引くと、採用した表へ吸い寄せられて列が混ざる。
  - そのため全解決点（列・PK・説明・一意制約の `builder.Add` 前・FK の両端）で共有の `SchemaTableEntry.TryGetExact`（序数一致）を通す。
  - カタログが返す名前はどのクエリでも同じ実体名なので、序数一致まで求めても正当な行は落ちない。
- 生き残る側は並び順で決まるので、テーブルの列挙は照合順序に依らない並びにする（方言ごとの書き方は各方言の CLAUDE.md「取込」）。
- 固定は `{PostgreSql,Oracle,MySql,SqlServer,Sqlite}ImportFidelityIntegrationTests.Import_TableNamesDifferingOnlyInCase_KeepsOneAndWarns` と、捨てた表の範囲外の外部キー（Oracle・MySQL の `Import_OutOfScopeForeignKeyOfDiscardedTable_IsNotReported`・PG の `Import_OutOfScopeForeignKeys_AreReportedPerImportedTable`）。mutation 実証済み。

### 大文字小文字だけ違う列名

- 同じ表の中で大文字小文字か前後の空白だけ違う列名は、テーブル名と同じく後着を捨てて `ColumnNameCollision` で告げる。
  - `SchemaTableEntry.TryBeginColumn` が `SchemaNames` の規則で衝突を判定する。
- カタログの行から列を引く箇所は、すべて綴りまで一致の `TryGetColumnExact` を使う。
  - 4 方言（SQLite 以外）の PK・説明、5 方言が共有する一意制約（`UniqueConstraintImportBuilder.Attach`）と外部キーの両端（`ForeignKeyRelationshipBuilder.Build`＝子の列の外部キーの印も引き当てた列に立てる）。
  - 捨てた列の印・説明・制約は採った列へ混ざらない。捨てた列を含む一意制約・外部キーは作らずに黙る（捨てた列は `ColumnNameCollision` が名指しする）。
- カタログは構成列を表の列の綴りで返す。例外は SQLite の外部キーの親の列（`src/QuickER.Provider.Sqlite/CLAUDE.md`「取込」）。
- `ColumnsByName` は読み取り専用（書き込みは `AddColumn` だけ＝採用した列の綴りの記録を迂回させない）。
- 固定は `{PostgreSql,Oracle}ImportFidelityIntegrationTests.Import_ColumnNamesDifferingOnlyInCase_KeepsOneAndWarns`・`{Sqlite,PostgreSql,Oracle,SqlServer}ImportFidelityIntegrationTests.Import_ColumnNamesDifferingOnlyInCase_DoNotMoveConstraints`（共有の `CollidedColumnImportAssertions`）・対照の `SqliteImportFidelityIntegrationTests.Import_ForeignKeyParentColumnInOtherSpelling_IsImported` / `MySqlImportFidelityIntegrationTests.Import_ConstraintColumnsInOtherCase_AreImported`・`SchemaTableEntryNameTests`・`NameIdentitySqliteImportFuzzTests`。mutation 実証済み。

### ドットを含むテーブル名

- 名前を `SchemaQualifiedName.Split` で分けたときに元へ戻らないテーブルは取り込まない（図は最初の `.` でスキーマと表に分けて読むので、別の表として読まれる）。
- 判定は `SchemaImportTableNames` の 1 つだけ。方言が図に入れる名前を作る関数の結果と DB の（スキーマ, 表）を受けて判定する（方言の名前の規則を写さない＝名前を作る関数と判定が食い違わない）。
- 戻らない表は辞書に入れず `DottedTableNameExcluded` で名指しし、衝突の判定より先に見る。
  - `DefinitionKind` は null（名前の形の問題で、`TableNameCollision` と同じく図で表せない定義の種類に入れない）。
  - Subject は SQL Server だけスキーマ名で、ほかは空（空のスキーマ名を書かない文面へ振り分ける）。
- その表を参照する外部キーは `ForeignKeyToExcludedTable` で名指しする。
- 図で `スキーマ.表` と書いた表は同期の制約名の逆引きへ届くので、逆引きは表の所有者で絞る（「SQL の信頼境界」）。
- 固定は 5 方言の `*ImportFidelityIntegrationTests.Import_DottedTableName_IsExcludedAndReferencingForeignKeysAreReported`（共有の `DottedTableNameImportAssertions`）・`SqlServerImportFidelityIntegrationTests.Import_DottedNamesAcrossSchemas_ExcludeOnlyNamesThatReadAsAnotherTable`・`SqliteImportFidelityIntegrationTests.Import_TableNameContainingDot_DoesNotThrow`・`SchemaImportTableNamesTests`。mutation 実証済み。
- ガード：5 方言の `*ImportFidelityIntegrationTests.Import_DottedTableName_*`。

### 出せない型表記の告知

- 取込は `SqlTypeText.IsSafe` を通らない表記（`"od;d"`・`weird;type`）を持ち帰り得る。取込は成功させたまま `ColumnTypeNotEmittable` で名指しする。
  - 黙って入れると、後で DDL・同期を叩いた瞬間に関係ない全テーブルごと止まる（入口の検証は図単位）。一番早く分かる場所は取込完了時。
- 検知は `SchemaImportWarnings.DetectUnemittableColumnTypes` で、5 方言すべての取込の最後に、取り込んだ DB の方言で掛ける。
  - どれか 1 方言で忘れると、その方言だけ遅れて露見する。SQLite は宣言型が任意のテキストで返る（`weird;type`・`a--b`）ので、PG 限定にすると最も起きやすい方言が漏れる。
  - 名前に空白のある利用者定義の型は、Oracle の取込が引用なしで返し、一覧に無い 2 語以上の型としてここで告げる。
- 固定は `PostgreSqlImportFidelityIntegrationTests.Import_ColumnTypeNotEmittable_IsReported` と `PostgreSqlSchemaImporterTests` の引用型名テスト、方言ごとの判定と取込 5 本の配線の `ExistingUnsupportedBehaviorTests`。mutation 実証済み。

### 取り込んだ表記の再適用

- 取込が持ち帰った型表記は、その方言の DDL として再適用できなければならない（PostgreSQL の生の `numeric(10,2046)` のように再適用できない表記は、その図を DDL にも差分同期にも使えなくする）。
- 5 方言の `*DdlRoundTripIntegrationTests.ImportedSchema_RegeneratedDdl_CanBeReapplied` が「生 DDL を適用 → 取込 → DDL 再生成 → 再適用 → 再取込が 1 回目と一致（不動点）」を固定する（比較は共有の `SchemaReapplyAssertions`）。
  - 各方言の起点 DDL に型の癖（PG の負スケール・ビット長・配列・区間、Oracle の `NUMBER(10,-2)` と `VARCHAR2(50 CHAR)`、MySQL の値リスト型、SQL Server の max 長、SQLite の非数値引数型）を含める。
- 不動点の表明だけでは、取込が情報を落としても 1 回目と 2 回目がそろって落ちて一致してしまう。起点 DDL の宣言と突き合わせる表明（`SchemaReapplyAssertions.ShouldHaveColumnTypes`・主キーの順序の `ShouldHavePrimaryKeyOrder`）を併用する。
- ガード：`SqlServerDdlRoundTripIntegrationTests`。

### コマンドのタイムアウト

- 取込・同期のコマンドは必ず `DbCommands.Create` で作る（5 方言の `*SchemaImporter`／`*SchemaSyncExecutor`）。
  - 生成箇所ごとに `CommandTimeout` を書く運用では、クエリを 1 本足したときに設定が静かに漏れる。
- タイムアウトの正本は `DbConnectionSettings.CommandTimeoutSeconds`（既定 60・`0` は無制限・負値は `ArgumentOutOfRangeException`）。GUI の接続プロファイルと CLI `scaffold --command-timeout` から流れる。
- 素の `connection.CreateCommand()`／`new XxxCommand(...)` が 1 つでも現れたら `SourceRuleTests` の規則 `schema-command-bypasses` が落ちる（10 ファイルが `DbCommands.Create` を使っていることは規則 `schema-command-helper-uses`）。
- ガード：`rule:schema-command-bypasses`・`rule:schema-command-helper-uses`。

### 接続文字列の TLS 要求水準

- `DbSslMode` の「未指定」は接続文字列ビルダーへ代入しないことでしか表せない。
  - `NpgsqlConnectionStringBuilder`・`MySqlConnectionStringBuilder` はドライバ既定と同じ値を代入しても `SSL Mode=` を書き出す（実測）。既定値の代入で実装すると既存の接続文字列が黙って変わる。
  - PG・MySQL のファクトリは `ToXxxSslMode(...) is { } mode`（null＝代入しない）の形を崩さない。
- 未定義の列挙値は既定へ落とさず `ArgumentOutOfRangeException`（黙って null へ倒すと、検証を要求したつもりの設定が無検証へ降格する）。
- プロファイル JSON への永続化は名前（`JsonStringEnumConverter<DbSslMode>`）。整数で保存すると、列挙の途中へメンバーを足した瞬間に保存済みの値が別の水準へ読み替わる。旧整数 JSON は読める。
- 固定は `DbSslModeConnectionStringTests`（`Default_IsUnspecified_AndEmitsNothing`・SQL Server／Oracle／SQLite のバイト不変）と `ProfileStoreTests` の行 `tls-ssl-mode-is-persisted-by-name`（名前保存）・`tls-ssl-mode-integer-spelling-is-readable`（整数互換）。mutation 実証済み。
- ガード：`OsBoundary/ProfileStore`（行 `tls-*`）。
