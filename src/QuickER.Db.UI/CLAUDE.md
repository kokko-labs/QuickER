# QuickER.Db.UI

DB 取込／DB 同期ダイアログ・接続プロファイル（connections.json＋DPAPI シークレット）の規則。
取込・差分・同期の計画そのものの規則は `src/QuickER.Provider/CLAUDE.md` の索引を開き、「読む順」から詳細のファイルを読む（このフォルダを読んだだけでは自動で読まれない）。

## 同期のプレビューの失敗

- DB 同期のダイアログは、同期スクリプトのプレビューの生成に失敗したら、例外を外へ出さずにステータス行で知らせる。
  - `UpdatePreview` は差分の項目の `IsSelected` の購読から直接呼ばれるので、例外が抜けると WPF の未処理例外になる（名前・型の信頼境界の検査が、DDL・同期の入口で例外を投げるため）。
  - ガード：`ImportSyncTests`（行 `sync-dialog-preview-generation-failure-reports-status`・`sync-dialog-refresh-preview-failure-keeps-reason`）。mutation 実証済み。

## 同期スクリプトの保存

- 同期のダイアログの「SQL を保存」（`SaveScriptCommand`）は、画面のスクリプトを実行せずにファイルへ書く。実行器と取込を呼ばず、差分を変えず、ダイアログを閉じない。
- 保存できるのは、再計算・実行の最中でなく、画面にスクリプトがあるときだけ（`CanSaveScript`）。コマンドの本体も同じ判定で断る。
- 作り直す表・破壊的な変更・計画の警告・外す制約のどれかがあれば、保存先を選ぶ前に警告つきで 1 回確かめる。詳細は実行の確認と同じ `BuildConfirmDetails` で組み、文言を写さない（破壊的な変更の数え方は「破壊的な変更の知らせ」）。
- ファイルの先頭にも同じ警告を英語で書く（`BuildEnglishDetails`＝同じ関数を UI 言語だけ中立にして呼び、必ず元へ戻す。間に `await` やダイアログをはさまない）。
- 書く内容（スクリプト・警告・破壊的な変更の有無）は、確認を出す前に 1 度に決める。確認の後に読み直すと、確認が出ている間の選択の変更で、確かめたものと違うスクリプトや、警告の抜けたスクリプトを書く。
- 書き込みに失敗したらモーダルで知らせ、既存のファイルは元のまま残る（`src/QuickER.Provider/CLAUDE.ddl-names.md`「同期スクリプトのファイルの書き出し（SyncScriptFile）」）。
- ガード：`ImportSyncTests`（組の不変条件 15〜18 と行 `sync-dialog-save-*`）・`SchemaSyncDialogViewTests`（ボタンの配線と有効・無効）。mutation 実証済み。

## 外れたままの制約の知らせと「元に戻す」

