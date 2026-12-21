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

    /// <summary>remarks の段落の末尾の句点の規則が拾う出現の名前</summary>
    private const string RemarksParagraphWithoutPeriod = "<remarks> の段落の末尾に 。が無い";

    /// <summary>remarks の直書きの本文の末尾の句点の規則が拾う出現の名前</summary>
    private const string RemarksLooseChunkWithoutPeriod =
        "<remarks> の直書きの本文の末尾に 。が無い";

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
            // remarks の直下の段落のうち、末尾が 。でないもの（語・括弧・参照・入れ子の段落・後ろが一覧でない「：」）を拾い、
            // 。で終わる段落（参照の後・閉じタグの前の空の行）・段落に分けない remarks の文・summary の中の段落・入れ子の内側の段落は拾わない
            new SourceRuleProbe(
                "doc-comment-remarks-para-period-forms",
                "doc-comment-remarks-para-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "/// <summary>見出し<para>見出しの段落</para></summary>\n"
                            + "/// <remarks>\n"
                            + "/// <para>句点で終わる段落。</para>\n"
                            + "/// <para>\n/// 句点の無い段落\n/// </para>\n"
                            + "/// <para>括弧で終わる段落（条件）</para>\n"
                            + "/// <para>参照で終わる <see cref=\"Probe\"/></para>\n"
                            + "/// <para>参照の後の句点 <see cref=\"Probe\"/>。</para>\n"
                            + "/// <para>\n/// 閉じタグの前に空の行。\n///\n/// </para>\n"
                            + "/// <para>外の段落。\n/// <para>内側の段落</para>\n/// </para>\n"
                            + "/// <para>後ろが段落の「：」</para>\n"
                            + "/// 段落に分けない文\n"
                            + "/// </remarks>\n"
                            + "internal static class Probe\n{\n}\n",
                        RemarksParagraphWithoutPeriod,
                        RemarksParagraphWithoutPeriod,
                        RemarksParagraphWithoutPeriod,
                        RemarksParagraphWithoutPeriod,
                        RemarksParagraphWithoutPeriod
                    ),
                ]
            ),
            // 例外 1：「：」か半角の「:」で終わり、remarks の中の次の要素が list か code の段落は拾わない。次が段落・文の区切りは拾う
            new SourceRuleProbe(
                "doc-comment-remarks-para-period-colon-before-block",
                "doc-comment-remarks-para-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "/// <summary>見出し</summary>\n"
                            + "/// <remarks>\n"
                            + "/// <para>次の一覧：</para>\n"
                            + "/// <list type=\"bullet\"><item>項目</item></list>\n"
                            + "/// <para>次のコード：</para>\n"
                            + "/// <code>var x = 1;</code>\n"
                            + "/// <para>次も段落：</para>\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// <para>次は文：</para>\n"
                            + "/// 段落に分けない文。\n"
                            + "/// <para>半角の区切り:</para>\n"
                            + "/// <list type=\"bullet\"><item>項目</item></list>\n"
                            + "/// <para>次も段落の半角の区切り:</para>\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// </remarks>\n"
                            + "internal static class Probe\n{\n}\n",
                        RemarksParagraphWithoutPeriod,
                        RemarksParagraphWithoutPeriod,
                        RemarksParagraphWithoutPeriod
                    ),
                ]
            ),
            // 例外 2：最後の要素が list の段落は拾わない。list の後ろに句点の無い文が続く段落は拾い、句点で終わる文は拾わない
            new SourceRuleProbe(
                "doc-comment-remarks-para-period-list-last",
                "doc-comment-remarks-para-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "/// <summary>見出し</summary>\n"
                            + "/// <remarks>\n"
                            + "/// <para>\n/// 一覧で閉じる段落：\n/// <list type=\"bullet\">\n/// <item>項目</item>\n/// </list>\n/// </para>\n"
                            + "/// <para>\n/// 一覧の後に文：\n/// <list type=\"bullet\"><item>項目</item></list>\n/// 句点の無い文\n/// </para>\n"
                            + "/// <para>\n/// 一覧の後に文：\n/// <list type=\"bullet\"><item>項目</item></list>\n/// 句点で終わる文。\n/// </para>\n"
                            + "/// </remarks>\n"
                            + "internal static class Probe\n{\n}\n",
                        RemarksParagraphWithoutPeriod
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中の remarks の段落も拾う
            new SourceRuleProbe(
                "doc-comment-remarks-para-period-inactive-branch",
                "doc-comment-remarks-para-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n#if QUICKER_PROBE_NEVER\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks><para>外れる分岐の段落</para></remarks>\n"
                            + "    private const int X = 1;\n#endif\n}\n",
                        RemarksParagraphWithoutPeriod
                    ),
                ]
            )
            {
                InactiveBranch = true,
            },
            // remarks の直書きの本文を para・list・code で切った塊のうち、末尾が 。でないもの（語・括弧・参照・1 行の remarks・
            // 閉じタグが同じ行・一覧の前後の文）を拾い、。で終わる塊（参照の後・閉じタグの前の空の行）・段落だけの remarks・
            // 一覧・コードで終わる remarks・summary の直書き・空の remarks は拾わない。一覧・コードで塊を切らないと、
            // 一覧・コードで終わる remarks の塊が増えて並びが崩れる
            new SourceRuleProbe(
                "doc-comment-remarks-loose-period-forms",
                "doc-comment-remarks-loose-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "/// <summary>見出し</summary>\n"
                            + "/// <remarks>\n"
                            + "/// 句点で終わる文。\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// 句点の無い文\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// 括弧で終わる文（条件）\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// 参照で終わる <see cref=\"Probe\"/>\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// 参照の後の句点 <see cref=\"Probe\"/>。\n"
                            + "/// <list type=\"bullet\"><item>項目</item></list>\n"
                            + "/// 一覧の後の文\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// 一覧の前の文\n"
                            + "/// <list type=\"bullet\"><item>項目</item></list>\n"
                            + "/// </remarks>\n"
                            + "internal static class Probe\n{\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>1 行の remarks</remarks>\n"
                            + "    private const int A = 1;\n\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>\n    /// 閉じタグが同じ行</remarks>\n"
                            + "    private const int B = 1;\n\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks><para>段落だけ。</para></remarks>\n"
                            + "    private const int C = 1;\n\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>\n    /// 一覧の前の文。\n    /// <list type=\"bullet\"><item>項目</item></list>\n    /// </remarks>\n"
                            + "    private const int D = 1;\n\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks></remarks>\n"
                            + "    private const int E = 1;\n\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>\n    /// 閉じタグの前に空の行。\n    ///\n    /// </remarks>\n"
                            + "    private const int F = 1;\n\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>\n    /// コードの前の文。\n    /// <code>var x = 1;</code>\n    /// </remarks>\n"
                            + "    private const int G = 1;\n}\n",
                        RemarksLooseChunkWithoutPeriod,
                        RemarksLooseChunkWithoutPeriod,
                        RemarksLooseChunkWithoutPeriod,
                        RemarksLooseChunkWithoutPeriod,
                        RemarksLooseChunkWithoutPeriod,
                        RemarksLooseChunkWithoutPeriod,
                        RemarksLooseChunkWithoutPeriod
                    ),
                ]
            ),
            // 例外：「：」か半角の「:」で終わり、remarks の中の次の要素が list か code の塊は拾わない。
            // 次が段落の塊・remarks の終わりの塊は拾う
            new SourceRuleProbe(
                "doc-comment-remarks-loose-period-colon-before-block",
                "doc-comment-remarks-loose-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "/// <summary>見出し</summary>\n"
                            + "/// <remarks>\n"
                            + "/// 次の一覧：\n"
                            + "/// <list type=\"bullet\"><item>項目</item></list>\n"
                            + "/// 次のコード：\n"
                            + "///\n"
                            + "/// <code>var x = 1;</code>\n"
                            + "/// 半角の区切り:\n"
                            + "/// <list type=\"bullet\"><item>項目</item></list>\n"
                            + "/// 次は段落：\n"
                            + "/// <para>段落の文。</para>\n"
                            + "/// 終わりの区切り：\n"
                            + "/// </remarks>\n"
                            + "internal static class Probe\n{\n}\n",
                        RemarksLooseChunkWithoutPeriod,
                        RemarksLooseChunkWithoutPeriod
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中の remarks の直書きの本文も拾う
            new SourceRuleProbe(
                "doc-comment-remarks-loose-period-inactive-branch",
                "doc-comment-remarks-loose-period-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        "internal static class Probe\n{\n#if QUICKER_PROBE_NEVER\n"
                            + "    /// <summary>見出し</summary>\n"
                            + "    /// <remarks>外れる分岐の本文</remarks>\n"
                            + "    private const int X = 1;\n#endif\n}\n",
                        RemarksLooseChunkWithoutPeriod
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
