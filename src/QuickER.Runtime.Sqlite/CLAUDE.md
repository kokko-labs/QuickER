# QuickER.Runtime.Sqlite

SQLite 方言エンジン（QuickER 版 Repository の ADO 実装）の固定コードの規則。
方言に依らない共通の規則は `src/QuickER.Runtime/CLAUDE.md` にある。

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。詳細はこのファイルの下の節にあり、ガードも詳細の側に書く。

### 接続と実行の口
- **生成 `SqlConnectionFactory` は `Foreign Keys` が未指定のときだけ `True` を補う**：SQLite は既定で FK を検査せず、DDL が宣言した FK が黙って無効になる。サンプルと統合テストがこの既定に依存。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリ（外部キーと busy_timeout）」
- **接続を開くたびに `PRAGMA busy_timeout` を `Default Timeout` に合わせる（プールから戻った接続も）**：自動コミットの `RETURNING` が、別の接続の読み取りだけで即座に「database is locked」になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリ（外部キーと busy_timeout）」
- **複数の文を 1 つのトランザクションで流す口 `ISqlBatchExecutor`（SQLite の `SqlExecutor.ExecuteSqlBatchAsync`）は、プロバイダのトランザクションで張り、どれかの文かコミットが失敗したら全部を巻き戻してから投げ直す（生の `BEGIN … COMMIT` を流す形にしない）**：生の `BEGIN … COMMIT` で流すと、失敗の後に接続がトランザクションとロックを持ったままプールへ戻ってほかの接続の書き込みが `database is locked` になり、catch で巻き戻さずにコミットすると前の文の書き込みが残る。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「複数の文を 1 つのトランザクションで流す口（ISqlBatchExecutor）」
- **ドライバの型を名指しする接続ファクトリの包み（`ObservedSqlConnectionFactory`）は SQLite の固定の側に置き、同期の固定のエンジンは ADO のドライバに依存しない**：同期の側へ置くとパッケージ参照の形の生成コードが ADO のドライバを直接参照する。出す条件は `sync_support || runtime_package_export`。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリを包む型（ObservedSqlConnectionFactory）」
- **同期のエンジンがローカルの行を読み書きする口は Core の契約 `ILocalRowStore` で、SQLite の実装 `SqliteLocalRowStore` は `EntitySaveMetadata` の SQL と束縛をそのまま使う。エンジン用の接続は、接続ファクトリが返した開く前の接続を `Pooling=False` に書き換えて作る**：ファクトリの外で作ると `busy_timeout`・開くたびの確認が掛からず、プールすると閉じた後もファイルを掴む。一意な値の重なりは SQLite の拡張のエラーコード（主キー 1555・一意制約 2067）でしか見分けられない。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「ローカルの行を読み書きする口（SqliteLocalRowStore）」

### 書き込みとストリーム
- **SQLite 版 BulkInsert はコマンドを 1 回だけ用意して値だけ差し替える（`RebindInsertParameters`）**：行ごとの `new SqliteCommand` は毎行 parse / plan になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「INSERT コマンドの使い回し」
- **SQLite の Stream は単独 Read を 1 つの読み取りトランザクションで行い、参加モードの書き込みはセーブポイントで囲む**：rowid の再利用で別の行の blob を返す、失敗した Stream の途中バイトがコミットされる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」
- **行の番号を引く名前と、blob の口を使うか値の全体を SQL で流すかは `SqliteRowAccess` だけが決める**：`rowid` と直に書くと、同じ名前の列がある表で別の行を読み書きし、口が断る列（一意・索引・外部キー・生成列・`WITHOUT ROWID`）に 1 件も書けない。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「行の番号と blob の口（SqliteRowAccess）」
- **SQLite の Stream アクセサは `SqliteBlob` へ DB と表を分けて渡す（分け方は `EntitySaveMetadata.SplitTableName`）**：分けない名前ではドットを含む表で no such table になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」

