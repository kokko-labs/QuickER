# QuickER.Runtime.EntityFrameworkCore の詳細：グラフ保存と削除

索引は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## グラフ保存の追跡

- `ChangeTracker.TrackGraph` を使わない。
  - `TrackGraph` は親への逆参照を含む全ナビゲーションを辿るため、親と一緒に読んだ子を 1 件削除すると親と兄弟まで Deleted になる。別インスタンスの同じ親を 2 つ持つグラフは追跡の衝突で失敗し、保存を頼んでいない親を書いて RowState も戻さない。
  - 登録は `EntityBaseCore.EnumerateCascadeChildren` の閉包（歩きは `GraphSaveWalk`）を `Entry(...).State` で 1 件ずつ行う（QuickER 版の `EntityGraphSaver` と同じ走査）。`Entry(...).State` はナビゲーションの先を追跡せず、追跡外の親は SaveChanges の変更検出でも拾われないことを実 DB で確認済み。
  - 削除の根の子孫は、`cascadeDelete` のとき `cascadeSave` に依らず削除対象とする（ADO と同じ）。
  - 歩き（`TrackNode`・`TrackDeletedNode`）が辿る子は、登録の前のグラフの子（`NavigationSnapshot.ChildrenOf`＝保存の前に写した各エンティティの子の配列）で、生きたコレクションを辿らない。登録の fix-up は、外部キーだけで同じ保存の別の親を指す子をその親のコレクションへ足し、同じ親を 2 本の外部キーで指す子をもう 1 本のコレクションへ足すので、生きたコレクションを辿ると子に 2 回届いてフックが 2 回鳴り、外部キーの循環では歩きが終わらない。登録の後で読む・訪ねた集合で止めるだけでは、同じインスタンスに 2 本目の道で届いたときに fix-up の後の一覧を読む。
  - ガード：`GeneratedRuntime/Parity`（形の印 `ContactOtherParent`・`ContactSameParentTwice`・`ReferrerHeld`・`EmployeeOtherParent`・`EmployeeSameParentTwice` を次元表が必須の組として数える）。
- 新しい行（Added）は、歩きで記録だけを取り（`TrackNode`。エントリは取るが状態は付けない＝Detached のまま）、操作の一覧（`GraphSaveOperations.AskAsync`）を作り終えた後に `RegisterOperations` が Added にする。フックの無い保存も同じ。Before が飛ばした新しい行は一覧に無いので登録しない（追跡に入らないので書かれない）。ほかの操作（更新・削除・変更なし）は歩きで登録し、一覧に無い行（飛ばした行・フックが印なしで直した行）は Unchanged に戻す。
  - 理由：Before のフックが新しい行のキーを決める保存で、キーが未設定（既定値）の同じ型の新しい行が 2 つ以上あると、フックより前に Added で登録した時点で EF Core の追跡がキーの重複で `InvalidOperationException` を出す（QuickER 版・インメモリは通る）。
  - フックの順（記録の順）・飛ばし・例外・外部キーを親の今のキーで埋める順（`GraphSaveOperations` の Fill → Before → 登録）は、QuickER 版と同じ。登録の順だけが変わり、fix-up の差は `NavigationSnapshot` が戻す。
  - 飛ばした新しい行を Unchanged で登録しない：キーが未設定の飛ばした行が 2 つあると、登録でぶつかる。追跡に入らない行は、親のコレクションに残っても変更検出が足さない（親の登録の時点の写しに含まれる）。
- ガード：`BackendParityRuntimeTests` の `graph-include-*`・`graph-delete-root-without-cascade-save-attached`、`BackendParitySqlServerRuntimeTests` の `include-child-delete-keeps-parent-and-siblings`。新しい行の登録の順は `BackendParityRuntimeTests` の `n2-hook-assigned-keys-*`（新しい行の数・型・置き場所・保存の経路の軸＝`BackendParityScenarios.HookAssignedKeys.cs`）・`n2-hook-skipped-new-rows-*`（フックが飛ばすキーの未設定の新しい行が同じ型に 2 つ）・`h3-edit-then-skip-insert`・`graph-remove-children-one-skipped-by-hook`。mutation 実証済み。

## 渡したエンティティのナビゲーションを変えない

