# QuickER.CodeGen.CSharp / Queries

名前付きクエリ（`ErDiagram.Queries`）から Repository メソッドを生成する側の規則（定義・簡易 DSL のパーサとエミッタ・型整合検査・生 SQL の静的検証・パラメータ名・実装の出し分け）。
式木を SQL へ翻訳する実行時の側（`SqlExpressionTranslator` の NULL 補償・畳み込み・LIKE の束縛・日付部品・ナビゲーションの拒否・生 SQL のバインダ）は `src/QuickER.Runtime/CLAUDE.md` を見る。
利用者向けの NULL 補償の表と簡易 DSL の制約は `docs/code-generation-queries.md`（.ja）の「クエリ（式木 → SQL 変換）」節。
C# リテラルのエスケープの規則（`GeneratedLiteralText`）は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「文字列リテラルへ書く規則の正本」を見る。

## 構造

- 図に保存するクエリ定義（`QueryDefinition`。エンティティ・列は Guid 参照）から Repository メソッドを生成する
- 条件は簡易 DSL（UI 表記も「簡易 DSL」）
  - 比較・AND / OR / NOT・括弧・`IS [NOT] NULL`・`[NOT] LIKE`・`[NOT] IN`・CONTAINS / STARTSWITH / ENDSWITH
  - パーサは `QueryConditionParser`。診断はローカライズ済み
- 条件を単一の C# ラムダ式へエミットし（`QueryConditionCSharpEmitter`）、既存の `Query()` パイプライン（式木→ `SqlExpressionTranslator`／EF Core は Where 直適用）に流す
  - 方言 SQL への翻訳は実行時に行う。エミッタに方言分岐は無い
- VO 列は `Vo.Create(値)` で比較する
- 戻り形は 一覧／単一／件数／射影（DTO 生成・寛容マッパー互換）＋スカラー（生 SQL・手動実装専用）
- 実装方式の UI 表記は「簡易 DSL」「生 SQL」「手動実装 (partial クラス)」。enum は `Dsl` / `Sql` / `Manual` のまま
- 実装の出し分けの統一規則：**SQL（または DSL 共有本体）が与えられていない実装先は手動実装（manual）**
  - 契約宣言のみ生成し、実装は利用者が partial クラスへ通常メソッドで書く（漏れはコンパイルエラー）
  - EF Core × 生 SQL・SQL 辞書にない方言・インメモリがすべて同じ規則に落ちる
- 型トークンの解決は列型と同じくプロバイダ層（`QueryParameterTypeResolver`。列と同一経路）
- LIKE の意味論はランタイムのエスケープ設計に合わせる：リテラルは `%` 位置で分解し、`LIKE @p` は部分一致（値リテラル扱い）。生 LIKE パターンは生 SQL の担当
- EF Core の SQLite は decimal のサーバーサイド比較・並び替え非対応。SQLite × EF Core で使う図の DSL 条件・並び順は整数キーなどに限る
  - 実 DB パリティ：`NamedQueryRawSql{AdoSqlite,EfCoreSqlite}RuntimeTests`（CI 常時実行）

## Repository の無い表のクエリ

- 名前付きクエリは表の Repository のメソッドとして出るので、Repository を作らない表（主キーが 1 列でない＝複合主キー・主キーなし。判定は `HasSinglePrimaryKey`）のクエリは生成されない
- その表のクエリは、表の警告 `CodeGen_Warning_RepositorySingleKeyOnly` の直後に、警告 `CodeGen_Query_SkippedWithoutRepository` で 1 件ずつ名指しする（`CSharpGenerationModelBuilder.WarnQueriesWithoutRepository`）。生成は止めない
  - 形はクエリを飛ばすほかの警告（参照の切れ・生 SQL の未宣言・型整合）と同じ「クエリ 1 件＝診断 1 件」。表の警告だけでは、利用者がクエリの消えたことに気づけない
  - 対象は参照の検証を通った有効なクエリだけ（参照の切れたクエリは `CollectValidQueries` が別の警告で名指し済みなので重ねない）
- Repository 契約を生成しない構成（`GeneratesRepositoryContract` が偽）では、表の警告と同じくクエリの警告も出さない
  - その構成ではどの表にも Repository が無く、Repository の全メンバー（CRUD・`Query()`）が無い。クエリだけが黙って消えるのではなく、構成として Repository を作らないことを選んでいる。表の警告・採番の主キーの警告 `CodeGen_Warning_IdentityPrimaryKeyColumn` と同じ条件に揃える
  - 出すと、エンティティ・EditModel だけを生成する使い方で、クエリを持つ図は毎回クエリの数だけ警告が並び、本当の欠落が埋もれる
- 定義の時点（GUI のクエリ定義ダイアログ・MCP の `set_query`）では知らせない。主キーは定義の後でも変わるので、いつも当たるのは生成の時点だけ。生成の 3 つの入口（GUI・CLI・MCP の `generate_csharp`）は `DiagramCodeGenerator.Generate` → `CSharpCodeGenerationService.Generate` に合流するので、3 つとも同じ警告が出る
- ガード：`CodegenCaseTests` の行 `diag-repository-single-key-composite-query-warning` / `diag-repository-single-key-keyless-query-warning`（簡易 DSL・生 SQL・手動実装のクエリを 1 本ずつ名指しし、主キーが 1 列の表のクエリは警告しない。Exact）・`diag-repository-single-key-query-without-contract-no-warning`（契約なしでは出ない）・網羅の配列の診断の規則（図の形 `composite-only` / `keyless-only` × クエリ × 契約。`Judges/DiagnosticRules.cs` の B 段）。mutation 実証済み（警告を外す・規則を外す・契約なしまで広げる、の各回で赤）

## NULL 許容列の文字列一致

- NULL 許容列の文字列一致は「列が NULL でないこと」を AND した形へエミットする：`(x.Memo != null && x.Memo!.Contains(p))`。否定 `NOT LIKE` も同じ前提の内側で、NULL 行はどちらの向きでも一致しない
- SQL の LIKE は NULL 行を UNKNOWN で落とすため SQL 側では意味が変わらない
- インメモリ実行器は式木をコンパイルして実際に評価するので、前提を書かないと NULL 行で `NullReferenceException` になり、実装先の観測結果が割れる
- NULL 非許容列の生成物はバイト不変
- ガード：`NamedQueryInMemoryRuntimeTests`

## NOT の押し下げ

簡易 DSL の NOT は原子まで押し下げる（`QueryConditionCSharpEmitter.Visit` の `negate`）。

