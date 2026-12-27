# QuickER.Provider.Sqlite の詳細：取込と接続

索引は `src/QuickER.Provider.Sqlite/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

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
- SQL Server の型の名前 `smalldatetime`・`smallmoney`・`image` は、別名表 `SqliteTypeAlias`（型カタログと型マッパーが共有する 1 か所）で `datetime`・`money`・`blob` と同じに扱う（マッパーは DateTime・decimal・無制限バイナリの byte[]、カタログは精度なしの DateTime・Money・Binary(-1)）。別名 `dec`・`binary varying` は `decimal`・`varbinary` と同じに扱う（引数の読み方も同じ。どちらも代表の名前と同じ NUMERIC アフィニティ）。
  - SQLite で同じ振る舞いになることは実ファイルの DB で確かめた：smalldatetime は datetime と同じ NUMERIC アフィニティの文字列で、分へ丸めずに tick まで読み書きする。smallmoney は money と同じ数（上限付近の丸めは「SQLite の decimal の列」の割り切りと同じ）。image は NUMERIC アフィニティだが byte[] で書いた値は blob のまま保存される（QuickER は byte[] でしか書かない）。
  - 別名は型の正規化（恒等）・取込・DDL へ漏らさない。宣言の綴りが違えば SQLite は別の宣言として保存するので、`SMALLDATETIME` の列を図の `datetime` へ同期すると作り直しの差分が出る（正しい差分）。図の綴りのままなら差分は出ず、ほかの列の変更で表を作り直しても宣言の綴りは変わらない。
  - 写さないと、SQL Server の図のマルチターゲットの生成が型の食い違いで断られ（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「マルチターゲットの 2 方言の型の一致」）、SQLite だけの図でもその列が代替の string になる。
  - ガード：`Dialect/Types`（行 `parse-sqlite-alias-smalldatetime`・`parse-sqlite-alias-smallmoney`・`parse-sqlite-alias-image`・`map-sqlite-smalldatetime-datetime`・`map-sqlite-smallmoney-decimal`・`map-sqlite-image-unbounded-byte-array` と小文字の綴りの行・`convert-sqlite-from-sqlserver-smalldatetime`・`convert-sqlite-to-sqlserver-smalldatetime` ほか・`same-type-sqlite-smalldatetime-vs-datetime-differs`・`same-type-sqlite-smallmoney-vs-money-differs`・`same-type-sqlite-image-vs-blob-differs`・`parse-sqlite-alias-dec`・`map-sqlite-alias-dec`・`map-sqlite-alias-binary-varying`・`same-type-sqlite-dec-vs-decimal-differs`・`same-type-sqlite-binary-varying-vs-varbinary-differs` ほか）・期待の行 `realdb-rebuild-keeps-type-alias-spellings`（`SqliteSyncPlanFuzzTests`）・`SqliteDdlRoundTripIntegrationTests`（宣言の綴りの往復）・`Dialect/TypesRealDb`（SQLite の EF Core の手順の 5 行）・`DialectTypeTableTests.MultiTargetDialects_MapEveryTypeNameToSameCSharpType`。mutation 実証済み（別名を 1 つずつ外すと型の表の行と守りが赤・別名を型の正規化へ漏らすと同じ型の判定の行が、取込か DDL へ漏らすと往復の行が赤）。
- `DECIMAL` は NUMERIC アフィニティの宣言でしかなく丸めの単位を持たないので、負のスケールは書き出さない。精度なしの Decimal は `DECIMAL` のまま。
- `DECIMAL(p,s)` の列の値は、QuickER 版 Repository（`AddWithValue`）も EF Core も文字列で送り、SQLite が NUMERIC アフィニティで整数か倍精度へ変えて持つ。だから有効桁がおよそ 15 桁を超える値は宣言の範囲の中でも丸めて保存され、宣言のスケール・精度は当ても検査もされず、decimal の上限付近の値は保存できて読むと `OverflowException` になる（docs の割り切り：database「SQLite の decimal の列」。製品は変えない＝区切り DW の決定）。DDL の宣言をアフィニティの違う型へ変えると答えが変わる。
  - 固定は `Dialect/TypesRealDb`（行 `matrix-map-sqlite-decimal-12-3-upper`・`map-sqlite-decimal-28-10` の書き込みの範囲と QuickER 版の束縛の手順。期待は DB が変えて保存する値と読めない値で、根拠に docs の見出しを名指す）・`DialectTypeRealDbTableTests.WriteBases_PointAtExistingDocsHeadings`（根拠の見出しが英日の docs にある）。
- 固定は `CodegenCaseTests` の行 `code-sqlite-real-double-with-verbatim-spelling`・`CodegenCaseTests` の行 `code-sqlite-float-double-without-verbatim`・`SqliteDialectTypeRealDbTests`・`DialectTypeTableTests` の REAL アフィニティの行（`map-sqlite-real-affinity-*`・`roundtrip-sqlite-real-affinity-*`）。mutation 実証済み。

## DB の定義の原文を流す前の判定

- QuickER が利用者の DB から読んだ物の定義の原文（`sqlite_master` の `sql` 列）を QuickER の接続で流す経路は 8 つ：取込の写し（`SqliteReplay.Prepare`）・計画の段の写しの表・ビュー・索引（`SqliteReplay.CreateOriginals`・`SqliteLiveDependentCheck`）・作り直しを止める物の判定（`SqliteRebuildBlockers`）・制約に直に書いた照合順序の判定（`SqliteConstraintCollations`。表の原文だけを、表ごとのメモリの DB に流す）・計画の段のトリガーの判定（`SqliteTriggers.BrokenAmong`）・再構築の同期スクリプトの補助オブジェクト（`SqliteSyncScriptBuilder`→実行器）・実行器のトリガーの判定（`SqliteTriggers.CollectBroken`＝実行器が `sqlite_master` を読み直し、利用者の DB の接続のトランザクションの中で流す）。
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
