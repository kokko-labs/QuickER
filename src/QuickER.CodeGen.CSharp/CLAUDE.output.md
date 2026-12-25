# QuickER.CodeGen.CSharp の詳細：出力の分け方とパッケージ

索引は `src/QuickER.CodeGen.CSharp/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## DB 非依存

- 型解決（DB 型→C# 型）はプロバイダ側の責務。CodeGen.CSharp は解決済みの `CSharpTypeInfo` の辞書を入力に受け取る
- この契約のため Provider は CodeGen.CSharp をプロジェクト参照する。Scriban が上位層の依存クロージャへ推移的に乗るが、Provider 自身は Scriban の型を使わない
- `CSharpTypeInfo` を中立アセンブリへ分離して参照を切る案は検討のうえ見送り
  - 実利が「`IncludeCodeGenModules=false` 構成から Scriban.dll が 1 本消える」だけで、契約 1 型のためのアセンブリ新設は投機的な間接層

## 生成の単発オプションのケース

- 単発オプションのケース（`CodegenCaseTests` の行 `compile-single-option-*`）は、行ごとに「そのオプションを既定へ戻した比較用のオプション」と図を持つ
  - 関係 OptionEffect が、同じ図の比較用の生成物と同じなら赤にする（空振りの検査）
  - GuidKey の行は文字列の主キーの表・その列を列名の違う外部キーで持つ子・2 つの列への完全一致と部分一致のクエリを持つ `CompileDiagrams.StringKey` を使う
    - 主キーがすべて int の図では GuidKey の値オブジェクトが 1 つも出ず、空振りになる
    - 部分一致の 2 本が警告で飛ばされることは同じ行の診断の期待が、GuidKey の値オブジェクト・外部キーの型の共有・飛ばしたメソッドが出ないことは `CodegenCaseTests` の行 `code-guid-key-value-object-shared-by-foreign-key` が宣言のシンボルで表明する
  - 対照（同じオプションで生成し直した生成物とは同じ）も関係 OptionEffect が見る。mutation 実証済み
- 生成コードの Roslyn コンパイル検証（`CodegenCaseTests` の行 `compile-*`）は Docker 不要で常時実行される

## 層別フォルダ出力と出力先

### 層別フォルダ出力（LayeredOutput）

分割生成のファイルを DDD 風の層フォルダへ振り分ける bool オプション（既定 false）。CLI `--layered-output` ＋層フォルダ 4 フラグ、GUI「層別フォルダへ振り分けて出力する」チェック＋パス 4 欄。

- ON は `SplitFilesByCategory` を自動含意する。生成側の分割判定は `CodeGenerationOptions.EffectiveSplitFilesByCategory` に一本化する
  - GUI のサーバー欄はリモートサービス ON のときだけ表示する。含意は両方向で、ラジオは常時操作可（「1 ファイルにまとめる」を選ぶと層別チェックが外れる）
- バケット→層の対応は固定
  - domain：Entity / VO / 契約 `Repositories.g.cs` / インライン時の `Runtime.g.cs`
    - 契約は DDD のポートとして domain に置く。EditModel→契約依存が「プレゼン→ドメイン」参照に収まり、Runtime コア同居はパッケージモードで domain csproj が QuickER.Runtime を参照する構造と対称
  - presentation：EditModel / Mapper
  - infrastructure：方言実装 / EntityFrameworkCore / InMemory / Sync / Http と、対応する `Runtime.{...}` 固定 infra
  - server：`RemoteServer.g.cs` ＋ `Runtime.AspNetCore.g.cs`（FrameworkReference 制約で通常のクラスライブラリにできない）
  - `*.g.md` は out_dir 直下（どの csproj にも属さない）
- 参照方向は presentation→domain←infrastructure←server
- 層判定の正本は `GeneratedFilePlanner.LayerOf`。Buckets ＋ ContractOnly ＋ MultiDialect から導出する
  - ContractOnly 単独では、EF Core / インメモリ単独構成の契約ファイルが方言実装レイアウトを通らず ContractOnly=false で出るため誤分類する。MultiDialect 条件が必須
- フォルダは層単位の相対パス 4 オプション（`DomainLayerDirectory` など。既定 Domain / Presentation / Infrastructure / Server。複数階層可：`MyApp.Domain/Generated`。空白は既定へフォールバック）
  - 検証は生成前診断と `GeneratedFileWriter` の防御が `LayerDirectoryValidator`（判定の正本は `PathSegments.CheckRelativePath`）を共有する。診断は使われる層のみ（Plan から導出）
- モード切替で旧位置のファイルは削除しない（docs 明記）
- サンプル（`ec-order` / `ec-order-remote`）は層別出力を使わず、`--out` を `Generated/` へ向ける従来構成のまま

#### 名前空間の既定

- 名前空間の既定は層フォルダに追従する
  - 層ルート＝フォルダパスの `/` → `.` 変換（`LayerNamespaceRoot`。`MyApp.Domain/Generated` → `MyApp.Domain.Generated`）
  - 各バケットは `{層ルート}.{DefaultSuffix}`：domain は `.Entities` / `.ValueObjects` / `.Repositories` / `.Runtime`、presentation は `.EditModels` / `.Mappers`、server は `.RemoteServer` / `.AspNetCore`
  - インフラ層は固定 infra と per-entity を系統ごとに同一サブ名前空間へ統合する（`{I}.SqlServer` ＝ `Runtime.SqlServer.g.cs` ＋ `Repositories.SqlServer.g.cs`）
    - 方言間は SqlExecutor / EntitySaveMetadata などの同名型があるため、単一名前空間化は構造的に不可
  - `RootNamespace` は導出既定に現れない。明示の名前空間オプションは常に最優先
- 名前空間として成立しないフォルダは、その層で導出が実際に使われる場合のみ診断エラーにする（全バケット明示指定なら許容）
  - 判定は、計画が名前空間を決めた出所の記録 `GeneratedFilePlanner.UsedNamespaceSources` から行う。名前空間オプションの検証も同じ記録から「使われる値だけ」を検証する
  - パッケージ参照モードの `RuntimeNamespace`・層別出力の `RootNamespace` は検証しない
  - **計画の中で計算して捨てる名前空間の解決を作らない**。作ると使っていないオプションが記録に載り、使われない値で生成が止まる（通常分割の EF Core / インメモリ / 同期 / HTTP は `ResolveNamespace` を通さず契約の名前空間から組み立てる）
- ガード：`CodegenCaseTests` の行 `relation-unused-invalid-namespace-package-runtime` / `relation-unused-invalid-namespace-layered-root` / `relation-unused-invalid-namespace-split-all-explicit-root`（不正でも使われない値は、正しい値を入れた生成物と全ファイル・診断が同じ）・`CodegenCaseTests` の行 `diag-invalid-used-namespace-inline-runtime` / `diag-invalid-used-namespace-split-root-fallback` / `diag-invalid-used-namespace-split-remote-server-root`・`CodegenCaseTests` の行 `diag-layered-folder-not-namespace` / `diag-layered-folder-not-namespace-allowed-when-all-explicit` / `diag-layered-invalid-layer-directory` / `diag-layered-invalid-layer-directory-layered-off` / `diag-layered-unused-server-layer-directory`。mutation 実証済み

#### 固定 infra の可視性

- 固定 infra の可視性は層別出力で `public` にする
  - 多アセンブリ配置では `internal` な Owner / OwnerModel・IncludeNode・CascadeNavigation などを別層の生成物が参照できず、ビルドエラーになる
  - 既存の `infra_visibility` テンプレート変数を `LayeredOutput ? "public" : "internal"` で切り替える。パッケージ配布と同一規則（同じ型は QuickER.Runtime で既に public）
  - `InternalsVisibleTo` の生成は採らない（アセンブリ名を確実に知り得ない）。型の層移動も成立しない（IncludeNode / CascadeNavigation は domain 側の SqlQuery / EntityGraphSaver 自身が参照する）
- 不変条件：層分けの ON / OFF で、スキーマ依存ファイルは namespace 宣言・using 行と、固定 infra と同じ規則で可視性を切り替える型（`{Repository}UniquenessConstraints`・`{Repository}ReferenceChecks`）の可視性以外が一致し、Runtime 系はさらに可視性だけが違う。非層別モードの出力はバイト不変
  - ガード：`CodegenCaseTests` の行 `relation-layered-vs-split-order`・`CodegenSuccessMatrixTests`（層別の行の関係 LayeredVsSplit）・`LayeredOutputTests`。`.g.md` のファイル一覧表は導出後の実名前空間を載せる
- 多アセンブリ検証：生成物を層ごとに別 Roslyn コンパイルし、参照グラフ（Infrastructure→Domain・Presentation→Domain・Server→Domain+Infrastructure）で組む 4 プロジェクト分割のコンパイル（`CodegenCaseTests` の行 `compile-layered-projects-*`）。mutation 実証済み
  - 単一コンパイルでは internal が見えて、境界越えを検出できない（1 アセンブリでしか出ない崩れは `CodegenCaseTests` の行 `compile-layered-one-assembly-*` が見る）

### 出力先のサブフォルダ

- `ApiDocsSubdirectory`：`*.g.md` を `docs/` などのサブフォルダへ移す汎用オプション（CLI `--api-docs-subdir`／GUI「出力先サブフォルダ」欄＝GenerateApiDocs 連動）
  - 層別に依らず全出力モードで有効。検証は `LayerDirectoryValidator` を共有する。エラー文言の resx キーは `CodeGen_Error_InvalidOutputSubdirectory`
- `CodeSubdirectory`：`.g.cs` を層フォルダ／出力ディレクトリのさらに 1 段下へ出す相対パス（既定 null＝オプトイン。CLI `--code-subdir`／GUI「出力先」カードの出力先パス直下の行。出力モード・層別に依らず常時表示）
  - 層別・分割・非分割の全出力モードで有効。生成コードと手書きコードを同一 csproj 内で分けるためのもの（SDK 形式は `**/*.cs` を暗黙 glob するため csproj の変更は不要）
  - **名前空間には追随しない**。追随させると、手書き partial が `.Generated.` 名前空間を名乗る羽目になる
    - `ResolveLayerDirectory`（`LayerNamespaceRoot` が読む）へ混ぜない。合流点は `GeneratedFilePlanner.Plan` の出口 1 箇所（内部は `PlanCore` ＋ `ApplyOutputDirectories`）だけ
    - 非分割は `PlanCore` が早期 return するため、分割パス末尾で付与すると素通りする
    - 名前空間へ出ないので識別子の検証は課さない（`generated-code` も可。「名前空間導出に実際に使われる値だけ検証する」の帰結）
  - `.g.md` は追随しない。置き場の正本は `ApiDocsSubdirectory` だけで、暗黙のフォールバックを作らない
  - 検証は `LayerDirectoryValidator` を共有し、出力モードに依らず効く
  - 不変条件：サブフォルダの有無で生成テキストはバイト不変（配置だけが変わる）。ガード：`CodegenCaseTests` の行 `relation-code-subdirectory-layered`・`CodegenConfig/Cases` の行 `compile-layered-*`・`CSharpCodeGenerationServiceTests`・`CodeSubdirectoryTests`。mutation 実証済み

### HTTP クライアントのバケット分離

- `Http{Entity}RemoteRepository`・`AddGeneratedHttpRemoteRepositories`・OwnedHttpClient は、契約ファイルから独立したバケット Http（テンプレートガード `render_http_client`）へ常時分離する
  - 分割時は `Repositories.Http.g.cs`（層分けでは infrastructure 行き）。非分割時は従来位置に同居し、出力はバイト不変
- 名前空間は契約と同一の `{RepositoryNamespace}` に据え置く
  - EfCore などの導出サブバケットとは意図的に別規則。サブ名前空間にすると、型 FQN と非分割出力まで破壊される
- 契約ファイルの HTTP 系 using は、`GeneratedFileUsings` の Repository ケースの `spec.EmitSharedInfra` ゲートで落とす（固定 infra を持つ Runtime.g.cs・非分割本体・パッケージソースのコアは従来どおり保持）
- クライアント固定基底（`HttpRemoteRepositoryCore` / RemoteJson）は Runtime コアに在る

## ランタイム配布

生成コードのスキーマ非依存な固定コード（ランタイム）は、既定でインライン出力する（自己完結・依存最小）。`UseRuntimePackages`（CLI `--use-runtime-packages`／GUI チェックボックス）で固定コードを出力せず、NuGet パッケージへの参照で賄うモードに切り替わる。

### 7 パッケージ

| パッケージ | 中身 | 依存 |
| --- | --- | --- |
| `QuickER.Runtime` | 共通基盤＋方言中立契約 | なし |
| `QuickER.Runtime.SqlServer` | SQL Server のエンジン | ADO（Microsoft.Data.SqlClient） |
| `QuickER.Runtime.Sqlite` | SQLite のエンジン | ADO。SQLite の版をそろえる SQLitePCLRaw 3.0 系をピン |
| `QuickER.Runtime.EntityFrameworkCore` | EF Core 共通部品 | EF Core Relational。ADO なし。DI 登録拡張なし |
| `QuickER.Runtime.InMemory` | インメモリ基盤 | BCL のみ（Core への ProjectReference だけ） |
| `QuickER.Runtime.AspNetCore` | リモートサーバーの固定エンジン | PackageReference ゼロ＋ `Microsoft.AspNetCore.App` の FrameworkReference のみ |
| `QuickER.Runtime.Sync` | 双方向同期エンジン | BCL のみ（Core への ProjectReference だけ） |

- ADO 依存は方言別に排他
- 依存集合の完全一致のガードは `src/QuickER.Runtime/CLAUDE.md` を見る
- DI 登録拡張（`AddGenerated*Repositories`）はエンティティ別登録を含むスキーマ依存物なので、常に生成側に出す（パッケージには入れない）
- パッケージ用ソース（`src/QuickER.Runtime*/Runtime*.g.cs`・7 本）の正本は Scriban テンプレート
  - `RuntimePackageSourceRenderer` が「空図＋全機能 ON＋固定名前空間＋internal→public」でレンダリングしたものをチェックインする。**手編集禁止**
- PackageReference の届け方は「案内のみ」（生成ヘッダ＋ダイアログ／CLI 出力。csproj には触らない）
  - バージョンはロックステップ（`Directory.Build.props` の `VersionPrefix` ＝パッケージ版＝ツール版）。案内の版解決は `RuntimePackages.ResolveGuidanceVersion`
  - 公開は `.github/workflows/publish.yml`（workflow_dispatch・dry_run 既定 true・認証は Trusted Publishing＝GitHub OIDC の一時キー）

### 分割生成のファイル構成

- 分割生成（`SplitFilesByCategory`）のファイル構成はパッケージと 1:1 対称にする
  - 固定ランタイムは `Runtime.g.cs`（`{Runtime}`）／`Runtime.SqlServer.g.cs`・`Runtime.Sqlite.g.cs`（`{Runtime}.{方言}`）／`Runtime.EntityFrameworkCore.g.cs`／`Runtime.InMemory.g.cs`／`Runtime.AspNetCore.g.cs`／`Runtime.Sync.g.cs` の 7 系統
  - `Repositories*` 系（＋ `RemoteServer.g.cs`）は、per-entity の契約・実装・DI 登録・DbContext・per-entity エンドポイントなどスキーマ依存物だけにする
  - 命名は「ファイル名・名前空間サフィックス＝パッケージ名サフィックス」の単一規則。EfCore 略記は使わない
  - C# の型名は別軸で不変：`EfCore{Entity}Repository`・`QuickErDbContext`・`AddGeneratedEfCoreRepositories`
  - Runtime 系は有効にした機能の分だけ出る。方言ファイルは QuickER 版 Repository 生成時、EF Core / InMemory / AspNetCore / Sync は各オプション（`GenerateEfCoreRepositories` / `GenerateInMemoryRepositories` / `GenerateRemoteServices` / `GenerateSyncSupport`）が有効なとき
  - 機能で出し分ける固定の部品は、ほかの系統のファイルの中にも出る。SQLite の方言エンジンの `ObservedSqlConnectionFactory` と `SqliteLocalRowStore` は `sync_support || runtime_package_export` のときだけ `Runtime.Sqlite.g.cs` に出る（`GenerateSyncSupport` を切った構成の出力には無い）。その契約 `ILocalRowStore` も同じ条件で `Runtime.g.cs`（Core）に出る。
  - 型の集合の行（`relation-runtime-type-set-*`）は、そうした部品を有効にした構成（HTTP・同期）で照らす。既定の構成だけで照らすと、出し分ける部品の宣言がパッケージの型の集合と食い違っても赤にならない。行 `relation-runtime-type-set-split-multi-dialect` は `GenerateSyncSupport = true` で、出た Runtime 系のファイルを全部名指しする。
- `UseRuntimePackages` の意味は「Runtime 系ファイルを 1 本も出さず、生成コードの using が固定パッケージ名前空間（`QuickER.Runtime*`）を指す」だけ。`Repositories*` 系はモードの on / off で内容が変わらない
  - ガード：`CodegenCaseTests` の行 `relation-runtime-type-set-*`（Runtime 系ファイルの型集合＝対応パッケージの型集合）・`CodegenCaseTests` の行 `code-split-runtime-files-hold-no-schema-dependent-types`（Runtime 系にスキーマ依存型が混ざらない）・`CodegenCaseTests` の行 `code-split-sync-fixed-engine-and-per-entity-code`（同期の固定部と表ごとのコードの分割）・`CodegenCaseTests` の行 `relation-runtime-packages-split-multi-dialect`（スキーマ依存ファイルはモード間で同一）・`CodegenCaseTests` の行 `files-split-runtime-packages-no-fixed-runtime-file`（パッケージモードで Runtime 系が 1 本も出ない）

### 併用の可否

- インメモリ Repository（`GenerateInMemoryRepositories`）はパッケージ参照モードと併用できる
- EF Core 生成（`GenerateEfCoreRepositories`）もパッケージ参照モードと併用できる
  - EF Core 固定 infra を `TContext : DbContext` ジェネリックにしたため、具象 `QuickErDbContext` への依存が生成側（DI 登録・エンティティ別実装）だけに残り、EF Core エンジンをパッケージへ切り出せる
  - パッケージモードでも `QuickErDbContext`・Fluent 構成・`EfCore{Entity}Repository`・`AddGeneratedEfCoreRepositories` は常に生成側に出力する
  - EF Core パッケージの EntitySaveMetadata は縮小版。方言クォートを焼き込んだ SQL 文メンバー（`TableName` / `*Sql`）は QuickER 版 Repository コンテキスト（`repositories`）に限ってガードし、持たない
  - マルチターゲット × EF Core の排他は別の理由（契約の型同一性）で残る

## リモート契約生成

`GenerateRemoteContracts`（CLI `--generate-remote-contracts`／GUI「リモート対応」チェック＝DB アクセス配下、「なし」のときは非表示）は、リモート操作用インターフェイス `I{Entity}RemoteRepository` を追加生成する bool オプション（既定 false）。

- ランタイム共通部は、オプションに依らず常時出力する基底分割
  - `IRemoteRepositoryCore<TEntity, TKey>`（CRUD ＋ Save×2 ＋ `CheckUniquenessAsync`＝ネットワーク境界を越えられる操作）← `IRepositoryCore`（＋ `Query()`・生 SQL 3 種・BulkInsert）
  - per-entity 契約が名指しするのは拡張シムの `IRemoteRepository<,>` / `IRepository<,>`。既存の利用コードは変更なしでコンパイルできる
- ON のとき `I{Entity}RemoteRepository`（拡張シム `IRemoteRepository` 継承＋名前付きクエリ全部。Dsl / Sql / Manual ともシグネチャはリモート可能）が追加される
  - 既存の `I{Entity}Repository` は、それと拡張シム `IRepository` を継承する全機能面のまま。純粋に追加的で、ON にしても既存コードは壊れない
- 実装クラス・DI 実装登録は従来どおり全機能面基準。間仕切りはインターフェイス水準だけでエンジンに分岐はない。リモート面は同一インスタンスへの転送として追加登録する（keyed 版も同様）
- EF Core・InMemory・マルチターゲット・`UseRuntimePackages` と直交する
- リモート面だけに依存したコードは、実体を Web サービス経由の実装（リモートサービス生成）へ差し替えてもコンパイル時に安全
- **Repository 契約（QuickER 版 / EF Core / インメモリ）が 1 つも無い構成でのリモート指定は生成時エラー**（`CodeGen_Error_RemoteRequiresContract`）
  - リモート面は契約を拡張する形でしか出ないため、止めないと診断ゼロで何も生成されない
  - GUI はチェック欄ごと隠し、非表示時は保存値も落とす。踏むのは CLI / MCP / 手書き config
- リモートサービス生成（HTTP + JSON のクライアント／サーバー実装）の振る舞いは `src/QuickER.Runtime.AspNetCore/CLAUDE.md` を見る
- ガード：`RemoteContractRuntimeTests`（CI 常時実行）

## DB アクセスの排他と単独出力

- Repository バケットは「共通契約」（`GenerateRepositories || GenerateEfCoreRepositories` で出力）と「QuickER 版 Repository 実装」（`GenerateRepositories` 時のみ）に分割されている
  - `GenerateEfCoreRepositories` 単独の生成物には、QuickER 版 Repository 実装の ADO 依存（Microsoft.Data.SqlClient / Microsoft.Data.Sqlite）が一切出ない（ガードテストあり）
- QuickER 版 Repository は `RepositoryDialects` で方言を選ぶ多 DB 対応。未指定は既定 `sqlserver` の単一へフォールバックする
  - 未対応方言を含む指定は、`GenerateRepositories=true` なら検証エラー、`false` なら `sqlserver` へ丸ごとフォールバックする
    - CLI が `--repository-dialects` 未指定時に図の方言名を焼き込むため。これがないと、PostgreSQL / MySQL / Oracle の図で Repository 非生成の generate まで落ちる（GUI の空リスト時と同一出力）
  - `sqlserver` は Include の無い取得がプレーン SELECT・Include のある取得が FOR JSON。`sqlite` はプレーン SELECT ＋ IncludeLoader のマルチクエリ・LIMIT / OFFSET・strftime
  - 単一指定では片方言のみを出力し、方言間の ADO 依存も排他（ガードテスト双方向）
- `RepositoryDialects` に複数方言を指定するとマルチターゲット出力になる
  - 中立契約（`IRepository` / `I{Entity}Repository` / `ISqlExecutor` など）を `RepositoryNamespace` に 1 回、方言別実装を `.SqlServer` / `.Sqlite` の方言別 namespace に出力する
  - 分割時のファイルは `Repositories.g.cs` ＋ `Repositories.SqlServer.g.cs` など。いずれも per-entity 実装と DI だけで、方言エンジンの固定 infra は `Runtime.{方言}.g.cs` 側にある
- EF Core 実装（`GenerateEfCoreRepositories`）も分割時は同じ流儀で、`Repositories.EntityFrameworkCore.g.cs`・`{RepositoryNamespace}.EntityFrameworkCore` に出力する
  - 契約 namespace のサブ名前空間へ導出するのみで、個別の名前空間オプションは持たない。サフィックスはパッケージ名に揃えた `EntityFrameworkCore`
  - インメモリ実装も同流儀で `Repositories.InMemory.g.cs`・`{RepositoryNamespace}.InMemory`
- DI は方言別拡張＋ keyed 版（`AddGeneratedSqlServerRepositories` / `AddGeneratedSqliteRepositories`・`object? serviceKey` 付き）で、単一契約型を keyed 解決して同一プロセスで複数 DB へ書き分けられる
  - `ISqlExecutor` はリポジトリの省略可能な第 3 引数。非 keyed の DI 登録はコンストラクタ注入（`AddScoped`）に任せ、keyed 版だけが `GetKeyedService<ISqlExecutor>(key)` を明示的に渡す
  - 省略時は既定実装を組むので、手動 new は不変。EF Core 版も同型
    - 固定生成（`new SqlExecutor(connectionFactory)`）だと、DI へ登録したラッパー実装が生 SQL 経路に一切効かない
- マルチターゲット（実効方言 2 つ以上）と `GenerateEfCoreRepositories` は排他で、併用指定は診断エラーになる
- GUI の生成ダイアログは DB アクセスをラジオ 3 択（なし＝既定／QuickER 版 Repository／EF Core）で排他選択させる。両方 ON はパリティ検証用に CLI／オプション直指定でのみ可能
  - QuickER 版 Repository は常時選択可。対象 DB チェック群（SQL Server / SQLite）で選ぶ。既定は図の方言、未対応方言の図では空、最低 1 つ必須
- ガード：`MultiTargetRepositoryRuntimeTests`（Docker 依存の実 DB 結合）・`MultiTargetAdoSqliteRuntimeTests`（keyed 解決の型検証。CI 実行）

## Repository を作れる表が無い図

- 固定 infra（Repository の共通契約・方言エンジン・クエリ / インメモリ / EF Core の土台）はオプションとスペックだけで出し、図の表の主キーの形に依らない。`_04_RepositoryContractCore.scriban` の外側のゲートに `repository_classes` を入れない（パッケージ参照モードで固定 infra が常にパッケージにあるのと同じ形）
  - 入れると、主キーが 1 列の表が無い図（どの表も複合主キーか主キーなし）で部品 04 の契約（`ISqlExecutor`・`IRepositoryCore`・`ISaveHookRegistry` など）だけが抜ける。図に依らず出るほかの部品の土台（`_05` のクエリ・`_07`・`_08`・`GraphSaveOrder`）がそれを参照し、生成の診断はエラー 0 のまま、QuickER 版単独・EF Core 版・インメモリのどれでもコンパイルできない
- Repository を作る表の判定は `HasSinglePrimaryKey`（テンプレートでは `repository_classes`）だけ。表ごとの「Repository をスキップ」の警告は既存のまま
  - その表の名前付きクエリは生成されず、表の警告の直後にクエリごとの警告で名指しする（→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「Repository の無い表のクエリ」）
- DI の登録のローカル関数（`AddRepository` / `AddClient`。`_06` の 4 か所・`_07`・`_08`）は、Repository が 0 件だと使われず CS8321 になるので、既存の判定 `repository_classes.size > 0` のときだけ出す（リモート契約の形は `remote_contracts && repository_classes.size > 0`＝0 件なら else 側の空のループへ進む）
- `_03` の EditModel 基底の一意制約の照会（`repository_classes.size > 0 || runtime_package_export` のゲート）は、呼ぶ側の `ValidateUniquenessAsync` も主キーが 1 列の表にしか出ないので、そのまま残している
- ガード：`CodegenCaseTests` の行 `compile-composite-key-only-efcore` / `compile-composite-key-only-efcore-with-repositories`（コンパイル＋EF Core のモデルの主キーが実効順）・`compile-composite-key-only-all-surfaces`・`compile-composite-key-only-multitarget-split`・`compile-composite-key-only-packages`・`compile-keyless-only-all-surfaces`（どれもコンパイルのエラー 0・警告 0）。mutation 実証済み（04 のゲートを戻す・ローカル関数のゲートを 1 つずつ外す・主キーの期待を逆にする、の各回で赤）。網羅の配列の図の形の水準 `composite-only`・`keyless-only`（どの表も複合主キー・どの表も主キーなし）も同じ見逃しを拾う（04 のゲートと 6 か所のローカル関数のゲートの mutation をそれぞれ配列だけに当てると、どれも 3 行以上が赤。ただし引き金の組は キー × DB アクセス × リモート・方言の 3 因子で、配列の 3 因子の集まりに入っていないため、種に依らない決まった行も残す）

## 生成コードのヘッダー

生成 `.g.cs` のヘッダー（版の行・内容ハッシュの行）は、生成サービスの 1 箇所で描画・連結の後に刻む。正規化・計算・照合は `GeneratedContentHash` だけが持つ。

- 刻む場所を描画の途中（テンプレートや連結ヘッダー）へ移すと、その後の加工でハッシュが本文と食い違い、生成直後のファイルが「手で編集された」と判定される
- 正規化は「先頭コメント塊の版の行・ハッシュの行を除く→ BOM と空白を全除去→ `}` `)` `]` 直前の `,` を除去」
  - 版の行を除くのは、版上げでハッシュを変えないため
  - 末尾カンマを除くのは、CSharpier が複数行の初期化子へカンマを付け外しするため（実測：ヘッダーを外した実フィクスチャを整形すると、空白除去後の差は末尾カンマ 2 文字だけ。ヘッダー付きなら CSharpier は 1 バイトも触らない）
- 先頭コメント塊の範囲（コメント行と空白だけの行が続く範囲）は `IsLeadingBlockLine` 1 つを `Normalize` と `FindRecordedHash` が共有する
  - 空白だけの行で塊を打ち切ると、ヘッダーに空行を挟んだだけでハッシュ行を見失い、`NotStamped`（確認なしの上書き）へ倒れる。安全側と逆
  - ガード：`GeneratedContentHashTests` の「先頭のコメント塊に空行が挟まっても…」。mutation 実証済み
- ランタイムパッケージ用ソースは生成サービスを通らない（`RuntimePackageSourceRenderer` がレンダラーを直接呼ぶ）ので刻印されない。刻む処理をレンダラー側へ移すと、7 本すべてが版上げのたびに変わる
- 上書き前チェックは `GeneratedFileWriter.FindModifiedFiles`（パス解決は書き出しと共有の `ResolveTargetPath`）。ハッシュ行のないファイルは判定しない（`NotStamped`＝旧版の生成物で全ファイル警告にしない）
- 入口は 3 つで、判定は全ファイル分を書き出しより前にまとめて行う（一部だけ書くと生成物どうしが食い違う）
  - GUI：`CSharpGenerationCommandService`（`ConfirmWarningDetails`）
  - CLI：`GenerationExecutor.WriteResult`（`--force` なしなら何も書かず `ModifiedFilesExitCode`＝2。generate / scaffold 共通）
  - MCP：`generate_csharp` の `force`（真偽値以外は拒否）
- モックプロジェクト生成は独自の上書き確認があるため照合しない
- ドリフト比較（`FixtureDriftHarness`）は版の値だけを正規化し、再生成は版の行以外に差分があるときだけ書く。`VersionPrefix` を上げてもチェックイン済み生成物は書き換わらない
- ガード：`GeneratedContentHashTests`（正規化 3 段）・`GeneratedHeaderStampTests`（全 5 出力モード・英日 `.g.md`・パッケージ用ソース 7 本）・`GeneratedFileWriterModifiedDetectionTests`・`GenerateOverwriteGuardTests`（CLI / MCP）・`CSharpGenerationCommandServiceTests` の「上書き確認」3 件。つなぎ込みを含め mutation 実証済み
