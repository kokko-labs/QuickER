# QuickER.Provider の詳細：計画の組み立てと評価

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 逐次 DDL の組み立て

置き場所は `src/QuickER.Provider/Sync/Scheduling/`（名前空間 `QuickER.Provider.Sync.Scheduling`・internal）。

- この節は、逐次 DDL の方言（SQL Server・PostgreSQL・MySQL・Oracle）の「文の並びを組み立てる段」と、計画器の入口（逐次 DDL の方言とテーブル再構築の方言の両方）を書く。再構築の方言の組み立て（`TableRebuildScheduler`）は「テーブル再構築の合成」。
  - 入口は `SequentialScheduler.Schedule(postSync, live, capabilities)`。受けるのは選んだ項目の最終形（`PlanStage.Selected` の `PostSyncSchema`）・`LiveSchema`・方言の宣言で、同期後の事実を作り直さない。
  - 結果（`StepSchedule`＝2 つの方言の組み立てが共有する型）は、文の並びか、文で表せない理由（文に要るメンバーの無い項目）のどちらかと、外し直しの宣言の答え（`Required`。再構築の方言は null）と、選んだ項目の最終形のうち一意制約の削除の項目を項目の順のまま写した文（`SelectedUniqueConstraintDrops`。「計画の評価の規則」）。警告・外した項目・必ず断られる文の前寄せは持たない。
  - 組み立ては文（`SyncStep`）だけを組み、差分の項目（`SchemaDiffItem`）も警告（`SyncPlanWarning`）も作らない（再構築の合成も同じ規則の範囲）。
- 組み立ての段：
  1. 選んだ項目の最終形を、項目の順のまま文へ写す（`SelectedSteps`）。主キーの変更は解除の文と付与の文になり、新しい主キーの列を持つときは同じ対を持つ。作り直しの展開と、同期後の状態の差として足す項目（主キーの列の NOT NULL 化・端が消える外部キー・列と消える一意制約・主キーが置き換える一意制約）は、選択の前半（`PlanSelection.PrepareSelection`）が作った項目を写す。文の由来と展開した項目の対は、項目の印（`PlanMark`）から決める。
  2. 外し直しの宣言から、選んだ文を流す間外れていなければならない制約を集める（`RebuildDeclarations.Collect`）。
  3. 同じ計画が明示に外す制約（選んだ削除・作り直しの展開・同期後の状態の差の削除）と、付け直せない制約（`UnreaddableConstraints`）を除く。
  4. 同期後に在れば外す文と付け直す文の対を、無ければ外す文だけを作る（`Readds`）。
  5. `[一意制約を外す文, 外部キーを外す文, 選んだ文, 外部キーを付け直す文, 一意制約を付け直す文, 主キーの外す文と付け直す文]` の順に並べる（外す文は選んだ文より前、付け直す文は後ろ）。
  6. `ReferencedKeyRequiresSameColumnOrder` の方言では、外部キーを付ける文の列の組を参照先の同期後のキーの並びへ並べ替える（`ForeignKeyPairOrder`）。
  7. 種類の固定の順に、安定に並べる（`StepOrder`。順は「セクションの順序」と同じ）。列を消す文どうしは、続けて計算列を先に並べる（`ColumnDropOrder`）。
  8. 暗黙コミットの方言では、外部キーを付ける文を断られにくい順に並べる（`ForeignKeyAddOrder`。順位は「外部キーの追加の並び」と同じ）。
  9. 列順を同期する方言では、列を動かす文を足す（`Sync/Scheduling/ColumnReorders.cs` の `ColumnReorders.BuildReorderPlans`）。
