# QuickER.Gui/ViewModels

MainViewModel と図の ViewModel の規則：文書の保存・外部変更検知、図の一括置換、Undo の追跡、選択候補の同期、一意制約・主キー・リレーションの GUI。
アプリ全体（配布・終了の連鎖・通知）は `src/QuickER.Gui/CLAUDE.md`。ドラッグなどのビヘイビアは `src/QuickER.Gui/Behaviors/CLAUDE.md`。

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

## 一意制約の GUI
モデルと DDL の規則は `src/QuickER.Model/CLAUDE.md`「一意制約」。ここでは GUI の部分だけを置く。

- プロパティパネルの UNIQUE 制約カード：正本は `ColumnIds`。構成列編集は**列選択コンボボックスの行リスト**で行う。
  - 行の並びは宣言順。候補は「同じ制約の他行が未使用の列＋自行の選択」に絞って、重複選択を構造的に排除する。
  - ＋は未選択の空スロットを 1 つだけ追加するビュー状態でモデル未反映。列を選んだ時点で確定する。×は行を外す。
  - 行 VM（`UniqueConstraintMemberViewModel`）は正本からの導出。選択編集は `EntityViewModel` 経由で MainViewModel へ中継し、`ChangeUniqueConstraintColumnsCommand` 1 回に畳む。
  - 追加/削除/構成列変更は Undo コマンド。制約名は DiagramChangeTracker が追跡する。
- キー欄の UQ マーク：優先度は PK > FK > UQ。判定と配色は `ColumnKeyMarkPalette` へ 1 本化し、画面 XAML／ベクタ印刷／SVG／寸法実測の 4 箇所が共有する。コンパクト表示は PK/FK 行のみ。
- キー欄の論理の装い：DB に作らない制約だけを表す標識は、標識の色の破線の下線（ベースラインの 2px 下・破線の形はリレーションの線と同じ `RelationLineDash`）と論理のツールチップで描く。見えている標識の制約の状態だけで決め（`ColumnKeyMarkPalette.IsLogical`。主キーは常に偽）、優先度は変えない。下線は行の高さの内側に収まり、カードの寸法は変えない。
  - 元の状態は列の派生の状態 2 つ（履歴の外・保存しない）：`ColumnViewModel.IsLogicalOnlyUniqueConstraintMember`（列を含む一意制約が 1 つ以上あり全部が論理。`EntityViewModel.RefreshUniqueConstraintColumnFlags` が構成列のフラグと一緒に求め、制約の `IsLogical` の通知でも求め直す）と `ColumnViewModel.IsLogicalOnlyForeignKey`（列を子の列に持つリレーションが 1 つ以上あり全部が論理。手で付けた外部キーの印は偽。`MainViewModel` が列のルールの終わりと、リレーションの `IsLogical` の通知〔一括更新の中を除く〕で求める）。印は追跡・ツール・Undo / Redo のどれからも VM へ直接書かれるので、追跡器でなく VM の通知で拾う。
  - 列の通知は（標識, 論理か）の組が変わったときだけ出す（主キーの列の一意制約が論理になっても通知しない）。
  - 下線の幅は標識の文字の幅の定数（SVG は文字を測れないので印刷・SVG が定数を使い、キャンバスの下線＝文字の幅とそろえる）。
  - ガード：`ColumnKeyMarkTests`（判定の全組・幅の定数とフォントの実測・キャンバスと印刷と SVG と寸法を 1 行で見る表）・`UndoOperationTests`（どの行のどの段でも派生の状態 2 つが図のモデルから求め直した値と一致する共通の表明 `LogicalKeyMarkInvariant` と、行 `logical-key-mark-relationship-logical-toggle`・`logical-key-mark-unique-logical-toggle`・`logical-key-mark-mixed-real-and-logical-relationships`・`logical-key-mark-unique-member-change-moves-logical-state`・`logical-key-mark-logical-relationship-remove-and-undo`）・`DocumentFileTests`（行 `logical-constraints-open-reload-save-round-trip`＝開く・自動再読込の後の同じ表明）・`PropertyPanelCheckBoxUndoTests`（行 `relationship-logical`・`relationship-logical-self-loop`・`unique-constraint-logical`＝実ウィンドウのキー標識の下線とツールチップ）。mutation 実証済み。
