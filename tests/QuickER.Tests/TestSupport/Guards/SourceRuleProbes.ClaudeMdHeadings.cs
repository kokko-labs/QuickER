namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：CLAUDE.md の外が名指す CLAUDE.md と詳細のファイルの見出しの実在</summary>
/// <remarks>
/// 規則はリポジトリの本物の CLAUDE.md と照合するので、拾わない側は本物の見出しを、拾う側は無い見出し・無いファイルを書く。
/// この表の架空の名指しの件数は <see cref="ClaudeMdHeadingMentions.FictitiousInputFiles"/> に載る。
/// </remarks>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> ClaudeMdHeadings() =>
        [
            // パスの形：ルートからのパス・フォルダを書かない CLAUDE.md（ルートだけ）・途中からのパス・詳細のファイル・無いファイル・見出しの無い名指し
            new SourceRuleProbe(
                "comment-claude-md-headings-paths",
                "comment-claude-md-headings-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        // 実在：src/QuickER.Model/CLAUDE.md「リレーションの列ペア」・CLAUDE.md「コーディング規約」・CLAUDE.md だけ
                        // 実在：src/QuickER.Provider/CLAUDE.type-notation.md「型マッパーは読み取る経路が読み書きできる型へ写す」・tests/CLAUDE.md だけ

                        // 見出しが無い：src/QuickER.Model/CLAUDE.md「架空の見出し」・src/QuickER.Provider/CLAUDE.type-notation.md「架空の話題」

                        // 見出しの前方だけ：src/QuickER.Model/CLAUDE.md「リレーションの列」

                        // フォルダを書かない名指しはルートだけ：CLAUDE.md「リレーションの列ペア」

                        // 途中からのパス：Model/CLAUDE.md「リレーションの列ペア」・ViewModels/CLAUDE.md だけ・CLAUDE.type-notation.md「型マッパー」

                        // 無いファイル：src/QuickER.Gone/CLAUDE.md「リレーションの列ペア」・src/QuickER.Model/CLAUDE.gone.md だけ
                        internal static class Probe;
                        """,
                        "src/QuickER.Model/CLAUDE.md「架空の見出し」",
                        "src/QuickER.Provider/CLAUDE.type-notation.md「架空の話題」",
                        "src/QuickER.Model/CLAUDE.md「リレーションの列」",
                        "CLAUDE.md「リレーションの列ペア」",
                        "Model/CLAUDE.md",
                        "ViewModels/CLAUDE.md",
                        "CLAUDE.type-notation.md",
                        "src/QuickER.Gone/CLAUDE.md",
                        "src/QuickER.Model/CLAUDE.gone.md"
                    ),
                ]
            ),
            // パスと見出しの間：囲み（バッククォート・c 要素）・空白・括弧・短い括弧書き・「の」・「の」と短い修飾。続けた見出しは全部読む。
            // 拾わない形：行の札の名前（「：」で終わる）・助詞で終わる続き・・で並べた 2 つめ・パスより前の引用
            new SourceRuleProbe(
                "comment-claude-md-headings-gaps",
                "comment-claude-md-headings-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        // `src/QuickER.Model/CLAUDE.md`「無い 1」・src/QuickER.Model/CLAUDE.md 「無い 2」・（src/QuickER.Model/CLAUDE.md）「無い 3」

                        // CLAUDE.md（ルート）「無い 4」・src/QuickER.Model/CLAUDE.md の「無い 5」・CLAUDE.md の不変条件「無い 6」

                        /// <summary><c>src/QuickER.Model/CLAUDE.md</c>「無い 7」・<c>src/QuickER.Model/CLAUDE.md</c> の節「無い 8」</summary>
                        internal static class Probe
                        {
                            // 続けた見出し：src/QuickER.Model/CLAUDE.md「一意制約」「無い 9」・src/QuickER.Model/CLAUDE.md「無い 10」「一意制約」

                            /// <summary>見出しの中の囲みと実体参照：src/QuickER.Model/CLAUDE.md「無い <c>11</c> &lt;T&gt; &amp; 12」</summary>
                            private const int Y = 1;

                            // 見出しでない引用：CLAUDE.md の「ガード：」・CLAUDE.md が「別の引用」・CLAUDE.md の節は「助詞の後の引用」・CLAUDE.md「ワークフロー」・「並べた引用」・「前の引用」は CLAUDE.md
                            private const int X = 1;
                        }
                        """,
                        "src/QuickER.Model/CLAUDE.md「無い 1」",
                        "src/QuickER.Model/CLAUDE.md「無い 2」",
                        "src/QuickER.Model/CLAUDE.md「無い 3」",
                        "CLAUDE.md「無い 4」",
                        "src/QuickER.Model/CLAUDE.md「無い 5」",
                        "CLAUDE.md「無い 6」",
                        "src/QuickER.Model/CLAUDE.md「無い 7」",
                        "src/QuickER.Model/CLAUDE.md「無い 8」",
                        "src/QuickER.Model/CLAUDE.md「無い 9」",
                        "src/QuickER.Model/CLAUDE.md「無い 10」",
                        "src/QuickER.Model/CLAUDE.md「無い `11` <T> & 12」"
                    ),
                ]
            ),
            // 改行とコメントの種類：//・///・ブロックのコメントで、パスと見出しの間・見出しの間・見出しの中の改行をまたいで読む。
            // 見出しの中の改行は、詰めた形（和文の途中）と空白 1 つの形（語の切れ目）のどちらでも実在とみなす。
            // 空の行で切れた // は別の塊なので、続きとして読まない
            new SourceRuleProbe(
                "comment-claude-md-headings-line-breaks",
                "comment-claude-md-headings-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        /// <summary>
                        /// 実在：src/QuickER.Model/CLAUDE.md
                        /// 「リレーションの
                        /// 列ペア」
                        /// 「一意制約」・src/QuickER.CodeGen.CSharp/CLAUDE.md「マルチターゲット ×
                        /// rowversion」
                        /// </summary>
                        /// <remarks>
                        /// 無い：src/QuickER.Model/CLAUDE.md
                        /// 「無い 1」「無い
                        /// 2」
                        /// </remarks>
                        internal static class Probe
                        {
                            // 実在：src/QuickER.Model/CLAUDE.md の
                            // 「リレーションの
                            // 列ペア」
                            private const int A = 1;

                            // 無い：src/QuickER.Model/CLAUDE.md
                            // 「無い 3」
                            private const int B = 1;

                            /* 無い：src/QuickER.Model/CLAUDE.md
                             * 「無い 4」 */
                            private const int C = 1; // 行末：CLAUDE.md「無い 5」

                            // 切れた塊：src/QuickER.Model/CLAUDE.md

                            // 「続きでない引用」
                            private const string D = "コードの中：CLAUDE.md「無い 6」";
                        }
                        """,
                        "src/QuickER.Model/CLAUDE.md「無い 1」",
                        "src/QuickER.Model/CLAUDE.md「無い2」",
                        "src/QuickER.Model/CLAUDE.md「無い 3」",
                        "src/QuickER.Model/CLAUDE.md「無い 4」",
                        "CLAUDE.md「無い 5」"
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中のコメントも拾う
            new SourceRuleProbe(
                "comment-claude-md-headings-inactive-branch",
                "comment-claude-md-headings-src",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                        #if QUICKER_PROBE_NEVER
                            // CLAUDE.md「無い見出し」
                            private const int X = 1;
                        #endif
                        }
                        """,
                        "CLAUDE.md「無い見出し」"
                    ),
                ]
            )
            {
                InactiveBranch = true,
            },
            // 文字列：普通・逐語・raw・補間・+ の連結をまたぐ続きを拾い、補間の穴をまたぐ続き・別の引数・コメントは拾わない
            new SourceRuleProbe(
                "string-claude-md-headings-forms",
                "string-claude-md-headings-tests",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """"
                        internal static class Probe
                        {
                            // コメント：CLAUDE.md「無い 0」
                            private static readonly string[] Texts =
                            [
                                "CLAUDE.md「コーディング規約」・CLAUDE.md「無い 1」",
                                @"CLAUDE.md「無い 2」",
                                """CLAUDE.md「無い 3」""",
                                """
                                CLAUDE.md
                                「無い 4」
                                """,
                                $"{1} CLAUDE.md「無い 5」",
                                "src/QuickER.Model/CLAUDE.md の" + "「無い" + $" 6」",
                                $"CLAUDE.md{1}「穴の後」",
                                "CLAUDE.md",
                                "「別の引数」",
                            ];
                        }
                        """",
                        "CLAUDE.md「無い 1」",
                        "CLAUDE.md「無い 2」",
                        "CLAUDE.md「無い 3」",
                        "CLAUDE.md「無い 4」",
                        "CLAUDE.md「無い 5」",
                        "src/QuickER.Model/CLAUDE.md「無い 6」"
                    ),
                ]
            ),
            // 条件コンパイルの外れる分岐の中の文字列も拾う
            new SourceRuleProbe(
                "string-claude-md-headings-inactive-branch",
                "string-claude-md-headings-tests",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                        #if QUICKER_PROBE_NEVER
                            private const string X = "CLAUDE.md「無い見出し」";
                        #endif
                        }
                        """,
                        "CLAUDE.md「無い見出し」"
                    ),
                ]
            )
            {
                InactiveBranch = true,
            },
            // ワークフロー・スクリプトは本文の全部を読む：行頭の # をまたぐ続き・コードの行の名指し
            new SourceRuleProbe(
                "comment-claude-md-headings-scripts-forms",
                "comment-claude-md-headings-scripts",
                [
                    new ProbeFile(
                        "Probe.ps1",
                        """
                        # 実在：tests/QuickER.Tests/TestSupport/CLAUDE.md の
                        #   「影響の地図」・CLAUDE.md だけ・CLAUDE.source-guards.md だけ
                        # 無い：tests/QuickER.Tests/TestSupport/CLAUDE.md の
                        #   「無い 1」
                        Write-Host "CLAUDE.md「無い 2」"
                        # 見出しの中の折り返し：tests/QuickER.Tests/TestSupport/CLAUDE.md
                        #   「無い
                        #   3」
                        """,
                        "tests/QuickER.Tests/TestSupport/CLAUDE.md「無い 1」",
                        "CLAUDE.md「無い 2」",
                        "tests/QuickER.Tests/TestSupport/CLAUDE.md「無い3」"
                    ),
                ]
            ),
        ];
}
