# SyncPlanFuzz の詳細：形の行・来歴・期待の行

索引は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 形の行

- `SyncPlanShapeRows`（登録簿の部分 `ShapeRows`）は、主キーの変更 7 × 参照する外部キーの数 3 × 型の変更 16 × 明示の操作 9 × 一意制約の数 3 × 参照先のキー 2 × 外部キーの両端の型 3 × 巻き添えの外部キーの変更 3 × 主キーと同じ列の一意制約 2 × 足す外部キー 5 × 親の列 u のデータ 4 × 最初の子の外部キーの ON DELETE 4 の網羅の配列（必ず含む行を足して 489 行）。P1 と Q6 の 3 つ組を含むことを網が表明する。
  - 型の変更の `DivergentEnds` は両端を別々の型へ変える：最初の子 c1 を int → bigint（宣言の範囲で互換）、参照される親の列を int → varchar(10)（互換でない）にし、c1 の表を目標の図の先頭へ移す（実 DB の取込の並びと同じく子の変更が先＝網の図では親の表が先に並ぶので、移さないと形が出ない）。前寄せが先頭で断られる文を選ぶこと（静的な規則 M1）を見る。
  - 型の変更の `DivergentEndsStringLength`・`DivergentEndsStringLengthAcrossPrefix`・`DivergentEndsStringLengthInBand`・`DivergentEndsStringLengthLatin1` は、参照される親の列とそれを参照する子の列を水準の長さと文字集合の varchar で作り（親・子・d は行 0）、最初の子の長さだけを伸ばして（DB の今の型の表記の括弧の後ろ＝文字集合の指定は保つ。網の DB 側の図は書き、実 DB の取込は書かない。同期は列の照合順序を読み直して保つ＝`ScenarioTarget.SetStringLength`）、親の列を int へ変える（子の表を先頭へ移す）。MySQL は外部キーを張ったまま、長さの頭のバイト数（255 バイト以下は 1 バイト・256 バイト以上は 2 バイト）を変えずに伸ばす変更だけを受ける：20 → 30 文字（utf8mb4 で 80 → 120 バイト・受ける）・20 → 64 文字（80 → 256 バイト・断る）・64 → 100 文字（256 → 400 バイト・受ける＝文字数だけでは 64〜255 の帯で判定できない）・latin1 の 40 → 70 文字（40 → 70 バイト・受ける。utf8mb4 なら断る＝1 文字あたりのバイト数の計算の腕。列ごとの文字集合は MySQL の型の表記だけが書けるので MySQL だけ作る）。外し直しの方言の前寄せの腕（3 回目の効果測定の PE1・台帳の項目 `pe1`）を見る。網は列のバイト数と文字集合（製品の取込の事実と同じ型 `SchemaColumnByteLength`）を、取込の代わりに DB 側の図の型の表記から求め（`SyncPlanFuzzDialect.ColumnByteLengths`）、DB 側の取込の結果（`SchemaImportResult.ColumnByteLengths`）に入れて製品の計画（`SyncPlanContext.FromImport`）と静的な規則 R2 へ渡す（関係 N1・N2 の計画も同じ。N2 は表名・列名を畳む）。実 DB の総当たりは、製品の取込が読んだ事実をそのまま製品の計画と R2 へ渡す（取込が事実を落とすと、MySQL の水準の行で製品が前寄せし、表明 1b・1c が赤にする）。期待の行の網は、行の計画の文脈（`Context`）の既定値と最大バイト数を静的な規則へ渡す。足す外部キーの水準は p.id を整数とみなすので組まない。
  - 型の変更の `DivergentEndsDecimalPrecision` は、参照される親の列とそれを参照する子の列を decimal(10,2) で作り（親・子・d は行 0）、最初の子の列を decimal(12,2) へ伸ばし、親の列を varchar(10) へ変える（子の表を先頭へ移す）。2026-11-29 の実測で Oracle・PostgreSQL は子の精度の変更を外部キーを張ったまま受け、親を文字列にする変更は断る（ORA-02267・42804）。MySQL は子の精度の変更も断る（1832）。製品の宣言（`AreForeignKeyCompatibleTypes`）が保守側に数える精度の違いを「必ず断られる」と判定して前寄せする誤り（4 回目の効果測定の 4PE2・台帳の項目 `m4-pe2`）を、網の M1 と実 DB の表明 1c で見る。両端の型の `Wider` と足す外部キーの水準は、文字列の長さの水準と同じく組まない。
  - 型の変更の `ChildNotNull` は、最初の子の外部キーの列を NULL 許容で作り NOT NULL にする。最初の子の外部キーの ON DELETE（`ChildOnDelete`）は NoAction・SetDefault・SetNull・Cascade で、SetDefault・SetNull の行は子の列を NULL 許容で作る（SET DEFAULT は DB が作らない MySQL・Oracle では作らない）。SET DEFAULT × NOT NULL 化は、外部キーの暗黙の付け直しを SQL Server が Msg 1762 で断る形（PE3・台帳の項目 `pe3`）。
  - 明示の操作の `WidenUnique` は、u と定数の列 x（どの行も 7）の一意制約 `uq_p_ux` を足す（u の一意制約の上位集合）。親の列 u のデータ（`UniqueColumnData`）の `NullRepeats` は u を NULL 許容で作って最初の 2 行を NULL にする（x と組むと一部が NULL の重複）。一部が NULL の重複を重なりとみなす DB（測った事実 `SyncPlanFuzzDialect.UniqueComparesPartiallyNullKeys`＝Oracle と、NULL どうしを等しいとみなす SQL Server）では、追加を既存の行で断られる文として宣言する。SQL Server は u の一意制約の下に NULL を 2 行持てないので、`NullRepeats` × 一意制約あり の行を作らない。u の一意制約を参照する子と、u へ移す主キーは `NullRepeats` と組まない（データで断られる別の形を持ち込まない）。複合のキーの水準は、u の一意制約を NULL 許容の列 y と組んだ (u, y) に張り、`WidenUnique` は (u, y, x) を足す：`CompositeNullRepeats` は u も y も NULL 許容で最初の 2 行が両方 NULL（全部 NULL 許容のキーは証拠にならない）、`CompositePartialNull` は u が NOT NULL で値がどれも違い、最初の 2 行の y だけが NULL（一部だけ NULL 許容のキーは証拠になる＝NULL の行も比べるので、Oracle も (10, NULL) の 2 行目を INSERT で断る）。複合のキーの水準は u だけの一意制約を参照する子と、u の一意制約を外す・変える操作と組まない。断られた追加の前で外した外部キーが知らされること（台帳の項目 `pa1`）を見る。一部だけ NULL 許容の側の知らせは、期待の行 `plan-row-dependent-change-widen-unique-over-partly-nullable-key-is-detached` が見る。
  - 足す外部キーの `OrphanChild` は、表 e に親に無い値（900 番台）の行を入れて外部キーを足す（既存の行で断られる文として `FuzzLiveSchema.DataFailures` に宣言する）。外部キーの追加の並び（静的な規則の D9 の並び・表明 1b）を見る。
  - 明示の操作の `RenameKeepAndAddUnnamedOnOld` は、名前を保って一意制約の列を u から w へ変え、元の列 u に名前の無い一意制約を足す（一意制約 1 つの行だけ）。一意制約の差分の名前の段と列集合の段が重なる形（`src/QuickER.Provider/CLAUDE.md`「一意制約の差分」）。
  - 明示の操作の `MoveOntoAddedUnique` は、名前を保った一意制約を u から w へ移し、w に名前の無い一意制約を足す（目標の図は w に一意制約を 2 つ持つ。一意制約 1 つの行だけ・Oracle と SQLite は作らない）。両方を選んで計画がどちらも作り、`src/QuickER.Provider/CLAUDE.md`「一意制約の差分」の残る一意制約の前提の除外が外さないことを見る。
  - 明示の操作の `ChangeFirstDropOthers` は、最初の一意制約の列を u から w へ変え（作り直し）、ほかの u の一意制約を外す。`ChangeAllUniques` は u の一意制約を両方とも作り直す（(w) と (u, w)。SQLite は作らない＝同じ列の並びの UNIQUE を 1 つの索引にまとめて取り込む。PostgreSQL は DDL が同じ列の 2 つ目を表の後ろの `ALTER TABLE` で足すので作る）。どちらも一意制約 2 つの行だけで、u を参照する外部キーがあれば支えうるキーが全部外れて削除の組が前寄せされる。組の並べ替え（付け直す削除を最後へ）と、付け直すキーが 2 つのときの作り直しの除外（`src/QuickER.Provider/CLAUDE.md`「外部キーの暗黙の外し直し」）を、網の D9 と実 DB の表明 1b の規則 2 で見る。
  - 一意制約を外す・変える操作（`DropUnique`・`DropAllUniques`・`RenameKeepAndAddUnnamedOnOld`・`ChangeFirstDropOthers`・`ChangeAllUniques`）は名前で引き、その名前が無ければ同じ列集合の名前の無い一意制約を引く（`ScenarioTarget.DropUniqueOn` / `ChangeUniqueOn`）。SQLite は取込が一意制約の名前を持たないので、名前で引くと何も外さなかった（SQLite の 177 行のうち一意制約を外す 58 行。普段の実 DB で流す 22 行を含む）。同じ列集合の一意制約を 1 つの索引にまとめる DB では、`DropAllUniques` の 2 つ目は何も外さない。
  - 型の変更の `BothEndsKindChange` は、参照される親の列（主キーを参照すれば `p.id`、一意制約なら `p.u`）と、それを参照する子の列すべて（c1..cN と、主キーを参照するなら `d`）を varchar(10) へ変える（親・子・d は行 0）。子を 1 つでも残すとその外部キーが同期後に食い違って名指しされ、予告の警告が途中の状態の失敗を隠すので全部を変える。
  - 足す外部キー（`AddedForeignKey`）は、外部キーの無い表 `e`（行 0）を置き、目標の図で `e(p_ref_0, p_ref_1)` から `p(id, k)` への外部キーを足す。水準は最初の列の型（`IntChild`・`BigIntChild`・`VarCharChild`）で、2 列目は `p.k` と同じ型（外部キーの両端の型の水準が作る k の型の違いを持ち込まない＝宣言の外で DB が受け入れる組を R8 に予言させない）。
  - 参照先のキー（`ReferencedKey`）：子の外部キーが親の主キーか `p.u` の一意制約を参照する。外部キーの両端の型（`ForeignKeyTypes`）：Wider は外部キーを張った後に参照される親の列を bigint にする（子の列は int のまま＝DB が受け入れる型の違う外部キー）。主キーの変更の `MoveToUniqueColumn` は主キーを `p.u` へ移し、型の変更の `ChildNullability` は最初の子の外部キーの列の NULL 許容だけを変える。
  - 外部キーの両端の型の `DecimalOtherKeyColumn` は親の主キーの 2 列目 `k` だけを小数にする（子の `p_ref_1` は int のまま。型の変更の水準は `k` を変えないので、複合外部キーの型の決まらない組が DB の受け入れている違いを持つ。bigint にしないのは、整数の幅の宣言で互換になり形が消えるため）。型の変更の `ChildKindChange` は最初の子の外部キーの列を int → varchar(10) にする（`c1` は行 0。Oracle は行のある列の型の種類を変えられない＝ORA-01439）。明示の削除の `DropAllUniques` は `p.u` の一意制約を全部外す（一意制約 2 つの行だけ）。
  - 巻き添えの外部キーの変更（`CollateralFk`）の `AlterOtherForeignKey` は親の主キーを参照する表 `d` を足し、その外部キーの ON DELETE を CASCADE へ変える（作り直しの外部キーが計画の前の方で外れる）。`RetargetParent` は行のある表 `d` の外部キー `fk_d_p` を、同じ名前・同じ列名のまま行 0 の新しい親の表 `p2`（主キーは p と同じ列名で d の列と同じ型）へ移す（`ScenarioTarget.SetParentByColumnNames`）。d の行の値は p2 に無いので、付ける文を既存の行で断られる文として宣言する（`FuzzDataFailureKind.AddForeignKey`）。d の表を目標の図の先頭へ移す（今の計画器は選んだ項目の文を暗黙の付け直しより前に並べるので、移さなくても付ける文は c1 の付け直しより前に来る）。親を行 0 で作る型の変更の水準（`BothEndsKindChange`・`DivergentEnds` の族）とは組まない（d が親の値の行を持てない）。親の表だけを変える作り直しを「そのまま付け直す」に数える外部キーの追加の並びの誤り（4 回目の効果測定の 4PD1・台帳の項目 `m4-pd1`）を、網の D9 の並び・D9 と実 DB の表明 1b で見る。主キーと同じ列の一意制約（`PrimaryKeyTwin`）は `uq_p_pk(id, k)` を張る。
  - 網羅の配列の後ろに、指摘の形の完全な行（`SyncPlanShapeRows.RequiredRows`＝P5-2 の試運転の L1・L4・2 回目の V1・V3・V4・V6、修正 AC2 の V8〔両端の種類の変更 × d の作り直し〕・型の違う外部キーの追加 2 つ〔BigIntChild・VarCharChild〕、修正 AH の前寄せ〔DivergentEnds × 参照 1 × d の作り直し〕・外部キーの追加の並び〔主キーの並べ替え × 参照 1 × OrphanChild〕、修正 AH2 の前寄せの組の並び〔一意制約 2 つ × 参照先 Unique × 参照 1 × ChangeFirstDropOthers〕と付け直すキーが 2 つの組〔同じく ChangeAllUniques〕、3 回目の効果測定の PA1〔WidenUnique × NullRepeats × 一意制約 1 つ × d の作り直し・同じく主キーの並べ替え・複合のキーの全部 NULL 許容と一部だけ NULL 許容〕・PE1〔DivergentEndsStringLength × 参照 1 × d の作り直し〕・PE3〔ChildOnDelete SetDefault × ChildNotNull〕、4 回目の効果測定の 4PD1〔主キーの並べ替え × 参照 1 × RetargetParent〕・4PE2〔DivergentEndsDecimalPrecision × 参照 1 × d の作り直し〕の 21 行）を、含まれていなければ足す（全因子の起こり得る割り当てでなければ例外）。この行は普段の実 DB にも入れる。
    - 必ず含む行は名前を持つ（`RequiredRow`。分岐の軸の台帳の指摘のセルが指し、新しい行と新しい水準は札を持つ＝`tests/QuickER.Tests/TestSupport/CLAUDE.md`「分岐の軸の台帳と新しい行の札」）。
  - Oracle は一意制約 2 つの行を、SQL Server・MySQL は両端の型の違う外部キーを作れない（Msg 1778・エラー 3780＝DB の事実）ので両端の型が Same でない行を、`SupportsUniqueConstraintOnPrimaryKey` が偽の方言（Oracle・SQLite）は主キーと同じ列の一意制約の行を作らない。行の数は PostgreSQL 473（latin1 の水準を作らないので全行より少ない）・SQLite 237・MySQL 179・SQL Server 175・Oracle 114（2026-11-29 に水準 RetargetParent・DivergentEndsDecimalPrecision を足す前は PostgreSQL 453・SQLite 205・MySQL 173・SQL Server 164・Oracle 113、2026-11-26 に因子 2 つと水準を足す前は PostgreSQL 365・SQLite 174・Oracle 107・SQL Server・MySQL 139。網羅の配列を作り直すと、方言が作らない組〔Oracle の一意制約 2 つ・SET DEFAULT・SQL Server の NULL の重複〕が行のどこに入るかが変わるので、方言ごとの行の数は全行の数に比例しない。途中の版では Oracle が 91 行まで減った）。全行の 489 行は MySQL だけが作る latin1 の水準を含む。
