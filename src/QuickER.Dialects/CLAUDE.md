# QuickER.Dialects

方言の宣言（`DialectNames`・`IdentifierLengthLimits`・MySQL のファイル名の符号化・`UnsupportedDefinitionKind` と `DialectDeclarations` と `UnsupportedTreatments`・`SchemaQualifiedName`・`CreateTableUniqueConstraints`・型の名前に使える語 `TypeNameWords`・双方向同期の補助の物の名前の前置き `SyncAuxiliaryNames`・どの方言でも使える名前かの判定 `PortableNameLimits`）。依存ゼロ・net10.0。Model と Mcp が参照し、他は推移的に見る。
方言ごとの違いはここと各プロバイダの能力宣言だけが持ち、宣言は既定値を持たない。

## 宣言は既定値を持たない

- `SyncDialectCapabilities` の全プロパティは `required` で初期化子を持たない。5 方言のプロバイダが全プロパティを明示する。`SchemaDiffService.Compute` の capabilities も必須で、null の経路を持たない。テストは `TestDialectCapabilities.Neutral` が旧既定値を明示で再現する。
- 既定値を足すと、能力を足したときに書き忘れた方言が旧来の値で黙って動く。
- ガード：`SyncDialectCapabilitiesNoDefaultsTests`（RequiredMemberAttribute）・`SourceRuleTests` の規則 `sync-capabilities-initializers`（構文木の初期化子）・`rule:sync-capabilities-initializers`・`rule:dialect-name-literals`。

## 方言名の引き当て

- `IdentifierLengthLimits.ForDbms` は知らない方言名を `ArgumentException` で断る。
- 図から取った方言名（手で編集した図は知らない名前を持ち得る）は `ForDiagramTarget`（知らない名前なら上限を検査しない）を通す。GUI は図を開くとき方言をプロバイダへ解決し直すので、プロバイダ名で `ForDbms` を引く。
- ガード：`IdentifierLengthLimitTests`・`DocumentErDiagramUnknownTargetDbmsTests`・`UnknownTargetDbmsTests`。
- `CreateTableUniqueConstraints.DropsDuplicateColumnLists`（表を作る文が、主キーか先に書いた一意制約と同じ列の並びの一意制約を黙って捨てるか）も 5 方言を明示し、知らない方言名を `ArgumentException` で断る。値は docs の方言の表 `sync-capabilities` の行と `DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations` が照合し、使い方は `src/QuickER.Provider/CLAUDE.md`「一意制約の照合キーと付け直し」。

## 方言名の文字列リテラル

- 方言名と大文字小文字を無視して完全に一致する文字列リテラルは、`src/` の `QuickER.Dialects` の外では、理由つきの既知の一覧（ファイル・値・件数）にあるものだけ。
- 方言名で分岐する出現は、方言の宣言へ置き換えたら一覧から消す。
- ガード：`SourceRuleTests` の規則 `dialect-name-literals`（部分一致は拾わない。件数まで厳密に照合する）。

## 図で表せない定義の種類

図で表せない定義の種類（`UnsupportedDefinitionKind`）× 5 方言の宣言（あり得るか・検出するか・同期が落とすか・検出しない理由＝`DialectDeclarations`）と、種類 × 機能 8 つ × 方言の扱い（`UnsupportedTreatments`）は、このプロジェクトのデータ。

- `UnsupportedDefinitionExhaustiveTests`：全セル・機能ごとに許される値・宣言の組み合わせの決まりを見て、欠けを止める。
- `UnsupportedCoverageTests`：「検出する」セルと「なし」以外の扱いのマスを、固定するテストの名前か未実装の一覧のどちらか一方に結び付ける（名前の実在は `tests/` を構文木で照合）。実装との食い違いを止める。
  - 登録の形は「`{クラス名}.{メソッド名}`」と、表の行の「`{表のクラス名}:{行の Id}`」の 2 つ（例：`SyncPlanExpectationRows:realdb-…`・`CodegenCases:diag-…`）。行の Id は、表のクラスの宣言の中で呼び出しかオブジェクトの生成の第 1 引数の文字列にあれば実在とみなす（末尾の `*` は前方一致）。契約の正本は `UnsupportedCoverage` の XmlDoc。
  - テストを表の行へ移して元のメソッドを消すときは、登録を行の形へ書き換える。
