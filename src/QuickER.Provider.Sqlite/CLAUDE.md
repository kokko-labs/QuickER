# QuickER.Provider.Sqlite

このファイルの範囲は、SQLite 方言だけの規則（取込の PRAGMA の読み方・型の扱い・再構築の同期スクリプトと実行器・ファイルを開く接続）。
方言横断の規則は `src/QuickER.Provider/CLAUDE.md` を読む（再構築の合成の規則は同じファイルの「テーブル再構築の合成」）。

## 取込

### 表の判別と PRAGMA

- FTS5／R*Tree の仮想テーブル本体と付属表（シャドウテーブル）は `sqlite_master` では通常テーブルと同じ `type='table'` で現れる。`PRAGMA table_list`（SQLite 3.37+）の種別で判別し、`virtual` は `VirtualTableExcluded` 警告つきで、`shadow` は無言で除外する（付属表の警告は本体 1 件に代表させる）。付属表の判定を名前の推測でやらない。
- PRAGMA の括弧内は `SqliteIdentifier.QuoteSimple`（単一名のクォート）を使う。`Quote` はドットをスキーマ修飾として分割するので、ドットを含む表名で PRAGMA が構文エラーになり取込全体が失敗する。
  - ドットを含む表は PRAGMA を読む前に外す（外した表の一覧へ入れて `ForeignKeyToExcludedTable` の経路に乗る）ので、`QuoteSimple` は二重の守り。DDL・同期スクリプト側の `Quote` は分割が正しいので据え置く。
- 生成列は `PRAGMA table_xinfo` の hidden 2・3 で計算列とする（`table_info` は生成列を 1 行も返さない）。式は取れないので Detail は空。
- 主キーが rowid の別名かは、`table_xinfo` が `DESC` を返さないので、`PRAGMA index_list` の `origin='pk'` の索引の有無を併せて見る（「NULL を許す主キーの補正」）。
- 再構築で失う属性を告げるため、`sqlite_master` の `type='table'` の `sql` を `SchemaImportResult.TableCreateSql` として持ち帰る（1 つの `CREATE` 文の原文だけ＝「DB の定義の原文を流す前の判定」。使い方は `src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」）。
- 名前が `quicker_sync_` で始まる**表**（生成コードの双方向同期が端末の DB に作る補助の表。判定は `SyncAuxiliaryNames.IsAuxiliary`＝ASCII の大文字小文字を無視する前方一致・`src/QuickER.Dialects/CLAUDE.md`「双方向同期の補助の物の名前（SyncAuxiliaryNames）」）は、告知せずに外す（図で表せない定義の種類 C7c `SystemTable`＝システム表・ツールの表と同じ位置づけ）。
  - 外した表の CREATE 文は計画の段の判定の写し（`replayTableSql`）に入れる（補助の表へ書くトリガーが、写しの DB で表を引けるように）。名前は外した表の一覧（`excludedNames`）に入れる（その表を参照する外部キーを `ForeignKeyToExcludedTable` で告げる）。
  - 利用者の表に張ったトリガーは、名前が `quicker_sync_` で始まっても外さない（補助オブジェクトとして取り込み、再構築で作り直し、計画の段と実行器のトリガーの判定に入れる）。外すと、表を作り直したときにそのトリガーが作り直されずに消え、トリガーの判定からも黙って外れる。
  - 対象は SQLite の取込だけ（ほかの 4 方言の取込・差分・計画・実行器は前置きを読まない）。
  - 壊すと：端末の SQLite の DB をスキーマ取込・差分同期で開くと、補助の表が図に無い表の削除として差分に出て、全部を選んだ同期が補助の表を消し、未送信の変更の記録が黙って無くなる。
  - ガード：期待の行 `realdb-sync-aux-tables-are-not-diffed`・`realdb-sync-aux-tables-survive-select-all`・`realdb-sync-aux-trigger-kept-by-rebuild`・`realdb-sync-aux-trigger-excludes-key-column-drop`（実 SQLite）・`SqliteImportFidelityIntegrationTests.Import_InternalSqliteTables_AreExcludedSilently`（大文字の混ざった名前・トリガーは補助オブジェクト）・`SqliteImportFidelityIntegrationTests.Import_ForeignKeyToExcludedVirtualTable_IsReported`（外した補助の表を参照する外部キーの告知）・`SourceRuleTests`（規則 `sync-auxiliary-names-in-template`・`sync-auxiliary-trigger-names-in-template`・`sync-auxiliary-name-prefix-copies`）・`rule:sync-auxiliary-names-in-template`・`rule:sync-auxiliary-trigger-names-in-template`・`rule:sync-auxiliary-name-prefix-copies`。mutation 実証済み（取込の除外を外す・写しに入れない・外した表の一覧に入れない・大文字小文字を区別する、のどれも該当の行かテストが赤）。

### 外部キーと名前の照合

- 参照先が無い外部キーは `ForeignKeyOutsideScope` で告げる（複合 FK は `id` 単位で 1 件）。親が DB にあるか（外した表の一覧 `excludedNames` に当たるか）は SQLite と同じ照合（ASCII だけ畳み、前後の空白を除かない）で引き、取り込んだ表と ASCII の外の大文字小文字・前後の空白だけ違う DB に無い親も範囲の外。名前の衝突で捨てた双子は外した表の一覧に入れる。図の名前の規則（`SchemaNames`）の辞書で引くと、DB に無い親を外した表への参照と告げる（6 回目の効果測定の 6XSB7）。ガード：`SqliteImportFidelityIntegrationTests.Import_ForeignKeyToParentNotImported_IsClassifiedBySqliteNameRules`（親の形 6＝無い・取り込んだ表の ASCII の外の大文字小文字違い・前後の空白違い・捨てた双子・捨てた双子の ASCII の大文字小文字違い・捨てた前後の空白の双子）・台帳の項目 `m6-xsb7`。mutation 実証済み（辞書の照合を戻す・捨てた双子を一覧に入れない・大文字小文字を区別する、のどれも該当の行が赤）。
- 取込が捨てた物を参照する外部キーは、子の表に `ForeignKeyToExcludedTable` を積む（`id` 単位で 1 件）。捨てた物は、取込が外した表（仮想表・ビュー・ドットを含む表・大文字小文字の衝突で捨てた双子の表）と、親の列を解決できない参照（衝突で捨てた双子の列・無い列・暗黙の参照で主キーの列数と食い違う）。Detail は参照先の表、列を解決できないときは `表.列`（暗黙の参照は表）。
  - この警告は `RebuildLosesTableContent` が真なので、計画は子の表の作り直しを止めて `TableRebuildLosesImportDiscardedContent` で名指しする（`src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」）。
  - 外部キー 1 つ（`id`）の構成列は全部を読んでから決め、1 列でも親の列を解けなければ、解けた構成列もリレーションにしない（`SqliteSchemaImporter.TryResolveParentColumns`）。
  - 壊すと：黙って飛ばすと、計画が子の表の作り直しを止めず、作り直しは図に無い外部キーを作り直さないので、DB の外部キーが黙って消える。解けた構成列だけをリレーションにすると、図が DB に無い一部の列の外部キーを持ち、DDL・差分がそれを正として扱う。
  - ガード：期待の行 `realdb-rebuild-skipped-when-import-discarded-*`（捨てる物の水準 `fk-to-missing-column`・`fk-to-case-twin-table`・`fk-to-case-twin-column`・`fk-to-case-twin-column-composite` × 作り直す項目 3。取り込んだ図に子の表の外部キーが無いことも表明する。無い列の水準の表は、外部キーの検査が断られて実行器の準備が通らないので生の準備で置く）・`SqliteImportFidelityIntegrationTests.Import_TableNamesDifferingOnlyInCase_KeepsOneAndWarns`・`SqliteImportFidelityIntegrationTests.Import_ForeignKeyWithUnresolvableParentColumn_ImportsNoPartOfIt`（解けない列の位置と原因＝複合の 1・2 列目の双子・無い列・暗黙の参照の列の数の食い違いの両向き）。