- 外し直しの宣言（`RebuildDeclarations` の partial・1 宣言 1 ファイル＝`RebuildDeclarations.{宣言}.cs` が原則。変える列の一意制約と主キーの 2 宣言は `RebuildDeclarations.AlteredKeyColumns.cs` の 1 ファイル）は、どれも同じ形（`RebuildDeclaration`）：選んだ文・同期後の事実・DB の今の図・方言の宣言（`SchedulingInput`）を受け、外れていなければならない DB の今の制約（`LiveConstraint`＝外部キー・一意制約・主キー）を返す。掛けるかどうかの門（方言の宣言）は宣言の中に置く。宣言の並びは宣言の表（`RebuildDeclarations.All`）が持つ。
  - `RequireForeignKeysOffDroppedPrimaryKeys`：主キーを変える表を参照し、DB の今の主キーが支えうる外部キー（どの方言でも）。
  - `RequireForeignKeysOffUniquesReplacedByPrimaryKey`：参照する列が新しい主キーと同じ列の集合で、同じ計画が外す一意制約が支えうる外部キー（どの方言でも）。
  - `RequireForeignKeysOffAlteredColumns`：変える列を端に持つ外部キー（`AlterColumnRequiresForeignKeyRebuild` の方言）。
  - `RequireForeignKeysOffDivergingColumnChanges`：組の両端の型がこの同期で決まり、片側だけ変えた途中の状態のどちらかが並べられない外部キー（`AlterColumnRequiresForeignKeyRebuild` が偽の方言）。
  - `RequireForeignKeysOffLostIndexes`：外す主キー・一意制約の索引の先頭に、子の列が乗る外部キー（`ForeignKeyRequiresLeadingIndex` の方言）。
  - `RequireUniqueConstraintsOffAlteredColumns`・`RequirePrimaryKeysOffAlteredColumns`：変える列を構成列に持つ一意制約・主キー（`AlterColumnRequiresKeyConstraintRebuild` の方言）。
  - 宣言の答えは集合として合わせ、外す文の並びは DB の今の図の制約の並びで決める。宣言の表の並びは結果に効かない（選んだ項目を外す規則の表と違う点）。
- 付け直せない制約（同期後の両端の型で付け直せると言えない外部キー・子の列が同期後に NOT NULL になる SET NULL の外部キー）は、外す理由に依らず外さない。判定は述語（`CannotReaddWithPostSyncTypes`・`BlocksSetNullRebuild`）を通す。
- 制約 1 つと状態で決まる事実の述語は、`Sync/State/PlanFacts.cs` の `PlanFacts`（internal static）に在り、選択・組み立て・評価が共有する（`PlanFacts.` で呼ぶ。`CanSupportForeignKey`・`DependsOnOldPrimaryKey`・`IsLeadingPrefix`・`StaysCandidateKey`・`HasPostSyncTypeMismatch`・`CannotReaddWithPostSyncTypes`・`ColumnsRefusedInPrimaryKey`・`BlocksSetNullRebuild`・`HasNewPrimaryKeyColumns`・表 1 つの同期後の列の名前の並び `PostSyncColumnNames`）。識別の入口と項目から求める外部キーの名前（`ResolveForeignKeyName`・`SelectedForeignKeyName`）は `Sync/State/PlanIdentity.cs` の `PlanIdentity` に在る。集める・足す・並べるロジックは組み立ての側（`RebuildDeclarations`・`Readds`・`ForeignKeyPairOrder`・`StepOrder`・`ForeignKeyAddOrder`）に書く。
- 外部キーの名前の求め方は 2 つ。項目から求める `PlanIdentity.SelectedForeignKeyName`（選んだ項目を外す規則と評価の規則が、警告で名指しする名前）と、文から求める `Sync/Steps/ForeignKeyStepNames.cs`（組み立てと歩き：付ける文は文の名前か既定名＝`ConstraintNames.EffectiveForeignKey`、外す文は DB の名前か `LiveSchema.ForeignKeyNames` の実効名）。外部キーの追加の並び（`ForeignKeyAddOrder`）と歩きの身元（次の節「位置の状態と歩き」）が文の側を通す。どちらもソースの規則 `sync-selected-foreign-key-names` の範囲（`Sync/`）にある。
- 組み立てが項目の印を読むのは `SelectedSteps` の 2 か所だけ（文の由来・展開した項目の対）。
- 計画器の入口は `Sync/StepPlanner.cs` の `StepPlanner.Plan(items, capabilities, context)` で、呼ぶのは `SyncPlanner.BuildSelected` の 1 か所だけ（計画 `BuildPlan` と、断られる変更の説明 `ExplainRefusedChanges` が通る）。最終の計画を組む：選択（`PlanSelection.PrepareSelection`＝除外の周・作り直しの展開・同期後の状態の差の項目・同期後の事実）→ 組み立て（`SequentialScheduler`）→ 評価（「計画の評価の規則」）→ 暗黙コミットの方言で DB の今の図があるときだけ、前寄せと取り下げの輪（次の節「位置の状態と歩き」）。結果（`StepPlannerResult`）は、文の並びの計画（`SyncPlan`）か文で表せない理由と、最後の周の計画の事実（`Facts`）と、取り下げた項目の並び（`Withdrawn`）。
  - テーブル再構築の方言（`TableRebuildDialects.Requires`）は private の `PlanTableRebuilds` が組む：選択（同じ `PrepareSelection`）→ 組み立て（`TableRebuildScheduler`。「テーブル再構築の合成」）→ 評価。前寄せ・取り下げは無く、周は 1 回だけ。計画の入力か DB の今の図が無ければ `InvalidOperationException`。
