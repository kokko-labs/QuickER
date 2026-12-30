# SyncPlanFuzz の詳細：能力の組の網と網羅

索引は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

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
    - 縮めた既定名の食い違いは、生成器の長い名前の水準（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.generator.md`「生成器と方言の宣言」）が作る形で捕まえる。
  - 関係 N3（除外の不動点。`SyncPlanCapabilityNetRunner.ExclusionFixedPointProblems`・違反の頭 `relation N3:`）：計画が外した項目（`SyncPlan.ExcludedItems`）を最初から選ばずに計画を作り直しても、新しく外れる項目が無く、計画の形（実方言は同期スクリプト）が元と同じことを表明する。計画が何も外さなかったケースは何もしない。
    - N3 は外しすぎ（外さなくてよい項目を外した形）を見ない。外した項目を最初から選ばない計画は外しすぎの前と同じ計画になるので、「新しく外れる項目が無い」が破れない。周をまたいでビューの規則が作り直しの理由を数える外しすぎ（`src/QuickER.Provider/CLAUDE.md`「除外の周」の単調でない規則）は、実 SQLite の期待の行と、「期待の行と実 DB の段」の表明 5e（先回りの並び）が受け持つ（網はビューの判定器を持たない）。
    - 製品は除外を何も外れなくなるまで繰り返す周の中で呼ぶ（`src/QuickER.Provider/CLAUDE.md`「除外の周」）。周の外で項目を外すと、2 回目の計画では周の中の判定がその先の項目を外すので、「新しく外れる項目が無い」が破れる。DB の規則を知らずに周の約束そのものを見るので、静的な規則が判定しない再構築の方言（SQLite）にも掛かる。
    - 警告は比べない（外した項目の名指しは 2 回目には出ない）。選び方は元の項目の印を一時的に落として渡し、必ず戻す（差分を作り直さない）。
    - 一部だけ外す項目（型の変更も含む列の変更。製品は NULL 許容化だけを外して型の変更を残し、元の項目を外した一覧に載せる）は、2 回目も選んだままにして、同じ項目がもう一度外れることを見る。選ばないと、残るはずの型の変更まで消えて計画の形が変わる（夜間の網の種 SQLite 11416・PostgreSQL 9214・SQL Server 5254 で、関係の言い過ぎとして見つかった。普段の種には出ない）。見分ける条件（列の変更で、`AreSameType` で型が違う）は製品の枝と同じ 1 行。
    - 掛けるのは、乱数の種・決定的な行（形の行・来歴の行を含む）・網羅の行の全部と、期待の行のうち差分から項目を作る行（`SyncPlanExpectationRunner`。手で項目を組む行は、差分が作らない組み合わせを持ちうるので掛けない。能力の組だけの行は、同期スクリプトの代わりにセクション・再構築・列順の 3 面で比べる）。
    - 網の出力に「relation N3 on X of Y seeds」（計画が項目を外した種の数）と、除外の連鎖の形の種の数を書く。2026-11-16 の普段の 5000 種で、N3 が 2 回目の計画を作った種は SQLite 691・PostgreSQL 612・SQL Server 660・MySQL 384・Oracle 884。
    - 取り下げのあるケースにも掛かる。計画器は前寄せの組から一意制約の作り直しを取り下げた後、取り下げた項目を除いて選択からやり直すので、取り下げた項目を最初から選ばない計画と同じになる（`src/QuickER.Provider/CLAUDE.md`「位置の状態と歩き」）。既知の失敗の一覧（`SyncPlanCapabilityNetKnownFailures`）は空。MySQL の形の行の必ず含む行 `ah2-two-readded-uniques` が回帰の網として残る。
    - mutation 実証済み（2026-11-16）：列が残らない表・作り直さない表の除外を 1 つずつ周の外へ出すと、網の種だけで赤になる（順に SQL Server・PostgreSQL・Oracle の 16・25・13 種、SQLite の 131 種）。後ろの 1 つは静的な規則の違反が 0 で、N3 だけが赤にする。除外の連鎖の水準を止めると、後ろの 1 つは種からは赤にならない。
  - 関係 N4（文の並びの計画の形。`SyncPlanCapabilityNetRunner.StepPlanProblems`・違反の頭 `relation N4:`）：製品の計画（`SyncPlanner.BuildPlan` が返す、計画器 `StepPlanner` の文の並びの計画＝`SyncPlan`）の、文の由来と対・歩きの終わりの状態・取り下げ・前寄せの印が約束を守り、テストが読むセクションと項目の形（テスト側の写し `SyncPlanSections`）が文の並びを落とさず取り違えないことを表明する（`src/QuickER.Provider/CLAUDE.md`「計画の文と由来と対」「文を読む方言ビルダー」「逐次 DDL の組み立て」「位置の状態と歩き」）。
    - テストが読むセクションと差分の項目の形（`plan.Sections`）は、テスト側の写し（`SyncPlanSections.cs`。C# の拡張プロパティ）が計画の文の並びから導く。まとめ方は製品の `StepSections.Of`。選んだ項目から来て種類の変わらない文は元の項目そのもの（参照を保つ）、列の組を並べ替えた外部キーの追加は列の組だけ違う複製（`SyncPlanSections.WithForeignKeyColumnPairs`）、作り直しを展開した文と計画器が足した文は文の値から組み立てた項目（説明は由来から）、対になった主キーの解除と付与は同じ 1 つの項目。計画ごとに 1 回だけ導いて覚える（何度読んでも同じ参照）。複製が列の組のほかの全部のプロパティを写すことは `SyncPlanFuzzOracleTests.WithForeignKeyColumnPairs_CopiesEveryOtherProperty` が見る。
    - 表明すること。
      - テスト側の写しの形の自己検査（`ReadableFormProblems`）：(a) セクションの項目の数の和 ＋ 再構築の数 ＋ 列を動かす文の数 ＝ 計画の文の数。(b) 1 つの項目を 2 つの文が持つのは、同じ対を持つ主キーを外す文と付ける文だけで、同じ対の主キーの文どうしは同じ参照。(c) 選んだ項目から来て（`SelectedOrigin`）種類の同じ文は元の項目そのもので、列の組を並べ替えた外部キーの追加は別の参照で列の組が文と同じ。
      - 前寄せの印（`MovedFirstProblems`）：テスト側の写しのセクションのうち印を持つものは先頭から続き、その文の数の和が計画の前寄せした文の数（`SyncPlan.MovedFirstCount`）と同じ。
      - 文で表せない計画では、製品が理由を名指しした `InvalidOperationException` で断る（違反の頭 `relation N4: product plan:`）。
      - 文の由来と対の形（`StepShapeProblems`）：1 つの対は外す文 1 つと付ける文 1 つ（同じ種類の制約・同じ表・外す文が前）。暗黙の理由ごとの対の有無（外部キー・主キーの外し直しは必ず対・一意制約の外し直しの付ける文は必ず対・ほかの理由は対なし）と文の種類。外すだけの一意制約の削除（列と一緒に消える・主キーが置き換える）は、理由ごとの警告が同じ表・同じ構成列を名指しする。作り直しを展開した外す文と付ける文は同じ対を持つ。
      - 歩きの終わりの状態（違反の頭 `relation N4: end state:`・`SyncPlanCapabilityNetRunner.EndStateProblems`）：逐次 DDL の方言の計画（計画器の結果の事実 `AssessmentFacts.IsTableRebuildDialect` が偽）だけに掛け、文の並びを DB の今の図から歩いた終わりの状態（`PlanWalk.Over(...).End`）が同期後に在る制約と合う。期待は計画の事実（`StepPlannerResult.Facts`）の同期後の事実と DB の今の図から組む：主キーは同期後に在る表ごとに `PostSyncSchema.PrimaryKeyOf` の列の並び、一意制約は同じ表の `PostSyncSchema.UniqueKeys` の列集合の多重集合、外部キーは DB の外部キーから選んだ項目の最終形の削除（項目の DB のリレーション）を除いて追加を足した多重集合（子と親の表・列の組の集合・実効名・参照アクション）。照合はテストの中にだけ置く。再構築の方言の計画に掛けないのは、位置の状態が表の作り直しの文を当てないため（作り直した表が同期後の図と合うことは実 SQLite の総当たりが確かめる）。
      - 取り下げの名指しと位置（違反の頭 `relation N4: withdrawal:`）：取り下げた項目の並び K（`StepPlannerResult.Withdrawn`）について、種別 `UniqueConstraintRebuildKeptForForeignKey` の警告は K の数だけあり、断られうる文の前後の名指しの 4 種別より前・ほかの警告より後に並び、外した項目の末尾は K の順の K（K が空ならその種別の警告は無い）。
      - 再構築の成分のうち面の行が書かないもの（`TableRebuildPlan.RowidAliasNullGuardColumn`・索引とトリガーの `TableName` と `CreateSql`）は、製品の計画と、同じ入力で計画器を呼んだ計画を位置で突き合わせて比べる（計画が決定的であることの照合）。
    - 掛けるのは、乱数の種・決定的な行（形の行・来歴の行を含む）・網羅の行と、期待の行の全部（差分から項目を作る行と手で項目を組む行の両方）。計画が何も外さないケースにも掛ける。文で表せないのは、例外を期待する手で組んだ行だけで、理由ごとに数える。
    - 空振りの検査（`SyncPlanCapabilityNetRunner.StepPlanCoverageProblems`）：どの方言も、種・決定的な行・網羅の行に掛けなかったケース（文で表せない計画）があれば赤。1 つにも掛けなければ赤。計画器の結果の事実（その計画をテーブル再構築の方言の計画としたか）が、どの計画でも網の宣言 `SyncPlanFuzzDialect.PlansTableRebuilds`（SQLite だけ真）と一致しなければ赤（製品の判定が誤ると、歩きの終わりの状態の照合が黙って飛ばされるか再構築の方言に掛かるので、製品と独立した宣言で照らす）。逐次 DDL の方言では掛けた計画の全部に歩きの終わりの状態の照合を掛け、再構築の方言では 1 つにも掛けない（違えば赤）。トランザクションの方言に取り下げのあるケースがあれば赤。流す種が普段の既定の数以上のとき（必須の形の表明と同じ門）、暗黙コミットの方言では前寄せのある計画と前後の名指しの 3 種別を持つ計画が、テーブル再構築の計画を組む方言では既存の表の再構築・表を作るだけの再構築・再構築と残ったセクションの両方を持つ計画が、それぞれ 1 つ以上無ければ赤。同じ門で、逐次 DDL の方言では、対になった主キーの解除と付与を持つ計画が 1 つも無ければ赤（写しの形の自己検査 (b) の空振り）。決定的な行が取り下げの形を必ず出すと宣言した方言（`SyncPlanFuzzDialect.ScenarioRowsWithdrawUniqueRebuild`＝MySQL の形の行の必ず含む行 `ah2-two-readded-uniques`）で決定的な行を流したとき、取り下げのあるケースが 1 つも無ければ赤。同じ門で、方言ごとの宣言 `SyncPlanFuzzDialect.ImplicitStepReasonsPlannedFor`（計画器が足す文の理由＝`ImplicitStepReason`）の理由ごとに、その理由の文を持つ計画が 1 つ以上無ければ赤、宣言に無い理由の文を持つ計画があれば赤（その理由の文に掛かる照合と、その理由の文を読む規則の空振り）。5 方言の宣言の和が列挙の全値と一致することは `SyncPlanFuzzOracleTests.ImplicitStepReasonsPlannedFor_CoverEveryReason`（DB なし）が見る（2026-11-26 の普段の 5,000 種で、SQLite は 0 種類・PostgreSQL・MySQL は 4 種類・SQL Server は主キーと一意制約の外し直しを足した 6 種類・Oracle は主キーが置き換える一意制約を足した 5 種類）。
    - 網の出力に「relation N4 on X of Y; unrepresentable: 理由=数, …; withdrawals on W; end state on Z; moved first on M; rebuilds: existing E, create-only C, with sections S; paired primary keys on P」を書く。
    - 受け入れる差の一覧は持たない（差が出たら違反）。2026-11-19 の普段の種の数では、5 方言とも種 5,000 と決定的な行・網羅の行の全部（SQLite 181・SQL Server 160・PostgreSQL 382・MySQL 157・Oracle 116）に掛かった。期待の行は SQLite 156・SQL Server 302・PostgreSQL 149・MySQL 194・Oracle 139、合成の能力と比較の行は 48 のうち 47（掛けない 1 つは、要るメンバーの無い項目を断ることを見る行）。取り下げのあるケースは MySQL の 4（種 1・形の行 3）。SQLite の再構築を持つ計画は、種で既存の表 3,451・作るだけ 361・残ったセクションつき 609。前寄せのある計画は種で MySQL 238・Oracle 106。対になった主キーを持つ計画は種で PostgreSQL 601・SQL Server 898・MySQL 602・Oracle 627。
    - 外すだけの暗黙の一意制約の外し直し（表ごと消える一意制約。構成列が消える形は、先に「列と一緒に消える一意制約」として外れる）は、差分が作らない入力でしか起きず、乱数の種・決定的な行には出ない。手で項目を組む期待の行 `plan-implicit-unique-rebuild-on-dropped-table-drops-only` が受け持つ（この文に対を付けると、対の形の違反で赤になる）。
    - 計画の事実だけを読む評価の規則と積み方（`AssessmentRules.Add`）、テーブル再構築の合成（`src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」）、両端の変更の組と SET NULL の子の列の NOT NULL 化の前寄せは、N4 が比べる相手を持たないので N4 では赤にならない。守りは期待の行（`plan-warning-order-*`・`plan-rebuild-*`・`plan-move-first-pair-changes-of-both-ends-oracle-like`〔合成の能力 `Neutral-NonTransactional`＝Oracle の DB はこの形の組をどれも受け入れ、静的な規則 M1 が実方言の行を赤にするため〕・`plan-move-first-not-null-on-child-of-retained-non-set-null-fk-stays-mysql`）と実 DB の総当たり。
    - mutation 実証済み（2026-11-19）：位置の状態が一意制約を外す文・外部キーを付ける文を当てない（2 通り）・取り下げの名指しを前後の名指しの後に積む・取り下げた項目を外した項目へ積まない・再構築の方言の判定を常に偽にする・終わりの状態の照合の呼び出しを外す・前寄せを当てない（静的な規則 M1 が赤）・セクションの鍵から前寄せを外す（前寄せの印が赤）。写しの形の自己検査は、写しが対の主キーに別々の項目を作る・文を 1 つ落とす・選んだ項目の代わりに文の値から組んだ項目を返す、の 3 通りがどれも赤。
  - 関係 N6（初めから選ばれる追加。`SyncDefaultSelectionRelation`・違反の指摘 `relation N6`）：初めの選択（差分に製品の `InitialSelection.Apply` を当てた直後＝利用者が何も触らずに流す同期）に、DB が必ず断る追加と、作れても親と同じ値の子の行を断る外部キーの追加が入らないことを表明する。
    - 初めの選択を、選び方を当てる前に控えて判定する。判定は計画も警告も製品の宣言も読まず、DB の今の図・選ばれた追加・取込が名指しした図に入らない制約の名前だけから、テストの側の事実（静的な規則 R4・R7・R8・R11・R12・R14 と同じ関数と `SyncPlanFuzzDialect.RefusesForeignKeyAddition`・`RefusesRowsOfForeignKeyTypes`）で決める。
    - 種類は、外部キー・一意制約・表の追加が DB に在る名前と重なる・同じ定義の外部キーが在る・両端の型を断る・親と同じ値の行を断る・NULL にできない子の列への SET NULL の 7 つ。図の中の制約どうしの名前の重なりは違反に数えない（図を直さないと解けない）。
    - MySQL の同じ表の外部キーと一意制約の同じ名前は、DB が受ける形と断る形が混ざるので違反に数えず、DB の制約との重なりと図の中の重なりを分けて数だけ出力に書く。型の答えを測っていない組も、方言ごとに並べて出力に書く。
    - 掛けるのは、乱数の種・決定的な行・網羅の行・期待の行のうち差分から項目を作る行。SQLite は制約名を保存せず型も見ないので、いつも 0 件。
    - 外部キーの型の答えの正本は `SyncForeignKeyAdditionFacts`（実 DB で測った組・断る／親と同じ値の行を断る／行も入る）で、`SyncPlanFuzzOracleTests.ForeignKeyAdditionOracle_FollowsMeasuredFacts` がテストの側の答えと、`SyncPlanFuzzOracleTests.ProductAdditionVerdict_ForMeasuredAdditions_IsNeverLessCautious` が製品の宣言の今の答えと照らす。外部キーを張ったまま列を変える文の答えとは別（Oracle の N 付きの型と N の無い型は、足す文だけを断る）。
  - 関係 N7（一緒に選べば通る変更。`SyncPassingCompanionRelation`・違反の頭 `relation N7:`）：必ず断られる変更に添える「一緒に選べば通る変更」（`SyncPlanner.ExplainRefusedChanges`）を実際に選んで計画し直すと、その変更が断られも外されもせず、添えた変更とほかの変更に新しい断りが出ないことを表明する。
    - 作り直した計画は静的な規則 W9 にも渡し、断られないという答えを製品と別の状態で確かめる。2 つ以上を添えた答えは、どの 1 つを除いても通らないことも見る。
    - 答えが空のときは、選んでいない変更を 1 つずつ足して計画し直し、どれを足しても通らないことを見る。2 つ以上を足して初めて通る形は見ない（製品もそこまで探さない）。
    - 調べていないという答え（`null`）は、選んだ変更が 100 件以上の図でだけ受け、断られる変更の全部がそうであることを見る。
    - 掛けるのは、断られる変更のある計画の全部（乱数の種・決定的な行・網羅の行・期待の行の実方言）。数は「relation N7 on X refused changes」の行に書く。
  - N1 について、種を減らすと見逃しうる：N1 で捕まえる形のうち、同期後の NULL 許容（`PostSyncSchema.AllowsNull`）は既定の 5000 種のうち Oracle の網の種 2269 だけ、SQLite の再構築の列の追加の写しは SQLite の網の種 6 つ（632・825・3749・4276・4277・4665）だけが捕まえる（2026-11-09 の測定。どちらも種を 500 に減らす変異テストの環境では捕まえない）。こうした形は期待の行（`plan-set-null-post-sync-nullability-alter-to-key-column-flagged-nullable`・`plan-rebuild-column-changes-of-key-columns-flagged-nullable-stay-not-null`）が受け持つ。N1 だけに守りを任せる形は、網の既定の種で何種が捕まえるかを確かめて、少なければ行を足す。
