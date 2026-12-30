# QuickER.CodeGen.CSharp の詳細：名前のぶつかりとエスケープ

索引は `src/QuickER.CodeGen.CSharp/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 生成型名・メンバー名のぶつかり

### 型名の名簿

- 射影 DTO の型名が生成コードの型名と衝突する定義を生成前に断る入力は、固定の名簿 `GeneratedFixedTypeNames` の 3 集合と、図から決まる名前 `GeneratedTypeNames.Collect`
  - `GeneratedFixedTypeNames`（固定の名簿）：`Runtime`（ランタイム 7 パッケージが宣言する型）・`FixedGenerated`（テーブルや列に依らない生成物の型）・`External`（生成コードが単純名で参照するソース外の型。属性は `Attribute` を省いた綴りも）
  - `GeneratedTypeNames.Collect`（図から決まる名前：エンティティ・EditModel・Mapper・Repository 系・値オブジェクト）。オプションに依らず出し得る名前をすべて返す（GUI・MCP がオプションを知らなくても判定が割れない）
- 名簿が実際の出力より狭いと、その名前の DTO は診断ゼロでコンパイルできない出力になる（`Task` のように単純名で使う型を隠すと、無関係なメソッドまで壊れる）
- `GeneratedTypeNameDriftTests` が、名簿と実際の生成出力の一致を実コンパイルの結果で表明する。テンプレートが新しい型を宣言・参照した瞬間に落ちて、名簿の更新を強制する
  1. ランタイムのパッケージ用ソース 7 本が宣言する型名は `Runtime` と完全一致する
  2. コミット済みの全フィクスチャが宣言する型名は、Runtime・FixedGenerated・テーブルと列から派生する名前（射影 DTO を除く）に収まり、FixedGenerated の名前はどれかに実在する
  3. 全フィクスチャの意味モデルで単純名として参照されたソース外の型名は External に収まり、載せた名前は実際に参照されている
- mutation 実証済み

### 型名のぶつかりを生成時に止める

判定の本体は `GeneratedTypeNames.Analyze` の 1 つだけ。名簿は射影 DTO の検査と同じ（`ForTable`＝エンティティ・EditModel・Mapper・列のインターフェイス・Repository 系の 13 名＋列ごとの値オブジェクトの名前、`GeneratedFixedTypeNames.IsReserved`）。サービスの `ValidateGeneratedTypeNames` は診断の文面を組み立てるだけ。

1. 同じ綴りの型名を 2 つ以上の出どころが作る組はエラー
   - 出どころはテーブルごとに 1 つ。値オブジェクトの名前は作る列が何本あっても 1 つ（同じ綴りの列は型を共有する設計）
   - 出どころの組が同じ名前は 1 件にまとめる（`customer` / `customers` は名前を並べた 1 件）
   - `EnsureSuffix` は名前がすでに接尾辞で終わっていれば付け足さない。表 `order_edit_model` は `order` の EditModel と同じ `OrderEditModel` になり、`i_order`・`in_memory_order`・`ef_core_order` は `order` の Repository の名前を重ねる（`journaling_order` は重ねない＝生成コードに `Journaling` の名前の型が無い。行 `compile-type-names-distinct-*` が見る）
2. 固定の型名と同じ名前はエラー（表 `raw_sql` の `RawSqlMapper`・列 `sql_parameter` の `SqlParameterValue`）
   - 表から作る名前だけは、固定の側に総称型しか無ければ断らない（`GeneratedFixedTypeNames.IsReservedForTable`。表 `sqlite` の `SqliteRepository` と `SqliteRepository<TEntity, TKey>` は、型引数の数が違う別の型）。結果型と列は名簿のまま断る。結果型は言い換えが簡単だが、表の名前は既にあるデータベースの名前で変えられない。結果型の断りすぎは、テストの一覧 `FixedNameNeedlessRefusals` が増減を見張る
   - 表 `entity` は断る。Repository の基本名が空になり、どの構成でもコンパイルできない
3. リモートのルート名（`ToRemoteRouteName`＝エンティティのクラス名から `Entity` を外したもの）が大文字小文字だけ違う表（`order_item` と `orderitem`）はエラー（ASP.NET のルーティングが大小を区別しない）
4. エラーにならずに残る型名のうち、大文字小文字だけ違う綴りの組は Warning（`CodeGen_Warning_GeneratedTypeNamesDifferOnlyInCase`。止めない）。エラーにした名前と、ルート名でエラーにした表の名前は除く

- 判定は構成と名前空間に依らない。出し得る名前をすべて見るので、オプションや出力の形を切り替えても、生成できていた図が壊れない
  - 代わりに、分割出力の `ef_core_order`・Mapper なしの `raw_sql` のように、その構成ならコンパイルできる組も断る
- **型名は Ordinal で比べ、大小を区別しない比較はルート名にだけ掛ける**
  - 型名をほかに大小を区別せずに読む後段は無い。API リファレンスの見出しはエンティティ名だけで、文書の中のリンクは無い。ファイル名は分類と層の単位。ランタイムの大小無視の辞書は列名とプロパティ名。リモートの版の対応表はエンティティの型名を Ordinal で照合する
  - 大小を区別せずに比べると、表ごとに綴りの違う列（`user_id` と `userid`）の値オブジェクトを理由なく断る
  - ルート名はリモートを生成しない構成でも止める（後からリモートを有効にしても図が壊れない）
- 名簿 `ForTable` は生成器の命名規則の写しなので、`GeneratedTypeNameDriftTests` が実際の出力と一致し続けることを固定する
- ガード：`CodegenCaseTests` の行 `diag-type-name-collision-*`（表 `order` とぶつかる 7 つの表 × 出力の形 3 つ＝1 ファイル・分割・層別。`diag-type-name-collision-singular-plural` も）・`diag-type-name-reserved-*`（固定の型名・出力の形 3 つ）・`compile-type-names-generic-only-*`（総称型とだけ同じ名前になる表が、出力の形 3 つで通る）・`diag-type-name-route-case-collision-*`（出力の形 3 つ。エラーだけで警告を重ねない）・`diag-type-name-case-only-warning`（大小違いの警告がちょうど 1 件で、生成物はコンパイルできる）・`diag-type-name-not-warned-*`・`compile-type-names-distinct-*`（ぶつからない組は出力の形 3 つとも診断なしでコンパイルできる）。mutation 実証済み

### エンティティのメンバー名の大文字小文字

大文字小文字だけ違うメンバー名も、構成に依らず生成時のエラーで止める。

- 理由：エンティティを読み書きする JSON の設定（`RemoteJson.Options`・SQL Server の FOR JSON の設定）がどちらも `PropertyNameCaseInsensitive` で、大小だけ違う 2 つのプロパティは、コンパイルが通っても型の情報を組み立てる時点で `The JSON property name ... collides with another property` になる
- 列どうし：`ColumnPropertyNameCollisions.Find`（プロパティ名を OrdinalIgnoreCase でまとめる）が判定の本体
  - 生成前の検証 `ValidateColumnPropertyNameUniqueness` がエラーにする（綴りまで同じなら従来の文面、大小だけ違えば `CodeGen_Error_ColumnPropertyNamesDifferOnlyInCase`）
  - `GeneratedTypeNames.Analyze` が、その列を型名の大小違いの警告の出どころから外す（外さないと、エラーと「生成物はこのままで動く」という警告が同じ列に重なる）
- 列・ナビゲーション・基底の JSON に出る公開プロパティ：ビルダーの `ReportCaseOnlyMemberNames` が、綴りの違う組だけを `CodeGen_Error_GeneratedMemberNamesDifferOnlyInCase` で止める。綴りまで同じものは従来の Ordinal の検査の担当
  - 基底の名簿は `GeneratedFixedMemberNames.EntityJsonVisibleBase`（`RowState` だけ）。計算で出すだけのプロパティ（`IsAdded`・`IsUpdated`・`IsRemoved`・`HasChanges`・`DisplayName`）は `[JsonIgnore]` で JSON に出ないので、大小だけ違う列とぶつからず、入れない（入れるとぶつからない列を理由なく断る）
- EditModel は JSON で読み書きしないので Ordinal のまま
- ガード：`CodegenCaseTests` の行 `diag-member-name-case-only-*`（大小だけ違う列・列とナビゲーション・基底の RowState の 3 つの形 × 構成 2 つ＝リモートあり・なしでエラー。構成 full の列の行は、エラーだけで値オブジェクトの型名の大小違いの警告を重ねないことも見る）・`compile-member-name-case-editmodel-only`（EditModel だけの大小違いは診断なしでコンパイル）・`compile-member-name-case-derived-flags`（JSON に出ない計算プロパティと大小だけ違う列は診断なしでコンパイル）・`diag-type-name-refused-pair-not-warned-reserved`（型名側の `sql_parameter` と `sqlparameter` もエラーだけで警告を重ねない）・`GeneratedMemberNameCaseTests`（診断の無い図＝計算プロパティと大小だけ違う列を含む＝は実際の Kestrel のリモートで全エンティティを書いて読み戻せる）・`GeneratedFixedMemberDriftTests`（基底の名簿と、`[JsonIgnore]` の無い基底の公開プロパティの一致）・`NameFuzzCompilationTests` の SqlServerFull の実行時の段（`GeneratedRuntimeProbe`＝読み込んだ生成物で全エンティティを両方の JSON の設定で組み立て、エンドポイントを登録して、同じ HTTP メソッドで大小だけ違うパターンを探す。種に依らず `i_d`・`rowstate`・`case_route`・`caseroute` を置く）。mutation 実証済み

### 同期の記述子の一覧のメンバー名

- 同期を生成するとき、記述子の一覧 `GeneratedSyncTables`（静的クラス）に、表ごとの記述子のプロパティ（名前はリポジトリ名）と固定の一覧 `All` が並ぶ。記述子のプロパティ名が `All` と同じになる表（`all`・`alls`＝単数化で同じリポジトリ名）は CS0102 でコンパイルできず、object から継ぐメンバーの名前になる表（`to_string`・`get_hash_code`・`get_type`・`memberwise_clone`・`finalize`）は継いだメンバーを隠して CS0108 の警告になる。どちらも生成の診断は 0 だった。
- シンボル表検証（`ValidateGeneratedMemberNames`）が `model.SyncTables`（同期を生成しないとき空）の表ごとに、記述子のプロパティ名を名簿 `GeneratedFixedMemberNames.SyncTablesFixed`（`All`）・`SyncTablesInherited`（object の公開・プロテクトのメソッド）と照らし、`CodeGen_Error_GeneratedMemberNameCollision`（クラス `GeneratedSyncTables`・表）で止める。継いだメンバーの由来は `CodeGen_Origin_InheritedMember`。
  - 同期を生成しない構成では断らない（`GeneratedSyncTables` は同期を生成するときだけ出る）。型名の判定（`GeneratedTypeNames.Analyze`）が構成に依らず断るのと違うのは、こちらが同期の出力の中のメンバー名だから。
  - object の `Equals`・`ReferenceEquals` は、単数化（末尾の s を外し、ss は残す）がリポジトリ名に作らないので、行では確かめない（名簿には入れる）。
- ガード：`CodegenCaseTests` の行 `diag-sync-member-name-reserved-*`（6 表 × 出力の形 3 つ）・`compile-sync-member-names-distinct-*`（近いがぶつからない名前は警告 0 でコンパイル）・`compile-sync-member-reserved-names-without-sync-support`・`NameFuzzCompilationTests`（構成 SyncBoth と、種に依らず置く名前 `all`）・`GeneratedFixedMemberDriftTests.SyncTablesFixed_ShouldMatchGeneratedSyncTablesResidual`・`GeneratedFixedMemberDriftTests.SyncTablesInherited_ShouldMatchObjectMembers`。

### 式に書く型の名前（ExpressionTypeNames）

- 式の中の `Convert.ToHexString(…)` の先頭は、型の名前より先に、同じクラス（継いだものを含む）のメンバーの名前を探す。列 `convert`・表 `guid`・列 `code_value`（列 `code` の値オブジェクト `CodeValue` と同じ名前）があると、型でなくメンバーに束縛されてコンパイルできない
- 図の名前のメンバーを持つクラスの式に型を書くときは、`ExpressionTypeNames` を通す。同じ名前のメンバーがあるときだけ `global::{名前空間}.{型}` で書く
  - いつも修飾すると、名前のぶつからない図の生成物まで変わる
  - 通すクラスは、エンティティ・EditModel・同期の記述子の一覧（`GeneratedSyncTables`）の 3 つ。テンプレートは `*_reference` の値（`sql_db_type_reference` など）を書く
  - 型だけが来る場所（`new X()`・型引数・宣言の型・属性の名前）はメンバーに隠れないので、通さない
- 名前空間は、ランタイムの型なら `GeneratedFilePlanner.ResolveFixedRuntimeNamespace`、値オブジェクトなら `ResolveValueObjectNamespace` から引く。出力の計画と別に組み立てると、分割・層別・パッケージ参照のどれかでだけ外れる
- ガード：`CodegenConfig/FixedNames`（名前の全部を列・表・ナビゲーションに置いてコンパイルする総当たり・式に書く型の一覧との照合 `FixedNameHidingTests`・分割と層別の出力 `FixedNameLayoutGuardTests`）

### 名前空間の分かれる出力に書く図の型（ImportedTypeNames）

- 図から決まる型を `using` で取り込んで書くファイルでは、同じ `using` が取り込む標準ライブラリの型と名前が重なるとコンパイルできない（CS0104。結果型 `Version`・説明書の変換のファイルの値オブジェクト `JsonValue`）。外側の名前空間の途中の語と同じ名前なら、名前空間のほうに当たる（CS0118）
- 射影の結果型と、説明書の変換の表に書く型は `ImportedTypeNames.Of` を通す。型を宣言する名前空間の中（自身か入れ子）に書くファイルでは単純名のまま、ほかでは `global::` から書く
  - いつも修飾すると、名前空間が 1 つの出力まで全部変わる
  - ほかの図の型は通さない。末尾が `Entity`・`EditModel` などに決まっていて `using` の型と重ならず、重ならないことは総当たりが計算して確かめる
- ガード：`FixedNameUsingOverlapTests`・`FixedNameLayoutSplitTests`・`FixedNameLayoutSplitNamedTests`・`FixedNameLayoutLayeredTests`・`FixedNameLayoutTwoDialectsTests`

### 図から決まる型と同じ名前の名前空間

- 名前空間が 2 つ以上の出力では、図から決まる型の名前が名前空間の語とぶつかり、修飾しても直らない形がある。型の完全名が名前空間の完全名と同じ形（CS0101）と、単純名で書く所から型より先に名前空間へ当たる形（CS0118）
- `ValidateTypeNamesAgainstNamespaces` が、組み終えた生成モデルの型と出力の計画を照らし、`CodeGen_Error_GeneratedTypeNameIsNamespace` で止める。射影の結果型は書く側で修飾するので、CS0101 の形だけを断る
- 修飾するかの判定と断るかの判定は、どちらも `NamespaceLookup` を通す。別々に書くと、修飾もせず断りもしない形ができる
- 既定の名前空間の語（`EntityFrameworkCore`・`InMemory`・`Repositories`・`SqlServer`・`Sqlite`・`Sync`）と同じ名前の結果型は、出力の設定に依らず、クエリを定義する入口で断る（名簿は `GeneratedFixedTypeNames`）。設定で決まる名前空間の語は、入力の判定が設定に依らない決まりなので、生成の診断だけが断る
- どの入口でも、断る生成は前の生成物を 1 つも変えない（断るのは書き始める前）
- ガード：`FixedNameNamespaceTypeRemoteSplitTests`・`FixedNameNamespaceTypeRemoteTests`・`FixedNameNamespaceTypeSyncSplitTests`・`FixedNameNamespaceTypeSyncTests`（断る答えとコンパイラの答えの一致。断りすぎも赤）・`FixedNameContractNamespaceTests`（既定の語の一覧）・`FixedNameNamespaceEntryTests`（入口）

### 修飾名は global:: から書く

- テンプレート・生成器が書く `System.`・`Microsoft.`・`QuickER.` で始まる修飾名（ブロックの中の using・XML コメントの `cref`・`System.Net.IPAddress` など型マッパーの型名を含む）は、全部 `global::` から書く
  - 付けないと、利用者の名前空間の途中の語（`MyApp.System.Domain`）と、同じ名前の結果型（`System`）に先頭の語が当たってコンパイルできない。`cref` は CS1574 の警告になる
  - 型マッパーの戻り値は変えず、生成コードへ書く前に `GlobalTypeNames.Qualify` が付ける。診断・API リファレンスは `GlobalTypeNames.ForDisplay` で外す
- ガード：`FixedNameHidingTests.Qualifiers_MatchOutput`（`global::` の無い修飾名が 0）・`FixedNameNamespaceTests`・`CodegenConfig/FixedNames`

### DbSet の名前

- DbSet の名前は表の名前の複数形なので、型名の違う 2 つの表（`movie` と `movies`、`categorie` と `category`）が同じ名前になる。1 つの表だけがその名前を使い、もう 1 つは `{エンティティのクラス名}Set` にして `CodeGen_Warning_EfCoreDbSetRenamed` で名指しする（`BuildEfCoreDbSets`）
  - 元の名前を使うのは、その複数形で書かれた表。無ければ名前の序数順で先の表。図の並びで決めると、並べ替えただけで名前が変わる
  - `QuickErDbContext` 自身のメンバー（名簿 `GeneratedFixedMemberNames.DbContextFixed`）と同じ名前になる表（`configure_conventions`）は、1 つでも別の名前にする。DbContext の基底のメンバーと同じ名前は、別の名前にせず `new` を付ける（→ `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md`「基底のメンバーと同じ名前の宣言」）
- **重ならない表の名前は変えない**
- 別の名前は `Set` で終わり、DbSet の名前は `s` で終わるので、別の名前どうし・ほかの DbSet とは重ならない
- ガード：`CodegenCaseTests` の行 `compile-dbset-*`（どちらの表が元の名前を使うか・図の並びに依らないこと・警告の名指し）・`GeneratedFixedMemberDriftTests.DbContextFixed_ShouldMatchQuickErDbContextResidual`・`CodegenConfig/FixedNames`

### EditModel の表示名の仕組みの省略

- 列かナビゲーションの名前が、表示名のヘルパ `GetDisplayName` と同じになる EditModel は、表示名の仕組みを省いて検証の文をプロパティ名で組み、`CodeGen_Warning_EditModelDisplayNameCollision` で知らせる
- ナビゲーションの名前は、ヘルパを出す EditModel（値オブジェクトでない列がある）でだけ見る。出さない EditModel では重ならず、検証の文は値オブジェクトの表示名のまま変わらないので、見ると「仕組みを省いた」という誤った警告だけが出る
- ガード：`CodegenCaseTests` の行 `compile-edit-model-display-name-navigation*`（値オブジェクトの有無の 2 行）・`CodegenConfig/FixedNames`

### 結果型のフィールドが隠す object のメンバー

- 射影の結果型は object だけを継ぐ。フィールドの名前が object のメンバー（名簿 `GeneratedFixedMemberNames.ResultTypeBaseMembers`＝`Equals`・`GetHashCode`・`GetType`・`MemberwiseClone`・`ReferenceEquals`・`ToString`）と同じときだけ、宣言に `new` を付ける
  - 付けないと CS0108 の警告が出て、警告をエラーにする利用者のプロジェクトで止まる。`Finalize` は付けると余分な `new`（CS0109）になるので名簿に入れない
  - 断らなくてよいのは、生成コードもランタイムも、結果型の行へ `ToString()`・`Equals`・`GetType()` を結果型として呼ばないため。値は反射（派生の側の宣言だけを見る）か初期化子で入れる
- ほかの生成クラスは別の決まりで通す：エンティティと EditModel は基底の名簿（object まで含む）で `new` を付け、DbSet は DbContext の名簿で `new` を付け、同期の記述子の一覧は断る
- ガード：`CodegenConfig/FixedNames`（結果型のフィールドに名前の全部を置き、警告 0 を見る）・`CodegenCaseTests` の行 `exec-base-member-names-result-fields`（簡易 DSL・生 SQL の射影と JSON の往復）・`GeneratedFixedMemberDriftTests.SyncTablesInherited_ShouldMatchObjectMembers`（名簿の元が object の実物と一致する）

### ナビゲーション名と外部キーの重複

- `ResolveNavigationNames` は、2 つのテーブルの間の全リレーション（向きを問わない）ごとに、まず向きごとの規則（同じ（親表, 子表）に 2 本以上なら役割名）で名付ける
  - その名前が同じクラスで重なる（Ordinal・`HasCollidingNavigations`）ときだけ、その全リレーションを役割名で名付け直す
- 自己参照の親参照だけは最後に決める（`NameSelfReferenceParents`）。いつも役割名で、同じ表か基底（`BaseMembers`）のメンバーと重なるときだけ表の単数形を足す（`ParentCategory`）。それも重なれば Error
- **重ならない組の名前は変えない**
- 同じ親・子・列ペアの外部キーが 2 本以上（単一列の列ペア・多対多でない＝ナビゲーションを作るもの）は、役割名でも区別できない
  - 生成前の検証 `ValidateDuplicateForeignKeys` が、DDL と同じ実効名（`ConstraintNames.ResolveForeignKeyNames`）で両方の制約名と列を名指しする `CodeGen_Error_DuplicateForeignKey` で止める（ビルダーへ届かないので、メンバー名の重複のエラーは出ない）
- ガード：`NavigationNameCollisionTests`・`GeneratedFixedMemberDriftTests`。mutation 実証済み

## 名前・型文字列の信頼境界（C# 生成側）

テーブル名・列名・制約名・クエリ名と `Column.DataType` は、GUI 自由入力・DB 取込・DBML / Excel 取込・MCP / AI 経由の任意文字列。Description と違い、出力側でエスケープされない箇所が層をまたいで散らばりやすい。
方針は「生成前診断（名前の改行・制御文字のみ Error）＋出力側は共通ヘルパーへ集約」。
SQL 側（動的 SQL・`--` コメント・型文字列・名前の入口検証・合成制約名のクォート）は `src/QuickER.Provider/CLAUDE.md`「SQL の信頼境界」を見る。ここは C# 生成側。

### C# リテラルのエスケープ

- 名前・説明を C# の文字列リテラルへ書くヘルパーは 3 種
  - `EscapeNameForCSharpString`（名前用。空白のみを空へ畳まない）
  - `EscapeForCSharpString`（説明用）
  - `EscapeForCSharpInterpolatedString`（`$"…"` のリテラル部。波括弧も二重化）
- 適用面：`[Table]` / `[Column]` / `[NavigationReference]` の 4 引数 / EF Core の `ToTable` / `HasColumnName` / `SyncTableDescriptor.TableName` / インメモリのサンプル値式
  - 同期 SQL の識別子は `CSharpGenerationModelBuilder.Sync.QuoteIdentifier`（終端クォート二重化）を通す
  - 同期の表ごとの記述子は、ローカルの変更の記録（`SyncLocalTracking`）のために `LocalTableName`・`LocalKeyColumnName`・`LocalUnboundedBinaryColumnNames` の 3 つを、引用していない生の名前として焼き込む。クォートはトリガーの SQL が実行時に自分で行う。名前がスキーマ修飾の表（`SchemaQualifiedName.TrySplit` が真。判定の正本は `CSharpGenerationModelBuilder.IsSchemaQualifiedTable`）は、SQLite では別の DB の表になりトリガーを付けられないので、同期の対象にも参照元（`LocalReferences`・`UnlistedReferencingTableNames`）にも数えず、Warning `CodeGen_Warning_SyncSchemaQualifiedTables` で名指しする（同期できる表が 1 つも無い判定もこの判定を通す）。ガード：`CodegenCaseTests` の行 `diag-sync-schema-qualified-table-excluded-with-warning`・`diag-sync-only-schema-qualified-tables-is-error`・`diag-sync-schema-qualified-table-without-sync-support-no-warning`・`exec-sync-quoted-names-local-tracking-records-on-sqlite`（→ `src/QuickER.Runtime.Sync/CLAUDE.md`「ローカルの変更の記録（SyncLocalTracking）」）
- 改行の畳み込みは、`ReplaceLineEndings` が改行にする集合全部（CR / LF / NEL U+0085 / FF U+000C / U+2028 / U+2029）を対象にする（`FoldNewLines`）
  - C# 言語仕様の new-line 5 種に絞ると、描画後のレンダラーの `ReplaceLineEndings` が FF を実改行へ変え、説明 1 つで XmlDoc・リテラルが行をまたぐ
  - ガード：`CodegenCaseTests` の行 `code-xmldoc-form-feed-collapses-and-no-injected-member`（説明の出口＝XmlDoc・`[DbColumnMeta]` の引数・EditModel の表示名のリテラルが畳んだ 1 行のまま残り、注入した名前のメンバーがどこにも無く、コンパイルできる）・`NameTrustBoundaryGenerationTests`（生成テキストのどのファイルにも生の FF が残らない）
- ガード：`CodegenCaseTests` の行 `compile-name-quoted-backslash`（`"` と `\` を含む表・列・一意制約・外部キーの名前で、`[Table]` / `[Column]` / `[UniqueConstraint]` / `[NavigationReference]` の引数の定数値が名前と完全一致し、コンパイルできる）・`model-efcore-quoted-names-escaped`（EF Core のモデルの表名・列名が名前と完全一致）・`compile-name-braces-inmemory-seed`（波括弧の列名のインメモリのシードがコンパイルでき、値を作れる）

