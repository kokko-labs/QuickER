using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Mcp;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using MockStrings = QuickER.AI.Mock.Resources.Strings;

namespace QuickER.Tests.AI.Mock.Folder;

/// <summary>
/// モック生成の会話のツール（<see cref="MockFolderDesignTools"/>）へ、形の崩れた引数を総当たりで流す
/// </summary>
/// <remarks>
/// <para>
/// 入口は会話のエンジンが呼ぶのと同じ <see cref="MockFolderDesignSession.Execute"/>。流れと表明は
/// <see cref="ToolArgumentShapeFuzzRunner"/> が持ち、「失敗で何も変えない」はモックフォルダの全ファイルの内容で見る。
/// </para>
/// <para>
/// この入口だけの違い：<c>transitions</c>・<c>entities</c> の要素の崩れは、呼び出しを断らず、その要素を名指しする警告を返して、
/// ほかの要素を記録する（1 つの宣言の書き損じで画面の HTML ごと断ると、AI が全文を出し直すことになるため）。
/// 要素ごとの答えは <see cref="Expected"/> に手で書く。
/// </para>
/// </remarks>
public sealed class MockToolArgumentShapeFuzzTests : IDisposable
{
    /// <summary>既知の失敗。直したら外す</summary>
    private static readonly KnownCaseLedger Ledger = new(
        "ToolArgumentShapeFuzz.mock-design",
        ToolArgumentShapeFuzzKnownFailures.MockDesign
    );

    /// <summary>崩したケースが保存し直す画面</summary>
    private const string ScreenFile = "OrderList.html";

    private readonly TestTempFolder _temp = new();

    /// <inheritdoc />
    public void Dispose() => _temp.Dispose();

    [Fact(
        DisplayName = "モック生成の会話のツールは、形の崩れた引数を断り、遷移とエンティティの要素の崩れは名指しして飛ばし、失敗でフォルダを変えない"
    )]
    public void MalformedArguments_AreRefusedOrSkippedWithWarning()
    {
        // 必須の引数（手書き。要素の中の必須は、警告して飛ばす要素の決まり）
        var required = new Dictionary<string, string[]>
        {
            [MockFolderDesignTools.SaveScreenToolName] =
            [
                "file",
                "name",
                "html",
                "transitions[].to",
                "entities[].name",
            ],
            [MockFolderDesignTools.RemoveScreenToolName] = ["file"],
            [MockFolderDesignTools.SaveStylesheetToolName] = ["css"],
            [MockFolderDesignTools.GetScreenToolName] = ["file"],
        };
        var baselines = new Dictionary<string, JsonObject>
        {
            [MockFolderDesignTools.SaveScreenToolName] = SaveScreenBaseline(),
            [MockFolderDesignTools.RemoveScreenToolName] = new() { ["file"] = ScreenFile },
            [MockFolderDesignTools.SaveStylesheetToolName] = new()
            {
                ["css"] = "body{color:#222}",
                ["revision_note"] = "配色",
            },
            [MockFolderDesignTools.GetScreenToolName] = new() { ["file"] = ScreenFile },
        };
        var definitions = MockFolderDesignTools.GetDefinitions();

        // ツールを足したら、成功する引数と必須の一覧も足す（足し忘れたツールは崩されない）
        definitions
            .Where(ToolDefinitionOwners.HasArguments)
            .Select(definition => definition.Name)
            .Should()
            .BeEquivalentTo(baselines.Keys);

        var tools = baselines
            .Select(pair => new ToolArgumentShapeFuzzRunner.Tool(
                pair.Key,
                definitions.Single(definition => definition.Name == pair.Key).InputSchema,
                [("base", pair.Value)],
                required[pair.Key]
            ))
            .ToList();

        ToolArgumentShapeFuzzRunner.Run(new Entrance(tools, _temp.Path));
    }

