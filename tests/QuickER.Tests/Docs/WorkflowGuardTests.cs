using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using QuickER.Tests.Resources;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Docs;

/// <summary>
/// GitHub Actions のワークフローとパック用スクリプトの決まりを検査する
/// </summary>
/// <remarks>
/// <para>
/// ワークフローは CI でしか動かず、書き間違えても手元のビルドやテストでは気付けない。
/// しかも失敗が隠れる形で壊れることが多い（パックの失敗が後続の成功で上書きされる・
/// 文書だけの変更でガードが走らない、など）。ここでは壊れたら静かに効かなくなる決まりだけを、
/// ファイルを読んで検査する。
/// </para>
/// <para>
/// スクリプトは GitHub Actions の pwsh のステップと同じ包み方（<c>$ErrorActionPreference = 'stop'</c>＋
/// 末尾の <c>exit $LASTEXITCODE</c>）で実際に動かす。パック用スクリプトの <c>dotnet</c> は偽物（PATH の先頭に置いた
/// <c>dotnet.cmd</c>）に差し替え、検証スクリプトも差し替えるので、本物のパックは走らない。
/// 公開済みの版の確認は、localhost に立てた偽の flat container を照会させる。
/// </para>
/// <para>
/// ワークフローどうし・ワークフローと正本の値の一致は照合の表（<c>ParityTests</c> の行 <c>nightly-actions-pinned-like-other-workflows</c>・
/// <c>nightly-jobs</c>・<c>nightly-job-test-commands</c>・<c>nightly-job-engine-profile</c>・<c>release-vpk-version</c>・
/// <c>release-vpk-pack-runtime</c>・<c>pack-velopack-vpk-pack-runtime</c>）へ移した。ここに残すのは 1 ファイルの書き方の規則と、
/// スクリプトを実際に動かす検査と、行が呼ぶ YAML の読み取り器。
/// </para>
/// </remarks>
public sealed class WorkflowGuardTests
{
    /// <summary>リポジトリのルート</summary>
    internal static readonly string Root = NeutralResxFiles.FindRepositoryRoot();

    /// <summary>パック用スクリプト（公開パッケージの一覧の正本）のパス</summary>
    private static readonly string PackScriptPath = Path.Combine(
        Root,
        "scripts",
        "pack-packages.ps1"
    );

    /// <summary>パッケージの一覧は pack-packages.ps1 だけにあり、ワークフローは写さずに呼ぶ</summary>
    [Fact(
        DisplayName = "パッケージの一覧は pack-packages.ps1 だけにあり、ci.yml と publish.yml はそれを呼ぶ"
    )]
    public void PackageList_LivesOnlyInPackScript()
    {
        foreach (var workflow in new[] { "ci.yml", "publish.yml", "release.yml" })
        {
            ReadWorkflow(workflow)
                .Should()
                .NotMatchRegex(
                    @"dotnet pack\s+\S+\.csproj",
                    "{0} に pack の一覧を写すと、pack-packages.ps1 と片方だけ更新されて食い違う",
                    workflow
                );
        }

        ReadWorkflow("ci.yml").Should().Contain("./scripts/pack-packages.ps1 -OutputDirectory");

        ReadWorkflow("publish.yml")
            .Should()
            .MatchRegex(
                @"\./scripts/pack-packages\.ps1 -OutputDirectory [^\r\n]*-ContinuousIntegrationBuild",
                "公開用のパックはパス情報を残さない決定的ビルドで行う"
            );

        File.ReadAllText(Path.Combine(Root, "scripts", "verify-packages.ps1"))
            .Should()
            .MatchRegex(
                @"\[Parameter\(Mandatory = \$true\)\]\[int\]\$ExpectedPackageCount\s*\)",
                "期待本数を既定値で持つと、一覧の本数の写しになる（pack-packages.ps1 が一覧の本数を渡す）"
            );
    }

    /// <summary>pack-packages.ps1 は 1 本ずつ失敗を検知し、一覧の本数で検証を呼ぶ</summary>
    /// <remarks>
    /// GitHub Actions の pwsh はネイティブコマンドの非 0 で止まらないので、検査を外すと
    /// 先頭のパックが失敗しても後続の成功でスクリプト全体が成功に見える。
    /// </remarks>
    [Theory(
        DisplayName = "pack-packages.ps1 はどのパックの失敗も、検証の失敗も、終了コードで伝える"
    )]
    [InlineData("QuickER.Runtime.csproj", 0)]
    [InlineData("QuickER.Runtime.Sqlite.csproj", 0)]
    [InlineData("", 3)]
    public void PackScript_PropagatesEveryFailure(string failingProject, int verifyExitCode)
    {
        var run = RunPackScript(failingProject, verifyExitCode);

        run.ExitCode.Should().NotBe(0, run.Output);
    }

    /// <summary>すべて成功すれば 0 で終わり、全部をパックしてから一覧の本数で検証する</summary>
    [Fact(DisplayName = "pack-packages.ps1 は一覧の全部をパックし、一覧の本数を検証へ渡す")]
    public void PackScript_PacksAllAndPassesCountToVerify()
    {
        var expected = PackScriptProjectFileNames();
        var run = RunPackScript(failingProject: "", verifyExitCode: 0);

        run.ExitCode.Should().Be(0, run.Output);
        run.PackedProjects.Should().Equal(expected);
        run.VerifiedCount.Should().Be(expected.Count.ToString());
    }

    /// <summary>検証へ渡す本数は一覧から数え、別の場所に書かない</summary>
    /// <remarks>一覧の先頭を 1 本消した写しを動かし、検証が受け取る本数も 1 本減ることを見る。</remarks>
    [Fact(DisplayName = "pack-packages.ps1 の一覧を減らすと、検証へ渡す本数も追従する")]
    public void PackScript_VerifiedCountFollowsList()
    {
        var expected = PackScriptProjectFileNames().Skip(1).ToList();
        var firstEntry = new Regex(@"^\s*'src/[^']+\.csproj',\r?\n", RegexOptions.Multiline);
        var run = RunPackScript(
            failingProject: "",
            verifyExitCode: 0,
            transformScript: script => firstEntry.Replace(script, "", 1)
        );

        run.ExitCode.Should().Be(0, run.Output);
        run.PackedProjects.Should().Equal(expected);
        run.VerifiedCount.Should().Be(expected.Count.ToString());
    }

