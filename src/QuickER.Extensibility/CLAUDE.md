# QuickER.Extensibility

フィーチャーモジュール契約（`IFeatureModule` / `FeatureToolbarItem` / `IErDiagramHost`。WPF 非依存・net10.0）と、Gui への結線の規則。

## フィーチャーモジュール方式
- DB 取込・DB 同期・AI チャット・AI モック生成・C# コード生成・クエリ定義は、この契約を介した静的モジュール合成で Gui へ結線する（着脱可能なプラグイン）。
- 依存方向は「プラグイン（Db.UI / AI.Chat / AI.Mock / CodeGen.UI の各 FeatureModule）→ 契約 ← ホスト（Gui）」。**Gui は機能の型を知らない**（機能プロジェクト参照はカタログのためだけ）。
- `IFeatureModule`：Id / ConfigureServices / Initialize（既定 no-op・Build 直後）/ CreateToolbarItems / OnMainWindowClosing。
- AI エンジン `QuickER.AI` は Extensibility を知らない。`IErDiagramToolHost` はプラグイン内アダプタで包む（層の純度維持）。
- 切り離し後の `IAppDialogService` は印刷オプションとバージョン情報の 2 メソッドのみ。
- ランチャー・アダプタ・実行サービスは各機能プロジェクト側にある。
  - DB：`DbImportCommandService`（SchemaSignature 比較の置換確認込み）/ `DbSyncCommandService`（CanRun・ツールチップは TargetDbmsChanged 購読で再評価）
  - AI：`ErDiagramHostChatAdapter` / `ErDiagramHostMockDiagramSource`
  - コード生成：`CSharpGenerationCommandService`（CurrentProvider は GetDiagram().TargetDbms から解決）/ `QueryDefinitionCommandService` / `QueryConditionRenameFollower`
  - ダイアログ提示は presenter シーム。
- カタログの 4 モジュールは、同じ契約の表で確かめる（解決できるサービス・Id・ツールバーの並び・終了時の後始末・終了失敗の記録先の要否・ホストのイベントへの追従）。モジュールごとの違いはアダプタの宣言に置き、カタログにモジュールを足すとアダプタが無い限り赤になる。ガード：`FeatureModuleContractTests`（`FeatureModuleContractTests.Axis_CoversCatalog`・行 `module-*`）。

## FeatureToolbarItem
- `INotifyPropertyChanged` 実装クラス。**実行中に切り替えて効くのは Tooltip だけ**（対象 DBMS 切替に追従してツールチップを差し替える機構。現在は全方言が DB 同期対応で実質定数だが機構は維持する）。
- **BeginsGroup は起動時の組み立てでのみ反映**される。折返しのグループ分割は `FeatureToolbarItems` の代入時に 1 回だけ走り（`MainViewModel.SplitToolbarGroups`）、ビューは分割済みのグループへ束縛するので、実行中に変えても（通知は出るが）折返しは変わらない。
- DB ツール・AI チャット・コード生成の先頭アイテムは BeginsGroup=true。モック生成は AI チャットと同じグループに載せるため false。集約後の全体先頭のみ App が false へ矯正する。
- ガード：`FeatureToolbarGroupTests`（設定後に BeginsGroup を変えても折返しが変わらない・Tooltip は実行中に切り替わる）。
- ツールバーのモジュールボタンは MainWindow の WrapPanel＋`MainViewModel.FeatureToolbarItems`／`FeatureToolbarItemGroups`。App が起動時に集約設定し、BeginsGroup 境界のグループごとにコードビハインドが ItemsControl を生成して WrapPanel へ挿入する（ウィンドウ幅不足時はくくり単位で折返し・モジュール 0 個ならセパレータごと畳む）。

## IErDiagramHost
ホスト能力は `MainViewModelErDiagramHost`（Gui）が提供する。

