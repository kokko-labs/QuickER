# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## この文書の構成

- このファイル（ルート）は、要求のたびに読まれる索引。概要・コマンド・アーキテクチャ・固定フィクスチャ・設計判断と不変条件の索引・規約・ワークフローを持つ
- 詳細は領域のフォルダの `CLAUDE.md` にある。Claude Code はそのフォルダのファイルを読んだときに自動で読み込む。索引の各行の「→」の先が詳細の場所
- 大きいフォルダの `CLAUDE.md` は、このファイルと同じ形の索引（「設計判断と不変条件の索引」の見出しを持つ）で、本文は同じフォルダの詳細のファイル `CLAUDE.話題.md` にある。詳細のファイルは自動では読まれないので、触る前に索引の「読む順」か行の「→」から開く。分けたフォルダの索引の行はフォルダの側に置き、ルートにはその領域の入口の行（見出しを付けずにフォルダの `CLAUDE.md` を指す行）だけを置く
- Codex・Copilot などサブフォルダの CLAUDE.md を自動で読まないエージェントは、触る領域のフォルダの CLAUDE.md を先に読む（`tests/` では `tests/CLAUDE.md` も）
- 一覧の照合：依存図・プロジェクトの網羅・テストのフォルダ一覧・固定フィクスチャの一覧はこのファイルを `ClaudeMdParityTests` が、全 CLAUDE.md と詳細のファイルが名指すテスト名と CLAUDE.md のパス・見出しは `ClaudeMdReferenceTests` が照合する（書式の契約は `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」）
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
- **名前を受け付けない理由（空・`dbo.` のような片側が空・置けない文字）の判定は `NameRefusals` だけが持ち、名前の欄・検索の置換・両ホストの追加と改名が通す**：写すと、画面で断る名前をツールが図へ入れるか、内蔵チャットが断られた改名を「更新した」と答える。→ `src/QuickER.Model/CLAUDE.md`「名前を受け付けない理由（NameRefusals）」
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
- **DB が制約名の大文字小文字を区別するかは方言名で引く `ConstraintNameCasing` だけが持ち、制約名が重なるかの判定（同期の計画・DDL の入口）だけが読む**：図の名前の同一性（`SchemaNames`）で比べると、PostgreSQL・Oracle が受ける制約の追加を同期が外し、通る図を DDL が断る。→ `src/QuickER.Dialects/CLAUDE.md`「制約名の大文字小文字（ConstraintNameCasing）」

### 図ファイル
- **Version 1 のまま足すフィールドは、読み手が欠落を無害に扱える形に限り、無害でなければ Version を上げる**：古い版で保存すると新しいフィールドが消える。ガードなし（設計判断）。→ `src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」
- **Id 重複・必須の値の欠落・図に無い表や列を指す参照の検査は `JsonStorageService.TryLoad` の 1 箇所で拒否だけを行い、修復しない。主キーの順序の古い Id・クエリの参照・レイアウトの余分なキーは断らない**：呼び出し側に散らすと起動時の復元が検証の外に残り、最悪経路でクラッシュする。キーの欠落を既定値（`NewTable`・`int`・新しい Guid）で埋めると上書き保存で元の内容が失われ、切れた参照は GUI がリレーション・列ペアを黙って読み飛ばして保存で消える。断らない参照は普通の操作・公開版の図で生じる。→ `src/QuickER.Document/CLAUDE.md`「図ファイルの読込検査」

### 取込

- **Oracle の取込・接続テスト・同期の実行器の接続（`OracleConnectionStringFactory.Build`）は ODP.NET の文のキャッシュを使わない（`Self Tuning=false`）**：既定のキャッシュは違う文を流したプールのセッションに上限の約 12 手前までカーソルを溜め、同期を重ねると DDL の途中で ORA-01000 になって、暗黙のコミットで途中まで適用されたまま残る。→ `src/QuickER.Provider.Oracle/CLAUDE.md`「文のキャッシュを使わない」
- **方言ごとの取込の事実（PG の `pg_attribute`・Oracle の ENABLED の制約と除外する表・SQLite の PRAGMA と主キーの補正・SQL Server のテンポラル表・MySQL の範囲外の外部キー）**：外すと列ゼロ・DB に無い保証・取込全体の失敗・誤結合が起きる。→ `src/QuickER.Provider.PostgreSql/CLAUDE.md`「取込」ほか各方言の「取込」

### 型表記

- **方言の型の上限と取込の表記**：上限の値・正規化の規則は方言の宣言。→ 各方言の CLAUDE.md「型表記」
- **方言の型の別名（と `float(p)` の精度の境目）は、正規化・型カタログ・型マッパー・照合順序の判定が方言ごとの `*TypeNotation` の 1 か所から引く**：写すと 1 か所だけが知らず、同期しても消えない差分・生成の型の違い・列の変更で消える照合順序が出る。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「型表記の比較は取込の表記へ寄せる」

### 差分と同期

