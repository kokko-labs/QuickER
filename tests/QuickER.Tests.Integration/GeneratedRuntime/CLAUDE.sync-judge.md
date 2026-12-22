# GeneratedRuntime の詳細：同期のモデルの判定役と端末

索引は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 判定役の継ぎ目・台帳・実行ごとの照合

判定役（`SyncModelRun`）は、端末のエンジンを面越しに呼び、エンジンの自己申告に依らない台帳で実行 1 回ごとの結果を照らす。規則の正本は `SyncModelRun.Ledger.cs` の先頭の remarks。

- 継ぎ目（`SyncModelDeviceFacets.cs`）：
  - 端末のエンジンの面 `IModelDeviceSync`（`RunAsync`・`RefreshAsync`）と、状態の面 `IModelDeviceSyncState`（未送信の行ごとの `ModelPendingRow`＝表・キー・追加か更新を含むか・削除を含むか・サーバーがその行を知っているか・変わる印）。エンジンの端末の実装は `EngineModelDeviceSync`（`SyncEngine` を呼ぶ）・`EngineModelDeviceSyncState`（行の状態の表の未送信の行から作る）。
  - 端末の作り方は `SyncModelWorldOptions.CreateDevice`（既定は `SyncModelEngineDevice.CreateAsync`）で差し替える。判定役は、端末の状態の表を直接読まずに、状態の面を読む。
  - エンジンの宣言 `IModelDeviceSync.CarriesServerWinsDecision`：ServerWins の実行が戻せなかった行の決定を、後の実行へ持ち越すか。エンジンの端末は真。判定役の包み（`SyncModelJudgeBreaks.cs`）は名乗る値を包みの宣言 `SyncModelJudgeDevice.CarriesServerWinsDecision` で決める（持ち越しを照らす対照の行は真、ほかの多くの対照の行は偽）。宣言が偽の端末は対照の行の包みだけなので、下の照合のうち「宣言が偽の端末」の枝は対照の行が守る。
  - 宣言で振る舞いが変わる決まった形の行は、期待の手 `WhenEngineDeclaresOp`（端末・宣言 `EngineDeclaration`・真の手・偽の手）で枝を選ぶ。宣言は `CarriesServerWinsDecision` の 1 つだけ。エンジンや転送の名前で選ばず、どちらの枝も結果を行ごとの値で表明する（使う行は例外で終わった ServerWins の 3 行・`fk-lww-serverwins-label-delete-refused-while-item-reparent-is-held`・`cycle-serverwins-restores-folder-pinned-to-new-item`）。エンジンの端末が通るのは真の枝。
  - 降ろす行の上限は、同期の手 `ModelSyncOp.DownloadRowLimit` と洗い替えの手 `RefreshWithOptionsOp.DownloadRowLimit`（どちらも internal・null は製品の既定）で渡す。決まった形の行だけが設定し、生成器は設定しない（internal のプロパティは種の指紋の要約に載らない）。
  - 端末の部品 `SyncModelDeviceParts` の口と、端末（`SyncModelDevice`）の読み口：
    - `WriteUntrackedAsync`（記録しない書き込みを流す口）：記録しない書き込み（最初の形 Untracked の行・一括の Raw の挿入・`LocalSqlOp` の `Untracked`・判定役の包みの生の SQL）を、流す間は端末の未送信の記録が残らないように流す。前からある未送信の記録は変えない。同期のモデルは記録しない書き込みをすべて `SyncModelDevice.WriteUntrackedAsync(write, ct, withoutForeignKeys)` に通す。
      - 口が接続を開いて製品の `SyncLocalTracking.WriteUntrackedAsync` を呼び、書き込みの関数（`Func<DbConnection, Task>`）はその接続だけで書く（行は `SyncModelDevice.LocalRows`＝`ILocalRowStore.InsertAsync`、SQL はその接続のコマンド）。接続は、外部キーありが `ILocalRowStore.CreateDedicatedConnection`、外部キーなし（`withoutForeignKeys`）が外部キーの検査を切ったプールしない接続。
      - 関数が渡された接続でなく生成の Repository・`device.Sql`（別の接続）で書くと、API が持つ書き込みのロックを待って失敗する。
    - `ClearPendingRecordsAsync`：1 行の未送信を外す（エンジンの端末は行の状態の表のその行の未送信を外す）。判定役の対照の行の包みが、エンジンが記録を捨てた結果を作るのに使う（記録しない書き込みとは別の明示の手順）。
    - `CurrentParts()`：その端末がいま載せている部品を返す。部品の一部だけ差し替えて `Install` で載せ直す包み（判定役の包み）が使う（ほかの部品・口は今のまま持ち越す）。
  - 生の SQL の手 `LocalSqlOp` の指定 `Untracked`（既定は偽）：真なら SQL を `SyncModelDevice.WriteUntrackedAsync` を通して流す（外部キーの検査を切った接続）。端末が前から持っていた状態・壊れた状態を作る手（利用者が送る編集でない業務の表の書き込み）に付け、偽の手はトリガーが利用者の書き込みとして記録する。業務の表を書かない手（DDL・補助の表だけ・トリガーを足す・落とす）には付けない。
