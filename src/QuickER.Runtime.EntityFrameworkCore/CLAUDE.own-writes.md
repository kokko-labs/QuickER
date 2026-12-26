# QuickER.Runtime.EntityFrameworkCore の詳細：Repository が自分で書く列と行

索引は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 変わった代替キーを自分で書く

- 代替キー（主キーでない一意制約を外部キーが参照する列＝`HasPrincipalKey`）は、EF Core が自分の `UPDATE` で書かず、追跡中に値が変わると変更検出が「part of a key」で例外にする（Save フックの Before が書き換えた場合）。
- そのため `WriteOwnColumnsAsync`（`_08_EfCore.scriban`）が、代替キーを持つ表の更新する行ごとに `SaveChanges` の前で次を行う。
  - 保存先のキーと行バージョンを読む。値が同じなら書かない（比べ方は `StoredValueEquals`：バイト列は中身で、`DateTimeOffset`〔値オブジェクトの中も〕は瞬間とオフセットの両方で比べる。`DateTimeOffset` の等値は瞬間だけを比べるので、オフセットだけを変えた代替キーを書かずに成功を返していた＝3 回目の効果測定の HB6。ガード：`BackendParitySqlServerRuntimeTests` の `alternate-key-offset-only-update`・`alternate-key-offset-only-graph-save`＝ConcurrencyFixture の `slots.starts_at`）。行が無い・Optimistic で版が古いなら書かず、下の「最初の当たらなかった行で止める」に従って知らせる。
  - 変わった列だけを `ExecuteUpdate` で保存と同じトランザクションの中で書く（Optimistic は版も条件にする）。値はホルダー経由のパラメータで送り、リテラルを埋め込まない。
  - 書いたら版を読み直して並行性トークンの元の値に入れ、代替キーの元の値を今の値にする（変更検出がキーの変更と見ない）。
- 最初の当たらなかった行で止める：行を保存の順（記録の順＝`GraphSaveOrder` の順）に書き、行が無い・Optimistic で版が古い行が最初に出たところで、その 1 行の `OwnWriteMissedException` を投げて後ろの行の代替キーを書かない（`SaveChanges` が書く行かに依らない）。呼び出し側は `SaveChanges` の `DbUpdateConcurrencyException` と同じに扱う（ロールバック → 試行の記録を戻す → 分類）。投げる前に、その行と書いていない後ろの行の代替キーの元の値を今の値にする（分類が走らせる変更検出がキーの変更と見ない）。
  - 理由：代替キーの書き込みは `SaveChanges` のどの文よりも先に走る。当たらなかった行を飛ばして続けると、その行がまだ持つ代替キーを後ろの行が取る書き込みが先に一意制約に断られ、同じ順に書く QuickER 版なら前の行の `SaveConflictException`（NotFound / Modified）を報告する保存が DB の例外になる（docs の EF Core モードの「版が古ければ書かずに SaveConflictException」に反する）。
  - 消えた行を insertWhenUpdateMissing で挿入へ切り替える行が 2 行以上あると、1 回の試行で 1 行ずつ切り替える。やり直しの上限は行ごとに数えるので掛からない（`SaveChanges` も当たらなかった文を 1 つずつ報告する）。
  - 代替キーを持たない表の行は、この書き込みを通らないので、`SaveChanges` の順で報告される。そうした行が前にあって後ろの代替キーの書き込みが断られる形（どの実装先でも断られる順＝code の入れ替えの保存に、他者が消した行がある）は、QuickER 版が前の行の競合を、EF Core 版が代替キーの断りを報告する。docs に受け入れた差として書き、決まった形のケース `alternate-key-gone-part-then-swap`（kit_parts の消えた行）が両方の値を固定する。実装先の一致の乱数の保存はこの形を作らない（作らない形の宣言 `BackendParitySqlServerSaveNotGenerated`）。
  - ガード：`BackendParitySqlServerRuntimeTests` の `alternate-key-taken-from-released-with-stale-optimistic`（手放す行の版が古いと、取る行より先に競合を報告する）と、`own-write-*-gone-graph-save-insert-when-missing-11-rows`（書く列の無い 3 つの表の形で、消えた 11 行を 1 試行 1 行ずつ挿入へ切り替え、全行が挿入される）、夜間の `GeneratedRuntime/ParitySqlServerSaves`（手放しと取りの役）。mutation 実証済み（`SaveChanges` が書く行の当たらなかった行を黙らせる・最後まで回してから投げる、のどちらでも、そのケースと夜間の 6 種が赤）。
