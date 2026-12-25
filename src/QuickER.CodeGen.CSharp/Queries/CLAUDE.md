# QuickER.CodeGen.CSharp / Queries

名前付きクエリ（`ErDiagram.Queries`）から Repository メソッドを生成する側の規則（定義・簡易 DSL のパーサとエミッタ・型整合検査・生 SQL の静的検証・パラメータ名・実装の出し分け）。
式木を SQL へ翻訳する実行時の側（`SqlExpressionTranslator` の NULL 補償・畳み込み・LIKE の束縛・日付部品・ナビゲーションの拒否・生 SQL のバインダ）は `src/QuickER.Runtime/CLAUDE.md` を見る。
利用者向けの NULL 補償の表と簡易 DSL の制約は `docs/code-generation-queries.md`（.ja）の「クエリ（式木 → SQL 変換）」節。
C# リテラルのエスケープの規則（`GeneratedLiteralText`）は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「文字列リテラルへ書く規則の正本」を見る。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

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

## 読む順（作業 → 読むファイル）

- 簡易 DSL の条件（パーサ・エミッタ・型整合検査・リテラル）・生 SQL の検証・パラメータ（予約の名前・型の借用・省略・null）を直す：`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md` → 式を SQL へ翻訳する実行時の側は `src/QuickER.Runtime/CLAUDE.expressions.md`、生 SQL の束縛は `src/QuickER.Runtime/CLAUDE.binary-columns.md`、文字列リテラルの書き方は `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`
- Include・列や表の削除で切れる参照・Repository の無い表のクエリ・射影 DTO の型名を直す：`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.references.md` → 図の編集の側の通知は `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`、列の改名の追従は `src/QuickER.Extensibility/CLAUDE.md`「列リネームのクエリ条件追従」、Include の応答は `src/QuickER.Runtime.AspNetCore/CLAUDE.transfer.md`「Include の応答は読んだ親だけを運ぶ」
- クエリ定義ダイアログを直す：`src/QuickER.CodeGen.UI/CLAUDE.md` → 判定の正本（`QueryDefinitionRules`・`QueryIncludeRules`・`QueryParameterSources`）は上の 2 つの詳細
- `set_query` を直す：`src/QuickER.Mcp/CLAUDE.md`「set_query」 → 判定の正本は上の 2 つの詳細

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### Repository の無い表のクエリ
- **Repository を作らない表（主キーが 1 列でない）の名前付きクエリは、表の警告の直後にクエリごとの警告で名指しする（契約を生成しない構成では表の警告と同じく出さない）**：外すとクエリが黙って消え、利用者には表の警告しか見えない。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.references.md`「Repository の無い表のクエリ」

### NULL 許容列の文字列一致
- **簡易 DSL は単一の C# ラムダへエミットし、NULL 許容列の文字列一致は「列が NULL でない」を AND する**：インメモリが NULL 行で `NullReferenceException` になり実装先が割れる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「NULL 許容列の文字列一致」

### NOT の押し下げ
- **NOT は原子まで押し下げる（ド・モルガン・NULL 許容列の順序比較の否定に `== null ||`）**：`NOT (UNKNOWN)` で NULL 行が落ちる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「NOT の押し下げ」

### 文字列のリテラルの持ち上げ
- **float の列の数値のリテラルは、文字列のリテラルと同じく局所変数へ持ち上げる（double の列は定数のまま）**：定数のままだと PostgreSQL の EF Core 版が倍精度の数として書いて列を倍精度へ広げ、`f = 0.1` が `0.1f` の行に当たらない。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「文字列のリテラルの持ち上げ」

### VO × IN の持ち上げ
- **値オブジェクトの IN のリストはメソッドの冒頭で持ち上げ、変数は初期化式ごとに 1 つにする。要素の型が内包型と違うときだけ `Select(e => Vo.Create(e))` を使う**：同じ名前を 2 回宣言すると CS0128、違う型をメソッドグループで渡すと CS0123 でコンパイルできない。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「VO × IN の持ち上げ」

### 型整合検査
- **型整合検査は整数リテラルの範囲も見る・GuidKey VO への文字列一致は警告で飛ばす・整数の列と小数のリテラルは素の列なら数として比べ VO の列は飛ばす**：→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「型整合検査」
- **DateTime と DateTimeOffset の混在は、コンパイルが通っても型整合検査が Warning でそのクエリだけ飛ばす（判定は `QueryConditionTypeChecker.MixesDateTimeAndOffset` の 1 か所・暗黙変換の表に DateTime → DateTimeOffset を載せない）**：通すと C# の暗黙変換が DateTime を実行する機械の時間帯で DateTimeOffset にし、同じクエリの答えが機械で変わる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「型整合検査」

### 射影 DTO の型名
- **射影 DTO の型名は、生成コードの型名（図から決まる名前と固定の名前）と衝突すれば断り、GUI と `set_query` は `Validate` に図のテーブルを渡す**：渡さないと、図から決まる名前との衝突を見逃す。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.references.md`「射影 DTO の型名」

### 生 SQL の埋め込みと静的検証
- **生 SQL は改行を含むときだけ行ごとの逐語リテラル＋エスケープの連結で埋め込み、生成前に静的検証する（未宣言＝該当クエリのみスキップ）**：→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「生 SQL の埋め込みと静的検証」

