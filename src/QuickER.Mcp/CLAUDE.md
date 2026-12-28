# QuickER.Mcp

MCP ツール定義の正本（`ToolDefinition`・`ErDiagramToolCatalog`）、入口の引数検査、stdio サーバホストを持つ。
ファイルベースの実行ホストは `src/QuickER.Mcp.Tools/CLAUDE.md`、GUI 側のミラー（`ErDiagramDynamicTools`）は `src/QuickER.Gui/ViewModels/CLAUDE.md` を参照する。

## 外部 MCP サーバ

CLI `quicker mcp`（stdio）で、外部 AI エージェント向けに次のツールを公開する。

- ER 図編集 14 ツール（カタログ正本の 13 ＋ Mcp.Tools 側が足す `create_diagram`）
- 名前付きクエリ 3 ツール（`set_query` / `list_queries` / `remove_query`）
- コード生成 3 ツール（`generate_csharp` / `generate_ddl` ＋ 情報系の `get_generation_config_schema`）

`get_generation_config_schema` は quicker.json の全キーを機械可読 JSON で返す自己記述カタログ（`GenerationConfigSchema`）。
docs 不在の外部エージェントが config を自己発見的に書ける。

初期化時に設計既定ルールの instructions（`ErDiagramToolCatalog.ServerInstructions`・英語）を返し、`add_entity` のツール説明にも命名既定を記載する。
内容は命名（パスカルケース単数形）・既存様式追従・単一 PK・FK 手順など。**誘導のみで強制しない**（ルール外の図も扱える柔軟性を保つ）。

## ツール定義の正本と両ホストのパリティ

- ツール定義の正本は `QuickER.Mcp.ErDiagramToolCatalog`（**英語**）。内蔵チャットと共有する。
  - AI.Chat の `ErDesignProfile` がカタログ定義を直接束ね、LLM SDK 形式への変換は QuickER.AI の `ChatToolConverter`。CJK 混入は英語ガードテストが検知する。
- 意味論は GUI 側 `ErDiagramDynamicTools` のミラー。パリティテストが結果 ErDiagram の一致を検証する。
- 方言の名前の正本は `DialectNames`（QuickER.Dialects）、ツール名の正本は `ErDiagramToolNames`。ツールの説明の enum・説明文と検証・振り分けが同じ定数を読む。ガード：`McpToolStructureGuardTests`。
- 入力検証と応答の注意文は両ホスト共通。
  - 入力検証：空・片側が空（`dbo.`・`.T`。`add_entity` と `set_entity_property` の改名。使えない名前の判定と文は両ホストとも `ToolNameInputs` だけを通す＝`src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`）・大小無視で重複するテーブル名／同じテーブル内の列名・空の型・未知の `relationship_type`・同じ親子で同じ列ペア集合の FK の重複・図へ書く名前と型の表記の改行と制御文字（引数の一覧は `ToolNameArguments`、判定と文は Model の `NameControlCharacters.DescribeArguments`＝`src/QuickER.Model/CLAUDE.md`「名前に置けない文字（NameControlCharacters）」。ガード：`ToolScenarioTests` の行 `validation-name-control-character-*`）。
  - 応答の注意文：要約先頭の対象 DBMS・主キー列への `is_nullable=true` の無視（`set_column_property` と `add_column`）・列ペア推論の不足。
  - **検証はどの変更よりも前に置く**。GUI 側は変更をその場で VM へ反映するので、途中で弾くと一部だけ反映されて MCP と食い違う。
  - ガード：`ToolScenarioTests`（`ToolScenarioRows` の行＝入力の検証 `validation-*`・注意文 `note-*` ほか。1 行を両ホストのセッションで流し、拒否した呼び出しが図を変えないことも見る）。
- `remove_entity` はそのテーブルの名前付きクエリも消す。GUI は `RemoveEntityCommand` / `GroupRemoveEntitiesCommand` が共有の `EntityQueryRemoval` で退避し Undo で戻す（MCP は戻らない）。
- `remove_column` は名前付きクエリを書き換えず、削除した列を参照するクエリ（その列から型を借りるほかのテーブルのクエリを含む）を応答の英語の注意文で名指しする。`remove_entity` は、削除したテーブルの列から型を借りるほかのテーブルのクエリを同じく名指しする。両ホストが削除の前に `QueryColumnReferences.Find`・`FindForRemovedTables` で求め、文は `QueryColumnReferences.DescribeRemovedColumn`・`DescribeRemovedTable`（`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「列の削除とクエリの参照」）。ガード：`ToolScenarioTests`（行 `column-remove-referenced-by-queries-names-each-query`・`column-remove-condition-reference-is-case-insensitive`・`column-remove-not-referenced-keeps-previous-message`・`query-borrowed-column-remove-names-other-table-query-sqlite`・`query-borrowed-table-remove-names-other-table-query-sqlite`）。
- 図を変えるツールは名前付きクエリの Include を書き換えず、その呼び出しで使えなくなった Include を応答の英語の注意文で名指しする。両ホストとも、ツールの振り分けの外側（MCP は `DocumentErDiagramToolHost.Mutate`、内蔵チャットは `ErDiagramDynamicTools.Execute`）で呼び出しの前に `QueryIncludeBreaks.Capture`、後に `QueryIncludeBreaks.Find` と `QueryIncludeBreaks.Describe` を通す（`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「使えなくなった Include の名指し」）。ツールを数えないので、足したツールにも掛かる。注意文の並びは、ツールごとの注意文 → 名前の上限 → Include → 名前の引き継ぎ（下の「リレーションを名指しする名前」）。ガード：`ToolScenarioTests`（行 `query-include-break-relationship-remove-names-both-ends-sqlite`・`query-include-break-column-remove-clears-pairs-after-column-note-sqlite`・`query-include-break-primary-key-composite-names-related-key-sqlite`・`query-include-break-table-remove-skips-queries-removed-with-table-sqlite`・`query-include-break-already-broken-is-not-repeated-sqlite`・`query-include-break-other-relationship-change-adds-no-note-sqlite`。両ホスト）。
- `remove_column` は削除した列を子・親のどちらかの端に含むリレーションの列ペアをすべて外し（残りのペアだけの意味の違う外部キーへ縮めない）、そのリレーションを応答の英語の注意文で名指しする。名前は削除の後の図で求め（列ペアが外れると既定名の関係は選ぶための名前へ替わる。前の名前を示すと、案内どおりに付け直す呼び出しで選べないか、名前を引き継いだ別の関係に当たる）、替わったときは前の名前を添える（`RelationshipSelectionNames.DescribeSince`）。文は `ToolResponseText.DescribeClearedColumnPairs` の 1 か所で、両ホストが呼ぶ。注意文はクリア → クエリの順。名指ししないと、列ペアの無いリレーションは外部キーを作らないので、DDL・同期から外部キーが黙って消える。ガード：`ToolScenarioTests`（行 `column-remove-foreign-key-column-clears-relationship-pair-sqlite`・`column-remove-referenced-parent-column-names-cleared-relationship`・`column-remove-one-column-of-composite-pair-names-relationship-once`・`column-remove-column-in-no-relationship-names-nothing`・`column-remove-cleared-pairs-and-query-references-are-both-named`）・`DiagramEdit/Tools`。

