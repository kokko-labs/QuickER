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
  - 手放す行を先に：同じ保存で、新しい行か更新する行（取る行・insertWhenUpdateMissing の挿入になる行を含む）の今の一意な値（主キーを除く `[UniqueConstraint]`＝代替キーを含む）が、更新する行（手放す行）の保存先の値と同じで、手放す行の今の値と違うなら、取る行を手放す行の歩きの後へ移す（`GraphSaveOrder` の `OrderByReleases`。①の段の中と③の段の中だけで並べ替え、段をまたぐ組は移さない）。鎖はどの段も移し、互いに取り合う循環の組は移さない（DB が最初の更新で断る＝ほかの形と同じ）。取る行が手放す行の祖先なら、取る行を動かさず、手放す行へ下る道の子を取る行の前へ後回しにする（取る行が新しい行なら並べ替えない＝新しい行は下の行より先に挿入するので、QuickER 版は断る）。Save フックの順も手放す行が先になる（今の順で通る保存の順は変わらない＝移すのは取る行が手放す行より先に来る組だけ）。
  - 保存先の値は実装先ごとに読む（`GraphSaveOrder.StoredRowsToRead` が、同じ保存で 2 行以上を書く型の更新する行を名指し、`For` の引数 `storedRows` で受ける）：QuickER 版はトランザクションの中の `SelectByIdSql`（`ReadStoredRowsAsync`）、インメモリはストアの行、EF Core は試行ごとの追跡しない読み取り。書く順の規則は `GraphSaveOrder` の 1 か所のままで、読み方だけが実装先ごと。外すと、取る行を先に渡した保存が QuickER 版で DB に断られ、EF Core と結果が割れる（フックの順も手放す行が先になる）。
  - ガード：`GraphSaveOrderTests.Releases_WriteTheTakingRowAfterTheGivingRow`（行 `release-*`）・`StoredRowsToRead_ListsUpdatedRowsOfSharedTypesOnly`、`GeneratedRuntime/Parity`（乱数の列の手 `TakeReleasedName` が別の乱数の列で取る行の順を混ぜ、形の印 `TakesReleasedNameEarly` を次元表が必須の組として数える）・`BackendParityRuntimeTests` のシナリオ `graph-updated-rows-take-unique-values-released-taker-first`・`graph-updated-root-takes-unique-value-released-by-referral`・`graph-updated-referral-takes-unique-value-released-by-later-referral`・`graph-held-back-referral-takes-unique-value-released-by-later-referral`・`graph-new-row-takes-unique-value-released-by-later-update`、`BackendParitySqlServerRuntimeTests` のケース `alternate-key-new-takes-released-*`・`alternate-key-gone-insert-takes-released-*`（新しい行・insertWhenUpdateMissing の挿入が代替キーを取る形）。
  - 行を削除しない保存はグラフの順（各ルートをたどり、新しい行と更新する行は子より先）。
  - 行を削除する保存は 3 段：①削除しない書き込みをグラフの順に（削除する行と後回しの行は、その下の行ごと飛ばす）②削除をたどった順に（サブツリーは子から）③後回しの行を、その下の行と一緒にたどった順に。
  - `GraphSaveOrder.For` が根を 1 回たどって `StartingPoints`（削除も後回しもしない根 → `Deletions` → `HeldBack`）を作る。歩く側はその始点から順に歩き、子のループで `Defers(child)` の子を飛ばす（後回しの行の下の削除も 2 段目へ回し、3 段目の歩きでは飛ばす。後回しの行の下の行は個別には後回しにしない）。
- 後回しにするのは、同じ保存で削除する行がまだ持つ値を取る行だけ。
  - 削除する行の主キーか一意な値（`[Key]` と `[UniqueConstraint]`）を取る新しい行と、一意な値（主キーを除く）を取る更新する行。
  - 新しい行の未設定の外部キーは、整合の検査が埋める値（今の親のキー）で読む（`GraphSaveOrder.For` が `GraphConsistency.Check` を呼び、`TryGetFilledValue` を読む）。親のキーを親の Before のフックが決める形は、計画の時点で親のキーが未設定なので null を含む値として何にも重ならない（docs の制限）。行のキーは全部の `[Key]` の組で比べる（複合主キーの子に届くのは EF Core だけ）。外すと、外部キーを含む一意制約の値を取る新しい子を後回しにせず、DB に断られる。ガード：`GraphSaveOrderTests` の `HoldBack_ReadsUnsetForeignKeyFromParent`（行 `hold-back-unfilled-fk-*`）・`HoldBack_ComparesTheWholeKey`（行 `composite-key-hold-back-*`）。実装先どうしの一致は `BackendParityNotGenerated` の Pending（BackendParity の世界に外部キーを含む一意制約の子と複合主キーの表が無い）。
  - 値は削除する行と、削除が連鎖するときはその下の既存の行から集める（新しい行の値は集めない）。`IncludeKeys.Normalize` の形で、文字列は大文字小文字を区別せずに比べ、null を含む値は何にも重ならない。`[UniqueConstraint]` は属性型を出す構成でだけ読む。