- 壊すと：組み立てを変えると、同期スクリプトの文の並び・前寄せ・外し直し・警告が黙って変わる。表から抜けた宣言は一度も流れず、外れていなければならない制約を外さない計画が DB で断られる。入口をほかの所から呼ぶと、製品の計画と別の経路で計画を作る所が増える。
- ガード：期待の行（`plan-implicit-fk-*`・`plan-arrange-*`・`plan-type-mismatch-one-intermediate-state-incompatible-rebuilds-fk`〔途中の状態の宣言の「どちらか」を「両方」にすると赤〕ほか）・同期計画の総当たりの静的な規則（D9・M1 ほか）と実 DB の総当たり・能力の組の網の関係 N3・N4（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」）・`SourceRuleTests` の規則 `sync-step-planner-callers`（`src` の全体で、`StepPlanner.Plan` を呼ぶのは `BuildPlan` の 1 か所。自己検査の行 `sync-step-planner-callers-forms`・`sync-step-planner-callers-inactive-branch`）・規則 `sync-scheduling-builds-steps-only`（`Sync/Scheduling/` と `Sync/TableRebuilds/` に、差分の項目・警告の生成と項目の複製が無い。自己検査の行 `sync-scheduling-builds-steps-only-forms`・`sync-scheduling-builds-steps-only-inactive-branch`）・`ParityTests` の行 `sync-rebuild-declarations-table-complete`（`RebuildDeclarations` の宣言の形の `Require*` の宣言と、宣言の表の要素が、ファイルをまたいで多重集合で一致する。読み取りの自己検査の行 `sync-rebuild-declarations-declarations-probe`・`sync-rebuild-declarations-entries-probe`）・規則 `sync-plan-mark-owners`（印の読みは `SelectedSteps` の 2 か所だけ）・`rule:sync-step-planner-callers`・`rule:sync-scheduling-builds-steps-only`・`parity:sync-rebuild-declarations-table-complete`。mutation 実証済み（宣言を 1 つずつ表から外す・付け直せない制約の判定を止める・明示に外す制約も外し直す・対を付けない・外す文と付け直す文の置き場を入れ替える・種類の順と外部キーの追加の順位を変える）。読みの限界：規則 2 つは型を書かない `new()` を拾わない。

### 位置の状態と歩き

置き場所は `src/QuickER.Provider/Sync/State/ConstraintState.cs` と `src/QuickER.Provider/Sync/Assessment/`（`PlanWalk`・`WalkPosition`・`ConstraintIdentity`・`Refusals`・`MoveFirst`・`UniqueRebuildWithdrawal`）。どれも internal で、計画器（前の節）が使う。

- 位置の状態（`ConstraintState`）は、文の並びのある位置に在る制約だけを持つ：主キー（表 → 列の並び）・一意制約（`UniqueConstraintId`・表・DB の名前・列の並び）・外部キー（`ForeignKeyId`＝実効名つき・子と親の表・列の組・名前・参照アクション・DB から来たものは解決済みの外部キー）。列・型・NULL 許容は持たない（同期後の事実の正本は `PostSyncSchema` のまま）。
  - `From(live, capabilities)` が DB の今の図の制約から作り、`Apply(文)` が次の状態を返す（元は変えない）。当てるのは、主キーを外す・付ける文、一意制約を外す（識別が同じものを 1 つ）・付ける文、外部キーを外す（`FindDropped` が選んだものを 1 つ）・付ける文、表を作る文（その表の主キーと一意制約）・表を消す文（その表の主キーと一意制約）だけ。端・構成列が消える制約は、組み立てが先に外す文にしている。
  - 状態は逐次 DDL の方言の文の並びのためのもので、表の作り直しの文（`RebuildTableStep`）は当てない（同じ状態を返す）。テーブル再構築の方言の計画は歩かない（前寄せが無い）ので、歩きの終わりの状態の照合も掛けない。作り直した表が同期後の図と合うことは実 SQLite の総当たりが確かめる。
  - `FindDropped` は同期スクリプトが外す外部キーと同じ選び方：文が DB の名前を持てば子の表と実効名、持たなければ親の表・列の組の集合・参照アクションが同じもののうち DB の名前の無いものを先に（列も参照アクションも同じで名前の無い 2 本は見分けられず、状態の並びの先頭を選ぶ）。
