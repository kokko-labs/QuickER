# tests/QuickER.Tests/Docs

CLAUDE.md・docs・方言の宣言の整合ガード（依存図・フォルダ一覧を実体と機械照合、docs 索引・ライセンス文書のパリティ、docs の方言の表と宣言の照合、docs のクラス図と型の照合、docs のグラフ保存の図と早見表の照合、ワークフロー〔`.github/workflows`〕の照合）。
テストのフォルダ構成全体は、ルートの `CLAUDE.md` の索引に従う。

## docs の方言の表

docs の方言ごとの違いの表は宣言と一致する。表の直前の HTML コメントの目印 `<!-- dialect-table: 名前 -->` で探し、`DialectDocsTableTests` が英日の表を方言の宣言と照合する。表は `docs/database(.ja).md` の 14 個と、コード生成の説明書の 3 個（入口の `docs/code-generation(.ja).md` の 1 個と `docs/code-generation-columns(.ja).md` の 2 個）。

### 照合の共通規則

- 目印は英日それぞれ 1 回で、テストの登録表（`Tables`）と一致する。登録の無い表は照合されずに静かに嘘になる。
- 英日の同じ目印の表は、行数・列数と記号のセル（✅ と —）が一致する。語のセルは英日で比べない。記号のセルは、記号だけか、記号の後ろに括弧を 1 つ置いた形。
- 方言の並びは `DialectNames.All` の順のプロバイダの表示名。
- 英語の行見出しから宣言への対応表で、セルの ✅ / — を宣言と比べる。行の集合は対応表のキーと完全一致。
- 表や行を足すときは、同じ区切りで対応表を足す。宣言に無い事実は表に書かず、表と同じことを言う本文の文は消して、理由と注意の文だけを残す。
- 固定は `DialectDocsTableTests` の 22 テスト：`Markers_AppearOnceInEachLanguageAndAreRegistered`・`EnglishAndJapaneseTables_AgreeInShapeAndSymbols`・`DialectsFollowDialectNamesOrder`・`SymbolCells_AreBareOrFollowedByParentheses`、各表の照合（下に表ごとに挙げる）、`ImportWarningTable_CoversEveryWarningKind`。mutation 実証済み。Docs の外のテストが見ない件（取込の警告の表・モデル化する範囲の表・`DEFAULT` の行の括弧・接続の表の一部）は、この照合だけが見張る。

### docs/database(.ja).md

- `sync-capabilities`（検出される差分の節）：`SyncDialectCapabilities` の 14 行と、方言名で引く宣言 `CreateTableUniqueConstraints.DropsDuplicateColumnLists` の 1 行と、扱いの表の E7 `CrossSchemaForeignKey` の同期のマスが None かで引く 1 行（スキーマをまたぐ外部キー。どちらも能力のインスタンスから方言名を引いて同じ対応表に並べる）。「既存の表の変更を文で実行する」は `SupportsAlterColumn && SupportsForeignKeyAlter`（`TableRebuildDialects.Requires` が再構築の方言を決める式の否定）。単一列の `INTEGER` の主キーが NULL を採番の値に変える行は `SingleColumnPrimaryKeyReplacesNull("INTEGER")`。名前の範囲の 3 行は、計画が使う判定 `ConstraintNamesCollide` に別の表どうし・同じ表の組を渡した値（外部キーどうし・一意制約どうしと主キーと一意制約・同じ表の外部キーと一意制約）、制約名の大文字小文字の行は `ConstraintNamesDistinguishCase`、外部キーの定義の重複の行は `AllowsDuplicateForeignKeyDefinitions`。`SyncCapabilitiesTable_MatchesDeclarations`。
- `foreign-key-rebuilds`（主キーの同期の節）：12 行。付け直しの失敗で外れたまま残り得る＝`!TransactionalDdl`。列が空のときだけ通る変更の 2 行は `TypeKindChangeRequiresEmptyColumn` と `PrecisionDecreaseRequiresEmptyColumn`。表が空のときだけ通る NOT NULL の列の追加は `FillOfAddedNotNullColumn`（`int` の列の答えが `Refused`）、計算列が使う列の変更は `AlterColumnBlockedByComputedColumn`。外部キーを張ったまま可変長の列を伸ばせるのは `ForeignKeyColumnWidening` が `Refused` でない方言（MySQL の長さの頭の条件は括弧に書く）。`ForeignKeyRebuildTable_MatchesDeclarations`。
- `identifier-length-limits`（識別子の長さの上限の節）：行は方言。`IdentifierLengthLimit` の Unit / Max / TableFileNameMax / RepresentsSupplementaryCharacters と `TruncatesLongIdentifiers`。数・単位の語・長すぎる名前の語も英日で比べる。`IdentifierLengthLimitTable_MatchesDeclarations`。
- `import-warnings`（取込の警告の節）：行は警告の種別の集まり。種別を `SchemaImportWarningKinds.DefinitionKind` で種類へ写し、`UnsupportedTreatments` の取込の扱いが None でない方言に ✅。種類を持たない種別（範囲外の外部キー・表名と列名の衝突・ドットを含む表名・1 つの `CREATE` 文でない DB の定義）は、取込のコードが警告を出す方言をテストの定数で持つ。最後の列は、まとめて告げる種別（`IsAggregated`）だけが「取り込まず名前を並べる」。対応表が `SchemaImportWarningKind` の全種別を 1 回ずつ受け持つこと（網羅）も確かめる。`ImportWarningTable_MatchesDeclarations`。
- `imported-type-spelling`（取り込んだ型の表記の節）：行は方言。宣言の表記を `NormalizeTypeNotation` に通すと取込の表記になる（振る舞いの照合）。`ImportedTypeSpellingTable_MatchesNormalization`。
- `modeling-fidelity`（図がモデル化する範囲の節）：方言の列を持たない。取込・DDL・SQLite の再構築のセルの語を、種類の取込・DDL・同期（SQLite）の扱いの値から決める。セルが方言名を挙げるなら、扱いが None でない方言とちょうど一致。`ModelingFidelityTable_MatchesTreatments`。
- `same-type-spellings`（検出される差分の節）：行は方言。「同じとみなす」綴りの組は `AreSameType` が真、「差分のまま」の組は偽（振る舞いの照合）。`SameTypeSpellingsTable_MatchesAreSameType`。
- `referential-actions`（検出される差分の節）：行は方言。`SupportsOnUpdateAction` / `SupportsSetDefaultAction` と、扱いの表 E1・E2 の Ddl（— のセルは OmitWithAnnotation で注記を名乗る）と Diff（Fold の参照アクションだけを差分の列が名指しする）。`ReferentialActionsTable_MatchesDeclarations`。
- `column-alteration`（検出される差分の節）：照合順序は A4 の同期の扱いが Preserve。`DEFAULT` の保持と型の種類の変更の確認は `ChecksDefaultOnColumnTypeChange`。`DEFAULT` の行の括弧は、A2 の同期の扱いが Warning の方言だけが「DB が保つ」。`ColumnAlterationTable_MatchesDeclarations`。
- `descriptions`（説明の同期の節）：行は方言。`SupportsDescriptions` が偽の方言だけが取込元と書き方を — にし、BMP の列を空にする（E5 の Ddl が Annotation ならコメント行と書く）。BMP の列は `IdentifierLengthLimit.RepresentsSupplementaryCharacters`。取込元のコードスパンは方言の `*SchemaImporter.cs` に、書き方のコードスパンは説明つきの図の DDL に現れる。日本語のコードスパンは英語の同じ行と一致する。`DescriptionsTable_MatchesDeclarationsAndCode`。
- `unconvertible-types`（方言切替の節）：行は元の図の列の形、列は移行先の 5 方言。行見出しの方言の表示名の後ろのコードスパンを、その方言の型の見本として GUI の方言切替と同じ `DiagramTypeConverter.CreatePlan` に通す。同じ行の見本は移行先ごとに結果がそろう（そろわない見本を足すと赤）。✅ ⇔ 変換する（移行先が見本と同じ方言なら元のまま）。✅ の括弧のコードスパンは変換後の型。「NOT NULL lifted／NOT NULL を解除」⇔ `MakeNullable`。「up to 38 digits／38 桁まで」（数は `DiagramTypeConverter.CappedPrecision` から作る）⇔ `PrecisionCapped`。`UnconvertibleTypesTable_MatchesTypeConversion`。
- `target-limits`（方言切替の節）：行は上限を確かめる方言だけ（`DialectNames.All` の順の一部分＝向き `DialectRowSubset`）。各方言の `TryFormat` の境界を見る：文字列・バイナリは `名前(数)` を読んで上限ちょうどで true・1 つ超えで false、decimal の精度は (P,0) と (P+1,0)、スケールは下限と上限（「0 to the precision／0〜精度」は精度を超えるスケールを書き出さない）、小数秒はその方言が書き出せる時刻系の種類ごと。数は桁区切りのカンマを外して読み、英日の表をそれぞれ照合する。`TargetLimitsTable_MatchesTryFormatBoundaries`。
- `mysql-integers`（方言切替の節）：方言の列を持たない。MySQL の `TryParse` の正規型の種類を「中立の型」の語（Decimal は精度・スケールのコードスパン）と比べ、MySQL から SQL Server への `CreatePlan` の変換後の型を SQL Server の列のコードスパンと比べる。日本語のコードスパンは英語と一致する。`MySqlIntegersTable_MatchesTypeConversion`。
- `connection-settings`（接続の指定の節）：行は方言。列は接続先・既定のポート・方言固有の項目。`ConnectionSettingsTable_MatchesDialogAndFactories`。
  - 語のセル（Host／ホスト・File path／ファイルパス・Create new／新規作成・Authentication／認証方式・TrustServerCertificate・SSL Mode・not encrypted／暗号化されない）：語がある ⇔ `DbConnectionDialogViewModel` がその項目を出す（`ShowServerFields` / `ShowFilePath` / 同期の画面の `ShowCreateNewFile` / `ShowAuthMode` / `ShowTrustServerCertificate` / `ShowSslMode` / `ShowOracleEncryptionNote`。接続プロファイルの保存先は一時フォルダ）。
  - 「service name／サービス名」⇔ 接続文字列の組み立てが「データベース名」欄を EZConnect のサービス名に使う。認証方式の括弧の名前の並び ⇔ 接続ダイアログの認証方式の表示名（`DbConnectionDialogViewModel.AuthModes` の並び。英語の表は中立の resx、日本語の表は ja の resx の値）。既定のポートの数 ＝ `IDatabaseProvider.DefaultPort` ＝ ポートを空けた `BuildConnectionString` が使うポート（— ⇔ null）。
  - 「対応 DBMS」の版だけの表は、宣言で照合できないので目印を付けない（通信路の暗号化・取込の範囲の表と同じ）。

