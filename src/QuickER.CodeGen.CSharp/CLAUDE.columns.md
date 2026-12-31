# QuickER.CodeGen.CSharp の詳細：列の型と DB が値を作る列

索引は `src/QuickER.CodeGen.CSharp/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## EF Core に教える列の型

- 生成 DbContext は、EF Core のプロバイダがプロパティの型の既定の対応では書けない列にだけ `HasColumnType` を出す。値は `CSharpTypeInfo.EfCoreColumnType` で、方言の型マッパーが固定の綴りで決める（生成器は方言を知らず、値を `EscapeNameForCSharpString` に通して出すだけ）
  - 今入れるのは PostgreSQL と SQL Server のマッパー
    - PostgreSQL：`date`・`timestamp`（→ `timestamp without time zone`）・`time`・`timetz`（→ `time with time zone`）・`json`・`jsonb`・`xml`・`money` と、その配列（要素の値＋`[]`）。教えないと Npgsql の EF Core のプロバイダが `DateTime` を timestamptz・`string` を text・`decimal` を numeric・`TimeSpan` を interval で送り、書き込みか `money` の列の条件を断られるか、`time` の列の範囲の外の値の日の部分を黙って落として保存する（`src/QuickER.Provider.PostgreSql/CLAUDE.md`「型マッパー」）
    - SQL Server：`money`・`smallmoney`・`datetime`・`smalldatetime`。money・smallmoney は、教えないと EF Core が既定の `decimal(18,2)` で書き、小数を 2 桁へ丸める。datetime・smalldatetime は、教えないと EF Core が datetime2 で送り、サーバーの変換が SqlClient と食い違う（smalldatetime の 29.999 秒を切り下げ・datetime の範囲の外へ丸まる値を 23:59:59.997 で保存）（`src/QuickER.Provider.SqlServer/CLAUDE.md`「型マッパーの EF Core に教える列の型」）
  - 既定の対応で書ける列には入れない。全列に図の型表記を出すと、可搬図の出力が方言ごとに割れ、代替の string の列（geometry など）はプロバイダに対応が無くモデルの組み立てで落ちる
  - 図の型表記をそのまま出さない（生成コードへ利用者の文字列を流さない）
- テンプレートは Fluent の鎖の `HasColumnName` の直後に出す（`_08_EfCore.scriban`）。DbContext の XmlDoc も「既定の対応で書けない列にだけ宣言する」と書く
- 実 DB の EF Core の手順（`DialectTypeRealDbRows`）は、マッパーの同じ値を `HasColumnType` で当てたモデルで読み書きする。テンプレートが同じ値を出すことは生成の行が見る（手順と生成物の間を繋ぐ）
- ガード：`CodegenCaseTests` の行 `model-efcore-column-type-postgresql` / `model-efcore-column-type-postgresql-vo`（PostgreSQL の図の列ごとの構成した列の型と、教えない列は構成なし）/ `model-efcore-column-type-mysql-none`・`DialectTypeTableTests`（マッパーの行の `efcol`）・`PostgreSqlDialectTypeRealDbTests`・`SqlServerDialectTypeRealDbTests`（EF Core の手順）・`CodegenCaseTests` の行 `code-portable-fixture-identical-across-postgresql-mysql-oracle`（可搬図は方言に依らず同じ）・`CodegenConfig/Cases`・`Dialect/Types`・`GeneratedRuntime/ParityValuesSqlServer`（datetime・smalldatetime の丸めと範囲の外を EF Core 版の 5 つの書く経路で docs の写しと比べる）・`Dsl/PostgreSql`（money の列）・`CodegenConfig/Cases`。mutation 実証済み（マッパーの値を外すと型の表・生成の行・実 DB が赤、テンプレートの出力を消すと生成の行が赤）

## 値によっては読めない列の知らせ

- PostgreSQL の `interval` と配列の列は、値によっては生成した C# の型で読めず、例外になる。C# の型は変えずに、生成の診断で列を名指しする（`CSharpCodeGenerationService.AddUnreadableValueDiagnostics`。オプションに依らない）
  - 年と月だけの `interval`（0 でない値はどれも読めず、書いた値はエラーなしに 0 になる）と、2 次元以上と宣言した配列は Warning。ほかの `interval` と配列は Info（ほとんどの値は読めるが、DB は月のある値も 2 次元の値も断らない）
  - NULL の要素で読めなくなるのは、要素が C# の値型の配列だけ。文字列とバイト列の配列は読み書きできる
- 判定は型マッパーが `CSharpTypeInfo` へ入れる印（`IntervalMonthPart`・`IsMultiDimensionalArray`）だけを読み、型の表記を CodeGen.CSharp で解釈しない（DB 非依存）
- ガード：`CodegenCaseTests` の行 `diag-postgresql-unreadable-values-named-by-spelling`・`diag-postgresql-unreadable-values-named-entities-only`・`diag-postgresql-unreadable-values-named-with-editmodels-vo`・`diag-postgresql-readable-values-not-reported`。読めない値そのものは実 PG の行（`PostgreSqlDialectTypeRealDbTests`）が受け入れた制限として持つ

## DB が値を作る列の書き込み除外

DB が値を生成する列は、生成 Entity にマーカー属性を刻み、`EntitySaveMetadata` が QuickER 版 Repository の INSERT / BulkInsert / UPDATE から外す。SELECT では読む。
`EntitySaveMetadata` の振る舞いは `src/QuickER.Runtime/CLAUDE.md` を見る。

マーカーは 3 種類あり、**互いに共用しない**。

| 種類 | マーカー | 正本 | 方言によるゲート |
| --- | --- | --- | --- |
| 行バージョン（rowversion / timestamp） | `[StoreGeneratedColumn]` | `CSharpTypeInfo.IsRowVersion` | あり（`dialect_assigns_store_generated`） |
| 計算列・生成列 | `[ComputedColumn]` | `Column.IsComputed` | なし |
| DB が値を拒む採番列 | `[IdentityColumn]` | `Column.IsIdentity` | なし |

### 行バージョン列（store-generated）

- `EntitySaveMetadata` 側では `InsertProperties`（全列−store-generated）と `NonKeyProperties` から外す。SELECT 側の `SelectProperties` / `AllProperties` は変えない
- 属性の付与はオプションに依らず無条件。属性定義は `[UnboundedBinaryColumn]` と同型の emit ゲートで常時出力する（固定 infra が参照するため）
- 除外は「その方言の DB が値を採番するか」の能力フラグ `dialect_assigns_store_generated` と `repositories` が両方立つときだけ
  - 採番するのは SQL Server だけ。他方言のエンジンでは通常列として書き込み対象にする
  - フラグの正本は `RepositoryDialectVariables.AssignsStoreGenerated`
  - 方言を持たないスコープ（InMemory / EF Core の固定部。`repository_dialect` は単に `RepositoryDialects[0]`）では意味を持たない。参照箇所は必ず `repositories` と併せて判定する
- `RowVersionProperty` の XmlDoc は `repositories && 能力`／`repositories`／`in_memory`／EF Core の 4 アームで、`StoreGeneratedCapabilityGenerationTests` が固定する
  - SQL Server の DB が採番するため、明示挿入は実行時エラーになる（`Cannot insert an explicit value into a timestamp column.`）。除外はこれを防ぐ
  - EF Core は Fluent の `IsRowVersion()` が既に store-generated として扱うため非適用。InMemory は SQL を使わず無関係
- SQLite 単独生成では図の `timestamp` が日時に解決され、属性なしの通常列になる。意味が変わるのは、マルチターゲットで属性付き Entity を SQLite エンジンが扱うケースだけ

### 計算列・生成列

- 正本は `Column.IsComputed`（意味モデル。式は載らない。取込警告 `ComputedColumnExpressionLost` が式の喪失を告げる）
- `EntitySaveMetadata.Build` が INSERT / BulkInsert / UPDATE から方言に依らず無条件で外す。計算列であることは列自身の事実で、方言能力ではないため `dialect_assigns_store_generated` のゲートを掛けない
- `[StoreGeneratedColumn]` と共用しない。版の解決（`RowVersionProperty`）が「その属性の先頭 1 本＝版」を前提にしており、共用すると楽観排他・同期の全経路が計算列を版と誤認する
- 取込の判定は各プロバイダの責務。詳細は `src/QuickER.Provider/CLAUDE.md`「計算列と生成列」（方言ごとの判定は各方言の CLAUDE.md の「取込」）
  - 要点：SQL Server は `sys.computed_columns`、MySQL は `GENERATION_EXPRESSION` が空でないこと（`EXTRA` の部分一致は式の既定値の `DEFAULT_GENERATED` を誤検出し、完全一致は `VIRTUAL GENERATED INVISIBLE` を取りこぼす）、PostgreSQL は `attgenerated <> ''`、Oracle は `user_tab_cols` を `user_generated = 'YES'` で絞り `virtual_column='YES'` を計算列とする（式の `data_default` は LONG 型で `InitialLONGFetchSize = -1` が必須）、SQLite は `PRAGMA table_xinfo`（`table_info` は生成列を返さない）
- DDL・同期（AddTable / AddColumn / SQLite 再構築）は列定義行の直前に英語の注意コメントを出す
  - 正本は `ComputedColumnComment`。列名は `SqlComment.Sanitize` を通す。`IsComputed` の無い図は出力がバイト不変
- 実装先ごとの扱い
  - EF Core は Fluent へ `ValueGeneratedOnAddOrUpdate()`。式が無いので `HasComputedColumnSql` は出せない
  - InMemory は通常列のまま（式を評価できない）
  - EditModel / Mapper は rowversion と同じ「必須にしない＋入力があるときだけ代入」
- 計算列が除外した無制限バイナリ列のとき：読む口（`Read{列}Async`・`GET`）だけを生成し、同期の記述子が運ぶ列の一覧に載せない。同期の SELECT からは除外列と同じく外す
  - 運ぶ列に載せると、計算列へ書く文を DB が断り、`IncludeUnboundedBinary` の送信が毎回止まる。書き込みの口を残すと、インメモリだけが計算列へ書ける
  - 実行時に「書ける除外列か」を聞く所（直接の更新の検査・フックの `WriteBinaryColumnAsync`・HTTP のサーバーの検査）は、`UnboundedBinaryColumns.WritableFor` の 1 か所から引く。割れると、`WithUnboundedBinary` で読んだ行の更新をクライアントは通してサーバーが 400 で断る
  - ガード：`ColumnRoleTests`（口の有無・運ぶ列・取得の文）・`BackendParityRuntimeTests` の `blob-computed-*`・`SyncSupportAdoSqlServerComputedBinaryRuntimeTests`
- 主キーが計算列の図は生成時エラー。生成時 Info 診断が除外列を名指しする
- C# リバースは `[ComputedColumn]` で往復する。DBML / Mermaid / Excel は運ばない（DBML / Mermaid は出力時に欠落告知、Excel のマージ取込は一致した列の指定を現在図から引き継ぐ）
- GUI は `ColumnViewModel` のパススルーのみ（編集 UI なし）。図ファイルは v1 のまま。マルチターゲットの SQLite ミラーへは同期でも値が運ばれない（docs の既知の割り切り）
- ガード：`CodegenCaseTests` の行 `code-computed-column-*`・`CodegenCaseTests` の行 `model-computed-column-*`・`CodegenCaseTests` の行 `exec-computed-column-*`・`DialectDdlTableTests`（行 `ddl-computed-column-*`・`sync-*-computed-column-*`）・`ComputedColumn{AdoSqlite,AdoSqlServer}RuntimeTests`・5 方言の `*ImportFidelityIntegrationTests`・`DocumentFormatTests`（行 `*-is-computed-*`・`roundtrip-computed-column-flag-preserved`）・`Dialect/DdlText`。mutation 実証済み

### DB が値を拒む採番列

- 正本は `Column.IsIdentity`（意味モデル。開始値・増分は載らない。SQL Server の取込は `sys.columns.is_identity`。取込警告 `IdentityColumnMarked` が名指しする）
- 取込が印を付けるのは「指定した値を拒む」採番だけ
  - SQL Server の `IDENTITY`・PostgreSQL の `attidentity = 'a'`・Oracle の `generation_type = 'ALWAYS'`
  - BY DEFAULT・`serial`・`AUTO_INCREMENT`・`AUTOINCREMENT` は値を受け付ける普通の列なので印を付けず、`AutoIncrementLost` で告げるだけ
- 計算列と同型で、生成 Entity に `[IdentityColumn]` を刻み、`EntitySaveMetadata.Build` が INSERT / BulkInsert / UPDATE から方言に依らず外す。EF Core は `ValueGeneratedOnAddOrUpdate()`、EditModel は必須にしない
- **主キーの採番列だけは外さず、印も刻まない**
  - 判定の正本は `CSharpGenerationModelBuilder.IsWriteExcludedIdentity`（`IsIdentity && !IsPrimaryKey`）
  - 生成される Repository はキーをアプリが決めて書き込む前提で、外すとキー無しの INSERT になる
  - 代わりに生成時 Warning `CodeGen_Warning_IdentityPrimaryKeyColumn` で名指しする。Repository 契約（`GeneratesRepositoryContract`）を生成するときだけ。キーを書き込む生成コードが無い構成では前提が効かない
- GUI のコード取込は主キーの印を現在図から引き継ぐ（`ReverseMergePostProcessor.ApplyPrimaryKeyIdentityMarks`）
  - 主キーの列にはコードに印が残らず、引き継がないと署名の `*IDENTITY` の差で置換の確認が出る。主キーでない列の印はコードの `[IdentityColumn]` が正本
- DDL・同期の注記は `IdentityColumnComment` が単一の正本
  - 出すかは扱いの表 `UnsupportedTreatments.For(IdentityRejectingValues, Ddl / Sync, 方言)` が `Annotation` かで決める。呼び出し側は方言名で分岐しない
  - 型の綴りだけで DB が採番する列（引数 `numberedByType`。PostgreSQL の `serial`）には出さない。注記に従って採番の指定を足すと DB が断る
  - 方言名は `DdlGeneratorBase` / `SyncScriptBuilderBase` の既定値の無い抽象 `DialectName`（基底を継がない Oracle の同期は自前の定数）
- 図ファイルは v1 のまま（欠落＝false で失われるのは書き込み除外だけ。計算列と同じ前方互換の判定）。`SchemaSignature` に `*IDENTITY` を含む
- この種類の列を持てない方言（宣言が `Impossible`＝MySQL・SQLite）では、印が値の書き手を消す。DDL は普通の列を作り、生成コードはその列を書かない
  - 判定の共有部品は `IdentityColumnMarks`（Provider。宣言を引き、方言名で分岐しない）
  - GUI の対象 DBMS の切替は、印の列を確認の一覧に挙げて印を外す。`ChangeTargetDbmsCommand` が型・NULL 許容と同じ 1 履歴で戻す（`ColumnViewModel.IsIdentity` の setter は internal）
  - 図と違う方言で生成する CLI の `--provider` と MCP の `generate_csharp` / `generate_ddl` の `provider` は、方言違いの警告と同じ行で印の列を名指しする
  - QuickER 版 Repository の実効方言のどれかが持てない方言（SQLite）なら、単一方言でもマルチターゲットでも、主キーでない NOT NULL の印の列を生成時 Warning `CodeGen_Warning_NotNullIdentityColumns` で名指しする（`AddNotNullIdentityColumnWarning`）
    - 計算列の `AddNotNullComputedColumnWarning` と同じ乖離。方言の数では絞らない
  - CodeGen.CSharp は Provider を参照できないので、持てるかの判定の正本は QuickER.Dialects の `DialectDeclarations.CanOccur` に置き、`IdentityColumnMarks.CanBeHeldBy` はそれへ委譲する
- 実 DB の書き込み除外は IdentityColumnFixture（SQL Server 方言の QuickER 版 Repository＋EF Core・非主キーの採番列 1 本）で固定する
  - SqlBulkCopy は KeepIdentity なしでは送った値を無視して採番するので、BulkInsert の除外は実 DB では観測できない（回帰の網としてだけ持つ）
- ガード：`DialectDdlTableTests`（行 `ddl-identity-column-*`・`sync-*-identity-column-*`。注記を出す方言を書き下ろした期待で照合し、扱いの表との一致は行の Treats の自動の照合）・`CodegenCaseTests` の行 `code-identity-column-*`・`CodegenCaseTests` の行 `model-identity-column-*`・`CodegenCaseTests` の行 `exec-identity-column-*`・`IdentityColumnSaveMetadataTests`・`{SqlServer,PostgreSql,Oracle}ImportFidelityIntegrationTests` の `Import_*Identity*`・`IdentityColumn{SqlServer,EfCorePostgreSql}RuntimeTests`・`DocumentFormatTests`（行 `*-is-identity-*`・`roundtrip-identity-column-flag-preserved`）・`SchemaSignatureTests` の `Compute_IdentityFlag_ChangesSignature`
- 切替・CLI・MCP・コード取込側のガード：`MainViewModelTargetDbmsTests` の「採番の…」3 件・`UndoCommandRoundTripTests` の `ChangeTargetDbmsCommand`・`ProviderMismatchWarningTests` の採番の 4 件・`CSharpReverseRoundTripTests` の `Merge_IdentityPrimaryKey_KeepsMarkAndNeedsNoReplacementConfirmation`・`CodeReverseCommandServiceTests` の `Run_IdentityPrimaryKey_NoConfirmAndKeepsMark`
- mutation 実証済み

## マルチターゲット × rowversion

サーバー＝SQL Server・ローカル＝SQLite のハイブリッド構成を組めるようにする「生成対応のみ」の対応。同期ロジックはアプリ側。

1. **型統合**
   - マルチ辞書のいずれかの方言解決が `IsRowVersion=true` の列は型不一致エラーにせず、その解決（`byte[]` ＋ `IsRowVersion`）で主辞書を統一する
   - 正本は `MultiDialectTypeReconciler.ReconcileRowVersionTypes`。実効方言の指定順で先に行バージョンと解決した方言を採る。`DiagnoseTypeMismatches` は統一済み列 ID をスキップする
   - 統一した列は Info 診断 `CodeGen_Info_MultiTargetRowVersionColumns` で通知する
     - 同じ表記でも綴りで食い違いの中身が変わる。`timestamp` は sqlite で `DateTime`（日時の別名）、`rowversion` は sqlite で `string`（未知の型）。統一先はどちらも同じ
2. **書き込み除外の方言ゲート**：前節の store-generated を参照
3. **DDL 型変換**
   - `CanonicalTypeKind.RowVersion` を持つ。SQL Server が `rowversion` / `timestamp` を解析し（`TryFormat` は代表表記 `rowversion`）、Sqlite の `TryFormat` は `BLOB` へ落とす。他 3 方言は `default: return false` のまま（変換不能一覧に載る）
   - 落とすとき `ColumnTypeConversion.MakeNullable` が立ち、NOT NULL を解除する（ローカルは採番しないので未同期行が空になる）
     - 判定は「変換先を読み直しても RowVersion のままか」で、方言名で分岐しない
     - GUI は `ChangeTargetDbmsCommand` が NULL 許容の変更も同じ 1 履歴で巻き戻す
   - **`CanonicalTypeTokenAttacher` は行バージョン列にトークンを刻まない**（`IsRowVersion` でスキップ）
     - 中立トークンは「DB が採番する」を運べない。刻むと C# リバースがただのバイナリ列として復元して、版ガードが黙って消える
4. **契約 doc の非対称告知**
   - 実効方言に「採番するエンジン」と「しないエンジン」が混在するとき（`store_generated_dialects_differ`）だけ、共有契約の `mode` param doc 3 箇所と `ConcurrencyMode` enum へ「値を採番しないエンジンはこの引数を無視する」の 1 文を足す
   - 契約は 1 回しか出ないため実装側 doc では補えない。単一方言の出力はバイト不変
5. **既知の乖離**
   - SQLite 側は版ガードなし（`ForceOverwrite` は no-op）。ミラーの鮮度は誰も保証しない。`BLOB` を SQL Server へ戻しても `varbinary(max)`（非可逆）
   - InMemory は SQL Server の代役（擬似版採番）。EF Core はマルチターゲットと排他。リモートは現状維持

- フィクスチャは `MultiTargetRowVersionFixture.g.cs`（1 テーブル `sync_items`・sqlserver/sqlite）
- 実 DB 検証：`MultiTargetRowVersionRuntimeTests`（Docker。版ガード維持＋keyed DI での同期最小形）・`MultiTargetRowVersionAdoSqliteRuntimeTests`（CI 常時。ミラー列の読み書き・変換 DDL の BLOB / NULL 許容）

## マルチターゲットの 2 方言の型の一致

- マルチターゲット（QuickER 版 Repository の方言が sqlserver と sqlite）では、図の型の名前が 2 つの方言の型マッパーの両方に通る（SQL Server の図の名前は SQLite のマッパーへ、SQLite の図の名前は SQL Server のマッパーへ）。共有 Entity は 1 つの型なので、C# の型（型名と参照型か）が食い違うと `MultiDialectTypeReconciler.DiagnoseTypeMismatches` が生成時エラー `CodeGen_Error_TypeMismatch` で止める（黙って片方へ寄せない）。
- どちらかの方言の図に書ける型の名前は、行バージョンの統一（上の節）と両方が代替の string になる組を除き、両方のマッパーで同じ C# 型へ写す。
  - SQL Server の `smalldatetime`・`smallmoney`・`image`・`dec`・`binary varying` は、SQLite の別名表（`SqliteTypeAlias`）で `datetime`・`money`・`blob`・`decimal`・`varbinary` と同じに扱う（SQLite で同じ振る舞い＝`src/QuickER.Provider.Sqlite/CLAUDE.md`「型表記」）。
  - 受け入れた食い違いは次の系統で、製品は生成を断ったまま（docs のマルチターゲットの節）。
    - SQL Server の単精度（`real`・`float(1)`〜`float(24)`）と SQLite の図の `REAL`：SQL Server は float、SQLite は REAL アフィニティの倍精度の double。SQLite のマッパーは SQL Server の real と SQLite の REAL を見分けられず、float へ寄せると SQLite だけの図の倍精度の列を壊す。
    - SQLite の綴りで SQL Server の型でないもの（`BLOB`・`BOOLEAN`・`DOUBLE`・`FLOAT8`）：SQL Server のマッパーは代替の string へ倒し、SQL Server の DDL にも出せない。SQL Server のマッパーに足さない。
    - `INTEGER`：SQL Server は 4 バイトの int、SQLite は最大 8 バイトの long。寄せると片方の方言だけの図を壊す。
- 壊すと：型を足したときに片方のマッパーだけが知っている名前が増え、その型の列を持つ図のマルチターゲットの生成が `CodeGen_Error_TypeMismatch` で断られる。
- ガード：`DialectTypeTableTests.MultiTargetDialects_MapEveryTypeNameToSameCSharpType`（部品は `tests/QuickER.Tests/Provider/DialectTypeMultiTarget.cs`）・`Dialect/Types`（行は `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「型表記」）。
  - 名前の集合は手で書かず、`CodeGenerationOptions.SupportedRepositoryDialects` の各方言の型カタログの選択肢（`DataTypes`）と、方言の型の表のその方言の型マッパーの行・解析が通る行の入力から作る。
  - 判定は製品の入口 `DiagramCodeGenerator.Generate` を図の方言ごとに 1 回流し（名前ごとに 1 表）、診断の種類と名指す表・列を resx の書式で取り出す（`DiagnosticMatcher`。診断はコードを持たない）。型の食い違い以外の生成のエラーも赤にする。
  - 診断の文は UI カルチャの言語で出て、書式の引数の並びは言語で違う（英語の型の食い違いは列が先）。表・列は番号 `{n}` の順の `Arguments` で引き（文の中の順の `Items` を位置で読まない）、守りは ja-JP と en-US の両方で流す（結果を覚えない）。mutation 実証済み（`Items` を位置で読む・`{n}` の番号を無視して文の中の順にする、のどちらも en-US の行だけが赤）。
  - 受け入れた食い違いは理由つきの一覧（`DialectTypeMultiTarget.Accepted`）で、一覧にあるのに起きない組も赤にする（陳腐化）。
  - mutation 実証済み（別名を 1 つずつ外すとその名前を名指しして赤・一覧の名前を 1 つ外すと赤・名前の出どころから解析の行を外すと、その行だけから来る名前の宣言が陳腐化して赤）。

