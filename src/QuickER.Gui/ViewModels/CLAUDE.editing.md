# QuickER.Gui/ViewModels の詳細：一括置換・Undo の追跡・名前の置換・選択と候補・切れた参照の通知

索引は `src/QuickER.Gui/ViewModels/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 図の一括置換

### Clear と購読解除の順序
- 図の一括置換は素の `Clear()` でなく `MainViewModel.ClearDiagramCollections` を通し、購読解除・追跡終了は Clear の**後**で行う。
  - `ObservableCollection.Clear()` は Reset 通知で OldItems を持たないので、`CollectionChanged` 側の自動解除がエンティティ・リレーションとも一切効かない。
  - 解除が漏れると、`DiagramChangeTracker` のスナップショット辞書へ旧要素が残り続け（開く・取込・外部変更の自動再読込のたびに図 1 枚分ずつ単調増加）、生き残った購読経由で旧 VM の変更が現在の Undo スタックへ幽霊コマンドを積む。
- 解除を Clear より先にしてはいけない。`Relationships.Clear()` が誘発する `ApplyRelationshipColumnRules` が `RunWithoutTracking` を通り、その後始末（全要素のスナップショット再取得）がまだコレクションに残っている旧要素を拾い直して、解除済みの追跡が復活する。
  - 現状の一括置換（`ReplaceDiagram`）は一括更新の中で呼ぶので Clear は列ルールを誘発しないが、呼び出し側の状況に依存させないため順序は保つ。
- 解除処理の実体は `DetachEntityViewModel` / `DetachRelationshipViewModel` の 2 メソッドだけ。OldItems 分岐と一括置換が共有する（片側にだけ購読が足される乖離を防ぐ）。ガード：`DiagramChangeTrackerDetachTests`。

### RunBulkDiagramUpdate
- 一括置換（`ReplaceDiagram`）は `RunBulkDiagramUpdate` を通し、`RunWithoutTracking` のスナップショット再取得は最外側の終了時だけ行う。どちらかを外すと、リレーションを 1 本足すたびに全列の列ルールの付け直しと全要素の再取得が走り、開く・取込・自動再読込の時間がリレーション数×要素数で伸びる（500 テーブル・800 リレーションで 1.9 秒 → 0.13 秒）。
  - 一括更新中に止めるのはコレクション変更ハンドラの後段（列ルール・関連ハイライト・ミニマップ・キャンバスサイズ・変更通知）だけ。購読と追跡の着脱は要素ごとに行う。
  - 内側の再取得を省いても最終状態が変わらないのは、外側の終了時の全要素の再取得が必ず上書きし、追跡停止中のハンドラはスナップショットを読まないため。
  - ガード：`MainViewModelBulkDiagramUpdateTests`。mutation 実証済み。
- Undo / Redo の入口・整列・幅の自動調整・テーブルの削除も `RunBulkDiagramUpdate` を通す。
  - 位置・幅の変更（`OnEntityPropertyChanged`）・`RefreshCanvasSize`・`ApplyRelationshipColumnRules` は一括更新の中では何もせず、終わりの `RefreshAfterBulkDiagramUpdate` が本体（`…Core`）を 1 回ずつ呼ぶ。コマンドの後処理が列ルールを直接呼んでも二重にならない。外すと 500 テーブルの整列の Undo 1 回でミニマップを 1,000 回作り直し、実ウィンドウで約 18 秒かかる。
  - Undo / Redo は追跡の停止が外側・一括更新が内側。追跡の取り直しは最外側の終わりに 1 回のまま。
- ドラッグの 1 回の移動とグループの元の位置への戻し（クリック扱い・取り消し）は、軽い範囲 `RunDeferringLayoutRefresh` を使う。キャンバスとミニマップだけを範囲の終わりに 1 回更新する（列ルールと追跡の取り直しまでする一括更新はマウスの移動のたびには重すぎる）。
  - 範囲は try / finally で必ず閉じる。深さが残ると以後キャンバスとミニマップが更新されない。
  - 所有する ViewModel は押下の時点で `DragBehavior._owner` に控える。
- 連動変更の記録（`DiagramChangeTracker.PushGroupedPropertyChanges`：PK の切り替え・リレーションの種別変更）も、後処理（列ルールの再適用）を `RunWithoutTracking` の中で実行し、再取得はその終了時の 1 回だけにする。記録の側で別に取り直すと、1 回の操作で全要素を 2 回なめる。ガード：`MainViewModelBulkDiagramUpdateTests` の `GroupedPropertyChange_RefreshesOnce_AndUndoesInOneStep`。
- ガード：`LayoutRefreshCountTests`（整列 3 種・整列の Undo / Redo・幅の自動調整・グループのドラッグの移動と取り消し・複数テーブルの削除とその Undo / Redo で「ミニマップの作り直し 1 回・キャンバスの通知 1 回」を 20 と 40 テーブルで、列ルールの適用回数、範囲が例外でも閉じること、NULL 許容の表示の切り替え・列名の変更・列の追加・KeyMark・追跡の割り当て）。mutation 実証済み。

### 選択・検索結果・作成中リレーションの解除
- 作成中のリレーションの始点は `DetachEntityViewModel` が解く（始点が図から外れたら作成モードを解除。削除・Undo・一括置換・ツールボックスを畳むの全経路）。始点を選ぶ前のモードは図の要素を指さず、この解除に掛からないので、図の置き換え（`ReplaceDiagramCore`＝新規作成・取込・開く・自動再読込）が始点の有無に依らず解く。残すと、新しい図でテーブルを 2 回クリックしただけでリレーションができる。図の中の編集（始点でないテーブルの削除・追加の Undo）では解かない。ガード：`SelectionInvariantTests`（行 `relationship-mode-*`・`selection-pending-relationship-source-*`）。
- 選択（`SelectedEntity` / `SelectedColumn` / `SelectedRelationship`）と検索結果（`SearchResults`）も同じ解除の箇所で外す。図に居る要素だけを指す。
  - 列だけが外れる経路（列の追加の Undo）は `OnEntityColumnsChangedForSelection`。Reset は選択中の列が図のどのテーブルにも無くなったときだけ外す。並べ替え（Move）では外さない。
  - 外さないと、プロパティパネルが追跡の外れた要素を編集し（履歴にも未保存にもならない）、Redo で同じインスタンスが記録のない編集ごと戻る。古い検索結果から選んで削除すると、`EntityQueryRemoval` が Id で取り除くため同じ Id の生きている表の名前付きクエリまで消える。
- 左のパネルの一覧（`TableListItems`・`RelationshipListItems`）の行も同じ箇所で外す。一覧の規則は `src/QuickER.Gui/Views/CLAUDE.md`「左のパネルの一覧（テーブルとリレーション）」。
- 検索結果は一致 1 か所が 1 件で、名前の中の位置を持つ。取り除きはフォーカス位置を詰め（`PruneSearchResults`）、検索のカードを開いている間は図の世代が進むたびに取り直す（`RefreshVisibleSearchResults`。一括の更新は終わりに 1 回）。取り直さないと、改名や Undo の後に古い位置で置き換える。取り直しは選択と視点を動かさない。閉じている間は取り直さず、Enter が取り直してから進む（`RefreshSearchResults`）。`RemoveSelectedEntity` は図に居ない選択に何もせず履歴も積まない（防御の二重化）。
- ガード：`SelectionInvariantTests`（不変条件を全コマンドの Undo / Redo・検索・置換の後に表明）・実ウィンドウの `PendingEditOnDetachTests`（入力途中の追加の Undo で、外れたテーブルへ確定待ちの入力が書き込まれない）・`DiagramEdit/Selection`。mutation 実証済み。

## 名前の置換
- 検索の「置換」（1 件ずつ・`ReplaceCurrentMatch`）と「一括置換」（`ReplaceAllMatches`）は、テーブル名とカラム名だけを変える。置けない名前は、理由を出して断る（黙って飛ばさない）。
- 新しい名前の計算は `NameReplacement`、空・制御文字の理由は Model の `NameRefusals`（名前の欄・ツールと同じ判定）だけが持つ。写すと 1 件ずつと一括で置ける名前が割れる。名前が変わらない一致には理由を出さない（`ElementRename.ChangesName`）。
- 一括は `RenameElementsCommand` 1 つで履歴 1 件にする。
  - 名前は重複の検査を通さずに当てる（検査を通すと、`a1 → a2` と `a2 → a3` の連鎖が途中の形で断られる）。最後の形に重複が無いことは、一覧（`ReplaceNamesDialogViewModel`）が選択の変わるたびに確かめる。
  - 改名の通知は全部の名前を当てた後に 1 回だけ、`NameReplacement.InConditionOrder` の順で出す（Undo は逆の順・逆の向き）。1 件ずつ出すと、連鎖で書き換えた条件の列名がもう一度書き換わる。
- 改名で条件が別の列を指す形のうち、断るのは同じ一括の中で起きるものだけ（`ab1 → 1` は条件で読めず `ab1` が残り、別の行が `ab1` になる。後の行を選べなくする）。同じ 1 回の操作の中で QuickER 自身が別の列を指させることになるため。
  - 前から条件に残っていた、もう無い列の名前へ変える改名は、断らずに知らせる。切れた参照の名前へ列を戻す正しい直し方でもあり、図からは見分けられないため。
    - 判定は `ConditionNewReferences` だけが持ち、条件が追従する前に呼ぶ（後では、前から在った名前と、追従で書いた名前を見分けられず、普通の改名でも知らせる）。改名の前に在った名前（大文字小文字だけの改名・一括の連鎖）は数えない。
    - 名前の欄と 1 件の置換は `OnNameEdited` がステータスバーに出す（残った古い名前も知らせるときは、上限の警告と合わせて 1 つの文にする）。一括は完了の一覧に、見出しとカラムごとの 1 行で並べる。Undo / Redo では出さない。
    - 内蔵チャットと MCP には列の改名の口が無い（足すときは同じ判定を通す）。
  - その改名を元に戻すと、条件は操作の前の綴りへ戻らず、列名と一緒に変わる（クエリは Undo の履歴の外）。
- 書き換えない所（保存した外部キー名・一意制約名・生 SQL・新しい名前を読めない条件）に古い名前が残れば、`RenameLeftovers` が探して知らせる。生 SQL は語の一致で探し、カラムの改名ではそのテーブルのクエリと、SQL にテーブルの名前が現れるクエリだけを見る（`Id` のような名前で関係の無いクエリを並べない）。
- ガード：`DiagramEdit/UndoOps`（行 `replace-*`・`condition-now-refers-*`）・`NameReplacementTests`（一覧の理由と選択・残った箇所）・`LayoutRefreshCountTests`（取り直しの回数）・`ReplaceNamesDialogTests`（画面）。mutation 実証済み。

## Undo の追跡宣言

### 全プロパティの宣言
- 図の ViewModel の公開・internal の読み書きプロパティは、すべて「Undo で追跡する」か「履歴の外（分類と理由つき）」のどちらかに宣言する。
  - 宣言表は `TrackedPropertyUndoExhaustiveTests` が持ち、反射で全数列挙した読み書きプロパティ（setter が public か internal）と突き合わせる。表に無い新しいプロパティはその場で赤になる。
  - 対象は図の ViewModel 4 型（エンティティ・カラム・リレーション・一意制約）・行の ViewModel 3 型（一意制約の構成列・列ペア・主キーの順序）・`MainViewModel`。
  - 追跡する宣言は `DiagramChangeTracker` の `Tracked*Properties` と一致しなければならない。追跡するプロパティごとに「変更→履歴 1 件・未保存→Undo 1 回で図全体（意味モデル＋レイアウト）が元と一致→Redo」を確かめる。
- 除外の分類は 2 つ。
  - 専用のコマンドがある：X・Y（Move 系）・行の選択（`ChangeUniqueConstraintColumnsCommand` / `ChangeRelationshipColumnPairsCommand`）・対象 DBMS と採番の印（`ChangeTargetDbmsCommand`）。
  - 履歴の外：表示だけの状態・導出値・Width・選択・検索・ビューポート・文書の識別。
- 既知の失敗の台帳 `UndoKnownFailures` は空で保つ（台帳に戻すときは期待する失敗の理由の断片も書く）。
- XAML の束縛（列一覧の NULL のチェックボックス）は実ウィンドウの `PropertyPanelCheckBoxUndoTests` が固定する（行 `column-nullable`。リレーション・一意制約の論理の印のチェックボックスも同じ表の行）。mutation 実証済み。

### 連動変更は 1 履歴に畳む
- 主キーの切り替え（NULL 許容が連動）と種別の変更（参照アクション・列ペアが連動）は、`IsPrimaryKeyChanging`〜`IsPrimaryKeyChangeCompleted` / `TypeChanging`〜`TypeChangeCompleted` の間だけ単発の記録を止める（`_columnsChangingPrimaryKey` / `_relationshipsChangingType`）。
  - 止める範囲を広げると、切り替えの外の NULL 許容が履歴に残らない（外部変更の自動再読込で黙って消える）。
  - 止めないと、連動の変更が別の履歴になり、Undo 1 回で存在しなかった状態が残る。
  - Changing と Completed は必ず対で呼ばれる前提。
- 主キーの間の NULL 許容の切り替えは VM が握り潰し、履歴も未保存も動かない。
- 全組合せ（主キー 3 通り・種別の全遷移×参照アクション全値）と、切り替えの後の同じ要素の変更が別の 1 履歴になることも、`TrackedPropertyUndoExhaustiveTests` が固定する。

### 削除コマンドの位置の復元
- 削除コマンドは位置の記録と復元を `IndexedRemoval` に任せる。リレーションが末尾へ戻ると、名前の無い外部キーの既定名が入れ替わる。
- ガード：`UndoOperationTests`（行 `removal-order-*`＝削除の操作ごとに、Undo 後の図が並びまで削除前と一致）・`RemovalOrderRoundTripTests`（`Remove` を呼ぶ `*Remove*Command.cs` が `IndexedRemoval.RemoveWhere` を使うことのソース走査）。

### 子列の外部キーの印
- 列を子列にする操作（リレーションの追加・列ペアの変更）は、実行した時点の子列の外部キーの印を控えて Undo で戻す（`ForeignKeyMarkSnapshot` を `AddRelationshipCommand` と `ChangeRelationshipColumnPairsCommand` が共有）。
  - 子列になった列の印はリレーションの列のルールが管理に移すので、戻さないと手で付けた印が Undo で消え、保存内容が元と一致しない。
  - リレーションの削除で管理下の印を落とす意味は変えない（MCP のホストと同じ）。
  - Redo は一括更新の中で走り、終わりのルールの再適用が印を決める。控えた値は Redo に効かない。
- ガード：`ManualForeignKeyMark_SurvivesUndoOf*`（初期図に手で印を付けた列 Child.OtherId と親 Other を足し、画面の作成・内蔵チャットのツール・列ペアの行の選択の 3 経路を固定）。mutation 実証済み。

## 選択候補コレクションの同期

### Move で並びを合わせる
- 選択候補コレクションの同期は `CandidateListSync.SyncTo` を通し、選択中の項目を ItemsSource から外さない。
  - 一意制約の構成列の行（`UniqueConstraintMemberViewModel`）と列ペアの行（`RelationshipColumnPairViewModel`）のコンボボックスの候補は、Remove→Insert でなく Move で並びを合わせる。削除と挿入だけで追うと、列を並べ替えるたびに同じ列が候補に増える。
  - 行が選んでいる親列は、候補キー（主キー・一意制約）でなくなっても、その行の候補に残す（`RelationshipViewModel.RefreshColumnPairCandidates`。列が存在する限りペアを残す `EnsureColumnSelectionConsistency` と同じ線引き）。候補キーでない列は新しく足す行の候補には出ない。
  - 選択中の項目が ItemsSource から一度でも消えると、ComboBox が `null` を書き戻し、それが利用者の編集として正本（列ペア）を変える。
  - 一意制約の削除の Undo / Redo の最中だと、`RefreshColumnPairCandidates` の行の列挙の途中で `SetColumnPairs` が行コレクションを書き換えて `InvalidOperationException` になり、アプリが落ちる（実ウィンドウで再現済み）。行の列挙はコピーに対して回すが、これは保険で単独の mutation では赤にできない。
- `CanAddColumnPair` は件数の比較でなく「どの行も使っていない候補が残っているか」で判定する（選択が候補キーでなくても残るため、件数は対応しない）。
- ガード：`CandidateListSyncTests`（Theory 1 本・7 ケース）・`RelationshipViewModelTests` の 3 件（一意制約が無くなった親列・主キーでなくなった親列・並べ替え）・`EntityViewModelUniqueConstraintTests` の並べ替え 1 件・`RelationshipColumnPairCardTests` の実ウィンドウ 2 件（「参照先の一意制約を Redo で消しても落ちず、ペアと選択と履歴が残る」「選択中の列を並べ替えて Undo しても選択が落ちず候補が重複しない」）。mutation 実証済み。

### 選択を当て直す順
- 正本から行の選択を当て直すときは「当てる列を候補へ足す → 選択を当てる → 候補を絞る」の順にする（`RelationshipViewModel.SyncColumnPairRows` / `UniqueConstraintViewModel.SyncMembers`）。行を外して残りが繰り上がる・並びを入れ替える・列が消える、のどれでも、候補に無い項目を選択に当てない。
- 列の増減では、消えた列を指すペアを先に落としてから候補を作り直す。
- 外す行は、行リストから削除する前に切り離す（削除の通知の最中の後片付けの書き込みで、残りの行がまだ古い選択を持つ間に正本を古い並びへ戻さない）。
- 図から外れた要素（`Detach` 後のリレーション・`IsDetachedFromOwner` の一意制約・`IsDetachedFromDiagram` のテーブルの一意制約）の行の書き込みは、正本を変えず表示を正本へ戻す（Undo で戻る要素を欠けさせない）。図に居る間は、受け手がいなくても正本へ反映する（単独の VM の経路）。
- ガード：`CandidateRowReconcileTests`（選択と候補の順序を観測点 `SelectionCandidateProbe` で数える 10 件）・`SelectionInvariantTests`（図から外れた要素の行の書き込み＝行 `detached-write-*` の 3 件）・`CandidateSelectionOrderWindowTests` の実ウィンドウ 2 件。mutation 実証済み。

## 列の削除とクエリの参照の通知
- 列がテーブルから外れたら、その列を参照する名前付きクエリを `NotifyStatus` で名指しする（`OnEntityColumnsChangedForQueryReferences`。クエリは書き換えない。判定は `QueryColumnReferences.Find`＝`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「列の削除とクエリの参照」）。
- 購読は列のコレクションの変更 1 か所（付け外しは `OnEntityColumnsChangedForSelection` と同じ場所）。知らせるのは Remove だけ。
  - 列が外れる操作は `RemoveColumnCommand`（画面の削除・内蔵チャットの `remove_column`・削除の Redo）と `AddColumnCommand.Undo` だけで、全部ここを通る。
  - 並べ替えは Move、図の一括置換（開く・取込・外部変更の自動再読込・`ClearDiagramCollections`）はテーブルの VM ごと作り直すので列の Remove を起こさず、テーブルの削除は列のコレクションを変えない（クエリはテーブルと一緒に取り除かれる）。どれも列の購読では知らせない。
  - Undo / Redo も一括更新（`RunBulkDiagramUpdate`）の中を通るので、一括更新中に黙る形にはしない（列の追加の Undo を取りこぼす）。
  - そのテーブルのクエリは名前だけ、その列から型を借りるほかのテーブルのクエリは「テーブル.クエリ」で並べる（`QueryColumnReferences.QualifiedName`）。
