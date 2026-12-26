# QuickER.Runtime の詳細：グラフ取得とグラフ保存

索引は `src/QuickER.Runtime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## グラフ取得（IncludeGraph）

利用者向けの意味論は `docs/code-generation-queries.md`（.ja）の「グラフ取得（IncludeGraph）」節。

- `Query().IncludeGraph()` は、グラフ保存が辿るのと同じ子方向カスケード閉包を Include ツリーへ展開する、per-entity 生成の拡張メソッド（静的クラス `SqlQueryExtensions`）。契約 interface は不変・オプションなし常時生成（Repository 契約が出る構成のみ）。カスケード子を持たない葉は `=> query;` の no-op。
- Include ツリーは「1 ナビゲーション 1 ノード」を不変条件にする。実行器は子コレクションを置換でバインドし（SQLite IncludeLoader / InMemory IncludeAttacher）、SQL Server は同名 JSON プロパティが衝突するため、同一ナビの重複ノードは先行の孫を静かに消すか実行時エラーになる。
  - Include（2 形）/ ThenInclude（2 形）/ AddIncludeNodes の全経路が `SqlQuery<T>.MergeInclude`（internal 静的。判定の単一正本。PropertyInfo 照合は参照一致＋Name×DeclaringType フォールバック）を通って既存ノードへマージする。EF Core 流の分岐 Include（`Include(A).ThenInclude(B)`＋`Include(A).ThenInclude(C)`）が 4 実行器で成立する。
  - `AddIncludeNodes` はツリーをディープコピーして取り込む。デデュープは既存ノードの再利用なので、コピーしないと `IncludeGraph().Include(...).ThenInclude(...)` が生成拡張の static 共有ツリーを変異させ、以後の全クエリを汚染する。
  - 終端メソッドへ渡すプラン（`SqlQuery.BuildPlan`）は、条件・並びのリストに加えて Include の木もノードごとに写す。写さないと、終端の後に同じナビゲーションの Include へ続けた ThenInclude が、渡したプランのノードへ子を足す（同じナビゲーションの Include は既にあるノードを返すため）。ガード：`SqlQueryPlanSnapshotTests`。
- 閉包計算（`CSharpGenerationModelBuilder.IncludeGraph.cs`）が組んだツリーを `SqlQuery<T>.AddIncludeNodes`（infra_visibility）へ直接渡す構造は不変。閉包はナビ宣言順 DFS の edge-skip で、パス上に既出のテーブルへ向かう辺は展開しない。スキップした辺は Info 診断 `CodeGen_Info_IncludeGraphSkippedNavigations` で名指しする。自己参照・相互参照ナビは空のまま返る。
- 実行器 4 実装は無変更。
- ガード：`IncludeGraph{AdoSqlServer,AdoSqlite,EfCoreSqlite,InMemory}RuntimeTests`（3 階層チェーン＋取得→編集→保存の往復。パリティは `IncludeGraphRuntimeTestsBase`）、自己参照 edge-skip の `IncludeGraphSelfReference{AdoSqlServer,AdoSqlite,InMemory,EfCoreSqlite}RuntimeTests`（重複 Include マージ / 兄弟分岐 / 共有ツリー不変性のシナリオを含む）。

### 書く順

- グラフ保存の書く順は `GraphSaveOrder`（Core）の規則 1 つで、Save フックは 4 つの実装先が同じ順に走る。文の順は QuickER 版とインメモリがこの順で、EF Core は SaveChanges が決める（EF Core の補いは `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「書く順への対応」）。
  - 手放す行を先に：同じ保存で、新しい行か更新する行（取る行・insertWhenUpdateMissing の挿入になる行を含む）の今の一意な値（主キーを除く `[UniqueConstraint]`＝代替キーを含む）が、更新する行（手放す行）の保存先の値と同じで、手放す行の今の値と違うなら、取る行を手放す行の歩きの後へ移す（`GraphSaveOrder` の `OrderByReleases`。①の段の中と③の段の中だけで並べ替え、段をまたぐ組は移さない）。順は行ごとに決める：「手放す行 → 取る行」と「新しい行 → その下の行・その行を外部キーで参照する行」を辺にし、辺を満たす行のうち元の並びで一番前の行から書く（親の歩きの順から外れた行だけが始点になる）。輪に入る辺（互いに取り合う組・新しい行が下の行の手放す値を取る形）だけを捨て、ほかの組は並べる（輪は DB が断る＝ほかの形と同じ）。Save フックの順も手放す行が先になる（今の順で通る保存は計画を作らず、順は変わらない）。計画の歩きは行の数に比例させる（組ごとに木を歩き直すと行の数の 3 乗になる）。
    - 並べ替えない組：参照される一意な列（代替キー）の値を更新する行と、その新しい値を指す行の前後は辺に入れない。
  - 保存先の値は実装先ごとに読む（`GraphSaveOrder.StoredRowsToRead` が、同じ保存で 2 行以上を書く型の更新する行と、同じ型の新しい行か更新する行がある削除する行〔`cascadeDelete` ならその下の行も〕を名指し、`For` の引数 `storedRows` で受ける）：QuickER 版はトランザクションの中の `SelectByIdSql`（`ReadStoredRowsAsync`）、インメモリはストアの行、EF Core は試行ごとの追跡しない読み取り。書く順の規則は `GraphSaveOrder` の 1 か所のままで、読み方だけが実装先ごと。外すと、取る行を先に渡した保存が QuickER 版で DB に断られ、EF Core と結果が割れる（フックの順も手放す行が先になる）。
  - ガード：`GraphSaveOrderTests.Releases_WriteTheTakingRowAfterTheGivingRow`（行 `release-*`）・`Releases_FindAnOrderWheneverOneExists`（4 行までの木の総当たり：正しい順が 1 つでもあれば見つける）・`Releases_WalkEachRowAFixedNumberOfTimes`（子の一覧を読む回数が行の数に比例）・`StoredRowsToRead_ListsRowsThatCanHandAValueOver`、`GeneratedRuntime/Parity`（乱数の列の手 `TakeReleasedName` が別の乱数の列で取る行の順を混ぜ、形の印 `TakesReleasedNameEarly` を次元表が必須の組として数える）・`BackendParityRuntimeTests` のシナリオ `graph-edited-then-deleted-*`・`graph-updated-rows-take-unique-values-released-taker-first`・`graph-updated-root-takes-unique-value-released-by-referral`・`graph-updated-referral-takes-unique-value-released-by-later-referral`・`graph-held-back-referral-takes-unique-value-released-by-later-referral`・`graph-new-row-takes-unique-value-released-by-later-update`、`BackendParitySqlServerRuntimeTests` のケース `alternate-key-new-takes-released-*`・`alternate-key-gone-insert-takes-released-*`（新しい行・insertWhenUpdateMissing の挿入が代替キーを取る形）。
  - 行を削除しない保存はグラフの順（各ルートをたどり、新しい行と更新する行は子より先）。
  - 行を削除する保存は 3 段：①削除しない書き込みをグラフの順に（削除する行と後回しの行は、その下の行ごと飛ばす）②削除をたどった順に（サブツリーは子から）③後回しの行を、その下の行と一緒にたどった順に。
  - `GraphSaveOrder.For` が根を 1 回たどって `StartingPoints`（削除も後回しもしない根 → `Deletions` → `HeldBack`）を作る。歩く側はその始点から順に歩き、子のループで `Defers(child)` の子を飛ばす（後回しの行の下の削除も 2 段目へ回し、3 段目の歩きでは飛ばす。後回しの行の下の行は個別には後回しにしない）。
