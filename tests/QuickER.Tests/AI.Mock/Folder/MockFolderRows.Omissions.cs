using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.Mock.Folder.MockFolderHarness;

namespace QuickER.Tests.AI.Mock.Folder;

internal static partial class MockFolderRows
{
    /// <summary>引数の欠け方</summary>
    internal enum OmissionForm
    {
        /// <summary>書かない</summary>
        Omitted,

        /// <summary>null</summary>
        Null,

        /// <summary>型違い（数値）</summary>
        WrongType,

        /// <summary>空（空文字・空の配列）</summary>
        Empty,

        /// <summary>空白だけの文字列（配列の引数には無い）</summary>
        Blank,
    }

    /// <summary>欠けた引数への答え</summary>
    internal enum OmissionAnswer
    {
        /// <summary>断り、何も変えない</summary>
        Refuse,

        /// <summary>今の値を据え置く（新しい画面は空）</summary>
        Keep,

        /// <summary>値を消す</summary>
        Clear,

        /// <summary>値を消し、消えた物があれば警告で知らせる</summary>
        ClearWithWarning,

        /// <summary>決まった文を入れる</summary>
        DefaultText,
    }

    /// <summary>引数 1 つの決まり</summary>
    /// <param name="Omitted">書かない・null への答え</param>
    /// <param name="Empty">空・空白だけへの答え</param>
    /// <param name="IsArray">配列の引数か</param>
    internal sealed record OmissionRule(
        OmissionAnswer Omitted,
        OmissionAnswer Empty,
        bool IsArray = false
    )
    {
        /// <summary>欠け方への答え（型違いは、どの引数も断る）</summary>
        public OmissionAnswer AnswerTo(OmissionForm form) =>
            form switch
            {
                OmissionForm.Omitted or OmissionForm.Null => Omitted,
                OmissionForm.WrongType => OmissionAnswer.Refuse,
                _ => Empty,
            };
    }

    private static readonly OmissionRule Required = new(
        OmissionAnswer.Refuse,
        OmissionAnswer.Refuse
    );

    private static readonly OmissionRule Note = new(
        OmissionAnswer.DefaultText,
        OmissionAnswer.DefaultText
    );

    /// <summary>会話のツールの引数（<c>ツール.引数</c>）ごとの決まり（スキーマの引数と 2 方向に照合する）</summary>
    internal static readonly IReadOnlyDictionary<string, OmissionRule> OmissionRules =
        new Dictionary<string, OmissionRule>(StringComparer.Ordinal)
        {
            ["save_screen.file"] = Required,
            ["save_screen.name"] = Required,
            ["save_screen.html"] = Required,
            ["save_screen.description"] = new(OmissionAnswer.Keep, OmissionAnswer.Clear),
            // 遷移は同時に置き換える HTML の写しなので、省いても据え置かない（据え置くと古い遷移が残る）
            ["save_screen.transitions"] = new(
                OmissionAnswer.ClearWithWarning,
                OmissionAnswer.Clear,
                IsArray: true
            ),
            ["save_screen.entities"] = new(
                OmissionAnswer.Keep,
                OmissionAnswer.Clear,
                IsArray: true
            ),
            ["save_screen.revision_note"] = Note,
            ["save_stylesheet.css"] = Required,
            ["save_stylesheet.revision_note"] = Note,
            ["get_screen.file"] = Required,
            ["remove_screen.file"] = Required,
        };

    /// <summary>引数 × 欠け方 × 画面が既にあるか</summary>
    private static IEnumerable<ScenarioRow<MockFolderScenario>> Omissions() =>
        from rule in OmissionRules
        from form in Enum.GetValues<OmissionForm>()
        where !(rule.Value.IsArray && form is OmissionForm.Blank)
        from existing in new[] { true, false }
        // 新しい画面があるのは save_screen だけ
        where existing || rule.Key.StartsWith("save_screen.", StringComparison.Ordinal)
        let answer = rule.Value.AnswerTo(form)
        select Row(
            $"omission-{rule.Key.Replace('.', '-')}-{form}-{(existing ? "existing" : "new")}".ToLowerInvariant(),
            $"{(existing ? "既存" : "新しい")}の対象への {rule.Key} が {form} なら、答えは {answer}",
            MockFolderEntry.SessionTool,
            answer is OmissionAnswer.Refuse
                ? MockFolderOutcome.Refused
                : MockFolderOutcome.Succeeds,
            h => RunOmission(h, rule.Key, form, answer, existing)
        );

