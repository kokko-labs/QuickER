# QuickER.Provider の詳細：テーブルの再構築

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### テーブル再構築の合成

SQLite の同期は `SyncPlan.Rebuilds`／`TableRebuildPlan` で表を作り直す。スクリプトと実行器の事実は `src/QuickER.Provider.Sqlite/CLAUDE.md`「同期」。

置き場所は `src/QuickER.Provider/Sync/TableRebuilds/`（名前空間 `QuickER.Provider.Sync.TableRebuilds`・internal）。

- 再構築の方言かの判定は `TableRebuildDialects.Requires`（`SupportsAlterColumn` か `SupportsForeignKeyAlter` が偽）の 1 か所で、既存の表を作り直す理由になる差分の種類は `TableRebuildDialects.IsTriggerKind`。
- 合成の入口は `TableRebuildSynthesis.Synthesize(postSync, liveSchema, context, capabilities)` で、結果（`TableRebuildSynthesisResult`）は再構築の計画（`Rebuilds`＝表を作るだけの再構築 → 既存の表の再構築の順）と処理済みの項目（`Folded`＝再構築へ畳んだ項目と、削除を選んだ表の作り直しの項目。参照の同一性で比べる集合）。合成は差分の項目を作らない。
  - 合成を呼ぶのは再構築の方言の組み立て（`TableRebuildScheduler`）の 1 か所。組み立ては、選んだ項目の最終形から `Folded` を除いた並びを文にして種類の順に並べ、末尾へ再構築の文（`RebuildTableStep`・由来は畳んだ項目の並び）を合成の順に置く（写しが前の並びをセクションに、再構築の文を `TableRebuildPlan` にする）。
  - どの既存の表を作り直すかの判定（作り直す理由になる項目を選んだ live の表のうち、その項目のどれかを解決できる表）は、合成と入口 `TableRebuildSynthesis.RebuiltTables` が共有する（`ExistingRebuildCandidates`・`ResolvedRebuildItems`）。`RebuiltTables` を呼ぶのは、DB のビュー・トリガー・索引を壊す変更を外す規則（`ExcludeChangesBreakingLiveDependents`）の 1 か所で、判定器（`ILiveDependentCheck`）へ作り直す表を渡す。写しを作ると、実際のスクリプトは作り直すのに判定器が列の追加の文で試す（またはその逆の）食い違いが残る。規則は周の状態の作り直しを展開した並び（`ExpandedPostSync`）で求めるので、周の後に足す暗黙の項目（端が消える外部キーの削除）だけで作り直す表は数えない（今の振る舞いを期待の行 `realdb-grid-vanishing-fk-rebuild-add-column-target-with-collate-rolls-back` が固定し、作らない形の宣言の Pending `sqlite-rebuild-dropping-collation-relied-on-by-trigger` に載せた）。ガード：期待の行 `realdb-grid-upsert-key-*-add-column-is-not-named`（作り直すと数える向き）・`realdb-grid-upsert-key-*-add-column-with-type-change-*`（作り直すと数えない向き）・`realdb-grid-upsert-key-*-add-column-with-unresolvable-unique-add-is-not-named`（解決できない項目だけの表を作り直さない）。
  - 規則は（位置の規則 `ExcludeChangesShiftingPositionalDependents` も同じく）、判定器へ渡す作り直す表を先回りの並び（`SelectionState.ProjectedRebuiltTables`＝`PlanSelection.RebuiltTablesAfterMonotoneRules`。今の並びに `SelectionRules.MonotoneRounds` の規則を何も外れなくなるまで当てた並びの作り直す表）で決める（「除外の周」）。守る表（取込が捨てた物のある表・DB の外の物で作り直せない表）を作り直す項目は、写しの中で守る表の規則（`ExcludeRebuildsOfProtectedTables`）が外し、残すのは作り直さない列の追加だけなので、その表は作り直す表に入らない。数えると、守る表への列の追加を作り直しの形で試し、照合順序に頼る UPSERT のトリガーを壊れると数えて列の追加を偽の警告つきで外す（4 回目の効果測定の 4PC1）。まず今の並びの作り直す表で試し、何も壊れなければ先回りの並びを作らない。ガード：期待の行 `realdb-protected-import-discarded-table-add-column-is-not-judged-as-rebuilt`・`realdb-protected-externally-blocked-table-add-column-is-not-judged-as-rebuilt`・`realdb-protected-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt`・`realdb-externally-blocked-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt`（実 SQLite）。
  - 選んでいない変更を前提にする項目（前提の欠けの規則 `ExcludeItemsRequiringUnselected` が外す）は、規則の表でビューの規則より前の規則が外すので、作り直す表に数えない（「除外の周」）。ガード：期待の行 `realdb-unselected-prerequisite-fk-add-column-is-not-judged-as-rebuilt`・`realdb-unselected-prerequisite-pk-change-add-column-is-not-judged-as-rebuilt`（実 SQLite）。
  - ファイルの受け持ち：`TableRebuildSynthesis`（入口・表を作るだけの再構築・既存の表の再構築・解決できるかの判定）・`TableRebuildDefinition`（live の表の写しへ項目を当てる 5 つの関数）・`TableRebuildForeignKeys`（作り直す表に張る外部キーと、外部キーの項目の解決）・`TableRebuildRowidAlias`（rowid の別名へ写す列の NULL の守り）・`TableRebuildDialects`（判定）・`TableRebuildScheduler`（再構築の方言の組み立て）。
  - 合成の守りは期待の行（`plan-rebuild-*`・`realdb-rebuild-*`ほか）と実 SQLite の総当たり。関係 N4 は、写した計画が製品の計画と同じこと（再構築の面が書かない成分の突き合わせを含む）を見るが、合成の中身の誤りは製品の計画と写しが同じに持つので赤にならない。
