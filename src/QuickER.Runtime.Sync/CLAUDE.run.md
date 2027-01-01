# QuickER.Runtime.Sync の詳細：実行の形・適用・差分ソース

索引は `src/QuickER.Runtime.Sync/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 段の順と適用

- 1 回の同期の段は、送信 → 取得 → 適用 → blob の写しの順。取得の上限は 1 回の取得ごとに 1 つ取り、範囲の表どうしで共有する（表ごとに取ると、前の表の上限の後に書かれた親が外れたまま、後ろの表の上限の下の子だけが降りる）。
- 適用は、外部キーの検査を切った実行の接続（「実行の接続」）の 1 つの `BEGIN IMMEDIATE` のトランザクションで、適用中の印を立てて書く（トリガーが自分の書き込みを記録しない）。中では、全部の表の削除伝搬を書き込みの前に行い、行を書き、外部キーを確かめ、表ごとの再開点を保存する（全部か無しか）。
  - 削除伝搬を書き込みの前に置かないと、消える行が持つ一意な値を書き込みが取れず、同じ適用で収束しない。
  - 一意な値の重なりは、取得した集合の中で後回しと回転（削除して入れ直す）で解く。集合の外の行をキーで読みに行く仕組みは持たない。
  - 外部キーの違反は、試行を巻き戻してから、適用の前からある違反（巻き戻した後の DB で読み直す）を除き、書いた子を保留にするか消した親を残す（主キーでない列への外部キーは、その列の値で親を引き直す）。
  - 違反の親（主キーで分かる親・列の値で引き直した親）の扱いは 1 か所の判定（`SpareParent`）で決める：その試行の削除伝搬が消した親なら残し（`keep`）、その試行で書いた親なら保留にする（`held`・打ち切りの `MissingParentTableName` は null）。後ろは、エンジンの知らない一意な列への外部キーで端末の行（同期しない表・その実行で除外した表・受信だけの実行の未送信の子）が古い値を参照しているのに、サーバーが値を変えた親を書いた形で、書かずに保留すれば違反が消える。子が参照を外した後の最初の実行で親が降りる（短所：それまで親はサーバーの内容に追いつかない。docs の既知の制限）。エンジンは子の行も同期しない表も書かない。外すと、この形の同期が "left foreign key violations it cannot explain" で毎回止まる。ガード：`table:SyncEngineFixed`（行 `unique-reference-*`）。どれにも当たらない違反が残れば説明できない違反として `InvalidOperationException`。試行の数には上限がある（200）。
  - 保留と親を残すことは同じ試行の中で推移的に閉じる：違反で保留した行があれば、その試行で書いた行（取得した行と、ServerWins で捨てる行のうちサーバーから主キーで読んで書いた行）のうち、保留した行を記述子の外部キー（`SyncTable.ParentsOf`）で参照し、その親が端末に無い行も保留にする（`HoldRowsReferringToHeldAsync`・端末に在る親は古い内容のまま残るので子を保留しない）。主キーで読んだ捨てる行の集め方は 1 つの関数（`DiscardsReadByKey`）で、書く側（`WriteRowsAsync`）と歩く側が同じ関数を通す（歩く側が取得した行だけを読むと、捨てる行の鎖は 1 試行で 1 段しか保留されない）。親を残したら、残す親が参照する、その試行の削除伝搬が消した親も残す（`KeepParentsOfKeptAsync`）。閉じないと、自己参照の鎖を 1 試行で 1 段しか保留・残せず、深さが試行の上限（200）を超える鎖で "did not settle within 200 attempts" で毎回止まる。試行の数は internal の口 `ApplyAttemptsObserved` で数えられる。
  - 保留した行（外部キーと一意な値で保留した行）がある取得は打ち切りを報告し（`SyncDownloadTruncation`・親が無いときは `MissingParentTableName`）、打ち切りがあれば、上限を取り直して再開点からもう 1 回だけ取得・適用する（2 回目は捨てる記録を渡さない）。2 回目の打ち切りは結果に残る。
  - 再開点は保留した最初の行の手前までにする。保留の行を越えて進めると、その行が二度と降りない。
  - 外部キーの検査（`ForeignKeyViolationsAsync`）は、main の全部の表を子の表として 1 つずつ `PRAGMA main.foreign_key_check(表)` で流す（表の名前は `Identifier` で引用する）。SQLite は親の列が主キーでも一意でもない外部キーを持つ表の検査を「foreign key mismatch」で断る（固有のエラーコードが無いので文言で見分ける）。断られた表が同期する表か、`main.foreign_key_list` の親に同期する表を持つ表なら、その表を名指しした `InvalidOperationException`（内側に元の例外）で止め、ほかの表は飛ばす。
    - DB 全体の検査に戻すと、端末の無関係な表 1 つで、どの同期・受信・洗い替えも止まる。全部を飛ばすと、同期する表に関わる外部キーを確かめないまま適用がコミットされる。検査する表を同期する表に絞ると、同期しない表の子が一意な列で参照する親の保留（上の `SpareParent` の後ろの形）を見落とす。
    - ガード：`table:SyncEngineFixed`（行 `fk-mismatch-unrelated-table-*`＝無関係な表を飛ばす・同期と受信だけと洗い替え × 1 回と塊の経路・引用符を含む表の名前、`fk-mismatch-unrelated-table-with-unique-reference-local-table-*`、`fk-mismatch-engine-table-*`・`fk-mismatch-referrer-via-other-fk-*`・`fk-mismatch-referrer-via-broken-fk-*`＝止めて何も適用せず、一意の索引を付けた次の実行で収束する、`unique-reference-local-table-*`）。mutation 実証済み（DB 全体の検査・同期する表への絞り込み・全部を飛ばす・全部を止める・関わりの判定から外部キーの親を外す・引用を外す、のそれぞれで赤）。断りの見分けをすべての `DbException` へ広げる変異は行では見えない（SQLite の検査がほかの理由で失敗する形を作れない）。
- 適用はローカルの Save フックを呼ばない（`ILocalRowStore` で書く）。
- 再開点は表ごとに状態の表（`quicker_sync_table`）に持ち、ローカルの行の版の列からは導かない。洗い替えも同期も再開点を書く。
- 未送信の行で表の取得を打ち切らない。未送信の行はサーバーの行で上書きせずにローカルの内容を残す（ローカルの行が無く、サーバーがそのキーを知らないときだけサーバーの行が入る）。サーバーが知らないキーで端末が作った行は、その行の手前で表の再開点を止める（越えると、ローカルの行が消えた後にサーバーの行が二度と降りない）。
- 差分 SQL の `@anchor` / `@ceiling` は NULL を取り得るため `(@anchor IS NULL OR ...)` で「制約なし」を明示し、比較相手は `CAST(@anchor AS binary(8))` へ明示キャストする（生 SQL のパラメータは型なしで、NULL が nvarchar と推論され `Implicit conversion from data type nvarchar to timestamp is not allowed.` で落ちる）。上限はサーバーの `MIN_ACTIVE_ROWVERSION()`（未コミットのトランザクションをまたいだ読み飛ばしを防ぐ）。
- ガード：決定的なシナリオ（`SyncModelRuntimeTests.Scenario_FailsExactlyAsListed`。もう 1 回の取得は行 `fk-parent-created-between-table-fetches-arrives-in-same-sync`、深い鎖は `deep-*`＝根が一意な値で保留・端末の未送信の子の下の鎖をサーバーが消す・表をまたぐ鎖）・`table:SyncEngineFixed`（試行の数が鎖の深さに依らないことは `apply-attempts-held-chain-in-chunk-depth-50-stay-constant`・`apply-attempts-held-chain-in-chunk-depth-250-stay-constant`・`apply-attempts-kept-chain-deleted-under-unsent-child-depth-50-stay-constant`・`apply-attempts-kept-chain-deleted-under-unsent-child-depth-250-stay-constant`、捨てる行の鎖は `apply-attempts-discard-chain-root-held-depth-50-stay-constant`・`apply-attempts-discard-chain-root-held-depth-250-stay-constant`・取得した行と混ざった鎖の `apply-attempts-discard-chain-with-fetched-tail-depth-50-stay-constant`＝捨てる行を子の索引に入れない・親の候補に入れない、のどちらの変異でも 3 行とも赤、塊の中の深い鎖は `chunk-deep-selfref-chain-root-in-later-chunk-settles`）・乱数の種（`SyncSupportAdoSqliteEngineRuntimeTests.RandomSeeds_ConvergeWithoutLoss`）・`SyncEngineFixedRows`（行 `refresh-and-sync-leave-nothing-to-fetch-again`・`unsent-insert-then-delete-of-unknown-key-takes-server-row-on-download`・適用が Save フックを呼ばないことは `download-does-not-run-local-save-hooks`＝行を飛ばすフックを登録しても降りた行が入り、フックの呼ばれた数が増えない）・`table:SyncEngineFixed`（行 `refresh-and-sync-leave-nothing-to-fetch-again`・`unsent-insert-then-delete-of-unknown-key-takes-server-row-on-download`・`chunk-deep-selfref-chain-root-in-later-chunk-settles`・`apply-attempts-*`・`apply-held-parent-present-locally-does-not-hold-its-children`）・`SyncModel/Random`。

## 削除伝搬

- キー全比較（サーバーの全キー集合とローカルの突合＝O(テーブル)・既定 ON・`SyncOptions.PropagateDeletes` で off）。サーバーの全キーは、削除伝搬を使う実行だけが取る。
- 適用のトランザクションの中で、全部の表について書き込みの前に流す。未送信の変更のある行と、外部キーの違反で残すと決めた親は消さない（消すとローカルの外部キーの違反になる子が残る形は、試行を巻き戻して親を残す＝「段の順と適用」）。
- ServerWins が捨てる行のうちサーバーに行の無いものは、変更だけを失い、行は削除伝搬に任せる（削除伝搬を切った実行では行が残る）。
- ガード：シナリオ `12-selfref-propagation`・`12-selfref-propagation-completes-in-one-run`・`prop-keeps-locally-referenced-rows-across-in-clause-chunks`・`dl-propagation-can-be-turned-off`・`fk-propagation-keeps-parents-of-rows-it-keeps`・`prop-*`。

## 実行の入口

- 同じ DB への実行は、プロセスの中で DB のファイルごとのロックで 1 本ずつ流す（メモリの DB はエンジンごと）。
- 実行の前に、同期する表が同期の外で空にされていないかを確かめ、空なら `SyncLocalTableEmptiedException` で断る（再開点が進んだまま空の表を受け入れると、サーバーの行が端末へ二度と降りない。洗い替えで抜ける）。
- 引数（取得の大きさが 0 以下・降ろす行の上限が 0 以下・同期しない型の除外）は、同期・送信だけ・受信だけ・洗い替えの全部の入口で、何かをする前に断る。
- `TransactionScope` の中では、どの入口も始めに断る（`RefuseAmbientTransaction`）。端末の SQLite は外のトランザクションに加わらないので、直結のサーバーへの書き込みだけが巻き戻ると、端末が「送った」と記録した変更を誰も送り直さない。`TransactionScopeOption.Suppress` の囲みの中では通る。
- ガード：`SyncEngineFixedRows`（行 `outer-transaction-refuses-every-entry`・`outer-transaction-suppressed-runs-every-entry`・`runs-on-same-database-are-serialized`・`emptied-table-refuses-every-entry`・`sync-inside-save-hook-fails-on-lock-wait-and-leaves-nothing`・`invalid-arguments-refuse-before-anything`）。

## 実行の接続

- 1 回の実行（同期・送信だけ・受信だけ・洗い替え・捨てる口）は、専用の接続（`ILocalRowStore.CreateDedicatedConnection`＝プールしない・外部キーの検査を切る）を実行の入口で 1 本だけ開き、実行の中の読み書きは全部その接続を借りる（`SyncEngine.RunConnection`）。
  - `RunExclusiveAsync` が接続を開き、開いた後の `DataSource` から実行のロックの鍵を作り、ロックを取った後にその接続を実行の本体へ渡す。本体が終わったら（正常・例外・取り消し。ロックを待っている間の取り消しも）接続を閉じてから、ロックを手放す。実行の後に接続は残らない。
  - 接続はエンジンのフィールドに持つ（ロックを取った実行だけが設定して外す。同じ DB への実行は 1 本ずつなので、1 つのエンジンで同時に走る実行は 1 つ）。`AsyncLocal` にしない（利用者の差分ソースの中へ値を流さない）。
  - 借りる口は、実行の外で呼ばれたら名指しの `InvalidOperationException`。
- 専用の接続を開く所は 2 か所だけ：実行の入口と、未送信の一覧（`GetPendingChangesAsync`＝実行のロックを取らずに実行と同時に走るので、自分の接続を開いて閉じる。実行の接続を借りると、1 本の接続を 2 つの流れが同時に使う）。
  - 開く所を増やすと、1 回の実行が開く接続が段と送る行の数に比例して増える。開くたびに、接続を開く処理・開くたびの確認の 1 文・`busy_timeout` と `foreign_keys` の PRAGMA が付き、多くの端末を並べる実行（テスト・CI）で開閉の取り合いになる。
- トランザクションの区切りは接続の持ち方に依らない：適用は 1 つの `BEGIN IMMEDIATE`、送った行ごとの決着・blob の行ごとの写し・捨てる印は、それぞれ短い `BEGIN IMMEDIATE`。
- トランザクションの外では、実行の接続に文もトランザクションも開いたままにしない（Reader・Command・`SqliteBlob` は使った範囲で破棄する）。開いているだけの接続は SQLite のロックを持たないので、実行がサーバーを待っている間、ほかの接続の書き込みは待たない。開いたままサーバーを待つと、アプリの書き込みが待ち切れずに失敗する。
- 接続をまたいで残るもの：
  - 設定：`foreign_keys = OFF` と `busy_timeout` は実行の間そのまま。エンジンはほかの接続ごとの設定を変えない。
  - 一時表：キーの表（`quicker_sync_stored_keys`）は使うたびに先に落としてから作り、使い終わったら落とす。回転の表（`quicker_sync_rotate`）は `IF NOT EXISTS` で作って接続に残し、中身は回転の終わりに表ごとに消す。どちらも適用のトランザクションの中で作るので、巻き戻せば一緒に消える。
  - 適用中の印：どれもトランザクションの中で立てて、コミットの前に戻す（例外の経路では巻き戻しで戻る）。
  - `last_insert_rowid()`：エンジンは読まない。挿入した行の保存した形のキーは、書いたキーで引き直す（`ApplyAttempt.RawKeyAsync` → `ILocalRowStore.FindStoredKeyAsync`）。番号で引くと、`rowid` という名前の列がある表で別の行に印を付け、その行の未送信の変更が送られずに、版の無い表では取得した値で上書きされ、版のある表では偽の競合になる。
  - 外部キーの検査が答えた番号：違反の行の名前（`rowid:番号`）にそのまま使い、同じ名前の列からは読まない。列から読むと、前からある違反と新しい違反が同じ名前になり、親の無い子を残したまま確定する。`WITHOUT ROWID` の表は番号が無いので名前が `?` になる（未修正。作らない形の宣言 `SyncModelNotGenerated` に載る）。
  - ガード：`table:SyncEngineFixed`（行 `row-number-*`）。mutation 実証済み。
  - 適用の試行のやり直し（外部キーの違反の後）は、巻き戻した同じ接続でトランザクションを張り直す。
- `ROLLBACK` の失敗は握りつぶして元の例外を投げ直す（適用・送信の決着・blob の写し・捨てる印）。その例外を捕まえて実行を続ける所は無いので、実行が終わって接続を閉じた時点で、残ったトランザクションは消える。実行の中で例外を捕まえて続ける所（サーバーの書き込みの失敗と競合の分類・一意な値の重なりのセーブポイントの巻き戻し）は、どれも `BEGIN IMMEDIATE` のトランザクションを開いたまま残さない。開いたまま次の `BEGIN IMMEDIATE` に届けば、SQLite が断って実行が失敗する。
- 開くたびの確認（「開くたびの確認（SyncLocalTrackingGuard）」）は、実行ごとに 1 回（実行の始め）だけ走る。実行の途中にスキーマが変わっても、その実行の中では確かめ直さない。エンジンの書き込みは適用中の印でトリガーに記録させないので、エンジン自身はトリガーに依らない。アプリの接続は開くたびに確かめるので、実行の途中に業務の表を作る・トリガーを落とすといった変更は、その後にアプリが開く接続が拾う。
- ガード：`SyncEngineFixedRows`（行 `run-connection-is-opened-once-per-run`＝同期・送信だけ・受信だけ・洗い替え・塊ごとに確定・競合の 10 の形で開く回数がちょうど 1・`run-connection-is-closed-after-failed-run`・`run-connection-list-opens-its-own-and-discard-opens-one`・`run-connection-does-not-block-other-writers-between-transactions`・`run-connection-temp-table-rotation-in-two-chunks`）・`SourceRuleTests`（規則 `sync-dedicated-connection-openers`＝テンプレートの中で専用の接続を開くメソッドの呼び出しが 2 か所・`CreateDedicatedConnection` の呼び出しが 1 か所）・`rule:sync-dedicated-connection-openers`。mutation 実証済み（実行の終わりに接続を閉じない・未送信の一覧が実行の接続を借りる・送信の決着をコミットしない・実行の中の 1 か所を開き直す形へ戻す、のそれぞれで対応する行が赤。未送信の一覧の読み取りを破棄せずに開いたままサーバーへ進むと、`run-connection-does-not-block-other-writers-between-transactions` が、別の接続の書き込みの `database is locked` で赤）。

## 版なしテーブルと後勝ちモード

- `SyncOptions.Mode`：`Versioned` 既定＝版ありだけを同期し版なしには触れない（トリガーの記録は続く）／`LastWriteWins`＝全テーブル対象・ラン全体で意味論を 1 つに統一。
- 版なしダウンロードは毎回キー昇順の全量スキャン（`SELECT TOP … WHERE key > @afterKey ORDER BY key`）。版ありは後勝ちランでも増分ダウンロードを維持する。
- 除外は 2 層：ラン単位 `SyncOptions.ExcludedEntityTypes`（記録は継続・同期しない型は `ArgumentException` で黙殺しない）と、構築時 `AddGeneratedSyncEngine(…, excludeFromSync:)`（「生成と DI」）。
- 未送信の拒否・`Force` の破棄・blob の損失の拒否・ServerWins の全破棄はいずれもランの範囲の表だけで数える。
- ガード：シナリオ `lww-downloads-versionless-table-every-run`・`lww-versioned-run-leaves-versionless-table-alone`・`lww-run-exclusion-skips-table-for-one-run`・`CodegenCaseTests` の行 `code-sync-mixed-diagram-versionless-shapes`・`exec-sync-all-versionless-descriptors`・`table:SyncTriggerGuard`（行 `di-excluded-table-gets-no-trigger-and-is-not-recorded`）。

## キーのテキスト

- 日時の主キーは Kind を落とした往復書式：`BuildFormatKey` が `DateTime.SpecifyKind(…, Unspecified).ToString("o")`、`BuildParseKey` が `SyncKeyText.WithoutDateTimeKind` を通してから読む（公開の静的クラス `SyncKeyText`）。どちらの DB も Kind を持たず読み戻した行は Unspecified なので、Kind つきのテキストは同じ行のテキストと一致しない。`DateTimeOffset` はオフセットが値の一部なのでそのまま。
- decimal の主キーは指数表記を使わない：整形・読み取りは `SyncKeyText.FormatDecimal`（`0.############################`）/ `ParseDecimal`（`NumberStyles.Float`）の 1 か所で、生成物の記述子はそれを呼ぶだけ（書式の写しを生成側に持たない）。`G29` は絶対値 1e-5 未満を `1E-06` と書き、`decimal.Parse`（`NumberStyles.Number`）が `FormatException` で止まる。
- 版なしの表のキー順ページング：`@afterKey` は生 SQL の束縛（`RawSqlMapper.BindParameters`＝文字列は nvarchar・`DateTime` は datetime2）で送られるので、文字列の主キーは `BuildServerAfterKey` が列と同じ型・同じ照合順序の値へ変換する（SQL Server の型マッパーが渡す `SqlDbTypeName` と `SqlDeclaredLength`）。varchar を nvarchar と比べると SQL_* 照合順序で ORDER BY と比較の規則が食い違い、ページの境目で行を読み飛ばす。
  - varchar・char は `CAST(CASE WHEN 1 = 0 THEN [key] ELSE @afterKey END AS varchar(n))` にする。素の `CAST(@afterKey AS varchar(n))` は DB の既定の照合順序のコードページへ変換するので、主キーの列の照合順序が違うと、表せない文字が別の文字に化ける。化けた値の大小で、行を飛ばす・進まずに止まる・同じ行を読み続ける。`CASE` は値を変えずに、列の照合順序を値へ写す。
  - datetime2・date の主キーは、`@afterKey` を主キーのテキスト形（`FormatKey`＝Kind を落とした往復書式）で束縛し（記述子の `ServerAfterKeyValue`）、SQL で `CAST(@afterKey AS datetime2(7))` にする（判定は `CSharpGenerationModelBuilder.BindsServerAfterKeyAsText`）。テキストは tick と 1753 年より前の値をそのまま運ぶ。
  - datetime・smalldatetime の主キーは `DateTime` のまま束縛する（7 桁の小数秒の文字列は datetime へキャストできない）。datetime の主キーは SQL で `CAST(@afterKey AS datetime)` にする。CAST しないと列の側が datetime2 へ広がり、datetime の読み戻した値（.003）が列の値（1/300 秒＝.0033333）より小さくなって、`>` が同じ行を返し続ける。smalldatetime の値は分ちょうどで、datetime2 へ広げても読み戻した値と等しいので CAST しない。
  - ほかの型（int・bigint・Guid・DateTimeOffset・decimal）は束縛の型が列の型に合う（`table:SyncKeyPaging` で実 SQL Server に流して確かめた）。
