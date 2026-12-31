# バックエンド

*[English](code-generation-backends.md) | 日本語*

このページは[生成コードの使い方](code-generation.ja.md)の一部で、次の節を扱います。

- [EF Core モード（`GenerateEfCoreRepositories`）](#ef-core-モードgenerateefcorerepositories)
- [テスト用インメモリ Repository（`GenerateInMemoryRepositories`）](#テスト用インメモリ-repositorygenerateinmemoryrepositories)
- [マルチターゲット Repository（sqlserver + sqlite）](#マルチターゲット-repositorysqlserver--sqlite)
- [デスクトップアプリで接続先を切り替える](#デスクトップアプリで接続先を切り替える)

## EF Core モード（GenerateEfCoreRepositories）

既存 Entity をそのまま EF Core に載せる `QuickErDbContext` と、同一 Repository インターフェイスの EF Core 版実装を生成します。
方言は構成の `Use*` で選び、コンテキストが列の型を宣言するのは、プロバイダの既定の対応では書けない列だけです（下の「列と型の構成」を参照）。
マイグレーションは範囲外で、スキーマ作成は DDL 生成の責務です（EF Core は既存スキーマへの接続専用）。

```csharp
// DI 登録 1 行の差し替えで QuickER 版 Repository と交換できる
services.AddGeneratedEfCoreRepositories(options => options.UseSqlServer(connectionString));
// SQLite / PostgreSQL / MySQL / Oracle は対応する EF Core プロバイダの Use* を指定する
```

**保存**

- 保存は `RowState` を EF Core の状態へ変換する切断グラフ保存です。
  QuickER 版 Repository と同じく、根からカスケードで辿れるエンティティだけを登録します。
  親への逆参照（`line.Order` など）は辿らないので、`Include` で一緒に読んだ親は書き込みも削除もされません。
  QuickER 版 Repository と同じく、保存はエンティティのナビゲーションを変えません。
  変えるのは、削除した子を、残した親のカスケードのコレクションから外すことだけです。
  EF Core は追跡したエンティティの参照とコレクションを書き換える（fix-up）ので、保存は成功しても失敗しても、それを元に戻します（Save フックの Before が変えたナビゲーションも戻り、After が変えたものは残ります）。
  一括挿入もナビゲーションに触れず、各行が持つ外部キーのとおりに書きます（[QuickER 版 Repository](code-generation-queries.ja.md#quicker-版-repository) の `BulkInsertAsync` の契約）。
  同じ行を持つ 2 つのナビゲーションをリポジトリの `Include` で読むと、QuickER 版と同じく、コレクションごとに別のインスタンスが入ります。
  自分の `DbContext` の追跡ありのクエリでは、両方のコレクションに同じインスタンスが入ります。
  その行を変更して保存すると断られるので、先に片方のコレクションから外してください（[グラフ保存](code-generation-saving.ja.md#グラフ保存親子まとめて-1-回で保存)）
- 生成する `DbContext` は `ON DELETE CASCADE` 以外のリレーションと、すべての[論理のリレーション](code-generation.ja.md#論理の制約)の削除の振る舞いを `ClientNoAction` にします。
  EF Core は消す親の追跡中の子に触れず、親の `DELETE` だけを送るので、結果は QuickER 版 Repository と同じく DB の参照アクションが決めます。
  `NO ACTION` は削除を断り、`SET NULL` と `SET DEFAULT` は DB の中で子を変えます。
  論理の外部キーは DB に参照アクションを持たないので、子の行はそのまま残ります
- 楽観排他もパリティです。
  `ConcurrencyMode` でポリシーを選び、EF Core の `DbUpdateConcurrencyException` を `SaveConflictException` へ変換し、更新後の並行性トークンをエンティティへ残します（[rowversion による楽観排他](code-generation-columns.ja.md#rowversion-による楽観排他)）。
  1 回の保存に、単独でも競合になる行が複数あるとき（他者が削除した行と、版が進んだ行など）、`SaveConflictException` がどの行を名指しするかは文を流す順で決まります。
  QuickER 版 Repository はグラフ保存の順に流し、EF Core は 1 回の `SaveChanges` の文の順を自分で決めるので、名指しする行が違うことがあります。
  どちらでも保存は全体が巻き戻ります
- キー以外の列がすべて DB の作る列（行バージョン・計算列・採番列）の表の行には、EF Core は `UPDATE` を送りません（キーだけの表や、キーと行バージョンだけの表）。
  リポジトリはこうした行を、QuickER 版 Repository と同じく自分で書きます（主キーを自分自身へ代入するか、変わった代替キーを書きます）。
  書くのは `SaveChanges` の前で、保存と同じトランザクションの中です。
  そのため、消えた行と古い行バージョンはほかの行と同じく報告され、DB が作った版はコミットの後にエンティティへ届き、その行はグラフ保存が返す行の数に入ります
- rowversion 列の無い表で、更新が 1 行も当たらないとき（トリガーや行レベルセキュリティが文を捨てたとき）は、QuickER 版 Repository と同じく行が無いものとして報告します。
  `UpdateAsync` は `false` を返し、グラフ保存は `SaveConflictException`（`NotFound`）で失敗します。
  保存先の値を取り込んで（`ForceOverwrite`）もまだ当たらない行は、最大 10 回まで試み、それでも当たらなければ `SaveConflictException` で失敗します。
  上限は行ごとで、行がまだあると分かった後にだけ数えます。
  解決の要る行が多い保存も最後まで進み、行が消えていれば何回目でも行が無いものとして報告します
- 図の一意制約は生成する `DbContext` で一意インデックス（`HasIndex(...).IsUnique()`）として宣言します。
  EF Core は 1 回の `SaveChanges` の中で文の順を自分で決め、このインデックスを見て、一意な値を手放す削除を、その値を取る更新・挿入より先に流します。
  DB には何も作りません。
  スキーマは DDL 生成が作り、Migrations と `EnsureCreated` は使いません
- 行を削除するグラフ保存は `SaveChanges` の前ごとに、同じトランザクションの中で、更新する行の保存先の外部キーを読みます。
  これで EF Core は保存で削除する親から移した行を知り、その行を削除より先に更新します。
  読まないと、コンテキストの外で組み立てたエンティティは、はじめから新しい親を指していたように見えます

**列と型の構成**

- 値オブジェクトの列にもほかの列と同じく長さと桁（`HasMaxLength` / `HasPrecision`）を構成します。
  そのため列に入る値は EF Core の既定（`nvarchar(max)`・`decimal(18,2)`）でなく列自身の型で送られ、`.Value` の条件も列自身の型へ CAST します
- Unicode でない文字列の列（SQL Server の `varchar`・`char`・`text`、Oracle の `VARCHAR2`・`CHAR`・`CLOB`）は、`IsUnicode(false)` で構成します。
  パラメータは Unicode でない文字列で送られ、DB は列を変換せずに比べられます。
  この構成は図の方言の型で決まるので、複数の DB で使う図は、文字列の列を Unicode（`nvarchar` など）にそろえてください
  SQL Server では、このパラメータはデータベースの既定の照合順序のコードページを通るので、照合順序の違う列では、そのコードページに無い文字が `?` で保存されます。
  そうした文字を保つには、列を `nvarchar` にしてください
- SQL Server と Oracle では、生成する `QuickErDbContext` が、型を取る列の無い変換で EF Core が式を `decimal(38,19)`（Oracle では `NUMBER(38,19)`）へ変換するようにします。
  C# は整数を decimal と比べるとき decimal へ広げ（`x.Id > 1.5m`）、EF Core はそれを `CAST([id] AS decimal(…))` と書きます。
  EF Core の既定の `decimal(18,2)` では、整数部が 16 桁を超える `bigint` の値が CAST で桁あふれし、比べる値に依らずクエリ全体が桁あふれのエラー（SQL Server では算術オーバーフロー、Oracle では ORA-01438）で失敗します。
  `decimal(38,19)` は整数部の 19 桁にすべての `long` が入り、小数を 19 桁持てます。
  SQL Server では、それより桁の多い比べる値は値の型で送ります（後の `SqlServerQueryParameterInterceptor` の項目を参照）。
  プロパティの型は精度の指定の有無に依らず変わりません。
  列と比べるパラメータも、今までどおり列の型を取ります。
  射影や計算の中の同じ変換（`Select(x => x.Qty / 3m)`）も `decimal(38,19)` になるので、結果の小数の桁は EF Core の既定より多くなります。
  ほかのプロバイダは EF Core の既定のままです。
  このために生成するコンテキストは `ConfigureConventions` をオーバーライドします。
  自分の規約を足すときは、`QuickErDbContext` の別の部分に partial メソッド `ConfigureConventionsPartial(ModelConfigurationBuilder)` を実装してください
- SQLite では、整数と `decimal` の等値と IN（`x.Qty == 10m` や、`decimal` の値の `Contains`）を、EF Core が条件を翻訳する前に整数の比較へ書き換えます。
  EF Core の SQLite のプロバイダは `decimal` を文字列で持ち、こうした等値を文字列の比較（`CAST("qty" AS TEXT) = '10.0'`）で書くので、整数の値が一致しなくなるためです。
  書き換えは C# の条件の意味を保ちます。
  小数と `long` の範囲の外の値はどの行にも一致せず、`null` は `NULL` の行に一致します。
  対象は `Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）です。
  `Contains` は、EF Core が自分で IN にするもの（`Enumerable.Contains`・`MemoryExtensions.Contains` と、配列か `decimal` のコレクションの `Contains`）だけを書き換えます。
  自前の `Contains` を持つ利用者の型は、その `Contains` が答えるので書き換えず、EF Core が翻訳できずに断ります。
  順序比較と、`decimal` の列の比較は書き換えず、今までどおり EF Core が翻訳します
- SQL Server では、EF Core がパラメータに付けた型に入らない比べる値を、QuickER 版 Repository と同じく値の型で送ります（[クエリ](code-generation-queries.ja.md#クエリ式木--sql-変換)を参照）。
  EF Core はパラメータに比べる相手の列の型を付け、SqlClient は値をその型へ変換してから送ります。
  `decimal(10,2)` の列と比べる `1.234` は `1.23` になり、精度を超える値は `ArgumentException` になり、`money`・`smallmoney` の列は値を小数 4 桁へ丸めて範囲の外の値で `OverflowException` を出し、Unicode でない列と比べる ASCII の外の文字は `?` になります。
  `SqlServerQueryParameterInterceptor` は、こうした decimal のパラメータの精度とスケールを外し、こうした `money`・`smallmoney` の値を decimal で送り、こうした文字列を Unicode の文字列で送ります。
  列に入る値は列の型のままなので、SQL と列のインデックスの使われ方は変わりません。
  変えるのは LINQ のクエリと `ExecuteDelete` / `ExecuteUpdate` のコマンドだけです。
  `SaveChanges` は今までどおりに値を送るので、入らない値は列が変換したとおりに保存されます。
  `datetime`・`smalldatetime` の列と比べる、列が持てない値は、LINQ のクエリと `ExecuteDelete` の条件でだけ `datetime2` で送ります（`datetime` の列は [クエリ](code-generation-queries.ja.md#クエリ式木--sql-変換) のとおりに置き直します）。
  EF Core は `ExecuteDelete` のコマンドを `ExecuteUpdate` と同じように報告するので、インターセプターはコマンドの本文（`TagWith` のコメントの行の後の `DELETE`）で見分けます。
  `AddGeneratedEfCoreRepositories` は、渡した構成の後にこのインターセプターを DbContext のオプションへ足します。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `SqlServerQueryParameterInterceptor.Instance` を足してください。
  ほかのプロバイダの接続には触れません
- EF Core が SQL へ訳せない条件は、違う行を返すのではなく、EF Core の `InvalidOperationException`（"could not be translated"）で失敗します。
  たとえば、比較器の `Equals`（`EqualityComparer<string>.Default.Equals(x.Name, value)` など）と `string.CompareOrdinal`、行の外の一覧のナビゲーションを条件の中で読む問い合わせです。
  条件を演算子（`==` など）で書くか、一覧を先に変数へ入れてください。
- MySQL と Oracle では、`EF.Parameter(list).Contains(x.Price)` を含む条件は、翻訳できないと知らせる `InvalidOperationException` になります：これらの DB の EF Core のプロバイダは、値の並びを 1 本のパラメータで送る形を持ちません。
  `Select` の中に書いたときは、`InvalidCastException` になることがあります。
  `EF.Parameter` で包まずに渡してください（`list.Contains(x.Price)`）。
  Oracle では、`UseParameterizedCollectionMode` ですべての並びを 1 本のパラメータで送る構成にすると、`byte`・`sbyte`・`short`・`ushort`・`char` の列と比べる並びの `Any` と `All` も、翻訳できない例外になります。
- SQL Server では、1 本のパラメータで送る値の並び（`EF.Parameter(list).Contains(x.Price)` と、`UseParameterizedCollectionMode` を構成したときのすべての並び）を、C# と同じに比べます。
  EF Core は値を 1 本の JSON のパラメータで送り、`OPENJSON` の `WITH` に列の型を書いて読むので、SQL Server は要素ごとに列の型へ変換します：列が持てない要素は丸められて別の行に当たるか変換で失敗し、`DateTimeKind.Local`・`DateTimeKind.Utc` の `DateTime` は、`datetime`・`smalldatetime` の列が読めない時差つきで書かれます。
  `SqlServerQueryParameterInterceptor` は、並びを含まれるかだけで読むとき（`Contains` とその否定）は列が持てない要素を JSON から外し（C# ではどの行にも当たりません）、`DateTime` の要素を時差を外して書き、Unicode でない列と比べる並びが ASCII の外の文字を持つときは同じ長さの Unicode の型（4,000 文字を超える型は `nvarchar(max)`）で読みます。
  並びの値を比べるか集計する形（`Any`・`All`・`Count`・`Max`、`Where` の後の `Contains`）は、そうした要素を外すと答えが変わるので、クエリと `ExecuteDeleteAsync` は並びと要素を名指しした `InvalidOperationException` を投げ、`ExecuteUpdate` の `WHERE` は EF Core のとおりに要素を送ります。
  そうした並びが `null` を含むと、EF Core は `OPENJSON` に列の型を書かず、SQL Server は要素を文字列から変換するので、`Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）を EF Core が翻訳する前に書き換えます：`null` を除いた値を送り、値に `null` があれば `x.Price == null` を足します（C# の条件の意味と同じ）。
  `QuickErDbContext` へ直接書いたクエリは書き換えず、`ExecuteUpdate` の `WHERE` は下の既知の割り切りのとおりです
- PostgreSQL では、`date` の列と比べる時刻つきの `DateTime` の時刻を落としません。
  EF Core はパラメータに列の型 `date` を付け、Npgsql は時刻を落としてから送るので、`x.Day < noon` はその日の行を落とし、`x.Day == noon` はその日の行に一致します。
  `PostgreSqlQueryParameterInterceptor` はこうした値を `timestamp` で送るので、PostgreSQL は C# と同じく日付を値の全体と比べます。
  0 時ちょうどの値は `date` の型のままです。
  `date` の列の `IN` のリスト（`dates.Contains(x.Day)`）がこうした値を含むときも、同じく timestamp の配列で送ります。
  SQL Server のインターセプターと同じく、変えるのは LINQ のクエリと `ExecuteDelete` / `ExecuteUpdate` のコマンドだけです（`ExecuteUpdate` が `date` の列へ書く値は日付で保存されます）。
  `AddGeneratedEfCoreRepositories` は、渡した構成の後にこのインターセプターを DbContext のオプションへ足します。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `PostgreSqlQueryParameterInterceptor.Instance` を足してください。
  ほかのプロバイダの接続には触れません
- PostgreSQL では、`date`・`timestamp` の列と比べる `DateTimeKind.Utc`・`DateTimeKind.Local` の `DateTime` が C# と同じ答えになります（C# は 2 つの `DateTime` を tick で比べ、Kind を見ません）。
  Npgsql は `DateTimeKind.Utc` の `DateTime` を `timestamp` として送らないので、そのままでは比較が `ArgumentException` になります。
  `PostgreSqlQueryParameterInterceptor` は、こうした値とこうした `IN` のリストの要素を、同じ tick の `DateTimeKind.Unspecified` で送ります。
  `timestamp` の列について変えるのは、LINQ のクエリと `ExecuteDelete` のコマンドだけです（SQL Server と同じくコマンドの文で見分けます）。
  `UPDATE` の値は `SET` の値と `WHERE` の値を見分けられないので変えず、`QuickErDbContext` へ自分で書く `ExecuteUpdate` の `WHERE` の Utc の値は、書く値と同じく断られます。
  `timestamp with time zone` のパラメータには触れません
- PostgreSQL では、LINQ のクエリで `time` の列と比べる範囲の外の `TimeSpan`（負の値と 24 時間を超える値）を `interval` で送ります。
  EF Core はパラメータに列の型 `time` を付け、PostgreSQL はその型のこうした値を断ります。
  `PostgreSqlQueryParameterInterceptor` はその型を外し（こうした値を含む `IN` のリストも）、PostgreSQL は C# と同じく列を interval と比べます。
  範囲の中の値は `time` の型のままです。
  変えるのは LINQ のクエリのコマンドだけです：`ExecuteDelete` / `ExecuteUpdate` の条件は `time` の型のままで（[大文字小文字・空白・日付部品](code-generation-queries.ja.md#大文字小文字空白日付部品)の `time` の既知の割り切りを参照）、`SaveChanges` は値を `time` で書くので PostgreSQL が断ります
- PostgreSQL では、値に `null` を含む値オブジェクトの列の IN（`list` に `null` がある `list.Contains(x.Code)`）を、EF Core が条件を翻訳する前に書き換えます。
  Npgsql は値を 1 つの配列のパラメータで送り、要素ごとに値オブジェクトの変換を当てるので、`null` の要素で `NullReferenceException` になるためです。
  書き換えは `null` を除いた値を送り、値に `null` があれば `x.Code == null` を足します（C# の条件の意味と同じ）。
  対象は `Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）で、`QuickErDbContext` へ直接書いたクエリは書き換えません
- SQL Server の `money`・`smallmoney` の列と PostgreSQL の `money` の列は、`HasColumnType` で構成します。
  構成しないと、EF Core は `decimal` のプロパティに既定の型を付け、SQL Server は `money` の列へ `1.2345` を `1.23`（`decimal(18,2)`）で保存し、PostgreSQL はその列の条件を断ります（`operator does not exist: money = numeric`）。
  構成すると、SQL Server は列が持つ小数の 4 桁を保存し、PostgreSQL は列を `money` の値と比べます（[大文字小文字・空白・日付部品](code-generation-queries.ja.md#大文字小文字空白日付部品)の `money` の既知の割り切りを参照）
- SQL Server の `datetime`・`smalldatetime` の列は `HasColumnType` で構成します。
  構成しないと、EF Core は `DateTime` を `datetime2` で送り、サーバーが自分の規則で変換します。
  `smalldatetime` の列は 29.999 秒を切り下げて保存し、`datetime` の列は 9999-12-31 23:59:59.997 を超えて丸まる値をその最後の値で保存します。
  構成すると、SqlClient が QuickER 版 Repository のときと同じく値を変換します。
  `smalldatetime` の値は 29.999 秒から切り上げ、`datetime` の値は 1/300 秒へ丸め、丸めると型の範囲の外になる値は断ります
- EF Core の Npgsql のプロバイダが、プロパティの型の既定の対応では正しく書けない PostgreSQL の列は、`HasColumnType` で構成します（`date`・`timestamp`・`time`・`time with time zone`・`json`・`jsonb`・`xml` と、その配列の `date[]` など）。
  構成しないと、プロバイダは `DateTime` を `timestamp with time zone` として送って `DateTimeKind.Unspecified` の値を断り、`DateTimeOffset` も同じく送って UTC 以外のオフセットを断り、文字列を `text` として送って JSON・XML の列で PostgreSQL に断られます。
  `TimeSpan` は `interval` として送り、PostgreSQL は `time` の列の範囲の外の値を、日の部分を落としてエラーなしに保存します（`1.01:00:00` は `01:00:00`、`-01:00:00` は `23:00:00`）。
  構成すると、PostgreSQL はこうした値を断ります。
  `DateTimeKind.Utc` の `DateTime` は `timestamp` の列へ書けず（`SaveChanges` と `ExecuteUpdate` の `SET`）、`timestamptz` の列は UTC のオフセットだけを受け付けます（どちらも Npgsql の規則）。
  比べる値は変数で渡せば Kind に依らず C# と同じ答えになります（上の `DateTimeKind.Utc` の項目を参照）。
  ただし、定数で書いた Utc の `DateTime` を `timestamp` の列と比べると断られます：EF Core は定数と、行に依らないメソッド呼び出しの値を SQL のリテラルとして書き、Npgsql は Utc の値からそのリテラルを作れないので、値は変数で渡してください。
  `money` と SQL Server の `datetime`・`smalldatetime`（前の項目）を除き、ほかの列には列の型を構成しないので、どの方言でも同じ C# 型へ写る型だけの図は、方言に依らず同じコードを生成します。
- MySQL の写し方（`timestamp` を `DateTime`、`char(36)` を `Guid`。[DB 型と C# 型の対応](code-generation.ja.md#db-型と-c-型の対応)を参照）は、ドライバが MySql.Data の MySql.EntityFrameworkCore で確かめました。
  Pomelo では確かめていません。
- 単一列の整数の主キー（ほかに EF Core が値を作れない単一列の主キー）は `ValueGeneratedNever()` で構成します。
  EF Core も、アプリが決めたキーを、`0` を含めて、QuickER 版 Repository と同じくそのまま送ります。
  構成しないと、EF Core は整数のキーを DB が値を作る列とみなし、`0` のキーを送りません。
  採番の列（IDENTITY）である主キーは EF Core の規約のままにし、DB が値を決めます。
  `Guid` の主キーも EF Core の規約のままです。
  EF Core はキーが `Guid.Empty` のとき値を作り、QuickER 版 Repository は `Guid.Empty` をそのまま書きます
- 参照先（親側）列が主キーでないリレーション（UNIQUE 列参照・複合主キーの一部参照）は `HasPrincipalKey` を明示して構成され、外部キーは QuickER 版 Repository と同じくその親列へ結合します（EF Core の既定のままだと主キーへ気づかないうちに結合されます）。
  EF Core は一意でない列を参照する外部キーを表せません（それ自体の一意制約を持たない複合主キーの 1 列など。MySQL だけが受け付けます）。
  `HasPrincipalKey` によって EF Core はその列を一意とみなし、同じ値の行を 2 つ追跡すると失敗します。
  生成はこうした外部キーを Warning で名指しします。
  参照先の列に一意制約を付けるか、主キーを参照してください
- EF Core はこうした参照先の列を代替キーとして扱い、自分の `UPDATE` では書かないので、変わった値はリポジトリが自分で書きます（QuickER 版 Repository と同じ）。
  代替キーを持つ表の更新する行ごとに、`UpdateAsync` とグラフ保存は、まず保存先のキーと行バージョンを読み（行ごとに問い合わせが 1 つ増えます）、変わった値を `SaveChanges` の前に、保存と同じトランザクションの中の文 1 つで書きます。
  書き方は行のほかの列と同じ規則に従います。
  `Optimistic` で行バージョンが古ければ書かずに保存が `SaveConflictException` で失敗し、`ForceOverwrite` ならそのまま書きます。
  ほかの行がまだ参照している値は DB が断り（`NO ACTION`）、保存は何も書きません。
  参照する行を同じ保存で別の行へ向け直す値も含みます（変わった値をその行より先に書くので、QuickER 版 Repository が通す保存を EF Core 版 Repository は断ります。[グラフ保存](code-generation-saving.ja.md#グラフ保存親子まとめて-1-回で保存)を参照）。
  自己参照の表で自分自身の値を指す行は、同じ保存で外部キーも古い値から別の値へ変えれば、QuickER 版 Repository と同じくその値を変えられます。
  EF Core 版だけが断る形が 1 つあります：外部キーの列が `NOT NULL` か一意で、別の外部キーも同じ列を使い、同じ保存で挿入する行を指す形です。
  その行は、前の保存で挿入しておいてください。
  Save フックの Before が入れた値も同じように書きます。
  こうした表の `UpdateAsync` はグラフ保存と同じく実行戦略の中のトランザクションで走ります。
  同じ保存で削除する行の代替キーの値を取る行は、QuickER 版 Repository と同じく削除の後に書きます。
  後回しの行（とその下の行）は、接続とトランザクションを共有する 2 つめの文脈が、キーを書いた後の 2 回目の `SaveChanges` で保存します。
  変わった代替キーを先に書くので、保存が挿入する行は、後ろに渡した更新する行が手放す代替キーを取れます（QuickER 版 Repository は手放す行を先に書いて通します。[グラフ保存](code-generation-saving.ja.md#グラフ保存親子まとめて-1-回で保存)を参照）。
  同じ理由で、どの実装先でも DB に断られる保存は、前に渡した行を他者が削除していても DB の断りを報告します（QuickER 版 Repository はその行の `SaveConflictException` を報告します）。
  ほかの一意な値は `SaveChanges` が並べます：前に渡した更新する行が手放す一意な値を取る更新する行は、そうした行が鎖になっていても手放す行の後に書き、2 行の値の入れ替えは QuickER 版 Repository と同じく DB が最初の更新で断ります（[グラフ保存](code-generation-saving.ja.md#グラフ保存親子まとめて-1-回で保存)を参照）。
  同じ理由で、QuickER 版 Repository が削除の前に書く行は、削除の後まで後回しにする行が手放す一意な値を取れます：EF Core 版 Repository はその保存を通し、QuickER 版 Repository は断ります（[グラフ保存](code-generation-saving.ja.md#グラフ保存親子まとめて-1-回で保存)を参照）。
  2 つめの文脈は保存の後に自分の接続を戻すので、プールの文脈は元のまま次の保存へ貸し出されます。
  `AddGeneratedEfCoreRepositories` は、利用者の構成の後で DbContext のオプションに `HeldBackConnectionInterceptor` を足します。
  2 つめの文脈が共有の接続へ切り替える間、EF Core が文脈自身の接続を破棄しないようにし、文脈には同じ接続を元の持ち主のまま戻します（パスワードを含む接続文字列・データソースの設定・`contextOwnsConnection: true` で渡した接続も、そのまま残ります）。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `HeldBackConnectionInterceptor.Instance` を足してください。
  ほかの文脈の破棄と、同じ文脈のほかの時点の破棄には触りません。

> **既知の割り切り**：`HeldBackConnectionInterceptor` が無いと、2 つめの文脈は、接続を切り替えた時点で EF Core が破棄したものを作り直して戻します。
> 接続文字列で構成した文脈には、その文脈が持っていた接続文字列を戻し（ファクトリが `SetConnectionString` で変えた値も含みます）、次に使うときに接続を作り直します。接続文字列が運ばない設定は失われます。
> オプションで渡した接続（`UseSqlServer(connection)`）はオプションのとおりの持ち主で戻し、ファクトリが実行時に `SetDbConnection` で付けた接続は持ち主でないものとして戻すので、文脈がその接続を破棄することはありません。
> `contextOwnsConnection: true` で渡した接続は、2 つめの文脈が接続を切り替えた時点で EF Core が破棄するので、そうした文脈はプールや使い回しをしないでください。
> Npgsql と ODP.NET は、文脈が実行時に作った接続（データソースから作った接続・`SetConnectionString` で付けた接続文字列から作った接続）と持ち主として付けた接続の破棄を知らせないので、プールの文脈には破棄済みの接続が戻ります。

> **既知の割り切り**：SQL Server で、`QuickErDbContext` へ自分で書く `ExecuteUpdate` の `WHERE` は、列が持てない `datetime`・`smalldatetime` の値を列の型で送るので、比べる前に丸められます。
> そうした列の日付部品と比べる値（`x.At.Value.Date == value`）も同じです（EF Core は値を列と同じ型にするので、列が持てない値は丸められるか断られます）。
> その `WHERE` と `QuickErDbContext` へ直接書いたクエリの、`null` を含む並びは列の型を付けずに読まれ、SQL Server は要素を文字列から変換してから比べます。
> `SqlServerQueryParameterInterceptor` は `UPDATE` のコマンドの `datetime`・`smalldatetime` のパラメータを変えません。
> `SET` の値と `WHERE` の値を見分けられず、`SET` の値の型を変えると保存される値が変わるためです。
> 生成した Repository は `ExecuteUpdate` を出さないので、生成コードには当たりません。

**生 SQL**

- 生 SQL 系 API も完全パリティです。
  1 つだけ規則が厳しくなります。
  [無制限バイナリ列を除外する](code-generation-columns.ja.md#無制限バイナリ列の除外excludeunboundedbinarycolumns)とき、生 SQL のエンティティ取得（`QueryBySqlAsync`）は、除外した列も選ぶ必要があります。
  EF Core はエンティティを保存するとき全列を書くので、除外した列を読まずに取得したエンティティは、次の保存で保存先の値を上書きしてしまいます。
  除外した列が欠けた結果は、列を名指しした `InvalidOperationException` で断ります
  ドライバが自分の格納型で返す値（SQLite は `int` 列を `long` で、Oracle は `NUMBER` を `decimal` で返す）もプロパティの型へ変換します
- Oracle では、パラメータを `:名前` と書きます（[生 SQL の逃げ道](code-generation-queries.ja.md#生-sql-の逃げ道)を参照）

**接続と再試行**

- 再試行する実行戦略（SQL Server の `EnableRetryOnFailure` など）に対応します。
  グラフ保存とカスケードの `ExecuteDeleteAsync` は実行戦略の中で動き、試行のたびに最初からやり直します。
  Save フックがあると、Before と After は試行の回数だけ走ります（DB への書き込みは失敗した試行と一緒に巻き戻りますが、DB の外への副作用は繰り返されます）。
  1 行も当たらなかった文のやり直しは、これとは別で、1 回の試行の中で済みます。
  保存はその行を解決し（保存先の値の取り込み、または INSERT への切り替え）、新しいトランザクションで `SaveChanges` を流し直します。
  Before は走った後なので走り直さず、After は成功した `SaveChanges` の後に 1 回だけ走ります
- SQLite では、書き込みは別の接続が持つロックを、QuickER 版 Repository と同じくコマンドタイムアウトまで待ちます。
  EF Core は更新と削除を `UPDATE … RETURNING 1` / `DELETE … RETURNING 1` で流し、プロバイダがロックで待ってやり直すのは各文の最初の step だけなので、busy timeout が無いと、別の接続が読み取りを持っているだけで「database is locked」で失敗します。
  `AddGeneratedEfCoreRepositories` は、渡した構成の後に `SqliteBusyTimeoutInterceptor` を DbContext のオプションへ足します。
  このインターセプターは、EF Core が開いた接続の SQLite の busy timeout を、コンテキストのコマンドタイムアウトに合わせます（設定しなければ接続文字列の `Default Timeout`。指定しなければ 30 秒で、`0` は上限なし）。
  値を合わせるのは接続を開いたときなので、接続を開いている間に `Database.SetCommandTimeout` で変えた値は、次に開く接続から効きます。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `SqliteBusyTimeoutInterceptor.Instance` を足してください。
  SQLite が待っている間は、キャンセルトークンを見ません。
  ほかのプロバイダの接続には触れません

**DbSet の名前**

- DbSet の名前は、テーブル名の複数形です。
  2 つのテーブルが同じ名前になるとき（`movie` と `movies`）は、1 つのテーブルだけがその名前を使い、もう 1 つは `{Entity クラス名}Set`（`MovieEntitySet`）になって、Warning 診断がテーブルを名指しします。
  その名前を使うのは、複数形で書かれたテーブルです。どちらも複数形でなければ、テーブル名の序数順で先のテーブルが使います。
  `QuickErDbContext` 自身のメンバーと同じ名前になるテーブル（`configure_conventions`）も、`{Entity クラス名}Set` になります。

**DbContext に入らないテーブル**

- 主キーの無いテーブルは **DbContext から除外**されます（DbSet・Fluent 構成を出さず、そのテーブルへのナビゲーションも `modelBuilder.Ignore<T>()` の明示で無視・Warning 診断がテーブルを名指し）。
  EF Core はマップされる全エンティティ型にキーを要求し、キーの無い型が 1 つでもモデルに入ると DbContext 全体が初回使用時に例外になるためで、QuickER 版 Repository の生成スキップと同じ線引きです

QuickER 版 Repository との併用生成（両方 ON）はパリティ検証用で、CLI と設定ファイルでのみ指定できます（GUI は排他選択です）。
また EF Core 版 Repository と、マルチターゲットの QuickER 版 Repository（下記）は併用できません（診断エラー）。

## テスト用インメモリ Repository（GenerateInMemoryRepositories）

DB なしでユニットテストするためのインメモリ実装を追加生成できます。
同一契約を実装し、サポート外の操作は実 DB の Repository へ切り替える案内付きの `NotSupportedException` を送出します。
取り消しのトークンも実 DB の Repository と同じく扱います。
取り消し済みのトークンで呼んだ操作は `OperationCanceledException` を投げ、何も変えません。

### 実 DB との既知の乖離

インメモリストアはクエリを SQL でなく LINQ-to-Objects で評価するため、いくつかの意味論は DB のものではなくインメモリ固有です。
「インメモリでは通るのに実 DB では落ちる」を避けるために把握しておいてください。

- **`object` で受けるキーは値で比べ、種類の違うキーは断ります。**
  `InMemoryDataStore.Find` と Save フックの `WriteBinaryColumnAsync` は、数値のキーをどの数値の型で渡しても、同じ値の行を見つけます。
  数値の列に文字列を渡すような種類の違うキーは `ArgumentException` で断ります。型を変換して受け付ける DB もあるので、その DB より厳しい点です。
- **文字列の比較と並び順は序数（Ordinal）です。**
  絞り込み（`Where`）も `OrderBy` も序数比較なので、`"B"` は `"a"` より前に並びます。
  SQL Server の既定照合は大文字小文字を区別せず、並び順も照合順序に従うため、大文字小文字やアクセントの扱いに依存するテストは実 DB の裏付けにはなりません。
- **並び替えでは `null` を最も小さい値として扱います。**
  `null` は昇順で先頭、降順で末尾に並びます。
  SQLite・SQL Server・MySQL も同じ位置に並べます。
  PostgreSQL と Oracle は `null` を最も大きい値として扱い、昇順で末尾、降順で先頭に並べます（EF Core は接続先の DB に従います）。
  `null` の位置に依存するテストは PostgreSQL・Oracle の裏付けにはなりません。
- **UNIQUE 制約は強制されますが、例外の型は実 DB のものではありません。**
  直接の Insert / Update / BulkInsert とグラフ保存は、図が宣言した制約について「同じ値の組を持つ行が 2 つ残る」書き込みを拒否します。
  照合規則は `CheckUniquenessAsync` と同じで、値に `null` を含む組は判定対象外、書き込む行自身は主キーで除外します。
  null 組のスキップは多くの方言が採る ANSI 流の意味論です（SQLite・PostgreSQL などは NULL 行を何行でも許容）。
  SQL Server の UNIQUE 制約は NULL どうしを等しいとみなして 1 行しか許しませんが、この SQL Server 固有の挙動はインメモリでは再現されません（SQL Server の QuickER 版 Repository はこの規則で照合します。[重複の事前チェック](code-generation-saving.ja.md#重複の事前チェックcheckuniquenessasync)を参照）。
  BulkInsert はバッチ全体を事前検証してから適用し、グラフ保存は「保存が残していく状態」で判定するため、同じ保存単位で削除する行の値を別の行が引き継げます（違反時は保存単位ごと拒否されます）。
  違反は主キー重複と同じ `InvalidOperationException` ですが、実 DB はプロバイダ固有の例外（SQL Server ならエラー 2627 の `SqlException`）を投げるため、例外型で分岐するテストは実 DB の裏付けにはなりません。
  論理の一意制約（[論理の制約](code-generation.ja.md#論理の制約)を参照）も、DB が持たないので強制しません。
  `CollectCustomUniquenessChecks` で足すユーザー定義チェックは強制の対象外で（アプリ側の規則であって DB が持つ制約ではないため）、`InMemoryDataStore.Put` / `InMemorySampleData.Seed` によるシードも対象外です。
- **外部キーは検査せず、参照動作も再現しません。**
  ストアは行しか持たないので、挿入・更新は存在しない親を指す子を残せます。
  `DeleteAsync(id)` は、外部キーの `ON DELETE` が何であっても親だけを消し、子を残します。
  実 DB は前者を拒否し、後者は拒否するか（`ON DELETE CASCADE` なら）親と一緒に子も消します。
  `cascadeDelete` のグラフ保存とカスケードの `ExecuteDeleteAsync` は、DB の参照動作に頼らず子孫を自分で消すので、ほかの実装先と同じに動きます。
- **NOT NULL を検査しません。**
  挿入とグラフ保存は、NOT NULL の列が `null` の行もそのまま保存します。
  除外した無制限バイナリ列の Stream アクセサで `null` を書く（`Write{列}Async(id, null)`）と、NOT NULL の列でも `null` を保存し、その後の読み取りは値なしを返します。
  実 DB はどれも断ります。
  NOT NULL の列へ `null` を書けることに依存するテストは、実 DB の裏付けにはなりません。
- **After フックの実行後に `SaveConflictException` が出ることがあります。**
  書き込みはステージングされて一括公開され、公開時に保存の起点となった行を再検証します。
  フックはストアのロック外で走るため、この再検証は `AfterSaveAsync` より後です。
  実 DB はその時点よりずっと前にロックを取っているため、「After フックが走った、したがって保存は確定」と仮定するテストは、実 DB では成立してもここでは成立しません。
- **rowversion 列を持たない型の並行保存は後勝ち（last-write-wins）です。**
  公開時の再検証は並行性トークンを持つ型だけが対象のため、版のない同一行を 2 つの保存が奪い合うと、後から公開した側の値が残ります。
  ただし後勝ちは「行の復活」までは含みません。
  他者が先にその行を削除していた場合、更新しようとしていた保存は古いスナップショットを書き戻さず、`SaveConflictException`（`SaveConflictReason.NotFound`）で失敗します。
  実 DB の UPDATE は対象行が無ければ 0 行更新であり、知らせずに捨てると「保存できた」と報告しながら行が無い状態になるためです。
  staged 側が削除の場合は競合になりません（既に無い行の削除は実 DB でも no-op のため）。
  ただし `SaveOptions.RequireAllOperations` を有効にした保存は、行の無い削除を `SaveConflictReason.NotFound` として報告します。
  この 2 つの規則は版を持つ型にも同じように適用されます（存否は版の比較より先に決まります）。
  例外は、行を削除して同じキーの新しい行を足す保存です：その間に他者が古い行を消していても、削除は 0 行に当たり、新しい行は書かれます（実 DB の DELETE と INSERT と同じです）。
  後勝ちは列ごとで、`ForceOverwrite` の保存も同じです。
  保存が書かなかった列は、公開する時点のストアの値のまま残ります（更新が引き継いだ除外した無制限バイナリ列や、After のフックが blob だけを書いた行のほかの列）。
  そのため、その間に他者が書いた blob や列は古い値へ戻らず、両方が書いた列は保存の値になります。
- **`InsertWhenUpdateMissing` は公開時の窓までは面倒を見ません。**
  UPDATE と INSERT へのフォールバックの選択は、ストアのロックを保持している保存フェーズで決まります。
  その後に他者がその行を削除すると、保存は staged な更新を抱えたままになり、公開時の検証は INSERT へ切り替えるのではなく `SaveConflictException`（`SaveConflictReason.NotFound`）を報告します。
  実 DB には対応する窓が存在しない（文が書き込むその瞬間に行の不在を見る）ため、「並行削除があっても `InsertWhenUpdateMissing` で通る」ことを前提としたテストは、このバックエンド固有の挙動を見ていることになります。
- **`DateTime` の Kind と `decimal` のスケールを、書いたとおりに返します（DB は DB の形で返します）。**
  インメモリストアは書いた値をそのまま返し、`DateTime` は `DateTimeKind` を、`decimal` はスケール（小数点以下の桁で、末尾の 0 も含む）を保ちます。
  DB の実装先（QuickER 版 Repository・EF Core・その前に立つリモートサービス）は、SQL Server でも SQLite でも、`DateTime` を `DateTimeKind.Unspecified` で読み戻します。
  tick は `datetime2` の列と、小数 7 桁を保つ SQLite では書いたとおりに残ります。
  `decimal` は、SQL Server では列の宣言のスケールで（`decimal(10,2)` の列の `1.1` は `1.10` で読み戻ります）、SQLite では末尾の 0 を落として（`1.10` は `1.1` で読み戻ります）返ります。
  `DateTime` の等値は Kind を、`decimal` の等値はスケールを見ないので、値は実装先をまたいで等しく、`==` で比べるテストはどの実装先でも成り立ちます。
  `Kind` を読む・値を書式化する・文字列で比べるテストは、このバックエンド固有の挙動を見ていることになります。
- **SQL Server は一部の値を変えて保存します（インメモリストアは書いたとおりに保ちます）。**
  列より小数の桁が多い `decimal` は、列のスケールへ四捨五入されます（ちょうど半分は 0 から遠い側。`decimal(10,2)` の列の `1.245` は `1.25` で保存されます）。
  `datetime2(n)`・`time(n)`・`datetimeoffset(n)` の列の桁を超える小数秒も四捨五入され（ちょうど半分は上げます）、`date` の列は `DateTime` の日付だけを保ちます。
  `nchar(n)` の値は空白で `n` 文字に詰めて読み戻ります。
  `binary(n)` の列へ書いた短い値は `0x00` で `n` バイトに詰めて読み戻ります（`binary(4)` のキーの `0x09` は `0x09000000` として読み戻ります）。
  キーと条件の値はその列へ保存したときの値に直して比べるので、短い値でも詰めた値でも同じ行が見つかります（[「大文字小文字・空白・日付部品」](code-generation-queries.ja.md#大文字小文字空白日付部品)の節のバイナリの段落）。
  `varchar`・`char` の列はコードページ（既定の照合順序では 1252）が表せる文字を保ち、ほかの文字を `?` か近い文字に置き換えます（`Ā` は `A` になります）。
  QuickER 版 Repository と EF Core は、どの経路（`BulkInsertAsync` を含む）でも同じ値を保存します。
  これらの値が書いたとおりに残ることに頼るテストは、SQL Server についての証拠になりません。

## マルチターゲット Repository（sqlserver + sqlite）

`--repository-dialects sqlserver,sqlite` を指定すると、中立契約を 1 回・方言別実装を `.SqlServer` / `.Sqlite` サブ名前空間へ出力し、keyed DI で同一プロセスから複数 DB へ書き分けられます。

```csharp
services.AddGeneratedSqlServerRepositories(serviceKey: "server", sqlServerConn);
services.AddGeneratedSqliteRepositories(serviceKey: "local", sqliteConn);

// 解決側は同一の契約型を keyed で選ぶ
var server  = provider.GetRequiredKeyedService<ICustomerRepository>("server");
var local   = provider.GetRequiredKeyedService<ICustomerRepository>("local");
```

共有 Entity は 1 つの型しか持てないので、列の型は SQL Server と SQLite の両方で同じ C# 型へ写る必要があり、食い違うと生成は列を名指しするエラーで止まります。
SQL Server の `smalldatetime`・`smallmoney`・`image` は、SQLite では `datetime`・`money`・`blob` と同じに扱います（SQLite は `smalldatetime` の値を分へ丸めずに持ちます）。
`dec` は `decimal`、`binary varying` は `varbinary` と同じ型として読みます。
単精度の `real`・`float(1)`〜`float(24)` の列はマルチターゲットで生成を断ります。
SQL Server では `float` ですが、SQLite の `REAL` は倍精度の `double` だからです。
マルチターゲットでは `float(53)`（SQLite の図では `FLOAT`）を使ってください。
`BLOB`・`BOOLEAN`・`DOUBLE` などの SQLite だけの型の名前も、SQL Server の型ではないので断ります。
`INTEGER` も断ります。SQL Server では 4 バイトの `int`、SQLite では最大 8 バイトの整数で、大きさが違うためです。

### マルチターゲットでの rowversion 列

`rowversion` 列は方言ごとに別の C# 型へ解決されます（SQL Server は `byte[]`、SQLite は日時または未知の型）が、共有 Entity は 1 つの型しか持てません。
QuickER はこれを行バージョンの解決（`byte[]` と `[StoreGeneratedColumn]`）へ統一し、型不一致エラーで止める代わりに、統一した列を Info 診断で通知します。
統一後の両者は別のものを意味しますが、その違いこそが狙いです。

| 側 | 列の意味 | 書き込み | 版ガード |
|---|---|---|---|
| SQL Server（サーバー） | DB が採番する並行性トークン | INSERT / BulkInsert / UPDATE の対象外。採番された版はエンティティへ書き戻される | あり（古い版は `SaveConflictException`） |
| SQLite（ローカル） | 通常のバイナリ列 | 他の列と同じく INSERT / BulkInsert / UPDATE が書き込む | **なし**（エンティティが持つ値のまま書かれる） |

このため、この列はローカル側がサーバーの版を写して持つ場所として使えます。
サーバーから行を（版込みで）読んでそのままローカルへ格納し、後でその版をサーバー側更新のガード値として送り返す、という流れです。
ローカルで作った行はまだ版を持たないため、方言切替では同時に NOT NULL も解除されます（[方言切替](database.ja.md#方言切替)）。

```mermaid
sequenceDiagram
  participant App as アプリ
  participant S as SQL Server（サーバー）
  participant L as SQLite（ローカル）
  App->>S: 行を版込みで読む
  S-->>App: 行（版を含む）
  App->>L: そのまま格納する（版も書き込む）
  App->>L: 後で行を読む
  L-->>App: 行（写した版）
  App->>S: その版をガード値にして更新する
  alt 版が古い
    S-->>App: 競合として拒否する（SaveConflictException）
  end
```

#### 既知の制限

- **ローカル側は守られません。**
  SQLite では版ガードが働かないため、ローカルの書き手どうしは上書きし合います。
  そこでの版はロックではなくデータです。
- **ミラーの鮮度は誰も保証しません。**
  列には最後に書かれた値が入っているだけです。
  同期を飛ばしたまま古い値で押し戻せばサーバーが競合として拒否しますが、これは意図した結果です（再取得して適用し直してください）。
- **ローカル側の `ForceOverwrite` は no-op です**（外すべきガードがありません）。
- EF Core 版 Repository はマルチターゲットと併用できない（診断エラー）ため、ここで説明したミラーは QuickER 版 Repository の話です。

ミラーを実際に同期させる処理は、この 2 つの Repository を使って自分で書くこともできますし、[双方向同期の支援](code-generation-sync.ja.md#双方向同期の支援--generate-sync-support)に生成させることもできます。

## デスクトップアプリで接続先を切り替える

デスクトップアプリは、生成コードが今持つ登録だけで、データの置き場所を設定で選べます。
この節では、HTTP 越しのサーバー・SQL Server への直結・端末の SQLite だけ、の 3 つのモードを持つアプリを組みます。
どのモードでも、端末の SQLite は[双方向同期](code-generation-sync.ja.md#双方向同期の支援--generate-sync-support)でサーバーとそろえます。
ビルドはマルチターゲット（`--repository-dialects sqlserver,sqlite`）で、`--generate-sync-support` と `--generate-remote-services` を付けます。
例は QuickER 版の Repository で書きます（EF Core 版とインメモリの登録には keyed 版がありません）。

### どの型に依存するか

**どのモードでも動かしたいコードは、`I{Entity}RemoteRepository` に依存させます。**
HTTP のクライアントは、この契約だけを登録します。
SQL Server と SQLite の登録は `I{Entity}Repository` を登録し、同じスコープの同じインスタンスを `I{Entity}RemoteRepository` としても返します。
`I{Entity}Repository` だけにあるもの（`Query()`・生 SQL・一括追加）はネットワークを越えないので（[リモート対応インターフェイス](code-generation-remote.ja.md#リモート対応インターフェイス--generate-remote-contracts)）、それが要るコードは端末の DB に対して、そのキーで書きます。

### モードごとの登録

```csharp
using Sqlite = MyApp.Repositories.Sqlite;   // 自分のビルドの SQLite の Repository の名前空間

public enum BackendMode { Http, SqlServer, LocalOnly }

public sealed record BackendSettings(
    BackendMode Mode,
    string LocalConnectionString,
    string ServerAddress,
    string SqlServerConnectionString);

public static class BackendRegistration
{
    public static IServiceCollection AddBackend(this IServiceCollection services, BackendSettings settings)
    {
        // 1. 先に端末の DB：同期のエンジンは "local" で登録した接続ファクトリを包む
        services.AddGeneratedSqliteRepositories(serviceKey: "local", settings.LocalConnectionString);

        // 2. サーバーの側を "server" で。そこへ届く差分ソースも一緒に
        switch (settings.Mode)
        {
            case BackendMode.Http:
                services.AddGeneratedHttpRemoteRepositories("server", settings.ServerAddress);
                services.AddGeneratedHttpSyncSources(settings.ServerAddress);
                break;

            case BackendMode.SqlServer:
                services.AddGeneratedSqlServerRepositories(serviceKey: "server", settings.SqlServerConnectionString);
                services.AddGeneratedDirectSyncSources(serverServiceKey: "server");
                break;

            case BackendMode.LocalOnly:
                // "server" は端末の DB を読み書きし、接続はローカルの接続ファクトリで開く
                services.AddGeneratedSqliteRepositories(serviceKey: "server", settings.LocalConnectionString);
                services.AddKeyedSingleton<Sqlite.ISqlConnectionFactory>(
                    "server",
                    (provider, _) => provider.GetRequiredKeyedService<Sqlite.ISqlConnectionFactory>("local"));
                break;
        }

        // 3. 同期のエンジンは最後
        return services.AddGeneratedSyncEngine(localServiceKey: "local");
    }
}
```

| キー | `Http` | `SqlServer` | `LocalOnly` |
|---|---|---|---|
| `"local"` | 同期がそろえる SQLite の Repository | 同じ | 同じ |
| `"server"` | HTTP 越しの `I{Entity}RemoteRepository` | SQL Server の Repository | 端末の DB を読み書きする SQLite の Repository |
| キーなし | HTTP の差分ソースと `SyncEngine` | 直結の差分ソースと `SyncEngine` | `SyncEngine`（このモードでは解決しない） |

**登録は、端末の DB・サーバーの側・`AddGeneratedSyncEngine` の順にします。**
`AddGeneratedSyncEngine` はローカルのキーで登録した接続ファクトリを包むので、その登録が先に要ります（[組み立て方](code-generation-sync.ja.md#組み立て方)）。
キーはこのページと[リモート](code-generation-remote.ja.md)・[双方向同期](code-generation-sync.ja.md)のほかの例と同じで、アプリが読み書きする側を `"server"`、同期がそろえる SQLite を `"local"` にします。
差分ソースと `SyncEngine` にはキーを付けません（1 つのコンテナが持つエンジンは 1 つです）。

**利用する側はモードを知りません。**
サーバーに対して読み書きする画面は `[FromKeyedServices("server")] I{Entity}RemoteRepository` を受け取り、端末だけのモードでも同じ型で端末の DB を受け取ります。
同期した端末のデータを読む画面は `[FromKeyedServices("local")] I{Entity}Repository` を受け取ります。

**端末だけのモードでは、`"server"` の接続をローカルの接続ファクトリで開きます。**
これは `AddGeneratedSyncEngine` が包む接続ファクトリで、そこから渡す接続は開くたびに、同期のトリガーを張り、残っていればトリガーが見る印を戻します（[ローカル編集の捕まえ方](code-generation-sync.ja.md#ローカル編集の捕まえ方)）。
そのため、端末だけのモードの書き込みも未送信の変更として記録され、ほかのモードへ切り替えた後の最初の同期で送られます。
`"server"` が自分の接続ファクトリを持ったままだと、その接続はこの確かめを通らずに開きます。
この差し替えは `AddGeneratedSyncEngine` の後に置いてもかまいません。
差し替えはコンテナが組むときにローカルの接続ファクトリを引くので、どちらの順でも包んだ方を受け取り、エンジンが断るのは自分のローカルのキーで登録し直した接続ファクトリだけです。

**端末だけのモードは差分ソースを登録しないので、このモードでは `SyncEngine` を解決しません。**
解決すると、差分ソースが無くて失敗します。

**二度と同期しないアプリは、端末だけのモードで `AddGeneratedSyncEngine` を外してもかまいません。**
そのときは、接続が開いてもトリガーを張らず確かめもしないので、その間の書き込みが記録されるのは、前の同期が張ったトリガーがその表に残っているときだけです。
そのため、その DB を同期へ戻しても、エンジンを外していた間の変更が全部送られるとは限りません。

### 操作ごとにスコープを開く

**操作ごとにスコープを開き、その中で Repository とエンジンを解決します。**
Repository・`SyncEngine`・差分ソースは Scoped で、接続ファクトリ・SQL の実行器・共有の HttpClient はシングルトンで登録されます。
デスクトップアプリにはスコープを区切る要求が無いので、コマンドごとにスコープを開き、コマンドが終わったら破棄します。

```csharp
public sealed class CustomerListViewModel(IServiceScopeFactory scopeFactory)
{
    public async Task<bool> UpdateAsync(CustomerEntity customer, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredKeyedService<ICustomerRemoteRepository>("server");

        return await customers.UpdateAsync(customer, cancellationToken: ct);
    }

    public async Task<SyncResult> SyncAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<SyncEngine>().SyncAsync(cancellationToken: ct);
    }
}
```

ルートのプロバイダから解決した Scoped のサービスは、それが解決したもの（Save フックなど）と一緒にプロバイダの破棄まで生き続け、スコープを検証するコンテナではその解決が断られます。
そのため、ウィンドウと同じだけ生きるビューモデルは、Repository ではなく `IServiceScopeFactory` を受け取ります。
スコープを開いても接続は開きません（QuickER 版の Repository は呼び出しごとに接続を開き、呼び出しが終わると閉じます）。

### keyed services を持たない DI コンテナ

生成の登録は `IServiceCollection` に入り、そのファクトリは `GetRequiredKeyedService` を呼びます。
それを組むコンテナには次のものが要ります。

- keyed の登録（`ServiceDescriptor.IsKeyedService`）と `IKeyedServiceProvider`（生成のファクトリと `[FromKeyedServices]` のため）
- Scoped の寿命と `IServiceScopeFactory`
- 自分が作ったシングルトンの破棄（共有の HttpClient はこれで閉じます）

これらを持たないコンテナでは、同じ `IServiceCollection` から Microsoft.Extensions.DependencyInjection の `ServiceProvider` を組み、生成の登録はそちらに任せます。
アプリのコンテナにはその `IServiceScopeFactory` だけを渡し、それが開くスコープの中で Repository とエンジンを解決し、アプリを閉じるときにそのプロバイダを破棄します。
