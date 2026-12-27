using System.IO;
using System.Text;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.AI;

/// <summary>
/// <see cref="ClaudeCodeProcessClient.RunTurnAsync"/>（ターンの実行）が、プロンプトを読み切る前に終わった claude を
/// 失敗の結果として返すことを、偽の claude（<c>claude.cmd</c>）を実プロセスとして起動して検証するテストクラス
/// </summary>
[Collection(RealProcessTestCollection.Name)]
public class ClaudeCodeProcessClientTurnTests
{
    /// <summary>並列実行でも揺れない待ちの上限（壊れたときだけ待つ。全件の実行の負荷でも揺れないよう 60 秒）</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    /// <summary>会話の設定ファイルのパス（引数に載るだけで、開かない）</summary>
    private const string McpConfigPath = @"C:\quicker\mcp.json";

    /// <summary>どのターンにも付く引数</summary>
    private static readonly string[] CommonArguments =
    [
        "-p",
        "--output-format",
        "stream-json",
        "--verbose",
        "--include-partial-messages",
    ];

    /// <summary>起動の引数の行（行の Id → 起動の設定・継続するセッション・共通の引数の後ろに続く引数）</summary>
    private static Dictionary<
        string,
        (ClaudeCodeLaunchOptions Options, string? ResumeSessionId, string[] Expected)
    > ArgumentRows =>
        new(StringComparer.Ordinal)
        {
            ["conversation"] = (
                Options(McpConfigPath, "mcp__quicker__edit"),
                null,
                [
                    "--mcp-config",
                    McpConfigPath,
                    "--strict-mcp-config",
                    "--allowed-tools",
                    "mcp__quicker__edit",
                ]
            ),
            ["conversation-resumed-with-read-tool"] = (
                Options(McpConfigPath, "mcp__quicker__edit") with
                {
                    Model = "sonnet",
                    AdditionalAllowedTools = ["Read"],
                },
                "session-1",
                [
                    "--mcp-config",
                    McpConfigPath,
                    "--strict-mcp-config",
                    "--allowed-tools",
                    "mcp__quicker__edit,Read",
                    "--model",
                    "sonnet",
                    "--resume",
                    "session-1",
                ]
            ),
            ["mock-project"] = (
                Options(string.Empty, string.Empty) with
                {
                    PermissionMode = "acceptEdits",
                    AdditionalAllowedTools = ["Edit", "Write", "MultiEdit", "Bash"],
                },
                null,
                ["--allowed-tools", "Edit,Write,MultiEdit,Bash", "--permission-mode", "acceptEdits"]
            ),
            ["no-tools"] = (Options(string.Empty, string.Empty), null, []),
        };

    /// <summary>起動の引数の行の Id</summary>
    public static TheoryData<string> ArgumentRowIds => new(ArgumentRows.Keys);

    private static ClaudeCodeLaunchOptions Options(string mcpConfigPath, string allowedTool) =>
        new(string.Empty, string.Empty, mcpConfigPath, allowedTool, string.Empty);

    /// <summary>
    /// 起動の設定ごとに、claude が受け取る引数の全体を検証する（会話は図のツールの設定だけを使い、モック生成の引数は変わらない）
    /// </summary>
    /// <param name="id">行の Id</param>
    [Theory(DisplayName = "claude へ渡す引数は起動の設定のとおり")]
    [MemberData(nameof(ArgumentRowIds))]
    public async Task RunTurn_PassesDeclaredArguments(string id)
    {
        var (options, resumeSessionId, expected) = ArgumentRows[id];
        using var folder = new TestTempFolder();
        var scriptPath = Path.Combine(folder.Path, "claude.cmd");
        File.WriteAllLines(
            scriptPath,
            ["@echo off", ">\"%~dp0args.txt\" echo %*", "exit /b 0"],
            Encoding.ASCII
        );
        await using var client = new ClaudeCodeProcessClient(
            () => scriptPath,
            ClaudeCodeProcessClient.DefaultProbeTimeout
        );

        await client
            .RunTurnAsync(
                "prompt",
                resumeSessionId,
                options with
                {
                    WorkingDirectory = folder.Path,
                },
                _ => { },
                TestContext.Current.CancellationToken
            )
            .WaitAsync(Patience, TestContext.Current.CancellationToken);

        // シムのガードが引数を 1 つずつ引用符で囲む
        File.ReadAllText(Path.Combine(folder.Path, "args.txt"))
            .Trim()
            .Should()
            .Be(
                string.Join(' ', CommonArguments.Concat(expected).Select(token => $"\"{token}\"")),
                id
            );
    }

