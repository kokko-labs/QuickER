# QuickER.CodeGen.CSharp

C# コード生成の生成器の側（オプション・モデルビルダー・診断・ファイル構成・名前・テンプレート）の規則。
名前付きクエリの生成は `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`、生成ダイアログは `src/QuickER.CodeGen.UI/CLAUDE.md` を見る。
生成されたコードの実行時の振る舞い（Repository・EF Core・インメモリ・リモート・同期のエンジン）は `src/QuickER.Runtime/CLAUDE.md`・`src/QuickER.Runtime.Sync/CLAUDE.md` などを見る。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- 列の型・EF Core に教える型・DB が値を作る列（行バージョン・計算列・採番列）・マルチターゲット・値オブジェクトの型・列と表のメタ属性・主キーの NULL 許容を直す：`src/QuickER.CodeGen.CSharp/CLAUDE.columns.md` → 型マッパーは `src/QuickER.Provider/CLAUDE.type-notation.md` と各方言の CLAUDE.md、実行時の書き込みは `src/QuickER.Runtime/CLAUDE.crud.md`
- 生成のオプション・ファイルの分け方・層別フォルダ・名前空間・出力先・ランタイムのパッケージ・リモートの契約・QuickER 版と EF Core の出し分け・ヘッダーを直す：`src/QuickER.CodeGen.CSharp/CLAUDE.output.md` → パッケージの依存と公開 API 面は `src/QuickER.Runtime/CLAUDE.md`、リモートの振る舞いは `src/QuickER.Runtime.AspNetCore/CLAUDE.md`、画面のオプションは `src/QuickER.CodeGen.UI/CLAUDE.md`
- 型名・メンバー名・ナビゲーション名・ぶつかりの診断・文字列リテラルと XmlDoc のエスケープを直す：`src/QuickER.CodeGen.CSharp/CLAUDE.names.md` → 基底のメンバーと同じ名前は `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md`「基底のメンバーと同じ名前の宣言」、名前に置けない文字は `src/QuickER.Model/CLAUDE.md`「名前に置けない文字（NameControlCharacters）」
- 入力した名前を断る判定（画面の名前の欄・置換・ツールが通す一覧）を直す：`src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md` → 生成が断る側は `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`、方言の上限は `src/QuickER.Dialects/CLAUDE.md`、制約名は `src/QuickER.Model/CLAUDE.md`「制約名の組み立て（ConstraintNames）」
- EditModel・Mapper・列のインターフェイス・インメモリのシード値・GuidKey の長さを直す：`src/QuickER.CodeGen.CSharp/CLAUDE.edit-model.md` → 実行時の EditModel は `src/QuickER.Runtime/CLAUDE.edit-model.md`、値オブジェクトは `src/QuickER.Runtime/CLAUDE.value-objects.md`、インメモリのストアは `src/QuickER.Runtime.InMemory/CLAUDE.md`
- 同期の対象の表・グラフ保存が辿る子・論理の制約の印・参照チェックの外部キーを直す：`src/QuickER.CodeGen.CSharp/CLAUDE.relations.md` → 同期の生成は `src/QuickER.Runtime.Sync/CLAUDE.md`、グラフ保存の実行時は `src/QuickER.Runtime/CLAUDE.graph-save.md`、図の印は `src/QuickER.Model/CLAUDE.md`
- 名前付きクエリを直す：`src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md` の「読む順」
- テンプレートの部品を直す：`src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md` の部品の表

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### DB 非依存
- **CodeGen.CSharp は DB 非依存（型解決はプロバイダ側・`CSharpTypeInfo` の辞書を入力に受ける）**：Provider が CodeGen.CSharp を参照する契約が崩れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「DB 非依存」