### 読み取りと条件の比較
- **`IncludeLoader` の 3 か所（親キー収集・子の辞書・親からの引き当て）は正規化を必ずそろえ、IN 句へは元の値を束縛する**：1 か所だけ戻すと Include が全部空になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「Include のローダ（IncludeLoader）」
- **SQLite のエンティティの列と主キーは、負の `long` を同じビットの `ulong` へ戻し、`decimal` をドライバの `GetDecimal` で読む。射影と単一値は戻さず断り、15 桁の丸めのまま**：戻さないと書けた行が読めず、口ごとに読み方が違うと同じ列が 15 桁と 17 桁に割れて、読んだ行の保存で値が変わる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「列の値の読み戻し（ulong と decimal）」
- **日付部品は `datetime(date(col))`、`DateTimeOffset` は格納文字列の位置から取り出す**：strftime が UTC へ換算する。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」
- **C# が浮動小数点へ変換して比べる整数の列は `CAST(col AS REAL)` で比べ（`AsFloatingColumn`）、整数の値は値の側の変換を書いたとおりに評価して double で束縛する（`EvaluateValue`）**：SQLite は INTEGER と REAL を丸めずに比べるので、2^53 を超える整数の行・値が C# と違う答えになる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」
- **C# が decimal へ広げて比べる整数の列と比べる decimal の値は、列の元の整数の型の範囲の中の整数なら long で束縛し、範囲の外と小数は SQL へ渡す前に C# の答えへ畳む（`IntegralDecimalComparison`）**：Microsoft.Data.Sqlite は decimal を TEXT で束縛し、SQLite は小数部つき・範囲の外の綴りを REAL として丸めずに比べるので、外すと long の下限の 1 つ下との `!=` が long の下限の行を落とし、2^53 を超える整数の間の値が隣の行に当たる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」

## 接続ファクトリ（外部キーと busy_timeout）

### Foreign Keys

- 生成 `SqlConnectionFactory` は、接続文字列に `Foreign Keys` キーワードが無いときだけ `True` を補う。`SqliteConnectionStringBuilder.ForeignKeys` が `bool?` なので、null で「未指定」を判別する。明示指定は `False` も含めてそのまま尊重する。
- SQLite は既定で FK を検査しない。補わないと、生成 DDL が宣言した FK が黙って無効化される（存在しない親を参照する子行が入り、親の削除で子が残る）。
- この既定にサンプル（PRAGMA を撤去済み）と統合テストが依存している。外すと「FK 違反が例外にならない」形で静かに回帰する。
- ガード：`ForeignKeyDefaultAdoSqliteRuntimeTests`。

### busy_timeout

- 同じファクトリは、接続を開くたびに（プールから戻った接続も含めて）`PRAGMA busy_timeout` を、接続文字列の `Default Timeout`×1000 ms に合わせる（`ApplyBusyTimeout`＝`StateChange` で Open を見る）。
  - `Default Timeout=0` はプロバイダの意味では上限なしなので、`int.MaxValue` に合わせる（SQLite の 0 は「待たない」なので素通しにしない）。
  - Microsoft.Data.Sqlite はロックで待つやり直しを、各文の最初の step（`NextResult`）でしか行わない。`Read()` の後続の step ではやり直さないので、自動コミットの `INSERT` / `UPDATE` / `DELETE` … `RETURNING` は確定の step で、別の接続が読み取り（共有のロック）を持っているだけで即座に「database is locked」になる（ジャーナルの方式に依らない。失敗した文は戻る）。
  - 生 SQL のメソッドへ渡した RETURNING がこの形になる。
  - 効く範囲を生 SQL の実行器に絞らない。busy timeout は接続に残る設定で、プールから戻った接続を次に使う経路へ持ち越されるので、絞ると効くかどうかが接続の巡り合わせで決まる。
  - SQLite が待つ間は CancellationToken を見ない。自前の接続ファクトリには効かない。後から流した PRAGMA が勝つ（docs/code-generation に明記）。
