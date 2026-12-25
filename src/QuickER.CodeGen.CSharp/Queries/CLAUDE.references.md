# QuickER.CodeGen.CSharp / Queries の詳細：Include と切れる参照

索引は `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## Repository の無い表のクエリ

- 名前付きクエリは表の Repository のメソッドとして出るので、Repository を作らない表（主キーが 1 列でない＝複合主キー・主キーなし。判定は `HasSinglePrimaryKey`）のクエリは生成されない
- その表のクエリは、表の警告 `CodeGen_Warning_RepositorySingleKeyOnly` の直後に、警告 `CodeGen_Query_SkippedWithoutRepository` で 1 件ずつ名指しする（`CSharpGenerationModelBuilder.WarnQueriesWithoutRepository`）。生成は止めない
  - 形はクエリを飛ばすほかの警告（参照の切れ・生 SQL の未宣言・型整合）と同じ「クエリ 1 件＝診断 1 件」。表の警告だけでは、利用者がクエリの消えたことに気づけない
  - 対象は参照の検証を通った有効なクエリだけ（参照の切れたクエリは `CollectValidQueries` が別の警告で名指し済みなので重ねない）
- Repository 契約を生成しない構成（`GeneratesRepositoryContract` が偽）では、表の警告と同じくクエリの警告も出さない
  - その構成ではどの表にも Repository が無く、Repository の全メンバー（CRUD・`Query()`）が無い。クエリだけが黙って消えるのではなく、構成として Repository を作らないことを選んでいる。表の警告・採番の主キーの警告 `CodeGen_Warning_IdentityPrimaryKeyColumn` と同じ条件に揃える
  - 出すと、エンティティ・EditModel だけを生成する使い方で、クエリを持つ図は毎回クエリの数だけ警告が並び、本当の欠落が埋もれる
- 定義の時点（GUI のクエリ定義ダイアログ・MCP の `set_query`）では知らせない。主キーは定義の後でも変わるので、いつも当たるのは生成の時点だけ。生成の 3 つの入口（GUI・CLI・MCP の `generate_csharp`）は `DiagramCodeGenerator.Generate` → `CSharpCodeGenerationService.Generate` に合流するので、3 つとも同じ警告が出る
- ガード：`CodegenCaseTests` の行 `diag-repository-single-key-composite-query-warning` / `diag-repository-single-key-keyless-query-warning`（簡易 DSL・生 SQL・手動実装のクエリを 1 本ずつ名指しし、主キーが 1 列の表のクエリは警告しない。Exact）・`diag-repository-single-key-query-without-contract-no-warning`（契約なしでは出ない）・網羅の配列の診断の規則（図の形 `composite-only` / `keyless-only` × クエリ × 契約。`Judges/DiagnosticRules.cs` の B 段）。mutation 実証済み（警告を外す・規則を外す・契約なしまで広げる、の各回で赤）

## 射影 DTO の型名

- 射影 DTO の型名は、生成コードの型名と衝突すると `QueryRuleKind.ReservedResultTypeName` で断る
  - 生成コードの型名とは、図から決まる名前（`GeneratedTypeNames.Collect`）・固定の生成物・ランタイム・単純名で使う外部の型（`GeneratedFixedTypeNames`）
- GUI と `set_query` は `Validate` に図のテーブルを渡す。省略すると図由来の衝突を見逃す
- 名簿の更新を強制するガードは `src/QuickER.CodeGen.CSharp/CLAUDE.md`「型名の名簿」を見る

## 列の削除とクエリの参照

- 列を削除しても（列の追加の Undo で列が外れても）、名前付きクエリは書き換えない。削除した列を参照するクエリを名指しして知らせる
  - 消さない理由：きれいに消せるのは並び順だけ。パラメータを消すとメソッドの引数が変わって条件・生 SQL の `@名前` が宙に浮き、射影フィールドを消すと DTO の形が変わり、条件から列を外すと意味が変わる（AND の片側を消すと結果が広がる）。どれも利用者の契約を黙って変える。名前の変更の追従が「条件式で読める新名のときだけ書き換える」のと同じ考え方
  - 書き換えないので、削除を Undo すれば列が同じ Id・同じ名前で戻り、参照もそのまま生き返る
  - 切れた参照は、クエリ定義ダイアログが名指しして OK を止め（条件のエラーの文もクエリ名を出す）、生成は Id の参照でも条件の列名でも警告してそのクエリだけ飛ばす（条件は `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「条件の検証の失敗はそのクエリだけ飛ばす」）
