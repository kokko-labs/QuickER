# TestSupport の詳細：共有の土台とテストの DB

索引は `tests/QuickER.Tests/TestSupport/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 共有の土台

同じことを別々に書いていたテストの土台は、共有の部品を通す。置き場所は `tests/QuickER.Tests` の中。Integration は WPF に依存しない部品だけを Compile のリンクで使う。

1. 生成コードのコンパイル：`CodeGen.CSharp/GeneratedCodeCompiler`（`Compile` / `CompileProject` / `CompileWithExtraSources` / `CreateCompilation` / `CompileAndLoad` と、依存を絞った参照集合でコンパイルする `Emit`。構文木のパースは中の 1 か所だけ）と `CodeGen.CSharp/RuntimeReferenceSet`。
   - 構文木はリストへ確定してから `CSharpCompilation.Create` へ渡す（`ParseAll`）。`Create` は受け取った列挙を中で 3 回なめるので、遅延の `Select` のまま渡すと同じファイルを 3 回パースする（生成の構成のエンジンでパースの時間が約 1.8 倍）。結果は変わらず遅くなるだけなので、ガードは置かない。
   - `RuntimeReferenceSet` は、TPA から ADO・EF Core・DI（指定があれば配布ランタイムの `QuickER.Runtime*`）を外し、許す依存だけを戻す参照集合。許さない ADO・EF Core は、その名前空間（`Microsoft.Data.SqlClient`・`Microsoft.Data.Sqlite`・`Microsoft.EntityFrameworkCore`）に型を宣言するアセンブリをメタデータで見つけて全部外す（`Microsoft.Data.SqlClient.Extensions.Abstractions`・`Npgsql.EntityFrameworkCore.PostgreSQL` などの名前の違う衛星が同じ名前空間に型を置くので、ファイル名だけで外すと許さない依存の `using` が解決されてしまう）。ガード：`RuntimePackageSourceRendererTests` の `Render*_Compiles*`（パッケージ用ソースへ許さない依存の `using` を足すと赤）
   - `Full` は何も外さない集合で、GeneratedCodeCompiler が使う。生成の構成のエンジンのパッケージ参照のコンパイル（`CodegenConfig/Judges/CompileJudge.cs`。`CodegenCaseTests` の行 `compile-package-*`）は 9 つの構成を使う（`QuickER.Runtime*` も外す＝その場でコンパイルした同じ型と CS0433 で衝突させない）。`RuntimePackageSourceRendererTests` は `Create(…, excludeRuntimePackages: false)` を使う。Integration は 2 つともリンクする。
2. 2 つのツールホスト：`TestSupport/TwoHostToolHarness`（WPF 依存なので Engines/ の外）。
   - ホストを行列の軸 `MatrixAxis<IToolHostAdapter>` として登録する。正本の列挙は `ToolHostKind { Gui, File }`。
   - ホストごとに違う部分（ツールの実行・現在の図・図への直接の書き込み）は `ToolHostSession` の抽象メンバー。GUI のセッションは方言を指定せず（MainViewModel の既定）、File は呼び出し側の方言で図ファイルを作る。
   - 使うのは `ToolScenarioTests`（`OpenAligned`＝GUI も 5 方言のレジストリと画面を出さないダイアログで行の方言の図を開き、開けなければ例外・`ToolHostSession.WroteDiagram`＝GUI は Undo の世代と未保存の状態・File はファイルのバイトと、呼び出しの前に過去の固定の値へ戻した更新日時で「図を書いたか」を見る＝同じ内容の書き直しも書いたとみなす）・`NameIdentityToolFuzzTests`・`ErDiagramToolHostParityTests`・`ConstraintNameCreationPathTests`。Parity は 2 つのホストを同時に持って 1 手ずつ比べる。CNCP は DDL と同じ名前を独立の期待値として照合する。ホストどうしを比べるだけでは両方が同時に退行しても緑のままなので、作成経路の照合を Parity へ載せない。
   - `TestSupport/ToolHostAxisGuardTests` は、`ToolHostKind` を引数に取る Theory を反射で集め、ほかの引数の組ごとに軸の全ホストの行（InlineData・MemberData・ClassData）があることを照合する。
   - 前提の図ファイルは `TestSupport/DiagramFiles.Create`（WPF 非依存・create_diagram を実行して成功を表明する）で作る。create_diagram そのものを確かめるテストは使わない。
3. 引数の形の総当たり：`TestSupport/ToolArgumentShapeFuzzRunner`（WPF 非依存）。順は「スキーマの必須と手書きの必須の一覧の照合 → ベースライン → 崩したケース → `KnownCaseLedger` → 3 つの表明 → 台帳の古い項目 → 網羅の計数 → 最低件数」。3 つの入口は `Entrance` の抽象メンバーと、ツールごとの手書きの必須の一覧（`Tool.Required`。崩す元と入口の検査が同じスキーマを読む同語反復を破る＝`src/QuickER.Mcp/CLAUDE.md`「ツールの引数の形の検査」）だけを渡す。
4. ツール定義の英語のガード：`PhraseTests`（英語の行 `tool-definitions-*`＝ツール定義の出どころごとの行。文言の表 `TestSupport/Guards/EnglishTextRows.Mcp.cs`）。
5. 生成オプション・設定のキー：`TestSupport/OptionKeys`（`Writable` / `IsWritable`＝公開の setter か init を持つ公開のインスタンスのプロパティ）。設定 JSON の照合・CLI のフラグ表・GUI の設定の照合と、因子の棚卸しの `CodeGenerationOptions` の軸が使う。
6. テストの一時フォルダ：`TestSupport/TestTempFolder`（TEMP 直下の固定名の親フォルダ＝`TestTempFolder.Root` の下に guid の名前のフォルダを作り、破棄で中身ごと消す。消せないときは黙って残す）。Integration も同じ 1 ファイルを Compile リンクで使う。
   - テストは一時フォルダを自分で組まない（親の名前のリテラル・`Directory.CreateTempSubdirectory` を書かない）。写すと消し忘れと失敗の経路での消し損ねも写り、%TEMP% に残りが溜まる。作るフォルダはインスタンス（クラスのフィールド＋ Dispose か `using var`）で作る。作らない偽のパス（存在の判定を差し込むもの）だけは `TestTempFolder.Root` から組む。ガード：`SourceRuleTests`（規則 `test-temp-folder-root-copies`。tests の全体の、親の名前を含む文字列リテラル・補間の文字の部分と `CreateTempSubdirectory` の呼び出しを構文木で数える＝条件コンパイルのどの分岐も読む）。
   - TEMP 直下に同じ前置きの名前を並べると 8.3 の短い名前がぶつかり、フォルダ 1 つの作成に数百 ms かかるので、直下には固定名の親だけを置く。
   - ファイルを掴むもの（テストが開いた SQLite の接続のプールなど）は作ったテストの側で放す（例：`SqliteTempDatabase` の Dispose）。製品が SQLite のファイルを開く接続はプールしない（`src/QuickER.Provider.Sqlite/CLAUDE.md`「ファイルを掴まない接続」）ので、製品の操作の後に放す手当ては要らない。
   - TEMP を空のフォルダへ向けた全件の実行で、残るのは次のものだけ（中身のある残りは 0）。
     - 空の親フォルダ（`TestTempFolder.Root` ほか、テストが固定名で作る親）。並列の実行が共有する根なので、テストの側で消すと他の実行の作成と競う。
     - dotnet CLI が `dotnet test` のたびに書くワークロードのログ（`Microsoft.NET.Workload_<pid>_<時刻>.log`）。テストのものではない。
     - まれに `MockPreviewPanelRuntimeTests`・`MockGenerationDialogTests` の WebView2 のユーザーデータ（`userdata\EBWebView`）。ブラウザプロセスの終了を最大 30 秒待ち、削除を 10 秒やり直しても、負荷の高い全件の中では描画・GPU の子プロセスがまだ掴んでいることがある。上限を延ばしても負荷しだいで超える点は変わらず、テストの終わりが遅れるだけなので、消せないものとして残す。
   - 古い版のコードを流した実行（計測で直す前の版を流すなど）は、その版の残りを本物の %TEMP% に残す。古い版は直せないので、次の実行の始めに古い残りを消す掃除は入れていない（消すかどうかは利用者が決める）。
7. ソースの走査のガード：`TestSupport/GuardKnownList.AssertMatches`（見つかった出現と理由つきの既知の一覧を件数まで 2 方向で照合する。Integration も機能 × 実装先の行列の名前の規則で同じ 1 ファイルを Compile のリンクで使う）と `TestSupport/SourceFiles`（ガードが読むファイルの列挙と、bin / obj の判定 `IsBuildOutput` と src・tests のプロジェクトの集め方 `ProjectFiles` の唯一の場所。パースはしない）。ソースの規則は規則の表（`TestSupport/Guards/`・「ソースを走査するガード」）の行にし、走査・照合・報告は表の 1 か所が持つ。表へ移していないガードは、条件コンパイルの全分岐を読む `ConditionalSourceParse` / `SourceSymbolScan` を自分で呼ぶ。

8. テストホストの GC：`QuickER.Tests` の csproj は `ServerGarbageCollection` を true にする（runtimeconfig の `System.GC.Server` 経由で testhost に効く）。
   - 理由：並列の全件実行では、生成コードのコンパイル・emit と総当たりが大量に割り当てる。既定のワークステーション GC では CPU の使用率が 3 割前後のまま GC の待ちで止まり、1 行の時間が単独で流したときの 2〜8 倍に伸びる。サーバー GC にすると全件の壁時計がおよそ半分になる（24 論理コアの開発機で 281 秒 → 139 秒）。testhost のメモリの最大は 322 MB から 535 MB に増える。
   - CPU の数で効き方が変わる（コアの少ない CI では差が小さくなる見込み）。
   - ガード：`SourceRuleTests`（規則 `test-host-server-gc`）・`rule:test-host-server-gc`・`rule:test-temp-folder-root-copies`。csproj を XML として読み、コメントの中の表記・条件つきの設定・true でない値は数えない（自己検査の行 `test-host-server-gc-forms`）。設定を消しても false にしても赤になる。

統合の前後で、該当テストのケースの数と合否は同じ（`-list full -preEnumerateTheories` と実行結果の照合）。mutation 実証済み（obj に置いた禁止の呼び出しは bin / obj の判定を外したときだけ赤）。

## テストの保存先の差し替え
テストのプロセスは、本物の保存先（`%LOCALAPPDATA%\QuickER`＝自動保存・設定・接続・API キー・ログ・WebView2 のデータ）を読みも書きもしない。

- `TestSupport/AppDataIsolation` のモジュールの初期化が、テストが 1 件も始まる前に `AppDataPaths.RedirectLocalRootForTests` で差し替える。
  - 差し替え先は、テストの DLL のファイルをフォルダに見立てた作れない場所。読むと「無い」（初めて起動した PC と同じ。「読めない」ではない）、書くと必ず失敗する。
  - 一時フォルダにしないのは、保存先を渡していないテストどうしが、並列で同じファイルを読み書きするため。
- 効いていなければ、本物へ書く前に止まる。
  - 初期化の中の確かめが例外を投げ、テストは 1 件も始まらない。ほかのモジュールの初期化が先に保存先を読んでいたときも、差し替えが例外を投げて同じく始まらない（初期化どうしの順に頼らない）。
  - 初期化のファイルごと消えても、アセンブリのフィクスチャ `AppDataIsolationFixture` が全部のテストを本体の前に失敗させる。
  - 静的な初期化を調べる子のプロセスは同じ DLL を動かすので、探針の読み込みの文脈も含めて差し替わる。
- 保存先を渡し忘れても、保存に関係のないテストは緑のまま（本物にも、ほかのテストにも影響しない）。保存した中身を確かめるテストは、何も保存されないので赤になる。
- WebView2 だけは、作れない場所を渡すとエラーの窓を画面に出し、閉じられるまで初期化が終わらない。
  - プレビュー（`MockPreviewPanel`）を画面に出すテストは、`AI.Mock/PreviewTestFolder` の `UserData` をユーザーデータの置き場所に渡す。ブラウザのプロセスの終了を待って消すのも、この部品が受け持つ。
- Integration・CLI・MCP サーバーは、この保存先を使わない。
- ガード：`AppDataPathsTests`（製品の値・差し替えが最初に読む前の 1 回だけ効くこと・テストの既定の保存先が「無い」と読めて書くと失敗すること）・`rule:app-data-redirect-in-product`（製品から差し替えを呼ばない・呼ぶのはテストの入口の 1 か所）・`rule:app-data-isolation-fixture`（フィクスチャの登録）。プレビューへの渡し忘れはガードなし。mutation 実証済み。

## EF Core のテストの構成

- テストで DbContext のプロバイダを指定する呼び出し（`UseSqlite(` / `UseSqlServer(` / `UseNpgsql(` / `UseOracle(` / `UseMySQL(`）の直後には、必ず `.IgnoreServiceProviderCacheLimit()` を続ける。置き場は `tests/QuickER.Tests/TestSupport/EfCoreTestOptions.cs`（Integration は Compile のリンクで同じ 1 ファイルを使う）。
- 理由：EF Core は構成が違うたびに内部のサービスプロバイダを作ってプロセス全体でキャッシュし、20 を超えると ManyServiceProvidersCreatedWarning（既定でエラー）で、たまたま 21 個目を作った DbContext を失敗させる。テストはフィクスチャごと（値オブジェクトの翻訳の拡張の型が違う）・プロバイダごとに構成が違うので、全件実行で順序しだいに関係の無いテストが落ちる。製品・生成コードは変えず、テストの構成でこの警告だけを無視する。
- ガード：`SourceRuleTests` の規則 `ef-core-provider-cache-limit`（候補の数の下限 41）と `EfCoreServiceProviderLimitGuardTests`・`rule:ef-core-provider-cache-limit`。テストのソースの全呼び出しの直後にこれが続くこと（括弧の対応を読んで検査）と、内部のサービスプロバイダを 25 個作っても失敗しないこと（インスタンスごとにプロバイダが別になるシングルトンのインターセプター＝`IMaterializationInterceptor` で作る。コマンドのインターセプターでは増えない）を固定する。mutation 実証済み。

## SQLite のテストの DB

- テストが自分で作る同期・実装先の一致・翻訳パリティの SQLite の DB（同期のローカル・サーバー役、BackendParity の SQLite、`TranslatorParityAdoSqliteRuntimeTests`・`TranslatorParityEfCoreSqliteRuntimeTests`）は、接続を `SqliteLightJournal` で開く。
  - `journal_mode=MEMORY`・`synchronous=OFF`：トランザクションごとのジャーナルのファイルの作成・削除と fsync を省く。ロールバックジャーナルのままなので、ロックの意味は既定と同じ。
  - 生成された接続ファクトリを包んで外部キーの既定を保つ。EF Core は `SqliteLightJournal.EfCoreInterceptor`。
  - `SqliteTempDatabase` のスキーマ準備（`ApplyDdlAsync`・`ResetSchemaAsync`）の接続は、`SqliteTempDatabase.Create(lightJournal: true)` で作った DB だけが軽いジャーナルで開く（今は翻訳パリティの 2 つの派生だけ）。ほかの SQLite のテストのスキーマ準備は既定のジャーナルのまま。翻訳パリティは Theory の行ごとにクラスを作り直すので、行ごとに新しい DB へ DDL を当ててシードを入れ、その自動コミットの fsync が行の時間の大半を占める。
- **`PERSIST` にしない**：Windows ではジャーナルのファイルを開いたまま持ち、同じ DB を既定の接続が書き込むとコミットで消せずに `disk I/O error` になる。
- ガード：`SqliteLightJournalTests`（設定・外部キーの既定・既定の接続との混在）。翻訳パリティの行は、派生の static の関数（DB の作り方 `CreateDatabase`・QuickER 版の登録 `BuildRepositoryProvider`・`BuildValueObjectProvider`・EF Core 版の構成 `ConfigureContext`）を呼んで開いた接続を見る。mutation 実証済み。

## Oracle のコンテナの開いたカーソル

- Oracle のフィクスチャ（`tests/QuickER.Tests.Integration/OracleContainerFixture.cs`）の接続文字列（`ConnectionString`・`SystemConnectionString`）は、ODP.NET の文のキャッシュを使わない（`SelfTuning = false`。`Statement Cache Size` の既定は 0）。
  - ODP.NET の既定（`Self Tuning` が true）は、キャッシュの大きさを自動で決め、キャッシュした文 1 つにつきサーバーのカーソルを 1 つ開いたまま持つ。違う文を流したプールのセッションは、上限（`open_cursors`）の約 12 手前まで育って止まる（実測：上限 300 で 287〜288・120 で 108）。
  - そのセッションで同時に開くカーソル（DDL の再帰の SQL・PL/SQL・開いたままのリーダー）が残りを食うと ORA-01000 になる。キャッシュを満たした接続でリーダーを 8 本開いたままリセットのブロックを流すと、決まって落ちる（6 本は通る）。
  - 各テストはスキーマを作り直し、簡易 DSL の総当たり・TranslatorParity は違う文を流すので、キャッシュは消えた表の文のカーソルを持つだけ。`Statement Cache Purge=true` はプールへ戻すときにしか閉じず、同じ接続の中では溜まるので使わない。
- `ResetSchemaAsync` は、スキーマを空にする前に、ユーザー ORACLE の全セッションの `opened cursors current` の最大を SYSTEM の接続で読み、上限の半分を超えていたら、そのセッションの SID と開いている文の上位を名指しして赤にする。
  - 全セッションには、製品の接続文字列（`OracleConnectionStringFactory.Build`）で開く同期の実行器・取込のセッションも入る。製品の接続も文のキャッシュを使わない（`src/QuickER.Provider.Oracle/CLAUDE.md`「文のキャッシュを使わない」）ので、同じしきい値の下に収まる。
  - リセットは Oracle のコレクションの全テストが呼ぶので、溜めたテストの次のテストで、ORA-01000 より手前に決まって見つかる。リセットの後でなく前に見るのは、リセットそのものが ORA-01000 で落ちると名指しが出ないため。
  - しきい値の半分は、文のキャッシュを使わない接続の実測の最大（48）と、キャッシュが育ったセッション（287〜295）の間にある。読み取りは 1 回 1.4 ms 前後で、Oracle のコレクション全体の約 0.3%（600 回のリセットで合計 0.8 秒）。
- ガード：Oracle のコレクションの全テスト（リセットの読み取り）。直した後の 16 クラスの実行で、全セッションの最大は 48（599 回のリセット）。mutation 実証済み：
  - フィクスチャの文のキャッシュを戻すと、`NamedQueryDslConditionFuzzOracleRuntimeTests` の 2 単位目のリセットで赤（187/300・EF Core の SELECT を名指し）。
  - 製品の接続文字列の文のキャッシュを戻すと、`OracleSyncPlanFuzzTests` のリセットで赤（153/300・同期のスクリプトの PL/SQL とセットアップの INSERT を名指し）。

## SQL Server のテストのデータベースの作成

- 実コンテナの SQL Server にテスト用のデータベースを作るときは、`SqlServerContainerFixture.CreateDatabaseAsync`（中身は `tests/QuickER.Tests.Integration/SqlServerDatabaseCreation.cs`）を通す。`CREATE DATABASE` を含む文を直に流さない。前後の文（ある DB を消す・互換性レベルを変える）は別の呼び出しに分ける。
  - ファイルの中身を埋める途中で書き込みに失敗すると、クライアントには 1802（`Some file names listed could not be created. Check related errors.`）だけが届く。原因（17053 と OS のエラー）はサーバーのエラーログにだけ残り、コンテナはテストの終わりに消える。
- 入口は、失敗したときだけ、返ったエラーの全部・エラーログの 17053 の行と終わりの 40 行・データのフォルダの空きと inode と大きさ・メモリ・カーネルとサーバーの版・データベースの数を集めて書く。成功した作成には何も足さない。
  - 元の例外はそのまま投げ直す。例外の型と文を結果として比べるテストがあるので、包まず、文にも足さない。待ち・やり直しも入れない（原因を隠す）。
  - 項目は同時に読み、全部で 15 秒を上限にする。読めない項目は例外の型だけを書いて、ほかの項目を止めない。テストが取り消した作成は記録しない。
  - 項目を集めるのはコンテナごとに 3 件目の失敗まで（`SqlServerDatabaseCreation.FullReports`）で、後は返ったエラーだけを書く。サーバーごと止まると、夜間は 1 つのテストだけで 500 件を超える作成が 2 件ずつ並んで続けて失敗し、1 件に 15 秒ずつ待つとジョブの上限を超える。
  - 書き先は流れているテストの出力。テストの外（フィクスチャの初期化など）と終わったテストからは標準出力へ書く（実行が失敗したとき、`dotnet test` の要約に載る）。xunit の診断のメッセージは、設定しだいで黙って捨てられるので使わない。
  - CI のログは公開されるので、接続文字列とパスワードを伏せ、エラーの `Server`（ホストとポート）は書かない。項目を足すときは、出る値の実物で確かめる。
- ガード：`SourceRuleTests`（規則 `sqlserver-create-database-entry`）・`SqlServerDatabaseCreationTests`（Docker 不要：書き先・項目の失敗・伏せ字・元の例外）・`SqlServerDatabaseCreationContainerTests`（実コンテナ：返ったエラーと全項目・17053 の行・取り消し）。
  - 規則は、文字列の式（連結・補間は 1 つの文にして）を読む。MySQL の文は、名前のバッククォートの引用か、MySQL のフィクスチャにしか無い `ExecuteAsRootAsync` の引数で見分ける。語そのものが変数や補間の穴にある形・`string.Concat` や `StringBuilder` で分けて組む形は拾わない。
