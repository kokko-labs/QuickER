# QuickER.Provider の詳細：項目を外す規則

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 選んでいない変更を前提にする項目

- 外部キー・一意制約・主キー・説明の追加が選んでいない表・列の追加を、列の NULL 許容化が選んでいない主キーの変更を前提にするとき、`SelectionRules.ExcludeItemsRequiringUnselected` がその項目を外し、`SyncPlanWarningKind.SelectedItemRequiresUnselectedItem`（Detail＝「対象 (足りないもの)」）で実行確認に出す。
  - そのまま実行すると、逐次 DDL は存在しない表・列を参照して失敗し、SQLite の再構築は部分的な主キー・存在しない表を指す外部キーのまま成功する。
- 一意制約の追加・作り直しが、同期後も残る live の一意制約と同じ列の並びなら、その一意制約の変更を前提にするものとして外す（「一意制約の差分」）。
- 依存先を自動で選ばない（利用者が選ばなかった変更、特に破壊的な変更を入れることになる）。
- 外部キーの作り直しは展開する前に判定する（削除と追加をまとめて外す＝削除だけが走らない）。
- 型の変更も含む列の NULL 許容化は、NULL 許容化だけを外して型の変更は残す。
- 外した選んだ項目は警告と一緒に `SyncPlan.ExcludedItems` へ積む（積むのは取り下げを当てる `SelectionWithdrawals.Apply` と、前寄せの組から取り下げた項目を末尾に足す計画器）。同期計画の総当たりは外した項目をこの一覧で引く。
- 選んだ外部キー・一意制約の追加・作り直しの名前が、同期後も残る DB の制約（選んだ削除・作り直しで外れず、表・構成列も消えないもの）と、方言の名前の範囲と大文字小文字の扱いで重なる（`SyncDialectCapabilities.ConstraintNamesCollide`。比べ方は `src/QuickER.Dialects/CLAUDE.md`「制約名の大文字小文字（ConstraintNameCasing）」）なら、その制約の削除を前提にするものとして外す。同じ定義の外部キーを 2 本持てない方言（`AllowsDuplicateForeignKeyDefinitions` が偽＝Oracle の ORA-02275）では、子の表・親の表・列の組の集合が同じ残る外部キーも前提にする。Detail の括弧は「残る制約の表.名前」。判定は `RemainingLiveConstraints` の 1 か所で、一意制約の列集合の重なり（`RemainingLiveUniquesOn`）と同じ流れに置く。
  - 計画が作る外部キーどうしの同じ定義は、同じ同期の名前の重なりと同じ規則（`SelectionRules.ExcludeItemsWithCollidingConstraintNames`）が外す。残すのは作り直し（外すと DB の外部キーが消える）、同じ種類なら名前（DDL が付ける実効名。名前の無い外部キーは合成した既定名）の序数の順で先のもの。図の並びと選んだ順には依らない。名指しは `SyncPlanWarningKind.DuplicateForeignKeyDefinition`（Detail＝「外した外部キー (残る外部キー)」）。参照アクション・列の組の並びの違いは同じ定義に数え、列の組の相手が違えば別の定義とする。
    - 壊すと：Oracle で 2 本目が ORA-02275 で断られ、作り直しが 2 本目なら、先に外した外部キーが DB から消えたまま残る。
    - ガード：期待の行 `plan-same-definition-fk-*`（網・5 方言の実 DB）。台帳の項目 `m7-sn2`。
  - 差分の既定の選び方は追加を選び、削除を選ばない。名前を保って制約を別の表へ移した図（Oracle では名前だけを変えた外部キー）をそのまま流すと、追加が名前の重なり（SQL Server 2714・MySQL 1826・PostgreSQL 42P07・Oracle ORA-02264）か定義の重なり（ORA-02275）で断られ、暗黙コミットの方言では前の文が適用されたまま残る。
  - 追加する表の一意制約も同じ判定で数え、重なれば表の追加を外す（`SelectionRules.ExcludeTablesWithCollidingConstraintNames`＝列の無い表の追加の除外と同じく依存の除外より前の段。外した表を前提にする項目は依存の除外が外す。主キーと同じ列の一意制約を持てない方言で表の作成が省く一意制約は数えない）。表の名前を変えて古い表の一意制約の名前を引き継ぐ図を、古い表の削除を選ばずに流す形。
  - 主キーなど、図に入らない制約の名前はここでは数えない（「DB にある制約の名前との重なり」）。
  - 名前の範囲はどの方言もスキーマの中だけなので、足す制約の表と残る制約の表のスキーマ（最初の `.` で分けた部分＝`SchemaQualifiedName`・比べ方は `SchemaNames`）が違えば重ならない（`ConstraintNamesCollide` の入口の 1 か所で、範囲の 4 つの腕と同じ表の判定より前）。修飾の無い名前は既定値なしの宣言 `UnqualifiedTableSchema` のスキーマ（SQL Server は `dbo`・PostgreSQL は `public`）とみなし、宣言が null の方言（Oracle・MySQL＝接続先のスキーマの名前を図が持たない・SQLite）は修飾の無い名前をどのスキーマとも同じとみなす（修飾した名前どうしだけをスキーマの名前で比べる）。
    - 壊すと：別のスキーマの表にある同じ名前の一意制約・外部キーとの重なりを理由に、DB が受ける外部キー・一意制約の追加と作り直し、表の追加を外して名指しする（4 回目の効果測定の 4PB2）。
    - ガード：期待の行 `plan-name-collision-*-other-schema-*`（網・5 方言の能力）・`plan-name-collision-uq-moved-within-schema-spelled-in-other-case-*`（スキーマの名前は `SchemaNames` の規則で比べる）・`realdb-name-collision-*-in-other-schema-*`（実 SQL Server）・証人の `realdb-name-collision-same-names-in-other-schema-are-accepted`（PostgreSQL・MySQL・Oracle の実 DB）・静的な規則 W3 と生成器の水準 `other-schema-named-constraint`・`SyncDialectCapabilitiesNoDefaultsTests`。
  - 選んだ主キーの変更が置き換える一意制約（主キーと同じ並びの一意制約を持てない逐次 DDL の方言＝Oracle）は、同期が暗黙に外すので残る制約に数えない。判定は暗黙の削除（`PostSyncDifferenceItems.InjectUniqueConstraintsReplacedByPrimaryKey`）と同じ述語（`PostSyncDifferenceItems.ReplacesUniqueConstraintsWithPrimaryKey`・`PostSyncDifferenceItems.IsReplacedByPrimaryKey`）。数えていたため、主キーを一意制約の列へ移し、同じ名前の一意制約を別の表へ足す同期が、暗黙に外すと告げる一意制約の削除を前提にする追加として外された。ガード：期待の行 `plan-name-collision-unique-named-like-unique-replaced-by-pk-pk-change-and-add`・`plan-name-collision-unique-named-like-unique-replaced-by-pk-all-selected`（網・5 方言の能力）。
  - MySQL（`ConstraintNameScope.ForeignKeysInSchemaAnyInTable`）は、同じ表の外部キーと一意制約の名前を重なるとみなす。外部キーの列に索引が無ければ DB が外部キーと同じ名前の索引を作り、一意制約の索引の名前とぶつかる（1061）。限界：外部キーの列を先頭に持つ索引が既にあれば DB は索引を作らず名前を共有できるが、取込が一意でない索引を持たないので判定できず、実際には通る同期（外部キーの列に一意制約がある表への同じ名前の外部キーの追加など）も外して名指しする。ガード：期待の行 `realdb-name-collision-fk-named-like-unique-on-other-column-of-same-table-default-selection`・`realdb-name-collision-unique-with-excluded-key-column-drop`（MySQL の実 DB）。
  - 名前の重なる表の追加と依存の除外は、ほかの除外と一緒に、何も外れなくなるまで繰り返す（`PlanSelection.ExcludeUntilStable`。次の節「除外の周」）。名前の重なりの判定は選んだ表・列の削除で消える制約を数えないが、その削除自身が依存の除外で外されうる（主キーの変更を選ばない主キーの列の削除）。1 回で止めると、外された削除の制約が残るのに、その名前と重なる追加が外されずに断られる。周の数が選んだ項目の数を超えたら例外。ガード：期待の行 `realdb-name-collision-new-table-with-excluded-key-column-drop`・`realdb-name-collision-unique-with-excluded-key-column-drop`（網と 5 方言の実 DB）。
  - ガード：期待の行 `plan-name-collision-*`（網・5 方言の能力）・`realdb-name-collision-*`（5 方言の実 DB）・静的な規則 R4・R12（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「静的な規則」）・生成器の水準（必須の形 `fk-moved-to-other-child`・`fk-rename`・`unique-moved-to-other-table`・`new-table-takes-released-name`）・`DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations`・期待の行 `plan-name-collision-*`（`plan-name-collision-unique-named-like-unique-replaced-by-pk-*`・`plan-name-collision-*-other-schema-*` を含む）。