## FK 列の値オブジェクト型統一

`GenerateValueObjects=true` のとき、リレーションの子側列は親側列の VO 型を共有する（`ship_customer_id` → `CustomerIdValue`＝「同じ識別子は同じ値型」）。利用者向けの規則は `docs/code-generation-extending.md`（.ja）の値オブジェクト節。

- 動機は EF Core の制約。モデル検証が FK と参照先 PK の CLR 型一致を要求し、HasConversion は判定に関与しない
  - 列名ごとの別型では、FK 列名≠PK 列名の図（自己参照では必然）で生成 DbContext がモデル検証ごと落ち、EF Core 経路が丸ごと使用不能になる
  - Fluent 側では原理的に直せない。生成時の型解決だけが修正面。シャドウ FK 化は実プロパティへ値が入らずパリティを壊すため不可
- 実装は「列 Id → VO キー」の単一マップ（`CSharpGenerationModelBuilder.ValueObjects.cs` の `BuildValueObjectKeys`）
  - VO を使う全経路（Entity プロパティ・EditModel・EF Fluent・DSL クエリ束縛・同期記述子）は `ResolveValueObject` 経由で自動追従する。**列名→VO 型の独自解決を下流に作らない**
- チェーン（FK の FK）は不動点まで解く。循環は「循環に属する列の親辺を全部落としてから解決」し、走査順に依存しない
- 同一子列が異なる型へ解決される親を複数参照すると生成時エラー（`CodeGen_Error_ValueObjectForeignKeyTypeConflict`）。下地の C# 型が食い違うペアは統一しない
- 統一列は Info 診断（`CodeGen_Info_ValueObjectForeignKeyUnified`）で名指しする（型名が変わる破壊的変更のため）
- グループの定義の正（型・長さ・PK 優先判定）は、自列名でそのキーを名乗る native 列に限る（寄ってきた FK 列が PK のとき VO 名が FK 列名に化けるのを防ぐ）
- FK 列名＝PK 列名の図と VO 無効の図は出力がバイト不変
- ガード：`CodegenCaseTests` の行 `code-vo-foreign-key-*` / `model-vo-foreign-key-*`（統一・チェーン・循環。宣言のシンボルと EF Core のモデルで見る）・`CodegenCaseTests` の行 `diag-vo-foreign-key-*`（退化エラー・Info）・`CodegenCaseTests` の行 `probe-efcore-model-vo-foreign-key-name-mismatch`（生成→コンパイル→実 `DbContext.Model` でモデル検証が通る）

