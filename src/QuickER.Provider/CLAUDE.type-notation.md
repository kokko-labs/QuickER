# QuickER.Provider の詳細：型表記

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 型表記の比較は取込の表記へ寄せる

- DB は宣言の綴りをそのまま覚えない（型の選択肢の `numeric(18,0)`〔SQL Server・PostgreSQL〕・素の `timestamp`〔PostgreSQL〕・`TIMESTAMP`〔Oracle〕・`TryFormat` の `decimal(p)`〔MySQL〕）。図・型の選択肢・`TryFormat` の綴りと取込の綴りを素で比べると、同期しても消えない ALTER COLUMN が出続ける。
- 方言ごとの `{SqlServer,PostgreSql,MySql,Oracle}TypeNotation.Normalize` が「その表記で宣言した列を取り込むと返る表記」の単一の正本。
  - 取込もこの関数を通す（取込の出力は不動点）。
  - 型の選択肢と `TryFormat` の綴りは変えない（UI と変換結果の表記を変えない）。SQLite は宣言を verbatim に返すので恒等。
- 差分（`SchemaDiffService`）と同期計画（外部キー両端の型照合＝`PlanFacts.HasPostSyncTypeMismatch`）は `SyncDialectCapabilities.AreSameType`（`NormalizeTypeNotation` を両側へ通して `DbTypeText.AreEquivalent`）で比べる。
  - 差分・同期計画から `DbTypeText.AreEquivalent` を直接呼ばない。素の比較だと消えない ALTER COLUMN が戻り、外部キーでは綴りだけ違う同じ型を「食い違う」と判定して外し直しを止める。
- 型名の別名は方言ごとの `*TypeNotation.TypeNameAliases` の 1 つだけに置き、正規化・型カタログ・型マッパー・同期スクリプトの照合順序の判定が同じ表（`ResolveAlias`）を引く。
  - 写すと 1 か所だけが別名を知らず、同期しても消えない差分・代替の `string`・列の変更で消える照合順序のどれかが出る。
- 表記を型名・引数・括弧の後ろの語へ分けるのと空白のそろえは、方言横断の `TypeNotationParts` だけが持つ。分けられない表記（区切り識別子・閉じない引用符・全角の数字）は前後の空白を落とすだけにする。
  - 別名と規則の意味は持たせない（方言の側が持つ）。
- 別名を足すときは閉包のテストで実 DB へ流す（閉包は別名の表の全部を自動で流す）。DB が断る綴りは表に載せない。
- 方言ごとの規則は各方言の CLAUDE.md「型表記」。
- 固定は 4 方言の `*TypeNotationIntegrationTests`（共有の `TypeNotationClosure`＝選択肢・`TryFormat` の代表出力・指摘で食い違った綴りで同期→再取込→「正規化した図の表記＝取込の表記」→AlterColumn 0）と各 `*TypeNotationTests`、同期計画の期待の行 `diff-type-normalized-per-dialect-*`・`diff-type-different-after-normalization-is-alter-column-*`・`plan-type-mismatch-equivalent-notation-uses-dialect-normalization`。mutation 実証済み。
- ガード：`{SqlServer,PostgreSql,MySql,Oracle}TypeNotationIntegrationTests`・`Dialect/Types`（正規化と同じ型の判定の行）。

### SqlTypeText の安全パターン