- 合成は「live＋選択した差分だけ」で行う。合成の正本は `LiveEntities`（`SyncPlanContext` の live のスキーマ）で、`TableCreateSql` を合成に使わない。
- 合成は live の列オブジェクトを保つ。AlterColumn は型・NULL 許容・計算列だけを写し、AddColumn の列は主キーにしない（主キーの膜と順序を変えるのは選んだ AlterPrimaryKey だけ）。
  - 図は live と別の Guid 空間なので、図側の列へ差し替えると live の `UniqueConstraints`／`PrimaryKeyColumnIds` の列 ID が宙に浮き、一意制約が黙って消え複合主キーの順序が変わる。
  - 目標の図を `Clone(preserveId: true)` で作るとこの種の不具合を検出できない。同期計画の期待の行の実 DB の段は目標の図を既定で別の Guid 空間で作る（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「期待の行と実 DB の段」）。
- 再構築は意味モデルに無い属性（列の属性・制約の句・テーブルオプション）を落とす。再構築対象（`CreateOnly=false`）に限って `TableRebuildAttributeDetector` で検出し、`SyncPlanWarningKind.TableRebuildDropsColumnAttribute` を積む（組み立てた再構築の文を読む評価の規則 `WarnTableRebuildsDroppingColumnAttributes`。「計画の評価の規則」）。
  - 検出は文字列レベル（最外括弧の中と後ろを分ける・引用／リテラル／コメントを除去し跡に空白を置く〔隣の語がつながって `DEFAULT'a'COLLATE` を見落とさない〕・語境界・大文字小文字非依存）で、警告のため過剰検出側に倒す。
  - 既定と同じ即時検査（`NOT DEFERRABLE`・`DEFERRABLE INITIALLY IMMEDIATE`）と、再構築で保たれる `NOT DEFERRABLE INITIALLY DEFERRED`・外部キーの `SET DEFAULT` は数えない（数えると本当の喪失が埋もれる）。
