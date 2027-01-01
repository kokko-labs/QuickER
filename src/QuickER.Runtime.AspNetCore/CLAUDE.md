# QuickER.Runtime.AspNetCore

リモートサービス生成（`GenerateRemoteServices`）の固定ランタイムとテンプレートの規則を置く。
サーバー側の固定部（`RemoteServerEngine` ほか）はこのパッケージが持つ。クライアント側の固定部は Core パッケージが持つので、ここにまとめて書く。
利用者向けの意味論（直列化・例外型の復元・400 分類・liveness・楽観排他の転送・RowState 確定・500 の詳細非公開・HttpClient の所有権と寿命・更新系のリトライ禁止・keyed 登録・バイナリ転送エンドポイント）は `docs/code-generation-remote.md`（.ja）の「リモートサービス」節が正本。
ここには実装の骨格と、壊すと静かに回帰する判断だけを書く。
Save フック・楽観排他・無制限バイナリの共通規則は `src/QuickER.Runtime/CLAUDE.md`「Save フック」「rowversion による楽観排他」「無制限バイナリ列の除外」を参照する。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- サーバーの固定部の置き場・認可・エンドポイントのマップ・エラーの分類（400・500・503・504）・切断とタイムアウト・DI 登録を直す：`src/QuickER.Runtime.AspNetCore/CLAUDE.server.md` → クライアントがその答えをどう読むかは `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`、DB の例外の規則は `src/QuickER.Runtime/CLAUDE.crud.md`「届かない失敗と結果の分からない書き込み」、同期の HTTP の口は `src/QuickER.Runtime.Sync/CLAUDE.run.md`「差分ソースと HTTP」
- 要求と応答が JSON で運ぶ値（保存の応答・DateTime・列挙・ナビゲーション・除外した無制限バイナリ列）と OpenAPI の説明書を直す：`src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md` → 版と競合・Save フックは `src/QuickER.Runtime/CLAUDE.crud.md`、除外の共通の規則は `src/QuickER.Runtime/CLAUDE.binary-columns.md`、保存の後の受け入れは `src/QuickER.Runtime/CLAUDE.accept-saved.md`
- 生成クライアントの失敗の分類・結果不明の包み・無制限バイナリ列の転送（サーバーのエンドポイントとサイズの上限を含む）を直す：`src/QuickER.Runtime.AspNetCore/CLAUDE.client.md` → サーバーの側の分類は `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`、Stream の契約は `src/QuickER.Runtime/CLAUDE.binary-columns.md`「Stream アクセサ」
- テンプレートの部品を直す：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md` の部品の表

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### 構成と配布
- **リモートサービスの構成と配布（クライアント固定部は Core パッケージ、サーバー固定部は `RemoteServerEngine`、per-entity 出力はモード間で不変）**：置き場を崩すとパッケージ参照モードで出力が変わる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「構成と配布」

### 認可
- **`RemoteAccess` は既定値なしの必須**：全行の読み書き削除面の開放/保護を既定値に決めさせない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「認可」

### エンドポイントのマップ
- **エンドポイントのマップはエンジンのジェネリックメソッドへ集約し、`OnServerError` と 500 の詳細非公開はグループのメタデータで繋ぐ**：アセンブリを跨ぐ partial 契約が使えず、署名を変えるとワイヤ互換が崩れる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「エンドポイントのマップ」「500 の詳細非公開とサーバーエラーのフック」

### 500 の詳細非公開とサーバーエラーのフック
- **500 を書く catch は `WriteServerErrorAsync` を呼ぶだけにし（ログ→フック→本文。フックの例外は別の 1 件として記録し、本文は必ず書く）、エンドポイントが合わないときは詳細を隠してフックを呼ばず、400・409・422 ではログも `OnServerError` も呼ばない（理由を伏せた保存の断りだけは、警告のログを書く）**：`OnServerError` の partial の契約はアセンブリを跨げないので、スイッチもフックもグループのメタデータで渡す。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「500 の詳細非公開とサーバーエラーのフック」

### DB を使えない失敗の 503
- **生成サーバーは DB を使えなかった失敗（DB の例外を含み届かない判定が真・自分のリポジトリの結果不明の包み）だけを 503 で答え、ログ・`OnServerError`・詳細の非公開は 500 と同じにし、クライアントは 503 を答えの来ない失敗として読み取りは届かない・書き込みは結果不明にする。双方向同期は包みを外して内側の失敗を報告する**：DB の例外を含まない網の失敗まで 503 にするとサーバーの不具合が一時的な停止に見え、同期が包みを報告すると届かない判定が偽になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「DB を使えない失敗の 503」

### 届かない判定と結果不明の包み（クライアント）
- **リモートの失敗の分類は `RemoteFailures.Classify`（Answered・NotSent・NoAnswer）の 1 つで、届かない判定と変更系の操作の包みが同じ分類を読み、NoAnswer だけを `WriteOutcomeUnknownException` に包む**：写しを作ると、判定が真なのに包まない・包んだのに判定が真の組ができる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`「届かない判定と結果不明の包み（クライアント）」