## 個別ツールの規則

### set_primary_key

- テーブル名だけで照合する全体置換。挙げた列が指定順で主キーになり、他の列は外れる。
- 挙げた列は NOT NULL に正規化する。**外れた列の NULL 許容は据え置く**（外したことは「NULL を許してよくなった」を意味しない）。
- 列は最低 1 つ必要。このツールで PK を全解除できない（全解除は GUI の PK チェック）。
- 列解決は UNIQUE ツールと共有の `ResolveConstraintColumns`。
- MCP ホストの `add_column` / `set_column_property` も主キー列を NOT NULL へ正規化する（GUI の `ColumnViewModel` と同じ強制）。
- GUI ミラーを含め、リレーション参加列のロックを持たない。ファイルホストにロックの概念が無く、両ホストのパリティを優先した意図的な非対称。
  ロックされた列をツールで主キーから外すと、グリッドでは再チェックできず Ctrl+Z かリレーション削除でしか戻せない。
- ガード：`ToolScenarioTests`（行 `primary-key-*`）・`ErDiagramDynamicToolsPrimaryKeyTests`（GUI の Undo）・`ErDiagramToolHostParityTests`。
- 主キーの順序モデル全体は `src/QuickER.Gui/ViewModels/CLAUDE.md`「主キーの順序の GUI」を参照する。

### set_entity_property

- 指定したプロパティ（`new_table_name`・`memo`・`description`・`exclude_from_sync`）だけを変え、どれも無ければ断る。
- 任意の bool の `exclude_from_sync` は同期の対象にしない印（`Entity.ExcludeFromSync`＝`src/QuickER.Model/CLAUDE.md`「同期の対象にしない印（ExcludeFromSync）」）を付け外しする。今と同じ値なら変更なし（MCP は図を書かず、GUI は履歴を積まない）。GUI のホストの 1 回の変更は単独の 1 履歴。
- `get_diagram_summary` は印のテーブルの見出しの後ろに両ホスト同じ英語の固定文の印 `(no-sync)` を付ける。
- ガード：`ToolScenarioTests`（行 `entity-set-exclude-from-sync-sets-and-clears-sqlite`・`no-op-set-entity-property-same-sync-flag-does-not-write`・`no-op-set-entity-property-same-sync-flag-true-from-file-does-not-write`（図のファイルが持つ印＝GUI は読込の ViewModel の写しを通る）・`summary-marks-table-excluded-from-sync-sqlite`）・`UndoOperationTests`（行 `tool-set-entity-property-exclude-from-sync-pushes-property-change-command`）・`ErDiagramToolHostParityTests`（表の写しに印）

### set_unique_constraint と remove_unique_constraint

- `set_unique_constraint` は (テーブル, 列集合) で照合する upsert。既存 Id を温存する。再定義で `name` を省くと保存した名前が外れ、外れたときだけ答えが名指しする（`ToolResponseText.DescribeOmittedUniqueConstraintName`）。要約は、保存した名前の無い一意制約の合成名に `(default name)` を付ける。ガード：`ToolScenarioTests`（行 `unique-constraint-set-omitted-name-is-reported-only-when-lost-sqlite`）
- 任意の `is_logical`（論理の一意制約）は、新しい制約では省けば false、再定義では省けば今の印を保ち、今と同じ値なら変更なし（MCP は図を書かず、GUI は履歴を積まない）。1 回の呼び出しは、変わる面（名前・印・構成列の並び）の数に依らず GUI の 1 履歴で、`MainViewModel.ApplyUniqueConstraintRedefinition` の 1 か所が当てる（1 つだけなら画面の編集と同じ `PropertyChangeCommand` か `ChangeUniqueConstraintColumnsCommand`、2 つ以上なら `SnapshotChangeCommand` 1 つ）。ガード：`ToolScenarioTests`（行 `unique-constraint-set-logical-adds-logical-constraint-sqlite`・`unique-constraint-set-upsert-changes-logical-flag-sqlite`・`unique-constraint-set-upsert-omitted-logical-keeps-flag-sqlite`・`no-op-set-unique-constraint-same-logical-flag-does-not-write`）・`UndoOperationTests`（行 `tool-set-unique-constraint-reorders-columns`・`tool-set-unique-constraint-upsert-name-only-pushes-one-property-change`・`tool-set-unique-constraint-upsert-logical-flag-only-pushes-one-property-change`・`tool-set-unique-constraint-upsert-name-and-logical-flag-push-one-snapshot`・`tool-set-unique-constraint-upsert-name-and-order-push-one-snapshot`・`tool-set-unique-constraint-upsert-logical-flag-and-order-push-one-snapshot`・`tool-set-unique-constraint-upsert-name-logical-flag-and-order-push-one-snapshot`）
- どちらも `get_diagram_summary` に反映される。一意制約のモデルは `src/QuickER.Model/CLAUDE.md`「一意制約」を参照する。

### add_relationship と remove_relationship

