using System.IO;
using System.Text.RegularExpressions;
using QuickER.Tests.Docs;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：Workflow（GitHub Actions のワークフローと、正本の値・ほかのワークフロー・同じファイルの値）</summary>
internal static partial class ParityRows
{
    /// <summary>40 桁の commit SHA とバージョンコメントで固定した uses の値</summary>
    private static readonly Regex PinnedAction = new(
        @"^[\w.-]+/[\w.-]+@[0-9a-f]{40} # v\S+$",
        RegexOptions.CultureInvariant
    );

    private static IEnumerable<ParityRow> Workflow() =>
        [
            new(
                "nightly-actions-pinned-like-other-workflows",
                "nightly.yml のアクションは、ci.yml か release.yml と同じ 40 桁の commit SHA・同じバージョンコメントで固定する"
                    + "（正本は ci.yml・release.yml の uses のうち SHA とバージョンコメントで固定した値。タグは上流の付け替えで"
                    + "実行内容が黙って差し替わり、ほかのワークフローと同じ行なら Dependabot の更新もまとめて来る）",
                ParityCompare.CopyWithinCanon,
                () =>
                    [
                        .. WorkflowGuardTests
                            .UsesLines(WorkflowGuardTests.ReadWorkflow("ci.yml"))
                            .Concat(
                                WorkflowGuardTests.UsesLines(
                                    WorkflowGuardTests.ReadWorkflow("release.yml")
                                )
                            )
                            .Where(line => PinnedAction.IsMatch(line)),
                    ],
                () =>
                    NonEmpty(
                        WorkflowGuardTests.UsesLines(
                            WorkflowGuardTests.ReadWorkflow("nightly.yml")
                        ),
                        "nightly.yml から uses を読み取れなかった"
                    )
            ),
            new(
                "nightly-jobs",
                "nightly.yml のジョブは、テストの側の NightlyJobs の 3 つ（Integration の裏返しの絞り込みの 2 つと QuickER.Tests）だけ",
                ParityCompare.Multiset,
                () => [.. WorkflowGuardTests.NightlyJobs.Keys],
                () => [.. NightlyWorkflowJobs().Keys]
            ),
            new(
                "nightly-job-test-commands",
                "nightly.yml の各ジョブの dotnet test の手順（ちょうど 1 つ）は、そのジョブのプロジェクトの NightlyEngine の目印の"
                    + "テストだけを流す（絞り込みが消えるとエンジン以外の全テストが流れて時間の上限を超える）。Integration の 2 つのジョブの"
                    + "絞り込みは同じ 1 つの項の肯定と否定（片方を変えると、テストが流れないか 2 回流れる）",
                ParityCompare.Multiset,
                () =>
                    [
                        .. WorkflowGuardTests.NightlyJobs.Select(job =>
                            $"{job.Key}: dotnet test {job.Value.Project} --filter \"{job.Value.Filter}\""
                        ),
                    ],
                () =>
                    [
                        .. NightlyWorkflowJobs()
                            .SelectMany(job =>
                                Regex
                                    .Matches(
                                        WorkflowGuardTests.NightlyTestStep(job.Value),
                                        @"dotnet test \S+ --filter ""[^""\r\n]*"""
                                    )
                                    .Select(match => $"{job.Key}: {match.Value}")
                            ),
                    ]
            ),
            new(
                "nightly-job-engine-profile",
                $"nightly.yml の各ジョブの dotnet test の手順は {SeedSource.ProfileVariable} を {SeedSource.NightlyValue} にする"
                    + "（プロファイルが消えると普段の種の数で流れ、夜間に何も深く流さないのに緑になる）",
                ParityCompare.Multiset,
                () =>
                    [
                        .. WorkflowGuardTests.NightlyJobs.Keys.Select(job =>
                            $"{job}: {SeedSource.ProfileVariable}={SeedSource.NightlyValue}"
                        ),
                    ],
                () =>
                    [
                        .. NightlyWorkflowJobs()
                            .SelectMany(job =>
                                Regex
                                    .Matches(
                                        WorkflowGuardTests.NightlyTestStep(job.Value),
                                        $@"(?m)^\s+{SeedSource.ProfileVariable}: (?<value>[^\r\n]*)$"
                                    )
                                    .Select(match =>
                                        $"{job.Key}: {SeedSource.ProfileVariable}={match.Groups["value"].Value}"
                                    )
                            ),
                    ]
            ),
            new(
                "release-vpk-version",
                "release.yml が入れる vpk の版（ちょうど 1 つ）は Directory.Packages.props の Velopack の版と同じ"
                    + "（食い違うと配布物の形式とアプリ内の自動更新の仕組みが合わなくなり得て、リリース後まで分からない）",
                ParityCompare.Sequence,
                () =>
                {
                    var velopack = Regex.Match(
                        File.ReadAllText(
                            Path.Combine(WorkflowGuardTests.Root, "Directory.Packages.props")
                        ),
                        @"<PackageVersion\s+Include=""Velopack""\s+Version=""(?<version>[^""]+)""\s*/>"
                    );

                    return velopack.Success
                        ? [velopack.Groups["version"].Value]
                        : throw new InvalidOperationException(
                            "Directory.Packages.props に Velopack の版が無い"
                        );
                },
                () =>
                    [
                        .. Regex
                            .Matches(
                                WorkflowGuardTests.ReadWorkflow("release.yml"),
                                @"dotnet tool install --global vpk --version (?<version>\S+)"
                            )
                            .Select(match => match.Groups["version"].Value),
                    ]
            ),
            VpkPackRuntime("release-vpk-pack-runtime", ".github/workflows/release.yml"),
            VpkPackRuntime("pack-velopack-vpk-pack-runtime", "scripts/pack-velopack.ps1"),
            new(
                "test-projects-run-on-mtp",
                $"global.json の test.runner とすべてのテストのプロジェクト（xunit v3 を参照する csproj）は {MtpRunner} に"
                    + "そろえる（混在すると dotnet test QuickER.slnx が VSTest のプロジェクトを黙って飛ばし、件数にも出ないまま緑になる。"
                    + "Stryker.NET の MTP の実行器もこの形を前提にし、IsTestProject の印でテストのプロジェクトを見分ける）",
                ParityCompare.Multiset,
                () => [.. TestRunnerTargets().Select(target => $"{target}: {MtpRunner}")],
                () =>
                    [
                        $"global.json: {GlobalJsonTestRunner()}",
                        .. TestProjectFiles()
                            .Select(path =>
                                $"{RelativeToRoot(path)}: {TestProjectRunner(File.ReadAllText(path))}"
                            ),
                    ]
            )
            {
                MinimumCanon = 3,
            },
            new(
                "test-project-files-skip-build-leftovers",
                "自己検査の行：照合の行 test-projects-run-on-mtp が本物のテストのプロジェクトを集める関数そのものを、一時フォルダに書いた"
                    + "合成の木で確かめる（正本と写しを比べる行ではない。正本は合成の木で集めるべきプロジェクト）。集め方は src と同じ規則"
                    + "（フォルダごとに {フォルダ}/{フォルダ}.csproj を 1 つ・bin / obj の下を読まない）で、同じフォルダの WPF のビルドの"
                    + "一時のプロジェクト（*_wpftmp.csproj）と obj の下の csproj を拾うと、ビルドの残りをそろえるべきテストのプロジェクトに数え、"
                    + "中身が違えば偽の赤になる。xunit を参照しないプロジェクトはテストのプロジェクトではない",
                ParityCompare.Sequence,
                () => ["tests/QuickER.Probe.Tests/QuickER.Probe.Tests.csproj"],
                ProbeTestProjectFiles
            ),
            new(
                "workflow-test-commands-use-mtp-options",
                "ワークフローの dotnet test の行は VSTest だけのオプション（--logger・--settings・--collect）を持たない"
                    + "（MTP の dotnet test はそれを受けず、終了コード 5 でテストを 1 件も流さずに止まる）",
                ParityCompare.Multiset,
                () => WorkflowTestCommands(),
                () =>
                    [.. WorkflowTestCommands().Where(command => !VstestOnlyOption.IsMatch(command))]
            ),
            new(
                "workflow-test-telemetry-opt-out",
                $"dotnet test か変異テストの起動スクリプト（中の Stryker が MTP のテストを流す）を流すワークフローは最上位の env に {TelemetryOptOut}: \"1\" を持つ"
                    + "（MTP は既定で利用状況を送る。CI から送らない）",
                ParityCompare.Multiset,
                () =>
                    NonEmpty(
                        [
                            .. WorkflowFiles()
                                .Where(file =>
                                    WorkflowGuardTests.ReadWorkflow(file) is var body
                                    && (
                                        body.Contains("dotnet test", StringComparison.Ordinal)
                                        || body.Contains(
                                            "run-mutation.ps1",
                                            StringComparison.Ordinal
                                        )
                                    )
                                )
                                .Select(file => $"{file}: \"1\""),
                        ],
                        "dotnet test か変異テストの起動スクリプトを流すワークフローが見つからない"
                    ),
                () =>
                    [
                        .. WorkflowFiles()
                            .SelectMany(file =>
                                WorkflowGuardTests
                                    .TopLevelBlock(WorkflowGuardTests.ReadWorkflow(file), "env")
                                    .Select(line =>
                                        Regex.Match(
                                            line,
                                            $@"^  {TelemetryOptOut}: (?<value>""[^""]*"")\s*$"
                                        )
                                    )
                                    .Where(match => match.Success)
                                    .Select(match => $"{file}: {match.Groups["value"].Value}")
                            ),
                    ]
            ),
            new(
                "mutation-actions-pinned-like-other-workflows",
                "mutation.yml のアクションのうち ci.yml か release.yml も使うものは、それと同じ 40 桁の commit SHA・同じバージョンコメントで固定する"
                    + "（nightly.yml と同じ理由。ほかのワークフローと同じ行なら Dependabot の更新もまとめて来る）",
                ParityCompare.CopyWithinCanon,
                () =>
                    [
                        .. WorkflowGuardTests
                            .UsesLines(WorkflowGuardTests.ReadWorkflow("ci.yml"))
                            .Concat(
                                WorkflowGuardTests.UsesLines(
                                    WorkflowGuardTests.ReadWorkflow("release.yml")
                                )
                            )
                            .Where(line => PinnedActionWithPath.IsMatch(line)),
                    ],
                () =>
                    NonEmpty(
                        [
                            .. WorkflowGuardTests
                                .UsesLines(WorkflowGuardTests.ReadWorkflow("mutation.yml"))
                                .Where(line =>
                                    OtherWorkflowActions().Contains(ActionRepository(line))
                                ),
                        ],
                        "mutation.yml から ci.yml か release.yml も使うアクションの uses を読み取れなかった"
                    )
            ),
            new(
                "mutation-actions-pinned-by-sha",
                "mutation.yml のアクションは、ほかのワークフローが使わないもの（actions/cache の restore / save）も含めて 40 桁の commit SHA と"
                    + "バージョンコメントで固定する（タグは上流の付け替えで実行内容が黙って差し替わる）",
                ParityCompare.Multiset,
                () =>
                    NonEmpty(
                        WorkflowGuardTests.UsesLines(
                            WorkflowGuardTests.ReadWorkflow("mutation.yml")
                        ),
                        "mutation.yml から uses を読み取れなかった"
                    ),
                () =>
                    [
                        .. WorkflowGuardTests
                            .UsesLines(WorkflowGuardTests.ReadWorkflow("mutation.yml"))
                            .Where(line => PinnedActionWithPath.IsMatch(line)),
                    ]
            ),
            new(
                "mutation-targets-match-stryker-configs",
                "mutation.yml の範囲を決める手順の一覧（毎晩と週 1 回の和）は、stryker の設定のファイル（拡張子を除いた名前）のうち"
                    + "休止中でないものとちょうど 1 回ずつ一致する（設定を足して一覧に載せ忘れると、その範囲は夜間に一度も流れない。一覧にあって"
                    + "設定が無いと、その行列の行だけが設定の誤りで毎回赤になる）。休止中の範囲（PausedStrykerTargets・理由つき）は、設定のファイルが"
                    + "実在し、一覧には無い（「休止: 名前」の形で両方の側に入れて比べる。一覧へ戻したのに休止の一覧に残した名前・存在しない名前・"
                    + "具体的でない理由は食い違いになる）",
                ParityCompare.Multiset,
                () =>
                    [
                        .. StrykerConfigFiles()
                            .Select(file => Path.GetFileNameWithoutExtension(file))
                            .Select(name =>
                                PausedStrykerTargets.ContainsKey(name) ? $"休止: {name}" : name
                            ),
                    ],
                () =>
                {
                    var listed = NonEmpty(
                        [
                            .. Regex
                                .Matches(
                                    WorkflowGuardTests.ReadWorkflow("mutation.yml"),
                                    @"(?m)^\s+(?:nightly|weekly)='(?<list>[^'\r\n]*)'\s*$"
                                )
                                .SelectMany(match =>
                                    Regex
                                        .Matches(match.Groups["list"].Value, @"""(?<name>[^""]+)""")
                                        .Select(name => name.Groups["name"].Value)
                                ),
                        ],
                        "mutation.yml の範囲の一覧（nightly='…'・weekly='…'）を読み取れなかった"
                    );

                    return
                    [
                        .. listed,
                        .. PausedStrykerTargets
                            .Where(pair =>
                                !listed.Contains(pair.Key)
                                && !FactorInventoryGuard.IsVagueReason(pair.Value.Trim())
                            )
                            .Select(pair => $"休止: {pair.Key}"),
                    ];
                }
            ),
            new(
                "stryker-tests-only-solution-projects",
                $"Stryker のテストだけのソリューション（{StrykerSolution}）は src の全プロジェクトと QuickER.Tests・偽の app-server の"
                    + "ちょうど 1 回ずつを持つ（Stryker は変異させるプロジェクトをソリューションから探すので、src に足したプロジェクトを"
                    + "載せ忘れると、そのプロジェクトの夜間の変異テストが設定の誤りで止まる）。"
                    + $"2 本目（{StrykerSolutionWithIntegration}・起動スクリプトの表が同期の計画の 2 つの範囲に使う）は、それに Integration を足したもの。"
                    + "パスはどれも ../ で始める（起動スクリプトが先頭の ../ を外した写しをルートに作って Stryker へ渡す）",
                ParityCompare.Multiset,
                () =>
                {
                    string[] projects =
                    [
                        .. SourceFiles
                            .ProjectFiles(WorkflowGuardTests.Root, "src")
                            .Select(path => "../" + RelativeToRoot(path)),
                        "../tests/QuickER.Tests/QuickER.Tests.csproj",
                        "../tests/QuickER.Tests.FakeCodexAppServer/QuickER.Tests.FakeCodexAppServer.csproj",
                    ];

                    return
                    [
                        .. projects.Select(path => $"{StrykerSolution}: {path}"),
                        .. projects
                            .Append(
                                "../tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj"
                            )
                            .Select(path => $"{StrykerSolutionWithIntegration}: {path}"),
                    ];
                },
                () =>
                    NonEmpty(
                        [
                            .. new[] { StrykerSolution, StrykerSolutionWithIntegration }.SelectMany(
                                solution =>
                                    System
                                        .Xml.Linq.XDocument.Load(
                                            Path.Combine(WorkflowGuardTests.Root, solution)
                                        )
                                        .Descendants("Project")
                                        .Select(project =>
                                            $"{solution}: {(string?)project.Attribute("Path") ?? ""}"
                                        )
                            ),
                        ],
                        $"{StrykerSolution} からプロジェクトを読み取れなかった"
                    )
            )
            {
                MinimumCanon = 60,
            },
            new(
                "stryker-mutate-globs-match-files",
                "stryker の設定の mutate のファイルの指定（**/ で始まる後ろの一致と、! を付けたファイル単位の除外）は、どれも設定の project の src のフォルダの"
                    + "手で書いたソースのちょうど 1 つ以上に当たる（ファイルを改名・移動すると、夜間の変異テストが黙ってそのファイルを流さなくなる。"
                    + "範囲の除外や文字の位置はコンパイルの後に印を付けるだけで Safe Mode を避けられないので使わない）",
                ParityCompare.Multiset,
                () =>
                    [
                        .. StrykerConfigFiles()
                            .SelectMany(file =>
                                StrykerMutate(file).Select(pattern => $"{file}: {pattern}")
                            ),
                    ],
                () =>
                    [
                        .. StrykerConfigFiles()
                            .SelectMany(file =>
                                StrykerMutate(file)
                                    .Where(pattern => MutateGlobMatches(file, pattern))
                                    .Select(pattern => $"{file}: {pattern}")
                            ),
                    ]
            ),
            new(
                "stryker-mutate-scopes-cover-each-file-once",
                "毎晩・週 1 回に流す stryker の設定（休止中を除く）が変異させる project の src のフォルダの手で書いたソースを、"
                    + "その project の設定（休止中の範囲も含む）の mutate の範囲がちょうど 1 回ずつ覆う（範囲を割ったときに漏れたファイルは夜間に"
                    + "一度も変異させず、2 つの範囲に入れたファイルは同じ変異を 2 回数えて要約の数が水増しになる。休止していない範囲が残る project の"
                    + "休止中の範囲は、休止しただけのファイルを漏れにしないために数える。project ごと休止した範囲は正本に入らないので数えない）",
                ParityCompare.Multiset,
                () => [.. ActiveStrykerProjectFolders().SelectMany(ProjectSourceFiles)],
                () =>
                    [
                        .. StrykerConfigFiles()
                            .Where(file =>
                                ActiveStrykerProjectFolders()
                                    .Contains(StrykerProjectFolder(file), StringComparer.Ordinal)
                            )
                            .SelectMany(file =>
                            {
                                var inScope = StrykerMutateScope.FromConfigFile(
                                    Path.Combine(WorkflowGuardTests.Root, "stryker", file)
                                );

                                return ProjectSourceFiles(StrykerProjectFolder(file))
                                    .Where(inScope);
                            }),
                    ]
            )
            {
                // いまの変異させる project は Model（16 ファイル）と Provider（59 ファイル）。読み取りが外れて正本が減ったら赤にする
                MinimumCanon = 70,
            },
            new(
                "stryker-sync-planner-files-run-with-integration",
                $"src/QuickER.Provider/Sync/ の手で書いたソースと直下の同期の計画の入口と文脈（SyncPlanner.cs・SyncPlanContext.cs）は、どれも stryker の設定の mutate の範囲に 1 つ以上入り、入る範囲の全部を起動スクリプトの表"
                    + $"（scripts/run-mutation.ps1 の $targetSettings・表に無い範囲は {StrykerSolution}）が {StrykerSolutionWithIntegration} で流す"
                    + "（同期の計画の変異を殺すテストの多くは Integration の同期計画の総当たり・期待の行にあるので、テストだけのソリューションの範囲"
                    + "〔provider-rest-main は **/*.cs から同期の計画の範囲の列挙を ! で外す形で、載せ忘れたファイルが黙って入る〕に置くと、"
                    + "殺せる変異が生き残りとして数えられる）",
                ParityCompare.Set,
                () => [.. SyncPlannerSourceFiles()],
                () =>
                {
                    var solutions = MutationScriptTargetSolutions();
                    var scopes = StrykerConfigFiles()
                        .Where(file => StrykerProjectFolder(file) == SyncPlannerProjectFolder)
                        .Select(file =>
                            (
                                Solution: solutions.GetValueOrDefault(
                                    Path.GetFileNameWithoutExtension(file),
                                    StrykerSolution
                                ),
                                InScope: StrykerMutateScope.FromConfigFile(
                                    Path.Combine(WorkflowGuardTests.Root, "stryker", file)
                                )
                            )
                        )
                        .ToList();

                    return
                    [
                        .. SyncPlannerSourceFiles()
                            .Where(path =>
                            {
                                var covering = scopes.Where(scope => scope.InScope(path)).ToList();

                                return covering.Count > 0
                                    && covering.All(scope =>
                                        scope.Solution == StrykerSolutionWithIntegration
                                    );
                            }),
                    ];
                }
            )
            {
                // いまの Sync/ の手で書いたソースは 81 ファイルと直下の 2 ファイル。読み取りが外れて正本が減ったら赤にする
                MinimumCanon = 80,
            },
            new(
                "stryker-configs-report-only",
                "stryker の設定は、どれも MTP の実行器を使い（ソリューションは設定では読まれないので、起動スクリプト scripts/run-mutation.ps1 が -s で渡す）、点数では赤にせず（thresholds.break が 0）、"
                    + "初回のテストの失敗では止める（変異テストの結果は報告するだけ。赤になるのは Stryker が動かなかったときだけ）",
                ParityCompare.Multiset,
                () =>
                    NonEmpty(
                        [
                            .. StrykerConfigFiles()
                                .Select(file =>
                                    $"{file}: test-runner=mtp, break=0, break-on-initial-test-failure=True"
                                ),
                        ],
                        "stryker の設定のファイルが無い"
                    ),
                () =>
                    [
                        .. StrykerConfigFiles()
                            .Select(file =>
                            {
                                var config = StrykerConfig(file);

                                return $"{file}: test-runner={Text(config, "test-runner")}, "
                                    + $"break={(config.TryGetProperty("thresholds", out var thresholds) ? Text(thresholds, "break") : "")}, "
                                    + $"break-on-initial-test-failure={Text(config, "break-on-initial-test-failure")}";
                            }),
                    ]
            ),
            new(
                "stryker-docker-fixtures-honor-skip",
                "Integration の Testcontainers のコンテナを作るフィクスチャ（Testcontainers を using し IAsyncLifetime を実装するクラス）は、"
                    + "どれもコンテナを起動する前に DockerRequirement.SkipReason(nameof(自分のクラス)) を呼ぶ（変異テストの起動スクリプトが"
                    + "QUICKER_SKIP_DOCKER=1 を立てた範囲で、Docker の要らないテストだけを決まって流すため。呼ばないフィクスチャがあると、"
                    + "Docker の動く手元では実 DB の総当たりが変異ごとに流れて範囲が何時間も延びる）",
                ParityCompare.Set,
                () =>
                    NonEmpty(
                        [.. DockerFixtures().Select(fixture => fixture.Name)],
                        "Integration に Testcontainers のフィクスチャが無い"
                    ),
                () =>
                    [
                        .. DockerFixtures()
                            .Where(fixture =>
                            {
                                var skip = fixture.Source.IndexOf(
                                    $"DockerRequirement.SkipReason(nameof({fixture.Name}))",
                                    StringComparison.Ordinal
                                );
                                var start = fixture.Source.IndexOf(
                                    ".StartAsync(",
                                    StringComparison.Ordinal
                                );

                                return skip >= 0 && (start < 0 || skip < start);
                            })
                            .Select(fixture => fixture.Name),
                    ]
            )
            {
                // いまのフィクスチャは 5 つ（MySql・Oracle・PostGis・PostgreSql・SqlServer）。拾い方が外れて正本が減ったら赤にする
                MinimumCanon = 5,
            },
            new(
                "mutation-script-variables-match-test-constants",
                "変異テストの起動スクリプト（scripts/run-mutation.ps1）が範囲ごとの表で立てる・外す QUICKER_ の環境変数の名前は、"
                    + "Integration のテストが読む定数（DockerRequirement の SkipVariableName・VariableName、同期計画の総当たりと能力の組の網の"
                    + "SeedCountVariable）と一致する（綴りが食い違うと、変数は立つが誰も読まず、Docker の総当たりや既定の数の種が黙って流れる）",
                ParityCompare.Set,
                () =>
                    [
                        IntegrationConstant("DockerRequirement.cs", "SkipVariableName"),
                        IntegrationConstant("DockerRequirement.cs", "VariableName"),
                        IntegrationConstant(
                            "Dialects/SyncPlanFuzz/SyncPlanFuzzTestsBase.cs",
                            "SeedCountVariable"
                        ),
                        IntegrationConstant(
                            "Dialects/SyncPlanFuzz/SyncPlanCapabilityNet.cs",
                            "SeedCountVariable"
                        ),
                    ],
                () =>
                    NonEmpty(
                        [
                            .. Regex
                                .Matches(
                                    File.ReadAllText(
                                        Path.Combine(
                                            WorkflowGuardTests.Root,
                                            "scripts",
                                            "run-mutation.ps1"
                                        )
                                    ),
                                    @"\bQUICKER_[A-Z_]+\b"
                                )
                                .Select(match => match.Value),
                        ],
                        "run-mutation.ps1 から QUICKER_ の環境変数を読み取れなかった"
                    )
            ),
            new(
                "mutation-script-test-namespaces-exist",
                "変異テストの起動スクリプト（scripts/run-mutation.ps1）の表が流すテストを絞る名前空間（TestNamespaces・末尾の * は前方一致）は、"
                    + "どれも tests/ のテストのソース（[Fact] か [Theory] を持つファイル）が宣言する名前空間に当たる（名前空間を改名・移動すると、"
                    + "Stryker はそのテストを発見しなくなり、ほかの名前空間のテストだけで流れて変異を殺すテストが黙って減る）",
                ParityCompare.Set,
                () =>
                    NonEmpty(
                        MutationScriptTestNamespaces(),
                        "run-mutation.ps1 の表から TestNamespaces を読み取れなかった"
                    ),
                () =>
                {
                    var declared = TestSourceNamespaces();

                    return
                    [
                        .. MutationScriptTestNamespaces()
                            .Where(pattern =>
                                declared.Any(name =>
                                    pattern.EndsWith('*')
                                        ? name.StartsWith(pattern[..^1], StringComparison.Ordinal)
                                        : name == pattern
                                )
                            ),
                    ];
                }
            )
            {
                // いまの名前空間は表の並びで 39 個（同期の計画の 2 個・Model の 11 個・Provider の 6 つの範囲の 26 個。範囲をまたいだ重なりも数える）。
                // 読み取りが外れて正本が減ったら赤にする
                MinimumCanon = 39,
            },
            new(
                "mutation-script-excluded-test-classes-exist",
                "変異テストの起動スクリプト（scripts/run-mutation.ps1）の表が名前空間で絞ったテストから除くクラス（ExcludedTestClasses・名前空間つきの完全名）は、"
                    + "どれも tests/ のテストのソース（[Fact] か [Theory] を持つファイル）が宣言するクラスに当たる（クラスを改名・移動・分割すると、"
                    + "除外が黙って効かなくなり、除いたはずのテストが 1 件ずつのカバレッジの取得に戻って範囲が延びる）",
                ParityCompare.Set,
                () =>
                    NonEmpty(
                        MutationScriptTableList("ExcludedTestClasses"),
                        "run-mutation.ps1 の表から ExcludedTestClasses を読み取れなかった"
                    ),
                () =>
                {
                    var declared = TestSourceClasses();

                    return
                    [
                        .. MutationScriptTableList("ExcludedTestClasses").Where(declared.Contains),
                    ];
                }
            )
            {
                // いまの除くクラスは表の並びで 12 個（Model の 1 個と Provider の 6 つの範囲の 11 個。どれも方言の表の 3 つのどれか）。
                // 読み取りが外れて正本が減ったら赤にする
                MinimumCanon = 12,
            },
            new(
                "mutation-static-initialization-scope-matches-stryker",
                "登録簿の静的な初期化のガード（StaticInitializationTests・StaticInitializationIntegrationTests）が数える変異させる範囲"
                    + "（StaticInitializationProbe.MutatedAssemblies）は、休止中でない stryker の設定の project と同じ（休止中の範囲を再開すると"
                    + "その project が範囲に入り、表の静的な初期化がその project の関数を呼ぶ形をガードが数え始める。照らさないと、再開した範囲の"
                    + "変異の結果が表の毒で回ごとに動く）",
                ParityCompare.Set,
                () => [.. ActiveStrykerProjectFolders().Select(folder => folder["src/".Length..])],
                () => [.. StaticInitializationProbe.MutatedAssemblies]
            ),
        ];

