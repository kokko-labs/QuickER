# QuickER.Runtime の詳細：生 SQL・無制限バイナリ列・値の型変換

索引は `src/QuickER.Runtime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 生 SQL バインダ

- 生 SQL の束縛は `RawSqlMapper.BindParameters` の 1 つだけで、QuickER 版の実行器（SQL Server・SQLite）・Save フックの文脈の `ExecuteSqlAsync`・EF Core 版の生 SQL が通す（方言の実行器に写しを置かない）。写しを置くと、展開の規則と SQL Server の型の規則が実行器ごとに割れる。
- コレクション値は `@名0,@名1,...` へ IN 展開する。置換は SQL の中のパラメータのトークン（`@` と、どの文字体系の文字・結合文字・数字・連結の記号・`$`・`#` が続くもの。前に識別子の文字か `@` があればトークンでない＝`ParameterToken`）を 1 回だけ走査し、名前が序数で一致するトークンだけを置き換え、書き込んだ文字は読み直さない。
  - 右の境界が無いと `@名Min` を、左の境界が無いと `@@ROWCOUNT` のようなシステム変数の末尾を置換して SQL が壊れる。境界を ASCII に限ると、`@状態名` のように非 ASCII の文字が続く名前の先頭を置換して壊れる。
  - 展開の名前は、プロパティ名・SQL に書いたトークン（`DECLARE @名0` の変数）・先に決めたほかの展開の名前のどれとも重ならない前置き（`名`・`名_`・`名__`…・大文字小文字を区別せずに比べる＝`ExpansionPrefix`）で作る。重ねると、兄弟のコレクション `@名1` の展開・同じ名前のスカラー・SQL の変数を展開が上書きするか、同じ名前のパラメータが 2 つになる（11 要素以上で `@名10` が別の展開とぶつかる）。
  - ガード：`table:NamedQueryRawSql`（行 `raw-sql-in-expansion-keeps-prefixed-names-and-system-variables`・`raw-sql-in-expansion-keeps-sibling-expansion-names`・`raw-sql-in-expansion-with-non-ascii-name`・`raw-sql-in-expansion-scalar-shares-expansion-name`・`raw-sql-in-expansion-avoids-sql-local-variable`）。境界の行は SQL Server の生成物だけが持つクエリ `GetByIdsBoundaryRaw`（`UniquenessSqlServerFixture`・`... IN (@rowcount) AND [order_id] >= @rowcountMin AND @@rowcount >= 0 ...`）を実 SQL Server で流し、左右どちらの境界を外しても SQL Server が SQL を断ってその行だけが赤になる。前置きの回避を外すと兄弟とスカラーの行、境界を ASCII に戻すと非 ASCII の行、SQL のトークンを予約から外すと SQL の変数の行が赤（mutation 実証済み）。
- 方言ごとの違いは、コアの型がドライバを参照できないので、コマンドとパラメータの型の名前で見分ける。
  - Oracle（`OracleCommand`）：`BindByName` を真にし、パラメータの名前に目印を付けず、SQL に名前が現れない引数は渡さない（大小無視）。目印は `:名前`（`OracleParameterToken`）で、`'…'`・`q'[…]'`・`"…"`・`--`・`/* */` は飛ばす。`@` は読まない（データベースリンク）。位置で結ぶ既定へ戻すと、引数の順が SQL と違うだけで黙って違う行を返すか更新し、現れない引数を渡すと ORA-01006 で断られる。
  - SQL Server：null の値の宣言の型が `byte[]`（値オブジェクトの中の型・一覧の要素の型も）なら `varbinary(max)` で束縛する（`IsDeclaredAsBytes`）。外すと null が `nvarchar` になり、バイナリの列へ暗黙に変換できずに断られる。
  - SQLite：`long` を超える `ulong`（元の型が `ulong` の列挙も）は `NotSupportedException` で断る（`RefuseUnsignedBeyondLong`）。渡すと負の数として比べる。
