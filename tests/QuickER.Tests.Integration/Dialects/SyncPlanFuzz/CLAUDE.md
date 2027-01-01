# SyncPlanFuzz（同期計画の総当たりと期待の行）

`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/` のテストのエンジンの規則。
実 DB の総当たり（`SyncPlanFuzzTestsBase`）に、DB を使わない網と決定的な行を足し、同じランナー（`SyncPlanFuzzRunner`）と既知の失敗の一覧（`SyncPlanFuzzKnownFailures`）で照合する。
エンジンの共通の枠組み（種・既知の失敗・網羅の計数・次元表・登録簿・夜間の目印）は `tests/QuickER.Tests/TestSupport/CLAUDE.md`「エンジンの核（Engines/）」を参照する。
同期計画の製品の規則（`SyncPlanner`・`SchemaDiffService`）は `src/QuickER.Provider/CLAUDE.md`「差分と同期」と、同期の総当たりの節 `src/QuickER.Provider/CLAUDE.md`「同期の総当たりと期待の行」を参照する。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- 静的な規則を足す・直す：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.static-rules.md`
- 生成器に形・水準・乱数の列を足す：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.generator.md` → 網羅の行は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`、網羅しない組の照合と形の種の選び直しは `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`
- 能力の組の網と関係・実 DB の突き合わせ・決定的な行・網羅の行を直す：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`
- 途中で断られた同期が制約・値を失う形（規則 L1〜L3・行列・文だけを流す行）と、止まった後の「今は無い制約」の一覧の照合（関係 N5）と、流す前の知らせの照合（関係 N8）を直す：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`
- 不具合の受け入れの期待の行を足す・形の行と来歴の行・実 DB の段・表明・照合・普段の種の数を直す：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`
- 同期計画の製品の規則：`src/QuickER.Provider/CLAUDE.md` の「読む順」

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### 静的な規則
- **同期計画の総当たりは、実 DB の総当たりに静的な規則（R1〜R15・前寄せの M1・M2）と警告の正しさの規則 W1・W2 などを足し、同じランナーと既知の失敗の一覧で照合する**：実 DB が断る形を予言できない規則や、網羅の行を夜間だけに回すと、普段の実行で偽の欠け・見逃しが出る。W1 が無いと、偽の警告が予言された失敗として合格する。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.static-rules.md`「静的な規則」・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「網羅の行」

### 能力の組の網
- **能力の組の網は、計画が外した項目を最初から選ばずに計画を作り直しても、新しく外れる項目が無く同期スクリプトが同じこと（関係 N3＝除外の不動点）を表明する。除外の連鎖の形は生成器の 9 本目の乱数の列が組み、起きた形を網で必須にする**：外すと、除外を周の外へ出す退行のうち、静的な規則が判定しない SQLite の形が、種からは赤にならない（期待の行とソースの規則だけが残る）。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「能力の組の網」・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.generator.md`「生成器と方言の宣言」
- **計画が「必ず断られる」と名指しした変更は、テストの側の事実で断られる変更と両方向に一致し（静的な規則 W9）、添えた「一緒に選べば通る変更」は選んで計画し直すと通る（関係 N7）**：片方向だけだと、止まる変更の知らせ漏れか、通る変更を止まると偽る退行が緑のまま残る。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.static-rules.md`「静的な規則」・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「能力の組の網」
- **差分が初めから選ぶ追加に、DB が必ず断る変更が入らないこと（関係 N6）を、計画・警告・製品の宣言を読まずに、DB の事実だけから判定する**：製品の答えで判定すると、断られる追加を受けるとみなす誤りが網にも入り、何も触らずに流した同期が必ず止まる形が緑のまま残る。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「能力の組の網」
- **同期計画のテストが読むセクションと差分の項目の形（`plan.Sections`）は、計画の文の並びから導くテスト側の写し（`SyncPlanSections`）で、文を落とさない**：写しが文を落とすか取り違えると、期待の行・静的な規則が計画の一部を見ないまま緑になる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「能力の組の網」

### 同期の消失
- **外してから付け直すまでの間に「通る」と言い切れない文があれば、計画がその制約を名指しする（規則 L1）。文ごとの答えは理由の名前を持ち、組の全部に文だけを流す行が在る。「必ず断られる」で走査を打ち切るのは、実 DB で断られたと記録した組だけ**：読みだけの見立てを「通る」や打ち切りに使うと、途中で断られた同期で消えたまま残る制約を見逃す。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「規則 L1〜L3」・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「文ごとの答えの一覧（SyncPassingStatements）」
- **文だけを流す行は、計画が作らない文（製品が計画から外す変更）の答えも確かめ、実 DB の答えは記録と照合する。型の綴りは、列の変更・列の追加・表の作成の 3 つの文で書く**：計画の側だけを見ると、範囲の外から参照されるキーの削除の答えが誤っても赤にならず、1 つの文だけで綴りを見ると、ほかの文の見落としが残る。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「文だけを流す行（SyncStatementRows）」・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「行列の組を実 DB で同期する段（SyncLossReplay）」・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「行列と型の綴りの総当たり」
- **どの計画も、文の切れ目の全部で止めてみて、製品の「今は無い制約」の一覧を、前後の状態の差から独立に作った一覧と照合する（関係 N5）。止まった DB と期待する一覧は、製品の位置の状態と文の由来を使わずに作る**：製品と同じ材料で作ると、製品の当て方の誤りが期待にも入り、外れたままの制約の漏れが緑のまま残る。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「途中で止まった同期の一覧（関係 N5）」
- **流す前の知らせが名指しする制約は、どの位置で止まっても「今は無い」になりうる制約とちょうど同じ（関係 N8）。知らせるべき制約は、製品の一覧も断られる理由も読まずに、計画の文を最後まで当てて集める**：製品の一覧で数えると、知らない理由で止まる同期が外したままにする制約の漏れが緑のまま残り、漏れだけを見ると、無くならない制約まで知らせて読まれなくなる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「流す前の知らせ（関係 N8）」
- **途中で止まった同期は、MySQL・Oracle の実 DB でも止めて画面と同じ順で戻し、保存した戻す SQL は、4 方言の道具で docs に書いた流し方のまま、途中で止まった DB と最後まで流れた DB へ流す**：網は SQL を流さないので、戻す SQL を DB が断る形や、道具の決まり（断られた文の後の止まり方・置換変数・文字コード）で戻らない形が緑のまま残る。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「実 DB で止めて戻す段（SyncFailureReplay）」・`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「戻す SQL を道具で流す段」