### クライアントの分類
- **クライアントの失敗分類（JSON でない 200・VO 検証違反・本文を読めなかった理由・バイナリ転送の 2xx 判定）**：プロキシの 200 を成功と読んで別物の HTML を blob に書く。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`「クライアントの分類」

### 400 の分類
- **400 の分類は `ClassifyFailuresAsync` の 1 か所・必須フィールド欠落とページング引数と未定義の `ConcurrencyMode` は 400**：リポジトリ奥の例外が 500＋ログ＋フックに化ける、版チェックが無効化される。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「400 の分類」

### 切断とタイムアウト
- **切断はタイミングに依存せず無応答で扱い、要求のタイムアウトは 504 にする**：混んだ機械で切断が 400 / 500 に化ける、タイムアウトが空の 200 になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「切断とタイムアウト」

#### 開始済みの応答
- **書き出しを始めた応答の失敗では、エラー本文を書かず、`LogServerError` だけを通して投げ直す（`OnServerError` は呼ばない）**：書くと部分応答への継ぎ足しになり、投げ直す catch が無いと blob の失敗が痕跡を残さず消える。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「開始済みの応答」

#### 本文の途中の切断
- **切断はトークンだけで判定せず、`BadHttpRequestException`・切断（`IsClientDisconnect`）の順に見て、切断は無応答にし、ホストがまだ知らないか応答が始まっていれば `context.Abort()` で知らせる**：トークンだけで見ると混んだ機械で切断が 400 / 500 に化け、知らせないと Kestrel が本文の読み捨てに失敗して Error を記録し、開始後は途中で切れたダウンロードがクライアントに成功と見える。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「本文の途中の切断」

#### 要求のタイムアウト
- **ホストの要求のタイムアウトは、切断の判定より前に `IHttpRequestTimeoutFeature.RequestTimeoutToken` で見分け、取り消しとしてミドルウェアへ返して 504 にする。要求のトークンが立った後の DB の例外は切断に数え、ほかの型は 500 のままにする**：切断として飲み込むと空の 200 か応答なしになり、どの型も切断に数えると遅い経路の本物の不具合を隠す。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「要求のタイムアウト」

### 保存の応答は列の値を運び位置で突き合わせる
- **保存の応答は送った行ごとの結果（したこと・状態・列の値・飛ばした操作）を 1 つの一覧 `Rows` で運び、クライアントは位置で突き合わせてそのとおりに確定する。版は列の値だけが運び、一覧が無い・数が合わない応答は名指しの例外で断る**：送った状態から推測すると、サーバーのフックが印を付け外しした行・移した行で、手元の状態と印が直結と食い違う。値の無い応答を断らずに確定すると、版が書き戻らず次の保存が偽の競合になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「保存の応答は列の値を運び位置で突き合わせる」

### DateTime は Kind を落として運ぶ
- **リモートの転送（`RemoteJson.Options`）は DateTime を時差も `Z` も付けない往復書式で書き、tick を保って Unspecified で読む（DateTimeOffset には当てない）**：外すと Local の値がクライアントとサーバーの時差の違いだけずれて保存され、暦の両端の Local の値は 400 になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「DateTime は Kind を落として運ぶ」

### 列挙は宣言どおりの名前だけで運び、計算プロパティは運ばない
- **リモートの転送（`RemoteJson.Options`）は列挙を宣言どおりの名前だけで書いて読み（序数で一致・数も大小違いもカンマ区切りも断る）、エンティティの計算で出すだけのプロパティ（`IsAdded` など）を運ばない**：数で運ぶと並び順が契約になり、標準の文字列の変換器は `"Unchanged, Updated"` を `Removed` と読んで打ち間違いが削除になる。計算プロパティは説明書に載ると書けるように見える。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「列挙は宣言どおりの名前だけで運び、計算プロパティは運ばない」

### OpenAPI の説明書
- **生成サーバーの OpenAPI の説明書は、変換（`AddGeneratedRemoteOpenApi`）を足すと通信の形（CLR 名・値オブジェクトの中身・列挙の名前・結果の型）と一致し、同期と生存確認の路を載せない。操作は `WithName` でなく `RemoteOperationMetadata` で名指す。同じ変換が Microsoft.OpenApi 2.x（net10.0）と 3.x（net11.0）の両方でコンパイルできる**：ずれると説明書から作ったクライアントの要求が通らないか応答を読めず、エンドポイント名は同じ名前がアプリにあると全要求が 500 になる。変換なしの説明書のスキーマは通信と合わない。片方の版の型名を書くと、もう片方の版のサーバーがコンパイルできない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「OpenAPI の説明書」

### 1 行だけの要求は列だけを運ぶ
- **1 行だけを扱う 4 つの口（Insert・Update・CheckUniqueness・CheckReferences）の要求はナビゲーションを運ばず、グラフ保存だけが子を運ぶ（`RemoteJson.RowOnly`）**：子の一覧を載せると、自分自身を子に持つ自己参照の行が一覧の要素に `null` を書き、説明書のスキーマに合わない要求になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「1 行だけの要求は列だけを運ぶ」

### Include の応答は読んだ親だけを運ぶ
- **一緒に取るナビゲーションを持つ名前付きクエリの応答だけが `RemoteJson.WithParentReferences` で読んだ親参照を運び、null の親参照は書かない。汎用の口と保存の要求は運ばず、説明書は操作の行のコンポーネントで親参照を説明し、除外列の取り除きは読んだ親も歩く**：null を書くと子の行で「読んでいない」と「親が無い」が区別できず説明書のスキーマと食い違い、親を歩かないと EF Core のサーバーが Include のクエリでだけ blob を運ぶ。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「Include の応答は読んだ親だけを運ぶ」

### 除外した無制限バイナリ列を値として運ばない
- **除外した無制限バイナリ列は JSON の通信で値として運ばず（`EnterRemoteRequest` の印・`StripExcludedFromResult`）、更新の要求に載った値はフックの前に 400 で断り、EF Core は未取得（null か空）の列だけを保存済みのまま残す（`KeepStoredUnboundedBinaries`）**：残さないと全列を書く EF Core のサーバーが保存済みの blob を消し、列の全部を残すとサーバーの Save フックが入れた値が成功の応答のまま失われる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「除外した無制限バイナリ列を値として運ばない」

### バイナリ転送エンドポイント
- **バイナリ転送エンドポイント（404 の marker・411 / 413・`allowUnboundedUploads` のオプトイン）と、アップロードの要求は HttpClient の版の設定を写す**：設定ミスが「データなし」に化ける、413 がリセットで捨てられる、長さ違反の blob が保存される、HTTP/2 に設定しても blob のアップロードだけが HTTP/1.1 で出る。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`「バイナリ転送エンドポイント」「クライアントのアップロード」