### EF Core に教える列の型
- **生成 DbContext の `HasColumnType` は、型マッパーが `EfCoreColumnType` を入れた列（PostgreSQL と SQL Server の、プロバイダの既定の対応で正しく書けない列）にだけ出し、値はマッパーの固定の綴り**：出さないと EF Core で書けないか（SQL Server の money は小数を 2 桁へ丸めて保存し、datetime・smalldatetime は datetime2 で送られてサーバーが変換し、smalldatetime の 29.999 秒を切り下げ・datetime の範囲の外へ丸まる値を 23:59:59.997 で保存して QuickER 版と食い違い、PostgreSQL の money は条件を断られ、PostgreSQL の time は interval で送られて範囲の外の値の日の部分を黙って落として保存する）、全列に出すと可搬図の出力が方言ごとに割れ代替の string の列でモデルが組めない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「EF Core に教える列の型」

### 値によっては読めない列の知らせ
- **PostgreSQL の `interval` と配列の列は C# の型を変えず、読めない値があることを診断で名指しする（年と月だけの `interval` と 2 次元以上と宣言した配列は Warning、ほかは Info）**：黙っていると、月のある値や 2 次元の値が 1 行入った表の読み取りが実行時に初めて例外になる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「値によっては読めない列の知らせ」

### 生成の単発オプションのケース
- **生成の単発オプションのケースは「既定へ戻した比較用」と照合して空振りを検出する**：オプションが出力を変えない空振りが見えなくなる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「生成の単発オプションのケース」

### DB が値を作る列の書き込み除外
- **DB が値を作る列（rowversion・計算列・採番列）は別々のマーカーで書き込みから外し、共用しない**：共用すると版の解決が計算列を版と誤認し、主キーの採番列を外すとキー無しの INSERT になる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「DB が値を作る列の書き込み除外」

#### 行バージョン列（store-generated）
- **rowversion の書き込み除外は `dialect_assigns_store_generated` ＋ `repositories` のときだけ**：方言を持たないスコープでフラグを単独で読むと意味が崩れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「行バージョン列（store-generated）」

#### 計算列・生成列
- **計算列は `[ComputedColumn]`・採番列は `[IdentityColumn]` で方言に依らず外し、DDL・同期の注記は単一の正本から出す**：注記が方言名の分岐に散る。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「計算列・生成列」「DB が値を拒む採番列」

#### DB が値を拒む採番列
- **主キーの採番列は書き込みから外さず印も刻まない（判定は `IsWriteExcludedIdentity`）。値を拒む採番を持てない方言（MySQL・SQLite）では、印の列を名指しする**：主キーを外すとキー無しの INSERT になり、持てない方言では印が値の書き手を消して、誰も書かない列ができる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「DB が値を拒む採番列」

### マルチターゲット × rowversion
- **マルチターゲット × rowversion は型統合・NULL 許容化・トークン不刻印で成り立つ**：版ガードがリバースで黙って消える。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「マルチターゲット × rowversion」

### マルチターゲットの 2 方言の型の一致
- **マルチターゲット（sqlserver と sqlite）の 2 方言の型マッパーは、どちらかの方言の図に書ける型の名前を同じ C# 型へ写す（食い違いは理由つきの一覧だけ）**：片方のマッパーだけが知る名前が増えると、その型の列を持つ図のマルチターゲットの生成が `CodeGen_Error_TypeMismatch` で断られる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「マルチターゲットの 2 方言の型の一致」

### FK 列の値オブジェクト型統一
- **FK 列は親側列の値オブジェクト型を共有し、列名→VO 型の独自解決を下流に作らない**：EF Core のモデル検証が FK と PK の CLR 型不一致で落ちる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「FK 列の値オブジェクト型統一」

### DB 定義メタ属性
- **`[DbColumnMeta]` の型トークンは方言に依らず同じで、付けるかは `IncludeDataAnnotations` と Entity の生成だけで決め、対象の DB・Repository・EF Core の設定を見ない**：方言や設定で変えると、可搬の図の生成物が方言ごとに割れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「DB 定義メタ属性」

