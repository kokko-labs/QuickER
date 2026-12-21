# SyncPlanFuzz（同期計画の総当たりと期待の行）

`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/` のテストのエンジンの規則。
実 DB の総当たり（`SyncPlanFuzzTestsBase`）に、DB を使わない網と決定的な行を足し、同じランナー（`SyncPlanFuzzRunner`）と既知の失敗の一覧（`SyncPlanFuzzKnownFailures`）で照合する。
エンジンの共通の枠組み（種・既知の失敗・網羅の計数・次元表・登録簿・夜間の目印）は `tests/QuickER.Tests/TestSupport/CLAUDE.md`「エンジンの核（Engines/）」を参照する。
同期計画の製品の規則（`SyncPlanner`・`SchemaDiffService`）は `src/QuickER.Provider/CLAUDE.md`「差分と同期」と、同期の総当たりの節 `src/QuickER.Provider/CLAUDE.md`「同期の総当たりと期待の行」を参照する。

## 静的な規則

- `SyncPlanStaticRules.Evaluate` は、逐次 DDL の 4 方言だけを対象に、実際の計画の文を順に DB 側の図へ当てて DB が断る最初の文を予言する。再構築の方言は判定しない。再構築の方言かの判定は規則が自分で持ち、製品の `TableRebuildDialects.Requires` を呼ばない（生成器の除外の連鎖の水準も同じ。製品の判定と独立していることが守りの意味）。
- 規則は 14 個。
  - R1：参照されているキー・表を、外部キーが残ったまま外す（MySQL は先頭の列の索引も）。ほかのキーが残れば外部キーが残るかは、2026-12-03 のコンテナでの実測の写し（`SyncPlanFuzzDialect` の方言ごとの事実。製品の宣言 `ForeignKeySupportAfterKeyDrop` を読まない）で決める。
    - Oracle は外部キーが結んだキー 1 つを外せば、ほかのキーが残っても断る（ORA-02273）。結びは DB 側の事実（`foreignKeyBindings`）で読み、実 DB は取込の `ForeignKeyBindings`、網は DB 側の図から DB と同じ作った順（CREATE TABLE の主キー → 一意制約の宣言順で、列集合の同じ最初のキー）で合成する（`SyncPlanFuzzDialect.ForeignKeyBindings`）。
    - MySQL は結ばず、8.4 の既定（`restrict_fk_on_non_standard_key=ON`）で参照する列と列も並びも同じキーが 1 つも残らないときだけ断る（1553）。列集合だけ同じで並びの違うキーと、参照する列を先頭に持つ長いキーは残る支えに数えない（外すキーは先頭に持つものも数える）。
    - PostgreSQL・SQL Server も結んだキーの削除を断る（依存のエラー・Msg 3725）が、トランザクションの方言で前寄せを流さないので、残る支えの判定は列集合のまま（予言の失敗は巻き戻る）。
    - 規則が列集合で数えていた間は、Oracle で結んだ主キーの解除・MySQL で並びの違うキーしか残らない削除を「通る」と予言し、製品が前寄せしない誤り（5 回目の効果測定の 5PE1・台帳の項目 `m5-pe1`）を網が捕まえられなかった。期待の行は `SyncPlanExpectationRows.KeyDropBinding.cs` の 6 行。
  - R2：SQL Server で、一意制約・主キー・外部キーが使う列の型を変える。外部キー（両端）は列の変更で外部キーを外し直す方言（SQL Server・MySQL）で数え、MySQL が外部キーを張ったまま受ける変更（可変長の型を長さの頭のバイト数を変えずに伸ばす＝測った事実 `SyncPlanFuzzDialect.AcceptsForeignKeyColumnChangeInPlace`。相手の端との型の組は R7 が見る）は数えない。数えていたため、MySQL が受ける子の端の長さだけの変更を製品が前寄せし、断られる親の変更を後ろに残す誤り（3 回目の効果測定の PE1）を、製品と同じ予言で M1 が通していた。測った事実は規則表 `SyncPlanFuzzOracleTests.AcceptsForeignKeyColumnChangeInPlace_FollowsMeasuredFacts` が固定する。
  - R3：MySQL で、外部キーの先頭の列を支える索引を外す。支える索引には、外部キーが作った索引と、取込が持ち帰らない一意でない索引（期待の行の DB 側の事実 `UnimportedIndex`＝実 DB の段は取込の後に `CREATE INDEX` で足し、網は `FuzzLiveSchema.UnimportedIndexes` で規則へ渡す）を数える。製品は取り込まない索引を知らないので、子の端のキーの削除を断られるとみなして前寄せする（等級 Presumed＝`src/QuickER.Provider/CLAUDE.md`「外部キーを支えうるキー」）。
  - R4：方言の名前の範囲で名前が衝突する。範囲は方言名で分けた DB の事実（`SyncPlanStaticRules.NameScopeCollides`。製品の宣言 `ConstraintNameScope` を読まない）で、どの方言もスキーマの中だけ（`SyncPlanStaticRules.SameSchema`＝最初の `.` で分けた成分。修飾の無い名前は SQL Server が `dbo`・PostgreSQL が `public`、既定のスキーマの名前を図が持たない Oracle・MySQL は修飾した名前どうしだけをスキーマの名前で比べ、修飾の無い名前はどのスキーマとも同じとみなす）。規則表 `SyncPlanFuzzOracleTests.NameScopeCollides_StaysInsideSchema` が固定する。
    - 2026-11-29 に、全表・全外部キーを見てスキーマを見なかった範囲を、スキーマの中だけに緩めた（予言を減らす変更）。スキーマを見ない R4 は製品の外しすぎ（4PB2）と同じ誤りを持っていた。緩めた木で網・期待の行の網の違反は 1 つも消えなかった（判定役だけを変えた比べ）。
    - 緩めた根拠は方言ごとの実 DB の段の期待の行（DB が別のスキーマに同じ名前の制約を持てる）。SQL Server は `realdb-name-collision-same-unique-name-in-two-schemas-is-accepted-sqlserver`（dbo と sales に同じ名前の一意制約と外部キー・4PB2 の再現の対照）。PostgreSQL・MySQL・Oracle は `realdb-name-collision-same-names-in-other-schema-are-accepted`：別のスキーマ（PostgreSQL の sales・MySQL のデータベース・Oracle の管理者の口で作るユーザー OTHER）に一意制約 uq_os と外部キー fk_os を置き、同期が接続先のスキーマへ同じ名前の一意制約と外部キーを足してコミットする（実 DB の取込は接続先のスキーマだけを読むので、製品の名前の重なりの判定を通らずに DB の事実だけを照らす）。範囲が表より広い名前が証人で、PostgreSQL は一意制約（索引の名前）・MySQL は外部キー・Oracle は両方。
  - R5：候補キーの無い参照の外部キーを足す。
  - R6：SQL Server・MySQL・Oracle で表の最後の列を消す。
  - R7：列の型を変えた後、残す外部キーのその列を含む組の両端を DB が必ず断る（PostgreSQL 42804・Oracle ORA-02267。外し直しの方言は R2 が先に当たる）。
    - 断る組は、総当たりの方言の部品が持つ測った事実（`SyncPlanFuzzDialect.RefusesForeignKeyTypes`）で判定する。製品の宣言（`AreForeignKeyCompatibleTypes`）は「真なら DB が必ず受け入れる」保守側なので、宣言が偽の組の一部を DB は受け入れる（PostgreSQL は子が整数か小数で親が小数の組と、`char`・`varchar`・`text` のどの組。Oracle は NUMBER どうしと CHAR の単位語の違い）。
    - 宣言が偽で、事実が「断る」とする組だけを予言する（PostgreSQL は数値と文字列・子が小数で親が整数・子が浮動小数点数で親が整数か小数、Oracle は NUMBER と文字列・固定長と可変長。PostgreSQL・Oracle の測っていない組は予言しない）。MySQL は 2026-11-30 の実測（mysql:8.4 の外部キーの追加）で受ける組＝小数どうし（精度・スケールを問わない）と char・varchar のどの組だけを予言せず、ほかの宣言が並べられない組は予言する（測った断る組は int と decimal・decimal(10,0) と int・varchar と int・double と decimal・int unsigned と int＝3780）。製品の `MySqlForeignKeyTypes` は読まない（製品は小数どうしを分からない組と答え、前寄せの等級 Presumed で扱う。断られるとみなす文が 2 つ以上あり必ず断られる文が無い計画は、製品が前寄せしなかった文の前後を名指しし、生成器がその形を作らないことを作らない形の Pending `SyncPlanFuzzGenerator/unmeasured-fk-type-pair-moved-first` が名指す。照合は `SyncPlanFuzzOracleTests.ProductRefusesForeignKeyTypes_MatchesMeasuredFacts`）。SQL Server は宣言の否定のまま。事実の表は規則表 `SyncPlanFuzzOracleTests.RefusesForeignKeyTypes_FollowsMeasuredFacts` が固定する。
    - MySQL の精度の違う小数の外部キーは、作れても親と同じ値の子の行を断る（子の値が NULL の行だけを持てる）ので、値のある子の行を持つ表への追加はデータで断られる。「必ず断る」組ではないので予言しない（データの失敗はケースの宣言＝R10）。DB の答えは期待の行 `realdb-fk-add-with-type-difference-accepted-by-mysql-is-named-and-commits` が、同期の後に同じ外部キーを直接足す問い合わせで 4 方言とも書き下す（製品はこの組の追加を外して名指しするので、計画に R8 の届く文は現れない）。この組を生成器の水準にしないことは、作らない形の宣言（`SyncPlanFuzzNotGenerated` の MySQL の DB が受ける外部キーの型の組）に書いた。
    - MySQL を宣言の否定から事実の写しへ替えた（予言を減らす変更）木で、網・期待の行の網の違反は 1 つも消えなかった（2026-11-30。判定役だけを替えた木と替える前の木の失敗はどちらも 0 件で、MySQL の新しい腕が「断らない」と答えた呼び出しは網の全部の種・行で 0 回）。
    - 宣言で予言していたため、型の変更の幅（整数 → 小数・固定長と可変長の入れ替え）が外部キーの列に当たると、DB が受け入れてコミットした同期を予言の外れ（違反）にしていた（夜間の実 DB の PostgreSQL の種 425・487・565・Oracle の種 64・116）。
    - R2 が外し直しの方言しか見ないため、PostgreSQL・Oracle の互換でない型への変更を予言できなかった（P5-2 の試運転の 2 回目の V4）。文を順に当てた途中の状態の型で比べるので、外部キーの両端を同じ別の型へ 1 列ずつ変える途中の状態も予言する（修正 AC2 の V8）。
  - R8：外部キーを足す文で、組の両端のその時点の型を DB が必ず断る（MySQL 3780・SQL Server 1778 / 1753・PostgreSQL 42804・Oracle ORA-02267）。DB 側の図の外部キーが同じ型のまま持っていた組（外して付け直す文）は、DB が受け入れたので数えない（状態の読み込みで組と両端の型を記録する）。断る組の判定は R7 と同じ測った事実。選んだ外部キーの追加の両端の型を見る規則が無かったため、live の列どうしの型の違う外部キーの追加が警告なしに断られるのを予言できなかった（修正 AC2）。
  - R9：同じ列の並びに一意制約を 2 つ張れない方言（`SupportsUniqueConstraintOnPrimaryKey` が偽の逐次 DDL の方言＝Oracle の ORA-02261）で、足す一意制約の列の並びが、その時点で残る一意制約か主キー（主キーの中の順）と同じ。一意制約どうしも主キーとも列の並びで比べるのは、実測（Oracle 23）で Oracle が `UNIQUE (a, b)` と `UNIQUE (b, a)` を両方持て（2026-11-29）、主キー (a, b) と一意制約 (b, a) も両方持てた（2026-11-30。どちらの順で作っても受け、同じ並びの一意制約だけを断る）ため。製品も「DB の同じ制約か」を列の並びで比べる（`src/QuickER.Provider/CLAUDE.md`「一意制約の差分」）。名前の無い一意制約の削除は、状態から同じ列の並びの一意制約を先に外す。規則表 `SyncPlanFuzzOracleTests.SameColumnKey_PredictsOnlySameOrderKey` が固定する。
    - 主キーとの比べを列集合から列の並びに直した（予言を減らす変更）木で、網・期待の行の網の違反は 1 つも消えなかった（2026-11-30。直す前と後の `~SyncPlan&RequiresDocker!=true` はどちらも失敗 0 で、主キーと列集合が同じで並びの違う一意制約の追加に R9 が当たった呼び出しは、網の全部の種・行で 0 回〔規則表の自己検査の行だけ〕）。
  - R10：ケースが宣言した既存の行（とモデルの外の依存）で断られる文（`FuzzLiveSchema.DataFailures`）。照合は種類ごと（外部キーの追加は子の表と実効名・列の変更は表と列・一意制約の追加は表と実効名・主キーの付与は表・列の追加は表と列・計算列の式が読む列の削除は表と列）。宣言した方言の事実で断られない文（`AddNotNullColumnRequiresEmptyTable`・`AlterColumnBlockedByComputedColumn` が偽の方言の列の追加・計算列の参照する列の変更、測った事実 `SyncPlanFuzzDialect.RefusesDropOfComputedSource` が偽の SQLite の計算列の式が読む列の削除）は予言しない。計画は値を見ないので、R10 の予言には予告の警告を求めない（実 DB の表明 1 と同じ）が、D9 は掛ける。網は生成器の宣言で D9 を 5000 種で見るので、断られうる文の名指し（`src/QuickER.Provider/CLAUDE.md`「既存の行で断られうる文の名指し」）を DB なしに確かめる。実 DB でも同じ宣言を渡すので、R10 が予言したのにコミットすれば違反になる（宣言の誤りを捕まえる）。
  - R12：同じ定義の外部キー（子の表・親の表・列の組の集合）を 2 本持てない Oracle（ORA-02275）で、外部キーを足すとき、その時点で残る外部キーと定義が同じ。名前だけを変えた外部キーの追加を、元の外部キーの削除を選ばずに流す形（生成器の水準 `fk-rename`）。製品は計画の依存の除外がこの追加を外して名指しする（`src/QuickER.Provider/CLAUDE.md`「選んでいない変更を前提にする項目」）。名前の重なり（R4）も同じ除外が受け持つ。
  - R11：MySQL で、残す SET NULL の外部キー（方言が書く参照アクション）の子の列を NOT NULL にする（1830）。SQL Server も `SetNullRequiresNullableChildColumn` を宣言するが、検査は外部キーを作るときだけで、NULL 許容だけの列の変更は外部キーを張ったまま通る（期待の行 `realdb-fk-set-null-child-not-null-keeps-that-fk`）。製品はこの文を計画の先頭へ移す。規則が無いと、先頭の文が実際には断られるのに、後ろの別の予言の失敗（R2 など）の前で外した制約を D9 が数える（行の水準 `set-null-child-not-null` を足した網の MySQL の網の種 4527 で見つかった）。
  - R13：SQL Server（測った事実 `SyncPlanFuzzDialect.RefusesSetDefaultOnNotNullColumnWithoutDefault`）で、参照アクション SET DEFAULT（方言が書く ON DELETE か ON UPDATE）の外部キーを、子の列がその時点で NOT NULL で既定値（DB 側の図の取込の既定値）を持たないのに足す（Msg 1762）。選んだ追加と、計画が外して付け直す外部キーの両方を予言する。2026-11-26 の実測では、NULL 許容で既定値の無い子の列を NOT NULL にしてから付け直すと断り、列に DEFAULT 制約があれば受け、外部キーを張ったままの NOT NULL 化は受ける。規則が無いと、DB の SET DEFAULT の外部キーの子の列の NOT NULL 化で付け直しが警告なしに断られる形（3 回目の効果測定の PE3）を、網が DB なしに捕まえられなかった。
  - R14：DB 側の計算列について、SQL Server は ALTER COLUMN を断り（Msg 4928）、NULL 許容の計算列を含む主キーの付与を断り（Msg 8111）、MySQL は計算列を含む主キーの付与を断る（3106）。測った事実（2026-11-29 のコンテナでの実測）は `SyncPlanFuzzDialect.RefusesAlterOfComputedColumn`・`RefusesPrimaryKeyOnNullableComputedColumn`・`RefusesPrimaryKeyOnComputedColumn` で、規則表 `SyncPlanFuzzOracleTests.ComputedColumnRefusals_FollowMeasuredFacts` が固定する。PostgreSQL（STORED）・Oracle（VIRTUAL）は計算列の NOT NULL 化も主キーへ入れる変更も受け、SQLite は作り直しが普通の列にするので判定しない。
    - MySQL は仮想の生成列だけを断り、STORED の生成列なら受ける。図は VIRTUAL と STORED を見分けない（`Column.IsComputed` だけ）ので、総当たりと網の計算列（`MySqlSyncPlanFuzzDialect.AddComputedColumnSql`＝VIRTUAL）に合わせて、MySQL の計算列はどれも仮想とみなす。STORED を作る期待の行（`plan-pk-change-onto-computed-column-nullable-stored`・`plan-pk-change-onto-computed-column-not-null-stored`）の MySQL ではこの予言が外れるが、製品が保守側で主キーの変更を外す（`src/QuickER.Provider/CLAUDE.md`「主キーの同期」）ので、計画に予言の届く文は現れない。
    - DB 側の図の主キーに入っている計算列は DB が主キーに持てている（MySQL が主キーに持てるのは永続の生成列だけ）ので、MySQL でも予言しない（`_keyedComputed`）。期待の行 `plan-pk-change-keeping-computed-key-column-is-not-excluded`（その列を残したまま主キーへ列を足す）が照らし、この区別を外すと MySQL の網でこの行だけが赤になる（2026-11-30。予言を減らす変更で、ほかの網・期待の行の違反は変わらなかった）。
    - 主キーへ入れる計算列の NOT NULL 化（製品の `InjectPrimaryKeyNotNullChanges` が足す列の変更）を予言する規則が無かったため、計算列を主キーへ入れる変更が SQL Server・MySQL で警告なしに断られる形（4 回目の効果測定の 4PB1）を、網が DB なしに捕まえられなかった。生成器の水準 `pk-onto-computed`（下の「生成器と方言の宣言」）と組んで見る。