- ド・モルガンで AND / OR を入れ替える。等値は演算子の反転、NULL 判定は向きの反転、IN は NOT IN、文字列一致は既存の Negated へ畳む
- NULL 許容列の順序比較の否定は `(e.Col == null || !(e.Col < x))` を出す
- 規則：NOT と `<>` は C# の否定と同じ（NULL の行も一致）。文字列一致だけは NULL の行がどちら向きでも一致しない
- `!(...)` で包むと SQL の `NOT (UNKNOWN)` が行を落とし、C# の否定（インメモリ）と割れる
- 手書き LINQ の翻訳器はド・モルガン展開しないまま（docs の既知の割り切り）
- ガード：`DslConditionFuzzTests`（SQLite の ADO・EF Core・インメモリ × VO の有無で、docs の意味のオラクルと照合。NOT の段数と NOT が包む合成の種類は次元表の因子 NotNesting で数え、網羅の単位 `DslFuzzUnits.Coverage`〔VO あり〕・`DslFuzzUnits.PlainCoverage`〔VO なし〕の決まった形が NOT NOT・NOT NOT NOT・NOT (AND 群)・NOT (AND (比較, IS NULL)) を毎回流す）・`QueryConditionCSharpEmitterTests`（エミッタの出力の綴りの表）・`Dsl/SqliteMySql`。mutation 実証済み

## 文字列のリテラルの持ち上げ

- 簡易 DSL の文字列のリテラル（比較の右辺・LIKE の分解・CONTAINS などの引数）は、メソッド冒頭の局所変数 `var literal{番号} = "...";` へ持ち上げ、ラムダはその変数を参照する（`QueryConditionCSharpEmitter.Context.LiftStringLiteral`）。同じ値は 1 つの変数を共有し、名前はメソッド引数・ほかの持ち上げ変数とぶつかると `_` を後置する。VO の列は `Vo.Create(literal1)`
  - 理由：ラムダの中の定数は、EF Core が SQL のリテラルへ書き、`IsUnicode(false)` の列と比べると `N` を付けないので、ASCII の外の文字が `?` になって化けた行に一致する。変数にすると EF Core はパラメータにし、`SqlServerQueryParameterInterceptor` が値の型で束縛する（`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SQL Server のクエリのパラメータの型」）
  - QuickER 版 Repository とインメモリは、変数でも定数でも値として扱うので答えは変わらない。数値のリテラルは、float の列と比べるものだけを持ち上げる（`LiftFloatLiteral`＝`var literal1 = 0.1f;`。文字列と同じ `LiftLiteral` の名前の規則・同じ初期化式は 1 つの変数。辞書のキーは描画した初期化式なので、同じ綴りの文字列と数値は別の変数）
    - 理由：PostgreSQL の EF Core のプロバイダは float の定数を倍精度の数として SQL へ書き、列を倍精度へ広げて比べるので、`0.1f` のように 2 進で丸まる値が単精度の行と一致しない（`f > 0.1` は 0.1f の行にも当たる）。変数にすると単精度のパラメータで送られて C# と同じ答えになる
    - ほかの数値のリテラル（整数・decimal・double の列）は定数のまま（EF Core のリテラルは値の型のまま書かれ、C# と同じ答えになる。持ち上げると生成コードが変わるだけ）
- ガード（float の列の数値のリテラル）：`QueryConditionCSharpEmitterTests`（行 `float-literal-lifted`・`value-object-float-literal`・`double-literal-inline`）・`Dsl/PostgreSql`（単位 postgresql-floating と網羅の単位 coverage-postgresql-floating のリテラルの原子）。直す前に PostgreSQL の総当たりの 10 件が赤、持ち上げを外す mutation でエミッタの表の 2 行と同じ 10 件が赤になることを確かめた
- ガード：`QueryConditionCSharpEmitterTests`（行 `string-literal-*`・`value-object-string-literal` と、LIKE・CONTAINS の行の前置文）・`Dsl/SqlServer`（単位 sqlserver-ansi の Unicode でない列と ASCII の外の文字のリテラルの比較・LIKE・文字列一致）。mutation 実証済み（持ち上げを戻すと総当たりの EF Core のリテラルの形だけが 42 件赤）

## VO × IN の持ち上げ

- VO × IN は、メソッド冒頭でリストを持ち上げる
- 持ち上げ変数は初期化式ごとに 1 つ。同じリストを VO クラスの違う列へ使うと `{p}Values_` の別名にする（同名の 2 回宣言は CS0128）
- 要素型が VO の内包型と違うときだけ `Select(e => Vo.Create(e))` を使う（メソッドグループは暗黙の数値変換が効かず CS0123）

## 型整合検査

- `QueryConditionTypeChecker` は整数リテラルの範囲も見る。ulong 超と、列の型（VO なら内包型）の範囲外は警告で飛ばす
  - 判定は `IntegerRange` の 1 本で、VO と素の列が共通。素の列の範囲外を通すと、C# は常に偽（CS0652）になる
  - 手書き LINQ の同形は検査しない（既知の割り切り）
- 整数の列と小数のリテラルは、素の列なら幅に依らず受理して数として比べ（C# が列を double へ拡大する）、整数を包む VO の列は警告で飛ばす（`Create` が整数しか受け取らず CS1503）
  - エミッタは小数のリテラルにサフィックスを付けない（long の列に `L` を付けると `1.5L` の字句エラー）
  - SQL Server の QuickER 版 Repository は、列の型に入らない値を値の型で束縛する（`src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」）。列の型で束縛すると値が切り捨てられて誤った行を返す
- GuidKey の VO 列（FK 列が親の GuidKey VO を共有する場合を含む）への文字列一致は、完全一致の LIKE と `=` 以外を同じく警告で飛ばす
  - `ValueObjectGuidKeyBase` は `IStringMatchValueObject` を持たず、そのまま生成すると生成ファイル全体が CS1929 になる
- DateTime と DateTimeOffset の混在は、コンパイルが通っても警告で飛ばす（型の検査の「コンパイルの通る形を断らない」の唯一の例外。違反の種類 `TimeZoneDependentOperand`・文面 `CodeGen_Query_ConditionTimeZoneDependentOperand`）
  - 対象：DateTimeOffset の列 × DateTime のパラメータ（型トークン・列で型付け）の比較と、その逆向き、IN のリストの要素の同じ組、値オブジェクトの列（内包型で見る）。判定は `MixesDateTimeAndOffset` の 1 か所で、比較・IN の型の判定より先に当てる。暗黙変換の表（`ImplicitConversions`）と `Comparable` は DateTime → DateTimeOffset を通さない
  - 理由：C# の暗黙変換が DateTime（Kind が Unspecified・Local）を実行する機械の時間帯の時差で DateTimeOffset にするので、同じクエリの答えが機械で変わる。docs は「簡易 DSL と名前付きクエリの制約」に、手書きの LINQ は検査しないことを既知の割り切りに書く
  - 重さは既存の型の違反と同じ Warning でそのクエリだけ飛ばす（そのクエリの中で完結する問題。Error にすると、こういうクエリを 1 本持つだけで生成全体が止まる）
  - 値オブジェクトで型付けしたパラメータは値オブジェクトの一致で判定するので対象にしない（違う値オブジェクトは既存の `OperandTypeMismatch`）