- EF Core 版 Repository も同じ待ちを持つ（公開の `SqliteBusyTimeoutInterceptor`）。詳細は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`。
- ガード：`BusyTimeoutDefaultAdoSqliteRuntimeTests`（既定・`Default Timeout=5`・`0`・プールから戻った接続）、`BusyTimeoutDefaultAdoSqliteRuntimeTests.RawSqlReturning_WaitsForReaderOnAnotherConnection`（別の接続の読み取りを持ったまま生 SQL の RETURNING が待ち、読み取りの後に成功する）、`SqliteRepositoryDialectTests`（生成テキスト）。mutation 実証済み。

### 接続ファクトリを包む型（ObservedSqlConnectionFactory）

- `ObservedSqlConnectionFactory` は、内側の `ISqlConnectionFactory` が返す接続の `StateChange` にハンドラを足して返す、同期を知らない汎用の包み。ハンドラは内側が自分で足した購読（上の `busy_timeout`）の後に走り、接続を開く間にハンドラが投げた例外は `Open` から出る。
  - 同期の開くたびの確認（`SyncLocalTrackingGuard`）は `new ObservedSqlConnectionFactory(inner, new SyncLocalTrackingGuard(tables).OnStateChange)` の形で使う。生成の `AddGeneratedSyncEngine` が、ローカルの接続ファクトリの登録をこの形の包みに置き換える（→ `src/QuickER.Runtime.Sync/CLAUDE.md`「開くたびの確認（SyncLocalTrackingGuard）」「生成と DI」）。
- 置き場の理由：ドライバの型（`SqliteConnection`）を名指しするコードは SQLite のエンジンの側に置く。同期の固定のエンジンは ADO のドライバに依存せず、パッケージ参照の形の生成コードは ADO のドライバを直接参照しないため。
- 出す条件は `sync_support || runtime_package_export`（同期を生成する構成か、パッケージ用ソース）。同期を使わない構成の生成物には出ない。
- ガード：`SyncSupportAdoSqliteTriggerRuntimeTests` が流す `table:SyncTriggerGuard`（行 `busy-timeout-is-set-before-the-check`・`custom-connection-factory-is-wrapped`）、パッケージ参照の形の生成の行 `compile-package-sync-support-*`・`CodegenCaseTests` の行 `relation-runtime-type-set-split-multi-dialect`。

## ローカルの行を読み書きする口（SqliteLocalRowStore）

- Core の契約 `ILocalRowStore`（→ `src/QuickER.Runtime/CLAUDE.md`「接続を指定して行を読み書きする契約（ILocalRowStore）」）の SQLite の実装。同期のエンジンがローカルの行を読み書きする（生成の `AddGeneratedSyncEngine` が、包んだ接続ファクトリでこれを作ってエンジンを組む）。ドライバの型（`SqliteConnection`・`SqliteException`）を名指しするので SQLite のエンジンの側に置く（`ObservedSqlConnectionFactory` と同じ理由）。
- エンジン用の接続（`CreateDedicatedConnection`）は、接続ファクトリが返した開く前の接続の接続文字列を `Pooling=False` に書き換えて作る。
  - ファクトリを通すので、ファクトリが `StateChange` に足した購読（`busy_timeout`・`ObservedSqlConnectionFactory` の開くたびの確認）が効く。ファクトリの外で作ると効かない。
  - プールしないので、閉じるとファイルを放す。
  - ファクトリが開いた接続を返したら、破棄して `InvalidOperationException`。
- 一意な値の重なり（`IsUniqueViolation`）は、エラーコード 19（制約）で、拡張のコードが主キー 1555 か一意制約 2067 のときだけ真。NOT NULL 1299・CHECK 275・外部キー 787 と、ほかのエラーは偽。
- 行の操作は `EntitySaveMetadata` の SQL と束縛（`SelectByIdSql`・`ExistsByIdSql`・`InsertSql`・`UpdateSql`・`DeleteSql`・`BindKeyParameter` ほか）をそのまま使い、行の読みは `MapEntity` を使う。トランザクションのオブジェクトは使わず、呼び出し側が SQL の文で始めた中に入る。SQLite 以外の接続は `ArgumentException`。
  - 挿入は除外した無制限バイナリ列も含めて全列を書く。NOT NULL の除外列が null の挿入は NOT NULL 違反になる（呼び出し側が先に埋める）。
  - 更新は除外した無制限バイナリ列に触れない。その列に空でない値を持つエンティティの更新は、何も書かずに `InvalidOperationException`。
  - 行バージョンの列は SQLite では普通の列で、挿入も更新もエンティティの値を書く。計算列・Repository が外す採番列は書かない。
- 除外した無制限バイナリ列の書き（`WriteBinaryAsync`）は、セーブポイントの中で `zeroblob` で長さちょうどの領域を取り、`SqliteBlob` で区切りごとに写す。失敗したらセーブポイントだけを巻き戻し（列は元のまま・呼び出し側のトランザクションは続く）、長さの規則は Repository の Stream アクセサと同じ。読み（`ReadBinaryAsync`）と長さ（`ReadBinaryLengthAsync`）は呼び出し側のトランザクションの中で読む。キーの列挙（`ListKeysAsync`）と生のキーの変換（`ConvertKey`）は行の読みと同じ変換を使う。
- 出す条件は `sync_support || runtime_package_export`（`Runtime.Sqlite.g.cs`）。同期を使わない構成の生成物には出ない。
- ガード：`CodegenConfig/Cases` の行 `exec-sync-local-row-store-on-sqlite`（実際に SQLite で流す）・`exec-sync-quoted-names-local-row-store-on-sqlite`（引用符を含む名前）・`exec-sync-local-row-store-value-object-key-on-sqlite`・`exec-sync-local-row-store-string-key-on-sqlite`・`exec-sync-local-row-store-without-excluded-columns-on-sqlite`。公開 API 面は `QuickER.Runtime.Sqlite.approved.txt`。mutation 実証済み（`Pooling=False` にしない・ファクトリを通さずに同じ接続文字列で接続を作る・主キーの重なりを一意な値の重なりと答えない・NOT NULL の違反を一意な値の重なりと答える、のどれでも生成の行が赤）。

## 複数の文を 1 つのトランザクションで流す口（ISqlBatchExecutor）

- 利用者向けの口。SQLite の `SqlExecutor` だけが Core の公開の口 `ISqlBatchExecutor.ExecuteSqlBatchAsync` を実装する（`_04_RepositoryContractCore.scriban` の `repository_dialect == "sqlite"` の分岐。包んだ実行器は呼び出しを自分で転送しない限り実装しない）。
- 複数の文を、1 つの接続の 1 つのトランザクションで順に流す：プロバイダのトランザクション（`BeginTransactionAsync`）を張り、文ごとに `ExecuteNonQueryAsync` で流す。全部通れば最後に 1 回 `CommitAsync` して文ごとの影響行数を返し、どれかの文かコミット（遅延した外部キーの検査など）が失敗したら `SqlTransactions.RollbackQuietlyAsync` で全部を巻き戻してから投げ直し、`await using` で接続を返す。文の並びが空なら `ArgumentException`。パラメータは持たない（決まった文のための口）。
- 生の `BEGIN … COMMIT` を `ExecuteSqlAsync` に渡す形にしない：失敗したときトランザクションが開いたまま接続がプールへ返る（Microsoft.Data.Sqlite はプールへ返す接続を巻き戻さない）。
- 壊すと：生の `BEGIN … COMMIT` で流して巻き戻さないと、失敗の後に接続がトランザクションとロックを持ったままプールへ戻り、ほかの接続の書き込みが `database is locked` になり、次にその接続を引いた呼び出しがそのトランザクションの中で動く。catch で巻き戻さずにコミットすると、途中の文の失敗で前の文の書き込みが残る。
- catch の明示の巻き戻し（`SqlTransactions.RollbackQuietlyAsync`）は、トランザクションの失敗経路はこの関数だけを呼ぶという規則（`src/QuickER.Runtime/CLAUDE.md`「トランザクション失敗経路」）を保つために残す。外しても、今の Microsoft.Data.Sqlite では `await using` の破棄と接続を閉じる処理がトランザクションを巻き戻すので、下の行は赤にならない。
- ガード：`CodegenCaseTests` の行 `exec-sqlite-batch-executor-rolls-back-and-leaves-no-transaction`（途中の文が失敗すると前の文の書き込みも残らず、プールへ戻した接続にトランザクションが残らない。全部の文が通るバッチは全部の書き込みを残す。赤になる壊し方：生の `BEGIN … COMMIT` で流して巻き戻さない・catch で巻き戻さずにコミットする）。公開 API 面は `QuickER.Runtime.approved.txt`・`QuickER.Runtime.Sqlite.approved.txt`。

## INSERT コマンドの使い回し

- SQLite 版の BulkInsert はコマンドを 1 回だけ用意して、値だけ差し替える（`EntitySaveMetadata.RebindInsertParameters`）。行ごとに `new SqliteCommand` すると毎行 parse / plan になり、洗い替えの速度が落ちる。
- 性能の doc は挙動の doc より検証されにくく、静かに嘘になる。XmlDoc の主張（コマンドを使い回す）と実装を一致させ続ける。
- 共通の契約は `src/QuickER.Runtime/CLAUDE.md`「BulkInsert の契約」。

## 無制限バイナリ列のストリーミング

共通の契約（Stream アクセサ・長さの契約）は `src/QuickER.Runtime/CLAUDE.md`「無制限バイナリ列の除外」。

- エンジンは `SqliteBlob`＋`zeroblob` で書き、口が断る形だけ値の全体を SQL で流す（「行の番号と blob の口（SqliteRowAccess）」）。
- Stream の長さの検査を外すと、先に確保した zeroblob の残りを 0 で埋めたまま true でコミットする（例外にならない）。
- 単独の Read は、rowid の照会から blob の読み取りまでを 1 つの読み取りトランザクション（deferred）で行う。外すと、その間に別の接続が最大 rowid の行を消して挿入した行（同じ rowid を再利用する）の blob を返す。
- 参加モード（Save フックの context）の書き込みはセーブポイント（`quicker_unbounded_binary_write`）の中で行い、失敗したらそこまで戻して解放する（`UnboundedBinaryColumnEngine.RollbackEnlistedWriteQuietlyAsync`）。宣言の長さの zeroblob を確保してから写すので、短い・途中で失敗する Stream では 0 と途中のバイトが残る。フックが例外を握りつぶすと、保存がそのままコミットしてしまうため。
- `SqliteBlob` には DB 名と表名を分けて渡す（`SqliteBlob(connection, db, table, …)`。分け方は `EntitySaveMetadata.SplitTableName`＝`QuoteTableName` と同じ写しで、スキーマの無い名前は `main`）。分けない名前を渡すと、`sales.regions` を「`main` の中の `sales.regions` という名前の表」と探して no such table で必ず失敗する（ほかの文は `"sales"."regions"` を添付した DB の表として読む）。ガード：実装先どうしの一致のシナリオ `key-shape-dotted-blob-stream`（表 `main.regions`。QuickER 版とリモート〔QuickER 版のサーバー〕）。mutation 実証済み。
- ガード：`BinaryColumnAdoSqliteRuntimeTests.Stream_Read_Standalone_DoesNotReadBlobOfRowThatReusedRowid`（WAL モードで照会の直後に profile フックから行を入れ替える。rollback ジャーナルでは照会側の共有ロックが残っていて差が出ない）、`SaveHookAdoSqliteBinaryWriteRuntimeTests`（失敗した書き込み 2 通り＝短い Stream と途中で失敗する Stream。成功した書き込みがコミットされることは実装先の一致のシナリオ `hook-after-writes-blobs`）。mutation 実証済み。

## 行の番号と blob の口（SqliteRowAccess）

- 行の番号は、表の列が隠していない名前（`_rowid_` → `rowid` → `oid` の順）で引く。列は `pragma_table_xinfo` で、スキーマを渡して調べる（生成列も隠す・大文字小文字は区別しない・付けた DB の表は main の同じ名前の表と列が違いうる）。3 つとも隠れる表は主キーで引く。
- `WITHOUT ROWID` の表には番号が無く、選んだ名前は「no such column」で断られる。列を番号と取り違えることは無い。
- blob の口（`SqliteBlob`）は、生成列のある表と `WITHOUT ROWID` の表では開けず、一意制約・索引・外部キーのある列では書き込みで開けない。断られたときだけ、値の全体をメモリに載せて UPDATE で書く（読み取りは SELECT）。source を読み始める前に断られたときだけ切り替え、ロックなどほかの失敗はそのまま投げる。
- 先に書く 0 だけの値を制約かトリガーが断る・飛ばす・ほかの行を消す（`ON CONFLICT IGNORE` / `REPLACE`・`RAISE(IGNORE)`）ことがあるので、0 を書く文から写し終わりまでをセーブポイントの中で行い、落ちたら戻してから全体を書く。戻さないと、`REPLACE` が消した別の行が消えたまま残る。
- 口で写す中身は、CHECK・トリガー・条件が中身を読む部分索引には見えない（見るのは 0 の値。docs に明記）。避けるには口を使わないことになり、大きな blob をメモリに載せない利点を失う。
- 同期のエンジンは同じ決まりを `ILocalRowStore.FindRowNumberNameAsync`・`FindStoredKeyAsync` から使う（`src/QuickER.Runtime.Sync/CLAUDE.run.md`）。
- ガード：`BinaryColumnAdoSqliteTableFormRuntimeTests`（別名の列 × 表の形 × 値の種類）・`rule:template-sqlite-row-number-alias`（テンプレートが番号の名前を直に書くのは `SqliteRowAccess` の中だけ）・`table:SyncEngineFixed`（行 `row-number-*`）。mutation 実証済み。

## Include のローダ（IncludeLoader）

- Include とカスケード削除の CLR 側のキー照合は `IncludeKeys.Normalize` を通す（`src/QuickER.Runtime/CLAUDE.md`「Include とカスケード削除のキー照合」）。
- SQLite の `IncludeLoader` の 3 か所（親キーの収集・子の辞書・親からの引き当て）は必ずそろえる。1 か所だけ素の値へ戻すと、型が同じ組まで含めて SQLite の Include が全部空になる（片側だけ long になるため）。
- 子の IN 句へ束縛するのは元の値にする。`binary` のキーだけはバイト列、それ以外は従来どおり正規化した値。正規化後の 16 進文字列を束縛すると、列のどの値にも一致しない。
- ガード：`TranslatorParityAdoSqliteRuntimeTests` の `IncludeAcrossKeyTypes_AssemblesRelations`、`BinaryKeyExecutionTests`（binary(4) の主キーの実ファイル SQLite）。mutation 実証済み。

## 列の値の読み戻し（ulong と decimal）

- Microsoft.Data.Sqlite は `ulong` を同じビットの `long` で書くので、エンティティの列（値オブジェクト・列挙・NULL 許容も）と主キーの一覧（`SqliteLocalRowStore`）は、負の `long` を同じビットの `ulong` へ戻して読む（`RestoreUnsigned`）。戻さないと、書けた行が `long` の上限を超えただけで読めない。
- 射影と単一値は戻さず、負の数を `ulong` で読むと断る。列か式かが分からず、`SELECT a - b` の負の答えが大きな正の数に化けるため。
- エンティティの `decimal` の列は、どの口もドライバの `GetDecimal`（17 桁）で読む（`ReadStoredValue`・`SelectMaterializer`）。`double` から直に変換する口があると、その口だけ 15 桁に丸まり、読んだ行を保存すると値が変わる。射影と単一値は 15 桁の丸めのまま（docs の `database`）。
- `GetDecimal` が読めない値（範囲の外・無限大）は、生 SQL の口では変換の失敗の `InvalidOperationException` で断る。
- ガード：`ValueConversion*ColumnEdge*RuntimeTests` が行の表 `SqliteColumnEdgeRows`（影響の地図の名前 `table:SqliteColumnEdge`）を、値オブジェクトなし・あり・EF Core の 3 構成で全部の読む口へ流す。生成したエンティティは `ValueConversionAdoSqliteRuntimeTests.GeneratedUnsignedColumns_ReadTheSameOnEveryPath`（GetById・Include・名前付きクエリ・生 SQL）。

## 式の翻訳（SQLite）

共通の NULL 補償などは `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」。

