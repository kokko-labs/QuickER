# QuickER.Provider.MySql

このファイルの範囲は、MySQL 方言だけの規則（取込のカタログの読み方・型表記と型マッパー・同期スクリプトの書き方）。
方言横断の規則（取込・型表記・DDL の生成・差分と同期の計画）は `src/QuickER.Provider/CLAUDE.md` の索引を開き、「読む順」から触る作業の詳細のファイルを読む（どちらも、このフォルダを読んだだけでは自動で読まれない）。

## 取込

### 範囲外を参照する外部キー

- 範囲は接続先の DB。範囲外を参照する外部キーは `REFERENCED_TABLE_SCHEMA` を見て除外し、`ForeignKeyOutsideScope` で告げる（見ないと同名テーブルへ誤って結ぶ）。
  - 判定は SQL 側の `= DATABASE()` で行う（DB 名の照合順序が環境に依るので C# の文字列比較にしない）。
- 接続先 DB に無い表を参照する外部キー（`FOREIGN_KEY_CHECKS = 0` で作った・参照先を後から落とした）も `ForeignKeyOutsideScope`（Detail＝`スキーマ.テーブル`）で告げる。
  - 判定は「テーブル辞書に辞書の照合でも無い」。衝突して捨てた表への参照は辞書の照合では見つかるので告げず（`TableNameCollision` が告げる）、子が捨てた表なら告げない。
- ドットを含む表への参照は、外した表の集合を外部キーの読み込みへ渡して `ForeignKeyToExcludedTable` で告げる。
- 逆向き（ほかのデータベースの表が、接続先の DB の表を参照する外部キー）は、`InboundForeignKeysSql` で列まで読んで、データベースにだけある物の一覧へ渡す（画面に出すだけで、計画は見ない）。
  - 子の表への権限の無い利用者には `information_schema` に行が出ないので、一覧にも出ない。
- 固定は `MySqlImportFidelityIntegrationTests` の `Import_ForeignKeyToMissingTable_IsExcludedWithWarning`／`Import_ForeignKeyToCollidedTable_IsNotReportedAsMissing`。mutation 実証済み。

### 表と制約の読み方

- `lower_case_table_names = 0`（Linux の既定・mysql:8.4 で確認）では `Dup` と `dup` が共存する。この値が 1 の環境では共存しないので、統合テストは値を見て skip する。
- 生き残る側を決める並びは `ORDER BY BINARY TABLE_NAME`（information_schema の既定照合順序は大文字小文字を区別しない）。
- 一意制約はインデックスと区別できないので、全一意インデックスを取り込む（プレフィックス・関数インデックスは除外）。
- 生成列は `GENERATION_EXPRESSION` が空でないことで計算列とする。`EXTRA` の語彙で判定しない（部分一致は式の既定値の `DEFAULT_GENERATED` を誤検出し、完全一致は `VIRTUAL GENERATED INVISIBLE` を取りこぼす）。
- 構成列はカタログが実名で返す（`REFERENCED_COLUMN_NAME`・`STATISTICS.COLUMN_NAME`＝実コンテナで確認）。
- パーティション親は `information_schema.PARTITIONS` の `PARTITION_NAME IS NOT NULL` で判定する（`TABLES.CREATE_OPTIONS` の `partitioned` 部分一致は将来のオプション追加に弱いので採らない）。
- 固定は `MySqlImportFidelityIntegrationTests.Import_ConstraintColumnsInOtherCase_AreImported`。

## 型表記

### 取込の表記の正規化

- `MySqlTypeNotation.Normalize` が正本。表記を型名・引数・修飾語（`unsigned`／`zerofill`／`signed`）へ 1 回だけ分けてから規則を当て（規則は XmlDoc）、分けられない表記は前後の空白を落とすだけにする。
  - `decimal(12)` は `decimal(12,0)`、`datetime(0)`／`time(0)`／`timestamp(0)` は素の綴りで返る。
  - 整数の表示幅は落とすが、符号つきの `tinyint(1)` と `zerofill` の列の幅は残す（`COLUMN_TYPE` が書く幅）。
