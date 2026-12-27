# TestSupport（tests/QuickER.Tests/TestSupport）

テストの土台（エンジンの共通の枠組み・共有の部品・横断のガード）の規則を置く。
`QuickER.Tests` と `QuickER.Tests.Integration` の両方が使う部品は、WPF に依存しないものだけを Compile のリンクで共有する。
共有の向きは、生成フィクスチャと同じく QuickER.Tests の実体を Integration がリンクする向き。逆向き（Integration の実体を QuickER.Tests がリンクする）は、生成器の作らない形の宣言だけ（「作らない形の宣言」）。
同期計画の総当たりの規則（表明 1b・1 種の例外の記録など）は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「総当たりの表明と運用」を、名前の総当たり（NameFuzz）は `src/QuickER.Model/CLAUDE.md`「名前の総当たり」を参照する。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。
どのテストを書くときにも当たる規則は `tests/CLAUDE.md` にある。

## 読む順（作業 → 読むファイル）

- エンジンを足す・種や既知の失敗の一覧を直す：`tests/QuickER.Tests/TestSupport/CLAUDE.engines.md` → `tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`
- 次元表・網羅しない組・値のプール・作らない形の宣言を直す：`tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`
- 不具合・指摘の受け入れの行を足す・札や台帳を直す：`tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`
- 台帳の「関係ない」「入れない」に答える：`tests/QuickER.Tests/TestSupport/CLAUDE.ledger-evidence.md`
- テストのコメント・台帳に「作らない」「既知の乖離」「保守側」を書く：`tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`
- GUI のテストを書く・直す（フォーカス・キー・マウスの入力・ウィンドウ）：`tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`
- 外部変更の監視・アクティブ化の合図・エンジンの破棄を待つテストを書く：`tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`
- 簡易 DSL の総当たりを直す：`tests/QuickER.Tests/TestSupport/CLAUDE.dsl-fuzz.md`
- テストの一時フォルダ・保存先の差し替え・生成コードのコンパイル・2 つのツールホスト・DbContext・SQLite や Oracle の DB を使う・SQL Server のデータベースを作る：`tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`
- ソースの規則・照合の表・文言の表に行を足す・影響の地図を書き直す：`tests/QuickER.Tests/TestSupport/CLAUDE.source-guards.md`
- 文字列を書き出す src を直す（カルチャ）：`tests/QuickER.Tests/TestSupport/CLAUDE.source-guards.md`
- ワークフローのテストの手順・夜間の種の数や時間を直す：`tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md`
- 変異テストの設定・起動スクリプトを直す・要約を読む：`tests/QuickER.Tests/TestSupport/CLAUDE.mutation-testing.md` → 範囲と時間は `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-scopes.md`・流すテストの絞り込みと、要約の Survived のうち static の変異を持つ範囲の読み方（手で当てて確かめてから空きと数える）は `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-filters.md`

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### エンジンの核（Engines/）
- **エンジンの共通の枠組みは `TestSupport/Engines/` の 7 部品を通す。BCL と xUnit だけに依存する**：WPF に依存すると Compile リンクする Integration のビルドが止まる。既存の 7 エンジンは載せ替え済みで、変数名・既定の種の数・開始番号は不変。→ `tests/QuickER.Tests/TestSupport/CLAUDE.engines.md`「エンジンの核（Engines/）」「既存エンジンの載せ替え」

### 既存エンジンの載せ替え
- **実装先の一致の受け入れた手の差（`AcceptedDeviations`）は（実装先・手の種類）で宣言し、その手は生成器が列の末尾にだけ置く**：宣言を全実装先へ広げると、EF Core・リモートの比較まで黙って打ち切られる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.engines.md`「既存エンジンの載せ替え」

### 種の指紋
- **種の指紋の要約は機械のカルチャ・時差に依らない（`SeedSummary.UnderInvariantCulture`）**：日本語・日本時間で作った記録が英語・UTC の CI で食い違う。→ `tests/QuickER.Tests/TestSupport/CLAUDE.engines.md`「種の指紋」

### 値のプール（ValuePools/）
- **エンジンの部分・表を足したら `ValuePoolUseDeclarations` に 1 行足し、水準を足して端が観測されるようになったら受けない行から外す**：宣言の無い部分・表と、受けないと宣言したのに観測された端は赤になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`「値のプール（ValuePools/）」

