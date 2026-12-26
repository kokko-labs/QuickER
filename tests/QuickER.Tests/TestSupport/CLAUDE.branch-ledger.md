# TestSupport の詳細：分岐の軸の台帳と新しい行の札

索引は `tests/QuickER.Tests/TestSupport/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 分岐の軸の台帳と新しい行の札

直し残し（修正が指摘された 1 つの方言・値の形・入口だけに受け入れの行を足し、隣の枝を残す形）を、「行 1 本」でなく「生成の表の入力の水準＋領域の標準の軸への水準つきの答え」で受けさせる。3 回目の効果測定（2026-11-26）で新しい中以上 12 件のうち 6 件が直し残しだった。4 回目（2026-11-28）は 7 件のうち台帳に項目があったのが 1 件だけで、軸の問いの文に書いてあった水準（精度とスケール・値オブジェクトの列）を答えで選び落としていた。そこで軸に水準の一覧を持たせ、交差させる答えはどの水準も「入れる」か「入れない（理由）」のちょうど一方にした。

- 機械で塞ぐのは 2 つの道：札の対象の表に、水準と軸の答えを宣言せずに行だけ足す道と、交差させる軸の水準を答えずに通す道。水準の一覧そのものの不足・札の外の表と単発の Fact・判定役の宣言の読み方の正しさは、指示書とレビュー（隣の腕の mutation・隣の枝だけを探すレビュー・効果測定の「足りなかった軸の水準」の欄）で受ける（「残る道」）。
- 型は `Engines/ScenarioRowBaseline.cs`（札と写し）と `Engines/BranchAxisLedger.cs`（台帳・標準の軸と水準・答え）。

#### 新しい行の札と減るだけの写し

- 札の対象の表の Id を、減るだけの写し（各アセンブリの `row-baseline.json`・eol=lf）と比べる。写しに無い Id は札（`RowTag`）を持つ：台帳の項目の Id（`RowTag.Ledger`。答えだけの項目でもよい）か、種別つきの理由（`RowTag.Reason`。種別は改名・新機能の行・文書の特性の固定、と対照＝`RowTag.Control`）。種別の無い理由（`Unspecified`）・空や具体的でない理由・台帳に無い Id は赤。
  - **写しに無い行の札にレビューの指摘（`ReviewFinding`）は使えない**：指摘の受け入れは台帳の項目を名指しする（低の指摘・台帳の対象外の高・中は答えだけの項目でよい）。写しにある古い行の `ReviewFinding` はそのまま通る。種別を残すのは古い行を読むためで、形の規則（「指摘の番号（記録）：軸を水準で交差させない理由」）は `RowTag.Problems` が古い行にも掛け続ける。自己検査の行は `ScenarioRowBaselineTests` の `new-row-with-review-finding`・`new-row-review-finding-with-round-prefixed-number`（新しい行は形が整っていても赤）と `old-row-with-review-finding-stays`。
  - 対照の札（`RowTag.Control(照らす行, 理由)`）は、照らす行の Id か水準の Id（`ControlOf`）を必須にし、同じ表のほかの Id であることを照合する（自分自身・ほかの表の Id・無い Id は赤。`ControlOf` を持てるのは対照の札だけ）。自己検査の行は `new-row-control-without-control-of`・`new-row-control-of-missing-id`・`new-row-control-of-other-table-id`・`new-row-control-of-itself`・`new-row-control-of-on-other-kind`。
  - 手で書く表は行 Id に札を付ける（`ScenarioRow.Tag`・インターセプターの表の `InterceptRow` の最後の引数・同期のモデルのシナリオの `SyncModelScenario.Tag`）。生成の表は行 Id でなく、因子の水準（`Level.Tag`・写しの Id は `因子=水準`）と必ず含む行（`RequiredRow`・Id は行の名前）に札を付ける。
  - 札の対象の表の一覧は、各アセンブリに 1 か所（Integration の `RowBaselineTables`＝同期の期待の行・決定的な行〔形の行と来歴の行を除く〕・網羅の行の手で書いた行・述語の表・形の行の水準と必ず含む行・同期のエンジンの決まった行・トリガーの記録の表・トリガーの守りの表・同期のモデルの網羅の行・同期のモデルの決定的なシナリオの手で書いたもの〔`SyncModelScenarios.HandWritten`＝割り込みの全積で生成する名前 `SyncModelScenarios.GeneratedInterruptNames` を除く〕、QuickER.Tests の `RowBaselineTables`＝インターセプターの表 2 つと翻訳器の変換の表 `table:TranslatorConversions`）。QuickER.Tests から Integration の表は見えないので 2 つに分ける。
  - 一覧に入れない表と理由は、Integration の一覧の XmlDoc に書く（網羅の行の種の行＝Id が種の番号を含み生成器を変えるたびに選び直す・来歴の行と割り込みの全積の名前＝全積の生成の行で水準を足すと行が増える形・方言の型の実 DB の表＝5 方言で共有する行を基底の 1 つの Fact が回す）。
- 同期の期待の行の新しい行（写しに無い行）は、実方言を 1 つでも持つなら全実方言に流す（網の能力の鍵と、実 DB の段を持てば実 DB の段の方言の両方）。外す方言は札の `Except(方言, 理由)` に書く。実方言を持たない行（合成の能力の鍵だけの網の行）は規則の外。
- 照合は各アセンブリの `RowBaselineDriftTests`。出力に「写しに無い行 N 本（台帳 M・理由 K）」と札の一覧を書く（review-gate が毎回読む）。
- 書き直し（`QUICKER_REGEN_FIXTURES`）は、写しのうち今もある Id だけを書く（消えた Id を落とすだけ）。Id を足さず、写しに無い表も書かない。行を足して書き直しを流しても札の問題は赤のまま。写しから表の項目を消して書き直しても、その表は書き戻されずに赤（`写しに表が無い`）。
  - **表を一覧に足すときは、写しの JSON にその表の項目（今の Id の全部）を手で足す**（差分にそのまま見える）。一覧から外すときは写しの項目も消す（残すと赤）。
  - 写しのファイルが無いときに全部を書く道は無い（消して作り直す抜け道になるため。無ければ全行が札なしで赤）。

#### 分岐の軸の台帳

- 宣言は `tests/QuickER.Tests.Integration/BranchAxisLedgerEntries.cs`（純粋なデータ）。作らない形の宣言と同じく QuickER.Tests へ逆向きにリンクし、CLAUDE.md の照合の行 Id の本文から名前で外す（判定役・指摘のセル・照らす先に行 Id を書くため）。
- 1 項目＝直し残しの指摘 1 つか、軸への答えだけを残す指摘・過去の修正 1 つ：Id・指摘・領域・状態・結び・判定役・標準の軸への答え・直す区切り。
  - 状態は 4 つ。予定（`Planned`＝表・入力の因子と水準・指摘のセル・証拠を文で持つ `PlannedBinding`・判定役も文）／結び済み・未修正（`BoundUnfixed`＝生成の表に水準を足したが製品を直していない）／結び済み・修正済み（`BoundFixed`）／答えだけ（`AnswerOnly`）。修正済みにできるのは、結び（`BranchBinding`）と判定役のある項目だけ。予定と結び済み・未修正は直す区切りを持つ。
  - 答えだけの項目（低の指摘・台帳の対象外だった高・中・過去の修正の棚卸し）は判定役・結び・証拠・直す区切りを持たず、照らす範囲（`BranchAxisItem.Range`＝領域の範囲の名前から書く方言・実装先・転送）と、範囲に入れない名前ごとにちょうど 1 つの理由（`RangeExclusions`＝`RangeExclusion(名前, Accepted / Pending, 根拠)`）を持つ。照らす範囲は、結び済みの項目の指摘のセルの範囲の代わりに入れる水準を照らす（`BranchAxisItem.CheckedTargets`）。
  - 結び（`BranchBinding`）：生成の表（台帳の部分の名前）・入力の水準（`LevelRef`＝その表の次元表にある因子と水準）・指摘のセル（必ず含む行の Id と範囲の方言・実装先）・分岐に入った証拠の名前・水準が出ない方言と理由と根拠（`AbsentTarget`。根拠は「相対パス「見出し」」か宣言のメンバー名 `型.メンバー`）。
  - 判定役は、結び済みの項目では作らない形の宣言の受け持つ守りと同じ書き方（地図の名前・テストの名前）で、同じ関数で実在を照合する。予定の項目は文のまま照合しない。
  - 証拠は名前だけを持ち、判定の関数は生成の表の側に置く（形の行は `SyncPlanBranchEvidence.ByName`。網の方言の派生が決定的な行の結果へ掛ける）。
- 照合：
  - 構造（`BranchAxisLedgerChecks.Problems`）：状態と結び・照らす範囲の組・判定役・直す区切り・領域の全部の軸にちょうど 1 つの答え・水準つきの答え（「領域の標準の軸と水準」）・方言の宣言の軸の点検・水準が出ない方言と照らす範囲に入れない名前の理由と根拠の形。両アセンブリで流す。軸の定義の問題（水準の Id の重複・照らす先も作らない理由も無い水準・両方を持つ水準）も同じ関数が見る（自己検査は `BranchAxisLedgerChecksTests.Areas_ReportBrokenLevels`）。
  - 結びと照らす先（Integration の `BranchAxisLedgerTests`）：領域の範囲の名前が製品の名前と一致すること（`AreaTargets_MatchProductNames`＝同期の計画は `DialectNames.All`・値の束縛は `RuntimeTarget` の名前・同期のエンジンは `SyncModelTransport` の名前・SQLite の判定は sqlite・EF Core は EF Core 版の `RuntimeTarget` の名前・ナビゲーションの形は `RuntimeTarget` の名前・OpenAPI は Remote・EditModel は実装先に依らないので領域の名前の定数 1 つ）・結び済みの部分が登録簿にあり台帳に結べる表であること・水準が次元表にあること・指摘のセルが必ず含む行にあること・証拠の名前があること・**項目の水準が出る方言を出力に書き、出ない方言は水準が出ない方言に理由と根拠を書く**・根拠の実在（見出しはファイルの見出しの行、メンバー名は反射）・入れる水準の照らす先（`IncludedLevels_AreCreatedOnRange`。「入れる水準の照らし方」）。
  - 判定役と地図（QuickER.Tests の `BranchAxisLedgerGuardTests`）：結び済みの判定役の実在・生成の表が影響の地図の守りにあること。
  - 指摘のセル（能力の組の網の方言の派生・`SyncPlanBranchEvidence.NetProblems`）：指摘のセルの行は範囲の方言で流れる（流れなければ赤）。修正済みなら証拠が出る。結び済み・未修正なら、その行は違反を持ち、違反はその項目の Id を指摘の名前に持つ既知の失敗の一覧の Pending（直す区切りが項目の直す区切りと同じ）に当たる。違反なしで流れたら赤（直ったのに状態を切り替えていない）。違反は DB なしの網で出る形にする（実 DB でしか出ない違反に頼ると、普段の CI で状態の切り替え忘れが見えない）。自己検査は `BranchAxisLedgerTests.NetProblems_FollowStatus`。網羅しない組は既存の一覧（網羅しない組・作らない形の宣言）で扱う。
  - 修正 AH の項目（`ah-move-first`）で配線を確かめた：製品の前寄せを外す mutation で、指摘のセル（Oracle の形の行）は静的な規則の違反 0 のまま、台帳の証拠だけが赤にした。
- 今の項目（159）：結び済み・修正済みの 16 項目と、答えだけの 143 項目。結び済み・未修正の項目と予定の項目は無い。数と Id は台帳の宣言（`BranchAxisLedgerEntries.Items`）の領域ごとの内訳で、項目を足した区切りが書き直す。
  - 結び済み・修正済み（指摘のセルの行で分岐に入った証拠が出る）：同期の計画 6＝ah-move-first（配線の確かめ）・pa1・pe1・pe3・m4-pd1・m4-pe2、値の束縛 10＝ha1・ha2・ha4・m6-json-collection・xb1・xt4・4xt2・4xt3・4xt4・4xt5。
  - 答えだけ：SQLite の判定 21＝4xs1・4xs2・xs1・xs2・xs3・xs4・xs5・xs10・pc1・pc6・m5-xsb1・m5-xs1・m5-pc1・m5-xsb3・m6-xsb6・g2-rebuild-temp-name・g2-fk-uncheckable-parent-key・m6-xsb4・m6-xsb7・4xs3・4xs4。
  - 答えだけ：同期の計画 27＝tn-type-spelling・pb1・pd1・pe4・m4-pa1・m4-pc5・m4-pb2・m4-pb1・m4-pe3・m4-pc1・m4-pe5・nt1-computed-type-pk-nullability・m5-key-drop-group・m5-pe1・fix-a・fix-ah・fix-g1a・fix-el・fix-sq・old-da03e75・a1-name-casing・a1-held-names・e16-diagram-names・e53-fk-replacement・e59-unique-replacement・g2-default-pk-name・m7-dm1-default-schema-name。
  - 答えだけ：値の束縛 33＝xt1・xt2・xt5・xb3・xb4・ha3・p1・4xt1・4xt7・4xb3・tl1・tl2・tl3・m6-negated-ordering・m6-whitespace-collation・m6-string-match-guard・m6api-a2-evaluator-unwrap・m6api-a2-value-only-string-reference・m6api-a2-json-value-read・m6api-a2-equals-null-sensitive・m6api-a2-binary-span-equals・m6api-a2-ulong-floating・m6api-a2-ulong-order・m6api-a2-ulong-value-object・m6api-a2-decimal-column-ulong-value・m6api-a2-efcore-culture-comparison・m7-qf1-value-only-span・fix-d3・fix-ct・fix-0924・old-ac0aecc・old-758cbbf・old-ebaa63d。
  - 答えだけ：同期のエンジン 7＝old-07e46b1・4a8・4b8・4c8・4c9・m5-sync-fk-check・m6-d5。
  - 答えだけ：EditModel 16＝m6-nea1・m6-nea7・m6-nea3・m6-nea4・m6-neb4・m6api-a1-accept-restore-input・m6api-a1-undo-delete-abandon-edit・editmodel-parent-nav-notify・editmodel-load-ring・editmodel-refuse-ring・editmodel-parent-fill・editmodel-accept-only-saved-rows・editmodel-accept-changed-after-save・editmodel-saved-deletion-settled・editmodel-move-between-parents・editmodel-stored-key-edited。
  - 答えだけ：OpenAPI 3＝m6-no2・openapi-v3-compile・remote-row-request-self-child、ナビゲーションの形 20＝m6-ni2・m6api-a1-delete-added-under-removed・m6api-a1-hold-back-unfilled-fk・m6api-a1-second-arrival-deleted・m6api-a1-composite-key-shape・m6api-a1-readonly-collection-removed・m6-self-one-to-one・graph-save-row-below-itself・m7-fill-through-filled-key・m7-added-below-removed-not-a-change・m7-foreign-key-spelling・m7-deleted-row-stored-value・m7-release-order-over-tree・m7-failed-save-keeps-filled-key・m7-hook-edits-written-row・m7-base-type-hook-never-called・m7-own-trigger-taken-for-conflict・m7-cascade-delete-condition-rewritten・m7-remote-save-changed-while-waiting・m7-after-hook-navigation-undone、EF Core 7＝m6-held-back-own-connection・m6-own-write-excluded-blob・m7b-remote-hook-excluded-value・m6-fixup-consistent-graph・m6-update-takes-released-unique・m6-force-delete-alternate-key-changed・own-alternate-key-reference、生 SQL 9＝m7-cb1-oracle-bind-by-name・m7-cb4-oracle-colon-marker・m7-cb5-sqlserver-null-binary・m7-cb8-hidden-member・m7-cb9-sqlite-ulong-beyond-long・m7-sm1-sqlite-ulong-column・m7-sm2-sqlite-decimal-digits・m7-sm3-sqlserver-code-page-text・m7-sm9-duplicate-column。
  - 値の束縛の 10 項目（ha1・ha2・ha4・m6-json-collection・xb1・xt4・4xt2・4xt3・4xt4・4xt5）は値の束縛の生成の表（`GeneratedRuntime/TranslatorParityBindings`）に水準と指摘のセルの必ず含む行を足して結ぶ。指摘のセルの行は、述語の表の基底の `TranslatorParityRuntimeTestsBase.LedgerCells_FollowStatus`・`TranslatorParityEfCoreRuntimeTestsBase.LedgerCells_FollowStatus` が範囲の実装先で流し、`TranslatorParityBindingEvidence.CellProblems` が形の行と同じ規則で照合する（未修正はセルの割れが項目の Pending に当たる・修正済みは証拠が出る・セルが流れなければ赤。今の 10 項目はどれも修正済み。4xt2〜4xt5 の証拠は `vo-ordering-null-as-smallest`・`comparer-set-refused`・`equals-routed-as-comparison`・`boxed-element-type-respected`）。自己検査は `BranchAxisLedgerTests.BindingCellProblems_FollowStatus`。
  - SQL Server の QuickER 版のセル（xb1・xt4 の片方）と PostgreSQL の EF Core 版のセル（ha1・ha2）は実コンテナでだけ流れる（普段の CI の ubuntu のジョブ）。SQLite の QuickER 版（xt4）と EF Core 版（ha4）のセルはコンテナなしで流れる。
  - 修正済みの xt4 の証拠 `narrowing-cast-honoured` は、値の側の変換のセルでは C# との一致（と SQL Server で束縛した値が変換した値）、列の側の変換の行では変換を名指しした NotSupportedException を分岐に入った印とする。列の側の行は QuickER 版の既知の失敗の Accepted（`quicker-narrowing-column-cast`・docs の既知の割り切り）で受ける。

#### 領域の標準の軸と水準

台帳の項目は、領域の全部の軸に「交差させる（水準）」か「関係ない（理由）」を答える。答えの無い軸があれば赤。

- 軸（`StandardAxis`）は水準の一覧（`AxisLevel`＝Id・名前・照らす先）を持つ。照らす先（`LevelTarget`）は 3 種：生成の表の水準（`LevelTarget.Generated`＝台帳の部分の名前・因子・水準）・総当たりの生成器の形（`LevelTarget.Fuzz`＝生成器の部分の名前・形の Id。今は `SyncPlan/Fuzz` の必須の形）・決まった形の行（`LevelTarget.Row`＝札の対象の表の名前・行 Id）。照らす先を持たない水準は、作らない理由（`AxisLevel.NotCreated`＝`LevelReason` の Accepted か、後の区切りの名前つきの Pending）を持つ。照らす先と理由の両方を持つ水準・どちらも無い水準は赤。
- 交差させる答え（`AxisAnswer.Cross`）は、軸の**どの水準も入れる（`LevelInclusion`＝水準の Id）か入れない（`LevelExclusion`＝水準の Id と理由）のちょうど一方**にする。照らす先は水準の定義の側にあるので、項目は水準の Id を並べるだけで照らす先を引ける。入れない理由は Accepted（製品・DB・docs の事実で関係しない。作らない形の宣言があれば `生成器/Id` で名指しする）か Pending（後の区切りの名前が必須）。理由の空と曖昧（`FactorInventoryGuard.IsVagueReason`）は赤。
  - 入れる水準が 0 の交差は、入れない水準のどれかが Pending のときだけ許す（後の区切りで水準を作る形）。どれも Accepted なら、関係ない理由を書く。
  - 軸に水準を 1 つ足すと、その軸に交差させると答えた既存の全項目が、その水準を入れるか入れないかを答えるまで赤（遡りの仕組みの肝。自己検査の行 `BranchAxisLedgerChecksTests` の `new-level-forces-answer`）。
  - 関係ない答えは今のとおり軸ごとに理由 1 つで、水準を書くと赤。
- 範囲の軸（`LevelsFromTargets`＝値の束縛の実装先・同期の計画の方言の宣言・同期のエンジンの転送）は水準を書かず、領域の範囲の名前（`StandardAxisArea.Targets`）をそのまま水準にする。答えは `AxisAnswer.Range(軸, 宣言の点検…)` だけで書き、入れる・入れない水準と交差の相手を項目に書くと赤。結び済みの項目は結びの水準が出る方言・実装先が入れる水準で、`AbsentTargets` が入れない水準になる。答えだけの項目は照らす範囲が入れる水準で、`RangeExclusions` が入れない水準になる。
- 交差の相手（`AxisAnswer.Cross` の `with`）：生成の表の因子と水準を名指しすると、その軸の入れる水準を照らすとき組に足す（例：列の変更の種類の水準と `ReferencingFks=1`）。
- 方言の宣言の軸（`RequiresDeclarationCheck`）の交差には、水準の選び方の点検（`DeclarationCheck`＝直した分岐が読む方言の宣言 `型.メンバー`・真の方言と偽の方言で答えが変わる水準）を 1 つ以上書く。判定役（静的な規則・網の関係）がその宣言を読むか（`JudgeReads`）も書き、読むなら実 DB の行か宣言を読まない独立の写しの行（`Witness`）を名指しする（判定役が製品と同じ宣言で予言すると、水準を足しても DB なしの網は緑のまま残る）。名指しできる行は、実 DB の段を持つ期待の行・形の行の必ず含む行・独立の写しの行の一覧（`BranchAxisLedgerTests` の `WitnessTables`）。読むかどうかの正しさは機械で照合しない（レビューが判定役のコードを読む）。
  - 宣言の値が見ていない性質（例：SQL Server の計算列を主キーへ入れられるかは式の性質でも決まるのに、宣言 `ComputedColumnInPrimaryKey` は NULL 許容だけを見る）は、点検に後の区切りの Pending（`DeclarationCheck.Pendings`＝`LevelReason.Pending(区切り, 理由)`）を持たせて残す。範囲の軸の水準（方言）は範囲から外さない（`RangeExclusions` に書くとその方言を照らす範囲から外すことになる）。Pending でない理由・区切りの名前の無い Pending・理由の空と曖昧は赤。Pending の一覧には、水準の欄を宣言の `型.メンバー` にして並ぶ。

| 領域 | 範囲の名前 | 軸（水準の例） |
|---|---|---|
| 値の束縛（value-binding） | `RuntimeTarget` の名前 | 列の型・値のプール（Kind・端数・刻みの外・範囲の端・null の値）・値の数（単一・リスト・配列）・値の形（定数・捕捉・メソッドの呼び出し・ラムダ・縮める変換）・列の側の形（素の列・日付部品・型変換・値オブジェクト・列どうし）・比べ方・クエリの経路（LinqQuery・ExecuteDelete・ExecuteUpdate・SaveChanges）・条件の出どころ（簡易 DSL のエミッタ・手書きの LINQ）・書き手（生成・利用者の partial・比較器・StringComparison の引数）・否定と短絡・構成の既定・ドライバ・実装先（範囲の軸） |
| 同期の計画（sync-plan） | `DialectNames.All` | 方言の宣言（範囲の軸）・文の由来（選んだ・暗黙・再構築・外部キーの作り直しの定義の違い）・データ（行なし・一部が NULL の重複・孤児）・参照アクション・キーの種類（主キー・一意制約・rowid の別名・DESC・WITHOUT ROWID・名前の無い双子・計算列を含むキー）・列の変更の種類（型の種類・整数の幅・文字列の長さ・精度とスケール・NULL 許容・列の削除・生成列が読む列の削除・型の綴りだけ）・名前の範囲（同じ表・別の表・別のスキーマ・方言の名前の範囲・区切った名前）・向きと位置（親の側・子の側・キーの先頭・キーの真ん中） |
| 同期のエンジン（sync-engine） | `SyncModelTransport` の名前 | 文の組み立て方（リポジトリの行・グラフ保存・一括挿入・生 SQL・キーと blob を 1 つの文・Save フックの中）・操作の時点・途中の状態（未送信・写し待ちの blob・捨てた・保留・失敗した実行の後）・転送（範囲の軸）・ポリシーとモード・表の形・端末の DB のエンジンの外の物（同期しない表の参照・外部キーを検査できない無関係な表・同期する表に関わる表）・行の出どころ（降ろした・捨ててキーで読んだ・未送信） |
| SQLite の判定（sqlite-judgment） | sqlite | 物の種類・写せるか・名前の形（大文字小文字の双子・ASCII の外）・変更の種類・操作の時点・後ろに続く文（ATTACH・VACUUM INTO など）・キーの照合順序と種類・文ごとの表のオプション（STRICT・WITHOUT ROWID × 作り直し・列の追加・上の物） |
| EF Core（ef-core） | EF Core 版の `RuntimeTarget` の名前 | グラフ保存の手・文脈と接続の貸し出し・関係の形・実装先（範囲の軸） |
| OpenAPI（openapi） | Remote | スカラーの型・操作の種類 |
| EditModel（editmodel） | 領域の名前の定数 | 操作の並び・跨ぐもの |
| ナビゲーションの形（navigation） | `RuntimeTarget` の名前 | 関係の形・実装先（範囲の軸） |
| 生 SQL（raw-sql） | 生 SQL の口を持つ `RuntimeTarget` の名前（インメモリとリモートを除く 7 つ） | 口（エンティティ・射影・単一値・実行・Repository・保存のフック）・引数の使われ方（逆の順・2 回・現れない・一覧・空の一覧・名前のぶつかり）・引数の値（型ごとの null・バイト列の null・`ulong` の端）・型の形（隠した・上書きした）・結果の列の名前（同じ名前・大文字小文字だけ違う列）・列の値（`ulong`・`decimal`・コードページの文字列の範囲の内と外）・実装先（範囲の軸） |

- どの領域も項目を持つ（数と Id は上の「今の項目」）。項目を足すのは、その領域の修正の区切り。

- 水準の全部の一覧は宣言（`BranchAxisLedgerEntries.Areas`）が正本で、ここには写さない。

#### 入れる水準の照らし方

`BranchAxisLedgerTests.IncludedLevels_AreCreatedOnRange` が、入れる水準ごとに、軸の水準の照らす先と項目の側で足した照らす先（`LevelInclusion.ExtraTargets`）を、入れる水準を照らす範囲（結び済みは指摘のセルの範囲・答えだけは照らす範囲）で照らす。どの照らす先も範囲のどこかで作る・流すことを求める。

- 生成の表の水準：既定は「水準の 1 因子 × 範囲の方言・実装先」で、生成の表の `CreatesLevels` が作るかを照らす（緩い定義）。結びの全部の因子を組にする厳しい定義は、カバリング配列が保証しない組の「行が無いだけ」の偽の赤が多く（フェーズ 1 の比較で 22 件・どれも雑音）、採らなかった。交差の相手を名指しした答えは、相手の因子を全部置ける生成の表の照らす先だけで通る（総当たりの形・決まった形の行は相手を置けないので、相手のある答えの水準を通さない＝自己検査の行 `with-partner-fuzz-only`・`with-partner-row-only`）。4PE2 の形（MySQL では作るが Oracle のセルでは作らない）はこの照らし方で赤になる（ah-move-first の精度とスケールを入れる水準にすると赤）。
- 総当たりの形：形の Id が必須の形の一覧にあり、範囲の方言で必須（`FuzzShape.RequiredFor(方言, realDatabase: false)`）であること。
- 決まった形の行：行が札の対象の表にあり、範囲の方言・実装先を流すこと（行ごとの範囲は `BranchAxisLedgerTests` の `RowTables`。同期のモデルのシナリオは宣言した転送、同期のエンジンの 4 つの表は直結だけ）。
- 照らす先は出どころの名前で 2 つのアセンブリに分けて照らす。QuickER.Tests で照らす出どころは台帳の宣言 `BranchAxisLedgerEntries.QuickErTestsTargetTables`（今は EditModel の操作の列のエンジン `GeneratedRuntime/EditModelOps` と EditModel のシナリオの表 `EditModelScenarios`）で、ほかは Integration で照らす。EditModel の操作の列のエンジンは、網羅の計数の次元表に段 4（受け入れの後の戻しとその後の手）の因子 `Stage4` を足した台帳の照らす先の表（`EditModelOpDimensions.BuildLedgerTable`）で照らす（段 4 は判定役が受け入れの後の形から決めるので網羅の計数には入れず、軸の水準「戻しを跨ぐ」だけがこの因子を照らす）。照らし方は両方とも `BranchAxisLedgerChecks.LevelTargetProblems`（出どころは `LevelTargetSources`）の 1 つで、QuickER.Tests は `BranchAxisLedgerGuardTests.LevelTargets_InQuickErTests_AreCreatedOnRange`、Integration は `BranchAxisLedgerTests.IncludedLevels_AreCreatedOnRange` が呼ぶ。入れる水準の照らす先が両方の側にまたがると両方で赤、照らす先の無い入れる水準と生成の表の照らす先の無い答えの交差の相手は Integration だけが照らす。宣言にある名前が QuickER.Tests の出どころに無ければ QuickER.Tests で、Integration の出どころにもあれば Integration で赤（`BranchAxisLedgerTests.QuickErTestsTargetTables_AreNotIntegrationSources`）。自己検査は `BranchAxisLedgerChecksTests.LevelTargets_AreSplitBySourceBetweenAssemblies`。
- 照らす先の単位の引き換え：照らす先は軸の水準の単位で持つので、照合は「その水準をどこかが範囲で流す」までで、「この項目の分岐をその水準で通す」ことは照らさない（とくに決まった形の行は、軸の水準に結んだ行が 1 つあれば、交差するすべての項目がその行で通る）。結びのある項目の指摘のセルの水準は、項目の側の照らす先（結びの行）で照らす。
- 出力に Pending の一覧（`BranchAxisLedgerChecks.Pendings`＝軸の定義の作らない理由・項目の入れない水準・宣言の点検の Pending・答えだけの項目の照らす範囲に入れない名前の Pending）を毎回書く。後の修正の区切り（同期の計画・値の束縛と翻訳器・SQLite の判定・同期エンジン）の最初のフェーズで生成の表の水準になっているかを、効果測定の前に数える。
- 自己検査は `BranchAxisLedgerTests.LevelTargetProblems_NameEveryShape`（照らす先の種類ごとに、作る・作らない・無い・範囲で流さない・項目の側の照らす先・答えだけの照らす範囲・交差の相手・実 DB の行の名指しの形を並べた行）と `BranchAxisLedgerChecksTests`（`Structure_ReportsBrokenItems`・`Areas_ReportBrokenLevels`・`Pendings_ListDefinitionsAndAnswers`・`Pendings_ListRangeExclusionsOfAnswerOnlyItems`・`Pendings_ListDeclarationCheckPendings`・`AreaTarget_ForcesAnswerOnlyExclusion`。行 `crossing-level-unanswered`・`crossing-level-both`・`crossing-without-included-with-pending`・`crossing-without-included-accepted-only`・`declaration-reads-without-witness`・`declaration-pending-without-slice`・`declaration-pending-reason-empty`・`declaration-pending-accepted`・`answer-only-without-range`・`answer-only-range-exclusion-missing`・`range-axis-answer-on-bound-item` ほか）。

過去の修正 5 つを一覧に当てた結果（どの軸の答えが欠けて直し残しになったか。軸を水準で持つ前の振り返り）：

| 修正 | 直し残し | 欠けていた軸の答え | 一覧の過不足 |
|---|---|---|---|
| G1a（断られうる文の名指し） | PA1（Oracle の NULL の一意） | データ（一部が NULL の重複）× 方言の宣言（NULL を重複とみなすか） | 足りる |
| AH（前寄せ） | PE1（MySQL の文字列の長さだけの変更） | 方言の宣言（外し直しの方言）× 列の変更の種類 | **列の変更の種類が無かった** → 足した |
| EL（SET DEFAULT の警告） | PE3（暗黙の付け直し） | 文の由来（暗黙の付け直し）× 参照アクション | 足りる |
| D3（PostgreSQL の date のパラメータ） | HA1・HA2 | 値のプール（Kind）・値の数（リスト） | 足りる |
| CT（SQLite の整数と decimal の等値） | HA4 | 値の形（ラムダを含む式） | 足りる |

- 4 回目の直し残しの 7 件は、4PE2（精度とスケール）と 4XT2（値オブジェクトの列）が軸の問いの文にあったのに答えで選び落とした形、4PB2 は名前の範囲の軸が無かった形。前の 2 つは水準として起こし（ah-move-first の精度とスケールは Pending）、名前の範囲は軸を新設した。

#### 修正の受け入れの手順

1. 直し残しの指摘を台帳に予定の項目として載せる（全軸に答え、交差させる軸はどの水準も入れるか入れないかを答える）。低の指摘と、結ぶ表の無い指摘は答えだけの項目で載せる。
2. 区切りの最初のフェーズで、生成の表に入力の水準を足して結ぶ（結び済み・未修正。生成の表に足した水準と必ず含む行は札を持つ）。答えの Pending が名指す区切りなら、その水準も生成の表に足す。遡りの確かめ：水準を足すと指摘のセルの行が赤になり、同じセルの再現でない行も赤になる。赤は網の既知の失敗の一覧の Pending（指摘の名前＝項目の Id・直す区切り＝項目の直す区切り）で受けて緑にする。
3. 直して修正済みにする（指摘のセルの行で証拠が出る）。
- 指示書には指摘ごとに台帳の項目の Id を書く（札の外の表・単発の Fact で受けるときも、答えだけの項目を名指しする）。
- 残る道（この仕組みで塞がないもの）：
  - 軸の水準の一覧そのものが足りない形（水準が一覧に無ければ、答えでも照合でも見えない）。効果測定の指摘ごとの「足りなかった軸の水準」の欄と、効果測定のたびに 1 領域ずつ台帳の外の過去の修正を標準の軸に当てる棚卸しで一覧を育てる。
  - 札の外の表（簡易 DSL の総当たりの単位・`QueryConditionCSharpEmitterTests`・`CodegenCaseTests`）と単発の Fact での受け入れ。指示書の台帳の Id の欄とレビューの点検で受ける。
  - 判定役が読む宣言（`JudgeReads`）の正しさ。レビューが判定役のコードを読んで確かめる。
  - 照らす先の単位の引き換え（「入れる水準の照らし方」）。
  - 台帳に領域の無い候補（MCP のツールの入口）。答えだけの項目は領域の全部の軸に答える形なので、領域なしには作れない。受け入れは札の外の行（実装先どうしの一致の決まった形・SQL Server の系統のケース・`DiagramEdit/Tools`）で受け、指示書とレビューで考えた隣の場合（軸の組）を残す。領域と標準の軸を足すのは、その領域の直し残しが続いたときの区切り。
- 次の効果測定の目標：台帳に載せた項目の隣の枝の中以上が 1 件以下、2 領域（値の束縛・同期の計画）の直し残しの中以上が 4 回目の 7 件から減ること。
- ガード：両アセンブリの `RowBaselineDriftTests`・QuickER.Tests の `BranchAxisLedgerGuardTests`・Integration の `BranchAxisLedgerTests`・能力の組の網の決定的な行の照合（`SyncPlanBranchEvidence.NetProblems`）。自己検査は `ScenarioRowBaselineTests`（札の無い新しい行・壊れた札・新しい行のレビューの指摘・対照の札の照らす行・写しに無い表を名指しし、書き直しが Id も表も足さないことを確かめる）と `BranchAxisLedgerChecksTests`（壊した項目・壊した軸の水準・架空の判定役・地図に無い生成の表を名指しし、整った台帳を通す）と `BranchAxisLedgerTests.LevelTargetProblems_NameEveryShape`。mutation 実証済み（札なしの行・種別なし・行の削除と書き直し・表の項目の削除と書き直し・必ず含む行の削除・製品の前寄せの除去・状態と判定役の 4 通り・水準が出ない方言・根拠・軸の答え・水準の答え漏れと二重・入れない理由の空と区切りなし・照らす先の作らない形と無い形・軸への水準の追加・判定役の読む宣言の名指しなしと実 DB でない行・答えだけの照らす範囲の欠け・新しい行のレビューの指摘・対照の札の照らす行の欠けと架空の行）。

#### 後から足した軸の未点検と台帳より前の候補

- 軸を後から足すと、既存の項目は答えが無くて赤になる。後から足した軸は答える区切りの名前（`StandardAxis.UncheckedIn`）を持ち、答えの無い（項目, 軸）を未点検として許す。許すのは、減るだけの写し `scope-baseline.json` の種類 unchecked の行（`unchecked/{項目}/{軸}`・理由を持たないので指紋なし）にあるものだけ。新しい項目は写しに行を足せないので、足した軸にも答える。既存の項目が答えると写しの行が当たらなくなって赤になり、書き直しで落とす。
  - 答えの無い組を集めるのは `BranchAxisLedgerChecks.UncheckedAnswers` の 1 か所で、Pending の一覧（水準の欄は「未点検」・区切りは `UncheckedIn`）と写しの行が共有する。`UncheckedIn` が空白の軸は赤（答えの無い項目も赤）。
  - 未点検の行は写しを最初に作るときだけ足した（テストの出力の「写しに無い主張: unchecked …」の行をまとめ、書き直しの手順で書式を正規化）。以後は書き直しも手でも足さない。
  - 今の未点検の軸は、値の束縛の書き手・否定と短絡・構成の既定・ドライバ、同期の計画の向きと位置、同期のエンジンの行の出どころ、SQLite の判定の文ごとの表のオプション（答える区切りは宣言の `UncheckedIn`）。
  - 値の束縛のドライバの軸が問うのは、直した分岐が読むドライバの性質（パラメータの型の推定・接続のイベントなど）。実装先の軸（範囲の軸）の答えはこの軸の答えにならない（実装先を全部入れても、ドライバの性質の水準を 1 つも照らさない）。答える区切りは、直した分岐が読むドライバの性質を水準として選ぶ。
- 台帳より前の修正の隣の枝は、候補（`BranchAxisLedgerCandidates.All`・`BranchAxisCandidate`＝Id・コミット・領域・隣の枝の文・きっかけの指摘）に覚える。候補は標準の軸に答えず、照らす先も持たない。修正の区切りが台帳の項目にしたら候補を消す。
  - 置き場所は Integration の直下の `BranchAxisLedgerCandidates.cs`（純粋なデータ）。台帳の宣言と同じく QuickER.Tests へ逆向きにリンクし、CLAUDE.md の照合の行 Id の本文から名前で外す（`BranchAxisLedgerChecks.IsDeclarationFileName`）。
  - 照合は `BranchAxisLedgerChecks.CandidateProblems`：Id の形と重複・コミットの形（16 進 7〜40 桁）・領域の実在・隣の枝の文の空と曖昧・きっかけの指摘の空・同じ指摘が項目にもあること（項目の指摘の文に候補の指摘の文字列が序数で現れる）。
- ガード：`BranchAxisLedgerGuardTests.Candidates_AreWellFormed`（出力に候補の一覧を書く）・`RowBaselineDriftTests.ScopeBaselineDrift_ListsOnlyUnscopedClaims`・両アセンブリの `Ledger_IsWellFormed`（未点検を許す軸の答えの無さ）。自己検査は `BranchAxisLedgerChecksTests.UncheckedAxis_ToleratesMissingAnswersOnlyThroughBaseline`（未点検を許す軸だけが答えの無さを許し、許さない軸と区切りが空白の軸は赤・Pending の一覧と写しの行に並べ・写しに無い行は赤で書き直しが足さず・答えた後に残った行は赤で書き直しが落とす）・`BranchAxisLedgerChecksTests.Candidates_ReportBrokenCandidates`（行 `candidate-valid`・`candidate-bad-id`・`candidate-duplicate`・`candidate-bad-commit`・`candidate-unknown-area`・`candidate-vague-branch`・`candidate-empty-finding`・`candidate-overlaps-item`）。

#### 根拠の範囲

「関係ない」「入れない」「作らない」の否定の主張は、確かめた範囲（`EvidenceScope`）を箱の並びで書く。型は `Engines/EvidenceScope.cs`。

- 範囲の全体（`ScopeUniverse`）は台帳の領域ごとに 1 つ（`StandardAxisArea.Universe`）。次元（`ScopeDimension`）ごとに値を全部列挙し、「全部」を表す値を持たない。成り立たない組（`ScopeImpossible`）は箱と理由で書く。今の全体は `BranchAxisLedgerEntries` の 8 つ（値の束縛＝実装先 × 書き手 × 構成・同期の計画＝方言 × 型の系統 × 位置・同期のエンジン＝転送 × 行の出どころ・SQLite の判定＝接続 × 文・EF Core＝EF Core 版の実装先 × 構成・OpenAPI＝説明書 × サーバーの裏・EditModel＝組み立て × 呼び出し手・ナビゲーションの形＝実装先 × 操作）。
  - 値の束縛の構成は 4 つ（製品の既定・EF Core の版の既定・EF Core のプロバイダのオプション・ADO のドライバの接続のオプション）。成り立たない組は QuickER 版（ADO）・インメモリ × EF Core の構成 2 つと、インメモリ × ドライバの接続のオプションだけで、リモートはサーバーが QuickER 版・EF Core 版のどちらでもあるので全部の構成が成り立つ。
  - 次元は、値の正本（`ScopeDimension.Canonical`＝製品の列挙・名前の一覧の名前）と、正本を持たない理由（`ScopeDimension.NoCanonicalReason`）のちょうど一方を持つ（形は `EvidenceScopes.UniverseProblems`）。正本を持つ次元（実装先＝`RuntimeTarget`〔EF Core の領域は EF Core 版の実装先だけ＝`RuntimeTarget.EfCore`〕・転送＝`SyncModelTransport`・方言＝`DialectNames.All`）は、Integration の `BranchAxisLedgerTests.ScopeUniverses_MatchProductNames` が正本と同じ集合であることと、知っている正本がどれも名指されることを照らす（正本に値を足して全体を書き忘れると、新しい値を確かめていない主張が全体を覆うとして通るため）。
- 範囲は、確かめた箱（`Checked`）と覆わない箱（`Gaps`＝`ScopeGap`）を持つ。箱（`ScopeBox`）はどの次元の値も列挙する（次元を省くと赤）。照合は、範囲の全体の成り立つ点を全部数える総当たり（`EvidenceScopes.ScopeProblems`）：成り立つ点は確かめた箱か覆わない箱のどちらかちょうど一方にあり、成り立たない点を箱に含めない。
  - 覆わない箱の理由は Pending だけ（後の区切りで確かめる）。関係ない答え（`AxisAnswer.Irrelevant`）と Accepted の理由は覆わない箱を持てない。部分だけ関係ない答え（`AxisAnswer.IrrelevantWithin`）は覆わない箱を 1 つ以上持つ。交差させる答えは範囲を持たない。
  - 範囲を書ける主張：関係ない答え・入れない水準の理由・照らす範囲に入れない名前の理由・軸の水準の作らない理由（`LevelReason.Within`）・作らない形（`NotGeneratedShape.Within`。宣言が領域を持つときだけ）。
  - 覆わない箱は Pending の一覧（`BranchAxisLedgerChecks.Pendings`）に、水準の欄を「範囲 箱」にして並ぶ。
- 範囲を書いていない主張は、減るだけの写し `tests/QuickER.Tests/scope-baseline.json`（eol=lf）にだけ置ける。行は種類（irrelevant・excluded・range・level-def・not-generated・unchecked）ごとに `Id#指紋`（指紋は理由の SHA-256 の先頭 8 桁。unchecked は理由を持たないので Id だけ＝「後から足した軸の未点検と台帳より前の候補」）。照合は両方向に厳しい：写しに無い範囲の無い主張（新しい主張・理由を書き直した主張）は赤、写しの行に当たる主張が無ければ赤。
  - 書き直し（`QUICKER_REGEN_FIXTURES`）は今も当たる行だけを残して書き、行を足さない。写しのファイルが無ければ書かない（範囲の無い主張の全部をテストの出力に `写しに無い主張: 種類 Id#指紋` の形で書く）。
  - 修正の区切りの使い方：主張に範囲を書くと写しの行が当たらなくなって赤になるので、書き直しで落とす。落とした行の数を報告に書く。既存の主張の理由を書き直すときも範囲を書く（指紋が変わり、写しに戻せない）。
