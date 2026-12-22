# GeneratedRuntime の詳細：同期のトリガーのテスト

索引は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 同期のトリガーのテスト

- ローカルの変更の記録（`SyncLocalTracking`）と開くたびの確認（`SyncLocalTrackingGuard`）は、`SyncSupportAdoSqliteTriggerRuntimeTests`（Theory 2 本・コンテナなし）が 2 つの行の表を 1 行ずつ流して確かめる。仕組みの正本は `src/QuickER.Runtime.Sync/CLAUDE.md`「ローカルの変更の記録（SyncLocalTracking）」「開くたびの確認（SyncLocalTrackingGuard）」。
  - 行の表は「同期のトリガーの記録」（`SyncTriggerRecordingRows`・影響の地図の名前 `table:SyncTriggerRecording`）と「同期のトリガーの確認」（`SyncTriggerGuardRows`・`table:SyncTriggerGuard`）。端末の組み立ては `SyncTriggerHarness`（SyncModelFixture・SyncFixture・SyncVoFixture の 3 つのフィクスチャの SQLite の側）。
  - 記録の表には、除外 blob のある品目の主キーの変更で新しいキーを全部の除外 blob の列つきで記録する行が 3 本ある（`primary-key-change-blob-to-new-key-names-all-blob-columns`・`primary-key-change-blob-onto-locally-deleted-key-names-all-blob-columns`・`primary-key-change-blob-swap-through-temporary-key-names-all-blob-columns`）。写し待ちの blob を持つ品目の主キーの変更の行は 7 本（3 形 × 付け替えの前の端末の書き込みの有無の `primary-key-change-owed-blob-*` と、写し待ちのあるキーへ動かす `primary-key-change-blob-onto-key-owing-its-own-blob-drops-that-owed-copy`）で、写し待ちは記録つきでなく行の状態を直接入れて作り、新しいキーの `blob_columns`・`blob_owed`・`owed_key` を表明する（入れ替えは仮のキーを経ても元のキーを受け取る）。
  - 行の数は記録の表が 84 行・確認の表が 56 行（うち DI の登録の行 `di-*` が 16 行）。記録の表の主キーの変更の行は生成の関数 `SyncTriggerRecordingRows.PrimaryKeyChangeRows`（付け替えの形 4 × 写し待ち 2 × 文の組み立て方 4、2 行を 1 つの文の形は 2 つの 28 行）。確認の表には、前の版の除外 blob のトリガーを持つ DB を張り直す行 `blob-trigger-of-previous-definition-is-repaired` がある。速い道の読み取りが DbException 以外で失敗しても接続を閉じる行 `state-flag-of-wrong-type-on-fast-path-closes-connection` がある。表の集合の違う 2 つのガード（狭いほうは図の印の表を落とす表に持つ）を同じ DB に開き、どちらの開く処理も外から残した別の綴りの印の表の残りを落とす行 `guards-with-different-table-sets-both-drop-flagged-triggers` がある（外からの変更で `schema_version` が変わるので、どちらも覚えた組と違って 2 段目へ入る）。
  - 確認の表の DI の登録の行（`SyncTriggerGuardDiRows.cs`）は、生成の `AddGeneratedSyncEngine` を SyncFixture の SQLite の端末で確かめる。行の手 `Open` の中でサービスの登録を組み（プロバイダはスコープを検査する）、そのコンテナで開いた接続・書き込み・エンジンの実行を表明する（行のガードは使わないので回数の増え方は 0 で、Repository の書き込みと速い道の共通の表明は掛けない。DB のファイルの共通の表明は、登録が接続を開いてトリガーを張る行だけに掛ける）。
    - 登録が接続ファクトリを包む：keyed の登録では keyed の接続ファクトリが確認つきの包みになり、keyed の Repository の書き込みと生 SQL の書き込みがどちらも行の状態の表に残る（同じコンテナのサーバーの側の登録は包まない＝`di-keyed-registration-records-repository-writes`）。キーなしの登録も同じ（`di-unkeyed-registration-records-repository-writes`）。Repository の登録の後にインスタンスで登録し直した接続ファクトリは、そのインスタンスを内側にして包まれ、シングルトンのままどのスコープでも同じ包みが返る（`di-instance-registered-connection-factory-is-wrapped`）。
    - docs の端末だけのモードの登録（"server" にも端末の DB を登録し、"server" の接続ファクトリを "local" の包みへ向け直す）を写した行：トリガーの無い DB へ "server" の Repository が書いた行と、トリガーを外で落とした後に "server" の実行器が書いた行が、どちらも行の状態の表に残る（`di-local-only-server-key-writes-through-local-factory`）。向け直しを外すと、最初の表明が状態の表の無い DB で例外になり、状態の表を "local" の接続で先に作っておいても 2 つめの表明が記録 0 件で赤になる。向け直しを `AddGeneratedSyncEngine` の後へ移しても緑（docs のとおり）。
    - 除外：`excludeFromSync` に渡した表にはトリガーを張らず、その表への書き込みは記録されない（`di-excluded-table-gets-no-trigger-and-is-not-recorded`）。除外した表の行が範囲の表の行を参照していると、DI から引いたエンジンの洗い替えは `SyncRefreshScopeException` で断る（`di-excluded-table-rows-referring-to-scope-refuse-refresh`）。
    - 登録の断り：同期する型でない除外（`di-unknown-exclusion-is-refused`）と全部の除外（`di-excluding-everything-is-refused`）は `ArgumentException`、ローカルの接続ファクトリをそのキーで登録する前の呼び出しはキーを名指しした `InvalidOperationException`（`di-no-local-connection-factory-is-refused`）、`AddGeneratedSyncEngine` の後で同じキーの接続ファクトリを登録し直したコンテナからエンジンを引くと名指しの `InvalidOperationException`（`di-connection-factory-registered-after-sync-engine-is-refused`）。
    - 業務の表が 1 つも無い DB では、包んだ接続ファクトリの最初の接続で状態の表だけができ、次に開く接続からトリガーが在って書き込みが記録される（`di-tables-created-on-first-connection-are-recorded-from-next-connection`）。DI から引いたエンジンの同期でローカルの新しい行が上がりサーバーの新しい行が降り、除外した表のサーバーの行は降りず、行を飛ばすローカルの Save フックがあっても降りた行は入りフックは呼ばれない（`di-sync-through-registered-engine-uploads-and-downloads`）。
    - 図の同期の対象にしない印（SyncFixture の sync_drafts＝sync_orders の子・sync_settings＝独立）：印の表にトリガーを張らず、直接の書き込みも、同期する親のグラフ保存が一緒に書いた印の子も記録しない（`di-diagram-flagged-table-gets-no-trigger-and-is-not-recorded`）。`excludeFromSync` の登録でも、印の表に外から残した前置きのトリガー（別の綴りの名前と `ON SYNC_SETTINGS` を含む）・行の状態・再開点を次に開く接続が落とし、利用者のトリガーと `excludeFromSync` の表の未送信の記録は残す（`di-diagram-flagged-table-leftover-triggers-are-dropped`）。印の表の行が範囲の表を参照する洗い替えは断る（`di-diagram-flagged-table-rows-referring-to-scope-refuse-refresh`）。印の型を `excludeFromSync` に渡すと型を名指しして断る（`di-excluding-diagram-flagged-type-is-refused`）。残りの数え方は `SyncTriggerHarness.CountLeftoversAsync`（`tbl_name` と状態の表を大文字小文字を区別せずに数える。序数で引く `ReadTriggerNamesAsync` は別の綴りの残りを見落とす）。
  - 記録の表には、グラフ保存が DB から消した行だけを削除として記録する行（`graph-save-removed-parent-with-new-children-records-only-deleted-rows`＝消す親の下のキーの無い新しい子と、キーを持つ新しい版なしの子は記録に無い）と、トリガーを張らない親の表のリポジトリのグラフ保存が同期する子だけを記録する行（`graph-save-through-untracked-parent-records-only-tracked-child`）がある。
  - 記録の表には、行ごとの状態の表のエンジンだけが書く 4 列（`base_version`・`known`・`sw_seq`・`blob_owed`）を、更新・削除して入れ直す・主キーの変更（古いキー）・無制限バイナリ列の書き込みの後も保つ行（`engine-columns-kept-by-*`）がある。
  - 確認の表には、再開点の表（`quicker_sync_table`）だけを落としたときに 2 段目で足りないと答えて作り直す行（`anchor-table-dropped-is-recreated`）がある。
  - 確認の表には、コミットされて残った適用中の印の行が 6 本ある（`applying-flag-*`）：速い道・2 段目の後・張り直しの後のどれでも、その開く処理が印を 0 に戻す（`applying-flag-left-set-is-cleared-on-fast-path-open`・`-after-full-check`・`-after-repair`）／書き込みのロックを取れなければ接続を閉じて断り、後で開けば戻す／読み取り専用の接続は断る／開いたままのトランザクションの中の印は、開く処理を待たせない（`applying-flag-inside-open-transaction-does-not-block-open`）。
    - 戻す 3 行は、行のガードで 1 回だけ開いた直後に、包んでいない接続で印を読む（行の手 `Open` を差し替える）。共通の表明（その後の Repository の書き込みが記録される）より後で読むと、その書き込みの接続が速い道で印を戻してしまい、2 段目・張り直しの後に戻さない壊し方が緑のまま通る。