#### Column 属性は常時付与
- **`[Column]` は常時付与で、生成ランタイムの列判定は `[Column]` を許可リストとして読む**：手書きプロパティが実在しない SQL 列に化ける。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「Column 属性は常時付与」

#### 同義の型表記の保存（verbatim 併記）
- **同義の型表記は verbatim 併記（`NativeType`）で保存し、大小だけの違いは刻まずマージ取込が現在図の綴りへ戻す**：リバースで型表記が変わり、次の同期が全列へ `ALTER COLUMN` を出す／SQLite の図で取り込むたびに `int` が `INT` へ変わり置換の確認が出る。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「同義の型表記の保存（verbatim 併記）」

#### DbTableMeta の PrimaryKeyOrder
- **`[DbTableMeta]` の `PrimaryKeyOrder` は主キーの順序が宣言順と違う表にだけ出し、判定は Model の正本を読む**：独自に判定すると、順序を明示していない表まで出力が変わる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「DbTableMeta の PrimaryKeyOrder」

### 層別フォルダ出力と出力先
- **層別フォルダ出力は層判定の正本 `LayerOf`・名前空間の出所の記録・固定 infra の public 化で成り立つ**：層分けの ON / OFF で生成テキストが食い違う。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「層別フォルダ出力と出力先」

#### 層別フォルダ出力（LayeredOutput）
- **層の判定は `GeneratedFilePlanner.LayerOf` が Buckets・ContractOnly・MultiDialect の全部から導く**：ContractOnly だけで決めると、EF Core・インメモリだけの構成の契約のファイルを別の層へ振り分ける。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「層別フォルダ出力（LayeredOutput）」

##### 名前空間の既定
- **名前空間の検証は、計画が決めた出所の記録（`UsedNamespaceSources`）にある、使われる値だけに掛け、計算して捨てる名前空間の解決を計画の中に作らない**：作ると使っていないオプションが記録に載り、使われない値で生成が止まる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「名前空間の既定」

##### 固定 infra の可視性
- **固定 infra の可視性は層別の出力でだけ `public` にし、確かめは層ごとに別のアセンブリでコンパイルする**：`internal` のままだと別の層の生成物が参照できずビルドエラーになり、1 つのアセンブリのコンパイルではそれが見えない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「固定 infra の可視性」

#### 出力先のサブフォルダ
- **`CodeSubdirectory` は名前空間に追随せず、合流点は `GeneratedFilePlanner.Plan` の出口 1 箇所**：非分割で素通りするか、手書き partial が `.Generated.` 名前空間になる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「出力先のサブフォルダ」

#### HTTP クライアントのバケット分離
- **HTTP クライアントは独立したバケット Http へ分け、名前空間は契約と同じ `{RepositoryNamespace}` に据え置く**：サブ名前空間にすると、型の完全名と、分割しない出力まで壊れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「HTTP クライアントのバケット分離」

