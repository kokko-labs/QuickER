# QuickER.Provider の詳細：DB が断る変更

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

DB が断ると分かっている変更を、計画は外さない。断られる追加は初めから選ばない形にし、選ばれていれば「このままでは止まります」と知らせて、そのまま流す。
計画が外すのは、前提が欠けて文が成り立たない項目と、流すと利用者の物を黙って壊すか失う項目だけ（`src/QuickER.Provider/CLAUDE.sync-selection.md`「除外の周」）。
利用者に見える約束は `docs/database.md`（.ja）「Changes the database does not accept」。

### 初めの選択（InitialSelection）

- 差分は追加を全部選んだ形で返す。`InitialSelection.Apply` が、既定のまま流すと DB が断る追加（表・一意制約・外部キー）の選択を外し、理由（`SchemaDiffItem.Holds`）を付ける。呼ぶのは、差分を作った直後に 1 回だけ。
- 理由は 6 種（`SelectionHoldReason`）：残る制約が名前を使う・この同期の後に空く名前・同じ定義の外部キーが在る（Oracle）・型の組を断る・付いても親と同じ値の行を断ることがある・SET NULL の子の列が NULL を持てない（SQL Server・MySQL）。
- 判定（`Sync/Selection/SelectionHolds.cs`）は、除外の規則と同じ状態（`SelectionState`）を読む。どの項目の選択も変える前の既定の選択から決める（外した項目が、ほかの項目の答えを変えない）。
  - 名前が重なるかは `SyncDialectCapabilities.ConstraintNamesCollide`、残る一意制約・外部キーは `RemainingLiveConstraints`、図に入らない制約と作る側の名前は `ConstraintNameHolders`（「DB にある制約の名前との重なり」）。
  - 型と NULL の可否は `ForeignKeyAdditions`。必ず断られる変更の判定と共有する（次の節）。
- 初めから選ぶまま残す形：図の中の 2 つの制約どうしの名前の重なり（図を直すほかに通す道が無い）・型の組の答えが「分からない」の外部キー（評価の規則 `WarnSelectedForeignKeysWithUncertainTypes` が注意で知らせる）。
- 待つ相手（`SelectionHold.WaitsFor`）は、一緒に選ぶと理由が無くなる変更。候補（`ReleasingChanges`）を短い組から足して判定し直して決める。
- 選択が変わるたびに、画面は `InitialSelection.ItemsToFollow` を読み、理由が全部無くなった追加を選ぶ。利用者が外した項目は選ばない。逆向き（理由が戻ったときに外す）は作らない。
- 壊すと：名前を保って制約を別の表へ移した図・外部キーの名前だけを変えた図・型の違う外部キーを足した図を、何も触らずに流した同期が必ず止まる。暗黙コミットの方言では前の文が残る。
- ガード：期待の行 `initial-selection-*`・網の関係 N6（DB の事実だけから判定する。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「能力の組の網」）・画面の連動は `Ai/DbImportSync` の行 `sync-dialog-waiting-*` と組の不変条件 27。

### 外部キーを足す文の型の答え

- 足す文の答えは既定値なしの宣言 `DifferingForeignKeyTypesOnAddition`（読むのは `SyncDialectCapabilities.ForeignKeyAdditionVerdictOf`）で、5 つ（`ForeignKeyAdditionVerdict`）：受ける（親と同じ値の行も入る）・後の行を断ることがある（Oracle の長さの違う CHAR・NCHAR）・今の行も断ることがある（MySQL の桁の違う小数など）・断る・分からない。
  - 出典は実測で、方言の `OnAddition`（`MySqlForeignKeyTypes`・`OracleForeignKeyTypes`・`PostgreSqlForeignKeyTypes`）の remarks にある。SQL Server は違う型をどれも断り、SQLite はどれも受ける。
  - 外部キーを張ったまま列を変える文の答え（`IncompatibleForeignKeyTypeVerdict`）とは別。Oracle の N 付きの型と N の無い型は、足す文だけを断る。
