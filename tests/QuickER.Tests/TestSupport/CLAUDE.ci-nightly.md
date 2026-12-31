# TestSupport の詳細：MTP の実行器と CI・夜間の実行

索引は `tests/QuickER.Tests/TestSupport/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## MTP の実行器

- テストは Microsoft.Testing.Platform（MTP）で動かす。`global.json` の `test.runner` が `Microsoft.Testing.Platform`、2 つのテストのプロジェクトが `xunit.v3.mtp-v2` と `UseMicrosoftTestingPlatformRunner`（xunit の入口をこの値で MTP にする）と `OutputType` Exe と `IsTestProject`（以前は Microsoft.NET.Test.Sdk が付けていた印。Stryker.NET はこれでテストのプロジェクトを見分け、無いと初回のテスト実行が 0 件で止まる）を持つ。Microsoft.NET.Test.Sdk・xunit.runner.visualstudio・coverlet.collector（VSTest の部品）は持たない。
  - 混在させない：`dotnet test` を MTP にすると、VSTest のままのプロジェクトは `dotnet test QuickER.slnx` から黙って外れ、件数にも出ない（切り替えのときに実際に Integration が消えた）。
  - Stryker.NET の MTP の実行器もこの形を前提にする（VSTest の実行器は、xunit v3 がテストを別のプロセスで走らせるので変異が効かない）。
- 書き方：絞り込みは VSTest の書式の `--filter` のまま（xunit v3 が MTP でも受ける。`RegenerationRequest.Command` が組む再生成のコマンドも同じ）。VSTest だけのオプション（`--logger`・`--settings`・`--collect`）は MTP の `dotnet test` が受けず、終了コード 5 でテストを 1 件も流さずに止まる。コンソールの詳細は `--output detailed`、TRX は `--report-trx --report-trx-filename <名前>`（Microsoft.Testing.Extensions.TrxReport）、カバレッジは coverlet.MTP の `--coverlet --coverlet-output-format cobertura`。
- 流れたテストが 0 件なら MTP は終了コード 8 で失敗にする（スキップは流れた数に入る）。ワークフロー・スクリプトの `dotnet test` はどれも 0 件にならない絞り込みだけを使い、0 件を許す `--ignore-exit-code 8` は付けない（0 件は絞り込みの誤り）。
- ワークフローは最上位の env に `TESTINGPLATFORM_TELEMETRY_OPTOUT: "1"` を持つ（MTP は既定で利用状況を送る。`dotnet stryker` も中で MTP のテストを流すので同じ）。
- CI のテストは 9 つのジョブに分けて並走させる（Windows の 6 つでどのテストも 1 回、厳格の ubuntu の 3 つで Integration をもう 1 回）。1 つのジョブで `QuickER.slnx` を流すと 2 つのプロジェクトが 4 コアを取り合い、プロジェクトごとのジョブでも遅いランナーで上限に近づくため。

    | ジョブ | ビルド | 絞り込み（`FullyQualifiedName` は略） | 上限 | 所要（最小〜最大・中央） |
    |---|---|---|---|---|
    | build-and-test | `QuickER.slnx` | `!~QuickER.Tests.CodeGen.` | 45 分 | 12.6〜18.8 分・16.1 分 |
    | unit-tests-codegen-names | QuickER.Tests | `~QuickER.Tests.CodeGen.` かつ `~.FixedNames.` | 45 分 | 15.9〜25.1 分・19.4 分 |
    | unit-tests-codegen-rest | QuickER.Tests | `~QuickER.Tests.CodeGen.` かつ `!~.FixedNames.` | 45 分 | 16.1〜20.7 分・17.8 分 |
    | integration-tests-windows-sync-remote | Integration | `~QuickER.Tests.Integration.GeneratedRuntime.Sync` かつ `~SyncSupportRemote` | 30 分 | 7.3〜8.8 分・7.8 分 |
    | integration-tests-windows-sync-rest | Integration | `~QuickER.Tests.Integration.GeneratedRuntime.Sync` かつ `!~SyncSupportRemote` | 45 分 | 9.2〜19.3 分・12.8 分 |
    | integration-tests-windows-rest | Integration | `!~QuickER.Tests.Integration.GeneratedRuntime.Sync` | 30 分 | 9.8〜17.8 分・14.4 分 |
    | integration-tests-linux-sync | Integration | `~.Sync` | 30 分 | 13.7〜19.1 分・17.1 分 |
    | integration-tests-linux-parity | Integration | `!~.Sync` かつ `~Parity` | 30 分 | 11.2〜17.6 分・14.0 分 |
    | integration-tests-linux-rest | Integration | `!~.Sync` かつ `!~Parity` | 30 分 | 13.1〜17.1 分・15.9 分 |

  - 所要は、ジョブの始まりから終わりまでの実測。コード生成の 2 行は分けた後の 3 回（2026-12-30・31）、ほかの行は 2026-12-28〜30 の main の CI 7 回。コード生成の 2 つは、どちらに遅いランナーが当たるかで長いほうが入れ替わる。
  - コード生成を分けたのは、名前の総当たりが 80 件から 596 件に増え、遅いランナーで 1 つのジョブが 39.6 分になって上限の 45 分に近づいたため。
  - 上限は、遅い回の所要の約 1.5 倍を収める値。遅いランナーで 40 分（上限 30 分のジョブは 25 分）に近づいたら、上限を延ばさずにジョブを分ける。次に分けるときの下限は 1 クラスの直列で、integration-tests-windows-sync-rest は `SyncSupportAdoSqliteEngineRuntimeTests` の直列で決まる（絞り込みでは縮まないので、クラスを分ける）。
  - 絞り込みの形：同じ項の肯定と否定で 2 つに分け、片方の側をまた別の項の肯定と否定で分ける入れ子だけを使う。テストのクラス・名前空間の名前が変わっても抜けも重なりも出ず、崩れるのは釣り合いだけ。式を変えるときは、その項を持つジョブを全部同時に変える。行列（matrix）にしないのは、ガードが式をジョブの本体から読むため。
  - `~` は大文字小文字を区別しない。ドットを付けずに `Sync` と書くと Async で終わるメソッドまで当たるので、ubuntu の項は `.Sync` と書く（名前空間・型・メソッドのどれかの名前が Sync で始まるテスト）。Windows と同じ項にしないのは、実 DB の時間の大きい同期計画の総当たり（Dialects.SyncPlanFuzz の名前空間）を同期の側へ寄せて釣り合わせるため。
  - 1 つのクラスのメソッドが分け目をまたぐことがある（`EngineFingerprintDriftTests`・`MatrixAxisGuardTests`・`OracleSqlPlusScriptIntegrationTests`）。どれも結果を同じプロセスのほかのテストと共有しないので、またいでよい。ほかのテストの結果を同じプロセスで集めるテストを足すときは、集める側と集められる側を同じ側に置く（同期のモデルの直結の結果の使い回し `SyncModelDirectRuns` を使うのは同期の側のクラスだけ）。
  - ビルドはジョブが流すプロジェクトだけにする。Integration は QuickER.Tests を参照せず（共有の部品はソースを Compile のリンクで取り込む）、ほかのプロジェクトの出力も読まない。QuickER.Tests のコード生成のテストも、ほかのプロジェクトの出力を読まない（読むテスト＝MCP サーバーを起動するテストなどは build-and-test の側）。`-TestsOnly` の手順は build-and-test の全体のビルドに入る Integration を使う。
  - ubuntu のどのジョブもすべての種類のコンテナを起動しうる。コレクションの始める順は `ContainerCollectionOrderer` のままで、そのジョブに無いコレクションは飛ばされる。
  - 表のジョブは `if:`・`needs:`・`continue-on-error:` を持たず、ビルドとテストの手順も `if:`・`continue-on-error:` を持たない（結果の保存の `if: always()` は要る）。止めても失敗を許しても絞り込みの式は変わらず、ほかのジョブの緑に紛れて気づけないため。
  - どのジョブも TRX を書き（`--report-trx --results-directory "${{ runner.temp }}/test-results"`）、`if: always()` の成果物（ジョブの名前に `-trx` を付けた名前）に 14 日残す。MTP のコンソールは表示名だけなので、テストのクラスごとの時間は TRX の完全修飾名で読む（Integration の方言の派生は表示名が同じなので、コンソールからはクラスへ戻せない）。TRX のファイル名は指定しない（アセンブリ名_TFM_アーキテクチャ.trx）。
  - ガード：`WorkflowGuardTests.TestProjects_RunOnceOnWindowsAndIntegrationAlsoOnStrictLinux`（ci.yml の全部のジョブの `dotnet test` を集め〔`WorkflowTestFilters.Calls`。外すのは単発の数えの 1 つだけで、ジョブ・OS・対象・式の全文の一致で決める〕、OS とプロジェクトの組ごとに、式の集まりが全部のテストをちょうど 1 回ずつ流す形かを見る〔`WorkflowTestFilters.FindProblem`〕。ジョブの一覧・ビルドの対象・`--no-build`・ubuntu の厳格モード・成果物の名前の重なりも見る）・`WorkflowGuardTests.TestJobs_RunUnconditionallyAndFailOnErrors`・`WorkflowGuardTests.TestStep_KeepsTestResultsAsArtifacts`・`WorkflowGuardTests.WindowsTestStep_PutsTempFilesOnRunnerTemp`（どれもジョブごとの行）・`WorkflowGuardTests.SampleSteps_DoNotRebuild`・`ParityTests`（判定の自己検査の行 `ci-test-filters-cover-probe`・`ci-test-filters-calls-probe`）・`parity:ci-test-filters-cover-probe`・`parity:ci-test-filters-calls-probe`。ci.yml と判定の関数を 1 か所ずつ壊して赤になることを確かめた。
- ガード：`ParityTests`（行 `test-projects-run-on-mtp`・`workflow-test-commands-use-mtp-options`・`workflow-test-telemetry-opt-out`）・`parity:test-projects-run-on-mtp`・`parity:workflow-test-commands-use-mtp-options`・`parity:workflow-test-telemetry-opt-out`。3 行とも一時的に壊して赤になることを確かめた（Integration の `UseMicrosoftTestingPlatformRunner` を false・ci.yml に `--logger`・env の消去）。

## 夜間の深い実行

- `.github/workflows/nightly.yml`：トリガーは schedule の `0 18 * * *`（日本時間 3:00）と workflow_dispatch だけ。`permissions: contents: read`。前の実行は取り消さずに待つ。
  - 5 ジョブとも `timeout-minutes: 60`。ubuntu の 3 つ（integration-nightly-dsl・integration-nightly-sync・integration-nightly-rest）が `QuickER.Tests.Integration`（厳格モード）を、windows の 2 つ（unit-nightly-dsl・unit-nightly-rest）が `QuickER.Tests`（TEMP / TMP はランナーの一時領域）を、`QUICKER_ENGINE_PROFILE=nightly` で流す。絞り込みはどれも `NightlyEngine=true` で始め、続けて下の「時間の予算」の表の項で分ける。形は ci.yml と同じ入れ子（同じ項の肯定と否定。「MTP の実行器」）で、どのテストもちょうど 1 回流れる。式を変えるときは、その項を持つジョブと、テストの側の表 `WorkflowGuardTests.NightlyJobs` を同時に変える。
  - ジョブは `if:`・`needs:`・`continue-on-error:` を持たず、テストの手順も `if:`・`continue-on-error:` を持たない（結果の保存の `if: always()` は要る。理由は ci.yml のジョブと同じ）。
  - アクションは ci.yml か release.yml と同じ commit SHA で固定する。
  - schedule は既定のブランチでだけ動き、リポジトリに 60 日間活動が無いと GitHub が止める。
  - 普段の CI（ci.yml）は変えない。
- テストの結果は TRX で残す：どのジョブのテストの手順も、コンソールの詳細（`--output detailed`）に加えて `--report-trx --report-trx-filename <ジョブ名>.trx`（MTP の TrxReport 拡張。テストの出力は各結果の StdOut に入り、VSTest の logger の TRX と同じ形。xunit の `--report-xunit-trx` は出力を TextMessages に分けて書くので使わない）と `--results-directory "${{ runner.temp }}/nightly-results"` を持つ。続く `if: always()` の `actions/upload-artifact` が、ジョブごとに別の名前（`integration-nightly-dsl-trx` / `integration-nightly-sync-trx` / `integration-nightly-rest-trx` / `unit-nightly-dsl-trx` / `unit-nightly-rest-trx`）で `retention-days: 14` の成果物として保存する（失敗した夜にも残す）。
  - コンソールのログに出ないテストの出力（`ITestOutputHelper` に書く網羅の要約・夜間なら埋まる組・種の数の警告）と、方言の派生ごとの時間（同期計画の総当たり・名前の DDL の往復の派生は同じ表示名なので、TRX のクラス名で見分ける）はこれで読む。
  - ガード：`WorkflowGuardTests.Nightly_JobsKeepTestResultsAsArtifacts`（TRX とコンソールの引数・結果のフォルダ・保存の手順が 1 つ・`if: always()`・path・保持日数・名前の重複なし）と `ParityTests`（行 `nightly-actions-pinned-like-other-workflows`）。
- 夜間の種の数は各エンジンの `SeedSettings` の第 3 引数（`NightlyCount`＝普段の数以上・普段の種を先頭に含む）に置く。ここに表は持たない。
- 時間の予算：5 ジョブとも 50 分未満を目安にし、`timeout-minutes: 60` は上げずに仕事を減らすか並べ方を変える。

    | ジョブ | 絞り込み（`NightlyEngine=true` の続き・`FullyQualifiedName` は略） | 2026-12-29 23:15 UTC の夜 | 2026-12-30 23:24 UTC の夜 |
    |---|---|---|---|
    | integration-nightly-dsl | `~NamedQueryDslConditionFuzz` | 20.4 分 | 28.8 分 |
    | integration-nightly-sync | `!~NamedQueryDslConditionFuzz` かつ `~.Sync` | 34.0 分 | 29.3 分 |
    | integration-nightly-rest | `!~NamedQueryDslConditionFuzz` かつ `!~.Sync` | 22.8 分 | 22.3 分 |
    | unit-nightly-dsl | `~DslConditionFuzz` | 見込み 約 42 分 | 見込み 約 43 分 |
    | unit-nightly-rest | `!~DslConditionFuzz` | 見込み 約 21 分 | 見込み 約 27 分 |

  - 値はジョブの始まりから終わりまで。見込みの 2 行のほかは実測。見込みは、1 つのジョブで流していた同じ夜（実測 52.0 分と 53.9 分）のログから、その側のテストが始まってから終わるまでの時間に準備とビルドの約 4.6 分を足したもので、分けて CPU の取り合いが減る分は入れていない。分けた後の 3 夜以上の実測で置き換える。
  - integration-nightly-rest を分けたのは、同期も流していた 2026-12-29 01:36 UTC の夜が 53.6 分（実測）になり、上限の 60 分に近づいたため。2 日前は同じ件数と種の数で 40.3 分（実測）で、差はほぼランナーの遅さと読む。
  - `.Sync` で分けるのは、増え続ける同期計画の総当たりと同期のモデルを、グラフ保存・条件の言い換えと別のジョブに置き、遅い夜に 27.8 分直列に流れる SQL Server のコレクションを 20.9 分と 6.9 分に分けるため（その夜のログからの計算）。
  - どれかのジョブが 50 分に近づいたら、上限を延ばさずに分ける。同期の側は `~.Dialects.`（同期計画の総当たり）と `!~.Dialects.`（同期のモデル）で分けられる。
  - しきい値：integration-nightly-sync のテストの段（TRX の最初の開始から最後の終了まで）が速いランナーの換算（遅いランナーの値は 1.5 で割る）で 40 分を超えたら、SyncSupportRemoteAdoSqlServerRuntimeTests を 2 つのクラスに分ける。
  - QuickER.Tests を `DslConditionFuzzTests` とそれ以外に分けたのは、2 夜続けて 52〜54 分になり、上限に近づいたため。総当たりは 1 つのメソッドで 37〜38 分を占め、まとめるとほかのテストに 4 つの枠を取られて 9〜10 分後に始まる。
  - unit-nightly-dsl はテストが 1 本なので、絞り込みではこれ以上分けられない。50 分に近づいたら、種の段の族の単位の間引き（「簡易 DSL の総当たり」）を増やすか、メソッドを方言（SQLite と MySQL）で分ける。
  - Integration の夜間の各ジョブは xunit が同時に流すコレクションの数（`maxParallelThreads`＝CPU の数・CI は 4）で詰め方が決まる。xunit v3 の既定（Collections・Conservative）は、コレクションが枠を取ってから最後のテストが終わるまで枠を持ち、枠を待つコレクションをコレクションの順の宣言の順に並べる。
  - `ContainerCollectionOrderer`（Integration の直下・`[assembly: TestCollectionOrderer]`）が、コンテナのコレクションを夜間の実測の長い順（1 つのジョブだった頃の値で SQL Server・Oracle・MySQL・SQL Server の 2 つ目・SQL Server の簡易 DSL・PostgreSQL・PostGIS）に先頭へ置き、残りは xunit の既定の順のまま。ジョブを分けた後も、順はそのままにしている（どのジョブも、そこに流れるコレクションの先頭の 4 つが同時に始まり、長い 2 つの SQL Server のコレクションはその 4 つに入る）。既定の順だけだと、コンテナ 1 つで直列に流れる SQL Server のコレクションが後ろに並んだとき、それがジョブの終わりを決める。普段の CI と手元の Integration も同じ順で流れる。
  - SQL Server のテストは 2 つのコレクション（`SqlServerContainerCollection`・`SqlServerSecondContainerCollection`）に、測った時間で分けて別々のコンテナで流す（普段の時間を釣り合わせ、夜間に重い実 SQL Server の同期のモデルと HTTP 越しの実 SQL Server を別々に置く。中身は `SqlServerSecondContainerCollection` の remarks）。1 つのコレクションだった間は、開発機の Docker の部分で SQL Server だけが 15 分直列に流れ（ほかは 5.5 分で終わる）、夜間は SQL Server だけで 49 分だった（2026-11-21 の測定）。2026-12-29 01:36 UTC の夜の直列は、`SqlServerContainerCollection` が 27.8 分・`SqlServerSecondContainerCollection` が 22.2 分（ログからの計算）。CI は同時に 4 コレクションまで（4 vCPU）なので、分けた後の夜間は仕事の総量を 4 枠に詰めた下限で止まる。
  - SQL Server のコンテナはどれも `MSSQL_MEMORY_LIMIT_MB=2048`（Linux 版の最小）で起動する（`SqlServerContainerFixture`）。付けないと SQL Server は VM の 80% までを使ってよく、SQL Server のコンテナが 3 つ同時に動く最初の数分に開発機の WSL2 の VM（上限 10 GB）を取り合う。
  - コンテナのコレクション（`CollectionDefinition` を持ち `ICollectionFixture` を実装するクラス）を足したら `ContainerCollectionOrderer.Order` に載せる。ガード：`parity:integration-container-collections-ordered`（載せ漏れ・コンテナのコレクションでない型・重複を名指しする。mutation 実証済み）。
- 選び漏れを防ぐ：`SeedSource.Resolve` は、プロセスの環境変数で種を決めるとき、いま走っているテストが `[Trait("NightlyEngine", "true")]`（夜間に流す）か `"false"`（種を使うが夜間に流さない・理由のコメントを添える）の**ちょうど一方**を宣言していなければ、テストの名前と直し方を書いた `XunitException` で赤にする（`NightlyEngineTrait`。テストの外と、環境の読み取りを差し替えた呼び出しでは検査しない）。
  - どのテストが種を使うかを人が一覧で持たないので、補助を経由する使い方も拾える。種の指紋のドリフトテストを別のカルチャで流し直す `CultureInvariantGenerationTests.DriftTests_PassUnderCulture` の付け忘れも、これで見つかった（`"false"` と理由を付けた）。
- 網羅しない組の夜間の扱い：`CoverageReport.AssertGaps` は、夜間の既定の種の数では「一覧にあるのに網羅した組」を赤にせず、「夜間なら埋まる組」としてテストの出力へ書く（普段の既定の種の数では欠けるので一覧に残す）。一覧に無い欠けは夜間でも赤。
- 既知の失敗の夜間の扱い：乱数の項目の `KnownReproduction` で、夜間に見つけた失敗は `NightlySeeds` で載せる（普段の CI では「起きない」を数えない）。
  夜間の実行で見つけた同期計画の総当たりの失敗は `SyncPlanFuzzKnownFailures` に載せる（中身はその一覧のコメント）。
- 同期計画の総当たりの表明 1b（失敗の後に制約が消えていない）の規則 1〜5（`SyncPlanFuzzRunner.FailedSyncConstraintLosses`）、注 `warned-alter-foreign-key-exempt:{own-failure|collateral}`、違反の文の `(rule n; warned=…; dropped-before-failure=…)`、規則を固定する `SyncPlanFuzzOracleTests`（DB なし・1 規則 1 行の表）は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「表明 1b の規則」を参照する。
  1 種の処理の予期しない例外を `seed threw:` として記録して次の種へ進める `SyncPlanFuzzRunner.RunGuardedAsync`（例外でテストごと止まると、それより前の種の違反が隠れる。取り消しは止める）も `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「1 種の例外」を参照する。
