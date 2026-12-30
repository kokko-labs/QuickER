# Repository とクエリ

*[English](code-generation-queries.md) | 日本語*

このページは[生成コードの使い方](code-generation.ja.md)の一部で、次の節を扱います。

- [QuickER 版 Repository](#quicker-版-repository)
- [クエリ（式木 → SQL 変換）](#クエリ式木--sql-変換)
- [グラフ取得（`IncludeGraph`）](#グラフ取得includegraph)
- [生 SQL の逃げ道](#生-sql-の逃げ道)

## QuickER 版 Repository

依存最小（ADO のみ）の軽量 Repository です。
対象方言は SQL Server（プレーン SELECT・`Include` のある取得は `FOR JSON`）と SQLite（プレーン SELECT ＋ マルチクエリ）で、DI 登録拡張はエンジン別の名前（`AddGeneratedSqlServerRepositories` / `AddGeneratedSqliteRepositories`）で生成されます。

```csharp
// DI 登録（生成される拡張メソッド。方言に応じて SqlServer / Sqlite を選ぶ）
var provider = new ServiceCollection()
    .AddGeneratedSqliteRepositories(connectionString)
    .BuildServiceProvider();

var customers = provider.GetRequiredService<ICustomerRepository>();
```

この登録はエンティティ非依存の生 SQL 実行器 `ISqlExecutor` も登録し、登録する各リポジトリへ渡します。
そのため、生成拡張のあとに独自実装を登録すれば（生 SQL にログ・計測・再試行を挟むラッパーなど）、リポジトリの生 SQL メソッドもその実装を経由します。
手で `new` するリポジトリは実行器を省略可能な第 3 引数で受け取り、省略時は既定実装を組みます。

### 接続とスキーマの立ち上げ

接続を開くのは生成された `SqlConnectionFactory` で、**SQLite では外部キー強制を既定で有効**にします。
SQLite が外部キーを検査するのは接続側が要求したときだけなので、これがないと生成 DDL の外部キーが気づかないうちに無効になります（親のない子行が入り、親を消しても子が残る）。
スキーマが制約を宣言している以上、強制されるのが既定として正しいという判断です。
接続文字列の `Foreign Keys` 指定はそのまま尊重するので、`Foreign Keys=False` を明示すればプロバイダ本来の挙動に戻せます。

QuickER が生成した DDL からスキーマを作る用途には、`SqliteSchemaBootstrap.ApplyDdlAsync` / `SqlServerSchemaBootstrap.ApplyDdlAsync` があります。
接続を開いてスクリプト全文を 1 回で実行します。

```csharp
var ddl = await File.ReadAllTextAsync("Shop.sql");
await SqliteSchemaBootstrap.ApplyDdlAsync(connectionString, ddl);

// 大きなスクリプトを遅いマシンへ流すときはコマンドタイムアウトを伸ばせる（既定 null はプロバイダ既定）
await SqliteSchemaBootstrap.ApplyDdlAsync(connectionString, ddl, TimeSpan.FromMinutes(5));
```

これは開発・テスト・サンプル向けのブートストラップであり、スキーマ管理ではありません。
バージョンも既存の状態もロールバックも知らないため、使い捨てでない DB にはマイグレーションツールを使ってください（EF Core モードが既存スキーマへの接続専用で、Migrations を範囲外としているのと同じ線引きです）。

SQLite のファクトリは接続を開くたびに（プールから戻った接続も含めて）SQLite の busy timeout を接続文字列の `Default Timeout`（指定しなければ 30 秒）に合わせます。
別の接続がデータベースをロックしているとき、文はすぐに失敗せず、ロックが解けるのを待ちます。
プロバイダ自身がロックで待ってやり直すのは各文の最初の step だけです。
2 回目以降の step で確定する書き込み（トランザクションの外で `QueryBySqlAsync` / `QueryProjectionBySqlAsync` / `ExecuteScalarSqlAsync` / `ExecuteSqlAsync` へ渡した `RETURNING` つきの `INSERT`・`UPDATE`・`DELETE` など）は、これが無いと、別の接続が読んでいるだけで「database is locked」で失敗します。
`Default Timeout=0` は、プロバイダ自身のコマンドと同じく上限なしの意味です。

この仕組みから、次の 3 つのことが言えます。

- SQLite が待っている間は、キャンセルトークンを見ません。
  取り消した呼び出しが戻るのは、ロックが解けたときか上限に達したときです。
- 待つのは、生成された `SqlConnectionFactory` が開いた接続だけです。
  自前の `ISqlConnectionFactory` を渡したリポジトリでは、そのファクトリが busy timeout を当てない限り待ちません。
  EF Core 版 Repository はインターセプターで同じように待ちます（[EF Core モード](code-generation-backends.ja.md#ef-core-モードgenerateefcorerepositories)を参照）。
- 接続文字列には busy timeout のキーワードがありません。
  別の値にしたいときは、開いた接続で `PRAGMA busy_timeout` を実行してください。
  後から設定した値がその接続を次に開くまでファクトリの値に代わります。

### 基本操作

```csharp
await customers.InsertAsync(new CustomerEntity { CustomerId = 1, Name = "山田" });
var one  = await customers.GetByIdAsync(1);
var all  = await customers.GetAllAsync();
one!.Name = "山田（改名）";
await customers.UpdateAsync(one);
await customers.DeleteAsync(1);
await customers.BulkInsertAsync(manyCustomers);   // 一括挿入
```

`BulkInsertAsync` の契約はすべての実装先で共通です。
`null` 要素はスキップされ（グラフ保存のリスト内 null と同じ流儀）、戻り値は実際に挿入した行数だけを数えます。
空コレクションは接続を開かずに 0 を返し、呼び出し時点でキャンセル済みのトークンは何も書き込む前に例外になります。
各行は、その行が持つ外部キーのとおりに書き込まれ、エンティティのナビゲーションは読みも書き換えもしません。
同じバッチの別の行をナビゲーションで指す行も自分の外部キーのまま保存され、呼び出し側のエンティティのナビゲーションと外部キーは呼び出す前のまま残ります。
QuickER 版 Repository は渡した順に挿入するため、自己参照の親はそれを参照する行より先に渡してください。
EF Core は依存の順に文を並べ替え、インメモリ Repository は外部キーを検査しないため、親を先に渡す順がすべての実装先で通る順です。

SQL Server では `SqlBulkCopy` 経由になりますが、`CheckConstraints` を常時付けています。
外部キー・CHECK 制約が検査されるため、行単位の `InsertAsync` が弾く行は一括追加でも弾かれます。
`SqlBulkCopy` は指定しない限りこれらを検査せず、放置すると「一括追加だけが不正な行を通す」非対称になるためです。
`FireTriggers` も常時付けており、テーブルの挿入のトリガーは `InsertAsync` と同じく動きます（[トリガーのある表](code-generation-columns.ja.md#トリガーのある表)）。
`KeepNulls` も常時付けており、DEFAULT のある列にも `null` は NULL として入ります（`InsertAsync` と同じ）。
タイムアウトは接続文字列の `Command Timeout` に従います（指定が無ければ 30 秒）。

行単位の `InsertAsync` の値はサーバーが列に合わせますが、`SqlBulkCopy` はクライアントの側で合わせるため、QuickER 版 Repository はコピーの前にサーバーと同じ形へ値を合わせます。
`datetime2(n)`・`time(n)`・`datetimeoffset(n)` の列の桁を超える小数秒は四捨五入します（ちょうど半分は上げ、日付も繰り上がります）。
丸めると型の範囲を超える値は、その桁の最後の値で止めます（`datetime2(2)` の列の `DateTime.MaxValue` は 9999-12-31 23:59:59.99 で保存されます）。
列の長さを超えた分が半角の空白（U+0020）だけの文字列と、超えた分が `0x00` だけのバイナリは、`InsertAsync` でサーバーがするのと同じく列の長さで切ります。
Unicode でない列はサーバーが末尾の空白を見る前に文字をコードページへ変換するため、超えた分が列のコードページで空白に置き換わる文字（コードページ 1252 の列の全角の空白など）の値は、`InsertAsync` では保存され、`BulkInsertAsync` だけが断ります。
日本語の照合順序の列のように、その文字を持つコードページの列では、どちらも断ります。
列の範囲の外の値（超えた分に空白以外を含む文字列や、精度に入らない `decimal` など）は、どの経路でも断られます。
例外の型と文は経路で違う（`SqlBulkCopy` はクライアントの側で長さを照らして `InvalidOperationException` を投げるなど）ので、例外の型で分岐しないでください。

SQL Server では、ASCII の外の文字を含む文字列は、`varchar`・`char`・`text` の列へも Unicode（`nvarchar`）で送り、サーバーが列のコードページへ変換します。
列の照合順序がデータベースの既定と違っても、列が持てる文字はそのまま保存されます。
列のコードページに無い文字は、今までどおり `?` か近い文字に置き換わります。
`WHERE` のキーも同じ形で送るので、文字が `?` に置き換わって保存されたキーは、元の文字では見つかりません。
そうしたキーを保存するには列を `nvarchar` にし、すでに置き換わって保存された行はキーを直してください。
照合順序の名前が `SQL_` で始まる `varchar` のキーの列では、このキーの検索が索引の seek でなく scan になることがあります。

## クエリ（式木 → SQL 変換）

```csharp
var result = await customers.Query()
    .Where(c => c.Name.Contains("山田") && c.Balance >= 1000m)   // LIKE はワイルドカードを自動エスケープ
    .OrderBy(c => c.CustomerId)
    .Skip(20).Take(10)                                           // ページング
    .Include(c => c.Orders)                                      // 親→子コレクション
        .ThenInclude(o => o.OrderLines)                          // 再帰的にロード
    .ToListAsync();
```

`Query()` は Repository 共通契約にあり、QuickER 版・EF Core・インメモリのどの Repository でも使えます（リモートの面にはありません）。
この節の翻訳の規則は QuickER 版 Repository の翻訳器のものです。
EF Core 版は EF Core 自身が翻訳し、インメモリ版は式木を C# として評価します。
`OrderBy`・`OrderByDescending` は、どの Repository でも LINQ の `ThenBy` と同じく前の並びの後ろへ足します。
LINQ の `OrderBy` のように前の並びを置き換えません。
すでに並びにあるキーは並びをもう変えないので、QuickER 版 Repository はそのキーを SQL に出しません。
列を絞れる射影（`ToProjectionListAsync` と、射影を返す名前付きクエリ）も同じように分かれます。
EF Core はセレクタ全体を SQL へ翻訳するので、セレクタの中の計算は DB の規則に従います。
SQL Server では `x.Code.Length` が末尾の空白を数えない `LEN` になり、`x.Name.ToUpper()` は照合順序に従い、`ToString()` は DB の文字列の書式になります。
QuickER 版とインメモリ版は、セレクタが参照する列を取得してから、セレクタを C# で評価します。
どの実装先でも同じ結果が要るときは、こうした計算をセレクタに書かず、取得した値の側で行ってください。

同じナビゲーションを重ねて指定した `Include` / `ThenInclude` は 1 本のノードへマージされます。
そのため EF Core と同じ分岐イディオムで、`Orders` の下に複数の枝を書けます（`Include(c => c.Orders).ThenInclude(o => o.OrderLines)` に続けて `Include(c => c.Orders).ThenInclude(o => o.Customer)` と書く形）。
どの Repository も、読み込んだ行どうしを自動ではつなぎません。
そのため、各注文の `Customer` のような親への参照は `Include` したときだけ埋まります。
上の 2 本目の枝がその参照を埋めます。
EF Core 版は追跡しないクエリで問い合わせ、EF Core が `Include` の木の外で自分でつないだものを元に戻すので、同じグラフを返します。
ただし EF Core 版はこの枝を書けず、クエリの実行時に EF Core が循環として `InvalidOperationException`（"results in a cycle"）で断ります。
直前のナビゲーションの逆向きを辿る枝（ここでは `Orders` → `Customer`）は、QuickER 版 Repository とインメモリ版でだけ使えます。
自己参照を同じ向きにもう一度辿る形（`Include(c => c.Children).ThenInclude(c => c.Children)` など）は対象外で、EF Core 版 Repository でも使えます。

翻訳できるのは、等値・比較・`&&` と `||`・`Contains` / `StartsWith` / `EndsWith`（LIKE）・リストの `Contains`（IN）・日付部品（`Year` など）・`string.IsNullOrEmpty` と `string.IsNullOrWhiteSpace`・値オブジェクト比較です。
IN の検索の要素には日付部品も書けます（`days.Contains(x.ShippedAt.Value.Date)`）。
NULL 許容の列は `.Value` 経由でも読めます（`x.ShippedAt != null && x.ShippedAt.Value.Year == 2024`）。
NULL 許容の `bool` の列を素の条件に書く形（`x.IsShipped != null && x.IsShipped.Value`）と並び替えのキー（`OrderBy(x => x.IsShipped!.Value)`）も含みます。
並び替えでは、`NULL` の行は SQL が `NULL` を並べる位置に並びます（C# はその行で例外になります）。
クロージャの変数・定数・それらどうしの比較のように列を読まない部分は、翻訳の前に評価して定数の条件にします。
`&&` と `||` は C# と同じく左辺で結果が決まればそこで止まるため、`filter == null || x.Name == filter` は `filter` が null のとき何も絞りません。
文字列一致のパターンも同じで、`filter` が null のとき、`filter == null || x.Name.Contains(filter)` は何も絞らず、`filter != null && x.Name.Contains(filter)` はどの行にも一致しません。
列を読まない条件の `test ? a : b` も、C# が選ぶ枝だけを見るため、`filter == null ? true : x.Name.Contains(filter)` は EF Core とインメモリで何も絞りません（QuickER 版の Repository は条件演算子を翻訳しません）。
C# が評価する位置の `null` のパターンは、どの実装先でも `ArgumentNullException` になります。
射影（Select）・GroupBy・Join・算術式は未対応で、実行時例外になります（生 SQL か EF Core で回避してください）。

**ナビゲーションプロパティは述語にも並び替えキーにも書けません。**
`Where(o => o.Customer == null)` は `NotSupportedException` になります。
ナビゲーションは自分の列を持たないため、外部キー列で絞ってください（`Where(o => o.CustomerId == null)`）。
インメモリも同じく断ります（保存している行はナビゲーションを持たず、評価できないため）。
EF Core はこの述語を独自の結合へ翻訳するので、この制限はありません。

**`Skip` と `Take` は `CountAsync` と `AnyAsync` にも取得と同じ意味で効きます。**
`CountAsync` は同じクエリで `ToListAsync` が読む行の数を、`AnyAsync` は 1 行でも読むかを返します。
`Skip` か `Take` のあるクエリでは `ExecuteDeleteAsync` を使えません。
一括削除は条件に合う行をすべて消すので、文を 1 つも流す前に `NotSupportedException` で断ります。
条件で行を絞るか、そのページを読んでから、その行を消してください。
リモートの面には `Query()` が無く、名前付きクエリの件数はページングを持たないので、どちらにも関係しません。

**`ExecuteDeleteAsync` は、条件に合う行を消します。**
`cascadeDelete: true` では、カスケードに沿って子孫を先に消し、戻り値は消した行の数（条件に合う行と、その子孫を合わせた数）です。
消す行は、始めに条件へ合った行です。
子孫の削除で DB のトリガーが条件の列を書き換えても、始めに合った行を消し、途中で条件に合うようになった行は消しません。
QuickER 版 Repository は、そのキーを一時テーブル `quicker_deleted_keys` に置いて、削除の後に消します（カスケードで辿る子が無い表では使いません）。
SQL Server ではカスケードのすべての文を 1 つのコマンドで流すので、`CommandTimeout` は削除の全体に掛かります。
循環するカスケードは文を 1 つも流す前に `NotSupportedException` で断ります。
カスケードで辿る表はどれも 1 列の主キーを持つ必要があります。
複合主キーの子の表や主キーの無い子の表があると、カスケードの削除はどの実装先でも `InvalidOperationException` で失敗します。
QuickER 版とインメモリは 1 列の主キーの行しか扱わないので、こうした子を書くか消すグラフ保存も同じく失敗します。
条件にナビゲーションを書ける EF Core では、条件に合う行のキーを先に読み、そのキーで消すので、`o => o.OrderLines.Any()` のような条件でも、条件に合う行が子孫と一緒に消えます（子孫が消えた後で条件を評価し直しません）。

### NULL の補償

等値比較と IN 検索の null は、全バックエンドが C# / EF Core と同じ結論になるよう補償されます。

| 書いた式 | 生成される SQL |
|---|---|
| `col == null`（変数・式の評価結果が null のときも） | `col IS NULL` |
| `col != null`（同上） | `col IS NOT NULL` |
| `col != 値`（非 null） | `(col <> @p OR col IS NULL)` |
| `a == b`（列どうし） | `(a = b OR (a IS NULL AND b IS NULL))` |
| `a != b`（列どうし） | `(a <> b OR (a IS NULL AND b IS NOT NULL) OR (a IS NOT NULL AND b IS NULL))` |
| `list.Contains(col)`（null 要素あり） | `(col IN (@p0) OR col IS NULL)` |
| `!list.Contains(col)`（null 要素あり） | `(col NOT IN (@p0) AND col IS NOT NULL)` |
| `!list.Contains(col)`（null 要素なし） | `(col NOT IN (@p0, @p1) OR col IS NULL)` |

補償する理由は素の比較（`col <> @p` や `a = b`）が NULL の行を UNKNOWN で落とすのに対し、C# も EF Core も「NULL は非 null 値と等しくない」「両側 NULL は等しい」と読むためです。
null をそのままパラメータとして束縛すると `col = @p` になり、SQL の 3 値論理では全行が偽になります。
列の NULL 許容性は式木から確実には判定できないため、列の側は無条件に補償します（非 NULL 列では、追加した選言が成立しないだけで意味は変わりません）。

**補償しない組み合わせもあります。**
列と値の `==` は、「NULL の列は非 null 値と一致しない」という判断が SQL と C# で一致するため、素のままです。
関係演算子（`<` `<=` `>` `>=`）は null 対応の SQL 対応物が無いため、null をパラメータとして束縛します。
QuickER 版では、値オブジェクトの順序の演算子だけは例外で、`null` を最小の値とみなす演算子の意味で翻訳します。
`col < null` はどの行にも、`col <= null` は列が `NULL` の行に、`col > null` はそれ以外の行に、`col >= null` は全行に一致します。
null でない値との `col < v`・`col <= v` は列が `NULL` の行にも一致し、値オブジェクトの列どうしも同じ順で比べます。
これは生成の値オブジェクトが宣言する演算子の話で、手書きの値オブジェクトや部分クラスが宣言した順序の演算子は、利用者の `operator !`（下）と同じく断ります。

IN 検索には、表に収まらない場合がいくつかあります。

- コレクションに混ざった null は要素としてパラメータ化せず、列への `IS NULL` テストへ畳みます。
  SQL の `IN` はどの値も `NULL` とは一致しないため、そのまま束縛しても列が `NULL` の行には決して当たらないのに対し、C# も EF Core も「リストに null が入っていれば列が null の行は一致」と読むためです。
- null 要素を含まないリストの `IN` は、素の `col IN (...)` のままです。
  その否定だけを補償するのは、`!=` の列側とまったく同じ理由によります。
  C# も EF Core も「null は非 null 値のリストに含まれない、したがって否定は真」と扱うのに対し、素の `NOT IN` はその行を UNKNOWN で落とします。
- 全要素が null のリストは、null を畳んだ結果として比較する値が残らないため、`IS NULL` / `IS NOT NULL` 単独になります。
- 空リストは、`IN` が全行不一致・`NOT IN` が全行一致です（`IN ()` は不正な SQL のため定数条件へ倒します）。
  いずれも C# の `Contains` と同じ結論です。

既定でない比較器で比べるコレクションの `Contains` は、比較器を名指しした `NotSupportedException` で断ります。
比較器を渡して作った `HashSet`・そうした辞書のキー・比較器を渡した `Contains` が当たります。
既定と同じ比べ方の比較器（`StringComparer.Ordinal`）も、既定のインスタンスでなければ断ります。
DB は照合順序で比べ、渡した比較器とそろう保証が無いためです。
C# では比較器がどの値を等しいとみなすかを決めますが、`IN` は DB の規則で値そのものを比べるためです。
`null` の比較器と `EqualityComparer<T>.Default` は素の `IN` になります。
`Comparer<T>.Default` が素の `IN` になるのは、値そのものの順で比べる型（数の型・`char`・`bool`・列挙・`DateTime`・`DateTimeOffset`・`TimeSpan`・`DateOnly`・`TimeOnly`・`Guid`）のときだけです。
それ以外の型の `Comparer<T>.Default` は、型自身の `CompareTo` を走らせるので、nullable の形も含めて断ります。
比較器を渡さずに作った `SortedSet<string>` の比較器 `Comparer<string>.Default`（今のカルチャで比べる）・要素ごとの `CompareTo` を走らせる `Comparer<object>.Default`・値オブジェクトや自分で定義した型の既定の比較器が当たります。
`Equals` を上書きした型の値オブジェクトの `Contains` も、既定の等値がその上書きを走らせるので、同じ理由で断ります。
キーで答えるのに、列挙してもそのキーが出ない受け手（`ILookup`・`KeyedCollection`・`Hashtable` などの非ジェネリックの辞書）の `Contains` は、値のリストとして読めないので断ります。

`Contains` を `IN` にするのは、コレクション自身の `Contains` が既定の等値か、読める比較器で比べると分かるときだけです。
配列・`List<T>`・`LinkedList<T>`・`Queue<T>`・`Stack<T>`・`ArraySegment<T>`・`ImmutableArray<T>`・`ImmutableList<T>`・辞書の値・`ArrayList` は既定の等値で比べます。
LINQ の演算子（`Select`・`Where`・`Distinct`・`Concat` など）の結果の `Contains` は、結果の型を名指しした `NotSupportedException` で断ります。
こうした `Contains` の比べ方は .NET が決め、元のコレクションの比較器へ渡すことも、既定の等値で列挙することもあり、.NET の版で答えが変わりうるためです。
集合と辞書のキー（`HashSet<T>`・`SortedSet<T>`・`FrozenSet<T>`・不変の集合・`Dictionary`・`SortedDictionary`・`SortedList` のキー）は、上のとおり比較器で判定します。
包み（`Collection<T>`・`ObservableCollection<T>`・`ReadOnlyCollection<T>`・`ReadOnlySet<T>`・`ReadOnlyDictionary` のキーと値）は、包んだコレクションで判定します。
それ以外の `Contains`（自分で定義したコレクション型のものなど）は何で比べるか分からないので、型を名指しした `NotSupportedException` で断ります。
型は実際に走る `Contains` で判定するので、上の型を継いで `Contains` を上書き・実装し直した型も断ります。
静的な `Contains` を `IN` にするのは、`Enumerable.Contains` か `MemoryExtensions.Contains` のときだけです。
自分で定義した `Contains` という名前の拡張メソッドと `Queryable.Contains` は、メソッドかそれを宣言した型を名指しした `NotSupportedException` で断ります。
値をリスト（`.ToList()` か `.ToArray()`）にして渡してください。

否定は `NOT (...)` で包まずに演算子を反転します。
`!(a == b)` / `!(a != b)` には、反対の演算子を直接書いたときとまったく同じ補償が掛かります。
リストの `Contains` の否定も同様に、IN 句の組み立て側へ畳み込んで上記の `NOT IN` 形を出します。
値オブジェクトの順序の否定は、その順での補数の演算子へ反転します（`!(col > v)` は `col <= v`）。
ほかの値の順序の否定は、どちらかの側が `NULL` の行を残します（C# はその行の比較を偽と読み、否定を真と読みます）。
`!(col > v)` は `(NOT (col > @p) OR col IS NULL)` になり、列どうしは両方の列にこの項を足し、`null` の値との否定は全行に一致します。
否定の否定は打ち消し合い、`!(!(a != b))` は補償を保ったまま `a != b` として翻訳されます（三重以上も同じように畳み込まれます）。
等値・順序・IN 以外の否定は `NOT (...)` になります。
利用者が手書きした `operator !`（値オブジェクトに自前で宣言したもの）は SQL で走らせられないので、型を名指しした `NotSupportedException` で断ります。
否定は値で書いてください（`!x.IsActive.Value`）。
利用者が手書きした `==`・`!=`・`Equals` の多重定義・上書き（手書きの値オブジェクトや生成の値オブジェクトの部分クラスが宣言したもの）も、同じ理由でメンバーを名指しした `NotSupportedException` で断ります。
値で比べてください（`x.Code.Value == code`）。
列どうしの部分一致の否定（`!x.Name.Contains(x.Other)`）もその 1 つで、`NOT (... LIKE ...)` になり、どちらかの列が `NULL` の行は一致にも否定にも当たりません（C# はその行で例外になるので、`!= null` で外します）。

`object` を受ける `col.Equals(value)` は、値の実行時の型が列の型と違うと C# では偽です（`int` の列の `x.Id.Equals(10L)`）。
そのため、どの行にも一致しない条件へ翻訳し、その否定は全行に一致する条件へ翻訳します。
列と同じ型の null でない値との `col.Equals(value)` は `col == value` として翻訳し、否定を含めて `==` と同じ補償が掛かります。
`null`（`null` の定数か `null` を持つ変数）との `col.Equals(value)` はパラメータとして束縛しません：受け手が NULL 許容の値型（`x.Amount.Equals(null)`）なら列が `NULL` の行に一致し、ほかの受け手（文字列・値オブジェクト・NULL にならない値型）ではどの行にも一致せず、否定は `StringComparison` の有無に依らず `col IS NOT NULL` になります。
QuickER 版 Repository は、列に対して呼んだ `Equals`（`x.Col.Equals(value)`）だけを翻訳します：静的な `string.Equals(x.Col, value)` と値に対して呼んだ `Equals`（`value.Equals(x.Col)`）は `NotSupportedException` で断ります。
`Equals` を上書きした型の値オブジェクト（生成の値オブジェクトの部分クラスが `Equals(object)` か型つきの `Equals` を上書きしたもの。基底を呼ぶだけの上書きも含む）では、比べるとその上書きが走るので、`==`・`!=`・`Equals`・`IN` を上書きを名指しした `NotSupportedException` で断ります。
日付の部分を受け手か引数にした形（`x.At.Value.Date.Equals(day)`・`x.Day.Equals(x.At.Value.Date)`）も翻訳します。
同じ型のほかの列や日付の部分との `col.Equals(other)` は `col == other` として翻訳するので、両方が `NULL` の行に一致し、否定には `!=` と同じ補償が掛かります。
`StringComparison.OrdinalIgnoreCase` の `Equals` の否定にも `!=` と同じ補償が掛かります：値との否定は列が `NULL` の行を残し、列どうしは片方だけが `NULL` の行を残します。
`object` のリストの `Contains` は、実行時の型が列の型と違う要素を飛ばします（.NET と生成コードの `Equals(object)` は、そうした要素をどの行の値とも等しくしません）。
利用者のコードで `Equals(object)` を上書きした型の要素は、C# がその上書きを呼んでリストが行の値を含むかを決めるので、上書きを名指しした `NotSupportedException` で断ります。
静的な型が `object` の辺を持つ `==`・`!=`（`(object)x.Id == (object)value`・`x.Name == (object)value`）は C# では参照の比較なので、相手が `null` の定数のときを除いて `NotSupportedException` で断ります（EF Core 版 Repository は値どうしを比べます）。

> **既知の割り切り**：反転が効くのは `!` が比較に直接乗っている場合だけです。
> `!(a == b && c)` は De Morgan 展開されず、個別に補償された各項を `NOT (...)` で包んだ形になります。
> `NOT (UNKNOWN)` は UNKNOWN のままなので、括弧の内側で `NULL` により UNKNOWN になった行は結果から落ち、C#（インメモリ）や EF Core とは割れます。
> `NULL` があり得る場合は否定を比較側へ書いてください（`a != b || !c`）。
> こちらは反転を通るため両者と一致します。

簡易 DSL の `NOT` はこの割り切りに当たりません。
コード生成が C# を書く前に、ド・モルガンの法則で `NOT` を個々の比較まで押し下げるためです。
`NOT (qty < 10 OR name = 'x')` は `!(e.Qty < 10) && e.Name != "x"` と生成され、`!(... || ...)` の形で翻訳器へ渡ることはありません。
規則は 1 文で言えます。
`NOT` と `<>` は C# の否定と同じで `NULL` の行も一致し、文字列一致だけは `NULL` の行がどちら向きでも一致しません。
NULL 許容列への順序比較（`<` `<=` `>` `>=`）の否定には「列が `NULL`」を OR し、`NOT qty < 10` は `(e.Qty == null || !(e.Qty < 10))` と生成されます。
SQL の `NOT (qty < @p)` だけでは、`NULL` の行が UNKNOWN で落ちるためです。

> **既知の割り切り**：値オブジェクトの列で型付けしたパラメータには `null` を渡せます。
> QuickER 版は値オブジェクトの順で比べます（上の「補償しない組み合わせ」の段落）が、EF Core 版は比較を EF Core に任せ、その `null` との順序比較の否定がその順と一致するかを確かめていません。

簡易 DSL の文字列一致（`LIKE` / `CONTAINS` / `STARTSWITH` / `ENDSWITH`）も、NULL 許容列に対しては「列が `NULL` でないこと」を AND した形へエミットされます。
`NOT LIKE` も同じ前提の内側に入るため、`NULL` の行はどちらの向きでも一致しません。
SQL の `LIKE` は `NULL` の行を UNKNOWN で落とすので SQL 側では意味が変わりませんが、インメモリ実装は式木をコンパイルして実際に評価するため、この前提が無いと `NULL` の行で `NullReferenceException` になります。

### 簡易 DSL と名前付きクエリの制約

名前付きクエリはテーブルの Repository のメソッドになるので、Repository を生成するテーブルにだけ出ます。
主キーが 1 列でないテーブル（複合主キー・主キーなし）には Repository が無く、そのテーブルのクエリは生成されません。
QuickER はクエリごとに警告を出し、クエリとテーブルを名指しします。
Repository をまったく生成しない構成（QuickER 版 Repository・EF Core・インメモリのどれも生成しない）では、名前付きクエリも出ません。
この構成ではテーブルもクエリも警告しません（Repository を作らないことを構成として選んでいるため）。

簡易 DSL の条件が正しくないクエリは、そのクエリを名指しする警告とともに飛ばし、ほかは生成します。
構文エラー・存在しない列やパラメータ（クエリを書いた後に削除した列など）・NULL を許容しない列への `IS NULL` が当たります。
クエリ定義ダイアログと `set_query` は保存の前に条件を検証するので、これが起きるのは後から図が変わったときか、ファイルを手で書き換えたときです。

簡易 DSL の条件は SQL と同じく、`NOT` が `AND` より、`AND` が `OR` より強く結び付きます。
`a = 1 OR b = 2 AND NOT c = 3` は `a = 1 OR (b = 2 AND (NOT c = 3))` と読みます。
別のまとまりにしたいときは括弧で囲んでください。
キーワード（`AND`・`OR`・`NOT`・`IS`・`NULL`・`LIKE`・`IN`・`CONTAINS`・`STARTSWITH`・`ENDSWITH`）は大文字小文字を区別せず、`!=` は `<>` と同じ意味です。
文字列リテラルの中の `'` は `''` と 2 つ重ねて書きます（`name = 'O''Brien'` は `O'Brien` と比べます）。

簡易 DSL の `LIKE` リテラルでパターンとして解釈されるのは、先頭・末尾の `%` だけです（途中の `%` と `_` は検証エラー）。
SQL Server などの文字クラス `[...]` は特別扱いせず、角括弧そのものを含む文字列として一致します。
パターン記法が必要な検索は生 SQL で書いてください。

1 行を返す名前付きクエリ（`single`）を生 SQL で実装すると、SQL が返す行をすべて読み、先頭の 1 行を採ります。
多くの行を返し得る SQL では、SQL の側で絞ってください（SQL Server は `TOP 1`、SQLite は `LIMIT 1`。どの行が先頭に来るかが大事なら `ORDER BY` も書く）。

簡易 DSL の条件に書く整数リテラルは、比べる列の型（値オブジェクトの列なら包んでいる型）に収まる値でなければなりません。
`tinyint` の列に `= 256`、`smallint` の列に `= 32768`、符号なしの列に `= -1`、`ulong` を超える整数は受け付けません。
QuickER は警告して、そのクエリを生成せずに飛ばします。
そのまま生成すると、比較は常に偽（または常に真）で C# コンパイラが CS0652 を報告します。

整数の列と比べる小数点つきのリテラルは、C# が整数と `double` を比べるときと同じく、数として比べます。
`qty < 1.5` は 1 以下の行に一致し、`qty = 1.5` はどの行にも一致しません。
整数を包む値オブジェクトの列は、値オブジェクトの `Create` が整数しか受け取らないため、このリテラルを受け付けません（QuickER は警告して、そのクエリを飛ばします）。

> **既知の割り切り**：手書きの LINQ は検査しません。
> `Query().Where(x => x.Tiny == 256)` は CS0652 の警告つきでコンパイルでき、C# と同じくどの行にも一致しません。

> **既知の割り切り**：値オブジェクトの列と比べるリテラルは、その値オブジェクトの `Create` に渡され、値オブジェクト自身の規則（最大長・桁数とスケール）が掛かります。
> 生成時に調べるのは整数リテラルの範囲だけで、これらの規則は調べないため、規則に反するリテラルは、生成されたメソッドを呼ぶたびに `ValueObjectValidationException` になります。
> リテラルは列の定義に収めてください。

簡易 DSL の文字列一致は GuidKey の列には使えません。
対象は `CONTAINS`・`STARTSWITH`・`ENDSWITH` と、先頭か末尾に `%` を持つ `LIKE` です。
GUID の形に限った値オブジェクトは部分一致のメソッドを持たず、部分一致の意味も薄いためです。
QuickER は警告して、そのクエリを飛ばします。
完全一致の `LIKE`（`%` なし）と `=` は使えます。

`bool` とバイナリ（`byte[]`）の列の簡易 DSL の条件は、パラメータとの `=`・`<>`・`IN`・`IS [NOT] NULL` だけを書けます。
これらの型のリテラルは簡易 DSL に無く、順序比較（`<` など）を書いたクエリは、QuickER が警告して飛ばします。
`TimeSpan` の列の簡易 DSL の条件は、パラメータとの比較（順序比較を含む）・`IN`・`IS [NOT] NULL` を書けます。
`TimeSpan` のリテラルも簡易 DSL にありません。
`DateTimeOffset` の列の簡易 DSL の条件も同じ形を書け、`DateTimeOffset` のリテラルは簡易 DSL にありません。
浮動小数点（`float`・`double`）の列の簡易 DSL の条件は、数値リテラル・パラメータとの比較（順序比較を含む）・`IN`・`IS [NOT] NULL` を書けます。
`float` の列と比べるリテラルは、C# の `float` のリテラルとして読みます（`f = 0.1` は `0.1f` と比べます）。
指数表記（`1e10`）は簡易 DSL にありません。

`DateTimeOffset` の列を `DateTime` のパラメータ・リストと比べるクエリと、`DateTime` の列を `DateTimeOffset` のパラメータ・リストと比べるクエリは、QuickER が警告して飛ばします。
C# は `DateTime` を、実行する機械の時間帯で `DateTimeOffset` に変換するので、答えが機械で変わるためです。
パラメータは列の型（型の名前は `datetimeoffset`、`DateTime` の列なら `datetime`）で宣言するか、列で型付けしてください。

列で型付けしたパラメータは、その列の生成型になります（値オブジェクトが有効なら値オブジェクト、無効なら C# の型）。
型を借りる列はクエリの表に限らず、図のどの表の列でも構いません（`orders` のクエリの `customerId` を `customers.customer_id` で型付けできます）。
クエリ定義ダイアログのパラメータの列の一覧は、クエリの表の列を先に、ほかの表の列を「表.列」で表の名前の順に後ろに並べ、クエリの表を変えてもパラメータが型を借りる列は残します。
射影のフィールドと並び順は、クエリの表の列だけを指します。
列と、値オブジェクトの違うパラメータを比べる条件（`regions.region_code` で型付けした `regionCode` を使う `memo = @regionCode`）は型の食い違いなので、QuickER が警告してそのクエリを飛ばします。
型を借りた列が図から無くなったパラメータは、クエリとパラメータを名指しした警告でそのクエリを飛ばします。
その列やその表を削除してもクエリは書き換えず、GUI のステータスバーと `remove_column`・`remove_entity` のツールが、その列からパラメータの型を借りるクエリを「テーブル.クエリ」で名指しします。

射影の結果型名は生成 namespace のクラスになるため、そこにある別の型と衝突してはいけません。
QuickER は、生成されるクラス・インターフェイス（`OrderEntity`、`IOrderRepository`、`AmountValue` のような値オブジェクト）、ランタイムの型、生成コードが単純名で使うライブラリの型（`Task`・`Expression` など）と同じ名前を断ります。
生成コードの中で C# が別の意味に読む `_` と `notnull` も断ります。
生成コードの名前空間に使う `EntityFrameworkCore`・`InMemory`・`Repositories`・`SqlServer`・`Sqlite`・`Sync` も、出力の設定に依らず断ります。
自分で決めた名前空間と同じ名前は、選んだ出力の形でコンパイルできないときだけ、生成がエラーで知らせます（[生成が断る名前](code-generation.ja.md#生成が断る名前)を参照）。
エラーはクエリと型の名前を示します。
GUI のクエリ定義ダイアログと `set_query` も保存前に同じ検査をします。

> **既知の割り切り**：値オブジェクトのクラス名（`CustomerIdValue` など）と同じ名前のパラメータは、生成される条件式の中でそのクラスを隠し、生成コードがコンパイルできなくなります。
> クラス名は図と生成オプションから決まるため、パラメータ名の検査は対象にしていません。
> パラメータ名は camelCase にしてください。

### 型の名前

名前付きクエリでは、列から型を借りないパラメータ・射影のフィールドと、スカラーの戻り値の型を、次の表の名前で書きます。
名前はどの DBMS でも同じで、小文字で書きます。
DB の型の名前（`int`・`nvarchar(100)`）や C# の型の名前（`DateTime`）は使えません。
表の欄はその DBMS でなる C# の型で、「—」はその DBMS では使えない型です。

<!-- dialect-table: query-type-tokens -->

| 型 | SQL Server | PostgreSQL | MySQL | Oracle | SQLite |
|---|---|---|---|---|---|
| `boolean` | `bool` | `bool` | `bool` | `bool` | `bool` |
| `tinyint` | `byte` | `short` | `byte` | `byte` | `byte` |
| `smallint` | `short` | `short` | `short` | `short` | `short` |
| `int32` | `int` | `int` | `int` | `int` | `int` |
| `int64` | `long` | `long` | `long` | `long` | `long` |
| `decimal` | `decimal`（精度が必要） | `decimal` | `decimal`（精度が必要） | `decimal` | `decimal` |
| `money` | `decimal` | `decimal` | `decimal` | `decimal` | `decimal` |
| `float32` | `float` | `float` | `float` | `float` | `double` |
| `float64` | `double` | `double` | `double` | `double` | `double` |
| `string`・`ansistring`・`xml`・`json` | `string` | `string` | `string` | `string` | `string` |
| `fixedstring`・`ansifixedstring` | `string`（長さが必要） | `string` | `string`（長さが必要） | `string`（長さが必要） | `string` |
| `binary` | `byte[]` | `byte[]` | `byte[]` | `byte[]` | `byte[]` |
| `fixedbinary` | `byte[]`（長さが必要） | `byte[]` | `byte[]`（長さが必要） | `byte[]`（長さが必要） | `byte[]` |
| `date`・`datetime` | `DateTime` | `DateTime` | `DateTime` | `DateTime` | `DateTime` |
| `time` | `TimeSpan` | `TimeSpan` | `TimeSpan` | — | `TimeSpan` |
| `datetimeoffset` | `DateTimeOffset` | `DateTimeOffset` | `DateTime` | `DateTimeOffset` | `DateTimeOffset` |
| `guid` | `Guid` | `Guid` | `Guid` | `byte[]` | `Guid` |
| `rowversion` | `byte[]` | — | — | — | `byte[]` |

文字列とバイナリの型には長さ（`string(50)`）を、`decimal` には精度とスケール（`decimal(18,2)`）を書けます。
`time`・`datetime`・`datetimeoffset` には小数秒の桁数（`datetime(3)`）を書けます。
DBMS の範囲に入らない長さや精度は使えません。
たとえば `string(5000)` は、PostgreSQL では使えますが、上限が 4,000 の SQL Server では使えません（それより長い文字列は、長さを省いてください）。

クエリ定義ダイアログでは、型を一覧から選ぶか、直接入力します。
一覧には図の対象 DBMS で使える型が並び、長さや精度が必要な型には例を付けています。
使えない型を入力すると、欄の下に理由を表示し、代わりに使う型が分かるときはそれも示します。
そのまま OK を押すこともでき、クエリは入力どおりに保存されます。
`set_query` も同じクエリを保存し、使えない型を警告で知らせます。
**型を直すまで、コード生成はエラーで止まります。**

ダイアログと `set_query` は、図の対象 DBMS で使えるかを調べます。
別の DBMS を指定してコードを生成するとき（CLI の `--provider`）は、生成がその DBMS で調べるので、答えが変わることがあります。

### 省略できるパラメータ

簡易 DSL の名前付きクエリのパラメータは、引数が無いときに、そのパラメータを使う条件の項を外せます。
検索の画面のように、入力された欄だけで絞り込むクエリを 1 本で書くためのものです。
パラメータごとに次のどれかを選びます（クエリ定義ダイアログのパラメータの行の選択肢、MCP の `set_query` の `parameters` の `omit_when`）。

| 選択肢 | `omit_when` | 項を外すとき |
| --- | --- | --- |
| 常に使う（既定） | 書かない | 外さない |
| null なら外す | `null` | 引数が `null` |
| null・空なら外す | `null_or_empty` | 引数が `null` か空文字列 |

外すのは、最も外側の `AND` でつないだ項のうち、そのパラメータを使う項すべてです。
括弧で囲んだ `AND` の中の項も、最も外側の `AND` の項として数えます。
項が `OR` でつないだ群なら、外れたパラメータを使う選択肢だけを外し、すべての選択肢が外れると群ごと外します。
`order_id >= @minId AND (customer_id IN @customerIds OR memo = @memo)` で `memo` に `null` を渡すと `order_id >= @minId AND customer_id IN @customerIds` が残り、両方に `null` を渡すと `order_id >= @minId` だけが残ります。
すべての項が外れると、クエリはすべての行に当たり、並び順とページングだけが掛かります。

条件 `order_id >= @minId AND customer_id IN @customerIds AND memo = @memo` で、`customerIds` を「null なら外す」、`memo` を「null・空なら外す」にすると、次のメソッドが生成されます。

```csharp
Task<IReadOnlyList<OrderEntity>> SearchAsync(int minId, IReadOnlyList<int>? customerIds, string? memo, int take, int skip = 0, CancellationToken cancellationToken = default);

// order_id >= minId だけで絞る
var orders = await repository.SearchAsync(1, null, "", 20);
```

印を付けたパラメータは、生成するメソッドで `null` を受ける型になります（値型は `int?`、リストは `IReadOnlyList<int>?`）。
生成するメソッドは、印の無い項を `Where` で絞り、印を付けたパラメータの項を、引数があるときだけ `Where` で足します。
選択肢ごとに違うパラメータを使う `OR` の群は、引数のある選択肢から組んだ 1 つの `Where` で足します。
どの実装先でも、手で `if` を書いて `Where` を足したのと同じ行を返します。

印には次の規則があります。

- 印を付けたパラメータは、最も外側の `AND` の項と、その項になっている `OR` の群の選択肢でだけ使えます。
  その群は、どの選択肢もちょうど 1 つのパラメータを使い、それが印を付けたパラメータでなければなりません。
  選択肢を外して意味が保てるのは、外せる選択肢どうしの `OR` だけです（外せない `a` と並べた `a OR b` から `b` を外すと `a` だけになり、`NOT` の下の項を外すと向きが変わります）。
- 印は簡易 DSL のクエリでだけ使えます。
  生 SQL と手動実装のクエリは、条件を項に分けられません。
- 「null・空なら外す」は、リストでない文字列のパラメータでだけ選べます。
  空の値を持つのは文字列だけです。
  空白だけの文字列は空でないので、項を外しません。
- 空のリストは項を外しません。
  `IN` に空のリストを渡すと、どの行にも当たりません。
  リストの条件を外したいときは `null` を渡してください。

クエリ定義ダイアログと `set_query` は、`NOT` の下や上の規則に合わない `OR` の群で使った印のあるパラメータ・リストの「null・空なら外す」を保存の前に断ります。
生 SQL と手動実装のクエリの印は、`set_query` が保存の前に断ります。
クエリ定義ダイアログは、生 SQL と手動実装のクエリでは印の欄を表示せず、保存もしません。
文字列でないパラメータの「null・空なら外す」は、保存できますが、生成はそのクエリを名指しする警告とともにそのクエリだけを飛ばします。
クエリ定義ダイアログは欄の下に理由を表示し、`set_query` は警告で知らせます。
どちらも図の対象 DBMS での C# の型で判定するので、対象 DBMS を変えた後は、ダイアログを開き直すか生成の警告で確かめてください。
後から図が変わったときと、ファイルを手で書き換えたときは、生 SQL・手動実装のクエリの印とリストの「null・空なら外す」は生成時エラーになり、`NOT` の下やそうした `OR` の群で使った印のあるパラメータは警告とともにそのクエリだけを飛ばします。

リモートサービスでは、印を付けたパラメータのプロパティを本文から省けます。
サーバーは省いたプロパティを `null` として読み、説明書（[OpenAPI の説明書](code-generation-remote.ja.md#openapi-の説明書--generate-openapi)）もそのプロパティを必須にしません。

### null を受けるパラメータ（生 SQL・手動実装）

生 SQL と手動実装のクエリのパラメータには、項を外す印の代わりに「null を許す」を付けられます（クエリ定義ダイアログのパラメータの行のチェック、MCP の `set_query` の `parameters` の `allow_null`）。
生成するメソッドの引数は `null` を受ける型になります（値型は `int?`、参照型は `string?`）。
`null` のときの扱いは、生 SQL か手動実装のコードが決めます。
QuickER は生 SQL を項に分けないので、引数が `null` でも SQL をそのまま流し、パラメータに `NULL` を束縛します。

```sql
SELECT * FROM orders WHERE (@memo IS NULL OR memo = @memo)
```

この SQL のクエリで `memo` に「null を許す」を付けると、`SearchAsync(string? memo, ...)` が生成され、`null` を渡すとすべての行を返します。

「null を許す」には次の規則があります。

- 生 SQL と手動実装のクエリでだけ使えます。
  簡易 DSL のクエリは、[省略できるパラメータ](#省略できるパラメータ)の印で項を外します。
- リストのパラメータには使えません。
  `null` のリストは `IN` の展開ができず、`(@p IS NULL OR ...)` の形を書けないためです。

`set_query` は、簡易 DSL のクエリとリストのパラメータの「null を許す」を保存の前に断ります。
クエリ定義ダイアログは、簡易 DSL のクエリでは「null を許す」の欄を表示せず、保存もしません。
リストのパラメータの「null を許す」は、ダイアログでも確定の前に断ります。
後から図が変わったときと、ファイルを手で書き換えたときは、生成時エラーになります。

リモートサービスでは、「null を許す」のパラメータのプロパティも本文から省けます。
サーバーは省いたプロパティを `null` として読み、説明書もそのプロパティを必須にしません。

### クエリ定義ダイアログのクエリの一覧

クエリ定義ダイアログは、クエリを表ごとにまとめ、表の名前の順に並べます。
表の名前は大文字小文字を区別せずに比べ、それで同じなら区別して比べます。
表の選択肢とパラメータの列の一覧のほかの表も、同じ順に並べます。
図に無い表を指すクエリ（手で書き換えた図）は先頭にまとめます。

同じ表の中は図のクエリの順で、生成するメソッドもこの順に並びます。
一覧の下の「↑」「↓」は、選んだクエリを同じ表の 1 つ前・1 つ後のクエリと入れ替えます。
表の端のクエリはその向きへ動かせません。
OK を押すと、入れ替えた順が図に保存されます。
ほかの表のクエリの順は変わりません。

「追加」は、表を選んでいない新しいクエリを右に開きます。
表を選ぶまで、そのクエリは一覧に出ず、表のほかの欄は使えません。
表を選ぶと、その表のクエリの最後に入ります。
表を選ぶ前に一覧のほかのクエリを選ぶか、もう一度「追加」・「削除」・OK を押すと、そのクエリは保存せずに捨てます。
図に表が無いときは「追加」を押せません。
図に無い表を指すクエリも、表を選び直すまで表のほかの欄は使えません。

### クエリ定義ダイアログに出る欄

クエリ定義ダイアログは、実装方式と戻り値の型で使える欄だけを表示します。

| 欄 | 表示するとき |
| --- | --- |
| 条件 | 簡易 DSL |
| 生 SQL | 生 SQL |
| パラメータの項を外す印 | 簡易 DSL |
| パラメータの「null を許す」 | 生 SQL・手動実装 |
| 並び順 | 簡易 DSL で、戻り値が一覧・単一・射影 |
| Include（一緒に取得）と「集約をまとめて読む（IncludeGraph）」 | 簡易 DSL で、戻り値が一覧・単一 |
| ページング | 戻り値が一覧・射影 |
| 射影のフィールドと結果型名 | 戻り値が射影 |
| スカラーの型 | 戻り値がスカラー |

表示していない欄の値は図に保存しません。
入力した値は画面に残るので、実装方式や戻り値の型を戻すと元の値が見えます。
たとえば、並び順を付けた簡易 DSL の一覧を手動実装の件数へ切り替えても、並び順は保存されず、確定できます。

### パラメータ・射影のフィールド・並び順の順番

クエリ定義ダイアログでは、行の「↑」「↓」で、パラメータ・射影のフィールド・並び順を 1 つずつ上下に動かせます。
パラメータはこの順に生成するメソッドの引数になり、射影のフィールドはこの順に結果の型のプロパティになります。
並び順は、先頭が最も優先する列で、後ろの列はそこまでが同じ行どうしを並べます。

パラメータの順番を変えると、生成するメソッドの引数の順番が変わるので、呼び出し側も直してください。
**同じ型のパラメータどうしを入れ替えても、コンパイルエラーにはなりません**。
位置で渡している呼び出しは、値が入れ替わったままコンパイルが通ります。

### 名前付きクエリで一緒に読むナビゲーション

名前付きクエリには、結果の行と一緒に読むナビゲーションを指定できます（クエリ定義ダイアログの「Include（一緒に取得）」、MCP の `set_query` の `includes`）。
1 つの指定は、クエリの表のリレーション 1 本と、その端のどちらか 1 つです。
親の端は各行の親参照（`order.Customer`）を読みます。
子の端は子の一覧（`order.OrderLines`）か、1 対 1 のリレーションの 1 つの子を読みます。
自己参照のリレーションは、クエリの表に両方の端を持ちます。
親の端は `employee.Manager` を、子の端は `employee.Employees` を読み、1 つのクエリに両方を指定できます。
深さは 1 で、読んだ行のナビゲーションはその先へ辿りません。
もっと深く読むときは `Query()` に自分で書いてください（`Include(...).ThenInclude(...)`）。

名前付きクエリは、グラフ保存が書く集約もまとめて読めます（クエリ定義ダイアログの「集約をまとめて読む（IncludeGraph）」、MCP の `set_query` の `include_graph`）。
生成するメソッドは `Query()` の直後に `.IncludeGraph()` を呼び、その後ろにナビゲーションを並べます。
そのため、グラフ保存が書く子の一覧を孫まで読み、指定したナビゲーションはそれに足されます（[グラフ取得](#グラフ取得includegraph)）。
集約がすでに読むナビゲーションを指定すると、集約の側へまとまります。
親参照や、グラフ保存が書かない子も読みたいときは、ナビゲーションとして指定してください。
この印もナビゲーションと同じ規則に従い、ほかの形のクエリは警告が 1 件出て、印なしで生成します。

ナビゲーションを読めるのは、エンティティの行を返し（`list` か `single`）、簡易 DSL で実装したクエリだけです。
生 SQL で読めないのは、SQL Server の Repository が `Include` を QuickER の組み立てる 1 本の SQL で読むためです。
生成するメソッドは `Query()` の直後に `.Include(x => x.Navigation)` を呼ぶので、どの実装先でも手で書いた鎖と同じ行を返します。
SQL Server の Repository は、この場合も 1 本の文で読みます。

生成器が使えないナビゲーションは、クエリとリレーションを名指しする警告で外し、クエリのほかの部分は生成します。
対象は、図から消えたリレーション・ナビゲーションの無い端（多対多・複合キー・列を解決できない）・クエリの表が相手の端にいないので辿れない端・同じナビゲーションの 2 回目の指定です。
その端の表（子の端なら子の表、親の端なら親の表）の主キーが 1 列でないものも対象です。生成 Repository とインメモリは、ナビゲーションが辿った先の行を 1 列のキーで読むためです。
ほかの形のクエリ（件数・射影・生 SQL など）は警告が 1 件出て、ナビゲーションをどれも読みません。
ダイアログと `set_query` は保存の前にこれらを断るので、警告が出るのは後から図が変わったときか、ファイルを手で書き換えたときです。
マージ取込（DB・C# コード・Excel 定義書）は、同じリレーション（親と子の表が同じで列ペアも同じ）を見つけたとき、その Id を保ちます。
そのため、クエリに選んだナビゲーションは取り込み直しても残ります。

読んだナビゲーションの向こう側は、どの実装先でも埋めません。
読んだ親の子の一覧は空のまま、読んだ子の親参照は null のままです。
EF Core 版 Repository は、EF Core が `Include` の木の外で自分でつないだものを元に戻すので、ほかの Repository と同じグラフを返します。
親を共有する 2 つの行が 1 つの親のインスタンスを持つか、それぞれに持つかは実装先で違うので、頼らないでください。

Mapper は読んだ親を親の EditModel へ読み込みます（`orderEditModel.Customer`）。
親参照のプロパティは違う親の EditModel が入ると変更を通知するので、同じ EditModel へ読み直すと、結んだ表示も新しい親に変わります。
1 回の読み込み（`CreateEditModels`・`CreateEditModel`・`ApplyToEditModel` の 1 回の呼び出し）の中では、親が同じ行どうしが 1 つの親の EditModel を共有します。
主キーが 1 列の親の表は、関係がどの列を参照していてもその主キーで引くので、同じ親の行を指す 2 本の関係は 1 つの親の EditModel になります。
主キーが 1 列でない親の表は、関係が参照する列で引くので、同じ行を指す 2 本の関係でも親の EditModel は 1 つずつになります。
親の親（注文明細の注文と、その注文の顧客）も同じように読み込みます。
同じ親が、親の親を読んだ形と読んでいない形の両方で届くときは、読んだ方から補います。
複数の呼び出しで親を共有するときは、同じ `EditModelLoadContext` を渡してください。
外部キーでつないだ Entity で行が自分の下に来るとき（自己参照の表）は、読み込みはその行を自分の下にもう一度は出しません。
列の値は変えないので、輪になった外部キーはそのまま読まれ、外部キーを書き換えて直せます。
親の EditModel は、行と並べて表示するためのものです。
行の保存はそれを書きません。
`ApplyToEntity` は実体の親参照に触らず、親の編集は親の Repository でだけ保存されます。

Entity を読むコード（帳票や、Entity の型に結んだ一覧）で EditModel を表示するときは、Mapper の `CreateDisplayEntity` か `CreateDisplayEntities` で変換してください。
呼び出しのたびに、確定値から新しい Entity を組みます。
親参照は、EditModel が親の EditModel を持ち、行の外部キーが親のキーと合うときだけ書き、それ以外は null です。
親の親も同じく変換します（注文明細の注文と、その注文の顧客）。
グラフ保存が辿る子はそれぞれの行として変換しますが、親の子は変換しません。
1 回の変換の中では、同じ親の行は 1 つの Entity になります。同じ行とは、同じインスタンスか、新しい行でなければ同じ 1 列の主キーです。
自己参照の表では、一覧の行と、ほかの行が持つ親が、同じ行を指す別々の EditModel になることがあります。
このとき Entity の列と親参照は、一覧の行の側から採ります。
そのため、上司の行への編集は、上司が一覧のどこに並んでいても、部下の全員の表示に出ます。
複数の呼び出しで親を共有するときは、同じ `DisplayEntityContext` を渡してください。
一覧の変換は、削除の印の行と `Remove` で外した行を外します。単独で渡した削除の印の行は変換します。
Mapper のフック `OnDisplayEntityApplied` は変換が組んだ Entity ごとに 1 回呼ばれ、`OnEntityApplied` は呼ばれません。
先に親として組んだ Entity は、フックが呼ばれた後に、同じ変換の中で子が付くことがあります。
表示用の Entity は表示のためだけのものです。
Repository にも `AcceptSaved` にも渡さず、保存は親参照を書かない `ApplyToEntity` か `CreateEntity` で行ってください。

リモートサービスでは、ナビゲーションを読むクエリの応答だけが親参照を運びます。
応答は `RemoteJson.WithParentReferences` で書かれ、生成クライアントは同じ設定で読みます。
運ぶのはクエリが読んだ親だけで、null の親参照は書かず、受け手では null として読まれます。
汎用のエンドポイント（`GetAll`・`GetById` など）と保存の要求は、親参照を運びません。
手書きのエンドポイントで親を返すときも同じ形にします。
サーバーでは `RemoteServerEngine.ExecuteAsync(context, handler, resultOptions)`、手書きのクライアントでは `InvokeAsync` / `InvokeNullableAsync`（`responseOptions`）に `RemoteJson.WithParentReferences` を渡してください。

図に無いナビゲーションは、エンティティの partial クラスに `[NavigationReference]` 属性つきで手で書けます。
ランタイムが読むのは `PrincipalColumn`・`DependentColumn`・`IsCollection`・`Cascade`・`IsParentReference` です。
表の名前・`ConstraintName`・`OnDelete`・`OnUpdate` は読みません。
親参照は、生成されるものと同じく `IsParentReference` と `[JsonIgnore]` を付け、グラフ保存がそのナビゲーションを辿るべきでない限り `Cascade` は付けないでください。
EF Core 版 Repository では、モデルにもリレーションを構成する必要があります（`OnModelCreatingPartial`）。
このナビゲーションは図に無いので、名前付きクエリでは読めません。
`Query().Include(...)` で読み、手書きのエンドポイントから上の設定で返してください。
後から図にそのリレーションを足すと、生成し直したエンティティが同じナビゲーションを宣言し、メンバーの重複でビルドが失敗します。
そのときは手書きのほうを消してください。

### 大文字小文字・空白・日付部品

文字列一致で大文字小文字をどう扱うかは、格納先に委ねられています。
`LIKE` は修飾なし（`LOWER` も `COLLATE` も付けない）で出力されるためです。
そして格納先どうしで食い違います。

| バックエンド | `Contains` / `StartsWith` / `EndsWith` の判定 |
|---|---|
| SQL Server | 列の照合順序に従う（既定の `..._CI_AS` なら大文字小文字と、全角と半角を区別せず、全角の空白も半角の空白と同じに扱う）。Unicode でない列（`char`・`varchar`）では列の値の末尾の空白を数えず、パターンの空白は数える |
| SQLite | 組み込みの `LIKE` が ASCII の英字だけを畳む（`A` は `a` に一致し、`Á` は `á` に一致しない） |
| EF Core | プロバイダ任せで、やはり格納先次第 |
| EF Core（PostgreSQL） | データベースの既定の照合順序（`en_US.utf8` などの決定的な照合順序）で、大文字小文字を区別する |
| EF Core（MySQL） | 既定の照合順序 `utf8mb4_0900_ai_ci` は、大文字小文字とアクセントと、全角と半角を区別せず（全角の空白も半角の空白と同じに扱う）、合成済みの文字と分解形を同じとみなし、`ß` と `ss` も同じとみなす。値オブジェクトの列では 3 つの呼び出しともこれに従う。素の string の列の `StartsWith` と `EndsWith` だけは例外で、大文字小文字を区別し、パターンの末尾の空白を数えない |
| EF Core（Oracle） | 既定のバイナリ比較（`NLS_COMP=BINARY`）で、大文字小文字を区別する |
| インメモリ | 式木を C# として評価するため序数比較になり、素の string 列でも値オブジェクトでも区別する |

QuickER 版では、`Equals(..., StringComparison.OrdinalIgnoreCase)` は `LOWER(col) = LOWER(@p)` へ変換されますが、畳み方はやはりエンジン任せです（SQLite では ASCII のみ）。
`Equals(..., StringComparison.Ordinal)` は `==` と同じに変換するので、列の照合順序で比べます。
カルチャの値（`CurrentCulture`・`CurrentCultureIgnoreCase`・`InvariantCulture`・`InvariantCultureIgnoreCase`）は、値を名指しした `NotSupportedException` で断ります。
どの文字列を等しいとみなすかをカルチャの規則（ソフトハイフンのような無視する文字・合成済みの文字と分解形）が決め、DB の照合順序はその規則に従わないためです。
EF Core 版も、`Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）で同じ値を、どのプロバイダでも値を名指しした `InvalidOperationException` で断ります。
対象は `Equals`・`string.Equals`・`Contains`・`StartsWith`・`EndsWith`・`IndexOf`・`string.Compare` です。
`QuickErDbContext` へ直接書いたクエリ・`ExecuteUpdate` の `WHERE`・並び替えのキーは確かめず、プロバイダ任せです。
MySQL はエラーなしに自分の規則で比べ、ほかのプロバイダは断ります。

影響が出るのはハイブリッド構成です。
マルチターゲットや「サーバーへリモート・ローカルコピーへ直結」の構成は同じ述語を 2 つのエンジンで走らせるため、サーバー側では大文字小文字を区別しない検索が、ローカル側では区別する検索になり得ます。

MySQL では、等値の比較も照合順序が決めます。
`x.Name == "a"`・`x.Name != "a"`・`IN` のリストは、文字列一致と同じく `a`・`A`・`á`・`ａ`（全角）を同じ値とみなし、C# とインメモリ実装は序数で比べます。
MySQL の既定の照合順序は末尾の空白も比べるので、`a` と `a ` は別の値で、`a ` と末尾が全角の空白の `a　` は同じ値です。
SQL Server も等値を列の照合順序で比べ、既定の照合順序では大文字小文字と、全角と半角を区別せず、末尾の空白を無視します。
全角の空白は半角の空白と同じに扱われるので、末尾の全角の空白も無視され、`a`・`a `・`a　` は同じ値です。
PostgreSQL と Oracle は既定では等値を序数で比べます。

`Query()` の述語の `string.IsNullOrEmpty` と `string.IsNullOrWhiteSpace` は `NULL` でも真になり、両 SQL エンジンで C# と同じ結果を返します。
SQL Server の空の判定は `DATALENGTH` で行います（`= ''` は末尾の空白を無視するため、空白だけの値も空とみなしてしまいます）。
`IsNullOrWhiteSpace` は `char.IsWhiteSpace` が空白とする文字（タブ・改行・ノーブレークスペース・全角空白など）をすべて数えます。
SQL Server の判定はバイナリの照合順序で比べるので、列の照合順序に依りません。
照合順序が重みを持たない文字（絵文字など）だけの値は、C# と同じく空白とみなしません。

SQL Server の固定長の列（`nchar(n)`・`char(n)`）は値を空白で詰めて格納し、詰めたまま返します。
そのため `nchar(n)` の列の `EndsWith` は詰めた値に対して比べ、これはリポジトリが読み戻した値へ C# で当てた結果と同じです。
Unicode でない列（`char(n)`・`varchar(n)`）の文字列一致は、列の値の末尾の空白を数えません。
`char(4)` の列の `a   ` も `varchar` の列の `a ` も `EndsWith("a")` に一致し、読み戻した値へ C# で当てた結果（一致しない）と食い違います。
インメモリ実装は値を詰めずに持ち、そのまま比べるため、結果が食い違うことがあります。

PostgreSQL の `char(n)` の列も値を詰めて返し、`=`・`IN`・ワイルドカードの無い `LIKE` は末尾の空白を無視します。
そのため `x.Code == "a"` は C# で読み戻すと `a` の後ろに空白が続く行に一致します。
MySQL の `char(n)` の列は末尾の空白を落として返すので、`a ` と書いた値は `a` で戻ります。

Oracle は空文字列を `NULL` として持ちます。
列に書いた空文字列は `null` で戻り、`NOT NULL` の列は空文字列を断ります。
変数に入れた空文字列（`var empty = "";`）との比較は `NULL` との比較になります：`x.Name != empty` はどの行にも一致せず、`""` を含む `IN`・`NOT IN` のリストは `NULL` を含むリストと同じに振る舞います。
手書きの LINQ にリテラルで書いた同じ比較は、別の形に変換されます：`x.Name == ""` は `IS NULL` になって `NULL` の行に一致し、変数の `x.Name == empty` はどの行にも一致しません。
`string.IsNullOrEmpty` は、読み戻した値へ C# で当てた答えと同じです。
簡易 DSL の条件の文字列のリテラルは変数として生成するので、名前付きクエリは変数と同じに比べます。

バイナリ（`byte[]`）の列の等値と `IN` はバイトの列で比べます。
インメモリ実装も同じで、配列の参照ではなく中身で比べます。
配列を受け手にした `Contains`・`Equals`・比較器に `null` か既定の比較器を渡した `Contains` も同じです。
ほかの比較器を渡した `Contains` は、その比較器で比べます。
SQL Server は末尾の `0x00` だけが違う値を等しいとみなします（短い側を `0x00` で詰めてから比べるため）。
固定長の列（`binary(n)`）は値を `0x00` で `n` バイトに詰めて保存し、詰めたまま返します。
SQL Server の QuickER 版 Repository は長さも比べるので、可変長の列では `0x01` と `0x0100` は別の値になり、読み戻した値へ C# で当てた答えと同じです。
固定長の列とは、比べる値をその列へ保存したときの値に直してから、長さまで比べます。
短い値は `0x00` で `n` バイトに詰め、超えた分が `0x00` だけの長い値は `n` バイトに切ります（`binary(4)` の列と比べる `0x01` と `0x0100000000` は、どちらも `0x01000000` を持つ行に一致します）。
超えた分に `0x00` でないバイトを含む値はその列に保存できないので、どの行とも等しくありません。
長さを宣言した可変長の列（`varbinary(n)`）も、超えた分が `0x00` だけの長い値は `n` バイトに切って保存するので、比べる値も同じく切ります（`varbinary(4)` の列と比べる `0x0100000000` は `0x01000000` を持つ行に一致します）。
短い値はそのまま比べます。

> **既知の割り切り**：SQL Server の EF Core 版 Repository は SQL Server の比べ方のままで、可変長の列では末尾の `0x00` だけが違う値を等しいとみなします（`value` が `0x01` のとき、`x.Data == value` は `0x0100` を持つ行にも一致します）。
> 比較の SQL は EF Core が書き、QuickER はその形を変えられないためです。
> 固定長の列との比較は、QuickER 版 Repository と同じ答えになります。

> **既知の割り切り**：MySQL の EF Core 版 Repository は、`binary(n)` の列の値を `0x00` で詰めて保存しますが、比べる値は詰めずにバイトの列のまま比べます。
> そのため、`binary(n)` の列へ書いた短い値は、書いた値では見つからず、詰めた値で見つかります（`binary(4)` の列へ書いた `0x01` は、`0x01000000` との比較でだけ一致します）。

Oracle は空文字列と同じく空のバイナリを `NULL` として持ちます。
空の `byte[]` との比較は `NULL` との比較になります：`x.Data != empty` はどの行にも一致せず、空の配列を含む `IN`・`NOT IN` のリストは `NULL` を含むリストと同じに振る舞います。

`TimeSpan` の列の比較は C# と同じく値の長さで比べます。
列の型が持てる値には範囲があります：SQL Server の `time` は 0〜24 時間未満、PostgreSQL の `time` は 0〜24 時間、MySQL の `time` は ±838:59:59 です（PostgreSQL の `interval` は負の値も 1 日以上の値も持ちます）。
SQL Server の QuickER 版 Repository は、`time` の列と範囲の外の値（負の値と 1 日以上の値）の比較を、C# と同じ答えの条件に置き換えます。
等値はどの行にも一致せず、`<>` は `NULL` の行を含む全行に一致し、`x.Clock < oneDay` は `NULL` でない全行に一致します。
`IN` のリストの範囲の外の要素はどの行にも一致しません。
PostgreSQL の EF Core 版 Repository は、クエリ（名前付きクエリ・`Query()` に書いた手書きの LINQ・`IN` のリストの要素）では、`time` の列を範囲の外の値とも C# と同じ答えで比べます。
範囲の外の値は書き込みません：`InsertAsync`・`UpdateAsync`・`BulkInsertAsync`・グラフ保存は、日の部分を落として保存せずに、PostgreSQL の `22008: time out of range` で失敗します。

> **既知の割り切り**：PostgreSQL の EF Core 版 Repository は、`cascadeDelete` なしの `ExecuteDeleteAsync` の条件と、`QuickErDbContext` へ書いた `ExecuteUpdate` の条件では、`time` の列の範囲の外の値を断ります（`22008: time out of range`）。
> EF Core が 2 つのコマンドを同じに報告するので、そこでは値が列の型のまま送られるためです。
> `cascadeDelete: true` の `ExecuteDeleteAsync` は、一致する行のキーを先にクエリで読むので、C# と同じ答えになります。

> **既知の割り切り**：SQL Server の EF Core 版 Repository は、`time` の列と比べる範囲の外の `TimeSpan` を送れず、SqlClient が `OverflowException` で断ります。
> EF Core は値を列の型（`time`）で送り、SQL Server には `time` の列とそのまま比べられるほかの型が無いためです。

> **既知の割り切り**：MySQL の EF Core 版 Repository は、`time` の列と比べる ±838:59:59 の外の値を、端の値（838:59:59）に丸めて比べます。
> 例外にならずに C# と違う答えになるので、比べる値はその範囲に収めてください。

> **既知の割り切り**：SQLite は `TimeSpan` を文字列（`hh:mm:ss.fffffff`、1 日以上は `d.hh:mm:ss`）で持ちます。
> 等値と `IN` はどの値でも C# と同じ答えですが、順序比較（`<` など）と並び替えは文字列の順になり、0〜24 時間未満の値どうしでだけ C# と同じ答えになります。
> EF Core 版 Repository は、`TimeSpan` の列の順序比較と並び替えを断ります（EF Core の SQLite プロバイダの制限）。

> **既知の割り切り**：ほかのプログラムが SQLite の `TimeSpan` の列に `30:10:00` のような日の無い 24 時間以上の時刻を保存していると、その行の読み取りは例外になります。
> 日を付けて `1.06:10:00` と保存してください。
> EF Core 版 Repository がエンティティを読むときだけは、プロバイダが 30 日と 10 時間と読みます。

`DateTimeOffset` の列の比較は C# と同じく瞬間で比べます。
時差が違っても同じ瞬間を表す 2 つの値は等しく（`2024-01-01 12:00 +09:00` と `2024-01-01 03:00 +00:00` は等しい）、`<` は局所の時刻でなく瞬間の順で比べます。

> **既知の割り切り**：SQLite は `DateTimeOffset` を文字列（`yyyy-MM-dd HH:mm:ss.FFFFFFF+hh:mm`）で持ち、文字列として比べます。
> 等値・`IN`・順序比較・並び替えは、時差の同じ値どうしでだけ C# と同じ答えになります。
> 時差の違う値は文字列で比べるので、時差の違う同じ瞬間は等しくなりません。
> EF Core 版 Repository は、`DateTimeOffset` の列の順序比較と並び替えを断ります（EF Core の SQLite プロバイダの制限）。

> **既知の割り切り**：SQLite の `DateTimeOffset` の列に時差の無い値（SQL の `CURRENT_TIMESTAMP` や `datetime()` が書く形）があると、UTC（時差 0）と読みます。
> 条件は時差つきの文字列で比べるので、読んだ値を条件にしても、その行には当たりません。

> **既知の割り切り**：EF Core 版 Repository では、PostgreSQL の `timestamp with time zone`（`timestamptz`）の列は UTC（時差 0）の値だけを扱えます。
> Npgsql は時差 0 でない `DateTimeOffset` の書き込みと、比べる値としての送信を `ArgumentException` で断るので、値は先に `ToUniversalTime()` で変換してください。
> 読み戻した値の時差は 0 です。

> **既知の割り切り**：PostgreSQL の `time with time zone`（`timetz`）の列は、日付を持たずに時刻と時差を持ちます。
> PostgreSQL は 2 つの値を UTC の時刻で比べてから時差で比べるので、C# と違い、時差の違う同じ瞬間の 2 つの値は等しくなりません。
> Npgsql は日付を書かず、読み戻した値の日付は 0001-01-02 になります。

> **既知の割り切り**：手書きの LINQ で `DateTimeOffset` の列を `DateTime` と比べる式（`Query().Where(x => x.At == dateTime)`）は、C# が `DateTime` を実行する機械の時間帯で変換するのでコンパイルできます。
> 簡易 DSL はこの比較を断りますが、QuickER は手書きの LINQ を検査しないので、`DateTimeOffset` を渡してください。

`DateTime` の列を `DateTimeOffset` の値と比べると、C# は列の値を実行する機械の時間帯で変換し、SQL はその変換を繰り返せないので、QuickER 版は変換を名指しした `NotSupportedException` で断ります。
列の側の数でないほかの変換（利用者の変換演算子 `(string)x.Code` など）も同じです。
列は変換せずに比べ、値の側を変換してください。

浮動小数点の列の比較は C# と同じく 2 進の浮動小数点の値で比べます。
`float` の列を `double` の値と比べると、C# と同じく列の値を `double` へ広げて比べるので、`0.1f` を持つ行は `0.1` と等しくありません。
整数の列を浮動小数点の値と比べると、C# と同じく列の値をその型へ変換して比べます：`float` は 2^24 を超える整数を丸め、`double` は 2^53 を超える整数を丸めます（16777217 を持つ行に `x.Qty == 16777216f` が一致します）。
SQLite の QuickER 版 Repository は、この比較を EF Core 版 Repository と同じく `REAL` で行います（`CAST(col AS REAL)`）。
SQL Server の QuickER 版 Repository は、整数の列の `float` への変換を `CAST(col AS real)` で書くので、列の値を C# と同じく単精度へ丸めます。
`-0.0` と `0.0` は等しく、SQLite・MySQL・Oracle は `-0.0` を `0.0` で読み戻します。

> **既知の割り切り**：QuickER は NaN と無限大を扱いません。
> SQL Server・MySQL と SQLite の EF Core 版 Repository は書き込みも比較もできず、PostgreSQL と Oracle は NaN を自分自身と等しく、どの値より大きいとみなします。

> **既知の割り切り**：MySQL の `float` の列は、値を有効数字 6 桁に丸めて読み戻し（`16777216` は `16777200` で戻ります）、`float` の最大と最小の値を書けません。
> 等値と `IN` は、`0.1` のように単精度で丸まる値と一致しません（リテラルでもパラメータでも同じです）。
> こうした列は範囲（`<`・`>`）で比べるか、`double` の列を使ってください。

> **既知の割り切り**：MySQL の EF Core 版 Repository は、整数の列と浮動小数点の値を、列を丸めずに比べます（C# は `float` なら 2^24、`double` なら 2^53 を超える整数を丸めます）。

> **既知の割り切り**：Oracle の `FLOAT`（`NUMBER` 系）の列の値は、EF Core 版 Repository が `decimal` を通して書くので、有効数字 15 桁に丸まり、非正規化数は 0 になり、`decimal` の範囲の外の値は書けません。
> 2 進の値のまま持つには `BINARY_DOUBLE` を使ってください。

> **既知の割り切り**：SQLite には単精度の型が無いので、手書きの LINQ で整数の列を `float` と比べる式は、C# と違って列を丸めません。
> SQLite では型の名前 `float32` も `double` になるので、名前付きクエリはこの比較を作りません。
> SQLite の QuickER 版 Repository は、その `float` への変換をさらに `double` へ変換する式（`(double)(float)x.Qty`）を `NotSupportedException` で断ります。
> SQLite は広げる前に列の値を `float` へ丸められないためです。
> 列は `float` へ変換せずに比べるか、値の側を変換してください。

日付部品（`Year`・`Month` など）へ変換されるのは、読み出し元が `DateTime` / `DateOnly` / `DateTimeOffset`（いずれも nullable を含む）の列である場合だけです。
同名のプロパティを別の型に持たせても、日付部品とは見なしません（値オブジェクトへ partial で足した場合など）。
気づかないうちに `YEAR([col])` になる代わりに、`NotSupportedException` で失敗します。
`DateTimeOffset` の列の日付部品は、C# と同じく値が持つ時差のまま取り出します（`2024-01-01 05:00 +09:00` は 2024 年・5 時）。

SQL Server の QuickER 版 Repository と EF Core 版 Repository は、比べる値が列の型にそのまま入るときだけ、値を列の型で束縛します。
入らない値は値の型で束縛するので、比較は C# と同じ答えになります。
対象は、整数の列と小数や範囲の外の整数（`x.Qty < 1.5`・`x.Tiny < 300`）、整数の列とすべての `float`・`double` の値、`real` の列がそのまま持てない `double`（`float` のプロパティと比べる `x.Ratio == 0.1`）、列の精度とスケールより桁の多い decimal、`money`・`smallmoney` の列と範囲の外か小数 4 桁を超える数（`x.Price == 1.23456m`）、`date` の列と時刻つきの日時、`smalldatetime` の列と分ちょうどでない値・範囲の外の値、`datetime` の列が読み戻せない値（次の段落）、Unicode でない列（`varchar`・`char`）と ASCII の外の文字です。
このときサーバーはその比較のために列の側を変換するので、列のインデックスが使われないことがあります。
`datetime` の列は 1/300 秒の刻みで値を持ち、1 の位が 0・3・7 の整数のミリ秒（`.000`・`.003`・`.007`）で読み戻し、C# は読み戻した値で比べます。
`datetime` の列が読み戻せない値（`.004`・1 ミリ秒より細かい値・1753-01-01 から 9999-12-31 23:59:59.997 の外の値）は、その値以下で最後の読み戻す値の 1 ミリ秒後へ置き直して `datetime2` で送ります。
互換レベル 130 以上の SQL Server は、`datetime` の列と `datetime2` の値を正確な刻み（`.0033333`）で比べるので、置き直さないと、読み戻す値と刻みの間の値（`.0031` など）が C# と違う答えになります。
置き直した値はどの互換レベルでも C# と同じ答えになります。
EF Core 版 Repository では、クエリのすべてのパラメータ（名前付きクエリ・手書きの LINQ の `Query()`・IN のリストの要素・`Contains` のパターン）と、`ExecuteDeleteAsync` の条件が対象です（[EF Core モード](code-generation-backends.ja.md#ef-core-モードgenerateefcorerepositories)を参照）。
PostgreSQL の EF Core 版 Repository も、`date` の列と比べる時刻つきの `DateTime` を同じように扱って `timestamp` で送り、クエリでは `time` の列と比べる範囲の外の `TimeSpan` を `interval` で送ります。
日付部品（`x.At.Value.Date == day`）には使える列の型が無いので、SQL Server の QuickER 版 Repository は、日付部品と比べる `DateTime` を IN のリストの要素も含めて `datetime2` で送ります。

> **既知の割り切り**：EF Core 版 Repository では、手書きの LINQ に書いた定数はパラメータになりません。
> EF Core は定数を SQL へ書き込み、Unicode でない列と比べる文字列の定数は Unicode でない文字列で書くので、ASCII の外の文字は `?` に変わり、`?` を持つ行に一致します（`Query().Where(x => x.Code == "日本")`）。
> こうした値は変数で渡してください（EF Core はパラメータで送ります）。
> 簡易 DSL の条件の文字列のリテラルは変数として生成するので、名前付きクエリは C# と同じ答えになります。
> 同じく、SQL Server の `datetime`・`smalldatetime` の列と比べる `DateTime` の定数は列の型のリテラルで書かれるので、列が持てない値は比べる前に列の精度へ丸められます（`smalldatetime` の列と比べる `x.At == new DateTime(2024, 1, 1, 10, 0, 40)` は 10:01 に一致します）。
> 列が持てる値は C# と同じ答えになります。
> SQL Server と PostgreSQL では、`date` の列と比べる `DateTime` の定数は `date` のリテラルで書かれるので、時刻を落としてから比べます（`x.Day < new DateTime(2024, 1, 1, 12, 0, 0)` は 1 月 1 日の行に一致しません）。
> EF Core は列を読まないメソッド呼び出しの値（`x.Day < Today()`）も定数として書くので、ここに書いたことはその呼び出しにも当てはまります。
> PostgreSQL では、`DateTime` の定数のリスト・配列を `timestamp` の列と比べると（`new[] { new DateTime(2024, 1, 1) }.Contains(x.At)`）、`NotSupportedException` で失敗します。
> リストを変数に入れて渡してください（EF Core はパラメータで送ります）。
> 簡易 DSL は日付のリテラルを持たず、IN のリストをパラメータで渡すので、名前付きクエリには当たりません。

> **既知の割り切り**：SQL Server・PostgreSQL・Oracle の EF Core 版 Repository では、整数の列と decimal の列の比較（`Query().Where(x => x.Qty > x.Price)`）が、桁あふれで失敗することがあります。
> EF Core は整数の列を decimal の列の型（`decimal(10,2)` など）へ CAST するので、その型に入らない桁の整数を持つ行が 1 行でもあると、クエリ全体が失敗します。
> QuickER 版 Repository と MySQL の EF Core 版 Repository は、失敗せずに 2 つの列を比べます。
> EF Core 版 Repository では、列の側に書いた縮める変換（`Query().Where(x => (short)x.Id == -1)`）が C# のように折り返さないので（SQL Server・PostgreSQL・Oracle は変換先の型に入らない値の行で失敗することがあり、SQLite と MySQL は変換が無いものとして列を比べます）、列は変換せずに比べ、値の側を広げてください。
> 符号だけを変える変換（`(uint)x.Id`・`(ulong)x.Id`）も C# のように負の値を折り返さないので、負の値を持つ列では、プロバイダーによって答えが変わるかクエリが失敗します。
> 列は変換せずに比べ、値の側を変換してください。
> 並び替えのキーに書いたこうした変換（`OrderBy(x => (uint)x.Id)`・`OrderBy(x => (int)x.Ratio)`）も C# のようには並ばず、行は DB 自身の変換の値で並び（MySQL は変換の前の値で並びます）、EF Core の SQLite のプロバイダーは `ulong` へ変換したキーの並び替えを断ります。
> 並び替えは、列を変換せずにキーにしてください。
> 簡易 DSL の条件は列と値だけを比べるので、名前付きクエリはこの形になりません。

> **既知の割り切り**：EF Core 版 Repository は、`int` の列と比べる `char` の値（`letter` が `char` のときの `Query().Where(x => x.Id > letter)`）を、C# が比べる数でなく文字列として送ります。
> `bigint` の列と比べる値は数として送ります。
> プロバイダーと条件の形によって、クエリが失敗するか（PostgreSQL・SQL Server・Oracle と、MySQL の `ExecuteDeleteAsync`）、エラーなしに答えが変わります（`ExecuteDeleteAsync` と `QuickErDbContext` へ書いた `ExecuteUpdate` の SQLite、クエリの MySQL）。
> 値は数にして渡してください（`(int)letter` か `int` の変数）。
> QuickER 版 Repository は数を束縛します。

> **既知の割り切り**：QuickER 版 Repository は、列の側に書いた、SQL で同じにできない形で列の値を変えうる変換を、変換を名指しした `NotSupportedException` で断ります。
> 断るのは、縮める変換（`Query().Where(x => (short)x.Id == -1)`）・decimal の列の `(int)x.Amount`・`ulong` への変換（`(ulong)x.Id`）・符号なしの型から同じ大きさの符号付きの型への変換（`uint` のプロパティの `(int)x.Count`）です。
> C# は比べる前に行ごとの値を折り返すか小数部を落とし、SQL の `CAST` はどれも同じにならないので、列は変換せずに比べ、値の側を変換してください。
> `ulong` への変換を断るのは、折り返した値が `bigint` に入らないためです。
> 値の側の変換（`x.Id == (int)ratio`）は、束縛の前に C# と同じに当たるので、自由に書けます。

32 ビット以下の符号付きの整数の列を、その値が入る符号なしの型へ符号だけを変える変換（`(uint)x.Id`・`(ushort)x.Small`・`(byte)x.Tiny`）は翻訳し、C# と同じ答えになります。
負の値には変換先の型の 2^n を足して折り返し（`CASE WHEN [Id] < 0 THEN CAST([Id] AS bigint) + 4294967296 ELSE [Id] END`）、NULL の列は NULL のままです。
SQL Server ではこの列と比べる符号なしの値を `bigint` で送ります。
SQLite は `[Column]` を付けた手書きの `ulong` のプロパティ（と `ulong` を持つ値オブジェクト）を同じビットの `long` で保存するので、QuickER 版 Repository はこの列の等値を保存した値のまま比べます。
エンティティとそのキーを読むと元の `ulong` に戻りますが、生 SQL の射影と単一値を `ulong` で読むと、負の数で保存された値を断ります。
大小の比較（`x.Huge > value`）と、C# が `float`・`double` で行う比較・`Contains`（`x.Huge > 0.5`）は `NotSupportedException` で断ります。
この列での並び替え（`OrderBy(x => x.Huge)`）は、C# と同じく符号なしの値の順に並べます。
EF Core 版 Repository は、この列の大小の比較と並び替えを断ります（EF Core の SQLite プロバイダの制限）。
`decimal` の列と比べる `long` の範囲を超える `ulong` の値は、その `decimal` として送り、SQLite は `REAL` として比べるので、2^64 の近くで下の桁だけが違う値は等しいとみなされます。

> **既知の割り切り**：PostgreSQL と MySQL は日時をマイクロ秒までしか持たず、ドライバは比べる値のそれより細かい部分を落として送ります。
> そのため 1 マイクロ秒より細かい端数を持つ `DateTime`・`DateTimeOffset`・`TimeSpan`（1 tick は 100 ナノ秒）は、マイクロ秒へ切り詰めた値として比べられ、C# では一致しない `x.At == value` が一致することがあります。
> 列が NULL の行で `Select` の中の `x.At ?? value` が返す値も、マイクロ秒へ切り詰めた値になります。
> SQL Server と Oracle は、それぞれの上限まで値の端数をそのまま持ち、C# と同じ答えになります。

> **既知の割り切り**：PostgreSQL の EF Core 版 Repository は、`money` の列と比べる値を `money` で送り、`money` は小数を 2 桁だけ持ちます。
> 小数が 3 桁以上の値は先に丸められるので、C# では一致しない `x.Price == 1.234m` が `1.23` を持つ行に一致します。
> 列が NULL の行で `Select` の中の `x.Price ?? value` が返す値も、小数 2 桁へ丸めた値になります。
> PostgreSQL には `money` と `numeric` の比較が無いので、値の型では送れません。
> 小数が 2 桁以下の値は C# と同じ答えになります。
> `money` の列と比べる値が `money` の範囲（±92,233,720,368,547,758.07）の外なら、Npgsql が束縛の時点で `OverflowException` を投げます（違う行は返しません）。
> `money` の列とリテラルで書いた負の数を比べる条件（手書きの LINQ の `x.Price < -1m`、簡易 DSL の条件の `price < -1`）は、PostgreSQL が `operator does not exist: - money` で断ります。
> Npgsql はこうした定数を `-1::money` と書き、PostgreSQL は `money` の負号を持たないためです。
> 負の値はパラメータで渡してください（手書きの LINQ では変数、名前付きクエリではパラメータ）。

リストの `Contains` は要素 1 個につきバインド変数 1 個へ展開され、チャンク分割はしません。
そのため巨大なリストは方言のバインド変数・IN リスト上限を超えて実行時エラーになります（SQL Server の 2100 パラメータ、SQLite の歴史的な 999 など）。
大量のキーを渡す場合は、一時テーブルへ入れて結合するか、生 SQL を使ってください。

## グラフ取得（IncludeGraph）

```csharp
var fetched = await orders.Query()
    .Where(o => o.CustomerId == 1)
    .IncludeGraph()                 // グラフ保存がたどるのと同じカスケードを Include する
    .ToListAsync();

var one = await orders.Query().IncludeGraph().GetByIdAsync(1000);   // キー指定でグラフごと 1 件
```

グラフ保存（`SaveAsync`）の取得側の対です。
`IncludeGraph()` は、保存がたどるのと同じ子方向のカスケードナビゲーションを末端まで `Include` ツリーへ展開する糖衣で、手で `Include(...).ThenInclude(...)` を並べたのと同じ結果になります。
エンティティごとの拡張メソッドとして常に生成され、`Where` / `OrderBy` / ページング / `FirstOrDefaultAsync` と自由に組み合わせられます。

図に子テーブルを足して再生成すれば、`IncludeGraph()` は自動で追従します。
手書きの `Include` 鎖は追従せず、取得した「集約」が気づかないうちに不完全になります。
これを防ぐのがこのメソッドの主目的です。

クエリ側の `GetByIdAsync` は主キー述語を焼き込んだ終端糖衣です（`Where(x => x.OrderId == id).FirstOrDefaultAsync()` と等価で、該当なしは null）。
キーの型は契約の同名メソッドと同一で、`Include` / `IncludeGraph` を付けなければ `repo.GetByIdAsync(id)` と同じ結果を返します。
手動の `Include(...)` 連鎖の途中からもそのまま呼べます。

取得したグラフは `RowState = Unchanged` で返るため、編集してからルートを `SaveAsync` へ渡す「取得 → 編集 → 保存」の往復がそのまま成立します。

- **パス上に既出のテーブルへ戻るナビゲーションはたどりません。**
  自己参照（`Category.Children` など）や相互参照は有限の `Include` ツリーに写せないため、その辺はスキップされ、生成時に Info 診断で名指しされます。
  スキップされたナビゲーションは空のまま返るので、再帰構造は必要な深さだけ手動の `Include` で取得してください。
  `IncludeGraph()` の後に追加の `Include` を重ねることもできます（`Query().IncludeGraph().Include(x => x.Customer).GetByIdAsync(id)`）。
  親参照やスキップされたナビを足すのが典型で、閉包が既に含む子方向ナビゲーションを重ねて指定しても同じノードへマージされるため安全です（`ThenInclude` でその下へ枝を足す用途にも使えます）。
  直前のナビゲーションの逆向きを辿る `ThenInclude` の枝（子コレクションの下の親参照など）は、QuickER 版 Repository とインメモリ版でだけ使えます。
  EF Core 版 Repository は同じ `InvalidOperationException`（"results in a cycle"）で断ります。
  保存側はインスタンスグラフ（有限）をたどるため任意の深さを保存できます。
  この取得と保存の非対称は仕様です。
- カスケード子を 1 つも持たないエンティティにも生成され、その場合はクエリをそのまま返す no-op です。
- 深い階層・広い図では取得量が相応に大きくなります。
  SQL Server はグラフ全体を 1 本のネスト JSON クエリで取得するため（SQLite は階層ごとの分割クエリ）、一部の子だけでよい場面では手動の `Include` で絞ってください。
- `WithUnboundedBinary()` とは併用できません（`Include` と同じ排他）。
  リモート面（`I{Entity}RemoteRepository`）には `Query()` がありません。リモートでグラフを読むときは、名前付きクエリに IncludeGraph の印を付けてください（[名前付きクエリで一緒に読むナビゲーション](#名前付きクエリで一緒に読むナビゲーション)）。

> **注意**：カスケード閉包は、DB の参照アクション（ON DELETE）とは独立したアプリ側の概念です。
> 子方向のナビゲーションは、外部キーが `ON DELETE CASCADE` でも `NO ACTION` でも（何も指定していなくても）すべて閉包に入ります。
> ここで取得する集約と `SaveAsync` がカスケードする集約は同じもので、どちらも DB の参照アクションを参照しません。
>
> したがって `IncludeGraph()` で取得したルートを `MarkRemoved()` して `SaveAsync` すると、外部キーが `NO ACTION`（本来なら削除を拒否する構成）であっても、子孫は明示的な DELETE 文で消えます。
> マスタが伝票テーブルの親になっている図では、マスタ 1 件をこの手順で削除すると配下のデータ全体に及びます。
> 一緒に保存すべきものだけを取得する（手動の `Include` で絞る）か、単一行の削除である `DeleteAsync(id)` を使って DB 側の参照アクションに最終判断を委ねてください。
>
> グラフ保存の対象にしないリレーションは閉包に入りません（[グラフ保存が辿らない子](code-generation-saving.ja.md#グラフ保存が辿らない子)を参照）。この取得と保存はそこで止まります。

## 生 SQL の逃げ道

式木で表現できないクエリは、いつでも生 SQL に落とせます（パラメータは匿名オブジェクト）。

```csharp
// 厳密全列マップ（Entity へ復元）
var rows = await customers.QueryBySqlAsync(
    "SELECT * FROM customers WHERE balance >= @min", new { min = 1000m });

// 射影・単一値（エンティティ非依存の ISqlExecutor でも可）
var names = await executor.QueryProjectionBySqlAsync<string>("SELECT name FROM customers", null);
var total = await orders.ExecuteScalarSqlAsync<decimal>(
    "SELECT SUM(quantity * unit_price) FROM order_lines WHERE order_id = @id", new { id = 1000 });

// 更新系（影響行数を返す）
var affected = await customers.ExecuteSqlAsync("UPDATE customers SET balance = 0", null);
```

値がコレクション（`string` / `byte[]` を除く列挙可能なもの）のパラメータは、`IN` 用に展開されます。
SQL には `IN (@ids)` と括弧の中に書きます。
各要素が `@ids0, @ids1, ...` として束縛され、SQL 中の `@ids` もそれに合わせて書き換えられます。
その名前がほかのパラメータ・SQL に書いた変数（`DECLARE @ids0` など）・ほかのコレクションの展開ですでに使われているときは、要素の名前を `@ids_0, @ids_1, ...` にします（重ならなくなるまで `_` を足します）。
名前は大文字小文字を区別せずに比べます。

```csharp
var rows = await customers.QueryBySqlAsync(
    "SELECT * FROM customers WHERE customer_id IN (@ids)", new { ids = new[] { 1, 2, 3 } });
```

展開について、2 点だけ注意があります。

- **空コレクションは `(NULL)` へ展開されます。**
  `IN` なら「何にも一致しない」で正しいのですが、`NOT IN (@ids)` は罠です。
  `x NOT IN (NULL)` は全行 UNKNOWN になるため、どの行も一致しません。
  「除外リストが空」の意味とは正反対です。
  空になり得るなら、SQL 自体を分岐してください。
- **書き換えはテキスト置換です。**
  コマンドテキスト中の `@name` を、文字列リテラルやコメントの中も含めて置換します。
  それらの中にパラメータ名そのものを書かないでください。
  置換はパラメータ名の全体だけを 1 回で行うので、書き込んだ名前をもう一度置換することはありません。
  先頭が同じだけの名前（`@idsSuffix` / `@ids0` / どの文字体系の文字が続く名前も）や、末尾が同じだけのシステム変数（`@@ids`）は置換されません。

**値はその値の型で束縛します。**
生 SQL には列の情報が無いので、値（コレクションの各要素も）を値の型で束縛します。
SQL Server では、`DateTime` を `datetime2` で、`sbyte` と符号なし整数を `bigint`（`bigint` の範囲の外は `decimal`）で束縛します。
SqlClient に任せると、`DateTime` を 1/300 秒へ丸め、符号なしの型は受け付けないためです。
`datetime` の列と `datetime2` のパラメータは `datetime2` の精度で比べるので、`datetime` の列から読み戻した値（`23:59:59.997` など）が保存した値と等しくならないことがあります。
列の精度で比べるには、`at = CAST(@at AS datetime)` のように SQL の中でパラメータを変換してください。
`null` はプロパティの宣言の型で束縛するので、SQL Server のバイナリの列へ渡す `null` は `byte[]` で宣言してください（`object` で宣言した `null` は文字列として送られ、断られます）。
SQLite では、`long` の範囲を超える `ulong` を `NotSupportedException` で断ります（SQLite は負の数として束縛するためです）。
`ulong` を同じビットの `long` で保存する列には `unchecked((long)value)` を渡し、ほかの列には文字列か `decimal` で渡して SQL の中で `CAST` してください。

**Oracle では、パラメータを `:名前` と書きます。**
Oracle の EF Core 版 Repository の生 SQL は Oracle の目印を使い、`@名前` はそのまま残します（Oracle ではデータベースリンクの書き方です）。
パラメータは大文字小文字を区別せずに名前で束縛するので、プロパティの順は問わず、同じ名前を何度書いてもかまいません。
SQL に名前が現れないプロパティは送らず、SQL に書いた名前のプロパティが無ければ Oracle のエラーになります。
コレクションは `IN (:ids)` の中で同じように展開しますが、文字列リテラル・引用した識別子・コメントの中は置き換えません。
引用した目印（`:"name"`）は使えません。

**結果に同じ名前の列が 2 つあるときは、先に出た列を使います。**
`SELECT a.*, b.*` などで起き、エンティティでも射影でも同じです。
対応する名前と綴りがちょうど同じ列は、大文字小文字だけが違う列より優先します。
使う列を自分で選ぶには、`AS` で別の名前を付けてください。

**SQLite の実行器は複数の文を 1 つのトランザクションで流せます。**
`ISqlBatchExecutor` も実装していて、`ExecuteSqlBatchAsync(statements)` が固定の文を、1 つの接続の 1 つのトランザクションで順に流します。
全部の文が効くか、どれも効かないかのどちらかで、トランザクションを開いたまま接続がプールへ戻ることはありません。
`BEGIN` と `COMMIT` を `ExecuteSqlAsync` に渡す形の代わりに使ってください。
その形で文が失敗すると、トランザクションとロックがプールの接続に残り、ほかの接続の書き込みが「database is locked」で失敗します。
文はパラメータを取らないので、値を連結して文を組み立てないでください。