    private static void RunOmission(
        MockFolderHarness h,
        string path,
        OmissionForm form,
        OmissionAnswer answer,
        bool existing
    )
    {
        h.CreateNew();
        h.CreateSession();
        h.SaveStylesheet("body{color:#000}", "準備");
        h.SaveScreen("B.html", "B", "", ScreenHtml("<h1>B</h1>"), None, "準備");
        h.SaveScreen(
            "A.html",
            "旧名",
            "旧説明",
            ScreenHtml("<a href=\"B.html\">B</a>"),
            [new MockTransition { To = "B.html", Trigger = "旧" }],
            "準備",
            [Entity("Old", "R")]
        );
        var parts = path.Split('.');
        var file = existing ? "A.html" : "N.html";
        var arguments = FullArguments(parts[0], file);
        ApplyForm(arguments, parts[1], form, OmissionRules[path].IsArray);
        var manifestBefore = File.ReadAllText(h.ManifestPath);
        var filesBefore = FilesOf(h);

        var (result, success) = h.Execute(parts[0], JsonSerializer.Serialize(arguments));

        if (answer is OmissionAnswer.Refuse)
        {
            success.Should().BeFalse("この形は断る");
            File.ReadAllText(h.ManifestPath).Should().Be(manifestBefore);
            FilesOf(h).Should().Equal(filesBefore);
            return;
        }

        success.Should().BeTrue(result);
        var manifest = h.Reopen();
        var isNote = parts[1] == "revision_note";
        manifest
            .Revisions[^1]
            .Note.Should()
            .Be(
                !isNote ? "新しい改訂"
                : parts[0] == "save_screen" ? $"Saved screen '{file}'."
                : "Saved shared stylesheet."
            );

        if (parts[0] != "save_screen")
        {
            return;
        }

        var screen = manifest.Screens.Single(s => s.File == file);
        screen.Name.Should().Be("新名");
        (string.IsNullOrWhiteSpace(screen.Description) ? "" : screen.Description)
            .Should()
            .Be(Expected("description", "新説明", "旧説明"), "説明の答えは宣言どおり");
        string.Join(
                ",",
                manifest.Transitions.Where(t => t.From == file).Select(t => $"{t.To}:{t.Trigger}")
            )
            .Should()
            .Be(Expected("transitions", "B.html:新", "B.html:旧"));
        string.Join(",", (screen.Entities ?? []).Select(e => $"{e.Name}:{e.Operations}"))
            .Should()
            .Be(Expected("entities", "New:CR", "Old:R"));

        result
            .Contains("transitions argument was omitted", StringComparison.Ordinal)
            .Should()
            .Be(
                answer is OmissionAnswer.ClearWithWarning && existing,
                "省いたために消えた遷移があるときだけ、警告で知らせる"
            );

        string Expected(string argument, string given, string old) =>
            parts[1] != argument ? given
            : answer is OmissionAnswer.Keep && existing ? old
            : "";
    }

    /// <summary>全部の引数を書いた呼び出し</summary>
    private static Dictionary<string, object?> FullArguments(string tool, string file) =>
        tool switch
        {
            "save_screen" => new()
            {
                ["file"] = file,
                ["name"] = "新名",
                ["description"] = "新説明",
                ["html"] = ScreenHtml("<a href=\"B.html\">新</a>"),
                ["transitions"] = new[] { new { to = "B.html", trigger = "新" } },
                ["entities"] = new[] { new { name = "New", operations = "CR" } },
                ["revision_note"] = "新しい改訂",
            },
            "save_stylesheet" => new()
            {
                ["css"] = "body{color:#fff}",
                ["revision_note"] = "新しい改訂",
            },
            _ => new() { ["file"] = file },
        };

    private static void ApplyForm(
        Dictionary<string, object?> arguments,
        string argument,
        OmissionForm form,
        bool isArray
    )
    {
        arguments.Should().ContainKey(argument, "全部の引数を書いた呼び出しに、この引数がある");

        if (form is OmissionForm.Omitted)
        {
            arguments.Remove(argument);
            return;
        }

        arguments[argument] = form switch
        {
            OmissionForm.Null => null,
            OmissionForm.WrongType => 42,
            OmissionForm.Blank => "   ",
            _ => isArray ? Array.Empty<object>() : "",
        };
    }

    /// <summary>フォルダのファイルの名前と中身（mock.json を除く）</summary>
    private static List<string> FilesOf(MockFolderHarness h) =>
        Directory
            .EnumerateFiles(h.Folder)
            .Where(path => path != h.ManifestPath)
            .Order(StringComparer.Ordinal)
            .Select(path => $"{Path.GetFileName(path)}={File.ReadAllText(path)}")
            .ToList();
}
