# QuickER.Provider の詳細：キーと一意制約の同期

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 複合外部キーの列ペアの並び

- 差分は 5 方言とも複合外部キーの列ペアを並びを見ずに比べる（列ペアは対応の集合で並びは意味を持たない。Oracle のカタログは宣言の並びを残さない）。
- `ReferencedKeyRequiresSameColumnOrder` が true の方言（SQL Server・MySQL）の DDL は、列ペアを参照先のキー（主キーの実効順、合わなければ一意制約の宣言順）の並びへ並べ替えて出す（`ForeignKeyColumnOrder.ArrangeToReferencedKey`・扱いの表の DDL のマスが Reorder かで判定）。
  - DDL だけを並べ替えて差分が並びを比べると、取り込み直した live がキーの並びになり、図と永久に食い違う。
- 同期も同じ方言で、外部キーを付ける文（明示・作り直しの展開・暗黙の付け直し）の列の組を参照先の同期後のキー（主キーの変更を選んだ表は新しい主キー・追加を選んだ表は図の主キー・それ以外は live の主キー、続いて同期後の一意制約＝`PostSyncSchema.UniqueKeys`）の並びへ並べ替える（組み立ての `ForeignKeyPairOrder`・規則の本体は DDL と同じ `ForeignKeyColumnOrder.ArrangeToKey`）。
  - 図や live の並びのまま付け直すと、参照される複合主キーの並びだけの変更と、並びの違う外部キーの作り直しが必ず失敗する（暗黙コミットの方言では外部キーが消えたまま残る）。
  - 主キーと同じ列集合の一意制約があっても主キーを先に試す。どのキーとも列の集合が一致しない外部キーは並べ替えない。
- 並べ替えた列の組は、外部キーを付ける文の値（`AddForeignKeyStep.ColumnPairs`＝句に書く順）として持つ。差分の項目は書き換えない。
- 複合 FK はフル対応で、FK の差分・暗黙の付け直し・候補キーの証明は列ペアのリスト（参照先の列は集合照合）で動く。
- 固定は期待の行 `diff-fk-composite-pair-order-is-not-a-difference`・`plan-arrange-*`・`plan-composite-fk-reordered-parent-pk-rebuilds-all-pairs`・`ForeignKeyColumnOrderTests`・`SyncPlannerTests.AddForeignKey_PrimaryKeyAndUniqueOnSameColumns_FollowsPrimaryKey`・実 DB の行（`realdb-fk-composite-other-order-ddl-applies-no-diff`／`realdb-mysql-fk-composite-other-order-ddl-applies-no-diff`・`realdb-fk-reorder-referenced-composite-pk-rebuilds-in-new-order`／`realdb-mysql-fk-reorder-referenced-composite-pk-rebuilds-in-new-order`・`realdb-fk-alter-in-other-order-rebuilt-in-key-order`／`realdb-mysql-fk-alter-in-other-order-rebuilt-in-key-order`・`realdb-oracle-fk-composite-declared-other-order-no-diff`）・同期計画の総当たり。mutation 実証済み。
- ガード：`Dialect/DdlText`（行 `ddl-fk-composite-reordered-to-referenced-key`・`sync-other-add-composite-fk-reordered-to-referenced-key`）。

### 外部キーの作り直しの畳み込み

- 参照アクション・列ペアの順序・参照先だけが変わった外部キーは `SchemaDiffKind.AlterForeignKey` 1 項目へ畳み、計画の前半（`PlanSelection.PrepareSelection`）が除外の周の後に `ExpandAlters` で DROP＋ADD へ展開する（周の状態 `SelectionState` も、展開した並びの時点 `ExclusionRoundExpanded` を作るのに同じ関数を呼ぶ）。
  - 2 項目のままだと、名前を保存する方言では既定どおり追加だけを選ぶと名前の重複で失敗し、SQLite では旧と新が同じ列へ 2 本並ぶ。
  - 対応づけの鍵は、名前を保存する方言が子表と実効名、SQLite が子表と子列の集合。実効名は追加の候補も削除の候補も DDL と同じ規則（`ConstraintNames.ResolveForeignKeyNames`＝名前の無い同じ組の 2 本目は一意化した名前）で求める（`SchemaDiffService.PairForeignKeyAlters`）。名前の無い DB の外部キーは取込が必ず名前を付けるので利用者の経路に届かず、網の入力（生成した図をそのまま DB 側の図にする）でだけ届く。ガード：期待の行 `diff-unnamed-fk-second-referential-action-change-with-unnamed-live-replaces-under-same-name`・能力の組の網の関係 N2。
  - 既定未選択・`IsDestructive`（暗黙コミットの方言では付け直しの失敗で外部キーが消えたまま残りうる）。
  - 展開した DROP は明示削除として扱う（暗黙の外し直しと重複せず旧定義も付け直さない）。展開を計画器の中に置くので方言ビルダー・Db.UI は種別を知らなくてよい。
- 差分は外部キーを本数で比べる（シグネチャごとの多重集合）。集合で比べると、名前を保存しない SQLite で同じ外部キー 2 本の片方だけを変えた同期の後に 1 本へ減る。
- 固定は期待の行 `diff-fk-referential-action-change-is-single-alter`・`diff-fk-without-persisted-names-pairs-by-count-*`・`diff-fk-different-names-stay-drop-and-add`・`plan-fk-alter-*`・実 DB の行 `realdb-fk-referential-action-change-*`・`realdb-rebuild-alter-fk-replaces-fk`。mutation 実証済み。

### 一意制約の差分