- 削除を後ろへ回すので、子を別の親へ移して元の親を消す保存が根の並びに依らず通る。削除が先に走ると、外部キーに断られるか、CASCADE が移した行まで消して続く更新が偽の NotFound になる。
- 段の中はグラフの順なので、新しい行を参照する行はその後に書く。値が重なる新しい行を、それより前に書く行が参照する形は 1 回では通らない（docs の既知の制限＝3 回の保存に分ける）。2 行の一意な値の入れ替えも DB が最初の更新で断る（インメモリは通す）。逆に、代替キーを手放す行を参照する行を同じ保存で別の行へ向け直す形は、QuickER 版は向け直す行を先に渡せば通り、EF Core 版は渡す順に依らず外部キーに断られる（docs に書いた受け入れた差。`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「変わった代替キーを自分で書く」）。
- キーも同じで、同じ保存で行を削除し同じキーの行を足すと置き換わる（DB に無いキーでは新しい行が残る）。EF Core は同じキーの削除と挿入を 1 つの UPDATE に畳むので、戻り値の行数だけが 1 になる（BackendParity の既知の違い）。
- 実装：QuickER 版は `EntityGraphSaver.SaveGraphsAsync`（Repository の単一・複数の入口が通る。既存の `SaveAsync` はグラフの順のまま）、インメモリは Before の走査と書き込みの走査が同じ計画を歩く。
- EF Core で 3 段に従うのは記録の順（＝フックの順）だけで、文の順は 1 回の SaveChanges の中で EF Core が決める。補いは `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「書く順への対応」「変わった代替キーを自分で書く」（試行ごとの外部キーの読み取りと、一意制約ごとの `HasIndex(…).IsUnique()`。削除する行の値を代替キーで取る行があるときは、3 段目を 2 つめの文脈の SaveChanges で書く。分ける判定は `GraphSaveOrder.TakesDeletedValue`＝後回しの判定の本体を列で絞ったもの）。
- ガード：`GraphSaveOrderTests`、`BackendParityRuntimeTests` のシナリオ（`graph-delete-then-add-same-unique-value-*`・`graph-remove-and-add-same-key-*`・`graph-move-*`・J3 の `graph-updated-row-takes-deleted-unique-value-*` と、子を持つ形の `graph-updated-row-takes-unique-value-of-deleted-row-with-children-*`、新しい行を後回しにしない `graph-new-row-referenced-by-another-root-*`・`graph-save-new-row-without-shared-value-keeps-order`、順序を固定する `graph-save-*-keeps-order` など）、`GraphSaveEfCoreSqlServerRuntimeTests`、`GraphSaveSqliteFileRuntimeTestsBase.NullUniqueValues_DoNotOrderTheSave`、`BackendParitySqlServerRuntimeTests`（`move-stale-note-and-delete-old-gadget`）、`ConcurrencyInMemoryRuntimeTests.SaveAsync_RemoveAndAddSameKeyInOneSave_KeepsNewRow`。mutation 実証済み。

### 削除した子の外れ方

- グラフ保存が成功したら、削除した子は残った親のカスケードのコレクションから外れる（4 つの実装先で同じ）。
  - 子の RowState は Removed のまま。Save フックが飛ばした子は残す。単一のカスケードの子（1 対 1）は外さない。削除したルートの子孫には触れない（`EditModelCollection` の `AcceptChanges` と同じ規則）。
  - 規則の本体は Core の `CascadeCollections.RemoveDeletedChildren` 1 つ。ADO の 2 方言・インメモリ・EF Core の `EntityGraphSaver.AcceptChanges` と、リモートのクライアントの `AcceptChanges` が呼ぶ。
