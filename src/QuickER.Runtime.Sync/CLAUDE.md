# QuickER.Runtime.Sync

双方向同期支援（`GenerateSyncSupport`）の実装の骨格と、壊すと静かに回帰する判断を置く。
固定のエンジン（このパッケージ）と生成器の側（対象テーブル・診断・記述子・DI 登録の生成）の両方を扱う。
利用者向けの意味論（競合ポリシー 3 択・削除伝搬・洗い替えの使い分け・blob の既定・後勝ちの取引・既知の割り切り）の正本は `docs/code-generation-sync.md`（.ja）の「双方向同期の支援」節で、ここでは再述しない。
同期のテストのエンジン（同期のモデル・構成の行列・割り込みの点・網羅の行・シナリオの置き場と Theory の分割・サーバー役）の仕組みは `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「双方向同期のテスト」にある。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- 送信・送信の決着・競合・未送信の変更・無制限バイナリ列の転送を直す：`src/QuickER.Runtime.Sync/CLAUDE.upload.md` → `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「ローカルの変更の記録（SyncLocalTracking）」（決着が書く行の状態の表の列と連番の決まり）、端末の行と再開点への適用は `src/QuickER.Runtime.Sync/CLAUDE.run.md`
- 適用・削除伝搬・外部キーの保留・実行の入口と接続・版なしの表と後勝ち・変えた行の一覧・差分ソース・キーのテキストを直す：`src/QuickER.Runtime.Sync/CLAUDE.run.md` → 同じ適用を使う塊の経路は `src/QuickER.Runtime.Sync/CLAUDE.download.md`
- 洗い替え・取得の上限・塊ごとの確定を直す：`src/QuickER.Runtime.Sync/CLAUDE.download.md` → `src/QuickER.Runtime.Sync/CLAUDE.run.md`、捨てる印と決着は `src/QuickER.Runtime.Sync/CLAUDE.upload.md`
- トリガー・行の状態の表・開くたびの確認・記録させずに書く API を直す：`src/QuickER.Runtime.Sync/CLAUDE.tracking.md` → エンジンが書く列は `src/QuickER.Runtime.Sync/CLAUDE.upload.md`、接続ファクトリの包みは `src/QuickER.Runtime.Sync/CLAUDE.generation.md`
- 生成の条件・診断・記述子・DI 登録を直す、既知の限界とガードの一覧を見る：`src/QuickER.Runtime.Sync/CLAUDE.generation.md` → 生成器の側は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の対象の判定」
- ローカルの行を読み書きする口を直す：`src/QuickER.Runtime/CLAUDE.crud.md`「接続を指定して行を読み書きする契約（ILocalRowStore）」→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「ローカルの行を読み書きする口（SqliteLocalRowStore）」
- 確かめるテスト（同期のモデル・決まった形の行）：`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md` の「読む順」

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### 正本と生成物の置き場
- **`Runtime.Sync.g.cs` は `_10_Sync.scriban` から再生成するもので手編集せず、同期の固定のエンジンは表ごとの生成物を記述子として受け取る（パッケージの依存は Core への ProjectReference だけ）**。→ `src/QuickER.Runtime.Sync/CLAUDE.generation.md`「正本と生成物の置き場」

### 生成の条件と診断
- **同期の生成条件と診断**：実効方言が sqlserver+sqlite のちょうど 2 つ・`GenerateRepositories`・同期可能テーブル 1 件以上でなければ生成時エラー、固定長文字列の主キーは警告（空白詰めでキーが置き換わり収束しない）。→ `src/QuickER.Runtime.Sync/CLAUDE.generation.md`「生成の条件と診断」
- **名前がスキーマ修飾の表は同期の対象から外して Warning `CodeGen_Warning_SyncSchemaQualifiedTables` で名指しし、参照元にも数えない（同期できる表が 1 つも残らなければ生成時エラー）**：SQLite ではその表が別の DB の表になり、`main` の状態の表へ書くトリガーを付けられないので、外さないと実行時に初めて止まる。→ `src/QuickER.Runtime.Sync/CLAUDE.generation.md`「生成の条件と診断」

### FK 順
- **同期の表は図から求めた親→子の順にし、送信の挿入・更新は親から、削除は子から送る。循環で行き詰まったら循環に属する表を宣言順で 1 つだけ先に出す**：循環の外の子は親の後ろに保たれる。→ `src/QuickER.Runtime.Sync/CLAUDE.generation.md`「FK 順」