- 網と夜間の実 DB は全行を流す。普段の実 DB は 2 因子の網羅に要る行（MySQL 125 行・SQLite 119 行・SQL Server 119 行・PostgreSQL 114 行・Oracle 90 行）と必ず含む行だけを流す（合わせて MySQL 138・SQLite 136・PostgreSQL 135・SQL Server 131・Oracle 99 行。2026-11-29 に水準を足す前は 2 因子の網羅に要る行が MySQL 111・SQLite 110・PostgreSQL 107・SQL Server 106・Oracle 95 行で、合わせて PostgreSQL 126・MySQL 122・SQLite 122・SQL Server 117・Oracle 98 行。2026-11-26 に因子を足す前は 2 因子の網羅に要る行が PostgreSQL 76・SQLite 76・Oracle 71・SQL Server・MySQL 77 行）。
  - 2 因子の網羅に要る行は方言ごとに、その方言が作る行で作れる組を、その方言の行から選ぶ（`SyncPlanShapeRows.PairwiseRowIndexesFor`）。全方言で 1 つの部分を選ぶと、方言が作らない行の分だけその方言の組が普段の実行から抜ける。
- 夜間だけの行の項目は範囲 `方言/scenarios/nightly`。実 DB の総当たりは夜間の実行でだけ受け持ち、網は常に受け持つ。