- 同期計画の総当たりは、必須の形の表明と網羅しない組の照合を普段の既定の種の数が 50 以上の方言で行う（5 方言とも 50 以上。普段の種に出ない形は形の種で足す。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「照合のまとめ方」）。必須の形の表明は、流す種の数が普段の既定の数以上のときだけ行う（夜間の数は既定以上なので表明する。網も同じ）。既知の失敗の照合と必須の形の表明は両方を集めて 1 つの失敗にする（どちらかの赤がもう一方を隠さない）。失敗した種の警告の内訳と「失敗を予告しない種類の警告しか無いのに失敗した種」は出力する（測るだけ）。
- ガード：`SeedSourceTests`（目印の判定と `Resolve` の検査）・`KnownFailureSetTests.NightlyOnlyRandomEntry_NotObservedOnlyAtNightlyDefaultCount`・`CoverageCounterTests` の夜間の 4 件・`SyncPlanFuzzRunnerGuardTests`（Integration・Docker 不要）・`WorkflowGuardTests` の `Nightly_*` 8 件（漏れと重なりは `WorkflowGuardTests.Nightly_JobsRunEachEngineOnce`・条件で止めないことは `WorkflowGuardTests.Nightly_JobsRunUnconditionallyAndFailOnErrors`）・`ParityTests`（行 `nightly-actions-pinned-like-other-workflows`・`nightly-jobs`・`nightly-job-test-commands`・`nightly-job-engine-profile`）・`parity:nightly-jobs`・`parity:nightly-job-test-commands`・`parity:nightly-job-engine-profile`。`SchemaNamesTests` の目印の付け忘れも `SeedSource` が拾う。mutation 実証済み。