- 後回しにするのは、同じ保存で削除する行がまだ持つ値を取る行だけ。
  - 削除する行の主キーか一意な値（`[Key]` と `[UniqueConstraint]`）を取る新しい行と、一意な値（主キーを除く）を取る更新する行。
  - 新しい行の未設定の外部キーは、整合の検査が埋める値（今の親のキー。親のキーも同じ保存が埋めるなら、埋まる元まで上の親を辿る）で読む（`GraphSaveOrder.For` が `GraphConsistency.Check` を呼び、`TryGetFilledValue` を読む）。親のキーを親の Before のフックが決める形は、計画の時点で親のキーが未設定なので null を含む値として何にも重ならない（docs の制限）。行のキーは全部の `[Key]` の組で比べる（複合主キーの子に届くのは EF Core だけ）。外すと、外部キーを含む一意制約の値を取る新しい子を後回しにせず、DB に断られる。ガード：`GraphSaveOrderTests` の `HoldBack_ReadsUnsetForeignKeyFromParent`（行 `hold-back-unfilled-fk-*`）・`Fill_ReadsAParentKeyThatIsFilledItself`・`HoldBack_ComparesTheWholeKey`（行 `composite-key-hold-back-*`）。実装先どうしの一致は `BackendParityNotGenerated` の Pending（BackendParity の世界に外部キーを含む一意制約の子と複合主キーの表が無い）。
  - 値は削除する行と、削除が連鎖するときはその下の既存の行から集める（新しい行の値は集めない）。一意な値は保存先の行の値で、主キーは行の値で読む（変えてから消す行も、DB の行は元の値を持つ）。今の値で読むと、元の値を取る行を後回しにせず DB に断られる。保存先に行が無ければ一意な値は何も持たない。ガード：`GraphSaveOrderTests` の `HoldBack_ReadsStoredValuesOfDeletedRows`・`HoldBack_CountsTheKeyOfADeletedRowThatIsGone`、`GeneratedRuntime/Parity`（形の印 `TakesDeletedName`）。`IncludeKeys.Normalize` の形で、文字列は大文字小文字を区別せずに比べ、null を含む値は何にも重ならない。`[UniqueConstraint]` は属性型を出す構成でだけ読む。
