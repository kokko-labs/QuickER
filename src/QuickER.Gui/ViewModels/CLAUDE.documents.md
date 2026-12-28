# QuickER.Gui/ViewModels の詳細：文書の保存と外部変更・確認の間に変わった図

索引は `src/QuickER.Gui/ViewModels/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 文書と外部変更検知
- 「現在のファイル」フルパスは `MainViewModel.CurrentFilePath`。遷移するのは開く／名前を付けて保存・新規作成（null）・起動時の作業状態復元だけで、インポートや図置換ではパスを維持する。
- Ctrl+S 上書き保存／Ctrl+Shift+S 名前を付けて保存。タイトルは「ファイル名\*」の未保存マーク（終了確認なし）。
- 自動保存（AppData）は復旧専用のまま分離する。現在ファイルへの書き込みは Ctrl+S のみ。自動保存を現在ファイルへ直結すると、編集のたびにユーザーファイルを上書きし、MCP の同時編集と衝突する。
- 復元メタは gui-settings.json の CurrentDocument セクション（FilePath / LastKnownHash / IsDirty / AutoSaveHash）。起動時に「前回のファイル＋未保存変更」を復元する。
- ダーティ判定は `UndoRedoManager` の変更世代カウンタ（読込/保存時点の世代と比較）。Undo で保存時点へ戻っても安全側の「変更あり」になる。
- 外部変更は `DocumentFileWatcher`（WPF 非依存）で検知する。
  - 400ms デバウンス・SHA-256 ハッシュ比較・保存前後の Suspend/Resume による自己書き込み抑制の二重化・書き込み途中の読込リトライ。
  - 監視を張れないときはパスを保持して最長 30 秒間隔で張り直しを試み続け、中断と再開を 1 回ずつ通知する。
  - 内容変更の通知は、照合（内容を読んで期待ハッシュと比べる）を読み始めた順に届ける。照合はスレッドプールで重なって走る（デバウンスの満了・エラーからの張り直しと再試行の直後の照合）ので、読み始める前に通し番号を振り、後から読み始めた照合が決着した（通知した・期待ハッシュと同じで抑止した・ファイルが無かった）後に届く古い照合の通知は捨てる。ファイルはあるのに読めなかった照合（ほかのプロセスが共有なしで開いている）は決着に数えず、ほかの照合を古くしない。削除・リネームの通知も、それより前に読み始めた照合を古くする（監視の中断・再開の通知は古くしない）。古いかの判定と発火は専用のロック `_raiseGate` の中で 1 つにし、状態のロック `_gate` を持ったまま `_raiseGate` を取らない（購読側が通知の中から `Watch` などを呼ぶと、`_raiseGate` を持ったまま `_gate` を取るため）。
    - 捨てないと、古い内容の通知が最終の内容の通知か削除の通知の後に届き、クリーンなら再読込がもう 1 回走り、ダーティなら古い内容について確認がもう 1 回出る（全件の負荷でスレッドが横取りされると起きる。CI で 1 回、連続書き込みのテストが最後の通知の中間の内容で落ちた）。
    - 読めなかった照合を決着に数えると、先に内容を読んだ照合の通知まで捨てる。読み手が閉じても書き込みの通知は来ないので、外部変更が通知されないまま残る。
    - ガード：`DocumentFileWatcherTests.RapidWrites_AreCoalescedByDebounce`・`DocumentFileWatcherTests.Deleted_IsNotified`（止める行＝1 回目の照合を期待ハッシュの手前で止め、その間に最終の内容を書く・ファイルを消す。照合を止める差し込み口は製品に足さず、「読む → 比べる → 発火」の間で呼ばれる `ExpectedHashProvider` で止める。読めない行 `IntermediateAndFinalUnreadable`＝止める行に加えて、最終の内容の照合の間ファイルを共有なしで開いて持つ）。mutation 実証済み（古い照合の判定を外すと 2 行、削除で古くしないと削除の行、読めなかった照合を決着に数えると読めない行が赤）。
- **クリーンなら無確認で自動再読込**（ビューポート維持＝fit-to-window 抑制・履歴クリア・ステータスバーの一時通知）。**ダーティなら確認ダイアログ**。
  - 「続行」選択後は同一ハッシュの再確認を抑止する。抑止は保存・開く・再読込の共通出口 `UpdateDocumentIdentity` で解く。残すと、同じ内容が後から書き戻されたとき確認も上書き前の照合も素通りする。
  - ガード：`DocumentFileTests`（行 `guard-ignored-forgotten-after-save-external` / `guard-ignored-forgotten-after-save-overwrite`）。
- 破損/新フォーマット文書は取り込まず現状維持＋通知する。起動時の復元後も同じ規則で外部変更をチェックする。
- 文書の保存・読込・外部変更・自動保存は、状態機械のエンジン `DocumentFileTests` がまとめて確かめる。
  - 手の列を VM と参照モデル `DocumentFileModel` で流して毎手で突き合わせ、モデルと独立の不変条件 6 つ（`DocumentFileInvariants`：見ていない版・将来版を黙って書き潰さない／最終既知ハッシュは読み書きした内容／クリーンは自動再読込・ダーティは確認／メタが食い違うかハッシュを持たなければ前のパスで復元しない／読込の検査は拒否だけ／読み込んだ図の配置を持つ表は保存した位置と幅のまま・配置の欠けた表はどの表とも重ならない）を当てる。
  - 読めない・書けないファイルは、手の属性 `DocStep.Access`（`ShareNone`＝読めず書けない・`ShareRead`＝読めるが書けない・`ReadOnly`＝読み取り専用の属性）で、その手の間だけ実物のロックか属性を掛けて作り、観測の前に外す（製品に差し込み口を足さない）。掛ける手は開く・上書き保存・名前を付けて保存・内容の変更の配送・再起動。モデルは、書けない保存先を `Save_Failed`（未保存のまま）、読めない保存先を乖離なし（確認なし）、読めないファイルを開くのを `Open_Failed`、ハッシュの無い配送をクリーンなら再読込の失敗（ステータス）・ダーティなら確認として持つ。配置つき・一部の表だけ配置の欠けた外部の図は、外部の書き込みの中身（`DocContentKind.DiagramWithLayout`・`DiagramPartialLayout`）で作る。どちらも本流の乱数を変えない 2 本目の乱数（`DocumentFileGenerator.SideSeed`）で引く（`Side` が本流の手を包むだけで、本流の引き方は変えない。割合を 0 にすると種 1〜2000 の手の列の要約が 2 本目を足す前の生成器と一致する）。割合は、条件を掛けられる手の 30%（3 種を等分）と図の外部の書き込みの 40%（2 種を等分）で、どの水準も普段の 150 種に出る大きさにしてある。生成器はモデルの状態を読んで手を選ぶので、2 本目が手を変えた種はその後の手の列も変わる（足したときに 150 種のうち 144 種の指紋が変わった）。網羅の行・既知の失敗の一覧・網羅しない組の一覧は種の番号に頼らない（後の 2 つは空）。
  - 決まった形のシナリオ（`DocumentFileScenarios`＝元の単発のテストの入力と期待）と、種を使う乱数の手の列（`DocumentFileGenerator`・普段 150 種・夜間 1500 種・`QUICKER_DOCFILE_SEEDS` / `QUICKER_DOCFILE_SEED`）。最終既知ハッシュと無視したハッシュは反射で読む（`DocumentFileProbe`。読み方は `DocumentFileTests.Probe_ReadsTheRecordedHashes` が固定）。
  - 監視器そのもの（実 FileSystemWatcher・デバウンス・張り直し）は時計の差し込み点が無いのでモデルの外に置き、`DocumentFileWatcherTests` と `MainViewModelLoadHashRaceTests` が受け持つ。

### 外部変更の処理とドラッグの打ち切り
- `HandleExternalModificationCore` は冒頭で `CancelActiveCanvasInteractions`（`DragBehavior.CancelActiveDrag`＋`RubberBandBehavior.CancelActiveSelection`）を呼ぶ。クリーン／ダーティ分岐より前に、座標・幅をドラッグ開始時点へ戻してから静的状態を落としてキャプチャを解放する。
  - コミット方式（EndDrag 相当で `MoveEntityCommand` を積む）へ変えてはいけない。クリーンな文書がコミットでダーティへ変わり、外部変更の分岐が自動再読込から確認ダイアログへ化ける。
  - 復元しない素の状態リセットも不可。ダーティ→「続行」の経路で「位置は動いたのに Undo 履歴に無い」変更が図に残る。
  - 既知の制限（機能モジュールのモーダルは閉じない）は docs/mcp.md の注意節に明記。
- 打ち切りより前に捨てるものが 2 つある。捨てるだけのイベントで利用者のドラッグを壊さないため。再読込・確認へ分岐する前に打ち切る順序は変わらない。
  - 内容ハッシュが最終既知ハッシュと一致する変更（既に反映済み）。
  - 処理中の再入（確認ダイアログの入れ子のメッセージループの最中に届いた変更）。保留を立てて戻り、処理の後に `CheckExternalChangeAgainstDisk` で最新のディスクと 1 回だけ照らし合わせる。畳まないと確認ダイアログが 2 枚重なる。
- ガード：`DocumentFileTests`（行 `drag-*`・再入の行 `ext-reentry-deferred-after-continue` / `ext-reentry-absorbed-by-reload`・反映済みの行 `ext-already-reflected-ignored`）・`DragBehaviorCancelTests`・`DocumentFileTests`（行 `ext-*`・`drag-*` と乱数の手の列・不変条件 (3)）・`DocumentFileTests`（不変条件 (6)・行 `layout-open-full-layout-keeps-saved-positions`・`layout-open-partial-layout-appends-missing-tables`・`layout-auto-reload-partial-layout`・`layout-dirty-confirm-reload-full-layout`）。mutation 実証済み。

## 最終既知ハッシュ
`SaveToPath`・`Open`・`ReloadFromDisk` の直後の最終既知ハッシュは「書き出した内容／読み込んだ内容そのもの」から採る。ディスクの読み直しで採ってはいけない。

- 読み書きから採取までの隙間に外部プロセスが書くと、外部内容のハッシュを「自分が読み書きした内容」として記録して `MarkClean` する。その書き込みの FSW イベントは期待ハッシュと一致して捨てられ（保存中は Suspend でそもそも捨てられ、デバウンスはワンショット）、以後どの検知経路もメモリとディスクの乖離を見つけられず、次の Ctrl+S は上書き前の照合を素通りする。
- 保存：`JsonStorageService.SaveAtomic` が書いた JSON 文字列を返し、`DocumentContentHash.ComputeForText`（符号化は `AtomicFile` の既定＝BOM なし UTF-8 と一致必須）でハッシュ化する。`Resume()` 直後に `CheckExternalChangeAgainstDisk` で 1 回再照合する。
- 読込：`TryLoad` の 5 引数版が返す**読み取ったバイト列**を `ComputeForBytes` でハッシュ化する。復号済みの文字列から採らない（復号は BOM を剥がすので `TryCompute` と一致せず、開くたびに再読込が暴発する）。
- 再照合は `Open` だけが記録直後に行う（監視の開始が読み取りより後なので、隙間の書き込みはイベントすら起きない）。`ReloadFromDisk` は再照合しない。監視が最初から動いていて、正しいハッシュを記録すれば隙間の書き込みのイベントが捨てられずに届く。同期で再照合すると、外部が書き続ける間「再読込→再照合→再読込…」が再帰で積み上がる。
- ガード：`DocumentFileTests`（行 `race-*`＝保存と開くの割り込み・BOM 付きファイル・再読込の割り込みが次の保存で確認になる。不変条件 (2) が毎手で最終既知ハッシュを照らし合わせる）・`MainViewModelLoadHashRaceTests`（実監視経由の追従）・`DocumentContentHashTests`（書いた文字列・読んだバイト列のハッシュがファイルのハッシュと一致）。mutation 実証済み。

## 上書き保存の確認
- `SaveToPath` 冒頭の `ConfirmOverwriteBeforeSave` が唯一の入口で、`_fileWatcher.Suspend()` より前・書き込みより前に置く。保存後の再照合は自分が書いた内容と一致するので、外部内容を上書きしたことは原理的に検知できない。
- 判定材料はすべてディスク上のファイルから採り、VM に状態を持たない。「将来版を開いた」ことをフラグで覚える方式は、次の 3 つが同時に開く。
  - 図の全置換では `CurrentFilePath` が遷移しない（DB 取込・AI 生成はパス維持）ので、置換後の保存で確認が消える。
  - 起動時の作業状態復元でフラグが戻らない。
  - 別セッション・別プロセスが将来版で書いたファイルには最初から効かない。
- 規則は 2 つで、効く範囲が違う。
  - **将来版の書き戻しは保存先がどのファイルでも確認する**（相手にだけ残っている未対応データを書き潰すため）。判定は `JsonStorageService.IsNewerFormatFile`（内部で `TryReadFormatVersion`）＝ルートの `Version` だけを読む軽い読み取りで、逆直列化も Id 重複検査も通さない。版を名乗っていないファイル（不在・破損・非 JSON・キー無し）は「将来版でない」とし、名乗っているのに解釈できない値（`"2"`・`2.0` 等）は確認する側へ倒す。エクスポートと CLI の書き込みも同じ判定を共有する。
  - **外部変更の上書きは「いま開いているファイル」のときだけ確認する**（比較対象の最終既知ハッシュを持つのがそれだけ）。同一ファイル判定はフルパス正規化＋大文字小文字非依存（`IsCurrentDocumentPath`。「名前を付けて保存」で同じファイルを選び直す経路を落とさない）。乖離はディスクのハッシュが `_lastKnownFileHash` とも `_ignoredExternalHash` とも違うとき。
- 存在しない保存先は誰の内容も消さないので即 true。ハッシュ算出不能も保存を妨げない。
- クリーン時の自動再読込は失敗し得る（破損 JSON・将来版・型不一致：一時通知だけを残し、文書はクリーン・`_lastKnownFileHash` は旧値のまま）。この照合が無いと次の Ctrl+S が外部の内容を黙って消す。
- 確認は多くとも 1 回。両方立つときは失うものが大きい将来版の文言だけを出す（2 つ続けると両方「はい」で流される）。
- キャンセルは保存しない（ダーティ維持・`UpdateDocumentIdentity` を呼ばない・通知も出さない）。照合から書き込みまでの TOCTOU 窓は保存後の再照合が拾うので許容する。
- ガード：`DocumentFileTests`（行 `guard-*`＝大小違いの同一パスを含む・行 `newer-*`＝置換後・新規作成後・一度上書きした後の再保存を含む。乱数の手の列と不変条件 (1)）。mutation 実証済み。

## 自動保存の文書メタ
- 自動保存の文書メタは、一緒に書いた図の内容のハッシュを持ち、起動時に照らし合わせる。
  - 図（last_diagram.json）とメタ（gui-settings.json の `CurrentDocument`）は別々のファイルへ書くので、メタだけ書けない・2 つの書き込みの間で落ちると、別の図の内容に前のファイルのパスが付いてクリーンで復元される。上書き保存が前のファイルを確認なしに別の図で上書きする（`ConfirmOverwriteBeforeSave` は「ディスクのハッシュ＝最終既知ハッシュ」なので素通りする）。
  - `CurrentDocumentSettings.AutoSaveHash`（`SaveAtomic` が返した JSON の `DocumentContentHash.ComputeForText`）を `RestoreLastDiagram` が `TryLoad` の読んだバイト列のハッシュと照合する。食い違えば図は残してパスを捨て、無題・未保存として開いてステータスバーで知らせる（上書き保存は名前を付けて保存になる）。
- ハッシュを持たないメタ（メタが無い・書き換えられた）は照合できないので信じず、同じく無題・未保存として開く。信じると、ハッシュを消しただけのメタで別の図に前のファイルのパスが付く。
- 1 つのファイルにまとめる案は採らない。last_diagram.json が利用者のファイル形式と同じ型で、包むと形式検証の経路と旧形式の読み込みが要る。
- ガード：`DocumentFileTests`（行 `meta-*`＝食い違い・両方書けた・ハッシュの無いメタ。乱数の手の列と不変条件 (4)＝ハッシュの無いメタも見る）。mutation 実証済み。

## 表示の設定は変えた欄だけ書く
- 設定ファイル（gui-settings.json）はほかの QuickER のプロセスも書き、自動保存は間を置いて何度も走る。`AutoSave` はファイルを読み直し、図の表示（`DiagramView`）とパネル（`Panels`）の 8 つの欄のうち、利用者が変えた欄だけを替えて書き戻す（`ApplyChangedViewSettings`）。
  - 変えたかは、起動時の復元で画面へ当てた後の値か、最後に保存できたときの値（`_savedViewSettings`）との差で決める。書けなければ基準を進めず、次の自動保存で書く。
  - 復元の前（`Initialize` を呼んでいない）は、何を変えたか分からないので書かない。
- `CurrentDocument` は一緒に書いた図と対の情報なので、変えたかを見ずに毎回書く（「自動保存の文書メタ」）。
- 欄を足すときは、写し（`ViewSettings`）・`CaptureViewSettings`・`ApplyChangedViewSettings` の 3 か所と、テストの欄の宣言に足す。宣言は設定の型から数えた欄と照合するので、足し忘れは赤になる。
- AI の接続の設定も同じ決まりで書く（`src/QuickER.AI.UI/CLAUDE.md`「接続の設定は変えた欄だけ書く」）。
- ガード：`ViewSettingsPersistenceTests`（設定の型から数えた欄の全部 × 起きごと 5 つ・`ViewSettingsPersistenceTests.OpenUnreadable_WritesCurrentDocument`・`ViewSettingsPersistenceTests.Fields_MatchSettingsTypes`）。mutation 実証済み。
- 残余：パネルの幅は、大きさが変わるたびに実際の幅で書き戻される。開いただけで復元した値のままなのは拡大率 1.25 で測った（`PanelWidthRestoreTests` が既定の幅を表明し、端数の幅を出力に書く）。

## 確認の間に変わった図
- 確認ダイアログの前に図から作った結果は、確認の後で図の世代を比べ、変わっていれば当てずに取りやめる。
  - 確認は入れ子のメッセージループを回すので、その間に外部変更の自動再読込（`ReplaceDiagram`）や内蔵チャットのツールの編集が走り得る。
  - 確認の前に読んだ図から作った結果をそのまま当てると、対象 DBMS の切替は置き換わった図の方言だけを変えて列を古い方言の型のまま残す。取込は古い図から作ったマージ結果で新しい図を置き換え、その間の変更を捨てる（自動再読込の後なら、ディスクとの照合も通るので次の上書き保存が外部の変更を消す）。
- 世代は `MainViewModel.DiagramRevision`（`UndoRedoManager.ChangeGeneration` が動くたびと `ReplaceDiagram` のたびに進む。値に意味は無い）。機能モジュールは `IErDiagramHost.DiagramRevision`、ファイルの取込は `IDiagramTransferHost.DiagramRevision` から読む。世代は図を読む直前に控える（DB 取込は非同期の取得の後）。
- 比べる入口は 7 つ。
  - 対象 DBMS の切替（`ChangeTargetDbms`。取りやめはステータスバー `TypeConversion_DiagramChangedDuringConfirm`）。
  - ファイルの丸ごと置換とマージ取込（`DiagramImportService.AbandonIfChangedDuringConfirm`）。
  - DB 取込（`DbImportCommandService`）。
  - C# コード取込（`CodeReverseCommandService`）。取込の取りやめはダイアログで知らせる。
  - クエリ定義ダイアログ（`QueryDefinitionCommandService`。取りやめはダイアログ `QueryDialog_DiagramChangedWhileOpen`）。比べる前に、クエリの保存の形がダイアログを開く前と同じかを見て、同じなら図が変わっていても何もせず知らせない（何も変えない OK は当てる物が無い。保存の形の比べ方は `src/QuickER.Extensibility/CLAUDE.md`「クエリの差し替えは変わったときだけ」）。
  - 検索の一括置換（`ReplaceAllMatches`。取りやめはダイアログ `Replace_DiagramChanged`）。
- ガード：`MainViewModelTargetDbmsTests` の `ChangeDbms_DiagramReplacedDuringConfirm_IsAbandoned` / `ChangeDbms_DiagramEditedDuringConfirm_IsAbandoned`・`DiagramImportServiceTests` の `ImportExcel_` / `ImportDbml_DiagramChangedDuringConfirm_IsAbandoned`・`ImportSyncTests`（行 `import-diagram-changed-during-confirm-is-abandoned`・`import-dirty-diagram-changed-during-confirm-is-abandoned`。どの取込の行でも組が世代の一致を見張る）・`CodeReverseCommandServiceTests.Run_DiagramChangedDuringConfirm_IsAbandoned`・`QueryDefinitionCommandServiceTests`（行 `changed-ok-revision-advances`・`changed-ok-rewritten-in-place`・`unchanged-ok-revision-advances`。ダイアログの手 × 開いている間の図の変化の全部の組）・`DiagramEdit/UndoOps`（行 `replace-all-diagram-changed-while-open-is-abandoned`）・`MainViewModelErDiagramHostTests.DiagramRevision_ChangesWithEveryDiagramChange`。確認の中の処理は `StubDialogService` の `OnConfirm` / `OnConfirmWarning` / `OnConfirmWarningDetails` で模す。mutation 実証済み。
- `ReplaceDiagram` での加算は外しても緑のまま。置き換えの呼び出しはすべて履歴を消して世代も進むので、二重の守りになっている。