- 前寄せの規則 M1（`SyncPlanStaticRules.MovedFirstNotFailing`・違反の頭 `static M1:`）：計画が前寄せしたセクション（印 `StepSection.IsMovedFirst`。テストは、テスト側の写しのセクションで読む）の最後の文が、計画の順のその位置で断られると予言される文でなければならない（前寄せの最後がキーの削除か型を変える列の変更か、R11 の方言の NOT NULL 化のときだけ判定）。前寄せした後ろへ予言された失敗が進むなら、前寄せが通る文を移し、断られる文が元の位置に残っている。実 DB の総当たりの結果にも加える（W1 と同じ）。断られるかは測った事実（R7 の `SyncPlanFuzzDialect.RefusesForeignKeyTypes` など）で予言し、製品の宣言（`AreForeignKeyCompatibleTypes`）では残す外部キーの相手の端と並べられないが DB が受ける型の変更の前寄せも違反にする。宣言どおりの振る舞いとして免除していたため、Oracle が受ける子の小数の精度の変更を前寄せし、断られる親の変更を後ろに残す誤り（4 回目の効果測定の 4PE2・形の行の必ず含む行 `m4-pe2-divergent-ends-decimal-precision`）を通していた。免除を外した 2026-11-29 の普段の網では、Oracle の網の種 53（前寄せが通り後ろの別の文が予言される 6・何も予言されない 46・D9 の並び 1）と Oracle の期待の行 3 が赤になり、製品が DB の断る組だけを前寄せする宣言（今は 3 値の `IncompatibleForeignKeyTypeVerdict`・`src/QuickER.Provider/CLAUDE.md`「外部キーの暗黙の外し直し」）へ直して全部消えた。取込が持ち帰らない索引（R3）のある表のキーの削除の前寄せは判定しない：製品はその索引を知らずに断られるとみなして移し、通っても前に外れる制約は無い（失う物は表明 1b と D9 が見る）。同じ理由で、残す外部キーの組を判定役が測っていない型の組（`SyncPlanFuzzDialect.UnmeasuredForeignKeyTypes`＝Oracle の違う系統で断る組に無い組と系統の分からない組）だけにする列の変更の前寄せも判定しない（製品も断られるとみなして移し、断られるかを誰も予言できない。前寄せの前の文を当てた状態で組を読む）。同じ系統の精度だけの違い（4PE2）は受けると測ったものとして判定する。測った組を 1 つでも一緒に作る列の変更は判定する（判定は `SyncPlanFuzzDialect.OnlyUnmeasuredForeignKeyTypes`）。「1 つでも測っていない組を含めば判定しない」へ広げると、測った組と測っていない組を一緒に作る変更を誤って前寄せしても M1 が黙って通す。弱める範囲の守り：生成器は測っていない型の組を作らないので乱数の種には届かず、等級の順は期待の行 `plan-move-first-grade-*`・`plan-move-first-measured-refusal-behind-*-oracle` が固定する。規則表は `SyncPlanFuzzOracleTests.UnmeasuredForeignKeyTypes_AreOnlyOracleUnmeasuredPairs`・`SyncPlanFuzzOracleTests.OnlyUnmeasuredForeignKeyTypes_ExemptsOnlyChangesMakingOnlyUnmeasuredPairs`（広げる変異で行 `oracle-unmeasured-and-measured-accepted-pair-is-judged` が赤）、期待の行は `plan-name-around-presumed-refusal-*-oracle`（判定するとこの行が赤）。
- 予言したのに予告の警告が無ければ違反にする。`NonPredictingWarnings` 以外の警告を予告とみなし、断られる文と警告は結び付けない（実 DB の表明 1 と同じ粒度）。
- 警告の正しさの規則 W1（`SyncPlanStaticRules.SpuriousTypeMismatchWarnings`）は、予言の有無に依らず掛ける：`ForeignKeyColumnTypeMismatch` が DB にある外部キーを名指しするなら、その外部キーに「端の型を計画が変え（`AreSameType` で比べる）、同期後にその組の両端が `AreForeignKeyCompatibleTypes` で並べられない」組がある。
  - DB は今その外部キーを両端の型のまま受け入れているので、計画が型を変えない組の違いを数えて「付け直せない」と言うのは偽の警告。
  - 警告が選んだ外部キーの追加・作り直し（スクリプトが付ける名前）を名指しするなら、その項目の組で判定する：「DB が受け入れた組」（両端とも計画が型を変えず、DB 側の図の外部キーが同じ組を持つ）でなく、同期後に両端が合わない組がある。作り直しは DB にある外部キーと同じ名前を持つので項目を先に見る。製品が受け入れた組の作り直しまで外しすぎる誤りを捕まえる（修正 AC2。壊し方の抜き取りで、DecimalOtherKeyColumn の作り直しを外しすぎる形を名指しした）。
  - 組単位にしたのは、外部キー単位（構成列のどれかの型を変える）だと、複合外部キーのほかの組の型を変えたときに、DB が受け入れている組の違いまで数えた偽の警告が予言された失敗として通っていたため（P5-2 の試運転の 2 回目の V1）。型を変えた組の互換は製品と同じ宣言で判定する。
  - 予告の警告があれば合格にする上の判定は警告そのものの正しさを見ないので、偽の警告が「予言された失敗」として通っていた（P5-2 の試運転の L4）。W1 は、警告が DB にある別の外部キーの名前を名指しする誤り（足す外部キーの名前の取り違え）も捕まえた。
  - 警告が名指しする選んだ追加・作り直しは、計画が外した項目（`SyncPlan.ExcludedItems`）からも探す。実 DB のランナーは外した項目を選んだ項目から除いて規則へ渡すので、親の表だけを変える作り直しを型の食い違いで外すと、DB にある同じ名前の外部キー（古い親）の組で判定して偽の違反にしていた（制約の形の水準の MySQL の 1500 種の種 645 で見つかった。期待の行 `plan-type-mismatch-parent-retargeted-alter-is-excluded-and-named` が実 DB で固定する）。
  - 実 DB の総当たりも、DB に依らないこの規則の違反（頭 `static W1:`）だけは結果へ加える（DB の断る文の並びの違反は実 DB の表明 1・1b が見るので加えない）。
- 警告の正しさの規則 W2（`SyncPlanStaticRules.ReplacedUniquesNotDropped`・違反の頭 `static W2:`）も、予言の有無に依らず掛ける：`UniqueConstraintReplacedByPrimaryKey` が名指しした一意制約は、計画の文の列で、その表の主キーの付与より前に外されている。
  - 警告は「新しい主キーが置き換えるので外す」と告げる。外す文が計画に無いと、Oracle で主キーの付与が ORA-02261 で断られる。警告は失敗を予告しない種類で、文を順に当てる規則（R9 は足す一意制約の側だけ）は主キーの付与と残る一意制約の重なりを見ないので、警告と文の食い違いを直接見る。
  - 照合は、警告の表の一意制約の削除の文のうち、警告の Detail の末尾が文の構成列の並び（`(列, …)`）と同じもの。Detail を列へ分けて読まない（括弧・カンマを含む列名で取り違えない）。
  - 製品は警告と削除の項目を同じ段で作るが、計画の文は同期後の状態（`PostSyncSchema`）が持つ項目の並びから組む。状態を、その削除を足す前の並びから作ると、警告だけが残って削除の文が消える（`src/QuickER.Provider/CLAUDE.md`「同期後の状態と時点」）。普段の網の Oracle の 45 ケース（決定的な行 `oracle-move-pk-onto-referenced-unique`・`oracle-100-111-move-pk-onto-unique` を含む）がこの形を持つ。mutation 実証済み（状態を作る位置を Oracle の注入の前へ動かすと、この規則だけが DB なしで赤にする）。
  - 実 DB の結果にも加える（W1 と同じ）。
- 警告の正しさの規則 W3（`SyncPlanStaticRules.NameScopeOverExclusions`・違反の頭 `static W3:`）も、予言の有無に依らず掛ける：計画が名前の重なり（同期後も残る DB の制約と同じ名前）で外して `SelectedItemRequiresUnselectedItem` で名指しした外部キー・一意制約の追加と作り直し（違反の文は外した項目の種類を書く）と表の追加は、方言の名前の範囲（R4 と同じ `NameScopeCollides`。MySQL の同じ表の外部キーと一意制約は、製品と同じく外部キーの索引の名前で重なるとみなす）で、名指しした DB の制約と本当に重なる。重ならないなら、DB が受ける追加を外しすぎている。
  - 静的な規則は外した項目を見ないので、外しすぎは予言にも D9 にも現れない。製品の名前の範囲がスキーマを見ず、別のスキーマの同じ名前の制約との重なりで追加・作り直しを外していた形（4 回目の効果測定の 4PB2）を、網が DB なしに捕まえる（生成器の水準 `other-schema-named-constraint`・期待の行 `plan-name-collision-*-other-schema-*`）。
  - 名前の重なりの欄は Detail の「名前 (表.名前, …)」の、「.名前」で終わり前の部分が DB 側の図にあるその名前の外部キーか一意制約の表である欄。外す理由がほかにもある項目（列・表・主キーの欄）と、名前に「 (」「, 」「)」を含む制約は判定しない（生成器と期待の行は作らない）。
  - 実 DB の結果にも加える（W1 と同じ）。
- 警告の正しさの規則 W4（`SyncPlanStaticRules.RemainingUniqueOverExclusions`・違反の頭 `static W4:`）も、予言の有無に依らず掛ける：計画が同期後も残る DB の一意制約を前提に外して `SelectedItemRequiresUnselectedItem`（Detail「追加する制約の名前 (残る一意制約の名前, …)」）で名指しした一意制約の追加・作り直しは、名指しした DB の一意制約と同じ列の並びを持つ。並びが違えば、DB が別の制約として持てる追加を外しすぎている（5 方言とも並び違いの一意制約を別の制約として持つ＝`src/QuickER.Provider/CLAUDE.md`「一意制約の差分」）。
  - 欄に「.」を含むもの（名前の重なり＝W3・足りない列）と「PRIMARY KEY」がある項目と、名指しした一意制約が DB 側の図に無い欄は判定しない。比べ方は列名の並びを `SchemaNames.AreSame` で 1 つずつ（製品の比べ方を呼ばない）。
  - 製品が残る一意制約の重なりを列集合で比べていた間は、残る (c, d) を前提に (d, c) の追加を外しても、静的な規則は外した項目を見ないので予言にも D9 にも現れなかった。生成器の水準 `reordered-unique-twin-add`（下の「生成器と方言の宣言」の 13 本目の列）と組んで網が DB なしに捕まえる。実 DB の結果にも加える（W1 と同じ）。
- 警告の正しさの規則 W5（`SyncPlanStaticRules.DefaultPrimaryKeyNameOverExclusions`・違反の頭 `static W5:`）も、予言の有無に依らず掛ける：計画が既定の主キー名の重なりで外して `DefaultPrimaryKeyNameCollision`（Detail「既定の主キー名 (残した表, …)」）で名指しした表の追加・主キーの変更は、名指しした名前がその表の既定の主キー名で、残した表と既定の主キー名が同じで、方言の名前の範囲（R4 と同じ `NameScopeCollides`・主キーは外部キーでない制約）で重なり、残した表の主キーを計画が作る（残した表の追加か新しい主キーの列を持つ主キーの変更が計画の文にある）。
  - 既定の主キー名は製品の関数を呼ばずに `PK_` ＋ 前後の空白を除いて `.` と空白を `_` にした表名で求め（大文字小文字は無視）、30 文字を超える名前（識別子の上限で縮めうる）は判定しない。
  - 名指しした重なる表がほかの規則で外れると、外した項目は重なる相手を失ったまま残る（外しすぎ。`src/QuickER.Provider/CLAUDE.md`「同じ名前の表と列」の残余）。静的な規則は外した項目を見ないので、外しすぎは予言にも D9 にも現れない。重なる表の主キーが計画に無い名指しを違反にして、この形を名指しする。生成器の水準 `default-pk-name-collision`（下の「生成器と方言の宣言」の 14 本目の列）と期待の行 `plan-default-pk-name-collision-*` と組んで見る。実 DB の結果にも加える（W1 と同じ）。
  - 製品が項目の順で最初の項目を残すだけだった間は、期待の行の 4 つの形（残した表の追加が後の周の名前の重なりで外れる・Oracle で主キーが置き換える一意制約に頼る表の追加・組をまたぐ取り下げ・どの候補も先回りに残らない組）で W5 が赤になった（2026-12-21。製品が先回りに残る候補だけを数え、戻す段を持つと 4 つとも緑）。
- 選んでいない列の変更の規則 U1（`SyncPlanStaticRules.UnselectedColumnChanges`・違反の頭 `static U1:`）も、予言の有無に依らず掛ける：計画の列の変更の文（テスト側の写しのセクション `AlterColumn` の項目）は、DB の列の型と実効の NULL 許容（`ColumnNullability.AllowsNull`）を、選んだ項目が述べた変更と主キーの変更の NOT NULL 化のほかに変えない。
  - NULL 許容の変更を述べたとみなすのは、選んだ列の変更（計画が外した項目を除く）が、DB の列が計算列でなく（DB の計算列の NULL 許容は差分に出さない）実効の NULL 許容の違いを述べ、文がその値を書くときと、選んだ主キーの変更（外した項目を除く）の新しい主キーにその列が入り、文が NOT NULL にするとき。型は、選んだ列の変更（NULL 許容化だけを外して型の変更を残す代わりの項目の元の項目を含む）が DB と違う型を述べ、文がその型を書くとき。
  - 判定は製品の項目の列の複製を読まず、選んだ項目の宣言（変更前の列が計算列か・図の列の実効の値）と DB 側の図から独立に決める。実 DB の表明 4（取り込み直した DB の列の属性の差）を、計画の文と DB 側の図だけで DB なしに写したもの。
  - この規則が無い間は、選んでいない列の属性を変える文は実 DB の表明 4 だけが見ていた。計算列の型の変更の項目の列が図の主キーの印を持ち、MySQL・PostgreSQL の同期スクリプトが選んでいない NOT NULL を書く形（夜間 46325350292 の MySQL の実 DB の種 1338・台帳の項目 `nt1-computed-type-pk-nullability`）を、網は DB なしに捕まえられず、普段の実 DB の種数にも出なかった。生成器の水準 `computed-type-change-onto-key`（下の「生成器と方言の宣言」）と組んで見る。
  - 期待の行のうち差分から項目を作る行にだけ掛ける（関係 N3 と同じ。手で組んだ項目は変更前の列を持たないか、DB 側の図と違う列を持ちうる）。実 DB の結果には加えない（表明 4 が同じ形を DB で見るので、二重に数えない）。自己検査は `SyncPlanFuzzOracleTests.UnselectedColumnChanges_FollowSelectedItems`。