- 引数と射影のプロパティは、引数は読めるもの・射影は書けるものに絞ってから、同じ名前は最も派生した側だけを使う（`WithoutHidden`）。絞る前に選ぶと、読み取り専用で隠した基底の書けるプロパティが空のまま残る。
- 結果に同じ名前の列が 2 つあれば先の列を使い、綴りがちょうど同じ列を大小だけ違う列より優先する（`FirstOrdinal`）。射影の `RawSqlMapper` とエンティティの `EntitySaveMetadata` は別のアセンブリなので写しを持つ（片方だけ変えない）。割れると、同じ SQL の答えがエンティティと射影・方言で違う。
- ガード：`RawSqlBinding*RuntimeTests` が行の表 `RawSqlBindingRows`（影響の地図の名前 `table:RawSqlBinding`）を 7 つの実装先で流す・`table:RawSqlCommand`（ドライバのコマンドの形。Docker なし）・`BackendParityRuntimeTests` のシナリオ `blob-raw-sql-entity-retrieval`（除外した列の同じ名前）。
- SQL Server の値の型は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」の生 SQL の項。
- テキスト置換なので、文字列リテラル / コメント内の同名も置換される（docs に明記）。
- 空リストは `(NULL)` 展開で、`IN` は不一致（正）、`NOT IN` は全行 UNKNOWN で「全件除外」になる。空なら SQL を分岐する（docs に明記）。
- 生成前の静的検証（`RawSqlAnalyzer`）は生成器側の規則。

## 無制限バイナリ列の除外

利用者向けの意味論は `docs/code-generation-columns.md`（.ja）の「無制限バイナリ列の除外」節。
`ExcludeUnboundedBinaryColumns`（CLI `--exclude-unbounded-binary-columns`・GUI チェック）は、`varbinary(max)` / `image` / 長さ宣言なし BLOB / `bytea` 等の無制限バイナリ列を、QuickER 版 Repository の SELECT / UPDATE 対象から外す。

### 判定と列集合

- 判定は宣言ベースで、プロバイダの型マッパー（`CSharpTypeInfo.IsUnboundedBinary`）が行う。`varbinary(max)` / `image` / 長さなし BLOB は真、`rowversion` / `timestamp` / `binary(n)` / `varbinary(n)` は偽。
- 生成 Entity のプロパティへマーカー属性 `[UnboundedBinaryColumn]` を刻み、除外列一覧は Info 診断で通知する。
- ランタイム（`EntitySaveMetadata`）は属性をリフレクションで読み、列集合を分割する。
  - INSERT / BulkInsert は全列（初回書き込みで blob を渡せる）。
  - SELECT は縮小列（除外列は未取得状態＝nullable は null・非 nullable は空配列）。
  - UPDATE は縮小列（除外列に触れず既存 blob を温存）。
- 除外列に「null でも空でもない」値を残したまま UPDATE / SaveAsync（グラフカスケード）/ InMemory 更新 / リモートクライアント送信を試みると `InvalidOperationException`。サイレントなデータ取りこぼしを防ぐ。除外列の更新は生 SQL `ExecuteSqlAsync` へ誘導する。
  - 守りが見るのは保存が更新する行だけで、削除する行の下の Updated の子（保存は更新しない）は見ない。リモートのクライアントの送信前の守り（`GuardUnboundedBinaryOnSave`）も同じに Removed の行で止まる。見ると、直結が通す保存をリモートだけが断る。ガード：`BackendParityRuntimeTests` のシナリオ `blob-guard-skips-updated-child-under-removed-parent`・`blob-guard-skips-updated-child-under-removed-parent-without-cascade-delete`（更新する行そのものの守りは `blob-excluded-columns-read-and-write-guard`）。mutation 実証済み（Removed で止めないと 2 行がリモートの 2 実装先で赤・Updated の行も見ないと `blob-excluded-columns-read-and-write-guard` が赤）。

### EditModel / Mapper