- 止まった同期の後に外れたままの制約は、`ConstraintRestoreViewModel`（同期のダイアログの `Restore`）が、知らせ・一覧の帯・「元に戻す」・「一覧から外す」・戻す SQL の保存を受け持つ。何が外れたままかは `MissingConstraintTracker` だけが答え、画面は当てない（`src/QuickER.Provider/CLAUDE.sync-restore.md`「外れたままの制約の一覧」）。
- 同期が止まったら（断られた・実行器が例外で抜けた）、DB を読み直してから 1 件だけ知らせる。外れたままの制約があれば「元に戻すか」を同じ知らせで聞き、無いか、DB を読めなければエラーで知らせる。読み直しの間も閉じられない。
- 戻すのは利用者が承知したときだけで、流す前に必ず読み直す（知らせを読んでいる間に、つながったままの前の文が終わっていることも、ほかの人が付けていることもある）。1 つずつ流し、断られても次へ進む。実行器が例外で抜けたら残りを流さず、流さなかったと理由に書く。終わったらもう 1 度読み直して、結果を 1 件で知らせる。
- 外れたままの制約がある間は、自動で閉じず、閉じる前に確かめ、次の実行の確認にも、止まる変更の次（無ければ先頭）に一覧を出す。控えは閉じると失われるので、止まった後に DB をまだ読めていない間も、閉じる前に確かめる。
- 一覧は制約ごとに 2 行（名指しと、字下げした定義）で書き、変える途中だったことの知らせと断られた理由はその下に置く。名指し・定義・理由の文は `ConstraintText` の 1 か所で組む。
- 戻す SQL は、同期の前（選んだ変更の計画が外す制約）と、止まった後（外れたままの制約）の 2 か所で保存できる。実行器も取込も呼ばず、ダイアログを閉じない。前の方は、計画が外す制約が 1 つも無ければ押せない。選んだ削除は数えない。2 つのボタンは帯と見出しに分かれるので、それぞれに ToolTip を付ける。
- SQLite では、一覧も戻す SQL のボタンも出さない（`ISyncScriptBuilder.RestoreRunNotes` が `null`。同期が 1 つのトランザクションで巻き戻る）。
- 壊すと：消えた外部キーに利用者が気づかず、親の無い行が入る。読み直さずに流すと、在る制約を付けようとして断られ、戻せなかったと知らせる。
- ガード：`ImportSyncTests`（組の不変条件 11・23〜26 と行 `sync-dialog-stopped-*`・`sync-dialog-restore-*`・`sync-dialog-dismissed-*`・`sync-dialog-unchecked-*`・`sync-dialog-save-restore-sql-*`）・`SchemaSyncDialogViewTests`（2 つの保存のボタンのコマンドと ToolTip の組）。mutation 実証済み。

## 外す制約の知らせ

- DDL を文ごとに確定する方言（MySQL・Oracle）で、途中で止まると外れたまま残りうる制約があれば、実行と保存の確認・保存した SQL の先頭のコメントで全部を名指しする。どの制約かは `DetachedConstraintNotice` が答え（`src/QuickER.Provider/CLAUDE.sync-restore.md`「戻す文」）、画面は当てない。
- 一覧は `ConstraintText.DetachedList` の 1 か所で組む。後で付け直す・名前か定義を変えて付け直す・付け直さないの 3 つに分け、件数・名前・定義を書く。名前と定義の書き方は、止まった後の一覧と同じ関数を通す。
- 位置は、`BuildConfirmDetails` が組む詳細のいちばん後ろ。並びは、止まる変更 → 前の同期で外れたままの制約（実行だけ）→ 作り直す表・失われるもの・計画の警告 → 外す制約 → 変えるテーブルの設定（実行だけ。「変えるテーブルの設定の一覧」）。数が多くなりうるので、前に置くと利用者が決めることの要る知らせを画面の外へ押し出す。
- 見出しは実行と保存で分ける。実行は止まった後に画面で戻せることを、保存は戻す SQL も保存しておくことを書く（ファイルを流す人の手元には、戻すための画面が無い）。
- 制約をいったん外すのは破壊的な変更（列の型・キーの変更や削除）を選んだときだけなので、保存の前の確認はこの知らせが無くても出る。知らせのための確認の条件は別に作らない（詳細が空でなければ確かめる）。
- 見出しは「外します」と書き、「いったん」と書かない（付け直さない制約も名指しする）。3 つの組の間は 1 行空ける。
- 見出しは 1 行に 1 文か 2 文で切る。詳細の欄は折り返さないので、長い 1 行にすると、戻し方が既定の幅の外へ出る。
- 壊すと：止まった同期が制約を外したまま残すことを、利用者が流してから初めて知る。保存した SQL を流す人は、戻す手立てを持たないまま流す。
- ガード：`ImportSyncTests`（行 `sync-dialog-detached-*`・組の不変条件 29）。

## 変えるテーブルの設定の一覧

- 流す計画が変えるテーブルに、図に入らない設定（インデックス・トリガー・CHECK・既定値など）があれば、実行の確認と、断られて止まった後の知らせに一覧を出す。文は `TableObjectsText` が組み、種類の見出し・印・数え方はプロパティパネルのカードと同じ `DatabaseObjectText`（Provider）から引く。
- **見せるだけで、何も当てない**。差分・計画・スクリプトへ渡さず、「断られそうか」「どのテーブルで止まったか」を一覧から推し量らない（方言ごとの断る条件を画面が持つと、DB の答えと割れる）。
  - ガード：`rule:database-objects-not-read`・`ImportSyncTests`（組の不変条件 30）。