### ローカルの変更の記録（SyncLocalTracking）
- **ローカルの変更の記録のトリガーは、適用中の印が 0 のときだけ名指しした列だけで記録し、挿入は除外した無制限バイナリ列の名前を全部、主キーを変える更新は更新後のキーと古いキー（削除）の両方を記録し、更新後のキーには除外した無制限バイナリ列の名前を全部付ける。グラフ保存は DB から消した行だけが削除として残り、トリガーを張らない表のグラフ保存は同期する子だけを記録する**：印を見ないとエンジンが書いた行がローカルの変更として送り返され、列を名指ししないと後から足した列を上書きし、挿入で名前を付け直さないと入れ直した行の blob が降りたまま送られず、主キーの変更で付けないとサーバーが知っているキーへ移した行の blob が送られず、写し待ちの列にも付けると端末の代わりの値（空か前の blob）を動かした行の中身として送る。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「ローカルの変更の記録（SyncLocalTracking）」
- **トリガーを張る前にキーの列と除外した無制限バイナリ列が `main` の表にあることを確かめ、無ければ何も変えずに名指しで断る**：SQLite の `CREATE TRIGGER` は列を検査しないので、張るときは成功し、その表への書き込みがすべて `no such column` で失敗する。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「ローカルの変更の記録（SyncLocalTracking）」
- **行ごとの状態の表のエンジンの列は、トリガーの `ON CONFLICT` が名指ししない（削除・作り直し・主キーの変更をまたいで保つ）。例外は主キーの変更の新しいキーで、トリガーが `applied_version` に古いキーの値を写し、古いキーの写し待ちのうち端末が書いていない列を `blob_owed` へ運び、`owed_key` に写す元のキーを書き、`blob_columns` からその列を外す。状態の表は作り直さない**：上書きすると、サーバーが知っている行を知らない行として送り直し、作り直すと未送信の印が消える。新しいキーの `applied_version` を写さないと、付け替えた行を古い読みの保存と取り違えて ModifiedOnServer を報告するか、古いキーで読んだ古い実体の付け替えを見逃す。写し待ちを運ばないと、写しがまだの行を動かしたときに端末の代わりの値が送られてサーバーの blob を空か古い値で上書きする。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「ローカルの変更の記録（SyncLocalTracking）」

### 記録させずに書く（SyncLocalTracking.WriteUntrackedAsync）
- **記録させずに書く API（`SyncLocalTracking.WriteUntrackedAsync`）は、渡された接続の 1 つのトランザクションの中で適用中の印を立てて戻し、どの出口でも `ROLLBACK` を試みてから元の例外を投げ直す。入れ子と利用者のトランザクションの中の呼び出しは名指しで断る**：Microsoft.Data.Sqlite は SQL の `BEGIN` で始めたトランザクションを接続を閉じても巻き戻さないので、終わらせない出口があると、プールの接続がトランザクションと書き込みのロックを持ったまま戻り、ほかの接続の書き込みが `database is locked` で失敗する。印をコミットして立てる形にすると、ほかの接続の書き込みまで記録されなくなる。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「記録させずに書く（SyncLocalTracking.WriteUntrackedAsync）」

### 利用者のトリガー
- **`quicker_sync_state` の列 `applying` は、エンジンが書く間（同期・洗い替えの適用と `WriteUntrackedAsync`）だけ 1 になる利用者への契約で、開くたびの確認は前置き `quicker_sync_trg_` のトリガーだけを張り直す**：列の名前・意味を変えると、印を読む利用者のトリガーが黙ってエンジンの書き込みでも動き、前置きを見ずに落とすと利用者のトリガーが同期のたびに消える。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「利用者のトリガー」

### 開くたびの確認（SyncLocalTrackingGuard）
- **接続が開くたびの確認は、`schema_version` と DB ごとの印の組で覚え、失敗したら接続を閉じてから投げて覚えた値を進めない**：`schema_version` だけだと差し替えた DB のファイルを見逃し、鍵に定義のハッシュが無いと表の集合が違うガードが互いの結果を取り、ハンドラが投げるだけだと例外が出たのに接続が開いたまま残る。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「開くたびの確認（SyncLocalTrackingGuard）」
- **開くたびの確認は、コミットされて残った適用中の印を 0 に戻す（開いているトランザクションの印は見えないので戻さない）**：戻さないと、端末のどの書き込みも記録されないまま、同期が何も送らずに成功し続ける。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「開くたびの確認（SyncLocalTrackingGuard）」