- EditModel / Mapper は除外列へ rowversion とほぼ同じ規則を適用する。
  - 常時必須にはしない（`IsRequired` へ `IsExcludedUnboundedBinary`〔オプションとの AND 済みフラグ。正本は BuildEditModelProperty / BuildValueObjectEditModelProperty〕を AND）。
  - Mapper の `ApplyToEntity` は、入力が非 null のときだけ代入する（未入力は初期化子のまま＝未取得状態を維持し、`IsUnset` ガードを素通りして UPDATE が既存 blob を温存）。
  - さもないと、VO 有効 × NOT NULL 除外列（初期化子 `= null!`）で「通常フェッチ→通常列だけ編集→保存」が必須エラーと `?? throw` の 2 段で必ず落ちる。
  - 帰結：Mapper 経由では NULL 許容除外列を NULL へ戻せない（生 SQL / `Write{列}Async(null)` へ誘導）。
- NOT NULL の除外列は新規行（RowState=Added）でのみ必須にする（`IsRequiredWhenAdded`＝列テーブルの独立フラグ）。
  - VO×NOT NULL では null の INSERT は DB の NOT NULL 違反で必ず落ちる。正当な 2 段方式（INSERT→Write）は空の値（VO は `Create([])`・非 VO は空配列＝初期値で自然成立）を入れる形でしか成立しないので、この検証は DB 行き確定の null だけを列名つきで止め、正当な経路を塞がない。
  - 判定は基底 ValidateSelf ループの `IsRequired || (IsRequiredWhenAdded && RowState==Added)`。Added を抜けた行の必須エラーは else 枝の `ClearRequiredError` が取り下げる。
  - ガード：`CodegenCaseTests` の行 `exec-excluded-binary-required-when-added-*`、`BinaryColumnEditModelAdoSqliteRuntimeTests`（2 段方式の実測）。
- WithUnboundedBinary 取得後の Mapper 経由保存が UPDATE ガードで拒否されるのは設計どおり。組合せは `BinaryVoFixture` ＋ `BinaryColumnEditModelAdoSqliteRuntimeTests` が固定する。

### 取得・実装先ごとの扱い

- 生 SQL のエンティティ取得は縮小列が必須だが、SELECT に除外列を含めれば opportunistic にマップされる。名前付きクエリの DSL 射影が除外列を参照していれば、サーバー側刈り込み SELECT に含まれ値が取れる（WHERE 参照も可）。
- EF Core（DbSet 経由）は非適用（EF Core の列選択は EF Core の責務なので全列読み書き）。
- InMemory は読み取り・更新・射影で同じに動く：読み取り複製の除外列 strip・更新ガード・射影は完全クローンから。更新は除外列の blob を温存する（`src/QuickER.Runtime.InMemory/CLAUDE.md`「無制限バイナリ列（インメモリ）」）。
  - NOT NULL は検査しない（docs のインメモリの節「実 DB との既知の乖離」）。NOT NULL の除外列への Stream の `Write{列}Async(id, null)` と、NOT NULL の列が null の行の挿入・グラフ保存は、DB が断るのにインメモリは保存する。実装先の一致はこれを受け入れた手の差（NOT NULL の列への null の書き込み）として、インメモリだけをその手から後の比較から外す。ガード：`GeneratedRuntime/Parity`（行 `not-null-stream-set-null-excluded-blob-is-refused`・`not-null-insert-null-thumb-is-refused`・`not-null-insert-null-amount-is-refused`）。
- 読み取りオプトイン `SqlQuery<T>.WithUnboundedBinary()`（`SqlQueryPlan` の bool フラグ。API は常時生成・除外列なしは no-op）で、呼び出しごとに blob 込みで取得できる。
  - ON かつ Include なしのとき、SQL Server も SQLite も全列プレーン SELECT。OFF の Include なしの取得も縮小列のプレーン SELECT。SQL Server で FOR JSON を通るのは Include のある取得だけ。
  - InMemory は strip なしの完全クローンを返す（RowState=Unchanged の正当なエンティティ）。EF Core は元々全列のため no-op。
  - Include との併用は終端で `InvalidOperationException`（両順序を BuildPlan で検出）。
  - 効果はエンティティ形の取得（ToListAsync / FirstOrDefaultAsync）と射影のフォールバック経路（列抽出不能なセレクタ）。件数・存在確認・刈り込みが成立する射影には影響しない。取得後の除外列更新は既存 UPDATE ガードで throw する（生 SQL へ誘導）。
