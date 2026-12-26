# QuickER.Model

意味モデル（`ErDiagram`・`Entity`・`Column`・`Relationship`・`UniqueConstraint`）と、名前・制約名の規則の正本。
座標・色などの視覚情報は持たない。方言の宣言は `src/QuickER.Dialects/CLAUDE.md` を参照する。

## 名前の同一性（SchemaNames）

図に保存する名前の同一性は `SchemaNames` だけが決める。

- 対象はテーブル名・列名・制約名（外部キー・主キー・一意制約）・名前付きクエリの名前・パラメータ名・射影のフィールド名・結果の型名。
- 規則は「前後の空白を除き、`OrdinalIgnoreCase` で一致すれば同じ名前」。
  保存する形は前後の空白を除いた形で、綴り（大文字小文字）は書き換えない。PostgreSQL・Oracle の引用識別子では綴りが別の表を指すため。図と DB の照合は `SchemaDiffService` が組んだ相手の DB の綴りへ揃える。
- 空白はモデルの setter が除く（`Entity.TableName`・`Column.Name`・`UniqueConstraint.Name`・`Relationship.ConstraintName`・`QueryDefinition.Name` / `ResultTypeName`・`QueryParameter.Name`・`ProjectionField.Name`）。
  入口ごとに `Trim` を書かない。null はそのまま通し、読込の必須名の検査が場所を名指しして断る。
- 重複の判定・名前での引き当ては `SchemaNames.AreSame` / `Comparer` / `ToStoredForm` を通す。
- 照合のキー・シグネチャ（辞書のキー、列名を並べた文字列）は `SchemaNames.Key` で作る。`Key` が一致する ⇔ `AreSame`。`OrdinalIgnoreCase` が同じとみなす文字の代表へ 1 文字ずつ畳む。プロセス内の比較専用で、保存も表示もしない。
- キーを `ToLowerInvariant` / `ToUpperInvariant` で作らない。ケルビン記号 U+212A と `k` のように小文字化だけで同じになる名前や、大文字化だけで食い違う文字（Garay 文字など）で、`OrdinalIgnoreCase` で組んだ表・列と答えが割れる（同期では、列とそろわない一意制約・外部キーの差分と、取り違えた外部キーの外し直しの警告になる）。

### 素の比較を残す例外

次の 4 種類だけ。理由つきで `SourceRuleTests` の規則 `schema-name-comparisons` の既知の一覧に載せる。

- DB 取込のカタログの照合（`SchemaTableEntry.TryGetExact` / `TryGetColumnExact`）。DB には `Dup` と `dup` が共存し得るので序数一致で引く。衝突の判定は `KeyComparer` / `ColumnsByName` が `SchemaNames` の規則で行い、後着を `TableNameCollision` / `ColumnNameCollision` で捨てる。
- 生 SQL のパラメータの束縛（`RawSqlAnalyzer` の Ordinal）。実行時のバインダと IN 展開が区別する。`DECLARE` したローカル変数は束縛と無関係なので区別しない。
- 生成する C# の識別子そのもの。言語が区別する。大小だけ違う 2 つの名前が同じ識別子になる衝突は生成時エラーで名指しする。
- 綴りの判定。`SchemaNames` が同じとみなす相手と綴りまで一致するかを見る判定（DB の綴りへ揃えるかどうか、`NameLookup` / `NameMatching` の序数一致の段＝同じ名前の候補が片側に複数あるときに綴りまで一致する 1 件を選ぶ優先順位）。同一性は決めない。

データの値の比較（主キーの値・varchar の照合順序）は名前ではないので対象外。

### 入口の挙動

- ツール（両ホスト）・DBML / Mermaid / Excel の取込・C# 生成は重複を断り、DB 取込は後着を捨てて警告する。
- プロパティパネルの VM（`EntityViewModel.TableName` / `ColumnViewModel.Name` / `UniqueConstraintViewModel.Name` / `RelationshipViewModel.ConstraintName`）は重複する書き換えを受け付けず、元の名前へ戻して `NameChangeRejected` で知らせる。制約名の 2 つは図の中のほかの制約名（種類をまたぐ）と比べ、判定はツールと同じ Model の関数（一意制約は `ConstraintNames.IsTaken`・外部キーは `ConstraintNames.IsForeignKeyNameTaken`）。Undo / Redo の適用は `ApplyTableName` / `ApplyName` / `ApplyConstraintName` で検査を通さない（履歴の往復を壊さない）。
- 表の複製・貼り付け（`MainViewModel.CreateEntityCopy`）は、写した一意制約の名前が図の制約名（`ConstraintNames.CollectExisting`）とぶつかるときだけ名前を外す（`src/QuickER.Gui/ViewModels/CLAUDE.md`「一意制約の GUI」）。
- C# リバースは、双方向のナビゲーションの組（端点の表・列の 4 つ組）を表名・列名の索引と同じ `SchemaNames` の規則で組む（`CSharpReverseParser` の `NavigationEndpointsComparer`）。序数で組むと、両側の属性の綴りが大文字小文字だけ違うナビゲーションが 2 本のリレーションになり、同じ外部キーを 2 回作る図ができる。ガード：`FormatRoundTripTests`（規則の行 `csharp-rule-bidirectional-navigations-differing-in-case-are-one-relationship`）。
- 図のファイルの読込は `SchemaNames` で衝突する名前を断らない。手で編集したファイルは重複を断る入口を通らない。読込で断る案は、開けなくなる仕様変更になるため見送り。
  - そうした図の DDL 生成と差分同期は、同じ名前の表・表の中で同じ名前の列を名指しして図全体を断る。判定は `DiagramNameDuplicates`（`src/QuickER.Provider/CLAUDE.md`「同じ名前の表と列」）。
  - マージ取込（`DiagramMergeReconciler`）は、現在の図の同じ名前の候補から綴りまで一致する相手を優先して組み、組めない名前を新しい要素として扱う。

### ガード

- `SourceRuleTests` の規則 `schema-name-comparisons`：`src/` の素の比較・変換を構文木で全数拾い、理由つきの既知の一覧と件数まで厳密に一致させる。拾う単位は文で、何かは文のトークンを空白なしで連結した先頭 90 字（一覧はファイル・先頭 90 字・件数）。未移行の置き場は持たない（新しい出現は直すか、理由つきの例外として一覧に載せる）。比較の指定は修飾を除いた右端の 2 つの名前で見る（`System.StringComparison.Ordinal`・`global::System.StringComparer.Ordinal` の綴りでも拾う）。
- `SourceRuleTests` の規則 `sync-name-comparison-tokens`：同期の差分と計画（`SchemaDiffService` / `SyncPlanner` / `SyncPlanContext` / `NameMatching` / `UniqueConstraintNaming` と `src/QuickER.Provider/Sync/` のフォルダの全体）に、`Trim` 系・`ToLower` / `ToUpper` 系・大小を無視する比較の指定が識別子として現れないこと。比較器をフィールドに入れて使う形や、引数名がモデルの名前でないキーの関数は本体のガードが拾えないための補助。Ordinal は綴りの判定とキーどうしの比較にだけ使ってよい。
- `SchemaNamesKeyTests`：Unicode の全スカラー値で `Key` の一致が `AreSame` と同じ。前後の空白の扱い・対になっていないサロゲートも固定する。
- mutation 実証済み。

### 名前の総当たり