- ガード：`BackendParityRuntimeTests` の `graph-remove-child-through-root`・`graph-remove-children-one-skipped-by-hook`・`graph-remove-root-with-children`、`BackendParitySqlServerRuntimeTests.DeletedSingleChild_StaysOnItsNavigation`。mutation 実証済み。
- 削除する行の下の新しい行（Added）には DELETE（インメモリはストアからの削除）を送らない（QuickER 版の `DeleteGraphAsync`・インメモリの `DeleteGraph`。EF Core はもとから登録しない）。Save フックの Before / After と記録は変えない。外すと、同じキーの別の行（別の親の下の新しい行・グラフの外の既存の行）を消すか、版のある表で偽の競合になる。外せないコレクションの削除する子は整合の検査が書く前に断るので、`RemoveDeletedChildren` には届かない。ガード：`BackendParityRuntimeTests` のシナリオ `graph-delete-added-under-removed-*`（フックの回数と順も比べる）・`BackendParitySqlServerRuntimeTests`（ケース `delete-added-note-under-removed-gadget`）。
- EF Core 側の補い（保存が渡したエンティティのナビゲーションを変えない・`ClientNoAction`・削除フックの順）は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「渡したエンティティのナビゲーションを変えない」「削除の振る舞いとフックの順」、リモートが飛ばした行を応答に載せる規則は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」。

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
  - 新しい子で外部キーが既定値のものだけは、断らずに親のキーで埋める（`Fill`）。埋めるのは子の Before のフックの直前なので、親の Before のフックが決めたキーが子へ届く（QuickER 版は `SaveNodeAsync` の挿入の枝・インメモリは Before の走査・EF Core は Before のループの挿入。フックが無ければ書く前にまとめて `FillAll`）。
  - 2 つめの別の親に持たれた新しい子は断る。
- 同じ行を 2 回書く：同じ (型, 正規化したキー) の行に複数のインスタンスで届くとき、書き込み（更新・新しい行）が 2 つ以上、削除が 2 つ以上、削除と更新の両方、のどれかなら断る。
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

### AcceptSaved