- 列削除はその列を含む制約ごと削除する（縮めて別の意味の制約に変質させない）。GUI は `RemoveColumnCommand` の 1 Undo 単位で、MCP の `remove_column` も同じカスケード。
- 合成名の解決（`ConstraintNames.ResolveUniqueConstraintNames` の結果）は、`MainViewModel` が図の世代と方言の切替で捨てるキャッシュで 1 回の実行につき 1 回だけ解決する。ガード：`UniqueConstraintResolvedNameLimitTests`（方言の切替で表示し直す）。
- 論理の印（`UniqueConstraintViewModel.IsLogical`・`RelationshipViewModel.IsLogical`＝`src/QuickER.Model/CLAUDE.md`「論理の制約（LogicalConstraints）」）は、モデルから ViewModel を作るコンストラクタで写し、`ToModel` で書く。開く・再読込・起動時の復元・表の複製・貼り付けはどれもコンストラクタを通るので、写す所はコンストラクタの 1 か所だけ。印の変更は `DiagramChangeTracker` が単独の 1 履歴で追跡する（連動する値は無い。名前の無い制約の解決名は図の世代が進むと表示し直す）。
  - ガード：`DocumentFileTests`（行 `logical-constraints-open-reload-save-round-trip`＝開く・外部変更の自動再読込・保存）・`UndoOperationTests`（行 `entity-duplicate-and-paste-keep-logical-unique-constraint`）・`TrackedPropertyUndoExhaustiveTests`（追跡の宣言と Undo 1 回）。
  - 画面の編集口は、リレーションの編集（ON UPDATE の欄の後ろ）と UNIQUE 制約カードのチェックボックス（`IsLogical` に双方向で結ぶ。新しいコマンドは無く、履歴は変更追跡の単独の 1 件）。論理のリレーションの線は破線で、破線にするかの判定は `RelationshipViewModel.IsLineDashed` の 1 か所、破線の形は `RelationLineDash` の 1 か所。読むのは画面のキャンバスの線と自己参照のループ（MainWindow.xaml の DataTrigger。PNG 出力はこれを描く）・印刷の `DiagramVectorRenderer`・SVG の `ImageExportService.BuildSvg` で、経路・太さ・色・端点の印・ラベルは変えない（ミニマップの細い線は破線にしない）。ガード：`PropertyPanelCheckBoxUndoTests`（行 `relationship-logical`・`relationship-logical-self-loop`＝キャンバスの線とループの `StrokeDashArray` も見る・`unique-constraint-logical`）・`DiagramVectorRendererTests` と `ImageExportServiceTests` の線とループの Theory（水準 `isLogical`）。mutation 実証済み。
  - グラフ保存の対象にしない印（`RelationshipViewModel.ExcludeFromGraphSave`＝`src/QuickER.Model/CLAUDE.md`「グラフ保存の対象にしない印（ExcludeFromGraphSave）」）も論理の印と同じ形で、コンストラクタで写し `ToModel` で書き、`DiagramChangeTracker` が単独の 1 履歴で追跡する。画面の編集口はリレーションの編集の論理の印の後ろのチェックボックスで、多対多では押せない（`CanExcludeFromGraphSave`＝種類が多対多でない。種類を多対多へ変えても印は消さずに保ち、種類を戻せばまた効く）。線の見た目は変えない。ガード：`PropertyPanelCheckBoxUndoTests`（行 `relationship-exclude-from-graph-save`＝Redo の後に多対多へ変えるとチェックボックスが押せない）・`TrackedPropertyUndoExhaustiveTests`。
  - 内蔵チャットの `set_unique_constraint` の再定義を 1 履歴で当てる `MainViewModel.ApplyUniqueConstraintRedefinition` は、名前・印・構成列の並びの 2 つ以上が変わると追跡を止めて当てるので、名前が変わったら初回の実行でだけ `OnNameEdited` を呼んで名前の上限の警告を通す（判定を写さない。Undo / Redo では呼ばない）。ガード：`NameLimitStatusWarningTests`（行 `unique-constraint-name-and-logical-upsert-over-limit`・`unique-constraint-name-and-order-upsert-over-limit`・`unique-constraint-name-and-logical-upsert-within-limit`、Undo / Redo で警告しない Theory は警告する行の全部を回す）。mutation 実証済み。