- 差分は制約単位の `AddUniqueConstraint`（既定選択）／`DropUniqueConstraint`（既定未選択・`IsDestructive`）で出す。
- 照合は「名前の段 → 列の並びの段」の 2 段。
  - 先に図で名前を付けた制約を DB の同じ名前（`SchemaNames` の規則）の制約と組み、列の並びが同じなら差分なし・違えば（並びだけが違うときも）`AlterUniqueConstraint`。
  - 名前で組む所（一意制約の名前の段・実効名での作り直し・外部キーの作り直し＝`NameMatching.PairOneToOne`）と、名前で DB の制約を引く所（外す外部キー・結び付きの事実・付け直しの段・定義を変える付け直し＝`NameMatching.FindConstraint`）は、綴りまで一致する相手を先に取り、残りだけを大文字小文字を無視して組む。
    - 壊すと：同じ表に `UQ_A` と `uq_a` を持てる DB（PostgreSQL・Oracle）で、並び順で取り違え、変えていない制約まで作り直しの差分に出て、同期しても消えない。
    - ガード：期待の行 `plan-constraint-name-casing-unique-like-unique-of-same-table`・`diff-constraint-name-casing-*`、引く所は `plan-constraint-name-casing-dropped-foreign-key-is-found-by-spelling`・`plan-constraint-name-casing-readded-foreign-keys-are-ranked-by-spelling`・`plan-constraint-name-casing-respelled-foreign-key-is-a-readd`（網と実 DB）・`plan-key-drop-binding-of-foreign-key-is-found-by-spelling-oracle`・`plan-key-drop-binding-of-unique-is-found-by-spelling-oracle`（網）。
  - 残りを列の並びで組む（名前差だけでは差分を出さない）。名前で組めなかった追加と削除のうち、列の並びだけが違う（列集合が同じ）組も `AlterUniqueConstraint`（既定で未選択）へ畳む（`SchemaDiffService.PairUniqueConstraintAlters`。DB 側に名前の無い制約も組む）。2 項目のままだと、既定の選択で並びの違う同じ一意性の索引が 2 つ並ぶ。
  - 「DB の同じ制約か」は列の並びで比べる（`UniqueConstraintNaming.IsSameColumnList`・`ColumnListSignature`）。5 方言とも、並びだけが違う一意制約と、主キーと並びの違う一意制約を別の制約・索引として持つ（SQL Server・PostgreSQL・MySQL・Oracle はコンテナ、SQLite は実ファイルで 2026-11-29・30 に確認。方言で違うのは同じ並びの扱いだけで、宣言 `SupportsUniqueConstraintOnPrimaryKey`・`CreateTableUniqueConstraints` が持つ）。並びで比べる所は、差分の名前の段と列の並びの段・残る一意制約の重なり（`RemainingLiveUniquesOn`）・主キーと同じ並びの一意制約（差分の比較から外す・DDL と表の作成で省く `UniqueConstraintOnPrimaryKeyNote.Split`・主キーの前提・主キーが置き換える一意制約 `PostSyncDifferenceItems.IsReplacedByPrimaryKey`・表の作成の名前の重なり）・PostgreSQL の表を作る文が捨てる同じ並びの一意制約。
  - 「一意性・外部キーを支えるか」は列集合で比べる（`PlanFacts.IsSameColumnSet`・`UniqueConstraintNaming.ColumnSetSignature`）。候補キーの証明（`PlanFacts.StaysCandidateKey`・`PostSyncSchema.UniqueKeys`）・外部キーを支えうるキー（`PlanFacts.CanSupportForeignKey`）・外部キーの列ペアの並べ替え（`ForeignKeyColumnOrder`）・一意制約の削除の警告・外部キーが主キーの変更を前提にするか・主キーが置き換える一意制約に支えられた外部キーの外し直し。一意性の意味は並びに依らない。「支えうるか」を列集合で多めに数えても余分な警告・外し直しが出るだけだが、前寄せの「残るキーが支えるか」は並びと結び付きを見る（DB ごとの事実と宣言は「外部キーを支えうるキー」）。
  - 列集合で比べていたため、名前の無い図の (b, a) が DB の (a, b) で満たされて作られないまま差分なしになり、残る (a, b) を前提に (b, a) の追加を外し、Oracle・SQLite で主キー (a, b) と一意制約 (b, a) の (b, a) を省くか暗黙に外していた（どれも DB が断る失敗でなく作らない側の誤り）。ガード：期待の行 `uq-order-unnamed-reordered-vs-live-is-alter`・`uq-order-named-reordered-columns-is-alter`・`uq-order-reordered-twin-add-while-live-stays`・`uq-order-reordered-from-pk-is-created`・`uq-order-reordered-from-staying-pk-is-not-excluded`・`uq-order-pk-change-onto-reordered-unique-keeps-unique`・`uq-order-new-table-unique-reordered-from-pk-counts-for-name-collision`（網と 5 方言の実 DB）・`uq-order-drop-of-reordered-unique-under-fk-warns`（網・支えうるキーを列集合で比べる腕）・静的な規則 W4（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「静的な規則」）と生成器の水準（必須の形 `unique-reorder-unnamed`・`reordered-unique-twin-add`・`unique-reordered-from-pk`）・`plan-arrange-unique-in-other-order-default-selection-keeps-fk`・`DialectDdlTableTests`（行 `ddl-unique-on-primary-key-columns-reordered-kept`・`sync-add-table-unique-on-primary-key-columns-reordered-kept`）・`DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations`。
  - 名前の段に合成名を使わない（名前の無い制約は同じ列の並びの DB の制約で満たされる。合成名で組むと、合成名と同じ名前の別の列の制約と組んで作り直す）。
  - DB 側に名前の無い制約（SQLite の自動名）と、主キーと同じ並びの一意制約を持てない方言の主キーと同じ並びの制約は名前の段で組まない。
  - 列集合だけで組むと、名前を保って列を変え・元の列に名前の無い制約を足した図で、名前を保った制約の追加が同じ名前で失敗する。