## キーの照合

- 外部キーの列ペアは対応の集合で比べる。`SyncPlanFuzzRunner.PairSetText` が「親の列>子の列」の組を並べ替える。製品の差分は並びを見ずに比べ、参照先のキーの並びを要する方言は付け直しをキーの並びにするため。
- 規則表 `SyncPlanFuzzOracleTests` の `rule5-composite-foreign-key-reordered-pairs-remain` / `rule5-composite-foreign-key-swapped-pairs-lost` が固定する。

## 来歴の行

- `SyncPlanHistoryRows`（PostgreSQL・登録簿の部分 `HistoryRows`）は、DB の来歴 × 子の表名の長さ × 目標の図で足す 2 本目の名前の無い外部キー（足さない・別の親・同じ親）の全積 6 行。
  - 来歴の水準は `SyncPlanHistory.Current`（今の DDL）だけ。以前の版の DDL の来歴（縮めない長い既定名を PostgreSQL が切り詰めた名前）は、差分がその名前を同じ外部キーとみなさなくなったので水準ごと外した（切り詰めた名前の作り直しは期待の行 `diff-long-default-pg-truncated-fk-name-is-recreated`・`realdb-long-default-pg-truncated-fk-name-is-recreated-once` が受け持つ）。
- 来歴の規則は版ごとの規則を関数で持つ（公開版の DDL 生成器は使わない）。
  - `SyncPlanHistories.Apply`：DB 側の図の名前の無い外部キーを名付けてから DB を作る。
  - `Forget`：目標の図ではその名前を外す（利用者の図は名前を付けていない）。
