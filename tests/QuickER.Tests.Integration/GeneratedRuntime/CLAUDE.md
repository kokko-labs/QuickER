# GeneratedRuntime（生成コードのランタイムテスト）

`tests/QuickER.Tests.Integration/GeneratedRuntime/` の規則。実装先どうしの一致（`BackendParity*.cs`）、共通基底＋派生の形、双方向同期の検証（同期のモデル・構成の行列・同期のエンジンの決まった形の行・トリガーの表）を扱う。
エンジンの共通の枠組み（種・既知の失敗・網羅の計数・次元表・登録簿）は `tests/QuickER.Tests/TestSupport/CLAUDE.md`「エンジンの核（Engines/）」を参照する。
同期エンジンの規則そのものは `src/QuickER.Runtime.Sync/CLAUDE.md`「ガードテストの一覧」を参照する。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- テストのクラスを足す・機能 × 実装先の空きを直す・列の型 × 列の役割を動かす段を直す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.shape-matrix.md`
- 条件式・値の束縛の行を足す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.value-binding.md`
- 条件の書き方（同じ意味の別の形）・列の型・使う場所を足す、条件式の C# との違いを宣言する：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.condition-rewrites.md`
- 保存・取得の実装先どうしの一致（手・水準・シナリオ・比べ方の例外）を直す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`
- 同期のシナリオ・操作・割り込みの点・構成の行列・差分ソースの固有のテスト（版なしの表のキー順ページングなど）を足す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md` → 期待と網羅は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md`、判定の照合は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-judge.md`
- 同期のモデル（乱数の列・網羅の行・表明）を直す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md` → `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-judge.md`、転送（HTTP・実 SQL Server）の種の取り方は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`
- 同期の判定役・台帳・エンジンの端末・小さい塊の端末を直す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-judge.md` → `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md`
- 同期のモデルの決定的なシナリオでは書けない、同期のエンジンの決まった形の行を足す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-engine-rows.md`
- トリガー・開くたびの確認・DI の行を足す：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-triggers.md`
- 製品の規則：`src/QuickER.Runtime/CLAUDE.md` と `src/QuickER.Runtime.Sync/CLAUDE.md` の「読む順」

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### ランタイムテストの形
- **生成コードのランタイムテストは「共通基底 1＋バックエンド派生 N＋派生固有 Fact」で書き、存在しない面はスキップでなくサブクラス階層で分ける**：派生を足すだけで全共通シナリオが掛かり、機能×実装の網に穴が開かない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.shape-matrix.md`「ランタイムテストの形」

### 機能 × 実装先の行列
- **生成コードのランタイムのテストは、テストのクラスの属性 `RuntimeCell`（機能・実装先の正本 `RuntimeTarget`）とエンジンの実装先の軸から担当を導き、どの機能 × 実装先も担当か行の表 `RuntimeMatrixRows` の宣言のちょうど一方にして、行列を生成物 `runtime-matrix.md` で固定する**：手書きの行列だと実装先の解像度が足りず（EF Core のプロバイダ・リモートのサーバー）空きが見えず、宣言が実態とずれても気づかない。実装先を足しても空きが名指しされない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.shape-matrix.md`「機能 × 実装先の行列」

### 列の型 × 列の役割を動かす段
- **列の型 × 列の役割の組は、生成の段と同じ表（`ColumnRoleGrid`）から引いて実装先ごとに全部の操作を流し、流さない組は実装先ごとに作らない形の宣言へ理由つきで載せ、DB が値を作る列だけを試験用の定義へ書き換える**：組の表を写すと、コンパイルだけ確かめて動かしていない型が黙って残る。ほかの列の定義まで書き換えると、製品の DDL で作った表では動かない形が緑になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.shape-matrix.md`「列の型 × 列の役割を動かす段」