- ガード：`BranchAxisLedgerGuardTests.EvidenceScopes_AreWellFormed`（台帳と作らない形の宣言の範囲の全部）・`RowBaselineDriftTests.ScopeBaselineDrift_ListsOnlyUnscopedClaims`。自己検査は `BranchAxisLedgerChecksTests.EvidenceScopes_ReportBrokenClaims`（行 `scope-irrelevant-value-removed`・`scope-dimension-omitted`・`scope-impossible-point`・`scope-irrelevant-with-gap`・`scope-within-without-gap`・`scope-gap-accepted`・`scope-overlap`・`scope-crossing-answer`・`universe-missing`・`universe-dimension-canonical-and-reason`・`universe-dimension-neither`・`universe-dimension-vague-reason`・`shape-accepted-with-gap` ほか）・`BranchAxisLedgerChecksTests.ScopeBaseline_ChecksBothWaysAndNeverAdds`・`BranchAxisLedgerChecksTests.Pendings_ListScopeGaps`・`NotGeneratedTests`（行 `missing-area`・`area-and-no-area-reason`・`vague-no-area-reason`・`scope-without-area`・`valid-area`）。

#### テストが書く既知の乖離と保守側の名指し

台帳と作らない形の宣言の外（テストのコメント・XmlDoc・文字列）に書く否定の主張も名指しする。製品の誤りを「既知の乖離」と書いて SQL の文で固定すると、修正の区切りがそれを正しい振る舞いと読んで見落とす（6 回目の効果測定の 6XTA1）。「保守側」は判断によって向きが逆になる（同じ「断られるとみなす」が、前寄せでは文を先頭へ移す側、除外では項目を外す側に倒れる）ので、どの判断の保守側かを書かないと読み違える（6PE1）。規則は `SourceRules.Claims.cs`。