- **置く場所は詳細のいちばん後ろで、要約と、その前の知らせを変えない**。止まった後は、外れたままの制約の一覧の後ろ。利用者が決めることの要る知らせを、画面の外へ押し出さないため。
  - ガード：`ImportSyncTests`（組の不変条件 31・行 `sync-dialog-objects-stopped-after-missing-constraints`）。
- **「SQL を保存」の確認と保存するファイルには出さない**。`BuildConfirmDetails` は保存の確認・ファイルの先頭・流す SQL が無いときのステータス行も使うので、そこへ入れずに `ConfirmExecution` が足す。
  - ガード：`ImportSyncTests`（組の不変条件 30・行 `sync-dialog-objects-save-is-unchanged`・`sync-dialog-objects-empty-script-is-unchanged`）。
- **「読めなかった」（`null`）と「無い」（空）を混ぜない**。読めなければそう知らせ、無ければ何も出さない。DB に在るテーブルを変えない同期（足すだけ）では、読めなくても知らせない。
  - ガード：`ImportSyncTests`（組の不変条件 31・行 `sync-dialog-objects-execute-unread`・`sync-dialog-objects-execute-unread-only-added-table`・`sync-dialog-objects-lookup-unread-and-none`）。
- **止まった後は、テーブルは流す前に控えた計画から、設定は読み直した DB から取る**。読み直すと計画も作り直すので、後の計画から取ると、適用の済んだテーブルが抜ける。前の一覧を使うと、もう無い設定を出す。
  - 実行器が例外で抜けたとき（断られた文があったとは限らない）と、DB を読み直せなかったときは出さない。
  - ガード：`ImportSyncTests`（行 `sync-dialog-objects-stopped-*`）。
- 変えるテーブルは計画の文の種類から決め、外部キーは子のテーブルだけを数える。知らない種類の文は例外にする（文の種類を足したときに、黙って抜けないため）。名前から DB のテーブルを引く決まりは `src/QuickER.Provider/CLAUDE.import.md`「データベースにだけある物の一覧」。
  - ガード：`ImportSyncTests`（行 `sync-dialog-objects-tables-of-every-step`）。
- 詳細の欄は折り返さないので、既定値のある列の並びは、既定の幅に収まる所で改行する。
  - ガード：`ImportSyncTests`（行 `sync-dialog-objects-execute-wraps-default-columns`）。
- どれも mutation 実証済み。

## 破壊的な変更の知らせ

- 実行と保存の確認は、流すスクリプトに破壊的な変更（削除・型の変更）が残れば、作り直す表の有無に依らず要約でそう知らせ、消える表と列を詳細で名指しする。作り直しの文だけを出すと、SQLite で表や列の削除が知らされずに流れる。
- 数えるのは、選んだ破壊的な変更のうち計画に残ったもの（`PlannedDestructiveItems`）。計画が外した変更は流れないので数えない。列の変更は、計画が NULL 許容化だけを外して型の変更を代わりの項目で流すことがあるので、同じ列の変更が文に残っていれば数える。
- 計画が選んだ変更を全部外して流すスクリプトが無いときは、外した変更と理由をステータス行に続ける（`DescribeEmptyScript`）。
- ガード：`ImportSyncTests`（組の不変条件 20 と行 `sync-dialog-destructive-*`・`sync-dialog-execute-column-drops-excluded-by-plan-are-not-listed-as-losses`・`sync-dialog-execute-with-every-change-excluded-tells-why`）。mutation 実証済み。

## 外した変更の引き継ぎ