- `add_relationship` は `source_columns` / `target_columns`（並行配列・同数・宣言順）を受ける。省略時は親 PK 全列を自動ペア化する。
- 明示した親側の列が `Entity.IsCandidateKey`（主キー全列か一意制約の列集合と一致）でなければ、拒否せず注意文を添える（MySQL は一意でない索引列を参照できるため）。ガード：`ToolScenarioTests`（行 `note-add-relationship-explicit-non-candidate-key-is-reported-*`）
- 任意の `constraint_name` は、使えない名前か、図の既存の FK・PK・一意制約の名前（DDL が付ける名前と、全部の表の主キーの既定名）と大文字小文字を無視して重なれば拒否する（判定は `src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`）。
- 省略時は `ConstraintNames.UniqueForeignKey` が既定名・子の列名・番号の順に衝突しない名前を付ける。
- 多対多に `source_columns`・`target_columns` を渡せば、どの変更よりも前に両ホスト同じ英語の固定文で断る（`set_relationship_property` は、変えた後の種別が多対多のとき。GUI のホストの文は resx の `Tool_RelationshipColumnPairsManyToMany`）。断らずに捨てると、列の対応を足したと答えて何も変わらない。ガード：`ToolRoundTripTests`（断る指定の宣言 `ToolRoundTripRefusals`）・`ToolScenarioTests`
- 論理のリレーションの列ペアの推論の注意文は DDL に触れない（論理の外部キーは DDL に出ない）。ガード：`ToolScenarioTests`（行 `note-add-relationship-logical-incomplete-pairs-does-not-mention-ddl-*`）
- 同じ親子で同じ列ペアの集合（並びを問わない）の外部キーが既にあれば、相手の制約名を名指しして断る。判定は GUI の列ペアの編集と同じ `Relationship.FindSameForeignKey`（`src/QuickER.Model/CLAUDE.md`「リレーションの列ペア」）。多対多・列ペアの無い関係は、どちらの側でも数えない。ガード：`ToolScenarioTests`（行 `validation-relationship-same-column-pairs-twice-is-rejected`・`validation-relationship-same-column-pairs-other-order-is-rejected`・`validation-relationship-different-column-pairs-is-allowed`・`validation-relationship-many-to-many-twice-is-allowed`・`validation-relationship-same-columns-as-many-to-many-with-pairs-is-allowed`）
- 任意の `is_logical`（論理のリレーション）が真で `constraint_name` を省くと、既定名を付けずに名前の無いまま作り、候補キーの注意文も付けない。本物のリレーションの注意文は、親から論理の一意制約を除いた `LogicalConstraints.WithoutLogicalUniqueConstraints` で判定する（両ホストがこの 1 つを呼ぶ。論理の一意制約は DB に作られず `FOREIGN KEY` を支えないため）。名前の衝突は論理の制約の名前も数える。ガード：`ToolScenarioTests`（行 `relationship-add-logical-without-name-stays-unnamed-sqlite`・`note-add-relationship-logical-non-candidate-key-has-no-note`・`note-add-relationship-parent-unique-only-by-*`・`logical-constraint-names-are-counted-as-taken`）
- 任意の `exclude_from_graph_save`（グラフ保存の対象にしない印）は省けば false。多対多（`ManyToMany`）で真なら、どの変更よりも前に両ホスト同じ英語の固定文で断る（多対多では生成がナビゲーションを作らず、印が効かないため。GUI のホストの文は resx の `Tool_RelationshipGraphSaveExclusionManyToMany` で、中立が同じ英語）。要約の行には `logical` の後ろに印 `no-graph-save` を付ける。ガード：`ToolScenarioTests`（行 `relationship-add-excluded-from-graph-save-keeps-flag-and-default-name-sqlite`・`relationship-add-many-to-many-excluded-from-graph-save-is-rejected-sqlite`・`summary-marks-relationship-excluded-from-graph-save-sqlite`）・`UndoOperationTests`（行 `tool-add-relationship-excluded-from-graph-save-pushes-add-relationship-command`）
- 任意の `on_delete`・`on_update`（参照アクション）は省けば NO ACTION。値は `ForeignKeyReferentialActionHelper.TryParse`（Model）が読む表記（大文字小文字・空白・`_`・`-` のゆれ）で、読めない値は引数の名前・値・候補の一覧（`ErDiagramToolCatalog.ReferentialActionValues`＝Model の `ToSqlText` の写し。QuickER.Mcp は Model を参照しない）で断る。多対多で NO ACTION でない値は、グラフ保存の印の検査の後・列ペアの解決の前に両ホスト同じ英語の固定文で断る（GUI のホストの文は resx の `Tool_ReferentialActionManyToMany`）。方言が表せない参照アクションの扱いは DDL・同期の側（`src/QuickER.Provider/CLAUDE.md`「参照アクションの畳み込み」）で、ツールは方言で断らない（GUI の編集口と同じ）。ガード：`ToolScenarioTests`（行 `relationship-add-referential-actions-sqlite`）・`McpToolStructureGuardTests.ReferentialActionValues_MatchModelAndToolSchemas`
- `remove_relationship` は複数一致時に `constraint_name` で特定し、無指定なら候補列挙エラーにする（先頭を黙って削除しない）。答えは、消した関係の名前と列の対応と、同じ親子に残る関係の今の名前と列の対応を示す。
- `get_diagram_summary` に列ペアと制約名を表示する。NO ACTION でない参照アクションは列ペアの後ろに `, on delete …`・`, on update …` で書く（`ToolResponseText.DescribeReferentialActions` の 1 か所で、両ホストが呼ぶ）。ガード：`ToolScenarioTests`（行 `summary-shows-referential-actions-other-than-no-action-sqlite`）。論理のリレーション・一意制約の行には両ホスト同じ英語の固定文の印 `logical` を付ける。ガード：`ToolScenarioTests`（行 `summary-marks-logical-relationship-and-unique-constraint-sqlite`）

### リレーションを名指しする名前

- 要約の行の `[…]`・候補の一覧・注意文・答え・`list_queries` の Include が示す名前と、`constraint_name`（`remove_relationship`・`set_relationship_property`・`set_query` の `includes`）が受ける名前は、Model の `RelationshipSelectionNames` だけが決める（`src/QuickER.Model/CLAUDE.md`「リレーションを選ぶ名前（RelationshipSelectionNames）」）。示した名前は必ずその関係 1 本を選ぶ。示す所だけが別に作ると、名前の無い論理・多対多・列ペアの無い関係を、AI が読んでも選べない。
- 名前の無い外部キーの既定名は並び順で決まるので、1 回の変更で別の関係が同じ名前を引き継ぐことがある。両ホストの振り分けの外側（MCP は `Mutate`・内蔵チャットは `Execute`）が変更の前後を `RelationshipSelectionNames.DescribeHandovers` で比べ、引き継いだ名前と、その名前がいま選ぶ関係の列の対応を注意文で名指しする。名指ししないと、続けて消す呼び出しが前に読んだ名前で別の関係を消す。
  - 残る形：同じ呼び出しをもう 1 度送ると、引き継いだ関係に当たって成功する。1 度目の答えの注意文と残りの一覧で知らせ、断らない（渡された名前が古いかを、ステートレスなホストは見分けられない）。