### 述語の表の EF Core の派生
- **述語の表の EF Core 版の派生は、`Known` に EF Core の答えが C# と割れる行を docs の割り切りを出典にして宣言し、`NotApplicable` は付け替えられない行の集合とちょうど同じにする**：`Known` の行は一致したら赤、`NotApplicable` は集合と違えば赤になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.value-binding.md`「述語の表の EF Core の派生」

### 値の束縛の生成の表
- **値の束縛の生成の表の既知の失敗は、行を手で並べず、docs の割り切りか直す前の製品の振る舞いを C# へ写した変え方を同じシードへ当て、C# の答えが変わる行として決める（値に依らず必ず例外になる形は形だけで決める）**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.value-binding.md`「値の束縛の生成の表」

### 条件の言い換えの総当たり
- **同じ意味の条件の別の書き方は、規則で機械的に作って全部の実装先へ流し、書き換える前の条件を C# で当てた答えと比べる。違う組は宣言へ載せて 2 方向に照合し、割り切りは docs に書いた違いだけにする**：書き方を 1 本ずつ手で足すと、隣の列・演算子・使う場所で違う行を返す形が残る。docs に無い違いを割り切りにすると、不具合が緑のまま隠れる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.condition-rewrites.md`「条件の言い換えの総当たり」

#### 足す場所
- **条件の書き方の不具合は、単発の述語を足さず、総当たりの規則・列・値・使う場所のどれかの水準へ足す**：述語 1 本だと、同じ書き方が隣の列・演算子・実装先で違う行を返しても見えない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.condition-rewrites.md`「足す場所」

#### C# と違う組の宣言
- **C# と違う組は、直す区切りか docs の節を持つ宣言にし、違う答えは DB の比べ方を写した予測で決め、断る形の割り切りは書き方だけを外した対照で確かめる**：行を手で並べるか対照を外すと、別の原因の失敗と、直って要らなくなった宣言が隠れる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.condition-rewrites.md`「C# と違う組の宣言」

#### 普段と夜間
- **使う場所の組を夜間へ回す実装先でも、普段に、使う場所 × 規則の族の代表を残す**：丸ごと夜間へ移すと、並べ替え・射影・`DELETE` だけの退行を普段に見なくなる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.condition-rewrites.md`「普段と夜間」

#### EF Core 版の表
- **手書きの DbContext は同じ図から生成したものと同じに保ち、列の型を書き直すのは MySQL と Oracle の小数秒の桁と `sbyte` だけにする**：食い違うと、利用者に届かない構成の答えを確かめることになり、書き直さないとシードの値が保存で変わる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.condition-rewrites.md`「EF Core 版の表」