- ガード：`CodegenCaseTests` の行 `diag-query-type-check-rejects-*`（断る組み合わせ 1 行 1 入力：警告の種類とクエリ名・そのクエリのメソッドだけが無い・ほかのクエリは生成してコンパイルできる）・`CodegenCaseTests` の行 `compile-query-type-check-accepts-widening-forms`（int・long の列×小数リテラルを含む）・`DslConditionFuzzTests`（受理する形は警告 0 のコンパイルと実行、断るリテラルは警告で飛ばされること。整数の列×小数リテラルは次元表の形 `compare-*-literal-fractional`。DateTime と DateTimeOffset の混在のパラメータは DateTimeOffset の単位の断られる原子＝形 `compare-*-param-rejected`・`in-rejected`）・`Dsl/SqlServer`・`Dsl/PostgreSql`・`Dsl/Oracle`（同じ形を実 DB で）・`CodegenConfig/Cases`・`CodegenConfig/Cases`・`CodegenConfig/Cases` の行 `diag-query-type-check-rejects-bad-offset-datetime-param`・`diag-query-type-check-rejects-bad-datetime-offset-param`・`diag-query-type-check-rejects-bad-offset-column-typed-param`・`diag-query-type-check-rejects-bad-datetime-in-offset-list`・`diag-query-type-check-rejects-bad-vo-offset-datetime-param`・`diag-query-type-check-rejects-bad-vo-offset-in-datetime-list`。混在の 6 行（`diag-query-type-check-rejects-bad-offset-*`・`-bad-datetime-*`・`-bad-vo-offset-*`）は文面のキーまで照合する（判定を外すと既存の `OperandTypeMismatch` の文面で断られて赤）。mutation 実証済み

## 射影 DTO の型名

- 射影 DTO の型名は、生成コードの型名と衝突すると `QueryRuleKind.ReservedResultTypeName` で断る
  - 生成コードの型名とは、図から決まる名前（`GeneratedTypeNames.Collect`）・固定の生成物・ランタイム・単純名で使う外部の型（`GeneratedFixedTypeNames`）
- GUI と `set_query` は `Validate` に図のテーブルを渡す。省略すると図由来の衝突を見逃す
- 名簿の更新を強制するガードは `src/QuickER.CodeGen.CSharp/CLAUDE.md`「型名の名簿」を見る

## 生 SQL の埋め込みと静的検証

- 生 SQL の埋め込みは、改行を含むときだけ「行ごとの逐語リテラル＋元の改行文字をエスケープで書いた通常リテラル」の連結にする（`RenderSqlLiteral`）
  - 逐語リテラルに改行を生のまま書くと、描画後の `ReplaceLineEndings` が OS の改行や U+2028 などに書き換え、SQL の文字列リテラルの値が変わる
  - 1 行の SQL は逐語リテラル 1 つで、バイト不変
  - ガード：`QueryGenerationTests` の `Generate_RawSqlWithLineBreaks_KeepsExactValue`
- 生 SQL は生成前に静的検証する（レベル 1・方言非依存の `RawSqlAnalyzer`）
  - 文字列／コメント／`[..]`／`".."` 内と `@@` システム変数はパラメータ扱いしない 1 パス走査
  - **未宣言パラメータ＝警告＋該当クエリのみ生成スキップ**（実行時に必ず失敗するため。Guid 参照検証と同方針）
    - スキップするのは、この生成で実装を出す方言（`GenerateRepositories` のときの実効方言。偽なら無し）の SQL の未宣言だけ。ほかの方言の SQL は警告のみ
  - **未使用パラメータ／複文（`;` の後にコード）＝警告のみで生成継続**。GUI / CLI 双方に効く。ダイアログは SQL 入力欄近くにインライン表示し、未宣言は OK をブロックする
  - ガード：`CodegenCaseTests` の行 `code-query-raw-sql-undeclared-parameter-in-unselected-dialect-keeps-query` / `code-query-raw-sql-undeclared-parameter-without-repositories-keeps-contract` / `code-query-raw-sql-undeclared-parameter-in-unused-dialect-keeps-query`・`CodegenCaseTests` の行 `diag-query-raw-sql-undeclared-parameter-warns-and-skips`・`QueryCodegenDiagnosticsTests`・`CodegenConfig/Cases` の行 `code-query-raw-sql-undeclared-parameter-*`
- 生 SQL のバインダ（コレクション値の IN 展開・置換の境界）の規則は `src/QuickER.Runtime/CLAUDE.md` を見る

## パラメータ名の予約と this 修飾

- パラメータ名の予約は、`await` と、先頭を大文字にするとリモートのリクエストの record が持てないメンバー名になる 9 名（`QueryDefinitionRules.IsReservedParameterName`）
  - async の生成メソッドの中で `await` は識別子にならない。record はパラメータ名を PascalCase にしたメンバーを持ち、`ToString` などと同じ名前は CS8866 / CS0102 になる
  - リモートを生成しない構成でも予約する
  - 簡易 DSL の射影では、選択式を置く静的フィールドと同じ名前（`QueryDefinitionRules.ProjectionSelectorFieldName`。生成器のフィールド名もこの関数で作る）も断る。静的フィールドは `this.` で修飾できない
- **生成本体が呼ぶメンバー（`Query()`・`QueryBySqlAsync` などの生 SQL の API・同期のデコレータの `_inner`・リモートのクライアントの `InvokeAsync`）は `this.` で修飾する**
  - 外すと同名のパラメータがメンバーを隠し、予約名を増やすしかなくなる。`Query` と `QueryBySqlAsync` の予約はこの修飾で外してある
- 予約は「外すとコンパイルできない名前だけ」にする
- ガード：`QueryReservedParameterNameTests`（`QueryReservedParameterNameTests.ReservedName_IsActuallyUncompilable`＝予約から外すとコンパイルできない／`QueryReservedParameterNameTests.SelectorFieldName_IsActuallyUncompilable`＝選択式のフィールド名も同じ／`await` と選択式のフィールド名を保存前の規則がちょうど 1 件の違反で断る）・`QueryParameterNameSafetyTests`（record・object のメンバー名と生成本体が `this.` で呼ぶ名前と Roslyn の文脈キーワードの全数を、生 SQL・簡易 DSL の全戻り形と NULL 許容列への IN のリスト・値オブジェクトのあり／なし・リモート＋同期つきで生成器と保存前の規則の両方へ通し、断られる名前の集合がちょうど `await` と record のメンバーの 9 名〔先頭の大小の両方〕であることと、それ以外の名前が全部の形でコンパイルできることを見る）・`CodegenCaseTests` の行 `diag-query-reserved-parameter-name-*`（生成器の診断。選択式のフィールド名・生 SQL の単一戻りの `await` を含む）

## パラメータが型を借りる列