- **DB の取込・型表記・DDL の生成・差分と同期の計画の、方言をまたぐ規則は Provider の索引にある。`src/QuickER.Provider`・各方言の `src/QuickER.Provider.*`・`src/QuickER.Db.UI`・`src/QuickER.CodeReverse.CSharp`（取込と名前の規則を通すのに `CLAUDE.md` を持たない）・DDL を書く CLI と MCP を触るときに、索引の「読む順」から入る**：Provider の外のフォルダを読んでも索引は自動で読まれず、判定の写しや、暗黙コミットの方言で制約が消えたまま残る計画ができる。→ `src/QuickER.Provider/CLAUDE.md`
- **MySQL の同期スクリプトは、列の定義を書き直すとき、カタログが化かして返す既定値を列から読み直し、式を元の文字へ戻す。戻せない定義（絵文字の選択肢・UTF-8 で読めない式）を書き直す変更は、計画が外して名指しする**：カタログのまま書くと、説明や列順を変えただけで選択肢・既定値・生成列の式が別の値に変わる。→ `src/QuickER.Provider.MySql/CLAUDE.md`「カタログが正しく返さない定義」
- **MySQL で外部キーと主キーを外す文は、索引を外すと支えを失う外部キー・`AUTO_INCREMENT` があるかを DB の索引で確かめ、子の表だけが修飾された外部キーは親に接続先の DB の名前を付ける**：決め打つと付け直しが断られて外部キーが消えたまま残り、付けないと別の DB の同じ名前の表を黙って参照する。→ `src/QuickER.Provider.MySql/CLAUDE.md`「外部キーと索引」
- **Oracle の列の変更は、NULL の可否だけが変わるときは型を書かない**：書くと LOB の列が同じ型でも断られ、暗黙のコミットで途中まで適用されたまま残る。→ `src/QuickER.Provider.Oracle/CLAUDE.md`「同期スクリプト」
- **SQLite の取込・再構築の同期・同期実行器・ファイルを開く接続の規則は、SQLite の索引にある**：DB の定義の原文を流す所・再構築・SQLite のファイルを開く所を、索引を読まずに直すと、取込・同期だけで利用者の DB の外を書き換える・行やビューやトリガーを黙って壊す・閉じた後も掴んだファイルを利用者が移動や削除できない。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`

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
- **基底のメンバーと同じ名前になる列・ナビゲーションは、断らず名前も変えずに `new` か `#pragma` を付けて宣言し、基底のメンバーは基底の型を通して読み、反射は名前だけで引かず、EF Core の `Ignore` は表ごとに決める（`RowState` だけは生成時エラー）**：派生の型で読むと列 `is_added` の値で行の状態を判定して保存が黙って違う結果になり、名前だけで引くと実行時に `AmbiguousMatchException`、`Ignore` を全部の表へ出すとその列が保存されない。→ `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md`「基底のメンバーと同じ名前の宣言」
- **同期を生成するとき、表の記述子のプロパティ名（リポジトリ名）が `GeneratedSyncTables` の固定のメンバー（`All`）か object から継ぐメンバーと同じになる表は生成時エラーで名指しする**：診断 0 のまま、表 `all`・`alls` は CS0102 でコンパイルできず、`to_string` などは CS0108 の警告を出す。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の記述子の一覧のメンバー名」
- **ナビゲーション名は重なるときだけ役割名へ付け直し（自己参照の親参照はいつも外部キーの列の役割名で、重なるときだけ表の単数形を足す）、同じ列ペアの外部キー重複は生成前に止める**：付け直す範囲を広げると、利用者のコードが使っている名前が変わる。→ 同上「ナビゲーション名と外部キーの重複」
- **参照チェック（`CheckReferencesAsync`）が数える外部キーは `ReferenceCheckForeignKeys.Resolve` の 1 か所で決め、4 実装先で同じ答えを出せない外部キー（子の主キーが 1 列でない・列の C# の型が違う）は外して警告で名指しし、親の値に NULL を含む外部キーは照会しない**：写すと記述子と警告が数える集合と食い違い、NULL の子を数えると実装先ごとに答えが割れる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「参照チェックが数える外部キー」
- **グラフ保存が辿る子かは `NavigationInfo.IsGraphSaveChild` の 1 か所だけが決め（属性の `Cascade`・EditModel・`IncludeGraph()` の閉包・OpenAPI の子が読む）、型付き `ParentModel` が数える親はその親の側の `IsGraphSaveParent` で決め、論理の制約は属性の `IsLogical = true` で書き、C# リバースは両方の印をリテラルだけから読み戻す**：写すと EditModel が保存しない子を編集できるように見せるか、`IncludeGraph()` が保存しない子を読み、印のある親を数えると所有する親とマスタ参照を持つ子に型付き版が出ず、リバースが印を落とすと取り込み直すたびに印が消える。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「グラフ保存が辿る子と論理の制約の印」
- **文字列リテラルへ書く規則の正本は `GeneratedLiteralText`、XmlDoc の名前は専用の `*XmlDoc` フィールドで XML エスケープする**：リテラル・XmlDoc 経由でコード注入や行またぎが起きる。→ 同上「名前・型文字列の信頼境界（C# 生成側）」
- **同期の支援の生成が同期する表は `IsSyncEligibleTable` の 1 つで決め（主キーが 1 列・スキーマ修飾でない・図の同期の対象にしない印が無い）、印の表は記述子もトリガーも持たないが参照元には数え、同期する表が DB の外部キーで印の表を参照すれば Warning で名指しする**：判定を写すと記述子の無い表を数えて検査が通り、同期の無い生成物ができる。参照元に数えないと、洗い替えが範囲の外の行を巻き添えで消す。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`「同期の対象の判定」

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
- **「null・空なら外す」を型で使えるかの判定は `QueryDefinitionRules.IsEmptyOmissionUnusable` だけで、生成は警告でそのクエリだけ飛ばし、クエリ定義ダイアログと `set_query` は知らせて保存する**：写すと、保存のときに知らせず生成で初めて飛ぶ形ができる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「省略できるパラメータ」
- **null を許す印（`QueryParameter.AllowNull`）は生 SQL・手動実装のスカラーのパラメータにだけ置け（判定は `QueryDefinitionRules` の 1 か所）、引数とリモートの要求の形は省略できるパラメータと同じ判定（`acceptsNull`）で作る**：簡易 DSL では `OmitWhen` と役目が重なり、リストは生 SQL が null を判定できず、形を写すとサーバーが省いたプロパティを 400 で断る。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「null を許すパラメータ（生 SQL・手動実装）」

### 生成ダイアログ

- **生成ダイアログで画面に出ていないオプションは設定にも結果にも持ち越さない（画面の値は保持）。それに従う欄（サーバー層フォルダ）も同じ判定で隠す**：無制限バイナリ除外が静かに効き続け、リモート・同期が生成時エラーで止まる。隠れた値を読む欄は画面に残る。→ `src/QuickER.CodeGen.UI/CLAUDE.md`「画面に出ていないオプション」
- **設定の全キーは生成オプションとダイアログの往復で値を落とさない**：キーを足して配線を 1 か所忘れる。→ 同上「設定の全キーの往復」
- **クエリ定義ダイアログのパラメータの参照元列の選択肢は、列ごとに同じインスタンスを使い続けて表示名の書き換えと Move だけで並べ直し、表を切り替えても図にある借り先を消さない**：作り直すと選択中の借りた列が ItemsSource から外れ、ComboBox が null を書き戻して表を切り替えただけで借りた型が消える。→ `src/QuickER.CodeGen.UI/CLAUDE.md`「クエリ定義ダイアログのパラメータの参照元列」
- **クエリ定義ダイアログは欄をそのクエリの形で使えるときだけ表示し、使えない形では書き出さない（画面の値は保持）。表示・書き出し・プレビュー・生 SQL の検証は同じ表示の印を読む**：隠れた値が残ると保存の前の検証が断り、見えない欄のせいで確定できない（並び順を付けたリストを手動実装の件数に変えると止まる）。→ 同上「クエリ定義ダイアログの欄の表示と書き出し」
- **クエリ定義ダイアログの型の判定とプレビューの C# の型は、生成と同じ経路（`QueryDialogTypes`）から引き、使えない型は表示中の欄でだけ知らせて確定は止めない**：別の対応表を持つとプレビューが生成した宣言と食い違い、止めると方言を切り替えた図で全部のクエリを直し終えるまで何も保存できない。→ 同上「クエリ定義ダイアログの型の判定とプレビュー」
- **クエリ定義ダイアログの型の候補の欄は手で入れた綴りを変えず（補完・閉じている間のホイール・古い選択の残りを止める）、右ペインの行の上へ・下へは `Move` 1 回で動かし、可否を一覧の変更で知らせる**：ComboBox の既定のままだと、画面を送っただけで型が隣の候補へ変わり、打ち替えた後に同じ候補を選び直しても値にならない。可否を知らせないと、行を足した後も前の最後の行の ↓ が押せない。→ 同上「クエリ定義ダイアログの型の候補の欄」「クエリ定義ダイアログの右ペインの行の上へ・下へ」
- **クエリ定義ダイアログの一覧の並べ替え（表の名前の順）は表示だけで、OK で書き戻す並びは `Queries` の並び。「追加」のクエリは表を選ぶまで `Queries` に入れず、選択の復元はそれを選び直さない**：書き戻すと OK のたびに生成のメソッドの並びが黙って変わり、入れると表の無いクエリで OK が止まり、復元が選び直すと追加の直後に作成中のクエリが捨てられる。→ 同上「クエリ定義ダイアログの一覧の並びと作成中のクエリ」

### 生成コードのランタイム（共通）

- **生成コードの実行時の共通の契約（保存と競合・グラフ保存・EditModel・式の翻訳・無制限バイナリ列・値オブジェクト・拡張シム層・公開 API 面）は Runtime の索引にある。`src/QuickER.Runtime*`・生成テンプレート `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime`・生成器の `src/QuickER.CodeGen.CSharp`・生成フィクスチャ・ランタイムのテストを触るときに、索引の「読む順」から入る**：Runtime の外のフォルダを読んでも索引は自動で読まれず、1 つの実装先だけを直して実装先ごとに挙動が割れる。→ `src/QuickER.Runtime/CLAUDE.md`
- **ランタイムの正本は Scriban テンプレートで、`src/QuickER.Runtime*/Runtime*.g.cs` は再生成物（手編集禁止）**：手で直すと再生成で消える。ランタイム 7 パッケージの CLAUDE.md の一覧もここ。→ `src/QuickER.Runtime/CLAUDE.md`「ランタイムの CLAUDE.md 一覧」

### SQL Server

- **SqlParameter は `[SqlColumnType]` 由来の明示型にし（文字列 Size は固定にしない）、WHERE の値は列の型に入るときだけ列の型で束縛する（`QueryValueFits`）**：サイレントなデータ破損。入らない値を列の型で束縛すると、整数・decimal・money・date・datetime・smalldatetime・varchar の列で、切り捨て・丸め・`?` で誤った行を返すか例外になる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」
- **SQL Server の保存とキーの WHERE は、Unicode でない列（varchar・char・text）へ ASCII の外の文字を含む値を送るときだけ `nvarchar` で束縛する**：列の型のままだと SqlClient がデータベースの既定のコードページで書き、照合順序の違う列が持てる文字まで `??` で保存されてキーも引けない。いつも `nvarchar` にすると `SQL_` の照合順序の索引が scan になる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」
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
- **SQLite のエンティティの列と主キーは、負の `long` を同じビットの `ulong` へ戻し、`decimal` をドライバの `GetDecimal` で読む。射影と単一値は戻さず断り、15 桁の丸めのまま**：戻さないと書けた行が読めず、口ごとに読み方が違うと同じ列が 15 桁と 17 桁に割れて、読んだ行の保存で値が変わる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「列の値の読み戻し（ulong と decimal）」
- **日付部品は `datetime(date(col))`、`DateTimeOffset` は格納文字列の位置から取り出す**：strftime が UTC へ換算する。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」
- **C# が浮動小数点へ変換して比べる整数の列は `CAST(col AS REAL)` で比べ（`AsFloatingColumn`）、整数の値は値の側の変換を書いたとおりに評価して double で束縛する（`EvaluateValue`）**：SQLite は INTEGER と REAL を丸めずに比べるので、2^53 を超える整数の行・値が C# と違う答えになる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」
- **C# が decimal へ広げて比べる整数の列と比べる decimal の値は、列の元の整数の型の範囲の中の整数なら long で束縛し、範囲の外と小数は SQL へ渡す前に C# の答えへ畳む（`IntegralDecimalComparison`）**：Microsoft.Data.Sqlite は decimal を TEXT で束縛し、SQLite は小数部つき・範囲の外の綴りを REAL として丸めずに比べるので、外すと long の下限の 1 つ下との `!=` が long の下限の行を落とし、2^53 を超える整数の間の値が隣の行に当たる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」
- **ドライバの型を名指しする接続ファクトリの包み（`ObservedSqlConnectionFactory`）は SQLite の固定の側に置き、同期の固定のエンジンは ADO のドライバに依存しない**：同期の側へ置くとパッケージ参照の形の生成コードが ADO のドライバを直接参照する。出す条件は `sync_support || runtime_package_export`。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリを包む型（ObservedSqlConnectionFactory）」
- **同期のエンジンがローカルの行を読み書きする口は Core の契約 `ILocalRowStore` で、SQLite の実装 `SqliteLocalRowStore` は `EntitySaveMetadata` の SQL と束縛をそのまま使う。エンジン用の接続は、接続ファクトリが返した開く前の接続を `Pooling=False` に書き換えて作る**：ファクトリの外で作ると `busy_timeout`・開くたびの確認が掛からず、プールすると閉じた後もファイルを掴む。一意な値の重なりは SQLite の拡張のエラーコード（主キー 1555・一意制約 2067）でしか見分けられない。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「ローカルの行を読み書きする口（SqliteLocalRowStore）」

### インメモリ

- **インメモリの直接 CRUD は引数の `RowState` を触らない**：触ると Added のまま Insert した後の `SaveAsync` が「変更なし」になり、実 DB なら失敗するケースが通る。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「直接 CRUD は RowState を触らない」
- **ストアは主キーを `InMemoryKeyComparer` で比べ、キーで引く集合には必ずこの比較器を渡す**：`byte[]` の主キーが参照比較になり、読み戻したキーで自分の行を見つけられない。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「ストアのキー比較」
- **保存単位は `InMemorySaveStaging` の copy-on-write で all-or-nothing。検証の判定順は重複キー→存否→版**：失敗した保存がストアを書かず、無くなった行に版比較をしない。取り込み時に行が無かった削除は検証も適用もしない（一意制約の検査と適用は同じ判定 `RemovesStoredRow` を通す）。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「保存単位のステージング」
- **ストアは列だけを写し取る（`CopyColumns` / `CopyRow`）。配列と内包 `byte[]` の VO は複製して共有しない**：グラフごとの複製は超線形で、ナビを落とさないと再保存が子を二重 INSERT する。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「列コピーと読み取り」
- **一意制約の検査は索引を引く**：行ごとの全件比較は行数の 2 乗で遅くなる。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「一意制約の索引」
- **インメモリは述語・並び替えがナビゲーションを辿ると `NotSupportedException` で断る**：ストアのナビは常に空で、結果が黙って 0 件 / 全件になる。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「ナビゲーションを断る」
- **インメモリのストアは論理の一意制約（`[UniqueConstraint(IsLogical = true)]`）で書き込みを断らない（重複の事前チェックは数える）**：断ると、DB に無い制約で実 DB の実装先が通す書き込みをインメモリだけが断り、テストの結果が実装先で割れる。→ `src/QuickER.Runtime.InMemory/CLAUDE.md`「論理の一意制約は断らない」

### EF Core

- **EF Core 版の規則（グラフ保存の追跡・自分で書く代替キーと版だけの行・クエリのパラメータの型・式の翻訳）は EF Core の索引にある。`_08_EfCore.scriban` と `src/QuickER.Runtime.EntityFrameworkCore` を触るときに入る**：EF Core の既定に任せる形へ戻すと、子が消える・違う行を返すか消す・トリガーのある表への書き込みが断られる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`

