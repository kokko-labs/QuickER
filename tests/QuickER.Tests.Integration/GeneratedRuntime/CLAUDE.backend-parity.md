# GeneratedRuntime の詳細：実装先どうしの一致

索引は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 実装先どうしの一致

`tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParity*.cs` が、同じエンティティ型のまま操作の列を複数の実装先へ流して比べる。

### 実装先

- QuickER 版（基準）・EF Core・インメモリ・リモート（サーバーは QuickER 版）・RemoteEfCoreOnly。
- RemoteEfCoreOnly のサーバーは `BackendParityEfCoreOnlyFixture`（EF Core 単独で生成したエンドポイントと EF Core 版 Repository）。
  - 全機能面（Include・一括削除・生 SQL）と除外 blob の Stream は持たない。`ParityBackendKinds.IsRemote` / `HasBlobStream` で流さない。
  - EF Core 単独で生成物が変わる生 SQL のエンティティ取得の変換の枝には届かない。`EfCoreRawSqlValueConversionTests` が単発で持つ。

### 生成器の手

`BackendParityGenerator`・`BackendParityGenerator.Customers.cs`・`BackendParityGenerator.Employees.cs`・`BackendParityGenerator.Profiles.cs`。

- 注文のスロットに加えて顧客のスロット（根の顧客と、根を指す外部キーで持つ連絡先・紹介先）と社員のスロット（社員の根と、根を指す `manager_id`・`mentor_id` で部下・指導の一覧に置いた社員）を持つ。
- 手の種類：連絡先の挿入・紹介者の付け替えと外し・連絡先の外部キーの付け替えと外し・顧客の名前の変更（`EditCustomerName`。半分は前に書く行が手放す名前を取る）・参照されていない根の削除・顧客の単数と複数のグラフ保存・UpdateAsync・Full の範囲で顧客を連絡先と紹介先ごと Include して読む（保存しない）。社員の挿入・読み込み・一覧への追加・外部キーの付け替え・グラフ保存。
- 複合の手：`TakeReleasedName`（同じ保存の 2〜3 行の顧客の名前を、ある行が手放す名前を別の行が取る連鎖で変えて、単数か複数形のグラフ保存で保存する＝4HB4。取る行を手放す行の前に置くか後ろに置くかは、本流と別の乱数の列 `_releases` が混ぜる。入れ替え〔循環〕は作らない）・`LinkCustomers`（根の紹介者か連絡先の外部キーを同じ保存の別の顧客へ向けて保存する）・`LinkEmployees`（根か置いた社員の外部キーを同じ保存の別の社員か同じ根へ向けて保存する）。
- 保存の手は形の印（`ParityGraphShape`＝`ContactOtherParent`・`ContactSameParentTwice`・`ReferrerHeld`・`TakesReleasedName`（取る行が手放す行より書く順の後ろ）・`TakesReleasedNameEarly`（前）・`TakesDeletedName`（変えてから消す行の元の名前）・`EmployeeOtherParent`・`EmployeeSameParentTwice`・`OneToOneChild`（顧客の根が 1 対 1 の子を置いている））を持ち、次元表の因子 GraphShape が数える（起きた形の組は網羅の照合で必須）。
- 外部キーとナビゲーションが食い違うグラフ（製品の `GraphConsistency` が書く前に断る形）は乱数の列で作らない。どの実装先も保存の前に断るので、作ると保存の手が断られるだけで後の列が何も比べなくなる。製品が受ける形（外部キーだけで同じ保存の別の行や同じ親を指す行）は作る。
  - 顧客の保存の直前に `Consistent()` を通し、満たさなければ保存の手を出さない。
  - `Consistent()` の条件：スロットどうしで行を共有しない／外部キーが消えた顧客を指さない／新しい名前が重ならず、新しい名前の今の持ち主は書く順でその行より前に名前を変える行だけ。置いた関係の外部キーは根から外さない（食い違いを作らない）。
- 列の末尾にだけ置く引き金の手（`AppendTail`）：
  - 子を持つ親の DeleteAsync。
  - 親の無い行の挿入。
  - 参照されている顧客のグラフ削除（依存行を同じ保存に持ち、編集すれば `DependentHeldParentDelete`）。
  - 代替キー（customers.code）の更新（参照あり `ReferencedKeyUpdate`・なし `AlternateKeyUpdate`）。
  - Save フックの規則：新しい顧客の更新・削除・挿入に Skip / EditThenSkip / EditThenContinue / ThrowBefore / ThrowAfter を当てる（`HookEditsSkippedRow` / `HookEditsDeletedRow`）。保存の全件必須（`SaveOptions.RequireAllOperations`）と飛ばす理由は、本流と別の乱数の列（`HookSeed`）で引く（全件必須は半分・理由は半分で無し、残りを値のプール `ParitySkipReasons` から）。全件必須で EditThenSkip を当てた保存は、サーバーが断るのでフックの書き換えがリモートのクライアントへ届かず、受け入れた手の差 `HookEditsRefusedSave`（Remote・RemoteEfCoreOnly）で打ち切る。全件必須をフックの手の保存のほかの保存に渡す形と行の無い削除は作らず、決まった形のシナリオ `hook-require-all-*` が持つ（作らない形の宣言 require-all-outside-hook-tail）。