- `NameIdentity*FuzzTests`：ツール両ホスト・VM・取込 3 形式・クエリ定義ダイアログ・SQLite の DB 取込・C# 生成・5 方言の DDL 生成と差分（`NameIdentityDdlFuzzTests`＝ツールを通さずに組んだ図）へ名前の組を流して、重複の判定と保存形を表明する。
- `NameFuzzCompilationTests`：生成→実コンパイルでエラー 0・警告 0。
- Integration の `NameFuzzDdlRoundTripIntegrationTests.cs`（方言ごとの派生と共通の基底）：5 方言で DDL を適用して取り込み直した差分が空。
- 期待値の正本は `NameIdentityRule`。既知の失敗は `NameFuzzKnownFailures` に指摘の番号と直す区切りつきで載せる。一覧に無い失敗も、載っているのに起きない失敗も赤。`QUICKER_FUZZ_SEEDS` でシードを増やせる。
- 網羅の組：`NameFuzz.CoveragePairs`（`Pairs` の外なので種の指紋の要約に出ない）を `NameFuzzRunner.Run` が全入口で種の前に流す（単独の種では流さない）。
  - 大文字化（OrdinalIgnoreCase）では同じで小文字化（ToLowerInvariant）では違う組（CaseUpperFoldOnly）を Plain と WithWhitespace で 1 つずつ。ギリシャ文字の σ（U+03C3）と語末の ς（U+03C2）はどちらも Σ に大文字化される（Unicode 全体でこの性質の組は 44 組）。
  - 組が宣言した違い・形と分類が食い違う場合や、入口が受け付けずに飛ばした組は、入口と組を名指しして赤（`ledger.DeferCoverageCheck`）。
  - 名前から C# の識別子を作る入口（`derivedName`）では、作る識別子が大文字小文字を無視して同じ組は、飛ばさずに「後から入れた名前を断る」のが答えとして流す。小文字化だけで同じになる組（CaseLowerFoldOnly、Unicode 全体で 9 組）は、テーブル・列・クエリ名の 5 入口で生成時エラーか定義時の拒否で一貫して断られる。
  - C# 生成の射影のフィールドは名前をそのまま DTO のプロパティ名にする（変換しない）ので、識別子は名前そのもの。
- DDL の往復は、どの性質も持たない網羅の名前 `NameFuzzDiagrams.CoverageNames`（`Orders`）を `NamesForRun` が代表の名前の前に足す（単独の種では足さない）。性質が Plain でない、またはどれかの置き場所で図に入らずに飛ばされたら、名前と置き場所を名指しして赤。
- 網羅しない組の一覧は、名前の総当たりでは空、DDL の往復ではドットを含むテーブル名の受け入れだけ。
- ガード：`rule:schema-name-comparisons`・`rule:sync-name-comparison-tokens`。

## 名前に置けない文字（NameControlCharacters）

- 図の名前（テーブル名・列名・制約名・クエリ名）と型の表記に置けない文字の判定は `NameControlCharacters` だけが持つ。集合は C0 制御文字（U+0000〜U+001F）・DEL（U+007F）・Unicode の行区切り（U+0085・U+2028・U+2029）。
- 通す所：DDL・同期スクリプトの入口の名前の検証と `--` コメントのサニタイズ（Provider の `SqlNameText`・`SqlComment`）、C# 生成の生成前診断（`ValidateNameControlCharacters`）とリテラルのエスケープ（`GeneratedLiteralText.MustEscape`）、ツールの入口（MCP のホストの `Dispatch`・内蔵チャットの `ErDiagramDynamicTools.Execute`・内蔵チャットの `set_query`）。
  - 以前は Provider と CodeGen.CSharp に「依存方向のための意図的な二重」の写しがあった。どちらも Model を参照するので、正本を Model に 1 つ置いて委ねる。
- ツールの入口は、図へ書く名前・型の表記を運ぶ引数（一覧は QuickER.Mcp の `ToolNameArguments`＝`table_name`〔add_entity〕・`new_table_name`・`column_name`・`data_type`・一意制約の `name`・`constraint_name`・`query_name`）を、どの変更よりも前に `DescribeArguments` で見て、英語の 1 文（引数の名前と文字のコードポイント。値そのものは書かない）で断る。両ホストで同じ判定と同じ文。既存の表・列を引く引数と、説明・メモ・条件・SQL（改行が正当）は見ない。
  - 断らないと、ツールが改行入りの名前を図へ入れ、DDL・C# 生成の入口で初めて断られる（図のファイルには残る）。
- 手で編集した図のファイルと取込は入口を通らないので、要約は名前・型の改行を畳む（`src/QuickER.Mcp/CLAUDE.md`「ツールの応答の改行」）。
- ガード：`SourceRuleTests` の規則 `name-control-character-copies`（src の `||` の式で C0 の上限と DEL のリテラルを並べた形を数え、正本の式 1 件だけを既知に持つ。自己検査の行 `name-control-character-copies-forms`）・`ToolScenarioTests`（行 `validation-name-control-character-*`＝名前を運ぶ引数 8 つ × 文字 7 つを両ホストで断り図を変えない・説明と条件の改行の対照）・`DialectDdlTableTests`（行 `ddl-*-name-with-newline-is-rejected`）・`CodegenCaseTests` の行 `diag-name-control-character-*`・`rule:name-control-character-copies`・`DiagramEdit/Tools`・`CodegenConfig/Cases`。

## 名前を受け付けない理由（NameRefusals）

- テーブル名・カラム名を、ほかの名前に依らず受け付けない理由（空・テーブル名の片側が空・置けない文字）の判定は `NameRefusals.Find` だけが持つ。
- 通す所：プロパティパネルと列一覧の名前の設定口（`EntityViewModel.TableName`・`ColumnViewModel.Name`）、検索の置換（1 件ずつと一括）、ツールの `add_entity` と `set_entity_property` の `new_table_name`（両ホストが `DescribeTableArgument` の英語の 1 文で断る）。
  - ツールの側が先に断らないと、内蔵チャットは設定口が断った名前を「更新した」と答え、同時に渡したメモなどだけが変わる。
- 前から空だった部分は理由にしない（`dbo.` を `sales.` へは変えられる）。名前を変えない確定は断る文を出さない（設定口が先に除く）。
- 図のファイルの読込・取込・Undo / Redo は通さない。前からこうした名前を持つ図も開ける。
- ガード：`UndoOperationTests`（行 `name-refused-*`・`name-refusal-*`・`name-column-with-dot-is-allowed`・`replace-one-refused-*`）・`PropertyPanelNameEditTests`（実ウィンドウで欄と列一覧のセルが元の名前へ戻る）・`NameReplacementTests`・`ToolScenarioTests`（行 `validation-add-entity-*-is-rejected`・`validation-rename-entity-*-is-rejected-without-partial-change`・`validation-entity-names-with-both-parts-are-allowed`＝両ホスト）。mutation 実証済み。

## 制約名の組み立て（ConstraintNames）

制約名の安全化と、名前を持たない制約の既定名の組み立ては `ConstraintNames` だけで行う。