- 来歴は現実にあり得る状態だけを作る。DB には外部キーが 1 本だけで、2 本目は後で図に足す。
- 6 行とも、差分が来歴どおりで（図を変えない行は差分なし・2 本目の行は外部キーの追加だけ）、網では規則が失敗を予言せず、実 PG では既定の同期がコミットして取り込み直した差分が空になる。
  - 合格側の `pass-` の行と期待が逆なので `NetProblems` / `RealProblems` は別の関数。
  - 網は行が実際に作った状態（来歴・縮める前の既定名が上限を超えたか・2 本目を足したか）を `CoverageCounter` で数えて全組を表明する。

## 期待の行と実 DB の段

同期の差分と計画の単体テストと、実 DB の同期の統合テストは、期待の行 `SyncPlanExpectationRows`（`SyncPlanExpectationRows.*.cs`・行は `ExpectationRow`・表は `ScenarioTable`）に寄せてある。

### 行の構成と網での照合

- 行は次を持つ。
  - DB 側の図：`Live`（QuickER の DDL で作る）か `LiveSql`（生の SQL）。
  - 目標の図：`Target` / `TargetFromLive`。
  - 選び方。
  - 行を流す方言（能力）。
- 網（DB を使わない）では `SyncPlanCapabilityNetTestsBase.ExpectationRows_Match` が、差分と計画の期待を面ごとに照合する。面は `diff` / `holds` / `follows` / `refused` / `passes` / `items` / `sections` / `warnings` / `excluded` / `rebuilds` / `reorders` / `sources` / `exception`。
  - `holds`・`follows` は、初めから選ばない追加の理由と、選び方を当てた後に続けて選ばれる項目。`refused`・`passes` は、必ず断られる変更と、一緒に選べば通る変更。
  - 選び方を書かない行は、製品の初めの選択（差分に `InitialSelection.Apply` を当てた直後）のまま流す。
- 新しく足す行（減るだけの写しに無い行）は札を持ち、実方言を 1 つでも持つなら全実方言に流す（網の能力の鍵と、実 DB の段を持てば実 DB の段の方言の両方）。外す方言は札の `Except(方言, 理由)` に書く（`tests/QuickER.Tests/TestSupport/CLAUDE.md`「分岐の軸の台帳と新しい行の札」）。

### 実 DB の段

- `.OnRealDatabase(r => …)` で実 DB の段を持つ行は、方言ごとの `SyncPlanFuzzTestsBase.ExpectationRows_MatchOnRealDatabase`（5 方言の派生・`SyncPlanRealStage.cs`）が実 DB でも流す。
  - 流れは「DB 側の図を作る → 取込 → 目標の図との差分 → 選び方 → 計画 → 実行 → 取り込み直し」。
  - 目標の図は既定で別の Guid 空間。`PreserveIds(理由)` は例外で、今は使う行が無い。
