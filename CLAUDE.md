# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## この文書の構成

- このファイル（ルート）は、要求のたびに読まれる索引。概要・コマンド・アーキテクチャ・固定フィクスチャ・設計判断と不変条件の索引・規約・ワークフローを持つ
- 詳細は領域のフォルダの `CLAUDE.md` にある。Claude Code はそのフォルダのファイルを読んだときに自動で読み込む。索引の各行の「→」の先が詳細の場所
- 大きいフォルダの `CLAUDE.md` は、このファイルと同じ形の索引（「設計判断と不変条件の索引」の見出しを持つ）で、本文は同じフォルダの詳細のファイル `CLAUDE.話題.md` にある。詳細のファイルは自動では読まれないので、触る前に索引の「読む順」か行の「→」から開く。小さいフォルダは、索引と本文を同じファイルに置く。分けたフォルダの索引の行はフォルダの側に置き、ルートにはその領域の入口の行（見出しを付けずにフォルダの `CLAUDE.md` を指す行）だけを置く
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
  - CI は 9 ジョブ：windows-latest の build-and-test（全体ビルド＋QuickER.Tests のコード生成のほか）・unit-tests-codegen-{names,rest}（コード生成）・integration-tests-windows-{sync-remote,sync-rest,rest}（Integration・Docker の要るテストはスキップ）と、ubuntu-latest の integration-tests-linux-{sync,parity,rest}（Integration・実コンテナ＝実 DB 検証の唯一の CI 経路）。Windows のジョブのテストは TEMP / TMP をランナーの一時領域へ向ける。分ける理由と固定は → `tests/QuickER.Tests/TestSupport/CLAUDE.md`「MTP の実行器」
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
QuickER.Dialects     方言の宣言（方言名 DialectNames・識別子の長さの上限 IdentifierLengthLimits・MySQL のファイル名の符号化・図で表せない定義の種類 UnsupportedDefinitionKind と方言ごとの宣言 DialectDeclarations と機能ごとの扱い UnsupportedTreatments・スキーマで修飾されたテーブル名の分け方 SchemaQualifiedName・表を作る文が黙って捨てる一意制約 CreateTableUniqueConstraints・型の名前に使える語 TypeNameWords・双方向同期の補助の物の名前の前置き SyncAuxiliaryNames。依存ゼロ・net10.0。Model と Mcp が参照し、他は推移的に見る）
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
- **表の複製・貼り付け（`MainViewModel.CreateEntityCopy`）と列の貼り付けは、写しの名前を使える名前へ直して必ず通し、写した一意制約の名前は図の制約名とぶつかるときだけ外す**：断ると取り込んだ図の表を複製できず、写したまま通すと DDL に同じ制約名が 2 回出て、SQL Server・PostgreSQL・Oracle で断られる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`「一意制約の GUI」
- **図の名前・型の表記に置けない文字の判定は Model の `NameControlCharacters` だけが持ち、DDL・同期の入口・C# 生成の診断とリテラルのエスケープ・ツールの入口が通す**：写しが割れると 1 か所だけ集合が変わり、ツールが改行入りの名前を図へ入れて DDL・生成の入口で初めて断られる。→ `src/QuickER.Model/CLAUDE.md`「名前に置けない文字（NameControlCharacters）」
- **手で入力した名前を受け付けるか（空・長さ・使えない文字・重なり・生成する C# の名前）は、画面の欄・検索の置換・両ホストのツールのどれも `NameInputRules` の 1 つの一覧で決め、対象 DBMS と生成の設定に依らない**：入口ごとに判定すると、画面で断る名前をツールが図へ入れるか、後から DBMS や設定を変えたときに入力で通した名前が使えなくなる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`「名前の入力の判定（NameInputRules）」
- **リレーションを引く・消す・変える操作で生成が断る名前のぶつかりができたら、断らずに、その操作で新しくできたものだけを画面と両ツールホストで知らせる**：黙って通すと、生成して初めて分かり、どの操作のせいか分からない。→ `src/QuickER.CodeGen.CSharp/CLAUDE.name-input.md`「リレーションが起こすぶつかりの知らせ（RelationshipNameNotes）」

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
- **修飾の無い表が属する既定のスキーマの名前（`dbo`・`public`）は `DefaultTableSchemas` だけが持ち、図のスキーマの名前は `Resolve` で方言に通してから使う**：写すと既定のスキーマの同じ名前の表を読み書きする所が残り、図の値をそのまま使うとスキーマを使わない方言の SQL に書く。→ `src/QuickER.Dialects/CLAUDE.md`「既定のスキーマの名前（DefaultTableSchemas）」
- **DB が制約名の大文字小文字を区別するかは方言名で引く `ConstraintNameCasing` だけが持ち、制約名が重なるかの判定（同期の計画・DDL の入口）だけが読む**：図の名前の同一性（`SchemaNames`）で比べると、PostgreSQL・Oracle が受ける制約の追加を同期が外し、通る図を DDL が断る。→ `src/QuickER.Dialects/CLAUDE.md`「制約名の大文字小文字（ConstraintNameCasing）」
- **型の書き方の方言の違い（任意の語の並びを受けるか・1 語目に置けない語・スキーマで修飾した名前を受けるか）は `TypeNameWords` だけが持ち、型の表記の判定は書き出す先の方言を省略できない引数で受ける**：図の方言や既定の方言で判定すると、方言を切り替えた図で DDL・同期・取込の警告の答えが割れる。→ `src/QuickER.Dialects/CLAUDE.md`「型の名前に使える語（TypeNameWords）」

