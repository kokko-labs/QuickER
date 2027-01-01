# QuickER.Runtime.SqlServer

SQL Server 方言エンジン（QuickER 版 Repository の ADO 実装）の固定コードの規則。
方言に依らない共通の規則は `src/QuickER.Runtime/CLAUDE.md` にある。

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。詳細はこのファイルの下の節にあり、ガードも詳細の側に書く。

### パラメータと書き込み
- **SqlParameter は `[SqlColumnType]` 由来の明示型にし（文字列 Size は固定にしない）、WHERE の値は列の型に入るときだけ列の型で束縛する（`QueryValueFits`）**：サイレントなデータ破損。入らない値を列の型で束縛すると、整数・decimal・money・date・datetime・smalldatetime・varchar の列で、切り捨て・丸め・`?` で誤った行を返すか例外になる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」
- **SQL Server の保存とキーの WHERE は、Unicode でない列（varchar・char・text）へ ASCII の外の文字を含む値を送るときだけ `nvarchar` で束縛する**：列の型のままだと SqlClient がデータベースの既定のコードページで書き、照合順序の違う列が持てる文字まで `??` で保存されてキーも引けない。いつも `nvarchar` にすると `SQL_` の照合順序の索引が scan になる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」
- **SQL Server の BulkInsert は `CheckConstraints` と `KeepNulls` を常時付け、`BulkCopyTimeout` に接続の `CommandTimeout` を渡す**：FK / CHECK を通す非対称、NULL へ既定値が入る差、常に 30 秒で打ち切られる差。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「BulkInsert のオプション」
- **SQL Server の BulkInsert は SqlBulkCopy へ渡す値をサーバーの形へ直し（小数秒の丸め・超えた分の切り詰め）、小数秒の桁は datetime2・time・datetimeoffset の列にいつも出す（パラメータの束縛には当てない）**：外すと SqlBulkCopy が小数秒を切り捨てて InsertAsync と違う値を保存し、空白だけの超過でコピー全体を断る。桁を出さない列は `datetime2(0)` と区別できない。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlBulkCopy へ渡す値をサーバーの形へ合わせる」
- **版は `OUTPUT` 句でなく書き込みと同じトランザクションの SELECT で読み戻し、行数は出力パラメータの `@@ROWCOUNT` で読み、自分でコミットする呼び出しだけを `XACT_ABORT` の TRY で包み、保存の記録（`GraphSaveOperation.Version`）に控えてコミット後に適用する**：OUTPUT 句はトリガーのある表で Msg 334 で断られ、`RecordsAffected` はトリガーの行まで数え、包まないと読み戻しの前に他者が版を進め、コミット前に適用するとロールバック時に幻の版が残る。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「行バージョンの読み戻しと版の回収」
- **グラフ保存が書く前に読む行（版のある行の更新と削除・全件必須の削除）は、`UPDLOCK` を付け、どの保存も同じ順（参照される表から・表の中は主キーの順）で読み、最初に書く行も含める**：どれかを外すと、同じ行を逆の並びで渡した 2 つの保存がデッドロックになる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「書く前の読みとロックの順」

### 読み取りと条件の比較
- **Include の無い取得は FOR JSON でなく `MaterializeRootsAsync` で読む。Include のある取得の float / real は `CONVERT(…, 3)` で書き、NULL は resolver modifier で既定値へ戻す**：FOR JSON は float を 16 桁に丸め NULL をキーごと落とし、`GetAllAsync` と値が食い違う。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Include の無い取得と FOR JSON」
- **Include のある取得（FOR JSON）の ORDER BY の素の列名は `JsonQueryPlanner.RootAlias` で修飾し、SqlBulkCopy の列の対応付けは `[` で始まる列名だけをもう一度角括弧で包む**：修飾しないと ORDER BY が選択リストの別名に結び付いて float の列を文字列の順に並べ（Take・Skip で違う行）、包まないと `[memo` の列の一括挿入が対応付けを外して失敗する。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Include の無い取得と FOR JSON」「BulkInsert のオプション」
- **空・空白は `DATALENGTH` と `NOT LIKE` で判定し、LIKE パターンは可変長形で束縛する**：`= ''` が末尾の空白を無視し、固定長で束縛するとパターンが空白で詰められる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「式の翻訳（SQL Server）」
- **バイナリの `==`・`!=`・IN は長さ（`DATALENGTH`）も比べて翻訳し、比べる値を可変長（`varbinary`）で束縛し、長さを宣言した列と比べる値は束縛の前にその列へ保存したときの値へ直す**：SQL Server は末尾の 0x00 だけ違う値を等しいとみなすので、外すと `0x01` の条件が `0x0100` の行に当たる。固定長の型で束縛すると値が 0x00 で詰められて長さの比較が効かない。保存したときの値へ直さないと、`binary(n)` の列へ書いた短い値（キーを含む）と、`varbinary(n)` の列へ書いた超えた分が 0x00 だけの値が書いた値で見つからない。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「バイナリの比較」
- **`time` の列と範囲の外の TimeSpan（負の値・1 日以上）の比較は、翻訳器が C# の答えの条件へ畳む。範囲の中の値は `col op @p` のまま**：外すと SqlClient が `time` のパラメータを送れず `OverflowException` になり、C#・インメモリ・ほかの DB と割れる（SQL Server に `time` の列とそのまま比べられるほかの型は無く、束縛では直らない）。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「time の列と範囲の外の TimeSpan」

## SqlParameter の明示型

