using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.Mock.Outputs.MockOutputsContext;

namespace QuickER.Tests.AI.Mock.Outputs;

internal static partial class MockOutputsRows
{
    /// <summary>画面のファイル名の置き場所</summary>
    internal enum LinkPlace
    {
        /// <summary><c>a</c> の <c>href</c></summary>
        Anchor,

        /// <summary><c>onclick</c> の中の <c>location.href</c></summary>
        OnClick,

        /// <summary>本文のスクリプトの <c>location.href</c></summary>
        Script,

        /// <summary><c>head</c> のスクリプトの <c>location.href</c></summary>
        HeadScript,

        /// <summary><c>form</c> の <c>action</c></summary>
        Form,

        /// <summary><c>iframe</c> の <c>src</c></summary>
        Iframe,
    }

    /// <summary>ファイル名の後ろに付く物</summary>
    internal enum LinkSuffix
    {
        /// <summary>なし</summary>
        None,

        /// <summary>フラグメント</summary>
        Fragment,

        /// <summary>問い合わせ</summary>
        Query,

        /// <summary>問い合わせとフラグメント</summary>
        QueryFragment,

        /// <summary>スクリプトで値を継ぎ足す問い合わせ（スクリプトの置き場所だけ）</summary>
        Concatenated,
    }

    /// <summary>引用符</summary>
    internal enum LinkQuote
    {
        /// <summary>二重</summary>
        Double,

        /// <summary>一重</summary>
        Single,

        /// <summary>引用符なし（属性）・バッククォート（スクリプト）</summary>
        Other,
    }

    private static bool IsScript(LinkPlace place) =>
        place is LinkPlace.OnClick or LinkPlace.Script or LinkPlace.HeadScript;

    /// <summary>置き場所 × 後ろに付く物 × 引用符：単一 HTML で移れるか、移れないと警告するかのどちらか</summary>
    /// <remarks>
    /// 期待は綴りと置き場所から手で決める（製品の正規表現で予言しない）。移れるのは、引用符で囲んだ <c>href</c> の値が
    /// そのまま行き先になる形だけ。リンク先はどの行も既にある画面。
    /// </remarks>
    private static IEnumerable<ScenarioRow<MockOutputScenario>> LinkPlaces() =>
        [
            .. from place in Enum.GetValues<LinkPlace>()
            from suffix in Enum.GetValues<LinkSuffix>()
            where suffix is not LinkSuffix.Concatenated || IsScript(place)
            from quote in Enum.GetValues<LinkQuote>()
            let moves = place is not (LinkPlace.Form or LinkPlace.Iframe)
                && suffix is not LinkSuffix.Concatenated
                && quote is not LinkQuote.Other
            select Row(
                $"place-{place}-{suffix}-{quote}".ToLowerInvariant(),
                $"画面のファイル名を {place} に {suffix}・{quote} で書くと、単一 HTML では{(moves ? "画面へ移れて警告しない" : "移れないので、保存のときに画面の名前を挙げて警告する")}",
                [
                    .. new[] { $"place-{place}", $"suffix-{suffix}", $"quote-{quote}" }.SelectMany(
                        aspect =>
                            new[]
                            {
                                (MockOutputSut.Validator, aspect.ToLowerInvariant()),
                                (MockOutputSut.Bundle, aspect.ToLowerInvariant()),
                            }
                    ),
                ],
                context => RunPlace(context, place, suffix, quote, moves)
            ),
            .. Enum.GetValues<LinkTarget>()
                .Select(target =>
                    Row(
                        $"unmovable-{KebabTarget(target)}",
                        $"単一 HTML で移れない形の警告は、リンク切れの検査と同じ画面の集合だけに出す（リンク先は {target}）",
                        [(MockOutputSut.Validator, "unmovable-target")],
                        _ =>
                            WarnsAbout(Screen("<form action=\"B.html\"></form>"), "B.html", target)
                                .Should()
                                .Be(
                                    target is not LinkTarget.Unknown,
                                    "移れない形の警告は知っている画面だけに出す"
                                )
                    )
                ),
            .. new (string Id, string Body, bool Warns)[]
            {
                ("visible-text", "<p>B.html を開く</p>", false),
                ("comment", "<!-- <form action=\"B.html\"></form> --><p>a</p>", false),
                ("style", "<style>.a{} /* B.html */</style>", false),
                ("other-case", "<form action=\"b.HTML\"></form>", true),
                ("longer-name", "<form action=\"AB.html\"></form>", false),
                ("name-prefix", "<form action=\"B.html.bak\"></form>", false),
                ("external-url", "<form action=\"https://example.com/B.html\"></form>", false),
                ("folder", "<form action=\"./B.html\"></form>", true),
                ("quoted-angle", "<form title=\"a > b\" action=\"B.html\"></form>", true),
                (
                    "with-movable-link",
                    "<a href=\"B.html\">b</a><form action=\"B.html\"></form>",
                    true
                ),
            }.Select(c =>
                Row(
                    $"unmovable-{c.Id}",
                    $"移れない形の警告：{c.Body} には{(c.Warns ? "出す" : "出さない")}",
                    [(MockOutputSut.Validator, "unmovable-text")],
                    _ => WarnsAbout(Screen(c.Body), "B.html", LinkTarget.Known).Should().Be(c.Warns)
                )
            ),
            Row(
                "unmovable-transition-target-without-extension",
                "画面のファイル名でない遷移先（拡張子の無い名前）が属性の値に出ても、移れない形の警告は出さない",
                [(MockOutputSut.Validator, "unmovable-target")],
                _ =>
                    MockContentValidator
                        .ValidateScreen(
                            "A.html",
                            Screen("<div class=\"list\"></div>"),
                            [new MockTransition { To = "list" }],
                            ["A.html"]
                        )
                        .Should()
                        .NotContain(warning => warning.Contains("single-file"))
            ),
            Row(
                "place-concatenated-to-missing-screen",
                "値を継ぎ足す形でも、無い画面を指していればリンク切れの警告を出す",
                [(MockOutputSut.Validator, "suffix-concatenated")],
                _ =>
                    WarnsAbout(
                            Screen("<script>location.href = \"C.html?id=\" + id;</script>"),
                            "C.html",
                            LinkTarget.Unknown
                        )
                        .Should()
                        .BeTrue()
            ),
        ];