- `CapabilityTreatmentParityTests`：能力の値と扱いのマスの一致。
- `SchemaImportWarningKindMapTests`：取込警告の種別と種類の写像。取込で告知する種類には警告の種別があること、まとめて告げる種別（`IsAggregated`）と扱いの表の「外す＋まとめて告知」が一致すること。
- 未実装の一覧（`PendingDetections`・`PendingTreatments`・`CapabilityTreatmentParityTests.Pending`）は空のまま保つ。検出しない理由の null は型が止める。
- mutation 実証済み。
- docs の方言の表との照合は `tests/QuickER.Tests/Docs/CLAUDE.md`「docs の方言の表」。

## 識別子の長さの上限

- 上限の正本は `IdentifierLengthLimits`（方言名の表。実 DB で確かめた値）。各方言の識別子クラスの `Limit` と `SyncDialectCapabilities.IdentifierLengthLimit` はそれを指すだけ。
- `IdentifierLengthLimit` は Unit / Max / TableFileNameMax（MySQL の表の名前のファイル名での 251 バイト）/ `RepresentsSupplementaryCharacters` を持ち、`Fit` / `Accepts` / `AcceptsTableName` / `DescribeViolation` / `CanRepresent` / `StoredText` を提供する。
- `RepresentsSupplementaryCharacters` は MySQL だけ false。MySQL は識別子・説明の BMP の外の文字を断らずに黙って `?` へ置き換えて保存する（実測：サロゲート対は 1 つの `?`、対になっていないサロゲートはクライアントが U+FFFD にする。規則の正本は `IdentifierLengthLimit.StoredText`）。方言名で分岐せず、この宣言で扱う。
- `AcceptsBlankNames`（既定値なし）は、空の名前の表と列を作れるか（SQLite だけ true）。`Accepts`・`DescribeViolation` は空を見ず、断るのは DDL・同期の入口（`src/QuickER.Provider/CLAUDE.ddl-names.md`「利用者が付けた名前の上限」）。
- 既定の制約名を上限に収める経路（省略できない引数・図の対象 DBMS か DDL・同期の方言か）は `src/QuickER.Model/CLAUDE.md`「識別子の長さの上限」。
- 利用者が付けた名前は縮めずに、DDL・同期の入口（`SqlNameText.Validate`）が上限と表せない文字を名指しして断る。ガードは `src/QuickER.Provider/CLAUDE.md`「利用者が付けた名前の上限」を参照する。
- 手で入力した名前は、図の対象 DBMS に依らず全部の方言の上限で断る（次の節）。対象 DBMS の切替の確認は、切替先の `DescribeViolation` で取り込んだ名前を並べる（`src/QuickER.Gui/ViewModels/CLAUDE.md`「方言切替の確認」）。

## どの方言でも使える名前（PortableNameLimits）

名前の入力の判定（`src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`）が使う、対象 DBMS に依らない判定。上限の値を写さず、`DialectNames.All` の宣言の全部に照らす（方言を足せば、その上限も入る）。

- 長さは、全部の方言の上限の最小値を UTF-8 のバイト数で測るのと同じになる（`MaxUtf8Bytes`。上限の単位のどれで測っても、長さは UTF-8 のバイト数を超えない）。表の名前はスキーマと表の部分を別々に測る。
- DDL・同期の入口は、その方言の上限だけを見る。取り込んだ名前は、ほかの方言の上限を超えていてもよい。
- ガード：`FixedNameInputTests.Scene_MatchesExpectation` の行 `length-within`・`length-over`・`table-file-name`・`unsupported-character`。