- 生成ランタイムの SqlParameter は `[SqlColumnType]` 属性由来の明示型にする。
- 文字列 Size の「宣言長超過なら値長」ガードを固定 Size にしてはいけない。サイレントなデータ破損を招く。
- 保存とキーの WHERE の値（`AddColumnParameter`）は、Unicode でない列（varchar・char・text）へ ASCII の外の文字を含む値を送るときだけ `nvarchar` で束縛する（4,000 字を超えれば max。判定は `QueryValueFits` と同じ `HasNonAsciiText`）。
  - 理由：SqlClient は varchar の値を接続（データベース）の既定の照合順序のコードページで書くので、照合順序の違う列（Japanese_CI_AS・UTF-8 など）が持てる文字まで `??` で保存され、キーも引けない。`nvarchar` ならサーバーが列のコードページへ変換する。
  - ASCII だけの値を列の型のまま送るのは、索引の seek を保つため。`SQL_` で始まる照合順序の varchar の列は、`nvarchar` の値と比べると列の側が変換されて scan になる（Windows の照合順序は seek のまま）。
  - 列のコードページに無い文字のキーは `?` で保存され、`nvarchar` の WHERE では元の文字で引けない（決めた仕様）。varchar で比べると、同じく `??` になる別のキー（日本と中国）が同じ行に当たる。
  - 列の長さを超えた分が全角の空白の値は、列のコードページで半角の空白になる列（1252）でだけ落ちて保存され、その文字を持つ列（Japanese_CI_AS）では断られる。BulkInsert はどちらでも断る。
  - EF Core 版は `IsUnicode(false)` の列へ既定のコードページで送るまま（docs の `code-generation-backends`。台帳の Pending）。
  - ガード：`table:SqlServerTextParameter`（パラメータの形。Docker なし）・`table:SqlServerCodePageText`（書く口とキーの引き当て。実 SQL Server）。