### 制約名の重複
- 名前の欄（`UniqueConstraintViewModel.Name`）は `EntityViewModel.TableName` と同じ形で、図の中のほかの制約名とぶつかる書き換えを受け付けない。
  - 判定はツールの `set_unique_constraint` と同じ `ConstraintNames.IsTaken`（外部キー・主キー・一意制約の DDL が付ける名前・自分以外から集める）。図は `MainViewModel` が図へ載せるときに渡す関数（`EntityViewModel.UniqueConstraintNameTaken`）で引き、図から外れている間（エンティティが図に無い・制約が所有エンティティの一覧に無い）は検査しない。
  - 断ったら入力欄を元へ戻し、`NameChangeRejected`（`NameChangeRejectedEventArgs.ForConstraintName`）を `MainViewModel` がステータスバーに出す（`Status_ConstraintNameRejected`）。空（未設定＝合成名）への書き換えは検査しない。
  - Undo / Redo の適用は `ApplyName` で検査を通さない（`ApplyTableName` と同じ理由＝履歴の往復を壊さない）。`DiagramChangeTracker.NameEdited` の振る舞いは変わらない（拒否した書き換えは履歴に積まれない）。
- 表の複製（`DuplicateEntityCommand`）と貼り付けは共通の入口 `MainViewModel.CreateEntityCopy` を通る。写した一意制約の名前が図の既存の制約名（`ConstraintNames.CollectExisting`）とぶつかるときだけ名前を外す（null）。外した名前は DDL・生成・要約が新しい表名から合成する（ぶつかれば番号つき・上限に収める）。ぶつからない名前（元の表を消した後の貼り付けなど）は保つ。番号つきの明示名のような新しい名前の規則は作らない。Redo は初回のインスタンスを使い回す。
  - 写したまま残すと DDL に同じ制約名が 2 回出て、制約名がスキーマ単位の方言（SQL Server・PostgreSQL・Oracle）で断られる。
- ガード：`NameIdentityViewModelFuzzTests`（入口 `gui-vm:UniqueConstraintViewModel.Name`・`gui-vm:CreateEntityCopy`＝貼り付けた後の DDL の制約名がすべて違うことも違反として見る）・`UndoOperationTests`（行 `entity-duplicate-twice-drops-colliding-unique-constraint-name`・`entity-paste-twice-drops-colliding-unique-constraint-name`・`entity-duplicate-synthesized-name-taken-gets-number`・`entity-duplicate-long-table-synthesized-name-fits-limit`。どの行でも、操作の前の図の DDL の制約名がすべて違えば、操作・Undo・Redo の後の図もすべて違うことを共通の表明が見る＝補助は `tests/QuickER.Tests/TestSupport/DdlConstraintNames.cs`）・`DiagramEdit/UndoOps`。mutation 実証済み。

## 主キーの順序の GUI
モデルの規則（実効順・膜の正本）は `src/QuickER.Model/CLAUDE.md`「主キーの実効順」。ここでは GUI の部分だけを置く。

### EntityViewModel の保持
- `EntityViewModel` が順序を保持する。防御コピー→`ToModel()` で書き戻す。パススルー（`ToModel()` の書き戻し）を外すと「取込→保存」で順序が静かに消える。
- VM に Model と同一の merge 規則のミラーを持つ。相互参照 XmlDoc で「片方だけ変えない」。
- GUI の PK トグル・列削除はリストに触れない（stale Guid は読み手が無視する）。