- 固定長の文字列の主キーは生成時に警告する（「生成の条件と診断」）。
- ガード：`SyncSupportAdoSqliteKeyTextRuntimeTests`（Kind ごとの整形・decimal の往復）・`CodegenCaseTests` の行 `probe-sync-key-text-decimal-key`（decimal の主キーの図を生成→実コンパイル→記述子を実行）・`probe-sync-key-text-decimal-order-key-scale`・`probe-sync-key-text-timespan-key`、シナリオ `25-datetime-key-utc`・`25-datetime-key-local`・`19-varchar-key-paging-skips-rows`（`SyncModelSqlServerRuntimeTests`）（mutation 実証済み）。版なしの表のキーの型ごとのページングは `SyncSupportAdoSqlServerKeyPagingRuntimeTests`（行の表 `table:SyncKeyPaging`・図 `SyncKeyFixture`・実 SQL Server。行 `datetime2-ticks-between-legacy-datetime-steps`・`datetime2-ticks-between-legacy-datetime-steps-in-pairs`・`datetime2-sub-millisecond-neighbors`・`datetime2-before-1753`・`date-before-1753`・`datetime-read-back-values` と、ほかの型の行。照合順序の行は `varchar-*-text-batch-*`・`char-*-text-batch-*`）。端末の行まで見るのは `SyncSupportAdoSqlServerKeyCollationRuntimeTests`。