- 読み直した版は、その試行のトランザクションの中にしか無い。そのため書き換える前の版を試行の記録（`OwnWriteAttempt`）に積み、試行が 0 行でロールバックしたら、分類（`IsRowGoneAsync`・`ResolveConcurrencyFailureAsync`）の前に逆順で元の版へ戻す（グラフ保存の while と `UpdateWritingOwnColumnsAsync` の while。1 つめと 2 つめの文脈で 1 つの記録を共有する）。コミットしたら記録を捨てる。
  - 戻さないと、同じ保存のほかの行の理由（消えた行の insertWhenUpdateMissing の挿入への切り替えなど）でやり直した試行が、DB に無い版を元の値として「版が進んだ」と判断して代替キーを書かず、`WHERE version = 読み直した版` が 0 行になって偽の競合（Modified）になる。
  - 分類の前に戻すのは、ForceOverwrite の保存先の値の採用（`OriginalValues.SetValues`）を後勝ちにするため。記録に入るのは、その試行で代替キーの UPDATE が通った（行のロックを持つ）行だけなので、同じ試行でその行が採用に回る組は作れず、順序の違いは観測できない（設計の理由で、守りは置かない）。
  - 代替キーの元の値（今の値にした印）は戻さない。次の試行の書き込みは、書くかどうかを保存先の値（ロールバックで戻った値）と今の値で決めて書き直し、変更検出の前に印を今の値にし直すので、戻しても上書きされて意味が無い。
  - 実行戦略の再試行は `ChangeTracker.Clear()` から登録し直すので、記録の外で元に戻る。
- 自分で書く行は、エントリの今の状態（`State == Modified`）でなく、保存が更新として登録した行（`WritesOwnColumns(TrackedOperation)`＝操作が Update で、表が自分で書く表）で選ぶ。
  - 理由：リモートの要求では `KeepStoredUnboundedBinaries` が除外した無制限バイナリ列を未変更へ戻すので、代替キーと除外した列だけを変えた行は試行の途中で Unchanged に見える。状態で選ぶと、その行の代替キーを例外なしに書かず、保存が成功を返す（リモートの EF Core のサーバーだけ。QuickER 版は書く）。
  - ガード：`BackendParitySqlServerRuntimeTests` の `own-write-alternate-key-and-excluded-blob-*`（ConcurrencyFixture の `manuals`＝代替キー `code` と除外した blob `body`・子 `manual_pages`。own-write の軸の水準 AlternateKeyAndExcludedBlob × ChildGone を含む）。mutation 実証済み（選び方を状態へ戻すと `manuals` のケースだけが赤）。
- 消えた行を挿入へ切り替えるか（`ResolveConcurrencyFailureAsync`）も、エントリの今の状態でなく、保存が更新として登録した行かで決める。判定は自分で書く行の選び方と同じ `UpdatesRow(TrackedOperation)` の 1 つ。
  - 理由：前の試行の `KeepStoredUnboundedBinaries` が Unchanged へ落とした行（リモートの要求の中の、代替キーと除外した列だけを変えた行）を、ほかの行の理由でやり直した次の試行の前にほかの書き手が消すと、状態では「更新でない」と読まれる。insertWhenUpdateMissing でも NotFound で断り、挿入する QuickER 版と割れる。
  - Unchanged から Added へ変えても、INSERT は今の値を書くので、除外した列にも送られた値（空か NULL。空でない値を持つ更新は、QuickER 版もリモートのクライアントも書く前に断る）が入る（QuickER 版の挿入と同じ）。登録も Insert へ変えるので、次の試行は自分で書かず、After のフックは Insert を受け取る。
  - 保存が登録していない行（利用者の `SaveChangesInterceptor` などが文脈へ足した行）が消えていたら、insertWhenUpdateMissing でも挿入せず NotFound で断る（オプションは保存へ渡した行のもので、登録の無い行を黙って挿入しない。設計の理由で、守りは置かない）。
  - 3 段目の行（2 つめの文脈）も同じ道を通る：2 つの文脈の行は同じ登録の一覧にあり、試行ごとに同じ `SaveContextAsync` が自分で書く処理と `KeepStoredUnboundedBinaries` を呼び、競合の分類もその一覧を受け取る。
  - ガード：`BackendParitySqlServerRuntimeTests` の `own-write-alternate-key-and-excluded-blob-gone-between-attempts-graph-save-insert-when-missing`（リモートの EF Core のサーバーで Unchanged の行が当たる）・`own-write-alternate-key-and-version-gone-between-attempts-graph-save-insert-when-missing`（状態が Modified のままの対照）。EF Core のコマンドの割り込みが、2 回目の試行の最初の文の前に親の行を消す。割り込みが 1 回だけ起きて行を 1 つ消したことを、結果を比べる前に確かめる。フックの Before・After の操作と除外した列の値も比べる。
  - 切り替えるのは更新の登録だけで、削除の登録の行が消えていたら insertWhenUpdateMissing でも NotFound で断る。切り替えると、消すつもりの行を入れ直して保存が成功を返す。ガード：`BackendParitySqlServerRuntimeTests` の `own-write-alternate-key-and-version-deleted-gone-between-attempts-graph-save-insert-when-missing`・`own-write-alternate-key-and-excluded-blob-deleted-gone-between-attempts-graph-save-insert-when-missing`。
  - やり直しは必ず終わる：切り替えは登録を更新から挿入へ 1 度だけ変え、挿入の登録は自分で書く行にも切り替えの対象にも戻らないので、回数は更新の行の数で抑えられる（保存先の値を採るやり直しは行ごとの上限 `MaxConcurrencyAttempts` を持つ）。挿入の登録も更新と読む判定や、切り替えで登録を変えない形にすると、代替キーの書き込みが当たらない行で終わらないやり直しになる。