### 図ファイル
- **Version 1 のまま足すフィールドは、読み手が欠落を無害に扱える形に限り、無害でなければ Version を上げる**：古い版で保存すると新しいフィールドが消える。ガードなし（設計判断）。→ `src/QuickER.Document/CLAUDE.md`「図ファイル形式の前方互換」
- **ファイルへ書く版は図の中身で決め（図のスキーマの名前があれば 2・無ければ 1・新しい版は下げない）、直列化の 1 か所だけが決める**：いつも 2 だと値の無い図まで古い版で確認が出て、1 のままだと古い版が値を黙って捨て、既定のスキーマの表を変える。→ `src/QuickER.Document/CLAUDE.md`「書く版の決め方」
- **Id 重複・必須の値の欠落・図に無い表や列を指す参照の検査は `JsonStorageService.TryLoad` の 1 箇所で拒否だけを行い、修復しない。主キーの順序の古い Id・クエリの参照・レイアウトの余分なキーは断らない**：呼び出し側に散らすと起動時の復元が検証の外に残り、最悪経路でクラッシュする。キーの欠落を既定値（`NewTable`・`int`・新しい Guid）で埋めると上書き保存で元の内容が失われ、切れた参照は GUI がリレーション・列ペアを黙って読み飛ばして保存で消える。断らない参照は普通の操作・公開版の図で生じる。→ `src/QuickER.Document/CLAUDE.md`「図ファイルの読込検査」
- **データベースにだけある物の一覧（`DiagramDocument.DatabaseObjects`）は表示だけの控えで、Version 1 のまま足し、図に在る表の分だけを書き、欠けた値と知らない種類はその分だけ落として図を開く。トリガーの本文・式・既定値の値は置く場所を型に作らない**：断ると表示だけの情報で図が開けず、本文を置くと DB の中の秘密が共有した図から漏れる。→ `src/QuickER.Document/CLAUDE.md`「データベースにだけある物の一覧」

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
- **MySQL の同期スクリプトは、計画器が足した主キーの列の NOT NULL 化を、同じ表の主キーを付ける文がその列を含むときは書かない（計画の文と知らせは残す）**：書くと、カタログが正しく返さない列（絵文字の選択肢・戻せない式）を書き直そうとして断られ、先に外した主キーが消えたまま残る。→ `src/QuickER.Provider.MySql/CLAUDE.md`「カタログが正しく返さない定義」
- **Oracle の列の変更は、NULL の可否だけが変わるときは型を書かない**：書くと LOB の列が同じ型でも断られ、暗黙のコミットで途中まで適用されたまま残る。→ `src/QuickER.Provider.Oracle/CLAUDE.md`「同期スクリプト」
- **SQLite の取込・再構築の同期・同期実行器・ファイルを開く接続の規則は、SQLite の索引にある**：DB の定義の原文を流す所・再構築・SQLite のファイルを開く所を、索引を読まずに直すと、取込・同期だけで利用者の DB の外を書き換える・行やビューやトリガーを黙って壊す・閉じた後も掴んだファイルを利用者が移動や削除できない。→ `src/QuickER.Provider.Sqlite/CLAUDE.md`