- 式の翻訳の WHERE の値（`EntitySaveMetadata.AddQueryParameter` → `AddQueryColumnParameter`）は、値が列の SQL の型にそのまま入るときだけ列の型で束縛し、入らないときは値の型で束縛する（判定は `QueryValueFits` の 1 か所・値そのもので見る）。
  - 入らない値：整数の列（tinyint・smallint・int・bigint）と整数でない数・範囲の外の整数、整数の列とすべての float・double の値（整数ちょうどでも入らない）、real の列と単精度で正確でない double（float へ変換して戻すと値が変わるもの＝0.1・float の範囲の外・非正規化数）、decimal(p,s) の列と末尾の 0 を除いた小数の桁が s を超える値・整数部の桁が p−s を超える値、money・smallmoney の列と型の範囲（money は ±922,337,203,685,477.5807〔下限は .5808〕、smallmoney は ±214,748.3647〔下限は .3648〕）の外の値・小数が 4 桁を超える値、date の列と時刻つきの DateTime、datetime の列と列が読み戻せない値（下の datetime・smalldatetime の項）、smalldatetime の列と分ちょうどでない値・範囲（1900-01-01 00:00〜2079-06-06 23:59）の外の値、Unicode でない文字列の列（varchar・char・text）と ASCII の外の文字を含む値。ほかの型と null は列の型のまま。
  - 理由：比較の値が列の型に入らないことがある（C# は整数の列を double・long へ拡大して比べる。手書きの LINQ の `x.Tiny < 300`・簡易 DSL の `qty < 1.5`・int の列と long のリストの IN）。列の型で束縛すると SqlClient かサーバーが値を先に変換し（切り捨て・丸め・`?` への置き換え）、C#・EF Core・インメモリと違う行を返すか、オーバーフローの例外になる。値の型で束縛すると、サーバーが列の側を変換して値のまま比べる。
  - 浮動小数点：C# は整数の列を float・double へ変換して比べ（float は 2^24・double は 2^53 を超える整数を丸める）、real の列を double の値と比べると列を double へ広げる。整数の float・double を整数の列の型で束縛すると正確に比べてしまい、double を real で束縛すると SqlClient が単精度へ丸める（float の範囲の外は TDS が断って例外）。値の型（real・float）で束縛すると、サーバーが型の優先順位で列の側を同じ型へ変換して C# と同じ答えになる。割れるのは decimal へ正確に変換できる値（1e8f・1e16 のように 10 進で短く書ける値）だけで、2^53 や 16777216f は decimal への変換で丸まり、もとから値の型で束縛されていた。ガード：`Dsl/SqlServer`（単位 sqlserver-floating と網羅の単位 coverage-sqlserver-floating-plain の float の列と double のパラメータ・整数 × 浮動小数点の原子と NOT NULL の bigint の列の double のリストの IN）。直す前の束縛で QuickER 版だけ 32 件が赤（EF Core 版は 0 件）、mutation で real の枝を外すと 21 件・整数の列の枝を外すと 12 件が赤になることを確かめた。
    - 手書きの LINQ で整数の列を float へ変換した側（`(float)x.Id`）は、翻訳器が列を `CAST(col AS real)` と書き、C# と同じく 2^24 を超える整数を単精度へ丸めてから比べる（`src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」。5XTB4）。
  - DateTime の値は datetime2 で束縛する（AddWithValue は datetime を選び、1/300 秒に丸める）。符号なし整数と sbyte の値は bigint（範囲の外は decimal）で束縛する（SqlClient はこの型を対応付けられず ArgumentException になる）。
  - インデックス：入る値は今までどおり列の型で束縛するので、列の側の変換は起きず、インデックスの使われ方は変わらない。入らない値だけ、サーバーが列の側を暗黙に変換し（CONVERT_IMPLICIT）、seek が scan になり得る（そうした比較は以前は誤答か例外だった）。
  - datetime2(n)・time(n) の列は、属性が小数秒の桁を持たず、値の精度のまま束縛されるので割れない（式の翻訳の表の行が回帰の網として持つ）。
  - datetime・smalldatetime：
    - datetime の列は 1/300 秒の刻みで値を持ち、SqlClient は 1 の位が 0・3・7 の整数のミリ秒で読み戻す（1 単位＝.003・2 単位＝.007）。C# は読み戻した値で比べる。列が読み戻せる値（範囲 1753-01-01〜9999-12-31 23:59:59.997 の中・1 ms 未満の端数なし・ミリ秒の 1 の位が 0・3・7＝`FitsDateTime`。BCL の `SqlDateTime` の往復と同じ集合）だけ列の型で束縛する。smalldatetime の列は値を分で持ち読み戻しも同じ値なので、範囲の中の分ちょうど（`FitsSmallDateTime`）だけ列の型で束縛する。
    - 入らない値は datetime2 で束縛する（`AddQueryColumnParameter` の DateTime の枝）。smalldatetime は値のまま。datetime は値を「その値以下で最後の読み戻す値＋1 ms」へ置き直す（`BetweenDateTimeReadBacks`・範囲の最初より前は値のまま・最後より後は .998）。判定と置き直しは別の関数（置き直しだけを外す壊し方を赤にできるようにする）。
    - 置き直す理由：互換レベル 130 以上のサーバーは datetime の列を datetime2 へ正確な刻み（.0033333・.0066667）で変換して比べ、130 未満は読み戻す値（.003・.007）で変換して比べる（実 SQL Server 2022 で 160 と 120 を実測）。値のまま送ると、読み戻す値と刻みの間の値（.0031・.0068）が 130 以上で C# と割れる。読み戻す値どうしは 3 ms 以上離れ、刻みの変換はどの互換レベルでも読み戻す値から 1/3 ms 以内なので、置き直した値は前後の読み戻す値（の変換）の間に必ず入り、等値は偽・順序は C# と同じになる。演算子を知らずに決まるので、EF Core のインターセプターにも同じ規則で写せる。
    - 外すと、列の型で束縛した値が SqlClient に丸められ（`== .004` が .003 の行に当たる・`smalldatetime == 03:04:10` が 03:04 の行に当たる）、範囲の外の値は `SqlTypeException`／`OverflowException` になる。
    - ガード：`table:TranslatorParityPredicates`（行 `legacy-*`＝図の probes の `legacy_at datetime`・行 `small-*`＝`small_at smalldatetime`。smalldatetime の秒は 29.998 秒以下を切り下げ 29.999 秒以上を切り上げるので、切り下げの行は 29.998 秒で書く）・`Dsl/SqlServer`（網羅の単位 coverage-sqlserver-legacy-datetime＝datetime と smalldatetime の列・行は読み戻せる値だけ・比べる値は刻みの外・窓・範囲の外）。mutation 実証済み（2 つの枝を外すと述語の表の 7 行と総当たりの失敗のキー 24 件、置き直しだけを外すと窓の 3 行とキー 4 件、smalldatetime の枝だけを外すと述語の表の `small-*` の 8 行〔分ちょうどの対照の行を除く〕が赤）。
  - 列名の無い値（日付部品 `CAST([at] AS date)` と比べる値・日付部品の IN の要素・符号だけの変換の折り返しの CASE と比べる値）は列の型を借りられないので `AddQueryParameter` の列名の無い腕へ落ち、DateTime の値を datetime2 で、符号なし整数と sbyte の値を bigint（`UnsignedAsSigned`）で束縛する（ほかの型は AddWithValue のまま）。符号なしの枝を外すと、`(uint)x.Id == 2147483648u` のような比較が SqlClient の ArgumentException で失敗する（ガード：`table:TranslatorConversions` の行 `bind-columnless-unsigned-as-bigint`）。外すと AddWithValue が datetime を選び、1/300 秒へ丸めて（その日の 1 tick 前が翌日の 0 時になる）1753 年より前の値で `SqlTypeException` になる。今の翻訳器で列名の無い比較は列そのものでない式だけなので、datetime の列の読み戻しの置き直し（上の項）とぶつからない。SQLite の同じ関数は AddWithValue のまま（Microsoft.Data.Sqlite は DateTime を文字列で束縛し、日付部品の SQL と同じ形で比べる）。ガード：`GeneratedRuntime/TranslatorParityBindings`（列の側の形の日付部品の行・台帳の項目 xb1 の証拠 date-part-value-bound-as-datetime2 は SQL Server の QuickER 版のセルで SqlClient のパラメータの型を見る）・`table:TranslatorConversions`（行 `bind-columnless-datetime-as-datetime2`・`bind-columnless-other-type-by-value`・`bind-column-datetime-keeps-column-type`＝コンテナなしで列名の無い腕の DateTime とほかの型・列名のある腕・SQLite の束縛の型を見る）。
  - 生 SQL のパラメータ（`RawSqlMapper.BindParameters`・`src/QuickER.Runtime/CLAUDE.md`「生 SQL バインダ」）も列を持たないので、列名の無い腕と同じ規則で、DateTime の値を datetime2・符号なし整数と sbyte の値を bigint（範囲の外は decimal）で束縛する（コレクションの要素も）。`RawSqlMapper` は方言に依らないコアの型で SqlClient を参照できないので、パラメータの型の名前（`Microsoft.Data.SqlClient.SqlParameter`）で SQL Server を見分け、符号なしの規則は `UnsignedAsSigned` の写しを持つ（片方だけ変えない）。外すと、DateTime が datetime へ 1/300 秒で丸められて 1753 年より前の値で `SqlTypeException` になり、符号なしの値が SqlClient の ArgumentException になる。datetime の列と datetime2 のパラメータは datetime2 の精度で比べる（docs の既知の割り切り）。ガード：`table:NamedQueryRawSql`（行 `raw-sql-datetime-parameter-binds-as-datetime2`・`raw-sql-unsigned-parameters-bind-as-bigint-or-decimal`。腕を 1 つずつ外すと対応する行が赤＝mutation 実証済み）。
  - EF Core 版は `SqlServerQueryParameterInterceptor` が同じ規則で decimal と money・smallmoney と非 Unicode の文字列と datetime・smalldatetime を束縛し直す（`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SQL Server のクエリのパラメータの型」。判定の写しを片方だけ変えない）。
  - ガード：`table:TranslatorParityPredicates`（`TranslatorParityPredicateRows` の行 `int-column-*`・`int-key-*`・`in-long-list-beyond-int`・`in-uint-list-beyond-int`・`decimal-*-beyond-scale`・`varchar-*`・`datetime2-scaled-*`・`time-scaled-*`）・`GeneratedRuntime/TranslatorParityBindings`（述語の表から移した行 `date-*-time-of-day`・`int-column-*-long-beyond-int`・`decimal-*-beyond-*`）・`Dsl/SqlServer`（形 `compare-*-literal-fractional`）。直す前の束縛で SQL Server の 13 行と総当たりの 4 件が赤になることを確かめた。
  - money・smallmoney：範囲は 10 の累乗の桁で表せないので、精度・スケールでなく型の端で判定する（`FitsMoney`）。入らない値を値の型で束縛しても、long の値（bigint）を含めてサーバーは正しく比べる（実測。money が型の優先順位で bigint より上でも桁あふれしない）。ガード：`Dsl/SqlServer`（網羅の単位 coverage-sqlserver-money＝列で型付けしたパラメータ・広い型トークン・int64 の型トークン・リテラル・IN と NOT IN の原子 1 つずつのクエリ KM* と合成のクエリ）・`table:TranslatorParityPredicates`（行 `int-column-*`・`decimal-*-beyond-scale`・`varchar-*`・`legacy-in-mixed`・`small-in-mixed`）。直す前に赤になる組と mutation（分岐を外すと QuickER 版のスケールの外・範囲の外の 26 件、範囲の判定だけを外すと範囲の外の 14 件が赤）を確かめた。

## BulkInsert のオプション

`BulkInsertAsync` の共通の契約は `src/QuickER.Runtime/CLAUDE.md`「BulkInsert の契約」。

- `SqlBulkCopyOptions.CheckConstraints` を常時付ける。既定では FK / CHECK が検査されず、行単位 INSERT が弾く行を一括追加だけが通す非対称になる。同じ理由で `FireTriggers` も常時付ける（表の INSERT のトリガーが、行単位 INSERT と同じに、送る塊ごとに 1 回動く）。外すと、一括追加だけが監査・書き換えのトリガーを素通りする。
- `KeepNulls` も常時付ける。外すと、DEFAULT のある列へ null を一括追加したときだけ既定値が入る（行単位 INSERT は NULL）。
- `BulkCopyTimeout` は接続の `CommandTimeout`（接続文字列の `Command Timeout`・既定 30）を渡す。外すと接続文字列の値が届かず、常に 30 秒で打ち切られる。
- ガード：`CrudParityAdoSqlServerRuntimeTests` の `BulkInsert_NullIntoColumnWithDefault_StoresNull` / `BulkInsert_FollowsConnectionStringCommandTimeout`（Docker）。mutation 実証済み。`FireTriggers` は `BackendParitySqlServerRuntimeTests` のケース `user-trigger-sqlserver-*-bulk`（Docker）が受け持つ（外すと after-audit・after-rewrite・statement-log・instead-of の bulk の 4 本が赤＝mutation 実証済み）。
- 列の対応付け（`ColumnMappings.Add`）は、名前が `[` で始まる列だけを `[` と `]` でもう一度包んで元と宛先の両方に渡す。SqlBulkCopy は `[` で始まる名前を引用とみなして最初と最後の 1 文字を外し、`]]` は畳まないので、包まないと `[memo` が `memo` になって対応付けが外れ、一括挿入が失敗する（4XB3）。ほかの名前（`x]y`・`group`）はそのまま渡す。ガード：`table:TranslatorParityPredicates`（行 `ordering-probe-id-include-bulk-inserted-memo`・`wide-probes-bulk-inserted`）。

### SqlBulkCopy へ渡す値をサーバーの形へ合わせる

行単位の INSERT のパラメータはサーバーが列へ合わせ、SqlBulkCopy はクライアントの側で合わせる。`EntityDataReader.GetValue`（`_06`）の `AsServerStores` が、SqlBulkCopy へ渡す値だけをサーバーの形へ直す（パラメータの束縛は変えない）。

- 小数秒の桁を持つ列（`[SqlColumnType]` の DbType が DateTime2 / Time / DateTimeOffset で Scale < 7）：小数秒を Scale 桁へ四捨五入する（ちょうど半分は上げる・日付も繰り上がる）。丸めると型の範囲を出る値は、範囲の中のその桁の最後の値で止める（サーバーも例外にせずそこで止める）。DateTimeOffset はローカルの時刻を丸め、UTC が範囲を出ない最後の値で止める。time の 0 未満・24 時間以上は直さずに渡す（どの経路も SqlClient が断る）。外すと SqlBulkCopy が切り捨て、同じ値を InsertAsync と違う値（日付の境目では日付まで）で保存する。
- 文字列の列（NVarChar / NChar / VarChar / Char・Size > 0）：長さを超えた分が U+0020 だけなら Size 文字へ切る。バイナリの列（VarBinary / Binary）：超えた分が 0x00 だけなら Size バイトへ切る。どちらもサーバーが INSERT で黙って落とす形で、外すと SqlBulkCopy がコピー全体を断る。それ以外の超過は直さず、どの経路も断る（例外の型は経路で違う＝docs の一括追加の節）。
  - Unicode でない列で、超えた分がコードページで空白に置き換わる文字（U+3000 など）は直さない。サーバーは置き換えた後の空白を落とすが、置き換えの表を写さないと合わせられない（docs に書いた割り切り・値の往復の生成器の作らない形の宣言にも Accepted で載せる）。
- 小数秒の桁は型マッパー（`SqlServerCSharpTypeMapper`）が `CSharpTypeInfo.SqlFractionalSecondsScale` で返し、生成器が `[SqlColumnType]` の Scale へ出す。datetime2・time・datetimeoffset の列にはいつも出す（指定なしは 7）。属性の Scale は byte なので、出さないと `datetime2(0)` の 0 と区別できない。decimal の `Precision` / `Scale` には入れない（EF Core の HasPrecision・値オブジェクトの検証・サンプル値へ波及する）。マルチターゲットは `MultiDialectTypeReconciler.SupplementSqlColumnTypes` が sqlserver の辞書から補う。
- パラメータの束縛（`AddColumnParameter`）は Precision のある列にだけ Scale を当てる。日時の列に Scale を当てると SqlClient が送る前に値を切る（mutation で確かめた）。
- ガード：`GeneratedRuntime/ParityValuesSqlServer`（`BackendParitySqlServerValueRuntimeTests`＝QuickER 版と EF Core 版の 5 つの書く経路の値の往復・docs の写しの期待・Docker）・`DialectTypeTableTests`（行 `map-sqlserver-fractional-seconds-scale-*` と行列の項目 `frac`）。mutation 実証済み。

## 行バージョンの読み戻しと版の回収

楽観排他の共通の骨格は `src/QuickER.Runtime/CLAUDE.md`「rowversion による楽観排他」。

- QuickER 版 ADO の版チェックは `sqlserver` 方言のみ。`WHERE ... AND [row_ver] = @original` で書き、版は `OUTPUT` 句でなく、書き込みの後の `SELECT @quicker_row_version = 版 FROM 表 WHERE @quicker_row_count = 1 AND キー = …` で同じトランザクションの中で読み戻す。`OUTPUT` 句（INTO なし）はトリガーのある表で Msg 334 で断られる。
- 書き込みの文の結果は出力パラメータ `@quicker_row_count`（`SET @quicker_row_count = @@ROWCOUNT`＝自分の文の行数）と `@quicker_row_version` に書き、`ExecuteNonQuery` で流してパラメータから読む（固定の型 `WriteResults`）。`RecordsAffected` はトリガーの書いた行まで数え（NOCOUNT が無いとき）、結果の行を読む形はバッチの後ろの COMMIT・CATCH の失敗を報告しないことがあるため。直接の CRUD・グラフ保存・一括削除（カスケードの各文）・無制限バイナリ列の 2 つの UPDATE が通す。
- 版を返す 3 つの文（挿入・版の更新・強制の更新）は、自分でコミットする呼び出し（`DirectWriteOutcome.OpenAsync` が真）では `XACT_ABORT` を立てた `BEGIN TRY … COMMIT … END TRY BEGIN CATCH ROLLBACK; THROW; END CATCH` で包み、呼び出し前の `XACT_ABORT` を両方の出口で戻す。外のトランザクションの中の呼び出しとグラフ保存は包まない版（`*EnlistedSql`）を使う。選ぶのは `RowVersionConcurrency.UpdateSql` の引数 `inOwnTransaction`。包まないと、自動コミットの書き込みの後の読み戻しの前に、ほかの書き手が版を進めうる。
- 読み戻した版は、その行の記録（`GraphSaveOperation.Version`）に控え、コミット後に `GraphSaveOperations.Settle` が適用する。ロールバック時に幻の版を残さないため。値オブジェクトへ包むのは、どの行にも手を付ける前に全部の行の分を済ませる（途中で投げると、一部の行だけが新しい版を持つ）。
- UPDATE が 0 件のときは `RowVersionConcurrency.RowExistsAsync` で実在確認し、「行なし」と「版が古い」を分ける。問いは存在の有無だけなので、専用の `EntitySaveMetadata.ExistsByIdSql`（`SELECT CASE WHEN EXISTS (SELECT 1 …) THEN 1 ELSE 0 END`）を使う（全列 SELECT して捨てない）。
- ガード：`ConcurrencyAdoSqlServerRuntimeTests`（Docker）・`UpdateSqlWithoutAssignableColumnsTests`（文の形の表＝包む版と包まない版の 3 組と版の削除を完全一致で固定。包みを外す・読み戻しで `@@ROWCOUNT` をもう一度読む・`@quicker_row_count = 1` の守りを外す、の各腕で赤＝mutation 実証済み）。トリガーのある表への実 DB の振る舞い（2 回目の `@@ROWCOUNT`・行の無い更新で別の行の版を読まない・SqlBulkCopy の FireTriggers）は、実装先どうしの一致のトリガーの世界（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「決まった形のシナリオ」）の SQL Server の系統（`BackendParitySqlServerRuntimeTests` のケース `user-trigger-sqlserver-*`・Docker）と、同期のサーバーの業務の表にトリガーを張った `SyncSupportAdoSqlServerTriggerRuntimeTests`（Docker）が受け持つ。mutation 実証済み（版を返す 3 つの文に `OUTPUT INSERTED` を戻すと、トリガーのある 4 種類の direct・graph・alternate-key と同期の 20 本が赤〔Msg 334〕。件数を出力パラメータでなく `ExecuteNonQuery` の戻り値で読むと、statement-log の direct・graph、after-audit の graph、bulk の 3 種類〔ExecuteDelete の件数〕と、同期の 4 本が赤）。

### 書く前の読みとロックの順

何のために読み、読んだ行をどう書くかは `src/QuickER.Runtime/CLAUDE.crud.md`「Save フック」。ここは SQL Server の読み方（`EntityGraphSaver.ReadRowsAsync`）だけを書く。

- 読む行は `WITH (UPDLOCK)` で押さえ、保存が終わるまでほかの書き手を止める。書く時に版が進んでいたら、進めたのはこの保存自身（トリガーか After）と言い切れる。書く順を決めるためだけに読む行（`StoredRowsToRead`）には付けない。
- 順は `GraphSavePlan.InLockOrder`：参照される表から、同じ段の表は型の名前、表の中は主キー。グラフの並びに依らない。
- 最初に書く行も読む。外すと、その行だけをほかの行の後で押さえることになり、順が崩れる。読む行がその 1 行だけで、書く順のための読みも無いときだけ読まない（1 行の保存の往復を増やさない）。
- 100 行ずつ 1 往復で読む。版のある表を 1 行だけ書く保存と、版の無い表・挿入だけの保存は、往復が増えない。
- 保存は自分のトランザクションを分離レベルの指定なしで始めるので、囲みの `TransactionScope` の分離レベルに依らず READ COMMITTED で走る。同じ行を逆の並びで書く `ForceOverwrite` の保存どうしは読みが無く、デッドロックになりうる。
- ガード：`BackendParitySqlServerRuntimeTests` の `Save_OfTheSameRowsAtOnce_NeverDeadlocks`（同時の保存。`UPDLOCK`・キーの順・最初に書く行のどれを外しても赤）・`Save_SendsOneStatementPerRow`（往復の数）・`Save_WithRowChangedMeanwhile_AnswersTheSameInEveryScopeLevel`（囲みの分離レベル）。

## 無制限バイナリ列のストリーミング

共通の契約（Stream アクセサ・長さの契約）は `src/QuickER.Runtime/CLAUDE.md`「無制限バイナリ列の除外」。

- エンジンは `SequentialAccess`＋`GetStream` で読み、Stream 値の `SqlParameter`（`VarBinary`, -1）で書く。
- Stream の長さの検査を外すと、SQL Server は `length` を無視して Stream の中身をすべて保存する（例外にならない）。
- ラッパーの `ArgumentException` は SqlClient に包まれずにそのまま出る。このとき UPDATE は適用されない（実測）。
- ガード：`BinaryColumnAdoSqlServerRuntimeTests.Stream_Write_LengthMismatch_Throws_AndKeepsBlob`（入力は共有の `BinaryLengthMismatchCases`。Include のある取得でも除外列は未取得状態、を含む）。

## Include の無い取得と FOR JSON

- Include の無い取得（`Query()` の `ToListAsync` / `FirstOrDefaultAsync` と射影のフォールバック）は、FOR JSON でなく `MaterializeRootsAsync` で読む。`SELECT {ColumnList}`＋`SelectMaterializer` で、`GetAllAsync` と同じ列・同じ組み立て器を使う。
  - FOR JSON は Include の子を 1 文で同じ時点のデータとして組み立てるためのもの。Include の無い取得では JSON の組み立てと解析の分だけ遅く（24 列・20 万行で約 2.9 倍の時間・約 3.9 倍の割り当て）、値も `GetAllAsync` と食い違う。
  - 食い違い：FOR JSON は `float` を有効数字 16 桁・`real` を 8 桁で書く（`0.1 + 0.2` が `0.3`・`double` の最大値が無限大・`10.0001545` の real が `10.000154`）。NULL の列をキーごと出さない（NOT NULL 宣言の列に DB の NULL があると初期化子が残る）。
  - 旧 datetime・money・datetimeoffset・time・負のゼロは FOR JSON も同じ値を書く（実測）。
  - `MaterializeRootsAsync` は SQL Server と SQLite の共有で、方言で違うのは行の組み立ての 1 行だけ（SQL Server＝`MapEntity`、SQLite＝`MapEntityObject`〔VO ありは `SetColumnValue` のループ〕）。
- Include のある取得（FOR JSON のまま）も同じ値を読む。
  - `JsonQueryPlanner.BuildProjection` が float / real の列だけを `CONVERT(varchar(30), 列, 3)`（SQL Server の可逆な書式＝両型とも 17 桁）で書く。
  - 実行器の FOR JSON 専用の `JsonOptions` が `NumberHandling = AllowReadingFromString` で読む（値オブジェクトの内側の数値も同じ options）。`AllowReadingFromString` を `RemoteJson.Options` など他の options へ広げない（FOR JSON の読み取りでだけ数値が文字列で来る）。
  - 列の判定は `[SqlColumnType]` が Float / Real か、属性が無ければ CLR の型（Nullable と値オブジェクトの内側を剥がして double / float）。属性を先に見るのは、double のプロパティが decimal の列に付いた図で varchar への変換が桁あふれしないため（style 3 は decimal・int・money では無視されエラーにもならない＝実測）。
  - NULL は resolver modifier `ReadMissingColumnsAsNull` が `JsonTypeInfo.OnDeserializing` で SELECT 列（`SelectProperties`）だけを既定値へ戻してからキーを読ませる。除外したバイナリ列（未取得状態）・ナビゲーション・`RowState` には触れない。
  - SQL 側の `INCLUDE_NULL_VALUES` を採らないのは、子が 0 件の Include が null のナビゲーションになり、NOT NULL 宣言の値型の列の NULL が System.Text.Json の例外になるため。
- Include のある取得の ORDER BY の列は根の表の別名（`JsonQueryPlanner.RootAlias`＝"a0"・internal）で修飾する（internal の `SqlExpressionTranslator.ToColumn(keySelector, tableAlias)`。公開の `ToColumn(keySelector)` は署名を変えない）。選択リストが全部の列をプロパティ名へ別名付けし（`[ratio] AS [Ratio]`・float は `CONVERT(…) AS [Ratio]`）、ORDER BY は素の名前を列より先に選択リストの別名へ結び付けるので、修飾しないと float の列を書いた文字列の順（10 が 9 より前）か、プロパティ名が同じ別の列で並ぶ（4XT1）。修飾するのは素の列名だけで、変換で包んだ列（`.Value` 越しの符号だけの変換）は式の中なので表の列に結び付き、修飾しない（包んだ式の前に別名を付けると構文エラー）。Include の無い取得の SELECT は別名を持たないので修飾しない。ガード：`table:TranslatorParityPredicates`（行 `ordering-ratio-*`・`ordering-active-then-ratio-include`・`ordering-sign-cast-value-include`・対照 `ordering-ratio-plain-take`・`ordering-price-include`）。
- 名前付きクエリの Include（`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「一緒に取るナビゲーション（Include）」）も、生成本体が `Query().Include(...)` を呼ぶので FOR JSON の 1 文で親と子を読む。親参照を読み戻す修飾子は `NavigationJson.IncludeNavigationProperties`（リモートの `RemoteJson.WithParentReferences` と共有）。ガード：`NamedQueryIncludeAdoSqlServerRuntimeTests`（文の数＝1 を `BindingParameterCapture` で数える・答えと逆向きのナビゲーションが空）。持ち越し：文が 2 本になる壊し方は自然に作れず、Include を外す壊し方で答えの赤だけを確かめた。
- 格納値を値オブジェクトが拒んだときの列名指しは、FOR JSON でも実行器の resolver modifier `NameRejectedStoredValues` が値オブジェクトのプロパティだけに `ColumnNamingValueObjectConverter<TVo>` を被せて行う（共有の `ValueObjectJsonConverterFactory` は触らないので、リモートの例外分類は変わらない）。経路の一覧は `src/QuickER.Runtime/CLAUDE.md`「ドライバが返した値の型変換」。
- ガード：`CrudParityAdoSqlServerPlainQueryRuntimeTests`（発行 SQL を SqlClient の DiagnosticListener で捕まえ、Include の無い取得に `FOR JSON` が無いこと。並び替えなしの Take / Skip の `ORDER BY (SELECT NULL)` の補完。型の境界値〔double の最大値・最小の正規化数・負のゼロ・`0.1 + 0.2`・9 桁が要る real・double を包む値オブジェクト〕と NULL で、Include の無い `Query()`＝`GetAllAsync`＝Include のある取得のルートと子の値・`RowState`・Include していないナビゲーションと子が 0 件の Include の初期状態が一致すること）。mutation 実証済み。