- `SafeName` は前後の空白を先に除いてから `.` と空白を `_` へ置き換える。同期の計画はテーブル名を `Trim` してから名前を組み立てるので、除かないと前後に空白のあるテーブル名で DDL（`FK__Orders_…`）と同期（`FK_Orders_…`）の名前が食い違い、存在しない名前の制約を外そうとして失敗する。
- 規則を写さない。既定名は `ConstraintNames.ForeignKey` / `PrimaryKey` で組み立て、`$"FK_{…}"` / `$"PK_{…}"` の補間や `"FK_" + …` の連結を呼び出し側で書かない（例外は `SqliteSchemaImporter` の取込時の識別用の名前で、`id` を含む別の規則）。
- 「名前が空なら既定名」の分岐も呼び出し側で書かず `ConstraintNames.EffectiveForeignKey` を通す。DDL・同期スクリプト・同期の差分のシグネチャが同じ関数を通る。差分だけが素の名前で比べると、名前の無いリレーションと DDL が既定名で作った live の外部キーが別物に見え、何も変えていなくても追加と削除が出て、既定のまま実行すると名前の重複で失敗する。
- 名前の無いリレーションの名前は図全体から `ConstraintNames.ResolveForeignKeyNames` で求める。同じテーブルの組に名前の無いリレーションが 2 本あると既定名が重なり DDL の 2 本目が失敗するため、2 本目に子の列名を足す。取込が図へ書き込む `NameUnnamedForeignKeys` はこの関数の上に作った同じ規則。図は書き換えない。
- 外部キーを作らない名前の無い関係（多対多・列ペア 0 件・列を解決できない＝`ConstraintNames.DefinesForeignKey` が偽）は既定名を取らない。DDL はその関係に外部キーを作らないので、取らせると同じ組の本物の外部キーが `FK_{子}_{親}_{列}` へずれ、既定名で作った DB との同期で外部キーの追加と削除が出る。`CollectExisting` も同じ判定で、名前を持つ関係は外部キーを作らなくても予約する。判定は Provider の `ForeignKeyColumnPairResolver` と同じ規則の写しで、一致は `ForeignKeyDefinitionParityTests` が固定する。
- DDL 2 か所（基底・SQLite）と差分のシグネチャがこの関数を通す。差分は求めた名前を AddForeignKey / AlterForeignKey の `ForeignKeyName` に載せ、同期スクリプト 4 方言と SQLite の再構築は `SyncScriptBuilderHelper.ForeignKeyNameToAdd` でそれを優先する。どれか 1 つでもリレーションの名前から求め直すと、2 本目だけが DDL と違う名前になる（DDL だけ直すと差分が既定名で探して偽の追加・削除を出し続ける）。
- GUI の手作成・内蔵チャット・MCP のツールもこれを呼ぶので、`dbo.Orders` のようなスキーマ付きの名前でも作成経路で制約名が割れない。
- 既存の制約名の付け替えがぶつかるかの判定は 2 つ：一意制約は `IsTaken`（`CollectExisting` と同じ名前）、外部キーは `IsForeignKeyNameTaken`（主キー・一意制約の名前と、ほかのリレーションの `ResolveForeignKeyNames` の名前＝名前の無いリレーションも DDL と同じ名前で数える）。どちらも付け替える自分の名前を集合から取り除かず、自分以外から集める（取り除く形だと、同じ名前を持つ別の制約の名前まで消える）。上限は引数で受ける。ガード：`NameIdentityViewModelFuzzTests`（入口 `gui-vm:UniqueConstraintViewModel.Name`・`gui-vm:RelationshipViewModel.ConstraintName`）・`NameIdentityToolFuzzTests`（`set_unique_constraint`）・`ToolScenarioTests`（行 `unique-constraint-set-name-shared-with-another-constraint-fails-sqlserver`＝同じ名前の一意制約が既に 2 つある手書きの図で、片方を同じ名前のまま付け直すと両ホストが断り、空いた名前へは付け直せる）。

ガード：

- `SourceRuleTests` の規則 `constraint-name-safe-rule-copies`・`constraint-name-default-compositions`：`src/` を走査して置換規則の写しと既定名の組み立てを検出する。`string.Concat` 等の別の形はすり抜ける（検出する形は規則の表のコメントに明記）。
- `DialectDdlTableTests` の行 `ddl-*-trimmed-table`・`sync-*-trimmed-table`：前後に空白のあるテーブル名で DDL と同期の FK 名・PK 名が 5 方言とも一致する。
- `ConstraintNameCreationPathTests`：3 つの作成経路が同じ FK 名・要約の一意制約名で DDL と一致する。作成経路の照合を `ErDiagramToolHostParityTests` へ載せないのは、2 つのツールホストどうしを比べるテストは両方が同時に退行しても緑のままになるため。
- `ConstraintNamesTests`（`ResolveUniqueConstraintNames_NumbersOnlyCollidingSynthesizedNames` を含む）・`UnnamedForeignKeyNamingTests`（5 方言の DDL・同期スクリプト・作り直しの同期スクリプト）
- `DialectDdlTableTests` の行 `ddl-constraint-names-schema-qualified-trimmed-table`（スキーマ付きで前後に空白のある表名の FK 名・PK 名）・`ddl-unique-unnamed-synthesized-name-is-safe`（一意制約の合成名の安全化）・`ddl-fk-unnamed-non-fk-relationship-first-*`（外部キーを作らない関係が先に並ぶ 3 種）・`ddl-fk-named-many-to-many-reserves-name`・`ddl-fk-unnamed-avoids-unique-constraint-name`・`ddl-fk-unnamed-same-pair-twice-with-named-third`・`ddl-fk-unnamed-same-columns-twice-after-default-gets-number`（子の列も同じ 2 本目・3 本目で、3 本目は一意にした 2 本目の名前を取らず番号を足す＝一意にした名前も使用済みに数える）：5 方言の DDL が付ける外部キー名・主キー名・合成名
- 期待の行・実 DB の行の Id（DDL・差分の外部キー名。詳細は `src/QuickER.Provider/CLAUDE.md`「制約名の正本と識別子の分割クォート」）：`diff-fk-unnamed-matches-default-named-live`・`realdb-fk-unnamed-relationship-no-diff-after-ddl`（名前の無いリレーションと DDL が既定名で作った live の外部キーに差分が出ない）・`diff-unnamed-fk-many-to-many-first-matches-live-with-default-name`・`realdb-fk-unnamed-many-to-many-first-ddl-uses-default-name`・`realdb-fk-unnamed-many-to-many-first-no-diff-with-default-named-db`（多対多が先に並んでも外部キーは既定名）・`diff-unnamed-fk-same-pair-twice-matches-live-named-by-ddl`・`diff-unnamed-fk-second-referential-action-change-replaces-under-same-name`・`realdb-fk-unnamed-same-pair-ddl-applies-no-diff`（名前の無い同じ組の外部キー 2 本）・`UnnamedForeignKeyNamingTests.Ddl_ManyToManyFirst_DoesNotShiftForeignKeyNames`（多対多が先に並んでも外部キーは既定名のまま）。
- mutation 実証済み。
- ガード：`rule:constraint-name-safe-rule-copies`・`rule:constraint-name-default-compositions`・`Dialect/DdlText`。

## リレーションを選ぶ名前（RelationshipSelectionNames）

ツールがリレーションを名指しする名前と、`constraint_name` で選ぶ名前は `RelationshipSelectionNames` だけが決める（使う所は `src/QuickER.Mcp/CLAUDE.md`「リレーションを名指しする名前」）。

- 順は、保存された名前 → DDL が付ける名前（`ResolveForeignKeyNamesById`。`(default name)` を付けて示す）→ 選ぶための名前（`unnamed-`＋リレーションの Id の SHA-256 の先頭 8 桁。`(unnamed; select it with "…")` と示す）。
- 選ぶための名前は Id だけから作る。並び順から作ると、1 本消した後に残りの名前がずれ、前に読んだ名前が別の関係を選ぶ。ほかの選ぶための名前か、図の制約名とぶつかる間だけ桁を伸ばす。図にも DDL にも書かない。
- `ConstraintNames` は変えない（DDL・差分・C# 生成の名前に影響しない）。
- ガード：`RelationshipSelectionNamesTests`・`ToolRoundTripTests`（行 `relationship-names-*`）・`rule:tool-relationship-names`。mutation 実証済み。

## 識別子の長さの上限

QuickER が付ける既定の制約名は識別子の長さの上限に収め、上限は引数で受ける。経路は 2 つだけ。

- 上限の正本は QuickER.Dialects の `IdentifierLengthLimits`（`src/QuickER.Dialects/CLAUDE.md`「識別子の長さの上限」）。各方言の識別子クラスの `Limit` と `SyncDialectCapabilities.IdentifierLengthLimit` はそれを指すだけ（`IdentifierLengthLimitDeclarationTests` が 5 方言で同じインスタンスであることを固定する）。
- 既定名（`ConstraintNames.PrimaryKey` / `ForeignKey` / `UniqueForeignKey` / `ResolveForeignKeyNames` / `NameUnnamedForeignKeys`・`UniqueConstraint.SynthesizeName`・`UniqueConstraintNaming`・`TableConstraintLineBuilder`）は上限を省略できない引数で受け、`IdentifierLengthLimit.Fit` で収める。上限内ならそのまま、超えるときだけ先頭の部分＋`_`＋縮める前の名前の SHA-256 の先頭 8 桁に置き換える。
- 省略可能にしない。既定値の上限なしで黙って縮めない呼び出しが残り、SQL Server・MySQL・Oracle では DDL の適用が断られ、PostgreSQL では黙って切り詰められて取り込み直すと別の名前になる。
- 経路 (1)：図へ保存しない名前（DDL・同期スクリプト・差分・同期の計画）は DDL・同期の方言の上限。`DdlGeneratorBase.IdentifierLimit` / `SyncScriptBuilderBase.IdentifierLimit`（抽象で、方言が宣言を忘れるとビルドで止まる）、差分と計画は `SyncDialectCapabilities.IdentifierLengthLimit`。DDL の方言は図の対象 DBMS と食い違い得るので図からは引かない。
- 経路 (2)：図へ保存する名前（ツール・GUI の手作成の外部キー名・取込と C# リバースの `NameUnnamedForeignKeys`）と、図の名前として見せる合成名（C# 生成の `[UniqueConstraint(Name = …)]`・ツールの要約・プロパティパネルの一意制約名）は図の対象 DBMS の上限（`IdentifierLengthLimits.ForDiagramTarget(TargetDbms)`）。
  - GUI は `MainViewModel.CurrentIdentifierLimit()`。図を受け取る `CollectExisting` / `IsTaken` / `ResolveForeignKeyNamesById` と `NameLimitNotes.Find` も上限を引数で受ける。Model は方言名から上限を引かない（`SourceRuleTests` の規則 `model-dialect-lookups`＝Model のソースの `IdentifierLengthLimits` の参照を構文木で数える。既知の一覧なし）。
  - DBML・Mermaid の取込は対象 DBMS を引数で受けて返す図の `TargetDbms` にする。Excel 定義書は宣言が無ければ取込先の図の対象 DBMS。
  - 経路の正本は `ConstraintNames` の XmlDoc。