- 次元表 `SyncPlanCapabilityNetDimensions` の中身は次のとおり。
  - 選び方・変更の種類・同期計画の形を変える `SyncDialectCapabilities` の 30 項目。派生ごとの固定の水準で、書き下ろしの表とプロバイダの値の食い違いは宣言の誤り。能力どうしの組は数えない。
  - 変更 1 つにだけ値を持つ 3 因子。生成器が変更の文に `{type=…}` `{refs=…}` の札を書く。
    - `AlteredType`：型の変更の行き先。方言の上限ちょうどは `AtLimit`。
    - `ReferencingFks`：主キーの変更で参照する外部キーの数。
    - `ReferentialAction`：参照アクションの変更の行き先。
- 因子の棚卸しの同期計画の能力の除外 17 件と、名前の DDL の往復の識別子の上限・`TruncatesLongIdentifiers` の除外は、この次元表の Source になっている。
- 方言の固定の水準にできない宣言（関数・null を持つ値）は、それを読む変更の種類の水準の Source にする（`SyncPlanFuzzDimensions` の変更の種類）：`move pk` は `SingleColumnPrimaryKeyReplacesNull`、`alter type` は `IncompatibleForeignKeyTypeVerdict`（外部キーを外し直さない方言の前寄せの型の判定）、`add unique` は `UnqualifiedTableSchema`（名前の重なりの判定の修飾の無い表のスキーマ）、`drop unique` は `ForeignKeySupportAfterKeyDrop`（前寄せのキーの削除で残るキーが外部キーを支えるか・SQLite は null）、`add fk` は `DifferingForeignKeyTypesOnAddition`（足す文が両端の型の組を受けるか）。宣言を足して次元表にも除外にも載せないと、因子の棚卸し `FactorInventoryGuardTests.EveryMember_IsSourcedOrExcluded` が赤にする。
- ガード：`SyncPlan/CapabilityNet`（関係 N3・N6・必須の形 `exclusion-chain-*`）。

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
