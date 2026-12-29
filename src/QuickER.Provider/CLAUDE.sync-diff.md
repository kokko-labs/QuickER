# QuickER.Provider の詳細：差分の比べ方と列の属性

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 差分の名前の綴り

- 差分は、組になった live と大文字小文字だけ違う図の表・列を、live の綴りへ揃えた複製で組む。揃えないと、引用識別子が大文字小文字を区別する方言でスクリプトが組んだ相手を指せない（Oracle・PostgreSQL）。
- `SchemaDiffService.Compute` の入口の `MatchSchemas`（`NameMatching`）で組んだ表・列だけを揃える。表と列の組み合わせは 1 度だけ行い、差分・列順の案内・綴りの揃えが同じ組を使う（`SchemaDiffServiceMatchingCountTests`）。
- 複製は Id を保った `Entity.Clone(preserveId: true)` で作り、図そのものは書き換えない。揃える組が無い表は元のオブジェクトのまま返す（出力はバイト不変）。
- 図にしか無い表・列は図の綴りで作る。
- 外部キーの既定名（`ConstraintNames.ResolveForeignKeyNames` を揃える前の図へ）と一意制約の合成名（`ResolveUniqueConstraintNames`）は、揃える前の図（DDL と同じ入力＝図の綴り）から求める。一意制約の名前は、複製の表の一意制約（Id を保った別のオブジェクト）へ Id で写す（`OntoMatchedTargets`）。
  - 揃えた複製から求めると、識別子の上限で縮めた既定名の末尾のハッシュが DDL と変わり、DDL が作った DB との差分に偽の作り直しが出る（DB が名前を大文字小文字で畳む・別の道具で作った DB など）。
  - 引き換え：DB を作った後に図の表名を大文字小文字だけ変えると、縮めた既定名の制約だけ名前の変わる作り直しが出る。今の DDL がその図から作る名前と一致するので、正しい差分とみなす。
  - ガード：期待の行 `diff-long-default-fk-name-with-case-folded-live-matches-ddl`（上限のある 4 方言）と、能力の組の網の関係 N2（DB 側の図の名前を ASCII の小文字へ畳んでも差分・警告・外した項目が変わらない＝`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」）。
- 固定は期待の行 `diff-case-only-matched-names-use-live-spelling`・`SchemaDiffServiceTests.Items_CarryDiagramObjects`・実 DB の行 `realdb-oracle-case-only-names-sync-to-uppercase-table`／`realdb-pg-case-only-names-sync-to-lowercase-table`。mutation 実証済み。

### 既定のスキーマの表

DB の取込は、既定のスキーマ（既定値なしの宣言 `UnqualifiedTableSchema`＝SQL Server は `dbo`・PostgreSQL は `public`・ほかは null）の表をスキーマなしの名前で返す。図に `dbo.Orders` と書いた表は DB の `Orders` と同じ表なので、`DefaultSchemaTables` の 1 つの規則で組む。

- 組むのは差分（`SchemaDiffService.MatchSchemas`）と取り直しのマージ（`DiagramMergeReconciler.Reconcile`）。論理の制約の鍵（`LogicalConstraintDrops.Collect`）も同じ読み替えを通す（差分の項目は DB の綴りで表を書くため）。
- 組み方は 2 段（`Match`）：書いたとおりの名前で先に組み、残りだけを既定のスキーマを外した名前で組む。1 段で比べると、図に `Orders` と `dbo.Orders` の両方があるときにどちらも組まない。
- 読み替えるのは図の名前だけ。DB の側の名前に付いたスキーマは、既定でないスキーマか、名前に `.` を含む表なので外さない。外した残りに `.` がある名前（`dbo.a.b`）も外さない（スキーマ `a` の表 `b` に読める）。
- 差分は組んだ表を DB の綴りへ揃える（「差分の名前の綴り」）。マージは図の綴りを残す（`NameInDiagram`＝付けたスキーマを DB の表の名前の前に戻す）。
- 付けた名前と付けない名前の両方がある図は、差分の入口の `SqlNameDuplicates.ValidateDefaultSchema` が名指しして断る。どちらを DB の表と比べるかを決められず、残った側が、もうある表の追加になる。DDL の生成は断らない（修飾の無い表のスキーマは、スクリプトを流す接続が決める）。
- 取込元が DB でないマージ（Excel 定義書・C# リバース）は読み替えない（書いたとおりの名前を運ぶ）。
- ガード：期待の行 `plan-default-schema-name-*`・`realdb-default-schema-name-*`・`ImportSyncTests`（行 `sync-dialog-default-schema-name-*`）・`FormatMergeTests`（行 `same-db-qualified-*`・`merge-reconcile-sqlserver-both-qualified-and-plain-name-plain-first`・`merge-excel-default-schema-in-name-is-not-read-through`）。mutation 実証済み。

### 図のスキーマの名前

図は、名前にスキーマを書いていない表のスキーマを 1 つ持てる（`ErDiagram.TableSchema`。指定が無ければ null＝方言の既定のスキーマ）。使うのは SQL Server と PostgreSQL だけ（`DefaultTableSchemas.Resolve`）。

- 渡し方：取込は `ISchemaImporter.ImportAsync` の引数、差分と計画は `IDatabaseProvider.GetSyncCapabilities(図の値)` が返す宣言（`UnqualifiedTableSchema` を差し替えたもの）で受ける。どちらも省略できず、同じ図の値を渡す。片方だけに渡すと、読んだスキーマと書くスキーマが食い違う。
- 取込は、そのスキーマの表を修飾なしの名前で返す。SQL Server はほかのスキーマ（`dbo` を含む）の表を `dbo.X` の形で返し、PostgreSQL はそのスキーマだけを読む。
- スキーマが DB に無ければ、`ImportedTableSchema.FindAsync` が表を読む前に例外で止める。止めないと、差分が図の全部の表の追加になり、DB 取込が図を空にする。QuickER はスキーマを作らない。
  - 表の振り分けには、図の綴りでなく DB の綴りを使う（SQL Server の同じ名前かの判定は DB の照合順序が決める）。
- 差分は、図が値を持つとき、図に無いほかのスキーマの表とその外部キーを削除の候補に出さない（`SyncDialectCapabilities.IsOutsideDiagramSchema`）。図の値を変えると、前のスキーマの表が全部「図に無い表」になるため。図に書いた外の表は比べる。値が無い図は、ほかのスキーマの表も候補に出す。
- 同期の SQL は修飾の無い表にこのスキーマを付ける（`src/QuickER.Provider/CLAUDE.sync-plan.md`「SQL に書く表のスキーマ」）。DDL も、値があるときだけ付ける。スキーマを作る文は書かず、先頭の注記で知らせる。制約の既定名は、どちらも図の表名から作る（付けた名前から作ると、DDL と同期で名前が食い違う）。
- 名前の検証は `SqlNameText`：DDL は図の値、同期は計画の文の `TableSchema` を見て、制御文字・空・長さのほかに `.` を断る。`a.b` を付けた `a.b.Orders` は、最初の `.` で分けてスキーマ `a` の表 `b.Orders` と読まれる。
- 図のスキーマで修飾した表と修飾の無い同じ名前の表が両方ある図は、差分と、値のある図の DDL が断る（同じ表を指す）。
- C# の生成は、まだスキーマを書けないのでエラーで止める（`CSharpCodeGenerationService`）。書かずに生成すると、既定のスキーマの同じ名前の表を読み書きする。
- ガード：期待の行 `plan-table-schema-changed-*`・`realdb-table-schema-*`（既定のスキーマに同じ名前のおとりの表を置く）・`DialectDdlTableTests`（行 `ddl-table-schema-*`・`sync-table-schema-name-*`・`sync-plan-name-source-step-table-schema-*`）・`ImportSyncTests`（行 `sync-dialog-table-schema-*`・`import-passes-table-schema-to-import-and-diagram`・`import-database-objects-keep-table-schema-*`）・`CodegenCaseTests`（行 `diag-table-schema-refused-*`・`compile-table-schema-ignored-*`）・`SourceRuleTests` の規則 `table-schema-diagram-readers`・`table-schema-capability-readers`・`table-schema-null-arguments`・`table-schema-diagram-creations`。

### DB の取り直しのマージ

`DiagramMergeReconciler.Reconcile` に取込元の DB の宣言（引数 `database`）を渡すと、DB が持てないものを現在の図から保つ。Excel 定義書と C# リバースは `null` を渡し、取込の値をそのまま採る（どちらも図だけの印を自分で運ぶ）。引数は省略できない。

- 線（`KeepDiagramOnlyRelationships`）：論理のリレーション・多対多・列ペアの無い線を保つ。両端の表か列ペアの列が取込に無い線だけを落とす。列ペアの無い線は、同じ親子の外部キーが取込に新しく現れていれば足さない（列を決めていなかった線が DB で外部キーになった形。足すと線が 2 本になる）。現在の図に前からある外部キーは別の線なので、隣にあっても残す。
- 1 対 1 か 1 対多か（`ResolveOneToOne`）：取込は DB のキーだけで決めるので、論理の一意制約を戻した後に、取込と同じ判定（`Entity.IsCandidateKey`）で決め直す。戻す前に決めると、論理の一意制約を根拠にした 1 対 1 が取り直すたびに 1 対多になる。
- 説明：説明を持てない DB（宣言 `SupportsDescriptions` が偽＝SQLite）の取込では、現在の図の説明を保つ。
- 制約の名前：取込が名前を返さない一意制約には、同じ列の並びの現在の図の名前を順に 1 つずつ付ける（`KeepUniqueConstraintNames`）。外部キーの名前を保存しない DB（宣言 `PersistsForeignKeyConstraintNames` が偽）では、Id を引き継いだリレーションに現在の図の名前を付け、重なる取込側の組み立てた名前を付け直す（`KeepForeignKeyNames`。重なったままだと DDL の生成が断る）。
- 名指し：結果の `DroppedRelationships`（落ちた線）・`DroppedDuplicateTables`（同じ DB の表を指す別の名前の表が残って落ちた表）・`RetypedRelationships`（種類の変わる線）を、DB 取込の確認が名前で出す。どれかがあれば確認を省かない（`DiagramReplacementCheck.CanSkipConfirmation`）。DB から消えた普通の表と外部キーは DB が決めるので数えない。
- 図だけの印と論理の制約の保ち方は「論理の制約と差分」。
- ガード：`FormatMergeTests`（共通の表明＝図と同じ中身の DB を取り直した図は前の図と同じ。`FormatSameDatabase` が当て、外す行は理由を宣言する。行 `same-db-*`・`merge-reconcile-sqlite-twin-unique-constraints-keep-both-names`・`merge-reconcile-sqlite-composed-name-gives-way-to-kept-foreign-key-name`）・`FormatSameDatabaseTests`（方言が持てない面の宣言と、SQLite の実ファイルの取込の一致）・`MergeOwnershipTests`（図の型の公開プロパティの持ち主の宣言と、図が持つ値が 5 方言 × 隣の外部キーの形で残るか名指しされること。いま消える組は既知の失敗の一覧）・`ImportSyncTests`（行 `import-confirm-*`）。mutation 実証済み。

### 主キーの列の NULL 許容

- DDL・同期スクリプト・差分・同期計画が列を NOT NULL とみなすかは、Model の `ColumnNullability.AllowsNull`（NULL 許容の印があり、主キーの列でない）だけで決める。方言の DDL・同期スクリプトに `IsPrimaryKey || !IsNullable` の写しを置かない。
  - 写しが割れると、DDL が NOT NULL で作った列を差分が NULL 許容とみなし、適用した直後に偽の ALTER COLUMN が出る。
- 規則の本体・例外の 3 か所（主キーでない NOT NULL の列の判定）と読みの限界は `src/QuickER.Model/CLAUDE.md`「列の NULL 許容（ColumnNullability）」。
- QuickER.Provider*（取込を除く）は、NULL 許容の印 `Column.IsNullable` を直接読まない（写しの式だけでなく、印 1 つの読みも禁じる）。
  - 差分の項目の列（`SchemaDiffItem.Column`）と、外部キーの項目の子の表（`ChildEntity`）は図の列で、主キーの列に印が立ちうる。印を読むと、主キーの列に印を持つ図で、型だけの変更が「主キーに残る列の NULL 許容化」として外され、SET NULL の子の列の NOT NULL 化が前寄せされず、同期後の NULL 許容・SET DEFAULT の警告・DDL の注記が図の印のままになる。
  - live の列は取込が主キーの列の印を false にそろえる（5 方言の SchemaImporter）ので、`AllowsNull` と印が同じ値になる。図の列と見分けずに「読まない」と書けるのはこのため。
  - 書き込み（複製の列へ値を写す）の右辺も `AllowsNull` で読む。SQLite の再構築で列の追加の列を主キーから外すときは、外す前に実効の NULL 許容を写す（印のまま外すと、図の主キーの列が再構築の表だけ NULL 許容になる。逐次 DDL の方言の列の追加は NOT NULL で作る）。
  - 例外は理由つきの既知の一覧の 3 か所（図の構造の指紋が印そのものを記録する `SchemaSignature`・主キーでない列の判定の 2 か所）。取込のファイルには読み取りが無い（印を書くだけ）ので除外していない。
- ガード：`SourceRuleTests` の規則 `column-nullability-copies`（写しの式）と `provider-column-nullability-raw-reads`（印の読み取り。範囲は `src` の `QuickER.Provider` で始まる 6 プロジェクト・自己検査の行 `provider-column-nullability-raw-reads-forms`）・`rule:provider-column-nullability-raw-reads`・`Dialect/DdlText`（行 `ddl-fk-*-primary-key-child-flagged-nullable-note`）。振る舞いは能力の組の網の関係 N1（目標の図の主キーの列に印を立てても、差分・計画の文・警告・外した項目が変わらない。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」）と、網の入力が届かない読みの行（期待の行 `plan-set-null-pk-change-and-alter-making-child-not-null-moves-alter-first-key-flagged-nullable`・`plan-set-null-post-sync-nullability-alter-to-key-column-flagged-nullable`〔同期後の NULL 許容。網では Oracle の網の種 2269 だけが捕まえ、種を 500 に減らす変異テストの環境では捕まえない〕・`plan-rebuild-column-changes-of-key-columns-flagged-nullable-stay-not-null`〔SQLite の再構築の列の変更と列の追加の写し。列の追加は網の種 6 つ〔632〜4665〕だけが捕まえる〕・`plan-set-default-on-primary-key-child-flagged-nullable-warns-like-not-null`、`DialectDdlTableTests` の行 `ddl-fk-set-default-on-primary-key-child-flagged-nullable-note`・`ddl-fk-set-null-on-delete-primary-key-child-flagged-nullable-note`）・`DialectDdlTableTests`・同期計画の期待の行・`SchemaDiffServiceTests`。図の列の読みを 1 か所ずつ戻すと、N1 かこれらの行のどれかが赤になる（live の列の読みは値が変わらないので規則だけが捕まえる）。mutation 実証済み。

### 説明の空欄と表せない文字

- 説明（テーブル・列）の空欄の判定は `DescriptionText`（`DescriptionText.IsPresent`／`Normalize`＝null・空・空白だけは説明なし）だけが持つ。DDL・差分（新しい表・列と既存の比較）・同期スクリプトがこれを通す。
  - 判定を経路ごとに持つと、DDL が書かない空白だけの説明を差分が説明ありとして比べ、適用した直後に偽の差分が出る。
- 説明を書くのは説明の同期の項目だけ（その項目を選ばなければ説明は入らない）。MySQL の帰結は `src/QuickER.Provider.MySql/CLAUDE.md`「識別子と説明の文字」。
- 説明の BMP の外の文字は、識別子と同じ方言の宣言 `IdentifierLengthLimit.RepresentsSupplementaryCharacters` で扱い、方言名で分岐しない（保存する形の正本は `IdentifierLengthLimit.StoredText`）。
  - 差分は両側を `capabilities.IdentifierLengthLimit.StoredText` にしてから比べる（素の比較では同期しても差分が消えない）。
  - 同期の計画は選んだ説明の項目のうち `CanRepresent` が偽のものを `SyncPlanWarningKind.DescriptionCharactersReplaced` で名指しする。
  - DDL（`DdlGeneratorBase`）は `DescriptionCharacterNote` が生成器の方言の上限（`IdentifierLimit`）で判定して、表の文の前・列の定義行の直前に注記する。
  - 扱いの表でなくケーパビリティに置くのは、DB が保存できない文字の事実で、識別子の入口と同じ宣言を共有するため。
- 固定は `DialectDdlTableTests`（行 `ddl-description-blank-is-written-as-none`・`sync-other-description-*`・`sync-add-column-mysql-does-not-write-comment`・`ddl-description-supplementary-character-notes*`）・期待の行 `diff-blank-description-*`・`diff-description-stored-form-*`・`plan-description-characters-replaced-*`・`BlankDescriptionTests`（Provider 系に判定の写し〔説明への `string.IsNullOrEmpty`／`IsNullOrWhiteSpace` と `?? string.Empty`〕が無いことの走査）・`DescriptionStoredTextTests`（保存する形の規則）・実 DB の行（5 方言）`realdb-blank-description-ddl-round-trip-no-diff-blank-target`／`realdb-blank-description-ddl-round-trip-no-diff-empty-target`・`realdb-blank-description-sync-removes-descriptions`・`realdb-description-supplementary-ddl-round-trip-no-diff-emoji`／`realdb-description-supplementary-ddl-round-trip-no-diff-bmp`・`realdb-description-supplementary-sync-adding-warns-no-diff-emoji`／`realdb-description-supplementary-sync-adding-warns-no-diff-bmp`。mutation 実証済み。
- ガード：`Dialect/DdlText`（行 `ddl-description-*`・`sync-other-description-*`）。

### 参照アクションの畳み込み

- 方言が表せない参照アクションは、比べる前に方言の実効値へ畳む。DDL・同期は注意コメントを出して句を省くので、素で比べると取り込み直すたびに作り直しの差分が出て、既定の追加だけで同じ名前の衝突になる。
- 宣言は `SyncDialectCapabilities.SupportsOnUpdateAction`／`SupportsSetDefaultAction`（ON DELETE・ON UPDATE の両方に効く）。畳み込みは `EffectiveOnDelete`／`EffectiveOnUpdate` で、外部キーのシグネチャと AlterForeignKey の変更文言の両方が通る。
- SQL Server は SET DEFAULT を作るのに列の DEFAULT 制約が要るので、`SetDefaultRequiresColumnDefault` で NOT NULL の子の列への SET DEFAULT を `SyncPlanWarningKind.SetDefaultOnNotNullColumn` で名指しする（実行は止めない）。DDL は `ForeignKeyStatementNotes` が注記する。判定は評価の規則 `AssessmentRules.WarnSetDefaultOnNotNullColumns` の 1 か所で、2 つの腕に掛ける：差分の AlterForeignKey を展開した後の選んだ追加と、組み立てが足した外部キーの付け直し（`ImplicitOrigin` の `AddForeignKeyStep`＝列の変更・主キーの変更の外し直し）。どちらの腕も、DB の既定値（取込の `SyncPlanContext.ColumnDefaults`）のある子の列は数えない（DB が受ける）。付け直しの腕が無かったため、DB の SET DEFAULT の外部キーの NULL 許容の子の列を NOT NULL にする同期の付け直しが Msg 1762 で警告なしに断られ、既定値を読まなかったため DEFAULT 制約のある列へも警告していた（3 回目の効果測定の PE3）。ガード：期待の行 `plan-set-default-not-null-child-*`（2 つの腕 × 既定値の有無・実 SQL Server）・`realdb-fk-set-default-on-not-null-with-default-commits-without-warning`・`SyncPlan/ShapeRows`（`TypeChange`=ChildNotNull × `ChildOnDelete`=SetDefault＝台帳の項目 pe3。網の静的な規則 R13）。ガード：期待の行 `plan-set-default-on-not-null-child-warns-only-where-declared`・`plan-alter-foreign-key-to-set-default-on-not-null-child-warns-only-where-declared`・網羅の行（SQL Server の手で書いた行のうち接尾辞 `fk-actions-not-null-child-set-default` の 5 行。実 SQL Server で DB が断るので、警告を外すと表明 1 が赤）・生成器の行の水準 `set-default-not-null-child`（参照アクションを変える方言）。
  - 子の列の NULL 許容は同期後の値で読む（`PostSyncSchema.AllowsNull`＝選んだ主キーの変更で主キーに入る列は NOT NULL、選んだ列の変更があればその値、DB に在る列は DB の値、DB に無い列は図の値。SET NULL の側と同じ読み方）。図の値で読むと、DB では NOT NULL・図では NULL 許容の列へ、NULL 許容化を選ばずに外部キーだけを足す同期が警告なしに断られ、逆向き（DB では NULL 許容・図では NOT NULL）では当てはまらない警告が出る。DDL の注記（`ForeignKeyStatementNotes`）は図が目標なので、図の値のまま読む。ガード：期待の行 `plan-set-default-on-child-kept-not-null-by-unselected-alter-warns`・`plan-set-default-on-child-kept-nullable-by-unselected-alter-does-not-warn`（網と実 SQL Server）・`plan-set-default-on-primary-key-child-flagged-nullable-warns-like-not-null`（DB に無い表の、図の主キーの列の印）・`OracleTypeNotationIntegrationTests.UnsupportedReferentialActions_LeaveNoForeignKeyDiff`・期待の行 `realdb-mysql-set-default-is-omitted-and-leaves-no-fk-diff`・`Dialect/DdlText`（行 `ddl-fk-on-delete-set-default-omitted-with-note-oracle`・`ddl-fk-set-default-omitted-with-note-mysql`）。
- 方言ごとの事実は MySQL・Oracle・SQL Server の CLAUDE.md。固定は期待の行 `diff-fk-unsupported-referential-action-is-folded-*`・`diff-fk-alter-describes-effective-actions-only`・`diff-fk-mysql-folds-only-set-default-*`・`DialectDdlTableTests`（行 `ddl-fk-set-default-*`）・期待の行 `plan-set-default-*`。mutation 実証済み。

### 計算列と主キーと同じ列集合の一意制約

- 計算列かは DB の列だけで決める（`SchemaDiffService` の `computed = lcol.IsComputed`）。DB の計算列の NULL 許容は差分に出さない（`compareNullability = !computed`）。
  - 実 DB の計算列の NULL 許容は式が決める。図で NULL 許容にする逃げ道を案内しているので、比べると取込元の DB へ意味のない `ALTER COLUMN` が出る。
  - 図でだけ計算列にした列（DB では普通の列）は、型も NULL 許容も普通の列として比べ、選べる AlterColumn にする。DDL は計算列を普通の列として作る（docs/code-generation-columns.md）ので、図の印は DB の型・NULL 許容を変えない理由にならない。図の印でも計算列とみなすと、NULL 許容の違いが出ず、型の変更が計算列の型を変えられない方言で選べない案内になる。ガード：期待の行 `diff-diagram-only-computed-column-type-change-is-selectable`・`diff-diagram-only-computed-column-nullability-is-alter-column`・生成器の水準（必須の形 `diagram-only-computed`）。
- 計算列の型の差は `BuildComputedColumnTypeChange` が項目にし、項目の列は型だけを運ぶ列（`SchemaDiffService.TypeOnlyChangeColumn`＝図の列の複製で、NULL 許容の印と主キーの印を DB の列の値にそろえる）にする。同期の計画が NULL 許容化を外して型の変更だけを残す代わりの項目（`SelectionRules.ExcludeItemsRequiringUnselected`）も同じ関数を通す。
  - 壊すと：図の列そのものを載せると NOT NULL を黙って外す。NULL 許容の印だけを戻して主キーの印を図のまま残すと、図で主キーへ足した計算列の型だけを選ぶ同期で、MySQL の `MODIFY` と PostgreSQL の `SET NOT NULL` が選んでいない NOT NULL を書き、計画（`PostSyncSchema.AllowsNull`・`Refusals`）もその列を NOT NULL とみなす（夜間 46325350292 の MySQL の実 DB の種 1338）。
  - ガード：期待の行 `plan-computed-type-change-*`（網と 5 方言の実 DB。項目の列の詳細と実 DB の NULL 許容）・静的な規則 U1（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「静的な規則」）と生成器の水準 `computed-type-change-onto-key`・実 DB の表明 4。
- 式を保ったまま型を変えられる方言（`SyncDialectCapabilities.SupportsComputedColumnTypeChange`＝PostgreSQL・MySQL）でだけ選べる。ほかの方言では選択できない案内項目にする。
- 主キーと同じ列を同じ並びで持つ一意制約を持てない方言（`SupportsUniqueConstraintOnPrimaryKey` が false）では、図の主キーと同じ並び（主キーの実効順）の一意制約を差分の比較から外す（主キーが一意性を保証する。図側の署名には残すので DB 側の同じ並びの一意制約の削除も出さない）。並びの違う一意制約は、どちらの方言も別の制約として持つので比べて作る（「一意制約の差分」）。
  - DDL と同期の `CREATE TABLE` はその一意制約を省いて注記する（`UniqueConstraintOnPrimaryKeyNote.Split`＝扱いの表のマスで判定。`TableConstraintLineBuilder`・SQLite の DDL・SQLite の同期の表の本体の 3 か所が通る）。注記の行は `TableConstraintLines.Notes` として制約行の直前に置き、末尾カンマの判定には数えない。
  - 選んでいない主キーの変更で live の主キーが残る形はプランナーが外して名指しする。
  - DB にある一意制約と同じ列へ同じ並びで主キーを付け替える同期は、その一意制約を暗黙に外して `SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey` で名指しする（`PostSyncDifferenceItems.InjectUniqueConstraintsReplacedByPrimaryKey`＝持てない逐次 DDL の方言だけ・付け直さない）。その一意制約を参照する外部キーは主キーの変更の外し直しが新しい主キーへ付け直す。型の食い違いで残す外部キーがその一意制約を参照するなら、一意制約の削除が必ず断られるので計画の先頭へ移す（「外部キーの暗黙の外し直し」）。
- 固定は期待の行 `diff-computed-column-*`・`diff-live-only-computed-column-*`・`diff-non-computed-column-nullability-is-alter-column`・`diff-uq-on-primary-key-*`・`plan-dependency-unique-on-staying-pk-*`・`DialectDdlTableTests`（行 `ddl-unique-on-primary-key-columns-omitted-where-unsupported`・`sync-add-table-unique-on-primary-key-columns-omitted-where-unsupported`・`sync-rebuild-unique-that-becomes-primary-key-omitted`）・`OracleDdlRoundTripIntegrationTests.UniqueConstraintOnPrimaryKey_IsOmittedAndApplies`・実 DB の行（PG・MySQL の計算列）・`SchemaSyncWarningTextTests`。mutation 実証済み。

### 列の変更が保つ属性

- 同期の列の変更（AlterColumn）は、図に無い列属性（照合順序・既定値など）を実行時のカタログから読み直して保つ。方言ごとの書き方は各方言の CLAUDE.md「同期スクリプト」。
- 既定値のある列の型の種類（方言の正規化を通した括弧より前の基本の名前）を変える列の変更は、`SyncDialectCapabilities.ChecksDefaultOnColumnTypeChange`（同期が DB の既定値を保つ方言）で `SyncPlanWarningKind.DefaultOnColumnTypeKindChange` として名指しする。
  - 扱いの表の DefaultValue × Sync とのパリティは `CapabilityTreatmentParityTests` の `SetRules`。
  - 既定値は取込の `SchemaImportResult.ColumnDefaults` を同期の画面が `SyncPlanContext.ColumnDefaults` へ渡す（画面と同じ文脈を同期計画の総当たりも使う）。
  - 値が NULL の既定値は告げず `ColumnDefaults` にも入れない（入れると警告が根拠なく出る）。NULL の判定は共有の `SchemaImportWarnings.IsNullDefault`。
- 固定は期待の行 `plan-default-type-kind-change-warns-only-where-declared`／`plan-default-no-warning-*`・`ImportSyncTests`（行 `sync-dialog-type-kind-change-with-default-warns-from-imported-defaults`）・各方言の `*SyncScriptBuilderTests`・方言ごとの実 DB の行（`realdb-column-type-kind-change-with-default-warns`〔SQL Server〕・`realdb-pg-column-type-kind-change-with-default-warns`・`realdb-oracle-column-type-kind-change-with-default-warns`・`realdb-mysql-column-type-kind-change-incompatible-default-warns-and-fails`）・同期計画の総当たりの汎用の表明 5c（コミットした同期の前後で、選んだ表・列の追加と削除の外の列の既定値の式が変わらない。生成器の水準 `column-default`・`column-default-type-change`＝`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「期待の行と実 DB の段」）。mutation 実証済み。
- ガード：`MySqlColumnAttributeSyncIntegrationTests`・`PostgreSqlColumnAttributeSyncIntegrationTests`・`Ai/DbImportSync`・`OracleImportFidelityIntegrationTests.Import_EmptyStringAndParenthesizedNullDefaults_AreNotDefaults`。