- IsEmpty
- **IsDirty**：未保存変更の有無。図を失う操作の確認水準の選択用（ダーティなら ConfirmWarning・クリーンなら Confirm＝`DialogServiceExtensions.ConfirmDiscard`）。
- **DiagramRevision**：図の世代。確認の前後で図が変わったかの比較用（`src/QuickER.Gui/ViewModels/CLAUDE.md`「確認の間に変わった図」）。
- GetDiagram / Providers / **TargetDbms** / AutoArrangeNewDiagram / ExecuteTool
- **ReplaceDiagram**：方言採用＋履歴なし置換＋fit。DB 取込用。現在図と同一 Id のエンティティが無ければ全体を自動整列し、あれば（マージ取込）一致分のレイアウトを引き継いで新規分だけ `LayoutAppend` で追記配置する。
- **ReplaceQueries**：差し替え＋AutoSave。ホストは比べずに必ず図を未保存にする（呼び出し側が変わったときだけ呼ぶ。下の「クエリの差し替えは変わったときだけ」）。
- **QueriesSavedForm**：クエリの一覧の保存の形（図ファイルの直列化の文字列）。変わったかの比較用。
- **ColumnRenamed** / **TargetDbmsChanged** イベント。
- **UpdateDatabaseObjects**：図を変えずに、データベースにだけある物の一覧だけを差し替える（DB 同期用。下の「データベースにだけある物の一覧の受け渡し」）。

## データベースにだけある物の一覧の受け渡し
- `ReplaceDiagram` の 2 番目の引数は省略できない。`null` は「DB から読んでいない（C# の取込）か、読めなかった」で、今の図の一覧を Id の残るテーブルの分だけ引き継ぐ。空の辞書は「読んで、1 つも無かった」で、今の一覧を消す。混ぜると、カタログを読めなかった取込で前の一覧が黙って消えるか、DB で消した物がいつまでも残る。
- `UpdateDatabaseObjects` は、渡した一覧に無いテーブルの分を消す。中身（日時のほか）が変わったときだけ図を未保存にして自動保存し、同じなら日時だけをメモリで新しくする（同期しただけで図が未保存にならない）。
- `DiagramRevision` は進めない。世代は「前に読んだ図から作った結果を当ててよいか」を比べる値で、この一覧からは何も作らない。進めると、差分が残って開いたままの同期のダイアログの 2 回目の更新が「図が入れ替わった」と判定されて捨てられ、重なって開いた取込の確認が取りやめになる。未保存の印は、世代と別の `MainViewModel` の `_dirtyOutsideHistory` が持つ。
- Undo の履歴に入れない（DB の側の事実の控え）。`EntityViewModel.DatabaseObjects` に持つので、テーブルの削除・Undo・Redo では同じインスタンスと一緒に消えて戻り、複製・貼り付けは意味モデルを通るので写らない。
- 同期は、実行が成功して DB を読み直せたときだけ渡す（`SchemaSyncDialogViewModel` の `PassDatabaseObjects`）。差分を見ただけ・保存・途中の失敗では渡さない。`DbSyncCommandService` は、ダイアログを開く前の世代と違えば当てない。開いている間に外部変更の自動再読込で図が入れ替わると、Id の合わない一覧が「物が無い」と読まれて消える。
- ガード：`DatabaseObjectHostTests`・`ImportSyncTests`（行 `import-database-objects-use-ids-of-merged-diagram`・`import-database-objects-unread-are-not-passed-as-empty`・`sync-command-drops-database-objects-after-diagram-is-replaced`・`sync-dialog-database-objects-are-passed-on-every-commit`・`sync-dialog-database-objects-unread-after-commit-are-not-passed`）・`TrackedPropertyUndoExhaustiveTests`（履歴の外の宣言）・`UndoOperationTests`（どの操作・Undo・Redo の後も、残るテーブルの一覧が変わらない）。

## クエリの差し替えは変わったときだけ
- `ReplaceQueries` を呼ぶ入口（クエリ定義ダイアログの `QueryDefinitionCommandService`・内蔵チャットの `set_query`＝`ErDiagramHostChatAdapter`・列リネームの追従）は、クエリの一覧が変わったときだけ呼ぶ。
  - ダイアログと `set_query` は、`QueriesSavedForm` の前後を序数で比べて決める。正本は Document の `JsonStorageService.QueriesToJson`（`ToJson` と同じ直列化の設定）の 1 か所。MCP の変更系ツールが文書全体の `ToJson` の前後で何も変えない呼び出しを見分けるのと同じ答えになる。
  - 列リネームの追従（`QueryConditionRenameFollower`）は、条件を実際に書き換えたときだけ呼ぶ。書き換えるのが条件だけなので、条件の序数の比較で保存の形の比較と同じ答えになる。
  - 前の形は操作の前に文字列で写す。`GetDiagram` の一覧はホストの定義を共有し、列リネームの追従がその場で条件を書き換えるので、参照を控えると後で比べる相手も動く。
  - 生 SQL の辞書の方言の並びだけが違う一覧は「変わった」とみなす（保存すると並びが変わる）。