### 主キーの順序カード
- 実効順 2 本以上（複合 PK）のときだけ表示する。行は実効順の列名、↑ / ↓ で入れ替え、端の行はボタン無効。
- **カードに列選択（膜の編集）を置かない**。GUI のプロパティパネル内で膜の編集口を PK チェック 1 つに保ち、パネルからはリレーション参加列のロック（列グリッド側の判定）を迂回できないようにするため。
  - MCP の `set_primary_key` は GUI ミラー含めロックを持たない。ファイルホストにロックの概念が無く、両ホストのパリティを優先した意図的な非対称。ロックされた列をツールで主キーから外すと、グリッドでは再チェックできず、Ctrl+Z かリレーション削除でしか戻せない。
- 行 VM `PrimaryKeyMemberViewModel` は正本からの導出。`SyncPrimaryKeyMembers` は末尾で増減して既存行インスタンスを使い回す。毎回 Clear すると作り直しでキーボードフォーカスがカードの外へ失われる。
- ボタンは列でなく位置に紐づく。行 i は常に実効順で i 番目の列を指すので、同じボタンを続けて押すと押すたびにその位置の（別の）列が動く。
- 帰結：一度でも順序を明示すると（カード・`set_primary_key`・DB 取込）その図では順序が固定される。列 D&D が PK 順を変えない（安全側の挙動変化で CHANGELOG に明記）。以後 PK チェックを付けた列は実効順の末尾に付く（リストに Guid が残る列は旧位置復活）。

### SetPrimaryKeyCommand
- `SetPrimaryKeyCommand` は「膜が動く列の (IsPrimaryKey, IsNullable)＋順序リスト」を 1 履歴で往復する。
  - `IsNullable` を持つ理由：`RunWithoutTracking` が止めるのは変更追跡ハンドラだけで、`ColumnViewModel` の「PK 化したら NULL 許容を落とす」連動はそのまま走る。しかも PK を外しても NULL 許容は戻らない。
  - 適用順が IsPrimaryKey → IsNullable の理由：PK が true の間は `IsNullable` の setter が値を握り潰す。
  - `ApplyRelationshipColumnRules` を呼ばない理由：ロック判定がリレーションと列ペアだけを読み `IsPrimaryKey` を参照しないので、膜が動いても結果が変わらない。
- 「変化なし」判定は実効順でなく保存リストと膜で行う。実効順で比べると、「リスト空の図へ同じ並びを明示＝ピン留め」という実変更を取りこぼす。

ガード：`UndoOperationTests`（行 `primary-key-*`＝Undo 1 回で戻る・NULL 許容の復活・端の行・ピン留めの履歴化）・`PrimaryKeyOrderCardTests`（カードの配線）・`EntityViewModelTests`（行の実効順・行インスタンス使い回し）。ツールは `ToolScenarioTests`（行 `primary-key-*`＝両ホスト）と `ErDiagramDynamicToolsPrimaryKeyTests`（GUI の Undo）、両ホストの一致は `ErDiagramToolHostParityTests`（`EntitySnap` に実効順と保存リストの列名写像を射影し、順序の食い違いを検知する）。mutation 実証済み。

## リレーションの GUI
列ペアの正本・DDL・差分の規則は `src/QuickER.Model/CLAUDE.md`「リレーションの列ペア」。ここでは GUI の部分だけを置く。

- リレーションパネルの**ペア行エディタ**：1 行＝親列＋子列コンボ、両側確定で 1 履歴。親列候補は PK ∪ UNIQUE 制約構成列。ManyToMany は編集不可で、種別切替で全ペアクリア（グループ 1 履歴）。
- 作成時は親 PK 全列を自動ペア化する（列ごとに `ForeignKeyColumnResolver` の命名マッチ・重複子列排除・引き当て不能列はペアなし）。
  - 子の主キー列は、①親テーブル名由来の名前一致と、複合主キーの親の同名前段だけを候補にする。識別関係を拾い、単一主キーの親の同名一致（単独の `id` の誤爆）・FK 印・後方一致・自己参照では外す。
  - 複合主キーの親の同名前段でも、名前が単独の `id` の子の主キー列は外す。`id` はそれぞれの表自身の代理キーなので、`Projects(TenantId, Id)`→`Tasks(TenantId, Id, ProjectId)` の `Id` は①の `ProjectId` で解く。
  - ガード：`ForeignKeyColumnResolverTests`。