## 単発のテストの報告

単発のテストの増え方を CI で見える化する（P4-5）。赤にしない。

- 単発のテスト：`tests/QuickER.Tests` と `tests/QuickER.Tests.Integration` の C# のソース（`bin` / `obj` を除く）のうち、影響の地図のどの守りのテストのソースにも入らないファイルの `[Fact]` / `[Theory]` のメソッド（数えるのは `OneOffTestCensus`）。
  - 守りのテストのソースは地図と同じ関数で決める：`ImpactMapSources.Protections` の各守り（Integration の守りは写し `protection-registry.json`）を `ImpactMapSources.ExpandPartials` で広げたもの。写しを作らない。
  - テストの土台の自己検査（`ImpactMapSources.ScenarioTableExemptions`＝表の型・変異テストの要約・この報告の自己検査と入口）は数えない。
  - メソッドで数える（Theory のケースは数えない＝ビルドだけで決まる数）。属性の名前の最後の部分が Fact・FactAttribute・Theory・TheoryAttribute のメソッドを、条件コンパイルのどの分岐も読んで数える（コメント・文字列の中の綴りは数えない）。
  - 数の大半は単発になる（2026-11 で単発 3,380・守りのソースのメソッド 268）。エンジンは少ないメソッドに多くの行を載せるため。見るのは合計でなく増減。
  - 漏れる例：エンジンのソースのファイルへ足した手書きの `[Fact]` は、ファイルごと守りのソースなので数えない。入りすぎる例：テストの土台の自己検査（TestSupport 直下）・生成フィクスチャのドリフトテスト・Integration の「共通基底＋派生」のランタイムテスト・Docs のガードは数える（地図の守りの外なので、地図へ載せれば減る）。