### C# 生成

- **C# 生成の規則（列の型と DB が値を作る列・名前のぶつかりとエスケープ・EditModel と Mapper・出力の分け方・同期とグラフ保存の対象）は CodeGen.CSharp の索引にある。`src/QuickER.CodeGen.CSharp`・方言の型マッパー・`src/QuickER.CodeGen.UI`・`src/QuickER.CodeReverse.CSharp`・固定フィクスチャ・生成のテストを触るときに、索引の「読む順」から入る**：読まずに直すと、診断がエラー 0 のまま生成物がコンパイルできず、利用者が使っている型や名前が黙って変わる。→ `src/QuickER.CodeGen.CSharp/CLAUDE.md`

### 名前付きクエリ

- **名前付きクエリの規則（条件の簡易 DSL・型の整合・生 SQL・パラメータ・Include・図の編集で切れる参照）は Queries の索引にある。`src/QuickER.CodeGen.CSharp/Queries`・クエリ定義ダイアログ・`set_query`・列や表の改名と削除・`QueryFixture` を触るときに、索引の「読む順」から入る**：判定を入口ごとに写すと、保存できたクエリが生成で飛び、壊れた条件が全件取得のメソッドになる。→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`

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

- **SQL Server だけの実行時の規則（パラメータの型・一括挿入・版の読み戻し・FOR JSON・空白とバイナリと time の比較）は SQL Server のランタイムの索引にある。`src/QuickER.Runtime.SqlServer` と、生成テンプレートの部品 `_04`〜`_06` の SQL Server の側を触るときに入る**：読まずに直すと、値が黙って丸められるか `?` に化けて保存され、条件が違う行に当たる。→ `src/QuickER.Runtime.SqlServer/CLAUDE.md`

### SQLite

- **SQLite だけの実行時の規則（接続の既定・複数の文のトランザクション・blob のストリーム・Include のローダ・値の読み戻し・式の翻訳・ローカルの行の口）は SQLite のランタイムの索引にある。`src/QuickER.Runtime.Sqlite` と、生成テンプレートの部品 `_04`〜`_06` の SQLite の側を触るときに入る**：読まずに直すと、外部キーが黙って無効になり、ロックが残ってほかの接続が書けず、大きい整数の条件が違う行に当たる。→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`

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

- **リモートサービスの規則（認可・エラーの分類・切断・保存の応答・JSON で運ぶ値・OpenAPI の説明書・バイナリ転送）は AspNetCore の索引にある。`src/QuickER.Runtime.AspNetCore` と、生成テンプレートの部品 `_06`（クライアントと JSON）・`_09`・`_10`（HTTP の同期の口）・`_11`、`RemoteServiceFixture` を触るときに、索引の「読む順」から入る**：読まずに直すと、プロキシの 200 が成功に化け、時刻がずれて保存され、blob が NULL で上書きされる。→ `src/QuickER.Runtime.AspNetCore/CLAUDE.md`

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