### リモート

- **リモートサービスの構成と配布（クライアント固定部は Core パッケージ、サーバー固定部は `RemoteServerEngine`、per-entity 出力はモード間で不変）**：置き場を崩すとパッケージ参照モードで出力が変わる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「構成と配布」
- **`RemoteAccess` は既定値なしの必須**：全行の読み書き削除面の開放/保護を既定値に決めさせない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「認可」
- **エンドポイントのマップはエンジンのジェネリックメソッドへ集約し、`OnServerError` と 500 の詳細非公開はグループのメタデータで繋ぐ**：アセンブリを跨ぐ partial 契約が使えず、署名を変えるとワイヤ互換が崩れる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「エンドポイントのマップ」「500 の詳細非公開とサーバーエラーのフック」
- **クライアントの失敗分類（JSON でない 200・VO 検証違反・本文を読めなかった理由・バイナリ転送の 2xx 判定）**：プロキシの 200 を成功と読んで別物の HTML を blob に書く。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「クライアントの分類」
- **400 の分類は `ClassifyFailuresAsync` の 1 か所・必須フィールド欠落とページング引数と未定義の `ConcurrencyMode` は 400**：リポジトリ奥の例外が 500＋ログ＋フックに化ける、版チェックが無効化される。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「400 の分類」
- **切断はタイミングに依存せず無応答で扱い、要求のタイムアウトは 504 にする**：混んだ機械で切断が 400 / 500 に化ける、タイムアウトが空の 200 になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「切断とタイムアウト」
- **生成サーバーは DB を使えなかった失敗（DB の例外を含み届かない判定が真・自分のリポジトリの結果不明の包み）だけを 503 で答え、ログ・`OnServerError`・詳細の非公開は 500 と同じにし、クライアントは 503 を答えの来ない失敗として読み取りは届かない・書き込みは結果不明にする。双方向同期は包みを外して内側の失敗を報告する**：DB の例外を含まない網の失敗まで 503 にするとサーバーの不具合が一時的な停止に見え、同期が包みを報告すると届かない判定が偽になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DB を使えない失敗の 503」
- **保存の応答は保存した行の列の値を運び、クライアントは位置で突き合わせて書き戻す（`Saved` / `Unsaved`）。行の状態と消した行は `States`・`Deleted` が運び、版は列の値だけが運び、欄が無い・数が合わない応答は名指しの例外で断る**：Save フックが書いた値と印・採番列・計算列がクライアントへ届かない。列の値が版を運ばないと版がクライアントへ届かず（次の保存が偽の競合）、値の無い応答を断らずに確定すると同じく版が書き戻らない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」
- **リモートの転送（`RemoteJson.Options`）は DateTime を時差も `Z` も付けない往復書式で書き、tick を保って Unspecified で読む（DateTimeOffset には当てない）**：外すと Local の値がクライアントとサーバーの時差の違いだけずれて保存され、暦の両端の Local の値は 400 になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DateTime は Kind を落として運ぶ」
- **リモートの転送（`RemoteJson.Options`）は列挙を宣言どおりの名前だけで書いて読み（序数で一致・数も大小違いもカンマ区切りも断る）、エンティティの計算で出すだけのプロパティ（`IsAdded` など）を運ばない**：数で運ぶと並び順が契約になり、標準の文字列の変換器は `"Unchanged, Updated"` を `Removed` と読んで打ち間違いが削除になる。計算プロパティは説明書に載ると書けるように見える。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「列挙は宣言どおりの名前だけで運び、計算プロパティは運ばない」
- **生成サーバーの OpenAPI の説明書は、変換（`AddGeneratedRemoteOpenApi`）を足すと通信の形（CLR 名・値オブジェクトの中身・列挙の名前・結果の型）と一致し、同期と生存確認の路を載せない。操作は `WithName` でなく `RemoteOperationMetadata` で名指す。同じ変換が Microsoft.OpenApi 2.x（net10.0）と 3.x（net11.0）の両方でコンパイルできる**：ずれると説明書から作ったクライアントの要求が通らないか応答を読めず、エンドポイント名は同じ名前がアプリにあると全要求が 500 になる。変換なしの説明書のスキーマは通信と合わない。片方の版の型名を書くと、もう片方の版のサーバーがコンパイルできない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「OpenAPI の説明書」
- **除外した無制限バイナリ列は JSON の通信で値として運ばない（`EnterRemoteRequest` の印・`StripExcludedFromResult`・EF Core の `KeepStoredUnboundedBinaries`）**：全列を書く EF Core のサーバーが保存済みの blob を NULL や空で上書きする。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「除外した無制限バイナリ列を値として運ばない」
- **バイナリ転送エンドポイント（404 の marker・411 / 413・`allowUnboundedUploads` のオプトイン）と、アップロードの要求は HttpClient の版の設定を写す**：設定ミスが「データなし」に化ける、413 がリセットで捨てられる、長さ違反の blob が保存される、HTTP/2 に設定しても blob のアップロードだけが HTTP/1.1 で出る。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「バイナリ転送エンドポイント」「クライアントのアップロード」
- **リモートの DI 登録は非 keyed・keyed × ベースアドレス版・HttpClient ファクトリ版の 4 本**：keyed 版が無いとサーバー＝HTTP・ローカル＝SQLite の構成を組めない。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DI 登録」
- **一緒に取るナビゲーションを持つ名前付きクエリの応答だけが `RemoteJson.WithParentReferences` で読んだ親参照を運び、null の親参照は書かない。汎用の口と保存の要求は運ばず、説明書は操作の行のコンポーネントで親参照を説明し、除外列の取り除きは読んだ親も歩く**：null を書くと子の行で「読んでいない」と「親が無い」が区別できず説明書のスキーマと食い違い、親を歩かないと EF Core のサーバーが Include のクエリでだけ blob を運ぶ。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「Include の応答は読んだ親だけを運ぶ」
- **1 行だけを扱う 4 つの口（Insert・Update・CheckUniqueness・CheckReferences）の要求はナビゲーションを運ばず、グラフ保存だけが子を運ぶ（`RemoteJson.RowOnly`）**：子の一覧を載せると、自分自身を子に持つ自己参照の行が一覧の要素に `null` を書き、説明書のスキーマに合わない要求になる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「1 行だけの要求は列だけを運ぶ」