- 計画の段の判定と作り直しを止める物の判定が名前で引く集合・辞書（表ごとのトリガーの基準・同期の前に作れた索引の名前・壊れる索引の名前の重なりの除き・使える照合順序の名前）は、SQLite の照合の比較器 `SqliteIdentifier.NameComparer`（`NameEquals` と同じ規則）を渡す。`StringComparer.OrdinalIgnoreCase` は ASCII の外の大文字小文字も畳む（`Ä` と `ä`）ので、壊れる 2 つの索引 `ix_Ä`・`ix_ä` を 1 つにまとめる（4 回目の効果測定の 4XS3）。ほかの 3 つは製品の流れでは答えが変わらない（トリガーの基準は同期の前後で同じに共有され、作れなかった索引の表は作り直しを止める物の除外が先に外し、使える照合順序の名前はどれも ASCII）が、同じ規則にそろえる。ガード：期待の行 `realdb-index-names-differing-only-in-non-ascii-case-are-both-named`。
- SQLite は ASCII の英字しか畳まないので `Äpfel` と `äpfel` が共存する。表の列挙は `ORDER BY name`（BINARY）。
- `foreign_key_list` の参照先は `REFERENCES` に書いた綴りのまま返る（`REFERENCES ORDERS` は表 `orders`）。外部キーの親と索引の表は、序数一致でなく SQLite と同じ照合（ASCII だけ畳む）で引く（`SqliteSchemaImporter.TryGetTable`）。
  - 序数一致にすると正当な外部キーを落とし、辞書の照合のままだと捨てた表への参照が残った表へ結ばれる。
- 構成列はカタログが実名で返す（`index_info.name`・`foreign_key_list.from`）。外部キーの親の列（`foreign_key_list.to`）だけは REFERENCES の綴りで返るので、`SqliteSchemaImporter.ResolveReferencedColumnName` が同じ照合で採用した列のカタログ上の名前へ直してから渡す（`SchemaTableEntry.TryFindColumnName`）。暗黙の主キー参照（`REFERENCES t`）も `Column.Name` でなくカタログ上の名前を渡す。
- 固定は `SqliteImportFidelityIntegrationTests`（`Import_TableNamesDifferingOnlyInCase_KeepsOneAndWarns`・`Import_ForeignKeyParentColumnInOtherSpelling_IsImported`・`Import_TableNameContainingDot_DoesNotThrow`）。mutation 実証済み。

### 型を宣言していない列

- 型を宣言していない列（生成列を含む）は `BLOB` として取り込み、`UndeclaredColumnType`（Subject＝列・Detail＝`BLOB`）で列ごとに名指しする。SQLite は型なしの列にどの型の値も入れるが、生成コードは `byte[]` で読むので BLOB 以外の値の行は読めない。
- 図で表せない定義の種類 `UndeclaredColumnType` は SQLite だけ `Detected`（ほかは `Impossible`）、扱いの表は取込の SQLite だけ `Notice`。
- 固定は `SqliteImportFidelityIntegrationTests.Import_UndeclaredColumnType_IsImportedAsBlobAndReported` と網羅の表のテスト。mutation 実証済み。

### NULL を許す主キーの補正

- rowid 表は INTEGER でない主キー列に NULL を許す。取込は NOT NULL へ補正したうえで `PrimaryKeyNullabilityAdjusted` で列ごとに告げる（補正を外すとモデル・GUI が表せない図になる。既存行に NULL の主キーがあると、再構築のデータ移送は NOT NULL か、rowid の別名になる列の NULL のガード〔「rowid の別名へ写す列の NULL」〕で断られて巻き戻る）。
- rowid の別名かの宣言の型の規則（単一列・宣言の型が大文字小文字を問わずちょうど `INTEGER`）は `SqliteRowidAlias.IsAliasType` の 1 か所で、同期の宣言 `SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull` と共有する。
- 告げない条件は 3 つ。
  - `WITHOUT ROWID` 表（判定は `PRAGMA table_list` の `wr` 列。`CREATE TABLE` の文字列走査を新設しない）。
  - rowid 別名の主キー：宣言の型の規則に当たり（完全一致で、`INT`／`BIGINT`／`INTEGER(10)` は別名にならないので告げる側）、`PRAGMA index_list` に `origin='pk'` の索引が無い（`SqliteSchemaImporter.IsIntegerRowidAliasAsync`）。列の制約の `INTEGER PRIMARY KEY DESC` は別名にならず NULL を持て、主キーの索引を作るので告げる側。表の制約の `PRIMARY KEY (k DESC)` は別名で索引を作らない（`PRAGMA table_xinfo` は `DESC` を返さないので、宣言の型だけでは見分けられない）。再構築の合成はこの告知で live の別名を見分ける（「rowid の別名へ写す列の NULL」）。
  - その列が元々 `NOT NULL` と宣言されていた（`table_xinfo` の `notnull` を主キー列ごとに持ち回る。補正後の `Column.IsNullable` からは元の宣言を復元できない）。形だけで判定すると、他の DB から移した `PRIMARY KEY (a, b)`＋各列 `NOT NULL` のごく普通の表で毎回鳴って警告の意味が失われる。
- 固定は `SqliteImportFidelityIntegrationTests`（宣言の形ごとの `SqliteImportFidelityIntegrationTests.Import_IntegerPrimaryKeyDeclarationForms_WarnOnlyWhenNotRowidAlias`＝列の制約の DESC・ASC・表の制約の DESC・NOT NULL の DESC）。mutation 実証済み。

## 型表記

- 宣言の型をそのまま返すので、型表記の正規化は恒等。
- REAL アフィニティ（`REAL`・`FLOAT`・`DOUBLE` 等）は Float64／`double`（REAL は 8 バイトの倍精度で、`float` で受けると読み書きのたびに下位の桁が落ちる）。
  - 判定は `SqliteTypeAffinity.IsReal`（SQLite の判定順 INT → CHAR/CLOB/TEXT → BLOB → REAL/FLOA/DOUB）を型カタログと型マッパーが共有する（写しを作らない）。
  - `TryFormat` は Float32→`REAL`・Float64→`FLOAT` のまま据え置くので、`REAL` の列は型トークンで `FLOAT` へ畳まれ、verbatim 併記（`NativeType = "REAL"`）と生成時 Info の対象になる。