- 歩き（`PlanWalk.Over(steps, live, capabilities)`）は文の並びを 1 回当て、位置ごとに文・当てる前の状態（`Before`）・その文が外す／付ける制約の身元（`ConstraintIdentity`）と、全部当てた後の状態（`End`）を返す。身元は、外部キーは子の表と実効名（`ForeignKeyStepNames`。外す文はその位置の状態から引いたリレーションで求める）、一意制約は表と `UniqueConstraintNaming.Resolve` の実効名、主キーは表（名前は `PRIMARY KEY`）。
- 逐次 DDL の方言の文の並びを歩いた終わりの状態は、同期後に在る制約（`PostSyncSchema` の主キー・一意制約と、DB の外部キー − 外す ＋ 足す）と合う。
- 前寄せ・取り下げの定義（この節と「外部キーの暗黙の外し直し」）は文で書く。制約 1 つと事実で決まる述語は共有する（`HasPostSyncTypeMismatch`・`UsesSetNull`・`ColumnTypeOf`・`ResolveForeignKeyName`）。
  - 断られる文（`Refusals.FindCertain`）：残す外部キー（どの外す文も外さない DB の外部キー）があるとき、等級（`RefusalGrade`＝必ず断られる `Certain`・断られるとみなす `Presumed`）の順と文の並びの順で 1 件（順は「外部キーの暗黙の外し直し」の前寄せの等級）。キーの削除（支えうるキーがこの計画で全部外れる外部キーがあり、この文のキーがその 1 つ。移すのは支えうるキーを外す文の全部を、付け直す削除を最後へ安定に並べたもの。子の端の腕は「外部キーを支えうるキー」）・型の変更（外し直しの方言は残す外部キーの同期後の両端、ほかの方言は相手の端の DB の今の型との組の 3 値の答え＝`ForeignKeyTypeVerdictOf`。断るなら Certain・分からないなら Presumed）・SET NULL の子の列の NOT NULL 化（列を変える文で見る。Certain）・外し直さない方言なら両端の変更の組。型の決まる列は計画の事実の `PostSync`（`PlanStage.Selected`）から読む。
  - 前寄せ（`MoveFirst.Apply`）は移す文を判定の順に先頭へ置き、残りは元の順。先頭へ移した数が `SyncPlan.MovedFirstCount` で、その文が前寄せのセクション（`StepSection.IsMovedFirst`）になる。
  - 取り下げ（`UniqueRebuildWithdrawal.Find`）：キーの削除の組に後ろで付け直す削除が 2 つ以上あり、組の最初の付け直す一意制約の削除の由来が選んだ一意制約の作り直し（`SelectedOrigin` で項目の種類が `AlterUniqueConstraint`）なら、その項目を取り下げる。名指しは `UniqueConstraintRebuildKeptForForeignKey`（表は外す文の表名のまま・Detail は「一意制約の名前 (阻む外部キーの実効名)」）。
  - 取り下げと輪：取り下げた項目は周をまたいで持ち、次の周の選択から除いて選択からやり直す（周の数は選んだ項目の数 + 1 までで、超えたら例外）。警告の並びは選択の名指し → 評価の規則 → 取り下げの名指し（取り下げた順）、外した項目の並びは選択が外した項目 → 取り下げた項目。
