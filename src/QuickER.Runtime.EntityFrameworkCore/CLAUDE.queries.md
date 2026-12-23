# QuickER.Runtime.EntityFrameworkCore の詳細：前提・読み取り・式の翻訳

索引は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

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

## Include の木の外のナビゲーションを戻す

- Include のある取得（`Query().Include(...)`・`IncludeGraph`・名前付きクエリの Include）は、読んだグラフの各行の Include の木の外のナビゲーションを初期状態へ戻す（`MarkIncludedGraphUnchanged` → `ClearNavigationsOutside`。参照は null、コレクションは空）。Include の無い取得は `MarkUnchanged` だけ。
  - 理由：追跡しないクエリでも EF Core は同じ結果の中の行どうしを自分でつなぐ（読んだ親の子の一覧に子が入り、読んだ子の親参照が埋まる）。QuickER 版・インメモリはつながないので、戻さないと同じクエリの答えが実装先で割れ、リモートでは IgnoreCycles が循環を `[null]` で書く。
  - 親のインスタンスを行ごとに共有するかは揃えない（実装先で違う・docs に書いた）。
- 持ち越し（きっかけ待ち）：この振る舞いを EF Core 版の SQL Server・PostgreSQL・MySQL・Oracle の実 DB で流すテストは無い（機能 × 実装先の行列の `NamedQueryInclude` の空き）。SQLite の EF Core 版は実装先どうしの一致が流す。
- ガード：実装先の一致のシナリオ `named-query-include-parent-list`・`named-query-include-single-parent-and-children`・`named-query-include-children-and-self-reference`・`named-query-include-role-named-parents`（出力に読んだ親の子の一覧の数 `back=0` と、読んだ子の親参照 `up=none` を含む）・`self-reference-include-parents`・`self-reference-include-both-ends`・`self-reference-parents-stay-null-without-include`（自分が親の行と、互いを指す 2 行）・`GeneratedRuntime/Parity`。mutation 実証済み（戻しを外すと 4 シナリオとも赤）。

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
- 書き換えの共有の部品（ラムダの引数を読まない式の判定 `IsRowFree`・`Contains` の値と項目の取り出し `ContainsOperands`・`ParameterFinder`）は internal の `PredicateExpressionParts` に置き、Npgsql の書き換え（`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.parameters.md`「PostgreSQL の値オブジェクトの IN の null」）と共有する（写しを作らない）。
  - `IsRowFree` が数えるのは、走査する式の外のラムダの引数（行）だけ。走査する式の中のラムダが自分で宣言した引数（`prices.Select(p => p).ToList()` の `p`）は数えない（`ParameterFinder` が入れ子のラムダの引数を覚えて外す）。数えると、ラムダを含む行に依らない値の式が書き換えから漏れ、SQLite は文字列で比べてどの行にも当たらず、PostgreSQL は null を含む値オブジェクトの IN で `NullReferenceException` になる。中のラムダが行を読む値（`p => p + x.Id`）は行に依るので書き換えない。
  - ガード：`GeneratedRuntime/TranslatorParityBindings`（EF Core の SQLite の派生の束縛の行の値の形 `lambda`・分岐の軸の台帳の ha4 の指摘のセル `ha4-int-in-decimal-lambda-list` の証拠 `row-free-lambda-rewritten`）・`CodegenCaseTests` の行 `exec-efcore-sqlite-integral-decimal-rewrite-values-with-own-lambda`・`exec-efcore-npgsql-value-object-list-nulls-rewrite-values-with-own-lambda`（生成物の 2 つの書き換えへ、中のラムダの引数だけを読む値と行を読む値を通し、書き換えたかと書き換えた述語の答えを見る。DB を使わない）・`table:TranslatorParityPredicates`（`TranslatorParityEfCoreSqliteRuntimeTests`・行 `in-decimal-list-*-column`・`in-decimal-array-int-column`）。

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