- **図の編集の規則（文書の保存と外部変更・一括置換・Undo の追跡・名前の置換・選択候補・一意制約と主キーとリレーション）は ViewModels の索引にある。`src/QuickER.Gui/ViewModels`・`src/QuickER.Gui/UndoRedo`・`src/QuickER.Gui/Services` の `ErDiagramDynamicTools`・`MainViewModelErDiagramHost`・`DocumentFileWatcher`・`NameReplacement`・`ColumnKeyMark` を触るときに、索引の「読む順」から入る**：読まずに直すと、外部の変更を確認なしに上書きし、変更が Undo で戻らず、保存した図を開けなくなる。→ `src/QuickER.Gui/ViewModels/CLAUDE.md`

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
- **一覧を図へ渡す引数は null（読んでいない・読めなかった＝今の一覧を残す）と空（読んで無かった＝消す）を分け、`UpdateDatabaseObjects` は図の世代を進めず、中身が変わったときだけ未保存にする。同期は成功して読み直せたときだけ渡す**：混ぜると読めない取込で一覧が消え、進めると同期の 2 回目の更新が捨てられる。→ `src/QuickER.Extensibility/CLAUDE.md`「データベースにだけある物の一覧の受け渡し」
- **同梱構成は `IncludeDbToolModules` / `IncludeAiModules` / `IncludeCodeGenModules` で独立に外せる**：外した構成で依存が残る。→ `src/QuickER.Extensibility/CLAUDE.md`「同梱構成」
- **同期のダイアログの「SQL を保存」は実行器と取込を呼ばず、書くスクリプト・警告・破壊的な変更の有無を確認の前に 1 度に決め、同じ警告を確認の画面とファイルの先頭の両方に出す**：確認の後に読み直すと、確かめたものと違うスクリプトや警告の抜けたスクリプトを書く。→ `src/QuickER.Db.UI/CLAUDE.md`「同期スクリプトの保存」
- **同期のダイアログは、利用者が外した変更を閉じるまで外れたままにし、流すスクリプトに残る破壊的な変更を作り直しの有無に依らず確認で知らせ、図に入らない設定の一覧は見せるだけにする**：差分の取り直しで外した変更が選ばれ直して流れるか、SQLite で消える表・列が知らされない。→ `src/QuickER.Db.UI/CLAUDE.md`「外した変更の引き継ぎ」「破壊的な変更の知らせ」「変えるテーブルの設定の一覧」
- **同期のダイアログに出す DB の名前は `IDatabaseProvider.GetDatabaseName` で方言に聞き、Oracle は接続文字列と同じ関数を通す**：画面が欄を選ぶと、確認に出した名前と違う DB へ DDL を流す。→ `src/QuickER.Db.UI/CLAUDE.md`「同期先の名前」
- **接続プロファイルの暗号ファイルは「消すのは JSON の書き込みの前・書くのは後」**：新しい接続先と古いパスワードの組が残り、前の接続先の資格情報を別のサーバーへ送る。→ `src/QuickER.Db.UI/CLAUDE.md`「接続プロファイルの暗号ファイルの順序」
- **接続ダイアログは同期モードで方言を固定して一覧も固定の方言だけにし、接続テスト中は確定できず、ストアの失敗で一覧をディスクの実体どおりに保つ。DB 取込は世代が同じときだけ図を置き換え、同期のダイアログは確認を断ったら実行器を呼ばない**：固定した方言と違う接続先へ DDL を流す・画面に出ていない別方言のプロファイルの名前を変える・読めなかった一覧や開いた後にほかのプロセスが保存した同名から同じ名前のプロファイルを 2 つ作る・壊れたファイルを黙って空で出す・確認の間の変更を古い取込結果で上書きする・取り直せなかった古いスクリプトを流す・取り直せなかった同期を一致したと見せて閉じる。→ `src/QuickER.Db.UI/CLAUDE.md`「ダイアログとコマンドの状態の不変条件」
- **接続プロファイルは（DBMS, 名前）で一意で、ストアの `Upsert`・`Rename` が書き込み用の 1 回の読み取りで同名を断る（判定は `SqlConnectionProfile.HasEntryKey` の 1 か所）**：ダイアログの一覧が古いまま保存すると同じ名前のプロファイルが 2 つでき、名前で上書き先を決める保存がどちらを指すか決まらない。→ `src/QuickER.Db.UI/CLAUDE.md`「接続プロファイルの（DBMS, 名前）の一意」

### MCP