- 1 対 1 の子の列（`BackendParityGenerator.Profiles.cs`・`AppendProfileTail`）：種の半分で、本流の手と列の末尾の手を引き終えた後（NOT NULL の手の前）に、本流と別の乱数の列（`ProfileSeed`）だけで、顧客のプロフィール（`customer_profiles`＝顧客を一意な外部キーで指す 1 対 1 の子・ON DELETE CASCADE・グラフ保存の子）の手を 4〜8 回引く。手は顧客のスロットへの読み込み・直接の挿入・保存先のプロフィールを根へ置く・新しいプロフィールを根へ置く・列の書き換え・削除の印・単数と複数形のグラフ保存で、保存は本流がスロットに残した編集も一緒に書く。本流の操作の列は変えず、列を置かない種の列は足す前と同じ。`Consistent()` を守り、削除の印の根と Save フックの規則が当たる顧客を持つスロットは保存しない。プロフィールを持つ顧客の削除・ほかの顧客への付け替え・外部キーを書かない新しいプロフィールは作らず、決まった形のシナリオ `one-to-one-*` が持つ（作らない形の宣言 one-to-one-child-outside-profile-tail）。名前を変えてから消す顧客の元の名前を取る手（`AppendDeletedNameTail`）も、種の半分でこの列の後に別の乱数の列で 1 回置く。
- 列の最後にだけ置く NOT NULL の手（`AppendNullIntoNotNullTail`・受け入れた手の差 `NullIntoNotNull`）：種の 4 分の 1 で、値の幅と同じ別の乱数の列（`ValueSeed`）から、本流の列を引き終えた後に引く。除外 blob の thumb への Stream の SET NULL（Blob の範囲だけ）・thumb が null の注文の挿入・金額が null の注文の挿入（NOT NULL の普通の列）のどれか。DB は断り、インメモリは書く（docs のインメモリの節「実 DB との既知の乖離」）ので、インメモリだけをその手から後の比較から外し、ほかの実装先は `store-rejected` の一致を比べ続ける。決まった形の行 `not-null-stream-set-null-excluded-blob-is-refused`・`not-null-insert-null-thumb-is-refused`・`not-null-insert-null-amount-is-refused` も持つ。
- 決定的な用途だけの手とフックの振る舞い（`AfterWriteBlob`・`AfterExecuteSql`・`EditBlobsThenContinue`・`UnsetBlobsThenContinue`）と、生成クライアントを通さずに除外 blob の値を送る手（`PostBlobUpdateOp`。通信の無い実装先は `no-wire` を返す）は乱数の生成器に混ぜず、次元表の水準から外す（`AssignKey` と同じ）。
- 値の幅（`BackendParityGenerator.Values.cs`）：本流の乱数の列が引いた値を、別の乱数の列（`ValueSeed`）で低い確率で端の値に置き換える（操作の列は変えない）。日時の Kind（Unspecified・Utc・Local）と端数（7 桁の tick）・decimal の精度の上下限と最小の正の値と 0・blob の空と 4 KB・文字列の非 ASCII とサロゲートペア。一意な列（顧客の名前・code）は置き換えない。比べ方は今のまま（日時は tick・decimal は値）で、Kind と decimal のスケールは比べない（実装先ごとの返し方は docs のインメモリの節「実 DB との既知の乖離」）。

### 直す区切りのある手の差

- `BackendParityKnownDifferences.PendingDeviations` は実装先×手の種類・指摘・直す区切りを持つ。今は空。
- `ParityScenario.CutPendingDeviations`（乱数の列だけ真）のときだけ、その実装先をその手から後の比較から外す（`ParityCut.Pending`）。決まった形のシナリオは打ち切らず、`All` の Pending の項目で実際に赤を照合する。
- 乱数の列の表明：
  - 打ち切りが宣言の一覧（Accepted か Pending）の (実装先・手の種類) にだけ起きること。判定の関数でなく一覧と照らす。
  - Pending を宣言した実装先で Pending の打ち切りが 1 回以上起きること。一覧が空の間は何も確かめない。
- 仕組みは `PendingDeviation_CutsOnlyTheDeclaredBackendInRandomScenarios` が固定する。`ParityScenario.PendingDeclarations` で自前の宣言（EF Core×AlternateKeyUpdate）を渡し、その打ち切りが実際に起きることを表明する。

### Save フックの規則

- `ParityHookRule`（`ParityBackendOptions.HookRules`）は、呼び出し `操作:表/キー` か表の全行に当てる。
- 振る舞いは `ParityHookRecorder` が持つ。QuickER 版・EF Core・インメモリ・リモートのサーバーと EF Core 単独のサーバーのフックが共有する。
- 投げた規則は `Threw:{段}:{呼び出し}` を記録する（`ParityStep.HookThrew`）。

### 比べ方の例外

`ParityStep.SameHookFailure` は次の 1 つだけを同じとみなす。Before の列と、制約違反で終わった保存の比較は等しいことを求める（どの実装先も Before を全部走らせてから書く。前提は `Premise_EveryBackendRunsAllBeforeHooksFirst`）。

- 戻り値：基準が `throws ParityHookException` でフックが投げ、実装先がリモート（Remote・RemoteEfCoreOnly）で `throws store-rejected`（500）かつその手でもフックが投げたとき。
- 固定は `HookFailure_RemoteOutcome_IsMatchedOnlyWhenTheHookThrew` / `FailedSave_BeforeHooks_MustBeEqual`。

もう 1 つは SQL Server の系統の乱数の保存（下の節）の `BackendParitySqlServerSaveComparison` が持つ。

- 結果の行（先頭）の競合の理由とキーが、基準も実装先も「単独でも競合になる行」（候補）のどれかとその行の役に合う理由の組なら同じとみなす。候補は生成器が引いた行の役だけから決める（Before のフックが飛ばさない行のうち、insertWhenUpdateMissing なしで消えた行＝NotFound と、Optimistic で版の古い行＝Modified）。観測した結果からは決めない（決めると K1 のような偽の競合まで吸い込む）。
- 違う組が両方とも候補に入るのは候補が 2 つ以上ある保存だけなので、例外が効くのはその保存に限られる（候補の数の条件は照らし合わせがあれば冗長で、置かない）。結果の行の後ろ（行ごとの版・保存先）は等しさを求めたまま。
- 理由：どの行の競合を報告するかは文の順で決まり、QuickER 版はグラフ保存の書く順、EF Core は 1 回の SaveChanges の中で自分で決めた順で、最初に当たらなかった行を報告する（docs の EF Core 節）。
- 固定は `BackendParityRuntimeTests.TwoIndependentConflicts_ReportedDifferently_AreTheSame` / `BackendParityRuntimeTests.SingleIndependentConflict_ReportedDifferently_Differs` / `BackendParityRuntimeTests.OutsideTheCandidates_Differs` / `BackendParityRuntimeTests.TwoIndependentConflicts_DifferentState_Differs` / `BackendParityRuntimeTests.InsertWhenMissingAndForceOverwrite_AreNotCandidates`（DB を使わない自己検査。比べ方の例外の自己検査は 3 つとも `BackendParityRuntimeTests` に置く）。mutation 実証済み（候補の照らし合わせを外す・例外のときの後ろの行の比較を外す・飛ばした行を候補から外す条件を外す）。

### SQL Server の系統の決まった形のケースの軸

`BackendParitySqlServerRuntimeTests` のケースのうち、次の 8 系統は軸から組み立てる（`Cases()` に流す名前を手で並べない。全組が流れることは `Known_NamesExistingCases` の `CoverageGuard.ContainsAll` が表明する）。