### 簡易 DSL の総当たりの EF Core だけの方言
- **PostgreSQL・MySQL・Oracle の簡易 DSL の総当たりは、`DslFuzzBackend.Exclusive` で開いてから閉じるまでを 1 本にする**：実装先は単位ごとにコンテナの 1 つのスキーマを空にして DDL を当てる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.value-binding.md`「簡易 DSL の総当たりの EF Core だけの方言」

### 実装先どうしの一致
- **実装先どうしの一致は、生成器の手・結果の表・値の表・網羅の行・決まった形のシナリオ・比べ方の例外で固定し、外部キーとナビゲーションが食い違うグラフは乱数の列で作らない。値の幅は本流と別の乱数の列で重ね、日時は tick・decimal は値で比べる**：作ると保存の手が断られるだけで後の列が何も比べない。値の幅を本流の列で引くと操作の列が変わり、既知の失敗の一覧と網羅の行の種が別の形になる。例外を観測した結果から決めると、K1 のような偽の競合まで吸い込む。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「実装先どうしの一致」

#### 実装先
- **実装先どうしの一致の RemoteEfCoreOnly では全機能面（Include・一括削除・生 SQL）と除外 blob の Stream を流さず、EF Core 単独で生成物が変わる生 SQL のエンティティ取得の変換は単発のテストが持つ**：EF Core 単独のサーバーは全機能面と Stream を持たず、実装先どうしの一致はその変換の枝に届かない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「実装先」

#### 生成器の手
- **実装先どうしの一致の乱数の列は、外部キーとナビゲーションが食い違うグラフ（製品の `GraphConsistency` が書く前に断る形）を作らない（外部キーだけで同じ保存の別の行や同じ親を指す、製品が受ける形は作る）**：どの実装先も保存の前に断るので、保存の手が断られるだけで後の列が何も比べなくなる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「生成器の手」

#### 直す区切りのある手の差
- **実装先どうしの一致の乱数の列では、打ち切りが宣言の一覧（Accepted か Pending）の（実装先・手の種類）にだけ起きることを、判定の関数でなく一覧と照らして表明する（決まった形のシナリオは Pending で打ち切らず、実際に赤を照合する）**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「直す区切りのある手の差」

#### Save フックの規則
- **実装先どうしの一致の Save フックの振る舞いは `ParityHookRecorder` に持たせ、QuickER 版・EF Core・インメモリ・リモートのサーバー・EF Core 単独のサーバーのフックで共有する**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「Save フックの規則」

#### 比べ方の例外
- **SQL Server の系統の乱数の保存で競合の理由とキーの違いを同じとみなすときの候補は、生成器が引いた行の役だけから決め、観測した結果からは決めない（結果の行の後ろの行ごとの版・保存先は等しさを求めたまま）**：観測した結果から決めると、K1 のような偽の競合まで吸い込む。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「比べ方の例外」

#### SQL Server の系統の決まった形のケースの軸
- **SQL Server の系統の決まった形のケースのうち軸から組み立てる系統は、`Cases()` に流す名前を手で並べず、全組が流れることを表明する**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「SQL Server の系統の決まった形のケースの軸」

#### SQL Server の系統の乱数の保存
- **SQL Server の系統の乱数の保存の夜間の種は 400 にする（網羅しない組の照合は夜間の既定の種の数でだけ行う）**：部品の因子の組（まれな kit の役を書く先にする付け替えなど）が 200 種では埋まらない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「SQL Server の系統の乱数の保存」

#### 結果の表
- **実装先どうしの一致の結果の表は、基準の記録で Save フックが受けた段 × 操作 × 当たった規則の振る舞いを持ち、保存の全件必須と飛ばした操作の理由の有無は 3 因子の組 (RequireAll, Operation, Reason) でも数える**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「結果の表」

#### 値の表
- **実装先どうしの一致の乱数の列の値の幅（日時の Kind と端数・decimal の端・blob の長さ・文字列の文字）を外さない**：QuickER 版の SQLite の束縛を壊しても（Utc の日時をローカルへ換算する・空の blob を NULL にするなど）、値の幅が無いと違いが出ない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「値の表」

#### SQL Server の系統の値の往復
- **SQL Server の系統の値の往復は、値オブジェクトなしで生成した図で流す**：範囲の外の値もパラメータと SqlBulkCopy まで届く。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「SQL Server の系統の値の往復」

#### 網羅の行
- **網羅の行は出すはずの組を宣言し、生成器を変えて種の指紋が変わったら指紋と一緒に種を選び直す。違反は既知の失敗の一覧で外さず、新しい失敗として赤にする**：行が宣言した組を出さなければ、行を名指しして赤になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「網羅の行」

#### 決まった形のシナリオ
- **実装先どうしの一致の決まった形のシナリオは、値そのもの（行の数・フックの順・戻り値）を期待の手（`ParityExpect`）で書く**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.backend-parity.md`「決まった形のシナリオ」

### 双方向同期のテスト
- **同期のエンジンの振る舞いは、同期のモデルの 4 つの転送が同じ宣言のシナリオをエンジンの端末で流して確かめる。転送の比べる相手の直結の結果は、違反の無いものだけをシナリオごとに 1 回流して使い回し、取り出すたびに持ち主のシナリオを確かめる（`SyncModelDirectRuns`）**：分割がシナリオを落とす・重ねると静かに行が欠ける・同じコレクションに置くと 1 本ずつ流れて SQL Server のコレクションが Integration の終わりを決める。使い回しの鍵を誤ると、流していないシナリオの結果で行が緑になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「双方向同期のテスト」