- 固定は期待の行 `plan-dependency-*`・`plan-rebuild-fk-to-unselected-new-table-is-excluded-with-warning`・実 DB の行（`realdb-fk-add-on-unselected-new-column-skipped-with-warning`・SQLite の `realdb-pk-on-new-column-without-add-column-is-excluded`／`realdb-pk-on-new-column-with-add-column-applies`・`realdb-fk-to-unselected-new-table-skipped-with-warning`）・`SchemaSyncWarningTextTests`（警告の全種別に実行確認の文言がある）。mutation 実証済み。

### DB にある制約の名前との重なり

- 図に入らない DB の制約の名前を取込が持ち帰り、同じ名前の制約を作る項目を計画から外して名指しする（`SelectionRules.ExcludeItemsWithHeldConstraintNames`。`EachRound` の `ExcludeTablesWithCollidingConstraintNames` の直後）。重なるかは `SyncDialectCapabilities.ConstraintNamesCollide` だけが決める。
- 相手は `SyncPlanContext.UnmodeledConstraintNames`＝次の 2 つの和。`SyncPlanContext.FromImport` だけが作る。
  - 主キーの実際の名前（`SchemaImportResult.PrimaryKeyNames`。`required` なので、方言が書き忘れるとビルドで止まる）。名前を持たない MySQL・SQLite は空を明示する。
  - 取込が図へ入れなかった制約（無効化された制約・範囲の外か取り込まない表を参照する外部キー）。取込の警告から `SchemaImportWarnings.ExcludedConstraintNames` で引き、方言ごとに別の一覧を持たない。
- 足す既定の主キー名は、同期の後も残る図の一意制約・外部キー（`RemainingLiveConstraints.Colliding`）とも比べる。足す一意制約・外部キーと、残る一意制約・外部キーの重なりは、上の節「選んでいない変更を前提にする項目」が外す（削除を選べば足せるので、名指しが違う）。
- DB にある主キーは、変えても外して付け直しても今の名前のまま付く。DB が自動で付けた名前（Oracle の `SYS_C…`・SQL Server の `PK__…`）も同じ。既定名で付けるのは、同期が作る表の主キーと、主キーの無い表へ足す主キーだけ。名前を答えるのは `PostSyncPrimaryKeyNames` の 1 か所で、付ける文と、この節・次の「図の中の制約名の重なり」の判定が同じ答えを読む。
  - 主キーが使い続ける名前を、同じ同期でほかの制約へ付ける項目は外して名指しする。主キーを外す文と付ける文の間にだけ空く名前なので、先に付けると主キーが戻せない。
  - 壊すと：既定名で付け直すと、列の型を変えただけで主キーの名前が変わり、その名前で書いた利用者のスクリプトが止まる。
  - ガード：能力の組の網の最後の状態の検査（関係 N5）・ソースの規則 `rule:sync-primary-key-name`。