    private static void RunPlace(
        MockOutputsContext context,
        LinkPlace place,
        LinkSuffix suffix,
        LinkQuote quote,
        bool moves
    )
    {
        var q =
            quote is LinkQuote.Double ? "\""
            : quote is LinkQuote.Single ? "'"
            : IsScript(place) ? "`"
            : "";
        var tail = suffix switch
        {
            LinkSuffix.None => "",
            LinkSuffix.Fragment => "#top",
            LinkSuffix.Query => "?id=1",
            LinkSuffix.QueryFragment => "?id=1#top",
            _ => quote is LinkQuote.Other ? "?id=${id}" : "?id=",
        };
        var after =
            suffix is LinkSuffix.Concatenated && quote is not LinkQuote.Other ? " + id" : "";
        var written = Snippet($"{q}B.html{tail}{q}{after}");
        var html =
            place is LinkPlace.HeadScript
                ? $"<!DOCTYPE html><html><head>{StyleLink}{written}</head><body><p>a</p></body></html>"
                : Screen(written);
        var store = context.CreateStore();
        store.SaveStylesheet("body{}", "css");
        store.SaveScreen("B.html", "b", "", Screen("<p>b</p>"), [], "v1");
        var warnings = store.SaveScreen("A.html", "a", "", html, [], "v2");
        var section = SectionOf(ExportBundle(store), "A");

        if (moves)
        {
            section
                .Contains(Snippet($"{q}#B{q}"), StringComparison.Ordinal)
                .Should()
                .BeTrue("単一 HTML で画面へ移れる");
            warnings.Should().BeEmpty();
        }
        else
        {
            warnings
                .Count(warning => warning.Contains("B.html", StringComparison.Ordinal))
                .Should()
                .Be(1, "単一 HTML で移れない形は画面の名前を挙げて警告する");
            section.Should().Contain(written);
        }

        string Snippet(string value) =>
            place switch
            {
                LinkPlace.Anchor => $"<a href={value}>x</a>",
                // 外側の引用符は、中の値と違うものにする
                LinkPlace.OnClick when quote is LinkQuote.Double =>
                    $"<button onclick='location.href={value}'>x</button>",
                LinkPlace.OnClick => $"<button onclick=\"location.href={value}\">x</button>",
                LinkPlace.Form => $"<form action={value}></form>",
                LinkPlace.Iframe => $"<iframe src={value}></iframe>",
                _ => $"<script>function go(id){{ location.href={value}; }}</script>",
            };
    }