- 削除を後ろへ回すので、子を別の親へ移して元の親を消す保存が根の並びに依らず通る。削除が先に走ると、外部キーに断られるか、CASCADE が移した行まで消して続く更新が偽の NotFound になる。
- 段の中はグラフの順なので、新しい行を参照する行はその後に書く。値が重なる新しい行を、それより前に書く行が参照する形は 1 回では通らない（docs の既知の制限＝3 回の保存に分ける）。2 行の一意な値の入れ替えも DB が最初の更新で断る（インメモリは通す）。逆に、代替キーを手放す行を参照する行を同じ保存で別の行へ向け直す形は、QuickER 版は向け直す行を先に渡せば通り、EF Core 版は渡す順に依らず外部キーに断られる（docs に書いた受け入れた差。`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「変わった代替キーを自分で書く」）。
- キーも同じで、同じ保存で行を削除し同じキーの行を足すと置き換わる（DB に無いキーでは新しい行が残る）。EF Core は同じキーの削除と挿入を 1 つの UPDATE に畳むので、戻り値の行数だけが 1 になる（BackendParity の既知の違い）。
- 実装：QuickER 版は `EntityGraphSaver.SaveGraphsAsync`（Repository の単一・複数の入口が通る。既存の `SaveAsync` はグラフの順のまま）、インメモリは Before の走査と書き込みの走査が同じ計画を歩く。
- EF Core で 3 段に従うのは記録の順（＝フックの順）だけで、文の順は 1 回の SaveChanges の中で EF Core が決める。補いは `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「書く順への対応」「変わった代替キーを自分で書く」（試行ごとの外部キーの読み取りと、一意制約ごとの `HasIndex(…).IsUnique()`。削除する行の値を代替キーで取る行があるときは、3 段目を 2 つめの文脈の SaveChanges で書く。分ける判定は `GraphSaveOrder.TakesDeletedValue`＝後回しの判定の本体を列で絞ったもの）。
- ガード：`GraphSaveOrderTests`、`BackendParityRuntimeTests` のシナリオ（`graph-delete-then-add-same-unique-value-*`・`graph-remove-and-add-same-key-*`・`graph-move-*`・J3 の `graph-updated-row-takes-deleted-unique-value-*` と、子を持つ形の `graph-updated-row-takes-unique-value-of-deleted-row-with-children-*`、新しい行を後回しにしない `graph-new-row-referenced-by-another-root-*`・`graph-save-new-row-without-shared-value-keeps-order`、順序を固定する `graph-save-*-keeps-order` など）、`GraphSaveEfCoreSqlServerRuntimeTests`、`GraphSaveSqliteFileRuntimeTestsBase.NullUniqueValues_DoNotOrderTheSave`、`BackendParitySqlServerRuntimeTests`（`move-stale-note-and-delete-old-gadget`）、`ConcurrencyInMemoryRuntimeTests.SaveAsync_RemoveAndAddSameKeyInOneSave_KeepsNewRow`。mutation 実証済み。
  - 書く順の総当たり `GeneratedRuntime/GraphSaveOrder`：3 行までの木の全部と 4 行の抜き出しを、`GraphSaveOrderGridTests` が計画と網の店で、`GraphSaveOrderGridBackendTests` が 3 実装先の保存（フックの順・残る行・断った組の集まり）で確かめる。SQL Server は `GraphSaveSqlServerOrderRuntimeTests`（子の表が 2 つ・Docker）。
  - 総当たりが見分けない分岐の受け持ち：後回しの行の下を個別に後回しにしない（`belowHeldBack`）は `GraphSaveOrderTests`（断られる組の数が変わらない）、3 段目の中の並べ替えは同じ表の行 `release-third-stage-below-held-back-row`（普段の抜き出しで捕まえるのは 1 組だけ）、網の店の親の SET NULL は `GraphSaveOrderGridBackendTests` の SQLite との突き合わせ。

### 削除した子の外れ方