- 外すと、何も変えない OK・今と同じ定義の `set_query` が図を未保存にし、MCP は書かない同じ呼び出しで GUI と MCP の答えが割れる。比べ方を入口ごとに写すと、保存の項目を足したときに 1 か所だけ取り残される。
- ガード：`QueryDefinitionCommandServiceTests`（行 `unchanged-ok-unchanged-diagram`・`unchanged-ok-rewritten-in-place`・`reordered-ok-unchanged-diagram`。ダイアログの手 × 開いている間の図の変化の全部の組）・`QueriesSavedFormTests`（保存の項目ごとの行で、文書全体の直列化と同じ答えで見分け、文書の中のクエリの部分と同じ JSON を作る）・`ToolScenarioTests`（行 `no-op-set-query-same-definition-does-not-write`＝2 つのホストで図を変えない）・`QueryItemViewModelTests.Fields_ShownAndWrittenOnlyWhenUsable`（書き出した定義を開き直して書き出すと同じ保存の形）。mutation 実証済み。

## 列リネームのクエリ条件追従
- `QueryConditionRenameFollower` が列リネーム時の DSL 条件を追従させる。Initialize で購読し、条件を実際に書き換えたときだけ `ReplaceQueries` を呼ぶ。購読者はこのフォロワーだけ。
- `ColumnRenamed` は 1 回の操作につき 1 回だけ発火し、変わった列名を当てる順の一覧（`Renames`）で渡す。フォロワーは図を 1 回読んで並びの順に当て、差し替えも 1 回にする。並べ替えたり 1 件ずつ差し替えたりすると、`a1 → a2`・`a2 → a3` の連鎖で条件が別の列を指すか、一括の置換の所要時間が改名の数で伸びる（並びの作り方は `src/QuickER.Gui/ViewModels/CLAUDE.md`「名前の置換」）。
- 列名の Undo / Redo でも `ColumnRenamed` が戻る・進む向きで発火し、条件が列名と一緒に戻る（`DiagramChangeTracker.CreateAfterPropertyApplyAction`。向きは適用後の現在の名前で決める）。クエリ自体は Undo 履歴の外のまま。
- 新名が条件式で読めない名前（空白・記号・数字始まり・キーワード）なら書き換えない（`QueryConditionParser.IsReadableColumnName`）。差し込むと構文エラーになり、元に戻しても直らない。
- 条件の中の列名の読み方は、列の削除でクエリを名指しする判定と共有する（`QueryColumnReferences.FindInCondition`。`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「列の削除とクエリの参照」）。列の削除はクエリを書き換えず知らせるだけで、追従と違いホスト（GUI・MCP）側にあるのでモジュールを抜いた構成でも止まらない。
- ガード：`MainViewModelErDiagramHostTests` の Undo / Redo の 1 件・`QueryConditionRenameFollowerTests`・`QueryConditionRenamerTests`。
- モジュールを抜いた構成では列リネームのクエリ条件追従も止まる。生成前の Guid 参照検証・DSL パースが壊れを警告するので許容する。

## 同梱構成
- 同梱一覧は `FeatureModuleCatalog`（Gui）。ビルドプロパティで独立に外せる（csproj の条件付き ProjectReference と `QUICKER_DBTOOL_MODULES` / `QUICKER_AI_MODULES` / `QUICKER_CODEGEN_MODULES` 定数が連動）。
  - **`IncludeDbToolModules=false`**：DB ツールなし構成（Db.UI が外れる）。スキーマ取込・差分・同期エンジンはプロバイダ層にあり、CLI の scaffold と共有なので残る。
  - **`IncludeAiModules=false`**：AI なし構成（出力に QuickER.AI*.dll が一切出ない）。
  - **`IncludeCodeGenModules=false`**：コード生成 UI なし構成（CodeGen.UI が外れる）。エンジン CodeGen.CSharp は型解決のためプロバイダ層が参照しており残る。
- ツールバー文言・機能内メッセージの resx は各機能プロジェクト側（Db.UI / AI.Chat / AI.Mock / CodeGen.UI）に置く。