- 判定の正本は `QueryColumnReferences`（このフォルダ）
  - `Find`：そのテーブルのクエリの、列を参照する箇所（パラメータ・並び順・射影フィールドは列の Id、条件は列名）と、ほかのテーブルのクエリのうちその列から型を借りるパラメータ（列の Id。→「パラメータが型を借りる列」）。ほかのテーブルのクエリの並び順・射影フィールド・条件は、同じ名前の列があっても数えない（クエリの表の列しか指さない）。条件は実装方式が簡易 DSL のときだけ数える（生 SQL・手動実装では条件を使わず、切れても検証も生成も止まらないので、数えると知らせすぎになる）
  - `FindForRemovedTables`：テーブルを外したとき、残るクエリ（外したテーブルのクエリは一緒に取り除くので数えない）のうち、外したテーブルの列から型を借りるパラメータ。一括削除では外す全部のテーブルを渡す（1 つずつ判定すると、一緒に消えるテーブルのクエリを名指しする）
  - `FindInCondition`：条件の中の列名の読み方（`QueryConditionParser.Parse` の列参照を `SchemaNames.AreSame` で照合。パラメータ・文字列リテラルの同じ綴りは数えない。パース不能は null）。**名前の変更の追従 `QueryConditionRenamer` も同じ関数を呼ぶ**（写しを作ると、追従が書き換える参照と削除で名指しする参照が食い違う）
  - `DescribeRemovedColumn`・`DescribeRemovedTable`：ツール（`remove_column`・`remove_entity`）の応答に足す英語の注意文。MCP の `DocumentErDiagramToolHost` と内蔵チャットの `ErDiagramDynamicTools` が同じ文を返す。型を借りたほかのテーブルのクエリは `QualifiedName`（「テーブル.クエリ」）で書き、そのテーブルのクエリだけの列の削除は名前だけで書く
- GUI の画面は `MainViewModel.OnEntityColumnsChangedForQueryReferences`（列のコレクションの購読）と `MainViewModel.NotifyQueriesBorrowingFromRemovedTables`（テーブルのクエリの退避 `EntityQueryRemoval.Remove` が呼ぶ）がステータスバーで名指しする（→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「列の削除とクエリの参照の通知」）
- ガード：`ToolScenarioTests`（行 `column-remove-referenced-by-queries-names-each-query`・`column-remove-condition-reference-is-case-insensitive`・`column-remove-not-referenced-keeps-previous-message`・`query-borrowed-column-remove-names-other-table-query-sqlite`・`query-borrowed-column-remove-names-own-and-other-table-queries-sqlite`・`query-borrowed-table-remove-names-other-table-query-sqlite`・`query-borrowed-table-remove-without-borrowing-adds-no-note-sqlite`。両ホスト）・`UndoOperationTests`（行 `column-remove-referenced-by-query-warns-and-undo-revives-references`・`column-add-undo-referenced-by-query-warns`・`column-remove-not-referenced-does-not-warn`・`column-query-references-table-removal-does-not-warn`・`query-borrowed-column-remove-warns-with-table-qualified-name`・`query-borrowed-table-remove-warns-and-undo-revives-references`・`query-borrowed-tables-removed-together-do-not-warn`・`query-borrowed-two-tables-removed-together-warn-in-one-message`・`query-borrowed-table-add-undo-warns`）・`QueryDefinitionDialogViewModelTests.Condition_ValidatesImmediately`（条件のエラーの文のクエリ名）・`QueryConditionRenamerTests`（追従の大小無視。共有の照合を大小を区別する形へ壊すと追従のテストも赤）・`DiagramEdit/Tools`・`DiagramEdit/UndoOps`。mutation 実証済み（条件の照合・大小無視・簡易 DSL の分岐・MCP 側の注意文だけ・GUI の購読・参照が無くても知らせる・ダイアログのクエリ名、の各回で赤）