- 名前付きクエリのパラメータの `QueryParameter.SourceColumnId` は、クエリの表に限らず図のどの表の列も指せ、パラメータはその列の生成型（値オブジェクトが有効なら値オブジェクト・無効ならプリミティブ）で宣言される。射影フィールドの参照元列と並び順の列は、クエリの表の列に限る
- **借りられる列の範囲は `QueryParameterSources`（このフォルダ）の 1 か所が決める**。生成の前の検証（`CSharpGenerationModelBuilder.CollectValidQueries`＝図に無い列は警告 `CodeGen_Query_DanglingParameterColumn` でそのクエリだけ飛ばす）・型付け（`TryGetParameterSourceBinding`＝借りた列の束縛は表の列の束縛と同じ `BuildQueryColumnBinding` で作る）・マージ取込の生存の判定（`DiagramMergeReconciler.IsQueryResolvable`）・クエリ定義ダイアログ（`QueryItemViewModel` の型の表示と表の切り替えの掃除・`QueryDefinitionDialogViewModel` の切れた参照の検査＝→ `src/QuickER.CodeGen.UI/CLAUDE.md`「クエリ定義ダイアログのパラメータの参照元列」）が通す
  - 写しを置くと、1 か所だけクエリの表へ戻る退行を見逃す（マージ取込が借りたクエリを壊れたとして捨てる・生成が借りたクエリを飛ばすか `CodeGen_Query_ParameterColumnNotFound` の Error で止まる）
  - 借りた値オブジェクトと比べる列の値オブジェクトが違えば、型整合検査が `OperandTypeMismatch` の Warning でそのクエリだけ飛ばす（判定は値オブジェクトの一致）
- 値オブジェクトは列ごとに図全体から作る（`ResolveValueObject`）ので、Repository の無い表の列から借りても型は生成される。リモートの要求の record と OpenAPI の説明書は、パラメータの宣言型の正本（`QueryPayloadParameter`）を通すので借りた型をそのまま運ぶ
- ガード：`CodegenCaseTests` の行 `code-query-parameter-borrows-other-table-column-value-objects`・`code-query-parameter-borrows-other-table-column-primitives`（外部キーの親の主キー・関係の無い表の主キー・Repository の無い表の列から借りた引数の型と、簡易 DSL・リストの IN・省略できるパラメータ・生 SQL。診断は表の警告だけ）・`compile-query-parameter-borrows-other-table-column-remote-openapi`・`compile-query-parameter-borrows-other-table-column-efcore-inmemory`・`diag-query-type-check-rejects-bad-borrowed-vo-param`・`diag-query-dangling-references-warn-and-skip`（図に無い列）・`FormatMergeTests`（行 `merge-reconcile-cross-table-parameter-source-survives`・`merge-reconcile-lost-cross-table-parameter-source-breaks-query`）。mutation 実証済み（生成の照合をクエリの表へ戻す・型付けの引き当てをクエリの表の束縛へ戻す・マージ取込の照合をクエリの表へ戻す・判定がどの Id も通す、の各回で赤）

## 列の削除とクエリの参照

- 列を削除しても（列の追加の Undo で列が外れても）、名前付きクエリは書き換えない。削除した列を参照するクエリを名指しして知らせる
  - 消さない理由：きれいに消せるのは並び順だけ。パラメータを消すとメソッドの引数が変わって条件・生 SQL の `@名前` が宙に浮き、射影フィールドを消すと DTO の形が変わり、条件から列を外すと意味が変わる（AND の片側を消すと結果が広がる）。どれも利用者の契約を黙って変える。名前の変更の追従が「条件式で読める新名のときだけ書き換える」のと同じ考え方
  - 書き換えないので、削除を Undo すれば列が同じ Id・同じ名前で戻り、参照もそのまま生き返る
  - 切れた参照は、クエリ定義ダイアログが名指しして OK を止め（条件のエラーの文もクエリ名を出す）、生成は Id の参照でも条件の列名でも警告してそのクエリだけ飛ばす（条件は下の「条件の検証の失敗はそのクエリだけ飛ばす」）
- 判定の正本は `QueryColumnReferences`（このフォルダ）
  - `Find`：そのテーブルのクエリの、列を参照する箇所（パラメータ・並び順・射影フィールドは列の Id、条件は列名）と、ほかのテーブルのクエリのうちその列から型を借りるパラメータ（列の Id。→「パラメータが型を借りる列」）。ほかのテーブルのクエリの並び順・射影フィールド・条件は、同じ名前の列があっても数えない（クエリの表の列しか指さない）。条件は実装方式が簡易 DSL のときだけ数える（生 SQL・手動実装では条件を使わず、切れても検証も生成も止まらないので、数えると知らせすぎになる）
  - `FindForRemovedTables`：テーブルを外したとき、残るクエリ（外したテーブルのクエリは一緒に取り除くので数えない）のうち、外したテーブルの列から型を借りるパラメータ。一括削除では外す全部のテーブルを渡す（1 つずつ判定すると、一緒に消えるテーブルのクエリを名指しする）
  - `FindInCondition`：条件の中の列名の読み方（`QueryConditionParser.Parse` の列参照を `SchemaNames.AreSame` で照合。パラメータ・文字列リテラルの同じ綴りは数えない。パース不能は null）。**名前の変更の追従 `QueryConditionRenamer` も同じ関数を呼ぶ**（写しを作ると、追従が書き換える参照と削除で名指しする参照が食い違う）
  - `DescribeRemovedColumn`・`DescribeRemovedTable`：ツール（`remove_column`・`remove_entity`）の応答に足す英語の注意文。MCP の `DocumentErDiagramToolHost` と内蔵チャットの `ErDiagramDynamicTools` が同じ文を返す。型を借りたほかのテーブルのクエリは `QualifiedName`（「テーブル.クエリ」）で書き、そのテーブルのクエリだけの列の削除は名前だけで書く
- GUI の画面は `MainViewModel.OnEntityColumnsChangedForQueryReferences`（列のコレクションの購読）と `MainViewModel.NotifyQueriesBorrowingFromRemovedTables`（テーブルのクエリの退避 `EntityQueryRemoval.Remove` が呼ぶ）がステータスバーで名指しする（→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「列の削除とクエリの参照の通知」）
- ガード：`ToolScenarioTests`（行 `column-remove-referenced-by-queries-names-each-query`・`column-remove-condition-reference-is-case-insensitive`・`column-remove-not-referenced-keeps-previous-message`・`query-borrowed-column-remove-names-other-table-query-sqlite`・`query-borrowed-column-remove-names-own-and-other-table-queries-sqlite`・`query-borrowed-table-remove-names-other-table-query-sqlite`・`query-borrowed-table-remove-without-borrowing-adds-no-note-sqlite`。両ホスト）・`UndoOperationTests`（行 `column-remove-referenced-by-query-warns-and-undo-revives-references`・`column-add-undo-referenced-by-query-warns`・`column-remove-not-referenced-does-not-warn`・`column-query-references-table-removal-does-not-warn`・`query-borrowed-column-remove-warns-with-table-qualified-name`・`query-borrowed-table-remove-warns-and-undo-revives-references`・`query-borrowed-tables-removed-together-do-not-warn`・`query-borrowed-two-tables-removed-together-warn-in-one-message`・`query-borrowed-table-add-undo-warns`）・`QueryDefinitionDialogViewModelTests.Condition_ValidatesImmediately`（条件のエラーの文のクエリ名）・`QueryConditionRenamerTests`（追従の大小無視。共有の照合を大小を区別する形へ壊すと追従のテストも赤）・`DiagramEdit/Tools`・`DiagramEdit/UndoOps`。mutation 実証済み（条件の照合・大小無視・簡易 DSL の分岐・MCP 側の注意文だけ・GUI の購読・参照が無くても知らせる・ダイアログのクエリ名、の各回で赤）