- 台帳「端末の持ち分」（`SyncModelRun.Ledger.cs`）：（端末・表・キー）→ その端末が自分で書いてまだ届いていない最後の内容。品目の blob は行と別の品目。
  - 作るのは、書き込みの手の前後の端末の DB の差分・実行の前後の端末とサーバーの DB・実行の公開の結果（競合・`LocalRowChanges`）・失敗の注入の控えだけ。状態の面・端末の状態の表は読まない（エンジンが印を間違えたときに、判定が一緒に間違えないため）。状態の面を読むのは、比べる相手にする照合（`5/facet:server-knows`）だけ。
- 実行ごとの照合（署名は `5/` の族。根拠の判定と同じく実行の直後に確定し、静止化が失敗しても報告する）：
  - `5/stale-overwrite`：実行が、端末の持ち分の無い行の古い内容で、サーバーの内容を変えた。
  - `5/unreported-overwrite`：版で守る実行が、端末が最後に見た後のほかの書き手の内容を、競合を報告せずに端末の内容で上書きした。
  - `5/local-discard`：端末の持ち分の内容が、報告なしに端末からもサーバーからも消えた（Collect の競合の報告だけでは許さない）。
  - `5/carry:overwrote`・`5/carry:edit-lost`：戻せなかった行の決定の内容をサーバーへ書いた（宣言が真のエンジンだけ違反）・決定の後の編集が報告なしに消えた（宣言に依らず違反）。宣言が真のエンジンでは決定を行の単位で持つ：行の決定が決定の後のその行の編集で外れたら同じ行の blob の決定も外し、実行の間に行（blob を除く列）が変わった品目には blob の決定を作らない（編集した行の記録は blob の列ごと送る）。決定の後に編集の無い行の blob の決定は照らす。逆向きに、決定の後に端末が記録つきの書き込みで blob を書いた品目は行の決定も外す（エンジンの決定の印は行の連番に付き、blob だけの書き込みも連番を進めるので、後の実行が行を blob と一緒に送る）。blob の内容では決めない（エンジンがサーバーの blob を端末へ写しても端末の書き込みではなく、行の決定は外れない）。宣言が偽のエンジンでは台帳の作り方を変えない（数えるだけの件数も同じ）。対照の行は `judge-carry-blob-overwrite-is-a-violation`（編集の無い行の blob の上書きは違反）・`judge-carry-item-row-overwrite-is-a-violation`（行も blob も編集の無い品目の行の上書きは違反）・`judge-carry-item-row-overwrite-after-engine-copied-blob-is-a-violation`（エンジンが blob を写しただけの品目の行の上書きは違反）・`judge-carry-blob-decision-voided-by-row-edit-is-not-overwrite`（行を編集した後に blob を送っても上書きにしない）・`judge-carry-row-decision-voided-by-blob-edit-is-not-overwrite`（blob を編集した後に行を送っても上書きにしない）。決まった形の行は `blob-only-edit-after-serverwins-discarded-unknown-insert-uploads-row-and-blob`。
  - `5/out-of-scope-write`・`5/serverwins-wrote`：実行が範囲の外の表のサーバーの行を変えた・Versioned＋ServerWins の実行がサーバーを変えた。
  - `5/unowned-send`：追加・更新の競合か DiscardedByServerWins を報告したキーに、端末の書き込みが無かった。
  - `5/facet:server-knows`：状態の面の「サーバーが知っているか」が、モデルの観測と食い違う。
  - `5/ledger-invariant`：台帳の見張り（削除の blob の持ち分は行の持ち分に従う）。