- 制約名は AI ツールと同じ `ConstraintNames.UniqueForeignKey`（衝突しなければ既定名のまま）。
- 同じ親と子の 2 本目のリレーション（同じ向き・自己参照・別の種別）も作れる。作成（`MainViewModel.OnEntityClicked`）は重複を判定しない。既定の列ペアを組む `ForeignKeyColumnResolver.ResolveColumnPairs` が同じ子を参照する既存のリレーションの子列を候補から外すので、既存の外部キーと同じ列ペアの集合にならない（引き当てられる列が無ければ列ペアなし）。
- 列ペアの編集（行の選択・空スロットの確定・行の削除）は、結果が同じ親と子のほかのリレーションと同じ列ペアの集合（並びは問わない）になるなら当てない（`MainViewModel.ApplyRelationshipColumnPairs`）。
  - 判定はツールの `add_relationship` と同じ `Relationship.FindSameForeignKey`（Model）で、写さない。多対多・列ペアの無い関係は、どちらの側でも数えない。
  - 断ったら履歴も図も変えず、行の選択を正本へ戻し（`RelationshipViewModel.RevertColumnPairRowsToModel`＝空スロットは選択を外した空スロットのまま）、相手の制約名（DDL が付ける名前）を `Status_RelationshipColumnPairsRejected` でステータスバーに出す。戻さないと、行の通知の後段（`NotifyColumnPairSelectionEdited`）が行から組んだ列ペアを正本へ書く。
  - 当てると DDL に同じ外部キーが 2 本出て、2 本目が DB に断られる。
  - 複合の列ペアを 1 行ずつ組む途中の段も同じ判定を通るので、途中で兄弟と同じ集合になる選び方は断られる（別の行から選べば組める）。
  - ガード：`RelationshipSameForeignKeyTests`（判定の関数の契約）・`UndoOperationTests`（行 `relationship-mode-second-same-direction-takes-next-unused-column`・`relationship-mode-second-same-direction-without-candidate-has-empty-pairs`・`relationship-mode-second-self-reference-and-other-type`・`relationship-column-pair-edit-to-sibling-set-is-rejected`・`relationship-column-pair-edit-composite-other-order-is-rejected`・`relationship-column-pair-slot-completing-sibling-set-is-rejected`・`relationship-column-pair-edit-to-subset-of-sibling-is-allowed`・`relationship-column-pair-remove-last-with-empty-sibling-is-allowed`）・`ForeignKeyColumnResolverTests.ResolveColumnPairs_ColumnsUsedByExistingRelationships_AreExcluded`・`RelationshipColumnPairCardTests.RelationshipColumnPairEditor_RejectedSelectionRevertsComboBox`（実ウィンドウでコンボボックスの表示まで戻る）・`ToolScenarioTests`（行 `validation-relationship-same-column-pairs-twice-is-rejected`・`validation-relationship-same-column-pairs-other-order-is-rejected`・`validation-relationship-same-columns-as-many-to-many-with-pairs-is-allowed`）・`SourceRuleTests`（規則 `tool-argument-parsing-copies`＝判定の写しの名前を拾う）。
- 制約名の欄（`RelationshipViewModel.ConstraintName`）は、図の中のほかの制約名とぶつかる書き換えを受け付けない（一意制約の名前の欄と同じ形＝「一意制約の GUI」の「制約名の重複」）。
  - 判定は `ConstraintNames.IsForeignKeyNameTaken`（主キー・一意制約の名前と、ほかの外部キーの DDL が付ける名前＝名前の無いリレーションは既定名か一意化した名前。自分以外から集める）。ツールの `add_relationship` が `ResolveRequestedForeignKey` で断るのと同じ重複の規則。
  - 図は `MainViewModel` がリレーションを図へ載せるときに渡す関数（`ConstraintNameTaken`）で引き、図から外れている間は検査しない。空への書き換えは検査しない。Undo / Redo の適用は `ApplyConstraintName` で検査を通さない。
  - ガード：`NameIdentityViewModelFuzzTests`（入口 `gui-vm:RelationshipViewModel.ConstraintName`）。mutation 実証済み。