- **MCP ツールの定義の正本は英語の `ErDiagramToolCatalog` 1 つで、GUI の `ErDiagramDynamicTools` と意味論を揃える**：食い違うと同じ呼び出しが GUI と MCP で違う図を作る。検証はどの変更よりも前に置く（GUI は変更をその場で VM へ反映するため）。→ `src/QuickER.Mcp/CLAUDE.md`「ツール定義の正本と両ホストのパリティ」
- **MCP の set_primary_key / set_unique_constraint / add_relationship / set_query の規則**（主キーは全体置換・外れた列の NULL 許容は据え置き・ロックを持たない非対称、制約名の衝突拒否、クエリ定義の検証を生成器と共有）：両ホストで図が割れる。→ `src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」
- **ツールがリレーションを名指しする名前と `constraint_name` で選ぶ名前は `RelationshipSelectionNames`（Model）だけが決め、名前の無い論理・多対多・列ペアなしの関係には Id から作る選ぶための名前を示し、変更で別の関係へ引き継がれた名前は答えが名指しする**：示す所と受ける所が別に決めると選べない関係ができ、引き継ぎを知らせないと、前に読んだ名前で続けて消す呼び出しが別の関係を消す。→ `src/QuickER.Mcp/CLAUDE.md`「リレーションを名指しする名前」
- **`set_query` は、既存のクエリで省いた実装方式と SQL（方言ごと）を据え置き、ほかに消えた項目を答えが引数の綴りで名指しする。`list_queries` は書ける項目を全部、引数の綴りで出す**：説明だけを直す呼び出しが SQL を黙って消して全件取得のクエリに変え、一覧を読んで書き戻すと印や NULL の指定が消える。→ `src/QuickER.Mcp/CLAUDE.md`「set_query」
- **`set_query` は、図の方言で使えない型トークンを警告で名指しして保存する。判定は合成ルートが必須の引数 `IQueryTypeTokenResolver` で渡し、`QuickER.Mcp.Tools` は Provider を参照しない**：断ると GUI で保存できるクエリをエージェントだけが保存できず、引数を省略できる形にすると渡し忘れた面だけ警告が黙って出なくなり、生成が止まって初めて分かる。→ `src/QuickER.Mcp/CLAUDE.md`「set_query」
- **MCP はステートレスで、レイアウトを書かず、stdout を JSON-RPC 専用にする**：`file` の機械注入と「読込→変更→保存」で完結させ、stdout が汚れるとプロトコルが壊れる。→ `src/QuickER.Mcp/CLAUDE.md`「ステートレス設計」「stdio の純度」
- **コード生成ツールの結果は英語固定（`CurrentUICulture` だけ InvariantCulture にして戻す）**：CLI と resx を共有するため、外すと言語が漏れる。→ `src/QuickER.Mcp/CLAUDE.md`「コード生成ツール」
- **ツールの引数の形は実行前に入口（`ToolArgumentShape`）で 1 回だけ検査する**：外すと黙った既定値・型違いの読み捨て・生の例外になり、オブジェクトでない全体は引数を読まないツールが成功で答えて 2 つのホストの答えが割れる。値の読み取り（`TryGetProperty` の out の `ValueKind` を文字列・真偽値と比べる単発の読み取りの写しを含む）と列ペアの比較は正本 1 か所。スキーマの必須の引数は総当たりの手書きの必須の一覧と照合する（崩す元と入口の検査が同じスキーマを読むので、必須を外す退行が両方で緩んで赤にならない）。→ `src/QuickER.Mcp/CLAUDE.md`「ツールの引数の形の検査」
- **ツールの複数行の応答は改行を LF だけで組み、要約・クエリの一覧に埋め込む利用者の文の改行は空白 1 つへ畳むか、全体を書き戻す値（クエリの説明・条件・SQL）なら JSON の文字列で書く（`ToolResponseText`）**：ホストごとに改行が食い違い、説明や手で編集した図の名前の続きが偽の見出し・列の行に読める。畳んで書き戻すと、SQL のコメントが後ろの行を飲み込む。→ `src/QuickER.Mcp/CLAUDE.md`「ツールの応答の改行」
- **MCP の呼び出しは `DiagramFileGate` で直列化し、何も変えない呼び出しでは図のファイルを書かず、`create_diagram` は上書きしない**：書くと開いている GUI が再読込・確認を出し、並列の変更系が互いの更新を消す。→ `src/QuickER.Mcp.Tools/CLAUDE.md`「何も変えない呼び出しで書かない」

### AI チャット

- **API キー方式の OpenAI は Responses API（`OpenAiResponsesTurnDriver`）、ローカル LLM は Chat Completions で送る。OpenAI へは `store: false` を明示し、完了した応答の出力の項目を元の順のまま書き換えずに次の要求へ戻し、終わりの合図が来ない応答のツールは実行しない**：`store` を省くと会話が OpenAI に保存され、項目を落とすとモデルが前の推論を使えなくなり、合図を見ないと途中で切れた応答が成功に化けて図を変える。→ `src/QuickER.AI/CLAUDE.md`「OpenAI は Responses API・ローカル LLM は Chat Completions」
- **書き終えたと確かめられない応答のツールは実行せず、ターンを失敗にする。ローカル LLM の書き終えた目印は終了理由だけで（`[DONE]` では足りない）、ストリームの中のエラーも失敗にする。`ToolCallsComplete` を真にするのは、呼び出しごとに書き終わりを確かめたドライバだけ**：途中で切れた応答が成功に見え、途中までの引数で図を変える。→ `src/QuickER.AI/CLAUDE.md`「書き終えたと確かめられない応答」
- **API キー方式のターンが失敗で終わったら、答えの返っていない発話を履歴の末尾から全部外して、それから完了を知らせる。中断した発話と、ツールの結果で終わる履歴はそのまま残す**：残すと、断られた画像のせいで以後の発話も全部断られる。知らせた後に外すと、接続先の切り替えでもう無い添付が落ちると知らせ、ツールの記録まで外すと AI が同じ操作をやり直す。→ `src/QuickER.AI/CLAUDE.md`「答えの返らなかった発話」
- **ローカル LLM へは、待つ時間に上限を置かず、送り直さず、続いた発話を 1 つにまとめ、中身の無い応答を載せずに送る**：SDK の既定では、最初の文字まで 100 秒を超えるモデルが必ず失敗し、送り直しで同じ質問の生成が重なる。まとめないと、発話と応答が交互に並ばない要求を断るモデルで、中断の後に続けられない。→ `src/QuickER.AI/CLAUDE.md`「ローカル LLM の要求の決まり」
- **Copilot のシェル許可は、パスが取れないなら全要素が許可リスト（`dotnet` のみ）のときだけ承認し、URL 参照・書き込みリダイレクトは両方の枝で拒否する**：緩めると `dotnet build && curl … | sh` のような連結が通る。`dotnet` 自体が外へ出る経路は塞げない（残余）。→ `src/QuickER.AI/CLAUDE.md`「Copilot のシェル許可」
- **Copilot の接続は SDK 2.x で利用者が入れた copilot をパスで起動し、版の合わない CLI の起動の失敗は `CopilotRuntimeClient.TranslateStartFailure` が CLI か QuickER の更新の案内へ訳す**：訳さないと SDK の生の英語の文言が出て、何を更新すればよいか分からない。SDK の文言・起動の契約が変わると訳が黙って止まり、パスを渡さないと同梱していないランタイムを探して起動できない。→ `src/QuickER.AI/CLAUDE.md`「Copilot の SDK プロトコル」
- **内蔵チャットの CLI バックエンドは作業フォルダを一時フォルダへ隔離し、Codex は read-only を明示する**：実行フォルダが承認なしで読まれる。モック生成側は出力先へ書くので workspace-write。→ `src/QuickER.AI/CLAUDE.md`「CLI バックエンドの作業フォルダ」
- **Codex の通知は、終わったターンかほかのターンの Id を運ぶものを捨て、`willRetry` が真のエラーではターンを終えない**：前のターンの遅れた完了で次のターンが終わり、差分が次の回答に混ざる。つなぎ直しの知らせで失敗にすると、続きの応答が宙に浮く。→ `src/QuickER.AI/CLAUDE.md`「Codex の通知とターンの Id」
- **Codex への送信は書き込みを取り消しと競わせ、書き込みロックは書き込みが終わるまで持ってちょうど 1 回手放す**：同期のパイプの書き込みはプールが詰まると取り消しが効かず、要求が取り消しでもタイムアウトでも戻らない。先に手放すと次の行が混ざり、手放し忘れると以後の送信が止まる。→ `src/QuickER.AI/CLAUDE.md`「Codex の送信の取り消しと書き込みロック」
- **チャットエンジン 4 種のツール実行と活動通知は `ChatToolInvocation` を通す**：通知を保護しないと購読側の例外で実行済みの呼び出しに「未実行」の結果が積まれ、AI が二重に操作する。引数は `Func<string>` で try の内側で取り出す。→ `src/QuickER.AI/CLAUDE.md`「ツール実行と活動通知」
- **チャットエンジン 4 種の共通の契約は 4 エンジンへ同じ行で流し、違いはアダプタの出典つきの宣言に置く**：エンジンごとに別々に書くと 1 エンジンだけの退行を見逃し、宣言を書き換えると行が黙って外れる。→ `src/QuickER.AI/CLAUDE.md`「チャットエンジンの共通の契約」
- **チャットのダイアログは、ターンの外に応答中の吹き出しを残さず、ターン中に接続方式を変えず、切り替えられない状態の切替を確認なしで断る**：外すと吹き出しが Markdown へ戻らない・実行中のエンジンを置き去りにする・開始待ちに会話を消す確認が出る。→ `src/QuickER.AI.Chat/CLAUDE.md`「ダイアログの状態の不変条件」
- **回答の Markdown 表示は、リンクを http / https に限り、画像を読み込まず、HTML を解釈しない**：AI の回答は外部入力で、他のリンクは UNC などで外部へ接続する。→ `src/QuickER.AI.UI/CLAUDE.md`「回答の Markdown 表示」
- **回答の組み立てに失敗したら、その吹き出しだけテキスト表示へ落とす**：インラインの深い入れ子はスタックを使い切ってプロセスごと落ちる。→ `src/QuickER.AI.UI/CLAUDE.md`「組み立ての失敗はテキスト表示へ」
- **吹き出しを内容の幅へ縮めるときは先に部品を測り、内側の余白は覚えずに毎回読む**：`PagePadding` が最初のレイアウト中に置き換わり、先に幅を決めると最後の文字が次の行へ落ちる。→ `src/QuickER.AI.UI/CLAUDE.md`「吹き出しの幅」
- **保存済みの API キーは「無い／読めた／読めない」を分け、読めないキーを空で上書きも削除もしない**：保存のオフで暗号ファイルが消える。→ `src/QuickER.AI.UI/CLAUDE.md`「保存済みの API キー」
- **接続の設定は、画面へ当てた後の値から変わった欄だけを、読み直した設定ファイルへ書く。読み込む前と、変えていないときは書かない**：画面の値を全部書くと、読めなかったときの既定値や開いた時点の古い値で、触っていない欄を上書きする。→ `src/QuickER.AI.UI/CLAUDE.md`「接続の設定は変えた欄だけ書く」
- **打った API キーは、打った接続先と一緒に持ち、「保存」を外して消すのはそのとき選んでいる接続先だけ**：欄の値を今の接続先へ書くと、保存に失敗した後の切替で別の接続先のキーを上書きするか消す。→ `src/QuickER.AI.UI/CLAUDE.md`「打った API キーの行き先」
- **`ForceClose` は中断 → エンジンの破棄をスレッドプールで上限つきに通す**：常駐プロセスが孤児になる。→ `src/QuickER.AI.UI/CLAUDE.md`「エンジンの破棄の作法」

### AI モック生成

- **AI モック生成の規則（モックフォルダの保存単位・ツールと検証・ターンとダイアログの状態・プレビュー・モックプロジェクトの生成と最終ビルド）は AI.Mock の索引にある。`src/QuickER.AI.Mock` とそのテストを触るときに入る**：読まずに直すと、AI の書いたコードが確認なしにサンドボックスの外のビルドで走り、書けなかった変更が次の保存へ紛れ込む。→ `src/QuickER.AI.Mock/CLAUDE.md`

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
- **フォルダの `CLAUDE.md` は 40,000 字・詳細のファイル `CLAUDE.話題.md` は 30,000 字・ルートは 50,000 字に収め（超えているものは減るだけの既知の一覧）、詳細の見出しはフォルダの索引が、分けたフォルダの索引はルートの入口の行が指す**：超えると自動の読み込みで後ろの規則が切られ、どこからも指されない詳細のファイルは誰も読まない。→ `tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の字数と分割」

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
- **不変条件を足すときは、その不変条件を壊すと赤になるガードテストを同時に足し、索引に 1 行（何を守るか・壊すと何が起きるか・詳細の場所）、詳細をその領域のフォルダに書く**（索引の行は 600 字以内。ガードテスト名と影響の地図の名前は詳細の側の「ガード：」に書き、索引には書かない）。書く場所は領域のフォルダの `CLAUDE.md` で決まる：「設計判断と不変条件の索引」の見出しがあれば（分けたフォルダ）、1 行はその索引に、詳細は「→」の先（`CLAUDE.話題.md` か、同じファイルの節）に書き、ルートには足さない。見出しが無ければ、1 行はこのファイルの索引に、詳細はそのフォルダの `CLAUDE.md` に書く（無い領域なら新しく作る）。字数の上限を超えたら詳細のファイルへ分ける（`tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の字数と分割」）。文章だけの不変条件は静かに嘘になる——記述と実装が食い違ったまま残っていた例（性能の doc・ServerWins の docs 乖離）があったための運用。書いたテスト名・CLAUDE.md のパスと見出しは `ClaudeMdReferenceTests` が実在を照合する
- **GitHub Actions のアクションは commit SHA でピンする**（`uses: owner/action@<sha> # vX.Y.Z`）。タグは可変で、上流のタグ付け替え・乗っ取りで実行内容が黙って差し替わる（公式アクションも例外にしない）。更新は `.github/dependabot.yml`（github-actions・weekly）が SHA とバージョンコメントを両方書き換える PR として持ってくるので、手で追わない。NuGet は Directory.Packages.props の中央管理＋ロックファイルで別管理のため Dependabot の監視対象に入れていない
- **公開する NuGet パッケージの一覧は `scripts/pack-packages.ps1` の 1 か所だけに置く**（ci.yml・publish.yml はこのスクリプトを呼ぶだけで一覧を写さない。スクリプトは pack を 1 本ずつ終了コードで検査し、続けて `verify-packages.ps1` を一覧の本数で呼ぶ。LicenseDocumentParityTests もこの一覧を公開パッケージの正本として読む）
  - **ci.yml の paths-ignore にテストが読むファイル（docs/・ルート直下の *.md・LICENSE・各フォルダの CLAUDE.md と詳細のファイル）・ワークフロー・スクリプトを入れない**（文書だけの変更でガードが走らなくなる）。項目は 1 行に 1 つの文字列で書く（`[ ]` の一覧・別名などの照合が読めない書き方は赤）
  - **publish.yml の push は `--skip-duplicate` を残し**（途中で失敗した公開のやり直しのため）、その前の `scripts/check-unpublished-version.ps1` が、全パッケージがその版で公開済みのときだけ止める（`VersionPrefix` の上げ忘れ。一部だけ公開済みはやり直しとして続行・照会の失敗は止める・dry_run では実行しない）
  - 固定は `WorkflowGuardTests`（一覧の写し・pack の失敗の伝達・本数の追従・paths-ignore・PR だけの取り消し・サンプルの再ビルド・リリースのタグの `--target`・既存リリースの照会の失敗・公開済みの版の確認の位置と判定）
