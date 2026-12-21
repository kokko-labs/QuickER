# QuickER.Runtime.EntityFrameworkCore

EF Core モード（`GenerateEfCoreRepositories`）の固定ランタイムと、対応するテンプレート（`_08_EfCore.scriban`）の規則を置く。
共通規則は `src/QuickER.Runtime/CLAUDE.md`「グラフ保存」「Save フック」「rowversion による楽観排他」「無制限バイナリ列の除外」を参照する。

## EF Core モードの前提

- 既存 Entity をそのまま EF Core に乗せる `QuickErDbContext` と EF Core 版 Repository を生成する。方言は利用者の `Use*` が選ぶ。
- DI 登録の差し替え（`AddGenerated{方言}Repositories` と `AddGeneratedEfCoreRepositories`）だけで QuickER 版 Repository と交換できる。
- `GenerateEfCoreRepositories=false` のとき、生成物に EF Core への依存は一切出ない（using を含む）。
- スキーマ作成は DDL 生成の責務で、EF Core は既存スキーマへの接続専用とする（Migrations は範囲外）。
  - 列の型（`HasColumnType`）は、プロバイダの既定の対応では書けない列（PostgreSQL の `date`・`timestamp`・`time`・`timetz`・`json`・`jsonb`・`xml`・`money` とその配列、SQL Server の `money`・`smallmoney`・`datetime`・`smalldatetime`）にだけ出す。DB には何も作らず、パラメータの型を決めるためだけに使う。判定は型マッパー（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「EF Core に教える列の型」）。
- EF Core 単独のスコープ（EF Core のランタイムパッケージを含む）は、行の組み立て器を出さない。
  - 対象は `SelectMaterializer`・`MapEntity`・型ごとの読み取り・値オブジェクトの速い経路。QuickER 版 Repository のあるスコープだけに出す。
  - EF Core は自分で行を組み立て、生 SQL のエンティティ取得は列ごとの写し `SetColumnValue` で行うので使われない。生 SQL の列の解決の `SelectOrdinals` は残る。
  - ガード：`EfCoreEntitySaveMetadataTests`（パッケージの型に組み立て器のメンバーが無いこと）・`CodegenCaseTests` の行 `code-efcore-save-metadata-no-materializer-efcore-only` / `code-efcore-save-metadata-materializer-quicker-only` / `code-efcore-save-metadata-materializer-quicker-and-efcore`（インラインの生成物が EF Core 単独では出さず QuickER 版 Repository があれば出すこと）・`CodegenConfig/Cases` の行 `code-efcore-save-metadata-*`・`code-efcore-disabled-emits-no-ef-code`。

## グラフ保存の追跡

- `ChangeTracker.TrackGraph` を使わない。
  - `TrackGraph` は親への逆参照を含む全ナビゲーションを辿るため、親と一緒に読んだ子を 1 件削除すると親と兄弟まで Deleted になる。別インスタンスの同じ親を 2 つ持つグラフは追跡の衝突で失敗し、保存を頼んでいない親を書いて RowState も戻さない。
  - 登録は `EntityBaseCore.EnumerateCascadeChildren` の閉包を `Entry(...).State` で 1 件ずつ行う（QuickER 版の `EntityGraphSaver` と同じ走査）。`Entry(...).State` はナビゲーションの先を追跡せず、追跡外の親は SaveChanges の変更検出でも拾われないことを実 DB で確認済み。
  - 削除の根の子孫は、`cascadeDelete` のとき `cascadeSave` に依らず削除対象とする（ADO と同じ）。
  - 歩き（`TrackNode`・`TrackDeletedNode`）が辿る子は、登録の前のグラフの子（`NavigationSnapshot.ChildrenOf`＝保存の前に写した各エンティティの子の配列）で、生きたコレクションを辿らない。登録の fix-up は、外部キーだけで同じ保存の別の親を指す子をその親のコレクションへ足し、同じ親を 2 本の外部キーで指す子をもう 1 本のコレクションへ足すので、生きたコレクションを辿ると子に 2 回届いてフックが 2 回鳴り、外部キーの循環では歩きが終わらない。登録の後で読む・訪ねた集合で止めるだけでは、同じインスタンスに 2 本目の道で届いたときに fix-up の後の一覧を読む。
  - ガード：`GeneratedRuntime/Parity`（形の印 `ContactOtherParent`・`ContactSameParentTwice`・`ReferrerHeld`・`EmployeeOtherParent`・`EmployeeSameParentTwice` を次元表が必須の組として数える）。
- 新しい行（Added）は、歩きで記録だけを取り（`TrackNode`。エントリは取るが状態は付けない＝Detached のまま）、Before のフックの後に `TrackedOperation.RegisterInsert` が Added にする。フックの無い保存は、外部キーを埋めた（`FillAll`）直後にまとめて登録する。Before が false を返した新しい行は登録しない（追跡に入らないので書かれない）。ほかの操作（更新・削除・変更なし）は歩きで登録する。
  - 理由：Before のフックが新しい行のキーを決める保存で、キーが未設定（既定値）の同じ型の新しい行が 2 つ以上あると、フックより前に Added で登録した時点で EF Core の追跡がキーの重複で `InvalidOperationException` を出す（QuickER 版・インメモリは通る）。
  - フックの順（記録の順）・飛ばし・例外・外部キーを親の今のキーで埋める順（`consistency.Fill` → Before → 登録）は変えない。登録の順だけが変わり、fix-up の差は `NavigationSnapshot` が戻す。
  - 飛ばした新しい行を Unchanged で登録しない：キーが未設定の飛ばした行が 2 つあると、登録でぶつかる。追跡に入らない行は、親のコレクションに残っても変更検出が足さない（親の登録の時点の写しに含まれる）。
- ガード：`BackendParityRuntimeTests` の `graph-include-*`・`graph-delete-root-without-cascade-save-attached`、`BackendParitySqlServerRuntimeTests` の `include-child-delete-keeps-parent-and-siblings`。新しい行の登録の順は `BackendParityRuntimeTests` の `n2-hook-assigned-keys-*`（新しい行の数・型・置き場所・保存の経路の軸＝`BackendParityScenarios.HookAssignedKeys.cs`）・`n2-hook-skipped-new-rows-*`（フックが飛ばすキーの未設定の新しい行が同じ型に 2 つ）・`h3-edit-then-skip-insert`・`graph-remove-children-one-skipped-by-hook`。mutation 実証済み。

## Include の木の外のナビゲーションを戻す

- Include のある取得（`Query().Include(...)`・`IncludeGraph`・名前付きクエリの Include）は、読んだグラフの各行の Include の木の外のナビゲーションを初期状態へ戻す（`MarkIncludedGraphUnchanged` → `ClearNavigationsOutside`。参照は null、コレクションは空）。Include の無い取得は `MarkUnchanged` だけ。
  - 理由：追跡しないクエリでも EF Core は同じ結果の中の行どうしを自分でつなぐ（読んだ親の子の一覧に子が入り、読んだ子の親参照が埋まる）。QuickER 版・インメモリはつながないので、戻さないと同じクエリの答えが実装先で割れ、リモートでは IgnoreCycles が循環を `[null]` で書く。
  - 親のインスタンスを行ごとに共有するかは揃えない（実装先で違う・docs に書いた）。
- 持ち越し（きっかけ待ち）：この振る舞いを EF Core 版の SQL Server・PostgreSQL・MySQL・Oracle の実 DB で流すテストは無い（機能 × 実装先の行列の `NamedQueryInclude` の空き）。SQLite の EF Core 版は実装先どうしの一致が流す。
- ガード：実装先の一致のシナリオ `named-query-include-parent-list`・`named-query-include-single-parent-and-children`・`named-query-include-children-and-self-reference`・`named-query-include-role-named-parents`（出力に読んだ親の子の一覧の数 `back=0` と、読んだ子の親参照 `up=none` を含む）・`GeneratedRuntime/Parity`。mutation 実証済み（戻しを外すと 4 シナリオとも赤）。

## 渡したエンティティのナビゲーションを変えない

- EF Core は追跡したエンティティの参照とコレクションを書き換える（fix-up）。削除したエントリを外すときに単一の子のナビゲーションを null にし、別の親に持った子を消す親のコレクションへ足す。
- そのためグラフ保存は、追跡する前にカスケードの閉包の全ナビゲーション（両方向）を `NavigationSnapshot` に写し、試行の初め・成功の後（`RemoveDeletedChildren` の前）・失敗の後に戻す。
  - 試行の初めに戻さないと、実行戦略のやり直しが前の試行の fix-up で足された行を子としてたどり、消す親の下なら消す。
- 既知の制限：保存の途中で Save フックが変えたナビゲーションも戻る（fix-up とフックの変更を見分けられない。QuickER 版では残る）。docs の EF Core モードの「保存」に明記。
- 削除した子を残った親のカスケードのコレクションから外す共通規則は `src/QuickER.Runtime/CLAUDE.md`「削除した子の外れ方」を参照する（EF Core は `EntityGraphSaver.AcceptChanges` から呼ぶ）。
- ガード：`BackendParityRuntimeTests` の `graph-remove-child-through-root`・`graph-remove-children-one-skipped-by-hook`・`graph-remove-root-with-children`、`BackendParitySqlServerRuntimeTests.DeletedSingleChild_StaysOnItsNavigation`。mutation 実証済み。
- 一括挿入（`BulkInsertAsync`）は、追跡する前にバッチの行だけのナビゲーションを写して空にし（`NavigationSnapshot.TakeRows`＋`Clear`。参照は null・コレクションは同じインスタンスを空にする）、保存の後に成功・失敗とも戻す。
  - 空にしないと、EF Core が同じバッチの行どうしのナビゲーションで外部キーを上書きして保存し（ナビゲーションが勝つ）、呼び出し側の外部キーも書き換える。戻さないと、登録の fix-up が親のコレクションへ子を足したまま残る。
  - 単独の `InsertAsync` は 1 行だけを追跡するので fix-up の相手がいない（触らない）。
  - ガード：`BackendParityRuntimeTests` の `bulk-insert-self-reference-parent-first`（戻さないと親のコレクションに子が残る）・`bulk-insert-navigation-without-foreign-key`・`bulk-insert-navigation-other-foreign-key`（空にしないと外部キーが上書きされる）・`bulk-insert-navigation-rejected-keeps-navigations`（失敗の後に戻す）・`BackendParityRuntimeTests`（`bulk-insert-navigation-*` ほか）。mutation 実証済み。