- 列削除は当該リレーションの全ペアをクリアする（線・種別・制約名は残す・1 Undo 単位）。MCP の `remove_column` とパリティ。
- 追加中の行で選んだ列が表から消えたら、その側の選択だけを外す（`ClearMissingPendingSelections`）。行から組む列ペアにも今の表の列だけを採る。残すと、図に無い列を指す列ペアが図に入り、保存したファイルを開けなくなる。
  - ガード：`UndoOperationTests`（どの行の各段でも、図を保存したファイルを開けることを `SavedDocumentInvariant` が確かめる。行 `relationship-pending-pair-*`）。
- 内蔵チャットの `set_relationship_property` は、1 回の呼び出しを変わる面の数に依らず 1 履歴で当てる（`MainViewModel.ApplyRelationshipRedefinition`。一意制約の `ApplyUniqueConstraintRedefinition` と同じ形）。
  - 面は種別・列ペア・ON DELETE・ON UPDATE・論理の印・グラフ保存の対象にしない印・制約名。多対多への切り替えが連動で外す列ペアと参照アクションは面に数えない（種別の切り替えの 1 履歴に入る）。
  - 1 つなら画面の編集と同じ履歴（種別＝変更追跡の種別の切り替えの `SnapshotChangeCommand`・列ペア＝`ApplyRelationshipColumnPairs` の `ChangeRelationshipColumnPairsCommand`・ほか＝変更追跡の `PropertyChangeCommand`）。2 つ以上なら `SnapshotChangeCommand` 1 つで、変更追跡と同じ当て方（`DiagramChangeTracker.ApplySnapshot`・鍵は追跡するプロパティの名前と `RelationshipColumnPairsKey`）でまとめて当て、列のルールを当て直す。
  - 2 つ以上のときは、子列になる列の外部キーの印を当てる前に控え（`ForeignKeyMarkSnapshot`）、Undo で戻す。制約名は検査を通さずに当て（ツールが同じ判定で先に断っている）、名前が変わったら初回の実行でだけ `OnNameEdited` を通す。
  - ガード：`UndoOperationTests`（行 `tool-set-relationship-property-*`＝面 1 つの 7 種・まとめて変えて手で付けた印が Undo で戻る・多対多への切り替え・同じ値で履歴を積まない）。

### 同じ 2 表の間の線
- 同じ 2 表の間のリレーション（向きを問わない。自己参照はその表の自己参照）は、図の並び（`Relationships`）の順に番号 0..n-1 と本数 n と、組の基準（番号 0 のリレーション）と起点が違うかの印を持つ（`RelationshipViewModel.LaneIndex`・`LaneCount`・`LaneReversed`。保存せず、履歴にも載せない。自己参照は逆にならない）。
  - 振り直しは `MainViewModel.RenumberRelationshipLanes` の 1 か所で、呼ぶのはリレーションの増減の後（`OnRelationshipsCollectionChanged`）と一括更新の終わり（`RefreshAfterBulkDiagramUpdate`）の 2 か所だけ。Undo / Redo・丸ごと置換は一括更新の中を通るので、終わりで拾う。番号・本数・印のどれかが変わったリレーションだけが幾何を計算し直す（`RelationshipViewModel.SetLane`）。
  - どちらかを外すと、作成・削除・Undo の後に線が重なったまま残り、後ろの線を画面で選べない。
  - 起点と終点は変わらないので、基準が替わる道は図の並びの変更だけで、振り直しの 2 か所で足りる。基準のリレーションを消すと次のリレーションが基準になり、残りの線の側が入れ替わりうる（残りの番号か本数も必ず変わるので、どのみち組の全部の線が置き直される）。削除の Undo は元の位置へ戻すので、基準も絵も元に戻る。
