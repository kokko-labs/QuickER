# QuickER.Provider.Sqlite の詳細：同期

索引は `src/QuickER.Provider.Sqlite/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 再構築の同期スクリプト

- 同期は再構築で行う（合成は `TableRebuildSynthesis`＝`src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」）。再構築は新しい表を作り→データを移し→DROP→RENAME→補助オブジェクト（インデックス・トリガーを `SchemaAuxiliaryObject` の CREATE 文全文で）を作り直す。暗黙の rowid 別名（`INTEGER` 主キー）は保たれる。
- 新しい表は一時の名前 `quicker_sync_rebuild_{表}`（`SyncAuxiliaryNames.RebuildTable`。前置きは `SyncAuxiliaryNames.RebuildTablePrefix`＝双方向同期の補助の物の前置きで始まるので、取込は告知せずに外す）で作り、作る前に `DROP TABLE IF EXISTS` でその 1 つの名前だけを消す。途中で失敗した手動のスクリプトが残した一時の表を、次の同期が消して作り直せる。消すのは作り直す表の一時の名前ちょうど 1 つで、別の表の一時の名前（`quicker_sync_rebuild_{別の表}`）と双方向同期の補助の物には触らない。補助の物の名前はこの前置きで始めない（テンプレートの名前は規則 `sync-auxiliary-names-not-rebuild-prefix` が固定する）。
  - 壊すと：DROP が無いと、一時の名前の表が DB にある表の作り直しが `table … already exists` で同期全体ごと巻き戻る（依存の物の無い表でも）。前置きで始まる表を全部消すと、別の表の一時の名前の表を巻き添えで消す。
  - ガード：期待の行 `realdb-grid-temp-name-collision-*`（一時の名前 2 × 依存の物と削除する列 5・実 SQLite。依存の物の無い表の列の削除が、DROP を外すと巻き戻り、あればコミットする。探針 `leftovers` で別の表の一時の名前の表 `quicker_sync_rebuild_pc_src` が残ることを見る）・`DialectDdlTableTests`（行 `sync-rebuild-*`＝DROP が CREATE の前の 1 行・添付 DB では同じスキーマの名前）・台帳の項目 `g2-rebuild-temp-name`・`SourceRuleTests`（規則 `sync-auxiliary-names-not-rebuild-prefix`）。mutation 実証済み（スクリプトの DROP を外すと一時の名前の行 3 本が、写しの DROP を外すと依存の物のある 2 本が赤）。
- 補助オブジェクトは取込が作られた順（`sqlite_master` の `rowid` の順）で読み、作り直しはその順で作る。SQLite は同じ表・同じ時点のトリガーを後に作ったものから発火させるので、名前の順で読むと作り直しで発火の順が入れ替わる（6 回目の効果測定の 6XSB4）。ガード：`SqliteImportFidelityIntegrationTests.Import_AuxiliaryObjects_AreReadInCreationOrder`（同じ時点のトリガー・索引・表をまたぐ索引とトリガー。どの行も名前の順と作った順が逆）・台帳の項目 `m6-xsb4`。mutation 実証済み（名前の順へ戻すと 3 行が赤）。
- 列・制約の句・テーブルオプションのうち意味モデルに無いもの（`AUTOINCREMENT`・`DEFAULT`・`CHECK`・`COLLATE`・生成列・`ON CONFLICT`・`DEFERRABLE INITIALLY DEFERRED`・`WITHOUT ROWID`・`STRICT`）は再構築で落ち、計画が警告する。固定は実 SQLite の行 `realdb-rebuild-warns-and-drops-column-attributes`／`realdb-rebuild-warns-table-options-and-constraint-clauses`。
- 写す列が無くても行の数を保つ。`SqliteSyncScriptBuilder` は `CopyColumns` が空のとき新しい定義の最初の列へ NULL を入れる `INSERT … SELECT NULL FROM …` を出す（逐次 DDL と同じく新しい列は NULL・NOT NULL の新しい列は行があれば SQLite が断って巻き戻る・新しい INTEGER PRIMARY KEY は採番で埋まる）。出さないと、元の列をすべて消して列を足す同期が警告なしに全行を消す。
  - 固定は実 SQLite の行 `realdb-sqlite-script-rebuild-without-copy-columns-keeps-rows-with-nulls`／`-not-null-first-column-fails`・同期計画の総当たりの行 `sqlite-795-replace-all-columns`。mutation 実証済み。