## 式の翻訳（SQL Server）

共通の NULL 補償などは `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」。

- 空・空白の判定は `DATALENGTH(col) = 0`（`= ''` は末尾の空白を無視する）と、`CAST(col AS nvarchar(max)) COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^…]%'`（括弧の中は `char.IsWhiteSpace` の全文字を `NCHAR(n)` で連結）。バイナリの照合順序で比べるので列の照合順序に依らず、照合順序が重みを持たない文字（絵文字・U+20BD など）だけの値を C# と同じく空白とみなさない（5S2T13。外すと既定の照合順序でその値が空白に当たる）。`nvarchar(max)` への CAST は UTF-8 の照合順序の varchar の列のため：CAST なしで Latin1 のバイナリの照合順序を当てると値がコードページ 1252 へ変換され、`char.IsWhiteSpace` が空白とする U+0085・U+1680・U+200A・U+2028・U+2029・U+202F・U+205F が `?` になって空白とみなされない（実 SQL Server で 16 値中 7 文字が割れた）。コードページ 932 の列（Japanese_CI_AS）は最適の写しが U+3000 を空白へ写すので、CAST の有無で答えが変わらない。今の行は UTF-8 の照合順序の列を持たないので、CAST を外す変異は等価で照らす行が無い（作らない形の宣言 `TranslatorParityBindingRowsNotGenerated` の utf8-collation-varchar-column の Pending・区切り「SQL Server の照合順序の列の水準」。台帳の項目 `m6-whitespace-collation` がこの宣言を名指す）。TRIM の文字指定は 2017 以降で、docs の 2016 宣言に合わないため使わない。
- 固定長の列は値を空白で詰めて返すので、`EndsWith` は詰めた値で比べる（読み戻した値へ C# を当てた結果と同じにする。`RTRIM` は付けない）。
- LIKE のパターンは列の型の可変長形（nchar→nvarchar・char→varchar）で束縛する。固定長で束縛するとパターン自体が空白で詰められて一致しない。
- ガード：`TranslatorParityAdoSqlServerRuntimeTests`（述語の表 `TranslatorParityPredicateRows` を実 SQL Server で C# の意味論と突き合わせる）。値オブジェクトの列の IN は `BackendParitySqlServerRuntimeTests`（ケース `value-object-in-null-semantics`）。mutation 実証済み（可変長束縛・空と空白の判定）。