- 削除を選んだ表は再構築しない。
- 合成後の主キーが単一列で、宣言 `SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull`（入れた NULL を DB が採番の値へ置き換える型＝SQLite の rowid の別名）に当たり、live ではその列が同じ主キーでなかった写す列を `TableRebuildPlan.RowidAliasNullGuardColumn` に印す（`TableRebuildRowidAlias.NullGuardColumn`）。live の単一列の主キーが宣言に当たっても、取込がその列に `PrimaryKeyNullabilityAdjusted` を告げていれば別名でなかったとみなす（SQLite の列の制約の `INTEGER PRIMARY KEY DESC`）。スクリプトが移送の前にその列の NULL を断る（`src/QuickER.Provider.Sqlite/CLAUDE.md`「rowid の別名へ写す列の NULL」）。宣言は既定値を持たず、SQLite 以外は常に偽。
- 取込が表の中の物を捨てた表（`SyncPlanContext.ImportWarnings` のうち `SchemaImportWarningKinds.RebuildLosesTableContent` が真の種別＝大文字小文字・前後の空白だけ違う列名の後着の列・範囲外や除外した表への外部キー・列を読めない表・名前を縮めた物・無効化した制約・1 つの `CREATE` 文でない DB の定義（SQLite））は再構築しない（`SelectionRules.ExcludeRebuildsOfProtectedTables` に警告の種類 `TableRebuildLosesImportDiscardedContent` を渡す。再構築の方言だけ・除外の周の中で `ExcludeDropsLeavingNoColumns` の後・暗黙の削除の注入の前。「除外の周」）。
  - 合成の正本は live の図で、捨てた物は図に無いので、作り直した表からデータごと黙って消える。
  - 外すのは、その表を作り直す選んだ項目（列・主キー・外部キー・一意制約・列順の変更と作り直し）と、その表の外部キーの端（親の表・列）を消す表・列の削除（端を外部キーに持つ守る表が 2 つ以上なら全部を名指しする＝守る表ごとに 1 件。ガード：期待の行 `realdb-rebuild-skipped-when-import-discarded-drop-parent-of-two-children-names-both`〔表の削除〕・`realdb-rebuild-skipped-when-import-discarded-drop-parent-column-of-two-children-names-both`〔列の削除〕）。列の追加（作り直さずに足せる）とその表自身の削除は外さない。外した項目は `ExcludedItems` へ積み、`SyncPlanWarningKind.TableRebuildLosesImportDiscardedContent`（表ごと・Detail は取込警告が名指しした物）で名指しする。文言は DB 側で直してから取り込み直すことを案内する。
  - 宣言は既定の腕を持たない網羅の switch（種別を足したら必ず決める）。列の属性・テーブルオプションの喪失は `TableRebuildDropsColumnAttribute` が警告して進めるので偽、表の外の物（ビュー・除外した表そのもの）も偽。
  - ガード：`SchemaImportWarningKindMapTests.EveryWarningKind_DeclaresWhetherRebuildLosesTableContent`・SQLite の期待の行 `realdb-rebuild-skipped-when-import-discarded-*`（捨てた物 3 × 作り直す項目 3）・同期計画の総当たりの汎用の表明 5（消えた取込警告）。
- DB の外で登録した照合順序・関数を使う物（索引・関数の仮想の生成列）があって QuickER の接続では作り直せない表も、同じ関数で作り直す項目を外し、`SyncPlanWarningKind.TableRebuildBlockedByExternalDefinition`（表ごと・Detail は作り直しを止める物の名指し）で名指しする（取込が捨てた物の除外の直後）。
  - 入力は取込が持ち帰る `TableRebuildBlocker`（`SyncPlanContext.RebuildBlockers`＝`SchemaImportResult.RebuildBlockers`。今は SQLite だけが埋める）で、`PlanSelection.CollectRebuildBlockedTables` が表ごとにまとめる。局所の物はその表だけを、大域の物（照合順序を使う索引＝RENAME がスキーマ全体を読み直すときに断られる）はその索引の表以外の live の表すべてを止める。
  - 外さないと、作り直しが索引を作れず・生成列を読めず、照合順序の索引が 1 つあればどの表の作り直しも、無関係な変更ごと同期全体が巻き戻る。
  - 方言の判定は `src/QuickER.Provider.Sqlite/CLAUDE.md`「DB の外の照合順序・関数」。ガード：SQLite の期待の行 `realdb-external-*`。