- 再構築は `PRAGMA legacy_alter_table` を ON にして RENAME のスキーマ再検証を避ける（作り直す表を参照するビューで失敗しないため）。
- スクリプトの順序は独自（新しい表を作る再構築が先・表の削除が最後）。一意制約の名前はスキーマの中の名前を取らないので、表の名前を変える同期でもぶつからない。
- 固定は `SqliteSyncScriptBuilderTests`（legacy の 1 件ほか）。

### rowid の別名へ写す列の NULL

- rowid の別名（宣言の型 `INTEGER` の単一列の主キー）の列は NULL を持てず、NOT NULL を宣言しても、入れた NULL を断らずに採番の値へ置き換える。再構築で別名でなかった列の値をこの列へ写すと、NULL が黙って採番の値に変わってコミットする（主キーの移動・宣言の型の `INTEGER` への変更・複合の主キーの縮小・主キーの付与）。
  - 計画は列の値を見ないので、再構築の合成が `TableRebuildPlan.RowidAliasNullGuardColumn` で「合成後に別名になり、live では別名でなかった写す列」を印す（判定は宣言 `SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull`。live で別名の列は NULL を持てないので印さない＝SQLite から取り込んだ INTEGER の主キーの表のスクリプトは変わらない）。
  - live の別名は、宣言の型に加えて、その列に取込の `PrimaryKeyNullabilityAdjusted` が無いことで決める（`TableRebuildRowidAlias.NullGuardColumn`）。列の制約の `INTEGER PRIMARY KEY DESC` は宣言の型では別名に見えるが NULL を持てるので、取込が告げ（「NULL を許す主キーの補正」）、合成はガードを出す。宣言の型だけで決めると、その表の作り直しで NULL のキーが採番の値に変わってコミットする（ほかの列の型の変更だけでも作り直すので起きる）。ガード：期待の行 `realdb-sqlite-rowid-alias-desc-column-key-with-null-rebuild-fails`・`realdb-sqlite-rowid-alias-desc-column-key-without-null-rebuild-commits`・対照の `realdb-sqlite-rowid-alias-*-key-rebuild-has-no-guard`（ASC・表の制約の DESC・NOT NULL の DESC）。
  - `SqliteSyncScriptBuilder` は移送の直前に、英語の注釈の行と、一時表 `quicker_rowid_null_guard` の NOT NULL の列（名前は `{表}.{列}` の 1 つの識別子）へ NULL の行を 1 件入れて断らせる文を出す（CREATE TEMP TABLE → `INSERT INTO temp.… SELECT … WHERE 列 IS NULL LIMIT 1` → DROP）。エラー文は「NOT NULL constraint failed: quicker_rowid_null_guard.{表}.{列}」。失敗の経路は実行器のトランザクションの巻き戻しが一時表も消す。
  - 新しい表の CHECK や BEFORE INSERT のトリガーでは止められない（別名の列は制約の検査の前に採番の値へ置き換わり、トリガーの `NEW` は -1 で SQLite の文書は未定義とする）。
- 壊すと：NULL が採番の値に変わってコミットし、その列の外部キーが無関係な親を指す（実行器の外部キーの前後の比べ方は、採番の値が既存の親に当たると気づかない）。ほかの方言は NOT NULL で断る。
- ガード：期待の行 `plan-row-dependent-change-pk-onto-null-names-primary-key`（5 方言）・`realdb-sqlite-rowid-alias-type-change-of-key-with-null-fails`・`realdb-sqlite-rowid-alias-composite-key-shrink-onto-null-fails`・`realdb-sqlite-rowid-alias-fk-child-onto-null-fails`・`realdb-sqlite-rowid-alias-key-move-without-null-commits`・`realdb-rebuild-keeps-data-and-auxiliary-objects`（live で別名の表はガードを出さない）・同期計画の総当たりの表明 5b と行の水準 `null-data` の主キーの移動（形 `null-data-key-move`）・`SyncPlanFuzzOracleTests`（行 `sqlite-rowid-alias-guard-*`）・`DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations`・`realdb-sqlite-rowid-alias-*`（宣言の形の `realdb-sqlite-rowid-alias-desc-*` を含む）。