- 型名の別名は `MySqlTypeNotation.TypeNameAliases` の 1 つだけに置き、型カタログ・型マッパー・正規化がこれを引く。`float(p)` が倍精度になる精度は `MySqlTypeNotation.IsDoublePrecisionFloat` の 1 つで、3 か所が同じものを読む。
  - 型名の置き換えだけでは表せない綴りは `MySqlTypeNotation.ResolveSpelling` が先に解く：`serial` は `bigint unsigned`、後ろに `byte` の付く文字列の型は同じ長さのバイナリの型（`varchar(4) byte`→`varbinary(4)`）。national 系の後ろの `byte`（MySQL が断る）と `text(n) byte`（長さで型の大きさが変わる）は変えない。
  - 列が符号なしかは `MySqlTypeNotation.IsUnsigned` だけが決める。`zerofill` だけの列も、`signed` と一緒に書いた `zerofill` も符号なし。型マッパーが `unsigned` の語だけを見ると、EF Core 版で型の上限を超える値の行を読むと `OverflowException` になる。
  - 写すと 1 か所だけが別名や精度を知らず、同期しても消えない差分か、生成の型の違い（長さの無い `string`・単精度の `float`）が出る。
- 固定は `DialectTypeTableTests` の正規化の行（`normalize-mysql-*`）・解析の行（`parse-mysql-alias-*`・`parse-mysql-float-precision-*`）・型マッパーの行（`map-mysql-alias-*`）・`MySqlTypeNotationIntegrationTests` の閉包（別名の表の全部を実 DB で流す）・同期計画の行 `mysql-77-respell-datetime`。mutation 実証済み。

### 型カタログと型マッパー

- `TryFormat` の上限：char／binary 255・varchar 16,383（`utf8mb4` の文字数）・varbinary 65,532・小数秒の精度 6・decimal の精度 65 とスケール 30。
  - `bit` の上限（64）は確かめない（`bit(65)` は書き出せて、適用のときに MySQL が断る）。
  - 行全体の上限 65,535 バイトは、DDL の書き出しと型カタログでは判定しない（ほかの列との合計で決まるので適用のときに MySQL が判定する。同期の計画は「長さの上限と行の写し直し」のとおり名指しする。`id int` が並ぶだけで `varchar(16383)` も断られる＝実測）。
- 負のスケールは書き出さない（`ERROR 1064`）。長さを要する型の長さ無しは書き出さない（構文エラー）。固定長の長さ無しを `(max)` 扱いにすると `longtext` に化ける。
- 精度なしの Decimal は書き出さない。素の `decimal`／`numeric` は (10,0) と読む。
- パラメータの型解決では上限の判定だけを外す（`TryFormatParameterType`）。
- 型マッパーは `tinytext` を `string` へ写す（フォールバックの型にしない）。
- MySQL の列を読むのは生成 EF Core のコードだけ。`year`（MySql.Data は Int16）・`bit(1)`（ドライバは UInt64）はドライバの型と違うが、MySql.EntityFrameworkCore はマッパーの型（`int`・`bool`）のまま読み書きできる。
- `timestamp` は `DateTime`（両ドライバの型。`DateTimeOffset` で読むと MySql.Data が小数秒を落とし、その行を保存すると落ちた値を書き戻す）。正規型は DateTimeOffset のまま（方言切替・トークン・DDL は変えない）。
- `char(36)`（固定長でちょうど 36）は `Guid`（QuickER が Guid を書き出す表記で、MySqlConnector・MySql.Data とも既定でこの列を Guid として返す）。`varchar(36)`・`char(35)` などは `string`。
  - UUID でない値を持つ `char(36)` の列は読めない（MySqlConnector は FormatException、MySql.Data は値ごとに string で返す）。docs が `varchar(36)` などへの変更を案内する。正規型は fixedstring(36) のまま。
  - 確かめたのは MySql.EntityFrameworkCore だけ（Pomelo は確かめていない）。