- 空・空白の判定は `col = ''` と `trim(col, char(…))`。
- 日付部品：`.Date` は `datetime(date(col))` にする（パラメータの `'YYYY-MM-DD HH:MM:SS'` とそろえる）。`DateTimeOffset` の列は、格納した文字列の位置から取り出す（strftime は UTC へ換算するため）。
- 整数の列と浮動小数点：C# が float・double へ変換して比べる整数の列（式の木で列の側が浮動小数点への変換に包まれたもの。比較の両辺と IN の項目）は `CAST(col AS REAL)` で比べる（`AsFloatingColumn`。EF Core の SQLite のプロバイダと同じ形）。SQLite は INTEGER と REAL を丸めずに比べるので、外すと 2^53 を超える整数の行（2^53+1 と 2^53）が C# と違う答えになる。SQLite に単精度の型は無いので float で比べる式も double で比べる（名前付きクエリでは型トークン float32 も double なので起きない＝docs の既知の割り切り）。その float への変換をさらに double へ広げる形（`(double)(float)x.Qty`）は、列の値を float へ丸めてから広げる C# と同じ値を作れないので、名指しの `NotSupportedException` で断る（`roundedToSingle`。5XTB4。ガード：`table:TranslatorParityPredicates`（行 `wide-column-double-of-float-equals`・`bigint-column-double-of-float-equals`））。束縛は変わらない（SQLite はどの値も AddWithValue で束縛し、列の名前を使わない）。
  - 値の側も同じ：C# が浮動小数点へ変換して比べる整数の値（浮動小数点の列と比べる long・int のパラメータ）は double で束縛する。翻訳器は値の側の値を変えうる変換（long・int から double への暗黙の変換を含む）を書いたとおりに評価してから束縛する（`EvaluateValue`・`src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」）ので、SQLite の専用の腕は要らない。変換を外して評価すると long のまま INTEGER で束縛され、2^53 を超える値が REAL の列と丸めずに比べられる。IN は値の側に浮動小数点への変換が無い（簡易 DSL は浮動小数点の列と整数のリストの IN を型の検査が断る）ので掛からない。
  - ガード：`Dsl/SqliteMySql`（単位 sqlite-floating と網羅の単位 coverage-sqlite-floating-plain の整数 × 浮動小数点の原子・NOT NULL の bigint の列の double のリストの IN・網羅の単位の鏡の形＝double の列と int64 の型トークンのパラメータ 2^53+1）。直す前に列の側の比較の 5 件と値の側の 4 件、IN 側だけを外す mutation で IN の 4 件、値の側を外す mutation で 4 件が赤になることを確かめた。値の側は夜間の種（36・76）のパラメータの使い回しで見つかった。