- `ForceOverwrite` の削除の 0 行のやり直し（`IsRowGoneAsync`）は、削除の行に保存先の値をキーの列（主キー・代替キー）を除いて元の値に採る（`AdoptStoredValuesOfDeletion`）。更新の行は全部の値を採る（次の試行が代替キーを自分で書き直す）。
  - 理由：削除の行のキーの値が変わると、やり直しの変更検出が、読んだ後に他者が変えた代替キーを「part of a key」で断る（QuickER 版は削除する）。DELETE は主キーと採った版で行に当たる。
  - ガード：`BackendParitySqlServerRuntimeTests` の `alternate-key-code-stale-force-overwrite-*`（他者が code を変える Stale の水準）。mutation 実証済み（削除の腕を通さない・版の列も採らない、のどちらでも赤。削除の腕をいつも通す変異は、更新の行のキーの列が元から保存先と同じなので答えが変わらない同値の変異）。
- 呼ぶ位置：グラフ保存では Before のフックの後・明示のトランザクションの試行ごとの最初（`KeepStoredUnboundedBinaries` と `AdoptStoredForeignKeysAsync` は変更検出を走らせるので、その前）。`UpdateAsync` では、自分で書く行の表（`WritesOwnColumns` が真＝代替キーを持つ、または `SaveChanges` が書く列を持たない表）のときだけ、実行戦略の中の試行ごとのトランザクション（`UpdateWritingOwnColumnsAsync`）。
- 同じ保存で消す行がまだ持つ値を代替キーで取る更新は、削除の後に書く（`HeldBackContextAsync`）。
  - SaveChanges の前に書くと、消す前の行とぶつかって一意制約に断られる。1 回の SaveChanges の中では文の間に何も挟めず、一意インデックスの並べ替えはキーの列に効かない。
  - そのため、3 段目（`GraphSaveOrder.HeldBack` から歩く行）を、接続とトランザクションを共有する 2 つめの文脈（`SetDbConnection`＋試行のトランザクションごとの `UseTransaction`）で追跡し、1 つめの SaveChanges の後に、代替キー → SaveChanges の順で書く。3 段目の新しい子が新しい値を参照しても通る。
  - 2 つめの文脈（`HeldBackContext`）は、破棄の前にトランザクションから外し、自分の接続を戻す（→ 下の「2 つめの文脈の接続の戻し方」）。
    - 作った文脈をコンストラクタが投げたら、破棄して投げ直す（プールへ戻らなくなる）。
  - 分けるかの判定は `GraphSaveOrder.TakesDeletedValue`（後回しの判定と同じ本体を、モデルの代替キーの列だけに絞る）。代替キーでない一意な値の後回しは分けず、1 回の SaveChanges の中で `HasIndex` が並べる（分けると下の `HasIndex` のガードが効かなくなる）。
  - 両方の文脈のエントリはコミットまで保留のまま（`acceptAllChangesOnSuccess: false`）。そのため、0 行の文の分類とやり直し（`IsRowGoneAsync`）・実行戦略の試行の組み直し・採番値のコミット後の反映は、1 つの文脈のときと同じに効く。競合のロールバックの後は、2 つめの文脈をトランザクションから外してから保存先を読む。