- EditModel が保存を受け入れるのは Mapper の `AcceptSaved` で、保存の後の Entity の状態を 1 行ずつ見て決める。`editModel.AcceptChanges()` の意味は変えない（保存を見ずに全部を受け入れる）。
  - 生成 `ApplyToEntity` の最後の `RememberApplied` が、EditModel に自分から作った Entity を覚えさせる（Core の internal。読み込み〔`ApplyToEditModel`〕と受け入れで捨てる）。子は位置でなくこの対応でたどる（保存は削除した子をコレクションから外すので、位置ではたどれない）。
  - 覚えるのは保存用の組み立て（`includeRemoved: true`）だけで、表示用の組み立て（`false`）は記録を変えない（Mapper の `RememberApplied` の先頭の判定）。最後の保存用の組み立てが前の記録を置き換えるので、受け入れられるのは最後に組み立てたグラフだけ。表示用の組み立てが記録を置き換えると、保存したグラフの代わりに保存していない表示用の Entity（Added のまま）を見て、書いた行をフックが飛ばした行と取り違え、保存した変更が受け入れられずに残る。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の手の表示用の組み立て → 受け入れ）。mutation 実証済み（判定を外すと赤）。
  - Mapper の `AcceptSaved(editModel, entity)` は、EditModel が覚えている最後の保存用の Entity と違う Entity（参照の比較）を受けたら、何も受け入れずに契約を名指しした `InvalidOperationException` を投げる（覚えていなければ渡された Entity で受け入れる）。子は記録でたどるので、2 回目の保存用の組み立ての後に 1 回目の Entity で受け入れると、根は 1 回目の結果・子は 2 回目の Entity（保存していない Added のまま）を見て、書いた行をフックが飛ばした行と取り違える。黙って受け入れるとその食い違いが残る。コレクションの `AcceptSaved` は要素ごとに記録で引くので、この検査を持たない。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の手の保存用の組み立て → 受け入れ＝表明 6：投げて店は保存の結果のまま・HasGraphChanges と RemovedItems は受け入れる前のまま。続けて 2 回目の Entity〔保存していない〕で受け入れ直すと投げず、どの行も保存が飛ばした行の扱いで残る〔足して消した新しい行だけは去る〕）。mutation 実証済み（検査を外すと 8 群が赤・受け入れてから投げると 6 群が赤）。
  - 受け入れは、渡された保存に入った行だけを決着させる。入ったかは、行が覚えている Entity がその保存のものかで決め、入っていない行は状態も削除の追跡も変えない。捨てる新しい行としてコレクションから去らせるのも、組み立ての記録が無い・この保存に入った・最後の保存用の組み立てが外した（`LeftOutOfLastBuild`）のどれかに限る（コレクションの `AcceptSaved` の `Discarded`）。広げると、1 行ずつ保存する画面で、ほかの保存を待つ新しい行の削除の予定まで忘れ、その保存が挿入した行が店に残る。
  - 組み立ての後に別の親へ移した行は、組み立てた場所（`BuiltIn`）の受け入れが決着させる（`SettleMovedRows`）。元の場所で削除が保存されていれば、店に行が無いので移した先で部分木ごと Added にし（`SettleTakenRow`）、書かれていれば読み戻す。移した先の別の保存の受け入れでは決着させない。
  - Entity が Unchanged＝書いた行は、列を読み戻して（`LoadSavedColumns`＝既定は `LoadColumns`。子のコレクションは作り直さない）Unchanged にする。読み戻しを外すと、版が古いままで 2 回目の保存が偽の競合になり、Before フックが書いたキーも戻らない。
  - 組み立ての後・受け入れの前の変更（保存の間の編集・`MarkRemoved()`・`Remove()`）は、受け入れが残して次の保存が書く。
    - `RememberApplied` が確定値の写しを取り（列の表 `EditModelColumns`。BeginEdit の写しとは別の配列）、書いた行の受け入れは、読み戻しの前に写しと違う列（比べ方は setter と同じ `ConfirmedValueEquals`＝値オブジェクトは値・配列は参照・`DateTimeOffset` は時差まで）を控え、読み戻しの後に戻す。戻した列があれば Updated、組み立ての後に印を付けた行は `Removed` のまま（足して消した行の印 `_removedWhileAdded` は外して通常の削除にする）、どちらでもなければ Unchanged。読み戻しは先に行の編集を打ち切る（値は戻さない）。
    - 入力文字列も組み立てのときの写しと違う列（序数の比較）を控え、確定値を戻して入力を確定値から作り直した後に、控えた入力をバインディングの setter で戻す（`RestoreEditsMadeSinceApplied`）。戻す前の確定値を覚え、戻した入力が違う値（比べ方は控えるときと同じ）に変換されたら、確定値を元へ戻して入力を確定値から作り直す（確定値が勝つ）。変換できない入力（変換のエラーと一緒に残る）と同じ値の別の綴り（100 に対する `100.0`）は打ったまま残す。違う値に変換される入力は、確定値より古い（保存のフックが列に別の値を書いた・後の編集が入力を変えずに値を変えた）。setter に任せると、利用者が上書きしていない値を古い入力が黙って戻す。
    - 組み立てのとき変換のエラーを持っていた列は、受け入れの時点でもまだ変換のエラーを持っていれば、入力が写しと同じでも控える入力に数える（写しの `_appliedUnconverted`）。変換できなかった入力は変換した値を持たず、読み戻した値に負ける相手が無いので、組み立ての後に打ったものと同じく残す。保存する値は確定値（打つ前の値）のまま。数えないと、読み戻しが利用者の打った文字列と変換のエラーを黙って消す。
    - ガード：`table:EditModelScenarios` の em-row-edit の行 `accept-saved-input-same-value-hook-rewrites`・`accept-saved-input-derived-value`（違う値に変換される入力は確定値に負ける）・`accept-saved-input-same-value-keeps-spelling`・`accept-saved-input-unconvertible-keeps-error`（打ったまま残る対照）・`GeneratedRuntime/EditModelOps`（組み立ての前と、保存が投げた後の組み立て直しの前に打った変換できない入力＝表明 InputKept）。
    - コレクションの受け入れは、外す・受け入れる・追跡から外すを全部決めてから当てる（受け入れが記録を捨てるので、順に当てると後の判定が記録を読めない）。削除が保存されたかは、組み立てた Entity が削除だったかも見る。印・追跡中の要素も、実体が書かれた（`AppliedRowWritten`＝削除でなく変更なし）なら読み戻して版を新しくし、追跡中の要素の戻す状態（`PriorState`）を受け入れた状態にする（組み立ての前に印を付けて外した要素は除く）。
    - 保存用の組み立ての後に外した新しい行は、保存が挿入しうるので追跡する（`TrackRemoval`）。挿入されていれば追跡に残って次の保存が消し、されていなければ受け入れで去る（`RemovedItems` と `HasChanges` は受け入れまでこの行を含む）。保存が投げたときは追跡に残り、次の保存用の組み立てはこの行を入れず（Mapper の `CreateEntities` の `IsDiscardedNewRow` の絞り込み）、その保存の受け入れで去る。絞り込みを外すと、組み立て直したグラフが店に無い行の削除を持ち、EF Core のグラフ保存が断る。
    - 組み立ての後に差し替えた単一の子は、`ChildLink` が組み立てたときの子（`RememberBuilt`）を覚えていて、書かれていれば受け入れる。受け入れないと、版の古いその子を付け直した保存が同じ主キーの挿入か偽の競合になる。
  - 削除を保存した子を追跡から戻すとき（`MarkSubtreeAdded`）、印の付いた子孫は Added にせず足して消した行と同じ状態にし（`MarkDescendantAdded`）、その下の部分木も同じく挿入の対象にする（印の子孫を後で `MarkAdded` すると、下の印の無い行も一緒に挿入する）。部分木の記録は捨てる（消えた行を書いた行と読ませない）。Added にすると、親を戻した保存が利用者の消した子孫を挿入し、下の部分木を前の状態のまま残すと、印の子孫を戻した保存が下の行を店に無いまま Unchanged で残す。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の編集・印・Remove を A＝組み立ての後・B＝受け入れの前に当てる列と、F＝保存が投げた後〔Before フックが投げる保存〕に当てて組み立て直す列と、段 4 の親の戻し。受け入れの後の表明 3〔HasGraphChanges〕は段 2 の手に依らず掛ける。受け入れの前の組み立ての削除は店にある行だけを名指す〔表明 7〕。投げた保存は店と HasGraphChanges・RemovedItems を変えない〔表明 8〕。既知の失敗は空）。判定役は EditModel の状態を読まず、自分の表（店と画面の意図）から期待を作る。mutation 実証済み（列を戻す・状態を決める・印の行を Removed のまま残す・足して消した印を外す・印と追跡中の書いた行の受け入れ・足して消した印の行のうち書いた行を残す判定（コレクションと単一の子）・戻した親の要素の子孫・差し替えた単一の子・組み立ての後に外した新しい行の追跡・戻す状態の更新を 1 つずつ戻すと、どれも 1〜8 群が赤。組み立て直しの絞り込みを外すと、新しい行の 3 群が F の Remove の列の表明 7 で赤）。根のコレクションの群（`customer-collection-saved`）が、Mapper のコレクションの受け入れと、削除を保存した要素を戻した後の子への手（MarkAdded・Remove）と、子孫の削除の印（注文・注文と明細）を流す。エンジンから届かない腕（戻した要素の単一の子）は、`EditModelOpSequenceNotGenerated` に Pending で宣言する。
  - Added・Updated のまま＝フックが飛ばした行は、状態を残す。
  - Removed＝削除した行。根と単一のカスケード子は、フックが飛ばした削除と見分けられないので削除済みとして扱う（docs の Save フックの節）。決着は `SettleSavedDeletion` の 1 か所（`AcceptSaved` と、親の `AcceptChanges` の 1 対 1 の子が通す）：行の編集を打ち切り、下の追跡を解き、行は `Removed` のまま、後の `MarkAdded()` が下の行ごと挿入する印（`_deletionSaved`）を立てる。外すと、`CancelEdit` が消えた行を保存済みの状態へ戻し、`MarkAdded()` した行だけが挿入されて下の行が失われる。コレクションの子の削除は、親の Entity のカスケードの子に残っていればフックが飛ばしたとみなして削除待ちのまま残す（`Remove()` は追跡に、`MarkRemoved()` はコレクションに）。
  - 組み立ての後に削除を取り消した行（外した要素をコレクションへ戻す・`MarkRemoved()` を `CancelEdit` で戻す）を保存が消したときは、基底の `AcceptSaved` がその行と下の行を Added にする（`MarkSubtreeAdded`）。次の保存が挿入し直す。飛ばした削除かは呼び出し側が言う：Mapper の根の `AcceptSaved(editModel, entity, deletionSkipped)` は真偽値で、根のコレクションの `AcceptSaved(editModels, entities, deletionSkipped)` は Entity ごとの述語で受け（どちらも省略すると全部の削除を保存したとみなす）、子のコレクションは親の Entity のカスケードの子に残っているかで決める。単一の子はフックが飛ばした削除と見分けられないので削除したとみなす（既知の割り切り＝フックが飛ばした行を戻すと、次の保存が主キーの重複で名指しの例外になる。docs の AcceptSaved の節）。Added にしないと、取り消した行が Unchanged のまま残り、店から消えたまま次の保存も書かない。
  - ガード：`table:EditModelScenarios` の行（受け入れの範囲＝`one-by-one-marked-stored`・`one-by-one-unsaved-new-row-leaves-with-its-own-save`・`rebuild-left-out-new-row-leaves`・`rebuild-left-out-tracked-new-row-leaves`、移した行＝`move-after-build-of-deletion-inserts`・`move-after-build-of-skipped-deletion-updates`・`move-after-build-other-parent-accept-waits`、削除の決着＝`single-below-deleted-root-mark-added`）と、`GeneratedRuntime/EditModelOps` の 2 回に分ける保存・受け入れの後の `CancelEdit` と `MarkAdded` の列。mutation 実証済み。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の取り消しの手〔コレクションへ戻す・`CancelEdit`〕を A・B に当てる列と、根を保存する群・単一の子でフックが削除を飛ばす形）。
  - 削除が保存に入った行（Entity が削除）の受け入れは、下のどのコレクションの削除の追跡も解く（`ReleaseSetAsideRows(all: !deletionSkipped)`）。削除を保存したとき（`all`）は、`Remove()` で外して追跡している行を全部追跡から外して部分木ごと挿入の対象にする（`MarkSubtreeAdded`＝コレクションが自分の要素の削除を受け入れるときと同じ。削除がその下の行も一緒に消した）。フックが削除を飛ばしたときは、外して追跡している新しい行（`IsDiscardedNewRow`）だけを外す（削除した行の下には何も挿入していない。保存済みの行は店に残るので追跡に残す）。単一の子は飛ばしたかが分からないので、いつも削除を保存したとみなす（上の既知の割り切り）。画面にある子（印の無い子）は変えない。コレクションの受け入れは、外して追跡している要素のうち削除を飛ばしたものも `AcceptSavedApplied(deletionSkipped: true)` で受け入れる（追跡には残る）。外すと、店に無い行（削除が消した子・入っていない新しい行）が親の `RemovedItems` に削除の追跡として残り、戻したときに挿入でなく削除の対象になる。
  - 削除を保存した印の要素がコレクションから去るとき、保存済みの行は `MarkDescendantAdded` で捨てる行の印を立て、下の部分木も同じく印を付ける（店に行が無い）。戻しても保存に入らず、`MarkAdded()` で下の印の無い行ごと挿入する。足して消した新しい行は記録を捨てるだけ。判定はコレクションの `SettleDeparted` の 1 か所で、同じ判定を通す入口は 2 つ（`AcceptSaved` の去る腕・`AcceptChanges()` の `RemoveAcceptedDeletions`）。印を立てないと、戻した行が `Removed` のままコレクションに入り、次の保存用の組み立てが店に無い行の削除を入れる（EF Core のグラフ保存は断る）。入口ごとに写すと片方だけが取り残される。
  - ガード：`GeneratedRuntime/EditModelOps`（孫の群で親を外し、組み立ての後に新しい明細を外し、親の削除を飛ばす保存と飛ばさない保存を受け入れる列と、段 4 の削除の印のある戻した要素の子の取り外し・受け入れで去った行の戻し〔段 3 が AcceptSaved と AcceptChanges の両方〕）。