- 利用者が選択を外した変更（全解除を含む）は、ダイアログを閉じるまで、差分の取り直しをまたいで外れたままにする（`DeselectedChanges`）。取り直しは差分の項目を作り直すので、控えないと、外した変更が次の実行で知らないうちに流れる。
- 控えは変更の種類・表・列・制約の名前の鍵で持ち、型や説明の中身を入れない（取り直しの間に中身だけが変わっても、外したままにする）。入れ直した変更は控えから消す。
- 引き継ぐのは外す向きだけ。既定で外れている変更（破壊的な変更・列の並べ替え）は、利用者が入れていても取り直しで外れる（黙って選ばない）。
- 控えは選択の購読より先に当てる（当てるたびにプレビューを作り直さない）。
- ガード：`ImportSyncTests`（組の不変条件 19 と行 `sync-dialog-deselected-*`・`sync-dialog-select-all-clears-deselected-changes`・`sync-dialog-change-off-by-default-is-not-counted-as-deselected`・`sync-dialog-each-change-deselected-alone-stays-alone`）。mutation 実証済み。

## 初めから選ばない追加と「このままでは止まります」の欄

- 初めから選ばない追加の理由と待つ相手・止まる変更の理由と通し方は、計画の側（`src/QuickER.Provider/CLAUDE.sync-refused.md`）が答え、画面は文にするだけ。文は `ChangeRefusalText` の 1 か所で組み、差分一覧の行の下の文（`Hold`）と、確認の詳細・保存した SQL の先頭の段落（`Stops`）が同じ理由に同じ文を使う。知らない理由は例外にする。
  - 1 つでも、この差分の変更では無くならない理由が残るなら、待つ相手を出さない（選んでも通らないものを勧めない）。
  - 一緒に選べば通る変更が `null`（調べていない）なら、その行を出さない。「無い」とは書かない。
- 止まる変更があれば、実行と保存の確認は要約の先頭で件数を、詳細の先頭で変更の全部を知らせる。知らせても、ボタンは止めず、確認も増やさない。
- 選択を変えるたびに、待つ相手が全部選ばれた追加を選ぶ（`InitialSelection.ItemsToFollow`）。利用者が外した追加は選ばず、相手を外しても自動では外さない。
- 差分一覧の行は、理由の文が付くので折り返す。種類の列は、一番長い表示名が 1 行に収まる幅にする。
- 壊すと：断られる変更が知らされずに同期が止まり、暗黙コミットの方言では前の変更が残る。文を写すと、一覧と確認で同じ変更の理由が食い違う。
- ガード：`ImportSyncTests`（組の不変条件 27・28 と行 `sync-dialog-waiting-*`・`sync-dialog-stops-*`）・`SchemaSyncDialogViewTests`（折り返しと種類の列の幅）。mutation 実証済み。

## 同期先の名前

- 同期のダイアログが出す DB の名前（実行の確認・保存するファイルの先頭）は、`IDatabaseProvider.GetDatabaseName` で方言に聞く。接続設定（`DbConnectionSettings`）は方言をまたぐ共用の型で、使わない欄にほかの方言の値が残りうるので、画面が欄を選ばない。
- Oracle は、接続文字列と同じ `OracleConnectionStringFactory.ServiceOf`（`ServiceName`。空か空白だけなら `Database`）を通す。別々に決めると、確認に出した名前と違うサービスへ DDL を流す。
- 保存するファイルでは、SQLite はファイル名だけを書く（フルパスに利用者の名前が入りうる）。これは画面の側の都合なので、`SavedDatabaseName` に置く。
- ガード：`OracleProviderTests.GetDatabaseName_MatchesServiceOfConnectionString`（接続文字列の中のサービス名との一致）・`ImportSyncTests`（行 `sync-dialog-execute-server-dialect-confirm-shows-database-oracle` など 4 方言・行 `sync-dialog-save-*`）。mutation 実証済み。

## 接続プロファイルの暗号ファイルの順序
- 暗号ファイルは「消すのは JSON の書き込みの前・書くのは JSON の書き込みの後」の順で扱う。
  - 暗号ファイルのパスは接続先に依らない（前回接続は固定名 `last-connection.dat`・プロファイルは Id ごと）。「JSON → 暗号ファイル」の順で 2 段目だけが失敗すると、新しい接続先と古いパスワードの組が残り、そのまま接続すると前の接続先の資格情報を別のサーバーへ送る。
  - 逆順（暗号ファイル → JSON）も、JSON が失敗すると古い接続先と新しいパスワードの組が残るので採らない。