## スキーマ修飾名の分け方（SchemaQualifiedName）

図のテーブル名を最初の `.` でスキーマと表に分ける規則は `SchemaQualifiedName` だけが持つ（`Split` / `TrySplit` / `IsQualified`）。2 つ目以降の `.` は表の名前の一部。前後が空でもそのまま。

- 呼び出すのは、5 方言の識別子クラス・SQL Server の説明の既定スキーマの判定・同期の計画・修飾名の注記・識別子の長さの判定・生成コードの同期 SQL・EF Core の Fluent 構成。
- 別々の規則（`Split('.', 2)` と `LastIndexOf` など）で分けると、`a.b.c` のような名前で DDL と CRUD が別々の表を指す。
- EF Core の Fluent 構成は、生成モデルの側で分けて `ToTable("表", "スキーマ")` を出す。EF Core の `ToTable(name)` は名前を分けないので、分けずに渡すと EF Core だけが既定のスキーマの `[sales.Orders]` を指す。テンプレートは分けた値を受け取るだけで、分け方の写しを持たない。スキーマの無い表の出力は不変。
- 生成ランタイムの `EntitySaveMetadata.QuoteTableName` は Dialects を参照できないので写しを持つ。一致は `DialectIdentifierTableTests` の行 `runtime-quote-*` が固定する。分けるだけの `EntitySaveMetadata.SplitTableName`（SQLite の Stream アクセサが `SqliteBlob` へ DB と表を分けて渡す）も同じ写しを通し、2 つ目の写しを作らない。
- SQLite の外部キーの句（`REFERENCES`）は表名にスキーマを書けないので、親の表名は `SqliteIdentifier.QuoteReferencedTable`（子と親の DB 名をこの分け方で取る）が決める（`src/QuickER.Provider.Sqlite/CLAUDE.md`「スキーマをまたぐ外部キー」）。
- ガード：`SourceRuleTests` の規則 `schema-qualified-name-dot-splits`（Dialects・Model・Provider*・CodeGen.CSharp の .cs〔.g.cs を除く〕で、第 1 引数が `.` の `Split` / `IndexOf` / `LastIndexOf` / `Contains` を構文木で数え、理由つきの既知の一覧と厳密に一致させる）・`DialectIdentifierTableTests` の行 `split-*`（規則の表）と `runtime-quote-*`（SQL Server・SQLite の生成ランタイムの引用が方言の識別子クラスと同じ値になること。多ドット・空の部分・終端の引用符を含む名前）・`EfCoreSchemaQualifiedTableTests`（生成テキスト・両引数のエスケープ・SQL Server プロバイダの `ToQueryString`）・実 SQL Server の `CrudParitySchemaQualifiedTableRuntimeTests`（EF Core 版と QuickER 版 Repository が同じ `[sales].[orders]` を読み書きする）・`DialectDdlTableTests` の行 `sync-rebuild-schema-qualified-table-stays-in-its-schema`（SQLite の再構築の一時表の CREATE・移送・DROP・RENAME が同じ表を指す）・`rule:schema-qualified-name-dot-splits`・`Dialect/Identifiers`・`Dialect/DdlText`。mutation 実証済み。

## 制約名の大文字小文字（ConstraintNameCasing）

DB が大文字小文字だけの違う 2 つの制約名を別の名前として持てるかは、方言名で引く宣言 `ConstraintNameCasing.DistinguishesCase` だけが持つ（既定値なし。PostgreSQL・Oracle は真、SQL Server・MySQL は偽。制約名を保存しない SQLite は偽と書くが、判定に届かない）。