    /// <summary>
    /// 変異テストの起動スクリプトの表の TestNamespaces（流すテストを絞る名前空間）の値（表の行の順。範囲ごとの設定が複数あれば全部）
    /// </summary>
    private static IReadOnlyList<string> MutationScriptTestNamespaces() =>
        MutationScriptTableList("TestNamespaces");

    /// <summary>
    /// 変異テストの起動スクリプトの表の、文字列の並びの鍵（<c>鍵 = @( … )</c>・並びは複数行でもよい）の値（表の行の順。範囲ごとの設定が複数あれば全部）
    /// </summary>
    private static IReadOnlyList<string> MutationScriptTableList(string key) =>
        [
            .. Regex
                .Matches(
                    File.ReadAllText(
                        Path.Combine(WorkflowGuardTests.Root, "scripts", "run-mutation.ps1")
                    ),
                    $@"(?m)^\s*{key} = @\((?<list>[^)]*)\)"
                )
                .SelectMany(match =>
                    Regex
                        .Matches(match.Groups["list"].Value, @"'(?<name>[^']+)'")
                        .Select(name => name.Groups["name"].Value)
                ),
        ];

    /// <summary>同期の計画の範囲を決める project の src のフォルダ（リポジトリの根からの相対・区切りは /）</summary>
    private const string SyncPlannerProjectFolder = "src/QuickER.Provider";