- `alternate-key-{形}-with-{ほかの行}-{扱い}`：代替キーの行の形（plain／taken-from-deleted＝2 つめの文脈／taken-from-released＝同じ保存の更新する行が手放す code を取る。ほかの行は手放す行に置く）× 同じ保存のほかの行（gone／gone-insert-when-missing／gone-insert-when-missing-hooks／stale／hook-skipped／hook-skipped-delete＝フックが削除を飛ばす。乱数の保存の普段の 8 種はこの形を作らない）× Optimistic／ForceOverwrite の全積。代替キーを書いた後に、同じ保存のほかの行の理由で試行をやり直す経路（K1）の入力。
- `own-write-{形}-{他者の変更}-{経路}`：SaveChanges が書く列を持たない表の形（tags＝代替キーと版・stamps＝キーと版・markers＝キーだけ・manuals＝代替キーと除外する無制限バイナリ列 body）× 読んだ後の他者の変更（fresh／stale／gone／child-gone＝子の tag_links・manual_pages を消した）× 保存の経路（UpdateAsync／グラフ保存／insertWhenUpdateMissing のグラフ保存）。版を持たない表（markers・manuals）の stale と、子を持たない表（stamps・markers）の child-gone は原理的に起こり得ないので外す。child-gone は子の参照も新しい code へ付け替えて保存する。manuals はリモートの EF Core のサーバーで除外列が書かない列になり、行が保存の前に Unchanged へ落ちるので、代替キーを書くか（child-gone では insertWhenUpdateMissing のやり直しの試行でも）を見る（代替キーを書く行を状態で選ぶと `remote-efcore-differs`）。tags の child-gone は除外列の無い対照。子を持つ表の insertWhenUpdateMissing のグラフ保存には、消えた子でやり直す試行の間に、更新する親の行も消す gone-between-attempts と、同じ保存が削除する別の親の行を消す deleted-gone-between-attempts もある（後ろは、行の無い削除をどの実装先も NotFound で断る全件必須で保存し、削除の行を挿入へ切り替えないことを見る）。表の形ごとに、消えた 11 行を insertWhenUpdateMissing でまとめて保存する `own-write-{形}-gone-graph-save-insert-when-missing-11-rows` も持つ（EF Core 版は 1 試行 1 行ずつ挿入へ切り替え、やり直しの上限に掛からない）。
- `alternate-key-taken-from-deleted-twice-{作り方}`：DbContext のファクトリの作り方（接続文字列で構成した文脈を使い回す＝プールの形／接続なしで構成して実行時に接続文字列を付けた文脈を使い回す＝3 回目の効果測定の HB2／開けない接続文字列で構成し実行時に正しい接続文字列へ付け直した文脈を使い回す＝4 回目の効果測定の 4HB6／実行時に付けた接続／オプションで渡した接続＝対照）で、2 つめの文脈の保存を 2 回続け、その間に読む。値オブジェクトありの生成コードは EF Core の本物のプールを断るので、破棄を飛ばして同じインスタンスを貸し出し直す派生（`ReusedDbContext`）でプールの観測できる振る舞いを作る。
- `alternate-key-offset-only-{経路}`：日時のオフセットを持つ代替キー（ConcurrencyFixture の `slots.starts_at`＝datetimeoffset(7)。子の `slot_bookings.slot_starts_at` が参照する）のオフセットだけを変える保存を、UpdateAsync とグラフ保存で流し、基準の値（新しいオフセットで保存される）を `ExpectedLines` で固定する（3 回目の効果測定の HB6）。値オブジェクトの列なので、値オブジェクトの中の `DateTimeOffset` の比べ方も同じケースが見る。リモートでは流さない。
- `alternate-key-swap-{扱い}`・`alternate-key-new-takes-released-{順}`・`alternate-key-gone-insert-takes-released-{順}`・`alternate-key-part-moved-off-released-{順}`・`alternate-key-gone-part-then-taker-first`・`alternate-key-gone-part-then-swap`（`HandoffCase`）：2 行の code の入れ替え（docs のとおりどの実装先も最初の更新で断る）と、更新する行が手放す code を挿入する行（新しい行・insertWhenUpdateMissing の挿入）が取る形と、手放す code を参照する部品を別の kit へ付け替える形を、渡す順（releaser-first／taker-first。付け替えの取る行は部品を持たせる kit）で流し、他者が消した部品の後ろで、書く順が直す取りの順（gone-part-then-taker-first）と、どの実装先でも断られる入れ替え（gone-part-then-swap）を 1 つずつ流す。リモートの EF Core のサーバーでも流す。new-takes-released と gone-insert-takes-released は、どの順でもどの実装先も手放す行を先に書いて通り、基準の値を `ExpectedLines` で固定する。gone-part-then-taker-first は、他者が消した部品の競合だけが残って 4 つの実装先が同じ答えになり、基準の値を `ExpectedLines` で固定する。part-moved-off-released の taker-first は H2-D1、gone-part-then-swap は H2-D2 で、基準の値を `ExpectedLines`、EF Core とリモートの値を `ExpectedEfCoreLines` で固定し、既知の違いの一覧 `Known` に docs を出典にした Accepted として載せる（載っていて一致すれば赤）。
- `key-shape-{guidkey|binary|dotted}[-full|-cascade]`・`key-shape-binary-short-key-full`（`SqlServerKeyShapeCase`）：ConcurrencyFixture の親子 3 組（GuidKey の `vouchers`・`binary(4)` の `badges`・既定のスキーマで修飾した `dbo.zones`）へ実装先どうしの一致の `key-shape-*` と同じ手を流し、QuickER 版・EF Core 版・インメモリ（リモート面と cascade はリモートの EF Core のサーバーも）を比べる（失敗の署名 `differs`・`remote-efcore-differs`・`inmemory-differs`）。短い binary のキーは SQL Server が 0x00 で詰める（docs のインメモリの節「実 DB との既知の乖離」）ので、インメモリとの差を `Known` に Accepted で載せる。同じ軸の `key-shape-id-named-columns` は、キーでない列の名前が `id`・`original_row_version` の親子（`things`・`thing_parts`）で同じ手を流し、UPDATE の WHERE のパラメータが SET の列のパラメータと重ならないこと（`src/QuickER.Runtime/CLAUDE.md`「更新できる列が無い表の UPDATE」）を見る。
- `user-trigger-sqlserver-{種類}-{形}`（`SqlServerTriggerCase`）：ConcurrencyFixture の rowversion の表（gadgets・gadget_notes・kits）に利用者のトリガーを張り、トリガーの種類（none＝対照・after-audit＝行ごとの監査で NOCOUNT なし・after-rewrite＝名前の末尾に + を足して版をもう一度進める・statement-log＝文ごとに 1 行・instead-of＝同じ文を流し直し、行ごとに監査の表へ書く〔gadgets だけ。gadget_notes は ON DELETE CASCADE の外部キーを持ち INSTEAD OF UPDATE / DELETE を張れない〕）× 手の形（direct＝挿入した実体のままの更新・古い版・消えた行・削除・無い行の削除／graph＝親子の挿入・更新と削除と挿入の混ざった保存・保存し直し・古い版／bulk＝SqlBulkCopy の一括挿入とカスケードの ExecuteDelete と行に当たらない ExecuteDelete／alternate-key＝EF Core 版が代替キーを自分で書く更新と保存し直し）の 19 組（instead-of × alternate-key は kits にトリガーが無くトリガーなしと同じなので外す）。戻り値・版の読み戻し（保存し直しが競合にならない）・保存先の行・監査の表（表・操作・キーの重なりを除いた値の順）の基準を `TriggerExpectedLines` で固定し、QuickER 版・EF Core 版と、direct と graph はサーバーが EF Core 版と QuickER 版のリモートでも比べる。statement-log の行に当たらない ExecuteDelete（0 行）が、件数にトリガーの書いた行を数えないことを分ける。腕の結果（mutation 実証済み）：QuickER 版の `OUTPUT INSERTED` は 11 本・EF Core 版の注釈のループは 15 本・件数を `ExecuteNonQuery` で読むと 6 本・`SqlServerRowCountInterceptor` を外すと 4 本・`FireTriggers` を外すと bulk の 4 本が赤。行ごとに監査する種類（after-audit・instead-of）の direct は、1 行の書き込みの件数が 2 になっても成否が変わらないので件数の腕を見ず、件数は statement-log と bulk が見る。
- `self-reference-version-{表}-{書き方}-{reference|key}`（`SelfReferenceCase`）：自分の表への外部キーと版を持つ 2 表（folders＝SaveChanges だけが書く・racks＝代替キーを自分で書く）× 直接の挿入・更新・古い版の更新・古い版の ForceOverwrite × 親参照に自分を置く形と外部キーだけが自分の形。racks の更新は、自分の代替キーを指す `twin_code` の行 `*-key-twin-to-{self|other|null|old-self}` も流す。外部キーのとおりの保存・手元のナビゲーション・手元の版を見る。リモートの 2 つのサーバーでも流す。
- `alternate-key-{形}-with-*`・`own-write-*`・`HandoffCase` の行・`key-shape-*`（`-full` を除く）は、サーバーが EF Core 版 Repository のリモートと QuickER 版 Repository（SQL Server）のリモート（どちらも ConcurrencyFixture の RemoteServer）でも流し、QuickER 版と比べる（`alternate-key-taken-from-deleted-twice-*` はリモートで流さない）（失敗の署名 `remote-efcore-differs`・`remote-ado-differs`）。QuickER 版のサーバーは受け入れた差（H2-D1・H2-D2）を持たないので、いつも基準と同じになる（サーバーを EF Core 版へ取り違えると、この 2 ケースが `remote-ado-differs` で赤になる＝mutation 実証済み）。行列では、この系統の機能（実装先どうしの一致・グラフ保存・Save フック）のリモートのサーバー QuickER 版 SQL Server の担当になる（CRUD の照合のシナリオの群とは別物なので CrudParity は名乗らない）。リモートでサーバーの DB が断った保存は `RemoteRepositoryException`（500）で届くので、`OutcomeAsync` が `throws store-rejected` にまとめる（`ParityFormat` と同じ扱い）。