### 実 DB の突き合わせ
- **実 DB の総当たりも静的な規則を計画に当て、失敗を予言したのにコミットしたら違反にする。予言して断られた・予言せずに断られたは注に記録する**：予言したのにコミットするのは、規則か計画の読み方の誤り。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「実 DB の突き合わせ」

### 決定的な行
- **決定的な行（`SyncPlanScenarios.Table`）は種の前に流し、単独の種では流さない。合格側の `pass-` の行は網と実 DB の両方で「規則が失敗を予言し、違反が 0」を表明する**：合格側の行は、指摘を持たず製品が警告して止まる形。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「決定的な行」

### 形の行
- **形の行（`SyncPlanShapeRows`）は網と夜間の実 DB が全行を流し、普段の実 DB は、方言ごとにその方言が作る行から選んだ 2 因子の網羅に要る行と必ず含む行（指摘の形の完全な行）を流す。名前で引く一意制約の操作は、その名前が無ければ同じ列集合の名前の無い一意制約を引く**：全方言で 1 つの部分を選ぶと、方言が作らない行の分だけその方言の組が普段の実行から抜ける。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「形の行」

### 生成器と方言の宣言
- **生成器は方言の宣言で DB が断る形を避けて目標の図を宣言に照らして自己検査し、後から足す水準は本流と別の乱数の列で決定的な式の種から引く（`HashCode.Combine` は使わない）**：本流の引き方・回数を変えると既存の種のケースが変わり、`HashCode.Combine` はプロセスごとに値が変わる。既存の行で断られる文は `DataFailures` に宣言し、表明 1 は宣言した文そのものの失敗だけを外す。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.generator.md`「生成器と方言の宣言」

### キーの照合
- **外部キーの列ペアは、並びでなく対応の集合（「親の列>子の列」の組を並べ替えたもの）で比べる**：製品の差分は並びを見ずに比べ、参照先のキーの並びを要する方言は付け直しをキーの並びにする。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「キーの照合」

### 来歴の行
- **来歴の行（`SyncPlanHistoryRows`・PostgreSQL）は現実にあり得る状態だけを作り（DB の外部キーは 1 本で 2 本目は後で図に足す・名前の無い外部キーは名付けて DB を作り目標の図では名前を外す）、差分が来歴どおりで（図を変えない行は差分なし・2 本目の行は外部キーの追加だけ）、網では規則が失敗を予言せず、実 PG では既定の同期がコミットして取り込み直した差分が空になることを見る**：合格側の `pass-` の行とは期待が逆。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「来歴の行」

### 網羅の行
- **網羅の行（`SyncPlanCoverageRows`・Id は `coverage-` で始める）は種の前に流し、単独の種では流さず、選び方を本物の 5 通りの意味のまま強制する。網羅の計数には網羅の行を数え、決定的な行（静的な規則の合格側・形の行・来歴の行）は数えない**：決定的な行は選び方を行の述語で決める回帰の網で、網羅の行は変更の種類と差分の選び方の組を実際に流すための行。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.nets.md`「網羅の行」