- EF Core は追跡したエンティティの参照とコレクションを書き換える（fix-up）。削除したエントリを外すときに単一の子のナビゲーションを null にし、別の親に持った子を消す親のコレクションへ足す。
- そのためグラフ保存は、追跡する前にカスケードの閉包の全ナビゲーション（両方向）を `NavigationSnapshot` に写し、試行の初め・成功の後（`RemoveDeletedChildren` の前）・失敗の後に戻す。
  - 試行の初めに戻さないと、実行戦略のやり直しが前の試行の fix-up で足された行を子としてたどり、消す親の下なら消す。
- 外部キーと親のキーの綴りだけが違う組（`GraphConsistency.SpelledApart`）は、登録の前にそのナビゲーションだけを外す（`NavigationSnapshot.Detach`。コレクションはその行を除いた写しに差し替え、呼び出し側の一覧は触らない）。外さないと、登録の fix-up が外部キーを親の綴りで書き換え、変更の無い行のメモリの値と更新する行の保存先が QuickER 版と割れる。
- After が変えたナビゲーションは、After の前後で読み比べて、代入した値か、コレクションに残した行の並びそのもの（順と重なりを保ち、fix-up が足した行を除き、綴り違いで登録の前に外した行を元の位置へ戻した並び）を控える（`NavigationSnapshot.Current`・`KeepHookChanges`。After の間に fix-up は走らない）。
  - 控えは、成功した保存でも失敗した保存でも、戻した後に当て直す（`RestoreKeepingHookChanges`）。After が投げたときも、それまでの変更を控える。QuickER 版は戻さないので、当て直さないと答えが割れ、After が足した行は次の保存でも書かれない。
  - 試行の初めの `Restore` は控えを忘れる（やり直しの試行が、前の試行の After の変更を持ち越さない）。
- 既知の制限：Before が変えたナビゲーションは戻る（登録の fix-up と見分けられない。QuickER 版では残る）。docs の EF Core モードの「保存」に明記。
- 削除した子を残った親のカスケードのコレクションから外す共通規則は `src/QuickER.Runtime/CLAUDE.md`「削除した子の外れ方」を参照する（EF Core は `GraphSaveOperations.Settle` から呼ぶ）。
- ガード：`BackendParityRuntimeTests` の `graph-remove-child-through-root`・`graph-remove-children-one-skipped-by-hook`・`graph-remove-root-with-children`、`BackendParitySqlServerRuntimeTests.DeletedSingleChild_StaysOnItsNavigation`。mutation 実証済み。
- 一括挿入（`BulkInsertAsync`）は、追跡する前にバッチの行だけのナビゲーションを写して空にし（`NavigationSnapshot.TakeRows`＋`Clear`。参照は null・コレクションは同じインスタンスを空にする）、保存の後に成功・失敗とも戻す。
  - 空にしないと、EF Core が同じバッチの行どうしのナビゲーションで外部キーを上書きして保存し（ナビゲーションが勝つ）、呼び出し側の外部キーも書き換える。戻さないと、登録の fix-up が親のコレクションへ子を足したまま残る。
  - ガード：`BackendParityRuntimeTests` の `bulk-insert-self-reference-parent-first`（戻さないと親のコレクションに子が残る）・`bulk-insert-navigation-without-foreign-key`・`bulk-insert-navigation-other-foreign-key`（空にしないと外部キーが上書きされる）・`bulk-insert-navigation-rejected-keeps-navigations`（失敗の後に戻す）・`BackendParityRuntimeTests`（`bulk-insert-navigation-*` ほか）。mutation 実証済み。
- 直接の `InsertAsync`・`UpdateAsync` も同じに囲む（1 行。追跡の前に 1 回写し、`UpdateAsync` は `SaveChanges` に書かせる経路と自分で書く経路の両方を外側の 1 か所で囲む）。
  - 1 行だけを追跡しても、自己参照の表では行が自分自身を指せる。囲まないと、外部キーが自分の行で fix-up が自分を親参照と子のコレクションへ足し、親参照だけが自分の行では外部キーを自分のキーで上書きして保存する（QuickER 版・インメモリは外部キーのとおりに書く）。
  - `DeleteAsync` はキーだけで消すので追跡しない（囲まない）。
  - ガード：`BackendParityRuntimeTests` の `self-reference-own-row-{manager|successor|referrer}-*`（自分を指す行 × 書く経路。`referrer` の更新は自分で書く経路）・`self-reference-filled-{employees|customers}-*`（書けた・行が無い・保存先が断る・取り消しの後に、同じインスタンスと同じ行の並びへ戻る）。