### 生成と DI
- **`AddGeneratedSyncEngine` は、ローカルの接続ファクトリの最後の登録を開くたびの確認つきの `ObservedSqlConnectionFactory` で包み、スコープの `SyncEngine` を `SqliteLocalRowStore` と外部キーの順の `SyncTable` で組む。登録の後でローカルの接続ファクトリを登録し直すと、エンジンを組むときに名指しの `InvalidOperationException`。状態の表の読み書きは `SyncState` の 1 か所**：登録し直した接続ファクトリの接続は確認を通らず、ローカルの変更が記録されないまま同期が成功し続ける。写しを置くと、トリガーとエンジンが状態の表の列を別々に読み書きして食い違う。→ `src/QuickER.Runtime.Sync/CLAUDE.generation.md`「生成と DI」

### 図で同期の対象にしない表の片付け
- **開くたびの確認は図の印の表（`DiagramExcludedTableNames`）から前置き `quicker_sync_trg_` のトリガーと行の状態・再開点を大文字小文字を区別せずに落とし、`excludeFromSync` の表のトリガーと記録は落とさない**：落とさないと印を付ける前のトリガーが送られない記録を溜め続け、序数で引くと別の綴りの残りを見落とす。`excludeFromSync` の表まで落とすと、同じ DB を同期するほかの構成の未送信が消える。→ `src/QuickER.Runtime.Sync/CLAUDE.tracking.md`「図で同期の対象にしない表の片付け」

### 段の順と適用
- **同期の適用は 1 つのトランザクションで、削除伝搬を書き込みの前に行い、外部キーを確かめ、再開点を保留の行の手前で表ごとに保存する。違反で保留した行を参照する端末に無い親の子（捨てる行のキーで読んだサーバーの行を含む）と、残す親が参照する消した親は、同じ試行で保留・残す。洗い替えも同期も再開点を書く**：削除伝搬が後ろだと消える行の一意な値を取れず、再開点が保留を越えると行が二度と降りず、書かないと毎回取り直し、鎖を 1 段ずつ保留すると深さ 200 を超える鎖で試行の上限に当たって毎回止まる。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「段の順と適用」
- **適用の外部キーの検査は main の全部の表を子の表ごとに流し、SQLite が検査を断る表は、同期する表か同期する表を参照する表なら名指しで止め、ほかは飛ばす**：DB 全体で検査すると端末の無関係な表 1 つの「foreign key mismatch」でどの同期も止まり、同期する表に絞ると一意な列を参照する親の保留を見落とす。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「段の順と適用」
- **適用の外部キーの違反が名指す親は 1 か所の判定（`SpareParent`）で、その試行の削除伝搬が消した親は残し（`keep`）、その試行で書いた親は保留にする。エンジンは子の行も同期しない表も書かない**：エンジンの知らない一意な列への外部キーで端末の行（同期しない表・その実行で除外した表・受信だけの実行の未送信の子）が参照する値をサーバーが変えると、保留しなければ同期が "left foreign key violations it cannot explain" で毎回止まる。保留した親は子が参照を外すまでサーバーの内容に追いつかない（docs の既知の制限）。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「段の順と適用」

### 削除伝搬
- **削除伝搬は適用のトランザクションの中で全部の表について書き込みの前に流し、未送信の変更のある行と外部キーの違反で残すと決めた親は消さない**：後ろへ回すと消える行の一意な値を書き込みが取れず、親を消すとローカルの外部キーの違反が残る。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「削除伝搬」

