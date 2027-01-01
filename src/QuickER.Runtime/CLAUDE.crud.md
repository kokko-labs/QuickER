# QuickER.Runtime の詳細：書き込みと失敗の共通の契約

索引は `src/QuickER.Runtime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## BulkInsert の契約

- `BulkInsertAsync` の契約は 4 実装（SqlServer / Sqlite / EF Core / InMemory）で共通にする。
  - null 要素はスキップする（グラフ保存のリスト内 null と同じ流儀）。
  - 戻り値は実際に挿入した行数（スキップ分は数えない）。
  - 空コレクションは接続を開かず 0 を返す。
  - 冒頭で `cancellationToken.ThrowIfCancellationRequested()` を呼ぶ。
  - 各行は持っている外部キーのとおりに書き、呼び出し側のナビゲーションと外部キーを変えない（EF Core は行のナビゲーションを空にして保存し、成功・失敗とも戻す＝`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「渡したエンティティのナビゲーションを変えない」）。
  - 並べ替えない。QuickER 版は渡した順に挿入するので、自己参照の子が先だと外部キーに断られる（EF Core は依存の順に並べ、インメモリは外部キーを検査しない。docs の BulkInsert の契約が「親を先に渡す」と書く）。
- 正本は `IRepositoryCore.BulkInsertAsync` の XmlDoc。
- バッチ全体の主キー事前検証は InMemory だけの上乗せ。
- ガード：`GeneratedRuntimeParityTestsBase`（SqlServer / EF Core）、実装先の一致のシナリオ `bulk-insert-contract`・`bulk-insert-duplicate-rejects-whole-batch`・`bulk-insert-self-reference-parent-first`・`bulk-insert-navigation-without-foreign-key`・`bulk-insert-navigation-other-foreign-key`・`bulk-insert-navigation-rejected-keeps-navigations`（QuickER 版〔SQLite〕・EF Core・インメモリ）・`bulk-insert-navigation-*`。
- SQL Server の `SqlBulkCopyOptions` は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「BulkInsert のオプション」、SQLite のコマンドの使い回しは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「INSERT コマンドの使い回し」。

## rowversion による楽観排他

利用者向けの意味論は `docs/code-generation-columns.md`（.ja）の「rowversion による楽観排他」節。ここには実装の骨格と、壊すと静かに回帰する判断だけを書く。

- rowversion 列の有無がそのままポリシー（オプトインなし）。列があれば全バックエンドで版チェックが効き、無い図の生成物・挙動は不変。
- `UpdateAsync` / `SaveAsync` は省略可能引数 `ConcurrencyMode`（`Optimistic` 既定 / `ForceOverwrite`＝明示的 last-write-wins）を受ける。
- 未定義値は入口で fail-fast にする。全 12 実装（ADO / リモートクライアント / InMemory / EF Core の各 Update＋Save×2）が先頭で共有ヘルパー `ConcurrencyModes.Validated` を通し `ArgumentOutOfRangeException` を投げる。内部の 2 値分岐は「Optimistic なら版ガード・さもなくば強制」のままなので、検証がないと `(ConcurrencyMode)99` が黙って強制上書き側へ落ちる。
- 単一 `UpdateAsync` の「行なし＝false」と「版が古い＝`SaveConflictException`」は、実在確認で区別する。`insertWhenUpdateMissing` も同じ線引きにする（行なし→INSERT 切替。版違いは競合。INSERT へ倒すと主キー重複に化ける）。
- `SaveConflictException` は再試行の材料を構造化して持つ。`Reason`（`SaveConflictReason.NotFound` / `Modified` / メッセージのみのコンストラクタ経由は `Unknown`）・`EntityTypeName`・`Key`（2 ファクトリが充填。メッセージ解析を不要にする）。リモートでの復元は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「クライアントの分類」を参照。
- Save フックの After はコミット前なので旧版が見える。
- `DeleteAsync(id)` は版で守られない（利用者向けの意味論は上記 docs）。
- 同一エンティティに rowversion 列が 2 本以上ある図は生成時の診断エラーにする。版の読み書きは全経路が `FirstOrDefault` で「1 型につき 1 本」を前提にしており、SQL Server も 1 テーブル 1 本しか許さない。黙って生成すると「どちらが版か」が暗黙に決まり、DDL 適用で初めて落ちる。判定は `CSharpTypeInfo.IsRowVersion`（`[StoreGeneratedColumn]` の付与条件と同一）で、列型辞書が確定した後に検証する。
- 主キー列が rowversion の図も同じ検証で生成時エラーにする。DB 採番で INSERT / UPDATE の対象から外れるため、生成 INSERT がキー列を送らず、行の同一性が更新のたびに変わる値に乗り、インメモリ辞書のキーも壊れる。
- VO 併用時（GenerateValueObjects=true）は版プロパティが VO 型（例 `RowVerValue : ValueObjectBinaryBase`）になるため、リフレクション経由の版の読み書きは全経路で開き直す。
  - 書き戻しは `SqlValueObjectActivator.Wrap`（ADO の `OUTPUT` 戻り・`GraphSaveOperations.Settle`・InMemory の `StampRowVersion`）。
  - 読み出しは `SqlParameterValue.Unwrap`（InMemory の版比較）。
  - リモートは版の専用の読み書きを持たず、版を列の値の 1 つとして運ぶ（`RemoteEntityGraph.ReadColumnValues`・`WriteColumnValues`。型は `RemoteJson.Options` で直列化する）。