- `SqlConnectionProfileStore` の書き込み 4 つ（`SaveLastUsed`・`Upsert`・`Rename` の置き換え先・`Delete`）がこの順を守る。どの段の失敗・クラッシュでも残るのは「暗号ファイルの無いプロファイル」（パスワードは空欄＝再入力）か書き終えた状態だけで、孤児の暗号ファイルも残らない。
- 引き換えに、JSON の書き込みが失敗すると古いプロファイルの保存済みパスワードを失う（利用者判断で受け入れ済み）。
- 名前だけの変更（`Rename`）は接続先を変えないので、対象の暗号ファイルに触れない。
- プロファイルの一覧を丸ごと差し替える `SaveAll` は暗号ファイルを持ち回れない（接続先を変えた Id の古い暗号ファイルが残る）ので持たない。
- OK の前回接続の記録の失敗は、確定を止めずに `ShowError`（`DbConnection_LastUsedSaveFailed`）で知らせる。
- ガード：`ProfileStoreTests`（OS との境界のエンジンの接続プロファイルの保存の表。行 `pairing-failed-*`＝入口 7 つ × 暗号ファイルを掴む・connections.json を掴む・暗号ファイルのフォルダに作成を拒否する、の 17 通り（作成の拒否は新しいパスワードを書く 3 入口＝前回接続・Upsert・置き換えつき Upsert）で、残った暗号ファイルがどれも JSON のその位置のプロファイルの接続先のパスワードであること・孤児が無いこと・失敗が返ること。行 `pairing-success-*` の 3 件と `pairing-rename-keeps-password-of-same-server`。全行に共通して、connections.json のフォルダと暗号フォルダに一時ファイルが残らないことも確かめる）・`ConnectionDialogTests` の行 `delete-secret-delete-fails-reports-and-reloads`・`rename-replaced-secret-delete-fails-reports-and-reloads`・`ok-last-used-secret-write-fails-confirms-and-shows-error`・`OsBoundary/ProfileStore`（行 `pairing-*`）・`Ai/DbConnectionDialog`（行 `delete-secret-delete-fails-*`・`rename-replaced-secret-delete-fails-*`・`ok-last-used-secret-write-fails-*`）。mutation 実証済み。

## 接続プロファイルの（DBMS, 名前）の一意

- 保存済みのプロファイルは（DBMS, 名前）で一意にする（どちらも大文字小文字を無視）。判定は `SqlConnectionProfile.HasEntryKey` の 1 か所で、接続ダイアログの上書き先・名前の変更の衝突の探し方と、ストアの書き込みの判定がこれを使う（比べ方が食い違うと、ダイアログが別物とみなした名前をストアが断るか、ダイアログが確認した上書きをストアが複製として書く）。
- `SqlConnectionProfileStore` の `Upsert`・`Rename` は、書き込み用の 1 回の読み取りの一覧で、対象でも置き換え先でもない同じ（DBMS, 名前）を見つけたら、何も書かずに `ConnectionProfileNameConflictException`（衝突したプロファイルを持つ）を投げる。
  - 判定を書き込みと同じ読み取りの上で行うので、呼び出し側の一覧の古さ（開いた後にほかのプロセスが同名を保存した）にも、上書きの確認を出している間の書き込みにも依らない。
  - `Upsert` は正規化の前に判定する（断ったときは渡したインスタンスも書き換えない）。`Rename` は対象が無ければ衝突より先に `false` を返す。
  - 上書きしてよければ、衝突したプロファイルの Id を置き換え先に渡す。以前の版や手編集でディスクに既にある同名の 2 つも、この形で 1 つにできる。
- 壊すと：ダイアログの一覧が古いまま保存すると、上書き先を見つけられずに同じ名前のプロファイルが 2 つでき、名前で上書き先を決める保存がどちらを指すか決まらなくなる。
- ガード：`ProfileStoreTests`（行 `conflict-*` の 6 行と、全行に共通の表明「書く手は、手の前に（DBMS, 名前）で一意だったディスクに同じ（DBMS, 名前）を作らない」）・`ConnectionDialogTests`（組の不変条件 9 の「行の終わりにディスクも一意」と、ダイアログの側の扱いは次の節）。mutation 実証済み。