- 型は識別子でも文字列リテラルでもなく素通しで補間するしかない。`SqlTypeText.IsSafe`／`Validate(ErDiagram)`／`Validate(SyncPlan)` を 5 入口（`DdlGeneratorBase.Build`・`SqliteDdlGenerator.Build`・`SyncScriptBuilderBase.Build`・`OracleSyncScriptBuilder.Build`・`SqliteSyncScriptBuilder.Build`）で通し、不一致は「テーブル.列 = 型」を名指しして `InvalidOperationException`。
- 同期側は型を書き出す文（表を作る文の定義・列を足す文と変える文の新しい定義・再構築の合成後定義）だけを検証する。削除する表・列の live の型まで見ると、取込が持ち帰った安全でない型の表を同期で消せない。MySQL の列順の移動（`SyncPlan.Reorders`）は実行時に live の列定義を読み、型を書き出さないので検証しない（見ると、安全でない型の列を持つ表の並べ替えを止める）。
- 型の書き方は「名前＋括弧引数＋決まった後ろの語の並び＋`array`・末尾 `[]`」か、MySQL の値リスト（`enum('a','b')` だけ引用符を許す）。`;`・引用符・バッククォート・`\`・コメント記号・改行を通さない。
  - 名前は任意の 1 語か、決まった複数語の名前（`SqlTypeText.MultiWordNames`）。1 語の名前は限らない。限ると、取込が verbatim で持ち帰る実在型（`SDO_GEOMETRY`・別名型の非 ASCII 名）を弾き、その 1 列で図全体の DDL・同期が止まる。
  - 後ろの語は、語ごとでなく並びごとに持つ（`Qualifiers`・`interval` の範囲の `IntervalRanges`・文字集合の `CharacterSetIntroducers`）。引数を取るのは範囲の語だけ。
  - 一覧は SQL Server・PostgreSQL・MySQL・Oracle に共通の 1 つ。方言ごとに分けない（その方言に無い名前は DB が断る）。並びを足すときは、`DialectTypeRows` の写しにも足し、実 DB の総当たり（`*DialectTypeSpellingTests`）で、普通の型と同じ列ができることを確かめる。
  - 方言の違いは `TypeNameWords`（Dialects）の宣言だけが持つ：任意の語の並びを受けるのは SQLite だけ・Oracle は 1 語目に置けない語を持つ。
  - スキーマで修飾した名前（`sales.status`）を受けるのは PostgreSQL だけ（`AcceptsSchemaQualifiedName`）。カタログの `format_type` が、接続の探すスキーマに無い利用者定義の型をこの形で返すので、断るとその列 1 つで図全体が止まる。
    - 点は 1 つだけで前後に空白を置けず、両側は 1 語ずつ。後ろに置けるのは括弧の引数と `[]` だけ（決まった後ろの語は続けられない）。列定義句キーワードは、1 語目で通す 5 語も含めて両側で断る。
    - 正規化と型マッパーは、修飾した名前を組み込みの型の別名と読まない（`sales.serial` は採番の略記でなく利用者定義の型）。
    - 引用符の付く表記（`"Sales".status`・予約語・`$`・ASCII の外の文字を含む名前）は断る。取込が警告で知らせる。
    - `format_type` は、接続の探すスキーマの型を修飾なしで返す。図に `public.kind` と手で書くと、同期しても差分が残る（docs に書く）。
  - 判定の方言は書き出す先の方言で、省略できない引数で渡す（図の方言や既定の方言で判定すると、方言を切り替えた図で答えが割れる）。
- SQLite は 2 語以上の型と、数値でない引数を持つ型を二重引用符で包んで書く（`SqliteDdlGenerator.FormatDeclaredType`）。素で書くのは、1 語の型と、数値の引数だけを持つ 1 語の型。取込は引用を外した同じ文字列を読み、列の親和性も変わらない。
- 括弧引数は「数値・語・`*`」を通す。語は `[\p{L}_][\p{L}\p{Nd}_]*` で、通す文字の集合は「語・数字・カンマ・`*`」で閉じる。
  - 数値だけに絞ると PostGIS の `geometry(Point,4326)`・`geography(MultiPolygon)` と Oracle の `NUMBER(*,2)` が弾かれ、その 1 列のせいで図全体の DDL・同期が止まる。
  - 配列表記 `[]` は多次元のため繰り返しと、10 桁までの大きさを許す（`integer[][]`・`integer[3]`）。大きさを断ると、PostgreSQL の表記として正しい列 1 つで図全体が止まる。
- 語の構成文字から `#` を外す（MySQL の `#` は行末コメント＝`int#` が通ると `MODIFY COLUMN` の後続句が黙って消える）。
- 前後に空白や改行が付いた表記は拒否する（`IsSafe` が Trim 後に判定し生成側が生を補間する不一致を塞ぐ。`"\nGO\n"` は Trim 後に `GO` に見えて通り、SQL Server のバッチ分割 `^\s*GO\s*$` を誤作動させ得る）。空・空白のみ（未設定）は safe。
- 列定義句キーワード（`SqlTypeText.ColumnClauseKeywords`＝`NOT`・`NULL`・`DEFAULT`・`PRIMARY`・`KEY`・`REFERENCES`・`CHECK`・`GENERATED`・`IDENTITY`・`COLLATE`・`UNIQUE`・`ON`・`AS`・`AUTO_INCREMENT`・`AUTOINCREMENT`・`INVISIBLE`・`VISIBLE`・`CONSTRAINT`・`DEFERRABLE`）を、2 語目以降では全部、1 語目では下の 5 語を除いて拒否する。判定は丸括弧と角括弧の部分を除いた語単位。
  - 型は列定義の途中へ補間されるので、`int NOT NULL` や `int AS (price)` は構文エラーにならず図の宣言と静かに食い違う。
  - 角括弧も除く：SQL Server・SQLite では角括弧が引用した名前なので、`int REFERENCES[3]` は表 `3` への外部キーになる。除かないと `REFERENCES[3]` が 1 つの語に見えて通る。
  - 1 語目も見る：型を省ける文では句から始まる列になる（SQLite の `REFERENCES p`・`CHECK(a)`・`DEFAULT(1)`・`AS (a)`、Oracle の `REFERENCES P2`・`AS(1)`・列の変更の `MODIFY (c INVISIBLE)`）。語を足すときは、表の作成だけでなく列の追加と列の変更でも測る。
  - 1 語目に置けるのは、型の名前にもなる 5 語（`SqlTypeText.ColumnClauseKeywordsUsableAsTypeName`＝`KEY`・`GENERATED`・`IDENTITY`・`AUTO_INCREMENT`・`AUTOINCREMENT`）だけ。PostgreSQL・SQL Server・SQLite は、この名前の利用者定義の型を引用符なしで参照でき、1 語目で句として働く方言は無い（5 方言の実測）。断ると、その型の列 1 つで図全体が止まる。