- テーブルが外れたら、その列から型を借りるほかのテーブルのクエリを `NotifyQueriesBorrowingFromRemovedTables` が名指しする（文は `Status_RemovedTableStillReferencedByQueries`。判定は `QueryColumnReferences.FindForRemovedTables`）。
  - 呼ぶのはテーブルのクエリの退避 `EntityQueryRemoval.Remove` だけで、テーブルを外す経路（削除・一括削除・削除の Redo・追加と複製の Undo）はどれもそこを通る。外したテーブル自身のクエリを取り除いた後に呼ぶ。
  - テーブルのコレクションの購読にしないのは、一括削除がテーブルを 1 つずつ外し、外した瞬間には一緒に消えるテーブルのクエリがまだ残っているため（それを名指ししてしまう）。
  - 1 回の操作で知らせるのは 1 つの文だけ（ステータスバーは最後の文だけが残る）。一括削除で借りられたテーブルが 2 つ以上なら、借りられたテーブルとクエリを 1 つの文に並べる（`Status_RemovedTablesStillReferencedByQueries`。借りられないテーブルは並べない）。日本語の文は単数と複数が同じ形なので、単数と複数の取り違えは英語の UI でだけ赤になる。
- ガード：`UndoOperationTests`（行 `column-remove-referenced-by-query-warns-and-undo-revives-references`・`column-add-undo-referenced-by-query-warns`・`column-remove-not-referenced-does-not-warn`＝一括置換を通る・`column-query-references-table-removal-does-not-warn`・`query-borrowed-column-remove-warns-with-table-qualified-name`・`query-borrowed-table-remove-warns-and-undo-revives-references`・`query-borrowed-tables-removed-together-do-not-warn`・`query-borrowed-two-tables-removed-together-warn-in-one-message`・`query-borrowed-table-add-undo-warns`）。mutation 実証済み。