### 論理の制約と差分

DB に作らない論理の外部キー・一意制約（`Relationship.IsLogical`・`UniqueConstraint.IsLogical`。Model の規則は `src/QuickER.Model/CLAUDE.md`「論理の制約（LogicalConstraints）」）を、DDL と差分は DB の図だけで扱う。

- DB の図（`LogicalConstraints.ForDatabase`＝論理の制約を除いた図）を作る入口は 3 つ：DDL の 2 つ（基底 `DdlGeneratorBase.Build` と `SqliteDdlGenerator.Build` の冒頭）と差分の 1 つ（`SchemaDiffService.Compute` の冒頭）。下流（入口の検証・名前の解決・制約行・差分の照合・同期の計画・同期スクリプト）は DB の図だけを受け取り、元の図を読み直さない。同期の計画は差分の項目だけを受けるので、論理の制約の追加・削除の項目を持たない。
  - 壊すと：DDL が論理の制約を作り、差分が論理の制約の追加を出す。下流で印を読むと、入口で除いた制約を経路ごとに別々に扱う写しができる。
- 論理の制約と同じ列の DB の制約は、差分の削除にしない（`LogicalConstraintDrops`）。差分の入口で元の図の論理の制約から鍵を集め（`Collect`。外部キーは子の表・親の表・列ペアの集合、一意制約は表と列の集合。名前・参照アクション・一意制約の列の並びは見ない）、作り直しの畳み込みの後に、鍵の合う純粋な削除（`DropForeignKey`・`DropUniqueConstraint`）だけを外す（`Covers`）。
  - 論理の制約は DB の制約を作らないが、DB にある同じ列の制約を消す理由にもしない（「DB と連動しない」）。名前だけ合う別の列の論理の制約は削除を止めない。
  - 外すのは畳み込みの後：DB の制約の名前を引き継いだ本物の制約への作り直し（`AlterForeignKey`・`AlterUniqueConstraint`）は、同じ列の論理の制約があっても残す。畳み込みの前に外すと、作り直しの片方（削除）が消えて追加だけが残り、同じ名前の追加が DB で断られる。
  - 名前の無い一意制約を列の並びで名前の段に組まない実 SQLite の取込では、同じ列の DB の一意制約の削除も論理の一意制約が止める（期待の行の実 SQLite の段）。
