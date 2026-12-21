# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## この文書の構成

- このファイル（ルート）は、要求のたびに読まれる索引。概要・コマンド・アーキテクチャ・固定フィクスチャ・設計判断と不変条件の索引・規約・ワークフローを持つ
- 詳細は領域のフォルダの `CLAUDE.md` にある。Claude Code はそのフォルダのファイルを読んだときに自動で読み込む。索引の各行の「→」の先が詳細の場所
- Codex・Copilot などサブフォルダの CLAUDE.md を自動で読まないエージェントは、触る領域のフォルダの CLAUDE.md を先に読む
- 一覧の照合：依存図・プロジェクトの網羅・テストのフォルダ一覧・固定フィクスチャの一覧はこのファイルを `ClaudeMdParityTests` が、全 CLAUDE.md が名指すテスト名と CLAUDE.md のパス・見出しは `ClaudeMdReferenceTests` が照合する（書式の契約は `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」）
- 索引の行はガードを書かない。ガード（守るテスト）は「→」の先の詳細の節の「ガード：」に書く
- 詳細の節の「ガード：」の `{エンジンの ID}/{部分}`（例 `Dialect/DdlText`）・`table:{名前}`・`rule:{Id}`・`parity:{Id}`・`english:{Id}`・`phrase:{Id}` は、影響の地図（`tests/QuickER.Tests/TestSupport/impact-map.md`）の守りの名前。エンジンの部分と単体の表は地図の同じ名前の見出しの「テストのソース」に流すテストがあり、`rule:` は `SourceRuleTests` の規則、`parity:` は `ParityTests` の行、`english:` / `phrase:` は `PhraseTests` の行。名前の後ろの（行 …）はその守りの表の行。名前は 1 つの守りにだけ属するテストのクラスを、その守りのクラスを全部名指しするときだけ置き換えたもので、地図の名前の実在と行の持ち主は `ClaudeMdReferenceTests` が照合する

## プロジェクト概要

QuickER は WPF 製の ER 図デザイナ。DB スキーマのインポート／DDL 生成（SQL Server / PostgreSQL / MySQL / Oracle / SQLite の5方言）、Scriban テンプレートによる C# コード生成、AI チャットによる図の操作（MCP サーバ内蔵）、外部 AI エージェント向け stdio MCP サーバ（CLI `quicker mcp`）を持つ。コメント・コミットメッセージは日本語。ただし**生成物（.g.cs の XmlDoc・コメント・実行時例外メッセージ、.g.md）に埋め込む固定文は英語が正本**（製品の中立言語＝resx の中立と同じ英語。テンプレート `Templates/CSharpRuntime/*.scriban` 内の全コメントは生成出力そのものなので英語で書く。図の Description 由来のユーザーデータは無加工。API リファレンスは `ApiDocsLanguage`（English / Japanese / Both）／CLI `--api-docs-lang` で日本語版 `{ベース名}.ja.g.md` だけ・両方も出力可能＝テンプレート対訳ペア `ApiReferenceDoc.scriban`/`ApiReferenceDoc.ja.scriban` は構造パリティテストが同時更新を強制。生成出力の CJK 混入は GeneratedOutputEnglishGuardTests が検知）。**samples/ 配下は手書きコード（Program.cs のコメント・出力・データ）・図の Description も英語**（生成物と同居する国際向けショーケースのため。サンプルの README.ja.md のみ日本語）。この方針は `PhraseTests`（英語の行 `sample-files`）が機械で固定する＝`samples/` 配下のテキストファイル全部（生成物の `.g.cs` / `.g.md` / `.sql` も含む）を走査し、除外は `README.ja.md`・言語切替リンクの行（`](README.ja.md)`）・`bin` / `obj` の 3 つだけ（内容がバイナリのファイル＝先頭 8 KB に NUL を含むものは別枠で判定しない）（除外は出どころの関数 `EnglishTextRows.SampleLines` の規則で、その自己検査は `SampleEnglishGuardTests`。除外を広げるときは理由を `SampleLines` の remarks へ書く）。文章だけの方針は静かに嘘になる＝実際にサンプルの csproj 4 本が日本語のコメントのまま残っていた。

## コマンド

```powershell
dotnet build QuickER.slnx                                # ビルド
dotnet test QuickER.slnx --no-build                      # 全テスト
dotnet test tests/QuickER.Tests/QuickER.Tests.csproj --filter "FullyQualifiedName~DialectDdlTableTests"   # 単一テストクラス
csharpier format .                                       # 整形（グローバルツール）。コード修正後は必ず実行
```

- `dotnet test` は Microsoft.Testing.Platform（MTP）で動く（global.json の `test.runner`。テストのプロジェクトは 2 本とも xunit.v3.mtp-v2）。絞り込みは VSTest の書式の `--filter` をそのまま使う（xunit v3 が MTP でも受ける）。VSTest だけのオプション（`--logger`・`--settings`・`--collect`）は受けない（コンソールの詳細は `--output detailed`・TRX は `--report-trx --report-trx-filename <名前>`・カバレッジは coverlet.MTP の `--coverlet`）
- MTP は流れたテストが 0 件だと終了コード 8 で失敗にする（スキップは流れた数に入る）。絞り込みは、その絞り込みに当たるテストを持つプロジェクトへ向ける

### テストの構成

- テストは 2 プロジェクト構成: `tests/QuickER.Tests`（net10.0-windows / WPF 依存＝**Windows でのみ実行可能**）と `tests/QuickER.Tests.Integration`（net10.0・WPF 非依存＝クロスプラットフォーム。実 DB 統合＋生成コードのランタイムテスト）
  - CI は 5 ジョブ：windows-latest の build-and-test（全体ビルド＋QuickER.Tests）と integration-tests-windows-sync / integration-tests-windows-rest（Integration を半分ずつ・Docker の要るテストはスキップ）、ubuntu-latest の integration-tests-linux-sync / integration-tests-linux-rest（Integration を半分ずつ・実コンテナ＝実 DB 検証の唯一の CI 経路）。Windows のジョブのテストは TEMP / TMP をランナーの一時領域へ向ける。分ける理由と固定は → `tests/QuickER.Tests/TestSupport/CLAUDE.md`「MTP の実行器」
  - 補助の console exe `tests/QuickER.Tests.FakeCodexAppServer`（Codex の app-server と Copilot のランタイムの偽物で、起動の引数で型を分ける＝CodexAppServerClient と CopilotRuntimeClient のテストが実プロセスとして起動する・テストは持たない）を QuickER.Tests が参照して出力へコピーする
- **テストのフォルダ構成は src のプロジェクト構成をミラー**する（`tests/QuickER.Tests/{Dialects|Model|Document|Provider|Provider.SqlServer|Provider.PostgreSql|Provider.MySql|Provider.Oracle|Provider.Sqlite|CodeGen.CSharp|CodeGen.UI|CodeReverse.CSharp|Db.UI|AI|AI.UI|AI.Chat|AI.Mock|Extensibility|Platform|Settings|Gui|Gui.Common|Cli|Mcp|Mcp.Tools}/`＝SUT の所在プロジェクトに対応・namespace はフォルダ追従で `QuickER.Tests.{フォルダ}`）
  - Gui/ 配下はさらに Behaviors/Converters/Services/ViewModels/Views/UndoRedo をミラーする
  - `QuickER.Tests/Dialects/` は QuickER.Dialects を SUT とする単体テストで、`QuickER.Tests.Integration/Dialects/` はアプリの DB 面の実 DB 検証（名前が近いだけで別物）
  - 横断フォルダは `Docs/`（CLAUDE.md の照合・docs 索引とライセンス文書のパリティ・docs の方言の表と宣言の照合・ワークフローの照合）・`GeneratedFixture/`（ドリフト検知＝パス不動・regen スクリプトが参照）・`PublicApi/`（ランタイムパッケージ公開 API 面の承認ファイル）・`Resources/`（resx パリティ）・`Samples/`・`TestDoubles/`（共有テストダブル）・`TestSupport/`（WPF/STA 起動ヘルパとテストのエンジンの枠組み）
- `tests/QuickER.Tests.Integration/` は 3 サブフォルダ：`Dialects/`（アプリ自身の DB 面サービスの実 DB 検証・`*IntegrationTests`）・`GeneratedRuntime/`（生成コードの実行時挙動・原則 `*RuntimeTests` だが `*ParityTests` なども同居する。`RuntimeTestMatrixTests` はこのフォルダを名前空間で全数走査するので接尾辞は問わない）・`GeneratedFixture/`（インメモリ系ランタイムテスト）。共有フィクスチャ（*ContainerFixture / SqliteTempDatabase）はプロジェクト直下
  - **生成フィクスチャ（.g.cs・*FixtureDefinition・manual partial）は `tests/QuickER.Tests/GeneratedFixture/` の実体を Compile リンクで二重コンパイル**する（実体パスは不動・再生成は QuickER.Tests 側。manual partial は .g.cs と同一アセンブリ必須）
  - SQL Server / PostgreSQL / MySQL / Oracle は Testcontainers の実コンテナを使い、**Docker 不在時は自動スキップ**、**厳格モード `QUICKER_REQUIRE_DOCKER=1` ではスキップせず失敗**する（壊れた Docker 構成がスキップ緑に化けない。CI の ubuntu ジョブと Docker 稼働の開発機で設定する）。この開発機では Docker 稼働＝全件実行・スキップ 0 が正常値
  - コンテナを起動せずに飛ばす `QUICKER_SKIP_DOCKER=1` は、変異テストの起動スクリプトだけが立てる（→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「変異テスト（Stryker.NET）」）
  - SQLite 系は実ファイル DB（SqliteTempDatabase）を使うため Docker 不要＝両ジョブとも常時実行される。一時 DB は `%TEMP%\quicker-it\<実行>\<db>` に置き（TEMP 直下に同じ前置きの名前を並べると 8.3 の短い名前がぶつかって作成が遅くなる）、片付けは 3 段で行う（`SqliteTempRoot`）：その場（Dispose）・実行の終わり（全プールを解放して実行の親フォルダを消す）・次の実行の始め（ロックのファイルを開ける＝終わった実行の残りを消す。走っている実行には触らない）
- Docker 必須テストには `[Trait("RequiresDocker", "true")]` が付き、`dotnet test tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj --filter "RequiresDocker=true"`（または `!=`）で選別できる（目印は Integration にだけある。QuickER.Tests や QuickER.slnx へ `RequiresDocker=true` を向けると、QuickER.Tests が 0 件になって終了コード 8 で失敗する）
- 生成コードの Roslyn コンパイル検証（`CodegenCaseTests` の行 `compile-*`）は Docker 不要で常時実行される（単発オプションの空振りの検査は `src/QuickER.CodeGen.CSharp/CLAUDE.md`）
- **生成コードのランタイムテストは「共通基底 1＋バックエンド派生 N＋派生固有 Fact」の形に揃え**、存在しない面は条件スキップでなくサブクラス階層で分ける（→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`）
- **テストのエンジン**（総当たり・モデルベース・実装先どうしの一致・網羅の計数・夜間の深い実行）の共通の枠組みは `tests/QuickER.Tests/TestSupport/Engines/`（→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`）。同期計画の網と行は → `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`、実装先どうしの一致と同期のモデルは → `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`
- **src と tests の C# ソースに、タブ（U+0009）・FF（U+000C）・NEL（U+0085）・U+2028・U+2029 の実文字を置かない**（リテラル・コメントの中でもエスケープ表記で書く。ツール越しの書き込みで実文字に化けると、コンパイルが通ったまま値だけが変わる。`SourceRuleTests`（規則 `source-invisible-characters-src`・`source-invisible-characters-tests`））
- **英語ガードのテストが使う CJK の文字の範囲は `TestSupport.CjkText.Pattern` の 1 つだけ**（範囲の写しを置くと、1 か所だけ狭い写しの出力の混入を見逃す。`SourceRuleTests`（規則 `cjk-range-copies`） が tests/ の文字列リテラルから範囲の端の文字を探し、`CjkText.cs` 以外に現れたら名指しする）
- GUI テストのウィンドウのアクティブ・フォーカス・失敗時の状態の記録、条件コンパイルの全分岐を読むソースのガード、テストの DbContext の構成、テストが作る SQLite の DB の開き方は → `tests/QuickER.Tests/TestSupport/CLAUDE.md`

## アーキテクチャ

依存方向（上が被依存側。矢印はプロジェクト参照）：

```
QuickER.Model → Dialects    意味モデル（方言の宣言だけを参照する。X/Y/色などの視覚情報を持たない）
  ▲
QuickER.CodeGen.CSharp    DB非依存のC#コード生成エンジン（Scriban・テンプレートは埋め込みリソース）
  ▲
QuickER.Provider → CodeGen.CSharp, Model, Platform    DB抽象化の共通基盤（DdlGeneratorBase、インポータ共有部品、DDL のスクリプトファイルの書き出し DdlScriptFile）
  ▲
QuickER.Provider.SqlServer / Provider.PostgreSql / Provider.MySql / Provider.Oracle / Provider.Sqlite    方言プロバイダ（5実装で対称構造）
  ▲
QuickER.Gui (WPF) / QuickER.Cli                    合成ルート（全プロジェクトを直接または推移的に参照）

QuickER.Document → Model, Platform    保存単位 DiagramDocument = schema(意味) + layout(視覚) の1ファイル
QuickER.Mcp → Dialects    MCP ツール定義の正本（ToolDefinition・ErDiagramToolCatalog＝英語）と stdio サーバホスト・file 注入（パッケージの依存は ModelContextProtocol SDK と Microsoft.Extensions.Hosting のみ・プロジェクトは方言の名前のために Dialects だけを参照・WPF 非依存）
QuickER.Mcp.Tools → Model, Document, Mcp, CodeGen.CSharp    ファイルベースの ER 図ツール実行ホスト（ステートレスに読込→変更→保存。set_query の DSL/生 SQL 検証に CodeGen.CSharp の Queries を使用。CLI `quicker mcp` が合成）
QuickER.AI       → Model, Settings, Mcp, Platform    AIチャットエンジン共通基盤 AI/MCP/ASP.NET Core（WPF非依存。VM操作は IErDiagramToolHost 経由でアプリ側）
QuickER.Dialects     方言の宣言（方言名 DialectNames・識別子の長さの上限 IdentifierLengthLimits・MySQL のファイル名の符号化・図で表せない定義の種類 UnsupportedDefinitionKind と方言ごとの宣言 DialectDeclarations と機能ごとの扱い UnsupportedTreatments・スキーマで修飾されたテーブル名の分け方 SchemaQualifiedName・表を作る文が黙って捨てる一意制約 CreateTableUniqueConstraints・双方向同期の補助の物の名前の前置き SyncAuxiliaryNames。依存ゼロ・net10.0。Model と Mcp が参照し、他は推移的に見る）
QuickER.Settings → Platform    設定 JSON の汎用永続化ストア JsonSettingsStore<T>（net10.0。AI / CodeGen.UI / Gui が参照）
QuickER.Platform     OS との境界（原子的ファイル書き込み AtomicFile・書き出しの文字コード TextEncodings・保存先と一時フォルダ AppDataPaths。依存ゼロ・net10.0。Settings / Document / Db.UI / Cli / AI / AI.UI / AI.Chat / AI.Mock / CodeGen.CSharp / Provider / Gui が参照）
QuickER.CodeReverse.CSharp → Model, Provider    C# リバース取込のパーサ（Roslyn 構文解析のみ・コンパイル/アセンブリ読込なし。Roslyn 依存はこのプロジェクトへ隔離。Cli と CodeGen.UI が参照）
QuickER.Extensibility → Model, Provider    フィーチャーモジュール契約（IFeatureModule / FeatureToolbarItem / IErDiagramHost。WPF 非依存・net10.0）
QuickER.Gui.Common   → Gui.Abstractions    汎用 WPF 部品（MessageBoxDialogService / WpfFileDialogService / PasswordBoxBehavior / InformationDetailsDialog）

機能プロジェクト（WPF。Gui を参照しない＝Gui が参照する。ランチャー・アダプタは各機能側にあり、Gui は IErDiagramHost 実装とカタログだけを持つ）:
QuickER.Gui.Abstractions  アプリ汎用 UI サービス抽象（IDialogService / IFileDialogService。実装は Gui.Common / Gui 側）
QuickER.AI.UI      → AI, Gui.Abstractions, Platform    AI 共有 UI 部品（接続パネル・添付・ApiKeyStore・WpfUiDispatcher）
QuickER.AI.Chat    → AI, AI.UI, Extensibility, Gui.Abstractions, Gui.Common, Mcp, Mcp.Tools, Platform    チャット機能（ErDesign プロファイル・ツール定義の束ね（正本は Mcp の `ErDiagramToolCatalog`）・チャットダイアログ・AiChatFeatureModule）
QuickER.AI.Mock    → AI, AI.UI, Extensibility, Gui.Abstractions, Gui.Common, CodeGen.CSharp, Provider, Mcp, Platform    モック生成機能（モックフォルダ方式のセッション・ツール・ストア・プレビュー一式・単一 HTML バンドル出力・モックプロジェクト生成〔Blazor 既定／WPF〕・MockGenerationFeatureModule）
QuickER.CodeGen.UI → CodeGen.CSharp, CodeReverse.CSharp, Extensibility, Gui.Abstractions, Gui.Common, Provider, Settings, Provider.SqlServer, Provider.Sqlite    C# コード生成／クエリ定義ダイアログ・CodeGenerationFeatureModule
QuickER.Db.UI      → Extensibility, Gui.Abstractions, Gui.Common, Provider, Platform, Provider.SqlServer, Provider.Sqlite    DB 取込／DB 同期ダイアログ・接続プロファイル（connections.json＋DPAPI シークレット）・DbToolsFeatureModule
```

各プロジェクトの設計判断と不変条件は、そのプロジェクトのフォルダの `CLAUDE.md` にある（下の索引から辿れる）。

## 生成テンプレートと固定フィクスチャ

- 生成テンプレートは `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/*.scriban` の部品 12 本（`_00_HeaderAttributes` 〜 `_11_OpenApi`）で、固定順の単純連結で 1 本へ戻す。**並べ替え・境界での行編集をせず、CRLF を保つ**（連結結果のバイト一致が生成コードのバイト一致の前提）。部品を変えるときは、部品ごとの注意と読む CLAUDE.md を → `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md`
- **テンプレート変更時は** `tests/QuickER.Tests/GeneratedFixture/` の固定フィクスチャを再生成する。各ドリフトテストが「再生成→差分ゼロ」と出力ファイル構成そのものを検証し、失敗メッセージに再生成手順がある。用途と主に使うテストは → `tests/QuickER.Tests/GeneratedFixture/CLAUDE.md`「フィクスチャの一覧」
  - 1 ファイルのフィクスチャ：GeneratedFixture.g.cs・PortableFixture.g.cs・SqlitePortableFixture.g.cs・MultiTargetPortableFixture.g.cs・InMemoryFixture.g.cs・QueryFixture.g.cs・RemoteContractFixture.g.cs・BinaryVoFixture.g.cs・MultiTargetRowVersionFixture.g.cs・SqliteValueConversionFixture.g.cs・UniquenessSqlServerFixture.g.cs・SyncKeyFixture.g.cs・ComputedColumnFixture.g.cs・TranslatorParityFixture.g.cs・TranslatorParityEfCoreFixture.g.cs・TranslatorParityVoFixture.g.cs・TranslatorParityEfCoreVoFixture.g.cs・BackendParitySqlServerFixture.g.cs
  - 本体＋サーバー＋OpenAPI の変換の 3 ファイル構成：RemoteServiceFixture＋RemoteServiceFixture.RemoteServer.g.cs＋RemoteServiceFixture.OpenApi.g.cs・BackendParityFixture＋BackendParityFixture.RemoteServer.g.cs＋BackendParityFixture.OpenApi.g.cs
  - 本体＋サーバーの 2 ファイル構成：BinaryFixture＋BinaryFixture.RemoteServer.g.cs・SqlServerBinaryFixture＋SqlServerBinaryFixture.RemoteServer.g.cs・ConcurrencyFixture＋ConcurrencyFixture.RemoteServer.g.cs・SyncFixture＋SyncFixture.RemoteServer.g.cs・SyncVoFixture＋SyncVoFixture.RemoteServer.g.cs・SyncModelFixture＋SyncModelFixture.RemoteServer.g.cs・IdentityColumnFixture＋IdentityColumnFixture.RemoteServer.g.cs・BackendParityEfCoreOnlyFixture＋BackendParityEfCoreOnlyFixture.RemoteServer.g.cs
  - ドリフトテスト：GeneratedFixtureDriftTests / PortableFixtureDriftTests / SqlitePortableFixtureDriftTests / MultiTargetPortableFixtureDriftTests / InMemoryFixtureDriftTests / QueryFixtureDriftTests / RemoteContractFixtureDriftTests / RemoteServiceFixtureDriftTests / BinaryFixtureDriftTests / SqlServerBinaryFixtureDriftTests / BinaryVoFixtureDriftTests / ConcurrencyFixtureDriftTests / MultiTargetRowVersionFixtureDriftTests / SqliteValueConversionFixtureDriftTests / UniquenessSqlServerFixtureDriftTests / SyncFixtureDriftTests / SyncVoFixtureDriftTests / SyncModelFixtureDriftTests / SyncKeyFixtureDriftTests / ComputedColumnFixtureDriftTests / IdentityColumnFixtureDriftTests / TranslatorParityFixtureDriftTests / TranslatorParityEfCoreFixtureDriftTests / TranslatorParityVoFixtureDriftTests / TranslatorParityEfCoreVoFixtureDriftTests / BackendParityFixtureDriftTests / BackendParityEfCoreOnlyFixtureDriftTests / BackendParitySqlServerFixtureDriftTests
  - 再生成は次の 1 コマンド（環境変数 `QUICKER_REGEN_FIXTURES` を立てるとドリフト検知と同一経路で上書き。実処理は FixtureDriftHarness）：

  ```powershell
  $env:QUICKER_REGEN_FIXTURES=1; dotnet test tests/QuickER.Tests/QuickER.Tests.csproj --filter "FullyQualifiedName~Drift"; $env:QUICKER_REGEN_FIXTURES=$null
  ```

  - 再生成後は環境変数なしで同じテストを流し、緑を確かめる
  - 同じコマンドで、ランタイムパッケージ用ソース 7 本・動くサンプルのチェックイン生成物・公開 API の承認ファイル・OpenAPI の説明書の承認ファイル・テストのエンジンの種の指紋の記録・影響の地図・機能 × 実装先の行列も書き直される（照合するテストと、Integration のプロジェクトへ向ける分は → `tests/QuickER.Tests/GeneratedFixture/CLAUDE.md`「同じコマンドで書き直すもの」）
  - **再生成は承認であって検証ではない**：差分が出たら、先に「利用者を壊す変更か」「乱数の引き方を意図して変えたか」を判断する。テンプレートの変更がパッケージの公開 API 面を変えるときは「regen → 再ビルド → regen」の 2 回が要る（1 回目は旧アセンブリの面で承認してしまう）
- ランタイムパッケージ 7 csproj の依存集合と公開 API 面の固定は → `src/QuickER.Runtime/CLAUDE.md`
- 生成テンプレート・固定フィクスチャ・DDL 生成・`PasswordBoxBehavior` に触るときは、対応するテスト（DialectDdlTableTests / PasswordBoxBehaviorTests / CSharpCodeGenerationServiceTests / GeneratedFixtureDriftTests）を必ず実行する

## 設計判断と不変条件の索引

ビルド・型検査では検出できず、壊すと静かに回帰する規則を、領域ごとに 1 項目 1〜2 行で並べる。各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガード（主なテストか影響の地図の名前）は詳細の場所に書く。

### 横断の規則

- **書き出す文字列（DDL・同期スクリプト・型の表記・生成コード・エクスポート・ツールの応答）は書式のカルチャに依らず同じ（数値・日時は InvariantCulture、`IgnoreCase` の正規表現は `CultureInvariant`）**：sv-SE の負号や th-TH の仏暦、tr-TR の大文字小文字、全角数字が出力や判定を壊す。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「カルチャのガード」

### 名前と制約名
- **図に保存する名前の同一性は `SchemaNames`（Model）だけが決める（前後の空白を除き `OrdinalIgnoreCase`）**：入口ごとに比較や `Trim`・`ToLowerInvariant` で書くと、Unicode の特殊な文字で表・列の組と答えが割れる。→ `src/QuickER.Model/CLAUDE.md`「名前の同一性（SchemaNames）」
- **制約名の安全化と名前の無い制約の既定名は `ConstraintNames` だけで組む**：写すと前後に空白のあるテーブル名で DDL と同期の制約名が食い違い、存在しない制約を外そうとして失敗する。→ `src/QuickER.Model/CLAUDE.md`「制約名の組み立て（ConstraintNames）」
- **既定の制約名は識別子の長さの上限に収め、上限は省略できない引数で受ける（経路は 2 つだけ）**：省略可能にすると黙って縮めない呼び出しが残り、DDL の適用が断られるか PostgreSQL で別の名前に切り詰められる。→ `src/QuickER.Model/CLAUDE.md`「識別子の長さの上限」
- **表の複製・貼り付け（`MainViewModel.CreateEntityCopy`）は、写した一意制約の名前が図の制約名とぶつかるときだけ名前を外し、GUI の一意制約名とリレーションの制約名の欄はツールと同じ判定（`ConstraintNames.IsTaken`・`IsForeignKeyNameTaken`）で重複を断る**：写したまま・素通しすると DDL に同じ制約名が 2 回出て、SQL Server・PostgreSQL・Oracle で断られる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「一意制約の GUI」
- **図の名前・型の表記に置けない文字の判定は Model の `NameControlCharacters` だけが持ち、DDL・同期の入口・C# 生成の診断とリテラルのエスケープ・ツールの入口が通す**：写しが割れると 1 か所だけ集合が変わり、ツールが改行入りの名前を図へ入れて DDL・生成の入口で初めて断られる。→ `src/QuickER.Model/CLAUDE.md`「名前に置けない文字（NameControlCharacters）」
- **名前の入力・ツール・方言切替は、受け付けない名前を入口と同じ判定（`DescribeViolation`）で知らせる**：判定を写すと入口ごとに食い違う。→ `src/QuickER.Model/CLAUDE.md`「名前の上限の通知（NameLimitNotes）」

### モデル

- **意味と視覚の分離**：`Entity`（Model）は座標・色を持たない。視覚状態は `EntityViewModel` と `EntityLayout`（Document）が持ち、エクスポータ・生成器は意味モデル `ErDiagram` だけを消費する
- **一意制約の正本は `Entity.UniqueConstraints`。未設定名は `SynthesizeName` で合成し、ぶつかる名前には番号を足す**：ぶつかると SQL Server・PostgreSQL・Oracle・MySQL で DDL・同期が名前の重複で失敗する。→ `src/QuickER.Model/CLAUDE.md`「一意制約」
- **列が NULL を持てるか（主キーの列は NULL 許容の印に依らず NOT NULL）は `ColumnNullability.AllowsNull` だけが決め、`IsPrimaryKey` と `IsNullable` を 1 つの式で組んで写さない**：DDL・同期スクリプト・差分・計画・C# 生成・GUI の読込の写しが割れると、DDL が NOT NULL で作った列に偽の差分が出る。MCP のツールホストは印を直接読まない（読むと要約の NOT NULL が GUI と食い違う）。→ `src/QuickER.Model/CLAUDE.md`「列の NULL 許容（ColumnNullability）」
- **主キーの実効順は `Entity.GetPrimaryKeyColumnsInOrder()` だけが決める**：素の `Columns.Where(IsPrimaryKey)` はビルドもテストも緑のまま、取込図でだけ列順へ退行する。→ `src/QuickER.Model/CLAUDE.md`「主キーの実効順」
- **主キーの順序を生成物・DBML へ載せるか告知するかの判定は `GetReorderedPrimaryKeyColumnNames()` だけ**：独自に変えると順序を明示していない図まで出力が変わる。→ `src/QuickER.Model/CLAUDE.md`「主キーの順序の出力判定」
- **リレーションの列対応の正本は `Relationship.ColumnPairs`（推測フォールバックなし）**：列ペア 0 件や解決不能な列の FK は DDL・差分の対象外として明示スキップする。→ `src/QuickER.Model/CLAUDE.md`「リレーションの列ペア」
- **グラフ保存の対象にしない印（`Relationship.ExcludeFromGraphSave`）は論理の印と独立で、多対多では効かず（GUI は無効・MCP は断る）、図ファイルには真のときだけ書く**：多対多で受け付けると効かない設定が図に残り、偽も書くと印を使わない図まで保存の中身が変わる。→ `src/QuickER.Model/CLAUDE.md`「グラフ保存の対象にしない印（ExcludeFromGraphSave）」
- **表の同期の対象にしない印（`Entity.ExcludeFromSync`）は同期だけに効き（DDL・差分は読まない）、図ファイルには真のときだけ書き、Excel 定義書と C# リバース（`[ExcludedFromSync]`）は運んで取り込み、DBML・Mermaid は告知し、DB 取込のマージは現在の図の印を保つ**：マージが印を運ばない取込の印を採ると、取り込み直すたびに印が消えて同期しないつもりの表を同期する。→ `src/QuickER.Model/CLAUDE.md`「同期の対象にしない印（ExcludeFromSync）」

### 方言の宣言
- **方言の違いは方言の宣言だけが持ち、宣言は既定値を持たない**：既定値を足すと能力を足したとき書き忘れた方言が旧来の値で黙って動く。→ `src/QuickER.Dialects/CLAUDE.md`「宣言は既定値を持たない」
- **図のテーブル名を最初の `.` でスキーマと表に分ける規則は `SchemaQualifiedName` だけが持つ**：別々の規則で分けると `a.b.c` のような名前で DDL と CRUD が別の表を指す。→ `src/QuickER.Dialects/CLAUDE.md`「スキーマ修飾名の分け方（SchemaQualifiedName）」
- **SQLite の外部キーの句の親の表名は `SqliteIdentifier.QuoteReferencedTable` の 1 か所で決め、違う DB の外部キーは作らずに注記する**：`REFERENCES` にスキーマを書くと DB を添付しても構文エラーで、ドットの表を親に持つ図の DDL・同期が流せない。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「スキーマをまたぐ外部キー」

### 図ファイル
- **Version 1 のまま足すフィールドは、読み手が欠落を無害に扱える形に限り、無害でなければ Version を上げる**：古い版で保存すると新しいフィールドが消える。ガードなし（設計判断）。→ `src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」
- **Id 重複・必須の値の欠落・図に無い表や列を指す参照の検査は `JsonStorageService.TryLoad` の 1 箇所で拒否だけを行い、修復しない。主キーの順序の古い Id・クエリの参照・レイアウトの余分なキーは断らない**：呼び出し側に散らすと起動時の復元が検証の外に残り、最悪経路でクラッシュする。キーの欠落を既定値（`NewTable`・`int`・新しい Guid）で埋めると上書き保存で元の内容が失われ、切れた参照は GUI がリレーション・列ペアを黙って読み飛ばして保存で消える。断らない参照は普通の操作・公開版の図で生じる。→ `src/QuickER.Document/CLAUDE.md`「図ファイルの読込検査」

### 取込

- **プロバイダの対称性**：5 方言は SchemaImporter／`DdlGeneratorBase` 派生／型マップ／実 DB 統合テストの同じ構造を持ち、インポータの基底クラス化は意図的に見送る。共有部品は `ForeignKeyRelationshipBuilder`・`UniqueConstraintImportBuilder`・`SchemaTableEntry`。→ `src/QuickER.Provider/CLAUDE.md`「プロバイダの対称性」
- **取込は宣言どおりだけを持ち帰り、持ち帰れなかったものは取込警告で告げる**：文言は `SchemaImportWarningText` だけが持ち、表示側は飾りだけ。黙ると後で DDL・同期が図全体ごと止まる。取込の範囲の正本は `docs/database.md`（.ja）。→ `src/QuickER.Provider/CLAUDE.md`「取込警告」
- **大文字小文字だけ違う表名・列名は後着を捨て、全解決点を序数一致で引く**：捨てるだけでは採用した表へ列・制約が混ざる。→ `src/QuickER.Provider/CLAUDE.md`「大文字小文字だけ違うテーブル名」
- **SQLite の取込は、名前が `quicker_sync_` で始まる表（前置きの正本は `SyncAuxiliaryNames`）を告知せずに外す。利用者の表に張ったトリガーは前置きで始まっても外さず、前置きを Provider に写さない**：外さないと、端末の DB をスキーマ同期で開いたとき補助の表が削除の差分に出て、全部を選んだ同期が補助の表ごと未送信の変更の記録を消す。トリガーを外すと再構築が作り直さずに消える。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「表の判別と PRAGMA」・`src/QuickER.Dialects/CLAUDE.md`「双方向同期の補助の物の名前（SyncAuxiliaryNames）」
- **QuickER が SQLite の DB の定義の原文（`sqlite_master` の `sql`）を流す経路は、流す前に `SqliteSchemaText` の 1 か所の判定（1 つの `CREATE` 文か）を通し、落ちた原文は流さずに取込警告 `SchemaStatementNotSingle` で名指しする。QuickER が開く SQLite の接続は開くたびに `ATTACH` を断る**：通さないと、`PRAGMA writable_schema` で書き換えた DB の原文の後ろの `ATTACH`・`COMMIT`・`VACUUM INTO` が QuickER の接続で実行され、取込・同期だけで利用者の DB の外のファイルを作り・ほかの DB を書き換える。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「DB の定義の原文を流す前の判定」
- **最初の `.` で分けて元へ戻らない表名は取り込まない**：別の表として読まれる。判定は `SchemaImportTableNames` の 1 つだけ。→ `src/QuickER.Provider/CLAUDE.md`「ドットを含むテーブル名」
- **出せない型表記は取込完了時に 5 方言すべてで告げる**：黙って入れると後の DDL・同期が全テーブルごと止まる。→ `src/QuickER.Provider/CLAUDE.md`「出せない型表記の告知」
- **取り込んだ型表記はその方言の DDL として再適用できる（不動点）**：再適用できない表記はその図を DDL にも同期にも使えなくする。→ `src/QuickER.Provider/CLAUDE.md`「取り込んだ表記の再適用」
- **Oracle の取込・接続テスト・同期の実行器の接続（`OracleConnectionStringFactory.Build`）は ODP.NET の文のキャッシュを使わない（`Self Tuning=false`）**：既定のキャッシュは違う文を流したプールのセッションに上限の約 12 手前までカーソルを溜め、同期を重ねると DDL の途中で ORA-01000 になって、暗黙のコミットで途中まで適用されたまま残る。→ `src/QuickER.Provider.Oracle/CLAUDE.md`「文のキャッシュを使わない」
- **取込・同期のコマンドは `DbCommands.Create` で作る**：生成箇所ごとに書くとタイムアウトが静かに漏れる。→ `src/QuickER.Provider/CLAUDE.md`「コマンドのタイムアウト」
- **`DbSslMode` の未指定はビルダーへ代入しないことで表し、保存は名前で行う**：既定値の代入で既存の接続文字列が変わり、整数保存では列挙の追加で無言の降格になる。→ `src/QuickER.Provider/CLAUDE.md`「接続文字列の TLS 要求水準」
- **方言ごとの取込の事実（PG の `pg_attribute`・Oracle の ENABLED の制約と除外する表・SQLite の PRAGMA と主キーの補正・SQL Server のテンポラル表・MySQL の範囲外の外部キー）**：外すと列ゼロ・DB に無い保証・取込全体の失敗・誤結合が起きる。→ `src/QuickER.Provider.PostgreSql/CLAUDE.md`「取込」ほか各方言の「取込」

### 型表記

- **型表記の比較は方言の `*TypeNotation.Normalize`（取込の表記）へ寄せ、差分・同期は `SyncDialectCapabilities.AreSameType` を通す**：素の比較だと同期しても消えない ALTER COLUMN が出る。→ `src/QuickER.Provider/CLAUDE.md`「型表記の比較は取込の表記へ寄せる」
- **`SqlTypeText` は構造的なホワイトリストで、括弧引数は数値・語・`*`、列定義句の密輸を断り、値リスト型に長さの上限を掛けない**：キーワード許可集合や数値限定にすると実在の型の 1 列で図全体が止まる。→ `src/QuickER.Provider/CLAUDE.md`「SqlTypeText の安全パターン」
- **`TryFormat` は書き出せない型（負のスケール・長さ無し・精度なし・方言の上限超え）を false で返す**：true だと方言切替が適用で失敗するか意味の違う型を黙って作る。→ `src/QuickER.Provider/CLAUDE.md`「TryFormat が書き出さない型」
- **クエリのパラメータには列の制約を当てない（可変長の長さ無しは無制限・固定長は入れない）**：巻き込むと動いているクエリが生成時エラーへ落ちる。→ `src/QuickER.Provider/CLAUDE.md`「クエリのパラメータの型解決」
- **スケールの符号は 3 箇所同時に許し、型マッパーは負のスケールを読まない**：片肺だと取り込んだ列のトークンが読み戻せない。→ `src/QuickER.Provider/CLAUDE.md`「スケールの符号」
- **精度なしの Decimal を 38 桁へ読み替えるのは方言切替（`DiagramTypeConverter`）だけ**：`TryFormat` へ移すとトークン・リバース・パラメータまで黙って 38 桁へ化ける。→ `src/QuickER.Provider/CLAUDE.md`「方言切替の精度の読み替え」
- **型マッパーは読み取る経路が読み書きできる型へ写す（ADO の SQL Server・SQLite はドライバが返す CLR 型、ほかの 3 方言は生成 EF Core のコードとそのプロバイダが読み書きできる型。PG の時間帯の語・timetz・inet、Oracle の LOCAL TIME ZONE と単位語、MySQL の tinytext、SQL Server の float(n)）。正規型の C# 型と違う写し方は型の表の宣言のセルの例外と docs の csharp-types の表の両方に書く**：違う型だと読み取りが `InvalidCastException` で表ごと使えないか、小数秒が落ちる。→ `src/QuickER.Provider/CLAUDE.md`「型マッパーは読み取る経路が読み書きできる型へ写す」
- **方言の型の上限と取込の表記**：上限の値・正規化の規則は方言の宣言。→ 各方言の CLAUDE.md「型表記」

### 差分と同期

- **同期は差分 → 方言中立の計画 → 方言の SQL の 2 段で、方言差は既定値の無い `SyncDialectCapabilities` で宣言する**：既定値があると足した能力を書き忘れた方言が黙って旧来の値で動く。→ `src/QuickER.Provider/CLAUDE.md`「2 段構造と方言の宣言」
- **同期の計画は DB の今の図を `LiveSchema` からだけ読み、表・列・制約の照合は識別の型の `Of` で作ったもので行う**：段ごとに文脈の live の図から索引・一覧を作り直すと、表の引き方・外部キーの解き方・実効名が段ごとに割れる。→ `src/QuickER.Provider/CLAUDE.md`「live の状態と識別の型」
- **同期の計画は同期後の事実を `PostSyncSchema` からだけ求め、どの時点の並びから求めるか（`PlanStage`）を呼び出しに書き、時点は 1 つへそろえない**：段ごとに求め直すと同じ材料の求め方が割れ、時点で答えの変わる材料（外す一意制約・同期後の一意制約・項目が外す外部キー）を違う時点の並びから読むと計画が変わる。→ `src/QuickER.Provider/CLAUDE.md`「同期後の状態と時点」
- **QuickER.Provider*（取込を除く）は列の NULL 許容の印（`Column.IsNullable`）を直接読まず `ColumnNullability.AllowsNull` を通し、差分・計画・同期スクリプト・DDL の注記は図の主キーの列の印に依らない**：図は主キーの列に印を持てる（図のファイルの手書き）ので、印を読むと同じ実効の図から違う計画を作る（偽の除外・前寄せの漏れ・SQLite の再構築の NULL 許容の列・注記の漏れ）。→ `src/QuickER.Provider/CLAUDE.md`「主キーの列の NULL 許容」
- **生成 SQL の固定文は英語が正本**：→ `src/QuickER.Provider/CLAUDE.md`「生成 SQL の固定文」
- **DDL をファイルへ書く入口（GUI の書き出し・CLI の `quicker ddl`・MCP の `generate_ddl`）は `DdlScriptFile.Write` を通し、CLI は 1 行目が目印のファイルだけを上書きする**：写すと入口ごとに文字コード・BOM が割れて同じ図の DDL のバイトが変わり、目印の比べ方を緩めると手で書いた SQL を黙って上書きする。→ `src/QuickER.Provider/CLAUDE.md`「DDL のスクリプトファイルの書き出し（DdlScriptFile）」
- **CLI の `quicker ddl` と MCP の `generate_ddl` は、図と違う方言を明示されると `DiagramDialectSwitch.Switch` の 1 か所で GUI の対象 DBMS の切替と同じ型の変換を図の写しに掛けて書き、同じ方言では図をそのまま書く（図のファイルは変えない）**：変換しないと書かれたままの型を別の方言の DDL にして DB に断られ、同じ図・方言の DDL が GUI と CLI・MCP で割れる。入口ごとに写すと変換の結果と名指す列が CLI と MCP で割れる。→ `src/QuickER.Provider/CLAUDE.md`「図と違う方言の DDL（DiagramDialectSwitch）」
- **制約名の安全化と既定名の正本は Model の `ConstraintNames`、識別子は 5 方言対称に分割クォートする**：方言側に写しを置くと DDL と同期の名前が割れる。→ `src/QuickER.Provider/CLAUDE.md`「制約名の正本と識別子の分割クォート」
- **SQL の信頼境界（動的 SQL の二段エスケープ・`--` コメントは `SqlComment.Sanitize`・型は `SqlTypeText`・名前の入口検証）**：外すと名前 1 つで同期が壊れるか別の表の制約を外す。→ `src/QuickER.Provider/CLAUDE.md`「SQL の信頼境界」「利用者が付けた名前の上限」（C# 側は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「名前・型文字列の信頼境界（C# 生成側）」）
- **利用者が付けた名前は縮めずに DDL・同期の入口で上限と表せない文字を断る**：名前を拾い忘れた種類だけが黙って DB に届く。→ `src/QuickER.Provider/CLAUDE.md`「利用者が付けた名前の上限」
- **差分は大文字小文字だけ違う表・列を live の綴りへ揃えた複製で組み、外部キーの既定名と一意制約の合成名は揃える前の図から求める**：揃えないと引用識別子の方言でスクリプトが相手を指せず、揃えた綴りから名前を求めると、上限で縮めた既定名のハッシュが DDL と食い違って偽の作り直しが出る。→ `src/QuickER.Provider/CLAUDE.md`「差分の名前の綴り」
- **複合外部キーの列ペアは差分で並びを比べず、DDL・同期は参照先の（同期後の）キーの並びで出す**：並びのまま付け直すと失敗し、差分が並びを比べると永久に食い違う。→ `src/QuickER.Provider/CLAUDE.md`「複合外部キーの列ペアの並び」
- **外部キーの作り直しは `AlterForeignKey` 1 項目へ畳み、計画の入口で展開する。差分は外部キーを本数で比べる**：2 項目のままだと既定の追加だけが名前の重複で失敗する。→ `src/QuickER.Provider/CLAUDE.md`「外部キーの作り直しの畳み込み」
- **一意制約の差分は名前の段 → 列の並びの段で組み（DB の同じ制約かは列の並びで、一意性と外部キーの支えは列集合で比べる）、同じ実効名・並びだけ違う追加と削除は `AlterUniqueConstraint` へ畳んで展開する。追加・作り直しの列の並びが、同期後も残る live の一意制約と同じなら、その一意制約の変更を前提にする項目として外す**：列集合だけで組むと名前を保った制約の追加が同じ名前で失敗し、展開を外すと作り直しが黙って消え、残る一意制約を見ないと既定の選択で同じ列に一意制約が重なる（Oracle は ORA-02261）。→ `src/QuickER.Provider/CLAUDE.md`「一意制約の差分」
- **CREATE TABLE の制約行は `TableConstraintLineBuilder` が単一正本（表を作る文が黙って捨てる同じ列の並びの一意制約は、宣言 `CreateTableUniqueConstraints` の方言＝PostgreSQL で表の後ろの ALTER TABLE へ分ける）、DB の一意制約の照合キーは `UniqueConstraintKey`（表＋名前＋列集合）**：再インライン化すると同期で作った表だけ UNIQUE が無くなり、分けないと PostgreSQL で作った表の一意制約が図より少なく次の比較で追加が出て、キーから名前を外すと双子の一意制約の片方が残って列の変更が止まり、名前の無いものを列集合で組むと SQLite の並び違いの双子の片方の削除で両方が消える。→ `src/QuickER.Provider/CLAUDE.md`「一意制約の照合キーと付け直し」
- **主キーの同期は 3 フェーズで、旧主キーに支えられた FK を外して付け直し、新しい主キー列は NOT NULL にする**：→ `src/QuickER.Provider/CLAUDE.md`「主キーの同期」
- **DB が主キーへ入れられない計算列（既定値なしの宣言 `ComputedColumnInPrimaryKey`＝SQL Server は NULL 許容の計算列・MySQL はどの計算列も）を新しい主キーへ入れる主キーの変更は、除外の周の前の規則 `ExcludePrimaryKeyChangesOntoComputedColumns` が外して `PrimaryKeyOnComputedColumn` で名指しし、主キーに入る計算列には NOT NULL 化の列の変更を足さない**：外さないと主キーの解除の後に付与が断られ（8111・3106）、MySQL では主キーが消えたまま残る。計算列へ NOT NULL 化を足すと SQL Server が 4928 で断る。→ `src/QuickER.Provider/CLAUDE.md`「主キーの同期」
- **候補キーは列の集合の完全一致で、暗黙に付け直すすべての外部キーについて証明し、証明できない付け直しは警告して暗黙コミットの方言では最後へ回す**：並べないと警告していない外部キーまで巻き添えで消え、主キーの変更の付け直しにだけ掛けると、参照先の一意制約を外しながら列の変更で付け直す外部キーが名指しされずに消えたまま残る。→ `src/QuickER.Provider/CLAUDE.md`「候補キーの証明」
- **暗黙コミットの方言の外部キーの追加は、そのまま付け直す → 参照アクションだけを変える作り直し → 親か列の組を変える作り直し → 新しい外部キー → 候補キーを証明できないの順に並べる（組み立ての `ForeignKeyAddOrder` の 1 か所）**：新しい外部キーか親を移す作り直しを既存の行（親の無い値）が断ると、後ろの付け直しが走らず外した外部キーが消えたまま残る。参照アクションだけの作り直しを順位 0 に混ぜると、定義で断られる形（SQL Server の NOT NULL の子の列への SET NULL）がそのままの付け直しの前に残る。→ `src/QuickER.Provider/CLAUDE.md`「外部キーの追加の並び」
- **前寄せ（判定は `Refusals.FindCertain`・移すのは `MoveFirst.Apply`）は先頭の位置で断られる文を選ぶ。キーの削除の組は後ろで付け直す削除を最後へ回し、付け直すキーが 2 つ以上なら一意制約の作り直し 1 つを取り下げて名指しし、取り下げた項目を除いて選択からやり直す（`UniqueRebuildWithdrawal`）**：同期後の両端で判定すると通る文を先頭へ移し、断られる文が元の位置に残って、その間に外した制約が消えたまま残る。付け直す削除を組の前に置くと、それが通った後に組の最後が断られ、作り直す一意制約が消えたまま残る。→ `src/QuickER.Provider/CLAUDE.md`「外部キーの暗黙の外し直し」
- **外部キーを張ったまま列を伸ばす変更を DB が受けるかは、既定値なしの宣言 `ForeignKeyColumnWidening` と取込の列の最大バイト数（MySQL だけが埋める・図に保存しない）で `WidensForeignKeyColumnInPlace` の 1 か所が決め、前寄せは受ける変更を断られる文に数えない。事実の無い列・割り切れない事実・文字集合を変える変更は断られる文に数える（保守側）**：数えると、MySQL が受ける子の端の長さだけの変更を前寄せし、断られる親の変更が後ろに残って、その間に外した外部キーが名指しされずに消えたまま残る。→ `src/QuickER.Provider/CLAUDE.md`「外部キーの暗黙の外し直し」
- **親のキーが外部キーを支えうるか（MySQL は参照する列を先頭に並べるキーも）は `CanSupportForeignKey` の 1 か所で決め、前寄せ・一意制約の削除の警告・主キーの変更の外し直しが通す**：写しが割れると、MySQL で前寄せした一意制約の削除を警告が名指しせずに 1553 で断られ、警告を飛ばした外部キーを外し直しも付け直さない。→ `src/QuickER.Provider/CLAUDE.md`「外部キーを支えうるキー」
- **前寄せのキーの削除で、ほかのキーが残れば外部キーが残るかは既定値なしの宣言 `ForeignKeySupportAfterKeyDrop` で決め（Oracle は外部キーが結んだキー 1 つ＝取込の事実 `ForeignKeyBindings`・事実が無ければ結んでいるとみなす、MySQL は参照する列と列も並びも同じキー）、列集合の `CanSupportForeignKey` で数えない**：数えると、Oracle で結んだ主キーの解除・MySQL で並びの違うキーか長いキーしか残らない削除を前寄せせず、断られる前に外した兄弟の外部キーが消えたまま残る。→ `src/QuickER.Provider/CLAUDE.md`「外部キーを支えうるキー」
- **外部キーの暗黙の外し直しは付け直せない外部キーを外したまま残さない。「この同期で型が決まる列」は `PostSyncSchema.TypeDecidingColumns`、型の食い違いは組単位で `IsMismatchedUnacceptedPair` の 1 か所が決める。列が空でないと通らない列の変更を挟んで外して付け直す制約は、`RefusableChangeNaming.Constraints` が全部名指しする。外し直さない方言の前寄せの型の判定は、既定値なしの 3 値の宣言 `IncompatibleForeignKeyTypeVerdict`（断る・受ける・分からない）で読み、断ると測った組を先に、分からない組は必ず断られる文が無いときだけ前寄せする**：暗黙コミットの方言で外部キーが消えたまま残る。DB が受け入れている型の違う外部キーを偽の型の食い違いで残し、主キーの解除が必ず失敗する。Oracle で行のある列の精度を下げると、名指しされずに外した制約が消えたまま残る。DB が受ける列の変更を前寄せすると、その変更が先頭で通り、断られる文が後ろに残る。→ `src/QuickER.Provider/CLAUDE.md`「外部キーの暗黙の外し直し」
- **暗黙コミットの方言では、既存の行で断られうる文の前で外して後ろで付け直す制約と後の変更のために外す制約を、`RefusableChangeNaming.Constraints` が `ConstraintRebuildAroundRowDependentChange` で全部名指しする（live のキーの列集合を含む主キー・一意制約は証明して名指ししない。Oracle〔既定値なしの宣言 `UniqueConstraintComparesPartiallyNullKeys`〕は、構成列が全部 NULL 許容の一意制約を一意制約の追加の証明に使わない）**：名指ししないと、データで文が断られたときに外部キー・主キー・一意制約が知らされずに消えたまま残る（Oracle の ORA-02299 を含む）。→ `src/QuickER.Provider/CLAUDE.md`「既存の行で断られうる文の名指し」
- **暗黙コミットの方言で、断られるとみなす文（前寄せの等級 Presumed）を前寄せした計画は、後ろに残った断られるとみなす文の前で外して後ろで付け直す制約を `ConstraintRebuildAroundPresumedRefusal` で名指しする（必ず断られる文を前寄せした計画では名指ししない）**：名指ししないと、Oracle の測っていない型の組の列の変更・MySQL の子の端のキーの削除が 2 つある同期で、前寄せした文が通って後ろの文が断られ、外した外部キーが知らされずに消えたまま残る。→ `src/QuickER.Provider/CLAUDE.md`「外部キーの暗黙の外し直し」
- **選んだ外部キーの追加・作り直しを警告で名指しする名前は、スクリプトが付ける名前（`SelectedForeignKeyName`）の 1 か所で作る**：名前の無い同じ組の 2 本目の警告が、DB にある無関係な外部キーを名指しする。→ `src/QuickER.Provider/CLAUDE.md`「外部キーの暗黙の外し直し」
- **選んでいない変更を前提にする項目は外して名指しし、依存先を自動で選ばない**：そのまま実行すると存在しない表・列を参照して失敗するか部分的な定義のまま成功する。→ `src/QuickER.Provider/CLAUDE.md`「選んでいない変更を前提にする項目」
- **選んだ外部キー・一意制約の追加（追加する表の一意制約を含む）の名前が、同期後も残る DB の制約と方言の名前の範囲（`ConstraintNameScope`）で同じなら、Oracle では同じ定義の外部キーが残るなら、その削除を前提にする項目として外して名指しする（判定は `RemainingLiveConstraints` の 1 か所。MySQL は同じ表の外部キーと一意制約も重なるとみなす。範囲はスキーマの中だけで、修飾の無い名前は既定値なしの宣言 `UnqualifiedTableSchema` のスキーマ〔SQL Server は dbo・PostgreSQL は public〕とみなす）**：外さないと、制約を同じ名前で別の表へ移した図・名前だけを変えた外部キー・一意制約の名前を保って名前を変えた表を既定の選び方で流すと追加が断られ、暗黙コミットの方言では前の文が適用されたまま残る。スキーマを比べないと、別のスキーマの同じ名前との重なりで DB が受ける追加・作り直し・表の追加を外す。→ `src/QuickER.Provider/CLAUDE.md`「選んでいない変更を前提にする項目」
- **計画が選んだ項目を外す規則（`SelectionRules` の `Exclude*`）は、どれも同じ形の `SelectionRule` で、規則の表（`SelectionRules.BeforeRounds`・`EachRound`）に並べ、何も外れなくなるまで繰り返す周（`PlanSelection.ExcludeUntilStable`）が表を順に回して取り下げを当てる（当て方は `SelectionWithdrawals.Apply` の 1 か所）。規則は同期後の事実を状態（`SelectionState`）から読んで自分で求め直さず、状態は並びごとに 1 つで、取り下げで並びが変わるたびに周が作り直す。規則の並びは仕様で、規則は周の中からだけ使い、項目を外さずに積む警告（作れる方言の SET NULL）は周の後に、周が止まったときの状態で 1 回だけ決める**：状態を作り直さないと、後ろの規則と周の後の警告が外す前の事実で判定する。周の外で外すと、周の中の判定が外れた項目を選ばれていると数えたまま残り、追加が名指しなしに DB で断られる。周の中で警告だけを積むと、後の周で外れた外部キーの警告が残る。→ `src/QuickER.Provider/CLAUDE.md`「除外の周」
- **計画（`SyncPlan`）は文（`SyncStep`）の並びを持ち、文は由来と外して付け直す対を持つ。方言ビルダーと入口の検証は文だけを読み、製品のコードは文から差分の項目を作らない。計画器は選択の前半で自分で作った差分の項目に印（`SchemaDiffItem.PlanMark`）を付け、計画・同期スクリプト・警告・画面は印を読まない（読むのは組み立てが項目を文へ写す `SelectedSteps` の 2 か所だけ）**：方言ビルダーが文のほかの形を読むと、計画器の作った文と違う物から SQL を組む経路ができる。印を付け忘れると計画器が足した項目が利用者の選んだ項目に見え、計画・画面が印を読むと印を持たない項目と振る舞いが割れる。→ `src/QuickER.Provider/CLAUDE.md`「計画の文と由来と対」
- **`SyncPlanner.BuildPlan` は計画器（`StepPlanner.Plan`）が作った文の並びの計画をそのまま返し、文で表せない項目は名指しした `InvalidOperationException` で断る**：黙って項目を計画から落とすか、方言ビルダーの奥で別の例外になる。→ `src/QuickER.Provider/CLAUDE.md`「2 段構造と方言の宣言」
- **文の型で振り分ける所（`StepSections.SectionOf`・基底と Oracle のビルダーの `AppendStep`・`SqlNameText.PlanNames`）は、セクションに入る文の型の全部を腕に持ち、知らない型は名指しの例外にする**：文の型を足したのに振り分けへ足し忘れると、その文が SQL に出ないか、その名前が検証されない。→ `src/QuickER.Provider/CLAUDE.md`「文を読む方言ビルダー」
- **同期スクリプトの入口の名前の検証は、スクリプトに書く名前だけを見て、文の型の名前を運ぶメンバーは、名前の出どころの宣言か理由つきの「名前でない」の一覧のちょうど一方にある（DDL 生成の入口は図の全部の名前を見る）**：書かない名前で断ると、選択から外した列や取り込んだ表のほかの名前のせいで、その表を同期で変えられない。メンバーを足して宣言を忘れると、その名前だけが検証されずに SQL へ届く。→ `src/QuickER.Provider/CLAUDE.md`「利用者が付けた名前の上限」
- **計画器の入口（`StepPlanner.Plan`）を呼ぶのは製品の入口 `SyncPlanner.BuildPlan` の 1 か所だけで、逐次 DDL の方言は選択 → 組み立て（`SequentialScheduler`）→ 評価 → 前寄せと取り下げの輪 → 前後の名指し、再構築の方言は選択 → 組み立て〔`TableRebuildScheduler`〕→ 評価で計画を組む。外し直しは、宣言の表（`RebuildDeclarations` の `Require*`）が「選んだ文を流す間、外れていなければならない制約」を答え、付け直せない制約は外さず、同期後に在れば対で付け直す。組み立ては文だけを組み、差分の項目も警告も作らない**：組み立てを変えると同期スクリプトの文の並び・前寄せ・外し直しが黙って変わり、入口をほかの所から呼ぶと製品の計画と別の経路で計画を作る所が増える。表から抜けた宣言は一度も流れず、外れていなければならない制約を外さない計画が DB で断られる。→ `src/QuickER.Provider/CLAUDE.md`「逐次 DDL の組み立て」
- **項目を外さずに積む警告は、評価の規則（`AssessmentRules` の `Warn*`）が返し、積む順は規則の表の順、同じ値を重ねるかは警告の種別（`AssessmentRules.Add` の 1 か所）で決まる。規則を呼ぶのは規則の表を流す `AssessmentRules.Assess` だけ。警告の並びは選択の名指し → 評価の規則 → 取り下げの名指し → 断られうる文の前後の名指し（前後の名指しは表に入れない別の関数 `RefusableChangeNaming`）。評価は差分の項目を作らない**：表から抜けた規則は一度も流れず警告が黙って消え、規則を呼ぶ所が増えると同じ警告を 2 回積み、積む順が割れる。一意制約の削除の警告を値で重ねると、Detail が同じ文字列になる別の外部キーの警告が 1 件に畳まれる。→ `src/QuickER.Provider/CLAUDE.md`「計画の評価の規則」
- **計画器の位置の状態（`ConstraintState`）は制約を外す・付ける文と表の作成・削除だけを当て（表の作り直しの文は当てず、再構築の方言の計画は歩かない）、逐次 DDL の方言の文の並びを歩いた終わりの状態は同期後に在る制約と合う。必ず断られる文の前寄せ・前後の名指しは文で書き（`Refusals`・`MoveFirst`・`RefusableChangeNaming`）、前寄せの組から一意制約の作り直しを取り下げたら、取り下げた項目を除いて選択からやり直す（`UniqueRebuildWithdrawal`）**：当て方を誤ると身元と残す外部キーが割れて前寄せ・名指しが誤った答えになり、取り下げの後に前寄せだけをやり直すと取り下げる前に決めた警告と外部キーの追加の並びが見直されない（除外の不動点が破れる）。→ `src/QuickER.Provider/CLAUDE.md`「位置の状態と歩き」
- **テーブル再構築の合成（`TableRebuildSynthesis.Synthesize`）を呼ぶのは再構築の方言の組み立て（`TableRebuildScheduler`）の 1 か所で、解決できない項目は畳まずに残し、作り直す理由になる項目が 1 つも解決できない表は作り直さない。どの表を作り直すかの判定は入口 `TableRebuildSynthesis.RebuiltTables` と共有する**：畳んだ項目がセクションに二重に残り、解決できない項目が何も変えずに成功扱いになり、作り直す理由の無い表で何も変えない再構築が走る。判定を写すと、スクリプトは作り直すのに判定器が列の追加の文で試す（またはその逆の）食い違いが残る。→ `src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」
- **構成列の削除は方言に依らず同じ形で扱い、列が 1 本も残らない表の列の削除は外す**：方言ごとに断られる・黙って消える・縮むと結果が割れる。→ `src/QuickER.Provider/CLAUDE.md`「構成列の削除と列が残らない表」
- **列の無い表は `SqlTableShape` の 1 つの判定で、DDL は入口で図全体を止め、同期は計画が表の追加を外して名指しし、同期スクリプトの入口も断る（5 方言同じ）**：通すと 4 方言が `CREATE TABLE t ( );` の構文エラーで断り、PostgreSQL だけ取り込み直せない表ができる。→ `src/QuickER.Provider/CLAUDE.md`「列の無い表」
- **同じ名前（`SchemaNames` の規則）の表・表の中で同じ名前の列を持つ図は、Model の `DiagramNameDuplicates` の 1 つの判定で、DDL 生成と差分同期の入口（`SchemaDiffService.Compute`）が名指しして図全体を断る（5 方言同じ・DB の側の同じ名前は断らない）**：通すと DDL が同じ表・列を 2 回作って DB に途中で断られ、差分は名前で表を組めずに同じ表の追加を 2 つ出す。→ `src/QuickER.Provider/CLAUDE.md`「同じ名前の表と列」
- **既定の主キー名（`PK_{SafeName(表)}`）が同じになる表は、主キーの名前がスキーマで重なれない方言（SQL Server・PostgreSQL・Oracle）の DDL が図全体を断り（宣言 `PrimaryKeyNamesShareSchema`）、同期は計画に残る主キーが重ならなくなるまで外して名指しする（`ConstraintNamesCollide`）**：通すと 2 つ目の主キーの付与が DB に断られる。DDL の宣言が同期の制約名の範囲と割れると、断るべき方言で通すか、作れる方言で断る。→ `src/QuickER.Provider/CLAUDE.md`「同じ名前の表と列」
- **DDL と差分は論理の制約（`IsLogical`）を除いた DB の図（`LogicalConstraints.ForDatabase`）を入口の 3 か所で作って下流へ渡し、論理の制約と同じ列の DB の制約の削除は作り直しへ畳んだ後に外す（`LogicalConstraintDrops`）。取込のマージは印を運ばない取込で現在の図の論理の制約を保つ**：下流で印を読むと経路ごとに写しができ、畳む前に外すと作り直しの追加だけが残って同じ名前で断られ、マージが保たないと取り込み直すたびに論理の制約が本物に戻って DB に作られる。→ `src/QuickER.Provider/CLAUDE.md`「論理の制約と差分」
- **同期スクリプトのセクションは固定順で、表の削除を追加より前に置く**：追加が先だと引き継いだ一意制約の名前がぶつかる。→ `src/QuickER.Provider/CLAUDE.md`「セクションの順序」
- **説明の空欄の判定は `DescriptionText` だけ、BMP の外の文字は方言の宣言で扱う**：経路ごとに判定すると適用直後に偽の差分が出る。→ `src/QuickER.Provider/CLAUDE.md`「説明の空欄と表せない文字」
- **方言が表せない参照アクションは比べる前に実効値へ畳む**：取り込み直すたびに作り直しの差分が出る。→ `src/QuickER.Provider/CLAUDE.md`「参照アクションの畳み込み」
- **SET DEFAULT の外部キーの NOT NULL の子の列の警告（SQL Server）は、選んだ外部キーの追加と組み立てが足した付け直しの両方の腕で、子の列の NULL 許容を同期後の値（`PostSyncSchema.AllowsNull`）で読み、DB の既定値（取込の `ColumnDefaults`）のある列は数えない**：図の値で読むと、DB では NOT NULL・図では NULL 許容の列へ、NULL 許容化を選ばずに外部キーだけを足す同期が警告なしに断られ、逆向きでは当てはまらない警告が出る。付け直しの腕が無いと、DB の SET DEFAULT の外部キーの子の列を NOT NULL にする同期の付け直しが Msg 1762 で警告なしに断られる。→ `src/QuickER.Provider/CLAUDE.md`「参照アクションの畳み込み」
- **計算列の型の変更の項目と、NULL 許容化だけを外した代わりの項目の列は、`SchemaDiffService.TypeOnlyChangeColumn` だけで作る**：主キーの印を図のまま残すと、図で主キーへ足した計算列の型だけを選ぶ同期で MySQL・PostgreSQL が選んでいない NOT NULL を書く。→ `src/QuickER.Provider/CLAUDE.md`「計算列と主キーと同じ列集合の一意制約」
- **計算列かは DB の列だけで決め（`computed = lcol.IsComputed`）、DB の計算列の NULL 許容は差分に出さず、主キーと同じ列集合の一意制約は持てない方言で比較から外して DDL で省く**：比べると意味のない ALTER COLUMN や永久に消えない差分が出る。図の印でも計算列とみなすと、図でだけ計算列にした列（DDL は普通の列として作る）の型と NULL 許容が同期できない。→ `src/QuickER.Provider/CLAUDE.md`「計算列と主キーと同じ列集合の一意制約」
- **列の変更は図に無い列属性をカタログから読み直して保ち、既定値のある列の型の種類の変更は警告する**：保たないと照合順序・既定値・生成列の式が黙って消える。→ `src/QuickER.Provider/CLAUDE.md`「列の変更が保つ属性」
- **SQLite の再構築の合成は live の列オブジェクトを保ち、失う属性を警告し、写す列が無くても行を保つ。取込が捨てた物（`SchemaImportWarningKinds.RebuildLosesTableContent` が真の取込警告）のある表は作り直さず、作り直す項目を外して名指しする**：図の列へ差し替えると一意制約が消え主キーの順序が変わり、捨てた物のある表を作り直すとその列・外部キーがデータごと黙って消える。→ `src/QuickER.Provider/CLAUDE.md`「テーブル再構築の合成」
- **SQLite の再構築で rowid の別名（宣言の型 `INTEGER` の単一列の主キー）になり、live では別名でなかった写す列は、移送の前に NULL を断る（印は `TableRebuildPlan.RowidAliasNullGuardColumn`、判定は既定値の無い宣言 `SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull`）**：外すと、主キーの付与・移動・型の `INTEGER` への変更・複合の主キーの縮小と、DESC の主キーの表の作り直しで写した NULL が採番の値に変わってコミットし、その列の外部キーが無関係な親を指す（ほかの方言は NOT NULL で断る）。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「rowid の別名へ写す列の NULL」
- **SQLite の同期実行器は外部キー違反（子の表ごとの検査・同期の前から「foreign key mismatch」で断られる子の表は比べない）とビューの破損と発火できないトリガーを前後で比べる（トリガーの判定は `SqliteTriggers` の 1 か所）。切り替えた PRAGMA は接続をプールしないので接続と一緒に消える**：DB 全体で判定すると既存の孤児行や親の列が一意でない外部キー 1 つで無関係な同期が失敗する。トリガーを比べないと、作り直しはトリガーの本文を検証しないので、消した列・表を参照するトリガーを残して同期がコミットし、発火したときに初めて断られる。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「同期実行器」
- **SQLite の同期は、DB のビュー・トリガー・索引（図に無い）を読めなく・発火できなく・作り直せなくする変更を計画の段で外して名指しする（`TableChangeBreaksDependentView`・`TableChangeBreaksDependentTrigger`・`TableChangeBreaksDependentIndex`）。判定は取込が持ち帰る `ILiveDependentCheck`（`SqliteLiveDependentCheck`＝スキーマだけを写したメモリの DB で試す）で、計画全体で試して壊れるときだけ表ごとに切り分ける。写しで変える文が断られた表（STRICT など）の上の物は壊れると数える。写せない表の上のビュー・トリガーと、同じ同期のキーの変更で壊れるトリガーは計画の段で判定せず、実行器の前後の比較が最後に拾う。同期の前に写しで作れない索引（DB の外の照合順序・関数）は数えない**：外さないと、実行器が壊れたビュー・トリガーを見つけて無関係な変更ごと同期を巻き戻し、索引の作り直しの失敗で同期全体が巻き戻る。判定の形を誤ると、壊れない変更に偽の警告を出してその変更を外す。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」
- **SQLite の同期は、列を位置で読み書きするビュー・トリガー（列の並びを書いた `SELECT *`・列の並びの無い `INSERT`）が同期の後に別の列を指す変更（並べ替え・真ん中の列の名前の変更・表をまたいで列の数が打ち消し合う変更）を計画の段で外して `TableChangeShiftsPositionalDependent` で名指しする（判定は `ILiveDependentCheck` の `PositionalDependentsOf`・`ViewsReadingOtherColumnsAfter`）**：読める・発火できるまま別の列を指すので、破損の判定も実行器の前後の比較も拾わず、同期がビュー・トリガーの意味を黙って変えてコミットする。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「計画の段のビュー・トリガー・索引の判定」
- **SQLite の同期は、DB の外で登録した照合順序・関数を使う物（索引・関数の仮想の生成列）で作り直せない表の作り直しを、取込が捨てた物と同じ範囲で外して名指しする（`TableRebuildBlockedByExternalDefinition`。判定は取込の `SqliteRebuildBlockers`）**：外さないと、照合順序の索引が 1 つある DB でどの表の作り直しも RENAME で断られ、無関係な変更ごと同期が巻き戻る。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「DB の外の照合順序・関数」
- **SQLite の同期は、作り直さない STRICT の表へ宣言の型が INT・INTEGER・REAL・TEXT・BLOB・ANY でない列を足す変更を計画の段で外して `AddColumnTypeRefusedByTable` で名指しする（判定は取込の事実 `ITableColumnTypeRestriction` と `SqliteStrictTypes.Accepts` の 1 か所）**：外さないと、STRICT の表がその `ADD COLUMN` を断り、無関係な変更ごと同期全体が巻き戻る。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「STRICT の表への列の追加」
- **SQLite の同期は、親のキーが DB の外で登録した照合順序を使う表への外部キーの追加・作り直しを計画の段で外して `ForeignKeyToUncheckableParentKey` で名指しし、子の表をその同期で足すなら表の追加ごと外す（事実は取込の `UncheckableParentKeys`。子の表が同期の前から検査できなければ外さない）**：外さないと、実行器の後の外部キーの検査が断られ、無関係な変更ごと同期全体が巻き戻る。外部キーだけを外すと、図の外部キーの無い表が黙って作られる。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「同期実行器」
- **QuickER 自身が SQLite で結果を読まない文（DDL・PRAGMA）を実行するのは `SqliteScripts` だけで、`ExecuteNonQuery` を使わない**：行の無い表への `ADD COLUMN … NOT NULL` の後ろの文が断られると、`ExecuteNonQuery` は例外を出さずに後ろを飛ばし、同期の実行器が部分適用をコミットする。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「同期実行器」
- **QuickER が SQLite のファイルを開く接続は `SqliteFileConnections.Create` だけが作り、プールしない**：プールした接続は閉じた後もファイルを掴み、操作の直後に利用者がファイルを移動・削除すると Windows で共有違反になる。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`「ファイルを掴まない接続」

### C# 生成

- **CodeGen.CSharp は DB 非依存（型解決はプロバイダ側・`CSharpTypeInfo` の辞書を入力に受ける）**：Provider が CodeGen.CSharp を参照する契約が崩れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「DB 非依存」
- **生成 DbContext の `HasColumnType` は、型マッパーが `EfCoreColumnType` を入れた列（PostgreSQL と SQL Server の、プロバイダの既定の対応で正しく書けない列）にだけ出し、値はマッパーの固定の綴り**：出さないと EF Core で書けないか（SQL Server の money は小数を 2 桁へ丸めて保存し、datetime・smalldatetime は datetime2 で送られてサーバーが変換し、smalldatetime の 29.999 秒を切り下げ・datetime の範囲の外へ丸まる値を 23:59:59.997 で保存して QuickER 版と食い違い、PostgreSQL の money は条件を断られ、PostgreSQL の time は interval で送られて範囲の外の値の日の部分を黙って落として保存する）、全列に出すと可搬図の出力が方言ごとに割れ代替の string の列でモデルが組めない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「EF Core に教える列の型」
- **生成の単発オプションのケースは「既定へ戻した比較用」と照合して空振りを検出する**：オプションが出力を変えない空振りが見えなくなる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「生成の単発オプションのケース」
- **DB が値を作る列（rowversion・計算列・採番列）は別々のマーカーで書き込みから外し、共用しない**：共用すると版の解決が計算列を版と誤認し、主キーの採番列を外すとキー無しの INSERT になる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「DB が値を作る列の書き込み除外」
- **rowversion の書き込み除外は `dialect_assigns_store_generated` ＋ `repositories` のときだけ**：方言を持たないスコープでフラグを単独で読むと意味が崩れる。→ 同上「行バージョン列（store-generated）」
- **計算列は `[ComputedColumn]`・採番列は `[IdentityColumn]` で方言に依らず外し、DDL・同期の注記は単一の正本から出す**：注記が方言名の分岐に散る。→ 同上「計算列・生成列」「DB が値を拒む採番列」
- **マルチターゲット（sqlserver と sqlite）の 2 方言の型マッパーは、どちらかの方言の図に書ける型の名前を同じ C# 型へ写す（食い違いは理由つきの一覧だけ）**：片方のマッパーだけが知る名前が増えると、その型の列を持つ図のマルチターゲットの生成が `CodeGen_Error_TypeMismatch` で断られる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「マルチターゲットの 2 方言の型の一致」
- **マルチターゲット × rowversion は型統合・NULL 許容化・トークン不刻印で成り立つ**：版ガードがリバースで黙って消える。→ 同上「マルチターゲット × rowversion」
- **FK 列は親側列の値オブジェクト型を共有し、列名→VO 型の独自解決を下流に作らない**：EF Core のモデル検証が FK と PK の CLR 型不一致で落ちる。→ 同上「FK 列の値オブジェクト型統一」
- **`[Column]` は常時付与で、生成ランタイムの列判定は `[Column]` を許可リストとして読む**：手書きプロパティが実在しない SQL 列に化ける。→ 同上「Column 属性は常時付与」
- **同義の型表記は verbatim 併記（`NativeType`）で保存し、大小だけの違いは刻まずマージ取込が現在図の綴りへ戻す**：リバースで型表記が変わり、次の同期が全列へ `ALTER COLUMN` を出す／SQLite の図で取り込むたびに `int` が `INT` へ変わり置換の確認が出る。→ 同上「同義の型表記の保存（verbatim 併記）」
- **層別フォルダ出力は層判定の正本 `LayerOf`・名前空間の出所の記録・固定 infra の public 化で成り立つ**：層分けの ON / OFF で生成テキストが食い違う。→ 同上「層別フォルダ出力と出力先」
- **`CodeSubdirectory` は名前空間に追随せず、合流点は `GeneratedFilePlanner.Plan` の出口 1 箇所**：非分割で素通りするか、手書き partial が `.Generated.` 名前空間になる。→ 同上「出力先のサブフォルダ」
- **ランタイム配布は 7 パッケージ（`QuickER.Runtime` / `.SqlServer` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.AspNetCore` / `.Sync`）と分割生成が 1:1 対称**：パッケージの型集合と Runtime 系ファイルがずれる。→ 同上「ランタイム配布」
- **リモート契約生成は契約が無い構成を生成時エラーで止める**：診断ゼロで何も生成されない。→ 同上「リモート契約生成」
- **QuickER 版 Repository と EF Core は排他の単独出力で、ADO 依存が方言間・EF Core 単独に漏れない**：→ 同上「DB アクセスの排他と単独出力」
- **固定 infra は図の主キーの形に依らずオプションだけで出し、DI の登録のローカル関数は Repository があるときだけ出す**：主キーが 1 列の表が無い図で共通契約だけが抜け、生成の診断がエラー 0 のまま QuickER 版・EF Core 版・インメモリのどれもコンパイルできない。→ 同上「Repository を作れる表が無い図」
- **C# 生成は主キーの列を図の NULL 許容に依らず NOT NULL とみなす（判定は Model の `ColumnNullability.AllowsNull`、読み替えは生成の入口の 1 か所）**：外すと同期の記述子がコンパイルできず（CS0266 / CS8603）、インメモリのシードが既定の構成で起動時に投げる。どちらも診断はエラー 0。→ 同上「主キーの列の NULL 許容」
- **生成 `.g.cs` のヘッダー（版・内容ハッシュ）は生成サービスの 1 箇所で刻み、正規化は `GeneratedContentHash` だけが持つ**：生成直後のファイルが「手編集」と判定される。→ 同上「生成コードのヘッダー」
- **新しい行の EditModel は値オブジェクトでない列の空文字列・空バイト配列を未入力として読む**：空欄の新しい行が必須チェックを素通りする。→ 同上「新しい行の空の値」
- **Mapper の 4 分岐は値型のとき `.Value` で取り出す（参照型へ広げない）**：CS0266 でコンパイルできない。→ 同上「Mapper の 4 分岐の Value」
- **配列列と inet の列は EditModel・Mapper・VO に載せない（`IsExcludedFromEditModel`）**：既定の構成で CS0029、VO の等値が参照比較になる。→ 同上「配列列と inet の列」
- **EditModel を生成するとき表ごとに出す `I{表}Columns` は EditModel に載る列だけを持ち、Entity は NOT NULL の値型の列だけを公開でなく `[Column]` の無い明示的な実装で満たす**：公開か `[Column]` 付きにすると EF Core・JSON・ランタイムの列の集合に同じ列が 2 つ入る。名前は型の名簿に入るので、`sync_binary`・`sync_binaries` の表は構成に依らず断る。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「列のインターフェイス（I{表}Columns）」
- **インメモリのシード値は列の型でなく役割から作り、主キーが 1 列でない表とそれを直接・間接に参照する表には入れない**：一意制約が重複したストアができて更新が必ず失敗し、複合主キーの表で既定の `AddGeneratedInMemoryRepositories()` が起動時に投げる。→ 同上「インメモリのシード値」
- **GuidKey 値オブジェクトの長さ検証は素通しした MaxLength が駆動し、36 未満は Warning（Error にしない）**：検証がスタックから消える。→ 同上「GuidKey 値オブジェクトの長さ検証」
- **生成型名の名簿は実際の出力と一致し続ける**：DTO の型名がコンパイルできない出力になる。→ 同上「型名の名簿」
- **テーブル・列から決まる型名のぶつかりは `GeneratedTypeNames.Analyze` が名指しで止める（型名は Ordinal・ルート名だけ大小無視）**：→ 同上「型名のぶつかりを生成時に止める」
- **メンバー名の大文字小文字だけの違いは構成に依らず生成時エラー**：JSON の設定が大小無視のため実行時に型の情報が組めない。→ 同上「エンティティのメンバー名の大文字小文字」
- **同期を生成するとき、表の記述子のプロパティ名（リポジトリ名）が `GeneratedSyncTables` の固定のメンバー（`All`）か object から継ぐメンバーと同じになる表は生成時エラーで名指しする**：診断 0 のまま、表 `all`・`alls` は CS0102 でコンパイルできず、`to_string` などは CS0108 の警告を出す。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の記述子の一覧のメンバー名」
- **ナビゲーション名は重なるときだけ役割名へ付け直し、同じ列ペアの外部キー重複は生成前に止める**：→ 同上「ナビゲーション名と外部キーの重複」
- **参照チェック（`CheckReferencesAsync`）が数える外部キーは `ReferenceCheckForeignKeys.Resolve` の 1 か所で決め、4 実装先で同じ答えを出せない外部キー（子の主キーが 1 列でない・列の C# の型が違う）は外して警告で名指しし、親の値に NULL を含む外部キーは照会しない**：写すと記述子と警告が数える集合と食い違い、NULL の子を数えると実装先ごとに答えが割れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「参照チェックが数える外部キー」
- **グラフ保存が辿る子かは `NavigationInfo.IsGraphSaveChild` の 1 か所だけが決め（属性の `Cascade`・EditModel・`IncludeGraph()` の閉包・OpenAPI の子が読む）、型付き `ParentModel` が数える親はその親の側の `IsGraphSaveParent` で決め、論理の制約は属性の `IsLogical = true` で書き、C# リバースは両方の印をリテラルだけから読み戻す**：写すと EditModel が保存しない子を編集できるように見せるか、`IncludeGraph()` が保存しない子を読み、印のある親を数えると所有する親とマスタ参照を持つ子に型付き版が出ず、リバースが印を落とすと取り込み直すたびに印が消える。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「グラフ保存が辿る子と論理の制約の印」
- **文字列リテラルへ書く規則の正本は `GeneratedLiteralText`、XmlDoc の名前は専用の `*XmlDoc` フィールドで XML エスケープする**：リテラル・XmlDoc 経由でコード注入や行またぎが起きる。→ 同上「名前・型文字列の信頼境界（C# 生成側）」

### 名前付きクエリ

- **簡易 DSL は単一の C# ラムダへエミットし、NULL 許容列の文字列一致は「列が NULL でない」を AND する**：インメモリが NULL 行で `NullReferenceException` になり実装先が割れる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「NULL 許容列の文字列一致」
- **float の列の数値のリテラルは、文字列のリテラルと同じく局所変数へ持ち上げる（double の列は定数のまま）**：定数のままだと PostgreSQL の EF Core 版が倍精度の数として書いて列を倍精度へ広げ、`f = 0.1` が `0.1f` の行に当たらない。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「文字列のリテラルの持ち上げ」
- **NOT は原子まで押し下げる（ド・モルガン・NULL 許容列の順序比較の否定に `== null ||`）**：`NOT (UNKNOWN)` で NULL 行が落ちる。→ 同上「NOT の押し下げ」
- **型整合検査は整数リテラルの範囲も見る・GuidKey VO への文字列一致は警告で飛ばす・整数の列と小数のリテラルは素の列なら数として比べ VO の列は飛ばす**：→ 同上「型整合検査」
- **DateTime と DateTimeOffset の混在は、コンパイルが通っても型整合検査が Warning でそのクエリだけ飛ばす（判定は `QueryConditionTypeChecker.MixesDateTimeAndOffset` の 1 か所・暗黙変換の表に DateTime → DateTimeOffset を載せない）**：通すと C# の暗黙変換が DateTime を実行する機械の時間帯で DateTimeOffset にし、同じクエリの答えが機械で変わる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「型整合検査」
- **生 SQL は改行を含むときだけ行ごとの逐語リテラル＋エスケープの連結で埋め込み、生成前に静的検証する（未宣言＝該当クエリのみスキップ）**：→ 同上「生 SQL の埋め込みと静的検証」
- **Repository を作らない表（主キーが 1 列でない）の名前付きクエリは、表の警告の直後にクエリごとの警告で名指しする（契約を生成しない構成では表の警告と同じく出さない）**：外すとクエリが黙って消え、利用者には表の警告しか見えない。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「Repository の無い表のクエリ」
- **パラメータ名の予約は「外すとコンパイルできない名前だけ」、生成本体が呼ぶメンバーは `this.` で修飾する**：予約が増え続けるか、同名パラメータがメンバーを隠す。→ 同上「パラメータ名の予約と this 修飾」
- **名前付きクエリのパラメータは図のどの表の列からも型を借りられ、借りられる範囲は `QueryParameterSources` の 1 か所が決める（生成の検証と型付け・マージ取込・クエリ定義ダイアログが通す。射影フィールドと並び順はクエリの表の列だけ）**：写すと 1 か所だけクエリの表へ戻り、マージ取込が借りたクエリを壊れたとして捨てるか、生成が借りたクエリを飛ばす。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「パラメータが型を借りる列」
- **列・表の削除は名前付きクエリを書き換えず、削除した列を参照するクエリと、削除した列・表から型を借りるほかの表のクエリを名指しする。判定は `QueryColumnReferences` だけで、条件の列名の読み方は名前の変更の追従と共有する**：消すと契約や条件の意味が黙って変わり、知らせないと切れた参照がダイアログ・生成で初めて見つかる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「列の削除とクエリの参照」
- **図の編集は名前付きクエリの Include を書き換えず、編集の前は使えて後で使えなくなった Include を名指しする。判定は `QueryIncludeBreaks` だけで（使えるかは `QueryIncludeRules.Resolve`）、ツールは呼び出しの前後、GUI は履歴の世代が進むたびに比べる**：入口ごとにつなぐと主キーの編集のようにリレーションに触らない編集が漏れ、利用者はクエリ定義ダイアログや生成の警告で初めて切れた Include に気づく。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「使えなくなった Include の名指し」
- **簡易 DSL の条件の検証に失敗したクエリは Warning でそのクエリだけ飛ばす（Error にしない・`hasError` は必ず立てる）**：Error だと列 1 本の削除で生成全体が止まり、飛ばさずに続けると壊れた条件が全件取得のメソッドになる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「条件の検証の失敗はそのクエリだけ飛ばす」
- **名前付きクエリの Include は判定の正本 `QueryIncludeRules` 1 つを生成器・クエリ定義ダイアログ・`set_query` が通し（集約をまとめて読む印 `IncludeGraph` も同じ）、生成は使えない Include（辿った先の表の主キーが 1 列でないものを含む）だけを警告で外す。マージ取込は見つけ直したリレーションの Id を保つ**：写しを作るとダイアログで選べるのに生成で外れる組ができ、Error にするとリレーション 1 本の削除で生成全体が止まり、主キーが 1 列でない表を通すと QuickER 版とインメモリが実行時に必ず投げ、Id を保たないと取り込み直すたびに Include が切れた参照になる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「一緒に取るナビゲーション（Include）」
- **省略できるパラメータ（`QueryParameter.OmitWhen`）は一番外側の AND の項か、項になっている OR 群の選択肢（どれも印のあるパラメータちょうど 1 つを使う）にだけ置け、判定は `QueryConditionParser.ValidateOmittablePlacement` の 1 か所で、ダイアログ・`set_query`・生成が通す**：NOT の下や印の無い選択肢と並べて外すと条件の意味が変わり（`a OR b` の `b` を外すと `a` だけになる）、入口ごとに判定を写すと保存できて生成で飛ぶ形ができる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「省略できるパラメータ」
- **生成は印のあるパラメータの項をパラメータごとの `if` で足し、値オブジェクトのリストの持ち上げを `if` の中に置き、印のあるパラメータが無いクエリの出力を変えない**：持ち上げを外へ出すと null のリストで例外になり、印を使わない利用者の生成物が変わる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「省略できるパラメータ」
- **null を許す印（`QueryParameter.AllowNull`）は生 SQL・手動実装のスカラーのパラメータにだけ置け（判定は `QueryDefinitionRules` の 1 か所）、引数とリモートの要求の形は省略できるパラメータと同じ判定（`acceptsNull`）で作る**：簡易 DSL では `OmitWhen` と役目が重なり、リストは生 SQL が null を判定できず、形を写すとサーバーが省いたプロパティを 400 で断る。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「null を許すパラメータ（生 SQL・手動実装）」

### 生成ダイアログ

- **生成ダイアログで画面に出ていないオプションは設定にも結果にも持ち越さない（画面の値は保持）。それに従う欄（サーバー層フォルダ）も同じ判定で隠す**：無制限バイナリ除外が静かに効き続け、リモート・同期が生成時エラーで止まる。隠れた値を読む欄は画面に残る。→ `src/QuickER.CodeGen.UI/CLAUDE.md`「画面に出ていないオプション」
- **設定の全キーは生成オプションとダイアログの往復で値を落とさない**：キーを足して配線を 1 か所忘れる。→ 同上「設定の全キーの往復」
- **クエリ定義ダイアログのパラメータの参照元列の選択肢は、列ごとに同じインスタンスを使い続けて表示名の書き換えと Move だけで並べ直し、表を切り替えても図にある借り先を消さない**：作り直すと選択中の借りた列が ItemsSource から外れ、ComboBox が null を書き戻して表を切り替えただけで借りた型が消える。→ `src/QuickER.CodeGen.UI/CLAUDE.md`「クエリ定義ダイアログのパラメータの参照元列」
- **クエリ定義ダイアログは欄をそのクエリの形で使えるときだけ表示し、使えない形では書き出さない（画面の値は保持）。表示・書き出し・プレビュー・生 SQL の検証は同じ表示の印を読む**：隠れた値が残ると保存の前の検証が断り、見えない欄のせいで確定できない（並び順を付けたリストを手動実装の件数に変えると止まる）。→ 同上「クエリ定義ダイアログの欄の表示と書き出し」
- **クエリ定義ダイアログの一覧の並べ替え（表の名前の順）は表示だけで、OK で書き戻す並びは `Queries` の並び。「追加」のクエリは表を選ぶまで `Queries` に入れず、選択の復元はそれを選び直さない**：書き戻すと OK のたびに生成のメソッドの並びが黙って変わり、入れると表の無いクエリで OK が止まり、復元が選び直すと追加の直後に作成中のクエリが捨てられる。→ 同上「クエリ定義ダイアログの一覧の並びと作成中のクエリ」

### 生成コードのランタイム（共通）

- **ランタイムの正本は Scriban テンプレートで、`src/QuickER.Runtime*/Runtime*.g.cs` は再生成物（手編集禁止）**：手で直すと再生成で消える。ランタイム 7 パッケージの CLAUDE.md の一覧もここ。→ `src/QuickER.Runtime/CLAUDE.md`「ランタイムの CLAUDE.md 一覧」
- **`BulkInsertAsync` の契約は 4 実装で共通**（null 要素はスキップ・戻り値は実挿入数・空は接続を開かず 0・冒頭で取り消し確認・外部キーのとおりに書きナビゲーションを変えない・渡した順に入れる）：実装先ごとに挙動が割れる。→ `src/QuickER.Runtime/CLAUDE.md`「BulkInsert の契約」
- **EditModel は確定値が正本で `BindingXxx` はその表示投影。エラーは 2 ストア（入力系と重複）で、どちらもチェックごとの枠に分ける（入力は変換・必須・OnValidate）**：入力文字列から再パースすると秒未満や Kind が落ち、片方の解消が他方の所見を消して不正入力が保存される（OnValidate の外しが変換・必須のエラーを消すなど）。→ `src/QuickER.Runtime/CLAUDE.md`「EditModel のロード意味論と検証経路」
- **EditModel の画面専用の項目（`CollectViewOnlyColumns`）は必須・`RevertInput`・行の編集・重複のエラーに加わり、Mapper の読み込みと保存の読み戻し・保存先の値・Updated への昇格には加わらない。setter の助けは生成の setter と同じ値・エラー・メッセージを作る**：読み込みが項目を戻すと別の行を読むたびに画面の入力とエラーが消え、昇格に数えると項目を書いただけで要らない保存が走る。→ `src/QuickER.Runtime/CLAUDE.md`「画面専用の項目と setter の助け」
- **EditModel の参照チェックは保存先の行の値（読み込み・`AcceptSaved` の読み戻し・`AcceptChanges` で覚え、削除を保存すると忘れる）で Entity を組み、挿入する行は照会しない。コレクションの一括の一意性検証は、終わった後の削除の印の無い全行が確かめられたときだけ `Unique` を返す**：確定値で組むとキーを編集した行が保存先に無い値で照会して参照を見逃し、照会の間に足した・編集した行を数えないと確かめずに保存へ進む。→ `src/QuickER.Runtime/CLAUDE.md`「保存先の値と参照チェック・一括の一意性検証」
- **行の編集（IEditableObject）の写しを古くする入口（Mapper の読み込み・書いた行と削除を取り消した行の `AcceptSaved`・`AcceptChanges`・コレクションからの取り外し）は値を戻さずに行の編集を打ち切り、印は読み取り専用の `IsEditing` で、変わったときだけ手の後に通知する**：打ち切らないと、後から届く `CancelEdit` が読み込んだ値・受け入れた状態・削除の印を写しへ戻す。`BeginLoad` で打ち切ると取り消しが壊れる。→ `src/QuickER.Runtime/CLAUDE.md`「行の編集の打ち切り」
- **EditModel のコレクション内の重複の比べ方は全体の既定 `ValueComparer` と EditModel の `GetUniquenessValueComparer` で差し替え、組の比較子は列ごとに同じ比較子で `Equals` と `GetHashCode` を求める（既定は序数のまま）**：片方だけを比較子にすると、比較子の下で等しい値が別の組に入って重複を見逃す。→ `src/QuickER.Runtime/CLAUDE.md`「コレクション内の重複の比較子」
- **rowversion の有無がそのまま楽観排他のポリシー。`ConcurrencyMode` の未定義値は入口で fail-fast、「行なし」と「版が古い」は実在確認で区別**：未定義値が黙って強制上書きになる。→ `src/QuickER.Runtime/CLAUDE.md`「rowversion による楽観排他」
- **Save フックはグラフ保存の 2 形態だけで発火する。Before の `false` はその 1 件を単独スキップ、After はコミット前・同一トランザクション**：直接 CRUD に発火させると契約が崩れ、整合の責任が曖昧になる。→ `src/QuickER.Runtime/CLAUDE.md`「Save フック」
- **Save フックが飛ばした操作は `SaveHookSession.InvokeBeforeAsync` の 1 か所で記録して `SaveResult.Skipped` に返し、全件必須（`SaveOptions.RequireAllOperations`）はそこで `SaveOperationRejectedException` にして断る（リモートは 422）。全件必須の行の無い削除はどの実装先も NotFound の競合**：実装先ごとに記録すると飛ばした操作の報告が割れ、断る所を写すと 1 実装先だけが飛ばしたまま書き続けて全件必須の保存が部分的に残る。→ `src/QuickER.Runtime/CLAUDE.md`「Save フック」
- **IncludeGraph の Include ツリーは「1 ナビゲーション 1 ノード」。`AddIncludeNodes` はディープコピーで取り込む**：重複ノードが先行の孫を消し、共有ツリーが以後の全クエリを汚染する。→ `src/QuickER.Runtime/CLAUDE.md`「グラフ取得（IncludeGraph）」
- **拡張シム層：実装は `*Core`（partial にしない）、利用者の拡張面は現行名の生成 partial。パッケージ参照モードでも拡張面は生成側に出す**：モード切替で利用者の拡張コードが書き直しになる。→ `src/QuickER.Runtime/CLAUDE.md`「拡張シム層」
- **文字列一致の翻訳判定は、インターフェイスマップとメソッドハンドルで引く（`IsAssignableFrom`＋名前一致にしない）**：自前の `Contains` が実行されないまま LIKE へ化ける。→ `src/QuickER.Runtime/CLAUDE.md`「拡張シム層」
- **式の翻訳は NULL と値を C# の意味論に揃える（`IS [NOT] NULL` へ補償し、否定の補償は NULL 許容の列の順序の比較と大文字小文字を区別しない `Equals` にも掛ける・文字列一致の null のパターンは C# が評価する所だけで断る・SQL Server の `IsNullOrWhiteSpace` はバイナリの照合順序で比べる・値の側は `EvaluateValue` で束縛・列の側の値を変えうる数の変換は名指しの `NotSupportedException` で断り・符号だけの変換は `ColumnConversionsSql`・SQLite は整数の列の範囲の外の値を SQL の前に畳み、long を超える `ulong` を束縛しない）**：3 値論理で NULL 行が静かに脱落し、InMemory・EF Core と結果が割れる。変換を外すと `x.Qty == (int)ratio` が小数のまま、`(short)x.Id == -1` が違う行を返し、`(uint)x.Id` が負の値の行で、SQLite の `x.Id < (decimal)ulong.MaxValue` が 0 行で C# と割れる。→ `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」
- **ナビゲーションプロパティは列でないので翻訳不能として弾く。日付部品は宣言型が日付のときだけ変換する。文字列一致の null 引数は全バックエンドで `ArgumentNullException`**：存在しない列の SQL が実行時 DB エラーになる。→ `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」
- **式の翻訳は、SQL で走らせられないコードに答えを委ねる形（既定でない比較器の Contains・手書きの `operator !` と順序の演算子・値オブジェクトの `Equals` の上書き・カルチャの `StringComparison` の `Equals`・静的な型が `object` の辺を持つ参照の `==` など）を名指しで断る。生成の値オブジェクトの順序の演算子は null を最小とみなす順で訳し、大文字小文字を区別する `Equals` は `==` として訳す**：外すと比較器・利用者の演算子・カルチャの規則の意味を無視した IN・比較になり、エラーなしに C# と違う行を返す（受け手の判定を外すと全要素が飛んで黙って `1 = 0`）。値オブジェクトの順序を素の比較にすると NULL の行を 3 値で落とす。→ `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」
- **Contains を IN にするのは、答える Contains が既定の等値か読める比較器（`Comparer<T>.Default` は値そのものの順で比べる型だけ）で比べると分かる受け手（許可リスト・包みは中まで辿る）と `ICollection<T>` でない列だけで、System.Linq の演算子の結果・利用者のコードが答える Contains・`Queryable.Contains` を含むほかの型は名指しで断る**：外すと、利用者の型や比較器を包む型の Contains と、.NET が版で比べ方を変えうる演算子の結果が、黙って C# と違う行の IN になる。→ `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」
- **`OrderBy` は 4 つの実装先とも `ThenBy` と同じく並びを足し、QuickER 版は同じキーの 2 本目を SQL に出さない**：出すと、同じキーを 2 回並べる問い合わせを SQL Server が Msg 169 で断る。→ `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」
- **生 SQL の束縛は `RawSqlMapper.BindParameters` の 1 つで、IN 展開はトークンを 1 回で置き換え（Unicode の識別子の文字で境界）、展開の名前は既にある名前と重ならない前置きで作り、SQL Server では DateTime を datetime2・符号なし整数を bigint で束縛する**：境界が欠けると `@@ROWCOUNT`・`@idsMin`・`@状態名` を置換し、名前が重なると兄弟の展開・SQL の変数を上書きし、型を任せると DateTime が丸まる。→ `src/QuickER.Runtime/CLAUDE.md`「生 SQL バインダ」
- **無制限バイナリ列の除外：INSERT は全列・SELECT / UPDATE は縮小列、除外列に値を残したままの更新は `InvalidOperationException`。列を名前で受ける書き込み（フックの `WriteBinaryColumnAsync` など）は `ExcludedColumnByPropertyName` で除外列だけから引く**：blob を黙って取りこぼす。除外列でない列を通すと、保存の UPDATE が書く列を生の文で書き換え、インメモリは版を進めずに値を変える。→ `src/QuickER.Runtime/CLAUDE.md`「無制限バイナリ列の除外」
- **Stream アクセサは `length` ちょうどのバイト数を要求し、`WithExactLength` 越しに読む**：SQL Server は宣言長を無視して全部保存し、SQLite は zeroblob の残りを 0 で埋めたままコミットする。→ `src/QuickER.Runtime/CLAUDE.md`「無制限バイナリ列の除外」
- **ランタイム 7 csproj の依存集合は完全一致で固定し、公開 API 面は承認ファイルで固定する**：依存の追加・メンバー削除が利用者のコンパイル済みコードを黙って壊す。→ `src/QuickER.Runtime/CLAUDE.md`「パッケージの依存集合と公開 API 面」
- **トランザクションの失敗経路は `SqlTransactions.RollbackQuietlyAsync` だけを呼び、破棄は using で受けずに finally の `SqlTransactions.DisposeQuietlyAsync` を通す（EF Core の競合の巻き戻しも静かに）**：完了済みトランザクションへの Rollback や、網が切った接続の上の破棄の巻き戻しの例外が元の例外を置き換え、失敗原因が消えて届かない判定が偽になる。→ `src/QuickER.Runtime/CLAUDE.md`「トランザクション失敗経路」
- **失敗が答えを得られなかったかの分類は `RemoteFailures.Classify` の 1 つで、届かない判定 `RemoteConnectivity.IsUnreachable` と変更系の操作の `WriteOutcomeUnknownException` の包みが同じ分類を読む。直結で包むのは SQL Server の QuickER 版と EF Core 版の、自動コミットの文か自分の COMMIT で答えの失われた書き込みだけ（接続を開く間・COMMIT の前・外のトランザクション・呼び出し元の取り消し・DB が答えた失敗は包まない）**：写しが割れると判定と包みが同じ失敗に違う答えを出し、包み漏らすとコミットしたかもしれない書き込みが再試行で 2 回書かれ、包みすぎると要らない読み直しを強いる。→ `src/QuickER.Runtime/CLAUDE.md`「届かない失敗と結果の分からない書き込み」
- **グラフ保存の書く順は `GraphSaveOrder` の 1 つで、フックの順は 4 実装先で同じ・文の順は QuickER 版とインメモリが同じで、EF Core は SaveChanges が決める。新しい行の未設定の外部キーは整合の検査が埋める親のキーで読む**：子を別の親へ移して元の親を消す保存や、削除した一意な値の再利用が実装先ごとに割れる。埋める前の値で読むと、親の外部キーを含む一意制約を持つ新しい子の保存が断られる。→ `src/QuickER.Runtime/CLAUDE.md`「書く順」
- **グラフ保存が成功したら削除した子は親のコレクションから外れる（`CascadeCollections.RemoveDeletedChildren`）。削除する行の下の新しい行には DELETE を送らない**：外れないと再保存で削除済みの子が残る。新しい行のキーで DELETE を送ると、同じキーの既存の行を消す。→ `src/QuickER.Runtime/CLAUDE.md`「削除した子の外れ方」
- **`cascade` が偽の子方向（グラフ保存の対象にしない子）は、4 実装先ともグラフ保存・`MarkAdded(includeChildren: true)`・根の削除が書かず消さず、子の `RowState` も変えず、Include では読む**：辿ると、利用者が保存の対象から外した子を親の保存が書き換え、根の削除が消す。→ `src/QuickER.Runtime/CLAUDE.md`「グラフ保存の外の子」
- **外部キーとナビゲーションが食い違うグラフと、同じ行を 2 回書くグラフ（道の順に依らない）と、削除の印の子を外せないコレクションは `GraphConsistency.Check` で書く前に断る**：実装先ごとに保存結果が割れる（下に変更のある形は、QuickER 版が主キーで失敗し EF Core 版が After のフックを道の数だけ鳴らしていた）。外せないコレクションを通すと、コミットの後に例外になる。→ `src/QuickER.Runtime/CLAUDE.md`「整合の検査」
- **EditModel は保存後の Entity の状態を 1 行ずつ見て `AcceptSaved` で受け入れ（`AcceptChanges()` は全部受け入れる別物）、受け入れが見る組み立ての記録は保存用の組み立てだけが置き換え、最後の組み立てでない Entity は断る。組み立ての後の編集・印・`Remove()` は受け入れが残し（入力は、変換した値が読み戻した値と違えば読み戻した値に負ける）、削除を保存した子を戻しても印の付いた子孫は挿入しない**：版が古いままの 2 回目の保存が偽の競合になり、飛ばした行まで確定する。表示用の組み立てが記録を置き換えると、保存した変更が受け入れられずに残り、断らないと根と子が違う組み立てを見る。後の変更を残さないと保存の間の編集が読み戻しで消えるか次の保存が同じ主キーを挿入し、子孫を Added にすると利用者が消した行を挿入する。→ `src/QuickER.Runtime/CLAUDE.md`「AcceptSaved」
- **Save フックが blob を書いたら、保存が書いた行のうちフックが blob を書いた行の版だけをコミット前に読み直しコミット後に反映する（文字列・`byte[]` のキーの型は書いた行を全部・`ExecuteSqlAsync` では立てない・変更のない行は読み直さない）**：読み直さないと次の保存が偽の競合になる。ほかの行まで読み直すと、フックが生 SQL で変えた行の変更を次の保存が黙って上書きする。→ `src/QuickER.Runtime/CLAUDE.md`「Save フックが無制限バイナリ列を書いたとき」
- **重複の事前チェックの NULL の規則は方言の宣言（SQL Server は衝突・SQLite は衝突しない）を共有の照合へ渡す**：2 行目の NULL を見落とし、同期が断られた理由を見つけられず止まる。→ `src/QuickER.Runtime/CLAUDE.md`「重複の事前チェックの NULL の規則」
- **Include とカスケード削除の CLR 側のキー照合は `IncludeKeys.Normalize` を通す**：型の違う主キーと外部キーで、ナビゲーションがエラーなしに空になり、子が消し残される。→ `src/QuickER.Runtime/CLAUDE.md`「Include とカスケード削除のキー照合」
- **更新できる列が無い表の UPDATE は、キー列を自分自身へ代入する**：`UPDATE t SET WHERE` の構文エラーになる。→ `src/QuickER.Runtime/CLAUDE.md`「更新できる列が無い表の UPDATE」
- **UPDATE の WHERE のキーと版は、SET の列のパラメータと重ならない名前（`EntitySaveMetadata` の定数の `@key_id`・`@original_row_version`）で束縛する**：重なると、キーでない列 `id`・`original_row_version` を持つ表の UPDATE を、SQL Server がパラメータ名の重複（Msg 134）で断る。→ `src/QuickER.Runtime/CLAUDE.md`「更新できる列が無い表の UPDATE」
- **ドライバが返した値の型変換は `RawValueConverter.ConvertRaw` を通す（`Convert.ChangeType` 単独にしない）。外から来た値（`ConvertInput`）だけは整数の型へ小数部のある数を丸めずに断る**：`IConvertible` を実装しない型が SQLite で必ず `InvalidCastException` になる。外から来た `2.5` を丸めると、値オブジェクトの `TryCreateFrom` が黙って `2` を作る。→ `src/QuickER.Runtime/CLAUDE.md`「ドライバが返した値の型変換」
- **値オブジェクトの `Create` / 検証規則の本体は共有ルールクラスに 1 回だけ置き、リフレクション解決は `FlattenHierarchy` 必須**：外しても通るが高速経路が静かにフォールバックに落ちる。→ `src/QuickER.Runtime/CLAUDE.md`「値オブジェクト」
- **値オブジェクトの型独自入力・空欄の引き取りは、基底 `TryCreateFrom` が `TSelf.` 経由で照会する。定義済みインスタンス（`[DeclaredInstance]`）はフックを消費しない別駅**：型名呼びがフックを迂回する。→ `src/QuickER.Runtime/CLAUDE.md`「値オブジェクト」
- **EditModel の親参照の共有の表は呼び出しの引数の `EditModelLoadContext` だけが持ち（静的な場所に置かない）、親は主キーが 1 列なら主キーで鍵の列の名前ごと引き、子の保存は親を書かない**：静的に置くと例外で終わった読み込みの表が次の読み込みへ残り、別々の読み込みが同じ親の EditModel を共有する。鍵の列の名前を外すと、違う列の値が偶然等しい別の親が 1 つの EditModel になる。→ `src/QuickER.Runtime/CLAUDE.md`「親参照の EditModel」
- **Mapper の表示用の変換（`CreateDisplayEntity`）は、外部キーが親のキーと合う親参照だけを書き、共有の表は引数の `DisplayEntityContext` だけが持ち、子はインスタンスと鍵のどちらで見つかった行にも組む。保存の変換と共有するのは列の写し `ApplyColumns` だけ**：保存の変換が親参照を書くと親の編集が子の保存で書かれ、外部キーを比べないと編集した行に古い親が出て、片方の分岐で子を組まないと先に親として組んだ行の子が空になる。→ `src/QuickER.Runtime/CLAUDE.md`「表示用の変換」

### SQL Server

- **SqlParameter は `[SqlColumnType]` 由来の明示型にし（文字列 Size は固定にしない）、WHERE の値は列の型に入るときだけ列の型で束縛する（`QueryValueFits`）**：サイレントなデータ破損。入らない値を列の型で束縛すると、整数・decimal・money・date・datetime・smalldatetime・varchar の列で、切り捨て・丸め・`?` で誤った行を返すか例外になる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」
- **SQL Server の BulkInsert は `CheckConstraints` と `KeepNulls` を常時付け、`BulkCopyTimeout` に接続の `CommandTimeout` を渡す**：FK / CHECK を通す非対称、NULL へ既定値が入る差、常に 30 秒で打ち切られる差。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「BulkInsert のオプション」
- **SQL Server の BulkInsert は SqlBulkCopy へ渡す値をサーバーの形へ直し（小数秒の丸め・超えた分の切り詰め）、小数秒の桁は datetime2・time・datetimeoffset の列にいつも出す（パラメータの束縛には当てない）**：外すと SqlBulkCopy が小数秒を切り捨てて InsertAsync と違う値を保存し、空白だけの超過でコピー全体を断る。桁を出さない列は `datetime2(0)` と区別できない。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlBulkCopy へ渡す値をサーバーの形へ合わせる」
- **版は `OUTPUT` 句でなく書き込みと同じトランザクションの SELECT で読み戻し、行数は出力パラメータの `@@ROWCOUNT` で読み、自分でコミットする呼び出しだけを `XACT_ABORT` の TRY で包み、`RowVersionCollector` がコミット後に適用する**：OUTPUT 句はトリガーのある表で Msg 334 で断られ、`RecordsAffected` はトリガーの行まで数え、包まないと読み戻しの前に他者が版を進め、コミット前に適用するとロールバック時に幻の版が残る。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「行バージョンの読み戻しと版の回収」
- **Include の無い取得は FOR JSON でなく `MaterializeRootsAsync` で読む。Include のある取得の float / real は `CONVERT(…, 3)` で書き、NULL は resolver modifier で既定値へ戻す**：FOR JSON は float を 16 桁に丸め NULL をキーごと落とし、`GetAllAsync` と値が食い違う。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Include の無い取得と FOR JSON」
- **Include のある取得（FOR JSON）の ORDER BY の素の列名は `JsonQueryPlanner.RootAlias` で修飾し、SqlBulkCopy の列の対応付けは `[` で始まる列名だけをもう一度角括弧で包む**：修飾しないと ORDER BY が選択リストの別名に結び付いて float の列を文字列の順に並べ（Take・Skip で違う行）、包まないと `[memo` の列の一括挿入が対応付けを外して失敗する。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Include の無い取得と FOR JSON」「BulkInsert のオプション」
- **空・空白は `DATALENGTH` と `NOT LIKE` で判定し、LIKE パターンは可変長形で束縛する**：`= ''` が末尾の空白を無視し、固定長で束縛するとパターンが空白で詰められる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「式の翻訳（SQL Server）」
- **バイナリの `==`・`!=`・IN は長さ（`DATALENGTH`）も比べて翻訳し、比べる値を可変長（`varbinary`）で束縛し、長さを宣言した列と比べる値は束縛の前にその列へ保存したときの値へ直す**：SQL Server は末尾の 0x00 だけ違う値を等しいとみなすので、外すと `0x01` の条件が `0x0100` の行に当たる。固定長の型で束縛すると値が 0x00 で詰められて長さの比較が効かない。保存したときの値へ直さないと、`binary(n)` の列へ書いた短い値（キーを含む）と、`varbinary(n)` の列へ書いた超えた分が 0x00 だけの値が書いた値で見つからない。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「バイナリの比較」
- **`time` の列と範囲の外の TimeSpan（負の値・1 日以上）の比較は、翻訳器が C# の答えの条件へ畳む。範囲の中の値は `col op @p` のまま**：外すと SqlClient が `time` のパラメータを送れず `OverflowException` になり、C#・インメモリ・ほかの DB と割れる（SQL Server に `time` の列とそのまま比べられるほかの型は無く、束縛では直らない）。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「time の列と範囲の外の TimeSpan」

### SQLite

- **生成 `SqlConnectionFactory` は `Foreign Keys` が未指定のときだけ `True` を補う**：SQLite は既定で FK を検査せず、DDL が宣言した FK が黙って無効になる。サンプルと統合テストがこの既定に依存。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリ（外部キーと busy_timeout）」
- **接続を開くたびに `PRAGMA busy_timeout` を `Default Timeout` に合わせる（プールから戻った接続も）**：自動コミットの `RETURNING` が、別の接続の読み取りだけで即座に「database is locked」になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリ（外部キーと busy_timeout）」
- **複数の文を 1 つのトランザクションで流す口 `ISqlBatchExecutor`（SQLite の `SqlExecutor.ExecuteSqlBatchAsync`）は、プロバイダのトランザクションで張り、どれかの文かコミットが失敗したら全部を巻き戻してから投げ直す（生の `BEGIN … COMMIT` を流す形にしない）**：生の `BEGIN … COMMIT` で流すと、失敗の後に接続がトランザクションとロックを持ったままプールへ戻ってほかの接続の書き込みが `database is locked` になり、catch で巻き戻さずにコミットすると前の文の書き込みが残る。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「複数の文を 1 つのトランザクションで流す口（ISqlBatchExecutor）」
- **SQLite 版 BulkInsert はコマンドを 1 回だけ用意して値だけ差し替える（`RebindInsertParameters`）**：行ごとの `new SqliteCommand` は毎行 parse / plan になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「INSERT コマンドの使い回し」
- **SQLite の Stream は単独 Read を 1 つの読み取りトランザクションで行い、参加モードの書き込みはセーブポイントで囲む**：rowid の再利用で別の行の blob を返す、失敗した Stream の途中バイトがコミットされる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」
- **SQLite の Stream アクセサは `SqliteBlob` へ DB と表を分けて渡す（分け方は `EntitySaveMetadata.SplitTableName`）**：分けない名前ではドットを含む表で no such table になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」
- **`IncludeLoader` の 3 か所（親キー収集・子の辞書・親からの引き当て）は正規化を必ずそろえ、IN 句へは元の値を束縛する**：1 か所だけ戻すと Include が全部空になる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「Include のローダ（IncludeLoader）」
- **日付部品は `datetime(date(col))`、`DateTimeOffset` は格納文字列の位置から取り出す**：strftime が UTC へ換算する。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」
- **C# が浮動小数点へ変換して比べる整数の列は `CAST(col AS REAL)` で比べ（`AsFloatingColumn`）、整数の値は値の側の変換を書いたとおりに評価して double で束縛する（`EvaluateValue`）**：SQLite は INTEGER と REAL を丸めずに比べるので、2^53 を超える整数の行・値が C# と違う答えになる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」
- **C# が decimal へ広げて比べる整数の列と比べる decimal の値は、列の元の整数の型の範囲の中の整数なら long で束縛し、範囲の外と小数は SQL へ渡す前に C# の答えへ畳む（`IntegralDecimalComparison`）**：Microsoft.Data.Sqlite は decimal を TEXT で束縛し、SQLite は小数部つき・範囲の外の綴りを REAL として丸めずに比べるので、外すと long の下限の 1 つ下との `!=` が long の下限の行を落とし、2^53 を超える整数の間の値が隣の行に当たる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」

### インメモリ

- **インメモリの直接 CRUD は引数の `RowState` を触らない**：触ると Added のまま Insert した後の `SaveAsync` が「変更なし」になり、実 DB なら失敗するケースが通る。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「直接 CRUD は RowState を触らない」
- **ストアは主キーを `InMemoryKeyComparer` で比べ、キーで引く集合には必ずこの比較器を渡す**：`byte[]` の主キーが参照比較になり、読み戻したキーで自分の行を見つけられない。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「ストアのキー比較」
- **保存単位は `InMemorySaveStaging` の copy-on-write で all-or-nothing。検証の判定順は重複キー→存否→版**：失敗した保存がストアを書かず、無くなった行に版比較をしない。取り込み時に行が無かった削除は検証も適用もしない（一意制約の検査と適用は同じ判定 `RemovesStoredRow` を通す）。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「保存単位のステージング」
- **ストアは列だけを写し取る（`CopyColumns` / `CopyRow`）。配列と内包 `byte[]` の VO は複製して共有しない**：グラフごとの複製は超線形で、ナビを落とさないと再保存が子を二重 INSERT する。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「列コピーと読み取り」
- **一意制約の検査は索引を引く**：行ごとの全件比較は行数の 2 乗で遅くなる。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「一意制約の索引」
- **インメモリは述語・並び替えがナビゲーションを辿ると `NotSupportedException` で断る**：ストアのナビは常に空で、結果が黙って 0 件 / 全件になる。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「ナビゲーションを断る」
- **インメモリのストアは論理の一意制約（`[UniqueConstraint(IsLogical = true)]`）で書き込みを断らない（重複の事前チェックは数える）**：断ると、DB に無い制約で実 DB の実装先が通す書き込みをインメモリだけが断り、テストの結果が実装先で割れる。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「論理の一意制約は断らない」

### EF Core

- **EF Core モードの前提（EF Core 無効時は生成物に依存を出さない・EF Core 単独のスコープは行の組み立て器を出さない）**：出すと不要な依存や死んだコードが混ざる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「EF Core モードの前提」
- **EF Core のグラフ保存は `TrackGraph` を使わず、カスケードの閉包を `Entry(...).State` で 1 件ずつ登録する。新しい行は Before のフックの後に登録し（`TrackedOperation.RegisterInsert`）、フックが飛ばした新しい行は登録しない。歩きは登録の前に写した子の並び（`NavigationSnapshot.ChildrenOf`）で辿る**：子 1 件の削除で親と兄弟まで消え、別インスタンスの同じ親で追跡が衝突する。生きたコレクションを辿ると、登録の fix-up で子に 2 回届いてフックが 2 回鳴るか、外部キーの循環で歩きが終わらない。フックより前に新しい行を登録すると、フックがキーを決める同じ型の新しい行が未設定のキーで追跡の中でぶつかり、保存が `InvalidOperationException` になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「グラフ保存の追跡」
- **EF Core の保存と一括挿入は渡したエンティティのナビゲーションを変えない（`NavigationSnapshot`）。生成 DbContext の削除は `ClientNoAction`**：fix-up で子が消える・一括挿入の外部キーがナビゲーションで上書きされる・DB が断る削除が UPDATE で通る。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「渡したエンティティのナビゲーションを変えない」「削除の振る舞いとフックの順」
- **EF Core の書く順の補い（外部キーの保存先の値を読む・更新する行が手放す一意な値を読む `AdoptReleasedUniqueValuesAsync`・一意制約ごとの `HasIndex().IsUnique()`）**：付け替えで元の親を先に消す、前に渡した行が手放す値を取る更新がキーの順に並べられて断られる、一意な値の入れ替えで断られる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「書く順への対応」
- **変わった代替キーは EF Core 版 Repository が `SaveChanges` の前に自分で書き、削除する行の値を取るときは 3 段目を 2 つめの文脈で削除の後に書く。行が無い・版が古い最初の行で止めて競合として知らせ、書いた後に読み直した版は試行の記録（`OwnWriteAttempt`）に積んでロールバック時に元の版へ戻す。代替キーの値が同じかは `DateTimeOffset` のオフセットまで比べる。自分で書く行は更新の登録で選び、`ForceOverwrite` の削除のやり直しはキーの列を除いて保存先の値を採る**：EF Core は代替キーを書かず変更検出が例外にし、削除の前に書くと一意制約に断られる。当たらなかった行を飛ばして続けると、その行がまだ持つ値を取る後ろの行が先に一意制約に断られ、競合が DB の例外に化ける。版を戻さないと、同じ保存のほかの行の理由でやり直した試行が、DB に無い版で照合して偽の競合になる。オフセットを比べないと、オフセットだけを変えた代替キーを書かずに成功を返す。状態で選ぶとリモートで代替キーの変更を黙って捨て、キーを採ると他者が代替キーを変えた行の削除が例外になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「変わった代替キーを自分で書く」
- **代替キーを取る保存の 2 つめの文脈は、`HeldBackConnectionInterceptor`（`AddGeneratedEfCoreRepositories` が足す）が差し替えの間だけ接続の破棄を止めて持ち主かを返し、同じ接続を元の持ち主で戻す。止める印は文脈ごとに差し替えの間だけ持つ**：止めないとプールの文脈が次の保存で破棄済みの接続を使い、印を 1 つの値にするとほかの文脈の破棄まで止めて接続が漏れる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「2 つめの文脈の接続の戻し方」
- **EF Core が `UPDATE` を送らない行（キー以外の列がすべて DB の作る列＝キーだけ・キーと版だけ・代替キーと版だけの表）は EF Core 版 Repository が自分で書き、当たらなければ `SaveChanges` の 0 行と同じ分類へ回し、版はコミットの後にエンティティへ渡し、書いた行は保存の戻り値に数える**：書かないと、消えた行の `UpdateAsync` が `true` を返し、古い版を見逃し、代替キーを書いた版がエンティティへ届かず次の保存が偽の競合になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SaveChanges が書く列を持たない行」
- **EF Core の保存のやり直しは行ごとに・分類の後で数え、フックありの経路は試行ごとにトランザクションを張り直し、採番値はコミット後に書く**：10 行以上の解決で必ず失敗する・二重の文・幻の版が残る。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「保存のやり直しと実行戦略」
- **カスケードの `ExecuteDeleteAsync` は根のキーを先に読んで子孫から消す**：条件の再評価で子孫だけが消え、`Contains` は SQL Server の上限を超える。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「カスケードの ExecuteDeleteAsync」
- **SQL Server の EF Core 版のクエリ（LinqQuery・ExecuteDelete・ExecuteUpdate）のパラメータは、値が列の型に入らないときだけ `SqlServerQueryParameterInterceptor` が値の型で束縛し直す（判定は QuickER 版の `QueryValueFits` と同じ規則の写し）。UPDATE の値は変えず、簡易 DSL の文字列のリテラルは局所変数へ持ち上げてパラメータにする**：EF Core は比べる列の型で束縛し、桁の外の decimal と範囲・小数 4 桁の外の money・smallmoney は丸めて誤った行を返すか例外になり、Unicode でない列と比べる ASCII の外の文字は `?` に化けて化けた行に一致し、列の型を教えた datetime・smalldatetime の列と比べる値は 1/300 秒・分へ丸められる（`ExecuteDeleteAsync` は違う行を消す）。UPDATE の値を変えると、SET の値が置き直した値やサーバーの変換で保存される。定数のままだと非 Unicode のリテラルになり直せない。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SQL Server のクエリのパラメータの型」
- **生成 DbContext は SQL Server のときだけ全部のエンティティの型で `OUTPUT` 句を使わず、ExecuteDelete・ExecuteUpdate の件数は `SqlServerRowCountInterceptor` が自分の文の `@@ROWCOUNT` で読む（SaveChanges・利用者の生 SQL・SQL Server でない接続は触らない）**：外すとトリガーのある表への SaveChanges が Msg 334 で断られ、一括削除・一括更新の件数がトリガーの書いた行まで数える。利用者の生 SQL を書き換えると文の意味が変わる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「トリガーのある SQL Server の表への書き込み」
- **PostgreSQL の EF Core 版のクエリ（LinqQuery・ExecuteDelete・ExecuteUpdate）の `date` のパラメータは、値が時刻つきの `DateTime` のときだけ `PostgreSqlQueryParameterInterceptor` が timestamp で束縛し直し（`date[]` の IN のリストは timestamp の配列にし）、timestamp で送る値は Kind を外し、`time` のパラメータと IN のリストは LinqQuery のコマンドでだけ、値が 0〜24:00:00 の外のとき値の型（interval）にする**：外すと Npgsql が時刻を落とし、`day < 正午` がその日の行を落とし `day == 正午` が当たる（`ExecuteDeleteAsync` は違う行を消す）。Kind の枝を外すと Kind=Utc の値との比較を Npgsql が断り、time の枝を ExecuteDelete・ExecuteUpdate のコマンドへ掛けると SET の値の日の部分が黙って落ちる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「PostgreSQL のクエリのパラメータの型」
- **PostgreSQL の EF Core 版は、実行器の `ApplyPredicates` で、値が行に依らない値オブジェクトの `Contains` を null を除いた値の `Contains` と `HasNull(values) && x == null` の OR へ書き換える（`NpgsqlValueObjectListNulls`・PostgreSQL の接続のときだけ）**：外すと Npgsql が配列のパラメータの要素ごとに値オブジェクトの変換を当て、null を含む IN が `NullReferenceException` になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「PostgreSQL の値オブジェクトの IN の null」
- **SQL Server の EF Core 版は、実行器の `ApplyPredicates` で、受け手が `EF.Parameter` の並びの `Contains` を、null を除いた並びの `Contains` と `x == null` の OR へ書き換える（`SqlServerParameterListNulls`・核は PostgreSQL と共有）**：外すと、null を含む並びを EF Core が WITH の無い OPENJSON で送り、列が持てない要素が暗黙の変換で丸められて別の行に当たるか変換で失敗する。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SQL Server の 1 本のパラメータで送る並びの null」
- **生成 DbContext は SQL Server と Oracle のときだけ `ConfigureConventions` で既定の decimal の型を `decimal(38,19)` にし、続けて拡張点 `ConfigureConventionsPartial` を呼ぶ。精度を指定した列・指定しない列のプロパティの型と、列と比べるパラメータの型は変えない**：外すと、decimal と比べる bigint の列を EF Core が `decimal(18,2)` へ CAST し、整数部が 16 桁を超える行が 1 行でもあると、名前付きクエリ・手書きの LINQ・IN・`ExecuteDeleteAsync` のどれもが桁あふれの例外になる（パラメータでないのでインターセプターでは直らない）。整数の列と decimal の列の比較は相手の列の型へ CAST するので直らない（docs の既知の割り切り）。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SQL Server と Oracle の既定の decimal の型」
- **SQLite の EF Core 版は、実行器の `ApplyPredicates` で、整数を decimal へ広げた等値・IN を行に依らない値との整数の比較へ書き換える（`SqliteIntegralDecimalEquality`・SQLite の接続のときだけ。順序比較と decimal の列の比較は書き換えない。行に依るかは `PredicateExpressionParts.IsRowFree` が決める。`Contains` は EF Core が自分で IN にする受け手だけで、整数の側の中も書き換える）**：外すと、EF Core の SQLite プロバイダが TEXT の比較（`'10'` と `'10.0'`）にし、`qty == 10m` が 0 行・`!=` が全行・IN が整数の値を落とす。中のラムダの引数を数えると、`prices.Select(p => p).ToList()` のような値が書き換えから漏れる。利用者の型の `Contains` を書き換えると完全一致の IN になり、整数の側を訪ねないと条件式の中の等値を文字列で比べる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SQLite の整数と decimal の等値」
- **EF Core 版は、実行器の `ApplyPredicates` で、比べ方の引数が行に依らずカルチャの値の string のメソッド（`Equals`・`Contains`・`StartsWith`・`EndsWith`・`IndexOf`・`string.Compare`）を、プロバイダに依らず名指しの `InvalidOperationException` で断る（`CultureStringComparisonRefusal`。序数は断らない）**：外すと、MySQL のプロバイダがカルチャの比べ方を列の照合順序の比較として黙って訳し、C#・インメモリと違う行を返す。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「カルチャの比べ方の文字列のメソッドを断る」
- **値オブジェクトの列の Fluent 桁指定・Unicode でない列の `IsUnicode(false)`・値オブジェクトの文字列一致の LIKE の対応付け・SQLite の `.Value` は CAST せずに読み直す**：CAST が既定の型になる、SQL Server が列を変換して比べる、Oracle の null パターンが全行に一致する、SQLite が decimal・日時の `.Value` を TEXT・NUMERIC で比べる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「値オブジェクトの列と式の翻訳」
- **主キーで引くキーはメンバー参照で式木へ渡す・生 SQL と Save フックの SQL は DbContext のコマンドタイムアウトを写す・生 SQL のエンティティ取得は除外 blob 列を必須にする**：クエリのコンパイルが増える、接続の既定のまま走る、次の保存で blob を上書きする。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「主キーの引き当て・生 SQL・タイムアウト」
- **EF Core 版 Repository の SQLite のロック待ち（`SqliteBusyTimeoutInterceptor`）**：`UPDATE … RETURNING` が別の接続の読み取りだけで即座に失敗する。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「SQLite のロック待ち」
- **EF Core 版の Include のある取得は、Include の木の外のナビゲーションを初期状態へ戻す**：戻さないと EF Core が同じ結果の行どうしを自分でつなぎ、同じクエリの答えが実装先で割れ、リモートでは循環が `[null]` で書かれる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「Include の木の外のナビゲーションを戻す」

### リモート

- **リモートサービスの構成と配布（クライアント固定部は Core パッケージ、サーバー固定部は `RemoteServerEngine`、per-entity 出力はモード間で不変）**：置き場を崩すとパッケージ参照モードで出力が変わる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「構成と配布」
- **`RemoteAccess` は既定値なしの必須**：全行の読み書き削除面の開放/保護を既定値に決めさせない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「認可」
- **エンドポイントのマップはエンジンのジェネリックメソッドへ集約し、`OnServerError` と 500 の詳細非公開はグループのメタデータで繋ぐ**：アセンブリを跨ぐ partial 契約が使えず、署名を変えるとワイヤ互換が崩れる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「エンドポイントのマップ」「500 の詳細非公開とサーバーエラーのフック」
- **クライアントの失敗分類（JSON でない 200・VO 検証違反・本文を読めなかった理由・バイナリ転送の 2xx 判定）**：プロキシの 200 を成功と読んで別物の HTML を blob に書く。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「クライアントの分類」
- **400 の分類は `ClassifyFailuresAsync` の 1 か所・必須フィールド欠落とページング引数と未定義の `ConcurrencyMode` は 400**：リポジトリ奥の例外が 500＋ログ＋フックに化ける、版チェックが無効化される。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「400 の分類」
- **切断はタイミングに依存せず無応答で扱い、要求のタイムアウトは 504 にする**：混んだ機械で切断が 400 / 500 に化ける、タイムアウトが空の 200 になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「切断とタイムアウト」
- **生成サーバーは DB を使えなかった失敗（DB の例外を含み届かない判定が真・自分のリポジトリの結果不明の包み）だけを 503 で答え、ログ・`OnServerError`・詳細の非公開は 500 と同じにし、クライアントは 503 を答えの来ない失敗として読み取りは届かない・書き込みは結果不明にする。双方向同期は包みを外して内側の失敗を報告する**：DB の例外を含まない網の失敗まで 503 にするとサーバーの不具合が一時的な停止に見え、同期が包みを報告すると届かない判定が偽になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DB を使えない失敗の 503」
- **保存の応答は保存した行の列の値を運び、クライアントは位置で突き合わせて書き戻す（`Saved` / `Unsaved`）。版も列の値だけが運び、値の欄が無い・数が合わない応答は名指しの例外で断る**：Save フックが書いた値・採番列・計算列がクライアントへ届かない。列の値が版を運ばないと版がクライアントへ届かず（次の保存が偽の競合）、値の無い応答を断らずに確定すると同じく版が書き戻らない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」
- **リモートの転送（`RemoteJson.Options`）は DateTime を時差も `Z` も付けない往復書式で書き、tick を保って Unspecified で読む（DateTimeOffset には当てない）**：外すと Local の値がクライアントとサーバーの時差の違いだけずれて保存され、暦の両端の Local の値は 400 になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DateTime は Kind を落として運ぶ」
- **リモートの転送（`RemoteJson.Options`）は列挙を宣言どおりの名前だけで書いて読み（序数で一致・数も大小違いもカンマ区切りも断る）、エンティティの計算で出すだけのプロパティ（`IsAdded` など）を運ばない**：数で運ぶと並び順が契約になり、標準の文字列の変換器は `"Unchanged, Updated"` を `Removed` と読んで打ち間違いが削除になる。計算プロパティは説明書に載ると書けるように見える。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「列挙は宣言どおりの名前だけで運び、計算プロパティは運ばない」
- **生成サーバーの OpenAPI の説明書は、変換（`AddGeneratedRemoteOpenApi`）を足すと通信の形（CLR 名・値オブジェクトの中身・列挙の名前・結果の型）と一致し、同期と生存確認の路を載せない。操作は `WithName` でなく `RemoteOperationMetadata` で名指す。同じ変換が Microsoft.OpenApi 2.x（net10.0）と 3.x（net11.0）の両方でコンパイルできる**：ずれると説明書から作ったクライアントの要求が通らないか応答を読めず、エンドポイント名は同じ名前がアプリにあると全要求が 500 になる。変換なしの説明書のスキーマは通信と合わない。片方の版の型名を書くと、もう片方の版のサーバーがコンパイルできない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「OpenAPI の説明書」
- **除外した無制限バイナリ列は JSON の通信で値として運ばない（`EnterRemoteRequest` の印・`StripExcludedFromResult`・EF Core の `KeepStoredUnboundedBinaries`）**：全列を書く EF Core のサーバーが保存済みの blob を NULL や空で上書きする。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「除外した無制限バイナリ列を値として運ばない」
- **バイナリ転送エンドポイント（404 の marker・411 / 413・`allowUnboundedUploads` のオプトイン）と、アップロードの要求は HttpClient の版の設定を写す**：設定ミスが「データなし」に化ける、413 がリセットで捨てられる、長さ違反の blob が保存される、HTTP/2 に設定しても blob のアップロードだけが HTTP/1.1 で出る。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「バイナリ転送エンドポイント」「クライアントのアップロード」
- **リモートの DI 登録は非 keyed・keyed × ベースアドレス版・HttpClient ファクトリ版の 4 本**：keyed 版が無いとサーバー＝HTTP・ローカル＝SQLite の構成を組めない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DI 登録」
- **一緒に取るナビゲーションを持つ名前付きクエリの応答だけが `RemoteJson.WithParentReferences` で読んだ親参照を運び、null の親参照は書かない。汎用の口と保存の要求は運ばず、説明書は操作の行のコンポーネントで親参照を説明し、除外列の取り除きは読んだ親も歩く**：null を書くと子の行で「読んでいない」と「親が無い」が区別できず説明書のスキーマと食い違い、親を歩かないと EF Core のサーバーが Include のクエリでだけ blob を運ぶ。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「Include の応答は読んだ親だけを運ぶ」

### 双方向同期

- **同期の生成条件と診断**：実効方言が sqlserver+sqlite のちょうど 2 つ・`GenerateRepositories`・同期可能テーブル 1 件以上でなければ生成時エラー、固定長文字列の主キーは警告（空白詰めでキーが置き換わり収束しない）。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「生成の条件と診断」
- **名前がスキーマ修飾の表は同期の対象から外して Warning `CodeGen_Warning_SyncSchemaQualifiedTables` で名指しし、参照元にも数えない（同期できる表が 1 つも残らなければ生成時エラー）**：SQLite ではその表が別の DB の表になり、`main` の状態の表へ書くトリガーを付けられないので、外さないと実行時に初めて止まる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「生成の条件と診断」
- **同期の支援の生成が同期する表は `IsSyncEligibleTable` の 1 つで決め（主キーが 1 列・スキーマ修飾でない・図の同期の対象にしない印が無い）、印の表は記述子もトリガーも持たないが参照元には数え、同期する表が DB の外部キーで印の表を参照すれば Warning で名指しする**：判定を写すと記述子の無い表を数えて検査が通り、同期の無い生成物ができる。参照元に数えないと、洗い替えが範囲の外の行を巻き添えで消す。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の対象の判定」
- **開くたびの確認は図の印の表（`DiagramExcludedTableNames`）から前置き `quicker_sync_trg_` のトリガーと行の状態・再開点を大文字小文字を区別せずに落とし、`excludeFromSync` の表のトリガーと記録は落とさない**：落とさないと印を付ける前のトリガーが送られない記録を溜め続け、序数で引くと別の綴りの残りを見落とす。`excludeFromSync` の表まで落とすと、同じ DB を同期するほかの構成の未送信が消える。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「図で同期の対象にしない表の片付け」
- **送信は版で守る更新・後勝ちの上書き・LocalWins の強制で、Versioned＋ServerWins は何も送らずに範囲の未送信を捨ててサーバーの行で戻す。巡に分け、断られた書き込みは進展がある限り次の巡へ回し、断られた理由は書き込みが失敗したときだけサーバーの状態で確かめ、どれにも当たらなければ元の例外を投げ直す**：表の中だけで回すと一時的な失敗や一意な値の空きを持ち越して後勝ち＋ServerWins が変更を捨て、参照の有無を推測で決めると偽の競合で削除を捨てる。頼んでいない取り消し（HttpClient の時間切れ）を素通しすると、説明のつく断りが報告されずに実行ごと取り消しに化ける。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「送信」
- **断られた書き込みの理由を確かめる 3 つの問いは DB が持つ制約だけを数え、論理の親・論理の外部キー・論理の一意制約（利用者の重複チェックが論理の一意制約の名前で報告する違反を含む）では断りを説明しない**：数えると、通信の失敗のような説明のつかない失敗が競合として報告され、後勝ち＋ServerWins の実行がその変更を捨てる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「送信」
- **削除伝搬は適用のトランザクションの中で全部の表について書き込みの前に流し、未送信の変更のある行と外部キーの違反で残すと決めた親は消さない**：後ろへ回すと消える行の一意な値を書き込みが取れず、親を消すとローカルの外部キーの違反が残る。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「削除伝搬」
- **洗い替えの `SyncRefreshResult.DiscardedChanges` は、適用が実際に捨てた行の数（数えるのは `ApplyAttempt.NoteDiscarded` の 1 か所）**：捨てると決めた数を返すと、途中に書かれて残った変更を捨てたと報告する。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「洗い替え」
- **洗い替えの途中に端末が書いた行は残す（`Force` が捨てるのは連番が捨てると決めたときのままの行だけ）**：残さないと、洗い替えの間の利用者の編集が知らされずに消える。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「洗い替え」
- **版なしテーブルは後勝ちモードのときだけ全量スキャンで同期し、除外はラン単位と構築時の 2 層**：Versioned は版なしに触れない宣言を保つ。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「版なしテーブルと後勝ちモード」
- **キーのテキストは日時の Kind を落とし、decimal を指数表記にせず、文字列キーのページングは列の型へ CAST し、datetime2・date のキーはテキストで束縛して datetime2 へ CAST し（`ServerAfterKeyValue`）、datetime のキーは datetime へ CAST する**：Kind つき・指数表記・nvarchar 比較・datetime2 で束縛した値との比較でそれぞれ行が一致しない・毎回止まる・読み飛ばす・同じ行を返し続ける。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「キーのテキスト」
- **SyncAsync が変更を捨ててサーバーの行で戻したローカル行は `LocalRowChanges`（理由 `DiscardedByServerWins`）に残し、例外のときも Data で運ぶ**：載せないと捨てた行を利用者が知る手段が無い。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「実行が変えた行の一覧」
- **差分ソースは `HasMore` で継続を決め、HTTP は差分ソースの薄い remoting で上限は呼び出し側の値**：勝手な ceiling は実行中のトランザクションの行を読み飛ばす。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「差分ソースと HTTP」
- **同期のテストのエンジン**：決定的なシナリオは `SyncModelRuntimeTests`・`SyncModelHttpRuntimeTests`・`SyncModelSqlServerRuntimeTests`・`SyncSupportRemoteAdoSqlServerRuntimeTests`（`SyncModelEngineTransports.SqlServerOnly`・`ISyncModelTransportTests`・`SyncModelRuntimeTests.ScenarioParts_CoverEveryScenarioOncePerTransport`・`SyncModelRuntimeTests.InterruptScenarios_CoverEveryPointAndShape`・`SyncModelRuntimeTests.Family`）が流す。実 SQL Server の固有は `SyncSupportAdoSqlServerFixtureRuntimeTests`。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「ガードテストの一覧」
- **ローカルの変更の記録のトリガーは、適用中の印が 0 のときだけ名指しした列だけで記録し、挿入は除外した無制限バイナリ列の名前を全部、主キーを変える更新は更新後のキーと古いキー（削除）の両方を記録し、更新後のキーには除外した無制限バイナリ列の名前を全部付ける。グラフ保存は DB から消した行だけが削除として残り、トリガーを張らない表のグラフ保存は同期する子だけを記録する**：印を見ないとエンジンが書いた行がローカルの変更として送り返され、列を名指ししないと後から足した列を上書きし、挿入で名前を付け直さないと入れ直した行の blob が降りたまま送られず、主キーの変更で付けないとサーバーが知っているキーへ移した行の blob が送られず、写し待ちの列にも付けると端末の代わりの値（空か前の blob）を動かした行の中身として送る。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「ローカルの変更の記録（SyncLocalTracking）」
- **トリガーを張る前にキーの列と除外した無制限バイナリ列が `main` の表にあることを確かめ、無ければ何も変えずに名指しで断る**：SQLite の `CREATE TRIGGER` は列を検査しないので、張るときは成功し、その表への書き込みがすべて `no such column` で失敗する。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「ローカルの変更の記録（SyncLocalTracking）」
- **接続が開くたびの確認は、`schema_version` と DB ごとの印の組で覚え、失敗したら接続を閉じてから投げて覚えた値を進めない**：`schema_version` だけだと差し替えた DB のファイルを見逃し、鍵に定義のハッシュが無いと表の集合が違うガードが互いの結果を取り、ハンドラが投げるだけだと例外が出たのに接続が開いたまま残る。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「開くたびの確認（SyncLocalTrackingGuard）」
- **記録させずに書く API（`SyncLocalTracking.WriteUntrackedAsync`）は、渡された接続の 1 つのトランザクションの中で適用中の印を立てて戻し、どの出口でも `ROLLBACK` を試みてから元の例外を投げ直す。入れ子と利用者のトランザクションの中の呼び出しは名指しで断る**：Microsoft.Data.Sqlite は SQL の `BEGIN` で始めたトランザクションを接続を閉じても巻き戻さないので、終わらせない出口があると、プールの接続がトランザクションと書き込みのロックを持ったまま戻り、ほかの接続の書き込みが `database is locked` で失敗する。印をコミットして立てる形にすると、ほかの接続の書き込みまで記録されなくなる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「記録させずに書く（SyncLocalTracking.WriteUntrackedAsync）」
- **`quicker_sync_state` の列 `applying` は、エンジンが書く間（同期・洗い替えの適用と `WriteUntrackedAsync`）だけ 1 になる利用者への契約で、開くたびの確認は前置き `quicker_sync_trg_` のトリガーだけを張り直す**：列の名前・意味を変えると、印を読む利用者のトリガーが黙ってエンジンの書き込みでも動き、前置きを見ずに落とすと利用者のトリガーが同期のたびに消える。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「利用者のトリガー」
- **開くたびの確認は、コミットされて残った適用中の印を 0 に戻す（開いているトランザクションの印は見えないので戻さない）**：戻さないと、端末のどの書き込みも記録されないまま、同期が何も送らずに成功し続ける。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「開くたびの確認（SyncLocalTrackingGuard）」
- **ドライバの型を名指しする接続ファクトリの包み（`ObservedSqlConnectionFactory`）は SQLite の固定の側に置き、同期の固定のエンジンは ADO のドライバに依存しない**：同期の側へ置くとパッケージ参照の形の生成コードが ADO のドライバを直接参照する。出す条件は `sync_support || runtime_package_export`。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリを包む型（ObservedSqlConnectionFactory）」
- **同期のエンジンがローカルの行を読み書きする口は Core の契約 `ILocalRowStore` で、SQLite の実装 `SqliteLocalRowStore` は `EntitySaveMetadata` の SQL と束縛をそのまま使う。エンジン用の接続は、接続ファクトリが返した開く前の接続を `Pooling=False` に書き換えて作る**：ファクトリの外で作ると `busy_timeout`・開くたびの確認が掛からず、プールすると閉じた後もファイルを掴む。一意な値の重なりは SQLite の拡張のエラーコード（主キー 1555・一意制約 2067）でしか見分けられない。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「ローカルの行を読み書きする口（SqliteLocalRowStore）」
- **行ごとの状態の表のエンジンの列は、トリガーの `ON CONFLICT` が名指ししない（削除・作り直し・主キーの変更をまたいで保つ）。例外は主キーの変更の新しいキーで、トリガーが `applied_version` に古いキーの値を写し、古いキーの写し待ちのうち端末が書いていない列を `blob_owed` へ運び、`owed_key` に写す元のキーを書き、`blob_columns` からその列を外す。状態の表は作り直さない**：上書きすると、サーバーが知っている行を知らない行として送り直し、作り直すと未送信の印が消える。新しいキーの `applied_version` を写さないと、付け替えた行を古い読みの保存と取り違えて ModifiedOnServer を報告するか、古いキーで読んだ古い実体の付け替えを見逃す。写し待ちを運ばないと、写しがまだの行を動かしたときに端末の代わりの値が送られてサーバーの blob を空か古い値で上書きする。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「ローカルの変更の記録（SyncLocalTracking）」
- **`AddGeneratedSyncEngine` は、ローカルの接続ファクトリの最後の登録を開くたびの確認つきの `ObservedSqlConnectionFactory` で包み、スコープの `SyncEngine` を `SqliteLocalRowStore` と外部キーの順の `SyncTable` で組む。登録の後でローカルの接続ファクトリを登録し直すと、エンジンを組むときに名指しの `InvalidOperationException`。状態の表の読み書きは `SyncState` の 1 か所**：登録し直した接続ファクトリの接続は確認を通らず、ローカルの変更が記録されないまま同期が成功し続ける。写しを置くと、トリガーとエンジンが状態の表の列を別々に読み書きして食い違う。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「生成と DI」
- **同期が他者の内容を降ろした後に、降ろす前に読んだ実体を保存した書き込みは、行の状態の `applied_version` より古い版を持つので、版で守る送信がその版を元の版にして送り `ModifiedOnServer` にする（比べ方は `SyncState.IsOlderVersion`）**：見分けないと他者の内容を競合なしに上書きし、同じ版の書き直しで進めると、同じ実体の再保存や洗い替えの後の保存が偽の競合になる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「古い読みの書き込みの見分け」
- **同期の適用は 1 つのトランザクションで、削除伝搬を書き込みの前に行い、外部キーを確かめ、再開点を保留の行の手前で表ごとに保存する。違反で保留した行を参照する端末に無い親の子（捨てる行のキーで読んだサーバーの行を含む）と、残す親が参照する消した親は、同じ試行で保留・残す。洗い替えも同期も再開点を書く**：削除伝搬が後ろだと消える行の一意な値を取れず、再開点が保留を越えると行が二度と降りず、書かないと毎回取り直し、鎖を 1 段ずつ保留すると深さ 200 を超える鎖で試行の上限に当たって毎回止まる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「段の順と適用」
- **適用の外部キーの検査は main の全部の表を子の表ごとに流し、SQLite が検査を断る表は、同期する表か同期する表を参照する表なら名指しで止め、ほかは飛ばす**：DB 全体で検査すると端末の無関係な表 1 つの「foreign key mismatch」でどの同期も止まり、同期する表に絞ると一意な列を参照する親の保留を見落とす。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「段の順と適用」
- **適用の外部キーの違反が名指す親は 1 か所の判定（`SpareParent`）で、その試行の削除伝搬が消した親は残し（`keep`）、その試行で書いた親は保留にする。エンジンは子の行も同期しない表も書かない**：エンジンの知らない一意な列への外部キーで端末の行（同期しない表・その実行で除外した表・受信だけの実行の未送信の子）が参照する値をサーバーが変えると、保留しなければ同期が "left foreign key violations it cannot explain" で毎回止まる。保留した親は子が参照を外すまでサーバーの内容に追いつかない（docs の既知の制限）。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「段の順と適用」
- **送信の決着は、書き戻された版を基準の版にし、行の連番が送る前に読んだものと同じときだけ未送信を外す。ServerWins が戻せなかった行の決定は印（`sw_seq`）で後の実行へ持ち越す**：連番を見ないと送る間の編集が黙って消え、持ち越さないと戻せなかった行の古い内容が後で送られる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「送信」
- **同期の無制限バイナリ列は、挿入として届いた行なら全列を送り、列を送る前に行の版を仮に記録し、降ろした列は写し待ちから一時ファイルを通して写す。別のキーへ移した行の写し待ちは、列を運ぶ実行の送信の前に元のキーのサーバーの行から写して送る。回転で入れ直した行は端末の blob を保つ**：挿入の行の列を絞ると blob の空な行がサーバーにでき、仮の記録が無いと列の送信の失敗の後に自分の書き込みを競合と取り違え、移した行を送る前に写さないと元のキーの削除が本当の blob を消して空か古い blob を送る（夜間の種 555）。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「無制限バイナリ列」
- **洗い替えの拒否の順は、引数 → blob の損失 → 範囲の外からの参照 → 未送信（`Force` で捨てる）。表を空にせず置き換え、blob を捨てる洗い替えは範囲の表の未送信の無い全行の除外列を空にし、両方に無い行の状態を消す。未送信の行を外す条件（`SyncEngine.NotUnsentCondition`）は行の状態の表を 1 回だけ読む。取得の失敗は端末を前のまま残す**：順を入れ替えると `Force` で抜けられない拒否が未送信の例外に隠れ、blob を残すと次の同期が古い blob を持ち続け、状態を残すと同じキーの新しい行が MissingOnServer になる。置けるかが分かる前に捨てる行の blob を空にすると、置けなかった行が未送信のまま blob だけ空になり、その行を端末がもう一度書いた後の同期が空の blob をサーバーへ送る。条件を行ごとに行の状態の表を引く形にすると、状態の表の索引が使えず、未送信のある 10 万行の表の洗い替えが数分かかる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「洗い替え」
- **取得は表ごとにページを流しながら降ろす行を数え、合計が `DownloadRowLimit`（既定 30 万行）を初めて超えた時点で範囲の表の未送信を 1 回読み、あれば適用の前に `SyncDownloadTooLargeException` で断る。同期はその実行が捨てる行も未送信に数え、洗い替えは `Force` で捨てる行を、行の連番が捨てると決めたときのままのときだけ数えない。サーバーへの呼び出しの順は変えない**：断らないと、未送信のある端末で、降ろす行の数に比例するメモリとロックの時間が上限なしに伸びる。適用の後で断ると端末が途中まで変わる。洗い替えが捨てる行を数えると、抜け出す道の `Force` の洗い替えが同じ例外で断られ、キーだけで外すと、適用が捨てずに残す書き直された行を数えず、上限を超えても断らない。呼び出しの順を変えると、同期のモデルの割り込みの点と失敗の注入が別の時点に当たる。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「取得と降ろす行の上限」
- **同期・受信だけの実行・洗い替えは、降ろす行が閾値（既定 2 万行）を超えて範囲の表に未送信が無いとき、塊ごとに確定する経路を通る。先に全部の表の削除伝搬を 1 つのトランザクションで流し、表ごとに 1 万行ずつ確定し、塊で保留した行は書かずに持ち越して、最後に 1 つのトランザクションでまとめて書く。持ち越しのある表の再開点は、最初に持ち越した行の手前で止める。洗い替えは削除の段で再開点を「何も取っていない」に戻し、`Force` で捨てる行は置き換えるまで行も blob も触らない。塊の経路のトランザクションは、前のコミットから隙間（`ChunkWriteGap`・既定 170 ms）がたっていなければ残りを待ってから始まる**：持ち越しを捨てるか最後の段を分けると、塊をまたぐ循環と一意な値の入れ替えが降りない。再開点を持ち越し中の行の先へ進めると、途中で落ちた実行の後にその行が二度と降りない。部品の写しを作ると、1 回で全部の道と結果が割れる。隙間を外すと、塊を続けて流す間、ほかの接続の書き込みが入れずに全部を待つ。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「塊ごとに確定する経路」
- **同期の実行は、同じ DB へプロセスの中で 1 本ずつ流し、同期の外で空にされた表を断り、引数を全部の入口で何かをする前に断る**：重なると状態の表と再開点が食い違い、空の表を受け入れるとサーバーの行が端末へ二度と降りない。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「実行の入口」
- **取得は、差分ソースが続きがあると答えたのに再開点が進まないとき、表を名指しした `InvalidOperationException` で止める。守りは `SyncTable` の取得の 1 か所で、同期・受信だけ・洗い替えが通る**：利用者が差し替えた差分ソースの誤りで、同期と洗い替えが終わらずに回り続ける。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「取得と降ろす行の上限」
- **未送信の一覧（`GetPendingChangesAsync`）は実行のロックを取らずにエンジンの表の行だけを返し、捨てる口（`DiscardPendingChangesAsync`・`DiscardAllPendingChangesAsync`）は実行のロックの中の 1 つのトランザクションで、今も未送信で連番が一覧のときのままの行にだけ、持ち越した ServerWins の決定と同じ印（`sw_seq`）を立てる。洗い替えは、印が今の連番と同じ行を未送信に数えず、`Force` で捨てる行と同じ扱いで置き換える**：未送信だけを外すと、端末の内容がサーバーと食い違ったまま残る。洗い替えが印のある行も未送信に数えると、捨てると決めた変更のために断られ、連番を見ずに外すと、捨てた後に書き直した内容を黙って捨てる。連番を確かめないと、一覧の後に書かれた編集を捨てる。実行の途中で印を立てると、捨てたはずの行が送られる。一覧がロックを待つと、長い同期の間、画面が一覧を読めない。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「未送信の一覧と捨てる口」
- **ServerWins が捨てる行のうちサーバーに行の無いものは `SettleDiscardsWithoutServerRowAsync` の 1 か所で決着させ、端末の行も無ければ行の状態の行を丸ごと消す（端末の行があれば未送信を外すだけで、行は削除伝搬が消す）**：消さないと `known` の残った状態の行が、その表を同期で空にした後の実行を毎回 `SyncLocalTableEmptiedException` で断らせ、同じキーで作った新しい行を MissingOnServer の偽の競合にする。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「送信」
- **同期の実行は、専用の接続を実行の入口で 1 本だけ開いて実行の終わりに閉じ、実行の中の読み書きはその接続を借りる。専用の接続を開く所は 2 か所（実行の入口・未送信の一覧）だけで、借りる口は実行の外で呼ばれたら名指しの例外にする。トランザクションの外では、その接続に文もトランザクションも開いたままにしない**：開く所を増やすと、1 回の実行が開く接続が段と送る行の数に比例して増え（開くたびの確認と PRAGMA が付く）、多くの端末を並べる実行で開閉の取り合いになる。閉じ忘れると実行の後もファイルを掴む。一覧が実行の接続を借りると、1 本の接続を 2 つの流れが同時に使う。文やトランザクションを開いたままサーバーを待つと、アプリのほかの書き込みが待ち切れずに失敗する。→ `src/QuickER.Runtime.Sync/CLAUDE.md`「実行の接続」

### GUI（アプリ）

- **完了通知は「外部とのやり取り＝モーダル／図ファイル自身の読み書き＝ステータスバー」で使い分け、失敗は常にモーダル**：提示先が割れる／MessageBox がスクロールせずボタンが画面外へ出る。→ `src/QuickER.Gui/CLAUDE.md`「完了通知の提示先」
- **更新フィードの環境変数による差し替えは `#if DEBUG` 限定、更新の適用は通常の終了経路の後（`PostExitActions`）だけ**：配布ビルドで任意フィードが更新の受け口になり、Closing を飛ばすと自動保存が走らない。→ `src/QuickER.Gui/CLAUDE.md`「配布と自動更新」
- **再起動の要求と起動処理を分け、再起動の直前に単一インスタンスの座を手放す**：適用が失敗すると QuickER が閉じたまま戻らず、座を持ったままだと新しいインスタンスが黙って終わる。→ `src/QuickER.Gui/CLAUDE.md`「再起動と単一インスタンス」
- **アプリ終了の連鎖は段ごとに `ShutdownSteps.Run` を通し、終了条件は `ShutdownMode` ＋ `MainWindow` の明示で紐づける**：前段の失敗で子プロセスが孤児になり、Hide されたウィンドウだけが残る。クラッシュ経路も同じ後始末を通す。→ `src/QuickER.Gui/CLAUDE.md`「終了の連鎖」
- **モーダルは必ず `DialogOwner.Resolve()` のオーナー付きで出し、実行中フラグを落としてから出す**：モードレスの機能ウィンドウの背面へ回り込んで画面が固まって見える。`PasswordBoxBehavior` の DP 既定値は null 必須。→ `src/QuickER.Gui.Common/CLAUDE.md`「モーダルはオーナー付き」「PasswordBoxBehavior の DP 既定値」
- **自動整列（格子・階層・力学・追記）は図の形に依らず、決定的で表を重ねず、追記は既存を動かさない**：同じ図の配置が開くたびに変わる・表が重なる・追記で既存が崩れる。→ `src/QuickER.Gui/Services/CLAUDE.md`「自動整列の共通の性質」

### GUI（ViewModel）

- **保存・読込直後の最終既知ハッシュは書き出した／読み取った内容そのものから採る（ディスクを読み直さない）**：隙間に書いた外部内容を自分の内容と誤認し、次の Ctrl+S が照合を素通りする。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「最終既知ハッシュ」
- **上書き保存は書き込み前にディスクの現状を見て確認する**：外部の内容や将来版のデータを黙って消す。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「上書き保存の確認」
- **自動保存の文書メタは図の内容のハッシュを持ち、起動時に照合する**：落ちた後に別の図が前のファイルのパスつきで復元され、確認なしに上書きする。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「自動保存の文書メタ」
- **外部変更の内容変更の通知は照合を読み始めた順に届け、後から読み始めた照合が決着した後に届く古い照合の通知と、削除・リネームより前に読み始めた照合の通知は捨てる（判定と発火は `DocumentFileWatcher` の専用のロックの中で 1 つ）**：捨てないと古い内容の通知が最終の内容か削除の通知の後に届き、余分な再読込か古い内容についての確認が出る。読めなかった照合を決着に数えると、ほかのプロセスが共有なしで開いている間の外部変更が通知されない。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「文書と外部変更検知」
- **文書の外部変更検知（クリーンは自動再読込・ダーティは確認）と、処理前のドラッグの打ち切り（開始時点へ復元）**：コミットすると自動再読込が確認ダイアログへ化け、素のリセットは履歴に無い変更を残す。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「文書と外部変更検知」「外部変更の処理とドラッグの打ち切り」
- **読み込んだ図（開く・再読込・外部変更の自動再読込・起動時の復元）は、配置を持つ表を保存した位置と幅のまま戻し、配置の欠けた表だけを既存を動かさずに追記する（配置が無い・空なら全体を自動整列）**：崩すと、外部で書いた図を開くたびに位置が変わるか、欠けた表が原点に重なる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「文書と外部変更検知」
- **確認ダイアログの前に図から作った結果は、確認の後で `DiagramRevision` を比べ、変わっていれば当てずに取りやめる**：自動再読込やチャットの編集を古い結果で上書きして捨てる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「確認の間に変わった図」
- **図の一括置換は `ClearDiagramCollections` を通して解除は Clear の後、`RunBulkDiagramUpdate` で再取得を最外側の終了時 1 回にする**：追跡が漏れて幽霊コマンドが積まれ、所要時間が要素数の積で伸びる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「図の一括置換」
- **選択・検索結果・作成中リレーションの始点は図から外れた時点で解く**：追跡の外れた要素を編集して履歴に残らず、古い検索結果から削除すると同じ Id の別の表のクエリまで消える。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「選択・検索結果・作成中リレーションの解除」
- **図の ViewModel の読み書きプロパティは「Undo で追跡する」か「履歴の外」のどちらかに宣言し、連動変更は 1 履歴に畳み、削除は `IndexedRemoval`**：表に無い新プロパティが履歴に残らず、連動変更が別履歴になる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「Undo の追跡宣言」
- **選択候補コレクションは `CandidateListSync.SyncTo`（Move）で同期し、選択中の項目を ItemsSource から外さない／当て直しは「候補へ足す → 選択 → 絞る」の順**：ComboBox が null を書き戻して正本を変え、Undo/Redo 中にアプリが落ちる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「選択候補コレクションの同期」
- **受け付けない名前（識別子の上限・表せない文字）は DDL の入口と同じ判定で、GUI の確定・ツール応答・方言切替の確認に知らせる**：判定の写しが食い違う。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「名前の上限の通知と方言切替の確認」
- **一意制約カード（行リストの構成列編集・UQ マーク・列削除でカスケード・名前の欄は図の制約名との重複を断る）**：重複選択や制約の変質、DDL の制約名の重複を防ぐ。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「一意制約の GUI」
- **カードのキー標識の論理の装い（破線の下線）は見えている標識の制約の状態だけで決め（`ColumnKeyMarkPalette.IsLogical`）、列の派生の状態 2 つは VM の論理の印の通知と列のルールの終わりで求め直す**：変更追跡で拾うとツール・Undo の書き込みを取りこぼし、下線が図の制約と食い違う。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「一意制約の GUI」
- **主キーの順序の GUI（`EntityViewModel` の保持とミラー、`SetPrimaryKeyCommand` で 1 履歴）**：取込→保存で順序が消え、ロックを迂回する。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「主キーの順序の GUI」
- **リレーションの GUI（ペア行エディタ・親 PK 全列の自動ペア化・列削除で全ペアクリア）**：自動ペア化が単独の `id` を誤爆する。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「リレーションの GUI」
- **同じ親子の 2 本目のリレーションは作れ、列ペアの編集は同じ親子のほかのリレーションと同じ列ペアの集合になるときだけ断る（判定はツールと同じ `Relationship.FindSameForeignKey` の 1 か所・断ったら行の選択を正本へ戻す）**：判定を写すとツールと GUI で通る形が割れ、当てると DDL に同じ外部キーが 2 本出て DB に断られ、選択を戻さないと行の通知の後段が重複を正本へ書く。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「リレーションの GUI」
- **同じ 2 表の間の線は番号ごとに平行にずらし（自己参照は同心のループ・本数 1 の座標は変えない）、番号は図の並びから、リレーションの増減の後と一括更新の終わりの 2 か所だけで振り直す**：振り直しを外すと作成・削除・Undo の後に線が重なったまま残り、後ろの線を画面で選べない。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「同じ 2 表の間の線」

### GUI（ビヘイビア・ビュー）

- **キャンバスの進行中操作の静的状態は `[ThreadStatic]`、`CanvasViewportBehavior` は後始末も対（ウィンドウへの 5 購読を外し、`Loaded` で戻す）**：並列テストが状態を奪い合い散発失敗になり、ウィンドウの入力を拾い続ける。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「進行中操作の静的状態は [ThreadStatic]」「CanvasViewportBehavior の後始末」
- **キャンバスのビヘイビアはマウスのボタン・位置・修飾キーとドラッグ＆ドロップの開始を `BehaviorInput` から読み、視覚ツリーの祖先は `VisualAncestors` で辿る**：迂回すると入力の列のエンジンが見る値と製品が読む値が食い違い、エンジンが緑のまま製品だけ壊れる。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「入力の読み口（BehaviorInput）と祖先の辿り方（VisualAncestors）」
- **Space のパンは、キーボードで移ったボタン類の Space を横取りしない（`MostRecentInputDevice` を使わない）。ただしパンの実行中は除く**：Tab で移ったボタンが押せなくなる。パンの実行中の Space やリピートの判定し直しをボタンへ回すと、ボタンがキャプチャを奪ってパンが切れ、解放でボタンが押される。リピートを判定し直すと、パンの途中でフォーカスが移ったボタンが押される。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「Space のパンは、キーボードで移ったボタン類の Space を横取りしない」
- **押下の間の手：パン待機の間はカードを動かさずラバーバンドを始めない、キャンバスの外で離したラバーバンドの保留をウィンドウの監視で捨てる、列一覧の行ヘッダーのクリックの後にドラッグ元を残さない**：パンの見回しでカードが動く・外から持ち込んだドラッグで範囲選択や並べ替えが始まる。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「押下の間の手（パン待機・押下の外での解放・列一覧の行ヘッダー）」
- **全画面表示は通常サイズを経由して最大化し、通常サイズへ戻されたら枠を戻す（最小化では解かない）**：タスクバーが前面に残る／掴めないウィンドウが残る。→ `src/QuickER.Gui/Views/CLAUDE.md`「全画面表示」
- **パネルを畳むときは中の論理フォーカスをパネルの外へ出す**：`LostFocus` が発火せず入力途中の値が黙って消える。→ `src/QuickER.Gui/Views/CLAUDE.md`「パネルを畳むときは、その中に論理フォーカスを残さない」
- **DataGrid は行の追加・削除の既定を切り、列一覧の Delete は `RemoveColumnCommand` へ結ぶ**：列の削除が履歴にも未保存にも残らず後始末も通らない。→ `src/QuickER.Gui/Views/CLAUDE.md`「DataGrid の行の追加・削除」

### 取込・エクスポートの形式

- **形式の往復は形式の往復のエンジン（形の行 × 形式の共通の表明・規則の行・マージの行）で確かめ、形式の違いはアダプタの宣言だけが持つ（運ばない面は根拠つき・告知する形式は告知で説明できる面を宣言しない）**：宣言が抜け道になると往復の取りこぼしが黙って緑になる。→ `src/QuickER.Gui/Services/CLAUDE.md`「形式の往復のエンジン」
- **Mermaid / DBML の出力は、表現できない情報を `DetectOmissions`（図の中身から判定）で告知し、形式ごとにセッション 1 回、SQL DDL・定義書・画像は告知しない**：判定が出力とずれる／毎回の通知が形骸化し本当の欠落が埋もれる。→ `src/QuickER.Gui/Services/CLAUDE.md`「出力形式の情報欠落告知（Mermaid / DBML）」
- **往復する形式（DBML・Excel 定義書）は自分の出力が書いた形を取込で断らない（型の無い列は DBML が `""`・Excel が空のセル、同じ列ペアの 2 本は 2 行）**：自分が書いたファイルを読み戻せない。→ `src/QuickER.Gui/Services/CLAUDE.md`「往復する形式は自分の出力を読む（型の無い列・同じ列ペアの 2 本）」
- **一意制約・主キーの順序・複合外部キー・制約名の形式ごとの扱いと、名前の無い関係の既定名は `NameUnnamedForeignKeys` 共有**：形式間で図が食い違う。→ `src/QuickER.Gui/Services/CLAUDE.md`「一意制約・主キーの順序・列ペアの入出力」
- **DBML の取込はテーブルブロック内の行をキーワードだけでブロックと判定しない**：`records` などの列が消え、`note` で取込全体が失敗し自分の出力を読み戻せない。→ `src/QuickER.Gui/Services/CLAUDE.md`「DBML の取込：テーブルブロック内の行をキーワードだけでブロックと判定しない」
- **Excel 定義書の取込は書式のバージョンが今の値のときだけ読み、リレーション一覧の列は `TableDefinitionDocumentLayout` の定数だけで指し、ON DELETE・ON UPDATE・DB の制約・グラフ保存の読めない値は断る**：古い書式を読むと列の位置が違い、ON DELETE の列を関係として読むなど黙って別の意味になり、打ち間違いを既定の値で読むと CASCADE のつもりの外部キーが NO ACTION になる。→ `src/QuickER.Gui/Services/CLAUDE.md`「リレーション一覧の列と書式バージョン（Excel 定義書）」
- **Excel 定義書の取込は、カラム名が空でほかのセルに値がある行を断る（表の終わりとみなさない）**：行と後ろのカラムが黙って消える。→ `src/QuickER.Gui/Services/CLAUDE.md`「Excel 定義書の取込：名前が空の行」
- **Excel 定義書の取込と C# リバースは、主キーの列を `ColumnNullability.AllowsNull` で NOT NULL として読む**：図だけが NULL 許容の主キーを持ち、DDL と生成コードと食い違う。→ `src/QuickER.Gui/Services/CLAUDE.md`「取込は主キーの列を NOT NULL で読む（Excel 定義書・C# リバース）」
- **Mermaid / DBML の識別子・ラベルは `ExportTextSanitizer.Sanitize`、DBML のリテラルは `DbmlLiteral.Escape` / `Unescape` の対**：名前による注入と二重の復元。→ `src/QuickER.Gui/Services/CLAUDE.md`「出力のエスケープ」

### 機能モジュール

- **フィーチャーモジュール方式：Gui は機能の型を知らず、依存は「プラグイン → 契約 ← ホスト」、`FeatureToolbarItem` の BeginsGroup は起動時のみ反映**：機能プロジェクトが Gui に混ざる／実行中に変えても折返しが変わらない。→ `src/QuickER.Extensibility/CLAUDE.md`「フィーチャーモジュール方式」「FeatureToolbarItem」
- **`IErDiagramHost` の能力と、列リネーム時のクエリ条件追従（`QueryConditionRenameFollower`、読めない新名は書き換えない）**：機能側が図を壊す／Undo で条件が戻らない。→ `src/QuickER.Extensibility/CLAUDE.md`「IErDiagramHost」「列リネームのクエリ条件追従」
- **`ReplaceQueries` は、クエリの一覧が変わったときだけ呼ぶ（クエリ定義ダイアログと内蔵チャットの `set_query` は保存の形＝`IErDiagramHost.QueriesSavedForm`、正本は `JsonStorageService.QueriesToJson` の前後で比べ、列リネームの追従は条件を書き換えたときだけ）**：何も変えない OK・同じ定義の `set_query` が図を未保存にし、ファイルを書かない MCP と答えが割れる。比べ方を写すと保存の項目を足したときに 1 か所だけ取り残される。→ `src/QuickER.Extensibility/CLAUDE.md`「クエリの差し替えは変わったときだけ」
- **同梱構成は `IncludeDbToolModules` / `IncludeAiModules` / `IncludeCodeGenModules` で独立に外せる**：外した構成で依存が残る。→ `src/QuickER.Extensibility/CLAUDE.md`「同梱構成」
- **接続プロファイルの暗号ファイルは「消すのは JSON の書き込みの前・書くのは後」**：新しい接続先と古いパスワードの組が残り、前の接続先の資格情報を別のサーバーへ送る。→ `src/QuickER.Db.UI/CLAUDE.md`「接続プロファイルの暗号ファイルの順序」
- **接続ダイアログは同期モードで方言を固定して一覧も固定の方言だけにし、接続テスト中は確定できず、ストアの失敗で一覧をディスクの実体どおりに保つ。DB 取込は世代が同じときだけ図を置き換え、同期のダイアログは確認を断ったら実行器を呼ばない**：固定した方言と違う接続先へ DDL を流す・画面に出ていない別方言のプロファイルの名前を変える・読めなかった一覧や開いた後にほかのプロセスが保存した同名から同じ名前のプロファイルを 2 つ作る・壊れたファイルを黙って空で出す・確認の間の変更を古い取込結果で上書きする・取り直せなかった古いスクリプトを流す・取り直せなかった同期を一致したと見せて閉じる。→ `src/QuickER.Db.UI/CLAUDE.md`「ダイアログとコマンドの状態の不変条件」
- **接続プロファイルは（DBMS, 名前）で一意で、ストアの `Upsert`・`Rename` が書き込み用の 1 回の読み取りで同名を断る（判定は `SqlConnectionProfile.HasEntryKey` の 1 か所）**：ダイアログの一覧が古いまま保存すると同じ名前のプロファイルが 2 つでき、名前で上書き先を決める保存がどちらを指すか決まらない。→ `src/QuickER.Db.UI/CLAUDE.md`「接続プロファイルの（DBMS, 名前）の一意」

### MCP

- **MCP ツールの定義の正本は英語の `ErDiagramToolCatalog` 1 つで、GUI の `ErDiagramDynamicTools` と意味論を揃える**：食い違うと同じ呼び出しが GUI と MCP で違う図を作る。検証はどの変更よりも前に置く（GUI は変更をその場で VM へ反映するため）。→ `src/QuickER.Mcp/CLAUDE.md`「ツール定義の正本と両ホストのパリティ」
- **MCP の set_primary_key / set_unique_constraint / add_relationship / set_query の規則**（主キーは全体置換・外れた列の NULL 許容は据え置き・ロックを持たない非対称、制約名の衝突拒否、クエリ定義の検証を生成器と共有）：両ホストで図が割れる。→ `src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」
- **MCP はステートレスで、レイアウトを書かず、stdout を JSON-RPC 専用にする**：`file` の機械注入と「読込→変更→保存」で完結させ、stdout が汚れるとプロトコルが壊れる。→ `src/QuickER.Mcp/CLAUDE.md`「ステートレス設計」「stdio の純度」
- **コード生成ツールの結果は英語固定（`CurrentUICulture` だけ InvariantCulture にして戻す）**：CLI と resx を共有するため、外すと言語が漏れる。→ `src/QuickER.Mcp/CLAUDE.md`「コード生成ツール」
- **ツールの引数の形は実行前に入口（`ToolArgumentShape`）で 1 回だけ検査する**：外すと黙った既定値・型違いの読み捨て・生の例外になり、オブジェクトでない全体は引数を読まないツールが成功で答えて 2 つのホストの答えが割れる。値の読み取り（`TryGetProperty` の out の `ValueKind` を文字列・真偽値と比べる単発の読み取りの写しを含む）と列ペアの比較は正本 1 か所。スキーマの必須の引数は総当たりの手書きの必須の一覧と照合する（崩す元と入口の検査が同じスキーマを読むので、必須を外す退行が両方で緩んで赤にならない）。→ `src/QuickER.Mcp/CLAUDE.md`「ツールの引数の形の検査」
- **ツールの複数行の応答は改行を LF だけで組み、要約・クエリの一覧に埋め込む利用者の文（説明・名前・型・条件）の改行は空白 1 つへ畳む（`ToolResponseText.ToSingleLine`）**：ホストごとに改行が食い違い、説明や手で編集した図の名前の続きが偽の見出し・列の行に読める。→ `src/QuickER.Mcp/CLAUDE.md`「ツールの応答の改行」
- **MCP の呼び出しは `DiagramFileGate` で直列化し、何も変えない呼び出しでは図のファイルを書かず、`create_diagram` は上書きしない**：書くと開いている GUI が再読込・確認を出し、並列の変更系が互いの更新を消す。→ `src/QuickER.Mcp.Tools/CLAUDE.md`「何も変えない呼び出しで書かない」

### AI チャット

- **Copilot のシェル許可は、パスが取れないなら全要素が許可リスト（`dotnet` のみ）のときだけ承認し、URL 参照・書き込みリダイレクトは両方の枝で拒否する**：緩めると `dotnet build && curl … | sh` のような連結が通る。`dotnet` 自体が外へ出る経路は塞げない（残余）。→ `src/QuickER.AI/CLAUDE.md`「Copilot のシェル許可」
- **Copilot の接続は SDK 2.x で利用者が入れた copilot をパスで起動し、版の合わない CLI の起動の失敗は `CopilotRuntimeClient.TranslateStartFailure` が CLI か QuickER の更新の案内へ訳す**：訳さないと SDK の生の英語の文言が出て、何を更新すればよいか分からない。SDK の文言・起動の契約が変わると訳が黙って止まり、パスを渡さないと同梱していないランタイムを探して起動できない。→ `src/QuickER.AI/CLAUDE.md`「Copilot の SDK プロトコル」
- **内蔵チャットの CLI バックエンドは作業フォルダを一時フォルダへ隔離し、Codex は read-only を明示する**：実行フォルダが承認なしで読まれる。モック生成側は出力先へ書くので workspace-write。→ `src/QuickER.AI/CLAUDE.md`「CLI バックエンドの作業フォルダ」
- **Codex への送信は書き込みを取り消しと競わせ、書き込みロックは書き込みが終わるまで持ってちょうど 1 回手放す**：同期のパイプの書き込みはプールが詰まると取り消しが効かず、要求が取り消しでもタイムアウトでも戻らない。先に手放すと次の行が混ざり、手放し忘れると以後の送信が止まる。→ `src/QuickER.AI/CLAUDE.md`「Codex の送信の取り消しと書き込みロック」
- **チャットエンジン 4 種のツール実行と活動通知は `ChatToolInvocation` を通す**：通知を保護しないと購読側の例外で実行済みの呼び出しに「未実行」の結果が積まれ、AI が二重に操作する。引数は `Func<string>` で try の内側で取り出す。→ `src/QuickER.AI/CLAUDE.md`「ツール実行と活動通知」
- **チャットエンジン 4 種の共通の契約は 4 エンジンへ同じ行で流し、違いはアダプタの出典つきの宣言に置く**：エンジンごとに別々に書くと 1 エンジンだけの退行を見逃し、宣言を書き換えると行が黙って外れる。→ `src/QuickER.AI/CLAUDE.md`「チャットエンジンの共通の契約」
- **チャットのダイアログは、ターンの外に応答中の吹き出しを残さず、ターン中に接続方式を変えず、切り替えられない状態の切替を確認なしで断る**：外すと吹き出しが Markdown へ戻らない・実行中のエンジンを置き去りにする・開始待ちに会話を消す確認が出る。→ `src/QuickER.AI.Chat/CLAUDE.md`「ダイアログの状態の不変条件」
- **回答の Markdown 表示は、リンクを http / https に限り、画像を読み込まず、HTML を解釈しない**：AI の回答は外部入力で、他のリンクは UNC などで外部へ接続する。→ `src/QuickER.AI.UI/CLAUDE.md`「回答の Markdown 表示」
- **回答の組み立てに失敗したら、その吹き出しだけテキスト表示へ落とす**：インラインの深い入れ子はスタックを使い切ってプロセスごと落ちる。→ `src/QuickER.AI.UI/CLAUDE.md`「組み立ての失敗はテキスト表示へ」
- **吹き出しを内容の幅へ縮めるときは先に部品を測り、内側の余白は覚えずに毎回読む**：`PagePadding` が最初のレイアウト中に置き換わり、先に幅を決めると最後の文字が次の行へ落ちる。→ `src/QuickER.AI.UI/CLAUDE.md`「吹き出しの幅」
- **保存済みの API キーは「無い／読めた／読めない」を分け、読めないキーを空で上書きも削除もしない**：保存のオフで暗号ファイルが消える。→ `src/QuickER.AI.UI/CLAUDE.md`「保存済みの API キー」
- **`ForceClose` は中断 → エンジンの破棄をスレッドプールで上限つきに通す**：常駐プロセスが孤児になる。→ `src/QuickER.AI.UI/CLAUDE.md`「エンジンの破棄の作法」

### AI モック生成

- **モックフォルダの書き込みは `AtomicFile` で、ファイル → `mock.json` の順に成功してからマニフェストを差し替える**：書けなかった変更が次の保存へ紛れ込む。→ `src/QuickER.AI.Mock/CLAUDE.md`「保存単位とフォルダ」
- **手で書いた `mock.json` に同じ画面のファイル（`OrdinalIgnoreCase`）が 2 回あれば、`Open` が破損として断る**：開くと保存が先頭だけを更新し、削除が両方を消し、単一 HTML・設計書に 2 回出る。→ `src/QuickER.AI.Mock/CLAUDE.md`「保存単位とフォルダ」
- **画面の `entities` は、保存の経路と手で書いた `mock.json` の `Open` が同じ `NormalizeEntities` に通し、同じ名前は操作の和で 1 つにまとめる**：直さないと設計書の CRUD 表の綴り違いの列に別の宣言の操作が入り、再開のプロンプトに壊れた宣言が届く。→ `src/QuickER.AI.Mock/CLAUDE.md`「保存単位とフォルダ」「ツールと検証」
- **モックのツールの応答の改行は LF だけで組む**：ER 図のツールと流儀が割れる。→ `src/QuickER.AI.Mock/CLAUDE.md`「ツールと検証」
- **初回ターンは成功で終わったときだけ済みにする**：失敗を済みにすると開始プロンプトが届かず、次の再開が「変更なし」になる。→ `src/QuickER.AI.Mock/CLAUDE.md`「初回ターン」
- **モック生成のダイアログは、ターン中に接続方式とモックフォルダを変えず、作ったエンジンをちょうど 1 回破棄し、生成の可否と無効の理由を食い違わせず、押せない手は本体も同じ判定で断る**：変えるとセッションを切り離して完了が届かずダイアログが固まり、破棄が漏れると常駐の子プロセスが残り、本体が断らないと使えないフォルダへ mock.json を作る。→ `src/QuickER.AI.Mock/CLAUDE.md`「ダイアログの状態の不変条件」
- **モックのプレビューは遷移をフォルダ直下の html に限り、サブリソースを既定拒否し、ダウンロードを取り消す**：AI の HTML が外部へ通信・ファイルを置く。→ `src/QuickER.AI.Mock/CLAUDE.md`「プレビュー」
- **最終 `dotnet build` は自分の `.sln` を明示し、MSBuild の自動 import を無効化し、直前に `obj` / `bin` を削除する**：AI が書いた obj のターゲットや rsp がビルドで実行される。祖先の global.json / NuGet.Config は無効化しない。→ `src/QuickER.AI.Mock/CLAUDE.md`「最終ビルド」
- **成果物の探索はプロジェクトフォルダ配下だけを、アクセス拒否を無視して `MockProjectFiles` で走査する**：権限のないサブフォルダ 1 つでランが落ちる。→ `src/QuickER.AI.Mock/CLAUDE.md`「成果物の探索」
- **上書きの走査は、中を列挙できない出力フォルダを例外にせず `.\` の 1 件として確認に出し、隠し・システム属性の別ソリューションも出す**：投げると生成コマンドの未処理例外になり、黙って空にすると中の別プロジェクトを見落として確認なしに進む。→ `src/QuickER.AI.Mock/CLAUDE.md`「モックプロジェクト生成」
- **最終ビルド前の変更検知は、ホワイトリスト差分と内容 SHA-256 で行い、読めないフォルダ・リンクは毎回「変更」に出す**：サンドボックス外のビルドで AI のコードが走る。確認手段が null ならビルドしない。→ `src/QuickER.AI.Mock/CLAUDE.md`「最終ビルド前の変更検知」
- **API キー方式の提出パス（`ResolveEmitPath`）は拡張子ホワイトリストのまま保ち、保護フォルダは綴りの別名にも負けない形で照合する**：拒否リストに戻すと自動 import でビルドが任意コード実行になる。→ `src/QuickER.AI.Mock/CLAUDE.md`「提出パスの判定」
- **モックプロジェクト生成の実行器 4 種は権限を QuickER 側で絞らない（API キーだけ境界あり）**：権限差の正本は docs/ai-chat.ja.md の「注意」節。起動の設定と最終ビルドの境界越えの宣言は実行器の網がアダプタの宣言（出典つき）と照合する。→ `src/QuickER.AI.Mock/CLAUDE.md`「実行器 4 種」

### OS との境界
- **アプリ設定・作業状態の保存先はローカル（`AppDataPaths.LocalRoot`）の 1 つだけで、ローミングへ置かない**：DPAPI の秘密が他端末へ複製されても復号できない。→ `src/QuickER.Platform/CLAUDE.md`「保存先」
- **`.cmd` / `.bat` シムの起動は必ず `BatchShimProcessGuard` を通す**：引数の `"` や `&` が cmd の再解釈で引用の外へ抜け、任意コマンドの実行につながる。→ `src/QuickER.Platform/CLAUDE.md`「.cmd / .bat シムの起動」
- **外部のプロセス・URL・フォルダを開く処理は `ExternalLauncher` を通す**：入口ごとに書くと URL のスキーム制限やフルパス解決が食い違う。→ `src/QuickER.Platform/CLAUDE.md`「外部の起動」
- **パスがフォルダの中にあるかの判定は `PathContainment` だけが持つ**：前方一致を入口ごとに書くと末尾の区切りの扱いが食い違い、ドライブ直下で配下を 1 件も承認しない。→ `src/QuickER.Platform/CLAUDE.md`「パスがフォルダの中にあるかの判定」
- **利用者・AI から受け取った名前をパスに使う入口の判定は `PathSegments` だけが持つ**：入口ごとに持つと断る形が食い違う。→ `src/QuickER.Platform/CLAUDE.md`「パスの名前の判定」
- **ファイルへの書き込みは `AtomicFile` を通し、UTF-8 は `TextEncodings` だけが作る**：素の書き込みは途中で落ちると利用者のファイルが中途半端な内容で残る。→ `src/QuickER.Platform/CLAUDE.md`「ファイルの書き込みと文字コード」
- **原子的な書き込みの一時ファイルの名前は `AtomicFile.TemporaryPathFor` だけが組み立てる**：元の名前をそのまま付けると長い名前の保存が必ず失敗する。→ `src/QuickER.Platform/CLAUDE.md`「一時ファイルの名前」

### 設定
- **設定ファイルの保存は型が知らないキーを引き継ぎ、読み直しが `Unavailable` のときは書かない**：古い版で 1 度保存しただけで新しい版のキーが消える。→ `src/QuickER.Settings/CLAUDE.md`「知らないキーの引き継ぎ」
- **利用者の 1 操作を保存する呼び出し側は、保存の失敗（例外と `false`）を両方扱う**：握り潰すと保存できていないのに成功に見える。→ `src/QuickER.Settings/CLAUDE.md`「保存の失敗の扱い」

### テストの土台

- **エンジンの共通の枠組みは `TestSupport/Engines/` の 7 部品を通す。BCL と xUnit だけに依存する**：WPF に依存すると Compile リンクする Integration のビルドが止まる。既存の 7 エンジンは載せ替え済みで、変数名・既定の種の数・開始番号は不変。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「エンジンの核（Engines/）」「既存エンジンの載せ替え」
- **エンジンは次元表（`DimensionTable`）と網羅の計数（`CoverageCounter`）、登録簿、因子の棚卸し、行列の軸で「何をどの水準まで流すか」を宣言する**：一覧の組が出るようになったら一覧から消す。種の指紋が変わったら指紋と一緒に一覧も書き直す。`isValid` には原理的に起こり得ない組だけを書く。→ 同上「次元表と網羅」
- **乱数・総当たりの生成器が、製品は分岐するのに作らない形は、生成器の隣の `{生成器}NotGenerated.cs` に理由つきで宣言する（Accepted / Pending。受け持つ守りが無ければ印 `NotGenerated.Unguarded`）。種を使うエンジンの部分はどれも宣言を持つ**：生成器の XmlDoc の散文だけだと、理由が古くなっても照合されず、作らない形が黙って増える。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「作らない形の宣言」
- **札の対象の表の、減るだけの写し（`row-baseline.json`）に無い行は札を持ち、写しの書き直しは消えた Id を落とすだけで Id も表も足さない。直し残しの受け入れは分岐の軸の台帳（`BranchAxisLedgerEntries`）の項目で、領域の標準の軸の全部に答える**：行 1 本の受け入れでは隣の方言・値の形・入口の枝が黙って残り（3 回目の効果測定で新しい中以上 12 件中 6 件）、軸の問いにある水準を答えで選び落とす（4 回目の 4PE2・4XT2）。写しを書き直しで増やせると札の縛りが消える。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「分岐の軸の台帳と新しい行の札」
- **値の端（水準）の正本は値のプール（`TestSupport/ValuePools/`）で、端の判定は `ValueEdges.Classify` の 1 か所。両アセンブリの全部のエンジンの部分と単体の表は `ValuePoolUseDeclarations` に、値を受ける・受けない・後で棚卸しするのどれかを持ち、値を受ける部分のテストは端の値を直に書かずプールから引く**：直に書いた端はプールの水準を直しても追従せず、エンジンが受けるはずの端を作らなくなっても黙って緑のまま残る（3 回目の効果測定の見逃しの多くは入力の水準の抜け）。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「値のプール（ValuePools/）」
- **テストの土台は共有の部品（`GeneratedCodeCompiler`・`RuntimeReferenceSet`・`TwoHostToolHarness` ほか）を通す**：写しを作ると 1 か所だけ取り残される。→ 同上「共有の土台」
- **テストホストはサーバー GC で動かす（`QuickER.Tests` の csproj の `ServerGarbageCollection`）**：外すと並列の全件実行が GC の待ちでおよそ倍に伸びる（結果は変わらない）。→ 同上「共有の土台」
- **テストは MTP で動かし、global.json の `test.runner` と 2 つのテストのプロジェクトをそろえる。ワークフローの `dotnet test` は VSTest だけのオプションを持たない**：混在すると `dotnet test QuickER.slnx` が VSTest のプロジェクトを黙って飛ばし（件数にも出ない）、`--logger` は終了コード 5 でテストを 1 件も流さずに止まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「MTP の実行器」
- **CI の Windows のテストは build-and-test（QuickER.Tests）と、Integration を半分ずつ流す integration-tests-windows-sync / integration-tests-windows-rest に分け、どのテストのプロジェクト・どのテストも Windows で 1 回ずつ流し、Integration は厳格の ubuntu でも半分ずつの integration-tests-linux-sync / integration-tests-linux-rest で 1 回ずつ流す**：1 つのジョブで流すと 2 つのプロジェクトが 4 コアを取り合い、Integration を 1 つのジョブで流すと Windows の遅いランナーでも ubuntu の実 DB でもジョブの上限 30 分を超える。分けた形を崩すと、テストのプロジェクトや Integration の一部が黙って落ちるか、`QuickER.slnx` に戻して Windows で Integration を 2 回流す。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「MTP の実行器」
- **テストの一時フォルダは `TestTempFolder` で作り、親の名前のリテラルと `Directory.CreateTempSubdirectory` を書かない**：写すと消し忘れと失敗の経路での消し損ねが写り、%TEMP% に残りが溜まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「共有の土台」
- **夜間の深い実行は `nightly.yml`（`NightlyEngine` の目印）。種を使うテストは目印の true / false のどちらかを必ず宣言し、結果は TRX で残す**：宣言漏れは `SeedSource.Resolve` が赤にする。夜間なら埋まる組は赤にせず出力へ書く。→ 同上「夜間の深い実行」
- **夜間の 3 ジョブは 50 分未満を目安にし、上限の 60 分は上げない。Integration のコンテナのコレクションは `ContainerCollectionOrderer.Order` に長い順に載せて先に始める**：載せ漏れたコレクションは xunit の既定の順へ落ち、コンテナ 1 つで直列に流れる長いコレクションが後ろに並ぶとジョブの終わりが遅れる。間引く規則が普段の種を外すと、夜間に網羅の新しい欠けが出る。Integration を 1 つのジョブに戻すと目安を超え（53.5 分）、2 つの式を片方だけ変えるとテストが流れないか 2 回流れる。→ 同上「夜間の深い実行」「簡易 DSL の総当たり」
- **変異テスト（Stryker.NET）は `mutation.yml` が毎日（Model の 3 本）と週 1 回（Provider の 10 本と CodeGen のエスケープ）流し、結果は報告するだけ（`thresholds.break` 0）。範囲は `stryker/*.json` のファイル単位の mutate。起動は `scripts/run-mutation.ps1` の 1 か所で、範囲のソリューションの `../` を外した写しをルートに作って Stryker を呼び、必ず消す。ci.yml の build-and-test は同じスクリプトの `-TestsOnly` で同期の計画の範囲を流す**：点数で赤にすると夜間が常に赤になり、ファイルの改名・プロジェクトの追加・一覧の載せ忘れで範囲が黙って空になる。`../` のパスのままだと Stryker がテストを 0 件と数えて止まり、写しが残るとルートの引数なしの `dotnet build` が MSB1011 で止まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「変異テスト（Stryker.NET）」
- **テストの型の静的な初期化は、変異させる範囲の製品の振る舞いを走らせない（製品の関数で作る入力・期待は行を流すときに組むか値で書く）**：変異テストはテストサーバーを変異ごとに作り直さないので、最初に表を触った変異の下の値か型の初期化の失敗が残り、後の変異が偽の Killed になり、毒の入った表の行は流れず、点数が回ごとに動く。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「変異テスト（Stryker.NET）」
- **変異テストの範囲はファイル単位で割り、1 ジョブ 4.5 時間未満（上限 330 分）を目安にし、2 回続けて 5 時間を超えた範囲と、点数が何週も同じで範囲のファイルが変わっていない長い範囲は、理由と再開の合図つきの休止（`PausedStrykerTargets`）を相談する**：漏れたファイルは一度も変異させず、重なったファイルは同じ変異を 2 回数えて要約を水増しし、長いジョブと数時間遅れる定時の起動は 04:16 UTC 付近の切断と上限 330 分に当たる。休止中の範囲を数えないと、休止しただけのファイルが漏れとして赤になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「変異テスト（Stryker.NET）」
- **変異テストの範囲（Model・Provider と 5 方言・CodeGen.CSharp）では、早く抜ける if の `||` の 2 つ目以降の項の `out` の変数と、条件のパターンの変数（単独の `is not { } x` を含む）と、初期化子なしに宣言して if / else if の枝で代入し最後の else の跳びで抜ける変数を、if の後ろで使わない**：Stryker が if の跳びを消す変異が CS0165 になり、そのメソッドの変異を全部外して（Safe Mode）検査しない。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「変異テスト（Stryker.NET）」
- **種の指紋の要約は機械のカルチャ・時差に依らない（`SeedSummary.UnderInvariantCulture`）**：日本語・日本時間で作った記録が英語・UTC の CI で食い違う。→ 同上「種の指紋」
- **フォーカス・キー入力・Activated に左右される GUI テストは `WindowActivationTestCollection` に入れる。合成のマウス・キーの入力を流すテストは `PhysicalInputKeys.Isolate` のスコープで、実際のマウスのボタンか修飾キーが押されている間は待ってからキーの状態の表のボタンと修飾キーを「離れている」に固定する。テストは窓の本当の前面を取りに行かず、窓をアクティブにするときは `TestWindowActivation.ActivateWithinThread` を通す。固定の自己検査は、表に書いた値が途中で消えた回だけ流し直す（`PhysicalInputKeys.RunWrittenTableCheck`）**：並列だと全件実行でだけ落ち、利用者がほかのアプリで押したボタン・修飾キーが WPF のコントロールと KeyBinding の照合に混ざる。書いた値が残った失敗まで流し直すと本物の欠陥を隠し、前面を取ると全件の途中で戻った利用者のクリックでテストの窓のフォーカスが消える。失敗時の状態は `GuiFailureDiagnostics` が書く。→ 同上「GUI テストの土台」
- **スレッドプールで届く仕事（外部変更の監視の通知・単一インスタンスのアクティブ化の合図・エンジンの破棄）の効果を上限つきで待つテストのクラスは、`ThreadPoolDeliveryTestCollection`（か単独で走る `WindowActivationTestCollection`）に入れて単独で流す**：仕事はスレッドプールの空きを待つので、並列の全件と変異テストの初回で上限を割って時々落ち（破棄は 33 秒の間にも始まらなかった）、変異テストが初回のテストの実行で止まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「スレッドプールで届く通知を待つテスト」
- **入力の列のエンジンは、WPF のコントロールが読む実際のマウスのボタンと修飾キーを入力を流すたびにキーの状態の表で「離れている」に固定して破棄で戻し（`PhysicalInputKeys.Isolate`）、違反は見つけた瞬間に状態を記録して新しい失敗の記録だけを書く（`GuiFailureDiagnostics.CaptureViolation`）**：固定しないと全件の実行中の利用者のクリックで DataGrid にキャプチャが残り全件でだけ落ちる。例外フィルターの記録だけでは、値で返して窓を閉じた後に表明する違反は 1 件も残らない。名指ししないと、フォーカスが外から消えた違反が製品の欠陥と見分けられない。自己検査を流し直さないと、全件の裏の利用者の操作で表が同期し直された回に偽の赤になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「GUI テストの土台」「入力の列のエンジン」
- **ソースを走査するガードは条件コンパイルのどの分岐も読む（`ConditionalSourceParse`・`SourceSymbolScan`）。Roslyn のパースを直接呼ぶのは理由つきの一覧だけ**：1 通りのパースだと外れる分岐の禁止呼び出しを見落とす。→ 同上「ソースを走査するガード」
- **テストで DbContext のプロバイダを指定する呼び出しの直後には `.IgnoreServiceProviderCacheLimit()` を続ける**：EF Core のサービスプロバイダが 20 を超えると関係の無いテストが全件実行で落ちる。→ 同上「EF Core のテストの構成」
- **テストが作る同期・実装先の一致・翻訳パリティの SQLite の DB は `SqliteLightJournal`（MEMORY・synchronous=OFF）で開く。`PERSIST` にしない**：Windows で既定の接続との混在が `disk I/O error` になる。→ 同上「SQLite のテストの DB」
- **簡易 DSL の条件の意味は総当たり（`DslConditionFuzzTests`）で docs の意味と照合する。オラクル `DslFuzz.Evaluate` は docs の写しで、実装の挙動を写さない**：既知の失敗の一覧は空で保つ。網羅の単位 `DslFuzzUnits.Coverage` を種の前に流す。→ 同上「簡易 DSL の総当たり」
- **簡易 DSL の総当たりの 5 本は単位を並べて流し、照合は全単位が終わった後の 1 か所（`DslFuzzRunner.RunSuiteAsync`）だけで掛ける**：照合を単位や行ごとに分けると、既知の失敗の「起きない」と網羅しない組が全単位の和で判定できず、単位を流し忘れても何も赤にならない。→ 同上「簡易 DSL の総当たり」
- **src のすべての単位は、宣言から作る守りの範囲か、理由つきの守りの無い領域（`ImpactMapDeclarations`）のちょうど一方にあり、地図（`impact-map.md`）は宣言と一致する。決まった形の行の表は必ずどちらかの台帳に載せる**：新しいプロジェクト・フォルダ・表が守りの外に黙って増え、変異テストの結果を領域ごとにまとめられなくなる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「影響の地図」
- **単発のテストの増減は、CI の build-and-test が Step Summary に報告するだけで、数では赤にしない**：数で赤にすると修正のたびに CI が止まり、写しで分類すると地図と食い違う。`continue-on-error` を付けると数えられない失敗まで緑に化ける。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「単発のテストの報告」
- **「関係ない」「入れない」「作らない」の否定の主張は根拠の範囲（確かめた箱と覆わない箱）を持ち、作らない形は機能 × 実装先の行列のセルに出し、テストが書く既知の乖離は docs の節か台帳の Accepted を名指し、保守側はどの判断の保守側かを書く**：範囲の無い主張は確かめていない実装先・構成まで覆って見え、名指しの無い既知の乖離は製品の誤りを正として固定し（6XTA1）、判断を書かない保守側は向きを読み違える（6PE1）。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「根拠の範囲」「テストが書く既知の乖離と保守側の名指し」

### テストの土台（Integration）

- **同期計画の総当たりは、実 DB の総当たりに静的な規則（R1〜R13・前寄せの M1）と警告の正しさの規則 W1・W2 などを足し、同じランナーと既知の失敗の一覧で照合する**：実 DB が断る形を予言できない規則や、網羅の行を夜間だけに回すと、普段の実行で偽の欠け・見逃しが出る。W1 が無いと、偽の警告が予言された失敗として合格する。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「静的な規則」「網羅の行」
- **能力の組の網は、計画が外した項目を最初から選ばずに計画を作り直しても、新しく外れる項目が無く同期スクリプトが同じこと（関係 N3＝除外の不動点）を表明する。除外の連鎖の形は生成器の 9 本目の乱数の列が組み、起きた形を網で必須にする**：外すと、除外を周の外へ出す退行のうち、静的な規則が判定しない SQLite の形と、予告の警告があって静的な規則が通す Oracle の形が、種からは赤にならない（期待の行とソースの規則だけが残る）。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」「生成器と方言の宣言」
- **同期計画のテストが読むセクションと差分の項目の形（`plan.Sections`）は、計画の文の並びから導くテスト側の写し（`SyncPlanSections`）で、文を落とさない**：写しが文を落とすか取り違えると、期待の行・静的な規則が計画の一部を見ないまま緑になる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」
- **同期計画の総当たりの普段の種の数は 5 方言とも門（50）以上にし、必須の形の表明と網羅しない組の照合をどの方言でも普段の CI で行う。普段の種に出ない実 DB の必須の形は形の種（派生の `ShapeSeeds`）で決定的に出す**：普段の数が門を下回ると、方言の DDL・取込で形や変更の種類が消えても実 DB の段が黙って空振りする。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「照合のまとめ方」
- **同期の差分と計画の期待は期待の行 `SyncPlanExpectationRows` に置き、実 DB の段は汎用の表明 1〜5 で流す（既知の失敗の一覧は通さない）**：計画が警告しない失敗は `ExpectsUnwarnedFailure(理由)` の行でだけ受ける。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「期待の行と実 DB の段」
- **失敗後に制約が消えていないことは規則 1〜5 で強く表明し、1 種の例外は記録して次の種へ進む**：例外でテストごと止まると前の種の違反が隠れる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「総当たりの表明と運用」
- **実装先どうしの一致は、生成器の手・結果の表・値の表・網羅の行・決まった形のシナリオ・比べ方の例外 3 つで固定し、外部キーとナビゲーションが食い違うグラフは乱数の列で作らない。値の幅は本流と別の乱数の列で重ね、日時は tick・decimal は値で比べる**：作ると保存の手が断られるだけで後の列が何も比べない。値の幅を本流の列で引くと操作の列が変わり、既知の失敗の一覧と網羅の行の種が別の形になる。例外を観測した結果から決めると、K1 のような偽の競合まで吸い込む。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「実装先どうしの一致」
- **生成コードのランタイムテストは「共通基底 1＋バックエンド派生 N＋派生固有 Fact」で書き、存在しない面はスキップでなくサブクラス階層で分ける**：派生を足すだけで全共通シナリオが掛かり、機能×実装の網に穴が開かない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「ランタイムテストの形」
- **同期のエンジンの振る舞いは、同期のモデルの 4 つの転送が同じ宣言のシナリオをエンジンの端末で流して確かめる。転送の比べる相手の直結の結果は、違反の無いものだけをシナリオごとに 1 回流して使い回し、取り出すたびに持ち主のシナリオを確かめる（`SyncModelDirectRuns`）**：分割がシナリオを落とす・重ねると静かに行が欠ける・同じコレクションに置くと 1 本ずつ流れて SQL Server のコレクションが Integration の終わりを決める。使い回しの鍵を誤ると、流していないシナリオの結果で行が緑になる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「双方向同期のテスト」
- **生成コードのランタイムのテストは、テストのクラスの属性 `RuntimeCell`（機能・実装先の正本 `RuntimeTarget`）とエンジンの実装先の軸から担当を導き、どの機能 × 実装先も担当か行の表 `RuntimeMatrixRows` の宣言のちょうど一方にして、行列を生成物 `runtime-matrix.md` で固定する**：手書きの行列だと実装先の解像度が足りず（EF Core のプロバイダ・リモートのサーバー）空きが見えず、宣言が実態とずれても気づかない。実装先を足しても空きが名指しされない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「機能 × 実装先の行列」
- **同期のモデルが一意な値の同じさを判定するときは、サーバー役の比べ方（`ISyncModelServerRole.UniqueValues`）を通し、実 SQL Server の写しは世界を作るたびに実 DB の `=` と突き合わせる**：序数のまま比べると、SQL Server が大文字小文字・末尾の空白だけの違いを正しく断った競合を根拠なしの違反にし、写しが照合順序とずれると判定が黙って割れる。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期のモデル（SyncModelRuntimeTests）」
- **同期のモデルの決定的な行が、実行の途中にサーバーへ書かれた行の降り方を期待するときは、サーバー役の性質（`ISyncModelServerRole.FixesFetchCeilingAtRunStart`）で枝を選び（期待の手 `WhenServerFixesCeilingOp`）、転送の名前で分けない**：転送の名前で分けると同じ性質のサーバー役（直結と HTTP の実 SQL Server）で期待が割れ、上限を固定する側の取りこぼしの無さを誰も表明しない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期のモデル（SyncModelRuntimeTests）」
- **同期のモデルは「止まらない・収束・消失なし・根拠のない競合なし」を乱数の操作の列で表明し、構成の行列と割り込みの点（同期と洗い替えの途中の端末とサーバーの書き込み＝行 `interrupt-*-refresh-force`・`interrupt-*-clean-refresh` を含む）で補う**：根拠のない競合や空振りの割り込みを見逃すと、同期の退行が緑のまま残る。根拠のない版の競合はその端末がそのキーをサーバーとそろえた後の書き手だけで数え、消失なしは破棄・競合を控えた時点より後の書き込みを期待値に入れる（窓と位置が無いと、端末とサーバーが消した行の作り直しの偽の競合を昔のサーバーの削除で見逃し、破棄の後の書き込みの消失を見逃す）。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期のモデル（SyncModelRuntimeTests）」
- **同期のモデルの転送（HTTP・実 SQL Server）の乱数の種は続いた番号から取らず（HTTP は 5 刻み・実 SQL Server は 4j＋(j を 2 で割った余り)）、普段と夜間の数のそれぞれで直結の同じプロフィールの種の範囲に入れる。網羅の行は出すはずの組を宣言する**：続いた番号だと、生成器が種を 4 で割った商でモード×ポリシーを配るため、HTTP の普段の 10 種が Versioned だけ、実 SQL Server の普段の種が 後勝ち × LocalWins を欠き、転送ごとの網羅を誰も表明しない。網羅の行が組を出さなくなっても、網羅の照合は行を名指ししない。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「同期のモデル（SyncModelRuntimeTests）」
- **同期のモデルの判定役は、端末のエンジンを面越しに呼び、状態の面・端末の状態の表を読まない台帳で実行 1 回ごとの結果を照らし（署名 `5/` の族）、外部キーの違反は手・実行の前後で比べて新しいものだけを数える**：最後の状態と書き手の数だけで判定すると、古い内容での上書き・報告の無い破棄・持ち越した決定の上書きが緑のまま残り、台帳がエンジンの印を読むと、エンジンが印を間違えたときに判定が一緒に間違える。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「判定役の継ぎ目・台帳・実行ごとの照合」
- **Oracle のフィクスチャの接続は ODP.NET の文のキャッシュを使わず（`SelfTuning = false`）、`ResetSchemaAsync` はスキーマを空にする前に、ユーザーの全セッションの開いたカーソルが上限の半分以下であることを確かめる**：既定のキャッシュは違う文を流したプールのセッションに上限の約 12 手前までカーソルを溜め、後のテストのリセットがまれに ORA-01000 で落ちる（溜めたテストが分からない）。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「Oracle のコンテナの開いたカーソル」

### docs と CLAUDE.md の照合
- **docs の方言の表は宣言と一致する（目印 `<!-- dialect-table: 名前 -->`）**：登録の無い表は照合されず静かに嘘になる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「docs の方言の表」
- **docs のクラス図（目印 `<!-- class-diagram: 名前 -->`）の類・注記・矢印は、ランタイムと生成フィクスチャの型と一致し、英日で同じ**：手で描いた図は、型を改名・移動しても誰も直さず、継承の向きや拡張点を誤って教える。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「docs のクラス図」
- **ルートの `CLAUDE.md` の機械照合できる一覧は書式が契約**：書式を変えるときはテストも更新する。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」
- **src のコメント・ワークフロー・スクリプト・生成テンプレートが名指すテストの名前と行 Id は実在する（読み方は CLAUDE.md の照合と同じ関数）**：テストの改名・表の行への移し替えで名指しが古いまま残る。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「src・ワークフロー・スクリプト・生成テンプレートの名指し」
- **CLAUDE.md 群が書いた影響の地図の名前は地図に実在し、地図の名前とテストのクラスの名前に続けて書いた行 Id はその持ち主のテストのソースにある**：台帳の部分の改名・行の移し替えで、地図の名前で書いたガードが黙って古くなる。tests/ の全体だけで照合すると、組み立てる行 Id が別の表の文字列で偶然通り、行が消えても赤にならない。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」
- **CLAUDE.md がバッククォートで裸に書いた Pascal_Pascal の形の語は、src と tests の C# か resx に識別子として実在する**：クラス名つきの形しか見ない照合では、消えたテストのメソッド名が名指しのまま古く残る。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」
- **CHANGELOG（英日）の Unreleased の項目は、種類の見出しの下の「- **要約** — 本文」の 1 行で、本文は 2 文以内、行は上限の字数（日本語 250 字・Breaking 280 字、英語 460 字・Breaking 520 字）に収まる**：文章だけの規則では、区切りごとに項目を書き足すうちに 1 項目の字数が 0.3.0 の約 2.4 倍に伸び、リリースの前に詰め直すことになった。太字で始めない項目や折り返した続きの行はガードを素通りする。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CHANGELOG の項目の長さ」
- **Markdown のリンクと docs への名指し（「」の見出しと GitHub の URL を含む）は、実在するファイルと、GitHub と同じ規則で作るアンカー・見出しを指す**：docs を分けたり見出しを変えたりすると、docs・CLAUDE.md・src のコメント・生成物のリンクが黙って見出しに着かなくなる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「docs へのリンクと名指し」
- **ルートの索引の行は 1 行 600 字以内で、ガードの一覧を書かない**：文章だけの規則では、不変条件を足すたびに行が伸び、要求のたびに読まれるルートが重くなる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「ルートの索引の行の長さ」

## コーディング規約

- コメント（XmlDoc と行コメント）は日本語で書き、ビヘイビアや主要メソッドに付ける（samples/ 配下の手書きコードと生成テンプレート `*.scriban` は英語。→「プロジェクト概要」）
  - **今の仕様を書き、経緯を書かない**：入力・出力・境界値・ほかの要素との関係を書く。理由は「なぜこの設計か」だけを書き、「なぜ変えたか」「従来は」「〜に戻すと」は CHANGELOG・不変条件の節・コミットの本文へ書く。テストの XmlDoc の「◯◯にするとこのテストが赤になる」は、テストが何を守るかの仕様なので書く
  - `<summary>` は 1 文の見出しにする（体言止め・「〜する」。bool を返すものは「〜か」で書き、条件を括弧で添える。例：「列が NULL を持てるか（NULL 許容の印があり、主キーの列でない）」）。テストのクラスは「`X` の…を検証するテストクラス」
  - `<remarks>` は `<para>` の段落に分けるか、段落に分けずに直に書き、同じ判定を通す入口・壊すと何が起きるか・なぜこの形かを書く
  - `<param>` は名詞 1 つで足りる。`<summary>` の「〜か」が戻り値を言い切っていれば `<returns>` は省く
  - 型・メンバーは引ける限り `<see cref="..."/>` で書き、引けない名前（ほかのアセンブリの型・ツール名・規則の Id）は `<c>` で書く
  - 行コメントは、何をしているかより、並び順や意図を書く
  - 言葉は不変条件の索引と同じもの（正本・写し・名指し・断る）を使い、カタカナ語より日本語の言い方を選ぶ。docs の一文一行は当てない（文は折り返して続ける）
  - **末尾の 。**：`<summary>`・`<param>`・`<typeparam>`・`<returns>`・`<value>`・`<exception>` は末尾に付けない（括弧で終わるときも「…）」で止める。文が 2 つなら間にだけ付けて「A。B」）。`<remarks>` の段落と、段落に分けずに直に書いた本文（`<para>`・`<list>`・`<code>` で切った塊ごと）は文章なので、どの文にも付ける（後ろの `<list>`・`<code>` を導く「：」で終わる段落・塊と、`<list>` で終わる段落は除く）。ガード：`SourceRuleTests`（規則 `doc-comment-trailing-period-src`・`doc-comment-trailing-period-tests`・`doc-comment-remarks-para-period-src`・`doc-comment-remarks-para-period-tests`・`doc-comment-remarks-loose-period-src`・`doc-comment-remarks-loose-period-tests`）。行コメントも同じ形に寄せる（ガードなし・書き換えるときに直す）
- `if` / `for` / `switch` / `try` 等のブロック前後には空行を1行入れる（最終判断は CSharpier の挙動を優先）
- 文字列リテラルの定数化は一貫性重視：一部の表示文言だけを定数化せず、やるなら同種をまとめて整理する
- ビルド警告は可能な限り解消する

## ワークフロー

- `git add` / `git commit` は**ユーザーの明示的な指示があるまで実行しない**（変更はワーキングツリーに残してレビューを待つ）。ブランチ作成はタスク開始時に行ってよい
- **コミットメッセージは「件名 70 字前後の要約＋空行＋本文に詳細」**。設計判断・検証結果の全文は本文へ書く（情報量は減らさない）。件名は切り詰めでなく要約として完結させ、履歴から識別できる固有性（機能名・対象コンポーネント名）を持たせる。Co-Authored-By トレーラは本文末尾
- 計画・教訓は `tasks/todo.md` / `tasks/lessons.md` に記録する運用。**tasks/ はリポジトリに含めない**（メンテナのローカルで非公開管理・.gitignore 済み）。tasks/ が存在する環境では、セッション開始時に lessons.md を確認する
- レイアウト等ビジュアルに直結する機能は、機能テストに加えて見た目の品質指標（占有面積・充填率・交差数・線長）を実測してから完了とする（lessons.md 参照）
- **不変条件を足すときは、その不変条件を壊すと赤になるガードテストを同時に足し、このファイルの索引に 1 行（何を守るか・壊すと何が起きるか・詳細の場所）、詳細をその領域のフォルダの CLAUDE.md に書く**（索引の行は 600 字以内。ガードテスト名と影響の地図の名前は詳細の側の「ガード：」に書き、索引には書かない）。詳細を書く CLAUDE.md が無い領域なら、そのフォルダに新しく作る。文章だけの不変条件は静かに嘘になる——記述と実装が食い違ったまま残っていた例（性能の doc・ServerWins の docs 乖離）があったための運用。書いたテスト名・CLAUDE.md のパスと見出しは `ClaudeMdReferenceTests` が実在を照合する
- **GitHub Actions のアクションは commit SHA でピンする**（`uses: owner/action@<sha> # vX.Y.Z`）。タグは可変で、上流のタグ付け替え・乗っ取りで実行内容が黙って差し替わる（公式アクションも例外にしない）。更新は `.github/dependabot.yml`（github-actions・weekly）が SHA とバージョンコメントを両方書き換える PR として持ってくるので、手で追わない。NuGet は Directory.Packages.props の中央管理＋ロックファイルで別管理のため Dependabot の監視対象に入れていない
- **公開する NuGet パッケージの一覧は `scripts/pack-packages.ps1` の 1 か所だけに置く**（ci.yml・publish.yml はこのスクリプトを呼ぶだけで一覧を写さない。スクリプトは pack を 1 本ずつ終了コードで検査し、続けて `verify-packages.ps1` を一覧の本数で呼ぶ。LicenseDocumentParityTests もこの一覧を公開パッケージの正本として読む）
  - **ci.yml の paths-ignore にテストが読むファイル（docs/・ルート直下の *.md・LICENSE・各フォルダの CLAUDE.md）を入れない**（文書だけの変更でガードが走らなくなる）
  - **publish.yml の push は `--skip-duplicate` を残し**（途中で失敗した公開のやり直しのため）、その前の `scripts/check-unpublished-version.ps1` が、全パッケージがその版で公開済みのときだけ止める（`VersionPrefix` の上げ忘れ。一部だけ公開済みはやり直しとして続行・照会の失敗は止める・dry_run では実行しない）
  - 固定は `WorkflowGuardTests`（一覧の写し・pack の失敗の伝達・本数の追従・paths-ignore・PR だけの取り消し・サンプルの再ビルド・リリースのタグの `--target`・既存リリースの照会の失敗・公開済みの版の確認の位置と判定）
