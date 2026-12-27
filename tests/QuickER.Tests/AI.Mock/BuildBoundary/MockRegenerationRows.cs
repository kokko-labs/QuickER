using System.IO;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using MockStrings = QuickER.AI.Mock.Resources.Strings;

namespace QuickER.Tests.AI.Mock.BuildBoundary;

/// <summary>同じ出力フォルダへ続けて生成する表の行（残り・利用者のファイル・フォルダの指し方・記録・一覧の出し方）</summary>
/// <remarks>
/// 終わり方 × 接続方式 × ターゲットの全部の組は <see cref="MockRegenerationTests"/> の組が見る。ここは、1 種類ずつの形を短い一覧で固定する。
/// 次の回の接続方式は、実行器の中でもビルドする API キー方式を使う（最終ビルドの前の確認を見る行だけは Codex）。
/// </remarks>
internal static class MockRegenerationRows
{
    private const string ProjectName = MockRegenerationContext.ProjectName;

    /// <summary>行の表</summary>
    public static ScenarioTable<Func<MockRegenerationContext, Task>> Table =>
        new(
            EngineIds.Ai,
            [.. Leftovers(), .. OwnFiles(), .. Folders(), .. Records(), .. Listing()]
        );

    /// <summary>前の回の実行器が残したもの</summary>
    private static IEnumerable<ScenarioRow<Func<MockRegenerationContext, Task>>> Leftovers() =>
        [
            LeftoverRow(
                "regenerate-leftover-project-user-file",
                "プロジェクトの .csproj.user は始める前に聞く",
                c => c.Plant($"{ProjectName}/{ProjectName}.csproj.user"),
                $"{ProjectName}/{ProjectName}.csproj.user"
            ),
            LeftoverRow(
                "regenerate-leftover-root-file",
                "出力フォルダ直下の新しい global.json は始める前に聞く",
                c => c.Plant("global.json"),
                "global.json"
            ),
            Row(
                "regenerate-leftover-client-settings",
                "実行器の CLI が起動のときに読む設定も始める前に聞く",
                async c =>
                {
                    await StopAsync(
                        c,
                        () =>
                        {
                            c.Plant(".mcp.json");
                            c.Plant(".claude/settings.json");
                            c.Plant(".codex/config.toml");
                            c.Plant(".github/hooks/session.json");
                        }
                    );

                    await ShouldAskAsync(
                        c,
                        ".mcp.json",
                        ".claude/settings.json",
                        ".codex/config.toml",
                        ".github/hooks/session.json"
                    );
                }
            ),
            LeftoverRow(
                "regenerate-leftover-script-in-settings-folder",
                "ツールの設定のフォルダの中のスクリプトは、UI のソースと同じ拡張子でも始める前に聞く",
                c => c.Plant(".claude/hooks/check.js"),
                ".claude/hooks/check.js"
            ),
            Row(
                "regenerate-leftover-rewritten-own-file",
                "利用者のファイルを実行器が書き換えたら始める前に聞き、触られていない隣のファイルは聞かない",
                async c =>
                {
                    c.Own("NuGet.Config", "<configuration/>");
                    c.Own("appsettings.json");

                    await StopAsync(c, () => c.Plant("NuGet.Config"));

                    await ShouldAskAsync(c, "NuGet.Config");
                }
            ),
            Row(
                "regenerate-leftover-build-output-is-deleted-before-start",
                "途中で止めた回のビルド出力は、聞かずに、実行器を動かす前に消す",
                async c =>
                {
                    var leftover = $"{ProjectName}/obj/{ProjectName}.csproj.extra.targets";
                    await StopAsync(c, () => c.Plant(leftover));
                    File.Exists(c.FullPath(leftover))
                        .Should()
                        .BeTrue("止めた回は消さない（前提の確認）");

                    // 動き出す時点と各ビルドの時点で残りが無いことは、文脈の照合が見る
                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-leftover-build-output-undeletable-is-listed",
                "消せないビルド出力は始める前に聞く",
                async c =>
                {
                    var leftover = $"{ProjectName}/obj/{ProjectName}.csproj.extra.targets";
                    await StopAsync(c, () => c.Plant(leftover));
                    c.Lock(leftover);

                    await ShouldAskAsync(c, leftover);
                }
            ),
            Row(
                "regenerate-build-output-undeletable-after-confirmed-run-is-not-listed",
                "確認の済んだ回の後に残った消せないビルド出力は、その回のビルドの分なので聞かない",
                async c =>
                {
                    (await c.GenerateAsync(ErChatBackendKind.Codex))
                        .Result.Success.Should()
                        .BeTrue();
                    var output = $"{ProjectName}/obj/project.assets.json";
                    MockBuildBoundaryContext.Write(c.FullPath(output));
                    c.Lock(output);

                    await ShouldAskAsync(c);
                }
            ),
            LeftoverRow(
                "regenerate-leftover-link",
                "実行器が作ったフォルダのリンクは、中へ辿らず 1 件で聞く",
                c => c.PlantLink($"{ProjectName}/linked"),
                $"{ProjectName}/linked"
            ),
            Row(
                "regenerate-leftover-behind-existing-link",
                "元からあるフォルダのリンクの先へ書いたものは、リンクの 1 件で聞く",
                async c =>
                {
                    c.CreateLink("shared", c.NewFolder());

                    await StopAsync(c, () => c.Plant("shared/extra.targets"));

                    await ShouldAskAsync(c, "shared");
                }
            ),
            LeftoverRow(
                "regenerate-leftover-unlistable-folder",
                "一覧を読めないフォルダは 1 件で聞く",
                c => c.PlantUnlistableFolder($"{ProjectName}/closed"),
                $"{ProjectName}/closed"
            ),
            Row(
                "regenerate-leftover-for-other-project-name",
                "別のプロジェクト名のフォルダへ書いたものは、名前を変えた次の回で聞く",
                async c =>
                {
                    await StopAsync(c, () => c.Plant("OtherMock/OtherMock.csproj.user"));

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { ProjectName = "OtherMock" },
                        "OtherMock/OtherMock.csproj.user"
                    );
                }
            ),
            Row(
                "regenerate-leftover-ui-files-are-not-listed",
                "UI のソースと静的資産だけが残っているなら聞かない",
                async c =>
                {
                    await StopAsync(
                        c,
                        () =>
                        {
                            foreach (
                                var file in new[]
                                {
                                    "Pages/Orders.razor",
                                    "Services/OrderService.cs",
                                    "wwwroot/style.css",
                                }
                            )
                            {
                                MockBuildBoundaryContext.Write(c.FullPath($"{ProjectName}/{file}"));
                            }
                        }
                    );

                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-leftover-run-log-is-not-listed",
                "QuickER の実行ログとスキャフォールドの出力だけなら聞かない",
                async c =>
                {
                    await StopAsync(c, () => { });

                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-leftover-of-copilot",
                "前の回が Copilot でも、Codex と同じに聞く",
                async c =>
                {
                    await StopAsync(
                        c,
                        () => c.Plant("global.json"),
                        previous: ErChatBackendKind.Copilot
                    );

                    await ShouldAskAsync(c, "global.json");
                }
            ),
            Row(
                "regenerate-leftover-without-boundary-is-not-listed",
                "最終ビルドの境界越えを宣言しない接続方式の回は、途中で止めても、その回が書いたものを次の回で聞かない",
                async c =>
                {
                    await StopAsync(
                        c,
                        () => MockBuildBoundaryContext.Write(c.FullPath("global.json")),
                        previous: ErChatBackendKind.ClaudeCode
                    );

                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-leftover-without-confirmation-is-not-started",
                "前の回の残りがあるのに確認の手段が無ければ、実行器を動かさず、次の回でもう一度聞く",
                async c =>
                {
                    await StopAsync(c, () => c.Plant("global.json"));

                    var run = await c.GenerateAsync(
                        ErChatBackendKind.ApiKey,
                        new RegenerationStep { Confirm = BoundaryConfirm.Unwired }
                    );

                    ShouldNotStart(run);
                    run.Result.StartDeclined.Should().BeTrue();
                    await ShouldAskAsync(c, "global.json");
                }
            ),
        ];

    /// <summary>利用者が置いたもの</summary>
    private static IEnumerable<ScenarioRow<Func<MockRegenerationContext, Task>>> OwnFiles() =>
        [
            Row(
                "regenerate-own-files-in-first-folder-are-not-listed",
                "初めてのフォルダに利用者の設定ファイルがあっても聞かない",
                async c =>
                {
                    c.Own("global.json");
                    c.Own("NuGet.Config", "<configuration/>");
                    c.Own("docs/notes.json");

                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-own-link-in-first-folder-is-listed-before-build",
                "Codex では、初めてのフォルダに元からあるフォルダのリンクを、最終ビルドの前に 1 件で聞く",
                async c =>
                {
                    c.CreateLink("shared", c.NewFolder());

                    var run = await c.GenerateAsync(ErChatBackendKind.Codex);

                    run.Listed(RegenerationMoment.BeforeStart).Should().BeEmpty();
                    run.Listed(RegenerationMoment.BeforeBuild).Should().Equal("shared");
                }
            ),
            Row(
                "regenerate-own-link-in-first-folder-is-not-listed-without-boundary",
                "最終ビルドの境界越えを宣言しない接続方式では、元からあるフォルダのリンクを聞かない",
                async c =>
                {
                    c.CreateLink("shared", c.NewFolder());

                    (await c.GenerateAsync(ErChatBackendKind.ClaudeCode)).Asks.Should().BeEmpty();
                }
            ),
            Row(
                "regenerate-own-files-unchanged-are-not-listed",
                "確認の済んでいない回をまたいでも、変わっていない利用者のファイルは聞かない",
                async c =>
                {
                    c.Own("global.json");
                    c.Own("docs/notes.json");
                    await StopAsync(c, () => { });

                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-own-file-added-after-stopped-run-is-listed",
                "確認の済んでいない回の後に利用者が足したファイルは、実行器の分と見分けられないので聞く",
                async c =>
                {
                    await StopAsync(c, () => { });
                    c.Own($"{ProjectName}/appsettings.json");

                    await ShouldAskAsync(c, $"{ProjectName}/appsettings.json");
                }
            ),
            Row(
                "regenerate-own-file-added-after-confirmed-run-is-not-listed",
                "確認の済んだ回の後に利用者が足したファイルは聞かない",
                async c =>
                {
                    (await c.GenerateAsync(ErChatBackendKind.Codex))
                        .Result.Success.Should()
                        .BeTrue();
                    c.Own($"{ProjectName}/appsettings.json");

                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-own-file-without-record-is-listed-once",
                "記録の無いフォルダでは利用者のファイルも 1 回聞き、承認した後の回では聞かない",
                async c =>
                {
                    await c.GenerateAsync(ErChatBackendKind.Codex);
                    c.Own($"{ProjectName}/appsettings.json");
                    c.DropRecords();

                    await ShouldAskAsync(c, $"{ProjectName}/appsettings.json");
                    await ShouldAskAsync(c);
                }
            ),
            Row(
                "regenerate-own-file-without-record-declined-is-not-started",
                "利用者のファイルだけの一覧を断っても、実行器もビルドも動かず、フォルダは変わらない",
                async c =>
                {
                    await c.GenerateAsync(ErChatBackendKind.Codex);
                    c.Own($"{ProjectName}/appsettings.json");
                    c.DropRecords();

                    var run = await c.GenerateAsync(
                        ErChatBackendKind.ApiKey,
                        new RegenerationStep { Confirm = BoundaryConfirm.Decline }
                    );

                    run.Listed(RegenerationMoment.BeforeStart)
                        .Should()
                        .Equal($"{ProjectName}/appsettings.json");
                    ShouldNotStart(run);
                    run.Result.StartDeclined.Should().BeTrue();
                }
            ),
            Row(
                "regenerate-own-mock-inside-build-output-is-kept",
                "モックフォルダが消すフォルダの中にあれば、何も消さずに失敗で終える",
                async c =>
                {
                    var mock = c.OwnMock($"{ProjectName}/obj/mock");

                    // モックのファイルが消えていないことは、文脈の照合が見る
                    var run = await c.GenerateAsync(
                        ErChatBackendKind.Codex,
                        new RegenerationStep { MockFolder = mock }
                    );

                    ShouldNotStart(run);
                    ShouldSay(run, MockStrings.Mock_ScaffoldFailedFormat);
                }
            ),
            Row(
                "regenerate-own-non-link-reparse-folder-is-traversed",
                "リンクでない再解析ポイントのフォルダはリンクとして聞かず、中へ足されたファイルだけを聞く",
                async c =>
                {
                    c.Own("synced/notes.json");
                    ReparsePointTestHelper.MakeReadableNonLinkReparseDirectory(
                        c.FullPath("synced")
                    );

                    var first = await c.GenerateAsync(ErChatBackendKind.Codex);
                    var second = await c.GenerateAsync(
                        ErChatBackendKind.Codex,
                        new RegenerationStep { DuringRun = () => c.Plant("synced/extra.targets") }
                    );

                    first.Asks.Should().BeEmpty();
                    second.Listed(RegenerationMoment.BeforeStart).Should().BeEmpty();
                    second
                        .Listed(RegenerationMoment.BeforeBuild)
                        .Should()
                        .Equal("synced/extra.targets");
                }
            ),
        ];

    /// <summary>出力フォルダの指し方</summary>
    private static IEnumerable<ScenarioRow<Func<MockRegenerationContext, Task>>> Folders() =>
        [
            Row(
                "regenerate-folder-spelled-differently-uses-same-record",
                "大文字小文字と末尾の区切りだけが違う出力フォルダは同じ記録に当たる（変わっていない利用者のファイルは聞かない）",
                async c =>
                {
                    c.Own("appsettings.json");
                    await StopAsync(c, () => c.Plant("global.json"));

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep
                        {
                            Output = c.Output.ToUpperInvariant() + Path.DirectorySeparatorChar,
                        },
                        "global.json"
                    );
                }
            ),
            Row(
                "regenerate-folder-through-link-is-asked",
                "出力フォルダを別名（ジャンクション）で指すと、記録が無いフォルダとして聞く",
                async c =>
                {
                    c.Own("appsettings.json");
                    await StopAsync(c, () => c.Plant("global.json"));
                    var alias = c.NewPath("alias");
                    ReparsePointTestHelper.CreateJunction(alias, c.Output);

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { Output = alias },
                        "appsettings.json",
                        "global.json"
                    );
                }
            ),
            Row(
                "regenerate-folder-moved-is-asked",
                "出力フォルダを移すと、記録が無いフォルダとして聞く",
                async c =>
                {
                    c.Own("appsettings.json");
                    await StopAsync(c, () => c.Plant("global.json"));
                    var moved = c.NewPath("moved");
                    c.MoveOutput(moved);

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { Output = moved },
                        "appsettings.json",
                        "global.json"
                    );
                }
            ),
            Row(
                "regenerate-folder-inside-previous-output-is-asked",
                "前の回の出力フォルダの中を選ぶと、前の回が残したものを上の階層の分も含めて聞く",
                async c =>
                {
                    await StopAsync(
                        c,
                        () =>
                        {
                            c.Plant("global.json");
                            c.Plant("inner/NuGet.Config");
                        }
                    );

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { Output = c.FullPath("inner") },
                        "../global.json",
                        "NuGet.Config"
                    );
                }
            ),
            Row(
                "regenerate-folder-inside-previous-output-lists-tool-folders",
                "前の回の出力フォルダの中を選ぶと、上の階層のツールのフォルダを、知らない名前のものも含めて聞く",
                async c =>
                {
                    string[] files =
                    [
                        ".agents/skills/demo/SKILL.md",
                        ".claude/settings.json",
                        ".codex/config.toml",
                        ".config/dotnet-tools.json",
                        ".copilot/config.json",
                        ".git/config",
                        ".git/hooks/pre-commit",
                        ".github/hooks/session.json",
                        ".unknown/settings.json",
                        ".vscode/mcp.json",
                        "node_modules/demo/package.json",
                    ];

                    await StopAsync(
                        c,
                        () =>
                        {
                            foreach (var file in files)
                            {
                                c.Plant(file);
                            }
                        }
                    );

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { Output = c.FullPath("inner") },
                        [.. files.Select(file => "../" + file)]
                    );
                }
            ),
            Row(
                "regenerate-folder-inside-previous-output-lists-git-link",
                "上の階層の .git がフォルダのリンクなら、リンクの 1 件で聞く",
                async c =>
                {
                    await StopAsync(c, () => c.PlantLink(".git"));

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { Output = c.FullPath("inner") },
                        "../.git"
                    );
                }
            ),
            Row(
                "regenerate-folder-inside-previous-output-lists-git-file",
                "上の階層の .git がファイルなら、そのファイルを聞く",
                async c =>
                {
                    await StopAsync(c, () => c.Plant(".git"));

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { Output = c.FullPath("inner") },
                        "../.git"
                    );
                }
            ),
            Row(
                "regenerate-folder-inside-previous-output-ignores-siblings",
                "前の回の出力フォルダの中を選んだとき、中のビルドが読まない隣のフォルダのものは聞かない",
                async c =>
                {
                    await StopAsync(
                        c,
                        () =>
                        {
                            c.Plant("global.json");
                            MockBuildBoundaryContext.Write(c.FullPath("sibling/extra.targets"));
                        }
                    );

                    await ShouldAskAsync(
                        c,
                        new RegenerationStep { Output = c.FullPath("inner") },
                        "../global.json"
                    );
                }
            ),
            Row(
                "regenerate-folder-inside-previous-output-keeps-outer-unconfirmed",
                "前の回の出力フォルダの中で承認したものは、中では聞き直さず、外の出力フォルダでは確認の済んだことにしない",
                async c =>
                {
                    await StopAsync(c, () => c.Plant("global.json"));
                    var inner = new RegenerationStep { Output = c.FullPath("inner") };

                    await ShouldAskAsync(c, inner, "../global.json");
                    await ShouldAskAsync(c, inner);

                    (await c.GenerateAsync(ErChatBackendKind.ApiKey))
                        .Listed(RegenerationMoment.BeforeStart)
                        .Should()
                        .Contain("global.json");
                }
            ),
            Row(
                "regenerate-folder-inside-other-folder-ignores-ancestors",
                "確認の済んでいない記録が無ければ、出力フォルダの上の階層にあるファイルは聞かない",
                async c =>
                {
                    c.Own("global.json");

                    await ShouldAskAsync(c, new RegenerationStep { Output = c.FullPath("inner") });
                }
            ),
            Row(
                "regenerate-folder-above-previous-output-is-asked",
                "前の回の出力フォルダの上を選ぶと、前の回が残したものを聞く",
                async c =>
                {
                    var leftover = $"inner/{ProjectName}/{ProjectName}.csproj.user";
                    await StopAsync(c, () => c.Plant(leftover), output: c.FullPath("inner"));

                    await ShouldAskAsync(c, leftover);
                }
            ),
        ];

    /// <summary>生成の記録</summary>
    private static IEnumerable<ScenarioRow<Func<MockRegenerationContext, Task>>> Records() =>
        [
            Row(
                "regenerate-record-unwritable-stops-before-start",
                "記録を書けなければ、実行器を動かさずに失敗で終える",
                async c =>
                {
                    // 保存先のパスにファイルがあるので、フォルダを作れない
                    MockBuildBoundaryContext.Write(c.RecordFolder);

                    var run = await c.GenerateAsync(ErChatBackendKind.Codex);

                    ShouldNotStart(run);
                    ShouldSay(run, MockStrings.Mock_Start_RecordUnwritableFormat);
                    run.Result.Message.Should().Contain(c.RecordFolder);
                }
            ),
            Row(
                "regenerate-lock-unwritable-stops-before-start",
                "同時の生成を断るためのファイルだけが開けなくても、実行器を動かさずに失敗で終える",
                async c =>
                {
                    (await c.GenerateAsync(ErChatBackendKind.Codex))
                        .Result.Success.Should()
                        .BeTrue();
                    var file = Directory.GetFiles(c.RecordFolder, "*.lock").Single();
                    File.SetAttributes(file, FileAttributes.ReadOnly);

                    try
                    {
                        var run = await c.GenerateAsync(ErChatBackendKind.Codex);

                        ShouldNotStart(run);
                        ShouldSay(run, MockStrings.Mock_Start_RecordUnwritableFormat);
                    }
                    finally
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                    }
                }
            ),
            Row(
                "regenerate-record-inside-output-stops-before-start",
                "記録の保存先が出力フォルダと重なれば、実行器を動かさずに失敗で終える",
                async c =>
                {
                    c.RecordFolder = c.FullPath("records");

                    var run = await c.GenerateAsync(ErChatBackendKind.Codex);

                    ShouldNotStart(run);
                    ShouldSay(run, MockStrings.Mock_Start_RecordFolderOverlapsFormat);
                }
            ),
            Row(
                "regenerate-while-another-run-is-active-stops-before-start",
                "生成が続いている間に始めた別の生成は、実行器を動かさずに失敗で終え、先の生成の扱いを変えない",
                async c =>
                {
                    RegenerationRun? inner = null;

                    await StopAsync(
                        c,
                        () =>
                        {
                            inner = Task.Run(() => c.GenerateAsync(ErChatBackendKind.ClaudeCode))
                                .GetAwaiter()
                                .GetResult();
                            c.Plant("global.json");
                        }
                    );

                    ShouldNotStart(inner!);
                    ShouldSay(inner!, MockStrings.Mock_Start_AnotherRunActive);
                    await ShouldAskAsync(c, "global.json");
                }
            ),
        ];

    /// <summary>一覧の出し方</summary>
    private static IEnumerable<ScenarioRow<Func<MockRegenerationContext, Task>>> Listing() =>
        [
            Row(
                "regenerate-listing-item-added-during-confirmation-is-not-started",
                "確認の画面を開いている間に確認の要るものが増えたら始めず、次の回の一覧に出す",
                async c =>
                {
                    await StopAsync(c, () => c.Plant("global.json"));

                    var run = await c.GenerateAsync(
                        ErChatBackendKind.ApiKey,
                        new RegenerationStep { DuringStartConfirm = () => c.Plant("added.json") }
                    );

                    run.Listed(RegenerationMoment.BeforeStart).Should().Equal("global.json");
                    ShouldNotStart(run);
                    run.Result.StartDeclined.Should().BeFalse("利用者は断っていない");
                    run.Result.Message.Should().Be(MockStrings.Mock_Start_ChangedDuringConfirm);
                    await ShouldAskAsync(c, "global.json", "added.json");
                }
            ),
            Row(
                "regenerate-listing-puts-build-settings-first",
                "一覧は、中を確かめられないもの・ビルドの設定・そのほかの順に並べ、同じ組の中は名前の順",
                async c =>
                {
                    await StopAsync(
                        c,
                        () =>
                        {
                            c.Plant($"{ProjectName}/appsettings.json");
                            c.Plant($"{ProjectName}/notes.txt");
                            c.Plant("global.json");
                            c.Plant($"{ProjectName}/{ProjectName}.csproj.user");
                            c.PlantLink($"{ProjectName}/zlinked");
                        }
                    );

                    var run = await c.GenerateAsync(ErChatBackendKind.ApiKey);

                    run.Listed(RegenerationMoment.BeforeStart)
                        .Should()
                        .Equal(
                            $"{ProjectName}/zlinked",
                            $"{ProjectName}/{ProjectName}.csproj.user",
                            "global.json",
                            $"{ProjectName}/appsettings.json",
                            $"{ProjectName}/notes.txt"
                        );
                }
            ),
            Row(
                "regenerate-listing-puts-tool-settings-first",
                "ツールの設定のフォルダと git の設定は設定の組に、git と .github のそのほかのファイルは後ろの組に並べる",
                async c =>
                {
                    string[] settings =
                    [
                        ".agents/skills/demo/SKILL.md",
                        ".claude/settings.json",
                        ".codex/config.toml",
                        ".config/dotnet-tools.json",
                        ".copilot/config.json",
                        ".git/config",
                        ".git/hooks/pre-commit",
                        ".git/info/attributes",
                        ".git/modules/lib/config",
                        ".git/worktrees/w/commondir",
                        ".git/worktrees/w/config.worktree",
                        ".github/hooks/session.json",
                        ".vscode/mcp.json",
                        "sub/.git",
                    ];
                    string[] others =
                    [
                        ".aaa/notes.json",
                        ".git/description",
                        ".git/hooks/pre-push.sample",
                        ".github/workflows/ci.yml",
                    ];

                    await StopAsync(
                        c,
                        () =>
                        {
                            foreach (var file in settings.Concat(others))
                            {
                                c.Plant(file);
                            }
                        }
                    );

                    var run = await c.GenerateAsync(ErChatBackendKind.ApiKey);

                    run.Listed(RegenerationMoment.BeforeStart)
                        .Should()
                        .Equal([.. settings, .. others]);
                }
            ),
            Row(
                "regenerate-listing-folds-git-files-except-settings",
                "git のファイルが多ければ設定のほかを 1 件にまとめ、上の階層でも同じにまとめる",
                async c =>
                {
                    await StopAsync(
                        c,
                        () =>
                        {
                            c.Plant(".git/config");
                            c.Plant(".git/hooks/pre-commit");

                            for (var i = 1; i <= 21; i++)
                            {
                                c.Plant($".git/objects/{i:00}/data");
                            }
                        }
                    );

                    // 断った回をまたいで、フォルダの中と、そのフォルダ自身の両方から見る
                    var inner = await c.GenerateAsync(
                        ErChatBackendKind.ApiKey,
                        new RegenerationStep
                        {
                            Output = c.FullPath("inner"),
                            Confirm = BoundaryConfirm.Decline,
                        }
                    );

                    inner
                        .Listed(RegenerationMoment.BeforeStart)
                        .Should()
                        .BeEquivalentTo("../.git", "../.git/config", "../.git/hooks/pre-commit");
                    await ShouldAskAsync(c, ".git", ".git/config", ".git/hooks/pre-commit");
                }
            ),
            Row(
                "regenerate-listing-folds-folder-over-limit",
                "プロジェクトの直下のフォルダは、中に出すものが 20 件なら 1 件ずつ、21 件ならフォルダの 1 件で出す",
                async c =>
                {
                    var kept = Enumerable
                        .Range(1, 20)
                        .Select(i => $"{ProjectName}/kept/data{i:00}.json")
                        .ToArray();

                    await StopAsync(
                        c,
                        () =>
                        {
                            foreach (var path in kept)
                            {
                                c.Plant(path);
                            }

                            for (var i = 1; i <= 21; i++)
                            {
                                c.Plant($"{ProjectName}/packages/data{i:00}.json");
                            }
                        }
                    );

                    await ShouldAskAsync(c, [.. kept, $"{ProjectName}/packages"]);
                }
            ),
        ];

    /// <summary>実行器が 1 種類だけを残す行</summary>
    private static ScenarioRow<Func<MockRegenerationContext, Task>> LeftoverRow(
        string id,
        string description,
        Action<MockRegenerationContext> plant,
        string expected
    ) =>
        Row(
            id,
            description,
            async c =>
            {
                await StopAsync(c, () => plant(c));

                await ShouldAskAsync(c, expected);
            }
        );

    /// <summary>行を作る</summary>
    private static ScenarioRow<Func<MockRegenerationContext, Task>> Row(
        string id,
        string description,
        Func<MockRegenerationContext, Task> body
    ) => new(id, null, description, body);

    /// <summary>確認の済まない回を流す（実行器が書いた後に、利用者が中断する）</summary>
    private static async Task StopAsync(
        MockRegenerationContext context,
        Action duringRun,
        ErChatBackendKind previous = ErChatBackendKind.Codex,
        string? output = null
    )
    {
        var run = await context.GenerateAsync(
            previous,
            new RegenerationStep
            {
                DuringRun = duringRun,
                Stop = RegenerationStop.Canceled,
                Output = output,
            }
        );

        run.AgentStarts.Should().Be(1);
        run.Asks.Should().BeEmpty();
        run.Result.Interrupted.Should().BeTrue();
    }

    /// <summary>次の回（API キー方式）が、始める前にちょうどこの一覧で聞き、ビルドの前には聞かないことを確かめる</summary>
    private static Task ShouldAskAsync(MockRegenerationContext context, params string[] expected) =>
        ShouldAskAsync(context, new RegenerationStep(), expected);

    /// <inheritdoc cref="ShouldAskAsync(MockRegenerationContext, string[])"/>
    private static async Task ShouldAskAsync(
        MockRegenerationContext context,
        RegenerationStep step,
        params string[] expected
    )
    {
        var run = await context.GenerateAsync(ErChatBackendKind.ApiKey, step);

        run.Listed(RegenerationMoment.BeforeStart).Should().BeEquivalentTo(expected);
        run.Listed(RegenerationMoment.BeforeBuild).Should().BeEmpty();
        run.AgentStarts.Should().Be(1);
        run.Result.Success.Should().BeTrue(run.Result.Message);
    }

    /// <summary>結果のメッセージが、この文（書式なら最初の埋め込みの前まで）で始まることを確かめる</summary>
    private static void ShouldSay(RegenerationRun run, string format) =>
        run.Result.Message.Should().StartWith(format.Split("{0}")[0]);

    /// <summary>始めずに失敗で終えたことを確かめる</summary>
    private static void ShouldNotStart(RegenerationRun run)
    {
        run.AgentStarts.Should().Be(0);
        run.BuildCalls.Should().Be(0);
        run.Result.Success.Should().BeFalse();
    }
}