### 双方向同期

- **双方向同期の規則（生成の条件・ローカルの変更の記録・送信・適用・洗い替え・塊ごとの確定・実行の接続）は Sync の索引にある。`_10_Sync.scriban`・`src/QuickER.Runtime.Sync`・ローカルの行を読み書きする `src/QuickER.Runtime.Sqlite` の口を触るときに入る**：未送信の印・基準の版・再開点の決まりを読まずに直すと、利用者の変更が知らされずに消える・行が二度と降りない・偽の競合が出る。→ `src/QuickER.Runtime.Sync/CLAUDE.md`

### GUI（アプリ）

- **完了通知は「外部とのやり取り＝モーダル／図ファイル自身の読み書き＝ステータスバー」で使い分け、失敗は常にモーダル**：提示先が割れる／MessageBox がスクロールせずボタンが画面外へ出る。→ `src/QuickER.Gui/CLAUDE.md`「完了通知の提示先」
- **更新フィードの環境変数による差し替えは `#if DEBUG` 限定、更新の適用は通常の終了経路の後（`PostExitActions`）だけ**：配布ビルドで任意フィードが更新の受け口になり、Closing を飛ばすと自動保存が走らない。→ `src/QuickER.Gui/CLAUDE.md`「配布と自動更新」
- **再起動の要求と起動処理を分け、再起動の直前に単一インスタンスの座を手放す**：適用が失敗すると QuickER が閉じたまま戻らず、座を持ったままだと新しいインスタンスが黙って終わる。→ `src/QuickER.Gui/CLAUDE.md`「再起動と単一インスタンス」
- **アプリ終了の連鎖は段ごとに `ShutdownSteps.Run` を通し、終了条件は `ShutdownMode` ＋ `MainWindow` の明示で紐づける**：前段の失敗で子プロセスが孤児になり、Hide されたウィンドウだけが残る。クラッシュ経路も同じ後始末を通す。→ `src/QuickER.Gui/CLAUDE.md`「終了の連鎖」
- **モーダルは必ず `DialogOwner.Resolve()` のオーナー付きで出し（`Application.MainWindow` を親にしない）、実行中フラグを落としてから出す**：モードレスの機能ウィンドウの背面へ回り込んで画面が固まって見える。`PasswordBoxBehavior` の DP 既定値は null 必須。→ `src/QuickER.Gui.Common/CLAUDE.md`「モーダルはオーナー付き」「PasswordBoxBehavior の DP 既定値」
- **自動整列（格子・階層・力学・追記）は図の形に依らず、決定的で表を重ねず、追記は既存を動かさず、階層は循環と自己参照を除いて親を子より上の段に置く**：同じ図の配置が開くたびに変わる・表が重なる・追記で既存が崩れる・親子の上下が線ごとに食い違う。→ `src/QuickER.Gui/Services/CLAUDE.md`「自動整列の共通の性質」

### GUI（ViewModel）