- グラフ保存が成功したら、削除した子は残った親のカスケードのコレクションから外れる（4 つの実装先で同じ）。
  - 子の RowState は Removed のまま。Save フックが飛ばした子は残す。単一のカスケードの子（1 対 1）は外さない。削除したルートの子孫には触れない（`EditModelCollection` の `AcceptChanges` と同じ規則）。
  - 消した行（`SaveResult.Deleted`）は、削除の操作を走らせた行の全部。行が既に無かった削除と、送るまでもない新しい行も含み、フックが飛ばした行と DB が自分で消した行は含まない。
  - 規則の本体は Core の `CascadeCollections.RemoveDeletedChildren` 1 つ。QuickER 版・インメモリ・EF Core の後始末（`GraphSaveOperations.Settle`）と、リモートのクライアントの確定（`RemoteSentGraph.Accept`）が呼ぶ。
- ガード：`BackendParityRuntimeTests`（観点 `deleted` が全部の保存で消した行を比べる）の `graph-remove-child-through-root`・`graph-remove-children-one-skipped-by-hook`・`graph-remove-root-with-children`、`BackendParitySqlServerRuntimeTests.DeletedSingleChild_StaysOnItsNavigation`。mutation 実証済み。
  - 消した子を行の等しさでなく参照で外す：`rule:runtime-row-equality-lookups`（未修正の所は既知の失敗に載る）。
- 削除する行の下の新しい行（Added）には DELETE（インメモリはストアからの削除）を送らない（一覧の `GraphSaveOperation.HasStoredRow` が偽。EF Core はエントリを持たない記録にする）。Save フックの Before / After と記録は変えない。外すと、同じキーの別の行（別の親の下の新しい行・グラフの外の既存の行）を消すか、版のある表で偽の競合になる。外せないコレクションの削除する子は整合の検査が書く前に断るので、`RemoveDeletedChildren` には届かない。ガード：`BackendParityRuntimeTests` のシナリオ `graph-delete-added-under-removed-*`（フックの回数と順も比べる）・`BackendParitySqlServerRuntimeTests`（ケース `delete-added-note-under-removed-gadget`）。
- EF Core 側の補い（保存が渡したエンティティのナビゲーションを変えない・`ClientNoAction`・削除フックの順）は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「渡したエンティティのナビゲーションを変えない」「削除の振る舞いとフックの順」、リモートが飛ばした行を応答に載せる規則は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」。

### 保存の間に変わったグラフ

- 保存の後始末は、保存の前に控えた行の一覧だけを確定する（直結は `GraphSaveOperations` の操作の一覧、リモートのクライアントは送る前に控える `RemoteSentGraph`）。グラフを歩き直すと、保存の間に足した行（After が足した明細・応答を待つ間に利用者が足した行）を、書いていないのに変更なしにし、並べ替えた行へ隣の行の値を書き戻す。
- リモートの応答の値は、送った行の実体へ書き戻す。待つ間に値を変えた列には書かず、その行は `Updated` で残る（ほかの列は書き戻す＝版も届く）。待つ間に付けた削除の印は残り、コレクションから外すのは応答の `Deleted` が名指す行だけ。1 行の `InsertAsync`・`UpdateAsync` も、変えた列へは書き戻さない（`RowState` は触らない）。
- 待つ間に変えた行も、保存が残した行の印（`EntityBaseCore.IsKeptBySave`）で「保存した後の変更」と読む（→ `src/QuickER.Runtime/CLAUDE.accept-saved.md`「AcceptSaved」）。「書いていない」と読むと、新しい行を次の保存が挿入し直す。
- 値が変わったかは、送る前に控えた CLR の値（配列は複製。`RemoteEntityGraph.KeepColumnValues`）と今の値を比べる（`ColumnValueComparison`＝フックの後の比べ方と同じ正本）。JSON の文字列で控えると、列の多い表の保存でクライアントの割り当てが約 3 倍になる。
- EF Core 版は、After がナビゲーションに加えた変更を、保存の成否に依らず、渡したときの形へ戻した後で当て直す（→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「渡したエンティティのナビゲーションを変えない」）。
- ガード：`RemoteSaveResponseClientTests`（表 `WaitingEdits` × 単一・複数、印の行、1 行の挿入・更新）、`BackendParityRuntimeTests` の `waiting-edit-*`（次の保存の答え）・`hook-after-*`（変更の種類 × 保存の成否）。

### グラフ保存の外の子

- `[NavigationReference]` の `cascade` が偽の子方向（リレーションの印 `ExcludeFromGraphSave`。生成の側の正本は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「グラフ保存が辿る子と論理の制約の印」）は、グラフ保存の書き込みと削除・`MarkAdded(includeChildren: true)`・カスケード削除の閉包のどれも辿らない（4 つの実装先で同じ）。
  - 親を保存しても、印の子は Added でも挿入せず、Updated でも書かず、Removed でも消さず、子の RowState も変えない。根の削除はその子を残す。
  - 名前付きクエリの Include は子として読む。リモートの応答は、印の子の除外列も運ばない（除外列の取り除きは印の子も歩く）。
  - 辿ると、利用者が保存の対象から外した子を親の保存が書き換え、根の削除が消す。