- 整数の列と数の値：C# が広い型へ変換して比べる整数の列（式の木で列の側が decimal か元の型の範囲を含む整数の型への変換に包まれたもの。素の列・値を保つ変換・符号だけの変換）と比べる数（decimal と組み込みの整数の値）は、`IntegralDecimalComparison`（比較）と `BuildInClause`（IN の要素）が、変換をはがした手前の列の型の範囲（`ComparedIntegerRange`＝sbyte〜ulong。はがす変換が無いときは ulong の列だけが範囲を持つ）で、同じ判定 `BoundIntegerOfRange` に通す。範囲の中の整数は、decimal・ulong の値なら long で束縛し（long の上限を超える値は ulong の列の範囲だけが持ち、SQLite がその列に保存する同じビットの long で束縛する）、ほかの整数の値はそのまま束縛する。範囲の外の値と小数は SQL へ渡す前に C# の答えへ畳む（`==` は偽・`!=` は真＝NULL の行も含む・大小は floor・ceil の整数で比べるか、範囲の外なら `col IS NOT NULL` か偽・IN は当たらない要素を外す）。値が左の比較は演算子を入れ替えてから同じ規則に掛ける。IN の要素の型が object の並びで列を object へ包んだ形（`(object)(decimal)x.Id`）は、包む変換（箱・上への変換・NULL 許容の持ち上げと外し＝`StripTransparent`）をはがしてから範囲を読む（要素の型の判定と同じはがし方）。
  - 理由：Microsoft.Data.Sqlite は decimal を TEXT で束縛し、SQLite は INTEGER の列と比べる TEXT のうち int64 の整数でない綴り（小数部つき・範囲の外）を REAL として読み、INTEGER と REAL を丸めずに比べる。ulong は同じビットの long で束縛するので、long の上限を超える値は負の数と比べられる。外すと、`(decimal)x.Id != -9223372036854775809m` が long の下限の行を落とし、2^53 を超える整数の間の小数や小数部つきの綴りの整数（`9999999999999999.0m`）が隣の行に当たり、符号だけの変換の CASE の式（アフィニティを持たない）と TEXT の値が等しくならず、`(uint)x.Id > 9223372036854775808ul` がどの行にも当たる。object へ包む変換をはがさないと、object の並びの long の下限の 1 つ下の要素が long の下限の行に当たる。
  - ulong の列：手書きの `[Column]` の ulong のプロパティの列と ulong を持つ値オブジェクトの列（`ComparedIntegerRange` が値オブジェクトの中の型 `ValueObjectValueType` で範囲を読む）は、SQLite が同じビットの long で保存するので、順序比較と、浮動小数点へ変換して比べる形（`AsFloatingColumn`。REAL へ直すと long の上限を超える値が負の数になる）を名指しの `NotSupportedException` で断る（`IsUnsignedLongOperand`）。等値・IN は同じビットどうしで比べるので C# と同じ答えになり、断らない。並び替え（`ToColumn`）は、long の上限を超える値（負の long）が後ろに来るよう 1 つの CASE の式（`UnsignedOrdering`）を書く。1 つの式なので向きの接尾辞と同じキーの 2 本目を外す判定はそのまま効き、どの段も REAL へあふれない（docs の code-generation の符号なしの段落）。外すと、ulong の値オブジェクトの列の範囲の外の値が範囲の中の値として束縛され、`OrderBy(x => x.Huge)` が long の上限を超える行を先頭に並べる。
  - 束縛の守り：SQLite の `AddQueryParameter` は long の上限を超える ulong の値を名指しの `NotSupportedException` で断る。例外は比べる列が decimal（値オブジェクトの中の型を含む・`IsDecimalColumn`）のときで、値を decimal へ直して列の束縛で渡す（SQLite は TEXT の decimal を REAL として比べるので、2^64 の近くで下の桁だけが違う値は等しくなる。docs の既知の割り切り）。翻訳器は整数の列と比べる整数を long へ直して渡すので、ほかの列では製品の経路から届かず、届いたときに負の数へ折り返して束縛せずに止める。外すと、decimal の列と比べる long の上限を超える ulong の値の条件が `NotSupportedException` で止まる。
  - ガード：`table:TranslatorParityPredicates`（行 `bigint-column-value-left-*`・`int-key-sign-cast-equals-decimal-sign-boundary`・`bigint-column-boxed-decimal-array-contains-long-edges`・`bigint-column-decimal-array-contains-long-edges`・`ulong-beyond-long-*`・`ulong-value-*`・`long-value-int-column-*`・`decimal-column-ulong-value-*`）・`GeneratedRuntime/TranslatorParityBindings`（必ず含む行 `p1-*` と、値のプールの水準 below-type-min・beyond-double-fraction・near-long-max-fraction）・`table:TranslatorConversions`（行 `bind-ulong-beyond-long-*`＝束縛の守りと decimal の列・decimal の値オブジェクトの列の例外・`column-implicit-widening`・`ulong-column-*`＝手書きの ulong のプロパティの列の順序比較・浮動小数点への変換の拒否と等値の同じビットの束縛と符号なしの並び替え・`ulong-vo-column-*`＝ulong の値オブジェクトの列の同じ形）。mutation 実証済み（範囲の中の整数を long で束縛しない〔列が左・値が左〕・小数の `==`・`!=` を NULL の行を外す形にする・floor と ceil の入れ替え・IN の要素・範囲の外の上下・uint の範囲を int の範囲にする・範囲の判定を外す・decimal の値を long で束縛しない・ulong の値を long で束縛しない・IN の範囲の判定を外す・束縛の守りを外す・ulong の列の順序比較を断らない・IN の要素の範囲を object へ包む変換をはがさずに読む〔object の並びの行だけが赤〕・浮動小数点へ変換する ulong の列を断らない・浮動小数点へ変換する整数の列を全部断る・値オブジェクトの中の型で範囲を読まない・符号なしの並び替えを書かない・すべての列に書く・decimal の列の例外を外す・decimal の値オブジェクトの腕を外す・decimal の列へ同じビットの long で渡す、の各回で赤）。
- ガード：`TranslatorParityAdoSqliteRuntimeTests`（述語の表 `TranslatorParityPredicateRows` を実 SQLite で C# の意味論と突き合わせる）。mutation 実証済み（`.Date` と時差の分岐・空と空白の判定）。