- **保存・読込直後の最終既知ハッシュは書き出した／読み取った内容そのものから採る（ディスクを読み直さない）**：隙間に書いた外部内容を自分の内容と誤認し、次の Ctrl+S が照合を素通りする。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「最終既知ハッシュ」
- **上書き保存は書き込み前にディスクの現状を見て確認する**：外部の内容や将来版のデータを黙って消す。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「上書き保存の確認」
- **自動保存の文書メタは図の内容のハッシュを持ち、起動時に照合する**：落ちた後に別の図が前のファイルのパスつきで復元され、確認なしに上書きする。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「自動保存の文書メタ」
- **外部変更の内容変更の通知は照合を読み始めた順に届け、後から読み始めた照合が決着した後に届く古い照合の通知と、削除・リネームより前に読み始めた照合の通知は捨てる（判定と発火は `DocumentFileWatcher` の専用のロックの中で 1 つ）**：捨てないと古い内容の通知が最終の内容か削除の通知の後に届き、余分な再読込か古い内容についての確認が出る。読めなかった照合を決着に数えると、ほかのプロセスが共有なしで開いている間の外部変更が通知されない。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「文書と外部変更検知」
- **文書の外部変更検知（クリーンは自動再読込・ダーティは確認）と、処理前のドラッグの打ち切り（開始時点へ復元）**：コミットすると自動再読込が確認ダイアログへ化け、素のリセットは履歴に無い変更を残す。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「文書と外部変更検知」「外部変更の処理とドラッグの打ち切り」
- **読み込んだ図（開く・再読込・外部変更の自動再読込・起動時の復元）は、配置を持つ表を保存した位置と幅のまま戻し、配置の欠けた表だけを既存を動かさずに追記する（配置が無い・空なら全体を自動整列）**：崩すと、外部で書いた図を開くたびに位置が変わるか、欠けた表が原点に重なる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「文書と外部変更検知」
- **確認ダイアログの前に図から作った結果は、確認の後で `DiagramRevision` を比べ、変わっていれば当てずに取りやめる**：自動再読込やチャットの編集を古い結果で上書きして捨てる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「確認の間に変わった図」
- **図の一括置換は `ClearDiagramCollections` を通して解除は Clear の後、`RunBulkDiagramUpdate` で再取得を最外側の終了時 1 回にする**：追跡が漏れて幽霊コマンドが積まれ、所要時間が要素数の積で伸びる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「図の一括置換」
- **選択・検索結果・作成中リレーションの始点は図から外れた時点で解き、リレーションの作成モードは図を置き換えたら始点の有無に依らず解く**：追跡の外れた要素を編集して履歴に残らず、古い検索結果から削除すると同じ Id の別の表のクエリまで消え、残ったモードは新しい図のクリックでリレーションを作る。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「選択・検索結果・作成中リレーションの解除」
- **検索からの名前の置換は、置けない名前を理由つきで断り、一括は履歴 1 件・改名の通知 1 回で当て、書き換えない制約名と生 SQL に残った古い名前と、条件に残っていたもう無い列の名前への改名を知らせる（断らない）。新しい名前の計算は `NameReplacement`、理由は `NameRefusals` だけが持つ**：1 件ずつ通知すると連鎖の改名（`a1 → a2`・`a2 → a3`）で名前付きクエリの条件が別の列を指し、計算を写すと 1 件ずつと一括で置ける名前が割れる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「名前の置換」
- **図の ViewModel の読み書きプロパティは「Undo で追跡する」か「履歴の外」のどちらかに宣言し、連動変更は 1 履歴に畳み、削除は `IndexedRemoval`**：表に無い新プロパティが履歴に残らず、連動変更が別履歴になる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「Undo の追跡宣言」
- **選択候補コレクションは `CandidateListSync.SyncTo`（Move）で同期し、選択中の項目を ItemsSource から外さない／当て直しは「候補へ足す → 選択 → 絞る」の順**：ComboBox が null を書き戻して正本を変え、Undo/Redo 中にアプリが落ちる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「選択候補コレクションの同期」
- **受け付けない名前（識別子の上限・表せない文字）は DDL の入口と同じ判定で、GUI の確定・ツール応答・方言切替の確認に知らせる**：判定の写しが食い違う。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「名前の上限の通知と方言切替の確認」
- **一意制約カード（行リストの構成列編集・UQ マーク・列削除でカスケード・名前の欄は図の制約名との重複を断る）**：重複選択や制約の変質、DDL の制約名の重複を防ぐ。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「一意制約の GUI」
- **カードのキー標識の論理の装い（破線の下線）は見えている標識の制約の状態だけで決め（`ColumnKeyMarkPalette.IsLogical`）、列の派生の状態 2 つは VM の論理の印の通知と列のルールの終わりで求め直す**：変更追跡で拾うとツール・Undo の書き込みを取りこぼし、下線が図の制約と食い違う。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「一意制約の GUI」
- **主キーの順序の GUI（`EntityViewModel` の保持とミラー、`SetPrimaryKeyCommand` で 1 履歴）**：取込→保存で順序が消え、ロックを迂回する。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「主キーの順序の GUI」
- **リレーションの GUI（ペア行エディタ・親 PK 全列の自動ペア化・列削除で全ペアクリア・追加中の行の消えた列の選択を外す）**：自動ペア化が単独の `id` を誤爆する。消えた列を選んだままの行から組むと、保存した図を開けなくなる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「リレーションの GUI」
- **同じ親子の 2 本目のリレーションは作れ、列ペアの編集は同じ親子のほかのリレーションと同じ列ペアの集合になるときだけ断る（判定はツールと同じ `Relationship.FindSameForeignKey` の 1 か所・断ったら行の選択を正本へ戻す）**：判定を写すとツールと GUI で通る形が割れ、当てると DDL に同じ外部キーが 2 本出て DB に断られ、選択を戻さないと行の通知の後段が重複を正本へ書く。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「リレーションの GUI」
- **同じ 2 表の間の線は番号ごとに平行にずらし（自己参照は同心のループ・本数 1 の座標は変えない）、番号は図の並びから、リレーションの増減の後と一括更新の終わりの 2 か所だけで振り直す**：振り直しを外すと作成・削除・Undo の後に線が重なったまま残り、後ろの線を画面で選べない。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「同じ 2 表の間の線」

### GUI（ビヘイビア・ビュー）

- **キャンバスの進行中操作の静的状態は `[ThreadStatic]`、`CanvasViewportBehavior` は後始末も対（ウィンドウへの 5 購読を外し、`Loaded` で戻す）**：並列テストが状態を奪い合い散発失敗になり、ウィンドウの入力を拾い続ける。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「進行中操作の静的状態は [ThreadStatic]」「CanvasViewportBehavior の後始末」
- **キャンバスのビヘイビアはマウスのボタン・位置・修飾キーとドラッグ＆ドロップの開始を `BehaviorInput` から読み、視覚ツリーの祖先は `VisualAncestors` で辿る**：迂回すると入力の列のエンジンが見る値と製品が読む値が食い違い、エンジンが緑のまま製品だけ壊れる。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「入力の読み口（BehaviorInput）と祖先の辿り方（VisualAncestors）」
- **Space のパンは、キーボードで移ったボタン類の Space を横取りしない（`MostRecentInputDevice` を使わない）。ただしパンの実行中は除く**：Tab で移ったボタンが押せなくなる。パンの実行中の Space やリピートの判定し直しをボタンへ回すと、ボタンがキャプチャを奪ってパンが切れ、解放でボタンが押される。リピートを判定し直すと、パンの途中でフォーカスが移ったボタンが押される。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「Space のパンは、キーボードで移ったボタン類の Space を横取りしない」
- **押下の間の手：パン待機の間はカードを動かさずラバーバンドを始めない、キャンバスの外で離したラバーバンドの保留をウィンドウの監視で捨てる、列一覧の行ヘッダーのクリックの後にドラッグ元を残さない**：パンの見回しでカードが動く・外から持ち込んだドラッグで範囲選択や並べ替えが始まる。→ `src/QuickER.Gui/Behaviors/CLAUDE.md`「押下の間の手（パン待機・押下の外での解放・列一覧の行ヘッダー）」
- **全画面表示は通常サイズを経由して最大化し、通常サイズへ戻されたら枠を戻す（最小化では解かない）**：タスクバーが前面に残る／掴めないウィンドウが残る。→ `src/QuickER.Gui/Views/CLAUDE.md`「全画面表示」
- **パネルを畳むときは中の論理フォーカスをパネルの外へ出す**：`LostFocus` が発火せず入力途中の値が黙って消える。→ `src/QuickER.Gui/Views/CLAUDE.md`「パネルを畳むときは、その中に論理フォーカスを残さない」
- **左右のパネルの幅は、列を畳む束縛が当たる前に戻し、畳んだ幅は保存せず、窓に合わせて縮めない**：後から書くと、保存した幅が既定の幅で上書きされ、畳んだ起動でも列が開いて空の帯が残る。縮めた幅を保存すると広い画面で選んだ幅を失う。→ `src/QuickER.Gui/Views/CLAUDE.md`「左右のパネルの幅」
- **左のパネルの一覧の選択は ViewModel へ束縛せず、利用者が行を選んだときだけ図へ渡す。行を選んでも作成中のリレーションの始点・終点にせず、一覧の上の Delete は止める**：束縛すると絞り込みで行が消えたときに図の選択が外れ、図のクリックと同じ道を通すと行を選んだだけでリレーションができ、Delete を通すと選んだテーブルが図から消える。→ `src/QuickER.Gui/Views/CLAUDE.md`「一覧の選択は ViewModel へ束縛しない」
- **左のパネルの一覧の作り直しは `RefreshDiagramList` の 1 か所で行い、見えていない一覧は計算しない**：入口ごとに作り直すと古い一覧が残り、見えていない一覧まで計算すると、一覧を開いていない編集まで図の大きさに応じて遅くなる。→ `src/QuickER.Gui/Views/CLAUDE.md`「一覧の作り直しは 1 か所で、見えている一覧だけ」
- **DataGrid は行の追加・削除の既定を切り、列一覧の Delete は `RemoveColumnCommand` へ結ぶ**：列の削除が履歴にも未保存にも残らず後始末も通らない。→ `src/QuickER.Gui/Views/CLAUDE.md`「DataGrid の行の追加・削除」