- 論理の外部キー・一意制約（DB に無い）は、どの実装先も強制しない（インメモリは論理の一意制約で断らない）。`CheckUniquenessAsync`・`CheckReferencesAsync` は数える。
- ガード：`BackendParityRuntimeTests` のシナリオ（`graph-save-excluded-children-are-not-written`・`graph-save-excluded-children-are-not-marked-by-mark-added`・`graph-save-excluded-children-are-kept-by-root-delete`・`graph-save-excluded-children-are-kept-by-execute-delete`・`graph-save-excluded-children-are-read-by-named-query-include`・`graph-save-excluded-children-blob-is-stripped-from-named-query-include`・`graph-save-excluded-logical-unique-is-accepted-and-reported`・`graph-save-excluded-logical-foreign-key-is-counted-by-reference-check`）。

### 整合の検査

- グラフ保存は、外部キーとナビゲーションが食い違うグラフと、同じ行を 2 回書くグラフを、書く前に 4 つの実装先で同じ規則で断る。規則の本体は Core の `GraphConsistency.Check` 1 つ。
  - 入口：QuickER 版の `EntityGraphSaver.SaveGraphsAsync`・インメモリの `SaveRootsAsync`・EF Core のグラフ保存（DbContext を作る前）・リモートのクライアントの `SaveAsync` の単一と複数（送る前＝サーバーまで届けて 500 にしない）。
  - たどるのは保存がたどる行だけ（削除する行は `cascadeDelete` のときだけ下へ、ほかは `cascadeSave` のときだけ下へ）。
- 外部キーとナビゲーションの食い違い：親が持つナビゲーション（単一・コレクション）の子の外部キーが親の主キーと違えば `InvalidOperationException` で断る（削除する子は見ない。変更の無い子も見る）。
  - 新しい子で外部キーが既定値のものだけは、断らずに親のキーで埋める（`Fill`）。埋めるのは子の Before のフックの直前なので、親の Before のフックが決めたキーが子へ届く（どの実装先も `GraphSaveOperations.CollectAsync` の 1 か所。フックの無い保存も同じ）。
  - 保存が失敗したら、埋めた外部キーを未設定へ戻す（`RestoreFilled`。コミットまでを囲む catch が呼ぶ）。埋めた値から変わっていれば触らない。戻さないと、親のキーを変えてからの保存のやり直しが食い違いとして断られる。ガード：`BackendParityRuntimeTests` のシナリオ `failed-save-restores-keys-*`（原因 × 深さ × 保存の経路と、番号を変えたやり直し）・`GraphSaveOrderTests`。
  - 2 つめの別の親に持たれた新しい子は断る。
  - 保存済みの行（`Added` でない行）の文字列の外部キーは、大文字小文字と末尾の空白だけの違いなら断らない（DB の照合順序が受けた行。照合順序は図に無いので、DB が区別する構成でも通す）。新しい行は綴りまで同じを求める。外部キーは書き換えない：EF Core は登録の fix-up で親の代替キーの綴りを外部キーへ書くので、その組（`SpelledApart`）のナビゲーションだけを登録の前に外す（→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「渡したエンティティのナビゲーションを変えない」）。ガード：`GraphSaveOrderTests.Pairs_AcceptASpellingOnlyTheCollationSeesAsEqual`・`BackendParityRuntimeTests` のシナリオ `graph-foreign-key-spelled-as-stored-*`・`BackendParitySqlServerRuntimeTests` のケース `foreign-key-spelled-*`。
- 同じ行を 2 回書く：同じ (型, 正規化したキー) の行に複数のインスタンスで届くとき、書き込み（更新・新しい行）が 2 つ以上、削除が 2 つ以上、削除と更新の両方、のどれかなら断る。
  - 削除する行の下の新しい行は書かないので、どちらにも数えない（ガード：`GraphSaveOrderTests.SameRows_DoNotCountANewRowBelowADeletedOne`〔削除する行の下の更新する行は、削除 1 回と数える〕）。
  - 削除と新しい行の組（置き換え）は断らない（`GraphSaveOrder` の後回しが置き換えにする）。
  - どのインスタンスも変更を持たなければ、2 つめ以降を EF Core が追跡しない（`IsUntracked`。追跡すると同じキーの 2 つのインスタンスで EF Core が断る）。キーが未設定の行は数えない。