- 壊すと：位置の状態の当て方を誤ると、身元と残す外部キーが割れて前寄せと名指しが誤った答えになる。取り下げた後に選択からやり直さないと、取り下げる前に決めた判定（警告・外部キーの追加の並び）が見直されず、外した項目を最初から選ばない計画と食い違う（除外の不動点が破れる）。
- ガード：能力の組の網の関係 N4（歩きの終わりの状態＝違反の頭 `relation N4: end state:`・取り下げの名指しと位置＝`relation N4: withdrawal:`・前寄せの印・空振りの検査＝前寄せのある計画と、決定的な行の取り下げのあるケース）と関係 N3（取り下げのあるケースを含む除外の不動点。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」）・期待の行 `plan-move-first-pair-changes-of-both-ends-oracle-like`・`plan-move-first-not-null-on-child-of-retained-non-set-null-fk-stays-mysql`・`plan-move-first-key-drop-group-two-readded-keeps-one-rebuild-mysql-like`・規則 `sync-assessment-builds-warnings-only`（`Sync/Assessment/`・`Sync/StepPlanner.cs`・`Sync/State/ConstraintState.cs` に差分の項目の生成と複製が無い）・規則 `sync-post-sync-schema-single-source`・規則 `sync-live-schema-single-source`・規則 `mutation-safe-mode-jump-guards`。mutation 実証済み（断られ方の 4 種と条件・組・取り下げと輪）。

### 計画の評価の規則

置き場所は `src/QuickER.Provider/Sync/Assessment/`（名前空間 `QuickER.Provider.Sync.Assessment`・internal）。

- 項目を外さずに積む警告は、評価の規則（partial クラス `AssessmentRules` の `Warn*`・1 規則 1 ファイル＝`AssessmentRules.{規則}.cs` が原則。暗黙に外す一意制約の 2 規則〔列と一緒に消える・主キーが置き換える〕は `AssessmentRules.ImplicitUniqueConstraintDrops.cs` の 1 ファイル）が決める。規則は警告の並びを返すだけで、受け取ったものも警告を積む先も書き換えず、同期後の事実を自分で求め直さず（`PostSyncSchema.From` を呼ばない）、差分の項目を作らない。
  - 規則は 16 で、逐次 DDL の方言とテーブル再構築の方言の両方の計画に流す（方言で返すかどうかの門は規則の中。再構築の方言かは `AssessmentFacts.IsTableRebuildDialect`＝`TableRebuildDialects.Requires`）。
  - 計画の事実（`AssessmentFacts`＝周が止まったときの状態・選んだ項目の最終形の同期後の事実・DB の今の図・方言の宣言・計画の入力）だけを読む規則は 12：SET NULL を作れる方言の、NOT NULL の子の列への SET NULL の外部キーの追加（`WarnSetNullForeignKeysOnNotNullColumns`。読むのは周が止まったときの状態）・DB にある SET NULL の外部キーの子の列の NOT NULL 化・一意制約の削除が外部キーを壊しうる・足す外部キーの参照先が候補キーでない・SET DEFAULT と NOT NULL の子の列・ドットを含む表名・既定値のある列の型の種類の変更・説明の表せない文字・足す NOT NULL の日時の列が使えない日時で埋まる見込み・選んだ外部キーの追加の型の答えが受けるとも断るとも言えない組（`WarnSelectedForeignKeysWithUncertainTypes`）・同期後に両端の型が並べられなくなる DB の外部キー（`WarnLiveForeignKeysWithPostSyncTypeMismatch`。再構築の方言では返さない＝外部キーの宣言を残したまま表ごと作り直すので、外し直さない外部キーとして名指しする対象が無い）・テーブル再構築で候補キーを失う DB の外部キー（`WarnForeignKeysLosingCandidateKeyByTableRebuild`。主キーを変える表を参照し、参照先の列が同期後に候補キーでなくなる外部キー。再構築の方言でだけ返す＝逐次 DDL の方言は同じ外部キーを外して付け直し、その見込みを `WarnDetachedForeignKeysAtRisk` が名指しする）。
  - 組み立ての結果も読む規則（`PlanAssessment`＝計画の事実に `StepSchedule` を添えたもの）は 4 つ：列と一緒に消える一意制約と、主キーが置き換える一意制約（暗黙の理由がその 2 つの、選んだ項目の最終形の一意制約の削除の項目を写した文 `StepSchedule.SelectedUniqueConstraintDrops` 1 つにつき 1 件。表・名前・構成列は文の値。組み立てた文の並びを読まないのは、再構築の方言ではその削除が再構築へ畳まれて文の並びに残らないため）・外れていなければならない DB の外部キーの付け直しの見込み（`WarnDetachedForeignKeysAtRisk`＝外し直しの宣言が答えた外部キーを DB の今の図の並びで見て、付け直せない SET NULL は `SetNullOnNotNullColumn`、同期後に型が食い違うものは何も返さず、候補キーを証明できないものは `ForeignKeyRebuildMayLoseCandidateKey`。再構築の方言は宣言を集めない＝`Required` が null なので何も返さない）・テーブル再構築が落とす属性（`WarnTableRebuildsDroppingColumnAttributes`＝組み立てた文のうち表を作るだけでない再構築の文と、文脈の `CREATE TABLE` の原文から）。宣言の答えは組み立ての結果の `StepSchedule.Required` に載る。