- 選ぶための名前（`unnamed-…`）を新しい名前（`constraint_name`〔`add_relationship`〕・`new_constraint_name`）に渡せば断る。保存すると、選ぶための名前が本物の制約名になって DDL に出る。図の中の関係の名前と一致するときだけ断り、似た形の名前は通す。
- ガード：`ToolRoundTripTests`（行 `relationship-names-*`＝名前の形 2 本・3 本の組 × 12 の操作 × 何本目か を両ホストで流し、前と後の名前がどれを選ぶか・引き継ぎの名指しの過不足・内蔵チャットの Undo の後に名前が戻ることを見る。`relationship-names-spelling`・`relationship-names-as-new-name`・`relationship-selectable-*`）・`RelationshipSelectionNamesTests`・`SourceRuleTests` の規則 `tool-relationship-names`（ツールの面で、保存された制約名の読み取り・DDL の名前の解決の呼び出し・`(unnamed` の文字列を禁じる）。mutation 実証済み。
  - 2 本の関係の種類 × 名前の形 × 向き × 名前を示すツールの総当たりは `ToolNameFormTests`（示された名前を、名前で選ぶ引数の全部へ渡し、その 1 本だけに当たるかを両ホストで見る。片方の関係だけが特別な名前を持つ逆向きの組は夜間に流す）。いま 1 本に決まらない組は `ToolNameFormKnownFailures`。

### set_relationship_property

- 既存のリレーションの種別・列ペア・参照アクション・論理の印・グラフ保存の対象にしない印・制約名のうち、渡したものだけを変える。どれも無ければ断る。リレーションは `remove_relationship` と同じ選び方（両ホストの `FindRelationship` を共有）。答えは、変えた後の名前と列の対応を示す。
- **`add_relationship` と同じ判定を通し、判定を写さない**：参照アクションの読み方（`ForeignKeyReferentialActionHelper.TryParse`）・多対多のグラフ保存の印と参照アクションの拒否（同じ固定文）・列ペアの解決（`add_relationship` と同じ関数）・同じ外部キー（`Relationship.FindSameForeignKey`）・制約名の判定（`ToolNameInputs`）。違いは自分を数えないことだけ（同じ外部キーには自分の Id を渡し、名前の重複は自分の Id を除く）。写すと、`add_relationship` が断る形をこのツールが通して（またはその逆で）、作れない図ができる。
  - 検査はどの変更よりも前に、両ホスト同じ順で行う：変えるものが無い → 種別 → ON DELETE → ON UPDATE → 多対多のグラフ保存の印 → 多対多の参照アクション → 多対多の列の指定 → 列ペアの解決 → 種別か列ペアを渡したときの同じ外部キー → 選ぶための名前の指定 → 新しい名前の重複。
  - ガード：`ToolScenarioTests`（行 `relationship-set-property-rejections-leave-diagram-unchanged-sqlite`・`relationship-set-property-to-sibling-column-pairs-is-rejected-sqlite`・`no-op-set-relationship-property-same-values-does-not-write`＝自分とは比べない・`relationship-add-referential-actions-sqlite`）・`McpToolStructureGuardTests.ReferentialActionValues_MatchModelAndToolSchemas`・`ErDiagramToolHostParityTests`。
- `new_constraint_name` は空・空白だけなら保存した名前を外し（`set_unique_constraint` と同じ）、ほかは `SchemaNames.ToStoredForm` で前後の空白を除く。
- 多対多へ変えると列ペアを空・参照アクションを NO ACTION にし（GUI の種別の切り替え `EnsureColumnSelectionConsistency`・`EnsureReferentialActionConsistency` と同じ）、グラフ保存の印は保つ。外したものは答えが名指しする（`ToolResponseText.DescribeManyToManyReset`）。列ペアを変えると新しい子列に外部キーの印を付け、子列でなくなった列の印は外す（MCP は `Mutate` の `ReleaseForeignKeyMarks`、GUI は列のルール）。
- **GUI のホストは 1 回の呼び出しを、変わる面の数に依らず 1 履歴で当てる**（`MainViewModel.ApplyRelationshipRedefinition`＝`src/QuickER.Gui/ViewModels/CLAUDE.md`「リレーションの GUI」）。今と同じ値だけなら変更なし（MCP は図を書かず、GUI は履歴を積まない）。面ごとに履歴を積むと、1 回の呼び出しを戻すのに Undo が何回も要り、途中の段で図が呼び出しの前にも後にも無かった形になる。
  - ガード：`UndoOperationTests`（行 `tool-set-relationship-property-type-only-pushes-grouped-type-change`・`tool-set-relationship-property-column-pairs-only-pushes-column-pairs-command`・`tool-set-relationship-property-on-delete-only-pushes-one-property-change` ほか面 1 つの行・`tool-set-relationship-property-several-properties-push-one-snapshot`・`tool-set-relationship-property-to-many-to-many-pushes-grouped-type-change`・`tool-set-relationship-property-same-values-pushes-no-history`）。
- 種別・列ペア・`is_logical=false` のどれかを渡した呼び出しは、列ペアの無い関係が DDL に外部キーを作らないこと・親側の列が候補キーでないことを、`add_relationship` と同じ注意文で知らせる。外部キーの形に触れない呼び出し（名前だけなど）には付けない。ガード：`ToolScenarioTests`（行 `note-set-relationship-property-without-pairs-is-reported-when-foreign-key-changes`）
- 使えなくなった Include は、ほかのツールと同じく振り分けの外側が名指しする（種別を多対多へ・列ペアを外すなど）。リレーションを削除して追加し直すと Include が切れるので、列の削除の注意文と列ペアの推論の注意文は、直し方としてこのツールを案内する。
- ガード：`ToolScenarioTests`（行 `relationship-set-property-changes-each-property-alone-sqlite`・`relationship-set-property-changes-several-properties-at-once-sqlite`・`relationship-set-property-to-many-to-many-clears-pairs-and-actions-sqlite`・`relationship-set-property-empty-new-constraint-name-removes-name-sqlite`・`relationship-set-property-selects-like-remove-relationship`・`relationship-set-property-rejections-leave-diagram-unchanged-sqlite`・`relationship-set-property-to-sibling-column-pairs-is-rejected-sqlite`・`no-op-set-relationship-property-same-values-does-not-write`・`query-include-break-set-relationship-type-many-to-many-names-includes-sqlite`）・`UndoOperationTests`（行 `tool-set-relationship-property-*`）・`ErDiagramToolHostParityTests`（`RelSnap` に参照アクションと 2 つの印）。