- 代替キーを `SaveChanges` の前に書くので、保存が挿入する行（新しい行・insertWhenUpdateMissing の挿入）は、後ろに渡した更新する行が手放す代替キーを取れる。自分で書く行は保存の記録の順（`GraphSaveOrder` が手放す行を先に並べた順）に書く。QuickER 版も `GraphSaveOrder` が手放す行を先に書くので同じ保存が通り、決まった形のケース `alternate-key-new-takes-released-taker-first`・`alternate-key-gone-insert-takes-released-taker-first` が基準の値（`ExpectedLines`）で両方を比べる。
- ほかの行が参照している値は DB が断る（`NO ACTION`。QuickER 版と同じ）。同じ保存で参照する行を別の行へ向け直しても、代替キーの書き込みがその行より先に走るので断られる。QuickER 版はグラフの順に書くので、向け直す行を先に渡せば通る。docs に受け入れた差として書き、決まった形のケース `alternate-key-part-moved-off-released-taker-first`・`alternate-key-part-moved-off-released-releaser-first` が両方の値を固定する（既知の違いの一覧 `Known` の Accepted・H2-D1）。実装先の一致の乱数の保存は、1 段目で code を手放す kit に部品を持たせない。
- 自分の代替キーを参照する行（自己参照の外部キーの保存先の値＝自分の代替キー）は、代替キーを変える UPDATE の中で外部キーも古いキーから外す（`OwnKeyReferences`）。外さないと、その UPDATE の時点で外部キーが無くなった値を指し、1 つの UPDATE で書く QuickER 版が通す保存を DB が断る。
  - 対象は、同じ表の主キーでないキーを参照する 1 列の外部キー（列ペアが 2 組以上の外部キーは生成のモデルに無い）。外部キーの列自身も代替キーなら、同じ UPDATE が保存する値をもう書いているので重ねない（`SaveChanges` はキーを書かないので、間の値を入れるとそれが残り、QuickER 版が一意制約で断る保存が別の値で通る）。
  - UPDATE と `SaveChanges` の間の値（`OwnKeyInterim`）：その列の外部キーが 1 本だけなら自分の新しいキー（NOT NULL でも一意でも通る）。別の外部キーも使う列は、NULL を持てて一意な索引に入っていなければ NULL、どちらかに当たれば保存する値そのもの。保存する値は、続く `SaveChanges` が必ず書く。
  - 新しいキーを共有の列へ書くと別の外部キーが断り、NULL を一意な列へ書くと SQL Server（NULL を 1 行しか許さない）で断られうる。
  - 保存する値が古い自分のキーのままなら外さない（どの実装先も断る形で、外すと DB が断らず別の値が残りうる）。
  - 残る差：共有の列が NOT NULL か一意で、同じ保存で挿入する行を指す形は、挿入がこの UPDATE より後なので EF Core 版だけが断る（保存は何も書かない）。docs に書く。
  - ガード：`BackendParityRuntimeTests` の `own-key-*`（表 `anchors`。外部キーの列の形 7 つ × 前に指していた行 × 書いた後に指す行 × 経路。断る形は保存先が変わらないことも見る）と、版のある表 `racks` の `twin_code` の行（`BackendParitySqlServerRuntimeTests` の `SelfReferenceCase`・実 SQL Server）。mutation 実証済み（間の値 3 つのそれぞれの取り違え・NULL 可と一意の判定・保存先が古いキーかの判定・保存する値が古いキーのままかの判定・もう書く列へ重ねない判定・ほかの表と主キーを参照する外部キーの除外）。