### STRICT の表への列の追加

- STRICT の表は、列の宣言の型が INT・INTEGER・REAL・TEXT・BLOB・ANY（大文字小文字は問わない・引数なし）でない列の `ALTER TABLE … ADD COLUMN` を断る。列の追加は作り直さずに `ADD COLUMN` で流すので、断られる型の列を足すと同期全体が巻き戻る。
- 取込は、取り込んだ表のうち STRICT の表（`PRAGMA table_list` の `strict` の列。原文を読まない）を、足す列の型を限る事実（`SqliteStrictTable`＝`ITableColumnTypeRestriction`）として `SchemaImportResult.ColumnTypeRestrictions` に持ち帰る。取り込まない表（名前の衝突で捨てた双子・ドットを含む表・仮想表・補助の表）は入れない。
- 型を受けるかの判定は `SqliteStrictTypes.Accepts` の 1 か所（図の型の表記を大文字小文字を無視して 6 つの名前と比べる。前後に空白のある表記は DDL・同期の入口が先に断るので、空白を除かない）。
- 計画は除外の周の最後の規則 `ExcludeAddColumnsRefusedByTableTypes`（`src/QuickER.Provider/CLAUDE.md`「除外の周」）で、作り直さない表への断られる型の列の追加を外し、`SyncPlanWarningKind.AddColumnTypeRefusedByTable`（Detail「列名 (表が断る型)」）で名指しする。作り直す表（`TableRebuildSynthesis.RebuiltTables`）の列の追加は、作り直しが STRICT を付けずに表を作る（`TableRebuildDropsColumnAttribute` が告げる）ので外さない。周の後に足す暗黙の外部キーの削除だけで作り直す表は作り直す表に数えないので、その表の列の追加は外して名指しする（保守側（除外））。
- 位置で読み書きするビュー・トリガーのある STRICT の表への列の追加は、規則の表で前の依存の物の規則が先に名指しする（写しは型 ANY の列で試す）。
- 壊すと：断られる型の列を足す同期が、無関係な変更ごと巻き戻る。作り直す表の列の追加まで外すと、作り直しで足せる列を偽の警告で外す。判定を大文字小文字の区別か引数の無視に変えると、`integer` の列を外すか `INT(10)` の列で巻き戻る。
- ガード：期待の行 `realdb-grid-table-option-none-add-*`・`realdb-grid-table-option-strict-add-*`・`realdb-grid-table-option-without-rowid-add-*`（表のオプション 3 × 足す型 9＝受ける TEXT・INT・REAL・BLOB・小文字の integer、断る DATETIME・NVARCHAR(50)・DECIMAL(10,2)・INT(10)）・`realdb-grid-table-option-none-rebuild-with-add-datetime-column-is-not-named`・`realdb-grid-table-option-strict-rebuild-with-add-datetime-column-is-not-named`・`realdb-grid-table-option-without-rowid-rebuild-with-add-datetime-column-is-not-named`（実 SQLite）・`SqliteImportFidelityIntegrationTests.Import_StrictTables_AreReportedAsColumnTypeRestrictions`（小文字の strict・WITHOUT ROWID との併記・捨てた双子・ドットを含む表）。台帳の項目 `m6-xsb6`。mutation 実証済み（規則を外す・大文字小文字を区別する・引数を無視する・作り直す表を除かない・取込が STRICT の表を持ち帰らない・捨てた双子も持ち帰る・`SyncPlanContext.FromImport` が事実を写さない、のどれも該当の行が赤）。

### 同期実行器