### SQL Server の系統の乱数の保存

- `BackendParitySqlServerRuntimeTests.RandomSaves_MatchBaseline`（夜間の目印・登録簿の部分 GeneratedRuntime/ParitySqlServerSaves）：生成器 `BackendParitySqlServerSaveGenerator` が種ごとに kits 3〜6 行の役（Rename / ChangeCode / TakeDeletedCode / Delete / New）・他者の変更・Before のフックの飛ばし・渡す順を乱数で引き、その後に別の乱数の列（`HandoffSeed`）で code の手放しと取り（TakeReleasedCode＝連鎖 / SwapCode / NewTakesReleasedCode＝新しい kit が無ければ 1 行足す）を重ねて（挿入する取る行が手放す行より前に来る順も作る）、グラフ保存 1 回と保存し直しを QuickER 版・EF Core・リモート（EF Core のサーバー）へ流す。保存の引数（4 通り）とフックの有無は種の番号から決める（普段の 8 種で全組）。フックが飛ばした行（削除を含む）は、手元の版が送ったときのままかも比べる（版だけが進むと、次の保存が競合にならず、他者の更新を黙って上書きする）。
- 部品（kit_parts）の書き込みは、kits の行を並べ終えた後に 3 本目の乱数の列（`PartSeed`）で重ねる（本流と `HandoffSeed` の列は変えない）。役は、消す kit のコレクションに残してカスケードで消す・自分の kit のまま更新・単独の削除・別の kit への付け替え・新しい部品（外部キーを書くか、既定値のまま親のキーで埋めさせる）。部品を持たせる既存の kit は、code を変えない kit と後回しの kit（消す kit の code を取る）と消す kit だけで、1 段目で code を手放す kit には持たせない（受け入れた差 H2-D1）。他者が消した部品は、どの実装先でも断られる順（code の入れ替えか、持つ kit を Before のフックが飛ばす取り）を含む保存に置かない（受け入れた差 H2-D2・`BackendParitySqlServerSaveGenerator.RefusedEverywhere`）。値を取る kit を持つ kit より前に渡す順は、書く順が直すので置く。比べ方の結果の行と候補は型の名前（KitEntity／KitPartEntity）を持ち、更新・付け替えで他者が消した部品（insertWhenUpdateMissing なし）を NotFound の候補にする。
- 種は `QUICKER_PARITY_SQLSERVER_SAVE_SEEDS`（普段 8・夜間 400）／1 種だけは `QUICKER_PARITY_SQLSERVER_SAVE_SEED`。既知の失敗の一覧は空。夜間を 400 にするのは、部品の因子の組（まれな kit の役を書く先にする付け替えなど）が 200 種では埋まらないため。
- 作らない形は `BackendParitySqlServerSaveNotGenerated.cs` に宣言する（`tests/QuickER.Tests/TestSupport/CLAUDE.md`「作らない形の宣言」）。
- 次元表 `BackendParitySqlServerSaveDimensions`：行ごとに 役 × 他者の変更 × 飛ばし × 同じ保存のほかの行が消えたか × 保存の引数、手放す code を取る役の行の渡す順（手放す行の前か後か）× 手放す行の他者の変更、3 因子の組（役 × ほかの行が消えたか × 保存の引数・役 × 手放す行の他者の変更 × 渡す順）。部品 1 つも 1 ケースで、部品の因子（役・他者の変更・初めの kit・書く先と初めの kit の渡す順・新しい部品の外部キーの書き方・持たせる kit の役と他者の変更と飛ばし）を持ち、kits の行の因子は None（kits の行のケースは部品の因子が None）。3 因子の組に、部品の役 × 持たせる kit の役 × 保存の引数・部品の役 × 初めの kit × 渡す順・部品の役 × 部品の他者の変更 × 保存の引数を足す。網羅しない組は Accepted の Delete × Gone（F4）と、部品の他者が消した行の削除（F4）・1 段目で code を手放す kit の部品の単独の削除（H2-D1）・入れ替える kit への他者が消した部品（H2-D2）・飛ばす kit のうち code を変えるか新しい kit を書く先にする部品（H2）（どれも生成器が作らない受け入れた差）。照合は夜間の既定の種の数でだけ行う（普段の 8 種は数えて書くだけで、K1 の組は決まった形のケースが普段の網で持つ）。
- K1 の修正を外すと夜間の種で赤になる（mutation 実証済み）。