- 乱数の種が既定の種の数のとき、照合ごとに確かめた件数が 1 件以上あることを `CoverageGuard` で表明する（`SyncModelRuntimeTests` の `GuardedRunChecks`。空振りの守り）。
  - 守る種類は、流した端末のエンジンの宣言（`CarriesServerWinsDecision`）から決める。宣言の片方のエンジンでだけ数える種類（`SyncModelRun.RunCheckCountedOnlyWhenCarrying`＝種類 → 数えるエンジンの宣言の値）は、もう片方のエンジンでは定義から 0 件なので、`SyncModelRun.GuardedRunChecksFor` が並びから除く。組の名前では除かない。
  - 宣言の値は、種ごとに世界の全端末から集め、1 回の実行で 1 種類であることを表明してから使う。
  - 宣言が偽の端末なら 11 種類、宣言が真の端末（エンジンの端末）は `carry-overwrote`・`local-discard-after-unreported-serverwins` を除いた 9 種類（`carry-held`・`carry-fulfilled` はどちらでも守る）。
- 違反にせず数えるだけにする種類（`SyncModelRun.RunCheckCountedOnlyWhenCarrying` の 7 種類。どれも消失なしの期待に触れない）：
  - 宣言が真の端末で数えるだけなのは `local-discard-after-thrown-serverwins`（例外で終わった ServerWins の実行が戻せなかった行の内容が、後の実行で報告なしに消えた。例外で送る前に止まった行が後で普通に届いた形も含む粗い目安）だけ。
  - ほかの 6 種類（`carry-overwrote`・`local-discard-after-unreported-serverwins`・`unreported-overwrite-after-thrown-serverwins`・`local-discard-unreported-in-thrown-serverwins`・`resend-after-thrown-serverwins`・`local-discard-of-delete-on-row-brought-in-by-thrown-run`）は、宣言が偽の端末でだけ数えるだけにし、宣言が真の端末では元の照合の違反になる。偽の端末で数えるだけにするのは、戻せなかった行の決定の後の形と、例外で終わった ServerWins の実行が行を書いた後で例外になる窓（その実行でその行の blob の読み出しの失敗が当たった・同期で端末が最後に見た後にほかの書き手がその行を変えていた）に当たる形だけで、窓の外の同じ形は違反のまま。
  - 例外で終わった ServerWins の実行の後の振る舞いは、決まった形の行が `WhenEngineDeclaresOp` の真の枝で表明する：`blob-thrown-serverwins-then-collect-overwrites-newer-server-blob`（例外の一覧に品目が DiscardedByServerWins で載り、次の同期は写し待ちの blob を降ろしてサーバーの新しい blob を上書きしない）・`thrown-serverwins-sync-leaves-restored-row-out-of-local-row-changes`（戻した 2 行が例外の一覧に両方載る）・`thrown-serverwins-upload-then-lww-sends-restored-row-as-edit`（続く後勝ちの同期は何も送らず、サーバーの他者の更新を降ろす）。偽の枝は宣言が偽の端末の期待で、エンジンの端末は通らない。