    /// <summary>テストが読むファイルを CI の除外に入れない</summary>
    /// <remarks>
    /// 文書のガード（docs の索引・CLAUDE.md・ライセンス文書のパリティ）は docs/ とルート直下のファイルと、
    /// 領域のフォルダの CLAUDE.md とその詳細のファイル（<see cref="ClaudeMdReferenceTests.ClaudeMdFiles"/>）を読む。
    /// 名指しの実在のガードは、ワークフロー（.github/workflows）とスクリプト（scripts）も読む。
    /// それらを paths-ignore に入れると、文書だけの変更ではガードが走らずにマージできてしまう。
    /// 項目の読み取りとパスの照合は <see cref="WorkflowPathFilters"/>（読めない書き方の項目は赤にする）。
    /// </remarks>
    [Fact(
        DisplayName = "ci.yml の paths-ignore は docs/ とルート直下のファイルと領域のフォルダの CLAUDE.md 群とワークフローとスクリプトを除外しない"
    )]
    public void PathsIgnore_DoesNotSkipFilesTheGuardsRead()
    {
        var filters = WorkflowPathFilters.Read(ReadWorkflow("ci.yml"));
        var lists = filters.Lists.Select(list => list.Patterns).ToList();

        filters
            .Unreadable.Should()
            .BeEmpty(
                "paths-ignore の項目は 1 行に 1 つの文字列で書き（読めない項目が除外するファイルを照合が見ない）、対象を絞る paths は使わない"
            );
        lists.Should().HaveCount(2, "push と pull_request の両方に paths-ignore がある");
        lists[1].Should().Equal(lists[0], "push と pull_request で除外の範囲をそろえる");

        var readByGuards = Directory
            .EnumerateFiles(Path.Combine(Root, "docs"), "*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Root))
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, ".github", "workflows"), "*.yml"))
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "scripts"), "*.ps1"))
            .Select(path => Path.GetRelativePath(Root, path).Replace('\\', '/'))
            .Concat(ClaudeMdReferenceTests.ClaudeMdFiles().Keys)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        readByGuards
            .Should()
            .Contain([
                "CLAUDE.md",
                "tests/CLAUDE.md",
                "tests/QuickER.Tests/TestSupport/CLAUDE.engines.md",
                ".github/workflows/ci.yml",
                "scripts/run-mutation.ps1",
            ]);

        foreach (var pattern in lists[0])
        {
            var matcher = WorkflowPathFilters.ToRegex(pattern);

            readByGuards
                .Where(path => matcher.IsMatch(path))
                .Should()
                .BeEmpty("paths-ignore の {0} がテストの読むファイルを除外している", pattern);
        }
    }

    /// <summary>実行の取り消しは PR だけに効かせる</summary>
    [Fact(DisplayName = "ci.yml は PR の実行だけを取り消し、main への push の実行は取り消さない")]
    public void Concurrency_CancelsOnlyPullRequests()
    {
        var workflow = ReadWorkflow("ci.yml");

        workflow.Should().Contain("cancel-in-progress: ${{ github.event_name == 'pull_request' }}");
        workflow.Should().NotMatchRegex(@"cancel-in-progress:\s*true");
    }

    /// <summary>ci.yml のビルドは、ジョブの表が決めた対象を 1 回ずつだけ</summary>
    /// <remarks>
    /// サンプルの csproj は QuickER.slnx に入っている。ステップの中でビルドし直すと重複するうえ、
    /// 複数行の run では途中のビルドの失敗が後続の成功で隠れる。
    /// </remarks>
    [Fact(
        DisplayName = "ci.yml の dotnet build は、build-and-test の QuickER.slnx の 1 回と、ほかのジョブが自分の流すプロジェクトの 1 回ずつだけ"
    )]
    public void SampleSteps_DoNotRebuild()
    {
        var jobs = Jobs(ReadWorkflow("ci.yml"));

        jobs.Keys.Should()
            .BeEquivalentTo(CiTestJobs.Select(row => row.Job), "ci.yml のジョブは表のものだけ");

        foreach (var row in CiTestJobs)
        {
            Regex
                .Matches(jobs[row.Job], @"dotnet build[^\r\n]*")
                .Select(match => match.Value)
                .Should()
                .Equal([$"dotnet build {row.BuildTarget}"], $"{row.Job} のビルドは 1 回だけ");
        }
    }

    /// <summary>Windows のテストの一時ファイルはランナーの一時領域へ置く</summary>
    /// <remarks>
    /// テストは SQLite の実ファイル DB や偽の app-server の一時フォルダを Path.GetTempPath() の下に作る。既定の TEMP
    /// （C: のユーザープロファイルの下）はファイルの作成と削除が遅く、手順の env が消えると全体の時間が静かに延びる。
    /// 公開の 2 つのワークフローも全件を流すので同じにする（既定の TEMP のままでは全件がジョブの上限に収まらず、
    /// 公開の前に打ち切られる）。公開の 2 つのワークフローは 2 つのテストのプロジェクトを 1 つの手順で順に流すので、行は
    /// 1 本目の呼び出しで手順を確かめる（順と 2 本目は <see cref="PublishingWorkflows_RunTestProjectsInSequence"/>）。
    /// </remarks>
    [Theory(DisplayName = "Windows のテストの手順は TEMP と TMP をランナーの一時領域へ向ける")]
    [MemberData(nameof(WindowsTestSteps))]
    public void WindowsTestStep_PutsTempFilesOnRunnerTemp(
        string workflow,
        string job,
        string command
    )
    {
        var steps = NamedTestSteps(Jobs(ReadWorkflow(workflow))[job]);

        steps.Should().ContainSingle($"{job} にテストの手順がちょうど 1 つある");
        steps[0].Should().Contain(command, $"{job} のテストの手順は {command} で流す");
        AssertTempOnRunnerTemp(steps[0]);
    }

    /// <summary>公開の 2 つのワークフローのテストは QuickER.Tests → Integration の順に 1 つの手順で流し、間で終了コードを見る</summary>
    /// <remarks>
    /// <para>
    /// ソリューションで流すと 2 つのテストのプロジェクトが同時に走り、4 コアを取り合って破棄の上限などの時間に敏感な
    /// テストが揺れ、公開の前に赤になる（ci.yml がジョブを分けるのと同じ理由）。
    /// </para>
    /// <para>
    /// GitHub Actions の pwsh はネイティブコマンドの非 0 で止まらず、手順の最後の終了コードだけを伝えるので、間の検査を
    /// 外すと QuickER.Tests が赤でも Integration が緑なら手順が成功して公開へ進む。
    /// </para>
    /// <para>
    /// release.yml は Release でビルドするので、どちらの呼び出しも <c>-c Release</c> を付ける（行の <paramref name="options"/>）。
    /// </para>
    /// </remarks>
    /// <param name="workflow">ワークフローのファイル名</param>
    /// <param name="job">テストを流すジョブ</param>
    /// <param name="options">プロジェクトと <c>--no-build</c> の間に書くオプション</param>
    [Theory(
        DisplayName = "公開の 2 つのワークフローのテストは QuickER.Tests → Integration の順に 1 つの手順で流し、間で終了コードを見る"
    )]
    [InlineData("publish.yml", "publish", "")]
    [InlineData("release.yml", "release", " -c Release")]
    public void PublishingWorkflows_RunTestProjectsInSequence(
        string workflow,
        string job,
        string options
    )
    {
        var steps = NamedTestSteps(Jobs(ReadWorkflow(workflow))[job]);
        var opts = Regex.Escape(options);

        steps.Should().ContainSingle($"{job} にテストの手順がちょうど 1 つある");
        steps[0]
            .Should()
            .MatchRegex(
                $@"(?m)^\s+dotnet test {Regex.Escape(UnitTestProject)}{opts} --no-build[^\r\n]*\r?\n(?:\s*\r?\n)*\s+if \(\$LASTEXITCODE -ne 0\) \{{ exit 1 \}}\r?\n(?:\s*\r?\n)*\s+dotnet test {Regex.Escape(IntegrationProject)}{opts} --no-build",
                "QuickER.Tests を流し、終了コードを見てから Integration を流す"
            )
            .And.NotContain("dotnet test QuickER.slnx", "ソリューションで流すと 2 つが同時に走る");
    }

    /// <summary>普段の CI の dotnet のビルド・テスト・実行は構成を指定しない（Debug）</summary>
    /// <remarks>
    /// <para>
    /// 静的な初期化のガード（<c>StaticInitializationTests</c>・<c>StaticInitializationIntegrationTests</c>）は、製品のアセンブリが
    /// 最適化つき（Release）なら探針を使えないので飛ばす。ガードが流れるのは構成を指定しない普段の CI だけなので、ci.yml に
    /// <c>-c Release</c> などを足すと、ガードがどこでも流れなくなったまま緑になる。
    /// </para>
    /// <para>
    /// 見るのは ci.yml の行のうち <c>dotnet build</c> / <c>test</c> / <c>run</c> / <c>publish</c> を含むもの（コメントの行は除く）。
    /// 変異テストの起動スクリプトの呼び出し（<c>-TestsOnly</c>）や <c>dotnet tool install</c> は当たらない。
    /// </para>
    /// </remarks>
    [Fact(DisplayName = "ci.yml の dotnet build / test / run は構成を指定しない（Debug）")]
    public void Ci_DotnetCommandsUseDefaultConfiguration()
    {
        var commands = ReadWorkflow("ci.yml")
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line =>
                !line.TrimStart().StartsWith('#')
                && Regex.IsMatch(line, @"\bdotnet\s+(build|test|run|publish)\b")
            )
            .ToList();

        commands
            .Should()
            .Contain(line => line.Contains("dotnet build", StringComparison.Ordinal))
            .And.Contain(line => line.Contains("dotnet test", StringComparison.Ordinal));
        commands
            .Where(line =>
                Regex.IsMatch(
                    line,
                    @"(?:^|\s)(?:-c|--configuration)(?:\s|=|$)|[-/]p(?:roperty)?:Configuration=",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
                )
            )
            .Should()
            .BeEmpty(
                "普段の CI は Debug で流す（静的な初期化のガードは最適化つきのビルドでは飛ばす）"
            );
    }

    /// <summary>夜間のワークフローは定時と手動でだけ動く</summary>
    /// <remarks>
    /// push・pull_request で動くと、夜間の種の数（どのジョブも数十分）が普段の変更のたびに走る。
    /// </remarks>
    [Fact(DisplayName = "nightly.yml のトリガーは schedule と workflow_dispatch だけ")]
    public void Nightly_RunsOnlyOnScheduleAndDispatch()
    {
        var workflow = ReadWorkflow("nightly.yml");

        TopLevelBlockKeys(workflow, "on")
            .Should()
            .BeEquivalentTo(
                ["schedule", "workflow_dispatch"],
                "push・pull_request などで動かさない"
            );
        workflow.Should().Contain("- cron: \"0 18 * * *\"");
    }

    /// <summary>夜間のワークフローの GITHUB_TOKEN は読み取り専用</summary>
    [Fact(DisplayName = "nightly.yml の permissions は contents: read だけ")]
    public void Nightly_PermissionsAreReadOnly()
    {
        TopLevelBlock(ReadWorkflow("nightly.yml"), "permissions")
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Should()
            .Equal("contents: read");
    }

    /// <summary>夜間のエンジンのテストは、どれもちょうど 1 回流れる</summary>
    /// <remarks>
    /// <para>
    /// 1 つのジョブに収まらないテストのプロジェクトは、絞り込みで複数のジョブへ分けている（分け方と所要は
    /// <c>tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md</c>「夜間の深い実行」）。式を片方だけ変える・ジョブを落とす・手順を足すと、
    /// 一部のテストが黙って流れなくなるか、2 回流れる。
    /// </para>
    /// <para>
    /// 呼び出しは全部のジョブの <c>dotnet test</c> から集め、目印（<c>NightlyEngine=true</c>）の後ろの式を、ci.yml と同じ
    /// <see cref="WorkflowTestFilters.FindProblem(IReadOnlyList{string})"/> で確かめる。式の全文は照合の行 <c>nightly-job-test-commands</c> が
    /// <see cref="NightlyJobs"/> と比べるが、両方を同じ間違った式にそろえると緑になるので、漏れと重なりはここで見る。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "nightly.yml は夜間のエンジンのテストをどれもちょうど 1 回流す（ジョブに分けた絞り込みに漏れと重なりが無い）"
    )]
    public void Nightly_JobsRunEachEngineOnce()
    {
        var calls = WorkflowTestFilters.Calls(ReadWorkflow("nightly.yml"));

        calls
            .Select(call => (call.Job, call.Target))
            .Should()
            .BeEquivalentTo(
                NightlyJobs.Select(job => (job.Key, job.Value.Project)),
                "テストを流すのは NightlyJobs のジョブだけで、1 つずつ"
            );

        foreach (var group in calls.GroupBy(call => call.Target))
        {
            var filters = group.Select(call => call.Filter).ToList();

            filters
                .Where(filter =>
                    filter != NightlyEngineFilter
                    && !filter.StartsWith(NightlyEngineFilter + "&", StringComparison.Ordinal)
                )
                .Should()
                .BeEmpty($"{group.Key} の絞り込みは夜間の目印 {NightlyEngineFilter} で始める");

            WorkflowTestFilters
                .FindProblem([
                    .. filters.Select(filter =>
                        filter == NightlyEngineFilter
                            ? ""
                            : filter[(NightlyEngineFilter.Length + 1)..]
                    ),
                ])
                .Should()
                .BeNull($"{group.Key} のジョブの絞り込みは、夜間のテストをちょうど 1 回流す");
        }
    }

    /// <summary>夜間のジョブは、条件で止まらず、失敗を許さない</summary>
    /// <remarks>
    /// 複数のジョブに分けているので、1 つだけ止まってもほかのジョブが緑で気づけない（ci.yml の
    /// <see cref="TestJobs_RunUnconditionallyAndFailOnErrors"/> と同じ判定を通す）。結果の保存の <c>if: always()</c> は要るので、手順は
    /// テストだけを見る。
    /// </remarks>
    [Fact(
        DisplayName = "nightly.yml のジョブは if・needs・continue-on-error を持たず、テストの手順は if・continue-on-error を持たない"
    )]
    public void Nightly_JobsRunUnconditionallyAndFailOnErrors()
    {
        var jobs = Jobs(ReadWorkflow("nightly.yml"));

        foreach (var job in NightlyJobs.Keys)
        {
            var testStep = NightlyTestStep(jobs[job]);

            AssertRunsUnconditionallyAndFailsOnErrors(
                job,
                jobs[job],
                [testStep],
                testStep,
                NightlyResultsDirectory
            );
        }
    }

    /// <summary>夜間の実 DB のジョブ（Integration を流す全部）は厳格モードで流す</summary>
    [Fact(DisplayName = "nightly.yml の Ubuntu のジョブは QUICKER_REQUIRE_DOCKER=1 で流す")]
    public void Nightly_IntegrationJob_IsStrict()
    {
        var jobs = Jobs(ReadWorkflow("nightly.yml"));
        var integrationJobs = NightlyJobs
            .Where(job => job.Value.Project == IntegrationProject)
            .Select(job => job.Key)
            .ToList();

        integrationJobs.Should().NotBeEmpty("夜間の Integration を流すジョブがある");

        foreach (var job in integrationJobs)
        {
            Regex
                .IsMatch(NightlyTestStep(jobs[job]), @"(?m)^\s+QUICKER_REQUIRE_DOCKER: ""1""$")
                .Should()
                .BeTrue($"{job} はコンテナ起動の失敗をスキップ緑にしない");
        }
    }

    /// <summary>夜間の Windows のジョブ（QuickER.Tests を流す全部）も一時ファイルをランナーの一時領域へ置く</summary>
    /// <remarks>
    /// 対象は <see cref="NightlyJobs"/> のプロジェクトで決めるので、ジョブを分けても増やしても、どれか 1 つだけが既定の遅い TEMP の
    /// まま残ることがない。
    /// </remarks>
    [Fact(
        DisplayName = "nightly.yml の Windows のジョブは TEMP と TMP をランナーの一時領域へ向ける"
    )]
    public void Nightly_WindowsJob_PutsTempFilesOnRunnerTemp()
    {
        var jobs = Jobs(ReadWorkflow("nightly.yml"));
        var windowsJobs = NightlyJobs
            .Where(job => job.Value.Project == UnitTestProject)
            .Select(job => job.Key)
            .ToList();

        windowsJobs.Should().NotBeEmpty("夜間の QuickER.Tests を流すジョブがある");

        foreach (var job in windowsJobs)
        {
            using var scope = new AssertionScope(job);

            AssertTempOnRunnerTemp(NightlyTestStep(jobs[job]));
        }
    }

    /// <summary>夜間のジョブは時間の上限（60 分）を持つ</summary>
    [Fact(DisplayName = "nightly.yml の各ジョブは timeout-minutes を 60 以下に持つ")]
    public void Nightly_JobsTimeOutWithinBudget()
    {
        foreach (var (job, body) in Jobs(ReadWorkflow("nightly.yml")))
        {
            var match = Regex.Match(body, @"(?m)^    timeout-minutes: (?<minutes>\d+)\s*$");

            match.Success.Should().BeTrue($"{job} に timeout-minutes がある");
            int.Parse(match.Groups["minutes"].Value, CultureInfo.InvariantCulture)
                .Should()
                .BeInRange(1, 60, $"{job} は夜間の予算（1 ジョブ 60 分）に収める");
        }
    }

    /// <summary>夜間のジョブはテストの結果（TRX）を書き、失敗した夜にも成果物として残す</summary>
    /// <remarks>
    /// コンソールのログにはテストの出力（網羅の要約・夜間なら埋まる組・種の数の警告）が出ず、方言の派生は同じ表示名なので、
    /// TRX が無いと夜間に何が深く流れたのかを読めない。<c>if: always()</c> が無いと、確かめたい失敗の夜にだけ結果が残らない。
    /// </remarks>
    [Fact(
        DisplayName = "nightly.yml の各ジョブは TRX を書き、if: always() の upload-artifact で保存する"
    )]
    public void Nightly_JobsKeepTestResultsAsArtifacts()
    {
        var jobs = Jobs(ReadWorkflow("nightly.yml"));
        var artifactNames = new List<string>();

        foreach (var job in NightlyJobs.Keys)
        {
            var testStep = NightlyTestStep(jobs[job]);

            testStep
                .Should()
                .Contain(
                    $"--report-trx --report-trx-filename {job}.trx",
                    $"{job} はテストの結果を TRX で書く（MTP の TrxReport 拡張。テストの出力が StdOut に入る）"
                )
                .And.Contain(
                    $"--results-directory \"{NightlyResultsDirectory}\"",
                    $"{job} は TRX をランナーの一時領域へ書く"
                )
                .And.Contain(
                    "--output detailed",
                    $"{job} はコンソールのログにも各テストの結果を残す"
                );

            var uploads = JobSteps(jobs[job])
                .Where(step =>
                    step.Contains("uses: actions/upload-artifact@", StringComparison.Ordinal)
                )
                .ToList();

            uploads.Should().ContainSingle($"{job} に TRX を保存する手順がちょうど 1 つある");

            var upload = uploads[0];

            Regex
                .IsMatch(upload, @"(?m)^\s+if: always\(\)\s*$")
                .Should()
                .BeTrue($"{job} は失敗した夜にも結果を残す");
            Regex
                .IsMatch(
                    upload,
                    $@"(?m)^\s+path: {Regex.Escape(NightlyResultsDirectory)}/\*\.trx\s*$"
                )
                .Should()
                .BeTrue($"{job} はテストの手順が書いた TRX を保存する");

            var retention = Regex.Match(upload, @"(?m)^\s+retention-days: (?<days>\d+)\s*$");

            retention.Success.Should().BeTrue($"{job} は保持日数を持つ");
            int.Parse(retention.Groups["days"].Value, CultureInfo.InvariantCulture)
                .Should()
                .BeGreaterThanOrEqualTo(1);

            var name = Regex.Match(upload, @"(?m)^\s+name: (?<name>\S+)\s*$");

            name.Success.Should().BeTrue($"{job} の成果物に名前がある");
            artifactNames.Add(name.Groups["name"].Value);
        }

        artifactNames.Should().OnlyHaveUniqueItems("ジョブごとに別の成果物の名前にする");
    }

    /// <summary>CI のテストは TRX を書き、失敗した実行にも成果物として残す</summary>
    /// <remarks>
    /// MTP のコンソールは表示名だけを出すので、テストのクラスごとの時間（P5 の時間の比較・ジョブの分け方の見直し）は TRX の
    /// 完全修飾名で読む（Integration の方言の派生は表示名が同じなので、コンソールからはクラスへ戻せない）。
    /// TRX のファイル名は指定しない（アセンブリ名_TFM_アーキテクチャ.trx で書かれ、手元で slnx を流しても上書きし合わない）。
    /// 成果物の名前はジョブの名前から付ける（重ならないことは <see cref="TestProjects_RunOnceOnWindowsAndIntegrationAlsoOnStrictLinux"/>）。
    /// </remarks>
    [Theory(
        DisplayName = "ci.yml のテストは TRX を書き、if: always() の upload-artifact で保存する"
    )]
    [MemberData(nameof(CiTestJobNames))]
    public void TestStep_KeepsTestResultsAsArtifacts(string job)
    {
        var project = CiTestJobs.Single(row => row.Job == job).Project;
        var body = Jobs(ReadWorkflow("ci.yml"))[job];
        var testSteps = NamedTestSteps(body);

        testSteps
            .Should()
            .ContainSingle(
                $"{job} のテストの手順（名前がテスト）はちょうど 1 つ（単発のテストの報告の dotnet test は名前の違う別の手順）"
            );

        testSteps[0]
            .Should()
            .Contain($"dotnet test {project} --no-build", $"{job} は {project} を流す")
            .And.Contain(
                $"--report-trx --results-directory \"{CiResultsDirectory}\"",
                "TRX をランナーの一時領域へ書く"
            )
            .And.NotContain("--report-trx-filename", "ファイル名はアセンブリ名から付ける");
        AssertKeptArtifact(body, $"{CiResultsDirectory}/*.trx", job);
        ArtifactNames(body).Should().Equal($"{job}-trx");
    }

    /// <summary>ci.yml のテストのジョブは、条件で止まらず、失敗を許さない</summary>
    /// <remarks>
    /// ジョブか手順に <c>if:</c> を足して止めても、<c>continue-on-error:</c> で失敗を許しても、絞り込みの式の集まりは変わらないので、
    /// <see cref="TestProjects_RunOnceOnWindowsAndIntegrationAlsoOnStrictLinux"/> は緑のまま。複数のジョブに分けているので、1 つだけ
    /// 止まってもほかのジョブが緑で気づけない。<c>needs:</c> は、先のジョブが失敗か飛ばされたときに後のジョブを飛ばす。
    /// 手順はビルドとテストだけを見る（結果の保存の <c>if: always()</c> と、数えの保存の <c>if:</c> は要る）。
    /// </remarks>
    [Theory(
        DisplayName = "ci.yml のテストのジョブは if・needs・continue-on-error を持たず、ビルドとテストの手順は if・continue-on-error を持たない"
    )]
    [MemberData(nameof(CiTestJobNames))]
    public void TestJobs_RunUnconditionallyAndFailOnErrors(string job)
    {
        var body = Jobs(ReadWorkflow("ci.yml"))[job];
        var steps = JobSteps(body)
            .Where(step =>
                IsNamedTestStep(step)
                || step.Contains("run: dotnet build ", StringComparison.Ordinal)
            )
            .ToList();

        steps.Should().HaveCount(2, $"{job} のビルドとテストの手順を 1 つずつ見る");
        AssertRunsUnconditionallyAndFailsOnErrors(
            job,
            body,
            steps,
            steps.Single(IsNamedTestStep),
            CiResultsDirectory
        );
    }

    /// <summary>ジョブが条件で止まらず、見る手順が必ず流れて失敗すれば赤になることを表明する（ci.yml と nightly.yml で共有）</summary>
    /// <param name="job">ジョブの名前</param>
    /// <param name="jobBody">ジョブの本文</param>
    /// <param name="steps">条件と失敗の扱いを見る手順（テストの手順を含む）</param>
    /// <param name="testStep">テストの手順</param>
    /// <param name="resultsDirectory">テストの呼び出しの最後の引数が指す、結果のフォルダ</param>
    private static void AssertRunsUnconditionallyAndFailsOnErrors(
        string job,
        string jobBody,
        IReadOnlyList<string> steps,
        string testStep,
        string resultsDirectory
    )
    {
        // ジョブの段のキー（字下げ 4）
        Regex
            .Matches(jobBody, @"(?m)^    [""']?(?:if|needs|continue-on-error)[""']?\s*:.*$")
            .Select(match => match.Value.Trim())
            .Should()
            .BeEmpty($"{job} は条件でもほかのジョブの結果でも止まらず、失敗を許さない");

        foreach (var step in steps)
        {
            // 手順の段のキー（字下げ 8 か、手順の先頭の「- 」の直後）
            Regex
                .Matches(step, @"(?m)^      (?:- |  )[""']?(?:if|continue-on-error)[""']?\s*:.*$")
                .Select(match => match.Value.Trim())
                .Should()
                .BeEmpty($"{job} のビルドとテストの手順は必ず流れ、失敗すれば赤になる");
        }

        // 終了コードを隠す続き（|| true など）を書かない
        testStep
            .Should()
            .MatchRegex(
                $@"(?m)^        run: dotnet test .*{Regex.Escape($"--results-directory \"{resultsDirectory}\"")}\s*$",
                $"{job} のテストの呼び出しの後に何も続けない"
            );
    }

    /// <summary>どのテストのプロジェクトも Windows でちょうど 1 回流れ、Integration は厳格の Ubuntu でもちょうど 1 回流れる</summary>
    /// <remarks>
    /// <para>
    /// 1 つのジョブに収まらないテストのプロジェクトは、絞り込みで複数のジョブへ分けている（分け方と所要は
    /// <c>tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md</c>「MTP の実行器」）。式を片方だけ変える・ジョブを落とす・絞り込みの無い手順を足すと、
    /// 一部のテストが黙って流れなくなるか、2 回流れる。
    /// </para>
    /// <para>
    /// 呼び出しは、ci.yml の全部のジョブの <c>dotnet test</c> から集め（表に無いジョブの呼び出しも数える）、プロジェクトと OS の組ごとに
    /// <see cref="WorkflowTestFilters.FindProblem(IReadOnlyList{string})"/> で確かめる。数えないのは単発のテストの数えの 1 つだけで、
    /// 式の全文の一致で外す（名前の一部で外すと、似た式の手順が素通りする）。
    /// テストのプロジェクトは照合の行 <c>test-projects-run-on-mtp</c> と同じ関数で集める（写しを作らない）。
    /// </para>
    /// <para>
    /// Ubuntu のジョブはどれも厳格モード（<c>QUICKER_REQUIRE_DOCKER: "1"</c>）で流す。1 つでも外すと、そのジョブの実 DB のテストが
    /// コンテナの起動の失敗でスキップの緑に化ける。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "ci.yml はどのテストのプロジェクトも Windows でちょうど 1 回流し、Integration は厳格の Ubuntu でもちょうど 1 回流す（ジョブに分けた絞り込みに漏れと重なりが無い）"
    )]
    public void TestProjects_RunOnceOnWindowsAndIntegrationAlsoOnStrictLinux()
    {
        var workflow = ReadWorkflow("ci.yml");
        var jobs = Jobs(workflow);
        var calls = WorkflowTestFilters.Calls(workflow).ToList();
        var census = new WorkflowTestFilters.Call(
            "build-and-test",
            WindowsRunner,
            UnitTestProject,
            CensusFilter
        );

        calls
            .Where(call => call == census)
            .Should()
            .ContainSingle("単発のテストの数えはちょうど 1 つ");
        calls.Remove(census);

        // どのジョブが何をどの OS で流すか（表に無いジョブ・1 つのジョブの 2 つめの呼び出し・ほかの対象や OS は赤）
        calls
            .Select(call => (call.Job, call.RunsOn, call.Target))
            .Should()
            .BeEquivalentTo(
                CiTestJobs.Select(row => (row.Job, row.RunsOn, row.Project)),
                "テストを流すのは表のジョブだけで、1 つずつ"
            );

        // 組の過不足（テストのプロジェクトを足したら Windows のジョブが要る）と、組ごとの漏れ・重なり
        var groups = calls.GroupBy(call => (call.RunsOn, call.Target)).ToList();

        groups
            .Select(group => group.Key)
            .Should()
            .BeEquivalentTo(
                TestSupport
                    .Guards.ParityRows.TestProjectFiles()
                    .Select(path =>
                        (WindowsRunner, Path.GetRelativePath(Root, path).Replace('\\', '/'))
                    )
                    .Append((LinuxRunner, IntegrationProject)),
                "どのテストのプロジェクトも Windows で流し、Integration は Ubuntu でも流す"
            );

        foreach (var group in groups)
        {
            WorkflowTestFilters
                .FindProblem([.. group.Select(call => call.Filter)])
                .Should()
                .BeNull($"{group.Key} のジョブの絞り込みは、どのテストもちょうど 1 回流す");
        }

        foreach (var row in CiTestJobs)
        {
            var steps = JobSteps(jobs[row.Job]);
            var build = steps.FindIndex(step =>
                Regex.IsMatch(
                    step,
                    $@"(?m)^\s+run: dotnet build {Regex.Escape(row.BuildTarget)}\s*$"
                )
            );
            var test = steps.FindIndex(IsNamedTestStep);

            build.Should().BeGreaterThanOrEqualTo(0, $"{row.Job} にビルドの手順がある");
            test.Should().BeGreaterThan(build, $"{row.Job} のテストの手順はビルドの後");

            if (row.RunsOn == LinuxRunner)
            {
                steps[test]
                    .Should()
                    .MatchRegex(
                        @"(?m)^\s+QUICKER_REQUIRE_DOCKER: ""1""\s*$",
                        $"{row.Job} は厳格モードで流す（コンテナが動かなければ赤）"
                    );
            }
        }

        jobs.Values.SelectMany(ArtifactNames)
            .Should()
            .OnlyHaveUniqueItems("ci.yml の成果物の名前はジョブどうしで重ならない");
    }

    /// <summary>
    /// 変異テストのワークフローは定時と手動でだけ動き、毎晩と週 1 回の 2 つの定時を持つ。手動では 1 つの範囲を名指しでき（休止中の範囲も）、
    /// 範囲を決めるジョブは名指しの値を環境変数で受けて形を確かめる
    /// </summary>
    /// <remarks>
    /// 名指しの値を run の中に式で埋めると、値がシェルの文として解釈される。形を確かめないと、行列の値として任意の文字列が起動スクリプトの
    /// 引数に届く。名指しの入力が無いと、休止中の範囲の再開の合図（範囲のファイルを変えたら手で 1 回流す）の手段が無い。
    /// </remarks>
    [Fact(
        DisplayName = "mutation.yml のトリガーは schedule の 2 つ（毎晩・週 1 回）と workflow_dispatch だけで、手動では範囲を 1 つ名指しでき、その値は環境変数で受けて形を確かめる"
    )]
    public void Mutation_RunsOnlyOnScheduleAndDispatch()
    {
        var workflow = ReadWorkflow("mutation.yml");

        TopLevelBlockKeys(workflow, "on")
            .Should()
            .BeEquivalentTo(
                ["schedule", "workflow_dispatch"],
                "push・pull_request で数時間の変異テストを流さない"
            );
        Regex
            .Matches(workflow, @"(?m)^\s+- cron: ""(?<cron>[^""]+)""\s*$")
            .Select(match => match.Groups["cron"].Value)
            .Should()
            .Equal([MutationNightlyCron, MutationWeeklyCron], "毎晩の Model と週 1 回の Provider");
        Regex
            .IsMatch(
                workflow,
                @"(?m)^      target:\r?\n(?:        [^\r\n]*\r?\n)*?        type: string\r?\n"
            )
            .Should()
            .BeTrue("workflow_dispatch に 1 つの範囲を名指しする文字列の入力 target がある");

        var plan = JobSteps(Jobs(workflow)["plan"])
            .Single(step => step.Contains("id: pick", StringComparison.Ordinal));

        plan.Should()
            .Contain("TARGET: ${{ inputs.target }}", "名指しの値は環境変数で受ける")
            .And.Contain(
                "[[ ! \"$TARGET\" =~ ^[a-z0-9-]+$ ]]",
                "名指しの値の形を確かめてから行列にする"
            );
        plan[plan.IndexOf("run: |", StringComparison.Ordinal)..]
            .Should()
            .NotContain("${{ inputs.target }}", "名指しの値を run の中に式で埋めない");
    }

    /// <summary>変異テストのワークフローの GITHUB_TOKEN は読み取り専用で、同時実行の組は夜間のワークフローと別・取り消さない</summary>
    [Fact(
        DisplayName = "mutation.yml の permissions は contents: read だけで、concurrency は mutation- の組・取り消さない"
    )]
    public void Mutation_IsReadOnlyAndNotCancelled()
    {
        var workflow = ReadWorkflow("mutation.yml");

        TopLevelBlock(workflow, "permissions")
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Should()
            .Equal("contents: read");

        var concurrency = TopLevelBlock(workflow, "concurrency")
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToList();

        concurrency
            .Should()
            .Equal(
                [
                    "group: mutation-${{ github.event.schedule || inputs.target || inputs.scope }}",
                    "cancel-in-progress: false",
                ],
                "毎晩と週 1 回と名指しの範囲を別の組にし（長い週 1 回が毎晩を待たせない）、走っている夜の結果を取り消さない"
            );
    }

    /// <summary>変異テストのワークフローの各ジョブは、時間の上限を既定（360 分）に任せず明示する</summary>
    [Fact(DisplayName = "mutation.yml の各ジョブは timeout-minutes を 360 未満で明示する")]
    public void Mutation_JobsTimeOutExplicitly()
    {
        var jobs = Jobs(ReadWorkflow("mutation.yml"));

        jobs.Keys.Should().BeEquivalentTo(["plan", "mutation"]);

        foreach (var (job, body) in jobs)
        {
            var match = Regex.Match(body, @"(?m)^    timeout-minutes: (?<minutes>\d+)\s*$");

            match.Success.Should().BeTrue($"{job} に timeout-minutes がある");
            int.Parse(match.Groups["minutes"].Value, CultureInfo.InvariantCulture)
                .Should()
                .BeInRange(1, 359, $"{job} はジョブの上限（6 時間）の手前で止める");
        }
    }

    /// <summary>
    /// 変異テストは、ツールのマニフェストの版の Stryker を起動スクリプト（scripts/run-mutation.ps1）越しに範囲の設定と並列度 4 で呼び、
    /// 結果を if: always() の成果物に残す。点数で赤にする引数をコマンドに足さない
    /// </summary>
    /// <remarks>
    /// ワークフローが dotnet stryker を直に呼ぶと、テストだけのソリューションの写しを作る手順（Stryker が ../ のパスでテストを
    /// 0 件と数えるのを避ける）を通らない。版を書いた <c>dotnet tool install</c> はマニフェストと別の版を入れ得る。
    /// 並列度を書かないと Stryker の既定（コアの半分＝4 vCPU で 2）になり、Model でも時間の上限に届く見込み。
    /// <c>--break-at</c>・<c>-b</c>・<c>--threshold-*</c> は設定の thresholds を上書きする。
    /// ci.yml の build-and-test は、QuickER.Tests のテストの後に、起動スクリプトの <c>-TestsOnly</c> で同期の計画の範囲（provider-sync-selection）の環境のテストを
    /// 流す（Stryker の最初のテストの実行と同じ環境でだけ落ちるテストを、週 1 回の実行より前に PR で捕まえる）。
    /// 手順が無い・スイッチが無い・<c>continue-on-error</c> があると、その環境の失敗が週 1 回まで隠れる。
    /// </remarks>
    [Fact(
        DisplayName = "mutation.yml は tool restore の Stryker を起動スクリプトから範囲の設定と並列度 4 で呼び、点数で赤にせず、結果を成果物に残す。ci.yml は同じ起動スクリプトの -TestsOnly で同期の計画の範囲の環境のテストを QuickER.Tests のテストの後に流す"
    )]
    public void Mutation_RunsStrykerFromToolManifestAndKeepsReports()
    {
        var workflow = ReadWorkflow("mutation.yml");
        var job = Jobs(workflow)["mutation"];
        var steps = JobSteps(job);

        workflow
            .Should()
            .NotContain("dotnet tool install", "Stryker の版の正本は .config/dotnet-tools.json");

        // 起動スクリプトの範囲ごとの表の変数は、どのワークフローにも書かない（普段の CI・夜間で Docker を飛ばしたり種を減らしたりしない。
        // 厳格モードの QUICKER_REQUIRE_DOCKER は CI・夜間の ubuntu のジョブが立てるので、ここでは見ない）
        foreach (
            var file in Directory.EnumerateFiles(
                Path.Combine(Root, ".github", "workflows"),
                "*.yml"
            )
        )
        {
            File.ReadAllText(file)
                .Should()
                .NotContainAny(
                    MutationScriptVariables.Where(name => name != "QUICKER_REQUIRE_DOCKER"),
                    $"{Path.GetFileName(file)} は変異テストの起動スクリプトだけが立てる変数を書かない"
                )
                .And.NotContain(
                    MtpCommandLineOptionVariablePrefix,
                    $"{Path.GetFileName(file)} は MTP の設定の変数でテストを絞らない（普段の CI・夜間で流すテストが黙って減る）"
                );
        }
        workflow
            .Should()
            .NotContain(
                "dotnet stryker",
                "Stryker は起動スクリプトから呼ぶ（直に呼ぶとソリューションの写しを作る手順を通らない）"
            );
        steps
            .Where(step => Regex.IsMatch(step, @"(?m)^\s+run: dotnet tool restore\s*$"))
            .Should()
            .ContainSingle("Stryker はマニフェストから入れる");

        var strykerSteps = steps
            .Where(step => step.Contains(MutationScriptCall, StringComparison.Ordinal))
            .ToList();

        strykerSteps.Should().ContainSingle("変異テストの手順はちょうど 1 つ");

        var stryker = strykerSteps[0];

        Regex
            .IsMatch(stryker, @"(?m)^\s+working-directory:")
            .Should()
            .BeFalse("起動スクリプトが自分でリポジトリのルートへ移る");
        stryker
            .Should()
            .Contain(
                $"{MutationScriptCall} -Target ${{{{ matrix.target }}}} -OutputDirectory \"{MutationResultsDirectory}\" -Concurrency 4",
                "範囲の設定を選び、結果をランナーの一時領域へ書き、並列度を 4 vCPU に合わせる"
            );
        Regex
            .IsMatch(stryker, @"\s(?:--break-at|-b|--threshold-high|--threshold-low)\b")
            .Should()
            .BeFalse("点数で赤にする引数を足さない（設定の thresholds.break 0 が正本）");
        AssertTempOnRunnerTemp(stryker);
        AssertKeptArtifact(job, MutationResultsDirectory, "mutation");

        // ci.yml：変異テストの環境のテストは、起動スクリプトのスイッチで呼ぶ手順がちょうど 1 つ（QuickER.Tests のテストの後・失敗で赤）
        var ciSteps = JobSteps(Jobs(ReadWorkflow("ci.yml"))["build-and-test"]);
        var environmentSteps = ciSteps
            .Select((step, index) => (step, index))
            .Where(pair => pair.step.Contains(MutationScriptCall, StringComparison.Ordinal))
            .ToList();

        environmentSteps
            .Should()
            .ContainSingle("ci.yml の変異テストの環境のテストの手順はちょうど 1 つ");

        var (environmentStep, environmentIndex) = environmentSteps[0];

        environmentStep
            .Should()
            .Contain(
                $"{MutationScriptCall} -Target provider-sync-selection -TestsOnly -OutputDirectory \"${{{{ runner.temp }}}}/mutation-env\"",
                "Stryker を呼ばず、同期の計画の範囲の表の環境で表のテストだけを流す"
            )
            .And.NotContain("continue-on-error", "その環境の失敗で CI を赤にする");
        Regex
            .IsMatch(environmentStep, @"(?m)^\s+shell: pwsh\s*$")
            .Should()
            .BeTrue("起動スクリプトは pwsh で動かす");
        environmentIndex
            .Should()
            .BeGreaterThan(
                ciSteps.FindIndex(IsNamedTestStep),
                "QuickER.Tests のテストの後に流す（ビルドを使い回す）"
            );
        AssertTempOnRunnerTemp(environmentStep);
    }

    /// <summary>
    /// 起動スクリプトは、範囲のテストだけのソリューションの ../ を外した写しをルートに作ってから、ルートで Stryker を範囲の設定・写し・
    /// 並列度・ログつきで呼び、成功でも失敗でも写しを消し、Stryker の失敗を終了コードで伝える。写しの名前は .gitignore にある。
    /// 範囲ごとの表の環境変数は Stryker を呼ぶ間だけ立て（外し）、終わったら元へ戻し、実行の環境を結果のフォルダに書く。
    /// Stryker が失敗し、その 1 回の呼び出しがテストのサーバーを起動できなかった行をログへ足したときだけ、同じ引数・同じ環境でもう 1 回だけ呼ぶ
    /// </summary>
    /// <remarks>
    /// Stryker 5 は ../ で始まるパスのソリューションではテストを 0 件と数えて止まる。写しが残るとルートで引数なしの
    /// dotnet build / dotnet test がソリューションが 2 つで止まる。GitHub Actions の pwsh はネイティブコマンドの非 0 で止まらない。
    /// 偽の dotnet は呼ばれるたびに作業フォルダ・引数・写しの中身・環境変数を記録し、その呼び出しの終了コードで終わる。
    /// 呼び出し元は厳格モード（QUICKER_REQUIRE_DOCKER=1）と同期計画の種の数（7）と古い絞り込み（MTP の設定の変数の名前空間の添字 0 と 2・
    /// 除くクラスの添字 0 と 1）を立てておき、
    /// 同期の計画の 4 つの範囲（provider-sync-selection・provider-sync-selection-rules・provider-sync-rebuilds・provider-sync-steps）の行では、Stryker から厳格モードが見えず（QUICKER_SKIP_DOCKER と両立しない）、
    /// 種の数と絞り込みが表の値で上書きされ（絞り込みは表の名前空間と除くクラスの順にそれぞれ添字 0 から）、表より大きい添字の古い絞り込みは外れ
    /// （残ると余分な名前空間が足されたまま Stryker に届く）、終わった後は元の値に戻ることを見る。
    /// Model の範囲（model-constraint-names・model-entity・model-rest）と Provider の名前空間で絞る 6 つの範囲
    /// （provider-diff-service・provider-diff-rest・provider-rebuild-detector・provider-rest-main・provider-rest-sql・provider-sql-type-text）の行（どれも範囲ごとに違う設定を指す）では、
    /// QUICKER_ の変数は呼び出し元のまま届き、名前空間と除くクラスの絞り込みが表の値で上書きされ（それぞれ添字 0 から）、
    /// 表より大きい添字の古い名前空間・除くクラスは外れ（名前空間が 1 つの provider-sql-type-text と、除くクラスが 1 つの範囲で外れる）、
    /// 終わった後は元の値に戻ることを見る。
    /// 期待の値はスクリプトの表から読まずにここへ書く（表の値を写すと、表を壊しても緑のまま）。
    /// <c>-TestsOnly</c> の行は、Stryker の代わりに表のテストのプロジェクトを <c>dotnet test --no-build</c> で呼び（<c>--filter</c> を足さない。
    /// 流すテストは表の変数の絞り込みで決まり、xunit は名前空間の絞り込みと VSTest の絞り込みを混ぜると断る）、
    /// 写しを作らず、変数の立て外し・戻し・実行の環境の記録は Stryker の行と同じであることを見る（ci.yml が PR でこの経路を呼ぶ）。
    /// <para>
    /// <paramref name="calls"/> は偽の dotnet の呼び出しごとの結果を空白で並べる（「終了コード」か「ログの行の種類:終了コード」）。
    /// 種類 <c>start</c> はテストのサーバーを起動できなかった行を、<c>discover</c> はほかの理由でテストの発見に失敗した行を、
    /// <c>zero</c> はテストを 0 件と数えた行を、<c>found</c> は件数が 1 以上の行を、その呼び出しが Stryker のログ（結果のフォルダの logs/*.txt）へ足す。先頭の <c>stale</c> は、スクリプトを呼ぶ前からログに
    /// テストのサーバーを起動できなかった行があること。
    /// Stryker の MTP の実行器は、テストのサーバーの接続を固定の 30 秒だけ待ち、間に合わないとテストのサーバーを起動できなかったとして止まる。
    /// 呼び直すのはその形だけで、その行を足していない失敗（初回のテストの失敗・ほかの理由のテストの発見の失敗・テストを 0 件と数えた行だけの失敗など）・2 回目の失敗・
    /// 前からログにある行・<c>-TestsOnly</c>・成功は呼び直さない。期待（呼び出しの回数・成功か・呼び直しの記録）は行に書き、スクリプトと同じ式では導かない。
    /// 共通の表明（作業フォルダ・引数・写し・表の変数）は呼び出しごとに掛ける（呼び直しだけ別の環境で流れない）。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "run-mutation.ps1 は範囲のソリューションの写しを作ってからルートで Stryker を呼び（-TestsOnly なら写しを作らずに表のテストを流し）、範囲の環境変数をその間だけ立て、成否に依らず写しを消して環境を戻し、失敗を伝え、テストのサーバーを起動できずに止まった Stryker だけを 1 回呼び直す"
    )]
    [InlineData("model", "0", false, 1, true, 0)]
    [InlineData("model", "1", false, 1, false, 0)]
    [InlineData("model-constraint-names", "0", false, 1, true, 0)]
    [InlineData("model-constraint-names", "1", false, 1, false, 0)]
    [InlineData("model-entity", "0", false, 1, true, 0)]
    [InlineData("model-rest", "0", false, 1, true, 0)]
    [InlineData("provider-sync-selection", "0", false, 1, true, 0)]
    [InlineData("provider-sync-selection", "1", false, 1, false, 0)]
    [InlineData("provider-sync-selection", "0", true, 1, true, 0)]
    [InlineData("provider-sync-selection", "1", true, 1, false, 0)]
    [InlineData("provider-sync-selection-rules", "0", false, 1, true, 0)]
    [InlineData("provider-sync-rebuilds", "0", false, 1, true, 0)]
    [InlineData("provider-sync-steps", "0", false, 1, true, 0)]
    [InlineData("provider-sync-steps", "0", true, 1, true, 0)]
    [InlineData("provider-diff-service", "0", false, 1, true, 0)]
    [InlineData("provider-diff-rest", "0", false, 1, true, 0)]
    [InlineData("provider-rebuild-detector", "0", false, 1, true, 0)]
    [InlineData("provider-rebuild-detector", "1", false, 1, false, 0)]
    [InlineData("provider-rest-main", "0", false, 1, true, 0)]
    [InlineData("provider-rest-sql", "0", false, 1, true, 0)]
    [InlineData("provider-sql-type-text", "0", false, 1, true, 0)]
    [InlineData("model", "start:1 0", false, 2, true, 1)]
    [InlineData("model", "start:1 start:1", false, 2, false, 1)]
    [InlineData("model", "found:1", false, 1, false, 0)]
    [InlineData("model", "zero:1", false, 1, false, 0)]
    [InlineData("model", "discover:1", false, 1, false, 0)]
    [InlineData("model", "start:0", false, 1, true, 0)]
    [InlineData("model", "stale 1", false, 1, false, 0)]
    [InlineData("model", "stale start:1 0", false, 2, true, 1)]
    [InlineData("provider-sync-selection", "start:1 0", false, 2, true, 1)]
    [InlineData("provider-sync-selection", "start:1", true, 1, false, 0)]
    public void MutationScript_RunsStrykerOnRootCopyAndRemovesIt(
        string target,
        string calls,
        bool testsOnly,
        int expectedCalls,
        bool expectedSuccess,
        int expectedRetries
    )
    {
        var (solution, environmentAtStryker) = target switch
        {
            "provider-sync-selection"
            or "provider-sync-selection-rules"
            or "provider-sync-rebuilds"
            or "provider-sync-steps" => (
                "QuickER.TestsWithIntegration.slnx",
                "QUICKER_REQUIRE_DOCKER= QUICKER_SKIP_DOCKER=1 QUICKER_SYNC_FUZZ_SEEDS=100 QUICKER_SYNC_CAPNET_SEEDS=500 "
                    + SyncPlannerTestNamespaceVariables
                    + " commandLineOptions__filter-namespace__2= "
                    + SyncPlannerExcludedClassVariables
            ),
            // Model・Provider の名前空間で絞る範囲は QUICKER_ の変数を立ても外しもせず、記録する添字（名前空間の 0〜2・除くクラスの 0〜1）の
            // 絞り込みだけを上書き・外す
            _ when TestFilterVariablesByTarget.ContainsKey(target) => (
                "QuickER.TestsOnly.slnx",
                TestFilterEnvironmentAtStryker(TestFilterVariablesByTarget[target])
            ),
            _ => ("QuickER.TestsOnly.slnx", MutationScriptParentEnvironment),
        };
        var run = RunMutationScript(target, calls, testsOnly);

        if (expectedSuccess)
        {
            run.ExitCode.Should().Be(0, run.Output);
        }
        else
        {
            run.ExitCode.Should()
                .NotBe(
                    0,
                    "Stryker（-TestsOnly ならテスト）の失敗を終了コードで伝える\n" + run.Output
                );
        }

        run.Calls.Should()
            .HaveCount(
                expectedCalls,
                "呼び直すのは、失敗した Stryker がテストのサーバーを起動できなかった行をログへ足したときの 1 回だけ\n"
                    + run.Output
            );

        foreach (var call in run.Calls)
        {
            call.WorkingDirectory.Should()
                .Be(run.RepositoryRoot, "dotnet はルートを作業フォルダにして呼ぶ\n" + run.Output);

            if (testsOnly)
            {
                call.Arguments.Should()
                    .Be(
                        "test tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj --no-build --output detailed",
                        "範囲の表のテストのプロジェクトを、ビルドを使い回して流す（流すテストは表の変数の絞り込みで決まる。"
                            + "xunit は名前空間の絞り込みと VSTest の --filter を混ぜると断る）"
                    );
                call.CopiedProjects.Should()
                    .BeEmpty("-TestsOnly ではソリューションの写しを作らない");
            }
            else
            {
                call.Arguments.Should()
                    .Be(
                        $"stryker -f stryker/{target}.json -s {MutationSolutionCopy} -O {run.OutputDirectory} -c 3 --skip-version-check -L",
                        "範囲の設定・ルートの写し・結果のフォルダ（絶対パス）・並列度・ログのファイルを渡す（呼び直しも同じ引数）"
                    );
                call.CopiedProjects.Should()
                    .Equal(
                        StrykerSolutionProjects(solution).Select(path => path[3..]),
                        $"写しは範囲のソリューション（{solution}）の各パスから先頭の ../ を外したもの（ルートから同じプロジェクトを指す）"
                    );
                call.CopiedProjects.Should()
                    .OnlyContain(
                        path => File.Exists(Path.Combine(Root, path)),
                        "写しのパスはリポジトリのルートから実在のプロジェクトを指す"
                    );
            }

            call.Environment.Should()
                .Be(
                    environmentAtStryker,
                    "範囲の表の変数を Stryker を呼ぶ間だけ立て、外す（呼び直しの間も）\n"
                        + run.Output
                );
        }

        if (testsOnly)
        {
            File.Exists(
                    Path.Combine(
                        Root,
                        "tests",
                        "QuickER.Tests.Integration",
                        "QuickER.Tests.Integration.csproj"
                    )
                )
                .Should()
                .BeTrue("表のテストのプロジェクトは実在する");
            Directory
                .Exists(
                    Path.Combine(
                        Root,
                        "tests",
                        "QuickER.Tests.Integration",
                        "Dialects",
                        "SyncPlanFuzz"
                    )
                )
                .Should()
                .BeTrue("絞り込みの名前空間（フォルダに追従）のテストが実在する");
        }

        run.CopyLeftBehind.Should().BeFalse("成否に依らず実行の後に写しを消す");
        File.ReadAllLines(Path.Combine(Root, ".gitignore"))
            .Should()
            .Contain($"/{MutationSolutionCopy}", "写しは誤ってコミットされない");
        run.EnvironmentAfter.Should()
            .Be(MutationScriptParentEnvironment, "成否に依らず、呼び出し元の環境を元に戻す");

        if (expectedRetries > 0)
        {
            run.Output.Should()
                .Contain(MutationTestServerStartRetryWarning, "呼び直したことをジョブのログに残す");
        }
        else
        {
            run.Output.Should()
                .NotContain(
                    MutationTestServerStartRetryWarning,
                    "呼び直していないのに警告を出さない"
                );
        }

        using var record = System.Text.Json.JsonDocument.Parse(
            run.RunEnvironmentJson
                ?? throw new Xunit.Sdk.XunitException("run-environment.json が無い")
        );
        var root = record.RootElement;

        root.GetProperty("target").GetString().Should().Be(target);
        root.GetProperty("solution").GetString().Should().Be($"stryker/{solution}");
        string.Join(
                ' ',
                root.GetProperty("set")
                    .EnumerateObject()
                    .Select(variable => $"{variable.Name}={variable.Value.GetString()}")
            )
            .Should()
            .Be(
                SyncPlannerTargets.Contains(target)
                        ? "QUICKER_SKIP_DOCKER=1 QUICKER_SYNC_FUZZ_SEEDS=100 QUICKER_SYNC_CAPNET_SEEDS=500 "
                            + SyncPlannerTestFilterVariables
                    : TestFilterVariablesByTarget.ContainsKey(target)
                        ? string.Join(' ', TestFilterVariablesByTarget[target])
                    : "",
                "実行の環境に立てた変数を書く"
            );
        root.GetProperty("removed")
            .EnumerateArray()
            .Select(variable => variable.GetString())
            .Should()
            .Equal(
                SyncPlannerTargets.Contains(target)
                        ? ["QUICKER_REQUIRE_DOCKER", "commandLineOptions__filter-namespace__2"]
                    : TestFilterVariablesByTarget.ContainsKey(target)
                        ? StaleTestFiltersRemoved(TestFilterVariablesByTarget[target])
                    : [],
                "実行の環境に外した変数を書く（呼び出し元に残った絞り込みのうち、表が上書きしないもの）"
            );
        root.GetProperty("testServerStartRetries")
            .GetInt32()
            .Should()
            .Be(expectedRetries, "実行の環境に、呼び直した回数を書く（成否に依らず。要約が読む）");
    }

    /// <summary>
    /// 起動スクリプトは、無い範囲を Stryker を呼ぶ前に断り、写しも作らない。表に流すテストの無い範囲を <c>-TestsOnly</c> で呼んでも、
    /// 何もせずに断る（CI の範囲の取り違えを「何もしないで緑」にしない）
    /// </summary>
    [Theory(
        DisplayName = "run-mutation.ps1 は無い範囲と、-TestsOnly で流すテストを表に持たない範囲を、dotnet を呼ぶ前に断る"
    )]
    [InlineData("no-such-target", false)]
    [InlineData("model", true)]
    [InlineData("model-constraint-names", true)]
    [InlineData("provider-rebuild-detector", true)]
    public void MutationScript_RefusesUnknownTarget(string target, bool testsOnly)
    {
        var run = RunMutationScript(target, "0", testsOnly);

        run.ExitCode.Should().NotBe(0, run.Output);
        run.Calls.Should().BeEmpty("断る範囲では dotnet を呼ばない");
        run.CopyLeftBehind.Should().BeFalse();
        run.EnvironmentAfter.Should().Be(MutationScriptParentEnvironment, "環境を変えない");
    }

    /// <summary>
    /// 変異テストのジョブは Stryker の後に、前回の要約をキャッシュから戻し、地図の単位ごとに要約し（QuickER.Tests の入口を環境変数で呼ぶ）、
    /// 要約を次の実行へ渡す
    /// </summary>
    /// <remarks>
    /// 入口の絞り込みが外れると 0 件で終了コード 8（要約の手順が赤）、環境変数が欠けると入口は何もしないで緑になり要約が黙って消える。
    /// キャッシュの戻しと保存は同じ path と鍵の形（範囲ごと）でないと、前回の要約が見つからず増減が毎回「前回なし」になる。
    /// </remarks>
    [Fact(
        DisplayName = "mutation.yml は Stryker の後に前回の要約を戻し、地図の単位ごとに要約し、要約を次の実行へ渡す"
    )]
    public void Mutation_SummarizesByImpactMapUnit()
    {
        var steps = JobSteps(Jobs(ReadWorkflow("mutation.yml"))["mutation"]);
        var stryker = steps.FindIndex(step =>
            step.Contains(MutationScriptCall, StringComparison.Ordinal)
        );
        var restore = steps.FindIndex(step =>
            step.Contains("uses: actions/cache/restore@", StringComparison.Ordinal)
        );
        var summary = steps.FindIndex(step =>
            step.Contains(
                $"dotnet test tests/QuickER.Tests/QuickER.Tests.csproj --filter \"FullyQualifiedName~{nameof(TestSupport.MutationSummaryTests)}.{nameof(TestSupport.MutationSummaryTests.WriteSummary_FromEnvironment)}\"",
                StringComparison.Ordinal
            )
        );
        var save = steps.FindIndex(step =>
            step.Contains("uses: actions/cache/save@", StringComparison.Ordinal)
        );

        new[] { stryker, restore, summary, save }
            .Should()
            .BeInAscendingOrder("Stryker → 前回の要約を戻す → 要約する → 次の実行へ渡す")
            .And.NotContain(-1, "4 つの手順がそろっている");

        const string summaryDirectory = "${{ runner.temp }}/stryker/${{ matrix.target }}/summary";
        const string key = "mutation-summary-${{ matrix.target }}-${{ github.run_id }}";

        foreach (var (step, name) in new[] { (steps[restore], "戻し"), (steps[save], "保存") })
        {
            Regex
                .IsMatch(step, $@"(?m)^\s+path: {Regex.Escape(summaryDirectory)}\s*$")
                .Should()
                .BeTrue($"{name}は要約のフォルダを指す");
            Regex
                .IsMatch(step, $@"(?m)^\s+key: {Regex.Escape(key)}\s*$")
                .Should()
                .BeTrue($"{name}は範囲ごとの鍵を使う");
        }

        Regex
            .IsMatch(
                steps[restore],
                @"(?m)^\s+restore-keys: mutation-summary-\$\{\{ matrix\.target \}\}-\s*$"
            )
            .Should()
            .BeTrue("戻しは同じ範囲のいちばん新しい要約を前置きの鍵で探す");
        Regex
            .Match(steps[restore], @"actions/cache/restore@(?<pin>\S+ # \S+)")
            .Groups["pin"]
            .Value.Should()
            .Be(
                Regex
                    .Match(steps[save], @"actions/cache/save@(?<pin>\S+ # \S+)")
                    .Groups["pin"]
                    .Value,
                "戻しと保存は同じ版の actions/cache を使う"
            );

        foreach (
            var (variable, value) in new[]
            {
                (
                    TestSupport.MutationSummaryTests.ReportDirectoryVariable,
                    MutationResultsDirectory
                ),
                (TestSupport.MutationSummaryTests.TargetVariable, "${{ matrix.target }}"),
                (TestSupport.MutationSummaryTests.SummaryDirectoryVariable, summaryDirectory),
            }
        )
        {
            Regex
                .IsMatch(steps[summary], $@"(?m)^\s+{variable}: {Regex.Escape(value)}\s*$")
                .Should()
                .BeTrue($"要約の手順は {variable} を {value} にする（欠けると入口が何もしない）");
        }
    }

    /// <summary>CI は単発のテストの増減を報告し、数では赤にしない</summary>
    /// <remarks>
    /// build-and-test が、ビルドの後・テストの前に「基点の数を戻す → 数えて Step Summary に書く → main への push なら残す」を持つ。
    /// 数えの入口は数で表明しない（<see cref="TestSupport.OneOffTestCensusTests"/> の行 <c>oneoff-report-large-increase-only-reports</c>）ので、
    /// 段は入口が例外を出さない限り緑になる。段に continue-on-error を付けない（数えられないときは赤にする）。
    /// </remarks>
    [Fact(
        DisplayName = "ci.yml の build-and-test は単発のテストの増減を報告し、数では赤にしない（基点の数を戻し、数え、push なら残す）"
    )]
    public void OneOffTests_ReportedWithoutFailingOnCounts()
    {
        var steps = JobSteps(Jobs(ReadWorkflow("ci.yml"))["build-and-test"]);
        var build = steps.FindIndex(step =>
            step.Contains("run: dotnet build QuickER.slnx", StringComparison.Ordinal)
        );
        var restore = steps.FindIndex(step =>
            step.Contains("uses: actions/cache/restore@", StringComparison.Ordinal)
        );
        var census = steps.FindIndex(step =>
            step.Contains(
                $"dotnet test tests/QuickER.Tests/QuickER.Tests.csproj --no-build --filter \"FullyQualifiedName~{nameof(TestSupport.OneOffTestCensusTests)}.{nameof(TestSupport.OneOffTestCensusTests.WriteSummary_FromEnvironment)}\"",
                StringComparison.Ordinal
            )
        );
        var save = steps.FindIndex(step =>
            step.Contains("uses: actions/cache/save@", StringComparison.Ordinal)
        );
        var test = steps.FindIndex(IsNamedTestStep);

        new[] { build, restore, census, save, test }
            .Should()
            .BeInAscendingOrder("ビルド → 基点の数を戻す → 数えて報告する → 残す → テスト")
            .And.NotContain(-1, "5 つの手順がそろっている");

        const string directory = "${{ runner.temp }}/oneoff-tests";
        const string baseCommit =
            "${{ github.event_name == 'pull_request' && github.event.pull_request.base.sha || github.event.before }}";

        foreach (var (step, name) in new[] { (steps[restore], "戻し"), (steps[save], "保存") })
        {
            Regex
                .IsMatch(step, $@"(?m)^\s+path: {Regex.Escape(directory)}\s*$")
                .Should()
                .BeTrue($"{name}は同じパスを使う（キャッシュはパスが違うと当たらない）");
            Regex
                .IsMatch(step, @"actions/cache/(restore|save)@[0-9a-f]{40} # v\S+")
                .Should()
                .BeTrue($"{name}のアクションは commit SHA で固定する");
        }

        Regex
            .IsMatch(steps[restore], $@"(?m)^\s+key: oneoff-tests-{Regex.Escape(baseCommit)}\s*$")
            .Should()
            .BeTrue("戻しは基点（PR は向き先の先端・push は直前のコミット）の鍵で探す");
        Regex
            .IsMatch(steps[restore], @"(?m)^\s+restore-keys: oneoff-tests-\s*$")
            .Should()
            .BeTrue("基点の数が無ければ、前置きの鍵でいちばん新しい数を戻す（報告は近似と書く）");
        Regex
            .IsMatch(steps[save], @"(?m)^\s+key: oneoff-tests-\$\{\{ github\.sha \}\}\s*$")
            .Should()
            .BeTrue("保存はこのコミットの鍵");
        Regex
            .IsMatch(steps[save], @"(?m)^\s+if: github\.event_name == 'push'\s*$")
            .Should()
            .BeTrue("PR の数は main から読めないので、push のときだけ残す");
        Regex
            .Match(steps[restore], @"actions/cache/restore@(?<pin>\S+ # \S+)")
            .Groups["pin"]
            .Value.Should()
            .Be(
                Regex
                    .Match(steps[save], @"actions/cache/save@(?<pin>\S+ # \S+)")
                    .Groups["pin"]
                    .Value,
                "戻しと保存は同じ版の actions/cache を使う"
            );

        foreach (
            var (variable, value) in new[]
            {
                (TestSupport.OneOffTestCensusTests.DirectoryVariable, directory),
                (TestSupport.OneOffTestCensusTests.CommitVariable, "${{ github.sha }}"),
                (TestSupport.OneOffTestCensusTests.BaseCommitVariable, baseCommit),
            }
        )
        {
            Regex
                .IsMatch(steps[census], $@"(?m)^\s+{variable}: {Regex.Escape(value)}\s*$")
                .Should()
                .BeTrue(
                    $"数えの手順は {variable} を {value} にする（欠けると入口が何もしないか、基点を名指しできない）"
                );
        }

        foreach (
            var (step, name) in new[]
            {
                (steps[restore], "戻し"),
                (steps[census], "数え"),
                (steps[save], "保存"),
            }
        )
        {
            Regex
                .IsMatch(step, @"(?m)^\s+continue-on-error:")
                .Should()
                .BeFalse(
                    $"{name}の手順は continue-on-error に頼らない（数えられないときは赤にし、数では入口が赤にしない）"
                );
        }

        steps[census]
            .Should()
            .NotContain(
                "--ignore-exit-code",
                "数えの入口の失敗（道具が動かない）を緑に化けさせない"
            );
    }

    /// <summary>
    /// 毎晩の変異テストの cron（04:16 UTC の直後。定時の起動の遅れでジョブが 04:16 UTC をまたがないように：
    /// tests/QuickER.Tests/TestSupport/CLAUDE.md「変異テスト（Stryker.NET）」）
    /// </summary>
    internal const string MutationNightlyCron = "17 5 * * *";

    /// <summary>週 1 回の変異テストの cron（毎晩と同じ理由で 04:16 UTC の直後）</summary>
    internal const string MutationWeeklyCron = "47 5 * * 6";

    /// <summary>CI のテストが TRX を書くフォルダ（テストの手順と保存の手順で同じ値）</summary>
    private const string CiResultsDirectory = "${{ runner.temp }}/test-results";

    /// <summary>QuickER.Tests のプロジェクト（リポジトリのルートからの相対パス）</summary>
    private const string UnitTestProject = "tests/QuickER.Tests/QuickER.Tests.csproj";

    /// <summary>QuickER.Tests.Integration のプロジェクト（リポジトリのルートからの相対パス）</summary>
    private const string IntegrationProject =
        "tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj";

    /// <summary>ci.yml の Windows のジョブの <c>runs-on</c></summary>
    private const string WindowsRunner = "windows-latest";

    /// <summary>ci.yml の実 DB のジョブの <c>runs-on</c></summary>
    private const string LinuxRunner = "ubuntu-latest";

    /// <summary>単発のテストの数えの手順の絞り込みの式（全文）</summary>
    private const string CensusFilter =
        "FullyQualifiedName~"
        + nameof(TestSupport.OneOffTestCensusTests)
        + "."
        + nameof(TestSupport.OneOffTestCensusTests.WriteSummary_FromEnvironment);

    /// <summary>ci.yml のジョブの表：ジョブ・OS・ビルドの対象・流すテストのプロジェクト（絞り込みの式は写さず、集まりの形で確かめる）</summary>
    private static readonly (
        string Job,
        string RunsOn,
        string BuildTarget,
        string Project
    )[] CiTestJobs =
    [
        ("build-and-test", WindowsRunner, "QuickER.slnx", UnitTestProject),
        ("unit-tests-codegen-names", WindowsRunner, UnitTestProject, UnitTestProject),
        ("unit-tests-codegen-rest", WindowsRunner, UnitTestProject, UnitTestProject),
        (
            "integration-tests-windows-sync-remote",
            WindowsRunner,
            IntegrationProject,
            IntegrationProject
        ),
        (
            "integration-tests-windows-sync-rest",
            WindowsRunner,
            IntegrationProject,
            IntegrationProject
        ),
        ("integration-tests-windows-rest", WindowsRunner, IntegrationProject, IntegrationProject),
        ("integration-tests-linux-sync", LinuxRunner, IntegrationProject, IntegrationProject),
        ("integration-tests-linux-parity", LinuxRunner, IntegrationProject, IntegrationProject),
        ("integration-tests-linux-rest", LinuxRunner, IntegrationProject, IntegrationProject),
    ];

    /// <summary>ci.yml のジョブの名前（表の順）</summary>
    public static TheoryData<string> CiTestJobNames => [.. CiTestJobs.Select(row => row.Job)];

    /// <summary>Windows のテストの手順（ワークフロー・ジョブ・呼び出し）。ci.yml の行はジョブの表から作る</summary>
    public static TheoryData<string, string, string> WindowsTestSteps =>
        [
            .. CiTestJobs
                .Where(row => row.RunsOn == WindowsRunner)
                .Select(row => ("ci.yml", row.Job, $"dotnet test {row.Project} --no-build")),
            ("publish.yml", "publish", $"dotnet test {UnitTestProject} --no-build"),
            ("release.yml", "release", $"dotnet test {UnitTestProject} -c Release --no-build"),
        ];

    /// <summary>手順の名前が「テスト」か</summary>
    private static bool IsNamedTestStep(string step) =>
        Regex.IsMatch(step, @"^\s*- name: テスト\s*$", RegexOptions.Multiline);

    /// <summary>ジョブの名前が「テスト」の手順</summary>
    private static List<string> NamedTestSteps(string jobBody) =>
        JobSteps(jobBody).Where(IsNamedTestStep).ToList();

    /// <summary>ジョブが保存する成果物の名前（upload-artifact の手順の <c>name:</c>）</summary>
    private static IEnumerable<string> ArtifactNames(string jobBody) =>
        JobSteps(jobBody)
            .Where(step =>
                step.Contains("uses: actions/upload-artifact@", StringComparison.Ordinal)
            )
            .Select(step => Regex.Match(step, @"(?m)^\s+name: (?<name>\S+)\s*$"))
            .Where(match => match.Success)
            .Select(match => match.Groups["name"].Value);

    /// <summary>変異テストが結果を書くフォルダ（Stryker の手順と保存の手順で同じ値）</summary>
    private const string MutationResultsDirectory =
        "${{ runner.temp }}/stryker/${{ matrix.target }}";

    /// <summary>変異テストの起動スクリプトの呼び方（mutation.yml の手順と手元の実行が呼ぶ）</summary>
    private const string MutationScriptCall = "./scripts/run-mutation.ps1";

    /// <summary>起動スクリプトが実行の間だけルートに作るテストだけのソリューションの写しの名前</summary>
    private const string MutationSolutionCopy = "QuickER.TestsOnly.stryker.slnx";

    /// <summary>起動スクリプトが、テストのサーバーを起動できずに止まった Stryker を呼び直す前に出す警告の決まった部分</summary>
    private const string MutationTestServerStartRetryWarning =
        "テストのサーバーを起動できずに止まった";

    /// <summary>Stryker のテストだけのソリューション（正本）のプロジェクトのパスの並び</summary>
    private static IReadOnlyList<string> StrykerSolutionProjects(string solution) =>
        ProjectPathsOf(Path.Combine(Root, "stryker", solution));

    /// <summary>
    /// 起動スクリプトの範囲ごとの表が立てる・外す環境変数（偽の dotnet と呼び出し元が記録する順）。
    /// 後ろの 5 つは、表の TestNamespaces・ExcludedTestClasses からスクリプトが組み立てる MTP の設定の変数（流すテストを名前空間で絞り、クラスを除く）
    /// </summary>
    private static readonly string[] MutationScriptVariables =
    [
        "QUICKER_REQUIRE_DOCKER",
        "QUICKER_SKIP_DOCKER",
        "QUICKER_SYNC_FUZZ_SEEDS",
        "QUICKER_SYNC_CAPNET_SEEDS",
        "commandLineOptions__filter-namespace__0",
        "commandLineOptions__filter-namespace__1",
        "commandLineOptions__filter-namespace__2",
        "commandLineOptions__filter-not-class__0",
        "commandLineOptions__filter-not-class__1",
    ];

    /// <summary>MTP がコマンドラインの引数として読む設定の環境変数の前置き（どのワークフローにも書かない）</summary>
    private const string MtpCommandLineOptionVariablePrefix = "commandLineOptions__";

    /// <summary>
    /// 起動スクリプトを呼ぶ前に呼び出し元が立てておく環境（厳格モードと種の数と、古い名前空間の絞り込みの 1 つ目と 3 つ目と、古い除くクラスの 2 つ。ほかは立てない）。
    /// 同期の計画の範囲では、名前空間の 1 つ目は表の値で上書きされ、表より大きい添字の 3 つ目と、表が持たない除くクラスの 2 つは外される。
    /// Model・Provider の名前空間で絞る範囲では、表が持つ添字の名前空間・除くクラスは表の値で上書きされ、表より大きい添字は外される。
    /// どの範囲でも、終わった後に元へ戻ることを見る
    /// </summary>
    private const string MutationScriptParentEnvironment =
        "QUICKER_REQUIRE_DOCKER=1 QUICKER_SKIP_DOCKER= QUICKER_SYNC_FUZZ_SEEDS=7 QUICKER_SYNC_CAPNET_SEEDS= commandLineOptions__filter-namespace__0=Stale.Namespace commandLineOptions__filter-namespace__1= commandLineOptions__filter-namespace__2=Stale.Extra commandLineOptions__filter-not-class__0=Stale.Class commandLineOptions__filter-not-class__1=Stale.ExtraClass";

    /// <summary>.slnx のプロジェクトのパスの並び（書かれた順）</summary>
    private static IReadOnlyList<string> ProjectPathsOf(string solutionPath) =>
        [
            .. System
                .Xml.Linq.XDocument.Load(solutionPath)
                .Descendants("Project")
                .Select(project => (string?)project.Attribute("Path") ?? ""),
        ];

    /// <summary>ジョブが path の結果を、if: always() と保持日数つきの upload-artifact（ちょうど 1 つ）で残すことを表明する</summary>
    private static void AssertKeptArtifact(string jobBody, string path, string job)
    {
        var uploads = JobSteps(jobBody)
            .Where(step =>
                step.Contains("uses: actions/upload-artifact@", StringComparison.Ordinal)
            )
            .ToList();

        uploads.Should().ContainSingle($"{job} に結果を保存する手順がちょうど 1 つある");
        Regex
            .IsMatch(uploads[0], @"(?m)^\s+if: always\(\)\s*$")
            .Should()
            .BeTrue($"{job} は失敗した実行にも結果を残す");
        Regex
            .IsMatch(uploads[0], $@"(?m)^\s+path: {Regex.Escape(path)}\s*$")
            .Should()
            .BeTrue($"{job} は手順が書いた結果を保存する");
        Regex
            .IsMatch(uploads[0], @"(?m)^\s+retention-days: [1-9][0-9]*\s*$")
            .Should()
            .BeTrue($"{job} は保持日数を持つ");
    }

    /// <summary>リリースのタグはビルドしたコミットに付ける</summary>
    [Fact(DisplayName = "release.yml の gh release create はタグをビルドしたコミットへ付ける")]
    public void ReleaseTag_TargetsBuiltCommit()
    {
        Regex
            .Matches(ReadWorkflow("release.yml"), @"gh release create[^\r\n]*")
            .Select(match => match.Value)
            .Should()
            .ContainSingle()
            .Which.Should()
            .Contain("--target \"${{ github.sha }}\"");
    }

    /// <summary>既存リリースの照会の失敗を「既存リリースなし」と取り違えない</summary>
    /// <remarks>
    /// 取り違えると差分更新用の取得を飛ばし、差分更新パッケージの無いリリースが成功扱いで出る。
    /// GitHub Actions の pwsh はネイティブコマンドの非 0 で止まらないので、直後に終了コードを見る。
    /// </remarks>
    [Fact(DisplayName = "release.yml は既存リリースの照会（gh api）の失敗で止まる")]
    public void ExistingReleaseLookup_FailsOnGhApiError()
    {
        ReadWorkflow("release.yml")
            .Should()
            .MatchRegex(
                @"gh api [^\r\n]*\r?\n(?:[ ]*#[^\r\n]*\r?\n)*[ ]*if \(\$LASTEXITCODE -ne 0\) \{[^\r\n]*exit 1 \}"
            );
    }

    /// <summary>公開済みの版の確認は本番の公開だけで push の前に走り、push は --skip-duplicate を残す</summary>
    [Fact(
        DisplayName = "publish.yml は push の前に公開済みの版を確認し、push は --skip-duplicate のまま"
    )]
    public void Publish_ChecksPublishedVersionBeforePush()
    {
        var workflow = ReadWorkflow("publish.yml");
        var check = Regex.Match(
            workflow,
            @"if: \$\{\{ inputs\.dry_run == false \}\}\r?\n[ ]*run: \./scripts/check-unpublished-version\.ps1 -NupkgDirectory "
        );
        var push = workflow.IndexOf("dotnet nuget push", StringComparison.Ordinal);

        check
            .Success.Should()
            .BeTrue(
                "確認は dry_run=false のときだけ走る（dry_run は nuget.org の状態に依存しない）"
            );
        push.Should().BeGreaterThan(check.Index, "確認は push より前に置く");
        workflow.Should().Contain("--skip-duplicate", "途中で失敗した公開をやり直せるように残す");

        var pushLine = Regex.Match(workflow, @"(?m)^[^\r\n#]*dotnet nuget push [^\r\n]*").Value;
        var timeout = Regex.Match(pushLine, @"--timeout (?<seconds>\d+)\b");

        timeout
            .Success.Should()
            .BeTrue(
                "push は既定の 300 秒より長い上限を持つ（0.6.0 の本番で 43 MB の CLI が 300 秒で切られた）"
            );
        int.Parse(timeout.Groups["seconds"].Value, CultureInfo.InvariantCulture)
            .Should()
            .BeGreaterThanOrEqualTo(600);
        workflow
            .Should()
            .MatchRegex(
                @"(?m)^\s+\$packages = [^\r\n]*\| Sort-Object \{ \$_\.Name -like 'QuickER\.Cli\.\*' \}, Name\)",
                "CLI を最後に送り、大きい CLI が詰まってもランタイムは出す"
            );
    }

    /// <summary>公開済みの版の確認は、全部が公開済みのときと照会できないときだけ止める</summary>
    /// <remarks>
    /// 全部が公開済みなら VersionPrefix の上げ忘れ（push の --skip-duplicate が全部を飛ばして成功になる）。
    /// 一部だけなら途中で失敗した公開のやり直しなので続ける。照会の失敗は判断できないので止める。
    /// </remarks>
    [Theory(
        DisplayName = "check-unpublished-version.ps1 は全部が公開済みのときと照会の失敗だけで止まる"
    )]
    [InlineData("all-published", false)]
    [InlineData("partially-published", true)]
    [InlineData("none-published", true)]
    [InlineData("other-version-published", true)]
    [InlineData("feed-error", false)]
    public void CheckUnpublishedVersion_StopsOnlyWhenEverythingIsPublished(
        string scenario,
        bool shouldContinue
    )
    {
        // 公開するのは QuickER.Alpha 1.2.0 と QuickER.Beta 1.2.0 の 2 本。値は flat container の versions
        // （null は 500 を返す・キーが無ければ 404 を返す）
        var feed = scenario switch
        {
            "all-published" => new Dictionary<string, string[]?>
            {
                ["quicker.alpha"] = ["1.1.0", "1.2.0"],
                ["quicker.beta"] = ["1.2.0"],
            },
            "partially-published" => new Dictionary<string, string[]?>
            {
                ["quicker.alpha"] = ["1.2.0"],
            },
            "none-published" => new Dictionary<string, string[]?>(),
            "other-version-published" => new Dictionary<string, string[]?>
            {
                ["quicker.alpha"] = ["1.1.0"],
                ["quicker.beta"] = ["1.1.0"],
            },
            "feed-error" => new Dictionary<string, string[]?> { ["quicker.alpha"] = null },
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var run = RunCheckUnpublishedVersion(
            feed,
            ("QuickER.Alpha", "1.2.0"),
            ("QuickER.Beta", "1.2.0")
        );

        if (shouldContinue)
        {
            run.ExitCode.Should().Be(0, run.Output);
        }
        else
        {
            run.ExitCode.Should().NotBe(0, run.Output);
        }

        if (scenario == "partially-published")
        {
            // 公開済みの名前を出してから続ける（push で飛ばされるものが分かる）
            run.Output.Should().Contain("やり直し").And.Contain("QuickER.Alpha 1.2.0");
        }
    }

    /// <summary>夜間に流すテストの目印の絞り込み（<c>NightlyEngine=true</c>）</summary>
    private const string NightlyEngineFilter =
        NightlyEngineTrait.Name + "=" + NightlyEngineTrait.Selected;

    /// <summary>夜間のワークフローのジョブと、それが流すテストのプロジェクトと絞り込み</summary>
    /// <remarks>
    /// 式はワークフローと同じ全文で書く。集まりに漏れと重なりが無いことは <see cref="Nightly_JobsRunEachEngineOnce"/> が見る。
    /// </remarks>
    internal static readonly IReadOnlyDictionary<
        string,
        (string Project, string Filter)
    > NightlyJobs = new Dictionary<string, (string Project, string Filter)>
    {
        ["integration-nightly-dsl"] = (
            IntegrationProject,
            $"{NightlyEngineFilter}&FullyQualifiedName~NamedQueryDslConditionFuzz"
        ),
        ["integration-nightly-sync"] = (
            IntegrationProject,
            $"{NightlyEngineFilter}&FullyQualifiedName!~NamedQueryDslConditionFuzz&FullyQualifiedName~.Sync"
        ),
        ["integration-nightly-rest"] = (
            IntegrationProject,
            $"{NightlyEngineFilter}&FullyQualifiedName!~NamedQueryDslConditionFuzz&FullyQualifiedName!~.Sync"
        ),
        ["unit-nightly-dsl"] = (
            UnitTestProject,
            $"{NightlyEngineFilter}&FullyQualifiedName~DslConditionFuzz"
        ),
        ["unit-nightly-rest"] = (
            UnitTestProject,
            $"{NightlyEngineFilter}&FullyQualifiedName!~DslConditionFuzz"
        ),
    };

    /// <summary>夜間のジョブが TRX を書くフォルダ（テストの手順と保存の手順で同じ値）</summary>
    private const string NightlyResultsDirectory = "${{ runner.temp }}/nightly-results";

    /// <summary>手順の本文が TEMP と TMP をランナーの一時領域へ向けていることを表明する（ci.yml と nightly.yml で共有）</summary>
    private static void AssertTempOnRunnerTemp(string stepBody)
    {
        Regex
            .IsMatch(stepBody, @"(?m)^\s+TEMP: \$\{\{ runner\.temp \}\}$")
            .Should()
            .BeTrue("TEMP はランナーの一時領域を指す");
        Regex
            .IsMatch(stepBody, @"(?m)^\s+TMP: \$\{\{ runner\.temp \}\}$")
            .Should()
            .BeTrue("TMP はランナーの一時領域を指す");
    }

    /// <summary>ワークフローの uses の値（出てくる順）</summary>
    internal static List<string> UsesLines(string workflow) =>
        Regex
            .Matches(workflow, @"(?m)^\s*(?:-\s+)?uses:\s*(?<value>\S[^\r\n]*?)\s*$")
            .Select(match => match.Groups["value"].Value)
            .ToList();

    /// <summary>最上位のキーの本文の行（次の最上位のキーの手前まで）</summary>
    internal static List<string> TopLevelBlock(string workflow, string key)
    {
        var lines = workflow.ReplaceLineEndings("\n").Split('\n');
        var start = Array.FindIndex(lines, line => line == key + ":");

        start.Should().BeGreaterThanOrEqualTo(0, $"最上位のキー {key} がある");

        return lines
            .Skip(start + 1)
            .TakeWhile(line => line.Length == 0 || line[0] == ' ' || line[0] == '#')
            .ToList();
    }

    /// <summary>最上位のキーの直下（字下げ 2）のキー</summary>
    private static List<string> TopLevelBlockKeys(string workflow, string key) =>
        TopLevelBlock(workflow, key)
            .Select(line => Regex.Match(line, @"^  (?<key>[\w-]+):"))
            .Where(match => match.Success)
            .Select(match => match.Groups["key"].Value)
            .ToList();

    /// <summary>jobs のジョブごとの本文（ジョブ名 → 本文）</summary>
    internal static Dictionary<string, string> Jobs(string workflow)
    {
        var jobs = new Dictionary<string, string>(StringComparer.Ordinal);
        string? current = null;
        var body = new StringBuilder();

        foreach (var line in TopLevelBlock(workflow, "jobs"))
        {
            var header = Regex.Match(line, @"^  (?<job>[\w-]+):\s*$");

            if (header.Success)
            {
                if (current is not null)
                {
                    jobs[current] = body.ToString();
                }

                current = header.Groups["job"].Value;
                body.Clear();
                continue;
            }

            body.Append(line).Append('\n');
        }

        if (current is not null)
        {
            jobs[current] = body.ToString();
        }

        return jobs;
    }

    /// <summary>ジョブの steps を手順ごとの本文に分ける（字下げ 6 の <c>- </c> で始まる行から次の手順の手前まで）</summary>
    private static List<string> JobSteps(string jobBody) =>
        Regex.Split(jobBody, @"(?m)^(?=      - )").Skip(1).ToList();

    /// <summary>ジョブの中の dotnet test の手順（ちょうど 1 つ）の本文</summary>
    internal static string NightlyTestStep(string jobBody)
    {
        var steps = JobSteps(jobBody)
            .Where(step => step.Contains("dotnet test", StringComparison.Ordinal))
            .ToList();

        steps.Should().ContainSingle("ジョブの dotnet test の手順はちょうど 1 つ");

        return steps[0];
    }

    /// <summary>ワークフローの本文を読む</summary>
    internal static string ReadWorkflow(string fileName) =>
        File.ReadAllText(Path.Combine(Root, ".github", "workflows", fileName));

    /// <summary>pack-packages.ps1 の一覧に並ぶ csproj のファイル名を、並び順のまま読む</summary>
    private static IReadOnlyList<string> PackScriptProjectFileNames()
    {
        var names = Regex
            .Matches(File.ReadAllText(PackScriptPath), @"'src/[^/']+/(?<name>[^/']+\.csproj)'")
            .Select(match => match.Groups["name"].Value)
            .ToList();

        names.Should().NotBeEmpty("pack-packages.ps1 から一覧を読み取れなかった");

        return names;
    }

    /// <summary>偽の dotnet の 1 回の呼び出しの記録</summary>
    /// <param name="WorkingDirectory">呼ばれたときの作業フォルダ</param>
    /// <param name="Arguments">受けた引数（空白でつなぐ）</param>
    /// <param name="CopiedProjects">呼ばれたときにルートにあった写しのプロジェクトのパス</param>
    /// <param name="Environment">呼ばれたときに見えた表の変数（「名前=値」を空白でつなぐ）</param>
    private sealed record MutationDotnetCall(
        string WorkingDirectory,
        string Arguments,
        IReadOnlyList<string> CopiedProjects,
        string Environment
    );

    /// <summary>変異テストの起動スクリプトを偽の dotnet で動かした結果</summary>
    /// <param name="ExitCode">スクリプトの終了コード</param>
    /// <param name="Output">スクリプトの出力</param>
    /// <param name="RepositoryRoot">偽のリポジトリのルート</param>
    /// <param name="OutputDirectory">結果のフォルダとして解かれるはずの絶対パス</param>
    /// <param name="Calls">偽の dotnet の呼び出しの記録（呼ばれた順。呼ばれなければ空）</param>
    /// <param name="CopyLeftBehind">スクリプトの後に写しがルートに残っているか</param>
    /// <param name="EnvironmentAfter">スクリプトの後の呼び出し元の表の変数（「名前=値」を空白でつなぐ）</param>
    /// <param name="RunEnvironmentJson">結果のフォルダの run-environment.json の本文（無ければ null）</param>
    private sealed record MutationScriptRun(
        int ExitCode,
        string Output,
        string RepositoryRoot,
        string OutputDirectory,
        IReadOnlyList<MutationDotnetCall> Calls,
        bool CopyLeftBehind,
        string EnvironmentAfter,
        string? RunEnvironmentJson
    );

    /// <summary>同期の計画の 4 つの範囲（起動スクリプトの表で同じ設定を指す。期待の値はここに書き、表から読まない）</summary>
    private static readonly string[] SyncPlannerTargets =
    [
        "provider-sync-selection",
        "provider-sync-selection-rules",
        "provider-sync-rebuilds",
        "provider-sync-steps",
    ];

    /// <summary>
    /// 同期の計画の範囲で起動スクリプトが立てる、流すテストを名前空間で絞りクラスを除く MTP の設定の変数（表の TestNamespaces・ExcludedTestClasses の順にそれぞれ添字 0 から。
    /// 期待の値はここに書き、表から読まない）
    /// </summary>
    private const string SyncPlannerTestFilterVariables =
        SyncPlannerTestNamespaceVariables + " " + SyncPlannerExcludedClassVariables;

    /// <summary>同期の計画の範囲で起動スクリプトが立てる、名前空間の変数</summary>
    private const string SyncPlannerTestNamespaceVariables =
        "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider* commandLineOptions__filter-namespace__1=QuickER.Tests.Integration.Dialects.SyncPlanFuzz";

    /// <summary>同期の計画の範囲で起動スクリプトが立てる、除くクラスの変数</summary>
    private const string SyncPlannerExcludedClassVariables =
        "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectIdentifierTableTests";

    /// <summary>
    /// 絞り込みの変数だけを立てる範囲（Model の 3 つと Provider の 6 つ）ごとの、起動スクリプトが立てる MTP の設定の変数
    /// （表の TestNamespaces・ExcludedTestClasses の順にそれぞれ添字 0 から。範囲ごとに違う設定を指す。期待の値はここに書き、表から読まない）
    /// </summary>
    private static readonly Dictionary<string, string[]> TestFilterVariablesByTarget = new()
    {
        ["model-constraint-names"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Model",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.Mcp.Tools",
            "commandLineOptions__filter-namespace__2=QuickER.Tests.Gui.ViewModels",
            "commandLineOptions__filter-namespace__3=QuickER.Tests.Gui.Services.FormatRoundTrip",
            "commandLineOptions__filter-namespace__4=QuickER.Tests.Provider",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
            "commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectIdentifierTableTests",
            "commandLineOptions__filter-not-class__2=QuickER.Tests.Gui.Services.FormatRoundTrip.FormatSameDatabaseTests",
            "commandLineOptions__filter-not-class__3=QuickER.Tests.Mcp.Tools.ToolRoundTripTests",
            "commandLineOptions__filter-not-class__4=QuickER.Tests.Mcp.Tools.ToolNameFormTests",
            "commandLineOptions__filter-not-class__5=QuickER.Tests.Provider.IdentifierLimitEntryTests",
            "commandLineOptions__filter-not-class__6=QuickER.Tests.Mcp.Tools.QueryToolGenerationRuleTests",
            "commandLineOptions__filter-not-class__7=QuickER.Tests.Gui.Services.FormatRoundTrip.FormatShapeMermaidTests",
            "commandLineOptions__filter-not-class__8=QuickER.Tests.Gui.Services.FormatRoundTrip.FormatShapeCSharpReverseTests",
            "commandLineOptions__filter-not-class__9=QuickER.Tests.Gui.Services.FormatRoundTrip.FormatShapeDbmlTests",
        ],
        ["model-entity"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Model",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.Db.UI.ImportSync",
            "commandLineOptions__filter-namespace__2=QuickER.Tests.Mcp.Tools",
            "commandLineOptions__filter-namespace__3=QuickER.Tests.Gui.ViewModels",
            "commandLineOptions__filter-namespace__4=QuickER.Tests.Gui.Services.FormatRoundTrip",
            "commandLineOptions__filter-namespace__5=QuickER.Tests.Provider",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
            "commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectIdentifierTableTests",
            "commandLineOptions__filter-not-class__2=QuickER.Tests.Gui.Services.FormatRoundTrip.FormatSameDatabaseTests",
        ],
        ["model-rest"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Model",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.Mcp.Tools",
            "commandLineOptions__filter-namespace__2=QuickER.Tests.Gui.ViewModels",
            "commandLineOptions__filter-namespace__3=QuickER.Tests.Gui.Services.FormatRoundTrip",
            "commandLineOptions__filter-namespace__4=QuickER.Tests.Provider",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
            "commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectIdentifierTableTests",
            "commandLineOptions__filter-not-class__2=QuickER.Tests.Gui.Services.FormatRoundTrip.FormatSameDatabaseTests",
            "commandLineOptions__filter-not-class__3=QuickER.Tests.Mcp.Tools.ToolRoundTripTests",
            "commandLineOptions__filter-not-class__4=QuickER.Tests.Mcp.Tools.ToolNameFormTests",
        ],
        ["provider-diff-service"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.Db.UI.ImportSync",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
            "commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectIdentifierTableTests",
        ],
        ["provider-diff-rest"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.CodeReverse.CSharp",
            "commandLineOptions__filter-namespace__2=QuickER.Tests.Db.UI.ImportSync",
            "commandLineOptions__filter-namespace__3=QuickER.Tests.Provider.SqlServer",
            "commandLineOptions__filter-namespace__4=QuickER.Tests.Gui.Services.FormatRoundTrip",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
            "commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectDdlTableTests",
            "commandLineOptions__filter-not-class__2=QuickER.Tests.Provider.DialectIdentifierTableTests",
        ],
        ["provider-rebuild-detector"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.Provider.Sqlite",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
            "commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectIdentifierTableTests",
        ],
        ["provider-rest-main"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.GeneratedBinaryFixture",
            "commandLineOptions__filter-namespace__2=QuickER.Tests.Provider.MySql",
            "commandLineOptions__filter-namespace__3=QuickER.Tests.Provider.Oracle",
            "commandLineOptions__filter-namespace__4=QuickER.Tests.Docs",
            "commandLineOptions__filter-namespace__5=QuickER.Tests.Db.UI.ImportSync",
            "commandLineOptions__filter-namespace__6=QuickER.Tests.Cli",
            "commandLineOptions__filter-namespace__7=QuickER.Tests.Gui.UndoRedo",
            "commandLineOptions__filter-namespace__8=QuickER.Tests.CodeGen.CSharp",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectIdentifierTableTests",
        ],
        ["provider-rest-sql"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider",
            "commandLineOptions__filter-namespace__1=QuickER.Tests.GeneratedRemoteServiceFixture",
            "commandLineOptions__filter-namespace__2=QuickER.Tests.Samples",
            "commandLineOptions__filter-namespace__3=QuickER.Tests.Cli",
            "commandLineOptions__filter-namespace__4=QuickER.Tests.CodeGen.CSharp.CodegenConfig",
            "commandLineOptions__filter-namespace__5=QuickER.Tests.CodeGen.CSharp",
            "commandLineOptions__filter-namespace__6=QuickER.Tests.Provider.Sqlite",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
            "commandLineOptions__filter-not-class__1=QuickER.Tests.Provider.DialectIdentifierTableTests",
        ],
        ["provider-sql-type-text"] =
        [
            "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider",
            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectIdentifierTableTests",
        ],
    };

    /// <summary>
    /// 絞り込みの変数だけを立てる範囲で、偽の dotnet が記録する変数の Stryker の間の値（QUICKER_ の変数は呼び出し元のまま、
    /// 記録する添字の絞り込みは期待の変数の値か、期待に無ければ空＝外したか立っていない）
    /// </summary>
    private static string TestFilterEnvironmentAtStryker(IReadOnlyList<string> filters) =>
        "QUICKER_REQUIRE_DOCKER=1 QUICKER_SKIP_DOCKER= QUICKER_SYNC_FUZZ_SEEDS=7 QUICKER_SYNC_CAPNET_SEEDS= "
        + string.Join(
            ' ',
            MutationScriptVariables
                .Where(name =>
                    name.StartsWith(MtpCommandLineOptionVariablePrefix, StringComparison.Ordinal)
                )
                .Select(name =>
                    filters.FirstOrDefault(filter =>
                        filter.StartsWith(name + "=", StringComparison.Ordinal)
                    )
                    ?? name + "="
                )
        );

    /// <summary>
    /// 絞り込みの変数だけを立てる範囲で、起動スクリプトが外す変数（呼び出し元が値を立てておいた絞り込みのうち、期待の変数に無いもの。
    /// 呼び出し元の環境の順＝名前空間・除くクラスの順に、添字の小さい順）
    /// </summary>
    private static string[] StaleTestFiltersRemoved(IReadOnlyList<string> filters) =>
        [
            .. MutationScriptParentEnvironment
                .Split(' ')
                .Select(variable => variable.Split('=', 2))
                .Where(pair =>
                    pair[0].StartsWith(MtpCommandLineOptionVariablePrefix, StringComparison.Ordinal)
                    && pair[1].Length > 0
                    && !filters.Any(filter =>
                        filter.StartsWith(pair[0] + "=", StringComparison.Ordinal)
                    )
                )
                .Select(pair => pair[0]),
        ];

    /// <summary>
    /// 一時フォルダに偽のリポジトリ（起動スクリプト・テストだけのソリューションの正本 2 本・範囲 model と、表に載せた同期の計画の 4 つ・Model の 3 つ・Provider の名前空間で絞る 6 つの範囲の設定）を作り、
    /// その外の作業フォルダから相対パスの結果のフォルダと並列度 3 で起動スクリプトを動かす。
    /// 呼び出し元は <see cref="MutationScriptParentEnvironment"/> の環境を立てて呼び、スクリプトの後の環境を記録する（失敗しても）。
    /// 偽の dotnet は呼ばれるたびに作業フォルダ・引数（1 つずつ）・その時点の写し・表の変数を記録し、<paramref name="calls"/> の
    /// その呼び出しの行（種類があれば）を Stryker のログ（結果のフォルダの logs/*.txt）へ足して、その終了コードで終わる。
    /// <paramref name="calls"/> より多く呼ばれたら 97 で終わる（余分な呼び出しも記録に残る）。
    /// <paramref name="testsOnly"/> なら並列度の代わりに <c>-TestsOnly</c> を渡す
    /// </summary>
    /// <param name="calls">
    /// 呼び出しごとの結果を空白で並べたもの（「終了コード」か「start:終了コード」か「discover:終了コード」か「zero:終了コード」か「found:終了コード」）。
    /// 先頭の stale は、スクリプトを呼ぶ前からログにテストのサーバーを起動できなかった行があること
    /// </param>
    private static MutationScriptRun RunMutationScript(string target, string calls, bool testsOnly)
    {
        using var temp = new TestSupport.TestTempFolder();
        var repository = Path.Combine(temp.Path, "repo");
        var fakeBinDirectory = Path.Combine(temp.Path, "bin");
        var recordDirectory = Path.Combine(temp.Path, "calls");
        var environmentAfterLog = Path.Combine(temp.Path, "env-after.txt");
        var outputDirectory = Path.Combine(temp.Path, "out");
        var strykerLogDirectory = Path.Combine(outputDirectory, "logs");
        var strykerLog = Path.Combine(strykerLogDirectory, "log-20260101.txt");

        Directory.CreateDirectory(Path.Combine(repository, "scripts"));
        Directory.CreateDirectory(Path.Combine(repository, "stryker"));
        Directory.CreateDirectory(fakeBinDirectory);
        Directory.CreateDirectory(recordDirectory);
        File.Copy(
            Path.Combine(Root, "scripts", "run-mutation.ps1"),
            Path.Combine(repository, "scripts", "run-mutation.ps1")
        );

        foreach (
            var solution in new[] { "QuickER.TestsOnly.slnx", "QuickER.TestsWithIntegration.slnx" }
        )
        {
            File.Copy(
                Path.Combine(Root, "stryker", solution),
                Path.Combine(repository, "stryker", solution)
            );
        }

        File.WriteAllText(Path.Combine(repository, "stryker", "model.json"), "{}");
        foreach (var tabledTarget in SyncPlannerTargets.Concat(TestFilterVariablesByTarget.Keys))
        {
            File.WriteAllText(Path.Combine(repository, "stryker", $"{tabledTarget}.json"), "{}");
        }

        // 呼び出しごとの結果を、偽の dotnet が読むファイル（終了コード・ログへ足す行）にする
        var steps = calls.Split(' ').ToList();

        if (steps[0] == "stale")
        {
            steps.RemoveAt(0);
            Directory.CreateDirectory(strykerLogDirectory);
            File.WriteAllText(strykerLog, StrykerTestServerStartFailureLogLine + "\r\n");
        }

        for (var index = 0; index < steps.Count; index++)
        {
            var parts = steps[index].Split(':');
            var number = index + 1;

            File.WriteAllText(Path.Combine(recordDirectory, $"exit-{number}.txt"), parts[^1]);

            if (parts.Length == 2)
            {
                var line = parts[0] switch
                {
                    "start" => StrykerTestServerStartFailureLogLine,
                    "discover" => StrykerOtherDiscoveryFailureLogLine,
                    "zero" => StrykerTestsFoundLogLine(0),
                    "found" => StrykerTestsFoundLogLine(15701),
                    _ => throw new ArgumentException(
                        $"知らない行の種類: {parts[0]}",
                        nameof(calls)
                    ),
                };

                File.WriteAllText(
                    Path.Combine(recordDirectory, $"log-{number}.txt"),
                    line + "\r\n"
                );
            }
        }

        // 何回目の呼び出しかは、前の呼び出しが置いた印のファイルで数える。記録は呼び出しごとのファイルに分ける。
        // 引数は 1 行に 1 つ（引用の付け方に依らず値を比べる）。写しは呼ばれた時点のものを取っておく。
        // 表の変数は「名前=値」で 1 行に 1 つ（立っていない変数はバッチファイルの中で空に展開される）
        File.WriteAllText(
            Path.Combine(fakeBinDirectory, "dotnet.cmd"),
            "@echo off\r\n"
                + "set n=1\r\n"
                + string.Concat(
                    Enumerable
                        .Range(1, steps.Count + 1)
                        .Select(number =>
                            $"if exist \"{recordDirectory}\\call-{number}.txt\" set n={number + 1}\r\n"
                        )
                )
                + $">\"{recordDirectory}\\call-%n%.txt\" echo called\r\n"
                + $">\"{recordDirectory}\\wd-%n%.txt\" cd\r\n"
                + $"if exist \"{MutationSolutionCopy}\" copy /Y \"{MutationSolutionCopy}\" \"{recordDirectory}\\copy-%n%.slnx\" >nul\r\n"
                + string.Concat(
                    MutationScriptVariables.Select(name =>
                        $">>\"{recordDirectory}\\env-%n%.txt\" echo {name}=%{name}%\r\n"
                    )
                )
                + ":next\r\n"
                + "if \"%~1\"==\"\" goto done\r\n"
                + $">>\"{recordDirectory}\\args-%n%.txt\" echo %~1\r\n"
                + "shift\r\n"
                + "goto next\r\n"
                + ":done\r\n"
                + $"if not exist \"{recordDirectory}\\log-%n%.txt\" goto exit\r\n"
                + $"if not exist \"{strykerLogDirectory}\" mkdir \"{strykerLogDirectory}\"\r\n"
                + $"type \"{recordDirectory}\\log-%n%.txt\" >>\"{strykerLog}\"\r\n"
                + ":exit\r\n"
                + "set code=97\r\n"
                + $"if exist \"{recordDirectory}\\exit-%n%.txt\" set /p code=<\"{recordDirectory}\\exit-%n%.txt\"\r\n"
                + "exit /b %code%\r\n"
        );

        // 呼び出し元の環境を立て、スクリプトの後（失敗しても）の環境を記録する。
        // 後ろで LASTEXITCODE を 0 に戻し、偽の dotnet の終了コードの持ち越しでなく、スクリプト自身が失敗を伝えることを見る
        // （pwsh -File で手元から呼ぶと、ネイティブコマンドの非 0 は終了コードにならない）
        // 先に、このテストのホストから受け継いだ MTP の設定の変数を全部外す（変異テストの下では、Docs を流す範囲の
        // 絞り込みの変数がテストのホストに立っていて、外さないとスクリプトがそれを古い絞り込みとして外し、記録が食い違う）
        var parent =
            $"Get-ChildItem env: | Where-Object Name -like '{MtpCommandLineOptionVariablePrefix}*' | Remove-Item; "
            + string.Concat(
                MutationScriptParentEnvironment
                    .Split(' ')
                    .Select(pair => pair.Split('=', 2))
                    .Select(pair =>
                        pair[1].Length == 0
                            ? $"Remove-Item -LiteralPath env:{pair[0]} -ErrorAction SilentlyContinue; "
                            : $"${{env:{pair[0]}}} = '{pair[1]}'; "
                    )
            );
        // 変数の名前にハイフンがあるので ${env:名前} で書く（$env:名前 はハイフンの前で切れる）
        var record = string.Join(
            "; ",
            MutationScriptVariables.Select(name =>
                $"Add-Content -LiteralPath '{environmentAfterLog}' -Value \"{name}=${{env:{name}}}\""
            )
        );
        var step = RunStep(
            temp.Path,
            $"{parent}try {{ ./repo/scripts/run-mutation.ps1 -Target {target} -OutputDirectory out {(testsOnly ? "-TestsOnly" : "-Concurrency 3")} }} finally {{ {record} }}; $global:LASTEXITCODE = 0",
            fakeBinDirectory
        );
        var runEnvironment = Path.Combine(outputDirectory, "run-environment.json");
        var recorded = new List<MutationDotnetCall>();

        for (
            var number = 1;
            File.Exists(Path.Combine(recordDirectory, $"call-{number}.txt"));
            number++
        )
        {
            var copySnapshot = Path.Combine(recordDirectory, $"copy-{number}.slnx");

            recorded.Add(
                new MutationDotnetCall(
                    File.ReadAllText(Path.Combine(recordDirectory, $"wd-{number}.txt")).Trim(),
                    JoinedLines(Path.Combine(recordDirectory, $"args-{number}.txt")),
                    File.Exists(copySnapshot) ? ProjectPathsOf(copySnapshot) : [],
                    JoinedLines(Path.Combine(recordDirectory, $"env-{number}.txt"))
                )
            );
        }

        return new MutationScriptRun(
            step.ExitCode,
            step.Output,
            repository,
            outputDirectory,
            recorded,
            File.Exists(Path.Combine(repository, MutationSolutionCopy)),
            JoinedLines(environmentAfterLog),
            File.Exists(runEnvironment) ? File.ReadAllText(runEnvironment) : null
        );

        static string JoinedLines(string path) =>
            File.Exists(path)
                ? string.Join(' ', File.ReadAllLines(path).Select(line => line.Trim()))
                : "";
    }

    /// <summary>
    /// Stryker 5.2.0 が <c>-L</c> のログへ書く、テストの発見に失敗した ERR の行（本物のログの写し。パスだけ CI のランナーの形）
    /// </summary>
    private const string StrykerDiscoveryFailureLogLine =
        "2026-12-14T01:41:20.8877810+09:00  [ERR] \"MtpRunner-0\": Failed to discover tests in \"D:\\a\\QuickER\\QuickER\\tests\\QuickER.Tests\\bin\\Debug\\net10.0-windows\\QuickER.Tests.dll\" (fc36fccc)";

    /// <summary>
    /// Stryker 5.2.0 が <c>-L</c> のログへ書く、テストのサーバーを起動できなかったときの 2 行（本物のログの写し。パスだけ CI のランナーの形。
    /// 2 行目の決まった部分を起動スクリプトが探す）
    /// </summary>
    private const string StrykerTestServerStartFailureLogLine =
        StrykerDiscoveryFailureLogLine
        + "\r\n"
        + "System.InvalidOperationException: Failed to start test server for D:\\a\\QuickER\\QuickER\\tests\\QuickER.Tests\\bin\\Debug\\net10.0-windows\\QuickER.Tests.dll";

    /// <summary>
    /// テストの発見がテストのサーバーの起動でない理由で失敗したときの 2 行（対照。1 行目は本物の ERR の行の写しで、2 行目の例外の行は作った形）
    /// </summary>
    private const string StrykerOtherDiscoveryFailureLogLine =
        StrykerDiscoveryFailureLogLine
        + "\r\n"
        + "System.IO.FileNotFoundException: Could not load file or assembly 'QuickER.Model, Version=0.0.0.0'";

    /// <summary>
    /// Stryker が <c>-L</c> のログへ書く、見つけたテストの数の行（本物のログの形。起動スクリプトは呼び直しの判定に使わない）
    /// </summary>
    private static string StrykerTestsFoundLogLine(int count) =>
        $"2026-01-01T00:00:00.0000000+00:00  [INF] Number of tests found: {count} for project \"D:\\a\\src\\QuickER.Model\\QuickER.Model.csproj\". Initial test run started. (640e6501)";

    /// <summary>パック用スクリプトを、偽の dotnet と偽の検証スクリプトで動かした結果</summary>
    private sealed record PackScriptRun(
        int ExitCode,
        string Output,
        IReadOnlyList<string> PackedProjects,
        string VerifiedCount
    );

    /// <summary>
    /// 一時フォルダへ写したパック用スクリプトを pwsh で動かす。
    /// 偽の dotnet は <paramref name="failingProject"/> のパックだけを失敗させ、
    /// 偽の検証スクリプトは渡された本数を記録して <paramref name="verifyExitCode"/> で終わる。
    /// <paramref name="transformScript"/> を渡すと、写したスクリプトの本文をそれで書き換えてから動かす
    /// </summary>
    private static PackScriptRun RunPackScript(
        string failingProject,
        int verifyExitCode,
        Func<string, string>? transformScript = null
    )
    {
        var workDirectory = Path.Combine(
            Path.GetTempPath(),
            "QuickER",
            "pack-script-test",
            Guid.NewGuid().ToString("N")
        );
        var scriptsDirectory = Path.Combine(workDirectory, "scripts");
        var fakeBinDirectory = Path.Combine(workDirectory, "bin");
        var packLog = Path.Combine(workDirectory, "packed.txt");
        var verifyLog = Path.Combine(workDirectory, "verified.txt");

        Directory.CreateDirectory(scriptsDirectory);
        Directory.CreateDirectory(fakeBinDirectory);

        try
        {
            var script = File.ReadAllText(PackScriptPath);

            File.WriteAllText(
                Path.Combine(scriptsDirectory, "pack-packages.ps1"),
                transformScript is null ? script : transformScript(script)
            );

            File.WriteAllText(
                Path.Combine(scriptsDirectory, "verify-packages.ps1"),
                "param([string]$NupkgDirectory, [int]$ExpectedPackageCount)\r\n"
                    + $"Set-Content -LiteralPath '{verifyLog}' -Value $ExpectedPackageCount\r\n"
                    + $"exit {verifyExitCode}\r\n"
            );

            // 第 2 引数がパックする csproj のパス。ファイル名を記録し、指定のものだけ失敗させる
            File.WriteAllText(
                Path.Combine(fakeBinDirectory, "dotnet.cmd"),
                "@echo off\r\n"
                    + $">>\"{packLog}\" echo %~nx2\r\n"
                    + $"if /I \"%~nx2\"==\"{failingProject}\" exit /b 1\r\n"
                    + "exit /b 0\r\n"
            );

            var step = RunStep(
                workDirectory,
                $"./scripts/pack-packages.ps1 -OutputDirectory '{Path.Combine(workDirectory, "nupkg")}'",
                fakeBinDirectory
            );

            return new PackScriptRun(
                step.ExitCode,
                step.Output,
                File.Exists(packLog)
                    ? File.ReadAllLines(packLog).Select(line => line.Trim()).ToList()
                    : [],
                File.Exists(verifyLog) ? File.ReadAllText(verifyLog).Trim() : ""
            );
        }
        finally
        {
            Directory.Delete(workDirectory, recursive: true);
        }
    }

    /// <summary>
    /// 偽の flat container（localhost）を立て、指定の .nupkg を置いたフォルダで公開済みの版の確認を動かす。
    /// <paramref name="feed"/> に無い id は 404、値が null の id は 500 を返す
    /// </summary>
    private static (int ExitCode, string Output) RunCheckUnpublishedVersion(
        IReadOnlyDictionary<string, string[]?> feed,
        params (string Id, string Version)[] packages
    )
    {
        var workDirectory = Path.Combine(
            Path.GetTempPath(),
            "QuickER",
            "check-version-test",
            Guid.NewGuid().ToString("N")
        );
        var scriptsDirectory = Path.Combine(workDirectory, "scripts");
        var nupkgDirectory = Path.Combine(workDirectory, "nupkg");

        Directory.CreateDirectory(scriptsDirectory);
        Directory.CreateDirectory(nupkgDirectory);

        var port = FreeLoopbackPort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        var serving = ServeFeedAsync(listener, feed);

        try
        {
            File.Copy(
                Path.Combine(Root, "scripts", "check-unpublished-version.ps1"),
                Path.Combine(scriptsDirectory, "check-unpublished-version.ps1")
            );

            foreach (var (id, version) in packages)
            {
                WriteNupkg(Path.Combine(nupkgDirectory, $"{id}.{version}.nupkg"), id, version);
            }

            return RunStep(
                workDirectory,
                $"./scripts/check-unpublished-version.ps1 -NupkgDirectory '{nupkgDirectory}' -FeedBaseUrl 'http://localhost:{port}'"
            );
        }
        finally
        {
            listener.Stop();
            serving.Wait(TimeSpan.FromSeconds(10));
            Directory.Delete(workDirectory, recursive: true);
        }
    }

    /// <summary>flat container の index.json を返す（id は URL の最初の区切り）</summary>
    private static async Task ServeFeedAsync(
        HttpListener listener,
        IReadOnlyDictionary<string, string[]?> feed
    )
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;

            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception exception)
                when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            var id = context.Request.Url!.AbsolutePath.Trim('/').Split('/')[0];

            if (!feed.TryGetValue(id, out var versions))
            {
                context.Response.StatusCode = 404;
            }
            else if (versions is null)
            {
                context.Response.StatusCode = 500;
            }
            else
            {
                var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { versions }));
                context.Response.StatusCode = 200;
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(body);
            }

            context.Response.Close();
        }
    }

    /// <summary>id と版だけを持つ .nuspec を入れた .nupkg（zip）を作る</summary>
    private static void WriteNupkg(string path, string id, string version)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry($"{id}.nuspec").Open());

        writer.Write(
            $"<?xml version=\"1.0\"?><package><metadata><id>{id}</id><version>{version}</version></metadata></package>"
        );
    }

    /// <summary>ループバックの空いているポートを 1 つ選ぶ</summary>
    private static int FreeLoopbackPort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();

        try
        {
            return ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        finally
        {
            probe.Stop();
        }
    }

    /// <summary>
    /// GitHub Actions の pwsh のステップと同じ包み方で 1 行を実行する（<c>$ErrorActionPreference = 'stop'</c>・
    /// 末尾で <c>$LASTEXITCODE</c> を終了コードにする）。出力は UTF-8 で受け取る。
    /// <paramref name="pathPrefix"/> を渡すと PATH の先頭に置く
    /// </summary>
    private static (int ExitCode, string Output) RunStep(
        string workDirectory,
        string runLine,
        string? pathPrefix = null
    )
    {
        var stepScript = Path.Combine(workDirectory, "step.ps1");

        File.WriteAllText(
            stepScript,
            "$ErrorActionPreference = 'stop'\r\n"
                + "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8\r\n"
                + runLine
                + "\r\n"
                + "if ((Test-Path -LiteralPath variable:\\LASTEXITCODE)) { exit $LASTEXITCODE }\r\n"
        );

        var startInfo = new ProcessStartInfo("pwsh")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            WorkingDirectory = workDirectory,
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add($". '{stepScript}'");

        if (pathPrefix is not null)
        {
            startInfo.Environment["PATH"] =
                pathPrefix + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        }

        using var process = Process.Start(startInfo)!;
        var standardError = process.StandardError.ReadToEndAsync();
        var standardOutput = process.StandardOutput.ReadToEnd();

        process
            .WaitForExit(TimeSpan.FromMinutes(1))
            .Should()
            .BeTrue("pwsh が 1 分以内に終わらない");

        return (process.ExitCode, standardOutput + standardError.Result);
    }
}
