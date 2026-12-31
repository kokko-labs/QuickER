# QuickER.Runtime.Sync の詳細：送信と未送信の変更

索引は `src/QuickER.Runtime.Sync/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 送信

- 送り方：版で守る更新・後勝ちの上書き・LocalWins の強制・Versioned＋ServerWins は何も送らずに範囲の未送信を捨てる。
  - 版で守る削除は、キーと行の状態の基準の版（`base_version`）を載せた `RowState=Removed` のスタブを `SaveAsync` へ渡す（キーだけの `DeleteAsync` は無条件削除になるため使わない）。サーバーが一度も知らなかった行（`known` が 0）の削除は送らずに捨てる。
  - 後勝ちの実行と版なしの表は、`Update(ForceOverwrite)`→行なしなら `Insert`・削除は無条件（`ConflictPolicy` は見ない）。
  - `LocalWins` は版の競合を強制の上書きで解く（サーバーが断った書き込みはこの形で解かない）。
- 送る順は、挿入・更新を親から（同じ表の中は変更の順）、削除を子から。
- 巡に分けて送り、外部キーか一意制約で断られた書き込みは、その巡でどれか 1 件でも送れていれば次の巡へ回す。進展が無くなった残りを報告・決着させる（`UploadCoreAsync`）。
  - 理由：表の中だけで回すと、同じ表の後の行の更新が空ける一意な値・後回しの段の付け替えを待つ削除・一時的な失敗を次のランまで持ち越し、後勝ち＋ServerWins は利用者の変更を捨てる。
- サーバーが断った理由は、書き込みが例外になったときだけサーバーの状態で確かめる（`ExplainRefusalAsync`。成功経路の呼び出しは増えない）。
  - 書き込みの取り消しも同じ：呼び出し側の取り消しだけをその場で素通しし、HttpClient の時間切れのような頼んでいない取り消しは書き込みの失敗として理由を確かめる（素通しすると、説明のつく断りが競合として報告されずに実行ごと取り消しに化ける＝4 回目の効果測定の 4B8）。ガード：`table:SyncEngineFixed`（行 `send-unrequested-cancellation-explained-by-server-is-reported-as-conflict`・`send-unrequested-cancellation-unexplained-ends-with-it`・`send-requested-cancellation-leaves-at-once`）。
  - 確かめる処理の取り消しで素通しするのは呼び出し側の取り消し（渡された `CancellationToken` が取り消されている）だけ。HttpClient の時間切れのような頼んでいない取り消しは、確かめる処理の失敗として元の例外と一緒に `AggregateException` にする（素通しすると、書き込みの失敗が取り消しに化けて消える）。ガード：`table:SyncEngineFixed`（行 `refused-write-explanation-lookup-timeout-is-aggregated-with-write-failure`）。
  - 挿入・更新で親がサーバーに無ければ `SyncConflictReason.ParentMissingOnServer`。ローカルの行でサーバーの一意性を確かめ、別の行が値を持っていれば `UniqueValueTakenOnServer`。
  - 削除で行がサーバーに残り、エンジンのどれかの表のサーバーの行がその行を参照していれば `DeleteRefusedOnServer`。
  - どれにも当たらなければ元の例外を `ExceptionDispatchInfo` で投げ直す（通信の失敗を競合に化けさせない）。確かめる処理自体の失敗は、元の例外と確かめの失敗をまとめた `AggregateException`（取り消しは除く）。
  - **3 つの問いは DB が持つ制約だけを数える**：親の問い（`RefusableParentsOf`）と削除の問い（`ServerReferencesAsync`）は記述子の外部キーのうち論理でないもの（`SyncParentReference.IsLogical` が偽）だけを、一意な値の問い（`CollidesOnServerAsync`）はサーバーの照会の違反のうち論理の一意制約（記述子の `LogicalUniqueConstraintNames`）でないものだけを見る。論理の制約（図だけにあり DB に無い外部キー・一意制約）はサーバーが書き込みを断る理由にならないので、論理の制約にしか当たらない失敗は元の例外で投げ直す。
    - 一方、保留の鎖を閉じる道（`SyncTable.ParentsOf`）・`LocalReferences`・`UnlistedReferencingTableNames` は論理の外部キーも数える（保守側：数えすぎても保留か洗い替えの拒否が増えるだけで、行は失われない）。
    - 論理の制約を数えると、通信の失敗のような説明のつかない失敗が、論理の制約の値の重なり・親の不在・参照のせいで競合として報告され、後勝ち＋ServerWins の実行はその変更を捨てる。
    - ガード：`table:SyncEngineFixed`（行 `refused-write-with-logical-unique-value-held-on-server-rethrows-original`・`refused-insert-with-logical-parent-missing-on-server-rethrows-original`・`refused-delete-of-row-referenced-through-logical-foreign-key-rethrows-original`。同じ形の本物の制約の対照は `refused-write-with-unique-value-held-on-server-is-reported-as-unique-value-taken`・`refused-insert-with-parent-missing-on-server-is-reported-as-parent-missing`・`refused-delete-of-row-referenced-on-server-is-reported-as-delete-refused`）。
  - 後勝ち＋ServerWins の実行は、断られた残りを報告せずに捨てて、サーバーの行で戻す（版なしの表のその状態の行を決着させる道は、これと、捨てる印を付けた後の後勝ちの実行＝印は `ReadCarriedDecisionsAsync` がモードに依らず読む）。
- 決着は、書き手が受け入れた行に書き戻した版を基準の版にする。サーバーを読み直すのは、書き手が版を書き戻さなかったときと、無制限バイナリ列を送った後（列の書き込みも版を進める）だけ。書き込みの後に読み直した版は、後から書いたほかの書き手の版でありうるので、基準にすると、その書き手の内容を競合なしに上書きする。
  - 読み直した行がサーバーに無ければ（書いた直後にほかの書き手が消した）、投げずに決着させず未送信のまま残す。次の実行が MissingOnServer として扱う。ガード：`table:SyncEngineFixed`（行 `blob-upload-then-row-deleted-on-server-leaves-change-unsent-and-next-sync-reports-missing`）。
  - 送った削除の決着（未送信を外す・基準の版と `known` を戻す）も、ほかの決着と同じく 1 つの短い `BEGIN IMMEDIATE` で行う（受け入れは読み：2 つの文の間で落とす口が無い）。
- 行の変わる印（連番）が送る前に読んだものと同じときだけ未送信を外し、ローカルの行の版の列を基準の版に合わせる（適用中の印を立てて書く。行の内容と除外した無制限バイナリ列には触らない）。送る間にアプリが書いた変更は未送信のまま残る。
- ServerWins が戻した行の版の列は、戻したサーバーの行の版になる。
- サーバーへの書き込み（行の書き込みと無制限バイナリ列の書き込み）が `WriteOutcomeUnknownException` で失敗したら、エンジンは包みを外した内側の失敗を報告する（`SyncFailures.Unwrap` の 1 か所。行は送る腕の catch、列は `WriteUnboundedBinaryAsync` が通す）。変更は未送信のまま残り、次の実行がほかの変更と同じ規則で送り直す（サーバーが受け取っていれば版の競合として報告・決着する）。
  - 外さないと、包みには `RemoteConnectivity.IsUnreachable` が偽を返すので、届かなかった同期の失敗を利用者が見分けられない。同期はやり直しても 2 回書かない（版で守る送信と未送信の印）ので、包みの「読み直してから試す」の案内は当たらない。
  - 断られた理由がどれにも当たらなければ内側の失敗を投げ直し、確かめる処理（`ExplainRefusalAsync`）自体が失敗すれば内側の失敗と確かめの失敗の `AggregateException` にする（どちらも届かない失敗なら `IsUnreachable` は真）。
  - ガード：`table:SyncEngineFixed`（行 `server-row-write-outcome-unknown-ends-with-inner-unreachable-failure-and-keeps-change-unsent`・`server-blob-write-outcome-unknown-ends-with-inner-unreachable-failure-and-keeps-change-unsent`・`server-fetch-response-ended-ends-with-unreachable-failure-and-leaves-device-as-before`・`server-row-write-and-lookup-connection-failures-end-with-unreachable-aggregate`・`server-row-write-500-unexplained-ends-with-it-and-is-not-unreachable`）。
- ServerWins が捨てる行のうちサーバーに行の無いものは、`SettleDiscardsWithoutServerRowAsync` の 1 か所で決着させる（Versioned の ServerWins・捨てる口の印・持ち越した決定・受信なしの UploadAsync〔`DownloadOnceAsync(fetch: false)`〕・洗い替えの `Force`〔塊の最後の段を含む〕がどれも通る）。端末の行もあれば未送信を外すだけで、行は削除伝搬が消す（削除伝搬を切った実行は行と状態を残す）。端末の行も無ければ（捨てたのが削除）、行の状態の行を丸ごと消す（`RemoveRowAsync`＝`known`・`blob_owed`・`owed_key`・`sw_seq` ごと。洗い替えが両方に無い行の状態を消すのと同じ）。
  - 消さないと、`known` の残った状態の行が、(a) その表を同期で空にした後の実行を毎回 `SyncLocalTableEmptiedException` で断らせ、(b) 同じキーで作った新しい行を版で守る更新として送らせて MissingOnServer の偽の競合にする（4 回目の効果測定の 4B1）。
  - ガード：`table:SyncEngineFixed` の `discard-*` の行（生成の 22 行＝捨てる道 3〔捨てる口・Versioned の ServerWins の同期・ServerWins の受信なしの実行〕× サーバーの行 2 × 捨てた変更 2〔削除・更新〕× その後 2〔同じキーで書いて Collect・表を 1 つの文で空にして同期 2 回〕。状態の行が丸ごと消えることを、決着の前に写し待ちと写す元のキーを入れて表明する）・`discard-gone-reinsert-before-settle-is-discarded-then-insert-uploads`・`discard-gone-empty-table-before-settle-then-empty-again-syncs`・`discard-update-by-serverwins-sync-without-propagation-gone-on-server-keeps-row-then-edit-reports-missing`・同期のモデルの行 `sw-discarded-delete-gone-on-server-then-reinsert-same-key-uploads`・`sw-discarded-delete-gone-on-server-last-row-next-sync-runs`（全転送）。作らない組は「受信なしの実行 × 捨てた更新 × サーバーが消した行」（4C9 の形・別の指摘）。mutation 実証済み（足した枝を止める＝10 行が赤・端末の行の有無の判定を外す＝削除伝搬を切った行が赤・捨てた数に数えない・サーバーの行がある除外を外す・塊の後回しの除外を外す・blob を捨てる塊の枝を外す、のそれぞれで赤）。同値の変異：足した枝で記憶の状態から外さない（後ろの段は外したキーを読まない）・保留した行の除外（サーバーに無い捨てる行は取得されないので保留されない。整理の候補）。
- ServerWins の実行が戻せなかった行の決定は、行の状態に印（`sw_seq`）を残して後の実行へ持ち越す（印の後に編集が無ければ、後の実行がその行を送らずにサーバーの行で戻す）。
- 持ち越した決定は、後の書き込み（無制限バイナリ列だけの書き込みを含む）が行の連番を進めれば行ごと外れ、次の同期は行を列と一緒に送る（サーバーが知らない行なら挿入として全列を送る）。
- 版の列の読み出しの生成式（`BuildRowVersionRead`）は値オブジェクトなら無条件 `?.Value`。列の NULL 許容宣言で分岐しない（マルチターゲット変換がローカル rowversion 列を NULL 許容へ落とす／削除はキーだけのスタブから読む、の両方で「NOT NULL 宣言でも実行時 null」が成り立つ）。ガード：`table:SyncEngineFixed`（行 `sync-vo-local-insert-without-version-uploads`）。
- ガード：決定的なシナリオと乱数の種（実行ごとの照合 `5/carry:*`・`5/stale-overwrite`・`5/local-discard`）・シナリオ `lw-overwrites-duplicate-key-on-server`・`lw-resurrects-row-missing-on-server`・`fk-lww-serverwins-settles-parent-missing-on-server`・`fk-lww-serverwins-settles-delete-refused-on-server`・`fk-lww-serverwins-uploads-ordinary-changes`・`n6-*`・`repro-d2-*`・`d2-delete-refused-by-referencing-row`・`blob-only-edit-after-serverwins-discarded-unknown-insert-uploads-row-and-blob`・`SyncEngineFixedRows`（行 `failure-after-server-write-before-settle-is-reported-until-local-wins`・戻した行の版の列は `sync-vo-serverwins-restores-row-with-server-version`）・`reach-after-fault-delete-*`・`d2-delete-check-fails-lww-serverwins`・`sw-leaves-row-edited-during-the-run`（同期のモデルの根拠の判定 `3/spurious`）。

## 古い読みの書き込みの見分け

- 何を：同期が他者の内容を降ろす前に読んだ実体を、降ろした後に SQLite の Repository で保存すると、端末の行の版の列は古い版へ戻る（SQLite の Repository の UPDATE は版を照合せず、版の列を普通の列として書く）。版で守る送信がこれを見分けて、他者の内容を競合なしに上書きしない。
- 行の状態の表のエンジンの列 `applied_version` は、エンジンがその行へ最後に入れた他者の内容の版。
  - 書くのは `SyncState.WriteAppliedRowAsync` の 1 か所（取得の適用・ServerWins が戻した行・洗い替え）。その時の `base_version` と同じ版の書き直し（洗い替えが全行を書き直す・ServerWins がサーバーで変わっていない行を戻す）では進めない。
  - 強制の上書き（LocalWins・後勝ち）の決着で NULL にする（`SyncState.SettleSentAsync`）。
  - トリガーの `ON CONFLICT` は名指ししない（「ローカルの変更の記録（SyncLocalTracking）」）。主キーの変更だけは、トリガーが古いキーの値を新しいキーへ写す（移った行の版は古いキーの内容のもので、比べる相手も古いキーの値）。
- 版で守る送信の段（`SyncTable<,>.SendAsync` の、サーバーが知っている行の更新の枝）は、端末の行が持つ版が `applied_version` より古ければ、`base_version` でなく行が持つ版を元の版にして送る。サーバーの版の照合が `ModifiedOnServer` を返す。
  - 比べ方は `SyncState.IsOlderVersion`（先頭の 0 のバイトを除いた長さ → バイトの辞書式＝big-endian の符号なし整数として比べる）。
- 見分けない形：削除・後勝ちの実行・版なしの表・版を持たない実体での保存（端末で作って持ち続けた実体・キーだけで組んだ実体。行が持つ版が空で、競合なしに上がる）。
- 残る形：サーバーへの書き込みの後・決着の前に落ちた実行の後に ServerWins が戻した行の、その前の実体の保存は、サーバーの内容が端末自身のものでも `ModifiedOnServer` になる。
- 壊すと：見分けないと、他者の内容を競合なしに上書きする。同じ版の書き直しで `applied_version` を進めると、編集 → 同期 → 同じ実体の再保存や、洗い替えの後の保存が偽の競合になる。
- ガード：`table:SyncEngineFixed`（行 `stale-entity-saved-after-download-collect-reports-modified-on-server`・`stale-entity-saved-after-download-serverwins-restores-server-content`・`stale-entity-saved-after-download-localwins-uploads-then-resave-is-not-a-conflict`・`stale-entity-saved-after-download-last-write-wins-uploads-without-conflict`・`stale-entity-saved-after-download-value-object-version-collect-reports-modified-on-server`・`stale-entity-saved-after-own-upload-is-not-a-conflict`・`stale-entity-saved-after-refresh-rewrote-own-upload-is-not-a-conflict`・`stale-entity-saved-after-serverwins-put-back-own-upload-is-not-a-conflict`・`stale-entity-read-between-own-uploads-is-not-a-conflict`・`stale-entity-saved-after-failed-settle-and-serverwins-put-back-collect-reports-modified-on-server`・`stale-entity-without-version-saved-after-download-is-not-distinguished-and-uploads`・`stale-entity-delete-after-download-is-not-distinguished-and-deletes-server-row`・`stale-entity-version-order-reads-versions-as-big-endian-numbers`・主キーを付け替えた行の `stale-entity-saved-after-download-then-key-moved-onto-locally-deleted-key-collect-reports-modified-on-server`・`stale-entity-fresh-read-saved-then-key-moved-onto-locally-deleted-key-is-not-a-conflict` ほか `stale-entity-*` の行）・同期のモデルのシナリオ `rekey-*`・`table:SyncTriggerRecording`（行 `engine-columns-kept-by-update`・`engine-columns-kept-by-delete-then-reinsert`）。

## 未送信の一覧と捨てる口

- 一覧（`SyncEngine.GetPendingChangesAsync`）は、エンジンの表の未送信の行を変更の順に `SyncPendingRow`（表の名前・キーのテキスト・削除か・サーバーが知っているか・捨てる印があるか・読んだときの行の連番）で返す。エンジンに渡していない表の行は返さない。
  - 実行のロックを取らない（専用の接続で読むだけ）。実行の最中に読んだ一覧は、その時点までにコミットされた状態を映す。ロックを待つ形にすると、長い同期の間、画面が一覧を読めない。
- 捨てる口（`DiscardPendingChangesAsync` の行を渡す版と型を渡す版・`DiscardAllPendingChangesAsync`）は、行に持ち越した ServerWins の決定と同じ印（`sw_seq` を行の連番にする。「送信」）を立てるだけで、行の内容と未送信は変えない。
  - 捨てた行は未送信のまま残り、その表を範囲に含む次の実行（同期・送信だけ・受信だけ）が、ポリシーに依らず、その行を送らずにサーバーの行で戻す（取得した差分に無ければサーバーからキーで読む。サーバーに行が無ければ変更を捨て、行は削除伝搬が消す。端末の行も無ければ行の状態ごと消す＝「送信」の ServerWins の決着）。同期の結果の `LocalRowChanges` には `DiscardedByServerWins` で載る。表を範囲から外した実行は、印のある行をそのまま残す。
  - 捨てた後にその行をもう一度書くと連番が進み、印は効かなくなる（書いた内容が送られる）。
  - 未送信だけを外す形にしない。端末の内容がサーバーと食い違ったまま残り、その後の同期が追いつくかが場合による。
  - 行を渡す版は、今も未送信で、連番が渡した行の連番のままの行にだけ印を立てる（一覧の後に書かれた編集を捨てない）。戻り値は、呼び出しの後に印が立っている渡した行の数（すでに立っていた行も数える）。
  - 3 つとも、実行のロックの中の 1 つの `BEGIN IMMEDIATE` のトランザクションで、未送信を読んでから印を立てる（連番の確かめは、そのトランザクションの中で読んだ値で行う）。実行の途中で印を立てると、その実行が読み終えた後の印になり、捨てたはずの行が送られる。
  - エンジンの表でない表の行・型は、何も変えずに `ArgumentException` で断る。
- 洗い替えは、捨てる印が今の連番と同じ行を未送信に数えない。`Force` の有無に依らず、その行で断らずに、`Force` で捨てる行と同じ扱いでサーバーの行に置き換える（サーバーに無い行は端末から消す。取得の上限の未送信の数え方・塊ごとに確定する経路・blob を捨てる洗い替えも同じ扱い）。
  - 印を立てた後に書き直した行（連番がずれた行）は未送信に数え、`Force` なしなら `SyncPendingChangesException` で断る。印の無い未送信がほかにあれば断り、例外の件数は印の無い行だけ。
  - 判定は `RefreshCoreAsync` の 1 か所（未送信＝印が今の連番と同じでない行）。印のある行も数えると、利用者が捨てると決めた変更のために洗い替えが断られ、`Force` を付けると捨てるつもりのない未送信まで捨てることになる。連番を見ずに印の有無だけで外すと、捨てた後に書き直した内容を洗い替えが黙って捨てる。
- 一覧の「捨てる印があるか」は、ServerWins の実行が戻せずに持ち越した決定の行でも真になる（同じ印）。
- ガード：`SyncEngineFixedRows` の `pending-*` の行（`pending-list-names-unsent-rows`・`pending-list-and-discard-cover-only-engine-tables`・`pending-list-does-not-wait-for-run-and-discard-does`・`pending-discard-settles-collect-conflict-with-server-row`・サーバーで変わっていない行をキーで読み直す `pending-discard-row-unchanged-on-server-is-read-back-*` の 3 行＝同期・送信だけ・受信だけ・`pending-discard-then-rewrite-is-sent`・`pending-discard-insert-unknown-to-server-removes-row`・`pending-discard-delete-brings-row-back`・`pending-discard-with-stale-row-is-not-discarded`・`pending-discard-by-table-and-all`・`pending-discard-is-kept-for-run-that-excludes-table`・`pending-discard-refuses-unknown-table-and-type`・洗い替えは `pending-discard-is-replaced-by-refresh-without-force`・`pending-discard-rewritten-row-still-refuses-refresh`・`pending-discard-does-not-hide-other-unsent-rows-from-refresh`・`pending-discard-is-replaced-by-chunked-refresh`・`pending-discard-is-not-counted-for-refresh-row-limit`・`pending-discard-rewritten-during-fetch-is-counted-for-refresh-row-limit`）。mutation 実証済み（洗い替えが印のある行も未送信に数えると、置き換える行・塊の経路の行・上限の 2 行・件数の行が赤。連番を見ずに印の有無だけで外すと `pending-discard-rewritten-row-still-refuses-refresh` だけが赤。例外の件数を範囲の未送信の全部から作ると `pending-discard-does-not-hide-other-unsent-rows-from-refresh` だけが赤。印を立てない・連番を確かめずに立てる・型を渡す版が全部の表に立てる・一覧がエンジンの表でない行も返す・一覧の捨てる印をいつも偽にする・一覧を実行のロックの中へ戻す・捨てる口から実行のロックを外す、のそれぞれで対応する行が赤）。

## 無制限バイナリ列

- `ExcludeUnboundedBinaryColumns` と併用可で、運ぶかは実行時引数 `SyncOptions.IncludeUnboundedBinary`（既定 false）が決める。トリガーの記録は運ぶかに依らない。
- 行の転送は除外列を含まない：差分走査の SELECT は除外列があるとき `*` から明示列挙へ切り替える。列のコピーの面は `ISyncBinaryColumns<TKey>`（ローカルとサーバー直結＝固定型 `SyncRepositoryBinaryColumns<,>`・サーバー HTTP＝`HttpSyncServerSource<,>` 自身。ガード：`CodegenCaseTests` の行 `code-sync-binary-columns-implemented-on-three-surfaces`）。
- 送る列は、サーバーが挿入として受けた行なら全列、それ以外は端末が書いた列（`blob_columns`）。列を送る前に行の書き込みの版を仮に記録し、列の送信が失敗しても次の実行が自分の書き込みを競合と取り違えない。列は一時ファイルを通して 1 本ずつ送る。
- 版のガードを外した上書き（LocalWins・後勝ち）は、サーバーの送らなかった列に触れないので、その行の列を写し待ちにする。
- 降ろした行の列は写し待ち（`blob_owed`）に記録し、列を運ぶ実行（`IncludeUnboundedBinary`）が、取得の前（前の実行の残り）と適用の後に、一時ファイルを通して行ごとに短いトランザクションで写す（内容をメモリに持たない）。その後に端末が書いた未送信の列は写さず、サーバーで NULL の列はローカルの列も空にし、サーバーかローカルに行が無ければ写し待ちだけを外す。列を運ばない実行は写し待ちを残す。
  - 一時ファイルは作った直後から後始末の一覧に載せる（読み取りが投げても閉じて消える＝閉じれば消える一時ファイル）。置き場所は internal の `TemporaryFileFolder`（既定はシステムの一時フォルダー）。ガード：`table:SyncEngineFixed`（行 `owed-blob-copy-read-failure-closes-temporary-file`）。
- 記述子の `FillUnsetUnboundedBinaries`（NOT NULL の除外列だけ・VO は `Create([])`・非 VO は `[]`）を、ローカルへ入れる行とサーバーへ挿入する行に当てる。
- 一意な値の回転で入れ直した行は、端末の blob を保つ。
- 写し待ちと端末が書いた列の欄にある、今の記述子に無い名前（生成し直して除外列でなくなったか、改名した列）は、写さずに欄から外す。残すと `ArgumentException` で同期が毎回止まる。ガード：`table:SyncEngineFixed` の行 `retired-binary-column-*`。
- **別のキーへ移した行の写し待ちは、送る前に元のキーのサーバーの行から写す。**
  - 主キーの変更のトリガーが写し待ちと写す元のキー（`owed_key`）を新しいキーへ運ぶ（「ローカルの変更の記録」）。列を運ぶ実行は、送信の段の最初（`UploadCoreAsync` の先頭・`CopyOwedBinariesAsync` の `movedOnly`）に、範囲の表の `owed_key` のある写し待ちの行を写す。サーバーの元のキーの行は、その実行が元のキーの削除を送る前なのでまだ在る。写しの失敗は、ほかの写しと同じく実行を例外で終わらせ、何も送らない（後の実行がもう一度写す）。
  - 写し（`CopyOwedRowAsync`）は `owed_key` があればそのキーのサーバーの行から読み、写した列を送る列（`blob_columns`）へ足す（`SyncState.WriteMovedOwedAsync`）。写す元のサーバーの行が無ければ、ローカルの値をそのまま送る列にする（付け替え先のサーバーの古い blob＝消した行の blob を残さない）。端末が写し待ちの後に書いた列は写さない（ほかの写しと同じ規則）。
  - `owed_key` を消すのは 2 か所：送信の決着（`SettleSentAsync`＝サーバーのそのキーの行が送った内容になる）と、サーバーの行の適用（`WriteAppliedRowAsync`＝ServerWins の戻し・`Force` の洗い替えの置き換えを含む）。ServerWins の破棄・表の写し待ちを空にする・写し待ちの書き直しは消さない：列を運ぶ実行は送る前に写す（写しの後は写し待ちが空になり、`owed_key` は読まれない）ので、破棄の後には必ず戻しの適用が、写し待ちを空にする洗い替えでは置き換えの適用が、上書きの写し待ちの後には決着が続く。
  - 列を運ばない実行は写さない（運ばない実行が付け替えを送ると、移した blob は失われる＝「既知の限界」）。送信の前の写しの最中に、端末が同じキーへ写し待ちを持つ別の行を付け替える競合は守っていない（「既知の限界」）。
  - ガード：同期のモデルの決定的なシナリオ `rekey-*`（`SyncModelScenarios.Engine.Rekey.cs`＝付け替えの形 3 つ × 動かす行の blob の状態 3 つ〔端末が持っている・写し待ちの新しい行・写し待ちの書き直された行〕×〔Collect・LocalWins・ServerWins・付け替えの後の写しの失敗・送信の失敗〕と、腕ごとの行：写す元が無い `rekey-onto-locally-deleted-key-owed-rewritten-row-origin-deleted-on-server-sends-device-blob`・決着で消す `rekey-fresh-key-owed-rewritten-row-overwrite-after-delivery-copies-from-new-key`・適用で消す `rekey-onto-locally-deleted-key-owed-rewritten-row-force-refresh-copies-from-own-key`・`rekey-onto-locally-deleted-key-owed-rewritten-row-serverwins-without-blobs-then-sync-copies-own-blobs`・`rekey-onto-locally-deleted-key-owed-rewritten-row-force-refresh-discarding-blobs-copies-nothing`・写しが試されなかった行 `rekey-fresh-key-owed-new-row-copy-not-tried-uploads-server-blob`）・`table:SyncTriggerRecording`（行 `primary-key-change-owed-blob-*`）。mutation 実証済み（運ばない・元のキーの鎖を外す・送る列から外さない・端末の書いた列も運ぶ・付け替え先の写し待ちを残す・送信の前の写しを外す・自分のキーから写す・写した列を送る列へ足さない・写す元が無いとき写せた列だけを送る・決着と適用で owed_key を消さない、のそれぞれで赤）。
- ガード：決定的なシナリオの `blob-*` の行（写さない列は `blob-owed-copy-keeps-unsent-local-blob`）・`SyncEngineFixedRows`（行 `primary-key-changed-row-sends-its-blob`・`unique-value-rotation-keeps-local-blobs`・`sync-vo-new-row-with-excluded-not-null-blob-downloads`・`sync-fixture-blob-cleared-on-server-is-cleared-locally`）・`SyncModelRuntimeTests.EmptyBlobWithoutConflict_IsStillAViolation`・`SyncModel/Random`（行 `rekey-*-owed-*`・`rekey-fresh-key-owed-rewritten-row-overwrite-after-delivery-copies-from-new-key`・`rekey-onto-locally-deleted-key-owed-rewritten-row-force-refresh-copies-from-own-key`）。