- コレクションは 1 つのインスタンスを 1 回だけ持つ：`InsertItem`・`SetItem`（`Add`・`Insert`・`AddRange`・`InsertRange`・インデクサの代入）は先頭の `RefuseHeldElsewhere` の 1 か所で、同じインスタンスが別の位置にあれば位置を名指しした `InvalidOperationException` を投げ、何も変えない（追跡・Owner・状態のどれも）。`SetItem` は自分の位置（`allowedIndex`）だけを数えないので、要素をその位置へ置き直すのは断らない。範囲の操作（`AddRange`・`InsertRange`＝`InsertCheckedRange`）と初期の並びを受けるコンストラクタは、隣の `RefuseHeldOrRepeated` が並びを先に読み切って参照の辞書で 1 回だけ確かめ（すでに持つ要素と並びの中の重複）、当たれば何も入れずに断る。範囲の挿入は確かめた要素についてだけ `InsertItem` の検査を省き、CollectionChanged のハンドラが途中で要素を入れたら（`_insertions`）残りを 1 つずつの検査に戻す。通すと、同じ行を 2 回持つコレクションの保存・受け入れ・`RemovedItems` の意味が決まらない。範囲で 1 つずつ確かめると、n 個の `AddRange` が O(n²) になる。
  - ガード：`GeneratedRuntime/EditModelOps`（段 4 のコレクションにある要素の戻し＝断りと、断りの前後で店・HasGraphChanges・RemovedItems が同じ）。