### ランタイム配布
- **ランタイム配布は 7 パッケージ（`QuickER.Runtime` / `.SqlServer` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.AspNetCore` / `.Sync`）と分割生成が 1:1 対称**：パッケージの型集合と Runtime 系ファイルがずれる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「ランタイム配布」

#### 7 パッケージ
- **ランタイムのパッケージの ADO 依存は方言別に排他で、DI 登録の拡張はパッケージに入れず生成側に出す。パッケージ用ソースはテンプレートから書き出し、手で編集しない**：DI 登録はエンティティごとの登録を含み、スキーマに依るため。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「7 パッケージ」

#### 分割生成のファイル構成
- **分割生成の Runtime 系のファイルは対応するパッケージと同じ型だけを持ち、スキーマに依存する物は `Repositories*` 系と `RemoteServer.g.cs` に置く。照合は、機能で出し分ける部品を有効にした構成で行う**：既定の構成だけで照らすと、出し分ける部品の食い違いが赤にならない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「分割生成のファイル構成」

#### 併用の可否
- **インメモリと EF Core の生成はパッケージ参照モードと併用でき、`QuickErDbContext` に依る物は常に生成側に出す。EF Core パッケージの `EntitySaveMetadata` は SQL 文のメンバーを持たない縮小版**：EF Core の固定部をパッケージへ切り出せるのは、具象の DbContext への依存が生成側だけに残るため。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「併用の可否」

### リモート契約生成
- **リモート契約生成は契約が無い構成を生成時エラーで止める**：診断ゼロで何も生成されない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「リモート契約生成」

### DB アクセスの排他と単独出力
- **QuickER 版 Repository と EF Core は排他の単独出力で、ADO 依存が方言間・EF Core 単独に漏れない**：→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「DB アクセスの排他と単独出力」

### Repository を作れる表が無い図
- **固定 infra は図の主キーの形に依らずオプションだけで出し、DI の登録のローカル関数は Repository があるときだけ出す**：主キーが 1 列の表が無い図で共通契約だけが抜け、生成の診断がエラー 0 のまま QuickER 版・EF Core 版・インメモリのどれもコンパイルできない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「Repository を作れる表が無い図」

### 主キーの列の NULL 許容
- **C# 生成は主キーの列を図の NULL 許容に依らず NOT NULL とみなす（判定は Model の `ColumnNullability.AllowsNull`、読み替えは生成の入口の 1 か所）**：外すと同期の記述子がコンパイルできず（CS0266 / CS8603）、インメモリのシードが既定の構成で起動時に投げる。どちらも診断はエラー 0。→ `src/QuickER.CodeGen.CSharp/CLAUDE.columns.md`「主キーの列の NULL 許容」

### 生成コードのヘッダー
- **生成 `.g.cs` のヘッダー（版・内容ハッシュ）は生成サービスの 1 箇所で刻み、正規化は `GeneratedContentHash` だけが持つ**：生成直後のファイルが「手編集」と判定される。→ `src/QuickER.CodeGen.CSharp/CLAUDE.output.md`「生成コードのヘッダー」

### EditModel と Mapper の生成

#### 新しい行の空の値
- **新しい行の EditModel は値オブジェクトでない列の空文字列・空バイト配列を未入力として読む**：空欄の新しい行が必須チェックを素通りする。→ `src/QuickER.CodeGen.CSharp/CLAUDE.edit-model.md`「EditModel と Mapper の生成」「新しい行の空の値」

#### Mapper の 4 分岐の Value
- **Mapper の 4 分岐は値型のとき `.Value` で取り出す（参照型へ広げない）**：CS0266 でコンパイルできない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.edit-model.md`「Mapper の 4 分岐の Value」

#### 配列列と inet の列
- **配列列と inet の列は EditModel・Mapper・VO に載せない（`IsExcludedFromEditModel`）**：既定の構成で CS0029、VO の等値が参照比較になる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.edit-model.md`「配列列と inet の列」

#### 列のインターフェイス（I{表}Columns）
- **EditModel を生成するとき表ごとに出す `I{表}Columns` は EditModel に載る列だけを持ち、Entity は NOT NULL の値型の列だけを公開でなく `[Column]` の無い明示的な実装で満たす**：公開か `[Column]` 付きにすると EF Core・JSON・ランタイムの列の集合に同じ列が 2 つ入る。名前は型の名簿に入り、ほかの表の型とぶつかれば構成に依らず断る。→ `src/QuickER.CodeGen.CSharp/CLAUDE.edit-model.md`「列のインターフェイス（I{表}Columns）」

### インメモリのシード値
- **インメモリのシード値は列の型でなく役割から作り、主キーが 1 列でない表とそれを直接・間接に参照する表には入れない**：一意制約が重複したストアができて更新が必ず失敗し、複合主キーの表で既定の `AddGeneratedInMemoryRepositories()` が起動時に投げる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.edit-model.md`「インメモリのシード値」