- 同じインスタンスに 2 つの道で届く：保存の 2 つのコレクションに持った同じインスタンスや、複数のルートの保存の一覧に 2 回渡した同じ根が、自分の変更（新しい行・更新・削除）を持てば、`Collect` が 2 度目に届いたところで断る（キーが未設定の新しい行も）。
  - 変更の無いインスタンスへの 2 度目は通す。ただし、2 つの道がどちらもインスタンスを削除するか、下に変更を持つ行（削除の道が消し、ほかの道が書くか、両方の道が書く）があれば同じく断る（`WrittenOnBothPaths`。道の順に依らない）。削除の道と保存の道で届き、下に変更の無い行だけなら、消すのは削除の道 1 回だけなので通す。変更の無いインスタンスに 2 度届く道はどちらも必ずその下を歩くので（子として届くのは親の道が子を歩くとき＝保存の道は `cascadeSave`・削除の道は `cascadeDelete`、根として届くのは `cascadeSave` で下に変更があるときだけ）、カスケードの指定は見ない。道ごとに下を歩き直すので、QuickER 版は下の新しい行を 2 回挿入して主キーで断られ、EF Core は 1 回書いて After のフックを道の数だけ鳴らしていた（3 回目の効果測定の HB8）。ガード：`BackendParityRuntimeTests` のシナリオ `n3-unchanged-instance-*`（道の数 2・3 × 単数の SaveAsync の紹介先のコレクション・複数形の SaveAsync の根 × 変更の位置＝子・孫・下に変更の無い対照）と `n3-unchanged-instance-{deleted-twice|deleted-then-saved|saved-then-deleted}-{none|unchanged|added}`（削除の道を含む組 × 下の行）。
  - 外すと、QuickER 版とインメモリは道ごとに書き（2 回の INSERT は主キーで断られ、2 回の UPDATE は 2 行と数える）、EF Core は 1 回だけ書き、リモートのクライアントは 2 回送ってサーバーに断られる。`GetAllAsync` の一覧を外部キーでつないだグラフと、追跡ありの DbContext のクエリで読んだグラフがこの形になる（生成した Repository の Include は置き場所ごとに別の実体を返す。docs のグラフ保存と EF Core モード）。
  - ガード：`BackendParityRuntimeTests` のシナリオ `n3-same-instance-two-collections-new`・`-update`・`-delete`・`n3-same-instance-twice-in-roots`（5 実装先とも書く前に断り、フックは鳴らない）。mutation 実証済み。
- 残す行のカスケードのコレクションが削除の印の子を持ち、保存の後にその子を外せない（`ICollection<T>` でない・`IsReadOnly`＝配列・`ReadOnlyCollection<T>`。判定は `CascadeCollections.CanRemoveFrom`）なら、書く前に名指しの `InvalidOperationException` で断る（Save フックが飛ばす子も数える）。削除の道で 2 度目に届いた変更の無いインスタンスは削除する行に数え、`cascadeDelete` なら下を歩き直す（道の順に依らない）。同じ行・未設定のキー・名指しの文の行のキーは全部の `[Key]` の組（`CompositeKey`）。外すと、外せないコレクションは保存の後に例外になるか子を残して次の保存がもう一度消し、保存の道が先の並びでだけ同じキーの別のインスタンスの変更と組まずに通り、複合主キーの別々の行（EF Core だけが届く）を同じ行として断る。ガード：`BackendParityRuntimeTests` のシナリオ `graph-readonly-collection-*`・`n3-unchanged-instance-*-other-*`、`GraphSaveOrderTests.SameRows_CompareTheWholeKey`（行 `composite-key-same-rows-*`）。
- 外すと、実装先ごとに保存の結果が割れる（QuickER 版とインメモリはナビゲーションを無視して外部キーで書き、EF Core は fix-up でナビゲーションを採り、同じ行の 2 回の書き込みは後勝ちか追跡の衝突になる）。
- 乱数の列では食い違うグラフを作らない（どの実装先も断るので、後の列が何も比べなくなる）。
- ガード：`BackendParityRuntimeTests` のシナリオ `n2-navigation-overrides-foreign-key`・`n2-unchanged-child-foreign-key-differs`・`n2-parent-reference-differs`・`n2-new-children-take-parent-keys`・`n2-hook-assigned-keys-reach-new-children`・`n3-same-row-one-instance-changed`・`n3-same-row-both-instances-changed`、`RemoteSaveResponseClientTests.Save_InconsistentGraph_IsRejectedBeforeSending`・実装先の一致の `n2-*` / `n3-*`（`n3-unchanged-instance-*` を含む）。mutation 実証済み。
  - 埋める外部キーの形（親の種類 × 手元の値 × 道）：`GeneratedRuntime/ForeignKeyFill`。

### 自分の下に自分を持つ行