- 値が同じなら書かない判定は、外しても緑のまま（同じ値の書き込みは DB が断らず、版を読み直すので観測できない）。
- ガード：`BackendParityRuntimeTests` の `h1-*` の 10 シナリオ（参照あり・なし × `UpdateAsync`・グラフ保存・Before のフックの書き換え〔`ParityHookBehavior.EditKeyThenContinue`＝決まった形のシナリオだけが使う〕・同じ保存に古いコードを参照する依存行を持つ形・同じ保存の紹介先の顧客〔消えた・消えた＋insertWhenUpdateMissing・Before が飛ばす〕）、`BackendParitySqlServerRuntimeTests` の `alternate-key-*`（ConcurrencyFixture の kits / kit_parts、実 SQL Server）と `alternate-key-*-with-*`（代替キーの行の形 × 同じ保存のほかの行 × 並行性の扱いの全積。リモートの EF Core のサーバーでも流す）、夜間の `GeneratedRuntime/ParitySqlServerSaves`（乱数の保存）・`BackendParityRuntimeTests`（`h1-*`・`graph-updated-row-takes-alternate-key-of-deleted-row-*`）・`BackendParitySqlServerRuntimeTests`（`alternate-key-*`・`alternate-key-*-with-*`＝代替キーの行の形〔手放す行の code を取る形を含む〕 × 同じ保存のほかの行 × 並行性の扱いをリモートの EF Core のサーバーでも流す・`own-write-*-11-rows`＝消えた 11 行を 1 試行 1 行ずつ挿入へ切り替える・`alternate-key-taken-from-deleted-twice-*`＝ファクトリの作り方）。mutation 実証済み（試行の記録の復元を外すと、Optimistic × insertWhenUpdateMissing の 4 ケースが EF Core とリモートで赤。2 つめの文脈の記録を捨てると taken-from-deleted の 2 ケースだけが赤）。

## 2 つめの文脈の接続の戻し方

- 削除する行の代替キーを取る保存の 2 つめの文脈（`HeldBackContext`）は、文脈のオプションに `HeldBackConnectionInterceptor` があれば（`CoreOptionsExtension.Interceptors` で見る＝`HeldBackConnectionInterceptor.IsAddedTo`）、共有の接続への差し替えをインターセプター越しに行い（`HeldBackConnectionInterceptor.ReplaceConnection`）、戻すときは元の接続そのものを `SetDbConnection(own, 破棄を頼まれたか)` で返す。接続の出どころで腕を分けない。
  - EF Core は文脈が持ち主の接続だけを、別の接続を付けた時点で破棄しようとし（`ConnectionDisposing`。EF Core 10 で実測）、持ち主かは公開の API で読めない。インターセプターは差し替えの間だけ、その文脈の接続の破棄を `InterceptionResult.Suppress()` で止め、頼まれたこと（＝持ち主）を返す。戻した文脈は元の持ち主なので、普通に破棄すれば接続も破棄する（接続が漏れない）。
  - 差し替えの最中という状態は文脈ごと（`ConditionalWeakTable<DbContext, …>`）で、差し替えの呼び出しの間だけ置く。static の 1 つの値にすると、差し替えの最中にほかの文脈を破棄したとき、その破棄まで止めて接続が漏れ、同時に差し替えた別の文脈が持ち主の値を取り違える。
  - 接続を作り直さないので、接続文字列が運ばない設定（ログインの後に接続文字列から消えるパスワード・データソースの設定）も、`contextOwnsConnection: true` で渡した接続も、そのまま戻る。
  - EF Core の private の持ち主の印を反射で書き換える形は採らない：利用者は EF Core を上げられ、内部の名前の変化を CI が拾えない。同じ参照で付け直す `SetDbConnection(own, false)` は、EF Core が同じ参照なら何もしないので効かない。
  - `AddGeneratedEfCoreRepositories` がほかの 3 つのインターセプターと一緒に足す。利用者が自分で組むオプションは docs のとおり `AddInterceptors` で足す。