- 差分は名前の無い外部キーを、DDL と同じ縮めた既定名だけで live と照合する。長い既定名を縮めずに書いた DDL（以前の版の QuickER）で作った PostgreSQL の外部キー（PostgreSQL が 63 バイトで黙って切り詰めた名前）は同じ外部キーとみなさず、縮めた既定名の外部キーの追加と、切り詰めた名前の外部キーの削除になる（両方を選んで 1 度同期すれば以後は差分が出ない）。PostgreSQL が黙って切り詰めることは DB の事実の宣言 `SyncDialectCapabilities.TruncatesLongIdentifiers` が持ち、差分と同期の計画は読まない。
- 差分の live 側の上限は外しても緑のまま。取込の外部キーは必ず DB の名前を持つので、名前を求め直さない。

ガード：

- `LongDefaultConstraintNameTests`（4 方言の既定名の関数が上限以内で互いに違う名前を返す）・`DialectDdlTableTests` の行 `ddl-long-default-names-are-shortened`・`sync-add-table-long-default-names-are-shortened`（DDL・同期スクリプトが同じ縮めた名前を使い、縮める前の名前を出さない。SQLite は縮めない）・`SyncPlanExpectationRows` の行 `diff-long-default-fk-names-match-shortened-live`（4 方言の差分が縮めた名前の live を同じ外部キーとみなす）・`diff-long-default-pg-truncated-fk-name-is-recreated`（PostgreSQL が切り詰めた名前の live は追加と削除になる）。期待の行は DB を使わない。
- 実 DB の期待の行 `realdb-long-default-names-apply-and-round-trip-no-diff` / `realdb-long-default-pg-truncated-fk-name-is-recreated-once`（`SyncPlanExpectationRows.RealCrossDialect.cs`＝両方を選んだ同期の後は差分が出ない）。同期計画の来歴の行 `SyncPlanHistoryRows`。
- `ToolScenarioTests`（行 `long-default-name-*`＝両ホストの保存名と要約・縮めた既定名との衝突・名前の無い外部キーの要約と削除と重複の名指し）・`MainViewModelRelationshipConstraintNameTests`（GUI の手作成）・`FormatRoundTripTests`（DBML・Mermaid の取込＝規則の行 `dbml-rule-long-default-name-*`・`mermaid-rule-carries-target-dbms`、形の行 `dbml-long-default-name-*`）。
- `CodegenCaseTests` の行 `code-unique-constraint-name-*`・`UniqueConstraintResolvedNameLimitTests`（方言の切替で表示し直す。`ResolvedName_FollowsCollisionsAcrossTables`）・`IdentifierLengthLimitTests`（`Fit`）。
- 多バイトの長い名前の既定名：名前の DDL の往復（`Name/DdlRoundTrip`）が、方言ごとに決まった長い名前（`NameFuzzDiagrams.DerivedNameCases`＝乱数なし）で、名前の無い主キー・一意制約・外部キーの既定名、同じ親子の 2 本目の外部キーの既定名、合成名がぶつかって縮めた後に番号が付く名前を上限で縮めさせ、5 方言の実 DB に適用して取り込み直した差分が空であることを確かめる。名前の長さは上限の単位ごとに、縮めた名前の切れ目に端数が出る長さ（PostgreSQL・Oracle は 3 バイトの文字・SQL Server はサロゲートペア）と、番号の形だけはちょうど上限まで埋まる長さ（後ろに番号を足す誤りが上限を超える）を選ぶ。縮めるはずの名前が上限の内なら空振りとして赤。mutation 実証済み（切り詰めの単位を無視する・縮めた後ろに番号を足す）。
- mutation 実証済み。
- ガード：`rule:model-dialect-lookups`・`SyncPlanExpectationRows` の行 `diff-long-default-*`。

## 名前の上限の通知（NameLimitNotes）

名前の入力・ツール・方言の切替は、受け付けない名前を入口と同じ判定で知らせる。

- 判定は DDL・同期の入口と同じ `IdentifierLengthLimit.DescribeViolation`。写しを作らない。
- (1) GUI の名前の確定：`DiagramChangeTracker.NameEdited`（履歴へ積んだ編集でだけ発火。Undo / Redo・一括置換では発火しない。対象はテーブル名・カラム名・外部キー名・一意制約名）を `MainViewModel.OnNameEdited` が受け、図の対象 DBMS の上限で超過なら `NotifyStatus` で警告する（値は受け付ける）。
- (2) ツールの応答：`NameLimitNotes`（Model）が変更の前後の違反を比べ、その呼び出しで新しく生じたものだけを英語の注意文にする。MCP のツールホストは `Mutate`、内蔵チャットのツールは `ErDiagramDynamicTools.Execute` が同じ関数を通る。
- (3) 対象 DBMS の切替：`MainViewModel.CollectNamesRejectedBy` が切替先の上限で保存された名前を判定し、型の変換と同じ `ConfirmWarningDetails` に場所と理由つきで全件並べる。これだけでも確認のトリガーになる。
- ガード：`NameLimitStatusWarningTests`（4 種類の名前・MySQL の表せない文字とファイル名・Undo / Redo と丸ごと置換で警告しない・切替の確認の一覧とキャンセル）・`ToolScenarioTests`（行 `name-limit-*`＝両ホストで 5 つのツールと、以前からの違反を繰り返さないこと）・`NameLimitNotesTests`。mutation 実証済み。

## 一意制約

一意制約の正本は `Entity.UniqueConstraints`（`UniqueConstraint`＝Id / Name?〔null は生成時合成〕/ ColumnIds〔列 Guid・宣言順〕）。