- 長さの上限 200 は値リスト型（MySQL の `enum`／`set`）に掛けない（十数個の値の実在の enum で超え、その 1 列のせいで図全体が止まる）。
  - `IsSafe` の順は「前後の空白の拒否 → 値リストなら true → 長さ上限 → 安全パターン＋句の密輸判定」。`ValueListTypePattern` は線形の正規表現なので長さで先に切らなくてよい。
- 固定は `DialectTypeTableTests`（安全性の行 `safe-*`＝取込の実在表記の全数照合・PostGIS の表記・`NUMBER(*,2)`・`integer[][]`・句の密輸・一覧の全部の語 × 1 語目と 2 語目の `safe-clause-*`、5 方言カタログの全表記の `catalog-safe-all-data-types`、受け付ける書き方の `safe-listed-*`・一覧に無い並びの `safe-unlisted-*`・Oracle が 1 語目に置けない語の `safe-first-word-*`・スキーマで修飾した名前の `safe-qualified-*`、語の一覧と宣言の写しとの 2 方向の照合 `ClauseKeywords_MatchSqlTypeText`・`TypeWords_MatchSqlTypeText`・`TypeNameWords_MatchTable`）・5 方言の実 DB の総当たり（`SqlServerDialectTypeSpellingTests`・`PostgreSqlDialectTypeSpellingTests`・`MySqlDialectTypeSpellingTests`・`OracleDialectTypeSpellingTests`・`SqliteDialectTypeSpellingTests`＝受け付ける綴りの文が普通の型と同じ列を作る）・`SqlTypeTextTests`（長い enum）・`DialectDdlTableTests`（行 `ddl-type-unsafe-data-type-is-rejected`・`sync-add-table-unsafe-data-type-is-rejected`・`sync-other-alter-column-unsafe-data-type-is-rejected`・`sync-other-drop-table-with-unsafe-data-type-is-allowed`＝DDL と同期の入口・型を書き出さない表の削除）と `PostGisImportIntegrationTests`（実 PostGIS コンテナで取込→図全体の DDL 生成→再適用）。mutation 実証済み。

### TryFormat が書き出さない型

- `TryFormat` が true を返すと、対象 DBMS の切替が「DDL の適用で失敗するか意味の違う型」を変換済みとして黙って作る。書き出せない型は false を返して変換不能一覧に載せる。読む側（`TryParse`）と書く側は対で考える。
- 方言をまたぐ規則は次の 4 つ。各方言の上限の値は各方言の CLAUDE.md「型表記」。
  - 負のスケールは PostgreSQL・Oracle だけが書き出す（ほかの 3 方言の `TryFormat` は `Scale < 0` で false）。固定は `DialectTypeTableTests` の `format-token-negative-scale-decimal`（5 方言）。
  - 長さを要する型（`CanonicalTypeToken.HasLengthArgument` が真の種別）で `Length` が null の正規型は、SQL Server・MySQL・Oracle が書き出さない（PostgreSQL・SQLite は長さ無しが正当）。種別の集合は `CanonicalTypeToken.LengthKinds` が単一の正本で、方言側へ書き写さない。
  - 精度なし・スケールありの Decimal（`decimal(*,s)`）は Oracle だけが書き出す。精度なしの Decimal(null,null) は SQL Server・MySQL が書き出さない。
  - 方言の上限を超える長さ・精度は書き出さない（SQL Server でよく使う `nvarchar(4000)` が Oracle の `NVARCHAR2(4000)` になると ORA-00910）。