- SQL Server の型の名前 `smalldatetime`・`smallmoney`・`image` は、別名表 `SqliteTypeAlias`（型カタログと型マッパーが共有する 1 か所）で `datetime`・`money`・`blob` と同じに扱う（マッパーは DateTime・decimal・無制限バイナリの byte[]、カタログは精度なしの DateTime・Money・Binary(-1)）。
  - SQLite で同じ振る舞いになることは実ファイルの DB で確かめた：smalldatetime は datetime と同じ NUMERIC アフィニティの文字列で、分へ丸めずに tick まで読み書きする。smallmoney は money と同じ数（上限付近の丸めは「SQLite の decimal の列」の割り切りと同じ）。image は NUMERIC アフィニティだが byte[] で書いた値は blob のまま保存される（QuickER は byte[] でしか書かない）。
  - 別名は型の正規化（恒等）へ漏らさない。宣言の綴りが違えば SQLite は別の宣言として保存するので、`SMALLDATETIME` の列を図の `datetime` へ同期すると作り直しの差分が出る（正しい差分）。
  - 写さないと、SQL Server の図のマルチターゲットの生成が型の食い違いで断られ（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「マルチターゲットの 2 方言の型の一致」）、SQLite だけの図でもその列が代替の string になる。
  - ガード：`Dialect/Types`（行 `parse-sqlite-alias-smalldatetime`・`parse-sqlite-alias-smallmoney`・`parse-sqlite-alias-image`・`map-sqlite-smalldatetime-datetime`・`map-sqlite-smallmoney-decimal`・`map-sqlite-image-unbounded-byte-array` と小文字の綴りの行・`convert-sqlite-from-sqlserver-smalldatetime`・`convert-sqlite-to-sqlserver-smalldatetime` ほか・`same-type-sqlite-smalldatetime-vs-datetime-differs`・`same-type-sqlite-smallmoney-vs-money-differs`・`same-type-sqlite-image-vs-blob-differs`）・`Dialect/TypesRealDb`（SQLite の EF Core の手順の 3 行）・`DialectTypeTableTests.MultiTargetDialects_MapEveryTypeNameToSameCSharpType`。mutation 実証済み（別名を 1 つずつ外すと型の表の 4 行と守りが赤・別名を型の正規化へ漏らすと同じ型の判定の行が赤）。
- `DECIMAL` は NUMERIC アフィニティの宣言でしかなく丸めの単位を持たないので、負のスケールは書き出さない。精度なしの Decimal は `DECIMAL` のまま。
- `DECIMAL(p,s)` の列の値は、QuickER 版 Repository（`AddWithValue`）も EF Core も文字列で送り、SQLite が NUMERIC アフィニティで整数か倍精度へ変えて持つ。だから有効桁がおよそ 15 桁を超える値は宣言の範囲の中でも丸めて保存され、宣言のスケール・精度は当ても検査もされず、decimal の上限付近の値は保存できて読むと `OverflowException` になる（docs の割り切り：database「SQLite の decimal の列」。製品は変えない＝区切り DW の決定）。DDL の宣言をアフィニティの違う型へ変えると答えが変わる。
  - 固定は `Dialect/TypesRealDb`（行 `matrix-map-sqlite-decimal-12-3-upper`・`map-sqlite-decimal-28-10` の書き込みの範囲と QuickER 版の束縛の手順。期待は DB が変えて保存する値と読めない値で、根拠に docs の見出しを名指す）・`DialectTypeRealDbTableTests.WriteBases_PointAtExistingDocsHeadings`（根拠の見出しが英日の docs にある）。
- 固定は `CodegenCaseTests` の行 `code-sqlite-real-double-with-verbatim-spelling`・`CodegenCaseTests` の行 `code-sqlite-float-double-without-verbatim`・`SqliteDialectTypeRealDbTests`・`DialectTypeTableTests` の REAL アフィニティの行（`map-sqlite-real-affinity-*`・`roundtrip-sqlite-real-affinity-*`）。mutation 実証済み。

## 同期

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
  - 前に検査できた子の表（同期で作る表を含む）へ DB の外の照合順序の親のキーへの外部キーを足す変更は、後の検査が断られて名指しなしに巻き戻るので、計画の段で外して `ForeignKeyToUncheckableParentKey` で名指しする（規則 `ExcludeForeignKeysToUncheckableParentKeys`・事実は取込の `UncheckableParentKeys`＝`SqliteRebuildBlockers.CollectUncheckableParentKeys`）。子の表を同期で作るなら表の追加ごと外す。親の表を同じ同期で作り直すときも外す（保守側（除外）。作らない形の宣言の Pending `sqlite-fk-added-to-external-collation-parent-with-parent-rebuild`）。ガード：期待の行 `realdb-fk-to-external-collation-parent-*`・`plan-uncheckable-parent-key-excluded-table-frees-default-pk-name`・`SqliteImportFidelityIntegrationTests.Import_ParentKeysWithExternalCollation_AreReportedAsUncheckable`。台帳の項目 `g2-fk-uncheckable-parent-key`。
  - ガード：期待の行 `realdb-existing-fk-parent-external-collation-*`（親のキーの種類 3〔主キー・列の UNIQUE の自動索引・明示の一意索引〕× 無関係な列の追加・子の表の作り直し・親の表の作り直し。明示の一意索引は子の表の作り直しを作り直しを止める物が外して名指しし、親の表の作り直しは COLLATE を落とすと告げてコミットする）・`realdb-existing-fk-parent-not-unique-*`（無関係な列の追加・子の表の作り直し・親の表の作り直し・ほかの表の新しい違反・大文字小文字〔ASCII の外〕だけ違う双子の表の新しい違反・同期で作る表が一意でない親の列を参照する・同期が別の外部キーの親を一意でなくする）・`realdb-existing-fk-violations-*`・`SqliteSyncScriptBuilderTests.Script_IsWrappedWithPragmas`。台帳の項目 `m5-xsb3`（軸 `existing-problem`）。mutation 実証済み（前の検査の断りを飛ばさない・後の検査の断りも飛ばす・前から断られる表を後の検査で流す・スクリプトに DB 全体の検査の文を戻す・断られた表の集まりを大文字小文字を区別しない序数で比べる）。
  - トリガーの判定は `SqliteTriggers.CollectBroken`（下の「計画の段のビュー・トリガー・索引の判定」と同じ部品）。作り直しはトリガーの本文を検証しないので、比べないと消した列・表を参照するトリガーを残してコミットし、発火したときに初めて断られる。計画の段の写しが見ない形（同じ同期のキーの変更で `ON CONFLICT` の的が消える）は、ここが巻き戻して `Sync_Error_SqliteBrokenTrigger` で名指しする。ガード：期待の行 `realdb-trigger-upsert-target-dropped-by-same-sync-rolls-back`・同期計画の総当たりの汎用の表明 5d（`SyncPlanFuzzOracleTests.NewlyBrokenTriggers_CountsOnlyTriggersBrokenBySync`）。mutation 実証済み（検査を外すと期待の行が赤・表明 5d がトリガーを名指し）。
- 実行器はトランザクションの前に `foreign_keys=OFF` と `legacy_alter_table=ON` を流し、元へ戻さない。接続はプールしない（「ファイルを掴まない接続」）ので、切り替えた PRAGMA は接続を閉じると一緒に消え、後から開いた接続へ残らない。
- 実行器はスクリプトを 1 回のコマンドで流し、結果を最後まで読み切る（`SqliteScripts.RunToEndAsync`＝`ExecuteReaderAsync` の後に `NextResultAsync` を最後まで）。QuickER 自身が SQLite で結果を読まない文（DDL・PRAGMA）を実行するのは `SqliteScripts` だけ（取込などの問い合わせは `ExecuteReader` で読む）。同期版の `RunToEnd` は、計画の段のビュー・トリガー・索引の判定（下の「計画の段のビュー・トリガー・索引の判定」）がメモリの DB で使う。
  - Microsoft.Data.Sqlite の `ExecuteNonQuery` は、行の無い表への `ADD COLUMN … NOT NULL`（SQLite は行があれば断る検査の問い合わせを文の中に持つ）の後ろの文が断られると、例外を出さずにその文から後ろを実行しない。実行器はトランザクションの中で、断られた文の前までをコミットし、後ろの文（外部キーの検査を含む）を黙って飛ばしていた。読み切ると、断られた文の例外が届いてスクリプト全体を巻き戻す。
  - スクリプトが複数の文かは静的に見分けられないので、1 文でも部品を通す。
  - ガード：`SourceRuleTests` の規則 `sqlite-script-executions`（QuickER.Provider.Sqlite・Db.UI・Cli・Gui の `ExecuteNonQuery(Async)` の呼び出しを断る。自己検査の行 `sqlite-script-executions-forms`・`sqlite-script-executions-inactive-branch`）・実 SQLite の期待の行 `realdb-sqlite-script-refused-statement-after-not-null-add-rolls-back`・同期計画の総当たりの行の水準（行のある表への NOT NULL の列の追加。本流の生成器が行の無い表へ NOT NULL の列を足す）・`SqliteSchemaSyncIntegrationTests`・`rule:sqlite-file-connection-pooling-off`・`rule:sqlite-script-executions`。mutation 実証済み（読み切りを `ExecuteNonQueryAsync` へ戻すと、期待の行と総当たりの種が赤）。