### 期待の行と実 DB の段
- **同期の差分と計画の期待は期待の行 `SyncPlanExpectationRows` に置き、実 DB の段は汎用の表明 1〜5 で流す（既知の失敗の一覧は通さない）**：計画が警告しない失敗は `ExpectsUnwarnedFailure(理由)` の行でだけ受ける。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「期待の行と実 DB の段」

### 行の構成と網での照合
- **新しく足す期待の行（減るだけの写しに無い行）は札を持ち、実方言を 1 つでも持つなら全実方言に流す（網の能力の鍵と、実 DB の段を持てば実 DB の段の方言の両方）。外す方言は札の `Except(方言, 理由)` に書く。網では差分と計画の期待を面ごとに照合する**。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「行の構成と網での照合」

### 実 DB の段
- **実 DB の段を持つ行（`.OnRealDatabase(…)`）は、DB 側の図を作る → 取込 → 差分 → 選び方 → 計画 → 実行 → 取り込み直しの順に流し、総当たりと同じランナーの汎用の表明 1〜5（1b・1c・5b・5c・5d を含む）で照合する。目標の図は既定で別の Guid 空間**：失敗を計画の警告が予告したか、失敗で消えてよい制約だけが消えたか、選んだ項目が消えて選ばなかった項目が残るかなどを見る。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「実 DB の段」

### DB の前提の作り方
- **DB の前提は役割の決まった欄で作る（取込の前は `Prepare`、`RealOnly` を含む `LiveSql` は網で流さない、取込の後のデータの投入は `Setup`、実行器の検査を通さない文は `RawSetup`）。網の図と実 DB の計算列をそろえる行は、`Setup` で DDL が普通の列で作った表を生の SQL で作り直す**：そろえることで、網でも計算列のある表の計画を照らせる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「DB の前提の作り方」

### 計画が警告しない失敗
- **計画が警告しない失敗は `ExpectsUnwarnedFailure(理由)` の行でだけ受け、理由は「データの都合：」か「モデルの外の物：」で始め、`Outcome` の `failed:` と `Unchanged()` も書く。汎用の表明 1 を外すのはこの行だけで、表明 1b は外さない**：データの都合は、計画が列の値を見ないことによる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「計画が警告しない失敗」

### 行の書き方の照合
- **期待の行は、表を作るときに `RealStageProblems` が書き方を照合し（実 DB の段の期待の欠け・`Live` と `LiveSql` のちょうど一方でない・宣言していない探針など）、方言ごとの行の数の下限も実 DB の Fact が照合する**。DDL の注記の確認は `*DdlNoteTests` にある。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「行の書き方の照合」

### 総当たりの表明と運用
- **失敗後に制約が消えていないことは規則 1〜5 で強く表明し、1 種の例外は記録して次の種へ進む**：例外でテストごと止まると前の種の違反が隠れる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「総当たりの表明と運用」

### 表明 1b の規則
- **同期が失敗して消えてよい制約は、削除を選んだもの・実際に消えた表と列のものだけで、作り直しと主キーの変更は旧か新の形で残る（主キーが置き換えると警告で名指しした一意制約は、同じ列集合の主キーが残ればよい）。ほかの例外は、参照先のキーを選んだ変更が無くす外部キー自身と、計画が前後で外すと警告して名指しした制約の消失だけ**：名指しの無い制約・別の表の主キーの消失は違反のまま。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「表明 1b の規則」

### 照合のまとめ方
- **同期計画の総当たりの普段の種の数は 5 方言とも門（50）以上にし、必須の形の表明と網羅しない組の照合をどの方言でも普段の CI で行う。普段の種に出ない実 DB の必須の形は形の種（派生の `ShapeSeeds`）で決定的に出す**：普段の数が門を下回ると、方言の DDL・取込で形や変更の種類が消えても実 DB の段が黙って空振りする。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「照合のまとめ方」

### 1 種の例外
- **1 種の処理（生成器・ランナー）の予期しない例外は、その種の失敗（`seed threw:`）として記録して次の種へ進み、取り消しは止める**：例外でテストごと止まると、それより前の種の違反が報告されずに隠れる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.rows.md`「1 種の例外」
