# QuickER.Gui/Views

MainWindow などの View の規則：全画面表示、パネルを畳むときのフォーカス、DataGrid の行の追加・削除。

## 全画面表示
### 通常サイズを経由してから最大化する
- `MainWindow.ApplyFullScreen` は `WindowState = Normal` → `WindowStyle = None` → `WindowState = Maximized` の順で当てる。
  - 最大化のまま枠だけ外すとタスクバーが前面に残る（クライアント領域が作業領域どまりの 2562x1394 になり、経由ありの 2560x1440 と食い違う）。
  - 最終状態はどちらも `None` / `Maximized` で同じなので、状態だけを見る表明では経由の有無を見分けられない。この 1 行を消してもテストは緑のままタスクバーが残る。そこで `Window.StateChanged` の発火列（`(Normal, 元の枠)` → `(Maximized, None)`）で順序そのものを固定する。経由を省くとこのイベントは 1 度も起きない。画面解像度に依存しないので CI でも成立する。
- 全画面の状態は永続化しない（枠の無い状態で起動すると原因が分からない）。

### 外部要因で最大化が解けたら枠を戻す
- 全画面中は `StateChanged` を購読し、通常サイズへ戻されたら（Win+Down・システムメニューの `SC_RESTORE`）枠だけ戻して `IsFullScreen` を false にする。放置するとタイトルバーが無く掴んで動かせないウィンドウが残る。状態は利用者の操作結果（通常サイズ）を尊重し、退避した最大化へは戻さない。
- 条件は「最大化でない」ではなく「通常サイズになった」。前者だと最小化まで拾い、Win+D で一度デスクトップを見て戻っただけで全画面が解ける。最小化は「いったん引っ込める」意味で、引っ込んでいる間は掴んで動かせないウィンドウも残らない。
- 自分が起こす途中の Normal を外部要因と取り違えないよう、適用中は `_applyingFullScreen` で購読側を黙らせる。

### 周辺
- 切替時に「表示」グループのポップアップを閉じる。ポップアップは開いた時点の画面座標に留まりウィンドウへ追従しないので、閉じないとツールバー経由で全画面にした直後にポップアップだけが画面の真ん中へ取り残される。他の 5 トグルは連続操作のため開いたままにするので、ここだけ意図的に非対称。
- 全画面のときだけ出す終了ボタンは `IsTabStop="False"`。`DockPanel` の最初の子なので外すとタブ順の先頭になり、確認を出さない設計と相まって「ツールバーへ Tab を入れて Space」でアプリが終わる（代わりを務めるタイトルバーの × はクライアント領域のタブ順に入らず、マウスでは右端配置で誤クリックを避けているのにキーボードでは最短距離、という非対称になる）。
- ガード：`PanelVisibilityTests` の `FullScreen_FromMaximized_GoesThroughNormalState`・`FullScreen_WhenRestoredExternally_ExitsAndRestoresChrome`・`FullScreen_WhenMinimized_StaysFullScreen`・`FullScreen_ClosesViewGroupPopup`・`FullScreen_ExitButton_IsShownAndClosesWindow`。mutation 実証済み。

## パネルを畳むときは、その中に論理フォーカスを残さない
- プロパティパネルの入力欄 7 本は `UpdateSourceTrigger=LostFocus` で、確定はフォーカスが外れた瞬間に起きる。ところが `Visibility=Collapsed` にしても、キーボードフォーカスがウィンドウへ移るだけで論理フォーカス（`FocusManager.GetFocusedElement`）は入力欄に残る。`LostFocus` が発火せず、入力途中の値が束縛へ渡らない。畳んで戻すと「パネルには打ち替えた文字列・モデルは旧値」の食い違いが残り、別のエンティティを選んだ時点で入力が黙って消える（保存されるのは旧値）。
- 左右パネルの Border は `MainWindow.CollapsiblePanel_IsVisibleChanged` を配線し、非表示化のときに論理フォーカスが自分の配下なら `Keyboard.Focus(DiagramScrollViewer)` でパネルの外へ出す。
- 左のパネルにも同じ配線をする（一覧の行と絞り込みの欄がフォーカスを持つため）。ツールバー経由の畳みはボタンへフォーカスが移って先に確定するので、これが要るのは F9 / F10 の経路だけだが、経路で分岐しない。
- `UpdateSourceTrigger=PropertyChanged` へ逃げてはいけない。Undo の粒度が 1 打鍵単位に化ける。
- ガード：`PanelVisibilityTests` の `CollapsingPropertyPanel_CommitsPendingEdit`（単票の入力欄）・`CollapsingPropertyPanel_CommitsPendingCellEdit`（列グリッドのセル編集中。`DataGrid` 自身のセル確定も噛む経路）。mutation 実証済み。