    /// <summary>
    /// 標準入力を読まずに終わる claude へパイプのバッファに収まらないプロンプトを送ると書き込みが失敗するが、
    /// 生の例外で抜けずに、標準エラーの診断を添えた失敗の結果として返ることを検証する
    /// </summary>
    [Fact(DisplayName = "プロンプトを読まずに終わった claude は標準エラーつきの失敗として返る")]
    public async Task RunTurn_WhenClaudeExitsBeforeReadingPrompt_ReturnsFailureWithStandardError()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "QuickER.Tests",
            "fake-claude-turn",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var scriptPath = Path.Combine(directory, "claude.cmd");
        File.WriteAllLines(
            scriptPath,
            ["@echo off", "echo FAKE-CLAUDE-FAILED 1>&2", "exit /b 3"],
            Encoding.ASCII
        );
        var client = new ClaudeCodeProcessClient(
            () => scriptPath,
            ClaudeCodeProcessClient.DefaultProbeTimeout
        );

        try
        {
            var outcome = await client
                .RunTurnAsync(
                    new string('x', 4 * 1024 * 1024),
                    resumeSessionId: null,
                    new ClaudeCodeLaunchOptions(
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        directory
                    ),
                    _ => { },
                    TestContext.Current.CancellationToken
                )
                .WaitAsync(Patience, TestContext.Current.CancellationToken);

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("FAKE-CLAUDE-FAILED");
        }
        finally
        {
            await client.DisposeAsync();

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // 消せなくてもテストの結果には関係しない（一時フォルダ）
            }
        }
    }

    /// <summary>
    /// 取り消し以外の例外（ここでは本文の通知の失敗）でターンを抜けても、claude の子プロセスは止まり、残らないことを検証する。
    /// 偽の claude は本文の差分を 1 行出したあと、ファイルへ 1 秒ごとに追記し続ける（止まっていれば追記が止まる）
    /// </summary>
    [Fact(DisplayName = "取り消し以外の例外でターンを抜けても、claude の子プロセスを止める")]
    public async Task RunTurn_WhenCallbackThrows_KillsClaude()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "QuickER.Tests",
            "fake-claude-orphan",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var alive = Path.Combine(directory, "alive.txt");
        var scriptPath = Path.Combine(directory, "claude.cmd");
        File.WriteAllLines(
            scriptPath,
            [
                "@echo off",
                """echo {"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"hi"}}}""",
                ":loop",
                """echo x>>"%~dp0alive.txt" """,
                "ping -n 2 127.0.0.1 >nul",
                "goto loop",
            ],
            Encoding.ASCII
        );
        var client = new ClaudeCodeProcessClient(
            () => scriptPath,
            ClaudeCodeProcessClient.DefaultProbeTimeout
        );

        try
        {
            var act = () =>
                client
                    .RunTurnAsync(
                        "prompt",
                        resumeSessionId: null,
                        new ClaudeCodeLaunchOptions(
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            directory
                        ),
                        _ => throw new InvalidOperationException("injected"),
                        TestContext.Current.CancellationToken
                    )
                    .WaitAsync(Patience, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("injected");

            // 止まっていれば、追記はこれ以上増えない（Kill はプロセスの木ごと＝cmd と ping の両方）
            await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            var before = File.Exists(alive) ? new FileInfo(alive).Length : 0;
            await Task.Delay(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var after = File.Exists(alive) ? new FileInfo(alive).Length : 0;

            after.Should().Be(before, "子プロセスは止まっていて、もう書き込まない");
        }
        finally
        {
            await client.DisposeAsync();

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // 消せなくてもテストの結果には関係しない（一時フォルダ）
            }
        }
    }
}