## 削除の振る舞いとフックの順

- 生成する `DbContext` は、`ON DELETE CASCADE` 以外の削除の振る舞いを `ClientNoAction` にする。
  - `NoAction` / `SetNull` だと EF Core は追跡中の子の外部キーを null にし、任意の NO ACTION では DB が断るはずの削除を UPDATE で通すため。
  - ガード：`BackendParityRuntimeTests` の `h5-*`・`contact-owner-delete-dependent-modified`・`contact-backup-delete-dependent-modified`・`contact-fallback-delete-dependent-modified`。
- Save フックの文脈は `EfCoreSaveHookContext`（バイナリの書き込みは NotSupported・`ExecuteSql` は対応）。再試行する実行戦略では Before / After が試行の回数だけ走る。
- Before が false を返した行は、Entry の元の値を今の値にそろえてから Unchanged にする（新しい行は登録の前なので登録しないだけ＝上の「グラフ保存の追跡」）。
  - 素の Unchanged は書き換えを元の値へ戻し、飛ばした削除・挿入を変更検出が UPDATE にする（挿入は NotFound）。Detached にすると、EF Core が飛ばした子を親のコレクションから外す。
  - ガード：`BackendParityRuntimeTests` の `h3-edit-then-skip-{update,delete,insert}`（EfCore・RemoteEfCoreOnly）・`graph-remove-children-one-skipped-by-hook`。mutation 実証済み。
- EF Core の削除フックは子孫から順に走り、Added の子孫にも走る。`TrackDeletedNode` が後順で記録し、Added の子孫はエントリを持たないフックだけの記録とする（QuickER 版の DELETE が 0 行で走らせるのと同じ）。

## 書く順への対応

書く順の規則本体（`GraphSaveOrder`）は `src/QuickER.Runtime/CLAUDE.md`「書く順」を参照する。
EF Core で 3 段に従うのは記録の順（＝フックの順）だけで、文の順は 1 回の SaveChanges の中で EF Core が決める。次の 3 つで補う（削除する行の値を代替キーで取る行だけは、3 段目を 2 つめの SaveChanges に分ける＝「変わった代替キーを自分で書く」）。

- 外部キーの保存先の値を読む（`AdoptStoredForeignKeysAsync`）。
  - 削除を含む保存は、試行ごとに SaveChanges の直前・同じトランザクションの中で、Modified のエントリの外部キー（`entry.Metadata.GetForeignKeys()` から一般に求める。自己参照・複数の外部キーを含む）の保存先の値を射影 1 クエリ（除外 blob は読まない）で読み、`OriginalValue` へ入れる。
  - コンテキストの外で組み立てたエンティティは元の値が今の値なので、EF Core は付け替えを知らず元の親を先に消すため。実行戦略のやり直しは変更追跡を空にして登録し直すので、読むのは試行ごと。
  - 削除と更新を両方含む保存は、フックが無くても明示のトランザクションの経路を通る。
- 更新する行が手放す一意な値を読む（`AdoptReleasedUniqueValuesAsync`）。
  - 主キー・代替キーの列を含まない一意の索引（`ReleasableUniqueIndexes`）を持つ表の行を更新し、その表のほかの行も書く保存（`UpdatesUniqueValues`）は、試行ごとに SaveChanges の直前・同じトランザクションの中で（代替キーを書いた後）、更新する行のその索引の列の保存先の値を読む。保存先の値を今の値が持たず、同じ保存のほかの行（更新・挿入）の今の値が持つなら、手放す行のその索引の列の `OriginalValue` へ保存先の値を入れる。EF Core は一意の索引の元の値で手放す文を取る文より先に流すので、グラフの順に依らず手放しが先に走る。
  - 連鎖（値を取って別の値を手放す行）はどの段も入れ、EF Core の並べ替えが段の順に流す。互いの値を取り合う循環（2 行の入れ替え）は入れない（入れると EF Core が書く前に循環の例外で断る。入れなければ DB が最初の更新で断り、ほかの実装先と同じ）。NULL を含む値は手放しに数えない。
  - 2 つめの文脈（削除する行の値を取る行）に分けず、1 回の SaveChanges の並べ替えで解く。2 つめの文脈に回すと、連鎖の後ろの段どうしを EF Core がキーの順に並べて断られるため。記録の順（＝フックの順）は `GraphSaveOrder` が手放す行を先に並べたもので、ほかの実装先と同じ（`src/QuickER.Runtime/CLAUDE.md`「書く順」）。SaveChanges の文の順は EF Core が一意の索引の元の値から決めるので、記録の順に依らない。
  - ガード：`GeneratedRuntime/Parity`（乱数の列の手 `TakeReleasedName`＝形の印 `TakesReleasedName` を次元表が必須の組として数える）・`BackendParityRuntimeTests` の `graph-updated-rows-take-unique-values-released-in-chain-against-keys`（連鎖の 2 段目が手放す行よりキーの小さい行で取る形。乱数の列ではまれ）。
- 一意制約ごとの `HasIndex(…).IsUnique()`。Fluent が出す。EF Core はモデルの一意インデックスを見て、一意な値を手放す削除を、その値を取る更新・挿入より先に流す（無いと、削除する行が子を持つときなどに更新が先に走り、一意制約に断られる）。DB には何も作らない（スキーマは DDL 生成が作り、Migrations / EnsureCreated を使わない前提）。
  - 名前（`HasDatabaseName`）は付けない（文の並べ方に名前は関係しない）。構成列は制約の列の並び。構成列を引き当てられない制約は出さない
  - NULL の値どうしは並べ方に影響しない（EF Core は NULL を同じ値とみなさない）。2 行の一意な値の入れ替えは DB が断る（EF Core の循環の例外にはならない）
  - ガード：`CodegenCaseTests` の行 `model-efcore-unique-constraints-one-unique-index-each` / `model-efcore-unique-constraints-one-unique-index-each-vo`（生成した DbContext のモデルで、一意制約ごとの一意の索引・複合の列の並び・制約の無い表に索引が無い・値オブジェクトの列）・実装先の一致のシナリオ `graph-updated-row-takes-unique-value-of-deleted-row-with-children-updated-first` / `-removed-first`・`GraphSaveEfCoreSqlServerRuntimeTests`・`GraphSaveSqliteFileRuntimeTestsBase.NullUniqueValues_DoNotOrderTheSave`

ガード：`GraphSaveEfCoreSqlServerRuntimeTests`（子を持つ形の J3）、`BackendParityRuntimeTests` の `graph-save-*-keeps-order`・`graph-updated-row-takes-unique-value-of-deleted-row-with-children-*`・`graph-new-row-referenced-by-another-root-*`・`graph-save-new-row-without-shared-value-keeps-order`、`BackendParityRuntimeTests` の `ef-retry-move-order-and-delete-old-customer`、`BackendParitySqlServerRuntimeTests` の `move-stale-note-and-delete-old-gadget`。mutation 実証済み。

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
  - 残る経路（守りなし・設計判断）：消えた行の分類（`ResolveConcurrencyFailureAsync`）は、挿入へ切り替えるかを今の状態（`entry.State == Modified`）で決める。消えた行は試行ごとに `WriteOwnColumnsAsync` がほかのどの文よりも先に保存先を読んで見つけ、`KeepStoredUnboundedBinaries` はその試行の自分で書く行を全部書いた後に走るので、見つけた時点の状態は Modified で、insertWhenUpdateMissing なら挿入へ切り替わる。届かないのは、前の試行の `KeepStoredUnboundedBinaries` が Unchanged へ落とした行（リモートの要求の中の、代替キーと除外した列だけを変えた行）を、ほかの行の理由でやり直した次の試行の前にほかの書き手が消した形だけで、そのとき insertWhenUpdateMissing でも NotFound になる（QuickER 版は挿入する）。
    - テストで作れない理由：やり直しはロールバックで保存先をその試行の始めに戻すので、前の試行で在った行は、試行と試行の間にほかの書き手が書かない限り次の試行でも在る。決まった形のケースにも乱数の保存にも、その間に割り込む口が無い。
    - 直すなら：切り替えの条件を、今の状態でなく保存が更新として登録した操作（`TrackedOperation.Operation == SaveOperation.Update`）で決める（自分で書く行の選び方と同じ規則）。赤になる入力を作れず mutation で守れないので、今は直さない。
    - 根拠の範囲：`own-write-alternate-key-and-excluded-blob-*`（gone × insertWhenUpdateMissing のグラフ保存と child-gone のやり直しを、リモートの EF Core のサーバーを含めて）を実 SQL Server で流して、QuickER 版と同じ値になる。試行と試行の間の他者の削除は、どのテストも作らない。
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