## ダイアログとコマンドの状態の不変条件

- 接続ダイアログ（`DbConnectionDialogViewModel`）は、どの手の後にも次を守る。
  - 同期モードは方言を図に固定する（選択中の方言が変わらず、DBMS を選べず、別方言の前回接続・プロファイルを当てない）。一覧には固定した方言のプロファイルだけを並べる（`ReloadProfiles`）。並べると、別方言を選んだときに選択だけが残り（入力欄は前のプロファイルのまま）、名前の変更・削除が入力欄に出ていないプロファイルに効く。
  - 選択を付け替えたら、選んだプロファイルを入力欄と保存名の欄へ当てる（選択中のプロファイルと入力欄が別のプロファイルを指さない）。
  - 接続テストの実行中は OK で確定できない（取り消しはできる）。
  - 取り消せない上書き・削除は警告つきの確認（`ConfirmWarning`）だけで聞く。
  - ストアの失敗（connections.json を読めない中止・暗号ファイルの書き込みの失敗・同じ（DBMS, 名前）の衝突）は例外を外へ出さず、一覧をディスクの実体どおりに保ち、ステータス行で知らせる。エラーのモーダルは OK の前回接続の記録の失敗だけで、確定は止めない。
  - 一覧の読み込み（開くとき・書き込みの後の読み直し）で connections.json を読めなかったら（`SqlConnectionProfileStore.Read` の分類 Unavailable）、一覧と選択を空にし、`AreProfilesUnavailable` を立て、ステータス行で「読めない」を知らせる（`DbConnection_ProfilesUnavailable`）。読めなかった一覧を「保存されたものが無い」と同じ空として黙って出さない。
    - 開くときは、読めていない前回接続を復元しない。
    - 書き込みの直後の読み直しが読めなかったときは、ステータス行を成功・失敗の文で上書きしない（「一覧を読み直した」とも言わない）。ディスクは書き込みのとおりに残る。
    - 印が立っている間の保存は、上書き先を探す前に一覧を読み直す。まだ読めなければ何も書かずに中止を知らせる（`DbConnection_ProfileStoreUnavailable`）。読めたら、読み直した一覧で上書き先を探す（同名があれば警告つきの確認）。読み直さずに探すと、ディスクにある同名を見つけられず、確認なしに同じ名前のプロファイルがもう 1 つできる。
    - ストアの読む入口は状態つきの `Read()` 1 つで、一覧と前回接続を同じ 1 回の読み取りから返す。`Read()` は、書き込みの直後の読み直しだけが読めない・壊れたファイルを読む状況をテストが作るために virtual にしている。
  - 一覧の読み込みで connections.json が壊れていたら（分類 Corrupt＝JSON として読めない・旧配列形式・`Dbms` の無いプロファイルを含む。`Dbms` は `[JsonRequired]` で、無ければファイルごと壊れたものとして扱う＝ガードは `ProfileStoreTests` の行 `profile-without-dbms-is-backed-up-as-corrupt`）、一覧と選択を空にし、ステータス行で壊れていることを知らせる（`DbConnection_ProfilesCorrupt`。壊れたファイルの場所と、最初に壊れていたファイルの写しの場所＝`CorruptBackupPath` を入れる）。黙って空で出すと、保存済みの接続が消えたように見え、次の保存で退避されたことにも気づけない。
    - `AreProfilesUnavailable` は立てず、保存も止めない（書けばファイルは正常に戻り、ストアは書く前に 1 回だけ `connections.json.corrupt` へ退避する）。保存の前の読み直しは、読めないときだけ。
    - 書き込みの後の読み直し（保存・名前の変更・削除の成功の後、書き込みの失敗の後、同名の衝突の後）で読めない・壊れているときは、その文を残し、成功・失敗の文で上書きしない（`ProfilesNotListed`）。
  - 保存・名前の変更がストアに同じ（DBMS, 名前）の衝突で断られたら（開いた後にほかのプロセスが同名を保存した）、一覧を読み直し、衝突したプロファイルへの上書きを警告つきの確認で聞く（衝突したのが選択中のプロファイルでも聞く）。承諾なら、衝突したプロファイルを置き換え先にして 1 回だけ書き直す。書き直しも断られたら、確認を繰り返さずに何も書かずに止めて知らせる（`DbConnection_ProfileNameConflict`）。読み直しで一覧を出せなければ、確かめずにその文を残して止める（`ResolveNameConflict`）。
  - 読めない保存済みパスワードの暗号ファイルを、入力し直しなしに失わない。例外は利用者が「パスワードを保存」を外して保存したときで、保存をやめる操作として暗号ファイルを消す（断りの文 `DbConnection_SaveRefusedPasswordUnreadable` と docs/database.ja.md が案内する。組の不変条件 7 は手の前の入力でこの保存を記録して除く。ディスクの `SavePassword` を見て除くと、空欄のまま「保存」付きで上書きする退行もストアの正規化で見逃す。行 `edit-unreadable-uncheck-save-deletes-secret`）。保存・名前の変更の直後に入力欄を保存値で塗り直さない。
  - 「参照」「新規作成」のコマンドは、画面でボタンが出ているときだけ実行できる（参照は `ShowFilePath`＝SQLite・新規作成は `ShowCreateNewFile`。方言の切り替えで両方の CanExecute を通知する）。実行できると、画面に出ていない方言の接続設定にファイルのパスを書く。組の不変条件 15。
  - 確定して閉じるのは結果が入ったときだけ。SQLite の新規作成のファイルは OK で確定するまで作らず、作った後に掴まない（`src/QuickER.Provider.Sqlite/CLAUDE.md`「ファイルを掴まない接続」）。