## 削除の振る舞いとフックの順

- 生成する `DbContext` は、`ON DELETE CASCADE` 以外と、論理の外部キーの全部の削除の振る舞いを `ClientNoAction` にする。
  - 論理の外部キーは DB に無いので、`Cascade` にすると、参照される行の削除で、追跡しているだけの参照する行まで EF Core が自分で消す（QuickER 版・インメモリは残す）。
  - ガード：`BackendParityRuntimeTests` の `logical-reference-delete-*`・`CodegenCaseTests` の行 `probe-efcore-model-delete-behavior`。
  - `NoAction` / `SetNull` だと EF Core は追跡中の子の外部キーを null にし、任意の NO ACTION では DB が断るはずの削除を UPDATE で通すため。
  - ガード：`BackendParityRuntimeTests` の `h5-*`・`contact-owner-delete-dependent-modified`・`contact-backup-delete-dependent-modified`・`contact-fallback-delete-dependent-modified`。
- Save フックの文脈は `EfCoreSaveHookContext`（バイナリの書き込みは NotSupported・`ExecuteSql` は対応）。再試行する実行戦略では Before / After が試行の回数だけ走る。
- Before が false を返した行は、Entry の元の値を今の値にそろえてから Unchanged にする（新しい行は登録の前なので登録しないだけ＝上の「グラフ保存の追跡」）。
  - 素の Unchanged は書き換えを元の値へ戻し、飛ばした削除・挿入を変更検出が UPDATE にする（挿入は NotFound）。Detached にすると、EF Core が飛ばした子を親のコレクションから外す。
  - ガード：`BackendParityRuntimeTests` の `h3-edit-then-skip-{update,delete,insert}`（EfCore・RemoteEfCoreOnly）・`graph-remove-children-one-skipped-by-hook`。mutation 実証済み。
- EF Core の削除フックは子孫から順に走り、Added の子孫にも走る（順は `GraphSaveOperations` が決める）。Added の子孫は、エントリを持たないフックだけの記録とする（`HasStoredRow` が偽）。
- フックが行を保存に加えることがあるので、自分で読む・自分で書くかの判定（`DeletesAndUpdates`・`WritesOwnColumns`・`UpdatesUniqueValues`）は、Before の後にもう 1 度行う。
- After が直した行の書き直し（共通の規則は `src/QuickER.Runtime/CLAUDE.crud.md`「Save フック」）は `RewriteRowAsync` が `ExecuteUpdateAsync` で流す。追跡を通すと、確定していない版と元の値が混ざる。
  - 「保存が返した版」の置き場所は 2 つある：SaveChanges が書いた行はトークンの今の値、保存が自分で書いた行（`WriteOwnColumnsAsync`）は元の値。取り違えると、書き直した行の次の保存が偽の競合になるか、フックの生 SQL の変更を上書きする。
  - 進んだ版は `movedVersions` に控え、コミットと `AcceptAllChanges` の後に入れる。

## 書く順への対応

書く順の規則本体（`GraphSavePlan`）は `src/QuickER.Runtime/CLAUDE.md`「書く順」を参照する。
EF Core では、文の順は 1 回の SaveChanges の中で EF Core が決め、計画の順は登録の順と自分で書く代替キーの順にだけ使う。
- 削除する行を、書く行より先に登録する。後に登録すると、EF Core が、同じキーの新しい行を既に指している子まで、消す行と一緒に消す。ガード：`GraphSaveReplacedKeyTests`・`GraphSaveDeletedReferenceTests`。
- 順番のための保存先の値は、登録の前に読む。Before が後から削除の印を付けて増えた外部キーだけは、聞き終えた後にもう 1 度読む（`GraphSaveDeletedReferences.UnreadForeignKeys`。ガード：`GraphSaveDeletedReferenceTests.EfCore_ReadsUnknownForeignKeysOnce`）。
- 実行戦略のやり直しは、試行の前にグラフの主キー・印・コレクションを渡されたときの姿へ戻してから、フックを聞き直す。戻さないと、前の試行のフックが変えた主キーで別の行を書くか、足した行が二重になる。ガード：`SaveHookRetryTests`。