- 固定は `Dialect/Types`・`DialectTypeTableTests`（上限の対・`format-param-mysql-*`・`map-mysql-tinytext-string-without-fallback`・`map-mysql-timestamp-datetime-*`・`map-mysql-char-36-guid-boundary-*`・`matrix-map-mysql-timestamp-6`・`matrix-map-mysql-char-36`）・`MySqlDialectTypeRealDbTests`（上限の対の DDL・tinytext / tinyblob のドライバの型・EF Core の手順）。mutation 実証済み。

## 識別子と説明の文字

- MySQL は BMP の外の文字（絵文字など）を断らずに 1 文字ずつ `?` へ置き換えて保存する（サロゲート対は 1 つの `?`）。宣言は `IdentifierLengthLimit.RepresentsSupplementaryCharacters` が false。
  - 識別子は DDL・同期の入口で断る（`MySqlIdentifierLengthLimitIntegrationTests.SupplementaryCharacter_IsReplacedWithQuestionMark`）。
  - 説明は差分が保存する形（`StoredText`）で比べ、計画と DDL が名指しする（`src/QuickER.Provider/CLAUDE.md`「説明の空欄と表せない文字」）。
- 表の名前はファイル名での 251 バイトの上限も持つ（`AcceptsTableName`）。
- 列の追加（`BuildColumnDefinition`）は COMMENT を書かない（表の COMMENT と `MySqlIdentifier.ColumnCommentClause` は説明の空欄の判定 `DescriptionText` を通す）。説明は説明の同期の項目（SetColumnDescription＝ライブの再構成の MODIFY）だけが書く。固定は実 MySQL の行 `realdb-mysql-add-column-writes-description-only-through-selected-item`。

## 同期スクリプト

### 実行時に読んだ値を動的 SQL へ埋める

3 つの面にそれぞれ別の規則が要る。