    /// <summary>
    /// project の直下に置いた同期の計画のファイル（入口 <c>SyncPlanner.cs</c> と文脈 <c>SyncPlanContext.cs</c>。リポジトリの根からの相対・区切りは /）
    /// </summary>
    /// <remarks>
    /// <para>直下のほかの Sync で始まるファイル（<c>SyncPlan.cs</c>・<c>SyncScriptBuilderBase.cs</c> など）は残りの範囲（テストだけのソリューション）に置いているので、ここに並べない（Integration で流す範囲へ移すときは、範囲の設定と一緒にこの並びへ足す）。直下に新しい計画のファイルを足すときは、この並びに足す。</para>
    /// </remarks>
    private static readonly string[] SyncPlannerRootFiles =
    [
        SyncPlannerProjectFolder + "/SyncPlanner.cs",
        SyncPlannerProjectFolder + "/SyncPlanContext.cs",
    ];

    /// <summary>
    /// 同期の計画の手で書いた C# のソース（src/QuickER.Provider/Sync/ の下の全部と直下の <see cref="SyncPlannerRootFiles"/>。リポジトリの根からの相対・区切りは /）
    /// </summary>
    /// <remarks>
    /// <para>直下の並びのファイルが無ければ例外にする（改名で黙って正本から外れないようにする）。</para>
    /// </remarks>
    private static IEnumerable<string> SyncPlannerSourceFiles()
    {
        var sources = ProjectSourceFiles(SyncPlannerProjectFolder).ToList();
        var missing = SyncPlannerRootFiles
            .Where(file => !sources.Contains(file, StringComparer.Ordinal))
            .ToList();

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"同期の計画の直下のファイルが無い：{string.Join("・", missing)}"
            );
        }

        return sources.Where(path =>
            path.StartsWith(SyncPlannerProjectFolder + "/Sync/", StringComparison.Ordinal)
            || SyncPlannerRootFiles.Contains(path, StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// 変異テストの起動スクリプトの表 $targetSettings の範囲 → ソリューション（リポジトリの根からの相対パス）。
    /// 表の値は同じスクリプトの変数（$名前 = @{ … Solution = '…' … }）で、変数の Solution を読む
    /// </summary>
    /// <remarks>
    /// 表の行・変数・Solution のどれかを読めなければ例外にする（読み取りが外れて全部の範囲がテストだけのソリューションに見えると、行が別の理由で赤になる）。
    /// </remarks>
    private static IReadOnlyDictionary<string, string> MutationScriptTargetSolutions()
    {
        var script = File.ReadAllText(
            Path.Combine(WorkflowGuardTests.Root, "scripts", "run-mutation.ps1")
        );
        var variables = Regex
            .Matches(script, @"(?ms)^\$(?<name>\w+) = @\{(?<body>.*?)^\}")
            .ToDictionary(
                match => match.Groups["name"].Value,
                match => match.Groups["body"].Value,
                StringComparer.Ordinal
            );
        var table =
            variables.GetValueOrDefault("targetSettings")
            ?? throw new InvalidOperationException("run-mutation.ps1 に表 $targetSettings が無い");
        var rows = Regex.Matches(table, @"'(?<target>[^']+)' = \$(?<variable>\w+)");

        if (rows.Count == 0)
        {
            throw new InvalidOperationException(
                "run-mutation.ps1 の表 $targetSettings から行を読み取れなかった"
            );
        }

        return rows.ToDictionary(
            row => row.Groups["target"].Value,
            row =>
            {
                var variable = row.Groups["variable"].Value;
                var body =
                    variables.GetValueOrDefault(variable)
                    ?? throw new InvalidOperationException(
                        $"run-mutation.ps1 に変数 ${variable} が無い"
                    );
                var solution = Regex.Match(body, @"(?m)^\s*Solution = '(?<path>[^']+)'");

                return solution.Success
                    ? solution.Groups["path"].Value
                    : throw new InvalidOperationException(
                        $"run-mutation.ps1 の変数 ${variable} から Solution を読み取れなかった"
                    );
            },
            StringComparer.Ordinal
        );
    }

    /// <summary>tests/ のテストのソース（[Fact] か [Theory] を持つ C# のファイル・ビルドの出力を除く）が宣言する名前空間</summary>
    private static HashSet<string> TestSourceNamespaces() =>
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(WorkflowGuardTests.Root, "tests"),
                    "*.cs",
                    SearchOption.AllDirectories
                )
                .Where(path => !SourceFiles.IsBuildOutput(path))
                .Select(path => File.ReadAllText(path))
                .Where(source => Regex.IsMatch(source, @"\[(?:Fact|Theory)\b"))
                .SelectMany(source =>
                    Regex
                        .Matches(source, @"(?m)^\s*namespace\s+(?<name>[\w.]+)")
                        .Select(match => match.Groups["name"].Value)
                ),
        ];

    /// <summary>
    /// tests/ のテストのソース（[Fact] か [Theory] を持つ C# のファイル・ビルドの出力を除く）が宣言するクラスの、名前空間つきの完全名
    /// （ファイルの名前空間の宣言とクラスの宣言の組。入れ子のクラスも外側を付けずに組むが、除くクラスの実在を見るだけなので足りる）
    /// </summary>
    private static HashSet<string> TestSourceClasses() =>
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(WorkflowGuardTests.Root, "tests"),
                    "*.cs",
                    SearchOption.AllDirectories
                )
                .Where(path => !SourceFiles.IsBuildOutput(path))
                .Select(path => File.ReadAllText(path))
                .Where(source => Regex.IsMatch(source, @"\[(?:Fact|Theory)\b"))
                .SelectMany(source =>
                {
                    var namespaceName = Regex
                        .Match(source, @"(?m)^\s*namespace\s+(?<name>[\w.]+)")
                        .Groups["name"]
                        .Value;

                    return Regex
                        .Matches(source, @"\bclass\s+(?<name>\w+)")
                        .Select(match => $"{namespaceName}.{match.Groups["name"].Value}");
                }),
        ];

    /// <summary>
    /// 週 1 回・毎晩の一覧から外して休止中の範囲（stryker の設定のファイル名から拡張子を除いた名前 → 理由）。
    /// 設定のファイルは残し、照合の行 stryker-mutate-globs-match-files・stryker-configs-report-only には掛け続ける（再開のときにそのまま使える）。
    /// 再開の合図は tests/QuickER.Tests/TestSupport/CLAUDE.md の「変異テスト（Stryker.NET）」
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> PausedStrykerTargets =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["codegen-diagnostics"] = CodeGenPauseReason,
            ["codegen-queries"] = CodeGenPauseReason,
            ["codegen-escapes"] = CodeGenPauseReason,
            ["provider-type-token"] = TypeTokenPauseReason,
        };

    /// <summary>
    /// 型のトークン（CanonicalTypeToken.cs）の範囲を休止する理由（再開の合図は CanonicalTypeToken.cs の変更で、workflow_dispatch の target で手で 1 回流す）
    /// </summary>
    private const string TypeTokenPauseReason =
        "CanonicalTypeToken.cs の static の変異 26 件を Stryker.NET 5.0.0 の #3915 の下で全テストで検査するので、2 回続けて 5 時間を超えた"
        + "（2026-11-21 は 5:09・2026-11-28 は 5:28。変異 109 件に 3 時間 40 分）うえ、点数が 99.09% で何週も同じで、流しても新しく分かることが無い";

    /// <summary>CodeGen の 3 範囲を休止する理由</summary>
    private const string CodeGenPauseReason =
        "Stryker.NET 5.0.0 の MTP の実行器の不具合（#3915：変異の有無の判定が呼ばれるたびに共有の写像を読み合って競合する）で、"
        + "CodeGen の生成を回すテストが変異の下で上限に当たり、変異の検査が成り立たない（2026-11 の手元の実測で、変異 1 回が約 10 分・"
        + "1 範囲が CI で 14 時間以上の見込み）";

    /// <summary>Stryker の 2 本目のテストだけのソリューション（Integration を足したもの・リポジトリの根からの相対パス）</summary>
    private const string StrykerSolutionWithIntegration =
        "stryker/QuickER.TestsWithIntegration.slnx";

    /// <summary>
    /// Integration の Testcontainers のフィクスチャ（Testcontainers を using するファイルの、IAsyncLifetime を実装するクラス）と、そのファイルの本文
    /// （基底の一覧のどこに IAsyncLifetime を書いても拾う。主コンストラクタの引数も受ける）
    /// </summary>
    private static IReadOnlyList<(string Name, string Source)> DockerFixtures() =>
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(WorkflowGuardTests.Root, "tests", "QuickER.Tests.Integration"),
                    "*.cs",
                    SearchOption.AllDirectories
                )
                .Where(path => !SourceFiles.IsBuildOutput(path))
                .Select(path => File.ReadAllText(path))
                .Where(source => Regex.IsMatch(source, @"(?m)^using (?:DotNet\.)?Testcontainers\b"))
                .SelectMany(source =>
                    Regex
                        .Matches(source, @"\bclass (?<name>\w+)\b[^{;]*?:[^{;]*?\bIAsyncLifetime\b")
                        .Select(match => (match.Groups["name"].Value, source))
                )
                .OrderBy(fixture => fixture.Item1, StringComparer.Ordinal),
        ];

    /// <summary>Integration のソースの文字列の定数の値（public const string {名前} = "…"）。見つからなければ例外</summary>
    private static string IntegrationConstant(string relativePath, string name)
    {
        var path = Path.Combine(
            WorkflowGuardTests.Root,
            "tests",
            "QuickER.Tests.Integration",
            relativePath.Replace('/', Path.DirectorySeparatorChar)
        );
        var match = Regex.Match(
            File.ReadAllText(path),
            $@"\bconst string {Regex.Escape(name)} = ""(?<value>[^""]+)"""
        );

        return match.Success
            ? match.Groups["value"].Value
            : throw new InvalidOperationException($"{relativePath} に定数 {name} が無い");
    }

    /// <summary>40 桁の commit SHA とバージョンコメントで固定した uses の値（actions/cache/restore のような下のパスも受ける）</summary>
    private static readonly Regex PinnedActionWithPath = new(
        @"^[\w.-]+/[\w.-]+(?:/[\w.-]+)?@[0-9a-f]{40} # v\S+$",
        RegexOptions.CultureInvariant
    );

    /// <summary>uses の値のアクションのリポジトリ（owner/repo）</summary>
    private static string ActionRepository(string usesLine) =>
        string.Join('/', usesLine.Split('@')[0].Split('/').Take(2));

    /// <summary>ci.yml か release.yml が使うアクションのリポジトリ（owner/repo）</summary>
    private static HashSet<string> OtherWorkflowActions() =>
        [
            .. WorkflowGuardTests
                .UsesLines(WorkflowGuardTests.ReadWorkflow("ci.yml"))
                .Concat(
                    WorkflowGuardTests.UsesLines(WorkflowGuardTests.ReadWorkflow("release.yml"))
                )
                .Select(ActionRepository),
        ];

    /// <summary>Stryker のテストだけのソリューション（リポジトリの根からの相対パス）</summary>
    private const string StrykerSolution = "stryker/QuickER.TestsOnly.slnx";

    /// <summary>Stryker の設定のファイル名（stryker の *.json・序数の順）</summary>
    private static IReadOnlyList<string> StrykerConfigFiles() =>
        [
            .. Directory
                .EnumerateFiles(Path.Combine(WorkflowGuardTests.Root, "stryker"), "*.json")
                .Select(path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>毎晩・週 1 回の一覧に載る stryker の設定のファイル名（休止中の範囲を除く）</summary>
    private static IReadOnlyList<string> ActiveStrykerConfigFiles() =>
        [
            .. StrykerConfigFiles()
                .Where(file =>
                    !PausedStrykerTargets.ContainsKey(Path.GetFileNameWithoutExtension(file))
                ),
        ];

    /// <summary>休止中でない stryker の設定が変異させる project の src のフォルダ（重複なし・設定のファイル名の順）</summary>
    private static IReadOnlyList<string> ActiveStrykerProjectFolders() =>
        [
            .. ActiveStrykerConfigFiles()
                .Select(StrykerProjectFolder)
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>stryker の設定の project の src のフォルダ（リポジトリの根からの相対・区切りは /。StrykerMutateScope.FromConfigFile と同じ決め方）</summary>
    private static string StrykerProjectFolder(string configFile) =>
        "src/" + Path.GetFileNameWithoutExtension(Text(StrykerConfig(configFile), "project"));

    /// <summary>src のフォルダの手で書いた C# のソース（リポジトリの根からの相対・区切りは /・ビルドの出力を除く）</summary>
    private static IEnumerable<string> ProjectSourceFiles(string projectFolder) =>
        Directory
            .EnumerateFiles(
                Path.Combine(WorkflowGuardTests.Root, projectFolder),
                "*.cs",
                SearchOption.AllDirectories
            )
            .Where(path => !SourceFiles.IsBuildOutput(path))
            .Select(path => RelativeToRoot(path))
            .Order(StringComparer.Ordinal);

    /// <summary>Stryker の設定の stryker-config の要素</summary>
    private static System.Text.Json.JsonElement StrykerConfig(string fileName)
    {
        using var json = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(WorkflowGuardTests.Root, "stryker", fileName))
        );

        return json.RootElement.GetProperty("stryker-config").Clone();
    }

    /// <summary>Stryker の設定の mutate の並び（無ければ空）</summary>
    private static IReadOnlyList<string> StrykerMutate(string fileName) =>
        StrykerConfig(fileName).TryGetProperty("mutate", out var mutate)
            ? [.. mutate.EnumerateArray().Select(item => item.GetString() ?? "")]
            : [];

    /// <summary>JSON の値を文字列で読む（無ければ空・真偽値は True / False）</summary>
    private static string Text(System.Text.Json.JsonElement element, string name) =>
        !element.TryGetProperty(name, out var value) ? ""
        : value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() ?? ""
        : value.ValueKind
            is System.Text.Json.JsonValueKind.True
                or System.Text.Json.JsonValueKind.False
            ? value.GetBoolean().ToString(System.Globalization.CultureInfo.InvariantCulture)
        : value.GetRawText();

    /// <summary>
    /// mutate の 1 つの指定が、設定の project（src の同じ名前のフォルダ）の手で書いたソースに 1 つ以上当たるか。
    /// 受ける形は「**/」に続く後ろの一致（ワイルドカードは「**/*.cs」のときだけ・文字の範囲は持たない）と、その前に ! を付けたファイル単位の除外だけ
    /// </summary>
    private static bool MutateGlobMatches(string configFile, string pattern)
    {
        var project = Text(StrykerConfig(configFile), "project");

        if (
            !StrykerMutateScope.IsSupported(pattern)
            || !project.EndsWith(".csproj", StringComparison.Ordinal)
        )
        {
            return false;
        }

        var folder = Path.Combine(WorkflowGuardTests.Root, "src", project[..^".csproj".Length]);

        return Directory.Exists(folder)
            && Directory
                .EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
                .Where(path => !SourceFiles.IsBuildOutput(path))
                .Select(path =>
                    Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/')
                )
                .Any(relative => StrykerMutateScope.Matches(pattern, relative));
    }

    /// <summary>dotnet test を MTP で動かすときの実行器の名前（global.json の test.runner の値）</summary>
    private const string MtpRunner = "Microsoft.Testing.Platform";

    /// <summary>MTP の利用状況の送信を止める環境変数</summary>
    private const string TelemetryOptOut = "TESTINGPLATFORM_TELEMETRY_OPTOUT";

    /// <summary>VSTest の dotnet test だけが受けるオプション</summary>
    private static readonly Regex VstestOnlyOption = new(
        @"\s--(?:logger|settings|collect)\b",
        RegexOptions.CultureInvariant
    );

    /// <summary>ワークフローのファイル名（.github/workflows の *.yml・序数の順）</summary>
    private static IReadOnlyList<string> WorkflowFiles() =>
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(WorkflowGuardTests.Root, ".github", "workflows"),
                    "*.yml"
                )
                .Select(path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>ワークフローの dotnet test の行（ファイル名つき・出てくる順）</summary>
    private static IReadOnlyList<string> WorkflowTestCommands() =>
        NonEmpty(
            [
                .. WorkflowFiles()
                    .SelectMany(file =>
                        Regex
                            .Matches(WorkflowGuardTests.ReadWorkflow(file), @"dotnet test [^\r\n]*")
                            .Select(match => $"{file}: {match.Value}")
                    ),
            ],
            "ワークフローから dotnet test の行を読み取れなかった"
        );

    /// <summary>テストのプロジェクト（リポジトリの tests の下の csproj のうち xunit v3 を参照するもの・序数の順）</summary>
    /// <remarks>CI のジョブがどのテストのプロジェクトも流すことの照合（<c>WorkflowGuardTests</c>）も、この集め方を使う</remarks>
    internal static IReadOnlyList<string> TestProjectFiles() =>
        NonEmpty(
            TestProjectFilesUnder(WorkflowGuardTests.Root),
            "tests の下に xunit v3 を参照する csproj が無い"
        );

    /// <summary>
    /// 根の下の tests のテストのプロジェクト（src と同じ規則で集めたプロジェクト＝<see cref="SourceFiles.ProjectFiles"/> のうち、
    /// xunit v3 を参照するもの・序数の順のフルパス）
    /// </summary>
    /// <param name="root">リポジトリのルート（自己検査の行は合成の木の根）</param>
    private static IReadOnlyList<string> TestProjectFilesUnder(string root) =>
        [
            .. SourceFiles
                .ProjectFiles(root, "tests")
                .Where(path =>
                    Regex.IsMatch(
                        File.ReadAllText(path),
                        @"<PackageReference\s+Include=""xunit\.v3[.""]"
                    )
                )
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>
    /// 自己検査の行の合成の木から集めたテストのプロジェクト（根からの相対パス）。木は本物のテストのプロジェクトと、その隣の
    /// WPF のビルドの一時のプロジェクト・obj の下の csproj（同じ中身と、xunit v3 の別のパッケージだけを参照する中身の違うもの）・
    /// xunit を参照しないプロジェクトを持つ
    /// </summary>
    private static IReadOnlyList<string> ProbeTestProjectFiles()
    {
        const string testProject = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
                <IsTestProject>true</IsTestProject>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="xunit.v3.mtp-v2" />
              </ItemGroup>
            </Project>
            """;
        const string otherXunitPackage = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="xunit.v3.core" />
              </ItemGroup>
            </Project>
            """;
        const string helperProject = """<Project Sdk="Microsoft.NET.Sdk" />""";
        using var folder = new TestTempFolder();
        (string Path, string Text)[] files =
        [
            ("tests/QuickER.Probe.Tests/QuickER.Probe.Tests.csproj", testProject),
            ("tests/QuickER.Probe.Tests/QuickER.Probe.Tests_x1y2z3ab_wpftmp.csproj", testProject),
            ("tests/QuickER.Probe.Tests/obj/QuickER.Probe.Tests.csproj", testProject),
            ("tests/QuickER.Probe.Tests/obj/leftover/Leftover.csproj", otherXunitPackage),
            ("tests/QuickER.Probe.Helper/QuickER.Probe.Helper.csproj", helperProject),
        ];

        foreach (var file in files)
        {
            var path = Path.Combine([folder.Path, .. file.Path.Split('/')]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file.Text);
        }

        return
        [
            .. TestProjectFilesUnder(folder.Path)
                .Select(path => Path.GetRelativePath(folder.Path, path).Replace('\\', '/')),
        ];
    }

    /// <summary>実行器をそろえる対象（global.json とテストのプロジェクト）</summary>
    private static IReadOnlyList<string> TestRunnerTargets() =>
        ["global.json", .. TestProjectFiles().Select(RelativeToRoot)];

    /// <summary>global.json の test.runner の値（無ければ VSTest）</summary>
    private static string GlobalJsonTestRunner()
    {
        using var json = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(WorkflowGuardTests.Root, "global.json"))
        );

        return
            json.RootElement.TryGetProperty("test", out var test)
            && test.TryGetProperty("runner", out var runner)
            ? runner.GetString() ?? "VSTest"
            : "VSTest";
    }

    /// <summary>
    /// テストのプロジェクトの実行器（xunit.v3.mtp-v2 を参照し、UseMicrosoftTestingPlatformRunner と IsTestProject が true なら MTP・ほかは VSTest）。
    /// IsTestProject は以前 Microsoft.NET.Test.Sdk が付けていた印で、Stryker.NET はこれでテストのプロジェクトを見分ける（無いと初回の
    /// テスト実行で 0 件になり止まる）
    /// </summary>
    private static string TestProjectRunner(string csproj) =>
        Regex.IsMatch(csproj, @"<PackageReference\s+Include=""xunit\.v3\.mtp-v2""")
        && Regex.IsMatch(
            csproj,
            @"<UseMicrosoftTestingPlatformRunner>\s*true\s*</UseMicrosoftTestingPlatformRunner>"
        )
        && Regex.IsMatch(csproj, @"<IsTestProject>\s*true\s*</IsTestProject>")
            ? MtpRunner
            : "VSTest";

    /// <summary>リポジトリの根からの相対パス（区切りは /）</summary>
    private static string RelativeToRoot(string path) =>
        Path.GetRelativePath(WorkflowGuardTests.Root, path).Replace('\\', '/');

    /// <summary>nightly.yml のジョブ（ジョブ名 → 本文）</summary>
    private static Dictionary<string, string> NightlyWorkflowJobs() =>
        WorkflowGuardTests.Jobs(WorkflowGuardTests.ReadWorkflow("nightly.yml"));

    /// <summary>vpk pack の行の --runtime と、同じファイルの dotnet publish の -r（ちょうど 1 種）の照合</summary>
    private static ParityRow VpkPackRuntime(string id, string relativePath) =>
        new(
            id,
            $"{relativePath} の vpk pack の全行は、同じファイルの dotnet publish の -r（ランタイムは 1 種）と同じ --runtime を持つ"
                + "（vpk は --runtime が無いと x86 と見なし、配布物の Velopack の実行ファイルを x86 にする）",
            ParityCompare.Set,
            () =>
            {
                var runtimes = Regex
                    .Matches(
                        File.ReadAllText(Path.Combine(WorkflowGuardTests.Root, relativePath)),
                        @"dotnet publish [^\r\n]*?-r (?<runtime>\S+)"
                    )
                    .Select(match => match.Groups["runtime"].Value)
                    .Distinct()
                    .ToList();

                return runtimes.Count == 1
                    ? runtimes
                    : throw new InvalidOperationException(
                        $"{relativePath} の publish は 1 つのランタイムで行う（見つかった -r：[{string.Join(", ", runtimes)}]）"
                    );
            },
            () =>
                NonEmpty(
                    [
                        .. Regex
                            .Matches(
                                File.ReadAllText(
                                    Path.Combine(WorkflowGuardTests.Root, relativePath)
                                ),
                                @"vpk pack --[^\r\n]*"
                            )
                            .Select(match =>
                                Regex
                                    .Match(match.Value, @"--runtime (?<runtime>\S+)")
                                    .Groups["runtime"]
                                    .Value
                            ),
                    ],
                    $"{relativePath} に vpk pack を実行する行が無い"
                )
        );

    /// <summary>空なら読み取りの失敗として例外にする</summary>
    private static IReadOnlyList<string> NonEmpty(IReadOnlyList<string> items, string message) =>
        items.Count > 0 ? items : throw new InvalidOperationException(message);
}