- DDL を暗黙コミットする方言では、次を D9 の違反にする。
  - 断られる文より前に外して後ろで付け直す制約。
  - 断られる文そのものが、同じ計画の前の方で外した制約の付け直し（外部キー・作り直す一意制約・主キーの変更の付与）であるとき、その制約（付け直しが断られて消えたまま残る）。前の 2 つの形だけでは、参照先の唯一の一意制約を同じ計画で外しながら列の変更で外部キーを付け直す同期（最後の付け直しが断られる）を、予告の警告があるので合格にしていた（修正 AC2 の形の行 `TypeChange`=BothEndsKindChange × `ReferencedKey`=Unique × 一意制約の削除の MySQL・Oracle の行。実 DB の表明 1b の規則 5 だけが捕まえていた）。
  - 断られる文より後ろの表・列の削除のために先に外す制約。
  - 候補キーの警告を出した外部キー自身は除く（表明 1b と同じ）。
  - 列が空でないと通らない変更・既存の行で断られうる文の警告（`ConstraintRebuildAroundEmptyColumnChange`・`ConstraintRebuildAroundRowDependentChange`）が名指しした制約も除く（製品の契約＝名指しして部分適用を受け入れる。表明 1b の例外と同じ）。警告は表と名前だけを持つので、外部キーと一意制約の両方の身元で照合する。除くのは予言した失敗が R10（データで断られる文）のときだけ。構造の規則（R1〜R9・R11〜R13）の予言はデータに依らず必ず断られるので、名指しでは足りず、計画はその文を先頭へ移すか外し直さないで済ませる（狭めないと、SET NULL の子の列の NOT NULL 化を前寄せしない計画を、新しい警告の名指しで網の乱数の種が見逃した）。
  - 断られるとみなす文の前後の警告（`ConstraintRebuildAroundPresumedRefusal`）が名指しした制約は、予言した失敗が R3（取込が持ち帰らない索引で支えられうる MySQL の子の端のキーの削除）のときだけ除く。製品は取り込まない索引を知らないので、子の端のキーの削除が 2 つあればどちらが断られるかを決められず、1 つを前寄せして残りの前後を名指しする。ほかの構造の規則の予言は製品が言い切れるので、名指しでは足りない。期待の行 `plan-name-around-presumed-refusal-two-child-side-key-drops-mysql` が見る（除かないと網の MySQL のこの行が赤）。
- 同じ方言で、外部キーの追加の並びも D9 の違反にする（違反の頭 `static D9 (order):`・`SyncPlanStaticRules.ReAddsAfterNewAdds`）：前で外した外部キーの付け直しが、新しい外部キーの追加より後ろにあるか、付け直しの段の小さいものが段の大きいものより後ろにある（候補キーの警告の外部キーは除く）。新しい外部キーと親か列の組を変える作り直しは既存の行で断られうるので、後ろの付け直しが走らずに消えたまま残る（`src/QuickER.Provider/CLAUDE.md`「外部キーの追加の並び」）。実 DB の結果にも加える。
  - 段は 3 つ：0＝そのまま（親の表・列の組の集合・参照アクションが外す文の項目〔DB の外部キー〕と同じ）・1＝参照アクションだけが違う・2＝親の表か列の組の集合（並びを見ない）が違う。参照アクションは方言が書く実効値（`EffectiveOnDelete`・`EffectiveOnUpdate`）で比べる。段 1 は行のデータでは断られないが、定義で断られる形（SQL Server の NOT NULL の子の列への SET NULL など）があるので段 0 と分ける。製品の並べ方（`ForeignKeyAddOrder`）は読まず、外す文と付ける文の項目から独立に段を求める。
  - 身元が子の表と名前だけだったため、同じ名前・同じ列名のまま親の表だけを変える作り直しを付け直しに数え、主キーの変更の付け直しより前に並べる計画を通していた（4 回目の効果測定の 4PD1・形の行の必ず含む行 `m4-pd1-reorder-retarget-parent`）。2026-11-29 の普段の網で、MySQL の網の種 3604（参照アクションだけの作り直しが親の表を変える作り直しの後ろ）と Oracle の網の種 4269 も赤になり、製品の順位を 3 段にして消えた。3 段を 1 つの同期に持たせる形は期待の行 `plan-arrange-fk-action-only-rebuild-before-parent-retarget-names-retarget`（網と 5 方言の実 DB）が流す。自己検査は `SyncPlanFuzzOracleTests.ReAddOrderTiers_FollowThreeTiers`（段の組ごとの違反の有無）。
- ガード：`SyncPlan/CapabilityNet`。

## 能力の組の網