- EF Core は、書ける列（キーでなく `AfterSaveBehavior` が `Save` の列。リモートの要求の中では除外した無制限バイナリ列も除く＝`SaveChangesWritesColumn`）を持たない Modified のエントリに `UPDATE` を送らない。キーだけの表・キーと版だけの表・代替キーと版だけの表が当たる。
- そうした行も `WriteOwnColumnsAsync` が書く（`WritesOwnColumns`＝代替キーがあるか書ける列が無い）。変わった代替キーが無ければ主キーを自分自身へ代入する（QuickER 版の `SET k = k` と同じ。版のある表では版が進む）。
  - 保存先の行が無い・Optimistic で版が古い・文が 0 行のときは、`OwnWriteMissedException` で知らせ、呼び出し側は `SaveChanges` の `DbUpdateConcurrencyException` と同じに扱う（ロールバック → 試行の記録を戻す → 分類。`UpdateAsync` は false か競合、グラフ保存は NotFound・挿入への切り替え・競合・ForceOverwrite の採用）。`DbUpdateConcurrencyException` を自分で作るには EF Core の内部 API（`IUpdateEntry`）が要るので、専用の例外にした。
  - 読み直した版は試行の記録に「エンティティへ渡す」印つきで積み、コミットの後（`AcceptAllChanges` の前）にエンティティへ書く（`SaveChanges` が書く行の版は `AcceptAllChanges` が渡す）。
  - 自分で書いた行はグラフ保存の戻り値に数える（`SaveChanges` は数えない）。
- 書かないと、消えた行の `UpdateAsync` が `true` を返し、古い版を見逃し、グラフ保存が NotFound も挿入への切り替えもせず、代替キーを書いた版がエンティティへ届かず次の保存が偽の競合になる。
- ガード：`BackendParitySqlServerRuntimeTests` の `own-write-*`（tags・stamps・markers × fresh／stale／gone × UpdateAsync／グラフ保存／insertWhenUpdateMissing のグラフ保存。リモートの EF Core のサーバーでも流す）。mutation 実証済み（書ける列の無い行を自分で書かないと stamps・markers の 13 ケースだけが、版をエンティティへ渡さないと、版を持つ tags・stamps の行を書く 8 ケース〔fresh の 3 経路と gone の insertWhenUpdateMissing〕だけが赤）。
- 削除の後に書くガード：`BackendParityRuntimeTests` の `graph-updated-row-takes-alternate-key-of-deleted-row`・`-with-new-dependent`（後から書くと新しい子の挿入が先に走る）・`ef-retry-updated-row-takes-alternate-key-of-deleted-row`（実行戦略の試行の組み直し）、`BackendParitySqlServerRuntimeTests` の `alternate-key-taken-from-deleted-kit-*`（部品を持つ kit の削除・2 つめの文脈の 0 行の競合の Optimistic と ForceOverwrite）。mutation 実証済み。

## 保存のやり直しと実行戦略

- グラフ保存とカスケードの `ExecuteDeleteAsync` は `Database.CreateExecutionStrategy().ExecuteAsync` の中で動く。再試行する実行戦略（`EnableRetryOnFailure`）は、戦略の外で開いたトランザクションを拒否するため。
  - グラフ保存は試行ごとに `ChangeTracker.Clear()` してから登録し直し、Save フックのセッションも作り直す。帰結としてフックは試行の回数だけ走る（docs の EF Core 節と Save フック節に制限として明記）。
  - 失敗した試行は、読み込み時の版をエンティティへ戻してから例外を流す。
- 並行性トークンを持たない entry の 0 行は「行なし」とする（`GetDatabaseValuesAsync` で読み直さない。ADO が版の無い表で実在確認しないのと同じ）。単一 `UpdateAsync` は false、グラフ保存は NotFound または `insertWhenUpdateMissing` の INSERT 切替。
- 競合の分類は `DbUpdateConcurrencyException` を `GetDatabaseValuesAsync` で行い、同じ契約（`SaveConflictException`）へ変換する。`ForceOverwrite` は `OriginalValues.SetValues(stored)` で再試行する。やり直しは `MaxConcurrencyAttempts`（10）回で打ち切り、`SaveConflictException`（Unknown）にする。

### やり直しの数え方

- 1 行も当たらなかった文の分類（行が消えたか・版が進んだか）は `IsRowGoneAsync` 1 つで、`UpdateAsync` とグラフ保存（`ResolveConcurrencyFailureAsync`）が共有する。
- 上限は「同じエントリが保存先の値を取り込んでも当たらなかった回数」で数え、判定は分類の後に置く。EF Core は失敗した文を 1 つずつ報告するので、保存全体の回数で数えると、解決の要る行が 10 行以上ある保存が必ず失敗し、最後の試行で行が消えていても NotFound でなく Unknown になる。

### トランザクションと採番値

- フックありの経路は、試行ごとに新しいトランザクションで `SaveChanges` を流し、当たらなかったらロールバックしてから分類して流し直す。1 つのトランザクションの中でやり直すと EF Core の自動セーブポイントに頼ることになり、SQL Server の MARS や `AutoSavepointsEnabled=false` では流れ済みの文が二重になる。
- フックありの経路は `SaveChangesAsync(acceptAllChangesOnSuccess: false)` で流し、採番値（版・計算列）はコミットの後の `AcceptAllChanges` でエンティティへ書く。EF Core は `acceptAllChangesOnSuccess=false` の間、採番値をエンティティへ書かないことを実 SQL Server で確認済み。
  - After は読んだ版を見て、After の例外・コミットの失敗・やり直しのどれでも DB に無い版が残らず、同一インスタンスの再保存が偽競合にならない。

ガード：`BackendParitySqlServerRuntimeTests` の `force-overwrite-10-rows*`・`attempt-limit-then-row-gone-*`・`mars-*-then-missing`、`BackendParityRuntimeTests` の `insert-when-missing-10-rows*`・`deleted-then-missing-without-savepoints`（SQLite で自動セーブポイントを切る）・`ef-retry-*`・`contact-backup-delete-retried-commit`（`ParityBackendOptions.RetryEfCoreFirstCommit`＝再試行する実行戦略と、DbContext ごとに最初のコミットを一時的な失敗にする設定）・`ignored-write-*`（SQLite の `RAISE(IGNORE)` トリガー）、`ConcurrencyEfCoreSqlServerRuntimeTests`（上限のテスト〔UPDATE を必ず 0 行にするインターセプター〕と「SaveAsync: After は旧版を見る・例外でロールバックしても幻の版が残らない」）。mutation 実証済み。
実行戦略そのもの（再試行する実行戦略 `EnableRetryOnFailure` の構成）を実 DB で守るのは、SQLite の `BackendParityRuntimeTests` の `ef-retry-*`・`contact-backup-delete-retried-commit` だけ。`ConcurrencyEfCoreSqlServerRuntimeTests`（SQL Server）は実行戦略を構成せず、競合の解決のやり直しの数え方を守る。

## カスケードの ExecuteDeleteAsync

- 条件に合う根のキーを先に読み（`DeleteByRootKeysAsync`。試行のトランザクションの中で読む）、そのキーで子孫から根まで消す。
  - 子孫を消した後で根の条件を評価し直すと、ナビゲーションを読む条件（`o => o.OrderLines.Any()`）で子孫だけが消えて根が残る。
  - キーは 500 件ずつ、パラメータの OR（偏りの無い木）で送る。1 つの `Contains` にすると、EF Core 10 は既定で 1 つずつのパラメータへ展開して SQL Server の 2,100 の上限を超え、設定や版によっては OPENJSON（互換性レベル 130 以上）を使う。
- 循環するカスケードは、トランザクションを開く前にメタデータだけで断る（`ThrowIfCascadeIsCyclic`。走査の途中の判定は安全網として残す）。
- ガード：`BackendParityRuntimeTests` の `execute-delete-cascade-navigation-predicate`・`execute-delete-cyclic-cascade`・`ef-retry-execute-delete-cascade`、`CrudParityEfCoreSqliteExecuteDeleteRuntimeTests`（循環を断る前に DELETE が 0 本・根 1,200 件）、`BackendParitySqlServerRuntimeTests` の「根がパラメータの上限より多くても、互換性レベル 120 の DB でも動く」（根 2,500 件）。mutation 実証済み。

## 値オブジェクトの列と式の翻訳

- 行バージョンの列が値オブジェクト型のときも、EF Core は反射代入を通らず、Fluent の `.IsRowVersion().HasConversion(...)` の併記のまま動く。
- 値オブジェクトの列にも Fluent の `HasMaxLength` / `HasPrecision` を出す。検証は VO の `Create` が行うが、列のストア型は EF Core がパラメータと `.Value` の CAST に使うため。出さないと既定の `nvarchar(max)`・`decimal(18,2)` になる。
- `.Value` の翻訳（`ValueObjectValueMemberTranslator`）は、列自身のストア型へ CAST する。ガード：`QueryFixtureEfCoreValueCastTests`（SQL Server プロバイダの `ToQueryString`）。mutation 実証済み。
  - SQLite だけは CAST せず、同じ列を生の値の型の対応で読み直す（`rereadsColumnWithoutCast`）。SQLite の CAST は式に型名の親和性（decimal は TEXT・日時は NUMERIC）を与えるので、CAST すると整数で保存した 10 と `10m` を違う文字列として比べるなど、素の列の同じ比較と答えが割れる。ガード：`GeneratedRuntime/TranslatorParityBindings`（EF Core の値オブジェクトのフィクスチャ `TranslatorParityEfCoreVoFixture` の行。列の形 value-object-value）。mutation 実証済み（読み直しを外すと SQLite の値オブジェクトの `.Value` の 22 行が赤、SQL Server でも読み直すと date の値オブジェクトの 2 行が赤）。

### Unicode でない文字列の列

- Fluent に `IsUnicode(false)` を出す。
  - 判定の正本は正規型の種類（`AnsiString` / `AnsiFixedString`）で、`CanonicalTypeTokenAttacher` が `CSharpTypeInfo.IsNonUnicodeString` を立てる。方言の型表記は読み直さず、型カタログが解析できない列は false。
  - 出す位置は `HasMaxLength` の直後で、値オブジェクトの列にも出す。出さないと EF Core は nvarchar の列と見なし、パラメータと定数を Unicode で送るので、SQL Server は列を変換してから比べる。
  - 対象は SQL Server・Oracle（SQLite の varchar も立つが効果は無い）。MySQL・PostgreSQL の文字列は Unicode の種類なので出ない。
  - 図の方言で決まるので、可搬の図は文字列を Unicode にそろえる運用（docs）。
