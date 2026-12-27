# QuickER.Gui/Services

エクスポート／インポートの実行本体（`DiagramExportService` / `DiagramImportService`）と、Mermaid・DBML・Excel/HTML 定義書の入出力の規則。
完了通知の提示先は `src/QuickER.Gui/CLAUDE.md`「完了通知の提示先」。

## 形式の往復のエンジン
- 形式（DBML・Mermaid・Excel 定義書・HTML 定義書・C# リバース）の入出力は、`tests/QuickER.Tests/Gui/Services/FormatRoundTrip/` のエンジンで確かめる。単発のテストを足さず、表の行へ寄せる。
  - 形の行（`FormatShapeRows`）：図を全形式で出力→取込し、共通の表明を流す。形式ごとに出るべき記法・告知・取込の結果は、行の期待（形式を値に持つデータ）で書く。
  - 規則の行（`FormatRuleRows`）：形式の固有の入力（手書きの DBML・Mermaid・C# のソース・Excel のブック）の取込の受理・拒否・警告。受理した行には不動点（取り込んだ図を出力して取り込み直しても運ぶ面が変わらない）を当てる。外すのは理由のあるときだけ。
  - マージの行（`FormatMergeRows`）：現在の図と取込の図からマージ後の図・Id の引き継ぎ・クエリ。経路は Id の引き継ぎだけ・Excel・C#（アダプタの `Merge`＝製品の取込と同じ並び）。
- 共通の表明（`FormatRoundTripRunner`）：
  - 往復：面（`Facet`）ごとに元と取込が一致するか、違えば「その形式が告知した」か「運ばない面として宣言した」のどちらか。表・列の増減（`Structure`）は告知も宣言も理由にならない。
  - 告知と出力の食い違いが無い：告知した種類は、その形式が告知しうる種類で、対応する面が実際に違う。取込が推論し直す種類（`Reinferred`）だけは、元の図に中身があれば同じ値に戻っても告知してよい。
  - 注入が無い：形式が素で書けない文字を含む名前・説明が出力にそのまま出ない（`MustEscape`）。
  - カルチャ不変：出力と取込の結果がどのカルチャでもインバリアントと同じ。数値・日時・大文字小文字を持つ代表の形（`CultureProbe`）だけで流す。
  - マージで戻る：マージ取込のある形式は、運ばない面のうちマージが戻す面（`MergeRestores`）も元と一致し、表・列の Id が元のまま。
- 形式の違いはアダプタ（`FormatAdapter`）の宣言だけが持ち、行と表明の中で形式を名指しして分岐しない。宣言の規則：
  - 運ばない面（`NotCarried`）は根拠（docs・CLAUDE.md・製品のコード。コードのときは「docs 未記載」と書く）つきで、根拠のファイルが実在する。
  - その形式が告知しうる種類が説明できる面は、宣言で黙らせない（告知が無ければ取りこぼしとして赤にする）。
  - 面は狭く分ける（名前は「付いていた名前」と「無名に名前が付いた」、印は「子の列に付け直した」、補った列は「元が列 0 本の表」、畳み込みは「制御文字が空白へ畳まれた違いだけ」など）。存在の面の欠け・余りと属性の違いは、元の図の形で振り分ける。
  - 取込のできる形式は、製品の `DiagramImportFormat` と C# リバースにちょうど一致する。
- エンジンは UI のカルチャをインバリアント（製品の中立＝英語の文）に置いて流す（`FormatUiCulture`。書式のカルチャには触らない）。ケースの本体も、resx から期待の文を組む表の構築もこの中で行い、既知の失敗の理由の断片は中立の文で書く。機械の UI のカルチャで照合が変わると、日本語の機械では緑・英語の CI では赤になる。ガード：`FormatRoundTripTests.KnownComparisons_DoNotDependOnMachineUiCulture`（外側の UI のカルチャ ja-JP・en-US × 台帳の項目と、断り方・警告を期待する規則の行）。
- 宣言で受けられない違い（表・列の増減・取込と生成の例外・製品の修正を決めた違い）は既知の失敗の一覧（`FormatRoundTripKnownFailures`。ケース ID は「形の行|形式」）に、直す区切り（Pending）か受け入れた理由（Accepted）つきで載せる。
- 次元表と網羅の計数は `FormatRoundTripDimensions`（形式 × 図の特徴・告知する形式 × 告知の種類・取込のできる形式 × 規則の種類・マージの経路 × 取込の図の出どころ）。図の特徴（`FormatShapeFeatures`）は図の中身から機械で決める。
- 名前の形（無し・空・空白だけ・既定の名前と同じ・ふつう）× 名前を持つ物 × 形式の出力と図のファイルの読込は `FormatNameFormTests` が流す（いまの食い違いは `FormatNameFormKnownFailures`）。
- 流すクラス：形の行は形式ごとの派生 `FormatShape{Dbml,Mermaid,Excel,Html,CSharpReverse}Tests`（基底 `FormatShapeTestsBase`・クラスどうしが並列に流れる）、規則の行は `FormatRuleTests`、マージの行は `FormatMergeTests`、カルチャの代表の形と軸・宣言・網羅のガードは `FormatRoundTripTests`。CLAUDE.md の各所の `FormatRoundTripTests`（形の行 `…` / 規則の行 `…` / マージの行 `…`）の書き方は、このエンジンの行の名指し。
- ガード：`FormatRoundTripTests`（`CultureProbe_IsInvariant`・`NotCarriedDeclarations_HaveEvidence`・`ImportableAdapters_MatchProductImportFormats`・`ShapeTestClasses_CoverFormatAxis`・`FacetMap_CoversEveryOmissionKind`・`Axis_CoversAuthoritativeValues`・`Coverage_MatchesGaps`）・`FormatShapeTestsBase.Shape_KeepsCommonProperties`・`FormatRuleTests.Rule_Matches`・`FormatMergeTests.Merge_Matches`。mutation 実証済み（往復の取りこぼし・告知の食い違い・注入・取込の規則・マージ・警告）。