- 外して付け直してよいのは、受けると、後の行を断ることがあるの 2 つだけ（`SyncDialectCapabilities.CanReaddForeignKeyTypes`）。付け直せない外部キーは外さない（`PlanFacts.CannotReaddWithPostSyncTypes`）。
  - 今の行も断ることがある組・分からない組まで付け直すと、付け直しが断られて、暗黙コミットの方言で外部キーが消えたまま残る。
- 数えない組：両端の型がこの同期で変わらず、DB の外部キーが同じ組を持つもの（DB が受け入れている）。
- 慎重な側に置いた組：MySQL の、格納のバイト数が同じ小数・日時・時刻と、先頭から同じ並びの enum は行も入るが、「今の行も断ることがある」と答える（選べば付く）。
- ガード：実測の表 `SyncForeignKeyAdditionFacts` と照らす `SyncPlanFuzzOracleTests.ForeignKeyAdditionOracle_FollowsMeasuredFacts`・`SyncPlanFuzzOracleTests.ProductAdditionVerdict_ForMeasuredAdditions_IsNeverLessCautious`・期待の行 `plan-fk-addition-*`（網と実 DB）・`SyncDialectCapabilitiesNoDefaultsTests`。

### 必ず断られる変更（RefusedChanges）

- 計画は、選んだ変更のうち DB が必ず断るものを `SyncPlan.RefusedChanges` に持つ。計画からは外さず、文も流す。判定は `Sync/Assessment/RefusedChanges.cs` の 1 か所で、文の並びを歩き、文を流す時点の状態と比べる。
- 理由は 8 種（`RefusedChangeReason`）：名前が在る・同じ定義の外部キーが在る・型の組を断る・SET NULL の子の列・主キーへ入れられない計算列・残す外部キーに断られる列の変更・残す外部キーに断られる主キーの解除・残した古い側と名前が重なる。
- 答えるのは断ると測った形だけ。断るか分からない形（候補キーを証明できない外部キー・一意制約の削除・既存の行・長さの上限・索引や CHECK の名前）は、理由を前もって言わない。測っていない型の組は警告（`SelectedForeignKeyTypesUncertain`）が受け持つ。
  - MySQL の同じ表の外部キーと一意制約の同じ名前は、DB の索引で答えが変わるので、注意（`ForeignKeySharesUniqueConstraintName`）だけにする。
  - 残す外部キーに断られる主キーの解除（`PrimaryKeyHeldByForeignKey`・1553）は MySQL でだけ答える。図に入らない索引も代わりになるので、取込が主キーのほかの索引の先頭の列（`SchemaImportResult.IndexLeadingColumns`）を持ち帰り、外部キーの列で始まる索引が 1 本も無いときだけ名指しする。
    - 名指しが漏れる形：外部キーの列で始まる索引はあるが、代わりにならない（先頭の列だけが同じ・式の索引）とき。索引を読めなかったとき（`null`）も名指ししない。どれも外した制約は流す前の知らせにある。
    - 列名は大文字小文字を無視して比べる。索引の事実は、文の並びにも前寄せにも使わない。
    - ガード：期待の行 `realdb-mysql-held-primary-key-*`・`plan-mysql-held-primary-key-without-index-facts`。台帳の項目 `dn4-primary-key-held`。
  - 残す外部キーに断られる列の変更は、暗黙コミットの方言でだけ答える。SQL Server・PostgreSQL は `ForeignKeyColumnTypeMismatch` の警告が知らせる。
- 暗黙コミットの方言（MySQL・Oracle）の並び：
  - 先頭に置いても必ず断られる文の最初の 1 つを、計画の先頭へ移す。相手がこの同期で作る表・制約なら、相手を作る文も一緒に移す。
  - 先頭では通りうる外部キーの追加（型・SET NULL・相手が途中でできる）は、外部キーの追加の最後へ移す（`MoveForeignKeysLast`）。名前を一意制約と分け合う MySQL の新しい外部キーも同じ。作り直しは移さない。
  - 移さないと、断られる文より前に外した制約が外れたまま残る。