- 既知の乖離（`rule:known-divergence-named`）：「既知の乖離」「既知の割り切り」「既知の制限」（英語は known divergence・known limitation を大文字小文字を無視して）と書く塊は、同じ塊に正しい名指しを 1 つ以上持つ。
  - 塊は、続いたコメントの行（空の行で切る・1 つのドキュメントコメント）か 1 つの文字列（`+` の連結と括弧と補間の文字の部分をつないだもの）。`<c>`・バッククォートは外して読む。条件コンパイルのどの分岐も読む。
  - docs の名指し：`docs/{ファイル}.md「見出し」`。見出しがファイルにちょうど 1 つあり、その節（下の段の見出しを含む）が既知の乖離の見出しか、`**既知の割り切り**`・`**Known limitation` の段落を持つ。「既知の制限」のように同じ見出しが何度も出る節は、上の段の見出しを名指す。
  - 台帳の名指し：`ledger:{項目}/{軸}/{水準}`（入れない水準）か `ledger:{項目}/range/{名前}`（照らす範囲に入れない名前）で、理由が Accepted のもの。Pending は直す予定の誤りなので名指しにならない（作らない形の宣言の Pending に書く）。
  - 製品の誤りは既知の乖離と書かない：作らない形の宣言の Pending（直す区切りつき）に書き、誤りの形を固定する表明は置かない。
- 保守側（`rule:conservative-side-names-decision`）：「保守側」は必ず「保守側（判断）」の形にし、判断の語は正本の一覧 `SourceRules.ConservativeDecisions`（前寄せ・除外・警告・名指し・取込・断り・外し直し）から書く（2 つ以上は `・` で並べる）。語を足すときは一覧に足す。
- 範囲：tests/ の C#（生成物・規則と自己検査のファイルを除く）。台帳の宣言と作らない形の宣言のファイルは外す（理由の文の指紋が減るだけの写しに載り、書き換えると写しを失う。宣言の否定の主張は「根拠の範囲」の照合が受ける）。今の既知の一覧は 3 件（実 DB の型の表が docs の見出しを英語と日本語の引数で名指す形の 2 件と、行の説明が src の CLAUDE.md の節を名指し、その見出しそのものが語である 1 件）。
- ガード：`SourceRuleTests`（`rule:known-divergence-named`・`rule:conservative-side-names-decision`。空振りの検知は候補の数の下限）。自己検査は `SourceRuleTests` の行 `known-divergence-named-forms`・`known-divergence-named-inactive-branch`・`conservative-side-names-decision-forms`・`conservative-side-names-decision-inactive-branch`。