- `SyncPlanCapabilityNetTestsBase`（5 方言の派生・DB なし）が、同じ生成器の種で目標の図と計画を作り、静的な規則だけで照合する。
  - 種の数は普段 5000・夜間 20000（`QUICKER_SYNC_CAPNET_SEEDS` / `QUICKER_SYNC_CAPNET_SEED`・夜間の目印つき）。
  - 必須の形の表明（`FuzzShape.RequiredFor`）は、流す種の数が普段の既定の数以上のときだけ行う（種は開始番号からの連番なので、既定の種を全部含むときだけ＝既定で全部出る形はそれより多い種でも必ず出る）。既定より少ない数を明示した実行では表明せず、そのことを出力に 1 行書く。後から足した水準の形は確率でしか出ず、2026-11 の測定では SQLite の `both-ends-kind-change` が種 501〜600 で初めて出た（500 種の変異テストの最初のテストの実行が落ちた）。
  - 網の種 N と実 DB の種 N は別のケース（実 DB は取り込んだ図の並びで変更の乱数を引く）。種の番号には「網の種」「実 DB の種」を添える。
  - 関係 N1（`SyncPlanCapabilityNetRunner.PrimaryKeyNullableFlagProblems`・違反の頭 `relation N1:`）：同じケースの目標の図の主キーの列に NULL 許容の印を立て、差分と計画を作り直して、差分の項目（種類と説明の並び）・計画の警告・外した項目・同期スクリプトが元と同じことを表明する。乱数の種・決定的な行（形の行・来歴の行を含む）・網羅の行のすべてに掛ける（期待の行は手で組む項目を持つので掛けない）。
    - 主キーの列は印に依らず NOT NULL なので、印を読む差分・計画・同期スクリプトの写しを捕まえる（`src/QuickER.Provider/CLAUDE.md`「主キーの列の NULL 許容」）。
    - 選び方は元のケースのものを差分の位置で写す（生成器の選び方は乱数を引くので、2 回呼ぶと種の列が変わる＝種の指紋は変わらない）。
    - DB 側の図には立てない。取込が主キーの列の印を false にそろえ、その印は主キーから外れる列の SQLite の再構築の NOT NULL として意味を持つ（立てると製品の契約の外の入力になる）。
    - 網の時間は差分と計画をもう 1 回作る分だけ伸びる（2026-11-09 の手元で、5 方言のテストの時間の合計が 23.6 秒から 29.6 秒）。
  - 関係 N2（`SyncPlanCapabilityNetRunner.CaseFoldedLiveProblems`・違反の頭 `relation N2:`）：DB 側の図の名前の無い制約に実効名を付けてから、表名・列名を ASCII の小文字へ畳んでも（`FoldLiveNames`）、差分・計画の警告・外した項目が大文字小文字を無視して元と同じことを表明する。差分の名前を図の綴りから求める規則（`src/QuickER.Provider/CLAUDE.md`「差分の名前の綴り」）の一般の回帰の網。
    - 掛けるのは決定的な行・網羅の行の全部と、乱数の種は普段 4 つに 1 つ（種の番号が 4 の倍数）・夜間は全部（`CaseFoldRelationApplies`）。出力に「relation N2 on X of Y seeds」を書く。
    - 同期スクリプトは比べない（名前の無い外部キーを実行時に逆引きして外す文と、名前で外す文が違う）。
    - 縮めた既定名の食い違いは、生成器の長い名前の水準（下の「生成器と方言の宣言」）が作る形で捕まえる。
  - 関係 N3（除外の不動点。`SyncPlanCapabilityNetRunner.ExclusionFixedPointProblems`・違反の頭 `relation N3:`）：計画が外した項目（`SyncPlan.ExcludedItems`）を最初から選ばずに計画を作り直しても、新しく外れる項目が無く、計画の形（実方言は同期スクリプト）が元と同じことを表明する。計画が何も外さなかったケースは何もしない。
    - N3 は外しすぎ（外さなくてよい項目を外した形）を見ない。外した項目を最初から選ばない計画は外しすぎの前と同じ計画になるので、「新しく外れる項目が無い」が破れない。周をまたいでビューの規則が作り直しの理由を数える外しすぎ（`src/QuickER.Provider/CLAUDE.md`「除外の周」の単調でない規則）は、実 SQLite の期待の行と、「期待の行と実 DB の段」の表明 5e（先回りの並び）が受け持つ（網はビューの判定器を持たない）。
    - 製品は除外を何も外れなくなるまで繰り返す周の中で呼ぶ（`src/QuickER.Provider/CLAUDE.md`「除外の周」）。周の外で項目を外すと、2 回目の計画では周の中の判定がその先の項目を外すので、「新しく外れる項目が無い」が破れる。DB の規則を知らずに周の約束そのものを見るので、静的な規則が判定しない再構築の方言（SQLite）にも、予告の警告があって静的な規則が通す形（型の食い違いの除外の後の同じ定義の外部キー）にも掛かる。
    - 警告は比べない（外した項目の名指しは 2 回目には出ない）。選び方は元の項目の印を一時的に落として渡し、必ず戻す（差分を作り直さない）。
    - 一部だけ外す項目（型の変更も含む列の変更。製品は NULL 許容化だけを外して型の変更を残し、元の項目を外した一覧に載せる）は、2 回目も選んだままにして、同じ項目がもう一度外れることを見る。選ばないと、残るはずの型の変更まで消えて計画の形が変わる（夜間の網の種 SQLite 11416・PostgreSQL 9214・SQL Server 5254 で、関係の言い過ぎとして見つかった。普段の種には出ない）。見分ける条件（列の変更で、`AreSameType` で型が違う）は製品の枝と同じ 1 行。
    - 掛けるのは、乱数の種・決定的な行（形の行・来歴の行を含む）・網羅の行の全部と、期待の行のうち差分から項目を作る行（`SyncPlanExpectationRunner`。手で項目を組む行は、差分が作らない組み合わせを持ちうるので掛けない。能力の組だけの行は、同期スクリプトの代わりにセクション・再構築・列順の 3 面で比べる）。
    - 網の出力に「relation N3 on X of Y seeds」（計画が項目を外した種の数）と、除外の連鎖の形の種の数を書く。2026-11-16 の普段の 5000 種で、N3 が 2 回目の計画を作った種は SQLite 691・PostgreSQL 612・SQL Server 660・MySQL 384・Oracle 884。
    - 取り下げのあるケースにも掛かる。計画器は前寄せの組から一意制約の作り直しを取り下げた後、取り下げた項目を除いて選択からやり直すので、取り下げた項目を最初から選ばない計画と同じになる（`src/QuickER.Provider/CLAUDE.md`「位置の状態と歩き」）。既知の失敗の一覧（`SyncPlanCapabilityNetKnownFailures`）は空。MySQL の形の行の必ず含む行 `ah2-two-readded-uniques` が回帰の網として残る。
    - mutation 実証済み（2026-11-16）：列が残らない表・作り直さない表・型の食い違いの除外を 1 つずつ周の外へ出すと、網の種だけで赤になる（順に SQL Server・PostgreSQL・Oracle の 16・25・13 種、SQLite の 131 種、Oracle の 95 種）。後ろの 2 つは静的な規則の違反が 0 で、N3 だけが赤にする。除外の連鎖の水準を止めると、後ろの 2 つは種からは赤にならない。
  - 関係 N4（文の並びの計画の形。`SyncPlanCapabilityNetRunner.StepPlanProblems`・違反の頭 `relation N4:`）：製品の計画（`SyncPlanner.BuildPlan` が返す、計画器 `StepPlanner` の文の並びの計画＝`SyncPlan`）の、文の由来と対・歩きの終わりの状態・取り下げ・前寄せの印が約束を守り、テストが読むセクションと項目の形（テスト側の写し `SyncPlanSections`）が文の並びを落とさず取り違えないことを表明する（`src/QuickER.Provider/CLAUDE.md`「計画の文と由来と対」「文を読む方言ビルダー」「逐次 DDL の組み立て」「位置の状態と歩き」）。
    - テストが読むセクションと差分の項目の形（`plan.Sections`）は、テスト側の写し（`SyncPlanSections.cs`。C# の拡張プロパティ）が計画の文の並びから導く。まとめ方は製品の `StepSections.Of`。選んだ項目から来て種類の変わらない文は元の項目そのもの（参照を保つ）、列の組を並べ替えた外部キーの追加は列の組だけ違う複製（`SyncPlanSections.WithForeignKeyColumnPairs`）、作り直しを展開した文と計画器が足した文は文の値から組み立てた項目（説明は由来から）、対になった主キーの解除と付与は同じ 1 つの項目。計画ごとに 1 回だけ導いて覚える（何度読んでも同じ参照）。複製が列の組のほかの全部のプロパティを写すことは `SyncPlanFuzzOracleTests.WithForeignKeyColumnPairs_CopiesEveryOtherProperty` が見る。
    - 表明すること。
      - テスト側の写しの形の自己検査（`ReadableFormProblems`）：(a) セクションの項目の数の和 ＋ 再構築の数 ＋ 列を動かす文の数 ＝ 計画の文の数。(b) 1 つの項目を 2 つの文が持つのは、同じ対を持つ主キーを外す文と付ける文だけで、同じ対の主キーの文どうしは同じ参照。(c) 選んだ項目から来て（`SelectedOrigin`）種類の同じ文は元の項目そのもので、列の組を並べ替えた外部キーの追加は別の参照で列の組が文と同じ。
      - 前寄せの印（`MovedFirstProblems`）：テスト側の写しのセクションのうち印を持つものは先頭から続き、その文の数の和が計画の前寄せした文の数（`SyncPlan.MovedFirstCount`）と同じ。
      - 文で表せない計画では、製品が理由を名指しした `InvalidOperationException` で断る（違反の頭 `relation N4: product plan:`）。
      - 文の由来と対の形（`StepShapeProblems`）：1 つの対は外す文 1 つと付ける文 1 つ（同じ種類の制約・同じ表・外す文が前）。暗黙の理由ごとの対の有無（外部キー・主キーの外し直しは必ず対・一意制約の外し直しの付ける文は必ず対・ほかの理由は対なし）と文の種類。外すだけの一意制約の削除（列と一緒に消える・主キーが置き換える）は、理由ごとの警告が同じ表・同じ構成列を名指しする。作り直しを展開した外す文と付ける文は同じ対を持つ。
      - 歩きの終わりの状態（違反の頭 `relation N4: end state:`・`SyncPlanCapabilityNetRunner.EndStateProblems`）：逐次 DDL の方言の計画（計画器の結果の事実 `AssessmentFacts.IsTableRebuildDialect` が偽）だけに掛け、文の並びを DB の今の図から歩いた終わりの状態（`PlanWalk.Over(...).End`）が同期後に在る制約と合う。期待は計画の事実（`StepPlannerResult.Facts`）の同期後の事実と DB の今の図から組む：主キーは同期後に在る表ごとに `PostSyncSchema.PrimaryKeyOf` の列の並び、一意制約は同じ表の `PostSyncSchema.UniqueKeys` の列集合の多重集合、外部キーは DB の外部キーから選んだ項目の最終形の削除（項目の DB のリレーション）を除いて追加を足した多重集合（子と親の表・列の組の集合・実効名・参照アクション）。照合はテストの中にだけ置く。再構築の方言の計画に掛けないのは、位置の状態が表の作り直しの文を当てないため（作り直した表が同期後の図と合うことは実 SQLite の総当たりが確かめる）。
      - 取り下げの名指しと位置（違反の頭 `relation N4: withdrawal:`）：取り下げた項目の並び K（`StepPlannerResult.Withdrawn`）について、種別 `UniqueConstraintRebuildKeptForForeignKey` の警告は K の数だけあり、断られうる文の前後の名指しの 3 種別より前・ほかの警告より後に並び、外した項目の末尾は K の順の K（K が空ならその種別の警告は無い）。
      - 再構築の成分のうち面の行が書かないもの（`TableRebuildPlan.RowidAliasNullGuardColumn`・索引とトリガーの `TableName` と `CreateSql`）は、製品の計画と、同じ入力で計画器を呼んだ計画を位置で突き合わせて比べる（計画が決定的であることの照合）。
    - 掛けるのは、乱数の種・決定的な行（形の行・来歴の行を含む）・網羅の行と、期待の行の全部（差分から項目を作る行と手で項目を組む行の両方）。計画が何も外さないケースにも掛ける。文で表せないのは、例外を期待する手で組んだ行だけで、理由ごとに数える。
    - 空振りの検査（`SyncPlanCapabilityNetRunner.StepPlanCoverageProblems`）：どの方言も、種・決定的な行・網羅の行に掛けなかったケース（文で表せない計画）があれば赤。1 つにも掛けなければ赤。計画器の結果の事実（その計画をテーブル再構築の方言の計画としたか）が、どの計画でも網の宣言 `SyncPlanFuzzDialect.PlansTableRebuilds`（SQLite だけ真）と一致しなければ赤（製品の判定が誤ると、歩きの終わりの状態の照合が黙って飛ばされるか再構築の方言に掛かるので、製品と独立した宣言で照らす）。逐次 DDL の方言では掛けた計画の全部に歩きの終わりの状態の照合を掛け、再構築の方言では 1 つにも掛けない（違えば赤）。トランザクションの方言に取り下げのあるケースがあれば赤。流す種が普段の既定の数以上のとき（必須の形の表明と同じ門）、暗黙コミットの方言では前寄せのある計画と前後の名指しの 3 種別を持つ計画が、テーブル再構築の計画を組む方言では既存の表の再構築・表を作るだけの再構築・再構築と残ったセクションの両方を持つ計画が、それぞれ 1 つ以上無ければ赤。同じ門で、逐次 DDL の方言では、対になった主キーの解除と付与を持つ計画が 1 つも無ければ赤（写しの形の自己検査 (b) の空振り）。決定的な行が取り下げの形を必ず出すと宣言した方言（`SyncPlanFuzzDialect.ScenarioRowsWithdrawUniqueRebuild`＝MySQL の形の行の必ず含む行 `ah2-two-readded-uniques`）で決定的な行を流したとき、取り下げのあるケースが 1 つも無ければ赤。同じ門で、方言ごとの宣言 `SyncPlanFuzzDialect.ImplicitStepReasonsPlannedFor`（計画器が足す文の理由＝`ImplicitStepReason`）の理由ごとに、その理由の文を持つ計画が 1 つ以上無ければ赤、宣言に無い理由の文を持つ計画があれば赤（その理由の文に掛かる照合と、その理由の文を読む規則の空振り）。5 方言の宣言の和が列挙の全値と一致することは `SyncPlanFuzzOracleTests.ImplicitStepReasonsPlannedFor_CoverEveryReason`（DB なし）が見る（2026-11-26 の普段の 5,000 種で、SQLite は 0 種類・PostgreSQL・MySQL は 4 種類・SQL Server は主キーと一意制約の外し直しを足した 6 種類・Oracle は主キーが置き換える一意制約を足した 5 種類）。
    - 網の出力に「relation N4 on X of Y; unrepresentable: 理由=数, …; withdrawals on W; end state on Z; moved first on M; rebuilds: existing E, create-only C, with sections S; paired primary keys on P」を書く。
    - 受け入れる差の一覧は持たない（差が出たら違反）。2026-11-19 の普段の種の数では、5 方言とも種 5,000 と決定的な行・網羅の行の全部（SQLite 181・SQL Server 160・PostgreSQL 382・MySQL 157・Oracle 116）に掛かった。期待の行は SQLite 156・SQL Server 302・PostgreSQL 149・MySQL 194・Oracle 139、合成の能力と比較の行は 48 のうち 47（掛けない 1 つは、要るメンバーの無い項目を断ることを見る行）。取り下げのあるケースは MySQL の 4（種 1・形の行 3）。SQLite の再構築を持つ計画は、種で既存の表 3,451・作るだけ 361・残ったセクションつき 609。前寄せのある計画は種で MySQL 238・Oracle 106。対になった主キーを持つ計画は種で PostgreSQL 601・SQL Server 898・MySQL 602・Oracle 627。
    - 外すだけの暗黙の一意制約の外し直し（表ごと消える一意制約。構成列が消える形は、先に「列と一緒に消える一意制約」として外れる）は、差分が作らない入力でしか起きず、乱数の種・決定的な行には出ない。手で項目を組む期待の行 `plan-implicit-unique-rebuild-on-dropped-table-drops-only` が受け持つ（この文に対を付けると、対の形の違反で赤になる）。
    - 計画の事実だけを読む評価の規則と積み方（`AssessmentRules.Add`）、テーブル再構築の合成（`src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」）、両端の変更の組と SET NULL の子の列の NOT NULL 化の前寄せは、N4 が比べる相手を持たないので N4 では赤にならない。守りは期待の行（`plan-warning-order-*`・`plan-rebuild-*`・`plan-move-first-pair-changes-of-both-ends-oracle-like`〔合成の能力 `Neutral-NonTransactional`＝Oracle の DB はこの形の組をどれも受け入れ、静的な規則 M1 が実方言の行を赤にするため〕・`plan-move-first-not-null-on-child-of-retained-non-set-null-fk-stays-mysql`）と実 DB の総当たり。
    - mutation 実証済み（2026-11-19）：位置の状態が一意制約を外す文・外部キーを付ける文を当てない（2 通り）・取り下げの名指しを前後の名指しの後に積む・取り下げた項目を外した項目へ積まない・再構築の方言の判定を常に偽にする・終わりの状態の照合の呼び出しを外す・前寄せを当てない（静的な規則 M1 が赤）・セクションの鍵から前寄せを外す（前寄せの印が赤）。写しの形の自己検査は、写しが対の主キーに別々の項目を作る・文を 1 つ落とす・選んだ項目の代わりに文の値から組んだ項目を返す、の 3 通りがどれも赤。
  - N1 について、種を減らすと見逃しうる：N1 で捕まえる形のうち、同期後の NULL 許容（`PostSyncSchema.AllowsNull`）は既定の 5000 種のうち Oracle の網の種 2269 だけ、SQLite の再構築の列の追加の写しは SQLite の網の種 6 つ（632・825・3749・4276・4277・4665）だけが捕まえる（2026-11-09 の測定。どちらも種を 500 に減らす変異テストの環境では捕まえない）。こうした形は期待の行（`plan-set-null-post-sync-nullability-alter-to-key-column-flagged-nullable`・`plan-rebuild-column-changes-of-key-columns-flagged-nullable-stay-not-null`）が受け持つ。N1 だけに守りを任せる形は、網の既定の種で何種が捕まえるかを確かめて、少なければ行を足す。
- 次元表 `SyncPlanCapabilityNetDimensions` の中身は次のとおり。
  - 選び方・変更の種類・同期計画の形を変える `SyncDialectCapabilities` の 29 項目。派生ごとの固定の水準で、書き下ろしの表とプロバイダの値の食い違いは宣言の誤り。能力どうしの組は数えない。
  - 変更 1 つにだけ値を持つ 3 因子。生成器が変更の文に `{type=…}` `{refs=…}` の札を書く。
    - `AlteredType`：型の変更の行き先。方言の上限ちょうどは `AtLimit`。
    - `ReferencingFks`：主キーの変更で参照する外部キーの数。
    - `ReferentialAction`：参照アクションの変更の行き先。
- 因子の棚卸しの同期計画の能力の除外 17 件と、名前の DDL の往復の識別子の上限・`TruncatesLongIdentifiers` の除外は、この次元表の Source になっている。
- 方言の固定の水準にできない宣言（関数・null を持つ値）は、それを読む変更の種類の水準の Source にする（`SyncPlanFuzzDimensions` の変更の種類）：`move pk` は `SingleColumnPrimaryKeyReplacesNull`、`alter type` は `IncompatibleForeignKeyTypeVerdict`（外部キーを外し直さない方言の前寄せの型の判定）、`add unique` は `UnqualifiedTableSchema`（名前の重なりの判定の修飾の無い表のスキーマ）、`drop unique` は `ForeignKeySupportAfterKeyDrop`（前寄せのキーの削除で残るキーが外部キーを支えるか・SQLite は null）。宣言を足して次元表にも除外にも載せないと、因子の棚卸し `FactorInventoryGuardTests.EveryMember_IsSourcedOrExcluded` が赤にする。
- ガード：`SyncPlan/CapabilityNet`（関係 N3・必須の形 `exclusion-chain-*`）。

## 実 DB の突き合わせ

- 実 DB の総当たりも同じ規則を計画に当てる。
  - 予言したのにコミットしたら違反（規則か計画の読み方の誤り）。
  - 予言して断られたら注 `static-rule-predicted`。
  - 予言せずに断られたら注 `static-rule-missed`。
  - D9 を予言した失敗は `static-d9:observed` / `not-observed` を数える。

## 決定的な行

- `SyncPlanScenarios.Table`：範囲は `方言/scenarios`。種の前に流し、単独の種では流さない。
- 指摘の形を最小にした行と、指摘を持たず Id が `pass-` の合格側の行（製品が警告して止まる形）を持つ。
- 合格側の行は網と実 DB の両方で「規則が失敗を予言し、違反が 0」を表明する（`SyncPlanScenarios.PassRowProblems`）。

## 形の行

- `SyncPlanShapeRows`（登録簿の部分 `ShapeRows`）は、主キーの変更 7 × 参照する外部キーの数 3 × 型の変更 16 × 明示の操作 9 × 一意制約の数 3 × 参照先のキー 2 × 外部キーの両端の型 3 × 巻き添えの外部キーの変更 3 × 主キーと同じ列の一意制約 2 × 足す外部キー 5 × 親の列 u のデータ 4 × 最初の子の外部キーの ON DELETE 4 の網羅の配列（必ず含む行を足して 489 行）。P1 と Q6 の 3 つ組を含むことを網が表明する。
  - 型の変更の `DivergentEnds` は両端を別々の型へ変える：最初の子 c1 を int → bigint（宣言の範囲で互換）、参照される親の列を int → varchar(10)（互換でない）にし、c1 の表を目標の図の先頭へ移す（実 DB の取込の並びと同じく子の変更が先＝網の図では親の表が先に並ぶので、移さないと形が出ない）。前寄せが先頭で断られる文を選ぶこと（静的な規則 M1）を見る。
  - 型の変更の `DivergentEndsStringLength`・`DivergentEndsStringLengthAcrossPrefix`・`DivergentEndsStringLengthInBand`・`DivergentEndsStringLengthLatin1` は、参照される親の列とそれを参照する子の列を水準の長さと文字集合の varchar で作り（親・子・d は行 0）、最初の子の長さだけを伸ばして（DB の今の型の表記の括弧の後ろ＝文字集合の指定は保つ。網の DB 側の図は書き、実 DB の取込は書かない。同期は列の照合順序を読み直して保つ＝`ScenarioTarget.SetStringLength`）、親の列を int へ変える（子の表を先頭へ移す）。MySQL は外部キーを張ったまま、長さの頭のバイト数（255 バイト以下は 1 バイト・256 バイト以上は 2 バイト）を変えずに伸ばす変更だけを受ける：20 → 30 文字（utf8mb4 で 80 → 120 バイト・受ける）・20 → 64 文字（80 → 256 バイト・断る）・64 → 100 文字（256 → 400 バイト・受ける＝文字数だけでは 64〜255 の帯で判定できない）・latin1 の 40 → 70 文字（40 → 70 バイト・受ける。utf8mb4 なら断る＝1 文字あたりのバイト数の計算の腕。列ごとの文字集合は MySQL の型の表記だけが書けるので MySQL だけ作る）。外し直しの方言の前寄せの腕（3 回目の効果測定の PE1・台帳の項目 `pe1`）を見る。網は列のバイト数と文字集合（製品の取込の事実と同じ型 `SchemaColumnByteLength`）を、取込の代わりに DB 側の図の型の表記から求め（`SyncPlanFuzzDialect.ColumnByteLengths`）、DB 側の取込の結果（`SchemaImportResult.ColumnByteLengths`）に入れて製品の計画（`SyncPlanContext.FromImport`）と静的な規則 R2 へ渡す（関係 N1・N2 の計画も同じ。N2 は表名・列名を畳む）。実 DB の総当たりは、製品の取込が読んだ事実をそのまま製品の計画と R2 へ渡す（取込が事実を落とすと、MySQL の水準の行で製品が前寄せし、表明 1b・1c が赤にする）。期待の行の網は、行の計画の文脈（`Context`）の既定値と最大バイト数を静的な規則へ渡す。足す外部キーの水準は p.id を整数とみなすので組まない。
  - 型の変更の `DivergentEndsDecimalPrecision` は、参照される親の列とそれを参照する子の列を decimal(10,2) で作り（親・子・d は行 0）、最初の子の列を decimal(12,2) へ伸ばし、親の列を varchar(10) へ変える（子の表を先頭へ移す）。2026-11-29 の実測で Oracle・PostgreSQL は子の精度の変更を外部キーを張ったまま受け、親を文字列にする変更は断る（ORA-02267・42804）。MySQL は子の精度の変更も断る（1832）。製品の宣言（`AreForeignKeyCompatibleTypes`）が保守側に数える精度の違いを「必ず断られる」と判定して前寄せする誤り（4 回目の効果測定の 4PE2・台帳の項目 `m4-pe2`）を、網の M1 と実 DB の表明 1c で見る。両端の型の `Wider` と足す外部キーの水準は、文字列の長さの水準と同じく組まない。
  - 型の変更の `ChildNotNull` は、最初の子の外部キーの列を NULL 許容で作り NOT NULL にする。最初の子の外部キーの ON DELETE（`ChildOnDelete`）は NoAction・SetDefault・SetNull・Cascade で、SetDefault・SetNull の行は子の列を NULL 許容で作る（SET DEFAULT は DB が作らない MySQL・Oracle では作らない）。SET DEFAULT × NOT NULL 化は、外部キーの暗黙の付け直しを SQL Server が Msg 1762 で断る形（PE3・台帳の項目 `pe3`）。
  - 明示の操作の `WidenUnique` は、u と定数の列 x（どの行も 7）の一意制約 `uq_p_ux` を足す（u の一意制約の上位集合）。親の列 u のデータ（`UniqueColumnData`）の `NullRepeats` は u を NULL 許容で作って最初の 2 行を NULL にする（x と組むと一部が NULL の重複）。一部が NULL の重複を重なりとみなす DB（測った事実 `SyncPlanFuzzDialect.UniqueComparesPartiallyNullKeys`＝Oracle と、NULL どうしを等しいとみなす SQL Server）では、追加を既存の行で断られる文として宣言する。SQL Server は u の一意制約の下に NULL を 2 行持てないので、`NullRepeats` × 一意制約あり の行を作らない。u の一意制約を参照する子と、u へ移す主キーは `NullRepeats` と組まない（データで断られる別の形を持ち込まない）。複合のキーの水準は、u の一意制約を NULL 許容の列 y と組んだ (u, y) に張り、`WidenUnique` は (u, y, x) を足す：`CompositeNullRepeats` は u も y も NULL 許容で最初の 2 行が両方 NULL（全部 NULL 許容のキーは証拠にならない）、`CompositePartialNull` は u が NOT NULL で値がどれも違い、最初の 2 行の y だけが NULL（一部だけ NULL 許容のキーは証拠になる＝NULL の行も比べるので、Oracle も (10, NULL) の 2 行目を INSERT で断る）。複合のキーの水準は u だけの一意制約を参照する子と、u の一意制約を外す・変える操作と組まない。既存の行で断られうる文の証明（PA1・台帳の項目 `pa1`）を見る。一部だけ NULL 許容の側が名指しを出さないこと（全部 NULL 許容だけを証拠から外す規則の対照）は、期待の行 `plan-row-dependent-change-widen-unique-over-partly-nullable-key-is-not-named` が見る（静的な規則は過剰な名指しを赤にしない）。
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

## 生成器と方言の宣言

- 生成器は方言の宣言で DB が断る形を避ける。
  - `AllowDuplicateForeignKeys`：ORA-02275。
  - `AllowDuplicateUniqueConstraints`：ORA-02261。
  - `DistinguishesSameSetConstraints`：SQLite は同じ列の並びの制約を名前で見分けないので、目標の図の変更で重ねない。
  - `LimitType`：方言の上限ちょうどの型。
  - `RespelledTypeName`：同じ型の別の綴り。
  - `SymbolCharacter`：識別子の引用の中で特別な文字。
  - `OtherSchema`：SQL Server の別スキーマの同じ名前の表。
  - `NetOtherSchema`・`NetDefaultSideSchema`：網でだけ使う別のスキーマ（PostgreSQL・MySQL・Oracle。実 DB の取込は既定のスキーマだけを読むので、実 DB の種では作らない）。
- 生成器を作る所は `SyncPlanFuzzGenerator.ForSeed` の 1 か所（実 DB のランナー・網・網羅の行・指紋の要約）。後から足した水準は本流と別の乱数の列で引く。
  - 水準は 4 つ：外部キーを親の一意制約の列へ付け替える（子の値を写し直す）・主キーと同じ列の一意制約（持てる方言だけ）・整数の列の型の種類を文字列へ変える（変える列と揃える相手の値が全部 NULL か行 0 のときだけ＝Oracle の ORA-01439。親が行 0 なら外部キーの両端をそろえて変える形が出る）・行 0 の子の型の違う live の文字列の列へ外部キーを足す。
  - 別の列にしたのは、本流の乱数の引き方・回数を変えないため。水準が出なかった種は足す前と同じケースで、種の指紋は水準が出た種だけ変わる（`ForSeed(seed, dialect, levels: false)` で足す前のケースを作れる）。別の列の種は決定的な式で作る（`HashCode.Combine` はプロセスごとに値が変わるので使わない）。
  - 生成器の穴（その形の入力を作らない）が 3 回続いた（修正 AA・AC・AC2）ので足した。
- 生成器は目標の図を方言の宣言に照らして自己検査する（`CheckDeclaredTargetShapes`・`Mutate` の最後）。同じ列の並びに一意制約を 2 つ張れない方言（`AllowDuplicateUniqueConstraints` が偽＝Oracle の ORA-02261）で同じ列の並びの一意制約を 2 つ以上持つ表を作ったら、その種の失敗（`seed threw: … generator declaration: …`）にする（列の並びだけが違う一意制約は Oracle も持てるので数えない。生成器の変更は今も列の重なる一意制約を作らない側に倒している）。
  - 一意制約の列を変える変更（`ChangeUniqueColumns`）が、足す変更（`AddUnique`）と違ってほかの一意制約が乗る列へ移せたので、Oracle の目標の図が DB の持てない形になり、夜間の網の R9 だけが捕まえていた（普段の種では重複した一意制約を両方は選ばないので予言しない）。自己検査は普段の網の種でもこの形を捕まえる。
  - 宣言は Oracle の事実だけに合わせる（SQLite は同じ列集合の一意制約を持て、壊れる形も無い。`AddUnique` の `DistinguishesSameSetConstraints` まで掛けると、SQLite の総当たりの網羅の組が消える）。
  - 既存の行で断られる列の変更の宣言（`FuzzDataFailureKind.AlterColumn`）も自己検査する：DB 側の列 → 最終の目標の図の列の変更が、行のある列の列が空でないと通らない変更・NULL を含む列の NOT NULL 化・データより短い長さのどれかに当たる（`DeclaredAlterColumnReason`）。
  - 列が空でないと通らない変更の宣言は、変更をすべて終えた後に 1 回だけ、DB 側の型と最終の型で付ける（`DeclareEmptyColumnChanges`）。変更の途中で付けていたため、同じ列を 2 回変える種（NUMBER(10) → NUMBER(19) → NUMBER(12,2)）で途中の型から見た縮小を宣言し、DB が通す文を断られると予言していた（夜間の網の Oracle の網の種 6126。R10 の予言から D9 が名指しの外の外部キーを数えた）。
- 既存の行で断られる文と、名前・計算列の形の水準は、さらに別の乱数の列（`DataLevelSeed`）で引く（先に足した水準の引き方も変えない）。水準は 4 つ：
  - 親の無い値の列への外部キーの追加（行のある子の、親に無い値を持つ live の整数の列へ外部キーを張る。必須の形 `orphan-fk-add`）。
  - 精度の縮小（小数の精度を 2 つ・bigint を int へ下げる。必須の形 `precision-decrease`）。日時の小数秒の縮小は、製品の宣言 `PrecisionDecreaseRequiresEmptyColumn` の方言（Oracle）の行のある表でもこの水準のときだけ作る。
  - 図でだけ計算列にする（DB の普通の整数の列を目標の図だけで計算列にし、型か NULL 許容を変える。必須の形 `diagram-only-computed`。変更の文は既存の `computed type` / `computed nullable` の頭で、次元表は変えない）。
  - 長い名前（表名を識別子の上限の半分を超える長さへ伸ばして大文字を混ぜる＝名前の無い外部キーの既定名が上限で縮められる。上限のある方言だけ・種の 6 つに 1 つ。必須の形 `long-default-name`）。生成器が明示の制約名に埋める表名・列名は先頭の 16 文字だけにする（明示の名前は利用者が付けた名前なので製品は縮めずに上限で断る。既定名だけを縮める形にする）。
  - 既存の行で断られると決まっている文（親の無い値の外部キーの追加・列が空でないと通らない変更を行のある列へ当てる文と、下の行の水準の文）は `FuzzLiveSchema.DataFailures` に宣言する。実 DB の表明 1 は、宣言した文そのものが断られた失敗だけを外す。表明 1b は掛ける。
    - 見分け方は `SyncPlanFuzzRunner.IsDeclaredDataFailure` の 1 か所。文ごとに流す方言（DDL を暗黙コミットする MySQL・Oracle）は失敗したバッチの文の形と宣言の名前で見る（MySQL の列の変更は動的 SQL なので、断られた `EXECUTE` の前の最後の `SET @sql` の文で見る）。
    - ほかの方言はエラー文の理由の語（重複・NULL・長さ・式の依存）と宣言の名前で見る（SQLite は再構築の表の列 `quicker_sync_rebuild_{表}.{列}` か、rowid の別名へ写す列の NULL のガードの列 `quicker_rowid_null_guard.{表}.{列}`〔ガードの失敗は「NOT NULL constraint failed」とガードの列の全体だけで見る＝理由の語「null」は一時表の名前にも含まれ、表と列の名前の語の照合は「.」を含む名前で別の列に当たる〕・外部キー違反の表がすべて宣言の子の表。PostgreSQL の式の依存のエラー文は名前を持たないので理由の語だけ）。
    - 名前だけが偶然一致する別の理由の失敗を一致させないことを、規則表 `SyncPlanFuzzOracleTests` の自己検査の行が固定する。
  - 4 つの形は網でだけ必須（実 DB の普段の種で出ない種の集合がありうる）。2026-11 の種の指紋の書き直しで変わった種は、どれもこの 4 つの水準が出た種だけ（SQLite 188／2000・MySQL 37／150・SQL Server 25／100・PostgreSQL 2／15・Oracle 0／4）。
- 既存の行（とモデルの外の依存）で断られる文の残りと、参照アクションと子の列の NULL 許容の組は、4 本目の乱数の列（`RowLevelSeed`＝`DataLevelSeed` から決定的に作る）で 1 種に 1 回だけ引く。データの値を DB 側の図を作る段で変えるので、`DataLevelSeed` の列で引くと後の `Mutate` で引く既存の水準の引き方が全部の種で変わる。水準は 8 つ（どれも 20 分の 1・網でだけ必須の形）。最初の 5 つは行のある表だけ：
  - 重複（`duplicate-data`）：鍵でない整数か文字列の列の 2 行目を 1 行目と同じ値にし、目標の図でその列へ名前つきの一意制約を足す・主キーを移す・名前つきの一意制約を移す。
  - NULL（`null-data`）：参照されない NULL 許容の整数か文字列の列（外部キーの子の列を含む・SET NULL の子は除く）の 1 行目を NULL にし、NOT NULL にするか主キーへ足す。 3 分の 1 の種は、代わりに主キーをその列 1 つへ移す（5 本目の乱数の列 `NullKeyMoveSeed` で引く＝移さない種のケースは変わらない。形 `null-data-key-move`・網でだけ必須）。SQLite の整数の列では新しい主キーが rowid の別名になり、写す NULL を移送の前のガードが断る（`src/QuickER.Provider.Sqlite/CLAUDE.md`「rowid の別名へ写す列の NULL」）。
  - データより短い長さ（`shorten-below-data`）：鍵でない文字列の列の値を 12 文字にし、長さ 5 へ縮める。
  - 行のある表への NOT NULL の列（`not-null-add-on-rows`）。
  - 計算列の参照する列の変更（`computed-source-change`）：計算列の式が参照する整数の列を 64 ビット整数へ広げる（データに依らず、式の依存で断る方言がある）。
  - SET NULL の子の列の NOT NULL 化（`set-null-child-not-null`）：SET NULL の外部キーの子の列を NOT NULL にするか主キーへ足す。値に NULL の無い列か行 0 の表だけ（データで断らせない＝製品の SET NULL の分岐だけを見る）。`SetNullRequiresNullableChildColumn` の方言（MySQL）は計画がその変更を先頭へ移して警告し（静的な規則 R11・M1）、ほかの方言は通して警告する。SET NULL の外部キーは参照アクションを変える方言（`AllowCascade`）でだけ出る。
  - SET DEFAULT × NOT NULL の子（`set-default-not-null-child`）：子の列がどれも NOT NULL の外部キーの ON DELETE（3 分の 1 は ON UPDATE）を SET DEFAULT へ変える。図は既定値を持たないので子の列に既定値が無い。参照アクションを変える方言だけで、`SetDefaultRequiresColumnDefault` の方言（SQL Server）は網羅の行の手で書いた行が受け持つ。
  - 計算列の式が読む列の削除（`computed-source-drop`・引いた値 7＝前は水準なし）：DB 側の計算列が目標の図でも計算列のまま残る表の、式が読む列（`Pinned`）を消す。主キー・一意制約・外部キーに入らない列だけ（列の削除が外す制約を持ち込まない）。DB が断る方言（測った事実 `SyncPlanFuzzDialect.RefusesDropOfComputedSource`＝2026-11-29 の実測で SQL Server 5074・PostgreSQL 2BP01・MySQL 3108・Oracle ORA-54031）でだけ既存の行（とモデルの外の依存）で断られる文 `FuzzDataFailureKind.DropComputedSource` として宣言する。SQLite の DB も断るが、製品の同期は表を作り直し、生成列を普通の列にして（式を落とすと警告して）コミットする（`docs/database.md`「Modeling fidelity」）ので宣言しない。実 DB の失敗の照合は `SyncPlanFuzzRunner.IsDeclaredDataFailure` の腕（文ごとに流す方言は `DROP COLUMN` の文と名前、ほかは SQL Server の「ALTER TABLE DROP COLUMN … is dependent on column」・PostgreSQL の「cannot drop column」と名前）で、規則表 `SyncPlanFuzzOracleTests.IsDeclaredDataFailure_MatchesOnlyTheDeclaredStatement`（行 `mysql-computed-source-drop-statement-matches`・`sqlserver-computed-source-alter-error-does-not-match-declared-drop` ほか）が固定する。生成器が計算列の読む列を削除の候補から外していた（`Pinned`）ため、断られうる文の名指しの腕の欠け（4 回目の効果測定の 4PE3）を、網が DB なしに捕まえる入力が無かった。普段の 5,000 種の網で形が出た種は SQLite 51・PostgreSQL 47・SQL Server 61・MySQL 53・Oracle 48。そのうち断られる文の前で外して後ろで付け直す制約を持ち D9 になる種は MySQL 2・Oracle 0 と少ないので、巻き添えの作り直しを組んだ形は網羅の手で書いた行（下の「網羅の行」の `coverage-{方言}-computed-source-drop-collateral-fk-All`）が必ず流す。
  - 変更の文は本流と同じ頭で書く（網羅の計数の変更の種類を増やさない）。水準を足したときの種の指紋の書き直しで変わった種は、行の水準を引いた種だけ（SQLite 379／2000・MySQL 30／150・SQL Server 20／100・PostgreSQL 5／15・Oracle 1／4。行の水準の列だけを止めると記録と全種一致することを確かめた）。そのうち水準の形の印が付かなかった種（データの値は変えたが目標の図の変更の候補が無かった）は SQLite 27・MySQL・SQL Server・Oracle 各 1。SET NULL・SET DEFAULT の 2 つの水準で変わった種は SQLite 63（SET DEFAULT 57・SET NULL 6）・MySQL 4（SET DEFAULT）で、ほかの方言の普段の種には出ない。
- 制約の形の水準は、6 本目の乱数の列（`ConstraintShapeSeed`＝`NullKeyMoveSeed` から決定的に作る）だけで引く（既存の 5 本の列の引き方を変えない）。
  - DB 側の図：2 列の一意制約（種の 10 分の 1・必須の形 `multi-column-unique`）と、半々でそれを参照する後ろの表の 2 列の外部キー（`fk-on-multi-column-unique`）。外部キーが参照する名前つきの 1 列の一意制約に、半々で名前つきの双子（`unique-twin-on-referenced-key`・同じ列の並びの一意制約を 2 つ持てて名前で見分ける方言だけ）。
  - 目標の図：双子があれば半々で両方の列を変える（1 つ目を別の 1 列・2 つ目を元の列とその列の 2 列＝付け直すキーが 2 つの組。`readded-unique-twins`）。残りは 40 分の 1 ずつ：2 列の一意制約の追加（`multi-column-unique-add`）・外部キーの親の表の変更（`fk-parent-retarget`）・主キー参照と一意制約参照の入れ替え（`fk-key-kind-swap`・子が行 0 か値が全部 NULL）・名前つきの外部キーを同じ名前で別の子の表へ（`fk-moved-to-other-child`）・外部キーの名前だけの変更（`fk-rename`）・一意制約の名前だけの変更（`unique-rename`）・名前つきの一意制約を同じ名前で別の表へ（`unique-moved-to-other-table`）。
  - 変更の文は既存の頭で書く（`retarget fk`・`drop fk` ＋ `add fk`・`add unique`・`change unique`・`drop unique`）。
  - `unique-rename` と `fk-key-kind-swap` は、その形だけを通る製品の分岐が無い（名前だけ違う一意制約は差分にしない・参照先の入れ替えは作り直しの項目の説明だけが変わる）。入力の幅として置き、総当たりの表明と静的な規則が違反の無いことを見る（一意制約の差分の名前の段＝名前の違う一意制約を作り直しに組まない分岐を壊すと、ほかの種と期待の行 `diff-uq-different-names-are-not-paired` が赤にし、`unique-rename` の種は赤にしなかった）。データはどの制約も満たす値で作り、既存の行で断られる文として宣言した名前の制約は変えない。
  - 足す名前は図の名前と重ならない名前にする（制約は `UnusedConstraintName`、列・表は `UnusedColumnName`・`UnusedTableName`＝乱数を引かずに番号を足す。本流の乱数の名前 `added_{n}`・`fk_{n}`・`pk_new_{n}`・`new_{表の数}_{n}` も同じ関数を通す＝同じ表に同じ名前の列を作らない。記録の種で重なる種は無く、指紋は変わらなかった）。
  - 形は網でだけ必須。2026-11-11 の種の指紋の書き直しで変わった種は、この列の水準が図を変えた種と完全に一致した（SQLite 367／2000・MySQL 33／150・SQL Server 21／100・PostgreSQL 5／15・Oracle 1／4。この列だけを止めると記録と全種一致）。
- 表と列の形の水準は、7 本目の乱数の列（`TableShapeSeed`＝`ConstraintShapeSeed` から決定的に作る）だけで引く。
  - 新しい表の形：表の追加の半分を、複合主キー（既存の表が新しい表を参照しないときだけ・`new-table-composite-pk`）・一意制約（`new-table-unique`）・主キーと同じ列の一意制約（`new-table-pk-twin-unique`・持てない方言では DDL が省いて注記する）・自己参照（`new-table-self-reference`）・2 つ目の新しい表と新しい表どうしの外部キー（`new-tables-with-fk`）・目標の図で外した DB の名前つきの制約の名前を付けた一意制約（`new-table-takes-released-name`＝表の名前を変えて古い表の一意制約の名前を引き継ぐ形。古い制約の削除を選ばないと、計画が表の追加を外して名指しする）の 1 つで飾る。変更の文は `add table` の後ろの札（2 つ目の表は別の `add table` の文）。
  - 新しく足した列への一意制約（列の追加の 6 分の 1・`unique-on-new-column`）。行のある表では足した列が全部 NULL なので、NULL を 2 行目で重なりとみなす方言（`SyncPlanFuzzDialect.UniqueAllowsRepeatedNull` が偽＝SQL Server）では名前を付けて既存の行で断られる文として宣言する。
  - 型の変更の幅（型の変更の半分・既存の水準が行き先を変えなかったときだけ）：同じ系統の固定長と可変長の入れ替え（長さは同じ・`type-fixed-variable-swap`。Oracle の固定長 `CHAR(n CHAR)` と可変長 `NVARCHAR2(n)` は系統が違うので、相手は `VARCHAR2(n CHAR)`・`NCHAR(n)`＝`SwappedLengthTypeName`）・文字列から整数（変える列と揃える相手が全部 NULL か行 0・入れ替えの 2 倍の重み・`type-string-to-number`。網の `AlteredType` に水準 `Int` を足した）・整数から小数（`type-int-to-decimal`）・小数のスケールの上げ下げ（`type-decimal-scale-change`）。
  - DB 側の精度なしの小数の列（種の 8 分の 1・精度なしを覚える方言＝PostgreSQL・Oracle・SQLite だけ・`precisionless-decimal`）。列の情報の長さを 0 として覚え、本流の型の変更が精度ありへ変える（`type-precisionless-to-precision`）。精度の縮小の水準は精度 0 の列を下げない。
  - 形は網でだけ必須。2026-11-11 の種の指紋の書き直しで変わった種は、この列の水準が図を変えた種と完全に一致した（SQLite 506／2000・MySQL 25／150・SQL Server 12／100・PostgreSQL 5／15・Oracle 1／4。この列だけを止めると 6 本目までの記録と全種一致）。
- 属性の形の水準は、8 本目の乱数の列（`AttributeShapeSeed`＝`TableShapeSeed` から決定的に作る）だけで引く。
  - DB 側の図：外部キーに参照されない整数 1 列の主キーの表から主キーを外す（種の 16 分の 1・列は NOT NULL のまま・`keyless-table`）。表と列に BMP の中の説明を付ける（種の 16 分の 1・説明を同期する方言だけ・`live-description`）。主キー・外部キー・計算列でない整数・小数・文字列の列 1〜2 本に既定値（0・'0'）を足す（種の 16 分の 1・`column-default`）。
  - 既定値は図に無いので、DDL の後に生の SQL で足す（`FuzzLiveSchema.ColumnDefaultStatements`・`SyncPlanFuzzDialect.AddColumnDefaultSql`。SQLite は ALTER で足せないので作らない）。網は取込の代わりに、生成器が宣言した既定値の事実（`FuzzLiveSchema.ColumnDefaults`）を計画の文脈へ渡す（関係 N1・N2 の計画も同じ。N2 は表名・列名を畳む）。
  - 目標の図：主キーを外した表に id の主キーを戻す（半々・既存の頭 `extend pk`・`keyless-table-gets-pk`）。説明を足す・変える・消す・空白だけにする・BMP の外の文字を入れる・新しい表か列に付ける（種の 12 分の 1・変更の頭 `set description`・形は `description-*`）。既定値のある列の型を広げる（半々・整数は 64 ビット整数・文字列は長さを 20 足すか方言の上限ちょうどの型・小数は精度を 2 足す・既存の頭 `alter type`・`column-default-type-change`）。
  - 次元表の変更の種類に `set description` を足した。SQLite は説明を作らないので、選び方 5 通りとの組（網は全因子との組）を受け入れの欠けに載せた。
  - 形は網でだけ必須（説明の形は説明を同期する方言だけ、既定値の形は既定値を足せる方言だけ）。2026-11-12 の種の指紋の書き直しで変わった種は、この列の水準が図を変えた種と完全に一致した（SQLite 89／2000・MySQL 45／150・SQL Server 30／100・PostgreSQL 3／15・Oracle 1／4。この列だけを止めると 7 本目までの記録と全種一致。指紋の要約に既定値の文も入れた）。
- 除外の連鎖の水準は、9 本目の乱数の列（`ExclusionChainSeed`＝`AttributeShapeSeed` から決定的に作る）だけで引く（`SyncPlanFuzzGenerator.ExclusionChains.cs`）。ある除外が外した項目を別の除外の判定が前提にしていた形で、製品は除外を何も外れなくなるまで繰り返す周で呼ぶ（`src/QuickER.Provider/CLAUDE.md`「除外の周」）。
  - 1 種に 1 回だけ引き、その方言で組める形ごとに種の 8 分の 1 で、その形を 1 つ組む（組める形が 2 つの Oracle は種の 4 分の 1 がどちらかを組む。形の数で割ると、形ごとの種の数が半分になる）。どの形を組むかは方言の宣言で決め、方言名で分けない（再構築の方言かの判定も生成器が自分で持ち、製品の `TableRebuildDialects.Requires` を呼ばない）。DB 側の部品は新しい表で組み（属性の形の水準の直後・データを入れる前）、目標の図の変更は属性の形の水準の直後に加える。本流の変更が部品を変えていたら目標の図の変更を加えない。組める形の無い方言（MySQL）は 1 つも変わらない。
  - 列が残らない表と同じ名前の一意制約（一意制約の名前の範囲が表より広い方言＝`ConstraintNamesCollide` が別の表の一意制約どうしで真＝SQL Server・PostgreSQL・Oracle）：DB 側は主キーの無い 1 列の表（NOT NULL の整数・行 0〜2）とその列の名前つきの一意制約。目標の図はその列を消し、同じ名前の一意制約を別の表の一意制約の候補の列へ足す（`drop column`・`drop unique`・`add unique`）。
  - 作り直さない表の主キーの変更とそれを前提にする外部キー（再構築の方言＝SQLite）：DB 側は主キー id と NOT NULL で一意な整数の列 k の表 P と、データの後の生の文で P に足す欠けた表への外部キーの列（取込が外部キーを捨てて `ForeignKeyOutsideScope` で告げる）、行 0 の表 C。網は取込の代わりに、その列を DB 側の図に足し（`FuzzLiveSchema.StatementColumns`）、宣言した取込警告（`FuzzLiveSchema.ImportWarnings`＝実際の取込と同じ種別・表・Subject）を計画の文脈へ渡す（関係 N1・N2 の計画も同じ。N2 は表名を畳む）。目標の図は P の主キーを k へ移し、C から P.k への外部キーを足す（`move pk`・`add fk`）。実 SQLite で生の文が通り、取込が `RebuildLosesTableContent` が真の警告を出すことを確かめたので、実 DB の種でも作る。
  - 型の食い違いで外れる作り直しと同じ定義の外部キー（同じ定義の外部キーを 2 本持てない方言＝`AllowDuplicateForeignKeys` が偽＝Oracle）：期待の行 `plan-type-mismatch-excluded-alter-keeps-live-fk-with-same-definition-as-added-fk` の図（行 0 の子の名前つきの外部キーの親を、型の種類を変える行 0 の別の表へ付け替え、古い定義と同じ外部キーを別の名前で足す）。半々で足す外部キーを SET NULL にする（`…is-not-warned-for-set-null` の形）。変更の文は `alter type`・`retarget fk`・`add fk`。
  - 変更の文は既存の頭だけで書く（次元表は変えない）。
  - 組んだ形の印（`exclusion-chain-ready-*`）は生成器が付ける。連鎖が起きる選び方（列が残らない表：列の削除と同じ名前の一意制約の追加を選び、その一意制約の削除を選ばない・作り直さない表：主キーの変更と外部キーの追加を両方選ぶ・型の食い違い：列の変更・作り直し・追加を全部選ぶ）は生成器が `FuzzLiveSchema.ExclusionChains` に宣言し、総当たりと網が選んだ項目から起きた形（`exclusion-chain-last-column-unique`・`exclusion-chain-unrebuilt-pk-fk`・`exclusion-chain-type-mismatch-fk`）を決める（`SyncPlanFuzzRunner.ExclusionChainShapes`＝計画の結果は見ない）。起きた形は網でだけ、その形を組む方言で必須（実 DB は同じ形の期待の行が受け持つ）。この形を壊したときに赤にするのは、関係 N3 と静的な規則 R4（上の「能力の組の網」）。
  - 網の普段の 5000 種で起きた形の種の数（2026-11-16）：列が残らない表は SQL Server 25・PostgreSQL 17・Oracle 14、作り直さない表は SQLite 131、型の食い違いは Oracle 95（組んだ形は順に 364・333・339、459、330）。列が残らない表は、列の削除を選んで一意制約の削除を選ばない選び方（Random・ByKinds の一部）でだけ起きるので少ない。
  - 2026-11-16 の種の指紋の書き直しで変わった種は、この列の水準が図を変えた種だけ（SQLite 258／2000・MySQL 0／150・SQL Server 11／100・PostgreSQL 11／100・Oracle 15／60。この列だけを止めると 8 本目までの記録と全種一致）。水準が出た種は、部品の表が増える分だけ本流の表ごとの並べ替えの引く回数も変わる。
- 一部が NULL の重複の水準は、10 本目の乱数の列（`NullWidenedUniqueSeed`＝`ExclusionChainSeed` から決定的に作る）だけで引く（`SyncPlanFuzzGenerator.NullWidenedUnique.cs`・種の 16 分の 1・必須の形 `null-data-widened-unique`・網でだけ）。
  - DB 側の図：行が 2 行以上の表の、外部キー・一意制約・主キーに入らない整数か文字列の列 c を NULL 許容にして名前つきの一意制約を張り、最初の 2 行の c を NULL にし、同じ条件の別の列 o の 2 行目を 1 行目と同じ値にする（行の水準が選んだ列は使わない）。目標の図は (c, o) の名前つきの一意制約を足す（変更の文は既存の頭 `add unique`）。本流が c・o を消すか型・NULL 許容を変えていたら足さない。
  - 一部が NULL の重複を重なりとみなす方言（`SyncPlanFuzzDialect.UniqueComparesPartiallyNullKeys`＝Oracle）は、追加を既存の行で断られる文として宣言する。NULL どうしを重なりとみなす方言（SQL Server）は組まない。形の行の `UniqueColumnData` の `NullRepeats`（3 回目の効果測定の PA1）の、乱数の種の側の広さ。
  - 2026-11-26 の種の指紋の書き直しで変わった種は、この列の水準が図を変えた種だけ（SQLite 21／2000・PostgreSQL・MySQL・Oracle は種 22 の 1 種・SQL Server 0。この列だけを止めると 9 本目までの記録と全種一致）。
- 計算列を主キーへ入れる水準は、11 本目の乱数の列（`ComputedKeySeed`＝`NullWidenedUniqueSeed` から決定的に作る）だけで引く（`SyncPlanFuzzGenerator.ComputedKeysAndSchemas.cs`・種の 8 分の 1・必須の形 `pk-onto-computed`・網でだけ）。
  - 目標の図：DB 側の計算列が目標の図でも計算列のまま残る表の主キーへ、その計算列を足す（既存の頭 `extend pk`）。表は主キーを持ち、ほかの表にも自分にも参照されない（主キーを参照する外部キーの候補キーの喪失を持ち込まない）。行のある表は、計算列が読む列が NULL を含まないときだけ（計算列の NULL で主キーの付与をデータで断らせない）。
  - 本流の主キーの変更は計算列を候補から外す（作らない形の宣言は無かった）ので、この列だけが作る。製品が主キーの NOT NULL 化を計算列にも足し、SQL Server が 4928 で・MySQL が 3106 で警告なしに断る形（4 回目の効果測定の 4PB1）を、静的な規則 R14 と組んで網が DB なしに捕まえる。
  - 普段の 5,000 種の網で形が出た種は SQLite 80・PostgreSQL 75・SQL Server 97・MySQL 75・Oracle 78。
  - 水準が出た種の半分で、同じ計算列の型も 64 ビット整数へ変える（同じ列の最後の引き・必須の形 `computed-type-change-onto-key`・網でだけ・本流の変更 `computed type` と同じ文）。計算列の型の変更の項目の列が図の主キーの印を持ち、選んでいない NOT NULL を書く形（台帳の項目 `nt1-computed-type-pk-nullability`）を、静的な規則 U1 と組んで網が DB なしに捕まえる。本流の計算列の型の変更とこの水準が重なる確率では、網の普段の 5,000 種に MySQL の 1 種しか出なかった（足した後は直す前の製品で MySQL 8 種・PostgreSQL 6 種が U1 に届いた）。
- 別のスキーマの名前つきの制約の水準は、12 本目の乱数の列（`OtherSchemaConstraintSeed`＝`ComputedKeySeed` から決定的に作る）だけで引く（同じファイル・種の 8 分の 1・必須の形 `other-schema-named-constraint`・網でだけ）。
  - DB 側の図：既定の側の表 `osc_d` と別のスキーマの表 `{スキーマ}.osc_o`（どちらも行 0・整数の主キー id と NULL 許容の整数の列 u・p）を置き、形に応じて片方に名前つきの一意制約（u）と自己参照の名前つきの外部キー（p → id）を持たせる。
  - 目標の図：形は 3 つ（同じ確率）。DB の既定の側の表の制約と同じ名前の一意制約・外部キーを別のスキーマの表へ足す・DB の別のスキーマの表の制約と同じ名前を既定の側の表へ足す・同じ名前の制約を持つ新しい表を別のスキーマへ足す（既存の頭 `add unique`・`add fk`・`add table`）。本流の変更が部品の表・列・制約を変えていたら加えない。
  - 別のスキーマは、SQL Server が `OtherSchema`（`fz`・実 DB の種でも作る。リセットが全スキーマの表を消し、取込が `fz.` の表を持ち帰る）、PostgreSQL・MySQL・Oracle が網でだけ `NetOtherSchema`（`fz`）。既定のスキーマの名前を図が持たない Oracle・MySQL は、既定の側の表も `NetDefaultSideSchema`（`fy`）で修飾する（修飾の無い名前と修飾した名前は同じスキーマとみなすので、修飾しないと重なりの外しすぎの形にならない）。SQLite は名前の範囲が無いので作らない。網の種と実 DB の種は、PostgreSQL・MySQL・Oracle でこの形が出た種だけが違うケースになる（`SyncPlanFuzzGenerator.ForSeed` の `realDatabase`。引く回数は同じ）。
  - DB はどの方言でも受ける（名前の範囲はスキーマの中だけ）。製品の名前の範囲がスキーマを見ず、別のスキーマの同じ名前との重なりで追加を外す形（4 回目の効果測定の 4PB2）を、警告の正しさの規則 W3 と組んで網が DB なしに捕まえる。
  - 普段の 5,000 種の網で形が出た種は PostgreSQL 343・SQL Server 343・MySQL 343・Oracle 338。
- 一意制約の列の並びの水準は、13 本目の乱数の列（`UniqueOrderSeed`＝`OtherSchemaConstraintSeed` から決定的に作る）だけで引く（`SyncPlanFuzzGenerator.UniqueOrder.cs`・種の 8 分の 1・網でだけ必須）。
  - DB 側の図：行 0 の部品の表 `uo_t` を 1 つ置く。一意制約の 2 つの形は整数の主キー id と NOT NULL の整数の列 c・d と名前つきの一意制約 (c, d)、主キーの形は NOT NULL の整数の列 a・b の主キー (b, a)。
  - 目標の図：形は 3 つ（同じ確率）。名前つきの (c, d) を名前の無い (d, c) にする（必須の形 `unique-reorder-unnamed`・変更の頭 `change unique`）・(c, d) を残して名前つきの (d, c) を足す（`reordered-unique-twin-add`・頭 `add unique`）・主キー (b, a) の表に名前の無い (a, b) を足す（`unique-reordered-from-pk`・頭 `add unique`）。本流の変更が部品の表・列・一意制約・主キーを変えていたら加えない。
  - 5 方言とも並び違いの一意制約を別の制約として持つので、DB はどれも受ける。製品が「DB の同じ制約か」を列集合で比べると、差分が名前の無い (d, c) を出さない・残る (c, d) を前提に (d, c) の追加を外す（静的な規則 W4）・Oracle と SQLite が主キーと並びの違う一意制約を省く。
  - 2026-12-01 の種の指紋の書き直しで変わった種は、この列の水準が図を変えた種だけ（SQLite 252／2000・MySQL 18／150・SQL Server 9／100・PostgreSQL 9／100・Oracle 6／60。この列だけを止めると記録と全種一致することを確かめた）。
- 既定の主キー名の重なりの水準は、14 本目の乱数の列（`PrimaryKeyNameSeed`＝`UniqueOrderSeed` から決定的に作る）だけで引く（`SyncPlanFuzzGenerator.DefaultPrimaryKeyNames.cs`・種の 8 分の 1・網でだけ作る＝実 DB の種では作らない）。
  - 目標の図：形は 3 つ（同じ確率。どれも必須の形 `default-pk-name-collision`）。表 `pkn a` と `pkn_a` をこの順に足す・修飾の無い表名のスキーマ（`UnqualifiedTableSchema`。無ければ網の `NetDefaultSideSchema`）で修飾した `{スキーマ}.pkq` と修飾の無い `{スキーマ}_pkq` を足す（スキーマの無い方言は 1 つ目の形）・DB の主キーの無い行 0 の部品の表 `pkk_t`（NOT NULL の整数の列 id）に主キーを付け（既存の頭 `extend pk`）、表 `pkk t` を足す（主キーの変更は既定で選ばないので、選び方が両方を選んだときだけ重なる）。表の変更の頭は `add table`。本流の変更が部品の表を変えていたら加えない。
  - 必須の形は、主キーの名前が別の表の主キーと重なる方言（`ConstraintNamesCollide` が別の表の主キーどうしで真＝SQL Server・PostgreSQL・Oracle）の網でだけ求める（実 DB は期待の行 `plan-default-pk-name-collision-*` の実 DB の段が受け持つ）。製品が計画の作る主キーどうしの重なりを見ずに 2 つ目の付与を DB に断らせる形を、静的な規則 R4（主キーどうしの名前の重なり）と、外しすぎを W5 が見る。
  - 実 DB の種では作らない（引く回数は同じ）ので、種の指紋（実 DB の種で取る）は変わらない（2026-12-20 に `EngineFingerprintDriftTests` が記録と全種一致することを確かめた）。網の種は、この列の水準が出た種だけが違うケースになる。

- 2026-11-29 に 3 つの水準（行の水準 `computed-source-drop` と 11・12 本目の列）を足したときの種の指紋の書き直しで変わった種は、SQL Server 10／100（種 1・4・17・23・24・38・44・47・54・71＝12 本目の列が DB 側の図に部品の表を足した種）だけで、ほかの方言は 0（12 本目の列を止めると全方言で記録と全種一致することを確かめた）。
- 指紋の要約（`EngineFingerprintDriftTests.SyncPlanSummary`）は取込の代わりに生成器の DB 側の図を使う。DDL の後に生の文で足す計算列（と同じ文で足す列）は、網と同じ関数（`SyncPlanCapabilityNetRunner.AddComputedColumns`）で取込の結果の形で図に足してから、目標の図の変更を引く。どの表のどの列が計算列か・NULL 許容は図の行、式が読む列と仮想か永続かは足す文と列の情報が書く。
  - 足す前は計算列を図に足さなかったので、目標の図の計算列を使う 2 つの水準（`computed-source-drop`・`pk-onto-computed`）が要約に一度も現れなかった（実 DB の種と網は計算列のある図で水準を引くので、要約だけが実際のケースと違っていた）。乱数の引き方は変えていない。
  - 2026-11-29 の書き直しで変わった種は、計算列（と作り直さない表の主キーの変更の除外の連鎖の列）を持つ種：SQLite 781／2000・PostgreSQL 34／100・SQL Server 30／100・MySQL 52／150・Oracle 21／60。網羅の行の種の行は実 DB の種（取り込んだ計算列で引く）なので崩れない。
- 必須の形は方言ごとに決める（`FuzzShape.RequiredFor`）。実 DB では「同じ列の並びの一意制約 2 つの片方の削除と型の変更」を求めない。
  - 後から足した水準の形（`fk-on-unique`・`pk-twin-unique`・`kind-change`・`both-ends-kind-change`・`mismatched-fk-add`）は網では全部求める（`pk-twin-unique` は持てる方言だけ）。実 DB では DB 側の図で出る `fk-on-unique`・`pk-twin-unique` だけを求める。目標の図の変更で出る 3 つは網の 5000 種で 0.4〜3% しか出ず、普段の実 DB の種で出ない種の集合がありうるので、実 DB は形の行が受け持つ。
  - SQLite は DB が同じ列の並びの UNIQUE を 1 つの索引にまとめる。
  - SQL Server は普段 100 種で出ず、形の行の Q6 の 3 つ組が決定的に担う。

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

## 網羅の行

- `SyncPlanCoverageRows`：Id は `coverage-` で始める。失敗の範囲は決定的な行と同じ `方言/scenarios`。種の前に流し、単独の種では流さない。
- 決定的な行（静的な規則の合格側・形の行・来歴の行）は網羅の計数に数えないが、網羅の行は数える。
  - 決定的な行は回帰の網で、選び方を行の述語で決める。
  - 網羅の行は変更の種類と差分の選び方の組を実際に流すための行で、選び方を本物の 5 通りの意味のまま強制する。包み `SelectionOverrideCase`、選び方の本体は生成器の `Select` から切り出した `SyncPlanFuzzGenerator.ApplySelection`（引く順と回数は同じなので、選んだ項目まで含む種の指紋は 5 方言とも不変）。
- 形は 2 つ。
  - 種の行：実 DB の種 N の DB と変更をそのまま使い、選び方だけを強制する。選び方は 1 ケースの最後に引く乱数なので DB と変更は種 N と同じ。実 DB でだけ流す。MySQL 23 行・SQL Server 32 行・PostgreSQL 20 行・Oracle 28 行。夜間の種の数（Oracle は 300 種）で `QUICKER_SYNC_FUZZ_LOG` 付きで流した記録から、欠けを多く埋める種を貪欲に選んだ。種の番号と埋める組は行の表に書く。自由な変数が種で次元表の因子でないので `CoveringArray` は使わない。
    - 制約の形の水準（6 本目の乱数の列）で形が変わった SQL Server の 2 行（種 120・537）と MySQL の 1 行（種 544 の respell type）は、水準を足した後の夜間の種の数の記録から選び直した（SQL Server は種 639 の All と、1 つの種で両方を出す種が無いので種 113・149 の Single に分け、MySQL は種 153 の Default を足した）。同じ水準で普段の種から欠けた組（SQL Server 1 組・MySQL 2 組）は、同じ記録から種 112（SQL Server）と種 196（MySQL）の行を足して埋める。
    - 属性の形の水準（8 本目の乱数の列）で形が変わった MySQL の 1 行（種 925 の Default）は、水準を足した後の夜間の種の数の記録から選び直した（1 つの種で 3 組を出す種が無いので種 32 と種 38 に分けた）。同じ水準で普段の種から欠けた組（SQL Server 3 組＝新しい変更の種類 `set description` の Default を含む）は、同じ記録から種 6・種 5 の行を足して埋める。
    - SQL Server の 2 行（種 56）と MySQL の 1 行（種 16）は、生成器に水準を足して普段の種のケースが変わり、普段の種から欠けた組（SQL Server 3 組・MySQL 1 組）を埋める行（水準を足した後の普段の種の記録から選んだ。今の生成器のまま流す）。水準を足しても既存の種の行は崩れなかった。
    - PostgreSQL 17 行・Oracle 21 行は、普段の数を 100・60 にしたときに欠ける組（PostgreSQL 36 組・Oracle 50 組）を埋める（2026-11-14 の実 DB の 600 種・300 種の記録から、選び方ごとに欠ける変更の種類を最も少ない種で覆うように選んだ）。Oracle の同じ組の外部キー 2 本・同じ列の並びの一意制約 2 つの変更の種類（20 組）は DB の事実で作れないので、行で埋めずに受け入れの欠けとして一覧に載せる。
    - 除外の連鎖の水準（9 本目の乱数の列）で形が変わった 21 行（PostgreSQL 4 行・SQL Server 7 行・Oracle 10 行）は、水準を足した後の夜間の種の数の記録（PostgreSQL 600 種・SQL Server 1000 種・Oracle 300 種）から、選び方ごとに欠ける変更の種類を最も少ない種で覆うように選び直した（2026-11-16）。PostgreSQL は 4 行を消して種 157・245・123 の 6 行を足し、SQL Server は 7 行を消して種 440・275・109 の 4 行を足した。Oracle は、同じ種が今も出す種類で欠けを埋める 4 行（種 113 の Default・Single・Random と種 190 の Single）の埋める組を書き換えて残し、6 行（種 50・184・207）を消して種 113・115・89・65・87・241・211・186 の 10 行を足した。
    - 一部が NULL の重複の水準（10 本目の乱数の列）で形が変わった MySQL の 1 行（種 525 の ByKinds）を、水準を足した後の夜間の 1500 種の記録から、3 つの変更の種類を 1 つの種で出す種 668 に選び直した。同じ水準で普段の種 22 の形が変わり Oracle の普段の 60 種から欠けた 2 組（ByKinds × rename column case・retarget fk）は、300 種の記録から種 100 の 1 行を足して埋める（2026-11-26）。網羅の行の種は種の指紋の記録（普段の種だけ）の外にあるので、生成器を変えると記録の差分に出ずに形が変わる。今回は `SyncPlanCoverageRows.MissingKindProblems` が行を名指しして捕まえた（網羅の行の種を指紋の記録に入れるかは見送り）。
    - 別のスキーマの名前つきの制約の水準（12 本目の乱数の列）で形が変わった SQL Server の 2 行（種 639 の All・種 109 の Default）を、水準を足した後の 300 種の記録から種 6 の All・種 138 の Default に選び直し、同じ水準で普段の種から欠けた 2 組（Default × add table・Random × rename column case）を種 160 の 2 行で埋めた（2026-11-29）。ほかの方言の網羅の行の種は、足した 2 つの水準（行の水準 `computed-source-drop`・11 本目の列）が本流の変更の後に変更を足すだけなので崩れない（MySQL は普段の 150 種で欠け 0 を確かめた）。
    - 一意制約の列の並びの水準（13 本目の乱数の列 `UniqueOrderSeed`）で形が変わった 12 行（Oracle の種 60 の 2 行・MySQL の種 38 の 3 行と種 153 の 1 行・SQL Server の種 149 の 5 行と種 473 の 1 行）を、水準を足した後の記録（PostgreSQL 600 種・Oracle 300 種・MySQL 600 種・SQL Server 1000 種）から選び直した（2026-12-01）。どの行も、行の変更の種類を全部持ち、変更に水準の部品の表 `uo_t` を含まない種を選んだ（後でその水準を変えても崩れにくい）：Oracle は種 93、MySQL は種 327（3 行）と種 176、SQL Server は種 186（5 行）。SQL Server の種 473 の Random（4 組）は 1 つの種で 4 つを出す種が無いので、種 500 と種 200 の 2 行に分けた。同じ水準で普段の種のケースが変わって欠けた組は、行を足して埋める：PostgreSQL の普段の 100 種の 1 組（ByKinds × shrink pk）は種 107、Oracle の普段の 60 種の 2 組（ByKinds × computed nullable・ByKinds × drop tables）は種 93 と種 105（両方を持つ種が無い）、MySQL の普段の 150 種の 1 組（Default × reorder referenced pk）は種 200。網羅の行の赤と網羅しない組の欠けは 1 つの失敗に並ぶ（「照合のまとめ方」）ので、行の選び直しと欠けを埋める行の追加は同じ回で決める。13 本目の列だけを止めた生成器では 4 方言とも欠けが出ないことと、崩れた種がどれも `uo_t` の変更を持つことを確かめた。
  - 手で書いた行（実 DB と網の両方で流す）：SQL Server の参照アクションの変更と、4 方言の計算列の式が読む列の削除 × 巻き添えの作り直し（下の 2 つ目の子項目）。参照アクションの行は、互いに独立した親子 8 組の ON DELETE / ON UPDATE を NO ACTION・CASCADE・SET NULL・SET DEFAULT へ変える形 × 選び方 5 通り。生成器は SQL Server で参照アクションを変えない（`AllowCascade` が偽）。実 DB と網の両方で流す。
    - 計算列の式が読む列の削除と巻き添えの作り直しの行（`coverage-{方言}-computed-source-drop-collateral-fk-All`・SQL Server・PostgreSQL・MySQL・Oracle・札は台帳の項目 `m4-pe3`）：親 gp と子 gt(id, a, x, calc＝a を読む計算列)・外部キー fk_gt（gt.x → gp.id）の DB で、a を消し fk_gt の ON DELETE を CASCADE へ変えて全部を選ぶ。計算列は `ScenarioLive.Computed`（生成器と同じく DDL の後に方言の文で足す）、列の削除は既存の行とモデルの外の依存で断られる文 `DropComputedSource` として宣言する。生成器の行の水準 `computed-source-drop` は巻き添えの制約を持つ種が少なく（普段の網で MySQL 2 種・Oracle 0 種）網の赤が弱いので、決まった形で必ず流す。行は必須の形（`SyncPlanCoverageInput.ExpectedShapes`＝`computed-column`・`computed-source-drop`。形は `SyncPlanScenarioCase` が目標の図で計算列の読む列が消えたのを見て付ける）を出さなくなると `SyncPlanCoverageRows.MissingKindProblems` が名指しする。暗黙コミットの方言（MySQL・Oracle）は R10 → D9 で、製品が fk_gt を名指しするまで赤（2026-11-29 に網で確認）。トランザクションの方言（SQL Server・PostgreSQL）は D9 を掛けず R10 の予言に予告の警告を求めないので赤にならない（形と網羅の組を流す）。SQLite は製品の再構築が生成列を普通の列にしてコミットするので作らない。
    - 子の列が NOT NULL の親子 2 組ずつを SET NULL・SET DEFAULT へ変える行（接尾辞 `fk-actions-not-null-child-set-null`・`fk-actions-not-null-child-set-default`・選び方 5 通り）を別に持つ。SET NULL は計画が外して名指しし（`SetNullRequiresNullableChildColumn`）、SET DEFAULT は列の DEFAULT 制約が要ると計画が警告して DB が断る（`SetDefaultRequiresColumnDefault`）。NULL を許す組と同じ行に入れると、断られる SET DEFAULT の巻き戻しがほかの組の適用まで消すので行を分ける。SET NULL と SET DEFAULT も行を分ける（同じ行だと SET NULL の警告が SET DEFAULT の失敗の予告に数えられ、SET DEFAULT の警告を外しても表明 1 が赤にならなかった）。生成器の行の水準 `set-null-child-not-null`・`set-default-not-null-child` の SQL Server の分を受け持つ。
- 網羅しない組の一覧に残るのは受け入れ（製品・DB の事実）だけ。
- 行が出すはずの変更の種類と強制した選び方を出さなくなったら、`SyncPlanCoverageRows.MissingKindProblems` が行を名指しして赤にする。生成器を変えて種の指紋が変わったら、指紋と一緒に種の行を選び直す。
- 網羅の照合は普段の既定の種の数でだけ行うので、網羅の行を夜間だけに回してはいけない。普段の実行で一覧に無い欠けになる。
- mutation 実証済み。

## 期待の行と実 DB の段

同期の差分と計画の単体テストと、実 DB の同期の統合テストは、期待の行 `SyncPlanExpectationRows`（`SyncPlanExpectationRows.*.cs`・行は `ExpectationRow`・表は `ScenarioTable`）に寄せてある。

### 行の構成と網での照合

- 行は次を持つ。
  - DB 側の図：`Live`（QuickER の DDL で作る）か `LiveSql`（生の SQL）。
  - 目標の図：`Target` / `TargetFromLive`。
  - 選び方。
  - 行を流す方言（能力）。
- 網（DB を使わない）では `SyncPlanCapabilityNetTestsBase.ExpectationRows_Match` が、差分と計画の期待を面ごとに照合する。面は `diff` / `items` / `sections` / `warnings` / `excluded` / `rebuilds` / `reorders` / `exception`。
- 新しく足す行（減るだけの写しに無い行）は札を持ち、実方言を 1 つでも持つなら全実方言に流す（網の能力の鍵と、実 DB の段を持てば実 DB の段の方言の両方）。外す方言は札の `Except(方言, 理由)` に書く（`tests/QuickER.Tests/TestSupport/CLAUDE.md`「分岐の軸の台帳と新しい行の札」）。

### 実 DB の段

- `.OnRealDatabase(r => …)` で実 DB の段を持つ行は、方言ごとの `SyncPlanFuzzTestsBase.ExpectationRows_MatchOnRealDatabase`（5 方言の派生・`SyncPlanRealStage.cs`）が実 DB でも流す。
  - 流れは「DB 側の図を作る → 取込 → 目標の図との差分 → 選び方 → 計画 → 実行 → 取り込み直し」。
  - 目標の図は既定で別の Guid 空間。`PreserveIds(理由)` は例外で、今は使う行が無い。
- 総当たりと同じランナー（`SyncPlanFuzzRunner.RunCaseAsync`）の汎用の表明 1〜5（1b・1c・5b・5c・5d を含む）を照合する。
  - 表明 1：失敗は計画の警告が予告する。
  - 表明 1b：失敗で消えてよい制約だけが消える。
  - 表明 1c：暗黙コミットの方言で同期が失敗したら、前寄せした列の変更（計画の先頭の `MovedFirstCount` 個の文のうちの列の変更）の列の型が同期の前のまま（違反の頭 `moved-first column changed although the sync failed:`）。前寄せは必ず断られる文を先頭へ移して何も変えずに失敗させるので、前寄せした文が通って後ろの文が断られたら前寄せの誤り。警告の種類にもデータの失敗にも依らずに掛ける（予告の警告が型の食い違いだけの失敗に絞っていたため、空の列の警告と一緒に出る Oracle の前寄せ＝4 回目の効果測定の 4PE2 を見ていなかった）。ただし計画が断られるとみなす文の前後の警告（`ConstraintRebuildAroundPresumedRefusal`）を持つときは掛けない（断られるとみなす文を前寄せし、移した文が通って後ろの断られるとみなす文が断られうると計画が告げている）。加えて、失敗を予告する警告（`SyncPlanStaticRules.NonPredictingWarnings` 以外）がどれも型の食い違い（`ForeignKeyColumnTypeMismatch`）で、ケースが宣言したデータの失敗でもないとき、選んだ列の変更の列の型がすべて同期の前のまま（`SyncPlanFuzzRunner.TypeMismatchPromiseBroken`・違反の頭 `altered column changed although only a type mismatch warning predicted the failure:`）。警告の文言は「DB は変わりません」と約束し、計画は断られる文を先頭へ移して何も変えずに失敗させる。外した制約は名指しの警告があると表明 1b が受け入れるので、列の型で見る（3 回目の効果測定の PE1 の再現の形 1 は 1b を名指しの警告で通り抜けていた）。判定の行は `SyncPlanFuzzOracleTests.TypeMismatchPromiseBroken_JudgesOnlyTypeMismatchPromises`。
  - 表明 2 / 2b / 3：選んだ項目が消え、新しい差分が出ず、選ばなかった項目が残る。
  - 表明 4：選んだ変更の外の列属性が変わらない。選んだ列の変更が NULL 許容の変更を述べたかは、変更前と図の列の実効の値（`ColumnNullability.AllowsNull`）で比べる（静的な規則 U1 と同じ読み方。NULL 許容の印のまま比べていたため、図で主キーへ足して印を残した列の NOT NULL 化を「選んでいない」と誤っていた＝期待の行 `plan-computed-type-change-diagram-only-computed-added-to-key-states-not-null`。生成器の主キーの列は印を外す〔`SetPrimaryKey`〕ので、乱数の種の答えは変わらない）。
  - 表明 5：行数と取込の警告。新しく出た取込警告に加え、同期の前の取込警告が同期の後に消えたら、選んだ項目で説明できない限り違反にする（`SyncPlanFuzzRunner.LostImportWarnings`・違反の頭 `import warning lost:`）。取込が表の中の物を捨てた種別（`SchemaImportWarningKinds.RebuildLosesTableContent`）は、その表の削除か名指しした列の削除を選んだときだけ説明でき、ほかの種別はその表に触れる選んだ項目か、計画の `TableRebuildDropsColumnAttribute` の警告で説明できる。外部キーの警告は Subject が列でないので、その外部キーの子の列の削除では説明できない（今は生成器・期待の行がその形を作らない。限界は関数の remarks）。
  - 表明 5b：コミットした同期の前後で、両方にある表の両方にある列（計算列を除く）の NULL の行の数が同じ（`SyncPlanFuzzRunner.NullCountChanges`・違反の頭 `null count changed:`）。型を変えた列も比べる。比べないのは選んだ表の追加・削除の表と、選んだ列の追加・削除の列。数え方は `SUM(CASE WHEN 列 IS NULL THEN 1 ELSE 0 END)`（SQL Server の `COUNT(列)` は text・ntext・image を受けない）。同期は値を書き換えないので、NULL の数が変わるのは値が黙って書き換わったとき（SQLite の rowid の別名へ写した NULL が採番の値に変わる形）だけ。番号は、期待の行の実 DB の段だけの汎用の表明 6 と重ねない。
  - 表明 5c：コミットした同期の前後で、両方にある表の両方にある列の、取込の既定値の式（`ColumnDefaults`）が同じ（消えた・現れたも含む。`SyncPlanFuzzRunner.ColumnDefaultChanges`・違反の頭 `column default changed:`）。型を変えた列も比べる。比べないのは、選んだ表の追加・削除の表と、選んだ列の追加・削除の列と、計画が `TableRebuildDropsColumnAttribute` で名指しした表（SQLite の再構築は既定値を落とすと告げて進める）。列の変更が既定値を読み直して保つ約束（`src/QuickER.Provider/CLAUDE.md`「列の変更が保つ属性」）の総当たりの守り。
  - 表明 5d：同期の前（取込の前）に発火できたトリガーが、コミットした同期の後も発火できる（`SyncPlanFuzzRunner.NewlyBrokenTriggers`・違反の頭 `trigger can no longer fire after the committed sync:`）。判定は方言の `SyncPlanFuzzDialect.BrokenTriggers`（SQLite だけが製品の実行器と同じ `SqliteTriggers.CollectBroken` を通す。ほかの方言は null で比べない）。もとから発火できないトリガーと、表と一緒に消えたトリガーは数えない。テーブル再構築はトリガーの本文を検証しないので、製品が黙ってトリガーを壊す形の総当たりの守り（`src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」）。判定の行は `SyncPlanFuzzOracleTests.NewlyBrokenTriggers_CountsOnlyTriggersBrokenBySync`。トリガーの無い行・種は `sqlite_master` の読み取りが 2 回増えるだけ（期待の行 109 行で約 +0.08 秒）。
  - 表明 5e（先回りの並び）：作り直す表を計画する方言（`SyncPlanFuzzDialect.PlansTableRebuilds`＝SQLite）で、計画器を同じ入力で呼んだ事実の、ビューの規則が先回りの並びから求めた作り直す表の集合（`AssessmentFacts.LiveDependentRebuildProjections`）のどれもが、周が止まったときの状態の作り直す表を含む（`SyncPlanFuzzRunner.ProjectedRebuildProblems`・違反の頭 `projected rebuilt tables miss`）。先回りの並びが最終の計画の並びを含むという主張（ほかの規則の単調性）を文章の根拠だけにしないため。集合は判定器を持つ実 SQLite の取込でだけ求められるので、実 SQLite の期待の行の Fact が、照らした集合が 1 つ以上であること（空振りしないこと）を確かめる（いまは 55）。mutation 実証済み（先回りの集合を空にすると赤）。
  - 表明 5f（位置で読むビュー）：コミットした同期の前後の両方で読めるビューの、前後の両方にある出力の列が、同期の前に読んだ元の列が同期の後も残るのに別の元の列（式を含む）を読むようになったら違反にする（`SyncPlanFuzzRunner.ShiftedViewColumns`・違反の頭 `view column reads another column after the committed sync:`）。元の列は方言の `SyncPlanFuzzDialect.ViewColumnOrigins`（SQLite だけが `GetSchemaTable` の BaseTableName・BaseColumnName をテストの側で読む。ほかの方言は null で比べない）。出力の列は位置でなく、名前（大文字小文字を区別しない）と同じ名前の中の何番目かで組む（列の並びの無い `SELECT *` のビューは表の今の列へ展開し直すので、位置で比べると正しく動くビューを違反に数える）。元の列が消えた出力の列・式の出力の列・片方にしか無い出力の列と、計画が `TableChangeShiftsPositionalDependent` で名指ししたビューは数えない。トリガーの位置の書き込みは発火させないと値の対応が分からないので判定しない。読めるまま別の列を読むビューは表明 1 も実行器の前後の比較も拾わないので、製品の位置の規則（`src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」）を製品の判定器と別の読み取りで照らす。判定の行は `SyncPlanFuzzOracleTests.ShiftedViewColumns_CountsOnlyRemainingOriginsReadElsewhere`。
- 実 DB の段だけの汎用の表明 6：行の後に、製品の取込・実行器が DB のファイルを掴んでいない（`SyncPlanFuzzDialect.HeldFileProblem`。ファイルの DB の SQLite だけが実装し、DB のファイルを排他で開けるかで見る）。
  - SQLite の方言の自分の接続（行数・探針・問い合わせ・空のファイルの作成）はプールしない。製品と同じ組み方の接続文字列でプールすると、製品の掴みとテストの接続を区別できない。取込の接続文字列は画面と同じ `SqliteConnectionStringFactory.Build`。
  - Linux の排他は SQLite のロックと関係しないので、Windows のジョブでだけ効く（→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「ファイルを掴まない接続」）。総当たりの種には掛けない。
- 実 DB の段だけの汎用の表明 7：行が `RealStage.OutsideFile`（`OutsideFileMode`）で行の DB の外にファイルを置いたとき、行の後にそのファイルが製品の取込・計画・実行器で作られていない（`Absent`）・表が `keep` だけのまま（`ExistingDatabase`）（`OutsideFiles.Problem`・違反の頭 `generic assertion 7:`）。生の準備（`RawSetup`）の `{outside}` が方言の `SyncPlanFuzzDialect.OutsideFilePath`（SQLite だけ。行ごとの DB と同じフォルダ）になる。DB の定義の原文の後ろに足した `ATTACH`・`VACUUM INTO` が製品の接続で流れないことを確かめる行（`realdb-schema-text-*`＝`src/QuickER.Provider.Sqlite/CLAUDE.md`「DB の定義の原文を流す前の判定」）だけが宣言する。
- 行の実 DB の期待の面は `outcome` / `error` / `script` / `before` / `after` / `afterdiff` / `probe:名前` / `probe-before:名前`。前後が同じことは `Unchanged()` / `ProbeUnchanged()`。
- 既知の失敗の一覧は通さない。違反はすべて赤にする。
- ランナーの計画の文脈には取込の `ColumnDefaults` も渡す（画面と同じ。既定値のある列の型の種類の変更を J2 の警告で名指しする。総当たりの種も同じ文脈で計画する）。
- 実 DB の段の Fact は種を使わないので、夜間の目印を付けずに普段の CI で流し、網羅の計数に数えない（決定的な行と同じ）。

### DB の前提の作り方

- `Prepare`：取込の前の文。
- `LiveSql`：`RealOnly` を含む（網では流さない）。
- `Setup`：取込の後の行の投入。
  - 網の図（計算列の印 `Column.IsComputed` を持つ列）と実 DB の計算列をそろえる行は、`Setup` で DDL が普通の列で作った表を生の SQL で作り直す（`SyncPlanExpectationRows.RealComputedColumns.cs`。SQLite の `ALTER TABLE ADD COLUMN` は STORED の生成列を足せない）。網でも計算列のある表の計画を照らせる。
- `RawSetup`：実行器の検査を通さない文。SQLite で孤児行やビューを作る行が自分で `PRAGMA foreign_keys` を切り替える。
- `Teardown`。
- 管理者の接続：`AdminSetup` / `AdminTeardown` / `AdminQuery`（Oracle の SYSTEM・MySQL の root。使う行は Oracle の 1 行）。
- カタログは探針 `Probe`（`SyncPlanCatalogProbes`＝方言ごとの決まった問い合わせ）と行ごとの `Query` で読む。

### 計画が警告しない失敗

- 計画が警告しない失敗は `ExpectsUnwarnedFailure(理由)` の行でだけ受ける。汎用の表明 1 を外すのはこの行だけで、表明 1b は外さない。
- 理由は「データの都合：」（計画は列の値を見ない）か「モデルの外の物：」（計画が見ないビューなど）で始める。
- `Outcome` に `failed:` と断片を書き、`Unchanged()` で DB が変わらないことを表明する。

### 行の書き方の照合

- `SyncPlanExpectationRows.Table` が表を作るときに `RealStageProblems` が照合する。見る形は次のとおり。
  - 実 DB の段の期待が無い。
  - 手で組む項目の行。
  - `Live` と `LiveSql` のちょうど一方でない。
  - 網で流さない行に網の期待がある。
  - 行の能力に無い方言。
  - 宣言していない探針。
  - 方言に無い探針。
  - `ExpectsUnwarnedFailure` の理由・`Outcome`・`Unchanged()` の欠け。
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
- 候補キーを証明できないと警告した外部キー自身の消失だけは受け入れる。作り直しに重なったものは注 `warned-alter-foreign-key-exempt:{own-failure|collateral}` として数える。
- 列が空でないと通らない変更の前後で外すと警告した制約（`ConstraintRebuildAroundEmptyColumnChange` が名指しした外部キー＝子の表と名前・主キー＝表・一意制約＝計画の削除の項目の名前から照合キー）の消失も受け入れ、注 `warned-empty-column-change-exempt` として数える（docs の約束どおりの部分適用）。名指しの無い制約・別の表の主キーは違反のまま。
- 既存の行で断られうる文の前後で外すと警告した制約（`ConstraintRebuildAroundRowDependentChange`）の消失も同じ照合で受け入れ、注 `warned-row-dependent-change-exempt` として数える。
- 断られるとみなす文の前後で外すと警告した制約（`ConstraintRebuildAroundPresumedRefusal`）の消失も同じ照合で受け入れ、注 `warned-presumed-refusal-exempt` として数える（製品はどの断られるとみなす文が断られるかを決められず、1 つを前寄せして残りの前後を名指しする契約）。規則表の行は `presumed-refusal-warned-foreign-key-is-a-note`・`presumed-refusal-warning-on-other-foreign-key-is-a-violation`。
- 違反の文に `(rule n; warned=…; dropped-before-failure=…)` を添える。
- 規則は `SyncPlanFuzzOracleTests`（DB なし・1 規則 1 行の表）が固定する。mutation 実証済み。
- 失敗した種の警告の内訳と、「失敗を予告しない種類の警告しか無いのに失敗した種」を出力する（測るだけ）。

### 照合のまとめ方

- 必須の形の表明と網羅しない組の照合は、普段の既定の種の数が 50 以上の方言で行う（門は `SyncPlanShapeSeeds.AssertsRequiredShapes` と `checksGaps`）。5 方言とも普段の数が 50 以上（SQLite 2000・MySQL 150・SQL Server 100・PostgreSQL 100・Oracle 60）で、`SyncPlanShapeSeedGuardTests.DialectsWithManyRegularSeeds_DeclareNoShapeSeeds` がどの方言も既定の数で表明することを固定する。
  - PostgreSQL・Oracle の普段の数は、2026-11-14 の実 DB の測定（PostgreSQL 600 種 1 分・Oracle 300 種 3 分 40 秒。どちらも決定的な行を含む）から決めた。PostgreSQL は 1 種が約 50 ms なので 100、Oracle は 1 種が PostgreSQL の数倍なので門を少し超える 60 にとどめ、欠ける組を網羅の行で埋める。Oracle の夜間は 300 種（夜間の 3 夜＝2026-11-24・25 の実測で、120 種が 2.4〜4.2 分。300 種でも Oracle のコレクションの直列は integration-nightly-rest のいちばん長い直列より短い）。同じ測定の 300 種で、種 221 が生成器の穴＝計算列が参照する列を広げる形を見つけ、生成器を直した。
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