### 送信
- **送信は版で守る更新・後勝ちの上書き・LocalWins の強制で、Versioned＋ServerWins は何も送らずに範囲の未送信を捨ててサーバーの行で戻す。巡に分け、断られた書き込みは進展がある限り次の巡へ回し、断られた理由は書き込みが失敗したときだけサーバーの状態で確かめ、どれにも当たらなければ元の例外を投げ直す**：表の中だけで回すと一時的な失敗や一意な値の空きを持ち越して後勝ち＋ServerWins が変更を捨て、参照の有無を推測で決めると偽の競合で削除を捨てる。頼んでいない取り消し（HttpClient の時間切れ）を素通しすると、説明のつく断りが報告されずに実行ごと取り消しに化ける。→ `src/QuickER.Runtime.Sync/CLAUDE.upload.md`「送信」
- **断られた書き込みの理由を確かめる 3 つの問いは DB が持つ制約だけを数え、論理の親・論理の外部キー・論理の一意制約（利用者の重複チェックが論理の一意制約の名前で報告する違反を含む）では断りを説明しない**：数えると、通信の失敗のような説明のつかない失敗が競合として報告され、後勝ち＋ServerWins の実行がその変更を捨てる。→ `src/QuickER.Runtime.Sync/CLAUDE.upload.md`「送信」
- **送信の決着は、書き戻された版を基準の版にし、行の連番が送る前に読んだものと同じときだけ未送信を外す。ServerWins が戻せなかった行の決定は印（`sw_seq`）で後の実行へ持ち越す**：連番を見ないと送る間の編集が黙って消え、持ち越さないと戻せなかった行の古い内容が後で送られる。→ `src/QuickER.Runtime.Sync/CLAUDE.upload.md`「送信」
- **ServerWins が捨てる行のうちサーバーに行の無いものは `SettleDiscardsWithoutServerRowAsync` の 1 か所で決着させ、端末の行も無ければ行の状態の行を丸ごと消す（端末の行があれば未送信を外すだけで、行は削除伝搬が消す）**：消さないと `known` の残った状態の行が、その表を同期で空にした後の実行を毎回 `SyncLocalTableEmptiedException` で断らせ、同じキーで作った新しい行を MissingOnServer の偽の競合にする。→ `src/QuickER.Runtime.Sync/CLAUDE.upload.md`「送信」

### 古い読みの書き込みの見分け
- **同期が他者の内容を降ろした後に、降ろす前に読んだ実体を保存した書き込みは、行の状態の `applied_version` より古い版を持つので、版で守る送信がその版を元の版にして送り `ModifiedOnServer` にする（比べ方は `SyncState.IsOlderVersion`）**：見分けないと他者の内容を競合なしに上書きし、同じ版の書き直しで進めると、同じ実体の再保存や洗い替えの後の保存が偽の競合になる。→ `src/QuickER.Runtime.Sync/CLAUDE.upload.md`「古い読みの書き込みの見分け」

### 未送信の一覧と捨てる口
- **未送信の一覧（`GetPendingChangesAsync`）は実行のロックを取らずにエンジンの表の行だけを返し、捨てる口（`DiscardPendingChangesAsync`・`DiscardAllPendingChangesAsync`）は実行のロックの中の 1 つのトランザクションで、今も未送信で連番が一覧のときのままの行にだけ、持ち越した ServerWins の決定と同じ印（`sw_seq`）を立てる。洗い替えは、印が今の連番と同じ行を未送信に数えず、`Force` で捨てる行と同じ扱いで置き換える**：未送信だけを外すと、端末の内容がサーバーと食い違ったまま残る。洗い替えが印のある行も未送信に数えると、捨てると決めた変更のために断られ、連番を見ずに外すと、捨てた後に書き直した内容を黙って捨てる。連番を確かめないと、一覧の後に書かれた編集を捨てる。実行の途中で印を立てると、捨てたはずの行が送られる。一覧がロックを待つと、長い同期の間、画面が一覧を読めない。→ `src/QuickER.Runtime.Sync/CLAUDE.upload.md`「未送信の一覧と捨てる口」

### 無制限バイナリ列
- **同期の無制限バイナリ列は、挿入として届いた行なら全列を送り、列を送る前に行の版を仮に記録し、降ろした列は写し待ちから一時ファイルを通して写す。別のキーへ移した行の写し待ちは、列を運ぶ実行の送信の前に元のキーのサーバーの行から写して送る。回転で入れ直した行は端末の blob を保つ**：挿入の行の列を絞ると blob の空な行がサーバーにでき、仮の記録が無いと列の送信の失敗の後に自分の書き込みを競合と取り違え、移した行を送る前に写さないと元のキーの削除が本当の blob を消して空か古い blob を送る（夜間の種 555）。→ `src/QuickER.Runtime.Sync/CLAUDE.upload.md`「無制限バイナリ列」