- 自己参照の表の行は、自分の下に自分と同じ実体を持つことがある（`GetAllAsync` の一覧を外部キーでつないで木に組んだとき、自分か自分の下の行を親に持つ行がなる。追跡ありの DbContext のクエリでもなる。生成した Repository の Include は置き場所ごとに別の実体を返すのでならない）。グラフ保存は、上にある行へ戻らずに歩く。
  - 行を集める・書く・印を戻す歩きは、`GraphSaveWalk.ChildrenOf` を通す（QuickER 版の `EntityGraphSaver`・インメモリの `InMemoryCascade`・EF Core の `TrackNode` ほか・書く順の `GraphSaveOrder`・リモートの `RemoteEntityGraph` とクライアント）。飛ばすのは今たどっている道の上にある行だけで、2 つのコレクションに入った同じ実体は 2 回たどる。
  - 訪問済みの集合で飛ばす形にすると、変更の無い同じ実体が 2 つのコレクションに入ったグラフで、クライアントが 1 回・サーバー（本文では別の 2 行）が 2 回と数え、保存の応答の突き合わせが断る。
  - 有無だけを見る `GraphSaveWalk.HasChanges` と、印を付けるだけの `MarkAdded(includeChildren: true)` は、数に意味が無いので訪問済みの集合で止まる。`HasChanges` は、保存が階層ごとに呼ぶので、子を持つ行を 1,000 行見るまでは集合に入れない（始めから入れると、深いグラフの保存が目に見えて遅くなる）。
  - 上にある行は、16 行までは 1 つずつ比べ、超えたら集合で引く（浅いグラフの保存で集合を作らない）。
  - リモートの保存の本文は、`RemoteEntityGraph.ToSend` が、上にある行の位置を外した写しに替える（上にある行を持つグラフのときだけ。利用者のグラフは変えない）。数える側と同じ `ChildrenOf` を通すので、数えた行と本文の行が一致する。グラフ保存の対象にしない子の一覧も本文に載るので、写しはそれも歩く。
- 輪の行か、その下の行が変更を持てば、2 つの道で届くので整合の検査が断る（上の「整合の検査」の、同じインスタンスに 2 つの道で届く形と同じ文）。
- 外すと、保存・`MarkAdded` がスタックを使い切ってプロセスごと落ちる（例外にならないので、利用者は捕まえられない）。本文の写しを外すと、一覧の要素に `null` が載り、説明書のスキーマに合わない。
- EditModel と Mapper の歩き（`HasGraphChanges`・`CreateEntity` ほか）は対象外。輪を持つ EditModel は作れない（→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「自己参照の輪と親の親」）。
- ガード：`BackendParityRuntimeTests` のシナリオ `ring-*`（`BackendParityScenarios.Rings.cs`）・`rule:template-cascade-children-callers`（テンプレートでカスケードの子を直に読む所の一覧）。

### Save フックが無制限バイナリ列を書いたとき

- Save フックが無制限バイナリ列を書いたら、保存が書いた行のうち、フックが blob を書いた行の版だけをコミットの前に読み直し、コミットの後に反映する。
  - `SaveHookSession` は After に渡す context を内側の型 `WriteNotingContext` で包み、`WriteBinaryColumnAsync` が呼ばれたら（成否に依らず）書いた行（エンティティの型とキーの組）を `BinaryColumnWrites` に控える（ファイル糖衣はインターフェイスの既定実装が包みの `WriteBinaryColumnAsync` を呼ぶので同じく控える）。
  - 読み直すかは `RowVersionCollector.WasBlobWritten` の 1 か所が決める：同じ型の書き込みのキーを `IncludeKeys.Normalize` の形で行のキーと比べ、整数と Guid のキーだけを行ごとに照らす。文字列と `byte[]` のキー（SQL Server は照合順序で比べ末尾の空白を無視し、`binary(n)` は 0x00 で詰めるので、序数の比較では書いた行を見落としうる）と、書いたキーの形が行のキーと違うときは、その型の保存した行を全部書いたとみなす（保守側＝読み直しすぎの側）。
  - blob の書き込みは UPDATE が触らない列なので、行のほかの値はエンティティのままで正しく、版だけが進む。保存の文の `OUTPUT` が返した版のままでは、同じインスタンスの次の保存が偽の競合になる。
  - 型全体で読み直すと、フックが生 SQL で変えた同じ型のほかの行の版まで取り込み、その行の次の保存が生 SQL の変更を黙って上書きする（文字列と `byte[]` のキーの表には今も残る）。行で絞っても、フックが blob と生 SQL を同じ行に書いたときは読み直しがその行の生 SQL の変更を隠す（docs の After の節の制限）。