### set_query

- (テーブル名, クエリ名) 照合の一発定義 upsert。既存 Id を温存し、全戻り形 × 全実装方式に対応する。
- 既存のクエリの書き換えで省いた項目は、実装方式と SQL（方言ごと）だけを据え置き、ほかは消える。消えた項目は、答えが引数の綴り（配列の中は `parameters[].omit_when`）で名指しする（`QueryRewriteOmissions`）。説明だけを直すつもりの呼び出しが、一覧に本文の出ない SQL を消し、全件取得のクエリに変えるのを防ぐため。
  - `sql` は、渡した方言だけを置き換える。渡さない方言・`null`・`{}` は据え置き、空・空白だけの文字列はその方言を消す。据え置いた方言と消した方言は、答えが名指しする。`implementation` を明示して sql 以外へ変えれば、SQL は残らない。
  - 据え置いた SQL も今のパラメータで検査し、断るときは保存済みの SQL であることと方言・直し方を書く（`SavedSqlDiagnostic`）。検査しないと、パラメータを外した書き換えの後で生成が止まる。
  - 手で編集した図の、知らない方言のキーは残し、綴りの大文字小文字だけが違う方言は同じ方言とみなす。保存済みの辞書は書き換えずに新しく作る（内蔵チャットの図の写しは定義を共有するので、断った呼び出しが図を変える）。
  - `list_queries` は、`set_query` で書ける項目を全部、引数の綴りの印（`(omit_when: null)`・`(allow_null)`・`(is_nullable: false)`・`desc`・`parent` / `child`）で出す。印はチャットの表示言語でも訳さない（`QueryListingText`）。SQL は方言と文字数だけを出し、`table_name` と `query_name` で 1 つを指したときに本文を出す。いつも本文を出すと、一覧を見るたびに長い SQL が AI の文脈に入る。
  - ガード：`ToolRoundTripTests`（答えの文だけを読んで書き戻す `query-round-trip-*`・`query-keep-*`・省ける引数を 1 つずつ省く `omit-*`・一覧の絞り込み `query-list-*`。スキーマに引数を足して、読める答えか省いた行が無ければ `WritableArguments_AreReadableFromAnswers`・`WritableArguments_HaveOmissionRows` が赤になる）
- 定義時に次を検証し、失敗は保存しない。
  - DSL 構文（`QueryConditionParser`）・列名・`@パラメータ`の実在
  - 生 SQL（`RawSqlAnalyzer`。未宣言は拒否、未使用・複文は警告のみ）
  - 構造と、生成で必ずエラーになる構造規則（`QueryDefinitionRules.Validate`）
- `QueryDefinitionRules.Validate` は生成器・GUI のクエリ定義ダイアログと判定も文言も共有する。ガード：`QueryToolGenerationRuleTests`（同じ定義を生成器と `set_query` の両方へ流して照合）。
- `order_by` は list / single / projection の簡易 DSL のみ。implementation が sql 以外のときの `sql`・dsl 以外のときの `condition` は保存しない警告（GUI のクエリ定義ダイアログと同じ図の中身）。SQL 無しの sql 方式も警告のみ。
- 戻り形・実装方式で使わない欄は断る（`QueryToolCore` のエラー）：sql・manual の `order_by`（`OrderByRequiresDsl`）・scalar でない `scalar_type`（`ScalarTypeRequiresScalar`）・projection でない `fields` / `result_type_name`（`ProjectionFieldsRequireProjection`）・使えない形の `includes` / `include_graph`（`IncludeUnsupportedShape`・`IncludeGraphUnsupportedShape`）。GUI のクエリ定義ダイアログはこれらを表示せず書き出さないので、図の中身をそろえ、エージェントに入力の誤りを知らせる（保存せずに警告だけだと、エージェントが並び順・型・ナビゲーションの指定が消えたことに気づきにくい）。ガード：`ToolScenarioTests`（行 `query-set-order-by-with-sql-implementation-fails-sqlite`・`query-set-order-by-with-manual-implementation-fails-sqlite`・`query-set-scalar-type-with-list-fails-sqlite`・`query-set-fields-with-list-fails-sqlite`・`query-set-result-type-name-with-single-fails-sqlite`・`query-set-include-graph-count-dsl-unsupported-shape-fails-sqlite`。両ホスト）。mutation 実証済み（4 つの判定を 1 つずつ外すと赤）
- `include_graph`（真偽値）は名前付きクエリの印 `IncludeGraph` を保存し、`list_queries` は印のあるクエリに `include graph: yes` を書く（→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「一緒に取るナビゲーション（Include）」）。
- `includes` の要素の `end`（`parent` / `child`・省略できる）は、相手の表がどちらの端かを名指す。自己参照は 1 本のリレーションが両方の端を持つので、親参照を読むには `end` が要る。
  - 省略（空も同じ）は、自己参照なら子の端、ほかのリレーションは表の名前で決まる端。大文字小文字と前後の空白は見ない。
  - 自己参照でない相手に合う端を付けた指定は、省いたときと同じに保存する。合わない端は `IncludeEndMismatch`、`parent`・`child` でない値は `IncludeInvalidEnd` で断る。黙って読み替えると、エージェントが親を読むつもりのクエリに子の一覧が付く。
  - 端で絞った後に 2 本以上残れば `constraint_name` が要る（`IncludeAmbiguous`）。向きの違う 2 本は `end` だけで選べる。
  - ガード：`ToolScenarioTests`（行 `query-set-includes-end-self-reference-parent-saves-sqlite`・`query-set-includes-end-self-reference-both-ends-saves-sqlite`・`query-set-includes-self-reference-is-child-collection-saves-sqlite`・`query-set-includes-end-matching-other-table-child-saves-sqlite`・`query-set-includes-end-matching-other-table-parent-saves-sqlite`・`query-set-includes-end-mismatch-*`・`query-set-includes-end-unknown-value-on-*`・`query-set-includes-end-two-self-references-need-constraint-name-sqlite`・`query-set-includes-end-two-self-references-chosen-by-constraint-name-sqlite`・`query-set-includes-end-chooses-between-opposite-relationships-sqlite`。両ホスト）。形の検査で崩す元は `ToolArgumentFuzzSeed` の `includes`。