- 名前の段で組まなかった、同じ実効名（図の名前か合成名 vs DB の実名）の追加と削除は `AlterUniqueConstraint`（既定未選択・`IsDestructive`）1 項目へ畳む（`SchemaDiffService.PairUniqueConstraintAlters`）。DB 側に名前の無い制約と選べない案内項目は組まない。
- `PlanSelection.ExpandAlters` が `AlterForeignKey` と一緒に削除＋追加へ展開する。文の種類（`SyncStep`）にも方言のレンダラーにも作り直しの種別は無いので、展開を外すと選んだ作り直しが黙って消える。依存の除外（`ExcludeItemsRequiringUnselected`）は展開の前。
- 自動採番の列を支える最後の索引になる一意制約の削除は、差分に出さない（`AutoIncrementIndexDrops.Exclude`。作り直しへ畳み、論理の制約の削除を外した後に当てる）。図は自動採番を持たないので、採番のために作った一意制約（`serial` の列の索引など）が「図に無い制約」に見える。
  - 支えは取込の事実 `SchemaImportResult.AutoIncrementColumns`（その列で始まる索引の名前。MySQL だけが埋める）のうち、同期の後も今の形で残る索引：主キー・図が持たない一意でない索引・削除も作り直しも差分に無い一意制約。残る索引があれば、削除は全部出す。
  - 無ければ、削除になった一意制約のうち DB の並びで最初の 1 つだけを外し、ほかの削除は出す。作り直す一意制約は、作り直しの間に外れるので支えに数えない。
  - 列そのものを消す差分があるときは外さない。一意制約を外す文が、消える列の `AUTO_INCREMENT` も一緒に外す（`src/QuickER.Provider.MySql/CLAUDE.md`「外部キーと索引」）。
  - 残る穴：支えがただ 1 つの一意制約の作り直しは、外す文が 1075 で断られる（計画は警告しない。台帳の項目 `m7-su1` の Pending）。
  - 壊すと：MySQL で、選ぶと必ず 1075 で断られ、選ばなければ消えない差分が毎回出る。
  - ガード：期待の行 `plan-auto-increment-support-*`（差分だけ）・`realdb-mysql-auto-increment-support-*`（実 MySQL）。mutation 実証済み。
- 選んだ一意制約の追加・作り直しの列の並びが、選んだ削除・作り直し（展開した後の明示の削除）で外れない live の一意制約と同じなら、依存の除外がその項目を外し、`SelectedItemRequiresUnselectedItem`（Detail＝「追加する制約の名前 (残る live の一意制約の名前)」）で名指しする（方言に依らない。照合は `UniqueConstraintKey`）。
  - 名前の段が UQ_x(a)→(b) を作り直し（既定で未選択）にし、列の並びの段が (a) への名前の無い一意制約を追加（既定で選択）にする図で、作り直しを選ばないと UQ_x(a) が残ったまま (a) に一意制約が重なる（Oracle は ORA-02261 で断る）。差分の既定の選択は変えない（利用者が追加だけを選べば同じ重なりが出るので、計画の側で外す）。
  - ガード：期待の行 `diff-uq-name-step-unnamed-add-on-old-columns-default-selection-is-excluded-with-warning`・`diff-uq-name-step-unnamed-add-on-old-columns-all-selected-applies-both`・実 DB の行 `realdb-uq-name-step-change-named-and-add-unnamed-on-old-columns-default-selection`（5 方言）・静的な規則 R9・形の行の因子 `ExplicitOp`=RenameKeepAndAddUnnamedOnOld。
- 合成名は、DDL と差分が 1 回の実行につき 1 回だけ `ConstraintNames.ResolveUniqueConstraintNames` で図全体から解決する（ぶつかる合成名に番号を足す規則は Model の担当）。差分は追加・作り直しの項目へ解決した名前（`SchemaDiffItem.UniqueConstraintNames`／`UniqueConstraintName`）を載せる。
- 固定は期待の行 `diff-uq-name-step-*`・`diff-uq-same-name-column-change-is-single-alter`・`diff-uq-synthesized-name-matching-live-is-alter`・`diff-uq-different-names-are-not-paired`・`diff-uq-unnamed-live-is-not-paired`・`plan-alter-expansion-*`・`plan-dependency-unique-alter-on-new-column-is-excluded-*`・実 DB の行 `realdb-uq-name-step-change-named-and-add-unnamed-on-old-columns`（5 方言）・`realdb-mysql-uq-columns-change-default-selection-changes-nothing`／`realdb-mysql-uq-columns-change-selected-rebuilds-same-name`・`realdb-oracle-uq-columns-change-default-selection-changes-nothing`／`realdb-oracle-uq-columns-change-selected-rebuilds-same-name`。mutation 実証済み。

### 一意制約の照合キーと付け直し

- DDL は 5 方言とも PK 制約行の直後に `CONSTRAINT … UNIQUE` 句を出す。CREATE TABLE の制約行（PK→UNIQUE）の組み立ては `TableConstraintLineBuilder` が単一正本で、DDL 生成と逐次 4 方言の同期の表の追加が共有する。どちらか一方に再インライン化すると「同期で作った表だけ UNIQUE が無い」乖離が静かに再発する。
  - 表を作る文が、主キーか先に書いた一意制約と同じ列の並びの一意制約をエラーなしに捨てる方言（宣言 `CreateTableUniqueConstraints.DropsDuplicateColumnLists`＝PostgreSQL。SQLite も捨てるがこのヘルパーを使わない）では、その一意制約を制約行に書かず、表を作る文を閉じた直後の `ALTER TABLE … ADD CONSTRAINT … UNIQUE` で足す（`TableConstraintLines.AfterCreate`・`TableConstraintLineBuilder.AppendAfterCreate`）。分けるのはこのヘルパーの 1 か所で、書き出すのは DDL 生成と PostgreSQL の同期の表の作成。
  - 列の並びは `SchemaNames` の同一性で順に比べる（並びの違う一意制約は DB も別の索引として持つ）。
  - 分けないと、DDL で作った表も同期で作った表も一意制約が図より少なく、次の比較で一意制約の追加が出る（同じ列の 2 つ目は「残る一意制約の前提」の除外で外されて名指しされ、永久に消えない）。
  - ガード：期待の行 `realdb-create-table-*`（5 方言の実 DB。DDL で作って取り込み直す形と同期の表の追加の形）・`DialectDdlTableTests`（行 `ddl-unique-on-same-columns-as-earlier-unique-added-after-create-table`・`sync-add-table-unique-on-same-columns-as-earlier-unique-added-after-create-table` と、主キーと同じ列の一意制約の行 `ddl-unique-on-primary-key-columns-omitted-where-unsupported`・`sync-add-table-unique-on-primary-key-columns-omitted-where-unsupported` の PostgreSQL の期待）・`DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations`。