## DB 定義メタ属性

`[DbColumnMeta]` / `[DbTableMeta]` は、生成 Entity を「DB 定義の自己記述ドキュメント」にする定義用メタ（C# リバースの布石）。列に方言中立の型トークンと説明、テーブルに説明を刻む。

- 型トークン（`CanonicalTypeToken`）の例は `string(50)` / `decimal(10,2)` / `int32`。小文字、`-1` は max
- 付与は `IncludeDataAnnotations` ON かつ Entity 生成時のみで、対象 DB・Repository / EF Core 設定に依らない
- トークンは図の方言の `ITypeCatalog.TryParse` → `CanonicalTypeToken.Format` を `DiagramCodeGenerator` の後処理（`CanonicalTypeTokenAttacher`）で主辞書へ付加する
  - マッパ実装は変えない。解析不能な自由記述型はトークン null（属性省略）
- 可搬図では方言に依らず同一トークンになる（`CodegenCaseTests` の行 `code-portable-fixture-identical-across-postgresql-mysql-oracle`・`CodegenCaseTests` の行 `code-portable-fixture-sqlserver-adds-sql-column-type`）
  - 可搬フィクスチャの文字列は Unicode で統一する（Ansi / Unicode の差でトークンが割れるため）
  - 可搬図は、EF Core に教える列の型（このファイルの「EF Core に教える列の型」）を持つ型を含まない（含めると PostgreSQL の生成物にだけ `HasColumnType` が出る）