## 使えなくなった Include の名指し

- 図の編集は名前付きクエリの Include を書き換えない。編集の前に使えて、後で使えなくなった Include を名指しする（列の削除の「列の削除とクエリの参照」と同じ考え方）。使えなくなる編集は、辿るリレーション・表の削除、列の削除による列ペアのクリア、種別を多対多へ変える編集、列ペアの変更、辿った先の表の主キーを 1 列でなくす編集
- 判定の正本は `QueryIncludeBreaks`（このフォルダ）。使えるかは `QueryIncludeRules.Resolve` だけを通す（写しを作らない）
  - `Capture`：図のクエリの、使える Include の鍵（クエリ・リレーション・端）と、名指しの名前（辿った先の表・DDL が付ける制約名）を控える。Include を持つクエリが無ければ図を読まない
  - `Find`：控えた集まりと変更の後の図を比べ、今もクエリが持つ Include で、前は使えて今は使えないものを返す。表と一緒に消えたクエリ・利用者が外した Include・前から使えなかった Include・使えるようになった Include は数えない
  - `Advance`：`Find` と変更の後の `Capture` を判定 1 回で返す（GUI が世代ごとに使う）。全部のクエリは `QueryIncludeRules.ResolveAll`（表とリレーションの辞書を 1 つだけ作る）で判定する。クエリごとに `Resolve` を呼ぶと辞書をクエリの数だけ作り直し、500 テーブル・Include を持つクエリ 500 本の図で 1 回の編集が 40 ms を超える
  - `Describe`：ツールの英語の注意文（クエリ・Include・理由）。`QualifiedName`：GUI のステータスバーの名指し（「テーブル.クエリ (辿った先の表)」）