## 実行が変えた行の一覧

- `SyncResult.LocalRowChanges`（`SyncLocalRowChange`＝表・キーのテキスト・理由の record）。理由は `SyncLocalRowChangeReason.DiscardedByServerWins` の 1 つ（ServerWins・捨てる口・持ち越した決定が変更を捨てた行）。(表, キー, 理由) ごとに 1 件・追加順。
- 例外で終わった `SyncAsync` は、それまでの一覧を例外の `Data[SyncEngine.LocalRowChangesDataKey]` に入れて投げ直す（例外の型は変えない）。
- ガード：シナリオ `thrown-serverwins-run-hides-settlement`・`thrown-serverwins-run-hides-settled-insert`。

## 差分ソースと HTTP

- エンジンは `ISyncServerSource<TEntity, TKey>`（再開点の後の行を `SyncChangeBatch<TEntity>`〔行＋`HasMore`〕で返す・全キー列挙・上限取得・アップロード先 `Writer`・版なし用のキー順ページング）に対してだけ動く。
- 直結実装は既存の生 SQL 面と既存 Repository だけで組む（新しい ADO コードを書かない）。
- `Writer` の型はリモート面 `IRemoteRepositoryCore<,>`（送信が使うのはネットワークを越えられる操作だけ＝直結リポジトリと HTTP クライアントが同じ位置に立てる）。
- 継続の判定はソースが返す `HasMore`（行数とバッチサイズの比較を呼び出し側で行わない）。
- HTTP 経路（`GenerateSyncSupport && GenerateRemoteServices`）：サーバー側は既存のエンドポイントグループへ同期専用の 4 本（`SyncCeiling` / `SyncChanges` / `SyncKeys`＋版なしテーブルにのみマップする `SyncPage`・操作名の正本は `RemoteSyncOperations`）。クライアントは `HttpSyncServerSource<,>`（`HttpRemoteRepositoryCore` 派生なので `Writer` は自分自身）。
  - エンドポイントは差分ソースの薄い remoting：ハンドラは DI から `ISyncServerSource<,>` を解決して呼ぶだけで意味論の実装は 1 つ。アップロードは既存の CRUD／保存エンドポイントを通る。ステートレス（再開点は毎リクエストの anchor、上限は ceiling として送られる）。
  - 上限は呼び出し側の値：`SyncCeiling` が返した値を同じパスで送り返す限りにおいてのみ再開点の保証が成立する（大きな ceiling を送ると、その下で実行中のトランザクションの行を恒久的に読み飛ばす）。
  - バッチサイズは 0 以下を 400 で拒む（上限は設けない＝取り放題を止めるのはグループの認可）。
- ガード：`SyncSupportRemoteAdoSqliteHttpSourceRuntimeTests`（アンカーの Base64 往復・400 拒否・サーバー不在）・`SyncSupportRemoteAdoSqlServerFixtureRuntimeTests`（上限の値の HTTP の往復・版の書き戻しと 409 の競合）・`CodegenCaseTests` の行 `code-sync-remote-services-emit-endpoints-and-http-sources`・`code-sync-endpoints-check-source-registration-at-mapping-time`。