- 長さ無しの副作用 2 つは受け入れる：`CanonicalTypeTokenAttacher` が verbatim 併記を付ける（往復は保たれる）・`CSharpReverseParser` が警告つきでトークン文字列を列の型に採る。
- 型トークンは `decimal(*,s)` で精度なしを運ぶ（`decimal(*)` は拒否）。スケールを落として `decimal` と刻むと、C# リバースで素の `NUMBER` へ戻り整数の制約が消える。`*` は 38 ではないので、`TryFormat`・型トークン・C# リバース・クエリのパラメータで Decimal(38,s) へ読み替えない。
- 固定は `DialectTypeTableTests`（5 方言 × 種別の書き出しの行 `matrix-format-*`・パラメータの型の書き出しの行 `matrix-format-param-*`（上限ちょうどは `matrix-format-param-at-limit-from-*`）・`format-token-precisionless-scaled-decimal`・長さ無しの `format-token-lengthless-*`・各方言の上限の対〔網羅の照合が、上限を持つ種類 × 方言ごとに「ちょうど」と「1 つ超え」を必須にする〕）・`LengthlessTypeFormattingTests`（長さ無しの verbatim 併記）・`FormatRoundTripTests`（規則の行 `csharp-rule-lengthless-token-*`・`csharp-rule-precisionless-scaled-token-*`／形の行 `csharp-bare-decimal-*`・`csharp-oracle-precisionless-*`）・`CSharpReverseBareDecimalTests`・`{SqlServer,MySql,PostgreSql,Oracle}DialectTypeRealDbTests`（上限の対を実 DB で適用して取り込み直す。SQLite は上限を持たない）。mutation 実証済み。

### クエリのパラメータの型解決

- `QueryParameterTypeResolver` は列を作らないので列の制約を当てない。
- 可変長 3 種別（String・AnsiString・Binary）の長さ無しは「無制限（-1）」として解決し直す（巻き込むと動いているクエリが生成時エラーへ落ちる）。
  - 固定長 3 種別を同じフォールバックへ入れない。`FormatLength(-1)` は機械的に `(max)` を付けるので、SQL Server が実在しない `nchar(max)` を返し、Oracle は長さ無しの `NCHAR`、MySQL は固定長が `longtext` に化ける（実測）。
- 列の上限は `ITypeCatalog.TryFormatParameterType`（既定は `TryFormat`）で外す。MySQL・PostgreSQL だけが上限の判定を外し、長さ無し・負のスケール・精度なしの規則は残す。SQL Server・Oracle は上限の判定が固定長の max を書かない規則と一体なので分けない。
  - 外すと、いま解決できている `string(20000)`（MySQL）・`decimal(1001,0)`（PostgreSQL）のトークンが生成時エラーへ落ちる。
- 固定は `LengthlessTypeTokenQueryGenerationTests`・`DialectTypeTableTests`（パラメータの書き出しの行 `format-param-*` と型解決の行 `param-*`）。mutation 実証済み。
- ガード：`FormatRoundTripTests`（規則の行 `csharp-rule-lengthless-token-*`・`csharp-rule-token-with-length-*`）。

### 型トークン 1 つの判定（QueryTypeTokenResolver）

- `QueryTypeTokenResolver.Resolve` は、型トークン 1 つを図の方言で判定し、C# の型か、使えない理由（`QueryTypeTokenProblem`）と代わりのトークンと文を返す。`GetCandidates` は使える型の候補を返す。どちらも生成の型解決の本体（`QueryParameterTypeResolver.ResolveTokens`）へトークンを通して答え、方言ごとの一覧を持たない。クエリ定義ダイアログは直に、`set_query` は契約 `IQueryTypeTokenResolver` の実装 `RegistryQueryTypeTokenResolver` を通して使う。
  - 一覧を写すと、型カタログかマッパーを直したときに画面だけが古い答えを返し、使えると見せた型で生成が止まる。