- 固定は実 SQLite の期待の行（ビューの `realdb-rebuild-with-dependent-view-succeeds`／`realdb-view-reading-dropped-column-excludes-drop-and-applies-type-change`・既存の違反の `realdb-existing-fk-violations-unrelated-add-column-succeeds`・`realdb-existing-fk-violations-child-rebuild-succeeds`・`realdb-existing-fk-violations-new-violation-fails`）。PRAGMA が残らないことは、接続をプールしないことの規則（`SourceRuleTests` の規則 `sqlite-file-connection-creations`・`sqlite-file-connection-pooling-off`）が守る。mutation 実証済み。

### 計画の段のビュー・トリガー・索引の判定

- ビューもトリガーも図に無く、同期は直さない。ビューが読む列・表を同期が消すと（列の並びを書いた `SELECT *` のビューは列を足しても）ビューが読めなくなる。トリガーが使う列・表を消すと（列の並びを書かずに挿入するトリガーは、その表へ列を足しても）、トリガーは発火したときに断られる。作り直しはトリガーの本文を検証せず、作り直す表自身のトリガーも原文で作り直せてしまうので、同期はそのままコミットする（2026-11 の実測で 19 形 × 8 変更。`PRAGMA integrity_check` も DB の開き直しも検出しない）。計画はどちらの変更も前もって外して名指しする（`SelectionRules.ExcludeChangesBreakingLiveDependents`・`SyncPlanWarningKind.TableChangeBreaksDependentView`・`TableChangeBreaksDependentTrigger`・方言をまたぐ規則は `src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」）。
- 判定は SQLite 自身に試させる（SQL を解析しない）。`SqliteLiveDependentCheck`（`ILiveDependentCheck` の実装）が、試すたびにメモリの DB へスキーマだけ（表・仮想表・索引・ビューの原文。行は写さない）を写し、変わる表を同期後の列名の表に置き換え（新しい表 → DROP → RENAME・`legacy_alter_table`=ON＝実行器と同じ）、前後で比べて新しく読めなくなったビューと発火できなくなったトリガーを返す。
  - 読めるかの文（`SELECT * … LIMIT 0`）とビューの列挙は `SqliteViews` の 1 か所で、実行器と共有する（判定の文を写さない＝計画が外すビューと実行器が巻き戻すビューが割れない）。
  - 発火できるかの判定は `SqliteTriggers` の 1 か所で、実行器と同期計画の総当たりの汎用の表明 5d と共有する。トリガーを全部外し、1 つずつ作って、その表（INSTEAD OF はビュー）への `INSERT`・`UPDATE`（書ける全列）・`DELETE` を `WHERE 0` で準備だけし（実行しない）、トリガーを置かないときに無かった誤り（種類と文）が出るか、トリガーを作れなければ発火できないとする。1 つずつ置くのは、本文が別の表へ書くとその表のトリガーも準備に巻き込まれ、巻き添えを名指ししないため。トリガーを置かないときと比べるのは、INSTEAD OF の無いビューへの書き込みのように、もとから断られる文を数えないため。実 DB（実行器・表明 5d）ではセーブポイントの中でトリガーを外して戻す。
  - `UPDATE OF 列` のトリガーは、その列が無くなると二度と発火しないだけなので数えない（SQLite もそう扱う）。消した表のトリガーは表と一緒に消えるので数えない。
  - 変わる表は同期スクリプトと同じ形にする。作り直す表（判定は製品の再構築の合成と同じ `TableRebuildSynthesis.RebuiltTables`＝選んだ項目を外す規則が判定器へ渡す。写しを作らない）だけを作り直しの形で置き換え、作り直さない表は `ALTER TABLE … ADD COLUMN`、消す表は `DROP TABLE` を流す。列の追加だけの表を作り直しの形で試していたため、照合順序つきのキーを的にする `ON CONFLICT (code COLLATE NOCASE)` のトリガーを、列の追加だけで壊れたと数えて列の追加を外していた（3 回目の効果測定の XS4）。守る表（取込が捨てた物のある表・DB の外の物で作り直せない表）は作り直す項目を後ろの規則が外すので、作り直す表に数えない。選んでいない変更を前提にする項目（選んでいない新しい表への外部キー・選んでいない列への主キーの変更）は前の規則が外した後の並びを受けるので、それだけで作り直す表も数えない（`src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」「除外の周」）。
  - 写しの列の追加の文は型を `ANY` にする（STRICT の表は型の無い列の追加を `missing datatype` で断り、`ANY` は受ける。読めるか・発火できるかに列の型は効かない。写しの DB だけの文で、利用者の DB へ流す同期スクリプトには出ない）。置き換えの一時表の名前と、その前にその 1 つの名前だけを消す `DROP TABLE IF EXISTS` は、同期スクリプトの作り直しと同じ（`SyncAuxiliaryNames.RebuildTable` を共有する＝写しで断られるのは作り直しも断られるとき）。表を変える文（列の追加・作り直しの置き換え）が写しで断られた表は、その表を消した形で測る（その表を読む・書くビュー・トリガーとその表のトリガーを全部壊れると数える保守側。索引の数え方は変えない）。断られた文を捨てて「壊れない」と答えていたため、STRICT の表への列の追加が壊す列の並びを書いた `SELECT *` のビュー・列の並びの無い `INSERT` のトリガーを名指しせず、実行器が同期全体を巻き戻していた（5 回目の効果測定の 5XS1）。作り直しの一時表の名前（`quicker_sync_rebuild_{表}`）の表が DB に残っていても、写しと作り直しはその表を先に消すので断られず、名指しは依存の物が壊れるときだけになる（上の「再構築の同期スクリプト」）。ガード：期待の行 `realdb-grid-table-option-*`（表 I＝表のオプション 3 × 依存の物 3 × 変更 2）・`realdb-grid-temp-name-collision-*`（一時表の名前 2 × 依存の物と削除する列 5・実 SQLite）。
  - 計画が渡す列名は図の名前（前後の空白を除いた名前・取込が捨てた大文字小文字だけ違う双子の列が無い）なので、写しの DB の列へ `SchemaNames` の規則で照らして DB の綴りで残す（双子の列も残る）。図の名前で置き換えていたため、DB の綴りで書いたビュー・トリガーを列の追加で壊れたと数えていた（XS2）。表名は図の名前のまま引く（同期スクリプトも図の名前で表を引くので、前後に空白のある表名の表はそもそも同期に届かない）。消した表のトリガーを外す絞り込みは SQLite の規則（`SqliteIdentifier.NameEquals`）で比べる（`SchemaNames` で比べると、大文字小文字だけ違う別の表のトリガーまで外す＝XS5）。
  - 置き換えの表には、同期後の列名に加えて、今の表の主キー・一意制約のうち列がすべて残るものを写し（SQL を解析せず `PRAGMA table_info`・`index_list`・`index_info` から読む）、その表の索引を原文で作り直す（作り直せない索引は飛ばす）。名前だけの表にすると、`ON CONFLICT` の的を失ったトリガーを列の削除で壊れたと数える（偽の警告）。置き換えは列の照合順序を写さない（作り直しも落とすので、的に COLLATE を書いたトリガーは作り直しで本当に壊れる）。同じ同期が主キー・一意制約を変える形は写さないので、その変更で `ON CONFLICT` の的が消えるトリガーは計画の段で名指しせず、実行器の前後の比較が巻き戻して名指しする（ユーザーが受け入れた割り切り・docs に明記）。
  - 同期の前のビュー・トリガーは、原文で置けた表の索引を作った後に測る（DB と同じ形）。索引を作る前に測っていたため、表の後に作る一意索引・部分索引・式の索引を UPSERT の的にするトリガーを「前から壊れている」と数え、そのトリガーが読む列の削除を名指しも除外もせず、実行器が同期全体を巻き戻していた（4 回目の効果測定の 4XS2＝区切り d の退行）。名前だけの表の索引は、名前だけの表を置いた後に作る（写せない表の上のビュー・トリガーを数えない割り切りは保つ）。ガード：期待の行 `realdb-grid-upsert-target-*`（表 H＝UPSERT の的のキーを作る時点 × 変更）・`realdb-grid-upsert-key-*`（表 D のキーの種類 `unique-index`・`partial-unique-index`）。
  - 列の名前の集合を変えない作り直し（型の変更）は判定器を通らない。作り直しが落とす照合順序に頼る UPSERT のトリガーは、実行器の前後の比較が巻き戻して名指しする（列の追加と型の変更を同じ表で選ぶと、列の追加は作り直しの形で試して外し、型の変更は流れて巻き戻る。作らない形の宣言の Pending `sqlite-rebuild-dropping-collation-relied-on-by-trigger`）。
  - メモリの接続も `SqliteFileConnections.Create`（`Data Source=:memory:`）で作り、文は `SqliteScripts.RunToEnd` で流す。実行器と同じく `PRAGMA foreign_keys=OFF` で試す（同梱の SQLite は外部キーの検査を既定で有効にする）。写しの子の表は、作り直しが暗黙に外す外部キー（消える親の表・列を参照するもの）を持ったまま残るので、検査すると子へ書くトリガーを壊れたと数え、親の表の削除を外していた（区切り d で見つけた形・XS10）。ガード：期待の行 `realdb-grid-vanishing-fk-*`。
  - 周の後に足す暗黙の外部キーの削除だけで作り直す子の表は、判定器へ渡す作り直す表に数えない（`TableRebuildSynthesis.RebuiltTables` は除外の周の並びから求める）。その表への列の追加は列の追加の文で試し、作り直しが落とす照合順序に頼る UPSERT のトリガーは実行器の前後の比較が巻き戻して名指しする（数えても列の追加を外すだけで作り直しは流れるので、巻き戻りは変わらない）。今の振る舞いを期待の行 `realdb-grid-vanishing-fk-rebuild-add-column-target-with-collate-rolls-back` が固定し、作らない形の宣言の Pending `sqlite-rebuild-dropping-collation-relied-on-by-trigger` に載せた。
  - ビュー・トリガーを壊すのは表の列の名前の集合と表の有無の変化だけ（型・主キー・NOT NULL・列順・制約の作り直しは壊さない。ビューは 15 形 × 11 変更、トリガーは 19 形 × 8 変更の実測）。入力は表ごとの同期後の列名だけにする。