- 逆引きした制約名 `@fk` は `CONCAT` のバッククォートへ入るので、SQL 側で `` REPLACE(@fk, '`', '``') `` を通す（生成時の `Escape` では届かない。`@pk` は存在判定にしか使わず埋めない）。
- `information_schema` を引くスキーマは操作対象と一致させる（`MySqlIdentifier.SchemaNameOnly` が非 null ならその名前・null なら `DATABASE()`＝`SchemaPredicate`）。`DATABASE()` 固定だと、修飾名 `other.t` の説明・列順の同期がカレント DB の同名テーブルの定義を焼き付ける。
- 実行器 `MySqlSchemaSyncExecutor` はスクリプトの前にセッションの `sql_mode` から `NO_BACKSLASH_ESCAPES` を外す（`EscapeStringLiteral` 全体がバックスラッシュエスケープ前提。外さないと説明の `\` が無言で二重化され、`'` を含む生成列式は構文エラーで部分適用になる）。
- 動的 SQL の名前は `MySqlIdentifier.QuoteForDynamicSql`（`'` に加えて `\` も二重化）を通す。主キーの解除は information_schema の逆引き＋プリペアド文（素の `DROP PRIMARY KEY` は PK が無いとエラー）。
- `@sql` を流す 3 文は `MySqlPreparedStatement.AppendExecute` だけが書く（DDL と共有）。`PREPARE` は文を接続の文字集合へ変換してから読み、表せない文字を黙って `?` に替える。QuickER の接続は UTF-8 で開き、保存した同期スクリプトは先頭の `SET NAMES utf8mb4;` でそろえる（`src/QuickER.Provider/CLAUDE.ddl-names.md`「同期スクリプトのファイルの書き出し（SyncScriptFile）」）。

### ライブの再構成

- 説明・列順の同期と列の変更は、列の定義をカタログから組み直す（`AppendLiveColumnDefinitionLookup`）。
- 「列の不在」と「再構成の失敗」を `@exists`／`@def` の 2 変数で分ける。`@def` の NULL だけで `DO 0` へ倒すと、列順の同期で移動列の 1 本が畳まれても中途半端な列順のまま成功を報告する。
  - 在るのに組めないときは PREPARE が落ちる文を組み立てて必ず失敗させる（`SIGNAL` はプリペアド文で使えない）。
  - 列の不在は、説明・列順の同期では `DO 0`、列の変更では失敗（`AppendModifyColumnStatement` の `missingColumnFails`）。
- 列の変更（`MODIFY`）は型（`typeOverride`）と NULL 許容（`nullableOverride`）だけを図の値へ差し替え、DEFAULT・AUTO_INCREMENT・照合順序と文字集合・ON UPDATE・INVISIBLE・SRID・生成列の式と種別・COMMENT を保つ。
  - 照合順序は新しい型が文字列型のときだけ書く（`IsStringType`。JSON は `COLLATE` を断り、数値型は黙って無視する＝実測）。
  - 保った属性が新しい型に合わないと失敗する（暗黙コミットで前の文は残る）。合わない既定値はエラー 1067 なので、計画が型の種類の変更を警告する。
  - national 系の綴り（`nchar`・`nvarchar`・`national …`）は文字集合 utf8mb3 の指定を兼ねるので、照合順序を持つ列では national の付かない同じ型で書く（`TypeOverrideExpression`。そのまま書くと、utf8mb4 の照合順序と合わず MySQL が文を断る）。照合順序を持たない列（数値など）は図の綴りのまま書く。
  - 生成列は式と種別（`VIRTUAL`／`STORED`）を書き直すので、生成列の型の変更を選べる（式を書かない MODIFY なら `STORED` は普通の列になり、`VIRTUAL` は 3106 で断られる）。
  - 日時の型へ変えるときは、`CURRENT_TIMESTAMP` の既定値と ON UPDATE を新しい型の小数秒の桁で書く（桁が違うと MySQL が断る）。型の表記が文字集合か照合順序を書いていれば、今の照合順序は書き添えない（`SpecifiesCharacterSet`。選択肢の文字列の中は見ない）。
- 列順の同期はネイティブの `ALTER TABLE ... MODIFY ... AFTER`（`SyncPlan.Reorders`／`TableReorderPlan`・最長増加部分列を不動として移動列を最小化）。
- 固定は `MySqlColumnAttributeSyncIntegrationTests` の `AlterColumn_ChangesOnlyTypeAndNullability`／`AlterColumn_MissingColumn_Fails` と実 MySQL の行（`realdb-mysql-generated-column-alter-keeps-expression`・`realdb-mysql-column-type-kind-change-incompatible-default-warns-and-fails`・`realdb-mysql-computed-column-type-change-from-diff-keeps-expression-and-kind`・`realdb-mysql-computed-fk-column-type-change-rebuilds-fk`・`realdb-mysql-alter-column-respelled-type-*`）。mutation 実証済み。

### カタログが正しく返さない定義

`information_schema` は列の定義の一部を別の文字で返す（`SHOW CREATE TABLE` も同じ）。そのまま書き直すと、変えていない定義が壊れる。

- リテラルの既定値：バイト列は最初の 0x00 で切れ、文字列は基本多言語面の外の文字が `?` になる。当たりうる既定値（`MySqlSyncScriptBuilder` の `UnreadableLiteralDefault`）だけを、列から `HEX(DEFAULT(列))` で読み、16 進で書く（文字列には列の文字集合を添える）。表への SELECT の権限が要り、無ければ書き直す文の前で止まる（docs に明記）。
- 式（`DEFAULT_GENERATED` の付く既定値と生成列の式）：UTF-8 の 1 バイトが 1 文字になって返る。文字をバイトへ戻して読み直す（`AppendRestoreExpression`・取込は `MySqlColumnRewriteCheck.RestoreExpression`）。
  - リテラルの既定値には当てない（本当に `Ã©` と書いた既定値を変えてしまう）。
  - 1 バイトに収まらない文字があるか UTF-8 で読めなければ戻せない。スクリプトは定義の全体を NULL にして失敗で止まる。
- enum・set の選択肢：基本多言語面の外の文字が `?` になり、元の文字を読む手段が無い。本当の `?` とも区別できない。
- 戻せない式と `?` を含む選択肢の列は、取込が事実（`SchemaImportResult.ColumnRewriteCheck`）と取込警告（`ColumnDefinitionUnreadable`）で持ち帰り、その定義を書き直す変更（型・説明・列順）を計画が外して名指しする（`src/QuickER.Provider/CLAUDE.sync-selection.md`「除外の周」）。
  - 同じ同期が作る列も数える：表の追加・列の追加・列の変更の文が書く型に、基本多言語面の外の文字の選択肢があれば、その後の説明・列順の書き直しを外す（作る文は流す）。
  - 図に本当の選択肢を書いた型の変更は流す。流した後も、取り込み直した図は `?` を返すので差分が残る（docs に明記）。
  - 読めない列が 1 つも無い DB でも事実を渡す（同じ同期で絵文字の選択肢を足してから説明を書き直す形があるため）。
- 主キーへ入れる NULL 許容の列の NOT NULL 化（計画器が足した文）は、同じ表の `ADD PRIMARY KEY` がその列を含むときは書かない（`MySqlSyncScriptBuilder.SectionsToWrite`）。MySQL は主キーの付与で列を NOT NULL にし、選択肢・式・照合順序・既定値・COMMENT を保つ。
  - 計画の文と知らせは残る（NULL の行があれば、主キーの付与が同じ理由で断られる）。利用者が選んだ NOT NULL 化と型の変更は、今までどおり書くか外す。
  - 壊すと：読めない定義の列の `MODIFY` が断られ、先に外した主キーが消えたまま残る。
  - ガード：期待の行 `realdb-mysql-primary-key-keeps-column-definition-*`・`plan-unreadable-column-new-table-*`・`MySqlSyncScriptBuilderTests.PrimaryKeyNotNull_IsWrittenUnlessAddedKeyCoversColumn`・`SyncPlan/LossMatrix`（規則 L2）。mutation 実証済み。
- 固定は列の変更の総当たりの行（形の名前が `enum-emoji-member`・`varchar-mojibake`・`varchar-expression-unreadable` など。`SyncColumnChangeRows.MySql.cs`）と期待の行 `plan-unreadable-column-*`・`realdb-mysql-unreadable-column-*`。台帳の項目 `m7-ub8`。

### 外部キーと索引

- DDL は暗黙コミットされる（`TransactionalDdl` が偽）。
- 外部キーは子列を先頭に持つ索引を要する（`ForeignKeyRequiresLeadingIndex`）。削除する一意制約・旧主キーの索引に乗る外部キーは外して付け直す（外さないと `DROP INDEX` がエラー 1553）。
- 外部キーの両端の型の変更は拒否される（`AlterColumnRequiresForeignKeyRebuild`）。同じ文字列型の長さだけの違いは許す（許さないと 255 バイトの境界を越える `MODIFY` がエラー 1832）。
- 参照する列の並びは参照先のキーの並びと一致させる（`ReferencedKeyRequiresSameColumnOrder`）。
- 外部キーの削除は、MySQL が外部キーのために作った同じ名前の索引（一意でないもの）が残っていれば続けて片付ける（`MySqlSyncScriptBuilder.AppendDropForeignKeyIndex`）。外すと支えを失う外部キーが無ければ外し、あれば名前だけを付け替えて残す。
  - 支えを失うのは、列の全部が索引の先頭に入り、同じ並びで先頭に持つほかの索引が無い外部キー。この表が子のものと、この表が参照される親のものの両方を見る。
  - 先頭の列だけが同じ外部キーまで数えると、残した索引の名前とぶつかって付け直しがエラー 1061 になる。親の側を見ないと索引の削除がエラー 1553 になる。どちらも外した外部キーが消えたまま残る。
  - 手で作った同じ名前の索引も区別できず外れる（docs に明記）。
  - 同じ子表の外部キーを続けて外すときは、先に外した外部キーの名前の索引を、外部キーを外すセクションの終わりにもう一度確かめる（`MySqlSyncScriptBuilder.AppendSectionEnd`）。
- 主キーの解除は、`AUTO_INCREMENT` の列で始まる別の索引が在れば `AUTO_INCREMENT` を残す（無ければエラー 1075 になるので、同じ `ALTER` で外す）。
- 一意制約を外す文は、先頭の列を同じ計画が消し（`DropUniqueConstraintStep.LeadingColumnDropped`）、その列の `AUTO_INCREMENT` を支える別の索引が DB に無いときだけ、同じ `ALTER` で `AUTO_INCREMENT` も外す。
  - 列が残るときは外さない（図が持たない採番が黙って消える）。残る列の最後の支えの削除は差分に出ない（`src/QuickER.Provider/CLAUDE.sync-keys.md`「一意制約の差分」）。
  - ガード：`MySqlSyncScriptBuilderTests.DropUniqueConstraint_RemovesAutoIncrementOnlyWithLeadingColumn`・期待の行 `realdb-mysql-auto-increment-support-column-dropped`・`realdb-mysql-auto-increment-support-column-dropped-under-wide-unique`。
- 参照先の表の名前に修飾が無いと、MySQL は接続先の DB でなく子の表の DB から探す。子の表だけが修飾された組は、DDL・同期とも、実行時の `DATABASE()` を親に付ける動的 SQL で流す（`MySqlForeignKeyStatement`）。ほかの組は 1 文の `ALTER TABLE` のまま。
  - 付けないと、別の DB に同じ名前の表が在ればその表を黙って参照する。DB を選んでいない接続では必ず失敗させる。
- 固定はほかに、実 MySQL の行 `realdb-mysql-support-index-*`・`realdb-mysql-pk-move-auto-increment-under-*`（台帳の項目 `m7-su1`）と `realdb-mysql-other-database-*`・DDL の表の行 `ddl-fk-only-child-schema-qualified-mysql`・`ddl-fk-other-schema-qualified-pairs-stay-plain-mysql`（台帳の項目 `m7-ub7`）。
- 固定は `MySqlSyncScriptBuilderTests`（`DropForeignKey_RechecksLeftoverIndexAfterLaterDropOnSameTable` ほか）と実 MySQL の行（`realdb-mysql-fk-two-on-same-columns-reorder-referenced-pk-rebuilds-both`・`realdb-mysql-fk-drop-keeps-index-used-by-other-fk`・`realdb-mysql-uq-drop-supporting-fk-keeps-fk`・`realdb-mysql-fk-string-length-change-one-end-keeps-fk`）。mutation 実証済み。

### 外部キーの検査（foreign_key_checks）

- サーバーかセッションで検査を切った（0）MySQL は、ほかの DB の外部キーが参照する表の削除と、参照される列の型の変更を断らずに通し、その外部キーを壊れたまま残す（MySQL 8.4 と 8.0 の実測）。計画は図に入らない外部キーを見ないので、スクリプトが次の文の間だけ検査を入れ、DB に断らせる（`MySqlSyncScriptBuilder.AppendWithForeignKeyChecks`）。
  - 表の削除：必ず入れる。カタログを条件にしないのは、子の表への権限が無い利用者には外部キーの行が見えず、見えなくても断らせるため。
  - 列の型の変更：ほかの DB の外部キーがその列を参照しているときだけ入れる（`TABLE_SCHEMA <> DATABASE()`）。いつも入れると、親の表が無い外部キーを持つ表や、ほかの DB を参照する側の列の、今は通る変更まで断る。権限が無くて外部キーが見えないと守れない（残余）。
  - 型が同じ列の変更（NULL の可否だけ）・説明・列順は、外部キーを壊さないので囲まない。図の型が前と同じか分からないとき（`AlterColumnStep.OldColumn` が無い）は囲む側に倒す。
- 前の値は変数へ控え、文の後でその値へ戻す。`DEFAULT` では戻さない（MySQL はこの変数の `DEFAULT` を、サーバーの値の逆で入れる＝実測）。囲みは重ねない（同じ変数を内側が上書きし、1 のまま残る）。
- 断られると、その接続の検査は 1 のまま残る。QuickER の「元に戻す」は新しい接続で流すので引き継がない。保存した SQL を外のツールの同じ接続で続けて流すときは残る（docs に明記）。
- 検査の値で答えが変わるほかの文は囲まない：外部キーの追加は、親の無い行があっても今は通り、入れると 1452 で断る（新しい断りが増える）。主キー・一意制約・索引・列の削除は、検査を切っていても断るか通るかが同じ（実測）。
- 壊すと：囲まないと、ほかの DB の外部キーが知らされずに壊れる。控えた値へ戻さないと、検査を切って使っている DB で、後ろの外部キーの付け直しが断られる。
- ガード：期待の行 `realdb-mysql-foreign-key-checks-*`（実 MySQL。断られる形・通り続ける形・権限の無い利用者・検査の値が元へ戻ること・戻す SQL が値を引き継がないこと）。mutation 実証済み。

### 型を広げる変更と足す列

- どの値も入ると言い切る型の変更は `MySqlTypeWidening.Widens`（計画の扱いは `src/QuickER.Provider/CLAUDE.sync-keys.md`「型を広げると言い切る証明」）。符号の有無・`enum` と `set` の選択肢の削除・文字集合を変えうる指定・知らない語の付いた型は言い切らない。
- `date`・`datetime`・`timestamp` の型の変更は、桁を増やすだけでも言い切らない（0000-00-00 の行があると 1292）。
- 行のある表へ足した既定値の無い NOT NULL の列は、型で割れる（`MySqlTypeWidening.FillOfAddedNotNullColumn`）：`date`・`datetime`・空間の型は断られ、`timestamp` は 0000-00-00 00:00:00 で埋まり、ほかは暗黙の既定値で埋まる。
- 固定は列の変更の総当たりの行（`SyncColumnChangeRows.Boundaries.cs`）と期待の行 `plan-filled-timestamp-*`。

### 長さの上限と行の写し直し

- MySQL が、行の値か列の長さで文を断る 2 つの形。計画は前もって言わず、外す制約だけを知らせる（`src/QuickER.Provider/CLAUDE.sync-keys.md`「既存の行で断られうる文」）。
- 長さの上限：索引のキーは列の合計 3,072 バイト（1071）・1 行は列の合計 65,535 バイト（1118）。行が無い表でも断られる（MySQL 8.4 と 8.0 の実測）。
  - 1 行の上限と 1 文字の最大のバイト数（4）は `MySqlTypeCatalog` の定数が持ち、型カタログの上限（varbinary 65,532・varchar 16,383）もそこから求める。
- 行の写し直し：日付の列（`date`・`datetime`・`timestamp`）に使えない値 0000-00-00 がある表では、その場で済まない列の変更・外部キーの追加（子の表だけ）・主キーの解除が断られる（1292）。主キーと一意制約の追加・一意制約の削除は通る（MySQL 8.4 と 8.0 の実測）。
- 壊すと：断られた文より前で外した外部キー・主キーが、知らされずに消えたまま残る。
- ガード：期待の行 `plan-index-key-*`・`plan-copied-dates-*`（計画の段と実 MySQL の段）。

### SET DEFAULT

- InnoDB は `SET DEFAULT` を宣言として保存するが効かせない（親を消すと外部キーエラー＝`NO ACTION` と同じ・実 MySQL で確認）。
- DDL・同期は `MySqlReferentialAction` で句を省いて注意コメントを出し、比較は ON DELETE・ON UPDATE とも `NO ACTION` へ畳む（`SupportsSetDefaultAction` が偽）。
- 固定は `DialectDdlTableTests` の行 `ddl-fk-set-default-omitted-with-note-mysql`・`ddl-fk-set-default-omitted-mysql-ra-tables`（DDL の句の省略と注意コメント）と実 MySQL の行 `realdb-mysql-set-default-is-omitted-and-leaves-no-fk-diff`（同じ SET DEFAULT の外部キーを持つ図の DDL を適用して作る）。