- パラメータの `omit_when`（簡易 DSL）と `allow_null`（生 SQL・手動実装のスカラー）は、方式に合わなければ `QueryDefinitionRules.Validate`（`OmissionRequiresDsl`・`AllowNullRequiresSqlOrManual`・`AllowNullOnList`）で断る。GUI のクエリ定義ダイアログは同じ形で欄を表示せず書き出さない（→ `src/QuickER.CodeGen.UI/CLAUDE.md`「クエリ定義ダイアログの欄の表示と書き出し」）。`list_queries` は印を `set_query` の綴りのまま ` (omit_when: null)`・` (allow_null)` で書く。規則の詳細は `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「省略できるパラメータ」「null を許すパラメータ（生 SQL・手動実装）」。
- パラメータの `source_table`（省略できる）は、`source_column` を引く表を名指す（省略はクエリの表。表名の照合は `table_name` と同じ `SchemaLookup.FindEntity`）。パラメータはほかの表の列から型を借りられる（範囲の正本は `QueryParameterSources`＝→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「パラメータが型を借りる列」）。`source_column` の中を `表.列` として読まないのは、スキーマで修飾した表名・ドットを含む名前で分け方が決まらないため。`source_column` の無い `source_table` は `ParameterSourceTableWithoutColumn`、図に無い表は `ParameterSourceTableNotFound`、射影フィールドの `source_table` は `ProjectionFieldSourceTableNotAccepted`（射影フィールドはクエリの表の列だけを写す）で断る。`list_queries` はほかの表の列から借りたパラメータを `column 表.列` で書く（クエリの表の列は列名だけ）。形の検査はスキーマの文字列の引数として入口が見る（崩す元は `ToolArgumentFuzzSeed` の `list2` の 2 つ目のパラメータ）。ガード：`ToolScenarioTests`（行 `query-set-parameter-source-table-*`・`query-list-borrowed-parameter-*`。両ホスト）。
- 図の方言で使えない型トークン（パラメータ・射影フィールド・`scalar_type`）は、場所ごとの警告（`ParameterTypeUnusable`・`ProjectionFieldTypeUnusable`・`ScalarTypeUnusable`）で名指しし、定義は書かれた綴りのまま保存する。確定を止めない GUI のクエリ定義ダイアログにそろえるためで、応答には直すまで生成が止まることも書く。列から型を借りるものは見ず、図の方言が知らない名前なら判定しない。
  - 判定（→ `src/QuickER.Provider/CLAUDE.type-notation.md`「型トークン 1 つの判定（QueryTypeTokenResolver）」）は、DB に依存しない契約 `IQueryTypeTokenResolver`（`QuickER.CodeGen.CSharp`）で合成ルートから渡す。CLI は生成と同じプロバイダの登録（`GenerationExecutor.QueryTypeTokens`）、内蔵チャットは `IErDiagramHost.Providers` を使う。`QuickER.Mcp.Tools` から `QuickER.Provider` への参照は足さない。
  - 文字列でない型のパラメータの `null_or_empty` は、同じ口で C# の型を引いて警告（`ParameterEmptyOmissionUnusable`）で名指しし、保存する。借りた列の型は `FindColumnTypeName` で引く（判定は → `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「省略できるパラメータ」）。使えない型には重ねて出さない。
  - 渡す引数は必須にする。省略できる形にすると、渡し忘れた面だけ警告が黙って出なくなる。
  - 文に入る型の綴りの改行は空白へ畳む（「ツールの応答の改行」）。条件と列の型の整合は、生成の設定（値オブジェクトなど）に左右されるので、ここでは見ずに生成時に任せる。
  - ガード：`ToolScenarioTests`（行 `query-set-parameter-type-unusable-warns-sqlserver` など、3 つの場所 × 5 方言を両ホストで・`query-set-empty-omission-on-non-string-warns-sqlserver` など 5 方言・`query-set-unusable-type-same-definition-warns-without-writing-sqlserver`＝同じ定義では警告だけで図を書かない）・`QueryToolFormatterTests`（行 `formatter-set-query-unusable-types-english`・`formatter-set-query-unusable-types-localized-en`・`formatter-set-query-unusable-types-localized-ja`・`formatter-set-query-unusable-types-fold-line-breaks-english`・`formatter-set-query-unusable-types-fold-line-breaks-localized-en`・`formatter-set-query-unusable-types-fold-line-breaks-localized-ja`）・`DocumentErDiagramUnknownTargetDbmsTests`・`McpServerE2ETests.McpServer_RoundTripsOverStdio`（CLI が判定を渡す）。mutation 実証済み。

## ステートレス設計

- `file`（図 JSON パス）は `FileParameterInjector` がツール単位で機械注入する。図を対象にするツールだけで、引数不要の `get_generation_config_schema` は対象外。
- 毎呼び出しが「読込→変更→保存」で完結する。実行ホストと同一プロセス内の直列化は `src/QuickER.Mcp.Tools/CLAUDE.md`「呼び出しの直列化」を参照する。
- 安全策：変更系はファイル不在（`create_diagram` へ案内）・非 DiagramDocument JSON・新フォーマット版（`IsNewerFormat`）を拒否する。`create_diagram` は既存ファイルを上書きしない。
- **レイアウトはサーバが書かない**。新規作成はスキーマのみの文書（GUI で開くと全体自動整列）。既存ファイルへの追加分は GUI 読込時に `AutoLayoutService.LayoutAppend` が配置する（既存不動・空き領域へ追記。マージ取込の新規テーブルも同経路）。
- GUI で開いている図は外部変更検知で追従する。

## コード生成ツール