## 使えなくなった Include の名指し

- 図の編集は名前付きクエリの Include を書き換えない。編集の前に使えて、後で使えなくなった Include を名指しする（列の削除の「列の削除とクエリの参照」と同じ考え方）。使えなくなる編集は、辿るリレーション・表の削除、列の削除による列ペアのクリア、種別を多対多へ変える編集、列ペアの変更、辿った先の表の主キーを 1 列でなくす編集
- 判定の正本は `QueryIncludeBreaks`（このフォルダ）。使えるかは `QueryIncludeRules.Resolve` だけを通す（写しを作らない）
  - `Capture`：図のクエリの、使える Include の鍵（クエリ・リレーション・端）と、名指しの名前（辿った先の表・DDL が付ける制約名）を控える。Include を持つクエリが無ければ図を読まない
  - `Find`：控えた集まりと変更の後の図を比べ、今もクエリが持つ Include で、前は使えて今は使えないものを返す。表と一緒に消えたクエリ・利用者が外した Include・前から使えなかった Include・使えるようになった Include は数えない
  - `Advance`：`Find` と変更の後の `Capture` を判定 1 回で返す（GUI が世代ごとに使う）。全部のクエリは `QueryIncludeRules.ResolveAll`（表とリレーションの辞書を 1 つだけ作る）で判定する。クエリごとに `Resolve` を呼ぶと辞書をクエリの数だけ作り直し、500 テーブル・Include を持つクエリ 500 本の図で 1 回の編集が 40 ms を超える
  - `Describe`：ツールの英語の注意文（クエリ・Include・理由）。`QualifiedName`：GUI のステータスバーの名指し（「テーブル.クエリ (辿った先の表)」）