## バイナリの比較

- SQL Server は 2 つのバイナリを比べる前に短い側を 0x00 で詰める（`0x01 = 0x0100` が真）。固定長の列（`binary(n)`）は値を 0x00 で `n` バイトに詰めて持ち、詰めたまま返す。
- 翻訳器（`_05_QueryPipeline.scriban` の SQL Server の枝）は、バイナリ（`byte[]` と、それを包む値オブジェクト）の `==`・`!=`・IN・NOT IN に長さの比較を足す（`BinaryComparison`・`BinaryEquals`）。
  - 列と値：`(col = @p AND DATALENGTH(col) = DATALENGTH(@p))`、否定は `(col <> @p OR DATALENGTH(col) <> DATALENGTH(@p) OR col IS NULL)`。列どうしは両方 NULL・片方だけ NULL の補償をほかの型と同じに付ける。
  - IN は要素ごとの等値の OR。NOT IN はその NOT（NULL でない列では要素の比較がどれも真か偽なので NOT で足りる）に、NULL の列の扱いをほかの型の IN と同じに付ける。
  - `col = @p` を残すので、列の索引は使える（長さの比較は絞った後の行に当てる）。
- 比べる値は可変長（`varbinary`）で束縛する（`AddParameter` の `variableLength`。LIKE のパターンと同じ経路）。固定長の列の型（`binary(n)`）で束縛すると、パラメータが 0x00 で `n` バイトに詰められ、`DATALENGTH` も `n` になって長さの比較が効かない（実測：`binary(4)` で束縛した `0x01` は `0x01000000`・長さ 4）。
- 比べる相手が長さを宣言した列（`[SqlColumnType]` が `SqlDbType.Binary` か `SqlDbType.VarBinary` で長さあり）なら、束縛の前に値をその列へ保存したときの値へ直す（`_06_RemoteSaveInfraAndDI.scriban` の `AddQueryColumnParameter` → `AsStoredInBinaryColumn`）：固定長の列は短い値を 0x00 で `n` バイトに詰め（可変長の列は短い値をそのまま持つ）、どちらも超えた分が 0x00 だけの長い値は `n` バイトに切り（判定は SqlBulkCopy の値の切りと同じ `EntityDataReader.IsPaddingBeyond`）、ほかの長い値はそのまま（長さが違うのでどの行とも等しくない）。直すのは翻訳器の WHERE の値だけで、INSERT・UPDATE・生 SQL・LIKE の束縛は通らない。
  - 外すと、`binary(n)` の列へ書いた短い値（キーを含む）が、書いた値では見つからない（列は詰めた値を持ち、長さの比較が詰めない値と食い違う）。
  - 可変長の列（`varbinary(n)`・`max` を除く）も、宣言長を超え超えた分が 0x00 だけの値を切って保存する。切らずに比べると、書いた値で行が見つからない（3 回目の効果測定の XB4）。
  - EF Core 版は値を実際の長さの `varbinary` で送るので、SQL Server の比べ方（短い側を詰める）で同じ答えになる。MySQL の EF Core 版は詰めずに比べる（docs の既知の割り切り）。