- 外している間の編集：コレクションから外した要素（Removed）への編集は、`MarkUpdated` が印 `_editedWhileRemoved` に覚え、同じインスタンスを戻すとき（`Add`・`Clear()`）は `RestoreSetAside` が、外す前が Unchanged で印があれば Updated で戻す（Added・Updated・外す前に印を付けた行はそのまま）。印は行の状態が変わると消え、Removed のまま書いた行の受け入れでも消え（組み立ての後の編集は受け入れの戻しが数える）、`BeginEdit` が写して `CancelEdit` が戻す（行の状態の写しを戻しても Removed のままのとき、取り消した編集の印を残さない）。外すと、戻した行が編集した値のまま Unchanged になり、次の保存が編集を書かない（docs の Add し直しの段落）。
  - ガード：`GeneratedRuntime/EditModelOps`（外して編集し、戻す・`Clear()` で手放す・行の編集を取り消すを、段 1・位置 F・A・B・段 4 に当てる列と、編集しない・戻さずに保存する・新しい行の対照）。mutation 実証済み（`RestoreSetAside`・`MarkUpdated` の Removed の枝・`ClearItems` の戻し・`BeginEdit` の写し・`CancelEdit` の戻しを 1 つずつ戻すと赤）。書いた行の受け入れで印を消す腕は、エンジンの手が組み立ての時点の値へ戻す編集を作れず、偽の Updated も 2 回目の保存で同じ値を書くので、赤にならない（観測できない差）。