- 入口は編集の種類を数えない。ツールは呼び出しの前後（`src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」）、GUI は履歴の世代が進むたび（`src/QuickER.Gui/ViewModels/CLAUDE.md`「使えなくなった Include の通知」）に比べる。入口ごとにつなぐと、Include を使えなくする編集（主キーの編集のようにリレーションに触らないものを含む）の 1 つだけが漏れる
- 壊すと：利用者に知らされないまま Include が切れ、クエリ定義ダイアログの OK が止まるか、生成の警告で初めて気づく。判定を写すと、ダイアログ・生成が使えないとする Include と名指しする Include が食い違う
- ガード：`ToolScenarioTests`（行 `query-include-break-*`。両ホスト）・`UndoOperationTests`（行 `query-include-*`）

## 条件の検証の失敗はそのクエリだけ飛ばす

- 簡易 DSL の条件が `QueryConditionParser.ParseAndValidate` に失敗したら、診断ごとに Warning（`CodeGen_Query_ConditionInvalid`。クエリ名とパーサの診断の文）を出し、そのクエリだけ飛ばす（`PlanQueryMethod` の `hasError`。射影の DTO の型名も返す）。ほかのクエリと生成全体は止めない
  - 対象はパーサの診断すべて（構文・未知の列とパラメータ・IN とリストの整合・NULL 非許容の列への IS NULL）。どれもそのクエリの中で完結する。線引きは型整合の違反（`QueryConditionTypeChecker`）・生 SQL の未宣言パラメータ・Id の参照の切れ（`CollectValidQueries`）と同じ「そのクエリの中だけで完結する問題はそのクエリだけ飛ばす」
  - Error のまま残すのは `QueryDefinitionRules` の違反（メソッド名・戻り形・パラメータ名・射影の型名）と型トークンの解決の失敗。ほかのクエリ・メンバーとの名前の重なりや出力の形に関わる
  - Error にすると、列 1 本の削除や列を NOT NULL にしただけで生成全体が止まる（CLI は終了コード 1 で何も書かず、GUI はエラーダイアログ）。診断の種類で Warning と Error を振り分ける一覧は作らない（パーサに診断を足すと黙って片側へ倒れる）
  - **`hasError` は必ず立てる**。立てずに続けると条件の無いメソッド（全件取得）が出て、壊れた条件が黙って広いデータを返す
- 影響：CLI の `generate` / `scaffold` は警告を標準エラーへ出して終了コード 0、GUI の生成ダイアログは書き出して完了の詳細に警告を並べる、MCP の `generate_csharp` は警告つきで成功する
- ガード：`CodegenCaseTests` の行 `diag-query-condition-invalid-warns-and-skips-only-that-query`（削除した列の名前・構文エラー・未宣言のパラメータ・条件の壊れた射影を名指しする Warning・メソッドが無い・対照のクエリと、飛ばした射影と同じ DTO 名の正当な射影はコンパイルできる）・`diag-query-null-check-on-non-nullable-column-warns-and-skips`（Warning がちょうど 1 件・飛ばしたメソッドが無い）・`diag-query-invalid-queries-are-errors`（規則の違反は Error のまま）。mutation 実証済み（Error に戻す・`hasError` を立てない＝全件取得のメソッドが出る・警告からクエリ名を外す・DTO の型名を返さない、の各回で赤）

## 省略できるパラメータ

- 簡易 DSL のパラメータの印 `QueryParameter.OmitWhen`（`QueryParameterOmission`：`Never`＝既定・`WhenNull`・`WhenNullOrEmpty`）は、引数が null（`WhenNullOrEmpty` は null か空文字列）のとき、条件の一番外側の AND の項のうちそのパラメータを使うものを外す。項が OR 群なら、そのパラメータを使う選択肢だけを外し、全部の選択肢が外れたら項ごと外す。全部の項が外れたら全件に並び順・ページングだけを掛ける。空のリストは外さない（`IN` は 0 行・`NOT IN` は全行）。利用者向けの規則は `docs/code-generation-queries.md`（.ja）の「省略できるパラメータ」
- **置ける場所の判定は `QueryConditionParser.ValidateOmittablePlacement` の 1 か所で、`ParseAndValidate` の中からダイアログ・`set_query`・生成が通す**。項（一番外側の AND を平らにしたもの。括弧で包んだ AND も平らに数える）は原子か OR 群で、選択肢（OR を平らにしたもの）の中身は問わない
  - NOT の下で印のパラメータを使うと `CodeGen_Query_OmittableParameterOutsideTopLevelAnd`（NOT が OR 群を包んでも同じ）
  - 印のパラメータを使う OR 群は、どの選択肢もちょうど 1 つのパラメータを使い、それが印のあるもの。印のあるパラメータを使わない選択肢（印の無いパラメータ・リテラルだけ）は `CodeGen_Query_OmittableOrAlternativeWithoutOmittable`（選択肢の最初の列を名指し）、2 つ以上のパラメータを使う選択肢は `CodeGen_Query_OmittableOrAlternativeMultipleParameters`（使うパラメータを並べる）
  - 理由：選択肢を外して意味が保てるのは、外す選択肢と残る選択肢の OR だけ。NOT の下で外すと向きが変わり、印の無い選択肢と並べると「値が無いときは常に真の選択肢」と読めない。2 つのパラメータを使う選択肢は、片方だけ値があるときの答えが決まらない。入口ごとに判定を写すと、保存できて生成で飛ぶ形ができる
  - 重さは「条件の検証の失敗はそのクエリだけ飛ばす」と同じ（ダイアログと `set_query` は保存の前に断り、生成は Warning でそのクエリだけ飛ばす）
- 保存の前に断る規則は `QueryDefinitionRules` の `OmissionRequiresDsl`（生 SQL・手動実装の印）と `EmptyOmissionOnList`（リストの `WhenNullOrEmpty`）。生成では Error（ほかの規則の違反と同じ）。`set_query` は生 SQL・手動実装の印を断り、クエリ定義ダイアログは生 SQL・手動実装では印の欄を表示せず書き出さない（→ `src/QuickER.CodeGen.UI/CLAUDE.md`「クエリ定義ダイアログの欄の表示と書き出し」）
  - 文字列でない型の `WhenNullOrEmpty` は、方言を知らない `QueryDefinitionRules.Validate` では分からない（C# の型は方言の型マッパーで決まる）。**判定は `QueryDefinitionRules.IsEmptyOmissionUnusable` の 1 か所で、型を引ける 3 つの面が自分で通す**：生成は Warning（`CodeGen_Query_EmptyOmissionRequiresString`）でそのクエリだけ飛ばし、クエリ定義ダイアログと `set_query` は知らせるだけで保存を止めない（使えない型と同じ流儀）。写すと、保存のときに知らせず生成で初めて飛ぶ形ができる
    - 型を引けないもの（使えない型トークン・空欄・知らない方言・図に無い列）は判定しない。使えない型はその知らせだけを出す
    - ガード：`CodegenCaseTests`（行 `diag-query-optional-empty-on-non-string-column-warns-and-skips`）・`QueryDefinitionDialogViewModelTests.TypeProblem_IsReportedWithoutBlockingOk`・`QueryDefinitionDialogViewTests.TypeProblem_IsShownUnderField`（同じ行の表 `QueryDialogTypeProblemRows` の、省略の印の行）・`ToolScenarioTests`（行 `query-set-empty-omission-on-non-string-warns-sqlserver` など 5 方言。両ホスト）。mutation 実証済み
- 生成の形（`QueryConditionCSharpEmitter` の `SplitTopLevelTerms`）：印の無い項を `var query = this.Query()` の `Where` へ、印のある項をパラメータごとに最初に出てきた順の 1 つの `if (p is {パターン} pValue) { query = query.Where(...); }` へ置き、Include・並び順・ページング・終端はその後ろにつなぐ。パターンは null が `{ }`、「空」の印の文字列が `{ Length: > 0 }`、文字列の値オブジェクトが `{ Value.Length: > 0 }`
  - ラムダはパターンの変数（null でない型の局所変数）を捕まえる。捕まえる値の形が印の無いクエリと同じなので、QuickER 版の翻訳器・EF Core のパラメータ化・SQLite の整数と decimal の書き換えが今の経路のまま通る
  - 2 つ以上の印のあるパラメータを選択肢に持つ OR 群は、`Expression<Func<T, bool>>? anyOf = null;` を置き、選択肢ごとにそのパラメータの `if` の中で `anyOf = anyOf.OrAlternative(x => ...)` と溜め、`if (anyOf is not null) { query = query.Where(anyOf); }` で足す。どの選択肢も同じ 1 つのパラメータを使う OR 群は、そのパラメータの `if` の 1 つの `Where`（OR で結んだもの）へ入る。変数は `anyOf`・`anyOf2` と数え、引数名とぶつかると `_` を後置する
  - 拡張メソッド `QueryPredicates.OrAlternative`（`_05_QueryPipeline.scriban`）は図の中身に依らずオプションだけで出す（`QueryStringMatchGuard` と同じ `render_contract && emit_shared_infra`）。拡張メソッドとして呼ぶのは、メンバーアクセスが単純名の探索を通らず、同じ名前の引数（`QueryPredicates`）が静的クラスを隠さないため（`this.` 修飾と同じ考え方で予約を増やさない）。名前を `Or` にしないのは、利用者のグローバルの using の同じ形の拡張メソッド（LinqKit の `PredicateBuilder.Or` など）と曖昧になる（CS0121）ため。2 つ目の選択肢のラムダの引数を 1 つ目の引数へ付け直して `OrElse` で結ぶ。付け直さないと、引数を見分けずに列として読む QuickER 版の翻訳器は通るが、式木をコンパイルするインメモリと EF Core が引数の未定義で断る
  - 値オブジェクトのリストの持ち上げ（`ListPreludeLines`）は `if` の中に置く。外へ出すと null のリストで例外になる
  - 印のあるパラメータが 1 つも無いクエリの出力は変えない
  - 生成メソッドの引数は `T?`（値型にも `?`）。リモートのサーバーの要求の record は印のあるパラメータを後ろへ `= null` で並べ、`Required(...)` で包まない。省いた JSON のプロパティは null と読み、OpenAPI の説明書は必須にしない
- 図ファイルは `Never` のキーを書かない（`WhenWritingDefault`）。Version 1 のまま（→ `src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）
- ガード：`CodegenCaseTests` の行 `text-query-optional-*`（本体の形・Include の位置・局所変数の名前・印の無いクエリの不変）・`compile-query-optional-parameters*`（値オブジェクト・マルチターゲットと同期・リモートと OpenAPI。警告 0）・`code-query-optional-remote-server-does-not-require`・`exec-query-optional-sqlite-answers`・`exec-query-optional-or-group-answers`（SQLite の QuickER 版とインメモリ）・`exec-query-optional-openapi-nullable`・`diag-query-optional-outside-top-level-and-warns-and-skips`・`diag-query-optional-or-alternative-without-omittable-warns-and-skips`・`diag-query-optional-or-alternative-multiple-parameters-warns-and-skips`・`diag-query-optional-on-sql-and-manual-is-error`・`diag-query-optional-empty-on-non-string-column-warns-and-skips`・`QueryConditionParserTests.Validate_OmittableParameterPlacement`・`ToolScenarioTests`（行 `query-set-parameter-omit-when-saves-sqlite`・`query-list-shows-omit-when-sqlite`・`query-set-parameter-unknown-omit-when-fails-sqlite`・`query-set-omittable-or-group-saves-sqlite`・`query-set-omittable-or-mixed-alternative-fails-sqlite`・`query-set-omittable-or-alternative-multiple-parameters-fails-sqlite`。両ホスト）・`QueryItemViewModelTests.OmitWhen_RoundTripPreviewAndPlacement`・`QueryParameterNameSafetyTests`（OR 群のクエリと引数名 `QueryPredicates`・`anyOf`・`Expression`・`Func`）・`DocumentFormatTests`（行 `roundtrip-query-parameter-omission-preserved-and-never-omitted`・`load-json-without-omit-when-yields-never`・`tryload-unknown-omit-when-name-rejected-as-invalid-json`）・`DslConditionFuzzTests`（省略の水準＝別の乱数の列で印と値を決め、網羅の表 `DslFuzzOmission.Table` の組を網羅の単位で必須にする。作らない形の宣言 omission-outside-top-level-and・empty-omission-on-list-or-non-string は `DslFuzzNotGenerated`）・`BackendParityRuntimeTests`（シナリオ `named-query-optional-null-omits-terms`・`named-query-optional-empty-values`・`named-query-optional-omitted-arguments`・`named-query-optional-or-group`・`named-query-optional-or-group-omitted-arguments`）・`CodegenConfig/Cases`。mutation 実証済み（NOT の判定・印の無い選択肢の判定・2 つのパラメータの選択肢の判定を外す・OR 群の選択肢を AND で結ぶ・`OrAlternative` が左を捨てる・選択肢の引数を付け直さない・anyOf の名前を数えない・値の変数の名前を引数とぶつからないように取らない・印のある項を印の無い Where へ入れる・リストの持ち上げを if の外へ出す・「空」を null だけにする・空のリストも外す・サーバーで `Required` で包む・値型に `?` を付けない・`WhenWritingDefault` を外す・`set_query` とダイアログが印を写さない・オラクルの外す規則を外す、の各回で赤）