#### 応答の形
- **GET は応答の開始を最初の書き込みまで遅らせ（書き込みの前の `FlushAsync` で始めない）、行なしと NULL の 404 には marker を載せ、クライアントは marker つきの 404 だけを `false` に畳む**：先に始めると 404 へ切り替えられず、素の 404 まで畳むと設定ミスが「データなし」に化ける。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`「応答の形」

#### サイズ制限
- **本文の大きさの上限の解除はオプトイン（`allowUnboundedUploads`）で、413 は書き込みの前に宣言長と上限を比べて出し、解除は feature でなくエンドポイントのメタデータで見分ける**：ホストの上限は本文を読むまで発火せず、先に宣言長ぶんの領域を確保する。feature の `null` を「上限なし」と読むと、オプトインしていないエンドポイントで検査が無言で消える。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`「サイズ制限」

#### クライアントのアップロード
- **アップロードの要求は `Expect: 100-continue` を付け、HttpClient の版の設定を写し、長すぎる Stream は宣言長の本文を送り終える前に断る。渡された Stream は閉じない**：付けないと 413 が接続のリセットで捨てられ、写さないと blob だけが HTTP/1.1 で出て、送り終えてから断るとサーバーが書き込みを確定した後になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`「クライアントのアップロード」

### DI 登録
- **リモートの DI 登録は非 keyed・keyed × ベースアドレス版・HttpClient ファクトリ版の 4 本**：keyed 版が無いとサーバー＝HTTP・ローカル＝SQLite の構成を組めない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.server.md`「DI 登録」