- 取込（`SqliteSchemaImporter.LoadLiveDependentCheckAsync`）は、ビュー・トリガー・索引のどれかがあるときだけ判定器を作って `SchemaImportResult.LiveDependentCheck` で持ち帰る（どれも無ければ null）。ビュー・トリガー（ビューの INSTEAD OF のもの・取り込まない表のものも）・索引（名前・表・原文）は `sqlite_master` の 1 回の読み取りで集める。写す表の原文は表の列挙の 1 回の読み取りで集め、取り込まない表（仮想表・ドットを含む表・名前の衝突で捨てた表・双方向同期の補助の表）も入れ、仮想表の付属表（`PRAGMA table_list` の `shadow`）は入れない（仮想表の作成で自動でできる）。
- 原文で写せない表（DB の外で登録した照合順序・関数を使う列の COLLATE・CHECK・生成列）は、取込が読んだ列名だけの表（名前だけの表）で置き、索引の判定にだけ使う（部品は `SqliteReplay`＝判定器と「DB の外の照合順序・関数」の止める物の判定が共有。列だけを読む索引は作れて、索引の文に書いた照合順序・関数の索引は作れない＝作り直しも列の属性を落とすので同じ答え）。飛ばしていたため、写せない表の索引が読む列の削除が名指しなしに巻き戻っていた（XS3）。
- 写せない表の上のビュー・トリガーは判定しない（警告しない。同期の前は名前だけの表を置く前の写しで測るので、同期の前から読めず・発火できない）。名前だけの表の上では照合順序・関数を使う比較まで読めてしまい、実行器の接続で同期の前から読めないビューを新しく壊れたと数えうるので、範囲を広げるのは偽の名指しを測ってからにする。列を読めない表（同梱の SQLite に無い仮想表のモジュール）とアプリが登録した関数を使うビュー・トリガーも同じ。どれも実行器の前後の比較が最後に拾う。
  - 例外：DB の外の関数の生成列を持つ表へ書くトリガーは、実行器の接続でもその表への書き込みの準備が同期の前から断られて「前から壊れている」と数えるので、前後の比較も拾わず、トリガーが使う列を消す同期はトリガーを壊したままコミットする（今の振る舞いを期待の行 `realdb-grid-uncopyable-stored-generated-function-trigger-drop-read-column` が固定し、直すと赤になる。作らない形の宣言の Pending `sqlite-trigger-writing-generated-function-table`・直す区切りは未起動）。CHECK の関数は書き込みの準備を断らないので、前後の比較が拾う。