- 入口は編集の種類を数えない。ツールは呼び出しの前後（`src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」）、GUI は履歴の世代が進むたび（`src/QuickER.Gui/ViewModels/CLAUDE.md`「使えなくなった Include の通知」）に比べる。入口ごとにつなぐと、Include を使えなくする編集（主キーの編集のようにリレーションに触らないものを含む）の 1 つだけが漏れる
- 壊すと：利用者に知らされないまま Include が切れ、クエリ定義ダイアログの OK が止まるか、生成の警告で初めて気づく。判定を写すと、ダイアログ・生成が使えないとする Include と名指しする Include が食い違う
- ガード：`ToolScenarioTests`（行 `query-include-break-*`。両ホスト）・`UndoOperationTests`（行 `query-include-*`）

## 一緒に取るナビゲーション（Include）

- 名前付きクエリの `Includes`（リレーションの Id と端＝親参照か子の一覧）は、その表から直接たどれるナビゲーション（深さ 1）を結果の行と一緒に読む。使えるのはエンティティを返す `list`・`single` で簡易 DSL の実装のクエリだけ（生 SQL は、SQL Server の Include が QuickER の組み立てる 1 本の SQL なので組み合わせられない）
- **判定の正本は `QueryIncludeRules`（このフォルダ）の 1 つで、生成器・クエリ定義ダイアログ（`QueryItemViewModel`）・MCP の `set_query`（`QueryToolCore`）が同じ関数を通す**。違反は 6 種（使えない形・図に無いリレーション・その端にナビゲーションが無い〔多対多・複合キー・列を解決できない〕・クエリの表が相手の端にいないので辿れない・辿った先の表の主キーが 1 列でない・同じ指定の 2 回目）。ナビゲーションの有無は生成器のナビゲーション名の解決と同じ `NavigableRelationship.Classify` で決める（写しを作ると、ダイアログで選べるのに生成で外れる組ができる）
  - 辿った先の表（子の端なら子の表、親の端なら親の表）の主キーが 1 列でない Include は違反 `RelatedKeyNotSingle`（判定は Repository を作る表の判定 `RepositoryEntity.HasSinglePrimaryKey` と共有）。QuickER 版 Repository とインメモリの Include の読み込みは辿った先の行を主キー 1 列で引く（`EntitySaveMetadata`）ので、通すと生成の診断なしに実行時に必ず例外になる。EF Core は複合主キーの表を読めるが、Include はどの実装先でも同じ答えを返す約束なので断る
  - ダイアログは候補（`Candidates`＝主キーが 1 列の表へのものだけ）を選ばせ、`set_query` は指定をナビゲーションの一覧（`Navigations`＝主キーの形を問わない）から引いてから `Resolve` の違反で名指しする（候補から引くと「リレーションが無い」に化ける）
  - 自己参照は 1 本のリレーションが子と親の 2 つの候補を持つ。ダイアログは 2 つの選択肢を別々に選ばせ（ガード：`QueryDefinitionDialogViewModelTests.IncludeOptions_ListNavigableCandidatesOnly`・`QueryDefinitionDialogViewModelTests.Includes_SelfReference_SelectsEachEndSeparately`）、`set_query` は引数 `end` で選ぶ（→ `src/QuickER.Mcp/CLAUDE.md`「set_query」）
  - ダイアログは候補に当たらない保存済みの Include を選択済みの欠けた選択肢に残して OK を止め、その表示名を `Resolve` の違反の種類で書き分ける（`QueryItemViewModel.DescribeMissing`。図にあるリレーションを「図に無い」と書くと、利用者がなぜ OK できないか分からない）
  - 生成器は違反を Warning（`CodeGen_Query_Include*`。クエリ名と、制約名を添えたリレーション）でその Include だけ外し、クエリは生成する（使えない形はクエリにつき 1 件で全部外す）。Error にしないのは「条件の検証の失敗はそのクエリだけ飛ばす」と同じ理由（リレーション 1 本の削除で生成全体を止めない）。ダイアログと `set_query` は保存の前に断る
  - 本体は `this.Query()` の直後に `.Include(x => x.Nav)` を指定順に置く（`BuildDslImplMember`）。名前は生成したナビゲーション名（`_navigationNames`。親参照は子の表の、子の一覧は親の表の名前）
  - リモートは Include のあるクエリだけ、クライアントとサーバーが `RemoteJson.WithParentReferences` を渡す（→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「Include の応答は読んだ親だけを運ぶ」）
- 名前付きクエリの印 `IncludeGraph`（集約をまとめて読む）は、Include と同じ `QueryIncludeRules.Resolve` が判定する（`QueryIncludeResolution.IncludeGraph`・`IncludeGraphRefused`。使える形は Include と同じ `SupportsIncludes`）
  - 生成は本体の `this.Query()` の直後に `.IncludeGraph()` を置き、その後ろに Include を並べる（`PlanQueryIncludes`）。同じナビゲーションの節はランタイムの `MergeInclude` が合流するので、閉包が読む子を Include に重ねても二重に読まない
  - 使えない形は Warning `CodeGen_Query_IncludeGraphUnsupportedShape` で印だけを外し、クエリは生成する。ダイアログは印を Include のカードに置いて同じ表示の印（`IsIncludeEditable`）で書き出し、`set_query` は `IncludeGraphUnsupportedShape` で断る
  - 印の無いクエリの生成物は変えない。リモートの親参照の設定（`WithParentReferences`）は Include の対象が 1 つ以上あるとき（`HasIncludes`）だけで、印だけのクエリは親を読まないので渡さない
  - ガード：`CodegenCaseTests`（`CodegenCases.QueryIncludeGraph.cs` の行 12 本）・`BackendParityRuntimeTests`（シナリオ `named-query-include-graph-single`・`named-query-include-graph-list-merges-includes`・`named-query-include-graph-single-with-parent`・`named-query-include-graph-excluded-blob-of-child`）・`QueryItemViewModelTests`・`QueryDefinitionDialogViewTests`・`ToolScenarioTests`（行 `query-set-include-graph-with-includes-saves-sqlite`・`query-set-include-graph-false-is-not-stored-sqlite`・`query-set-include-graph-count-dsl-unsupported-shape-fails-sqlite`・`query-list-shows-include-graph-sqlite`）・`QueryToolFormatterTests`（行 `formatter-listing-include-graph-english`）。mutation 実証済み（生成の印・合流・EF Core の木の外の戻し・除外列の取り除き・書き出しのゲート・読み込み・保存・形の拒否・一覧の行の各回で赤）
- マージ取込は、見つけ直したリレーションの Id を現在図の Id へ寄せる（`DiagramMergeReconciler.MapRelationshipIds`・`DiagramMergeResult.RelationshipIdMap`）。署名は親と子の表の Id（表の Id の対応の後）と列ペアの集合で、種類は比べない。多対多と列ペアの空は候補にしない。同じ署名がどちらの側にもちょうど 1 本のときだけ寄せる。C# リバースのメタデータは Id の対応で付け直す（`ReverseMergePostProcessor.Apply`）。寄せないと、取り込み直すたびに Include が切れた参照になって警告で外れる
- 図ファイルは Version 1 のまま（→ `src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）
- 1 対 1 の子の Include の実行時の答えは、実装先どうしの一致のシナリオが 5 実装先で持つ：別の表への 1 対 1（子の型が親と別）は `one-to-one-include-profile-single-list-parent-and-graph`（`customers` → `customer_profiles`）、自己参照の 1 対 1 は `self-reference-include-children-and-one-to-one`（`employees` の後継）（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「決まった形のシナリオ」）
- 持ち越し（きっかけ待ち）
  - クエリ定義ダイアログの Include の欄の見た目は手で確かめていない（ViewModel の Fact だけ）