- CI：ci.yml の build-and-test が、ビルドの後・テストの前に 3 つの手順を持つ。
  - 基点の数を `actions/cache/restore` で戻す（パス `${{ runner.temp }}/oneoff-tests`・鍵 `oneoff-tests-<基点>`）。基点は PR が向き先の先端（`github.event.pull_request.base.sha`＝チェックアウトしたマージのコミットの第 1 親なので、比べると PR の変更だけになる）、main への push が直前のコミット（`github.event.before`）。
  - 入口 `OneOffTestCensusTests.WriteSummary_FromEnvironment` を `dotnet test --no-build --filter` で呼ぶ（環境変数 `QUICKER_ONEOFF_DIR`・`QUICKER_ONEOFF_COMMIT`・`QUICKER_ONEOFF_BASE_COMMIT`。無ければ何もしない＝普段の実行では 1 件の合格）。基点の `census.json` と比べた報告を Step Summary と `summary.md` に書き、今回の数で `census.json` を置き換える。
  - main への push のときだけ `actions/cache/save`（鍵 `oneoff-tests-<このコミット>`）。PR の数は main から読めないので残さない。
- 報告の順：比べた基点 → 増えたファイル（基点・今回・増減。上限 20 で残りは件数）と増えたフォルダ（`tests/{プロジェクト}/{直下のフォルダ}`）→ 減ったファイルとフォルダ → 合計（Fact / Theory・守りのソースのメソッド・増減）。
- 基点の数が無いとき：キャッシュは 7 日使われないと消え、そのコミットで CI が走らないこともある（paths-ignore）。戻しは前置きの鍵 `oneoff-tests-` でいちばん新しい数を戻し、報告は「近似（比べたコミット）」と書く。それも無ければ「なし」と書いて合計だけを出す。
- 赤にしない：入口は数で表明しない（大きく増えても報告するだけ）。赤になるのは数えられないとき（地図を作れない・ソースを読めない・基点の JSON が壊れている）だけで、手順に `continue-on-error` を付けない。
- 時間：手元（24 論理コア）で手順 1 つ 24 秒前後（`dotnet test` の起動と探索が 12 秒・数えが 12 秒）。
- ガード：`WorkflowGuardTests.OneOffTests_ReportedWithoutFailingOnCounts`（手順の順・入口の絞り込み・環境変数・戻しと保存のパスと鍵・保存は push だけ・同じ版の SHA 固定・`continue-on-error` と `--ignore-exit-code` が無い）と `OneOffTestCensusTests` の決まった形の行（Fact / Theory の数え方・両プロジェクト・部分ファイルとフォルダの宣言・条件コンパイル・bin / obj と数えないファイル・増えたものを合計より先に書く・近似の基点・基点なし・大きく増えても報告だけ＝行 `oneoff-report-large-increase-only-reports`）。数え方を壊すと赤になることを確かめた（`TheoryAttribute` を読まない・守りのソースを単発に数える・壊れた基点の JSON で入口が赤）。