- 外すと、可変長の列で `0x01` の条件が `0x0100` の行に当たり、C#・インメモリ・ほかの DB と答えが割れる。EF Core 版は SQL の形を変えられないので、可変長の列では SQL Server の比べ方のまま（docs の既知の割り切り）。`Equals` のメソッドの形は対象にしない（ほかの型と同じく素の `a = b`。上の「式の翻訳」の範囲の外）。
- ガード：簡易 DSL の総当たりの族の単位（`Dsl/SqlServer`。固定長の列の比べる値に列の長さを超える値を持つ）と、述語の表の行 `binary-*`（`table:TranslatorParityPredicates`。固定長の列の行 `binary-fixed-*`。EF Core 版 SQL Server は可変長の列の行だけ理由つきの `Known`）と、可変長の列の超えた分が 0x00 だけの値の行 `binary-equals-zero-excess-value`・`binary-not-equals-zero-excess-value`・`binary-in-zero-excess-values`・`binary-equals-overlong-value`（EF Core 版 SQL Server は前の 3 行が理由つきの `Known`）と、実装先どうしの一致のシナリオ `key-shape-binary-short-key-full`（`BackendParitySqlServerRuntimeTests`）。

## time の列と範囲の外の TimeSpan

- SQL Server の型マッパーが TimeSpan へ写すのは `time` だけで、`time` の列は 00:00:00〜23:59:59.9999999 を持つ。SqlClient は `SqlDbType.Time` のパラメータに範囲の外の値（負の値・1 日以上）を送れず `OverflowException` で断り、SQL Server には `time` の列とそのまま比べられるほかの型が無い（束縛の型を変えても直らない）。
- 翻訳器（`_05_QueryPipeline.scriban` の SQL Server の枝）は、列と範囲の外の TimeSpan（値オブジェクトを開いた値）の比較を、C# の答えの条件へ畳む（`FoldOutOfDayComparison`・判定は `OutOfDayTimeSpan`）。
  - `==` は `1 = 0`、`!=` は `1 = 1`（NULL の列も非 null の値と違う＝lifted な `!=`）。値が 1 日以上なら `<`・`<=` は `col IS NOT NULL`・`>`・`>=` は `1 = 0`、負なら逆。値が左なら演算子を入れ替えてから畳む。否定の反転（`!(col == v)`）は `!=` へ反転してから畳む。
  - 畳んだ条件は行ごとに真か偽で UNKNOWN にならないので、合成の条件を包む既存の `NOT (...)` の形でも C# と同じ答え（`NOT (col IS NOT NULL)`＝`!(col < v)`）。
  - IN・NOT IN（`BuildInClause`）は範囲の外の要素を、null の要素と同じく自分のパラメータを持たせずに飛ばす。残りが空なら空のリストの既存の規則（IN は `1 = 0`・NOT IN は `1 = 1`、null の要素があれば `col IS NULL`・`col IS NOT NULL`）が C# の答えを出す。
  - 範囲の中の値は今の `col op @p` のまま（列の索引が使える）。値の側が null の `==`・`!=` は既存の `IS [NOT] NULL` が先に返す。列どうしは畳まない（両側とも範囲の中）。