- 台帳の規則の守りの行：`sw-discards-insert-then-delete-on-key-taken-on-server`（ほかの書き手と同じキーで入れてすぐ消した行の記録を ServerWins が捨てたと報告する）・`sw-discards-delete-left-by-failed-run-after-recreate-elsewhere`（例外で送る前に止まった削除の記録が、後で競合と破棄として報告される）。どちらも docs どおりの報告で、`5/unowned-send` にならない。
- 外部キーの表明（`4/foreign-key:{子の表}`）：書き込みの手・一括挿入・実行（例外で終わった実行・洗い替えを含む）の前後で `PRAGMA foreign_key_check` の違反の集合を比べ、新しく出来た違反だけを数える。違反の同一性は（子の表・子の行の主キーの値・親の表・外部キーの番号）で、rowid では比べない。利用者の手（`LocalSqlOp`＝外部キーを切った専用の接続）が作った違反は数えない。前からある違反を作る手（親の無いラベル）は `LocalSqlOp` の `Untracked` を付けて流し、端末の記録に残さない。
- 対照の行 `judge-*`（`SyncModelScenarios.Judge.cs`・36 本・直結だけ）：端末のエンジンを外から壊す包み（`SyncModelJudgeBreaks.cs`）で違反の形を作り、判定役が宣言した署名の集合どおりに名指しすることを確かめる。
  - 行は `JudgeDevice`（包みと宣言）と `ExpectedJudgeSignatures`（空の集合は違反なし）を持ち、既知の失敗の一覧を通さずに、出た署名の集合と宣言の一致で判定する。起きなかった壊し方は行の誤りとして赤にする。
  - 製品の本当の振る舞いや利用者の正当な手では作らない（その形を受け入れると決まっても、対照の行が嘘にならないようにする）。
  - 照合ごとに 1 本以上：`judge-stale-overwrite-is-a-violation`・`judge-unreported-overwrite-is-a-violation`・`judge-local-discard-is-a-violation`・`judge-thrown-run-restore-is-a-violation`・`judge-carry-overwrite-is-a-violation`・`judge-carry-blob-overwrite-is-a-violation`・`judge-carry-item-row-overwrite-is-a-violation`・`judge-carry-item-row-overwrite-after-engine-copied-blob-is-a-violation`・`judge-carry-blob-decision-voided-by-row-edit-is-not-overwrite`・`judge-carry-row-decision-voided-by-blob-edit-is-not-overwrite`・`judge-carry-fulfilled-is-not-lost`・`judge-carry-edit-lost-is-a-violation`・`judge-undeclared-carry-discard-is-lost`・`judge-out-of-scope-write-is-a-violation`・`judge-serverwins-wrote-is-a-violation`・`judge-unowned-send-is-a-violation`・`judge-server-knows-facet-is-compared`・`judge-moved-behind-blob-sent-from-device-is-invented`（遅れている blob の付け替え。壊し方 `WriteLocalBeforeRun`＝エンジンを呼ぶ前に端末のローカル DB へ記録させずに文を流し、付け替え先の写し待ちを忘れさせる）。
  - 数えるだけの範囲と控えの守り：`judge-unowned-send-after-settled-record-is-a-violation`・`judge-local-discard-of-edit-on-row-brought-in-by-thrown-run-is-a-violation`・`judge-local-discard-of-delete-on-row-brought-in-without-blob-failure-is-a-violation`・`judge-resend-after-thrown-serverwins-restore-without-blob-failure-is-a-violation`。
  - 根拠の確認と持ち越し：`judge-carry-fulfilled-by-lww-serverwins-is-not-spurious`（持ち越しを宣言したエンジンが決定を果たした後勝ち＋ServerWins の決着は根拠の確認に掛けない）・`judge-undeclared-carry-lww-serverwins-settlement-without-basis-is-spurious`（対照：宣言の無いエンジンの決着は、台帳に決定があっても根拠なしなら `3/spurious`）・`judge-lww-serverwins-settlement-without-basis-is-spurious`（対照：決定の無い決着は根拠なしなら `3/spurious`）・`judge-unfulfilled-reparent-delete-refusal-without-basis-is-spurious`（対照：果たした決定に入らない付け替えは届いたとみなし、根拠の無い削除の拒否は `pending-reparent`。包みの `ReportsDeleteRefused` で削除の競合を作る）・`judge-unfulfilled-release-unique-refusal-without-basis-is-spurious`（対照：何も送らない実行が報告した一意な値の競合は、持ち主の未送信の手放しを届いたとみなして割り引き、根拠なしの `pending-release`。包みの `ReportsConflict` で競合を作る）。
  - 根拠の窓と消失なしの位置（4 回目の効果測定の 4B1 を同期のモデルが捕まえなかった穴）：`judge-version-conflict-after-settled-delete-is-spurious`（端末とサーバーが消してそろえた後に作り直したキーへの偽の MissingOnServer は `3/spurious`。包みの `ConflictReason` で理由を選ぶ）・`judge-version-conflict-on-never-settled-key-is-spurious`（一度もそろえていない新しいキーへの偽の競合も `3/spurious`）・`judge-version-conflict-on-never-settled-key-with-other-writer-has-basis`（そろえていないキーにサーバーの他者が書いていれば違反なし）・`judge-write-after-serverwins-discard-lost-is-a-violation`（ServerWins の破棄の後の書き直しが報告なしに消えると `3/lost`。台帳の `5/local-discard` も出る）。窓を始める条件は全転送の決定的な行 `window-download-only-run-keeps-pending-delete-then-reinsert-reports-missing`・`window-sync-excluding-table-keeps-pending-delete-then-reinsert-reports-missing`・`window-failed-sync-keeps-pending-delete-then-reinsert-reports-missing` が守る（受信だけ・表を除外・送信の失敗の実行の後は端末の未送信の削除が残り、作り直しの MissingOnServer の根拠はサーバーの削除）。
  - 外部キー：`judge-foreign-key-existing-violation-is-not-counted`・`judge-foreign-key-new-violation-is-counted`・`judge-foreign-key-new-violation-in-thrown-run-is-counted`・`judge-foreign-key-swapped-violation-is-counted`・`judge-foreign-key-reinserted-violation-is-not-counted`。