- 取込のマージ（`DiagramMergeReconciler.Reconcile`）は、論理の印を運ばない取込（DB 取込）では現在の図の論理の制約を保つ：同じ列の並びの一意制約・Id を引き継いだ同じリレーションに印を付け、取込に無ければ、構成列・両端の表と列ペアの列がそろうときだけ足し戻す。グラフ保存の対象にしない印（`Relationship.ExcludeFromGraphSave`。DB と関わらない図だけの印）も同じ取込では現在の図の印を保つ：Id を引き継いだ同じリレーションに印を付け（`KeepGraphSaveExclusions`）、足し戻す論理のリレーションの複製も印を写す。図だけの印を運ぶ取込（Excel 定義書の `DiagramImportService.MergeTableDefinition` と C# リバースの `CodeReverseCommandService`＝引数 `database` が `null`）は両方の印とも取込の印を採る（生成コードは印を属性に刻む＝論理の制約は `IsLogical = true`、グラフ保存の対象にしない印は子の側のナビゲーションの cascade の `false`）。
  - 壊すと：DB を取り込み直すたびに論理の制約が消えるか本物の制約に戻り、次の DDL・同期が DB に制約を作る。印を運ぶ取込を運ばない取込として呼ぶと、印を外したブック・コードを取り込んでも現在の図の印が残る。