- 列の変更でキーの制約の外し直しを要する方言（`AlterColumnRequiresKeyConstraintRebuild`＝SQL Server）の主キーの列の変更は、計画が主キーを外して付け直すが、今の名前で付けるので、主キーを作る項目に数えない。その名前は、DB にある名前としてほかの項目に数える。
- いつの DB と比べるかは文の順で決まる。選んだ削除で消える表の制約は数えない（表の削除が先頭の側にある）。選んだ主キーの変更が外す主キーは、表の追加にだけ数える（表の追加 → 主キーを外す → 主キー・一意制約・外部キーを付ける、の順に流れる）。図の表が主キーの列を持たない主キー（Oracle の無効化された主キー）も、主キーの変更が外すので同じに数える（主キーを外す文は実行時にカタログから名前を引き、状態を見ずに外す）。
  - 主キーを付ける変更は、無効化された主キーの名前も使い続ける。その名前をほかの表の制約へ使う変更は、主キーの変更と一緒なら計画が作る制約どうしの重なりとして外れる。
  - 壊すと：無効化された主キーのある表へ主キーを付ける変更を、DB が受けるのに外す。
  - ガード：期待の行 `plan-disabled-primary-key-*-oracle`（網・実 Oracle）・静的な規則 W6。台帳の項目 `m7-sn1`。
- 名指しは 2 種類で、Detail は「重なる制約名 (DB でその名前の制約を持つ表, …)」。周が止まった後に `SettleHeldConstraintNameWarnings` が決め直す（周の中で決めると、主キーの変更が後の周で外れたときに、最後の計画と食い違う）。
  - `ConstraintNameFreedByThisSync`：表の追加で、相手がどれもこの同期の外す主キーで、同じ名前を付け直す項目が無い（次の同期で足せる見込み）。
  - `ConstraintNameHeldInDatabase`：それ以外。
