# CLI リファレンス（quicker）

*[English](cli.md) | 日本語*

QuickER の CLI は、コード生成用のサブコマンド（`generate` / `scaffold`）、生成 C# コードから図を復元する `reverse`、AI エージェント向けの MCP サーバを起動する `mcp`（[MCP サーバ](mcp.ja.md)を参照）を提供します。

| コマンド | 入力 | 出力 |
|---|---|---|
| `quicker generate` | ER 図 JSON（GUI の保存形式） | C# コード |
| `quicker scaffold` | データベース接続文字列（スキーマを直接取込） | C# コード |
| `quicker reverse` | 生成 C# ソース（`IncludeDataAnnotations` 有効で生成した `.g.cs`） | スキーマのみの ER 図 JSON |

CLI の表示言語は OS の言語設定に従います（日本語 / 英語）。
終了コードは[終了コード](#終了コード)にまとめています。

`dotnet tool install --global QuickER.Cli` でインストールできます。
ソースから実行する場合は次のとおりです。

```powershell
dotnet run --project src/QuickER.Cli -- generate --schema diagram.json --out ./Generated
```

## quicker generate

ER 図 JSON から C# コード（Entity / EditModel / Mapper / Repository など）を生成します。

```powershell
quicker generate --schema diagram.json --out ./Generated --provider sqlserver --config quicker.json
```

| オプション | 必須 | 説明 |
|---|:-:|---|
| `--schema <file>` | ✅ | 入力する ER 図 JSON ファイル（アプリの保存形式） |
| `--out <dir>` | ✅ | 生成コードの出力先フォルダ |
| `--provider <name>` | | 対象データベースの種類。`sqlserver` / `postgresql` / `mysql` / `oracle` / `sqlite`。省略すると図の対象 DBMS（`TargetDbms`）を使い、図に無ければ `sqlserver`。図の対象 DBMS と違う値を指定すると、標準エラーへ警告を出す（列の型は変換されず、書かれたままその方言の規則で解釈される。方言を変えるには、型を変換してくれる GUI の対象 DBMS の切替を使う）。指定した方言が DB の採番する列を持てない（`mysql` / `sqlite`）ときは、その印の付いた列も警告で名指しする（持てる方言では、生成 DDL がその列に注記を付けるので警告しない。[DB が採番する列](code-generation.ja.md#db-が採番する列)） |
| `--config <file>` | | 生成オプション設定ファイル（quicker.json）。下記参照 |
| `--force` | | 生成後に手で編集された生成ファイルがあっても上書きする |

これらに加えて、**設定ファイル（quicker.json）の全キーは同名の kebab-case フラグとして指定でき**、設定ファイルより優先されます（優先順位: **CLI フラグ ＞ 設定ファイル ＞ 既定値**）。
フラグ名はキーの機械的な kebab-case 変換で、例えば `rootNamespace` → `--root-namespace`、`generateRepositories` → `--generate-repositories`、`splitFilesByCategory` → `--split-files-by-category`、`outputPath` → `--output-path` です。
bool キーは**三値**で、`--flag`（値なし）＝ `true`、`--flag false` ＝ `false`、未指定＝設定ファイルの値になります。
各キーの意味は下記「設定ファイル」の表を参照してください（`--repository-dialects` はカンマ区切りの方言リストで、オプションごと省略すると `--provider` の方言から単一導出します。値を書いて方言が 1 つも含まれない場合はエラーです）。

機械的変換には次の例外があります。
API リファレンス関連の 3 キーと生成コードのサブフォルダは短い綴りのフラグを使い、正準キー `OutputFileName` には専用フラグがありません。

| キー | フラグ |
|---|---|
| `ApiDocsLanguage` | `--api-docs-lang` |
| `ApiDocsSubdirectory` | `--api-docs-subdir` |
| `ApiDocsFileName` | `--api-docs-file` |
| `CodeSubdirectory` | `--code-subdir` |
| `OutputFileName` | 専用フラグはなく、`--output-path`（そのファイル名部分のみが使われる）を使う |

置き換え対象の `.g.cs` が生成後に手で編集されていると、`generate` は何も書かず、編集されたファイルの一覧を標準エラーへ出して終了コード `2` で終わります（その他の失敗は `1`）。
編集内容を `partial` クラスなどの別ファイルへ移すか、破棄してよければ `--force` を付けて再実行してください。
何を編集とみなすかは[生成ファイルのヘッダー](code-generation.ja.md#生成ファイルのヘッダー)を参照してください。

## quicker scaffold

データベースへ直接接続し、スキーマを取り込んでコードを生成します。
オプションは `generate` と共通で、`--schema` の代わりに `--connection` を指定します。

```powershell
quicker scaffold --connection "Server=.;Database=Shop;Integrated Security=true;TrustServerCertificate=true" --out ./Generated --provider sqlserver
```

| オプション | 必須 | 説明 |
|---|:-:|---|
| `--connection <string>` | ✅ | 接続文字列（形式は `--provider` の DBMS に従う） |
| `--command-timeout <seconds>` | | スキーマ取込で実行する各文のタイムアウト秒数（既定 `60`・`0` は無制限） |

そのほかのオプション（`--out` / `--config` / `--provider` / `--force`、および設定キーと同名の kebab-case フラグ群）は `generate` と同じです。
ただし方言を読み取る図が無いため、`--provider` の既定は `sqlserver` です。

## quicker reverse

QuickER が生成した C# コードから ER 図を復元し、スキーマのみの図 JSON として書き出します。
入力は生成されたエンティティを含む `.g.cs`（分割出力・層別出力では `Entities.g.cs`、非分割ではその出力ファイル）を `IncludeDataAnnotations` を有効にして生成したものである必要があります。
エンティティクラスだけが `[Table]` を持ち、DB 定義メタ属性 `[DbTableMeta]` / `[DbColumnMeta]` がスキーマ情報を担うためです。
手書きの POCO は対象外です。

```powershell
quicker reverse --source ./Generated/QuickEREntities.g.cs --out diagram.json --provider sqlserver
```

| オプション | 必須 | 説明 |
|---|:-:|---|
| `--source <file>` | ✅ | 入力する C# ソースファイル（`IncludeDataAnnotations` 有効で生成した、エンティティを含む `.g.cs`） |
| `--out <file>` | ✅ | 出力する ER 図 JSON ファイル（スキーマのみ・`layout` キーなし）。親ディレクトリが無ければ作成します |
| `--provider <name>` | | 列型の展開に使う方言と、図に記録される `TargetDbms`。`sqlserver`（既定）/ `postgresql` / `mysql` / `oracle` / `sqlite` |
| `--force` | | 出力先のファイルが既にあっても上書きします（このバージョンの対応より新しいフォーマットの図も含む） |

結果は新規の図として書き出し、既存図へのマージは行いません。
`--out` が既にあるファイルを指す場合は、`--force` を付けない限り何も書かずに終了コード `2` で止まります。
書き出すのはスキーマだけの新しい図なので、既存の図を上書きするとレイアウト・名前付きクエリ・Id が失われ、新しいフォーマットで保存された図ではこのバージョンが表現できないデータも失われるためです。
致命的でない指摘は警告として標準エラーへ出力し、解析対象クラスが 0 件の場合は失敗します。

## quicker mcp

ER 図編集・コード生成ツールを AI エージェント（Claude Code・Codex など）へ公開する stdio MCP（Model Context Protocol）サーバを起動します。
オプションはなく、ステートレスです。
各ツールは対象の図ファイルを `file` 引数で受け取ります（唯一の情報系ツール `get_generation_config_schema` だけは `file` を取りません）。

```powershell
quicker mcp
```

エージェントはこれを子プロセスとして起動し、標準入出力（JSON-RPC）で通信します。
ツールの全一覧・クライアント設定・注意事項は [MCP サーバ](mcp.ja.md)を参照してください。

## 終了コード

| コード | 意味 | コマンド |
|---|---|---|
| `1` | 下の `2` と `130` 以外の失敗 | すべて |
| `2` | 置き換え対象の `.g.cs` が生成後に手で編集されていたため、何も書かなかった（`--force` で上書き） | `generate` / `scaffold` |
| `2` | `--out` が既にあるファイルを指していたため、何も書かなかった（`--force` で上書き） | `reverse` |
| `130` | Ctrl+C で中断した（それ以上何も出さない） | すべて |

## 設定ファイル（quicker.json）

`--config` で渡す JSON で、生成オプションをまとめて指定できます。
これは GUI の設定保存ファイル（`codegen-settings.json`）と**同一スキーマ**です（GUI は camelCase で書き出しますが、CLI はキーの大文字小文字を区別せず読むためそのまま渡せます。GUI も同じ規則で読むので、PascalCase で書いた `quicker.json` もコード生成ダイアログの「設定読込」で読めます。ただし CLI だけのキー `OutputFileName` は読みません）。
**下表の各キーは同名の kebab-case フラグとして CLI からも指定でき、設定ファイルより優先されます**（優先順位: CLI フラグ ＞ 設定ファイル ＞ 既定値。bool は `--flag` / `--flag false` の三値）。

キーはカテゴリ順（出力モード → 名前空間 → 生成対象 → 値オブジェクト → DB アクセス → リモート対応 → ランタイム・ドキュメント → 属性 → 出力先）に並べています。

```json
{
  "SplitFilesByCategory": false,
  "RootNamespace": "MyApp.Generated",
  "GenerateEditModels": true,
  "GenerateMappers": true,
  "GenerateValueObjects": false,
  "GenerateRepositories": true,
  "GenerateEfCoreRepositories": false,
  "IncludeDataAnnotations": true,
  "OutputPath": "MyAppEntities.g.cs"
}
```

主なキーをカテゴリごとに挙げます（かっこ内は既定値）。

### 出力モード

| キー | 説明 |
|---|---|
| `SplitFilesByCategory`（`false`） | カテゴリごとに別ファイル・別名前空間で出力する。`EntityNamespace` / `RepositoryNamespace` などで名前空間を個別指定できる |
| `LayeredOutput`（`false`） | 分割ファイルを出力ディレクトリ配下の層別サブフォルダ（ドメイン／プレゼンテーション／インフラ／サーバー）へ振り分け、各層を独立プロジェクトにできるようにする。`SplitFilesByCategory` を自動含意（[生成コードの使い方](code-generation.ja.md#層別フォルダ出力--layered-output) 参照） |
| `DomainLayerDirectory` / `PresentationLayerDirectory` / `InfrastructureLayerDirectory` / `ServerLayerDirectory`（`Domain` / `Presentation` / `Infrastructure` / `Server`） | `LayeredOutput` の層別フォルダ（出力ディレクトリからの相対パス）。複数階層（`MyApp.Domain/Generated`）も可。`ServerLayerDirectory` は `GenerateRemoteServices` のときのみ使われる |
| `CodeSubdirectory`（未指定＝サブフォルダなし） | 生成コード（`*.g.cs`）の出力先サブフォルダ。`LayeredOutput` では層フォルダの下、そうでなければ出力ディレクトリの下へ 1 段（例: `Generated`・複数階層可）。全出力モードで有効で、**名前空間には影響しない**ため C# 識別子である必要もない。絶対パスと `..` は拒否。API リファレンス Markdown は追随しない（CLI の `--code-subdir` に対応） |

- `LayeredOutput` では、空の名前空間キーの既定も層別フォルダから導出され、フォルダと名前空間が揃う
- 層別フォルダの次の値は生成時エラーで拒否され、エラーに当たった規則が出る。空の値は既定へフォールバックする
  - 絶対パス・ドライブ指定
  - `.` と `..`・空の区間
  - ファイル名に使えない文字
  - 区間の先頭の空白・区間の末尾の `.` と空白
  - `~`
  - 予約されたデバイス名（`CON` など）
  - 255 文字を超える区間

### 名前空間

| キー | 説明 |
|---|---|
| `RootNamespace`（`Generated`） | 生成コードのルート名前空間 |

### 生成対象

| キー | 説明 |
|---|---|
| `GenerateEditModels` / `GenerateMappers`（ともに `true`） | 各カテゴリの生成有無。**Entity クラスは常時生成**され、専用キーはない |

### 値オブジェクト

| キー | 説明 |
|---|---|
| `GenerateValueObjects`（`false`） | 列ごとの値オブジェクト型（`CustomerIdValue` など）を生成する（[生成コードの使い方](code-generation.ja.md#値オブジェクトgeneratevalueobjects) 参照） |
| `UseGuidKeyForStringPrimaryKey`（`false`） | string 主キーを GUID 値オブジェクトにする（`GenerateValueObjects` が有効な場合のみ） |

### DB アクセス

| キー | 説明 |
|---|---|
| `GenerateRepositories`（`false`） | QuickER 版 Repository（軽量ミニ ORM）を生成する。**既定では DB アクセスコードを生成しない**（GUI と同じ既定） |
| `RepositoryDialects`（未指定） | QuickER 版 Repository のマルチターゲット方言リスト（例 `["sqlserver", "sqlite"]`）。対応方言は `sqlserver` と `sqlite` のみで、それ以外を `GenerateRepositories` と併用すると生成前にエラーになる |
| `ExcludeUnboundedBinaryColumns`（`false`） | 無制限バイナリ列を QuickER 版 Repository の SELECT / UPDATE から除外する（CLI の `--exclude-unbounded-binary-columns` に対応。[生成コードの使い方](code-generation.ja.md#無制限バイナリ列の除外excludeunboundedbinarycolumns) 参照） |
| `GenerateEfCoreRepositories`（`false`） | EF Core 用の `QuickErDbContext` ＋ EF Core 版 Repository 実装を生成する。マルチターゲット（実効方言 2 つ以上）とは併用不可 |
| `GenerateInMemoryRepositories`（`false`） | テスト用のインメモリ Repository 実装を生成する |
| `GenerateSyncSupport`（`false`） | サーバー（SQL Server）＋ローカル（SQLite）構成の双方向同期支援を生成する。`GenerateRepositories` が有効で実効方言が `sqlserver` と `sqlite` のちょうど 2 つ、かつ単一の主キー列を持つテーブルが 1 つ以上あることが前提（`rowversion` 列の有無は、同期の対象かどうかではなくモードを決める）（`ExcludeUnboundedBinaryColumns` とは併用可能で、除外列は `SyncOptions.IncludeUnboundedBinary` を指定したときだけ運ばれる）。CLI の `--generate-sync-support` に対応。[生成コードの使い方](code-generation.ja.md#双方向同期の支援--generate-sync-support) 参照 |

- `RepositoryDialects` が未指定のときの実効値は、`--repository-dialects` ＞ 設定ファイルの本キー ＞ `--provider` からの単一導出、の順で決まる。
  設定ファイルの本キーが null・空配列なら導出へ回るが、`--repository-dialects` に「方言を 1 つも含まない値」（カンマや空白だけ）を渡した場合は導出せずエラーにする

### リモート対応

| キー | 説明 |
|---|---|
| `GenerateRemoteContracts`（`false`） | リモート操作用インターフェイス `I{Entity}RemoteRepository` を追加生成する（CLI の `--generate-remote-contracts` に対応。QuickER 版 Repository・EF Core 版 Repository・インメモリ Repository のいずれか＝`GenerateRepositories` / `GenerateEfCoreRepositories` / `GenerateInMemoryRepositories` のいずれかが前提。[生成コードの使い方](code-generation.ja.md) 参照） |
| `GenerateRemoteServices`（`false`） | リモート面の HTTP クライアント／サーバー実装を生成する（`GenerateRemoteContracts` を自動的に含意。CLI の `--generate-remote-services` に対応。[生成コードの使い方](code-generation.ja.md) 参照） |
| `GenerateOpenApi`（`false`） | ASP.NET Core の OpenAPI の説明書を通信の形にそろえる変換を生成する（`GenerateRemoteServices` が必要。CLI の `--generate-openapi` に対応。[生成コードの使い方](code-generation.ja.md) 参照） |

### ランタイム・ドキュメント

| キー | 説明 |
|---|---|
| `UseRuntimePackages`（`false`） | ランタイム固定コードを出力せず NuGet パッケージ参照で賄う（[生成コードの使い方](code-generation.ja.md) 参照） |
| `GenerateApiDocs`（`false`） | API リファレンス Markdown を `ApiDocsLanguage` の言語で追加出力する（CLI の `--generate-api-docs` に対応。[生成コードの使い方](code-generation.ja.md) 参照） |
| `ApiDocsLanguage`（`English`） | API リファレンス Markdown の言語。`English` は `{ベース名}.g.md`、`Japanese` は `{ベース名}.ja.g.md` だけ、`Both` は両方を出力する。値は名前で書き、大文字小文字は区別しない（`GenerateApiDocs` が前提。CLI の `--api-docs-lang` に対応） |
| `ApiDocsSubdirectory`（未指定＝出力ディレクトリ直下） | API リファレンス Markdown の出力先サブフォルダ（出力ディレクトリからの相対パス。例: `docs`・複数階層可・絶対パスと `..` は拒否）。`GenerateApiDocs` が前提で `LayeredOutput` とは独立（CLI の `--api-docs-subdir` に対応） |
| `ApiDocsFileName`（未指定＝導出名） | API リファレンス Markdown の出力ファイル名（拡張子は `.g.md` へ正規化・日本語版は同じベース名の `.ja.g.md`）。未指定なら導出名（非分割＝出力ファイル名のベース名／分割＝`ApiDocs.g.md`）。指定できるのはファイル名だけでパス区切りは拒否（置き場は `ApiDocsSubdirectory`）。`GenerateApiDocs` が前提（CLI の `--api-docs-file` に対応） |

### 属性

| キー | 説明 |
|---|---|
| `IncludeDataAnnotations`（`true`） | 文書・検証系の属性（`[Table]` / `[Key]` / `[Required]` / `[MaxLength]`）と DB 定義メタ属性（`[DbTableMeta]` / `[DbColumnMeta]`）を付与する。`[Column]` はこのキーの対象外で常時付与される |
| `IncludeJsonIgnoreOnParentNavigation`（`true`） | 親参照ナビゲーションへ `[JsonIgnore]` を付与する（JSON シリアライズ時の循環参照対策） |

### 出力先

| キー | 説明 |
|---|---|
| `OutputFileName`（`QuickEREntities.g.cs`・別名 `OutputPath` も受け付ける） | 単一ファイル出力のファイル名（`.g.cs` が無ければ補われる。`SplitFilesByCategory` が真のときは無視） |

- 正準キーは `OutputFileName` で、`get_generation_config_schema` が返すのもこの名前。
  `OutputPath` はその別名で、ファイル名部分のみが使われる（出力先ディレクトリは常に `--out`）。
  GUI では `OutputPath` に出力先のフルパス（非分割時はファイル・分割時はフォルダ）が入ることがあるが、CLI は同じ規則で解釈する
- **ここだけは「CLI フラグ ＞ 設定ファイル」の例外**で、`--output-path` が効くのは設定ファイルに `OutputFileName` が無い場合のみ。
  設定ファイルに `OutputFileName` があるときはそちらが優先される

## 同梱サンプルを再生成する

```powershell
dotnet run --project src/QuickER.Cli -- generate `
  --schema samples/ec-order/EcOrder.json `
  --out samples/ec-order/EcOrderSample/Generated `
  --provider sqlite `
  --config samples/ec-order/quicker.json `
  --generate-api-docs
```

`--generate-api-docs` により、生成コード `EcOrder.g.cs` と同じベース名の API リファレンス Markdown `EcOrder.g.md`（英語版）も同梱出力されます（チェックイン済み・ドリフト検知の対象）。
代わりに日本語版 `{ベース名}.ja.g.md` を出すには `--api-docs-lang Japanese`、両方なら `--api-docs-lang Both` を追加します（どちらも `--generate-api-docs` が前提）。

## ライセンス注記

CLI（`QuickER.Cli`）・コード生成エンジン・MCP ツール実行ホスト（`QuickER.Mcp.Tools`）には [PolyForm Noncommercial 1.0.0](../LICENSE-NC.md) **＋追加許諾**が適用されます。
この追加許諾により、**現行リリースは商用利用を含め全員無料**です。
ツール定義カタログ・stdio ホスト基盤（`QuickER.Mcp`）は MIT です。
NC 対象は全 8 プロジェクトで、対応の全体と提供方針は[ライセンスガイド](../LICENSING.ja.md)を参照してください。

**生成されたコードはあなたの成果物**です。
[LICENSE-NC.md](../LICENSE-NC.md) は生成物の利用・改変・配布・販売について、目的を問わず恒久的で取消不能な許諾を全員に与えており、クレジット表記も不要です。