### 結果の表

- `BackendParityOutcomeDimensions`（登録簿の部分 GeneratedRuntime/ParityOutcomes）は、基準の記録で Save フックが受けた段（Before / After）× 操作（`SaveOperation` の 3 値。因子の棚卸しの Source）× 当たった規則の振る舞い（After × 飛ばす系）を持つ。保存の全件必須（RequireAll）と、飛ばした操作の理由の有無（Reason＝NotApplicable・Absent・Present。飛ばす規則の当たらない呼び出しは NotApplicable）も持ち、3 因子の組 (RequireAll, Operation, Reason) を数える。
- mutation 実証済み（紹介者の付け替え・代替キーの更新・連絡先の customer_code・Save フックの規則の末尾の手・EF Core 単独のサーバーのフック登録・比べ方の条件）。
- 観点 `deleted` は `SaveResult.Deleted` のキーを並びに依らず比べる。フックがサーバーで足した行（`StoredLineKey`）だけは、リモートが名指せないので除く。

### 値の表

- `BackendParityValueDimensions`（登録簿の部分 GeneratedRuntime/ParityValues）は、乱数の列の操作が書く値 1 つを 1 ケースとし、範囲 × 日時の Kind × 日時の端数 × decimal の端 × blob の長さ × 文字列の文字を持つ。1 ケースは値の系統を 1 つだけ持つ（ほかは None）。網羅しない組は無く、既定の種の数（200）で全組が出る。
- mutation 実証済み（QuickER 版の SQLite の束縛で、Utc の日時をローカルへ換算する・端数をミリ秒へ切る・decimal を float 経由にする・非 ASCII を ? にする・空の blob を NULL にする、のどれも値の幅があると赤、値の幅を外すと違いが出ない）。

### SQL Server の系統の値の往復

- `BackendParitySqlServerValueRuntimeTests`（登録簿の部分 GeneratedRuntime/ParityValuesSqlServer・Docker）：乱数の操作の列とは別に、値の往復だけを QuickER 版 SQL Server と EF Core 版 SQL Server へ流す。図は `BackendParitySqlServerFixture`（値オブジェクトなし＝範囲の外の値もパラメータと SqlBulkCopy まで届く。DDL は SQL Server が断る SET DEFAULT の 2 本目を NO ACTION にした `BuildForSqlServerDdl` から作る）の表 `value_probes`。
- 書く経路 5 つ（InsertAsync・UpdateAsync・SaveAsync の挿入と更新・BulkInsertAsync）で書き、GetById・Include の無い Query・最後に 1 回の customers からの Include（QuickER 版は FOR JSON）で読む。比べるのは、期待（`BackendParitySqlServerValueExpectations`＝docs の写し）・2 つの実装先どうし・読む経路どうし・断られた書き込みが何も残さないこと（BulkInsert は 1 行でも断られればどの行も無い・更新は元の値のまま）。例外の型と文は比べない（docs の一括追加の節）。除外 blob は生の SELECT で読む。
- 次元表 `BackendParitySqlServerValueDimensions`：実装先 × 書く経路 × 列 × 値の形（列の型に無い形は `isValid`）。網羅しない組は、除外 blob の列と長い blob の形 × 更新の 2 経路の 4 組（除外列は UPDATE の値で書けない）だけ。
- `FixedCases_MatchDocsOnBothBackends`（普段・種なし）が成り立つ組を 1 行ずつ流して全組を出し、網羅しない組を照合する。`RandomSeeds_MatchDocsOnBothBackends`（`NightlyEngine`・`QUICKER_PARITY_SQLSERVER_VALUE_SEEDS` 普段 8・夜間 200）は 1 行に 2〜4 列の値を混ぜ、BulkInsert は 2〜5 行、2 回に 1 回 1 つの値を断られる形（列と形の組から一様に）へ置き換える。網羅しない組の照合は夜間の既定の種の数でだけ行う（普段の 8 種は書く経路 × 断られる形の組が欠ける）。
- 列は datetime2・time・datetimeoffset・date・decimal・varchar・nchar・nvarchar・varbinary・除外 blob と、datetime・smalldatetime・money・smallmoney（期待は 1/300 秒・分・小数 4 桁への丸めと型の範囲）。
- 作らない形は `BackendParitySqlServerValueNotGenerated.cs`（Accepted の 2 つだけ）。smalldatetime の秒が 29.999 以上 30.000 以下の値（決まった形は RoundUp 29.999 秒・CarryDay 30.000 秒・範囲の外は最後の分の 29.999 秒）と、datetime の 9999-12-31 23:59:59.997 を超えて丸めると範囲の外になる値（決まった形の OutOfRange）も作る。EF Core 版は生成 DbContext が datetime・smalldatetime に `HasColumnType` を出すので、SqlClient が QuickER 版と同じく丸め・断る（教えないと赤＝mutation 実証済み）。乱数の本流（`BackendParityGenerator`）と別の種の式で引くので、本流の種の指紋は変わらない（記録 `BackendParitySqlServerValues`）。
- 時間：決まった形 4 秒前後・普段の 8 種 1〜2 秒・夜間の 200 種 13 秒前後。
- mutation 実証済み（SqlBulkCopy へ渡す値の丸めを外す・切り捨てに戻す・範囲の端で止めない・空白と 0x00 の切りを外す・空白以外や 0x00 以外も切る・属性の Scale を出さない、の各回で赤）。

### 網羅の行

- `BackendParityCoverageRows`：Id は `coverage-`・7 行。乱数の列のテスト `RandomSequences_MatchBaseline` が種の前に流し（単独の種では流さない）、同じ次元表と結果の表で数える。
- 違反は既知の失敗の一覧で外さず、新しい失敗として赤にする。受け入れた手の差の打ち切りは乱数の列と同じに効く。
- 形は 2 つ。
  - 種の行：夜間の範囲の種のシナリオをそのまま流す。生成器を種 1〜2000 で走らせ、欠ける組を最も多く作る種から順に選んだ（種 854＝Blob×ClearContactKey・ClearContactKey×Watcher・SaveManyCustomers×HookEditsDeletedRow、217＝Full×DependentHeldParentDelete、316＝Full×AlternateKeyUpdate、334＝ThrowAfter×Optimistic、231＝結果の表の Before × Insert × ThrowBefore、447＝Common×TakesReleasedNameEarly・ForceOverwrite×TakesReleasedNameEarly）。
  - 種の行＋引数の上書き：種 8 の SaveManyOrders に ForceOverwrite を渡す。生成器は SaveMany に引数を渡さない。表が行バージョンを持たないので、確かめるのは 5 つの実装先が同じに受け付けること。版の後勝ちの意味は ConcurrencyFixture の系統が見る。