## 左右のパネルの幅
- 境界を動かした幅は GUI 設定（`PanelVisibilitySettings` の `ToolboxWidth`・`PropertyPanelWidth`）へ保存し、次の起動で戻す。
- 起動時の幅は `InitializeDiagramList` が、列を畳む束縛（`CollapsibleColumnBehavior.IsExpanded`）が当たる前に列へ書く。畳んだまま起動しても書いた幅が退避され、開いたときにその幅になる。表示の後（`Loaded`）に書くと、先に既定の幅の大きさの通知が来て保存した幅を上書きし、畳んだ起動では畳んだ列が開いて空の帯が残る。畳んだ幅 0 は保存しない。
- 範囲は ViewModel の setter だけが決める。左は `MinToolboxWidth`〜`MaxToolboxWidth`、右は `MinPropertyPanelWidth` 以上で上限なし。列の `MinWidth` は同じ定数を `x:Static` で引く（写すと、画面の幅と保存する幅が下限で食い違う）。右の有限でない値とキーの無い設定は既定の幅にする。
- 右の幅が窓に収まらないと、キャンバスの幅が 0 になりパネルの右端が窓の外へ出るが、境界は窓の中に残るのでドラッグで戻せる。起動時に窓へ合わせて縮めない（縮めた幅を保存すると、広い画面で選んだ幅を失う）。
- ガード：`PanelVisibilityTests.PanelWidth_IsRestoredOnStartup`（左右・畳んだ起動・窓に収まらない幅・下限）・`MainViewModelTests.Initialize_ReadsPanelTabAndWidthsTolerantly`・`MainViewModelTests.Initialize_RestoresPanelVisibility`。mutation 実証済み。

## 左のパネルの一覧（テーブルとリレーション）
一覧は探して移るためのもので、図を変えない。一覧の中身は `src/QuickER.Gui/ViewModels/MainViewModel.DiagramList.cs`、選択・キー・幅は `src/QuickER.Gui/MainWindow.DiagramList.cs` が持つ。

### 一覧の選択は ViewModel へ束縛しない
- 図 → 一覧は `MirrorSelectionToList` が主選択を映すだけ。一覧 → 図は、利用者が行を選んだときだけ `ChooseListItem` を呼ぶ。双方向に結ぶと、絞り込み・並び替えで選択中の行が一覧から消えたときの null が、図の選択を外す。
- 映している間（`_isMirroringSelectionToList`）の `SelectionChanged` は、行を選んだことにしない。数えると、図で選ぶたびに視点が動き、複数選択が 1 つに減る。
- 行のクリックは `ListBox` の既定に任せず、押した行を控え、フォーカスを移してから選ぶ。フォーカスが移ると入力途中の改名が確定して一覧が並び替わるので、任せると押した行と違う行を選びうる。
- 一覧で行を選ぶ処理（`ChooseTableFromList`）は `OnEntityClicked` を通さない。通すと、リレーションの作成モードの間は行を選んだだけで始点・終点が確定し、リレーションができる。
- 行の上の Delete は `DiagramList_PreviewKeyDown` が止める。止めないと、窓のショートカットが選んだテーブルを図から消す。Ctrl+A は、1 行だけを選ぶ `ListBox` が自分で受け止めるので、止める処理を持たない。
- 視点の移動の頼み（`RequestCenterOn`）は 1 つにまとめ、最後の 1 回だけを当てる。
- ガード：`table:DiagramListWindow`・`DiagramListRowTests`（行を選んだときの選択・作成モード・履歴）・`PanelVisibilityTests`（畳んだ起動での幅の復元）。mutation 実証済み。