## 出力形式の情報欠落告知（Mermaid / DBML）
- 形式が構造的に表現できない情報を、出力完了時に内訳として告知する。
- 判定は各エクスポータの `DetectOmissions`（出力ロジックと同居させ、「出力を変えたのに検出が古いまま」の乖離を防ぐ）が**図の実際の中身から**行う（説明が空の図で「説明が落ちる」とは言わない）。言語中立の `ExportOmissionKind` を返し、件数は持たない。
- 表示側 `DiagramExportService.DescribeOmission` が resx で文言化する（`SyncPlan.Warnings` と同じ流儀）。
- エクスポート／インポートのコマンド実行本体は `DiagramExportService` / `DiagramImportService`。VM は 1 行委譲と `IDiagramTransferHost` の実装だけを持つ。
- 提示は `ShowInformationDetails`（要約＝完了文＋導入文・詳細＝項目の箇条書き。型変換警告と同じ形式）で、**形式ごとにセッション 1 回**だけ。Mermaid は NOT NULL 列がある限りほぼ必ず立ち、毎回出すと通知が形骸化する（`_omissionNotifiedFormats`。未対応方言フォールバックの `_fallbackWarningShown` と同じ流儀）。
- **SQL DDL・Excel/HTML 定義書・画像は告知しない**。落ちるものが「その形式の目的上、出さないのが正しいもの」ばかりで、告知すると本当に危険な欠落が埋もれる。