- 使えるかは図の方言（`ErDiagram.TargetDbms`）で決まる。生成の対象の方言では決まらない。
- 代わりのトークンは、小文字にすれば使えるときはそれ、そうでなければ図の DBMS の型として読んだトークン。次の 2 つは利用者のつもりと違う型になりうるので勧めない。
  - C# の型名でもあり、DB の型として読むと C# の型が変わる綴り（SQL Server・PostgreSQL の `float`・Oracle の `int` と `long`）。
  - 行バージョンになる綴り（SQL Server の `timestamp`）。
- 候補は、正規型の種類ごとに引数なしのトークンを出し、引数が無いと使えない種類だけ引数つきの例（`decimal(18,2)`・`fixedstring(10)`）を出す。どの方言でも使えない種類は出さない。
- 結果の形と文は DB に依存しない `QuickER.CodeGen.CSharp`（`QueryTypeTokenResolution`）に置く。理由は 5 つに分け、文は利用者の次の手（入力する・別の型を選ぶ・引数を直す）で共有する。
- ガード：`DialectTypeTableTests`（行 `param-*`。理由・代わり・文の種類と、生成の型解決との一致の自動の照合）・`DialectTypeTableTests.QueryTypeCandidates_AreExactlyUsableKinds`（使えない型が候補に出ない・宣言で使える種類が抜けない）・`DialectDocsTableTests.QueryTypeTokensTable_MatchesResolver`（docs の型の名前の表）。mutation 実証済み。

### スケールの符号

- スケール引数の符号許可は、型の引数を解析する 3 箇所で同時（`PostgreSqlTypeCatalog.TryParseScaleArg`・`OracleTypeCatalog.TryParseScaleArg`・`CanonicalTypeToken.TryParseScaleArg` だけが `NumberStyles.AllowLeadingSign`）。同期の型を広げるかの証明（`TypeWidening`・`OracleTypeWidening`）も、取り込んだ負のスケールを比べるために、型の表記のスケールを符号つきで読む（正規表現の `-?` と `AllowLeadingSign`）。長さ・精度を読む `TryParseTypeArg`／`TryParseArg` は `NumberStyles.None` のまま（`varchar(-5)`／`NUMBER(-5)` は変換不能）。
  - 片肺にすると「取込は通るがトークンの読み戻しで落ちる」形で壊れる（`numeric(10,-2)` を取り込んだ列の `[DbColumnMeta("decimal(10,-2)")]` を C# リバースが解釈できない）。
- 型マッパー 5 方言は負のスケールを意図的に読まない（`PrecisionScaleRegex` は符号なし）。精度・スケールとも null として扱い、生成時 Info（`CodeGen_Info_NegativeScaleColumns`）で名指しする。
  - 値オブジェクトの桁数検証を付けないのは、負のスケールが「DB に丸めさせる」ために書く型だから（重大度も Info）。
  - 型マッパーへ符号を足すなら、Oracle の `MapNumber` も同時に直す（`src/QuickER.Provider.Oracle/CLAUDE.md`「型表記」）。
  - 検出は型名を見ず、括弧の第 2 引数が負であることだけで判定する。
- 固定は `DialectTypeTableTests`（PostgreSQL・Oracle の負のスケールの解析と往復の行・型トークンの `decimal(10,-2)` の行）・`CodegenCaseTests` の行 `code-negative-scale-column-is-decimal-property`。mutation 実証済み。
- ガード：`CodegenConfig/Cases`。

### 方言切替の精度の読み替え

- 精度なしの Decimal を 38 桁へ読み替えるのは方言切替だけ。この読み替えを `TryFormat` へ移さない（型トークン・C# リバース・パラメータの解決まで黙って 38 桁へ化ける）。
- `DiagramTypeConverter.CreatePlan` は、スケールが 0 の精度なしの Decimal（Oracle の `INTEGER`／`SMALLINT`／`NUMBER(*,0)`）を移行先が `TryFormat` できないときに限り、`DiagramTypeConverter.CappedPrecision`（38）桁の Decimal として書き出し直し、`ColumnTypeConversion.PrecisionCapped` を立てる（SQL Server・MySQL は `decimal(38,0)`・PostgreSQL は `numeric(38,0)`・SQLite は `DECIMAL` のままで印なし）。
  - 0 以外のスケールの `NUMBER(*,s)` と精度もスケールも無い `NUMBER` には桁を足さない。
  - GUI の切替は印の列を確認ダイアログの「注意つきで変換した列」の節（`TypeConversion_PrecisionCappedHeader`・変換できない列の節の次）で名指しし、この節だけでも確認を出す（Undo は型の変換と同じ 1 履歴）。