- ガード：`CodegenCaseTests` の行 `diag-query-include-unsupported-shape`・`diag-query-include-unknown-relationship`・`diag-query-include-not-navigable`・`diag-query-include-end-mismatch`・`diag-query-include-duplicate`・`diag-query-include-related-key-not-single`（警告の完全一致・違反したクエリの 3 実装先の本体に Include が無い・使える Include は残る・コンパイル）・`code-query-include-shapes-across-implementations`・`compile-query-include-*`（値オブジェクト・パッケージ参照・層別・マルチターゲット・リモートと OpenAPI）・`code-query-include-remote-passes-parent-reference-options`・`ToolScenarioTests`（行 `query-set-includes-self-reference-is-child-collection-saves-sqlite`・`query-set-includes-chooses-relationship-by-constraint-name-sqlite`・`query-set-includes-ambiguous-without-constraint-name-fails-sqlite`・`query-set-includes-unknown-constraint-name-fails-sqlite`・`query-set-includes-unrelated-table-fails-sqlite`・`query-set-includes-table-not-found-fails-sqlite`・`query-set-includes-duplicate-fails-sqlite`・`query-set-includes-related-key-not-single-fails-sqlite`・`query-list-shows-includes-sqlite`。両ホスト）・`QueryDefinitionDialogViewModelTests.IncludeOptions_ListNavigableCandidatesOnly`・`QueryDefinitionDialogViewModelTests.MissingInclude_BlocksOk_UntilUnchecked`・`FormatMergeTests`（行 `merge-reconcile-same-relationship-adopts-current-id`・`merge-reconcile-different-column-pairs-keep-imported-id`・`merge-reconcile-two-current-same-relationships-keep-imported-id`・`merge-reconcile-pairless-relationship-does-not-take-many-to-many-id`）・`CodegenConfig/Cases`・`FormatRoundTrip/Merge`。mutation 実証済み（違反の種類を 1 つずつ通す・本体に Include を出さない・クライアントかサーバーだけ設定を戻す、の各回で赤）