- 読むのは制約名が重なるかの判定だけ：同期の `SyncDialectCapabilities.ConstraintNamesCollide`（宣言 `ConstraintNamesDistinguishCase` がこの値を引く）と、DDL の入口の `SqlNameDuplicates.ValidateConstraintNames`（方言名を省略できない引数で受ける）。比べる式は Model の `ConstraintNames.AreSame` の 1 か所。
- 図の中の名前の同一性・図の制約と DB の制約を組にする判定・名前の入力の判定（`NameInputRules`）は読まない（方言に依らず `SchemaNames`）。
- 壊すと：区別する方言を偽にすると、DB が受ける制約の追加と表の追加を偽の重なりで外し、DDL は通る図を断る。区別しない方言を真にすると、同期と DDL が途中で名前の重なりで断られる。
- 限界：SQL Server は DB の照合順序で決まる。区別する照合順序の DB では、受ける組も重なるとみなす（保守側）。
- ガード：期待の行 `plan-constraint-name-casing-*`（計画の段は 5 方言の能力・実 DB の段は 5 方言）・`DialectDdlTableTests`（行 `ddl-default-primary-key-name-differing-only-in-case-is-rejected-where-case-is-ignored`・`ddl-constraint-name-collision-differing-only-in-case*`）・`DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations`。

## 既定のスキーマの名前（DefaultTableSchemas）

名前にスキーマを書いていない表が属する既定のスキーマの名前は、方言名で引く宣言 `DefaultTableSchemas` だけが持つ（SQL Server は `dbo`・PostgreSQL は `public`・ほかは null。既定値なしで、知らない方言名は `ArgumentException`）。

- null は、既定のスキーマの名前を図が持たない方言（MySQL＝接続のデータベース・Oracle＝接続のユーザー・SQLite）。この方言は図のスキーマの名前（`ErDiagram.TableSchema`）も使わない。
- 図の値は、対象 DBMS を切り替えても残る。書き出す側は図の値をそのまま使わず、`Resolve(方言, 図の値)` を通す。
- 図に `dbo`・`public` と書いた値は、空とは別の値として扱う（空へそろえない。DDL はスキーマを書き、差分は外の表を削除の候補に出さない）。
- 図の値の使い方は `src/QuickER.Provider/CLAUDE.sync-diff.md`「図のスキーマの名前」。
- 壊すと：綴りを写した所だけが図の値を読まず、既定のスキーマの同じ名前の表を読み書きする。`Resolve` を通さないと、SQL Server から切り替えた図の値を Oracle・MySQL・SQLite の SQL に書く。
- ガード：`SourceRuleTests` の規則 `table-schema-default-name-literals`（綴りの写し）・`table-schema-diagram-readers`（図の値を読む所の宣言）・`DialectDdlTableTests`（行 `ddl-table-schema-*`）。

## 型の名前に使える語（TypeNameWords）

型の書き方の方言の違いは、方言名で引く宣言 `TypeNameWords` だけが持つ（既定値なし。知らない方言名は `ArgumentException`）。

- `AcceptsAnyWords`：任意の 2 語以上の型を書けるか。SQLite だけ真（宣言型が自由な文字列）。
- `NonTypeFirstWords`：表の作成・列の追加・列の変更のどれかの文で、1 語目に来ても型の名前として読まれない語。Oracle だけが持つ。
- `AcceptsSchemaQualifiedName`：スキーマで修飾した型の名前（`sales.status`）を書けるか。PostgreSQL だけ真（カタログが、接続の探すスキーマに無い利用者定義の型をこの形で返す。ほかの 4 方言の取込は型のスキーマを持ち帰らない）。
- 4 方言に共通の名前と後ろの語の並びは、判定の側（`SqlTypeText`）が持つ。書き方の全体は `src/QuickER.Provider/CLAUDE.type-notation.md`「SqlTypeText の安全パターン」。
- 壊すと：SQLite を偽にすると、SQLite の取込が持ち帰る 2 語以上の型の列 1 つで図全体の DDL・同期が止まる。ほかの方言を真にすると、その方言の型の書き方に無い語の並びを SQL へ書く。PostgreSQL の修飾を偽にすると、別のスキーマの型の列 1 つで図全体の DDL・同期が止まる。
- ガード：`DialectTypeTableTests.TypeNameWords_MatchTable`・安全性の行 `safe-unlisted-*`・`safe-first-word-*`・`safe-qualified-*`。