- コード生成ツールは合成ルート CLI 側の `CodeGenToolSet`。`GenerationExecutor` の ParseResult 非依存コアを流用し、`quicker generate` の挙動はバイト不変。
- **結果テキストは英語固定**。生成コアが CLI と resx を共有するため、`CodeGenToolSet.Dispatch` が実行中だけ `CurrentUICulture` を InvariantCulture にして finally で戻す。`CurrentCulture` は触らない（生成物の書式を CLI・GUI と同じに保つ）。ガード：`CodeGenToolSetLanguageTests`（並行呼び出しでの非干渉まで固定）。
- `generate_csharp` は図の対象 DBMS と違う `provider` を受け付け、型を変換しないことを結果の先頭で警告する。判定は CLI の `--provider` と共有の `GenerationExecutor.ProviderDiffersFromDiagram`。
- `generate_ddl` は図の対象 DBMS と違う `provider` を受けると、CLI の `quicker ddl` と同じ `DdlDialectSwitchOutput.Prepare` で型を変換した図の写しを書き、その警告を結果の先頭に置く。→ `src/QuickER.Provider/CLAUDE.md`「図と違う方言の DDL（DiagramDialectSwitch）」
- 図の読込失敗の文言は ER 図ツールと共有の `DiagramLoadErrors`（Mcp.Tools）。

## stdio の純度

- **stdout は JSON-RPC 専用チャネル**。mcp 起動時に `Console.Out` を stderr へ退避する。ガード：stdio E2E テスト（実プロセス起動）がプロトコル純度を最終検証する。
- 汎用ホストは `Host.CreateEmptyApplicationBuilder` で組む。既定の構成は作業フォルダ（エージェントが開いている利用者のプロジェクト）の `appsettings.json` を読んで監視を張り、壊れたファイルでサーバが起動しなくなる。ガード：`McpServerE2ETests.McpServer_IgnoresAppSettingsInWorkingDirectory`。

## ツールの引数の形の検査

- ツールの引数の形は、ツールを実行する前に入口で 1 回だけ検査する。`ToolArgumentShape` を、MCP の `McpToolSet.Execute`（全 20 ツール）と内蔵チャットの `ErDiagramHostChatAdapter` のツール実行口（全チャットエンジンが共有）が呼ぶ。
- 規則：
  - 必須の欠落・`null` は断る
  - 省略できる引数の `null` は省略と同じ
  - JSON の種類違い（配列の要素・辞書の値を含む）は断る
  - `enum` の値とスキーマに無い引数は見ない
  - 引数の全体がオブジェクトでない（配列・文字列・数・真偽値・`null`）呼び出しは、`ToolArgumentShape.Check` の WrongType（`(arguments)`）で断る。2 つの入口は JSON として読めた引数をすべて `Check` へ渡し、読めない引数（と内蔵チャットの空・空白＝`{}`）だけをツールの処理に任せる。外すと、引数を読まないツール（`get_diagram_summary`・`list_queries`）が成功で答え、ほかのツールはツールごとの文言で失敗して、2 つのホストの答えが割れる
- 外すと、ホストが既定値で黙って進め（`table_name` → `NewTable`）、型違いを読み捨て、`set_query` の配列のオブジェクトでない要素が生の例外になる。
  直接呼ぶ経路のために、ホストの黙った既定値も消してある（`relationship_type` の省略も 2 つのホストが断る）。
- **1 段目の引数だけを見る `ToolArgumentShape.CheckTopLevel` を使ってよいのは、配列の要素の崩れを、断らずに要素ごとに警告して読み飛ばすツール（モック生成の会話のツール。`save_screen` の `transitions`・`entities`）の入口だけ。** ほかの入口は全体を見る `Check` を通す。
  - `Check` の結果を位置で選り分けて代わりにしない。`Check` は最初の問題しか返さないので、要素の崩れの後ろにある 1 段目の問題を見落とす。
  - `CheckTopLevel` を通すツールは、読み飛ばした要素を位置つきで警告する責任を持つ（黙って捨てると、AI は宣言が記録されなかったことを知らずに進む）。→ `src/QuickER.AI.Mock/CLAUDE.md`「ツールと検証」
- 固定は入力スキーマから崩したケースを自動で作る総当たり（共有部品 `ToolArgumentFuzz`、流れと表明は `ToolArgumentShapeFuzzRunner`）の 5 クラス。ツールの定義の持ち主と総当たりの範囲は、`ToolDefinitionOwnersTests` が 2 方向に照合する（定義だけを足すと赤）。
  - `ToolArgumentShapeFuzzTests`（MCP の ER 図操作）
  - `ChatToolArgumentShapeFuzzTests`（内蔵チャット）
  - `CodeGenToolArgumentShapeFuzzTests`（MCP のコード生成）
  - `MockToolArgumentShapeFuzzTests`（モック生成の会話。1 段目は断り、要素の中は警告して読み飛ばす）
  - `MockEmitToolArgumentShapeFuzzTests`（モックプロジェクト生成の API キー方式の `emit_file`）
  - ホストの `relationship_type` の必須は `ToolScenarioTests` の行 `validation-relationship-type-missing-is-reported-as-required` が見る。
  - 引数の全体は、ツールごとに根を 5 種（配列・文字列・数・真偽値・`null`）へ置き換えたケース（`ToolArgumentFuzz.RootCases`・崩し方 `non-object-root`）で崩す。
  - 断るべきケースはすべて、入口ごとの形の検査の文（`Entrance.ShapeRefusal`）との一致まで見る（ツールの処理が別の理由で失敗しても合格にしない）。期待の問題（種類・パス・スキーマの型）は崩しの定義から組み、`ToolArgumentShape.Check` を呼んで作らない（呼ぶと形の検査の誤りを捕まえない）。文の組み立てだけ製品の関数（`DescribeEnglish`・チャットの resx）を使う。
  - 配列はベースラインのどの要素の中も、辞書はどのキーの値も崩し、崩した場所が容器の最初か 2 番目以降かを次元表の因子 Position で数える（set_query は要素が 2 つの配列を持つベースラインを持つ）。配列の要素でも辞書でもない入れ子のオブジェクトはスキーマに無く、現れたら `ToolArgumentFuzz.Generate` が名指しして止める。
  - mutation 実証済み（2 つの入口・形の検査が最初の要素だけ・最初のキーだけを見る形）。
  - スキーマの必須の引数そのものは、総当たりのツールの宣言に手書きの必須の一覧（`ToolArgumentShapeFuzzRunner.Tool` の `Required`。オブジェクトの配列の要素の中の必須は `parameters[].name` と書く）を持たせて照合する。崩す元の必須（`ToolArgumentFuzz.Generate`）と入口の形の検査はどちらもスキーマの `required` を読むので、カタログから必須を外す退行（`add_column` の `data_type` など）は両方が同じだけ緩んで赤にならない（同語反復）。ランナーがスキーマの必須（`ToolArgumentFuzz.RequiredPaths`）と手書きの一覧を集合で比べ、違えばツールを名指しして赤にする。一覧はカタログの 16 ツールが `ToolArgumentFuzzSeed.CatalogRequired`（MCP と内蔵チャットが共有）、MCP の `file`（`FileParameterInjector` が足す）と `create_diagram`、コード生成の 2 ツールはそれぞれのテストの中。mutation 実証済み（`add_column` の `data_type`・`generate_csharp` の `out_dir`・`set_query` の `order_by[].column` を外す）。