- 固定は `DialectTypeTableTests` の方言切替の行（`convert-x-oracle-*`＝精度の上限なしの整数と NUMBER の桁）・`DiagramTypeConverterTests.CreatePlan_PrecisionCap_OnlyForPrecisionlessIntegerDecimal`・`MainViewModelTargetDbmsTests` の `ChangeDbms_OracleUnlimitedInteger_ConfirmsCappedColumnAndUndoes`／`ChangeDbms_PrecisionCappedSection_FollowsUnconvertedSection`／`ChangeDbms_OracleUnlimitedInteger_CancelKeepsType`・docs の `unconvertible-types` の表の照合・`{SqlServer,MySql,PostgreSql}TypeNotationIntegrationTests`（変換の出力 `TypeNotationClosure.ConvertedOracleInteger` で同期→再取込→差分 0）。mutation 実証済み。

### 型マッパーは読み取る経路が読み書きできる型へ写す

- 型マッパーは、その列を読み取る経路が読み書きできる CLR 型へ写す。違う型で受けると読み取り自体が `InvalidCastException` になり、行の組み立ては全列をまとめて読むので、その列を持つ表が丸ごと使えない。
- 読み取る経路は方言で違う。
  - SQL Server・SQLite：QuickER 版 Repository（ADO）がドライバから読むので、ドライバがその列を返す CLR 型（`GetFieldType`）へ写す。SQLite はストレージクラスで返るが、Microsoft.Data.Sqlite がマッパーの型へ変換して読む（REAL アフィニティだけは倍精度の `double` に限る）。
  - PostgreSQL・MySQL・Oracle：QuickER 版 Repository を持たず、生成した EF Core のコードとそのプロバイダが読む。プロバイダがマッパーの型から選ぶ既定の対応で読み書きできる型へ写す。ドライバの型と違ってよい（Oracle の整数の `NUMBER(p)`・PostgreSQL の `time`・`timestamptz` など）。
  - 既定の対応では書けない列（PostgreSQL の `date`・`timestamp`・`timetz`・`json`・`jsonb`・`xml`・`money` とその配列、SQL Server の `money`・`smallmoney`）は、マッパーが EF Core に教える列の型（`CSharpTypeInfo.EfCoreColumnType`）を入れ、生成 DbContext がその列にだけ `HasColumnType` を出す（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「EF Core に教える列の型」）。
- 確かめた EF Core のプロバイダは、Integration が持つ `UseOracle`（Oracle.EntityFrameworkCore）・`UseMySQL`（MySql.EntityFrameworkCore＝ドライバは MySql.Data）・`UseNpgsql`・`UseSqlServer`・`UseSqlite`。MySQL の Pomelo（ドライバは MySqlConnector）は確かめていない。
- MySQL の `timestamp` は `DateTime`、`char(36)` は `Guid` へ写す（両ドライバの型。`DateTimeOffset` で読むと MySql.Data が小数秒を落とし、`char(36)` を `string` で読むと UUID の値の行が読めない）。どちらも正規型（DateTimeOffset・fixedstring(36)）と違う C# 型なので、型の表の宣言のセルの例外として宣言する（`DialectTypeRows.MatrixShared.cs` の `MapTypeExceptions`。docs の csharp-types の表と同じ行）。
- 方言ごとの写し方は各方言の CLAUDE.md「型表記」。固定は `DialectTypeTableTests` のマッパーの行（`map-*`・宣言のセルの全表記を流す `matrix-map-*`＝5 方言のマッパーが同じ「種類 → C# の型」の表に従う）と、同じ行を実 DB で流す `*DialectTypeRealDbTests`（手順は `DialectTypeRealDbRows`。ドライバの手順＝`GetFieldType` とマッパーの一致、EF Core の手順＝生成 DbContext と同じ構成のモデルでマッパーの型として読み、書いて読み戻す。列の型を教える列は同じ値を `HasColumnType` で当てる。読み書きできない組を残すときは `GapReason` と今の症状を書き、症状が出なくなると赤になる。今は残っていない）。DB に触れない宣言の照合は `DialectTypeRealDbTableTests`。
- ガード：`DialectDocsTableTests.CSharpTypesTable_MatchesTypeMappers`。
