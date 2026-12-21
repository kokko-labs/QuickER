namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：テストが書く「既知の乖離」と「保守側」の名指し</summary>
/// <remarks>
/// 名指しの判定は本物の docs と台帳を読むので、正しい名指しには実在する見出し（<c>docs/code-generation-queries.ja.md</c> の「NULL の補償」）と
/// 台帳の Accepted（項目 4a8 の照らす範囲に入れない名前 Http）を使う。架空の見出しは語を分けて実行時につなぐ。
/// このファイルは規則の範囲から外してある（拾う形を合成のソースとして書くため）。
/// </remarks>
internal static partial class SourceRuleProbes
{
    /// <summary>docs/code-generation.ja.md に無い見出し</summary>
    private static readonly string FictitiousHeading = string.Concat("架空の", "見出し");

    private static IEnumerable<SourceRuleProbe> Claims() =>
        [
            // 名指しの無い語・架空の見出し・ちょうど 1 つでない見出し・既知の割り切りの段落の無い節・台帳の Pending を拾い、
            // docs の節・台帳の Accepted・次の行に続けた名指し・文字列の連結の中の名指しは拾わない（英語は大文字小文字を無視する）
            new SourceRuleProbe(
                "known-divergence-named-forms",
                "known-divergence-named",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "// 既知の乖離：名指しなし\n"
                            + "internal static class Probe\n{\n"
                            + "    // 既知の割り切り（docs/code-generation-queries.ja.md「NULL の補償」）\n"
                            + "    private const int A = 1;\n\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>既知の制限（<c>docs/code-generation.ja.md</c>「"
                            + FictitiousHeading
                            + "」）</remarks>\n"
                            + "    private const int B = 1;\n\n"
                            + "    // known limitation: docs/import-export.ja.md「Excel 定義書（.xlsx）」\n"
                            + "    private const int C = 1;\n\n"
                            + "    // Known divergence: docs/code-generation.ja.md「生成される型の名前」\n"
                            + "    private const int D = 1;\n\n"
                            + "    // 既知の制限（ledger:4a8/range/Http）\n"
                            + "    private const int E = 1;\n\n"
                            + "    // 既知の制限（ledger:ha4/column-type/money）\n"
                            + "    private const int F = 1;\n\n"
                            + "    // 既知の乖離の文が続き、\n"
                            + "    // 名指しは次の行（`docs/code-generation-queries.ja.md`「NULL の補償」）\n"
                            + "    private const int G = 1;\n\n"
                            + "    private const string H = \"既知の\" + \"乖離の文\";\n"
                            + "    private const string I = \"既知の割り切り \" + (\"docs/code-generation-queries.ja.md「NULL の補償」\");\n"
                            + "    private static string J(int x) => $\"{x} known divergence\";\n}\n",
                        "既知の乖離 に名指しが無い",
                        "既知の制限 に名指しが無い",
                        "known limitation に名指しが無い",
                        "known divergence に名指しが無い",
                        "既知の制限 に名指しが無い",
                        "既知の乖離 に名指しが無い",
                        "known divergence に名指しが無い"
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中のコメントも拾う
            new SourceRuleProbe(
                "known-divergence-named-inactive-branch",
                "known-divergence-named",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n#if QUICKER_PROBE_NEVER\n"
                            + "    // 既知の乖離（名指しなし）\n"
                            + "    private const int X = 1;\n#endif\n}\n",
                        "既知の乖離 に名指しが無い"
                    ),
                    // コメントだけの外れる分岐（分岐の中にトークンが無い）
                    new ProbeFile(
                        "ProbeCommentOnly.cs",
                        "internal static class ProbeCommentOnly\n{\n    private const int Y = 1;\n#if QUICKER_PROBE_NEVER\n"
                            + "    // 既知の乖離（名指しなし）\n#endif\n}\n",
                        "既知の乖離 に名指しが無い"
                    ),
                ]
            )
            {
                InactiveBranch = true,
            },
            // 判断の語の無い保守側・一覧に無い語・空の括弧・語の一部だけ一覧に無い並びを拾い、一覧の語 1 つと・で並べた語は拾わない
            new SourceRuleProbe(
                "conservative-side-names-decision-forms",
                "conservative-side-names-decision",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n"
                            + "    // 断られうる形は保守側に数える\n"
                            + "    private const int A = 1;\n\n"
                            + "    // 保守側（前寄せ）で数える\n"
                            + "    private const int B = 1;\n\n"
                            + "    // 保守側（安全）で数える\n"
                            + "    private const int C = 1;\n\n"
                            + "    // 保守側（除外・警告）と保守側（除外・安全）\n"
                            + "    private const int D = 1;\n\n"
                            + "    // 保守側（）\n"
                            + "    private const int E = 1;\n\n"
                            + "    private const string S = \"失敗は保守側\";\n}\n",
                        "保守側（判断の語が無い）",
                        "保守側（判断の語が無い）",
                        "保守側（判断の語が無い）",
                        "保守側（判断の語が無い）",
                        "保守側（判断の語が無い）"
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中のコメントも拾う
            new SourceRuleProbe(
                "conservative-side-names-decision-inactive-branch",
                "conservative-side-names-decision",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n#if QUICKER_PROBE_NEVER\n"
                            + "    // 保守側に数える\n"
                            + "    private const int X = 1;\n#endif\n}\n",
                        "保守側（判断の語が無い）"
                    ),
                    // コメントだけの外れる分岐（分岐の中にトークンが無い）
                    new ProbeFile(
                        "ProbeCommentOnly.cs",
                        "internal static class ProbeCommentOnly\n{\n    private const int Y = 1;\n#if QUICKER_PROBE_NEVER\n"
                            + "    // 保守側に数える\n#endif\n}\n",
                        "保守側（判断の語が無い）"
                    ),
                ]
            )
            {
                InactiveBranch = true,
            },
        ];
}