### 一覧の作り直しは 1 か所で、見えている一覧だけ
- 作り直しは `RefreshDiagramList` だけが行い、図の世代が進んだとき・タブとパネルの表示・絞り込みが変わったときに呼ぶ。編集の入口ごとに呼ぶと、入口を足したときに古い一覧が残る。
- 見えていない一覧は空にして計算しない。計算すると、一覧を開いていない編集まで、テーブルとリレーションの数だけ遅くなる。
- 図の一括更新と丸ごとの置き換えの中では作り直さず、終わりに 1 回だけ作り直す。
- 並べ直しは `CandidateListSync.SyncTo` で違いだけを当てる。一覧ごと差し替えると、1 か所の改名でスクロールの位置と行のフォーカスが失われる。
- 図から外れた要素は、解除の箇所（`DetachEntityViewModel`・`DetachRelationshipViewModel`）で一覧からも外す。
- 名前の無いリレーションの既定名は `ConstraintNames.ResolveForeignKeyNamesById` から引き、組み立てを写さない（写すと DDL の名前と食い違う）。
- ガード：`table:DiagramList`・`LayoutRefreshCountTests`（`Operation_RefreshesVisibleDiagramListOnce`・`ReplaceDiagram_RefreshesVisibleDiagramListOnce`）・`UndoOperationTests`（どの操作・Undo・Redo の後も、開いている一覧が今の図と一致する）・`SelectionInvariantTests`。mutation 実証済み。

## データベースにだけある設定のカード
- 中身は `DatabaseObjectCard.Create` が組み、XAML は並べるだけにする。ViewModel は組んだ中身を持たず、`DatabaseObjectCardConverter` が一覧・対象の DBMS・DBMS の一覧の束縛から組み直す（差し替え・選び直し・方言の切替のどれでも古い文が残らない）。
- 種類の見出しと並び・印・件数は `DatabaseObjectText`（Provider）から引き、カードへ写さない。同期の確認の一覧（`src/QuickER.Db.UI/CLAUDE.md`「変えるテーブルの設定の一覧」）も同じ所から引くので、写すと同じ設定が 2 つの呼び方で見える。
- 一覧の無いテーブルではカードごと出さない。該当する物が無いテーブルと、まだ読んでいないテーブルは見分けられない（docs で案内する）。
- 題の件数は、画面に並ぶ名前の数に合わせる。既定値は 1 つの物が列をまとめて持つので、列ごとに 1 件と数える。物の数で数えると、題の数と並ぶ名前の数が食い違う。
- カードの中にスクロールを置かず、パネルの全体で送る。開閉の状態はテーブルを選び直しても保ち、設定には保存しない。
- ガード：`table:DatabaseObjectCard`。mutation 実証済み。

## DataGrid の行の追加・削除
- DataGrid は既定で利用者の行の追加・削除を受け付け、Delete キーで ItemsSource のコレクションから行を直接取り除く。QuickER の DataGrid は正本の ViewModel のコレクション（列一覧＝`SelectedEntity.Columns`）を ItemsSource にするので、既定のままだと列の削除が履歴にも未保存の判定にも残らず（外部変更の自動再読込で確認なしに失われる）、`RemoveColumnCommand` の後始末（その列を含む一意制約の削除・列ペアのクリア）も通らない。
- src の XAML の DataGrid はすべて `CanUserAddRows="False"` と `CanUserDeleteRows="False"` を明示する。
- 列一覧（`MainWindow.xaml` の `ColumnsDataGrid`）は `DataGrid.InputBindings` の `KeyBinding Key="Delete"` を、行の削除ボタンと同じ `RemoveColumnCommand`（引数＝`SelectedColumn`・null なら何もしない）へ結ぶ。
  - インスタンスの KeyBinding は CanExecute が偽でもキーを処理済みにする（実測）。列を選んでいないときの Delete も、窓の `DeleteSelected`（テーブルの削除）へは倒れない。
  - セルの編集中の Delete は入力欄（TextBox・編集できる ComboBox）が先に処理するので KeyBinding へは届かない。
- ガード：`ColumnGridDeleteKeyTests`（実ウィンドウ・`WindowActivationTestCollection`。キーは実際の修飾キーが離れるまで待ってから表の修飾キーを固定して流す〔KeyBinding は表の修飾キーを読む＝`tests/QuickER.Tests/TestSupport/CLAUDE.md`「GUI テストの土台」〕。一意制約の構成列・主キーの列・リレーションの子列を選んだ Delete が行の削除ボタンと同じ図になり Undo 1 回で戻り未保存になる／列を選んでいない Delete は何も消さない／名前と型のセルの編集中は文字を消す）・`SourceRuleTests` の規則 `datagrid-row-edits`（src の全 XAML の DataGrid に 2 属性の明示を求める。属性が無いのも赤）・`rule:datagrid-row-edits`。KeyBinding が先に処理するので `CanUserDeleteRows` を外しても挙動のテストは緑のままで、ガードが網になっている。mutation 実証済み。