- 記録の表の共通の表明
  - 張った直後：初回の `Ensure` は渡した表を全部返し 2 回目は空・状態の表は 1 行・トリガーは渡した表にだけ付く・記録は空。
  - 手の後：記録が期待の並びと一致する・連番が並びの順に厳密に増えて `next_seq` より小さい・適用中の印は 0 のまま・触らなかった前準備の行は記録に無い・記録したキーで元の表を引き直せる。
- 確認の表の共通の表明
  - 次に開く処理が速い道か 2 段目か・張り直しの回数がどう増えるか。
  - 失敗するとき：例外の型と文の断片・接続が Closed・スキーマが開く前と同じ。
  - 成功するとき：トリガーが `TriggersFor` と一致し状態の表に 1 行・その後の書き込みが記録に残る・もう一度開くと速い道。
- 行に固めていないもの：同時に開く 2 つの接続の回数（範囲で期待する）。
- 観測どおりに固めたもの：カスケードの記録の順（孫の削除 → 子の削除 → 子の NULL 化 → 親の削除）・`VACUUM` の後は 2 段目に入る・`Data Source=:memory:` は開くたびに別の空の DB になる・同期する表の名前を変えるとトリガーが変えた後の名前の表に付け替わり、古い表の名前で記録し続ける。
- 生成の行：`CodegenCaseTests` の行 `diag-sync-schema-qualified-table-excluded-with-warning`・`exec-sync-quoted-names-local-tracking-records-on-sqlite`。分割の Runtime 系ファイルの型の集合の行 `relation-runtime-type-set-split-multi-dialect` は、機能で出し分ける固定の部品（HTTP・同期）を有効にした構成で照らす。
- mutation 実証済み（記録：適用中の印の条件を外す・連番を進めない・主キーを変える更新の古いキーを削除として記録しない・挿入し直しで無制限バイナリ列の名前を付け直さない／確認：速い道が DB ごとの印を見ない・失敗のときに接続を閉じない・読むだけの確かめが比べない・覚える鍵に定義のハッシュを入れない・張る前に列を確かめない・残った適用中の印を戻さない・印を速い道でしか戻さない・印を戻す文を開くたびに流す）。