#### フィクスチャ
- **双方向同期の `SyncFixture` は、親子 2 テーブル・版あり親を FK 参照する版なし子 `sync_notes`・独立の表 `sync_markers` を持つ混在の形にし、親テーブルの除外列 `attachment` とリモートサービス併用の 2 ファイル構成を持つ**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「フィクスチャ」

#### 決定的なシナリオと Theory
- **同期のモデルの直結の結果の使い回しは、例外なく終わって違反が 1 つも無い結果だけにし、取り出すたびに頼まれたシナリオの結果かを参照で確かめる**：違反のある結果を使い回すと 1 つの行の失敗がほかの行の比べ方へ混ざり、鍵を誤ると流していないシナリオの結果で行が緑になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「決定的なシナリオと Theory」

#### 差分ソースの HTTP と実 SQL Server の固有のテスト
- **版なしの表のキー順ページングは、主キーの型 × 境目の値の行ごとに、生成の直結の差分ソースがサーバーの全行を `ORDER BY` の順にちょうど 1 回ずつ読むことを見る（batchSize は 1。黙って読み飛ばす形を出す 1 行だけ 2）**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「差分ソースの HTTP と実 SQL Server の固有のテスト」

#### テストのサーバー役
- **テストのサーバー役は SyncFixture・SyncModelFixture・SyncVoFixture をまたいで 1 つにまとめず、型引数で共有できる採番の規則と版を付ける包みだけを共有する**：版の付与とガード・差分の SQL は同じ意味でも、生成型がフィクスチャごとの名前空間で別の型になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「テストのサーバー役」

#### 同期のモデル（SyncModelRuntimeTests）
- **同期のモデルが一意な値の同じさを判定するときは、サーバー役の比べ方（`ISyncModelServerRole.UniqueValues`）を通し、実 SQL Server の写しは世界を作るたびに実 DB の `=` と突き合わせる**：序数のまま比べると、SQL Server が大文字小文字・末尾の空白だけの違いを正しく断った競合を根拠なしの違反にし、写しが照合順序とずれると判定が黙って割れる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md`「同期のモデル（SyncModelRuntimeTests）」
- **同期のモデルの決定的な行が、実行の途中にサーバーへ書かれた行の降り方を期待するときは、サーバー役の性質（`ISyncModelServerRole.FixesFetchCeilingAtRunStart`）で枝を選び（期待の手 `WhenServerFixesCeilingOp`）、転送の名前で分けない**：転送の名前で分けると同じ性質のサーバー役（直結と HTTP の実 SQL Server）で期待が割れ、上限を固定する側の取りこぼしの無さを誰も表明しない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md`「同期のモデル（SyncModelRuntimeTests）」
- **同期のモデルは「止まらない・収束・消失なし・根拠のない競合なし」を乱数の操作の列で表明し、構成の行列と割り込みの点（同期と洗い替えの途中の端末とサーバーの書き込み＝行 `interrupt-*-refresh-force`・`interrupt-*-clean-refresh` を含む）で補う**：根拠のない競合や空振りの割り込みを見逃すと、同期の退行が緑のまま残る。根拠のない版の競合はその端末がそのキーをサーバーとそろえた後の書き手だけで数え、消失なしは破棄・競合を控えた時点より後の書き込みを期待値に入れる（窓と位置が無いと、端末とサーバーが消した行の作り直しの偽の競合を昔のサーバーの削除で見逃し、破棄の後の書き込みの消失を見逃す）。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md`「同期のモデル（SyncModelRuntimeTests）」
- **同期のモデルの転送（HTTP・実 SQL Server）の乱数の種は続いた番号から取らず（HTTP は 5 刻み・実 SQL Server は 4j＋(j を 2 で割った余り)）、普段と夜間の数のそれぞれで直結の同じプロフィールの種の範囲に入れる。網羅の行は出すはずの組を宣言する**：続いた番号だと、生成器が種を 4 で割った商でモード×ポリシーを配るため、HTTP の普段の 10 種が Versioned だけ、実 SQL Server の普段の種が 後勝ち × LocalWins を欠き、転送ごとの網羅を誰も表明しない。網羅の行が組を出さなくなっても、網羅の照合は行を名指ししない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md`「同期のモデル（SyncModelRuntimeTests）」