- 主キーの実際の名前は、名指しと、付け直す文の名前のほかに使わない。図に保存せず、差分に出さず、DDL に書かない（主キーを外す文は実行時にカタログから名前を引く）。
- 壊すと：SQL Server・PostgreSQL・Oracle の主キー、MySQL を含む 4 方言の外部キーで、名前の重なりを DB が断る。暗黙コミットの方言（MySQL・Oracle）では前の文が適用されたまま残る。表の追加に外す主キーを数えないと、同じ同期の中で必ず断られる。
- 残余：取り込まない表の制約・索引・CHECK 制約・既定値の制約の名前は比べない。Oracle で主キーを外しても同じ名前の索引が残る形は、次の同期も断られる。
- ガード：期待の行 `plan-held-constraint-name-*`（網・5 方言の能力と実 DB の段）・生成器の水準（必須の形 `held-constraint-name`）・静的な規則 R4（外し足りない）と W6（外しすぎと種類の誤り。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.static-rules.md`「静的な規則」）。

### 図に入らない制約に断られる変更

- 図に出ないのにキー・列・表の文を DB に断らせる制約（`UnmodeledConstraint`）を取込が持ち帰り、断られる項目を計画から外して名指しする（`SelectionRules.ExcludeChangesBlockedByUnmodeledConstraints`・`SyncPlanWarningKind.BlockedByUnmodeledConstraint`・Detail は「対象 (制約, …)」）。
- 埋めるのは Oracle（無効化された主キー・一意制約・外部キーと、ほかのスキーマの表の外部キー）と MySQL（ほかのデータベースの表の外部キー）の取込だけ。ほかの 3 方言は空：SQL Server・PostgreSQL は断られれば外した制約も巻き戻る。
- 外す項目：
  - 図に無い外部キーを支えるキーを外す項目（主キーの変更・一意制約の削除と作り直し・主キーが置き換える一意制約・構成列の削除）。支えるかは `ForeignKeySupportAfterKeyDrop` の宣言で決め、支えるキーがほかに残れば外さない。
  - 図に無い外部キーが参照する表の削除と列の削除。自分の表を参照するだけの外部キーは、表の削除では数えない（表と一緒に消える）。
  - 参照する列の型の変更（`AlterColumnRequiresForeignKeyRebuild` の方言＝MySQL だけ。外部キーを張ったまま伸ばせる変更は `WidensForeignKeyColumnInPlace` で除く）。
  - 2 列以上の無効化された制約の構成列の削除（1 列の制約は列と一緒に消える）、無効化された主キー・一意制約と同じ列の並びのキーの追加、同じ定義の外部キーの追加。
- 両端の表を一緒に消す同期でも、参照される表の削除を外す（表を消す順は図に無い外部キーを知らない）。子の表が消えた次の同期で消せる。
- 残余：子の表への権限が無い利用者にはカタログが外部キーを見せないので、名指しできず DB が断る。取り込まなかった自分のスキーマの表が持つ有効な外部キーも数えない。
- 壊すと：Oracle の ORA-02273・ORA-02449・ORA-02261・ORA-12991・ORA-12992、MySQL の 1553・3730・3780 で文が断られ、その前で外した外部キーが名指しされずに消えたまま残る。
- ガード：期待の行 `plan-disabled-constraint-*`（網と実 Oracle）・`plan-outside-foreign-key-*`（網と実 DB の Oracle・MySQL。`keeps-` で始まる形は外さない対照）・`SchemaSyncWarningTextTests`。

### 除外の周

- 計画が選んだ項目を外す規則（`Sync/Selection/` の partial クラス `SelectionRules` の `Exclude*`・1 規則 1 ファイル＝`SelectionRules.{規則}.cs` が原則。作り直さない表を守る 2 規則〔取込が捨てた物・DB の外の定義〕は本体を共有するので `SelectionRules.RebuildsOfProtectedTables.cs` の 1 ファイル）は、何も外れなくなるまで繰り返す周（`PlanSelection.ExcludeUntilStable`）の中からだけ流す。
  - 規則はどれも同じ形（`SelectionRule`）：いま選んでいる項目の並びとその同期後の事実（`SelectionState`）と、除外の周で変わらない文脈（`SelectionContext`＝方言の宣言・計画の入力・live の状態・再構築の方言か・作り直さない表の一覧 2 つ・周の前の選んだ項目から決めた外部キーの組と列の集合）を受け取り、取り下げ（`Withdrawal`＝外す項目・名指しの警告の並び・あれば代わりの項目）の並びを返す。規則は受け取った並びも警告・外した項目の一覧も書き換えない。掛けるかどうかの門（方言・一覧が空か）は規則の中に置く。
  - 規則の並びは規則の表（`SelectionRules.cs` の静的な配列 `SelectionRules.BeforeRounds`・`SelectionRules.EachRound`）が宣言する。周は表を順に回し、規則が返した取り下げを次の規則の前に当てる（後ろの規則は前の規則が外した後の並びを受ける）。表を読むのは周だけ。
  - 当て方は `SelectionWithdrawals.Apply` の 1 か所：取り下げの順に、警告を並びの順に積み（同じ値の警告が既に積まれていれば積まない）、項目を外した項目の一覧へ積み、並びからその項目を落とす（代わりの項目があれば元の位置へ入れる）。警告の並びと外した項目の並びは、規則が返した取り下げの並びで決まる（列が残らない表の規則だけ表ごとにまとめた順・ほかは項目の順）。警告の無い取り下げは断る。
  - 代わりの項目を返すのは、選んでいない変更を前提にする項目の規則の 1 か所だけ（型の変更も含む列の変更は、元の項目を外し、NULL 許容化だけを外した複製を元の位置に残す）。
  - 列の無い表の追加（`ExcludeTablesWithoutColumns`）と、型の無い列を書く項目（`ExcludeColumnsWithoutType`＝`src/QuickER.Provider/CLAUDE.ddl-names.md`「型の無い列」）と、DB が主キーへ入れられない計算列を入れる主キーの変更（`ExcludePrimaryKeyChangesOntoComputedColumns`・「主キーの同期」）は、項目と DB の今の図だけで決まるので、周の前にこの順に 1 回だけ外す（`SelectionRules.BeforeRounds`）。
  - 周の中の順（`SelectionRules.EachRound`）：名前の重なる表の追加 → DB にある制約と名前が重なる項目（`ExcludeItemsWithHeldConstraintNames`＝「DB にある制約の名前との重なり」） → 計画が作る制約どうしの名前が重なる項目（`ExcludeItemsWithCollidingConstraintNames`。どちらも名前の範囲のある方言だけ＝`src/QuickER.Provider/CLAUDE.ddl-names.md`「図の中の制約名の重なり」） → 選んでいない変更を前提にする項目 → DB のビュー・トリガー・索引を壊す変更 → 位置で読み書きするビュー・トリガーの列の位置を動かす変更（`ExcludeChangesShiftingPositionalDependents`。判定器のある方言＝再構築の方言だけ）→ 列が残らない表の列の削除 → 取込が捨てた物のある表の作り直し → DB の外の物で作り直せない表の作り直し（この 2 つは再構築の方言だけ。本体は `ExcludeRebuildsOfProtectedTables`）→ 検査できない親のキーへの外部キー（`ExcludeForeignKeysToUncheckableParentKeys`。取込の事実 `SyncPlanContext.UncheckableParentKeys` のある方言＝SQLite だけ＝`src/QuickER.Provider.Sqlite/CLAUDE.md`「同期実行器」）→ 図に入らない制約に断られる変更（`ExcludeChangesBlockedByUnmodeledConstraints`。取込の事実 `SyncPlanContext.UnmodeledConstraints` のある方言＝Oracle・MySQL だけ＝「図に入らない制約に断られる変更」）→ 同期後に両端の型が食い違う外部キー（逐次 DDL の方言だけ）→ NOT NULL の列への SET NULL（作れない方言だけ） → 作り直さない表が断る型の列の追加（`ExcludeAddColumnsRefusedByTableTypes`。取込の事実 `SyncPlanContext.ColumnTypeRestrictions` のある方言＝SQLite の STRICT の表だけ＝`src/QuickER.Provider.Sqlite/CLAUDE.md`「STRICT の表への列の追加」）→ カタログが正しく返さない定義を書き直して壊す変更（`ExcludeChangesRewritingUnreadableColumns`。取込の事実 `SyncPlanContext.ColumnRewriteCheck` のある方言＝MySQL だけ＝`src/QuickER.Provider.MySql/CLAUDE.md`「カタログが正しく返さない定義」）→ 作る側が外れて、流すと一意性が消える項目（`ExcludeRemovalsLosingPromisedKeys`）→ 相手が外れた外部キーの組の残り（`ExcludeSplitForeignKeyReplacements`。この 2 つは「外す側と作る側に分かれた変更」）。
  - 同期後の事実は、周が状態（`SelectionState`）として規則へ渡し、規則は自分で求め直さない（`PostSyncSchema.From` を呼ばない）。状態は 1 つの並びに 1 つで、作り直しを展開しない並びの事実（`PostSync`＝`PlanStage.ExclusionRound`）・削除と追加へ展開した並びの事実（`ExpandedPostSync`＝`PlanStage.ExclusionRoundExpanded`）・同期後も残る DB の制約（`RemainingConstraints`＝展開した並びから）を、初めて読まれたときに作って覚える。周は、取り下げを当てて並びが変わるたびに状態を作り直す（取り下げが無ければ次の規則も同じ状態を読む）。周が止まったときの状態は、周の後の警告（`WarnSetNullForeignKeysOnNotNullColumns`）も読む。周ごとに 1 つへ寄せない（同じ周の後ろの規則が、前の規則が外す前の並びか事実で判定すると、外す項目が変わる。普段の網の 25,996 ケースのうち 20 ケースで計画が変わった）。取り下げのたびに表の先頭へ戻る形にもしない（名指しの理由が入れ替わるケースが出る）。
  - 規則の並びは仕様。1 つの項目が 2 つの規則に当たるときは、規則の表で前の規則が名指しし、後ろの規則はその項目を外した後の並びを受ける。警告と外した項目は、項目の並びではなく規則の表の順に並ぶ。
    - 前提の欠け → 列が残らない表：主キーの列ともう 1 本の列だけの表で両方の列の削除を選び、主キーの変更を選ばないと、主キーの列の削除だけが前提の欠けで外れ、もう 1 本の列の削除は残る（入れ替えると両方が「列が残らない表」で外れる）。
    - 前提の欠け → 型の食い違い → SET NULL：選んでいない変更を前提にする外部キーの追加は、両端の型が食い違っていても、子の列が NOT NULL の SET NULL でも、前提の欠けで名指しする。型の食い違いと SET NULL の両方に当たる外部キーの追加は、型の食い違いで名指しする。
    - 名前の重なる表の追加 → 前提の欠け：両方が同じ同期にあれば、警告と外した項目は名前の重なりが先。
    - SQLite で掛かる規則の並び（前提の欠け → DB のビュー・トリガー・索引を壊す変更 → 位置で読み書きする物の列の位置を動かす変更 → 列が残らない表 → 取込が捨てた物のある表 → DB の外の物で作り直せない表 → 検査できない親のキーへの外部キー）は、1 つの項目が 2 つの規則に当たる実 SQLite の期待の行が固定する（最後の 2 つは、索引の文に照合順序を書いた親のキーへの外部キーを既存の表へ足す行 `realdb-fk-to-external-collation-parent-*-existing-child-add-fk-is-blocked-by-index`＝子の表の作り直しを前の規則が名指しし、外部キーの規則は重ねない）（取込警告・作り直しを止める物・判定器は実 DB の取込からしか作れない）。ビューの規則は列が残らない表を数えないので、ビューの規則と列が残らない表の両方に当たる項目は無く、ビューの規則 → 取込が捨てた物のある表を行で流す。位置の規則はビューの規則が表の項目の一部を外した後の並びで判定する（列の数が変わって読めなくなる物は、先にビューの規則が名指しする＝期待の行 `realdb-view-compensating-change-across-tables-is-not-named-for-unrelated-break`）。
    - ビューの規則を前提の欠けの後に置くのは、作り直す表（判定器へ渡す集合）を、同じ周の前提の欠けが外す項目（選んでいない新しい表への外部キー・選んでいない列への主キーの変更）を除いた並びで決めるため。前に置くと、表を作り直す理由がその項目だけでも作り直しの形で試し、照合順序に頼る UPSERT のトリガーを壊れると数えて列の追加を外し、後の周で戻らない（4 回目の効果測定の 4PC1 の直し残し）。ガード：期待の行 `realdb-unselected-prerequisite-fk-add-column-is-not-judged-as-rebuilt`・`realdb-unselected-prerequisite-pk-change-add-column-is-not-judged-as-rebuilt`（実 SQLite）。ビューの規則が外した列の追加を前提にする項目は、次の周の前提の欠けが外す。DB のビュー・トリガー・索引を壊す変更の 1 つの取り下げが持つ警告の並び（索引 → ビュー → トリガー）も行が固定する。
  - 1 周目の呼び出しの並びは、除外を 1 回ずつ流すときと同じ。2 周目に入らない入力では、計画・警告・外した項目・並びは変わらない。
- 理由：どの除外の判定も、ほかの選んだ項目を材料にする（名前の重なりは選んだ削除と作り直しで消える制約を「残らない」と数え、依存の除外は選んだ追加と主キーの変更を「同期後に在る」と数える）。周の外で項目を外すと、その項目を数えた判定が古いまま残り、追加が名指しなしに DB で断られる。
  - 列が残らない表として外れた列の削除の一意制約と、同じ名前の一意制約の追加（SQL Server 2714・PostgreSQL 42P07・Oracle ORA-02264）。
  - 作り直さない表の主キーの変更が外れた後の、その新しい主キーを参照する別の表の外部キーの追加（SQLite の `foreign key mismatch`）。
  - 型の食い違いで外れた外部キーの作り直しの古い外部キーと、同じ定義の外部キーの追加（Oracle ORA-02275）。
- 止まる理由：どの除外も項目を外すだけで戻さない。周ごとに少なくとも 1 つ外したときだけ次の周へ進み、外すほど残る制約と足りない前提は増えるだけ。除外を足すときは、前の周の判定が後の周の除外で「外さなくてよかった」に変わらないことを確かめる。
- 先回りの並び（`PlanSelection.SettleMonotoneRules`）は、今の並びに、次の 3 つを除いた周の規則（`SelectionRules.MonotoneRounds`＝表の隣の 1 か所。表を書き下さない）を、周の本体（`PlanSelection.Rounds`）で何も外れなくなるまで当てた並び。除くのは、DB のビュー・トリガー・索引を壊す変更（`ExcludeChangesBreakingLiveDependents`）と、位置で読み書きする物の列の位置を動かす変更（`ExcludeChangesShiftingPositionalDependents`）と、計画が作る制約どうしの名前が重なる項目（`ExcludeItemsWithCollidingConstraintNames`＝重なる相手が外れると外さなくなる）。
  - 最終の計画の見込みで、最終の計画の並びを含むとは限らない。単調（選んだ項目が減るほど外す項目が増えるだけ）でない規則は 8 つで、除く 3 つのほかに、列が残らない表の規則（`ExcludeDropsLeavingNoColumns`＝列の削除が 1 つ外れると残りを外さなくなる）と、SET NULL の規則（`ExcludeSetNullForeignKeysOnNotNullColumns`＝子の列を NOT NULL にする主キーの変更が外れると外さなくなる）と、作るはずだった列の集合のキーを外す項目の規則（`ExcludeRemovalsLosingPromisedKeys`＝同じ集合を外す別の項目が先に外れると外さなくなる）と、図に入らない制約の規則（`ExcludeChangesBlockedByUnmodeledConstraints`＝同じ外部キーを支える別のキーを外す項目が外れてキーが残ると外さなくなる）と、読めない定義の規則（`ExcludeChangesRewritingUnreadableColumns`＝列の追加・削除が外れて動く列が変わると、列順の項目を外さなくなる。名前と作り直す表は変えない）が先回りの規則に残るため。作るはずだった列の集合の規則を除くと、その規則が後で外す主キーの変更を名前の重なりの規則が「残る」と数え、その既定の主キー名を使う別の表の制約を余計に外す。
  - 含まない例（SQL Server）：既定の主キー名が重なる主キーの変更 2 つと、その新しい主キーの列を子に持つ SET NULL の外部キーの作り直し。先回りでは外部キーが外れ、周では主キーの変更が重なりで外れて外部キーが残る。主キーを作りうる項目（表の追加・主キーの変更・列の変更）に限れば、総当たりでは最終の計画に残る項目が全部先回りに残る（網の関係 N4 が確かめる。証明ではなく、規則はこれに頼らない）。
  - ビューの規則と位置の規則は、判定器へ渡す作り直す表をほかの選んだ項目から求めるので、ほかの項目が外れると「外さなくてよかった」に変わりうる。そこで作り直す表だけを先回りの並びの作り直す表（`SelectionState.ProjectedRebuiltTables`＝`PlanSelection.RebuiltTablesAfterMonotoneRules`）で決める。試す項目・外す項目・名指しの順は今の並びのまま（規則の表と警告の並びの仕様を変えない）。
  - 作る制約どうしの名前の規則は、候補を外したときに生き残るかを、候補を除いた並びの先回り（`SelectionState.SurvivorsOfMonotoneRules`＝除く項目の集合ごとに 1 回だけ求めて状態が覚える）で試す（`src/QuickER.Provider/CLAUDE.ddl-names.md`「図の中の制約名の重なり」）。どの候補も先回りに残らない組では、重なる相手を全部外した並びの先回りも試し、残る候補があれば相手を外す。外した候補は、戻した並びの先回りで重なる組ができず、残っていた候補も消えないときだけ戻す。この規則は先回りを読むので、表に入れると周が自分を呼び返す。先回りが最終の計画を含むことには頼らない：止まった並びではどの規則も何も外さず、その並びの先回りは並び自身と同じなので、最後の周は残る候補を全部数える。途中の周で欠けた候補の重なりは、後の周が拾う。
  - ビューの規則と位置の規則が読む作り直す表（SQLite だけ）は、最終の計画の作り直す表を含む。列が残らない表の規則は、ビューの規則と位置の規則が原因の表の列の削除を全部外すので、同じ表の項目を取り合わない。SET NULL の規則（`SetNullRequiresNullableChildColumn` が偽）と、作るはずだった列の集合のキーを外す項目の規則（同じ表の外す側と作る側が一緒に外れる）は、SQLite では何も外さない。
  - ほかの規則は単調。作り直さない表が断る型の列の追加の規則は、作り直す表が減るほど外す列の追加が増え、外すのは作り直しにならない列の追加だけなので作り直す表を変えない。守る表の 2 規則は項目の種類だけで外し、ほかの項目に依るのは表の削除だけ（減ると外す項目が増える向き）。検査できない親のキーへの外部キーの規則は、取込の事実と項目そのものと DB の今の外部キーだけで外す（ほかの項目に依らない）ので、先回りの規則（`SelectionRules.MonotoneRounds`）に入る。
  - 写しの周は外した項目の名指しと外した項目を捨て、状態の決まり（状態は並びごとに 1 つ）を守る（遅延の事実として状態に置き、並びが変われば作り直される）。重さ：まず今の並びの作り直す表で判定器を試し、何も壊れなければ先回りの並びを作らない（作り直す表を減らしても壊れる物は増えない）。
  - 直さなかったため、守る表の主キーの変更（同じ周の後ろの規則が外す）を前提にする別の表の外部キー（次の周の前提の欠けが外す）がその表を作り直す唯一の理由のとき、1 周目に作り直しの形で試して列の追加を偽のトリガーの警告で外し、戻さなかった。
  - 残る限界（受け入れ）：ビューの規則が外す列の追加の列への外部キーが、その表を作り直す唯一の理由のとき。両方は流せず、列の追加をトリガーで・外部キーを前提の欠けで名指しする今の説明が成り立つ。
  - 周が止まったときの状態の作り直す表を、先回りの集合がどれも含むことを、実 SQLite の汎用の表明（`SyncPlanFuzzRunner.ProjectedRebuildProblems`・事実 `AssessmentFacts.LiveDependentRebuildProjections`）が確かめる。
  - ガード：期待の行 `realdb-protected-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt`・`realdb-externally-blocked-pk-change-prerequisite-fk-add-column-is-not-judged-as-rebuilt`・`realdb-fk-on-column-withdrawn-by-trigger-check-is-named-as-missing-column`（実 SQLite）・`SourceRuleTests`（規則 `sync-exclusions-inside-stable-loop`・自己検査の行 `sync-exclusions-inside-stable-loop-monotone-rounds`）・名前の規則が読む先回りは期待の行 `plan-default-pk-name-collision-returns-set-null-foreign-key`・`plan-diagram-constraint-name-set-null-foreign-key-and-foreign-key`・`plan-diagram-constraint-name-mismatched-foreign-key-and-foreign-key`・`plan-unique-replacement-key-kept-default-name-used`・`plan-unique-replacement-key-kept-default-name-used-held-by-foreign-key` と、網の関係 N4（先回りが主キーを作りうる項目を落とさない）。mutation 実証済み（先回りをやめる・写しから守る表の規則を外す・写しから前提の欠けを外す・先回りの集合を空にする）。
- 周の中で積む警告は、外した項目の名指し（取り下げの警告）だけにする。項目を外さずに積む警告は、周の後に、外し終えた項目で 1 回だけ決める。
  - NOT NULL の列への SET NULL は関数を 2 つに分ける。作れない方言（`SetNullRequiresNullableChildColumn`）で外す `ExcludeSetNullForeignKeysOnNotNullColumns` は周の中、作れる方言で警告だけを積む `WarnSetNullForeignKeysOnNotNullColumns` は周の後（展開の前）。判定の本体は `FindSetNullForeignKeysOnNotNullColumns` の 1 か所。
  - 警告だけの側を周の中へ置くと、警告した外部キーが後の周で別の理由で外れたとき、計画に無い外部キーの警告が残る。
  - 外す関数は `Exclude`、警告だけの関数は `Warn` で始める（ソースの規則がこの名前で見分ける）。
- 周の約束そのもの（外した項目を最初から選ばずに計画を作り直しても、新しく外れる項目が無い）は、能力の組の網の関係 N3 が、同期計画の生成器の除外の連鎖の水準（9 本目の乱数の列）の種と期待の行で見る（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」「生成器と方言の宣言」）。
  - 前寄せの中の取り下げ（`UniqueRebuildWithdrawal`）は周の外で起きるが、計画器は取り下げた項目を除いて選択（除外の周）からやり直すので、取り下げの前に決めた判定（警告・外部キーの追加の並び）は残らない（「位置の状態と歩き」）。除外の不動点（関係 N3）は取り下げのあるケースを含む製品の計画に掛かり、網の既知の失敗の一覧は空。
- ガード：能力の組の網の関係 N3（`SyncPlanCapabilityNetRunner.ExclusionFixedPointProblems`）・`SourceRuleTests` の規則 `sync-exclusions-inside-stable-loop`（範囲は Provider のプロジェクトの全体。`SelectionRules` の `Exclude*` への参照＝呼び出しとメソッドグループのうち、規則の表 2 つの初期化子の中でも `Exclude*` の中でもないものと、周の外の規則の表の読み。周そのもの（`ExcludeUntilStable`）は数えない。自己検査の行 `sync-exclusions-inside-stable-loop-forms`・`sync-exclusions-inside-stable-loop-inactive-branch`）・`ParityTests` の行 `sync-selection-rules-table-complete`（`SelectionRules` の規則の形の `Exclude*` の宣言と、規則の表 2 つの和の要素が、ファイルをまたいで多重集合で一致する。表に無い規則・2 回ある規則・規則の形でない要素を名指しする。読み取りの自己検査の行 `sync-selection-rules-declarations-probe`・`sync-selection-rules-entries-probe`）・規則 `sync-post-sync-schema-single-source`（規則のファイルで `PostSyncSchema.From` を呼ぶと、一覧に無い出現として赤。状態の 2 か所だけを一覧に載せる）・規則の並びと取り下げの当て方の期待の行（網で流れる）`plan-selection-order-pk-column-drop-is-named-as-missing-pk-change-and-other-drop-stays`・`plan-selection-order-fk-add-missing-column-and-type-mismatch-is-named-as-missing-column`・`plan-selection-order-fk-add-missing-prerequisite-and-set-null-on-not-null-is-named-as-missing-prerequisite`・`plan-selection-order-colliding-table-is-named-before-missing-prerequisite`・`plan-selection-order-fk-add-type-mismatch-and-set-null-on-not-null-is-named-as-type-mismatch`・`plan-selection-withdrawals-keep-item-order`（1 つの規則の取り下げは取り下げの順に当てる）・`plan-selection-replacement-keeps-its-position`（代わりの項目は元の位置に入る）・状態の作り直しの期待の行（網で流れる）`plan-selection-facts-follow-withdrawal-pk-change-excluded-keeps-set-null-fk-add`（外れた主キーの変更を、同じ周の SET NULL の規則も周の後の SET NULL の警告も NOT NULL 化に数えない）・`plan-selection-facts-follow-replacement-kept-not-null-excludes-set-null-fk-add`（代わりの項目に差し替えた後の並びの事実で判定する）・SQLite の規則の並びの期待の行（実 SQLite）`realdb-selection-order-key-column-drop-read-by-view-is-named-as-missing-pk-change`・`realdb-selection-order-drop-of-parent-read-by-view-of-import-discarded-table-is-named-as-view`・`realdb-selection-order-key-column-drop-on-import-discarded-table-is-named-as-missing-pk-change`・`realdb-selection-order-all-column-drops-on-import-discarded-table-are-named-as-left-without-columns`・`realdb-selection-order-rebuild-of-table-discarded-and-blocked-is-named-as-import-discarded`・`realdb-selection-warnings-view-then-trigger-for-one-item`・期待の行 `realdb-name-collision-unique-with-excluded-last-column-drop`（網と 5 方言の実 DB）・`realdb-rebuild-skipped-when-import-discarded-excludes-fk-requiring-its-pk-change`（実 SQLite）・`plan-type-mismatch-excluded-alter-keeps-live-fk-with-same-definition-as-added-fk`・`plan-type-mismatch-excluded-add-with-same-definition-is-not-warned-for-set-null`（網と実 Oracle）・`rule:sync-exclusions-inside-stable-loop`・`parity:sync-selection-rules-table-complete`・期待の行 `plan-selection-order-*`・`plan-selection-facts-follow-*`・`realdb-selection-order-*`。mutation 実証済み（規則の表の並びの入れ替え・状態を作り直さない・周ごとにしか作り直さない・展開の取り違え・規則のファイルで同期後の事実を求め直す）。

### 外す側と作る側に分かれた変更

- 制約の名前の変更・入れ替えは、差分では DB の制約を外す項目と、同じ制約を作る項目に分かれる。周のほかの規則が片方だけを外すと、残った片方が流れて、図が求めている制約か一意性が DB から消える。周の終わりの 2 つの規則が、残った側も外して名指しする。
- 外部キー（`ExcludeSplitForeignKeyReplacements`・警告 `ForeignKeyReplacementWithdrawn`・Detail「古い名前 → 新しい名前」、同じ名前なら名前だけ）：同じ定義（子の表・親の表・列の組の集合。名前と参照アクションは見ない）を外す項目と作る項目の組の、片方が計画に無ければ、残りも外す。
  - 作る側だけが外れると外部キーが消え、外す側だけが外れると同じ定義の外部キーが 2 本になる。
  - 組は `ForeignKeyReplacements.Of` が周の前に 1 回決め、文脈が持つ。周の途中の並びから決めると、片方が既に外れた組が見えない。1 本は 1 つの組にだけ入り、参照アクションが同じもの、次に名前の序数の順に組む（項目の並びに依らない）。
  - 2 本の名前をずらす変更では、作り直しが 2 つの組に入る。その項目を外したことで割れた隣の組は、次の周が外す。
- 一意制約と主キー（`ExcludeRemovalsLosingPromisedKeys`・警告 `KeyRemovalWithdrawn`・Detail「残す一意制約の名前か `PRIMARY KEY` (列, …)」）：選んだ項目が作るはずだった列の集合が、同期の後に一意制約でも主キーでもなくなるなら、その集合のキーを外す項目を 1 つ外す。
  - 項目の組でなく、同期の後の状態で決める。一意性は、列の集合が同じキーのどれか 1 つが残れば足りる（列の並び・名前・一意制約か主キーかを見ない）。
  - 列の集合は `PromisedKeys.Of` が、利用者が選んだ項目の全部から決める（計画器が選択の前に取り下げる作り直しも含む）。
  - 外す項目が 2 つ以上あれば、一意制約を主キーより先に、次に名前の序数の順で 1 つだけ残す。主キーを残すと、新しい主キーを前提にする項目まで外れる。
  - 単調でないが先回りの並びに入れる（理由は「除外の周」）。
- 選んでいない側は数えない。削除だけを選んだ同期は、選んだとおりに外す。作る側がなぜ外れたかは、外した規則の警告が名指しする。
- SQLite は名前を保存しないので、外部キーの組は、親のキーが揃わない 2 本の作り直しと、削除と作り直しの組だけにできる。一意制約と主キーは 1 つの表の作り直しで一緒に変わるので、一意性の規則は何も外さない。
- 目標の図が同じ表に同じ名前の一意制約を 2 本持ち、片方の作り直しがもう片方の列の集合を外す形では、名前の重なりの規則と前提の規則が 2 つとも外すので、`KeyRemovalWithdrawn` は出ない（一意性は残る）。
- 範囲の外：MySQL で、外部キーが参照する列の一意制約を別の列へ移し、元の列に新しい名前の一意制約を足す同期は、警告つきで 1 文目が断られる（1553。DB は変わらない）。
- ガード：期待の行 `plan-fk-replacement-*`・`plan-unique-replacement-*`（網と 5 方言の実 DB）・静的な規則 W7・W8（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.static-rules.md`「静的な規則」）・生成器の必須の形 `fk-replacement`・`unique-replacement`・`primary-key-replacement`・`withdrawn-key-name-reused`・確認の文は `SchemaSyncWarningTextTests`。mutation 実証済み。