### 洗い替え
- **洗い替えの `SyncRefreshResult.DiscardedChanges` は、適用が実際に捨てた行の数（数えるのは `ApplyAttempt.NoteDiscarded` の 1 か所）**：捨てると決めた数を返すと、途中に書かれて残った変更を捨てたと報告する。→ `src/QuickER.Runtime.Sync/CLAUDE.download.md`「洗い替え」
- **洗い替えの途中に端末が書いた行は残す（`Force` が捨てるのは連番が捨てると決めたときのままの行だけ）**：残さないと、洗い替えの間の利用者の編集が知らされずに消える。→ `src/QuickER.Runtime.Sync/CLAUDE.download.md`「洗い替え」
- **洗い替えの拒否の順は、引数 → blob の損失 → 範囲の外からの参照 → 未送信（`Force` で捨てる）。表を空にせず置き換え、blob を捨てる洗い替えは範囲の表の未送信の無い全行の除外列を空にし、両方に無い行の状態を消す。未送信の行を外す条件（`SyncEngine.NotUnsentCondition`）は行の状態の表を 1 回だけ読む。取得の失敗は端末を前のまま残す**：順を入れ替えると `Force` で抜けられない拒否が未送信の例外に隠れ、blob を残すと次の同期が古い blob を持ち続け、状態を残すと同じキーの新しい行が MissingOnServer になる。置けるかが分かる前に捨てる行の blob を空にすると、置けなかった行が未送信のまま blob だけ空になり、その行を端末がもう一度書いた後の同期が空の blob をサーバーへ送る。条件を行ごとに行の状態の表を引く形にすると、状態の表の索引が使えず、未送信のある 10 万行の表の洗い替えが数分かかる。→ `src/QuickER.Runtime.Sync/CLAUDE.download.md`「洗い替え」

### 取得と降ろす行の上限
- **取得は表ごとにページを流しながら降ろす行を数え、合計が `DownloadRowLimit`（既定 30 万行）を初めて超えた時点で範囲の表の未送信を 1 回読み、あれば適用の前に `SyncDownloadTooLargeException` で断る。同期はその実行が捨てる行も未送信に数え、洗い替えは `Force` で捨てる行を、行の連番が捨てると決めたときのままのときだけ数えない。サーバーへの呼び出しの順は変えない**：断らないと、未送信のある端末で、降ろす行の数に比例するメモリとロックの時間が上限なしに伸びる。適用の後で断ると端末が途中まで変わる。洗い替えが捨てる行を数えると、抜け出す道の `Force` の洗い替えが同じ例外で断られ、キーだけで外すと、適用が捨てずに残す書き直された行を数えず、上限を超えても断らない。呼び出しの順を変えると、同期のモデルの割り込みの点と失敗の注入が別の時点に当たる。→ `src/QuickER.Runtime.Sync/CLAUDE.download.md`「取得と降ろす行の上限」
- **取得は、差分ソースが続きがあると答えたのに再開点が進まないとき、表を名指しした `InvalidOperationException` で止める。守りは `SyncTable` の取得の 1 か所で、同期・受信だけ・洗い替えが通る**：利用者が差し替えた差分ソースの誤りで、同期と洗い替えが終わらずに回り続ける。→ `src/QuickER.Runtime.Sync/CLAUDE.download.md`「取得と降ろす行の上限」

### 塊ごとに確定する経路
- **同期・受信だけの実行・洗い替えは、降ろす行が閾値（既定 2 万行）を超えて範囲の表に未送信が無いとき、塊ごとに確定する経路を通る。先に全部の表の削除伝搬を 1 つのトランザクションで流し、表ごとに 1 万行ずつ確定し、塊で保留した行は書かずに持ち越して、最後に 1 つのトランザクションでまとめて書く。持ち越しのある表の再開点は、最初に持ち越した行の手前で止める。洗い替えは削除の段で再開点を「何も取っていない」に戻し、`Force` で捨てる行は置き換えるまで行も blob も触らない。塊の経路のトランザクションは、前のコミットから隙間（`ChunkWriteGap`・既定 170 ms）がたっていなければ残りを待ってから始まる**：持ち越しを捨てるか最後の段を分けると、塊をまたぐ循環と一意な値の入れ替えが降りない。再開点を持ち越し中の行の先へ進めると、途中で落ちた実行の後にその行が二度と降りない。部品の写しを作ると、1 回で全部の道と結果が割れる。隙間を外すと、塊を続けて流す間、ほかの接続の書き込みが入れずに全部を待つ。→ `src/QuickER.Runtime.Sync/CLAUDE.download.md`「塊ごとに確定する経路」