- VO・マルチターゲット・EF Core・InMemory・リモートと直交する。双方向同期とも併用可（行の転送からは外れ、`SyncOptions.IncludeUnboundedBinary` のときだけ列単位でコピーされる。`src/QuickER.Runtime.Sync/CLAUDE.md`「無制限バイナリ列」）。

### Stream アクセサ

- 除外列ごとにストリーミング Stream アクセサ `Read/Write{Column}Async`（＋ファイル糖衣 `Read/Write{Column}ToFile/FromFileAsync`）を追加生成する（`GenerateRepositories && ExcludeUnboundedBinaryColumns` かつ除外列があるときのみ）。O(チャンク) で、blob 全量をメモリに載せない唯一の手段。
- 契約の挿入先はリモート契約の有無で変わる。OFF なら全機能面 `I{Entity}Repository`。ON（GenerateRemoteContracts / Services）ならリモート面 `I{Entity}RemoteRepository` へ移設する（全機能面はリモート面を継承するので純粋に追加的。ファイル糖衣の `this` 対象も追従）。ランタイム共通の基底 `IRemoteRepositoryCore` には載せない（エンティティ固有のため per-entity 面のみ）。
- 契約・薄い委譲実装（QuickER 2 方言＋InMemory は固定 infra のエンジンへ委譲。列名は `EntitySaveMetadata` 経由で焼き込まない）・EF Core 版 Repository は `NotSupportedException`・ファイル糖衣は拡張メソッド静的クラス（Stream 版へ 1 行委譲）を `CSharpGenerationModelBuilder.BinaryStream.cs` が整形済みブロックとして組み立てる。
- エンジンの細部は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「無制限バイナリ列のストリーミング」と `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」。
- `CanSeek` でない Stream は `length` 必須（方言中立に統一。欠落は `ArgumentException`）。
- Stream はちょうど `length` バイトを返さなければならない。`UnboundedBinaryColumns.ResolveWriteLength` がシーク可能な Stream の残りと違う明示の `length` を断り、エンジンは Stream を `UnboundedBinaryColumns.WithExactLength` 越しに読む（SQL Server は SqlParameter へ渡す値・SQLite は blob へのコピー元・インメモリは MemoryStream へのコピー元）。外すと、SQL Server は `length` を無視して Stream の中身をすべて保存し、SQLite は先に確保した zeroblob の残りを 0 で埋めたまま true でコミットする（どちらも例外にならない）。
- `source=null` で SET NULL、行なし / NULL は false。INSERT 専用メソッドはなく「INSERT→Write の 2 段」。楽観排他はスコープ外。
- 列を名前で受ける書き込み（Save フックの After の `WriteBinaryColumnAsync`＝QuickER 版の 2 方言とインメモリ、インメモリの Stream アクセサの土台）は、列を `EntitySaveMetadata.ExcludedColumnByPropertyName` の 1 か所で引き、除外した無制限バイナリ列でない列と知らない列を `ArgumentException` で断る。除外していない列へ書くと、保存の UPDATE が書く列を生の文で書き換え、インメモリは版を進めずに値を変える。同期のエンジンの行を読み書きする口（`SqliteLocalRowStore` の `ReadBinaryLengthAsync`・`ReadBinaryAsync`・`WriteBinaryAsync`）も同じ 1 か所で引く。除外列を出さない構成のその口のスタブ（`EntitySaveMetadata` の引き方を持たない）は、同じ断りの文を写した `ArgumentException` を返す（文を共有するための公開の工場は足さない）。
- リモート時の HTTP でのストリーミング転送は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「バイナリ転送エンドポイント」。
- ガード：`BinaryColumn{AdoSqlite,EfCoreSqlite,RemoteAdoSqlite}RuntimeTests`・`BinaryColumnInMemoryRuntimeTests`（WithUnboundedBinary の取得・Include 併用例外・取得後 Update ガード・Stream の往復 / SET NULL / 行なし / 非シーク length 必須 / ファイル糖衣）、`BinaryColumnAdoSqlServerRuntimeTests`、実装先の一致のシナリオ `blob-stream-contract`（QuickER 版〔SQLite〕・インメモリ・リモート）、`BinaryColumnRemoteAdoSqliteLengthRuntimeTests`。列の断りは実装先の一致のシナリオ `hook-after-write-binary-to-non-excluded-column-is-refused`・`hook-after-write-binary-to-unknown-column-is-refused`。mutation 実証済み（QuickER 版のエンジンとインメモリのフックの context の引き方を 1 つずつ断らない引き方に戻すと、どちらも 2 シナリオが赤）。インメモリの Stream の土台（リポジトリの protected の `WriteUnboundedBinaryColumnAsync`）は、生成の Stream アクセサが除外列の名前（`nameof`）だけを渡すので公開の口からは届かず、実装先の一致のシナリオ `blob-protected-write-by-property-name-refuses-non-excluded-column`（手書きの部分クラスの `IOrderBinaryColumnByNameWriter` が protected を直接呼ぶ。QuickER 版〔SQLite〕とインメモリ）が守る（引き方を戻すとこのシナリオだけが赤）。

## ドライバが返した値の型変換

- ドライバが返した生の値の型変換は `Convert.ChangeType` 単独に任せない。`TimeSpan` / `Guid` / `DateTimeOffset` / `DateOnly` / `TimeOnly` は `IConvertible` を実装しないので、これらを TEXT で返すドライバ（Microsoft.Data.Sqlite は 5 種すべて TEXT 格納）では、値の中身に関係なく必ず `InvalidCastException` になる。SQL Server の ADO は型付きで返すので型一致で素通りし、単体テストでも露見しない。
- 共有変換は `RawValueConverter.ConvertRaw`（Core パッケージ収載）。次の経路が通る：
  - 値オブジェクトの再ラップ（`SqlValueObjectActivator.ResolveFactory`）。
  - 生 SQL スカラー（`RawSqlMapper.ConvertSingleValue`）。
  - 生 SQL 射影 DTO（`RawSqlMapper.CoerceProjectionValue`）。
  - EF Core 版の生 SQL のエンティティ取得（`EntitySaveMetadata.SetColumnValue` の EF Core のスコープ＝`ef_core` かつ SQLite の QuickER 版 Repository を同居させない構成。値オブジェクトでない列を `ConvertRaw` へ通す）。
  - 同期のキーのテキストの読み取り。
  - EditModel の入力欄（`EditModelBase.TryParseInput`）の `TimeSpan` と `IPNetwork`（`ConvertInput` を通す。ほかの型は型の `TryParse`）。EditModel だけの構成でも `RawValueConverter` を出力する。
  - 方言エンジン側の `EntitySaveMetadata.CoerceScalar`（SQLite 専用・素の列用）も `ConvertRaw` への委譲。変換失敗だけを SQLite の文言の `InvalidOperationException` へ包む。
- 列挙型と、ドライバが `DateTime` / `TimeSpan` で返す `DateOnly` / `TimeOnly` も `ChangeType` の手前で扱う。列挙型は `Type.GetTypeCode` が基底の整数型を返すので、`ConvertInput` の数値の解析より前に分岐する。時刻を持つ `DateTime` と 1 日の範囲外の `TimeSpan` は、切り詰めずに拒否する。
- 外から来た値（`ConvertInput`＝値オブジェクトの `TryCreateFrom`・`ReadCell`）だけは、整数の型（列挙を含む）へ小数部のある `double`・`float`・`decimal`（NaN・無限大を含む）を丸めずに `FormatException` で断り、`TryCreateFrom` が変換不能のエラー 1 件にする。整数の値（表計算の数値セルの `2.0`）は通す。判定は共有の `HasFractionalPart` 1 つで、`ConvertCore` の最後の `ChangeType` の前と列挙の腕（`ConvertEnum`）が通す。`ConvertRaw`（DB から来た値）は今の丸めのまま。ガード：`table:ValueObjectScenarios`（行 `readcell-*-rejects-*`・`readcell-*-from-whole-*`・`readcell-decimal-accepts-*`・`convertraw-int-from-fractional-double-still-rounds`・`convertraw-enum-from-fractional-decimal-still-rounds`）
- `ConvertRaw`（DB から来た値）だけは、日時の TEXT を `AdjustToUniversal`（オフセットつきは UTC・なしは Unspecified）で読み、16 バイトの `byte[]` を `Guid` として読む。Microsoft.Data.Sqlite の `GetDateTime` / `GetGuid`（GetById・GetAll の速い読み取り）と同じ読み方にそろえる。外すと、同じ格納値が `Query()`・値オブジェクトの再ラップ・生 SQL では Local の日時になり、BLOB の Guid は読めない。`ConvertInput` は人が書いた値なので対象外。
- 文字列から別の値に読めてしまう形は、`ConvertRaw` と `ConvertInput` のどちらも `FormatException` で断る。黙って違う値にすると、保存した後では元の値が分からない。
  - `TimeSpan`：日の区切りが無く、時が 24 以上の形（`30:10:00`）。.NET は 30 日と 10 時間と読む。日を付けた `1.06:10:00` と、コロンの無い日の数は通す。
  - `IPNetwork`（`cidr`）：ネットワークの外のビットが立った形（`10.0.0.1/8`。.NET の版で答えが割れる）と、アドレスを縮めた形・8 進の形（`1/32`・`010.0.0.0/8`）。
- 時差の書かれていない日時を `DateTimeOffset` として読むとき、`ConvertRaw` は UTC とみなす（EF Core 版のドライバと同じ。SQL の `CURRENT_TIMESTAMP` は UTC を書く）。`ConvertInput` は、人が書いた値なので実行する PC の時間帯とみなす。日付のセル（`DateTime`）も同じで、`DateTimeKind.Utc` だけは時差 0。
- `IPAddress` と `IPNetwork` を JSON で運ぶ変換は `NetworkJsonConverterFactory` の 1 つで、`ToJson`・`Clone`・リモートの設定が同じものを使う。外すと、直列化器が公開のプロパティを書き、`Clone()` の `cidr` が黙って `0.0.0.0/0` になり、`inet` は `SocketException` になる。読むときは上の `cidr` の決まりを通す。
- ガード（文字列の形・時差・JSON）：`ValueConversionGridTests`・`ValueConversionGridCoverageTests`（型マッパーが返す型の全部と 2 方向）・`JsonRoundTripTests`・`ValueConversionAdoSqliteStoredTextPlainRuntimeTests`・`ValueConversionAdoSqliteStoredTextRuntimeTests`・`ValueConversionEfCoreSqliteStoredTextPlainRuntimeTests`・`ValueConversionEfCoreSqliteStoredTextRuntimeTests`（時間帯は `LocalTimeZoneScope` で決めて流す）
- 行マッピング `SetColumnValue` は「VO は `Wrap`・それ以外は `CoerceScalar`」で分岐する（SQLite の値オブジェクトありの `MapEntityObject` は列ごとにこれを呼ぶ）。VO 有効時に無条件 `Wrap` にすると、`ISqlExecutor.QueryBySqlAsync<TEntity>` へ渡された手書きエンティティの素の列に格納値の文字列がそのまま渡り `ArgumentException` になる。
- 格納値を値オブジェクトが拒んだときは、どの読み取り経路でも列を名指しする。文言の正本は `EntitySaveMetadata.ColumnMappingFailure`（`InvalidOperationException`・内側が `ValueObjectValidationException`）。経路は 3 つ：`SetColumnValue`、速い読み取り（`BuildColumnAssign` の値オブジェクトの分岐が `Create` を式木の `TryCatch` で包む）、SQL Server の FOR JSON（`src/QuickER.Runtime.SqlServer/CLAUDE.md`「Include の無い取得と FOR JSON」）。
- ガード：`RawValueConverterTests`、`ValueConversionAdoSqliteRuntimeTests`（CI 常時。「値オブジェクトが拒む格納値はどの経路でも列名つきの例外になる」を含む）、`TranslatorParityAdoSqliteRuntimeTests.RawSqlEntity_MalformedStoredText_ThrowsInvalidOperationWithFormatInner`、`EfCoreRawSqlValueConversionTests`、`IncludeGraphAdoSqlServerRuntimeTests`。mutation 実証済み。
