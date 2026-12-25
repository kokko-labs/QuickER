# QuickER.Gui/ViewModels の詳細：一意制約・主キー・リレーションの GUI

索引は `src/QuickER.Gui/ViewModels/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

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