### 取込・エクスポートの形式

- **形式の往復は形式の往復のエンジン（形の行 × 形式の共通の表明・規則の行・マージの行）で確かめ、形式の違いはアダプタの宣言だけが持つ（運ばない面は根拠つき・告知する形式は告知で説明できる面を宣言しない）**：宣言が抜け道になると往復の取りこぼしが黙って緑になる。→ `src/QuickER.Gui/Services/CLAUDE.md`「形式の往復のエンジン」
- **Mermaid / DBML の出力は、表現できない情報を `DetectOmissions`（図の中身から判定）で告知し、形式ごとにセッション 1 回、SQL DDL・定義書・画像は告知しない**：判定が出力とずれる／毎回の通知が形骸化し本当の欠落が埋もれる。→ `src/QuickER.Gui/Services/CLAUDE.md`「出力形式の情報欠落告知（Mermaid / DBML）」
- **往復する形式（DBML・Excel 定義書）は自分の出力が書いた形を取込で断らない（型の無い列は DBML が `""`・Excel が空のセル、同じ列ペアの 2 本は 2 行）**：自分が書いたファイルを読み戻せない。→ `src/QuickER.Gui/Services/CLAUDE.md`「往復する形式は自分の出力を読む（型の無い列・同じ列ペアの 2 本）」
- **一意制約・主キーの順序・複合外部キー・制約名の形式ごとの扱いと、名前の無い関係の既定名は `NameUnnamedForeignKeys` 共有**：形式間で図が食い違う。→ `src/QuickER.Gui/Services/CLAUDE.md`「一意制約・主キーの順序・列ペアの入出力」
- **DBML の取込はテーブルブロック内の行をキーワードだけでブロックと判定しない**：`records` などの列が消え、`note` で取込全体が失敗し自分の出力を読み戻せない。→ `src/QuickER.Gui/Services/CLAUDE.md`「DBML の取込：テーブルブロック内の行をキーワードだけでブロックと判定しない」
- **Excel 定義書の取込は書式のバージョンが今の値のときだけ読み、リレーション一覧の列は `TableDefinitionDocumentLayout` の定数だけで指し、ON DELETE・ON UPDATE・DB の制約・グラフ保存の読めない値は断る**：古い書式を読むと列の位置が違い、ON DELETE の列を関係として読むなど黙って別の意味になり、打ち間違いを既定の値で読むと CASCADE のつもりの外部キーが NO ACTION になる。→ `src/QuickER.Gui/Services/CLAUDE.md`「リレーション一覧の列と書式バージョン（Excel 定義書）」
- **Excel 定義書の取込は、名前が空の行かそれより下の行に値が残る表を、3 種類のシートのどれでも断る（表の終わりとみなさない）**：中身だけを消した行より下のテーブル・リレーション・カラムが黙って消える。→ `src/QuickER.Gui/Services/CLAUDE.md`「Excel 定義書の取込：名前が空の行」
- **Excel 定義書の取込と C# リバースは、主キーの列を `ColumnNullability.AllowsNull` で NOT NULL として読む**：図だけが NULL 許容の主キーを持ち、DDL と生成コードと食い違う。→ `src/QuickER.Gui/Services/CLAUDE.md`「取込は主キーの列を NOT NULL で読む（Excel 定義書・C# リバース）」
- **Mermaid / DBML の識別子・ラベルは `ExportTextSanitizer.Sanitize`、DBML のリテラルは `DbmlLiteral.Escape` / `Unescape` の対**：名前による注入と二重の復元。→ `src/QuickER.Gui/Services/CLAUDE.md`「出力のエスケープ」

### 機能モジュール

- **フィーチャーモジュール方式：Gui は機能の型を知らず、依存は「プラグイン → 契約 ← ホスト」、`FeatureToolbarItem` の BeginsGroup は起動時のみ反映**：機能プロジェクトが Gui に混ざる／実行中に変えても折返しが変わらない。→ `src/QuickER.Extensibility/CLAUDE.md`「フィーチャーモジュール方式」「FeatureToolbarItem」
- **`IErDiagramHost` の能力と、列リネーム時のクエリ条件追従（`QueryConditionRenameFollower`、読めない新名は書き換えない）**：機能側が図を壊す／Undo で条件が戻らない。→ `src/QuickER.Extensibility/CLAUDE.md`「IErDiagramHost」「列リネームのクエリ条件追従」
- **`ReplaceQueries` は、クエリの一覧が変わったときだけ呼ぶ（クエリ定義ダイアログと内蔵チャットの `set_query` は保存の形＝`IErDiagramHost.QueriesSavedForm`、正本は `JsonStorageService.QueriesToJson` の前後で比べ、列リネームの追従は条件を書き換えたときだけ）**：何も変えない OK・同じ定義の `set_query` が図を未保存にし、ファイルを書かない MCP と答えが割れる。比べ方を写すと保存の項目を足したときに 1 か所だけ取り残される。→ `src/QuickER.Extensibility/CLAUDE.md`「クエリの差し替えは変わったときだけ」
- **同梱構成は `IncludeDbToolModules` / `IncludeAiModules` / `IncludeCodeGenModules` で独立に外せる**：外した構成で依存が残る。→ `src/QuickER.Extensibility/CLAUDE.md`「同梱構成」
- **同期のダイアログの「SQL を保存」は実行器と取込を呼ばず、書くスクリプト・警告・破壊的な変更の有無を確認の前に 1 度に決め、同じ警告を確認の画面とファイルの先頭の両方に出す**：確認の後に読み直すと、確かめたものと違うスクリプトや警告の抜けたスクリプトを書く。→ `src/QuickER.Db.UI/CLAUDE.md`「同期スクリプトの保存」
- **同期のダイアログは、利用者が外した変更を閉じるまで外れたままにし、流すスクリプトに残る破壊的な変更を作り直しの有無に依らず確認で知らせる**：差分の取り直しで外した変更が選ばれ直して流れるか、SQLite で消える表・列が知らされない。→ `src/QuickER.Db.UI/CLAUDE.md`「外した変更の引き継ぎ」「破壊的な変更の知らせ」
- **同期のダイアログに出す DB の名前は `IDatabaseProvider.GetDatabaseName` で方言に聞き、Oracle は接続文字列と同じ関数を通す**：画面が欄を選ぶと、確認に出した名前と違う DB へ DDL を流す。→ `src/QuickER.Db.UI/CLAUDE.md`「同期先の名前」
- **接続プロファイルの暗号ファイルは「消すのは JSON の書き込みの前・書くのは後」**：新しい接続先と古いパスワードの組が残り、前の接続先の資格情報を別のサーバーへ送る。→ `src/QuickER.Db.UI/CLAUDE.md`「接続プロファイルの暗号ファイルの順序」
- **接続ダイアログは同期モードで方言を固定して一覧も固定の方言だけにし、接続テスト中は確定できず、ストアの失敗で一覧をディスクの実体どおりに保つ。DB 取込は世代が同じときだけ図を置き換え、同期のダイアログは確認を断ったら実行器を呼ばない**：固定した方言と違う接続先へ DDL を流す・画面に出ていない別方言のプロファイルの名前を変える・読めなかった一覧や開いた後にほかのプロセスが保存した同名から同じ名前のプロファイルを 2 つ作る・壊れたファイルを黙って空で出す・確認の間の変更を古い取込結果で上書きする・取り直せなかった古いスクリプトを流す・取り直せなかった同期を一致したと見せて閉じる。→ `src/QuickER.Db.UI/CLAUDE.md`「ダイアログとコマンドの状態の不変条件」
- **接続プロファイルは（DBMS, 名前）で一意で、ストアの `Upsert`・`Rename` が書き込み用の 1 回の読み取りで同名を断る（判定は `SqlConnectionProfile.HasEntryKey` の 1 か所）**：ダイアログの一覧が古いまま保存すると同じ名前のプロファイルが 2 つでき、名前で上書き先を決める保存がどちらを指すか決まらない。→ `src/QuickER.Db.UI/CLAUDE.md`「接続プロファイルの（DBMS, 名前）の一意」