- 表ごとに試した結果は、計画全体で壊れる物に限る（`SelectionRules.ExcludeChangesBreakingLiveDependents` の `WithinWhole`）。単独では壊れるが計画全体では壊れない物（ほかの表の変更が打ち消す形）は原因に数えず名指しもしない。数えていたため、列をある表から別の表へ移す同期（`SELECT *` で 2 つの表を読むビューは列の数を保つ）が、無関係な表の列の削除が別のビューを壊すときに、偽の警告つきで外れた。ガード：期待の行 `realdb-view-compensating-change-across-tables-is-not-named-for-unrelated-break`（実 SQLite）。
- 守りの無い枝：表どうしの組み合わせでだけ壊れる（どの表の変更も単独では壊さない）ときに、名前を変える表をすべて原因とする枝は、通す形が見つかっておらず行で通していない（コードのコメントにも書いた）。作れる形が見つかったら期待の行を足す。
- 索引も図に無く、再構築は作り直す表の索引を原文で作り直す。索引が読む列（列の並び・式・部分索引の `WHERE`）を消すと、作り直しの途中で `no such column` で断られて同期全体が巻き戻る（データは壊れない。2026-11 の実測で 14 形 × 8 変更）。写しは同期の前に作れた索引の名前を控え、置き換えた表（消した表は除く）の索引を原文で作り直して、前に作れたのに作れない索引を返す。計画はそうした表の列の削除を全部外し（索引が読まない列の削除も一緒に外す＝ビュー・トリガーと同じ表の単位）、`TableChangeBreaksDependentIndex` で名指しする。列の追加・型の変更・表の削除は索引を壊さないので流す（名前の変更は消す側だけが外れ、同期の後は古い列と新しい列が並ぶ）。DB の外で登録した照合順序・アプリの関数を使う索引は写しで同期の前から作れないので、列の削除が壊す索引としては数えない（その表の作り直しは実行器の接続でも索引を作れずに巻き戻るので、作り直しを止める物として下の「DB の外の照合順序・関数」が外して名指しする）。実行器の最後の守りは足さない（索引の作り直しの失敗は文の失敗として同期を巻き戻し、黙って壊れない）。
- 壊すと：ビューが読む列の削除を選んだ同期が無関係な変更ごと巻き戻り、トリガーが使う列の削除を選んだ同期はコミットしてトリガーが後で断られる、索引が読む列の削除を選んだ同期は無関係な変更ごと巻き戻る（直す前の振る舞い）。判定をビューの読む列の照合や単独の変更の和にすると、`SELECT *` のビューの列の削除や、列の並びを書いた `SELECT *` のビューの列の名前の変更（消す＋足す）に偽の警告を出す。
- ガード：期待の行 `realdb-view-reading-dropped-column-excludes-drop-and-applies-type-change`・`realdb-view-select-star-drop-column-is-not-named`・`realdb-view-star-with-column-list-add-column-is-excluded`・`realdb-view-star-with-column-list-rename-column-is-not-named`・`realdb-view-reading-dropped-table-excludes-drop-table`・`realdb-view-nested-names-inner-and-outer-views`・`realdb-view-already-broken-is-not-named`・`realdb-view-joining-virtual-table-is-named`・`realdb-trigger-other-table-writing-dropped-column-excludes-drop-and-applies-type-change`・`realdb-trigger-same-table-reading-dropped-column-is-excluded`・`realdb-trigger-insert-without-column-list-add-column-is-excluded`・`realdb-trigger-reading-dropped-table-excludes-drop-table`・`realdb-trigger-instead-of-on-view-writing-dropped-column-is-named`・`realdb-trigger-reading-other-column-drop-column-is-not-named`・`realdb-trigger-update-of-dropped-column-is-not-named`・`realdb-trigger-same-table-drop-table-is-not-named`・`realdb-trigger-upsert-on-primary-key-add-column-is-not-named`・`realdb-trigger-already-broken-is-not-named`・`realdb-trigger-type-change-of-written-column-is-not-named`・`realdb-index-reading-dropped-column-excludes-drop-and-applies-type-change`・`realdb-index-expression-reading-dropped-column-is-named`・`realdb-index-partial-where-reading-dropped-column-is-named`・`realdb-index-multi-column-with-dropped-column-not-leading-is-named`・`realdb-index-unique-on-renamed-column-excludes-drop-and-applies-add`・`realdb-index-on-other-column-drop-column-is-not-named`・`realdb-index-type-change-of-indexed-column-is-not-named`・`realdb-index-add-column-is-not-named`・`realdb-index-drop-table-with-own-index-is-not-named`・`realdb-index-with-collation-registered-outside-is-named-as-external`（実 SQLite と網）・軸の積の期待の行（実 SQLite・`SyncPlanExpectationRows.RealSqliteDependentsGrid.cs`）`realdb-grid-uncopyable-*`（写せない原因 3 × 依存の物 5 × 変更 3）・`realdb-grid-name-form-*`（前後の空白・双子の列・非 ASCII × ビュー・トリガー・索引）・`realdb-grid-upsert-key-*`（照合順序 2 × キー 2 × 的の COLLATE × 列の追加・作り直し・型の変更・列の追加と型の変更）・`realdb-grid-case-twin-table-trigger-*`・`SchemaSyncWarningTextTests`・`realdb-protected-*-add-column-is-not-judged-as-rebuilt`・`realdb-unselected-prerequisite-*-add-column-is-not-judged-as-rebuilt`（実 SQLite）。mutation 実証済み（ビュー：判定器がいつも空・列の追加を数えない・原因の表の項目を全部外す・計画全体の試しを飛ばす・`SyncPlanContext.FromImport` が判定器を写さない。トリガー：写しがトリガーを返さない・写しの表へキーを写さない・取込がビューの無い DB で判定器を作らない・トリガーを置かないときと比べない。索引：写しが索引を返さない・同期の前の比較を外す・取込がビューかトリガーの無い DB で判定器を作らない・索引だけが原因の表の列の追加も外す。どれも該当の行が赤）。
- 列を位置で読み書きするビュー・トリガー（列の並びを書いた `SELECT *` のビュー・列の並びの無い `INSERT` と `INSERT … SELECT *` のトリガー）は、列の数を変えずに残る列の位置を動かす変更（並べ替え・真ん中の列の名前の変更）と、表をまたいで列の数が打ち消し合う変更（ある表の列の削除と別の表の列の追加）の後も、読める・発火できるまま別の列を指す。上の判定も実行器の前後の比較も拾わないので、計画は原因の表の列の削除・列の追加・列順の変更を全部外して `TableChangeShiftsPositionalDependent`（表ごと・Detail は位置で読み書きするビュー・トリガーの名前）で名指しする（`SelectionRules.ExcludeChangesShiftingPositionalDependents`・規則の表でビューの規則の後＝列の数が変わって読めなくなる物は先にビューの規則が名指しする）。
  - 表の中で位置が動く表（`PostSyncSchema.ColumnShiftedTables`）は、判定器の `PositionalDependentsOf` が写しでその表の末尾へ列を 1 本足し、新しく読めなくなる・発火できなくなる物を、位置で読み書きする物として返す（列の番号で並べる `ORDER BY 2` の `SELECT *` のビューは列を足しても断られないので数えない）。
  - 表をまたぐ打ち消しは、どの表の中でも残る列の番号が動かないので、判定器の `ViewsReadingOtherColumnsAfter` に計画全体の同期後の形で 1 回だけ聞く（列の名前の集合が変わる表が無ければ呼ばない。ビューが無ければ写しを作らない）。写しで同期の前後のビューの出力の列ごとの元の列（`GetSchemaTable` の BaseTableName・BaseColumnName）を DB 自身に読ませ、出力の列を名前と同じ名前の中の何番目か（SQLite は同じ名前の出力の列を `id`・`id:1` と名付ける）で組んで、同期の前に読んだ元の列が残るのに別の元の列（式を含む）を読むようになったビューと、同期の前にそのビューが読む表を返す。元の列が消えた出力の列・同期の前に式だった出力の列は比べない。
  - 原因の表は、そのビューを位置で読む変わる表（`PositionalDependentsOf` の答えにそのビューが入る表）。位置で読む変わる表が無いビュー（列の並びの無い `SELECT *` で 2 つの表を読み、片方に同じ名前の列を足すと、最初の同じ名前の出力の列の元の列が変わる形）は、そのビューが読む表のうち変わる表を全部原因にする（保守側）。読む表に変わる表が 1 つも無ければ判定器の答えと矛盾するので、ビューを名指しした `InvalidOperationException` で断る。
  - 判定器へ渡す作り直す表はビューの規則と同じ先回りの並びから決め、この規則もビューの規則の先回りの並びから除く（判定がほかの規則の外す項目で変わる。`src/QuickER.Provider/CLAUDE.md`「除外の周」）。
  - 守りの無い枝：トリガーの表をまたぐ打ち消し（ある表の列の削除か追加と、トリガーが位置で書く別の表の列の追加か削除）は判定しない（トリガーは発火させないと値の対応が分からない。docs/database.md に書いた限界）。期待の行 `realdb-grid-positional-cross-table-audit-pair-trigger-is-not-named` が、両方の表に同じ列を足す監査の対を名指ししない今の答えを固定する。
  - 壊すと：並べ替え・真ん中の列の名前の変更・表をまたいで打ち消し合う変更の同期が、ビューに別の列の値を読ませ、トリガーに別の列へ書かせたまま、警告もエラーも無くコミットする。原因の切り分けを外すと、表をまたぐビューの原因でない変わる表の変更まで外す。
  - ガード：期待の行 `realdb-grid-positional-*`（表 J＝読み方 5 × 変更 4 と、表をまたぐ行 `realdb-grid-positional-cross-table-*`）・`realdb-view-star-with-column-list-*`・`realdb-view-compensating-change-across-tables-is-not-named-for-unrelated-break`・判定器の規則表 `SyncPlanFuzzOracleTests.ViewsReadingOtherColumnsAfter_FollowsOriginsOfBundledSqlite`（同梱の SQLite が出力の列の元の列を返すことと、`id:1` の名付け）・同期計画の総当たりの汎用の表明 5f（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「期待の行と実 DB の段」）。mutation 実証済み（判定器の表をまたぐ答えを空にする・原因の切り分けを外す・位置を動かす変更の判定をやめる）。