- 消えたキーの使い回し（6 本目の乱数）で見つけた台帳の取りこぼしの直し（夜間の種 133・343・654。どれも製品は docs どおりで、台帳が違反と取り違えた）：
  - 状態の面の観測は、未送信を片付けうる実行の後に両方に行の無いキーを「知らない」へ倒すとき、端末のそのキーの削除の持ち分（内容が無い）を妨げに数えない（削除は送られたか、サーバーが知らない行の削除として捨てられた。持ち分はこの後で下りる）。数えないと、同じ端末が消えたキーを使い回したとき観測が前の「知っている」のまま残る。行 `reuse-deleted-folder-key-added-and-deleted-again-server-does-not-know-it`（全転送）。
  - 照合 2（決定の後の編集）と照合 3（持ち分の消失）は、実行の始めの観測でサーバーがその行を知らなかった端末の削除（版ありの表・観測が決められる行。`SyncModelRun.DeletesRowServerNeverKnew`）を消失に数えない（エンジンはサーバーが一度も知らなかった行の削除を送らずに捨て、同じキーにほかの書き手が後から作った行は別の行）。行 `reuse-key-server-creates-row-after-device-deletes-unknown-row-takes-server-row`（全転送）。
  - 消失なしの行の期待は行の書き込みの位置だけで決める（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-model.md`「同期のモデル（SyncModelRuntimeTests）」の「消失なし」）。行 `sw-discarded-row-edit-then-blob-only-write-uploads-blob-with-server-row`（全転送）。
  - mutation 実証済み（3 つの直しを 1 つずつ戻すと対応する行が赤。照合 2・3 の除外を観測に依らず掛けると `judge-local-discard-of-delete-on-row-brought-in-without-blob-failure-is-a-violation` が赤）。観測の倒し方で中身のある持ち分まで数えない形（今回より前からの条件）は、端末の行が無いのに中身のある持ち分が残る形を照合 3 が先に名指しするので、どの行でも赤にならない。
- 守りの薄い点：
  - 数えるだけの窓（宣言が偽の端末）のうち blob の読み出しの失敗は行の単位で判定する。同じ実行のほかの品目が同じ状態になる形は違反になる（偽の赤の向き）。出たら、表の単位（その実行でその端末の失敗が当たり、行が blob を持つ表の行）へ広げる。
  - ダウンロードの側の窓（ほかの書き手の変更）は、普段の種にも決まった形の行にも例が無い。
- mutation 実証済み（照合と下ろす規則を 1 つずつ壊す・控えの立て方と外し方・数えるだけの窓の条件・外部キーの表明の比べ方。逆向きの規則の端末の書き込みの条件を外して編集の無い品目の行の決定も外すと `judge-carry-item-row-overwrite-is-a-violation`、逆向きの規則を blob の内容の比較で決めると `judge-carry-item-row-overwrite-after-engine-copied-blob-is-a-violation`、決定を果たしていない決着の行も果たした決定に入れると `judge-lww-serverwins-settlement-without-basis-is-spurious`・`judge-undeclared-carry-lww-serverwins-settlement-without-basis-is-spurious`、実行の前の未送信の行をすべて届かなかった行に数えると `judge-unfulfilled-reparent-delete-refusal-without-basis-is-spurious`、値の手放しの割り引き `IsReleased` を常に偽にするか根拠の判定 `HasHolder` だけ割り引きを外すと `judge-unfulfilled-release-unique-refusal-without-basis-is-spurious` が赤）。

### エンジンの端末

- 端末 `SyncModelEngineDevice`：トリガーでローカルの変更を記録し（`SyncLocalTracking.Ensure`）、開くたびの確認（`SyncLocalTrackingGuard`）で包んだ接続ファクトリ（`ObservedSqlConnectionFactory`）から素の生成 Repository 4 つ（何にも包まない）と `SqliteLocalRowStore` を作り、4 表の `SyncTable` で組んだ `SyncEngine` で同期する端末。同期のモデルの端末はこの 1 種類で、世界の組み方の端末の作り方の既定（`SyncModelWorldOptions.CreateDevice`＝`SyncModelEngineDevice.CreateAsync`）。
  - エンジンの宣言 `CarriesServerWinsDecision` は真。
- 決定的なシナリオは、直結・HTTP・実 SQL Server の Theory と HTTP × 実 SQL Server の夜間の Fact がこの端末で流す（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「決定的なシナリオと Theory」）。
- クラス `SyncSupportAdoSqliteEngineRuntimeTests`（直結・コンテナなし）が流すもの：乱数の種・小さい塊の端末（下の節）・決まった形の行（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-engine-rows.md`「同期のエンジンの決まった形の行」）。決定的なシナリオを 1 回で全部の道の端末で流すのは直結の Theory（`SyncModelRuntimeTests.Scenario_FailsExactlyAsListed`）。
  - 乱数の種（`SyncSupportAdoSqliteEngineRuntimeTests.RandomSeeds_ConvergeWithoutLoss`）：本体 `SyncModelRuntimeTests.RunRandomSeedsAsync` に、組 `SyncModelRandomSuite`（世界の作り方・種の決め方・既知の失敗の一覧・網羅しない組・空振りの守りの並び）を渡して流す。
    - 直結の組は `EngineSuite`：既知の失敗の一覧は `SyncModelKnownFailures.EngineSet`（空）、網羅しない組は範囲 `SyncModelDimensions.EngineScope` の `SyncModelDimensions.EngineGaps` と `SyncModelOutcomeDimensions.EngineGaps`（空）、空振りの守りは `SyncModelRuntimeTests.GuardedRunChecks` と夜間だけの `carry-edit-lost`。
    - 種の指紋の記録は `SyncModelRuntimeTests.Seeds`・`WideSeeds` の決め方で照合する（指紋は生成器の設定と最初の形の中身から作り、端末に依らない）。
    - 夜間の目印を持つ（`NightlyEngineTrait.Selected`）。種の決め方は組が持ち（`SyncModelRandomSuite.Seeds`・`WideSeeds`）、直結の組は `SyncModelRuntimeTests.Seeds`・`WideSeeds` そのもの（夜間は 1200＋広い世界 240）。
    - 種を全部のコアで並列に流すので、流れている間は同じジョブのほかのテストも遅れる。夜間の 3 夜（2026-11-24・25）は 400＋広い世界 80 の種で 1.1〜1.7 分で、今の数では約 3 倍（遅いランナーで約 5 分）に伸びる。伸びる分とほかのテストの遅れを足しても、integration-nightly-rest の段は目安の 50 分に余裕を残す（`tests/QuickER.Tests/TestSupport/CLAUDE.md`「夜間の深い実行」）。