- 総当たりと同じランナー（`SyncPlanFuzzRunner.RunCaseAsync`）の汎用の表明 1〜5（1b・1c・1d・5b・5c・5d を含む）を照合する。
  - 表明 1：失敗は、断られた**その文**に理由がある（下の「断られた文の理由」）。
    - 理由は 5 つのどれか：計画が「必ず断られる」と名指しした（`SyncPlan.RefusedChanges`）・残る予告の警告がその文を指す・選んだ変更そのものの、外部キーとキーの食い違いだとテストの側の事実（`SyncKeyFacts`）が答える・ケースが宣言したデータの失敗（`FuzzLiveSchema.DataFailures`）・文の種類と DB のエラーの表（`SyncRefusalReasons` の `RowAndLimitRefusals`）に、行か長さの上限で断られる組として載っている。
    - 流す前の知らせがあることは理由にしない。知らせは外す制約を必ず名指しするので、理由に数えると、文の並びを誤って断られた同期が全部緑になる。
    - 表に無いエラーは赤。測ってから、行か上限で断られる組だけを足す（計画の並びで避けられる断り方〔残る外部キーが使うキーの削除など〕は `NamedRefusals` に置き、計画の名指しか、その文を指す警告か、`SyncKeyFacts` の答えを求める）。行か上限で断られる組でも、流す前の知らせが 1 件も無ければ赤（外す制約の無い同期は `ExpectsUnwarnedFailure` で宣言する）。
    - 付ける文は、名指しした変更の制約の名前まで、断られた文の制約と同じこと（MySQL の主キーを付ける文は名前を書かないので、名指しが同じ表の主キーの変更であること）。残した古い側と重なる作り直しは、DB が型や NULL でなく名前か定義の重なりを答えるので、名前の重なりのエラーは型と NULL の理由でも受ける。その理由が正しいことは静的な規則 W9 が見る。
    - 付け直せない SET NULL の外部キーの警告（`SetNullOnNotNullColumn`）が理由になるのは、キーを外す文では、文の表が警告の外部キーの親のとき、列を変える文では、文の表がその外部キーの子の表のときだけ。
    - 外れたまま残った制約は、全部が流す前の知らせにあること（表明 1b と関係 N8）。
  - 表明 1b：失敗で消えてよい制約だけが消える。
  - 表明 1c：暗黙コミットの方言で同期が失敗したら、前寄せした列の変更（計画の先頭の `MovedFirstCount` 個の文のうちの列の変更）の列の型が同期の前のまま（違反の頭 `moved-first column changed although the sync failed:`）。前寄せは必ず断られる文を先頭へ移して何も変えずに失敗させるので、前寄せした文が通って後ろの文が断られたら前寄せの誤り。警告の種類にもデータの失敗にも依らずに掛ける（予告の警告が型の食い違いだけの失敗に絞っていたため、空の列の警告と一緒に出る Oracle の前寄せ＝4 回目の効果測定の 4PE2 を見ていなかった）。ただし、前寄せした列の変更が測っていない型の組（方言の答えが「分からない」）のときは掛けない（通ることがあると知って前寄せしている）。加えて、失敗を予告する警告（`SyncPlanStaticRules.NonPredictingWarnings` 以外）がどれも型の食い違い（`ForeignKeyColumnTypeMismatch`）で、ケースが宣言したデータの失敗でもないとき、選んだ列の変更の列の型がすべて同期の前のまま（`SyncPlanFuzzRunner.TypeMismatchPromiseBroken`・違反の頭 `altered column changed although only a type mismatch warning predicted the failure:`）。警告の文言は「DB は変わりません」と約束し、計画は断られる文を先頭へ移して何も変えずに失敗させる。外した制約は名指しの警告があると表明 1b が受け入れるので、列の型で見る（3 回目の効果測定の PE1 の再現の形 1 は 1b を名指しの警告で通り抜けていた）。判定の行は `SyncPlanFuzzOracleTests.TypeMismatchPromiseBroken_JudgesOnlyTypeMismatchPromises`。
  - 表明 1d：DDL を全部取り消せる方言（SQL Server・PostgreSQL・SQLite）で同期が失敗したら、DB は同期の前と同じ（図の差分と列の既定値の違いが 0 件・違反の頭 `failed sync changed the database:`）。表明 1b は制約の消失だけを見る。判定の行は `SyncLossMatrixTests.ChangesAfterRollback_ReportsWhatWasNotRolledBack`。
  - 表明 2 / 2b / 3：選んだ項目が消え、新しい差分が出ず、選ばなかった項目が残る。
  - 表明 4：選んだ変更の外の列属性が変わらない。選んだ列の変更が NULL 許容の変更を述べたかは、変更前と図の列の実効の値（`ColumnNullability.AllowsNull`）で比べる（静的な規則 U1 と同じ読み方。NULL 許容の印のまま比べていたため、図で主キーへ足して印を残した列の NOT NULL 化を「選んでいない」と誤っていた＝期待の行 `plan-computed-type-change-diagram-only-computed-added-to-key-states-not-null`。生成器の主キーの列は印を外す〔`SetPrimaryKey`〕ので、乱数の種の答えは変わらない）。
  - 表明 5：行数と取込の警告。新しく出た取込警告は、図が採番の略記（`ITypeCatalog.IsAutoNumber`）で書いた列を、選んだ表の追加か列の追加で作ったときの、その列の `AutoIncrementLost` だけを説明できるとみなす（`SyncPlanFuzzRunner.NewImportWarnings`・違反の頭 `new import warning:`。自己検査 `SyncPlanFuzzOracleTests.NewImportWarnings_AreExplainedOnlyByRequestedAutoNumber`）。これに加え、同期の前の取込警告が同期の後に消えたら、選んだ項目で説明できない限り違反にする（`SyncPlanFuzzRunner.LostImportWarnings`・違反の頭 `import warning lost:`）。取込が表の中の物を捨てた種別（`SchemaImportWarningKinds.RebuildLosesTableContent`）は、その表の削除か名指しした列の削除を選んだときだけ説明でき、ほかの種別はその表に触れる選んだ項目か、計画の `TableRebuildDropsColumnAttribute` の警告で説明できる。外部キーの警告は Subject が列でないので、その外部キーの子の列の削除では説明できない（今は生成器・期待の行がその形を作らない。限界は関数の remarks）。
  - 表明 5b：コミットした同期の前後で、両方にある表の両方にある列（計算列を除く）の NULL の行の数が同じ（`SyncPlanFuzzRunner.NullCountChanges`・違反の頭 `null count changed:`）。型を変えた列も比べる。比べないのは選んだ表の追加・削除の表と、選んだ列の追加・削除の列。数え方は `SUM(CASE WHEN 列 IS NULL THEN 1 ELSE 0 END)`（SQL Server の `COUNT(列)` は text・ntext・image を受けない）。同期は値を書き換えないので、NULL の数が変わるのは値が黙って書き換わったとき（SQLite の rowid の別名へ写した NULL が採番の値に変わる形）だけ。番号は、期待の行の実 DB の段だけの汎用の表明 6 と重ねない。
  - 表明 5c：コミットした同期の前後で、両方にある表の両方にある列の、取込の既定値の式（`ColumnDefaults`）が同じ（消えた・現れたも含む。`SyncPlanFuzzRunner.ColumnDefaultChanges`・違反の頭 `column default changed:`）。型を変えた列も比べる。比べないのは、選んだ表の追加・削除の表と、選んだ列の追加・削除の列と、計画が `TableRebuildDropsColumnAttribute` で名指しした表（SQLite の再構築は既定値を落とすと告げて進める）。列の変更が既定値を読み直して保つ約束（`src/QuickER.Provider/CLAUDE.md`「列の変更が保つ属性」）の総当たりの守り。
  - 表明 5d：同期の前（取込の前）に発火できたトリガーが、コミットした同期の後も発火できる（`SyncPlanFuzzRunner.NewlyBrokenTriggers`・違反の頭 `trigger can no longer fire after the committed sync:`）。判定は方言の `SyncPlanFuzzDialect.BrokenTriggers`（SQLite だけが製品の実行器と同じ `SqliteTriggers.CollectBroken` を通す。ほかの方言は null で比べない）。もとから発火できないトリガーと、表と一緒に消えたトリガーは数えない。テーブル再構築はトリガーの本文を検証しないので、製品が黙ってトリガーを壊す形の総当たりの守り（`src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」）。判定の行は `SyncPlanFuzzOracleTests.NewlyBrokenTriggers_CountsOnlyTriggersBrokenBySync`。トリガーの無い行・種は `sqlite_master` の読み取りが 2 回増えるだけ（期待の行 109 行で約 +0.08 秒）。
  - 表明 5g（結びの事実）：同期の前と後の Oracle の取込が返した外部キーは、全部がちょうど 1 件の結びの事実（`SchemaImportResult.ForeignKeyBindings`）を持ち、事実の名指すキーが親の表に在る（`SyncPlanFuzzRunner.ForeignKeysWithoutBinding`・違反の頭 `foreign key without binding:`）。取込が事実を落とすと、計画がどのキーの削除も断られるとみなす。
  - 表明 5e（先回りの並び）：作り直す表を計画する方言（`SyncPlanFuzzDialect.PlansTableRebuilds`＝SQLite）で、計画器を同じ入力で呼んだ事実の、ビューの規則が先回りの並びから求めた作り直す表の集合（`AssessmentFacts.LiveDependentRebuildProjections`）のどれもが、周が止まったときの状態の作り直す表を含む（`SyncPlanFuzzRunner.ProjectedRebuildProblems`・違反の頭 `projected rebuilt tables miss`）。先回りの作り直す表が最終の計画の作り直す表を含むという主張を文章の根拠だけにしないため（並びの全体は含むとは限らないので比べない。`src/QuickER.Provider/CLAUDE.sync-selection.md`「除外の周」）。集合は判定器を持つ実 SQLite の取込でだけ求められるので、実 SQLite の期待の行の Fact が、照らした集合が 1 つ以上であること（空振りしないこと）を確かめる（いまは 55）。mutation 実証済み（先回りの集合を空にすると赤）。
  - 表明 5f（位置で読むビュー）：コミットした同期の前後の両方で読めるビューの、前後の両方にある出力の列が、同期の前に読んだ元の列が同期の後も残るのに別の元の列（式を含む）を読むようになったら違反にする（`SyncPlanFuzzRunner.ShiftedViewColumns`・違反の頭 `view column reads another column after the committed sync:`）。元の列は方言の `SyncPlanFuzzDialect.ViewColumnOrigins`（SQLite だけが `GetSchemaTable` の BaseTableName・BaseColumnName をテストの側で読む。ほかの方言は null で比べない）。出力の列は位置でなく、名前（大文字小文字を区別しない）と同じ名前の中の何番目かで組む（列の並びの無い `SELECT *` のビューは表の今の列へ展開し直すので、位置で比べると正しく動くビューを違反に数える）。元の列が消えた出力の列・式の出力の列・片方にしか無い出力の列と、計画が `TableChangeShiftsPositionalDependent` で名指ししたビューは数えない。トリガーの位置の書き込みは発火させないと値の対応が分からないので判定しない。読めるまま別の列を読むビューは表明 1 も実行器の前後の比較も拾わないので、製品の位置の規則（`src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」）を製品の判定器と別の読み取りで照らす。判定の行は `SyncPlanFuzzOracleTests.ShiftedViewColumns_CountsOnlyRemainingOriginsReadElsewhere`。
  - 表明 5h（主キーの名前）：コミットした同期の前後の両方で主キーを持つ表の、主キーの実際の名前が綴りまで変わらない（`SyncPlanFuzzRunner.PrimaryKeyNameChanges`・違反の頭 `primary key name changed:`）。主キーの列を替えた表も比べ、選んだ表の追加・削除の表だけを除く。判定の行は `SyncPlanFuzzOracleTests.PrimaryKeyNameChanges_CountsEveryRenamedKeyOfKeptTables`。