### DB の外の照合順序・関数

- アプリが登録した照合順序・関数（`CreateCollation`・`CreateFunction`）は DB のファイルに無く、QuickER の接続（実行器・取込・計画の写し）は持たない。作り直しは索引を原文で作り直し、写すときに列を読み、RENAME でスキーマ全体を読み直すので、次の形で同期全体が巻き戻る（2026-11 の実測で 14 の置き場所 × 4 変更と単発の確かめ）。
  - 照合順序・関数を使う索引の表の作り直し（索引を作れない）。
  - 関数を使う仮想の生成列の表の作り直し（写しの SELECT が準備の段で断られる。行が無くても同じ）。
  - 照合順序を使う索引（索引の文に書いたものも、列の COLLATE を継ぐ普通の索引も）が 1 つでもあると、ほかのどの表の作り直しも RENAME で断られる（`error in index … after rename`・`legacy_alter_table` に依らない）。関数の索引はほかの表を止めない。
  - 巻き戻らない形：列の COLLATE だけ（索引なし。作り直しが COLLATE を落とし、既存の警告が出る）・自動の索引（sql が NULL＝RENAME で読み直されない）・STORED の生成列と関数の CHECK（作り直しが落とし、既存の警告が出る）・ビュー・トリガー・列の追加・表の削除。
- 取込（`SqliteRebuildBlockers`）が作り直しを止める物を `SchemaImportResult.RebuildBlockers`（`TableRebuildBlocker`）で持ち帰る。SQL もエラーの文も解析しない。
  - 大域：sql のある索引のキーの列の照合順序（`pragma_index_xinfo`。列から継いだものも）が、実行器と同じ素の接続の `pragma_collation_list`（組み込みと Microsoft.Data.Sqlite の登録）に無い。その索引の表以外の表を止める（その表自身は古い表を消してから RENAME するので止めない。索引の文に照合順序を書いていれば局所で止まる）。
  - 局所の索引：表と索引の原文を素のメモリの DB に写し、表を置けたのに作れない索引（索引は自分の表しか読まないので、原因は照合順序か関数。照合順序が使えるなら関数）。原文で置けない表（列の COLLATE・CHECK・STORED の生成列が DB の外の照合順序・関数を使う）は名前だけの表で置く（`SqliteReplay`）。置けなかった表の索引を判定から落としていたため、そうした表の照合順序・関数・関数の部分索引の作り直しが名指しなしに巻き戻っていた（XS1）。
  - 局所の生成列：`pragma_table_xinfo` の hidden 2 の列で、`SELECT 列 … LIMIT 0` を準備できないもの。その表の作り直しを全部外す（写しがその列を読むかを確かめないので、その列を消す変更まで外れる。ユーザーが受け入れた保守的な割り切り・docs に明記）。
- 止める物は取り込んだ表（DB の綴りのまま）と綴りで突き合わせる。取り込まなかった表（ASCII の外の大文字小文字だけ違う双子の捨てた方・仮想表・ドットを含む表・補助の表）の局所の物は返さず（作り直されない）、大域の物は取り込んだ表ごとの局所の物へ広げる（大域の物のまま渡すと、計画は SchemaNames の規則でその表と同じ名前とみなす取り込んだ双子を止めない。局所の物を渡すと止めなくてよい双子を止める＝4 回目の効果測定の 4XS4）。ガード：期待の行 `realdb-external-function-index-on-discarded-case-twin-does-not-block-imported-twin`・`realdb-external-collation-index-on-discarded-case-twin-blocks-imported-twin`。
- 計画は取込が捨てた物の除外と同じ関数（`SelectionRules.ExcludeRebuildsOfProtectedTables`）で作り直しの項目を外し、`SyncPlanWarningKind.TableRebuildBlockedByExternalDefinition` で表ごとに名指しする（`PlanSelection.CollectRebuildBlockedTables`。Detail は `INDEX 名前 COLLATE 照合順序`・`INDEX 名前 ON 表 COLLATE 照合順序`〔大域〕・`INDEX 名前 FUNCTION`・`GENERATED 列 FUNCTION`）。列の追加・表の削除・新しい表は流す。同じ同期で大域の索引の表を消しても外す（同期スクリプトは表の削除を作り直しより後に置く）。
- 実行器は変えない（作り直しの失敗は同期を巻き戻すだけで、黙って壊れない）。
- 壊すと：照合順序の索引が 1 つある DB で、どの表の作り直しを選んだ同期も無関係な変更ごと巻き戻る。判定を索引の文に書いた照合順序に限ると列の COLLATE を継ぐ索引を見落とし、自動の索引を数えると止まらない作り直しを外し、使える照合順序に組み込みを数えないと NOCASE の索引で偽の名指しを出す。
- ガード：期待の行 `realdb-external-*`（13 行・実 SQLite）・`realdb-index-with-collation-registered-outside-is-named-as-external`・軸の積の期待の行 `realdb-grid-uncopyable-*`（写せない原因 3 × 同じ表の索引 4 の作り直し）・`SchemaSyncWarningTextTests`。照合順序 `SqliteSyncPlanFuzzDialect.TestCollation` と関数 `SqliteSyncPlanFuzzDialect.TestFunction` を登録するのはテストの側の接続（生の準備と読み取り）だけ。mutation 実証済み（大域を外す・大域を索引の文に書いた照合順序に限る・自動の索引を数える・局所の索引を外す・生成列を外す・大域で索引の表自身も止める・使える照合順序を空にする。どれも該当の行が赤）。

## DB の定義の原文を流す前の判定

- QuickER が利用者の DB から読んだ物の定義の原文（`sqlite_master` の `sql` 列）を QuickER の接続で流す経路は 7 つ：取込の写し（`SqliteReplay.Prepare`）・計画の段の写しの表・ビュー・索引（`SqliteReplay.CreateOriginals`・`SqliteLiveDependentCheck`）・作り直しを止める物の判定（`SqliteRebuildBlockers`）・計画の段のトリガーの判定（`SqliteTriggers.BrokenAmong`）・再構築の同期スクリプトの補助オブジェクト（`SqliteSyncScriptBuilder`→実行器）・実行器のトリガーの判定（`SqliteTriggers.CollectBroken`＝実行器が `sqlite_master` を読み直し、利用者の DB の接続のトランザクションの中で流す）。
- 原文は、流す前に 1 か所の判定 `SqliteSchemaText.IsSingleCreateStatement` を通す。判定は原文を読む所で掛ける：取込の 3 つの問い合わせ（`SqliteSchemaImporter` の `TablesSql`・`DependentObjectsSql`・`AuxiliaryObjectsSql`）と、実行器のトリガーの一覧（`SqliteTriggers.ListSql`）。
  - 判定は SQL を解析せず、SQLite 自身の `sqlite3_complete`（SQLitePCLRaw の `SQLitePCL.raw.sqlite3_complete`。同梱の SQLitePCLRaw.core 3.0.5・SQLite 3.53.4）に決めさせる：(1) 先頭の空白を除いて `CREATE` で始まる (2) 本文のどのセミコロンで切っても完結した文にならない (3) 本文の後ろに改行とセミコロンを足すと完結する（閉じていない引用・ブロックコメントで終わる原文を断る）。
  - トリガーの本文の終わりは「セミコロンの直後の `END` とその後のセミコロン」で決まる。文の途中の識別子 `end`（`SELECT 1 AS end;`）や `CASE … END` では終わらないので、正規の原文を断らない（行 `realdb-schema-text-legitimate-trigger-with-unquoted-end-identifier-is-run` が固定する）。断る正規の形は見つかっていない。
  - 再構築の同期スクリプトは原文を `SqliteSchemaText.Terminate` で閉じる（`sql + ";"` が完結しない＝行コメントで終わる原文だけ改行を挟む）。