- 実行時型付けの `[SqlColumnType]`（SQL Server 専用・Size ガード）とは責務分離で無関係

### Column 属性は常時付与

- `[Column]` は `IncludeDataAnnotations` の対象外で、常時付与する。永続化の構造マッピングであるため
- 生成ランタイムの列判定 2 箇所は `[Column]` を許可リストとして読む。これが正本
  - `EntityBaseCore.GetValueProperties`（`HasSameValues` / `GetValueHashCode` が読む値プロパティ集合）
  - `EntitySaveMetadata.Build`（INSERT / SELECT / UPDATE の SQL と InMemory の列コピーが読む列集合）
  - 除外リスト方式だと、拡張シム `EntityBase` や具象エンティティ partial へ足した setter 付きプロパティが、実在しない SQL 列に化ける（InMemory は緑のまま、実 DB だけが Invalid column name で落ちる）
- 帰結：手書きプロパティは `[Column("実在列名")]` を付けたときだけ列になる（オプトイン）。`[Table]` / `[Key]` は従来どおり `IncludeDataAnnotations` 側（Repository 契約生成時の必須条件も従来どおり）
- using は Entity / Runtime / Repository / EfCore / InMemory の各バケットで `System.ComponentModel.DataAnnotations.Schema` を無条件要求する（`GeneratedFileUsings`）
- ガード：`ExtensionShimAcceptanceTests` の 2 本（シム追加プロパティは列でない／`[Column]` 付き手書きプロパティは列になる）と、annotations OFF の生成テスト