- 取込は 5 方言とも真の UNIQUE 制約のみ（SQL Server=`is_unique_constraint=1`・SQLite=`origin='u'`・PostgreSQL=`contype='u'`・Oracle=`'U'`・MySQL=区別不能のため全一意インデックス。プレフィックス／関数インデックスは除外）。制約名は実名を永続化する（SQLite の自動名 `sqlite_autoindex_*` のみ null）。
- 未設定名は生成時に `UQ_{テーブル}_{列連結}` を合成する。規則の正本は `UniqueConstraint.SynthesizeName`（Provider を参照しない MCP ツールホストと共有するため Model に置く）。テーブル名・列名の安全化も `SynthesizeName` 自身が `ConstraintNames.SafeName` で行う。生成コードの `[UniqueConstraint(Name = …)]`・ツールの要約表示・DDL が同じ名前を作る。`UniqueConstraintNaming` は方言の安全化関数を受け取らずにこれを呼ぶ。
- 合成名がほかの制約の名前とぶつかるときは番号を足す。
  - `ConstraintNames.ResolveUniqueConstraintNames`：図全体を対象にする。予約するのは保存された一意制約名・保存された外部キー名・決めた順に加える合成名。ぶつかれば `_2` から空いた番号を `Fit` で上限に収める。主キーと名前の無い外部キーの既定名は予約しない（`PK_`・`FK_` で始まり、`Fit` で縮めても先頭が残るので `UQ_` の合成名とぶつからない）。
  - `ResolveUniqueConstraintName`：1 つの制約だけ（差分を通らない項目・SQLite の再構築の定義）。
  - `SynthesizeName` を直接呼ぶのは中の `SynthesizeFreeName` だけ。
  - DDL 生成・C# 生成・差分（`MatchSchemas` の後の複製の表で 1 回。`SchemaDiffItem.UniqueConstraintNames`〔表の追加〕と追加・作り直しの項目の `UniqueConstraintName`）・ツールの要約・GUI（`MainViewModel` が図の世代と方言の切替で捨てるキャッシュ）は、1 回の実行につき 1 回だけ解決する。
  - 名前の段の照合には使わない（図で名前を付けた制約だけを組む）。外部キー名の解決と `CollectExisting` もこの名前を避ける・数える。
  - ぶつかると、制約名・索引名がスキーマ単位の SQL Server・PostgreSQL・Oracle と、外部キーの索引名を持つ MySQL で、DDL・同期が名前の重複で失敗する。
  - 同期計画の総当たりの行：`{方言}-386-synthesized-unique-name`・`{方言}-synthesized-unique-name-cross-table`・`{方言}-synthesized-unique-name-foreign-key`。
  - ガード：`ConstraintNamesTests.ResolveUniqueConstraintNames_NumbersOnlyCollidingSynthesizedNames`・`SourceRuleTests` の規則 `unique-constraint-synthesize-name-calls`（構文木で数える。自己検査の行 `unique-constraint-synthesize-name-calls-forms`）・`ConstraintNameCreationPathTests` / `CodegenCaseTests` の行 `code-unique-constraint-name-*` のぶつかる行・`UniqueConstraintResolvedNameLimitTests.ResolvedName_FollowsCollisionsAcrossTables`・`rule:unique-constraint-synthesize-name-calls`。mutation 実証済み。
- 1 対 1 判定はモデルの `UniqueConstraints` を参照する（取込時判定・以降の自動再計算なし）。
- `SchemaSignature` へ含める。UNIQUE だけの差でも置換確認が出る。
- 文書 JSON は v1 のまま後方互換（旧ファイルは空リスト。`src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）。
- 列削除はその列を含む制約ごと削除する。縮めて別の意味の制約に変質させない（GUI は `RemoveColumnCommand` の 1 Undo 単位、MCP の remove_column も同カスケード）。
- C# リバースは往復対応：`[UniqueConstraint]` をパーサーが読む（プロパティ名→`[Column]` 逆写像）。属性なしは制約なしでコードが正。旧生成コードと区別不能なのでフォールバックしない。FK の ConstraintName / OnDelete / OnUpdate も `[NavigationReference]` の任意名前付き引数として往復する（既定値は出力省略）。

## 論理の制約（LogicalConstraints）

`Relationship.IsLogical` / `UniqueConstraint.IsLogical` が真の制約は、DB に作らない論理の制約（図の上と生成コードでは本物と同じに扱う）。

- DB に作る制約だけの図（DB の図）は `LogicalConstraints.ForDatabase` だけが作る。いつも新しい図・一覧を返す（ほかの値は元の図と同じ。論理の一意制約を持たない表は元のインスタンスのまま）。DDL・差分の入口がこれを通す（入口の一覧は `src/QuickER.Provider/CLAUDE.md`）。
- 本物の制約の名前は論理の制約に左右されない。
  - `ResolveForeignKeyNames` は、予約する表の制約名と名前つきの外部キー名を DB の図から集め、名前の無い論理のリレーションに既定名を付けない。論理の制約が既定名・合成名と同じ名前を持っていても、本物は DB の図で解いたのと同じ名前になる。
  - `ResolveUniqueConstraintNames` は、本物の一意制約の保存名と合成名を先に、論理の一意制約の保存名と合成名を後に決める。論理の一意制約の合成名は本物の名前を避けて番号を足す。
  - 崩すと、論理の制約を足しただけで DDL・差分の本物の名前がずれ、DB にある同じ外部キー・一意制約が作り直しの差分になる。
- ぶつかるかの判定（`CollectExisting`・`IsTaken`・`IsForeignKeyNameTaken`）は論理の制約の名前も数える（図の上では同じ名前の制約を 2 つ持たない）。名前の無い論理のリレーションは既定名を取らないので数えない。
- 図ファイルには `true` のときだけ書く（`src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）。複製（`UniqueConstraint.Clone`）は印を写す。
- 図が論理の制約を持つかは `LogicalConstraints.HasAny`。印を書けない形式（DBML・Mermaid）の欠落の告知が使う（形式ごとの扱いは `src/QuickER.Gui/Services/CLAUDE.md`「論理の制約（Excel 定義書）」と「出力形式の情報欠落告知（Mermaid / DBML）」）。
- ガード：`ConstraintNamesTests.ResolveNames_RealNamesIgnoreLogicalConstraints`（論理の制約が既定名・合成名と同じ名前を持つ形・名前の無い論理の一意制約が先に並ぶ形で、本物の名前が DB の図で解いた名前と同じ）・`ConstraintNamesTests` の `NonForeignKeyKinds` の `Logical`（名前の無い論理のリレーションが既定名を取らない）・`EntityCloneTests`（論理の印の複製）・`DocumentFormatTests`（行 `roundtrip-logical-constraint-flags-preserved-and-false-omitted` ほか）。mutation 実証済み（予約を図全体から取る・論理を飛ばさない・決める順を入れ替える・複製が印を落とす）。

## グラフ保存の対象にしない印（ExcludeFromGraphSave）

`Relationship.ExcludeFromGraphSave` が真のリレーションは、生成コードのグラフ保存・`IncludeGraph()`・子ごとの `MarkAdded`・カスケード削除の閉包から子を外す印（名前付きクエリの Include では今どおり読める）。DB・DDL・差分・同期には関わらない（DB の図を作る `LogicalConstraints.ForDatabase` は印を読まない）。

- 効くのは多対多でなく、列ペアがちょうど 1 つのリレーションだけ。GUI のチェックボックスは多対多で無効（`RelationshipViewModel.CanExcludeFromGraphSave`）、MCP の `add_relationship` は多対多で `true` を断る（`src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」）。
- 印は論理の印（`IsLogical`）と独立で、名前の解決（`ConstraintNames`）にも関わらない。
- 図ファイルには `true` のときだけ書く（`src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）。明示的な `null` は `bool` なので System.Text.Json が型不一致として拒否する。
- 図が印を持つかは `GraphSaveExclusions.HasAny`。印を書けない形式（DBML・Mermaid）の欠落の告知が使う（`src/QuickER.Gui/Services/CLAUDE.md`「出力形式の情報欠落告知（Mermaid / DBML）」）。Excel 定義書は印を運ぶ（同「グラフ保存の対象にしない印（Excel 定義書）」）。
- C# の生成コードは子の側のナビゲーションの cascade を `false` にして印を刻み、C# リバースはそれを印として読む（親参照の側の cascade はいつも `false` なので数えない。`src/QuickER.CodeGen.CSharp/CLAUDE.md`「グラフ保存が辿る子と論理の制約の印」）。DB 取込は印を運ばないので、マージ取込が現在の図の印を保つ。Excel 定義書と C# リバースのマージ取込は取込の印を採る（`src/QuickER.Provider/CLAUDE.md`「論理の制約と差分」）。構造の指紋（`SchemaSignature`）は印を記録する（印の違いだけでも置き換えの確認を出す）。
- GUI の印の変更は単独の 1 履歴（`DiagramChangeTracker` の追跡の宣言）。
- ガード：`DocumentFormatTests`（行 `roundtrip-graph-save-exclusion-flag-preserved-and-false-omitted`・`load-json-without-exclude-from-graph-save-yields-false`・`load-json-with-exclude-from-graph-save-true-yields-true`・`tryload-explicit-null-exclude-from-graph-save-rejected-as-invalid-json`）・`PropertyPanelCheckBoxUndoTests`（行 `relationship-exclude-from-graph-save`＝束縛・1 履歴・線は実線のまま・多対多で無効）・`TrackedPropertyUndoExhaustiveTests`（追跡の宣言）・`FormatRoundTripTests`（形の行 `graph-save-exclusion-carried-by-excel-reported-by-dbml-mermaid`）・`FormatMergeTests`（行 `merge-reconcile-graph-save-*`・`merge-excel-graph-save-*`・`merge-csharp-diagram-only-flags-*`）・`FormatRoundTripTests` の規則の行 `csharp-rule-graph-save-*`（C# リバースの読み方）。