### GuidKey 値オブジェクトの長さ検証
- **GuidKey 値オブジェクトの長さ検証は素通しした MaxLength が駆動し、36 未満は Warning（Error にしない）**：検証がスタックから消える。→ `src/QuickER.CodeGen.CSharp/CLAUDE.edit-model.md`「GuidKey 値オブジェクトの長さ検証」

### 生成型名・メンバー名のぶつかり

#### 型名の名簿
- **生成型名の名簿は実際の出力と一致し続ける**：DTO の型名がコンパイルできない出力になる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「生成型名・メンバー名のぶつかり」「型名の名簿」

#### 型名のぶつかりを生成時に止める
- **テーブル・列から決まる型名のぶつかりは `GeneratedTypeNames.Analyze` が名指しで止める（型名は Ordinal・ルート名だけ大小無視。表から作る名前は、総称型しか無い固定の名前とは重なってよい）**：→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「型名のぶつかりを生成時に止める」

#### 名前の入力の判定
- **手で入力した名前を受け付けるかは `NameInputRules` だけが決め、対象 DBMS と生成の設定に依らず、入力した名前が関わる理由だけを返す**：入口ごとに写すと画面とツールで断る名前が割れ、関わらない理由まで返すと、取り込んだ図の表を 1 つも直せない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`「名前の入力の判定（NameInputRules）」
- **生成クラスのメンバー名の列挙は `GeneratedMemberNames` の 1 か所で、生成器の検査と名前の入力の判定が通す（入力の判定は条件つきのメンバーを全部「あり」とみなす）**：写すとテンプレートへメンバーを足したときに片方だけが取り残され、入力で通した名前を生成が断る。→ `src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`「図のぶつかりの集め方（GeneratedNameConflicts）」
- **名前を入力する入口（画面の欄 4 つ・検索の置換・ツールの引数 6 つ）はどれも同じ判定を通して同じ理由・同じ文で断り、判定を通さない `Apply*` を呼ぶのは理由つきの一覧だけ**：入口を足して通し忘れると、そこからだけ使えない名前が図へ入る。→ `src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`「入口」
- **リレーションの操作が起こす名前のぶつかりは断らず、その操作で新しくできたものだけを知らせる**：前からあったものまで知らせると、取り込んだ図の編集のたびに同じ文が出て、新しいぶつかりが埋もれる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`「リレーションが起こすぶつかりの知らせ（RelationshipNameNotes）」

#### docs の生成が断る名前の表
- **docs の「生成が断る名前」の 2 つの表は、名前を置いた図を生成へ流して出た診断と一致し、断る条件（同期・一意制約・子テーブルなど）も同じ**：断る名前か条件を変えて表を直さないと、使える名前を避けさせるか、使えない名前を付けさせる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「docs の生成が断る名前の表」

#### 名前空間の分かれる出力に書く図の型
- **`using` で取り込んで書く射影の結果型と、説明書の変換の表の型は `ImportedTypeNames` を通し、型を宣言する名前空間の外でだけ `global::` で修飾する**：単純名で書くと、結果型 `Version` や値オブジェクト `JsonValue` が標準ライブラリの型と重なり、分けた出力だけが診断 0 のままコンパイルできない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「名前空間の分かれる出力に書く図の型（ImportedTypeNames）」

#### 図から決まる型と同じ名前の名前空間
- **図から決まる型の名前が出力の名前空間とぶつかり、修飾しても直らない形だけを生成が断る。修飾と断る判定は `NamespaceLookup` を共有する**：別々に書くと、修飾もせず断りもしない形が診断 0 のままコンパイルできず、広く断るとコンパイルできる名前空間を使えなくする。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「図から決まる型と同じ名前の名前空間」

#### 修飾名は global:: から書く
- **生成コードの修飾名（`System.`・`Microsoft.`・`QuickER.`）は、using・`cref`・型マッパーの型名も含めて `global::` から書く**：付けないと、利用者の名前空間の途中の語 `System` や同じ名前の結果型に当たり、診断 0 のままコンパイルできない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「修飾名は global:: から書く」