### 同義の型表記の保存（verbatim 併記）

- トークンは型の「意味」しか運ばないため、同義の複数表記（`numeric` / `decimal`・`ntext` / `nvarchar(max)`・`datetime` / `datetime2`・`smallmoney` / `money`）は代表表記へ畳まれる
  - そのままリバースすると図の型表記が黙って変わり、次の同期が該当列全部へ `ALTER COLUMN` を出す
- 対策は生成側の verbatim 併記。**トークンを同じ方言へ書き戻すと綴りが揃わない列だけ**、`[DbColumnMeta].NativeType` へ元の表記を刻む（`CSharpTypeInfo.VerbatimDbType`）
  - リバース側は「その表記を対象方言で解析した canonical がトークンの canonical と一致する」ときだけ採用する。不一致（手編集・別方言リバース）はトークンを採って警告する
- 綴り一致の判定は `DbTypeText.AreEquivalent`（Trim ＋大小無視）。`SchemaDiffService` の `ALTER COLUMN` 判定が方言の正規化の後に使う比較（`AreSameType`）と同じ規則にする
  - 厳密一致にすると、`TryFormat` が大文字を返す SQLite 方言の図で全列に verbatim が出て、生成物が総入れ替えになる
  - 大小だけ違う綴りはコードから読めないので、C# のマージ取込が現在図の同じ列の綴りへ戻す（`ReverseMergePostProcessor.ApplyTypeSpellings`。`AreEquivalent` で同じときだけ）。戻さないと SQLite の図で取り込むたびに `int` が `INT` へ変わり、構造署名の差として置換の確認が出る。ガード：`FormatRoundTripTests`（形の行 `dbml-long-default-name-sqlite` の C# のマージの表明。エンジンは大小だけの違いを運ばない面 `TypeCase` に宣言し、マージが戻す面に入れる）