### 次元表と網羅
- **エンジンは次元表（`DimensionTable`）と網羅の計数（`CoverageCounter`）、登録簿、因子の棚卸し、行列の軸で「何をどの水準まで流すか」を宣言する**：一覧の組が出るようになったら一覧から消す。種の指紋が変わったら指紋と一緒に一覧も書き直す。`isValid` には原理的に起こり得ない組だけを書く。→ `tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`「次元表と網羅」

### 作らない形の宣言
- **作らない形の宣言のファイルは Engines の型と BCL だけを参照する純粋なデータにし、形ごとに受け持つ守りを名指しする（どこでも見ていない形は `NotGenerated.Unguarded`）**：Integration の型を参照すると、逆向きにリンクする QuickER.Tests のビルドが止まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`「作らない形の宣言」

### 分岐の軸の台帳と新しい行の札
- **直し残しは「行 1 本」でなく、生成の表の入力の水準と、領域の標準の軸への水準つきの答えで受ける（低の指摘と、結ぶ表の無い指摘は答えだけの項目）**：行 1 本だと隣の方言・値の形・入口の枝が残る。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「分岐の軸の台帳と新しい行の札」

### 新しい行の札と減るだけの写し
- **写しに無い行の札にレビューの指摘（`ReviewFinding`）は使えず、指摘の受け入れは台帳の項目を名指しする。表を一覧に足すときは写しの JSON に今の Id の全部を手で足す**：書き直しは Id も表も足さないので、足し忘れた表は赤のまま残る。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「新しい行の札と減るだけの写し」

### 分岐の軸の台帳
- **修正済み（`BoundFixed`）にできるのは結びと判定役のある項目だけで、結び済み・未修正の指摘のセルは既知の失敗の Pending に当たる違反を持つ**：違反なしで流れたら、直ったのに状態を切り替えていない印として赤になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「分岐の軸の台帳」

### 領域の標準の軸と水準
- **項目は領域の全部の軸に「交差させる（水準）」か「関係ない（理由）」を答え、交差させる軸（水準を書かない範囲の軸を除く）はどの水準も入れるか入れない（理由）のちょうど一方にする**：答えの無い軸・水準を許すと、軸の問いにある水準を答えで選び落とす。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「領域の標準の軸と水準」

### 入れる水準の照らし方
- **入れると答えた水準は、項目の範囲（方言・実装先・転送）のどこかで本当に作る・流す**：照らさないと、別の方言でだけ作る水準で受け入れた形になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「入れる水準の照らし方」

### 修正の受け入れの手順
- **直し残しの指摘は、台帳に予定の項目 → 生成の表に水準を足して結び、赤を既知の失敗の Pending で受ける → 直して修正済みにする（低の指摘と、結ぶ表の無い指摘は答えだけの項目）。指示書には指摘ごとに項目の Id を書く**：先に直すと、足した水準が不具合を捕まえることを確かめられない。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「修正の受け入れの手順」

### 後から足した軸の未点検と台帳より前の候補
- **後から足した軸の答えの無さは、減るだけの写しの未点検の行にある（項目, 軸）だけ許し、写しに行を足さない**：足すと、新しい項目が足した軸に答えないまま通る。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「後から足した軸の未点検と台帳より前の候補」

### 根拠の範囲
- **「関係ない」「入れない」「作らない」の否定の主張は根拠の範囲（確かめた箱と覆わない箱）を持ち、作らない形は機能 × 実装先の行列のセルに出し、テストが書く既知の乖離は docs の節か台帳の Accepted を名指し、保守側はどの判断の保守側かを書く**：範囲の無い主張は確かめていない実装先・構成まで覆って見え、名指しの無い既知の乖離は製品の誤りを正として固定し（6XTA1）、判断を書かない保守側は向きを読み違える（6PE1）。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「根拠の範囲」「テストが書く既知の乖離と保守側の名指し」

### 否定の答えの証拠
- **証拠を求める領域（同期の計画）の「関係ない」「入れない」の答えは、流した行かソースの規則を名指しし、名指しできなければ Pending にする**：コードを読んだだけの答えが範囲の全体を覆って通ると、隣の枝の欠陥をその答えが隠す。→ `tests/QuickER.Tests/TestSupport/CLAUDE.ledger-evidence.md`「否定の答えの証拠」

### テストが書く既知の乖離と保守側の名指し
- **テストに「既知の乖離」「既知の割り切り」「既知の制限」と書く塊は docs の節か台帳の Accepted を名指しし、「保守側」は「保守側（判断）」の形で書く。製品の誤りは作らない形の宣言の Pending に書く**：製品の誤りを既知の乖離と書くと、修正の区切りが正しい振る舞いと読んで見落とす。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「テストが書く既知の乖離と保守側の名指し」

### 共有の土台
- **テストのプロセスの保存先は、最初のテストの前に作れない場所へ差し替え、効いていなければ全部のテストを本体の前に止める**：外すと、流した PC の QuickER の自動保存と設定に書く。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「テストの保存先の差し替え」
- **テストホストはサーバー GC で動かす（`QuickER.Tests` の csproj の `ServerGarbageCollection`）**：外すと並列の全件実行が GC の待ちでおよそ倍に伸びる（結果は変わらない）。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「共有の土台」
- **`ToolHostKind` を引数に取る Theory は、どの引数の組にも GUI と File の両方の行を持つ**：片方だけだと、その引数の組がもう一方のホストで流れない。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「共有の土台」

### MTP の実行器
- **CI の Windows のテストは build-and-test（QuickER.Tests）と、Integration を半分ずつ流す integration-tests-windows-sync / integration-tests-windows-rest に分け、どのテストのプロジェクト・どのテストも Windows で 1 回ずつ流し、Integration は厳格の ubuntu でも半分ずつの integration-tests-linux-sync / integration-tests-linux-rest で 1 回ずつ流す**：1 つのジョブで流すと 2 つのプロジェクトが 4 コアを取り合い、Integration を 1 つのジョブで流すと Windows の遅いランナーでも ubuntu の実 DB でもジョブの上限 30 分を超える。分けた形を崩すと、テストのプロジェクトや Integration の一部が黙って落ちるか、`QuickER.slnx` に戻して Windows で Integration を 2 回流す。→ `tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md`「MTP の実行器」

### 夜間の深い実行
- **夜間の深い実行は `nightly.yml`（`NightlyEngine` の目印）。種を使うテストは目印の true / false のどちらかを必ず宣言し、結果は TRX で残す**：宣言漏れは `SeedSource.Resolve` が赤にする。夜間なら埋まる組は赤にせず出力へ書く。→ `tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md`「夜間の深い実行」
- **夜間の 3 ジョブは 50 分未満を目安にし、上限の 60 分は上げない。Integration のコンテナのコレクションは `ContainerCollectionOrderer.Order` に長い順に載せて先に始める**：載せ漏れたコレクションは xunit の既定の順へ落ち、コンテナ 1 つで直列に流れる長いコレクションが後ろに並ぶとジョブの終わりが遅れる。間引く規則が普段の種を外すと、夜間に網羅の新しい欠けが出る。Integration を 1 つのジョブに戻すと目安を超え（53.5 分）、2 つの式を片方だけ変えるとテストが流れないか 2 回流れる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md`「夜間の深い実行」・`tests/QuickER.Tests/TestSupport/CLAUDE.dsl-fuzz.md`「簡易 DSL の総当たり」