#### エンティティのメンバー名の大文字小文字
- **メンバー名の大文字小文字だけの違いは構成に依らず生成時エラー**：JSON の設定が大小無視のため実行時に型の情報が組めない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「エンティティのメンバー名の大文字小文字」
- **基底のメンバーと同じ名前になる列・ナビゲーションは、断らず名前も変えずに `new` か `#pragma` を付けて宣言し、基底のメンバーは基底の型を通して読み、反射は名前だけで引かず、EF Core の `Ignore` は表ごとに決める（`RowState` だけは生成時エラー）**：派生の型で読むと列 `is_added` の値で行の状態を判定して保存が黙って違う結果になり、名前だけで引くと実行時に `AmbiguousMatchException`、`Ignore` を全部の表へ出すとその列が保存されない。→ `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md`「基底のメンバーと同じ名前の宣言」

#### 同期の記述子の一覧のメンバー名
- **同期を生成するとき、表の記述子のプロパティ名（リポジトリ名）が `GeneratedSyncTables` の固定のメンバー（`All`）か object から継ぐメンバーと同じになる表は生成時エラーで名指しする**：診断 0 のまま、表 `all`・`alls` は CS0102 でコンパイルできず、`to_string` などは CS0108 の警告を出す。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「同期の記述子の一覧のメンバー名」

#### 式に書く型の名前
- **図の名前のメンバーを持つクラス（エンティティ・EditModel・`GeneratedSyncTables`）の式に書く型の名前は `ExpressionTypeNames` を通し、同じ名前のメンバーがあるときだけ `global::` で修飾する**：単純名で書くと、列 `convert`・表 `guid` がある図で型でなくメンバーに束縛され、診断 0 のままコンパイルできない。いつも修飾すると、ぶつからない図の生成物まで変わる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「式に書く型の名前（ExpressionTypeNames）」

#### DbSet と表示名のぶつかり
- **DbSet の名前が重なる表は 1 つだけが元の名前を使い、ほかは `{エンティティのクラス名}Set` にして警告で名指しする。どれが使うかは図の並びでなく表の名前で決め、重ならない表の名前は変えない**：断らずに放ると CS0102 になり、並びで決めると並べ替えただけで利用者のコードが壊れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「DbSet の名前」
- **ナビゲーションの名前が `GetDisplayName` と同じ EditModel は、そのヘルパを出す構成でだけ表示名の仕組みを省いて警告する**：省かないと CS0102 でコンパイルできず、いつも見ると、何も変わらない値オブジェクトの構成で誤った警告が出る。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「EditModel の表示名の仕組みの省略」

#### 結果型のフィールドが隠す object のメンバー
- **射影の結果型のフィールドが object のメンバー（`ToString`・`Equals` など）と同じ名前なら、断らずに `new` を付けて宣言する**：付けないと警告 CS0108 が出て、警告をエラーにするプロジェクトでビルドが止まる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「結果型のフィールドが隠す object のメンバー」

#### ナビゲーション名と外部キーの重複
- **ナビゲーション名は重なるときだけ役割名へ付け直し（自己参照の親参照はいつも外部キーの列の役割名で、重なるときだけ表の単数形を足す）、同じ列ペアの外部キー重複は生成前に止める**：付け直す範囲を広げると、利用者のコードが使っている名前が変わる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「ナビゲーション名と外部キーの重複」

### 同期の対象の判定
- **同期の支援の生成が同期する表は `IsSyncEligibleTable` の 1 つで決め（主キーが 1 列・スキーマ修飾でない・図の同期の対象にしない印が無い）、印の表は記述子もトリガーも持たないが参照元には数え、同期する表が DB の外部キーで印の表を参照すれば Warning で名指しする**：判定を写すと記述子の無い表を数えて検査が通り、同期の無い生成物ができる。参照元に数えないと、洗い替えが範囲の外の行を巻き添えで消す。→ `src/QuickER.CodeGen.CSharp/CLAUDE.relations.md`「同期の対象の判定」