- 外部キー違反とビューの破損と発火できないトリガーを同期の前後で比べ、増えたときだけ失敗にする。DB 全体の結果で判定すると、既存の孤児行や壊れたビュー・トリガー（CREATE VIEW も CREATE TRIGGER も参照先を検証しない）で無関係な同期まで失敗する。
  - 比べる単位は、外部キー違反が（子表, 親表）ごとの件数、ビュー・トリガーが名前。外部キーの検査は実行側で行い、`foreign_keys` の PRAGMA はトランザクションの外で流す。
  - 外部キーの検査は子の表ごと（main の普通の表ごとの `PRAGMA foreign_key_check(表)`）に流す。DB 全体の `PRAGMA foreign_key_check;` は、親の列が一意でない・無い外部キー（「foreign key mismatch」）が 1 つでもあると DB 全体で断られる。同期の前に「foreign key mismatch」か「no such collation sequence」（親のキー〔主キー・一意制約・一意の索引〕が DB の外で登録した照合順序を使う外部キー。実行器の接続はその照合順序を持たない＝拡張のエラーコード SQLITE_ERROR_MISSING_COLLSEQ・`SqliteSchemaSyncExecutor.IsUncheckableBeforeSync`）で検査が断られた子の表は比べる対象から外し（同期の後も流さない。ほかの理由〔ロック待ち・取り消し〕の失敗は投げ直して巻き戻す＝外すと、その表に同期が作った新しい違反を見逃してコミットする）、同期の前に検査できた子の表（同期で作った表を含む）の検査が同期の後に断られたら、その例外のまま巻き戻す（同期が親のキーを動かして別の外部キーの親を一意でなくした形）。前から断られる子の表のほかの外部キーの新しい違反は拾わない（docs の割り切り）。
  - 同期スクリプトは外部キーの検査の文を持たない（`SqliteSyncScriptBuilder` は、その位置に表ごとの検査を勧める英語の注釈の行を出す）。実行器はスクリプトを読み切る（下の `SqliteScripts`）ので、DB 全体の検査の文が残ると、一意でない親を持つ外部キーが 1 つある DB でスクリプトの中で断られる。
  - 壊すと：親の列が一意でない・無い外部キーが DB に 1 つあるだけで、無関係な同期まで「foreign key mismatch」で巻き戻る（5 回目の効果測定の 5XSB3）。後の検査でも断られた子の表を飛ばすと、同期が別の外部キーの親を一意でなくしてもコミットする。断られた表の集まりを SQLite の表名の比べ方（`SqliteIdentifier.NameComparer`）で引かないと、大文字小文字（ASCII の外）だけ違う双子の表の新しい違反を拾わずにコミットする。
  - 前に検査できた子の表（同期で作る表を含む）へ DB の外の照合順序の親のキーへの外部キーを足す変更は、後の検査が断られて名指しなしに巻き戻るので、計画の段で外して `ForeignKeyToUncheckableParentKey` で名指しする（規則 `ExcludeForeignKeysToUncheckableParentKeys`・事実は取込の `UncheckableParentKeys`＝`SqliteRebuildBlockers.CollectUncheckableParentKeys`）。子の表を同期で作るなら表の追加ごと外す。
    - 事実は「親の列の組に、検査に使えるキーが 1 つも無い」。使えるキーは、整数の主キー（rowid の別名）か、部分でない一意の索引（主キー・一意制約・明示の索引）で、全部の列の照合順序が列の既定と同じで接続にあるもの。照合順序が外の索引があるだけで数えると、SQLite がもう 1 つのキーで検査できる外部キーまで外す。列の既定と違う照合順序の索引しか無い組は、組み込みの照合順序でも「foreign key mismatch」で断られるので数える。
    - 親の表を同じ同期で作り直すときも外す（保守側（除外）。作らない形の宣言の Pending `sqlite-fk-added-to-external-collation-parent-with-parent-rebuild`）。ガード：期待の行 `realdb-fk-to-external-collation-parent-*`・`plan-uncheckable-parent-key-excluded-table-frees-default-pk-name`・`SqliteImportFidelityIntegrationTests.Import_ParentKeysWithExternalCollation_AreReportedAsUncheckable`。台帳の項目 `g2-fk-uncheckable-parent-key`。
  - ガード：期待の行 `realdb-existing-fk-parent-external-collation-*`（親のキーの種類 3〔主キー・列の UNIQUE の自動索引・明示の一意索引〕× 無関係な列の追加・子の表の作り直し・親の表の作り直し。明示の一意索引は子の表の作り直しを作り直しを止める物が外して名指しし、親の表の作り直しは COLLATE を落とすと告げてコミットする）・`realdb-existing-fk-parent-not-unique-*`（無関係な列の追加・子の表の作り直し・親の表の作り直し・ほかの表の新しい違反・大文字小文字〔ASCII の外〕だけ違う双子の表の新しい違反・同期で作る表が一意でない親の列を参照する・同期が別の外部キーの親を一意でなくする）・`realdb-existing-fk-violations-*`・`SqliteSyncScriptBuilderTests.Script_IsWrappedWithPragmas`。台帳の項目 `m5-xsb3`（軸 `existing-problem`）。mutation 実証済み（前の検査の断りを飛ばさない・後の検査の断りも飛ばす・前から断られる表を後の検査で流す・スクリプトに DB 全体の検査の文を戻す・断られた表の集まりを大文字小文字を区別しない序数で比べる）。
  - トリガーの判定は `SqliteTriggers.CollectBroken`（`src/QuickER.Provider.Sqlite/CLAUDE.dependents.md`「計画の段のビュー・トリガー・索引の判定」と同じ部品）。作り直しはトリガーの本文を検証しないので、比べないと消した列・表を参照するトリガーを残してコミットし、発火したときに初めて断られる。計画の段の写しが見ない形（同じ同期のキーの変更で `ON CONFLICT` の的が消える）は、ここが巻き戻して `Sync_Error_SqliteBrokenTrigger` で名指しする。ガード：期待の行 `realdb-trigger-upsert-target-dropped-by-same-sync-rolls-back`・同期計画の総当たりの汎用の表明 5d（`SyncPlanFuzzOracleTests.NewlyBrokenTriggers_CountsOnlyTriggersBrokenBySync`）。mutation 実証済み（検査を外すと期待の行が赤・表明 5d がトリガーを名指し）。