- 線は番号ごとに法線の向きへ平行にずらす（`LaneOffset`）。
  - 向きの基準は、組の基準のリレーションの親（起点）から子（終点）への向きで、番号の大きい線ほどその向きの右手の側へずれる（y が下向きの画面で、親が左・子が右なら下、親が上・子が下なら左）。逆向きのリレーションも同じ基準でずれる（`A→B` と `B→A` も重ならない）。基準は表の動きについて回るので、子を親の周りで回しても線は途中で入れ替わらない。
  - 2 表の Id の順で決めると、新しい線が上か下かが表の組ごとに割れる（Guid の大小で決まる）。
  - ずらしは全体の中央にそろえ、番号 i は (i − (n − 1) / 2) × 間隔。間隔は `LaneSpacing`（28px＝マーカー 24px が隣と重ならず、当たり判定 14px の 2 倍）。
  - 外側の線の中心が表の矩形からはみ出すとき（中心が矩形に残る幅の `LaneShrinkRatio`＝0.8 を超えるとき）だけ、間隔をその中へ縮める。端点はずらした中心から相手の向きへ出る矩形の境界の点（`GetBoundaryPoint`）で、境界の上に残る。
  - ラベルは本数 1 なら線の中点、2 本以上ならずらした線の上の t = (i + 1) / (n + 1) の点（基準の親の端点から子の端点へ測る）。縦に近い線でラベルが横に並んで重なるのを、線の向きにも散らして避ける。
- 自己参照のループは番号ごとに直径を `SelfLoopLaneStep`（40px）ずつ大きくした同心円にし（中心は本数 1 のループの中心のまま）、2 本以上のときはラベルをそれぞれのループの頂上に置く。
- 本数 1 の線・ループは、番号を持たない式とまったく同じ座標になる（ずらし 0 のとき境界の点の計算が同じ式に戻る）。読み手（画面の `MainWindow.xaml`・ミニマップ・印刷の `DiagramVectorRenderer`・SVG の `ImageExportService.BuildSvg`）は VM の座標を読むだけで、変えていない。自動整列（`AutoLayoutService`）は中心どうしの線で交差を数えるので、ずらしを見ない。
- ガード：`table:RelationshipLaneGeometry`（図の形の表＝本数 1・2・3・同じ向きと逆向きの混在・子を親の右・下・左・上・右下に置く形・Id の大きい表が基準の親の形・表の幅 60 で縮む行・基準のリレーションを画面の削除で消して Undo で戻す行 `remove-first-switches-base`・`remove-first-keeps-base`・ループ 1〜3。2 表の Id は固定〔A < B〕。共通の表明＝番号・本数 1 の写しの式・平行と間隔と中央そろえ・番号の大きい線ほど基準の親 → 子の右手の側・ラベルが基準の親の側から番号の順・番号の大きい線が出る画面の側〔行に手で書いた答え〕・端点が境界の上・マーカーが線の上・ラベルの枠が重ならない・同心のループ）・`UndoOperationTests`（どの行のどの段でも番号・本数・基準と逆向きの印が図の並びから求め直した値と一致する共通の表明 `RelationshipLaneInvariant`。逆向きの組は行 `relationship-mode-second-opposite-direction`）・`DiagramVectorRendererTests` と `ImageExportServiceTests` の線とループの Theory（水準 `count`＝2 本が VM の座標どおりの別々の線・別々の円）・`table:RelationshipLaneHitTest`（実ウィンドウで形 × 線ごとに、線の上の点の当たり判定の束縛がその線のリレーションを選ぶ）。mutation 実証済み（基準を Id の順へ戻す・左手の側・各リレーション自身の向き・ラベルだけ Id の順・組の最後を基準にする、のどれも赤。`SetLane` の変わったかの判定から印を外す変異は、基準が替わると番号か本数も必ず変わるので等価で、生き残る）。
- 手作成の外部キー名が縮めた既定名を避けることは `MainViewModelRelationshipConstraintNameTests`、GUI と MCP の作成経路の一致は `ConstraintNameCreationPathTests` が固定する（`src/QuickER.Mcp/CLAUDE.md`「add_relationship と remove_relationship」を参照）。