### MCP

- **MCP ツールの定義の正本は英語の `ErDiagramToolCatalog` 1 つで、GUI の `ErDiagramDynamicTools` と意味論を揃える**：食い違うと同じ呼び出しが GUI と MCP で違う図を作る。検証はどの変更よりも前に置く（GUI は変更をその場で VM へ反映するため）。→ `src/QuickER.Mcp/CLAUDE.md`「ツール定義の正本と両ホストのパリティ」
- **MCP の set_primary_key / set_unique_constraint / add_relationship / set_query の規則**（主キーは全体置換・外れた列の NULL 許容は据え置き・ロックを持たない非対称、制約名の衝突拒否、クエリ定義の検証を生成器と共有）：両ホストで図が割れる。→ `src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」
- **`set_query` は、図の方言で使えない型トークンを警告で名指しして保存する。判定は合成ルートが必須の引数 `IQueryTypeTokenResolver` で渡し、`QuickER.Mcp.Tools` は Provider を参照しない**：断ると GUI で保存できるクエリをエージェントだけが保存できず、引数を省略できる形にすると渡し忘れた面だけ警告が黙って出なくなり、生成が止まって初めて分かる。→ `src/QuickER.Mcp/CLAUDE.md`「set_query」
- **MCP はステートレスで、レイアウトを書かず、stdout を JSON-RPC 専用にする**：`file` の機械注入と「読込→変更→保存」で完結させ、stdout が汚れるとプロトコルが壊れる。→ `src/QuickER.Mcp/CLAUDE.md`「ステートレス設計」「stdio の純度」
- **コード生成ツールの結果は英語固定（`CurrentUICulture` だけ InvariantCulture にして戻す）**：CLI と resx を共有するため、外すと言語が漏れる。→ `src/QuickER.Mcp/CLAUDE.md`「コード生成ツール」
- **ツールの引数の形は実行前に入口（`ToolArgumentShape`）で 1 回だけ検査する**：外すと黙った既定値・型違いの読み捨て・生の例外になり、オブジェクトでない全体は引数を読まないツールが成功で答えて 2 つのホストの答えが割れる。値の読み取り（`TryGetProperty` の out の `ValueKind` を文字列・真偽値と比べる単発の読み取りの写しを含む）と列ペアの比較は正本 1 か所。スキーマの必須の引数は総当たりの手書きの必須の一覧と照合する（崩す元と入口の検査が同じスキーマを読むので、必須を外す退行が両方で緩んで赤にならない）。→ `src/QuickER.Mcp/CLAUDE.md`「ツールの引数の形の検査」
- **ツールの複数行の応答は改行を LF だけで組み、要約・クエリの一覧に埋め込む利用者の文（説明・名前・型・条件）の改行は空白 1 つへ畳む（`ToolResponseText.ToSingleLine`）**：ホストごとに改行が食い違い、説明や手で編集した図の名前の続きが偽の見出し・列の行に読める。→ `src/QuickER.Mcp/CLAUDE.md`「ツールの応答の改行」
- **MCP の呼び出しは `DiagramFileGate` で直列化し、何も変えない呼び出しでは図のファイルを書かず、`create_diagram` は上書きしない**：書くと開いている GUI が再読込・確認を出し、並列の変更系が互いの更新を消す。→ `src/QuickER.Mcp.Tools/CLAUDE.md`「何も変えない呼び出しで書かない」

### AI チャット

- **API キー方式の OpenAI は Responses API（`OpenAiResponsesTurnDriver`）、ローカル LLM は Chat Completions で送る。OpenAI へは `store: false` を明示し、完了した応答の出力の項目を元の順のまま書き換えずに次の要求へ戻し、終わりの合図が来ない応答のツールは実行しない**：`store` を省くと会話が OpenAI に保存され、項目を落とすとモデルが前の推論を使えなくなり、合図を見ないと途中で切れた応答が成功に化けて図を変える。→ `src/QuickER.AI/CLAUDE.md`「OpenAI は Responses API・ローカル LLM は Chat Completions」
- **書き終えたと確かめられない応答のツールは実行せず、ターンを失敗にする。ローカル LLM の書き終えた目印は終了理由だけで（`[DONE]` では足りない）、ストリームの中のエラーも失敗にする。`ToolCallsComplete` を真にするのは、呼び出しごとに書き終わりを確かめたドライバだけ**：途中で切れた応答が成功に見え、途中までの引数で図を変える。→ `src/QuickER.AI/CLAUDE.md`「書き終えたと確かめられない応答」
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

- **テストを書く・直すときに必ず当たる規則（一時フォルダ・GUI とスレッドプールのコレクション・DbContext と SQLite の構成・札と台帳・値の端・静的な初期化・MTP）は `tests/` の索引にある**：読まずに書くと、単独では緑で全件や変異テストでだけ落ちるテストや、照合から外れた行ができる。→ `tests/CLAUDE.md`
- **テストの土台（エンジン・次元表・台帳・ソースと照合の表・影響の地図・GUI のハーネス）と、フォルダの外にある `.github/workflows` のテストの手順・`stryker/`・`scripts/run-mutation.ps1` を直すときは、土台の索引の「読む順」から入る**：外のファイルを読んでも索引は自動で読まれず、対になる絞り込みや範囲の一覧を片方だけ変える。→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`
- **列の型 × 役割・名前 × 出どころの総当たり（`CodegenConfig/ColumnRoles`・`CodegenConfig/FixedNames`）は、断るのが正しい組を理由つきで宣言して 2 方向に照合し、組を間引かず、型は型マッパー・名前は名簿と 2 方向にそろえ、いま動かない組は直す区切りつきの既知の失敗に載せる**：「断るかコンパイルできる」を期待にすると、使えるはずの列名を断る誤りが緑になる。組を外すと、型か予約の名前を足したときに生成物がコンパイルできない形が黙って残る。→ `tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CLAUDE.md`「2 つの総当たりの共通の決まり」

### テストの土台（Integration）