    /// <summary>save_screen の成功する引数（遷移とエンティティを 2 つずつ持つ）</summary>
    private static JsonObject SaveScreenBaseline() =>
        new()
        {
            ["file"] = ScreenFile,
            ["name"] = "注文一覧",
            ["description"] = "注文の一覧",
            ["html"] = MockFolderHarness.ScreenHtml(
                "<a href=\"Detail.html\">明細</a><a href=\"Home.html\">戻る</a>"
            ),
            ["transitions"] = new JsonArray(
                new JsonObject { ["to"] = "Detail.html", ["trigger"] = "行" },
                new JsonObject { ["to"] = "Home.html", ["trigger"] = "戻る" }
            ),
            ["entities"] = new JsonArray(
                new JsonObject { ["name"] = "Order", ["operations"] = "CRU" },
                new JsonObject { ["name"] = "Customer", ["operations"] = "R" }
            ),
            ["revision_note"] = "列を足した",
        };

    /// <summary>要素の崩れの後に記録されているはずの宣言と、要素を名指しする語</summary>
    /// <param name="Transitions">画面から出る遷移（<c>遷移先/きっかけ</c>）</param>
    /// <param name="Entities">画面のエンティティ（<c>名前/操作</c>）</param>
    /// <param name="Name">警告のどれか 1 行が含むはずの語（崩れた要素の位置か、書いてあった名前）</param>
    private sealed record Skipped(string[] Transitions, string[] Entities, string Name);

    /// <summary>
    /// 要素の崩れの答え（手で書いた決まり。製品の解釈を呼んで作らない）。要素の崩れでなければ null
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>オブジェクトでない要素・必須（<c>to</c>・<c>name</c>）の無い要素は飛ばす</item>
    /// <item><c>trigger</c> の型違いは、きっかけだけを空にして遷移は残す</item>
    /// <item><c>operations</c> の型違いは、操作の無い宣言として飛ばす</item>
    /// <item>有効な <c>entities</c> が 1 つも無ければ、画面の元の宣言（種の <c>Legacy/R</c>）を残す</item>
    /// </list>
    /// </remarks>
    private static Skipped? Expected(ToolArgumentFuzz.Case fuzzCase)
    {
        if (
            !fuzzCase.MustFail
            || fuzzCase.Expected is not { } problem
            || Regex.Match(
                problem.Path,
                @"^(?<array>transitions|entities)\[(?<index>[0-9]+)\](\.(?<name>\w+))?$",
                RegexOptions.CultureInvariant
            )
                is not { Success: true } match
        )
        {
            return null;
        }

        string[] transitions = ["Detail.html/行", "Home.html/戻る"];
        string[] entities = ["Order/CRU", "Customer/R"];
        var index = int.Parse(
            match.Groups["index"].Value,
            System.Globalization.CultureInfo.InvariantCulture
        );
        var element = $"{match.Groups["array"].Value}[{index}]";
        var name = match.Groups["name"].Value;
        var alone = fuzzCase.Breakage == ToolArgumentFuzz.Breakages.Element;

        return (match.Groups["array"].Value, name) switch
        {
            ("transitions", "") => new(alone ? [] : transitions, entities, element),
            ("transitions", "to") => new([transitions[1 - index]], entities, element),
            ("transitions", "trigger") => new(
                index == 0 ? ["Detail.html/", transitions[1]] : [transitions[0], "Home.html/"],
                entities,
                element
            ),
            ("entities", "") => new(transitions, alone ? ["Legacy/R"] : entities, element),
            ("entities", "name") => new(transitions, [entities[1 - index]], element),
            ("entities", "operations") => new(
                transitions,
                [entities[1 - index]],
                index == 0 ? "'Order'" : "'Customer'"
            ),
            _ => throw new InvalidOperationException(
                $"[{fuzzCase.Id}] 要素の引数 {problem.Path} の崩れの答えを決めていない"
            ),
        };
    }