- インターセプターが無い文脈は、接続の出どころ（オプションの `RelationalOptionsExtension`）で 3 つに分けて戻す（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の既知の割り切り）。ファクトリが両方の文脈に同じ接続を渡すなら、どちらの構成でも差し替えない。
  - 接続文字列で構成した文脈（`Connection` が null で `ConnectionString` がある）：`SetDbConnection(null, true)` を挟んでから `SetConnectionString` で接続文字列を戻す。戻す値はオプションの値でなく、切り替える前に文脈が持っていた値（`GetConnectionString()`。ファクトリが `SetConnectionString` で変えた値を含む）。オプションの値を戻すと、変えた値が 2 つめの文脈の後に元へ戻る（4 回目の効果測定の 4HB6・ケース `alternate-key-taken-from-deleted-twice-connection-string-changed-reused`）。EF Core は別の接続を付けた時点で自分が作った接続を破棄し接続文字列も消すので（SQL Server の `SqlConnection` は破棄で接続文字列を失う。EF Core 10 で実測）、自分の接続を付け直すとプールの文脈が次の貸し出しで開けない。`SetConnectionString` だけを呼ぶと、その時点の接続＝共有の接続の文字列を書き換えようとする（開いていれば例外、閉じていれば利用者の接続を書き換える）。
  - オプションで渡した接続（`Connection` がある）：`IsConnectionOwned` のとおりの所有で戻す。`contextOwnsConnection: true` で渡した接続は差し替えた時点で EF Core が破棄するので戻す側では救えない（この保存の後に文脈ごと破棄されるので、使い回さない限り観測できない。XmlDoc に書く）。
  - どちらも無い（ファクトリが実行時に `SetDbConnection` で付けた接続か、実行時の `SetConnectionString`・プロバイダのオプション〔`UseNpgsql(dataSource)`〕から文脈が作った接続）：持ち主かは公開の API で読めないので、共有の接続へ差し替えたときに EF Core がその接続を破棄したか（`Component.Disposed`）で読む。破棄されなければ利用者の接続として持ち主でないものとして戻す（持ち主として戻すと、文脈の破棄が利用者の接続を破棄し、その接続を渡された次の文脈が開けない）。破棄されたら `SetDbConnection(null, true)` を挟み、差し替える前（接続を作る前）に読んだ接続文字列があれば `SetConnectionString` で戻し、文脈が次に使うときに接続を作り直させる。破棄された接続を戻すと、`UseSqlServer()`＋実行時の接続文字列の文脈は接続文字列を失った接続で次の貸し出しに開けない（3 回目の効果測定の HB2）。データソースから作る文脈で接続文字列を戻すかは確かめていない（作らない形の宣言 `BackendParitySqlServerSaveNotGenerated` の Pending）。
  - Npgsql と ODP.NET は破棄で `Component.Disposed` を鳴らさないので、3 つめの腕はプールの文脈に破棄済みの接続を戻す。`contextOwnsConnection: true` で渡した接続はどのドライバでも破棄されたまま戻る。どちらも HeldBack の表の既知の失敗（`HeldBackOwnershipRows.Known`）で、理由は docs の同じ既知の割り切りを名指す。
- ガード（インターセプター）：`table:HeldBackOwnership`（`HeldBackOwnershipRuntimeTests`・DB に接続しない）。行はドライバ 5 × 作り方 7 × 貸し出しの形 2 × インターセプターの有無 × 流れ（1 回・続けて 2 回の保存＝プールでは同じ文脈をもう一度差し替える・入れ子＝差し替えの最中にほかの文脈を普通に破棄し、別の文脈も差し替える）から、作らない組と流さない流れを除いた 226 行。表明は、次に借りた文脈の接続が開けて接続文字列が同じ・利用者の接続を破棄しない・インターセプターがあれば差し替えで文脈の接続を破棄せず、プールしないファクトリで普通に破棄した文脈は自分の接続を破棄する（持ち主でなければ破棄しない）。破棄したかはドライバの見え方でなく、EF Core が破棄を頼んで止められなかったかを記録するテストのインターセプターで見る（MySql.Data は `DisposeAsync` で接続を破棄しない）。mutation 実証済み（破棄を止めないと 120 行・差し替えの最中の印を static の 1 つの値にすると入れ子の 40 行・持ち主かをいつも偽で返すとプールしない 60 行・いつも真で返すとプールしない持ち主でない 20 行が赤）。
- ガード（どちらの構成も）：`BackendParityRuntimeTests` の `graph-updated-row-takes-alternate-key-of-deleted-row-user-connections`（`ParityScenario.EfCoreUserConnections`＝利用者が持つ 2 本の接続を交互に渡すファクトリ）と、`BackendParitySqlServerRuntimeTests` の `alternate-key-taken-from-deleted-twice-*`（接続文字列の文脈を使い回すファクトリ＝プールの形・実行時の接続文字列の文脈を使い回すファクトリ・実行時に付けた接続・オプションで渡した接続の対照。値オブジェクトありの生成コードは本物のプールを断るので、破棄を飛ばして同じインスタンスを貸し出し直す派生で作る）。mutation 実証済み（接続文字列の文脈を今の戻し方へ戻すと接続文字列の値だけが、実行時に付けた接続を持ち主として戻すと実行時に付けた接続の値だけが赤）。

## SaveChanges が書く列を持たない行