### 同期の主キーの型
- **同期する表の主キーは、キーのテキスト形を持つ型（`HasSyncKeyText` の一覧）だけを受け、配列・`IPAddress`・`IPNetwork` は生成時エラーで名指しする**：既定の腕へ流すと、診断がエラー 0 のまま記述子がコンパイルできない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.relations.md`「同期の主キーの型」

### グラフ保存が辿る子と論理の制約の印
- **グラフ保存が辿る子かは `NavigationInfo.IsGraphSaveChild` の 1 か所だけが決め（属性の `Cascade`・EditModel・`IncludeGraph()` の閉包・OpenAPI の子が読む）、型付き `ParentModel` が数える親はその親の側の `IsGraphSaveParent` で決め、論理の制約は属性の `IsLogical = true` で書き、C# リバースは両方の印をリテラルだけから読み戻す**：写すと EditModel が保存しない子を編集できるように見せるか、`IncludeGraph()` が保存しない子を読み、印のある親を数えると所有する親とマスタ参照を持つ子に型付き版が出ず、リバースが印を落とすと取り込み直すたびに印が消える。→ `src/QuickER.CodeGen.CSharp/CLAUDE.relations.md`「グラフ保存が辿る子と論理の制約の印」

### 参照チェックが数える外部キー
- **参照チェック（`CheckReferencesAsync`）が数える外部キーは `ReferenceCheckForeignKeys.Resolve` の 1 か所で決め、4 実装先で同じ答えを出せない外部キー（子の主キーが 1 列でない・列の C# の型が違う）は外して警告で名指しし、親の値に NULL を含む外部キーは照会しない**：写すと記述子と警告が数える集合と食い違い、NULL の子を数えると実装先ごとに答えが割れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.relations.md`「参照チェックが数える外部キー」

### 名前・型文字列の信頼境界（C# 生成側）
- **文字列リテラルへ書く規則の正本は `GeneratedLiteralText`、XmlDoc の名前は専用の `*XmlDoc` フィールドで XML エスケープする**：リテラル・XmlDoc 経由でコード注入や行またぎが起きる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「名前・型文字列の信頼境界（C# 生成側）」

#### C# リテラルのエスケープ
- **名前と説明の改行の畳み込みは、`ReplaceLineEndings` が改行にする文字の全部（FF・NEL・U+2028・U+2029 を含む）を対象にする**：C# の言語仕様の改行だけに絞ると、描画の後で FF が実際の改行になり、説明 1 つで XmlDoc とリテラルが行をまたぐ。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「C# リテラルのエスケープ」

#### 文字列リテラルへ書く規則の正本
- **生成コードの文字列リテラルに生のまま書けない文字は `GeneratedLiteralText` の 1 か所で決め、対になっていないサロゲートは `\uXXXX` で書く**：写すと 1 か所だけ取り残され、サロゲートを生のまま書くと UTF-8 のファイルで U+FFFD に化けて、比べる値や列名が図と黙って食い違う。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「文字列リテラルへ書く規則の正本」

#### XmlDoc の名前
- **XmlDoc に載る名前は C# リテラル用のエスケープを流用せずに XML エスケープし、ナビゲーションの固定文は `_00` の 2 つの関数だけに書く**：流用すると `<` が残って CS1570 になり、生のまま流すと U+2028 で `///` の行を抜けて任意の C# を注入できる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「XmlDoc の名前」

#### 名前の制御文字の生成前診断
- **表・列・制約の名前の改行・制御文字は、生成の前に Model の `NameControlCharacters` で判定して断り、説明は断らない（改行が正当）**：判定の写しを置くと、Provider とツールの入口と断る文字が食い違う。→ `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`「名前の制御文字の生成前診断」