## 使えなくなった Include の通知
- 履歴の世代が進むたび（`OnUndoRedoStateChanged`）に、前回の世代の時点で使えた名前付きクエリの Include のうち使えなくなったものを `NotifyStatus` で名指しする（`MainViewModel.NotifyQueryIncludesBrokenByChange`。判定は `QueryIncludeBreaks`＝`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「使えなくなった Include の名指し」）。クエリは書き換えない。
  - 世代はコマンドの実行・変更追跡の記録・Undo・Redo・クエリの差し替えのどれでも進むので、Include を使えなくする編集を入口ごとに数えない。前の図は控えず、前回の時点で使えた Include の集まり（`_usableIncludes`）だけを持ち回る。
  - 削除の Undo は Include を使えるように戻すので知らせず、追加の Undo（足したリレーションを戻す）は使えなくするので知らせる。
  - 図を丸ごと置き換える間（`ReplaceDiagram`＝開く・再読込・取込・新規作成）は集まりを null にして知らせず、置き換えの終わりに `RecaptureUsableIncludes` で取り直す（`finally` で、置き換えが途中で例外になっても残った図で取り直す）。取り直さないと置き換えた直後に前の図の Include を名指しし、例外の後に null のまま残すと以後の編集で切れた Include を一度も知らせない。
  - Include を持つクエリが無ければ図のモデルを作らない。あるときは図のモデル 1 回と、比べて控え直す判定 1 回（`QueryIncludeBreaks.Advance`）だけにする（500 テーブル・800 リレーション・Include を持つクエリ 500 本で 1 回 約 3 ms）。
- 1 回の操作で知らせるのは 1 つの文だけ。同じ操作の中で列・表の削除のクエリの参照を知らせていれば（`NotifyOperationStatus`）、その文の後ろへ続ける。
- 内蔵チャットのツールの編集は、ツールの応答の注意文に加えてステータスバーにも出す（名前の上限の通知・列の削除の通知と同じ）。
- ガード：`UndoOperationTests`（行 `query-include-relationship-remove-warns-and-undo-does-not`・`query-include-relationship-add-undo-warns`・`query-include-column-remove-joins-column-message`・`query-include-primary-key-composite-warns-only-reaching-include`・`query-include-type-many-to-many-warns`・`query-include-table-remove-skips-queries-removed-with-table`・`query-include-tool-remove-relationship-warns-on-status-bar-too`・`query-include-diagram-replace-does-not-warn-and-rebases`・`query-include-diagram-replace-failure-rebases-on-remaining-diagram`）。mutation 実証済み（取り直しを外す・`finally` から外す・世代ごとに控え直さない・1 つの文にまとめない、のどれも該当の行が赤）。

## 名前の上限の通知と方言切替の確認
受け付けない名前は、DDL・同期の入口と同じ `IdentifierLengthLimit.DescribeViolation` で知らせる（判定の写しを作らない）。置き場所は 3 つ。

- GUI の名前の確定：`DiagramChangeTracker.NameEdited`（履歴へ積んだ編集でだけ発火。Undo / Redo・一括置換では発火しない。対象はテーブル名・カラム名・外部キー名・一意制約名）を `MainViewModel.OnNameEdited` が受け、図の対象 DBMS の上限を超えたら `NotifyStatus` で警告する（値は受け付ける）。カラムでは、条件が改名した列を指すようになったことも同じ文で知らせる（「名前の置換」）。
- ツールの応答：`NameLimitNotes`（Model）が変更の前後の違反を比べ、**その呼び出しで新しく生じたもの**だけを英語の注意文にする。MCP のツールホストは `Mutate`、内蔵チャットのツールは `ErDiagramDynamicTools.Execute` が同じ関数を通す（`src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」を参照）。
- 対象 DBMS の切替：`MainViewModel.CollectNamesRejectedBy` が切替先の上限で保存された名前を判定し、型の変換と同じ `ConfirmWarningDetails` に場所と理由つきで全件並べる（これだけでも確認のトリガーになる）。

ガード：`NameLimitStatusWarningTests`（4 種類の名前・名前と論理の印を一度に変える upsert・MySQL の表せない文字とファイル名・Undo / Redo と丸ごと置換で警告しない・切替の確認の一覧とキャンセル）・`ToolScenarioTests`（行 `name-limit-*`＝両ホストで 5 つのツールと、以前からの違反を繰り返さないこと）・`NameLimitNotesTests`。mutation 実証済み。
