namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：src・ワークフロー・スクリプト・生成テンプレートが名指すテストの名前と行 Id の実在</summary>
/// <remarks>
/// 規則は tests/ の実体（宣言とソースの文字列）と照合するので、実在する名前はこの表の外にある本物を使い、架空の行 Id は
/// tests/ のソースに現れないよう語をハイフンなしで分けて実行時につなぐ（このファイルも tests/ のソースに入る）。
/// </remarks>
internal static partial class SourceRuleProbes
{
    /// <summary>tests/ のどこにも無い行 Id（接頭辞は実在の行 Id と同じ <c>sync</c>）</summary>
    private static readonly string FictitiousRowId = string.Join(
        "-",
        "sync",
        "dialog",
        "zz",
        "missing"
    );

    /// <summary>実在する行 Id</summary>
    private const string RealRowId =
        "sync-dialog-execute-success-then-refresh-failure-stays-open-and-shows-error";

    private static IEnumerable<SourceRuleProbe> Comments() =>
        [
            // コメントの架空のテストの名前・メソッド・行 Id を拾い、実在する名前・行 Id・製品のテスト用メンバー（…ForTests）・
            // パターン・コードの中の名前は拾わない
            new SourceRuleProbe(
                "comment-test-names-src-forms",
                "comment-test-names-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "/// <summary>固定は <c>SourceRuleTests</c>・<c>NoSuchGuardTests</c>・<c>ResetForTests</c>・*AnyPatternTests</summary>\n"
                            + "/// <remarks>行 <c>"
                            + RealRowId
                            + "</c> と行 <c>"
                            + FictitiousRowId
                            + "</c>・<c>SourceRuleTests.NoSuchMethod</c></remarks>\n"
                            + "internal static class Probe\n{\n"
                            + "    // 照合は {Source,Missing}RuleTests\n"
                            + "    private const string Name = \"NoSuchCodeTests\";\n"
                            + "    /* ブロック NoSuchBlockTests */\n}\n",
                        "NoSuchGuardTests",
                        // 同じ行の中では、テストの名前を先に、行 Id を後に返す
                        "SourceRuleTests.NoSuchMethod",
                        "行 " + FictitiousRowId,
                        "MissingRuleTests",
                        "NoSuchBlockTests"
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中のコメントも拾う
            new SourceRuleProbe(
                "comment-test-names-src-inactive-branch",
                "comment-test-names-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n#if QUICKER_PROBE_NEVER\n"
                            + "    // 固定は NoSuchInactiveTests\n"
                            + "    private const int X = 1;\n#endif\n}\n",
                        "NoSuchInactiveTests"
                    ),
                ]
            )
            {
                InactiveBranch = true,
            },
            // summary の内容の最後の文字が 。のものを拾う（1 行・複数行の最後の行・括弧の後・参照の後・同じ行の閉じタグ・閉じタグの前の空の行）。
            // 文の間の 。・括弧の中の 。・段落の中の 。・最後が 。でない複数行は拾わない
            new SourceRuleProbe(
                "doc-comment-trailing-period-summary-forms",
                "doc-comment-trailing-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "/// <summary>1 行の見出し。</summary>\n"
                            + "internal static class Probe\n{\n"
                            + "    /// <summary>文が 2 つ。間にだけ付ける</summary>\n"
                            + "    private const int A = 1;\n\n"
                            + "    /// <summary>\n    /// 複数行の見出し。\n    /// 最後の行で止める。\n    /// </summary>\n"
                            + "    private const int B = 1;\n\n"
                            + "    /// <summary>\n    /// 複数行の見出し。\n    /// 最後の行は句点なし\n    /// </summary>\n"
                            + "    private const int C = 1;\n\n"
                            + "    /// <summary>括弧で終わる（条件）。</summary>\n"
                            + "    private const int D = 1;\n\n"
                            + "    /// <summary>括弧の中で止める（条件。）</summary>\n"
                            + "    private const int E = 1;\n\n"
                            + "    /// <summary>参照で終わる <see cref=\"A\"/>。</summary>\n"
                            + "    private const int F = 1;\n\n"
                            + "    /// <summary>\n    /// 閉じタグが同じ行。</summary>\n"
                            + "    private const int G = 1;\n\n"
                            + "    /// <summary>\n    /// 閉じタグの前に空の行。\n    ///\n    /// </summary>\n"
                            + "    private const int I = 1;\n\n"
                            + "    /// <summary>段落で終わる<para>段落の文。</para></summary>\n"
                            + "    private const int H = 1;\n}\n",
                        "<summary> の末尾の 。",
                        "<summary> の末尾の 。",
                        "<summary> の末尾の 。",
                        "<summary> の末尾の 。",
                        "<summary> の末尾の 。",
                        "<summary> の末尾の 。"
                    ),
                ]
            ),
            // 見出しの要素（param・typeparam・returns・value・exception）の末尾の 。を拾い、remarks の段落・行コメント・
            // 句点で終わらない param は拾わない
            new SourceRuleProbe(
                "doc-comment-trailing-period-other-elements",
                "doc-comment-trailing-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>\n    /// <para>段落の文。</para>\n    /// 段落を分けない文。\n    /// </remarks>\n"
                            + "    /// <typeparam name=\"T\">型。</typeparam>\n"
                            + "    /// <param name=\"value\">値。</param>\n"
                            + "    /// <param name=\"other\">句点なし</param>\n"
                            + "    /// <returns>\n    /// 戻り値。\n    /// </returns>\n"
                            + "    /// <exception cref=\"System.ArgumentException\">値が無いとき。</exception>\n"
                            + "    public static T M<T>(T value, int other) => value; // 行コメント。\n\n"
                            + "    /// <value>値の見出し。</value>\n"
                            + "    public static int P => 1;\n}\n",
                        "<typeparam> の末尾の 。",
                        "<param> の末尾の 。",
                        "<returns> の末尾の 。",
                        "<exception> の末尾の 。",
                        "<value> の末尾の 。"
                    ),
                ]
            ),
            // 文字列リテラル（生成コードの文字列）の中の XmlDoc の形は拾わず、本物の XmlDoc だけを拾う
            new SourceRuleProbe(
                "doc-comment-trailing-period-string-literals",
                "doc-comment-trailing-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n"
                            + "    private const string Generated = \"\"\"\n"
                            + "        /// <summary>生成する見出し。</summary>\n"
                            + "        public int X { get; }\n"
                            + "        \"\"\";\n\n"
                            + "    private const string Inline = \"/// <summary>文字列の見出し。</summary>\";\n\n"
                            + "    /// <summary>本物の見出し。</summary>\n"
                            + "    private const int A = 1;\n}\n",
                        "<summary> の末尾の 。"
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中の XmlDoc も拾う
            new SourceRuleProbe(
                "doc-comment-trailing-period-inactive-branch",
                "doc-comment-trailing-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n#if QUICKER_PROBE_NEVER\n"
                            + "    /// <summary>外れる分岐の見出し。</summary>\n"
                            + "    private const int X = 1;\n#endif\n}\n",
                        "<summary> の末尾の 。"
                    ),
                ]
            )
            {
                InactiveBranch = true,
            },
            // 本文の全部を読む規則（ワークフロー）は、コメントと絞り込みの文字列の架空のテストの名前を拾い、
            // QuickER.Tests のようなプロジェクト名は拾わない
            new SourceRuleProbe(
                "comment-test-names-workflows-forms",
                "comment-test-names-workflows",
                [
                    new ProbeFile(
                        "ci.yml",
                        "# 固定は ParityTests と NoSuchWorkflowTests\n"
                            + "run: dotnet test tests/QuickER.Tests/QuickER.Tests.csproj --filter \"FullyQualifiedName~NoSuchFilterTests\"\n",
                        "NoSuchWorkflowTests",
                        "NoSuchFilterTests"
                    ),
                ]
            ),
        ];
}