- 実 DB の段だけの汎用の表明 6：行の後に、製品の取込・実行器が DB のファイルを掴んでいない（`SyncPlanFuzzDialect.HeldFileProblem`。ファイルの DB の SQLite だけが実装し、DB のファイルを排他で開けるかで見る）。
  - SQLite の方言の自分の接続（行数・探針・問い合わせ・空のファイルの作成）はプールしない。製品と同じ組み方の接続文字列でプールすると、製品の掴みとテストの接続を区別できない。取込の接続文字列は画面と同じ `SqliteConnectionStringFactory.Build`。
  - Linux の排他は SQLite のロックと関係しないので、Windows のジョブでだけ効く（→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「ファイルを掴まない接続」）。総当たりの種には掛けない。
- 実 DB の段だけの汎用の表明 7：行が `RealStage.OutsideFile`（`OutsideFileMode`）で行の DB の外にファイルを置いたとき、行の後にそのファイルが製品の取込・計画・実行器で作られていない（`Absent`）・表が `keep` だけのまま（`ExistingDatabase`）（`OutsideFiles.Problem`・違反の頭 `generic assertion 7:`）。生の準備（`RawSetup`）の `{outside}` が方言の `SyncPlanFuzzDialect.OutsideFilePath`（SQLite だけ。行ごとの DB と同じフォルダ）になる。DB の定義の原文の後ろに足した `ATTACH`・`VACUUM INTO` が製品の接続で流れないことを確かめる行（`realdb-schema-text-*`＝`src/QuickER.Provider.Sqlite/CLAUDE.md`「DB の定義の原文を流す前の判定」）だけが宣言する。
- 行が `RealStage.RunSavedFileAfter(文)` を宣言すると、接続の設定を変える文の後に、保存したファイル（`SyncScriptFile.Compose`）の中身を流す。設定の違うほかのクライアントで流したときの答えを見る行だけが使う（MySQL の行 `realdb-mysql-saved-file-in-cp932-session-keeps-expression-default`）。
- 行の実 DB の期待の面は `outcome` / `error` / `script` / `before` / `after` / `afterdiff` / `missing` / `restored` / `probe:名前` / `probe-before:名前`。前後が同じことは `Unchanged()` / `ProbeUnchanged()`。
- 図に入らない制約のように、計画が前もって言わない物に断られて止まる行は、`RealStage.RestoresAfterStop()` を宣言する。止まった後に、画面と同じ順で一覧を作り、戻す文を 1 つずつ流して取り込み直す。
  - 面 `Missing` は一覧に出た制約、面 `Restored` は戻した後の DB。`RestoredUnchanged(除く行)` は、止まるまでに流れた変更の行だけを除いて、戻した DB が同期の前と同じことを見る。戻す文が断られれば `refused` の行が入って赤になる。
  - 一覧が期待と違うか、断られるはずの変更が通れば赤。途中で止める位置を選ぶ `SyncFailureReplay` は、この行を流さない。
  - 使う行：`plan-outside-foreign-key-*`・`plan-disabled-constraint-*`・`realdb-mysql-foreign-key-checks-*`。
- 行数と NULL の数を数える SQL は、図の表の名前で引き、DB に断られたときだけ、前後の空白を除くと同じ名前になるただ 1 つの表の綴りで引き直す（`SyncPlanFuzzRunner` の `DatabaseSpellingsAsync`）。図は名前の前後の空白を除いて持つので、空白だけの名前の表を図の名前では引けない。同期スクリプトには使わない（製品が書いた SQL をそのまま流す）。
- 既知の失敗の一覧は通さない。違反はすべて赤にする。
- 計画の面の期待は、実 DB の計画でも網の計画と比べる。取込が持ち帰る事実か並びが網の図と違う行は `RealStage.PlanDiffersFromNet(理由, 方言)` に書く。宣言した方言で食い違いが無ければ、余分な宣言として赤になる。
- ランナーの計画の文脈には取込の `ColumnDefaults` も渡す（画面と同じ。既定値のある列の型の種類の変更を J2 の警告で名指しする。総当たりの種も同じ文脈で計画する）。
- 実 DB の段の Fact は種を使わないので、夜間の目印を付けずに普段の CI で流し、網羅の計数に数えない（決定的な行と同じ）。

### DB の前提の作り方