- 判定に落ちた原文は流さない（図全体は断らない）。
  - 取込は取込警告 `SchemaImportWarningKind.SchemaStatementNotSingle`（Subject＝物の名前・Detail＝種類・TableName＝`tbl_name`）で名指しする（`AcceptStatement`）。表は PRAGMA から図へ取り込み、写しには名前だけの表で置き、`TableCreateSql` に入れない。索引・トリガーは補助オブジェクトにも写しにも入れない。ビューは計画の段の判定に入れない。
  - `SchemaImportWarningKinds.RebuildLosesTableContent` が真なので、計画はその表の作り直しを外して `TableRebuildLosesImportDiscardedContent` で名指しする（索引・トリガーは作り直しで消え、表の原文は作り直しの材料に使えない）。列の追加は流す。
  - 実行器のトリガーの判定は、判定に落ちたトリガーを試さない（`SqliteTriggers.List` が入れない）。
  - 同期スクリプトの入口は、判定に落ちた補助オブジェクトを `INDEX 'x' ON TABLE 't'` と名指しして `InvalidOperationException` で断る（取込を経ずに組んだ計画への二重の守り）。
- 多重の守り：`SqliteFileConnections.Create` の接続は、開くたびに添付できる DB の数の上限（`SQLITE_LIMIT_ATTACHED`）を 0 にする（「ファイルを掴まない接続」）。
- 壊すと：`PRAGMA writable_schema` で原文の後ろに文を足した DB（SQLite は開くとき先頭の 1 文だけを読むので普通に開ける）の取込・同期で、足した `ATTACH`・`COMMIT`・`VACUUM INTO` が QuickER の接続で実行され、利用者の DB の外のファイルを作り、既存のほかの SQLite の DB を書き換える（実行器のトリガーの判定では、原文の `COMMIT` がセーブポイントの外で確定させる）。v0.1.0 からの再構築の同期スクリプトと、v0.4.0 の取込・計画の写し・実行器のトリガーの判定にあった（4 回目の効果測定の 4XS1）。
- ガード：期待の行（実 SQLite の軸の積の表 `SyncPlanExpectationRows.RealSqliteSchemaText.cs`）`realdb-schema-text-*-is-not-run`（物 4 × 後ろの文 8。外のファイルは汎用の表明 7＝`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「期待の行と実 DB の段」）・`realdb-schema-text-legitimate-*-is-run`（正規の原文の対照）・`Dialect/DdlText`（行 `sync-rebuild-aux-object-with-trailing-statement-is-rejected`・`sync-rebuild-aux-object-not-create-statement-is-rejected`・`sync-rebuild-aux-object-ending-in-open-block-comment-is-rejected`・`sync-rebuild-aux-object-with-semicolons-in-literal-and-comments-is-kept`）・`rule:sqlite-master-sql-reads`（原文を読む所は既知の 4 か所）・`SchemaImportWarningKindMapTests`・`DialectDocsTableTests.ImportWarningTable_MatchesDeclarations`。mutation 実証済み（判定の 3 条件・取込の 3 つの読み取り・トリガーの一覧・同期スクリプトの入口・作り直しの除外・終端の改行。取込の写しの 2 つの読み取りは単独では 2 段目の添付の制限に覆われ、制限と組み合わせると赤）。

## ファイルを掴まない接続

- QuickER 自身が SQLite のファイルを開く接続（新規作成 `SqliteDatabaseFile.CreateEmpty`・取込 `SqliteSchemaImporter.ImportAsync(string, …)`・同期 `SqliteSchemaSyncExecutor`）は、`SqliteFileConnections.Create` だけが作り、接続文字列に `Pooling=False` を立てる（呼び出し側の `Pooling` の指定も上書きする）。
  - Microsoft.Data.Sqlite は既定で接続をプールし、閉じた接続もファイルを開いたままにする。SQLite は Windows でファイルを削除の共有なしで開くので、操作の直後に利用者がファイルを移動・名前の変更・削除すると共有違反（0x80070020）で断られる。接続ダイアログの接続テストも取込の経路を通る。
  - どの入口も操作 1 回で接続を 1 本しか開かないので、プールを切っても性能は変わらない。`ClearPool` で後から放す形は選ばない（例外の経路で呼び忘れ、同じ接続文字列のほかの接続まで放す）。
  - `ImportAsync(SqliteConnection, …)` は呼び出し側が開いた接続を使う（テスト・接続の再利用向け）ので対象の外。生成コードのランタイム（QuickER.Runtime.Sqlite）は利用者のアプリの接続なので対象の外。
- 作った接続は、開くたびに（`StateChange` で開いた状態へ移った直後に）添付できる DB の数の上限（`SQLITE_LIMIT_ATTACHED`）を 0 にする。QuickER は `ATTACH` を使わない。DB の定義の原文の判定（「DB の定義の原文を流す前の判定」）をすり抜けた文があっても、利用者の DB の外のファイルを作り・書き換える文（`ATTACH` と、内部で添付する `VACUUM INTO`）を断つ多重の守り。素の `VACUUM` も断られる（使わない）。上限はハンドルに掛かり閉じると消えるので、開き直した接続にも掛け直す。メモリの DB の写しの接続にも掛かる。
  - ガード：`SqliteFileConnectionsAttachLimitTests`（ファイルの接続・開き直した接続・メモリの DB の接続・公開の同期の実行器。作り手を通さない接続では添付できる対照つき。判定が先に断るので期待の行からは観測できず、単発にした）・`rule:sqlite-file-connection-attach-limit`。
- ガード：
  - `SourceRuleTests` の規則 `sqlite-file-connection-creations`（src の `SqliteConnection` の生成は `SqliteFileConnections.cs` の 1 件だけ。QuickER.Runtime.Sqlite は範囲の外で、Witness がそこの実在の生成を拾う）と `sqlite-file-connection-pooling-off`（その作り手が `Pooling = false` を立てる）。自己検査の行は `sqlite-file-connection-creations-forms`・`sqlite-file-connection-creations-inactive-branch`・`sqlite-file-connection-pooling-off-forms`。
  - 新規作成：`ConnectionDialogTests`（組 `ConnectionDialogHarness` の不変条件 12＝新規作成で作ったファイルを手の後と行の終わりに排他で開ける）。
  - 取込・同期：`SyncPlanFuzzTestsBase.ExpectationRows_MatchOnRealDatabase` の SQLite の派生 `SqliteSyncPlanFuzzTests`（期待の行の実 DB の段の汎用の表明 6＝行の後に DB のファイルを排他で開ける。行は製品の取込 → 実行器 → 取り込み直しを流す）。
  - 排他で開けるかは、Windows で移動・削除と同じ答えになる（再現の実測で全組が一致）。Linux の排他（flock）は SQLite のロック（fcntl）と関係しないので常に開け、受け入れの表明は Windows のジョブでだけ効く。
  - mutation 実証済み（3 入口それぞれで `Pooling=False` を外すと、該当の行が赤になる）。
- ガード：`rule:sqlite-file-connection-creations`・`Ai/DbConnectionDialog`（組の不変条件 12）。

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