- シナリオの名前は範囲で終える（Observe が範囲を名前の末尾で読む）。
- 行は出すはずの組を宣言し、出さなければ `BackendParityCoverageRows.MissingTupleProblems` が行を名指しして赤にする。割り当ては Observe と共有の `BackendParityDimensions.Assignments`。生成器を変えて種の指紋が変わったら、指紋と一緒に種を選び直す。
- Mode×OpKind（Full×blob の Stream・Blob×Include／一括削除）は受け入れ。EF Core は除外 blob の Stream を持たず、リモート面は Include と一括削除を持たないため（docs）、混ぜた列は QuickER 版とインメモリでしか流せない。網羅しない組の一覧に残るのはこの 1 項目だけ。
- mutation 実証済み。

### 決まった形のシナリオ

- 次の領域は `BackendParityScenarios.{GraphSave,EfCore,Crud,SaveHook,Blob,Remote}.cs` の決まった形のシナリオと、SQL Server の 2 者比較 `BackendParitySqlServerRuntimeTests` のケース（値は `ExpectedLines` で固定）が持つ。
  - グラフ保存の書く順と Include して読んだグラフの保存。
  - EF Core の実行戦略と 1 行も当たらない文。
  - 直接 CRUD と BulkInsert と一括削除の契約。
  - Save フック（キーの型も）・除外 blob と Stream の契約（計算列も）・論理の外部キーの削除。
  - リモートの CRUD と保存の応答の書き戻し。