### 変異テスト（Stryker.NET）
- **変異テスト（Stryker.NET）は `mutation.yml` が毎日（Model の 3 本）と週 1 回（Provider の 11 本と CodeGen のエスケープ）流し、結果は報告するだけ（`thresholds.break` 0）。範囲は `stryker/*.json` のファイル単位の mutate。起動は `scripts/run-mutation.ps1` の 1 か所で、範囲のソリューションの `../` を外した写しをルートに作って Stryker を呼び、必ず消す。ci.yml の build-and-test は同じスクリプトの `-TestsOnly` で同期の計画の範囲を流す**：点数で赤にすると夜間が常に赤になり、ファイルの改名・プロジェクトの追加・一覧の載せ忘れで範囲が黙って空になる。`../` のパスのままだと Stryker がテストを 0 件と数えて止まり、写しが残るとルートの引数なしの `dotnet build` が MSB1011 で止まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-testing.md`「変異テスト（Stryker.NET）」
- **変異テストの範囲（Model・Provider と 5 方言・CodeGen.CSharp）では、早く抜ける if の `||` の 2 つ目以降の項の `out` の変数と、条件のパターンの変数（単独の `is not { } x` を含む）と、初期化子なしに宣言して if / else if の枝で代入し最後の else の跳びで抜ける変数を、if の後ろで使わない**：Stryker が if の跳びを消す変異が CS0165 になり、そのメソッドの変異を全部外して（Safe Mode）検査しない。→ `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-testing.md`「変異テスト（Stryker.NET）」
- **変異テストの起動は `scripts/run-mutation.ps1` だけを通し、Model の 3 範囲の「残る変異の読み方」に挙げた Survived は行を足して殺そうとしない**：テストだけのソリューションを直に渡すと、`../` で始まるパスのせいで Stryker がテストを 0 件と数えて止まる。挙げた変異は毎日の要約で新しい空きと取り違えない。→ `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-testing.md`「変異テスト（Stryker.NET）」

### 変異テストの範囲と時間
- **変異テストの範囲はファイル単位で割り、1 ジョブ 4.5 時間未満（上限 330 分）を目安にし、2 回続けて 5 時間を超えた範囲と、点数が何週も同じで範囲のファイルが変わっていない長い範囲は、理由と再開の合図つきの休止（`PausedStrykerTargets`）を相談する**：漏れたファイルは一度も変異させず、重なったファイルは同じ変異を 2 回数えて要約を水増しし、長いジョブと数時間遅れる定時の起動は 04:16 UTC 付近の切断と上限 330 分に当たる。休止中の範囲を数えないと、休止しただけのファイルが漏れとして赤になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-scopes.md`「変異テストの範囲と時間」