- ガード：`CodegenCaseTests` の行 `model-efcore-non-unicode-*`（生成した DbContext のモデルの `IsUnicode`）・`code-efcore-non-unicode-follows-max-length*`（Fluent の鎖で `HasMaxLength` の次に `IsUnicode(false)`）、`GeneratedFixtureEfCoreNonUnicodeTests`（生成物のままの DbContext の `ToQueryString` で、varchar の列の比較と LIKE が varchar／`N` なし）。mutation 実証済み。

### SQL Server のクエリのパラメータの型

- EF Core はパラメータに比べる相手の列の型（`HasPrecision`・`IsUnicode(false)`、decimal と比べる整数の列は CAST の既定の decimal の型＝生成の DbContext では SQL Server で `decimal(38,19)`。下の「SQL Server と Oracle の既定の decimal の型」）を付け、SqlClient は値をその型へ変換してから送る。列に入らない値は丸められる（`1.234`→`1.23`）か `ArgumentException` になり、ASCII の外の文字は `?` になって、C# と違う行を返す（`ExecuteDeleteAsync` は違う行を消す）。
- 公開の `SqlServerQueryParameterInterceptor`（`DbCommandInterceptor`・`Instance`）が、SqlClient の接続（型の名前で判定。派生を含む）の、出どころが LinqQuery・ExecuteDelete・ExecuteUpdate のコマンドの各パラメータを見て、値が入らないものだけ型を外す。
  - decimal で `Precision > 0`：末尾の 0 を除いた小数の桁がスケールを、整数部の桁が精度−スケールを超えたら Precision / Scale を 0 にする（SqlClient が値から決める）。
  - Currency（EF Core が money・smallmoney の列と比べるパラメータに付ける DbType。両方とも Currency で、SqlDbType が Money / SmallMoney＝実測）：値が型の範囲か小数 4 桁の外なら Decimal・精度 0 にして値を decimal にする（decimal は型の優先順位で money より上なので、サーバーが列の側を変換する）。money と smallmoney の区別は、SqlClient を参照しないので SqlParameter のプロパティ SqlDbType を反射の名前で読む（`IsSmallMoney`）。
  - AnsiString / AnsiStringFixedLength：値に ASCII の外の文字があれば String・Size 0 にする。
  - DateTime（生成の DbContext が `HasColumnType("datetime")`／`("smalldatetime")` を教えた列と比べるパラメータ。どちらも DbType は DateTime で、SqlDbType が DateTime／SmallDateTime＝実測。区別は `SqlDbTypeName` が反射の名前で読む）：列が持てない値（`FitsDateTime`・`FitsSmallDateTime`）だけ DateTime2・Scale 7 にする。datetime は値を `BetweenDateTimeReadBacks` で置き直し、smalldatetime は値のまま（規則と理由は QuickER 版＝`src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」の datetime・smalldatetime の項）。
    - 掛けるのは LinqQuery と ExecuteDelete のコマンドだけ。EF Core 10 は ExecuteDelete も ExecuteUpdate と同じ出どころ（`BulkUpdate`）で渡す（実測）ので、本文が先頭の空行と `--` の行（`TagWith` のタグ）を飛ばして DELETE で始まるかで見分ける（`IsDeleteCommand`）。
    - UPDATE の本文には掛けない：SET の値と WHERE の値を見分けられず、SET の値の型・値を変えると、置き直した値を書くか、サーバーの変換（smalldatetime の 29.999 秒を切り下げ・datetime の範囲の外を .997 にする）で保存して、SaveChanges と違う値になる。生成の Repository は ExecuteUpdate を外へ出さない（内部で使う ExecuteUpdate はキーの条件と SET だけで、キーは読み戻した値なので入る）。利用者が `QuickErDbContext` へ自分で書く ExecuteUpdate の WHERE は列の型で丸まる（docs の既知の割り切り）。
    - 外すと、列の型を教えた datetime・smalldatetime の列と比べる値を SqlClient が丸め（`smalldatetime == 03:04:10` が 03:04 の行に当たる）、範囲の外の値は `SqlTypeException`／`OverflowException` になる。教えなかった頃（datetime2 で送る）は、互換レベル 130 以上で読み戻した値との等値が外れていた。
  - 値の並びを 1 本の JSON のパラメータで送るコマンド（`EF.Parameter(list)` か構成の `UseParameterizedCollectionMode(Parameter)`。EF Core 10 は `[列] IN (SELECT [v].[value] FROM OPENJSON(@名前) WITH ([value] 列の型 '$') AS [v])` を書き、パラメータは nvarchar(4000) の JSON の文字列）は、OPENJSON が要素を列の型へ変換する（丸める・切り詰める・断る）。インターセプターは JSON の要素ごとに 1 つのパラメータと同じ判定（`Fits`）を通し、入らない要素（decimal・money・smallmoney・datetime・smalldatetime）と型の長さより長い文字列を、並びを含まれるかだけで読む（名前の `OPENJSON(@名前` の出現が全部 IN の副問い合わせ＝`Contains`・その否定）ときだけ JSON から外す（`RetypeJsonList`・`EqualsNoValue`・`OpenJsonList.MembershipOnly`）。並びの値を読む形（`Any`・`All` の EXISTS・NOT EXISTS、`Count`、`Max`・`Min`、WHERE の付いた IN、同じ並びを IN とほかの句で読む形）で入らない要素があれば、クエリと ExecuteDelete のコマンドは句と要素を名指しした `InvalidOperationException` で断り、UPDATE のコマンドは EF Core の送るままにする（SET と WHERE を文で分けられない）。datetime・smalldatetime の列の並びの要素で入るものは、EF Core が Local・Utc の値に書く時差（`+09:00`・`Z`）を外した時刻へ書き直す（`WithoutOffset`。OPENJSON は時差つきの文字列を datetime・smalldatetime へ変換できず、C# は時刻だけを比べる）。Unicode でない列の並びが ASCII の外の文字を持つときだけ、WITH の型を同じ長さの Unicode の型（`nvarchar(n)`・`nchar(n)`。長さが 4000 を超える型は `nvarchar(max)`＝nvarchar・nchar の上限）へ書き直す。時差の腕と Unicode の腕は値を変えないので、並びの読み方に依らず掛ける。時差は文字として切り離して時刻を書かれたまま読む（`TryClockTime`。`DateTimeOffset` で読むと時差の無い値を機械の時間帯で読み、UTC より進んだ機械で暦の最初の時間の要素を外せない）。
    - null を含む並びは、EF Core が null を外した並びを WITH の無い OPENJSON（nvarchar から列の型への暗黙の変換）で送るので、インターセプターは列の型を読めず要素を変えない。`Query()` の条件は実行器が先に null を外す（下の「SQL Server の 1 本のパラメータで送る並びの null」）。
    - 外した要素は列の型のどの値とも等しくないので C# でもどの行とも等しくなく、IN・NOT IN の答えは変わらない（全部外れた並びは IN が偽・NOT IN が真）。WITH の型と索引は変えず、互換レベルにも依らない（WITH を datetime2 へ書き直すと、互換レベル 130 以上で読み戻す値の .003 が列の .00333 と等しくならない）。
    - 外すのは IN・NOT IN で読む並びだけで、UPDATE のコマンドの WHERE の IN にも掛ける。並びの値を読む形は要素を外すと EXISTS・COUNT・MAX の答えが変わり、型が要素の値を持てないので断る（`Any(v => v > x.Amount)` の 1.234 を外すと、C# が真の行が消える）。2 つの OPENJSON が違う型で読む同じパラメータは変えない。JSON として読めない値と、型が読まない種類の要素（decimal の型の文字列など）は変えない。
    - 1 つのパラメータに長さの腕は要らない：EF Core は列より長い値を長さ 8000（varchar の上限）で送るので、SqlClient が切り詰めない（行 `varchar-longer-than-column-is-sent-whole`）。
    - 外すと、datetime の列と比べる .0031 が .003 の行に当たり、decimal(38,19) に入らない 1e20 で OPENJSON が桁あふれで断り、varchar(20) の列と比べる 21 文字の文字列が切り詰められて 20 文字の行に当たる。
  - 判定は QuickER 版の `QueryValueFits`（`src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」）と同じ規則。1 つのパラメータと JSON の要素は同じ `Fits`（型の種類は `ComparedKind`）を通す。パッケージが別なので `FitsDecimal`・`FitsMoney`・`TryExactDecimal`・`FitsDateTime`・`FitsSmallDateTime`・`BetweenDateTimeReadBacks` は写しで持つ（片方だけ変えない）。
  - date・整数・浮動小数点の DbType は入れない。生成の DbContext は SQL Server の date に列の型を教えないので DateTime は datetime2 で送られ、整数の列と比べる long・double・decimal はそれぞれ bigint・float・decimal で束縛される（実測）。real の列と比べる double は、EF Core が列を `CAST(… AS float)` で広げて float のパラメータで比べる（総当たりの実測。QuickER 版の `QueryValueFits` の整数の列 × float・double と real の列の 2 つの枝は、列の型で束縛する QuickER 版だけに要るもので、EF Core 版はもとから C# と同じ答え）。赤にできない枝を持たない。
- 入る値は EF Core が付けた型のまま（SQL・計画・索引の使われ方を変えない）。入らない値だけ、サーバーが列の側を変換する（QuickER 版と同じ割り切り）。
- SaveChanges のコマンドは変えない。保存される値は同じだが、精度を超える値の INSERT の例外が ArgumentException から SqlException（Arithmetic overflow）に変わる（実測）。書き込みの意味は変えない。
- 登録は `AddGeneratedEfCoreRepositories` が `configureDbContext` の後に `SqliteBusyTimeoutInterceptor` と並べて `AddInterceptors` で足す。DbContext を自分で組む利用者は `Instance` を足す（docs）。
  - `QuickErDbContext.OnConfiguring` で足さない：OnConfiguring でオプションを変えると EF Core の本物のプールが断る（値オブジェクトありの生成コードと同じ制約が全部の図に広がる）。
- 定数は直せない。EF Core はラムダの中の定数を SQL のリテラルへ書き、非 Unicode の列と比べる文字列の定数に `N` を付けない（手書きの LINQ の定数は docs の既知の割り切り）。簡易 DSL の文字列のリテラルは、発行器がメソッド冒頭の局所変数へ持ち上げてパラメータにする（`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「文字列のリテラルの持ち上げ」）。
- ガード：`SqlServerQueryParameterInterceptorTests`（DB を使わない行の表：入る値は型のまま・入らない値だけ外す・IN の要素ごと・LIKE のパターン・ExecuteDelete・SaveChanges は変えない・SQL Server でない接続は触らない。JSON の並びの行 `json-*`＝IN でない形の断り `json-decimal-any-greater-beyond-scale-is-refused` ほか `json-*-refused`・UPDATE は送るまま `json-execute-update-decimal-any-beyond-scale-is-kept`・暦の端 `json-datetime-calendar-first-unspecified-leaves-empty-list` ほか・長い型 `json-varchar4001-non-ascii-is-read-as-nvarchar-max` ほか。datetime・smalldatetime の行 `datetime-*`・`smalldatetime-*`・`execute-delete-datetime-condition-is-moved`・`execute-delete-tagged-smalldatetime-condition-is-bound-by-value`・`execute-update-datetime-values-are-left-alone`＝SQL Server のプロバイダで実際に LINQ を流してコマンドを止めるので、ExecuteDelete の本文と TagWith の行は EF Core が実際に作ったもの）・`SqliteBusyTimeoutInterceptorTests.GeneratedRegistration_AddsInterceptorAfterConfigure`（生成の DI の登録）・`Dsl/SqlServer`（因子 ValueFit の水準 beyond-scale・beyond-range・beyond-charset と単位 sqlserver-ansi・網羅の単位 coverage-sqlserver-money。列で型付けしたパラメータ・広い型トークン・IN・LIKE を実 SQL Server で C# と比べる）・`table:TranslatorParityPredicates`（EF Core の派生 `TranslatorParityEfCoreSqlServerRuntimeTests`）・`QueryConditionCSharpEmitterTests`。mutation 実証済み（判定を外して何もしないと、総当たりの EF Core の失敗が 90 件・述語の表の変数の 7 行が赤、常に型を外すと単体の表の 5 行が赤。QuickER 版は 0 件。money の分岐を外すと EF Core のスケールの外・範囲の外の 16 件、範囲の判定だけを外すと範囲の外の 8 件が赤。datetime・smalldatetime の枝を外すと述語の表の EF Core の 7 行と総当たりの EF Core の失敗のキー 24 件、smalldatetime の判定だけを外すと述語の表の EF Core の `small-*` の 8 行、DELETE の見分けを外すと単体の表の ExecuteDelete の 2 行、見分けずに ExecuteUpdate 全体へ掛けると ExecuteUpdate の 1 行が赤）

### PostgreSQL のクエリのパラメータの型

- EF Core は `date` の列と比べる `DateTime` のパラメータに列の型（`HasColumnType("date")`＝PostgreSQL のマッパーが教える列の型）を付け、Npgsql は時刻を落として送る。`x.Day < 正午` はその日の行を落とし、`x.Day == 正午` はその日の行に一致する（C# と違う行を返し、`ExecuteDeleteAsync` は違う行を消す）。
- 公開の `PostgreSqlQueryParameterInterceptor`（`DbCommandInterceptor`・`Instance`）が、Npgsql の接続（型の名前 `Npgsql.NpgsqlConnection` で判定。派生を含む。Npgsql を参照しない）の、出どころが LinqQuery・ExecuteDelete・ExecuteUpdate のコマンドの各パラメータを見て、DbType が Date で値が時刻つきの `DateTime` のものだけ、`ResetDbType()` の後に DbType を DateTime2（timestamp without time zone）にする。
  - `ResetDbType()` が要る：EF Core はパラメータにプロバイダの型の名前（date）を刻み、Npgsql はそれを DbType より優先する。DbType だけを変えても効かない（実測）。
  - 判定は QuickER 版の `QueryValueFits` の date の枝（`src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」）と同じ規則。0 時ちょうどの値は列の型のまま（SQL・索引の使われ方を変えない）。
  - 小数・文字列の枝は持たない：PostgreSQL の EF Core 版は numeric（精度なし）と text で送り、桁・文字が落ちない（区切り D3 の実 DB の総当たりで測った）。
  - IN のリスト（`date[]`）：EF Core はリストを 1 つの配列のパラメータで送り、型を `date[]` にする（DbType は Object なので、要素の型は Npgsql の `DataTypeName` を名前で読む＝`DataTypeNameOf`）。時刻つきの `DateTime` の要素を含むリストだけ、`ResetDbType()` の後に要素の Kind を外した配列（null を含めば `DateTime?[]`）へ入れ直す。Npgsql は値から timestamp の配列を選び（`DataTypeName` が `timestamp without time zone[]`）、PostgreSQL は列を timestamp と比べる。経路は単一の値と同じ 3 つ（SET にリストは来ず、`date[]` の列への SET も代入の変換で日付になる）。
- Kind の枝：Npgsql は Kind=Utc の `DateTime` を timestamp without time zone として送らず `ArgumentException` で断る（C# は 2 つの `DateTime` を tick で比べ Kind を見ない）。timestamp で送る値は、同じ tick の `DateTimeKind.Unspecified` にして送る（`WithoutKind`。Local も同じ）。
  - date の枝が timestamp へ送り直す値（単一の値・リスト）は、経路に依らず Kind を外す（送り直さなければ date のまま。Npgsql は Utc の値も date で送るので、0 時ちょうどの Utc の値は変えない）。
  - EF Core が timestamp と型を付けた値（DbType が DateTime2 の単一の値と、`DataTypeName` が `timestamp without time zone[]` のリストで Kind が Unspecified でない要素を含むもの）は、LinqQuery と、文が DELETE で始まる ExecuteDelete のコマンド（見分け方は `SqlServerQueryParameterInterceptor.IsDeleteCommand` を共有。TagWith のコメントの行を飛ばす）でだけ Kind を外す。ExecuteUpdate の値は SET と WHERE を見分けられないので変えず、timestamp の列へ書く Utc の値は Npgsql の規則のまま断られる（docs の既知の割り切り。WHERE の Utc の値も断られる）。
  - timestamptz（DbType が DateTime・`timestamp with time zone[]`）は Utc の値だけを受けるので触れない。
  - 定数・行に依らないメソッド呼び出しの値は EF Core が SQL のリテラルで書き、Npgsql が Utc の値から timestamp のリテラルを作れずに断る。パラメータでないので直せない（docs の EF Core モードの PostgreSQL の列型の項：変数で渡す）。
- `time` の枝：生成の DbContext は PostgreSQL の `time` の列に列の型 `time` を教える（範囲の外の値の書き込みを DB に断らせるため。教えないと interval で送られ、PostgreSQL が日の部分を黙って落として保存する＝`src/QuickER.Provider.PostgreSql/CLAUDE.md`「型マッパー」）。すると範囲の外の値との比較も `time` で送られて 22008 で断られるので、出どころが **LinqQuery のコマンドだけ**、DbType が Time で値が 0〜24:00:00 の外の `TimeSpan` のパラメータと、範囲の外の `TimeSpan` の要素を含む列挙のパラメータ（IN のリスト）を `ResetDbType()` する。Npgsql は値から interval を選び、PostgreSQL は列を interval と比べて C# と同じ答えになる。範囲の中の値は `time` のまま。
  - ExecuteDelete・ExecuteUpdate のコマンドには掛けない：EF Core 10 は ExecuteDelete のコマンドも出どころ `ExecuteUpdate`（`BulkUpdate` と同じ値）で報告し（実測）、ExecuteUpdate の SET の値を interval で送ると PostgreSQL の代入が日の部分を黙って落とす。だから、カスケードなしの `ExecuteDeleteAsync` と `ExecuteUpdate` の条件の範囲の外の値は 22008 で断られる（docs の既知の割り切り）。カスケードありの `ExecuteDeleteAsync` はキーを LinqQuery で読むので C# と同じ答え。
  - 値オブジェクトの列の IN のリストも同じ判定で外れる（総当たりの PostgreSQL の値オブジェクトの単位が範囲の外の値を含むリストを作る）。
- SaveChanges のコマンドは変えない（`date` の列へ書く値は日付として保存され、`time` の列の範囲の外の値は断られ、`timestamp` の列へ書く Utc の値は断られる）。
- 登録は `AddGeneratedEfCoreRepositories` が `SqliteBusyTimeoutInterceptor`・`SqlServerQueryParameterInterceptor` と並べて足す。DbContext を自分で組む利用者は `Instance` を足す（docs）。
- ガード：`table:TranslatorParityPredicates`（EF Core の PostgreSQL の派生 `TranslatorParityEfCorePostgreSqlRuntimeTests`・行 `time-out-of-day-*`）・`GeneratedRuntime/TranslatorParityBindings`（EF Core の PostgreSQL の派生の束縛の行＝述語の表から移した行 `date-*-time-of-day`・Kind・値の数・経路の水準と、分岐の軸の台帳の ha1・ha2 の指摘のセル `ha1-date-less-utc-time-of-day`・`ha2-date-in-list-time-of-day` の証拠 `utc-date-parameter-sent-without-kind`・`date-list-sent-as-timestamp-array`）・`table:PostgreSqlQueryParameters`（DB を使わない行の表＝どのコマンドのどのパラメータを直し、どれを直さないか。Kind の行 `date-utc-*`・`timestamp-*`・`timestamptz-*` とリストの行 `date-in-list-*`・`timestamp-in-list-*`・`date-in-nullable-list-with-null-keeps-null`）・`PostgreSqlDialectTypeRealDbTests`（書き込みの範囲の手順の ExecuteUpdate の経路＝生成と同じインターセプターを付けて流す）・`Dsl/PostgreSql`（time の列と範囲の外の値・その値オブジェクトのリスト）・`SqliteBusyTimeoutInterceptorTests.GeneratedRegistration_AddsInterceptorAfterConfigure`（生成の DI の登録）。mutation 実証済み（登録を外すと表の 2 行が赤。time の枝を外すと行の表 4 件・述語の表の負の値の 4 行・総当たりが赤、枝を ExecuteUpdate の出どころへも掛けると行の表 2 件と実 DB の段の ExecuteUpdate の経路が赤、IN のリストの枝を外すと行の表 1 件・述語の表 `time-out-of-day-not-in-only`・総当たりが赤）

### SQL Server と Oracle の既定の decimal の型

- 生成の `QuickErDbContext` は `ConfigureConventions` をオーバーライドし、SQL Server と Oracle の接続（`Database.ProviderName` が `Microsoft.EntityFrameworkCore.SqlServer` か `Oracle.EntityFrameworkCore`。プロバイダのパッケージを参照しないので名前で判定する）のときだけ `DefaultTypeMapping<decimal>().HasPrecision(38, 19)` を置く。続けて利用者の拡張点 `ConfigureConventionsPartial` を呼ぶ（`OnModelCreatingPartial` と同じ形）。
- 理由：C# は decimal と比べる整数を decimal へ広げ（`x.Id > 1.5m`）、EF Core は型を取る列の無い変換を既定の decimal の型の CAST で書く。EF Core の既定の `decimal(18,2)` は整数部 16 桁なので、`bigint` の列に整数部が 16 桁を超える行が 1 行でもあると、比べる値・経路（名前付きクエリ・手書きの変数と定数・IN・演算・並び替え・射影・ExecuteDelete）に依らず Arithmetic overflow の SqlException（Oracle は `CAST(id AS DECIMAL(18, 2))` の ORA-01438）になる。どの行の CAST を評価するかは実行計画で決まるので、主キーの seek で通ることもある。パラメータの型でなく列の CAST が原因なので、`SqlServerQueryParameterInterceptor` では直らない。
- `decimal(38,19)` の根拠：整数部 19 桁に `long` の範囲がすべて入り、スケール 19 で C# の decimal の小数の桁（最大 28）の大半が入る。整数部を 19 桁より減らすと bigint が桁あふれし、スケールを増やすと long が入らない。それより桁の多い比べる値（スケール 20 桁以上・整数部 20 桁以上）は、パラメータの型（既定の `decimal(38,19)`）に入らないので `SqlServerQueryParameterInterceptor` が値の型で送り、SQL Server は正しく比べる（実測。インターセプターを足さずに DbContext を組むと SqlClient が丸める＝docs の「自分で組むならインターセプターを足す」の範囲）。
- 効くのは型を取る列の無い式（CAST の型・列と比べないパラメータ）だけ。精度を指定した列・指定しない列（`money` など）のプロパティの型は変わらず（`decimal(18,2)` の既定の列も含め、実測）、列と比べるパラメータは今までどおり列の型を取る。射影・計算の中の同じ変換（`x.Qty / 3m`）も `decimal(38,19)` になり、結果の小数の桁が増える（C# に近づく。CHANGELOG の Changed）。
- ほかのプロバイダには置かない：PostgreSQL（Npgsql の既定の decimal は精度なしの numeric）と MySQL は bigint の端の値でも桁あふれしない（区切り D3 の実 DB の述語の表と総当たりで測った）。生成コードは方言に依らず同じで実行時に判定するので、可搬の図の出力が方言ごとに割れない。
- Oracle の比べる値の桁：Oracle は SqlClient のような値の変換をせず、`NUMBER(38,19)` を超える比べる値も C# と同じ答えになる（実測。インターセプターは要らない）。
- 整数の列と decimal の列の比較（列どうし）は直らない：EF Core は CAST の型を相手の列の型から推論し（`CAST([i32] AS decimal(10,2))`）、既定の型を使わない。int の列でも相手の整数部の桁を超える行で桁あふれする（docs の既知の割り切り。QuickER 版は CAST せずに比べる）。直すには型を固定した CAST の関数（`HasDbFunction(...).HasTranslation` で型の対応付けを持つ `SqlUnaryExpression`）と、整数→decimal の `Convert` をその関数へ書き換える `IQueryExpressionInterceptor` が要る（試作で列どうしも一致したが、公開 API 面が増えるので採っていない）。
- ガード：`table:TranslatorParityPredicates`（big_parent の行 `bigint-column-*`・`in-decimal-list-bigint-column`＝シード `WideBigParents` は long の上限と下限・整数部 17 桁と 16 桁の行を持つ。EF Core の派生 `TranslatorParityEfCoreSqlServerRuntimeTests`・`TranslatorParityEfCoreOracleRuntimeTests`。列どうしの行 `int-column-greater-decimal-column`・`int-column-equals-decimal-column` は EF Core の `Known` に docs を出典にして宣言）・`Dsl/SqlServer`・`Dsl/Oracle`（bigint の列と decimal の型トークンのパラメータの原子＝4 本目の乱数の列の `Y{i}` と網羅の単位の `KY{i}`）・`table:TranslatorParityPredicates`（行 `bigint-column-*`・`in-decimal-list-bigint-column`・EF Core の `Known` の `int-column-*-decimal-column`。SQL Server と Oracle の EF Core の派生）。Oracle の条件は、プロバイダの名前を外すと Oracle の派生の 6 行が赤（mutation 実証済み）。mutation 実証済み（既定の精度の設定を外す・SQL Server の判定を常に偽にする、のどちらも総当たりの EF Core の失敗 10 件と述語の表の 5 行が赤。判定を常に真にする壊し方は、SQLite の decimal の対応付けが精度を見ないので答えが変わらず、赤にできない）

### SQLite の整数と decimal の等値

- EF Core の SQLite プロバイダは decimal を TEXT で持ち、整数の式を decimal へ広げた等値を文字列の比較で書く（`CAST("qty" AS TEXT) = '10.0'`。decimal の値は `0.0###…` の形で送り、整数の列は `'10'` になる）。整数の値は一致せず、`==` は 0 行・`!=` は全行・IN は整数の値の要素を落とす（変数・定数・int の列も同じ）。順序比較（`ef_compare` で数として比べる）・小数の値・decimal の列・整数の列と decimal の列の比較は正しい（実測）。
- 実行器の `ApplyPredicates`（`Query()` のすべての条件が通る 1 か所＝名前付きクエリ・手書きの LINQ・件数・`ExecuteDeleteAsync`）が、SQLite の接続（`Database.ProviderName` が `Microsoft.EntityFrameworkCore.Sqlite`）のときだけ、条件を `SqliteIntegralDecimalEquality.Rewrite` に通してから `Where` へ渡す。
  - 「sbyte・byte・short・ushort・int・uint・long（と null 許容）を decimal へ広げた `Convert`」と「ラムダの引数を読まない式」の `==` を `Matches(v) && (long?)x == KeyOf(v)` に、`!=` をその否定に、`Contains`（インスタンス・静的のどちらも、値の型が `IEnumerable`。C# 14 は式の木の中の配列の `Contains` を `MemoryExtensions.Contains(ReadOnlySpan<T>, T, null)` に結び付けるので、第 1 引数の `op_Implicit` を剥がした元の配列を値にする。既定でない比較器を渡した呼び出しは書き換えない）を `KeysOf(values).Contains((long?)x)` に書き換える。ulong は long に入らないので書き換えない。
  - `Matches`・`KeyOf`・`KeysOf` は値だけを見る（null は null・long の範囲の整数の値はその整数・それ以外はどの行にも一致しない）ので、EF Core はクライアントで評価してパラメータにする。書き換えた条件は null を含めて C# の条件と同じ意味（`!=` の NULL の行は EF Core の C# の null の意味論が補う）。
  - 順序比較と decimal の列の比較は書き換えない（今の翻訳が正しいので変えない）。小数との等値は書き換え、`Matches` が偽になってどの行にも一致しない（C# と同じ）。
  - `Contains` を書き換えるのは、EF Core が自分で IN にする受け手（`IsTranslatedAsIn`＝静的な `Enumerable.Contains`・`MemoryExtensions.Contains` と、配列か `ICollection<decimal>`・`ICollection<decimal?>` のインスタンスの `Contains`）だけ。ほかの受け手（自前の `Contains` を持つ利用者の型）は、その `Contains` が答えるので値を並べると意味が変わる。書き換えずに EF Core に断らせる。ガード：`table:TranslatorParityPredicates`（行 `user-decimal-tolerance-contains-int-column`。基底の `CommonRefusalsOnly` が断ることを表明する）。mutation 実証済み（判定を常に真にすると許容差の行が赤）。
  - 置き換えに使う整数の側は `Visit` してから組む（整数の側の中の同じ形の等値＝条件式の条件も書き換える）。外すと外側だけを書き換え、中の等値を文字列で比べる。ガード：`table:TranslatorParityPredicates`（行 `int-conditional-with-decimal-equality-equals-decimal`・`decimal-list-contains-int-conditional-with-decimal-equality`）。mutation 実証済み（`Visit` を外すと 2 行が赤）。
  - 値の並びは `KeysOf` へ `IEnumerable` への明示の `Convert` を通して渡す（値型のコレクション＝`ImmutableArray<decimal?>` は `Expression.Call` が自分でボックス化しない）。外すと値型のコレクションの `Contains` が書き換えの組み立てで `ArgumentException` になる（3 回目の効果測定の HA3。Npgsql の書き換えも同じく `Convert` を通す）。ガード：`GeneratedRuntime/TranslatorParityBindings`（値の形 `immutable-array`＝整数の列と整数の値の decimal の `ImmutableArray` の IN）。
- 型は internal（公開 API 面を変えない）。式の木から呼ぶ補助のメソッドも private で、EF Core のクライアントの評価は呼べる（実測）。パッケージ用ソースは `System.Collections` を using しないので、非総称の `IEnumerable` は完全修飾で書く。
- ほかのプロバイダには掛けない（ユーザーの決定）。書き換えた形は C# と同じ意味なので掛けても答えは変わらないが、PostgreSQL・MySQL・Oracle の EF Core は整数と decimal の等値をそのまま正しく翻訳する（区切り D3 の実 DB の述語の表と総当たりで測った）ので、SQL を変える理由が無い。
- 届かないもの：利用者が DbContext を直接使う LINQ（Repository の `Query()` を通らない）。
- SQLite の QuickER 版は decimal を TEXT のパラメータで送り、SQLite の型の親和性で REAL として比べるので、整数の列と極端な decimal（long の上限の decimal・小数 23 桁の 1 の近傍）の比較が C# と割れる（実測。docs に約束の無い領域で、この節の書き換えとは別の実装）。EF Core 版はこの書き換えで C# と同じになる。
- ガード：`GeneratedRuntime/TranslatorParityBindings`（述語の表から移した行 `int-column-*-decimal-integral-*`・`bigint-column-equals-decimal-integral-variable`）・`table:TranslatorParityPredicates`（EF Core の SQLite の派生 `TranslatorParityEfCoreSqliteRuntimeTests`＝SQL Server 方言で生成した `TranslatorParityEfCoreFixture` を `UseSqlite` で流す。行 `in-decimal-list-int-column`・`in-decimal-array-int-column`・`in-decimal-list-bigint-column`。`time-scaled-less-finer` は SQLite のプロバイダが TimeSpan の大小を翻訳できない事実として派生の `Known` に宣言）・`Dsl/SqliteMySql`（bigint の列と decimal の型トークンのパラメータの整数の値のプール）。mutation 実証済み（書き換えを外すと表の 6 行と総当たりの EF Core〔SQLite〕の 2 件が赤、IN の書き換えだけを外すと表の IN の 2 行が赤、配列の `op_Implicit` を剥がさないと表の配列の行が赤。判定を常に真にする壊し方は SQL Server でも答えが変わらず、赤にできない）
- 書き換えの共有の部品（ラムダの引数を読まない式の判定 `IsRowFree`・`Contains` の値と項目の取り出し `ContainsOperands`・`ParameterFinder`）は internal の `PredicateExpressionParts` に置き、下の Npgsql の書き換えと共有する（写しを作らない）。
  - `IsRowFree` が数えるのは、走査する式の外のラムダの引数（行）だけ。走査する式の中のラムダが自分で宣言した引数（`prices.Select(p => p).ToList()` の `p`）は数えない（`ParameterFinder` が入れ子のラムダの引数を覚えて外す）。数えると、ラムダを含む行に依らない値の式が書き換えから漏れ、SQLite は文字列で比べてどの行にも当たらず、PostgreSQL は null を含む値オブジェクトの IN で `NullReferenceException` になる。中のラムダが行を読む値（`p => p + x.Id`）は行に依るので書き換えない。
  - ガード：`GeneratedRuntime/TranslatorParityBindings`（EF Core の SQLite の派生の束縛の行の値の形 `lambda`・分岐の軸の台帳の ha4 の指摘のセル `ha4-int-in-decimal-lambda-list` の証拠 `row-free-lambda-rewritten`）・`CodegenCaseTests` の行 `exec-efcore-sqlite-integral-decimal-rewrite-values-with-own-lambda`・`exec-efcore-npgsql-value-object-list-nulls-rewrite-values-with-own-lambda`（生成物の 2 つの書き換えへ、中のラムダの引数だけを読む値と行を読む値を通し、書き換えたかと書き換えた述語の答えを見る。DB を使わない）・`table:TranslatorParityPredicates`（`TranslatorParityEfCoreSqliteRuntimeTests`・行 `in-decimal-list-*-column`・`in-decimal-array-int-column`）。

### PostgreSQL の値オブジェクトの IN の null

- Npgsql は `list.Contains(x.Code)` を 1 つの配列のパラメータ（`= ANY(@p)`）で送り、要素ごとに値オブジェクトの値変換を当てる。生成の変換は null を受けないので、値に null を含む IN が `NullReferenceException` になる（スタックは `ValueConverter.SanitizeConverter` → `NpgsqlArrayTypeMapping.CreateParameter`）。値オブジェクトでない列は通る。
- 実行器の `ApplyPredicates` が、PostgreSQL の接続（`Database.ProviderName` が `Npgsql.EntityFrameworkCore.PostgreSQL`）のときだけ、条件を `NpgsqlValueObjectListNulls.Rewrite` に通してから `Where` へ渡す（SQLite の書き換えと同じ 1 か所）。
  - 項目が値オブジェクトで、値がラムダの引数を読まない `Contains` を、`WithoutNulls(values).Contains(x) || (HasNull(values) && x == null)` に書き換える。書き換えの核は SQL Server の書き換え（下の節）と共有の `ListNullsRewrite` で、方言の側は「どの `Contains` を書き換えるか」の規則だけを持つ（PostgreSQL は項目が値オブジェクト）。`WithoutNulls`・`HasNull` は値だけを見るので EF Core がクライアントで評価してパラメータにし、書き換えた条件は C# の IN の意味（null を含むリストは NULL の行に一致する）と同じ。
  - 値オブジェクトかは、型がインターフェイス `IValueObjectCore` を名前で持つかで決める。値オブジェクトを生成しない構成ではこの型が無く、名指しするとコンパイルできない（CS0246）。
- 型は internal（公開 API 面を変えない）。
- 値変換の provider の型を null 許容にする案は採らない：全部の値オブジェクトの列（主キー・外部キーを含む）の EF Core のモデルが全方言で変わる。null を既定値へ写す案は、配列の要素が 0 などになって意味が変わる。
- 届かないもの：利用者が DbContext を直接使う LINQ（docs）。
- ガード：`Dsl/PostgreSql`（値オブジェクトの単位の IN の形 in-with-null・in-all-null を、int16・int32・int64・decimal・datetime・guid の列で実 PostgreSQL の EF Core 版と C# で比べる）・`CodegenCaseTests` の行 `exec-efcore-npgsql-value-object-list-nulls-rewrite-values-with-own-lambda`（ラムダを含む値の式）。mutation 実証済み（書き換えを止めると総当たりの 64 件が赤）

### SQL Server の 1 本のパラメータで送る並びの null

- EF Core は `EF.Parameter(list).Contains(x.Col)` の並びが null を含むと、null を外した並びを WITH の無い `OPENJSON(@名前)` で送り、`OR [列] IS NULL` を足す。WITH が無いので SQL Server は要素を nvarchar から列の型へ暗黙に変換して比べ、列が持てない要素は丸められて別の行に当たるか変換で失敗する（decimal(10,2) の列と 1.005）。インターセプター（上の「SQL Server のクエリのパラメータの型」）は列の型を読めないので直せない。
- 実行器の `ApplyPredicates` が、SQL Server の接続（`Database.ProviderName` が `Microsoft.EntityFrameworkCore.SqlServer`）のときだけ、条件を `SqlServerParameterListNulls.Rewrite` に通す。規則は「受け手が `EF.Parameter` の並び」だけ（`PredicateExpressionParts.IsEfParameter`）で、核は PostgreSQL と共有の `ListNullsRewrite`。書き換えた条件は `EF.Parameter(WithoutNulls(values)).Contains(x) || (HasNull(values) && x == null)` で、null の無い並びを EF Core は WITH の型つきの OPENJSON で送り、インターセプターが入らない要素を外す。
  - 受け手が `EF.Parameter` でない並びは書き換えない：EF Core は要素ごとのパラメータで送り、インターセプターが値の型で束縛する。
  - `EF.Parameter` は包み直す（`PredicateExpressionParts.SendAsParameter`）：EF Core は `EF.Parameter` が `Contains` の受け手そのもののときだけ 1 本のパラメータとして訳す。外すと要素ごとのパラメータになり、包まずに `WithoutNulls(EF.Parameter(…))` にすると翻訳できない。
- 届かないもの：`QuickErDbContext` へ直接書く LINQ と `ExecuteUpdate` の `WHERE`（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の既知の割り切り）。生成の Repository は `ExecuteUpdate` を外へ出さない。
- 型は internal（公開 API 面を変えない）。
- ガード：`GeneratedRuntime/TranslatorParityBindings`（値の側の形 json-collection-null。必ず含む行 `m6-json-decimal-in-json-list-with-null-beyond-precision` ほか）・`SqlServerQueryParameterInterceptorTests`（行 `json-money-not-in-with-null-on-dbcontext-left-unchanged`・`json-datetime-in-with-null-on-dbcontext-left-unchanged`＝直接の入口では要素を変えない）

### カルチャの比べ方の文字列のメソッドを断る

- 実行器の `ApplyPredicates`（`Query()` のすべての条件が通る 1 か所＝名前付きクエリ・手書きの LINQ・件数・`ExecuteDeleteAsync`・Include のある取得）が、プロバイダに依らず、書き換えの前に条件を `CultureStringComparisonRefusal.Check` に通す。
  - string の型のメソッド（インスタンスと静的の `Equals`・`Contains`・`StartsWith`・`EndsWith`・`IndexOf`・`string.Compare`。判定はメソッドの名前でなく、宣言する型が string で `StringComparison` の引数を持つか）の比べ方の引数が行に依らず（`PredicateExpressionParts.IsRowFree`）、カルチャの値（`CurrentCulture`・`CurrentCultureIgnoreCase`・`InvariantCulture`・`InvariantCultureIgnoreCase`）なら、メソッドと比べ方を名指しした `InvalidOperationException` で断る。定数はそのまま読み、捕捉した変数などはコンパイルして評価する。
  - 例外の型は EF Core 版の中でそろえる：SQL Server・SQLite・PostgreSQL・Oracle のプロバイダは同じ式を自分で `InvalidOperationException`（could not be translated）で断る。QuickER 版の翻訳器は `NotSupportedException` のまま。
  - 外すと、MySQL のプロバイダがカルチャの `Equals` を列の照合順序の比較として黙って訳し、ソフトハイフン・合成済みと分解した文字でカルチャの答え（C#・インメモリ）と違う行を返す（ほかの 4 方言の断りはプロバイダの版で変わりうる）。
  - `Ordinal`・`OrdinalIgnoreCase` は断らない（プロバイダの翻訳のまま）。
- 届かないもの：並び替えのキーの中のカルチャの比べ方（`Check` を通らない・Pending）、`QuickErDbContext` へ直接書く LINQ と `ExecuteUpdate` の `WHERE`（生成の実行器を通らない。docs/code-generation-queries.md「Letter case, whitespace, and date parts」）。
- 型は internal（公開 API 面を変えない）。型の名前は固定の名簿 `GeneratedFixedTypeNames.Runtime` に載せる（`GeneratedTypeNameDriftTests`）。
- ガード：`table:TranslatorParityPredicates`（行 `string-equals-*-culture-*`・`string-match-*-culture-*`・`string-match-contains-current-culture-captured-comparison`。EF Core 版の基底の `CommonKnown` が 5 方言とも断りの文で照らし、列どうしの序数の行 `string-equals-ordinal-column` は MySQL を除く 4 方言の派生の `Known`）。mutation 実証済み（EF Core の SQLite の派生で、`Check` を外すと断りの行が赤、`Equals` だけに絞るとほかのメソッドの行が赤、カルチャの値を 1 つ外すとその値の行が赤、序数を足すと序数の行が赤、定数だけを読むと捕捉した変数の行が赤）

### 値オブジェクトの文字列一致の LIKE

- `ValueObjectStringMethodTranslator` は、受け手が型の対応付けを持たない（値オブジェクトのパラメータ・定数。`term.Contains(c.Name)`）ときは、TSelf の引数（列）の対応付けを当てる。素の string の対応付けでは値オブジェクトを送れないため。
- パターン・エスケープ文字・string の引数は、列の Unicode が既定の string の対応付けと違うときだけ Unicode でない string の対応付けで作る。列の格納型そのものは使わない（固定長だとパターンが空白で詰められ、列より長い引数もあり得る）。Unicode の列の SQL はバイト不変。
- `LikeEscapeBehavior.ConcatenationSkipsNull`（Oracle だけ true）のとき、パラメータのパターンに `IS NOT NULL` を添える。Oracle は NULL の連結が残りの文字列になり、null のパターンが `'%%'` で全行に一致するため。null かどうかは EF Core が .NET の値で判断するので、Oracle に NULL で届く空文字列は全行に一致したまま。
- 判別できないプロバイダは ESCAPE を書き、書かないのは Npgsql だけ。基底の `[Dialect] 2c`（空文字列）は `IS NOT NULL` のガードではない（空文字列ではその判定が SQL から消える）。
- ガード：`QueryFixtureEfCoreLikePatternTests`（派生の DbContext で `IsUnicode(false)` にした列・プロバイダ名の表）、`ValueObjectStringMatchEfCoreSqliteRuntimeTests` の受け手のケース、`DialectPortabilityEfCoreOracleRuntimeTests` の null のパターンのケース。mutation 実証済み。

## トリガーのある SQL Server の表への書き込み

- 生成 DbContext の `OnModelCreating` は、`Database.ProviderName` が SQL Server のときだけ、`OnModelCreatingPartial` の前に全部のエンティティの型へ注釈 `SqlServer:UseSqlOutputClause = false`（定数 `SqlOutputClauseAnnotation`・SqlServer の EF のパッケージは参照しない）を付ける。SaveChanges は DB が作った値（版・採番）を `OUTPUT` 句でなく書き込みの後の SELECT で読み、トリガーのある表で Msg 334 で断られない。利用者は `OnModelCreatingPartial` で表ごとに戻せる（docs の「トリガーのある表」）。
- 公開の `SqlServerRowCountInterceptor`（`Instance`）は、SqlClient の接続の ExecuteDelete・ExecuteUpdate のコマンドだけに出力パラメータ `@quicker_row_count` と `;\nSET @quicker_row_count = @@ROWCOUNT;` を足し、実行の後に戻り値をその値へ差し替える（値が無ければ報告された行数のまま）。実行は EF Core のまま（取り消し・時間切れ・実行戦略を変えない）。SaveChanges・生 SQL（`ExecuteSql`＝利用者の SQL）・SQL Server でない接続は触らない。外すと、NOCOUNT の無いトリガーの書いた行まで一括削除・一括更新の件数に数える。
- 登録は `AddGeneratedEfCoreRepositories` が `SqlServerQueryParameterInterceptor` の後に足す（前のインターセプターが元の文を読む）。DbContext を自分で組む利用者は両方の `Instance` を足す（docs）。
- 利用者の生 SQL（`ExecuteSqlAsync`）の件数はトリガーの行を含みうるまま変えない。利用者の文の形（複数の文・自前の `SET NOCOUNT`）を書き換えると意味が変わるため（docs に回避を書いた）。
- ガード：`table:SqlServerTriggerCommands`（DB を使わない行の表＝SaveChanges の版つきの挿入・更新に OUTPUT が無い・ExecuteDelete と ExecuteUpdate が自分の行数を返す・値の無いときは報告された行数・インターセプターなしと生 SQL と SQLite は変えない）・`SqliteBusyTimeoutInterceptorTests.GeneratedRegistration_AddsInterceptorAfterConfigure`（登録の並び）。mutation 実証済み（注釈を外す・登録を外す・接続の判定を外す・由来の判定を外す・戻り値を差し替えない・値が無いときに 0 を返す、の各腕で赤）。実 SQL Server の振る舞いは、実装先どうしの一致のトリガーの世界の SQL Server の系統（`BackendParitySqlServerRuntimeTests` のケース `user-trigger-sqlserver-*`・Docker）が受け持つ（注釈のループを外すと、トリガーのある 4 種類の全部の形〔一括挿入も SaveChanges を通るので bulk も〕が Msg 334 で赤。生成の登録から `SqlServerRowCountInterceptor` を外すと、after-audit・instead-of・statement-log の bulk と statement-log の direct が赤＝mutation 実証済み）。EF Core の SQLite・PostgreSQL・MySQL・Oracle の可搬の生成物は `GeneratedEfCoreDialectRuntimeTestsBase.UserAuditTriggers_DoNotChangeCounts`（方言の派生・SQLite のほかは Docker）が受け持つ。

## 主キーの引き当て・生 SQL・タイムアウト

- 主キーで引く操作（`GetByIdAsync` / `DeleteAsync`）のキーは、保持オブジェクトのメンバー参照で式木へ渡す（`BuildKeyPredicate` の `KeyHolder`）。定数で渡すと EF Core が SQL へリテラルで書き込み、キーの値ごとにクエリのコンパイルと DB のプランが増える。ガード：`CrudParityEfCoreSqliteKeyParameterRuntimeTests`。
- 生 SQL（`EfCoreSqlExecutor`）と Save フックの `ExecuteSqlAsync` は、DbContext のコマンドタイムアウトを写す。どちらも接続から自分でコマンドを作るので、写さないと接続の既定のまま走る。`GetCommandTimeout()` が null なら写さない。ガード：`CrudParityEfCoreSqlServerCommandTimeoutRuntimeTests`（Docker）。mutation 実証済み。
- EF Core の生 SQL のエンティティ取得は、無制限バイナリ列の除外が効く図でも除外した列を必須にする（`RequireUnboundedBinaryColumns`）。EF Core は保存で全列を書くので、読まずに取得したエンティティの次の保存が保存先の blob を上書きするため。QuickER 版は UPDATE で除外列に触れないので任意のまま。ガード：`BackendParityRuntimeTests` の `raw-sql-*-then-update`。mutation 実証済み。
- 無制限バイナリ列の除外は EF Core（DbSet 経由）には適用されず、全列を読み書きする。リモートのサーバー側で除外列を保つ仕組みは `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「除外した無制限バイナリ列を値として運ばない」を参照する。

## SQLite のロック待ち

- EF Core 版 Repository も、QuickER 版と同じ `PRAGMA busy_timeout` の待ちを持つ。EF Core の SQLite プロバイダは更新と削除を `UPDATE … RETURNING 1` / `DELETE … RETURNING 1` で流すので、別の接続の読み取り（共有のロック）だけで即座に「database is locked」になるため。
- 公開の `SqliteBusyTimeoutInterceptor`（`DbConnectionInterceptor`・`Instance`）が、EF Core が開いた接続の型が `Microsoft.Data.Sqlite.SqliteConnection`（か派生）のときだけ、`PRAGMA busy_timeout` を DbContext のコマンドタイムアウト（設定しなければ新しいコマンドの `CommandTimeout`＝接続文字列の `Default Timeout`）×1000 ms に合わせる。0 とミリ秒で表せない値は `int.MaxValue`（QuickER 版と同じ規則）。
- EF Core のパッケージは Microsoft.Data.Sqlite を参照しないので、型は名前で判定する。
- 生成の `AddGeneratedEfCoreRepositories` は `configureDbContext` の後に `AddInterceptors` で足す（利用者のインターセプターと並んで動く）。
- 値は接続を開いたときに決まる（開いている接続で `SetCommandTimeout` を変えると次の接続から）。
- ガード：`BusyTimeoutDefaultEfCoreSqliteRuntimeTests`（実 SQLite）、`SqliteBusyTimeoutInterceptorTests`（値の表・派生の接続・SQLite でない接続にコマンドを作らない・生成の DI のテキスト）。mutation 実証済み。