- DB 取込（`DbImportCommandService`）は、図を高々 1 回だけ、取込が成功し・確認が要らないか承認され・図を読んだ時点と置き換える時点の世代が同じときだけ置き換える。終端の通知はちょうど 1 件（取り消し・確認を断ったときは 0 件）で、失敗はモーダル。確認は未保存なら警告つき。
  - 確認が要らないのは `DiagramReplacementCheck.CanSkipConfirmation` が真のとき（失うものが無いか構造が同じで、壊れるクエリ・説明の上書き・落ちる線と表・種類の変わる線のどれも無い。名指しする物は `src/QuickER.Provider/CLAUDE.sync-diff.md`「DB の取り直しのマージ」）。未保存の変更があっても、構造が同じならこの判定で確認を省く（未保存かどうかは「失うものが無い」の枝だけが見る）。行 `import-dirty-same-structure-skips-confirmation-and-replaces`。
- DB 同期は接続を確定した時点の図を目標にし、世代は比べない（確認を挟まずに図を 1 回読むだけ。「確認の間に変わった図」は取込だけ）。
- 同期のダイアログ（`SchemaSyncDialogViewModel`）は、実行中は閉じられず、最中は操作を受け付けない（最中に始めた再計算は DB を読み直さない）。確認を断ったら実行器を呼ばない。コミットした結果はモーダル 1 件で知らせてから差分を取り直し、止まった同期は、差分を取り直した後に 1 件で知らせる（「外れたままの制約の知らせと「元に戻す」」）。取り直しに失敗したら差分とスクリプトを残さない（古いスクリプトを流さない）。
  - 自動で閉じるのは、コミットし、取り直しが成功し、差分も外れたままの制約も 0 件のときだけ。取り直しの失敗も差分を空にするので、件数だけで閉じると、成功のモーダルの直後に失敗の理由（ステータス行）ごと黙って閉じる。コミットの後の取り直しの失敗は閉じずに `ShowError`（`SchemaSync_RefreshAfterCommitFailedMessage`）で知らせる（`RefreshCoreAsync` が失敗の例外を返す）。
  - 実行の失敗・例外の後の取り直しの失敗は、止まった理由と同じ 1 件のモーダルで知らせる（モーダルを 2 件続けない）。取り直しの理由はステータス行に残り、ダイアログは閉じない。