### Mermaid の欠落（21 種）
- テーブル説明／メモ／列の説明／複合 UNIQUE 制約／UNIQUE 制約名／参照アクション／名前付きクエリ。
- NULL 許可：主キーでない NOT NULL 列があるときだけ（取込は主キーの標識の列を NOT NULL に戻すので、主キーの NOT NULL だけでは落ちるものが無い）。ガード：`FormatRoundTripTests`（形の行の告知の期待と表明 (2)。Mermaid の `Reinferred` に NULL 許可を宣言しない）。
- FK 列ペア：列ペアを持つリレーションがあるときと、列ペアの無いリレーションに取込が親の主キーからペアを推論するとき（推論したペアの子の列の印は、エンジンでは列ペアの違いの一部として数える）。ガード：`FormatRoundTripTests`（形の行 `excel-pairless-relationships`・`dbml-pairless-relationship-omitted-*`・`dbml-relationship-to-table-without-columns-onetomany`・`dbml-relationship-without-child-columns-carries-no-marker-pairless-one-to-many`・推論しない図は `mermaid-quoted-entity-name-*`）。
- 列名の書き換え（属性名に使えない文字を畳んだとき）。
- 複合主キーの順序（列の並びと食い違うとき。構文が無いため告知する）。
- 計算列／DB が採番する列。
- 型の書き換え：取込の復元 `MermaidImporter.DenormalizeDataType` で元へ戻らないとき。判定は書き出しと復元を実際に往復させる。
- テーブル名の書き換え：引用の中にも書けない `"` `%` `\` を畳んだとき。素で書けない名前は引用して書く。
- 主キー列・外部キー列の単一列 UNIQUE（`UniqueConstraintOnKeyColumn`）：キー標識は 1 つで PK > FK > UK。主キー列でも図の制約（名前・DDL の UNIQUE）は戻らない。判定は出力と `KeyMarker` を共有する。ガード：`FormatRoundTripTests`（形の行 `mermaid-unique-on-*`・`dbml-omissions-memo-and-named-query`）。
- 主キー列の外部キーの印（`ForeignKeyMarkerOnPrimaryKeyColumn`）：キー標識は PK が優先で書けず、取込の列ペアの推論がその列を子に選んだときだけ戻る。ガード：`FormatRoundTripTests`（形の行 `dbml-primary-key-child-column-is-carried`・戻る図は `mermaid-identifying-relationship`）。
- リレーションの制約名：素で書けない名前は関係行のラベルを引用して書き、取込は引用ラベルを採らない。ガード：`FormatRoundTripTests`（形の行 `mermaid-quoted-constraint-label-*`・`mermaid-plain-constraint-label-*`・`mermaid-plain-constraint-name-not-read-back-*`・`mermaid-unnamed-relationships-not-reported`）・`FormatRoundTripTests`（形の行の告知の期待＝`mermaid-quoted-constraint-label-*`・`mermaid-plain-constraint-name-not-read-back-*`・`mermaid-primary-key-order-*`・`mermaid-omissions-*`・`dbml-omissions-*`・`mermaid-unique-on-*`・`dbml-primary-key-child-column-is-carried`・`excel-pairless-relationships` ほか）。
- 外部キー・一意制約を DB に作らない指定（`LogicalConstraint`）：DBML と同じ（下の「DBML の欠落」）。
- グラフ保存の対象にしない印（`GraphSaveExclusion`）：DBML と同じ（下の「DBML の欠落」）。
- 同期の対象にしない表の印（`SyncExclusion`）：DBML と同じ（下の「DBML の欠落」）。
- 取込の規則で決まる 3 つ（制約名・推論される列ペア・主キー列の外部キーの印）は、出力を `MermaidImporter.Parse` で実際に取り込み直し、書いた順に表・列・リレーションを突き合わせて判定する（取込の規則を出力側へ写さない）。取り込み直しは `DetectOmissions` の 1 回の呼び出しにつき多くとも 1 回（`Lazy` で 3 判定が共有し、要る判定が無ければ取り込まない）。取込が失敗する図は、名前と印は戻らない側・推論されるペアは無い側へ倒す。

### DBML の欠落（9 種）
- DBML はテーブル説明を標準 `Note:` 行、制約名を名前付き Ref（`Ref 名前: …`）、参照アクションを Ref 行の端点の後ろの設定ブロック（`delete` / `update`）で往復対応している。
  - 既定 NoAction は出力を省略し、DBML の `restrict` は取込で NoAction へ倒れる。
  - 出力は DBML 標準の記法だけ（`@dbml/core` が読める）。素の名前は ASCII の英数字・アンダースコアだけで、それ以外は日本語も引用する。
- 欠落になるのは次の 9 種だけ。
  - メモ：`Note` を説明に使うので、独自拡張なしには載せられない割り切り。
  - 名前付きクエリ。
  - どのリレーションの子側の列でもない列の外部キー印：DBML に列単独で印を付ける設定が無い。判定は `DbmlExporter.HasForeignKeyMarkerOutsideRelationships`。
  - 計算列。
  - DB が採番する列。
  - 端点の列を書けないため `Ref` 行を出さないリレーション：列ペアの無い 1 対 1・1 対多（先頭列で代用すると、取込が定義していない外部キーを作る）、列の無いテーブルにつながる多対多。出すかの判定は出力と告知が `DbmlExporter.ResolveEndpointColumns` を共有する。
  - 外部キー・一意制約を DB に作らない指定（`LogicalConstraint`）：記法が無いので論理の制約は本物の制約として書き出し、取込は本物として読む。判定は Model の `LogicalConstraints.HasAny`（図に論理のリレーションか論理の一意制約がある）で、Mermaid と共有する。エンジンでは面 `LogicalRelationship`・`LogicalUnique` が告知に対応し、DBML・Mermaid は運ばない面として宣言しない（告知する形式の規則）。ガード：`FormatRoundTripTests`（形の行 `logical-relationship-carried-by-excel-reported-by-dbml-mermaid`・`logical-unique-carried-by-excel-reported-by-dbml-mermaid`＝リレーションだけ・一意制約だけの図の両方で告知する）。
  - グラフ保存の対象にしない印（`GraphSaveExclusion`）：記法が無いので書き出さず、取込は印の無いリレーションとして読む。判定は Model の `GraphSaveExclusions.HasAny`（図に印のあるリレーションがある）で、Mermaid と共有する。エンジンでは面 `GraphSaveExcluded` が告知に対応し、DBML・Mermaid は運ばない面として宣言しない。ガード：`FormatRoundTripTests`（形の行 `graph-save-exclusion-carried-by-excel-reported-by-dbml-mermaid`）。
  - 同期の対象にしない表の印（`SyncExclusion`）：記法が無いので書き出さず、取込は印の無い表として読む。判定は Model の `SyncExclusions.HasAny`（図に印のある表がある）で、Mermaid と共有する。エンジンでは面 `SyncExcluded` が告知に対応し、DBML・Mermaid は運ばない面として宣言しない。ガード：`FormatRoundTripTests`（形の行 `sync-exclusion-carried-by-excel-reported-by-dbml-mermaid`）。

## 一意制約・主キーの順序・列ペアの入出力
モデルの規則は `src/QuickER.Model/CLAUDE.md`「一意制約」「主キーの順序の出力判定」「リレーションの列ペア」。ここでは各形式での扱いだけを置く。

### 一意制約
- DBML：単一列無名は列設定 `unique`、複合／名前付きは `Indexes { … [unique, name: …] }`。往復できる。
- Mermaid：**単一列制約のみ** UK。複合は構文が無く非出力の割り切り。
- Excel/HTML 定義書：キー列 `UQ{n}`、同番＝同一制約で複合を表現する。Excel 取込は制約名が落ちて合成名になり、構成列は列の並び順になる。マージ取込では、構成列の集合が同じ現在図の制約から順序と名前を引き継ぐ（`TableDefinitionMergePostProcessor`）。

### リレーション一覧の列と書式バージョン（Excel 定義書）
- リレーション一覧の列は `TableDefinitionDocumentLayout` の `Relationship*Column` の定数だけで指す（No・制約名・子の表・子の列・親の表・親の列・関係・ON DELETE・ON UPDATE・DB の制約・グラフ保存・備考の 12 列。書き出し・取込・印刷範囲が同じ定数を読む）。HTML 定義書のリレーション一覧も備考を除いて同じ並びで、DB の制約・グラフ保存の列を持つ。
- 書式バージョン（`FormatVersionValue`＝`3`）は、取込がこの値のときだけ読む。新しい値は `TableDoc_NewerFormat`、古い値・無い・整数でない値は `TableDoc_OlderFormat`（無いときは `TableDoc_FormatVersionNone` を添える）で断る。古い書式は列の位置が違うので、読むと ON DELETE の列を関係として読むなど黙って別の意味になる。列を動かす変更は値を上げる。ほかのアプリで保存し直したブックは書式バージョン（定義された名前）を失うことがあり、そのときも断る。
- ON DELETE・ON UPDATE は空欄を NO ACTION、`ForeignKeyReferentialAction.TryParse` が読む表記（大文字小文字・`_`・`-` のゆれ）を読み、ほかの値は行と列を名指しして断る（`TableDoc_RelUnknownReferentialAction`）。DB・DBML の取込は `Parse` で読めない値を NO ACTION として読む（定義書だけが利用者の手書きを受けるので断る）。打ち間違いを NO ACTION へ倒すと、CASCADE のつもりの外部キーが黙って NO ACTION になる。
- ガード：`FormatRoundTripTests`（規則の行 `excel-rule-newer-format-version-is-rejected`・`excel-rule-format-version-is-rejected-null`・`excel-rule-format-version-is-rejected-empty`・`excel-rule-format-version-is-rejected-v2`・`excel-rule-format-version-is-rejected-v2-previous`・`excel-rule-format-version-is-rejected-v1`・`excel-rule-format-version-is-rejected-v0`・`excel-rule-unknown-referential-action-is-rejected-on-delete`・`excel-rule-unknown-referential-action-is-rejected-on-update`・`excel-rule-empty-referential-action-reads-no-action`・`excel-rule-referential-action-spelling-variants-are-read-underscore-hyphen`・`excel-rule-referential-action-spelling-variants-are-read-lower-space`／形の行 `excel-html-user-order`）・`ForeignKeyReferentialActionTests`。

### 入力規則とオートフィルター（Excel 定義書）
- リレーション一覧の関係・ON DELETE・ON UPDATE・DB の制約・グラフ保存の列とテーブル一覧の同期の列は、取込が読む値だけのリストの入力規則（Stop・空欄を許す）を持つ。詳細シートの必須の列は出力のカルチャの必須の記号 1 つのリスト（Warning。取込は空でなければ必須と読むので、ほかの記号も確かめた上で入れられる）。範囲はデータの開始行からシートの最終行まで（行を足しても効く）。値は取込と同じ出どころ（`ForeignKeyReferentialAction` の全値の `ToSqlText`・関係の表記・`TableDefinitionDocumentLayout` の語）から作る。
- 関係の列は文字列の書式（`@`）にする。標準の書式のセルに `1:1` を入れると Excel が時刻に読み替え、取込が関係の表記として断る（入力規則のリストから選んでも同じ）。書式は列のスタイルで付ける（シートの最終行までの範囲に付けると ClosedXML がセルごとに書き、書き出しが 1 回数秒になる）。
- テーブル一覧・リレーション一覧・詳細シートは見出しの行からデータの最終行までのオートフィルターを持つ（データが無ければ見出しの行だけ）。並べ替えたブックを取り込むと、列の並びは並べ替えた後の行の順になる。
- ガード：`FormatRoundTripTests`（形の行 `excel-exported-workbook`＝入力規則の範囲・値・扱い・空欄、文字列の書式の列、4 つのシートのオートフィルターの範囲・`excel-filter-covers-header-row-without-data`）。mutation 実証済み。

### 論理の制約（Excel 定義書）
モデルの規則は `src/QuickER.Model/CLAUDE.md`「論理の制約（LogicalConstraints）」。Excel 定義書は論理の印を運ぶ。
- リレーション一覧：DB の制約の列（`TableDefinitionDocumentLayout.RelationshipDbConstraintColumn`＝10 列目・見出しは resx の `TableDoc_Header_DbConstraint`）に、言語に依らない語で DB に作らないリレーションは `Logical`（`LogicalConstraintCellValue`）、作るものは `Physical`（`PhysicalConstraintCellValue`）を書く。取込は空欄と `Physical` を偽・`Logical` を真で読み（大文字小文字を区別しない）、ほかの値は行を名指しして断る（`TableDoc_RelUnknownConstraintKind`。読み捨てると DB に作らないつもりの外部キーを DB に作る）。
- 外部キー：子の列のキー欄に、本物と同じ連番で論理のリレーションは `LFK{n}`、本物は `FK{n}` と書く（`TableDefinitionContentBuilder.BuildForeignKeyLabels`。HTML 定義書も同じ部品を通す）。取込は前に文字が続くラベルを読まず（`XFK1`・`XLFK1`。`LFK1` の中の `FK1` も同じ判定）、ラベルのある列にリレーション一覧のリレーションがあるとき、`LFK{n}` なのに論理のリレーションが無い・`FK{n}` なのに本物が無いなら、テーブル・行・ラベルを名指しして断る（`TableDoc_ForeignKeyLogicalMismatch`）。リレーションの無い列のラベルは外部キーの印として読むだけ。片方だけ書き換えたブックを読むと、利用者が見たキー欄と違う DB の制約を作る。
- 一意制約：キー欄に本物と同じ連番で `LUQ{n}` と書く（`TableDefinitionContentBuilder.BuildUniqueConstraintLabels`。HTML 定義書も同じ部品を通すので `LUQ{n}` になる）。取込は前に文字が続くラベルを読まない（`LUQ1` の中の `UQ1`・`XUQ1`）。同じ番号を `UQ{n}` と `LUQ{n}` の両方で書いたシートは断る（`TableDoc_UniqueConstraintMixedLogical`）。
- マージ取込は印を運ぶ取込として取込の印を採る（`DiagramImportService.MergeTableDefinition`。`src/QuickER.Provider/CLAUDE.md`「論理の制約と差分」）。
- ガード：`FormatRoundTripTests`（形の行 `logical-relationship-carried-by-excel-reported-by-dbml-mermaid`＝10 列目に見出しと `Logical`・`Physical`、キー欄の `LFK1`・`FK2`・`logical-composite-relationship-labels-every-child-column-in-excel`・`logical-unique-carried-by-excel-reported-by-dbml-mermaid`／規則の行 `excel-rule-logical-cell-is-read-ignoring-case`・`excel-rule-cleared-logical-cell-reads-real-relationship`・`excel-rule-unknown-db-constraint-value-is-rejected`・`excel-rule-lfk-label-with-real-relationship-is-rejected`・`excel-rule-fk-label-with-only-logical-relationship-is-rejected`・`excel-rule-lfk-label-without-relationship-reads-foreign-key-marker`・`excel-rule-fk-after-other-letter-is-not-read`・`excel-rule-luq-label-reads-logical-unique`・`excel-rule-uq-after-other-letter-is-not-read`・`excel-rule-same-number-as-uq-and-luq-is-rejected`）・`FormatMergeTests`（行 `merge-excel-logical-flags-carried-by-workbook-are-kept`・`merge-excel-logical-flags-cleared-in-workbook-replace-current`・`merge-excel-logical-flags-set-in-workbook-are-taken`）。C# リバースも印を運ぶ（属性の `IsLogical = true`。`src/QuickER.CodeGen.CSharp/CLAUDE.md`「グラフ保存が辿る子と論理の制約の印」）。

### グラフ保存の対象にしない印（Excel 定義書）
モデルの規則は `src/QuickER.Model/CLAUDE.md`「グラフ保存の対象にしない印（ExcludeFromGraphSave）」。Excel 定義書は印を運ぶ。
- リレーション一覧：グラフ保存の列（`TableDefinitionDocumentLayout.RelationshipGraphSaveColumn`＝11 列目・見出しは resx の `TableDoc_Header_GraphSave`）に、言語に依らない語でグラフ保存の対象にしないリレーションは `Excluded`（`GraphSaveExcludedCellValue`）、対象にするものは `Included`（`GraphSaveIncludedCellValue`）を書き、多対多は空欄で書く（多対多では印が効かない。`TableDefinitionContentBuilder.GetGraphSaveCellText`。HTML 定義書も同じ）。取込は空欄と `Included` を偽・`Excluded` を真で読み（大文字小文字を区別しない・多対多でも読む）、ほかの値は行を名指しして断る（`TableDoc_RelUnknownGraphSave`）。
- 多対多のリレーションが保つ印は Excel の往復で消える（形式の往復のエンジンの面 `GraphSaveExcludedManyToMany`。Excel のアダプタが運ばない面として宣言し、DBML・Mermaid はグラフ保存の印の告知で説明する）。
- マージ取込は図だけの印を運ぶ取込として取込の印を採る（`DiagramImportService.MergeTableDefinition`＝引数 `database` が `null`。`src/QuickER.Provider/CLAUDE.md`「論理の制約と差分」）。C# リバースも印を運ぶ（子の側のナビゲーションの cascade の `false`。`src/QuickER.CodeGen.CSharp/CLAUDE.md`「グラフ保存が辿る子と論理の制約の印」）。
- ガード：`FormatRoundTripTests`（形の行 `graph-save-exclusion-carried-by-excel-reported-by-dbml-mermaid`＝11 列目に `Excluded`・`Included`、見出しの最後の列が備考・`graph-save-exclusion-on-many-to-many-is-blank-in-excel`／規則の行 `excel-rule-graph-save-cell-is-read-ignoring-case`・`excel-rule-cleared-graph-save-cell-reads-included-relationship`・`excel-rule-hand-written-excluded-on-many-to-many-is-read`・`excel-rule-unknown-graph-save-value-is-rejected`）・`FormatMergeTests`（行 `merge-excel-graph-save-flag-carried-by-workbook-is-kept`・`merge-excel-graph-save-flag-cleared-in-workbook-replaces-current`）。

### 同期の対象にしない印（Excel 定義書）
モデルの規則は `src/QuickER.Model/CLAUDE.md`「同期の対象にしない印（ExcludeFromSync）」。Excel 定義書は印を運ぶ。
- テーブル一覧：同期の列（`TableDefinitionDocumentLayout.SummarySyncColumn`＝4 列目・備考の前・見出しは resx の `TableDoc_Header_Sync`）に、言語に依らない語で同期の対象にしない表は `Excluded`（`SyncExcludedCellValue`）、対象にする表は `Included`（`SyncIncludedCellValue`）を書く（`TableDefinitionContentBuilder.GetSyncCellText` の 1 か所。HTML 定義書のテーブル一覧も同じ関数で書く）。取込は空欄と `Included` を偽・`Excluded` を真で読み（大文字小文字を区別しない）、ほかの値は行を名指しして断る（`TableDoc_SummaryUnknownSync`。読み捨てると同期の対象にしないつもりの表を同期する）。列を足したので書式バージョンを 3 へ上げた。
- マージ取込は図だけの印を運ぶ取込として取込の印を採る（`DiagramImportService.MergeTableDefinition`＝引数 `database` が `null`。`src/QuickER.Provider/CLAUDE.md`「論理の制約と差分」）。C# リバースも印を運ぶ（クラスの `[ExcludedFromSync]`。読み方は規則の行 `csharp-rule-sync-exclusion-*`）。
- ガード：`FormatRoundTripTests`（形の行 `sync-exclusion-carried-by-excel-reported-by-dbml-mermaid`＝D 列に `Excluded`・`Included`、見出しの最後の列が備考、HTML の見出しの並び／規則の行 `excel-rule-sync-cell-is-read-ignoring-case`・`excel-rule-cleared-sync-cell-reads-included-table`・`excel-rule-unknown-sync-value-is-rejected`）・`FormatMergeTests`（行 `merge-excel-sync-exclusion-carried-by-workbook-is-kept`・`merge-excel-sync-exclusion-cleared-in-workbook-replaces-current`・`merge-excel-sync-exclusion-set-in-workbook-is-taken`・`merge-csharp-sync-exclusion-carried-by-code-is-kept`・`merge-csharp-sync-exclusion-cleared-in-code-replaces-current`・`merge-csharp-sync-exclusion-set-in-code-is-taken`）。

### 主キーの順序
- DBML：順序が列の並びと食い違うテーブルだけ、主キーを列の `pk` でなく `Indexes` 先頭の `(列, …) [pk]` で書く。取込は `[pk]` 索引を構成列と順序として読む（一意制約は作らない・索引の名前は捨てる）。列の `pk` と集合が違う／`[pk]` 索引が 2 つ／索引内の同じ列の重複は、行を名指しして断る。
- Mermaid：順序の構文が無いので `ExportOmissionKind.PrimaryKeyOrder` で告知する。
- Excel：順序を運ばない（docs へ明記）。マージ取込は C# リバースと同じ規則で現在図の順序を引き継ぐ（`TableDefinitionMergePostProcessor`）。
- 順序を載せるか欠落として告知するかの判定は `Entity.GetReorderedPrimaryKeyColumnNames()` だけ（出力に載せるかの判定は、C# 生成の `[DbTableMeta].PrimaryKeyOrder`・DBML の `[pk]` 索引・Mermaid の告知の 3 箇所が共有する。同じ関数を、要約の `Primary key order:` 行を出す 2 ホスト〔`ErDiagramDynamicTools`＝内蔵チャット・`DocumentErDiagramToolHost`＝MCP〕とモックのスキーマの書き出し〔`MockSchemaSerializer`〕も呼ぶ）。ガード：`FormatRoundTripTests`（DBML の往復＝形の行 `dbml-reordered-primary-key`・列順どおりは出力不変＝形の行 `dbml-primary-key-in-column-order-*`・他ツール形式＝規則の行 `dbml-rule-primary-key-index-only`・`dbml-rule-primary-key-same-set-in-both-places-uses-index-order`・断る 4 条件＝規則の行 `dbml-rule-primary-key-conflicting-sets-are-rejected`・`dbml-rule-two-primary-key-indexes-are-rejected`・`dbml-rule-duplicate-column-in-primary-key-index-is-rejected`・`dbml-rule-primary-key-index-unknown-column-is-rejected`・Mermaid の告知＝形の行 `mermaid-primary-key-order-*`）。

### 複合外部キー・制約名
- DBML：複合 Ref 構文 `Ref: p.(a,b) < c.(x,y)` を出力し、取込む。取込の列再推論は廃止で、Ref 行の列名が正本。不整合行はペアだけ破棄する。
- Excel/HTML 定義書：列セルをカンマ区切りの複数列表記にする。`FK{n}` は複合の全構成子列に同番（`UQ{n}` と同流儀）。
- Mermaid：列構文が無いので出力は現状維持。取込推論は PK 全列ペア化へ統一。必須のラベルは制約名を運ぶ。
  - 名前の無いリレーションの出力値は `relates`（`MermaidExporter.UnnamedRelationshipLabel`）。
  - 引用つきや複数語・図の中で重複するもの・主キー/一意制約名と重なるものは採らない。採らなかった関係は、既定名が空いていれば名前なし、ふさがっていれば `UniqueForeignKey`。ガード：`FormatRoundTripTests`（形の行 `mermaid-unnamed-relationships-relates`／規則の行 `mermaid-rule-repeated-label-is-not-adopted` ほか `mermaid-rule-*` のラベルの行）。
- 「名前の無い関係の既定名がふさがっていれば一意化」は `ConstraintNames.NameUnnamedForeignKeys` が正本。Mermaid・DBML・Excel 定義書の 3 取込と C# リバースが共有する。明示された名前は重複していても変えない（PostgreSQL では外部キー名がテーブル単位で一意なため）。ガード：`FormatRoundTripTests`（形の行 `dbml-unnamed-relationships`／規則の行 `dbml-rule-same-pair-twice-without-names-second-gets-unique-name`・`dbml-rule-single-unnamed-ref-stays-unnamed`・`dbml-rule-named-ref*`・`excel-rule-hand-written-empty-names-second-gets-unique-name`／形の行 `excel-unnamed-same-pair`・`excel-single-unnamed`・`excel-named-row-takes-default`）・`FormatRoundTripTests`（形の行 `dbml-reordered-primary-key`・`dbml-unnamed-relationships`・`mermaid-unnamed-relationships-relates`／規則の行 `dbml-rule-primary-key-*`・`dbml-rule-same-pair-twice-without-names-second-gets-unique-name`・`mermaid-rule-*` のラベルの行）。

## DBML の取込：テーブルブロック内の行をキーワードだけでブロックと判定しない
- `records int` / `checks int` / `note varchar` という**列**が実在する。`^(checks|records)\b` や `^note\b` で判定すると、前者はブロックとみなされて**列が無言で消え**、後者は複数行 Note とみなされて**取込全体が失敗**する。
- エクスポートは列名を素の識別子で書く（これらの名前は引用符を要しない）ので、誤ると自分が書き出したファイルを読み戻せない。往復が壊れる。
- 見分け方は構文で行う。
  - **ブロック**は「キーワードのあと、設定の `[` より前に `{` がある」。`^(checks|records)\b[^\[\r\n]*\{` が、`records t(id) {` のように名前や引数を挟む形と、1 行で閉じる `checks { … }` の両方を拾う。列定義は `名前 型 [設定]` なので、`{` は `[` より後ろにしか来ない。
  - **複数行 Note** はキーワードの直後が `:` か `{`（`^note\s*[:{]`）。1 行の `Note: '…'` は手前の `TableNoteRegex` が先に食べる。
- 「行が `{` で終わる」で判定してはいけない。1 行で閉じるブロックを取りこぼして幻の列ができる。
- トップレベルの `^ref\b` はテーブルの外でしか当たらないので、同じ問題を持たない。
- ガード：`FormatRoundTripTests`（形の行 `dbml-keyword-column-names`／規則の行 `dbml-rule-single-line-skippable-block-is-not-a-column-*`）。mutation 実証済み。

## Excel 定義書の取込：名前が空の行
- テーブル一覧・リレーション一覧・詳細シートは、名前の無い最初の行を表の終わりとし、`TableDefinitionDocumentImporter.EnsureTableEndsAt` の 1 か所が、その行とそれより下の行の、表の列の範囲に値が無いことを確かめる。その行に値があれば名前が無いこと（`TableDoc_SummaryMissingTableName`・`TableDoc_RelMissingTableName`・`TableDoc_ColumnMissingName`）、下の行にあれば空の行の下に値があること（`TableDoc_ValuesBelowEmptyRow`＝シートと 2 つの行番号）で断る。
- No. の列（行の番号を振っただけ）・空白だけのセル・表の列より右の値は数えない。空の行を読み飛ばして続けることもしない（消した行が意図した削除かを決められない）。
- 確かめずに終わりにすると、中身だけを消した 1 行より下のテーブル・リレーション・カラムが黙って図から消える（出力は変えない）。
- 列数の定数（`TableDefinitionDocumentLayout` の `SummaryColumnCount`・`RelationshipColumnCount`・`DetailColumnCount`）は出力の表の列数と同じでなければならない。列を足して定数を直し忘れると、足した列だけの行を見落とす。
- ガード：`FormatRoundTripTests` の規則の行 `excel-rule-row-without-column-name-but-other-content-*`（3〜8 列目の 6 行）・`excel-rule-middle-row-without-column-name`・`excel-rule-row-with-only-number-ends-table` / `excel-rule-empty-row-ends-table`（No. だけの行とすべて空の行）と、`FormatRuleRows.ExcelRows.cs` の行（3 種類のシート × 消し方 × 消した行の位置、表の下と右に書いた値）と、形の行 `excel-exported-workbook` の Excel の出力の期待（出力の見出しの最後の列が定数と一致）。mutation 実証済み。
- 行・列・セルを消す・足す手（3 種類のシート × 手 × 位置）は `ExcelEditTests` が総当たりで流し、取込が断るか、見出しの下の値のとおりに読むかを見る。列の数と見出しの並びは出力したブックと照合する。いま別の図になる手は `ExcelEditKnownFailures`。

## 取込は主キーの列を NOT NULL で読む（Excel 定義書・C# リバース）
- Excel 定義書の取込（`TableDefinitionDocumentImporter.ReadColumns`）と C# リバース（`CSharpReverseParser`）は、列を組んだ直後に `column.IsNullable = ColumnNullability.AllowsNull(column)` で NULL 許容の印を決め直す。必須のセルが空の主キーの行・型に `?` の付いた主キーのプロパティ（`[Key] int?`。生成コードは出さず、手書きのコードだけが持つ）も NOT NULL になる。
- 判定は `ColumnNullability.AllowsNull`（`src/QuickER.Model/CLAUDE.md`「列の NULL 許容（ColumnNullability）」）の 1 つだけで、取込側に `&& !isPrimaryKey` の写しを書かない。DBML・Mermaid の取込は主キーを読んだ場所で NOT NULL にし、DB の取込は DB の主キーが NOT NULL。
- 外すと、図だけが NULL 許容の主キーを持ち、DDL と生成コード（NOT NULL で扱う）と食い違う。
- 出力（Excel・HTML 定義書の必須の欄）は図の印のまま書く（DBML の出力と同じく、正規化は取込の側）。NULL 許容の主キーの図は 1 周の往復で NOT NULL に揃い、以後は不動。
- 形式の往復のエンジンでは、Excel と C# リバースのアダプタが運ばない面 `PrimaryKeyNullability` を宣言する（DBML・Mermaid と同じ。マージも取り込んだ NOT NULL を採るので `MergeRestores` に入れない）。NULL 許容の主キーの現在図へのマージ取込は、印が変わるので置換の確認が出る（構造署名 `SchemaSignature` が `*NULL` / `*NOTNULL` を見る）。
- ガード：`FormatRoundTripTests` の規則の行 `excel-rule-primary-key-row-with-empty-required-cell-is-not-null`・`csharp-rule-nullable-key-property-is-not-null`（取込の 1 行を外すと赤）と、形の行 `mermaid-primary-key-order-*`（NULL 許容の主キーの図。Excel の宣言を外すと往復とマージの表明が赤）。mutation 実証済み。

## 往復する形式は自分の出力を読む（型の無い列・同じ列ペアの 2 本）
- 往復する形式（DBML・Excel 定義書）は、出力が書いた形を取込で断らない。断ると自分が書いたファイルを読み戻せない（告知する形式の Mermaid は、戻らないものを書き出しで告知する）。
- 型の無い列：DBML は空の引用の型 `""` で書き（`DbmlExporter.TypeName`）、取込は `""` を空の型として読む。型のトークンそのものが無い行は今どおり断る（`DbmlImporter.SplitNameAndType` が「トークン無し」を null で返して区別する）。Excel は型のセルを空で書き、取込は空の型として読む。Mermaid は占位語 `_`。
  - DBML の `""` を他のツールが受けることは、@dbml/core（dbml-parse）の master のソース（字句・構文・検証・解釈の 4 段）を静的に読んで確かめた。公開版での実行は未確認。
- 同じ表の組・同じ列ペアのリレーション行：Excel の取込は重複として断らず、1 行 1 本で読む（DBML・Mermaid と同じ）。名前の空いた 2 本目は `ConstraintNames.NameUnnamedForeignKeys`。
- ガード：`FormatRoundTripTests`（形の行 `mermaid-empty-data-type` の DBML・Excel・`mermaid-plain-constraint-name-not-read-back-duplicate` / `mermaid-unnamed-relationships-not-reported` の Excel／規則の行 `excel-rule-identical-relationship-rows-are-both-read`・型のトークン無しを断る `dbml-rule-parse-error-line-number`）。mutation 実証済み。

## 出力のエスケープ
- Mermaid / DBML の識別子・ラベルは `ExportTextSanitizer.Sanitize` を通す（`SqlComment.Sanitize` と同じ実装への 1 行委譲）。ガード：`FormatRoundTripTests`（形の行 `injection-names-with-new-line`・`injection-data-type-with-new-line`・`injection-description-with-new-line`・`injection-dbml-description-escape-*`・`dbml-backslash-constraint-names`）・`FormatRoundTripTests`（形の行 `injection-*`・`dbml-backslash-constraint-names`）。
- DBML のリテラルは `DbmlLiteral.Escape` / `Unescape` の対で扱う。
  - `\` 二重化 → `'` エスケープ。復元は左から 1 パスで行う（逐次 `Replace` にすると、解いた結果がもう一方のエスケープに見えて二重に解ける）。
  - 改行は空白へ畳む。複数行 Note の `'''` ブロックは `DbmlImporter` が行単位解析で非対応のため。

## 自動整列の共通の性質
- 4 つの整列（`AutoLayoutService` の `LayoutGrid`〔リレーション考慮〕・`LayoutTree`・`LayoutForceDirected`・`LayoutAppend`）は、図の形に依らず次を満たす。
  - 例外を出さない（空の図も）。
  - 決定的（同じ入力を 2 回流すと座標が同じ）。乱数を使わない。
  - 表の矩形（`Width` × `DisplayHeight`・間隔を足さない）が重ならない。
  - 置いた表は配置前の座標から動く（追記は新しい表）。追記は固定の表を動かさない。
  - 追記は新しい表を固定の群の下か右（占有面積の小さい側）へまとめて置き、固定の群に食い込ませない。
- 階層（`LayoutTree`。計算は `TreeLayout`）は、さらに次を満たす。親は `Relationship` の Source（参照される側）。
  - 循環に入らない線は、親が子より上の段になる。循環の中では、足すと循環になる線だけを逆向きにする。自己参照を除くどの線も、両端は違う段になる。
  - 多対多は親子が決まらないので、決まる線を全部採ってから、矛盾しない範囲で Source を上にする。先に採ると、外部キーの親が子の下に来る。
  - つながりの無い表は最後に並べる。
- 階層は、段を決めるだけの形にしない。向きをそろえると段を飛び越す線が増え、線は表の中心どうしを結ぶ直線なので、間の段の表に隠れて読めなくなる。そのため、飛び越す線の通り道を間の段に取り、横に長い段を折り返し、親のいない表を最も上の子のすぐ上まで下げる。
  - 通り道は隠れる線を減らすだけで、0 にはしない。表を線から離す調整は入れない（図が横に広がって交差が増え、大きな図では隠れる線も増える）。
  - 通り道の数には上限がある（`TreeLayout.MaxLanes`。超える塊では 1 本も取らない）。通り道は「線の数 × 飛び越す段の数」で増え、上限が無いと、段の深い図に長い線が多いとき整列が数秒終わらず画面が固まる。上限を時間でなく数で決めるのは、同じ図の結果を機械の速さで変えないため。
- 格子は親子の向きを見ない。並びの評価に向きの重みを足しても、親が左か上に来る線はほとんど増えない。
- 壊すと：同じ図を開くたびに配置が変わる、表が重なって読めない、追記で既存の配置が崩れる、親子の上下が線ごとに食い違う、長い線が表に隠れる、大きな図の整列で画面が固まる。どれもビルドは通る。
- ガード：`AutoLayoutScenarioTests`・`DiagramEdit/Layout`。
  - `Combo_KeepsCommonProperties`：図の形 23（`LayoutShapes`）× 整列の種類 4 の全組に共通の性質を当てる。階層の組には向きの性質（`LayoutMetrics.DirectionProblems`。循環の判定も製品の関数を呼ばない）も当てる。追記の組は、形ごとに宣言した置き場所（`LayoutShapes.AppendPlacementOf`）と実際の置き場所を照合する（下を選ぶ形と右を選ぶ形の両方を持つ）。
  - `Row_MeetsMetrics`：元のテストの図と閾値の行（交差数・占有面積・軸整列・中心の距離・Margin）。階層の部品（通り道・その上限・折り返し・横の位置寄せ・塊の詰め）は `tree-` で始まる行が 1 つずつ受ける。
- 座標そのものが仕様のもの（格子の並び・旧実装との一致・階層の段の中央寄せ・追記の近傍・説明込みの高さ・最適化のダイジェスト）は、個別のテスト（`AutoLayoutServiceTests`・`AutoLayoutAppendTests`・`AutoLayoutOptimizationTests`）が持つ。