### 変異テストの流すテストの絞り込み
- **範囲ごとに流すテストの名前空間と除くクラスは、起動スクリプトの表だけが持つ。Model と Provider の範囲は、測った結果で殺せる変異を落とさない集まりにし、CodeGen のエスケープは除いたクラスの残余を書く**：選び違い・名前空間の改名で、殺せる変異が生き残りに数えられる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-filters.md`「変異テストの流すテストの絞り込み」

### 影響の地図
- **src のすべての単位は、宣言から作る守りの範囲か、理由つきの守りの無い領域（`ImpactMapDeclarations`）のちょうど一方にあり、地図（`impact-map.md`）は宣言と一致する。決まった形の行の表は必ずどちらかの台帳に載せる**：新しいプロジェクト・フォルダ・表が守りの外に黙って増え、変異テストの結果を領域ごとにまとめられなくなる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.source-guards.md`「影響の地図」

### 単発のテストの報告
- **単発のテストの増減は、CI の build-and-test が Step Summary に報告するだけで、数では赤にしない**：数で赤にすると修正のたびに CI が止まり、写しで分類すると地図と食い違う。`continue-on-error` を付けると数えられない失敗まで緑に化ける。→ `tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md`「単発のテストの報告」

### スレッドプールで届く通知を待つテスト
- **スレッドプールで届く仕事の効果を上限つきで待つテストのクラスは単独で走るコレクションに入れ（除外は理由つき）、待ちの上限は伸ばさない**：上限を伸ばしてもスレッドプールの空きを待つ形は残り、並列の全件で時々落ちる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`「スレッドプールで届く通知を待つテスト」

### GUI テストの土台
- **キー・マウスの合成の入力を流すテストは `PhysicalInputKeys.Isolate` のスコープを持ち、流す直前に `WaitAndPin()` で固定する（`Pin()` は、Space の押下と解放の間などメッセージを処理させたくない所だけ）**：1 回だけ固定しても Windows が実際のボタンで表を書き戻すので、利用者のクリックや Ctrl が混ざって全件でだけ落ちる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`「GUI テストの土台」

### 入力の列のエンジン
- **入力の列のエンジンは、WPF のコントロールが読む実際のマウスのボタンと修飾キーを入力を流すたびにキーの状態の表で「離れている」に固定して破棄で戻し（`PhysicalInputKeys.Isolate`）、違反は見つけた瞬間に状態を記録して新しい失敗の記録だけを書く（`GuiFailureDiagnostics.CaptureViolation`）**：固定しないと全件の実行中の利用者のクリックで DataGrid にキャプチャが残り全件でだけ落ちる。例外フィルターの記録だけでは、値で返して窓を閉じた後に表明する違反は 1 件も残らない。名指ししないと、フォーカスが外から消えた違反が製品の欠陥と見分けられない。自己検査を流し直さないと、全件の裏の利用者の操作で表が同期し直された回に偽の赤になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`「GUI テストの土台」「入力の列のエンジン」
- **キャンバスと列一覧の 4 つのビヘイビア（`CanvasViewportBehavior`・`DragBehavior`・`RubberBandBehavior`・`DataGridRowReorderBehavior`）の振る舞いは入力の列のエンジン（`CanvasInputTests`）の行・水準で確かめ、表明の枝が実際に通ったことを必須の一覧（`CanvasInputHarness.RequiredExercises`）と照合する**：表明の条件を誤って狭めると、何も確かめないまま緑になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`「入力の列のエンジン」