- `Prepare`：取込の前の文。
- `LiveSql`：`RealOnly` を含む（網では流さない）。
- `Setup`：取込の後の行の投入。
  - 網の図（計算列の印 `Column.IsComputed` を持つ列）と実 DB の計算列をそろえる行は、`Setup` で DDL が普通の列で作った表を生の SQL で作り直す（`SyncPlanExpectationRows.RealComputedColumns.cs`。SQLite の `ALTER TABLE ADD COLUMN` は STORED の生成列を足せない）。網でも計算列のある表の計画を照らせる。
- 主キーの別名（`ExpectationSchema.PrimaryKeyNames`）で空く既定の主キー名を持つ一意制約は、DDL の図から外し、別名を付けた後に生の SQL で足す（`ExpectationRealCase` の 1 か所。製品の DDL の入口は、その図を名前の重なりとして断る）。取り込んだ図がその一意制約を名前と列つきで持たなければ、行を失敗にする。
- `InTableSchema`：図のスキーマの名前。能力の宣言・取込・静的な規則・損失の規則が、同じ名前を読む（行は `SyncPlanExpectationRows.TableSchemas.cs`）。
- `ConnectAs`：製品の取込と同期の実行器だけを、別の利用者でつなぐ（既定のスキーマがほかにある利用者・表を作る権限の無い利用者。利用者は `Setup` で作る）。
- `RawSetup`：実行器の検査を通さない文。SQLite で孤児行やビューを作る行が自分で `PRAGMA foreign_keys` を切り替える。
- `Teardown`。
- 管理者の接続：`AdminSetup` / `AdminTeardown` / `AdminQuery`（Oracle の SYSTEM・MySQL の root。使う行は Oracle の 1 行）。
- カタログは探針 `Probe`（`SyncPlanCatalogProbes`＝方言ごとの決まった問い合わせ）と行ごとの `Query` で読む。

### 計画が警告しない失敗

- 計画が警告しない失敗は `ExpectsUnwarnedFailure(理由)` の行でだけ受ける。汎用の表明 1 を外すのはこの行だけで、表明 1b は外さない。
- 理由は「データの都合：」（計画は列の値を見ない）か「モデルの外の物：」（計画が見ないビューなど）で始める。
- `Outcome` に `failed:` と断片を書き、`Unchanged()` で DB が変わらないことを表明する。途中まで流れる方言で止まる行は、`RestoresAfterStop()` と `RestoredUnchanged()` で、戻せば同期の前と同じになることを表明する。

### 行の書き方の照合

- `SyncPlanExpectationRows.Table` が表を作るときに `RealStageProblems` が照合する。見る形は次のとおり。
  - 実 DB の段の期待が無い。
  - 手で組む項目の行。
  - `Live` と `LiveSql` のちょうど一方でない。
  - 網で流さない行に網の期待がある。
  - 行の能力に無い方言。
  - 宣言していない探針。
  - 方言に無い探針。
  - `ExpectsUnwarnedFailure` の理由・`Outcome` の欠け、`Unchanged()` と `RestoredUnchanged()` のどちらも無い。
  - `RestoresAfterStop()` を宣言しないのに、面 `missing`・`restored` の期待を書いた。
- 方言ごとの行の数の下限（`MinimumRealRowsFor`＝`Real{方言}RowCount`＋方言をまたぐ行＋SQLite 以外の 4 方言のビューの行 `RealViewRowCount`）を、実 DB の Fact の `CoverageGuard.AtLeast` が照合する。
- DDL の注記は `*DdlNoteTests` に残してある。
- mutation 実証済み（src の同期の計画〔`SyncPlanner` と `Sync/`〕・`SchemaDiffService`・方言の同期スクリプト・能力と識別子の宣言を書き換えると、移した行がそろって赤になる）。

## 総当たりの表明と運用

### 表明 1b の規則

- `SyncPlanFuzzRunner.FailedSyncConstraintLosses` の規則 1〜5：
  1. 削除を選んだ制約は消えてよい。
  2. 作り直しを選んだ制約は旧か新の形で残る。主キーが置き換える一意制約（計画の警告 `UniqueConstraintReplacedByPrimaryKey` が名指しした表・列集合）も作り直しとみなし、同じ列集合の主キーが残っていればよい（警告の無い一意制約・列集合の違う主キーは数えない。形の行で主キーを一意制約の列へ移す形が付け直しの失敗に重なって見つかった＝製品は意図どおりに一意制約を主キーへ置き換えている）。
  3. 主キーの変更を選んだ表の主キーは旧か新の形で残る。
  4. 表と列の削除で消えてよいのは、その表・列が実際に消えたときだけ。
  5. ほかは残る。
- 参照先のキーを選んだ変更が無くす外部キー自身（テストの側の事実 `SyncKeyFacts.LosesParentKey`）の消失だけは受け入れる。作り直しに重なったものは注 `warned-alter-foreign-key-exempt:{own-failure|collateral}` として数える。
- 流す前の知らせ（`DetachedConstraintNotice`）が名指しした制約（外部キー＝子の表と名前・主キー＝表・一意制約＝表と名前か列の並び）の消失も受け入れ、注 `noticed-constraint-exempt` として数える（docs の約束どおりの部分適用）。知らせに無い制約・別の表の主キーは違反のまま。ただし、断られた文が計画の側で前もって分かるもの（名指しの要る断り）で、静的な規則もそれを予言していたら、知らせがあっても受け入れない（計画はその文を先頭へ移すか、制約を外さずに済ませる）。規則表の行は `noticed-*`・`notice-on-other-*`。
- 違反の文に `(rule n; warned=…; dropped-before-failure=…)` を添える。
- 規則は `SyncPlanFuzzOracleTests`（DB なし・1 規則 1 行の表）が固定する。mutation 実証済み。
- 失敗した種の警告の内訳と、「失敗を予告しない種類の警告しか無いのに失敗した種」を出力する（測るだけ）。

### 照合のまとめ方