#### 判定役の継ぎ目・台帳・実行ごとの照合
- **同期のモデルの判定役は、端末のエンジンを面越しに呼び、状態の面・端末の状態の表を読まない台帳で実行 1 回ごとの結果を照らし（署名 `5/` の族）、外部キーの違反は手・実行の前後で比べて新しいものだけを数える**：最後の状態と書き手の数だけで判定すると、古い内容での上書き・報告の無い破棄・持ち越した決定の上書きが緑のまま残り、台帳がエンジンの印を読むと、エンジンが印を間違えたときに判定が一緒に間違える。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-judge.md`「判定役の継ぎ目・台帳・実行ごとの照合」

#### シナリオの操作とモデルの期待
- **同期のモデルの決定的なシナリオは端末の状態の表を直接読む期待を持たず、未送信は `Expect.Pending`、ほかは振る舞いの期待で書く（`Expect.Pending` には記録の数・版などを載せない）**：どの端末のエンジンでも同じ言葉で答えるようにする。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「シナリオの操作とモデルの期待」

#### HTTP・実 SQL Server の派生
- **HTTP と実 SQL Server の転送の乱数の種は続いた番号から取らない（HTTP は 5 刻み、実 SQL Server は j 番目が 4j＋(j を 2 で割った余り)・失敗の注入の組は＋2）**：生成器はモード×ポリシーを種を 4 で割った商で 6 組へ順に配るので、続いた 10 種は 3〜5 組しか作らない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「HTTP・実 SQL Server の派生」

#### 同期の構成の行列
- **同期の構成の行列は、ローカルの DB にスキーマだけを先に作り、行は包んだ接続（リポジトリ）でだけ書く**：トリガーと状態の表は、包んだ接続ファクトリの最初の接続で張られる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「同期の構成の行列」

#### 割り込みの点
- **同期の決まった形のシナリオが仕掛けた割り込みや失敗が起きなければ違反にする（確率で仕掛ける乱数の種と網羅の行は、失敗の確認の対象外）**：違反にしないと、失敗の口がサーバー役から外れても結果が同じになる行が黙って緑になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「割り込みの点」

#### エンジンの端末
- **同期のエンジンの洗い替えの振る舞いは、端末の状態の表を読まない期待（実行の結果・例外の型・端末とサーバーの行・その後の同期が送るか）で書いた行に受け持たせる**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-judge.md`「エンジンの端末」

#### 小さい塊の端末
- **小さい塊の端末で 1 回で全部の道と結果の違う行は、理由の宣言と転送ごとに 2 方向に照合し、理由には塊の経路が違う答えを出す仕組みを書く**：宣言の無い違う行も、宣言があるのに 1 回で全部の道と同じ結果の行も赤になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-judge.md`「小さい塊の端末」

#### 同期のエンジンの決まった形の行
- **同期のモデルの決定的なシナリオでは書けない同期のエンジン（`SyncEngine`）の形は、表「同期のエンジンの決まった形の行」（`SyncEngineFixedRows`）に置く**。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-engine-rows.md`「同期のエンジンの決まった形の行」

#### 同期のトリガーのテスト
- **コミットされて残った適用中の印を戻すことを見る行は、行のガードで 1 回だけ開いた直後に、包んでいない接続で印を読む**：共通の表明より後で読むと、その書き込みの接続が速い道で印を戻し、2 段目・張り直しの後に戻さない壊し方が緑のまま通る。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-triggers.md`「同期のトリガーのテスト」