### コード生成の説明書（docs/code-generation(.ja).md・docs/code-generation-columns(.ja).md・docs/code-generation-queries(.ja).md）

- `query-type-tokens`（`docs/code-generation-queries(.ja).md` の型の名前の節）：行は型の名前（同じ答えの名前は 1 行にまとめる。型の種類を 1 回ずつ全部挙げる）・列は 5 方言。セルは `QueryTypeTokenResolver` の答えと全文で一致する：なる C# の型のコードスパン、引数なしで使えない型は「length required／長さが必要」（`decimal` は「precision required／精度が必要」）、使えない型は —。`QueryTypeTokensTable_MatchesResolver`。
- `csharp-types`（入口の `docs/code-generation(.ja).md` の DB 型と C# 型の対応の節）：行は方言ごとにまとまった行と最後のすべての方言の行（向き `DialectRowGroups`。方言は `DialectNames.All` の順に 1 つ残らず現れ、最後の行の見出しは「Any／共通」）。DB の型のセルの各コードスパンをその方言の型マッパー（`TypeMapper.ResolveColumnTypes`）に通し、C# の型のコードスパンが 1 つなら別名のすべてがその型へ写り、複数なら位置で組にする。「Left out／外す」⇔ `IsExcludedFromEditModel`。すべての方言の行は 5 方言とも `IsFallbackType` かつ `string`、ほかの行は代替の型でない。「`float(1)` to `float(24)`／〜」の範囲は端を照合し、範囲のすぐ外の型が同じ C# 型へ写らないことも確かめる。日本語のコードスパンと範囲の数は英語の同じ行と一致する。`CSharpTypesTable_MatchesTypeMappers`。
- `unbounded-binary`（`docs/code-generation-columns(.ja).md` の無制限バイナリ列の除外の節）：行は方言。除外する列のコードスパン ⇔ `IsUnboundedBinary` が真、除外しない列 ⇔ 偽。`(n)` は数へ置き換え、`(MAX)` のように括弧だけのコードスパンは同じセルの各型の後ろに付けて試す。`UnboundedBinaryTable_MatchesTypeMappers`。
- `database-numbering`（`docs/code-generation-columns(.ja).md` の DB が採番する列の節）：行は方言。`DatabaseNumberingTable_MatchesDeclarations`。
  - 値を拒む採番の ✅ ⇔ IdentityRejectingValues の `DialectDeclarations.CanOccur` ⇔ 方言切替が使う `IdentityColumnMarks.CanBeHeldBy`。✅ なら取込の扱いが MarkWithNotice、— なら「持てない」と「切替」を名乗る。
  - 値も受け付ける採番の ✅ ⇔ IdentityAcceptingValues があり得て取込の扱いが Notice。生成 DDL の注記の ✅ ⇔ IdentityRejectingValues の Ddl の扱いが Annotation。
  - 括弧のコードスパンは ✅ のセルだけに書き、その方言の `*SchemaImporter.cs` に現れる。日本語のコードスパンは英語の同じ行と一致する。

## docs のクラス図

docs の Mermaid のクラス図は、ランタイムと生成フィクスチャの型と一致する。図の直前の HTML コメントの目印 `<!-- class-diagram: 名前 -->` で探し、照合の表の行が型の反射と照らす。図は `docs/code-generation-extending(.ja).md` の「Extending the generated base classes／生成される基底クラスの拡張」節の 3 枚（`value-objects`・`entity-edit-model-mapper`・`repositories`）。
手で描いた継承の図は、型を改名・移動しても誰も直さないので、図の側を型と突き合わせる。

- 置き場所は照合の表の部分ファイル `tests/QuickER.Tests/TestSupport/Guards/ParityRows.ClassDiagrams.cs`（登録と照合は `ClassDiagramDocs`・図の読み取りは `ClassDiagramParser`・自己検査の入力は `ClassDiagramProbes`）。
- 図の書き方（読み取りが受ける形だけ。知らない行は行の番号つきの例外）：
  - 1 行目は `classDiagram`、`direction` は 1 回まで。類は `class Id`・`class Id~A, B~`・`class Id["名前#lt;A, B#gt;"]`（後ろに ` {` で本体を開いてよい）。本体は注記 `<<runtime>>`・`<<extension>>`・`<<generated>>` のどれか 1 つと、メンバー `名前(型 引数, …)$ 戻り値` だけ。.NET の型は本体を持たない。
  - 矢印は左向きの 4 種だけ：継承 `<|--`・実装 `<|..`（ラベルを付けない）と、型引数の制約 `<..`・プロパティ `<--`（型引数かプロパティの名前のラベルが要る）。宣言していない類への矢印・同じ Id の 2 回の宣言・同じ名前と型引数の数の 2 つの類は断る。
  - 英日の図は同じテキストにする（図は対訳しない）。