- DB の一意制約の照合キーは `UniqueConstraintKey`（表＋DB の名前＋列集合＝外部キーの `ForeignKeyKey` と対称。名前の無いものどうしは列の並びで組む）。
  - 照合するのは DB の一意制約とそれを外す項目（差分の削除・作り直しを展開した削除）だけで、図の追加はこのキーで照合しない。
  - 列の削除に伴う暗黙の削除・同期後のキーの集合（候補キーの証明）・SQLite の再構築の削除・位置の状態（`ConstraintState`）・前寄せの支えうるキー（`Refusals`）が同じキーを共有する。キーで決めるのは「どの DB の制約を外すか」だけで、外した後の候補キーの証明・外部キーを支えうるキーの判定は列集合で比べる。
  - 名前を外して表＋列集合だけにすると、同じ列集合の一意制約 2 つの片方を外したときに、もう片方まで「外した」ことになる。
  - 名前の無い一意制約（SQLite の取込だけが作る）を列集合で組むと、列の並びだけが違う双子（`UNIQUE (a, b)` と `UNIQUE (b, a)`。SQLite は別々の索引で持つ）の片方の削除で両方が消える。同じ並びの名前の無い 2 つは SQLite が 1 つの索引にまとめるので、取込に 2 つ現れない。ガード：期待の行 `plan-uq-unnamed-twin-drop-of-a-b-keeps-b-a`・`plan-uq-unnamed-twin-drop-of-b-a-keeps-a-b`（網の rebuilds の面と実 SQLite）・対照の `realdb-uq-unnamed-twin-same-order-is-imported-as-one-sqlite`。
  - 計画の照合キーは識別の型（`ColumnId`・`ForeignKeyPairId`・`UniqueConstraintId`・`ForeignKeyId`。「live の状態と識別の型」）で、名前の成分を型のメンバーとして分けて持つ。1 つの文字列へつなぐ所（外部キーの列ペアの並び・差分の署名・一意制約の列集合のシグネチャ）は、部分を `SignatureText.Part`（「長さ:値」）で書いてつなぐ。区切り文字だけでつなぐと、区切り文字を含む名前 1 つと名前 2 つ、表名と列名の境目が同じキーになる。
- `AlterColumnRequiresKeyConstraintRebuild` の方言（SQL Server）は、列の変更が触る一意制約・主キーの構成列を暗黙に外して付け直す（`src/QuickER.Provider.SqlServer/CLAUDE.md`「同期スクリプト」）。明示の削除とは `UniqueConstraintKey` で重複を除く。
- 明示の一意制約の削除が被参照 FK を支えうれば `UniqueConstraintDropMayBreakForeignKey` で警告する（Detail は「子の表.外部キーの名前」＝外部キーの名前が表ごとの方言で、別の子の表の同じ名前の外部キーを同じ値の警告として 1 件に畳まない。ガード：期待の行 `plan-warning-unique-drop-may-break-fk-same-name-on-two-child-tables-named-per-child`。警告は外部キー 1 本につき 1 件で、Detail の値では重ねない（子の表と外部キーの名前の境目をずらして Detail が同じ文字列になる別の外部キー〔子 a.b ＋ 外部キー c と、子 a ＋ 外部キー b.c〕を 1 件に畳まない。ガード：期待の行 `plan-warning-unique-drop-may-break-fk-delimited-names-with-same-detail-named-per-fk`）。方言中立。支えの判定は「外部キーを支えうるキー」）。・`plan-uq-unnamed-twin-drop-of-*`・`Dialect/DdlText`（行 `*-unique-on-same-columns-as-earlier-unique-added-after-create-table`）
- SQLite は再構築へ畳む。`SchemaAuxiliaryObject` に一意制約の種類は無く（インデックス・トリガーのみ）、再構築の CREATE TABLE は合成後定義から名前付き UNIQUE 句を出す。
- 固定は期待の行 `plan-uq-explicit-drop-is-neither-duplicated-nor-readded-*`・`plan-uq-rebuild-drops-only-same-named-twin`・`plan-candidate-key-add-fk-to-twin-unique-*`・同期計画の総当たり。mutation 実証済み。

### 主キーの同期

- 主キー同期（`AlterPrimaryKey`）は PK の列構成（順序付きの名前のリスト）の差を表ごとに 1 項目で出す（既定未選択・`IsDestructive`）。
- 旧 PK の制約名は取り込まず、方言のカタログを実行時に逆引きして DROP する（PK なしは no-op・解除だけなら ADD なし）。ADD は `PK_{テーブル名}` の固定命名。
- 逐次方言は 3 フェーズ（`StepSection.PrimaryKeyPhase`＝Drop → AlterColumn → Add）。旧 PK 列の NULL 許容化を含む変更も 1 回の同期で通る。PK 変更なしの計画は出力バイト不変。SQLite は再構築へ畳む。
  - MySQL で解除と付与を 1 つの ALTER TABLE にまとめる案は採らない（3 フェーズは列の変更に要り、1 文にできるのは列の変更を伴わない場合だけで規則が割れる）。