### 文字列リテラルへ書く規則の正本

- 生成コードの文字列リテラルへ文字を書く規則の正本は `GeneratedLiteralText`
  - 改行になる文字の集合（`IsLineBreak`）と、リテラルに生のまま書けない文字（C0 制御文字・DEL・改行になる文字・対になっていないサロゲート＝`MustEscape`）を 1 か所で持つ
  - 条件式の文字列（`RenderStringLiteral`）・生 SQL（`RenderSqlLiteral`＝逐語リテラルに書けない文字は通常のリテラルの断片へ回す）・図の名前と説明（`EscapeCSharpStringCore`。改行は空白へ畳む）がすべてここを通す。写すと 1 か所だけ取り残される
  - 生のまま書けない文字のうち制御文字と改行は、名前の検証と同じ Model の `NameControlCharacters` で判定する（`MustEscape` はそれに対になっていないサロゲートを足す）
- 対になっていないサロゲートは、生成ファイル（UTF-8）で U+FFFD に置き換わり、比較の相手・SQL・列名が図と黙って食い違う。`\uXXXX` で書く
  - 名前の検証はサロゲートを断らない（エスケープで正しく出せるため）
- ガード：`QueryLiteralEscapeScanTests`（UTF-16 の全コード単位を 1 本の文字列にして、生成物を UTF-8 で書いて読み直したものとして構文解析し、リテラルのトークンの値が元の値と一致することと、生のままの制御文字・対になっていないサロゲートが無いことと、正しいサロゲートの対をリテラルの綴りに生のまま書くこと〔対を `\uXXXX` 2 つで書いても値は同じなので、綴りで見る〕を見る。DSL・生 SQL・列名の 3 経路を、端に何も足さない形と、対になっていない上位サロゲートを文字列の先頭と末尾に置く形の 2 つの水準で流す）・`QueryCodegenDiagnosticsTests` の「描画後に改行へ変わる文字の集合は、生成器の中で 1 か所にだけ書く」（ソースの走査）。mutation 実証済み