- 外すと、範囲の外の値との比較が `OverflowException` になり、C#・インメモリ・ほかの DB と割れる。EF Core 版は SQL の形を変えられず、パラメータの型を変えても比べられる型が無いので、docs の既知の割り切り（SqlClient の `OverflowException`）。
- ガード：簡易 DSL の総当たりの網羅の単位 `coverage-sqlserver-timespan-out-of-day`（`Dsl/SqlServer`。QuickER 版だけで流す）と、述語の表の行 `time-out-of-day-*`（`table:TranslatorParityPredicates`。値が左の形・否定の反転・IN の混在・NOT IN の範囲の外だけ。EF Core 版 SQL Server は理由つきの `Known` と `KnownParameterRefusals`）。

## Save フックが書いた blob の版の読み直し

共通の規則は `src/QuickER.Runtime/CLAUDE.md`「Save フックが無制限バイナリ列を書いたとき」。

- `BinaryColumnWritten` のときだけ、Save の単一・複数とも `EntityGraphSaver.RereadVersionsAsync` が、記録した行（保存が書いた行）のうちフックが blob を書いた行（`WasBlobWritten`）の版を同じトランザクションで読み直す。`EntitySaveMetadata.SelectRowVersionByIdSql` を使い、行が無ければ文の版のままにする。
  - 整数と Guid のキーの行は書いたキーと行ごとに照らす。文字列と `binary` のキーは、SQL Server が照合順序で比べ末尾の空白を無視し `binary(n)` を 0x00 で詰めるので、序数では照らさず、その型の保存した行を全部読み直す。
- 反映はコミット後の `GraphSaveOperations.Settle`。
- SQL Server の blob の書き込みは 1 つの UPDATE なので、失敗した書き込みは何も変えず、保存はコミットできる（実測）。
- ガード：`BackendParitySqlServerRuntimeTests` のケース（`hook-sql-stamps-same-row`・`hook-sql-stamps-saved-parent`・`hook-without-writes-no-reread`・`hook-audit-row-no-reread`）、`SaveHookAdoSqlServerBinaryWriteRuntimeTests`（blob を書いた後の版・読み直しの後でコミットを取り消すと版が読んだときのまま・失敗した書き込み 2 通り・行で絞る形の Theory＝int・文字列・binary のキー × 生 SQL で同じ型のほかの行かほかの型を書く）。