- 実行器はトランザクションの前に `foreign_keys=OFF` と `legacy_alter_table=ON` を流し、元へ戻さない。接続はプールしない（「ファイルを掴まない接続」）ので、切り替えた PRAGMA は接続を閉じると一緒に消え、後から開いた接続へ残らない。
- 実行器はスクリプトを 1 回のコマンドで流し、結果を最後まで読み切る（`SqliteScripts.RunToEndAsync`＝`ExecuteReaderAsync` の後に `NextResultAsync` を最後まで）。QuickER 自身が SQLite で結果を読まない文（DDL・PRAGMA）を実行するのは `SqliteScripts` だけ（取込などの問い合わせは `ExecuteReader` で読む）。同期版の `RunToEnd` は、計画の段のビュー・トリガー・索引の判定（`src/QuickER.Provider.Sqlite/CLAUDE.dependents.md`「計画の段のビュー・トリガー・索引の判定」）がメモリの DB で使う。
  - Microsoft.Data.Sqlite の `ExecuteNonQuery` は、行の無い表への `ADD COLUMN … NOT NULL`（SQLite は行があれば断る検査の問い合わせを文の中に持つ）の後ろの文が断られると、例外を出さずにその文から後ろを実行しない。実行器はトランザクションの中で、断られた文の前までをコミットし、後ろの文（外部キーの検査を含む）を黙って飛ばしていた。読み切ると、断られた文の例外が届いてスクリプト全体を巻き戻す。
  - スクリプトが複数の文かは静的に見分けられないので、1 文でも部品を通す。
  - ガード：`SourceRuleTests` の規則 `sqlite-script-executions`（QuickER.Provider.Sqlite・Db.UI・Cli・Gui の `ExecuteNonQuery(Async)` の呼び出しを断る。自己検査の行 `sqlite-script-executions-forms`・`sqlite-script-executions-inactive-branch`）・実 SQLite の期待の行 `realdb-sqlite-script-refused-statement-after-not-null-add-rolls-back`・同期計画の総当たりの行の水準（行のある表への NOT NULL の列の追加。本流の生成器が行の無い表へ NOT NULL の列を足す）・`SqliteSchemaSyncIntegrationTests`・`rule:sqlite-file-connection-pooling-off`・`rule:sqlite-script-executions`。mutation 実証済み（読み切りを `ExecuteNonQueryAsync` へ戻すと、期待の行と総当たりの種が赤）。