- `ExecuteSqlAsync` では立てない。SQL はどの列でも変えられるので、版だけを読み直すと、フックが書いた列を次の保存が古い値で黙って上書きする。行の全列の読み直しは、監査ログの行の追加というよくある使い方の保存を毎回重くするので採らない。SQL で保存した行を書くと、次の保存は従来どおり競合になる（docs で、Before でプロパティに入れるよう案内）。
- 読み直す範囲を変更のない行へ広げてはいけない。自分の UPDATE で守られていない行の版を取ると、読んだ後にほかの利用者がした変更を取り込み、次の保存がそれを黙って上書きする。
- 読み直しは、After が直した行の書き直し（`src/QuickER.Runtime/CLAUDE.crud.md`「Save フック」）より前に行う。書き直しは、行の版が控えた版と同じときだけ新しい版を採るので、後に読むと、blob を書いた行の次の保存が偽の競合になる。
- 読み直した版をコミットの前にエンティティへ書いてはいけない（コミットが失敗すると DB に無い版が残る）。
- EF Core は blob を書けない（`WriteBinaryColumnAsync` は NotSupported）ので読み直しを持たない。インメモリは元から公開後のスナップショットから版を読み直す。
- SQL Server の読み直しは `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Save フックが書いた blob の版の読み直し」、SQLite のセーブポイントは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」。
- ガード：SQL Server の 2 者比較 `BackendParitySqlServerRuntimeTests` のケース（`hook-sql-stamps-same-row`・`hook-sql-stamps-saved-parent`・`hook-without-writes-no-reread`・`hook-audit-row-no-reread`）、`SaveHookAdoSqlServerBinaryWriteRuntimeTests`（行で絞る形の Theory＝キーの型 3 つ〔int の gadgets・文字列の folios・binary の seals〕× 生 SQL を書く先〔同じ型のほかの行・ほかの型〕と対照）、`SaveHookAdoSqliteBinaryWriteRuntimeTests`。mutation 実証済み（行の絞り込みを外すと int の 2 形、文字列・`byte[]` のキーも行ごとに照らすと文字列と binary のほかの行の形が赤）。

## Include とカスケード削除のキー照合

- Include とカスケード削除の CLR 側のキー照合は `IncludeKeys.Normalize` を通す。主キーと外部キーの CLR の型は一致するとは限らない（SQLite の `INTEGER` 主キー＝long を `INT` の外部キー＝int が参照する・両端の値オブジェクトの型が違う）。箱詰めした値は `(object)1L` と `(object)1` が等しくならないため、素の値で辞書を引くとナビゲーションがエラーなしに空になり、インメモリのカスケード削除は子を消し残す。
  - 正規化は、値オブジェクトを開き、long に収まる整数を long にそろえ、`byte[]` をバイト列の 16 進文字列にする（配列は参照で比べられ、同じキーの 2 回の読み出しが一致しない）。Core 在住。
  - 正規化した値は突き合わせ専用。SQLite の `IncludeLoader` が子の IN 句へ束縛するのは元の値（`binary` のキーだけはバイト列、それ以外は従来どおり正規化した値）。16 進文字列を束縛すると列のどの値にも一致しない。
  - SQLite の `IncludeLoader` の 3 か所とインメモリの `IncludeAttacher`・`InMemoryCascade` が共有する。SQL Server は FOR JSON の相関で SQL 側が比べるので該当しない。
- カスケードする一括削除（QuickER 版の `ExecuteDeleteAsync`）は、条件に合った行のキーを始めに一時表 `quicker_deleted_keys` へ取り、子孫と対象の行を全部その表で絞って消す。文ごとに利用者の条件を評価し直すと、子孫の削除で動いたトリガーが条件の列を書き換えたとき、子孫だけが消えて親が残るか、条件に合わなかった親が消える。
  - SQL Server は 1 つのコマンドの中の `#` の表（パラメータつきのバッチの終わりに DB が消す）で、`CommandTimeout` は削除の全体に掛かる。SQLite は `temp.` の表で、同じトランザクションの中で作って消す。カスケードで辿る子が無い表と `cascadeDelete: false` は 1 文のまま。
  - ガード：`BackendParityRuntimeTests` のシナリオ `user-trigger-condition-column-cascade-delete`・`user-trigger-condition-column-cascade-delete-fails`、`CodegenCaseTests` の行 `exec-cascade-delete-and-save-statements`。
- SQLite の 3 か所の扱いは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「Include のローダ（IncludeLoader）」、インメモリは `src/QuickER.Runtime.InMemory/CLAUDE.md`「ストアのキー比較」。
- ガード：`TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests` の `IncludeAcrossKeyTypes_AssemblesRelations` / `CascadeDeleteAcrossKeyTypes_RemovesChildren`、`IncludeKeysTests`。mutation 実証済み。