- 必須の形の表明と網羅しない組の照合は、普段の既定の種の数が 50 以上の方言で行う（門は `SyncPlanShapeSeeds.AssertsRequiredShapes` と `checksGaps`）。5 方言とも普段の数が 50 以上（SQLite 2000・MySQL 150・SQL Server 100・PostgreSQL 100・Oracle 60）で、`SyncPlanShapeSeedGuardTests.DialectsWithManyRegularSeeds_DeclareNoShapeSeeds` がどの方言も既定の数で表明することを固定する。
  - PostgreSQL・Oracle の普段の数は、2026-11-14 の実 DB の測定（PostgreSQL 600 種 1 分・Oracle 300 種 3 分 40 秒。どちらも決定的な行を含む）から決めた。PostgreSQL は 1 種が約 50 ms なので 100、Oracle は 1 種が PostgreSQL の数倍なので門を少し超える 60 にとどめ、欠ける組を網羅の行で埋める。Oracle の夜間は 300 種（夜間の 3 夜＝2026-11-24・25 の実測で、120 種が 2.4〜4.2 分。300 種でも Oracle のコレクションの直列は、同じジョブのいちばん長い直列より短い）。同じ測定の 300 種で、種 221 が生成器の穴＝計算列が参照する列を広げる形を見つけ、生成器を直した。
  - 形の種（派生の `ShapeSeeds`）は、普段の種の範囲の外で、普段の種に出ない実 DB の必須の形を出す種と、出すはずの形の組。今は Oracle の種 102（`drop-unique-member-alone`。同じ測定の 300 種で初めて出るのが種 102）だけ。PostgreSQL は必須の形が 43 種までに全部出るので持たない（2026-11-13 に普段の 15 種・4 種で置いた PostgreSQL の種 43・Oracle の種 6・32 は、普段の数を増やして範囲の中に入ったので外した）。
  - 単独の種でない実行は、流した種の範囲に無い形の種を乱数の種の後に流し（`SyncPlanShapeSeeds.ToRun`）、結果を普通の種と同じく既知の失敗の照合へ渡し、必須の形の表明の対象に足す。夜間は形の種が種の範囲に入るので重ねて流さない。単独の種の実行では流さず、照合もしない。
  - 形の種は種の指紋の記録の外にあるので、形の種が宣言した形を出さない（流れなかったものも含む）と、種の数に依らず `SyncPlanShapeSeeds.Problems` が種を名指しして赤にする。門と流し方は `SyncPlanShapeSeedGuardTests`（DB なし）が単独の種・既定・明示の数・夜間の指定ごとに固定する。mutation 実証済み（生成器が `fk-on-unique`・`symbol-name` を作らない・形の種をずらす）。
  - 選び直し：生成器を変えて形の種が形を出さなくなったら、その方言を夜間の種の数で `QUICKER_SYNC_FUZZ_LOG` 付きで流して種ごとの形（記録の `shapes:` の行）を読み、普段の種に欠ける形を出す種を普段の種の範囲の外から貪欲に選び直して `ShapeSeeds` を書き換える。普段の種に新しく欠ける形が出たときも同じ手順で足す。
  - 必須の形の表明は、さらに流す種の数が普段の既定の数以上のときだけ行う（網と同じ）。既定より少ない数を明示した実行（変異テストの SQLite の 100 種）では表明せず、出力に 1 行書く。2026-11 の測定では SQLite は 50 種で `drop-pk-column-alone` が欠けて 70 種で揃い、100 種の余裕は 2 倍に満たなかった。
  - 網羅しない組の照合は、`CoverageReport.AssertGaps` が既定の種の数で流したときだけ行う（明示の数では照合しない）。
- 既知の失敗の照合・行の問題（合格側の行・来歴の行・網羅の行の `SyncPlanCoverageRows.MissingKindProblems`・形の種）・必須の形の表明・網羅しない組の照合は、全部を集めて 1 つの失敗にする。どれかの赤がほかを隠さないため。実 DB の総当たり（`SyncPlanFuzzTestsBase`）と能力の組の網（`SyncPlanCapabilityNetTestsBase`）の両方で、網羅しない組の照合（`CoverageReport.AssertGaps`）を最後の失敗の直前に呼び、その `XunitException` の文を問題の 1 つに足す。
  - 網羅しない組の照合の文は「SyncPlan の網羅しない組（方言）: …」（網も同じ）で始まり、まとめた失敗の末尾に並ぶ。生成器を変えて網羅の行の種が形を変えたときも、網羅の行の赤と、同じ変更で普段の種から欠けた組が同じ回に出るので、行の選び直しと欠けの埋め方を 1 回で決められる。
  - 照合はほかの問題の有無に依らず必ず呼ぶので、夜間の既定の種の数の「夜間なら埋まる組」の出力はいつも書かれる。
  - 網羅しない組の一覧の宣言の誤り（`CoverageDeclarationException`）は集めずにそのまま投げる（既知の失敗の照合に混ぜない＝`TestSupport/Engines/Coverage.cs` の方針）。宣言の誤りがあると、ほかの問題は報告されない（直すと出る）。
  - mutation 実証済み（Oracle の網と実 DB）：網羅の行の問題を出す変異（網の手で書いた行の期待の変更の種類を足す・実 DB の種の行の種をずらす）と、網羅しない組の一覧から項目を 1 つ消す変異を同時に入れると、網羅の行の問題と網羅しない組の欠け（網 37 件・実 DB 5 件）が 1 つの失敗に並ぶ。照合を最後の失敗の後ろに置いた並びでは網羅の行の問題だけが出る。片方だけの変異の文は並びに依らず同じ。
- 夜間に見つけた失敗は `SyncPlanFuzzKnownFailures` に載せる。項目の名前・乱数の項目の数え方・決定的な行は、その一覧のコメントに書く。
- 直した形の項目（`4m-p6-doomed-rebuild`・`candidate-key-re-add-collateral`・`nightly-oracle-100-111`）は一覧から消してあり、行は回帰の網として残る。
- 受け入れの項目 `nightly-sqlite-pk-nonunique`（値が一意でない列への主キーの付け替えを DB がデータで断る）は、行 `sqlite-pk-nonunique` の既存の行で断られる文の宣言（`AddPrimaryKey`）へ移して一覧から消した。一覧は今は空。DB の事実で断られる文は、一覧の受け入れより宣言を先に使う（宣言は表明 1 だけを外し、表明 1b は掛ける）。
- ガード：`SyncPlan/Fuzz`・`SyncPlan/CapabilityNet`。

### 1 種の例外

- 1 種の処理（生成器・ランナー）の予期しない例外は、その種の失敗（`seed threw:`）として記録して次の種へ進む（`SyncPlanFuzzRunner.RunGuardedAsync`）。取り消しは止める。
- 例外でテストごと止まると、それより前の種の違反が報告されずに隠れるため。
- 固定は `SyncPlanFuzzRunnerGuardTests`（Docker 不要）。