- **生成コードのランタイムのテスト（機能 × 実装先の行列・値の束縛・実装先どうしの一致・同期のモデルと判定役・決まった形の行）の規則は GeneratedRuntime の索引にある。テンプレートかランタイムを変えて行・水準・シナリオを足すときに入る**：実装先の担当と判定役の決まりを読まずに足すと、実装先の空きや同期の退行が緑のまま残る。→ `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`
- **同期の計画・差分・方言の同期スクリプトを変えたら、確かめる総当たり・静的な規則・期待の行の規則は SyncPlanFuzz の索引にある**：行と水準を足す場所の決まりを読まずに足すと、普段の実行で偽の欠けや見逃しが出る・方言の組が普段の実行から抜ける・既存の種のケースが変わる。→ `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`

### docs と CLAUDE.md の照合
- **docs の方言の表は宣言と一致する（目印 `<!-- dialect-table: 名前 -->`）**：登録の無い表は照合されず静かに嘘になる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「docs の方言の表」
- **docs のクラス図（目印 `<!-- class-diagram: 名前 -->`）の類・注記・矢印は、ランタイムと生成フィクスチャの型と一致し、英日で同じ**：手で描いた図は、型を改名・移動しても誰も直さず、継承の向きや拡張点を誤って教える。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「docs のクラス図」
- **ルートの `CLAUDE.md` の機械照合できる一覧は書式が契約**：書式を変えるときはテストも更新する。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」
- **src のコメント・ワークフロー・スクリプト・生成テンプレートが名指すテストの名前と行 Id は実在する（読み方は CLAUDE.md の照合と同じ関数）**：テストの改名・表の行への移し替えで名指しが古いまま残る。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「src・ワークフロー・スクリプト・生成テンプレートの名指し」
- **CLAUDE.md の外（src と tests のコメント・tests の文字列・ワークフロー・スクリプト）が名指す CLAUDE.md と詳細のファイルは、ルートからのパスで書き、ファイルと見出しが実在する（フォルダを書かない `CLAUDE.md` はルートだけを指す）**：節を詳細のファイルへ移したり見出しを変えたりすると、名指しが黙って着かなくなり、どのフォルダの規則か分からなくなる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の外からの見出しの名指し」
- **CLAUDE.md 群が書いた影響の地図の名前は地図に実在し、地図の名前とテストのクラスの名前に続けて書いた行 Id はその持ち主のテストのソースにある**：台帳の部分の改名・行の移し替えで、地図の名前で書いたガードが黙って古くなる。tests/ の全体だけで照合すると、組み立てる行 Id が別の表の文字列で偶然通り、行が消えても赤にならない。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」
- **CLAUDE.md がバッククォートで裸に書いた Pascal_Pascal の形の語は、src と tests の C# か resx に識別子として実在する**：クラス名つきの形しか見ない照合では、消えたテストのメソッド名が名指しのまま古く残る。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」
- **CHANGELOG（英日）の Unreleased の項目は、種類の見出しの下の「- **要約** — 本文」の 1 行で、本文は 2 文以内、行は上限の字数（日本語 250 字・Breaking 280 字、英語 460 字・Breaking 520 字）に収まる**：文章だけの規則では、区切りごとに項目を書き足すうちに 1 項目の字数が 0.3.0 の約 2.4 倍に伸び、リリースの前に詰め直すことになった。太字で始めない項目や折り返した続きの行はガードを素通りする。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CHANGELOG の項目の長さ」
- **画面の文（Gui・CodeGen.UI・AI.Chat）と `docs/er-editor` は、図の上のテーブルを「テーブル」「table」と呼び、「エンティティ」「entity」は別の物を指す決まったキーと行にだけ使う**：混ざると、利用者には同じ物が 2 つの名前で見える。コード生成の診断は照合しない。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「図の上のテーブルの呼び名」
- **Markdown のリンクと docs への名指し（「」の見出しと GitHub の URL を含む）は、実在するファイルと、GitHub と同じ規則で作るアンカー・見出しを指す**：docs を分けたり見出しを変えたりすると、docs・CLAUDE.md・src のコメント・生成物のリンクが黙って見出しに着かなくなる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「docs へのリンクと名指し」
- **ルートとフォルダの索引の行は 1 行 600 字以内で、ガードの一覧を書かない**：文章だけの規則では、不変条件を足すたびに行が伸び、要求のたびに読まれるルートが重くなる。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「ルートの索引の行の長さ」
- **フォルダの `CLAUDE.md` は 40,000 字・詳細のファイル `CLAUDE.話題.md` は 30,000 字・ルートは 72,000 字に収め（超えているものは減るだけの既知の一覧）、詳細の見出しはフォルダの索引が、分けたフォルダの索引はルートの入口の行が指す**：超えると自動の読み込みで後ろの規則が切られ、どこからも指されない詳細のファイルは誰も読まない。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の字数と分割」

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
- **不変条件を足すときは、その不変条件を壊すと赤になるガードテストを同時に足し、索引に 1 行（何を守るか・壊すと何が起きるか・詳細の場所）、詳細をその領域のフォルダに書く**（索引の行は 600 字以内。ガードテスト名と影響の地図の名前は詳細の側の「ガード：」に書き、索引には書かない）。書く場所は領域のフォルダの `CLAUDE.md` で決まる：「設計判断と不変条件の索引」の見出しがあれば（分けたフォルダ）、1 行はその索引に、詳細は「→」の先の `CLAUDE.話題.md` に書き、ルートには足さない。見出しが無ければ、1 行はこのファイルの索引に、詳細はそのフォルダの `CLAUDE.md` に書く（無い領域なら新しく作る）。字数の上限を超えたら詳細のファイルへ分ける（`tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の字数と分割」）。文章だけの不変条件は静かに嘘になる——記述と実装が食い違ったまま残っていた例（性能の doc・ServerWins の docs 乖離）があったための運用。書いたテスト名・CLAUDE.md のパスと見出しは `ClaudeMdReferenceTests` が実在を照合する
- **GitHub Actions のアクションは commit SHA でピンする**（`uses: owner/action@<sha> # vX.Y.Z`）。タグは可変で、上流のタグ付け替え・乗っ取りで実行内容が黙って差し替わる（公式アクションも例外にしない）。更新は `.github/dependabot.yml`（github-actions・weekly）が SHA とバージョンコメントを両方書き換える PR として持ってくるので、手で追わない。NuGet は Directory.Packages.props の中央管理＋ロックファイルで別管理のため Dependabot の監視対象に入れていない
- **公開する NuGet パッケージの一覧は `scripts/pack-packages.ps1` の 1 か所だけに置く**（ci.yml・publish.yml はこのスクリプトを呼ぶだけで一覧を写さない。スクリプトは pack を 1 本ずつ終了コードで検査し、続けて `verify-packages.ps1` を一覧の本数で呼ぶ。LicenseDocumentParityTests もこの一覧を公開パッケージの正本として読む）
  - **ci.yml の paths-ignore にテストが読むファイル（docs/・ルート直下の *.md・LICENSE・各フォルダの CLAUDE.md と詳細のファイル）・ワークフロー・スクリプトを入れない**（文書だけの変更でガードが走らなくなる）。項目は 1 行に 1 つの文字列で書く（`[ ]` の一覧・別名などの照合が読めない書き方は赤）
  - **publish.yml の push は `--skip-duplicate` を残し**（途中で失敗した公開のやり直しのため）、その前の `scripts/check-unpublished-version.ps1` が、全パッケージがその版で公開済みのときだけ止める（`VersionPrefix` の上げ忘れ。一部だけ公開済みはやり直しとして続行・照会の失敗は止める・dry_run では実行しない）
  - 固定は `WorkflowGuardTests`（一覧の写し・pack の失敗の伝達・本数の追従・paths-ignore・PR だけの取り消し・サンプルの再ビルド・リリースのタグの `--target`・既存リリースの照会の失敗・公開済みの版の確認の位置と判定）