- 作り直しの新しい側が必ず断られるなら、古い側を外さない（`KeptReplacements`）。古い側を外した後の状態で判定するので、同じ名前・同じ定義の作り直しは今までどおり外して付ける。
  - 新しい側が「分からない」で、古い側も同期後の型では付け直せず、名前が重なる作り直しも、古い側を残す。名前が重ならなければ、残すと 2 本になるので外す。
- 壊すと：断られる変更が知らされずに同期が止まるか、通る変更を「止まります」と偽って知らせる。古い側を外すと、暗黙コミットの方言で制約が消えたまま残る。
- ガード：期待の行 `plan-refused-*`・`plan-kept-old-side-*`・`plan-shared-name-fk-*`（網と実 DB。行は `Refused` の面で理由ごとに全部を書く）・静的な規則 W9（名指しと DB の事実を 2 方向に照らす。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.static-rules.md`「静的な規則」）。mutation 実証済み（理由を 1 種ずつ消す・先頭へ移さない・最後へ移さない・古い側を残さない）。

### 計算列を主キーへ入れる変更

- 計算列を新しく主キーへ入れる変更を DB が受けるかは、既定値なしの宣言 `ComputedColumnInPrimaryKey`（Accepted＝PostgreSQL・Oracle・SQLite〔作り直しが生成列を普通の列にする〕・RefusedWhenNullable＝SQL Server の 8111・Refused＝MySQL の仮想の生成列の 3106）で決め、`PlanFacts.ColumnsRefusedInPrimaryKey` が答える。DB の今の主キーに在る計算列は数えない。
- MySQL の生成列が仮想かは、取込が計画の文脈へだけ持ち帰る（`SyncPlanContext`。読み分けの式は `MySqlSchemaImporter.IsStoredGeneratedSql` の 1 か所）。図・差分・DDL・画面には出さない。
- 主キーに入る計算列には NOT NULL 化の列の変更を足さない（「主キーの同期」）。
- 壊すと：断る変更を知らせずに流して、MySQL では主キーが消えたまま残る。永続の生成列まで断るとみなすと、通る変更を「止まります」と偽って知らせる。
- ガード：期待の行 `plan-pk-change-onto-computed-column-*`（網と 5 方言の実 DB。受ける方言は NOT NULL 化の列の変更を持たない）・`plan-pk-change-keeping-computed-key-column-is-not-excluded`・静的な規則 R14・生成器の水準 `pk-onto-computed`・`SyncDialectCapabilitiesNoDefaultsTests`。

### 一緒に選べば通る変更（PassingCompanions）

- 画面と保存する SQL は `SyncPlanner.ExplainRefusedChanges` を読む。断られる変更ごとに、理由と、一緒に選ぶと断られなくなる変更（`StoppingChange.PassesWith`）を返す。断られる変更が無ければ、計画を 1 回も作り直さない。
- 答えは、候補（`ReleasingChanges`。初めの選択の待つ相手と同じ集め方）を足して計画を作り直し、その理由が消えて、ほかの変更に新しい断りが出ないことを確かめたものだけ。確かめられなければ空を返す（通らないものを勧めない）。
- 探す手間に上限がある（`PassingCompanions.WorkLimit`）。計画 1 回の手間を（DB の表の数＋50）×（選んだ変更の数＋50）と数え、合計が上限を超えたら、全部の変更の `PassesWith` を `null` にする。
  - 空は「調べて無かった」、`null` は「調べていない」。一部だけを出すと、出なかった変更が「無い」と読める。
  - 時間でなく手間で切るのは、同じ図と選択からいつも同じ答えを出すため。
  - 断られる変更と理由は、上限に依らず全部を返す。
- 壊すと：上限が無いと、表 300・断られる変更 50 件の MySQL の同期で、確認を出すまでに 20 秒ほど掛かる。
- ガード：網の関係 N7・期待の行 `plan-refused-additions-within-companion-search-limit`・`plan-refused-additions-beyond-companion-search-limit`（上限の内と外）・`plan-refused-addition-names-changes-needed-together`。計画を作り直す入口は `SyncPlanner.BuildSelected` の 1 か所（ソースの規則。「逐次 DDL の組み立て」）。