### 構成列の削除と列が残らない表

- 主キー・一意制約の構成列の削除は、それを前提にする変更を方言に依らず同じ形で扱う。
- 同期後も主キーに入っている列の削除（`DropColumn`）は、その列を外す主キーの変更を選んだときだけ残し、選ばなければ `ExcludeItemsRequiringUnselected` が外して `SelectedItemRequiresUnselectedItem`（Detail＝「列 (PRIMARY KEY)」）で名指しする。
  - 同期後の主キーに数える主キーの変更は、この段で外れないものだけ。
- 選んだ列の削除で構成列が消える live の一意制約は、`PostSyncDifferenceItems.InjectVanishingUniqueConstraintDrops` が暗黙の `DropUniqueConstraint` として足し、評価の規則 `AssessmentRules.WarnUniqueConstraintsDroppedWithColumns` が `SyncPlanWarningKind.UniqueConstraintDroppedWithColumn` で名指しする（付け直さない・同じ削除を選んでいれば足さない・消す表は対象外）。
  - 外部キーの消える端は名指ししないのに一意制約は名指しする非対称は意図したもの（一意制約は残りの列で作り直せるので判断を利用者に委ねる）。
  - 外さないと、方言ごとに列の削除が断られる・制約が黙って消える・残りの列へ縮むと結果が割れる。