- 対象列は生成時 Info 診断（`CodeGen_Info_NonCanonicalTypeSpellingColumns`）で名指しする
- 行バージョン列はトークンごと不出力なので verbatim も出ない
- ガード：`CSharpReverseVerbatimTypeTests`（大小差の非出力・行バージョンの非出力）・`FormatRoundTripTests`（8 表記の往復＝形の行 `csharp-verbatim-type-*`・不一致の警告＝規則の行 `csharp-rule-verbatim-*`）

### DbTableMeta の PrimaryKeyOrder

- `[DbTableMeta]` は説明に加えて `PrimaryKeyOrder`（主キーのプロパティ名を主キーの順に並べた `string[]`）を持つ
  - `[UniqueConstraint]` の構成列と同じ形で、リバースは同じ「プロパティ名 → `[Column]`」の逆写像で解決する
  - 主キーの順序が宣言順と食い違うテーブルにだけ出る。出すかの判定の規則は `src/QuickER.Model/CLAUDE.md`「主キーの順序の出力判定」を見る

## 主キーの列の NULL 許容

- C# 生成は、主キーの列を図の `IsNullable` に依らず NOT NULL とみなす（DDL・同期スクリプトの `IsPrimaryKey || !IsNullable` と同じ規則）
  - 判定の正本は Model の `ColumnNullability.AllowsNull`（`Column` は JSON の POCO なのでプロパティにしない）。CodeGen.CSharp に写しを作らない
  - 読み替えは `CSharpCodeGenerationService.Generate`（全オーバーロードの合流点）の先頭の 1 か所だけ（`TreatPrimaryKeysAsNotNull`）。該当する列を持つエンティティだけを `Entity.Clone(preserveId: true)` で複製し、図は `ErDiagram.WithEntities`（浅い複製）で組む。呼び出し元の図は変えない。該当する列が無い図は同じインスタンスのままで、出力は変わらない
  - 生成器は列の `IsNullable` を Entity の型・EF Core の必須・インメモリのシード値・同期の記述子・API リファレンスで直接読む。読み替えを外すと、Entity のプロパティが `int?` のまま Repository の主キーの型（`int`）と食い違い、同期の記述子の `ReadKey` がコンパイルできず（CS0266。文字列・値オブジェクトの主キーは CS8603）、インメモリのシードが主キーの null の行を入れて既定の `seedSampleData: true` で起動時に投げる。どちらも生成の診断はエラー 0 のまま
- 読み替えた列は Info `CodeGen_Info_NullablePrimaryKeyColumns` で「テーブル.列 (型)」を名指しする（C 段＝ファイルを出すときだけ）
- NULL 許容の主キーは GUI・MCP・DBML / Mermaid・DB 取込では作れず、Excel 定義書の取込（必須の欄が空の PK 行）・C# リバース（`[Key] int?`）・図のファイルの手書きで作れる
- ガード：`CodegenCaseTests` の行 `compile-nullable-primary-key-sync` / `compile-nullable-primary-key-sync-string-value-objects`（同期のコンパイル）・`probe-inmemory-seed-nullable-primary-key`（シードの探針）・`relation-nullable-primary-key-all-surfaces`（全面のコンパイルと EF Core のモデル）。どの行も関係 PrimaryKeyNotNull（主キーを NOT NULL にした図と同じ生成物）と Info の名指しを掛ける。網羅の配列の図の形の水準 `int-nullable` の行にも関係 PrimaryKeyNotNull を掛ける。mutation 実証済み（読み替えを外すと同期の 2 行はコンパイルと関係の両方で赤）