- 型の引き方（図の注記では引かない）：類を名前と型引数の数で引く。決めた .NET の 4 型（`INotifyPropertyChanged`・`INotifyDataErrorInfo`・`IEditableObject`・`ObservableCollection<T>`）・7 つのランタイムのパッケージでちょうど 1 つ（runtime）・フィクスチャの全部の候補が拡張面の規則に当たる（extension＝抽象クラスかインターフェイスで、直接の基底か直接のインターフェイスが同じ名前の Core の型か、クラスの直接の基底が拡張面）・それ以外は登録のフィクスチャでちょうど 1 つ（generated）。フィクスチャは名前空間 `QuickER.Tests.Generated` で始まる型で、名前空間の先頭 3 語でまとめる。
- 行（図ごとに 6 行と、全体の 3 行）：
  - `class-diagram-value-objects-edges` ほか `-edges`：継承と実装の矢印は、描いた類どうしの型の直接の関係（基底の型と、ほかの直接のインターフェイスが継がない直接のインターフェイス）と多重集合で一致する。正本はランタイムとフィクスチャの型の和で、.NET の型から出る関係は数えない。
  - `-runtime-edges`：両端がランタイムか .NET の型の矢印は、本物のランタイムのパッケージの型の関係と一致する（フィクスチャのインラインの写しだけで通らない）。
  - `-uniform`：ランタイムと拡張面の類は、その型を宣言するどのフィクスチャ・パッケージでも、描いた類への関係が同じ。描いていない型は見ないので、フィクスチャに型やリレーションが増えても行は変わらない。
  - `-nodes`：類の名前・定義の型引数の名前・注記が型と一致する。引けない類は「unresolved:」として名指しされる。
  - `-constraints-and-members`：制約とプロパティの矢印とメンバーは、型の制約・宣言した公開のプロパティ・宣言したメソッドにある（写しが正本の中。明示的な実装は最後の `.` の後ろの名前で比べる）。
  - `-ja-matches-en`：英日の図の行が同じ並び。
  - `class-diagram-markers`：docs の全部の Markdown の目印が登録とちょうど一致する（登録の無い図は照合されない）。
  - 自己検査の行 `class-diagram-parse-probe`（合成の図で読み取りの誤りを行の番号で名指しする）と `class-diagram-compare-probe`（実際の図を 1 か所ずつ壊した写しを、決めた照合だけが名指しする）。
- 図を足すときは、目印と `ClassDiagramDocs.Entries` の登録（下限の数とテーブルごとの型を引くフィクスチャ）を同じ区切りで足す。下限は図の今の数から決める（`-uniform` はフィクスチャの数で増えるので実測の値より低めに置く）。
- ガード：`ParityTests`（行 `class-diagram-value-objects-edges`・`class-diagram-entity-edit-model-mapper-edges`・`class-diagram-repositories-edges`・`class-diagram-markers`・`class-diagram-parse-probe`・`class-diagram-compare-probe`）・`parity:class-diagram-value-objects-edges`・`parity:class-diagram-value-objects-runtime-edges`・`parity:class-diagram-value-objects-uniform`・`parity:class-diagram-value-objects-nodes`・`parity:class-diagram-value-objects-constraints-and-members`・`parity:class-diagram-value-objects-ja-matches-en`・`parity:class-diagram-markers`・`parity:class-diagram-parse-probe`・`parity:class-diagram-compare-probe`。mutation 実証済み（docs の側は、矢印の種類・向き・欠け・類の改名・注記・型引数の名前・メンバー・制約とプロパティのラベル・ランタイムの矢印・右向きの矢印・目印の削除・日本語だけの変更のどれも、決めた行が赤。読み取りの側は、基底の型のインターフェイスを除かない・実装を継承と読む・拡張面の判定を外す・型引数の名前を図から取る・継承のラベルを断らない・1 つのフィクスチャの関係を落とす、のどれも赤）。

## docs のグラフ保存の図と早見表

`docs/code-generation-saving(.ja).md` の、保存の流れと書く順の図・断る形の図・早見表は、製品の答えと一致する。手で描くと、断る形を足すか変えたときに、通らない保存を通ると教えるか、通る保存を避けさせる。

- 目印：図は `<!-- flow-diagram: 名前 -->`、表は `<!-- save-table: 名前 -->`。置き場所は照合の表の部分ファイル `tests/QuickER.Tests/TestSupport/Guards/ParityRows.FlowDiagrams.cs`（登録と読み取りは `GraphSaveDocs`・自己検査は `GraphSaveDocsProbes`）。
- 図：英日で箱の Id・矢印・色分けの並びが同じ。断る箱の Id は登録（`Refusals`）と、テンプレートの `The graph cannot be saved`・`The save cannot be completed` で始まる例外の全部と、2 方向に一致する。断る文を足すと、登録と箱が無ければ赤になる。
- 早見表：マスの記号と決まった語は `GraphSaveAnswerTables` の答えと一致する。その答えは `GraphSaveAnswerTablesTests` が、マスごとの保存を 3 実装先で実際に流して確かめる。
  - 空のマスと、見出しの食い違いは赤。実装先で違うマスは注を付け、違いを受け持つテストの型を答えに書く。
- 図か表を足すとき・答えを変えるとき：答えの表 → 登録 → docs の英日を同じ区切りで直す。断る理由の説明の文は照合しないので、手で読み直す。
- ガード：`ParityTests`（行 `flow-diagram-markers`・`flow-diagram-graph-save-flow-ja-matches-en`・`flow-diagram-graph-save-refusals`・`flow-diagram-graph-save-refused-boxes`・`save-table-markers`・`graph-save-docs-probe`）・`GraphSaveAnswerTablesTests`。

## docs の Save フックの履歴の例

`docs/code-generation-saving(.ja).md` の `DocumentHistoryHook` の例は、`tests/QuickER.Tests.Integration/GeneratedRuntime/DocumentHistoryHook.cs` と同じコード（コメントと空白は比べない）。docs だけを直すと、確かめていないコードを利用者が写す。

- 動きは、フックを `AddScoped` で登録し、保存する側と同じスコープから解いて、QuickER 版と EF Core 版で確かめる。
- 例を変えるとき：テストのフック → docs の英日の順に、同じ区切りで直す。
- ガード：`ParityTests`（行 `save-hook-history-example-en`・`save-hook-history-example-ja`）・`SaveHookAdoSqliteRuntimeTests`・`SaveHookEfCoreSqliteRuntimeTests`。

## docs の生成が断る名前の表

`docs/code-generation(.ja).md` の「生成が断る名前」の 2 つの表は、名前を置いた図を生成へ流して出た診断と一致する。目印は `<!-- refused-names: single -->`（1 つだけで断る名前）と `<!-- refused-names: combinations -->`（組み合わせで断る名前）。
名簿から作ると、名簿と断る条件の食い違いが docs にも写るので、名簿は読まない。候補は、名前 × 出どころの総当たりが集めた列とテーブルの名前の全部と、その区切りを外して小文字にした綴り（`row_state` の `rowstate`。C# では大文字小文字だけ違う別の名前になり、断るかどうかが別に決まる）。

- 置き場所は照合の表の部分ファイル `tests/QuickER.Tests/TestSupport/Guards/ParityRows.RefusedNames.cs`（条件・組み合わせの登録と図の作り方は `RefusedNameDocs`）。
- 1 つだけで断る名前：条件（`Conditions`）を 1 つずつ満たした図で断る名前と、足さない図で断る名前の差が、「断るとき」のその行の名前とちょうど一致する。
  - 全部の条件を同時に満たした図（値オブジェクトも生成する）で断る名前とも一致するので、登録の無い条件でだけ断る名前が増えても赤になる。
  - パスカルケースの綴りとテーブルの複数形も、同じ条件で断ることを見る。
- 組み合わせで断る名前：例の片方だけなら診断が 0 件で、両方を置くと「重なる名前」を名指しするエラー（止まる）か警告になる。
- テーブルとほかのテーブルの組は、登録のほかに、クラス名の型紙（`FixedNameLevels.TableTemplates`）から候補を機械で作り、断るものがどれも「重なる名前」のどれかを名指しすることを見る。出力を足して新しいクラスができたときの、行の足し忘れが赤になる。
- 診断が名指しした名前は、書式に差し込まれた項目（`DiagnosticMatcher.Identify`）だけから読む。文の全部から読むと、書式の決まり文句に例として入っている名前（`OrderEditModel` など）まで名指しに数え、行の漏れが緑になる。
- 条件か組み合わせを足すときは、docs の英日の行と登録（英日の語・図の形）を同じ区切りで足す。「理由」の列は照合しないので、診断の条件を変えたら手で読み直す。
- ガード：`ParityTests`（行 `docs-refused-names-single`・`docs-refused-names-every-condition`・`docs-refused-names-spellings`・`docs-refused-names-single-ja-matches-en`・`docs-refused-names-combinations`・`docs-refused-names-combinations-cover-tables`・`docs-refused-names-combinations-ja-matches-en`）。docs の名前・条件・例・結果・目印を 1 か所ずつ崩す変異と、製品の断る条件を 1 か所ずつ外す・広げる変異で赤になることを確かめた。