- 直結のほかの転送の乱数の種は、転送のクラス（`SyncModelTransportRuntimeTests.cs`）が本体 `SyncModelSignatures.RunSeedsAsync`（種の決め方・正規化）にエンジンの端末の世界の作り方を渡して流す（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-scenarios.md`「HTTP・実 SQL Server の派生」）。
  - `SyncModelHttpRuntimeTests.RandomSeeds_OnlyKnownFailures`（HTTP・SQLite のサーバー役・コンテナなし）。
  - `SyncModelSqlServerRuntimeTests.RandomSeeds_OnlyKnownFailures`・`SyncModelSqlServerRuntimeTests.RandomFaultSeeds_OnlyKnownFailures`（実 SQL Server・Docker・`SqlServerSecondContainerCollection`。失敗の注入なしの組と注入の組）。`SyncSupportRemoteAdoSqlServerRuntimeTests` の同じ名前の 2 つ（HTTP × 実 SQL Server）。
  - 既知の失敗の一覧は `SyncModelEngineTransports.Known`（空で始める）。夜間の数は 200＋広い世界 40。
- 洗い替えの振る舞いは、端末の状態の表を読まない期待（実行の結果・例外の型・端末とサーバーの行・その後の同期が送るか）で書いた行が受け持つ。
  - `refresh-pending-refused-keeps-edit-that-next-sync-sends`（未送信があると断り、編集は残って次の同期で送られる）
  - `refresh-force-discards-pending-and-next-sync-sends-nothing`・`refresh-cycle-force-replaces-pending-and-next-sync-sends-nothing`（`Force` は未送信を捨て、次の同期は何も送らない。表どうしの循環のある図でも同じ）
  - `refresh-excluding-referring-child-refuses-and-next-sync-sends-edit`（範囲の外の子が範囲の行を参照していれば断る）
  - `refresh-written-rows-are-not-sent-by-next-sync`（洗い替えが書いた行を、次の同期が送らない）
  - `refresh-force-forgets-row-gone-on-both-sides-and-same-key-is-inserted`（端末とサーバーの両方で消えた行のキーで作り直した行が、挿入として上がる）
  - `refresh-refusal-order-outside-reference-before-pending`・`refresh-refusal-order-blob-loss-before-outside-reference`（洗い替えの拒否の順＝blob の損失 → 範囲の外からの参照 → 未送信）
  - `blob-refresh-discard-then-sync-does-not-send-empty-blob-back`・`blob-refresh-discard-empties-blob-of-row-written-after-retry`（blob を捨てる洗い替えの後、端末の blob が残らない。取り直しで書いた行も。後ろの行は、取得の途中にサーバーの他者が品目を新しいフォルダーへ移す形で、上限を固定するサーバー役では移した版が洗い替えに入らず次の同期で降りる＝`WhenServerFixesCeilingOp`）
  - `blob-refresh-discard-leaves-no-blob-on-row-changed-after-ceiling`（取得の直前にサーバーで変わった行：上限を固定するサーバー役では洗い替えに入らず次の同期で内容が降り、固定しないサーバー役では洗い替えで降りる。どちらでも端末の blob は残らない＝`WhenServerFixesCeilingOp`）
- 保留があるときのもう 1 回の取得は、行 `fk-parent-created-between-table-fetches-arrives-in-same-sync`（全転送）が持つ：フォルダーの表の取得の後・品目の表の取得の前にサーバーの他者が新しいフォルダーとその下の品目を作り、取得の上限を固定しないサーバー役ではその 1 回の同期で両方が入って打ち切りが残らない（エンジンは保留した子を同じ実行のもう 1 回の取得で取り直す）。固定するサーバー役では `WhenServerFixesCeilingOp` で「その同期には入らず、次の同期で入る」を表明する。
- mutation 実証済み（洗い替え：未送信の拒否を外す・`Force` で捨てない・範囲の外の参照の拒否を外す・拒否の順を入れ替える・エコーを飛ばす・サーバーに無い行を消さない・両方に無い行の状態を消さない・blob を空にしない・空にした表の確かめを外す、のそれぞれで対応する行が赤。同期：保留があるときのもう 1 回の取得を外すと `fk-parent-created-between-table-fetches-arrives-in-same-sync`、写し待ちの列を端末が書いた後も写す〔写す前と書き込みのロックの中の 2 つの確かめを両方外す〕と `blob-owed-copy-keeps-unsent-local-blob` が赤）。

### 小さい塊の端末

同期のエンジンの塊ごとに確定する経路（仕組みは `src/QuickER.Runtime.Sync/CLAUDE.md`）は、エンジンの internal の値を小さくした端末で、同期のモデルをそのまま流して確かめる。

- 端末：`SyncModelEngineDevice.OnSmallChunks(世界の作り方, 道の数え手)`。エンジンの端末と同じ部品で、塊へ入る閾値を 2 行・塊の大きさを 2 行にする（`SmallChunkThreshold`・`SmallChunkSize`）。塊の経路のトランザクションの間の隙間（`ChunkWriteGap`）は 0 にする（2 行の塊はトランザクションが多く、隙間を置くと照合が長くなる。隙間は結果を変えず、決まった形の行 `chunk-write-transactions-leave-gap-for-other-writers` が見る）。未送信の無い 3 行以上の取得（同期・受信だけ・洗い替え。洗い替えは `Force` で捨てる行を未送信に数えない）が塊の道を通り、未送信のある実行と小さい取得は 1 回で全部の道を通る。
  - 道の数え手 `SyncModelDownloadRoutes` は、エンジンの internal の口（`DownloadRouteObserved`・`CarriedRowsApplied`）につないで、道ごとの実行の数と、最後の段が持ち越した行の数を数える（スレッドをまたいで足す）。
- 1 回で全部の道との照合（共通の本体 `SyncModelSmallChunkScenarioRuns.AssertMatchesDirectAsync`）：転送の Theory が流す行（`SyncModelScenario.RunsOn`）を、その転送の世界の小さい塊の端末で流し（`SyncModelScenarioLedger.RunAsync`・既知の失敗の一覧 `SyncModelKnownFailures.EngineSet`。結果は `green`・`known`・`differs` の 3 つ）、`green`・`known` でない行を、塊の道で結果の違う行とする。直結の Theory は同じ行が 1 回で全部の道の端末で一覧どおり（空＝緑）であることを、転送の Theory は直結と同じ違反になることを表明するので、塊の道の結果が 1 回で全部の道と同じなら違う行は無い。
  - 転送は 3 つ：直結（`SyncSupportAdoSqliteEngineRuntimeTests.SmallChunkScenarios_MatchDirect`）・HTTP × SQLite のサーバー役（`SyncSupportRemoteAdoSqliteSmallChunkRuntimeTests`）・実 SQL Server（`SyncSupportAdoSqlServerSmallChunkRuntimeTests`・Docker・簡易 DSL の総当たりと同じ `SqlServerDslFuzzContainerCollection`＝種を使わず夜間に流れないので、普段の CI で空きのあるコレクションに置く。理由と実測はコレクションの remarks）。塊の経路は取得のページを流しながら塊を確定するので、取得の上限を実行の始めに固定するか（`ISyncModelServerRole.FixesFetchCeilingAtRunStart`）と、HTTP のページ分けと再開点の Base64 の往復に依る（転送に依らない古い読みの見分け・未送信を捨てる口は、作らない形の宣言 SyncModelNotGenerated の項目 stale-entity-saves・pending-discard に根拠を書いた）。HTTP × 実 SQL Server は流さない（実 SQL Server の上限の固定と HTTP のページ分けは、それぞれの転送が持つ）。
  - 違う行は、理由の宣言 `SyncModelSmallChunkScenarioDifferences` と転送ごとに 2 方向に照合する（宣言の無い違う行も、宣言があるのに 1 回で全部の道の実行と同じ結果の行も赤）。どの転送でも違う行は `All`、1 つの転送でだけ違う行は `TransportOnly`。理由には、塊の経路が違う答えを出す仕組み（削除の段が塊より前・キーを行より先に取る順・塊ごとの確定・取得の上限の固定）を書く。今の宣言は `All` の 1 行（`chunk-delete-stage-parent-gone-after-next-sync`＝削除の段で残した親が次の同期まで端末に残る）。
  - 空振りの守り：塊の道を通った実行のある行が 0 行なら赤。印 `SyncModelScenario.CarriesAcrossChunks` のある行は、持ち越しが 1 行以上起きなければ赤。
- 乱数の種（`SyncSupportAdoSqliteEngineRuntimeTests.SmallChunkRandomSeeds_ConvergeWithoutLoss`）：直結の組 `EngineSuite` と同じ本体に、組 `SmallChunkSuite`（端末の作り方・夜間の数・夜間だけの空振りの守りだけが違う）を渡す。生成器・次元表・作らない形の宣言・種の指紋の記録は直結の組と共有する（新しい生成器の部分を持たない）。
  - 普段の数は直結の組と同じ（60＋広い世界 48）。夜間の数は普段の 4 倍（240）で、広い世界の種は普段と同じ 48。
    - 理由：この組の種も並列に流れてランナーを使い切る。夜間の Integration のジョブが目安の 50 分を超えていた間は普段の数のままにし、ジョブを 2 つに分けた後の 3 夜（2026-11-24・25）で integration-nightly-rest の段が目安の内（13.1〜21.1 分）に戻り、この組が 0.5 分だったので上げた（上げた後の 4 夜〔2026-11-26〜28〕の実測で 0.94・0.92・1.29・1.03 分）。塊の経路の形は、普段の CI で直結の Theory との照合が全行を流す。
  - 既定の種の数のとき、道 Single と Chunked がどちらも 1 回以上起きたことを `CoverageGuard` で表明する（Refused は乱数の種では起きず、決まった形の行 `chunk-download-route-cells` が持つ）。
  - 夜間だけの空振りの守り（`NightlyGuardedRunChecks`＝戻せなかった行の決定の後の編集の照合）は、この組は持たない。その照合が起きるのは未送信の行がある実行だけで、未送信のある実行は小さい塊の端末でも 1 回で全部の道を通る。守りは直結の組が持つ。
- 塊をまたぐ形の決定的なシナリオ（`SyncModelScenarios.Engine.LargeDownload.cs`・全転送。小さい塊の端末で形の両端が別の塊に入るよう、詰め物の行と版の順を決めてある）：
  - `chunk-selfref-parent-in-later-chunk`（子の版が親より古い）・`chunk-cross-table-cycle-both-new`（フォルダーが品目をピン留めし、品目はそのフォルダーの下）・`chunk-selfref-cycle-across-chunks`（親子の循環）・`chunk-unique-swap-across-chunks`（一意な値の入れ替え）・`chunk-taker-before-releaser`（後ろの塊の行が手放す値を前の塊の行が取る）。この 5 行は印 `CarriesAcrossChunks` を持つ。
  - `chunk-delete-stage-parent-gone-after-next-sync`：端末に親と子があり、サーバーで子を別の親へ付け替えてから親を消す。1 回で全部の道はその同期で親が消え、塊の道は次の同期で消える（行は「最初の同期の直後に無い」と「2 回目の同期の後に無い」の両方を表明し、前者の違いを宣言が受ける）。
  - どの行も、直結の Theory（1 回で全部の道）と小さい塊の端末の照合（塊の道）の両方で、`chunk-delete-stage-parent-gone-after-next-sync` の宣言した違いを除いて緑。
- 流していないもの：小さい塊の端末の転送（HTTP・実 SQL Server）。塊の経路は取得した行の数え方と適用だけで決まり、転送に依らない。塊をまたぐ形の行そのものは全転送で流れる。