## null を許すパラメータ（生 SQL・手動実装）

- `QueryParameter.AllowNull` は、生 SQL・手動実装のスカラーのパラメータが null を受ける印。条件を外すかは利用者の SQL・手書きの実装が決める（例 `(@memo IS NULL OR memo = @memo)`）。簡易 DSL で null を受けて条件を外すのは `OmitWhen` の役目なので、印は簡易 DSL に置けない
- 保存の前に断る規則は `QueryDefinitionRules` の `AllowNullRequiresSqlOrManual`（簡易 DSL の印）と `AllowNullOnList`（リストのパラメータ。IN へ展開するリストが null かを生 SQL で判定できない）。生成では Error。`set_query`（引数 `allow_null`）は同じ規則で断り、クエリ定義ダイアログは簡易 DSL では印の欄を表示せず書き出さない（→ `src/QuickER.CodeGen.UI/CLAUDE.md`「クエリ定義ダイアログの欄の表示と書き出し」）
- 生成の形は省略できるパラメータと 1 か所で共有する（`CSharpGenerationModelBuilder.Queries` の `acceptsNull`＝省略の印か null を許す印）：生成メソッドの引数は `T?`（値型にも `?`）、リモートのサーバーの要求の record は後ろへ `= null` で並べて `Required(...)` で包まず、省いた JSON のプロパティは null と読み、OpenAPI の説明書は必須にしない
- 図ファイルは偽のキーを書かない（`WhenWritingDefault`）。Version 1 のまま（→ `src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）
- ガード：`CodegenCaseTests` の行 `text-query-allow-null-contract-type`・`compile-query-allow-null-value-objects`・`compile-query-allow-null-remote-openapi`・`compile-query-allow-null-remote-openapi-value-objects`・`code-query-allow-null-remote-server-does-not-require`・`exec-query-allow-null-openapi-nullable`・`diag-query-allow-null-on-dsl-is-error`・`diag-query-allow-null-on-list-is-error`・`table:NamedQueryRawSql`（行 `raw-sql-allow-null-integer`・`raw-sql-allow-null-string`・`raw-sql-allow-null-value-object`・`raw-sql-allow-null-binary`。QuickER 版の SQL Server・SQLite と EF Core 版の SQLite）・`ToolScenarioTests`（行 `query-set-parameter-allow-null-saves-sqlite`・`query-list-shows-allow-null-sqlite`・`query-set-allow-null-on-dsl-fails-sqlite`・`query-set-allow-null-on-list-fails-sqlite`。両ホスト）・`QueryToolGenerationRuleTests.Violation_IsRejectedByGeneratorAndSetQuery`・`DocumentFormatTests`（行 `roundtrip-query-parameter-allow-null-preserved-and-false-omitted`・`load-json-without-allow-null-yields-false`）・`QueryItemViewModelTests.Fields_ShownAndWrittenOnlyWhenUsable`

## 一緒に取るナビゲーション（Include）

- 名前付きクエリの `Includes`（リレーションの Id と端＝親参照か子の一覧）は、その表から直接たどれるナビゲーション（深さ 1）を結果の行と一緒に読む。使えるのはエンティティを返す `list`・`single` で簡易 DSL の実装のクエリだけ（生 SQL は、SQL Server の Include が QuickER の組み立てる 1 本の SQL なので組み合わせられない）
- **判定の正本は `QueryIncludeRules`（このフォルダ）の 1 つで、生成器・クエリ定義ダイアログ（`QueryItemViewModel`）・MCP の `set_query`（`QueryToolCore`）が同じ関数を通す**。違反は 6 種（使えない形・図に無いリレーション・その端にナビゲーションが無い〔多対多・複合キー・列を解決できない〕・クエリの表が相手の端にいないので辿れない・辿った先の表の主キーが 1 列でない・同じ指定の 2 回目）。ナビゲーションの有無は生成器のナビゲーション名の解決と同じ `NavigableRelationship.Classify` で決める（写しを作ると、ダイアログで選べるのに生成で外れる組ができる）
  - 辿った先の表（子の端なら子の表、親の端なら親の表）の主キーが 1 列でない Include は違反 `RelatedKeyNotSingle`（判定は Repository を作る表の判定 `RepositoryEntity.HasSinglePrimaryKey` と共有）。QuickER 版 Repository とインメモリの Include の読み込みは辿った先の行を主キー 1 列で引く（`EntitySaveMetadata`）ので、通すと生成の診断なしに実行時に必ず例外になる。EF Core は複合主キーの表を読めるが、Include はどの実装先でも同じ答えを返す約束なので断る
  - ダイアログは候補（`Candidates`＝主キーが 1 列の表へのものだけ）を選ばせ、`set_query` は指定をナビゲーションの一覧（`Navigations`＝主キーの形を問わない）から引いてから `Resolve` の違反で名指しする（候補から引くと「リレーションが無い」に化ける）
  - 自己参照は 1 本のリレーションが子と親の 2 つの候補を持つ。ダイアログは 2 つの選択肢を別々に選ばせ（ガード：`QueryDefinitionDialogViewModelTests.IncludeOptions_ListNavigableCandidatesOnly`・`QueryDefinitionDialogViewModelTests.Includes_SelfReference_SelectsEachEndSeparately`）、`set_query` は引数 `end` で選ぶ（→ `src/QuickER.Mcp/CLAUDE.md`「set_query」）
  - ダイアログは候補に当たらない保存済みの Include を選択済みの欠けた選択肢に残して OK を止め、その表示名を `Resolve` の違反の種類で書き分ける（`QueryItemViewModel.DescribeMissing`。図にあるリレーションを「図に無い」と書くと、利用者がなぜ OK できないか分からない）
  - 生成器は違反を Warning（`CodeGen_Query_Include*`。クエリ名と、制約名を添えたリレーション）でその Include だけ外し、クエリは生成する（使えない形はクエリにつき 1 件で全部外す）。Error にしないのは「条件の検証の失敗はそのクエリだけ飛ばす」と同じ理由（リレーション 1 本の削除で生成全体を止めない）。ダイアログと `set_query` は保存の前に断る
  - 本体は `this.Query()` の直後に `.Include(x => x.Nav)` を指定順に置く（`BuildDslImplMember`）。名前は生成したナビゲーション名（`_navigationNames`。親参照は子の表の、子の一覧は親の表の名前）
  - リモートは Include のあるクエリだけ、クライアントとサーバーが `RemoteJson.WithParentReferences` を渡す（→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「Include の応答は読んだ親だけを運ぶ」）
- 名前付きクエリの印 `IncludeGraph`（集約をまとめて読む）は、Include と同じ `QueryIncludeRules.Resolve` が判定する（`QueryIncludeResolution.IncludeGraph`・`IncludeGraphRefused`。使える形は Include と同じ `SupportsIncludes`）
  - 生成は本体の `this.Query()` の直後に `.IncludeGraph()` を置き、その後ろに Include を並べる（`PlanQueryIncludes`）。同じナビゲーションの節はランタイムの `MergeInclude` が合流するので、閉包が読む子を Include に重ねても二重に読まない
  - 使えない形は Warning `CodeGen_Query_IncludeGraphUnsupportedShape` で印だけを外し、クエリは生成する。ダイアログは印を Include のカードに置いて同じ表示の印（`IsIncludeEditable`）で書き出し、`set_query` は `IncludeGraphUnsupportedShape` で断る
  - 印の無いクエリの生成物は変えない。リモートの親参照の設定（`WithParentReferences`）は Include の対象が 1 つ以上あるとき（`HasIncludes`）だけで、印だけのクエリは親を読まないので渡さない
  - ガード：`CodegenCaseTests`（`CodegenCases.QueryIncludeGraph.cs` の行 12 本）・`BackendParityRuntimeTests`（シナリオ `named-query-include-graph-single`・`named-query-include-graph-list-merges-includes`・`named-query-include-graph-single-with-parent`・`named-query-include-graph-excluded-blob-of-child`）・`QueryItemViewModelTests`・`QueryDefinitionDialogViewTests`・`ToolScenarioTests`（行 `query-set-include-graph-with-includes-saves-sqlite`・`query-set-include-graph-false-is-not-stored-sqlite`・`query-set-include-graph-count-dsl-unsupported-shape-fails-sqlite`・`query-list-shows-include-graph-sqlite`）・`QueryToolFormatterTests`（行 `formatter-listing-include-graph-english`）。mutation 実証済み（生成の印・合流・EF Core の木の外の戻し・除外列の取り除き・書き出しのゲート・読み込み・保存・形の拒否・一覧の行の各回で赤）
- マージ取込は、見つけ直したリレーションの Id を現在図の Id へ寄せる（`DiagramMergeReconciler.MapRelationshipIds`・`DiagramMergeResult.RelationshipIdMap`）。署名は親と子の表の Id（表の Id の対応の後）と列ペアの集合で、種類は比べない。多対多と列ペアの空は候補にしない。同じ署名がどちらの側にもちょうど 1 本のときだけ寄せる。C# リバースのメタデータは Id の対応で付け直す（`ReverseMergePostProcessor.Apply`）。寄せないと、取り込み直すたびに Include が切れた参照になって警告で外れる
- 図ファイルは Version 1 のまま（→ `src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」）
- 1 対 1 の子の Include の実行時の答えは、実装先どうしの一致のシナリオが 5 実装先で持つ：別の表への 1 対 1（子の型が親と別）は `one-to-one-include-profile-single-list-parent-and-graph`（`customers` → `customer_profiles`）、自己参照の 1 対 1 は `self-reference-include-children-and-one-to-one`（`employees` の後継）（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「決まった形のシナリオ」）
- 持ち越し（きっかけ待ち）
  - クエリ定義ダイアログの Include の欄の見た目は手で確かめていない（ViewModel の Fact だけ）