- 固定は実 SQLite の期待の行（ビューの `realdb-rebuild-with-dependent-view-succeeds`／`realdb-view-reading-dropped-column-excludes-drop-and-applies-type-change`・既存の違反の `realdb-existing-fk-violations-unrelated-add-column-succeeds`・`realdb-existing-fk-violations-child-rebuild-succeeds`・`realdb-existing-fk-violations-new-violation-fails`）。PRAGMA が残らないことは、接続をプールしないことの規則（`SourceRuleTests` の規則 `sqlite-file-connection-creations`・`sqlite-file-connection-pooling-off`）が守る。mutation 実証済み。

### DB の外の照合順序・関数

- アプリが登録した照合順序・関数（`CreateCollation`・`CreateFunction`）は DB のファイルに無く、QuickER の接続（実行器・取込・計画の写し）は持たない。作り直しは索引を原文で作り直し、写すときに列を読み、RENAME でスキーマ全体を読み直すので、次の形で同期全体が巻き戻る（2026-11 の実測で 14 の置き場所 × 4 変更と単発の確かめ）。
  - 照合順序・関数を使う索引の表の作り直し（索引を作れない）。
  - 関数を使う仮想の生成列の表の作り直し（写しの SELECT が準備の段で断られる。行が無くても同じ）。
  - 照合順序を使う索引（索引の文に書いたものも、列の COLLATE を継ぐ普通の索引も）が 1 つでもあると、ほかのどの表の作り直しも RENAME で断られる（`error in index … after rename`・`legacy_alter_table` に依らない）。関数の索引はほかの表を止めない。
  - 主キー・一意制約の列の並びに直に書いた照合順序（`UNIQUE (code COLLATE x)`）も、ほかのどの表の作り直しも RENAME で断らせる。列の COLLATE を継いだだけの制約は断らせない。
  - 主キーの照合順序が使えない `WITHOUT ROWID` の表の作り直し（継いだものも。写しの SELECT が行を主キーで読む）。
  - 巻き戻らない形：列の COLLATE だけ（索引なし。作り直しが COLLATE を落とし、既存の警告が出る）・列の COLLATE を継いだだけの制約の自動の索引・STORED の生成列と関数の CHECK（作り直しが落とし、既存の警告が出る）・ビュー・トリガー・列の追加・表の削除。
- 取込（`SqliteRebuildBlockers`）が作り直しを止める物を `SchemaImportResult.RebuildBlockers`（`TableRebuildBlocker`）で持ち帰る。SQL もエラーの文も解析しない。
  - 大域：sql のある索引のキーの列の照合順序（`pragma_index_xinfo`。列から継いだものも）が、実行器と同じ素の接続の `pragma_collation_list`（組み込みと Microsoft.Data.Sqlite の登録）に無い。その索引の表以外の表を止める（その表自身は古い表を消してから RENAME するので止めない。索引の文に照合順序を書いていれば局所で止まる）。
  - 大域の制約：カタログの自動の索引の照合順序は、直に書いたものと列から継いだものを区別しない。使えない照合順序の制約がある表だけを、原文でメモリの DB に作り（作る間だけ同じ名前の照合順序を登録し、外してから）、関係の無い表の RENAME が断られるかを SQLite に試させる（`SqliteConstraintCollations`）。原文で作れない表は断らせるとみなす（外しすぎる側）。
  - 局所の主キー：`WITHOUT ROWID` の表を読む文を準備できないもの。
  - 局所の索引：表と索引の原文を素のメモリの DB に写し、表を置けたのに作れない索引（索引は自分の表しか読まないので、原因は照合順序か関数。照合順序が使えるなら関数）。原文で置けない表（列の COLLATE・CHECK・STORED の生成列が DB の外の照合順序・関数を使う）は名前だけの表で置く（`SqliteReplay`）。置けなかった表の索引を判定から落としていたため、そうした表の照合順序・関数・関数の部分索引の作り直しが名指しなしに巻き戻っていた（XS1）。
  - 局所の生成列：`pragma_table_xinfo` の hidden 2 の列で、`SELECT 列 … LIMIT 0` を準備できないもの。その表の作り直しを全部外す（写しがその列を読むかを確かめないので、その列を消す変更まで外れる。ユーザーが受け入れた保守的な割り切り・docs に明記）。