文の順は次の 3 つで補う（削除する行の値を代替キーで取る行だけは、2 つめの SaveChanges に分ける＝「変わった代替キーを自分で書く」）。

- 外部キーの保存先の値を読む（`AdoptStoredForeignKeysAsync`）。
  - 削除を含む保存は、試行ごとに SaveChanges の直前・同じトランザクションの中で、Modified のエントリの外部キー（`entry.Metadata.GetForeignKeys()` から一般に求める。自己参照・複数の外部キーを含む）の保存先の値を射影 1 クエリ（除外 blob は読まない）で読み、`OriginalValue` へ入れる。
  - コンテキストの外で組み立てたエンティティは元の値が今の値なので、EF Core は付け替えを知らず元の親を先に消すため。実行戦略のやり直しは変更追跡を空にして登録し直すので、読むのは試行ごと。
  - 削除と更新を両方含む保存は、フックが無くても明示のトランザクションの経路を通る。
- 更新する行が手放す一意な値を読む（`AdoptReleasedUniqueValuesAsync`）。
  - 主キー・代替キーの列を含まない一意の索引（`ReleasableUniqueIndexes`）を持つ表の行を更新し、その表のほかの行も書く保存（`UpdatesUniqueValues`）は、試行ごとに SaveChanges の直前・同じトランザクションの中で（代替キーを書いた後）、更新する行のその索引の列の保存先の値を読む。保存先の値を今の値が持たず、同じ保存のほかの行（更新・挿入）の今の値が持つなら、手放す行のその索引の列の `OriginalValue` へ保存先の値を入れる。EF Core は一意の索引の元の値で手放す文を取る文より先に流すので、グラフの順に依らず手放しが先に走る。
  - 連鎖（値を取って別の値を手放す行）はどの段も入れ、EF Core の並べ替えが段の順に流す。互いの値を取り合う循環（2 行の入れ替え）は入れない（入れると EF Core が書く前に循環の例外で断る。入れなければ DB が最初の更新で断り、ほかの実装先と同じ）。NULL を含む値は手放しに数えない。
  - 2 つめの文脈（削除する行の値を取る行）に分けず、1 回の SaveChanges の並べ替えで解く。2 つめの文脈に回すと、連鎖の後ろの段どうしを EF Core がキーの順に並べて断られるため。SaveChanges の文の順は EF Core が一意の索引の元の値から決めるので、記録の順に依らない。
  - ガード：`GeneratedRuntime/Parity`（乱数の列の手 `TakeReleasedName`＝形の印 `TakesReleasedName` を次元表が必須の組として数える）・`BackendParityRuntimeTests` の `graph-updated-rows-take-unique-values-released-in-chain-against-keys`（連鎖の 2 段目が手放す行よりキーの小さい行で取る形。乱数の列ではまれ）。
- 消す行の保存先の一意な値（`AdoptUniqueValuesOfDeletedRows`）。消す行の手元の値は保存先と違いうるので、同じ保存のほかの行がその値を取るときだけ、消す行のその索引の `OriginalValue` へ保存先の値を入れる（取る行が無ければ入れず、普通の保存の文の順を変えない。NULL を含む値は除く）。値は順番の計画のために試行ごとに読んだもの（`ReadStoredRowsAsync`）で、照会は増えない。
  - フックの無い、挿入と削除だけの保存（明示のトランザクションを張らない道）では入れない。EF Core は同じ表の削除を挿入より先に書くので、取る行が挿入だけなら順は変わらない（文の並びの行 `insert-takes-stored-value-of-deleted` が見る）。
  - 値は文の順にだけ使う。読んだ後にほかの人が変えていれば、入れないときと同じく DB が断るだけで、違う行を書かない。
  - SaveChanges の直前（外部キーと手放す値の `OriginalValue` を入れた後）に、取る行が消す行より先に書くしかないか（EF Core の並べ方と同じ 3 つの理由＝親の挿入・親を離れる更新・一意な値の手放し。間に何行あってもたどる）を見て、そうなら入れない。入れると、ほかの実装先では DB が断る輪が、EF Core 版だけ書く前の循環の例外になる。
  - ガード：`BackendParityRuntimeTests` の `graph-added-row-takes-stored-unique-value-of-row-deleted-after-its-child-moved`・`graph-updated-row-takes-stored-unique-value-of-row-deleted-after-its-child-moved`・`graph-moved-child-takes-stored-unique-value-of-deleted-row`・`graph-new-parent-of-moved-child-takes-stored-unique-value-of-deleted-row`・`graph-row-releasing-name-to-moved-child-takes-stored-unique-value-of-deleted-row`（輪の 3 つの理由）、`GraphSaveEfCoreSqliteStatementsRuntimeTests`（保存の形ごとの文の並び）。