- SQLite の再構築の合成は、一意制約の削除を列の変更より前に当てる（`TableRebuildDefinition.ApplyUniqueConstraintDrops`）。
- 選んだ列の削除で同期後に表の列が 1 本も残らないときは、その表の列の削除をすべて外す（`SelectionRules.ExcludeDropsLeavingNoColumns`・`SyncPlanWarningKind.TableLeftWithoutColumns`・方言に依らない）。
  - 同期後の列は「DB の列 − 選んだ列の削除 ＋ 選んだ列の追加」で数える（表の削除を選んだ表は数えない）。求め方は `PlanFacts.PostSyncColumnNames` の 1 か所で、列順の同期の実効の並び（`ColumnReorders`）と列の名前の集合が変わる表の同期後の列名（`PostSyncSchema.ChangedTableColumnNames`）が共有する。写すと、列順の同期と列が残らない表の判定・ビューとトリガーの判定の同期後の列が割れる。ガード：期待の行 `plan-drop-member-column-drop-all-columns-is-excluded`・`plan-drop-member-column-drop-all-columns-with-added-column-is-kept`・`plan-reorder-native-includes-selected-added-column`・`realdb-mysql-column-reorder-with-insertion-applies`・`realdb-view-star-with-column-list-add-column-is-excluded`（共有の関数の削除の腕と追加の腕をそれぞれ壊すと赤＝mutation 実証済み）。
  - 除外の周の中で依存の除外の直後に置く（「除外の周」）。`InjectVanishing*` より前（外した列を前提にした暗黙の削除を足さない）。主キーの解除・一意制約の削除は残す。
  - 外さないと、SQL Server は 4923 で断り、MySQL・Oracle は前の制約と列の削除が暗黙コミットで残り、PostgreSQL は列の無い表を作って取り込み直すと `TableColumnsUnavailable` になり、SQLite は列の無い再構築の表が構文エラーになる。
  - 図で列の無い表（DB に無い表）の追加は、`src/QuickER.Provider/CLAUDE.ddl-names.md`「列の無い表」が扱う。
- 固定は期待の行 `plan-drop-member-column-*`・`SyncPlannerDropMemberColumnTests.DropColumnsOnly_DropsUniqueConstraintBeforeColumnInScript`・実 DB の行 `realdb-drop-member-column-*`（5 方言）・同期計画の総当たり（列が残らない表の行 `sqlite-empty-rebuild`・`{sqlserver,mysql,oracle,postgresql}-drop-all-columns`・既知の失敗は `SyncPlanFuzzKnownFailures`）・`SchemaSyncWarningTextTests`。mutation 実証済み。