- 止める物は取り込んだ表（DB の綴りのまま）と綴りで突き合わせる。取り込まなかった表（ASCII の外の大文字小文字だけ違う双子の捨てた方・仮想表・ドットを含む表・補助の表）の局所の物は返さず（作り直されない）、大域の物は取り込んだ表ごとの局所の物へ広げる（大域の物のまま渡すと、計画は SchemaNames の規則でその表と同じ名前とみなす取り込んだ双子を止めない。局所の物を渡すと止めなくてよい双子を止める＝4 回目の効果測定の 4XS4）。ガード：期待の行 `realdb-external-function-index-on-discarded-case-twin-does-not-block-imported-twin`・`realdb-external-collation-index-on-discarded-case-twin-blocks-imported-twin`。
- 計画は取込が捨てた物の除外と同じ関数（`SelectionRules.ExcludeRebuildsOfProtectedTables`）で作り直しの項目を外し、`SyncPlanWarningKind.TableRebuildBlockedByExternalDefinition` で表ごとに名指しする（`PlanSelection.CollectRebuildBlockedTables`。Detail は `INDEX 名前 COLLATE 照合順序`・`INDEX 名前 ON 表 COLLATE 照合順序`〔大域〕・`INDEX 名前 FUNCTION`・`GENERATED 列 FUNCTION`）。列の追加・表の削除・新しい表は流す。同じ同期で大域の索引の表を消しても外す（同期スクリプトは表の削除を作り直しより後に置く）。
- 実行器は変えない（作り直しの失敗は同期を巻き戻すだけで、黙って壊れない）。
- 壊すと：照合順序の索引が 1 つある DB で、どの表の作り直しを選んだ同期も無関係な変更ごと巻き戻る。判定を索引の文に書いた照合順序に限ると列の COLLATE を継ぐ索引を見落とし、制約の自動の索引を全部数えると止まらない作り直しを外し、全部数えないと直に書いた制約で巻き戻り、使える照合順序に組み込みを数えないと NOCASE の索引で偽の名指しを出す。
- ガード：期待の行 `realdb-external-*`（実 SQLite。`realdb-external-collation-in-*`＝制約の種類 × 直に書いた・継いだ・両方 × ほかの表と自分の表の作り直し。台帳の項目 `m7-tb1-constraint-collation`）・`realdb-index-with-collation-registered-outside-is-named-as-external`・軸の積の期待の行 `realdb-grid-uncopyable-*`（写せない原因 3 × 同じ表の索引 4 の作り直し）・`SchemaSyncWarningTextTests`。照合順序 `SqliteSyncPlanFuzzDialect.TestCollation` と関数 `SqliteSyncPlanFuzzDialect.TestFunction` を登録するのはテストの側の接続（生の準備と読み取り）だけ。mutation 実証済み（大域を外す・大域を索引の文に書いた照合順序に限る・自動の索引を数える・局所の索引を外す・生成列を外す・大域で索引の表自身も止める・使える照合順序を空にする。どれも該当の行が赤）。

## スキーマをまたぐ外部キー

- SQLite の外部キーの句（`REFERENCES`）は表名にスキーマを書けず、親は子と同じ DB の中で解決する。DDL 生成・同期の表の追加・再構築の外部キーの制約行は `SqliteDdlGenerator.BuildForeignKeyConstraintLine` の 1 か所で組み、親の表名は `SqliteIdentifier.QuoteReferencedTable` が決める。
  - 子と親の DB 名は `SchemaQualifiedName.Split` で取り、スキーマの無い名前は `main`（スキーマを付けない `CREATE TABLE` は main に作られる）とみなし、SQLite の照合（`SqliteIdentifier.NameEquals`＝ASCII だけ大文字小文字を無視。取込と共有）で比べる。
  - 同じ DB なら親の表の部分だけを書く（`REFERENCES "regions"`）。違う DB なら制約行を出さない。
