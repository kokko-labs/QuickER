using System.IO;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.Mock;
using QuickER.Mcp;
using QuickER.Tests.AI.Mock.Agents;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.Mock;

/// <summary>
/// モックプロジェクトの生成（API キー方式）の提出のツール（<see cref="MockProjectEmitTools"/>）へ、形の崩れた引数を総当たりで流す
/// </summary>
/// <remarks>
/// 提出は生成の実行中だけ受け付けるので、総当たりの全体を、生成の最初のターンの中（偽のエンジンが送信を受けた所）で流す。
/// 流れと表明は <see cref="ToolArgumentShapeFuzzRunner"/> が持ち、「失敗で何も変えない」は出力フォルダの全ファイルの内容で見る。
/// </remarks>
public sealed class MockEmitToolArgumentShapeFuzzTests : IDisposable
{
    private const string Project = "MockApp";

    /// <summary>既知の失敗。直したら外す</summary>
    private static readonly KnownCaseLedger Ledger = new(
        "ToolArgumentShapeFuzz.mock-emit",
        ToolArgumentShapeFuzzKnownFailures.MockEmit
    );

    private readonly TestTempFolder _temp = new();

    /// <inheritdoc />
    public void Dispose() => _temp.Dispose();

    [Fact(
        DisplayName = "モックプロジェクトの生成の提出のツールは、形の崩れた引数を形の検査で断り、失敗で出力フォルダを変えない"
    )]
    public async Task MalformedArguments_AreRefusedWithoutSideEffects()
    {
        var work = Path.Combine(_temp.Path, "work");
        ApiKeyMockMaterials.Setup(work, Project, ("OrderList.html", "注文一覧", "S1"));

        var definition = MockProjectEmitTools.GetDefinitions().Should().ContainSingle().Which;
        var tool = new ToolArgumentShapeFuzzRunner.Tool(
            definition.Name,
            definition.InputSchema,
            [("base", new JsonObject { ["path"] = $"{Project}/App.xaml", ["content"] = "<x/>" })],
            ["path", "content"]
        );
        var ran = false;
        ExceptionDispatchInfo? failure = null;
        var build = new QueueBuildRunner();
        build.Results.Enqueue(true);

        var agent = new ApiKeyMockProjectAgent(
            (_, host) =>
            {
                var engine = new FakeChatEngine(host);
                engine.StatusChanged += (_, _) =>
                {
                    if (ran)
                    {
                        return;
                    }

                    ran = true;

                    try
                    {
                        ToolArgumentShapeFuzzRunner.Run(new Entrance(tool, host, work));
                    }
                    catch (Exception ex)
                    {
                        failure = ExceptionDispatchInfo.Capture(ex);
                    }
                };
                return engine;
            },
            build
        );

        await agent.RunAsync(
            new MockProjectAgentRequest(
                WorkingDirectory: work,
                ProjectName: Project,
                AdditionalInstructions: null,
                Model: "gpt-4o",
                Profile: MockProjectTargetProfile.Wpf
            ),
            _ => { },
            TestContext.Current.CancellationToken
        );

        ran.Should().BeTrue("生成の最初のターンが総当たりを流す");
        failure?.Throw();
    }

    /// <summary>提出のツールの入口（生成の実行中のツールホスト）</summary>
    private sealed class Entrance(
        ToolArgumentShapeFuzzRunner.Tool tool,
        IErDiagramToolHost host,
        string work
    ) : ToolArgumentShapeFuzzRunner.Entrance
    {
        /// <summary>入口から漏れた例外の接頭辞</summary>
        private const string RawExceptionPrefix = "入口から漏れた ";

        public override string Scope => ToolArgumentFuzzDimensions.MockEmitScope;

        public override KnownCaseLedger Ledger => MockEmitToolArgumentShapeFuzzTests.Ledger;

        public override int MinimumCases => 17;

        public override IReadOnlyList<ToolArgumentShapeFuzzRunner.Tool> Tools() => [tool];

        public override (string Result, bool Success) RunBaseline(
            string toolName,
            JsonObject args
        ) => Run(toolName, args);

        public override ToolArgumentShapeFuzzRunner.CaseOutcome RunCase(
            string toolName,
            JsonNode? args
        )
        {
            var before = Contents();
            var (result, success) = Run(toolName, args);

            return new(
                result,
                success,
                () => Contents() == before ? null : "失敗したのに出力フォルダが変わった"
            );
        }

        public override bool IsRawException(string result) =>
            result.StartsWith(RawExceptionPrefix, StringComparison.Ordinal);

        public override string ShapeRefusal(ToolArgumentProblem problem) =>
            ToolArgumentShape.DescribeEnglish(problem);

        private (string Result, bool Success) Run(string toolName, JsonNode? args)
        {
            try
            {
                return host.Execute(toolName, ToolArgumentFuzz.JsonText(args));
            }
            catch (Exception ex)
            {
                return ($"{RawExceptionPrefix}{ex.GetType().Name}：{ex.Message}", false);
            }
        }

        /// <summary>出力フォルダの全ファイルの名前と内容</summary>
        private string Contents() =>
            string.Join(
                "\n",
                Directory
                    .EnumerateFiles(work, "*", SearchOption.AllDirectories)
                    .Order(StringComparer.Ordinal)
                    .Select(path =>
                        $"{Path.GetRelativePath(work, path)}={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))}"
                    )
            );
    }
}