- 壊すと：同期の固定した方言と違う接続先へ DDL を流す・画面に出ていない別方言のプロファイルの名前を変える／消す・テスト中の確定で同じ DB を同時に叩く・失敗が黙って消える・読めなかった一覧や壊れたファイルを空として黙って出し、同じ名前のプロファイルを 2 つ作る・開いた後にほかのプロセスが保存した同名を確認なしに複製する・確認の間の変更を古い取込結果で上書きする・取り直せなかった古いスクリプトを流す・取り直せなかった同期を「図と DB が一致した」と見せて閉じる。
- ガード：`ConnectionDialogTests`・`ImportSyncTests`（どの行でも組が見張る。不変条件の一覧と出典の行は各組 `ConnectionDialogHarness`・`ImportSyncHarness` の XmlDoc。取り直しの失敗で閉じないことは組の不変条件 11 と行 `sync-dialog-execute-success-then-refresh-failure-stays-open-and-shows-error`。最中に始めた再計算が DB を読み直さないことは `ImportSyncHarness` の不変条件 14 と行 `sync-dialog-refresh-during-execute-does-not-reread-database`）・`Ai/DbImportSync`（どの行でも組が見張る）。mutation 実証済み。
  - 同期モードの一覧と選択：`ConnectionDialogHarness` の不変条件 3（同期モードの一覧と選択中のプロファイルは固定した方言のものだけ）と 13（選択を付け替えた手の後、保存名の欄が選んだプロファイルの名前）。行 `sync-mode-lists-only-fixed-dialect-profiles`・`rename-and-delete-sync-with-other-dialect-in-store-touch-only-listed-profile`・`rename-sync-to-name-of-other-dialect-profile-does-not-ask-and-keeps-it`。
  - 一覧を読めないとき：`ConnectionDialogHarness` の不変条件 6（`AreProfilesUnavailable` の間は一覧も選択も空で、ステータス行が知らせている）と 9（行の終わりにディスクのプロファイルも（DBMS, 名前）で一意）。開くときは行 `open-store-locked-shows-empty-list-and-reports-unavailable`。保存の前の読み直しは行 `save-after-store-locked-open-still-locked-writes-nothing`・`save-after-store-locked-open-released-rereads-and-asks-overwrite`。書き込みの直後の読み直しは行 `save-store-locked-right-after-write-reports-unavailable-and-keeps-write`・`rename-store-locked-right-after-write-reports-unavailable-and-keeps-write`・`delete-store-locked-right-after-write-reports-unavailable-and-keeps-write`・`save-write-fails-then-store-locked-at-reload-reports-unavailable`（組の手 `LockConnectionsFileOnNextRead` が、テストの派生のストアで次の `Read()` の直前に connections.json を掴む）。ストアの分類は `ProfileStoreTests`（行 `legacy-sweep-reads-by-json-state`）。
  - 壊れたファイル：`ConnectionDialogHarness` の不変条件 14（開いた直後に分類が Corrupt なら、一覧も選択も空で、ステータス行が壊れていることを知らせている）。行 `open-corrupt-connections-file-reports-and-shows-empty-list`・`save-after-corrupt-open-backs-up-and-lists-saved-profile`。書き込みの後の読み直しは行 `save-connections-file-corrupted-right-after-write-reports-corrupt`・`rename-connections-file-corrupted-right-after-write-reports-corrupt`・`delete-connections-file-corrupted-right-after-write-reports-corrupt`・`save-write-fails-then-connections-file-corrupted-at-reload-reports-corrupt`・`save-conflict-then-connections-file-corrupted-at-reload-stops-without-asking`（組の手 `CorruptConnectionsFileOnNextRead` が、次の `Read()` の直前に connections.json を壊す）。
  - 開いた後にほかのプロセスが保存した同名：行 `save-name-added-by-other-process-after-open-asks-and-declined-keeps`・`save-name-added-by-other-process-after-open-confirmed-replaces-it`・`save-selected-profile-whose-name-was-taken-by-other-process-asks-overwrite`・`rename-to-name-added-by-other-process-asks-overwrite`・`save-overwrite-confirm-while-other-process-replaces-target-asks-again`・`save-conflict-again-after-confirm-reports-and-writes-nothing`（組の `OtherProcessStore` が、同じ保存先の別のストアとしてほかのプロセスの代役をする）。
  - 接続ダイアログの網羅しない組は、起こり得ない組（Accepted）の 4 項目だけ。