- 違う DB の外部キーは作らず、その表の `CREATE TABLE` の前に `CrossSchemaForeignKeyNote` が注記する（図で表せない定義の種類 `CrossSchemaForeignKey`＝E7。扱いの表の SQLite の DDL・同期のマスが `OmitWithAnnotation` かで決め、方言名で分岐しない）。
  - 同期の計画は、外部キーの両端のドットの表を `SyncPlanWarningKind.SchemaQualifiedTableName` で表ごとに名指しする（専用の警告の種類は持たない）。
  - 差分は畳まない：SQLite の取込はドットを含む表を持ち帰らない（docs/database.md）ので、DB の側にドットの表が現れず、差分は表の追加として出続ける（下の「既知の割り切り」）。
- 壊すと：`REFERENCES "sales"."regions"` は DB を添付しても構文エラーになり、ドットの表を親に持つ図の DDL・同期が流せない。違う DB の外部キーを書いても同じ。
- ガード：`DialectDdlTableTests`（行 `ddl-fk-to-schema-qualified-parent-in-same-schema-references-table-part`・`ddl-fk-to-main-qualified-parent-from-unqualified-child-references-table-part`・`ddl-fk-across-schemas-omitted-with-note-sqlite`・`sync-add-table-fk-to-schema-qualified-parent-in-same-schema-references-table-part`・`sync-add-table-fk-across-schemas-omitted-with-note-sqlite`・`sync-rebuild-fk-across-schemas-omitted-with-note-sqlite`）・期待の行 `plan-cross-schema-fk-names-both-dotted-ends-only-where-declared`・実装先どうしの一致のシナリオ `key-shape-dotted`（`main.region_notes` の外部キーが実 SQLite で親の無い子を断る）・`UnsupportedCoverageTests`・`DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations`。mutation 実証済み。

## 既知の割り切り

- 各方言の Identifier はドット付きテーブル名を 5 方言対称に `"a"."b"` へ分割クォートする（`DialectIdentifierTableTests` の行 `quote-dot-*` が固定）。SQLite では `"a"."b"` が「アタッチ済み DB a のテーブル b」を意味するので、dbo 以外のスキーマを含む図を sqlite へ切り替えて DDL・同期を実行すると `unknown database` エラーになり得る。対称性を優先して直さない。
- その代わり `SyncDialectCapabilities.SupportsSchemaQualifiedTableNames` が false で、計画は `SyncPlanWarningKind.SchemaQualifiedTableName`（選んだ項目が触れる表・外部キーの親を表ごとに 1 件）を出し、DDL は `SchemaQualifiedTableNameNote` が注記する（扱いの表のマスで判定）。
  - 固定は `DialectDdlTableTests` の行 `ddl-schema-qualified-dotted-table-name-note`（5 方言の DDL）・期待の行 `plan-dotted-table-name-warns-only-where-declared`（5 方言の計画）・実 SQLite の行 `realdb-dotted-table-name-warns-and-fails`。mutation 実証済み。
- 再構築もほかの文と同じ規則で `a.b` を添付 DB `a` の表 `b` として扱う。一時表は同じスキーマに作り（`"a"."quicker_sync_rebuild_b"`。前の `DROP TABLE IF EXISTS` も同じ名前）、移送・DROP も `"a"."b"` を指し、`RENAME TO` は表の部分だけ（`"b"`。SQLite の `RENAME TO` はスキーマを書けず、同じ DB の中で名前を変える）を書く。分け方は `SchemaQualifiedName.Split`。
  - 一時表を main の 1 つの識別子にすると、CREATE と RENAME が main を、移送と DROP が添付 DB を指し、添付した DB へ手で流すと添付 DB の表を消して main へ移す。製品の経路では、取込がドット付きの表を持ち帰らず実行器は ATTACH しないので、既存の表の再構築にドット付きの名前は届かない（届いても実行器が最初の文の `unknown database` で巻き戻す）。
  - 固定は `DialectDdlTableTests` の行 `sync-rebuild-schema-qualified-table-stays-in-its-schema`。実ファイルの段の行は持たない（live を製品の取込で作るので、ドット付きの既存の表を置けない）。mutation 実証済み。
- 主キーと同じ列集合の一意制約は取込に現れず差分が永久に消えないので作らない（`SupportsUniqueConstraintOnPrimaryKey` が偽＝`src/QuickER.Provider/CLAUDE.md`「計算列と主キーと同じ列集合の一意制約」）。