## 同期の対象にしない印（ExcludeFromSync）

`Entity.ExcludeFromSync` が真のテーブルは、双方向同期の対象にしない印。印は同期だけに効き、DDL・差分には関わらない（DB には印の無い表と同じに作る。DB の図を作る `LogicalConstraints.ForDatabase` は印を読まない）。

- 生成：同期の支援の生成は印の表を同期の対象から外し、前の生成が張ったトリガーを実行時に落とす（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の対象の判定」・`src/QuickER.Runtime.Sync/CLAUDE.md`「図で同期の対象にしない表の片付け」）。
- 図ファイルには `true` のときだけ書く（`src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）。明示的な `null` は `bool` なので System.Text.Json が型不一致として拒否する。
- 複製（`Entity.Clone`）は印を写す。`Clone` は属性を 1 つずつ写すので、写し忘れると表の複製・貼り付け（`ToModel`→`Clone`）と C# 生成の主キーの読み替えの複製で印が消える。
- 図が印を持つかは `SyncExclusions.HasAny`。印を書けない形式（DBML・Mermaid）の欠落の告知が使う。
- GUI はテーブルのプロパティパネルのチェックボックスで付け外しし、変更は単独の 1 履歴（`DiagramChangeTracker` の追跡の宣言）。ViewModel はコンストラクタで写し `ToModel` で書く。カードの見た目は変えない。MCP は `set_entity_property` の `exclude_from_sync`（`src/QuickER.Mcp/CLAUDE.md`「set_entity_property」）。
- 形式：Excel 定義書はテーブル一覧の同期の列で運び（`src/QuickER.Gui/Services/CLAUDE.md`「同期の対象にしない印（Excel 定義書）」）、HTML 定義書は同じ語を書く。DBML・Mermaid は印を書けないので `SyncExclusion` で告知し、C# リバースはクラスの `[ExcludedFromSync]` で運ぶ（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の対象の判定」）。
- マージ取込：印を運ばない取込（DB 取込）は現在の図の印を保ち、Excel 定義書と C# リバースは取込の印を採る（取込元の DB の宣言を渡すか＝引数 `database`。`src/QuickER.Provider/CLAUDE.md`「論理の制約と差分」）。図の構造の指紋 `SchemaSignature` は印を `:NOSYNC` で数える（印だけを変えた取込でも置き換えの確認を出す）。
  - 壊すと：Excel・C# の往復か DB の取り込み直しで印が消え、同期しないつもりの表が同期される。
- ガード：`PropertyPanelCheckBoxUndoTests`（行 `entity-exclude-from-sync`）・`TrackedPropertyUndoExhaustiveTests`（追跡の宣言）・`DocumentFormatTests`（行 `roundtrip-sync-exclusion-flag-preserved-and-false-omitted`・`load-json-without-exclude-from-sync-yields-false`・`load-json-with-exclude-from-sync-true-yields-true`・`tryload-explicit-null-exclude-from-sync-rejected-as-invalid-json`）・`EntityCloneTests`（`Clone_PreserveId_KeepsConstraintIdsAsIs`・`Clone_NewId_RemapsConstraintColumnIds` が印の複製を見る）・`FormatRoundTripTests`（形の行 `sync-exclusion-carried-by-excel-reported-by-dbml-mermaid`／規則の行 `excel-rule-sync-cell-is-read-ignoring-case`・`excel-rule-cleared-sync-cell-reads-included-table`・`excel-rule-unknown-sync-value-is-rejected`）・`FormatMergeTests`（行 `merge-reconcile-sync-exclusion-flag-kept-on-same-table`・`merge-reconcile-sync-exclusion-flag-not-added-to-unflagged-table`・`merge-reconcile-sync-exclusion-flag-from-carrying-import-replaces-current`〔指紋の `:NOSYNC`〕・`merge-excel-sync-exclusion-*`・`merge-csharp-sync-exclusion-*`）・`CodeReverseCommandServiceTests.Run_DiagramOnlyFlags_TakeFlagsFromCode`（製品の C# リバースが印を運ぶ取込として呼ぶ）。

## 主キーの実効順

PK の順序の正本は `Entity.PrimaryKeyColumnIds`（列 Guid・宣言順）。読み手は `Entity.GetPrimaryKeyColumnsInOrder()` だけが決める。

- 実効順は、リスト内位置→列宣言順の安定ソート。リスト外の PK 列は列順で末尾。非 PK 列と解決不能 Guid は無視。空なら列宣言順へフォールバックする。
- どの列が PK か（膜）の正本は `Column.IsPrimaryKey`。リストは順序の上書き情報で、書き手側の保守は要らない（GUI の PK トグル・列削除はリストに触れない。stale Guid は読み手が無視。OFF→ON は旧位置復活で Undo と整合する）。
- 取込は 5 方言とも序数順に常時 populate する（SQL Server / MySQL＝ORDINAL_POSITION・PG＝unnest WITH ORDINALITY・Oracle＝position：いずれも ORDER BY 済みクエリの到着順を信頼する・SQLite＝PRAGMA table_info の pk 値を昇順ソート）。
- 順序が意味を持つ読み手（DDL の PK 句・同期の PK ADD・SQLite 再構築・PK 差分比較・EF Core HasKey・署名・FK 自動ペア化）へ素の `Columns.Where(IsPrimaryKey)` を書かない。リスト空の図では同じ結果になるため、ビルドも既存テストも緑のまま、取込図でだけ列順へ退行する。
  読み手切替済みの面は `TableConstraintLineBuilder`・SQLite の DDL／再構築・4 方言同期の PK ADD・`SchemaDiffService.PrimaryKeyColumnNames`（順序込みの比較。順序だけの差も AlterPrimaryKey）・`TableRebuildDefinition.ApplyPrimaryKeyChange`（target は別 Guid 空間のため名前写像で newDef のリストを丸ごと置換）・EF Core HasKey・`SchemaSignature`（実効順を署名。空リスト vs 同順 populate は署名一致）・`ForeignKeyColumnResolver`（自動ペア化の並び）。
- GUI は `EntityViewModel` が順序を保持する（防御コピー→`ToModel()` で書き戻し。VM に同一 merge 規則のミラーを持つので、相互参照 XmlDoc に従い片方だけ変えない）。パススルーを外すと「取込→保存」で順序が静かに消える。
- 文書 JSON は v1 のまま（旧ファイルは空リスト・明示 null は Normalize が修復する）。Clone / `DiagramMergeReconciler` は columnIdMap で張り替える（`UniqueConstraint.ColumnIds` と同型）。
- 編集経路は 2 つ。MCP／内蔵チャットの `set_primary_key`（テーブル名のみで照合する全体置換。挙げた列は NOT NULL 正規化・外れた列の NULL 許容は据え置き・列は最低 1 つ必要）と、GUI の「主キーの順序」カード（複合 PK のときだけ表示）。詳細は GUI・MCP の領域の CLAUDE.md に従う。一度でも順序を明示すると、その図では順序が固定される。
- 往復統合テストの不動点表明だけでは取込の順序喪失を検出できない（取込が順序を落とすと 1 回目の射影・再生成 DDL・2 回目の射影がそろって列順になり一致する）。5 方言の `*DdlRoundTripIntegrationTests` は起点 DDL の宣言順と突き合わせる `SchemaReapplyAssertions.ShouldHavePrimaryKeyOrder` を併用する。射影側の `PrimaryKey` は join 文字列なので、`BeEquivalentTo` がコレクション順序を既定で無視する List では検出できない。
- ガード：`EntityPrimaryKeyOrderTests`（merge 規則・Clone 張り替え）・`SchemaSignatureTests` の順序系・`EntityViewModelTests`（パススルー・並び替え行の実効順と行インスタンス使い回し）・`FormatRoundTripTests`（マージの行 `merge-reconcile-primary-key-order-follows-column-ids`・`merge-excel-*-primary-key-*`・`merge-excel-*-order-*`）・`DocumentFormatTests`（行 `*-primary-key-*`＝往復・欠落・明示 null の読み）・同期計画の期待の行の主キーの順序の行（`diff-pk-order-*`・`plan-rebuild-selected-alter-pk-remaps-pk-order` など）・`DialectDdlTableTests` の行 `ddl-pk-composite-follows-primary-key-column-ids`（DDL の主キーの句の並び）。
- 編集経路のガード：`UndoOperationTests`（行 `primary-key-*`＝Undo 1 回で戻る・NULL 許容の復活・端の行・ピン留めの履歴化）・`PrimaryKeyOrderCardTests`（カードの配線）・`ToolScenarioTests`（行 `primary-key-*`＝両ホストのツール）・`ErDiagramDynamicToolsPrimaryKeyTests`（GUI のツールの Undo）・`ErDiagramToolHostParityTests`（`EntitySnap.PrimaryKeyOrder`＝実効順と `StoredPrimaryKeyColumnIds`＝保存リストの列名写像〔解決不能 Guid は `?`〕の両方を射影し、順序の食い違いを検知する。最後に成功する `set_primary_key` は列宣言順と食い違う並び）・`DocumentFile/Format`・`DiagramEdit/UndoOps`。mutation 実証済み。

## 主キーの順序の出力判定

主キーの順序を生成物・DBML へ載せるか、欠落として告知するかの判定は `Entity.GetReorderedPrimaryKeyColumnNames()` だけ。

- MCP・内蔵チャットの `get_diagram_summary` は、主キーの順序が列の宣言順と食い違うときだけ `Primary key order:` 行を出す（判定は同じ関数）。
- 出力に載せるかの判定に使う 3 箇所：C# 生成の `[DbTableMeta].PrimaryKeyOrder`（`CSharpGenerationModelBuilder.BuildPrimaryKeyOrderArgument`）・DBML の `[pk]` 索引（`DbmlExporter`）・Mermaid の欠落告知（`MermaidExporter.DetectOmissions`）。
- 同じ関数を、上の要約の `Primary key order:` 行を出す 2 ホスト（`ErDiagramDynamicTools`＝内蔵チャット・`DocumentErDiagramToolHost`＝MCP）とモックのスキーマの書き出し（`MockSchemaSerializer`）も呼ぶ。
- 独自に「主キーが 2 列以上なら出す」などへ変えると、順序を明示していない図・宣言順どおりの図まで生成物と DBML 出力が変わる。今は食い違う図でだけ変わる（全フィクスチャ・サンプルの Entity 宣言部はバイト不変）。
- リバース側は主キー列とちょうど一致する指定だけを採り、部分的な指定を併合規則で「それらしく」受けない。生成側は常に主キー全列を実効順で書くので、欠けていれば手で壊した印。
- C# は順序が宣言順と食い違うテーブルにだけ `[DbTableMeta(PrimaryKeyOrder = new[] { … })]` をプロパティ名で出し、リバースが読む（食い違わない図の生成物はバイト不変）。キー列とちょうど一致しない指定（未知の名前・キーでない列・重複・過不足）は採らずに警告して宣言順にする。
- GUI のマージ取込は、コードが引数を書いていない（古い生成コード）テーブルに限り、主キー列の集合が列名で一致すれば現在図の順序を引き継ぐ（`ReverseMergePostProcessor.ApplyPrimaryKeyOrder`。規則の本体は Excel 定義書のマージ取込と共有する `Entity.InheritPrimaryKeyOrderFrom`。引数があれば、不整合で採らなかった場合もコードが勝つ＝`CodeReverseResult.TablesWithPrimaryKeyOrder`）。
- DBML は食い違うテーブルだけ主キーを列の `pk` でなく `Indexes` 先頭の `(列, …) [pk]` で書き、取込は `[pk]` 索引を構成列と順序として読む（一意制約は作らない・索引の名前は捨てる。列の `pk` と集合が違う／`[pk]` 索引が 2 つ／索引内の同じ列の重複は行を名指しして断る）。
- Mermaid は順序の構文が無いので `ExportOmissionKind.PrimaryKeyOrder` で告知する。Excel は順序を運ばない（docs に明記）。
- ガード：`CSharpReversePrimaryKeyOrderTests`（無明示と宣言順どおりの明示で生成物がバイト一致）・`FormatRoundTripTests`（C# の往復＝形の行 `csharp-reordered-primary-key`、不整合 6 種＝規則の行 `csharp-rule-primary-key-order-mismatch-*`、古い生成コードのマージで順序が保たれる＝マージの行 `merge-csharp-old-generated-code-keeps-current-key-order`、DBML の往復・列順どおりは出力不変＝形の行 `dbml-reordered-primary-key`・`dbml-primary-key-in-column-order-*`、他ツール形式・断る 4 条件＝規則の行 `dbml-rule-primary-key-*`・`dbml-rule-two-primary-key-indexes-are-rejected`・`dbml-rule-duplicate-column-in-primary-key-index-is-rejected`、Mermaid の告知＝形の行 `mermaid-primary-key-order-*`）・`FormatRoundTripTests`（形の行 `dbml-reordered-primary-key`・`dbml-primary-key-in-column-order-*`・`mermaid-primary-key-order-*`・`csharp-reordered-primary-key`・`csharp-description-and-primary-key-order`／規則の行 `dbml-rule-primary-key-*`・`csharp-rule-primary-key-order-*`）。mutation 実証済み。

## 列の NULL 許容（ColumnNullability）

- 列が NULL を持てるかは `ColumnNullability.AllowsNull`（NULL 許容の印があり、主キーの列でない）。主キーの列は図の `IsNullable` に依らず NULL を持てない（DB の主キーの制約。DDL も NOT NULL で作る）
- `Column` は JSON で保存する POCO なので、プロパティにせず静的な判定にする（読み取り専用のプロパティも書き出しの対象になり、図のファイルの形が変わる）
- 使う側：Provider の DDL（`DdlGeneratorBase`・SQLite の DDL）・同期スクリプト（`SyncScriptBuilderHelper`・MySQL / Oracle / PostgreSQL）・差分（`SchemaDiffService`）・同期計画（`src/QuickER.Provider/Sync/`）・計算列の注記（`ComputedColumnComment`）・GUI の列の読込（`ColumnViewModel`）・C# 生成の入口（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「主キーの列の NULL 許容」）。DDL と差分が別々の写しを持つと、1 か所だけ規則が変わって適用した直後に偽の差分が出る
- 写さない：`ColumnNullability` の外で、同じ列の `IsPrimaryKey` と `IsNullable` を 1 つの式で組まない（NOT NULL が欲しい箇所は `!AllowsNull`、三項は NULL 許容の分岐を先に書く）。否定の別名は持たない
- 例外は、主キーを NULL 許容と別の理由で外す「主キーでない NOT NULL の列」の判定の 3 か所だけ（主キーでない列では印がそのまま実効値で、`AllowsNull` だけでは値が決まらない）
  - `IdentityColumnComment`：主キーの採番列は生成コードの INSERT が送るので、外れるのは主キーでない採番列だけ
  - `MermaidExporter`：Mermaid の取込は主キーの標識の列を NOT NULL に戻すので、落ちるのは主キーでない列の NOT NULL だけ
  - `DiagramTypeConverter`：方言切替で行バージョンを失う NOT NULL の列を NULL 許容へ倒すとき、主キーの列は倒さない
- ガード：`SourceRuleTests` の規則 `column-nullability-copies`（src をシンボルで読み、`QuickER.Model.Column` の 2 つのプロパティを同じ受け手で組む最小の節〔`&&` / `||`・条件式・プロパティパターン・`and` / `or` のパターン・switch 式・switch 文〕を数える。例外は上の 3 か所を理由つきの既知の一覧で持つ。読みの限界は文をまたぐ組み合わせと、片方を変数に取ってから組む形。自己検査の行 `column-nullability-copies-forms`・`column-nullability-copies-inactive-branch`）。振る舞いは `DialectDdlTableTests`・同期計画の期待の行・`SchemaDiffServiceTests`、C# 生成は `CodegenCaseTests` の行 `compile-nullable-primary-key-sync` / `probe-inmemory-seed-nullable-primary-key` / `relation-nullable-primary-key-all-surfaces` ほか（詳細は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「主キーの列の NULL 許容」）。QuickER.Provider* は印の読み取りそのものも禁じる（規則 `provider-column-nullability-raw-reads`・→ `src/QuickER.Provider/CLAUDE.md`「主キーの列の NULL 許容」）。MCP のツールホスト（QuickER.Mcp.Tools）も同じ（規則 `mcp-tools-column-nullability-raw-reads`・→ `src/QuickER.Mcp.Tools/CLAUDE.md`「列の NULL 許容の印を直接読まない」）。mutation 実証済み
- 取込：Excel 定義書の取込と C# リバースも、列を組んだ直後にこの判定で NULL 許容の印を決め直す（`src/QuickER.Gui/Services/CLAUDE.md`「取込は主キーの列を NOT NULL で読む（Excel 定義書・C# リバース）」）。ガード：`FormatRoundTripTests` の規則の行 `excel-rule-primary-key-row-with-empty-required-cell-is-not-null`・`csharp-rule-nullable-key-property-is-not-null`・`rule:column-nullability-copies`・`rule:mcp-tools-column-nullability-raw-reads`・`DiagramEdit/Tools`（行 `summary-primary-key-column-flagged-nullable-shows-not-null`）

## リレーションの列ペア

リレーションの列対応の正本は `Relationship.ColumnPairs`（`RelationshipColumnPair`＝親列 Guid×子列 Guid・宣言順）。旧 `SourceColumnId` / `TargetColumnId` は後方互換なしで廃止した（旧文書 JSON の列ペア情報は読み捨て。Version 1 のまま）。

- 列ペアが唯一の正本で、推測フォールバックを持たない。列名解決は `ForeignKeyColumnPairResolver`（Provider）に 1 本化し、ペア 0 件（多対多・未設定）・解決不能な列を含む FK は、DDL の FK 句・FK 差分の対象外として明示スキップする。
- 取込は 5 方言とも全ペアを宣言順で正本化する（複合 FK に由来する取込警告は無い）。1 対 1 判定は列集合ベース。
- 作成時は親 PK 全列を自動ペア化する。列ごとに `ForeignKeyColumnResolver` の命名マッチを使い、重複子列を排除し、引き当て不能列はペアなしにする。
  子の主キー列は「①親テーブル名由来の名前一致」と「複合主キーの親の同名前段」だけを候補にする（識別関係を拾う）。単一主キーの親の同名一致（単独の `id` の誤爆）・FK 印・後方一致・自己参照では外す。複合主キーの親の同名前段でも、名前が単独の `id` の子の主キー列は外す（`id` はそれぞれの表自身の代理キー。`Projects(TenantId, Id)`→`Tasks(TenantId, Id, ProjectId)` の `Id` は①の `ProjectId` で解く）。ガード：`ForeignKeyColumnResolverTests`。
- 制約名は AI ツールと同じ `ConstraintNames.UniqueForeignKey`（衝突しなければ既定名のまま）。
- 同じ外部キー（親と子が向きまで同じで、列ペアの (親列, 子列) の集合が並びを問わず同じ）の判定は `Relationship.FindSameForeignKey` だけが持つ。多対多・列ペアの無い関係は、候補の側でも既存の側でも数えない（DDL に外部キーとして出ない。手で編集した図は列ペアを持つ多対多を持ちうる）。種別・制約名・論理の印・参照アクションは見ない。GUI の列ペアの編集と両ホストの `add_relationship` が通し、写しを作らない（`src/QuickER.Gui/ViewModels/CLAUDE.md`「リレーションの GUI」・`src/QuickER.Mcp/CLAUDE.md`「ツールの引数の形の検査」）。同じ親子の 2 本目は列ペアが違えば作れる。ガード：`RelationshipSameForeignKeyTests`（関数の契約の表＝入口から届かない形も行に置く：親だけ・子だけ違う同じ列 Id・候補と既存の列ペアを持つ多対多・空どうし・候補そのもの）。mutation 実証済み。
- 列削除は当該リレーションの全ペアをクリアする（線・種別・制約名は残す。1 Undo 単位。MCP remove_column とパリティ）。
- MCP / 内蔵チャットの add_relationship：`source_columns` / `target_columns`（並行配列・同数・宣言順・省略時は親 PK 全列自動ペア化）と任意の `constraint_name`。
  - 明示した親側の列が `Entity.IsCandidateKey`（主キー全列か一意制約の列集合と一致）でなければ、拒否せず注意文を添える（MySQL は一意でない索引列を参照できるため）。`ToolScenarioTests`（行 `note-add-relationship-explicit-non-candidate-key-is-reported-*`）が両ホストで固定する。
  - `constraint_name` は、図の既存の FK・PK・一意制約の名前（`ConstraintNames.CollectExisting`＝DDL が付ける名前）と大文字小文字を無視して衝突すれば拒否する。省略時は `ConstraintNames.UniqueForeignKey` が既定名・子の列名・番号の順に衝突しない名前を付ける。
  - remove_relationship は複数一致時に `constraint_name` で特定する（無指定なら候補列挙エラー。名前は上の「リレーションを選ぶ名前」）。
- DBML は複合 Ref 構文 `Ref: p.(a,b) < c.(x,y)` の出力＋取込（取込の列再推論は無く、Ref 行の列名が正本。不整合行はペアだけ破棄）。Excel/HTML 定義書は列セルをカンマ区切り複数列表記（`FK{n}` は複合の全構成子列に同番。`UQ{n}` と同流儀）。Mermaid は列構文が無いので出力現状維持、取込推論は PK 全列ペア化。
- Mermaid の必須のラベルは制約名を運ぶ。名前の無いリレーションの出力値は `relates`（`MermaidExporter.UnnamedRelationshipLabel`）。引用つきや複数語・図の中で重複するもの・主キー/一意制約名と重なるものは採らず、採らなかった関係は、既定名が空いていれば名前なし・ふさがっていれば `UniqueForeignKey`。ガード：`FormatRoundTripTests`（形の行 `mermaid-unnamed-relationships-relates`／規則の行 `mermaid-rule-repeated-label-is-not-adopted` ほか `mermaid-rule-*` のラベルの行）。
- 名前の無い関係の既定名がふさがっていれば一意化する規則は `ConstraintNames.NameUnnamedForeignKeys` が正本で、Mermaid・DBML・Excel 定義書の 3 取込と C# リバースが共有する。C# リバースは、解析の最後と GUI マージの補完（`ReverseMergePostProcessor.Apply`）の後の 2 回呼ぶ（補完が現在図の null で名前を戻すため）。明示された名前は重複していても変えない（PostgreSQL では外部キー名がテーブル単位で一意なため）。ガード：`FormatRoundTripTests`（形の行 `dbml-unnamed-relationships`・`excel-unnamed-same-pair`・`excel-single-unnamed`・`excel-named-row-takes-default`／規則の行 `dbml-rule-same-pair-twice-without-names-second-gets-unique-name`・`dbml-rule-single-unnamed-ref-stays-unnamed`・`dbml-rule-named-ref*`・`excel-rule-hand-written-empty-names-second-gets-unique-name`・`csharp-rule-two-unnamed-references-get-distinct-names-in-ddl`・`csharp-rule-single-unnamed-reference-stays-unnamed`・`csharp-rule-explicit-names-are-kept`／マージの行 `merge-csharp-current-with-duplicate-unnamed-references-gets-distinct-names`・`merge-csharp-names-supplied-by-current-diagram-are-kept`）。
- 生成コード（C#）はペア 2 組以上を対象外とする（`CodeGen_Warning_RelationshipCompositeSkipped` でナビゲーション / EF Core Fluent をスキップ。単一ペアは従来どおり）。C# リバースも単一列のみ。