- 依存 FK の自動の外し直し：選んだ `AlterPrimaryKey` の旧主キーに支えられた被参照 FK（旧主キーと同じ列集合を参照するもの・`ForeignKeyRequiresLeadingIndex` の方言では旧主キーの先頭の列だけを参照するものも）と、FK に関わる列の AlterColumn（`AlterColumnRequiresForeignKeyRebuild`）を、組み立てが外し直しの宣言（`RebuildDeclarations.RequireForeignKeysOffDroppedPrimaryKeys`・`RequireForeignKeysOffAlteredColumns`）から集め、外す文と付け直す文の対にする（「逐次 DDL の組み立て」）。
  - 一意制約を参照する FK は主キーの解除に巻き込まれないので外さない（`DependsOnOldPrimaryKey`）。
  - 同じ計画が明示に外す FK は外し直さず、付け直さない。
- 主キーの変更で新しく主キーに加わる NULL 許容の列は、選んでいなくても live の型のまま NOT NULL にする（`InjectPrimaryKeyNotNullChanges`＝主キーの変更の意図に含まれる）。DB の計算列（生成列）には足さない（SQL Server は計算列を ALTER COLUMN で変えられない＝4928。PostgreSQL の STORED・Oracle の仮想列は、主キーの付与が NULL 許容の計算列を NOT NULL にする＝2026-11-29 の実測。計算列が NULL の行があれば付与そのものが断られるので、その付与は既存の行で断られうる文に数える＝「既存の行で断られうる文の名指し」）。
- 計算列を新しく主キーへ入れる変更を DB が受けるかは、既定値なしの宣言 `ComputedColumnInPrimaryKey`（Accepted＝PostgreSQL・Oracle・SQLite〔作り直しが生成列を普通の列にする〕・RefusedWhenNullable＝SQL Server の 8111・Refused＝MySQL の仮想の生成列の 3106）で決める。受けない方言では、選んだ主キーの変更のうち、DB の今の主キーに無い DB の計算列（RefusedWhenNullable は NULL 許容のものだけ）を新しい主キーへ入れるものを、除外の周の前の規則 `SelectionRules.ExcludePrimaryKeyChangesOntoComputedColumns` が外し、`SyncPlanWarningKind.PrimaryKeyOnComputedColumn`（Detail は計算列の名前）で名指しする。外した主キーの変更を前提にする項目は依存の除外が外す。
  - 図は計算列の式も仮想か永続かも持たないので、MySQL は STORED の生成列（DB は受ける）を含む変更も外す（保守側の割り切り。docs/database.md「Primary key sync」）。
  - 壊すと：主キーの解除の後に付与が断られ（SQL Server は 4928 か 8111 で巻き戻る）、暗黙コミットの MySQL では主キーが消えたまま残る（4 回目の効果測定の 4PB1）。NOT NULL 化を計算列に足すと、SQL Server の NOT NULL の計算列は付与できるのに ALTER COLUMN で断られる。
  - ガード：期待の行 `plan-pk-change-onto-computed-column-nullable-virtual`・`plan-pk-change-onto-computed-column-nullable-stored`・`plan-pk-change-onto-computed-column-not-null-stored`・`plan-pk-change-onto-computed-column-not-null-virtual`（網と 5 方言の実 DB。受ける方言は NOT NULL 化の列の変更を持たない）・`plan-pk-change-keeping-computed-key-column-is-not-excluded`（DB の主キーに入っている計算列は数えない）・静的な規則 R14（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「静的な規則」）・生成器の水準 `pk-onto-computed`・`SyncDialectCapabilitiesNoDefaultsTests`・`SchemaSyncWarningTextTests`。
- 固定は期待の行 `plan-implicit-fk-pk-change-skips-fk-on-unique-constraint`・`plan-implicit-fk-pk-change-rebuilds-fk-on-old-pk-prefix-for-mysql-like`・`plan-sections-are-in-fixed-order`・実 DB の行 `realdb-pk-change-only-makes-new-key-column-not-null`・`DialectDdlTableTests` の行 `sync-other-primary-key-composite-follows-primary-key-column-ids`（付与の文は、複合の主キーの列を主キーの中の並びの順に書く。逐次 DDL の 4 方言）。

### 候補キーの証明

- 付け直す外部キーの参照先の列が、同期後の PK とも同期後に在る一意制約とも列の集合で完全一致しなければ、`SyncPlan.Warnings`（候補キー喪失）として実行確認に出す。
  - 外し直しの理由に依らず、暗黙に付け直すすべての外部キー（主キーの変更・列の変更・途中の状態の食い違い・索引の喪失）に掛ける。同期後の主キーは `PostSyncSchema.PrimaryKeyOf`（主キーの変更を選んだ表は新しい主キー・追加する表は図の主キー・ほかは live の主キー）で、外部キーを付ける文を並べる `ForeignKeyAddOrder` と同じ材料を使う。判定は評価の規則 `AssessmentRules.WarnDetachedForeignKeysAtRisk`（`ForeignKeyRebuildMayLoseCandidateKey`）。
  - 主キーの変更で付け直す外部キーにだけ掛けていたため、参照先の唯一の一意制約を同じ計画で外しながら列の変更で外部キーを付け直す同期が、名指しされずに付け直しで断られ、暗黙コミットの方言（MySQL・Oracle）で外部キーが消えたまま残った（修正 AC2。Oracle は途中の状態の付け直しで初めてこの経路を通る）。ガード：形の行（`SyncPlan/ShapeRows` の `TypeChange`=BothEndsKindChange × `ReferencedKey`=Unique × 一意制約の削除。網の静的な規則の D9〔断られる文自身が、前の方で外した外部キーの付け直しである形〕と実 DB の表明 1b）。
  - 証明ベース：同期後の一意制約の集合は live − 選んだ削除 ＋ 選んだ追加から厳密に合成する（自然キーの UNIQUE＋代理 PK の定番構成では警告しない）。
  - ⊆ の判定にはしない（`(id)→(id,code)` の拡張で多くの方言が失敗する）。並びまで比べない（並びは付け直しで直すので、比べると通る付け直しを誤って警告する）＝`StaysCandidateKey`。
  - 取込の外の素の一意インデックスで実際には通る構成があるので、実行は止めない。