## 双方向同期の補助の物の名前（SyncAuxiliaryNames）

生成コードの双方向同期が端末の DB に作る物（表・索引・トリガー）の名前の前置き `quicker_sync_` の正本は `SyncAuxiliaryNames.Prefix`。判定は `SyncAuxiliaryNames.IsAuxiliary`（ASCII の大文字小文字を無視する前方一致＝SQLite の名前の規則）。

- 読むのは SQLite の取込（前置きで始まる表を告知せずに外す。`src/QuickER.Provider.Sqlite/CLAUDE.md`「表の判別と PRAGMA」）と、SQLite の作り直しの一時の名前（下の項目）だけ。ほかの 4 方言の取込・差分・計画・実行器は読まない。
- SQLite の作り直しの一時の表の名前は `SyncAuxiliaryNames.RebuildTable`（`quicker_sync_rebuild_{表}`・前置き `SyncAuxiliaryNames.RebuildTablePrefix`・判定 `SyncAuxiliaryNames.IsRebuildTable`）で、同期スクリプトの作り直しと計画の段の写し（`SqliteLiveDependentCheck`）が共有する。補助の物の前置きで始まるので取込は告知せずに外し、利用者の表とぶつからない。作り直しは作る前にその 1 つの名前を `DROP TABLE IF EXISTS` で消す（`src/QuickER.Provider.Sqlite/CLAUDE.md`「再構築の同期スクリプト」）ので、双方向同期の補助の物の名前は作り直しの前置きで始めない（始めると、その名前の表を作り直す同期が補助の物を消す）。テンプレートの前置きで始まる語に作り直しの前置きで始まるものが無いことは規則 `sync-auxiliary-names-not-rebuild-prefix` が固定する。
- 生成テンプレート（`_10_Sync.scriban`）は依存ゼロのランタイムへ出すので、このアセンブリを参照できず名前を直書きで持つ。テンプレートが作る名前（`CREATE TABLE`・`CREATE [UNIQUE] INDEX`・`CREATE TRIGGER` の直後の名前）が前置きで始まることはソースの規則が 2 本で固定する（表・索引は `sync-auxiliary-names-in-template`、トリガーは `sync-auxiliary-trigger-names-in-template`。読めた `CREATE` の数の下限は規則ごとに持つので、種類ごとに分けてある）。前置きで始まらない物を作ると、スキーマ同期がそれを図に無い表として削除の差分に出し、全部を選んだ同期が消す。
- 前置きの文字列リテラルを QuickER.Provider* に写さない（写すと、前置きを変えたときに取込の判定だけが古い前置きのまま残る）。
- ガード：`SourceRuleTests` の規則 `sync-auxiliary-names-in-template`（テンプレートの CREATE TABLE・CREATE INDEX の名前。CREATE TABLE を 3 つ以上読めていること）・`sync-auxiliary-trigger-names-in-template`（テンプレートの CREATE TRIGGER の名前。1 つ以上読めていること）・`sync-auxiliary-name-prefix-copies`（Provider と 5 方言の .cs〔.g.cs を除く〕の文字列リテラルと補間の文字の部分。コメントは数えない）・`sync-auxiliary-names-not-rebuild-prefix`（テンプレートの前置きで始まる語。30 語以上読めていること）。mutation 実証済み（前置きを変えると規則 `sync-auxiliary-names-in-template` が赤、Provider に前置きのリテラルを足すと規則 `sync-auxiliary-name-prefix-copies` が赤、テンプレートの `quicker_sync_stored_keys` を `quicker_sync_rebuild_keys` にすると規則 `sync-auxiliary-names-not-rebuild-prefix` だけが赤）。
