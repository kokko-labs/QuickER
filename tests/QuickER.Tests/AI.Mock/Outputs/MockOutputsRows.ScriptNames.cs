using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.AI.Mock.Outputs;

internal static partial class MockOutputsRows
{
    /// <summary>別々の画面のスクリプトが最上位で宣言した同じ名前を、保存の警告と単一 HTML の書き出しが知らせるか</summary>
    /// <remarks>
    /// 期待は、2 つのスクリプトを 1 つのページで順に流したときの JavaScript の答え（後のスクリプトが構文エラーで止まるか、
    /// 前の宣言が置き換わる）から手で書く。
    /// </remarks>
    private static IEnumerable<ScenarioRow<MockOutputScenario>> ScriptNames() =>
        [
            .. new (string Id, string First, string Second, bool Collides)[]
            {
                ("const-const", "const items = [];", "const items = [];", true),
                ("let-let", "let items = [];", "let items = [];", true),
                ("class-class", "class items {}", "class items {}", true),
                ("var-const", "var items = [];", "const items = [];", true),
                ("const-var", "const items = [];", "var items = [];", true),
                ("function-let", "function items() {}", "let items = 1;", true),
                ("async-function-let", "async function items() {}", "let items = 1;", true),
                ("generator-let", "function* items() {}", "let items = 1;", true),
                ("var-var", "var items = [];", "var items = [];", true),
                ("function-function", "function items() {}", "function items() {}", true),
                ("different-names", "const items = [];", "const rows = [];", false),
                ("different-case", "const items = [];", "const Items = [];", false),
                (
                    "inside-function",
                    "const items = [];",
                    "function init() { const items = []; }",
                    false
                ),
                ("inside-block", "const items = [];", "{ const items = []; }", false),
                ("inside-for", "const item = 1;", "for (const item of []) {}", false),
                ("after-block", "const items = [];", "if (a) { b(); } const items = [];", true),
                ("inside-string", "const items = [];", "var a = 'x; const items = []';", false),
                ("inside-comment", "const items = [];", "// const items = [];", false),
                ("inside-block-comment", "const items = [];", "/* const items = 1; */", false),
                ("string-with-brace", "const items = [];", "var a = '{'; const items = [];", true),
                ("japanese-name", "const 一覧 = [];", "const 一覧 = [];", true),
            }.Select(c =>
                Row(
                    $"script-names-{c.Id}",
                    $"別々の画面のスクリプト「{c.First}」と「{c.Second}」：単一 HTML では{(c.Collides ? "名前がぶつかるので、保存と書き出しで名前と画面を知らせる" : "一緒に動くので知らせない")}",
                    [
                        (MockOutputSut.Validator, "script-names"),
                        (MockOutputSut.Bundle, "script-names"),
                    ],
                    context =>
                        RunNames(
                            context,
                            $"<script>{c.First}</script>",
                            $"<script>{c.Second}</script>",
                            c.Collides
                        )
                )
            ),
            .. new (string Id, string Open, bool Shares)[]
            {
                ("module", "<script type=\"module\">", false),
                ("json", "<script type=\"application/json\">", false),
                ("javascript", "<script type=\"text/javascript\">", true),
                ("empty-type", "<script type=\"\">", true),
                ("defer", "<script defer>", true),
            }.Select(c =>
                Row(
                    $"script-names-tag-{c.Id}",
                    $"開始タグ {c.Open} のスクリプトは、ほかの画面と名前を{(c.Shares ? "共有する" : "共有しない")}",
                    [
                        (MockOutputSut.Validator, "script-names"),
                        (MockOutputSut.Bundle, "script-names"),
                    ],
                    context =>
                        RunNames(
                            context,
                            "<script>const items = [];</script>",
                            $"{c.Open}const items = [];</script>",
                            c.Shares
                        )
                )
            ),
            Row(
                "script-names-in-comment",
                "コメントの中のスクリプトは動かないので、名前がぶつかるとは知らせない",
                [(MockOutputSut.Validator, "script-names"), (MockOutputSut.Bundle, "script-names")],
                context =>
                    RunNames(
                        context,
                        "<script>const items = [];</script>",
                        "<!-- <script>const items = [];</script> -->",
                        collides: false
                    )
            ),
            Row(
                "script-names-same-screen-only",
                "1 つの画面の中だけで重なる名前と、ほかの画面どうしのぶつかりは、保存した画面の警告に出さない",
                [(MockOutputSut.Validator, "script-names"), (MockOutputSut.Bundle, "script-names")],
                context =>
                {
                    const string Twice =
                        "<script>const own = 1;</script><script>const own = 2;</script>";
                    var store = context.CreateStore();
                    SaveNamed(store, "A.html", "<script>const items = [];</script>");
                    SaveNamed(store, "B.html", "<script>const items = [];</script>");

                    NamedWarnings(SaveNamed(store, "C.html", Twice), "items").Should().Be(0);
                    NamedWarnings(SaveNamed(store, "C.html", Twice), "own").Should().Be(0);
                    MockBundleExporter
                        .FindNameCollisions(store)
                        .Select(collision => collision.Name)
                        .Should()
                        .Equal("items");
                }
            ),
        ];

    private static void RunNames(
        MockOutputsContext context,
        string first,
        string second,
        bool collides
    )
    {
        var store = context.CreateStore();
        SaveNamed(store, "A.html", first);

        var warnings = SaveNamed(store, "B.html", second);

        warnings
            .Count(warning => warning.Contains("A.html", StringComparison.Ordinal))
            .Should()
            .Be(collides ? 1 : 0);
        MockBundleExporter
            .FindNameCollisions(store)
            .Select(collision => string.Join(",", collision.Files))
            .Should()
            .Equal(collides ? ["A.html,B.html"] : Array.Empty<string>());
    }

    private static IReadOnlyList<string> SaveNamed(
        MockFolderStore store,
        string file,
        string script
    ) => store.SaveScreen(file, file, "", $"<html><body>{script}</body></html>", [], "v1");

    private static int NamedWarnings(IReadOnlyList<string> warnings, string name) =>
        warnings.Count(warning => warning.Contains($"'{name}'", StringComparison.Ordinal));
}