- 選んだ外部キーの追加・作り直しの参照先が同期後の候補キーでないときも `ForeignKeyNotOnCandidateKey` で警告する（`WarnAddedForeignKeysNotOnCandidateKey`。並べ替える先が無いので図の並びのまま出す）。
- 参照先が図の主キーとだけ一致し、同期後の主キー・一意制約と一致しない外部キーの追加・作り直しは、主キーの変更を前提にする項目として `ExcludeItemsRequiringUnselected` が外す。
- DDL が暗黙コミットされる方言では、証明できない追加を外部キーの追加の最後へ回す（`src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの追加の並び」）。外部キーの追加は互いに依存せず後ろに制約の文が無いので、断られてもほかの付け直しは済んでいる。並べないと、警告していない外部キーまで巻き添えで消えたまま残る。
- 固定は期待の行 `plan-candidate-key-*`・`plan-arrange-*`・同期計画の総当たり。mutation 実証済み。

### 型を広げると言い切る証明

- 列の型の変更が、行のある列でも必ず通ると型だけで言い切れるかは、既定値なしの宣言 `SyncDialectCapabilities.WidensType` で方言が答える。`NarrowsType`（既存の行で断られうるか）と `RequiresEmptyColumn`（列が空でないと通らないか）が同じ答えを読む。
  - 言い切れない組（知らない型・測っていない組を含む）は偽＝断られうる文として名指しする保守側。
  - 方言をまたぐ証明は `TypeWidening`（同じ系統の文字列の長さ・整数の幅・数値と日時の精度）。Oracle は `OracleTypeWidening`、MySQL は `MySqlTypeWidening` が足す。断られれば巻き戻る 3 方言は、計画がこの答えを読まないので共通の証明だけを宣言する。
  - 新しい型の長さ・桁が方言の型カタログの上限を超えれば、行に依らず断られるので言い切らない。
  - 余計な名指しとして受け入れる組（通るのに言い切らない変更）は、列の変更の総当たりの行が宣言する。
- 壊すと：偽にすべき組を真にすると、MySQL の 1264・1265・1406、Oracle の ORA-01439・ORA-01440・ORA-01441・ORA-30082 で断られたときに、前で外した外部キーが名指しされずに消えたまま残る。
- ガード：`SyncPlan/ColumnChanges`（通る組は名指ししてはいけない・断られる組は名指しすることを、計画と実 DB の両方で照合する）。

### 足す NOT NULL の列の埋め方

- 既定値の無い NOT NULL の列を行のある表へ足したとき DB が既存の行をどう扱うかは、既定値なしの宣言 `SyncDialectCapabilities.FillOfAddedNotNullColumn` が型ごとに答える（`AddedNotNullColumnFill`）。
  - 断る：MySQL のほかの 4 方言はどの型も、MySQL は `date`・`datetime`・空間の型。既存の行で断られうる文に数える。
  - 使えない日時で埋まる：MySQL の `timestamp`。断られずに 0000-00-00 00:00:00 で埋まる（設定によっては現在の日時）ので、評価の規則 `WarnAddedTimestampsFilledWithZeroDates` が列を `SyncPlanWarningKind.AddedTimestampMayFillZeroDate` で名指しする（止めない・新しい表の列は数えない）。
  - 暗黙の既定値で埋まる：MySQL のほかの型。
- 壊すと：MySQL で `date` の列の追加が 1292 で断られて前に外した外部キーが名指しされずに消えたまま残るか、`timestamp` の列の既存の行が知らされずに使えない日時になる。
- ガード：`SyncPlan/ColumnChanges`（列の追加の行）・期待の行 `plan-filled-timestamp-*`（網と実 DB）・`SchemaSyncWarningTextTests`・`DialectDocsTableTests.ForeignKeyRebuildTable_MatchesDeclarations`。

### 既存の行で断られうる文の名指し

- 計画は列の値・表の行の有無を見ないので、既存の行（とモデルの外の依存）で断られうる文を止められない。DDL が暗黙コミットされる方言では、その文の前で外して後ろで付け直す制約・後の変更のために外す制約が、断られると外れたまま残る（部分適用）。`RefusableChangeNaming.Constraints` が前寄せを当てた後の文の並びを歩いてそれを全部名指しし、止めない（docs/database.md「Running the script」の約束）。
  - 断られうる文（`Refusals.FindRefusable`）：主キーの付与・一意制約の追加（作り直しの追加を含む）・NULL を許す列の NOT NULL 化（主キーの変更が足す NOT NULL 化を含む）・型を狭める列の変更（`SyncDialectCapabilities.NarrowsType`＝同じ型か、広げると言い切れる変更だけを偽にする保守側。下の「型を広げると言い切る証明」）・行のある表では断られる NOT NULL の列の追加（`FillOfAddedNotNullColumn` が型ごとに答える。図は既定値を持たない。下の「足す NOT NULL の列の埋め方」）・`AlterColumnBlockedByComputedColumn` の方言の、DB に計算列のある表の普通の列の変更（式の依存は図に無いので表の単位）・DB に計算列のある表の普通の列の削除（計算列が読む列の削除は 5 方言とも DB が断るので宣言を持たず方言に依らない。式の依存は図に無いので表の単位＝式が読まない列の削除も名指しする保守側。SQLite は再構築が生成列を普通の列にするので歩かない）・前の位置で外した外部キーを、親の表か列ペアの集合を変えて付け直す文（`ForeignKeyStepDefinitions`。新しい親に無い値の行で断られうる。参照アクションだけの作り直しと新しい外部キーは数えない）。
  - 主キーの付与と一意制約の追加は、新しい列集合が live の主キーか一意制約の列集合を含み、その列がどれも live にあって型を変えないときだけ断られないと証明する（主キーの並べ替えは名指ししない）。
  - 主キーの付与は、新しい主キーの列に DB で NULL 許容の計算列があれば、一意と証明できても断られうる文に数える（`PlanFacts.PrimaryKeyHoldsInLiveRows`）。計画は DB の計算列の NULL 許容を変える文を作らない（主キーの NOT NULL 化を計算列に足さず、差分の計算列の項目は NULL 許容を運ばない）ので、計算列が NULL の行で付与そのものが断られる（Oracle の仮想列・PostgreSQL の STORED の生成列。SQL Server・MySQL はこの変更を除外の周の前の規則が先に外す）。NOT NULL の計算列と、DB の今の主キーに入っている計算列は数えない（`ColumnNullability.AllowsNull` が偽）。名指しの文面はほかの付与と同じ `PRIMARY KEY 表 (列, …)`。
    - 壊すと：Oracle で、計算列が NULL の行を持つ表の主キーへその計算列を入れる同期が、主キーを外した後の付与で断られ、主キーと、旧主キーに支えられて外し直した外部キーが名指しされずに消えたまま残る。
    - ガード：期待の行 `realdb-pk-change-onto-computed-column-with-null-row-names-primary-key`（網と実 DB の SQL Server・MySQL・Oracle。表明 1 を免除しない。Oracle は付与が断られて名指しした主キーだけが外れたまま残り、SQL Server・MySQL は前の規則が外す）・`realdb-pk-change-onto-computed-column-with-null-row-rolls-back-where-transactional`（PostgreSQL・SQLite は警告なしに巻き戻る＝ExpectsUnwarnedFailure）・`plan-pk-change-onto-computed-column-nullable-virtual`（NULL の行が無くても Oracle は保守側に名指しして、コミットする）・`plan-pk-change-onto-computed-column-not-null-virtual`（NOT NULL の計算列は名指ししない）・`plan-pk-change-keeping-computed-key-column-is-not-excluded`（NULL 許容の印を持つ DB の主キーの計算列は名指ししない）・`plan-row-dependent-change-pk-onto-all-nullable-unique-names-only-not-null`（普通の NULL 許容の列は NOT NULL 化だけを名指しする）。
  - 一部が NULL の行を比べる方言（既定値なしの宣言 `UniqueConstraintComparesPartiallyNullKeys`＝Oracle）では、一意制約の追加の証明に、構成列が全部 NULL 許容の live の一意制約を使わない（`PlanFacts.HoldsInLiveRows` の引数 `excludeAllNullableUniques`）。Oracle は全部が NULL の行だけを検査の外に置くので、その一意制約の下に (NULL, 5) の行が 2 つありえ、広げた一意制約が ORA-02299 で断られる（2026-11-26 の実測。一部の列が NOT NULL の一意制約の下には一部が NULL の重複が入らないので証拠のまま使う。PostgreSQL・MySQL・SQLite は NULL の行を比べず、SQL Server は NULL どうしを等しいとみなすので偽）。使っていたため、断られうる追加の前後で外した外部キーが名指しされずに消えたまま残った（3 回目の効果測定の PA1）。主キーの付与には掛けない（新しい主キーの列は先に NOT NULL にするので、NULL の行があれば NOT NULL 化が先に名指しされる）。ガード：`SyncPlan/ShapeRows`（`ExplicitOp`=WidenUnique × `UniqueColumnData`＝台帳の項目 pa1）・生成器の水準（必須の形 `null-data-widened-unique`）・期待の行 `plan-row-dependent-change-widen-unique-over-partly-nullable-key-is-not-named`・`plan-row-dependent-change-pk-onto-all-nullable-unique-names-only-not-null`（主キーの付与に掛けると赤）・`DialectDocsTableTests.ForeignKeyRebuildTable_MatchesDeclarations`。同じ計画でその live のキーを外していても、計画は値を変えないので証明に使う。主キーの付与の NULL は、主キーの変更が先に NOT NULL 化を足すのでそちらが名指しされる（NOT NULL 化を足さない DB の計算列は、上の項目のとおり付与そのものを数える）。
  - 名指しは `SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange`（制約ごとに 1 件・Detail は「制約名 (断られうる文, …)」）。同じ文が列が空でないと通らない変更（`RequiresEmptyColumn`）にも当たるときは、`ConstraintRebuildAroundEmptyColumnChange` だけで名指しする（1 回の走査で 3 種類を分け、1 つの文は 列が空でないと通らない → 長さの上限 → 既存の行 の順の最初の 1 つだけに入れる）。
  - 長さの上限（既定値なしの宣言 `LengthLimits`＝MySQL だけ）を超えうる文は、別の種別 `SyncPlanWarningKind.ConstraintRebuildAroundLengthLimit` で名指しする。行の値に依らず断られ、利用者が直すのは行でなく図の列の長さなので、画面の文を分ける。その位置の列の型で、キー（列の変更ではその列が入る主キー・一意制約・外部キーの両端、付けるキーではその列）の合計と、1 行の合計（列の変更・列の追加・表の追加）を求める。足す表は、表を作る文に書く主キー・一意制約を数え、文面は表の名前だけ（`CREATE TABLE 表`）にする。長さを決められない列（`text` など）を含むキーは超えうるとみなす。
  - 行を写し直す文（既定値なしの宣言 `RevalidatesOnRowCopy`＝MySQL だけ）は、日付の列を持つ表の、その場で済まない列の変更・外部キーの追加（子の表だけを見る）・主キーの解除を、既存の行で断られうる文に数える（`Refusals` の `CopiesRows` の 1 か所）。同じ同期で足して使えない日時で埋まる列（`timestamp` の NOT NULL）も、足した後の文では日付の列に数える。付け直す外部キーは自分自身も名指しに入り、新しく足すだけの外部キーは前に外れた制約があるときだけその制約を名指しする。
    - 壊すと：MySQL で、日付の列に 0000-00-00 がある表の同期が 1292 で断られ、先に外した外部キー・主キーが知らされずに消えたまま残る。
    - ガード（長さの上限と行の写し直し）：期待の行 `plan-index-key-*`・`plan-copied-dates-*`（網と実 MySQL）・表明 1b の受け入れ（注 `warned-length-limit-exempt`）・`SchemaSyncWarningTextTests`。
  - 断られうる文そのものが付け直す制約（作り直す一意制約・主キーの変更の主キー）も名指しする（その文が断られると旧の形も残らない）。付け直さない暗黙の削除（端が消える外部キー・構成列が消える一意制約・主キーが置き換える一意制約）も、後ろの断られうる文があれば名指しする（消すはずの表・列や置き換える主キーが来ない）。利用者が選んだ削除は消えてよいので数えない。2 つの警告とも同じ規則。
  - 断られるとみなす文（前寄せの等級 Presumed＝測っていない型の組の列の変更・結びの事実の無いキーの削除・MySQL の子の端のキーの削除。`Refusals.FindPresumed`）を前寄せした計画では、前寄せしなかったほかの Presumed の文の前で外して後ろで付け直す制約も `SyncPlanWarningKind.ConstraintRebuildAroundPresumedRefusal`（Detail は「制約名 (断られるとみなす文, …)」・範囲は付ける文を含む）で名指しする。前寄せは 1 文しか移せないので、移した文が通ると後ろの Presumed の文が断られうる。前寄せした文そのものと、上の 2 種別が名指す位置は数えない。必ず断られる文（Certain）を前寄せした計画は名指ししない：同期は先頭の文で断られて何も適用されないので、名指しは当たらない警告になる。Presumed の文が 1 つだけで前寄せした計画も、先頭より前に外れるのは消えたまま残ってよい削除だけなので名指ししない。前提を連れて移せずに前寄せしなかった計画（`src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの暗黙の外し直し」）は、その文の前後で外れる制約も名指しする。
    - 壊すと：Oracle の測っていない型の組の列の変更 2 つ・MySQL の子の端のキーの削除 2 つを持つ同期で、前寄せした文が通って後ろの文が断られ、その前で外した外部キーが名指しされずに消えたまま残る（6 回目の効果測定の 6PE1 の残り）。
    - ガード：期待の行 `plan-name-around-presumed-refusal-two-unmeasured-type-changes-oracle`・`plan-name-around-presumed-refusal-two-child-side-key-drops-mysql`（網と実 DB。実 MySQL は名指しした fk_e だけが外れたまま残る）・対照の `plan-name-around-presumed-refusal-certain-moved-first-is-not-named-oracle`・`plan-name-around-presumed-refusal-single-presumed-is-not-named-oracle`・`plan-name-around-presumed-refusal-kind-change-is-named-once-oracle`（列が空でないと通らない変更の警告だけ）・表明 1b の受け入れ（注 `warned-presumed-refusal-exempt`）・静的な規則 D9（R3 の予言のときだけ名指しを受け入れる）・`SchemaSyncWarningTextTests`。
  - 暗黙コミットの方言だけ（トランザクションの方言は失敗で巻き戻る）。