- EF Core は、書ける列（キーでなく `AfterSaveBehavior` が `Save` の列。リモートの要求の中では、除外した無制限バイナリ列のうち値が未取得のものも除く＝`SaveChangesWritesColumn`）を持たない Modified のエントリに `UPDATE` を送らない。キーだけの表・キーと版だけの表・代替キーと版だけの表が当たる。リモートの要求の中では、除外列と版だけの表の、除外列が未取得の行も当たる。
  - 答えは表の型でなく行の値で決まる。型で答えると、フックが除外列へ値を入れた行を、`SaveChanges` と自分の文の 2 回書く（1 行を 2 行と数えるか、保存先と違う版をエンティティへ入れる）。
  - `WritesOwnColumns` は行を `WriteOwnColumnsAsync` へ回すだけで、二度書くかを決めない。決めるのは `WriteOwnColumnsAsync` の中の行の値（`writesRow`）なので、経路の側だけを直しても二度書きは直らない。
  - After の後の書き直し（`RewriteRowAsync`）が比べる版は、保存が自分で書いた行かの試行の記録（`OwnWriteAttempt.WroteRow`）で選ぶ。After のフックが除外列の値を変えると、値で答える判定は書いたときと違う答えになる。
  - ガード：`BinaryColumnRemoteEfCoreSqliteRuntimeTests`（表 `scans`。フックの値の有無 × 送る行の古さ × 並行性の扱い × 口、直結の更新。表 `labels`。Before の値の有無 × After が代替キー・除外列を変えるか × 保存の形）・`BinaryColumnRemoteEfCoreSqlServerRuntimeTests`（代替キーのある `manuals`・rowversion）。mutation 実証済み（型で答えると `scans` と `manuals` の行が赤。版をいつも今の値・いつも元の値・After の後の行の値で選ぶと、どれも `labels` の、After が代替キーを変える 4 行が赤）。
- そうした行も `WriteOwnColumnsAsync` が書く（`WritesOwnColumns`＝代替キーがあるか書ける列が無い）。変わった代替キーが無ければ主キーを自分自身へ代入する（QuickER 版の `SET k = k` と同じ。版のある表では版が進む）。
  - 保存先の行が無い・Optimistic で版が古い・文が 0 行のときは、`OwnWriteMissedException` で知らせ、呼び出し側は `SaveChanges` の `DbUpdateConcurrencyException` と同じに扱う（ロールバック → 試行の記録を戻す → 分類。`UpdateAsync` は false か競合、グラフ保存は NotFound・挿入への切り替え・競合・ForceOverwrite の採用）。`DbUpdateConcurrencyException` を自分で作るには EF Core の内部 API（`IUpdateEntry`）が要るので、専用の例外にした。
  - 読み直した版は試行の記録に「エンティティへ渡す」印つきで積み、コミットの後（`AcceptAllChanges` の前）にエンティティへ書く（`SaveChanges` が書く行の版は `AcceptAllChanges` が渡す）。
  - 自分で書いた行はグラフ保存の戻り値に数える（`SaveChanges` は数えない）。
- 書かないと、消えた行の `UpdateAsync` が `true` を返し、古い版を見逃し、グラフ保存が NotFound も挿入への切り替えもせず、代替キーを書いた版がエンティティへ届かず次の保存が偽の競合になる。
- ガード：`BackendParitySqlServerRuntimeTests` の `own-write-*`（tags・stamps・markers × fresh／stale／gone × UpdateAsync／グラフ保存／insertWhenUpdateMissing のグラフ保存。リモートの EF Core のサーバーでも流す）。mutation 実証済み（書ける列の無い行を自分で書かないと stamps・markers の 13 ケースだけが、版をエンティティへ渡さないと、版を持つ tags・stamps の行を書く 8 ケース〔fresh の 3 経路と gone の insertWhenUpdateMissing〕だけが赤）。
- 削除の後に書くガード：`BackendParityRuntimeTests` の `graph-updated-row-takes-alternate-key-of-deleted-row`・`-with-new-dependent`（後から書くと新しい子の挿入が先に走る）・`ef-retry-updated-row-takes-alternate-key-of-deleted-row`（実行戦略の試行の組み直し）、`BackendParitySqlServerRuntimeTests` の `alternate-key-taken-from-deleted-kit-*`（部品を持つ kit の削除・2 つめの文脈の 0 行の競合の Optimistic と ForceOverwrite）。mutation 実証済み。
