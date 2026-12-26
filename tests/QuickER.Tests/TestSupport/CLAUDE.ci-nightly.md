# TestSupport の詳細：MTP の実行器と CI・夜間の実行

索引は `tests/QuickER.Tests/TestSupport/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## MTP の実行器

- テストは Microsoft.Testing.Platform（MTP）で動かす。`global.json` の `test.runner` が `Microsoft.Testing.Platform`、2 つのテストのプロジェクトが `xunit.v3.mtp-v2` と `UseMicrosoftTestingPlatformRunner`（xunit の入口をこの値で MTP にする）と `OutputType` Exe と `IsTestProject`（以前は Microsoft.NET.Test.Sdk が付けていた印。Stryker.NET はこれでテストのプロジェクトを見分け、無いと初回のテスト実行が 0 件で止まる）を持つ。Microsoft.NET.Test.Sdk・xunit.runner.visualstudio・coverlet.collector（VSTest の部品）は持たない。
  - 混在させない：`dotnet test` を MTP にすると、VSTest のままのプロジェクトは `dotnet test QuickER.slnx` から黙って外れ、件数にも出ない（切り替えのときに実際に Integration が消えた）。
  - Stryker.NET の MTP の実行器もこの形を前提にする（VSTest の実行器は、xunit v3 がテストを別のプロセスで走らせるので変異が効かない）。
- 書き方：絞り込みは VSTest の書式の `--filter` のまま（xunit v3 が MTP でも受ける。`RegenerationRequest.Command` が組む再生成のコマンドも同じ）。VSTest だけのオプション（`--logger`・`--settings`・`--collect`）は MTP の `dotnet test` が受けず、終了コード 5 でテストを 1 件も流さずに止まる。コンソールの詳細は `--output detailed`、TRX は `--report-trx --report-trx-filename <名前>`（Microsoft.Testing.Extensions.TrxReport）、カバレッジは coverlet.MTP の `--coverlet --coverlet-output-format cobertura`。
- 流れたテストが 0 件なら MTP は終了コード 8 で失敗にする（スキップは流れた数に入る）。ワークフロー・スクリプトの `dotnet test` はどれも 0 件にならない絞り込みだけを使い、0 件を許す `--ignore-exit-code 8` は付けない（0 件は絞り込みの誤り）。
- ワークフローは最上位の env に `TESTINGPLATFORM_TELEMETRY_OPTOUT: "1"` を持つ（MTP は既定で利用状況を送る。`dotnet stryker` も中で MTP のテストを流すので同じ）。
- CI の Windows のテストは 3 つのジョブに分ける：build-and-test が QuickER.Tests を（全体のビルドの後・`--no-build`）、integration-tests-windows-sync と integration-tests-windows-rest が Integration を（どちらも Integration の csproj だけをビルドした後・`--no-build`）並走で流す。1 つのジョブで `QuickER.slnx` を流すと 2 つのプロジェクトが同時に始まって 4 コアを取り合い、遅いランナーではジョブの上限 30 分に収まらなかった（2026-11-21）。Integration を 1 つのジョブにしても、遅いランナーでテストの段が 27 分で打ち切られた（2026-11-22・4,300 件中 4,049 件）ので、さらに 2 つに分けた。
  - build-and-test と integration-tests-windows-sync の上限は 45 分（ほかの 3 つのジョブは 30 分）。build-and-test は、ビルド・QuickER.Tests・パッケージの確認を 1 つのジョブで流すので、遅いランナーでは 25〜26 分かかり、テストが全部通った後のパッケージの確認の途中で 30 分の打ち切りになった（2026-12-26・テストの段 22 分）。integration-tests-windows-sync は、成功した main の CI 10 回のうち 4 回で 27〜28 分かかった（2026-12-26 に調べた値。速い回は 10〜18 分）。どちらも、遅いランナーで 40 分に近づいたら、上限を延ばさずにジョブを分ける。
  - Integration は QuickER.Tests を参照せず（共有の部品はソースを Compile のリンクで取り込む）、ほかのプロジェクトの出力も読まない（`QuickER.slnx` はリポジトリの根を探す目印に使うだけ）ので、Integration だけのビルドで流せる。`-TestsOnly` の手順は build-and-test の全体のビルドに入る Integration を使う。
  - 2 つのジョブの絞り込みは同じ 1 つの項の肯定と否定（`FullyQualifiedName~QuickER.Tests.Integration.GeneratedRuntime.Sync` とその `!~`）で、どのテストもちょうど 1 回流れる。テストのクラス・名前空間の名前が変わっても抜けも重なりも出ず、崩れるのは 2 つのジョブの釣り合いだけ。式を変えるときは両方を同時に変える。行列（matrix）にしないのは、ガードが 2 つの式をジョブの本体から読むため。
  - 見込み（2026-11-21〜22 の TRX の和から。ジョブ＝準備＋Integration だけのビルド＋テスト＋保存。テストの段＝和 ÷ 実効の並列度 3.6 か、いちばん長いクラスの直列のどちらか長い方。遅いランナーはテストの時間の和が速いランナーの約 3 倍）：

    | ジョブ | 速いランナー | 遅いランナー（約 3 倍） |
    |---|---|---|
    | integration-tests-windows-sync（肯定） | 約 8.5 分（テスト 5.7 分） | 約 20.5 分（ビルド 3 分＋テスト 17 分） |
    | integration-tests-windows-rest（否定） | 約 8 分（BackendParityRuntimeTests の直列 5.2 分が下限） | 約 19〜22.5 分（BackendParityRuntimeTests の直列 15.6〜19.1 分が下限） |

  - 否定側はクラスの中が直列の BackendParityRuntimeTests の 1 クラスで決まる。BackendParityRuntimeTests の直列が遅いランナーの換算（速いランナーの時間の 3 倍）で 20 分を超えたら、絞り込みでなく Theory を 2 つのクラスに分ける。Integration の 1 つのジョブが上限に近づいたら（同期の側は 40 分・否定の側は 30 分）、もう 1 つ分けるか、Windows で流す集合の線引きを検討する。
- CI の ubuntu の Integration（実 DB・厳格モード）も、integration-tests-linux-sync と integration-tests-linux-rest の 2 つのジョブに分け、どちらも Integration の csproj だけをビルドした後に `--no-build` で並走させる。1 つのジョブでは 23〜27 分かかり、30 分を超えた回があった（2026-12-15）。テストの段は 4 つの枠がほぼ埋まった形（ジョブの 4 回のログで、テストの時間の和 ÷ 幅が 3.84〜3.93）で、時間は和で決まる。
  - 絞り込みは `FullyQualifiedName~.Sync` とその `!~`（名前空間・型・メソッドのどれかの名前が Sync で始まるテスト＝双方向同期の GeneratedRuntime の Sync で始まる型・同期計画の総当たりの Dialects.SyncPlanFuzz の名前空間・Sync で始まるメソッド）。`~` は大文字小文字を区別しないので、ドットを付けずに `Sync` と書くと Async で終わるメソッドまで当たる。Windows と同じ項にしないのは、実 DB の時間の大きい同期計画の総当たりを同期の側へ寄せないと、否定の側が 15〜16 分残って釣り合わないため。式を変えるときは両方を同時に変える。
  - 同期の側へは、Windows では否定の側に入るクラスが移る（Dialects.SyncPlanFuzz の名前空間の全部・`EngineFingerprintDriftTests` と `MatrixAxisGuardTests` の Sync で始まるメソッド・`OracleSqlPlusScriptIntegrationTests` の 1 つのメソッド）。どれも結果を同じプロセスのほかのテストと共有しない（静的な表は読むだけ・照合と網羅の計数は 1 つのテストのメソッドの中で閉じる・同期のモデルの直結の結果の使い回し `SyncModelDirectRuns` を使うのは同期の側のクラスだけ・アセンブリのフィクスチャは SQLite の一時フォルダの片付けだけ）ので、クラスやメソッドが分け目をまたいでよい。ほかのテストの結果を同じプロセスで集めるテストを足すときは、集める側と集められる側を同じ側に置く。
  - どちらのジョブもすべての種類のコンテナを起動しうる（同期の側にも Oracle・MySQL・PostgreSQL の同期計画の総当たりがある）。コレクションの始める順は `ContainerCollectionOrderer` のままで、そのジョブに無いコレクションは飛ばされる。
  - 見込み（2026-12 の main の push のログのテストの時間から、テストの段＝和 ÷ 3.9 か最長のコンテナのコレクションの直列の長い方、ジョブ＝それに準備・ビルド・起動の約 3.5 分を足したもの）：遅かった回（9302ec05・1 ジョブで 26 分 57 秒）で同期の側が約 15.0 分・否定の側が約 15.3 分、a14fbf2d（26 分 9 秒）で約 15.7 分・約 14.9 分。CI のランナーのばらつきがあるので、push の後の 3 回以上のジョブの時間で確かめる。1 つのジョブが 30 分に近づいたら、項を変えるか 3 つに分ける。
  - どのジョブも TRX を書き（`--report-trx --results-directory "${{ runner.temp }}/test-results"`）、`if: always()` の成果物（build-and-test-trx・integration-tests-windows-sync-trx・integration-tests-windows-rest-trx・integration-tests-linux-sync-trx・integration-tests-linux-rest-trx）に 14 日残す。MTP のコンソールは表示名だけなので、テストのクラスごとの時間は TRX の完全修飾名で読む（Integration の方言の派生は表示名が同じなので、コンソールからはクラスへ戻せない）。TRX のファイル名は指定しない（アセンブリ名_TFM_アーキテクチャ.trx）。
  - ガード：`WorkflowGuardTests.TestStep_KeepsTestResultsAsArtifacts`（ジョブごとの行）・`WorkflowGuardTests.WindowsTestStep_PutsTempFilesOnRunnerTemp`（ジョブごとの行）・`WorkflowGuardTests.TestProjects_RunInWindowsJobsAndIntegrationAlsoOnStrictLinux`（テストのプロジェクトは照合の行 `test-projects-run-on-mtp` と同じ関数で集め、Windows の全件のテストの手順が流すプロジェクトに Integration の裏返しの対を 1 回と数えて足し、多重集合で比べる＝足りない・2 回流す・`QuickER.slnx` に戻す、のどれでも赤。Windows と ubuntu のそれぞれで、Integration を絞り込みつきで流すのが 2 つのジョブで 1 つずつであること・2 つの式が同じ項の肯定と否定であること〔片方の項を変える・`!~` を `~` にする・片方のジョブを消す、のどれでも赤〕・2 つのジョブがビルドの後に `--no-build` で流すこと〔同じ関数 `AssertIntegrationSplit`〕、build-and-test が Integration を流さないこと・ubuntu に絞り込みの無い Integration の手順が無いこと・ubuntu の 2 つのジョブがどちらも `QUICKER_REQUIRE_DOCKER: "1"` で流すこと・成果物の名前が重ならないことも見る）・`WorkflowGuardTests.SampleSteps_DoNotRebuild`（ジョブごとのビルドは build-and-test の `QuickER.slnx` と、Integration の 4 つのジョブの Integration の 1 回ずつ）。
- ガード：`ParityTests`（行 `test-projects-run-on-mtp`・`workflow-test-commands-use-mtp-options`・`workflow-test-telemetry-opt-out`）・`parity:test-projects-run-on-mtp`・`parity:workflow-test-commands-use-mtp-options`・`parity:workflow-test-telemetry-opt-out`。3 行とも一時的に壊して赤になることを確かめた（Integration の `UseMicrosoftTestingPlatformRunner` を false・ci.yml に `--logger`・env の消去）。

## 夜間の深い実行

- `.github/workflows/nightly.yml`：トリガーは schedule の `0 18 * * *`（日本時間 3:00）と workflow_dispatch だけ。`permissions: contents: read`。前の実行は取り消さずに待つ。
  - 3 ジョブとも `timeout-minutes: 60`。ubuntu の 2 つ（integration-nightly-dsl・integration-nightly-rest）が `QuickER.Tests.Integration`（厳格モード）を、windows の unit-nightly が `QuickER.Tests`（TEMP / TMP はランナーの一時領域）を、`QUICKER_ENGINE_PROFILE=nightly` で流す。絞り込みは unit-nightly が `NightlyEngine=true`、Integration の 2 つが `NightlyEngine=true&FullyQualifiedName~NamedQueryDslConditionFuzz` とその裏返し（`!~`）で、どのテストもちょうど 1 回流れる。式を変えるときは両方を同時に変える（2 つの式は 1 つの項からテストの側で組み立てて照合する）。
  - アクションは ci.yml か release.yml と同じ commit SHA で固定する。
  - schedule は既定のブランチでだけ動き、リポジトリに 60 日間活動が無いと GitHub が止める。
  - 普段の CI（ci.yml）は変えない。
- テストの結果は TRX で残す：どのジョブのテストの手順も、コンソールの詳細（`--output detailed`）に加えて `--report-trx --report-trx-filename <ジョブ名>.trx`（MTP の TrxReport 拡張。テストの出力は各結果の StdOut に入り、VSTest の logger の TRX と同じ形。xunit の `--report-xunit-trx` は出力を TextMessages に分けて書くので使わない）と `--results-directory "${{ runner.temp }}/nightly-results"` を持つ。続く `if: always()` の `actions/upload-artifact` が、ジョブごとに別の名前（`integration-nightly-dsl-trx` / `integration-nightly-rest-trx` / `unit-nightly-trx`）で `retention-days: 14` の成果物として保存する（失敗した夜にも残す）。
  - コンソールのログに出ないテストの出力（`ITestOutputHelper` に書く網羅の要約・夜間なら埋まる組・種の数の警告）と、方言の派生ごとの時間（同期計画の総当たり・名前の DDL の往復の派生は同じ表示名なので、TRX のクラス名で見分ける）はこれで読む。
  - ガード：`WorkflowGuardTests.Nightly_JobsKeepTestResultsAsArtifacts`（TRX とコンソールの引数・結果のフォルダ・保存の手順が 1 つ・`if: always()`・path・保持日数・名前の重複なし）と `ParityTests`（行 `nightly-actions-pinned-like-other-workflows`）。
- 夜間の種の数は各エンジンの `SeedSettings` の第 3 引数（`NightlyCount`＝普段の数以上・普段の種を先頭に含む）に置く。ここに表は持たない。
- 時間の予算：3 ジョブとも 50 分未満を目安にし、`timeout-minutes: 60` は上げずに仕事を減らすか並べ方を変える。
  - unit-nightly は `DslConditionFuzzTests` がほぼ全部の時間を占める。種の段の族の単位を間引く（「簡易 DSL の総当たり」）。
  - Integration の夜間は、1 つのジョブでは 53.5 分（2026-11-22・テストの段 50.6 分）と目安を超えたので、簡易 DSL の総当たり（4 クラス）とそれ以外の 2 つのジョブに分けた。分けた後の 3 夜の実測（2026-11-24・25・ea3fe701。段＝TRX の最初の開始から最後の終了まで・ジョブ＝段＋準備とビルド約 3 分。2 回目は速いランナーで、ほかの夜の約 0.65 倍）：
    - unit-nightly：段 40.0・38.6・22.7 分（ジョブ 44.1・42.8・25.5 分）。DslConditionFuzzTests が 36.7・35.3・20.7 分。
    - integration-nightly-dsl：段 23.5・15.3・21.8 分（ジョブ 26.3・18.1・24.3 分）。4 方言のクラスが別々のコンテナのコレクションで 4 枠に同時に入り（0〜1 分で始まる）、PostgreSQL（23.4・15.3・21.5 分）と、0.3〜1.0 分遅れて始まる Oracle（22.5・15.1・20.8 分）が終わりを決める。
    - integration-nightly-rest：段 21.1・13.1・20.8 分（ジョブ 24.1・16.0・23.7 分）・テストの時間の和 76.4・48.9・75.2 分。遅い夜のコレクションの直列は SQL Server 18.1 分（うち SyncSupportRemoteAdoSqlServerRuntimeTests 12.6 分）・SQL Server の 2 つ目 15.2 分・MySQL 8.9 分・Oracle 6.4 分。段の終わりは後ろへ回ったコンテナでない BackendParityRuntimeTests（7.2 分）が決め、和 ÷ 4 との差は約 2 分。
    - 3 夜の後に rest の夜間の種を増やした（同期のモデルの転送 100＋広い世界 20 → 200＋40・直結のエンジンの端末 400＋80 → 1200＋240・小さい塊の組 60 → 240・Oracle の同期計画の総当たり 120 → 300）。増やした後の 4 夜の実測（2026-11-26・27・28・28 の 2 回目。run 45737451130・45923358909〔種 555 で赤＝区切り e で直した〕・46092133274・46201734044。3・4 回目は 1・2 回目より約 1.2 倍遅いランナー）：
      - integration-nightly-rest：段 24.1・24.4・29.9・28.5 分（ジョブ 27.3・27.5・33.1・31.8 分）・テストの時間の和 89.9・89.6・109.3・106.4 分。コレクションの直列は SQL Server 24.0・23.3・27.0・28.5 分（うち SyncSupportRemoteAdoSqlServerRuntimeTests 18.9・18.0・21.1・22.2 分）・SQL Server の 2 つ目 18.0・17.6・21.6・21.4 分・Oracle の同期計画の総当たり 5.6・5.5・8.1・6.0 分。段の終わりは SQL Server のコレクション（SyncSupportRemoteAdoSqlServerRuntimeTests）が決め、和 ÷ 4 との差は 1〜3 分。
      - 増やす前の見込み（遅い夜で段 約 29〜30 分・ジョブ約 33 分・和 約 98 分・SQL Server の直列 約 23.3 分・Oracle 約 12.7 分）に比べ、遅い夜の段とジョブは見込みどおり、和は約 10 分・SQL Server の直列は約 4〜5 分長く、Oracle は見込みの約半分だった。速いランナーの夜の段（24 分）は見込みの換算（約 20 分）より長い。
      - 同じ 4 夜の unit-nightly のジョブ 34.3・43.1・35.2・34.9 分・integration-nightly-dsl のジョブ 25.0・19.8・23.6・17.7 分（どれも目安の 50 分の内）。
  - しきい値：integration-nightly-rest のテストの段（TRX の最初の開始から最後の終了まで）が速いランナーの換算（遅いランナーの値は 1.5 で割る）で 40 分を超えたら、SyncSupportRemoteAdoSqlServerRuntimeTests を 2 つのクラスに分ける。Integration の夜間の 1 つのジョブが 50 分に近づいたら、もう 1 つ分けるか、夜間に流す集合の線引きを検討する。
  - Integration の夜間の各ジョブは xunit が同時に流すコレクションの数（`maxParallelThreads`＝CPU の数・CI は 4）で詰め方が決まる。xunit v3 の既定（Collections・Conservative）は、コレクションが枠を取ってから最後のテストが終わるまで枠を持ち、枠を待つコレクションをコレクションの順の宣言の順に並べる。
  - `ContainerCollectionOrderer`（Integration の直下・`[assembly: TestCollectionOrderer]`）が、コンテナのコレクションを夜間の実測の長い順（1 つのジョブだった頃の値で SQL Server・Oracle・MySQL・SQL Server の 2 つ目・SQL Server の簡易 DSL・PostgreSQL・PostGIS）に先頭へ置き、残りは xunit の既定の順のまま。2 つのジョブに分けた後は、どちらのジョブも先頭の 4 つのコレクションが同時に始まり、順で終わりが変わらないので、順はそのままにしている（3 夜の実測で、どちらのジョブも先頭の 4 つが 0〜1 分で始まった。種を増やした後も、rest で長い 2 つの SQL Server のコレクションは先頭の 4 つに入る）。既定の順だけだと、コンテナ 1 つで直列に流れる SQL Server のコレクションが後ろに並んだとき、それがジョブの終わりを決める。普段の CI と手元の Integration も同じ順で流れる。
  - SQL Server のテストは 2 つのコレクション（`SqlServerContainerCollection`・`SqlServerSecondContainerCollection`）に、測った時間で分けて別々のコンテナで流す（普段の時間を釣り合わせ、夜間に重い実 SQL Server の同期のモデルと HTTP 越しの実 SQL Server を別々に置く。中身は `SqlServerSecondContainerCollection` の remarks）。1 つのコレクションだった間は、開発機の Docker の部分で SQL Server だけが 15 分直列に流れ（ほかは 5.5 分で終わる）、夜間は SQL Server だけで 49 分だった（2026-11-21 の測定）。分けた後の夜間の 3 夜（2026-11-24・25）は、`SqlServerContainerCollection` が 12.5〜18.1 分・`SqlServerSecondContainerCollection` が 10.1〜15.2 分。CI は同時に 4 コレクションまで（4 vCPU）なので、分けた後の夜間は仕事の総量を 4 枠に詰めた下限で止まる。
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
- ガード：`SeedSourceTests`（目印の判定と `Resolve` の検査）・`KnownFailureSetTests.NightlyOnlyRandomEntry_NotObservedOnlyAtNightlyDefaultCount`・`CoverageCounterTests` の夜間の 4 件・`SyncPlanFuzzRunnerGuardTests`（Integration・Docker 不要）・`WorkflowGuardTests` の `Nightly_*` 6 件・`ParityTests`（行 `nightly-actions-pinned-like-other-workflows`・`nightly-jobs`・`nightly-job-test-commands`・`nightly-job-engine-profile`）・`parity:nightly-jobs`・`parity:nightly-job-test-commands`・`parity:nightly-job-engine-profile`。`SchemaNamesTests` の目印の付け忘れも `SeedSource` が拾う。mutation 実証済み。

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