- 壊すと：重複・NULL・長すぎる値・行のある表・計算列で文が断られたとき、外部キー・主キー・一意制約が知らされずに消えたまま残る（MySQL・Oracle）。
- 親の表か列ペアを変える作り直しの付ける文は、その外部キー自身を名指しする（断られうる文そのものが付け直す制約）。計算列のある表の列の削除は、その前で外して後ろで付け直す巻き添えの制約を名指しする。
- ガード（計算列が読む列の削除と、親を移す作り直し）：期待の行 `plan-row-dependent-change-drop-computed-source-names-collateral-fk`（5 方言の実 DB。暗黙コミットの方言は作り直しの外部キー fk_gt だけが外れたまま残る）と対照の `realdb-computed-source-drop-of-unread-column-commits`（式が読まない列の削除は 5 方言ともコミットし、暗黙コミットの方言は fk_gt をその削除の前後の制約として名指しする＝表の単位の保守側の名指しを網と実 DB で固定する。式の依存を取り込んで列の単位へ絞るときは、この表明を意図して変える）・対照の `plan-row-dependent-change-drop-of-computed-column-itself-is-not-named`・`plan-row-dependent-change-drop-column-of-table-without-computed-columns-is-not-named`（計算列そのもの・計算列の無い表の列の削除は名指ししない）・網羅の行 `coverage-{sqlserver,postgresql,mysql,oracle}-computed-source-drop-collateral-fk-All`・生成器の行の水準 `computed-source-drop`・期待の行 `plan-arrange-fk-action-only-rebuild-before-parent-retarget-names-retarget`・形の行の必ず含む行 `m4-pd1-reorder-retarget-parent`。
- ガード：期待の行 `plan-row-dependent-change-pk-onto-duplicates-names-primary-key`・`plan-row-dependent-change-unique-rebuild-onto-duplicates-names-unique`・`plan-row-dependent-change-not-null-on-fk-column-names-fk`・`plan-row-dependent-change-add-unique-names-collateral-fk`・`plan-row-dependent-change-add-not-null-column-names-collateral-fk`・`plan-row-dependent-change-computed-source-names-collateral-fk`・`plan-row-dependent-change-pk-reorder-is-not-named`（5 方言の実 DB・暗黙コミットの方言は名指しした制約だけが外れたまま残る）・`plan-empty-column-change-intermediate-rebuild-names-fk`（同じ文は列が空でないと通らない変更の警告だけ）・生成器の行の水準（必須の形 `duplicate-data`・`null-data`・`shorten-below-data`・`not-null-add-on-rows`・`computed-source-change`）・静的な規則 R10 と D9（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「静的な規則」）・表明 1b の受け入れ（注 `warned-row-dependent-change-exempt`）・`SchemaSyncWarningTextTests`・`DialectDocsTableTests.ForeignKeyRebuildTable_MatchesDeclarations`。
