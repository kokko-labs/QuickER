# EC 注文リモートサンプル（ec-order-remote）

*[English](README.md) | 日本語*

QuickER の「リモートサービス生成（GenerateRemoteServices）」で ER 図から生成したコードだけで、3 階層（クライアント → HTTP + JSON → サーバー → SQLite）を構成して動かす最小サンプルです。
題材は [ec-order](../ec-order/README.ja.md) と同じ EC の注文ドメインで、基本の CRUD・グラフ保存・Include・生 SQL などの実演はそちらが担います。
本サンプルのシナリオは、HTTP 越しであることが意味を持つ次の点だけに絞っています。

- **DI 登録 1 行での切り替え**：クライアントの呼び出しコードは DB 直結時と同一のインターフェイス（`I{Entity}RemoteRepository`）のままで、DI 登録が `AddGeneratedHttpRemoteRepositories` の 1 行に変わっているだけです
- **保存後の RowState 確定**：グラフ保存が成功すると、クライアント側でも `HasChanges` が直結時（`EntityGraphSaver.AcceptChanges`）と同じ意味論で確定します
- **名前付きクエリのリモート転送**：射影 DTO（`OrderSummaryRow`）が JSON でクライアントまで届きます
- **`SaveConflictException` の型復元**：サーバー側の楽観的競合が HTTP 409＋構造化 JSON を経て、クライアント側でも同じ例外型で catch できます（直結時とまったく同じ `catch` が書けます）。
  詳細（`Reason` / `EntityTypeName` / `Key`）もそのまま復元されます

## 構成

| ファイル | 役割 |
|---|---|
| `EcOrderRemote.json` | ER 図（名前付きクエリ 2 本を含む）。GUI で開いて編集できる |
| `quicker.json` | CLI の生成オプション（`GenerateRemoteServices=true`・`GenerateOpenApi=true` など） |
| `EcOrderRemote.sql` | 図から生成した SQLite DDL（チェックイン済み） |
| `Generated/EcOrderRemote.g.cs` | 本体生成物（Entity・Repository・リモート面契約・HTTP クライアント・DI 拡張。チェックイン済み） |
| `Generated/EcOrderRemote.RemoteServer.g.cs` | サーバー生成物（Minimal API の `MapGeneratedRemoteEndpoints`。チェックイン済み） |
| `Generated/EcOrderRemote.OpenApi.g.cs` | サーバーの OpenAPI の説明書を通信の形にそろえる変換（`AddGeneratedRemoteOpenApi`。チェックイン済み） |
| `EcOrderRemote.Shared/` | 本体生成物のみをリンクする共有クラスライブラリ（クライアント／サーバー双方の土台） |
| `EcOrderRemote.Server/` | サーバー生成物と OpenAPI の変換をリンクし、SQLite で待ち受ける Web アプリ（`Microsoft.NET.Sdk.Web`） |
| `EcOrderRemote.Client/` | HTTP クライアント実装だけで独自シナリオを検証するコンソールアプリ |

サーバー生成物と OpenAPI の変換は ASP.NET Core を要するため、CLI が同じ出力先へ書き出す 3 ファイルのうち本体生成物のみを
Shared でリンクし、残りの 2 ファイルは Web SDK を使う Server プロジェクトでリンクしています
（利用者のプロジェクトでファイルを配置する際の参考になる構成です）。各プロジェクトは QuickER のソースプロジェクトを参照せず、
NuGet パッケージと ASP.NET Core の FrameworkReference（サーバーのみ）、および共有プロジェクト
`EcOrderRemote.Shared` への参照（クライアント／サーバー）だけで構成されます。

## 実行する

リポジトリ直下から、2 つのターミナルで順に実行します（.NET 10 SDK が必要）。

ターミナル 1（サーバー）:

```powershell
dotnet run --project samples/ec-order-remote/EcOrderRemote.Server
```

起動時に `EcOrderRemote.sql` の DDL で SQLite ファイル DB（`ec-order-remote.db`。実行ファイルと同じ `bin` 配下に作成）を
作り直し、`http://127.0.0.1:5210/quicker` で待ち受けます。

ターミナル 2（クライアント）:

```powershell
dotnet run --project samples/ec-order-remote/EcOrderRemote.Client
```

クライアントは各シナリオの結果を英語で表示し、すべて成功すると終了コード 0 で終わります。期待値と異なる場合は
例外で終了（終了コード非 0）します。サーバーの起動待ちは、生成された liveness エンドポイント
（`GET /quicker/health`）を `PingAsync` でポーリングして約 15 秒までリトライします。

Development の環境では、サーバーは OpenAPI の説明書も `GET /openapi/v1.json` で配ります。

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; dotnet run --project samples/ec-order-remote/EcOrderRemote.Server
```

ポートを変える場合は、サーバーとクライアントの両方に第 1 引数として同じベース URL を渡します
（例 `http://127.0.0.1:5299`）。

```powershell
dotnet run --project samples/ec-order-remote/EcOrderRemote.Server -- http://127.0.0.1:5299
dotnet run --project samples/ec-order-remote/EcOrderRemote.Client -- http://127.0.0.1:5299
```

## 生成コード・DDL を再生成する

```powershell
dotnet run --project src/QuickER.Cli -- generate `
  --schema samples/ec-order-remote/EcOrderRemote.json `
  --out samples/ec-order-remote/Generated `
  --provider sqlite `
  --config samples/ec-order-remote/quicker.json
```

`GenerateRemoteServices` と `GenerateOpenApi` は `quicker.json` 側で指定済みで、本体生成物・サーバー生成物・OpenAPI の変換の 3 ファイルが同じ `--out` へ出力されます。

DDL の `EcOrderRemote.sql` は次のコマンドで再生成します。

```powershell
dotnet run --project src/QuickER.Cli -- ddl `
  --schema samples/ec-order-remote/EcOrderRemote.json `
  --out samples/ec-order-remote/EcOrderRemote.sql `
  --provider sqlite
```

ドリフトテストの再生成モードによる一括再生成の手順は [ec-order](../ec-order/README.ja.md) と共通です。

## 詳細ドキュメント

リモートサービス生成の仕様は[リモートサービス](../../docs/code-generation-remote.ja.md#リモートサービス--generate-remote-services)を参照してください。