    /// <summary>モック生成の会話の入口（ケースごとに、画面 3 つと共有 CSS のある新しいモックフォルダで流す）</summary>
    private sealed class Entrance(
        IReadOnlyList<ToolArgumentShapeFuzzRunner.Tool> tools,
        string root
    ) : ToolArgumentShapeFuzzRunner.Entrance
    {
        private int _count;
        private string _folder = string.Empty;
        private MockFolderDesignSession? _session;

        public override string Scope => ToolArgumentFuzzDimensions.MockDesignScope;

        public override KnownCaseLedger Ledger => MockToolArgumentShapeFuzzTests.Ledger;

        public override int MinimumCases => 130;

        public override IReadOnlyList<ToolArgumentShapeFuzzRunner.Tool> Tools() => tools;

        public override (string Result, bool Success) RunBaseline(string toolName, JsonObject args)
        {
            PrepareCase();
            return Run(toolName, args);
        }

        public override void PrepareCase()
        {
            _folder = Path.Combine(
                root,
                (_count++).ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            var store = MockFolderStore.CreateNew(_folder, "受注管理", "# schema");
            store.SaveStylesheet("body{color:#111}", "css");

            foreach (var file in new[] { ScreenFile, "Detail.html", "Home.html" })
            {
                store.SaveScreen(
                    file,
                    "元の名前",
                    "元の説明",
                    MockFolderHarness.ScreenHtml("<h1>元</h1>"),
                    [],
                    "初版",
                    file == ScreenFile
                        ? [new MockScreenEntity { Name = "Legacy", Operations = "R" }]
                        : null
                );
            }

            _session = new MockFolderDesignSession(host => new FakeChatEngine(host), store);
        }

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
                () => Contents() == before ? null : "失敗したのにモックフォルダが変わった"
            );
        }

        public override bool IsRawException(string result) =>
            result.StartsWith(RawExceptionPrefix, StringComparison.Ordinal);

        public override string ShapeRefusal(ToolArgumentProblem problem) =>
            problem.Path == ToolArgumentFuzz.RootType
                ? string.Format(
                    MockStrings.Mock_ArgumentsParseFailedResult,
                    "The arguments must be a JSON object."
                )
                : ToolArgumentShape.DescribeEnglish(problem);

        public override Func<string, string?>? SkipCheck(ToolArgumentFuzz.Case fuzzCase) =>
            Expected(fuzzCase) is { } expected ? result => FindProblem(expected, result) : null;

        /// <summary>記録された宣言と、要素を名指しする警告を確かめる</summary>
        private string? FindProblem(Skipped expected, string result)
        {
            var manifest = MockFolderStore.Open(_folder).Manifest;
            var transitions = manifest
                .Transitions.Where(transition => transition.From == ScreenFile)
                .Select(transition => $"{transition.To}/{transition.Trigger}")
                .ToList();
            var entities = (
                manifest.Screens.Single(screen => screen.File == ScreenFile).Entities ?? []
            )
                .Select(entity => $"{entity.Name}/{entity.Operations}")
                .ToList();

            if (!transitions.SequenceEqual(expected.Transitions))
            {
                return $"記録した遷移が違う（期待 [{string.Join(", ", expected.Transitions)}]・実際 [{string.Join(", ", transitions)}]）";
            }

            if (!entities.SequenceEqual(expected.Entities))
            {
                return $"記録したエンティティが違う（期待 [{string.Join(", ", expected.Entities)}]・実際 [{string.Join(", ", entities)}]）";
            }

            return result
                .Split('\n')
                .Any(line =>
                    line.StartsWith("- ", StringComparison.Ordinal)
                    && line.Contains(expected.Name, StringComparison.Ordinal)
                )
                ? null
                : $"飛ばした要素 {expected.Name} を名指しする警告が無い";
        }

        /// <summary>入口から漏れた例外の接頭辞</summary>
        private const string RawExceptionPrefix = "入口から漏れた ";

        /// <summary>エンジンと同じ入口でツールを実行する</summary>
        private (string Result, bool Success) Run(string toolName, JsonNode? args)
        {
            try
            {
                return _session!.Execute(toolName, ToolArgumentFuzz.JsonText(args));
            }
            catch (Exception ex)
            {
                return ($"{RawExceptionPrefix}{ex.GetType().Name}：{ex.Message}", false);
            }
        }

        /// <summary>モックフォルダの全ファイルの名前と内容</summary>
        private string Contents() =>
            string.Join(
                "\n",
                Directory
                    .EnumerateFiles(_folder, "*", SearchOption.AllDirectories)
                    .Order(StringComparer.Ordinal)
                    .Select(path =>
                        $"{Path.GetRelativePath(_folder, path)}={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))}"
                    )
            );
    }
}