### パラメータ名の予約と this 修飾
- **パラメータ名の予約は「外すとコンパイルできない名前だけ」、生成本体が呼ぶメンバーは `this.` で修飾する**：予約が増え続けるか、同名パラメータがメンバーを隠す。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「パラメータ名の予約と this 修飾」

### パラメータが型を借りる列
- **名前付きクエリのパラメータは図のどの表の列からも型を借りられ、借りられる範囲は `QueryParameterSources` の 1 か所が決める（生成の検証と型付け・マージ取込・クエリ定義ダイアログが通す。射影フィールドと並び順はクエリの表の列だけ）**：写すと 1 か所だけクエリの表へ戻り、マージ取込が借りたクエリを壊れたとして捨てるか、生成が借りたクエリを飛ばす。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「パラメータが型を借りる列」

### 列の削除とクエリの参照
- **列・表の削除は名前付きクエリを書き換えず、削除した列を参照するクエリと、削除した列・表から型を借りるほかの表のクエリを名指しする。判定は `QueryColumnReferences` だけで、条件の列名の読み方は名前の変更の追従と共有する**：消すと契約や条件の意味が黙って変わり、知らせないと切れた参照がダイアログ・生成で初めて見つかる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.references.md`「列の削除とクエリの参照」

### 使えなくなった Include の名指し
- **図の編集は名前付きクエリの Include を書き換えず、編集の前は使えて後で使えなくなった Include を名指しする。判定は `QueryIncludeBreaks` だけで（使えるかは `QueryIncludeRules.Resolve`）、ツールは呼び出しの前後、GUI は履歴の世代が進むたびに比べる**：入口ごとにつなぐと主キーの編集のようにリレーションに触らない編集が漏れ、利用者はクエリ定義ダイアログや生成の警告で初めて切れた Include に気づく。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.references.md`「使えなくなった Include の名指し」

### 条件の検証の失敗はそのクエリだけ飛ばす
- **簡易 DSL の条件の検証に失敗したクエリは Warning でそのクエリだけ飛ばす（Error にしない・`hasError` は必ず立てる）**：Error だと列 1 本の削除で生成全体が止まり、飛ばさずに続けると壊れた条件が全件取得のメソッドになる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「条件の検証の失敗はそのクエリだけ飛ばす」

### 省略できるパラメータ
- **省略できるパラメータ（`QueryParameter.OmitWhen`）は一番外側の AND の項か、項になっている OR 群の選択肢（どれも印のあるパラメータちょうど 1 つを使う）にだけ置け、判定は `QueryConditionParser.ValidateOmittablePlacement` の 1 か所で、ダイアログ・`set_query`・生成が通す**：NOT の下や印の無い選択肢と並べて外すと条件の意味が変わり（`a OR b` の `b` を外すと `a` だけになる）、入口ごとに判定を写すと保存できて生成で飛ぶ形ができる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「省略できるパラメータ」
- **生成は印のあるパラメータの項をパラメータごとの `if` で足し、値オブジェクトのリストの持ち上げを `if` の中に置き、印のあるパラメータが無いクエリの出力を変えない**：持ち上げを外へ出すと null のリストで例外になり、印を使わない利用者の生成物が変わる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「省略できるパラメータ」
- **「null・空なら外す」を型で使えるかの判定は `QueryDefinitionRules.IsEmptyOmissionUnusable` だけで、生成は警告でそのクエリだけ飛ばし、クエリ定義ダイアログと `set_query` は知らせて保存する**：写すと、保存のときに知らせず生成で初めて飛ぶ形ができる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「省略できるパラメータ」

### null を許すパラメータ（生 SQL・手動実装）
- **null を許す印（`QueryParameter.AllowNull`）は生 SQL・手動実装のスカラーのパラメータにだけ置け（判定は `QueryDefinitionRules` の 1 か所）、引数とリモートの要求の形は省略できるパラメータと同じ判定（`acceptsNull`）で作る**：簡易 DSL では `OmitWhen` と役目が重なり、リストは生 SQL が null を判定できず、形を写すとサーバーが省いたプロパティを 400 で断る。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「null を許すパラメータ（生 SQL・手動実装）」

### 一緒に取るナビゲーション（Include）
- **名前付きクエリの Include は判定の正本 `QueryIncludeRules` 1 つを生成器・クエリ定義ダイアログ・`set_query` が通し（集約をまとめて読む印 `IncludeGraph` も同じ）、生成は使えない Include（辿った先の表の主キーが 1 列でないものを含む）だけを警告で外す。マージ取込は見つけ直したリレーションの Id を保つ**：写しを作るとダイアログで選べるのに生成で外れる組ができ、Error にするとリレーション 1 本の削除で生成全体が止まり、主キーが 1 列でない表を通すと QuickER 版とインメモリが実行時に必ず投げ、Id を保たないと取り込み直すたびに Include が切れた参照になる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.references.md`「一緒に取るナビゲーション（Include）」

### 検証
- **文字列一致の null の引数は全部の実装先で `ArgumentNullException` にし、一意性チェックの自分自身の除外は、主キーが null を取り得る型のときだけ条件付きで生成する**：除外を条件付きにするのは防御の二重化で、NULL を持たない値型の主キーの図の生成物は変えない。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.conditions.md`「検証」