- 値そのもの（行の数・フックの順・戻り値）は期待の手（`ParityExpect`）で書く。
- キーと表名の形（GuidKey の主キー `tokens`・`binary(4)` の主キー `blobs`・ドットを含む表名 `main.regions`。図の親子 3 組）は、シナリオ `key-shape-{guidkey|binary|dotted}`（リモート面＝5 実装先）・`key-shape-{…}-full`（全機能面）・`key-shape-{…}-cascade`（親を子ごと消すグラフ保存）・`key-shape-dotted-blob-stream`（除外 blob の Stream）が持つ。手は 1 つの型 `KeyShapeOp` と形ごとの束縛 `KeyShapeBinding` で流し、キーは手のたびに新しいインスタンスで作る（GuidKey は同じ文字列の別の値オブジェクト、binary は同じバイト列の別の配列＝`FB FF BF n` は base64 で `+` `/` を含む）。読んだエンティティはスロットに置かず、保存先の状態（`ReadStateAsync`）に 6 表を含める。`key-shape-*` の最後の親の無い子の挿入は受け入れた手の差 `OrphanInsert` の印を付け、DB の 4 実装先が外部キーで断ることを期待の手で表明する（ドットの表では `main.region_notes` の外部キーが実際に作られていることの裏付け）。SQL Server の系統は下の「SQL Server の系統の決まった形のケースの軸」の `key-shape-*`。
- 図に載らない形（EditModel・名前付きクエリ〔Include を除く〕・有界バイナリ・素の int の主キー・HTTP 固有・rowversion・SQL Server の採番列）は元のクラスに残す。
- 名前付きクエリの Include（`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「一緒に取るナビゲーション（Include）」）は、手 `NamedQueryIncludeOp`（リモート面の名前付きクエリで呼ぶので 5 つの実装先で流れる）と、シナリオ `named-query-include-parent-list`・`named-query-include-single-parent-and-children`・`named-query-include-children-and-self-reference`・`named-query-include-role-named-parents`（`BackendParityScenarios.NamedQueryIncludes.cs`）が持つ。戻り値は行ごとに根の列・読んだ親の列・読んだ子のキー（キーの順）と、逆向きのナビゲーションの状態（読んだ親の子の一覧の数・読んだ子の親参照）を書く。乱数の生成器には足さない（作らない形の宣言 fixed-shape-surfaces）。行列の群は `NamedQueryInclude`。
- 名前付きクエリの集約をまとめて読む印（IncludeGraph・`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「一緒に取るナビゲーション（Include）」）は、手 `NamedQueryIncludeGraphOp`（リモート面の名前付きクエリで呼ぶので 5 つの実装先で流れる）と、シナリオ `named-query-include-graph-single`・`named-query-include-graph-list-merges-includes`・`named-query-include-graph-single-with-parent`・`named-query-include-graph-excluded-blob-of-child`（`BackendParityScenarios.NamedQueryIncludeGraph.cs`）が持つ。戻り値は行ごとに根の列と、集約（注文 → 明細の 2 段と連絡先の一覧 5 本）のキーと親参照の有無、読まない一覧（紹介した顧客・Include で選んだときだけ読むメモ）、根の親参照の列を書く。印と同じナビゲーションの Include は集約の節へ合流し、子・孫の親参照と読んだ根の親の子の一覧は空のまま。集約の子の除外 blob は EF Core だけが読む（`docs/code-generation-columns.md`「Excluding unbounded binary columns (ExcludeUnboundedBinaryColumns)」の「Not applied in EF Core mode」の項）ので、その行は実装先ごとの期待（`OutcomeByKind`）で表明する。行列の群は `NamedQueryInclude`。
- 名前付きクエリの省略できるパラメータ（`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「省略できるパラメータ」）は、手 `NamedQueryOptionalOp`（リモート面の名前付きクエリ `ListOptionalAsync` で呼ぶので 5 つの実装先で流れる）と、シナリオ `named-query-optional-null-omits-terms`・`named-query-optional-empty-values`・`named-query-optional-omitted-arguments`（`BackendParityScenarios.NamedQueryOptional.cs`）が持つ。null・空文字列・空のリスト・空白だけの文字列・値の組で流し、戻り値は行ごとに根の列と読んだ親の列（`NamedQueryIncludeOp` と同じ書式）を書く。手の `OmitNullsOnWire` は、リモートの実装先で null の引数を JSON のプロパティごと省いた本文を送り、直結の実装先では null を渡す（省いたプロパティが null と同じに読まれることを 5 実装先の一致で確かめる）。省いた本文も説明書と照らす（`OpenApiWireCheck`。要求の record の `= null` を外すと、説明書が印のあるプロパティを必須にして赤）。OR 群の選択肢に印を持つクエリ `ListAnyOf` は、手 `NamedQueryAnyOfOp` とシナリオ `named-query-optional-or-group`・`named-query-optional-or-group-omitted-arguments` が持つ（違うパラメータの群の全部残る・一部が残る・空文字列で全部外れる・空のリストの選択肢が残る形と、同じパラメータの群）。行列の群は `NamedQueryOptionalParameter`。
- 自己参照の表 `employees`（自己参照の 1 対多 2 本と、一意な外部キーの自己参照の 1 対 1）は、シナリオ `self-reference-include-children-and-one-to-one`（名前付きクエリの Include で 1 対多の子と 1 対 1 の子を読む。行列の群は `NamedQueryInclude`）と `self-reference-one-to-one-graph-save`（1 対 1 の後継を付ける・付け替える・新しい行で付ける・外すグラフ保存。行列の群は `GraphSaveRuntimeRemote`）が 5 実装先で持つ（`BackendParityScenarios.SelfReference.cs`）。生成 DbContext が自己参照の 1 対 1 の向きを取り違えると、EF Core と RemoteEfCoreOnly だけが赤になる。生成の Fluent の綴りは `CodegenCaseTests` の行 `model-efcore-relationship-*`（1 対多・1 対 1 × 別の表・自己参照）が見る。
  - 自己参照の親参照（`BackendParityScenarios.SelfReferenceParents.cs`）：Include は `self-reference-include-*` と `self-reference-parents-stay-null-without-include`、2 段の Include は `two-level-include-*`（逆向きへ戻る形は、ほかの表と同じく EF Core だけが断る。リモートの契約には `Query()` が無いので流さない）、親参照を入れた保存は `self-reference-parent-*`・`self-reference-report-*`、自分を指す行の書き込みは `self-reference-own-row-*`（代替キーを持つ `customers` の `referrer` と、読んだ後に消えた 2 行を `InsertWhenUpdateMissing` のグラフ保存で入れる形を含む）、手元のナビゲーションの同一性（書けた・行が無い・断り・取り消し × List・配列・読み取り専用）は `self-reference-filled-*`（一意と参照の照会 `-check-*` も含む。子の一覧に自分自身を入れるので、リモートでは要求が子を運ばないことを通信の照合が見る）。版との組は SQL Server のケース `self-reference-version-*`。
  - 自分の代替キーを参照する行の代替キーを変える更新（`BackendParityScenarios.OwnAlternateKey.cs`。表 `anchors`・`anchor_codes`）は `own-key-{外部キーの列}-from-{self|other}-to-{書いた後に指す行}-{経路}`。外部キーに合わない値を書く形はインメモリを受け入れた差で打ち切り、EF Core 版だけが断る 2 形（`own-key-{base|solo}-from-self-to-new-row-save-many`）は実装先ごとの期待で書く。
  - 自分の下に自分を持つ行のグラフ保存（`BackendParityScenarios.Rings.cs`。`employees` の一覧を上司・指導役・後継でつないで木に組む）は `ring-{輪の形}-{根の渡し方}-{変えた行}` と `ring-{輪の形}-mark-added`、変更のある根の下に輪がある形は `ring-below-*`、先祖が 16 行を超える深さの輪は `ring-deep-*`、同じ行が 2 つの一覧に入った輪でない形は `ring-none-shared-row-*`・`ring-none-deep-shared-row-*`（訪問済みの集合で飛ばすと、クライアントとサーバーの行の数がずれて赤になる）。直す前はプロセスごと落ちるので、赤は「合計 0 件」とエラー出力の Stack overflow で見る。
- 別の表どうしの 1 対 1（`customers` → `customer_profiles`＝一意な外部キー・ON DELETE CASCADE・グラフ保存の子）は、シナリオ `one-to-one-include-profile-single-list-parent-and-graph`（名前付きクエリの Include で単数・一覧・子の無い顧客・子から親への親参照・集約の印を読む。行列の群は `NamedQueryInclude`）と `one-to-one-graph-save-attach-edit-remove`・`one-to-one-graph-save-replace-and-move`・`one-to-one-cascade-delete-of-customer`（付ける・中の列を変える・外す・2 つ目の子と子を持つ顧客への付け替えを一意制約で断る・子の無い顧客へ付け替える・顧客ごと消す。行列の群は `GraphSaveRuntimeRemote`）が 5 実装先で、`one-to-one-graph-save-attach-new-unset-key`（外部キーを書かない新しい子を整合の検査が親のキーで埋める。リモートは説明書の照合が NOT NULL の外部キーの欠けで断るので直結の 3 実装先）が持つ（`BackendParityScenarios.OneToOne.cs`）。外したプロフィールは保存の後もナビゲーションに削除の印で残り、子を読まない顧客の削除（`DeleteAsync`・子を読まないグラフ保存）は DB の ON DELETE CASCADE が子を消してインメモリは子を残す（受け入れた手の差 `ParentDeleteWithChildren`）ので、シナリオの列の最後に置く。乱数の生成器は 1 対 1 の子の列（上の「生成器の手」）で、保存先の子か新しい子を付ける・中の列を変える・外す保存を作る。
- グラフ保存の外のリレーションと論理の制約（`src/QuickER.Runtime/CLAUDE.md`「グラフ保存の外の子」）は、図の `customers` → `customer_notes`（論理の外部キー・グラフ保存の外の印）とメモの論理の一意制約で、シナリオ `graph-save-excluded-*` の 8 本（`BackendParityScenarios.GraphSaveExcluded.cs`）が実装先の一致で持つ（リモート面に無い手〔一括削除など〕を含むシナリオはリモートの 2 つを除く 3 実装先）。乱数の生成器は `customer_notes` を作らない（作らない形の宣言 graph-save-excluded-relationship）。
  - 根拠の範囲：シナリオが流れるのは SQLite の図の 5 実装先（リモートのサーバーは QuickER 版 SQLite と EF Core SQLite）だけ。SQL Server の QuickER 版・EF Core 版は流さない（`BackendParitySqlServerRuntimeTests` はシナリオの走らせ役を持たない）。行列の SQL Server の列の `GraphSave`・`NamedQueryInclude` の担当は前からのクラスのままで、印のリレーションは受け持たない（行の表の説明にそう書いた）。SQL Server の QuickER 版の Include の読み手（FOR JSON の射影）が `IsParentReference` と `IsCollection` だけを読み `Cascade` を読まないことは、コードを読んで確かめただけ（`Runtime.SqlServer.g.cs` に `.Cascade` を読む所は無い）。
- 機能 × 実装先の行列（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.shape-matrix.md`「機能 × 実装先の行列」）で、実装先の一致が受け持つセルは、シナリオの群（`RuntimeMatrixEngines.ScenarioGroups`）のシナリオが流れる実装先から導く。群のシナリオが実在することは `RuntimeTestMatrixTests.EveryRuntimeTestClass_ShouldAppearInMatrix` が照合する。
- 利用者のトリガーのある表への書き込み（区切り db-triggers のトリガーの世界）は、トリガーの DDL を持つ共有の部品 `UserTriggerWorld`（今は SQLite の DDL だけ。種類は AFTER と BEFORE の監査・AFTER の書き換え）と、シナリオ `user-trigger-{種類}-{direct-crud|graph-save|bulk-insert-and-execute-delete}`（`BackendParityScenarios.Triggers.cs`・9 本）が持つ。トリガーは種まきの後の最初の手 `OutsideSqlOp` で張り、監査の表は手 `OutsideScalarOp` で読む（どちらもインメモリでは流さない）。戻り値（更新・削除の成否・保存した行の数・一括挿入と一括削除の件数）がトリガーの書いた行を数えないことと、トリガーが行ごとに 1 回動くこと（監査の表）・書き換えた列（保存先の行）を期待の手で表明する。行列の群は `UserTrigger`。EF Core の可搬の生成物の水準は、基底の Fact `GeneratedEfCoreDialectRuntimeTestsBase.UserAuditTriggers_DoNotChangeCounts` を SQLite・PostgreSQL・MySQL・Oracle の派生で流す（方言ごとのトリガーの DDL は派生が持つ）。
  - 根拠の範囲：このシナリオが流れるのは SQLite の図の 4 実装先（QuickER 版 SQLite・EF Core SQLite・リモートのサーバーが QuickER 版 SQLite と EF Core SQLite）だけ。SQLite の件数はトリガーの書いた行を数えない（`sqlite3_changes`）ので、製品のどの腕も通らない守り。製品が分岐する SQL Server の系統（OUTPUT 句を外した版の読み戻し・`@@ROWCOUNT`・SqlBulkCopy の FireTriggers）は `BackendParitySqlServerRuntimeTests` のケース `user-trigger-sqlserver-*`（上の「SQL Server の系統の決まった形のケースの軸」）が持つ。EF Core の PostgreSQL・MySQL・Oracle は、可搬の派生が基底の Fact（上の文）を Docker で流す。