- ガード：`CodegenCaseTests` の行 `diag-query-include-unsupported-shape`・`diag-query-include-unknown-relationship`・`diag-query-include-not-navigable`・`diag-query-include-end-mismatch`・`diag-query-include-duplicate`・`diag-query-include-related-key-not-single`（警告の完全一致・違反したクエリの 3 実装先の本体に Include が無い・使える Include は残る・コンパイル）・`code-query-include-shapes-across-implementations`・`compile-query-include-*`（値オブジェクト・パッケージ参照・層別・マルチターゲット・リモートと OpenAPI）・`code-query-include-remote-passes-parent-reference-options`・`ToolScenarioTests`（行 `query-set-includes-self-reference-is-child-collection-saves-sqlite`・`query-set-includes-chooses-relationship-by-constraint-name-sqlite`・`query-set-includes-ambiguous-without-constraint-name-fails-sqlite`・`query-set-includes-unknown-constraint-name-fails-sqlite`・`query-set-includes-unrelated-table-fails-sqlite`・`query-set-includes-table-not-found-fails-sqlite`・`query-set-includes-duplicate-fails-sqlite`・`query-set-includes-related-key-not-single-fails-sqlite`・`query-list-shows-includes-sqlite`。両ホスト）・`QueryDefinitionDialogViewModelTests.IncludeOptions_ListNavigableCandidatesOnly`・`QueryDefinitionDialogViewModelTests.MissingInclude_BlocksOk_UntilUnchecked`・`FormatMergeTests`（行 `merge-reconcile-same-relationship-adopts-current-id`・`merge-reconcile-different-column-pairs-keep-imported-id`・`merge-reconcile-two-current-same-relationships-keep-imported-id`・`merge-reconcile-pairless-relationship-does-not-take-many-to-many-id`）・`CodegenConfig/Cases`・`FormatRoundTrip/Merge`。mutation 実証済み（違反の種類を 1 つずつ通す・本体に Include を出さない・クライアントかサーバーだけ設定を戻す、の各回で赤）

## 検証

- 文字列一致（Contains / StartsWith / EndsWith）の null 引数は、全バックエンドで `ArgumentNullException`（`SqlQuery.Where` の共有ガードで fail-fast に統一）
- 一意性チェックの自分自身除外は、主キーが null を取り得る型のときだけ条件付きで生成する（防御の二重化。非 NULL 値型 PK の図の生成物はバイト不変）