### XmlDoc の名前

- XmlDoc の定型文へ載る名前は、専用の `*XmlDoc` フィールドで XML エスケープする
  - `CSharpClassModel.TableNameXmlDoc` / `CSharpPropertyModel.ColumnNameXmlDoc` / `CSharpValueObjectModel.ColumnNameXmlDoc` / `CSharpEditModelClassModel.TableNameXmlDoc` / `CSharpSyncTableModel.TableNameXmlDoc`
  - テンプレートの `*_xml_doc` 参照サイトは 6 か所（`_01` VO・`_02` Entity とプロパティ・`_03` EditModel・`_07` インメモリシーダー・`_10` 同期記述子）。インメモリのシーダー（`_07`）と同期記述子（`_10`）の 2 か所だけは、説明が無いときのフォールバックでなく無条件文
- ナビゲーションの summary は `CSharpNavigationModel` の 3 つ（`TargetDescriptionXmlDoc`・`TargetTableNameXmlDoc`・`ForeignKeyColumnXmlDoc`）を、`_00` の関数 `navigation_doc_label`（相手の表の説明、無ければ `The {表} table`）と `navigation_doc_link`（`, linked by the {列} column`）が組む
  - 固定文はこの 2 つの関数にだけ書き、`_02` の Entity と `_03` の EditModel の 3 腕（子コレクション・単一子・親参照）の 4 か所が呼ぶ。3 つの値は Entity と EditModel が同じ `NavigationXmlDoc` から入れる
  - 外部キーの列は、表ごとに Entity に出る全部のナビゲーション（印のある子方向・自己参照を含む）を相手の表で数え、2 つ以上のときだけ添える（`MarkSharedTargetTables` の 1 か所）。EditModel の側で数え直すと、印のある子方向が抜けた EditModel だけ同じプロパティの文が割れる
  - 列は 1 本だけ。複合の外部キーはナビゲーションを作らない（`NavigableRelationshipKind.Composite`）