- DB 採番列は EditModel の入力必須にしない。rowversion 列は `IsRequired=false` で、Mapper の Entity へのコピーは「入力があるときだけ代入」（未入力は現在値維持）。さもないと新規行の EditModel 保存が `"{列} has no input value."` で必ず失敗する。
- 既知の制限：他方言に `rowversion` 型が無く対象外／`SqlBulkCopy` は生成値を返せず版未反映／`OUTPUT` 句はトリガーのあるテーブルで使えない（QuickER の DDL はトリガー非生成）／「行なし削除」は ADO 黙認・EF グラフ例外の既存非対称／rowversion 列は `[DbColumnMeta]` トークンなしで C# リバース対象外／生 SQL・バイナリ Stream アクセサは非対象。
- 実装先ごとの細部：QuickER 版 ADO（SQL Server のみ）は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「行バージョンの読み戻しと版の回収」、インメモリは `src/QuickER.Runtime.InMemory/CLAUDE.md`「保存単位のステージング」、EF Core は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「保存のやり直しと実行戦略」、リモートは `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」。
- ガード（実 DB）：`ConcurrencyAdoSqlServerRuntimeTests`・`ConcurrencyEfCoreSqlServerRuntimeTests`（Docker）、`ConcurrencyInMemoryRuntimeTests`・`ConcurrencyRemoteInMemoryRuntimeTests`（CI 常時。リモートはインメモリ実体を Kestrel で公開）。VO 併用は `ConcurrencyVo{AdoSqlServer,EfCoreSqlServer}RuntimeTests`（Docker）・`ConcurrencyVo{InMemory,RemoteInMemory}RuntimeTests`（CI 常時）。

## Save フック

利用者向けの意味論は `docs/code-generation-saving.md`（.ja）の「Save フック」節。

- グラフ保存（`SaveAsync` の単一 / 複数の 2 形態のみ）の各操作の前後に処理を差し込む機構。直接 Insert / Update / Delete と BulkInsert は素通り。オプションなし・常時生成で、未登録なら完全 no-op。
- 契約は Core（`ISaveHook<TEntity>`＝両メソッド既定実装付き・`SaveOperation`・`ISaveHookContext`・`ISaveHookRegistry` / `ISaveHookInvoker`）。
- DI 登録は `ISaveHook<T>`（0..N）＋各 `AddGenerated*` の `TryAddScoped<ISaveHookRegistry>`（keyed 版はファクトリで `GetService` を明示）。Repository 基底 / 具象に省略可能な第 2 引数 `ISaveHookRegistry? saveHooks = null`（手動 new は不変）。
- DI なし経路も公式サポートする。`SaveHookRegistry`（`new SaveHookRegistry().Add<T>(hook)` の連鎖でリポジトリのコンストラクタへ渡す）は、追加順に発火して DI 版と同じ意味論にする。型消去した辞書＋型付き `SaveHookInvoker<T>` でリフレクションなし。組み立てはスレッドセーフでないので、リポジトリへ渡す前に全部追加し、以後は読み取り専用にする。
- DI 経路の登録糖衣 `AddSaveHook(services, object hook)` は、インスタンスが実装する `ISaveHook<TEntity>` を全部走査して singleton 登録する（エンティティ型ごとの分岐を登録コードから消す）。1 つも実装していなければ、黙って何も登録しないのを避けるため `ArgumentException`。
- 操作の一覧は、どの実装先も `GraphSaveOperations.AskAsync`（`_06`）だけが作る。接続を開く前に、新しい行と更新する行（親が先）→ 削除する行（子が先）→ フックが後から印を付けた行の 3 回に分けて行をたどり、外部キーを埋めて Before を全部呼び、操作（`GraphSaveOperation`）を決める。書く順はその後に `Arrange` が決める（→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「書く順」）。フックの無い保存も同じ道を通る。実装先は一覧を順に書くだけで、自分ではたどらない。
  - docs が約束するフックの順は 3 つだけ：新しい行と更新する行の Before は親が先・削除する行の Before は子が先・削除の Before は後。After は書いた順。
  - Before の結果で通せなくなった保存は `GraphConsistency.CheckAfterHooks` の 1 か所が断る（→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「書く前に断る保存」）。変更の無い根の下に足した行も、ほかのフックに聞いてから書く。
  - 操作は Before に渡した時点で決まり、フックが後から `RowState` を変えても変わらない。Before が、たどり終えた変更の無い行に `MarkUpdated()` で印を付けると、その行の Before を呼んでから、その行の本来の位置の更新に加える（`AskEditedRowsAsync`。新しい印が無くなるまで繰り返す）。後から付けた削除・新規の印は次の保存へ残す。
  - 登録順で最初の `SaveHookDecision.Skip` で短絡し、その 1 件だけを一覧に入れない（RowState は据え置き）。整合はフック実装者の責任（削除は子から順なので、「root だけスキップ」は子が消え root が残る。矛盾スキップは FK 制約→例外→全ロールバック）。
  - 後始末は `GraphSaveOperations.Settle`（コミットの後）だけが行う。一覧にある行だけを Unchanged にし、残した親のコレクションから、消した子を外す。
  - 壊すと：実装先ごとにたどると、Before の回数・順・フックが直した行の扱いが実装先で割れる。行ごとに Before と書き込みを交互に行うと、書き終えた行を後の Before が直した値が、Unchanged になって失われる。
- 基底の型の登録（`ISaveHook<EntityBase>`・`ISaveHook<EntityBaseCore>`）は `SaveHookInvokers.Combine`（`_04`）が表のフックの後ろに、基底の型を近い順につなぐ。DI 版と `SaveHookRegistry` の両方が通す。表のフックが飛ばしたら基底のフックは呼ばない。外すと、登録できるのに一度も呼ばれない。
- After はコミット前で、同一トランザクションに参加する `ISaveHookContext`（`WriteBinaryColumnAsync`＋ファイル糖衣・`ExecuteSqlAsync`）を受ける。Save と blob / 監査のアトミック性を保つ。context の型は After 対象エンティティ型に束縛する。除外列なし図の WriteBinary は NotSupported。`InsertWhenUpdateMissing` は Before=Update / After=実操作 Insert。
- After が書き終えた行の値を直したら、コミットの前に、変わった列だけをもう 1 度書く（控えは共有の `WrittenRowValues`、比較は `ColumnValueComparison`。書く関数は QuickER 版 `WriteChangedColumnsAsync`・EF Core `RewriteRowAsync`・インメモリ `InMemorySaveStaging.Rewrite`）。
  - 書き直すのは UPDATE が書く列だけ（主キー・DB が値を作る列・除外した無制限バイナリ列は書き直さない）。実 DB の 2 つは、書く前に行を読み直し、フックが SQL で同じ値にした列は書かない。フックは呼び直さず、行数にも数えない。
  - 書いた行か消した行の主キーを変えていたら `SaveRefusedException`。控えは、全部の行を書いた後、最初の After の前に 1 回で取る。
  - 書いた行の除外した無制限バイナリ列に別の値が入っていたら、`SaveRefusedException` で断り、`WriteBinaryColumnAsync` を名指しする（`WrittenRowValues.ThrowIfBlobAssigned`。大きい値の写しを作らず、ダイジェストで比べる）。After がその行の列をコンテキストで書いたとき・値を手放したとき（`null` か空）・飛ばした行と消した行では断らない。EF Core 版は断らない（既知の失敗）。断らないと、入れた値が黙って失われる。ガード：`SaveHookStagesTests.Save_RefusesBlobAssignedInAfter`。
  - 行が無ければ `ForceOverwrite`・`InsertWhenUpdateMissing` でも `NotFound` の `SaveConflictException` で全体を巻き戻す。挿入し直すと、フックの削除を取り消す。
  - 版は、書く直前の行の版がこの保存の返した版と同じだったときだけ、新しい版を採る。違えば（フックの生 SQL・トリガーが行を変えた）返した版のまま残し、次の保存を競合にする。インメモリの版は公開のときに 1 つだけ進む。
  - フックの無い保存は控えを作らず、After が値を直さない保存は文を増やさない。
  - 壊すと：After が直した値が、書かれないまま Unchanged になって失われる。
- After は、どの実装先も、全部の行を書いた後に、書いた順でまとめて呼ぶ（QuickER 版とインメモリは `AfterHooks.InvokeAllAsync`・EF Core は `SaveChanges` の後）。1 行ごとに呼ぶと、後の行の場所を After が空ける保存が QuickER 版だけで通り、After の SQL が後の版つきの行を書いた保存は偽の競合になる。
  - After で同じ保存の行の場所を空ける・要る行を足す形は断られる。避け方は docs の Save フックの節の表。ガード：`SaveHookStagesTests`（断る形と、代わりの渡し方が通る形の表）・`GraphSaveOrderGridBackendTests`・`UserTriggerSqlServerGridRuntimeTests`（Docker）。
- context は、QuickER 版が `SqlSaveHookContext`（進行中の (connection, transaction) を共有）、インメモリは擬似（ステージングに積む）、リモートはサーバー側 DI で発火。
  - EF Core の細部は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「削除の振る舞いとフックの順」、インメモリは `src/QuickER.Runtime.InMemory/CLAUDE.md`「Save フックのインメモリの差分」、リモート（スキップの応答への伝搬）は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」。
- 飛ばした操作の記録と全件必須の断りは `SaveHookSession.InvokeBeforeAsync` の 1 か所だけが行う。
  - Before が `Skip` を返すと、エンティティ・操作・理由・断ったフックの型の名前を記録してから `false` を返し、実装先はその操作をしないだけで自分では記録しない。保存の戻り値 `SaveResult` は保存の終わりに `SaveHookSession.ResultOf` が記録から組む（キーは保存の後の値）。リモートのクライアントは応答の行（`RemoteSavedRow.Skipped`＝操作・理由・順）から自分のエンティティを名指して組み直し、`HookTypeName` は null。
  - 全件必須（`SaveOptions.RequireAllOperations`）は、同じ所で記録の後に `SaveOperationRejectedException` を投げる。どの実装先もフックが投げた例外と同じ失敗の道（巻き戻し・ステージングを公開しない）で保存を抜けるので、断る所を実装先ごとに置かない。
  - 全件必須の行の無い削除は、QuickER 版（`DeleteStoredRowAsync`）・インメモリ（`InMemoryCascade.Save` と公開時の検証）が NotFound の `SaveConflictException` にそろえ、EF Core は既定と同じく 0 行の文を NotFound にする。削除する行の `Added` の子孫は数えない。
  - QuickER 版は、自分の文が動かしたトリガー・`ON DELETE CASCADE` を競合と取り違えないために、競合を報告しうる行の有無（SQL Server は版も）を最初の行を書く前に読む（SQL Server は `ReadRowsAsync`・SQLite は `ReadDeletableRowsAsync`）。始めにあって、版も読んだときのままだった行は、版で守らずに書くか消し、消す行がもう無ければ、先に消えた行として通す（件数の数え方は → `src/QuickER.Runtime/CLAUDE.graph-save.md`「保存の記録と確定」）。始めに無い・版が古い・消しても残っている（トリガーが止めた）行は、今までどおり競合にする。
    - 読むのは、全件必須の保存の削除と、SQL Server の版を持つ表の Optimistic の更新と削除だけ。SQLite は最初の操作を読まない。SQL Server の読みの順とロックは → `src/QuickER.Runtime.SqlServer/CLAUDE.md`「書く前の読みとロックの順」。Before のフックより前に読まない（利用者のフックが走る間、ロックを持ち続ける）。
    - この読みと、書く順のための保存先の一意な値の読み（`ReadStoredRowsAsync`）は、どちらも `ReadByKeyAsync` を通す。1 行に 1 つの SELECT を保ち、どの行の値かは位置で決める（SQL Server は 100 行ずつ 1 往復に並べて結果の集まりの順で、SQLite は 1 つのコマンドを使い回して読む）。読み戻したキーを C# で突き合わせると、照合順序や空白の詰めで同じになるキーの行を「無い」と読む。
      - ガード：`BackendParityRuntimeTests` の `graph-rows-take-stored-unique-values-of-deleted-rows`・`graph-rows-take-stored-unique-values-of-deleted-rows-after-gone-row`、`BackendParitySqlServerRuntimeTests` の `deleted-rows-read-*`（100 行の境目・往復の数・綴りの違うキー・同じ行を指す 2 つの実体・ほかの行を止めない）。
    - Before の後にキーが変わった行は、読んだキーと違うので、始めにあった行とみなさない。
    - EF Core 版は直していない（一致のシナリオの Pending）。
  - 壊すと：実装先ごとに記録すると、同じ保存の `Skipped` の並び・中身が実装先で割れる。断る所を写すと、1 実装先だけが飛ばしたまま書き続け、全件必須の保存が部分的に残る。
  - ガード：実装先の一致のシナリオ（`BackendParityScenarios.RequireAll.cs` の `hook-require-all-*`。理由の値は値のプール `ParitySkipReasons` から引く）・乱数の列の Save フックの規則の全件必須の変種（結果の表の因子 RequireAll・Reason）・SQL Server の 2 者比較のケース `require-all-delete-row-gone-optimistic`・`require-all-delete-row-gone-force-overwrite`・`require-all-cascade-child-gone-optimistic`・`InMemoryStoreAtomicityTests`・`RemoteSaveResponseClientTests`（`Save_SkippedOperation_IsReportedAndKeepsTheRow`・`Save_MismatchedRows_IsRefused`）。
- EF Core・InMemory・マルチターゲット・UseRuntimePackages と直交する。
- ガード：実装先の一致のシナリオ（`BackendParityScenarios.SaveHook.cs` の `hook-*`、CI 常時）、SQL Server の 2 者比較（`BackendParitySqlServerRuntimeTests` の `hook-*` のケース）、`SaveHook{AdoSqlite,EfCoreSqlite,InMemory,AdoSqlServer,RemoteAdoSqlite}RuntimeTests`。
  - フックが保存の途中でグラフへ足した行は `SaveHookAddedRowsTests` が、足す時点 × 置く所 × 行の状態 × ほかのフックの答え（通す・飛ばす・例外・全件必須）× 実装先で流す（SQLite・インメモリ・リモート・EF Core の SQLite）。いま実装先で割れる組は `SaveHookAddedRowsKnownFailures`。
  - 行を直すフック：`BackendParityScenarios.HookEdits.cs` の `hook-edit-*`・`hook-before-*`・`hook-after-*`、`EditModelSaveRuntimeTestsBase` の派生（保存 → `AcceptSaved` → もう 1 度保存）、`SaveHookAdoSqlServerBinaryWriteRuntimeTests` と `BackendParitySqlServerRuntimeTests` のケース `hook-edit-sqlserver-*`（版の採り方・Docker）、`GraphSaveOperationsTests`（後から印の付いた行を 2 度書かない形と、時差・配列の列の比べ方）。文の数は `CodegenCaseTests` の行 `exec-cascade-delete-and-save-statements`。
  - 基底の型のフック：`SaveHookRuntimeTestsBase.BaseTypeHooks_FireForEveryTable`（実装先の派生）・`SaveHookInMemoryRegistrationRuntimeTests.BaseTypeHooks_FollowTheTableHooks`（登録の形）。
  - 自分の削除が動かすトリガー：`BackendParityScenarios.Triggers.cs` の `user-trigger-*`、SQL Server は `BackendParitySqlServerRuntimeTests` のトリガーの組 `touch-parent`（Docker）。
  - フックの手（時点 × 手 × 先の場所）と、続けた保存の総当たり：`GeneratedRuntime/SaveHookMoves`。
  - SQL Server のトリガーと After の SQL が保存の途中で行を書く形と、外のトランザクションの終わり方：`UserTriggerSqlServerGridRuntimeTests`（書かれる行 × 文 × 入口 × 実装先・Docker）。

## トランザクション失敗経路

- 生成 Repository のトランザクション失敗経路は、catch から共有ヘルパー `SqlTransactions.RollbackQuietlyAsync` だけを呼ぶ（Save〔単一 / 複数で共通の `SaveRootsAsync`〕・SQLite の BulkInsert / blob write・ExecuteDelete・複数の文を流す `ExecuteSqlBatchAsync` の 5 箇所）。Save の catch だけは、続けて保存が埋めた外部キーを戻す（`GraphConsistency.RestoreKeys`。例外を投げない）。コミット後処理（`versions.Apply()`・`GraphSaveOperations.Settle`）は try の外に置く。
- ヘルパーは「完了済み（`Connection is null`）なら何もしない・Rollback 自身の例外は握り潰す・常に `CancellationToken.None`」。完了済みトランザクションへの Rollback は `InvalidOperationException` になり、catch から出た例外が伝播中の元の例外を置き換えて、失敗原因が完全に消える（ビルドでも型検査でも出ない）。
- トランザクションの破棄も失敗経路の一部で、生成テンプレートはトランザクションを `using`（`await using var`・`using var`・`using (var`・`await using (var` のどの書き方も）で受けず、`try` の `finally` から `SqlTransactions.DisposeQuietlyAsync` を呼ぶ。対象は QuickER 版の Save（単一 / 複数で共通）・BulkInsert・`ExecuteSqlBatchAsync`・SQLite の blob の読み取り（自分で張ったトランザクションだけ）と書き込み・カスケードの ExecuteDelete と、EF Core 版の ExecuteDelete・`UpdateWritingOwnColumnsAsync`・`SaveTrackedGraphAsync` の 9 か所。
  - 終わっていないトランザクションの破棄は巻き戻しを流す。網が切った接続では、catch の `RollbackQuietlyAsync` が巻き戻しの失敗を握った後もトランザクションが終わらずに残り、破棄の巻き戻しが投げる（SqlClient は `SqlTransaction.Dispose` → 「接続は閉じています」の `InvalidOperationException`。EF Core の `IDbContextTransaction` も同じ所を通る）。`finally` から出た例外は伝播中の元の例外（網の `SqlException`・フックの例外）を置き換え、利用者に網の失敗が見えず `RemoteConnectivity.IsUnreachable` も偽になる。
  - 成功の経路では COMMIT が済んでいて破棄に巻き戻すものが無いので、破棄の例外を捨てても結果は変わらない（XmlDoc に書く）。
  - EF Core 版の競合の catch の中の巻き戻し（試行をやり直す前）は、`EfCoreWriteOutcome.RollbackQuietlyAsync`（`IDbContextTransaction` の `RollbackAsync` を `CancellationToken.None` で流し、失敗を握る）を通す。巻き戻しの例外が本当の失敗になると届かない判定が偽になる。静かにすれば、次の試行が切れた接続でドライバの網の例外を受け、分類器がそれを判定する。
  - 同期（`_10`）は SQL の `BEGIN` で張り、トランザクションのオブジェクトを持たないので対象外。
  - 本物のドライバで破棄の例外が元の例外を置き換えるのは、SqlClient が網の失敗に気づいてトランザクションを終わらせる前の、ドライバの中の競争の窓だけで、決定的に作れない（生成のコードは `SqlTransaction`・`SqliteTransaction` へキャストするので偽の接続でも作れない）。欠陥の形は「呼ぶ場所が `using` に戻る」と「関数が例外を握らなくなる」の 2 つなので、守りは規則と関数の行の 2 つにする。
- ガード：`SqlTransactionRollbackTests`（実 SQLite の挙動と生成コードの構造・`DisposeQuietlyAsync` が破棄で投げる偽のトランザクションの例外を外へ出さず、投げない破棄をちょうど 1 回呼ぶ）・`SourceRuleTests`（規則 `template-transaction-using`＝テンプレートのトランザクションの `using` の 4 つの書き方と `SqlTransactions` の外の `DisposeAsync` を断る・拾う綴りと拾わない綴りの自己検査つき）。mutation 実証済み（関数の catch を外すと関数の行が赤・呼ぶ場所を 4 つの書き方のどれで `using` に戻しても規則が赤）。
- 振る舞いの行：`ConnectivityAdoSqlServerStatementRuntimeTests`（H2 の行。Id は組み立てた名前 sql-client-ado-save-hook-context-hook-throw。Save フックが中継をリセットしてから投げた例外が、巻き戻しと破棄を経てもそのまま呼び出し側へ届く）・`table:DatabaseStatement`。

## 届かない失敗と結果の分からない書き込み

- 失敗が答えを得られなかったかの分類は `RemoteFailures.Classify`（Core・`_06`）の 1 つで、届かない判定 `RemoteConnectivity.IsUnreachable`・リモートの包み・直結の包み・サーバーの 503（`src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DB を使えない失敗の 503」）が同じ分類を読む。写しを作ると、判定と包みと 503 が同じ失敗に違う答えを出す。
  - DB の例外（`DbException`）は、`DbException` が続く間だけ連鎖を辿り、網の層の例外（`Win32Exception`＝`SocketException` の基底・`IOException`・ドライバの `TimeoutException`）か、番号だけで接続の失敗を報告するドライバのエラー番号（MySQL 1042・Oracle 12545 / 50000 / 12170 / 12541 / 50232。`DatabaseConnectionErrors`）を見つけたら届かない、ほかの例外で止まれば答えた失敗（制約違反・セッションの切断）とする。番号はドライバの型を参照せずリフレクションで読む（Core はドライバに依存しない。トリミングで削られると答えた失敗に倒れる＝docs の既知の割り切り）。確かめたドライバは SqlClient・Npgsql・MySql.Data・MySqlConnector・ODP.NET。
  - 呼び出し元自身の取り消し・DB が答えたエラー（制約違反など）・包みそのものは答えた失敗で、判定は偽。
- **直結の包み**：答えが失われた書き込みを DB がコミットしているかもしれない所だけを `WriteOutcomeUnknownException` に包む。SQL Server の QuickER 版（`DirectWriteOutcome`・`_04`）と、どのプロバイダの EF Core 版（`EfCoreWriteOutcome`・`_08`）。
  - 包むのは、自動コミットの文か、その呼び出し自身のトランザクションの COMMIT の、判定が真の失敗だけ。接続を開く間の失敗（何も送っていない）・COMMIT の前のトランザクションの中の失敗（巻き戻る）・外のトランザクションに加わる呼び出し（Save フックの文脈・接続が開くときに参加した `TransactionScope`。結果は外が決める）は包まない。
  - EF Core 版は、接続を開いた後に送ったと記録し（再試行の戦略の試行をまたいで保つ）、接続を対で開き閉じするので、呼び出し元が開いた接続は開いたまま残す。
  - SQLite とインメモリはプロセスの中で動き、失敗はライブラリの答えなので包まない（SQLite は SQL Server と同じ呼び口を通り、何もしない）。
  - 包みすぎると読み直しの要らない失敗で利用者に読み直しを強い、包み漏らすとコミットしたかもしれない書き込みをそのまま再試行させて 2 回書く。
- 双方向同期は包みを外して内側の失敗を報告する（`src/QuickER.Runtime.Sync/CLAUDE.md`「送信」）。
- ガード：`table:DatabaseStatement`（DB に届いた後の失敗＝ロック待ちのタイムアウト・中継のリセット・セッションの切断・トリガーの中の切断・COMMIT の切断・外のトランザクション・Save フックの文脈・利用者が開いた接続 × 5 つのドライバ）・`table:DatabaseConnectivity`（接続の段の失敗 × ドライバ × 操作）・`table:ConnectivityFailure`（組み立てた例外の判定）・`SqlTransactionRollbackTests`。

## 重複の事前チェックの NULL の規則

- 重複の事前チェックの NULL の規則は、方言の宣言を QuickER 版 Repository が共有の照合へ渡す。
  - `UniquenessChecker.CheckAsync` の `nullValuesCollide` の多重定義が本体。真なら NULL を含む組も照合する（等値の条件は、値の側の null を `IS NULL` へ補償する翻訳を通るので、同じ構成列に NULL を持つ行が見つかる）。
  - 方言の規則は `RepositoryDialectVariables.UniqueConstraintNullsCollide`（SQL Server＝true・SQLite＝false。テンプレート変数 `dialect_unique_nulls_collide`）で、方言の Repository の `CheckUniquenessAsync` が渡す。インメモリはいつも `false` を渡し、EF Core は引数の無い多重定義（NULL を含む組を外す）を使う（EF Core は SQL Server でも外す＝docs の実装先の違い）。
  - 外すと、SQL Server の UNIQUE 制約が断る 2 行目の NULL を事前チェックが見落とし、同期の `ExplainRefusalAsync` が断られた書き込みの理由を見つけられず、元の例外（2627）を投げ直して毎回止まる（Versioned＋ServerWins だけは送らずに捨てるので止まらない）。EditModel の `ValidateUniquenessAsync` も同じ照合を通る。
- ガード：`SyncSupportAdoSqlServerFixtureRuntimeTests.NullUniqueValueTakenOnServer_IsReportedOrSettled`・`ServerCheckUniqueness_ComparesNullsAsValues`、`SyncSupportRemoteAdoSqlServerFixtureRuntimeTests.NullUniqueValueTakenOnServer_IsReportedOverHttp`、`UniquenessCheckRuntimeTestsBase` の 3（期待は SQL Server の派生 `UniquenessCheckAdoSqlServerRuntimeTests` が上書きする＝条件スキップでなくサブクラスで分ける）と同じ派生の `ValidateUniqueness_SecondNull_IsReported`、`UniquenessGenerationTests.CheckUniqueness_PassesDialectNullRule`。図は SyncFixture の `sync_markers`（NULL を許す単一列と 2 列の複合の一意制約）。mutation 実証済み。
- 重複事前チェックの契約と実装は基底に 1 回だけ置く（宣言はランタイム共通の `IRemoteRepositoryCore<TEntity,TKey>`、実装は 4 つのリポジトリ基底と `HttpRemoteRepositoryCore`）。per-entity に残るのは `UniquenessConstraintSet<TEntity>` と `CollectCustomUniquenessChecks` partial フックへの橋渡しのみ。基底の実行順は「制約テーブル→カスタムフック」。

## 事前チェックと取得していない除外列

- 重複と参照の事前チェックは、行が取得していない除外した無制限バイナリ列の値を、保存先から主キーで 1 回だけ引いて補ってから比べる（`UnfetchedColumnValues.FillAsync`）。補わないと、空の値で比べて重複と参照を見落とし、NOT NULL の列では空の値を持つ別の行を重複と答える。
  - 補わない行：新しい行（空の値は入力した値）・保存先に無い行・取得していない列が制約に入っていない行。渡された実体は変えない。
  - 重複の事前チェックで補うのは、更新が除外列を書かない実装先（QuickER 版とインメモリ＝`nullValuesCollide` を渡す `UniquenessChecker.CheckAsync`）だけ。EF Core は全部の列を書くので、渡された行の値をそのまま比べる。参照の事前チェックは全部の実装先で補う。
  - 主キーの条件は、値オブジェクトなら基底の `ValueObjectBaseCore` の `==` を名指しで渡す（`InheritedEquality`）。`Expression.Equal` は基底の演算子を探さず、インメモリで参照の比較になる。名前だけで引くと、利用者が値オブジェクトに足した `==` と候補が 2 つになって例外になる。
- EditModel の一覧の検査（`EditModelUniquenessConstraint` の値）は、新しい行でない行の空の除外列を null にして比べない。値のある行は、`WithUnboundedBinary()` で読んだ値と入れ直した値を見分けられないので、どちらも比べる。
- ガード：`GeneratedRuntime/ColumnTypeRole`（手順 `uniqueness`・`references`・`editmodel-list`・`editmodel-stored-list`）・`CodegenCaseTests`（行 `exec-reference-check-unfetched-value-with-user-key-equality`）。mutation 実証済み。

## 更新できる列が無い表の UPDATE

- 更新できる列が 1 本も無い表の UPDATE は、キー列を自分自身へ代入する（`EntitySaveMetadata.Build` の `updateSetClause`）。
  - キー列と、更新から外れる列（行バージョン・計算列・除外したバイナリ列）だけの表で、代入を素のまま `string.Join` すると `UPDATE t SET WHERE …` になる。その表の `UpdateAsync`・グラフ保存の更新・同期の後勝ちの再生が必ず構文エラーになる。SQLite では主キーだけの `tags(name TEXT PRIMARY KEY)` というありふれた形。
  - 自己代入にしたのは、影響行数・版の照合（`AND [row_ver] = @original_row_version`）・`OUTPUT INSERTED` を読む全経路をそのまま使えるため（SELECT による照合へ切り替えると、影響行数を読む非版の経路が成り立たない）。
  - 実 SQL Server で確かめた前提：同じ値への主キーの更新は `ON UPDATE CASCADE` を実行しない（子の行は書き換わらず、子の rowversion も進まず、子の UPDATE トリガーも動かない。値を変える更新では子の版が進みトリガーが動くことを対照として確認）。NO ACTION の外部キーに参照された主キーでも拒否されない。その表自身の行は更新されるので、版つきの表では版が進む。
  - 既知の制限：主キーが IDENTITY の取込表は自己代入を拒否されるので更新できない（DB の自動採番は対象外）。
- UPDATE の WHERE のキーと版は、SET の列のパラメータ（`@{プロパティ名}`）と重ならない名前で束縛する（キーは `UpdateKeyParameterName`＝`@key_id`、版は `OriginalRowVersionParameterName`＝`@original_row_version`。どちらも `EntitySaveMetadata` の定数の 1 か所）。生成器が付けるプロパティ名は先頭の後ろに `_` を持たないので、この 2 つの名前とは重ならない。DELETE・SELECT・Stream はキーを `@id` のまま束縛する（SET の列のパラメータを持たない）。
  - 重なると、キーでない列のプロパティが `Id` か `OriginalRowVersion` の表の UPDATE が、SQL Server ではパラメータ名を大文字小文字を区別せずに比べるので、同じ名前の 2 回目の宣言（Msg 134）で断られる。
  - ガード：`BackendParitySqlServerRuntimeTests` のケース `key-shape-id-named-columns`（ConcurrencyFixture の `things`・`thing_parts`＝`id` と `original_row_version` の列を持つ親子）。mutation 実証済み（キーか版の名前を `@id`・`@originalRowVersion` に戻すと、このケースだけが赤）。
- ガード：`UpdateSqlWithoutAssignableColumnsTests`（両方言の文・版つきの照合と OUTPUT・列のある表は不変）、`TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests` の `UpdateOfKeyOnlyTable_ReportsWhetherTheRowExists` / `UpdateOfVersionOnlyTable_Succeeds`、SQL Server だけの `VersionOnlyTable_GuardsTheVersion`。mutation 実証済み。

## 接続を指定して行を読み書きする契約（ILocalRowStore）

- Core の公開の契約 `ILocalRowStore`（`ISqlBatchExecutor` の直後・`_04_RepositoryContractCore.scriban`）。同期のエンジンがローカルの行を、自分が開いた接続の上で、自分が始めたトランザクションの中で読み書きする口。
- 方言中立。署名は BCL の型（`DbConnection`・`DbException`・`Task`）と `EntityBaseCore` だけで、ドライバの型を名指ししない。
  - 操作は `CreateDedicatedConnection`（プールしない・開く前の接続）・`IsUniqueViolation`（一意な値が取られているか）・`FindAsync`・`ExistsAsync`・`InsertAsync`・`UpdateAsync`（行を上書きして行があったかを返す）・`DeleteAsync`。
  - 表の全部の主キーの列挙 `ListKeysAsync`（順は決めない）と、DB が返した生のキーの値をエンティティのキーの型へ変える `ConvertKey`（行の読みと同じ変換。行の有無は問わない）。
  - 除外した無制限バイナリ列の長さ `ReadBinaryLengthAsync`・読み `ReadBinaryAsync`・書き `WriteBinaryAsync`。どれも除外した無制限バイナリ列だけを受け付け（ほかのプロパティは `ArgumentException`）、内容をまとめてメモリに持たずに区切りごとに流す。書きの長さの規則は Repository の Stream アクセサと同じ（長さちょうどのバイト数を要求する）で、失敗した書き込みは列を元のまま残し、呼び出し側のトランザクションは続く。
- 実装は方言のエンジンの側に置く（今は SQLite の `SqliteLocalRowStore`・→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「ローカルの行を読み書きする口（SqliteLocalRowStore）」）。
- どの操作もトランザクションを始めも終わりもしない。呼び出し側が接続を開き、SQL の文（SQLite なら `BEGIN IMMEDIATE`）で始め、同じ接続を全操作へ渡し、自分で終える。
- 出す条件は `sync_support || runtime_package_export`（同期を生成する構成か、パッケージ用ソース＝`Runtime.g.cs`）。同期を使わない構成の生成物には出ない。
- 行の対応づけ（値オブジェクト・日時・除外した無制限バイナリ列）は同じエンジンの Repository と同じ。ここだけに別の写しを作らない。
- ガード：`CodegenConfig/Cases` の行 `exec-sync-local-row-store-on-sqlite`・`exec-sync-quoted-names-local-row-store-on-sqlite`・`exec-sync-local-row-store-value-object-key-on-sqlite`・`exec-sync-local-row-store-string-key-on-sqlite`・`exec-sync-local-row-store-without-excluded-columns-on-sqlite`。公開 API 面は `QuickER.Runtime.approved.txt`。