### 実行の入口
- **同期の実行は、同じ DB へプロセスの中で 1 本ずつ流し、同期の外で空にされた表を断り、引数と `TransactionScope` の中の呼び出しを全部の入口で何かをする前に断る**：重なると状態の表と再開点が食い違い、空の表を受け入れるとサーバーの行が端末へ二度と降りない。囲みの中で走らせると、巻き戻りでサーバーに無い変更を端末が送った扱いにする。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「実行の入口」

### 実行の接続
- **同期の実行は、専用の接続を実行の入口で 1 本だけ開いて実行の終わりに閉じ、実行の中の読み書きはその接続を借りる。専用の接続を開く所は 2 か所（実行の入口・未送信の一覧）だけで、借りる口は実行の外で呼ばれたら名指しの例外にする。トランザクションの外では、その接続に文もトランザクションも開いたままにしない**：開く所を増やすと、1 回の実行が開く接続が段と送る行の数に比例して増え（開くたびの確認と PRAGMA が付く）、多くの端末を並べる実行で開閉の取り合いになる。閉じ忘れると実行の後もファイルを掴む。一覧が実行の接続を借りると、1 本の接続を 2 つの流れが同時に使う。文やトランザクションを開いたままサーバーを待つと、アプリのほかの書き込みが待ち切れずに失敗する。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「実行の接続」

### 版なしテーブルと後勝ちモード
- **版なしテーブルは後勝ちモードのときだけ全量スキャンで同期し、除外はラン単位と構築時の 2 層**：Versioned は版なしに触れない宣言を保つ。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「版なしテーブルと後勝ちモード」

### キーのテキスト
- **キーのテキストは日時の Kind を落とし、decimal を指数表記にせず、文字列キーのページングは列の型へ CAST し、datetime2・date のキーはテキストで束縛して datetime2 へ CAST し（`ServerAfterKeyValue`）、datetime のキーは datetime へ CAST する**：Kind つき・指数表記・nvarchar 比較・datetime2 で束縛した値との比較でそれぞれ行が一致しない・毎回止まる・読み飛ばす・同じ行を返し続ける。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「キーのテキスト」

### 実行が変えた行の一覧
- **SyncAsync が変更を捨ててサーバーの行で戻したローカル行は `LocalRowChanges`（理由 `DiscardedByServerWins`）に残し、例外のときも Data で運ぶ**：載せないと捨てた行を利用者が知る手段が無い。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「実行が変えた行の一覧」

### 差分ソースと HTTP
- **差分ソースは `HasMore` で継続を決め、HTTP は差分ソースの薄い remoting で上限は呼び出し側の値**：勝手な ceiling は実行中のトランザクションの行を読み飛ばす。→ `src/QuickER.Runtime.Sync/CLAUDE.run.md`「差分ソースと HTTP」

### 既知の限界
- **記録の仕組みを通らずに端末とサーバーの両方にあり、行の状態が無い行は、書く前に同期か洗い替えを 1 回流す**：先に更新すると Collect の同期が毎回 `DuplicateOnServer` の競合を報告し、先に削除すると送られず次の同期でサーバーの行が競合の報告なしに戻る。→ `src/QuickER.Runtime.Sync/CLAUDE.generation.md`「既知の限界」

### ガードテストの一覧
- **同期のテストのエンジン**：決定的なシナリオは `SyncModelRuntimeTests`・`SyncModelHttpRuntimeTests`・`SyncModelSqlServerRuntimeTests`・`SyncSupportRemoteAdoSqlServerRuntimeTests`（`SyncModelEngineTransports.SqlServerOnly`・`ISyncModelTransportTests`・`SyncModelRuntimeTests.ScenarioParts_CoverEveryScenarioOncePerTransport`・`SyncModelRuntimeTests.InterruptScenarios_CoverEveryPointAndShape`・`SyncModelRuntimeTests.Family`）が流す。実 SQL Server の固有は `SyncSupportAdoSqlServerFixtureRuntimeTests`。→ `src/QuickER.Runtime.Sync/CLAUDE.generation.md`「ガードテストの一覧」