- C# リテラル用のエスケープを XmlDoc へ流用すると、`<` が生のまま残って CS1570 になる。生のまま流すと、U+2028 で `///` 行を抜けて任意の C# を注入できる
- ガード：`CodegenCaseTests` の行 `code-xmldoc-name-angle-bracket-fallback`（説明フォールバックの Entity クラス・Entity プロパティ・値オブジェクト・EditModel クラス・インメモリのシーダーの XmlDoc の完全一致）・`code-xmldoc-stream-accessor-name-angle-bracket`（Stream アクセサの契約・ファイル糖衣の定型文）・`code-xmldoc-navigation-table-name-fallback`（説明の無い相手の表の名前）・`code-xmldoc-navigation-target-description`（説明の XML エスケープと改行の畳み込み・4 腕の種類）・`code-xmldoc-navigation-same-target-foreign-key-column`（外部キーの列の句の数え方）。どれもコンパイルし、CS1570 は警告 0 の判定が拾う。ナビゲーションの 3 行は mutation 実証済み（ラベル・フォールバック・句・数え方・自己参照・2 つのエスケープ・腕の文）

### 名前の制御文字の生成前診断

- C# 生成側は `ValidateNameControlCharacters`（生成前診断 Error）で、テーブル名・列名・制約名の改行・制御文字を断る
- 判定は Model の `NameControlCharacters`（正本・`src/QuickER.Model/CLAUDE.md`「名前に置けない文字（NameControlCharacters）」）。Provider の `SqlComment.ContainsControlCharacter` とツールの入口も同じ判定を通し、写しは置かない（ソースの規則 `name-control-character-copies`）
- 説明は対象外（改行が正当）
- ガード：`CodegenCaseTests` の行 `diag-name-control-character-*`（表・列・一意制約・外部キー・クエリの改行 5 か所と、列名の NEL / LINE SEPARATOR / PARAGRAPH SEPARATOR の 3 つ）・`compile-name-quoted-backslash`（クォートを含むだけの名前は制御文字の診断にしない）