- 除外した無制限バイナリ列がある図は、EF Core のリポジトリを生成しない構成でだけ、生成 Mapper の `LoadSavedColumns` が読み戻しの前に Entity の除外列を未取得の値へ戻す（NOT NULL の非 VO＝空配列・NULL 許容＝null・NOT NULL の VO＝`null!`）。外すと、保存した Entity を使い回した次の保存が更新ガードで止まる。
  - EF Core を生成する構成（QuickER 版と併せる構成も）では出さない。EF Core は全列を読み書きするので、戻すと次の保存が空の値で blob を黙って消す（併せる構成で blob を持つ EditModel を QuickER 版で保存すると更新ガードが断る＝docs に明記）。
- Added のまま削除の印を付けた行（`IsDiscardedNewRow`＝RowState の setter が Added から Removed へ変わったときだけ立てる）は、Entity のグラフに入れない（コレクションは `CreateEntities` の絞り込み・単一の子は `IsLeftOutOfSave`）。入れると、キーが未入力の行は `Required` で例外になり、キーのある行は存在しない行の削除になる。受け入れはその行をコレクションから外す（挿入し直さない。単一の子はナビゲーションに残る）。
- ガード：`EditModelSaveRuntimeTestsBase`（ConcurrencyFixture・7 シナリオ × インメモリ・リモート・SQL Server・EF Core の派生）、`BinaryColumnEditModelRuntimeTestsBase.AcceptSaved_NewRowWithBlobs_NextSaveKeepsStoredBlobs`（QuickER 版 SQLite とインメモリの派生）、`BinaryColumnEfCoreSqliteRuntimeTests.AcceptSaved_ThenSaveAgain_KeepsStoredBlobs`、`CodegenCaseTests` の行 `exec-accept-saved-excluded-binary-override-*`（QuickER 版だけ・インメモリだけでは出て、EF Core だけ・QuickER 版と併せる構成では出ない）、`CrudParityInMemoryRuntimeTests.EditModel_SingleChildAddedThenMarkedRemoved_IsLeftOutOfTheSave`。mutation 実証済み。

### Save フックが無制限バイナリ列を書いたとき

