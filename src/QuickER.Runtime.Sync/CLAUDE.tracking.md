# QuickER.Runtime.Sync の詳細：ローカルの変更の記録

索引は `src/QuickER.Runtime.Sync/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## ローカルの変更の記録（SyncLocalTracking）

- ローカルの SQLite の DB の中に、同期する表の変更を記録する表とトリガーを作る部品。同期の固定のエンジンにあり、`System.Data.Common` だけで書く（ADO のドライバを参照しない）。DI の登録（`AddGeneratedSyncEngine`）が、開くたびの確認でこの部品を置く（「生成と DI」）。
- 状態の表は 3 つ（`SyncAuxiliaryNames` の前置きで始まる）
  - `quicker_sync_state`：1 行。書式の版 `format`・DB ごとの印 `db_id`・適用中の印 `applying`・次の変更の連番 `next_seq`。
  - `quicker_sync_row`：行ごと。トリガーが書く列は `table_name`・型なしの `"key"`（元の表のキーの格納値をそのまま持つ）・`dirty`・`deleted`・`blob_columns`・`change_seq`。エンジンだけが書く列は `base_version`（BLOB・NULL 可）・`known`（既定 0）・`sw_seq`（NULL 可）・`blob_owed`（既定 空文字）・`applied_version`（BLOB・NULL 可。「古い読みの書き込みの見分け」）・`owed_key`（型なし・NULL 可。行が別のキーへ移ったとき、写し待ちの列を写す元のサーバーのキー。「無制限バイナリ列」）。
  - `quicker_sync_table`：同期する表ごとに 1 行。`table_name` が主キー、`anchor`（BLOB・NULL 可）が表ごとの再開点。定数名は `SyncLocalTracking.AnchorTableName`。
- トリガーは表ごとに挿入（`_ai`）・更新（`_au`）・削除（`_ad`）と、除外した無制限バイナリ列ごとの `_b{n}`（その列の `UPDATE OF`）。名前は `quicker_sync_trg_{表}_…`。
  - どのトリガーも適用中の印が 0 のときだけ記録する。エンジンが書く行（サーバーの行の適用）を、ローカルの変更として記録しないため。
  - `ON CONFLICT` の更新は名指しした列だけを書く。エンジンだけが書く 6 列は名指ししないので、行の更新・削除・同じキーでの入れ直し・主キーの変更（古いキーの行）・無制限バイナリ列の書き込みをまたいで値を保つ。上書きすると、サーバーが知っている行を知らない行として送り直し、基準の版や戻せなかった決定の印が消える。
  - 挿入は、除外した無制限バイナリ列の名前を全部付けて記録する（同じキーで消して入れ直した行も）。
  - 主キーを変える更新は、更新後のキーの行と、古いキーの行（削除）の両方を記録する。更新後のキーの行には、除外した無制限バイナリ列の名前を全部付け（`ON CONFLICT` でも置き換える）、古いキーの行の `applied_version` を写す（移った内容はエンジンが古いキーへ入れた内容なので、版の比べ方の相手もそれにする＝「古い読みの書き込みの見分け」）。古いキーがまだサーバーから写していない列（`blob_owed`）のうち、その後この端末が書いていない列（古いキーの `blob_columns` に無い列）は、名前を付けずに写し待ちのまま新しいキーへ運ぶ：新しいキーの `blob_owed` をその列に、`owed_key` を `COALESCE(古いキーの owed_key, 古いキー)`（入れ替えの仮のキーを経ても元のキーが運ばれる）に、`blob_columns` を全部の名前からその列を除いたものにする。運ぶ列が無ければ、付け替え先の写し待ちと `owed_key` は消える。トリガーがエンジンの列を書くのは、主キーの変更の新しいキーのこの 3 列（`applied_version`・`blob_owed`・`owed_key`）だけ。
    - 名前を付けないと、端末が消したキー（サーバーが知るキー）へ移した行は更新として送られ、blob が送られずにサーバーの古い blob が残る。`applied_version` を新しいキーのまま残すと、移した行の版（古いキーのもの）を新しいキーの他者の内容と比べて ModifiedOnServer を偽に報告し、LocalWins の後は端末の blob がサーバーの古い blob に置き換わる。NULL にすると、古いキーで読んだ古い実体を付け替えて保存した行を見逃す（比べた結果は `table:SyncEngineFixed` の行 `stale-entity-saved-after-download-then-key-moved-onto-locally-deleted-key-collect-reports-modified-on-server` が赤・`stale-entity-fresh-read-saved-then-key-moved-onto-locally-deleted-key-is-not-a-conflict` が緑）。
    - 写し待ちを運ばないと、写しがまだの行（降ろしたときの blob の写しが落ちた行・版のガードを外した上書きの後の行）を動かしたとき、端末の代わりの値（空か前の blob）が動かした行の中身として送られ、サーバーの blob を空か古い値で上書きする（夜間の種 555・763）。端末が書いた列まで運ぶと、端末の書いた blob を送らずに元のキーから写す。
    - 端末で 2 行の主キーを入れ替えると、上げる 2 つの更新は一意な値を入れ替えるので、どちらも UniqueValueTakenOnServer で断られる（「送信」の巡の規則のとおり。版の競合にはしない）。
  - 無制限バイナリ列の更新は、その列の名前を重複なく `blob_columns` へ足す。記録のたびに連番が進む。
    - 同じ文が主キーも変える更新（`UPDATE … SET key = …, payload = … WHERE …`）では、その列の名前を古いキーの `blob_columns` にも足す（古いキーの行の状態が無ければ何もしない）。1 つの文の書き込みを「列を書いてから別の文でキーを変える」2 つの文と同じ状態にし、主キーの変更のトリガーが書いた列を写し待ちとして運ばない。SQLite は列のトリガー（`_b{n}`）を更新のトリガー（`_au`）より先に流すが、順が逆でも、列のトリガーが新しいキーの `blob_columns` に名前を足し、エンジンの写しは書いた列を写さず送るので、端末の書いた blob が届く。
    - 足さないと、写し待ちの列を持つ行の主キーと列を 1 つの文で変えたとき、新しいキーが「写し待ち・送らない」になり、次の blob を運ぶ同期が競合なしにサーバーの元のキーの blob で端末の書いた blob を上書きする（4 回目の効果測定の 4A1・区切り e の退行）。
    - トリガーの定義が変わったので、前の版のトリガーを持つ端末の DB は、開くたびの確認が張り直す（`table:SyncTriggerGuard` の行 `blob-trigger-of-previous-definition-is-repaired`）。
    - 主キーの変更のトリガーの 1 文目の「キーが変わったとき」の `blob_columns` の枝は、2 文目が新しいキーの `blob_columns` を必ず書き直すので読まれない（同値の変異。整理の候補）。
- `blob_columns` に入れる名前は、アクセサの名前（記述子の `UnboundedBinaryColumnNames`＝プロパティの名前）。トリガーの `UPDATE OF` に使うのは DB の列名（`LocalUnboundedBinaryColumnNames`）。2 つは同じ並び・同じ数で、数が違えば `TriggersFor` が断る。
- 記述子の `Local*` の 3 メンバー（`LocalTableName`・`LocalKeyColumnName`・`LocalUnboundedBinaryColumnNames`）は引用していない生の名前で、トリガーの SQL が自分でクォートする。同期する表は `main` にある（スキーマ修飾の表は生成時に外す＝「生成の条件と診断」）。
- `Ensure` は 1 つの `BEGIN IMMEDIATE` の中で、状態の表を無ければ作り、表ごとに今のトリガー（その表に付いた、名前が前置きで始まるもの）を期待と比べ、違えば落として張り直す。DB に無い表は飛ばす。一覧に無い表のトリガーには触らない。
  - **張る前に、キーの列と除外した無制限バイナリ列が表にあることを確かめる**（`pragma_table_info` で `main` の表の列を読む）。無ければ何も変えずに、表・無い列・戻し方を名指しした例外にする。SQLite の `CREATE TRIGGER` は列を検査しないので、確かめずに張ると、張るときは成功し、その表への書き込みがすべて `no such column` で失敗する。
  - 状態がそろっているかの読み取りだけの判定（`HasExpectedState`）は、3 つの表・状態の表の 1 行・各表の期待のトリガーを見る。
  - 状態の表の列は足さない（列の足りない表を持つ DB の振る舞いは「既知の限界」）。
- 期待の定義のハッシュ（開くたびの確認の鍵）は、状態の表 3 つの `CREATE` の文・初期の 1 行の文・期待のトリガーの文から作る。状態の表の形が変わると鍵が変わり、覚えた結果が古い形のまま使われない。
- 記録しないもの：`REPLACE`（`INSERT OR REPLACE`・`UPDATE OR REPLACE`）が一意制約で消す別の行の削除。`recursive_triggers` が切のとき、SQLite が削除のトリガーを発火させない。
- トリガーの記録では、保存が DB から消した行だけが削除として記録に残る（グラフ保存の、書かれなかった新しい子の DELETE はどの行にも当たらず、トリガーが発火しない）。
- ガード：`SyncSupportAdoSqliteTriggerRuntimeTests` が行の表 `SyncTriggerRecordingRows`（影響の地図の名前 `table:SyncTriggerRecording`）を流す・`table:SyncTriggerRecording`（行 `applying-within-transaction-is-not-recorded`・`primary-key-change-int`・`primary-key-change-blob-*`・`primary-key-change-owed-blob-*`〔文の組み立て方の水準＝キーと blob を 1 つの文を含む〕・`delete-then-reinsert-without-blob-write-names-all-blob-columns`・`graph-save-removed-parent-with-new-children-records-only-deleted-rows`・`graph-save-through-untracked-parent-records-only-tracked-child`）・`SyncModel/Config`（水準 `GraphRemoveParentWithNewChild`・`GraphViaExcludedParent`）・`rule:sync-auxiliary-names-in-template`（`CREATE TABLE` を 3 つ以上読めていること）。主な行は `int-key-insert`・`primary-key-change-int`・除外 blob のある品目の主キーの変更 `primary-key-change-blob-to-new-key-names-all-blob-columns`・`primary-key-change-blob-onto-locally-deleted-key-names-all-blob-columns`・`primary-key-change-blob-swap-through-temporary-key-names-all-blob-columns`・写し待ちを運ぶ行 `primary-key-change-owed-blob-to-new-key-carries-owed-from-old-key`・`primary-key-change-owed-blob-onto-locally-deleted-key-carries-owed-from-old-key`・`primary-key-change-owed-blob-swap-through-temporary-key-carries-original-key`・端末の書いた列は運ばない行 `primary-key-change-owed-blob-written-before-move-to-new-key-names-blob`・`primary-key-change-owed-blob-written-before-move-onto-locally-deleted-key-names-blob`・`primary-key-change-owed-blob-written-before-swap-names-blob`・付け替え先の写し待ちが消える行 `primary-key-change-blob-onto-key-owing-its-own-blob-drops-that-owed-copy`（主キーの変更の行は生成の関数 `SyncTriggerRecordingRows.PrimaryKeyChangeRows`＝付け替えの形 4〔新しいキー・端末が消したキー・仮のキー経由の入れ替え・2 行を 1 つの文〕× 写し待ち 2 × 文の組み立て方 4〔キーだけ・blob の後にキー・キーと blob を 1 つの文・キーの後に blob〕の 28 行。今の名前の行はそのセル）・エンジンの列を保つ行 `engine-columns-kept-by-update`・`engine-columns-kept-by-delete-then-reinsert`・`engine-columns-kept-on-old-key-by-primary-key-change`・`engine-columns-kept-by-blob-write`・`stream-write-names-blob-column`・`delete-then-reinsert-without-blob-write-names-all-blob-columns`・`applying-within-transaction-is-not-recorded`・`cascade-delete-and-set-null`・`graph-save-removed-parent-with-new-children-records-only-deleted-rows`・`graph-save-through-untracked-parent-records-only-tracked-child`。張る前の列の確かめは `table:SyncTriggerGuard`（行 `key-column-renamed-refuses-open-until-renamed-back`）。生成の行は `CodegenCaseTests` の行 `exec-sync-quoted-names-local-tracking-records-on-sqlite`（引用符を含む名前でも記録する）。名前の前置きは規則 `sync-auxiliary-trigger-names-in-template`。1 つの文でキーと blob を変えた行が blob を運ぶ同期で届くことは `table:SyncEngineFixed` の行 `rekey-*-delivers-*`（写し待ち 2 × 文の組み立て方 4）と同期のモデルの行 `rekey-*-with-blob-in-one-statement-uploads-device-blob-*`（全転送）が見る。mutation 実証済み（列のトリガーが古いキーにも足す文を止める＝直す前の形で 17 行が赤・適用中の印の条件を外す・連番を進めない・主キーを変える更新の古いキーを削除として記録しない・挿入し直しで無制限バイナリ列の名前を付け直さない・張る前に列を確かめない・トリガーの `ON CONFLICT` がエンジンの列を上書きする）。

## 記録させずに書く（SyncLocalTracking.WriteUntrackedAsync）

- `SyncLocalTracking.WriteUntrackedAsync(connection, write, cancellationToken)` は、開いた接続（トランザクションの外）を受け取り、その接続の 1 つのトランザクションの中で、適用中の印を立てる → `write(connection, ct)` → 印を戻す → コミット、を流す。トリガーは印が立っている間は記録しないので、`write` が書いた行は未送信にならず、前からある記録（未送信の行・エンジンの列・変更の連番）も変わらない。
  - 最初の文は `BEGIN`（ロックを取らず待たない）で、次の「印を立てる `UPDATE`」が書き込みのロックを取る（ほかの書き手を接続の `busy_timeout` まで待つ）。`BEGIN` が失敗するのは接続がすでにトランザクションの中のときだけなので、入れ子と利用者のトランザクションの中の呼び出しを、ドライバの例外の文を読まずに `InvalidOperationException` で名指しできる（同期の固定の側は ADO のドライバの型を参照しない）。このとき利用者のトランザクションには触らない。
  - 印はコミットの前に戻すので、ほかの接続から印が 1 に見えることは無い（ほかの接続の読み取りは待たずにコミットの前の内容を読み、書き込みはコミットまで待ってから通り、記録される）。
  - 入口は、印が 0 でないことを理由に断らない。書き込みのロックを持った後に見える印の 1 は、コミットされて残ったものだけなので、立てて戻せば直る。
- **どの出口でもトランザクションを終わらせる**：`write` の例外・取り消し・印を立てる文の失敗（ロック待ちの時間切れ）・コミットの失敗のどれでも、`ROLLBACK` を試みてから元の例外を投げ直す（`ROLLBACK` の失敗は元の例外を隠さない）。印を戻す文・`COMMIT`・`ROLLBACK` は `CancellationToken.None` で流す。
  - 理由：Microsoft.Data.Sqlite は、SQL の `BEGIN` で始めたトランザクションを、接続を閉じても巻き戻さない。プールの接続は、トランザクションと書き込みのロックを持ったままプールへ戻り、ほかの接続の書き込みが `database is locked` で失敗し、次にその接続を借りた処理はそのトランザクションの中で動く。
  - 残る限界：`ROLLBACK` 自体が失敗したプールの接続と、`write` の中で閉じられたプールの接続は、トランザクションとロックを持ったままプールへ戻る。`write` が接続を閉じたら `InvalidOperationException` で知らせる。その接続を次に開くのが開くたびの確認で包んだ接続ファクトリなら、確認が巻き戻す（「開くたびの確認（SyncLocalTrackingGuard）」）。プールしない接続（`ILocalRowStore.CreateDedicatedConnection`）は、閉じればロックを手放す。
- 状態の表が無い DB（印を立てる文が DbException で失敗し、その表が無い）は、生の DbException でなく InvalidOperationException（"not set up"）で断る。状態の表に行が無い DB と同じ扱い。ガード：`table:SyncEngineFixed`（行 `untracked-write-refuses-closed-connection-and-missing-tracking`）。
- `write` の中の制約（XmlDoc に書いてある）：渡された接続だけで書く（SQL か `ILocalRowStore`）。生成の Repository・`ISqlExecutor` は自分の接続を開くので、ロック待ちで失敗する。トランザクションを始めない・終わらせない（セーブポイントは可）・接続を閉じない・この API と同期を呼ばない。外部キーの検査は渡した接続の設定のまま。
- `DbTransaction`（`connection.BeginTransaction()`）の形にしない：中のコマンドがどれもトランザクションを持つ必要があり、接続だけを受け取る `ILocalRowStore` と、`write` の中の素の SQL が動かない。
- ガード：`SyncEngineFixedRows`（影響の地図の名前 `table:SyncEngineFixed`）の行 `untracked-write-is-not-recorded-and-keeps-earlier-records`・`untracked-write-that-throws-leaves-nothing-and-no-transaction`・`untracked-write-cancelled-leaves-nothing-and-no-transaction`・`untracked-write-holds-off-other-writers-until-commit`・`untracked-write-through-repository-fails-on-lock-wait`・`untracked-write-refuses-connection-in-transaction-and-nested-call`・`untracked-write-refuses-closed-connection-and-missing-tracking`・`untracked-write-clears-applying-flag-left-set`・`untracked-write-closed-pooled-connection-is-rolled-back-on-next-open`。生成の行は `CodegenCaseTests` の行 `exec-sync-quoted-names-local-tracking-records-on-sqlite`（生成し直したコードの API が、書いた行を記録せず、印を 0 に戻す）。同期のモデルの端末は、記録しない書き込みをこの API で流す（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「判定役の継ぎ目・台帳・実行ごとの照合」）。mutation 実証済み（失敗の出口で巻き戻さない・巻き戻しを呼び出し側の取り消しのトークンで流す・印を立てない・印を戻さずにコミットする・トランザクションの中の接続を名指しで断らない・関数の中で閉じた接続を確かめない・状態の表の行を確かめない）。

## 利用者のトリガー

- `quicker_sync_state` の列 `applying` は利用者に公開した契約：エンジンが書く間（同期・洗い替えの適用と `WriteUntrackedAsync`）だけ 1 で、ほかは 0。利用者は同期する表のトリガーに `WHEN (SELECT applying FROM quicker_sync_state) = 0` を付けて、端末の書き込みにだけ動かせる（docs の双方向同期の節）。契約はテンプレート（`_10`）の XmlDoc にも書く。列の名前・意味を変えると、利用者のトリガーが黙ってエンジンの書き込みでも動く（破壊的変更）。
- 開くたびの確認と張り直しが触るのは、名前が前置き `quicker_sync_trg_`（`SyncAuxiliaryNames`）で始まるトリガーだけで、利用者のトリガーは落とさない。
- 1 回で全部の道でも塊ごとに確定する経路でも、エンジンの適用の書き込みは印が 1 の間に流れる。
- ガード：`table:SyncEngineFixed`（行 `user-trigger-reads-applying-flag-single-route`・`user-trigger-reads-applying-flag-chunked-route`＝印を読むトリガーは降ろした行で動かず端末の書き込みで動き、印を読まないトリガーはどちらでも動き、同期の後も利用者のトリガーが残る）。mutation 実証済み（`SetApplyingAsync` がいつも 0 を書くと 2 行を含む 101 行、確認が前置きを見ずに全部のトリガーを落とすと 2 行を含む 5 行が赤）。

## 開くたびの確認（SyncLocalTrackingGuard）

- 接続が開いたときに、トリガーがそろっているかを確かめ、違えば張り直す部品。`ObservedSqlConnectionFactory(inner, new SyncLocalTrackingGuard(tables).OnStateChange)` の形で組む（`ObservedSqlConnectionFactory` は SQLite の固定の側の汎用の包みで、同期を知らない。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリを包む型（ObservedSqlConnectionFactory）」）。DI の登録（`AddGeneratedSyncEngine`）がこの形でローカルの接続ファクトリを包む（「生成と DI」）。
- 3 段で確かめる
  - 速い道：1 文で `schema_version` と `db_id` を読み、覚えた組と同じなら終わる。
  - 2 段目：読み取りのトランザクションで、`schema_version` を最初に読んでから比べる（読んだ版と比べた状態を同じスナップショットにする）。比べるのは、状態の表 3 つ（再開点の表 `quicker_sync_table` を含む）・状態の表の 1 行・各表の期待のトリガー。書き込みのロックを取らないので、読み取り専用の接続も、そろっていれば通る。
  - 3 段目：`Ensure` と同じ張り直し。コミットの前に組を読んで覚える。
- 覚える場所は型の静的な表で、鍵は開いた後の `DataSource` と期待の定義のハッシュ。`DataSource` が空（メモリの DB）は覚えず、開くたびに 2 段目へ入る。
  - 鍵に `db_id` の組を使う理由：`schema_version` だけだと、同じパスの DB のファイルが別の物に差し替わっても同じ値になりうる。
  - 鍵に定義のハッシュを含める理由：同じ DB に、同期する表の集合が違う 2 つのガードが向きうる。
  - インスタンスでなく静的に覚える理由：包む接続ファクトリが scoped・transient で登録されると、インスタンスごとに確かめ直すことになる。
- 失敗したら、**接続を閉じてから**例外を投げ、覚えた値は進めない（`StateChange` のハンドラが投げるだけだと、例外が出たのに接続が開いたまま残る）。`InvalidOperationException` でない例外は `InvalidOperationException` で包み（元の例外は InnerException）、取り消し（`OperationCanceledException`）は包まずに投げる（XmlDoc の約束＝呼び出し側が受ける型を 1 つにする。4 回目の効果測定の 4A8）。
  - 速い道の読み取りも同じ try の中に置く（DbException 以外の例外＝状態の表の値の型違いなどでも、接続を閉じてから包んで投げる）。ガード：`table:SyncTriggerGuard`（行 `state-flag-of-wrong-type-on-fast-path-closes-connection`・`cancellation-during-check-is-not-wrapped-and-closes-connection`）。
- 2 段目に入る前に、残ったトランザクションを静かに巻き戻す（`RollBackLeftoverTransaction`。トランザクションが無ければ失敗して何も変えない）：プールの接続がトランザクションの途中で閉じられて戻っていると、覚えていない確認（表の集合の違うガード・DB を差し替えた後）の 2 段目は自分の `BEGIN` を断られ、開けない。ガード：`table:SyncEngineFixed`（行 `untracked-write-closed-pooled-connection-is-rolled-back-by-full-check-of-other-guard`）。
- 残った適用中の印を戻す：確認がそろったと答えた後（3 段のどれでも）、状態の表の印が 0 でなければ `UPDATE … SET applying = 0 WHERE applying <> 0` で戻す。
  - エンジンと `WriteUntrackedAsync` は印を 1 つのトランザクションの中で立てて戻し、開いているトランザクションの印はほかの接続からは見えない（戻さないし、書き込みのロックも待たない）。開いたばかりの接続から印が 1 に見えるのは 2 つの場合だけ。
    - 印を戻さずにコミットされた（`write` が自分でコミットした・生成の外の何かが立てた）。
    - プールの接続が、そのトランザクションの途中で閉じられてプールへ戻っていた（`write` が接続を閉じた・`ROLLBACK` が失敗した）。印はその接続の残ったトランザクションの中にあり、トランザクションは書き込みのロックを持ったまま。
  - 印を見たら、先に `ROLLBACK` を試み（残ったトランザクションが無ければ失敗して何も変わらない）、読み直してまだ 1 のときだけ戻す文を流す。`ROLLBACK` を挟まないと、残ったトランザクションの中で印を 0 に書くだけになり、トランザクションとロックが残り続ける。
  - 残っていた間の書き込みは記録されておらず、取り戻せない。戻した後の書き込みは記録される。
  - 印は速い道の 1 文で一緒に読む（文の数は増えない）。戻す文は書き込みのロックが要るので、張り直しと同じ形で失敗する（接続を閉じてから `InvalidOperationException`。読み取り専用の接続も同じ）。
  - 戻さないと、端末のどの書き込みも記録されないまま、同期が何も送らずに成功し続ける。
  - ガード：行の表 `SyncTriggerGuardRows` の行 `applying-flag-left-set-is-cleared-on-fast-path-open`・`applying-flag-left-set-is-cleared-after-full-check`・`applying-flag-left-set-is-cleared-after-repair`・`applying-flag-left-set-lock-timeout-closes-connection-and-is-cleared-after-rollback`・`applying-flag-left-set-refuses-read-only-open`・`applying-flag-inside-open-transaction-does-not-block-open` と、`SyncEngineFixedRows` の行 `untracked-write-closed-pooled-connection-is-rolled-back-on-next-open`（プールに残ったトランザクションの巻き戻し）。mutation 実証済み（印を戻さない・速い道でしか戻さない・戻す文を開くたびに流す・プールに残ったトランザクションを巻き戻さない）。
- 診断の値（`FullCheckCount`・`RepairCount`）は internal で、公開の面に出さない。
- 限界
  - 確認が走るのは、包んだ接続ファクトリが返した接続だけ。ほかの道で開いた接続（自前の `ISqlExecutor` が開く接続・生成の外の接続）では走らない（トリガーが張ってあれば記録はされる）。
  - 表を作り直した後、次に包んだ接続を開くまでの間の外の書き込みは記録されない。
  - 同じ DB から分かれた 2 つの写しが、同じ `schema_version` まで進んで入れ替わると、プロセスを起動し直すまで見つけない。
- ガード：`SyncSupportAdoSqliteTriggerRuntimeTests` が行の表 `SyncTriggerGuardRows`（影響の地図の名前 `table:SyncTriggerGuard`）を流す。主な行は `nothing-happens-hundred-opens-stay-on-fast-path`・`one-trigger-dropped-is-repaired`・`database-file-replaced-is-found-and-put-in-place`・`database-file-replaced-by-database-with-state-tables-is-found-by-database-id`（置き換えを DB ごとの印だけで見分ける形）・`anchor-table-dropped-is-recreated`（再開点の表だけ落とすと 2 段目で足りないと答えて作り直す）・`guards-with-different-table-sets-keep-each-other`・`lock-timeout-closes-connection-and-recovers-after-rollback`・`read-only-connection-opens-when-in-place`・`in-memory-database-is-checked-every-open`・`key-column-renamed-refuses-open-until-renamed-back`。mutation 実証済み（速い道が DB ごとの印を見ない・失敗のときに接続を閉じない・読むだけの確かめが比べない・覚える鍵に定義のハッシュを入れない）。

## 図で同期の対象にしない表の片付け

図の印で同期から外した表（生成の `DiagramExcludedTableNames`）は、前の生成が張ったトリガーと記録した状態を開くたびの確認が落とす。`excludeFromSync` の表は落とさない。

- 外す道は 3 層で、片付けるのは図の印の層だけ。
  - 図の印：生成時に外す（記述子もトリガーも作らない）。どの構成でも同期しないと決めた表なので、残り物を落とす。
  - `excludeFromSync`：ある構成だけで外す。同じ DB をほかの構成が同期しているかもしれないので、前の登録のトリガーを残す（記録は続くが送られない）。
  - `SyncOptions.ExcludedEntityTypes`：1 回の実行だけで外す。トリガーは記録を続け、次の対象の実行が送る。
- ガード（`SyncLocalTrackingGuard(tables, diagramExcludedTableNames)`）の 2 つめの引数は省略できない。ガードを組むのは `AddGeneratedSyncEngine` の 1 か所で、`AddGeneratedSyncSupport` はそれを呼ぶ。
- 2 段目（`SyncLocalTracking.HasExpectedState`）は、落とす表に名前が `quicker_sync_` で始まるトリガーか、`quicker_sync_row`・`quicker_sync_table` の行があれば「そろっていない」と答え、3 段目（`EnsureExpected`）が同じ書き込みのトランザクションの中でトリガーと 2 つの表の行を消す。未送信の変更も消える（その表をもう送らないため。後でまた同期すると、サーバーの内容から始まる）。
  - トリガーは `tbl_name` を大文字小文字を区別せずに引き、名前の前置きも大文字小文字を区別しない。状態の表の行も `COLLATE NOCASE` で消す。SQLite は `tbl_name` に `CREATE TRIGGER` で書いた綴りを残すので、序数で引くと別の綴りで張った残りを落とさない。
  - 前置きで始まらないトリガー（利用者が張ったもの）は落とさない。
  - 覚える鍵の定義のハッシュ（`DefinitionHash`）は落とす表の名前を含む。表の集合が同じで落とす表だけ違うガードが互いの「そろっている」を使わない。
  - 印の表がローカルの DB に無ければ何もしない。名前がスキーマ修飾の印の表は main の表でなくトリガーを張れないので、落とす表に数えない（`CSharpSyncFlaggedTableModel.DropsLocalTracking`）。
- 壊すと：印を付ける前に同期していた表のトリガーが残り、送られない記録が溜まり続け、状態の表の行が後で同じ名前の表を同期し直したときの判定を狂わせる。`excludeFromSync` の表まで落とすと、同じ DB を同期しているほかの構成の未送信の変更が消える。
- ガード：`table:SyncTriggerGuard`（行 `guards-with-different-table-sets-both-drop-flagged-triggers`＝表の集合の違う 2 つのガードがどちらも別の綴りの残りを落とす・`di-diagram-flagged-table-gets-no-trigger-and-is-not-recorded`・`di-diagram-flagged-table-leftover-triggers-are-dropped`〔`excludeFromSync` の表の未送信は残る〕・`di-diagram-flagged-table-rows-referring-to-scope-refuse-refresh`・`di-excluding-diagram-flagged-type-is-refused`）・`CodegenCaseTests` の行 `exec-sync-flagged-table-triggers-and-state-rows-dropped-on-open`・`exec-sync-flagged-names-in-definition-hash-repair-leftover-rows`・`exec-sync-flagged-types-refused-in-exclusions`。mutation 実証済み（登録が空の名前を渡す・`excludeFromSync` の名前も落とす・印の型の断りを飛ばす・トリガーの引き当てを大文字小文字を区別する・状態の行の削除を大文字小文字を区別する）。