### ソースを走査するガード
- **ソースの規則・正本と写しの一致・文言の決まりは、規則の表・照合の表・文言の表の行にする。表は自己検査を持ち、規則と照合の行は空振りの検知を持つ。ソースは条件コンパイルのどの分岐も読む**：1 通りの記号でパースすると外れる分岐の禁止呼び出しを見落とす。→ `tests/QuickER.Tests/TestSupport/CLAUDE.source-guards.md`「ソースを走査するガード」

### EF Core のテストの構成
- **テストで DbContext のプロバイダを指定する呼び出しの直後には、必ず `.IgnoreServiceProviderCacheLimit()` を続ける（製品・生成コードには書かない）**：付け忘れると、内部のサービスプロバイダの 21 個目を作った DbContext が失敗し、全件実行で順序しだいに関係の無いテストが落ちる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「EF Core のテストの構成」

### SQLite のテストの DB
- **行ごとに DB を作り直す翻訳パリティは `SqliteTempDatabase.Create(lightJournal: true)` で DB を作り、スキーマの準備の接続も軽いジャーナルで開く（ほかのテストのスキーマの準備は既定のジャーナルのまま）**：既定のジャーナルだと、行ごとの DDL とシードの自動コミットの fsync が行の時間の大半を占める。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「SQLite のテストの DB」

### Oracle のコンテナの開いたカーソル
- **Oracle のフィクスチャの接続は ODP.NET の文のキャッシュを使わず（`SelfTuning = false`）、`ResetSchemaAsync` はスキーマを空にする前に、ユーザーの全セッションの開いたカーソルが上限の半分以下であることを確かめる**：既定のキャッシュは違う文を流したプールのセッションに上限の約 12 手前までカーソルを溜め、後のテストのリセットがまれに ORA-01000 で落ちる（溜めたテストが分からない）。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「Oracle のコンテナの開いたカーソル」

### SQL Server のテストのデータベースの作成
- **SQL Server のテスト用のデータベースは `SqlServerContainerFixture.CreateDatabaseAsync` で作り、`CREATE DATABASE` を直に流さない。入口は失敗したときだけサーバーの中の記録を集めて出力へ書き、元の例外をそのまま投げ直す（待ち・やり直しを足さない）**：直に流すと、作成が 1802 だけで失敗したときに、原因がコンテナと一緒に消える。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「SQL Server のテストのデータベースの作成」

### 簡易 DSL の総当たり
- **簡易 DSL の条件の意味は総当たり（`DslConditionFuzzTests`）で docs の意味と照合する。オラクル `DslFuzz.Evaluate` は docs の写しで、実装の挙動を写さない**：既知の失敗の一覧は空で保つ。網羅の単位 `DslFuzzUnits.Coverage` を種の前に流す。→ `tests/QuickER.Tests/TestSupport/CLAUDE.dsl-fuzz.md`「簡易 DSL の総当たり」
- **簡易 DSL の総当たりの 5 本は単位を並べて流し、照合は全単位が終わった後の 1 か所（`DslFuzzRunner.RunSuiteAsync`）だけで掛ける**：照合を単位や行ごとに分けると、既知の失敗の「起きない」と網羅しない組が全単位の和で判定できず、単位を流し忘れても何も赤にならない。→ `tests/QuickER.Tests/TestSupport/CLAUDE.dsl-fuzz.md`「簡易 DSL の総当たり」

### カルチャのガード
- **書き出す数値・日時は、補間も `ToString` も InvariantCulture で書き、`IgnoreCase` の正規表現は `CultureInvariant` を併せ、数字は `[0-9]` で書く（`\d` は `RegexOptions.ECMAScript` を付けたときだけ）**：負号・暦・トルコ語の大文字小文字で出力と判定が機械の言語によって変わり、.NET の `\d` は全角の数字を受け付けて後の解析が例外になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.source-guards.md`「カルチャのガード」