- 一意制約ごとの `HasIndex(…).IsUnique()`。Fluent が出す。EF Core はモデルの一意インデックスを見て、一意な値を手放す削除を、その値を取る更新・挿入より先に流す（無いと、削除する行が子を持つときなどに更新が先に走り、一意制約に断られる）。DB には何も作らない（スキーマは DDL 生成が作り、Migrations / EnsureCreated を使わない前提）。
  - 名前（`HasDatabaseName`）は付けない（文の並べ方に名前は関係しない）。構成列は制約の列の並び。構成列を引き当てられない制約は出さない
  - NULL の値どうしは並べ方に影響しない（EF Core は NULL を同じ値とみなさない）。2 行の一意な値の入れ替えは DB が断る（EF Core の循環の例外にはならない）
  - ガード：`CodegenCaseTests` の行 `model-efcore-unique-constraints-one-unique-index-each` / `model-efcore-unique-constraints-one-unique-index-each-vo`（生成した DbContext のモデルで、一意制約ごとの一意の索引・複合の列の並び・制約の無い表に索引が無い・値オブジェクトの列）・実装先の一致のシナリオ `graph-updated-row-takes-unique-value-of-deleted-row-with-children-updated-first` / `-removed-first`・`GraphSaveEfCoreSqlServerRuntimeTests`・`GraphSaveSqliteFileRuntimeTestsBase.NullUniqueValues_DoNotOrderTheSave`

保存先の値を読まない所が 3 つある（どれも既知の失敗の Pending が受ける）。

- 同じキーの置き換え（行を消し、同じキーの新しい行を足す 1 回の保存）は、EF Core が 1 つの UPDATE に畳み、消す行の手元の値と違う列だけを書く（EFG-17）
  - 消す前に手元で変えた列・読んだ後に他者が変えた列・取得していない列には、保存先の古い値が残る。違う列が無ければ文も版の条件も送らず、0 行を返す（版の遅れた行も、消えた行も知らせない）
  - 新しい行に付けた子が、消す行からの連鎖で消えることがある（子から親への参照の有無と、直接かリモートかで変わる）。値を変えた子も断らずに消す（QuickER 版は、変えない子は同じ連鎖で消し、値を変えた子は行なしで断る）
  - 子に参照される代替キーの値を変え、古い値を指す子も消す保存は、親の表の名前が子より前だと外部キーに断られる（EF Core が 2 つの文に順を付けない）
  - ガード：`BackendParityRuntimeTests` の `graph-replace-same-key-*`（値の変わる列 × 消す行の手元の値 × 根の並び・全部同じ・行なし・子の置き方。ほかの方言は `GeneratedEfCoreDialectRuntimeTestsBase.SaveAsync_ReplaceSameKey_KeepsNewValues`、版を持つ行は `BackendParitySqlServerRuntimeTests` の `replace-same-key-*`）
- 消す行の外部キーを手元で書き換えると、消す行どうしの順を誤る（7FC2）。ガード：`GraphSaveOrderGridBackendTests.Save_IgnoresChangedLinksOfDeletedRows`
- 大文字小文字を区別しない列で、手放す値を違う綴りで取ると、順を付けない（7FC4）。ガード：`GraphSaveOrderGridBackendTests.Save_IgnoresCaseOfTakenNames`
- 後の 2 つは、変えた値だけが違う 2 つの保存の答えを同じ実装先の中で比べる。SQL Server では `GraphSaveSqlServerOrderRuntimeTests` の組 `RemovedShipmentWithClearedLink`・`TakesFreedNameInOtherCase` が流す。