- 規則の並びは規則の表（`AssessmentRules.All`）が持ち、規則を呼ぶのは規則の表を順に流す `AssessmentRules.Assess` だけ。並びは仕様で、警告の並びは表の順と、規則が返した並びで決まる。周の直後の SET NULL の警告は、列と一緒に消える一意制約の警告より前に積む。再構築の 2 つの規則は表の末尾に「落ちる属性 → 候補キー」の順で置く。
- 計画の警告の並びは、選択の名指し（選んだ項目を外す規則の取り下げ）→ 評価の規則（表の順）→ 取り下げの名指し。
- 積むのは `AssessmentRules.Add` の 1 か所。同じ値の警告を重ねるかは警告の種別で決まる：`SetNullOnNotNullColumn`・`ForeignKeyColumnTypeMismatch`・`UniqueConstraintRebuildKeptForForeignKey` は、どの規則（選んだ項目を外す規則を含む）が積んだものでも同じ値が既に在れば積まない（実行の確認の箇条書きに同じ行を 2 回出さない）。ほかの種別は、規則が返したとおりにそのまま積む。`UniqueConstraintDropMayBreakForeignKey` は規則が外部キーの身元ごとに 1 件だけ返し（同じ外部キーを支えうる一意制約を 2 つ外しても 1 件）、値では重ねない（値で重ねると、Detail が同じ文字列になる別の外部キーの警告が 1 件に畳まれる）。
- 壊すと：表から抜けた規則は一度も流れず、その警告が黙って消える。規則を呼ぶ所が増えると同じ警告を 2 回積み、積む順が割れる。重ね方を変えると、同じ値の警告が増えるか減る。
- ガード：`ParityTests` の行 `sync-assessment-rules-table-complete`（規則の形の `Warn*` の宣言〔引数は `PlanAssessment` か基底の `AssessmentFacts`〕と、規則の表の要素が、ファイルをまたいで多重集合で一致する。自己検査の行 `sync-assessment-rules-declarations-probe`・`sync-assessment-rules-entries-probe`）・`SourceRuleTests` の規則 `sync-assessment-rule-callers`（`AssessmentRules.Warn*` への参照は規則の表の初期化子だけ。例外の一覧は空。自己検査の行 `sync-assessment-rule-callers-forms`・`sync-assessment-rule-callers-inactive-branch`）・規則 `sync-assessment-builds-warnings-only`（`Sync/Assessment/` と `Sync/StepPlanner.cs` に、差分の項目の生成と複製が無い。自己検査の行 `sync-assessment-builds-warnings-only-forms`・`sync-assessment-builds-warnings-only-inactive-branch`）・規則 `sync-post-sync-schema-single-source`（評価のフォルダで同期後の事実を求め直すと赤）・期待の行 `plan-warning-order-set-null-add-before-unique-dropped-with-column`（周の直後の SET NULL の警告が、列と一緒に消える一意制約の警告より前）・`plan-warning-unique-drop-may-break-fk-named-once-for-two-dropped-uniques`（同じ外部キーの 2 件目を返さない）・`plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk`（Detail が同じ文字列の別の外部キーは 1 件ずつ）・`plan-warning-order-rebuild-dropped-attributes-before-candidate-key-loss`（再構築の 2 つの規則の表の順）・`plan-rebuild-attribute-warns-dropped-column-attributes`・`plan-rebuild-attribute-no-warning-for-create-only`（落ちる属性の規則。種の網は `CREATE TABLE` の原文を持たないので、この 2 つの行だけが守る）・`parity:sync-assessment-rules-table-complete`・`rule:sync-assessment-rule-callers`・`rule:sync-assessment-builds-warnings-only`。