- DB のビュー（図に無い）を読めなくする変更と、DB のトリガー（図に無い）を発火できなくする変更は計画から外して名指しする（`SelectionRules.ExcludeChangesBreakingLiveDependents`・`SyncPlanWarningKind.TableChangeBreaksDependentView`／`TableChangeBreaksDependentTrigger`・表ごと・Detail は読めなくなるビュー／発火できなくなるトリガーの名前。原因の表がどちらも壊すなら警告は 2 件で、項目は 1 回だけ外す）。入口は取込が持ち帰る `ILiveDependentCheck`（`SyncPlanContext.LiveDependentCheck`。null なら何もしない＝今は SQLite だけが埋める）。
  - 外すのは、原因の表の列の名前の集合か表の有無を変える項目（列の削除・列の追加・表の削除）だけで、型などの変更は流す。同期後の列名は「live の列 − 選んだ列の削除 ＋ 選んだ列の追加」（列が残らない表は数えない＝`ExcludeDropsLeavingNoColumns` が外す）。判定器へは、どの表を作り直すかも渡す（`TableRebuildSynthesis.RebuiltTables`＝合成と同じ判定。作り直す表だけを作り直しの形で試し、作り直さない表は列の追加の文で試す）。
  - トリガーを壊すのもビューと同じ 3 種類の項目だけ（型の変更では壊れない）。作り直しはトリガーの本文を検証しないので、外さないと同期はコミットし、トリガーは発火したときに初めて断られる。
  - まず計画全体の同期後の列名で 1 回試し、壊れるビュー・トリガーが無ければ何も外さない（単独の変更の和で判定すると、列の数を保つ名前の変更に偽の警告を出す）。壊れるときだけ表ごとに試して原因の表を決める。
  - `ExcludeUntilStable` の周の中、依存の除外の後に置く（作り直す表を、依存の除外が外す項目を除いた並びで決める。外した列の追加を前提にする項目は次の周の依存の除外が外し、次の周でもう一度全体を試す）。
  - 作り直す表の索引（図に無い）が読む列の削除も外して名指しする（`TableChangeBreaksDependentIndex`・Detail は作り直せなくなる索引の名前）。索引を壊すのは列の削除だけなので、索引だけが原因の表は列の削除の全部（索引が読まない列の削除も含む＝表の単位）を外し、列の追加・型の変更・表の削除は流す（名前の変更は消す側だけが外れる）。外さないと、作り直しの途中で索引を作れずに同期全体が巻き戻る。
  - 方言の判定と守りの無い枝は `src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」。
- DB のビュー・トリガーが列を位置で読み書きする表の、残る列の位置を動かす変更（並べ替え・真ん中の列の名前の変更・表をまたいで列の数が打ち消し合う列の削除と追加）も、その表の列の削除・列の追加・列順の変更を全部外して名指しする（`SelectionRules.ExcludeChangesShiftingPositionalDependents`・`SyncPlanWarningKind.TableChangeShiftsPositionalDependent`・表ごと・Detail は位置で読み書きするビュー・トリガーの名前）。読める・発火できるまま別の列を指すので、上の規則も実行器の前後の比較も拾わない。方言の判定とガードは `src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」。
- 取込の結果から計画の入力を作るのは `SyncPlanContext.FromImport` の 1 か所（同期の画面と同期計画の総当たりが通す）。項目を足したら、ここに足す（呼び出し側ごとに写すと、写し忘れた側だけが黙ってその入力の無い計画を作り、画面とテストで警告・除外が割れる）。ガード：期待の行 `realdb-view-*`・`realdb-trigger-*`・`realdb-index-*`（判定器を写さないと赤）・`realdb-external-*`（作り直しを止める物を写さないと赤）・`SqliteSyncScriptBuilderTests`。
- 再構築の合成で解決できない項目（同じ計画で消える列の一意制約など）は処理済みにせずセクションへ残してスキップのコメントを出す（`TableRebuildSynthesis` の `IsResolvableInRebuild`＝処理済みにすると何も変えずに成功扱いになる）。作り直す理由になる項目（`TableRebuildDialects.IsTriggerKind` の種類）が 1 つも解決できない表は作り直さず、その表の項目は全部セクションに残る（作り直すと、何も変えない再構築が走る）。
- 固定は `TableRebuildAttributeDetectorTests`・期待の行 `plan-rebuild-*`（`plan-rebuild-alter-column-keeps-live-column-identity`・`plan-rebuild-column-changes-without-alter-pk-keep-live-pk`・`plan-rebuild-dropped-table-is-not-rebuilt`・`plan-rebuild-unresolvable-item-stays-in-section`・`plan-rebuild-no-resolvable-trigger-does-not-rebuild`）・実 SQLite の行 `realdb-rebuild-*`。mutation 実証済み。