- 引数の値の読み取りは `ToolArguments`（`GetString` / `GetBool`）、`relationship_type` の名前の解釈は `RelationshipTypeNames.TryParse`（Model）、同じ外部キー（同じ親と子・同じ列ペアの集合）の判定は `Relationship.FindSameForeignKey`（Model。GUI の列ペアの編集も通す）の 1 か所だけで、ほかに写さない。
- ガード：`SourceRuleTests` の規則 `tool-argument-parsing-copies`（正本自身が拾えることは規則 `tool-argument-parsing-owners`）・`rule:tool-argument-parsing-copies`・`rule:tool-argument-parsing-owners`。
  - `SourceSymbolScan` で src の `#if` のどの分岐もシンボルで読み、次を正本の外では理由つきの一覧（別の書式を読む Mermaid と Excel 定義書の取込の `ParseRelationshipType`）とファイル・件数で厳密に照合する。
    - 第 1 引数が `JsonElement` / `JsonObject` / `JsonNode` の `GetString` / `GetBool` の宣言
    - `RelationshipType` を列挙型にする `Enum.Parse` / `TryParse` / `GetValues`（`GetNames` は拾わない）
    - `ParseRelationshipType` / `HasSameColumnPairs` / `HaveSamePairs` / `HasSameRelationship` / `FindSameForeignKey` の宣言（正本の `Relationship.cs` の `FindSameForeignKey` と中で使う `HaveSamePairs` を除く）
    - `JsonElement.TryGetProperty` の out で受けた値の `ValueKind` を、同じ式の中で `JsonValueKind.String` / `True` / `False` と比べる形（`==` / `!=` / `is` のパターン。単発の値の読み取りの写し）。Array / Object / Null との比較（配列・オブジェクトの読み取りと形の検査）と、`TryGetProperty` と別の文の比較は拾わない。ツールの引数でない JSON（AI の API のエラー本文・claude CLI と codex app-server の出力）を読む QuickER.AI の箇所は理由つきの一覧に載せる
  - 自己検査の行 `tool-argument-parsing-copies-forms`・`tool-argument-parsing-copies-inactive-branch`・`tool-argument-parsing-copies-out-value-kind-forms`・`tool-argument-parsing-copies-out-value-kind-inactive-branch` と、正本自身が拾えること（規則 `tool-argument-parsing-owners`）も確かめる。

## ツールの応答の改行

- ツールの複数行の応答は、改行を LF だけで組む。`AppendLine`（Windows で CRLF）を使わず `.Append('\n')` で組み、1 つの応答で改行を混ぜず、同じツールの応答の改行がホスト間で食い違わないようにする。
- 要約（`get_diagram_summary`）は「1 行が 1 件の記録」の形で、表の説明は見出しの下の 1 行、列の説明は列の行の末尾に置く。説明の改行（CR LF の組は 1 つ・CR・LF・U+0085・U+2028・U+2029）は空白 1 つへ畳む。畳まないと説明の続きが行頭に出て、偽の `[表]` 見出しや偽の列の行に読める。畳む関数は `ToolResponseText.ToSingleLine`（QuickER.Mcp）の 1 つで、両ホストの表・列の説明が通す。
- 名前・型も利用者の文（手書きの図のファイル・取込はツールの入口の検査を通らない）なので、要約の記録の行（表の見出し・列の行・リレーションの行・一意制約の行・主キーの順序の行）は行ごと `ToSingleLine` に通す。`list_queries` の表の見出しとクエリの全部の行も、英語の整形（`QueryToolEnglishFormatter`＝MCP）とチャットの整形（`QueryToolLocalizedFormatter`＝内蔵チャット）の両方が通す。
- `list_queries` の説明・条件・SQL の本文は、`set_query` で全体を書き戻す値なので、改行を空白へ畳まずに JSON の文字列で書く（説明と条件は、改行を含むか `"` で始まるときだけ。`ToolResponseText.ToSingleLineOrJson`・`ToJsonString`）。畳むと、書き戻した説明の改行が消え、SQL は `--` のコメントが後ろの行を飲み込む。1 行に収まるので、偽の見出しやクエリの行には読めない。テーブルと列の説明は、書き戻すツールが渡した項目だけを変えるので、空白へ畳むまま（`ToolRoundTripSettledLosses`）。
- ガード：`ToolScenarioTests`（行 `line-ending-summary-uses-lf-only`＝両ホストの `get_diagram_summary`・`line-ending-summary-folds-description-line-breaks`＝説明の改行を畳み、偽の見出し・列の行と `\r` を含まない・`line-ending-summary-folds-name-and-type-line-breaks`＝手で編集した図の名前・型・制約名の改行・`line-ending-list-queries-folds-line-breaks`＝`list_queries` の表名・クエリ名・説明・条件の改行）・`ToolRoundTripTests`（行 `query-listing-line-break-in-*`＝クエリの型・列名・方言名の改行、`query-round-trip-sql-body-*`＝SQL の本文が 1 文字も変わらない、`LineBreakArguments_AreDeclared`＝改行を受け付ける引数の全数）・`QueryToolFormatterTests`（全行に共通の「`\r` を含まない」と行 `formatter-line-ending-*`＝英語の整形とチャットの整形〔en・ja〕）。