- テーブルの同期の対象にしない印（`Entity.ExcludeFromSync`）も図だけの印として同じ引数 `database` で扱う。宣言を渡す取込（DB 取込）は、Id を引き継いだ同じ表に現在の図の印を付け（`KeepSyncExclusions`）、`null` を渡す取込（Excel 定義書と C# リバース。生成コードは印をクラスの `[ExcludedFromSync]` に刻む）は取込の印を採る。
  - 壊すと：DB を取り込み直すたびに同期の対象にしない印が消え、次の生成で同期しないはずの表が同期される。C# リバースを運ばない取込として呼ぶと、コードで外した印が図に残る。
- 図の構造の指紋（`SchemaSignature.Compute`）は論理の印・グラフ保存の対象にしない印・同期の対象にしない印（`:NOSYNC`）を数える（印だけを変えた取込でも置き換えの確認を出す）。
- ガード：期待の行 `logical-constraints-are-not-added`・`logical-constraints-keep-live-constraints-on-same-columns`・`logical-constraint-named-like-live-on-other-columns-still-drops`・`logical-constraint-on-same-columns-keeps-alter-of-real-constraint`・`logical-unique-on-same-columns-keeps-alter-by-synthesized-name`（網と 5 方言の実 DB）・`DialectDdlTableTests`（行 `ddl-logical-constraints-omitted`・`sync-add-table-logical-constraints-omitted`・`ddl-logical-names-do-not-shift-real-names`）・`FormatMergeTests`（行 `merge-reconcile-logical-*`・`merge-excel-logical-flags-*`・`merge-reconcile-graph-save-*`・`merge-excel-graph-save-*`・`merge-csharp-diagram-only-flags-*`・`merge-csharp-graph-save-flag-without-logical-is-taken-alone`・`merge-csharp-logical-flag-without-graph-save-is-taken-alone`）・`CodeReverseCommandServiceTests.Run_DiagramOnlyFlags_TakeFlagsFromCode`（製品の C# リバースが印を運ぶ取込として呼ぶ）・`FormatMergeTests`（行 `merge-reconcile-sync-exclusion-*`・`merge-excel-sync-exclusion-*`・`merge-csharp-sync-exclusion-*`）・`rule:logical-constraint-reads`（`QuickER.Provider*` が論理の印を読むのは、差分の入口の鍵・取込のマージ・構造の指紋の 6 か所だけ。自己検査の行 `logical-constraint-reads-forms`）。