ガード：`GraphSaveEfCoreSqlServerRuntimeTests`（子を持つ形の J3）、`BackendParityRuntimeTests` の `graph-save-*-keeps-order`・`graph-updated-row-takes-unique-value-of-deleted-row-with-children-*`・`graph-new-row-referenced-by-another-root-*`・`graph-save-new-row-without-shared-value-keeps-order`、`BackendParityRuntimeTests` の `ef-retry-move-order-and-delete-old-customer`、`BackendParitySqlServerRuntimeTests` の `move-stale-note-and-delete-old-gadget`。mutation 実証済み。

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

## トリガーのある SQL Server の表への書き込み

- 生成 DbContext の `OnModelCreating` は、`Database.ProviderName` が SQL Server のときだけ、`OnModelCreatingPartial` の前に全部のエンティティの型へ注釈 `SqlServer:UseSqlOutputClause = false`（定数 `SqlOutputClauseAnnotation`・SqlServer の EF のパッケージは参照しない）を付ける。SaveChanges は DB が作った値（版・採番）を `OUTPUT` 句でなく書き込みの後の SELECT で読み、トリガーのある表で Msg 334 で断られない。利用者は `OnModelCreatingPartial` で表ごとに戻せる（docs の「トリガーのある表」）。
- 公開の `SqlServerRowCountInterceptor`（`Instance`）は、SqlClient の接続の ExecuteDelete・ExecuteUpdate のコマンドだけに出力パラメータ `@quicker_row_count` と `;\nSET @quicker_row_count = @@ROWCOUNT;` を足し、実行の後に戻り値をその値へ差し替える（値が無ければ報告された行数のまま）。実行は EF Core のまま（取り消し・時間切れ・実行戦略を変えない）。SaveChanges・生 SQL（`ExecuteSql`＝利用者の SQL）・SQL Server でない接続は触らない。外すと、NOCOUNT の無いトリガーの書いた行まで一括削除・一括更新の件数に数える。
- 登録は `AddGeneratedEfCoreRepositories` が `SqlServerQueryParameterInterceptor` の後に足す（前のインターセプターが元の文を読む）。DbContext を自分で組む利用者は両方の `Instance` を足す（docs）。
- 利用者の生 SQL（`ExecuteSqlAsync`）の件数はトリガーの行を含みうるまま変えない。利用者の文の形（複数の文・自前の `SET NOCOUNT`）を書き換えると意味が変わるため（docs に回避を書いた）。
- ガード：`table:SqlServerTriggerCommands`（DB を使わない行の表＝SaveChanges の版つきの挿入・更新に OUTPUT が無い・ExecuteDelete と ExecuteUpdate が自分の行数を返す・値の無いときは報告された行数・インターセプターなしと生 SQL と SQLite は変えない）・`SqliteBusyTimeoutInterceptorTests.GeneratedRegistration_AddsInterceptorAfterConfigure`（登録の並び）。mutation 実証済み（注釈を外す・登録を外す・接続の判定を外す・由来の判定を外す・戻り値を差し替えない・値が無いときに 0 を返す、の各腕で赤）。実 SQL Server の振る舞いは、実装先どうしの一致のトリガーの世界の SQL Server の系統（`BackendParitySqlServerRuntimeTests` のケース `user-trigger-sqlserver-*`・Docker）が受け持つ（注釈のループを外すと、トリガーのある 4 種類の全部の形〔一括挿入も SaveChanges を通るので bulk も〕が Msg 334 で赤。生成の登録から `SqlServerRowCountInterceptor` を外すと、after-audit・instead-of・statement-log の bulk と statement-log の direct が赤＝mutation 実証済み）。EF Core の SQLite・PostgreSQL・MySQL・Oracle の可搬の生成物は `GeneratedEfCoreDialectRuntimeTestsBase.UserAuditTriggers_DoNotChangeCounts`（方言の派生・SQLite のほかは Docker）が受け持つ。