- Save フックが無制限バイナリ列を書いたら、保存が書いた行のうち、フックが blob を書いた行の版だけをコミットの前に読み直し、コミットの後に反映する。
  - `SaveHookSession` は After に渡す context を内側の型 `WriteNotingContext` で包み、`WriteBinaryColumnAsync` が呼ばれたら（成否に依らず）書いた行（エンティティの型とキーの組）を `BinaryColumnWrites` に控える（ファイル糖衣はインターフェイスの既定実装が包みの `WriteBinaryColumnAsync` を呼ぶので同じく控える）。
  - 読み直すかは `RowVersionCollector.WasBlobWritten` の 1 か所が決める：同じ型の書き込みのキーを `IncludeKeys.Normalize` の形で行のキーと比べ、整数と Guid のキーだけを行ごとに照らす。文字列と `byte[]` のキー（SQL Server は照合順序で比べ末尾の空白を無視し、`binary(n)` は 0x00 で詰めるので、序数の比較では書いた行を見落としうる）と、書いたキーの形が行のキーと違うときは、その型の保存した行を全部書いたとみなす（保守側＝読み直しすぎの側）。
  - blob の書き込みは UPDATE が触らない列なので、行のほかの値はエンティティのままで正しく、版だけが進む。保存の文の `OUTPUT` が返した版のままでは、同じインスタンスの次の保存が偽の競合になる。
  - 型全体で読み直すと、フックが生 SQL で変えた同じ型のほかの行の版まで取り込み、その行の次の保存が生 SQL の変更を黙って上書きする（文字列と `byte[]` のキーの表には今も残る）。行で絞っても、フックが blob と生 SQL を同じ行に書いたときは読み直しがその行の生 SQL の変更を隠す（docs の After の節の制限）。
- `ExecuteSqlAsync` では立てない。SQL はどの列でも変えられるので、版だけを読み直すと、フックが書いた列を次の保存が古い値で黙って上書きする。行の全列の読み直しは、監査ログの行の追加というよくある使い方の保存を毎回重くするので採らない。SQL で保存した行を書くと、次の保存は従来どおり競合になる（docs で、Before でプロパティに入れるよう案内）。
- 読み直す範囲を変更のない行へ広げてはいけない。自分の UPDATE で守られていない行の版を取ると、読んだ後にほかの利用者がした変更を取り込み、次の保存がそれを黙って上書きする。
- 読み直した版をコミットの前にエンティティへ書いてはいけない（コミットが失敗すると DB に無い版が残る）。
- EF Core は blob を書けない（`WriteBinaryColumnAsync` は NotSupported）ので読み直しを持たない。インメモリは元から公開後のスナップショットから版を読み直す。
- SQL Server の読み直しは `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Save フックが書いた blob の版の読み直し」、SQLite のセーブポイントは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」。
- ガード：SQL Server の 2 者比較 `BackendParitySqlServerRuntimeTests` のケース（`hook-sql-stamps-same-row`・`hook-sql-stamps-saved-parent`・`hook-without-writes-no-reread`・`hook-audit-row-no-reread`）、`SaveHookAdoSqlServerBinaryWriteRuntimeTests`（行で絞る形の Theory＝キーの型 3 つ〔int の gadgets・文字列の folios・binary の seals〕× 生 SQL を書く先〔同じ型のほかの行・ほかの型〕と対照）、`SaveHookAdoSqliteBinaryWriteRuntimeTests`。mutation 実証済み（行の絞り込みを外すと int の 2 形、文字列・`byte[]` のキーも行ごとに照らすと文字列と binary のほかの行の形が赤）。

## Include とカスケード削除のキー照合

- Include とカスケード削除の CLR 側のキー照合は `IncludeKeys.Normalize` を通す。主キーと外部キーの CLR の型は一致するとは限らない（SQLite の `INTEGER` 主キー＝long を `INT` の外部キー＝int が参照する・両端の値オブジェクトの型が違う）。箱詰めした値は `(object)1L` と `(object)1` が等しくならないため、素の値で辞書を引くとナビゲーションがエラーなしに空になり、インメモリのカスケード削除は子を消し残す。
  - 正規化は、値オブジェクトを開き、long に収まる整数を long にそろえ、`byte[]` をバイト列の 16 進文字列にする（配列は参照で比べられ、同じキーの 2 回の読み出しが一致しない）。Core 在住。
  - 正規化した値は突き合わせ専用。SQLite の `IncludeLoader` が子の IN 句へ束縛するのは元の値（`binary` のキーだけはバイト列、それ以外は従来どおり正規化した値）。16 進文字列を束縛すると列のどの値にも一致しない。
  - SQLite の `IncludeLoader` の 3 か所とインメモリの `IncludeAttacher`・`InMemoryCascade` が共有する。SQL Server は FOR JSON の相関で SQL 側が比べるので該当しない。
- SQLite の 3 か所の扱いは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「Include のローダ（IncludeLoader）」、インメモリは `src/QuickER.Runtime.InMemory/CLAUDE.md`「ストアのキー比較」。
- ガード：`TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests` の `IncludeAcrossKeyTypes_AssemblesRelations` / `CascadeDeleteAcrossKeyTypes_RemovesChildren`、`IncludeKeysTests`。mutation 実証済み。
