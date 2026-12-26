# QuickER.CodeGen.CSharp の詳細：EditModel・Mapper とシード値

索引は `src/QuickER.CodeGen.CSharp/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## EditModel と Mapper の生成

### 新しい行の空の値

- 新しい行の EditModel は、値オブジェクトでない列の空文字列と空のバイト配列を未入力（null）として読む
- 規則の置き場は読み込みの式 1 つ（`CSharpGenerationModelBuilder.BuildEditModelLoadExpression`）。生成 `LoadColumns` に `entity.IsAdded && entity.X is "" ? null : entity.X`（バイナリは `is []`）を出す
  - Added の Entity だけが対象。保存済みの行の空の値は値として読む（`LoadSavedColumns` の読み戻しは Unchanged の Entity なので掛からない）
  - NULL 許容の列も同じに扱う（`OnEntityCreated` が入れた空文字列は NULL で保存される）
- **除外した無制限バイナリ列と行バージョン列のバイナリは除く**
  - 前者の空配列は、空で INSERT してから Stream で書く 2 段の書き込みのための値。未入力にすると NOT NULL の列が `IsRequiredWhenAdded` で止まる
  - 後者は Mapper が入力のあるときだけ書き戻すので、変える意味が無い
- 外すと、何も入力していない新しい行が NOT NULL の列の必須チェックを素通りして空の値で保存され、空欄の新しい行どうしが兄弟の重複と報告される（兄弟の検査は null を含む組を飛ばすので、null に読めば自然に消える）
- `ValidateUniquenessAsync` は、NULL を許さない文字列・バイナリの列で入力の無いものも照合から外す（`BuildEditModelValidateUniquenessMethod` の未入力の列＝値型に加えて Entity 側の型が `string` / `byte[]`）
  - Entity を初期化子から組むので、外すと初期値の空文字列を保存済みの行と照合する。値オブジェクトの初期化子は null なので要らない
- ガード：`EditModelBlankInputTests`（InMemoryFixture の `blank_codes`＝文字列の主キー・一意な NOT NULL の文字列・NULL 許容の文字列と、`blank_probes` の NOT NULL の `binary(8)`）・EditModel の表 `EditModelScenarioTests` の em-blank-required の行 `blank-required-new-row-empty-binary`・`BinaryColumnAdoSqliteRuntimeTests.NewEditModel_KeepsEmptyExcludedBlob_AndTwoStepWriteWorks`・`table:EditModelScenarios`。mutation 実証済み

### Mapper の 4 分岐の Value

- `_03_EditModelsAndMappers.scriban` の `ApplyColumns`（`ApplyToEntity` と表示用の変換 `CreateDisplayEntity` が共有する列の写し）にある行バージョン・計算列・採番列・除外バイナリの 4 分岐は、値型のとき `.Value` で取り出す
  - EditModel の確定値（値型なら常に `Nullable<T>`）を、Entity（NOT NULL なら非 NULL 許容の値型）へ書き戻すため、`is not null` の内側でも素の代入は CS0266 になる
- 判定の正本は `CSharpMappingPropertyPair.NullableValueNeedsUnwrap`（`EditModelIsNullable && !IsReferenceType && 型名相違`）。**参照型へ広げない**（`string` / `byte[]` / VO が `.Value` を持たず、コンパイル不能になる）
- 通常列は同条件で `Required(...)` を通すので、このフラグを見ない（必須検証を通す列と、未入力が正常な列で意味論が違う）
- 行バージョン列と除外バイナリ列は実装上つねに `byte[]` なので、この欠陥が表面化するのは値型の計算列・採番列だけ
- ガード：`CodegenCaseTests` の行 `compile-*`（共通図 `CompileDiagrams.FullCoverage` の `customers.valid_from`＝NOT NULL の値型計算列と `seq_no`＝主キーでない NOT NULL の値型採番列を全ケースの実コンパイルへ通す）・`CodegenCaseTests` の行 `exec-computed-column-not-null-value-type-mapper-unwraps-nullable`（`.Value` の 1 件）。mutation 実証済み

### 配列列と inet の列

- 配列列（`CSharpTypeInfo.IsArray`）と PostgreSQL の `inet` の列（`CSharpTypeInfo.IsTextInputUnsupported`）は、EditModel・Mapper・値オブジェクトへ載せない
- 判定の単一の述語は `CSharpTypeInfo.IsExcludedFromEditModel`。EditModel の列・Mapper・VO・EditModel の重複検証・生成時 Info の 5 箇所が共有する（写しを作らない）
- 理由
  - EditModel は 1 列＝1 テキスト入力の投影で、配列を表す記法が無い。テンプレートの入力変換は「参照型かつ `byte[]` でない型」を最後の `else`（`プロパティ = normalized`＝string 代入）へ落とすため CS0029 になる
    - `GenerateEditModels` は既定 true なので、型を写すだけだと既定の構成でコンパイルが通らなくなる
    - inet は参照型の `IPAddress` を EditModel が入力文字列のまま代入して CS0029 になる
  - 値オブジェクトは `ValueObjectBase<TSelf, TValue>` の等値が `EqualityComparer<T>.Default` で、配列では参照比較になる。同じ内容の配列を持つ VO が等しくならず、静かに壊れる
- 外した列は生成時 Info で名指しする：配列列は `CodeGen_Info_ArrayColumnsNotEditable`、inet は同じ形の別キー `CodeGen_Info_TextInputUnsupportedColumns`
- NOT NULL の配列列は、Entity の初期化子とインメモリのシード値を空配列にする（EditModel に載らない列が null のまま INSERT へ行かないため）
  - NOT NULL の inet は、Entity を `= null!`、インメモリのシード値を決定的なアドレスにする
- Entity のプロパティ・EF Core・インメモリ・リモート転送では通常どおり扱う。`HasSameValues` / `GetValueHashCode` は `StructuralComparisons` が配列全般を構造比較するので変更不要
- ガード：`CodegenCaseTests` の行 `diag-postgresql-array-*`（Info の名指し）・`parsed-postgresql-array-columns-have-no-token-and-reverse-skips`（C# リバースがトークンの無い列として警告つきで飛ばす）・`code-postgresql-array-columns-*`・`CodegenCaseTests` の行 `code-postgresql-network-types-inet-excluded-from-editmodel`・`CodegenCaseTests` の行 `compile-postgresql-array-*`（EditModel × VO の 4 通り＋インメモリ併用 2 通り＋UNIQUE 制約 2 通りの実コンパイル）/ `compile-postgresql-network-types-*`（EditModel × VO × インメモリの 6 通りの実コンパイルでエラー・警告 0）。mutation 実証済み

### 列のインターフェイス（I{表}Columns）

- EditModel を生成するとき（`GenerateEditModels`）、表ごとに読み取り専用の `public partial interface I{表}Columns` を Entity の直後（同じファイル・名前空間・層＝層別では domain）に出し、Entity と EditModel の両方が実装する。名前は `GeneratedTypeNames.ToColumnsInterfaceName`（`I{Repository の基本名}Columns`）で、設定は持たない。
- メンバーは EditModel に載る列だけ（`IsExcludedFromEditModelColumn` を共有＝配列と inet の列は外す。ナビゲーションと画面専用の項目は持たない）で、型は EditModel の確定値の型（`BuildEditModelProperty` の結果を読む。写しを作らない）。
- Entity は、自分のプロパティの型が値型で EditModel の型と違うメンバー（NOT NULL の値型の列）だけを明示的に実装する（`ImplementedExplicitlyByEntity`）。明示的な実装は公開でなく `[Column]` も持たないので、EF Core の規約・リモートの JSON・OpenAPI・C# リバース（`[Table]` のクラスの `[Column]` のプロパティだけを読む）・ランタイムの列の判定のどれにも現れない。
  - 壊すと：公開のプロパティにすると EF Core と JSON に同じ名前の列が 2 つでき、`[Column]` を付けるとランタイムの列の集合に同じ列が 2 回入る。参照型の列は NULL 許容の注釈だけが違い、公開のプロパティがそのままメンバーを満たすので、明示的に実装しない（実装しても要らないメンバーが増えるだけ）。
- 列のプロパティ名がインターフェイスの名前と同じになる列（CS0542）は、`ValidateGeneratedMemberNames` がインターフェイスへ `ReportDuplicateMemberNames` を掛けて `CodeGen_Error_GeneratedMemberNameCollision` で名指しする（EditModel を生成しないときは出さない）。名前は型の名簿 `ForTable` に入り、ほかの表の型とぶつかれば構成に依らずエラー。同期の固定の型 `ISyncBinaryColumns<TKey>` は型引数を持つ別の型なので、同じ名前になる表（`sync_binary`・`sync_binaries`）は断らない（`src/QuickER.CodeGen.CSharp/CLAUDE.names.md`）。
- ガード：`CodegenCaseTests` の行 `compile-columns-interface-shared-rule-*`（3 つの出力 × 値オブジェクトの有無で、利用者の partial と Entity・EditModel を同じ規則へ渡すコードをコンパイルし、メンバーの並び・明示的な実装の集合・基底の並びを見る。`single` は実行して同じ答え）・`code-columns-interface-absent-without-editmodels`・`code-columns-interface-excludes-array-columns`・`code-columns-interface-excludes-inet-columns`・`diag-member-name-columns-interface-*`・`compile-member-name-columns-interface-without-editmodels`・`diag-type-name-reserved-sync-binary-columns-*`・`GeneratedTypeNameDriftTests`。mutation 実証済み（明示的な実装の条件 2 つ・EditModel のゲート・列の絞り込み・メンバーの型・名簿・メンバー名の検査・2 つの基底の並び・メンバーの summary の各回で赤）。

## インメモリのシード値

インメモリのシード値（`CSharpGenerationModelBuilder.SampleData.cs`）は、列の型でなく役割から作る。

- 外部キーの子側の列（リレーションの列ペアの子。参照の連鎖は根まで辿る）は、参照先の列の式を子の型で同じ `index` で作る。子の i 行目は親の i 行目を指す
- 主キー・一意制約の構成列は行ごとに違う値にする
  - 数値は `index`。文字列は生成時に長さへ収め、**末尾の `index` を残して列名の側を切る**（左から切ると 3 行が同じ値になる）
  - 長さは値オブジェクトの幅と列の幅の短いほう。幅 36 未満の GuidKey も GUID でなくこの文字列にする（外すと既定の登録が起動時に例外）
- 3 種類の値を作れない列（NOT NULL の `bool`＝2、既定値へ倒す未知の型と配列＝1）だけでできた主キー・一意制約を持つエンティティは、シード行数を減らす
  - それを参照する子も、親に実在する行だけを指すよう減らす。不動点（行数は減る一方なので循環でも止まる）
- 主キーが 1 列でない表（Repository を作らない表。判定は Repository と同じ `HasSinglePrimaryKey`）はシードしない（0 行）
  - ストアは行を単一主キーで引く（`EntitySaveMetadata.For` が複合主キー・主キーなしで投げる）ので入れられない
  - それを直接・間接に参照する表も、同じ不動点で 0 行になる（外部キーの NULL 許容に依らない）。ストアは外部キーを検査しないので、子だけを入れると実在しない親を指したまま残る
  - 子の行数の上限は、参照の連鎖の根でなく直接の親から取る（値の式は根から作る）。親の行数はその親で抑えてあるので連鎖全体が整合する。根だけで抑えると、外部キーの列でできた複合主キーの中間表（0 行）を素通りする
  - テンプレートは行数 0 の表の `Seed{Entity}` を出さない
- 型だけから作ると、既定の `seedSampleData: true` で一意制約が重複したストアができ、以後その行の更新・保存が必ず失敗する（`Put` / `Seed` は一意制約を検査しない。docs 明記の受容）
- ガード：`CodegenCaseTests` の行 `probe-inmemory-seed-guidkey-widths`・`probe-inmemory-seed-shared-value-object-widths`・`probe-inmemory-seed-mysql-constraints` / `probe-inmemory-seed-mysql-constraints-vo`（`SeededSampleDataInvariants` で制約を検査し、全行を `UpdateAsync` で保存し直す）・`InMemorySampleSeedExecutionTests` の「既存の全フィクスチャのシーダーも…」（テストアセンブリ内の全 `InMemorySampleData` に同じ検査）・`CodegenCaseTests` の行 `probe-inmemory-seed-row-count-fixed-point-cycles`（シード行数の不動点は自己参照と相互参照でも止まる）・`probe-inmemory-seed-composite-key`（複合主キーの中間表・それを NOT NULL / NULL 許容の複合外部キーで参照する子・孫・主キーの無い表は 0 行、主キーが 1 列の表は 3 行で読み書きできる）・網羅の配列の主の表のキーが複合でインメモリを生成する行（探針 InMemorySeed の期待はすべての表が 0 行）。mutation 実証済み

## GuidKey 値オブジェクトの長さ検証

- GuidKey 値オブジェクトの長さ検証は、素通しした MaxLength が駆動する
  - GuidKey のとき MaxLength を無条件に null 化すると、「長さ検証は VO が担うから Entity へ `[MaxLength]` を出さない」という内部契約が破れ、検証がスタック全体から消える（宣言幅超過が INSERT の切り詰めエラーで初めて露見する）
  - 素通しにより `_01_ValueObjects.scriban` の既存 emission（`vo.max_length` 駆動）がそのまま効く
- 列幅が正の値かつ 36 未満は、生成時 Warning（`CodeGen_Warning_GuidKeyColumnShorterThanGuid`）で名指しして生成は続行する。引数なし `Create()` の採番 36 文字が必ず検証例外になるため
- **Error にしない**
  - `UseGuidKeyForStringPrimaryKey` は図の全 string PK に効くグローバル指定。GUID を意図しない短い string PK（コード表など）が混在する図で、機能ごと使えなくなる
  - 手動キー供給の運用は正当で、rowversion 2 本の Error の前例とは「生成物が使用不能」の条件が違う
- ガード：`CodegenCaseTests` の行 `probe-guidkey-create-generates-unique-guid` ＋生成テスト 3 本。mutation 実証済み
