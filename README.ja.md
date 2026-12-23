# QuickER

*[English](README.md) | 日本語*

[![CI](https://github.com/kokko-labs/QuickER/actions/workflows/ci.yml/badge.svg)](https://github.com/kokko-labs/QuickER/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/kokko-labs/QuickER)](https://github.com/kokko-labs/QuickER/releases)
[![NuGet](https://img.shields.io/nuget/v/QuickER.Cli)](https://www.nuget.org/packages/QuickER.Cli)
[![License](https://img.shields.io/badge/license-MIT%20%2B%20PolyForm%20NC-blue)](#ライセンス)

## Design once. Generate the rest.

**ER モデルを、データベース、ソースコード、設計ドキュメントの正本（*Single Source of Truth*）に**

QuickER は、ER モデルを軸に .NET で業務アプリケーションを開発するための Windows 用ツールです。
GUI や AI チャットで ER モデルを作成・編集し、データベースとの間でスキーマの変更を相互に反映できます。

作成した ER モデルから DDL、C# コード、画面モック、テーブル定義書などを生成します。
同じスキーマをエンティティクラス、UI 用モデル、設計書へ書き写す作業が減り、図と実装のずれも抑えやすくなります。

**仕様が変わっても、ER モデルを直せば他は再生成で済みます。**

![QuickER メイン画面（EC 注文サンプルの ER モデル）](docs/images/sample-ec-order.ja.png)

- 実データベースからのスキーマ取込と差分同期
- SQL Server / PostgreSQL / MySQL / Oracle / SQLite に対応
- C# コードを生成（Entity / EditModel / Mapper / ValueObject / Repository）
- AI チャットによる ER モデルの生成・編集と画面モック生成
- MCP（Model Context Protocol）サーバによる AI エージェント連携（Claude Code・Codex 等）
- DBML / Mermaid / Excel 定義書との入出力
- git で差分を管理できる JSON 保存形式
- GUI と CLI の両方から利用可能
- オープンソースで、現行リリースは商用利用を含めて無料（[ライセンス](#ライセンス)）

開発の経緯と機能の紹介は、Zenn の記事「[AIチャットで指示できるER図作成ツール＆コードジェネレーターを作った](https://zenn.dev/kokkolabs/articles/quicker-ai-chat-er-diagram)」に書いています。

## クイックスタート

### 1. QuickER をインストールする

[Full 版のインストーラー](https://github.com/kokko-labs/QuickER/releases/latest/download/QuickER-win-full-Setup.exe)をダウンロードして実行します（Portable 版と Lite 版は[インストール](#インストール)を参照）。
ソースコードから起動する場合は、次の手順でリポジトリを clone してから `dotnet run --project src/QuickER.Gui` を実行します。

ここまでで ER モデルの作成と編集は始められます。
以降は、同梱サンプルを使って生成コードの実行までを一通り試す手順です。

### 2. 同梱サンプルを開く

サンプルはリポジトリに含まれるため、リポジトリを clone します（インストーラー版を使う場合も必要です）。

```powershell
git clone https://github.com/kokko-labs/QuickER.git
cd QuickER
```

QuickER で `samples/ec-order/EcOrder.json` を開いてください（冒頭のスクリーンショットの図です）。

### 3. 生成コードを動かす

この図から生成した DDL と C# コードはチェックイン済みで、外部データベースなしでそのまま実行できます（.NET 10 SDK が必要です）。

```powershell
dotnet run --project samples/ec-order/EcOrderSample
```

```text
[Setup] Created the SQLite file DB (ec-order.db) from the EcOrder.sql DDL.
[1] Registered 2 customers and 2 products.
[2] Graph-saved 1 order + 2 order lines (records saved: 3).
[3] Fetched the order with a Where expression tree + Include:
...
All scenarios succeeded.
```

サンプルには、次のファイルが含まれています。

- [EcOrder.json](samples/ec-order/EcOrder.json)：GUI で編集できる ER モデル
- [EcOrder.sql](samples/ec-order/EcOrder.sql)：ER モデルから生成した SQLite DDL
- [EcOrder.g.cs](samples/ec-order/EcOrderSample/Generated/EcOrder.g.cs)：生成された C# コード
- [Program.cs](samples/ec-order/EcOrderSample/Program.cs)：CRUD、グラフ保存、Include、EditModel / Mapper による編集、生 SQL、削除カスケードの実行例

詳しくは [EC 注文サンプル](samples/ec-order/README.ja.md) を参照してください。
図の編集からコード生成までを実際に操作しながら一通り試すには、[チュートリアル](docs/getting-started.ja.md)へ進んでください。

## ER モデルを視覚的に設計する

テーブル・列・主キー・外部キー・一意制約・関連を、crow's foot 記法で視覚的に設計できます。

- 1 対 1 / 1 対多 / 多対多
- 複合主キー
- 一意制約（単一列・複合）
- NoAction / Cascade / SetNull / SetDefault
- Undo / Redo
- ズーム、パン、ミニマップ
- テーブル名・カラム名の検索と置換
- テーブルとリレーションの一覧
- 関連のハイライト
- 複数選択と一括操作
- PK / FK のみを表示する簡易表示

詳しくは [ER 図の編集](docs/er-editor.ja.md) を参照してください。

![編集操作のデモ（テーブル追加 → 移動 → 1 対多の関連線 → Undo / Redo）](docs/images/er-editing.gif)

## 実データベースと往復する

既存データベースからスキーマを取り込み、ER モデルとして編集できます。
ER モデルとデータベースの差分を検出し、同期用 SQL を生成することもできます。

| DBMS | スキーマ取込 | 差分同期 | DDL 生成 | 方言切替 |
| --- | --- | --- | --- | --- |
| SQL Server | ✅ | ✅ | ✅ | ✅ |
| PostgreSQL | ✅ | ✅ | ✅ | ✅ |
| MySQL | ✅ | ✅ | ✅ | ✅ |
| Oracle | ✅ | ✅ | ✅ | ✅ |
| SQLite | ✅ | ✅ | ✅ | ✅ |

対象 DBMS は図ごとに保持され、途中で別の SQL 方言（DBMS ごとの型・構文の差異）へ切り替えることもできます。
型は可能な範囲で自動変換され、変換できない型については警告が表示されます。

詳しくは [データベース連携](docs/database.ja.md) を参照してください。

![差分同期ダイアログ（差分一覧と生成 SQL プレビュー。破壊的変更は既定で未選択）](docs/images/db-sync.ja.png)

## AI チャット

AI と対話しながら ER モデルを作成、編集できます。
例えば、次のように指示できます。

```text
EC サイトの受注管理に必要なテーブルを設計して
```

生成された ER モデルは通常の編集操作で確認、修正できます。

対応している接続方式は次のとおりです。

- OpenAI API
- Anthropic API
- ローカル LLM（OpenAI 互換 API：Ollama・LM Studio・vLLM など）
- Codex
- Claude Code
- Copilot（GitHub Copilot CLI）

![AI チャットで受注管理のテーブル一式を生成した例（Claude Code 接続・早回し）](docs/images/ai-chat.ja.gif)

設定方法は [AI チャットの設定](docs/ai-chat.ja.md) を参照してください。

## AI モック生成

ER モデルを読ませて、業務画面の Web モック（HTML）を対話で作成できます。
生成された画面は「モックフォルダ」（mock.json + 画面ごとの HTML + 共有 style.css）へ随時保存されます。
ダイアログ内のプレビューでは、画面間の遷移も確かめられます。

![AI モック生成で受注管理の 7 画面を生成した例（ダッシュボードのプレビュー）](docs/images/ai-mock.ja.png)

- 会話は「画面構成の提案 → 合意 → 生成」と進み、修正を指示して作り込めます
- 関係者への共有用に、全画面を 1 ファイルへまとめた単一 HTML と、画面一覧・遷移図・CRUD 表付きの設計書を出力できます
- 生成したモックを土台に、WPF / Blazor のモックプロジェクトを生成する第 2 ステップもあります。
  データ層は ER モデルから機械的に生成し、画面の UI は AI が実装し、最後に QuickER が `dotnet build` でビルドできるかを確認します。
  この工程は PoC やプロトタイピングの補助という位置付けで、AI のモデルと接続方式によってはエラーが残ることがあります

接続方式は AI チャットと共通です。

## インポートとエクスポート

| 形式 | 出力 | 取込 |
| --- | --- | --- |
| 実データベース | ✅ | ✅ |
| SQL DDL | ✅ | — |
| C# コード | ✅ | ✅ |
| スキーマ JSON | ✅ | ✅ |
| DBML | ✅ | ✅ |
| Mermaid | ✅ | ✅ |
| Excel 定義書 | ✅ | ✅ |
| HTML 定義書 | ✅ | — |
| PNG / SVG | ✅ | — |
| 印刷 / PDF | ✅ | — |

実データベースへの出力は、差分同期による書き戻しです。
C# コードの出力は、コード生成機能が担います。
C# コードとして取り込めるのは、`IncludeDataAnnotations` を ON にして生成した本体の `.g.cs` です。
スキーマ JSON は配置情報を持たないため、取り込むと自動整列されます。

ER モデルを修正してから定義書を再出力することで、設計とドキュメントの不一致を防げます。

各形式の対応範囲は [インポートとエクスポート](docs/import-export.ja.md) を参照してください。

## git で管理できる保存形式

QuickER の ER モデルは、1 つの JSON ファイルとして保存されます。
JSON 内では、テーブルや列などの意味モデルと、座標や色などの表示情報を分離しています。

これにより、ER モデルをソースコードと同じリポジトリへ保存し、コミット履歴やプルリクエストで変更内容を確認できます。
DBML や Mermaid を介して、テキスト中心のワークフローと組み合わせることもできます。

## C# コードを生成する

ER モデルから、アプリケーション開発に必要な C# コードを生成できます。

基本の生成物は次のとおりです。

| 生成物 | 説明 |
| --- | --- |
| Entity | テーブルに対応する POCO クラス |
| EditModel | 画面バインディング用のモデル（入力値と検証エラーを保持する） |
| Mapper | Entity と EditModel を相互に変換する |

オプションを有効にすると、次のものも生成できます。

| 生成物 | 説明 |
| --- | --- |
| QuickER 版 Repository | ADO ベースの軽量な Repository（SQL Server / SQLite） |
| EF Core 版 Repository | DbContext と、内部で EF Core を使う Repository（対応する 5 DBMS） |
| テスト用インメモリ Repository | DB なしでユニットテストするための、同じ契約のインメモリ実装 |
| 値オブジェクト | 列ごとに専用の型を作り、種類の違う値の取り違えをコンパイルエラーにする |
| 名前付きクエリ | 図に保存した検索条件・並び順・射影を、型付きの Repository メソッドにする |
| リモート用 Repository インターフェイス | ネットワーク越しに呼べる操作だけを切り出した契約 |
| HTTP + JSON クライアント | リモート契約を HTTP で呼ぶ実装 |
| ASP.NET Core Minimal API サーバー | リモート契約を公開するエンドポイント |
| 双方向同期 | サーバー（SQL Server）とローカル（SQLite）の同期。オフライン編集の再生・変更の差分取得・高速な洗い替え |

DataAnnotations と DB 定義メタ属性（方言中立の型トークンと説明）は既定で付与されます。
ランタイムがこれらの属性をリフレクションで参照するため、Repository を生成する構成では必須です。

EditModel は画面からの入力値を文字列として受け取ります。
検証に成功した値だけを確定値として、失敗した場合はエラー情報として保持します。
Mapper はその確定値と変更状態だけをエンティティへ反映するため、不正な入力値がエンティティに入り込みません。

生成コードは特定の UI フレームワークに依存しません。
WPF、Blazor、ASP.NET Core など、任意の .NET アプリケーションから利用できます。
EditModel と Mapper の動きは、同梱サンプルの [Program.cs](samples/ec-order/EcOrderSample/Program.cs) を実行して確認できます。

[データアクセス方式](#データアクセス方式)・[値オブジェクト](#値オブジェクト)・[名前付きクエリ](#名前付きクエリ)・[3 階層構成](#3-階層構成)は、以降の節で個別に説明します。

詳しくは [生成コードの使い方](docs/code-generation.ja.md) を参照してください。

## データアクセス方式

生成ダイアログでは、データアクセス層を次の 3 方式から選択できます。

| 選択肢 | 対象 DB | 用途 |
| --- | --- | --- |
| **なし** | — | データアクセスは独自に実装する |
| **QuickER 版 Repository** | SQL Server / SQLite | ADO ベースの軽量な Repository を使用する |
| **EF Core 版 Repository** | 対応する 5 DBMS | DbContext と LINQ を使用する |

> **前提**：Repository 生成は、主キーが単一列かつアプリケーション側で採番するテーブルが対象です。
> 複合主キーや DB 自動採番のテーブルでは、Entity / EditModel のみを利用できます。

QuickER 版 Repository は、次の機能を備えています。

- 式木による検索
- `Include` / `ThenInclude`
- グラフ保存
- 一括操作
- 保存時の競合検出（行が消えていたことを報告し、`rowversion` 列があれば版が進んでいたことも区別して報告する楽観排他）
- 生 SQL の実行

QuickER 版 Repository と EF Core 版 Repository は、同じインターフェイスを実装します。
アプリケーション側をインターフェイスに依存させておけば、DI 登録を変更して実装を切り替えられます。
GUI ではどちらか一方を生成します。
両方を同時に生成するには、CLI または設定ファイルを使います。

```csharp
// QuickER 版 Repository
services.AddGeneratedSqliteRepositories(connectionString);

// EF Core 版 Repository
services.AddGeneratedEfCoreRepositories(
    options => options.UseSqlite(connectionString));
```

## 値オブジェクト

値オブジェクト生成を有効にすると、列ごとに専用の型が生成されます。
例えば、顧客 ID と商品 ID はどちらもデータベース上では整数ですが、C# 上では別の型として扱われます。

```csharp
CustomerIdValue customerId;
ProductIdValue productId;
```

異なる種類の ID を誤って渡した場合は、コンパイルエラーになります。
文字列型の主キーを表す値オブジェクトでは、`UseGuidKeyForStringPrimaryKey` を有効にするとキーを GUID で採番できます。
採番ロジックを書かずに、Repository 生成の前提（アプリケーション側での採番）を満たせます。

最大文字数や `decimal` の桁数など、列定義から判断できる検証コードも生成されます。
追加の検証は partial クラスの `OnValidate` で足せます。
メッセージと表示名は、起動時に差し替える関数で変えられます。

## 名前付きクエリ

検索条件、並び順、ページング、射影を ER モデルに保存し、型付きの Repository メソッドとして生成できます。

```text
CustomerId = @customerId AND Memo LIKE @keyword
```

この定義から、次のようなメソッドが生成されます。

```csharp
GetByCustomerAsync(
    int customerId,
    string keyword,
    CancellationToken cancellationToken = default);
```

同じ名前付きクエリが、QuickER 版 Repository と EF Core 版 Repository の両方へ生成されます。

## 3 階層構成

オプションを有効にすると、データベースへ直接接続する構成に加えて、Web サービスを経由する構成を生成できます。

```text
Client
  │
  │ HTTP + JSON
  ▼
ASP.NET Core Minimal API
  │
  ▼
Database
```

次のコードが生成されます。

- リモート用 Repository インターフェイス
- `HttpClient` ベースのクライアント
- ASP.NET Core Minimal API のエンドポイント（DI 登録済みの Repository へ委譲）
- 例外情報の変換と復元

アプリケーション側がリモート用インターフェイスに依存していれば、DI 登録を変更して DB 直結と Web サービス経由を切り替えられます。

動作例は [3 階層構成サンプル](samples/ec-order-remote/README.ja.md) を参照してください。

## インストール

### GUI

次のいずれかをダウンロードしてください。
リンクは常に最新リリースを指します。

| チャンネル | Setup | Portable | 必要なランタイム |
| --- | --- | --- | --- |
| **Full**（推奨） | [`QuickER-win-full-Setup.exe`](https://github.com/kokko-labs/QuickER/releases/latest/download/QuickER-win-full-Setup.exe) | [`QuickER-win-full-Portable.zip`](https://github.com/kokko-labs/QuickER/releases/latest/download/QuickER-win-full-Portable.zip) | 不要 |
| **Lite** | [`QuickER-win-lite-Setup.exe`](https://github.com/kokko-labs/QuickER/releases/latest/download/QuickER-win-lite-Setup.exe) | [`QuickER-win-lite-Portable.zip`](https://github.com/kokko-labs/QuickER/releases/latest/download/QuickER-win-lite-Portable.zip) | .NET 10 Desktop Runtime、ASP.NET Core Runtime |

Portable 版は ZIP を展開し、`QuickER.exe` を実行してください。

インストーラーと更新パッケージには Authenticode 署名を付けていないため、Windows SmartScreen が「発行元不明」として警告します。
「詳細情報」→「実行」で進めてください。
インストール版は起動時に GitHub Releases（`api.github.com`）で更新の有無を調べ、ダウンロードする前に必ず確認を求めます。
ダウンロードが終わると、今すぐ再起動して適用するかを確認します。
すぐに再起動しなかった場合は、次に QuickER を閉じたときに適用します。
起動時の更新確認は、**設定 > 起動時に更新を確認する**で無効にできます。
Portable 版は更新を確認しません。

ソースコードから起動する場合は、次のコマンドを実行します。

```powershell
dotnet run --project src/QuickER.Gui
```

### CLI

dotnet tool としてインストールできます。

```powershell
dotnet tool install --global QuickER.Cli
```

ER モデルからコードを生成するには、次のように実行します。

```powershell
quicker generate `
  --schema diagram.json `
  --out ./Generated `
  --provider sqlserver
```

実データベースから直接コードを生成するには、`scaffold` を使います。

```powershell
quicker scaffold `
  --provider sqlserver `
  --connection "..." `
  --out ./Generated
```

ER モデルの DDL を SQL スクリプトへ書き出すには、`ddl` を使います。

```powershell
quicker ddl `
  --schema diagram.json `
  --out schema.sql `
  --provider sqlserver
```

生成済みの C# コードから ER 図 JSON（スキーマのみ・layout キーなし）を復元するには、`reverse` を使います。

```powershell
quicker reverse `
  --source ./Generated/QuickEREntities.g.cs `
  --out diagram.json `
  --provider sqlserver
```

ソースコードから実行する場合は、次のようにします。

```powershell
dotnet run --project src/QuickER.Cli -- generate ...
```

詳しくは [CLI リファレンス](docs/cli.ja.md) を参照してください。

生成コードは既定で自己完結ですが、`--use-runtime-packages` を使うと固定ランタイム部分を NuGet パッケージ `QuickER.Runtime` 群の参照で賄えます。
[ランタイムパッケージ参照モード](docs/code-generation.ja.md#ランタイムパッケージ参照モード--use-runtime-packages)を参照してください。

## なぜ ER モデルを正本にするのか

QuickER は、ER モデルをデータベース、コード、ドキュメントの正本（single source of truth）として扱います。
その背景、コードファーストとの違い、AI と人間の役割分担については、[QuickER が ER モデルを正本にする理由](docs/overview.ja.md) を参照してください。

## ドキュメント

- [索引](docs/README.ja.md)
- [QuickER が ER モデルを正本にする理由](docs/overview.ja.md)
- [チュートリアル（設計から実行まで）](docs/getting-started.ja.md)
- [ER 図の編集](docs/er-editor.ja.md)
- [データベース連携](docs/database.ja.md)
- [インポートとエクスポート](docs/import-export.ja.md)
- [CLI リファレンス](docs/cli.ja.md)
- [生成コードの使い方](docs/code-generation.ja.md)
  - [保存：EditModel・グラフ保存・フック・事前チェック](docs/code-generation-saving.ja.md)
  - [Repository とクエリ](docs/code-generation-queries.ja.md)
  - [バックエンド](docs/code-generation-backends.ja.md)
  - [DB が値を作る列とバイナリ列](docs/code-generation-columns.ja.md)
  - [値オブジェクトと拡張](docs/code-generation-extending.ja.md)
  - [リモート](docs/code-generation-remote.ja.md)
  - [双方向同期](docs/code-generation-sync.ja.md)
- [AI チャットの設定](docs/ai-chat.ja.md)
- [MCP サーバ（quicker mcp）](docs/mcp.ja.md)
- [EC 注文サンプル](samples/ec-order/README.ja.md)
- [3 階層構成サンプル](samples/ec-order-remote/README.ja.md)
- [変更履歴](CHANGELOG.ja.md)

## 開発

QuickER 本体のビルドとテストには、Windows と .NET 10 SDK が必要です。

```powershell
dotnet build QuickER.slnx
dotnet test QuickER.slnx
```

SQL Server、PostgreSQL、MySQL、Oracle の統合テストには Docker を使用します。
Docker が利用できない環境では、該当するテストは自動的にスキップされます。
SQLite のテストには実際のファイルデータベースを使用します。

## サポートとコントリビューション

QuickER は個人で開発しています。
サポートはベストエフォートで行い、原則として最新版のみを対象とします。

バグ報告や機能要望は GitHub Issues へお寄せください。
日本語と英語のどちらでも受け付けています。
Pull Request を作成する場合は、事前に Issue で変更内容をご相談ください。

- [コントリビューションガイド](CONTRIBUTING.ja.md)
- [セキュリティポリシー](SECURITY.ja.md)

## ライセンス

QuickER が生成したコードは、インラインで生成されるランタイム部分を含めて利用者の成果物です。
生成コードは、QuickER 本体のライセンスによる制限を受けず、商用を含めて自由に利用、改変、配布できます（[LICENSE-NC.md](LICENSE-NC.md) に明示的な許諾として条文化しています）。

QuickER 本体は、プロジェクトごとにライセンスが異なる混合ライセンスのリポジトリです。
GitHub が表示する単一のライセンスラベルは、構成の全体を表していません。

| 対象 | ライセンス |
| --- | --- |
| ER デザイナ、入出力、DDL 生成、DB 取込・同期、ランタイムパッケージなど | [MIT License](LICENSE) |
| AI 機能・コード生成関連プロジェクトと MCP ツール実行ホスト | [PolyForm Noncommercial 1.0.0](LICENSE-NC.md) ＋追加許諾 |

現行リリースは、公式 GUI・CLI の商用利用を含めて全員が無料で利用できます。
ただし、追加許諾の対象は QuickER の**利用**です。
対象ソースコードを商用目的で改変することや、改変版を再配布することは含まれません。

将来のバージョンでは、一部機能の有償ライセンス化（たとえば別ライセンスの有償 Pro 機能）を行う可能性があります。
その場合も、次の約束は変わりません。

- 既存機能の個人・非商用利用は無料のままです。
- 公開済みバージョンに付与した権利を遡って取り消すことはありません。
- 有償化する場合は事前に告知し、既存利用者には移行期間を設けます。

これらの約束は [LICENSE-NC.md](LICENSE-NC.md) の「Additional Grants（追加許諾）」節として条文化されており、現在の商用利用はライセンスファイル自体の許諾に基づきます。

どの配布物にどのライセンスが適用されるか、何ができて何ができないかの平易な解説は [LICENSING.ja.md](LICENSING.ja.md) を参照してください。
正式な条件については、必ず [LICENSE](LICENSE) と [LICENSE-NC.md](LICENSE-NC.md) を参照してください。