    /// <summary>検証がファイル名を挙げて警告するか</summary>
    private static bool WarnsAbout(string html, string file, LinkTarget target) =>
        MockContentValidator
            .ValidateScreen(
                "A.html",
                html,
                // この画面の遷移に載せた行き先は、乖離の検査が別の警告で名指しするので、画面としても渡す
                target is LinkTarget.Transition
                    ? [new MockTransition { From = "A.html", To = file }]
                    : [],
                target is LinkTarget.Known or LinkTarget.Transition ? [file] : [],
                target is LinkTarget.OtherScreen ? [file] : []
            )
            .Any(warning => warning.Contains(file, StringComparison.Ordinal));

    /// <summary>本文の外の <c>script</c> と <c>style</c> の置き場所</summary>
    private static IEnumerable<ScenarioRow<MockOutputScenario>> OutsideBody()
    {
        const string Script = "<script>var marker = 1;</script>";
        const string Style = "<style>.marker{}</style>";

        foreach (var (kind, tag) in new[] { ("script", Script), ("style", Style) })
        {
            foreach (
                var (slug, html, kept) in new[]
                {
                    ("head", $"<html><head>{tag}</head><body><p>a</p></body></html>", true),
                    ("no-head-tag", $"<html>{tag}<body><p>a</p></body></html>", true),
                    ("after-body", $"<html><head></head><body><p>a</p></body>{tag}</html>", true),
                    ("no-body-tag", $"<html>{tag}<p>a</p></html>", true),
                    (
                        "head-comment",
                        $"<html><head><!-- {tag} --></head><body><p>a</p></body></html>",
                        false
                    ),
                    (
                        "body-comment",
                        $"<html><head></head><body><!-- {tag} --><p>a</p></body></html>",
                        false
                    ),
                }
            )
            {
                yield return Row(
                    $"outside-body-{kind}-{slug}",
                    $"{kind} を {slug} に書いた画面の単一 HTML：{(kept ? "画面の section に 1 つ残る" : "コメントの中なので、働く要素にはならない")}",
                    [(MockOutputSut.Bundle, $"bundle-outside-{kind}")],
                    context =>
                    {
                        var section = SectionFor(context, html);
                        var live = System.Text.RegularExpressions.Regex.Replace(
                            section,
                            "<!--[\\s\\S]*?-->",
                            string.Empty
                        );
                        (live.Split(tag).Length - 1)
                            .Should()
                            .Be(kept ? 1 : 0, "本文の外の要素は、元と同じだけ働く");
                    }
                );
            }
        }

        yield return Row(
            "outside-body-script-order",
            "本文の外と中のスクリプトは、元の順（head・本文・本文の後ろ）で本文の後ろに置く",
            [(MockOutputSut.Bundle, "bundle-outside-script")],
            context =>
            {
                var section = SectionFor(
                    context,
                    "<html><head><script>var one;</script></head><body><script>var two;</script><p>last</p></body><script>var three;</script></html>"
                );
                new[] { "<p>last</p>", "var one;", "var two;", "var three;" }
                    .Select(text => section.IndexOf(text, StringComparison.Ordinal))
                    .Should()
                    .NotContain(-1, "本文の外の要素は、元と同じだけ働く")
                    .And.BeInAscendingOrder();
            }
        );
        yield return Row(
            "outside-body-same-name-across-screens",
            "別々の画面が同じ名前を宣言するスクリプトは、どちらもそのまま残る（単一 HTML ではぶつかる。知らせるのは script-names-* の行）",
            [(MockOutputSut.Bundle, "bundle-outside-script")],
            context =>
            {
                var store = context.CreateStore();
                store.SaveScreen(
                    "A.html",
                    "a",
                    "",
                    "<html><head><script>const items = [1];</script></head><body><p>a</p></body></html>",
                    [],
                    "v1"
                );
                store.SaveScreen(
                    "B.html",
                    "b",
                    "",
                    "<html><head></head><body><script>const items = [2];</script></body></html>",
                    [],
                    "v2"
                );
                var bundle = ExportBundle(store);
                SectionOf(bundle, "A")
                    .Contains("const items = [1];", StringComparison.Ordinal)
                    .Should()
                    .BeTrue("本文の外の要素は、元と同じだけ働く");
                SectionOf(bundle, "B").Should().Contain("const items = [2];");
            }
        );
    }

    private static string SectionFor(MockOutputsContext context, string html)
    {
        var store = context.CreateStore();
        store.SaveScreen("A.html", "a", "", html, [], "v1");
        return SectionOf(ExportBundle(store), "A");
    }
}