- 削除する行の値を代替キーで取る保存（EF Core が後回しの行を 2 つめの文脈で書く形）は、シナリオ `graph-updated-row-takes-alternate-key-of-deleted-row`・`-with-new-dependent`・`-user-connections`（`ParityScenario.EfCoreUserConnections`＝EF Core の DbContext を利用者が持つ 2 本の接続から交互に作る構成。接続は破棄の後に開くと断る）・`ef-retry-updated-row-takes-alternate-key-of-deleted-row` と SQL Server のケース `alternate-key-taken-from-deleted-kit-*` が 5 実装先（SQL Server は 2 者）の一致で持つ。
- 変更の無い同じインスタンスに 2 つ以上の道で届き、その下に変更を持つ行がある保存は、軸から組んだシナリオ `n3-unchanged-instance-{道の数}-{経路}-{変更の位置}`（`BackendParityScenarios.UnchangedTwice.cs`＝道の数 2・3 × 単数の SaveAsync〔根の紹介先のコレクションに同じ顧客を道の数だけ置く〕・複数形の SaveAsync〔同じ根を道の数だけ渡す〕× 変更の位置＝子・孫・下に変更が無い対照の 12 本）が持つ。どの実装先も書く前に `InvalidOperationException` で断り、フックは鳴らない（対照は何も書かずに成功する。3 回目の効果測定の HB8）。削除の道を含む組は `n3-unchanged-instance-{deleted-twice|deleted-then-saved|saved-then-deleted}-{none|unchanged|added}`（同じファイル＝削除する根の紹介先のコレクションに同じ顧客を 2 回置く・削除する根と顧客の根を複数形の SaveAsync へ 2 つの順で渡す × 下の行＝無い・変更の無い注文・新しい注文の 9 本）が持つ。削除の道が 2 つなら下に依らず断り、削除の道と保存の道なら新しい注文があるときだけ断る（ほかは削除の道が 1 回だけ消して成功する）。
- Before のフックが新しい行のキーを決める保存（`ParityHookBehavior.AssignKey`）は、シナリオ `n2-hook-assigned-keys-reach-new-children`（親のキーが新しい子へ届く）と、軸から組んだシナリオ `n2-hook-assigned-keys-{型}-{数}-{置き場所}-{経路}`（`BackendParityScenarios.HookAssignedKeys.cs`＝新しい行の数 1・2・3 × 根の顧客・注文・明細 × 同じ親・別の親〔根の顧客は根〕× 単数の SaveAsync・複数形の SaveAsync の 24 本）が持つ。フックは保存ごとの通し番号で違うキーを決める（`ParityHookRecorder.NextKey`・最初のキーは `ParityHookRecorder.AssignedCustomerKey` などのまま。グラフ保存の手が保存の前に `ParityHookRecorder.BeginSave` で番号を戻す）。同じ型の新しい行が 2 つ以上の 18 本は 3 回目の効果測定の HB1 の受け入れで、EF Core 版は新しい行を Before のフックの後に追跡へ入れる（`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「グラフ保存の追跡」）ので、どの実装先でも同じ結果になる（既知の違いの宣言は無い）。フックが飛ばすキーの未設定の新しい行が同じ型に 2 つある保存（シナリオ `n2-hook-skipped-new-rows-{型}-2-same-{経路}`＝注文・明細 × 単数・複数形の SaveAsync の 4 本）も、どの実装先も何も書かずに成功する。作らない組は `BackendParityHookAssignedKeysNotGenerated` に宣言する。
- 代替キーでない一意な値の J3 を SQL Server の EF Core で見るのは `GraphSaveEfCoreSqlServerRuntimeTests` だけ（SQL Server のケースの図の一意な列は代替キーだけで、EF Core は代替キーを `HasIndex` で並べないので、`HasIndex` を外す壊し方はケースの図では赤にならない）。
- 同じ保存の更新が手放した一意な値を後ろの更新が取る連鎖のうち、連鎖の 2 段目が手放す行よりキーの小さい行で取る形（EF Core は同じ表の更新をキーの順に並べるので、この形だけが 2 段目の受け渡しを確かめる）は、シナリオ `graph-updated-rows-take-unique-values-released-in-chain-against-keys`（`BackendParityScenarios.GraphSave.cs`）が 5 実装先で持つ。乱数の生成器も連鎖を作る（形の印 `TakesReleasedName`・`TakesReleasedNameEarly`）が、この並びは乱数の列ではまれ。取る行を手放す行より前に渡す形（鎖の逆順）・取る行が手放す行の祖先の形（根が紹介先の手放す名前を取る）・兄弟の紹介先どうしの形は、シナリオ `graph-updated-rows-take-unique-values-released-taker-first`・`graph-updated-root-takes-unique-value-released-by-referral`・`graph-updated-referral-takes-unique-value-released-by-later-referral` が持ち、後回しの行の下の形（3 段目）と新しい行が取る形は `graph-held-back-referral-takes-unique-value-released-by-later-referral`・`graph-new-row-takes-unique-value-released-by-later-update` が持つ。