## CLAUDE.md の照合

`ClaudeMdParityTests` は、ルートの `CLAUDE.md` の「機械照合できる一覧」（アーキテクチャ図の依存矢印・プロジェクトの網羅・テストフォルダ一覧・固定フィクスチャ一覧）が実リポジトリと一致することを固定する。
変更を能動的に書き換える動機が生まれない一覧（依存方向図の参照列挙・フォルダ列挙）の側を、実体と突合して陳腐化を止める。
次の書式を契約にするので、ルートの `CLAUDE.md` の書式を変えるときはこの契約とテストも更新する。

- アーキテクチャ図：「QuickER.Model」で始まる最初の素の ``` フェンスブロック。フェンスは開閉が対で現れるため、正規表現の単発マッチでなく行走査で開閉を対応付ける（単発で探すと直前ブロックの閉じフェンスを開きと誤認し、以降の切り出しがすべてずれる）。
- 依存矢印行：「QuickER.X → A, B, C」。参照列挙の終端は空白 2 個以上か行末。矢印を持たない行（はしご部・依存ゼロ宣言）は矢印照合の対象外。参照列挙は実 csproj の ProjectReference と過不足なく一致する。
- 全プロジェクト：`src/` 配下の全 `QuickER.*` プロジェクトが `CLAUDE.md` のどこかに登場する（図または本文。ランタイムパッケージ 7 種は図でなく「ランタイム配布」節の本文で説明されるため、全文を対象にする）。直後にプロジェクト名の続きが来ない出現を要求し（`QuickER.Runtime` が `QuickER.Runtime.Sqlite` の部分文字列として拾われる誤検出を避ける）、方言プロバイダの並記は「/ 短縮名」の形も正とする。
- テストのミラー一覧：`tests/QuickER.Tests/{A|B|…}/` の中括弧。横断フォルダは「横断フォルダは」を含む行のバッククォートの「`X/`」列挙。どちらも `tests/QuickER.Tests` の実フォルダと一致する。
- 固定フィクスチャの箇条：`- **テンプレート変更時は**` で始まる行から、次に行頭が `- ` の行の直前まで（途中の再生成コマンドのフェンスと、それに続く段落も本文に含む）。照合はこの本文に限る。`CLAUDE.md` 全体で探すと、別の節での言及で偶然通る。
  - `GeneratedFixture/` 直下の `*.g.cs` がすべて載っている。本体の生成物は「ファイル名」か「`.g.cs` を外した名前」のどちらでも載っていればよい（2 ファイル構成のフィクスチャは「本体＋`X.RemoteServer.g.cs` の 2 ファイル構成」と書く流儀のため）。ただし基底名の一致は直後が `.RemoteServer` でない出現に限る（サーバー側の記載だけで本体の記載漏れを見逃さないため）。`*.RemoteServer.g.cs` はフルのファイル名で書く。
  - `*FixtureDriftTests` がすべて載っている。`RuntimePackageSourceDriftTests` とサンプルのドリフトテスト（`EcOrderSampleDriftTests` / `EcOrderRemoteSampleDriftTests`）は別の文で扱うので照合しない。
  - 名前の一致は両側の識別子境界つきで見る。フィクスチャ名どうしが包含する（`SqlServerBinaryFixture.g.cs` ⊃ `BinaryFixture.g.cs`・`SqlitePortableFixture.g.cs` ⊃ `PortableFixture.g.cs`）ので、左境界が無いと別のフィクスチャの記載で本体の記載漏れが素通りし、右境界が無いと同じ箇条に残る別の記述（`ComputedColumnFixtureDriftTests` や `BinaryFixtureDefinition.Build()`）で一致してしまう。

`ClaudeMdReferenceTests` は、リポジトリの全 CLAUDE.md（ルートと領域のフォルダと、その詳細のファイル `CLAUDE.話題.md`。`bin` / `obj` / `.git` / `.claude`〔worktree のコピーがある〕/ `tasks` は探さない）が書いた名前の実在を固定する。
索引から詳細を指す書き方と、不変条件ごとにガードの名前を書く運用は、名前が古くなっても誰も気付かないので、書かれた側を実体と突き合わせる。

- テストの名前：末尾が `Tests` か `TestsBase` の識別子を拾い、`Prefix{A,B}Suffix` の中括弧の省略は展開する。tests/ の C# の型の宣言にあること。直前が `*` の名前（`*DdlGeneratorTests`）はパターンなので照合しない。`…ForTests` で終わる名前（`ResetForTests` など）は製品のテスト用メンバーなので拾わない。実装先をスラッシュで並べる省略は、最後の部分が別の名前に読まれるので、中括弧の形（`CrudParityRemote{AdoSqlite,EfCoreSqlite}RuntimeTests`）で書く
  - 名前の直後が `.cs` ならファイルの実在、`.メソッド名` ならそのクラスを宣言するファイルにメソッド名が現れること。メソッド名が `_` で終わるか直後が `*` なら前方一致
- 期待の行・シナリオの Id：ハイフンを含み、ハイフンで終わらないバッククォートの小文字の語のうち、最初のハイフンまでの語が行 Id の接頭辞の集合にあるもの。tests/ の C# ソースに現れること
  - 照合の本文には `ClaudeMdReferenceTests.cs` 自身と、生成器の作らない形の宣言のファイル（名前が `NotGenerated.cs` で終わるもの）と、分岐の軸の台帳の宣言のファイル（`BranchAxisLedgerEntries.cs`・`BranchAxisLedgerCandidates.cs`＝`BranchAxisLedgerChecks.IsDeclarationFileName`）を入れない（ファイルの名前の一致で外す）。どちらも行 Id を書くファイルで、入れると書いた Id がそのファイル自身に当たって実在に見える（宣言の受け持つ守りの照合は `tests/QuickER.Tests/TestSupport/CLAUDE.md`「作らない形の宣言」）。宣言とファイル名の照合には入れる
  - 接頭辞の集合は手で持たない。tests/ の C# ソースの文字列リテラル（補間・連結の先頭を含む）の先頭の、最初のハイフンまでの語から機械で作る（`ClaudeMdReferenceTests.RowIdPrefixesOf`）。表に新しい接頭辞の行を足せば、そのまま照合の対象に入る
  - この集合は表の行 Id より広い（Integration の表は QuickER.Tests から列挙できないので、行 Id の出どころであるリテラルから作る）。実質は「CLAUDE.md がバッククォートで名指すハイフンつきの小文字の語は、tests/ のソースに実在する」の照合になる。行 Id でない語（`paths-ignore` など）も、多くは tests/ のどこかに現れて実在の照合を通る
  - 接頭辞が当たるのに行 Id でない語（型表記の例・ワークフローの成果物の名前など）は、理由を添えて `ClaudeMdReferenceTests.NotRowIds` に置く。一覧の語が CLAUDE.md から消えるか tests/ に現れるようになったら赤になる
  - 長い行 Id の後ろ半分だけの略記（`swapped-pairs-lost` のような書き方）は、接頭辞が当たらず照合されないので、行 Id を全部書く
  - Id の多くは補間（`$"realdb-column-drop-{…}"`）か連結（`"realdb-pk-on-new-column-" + shape`）で組み立てるので、ハイフンで切った接頭辞（ハイフン 2 つ以上）が補間か連結の直前（`P{` / `P"`）に現れるか、接頭辞と残りの文字列リテラル `"S"` の両方が現れれば実在とみなす。組み立てる Id は接頭辞までしか照合できない
  - `*` を含む Id は、C# の文字列リテラルの形のどれか 1 つの全体と一致すれば実在とみなす。形はリテラル（普通・逐語・補間・raw）の中身で、補間の `{…}` と、リテラルに `+` で続く式を穴にする（続く式が文字列リテラルなら中身をそのままつなぐ）。名指しの `*` は穴を含むどの並びにも当たり、形の穴は小文字・数字の語 1 つ（形の先頭の穴を除く）か、同じ本文にあるハイフンを含む行 Id の形のリテラル 1 つ（`"user-trigger-sqlserver-" + kind + "-bulk"` の `-bulk` の側）に当たる。形の最後の穴で名指しの残りが `X*` なら、その穴は `X` で始まるリテラルか形の固定の先頭にも当たる（`$"map-sqlserver-{id}"` に呼び出し側が `"fractional-seconds-scale-…"` を渡す形）
    - 断片を本文のどこかにそれぞれ探す形だと、断片が別々のリテラルに散っていれば通り、表の行が消えても名指しが偶然通る。形として読めない組み立て（`Replace`・`string.Concat`・配列の Join）は、1 つの補間か `+` の連結へ書き直す
    - 接頭辞が行 Id の接頭辞の集合に無い語で始まる `*` の Id は、行の無い名指しとして名指しする（接頭辞ごと消えた表を指すパターンが照合されずに残らないため）。`*` で始まる Id（`*-shape` など）は、接頭辞を持たないので拾わない
    - Id でない語（`{方言}-386-…` のような書き方の例・ハイフンで終わる接頭辞の言及）は拾わない
  - この照合は tests/ の全ソースをつないだ本文で見るので、組み立てる Id が別の表の文字列で偶然通ることがある（`angle-*` が別の表の `angle-` で通っていた）。地図の名前かテストのクラスの名前に続けて書いた行 Id は、下の影響の地図の名前の項の照合が持ち主のソースだけでも見る。どちらにも続かない行 Id（「期待の行 `…`」「シナリオ `…`」・名前の無い列挙など）は、この全体の照合だけが見る
- CLAUDE.md と詳細のファイルへの参照：リポジトリのルートからの相対パスをバッククォートで囲む形（例：`src/QuickER.Provider/CLAUDE.md`「取込」・`tests/QuickER.Tests/TestSupport/CLAUDE.engines.md`「種の指紋」）。フォルダを書かない `CLAUDE.md` はルートの CLAUDE.md だけを指す。直後に続けた「」に見出しを書いたときは、そのどれもが、そのファイルの見出し（`#` の行）にあること。見出しの文字列には書式記号（`**`・バッククォート）を入れない
- 裸の名前（`ClaudeMdReferenceTests.BareNames_ExistInSourcesOrResources`）：バッククォートの中身の全体が Pascal_Pascal の形（先頭は大文字の後に小文字か数字、アンダースコアで区切った 2 語以上。クラスを付けないテストのメソッド名・resx のキーなど）の語は、src と tests の C# か resx のどこかに識別子として（左右が識別子の文字でなく）現れること。上のテストの名前の照合は `Class.Method` の形しか読まないので、クラスを付けない名指しはこの照合だけが見る（`FindMissingBareNames`）
  - 拾わない形：全部大文字の語（環境変数など）・`*` を含む語・`Class.Method_Name`（クラスを付けた形は上のテストの名前の照合の担当）・バッククォートの外の語。語のハイフン版（行 Id）は上の期待の行の照合が見る
  - 照合先は src と tests の C# と resx の全部で、`ClaudeMdReferenceTests.cs` 自身と `*NotGenerated.cs` も入れる（行 Id の照合の本文と違い、除かない）。裸の名前にはこのファイルのテストのメソッド名があり、外すと実在するメソッドが偽の赤になる。自己検査の架空の名前を CLAUDE.md に書くと通ってしまうが、書く動機が無いので許す
  - 除外の一覧は持たない（導入時に全 CLAUDE.md を試した結果、候補 187 語のうち実在しないのは消えたテストのメソッド名 1 語だけだった）。偽の赤が出たら、拾う形を絞るか、理由つきの除外を足す
  - 拾う形が空振りしない（候補が 0 件でない）ことも同じテストが見る
  - mutation 実証済み（右の境界を外す・左の境界を外す、はどちらも自己検査が赤。拾う形を全部大文字まで広げる、は本物の照合と自己検査の両方が赤。拾う形が何にも当たらなくする、は空振りの検知と自己検査が赤。直す前の CLAUDE.md では消えたテストのメソッド名 1 語だけで赤）
- 影響の地図の名前（`ClaudeMdReferenceTests.MapNames_ExistInImpactMap`）：バッククォートの中身の全体が守りの名前の形のもの（エンジンの部分は `{エンジンの ID}/{部分}`＝ID は `EngineIds.All`・部分は大文字で始まる英数字、単体の表は `table:` ＋英字で始まる英数字、規則・照合・文言の行は `rule:` / `parity:` / `english:` / `phrase:` ＋小文字・数字・ハイフン）を拾い、地図と同じ関数（`ImpactMapSources.Protections` の名前）に実在すること。前置きは `ProtectionNames` の 1 か所で、地図を作る側と同じものを使う（地図の Markdown を読み直さない・写しを作らない）
  - 形で拾うので、パスの断片（`CodegenConfig/Judges/`・`GeneratedRuntime/`）・書式の説明（`rule:{Id}`）・ID でない語（`Gui/Services`）・バッククォートの外の名前は拾わない。テストのフォルダの名前がエンジンの ID と同じもの（`CodegenConfig`）のパスは、末尾に `/` を付けるか親のフォルダから書く（`CodegenConfig` と `/` と大文字で始まる名前だけのパスは地図の名前と区別できない）
  - 地図の名前かテストのクラスの名前の直後の（…）の中と「の行 `a` / `b`」に書いた行 Id は、その持ち主のテストのソースに現れること（`ClaudeMdReferenceTests.FindForeignRowIds`）。行 Id の拾い方は上の期待の行と同じで、組み立てる Id は持ち主のソースの中で組み立てていればよい。続きの読み方は地図の名前もクラスの名前も同じ 1 つ
    - 「の」と最初のバッククォートの間には、句読点・空白・括弧・区切り（`・`・`/`・「」）を含まない 10 字以内の修飾を置いてよい（「の規則 `x`」「の形の行 `x`」「の `x`」も続きとして読む）。修飾に区切りのある続き（「の閉包・同期計画の行 `x`」）と、名前の直後に `・` で並べた語は続きとして読まない
    - 地図の名前の持ち主は、その守りのテストのソース（部分ファイルとフォルダを広げたもの・`ImpactMapSources.OwnsRowId`）。テストのソースを持たない守り（規則・照合・文言の行）に続く行 Id は照合しない
    - テストのクラスの名前（上のテストの名前と同じ拾い方・`Class.Method` も含む）の持ち主は、そのクラスを宣言するファイル（部分ファイルを広げたもの）をテストのソースに含む守り。行は表のファイルにあり、テストのクラスは表を流すだけのことが多いので、宣言するファイルだけでは表を流すクラスの行が照合できない
    - 1 つのクラスが複数の守りに入るとき（`FormatRoundTripTests`＝FormatRoundTrip の 4 部分・`BackendParityRuntimeTests`・`DocumentFileTests`）は、どれかの守りが `OwnsRowId` で持てば合格。守りのソースの和集合には当てない（守りをまたいだ偶然の組み立てを通さない）
    - どの守りにも属さないクラスは、宣言するファイル（部分ファイルを広げたもの）だけで照合する。表を別のファイルに置く手書きの表は、単体の表の台帳（`TableRegistry`）に載せて守りにする（`QueryToolFormatterRows`）
    - 中括弧の省略（`SyncSupport{AdoSqlServer,RemoteAdoSqlServer}FixtureRuntimeTests`（行 …））に続く行 Id は、展開したクラスの組のどれかが持てば合格
    - 組み立てる Id が持ち主のソースで読めないときは、ソースに接頭辞まで読める文字列を置く（`ChatMarkdownRows` の要素ごとの接頭辞は末尾のハイフンまで書く）か、表に渡す幹（`MockRunnerRows` の `BothTargets` の `id`）を書く
  - 地図の名前を 1 つも拾わないと赤（拾う形の空振りを止める）
- 自己検査（`Checker_ReportsFictitiousNamesIdsAndLinks`）が、架空のテストの名前・メソッド・ファイル・Id・パス・見出し・地図の名前・別の守りの行・テストのクラスの名前に続く別の本文にだけある行・修飾つきの続きの別の守りの行・中括弧の組のどれも持たない行・照合先に識別子として現れない裸の名前（左右の境界つき・同じ語は 1 回だけ）を名指しすることと、パターン・前方一致・組み立てる Id・`…ForTests` のメンバー・地図の名前に似た語・続けて書いていない行・組の片方だけが持つ行・修飾に区切りのある続き・知らないクラス・全部大文字の語・`*` を含む裸の語・`Class.Method_Name`・バッククォートの外の語を名指ししないことを固定する。mutation 実証済み（地図の名前は、架空の名前を書く・台帳の部分を改名する・別の守りの行を続ける、のどれも赤。クラスの名前は、別のファイルにだけある行を続ける・守りの引き当てを外す・組を最後の名前だけにする・修飾を読まない・クラスの名前を読まない、のどれも赤）

### src・ワークフロー・スクリプト・生成テンプレートの名指し

- src の XmlDoc・コメント、`.github/workflows`・`scripts`・生成テンプレート（`*.scriban`）が名指すテストの名前と行 Id も実在する。テストを改名したり表の行へ移したりすると、CLAUDE.md と同じく古いまま残る（テストのクラスを表の行へ移したとき、src の XmlDoc 5 か所と Integration のテストの名前の古い形 3 か所が残っていた）。
- 照合はソースの規則の表の禁止の規則 4 つ（範囲ごとに 1 行：`comment-test-names-src`・`comment-test-names-templates`・`comment-test-names-workflows`・`comment-test-names-scripts`）で、読み方は上の `ClaudeMdReferenceTests.FindMissingTestNames`・`ClaudeMdReferenceTests.FindMissingRowIds` をそのまま使う（写しを作らない。書式の契約を変えると両方に効く）。
  - C# のソースはコメント（`//`・`///`・`/* */`。条件コンパイルのどの分岐も読む）だけを読む。ワークフロー・スクリプト・テンプレートは本文の全部を読む（テストの絞り込みの文字列もテストの名前を書くので）。
  - 行 Id は「行」の直後に書いたものだけを拾う（`行 xxx-yyy`・`行 <c>xxx-yyy</c>`・``行 `xxx-yyy` ``）。
  - 既知の一覧は空（例外を持たない）。
- ガード：`SourceRuleTests`（規則 `comment-test-names-src`・`comment-test-names-templates`・`comment-test-names-workflows`・`comment-test-names-scripts`／自己検査の行 `comment-test-names-src-forms`・`comment-test-names-src-inactive-branch`・`comment-test-names-workflows-forms`）・`rule:comment-test-names-src`・`rule:comment-test-names-templates`・`rule:comment-test-names-workflows`・`rule:comment-test-names-scripts`・`ClaudeMdReferenceTests.Checker_ReportsFictitiousNamesIdsAndLinks`。mutation 実証済み（src の XmlDoc に消えたクラスの名前を戻す・ワークフローに架空の名前を足す、のどちらも赤）。

### CLAUDE.md の外からの見出しの名指し

- CLAUDE.md の外が名指す CLAUDE.md と詳細のファイルは、ファイルと見出しが実在する。節を詳細のファイルへ移したり見出しを変えたりしたときに、CLAUDE.md の中の名指しだけを直すと、コメントの側が古いまま残る（導入時に、切れた見出しが 19 か所、フォルダの分からない名指しが約 30 か所あった）。
- 照合はソースの規則の表の禁止の規則 5 つ：`comment-claude-md-headings-src`・`comment-claude-md-headings-tests`（C# のコメント）・`string-claude-md-headings-tests`（tests の文字列リテラル）・`comment-claude-md-headings-workflows`・`comment-claude-md-headings-scripts`（本文の全部）。見つけ方は `ClaudeMdHeadingMentions` の 1 か所で、見出しの一致は上の CLAUDE.md の照合と同じ関数（`FindBrokenLinks`）に組み直して渡す（写しを作らない）。
  - src の文字列リテラルと生成テンプレートは見ない（製品の文言と生成物は、リポジトリの中の文書を指さない）。
- 書き方：
  - パスはルートから書く（`src/QuickER.Model/CLAUDE.md`「一意制約」の形。コメントでは囲みを付けなくても `<c>` で囲んでもよい）。フォルダを書かない `CLAUDE.md` はルートだけを指し、途中から書いたパスは実在しないファイルとして赤になる。
  - パスと見出しの間に置けるのは、閉じの囲み・括弧・空白・改行・12 字までの括弧書き・「の」・「の」と短い修飾（「の不変条件」など）。続けた「」は全部見出しとして読む。
  - コメントの折り返しをまたいでよい。見出しの中で折り返したときは、詰めた形と空白 1 つの形のどちらかで実在すればよい。空の行で切れた `//` は別の塊として読む。
  - 見出しは全文で書く（前方だけの一致は赤）。見出しの中の箇条を指すときは、見出しを名指してから続きを「」なしで書く（「…」の … の項）。
- 読まない形（赤にならないので、見出しの名指しには使わない）：`・` で並べた 2 つめの「」・パスより前に書いた「」・「：」で終わる「」（「ガード：」のような札の名前）・「は」「が」などの助詞で終わる続き・補間の穴をまたぐ続き・フォルダも見出しも書かない詳細のファイルの名前。
- 照合の自己検査が書く架空の名指しは、ファイルごとの件数と理由つきで `ClaudeMdHeadingMentions.FictitiousInputFiles` に置く。件数まで照合するので、そのファイルの本物の名指しが切れても、入力が無くなっても赤になる。自己検査の入力を足し引きしたら件数を直す。
- ガード：`SourceRuleTests`（規則 `comment-claude-md-headings-src`・`comment-claude-md-headings-tests`・`string-claude-md-headings-tests`・`comment-claude-md-headings-workflows`・`comment-claude-md-headings-scripts`／自己検査の行 `comment-claude-md-headings-paths`・`comment-claude-md-headings-gaps`・`comment-claude-md-headings-line-breaks`・`comment-claude-md-headings-inactive-branch`・`string-claude-md-headings-forms`・`string-claude-md-headings-inactive-branch`・`comment-claude-md-headings-scripts-forms`）・`rule:comment-claude-md-headings-src`・`rule:comment-claude-md-headings-tests`・`rule:string-claude-md-headings-tests`・`rule:comment-claude-md-headings-workflows`・`rule:comment-claude-md-headings-scripts`。

## CI の除外（paths-ignore）の照合

- ci.yml の `paths-ignore` は、テストが読むファイル（docs/・ルート直下のファイル・CLAUDE.md 群・`.github/workflows`・`scripts`）に当たる項目を持たない。持つと、その変更だけのときにガードが走らないままマージできる。push と pull_request は同じ一覧にし、対象を絞る `paths` は使わない。
- 項目の読み取りは `WorkflowPathFilters` の 1 か所。読むのは 1 行に 1 つの二重引用符・一重引用符・引用符なしの文字列（行末のコメントを付けてよい）だけで、YAML として正しくてもほかの書き方（`[ ]` の一覧・キーと同じ行の値・別名とアンカー・`\` の入った二重引用符・続きの行・入れ子・行の途中のキー）と、パターンの `?`・`+`・`[ ]`・先頭の `!` は、行の番号つきで赤にする。黙って読み飛ばすと、その項目が除外するファイルを照合が見ない。
- パターンは `*` が `/` を越えず、`**` は越え、`**/` は 0 個のフォルダにも当たる。
- ガード：`WorkflowGuardTests.PathsIgnore_DoesNotSkipFilesTheGuardsRead`（本物の ci.yml）・`ParityTests`（自己検査の行 `ci-paths-ignore-forms-probe`・`ci-paths-ignore-globs-probe`）・`parity:ci-paths-ignore-forms-probe`・`parity:ci-paths-ignore-globs-probe`。

## CHANGELOG の項目の長さ

CHANGELOG（英日）の Unreleased の項目は、CONTRIBUTING の「書き方」のとおり「- **要約** — 本文」の 1 行で、本文は 2 文以内、行は上限の字数に収まる。文章だけの規則では、区切りごとに項目を書き足すうちに 1 項目の字数が 0.3.0 の約 2.4 倍に伸び、リリースの前に詰め直すことになったので、照合の表で機械で守る。

- 置き場所は照合の表の部分ファイル `tests/QuickER.Tests/TestSupport/Guards/ParityRows.Changelog.cs`（読み取りは `ChangelogEntries`・合成の入力は `ChangelogEntryProbes`）。規則の表（`SourceRuleTests`）は範囲の根がリポジトリの直下を扱えないので使わない。
  - 本物の行は、正本＝範囲のすべての項目と書式の違反の行・写し＝上限を満たす項目・比べ方 Multiset。違反は「正本だけにある」として、ファイル・行・要約の先頭 40 字・本文の文の数・行の字数・上限で名指しされる。
- 読み方：
  - 範囲は `## [Unreleased]` の次の行から、次の `## [` で始まる行の前まで。
  - 種類の見出し（`### `）の下で、空行・見出し（`#` で始まる行）以外の行は `- **` で始まらなければ書式の違反（太字で始めない項目・2 行目へ折り返した続きの行がガードを素通りしないため）。要点（Highlights）の箇条は最初の種類の見出しの前にあるので読まない。
  - 要約は `- **` から `** — ` まで、本文はその後ろ（区切りが無ければ本文なし＝0 文）。
  - 文の数の前に、インラインのコード（`` `…` ``）と括弧（全角・半角。入れ子は内側から 3 段まで）の中を除く。日本語は「。」で区切った空でない部分の数。英語は `.`・`!`・`?` の後の空白で、続く文字が大文字・バッククォート・引用符・開き括弧のときだけ区切る（`e.g. the` や `1.5` を区切らない）。
  - 行の字数は行全体の `string.Length`。節の見出しが無ければ読み取りの失敗として例外（空の節として通さない）。
- 上限：本文は 2 文まで（主な歯止め）。行の字数は膨らんだ外れ値を止めるもので、日本語は Breaking 280 字・ほか 250 字、英語は Breaking 520 字・ほか 460 字。確定した 0.4.0 の節（日本語の最大は Breaking 271 字・ほか 246 字、英語は 468 字・457 字、本文 3 文以上は 0 件）が通る値から決めた。Breaking は移行の文を必ず入れるのでほかより 1 句長い。
- 空振りの検知：Unreleased はリリースの直後に空になるので、本物の行の正本の最低数は 0。代わりに 2 つで示す。
  - 証人の行 `changelog-0-4-0-entries-within-limits`：確定した 0.4.0 の節を同じ読み取りで読み（英日 130 項目ずつ＝正本の最低数 260）、上限を満たす。本物のファイルの書式（`- **` と `** — ` の区切り）が読み取りと合っていることを、合成の入力では示せないため常設する。上限を 0.4.0 より厳しくするときは、証人の節を新しい版へ移す。
  - 自己検査の行（合成の入力・比べ方 Sequence）：日本語と英語で、本文 3 文・Breaking 以外の上限 +1 字・Breaking の上限 +1 字・太字で始まらない行・折り返した続きの行・2 つの違反を持つ項目を名指しし、2 文の項目・Breaking の上限ちょうど・括弧とインラインのコードの中の句点（英語はピリオド）・本文の無い項目・Unreleased の後ろの版の項目（英語は小文字が続く略語と小数も）を通す。空の Unreleased（種類の見出しだけ）の行は、すぐ下の版の節の違反を数えない。合成の入力の行の長さは上限の定数から作らず数値で書く（定数から作ると、上限を緩めたときに入力も一緒に伸びて赤にならない）。
- 上限・数え方を変えるときは、`ChangelogEntries` の定数と、合成の入力の数値と期待の並び、ルートの `CLAUDE.md` の索引の 1 行（上限の数値を書いている）を一緒に直す。CONTRIBUTING には上限の数値を書かない（照合の行の Id だけを書く）。
- ガード：`ParityTests`（行 `changelog-unreleased-entries-within-limits`・`changelog-0-4-0-entries-within-limits`・`changelog-entry-limits-probe-ja`・`changelog-entry-limits-probe-en`・`changelog-entry-limits-probe-empty-unreleased`）・`parity:changelog-unreleased-entries-within-limits`・`parity:changelog-0-4-0-entries-within-limits`・`parity:changelog-entry-limits-probe-ja`・`parity:changelog-entry-limits-probe-en`・`parity:changelog-entry-limits-probe-empty-unreleased`。mutation 実証済み（文の数の上限を 3 にする・日本語の上限を緩める・英語の Breaking の上限を緩める・書式の違反の判定を外す・括弧の除外を外す、のどれも自己検査の行が赤。節の終わりを読まないと 5 行とも赤）。

## ルートの索引の行の長さ

ルートの `CLAUDE.md` は要求のたびに、フォルダの索引はそのフォルダのファイルを読むたびに読まれるので、「設計判断と不変条件の索引」の行は短く保つ。
読むのは、この見出しを持つ `CLAUDE.md`（ルート・`tests/CLAUDE.md`・分けたフォルダ）と、詳細のファイルを持つフォルダの `CLAUDE.md`（見出しが無ければ読み取りの失敗）。
索引の行は「- **何を守るか**：壊すと何が起きるか。→ 詳細の場所」の 1 行で、上限の字数に収まり、ガード（「ガード：」）を書かない。
ガードの一覧と細目は、「→」の先の詳細の側に書く。
文章だけの規則では、不変条件を足すたびに 1 行が伸び続ける（ガードの一覧を索引に書いていたころ、ルートは約 18 万字・最長の行は 2 千字を超えていた）ので、CHANGELOG の項目の長さと同じ形の照合の表で機械で守る。

- 置き場所は照合の表の部分ファイル `tests/QuickER.Tests/TestSupport/Guards/ParityRows.ClaudeMdIndex.cs`（読み取りは `ClaudeMdIndexLines`・合成の入力は `ClaudeMdIndexProbes`）。
  - 本物の行は、正本＝索引のすべての行と書式の違反の行・写し＝上限を満たす行・比べ方 Multiset。違反は「正本だけにある」として、ファイル・行・先頭の 40 字・字数・違反の種類で名指しされる。
- 読み方：
  - 範囲は `## 設計判断と不変条件の索引` の次の行から、次の `## ` で始まる行の前まで。最初の領域の見出し（`### `）の前の前置きの段落は読まない。
  - 領域の見出しの下で、空行・見出し以外の行は `- **` で始まらなければ書式の違反（2 行目へ折り返した続きの行や下の箇条で 1 行の上限を素通りしないため）。
  - 「ガード：」を含む行は違反。行の字数は行全体の `string.Length`。索引の見出しが無ければ読み取りの失敗として例外。
- 上限：600 字。ガードを外して太字の細目を詳細の側へ任せた後の分布（90% 点 372 字・95% 点 455 字・最大 600 字）から決めた。90% 点の約 1.6 倍で、外れ値だった 8 行（631〜931 字）は影響の文の細目を詳細の側へ寄せて収めた。
- 上限・数え方を変えるときは、`ClaudeMdIndexLines.LineLimit` と、合成の入力の数値と期待の並び、ルートの `CLAUDE.md` のワークフローの決まり（上限の数値を書いている）を一緒に直す。
- ガード：`ParityTests`（行 `claude-md-index-lines-within-limits`・`claude-md-index-limits-probe`）。

## CLAUDE.md の字数と分割

フォルダの `CLAUDE.md` は、そのフォルダのファイルを読むたびに自動で読まれ、長すぎると後ろが切られる。
大きくなったフォルダは、`CLAUDE.md` をルートと同じ形の索引にし、節の本文を同じフォルダの詳細のファイル `CLAUDE.話題.md` へ移す。
詳細のファイルは自動では読まれないので、どこからも指されないと誰も読まない。字数と、索引と詳細の見出しの対を照合の表で守る。

- 置き場所は照合の表の部分ファイル `tests/QuickER.Tests/TestSupport/Guards/ParityRows.ClaudeMdSplit.cs`（字数は `ClaudeMdFileLimits`・見出しの対は `ClaudeMdSplitFiles`・合成の入力は `ClaudeMdSplitProbes`）。読むファイルは `ClaudeMdReferenceTests.ClaudeMdFiles` と同じ。
- 上限（改行を CRLF にそろえた字数）：
  - フォルダの `CLAUDE.md`：40,000 字。Claude Code が自動で読み込むファイルを、文脈の窓が 20 万トークンのモデルで切る値。
  - 詳細のファイル：30,000 字。1 回の読み取り（25,000 トークン）で最後まで読める値（日本語の実測は 1 字あたり 0.71〜0.79 トークン）。
  - ルート：50,000 字。切られないが、要求のたびに読まれる。
  - 超えているファイルは `ClaudeMdFileLimits.Known` に天井と理由つきで置く。天井を超えても、上限以下に減っても、ファイルが無くなっても赤（一覧は減るだけ）。分けていないファイルへ規則を足して天井を超えたら、天井を上げずに分ける。
- 詳細のファイルの名前は `CLAUDE.話題.md`（話題は小文字・数字・ハイフン）。`CLAUDE.local.md` は Claude Code が自動で読む名前なので使わない。ルートの直下には置かない。
- 見出しの対（2 方向）：詳細のファイルの見出し（題の `# ` を除く・コードの囲みの外）の全部を、同じフォルダの索引の行が、ルートからのパスの直後に「見出し」を付けた形で指す。索引に無い見出し・詳細に無い見出し・見出しの重なりは赤。索引の前置き・「読む順」の名指しは数えない。
- ルートからの入口：索引を持つフォルダは、ルートの索引の行のどれかが、見出しを付けずにその `CLAUDE.md` を指す。見出しを付けた行は 1 つの規則の行き先なので、入口に数えない。
- 分ける手順：
  1. 節を見出しごと詳細のファイルへ移す（本文を書き直さない）。移す前後の行の集まりを比べ、変わった行を全部説明する。
  2. 元の見出しは索引にも `### ` で残す（ほかの CLAUDE.md・src のコメント・ワークフローの名指しがそのまま着く）。
  3. ルートの索引のその領域の行を、文を変えずにフォルダの索引へ移し、ルートには入口の行を残す。
  4. 前置きの後に「読む順（作業 → 読むファイル）」を置く。
- 分けた後に規則を足して上限に近づいたとき（足した後の字数が上限を超えるなら、同じ変更の中で分ける）：
  - 詳細のファイル（30,000 字）：1 つの作業で一緒に読む節のまとまりを、同じフォルダの新しい `CLAUDE.話題.md` へ見出しごと移す。索引の見出しは変えず、元のパスを検索して、移した見出しの名指し（索引の行の「→」・「読む順」・ほかの CLAUDE.md と詳細のファイル・src とテストのコメント・ワークフロー・スクリプト）を全部新しいパスへ直す。直し忘れは「CLAUDE.md の外からの見出しの名指し」の規則が赤にするが、元の見出しを索引に残したときは古いパスのままでも着くので、赤にならない。`ClaudeMdReferenceTests.NotRowIds` に載る語のある節を移すときは、その行のパスも直す。1 つの節だけで上限に近いときは、先に節の中を見出しで分け、足した見出しの行を索引に足す。
  - 分けたフォルダの索引（40,000 字）：影響の文の細目を詳細の側へ寄せて行を詰める。足りなければ、サブフォルダだけに当たる領域を、そのサブフォルダの `CLAUDE.md` へ、節と索引の行を移す。行はそこに「設計判断と不変条件の索引」の見出しを立てて置き、ルートの索引に、見出しを付けずにその `CLAUDE.md` を指す入口の行を足す。移した行の「→」と、移した見出しのほかの名指しは、上の項と同じく新しいパスへ直す。
  - 話題の名前は短くする。索引の行はパスの字数も数えるので、長い名前は 600 字の上限に当たる。
- ガード：`ParityTests`（行 `claude-md-files-within-limits`・`claude-md-file-limits-probe`・`claude-md-split-headings-match-index`・`claude-md-split-headings-probe`）・`parity:claude-md-files-within-limits`・`parity:claude-md-file-limits-probe`・`parity:claude-md-split-headings-match-index`・`parity:claude-md-split-headings-probe`。

## 図の上のテーブルの呼び名

画面とエラーの文・`docs/er-editor` の英日は、図の上のテーブルを「テーブル」「table」と呼ぶ。「エンティティ」「entity」は、生成する C# のクラスなど別の物の名前にだけ使う。混ざると、利用者には同じ物が 2 つの名前で見える。

- 画面の文：Gui・CodeGen.UI・AI.Chat の resx で、日英のどちらかに「エンティティ」か単語の entity / entities を含むキーは、照合の行が並べたものだけ（Mermaid の文法の用語・生成するクラスを指す文）。新しく正しい使い方を足したら、行の一覧へ理由と一緒に足す。
- docs：`docs/er-editor` の英日で同じ語を含む行は、ER 図の用語との対応を説明する一文だけ。文を言い直したら行も直す。
- 見ないもの：コード生成の診断（`src/QuickER.CodeGen.CSharp` の resx。生成するクラスを指す正しい「エンティティ」が多い）・モックの設計書・MCP のツールの名前と引数（`add_entity` など）・resx のキー。診断の文で図のテーブルを指すときは、手で「テーブル」と書く。
- 置き場所は `tests/QuickER.Tests/TestSupport/Guards/ParityRows.Resources.cs`（語の判定 `EntityWord` もここ）と `ParityRows.Docs.cs`。
- ガード：`ParityTests`（行 `resx-screen-entity-wording`・`docs-er-editor-entity-wording`）・`parity:resx-screen-entity-wording`・`parity:docs-er-editor-entity-wording`。mutation 実証済み。

## docs へのリンクと名指し

Markdown のリンクと docs への名指しは、実在するファイルと見出しを指す。docs を分けたり見出しを変えたりすると、リンクと名指しが黙って見出しに着かなくなるので、照合の表で機械で守る。

- 置き場所は照合の表の部分ファイル `tests/QuickER.Tests/TestSupport/Guards/ParityRows.DocLinks.cs`（読み取りと照合は `DocLinkChecks`・合成の入力は `DocLinkProbes`）。
  - 本物の行は、正本＝リンクと名指しのすべて（と指す先の無いもの）・写し＝指す先のあるもの・比べ方 Multiset。指す先の無いものは「正本だけにある」として、ファイル・行・指す先・理由（file・anchor・heading・escaped）で名指しされる。正本の最低数は 1,000（読み取りの空振りを止める）。
- 読むもの：
  - Markdown のインラインのリンクのうち、相対パスの `.md` と `#` だけのもの（コードの囲みとインラインのコードの中は読まない・外の URL は読まない）。
  - 同じ所の、角括弧か丸括弧の前に逆斜線があってリンクにならない形（escaped）。GitHub は書いた文字のまま出すので、指す先に依らず断る。
  - Markdown・C#・Scriban・ワークフロー・PowerShell の本文の、ルートからのパスで書いた docs のファイルへの名指し（直前が英数字・`/`・`.`・`-` のものと、生成物の `.g.md` は読まない）と、同じ本文の GitHub の main の `.md` への URL。
  - 探さないフォルダは bin・obj・.git・.vs・.claude・node_modules・TestResults・tasks。
- 照らし方：
  - ファイルの実在はリポジトリのファイルのパスの序数の一致（GitHub は大文字小文字を区別するので、Windows の実在の判定で通さない）。
  - アンカーは指す先の見出し（コードの囲みの外の `#` の行）から GitHub と同じ規則で作る：バッククォート・`**`・リンクの書式を外し、小文字にし、文字・結合文字・数字・`_`・空白・`-` のほかを消し、空白を `-` にする。同じアンカーの 2 つめからは `-1`・`-2` を付ける（ファイルの中で段に依らず数える）。
  - 名指しの直後の「」（間に閉じのバッククォート・括弧・`</c>`・「の」を置いてよい）は、指す先のどれかの見出しと、バッククォートと `**` を外して一致する。
- 生成物（API リファレンスの `.g.md`・生成コードのコメント）の中の docs への URL もこの照合に入る。正本は生成テンプレート（`*.scriban`）で、テンプレートを直したら固定フィクスチャを再生成する。
- 自己検査の行 `doc-links-probe`（合成のファイルの組・比べ方 Sequence）：無いファイル・無いアンカー（重なった見出しの番号の外・大文字・コードの囲みの中の見出し）・無い見出しの「」・無い URL・逆斜線でリンクにならない形を名指しし、記号・矢印・バッククォート・全角の括弧と中黒の見出しのアンカー・重なった見出しの番号・`#` だけのリンク・上の階層へのリンク・外の URL・インラインのコードとコードの囲みの中のリンク・生成物の `.g.md` と上の階層からの名指しを通す。
- ガード：`ParityTests`（行 `doc-links-resolve`・`doc-links-probe`）・`parity:doc-links-resolve`・`parity:doc-links-probe`。
