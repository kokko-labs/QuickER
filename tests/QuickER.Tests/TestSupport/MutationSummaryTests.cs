using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>変異テストの結果の要約（<see cref="MutationSummaries"/>）の決まった形の行と、夜間のジョブが呼ぶ入口</summary>
/// <remarks>
/// 行は小さな架空の mutation-report.json・ログ・ソースから要約を作り、単位への写し・状態ごとの数・Safe Mode・Dubious・
/// 前回からの増減を表明する。入口（<see cref="WriteSummary_FromEnvironment"/>）は環境変数があるときだけ本物の結果を要約する
/// （mutation.yml の要約の手順が呼ぶ。普段の実行では何もしない）。
/// </remarks>
public sealed class MutationSummaryTests
{
    /// <summary>要約に渡す結果の場所（Stryker の -O のフォルダ。reports/mutation-report.json・logs/*.txt・logs/test-servers/*.log を読む）</summary>
    internal const string ReportDirectoryVariable = "QUICKER_MUTATION_REPORT_DIR";

    /// <summary>範囲の名前（stryker の設定のファイル名から拡張子を除いたもの）</summary>
    internal const string TargetVariable = "QUICKER_MUTATION_TARGET";

    /// <summary>要約を書くフォルダ（前回の要約 summary.json があれば増減に使い、今回の summary.json・summary.md で置き換える）</summary>
    internal const string SummaryDirectoryVariable = "QUICKER_MUTATION_SUMMARY_DIR";

    private const string Root = "C:/repo";
    private const string Model = "src/QuickER.Model";
    private const string CodeGen = "src/QuickER.CodeGen.CSharp";
    private const string Queries = "src/QuickER.CodeGen.CSharp/Queries";

    private static readonly ImpactMap Map = new([Model, CodeGen, Queries], [], []);

    /// <summary>行の入力：結果の JSON・ログ・ソース（相対パス → 本文）・前回の要約の JSON・期待（要約と Markdown を受ける）</summary>
    internal sealed record Case(
        string Report,
        string Log,
        IReadOnlyDictionary<string, string> Sources,
        string? Previous,
        Action<MutationSummary, string> Expect
    )
    {
        /// <summary>設定の mutate の範囲（既定は全部）</summary>
        public Func<string, bool> Scope { get; init; } = _ => true;

        /// <summary>起動スクリプトが書いた run-environment.json の本文（既定は無し）</summary>
        public string? RunEnvironment { get; init; }

        /// <summary>テストサーバーのログ（logs/test-servers の型の初期化の失敗を含む行。既定は空）</summary>
        public string TestServerLog { get; init; } = "";
    }

    private static readonly IReadOnlyDictionary<string, string> NoSources = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal);

    /// <summary>決まった形の行</summary>
    internal static ScenarioTable<Case> Rows { get; } =
        new(
            "MutationSummary",
            [
                new(
                    "mutation-summary-counts-by-unit",
                    null,
                    "状態ごとの数を単位ごとに数え、スコアは (Killed＋Timeout) ÷ (Killed＋Timeout＋Survived＋NoCoverage)（CompileError・Ignored は母数の外）",
                    new(
                        Report(
                            (
                                $"{Root}/{Model}/ConstraintNames.cs",
                                [
                                    M("Killed"),
                                    M("Killed"),
                                    M("Timeout"),
                                    M("Survived"),
                                    M("NoCoverage"),
                                    M("CompileError"),
                                    M("Ignored"),
                                ]
                            ),
                            ($"{Root}/{CodeGen}/GeneratedLiteralText.cs", [M("Survived")])
                        ),
                        "",
                        NoSources,
                        null,
                        (summary, _) =>
                        {
                            summary
                                .Units.Should()
                                .Equal(
                                    new MutationUnitCounts(CodeGen, 1, 0, 1, 0, 0, 0, 0, 0),
                                    new MutationUnitCounts(Model, 7, 2, 1, 1, 1, 1, 1, 0)
                                );
                            summary.Units[1].Score.Should().Be(60.0);
                            summary.Total.Detectable.Should().Be(6);
                        }
                    )
                ),
                new(
                    "mutation-summary-deepest-unit",
                    null,
                    "ファイルは地図のいちばん深い単位へ写す（Queries のファイルはプロジェクトでなく Queries の単位）",
                    new(
                        Report(($"{Root}/{Queries}/QueryConditionTypeChecker.cs", [M("Killed")])),
                        "",
                        NoSources,
                        null,
                        (summary, _) =>
                            summary.Units.Select(unit => unit.Unit).Should().Equal(Queries)
                    )
                ),
                new(
                    "mutation-summary-runner-checkout-path",
                    null,
                    "リポジトリの根の外の絶対パス（CI のランナーのチェックアウト）は最後の /src/ から後ろで写し、src の外は単位に入らないファイルとして名指しする",
                    new(
                        Report(
                            (@"D:\a\QuickER\QuickER\src\QuickER.Model\Entity.cs", [M("Killed")]),
                            ($"{Root}/tests/QuickER.Tests/Probe.cs", [M("Survived")])
                        ),
                        "",
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary.Units.Select(unit => unit.Unit).Should().Equal(Model);
                            summary.UnmappedFiles.Should().Equal("tests/QuickER.Tests/Probe.cs");
                            markdown
                                .Should()
                                .Contain(
                                    "どの単位にも入らないファイル：tests/QuickER.Tests/Probe.cs"
                                );
                        }
                    )
                ),
                new(
                    "mutation-summary-safe-mode-methods",
                    null,
                    "Safe Mode はログの組（コンパイルできなかったファイル → 外したメソッド）から読み、外れた数はそのメソッドの中の CompileError だけを数える（同じ組は 1 つにする）",
                    new(
                        Report(
                            (
                                $"{Root}/{Model}/ConstraintNames.cs",
                                [
                                    M("CompileError", line: 4, column: 13),
                                    M("CompileError", line: 5, column: 17),
                                    M("CompileError", line: 9, column: 13),
                                    M("Killed", line: 4, column: 13),
                                ]
                            )
                        ),
                        string.Join(
                            "\n",
                            $"[11:48:26 WRN] An unidentified mutation in {Root}/{Model}/ConstraintNames.cs resulted in a compile error (at 734:59) with id: CS0165",
                            "[11:48:26 INF] Safe Mode! Stryker will remove all mutations in ResolveCore and mark them as 'compile error'.",
                            $"[11:48:27 WRN] An unidentified mutation in {Root}/{Model}/ConstraintNames.cs resulted in a compile error (at 734:59) with id: CS0165",
                            "[11:48:27 INF] Safe Mode! Stryker will remove all mutations in ResolveCore and mark them as 'compile error'."
                        ),
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            [$"{Model}/ConstraintNames.cs"] = string.Join(
                                "\n",
                                "class C",
                                "{",
                                "    void ResolveCore()",
                                "    {",
                                "        var a = 1;",
                                "    }",
                                "    void Other()",
                                "    {",
                                "        var b = 2;",
                                "    }",
                                "}"
                            ),
                        },
                        null,
                        (summary, markdown) =>
                        {
                            summary
                                .SafeMode.Should()
                                .Equal(
                                    new SafeModeRemoval(
                                        $"{Model}/ConstraintNames.cs",
                                        "ResolveCore",
                                        2
                                    )
                                );
                            markdown
                                .Should()
                                .Contain("Safe Mode で外れたメソッド 1 個（変異 2 件）")
                                .And.Contain(
                                    $"| `{Model}/ConstraintNames.cs` の `ResolveCore` | 2 |"
                                );
                        }
                    )
                ),
                new(
                    "mutation-summary-out-of-scope-files",
                    null,
                    "設定の mutate の範囲の外のファイル（どの変異も mutate の除外の Ignored か、範囲で印を付ける前の CompileError）は、単位にも Safe Mode にも出さない（Stryker 5 は全部の変異をコンパイルしてから範囲で印を付ける）",
                    new(
                        Report(
                            (
                                $"{Root}/{CodeGen}/CSharpCodeGenerationService.cs",
                                [
                                    M("CompileError", line: 3, column: 9),
                                    M("Ignored", reason: "Removed by mutate filter"),
                                ]
                            ),
                            (
                                $"{Root}/{Queries}/QueryConditionTypeChecker.cs",
                                [
                                    M("Killed"),
                                    M("Ignored", reason: "Removed by block already covered filter"),
                                ]
                            )
                        ),
                        string.Join(
                            "\n",
                            $"[11:48:26 WRN] An unidentified mutation in {Root}/{CodeGen}/CSharpCodeGenerationService.cs resulted in a compile error (at 9:9) with id: CS0165",
                            "[11:48:26 INF] Safe Mode! Stryker will remove all mutations in Bind and mark them as 'compile error'."
                        ),
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            [$"{CodeGen}/CSharpCodeGenerationService.cs"] =
                                "class S\n{\n    void Bind()\n    {\n    }\n}",
                        },
                        null,
                        (summary, markdown) =>
                        {
                            summary
                                .Units.Should()
                                .Equal(new MutationUnitCounts(Queries, 2, 1, 0, 0, 0, 0, 1, 0));
                            summary.SafeMode.Should().BeEmpty();
                            summary.UnmappedFiles.Should().BeEmpty();
                            markdown.Should().NotContain("CSharpCodeGenerationService");
                        }
                    )
                    {
                        Scope = StrykerMutateScope.FromConfig(
                            CodeGen,
                            ["**/Queries/QueryConditionTypeChecker.cs"]
                        ),
                    }
                ),
                new(
                    "mutation-summary-scope-excludes-files",
                    null,
                    "範囲は設定の mutate のファイル単位の指定で決める（**/*.cs から ! のファイルを除く形の除外したファイルは、変異が流れていても数えない）",
                    new(
                        Report(
                            ($"{Root}/{Model}/Column.cs", [M("Killed")]),
                            ($"{Root}/{Model}/Entity.cs", [M("Survived")])
                        ),
                        "",
                        NoSources,
                        null,
                        (summary, _) =>
                            summary
                                .Units.Should()
                                .Equal(new MutationUnitCounts(Model, 1, 1, 0, 0, 0, 0, 0, 0))
                    )
                    {
                        Scope = StrykerMutateScope.FromConfig(Model, ["**/*.cs", "!**/Entity.cs"]),
                    }
                ),
                new(
                    "mutation-summary-dubious-tests",
                    null,
                    "Dubious のテストはログの ID を重ねずに数え、単位ごとにはそのテストが通る流した変異（Killed・Survived・Timeout）を数える",
                    new(
                        Report(
                            (
                                $"{Root}/{Model}/Column.cs",
                                [
                                    M(
                                        "Killed",
                                        coveredBy: ["aaaaaaaaaaaaaaaa", "cccccccccccccccc"]
                                    ),
                                    M("Survived", coveredBy: ["bbbbbbbbbbbbbbbb"]),
                                    M("Survived", coveredBy: ["cccccccccccccccc"]),
                                    M("NoCoverage", coveredBy: ["aaaaaaaaaaaaaaaa"]),
                                ]
                            )
                        ),
                        string.Join(
                            "\n",
                            "[21:16:53 WRN] MtpRunner-1: Timed out waiting for coverage relay ack for test aaaaaaaaaaaaaaaa; marking as Dubious",
                            "[21:16:54 WRN] MtpRunner-2: Timed out waiting for coverage relay ack for test aaaaaaaaaaaaaaaa; marking as Dubious",
                            "[21:15:15 WRN] MtpRunner-1: Test run timed out while capturing per-test coverage for bbbbbbbbbbbbbbbb; marking as Dubious"
                        ),
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary.DubiousTests.Should().Be(2);
                            summary.Units.Single().Dubious.Should().Be(2);
                            markdown
                                .Should()
                                .Contain("Dubious のテスト 2 件（それが通る流した変異 2 件。");
                        }
                    )
                ),
                new(
                    "mutation-summary-delta-from-previous",
                    null,
                    "前回の要約があれば、単位ごとの数とスコアに前回からの増減を添え、前回に無い単位は「新」と書く",
                    new(
                        Report(
                            (
                                $"{Root}/{Model}/Column.cs",
                                [M("Killed"), M("Killed"), M("Survived")]
                            ),
                            ($"{Root}/{Queries}/QueryConditionParser.cs", [M("Killed")])
                        ),
                        "",
                        NoSources,
                        MutationSummaries.ToJson(
                            new MutationSummary(
                                "model",
                                [new MutationUnitCounts(Model, 3, 1, 2, 0, 0, 0, 0, 0)],
                                [],
                                0,
                                []
                            )
                        ),
                        (_, markdown) =>
                            markdown
                                .Should()
                                .Contain(
                                    $"| `{Model}` | 3 | 2（+1） | 1（-1） | 0 | 0 | 0 | 66.7% |"
                                )
                                .And.Contain($"| `{Queries}` | 1（新） | 1（新） |")
                                .And.Contain("前回から +41.7 pt")
                    )
                ),
                new(
                    "mutation-summary-no-previous",
                    null,
                    "前回の要約が無い（初回・キャッシュが消えた）か読めなければ、増減を書かず「前回なし」と書く",
                    new(
                        Report(($"{Root}/{Model}/Column.cs", [M("Killed")])),
                        "",
                        NoSources,
                        "{ not json",
                        (_, markdown) =>
                            markdown
                                .Should()
                                .Contain("・前回なし")
                                .And.Contain($"| `{Model}` | 1 | 1 | 0 | 0 | 0 | 0 | 100.0% |")
                    )
                ),
                new(
                    "mutation-summary-static-mutants",
                    null,
                    "範囲の中の流した変異のうち static のもの（CompileError・Ignored と範囲の外は数えない）と、そのうちの Timeout を数えて書く",
                    new(
                        Report(
                            (
                                $"{Root}/{Model}/Column.cs",
                                [
                                    M("Timeout", isStatic: true),
                                    M("Killed", isStatic: true),
                                    M("Survived", isStatic: true),
                                    M("CompileError", isStatic: true),
                                    M("Ignored", isStatic: true),
                                    M("Timeout"),
                                ]
                            ),
                            ($"{Root}/{Model}/Entity.cs", [M("Timeout", isStatic: true)])
                        ),
                        "",
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary.StaticMutants.Should().Be(3);
                            summary.StaticTimeouts.Should().Be(1);
                            markdown.Should().Contain("- static の変異 3 件（うち Timeout 1 件。");
                        }
                    )
                    {
                        Scope = StrykerMutateScope.FromConfig(Model, ["**/Column.cs"]),
                    }
                ),
                new(
                    "mutation-summary-coverage-capture-timeouts",
                    null,
                    "カバレッジの取得で時間切れになったテストを結果の JSON の名前に引いて重ねずに書き（名前が無ければ ID）、続いて受け渡しを待ちきれなかったテストを重ねずに数える",
                    new(
                        ReportWithTests(
                            [("aaaaaaaaaaaaaaaa", "QuickER.Tests.Probe.Slow")],
                            ($"{Root}/{Model}/Column.cs", [M("Killed")])
                        ),
                        string.Join(
                            "\n",
                            "[08:17:22 WRN] \"MtpRunner-1\": Test run timed out while capturing per-test coverage for \"aaaaaaaaaaaaaaaa\"; marking as Dubious",
                            "[08:17:23 WRN] \"MtpRunner-2\": Test run timed out while capturing per-test coverage for \"dddddddddddddddd\"; marking as Dubious",
                            "[08:17:24 WRN] \"MtpRunner-2\": Test run timed out while capturing per-test coverage for \"dddddddddddddddd\"; marking as Dubious",
                            "[08:18:15 WRN] \"MtpRunner-1\": Timed out waiting for coverage relay ack for test \"bbbbbbbbbbbbbbbb\"; marking as Dubious",
                            "[08:18:27 WRN] \"MtpRunner-1\": Timed out waiting for coverage relay ack for test \"cccccccccccccccc\"; marking as Dubious",
                            "[08:18:28 WRN] \"MtpRunner-3\": Timed out waiting for coverage relay ack for test \"cccccccccccccccc\"; marking as Dubious"
                        ),
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary
                                .CoverageCaptureTimeouts.Should()
                                .Equal("QuickER.Tests.Probe.Slow", "dddddddddddddddd");
                            summary.RelayAckTimeouts.Should().Be(2);
                            markdown
                                .Should()
                                .Contain(
                                    "- カバレッジの取得の時間切れ 2 件（続いて受け渡しを待ちきれなかったテスト 2 件）：QuickER.Tests.Probe.Slow・dddddddddddddddd"
                                );
                        }
                    )
                ),
                new(
                    "mutation-summary-run-environment",
                    null,
                    "起動スクリプトが書いた実行の環境（ソリューション・立てた変数・外した変数）を書き、Docker を飛ばす変数と種の数の変数と流すテストを名前空間で絞る変数には意味を添える",
                    new(
                        Report(($"{Root}/{Model}/Column.cs", [M("Killed")])),
                        "",
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary
                                .RunEnvironment.Should()
                                .BeEquivalentTo(
                                    new MutationRunEnvironment(
                                        "stryker/QuickER.TestsWithIntegration.slnx",
                                        [
                                            "QUICKER_SKIP_DOCKER=1",
                                            "QUICKER_SYNC_FUZZ_SEEDS=100",
                                            "commandLineOptions__filter-namespace__0=QuickER.Tests.Provider*",
                                            "commandLineOptions__filter-namespace__1=QuickER.Tests.Integration.Dialects.SyncPlanFuzz",
                                        ],
                                        ["QUICKER_REQUIRE_DOCKER"]
                                    ),
                                    options => options.WithStrictOrdering()
                                );
                            markdown
                                .Should()
                                .Contain(
                                    "- 実行の環境：ソリューション `stryker/QuickER.TestsWithIntegration.slnx`・立てた変数 `QUICKER_SKIP_DOCKER=1`・`QUICKER_SYNC_FUZZ_SEEDS=100`・"
                                        + "`commandLineOptions__filter-namespace__0=QuickER.Tests.Provider*`・"
                                        + "`commandLineOptions__filter-namespace__1=QuickER.Tests.Integration.Dialects.SyncPlanFuzz`・外した変数 `QUICKER_REQUIRE_DOCKER`"
                                )
                                .And.Contain(
                                    "Docker の要るテスト（目印 RequiresDocker=true）は流さない"
                                )
                                .And.Contain("種の数を明示した")
                                .And.Contain(
                                    "  - 流すテストを名前空間 `QuickER.Tests.Provider*`・`QuickER.Tests.Integration.Dialects.SyncPlanFuzz` に絞った"
                                )
                                .And.NotContain("流すテストからクラス")
                                .And.NotContain("呼び直した");
                        }
                    )
                    {
                        RunEnvironment = """
                        {
                          "target": "provider-sync-selection",
                          "solution": "stryker/QuickER.TestsWithIntegration.slnx",
                          "set": {
                            "QUICKER_SKIP_DOCKER": "1",
                            "QUICKER_SYNC_FUZZ_SEEDS": "100",
                            "commandLineOptions__filter-namespace__0": "QuickER.Tests.Provider*",
                            "commandLineOptions__filter-namespace__1": "QuickER.Tests.Integration.Dialects.SyncPlanFuzz"
                          },
                          "removed": [ "QUICKER_REQUIRE_DOCKER" ]
                        }
                        """,
                    }
                ),
                new(
                    "mutation-summary-run-environment-excluded-test-classes",
                    null,
                    "起動スクリプトが名前空間で絞ったテストからクラスを除く変数を立てていれば、名前空間の絞り込みと同じ書き方で除いたクラスを添える",
                    new(
                        Report(($"{Root}/{Model}/Column.cs", [M("Killed")])),
                        "",
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary
                                .RunEnvironment.Should()
                                .BeEquivalentTo(
                                    new MutationRunEnvironment(
                                        "stryker/QuickER.TestsOnly.slnx",
                                        [
                                            "commandLineOptions__filter-namespace__0=QuickER.Tests.Model",
                                            "commandLineOptions__filter-namespace__1=QuickER.Tests.Provider",
                                            "commandLineOptions__filter-not-class__0=QuickER.Tests.Provider.DialectTypeTableTests",
                                        ],
                                        ["commandLineOptions__filter-not-class__1"]
                                    ),
                                    options => options.WithStrictOrdering()
                                );
                            markdown
                                .Should()
                                .Contain(
                                    "  - 流すテストを名前空間 `QuickER.Tests.Model`・`QuickER.Tests.Provider` に絞った"
                                )
                                .And.Contain(
                                    "  - 流すテストからクラス `QuickER.Tests.Provider.DialectTypeTableTests` を除いた（除いたテストは発見されず、初回のテスト・カバレッジの取得・変異の検査のどれにも入らない）\n"
                                )
                                .And.NotContain("Docker の要るテスト")
                                .And.NotContain("種の数を明示した");
                        }
                    )
                    {
                        RunEnvironment = """
                        {
                          "target": "model-constraint-names",
                          "solution": "stryker/QuickER.TestsOnly.slnx",
                          "set": {
                            "commandLineOptions__filter-namespace__0": "QuickER.Tests.Model",
                            "commandLineOptions__filter-namespace__1": "QuickER.Tests.Provider",
                            "commandLineOptions__filter-not-class__0": "QuickER.Tests.Provider.DialectTypeTableTests"
                          },
                          "removed": [ "commandLineOptions__filter-not-class__1" ]
                        }
                        """,
                    }
                ),
                new(
                    "mutation-summary-test-server-start-retry",
                    null,
                    "起動スクリプトが、テストのサーバーを起動できずに止まった Stryker を呼び直した回数を実行の環境に書いていれば、要約に 1 行を添える",
                    new(
                        Report(($"{Root}/{Model}/Column.cs", [M("Killed")])),
                        "",
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary
                                .RunEnvironment.Should()
                                .BeEquivalentTo(
                                    new MutationRunEnvironment(
                                        "stryker/QuickER.TestsOnly.slnx",
                                        [],
                                        [],
                                        1
                                    )
                                );
                            markdown
                                .Should()
                                .Contain(
                                    "- 実行の環境：ソリューション `stryker/QuickER.TestsOnly.slnx`\n  - Stryker がテストのサーバーを起動できずに止まったので、1 回呼び直した"
                                );
                        }
                    )
                    {
                        RunEnvironment = """
                        {
                          "target": "model-constraint-names",
                          "solution": "stryker/QuickER.TestsOnly.slnx",
                          "set": {},
                          "removed": [],
                          "testServerStartRetries": 1
                        }
                        """,
                    }
                ),
                new(
                    "mutation-summary-no-run-environment",
                    null,
                    "実行の環境の記録が無いか読めなければ「記録なし」と書き、変数を立てない範囲は意味の注を添えない",
                    new(
                        Report(($"{Root}/{Model}/Column.cs", [M("Killed")])),
                        "",
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary.RunEnvironment.Should().BeNull();
                            markdown
                                .Should()
                                .Contain("- 実行の環境：記録なし")
                                .And.Contain(
                                    "- カバレッジの取得の時間切れ 0 件（続いて受け渡しを待ちきれなかったテスト 0 件）\n"
                                )
                                .And.Contain("- テストの型の初期化の失敗 0 種類（0 が正常。")
                                .And.NotContain("static の変異")
                                .And.NotContain("種の数を明示した");
                        }
                    )
                    {
                        RunEnvironment = "{ not json",
                    }
                ),
                new(
                    "mutation-summary-test-type-initializer-failures",
                    null,
                    "テストサーバーのログのテストの型の初期化の失敗を、型ごとの回数にして型の序数の順に書く（JSON の中の \\u0027 の引用符と素の引用符の両方を読み、テストでない型は数えない）",
                    new(
                        Report(($"{Root}/{Model}/ConstraintNames.cs", [M("Killed")])),
                        "",
                        NoSources,
                        null,
                        (summary, markdown) =>
                        {
                            summary
                                .TestTypeInitializerFailures.Should()
                                .Equal(
                                    "QuickER.Tests.Provider.DialectDdlRows（1 回）",
                                    "QuickER.Tests.TestSupport.EngineRegistry（2 回）"
                                );
                            markdown
                                .Should()
                                .Contain(
                                    "- テストの型の初期化の失敗 2 種類（0 が正常。テストの表の静的な初期化が変異の下で投げ、同じテストサーバーの後の変異を偽の Killed にする）"
                                        + "：QuickER.Tests.Provider.DialectDdlRows（1 回）・QuickER.Tests.TestSupport.EngineRegistry（2 回）\n"
                                );
                        }
                    )
                    {
                        TestServerLog = string.Join(
                            "\n",
                            """{"error.message":"The type initializer for \u0027QuickER.Tests.TestSupport.EngineRegistry\u0027 threw an exception."}""",
                            """{"error.message":"The type initializer for \u0027QuickER.Tests.TestSupport.EngineRegistry\u0027 threw an exception."}""",
                            "System.TypeInitializationException: The type initializer for 'QuickER.Tests.Provider.DialectDdlRows' threw an exception.",
                            """{"error.message":"The type initializer for \u0027QuickER.Model.SchemaNames\u0027 threw an exception."}"""
                        ),
                    }
                ),
            ]
        );

    /// <summary>行の Id</summary>
    public static TheoryData<string> RowIds => Rows.Ids();

    [Theory(DisplayName = "変異テストの要約：決まった形の行")]
    [MemberData(nameof(RowIds))]
    public void Row_Holds(string id)
    {
        var input = Rows[id].Input;
        var summary = MutationSummaries.Summarize(
            "model",
            input.Report,
            input.Log,
            Root,
            Map.UnitOf,
            path => input.Sources.TryGetValue(path, out var source) ? source : null,
            input.Scope,
            input.RunEnvironment,
            input.TestServerLog
        );
        var markdown = MutationSummaries.Render(
            summary,
            MutationSummaries.FromJson(input.Previous)
        );

        input.Expect(summary, markdown);
        MutationSummaries
            .FromJson(MutationSummaries.ToJson(summary))
            .Should()
            .BeEquivalentTo(summary, "要約の JSON は次の実行の「前回」としてそのまま読み戻せる");
    }

    /// <summary>
    /// 夜間のジョブの入口：環境変数で受けた Stryker の結果を地図の単位ごとに要約し、summary.md・summary.json を書いて Step Summary に足す
    /// </summary>
    /// <remarks>
    /// 環境変数が無ければ何もしない（普段の実行）。結果のフォルダがあるのに JSON が無いときは赤にする（要約の手順は Stryker が
    /// 成功したときだけ走る）。単位は地図と同じ宣言から作った <see cref="ImpactMap.UnitOf"/> で決める。
    /// </remarks>
    [Fact(DisplayName = "変異テストの要約：夜間のジョブの入口（環境変数が無ければ何もしない）")]
    public void WriteSummary_FromEnvironment()
    {
        var reportDirectory = Environment.GetEnvironmentVariable(ReportDirectoryVariable);

        if (string.IsNullOrWhiteSpace(reportDirectory))
        {
            return;
        }

        var target = Environment.GetEnvironmentVariable(TargetVariable);
        var summaryDirectory = Environment.GetEnvironmentVariable(SummaryDirectoryVariable);

        target.Should().NotBeNullOrWhiteSpace($"{TargetVariable} が要る");
        summaryDirectory.Should().NotBeNullOrWhiteSpace($"{SummaryDirectoryVariable} が要る");

        var reportPath = Path.Combine(reportDirectory, "reports", "mutation-report.json");

        File.Exists(reportPath).Should().BeTrue($"Stryker の結果 {reportPath} がある");

        var logDirectory = Path.Combine(reportDirectory, "logs");
        var log = Directory.Exists(logDirectory)
            ? string.Join(
                "\n",
                Directory
                    .EnumerateFiles(logDirectory, "*.txt")
                    .Order(StringComparer.Ordinal)
                    .Select(File.ReadAllText)
            )
            : "";
        // テストサーバーの RPC のログは 1 本数十 MB になるので、型の初期化の失敗を含む行だけを読む
        var testServerLogDirectory = Path.Combine(logDirectory, "test-servers");
        var testServerLog = Directory.Exists(testServerLogDirectory)
            ? string.Join(
                "\n",
                Directory
                    .EnumerateFiles(testServerLogDirectory, "*.log")
                    .Order(StringComparer.Ordinal)
                    .SelectMany(File.ReadLines)
                    .Where(line => line.Contains("type initializer for", StringComparison.Ordinal))
            )
            : "";
        var runEnvironmentPath = Path.Combine(reportDirectory, "run-environment.json");
        var root = WorkflowGuardRoot();
        var map = ImpactMapSources.Build(root);
        var summary = MutationSummaries.Summarize(
            target!,
            File.ReadAllText(reportPath),
            log,
            root,
            map.UnitOf,
            path =>
            {
                var full = Path.Combine(root, path);
                return File.Exists(full) ? File.ReadAllText(full) : null;
            },
            StrykerMutateScope.FromConfigFile(Path.Combine(root, "stryker", target + ".json")),
            File.Exists(runEnvironmentPath) ? File.ReadAllText(runEnvironmentPath) : null,
            testServerLog
        );

        Directory.CreateDirectory(summaryDirectory!);

        var previousPath = Path.Combine(summaryDirectory!, "summary.json");
        var previous = File.Exists(previousPath)
            ? MutationSummaries.FromJson(File.ReadAllText(previousPath))
            : null;
        var markdown = MutationSummaries.Render(summary, previous);

        global::QuickER.Platform.AtomicFile.WriteAllText(
            previousPath,
            MutationSummaries.ToJson(summary)
        );
        global::QuickER.Platform.AtomicFile.WriteAllText(
            Path.Combine(summaryDirectory!, "summary.md"),
            markdown
        );

        var stepSummary = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");

        if (!string.IsNullOrWhiteSpace(stepSummary))
        {
            File.AppendAllText(stepSummary, markdown + "\n");
        }
    }

    private static string WorkflowGuardRoot() => Docs.WorkflowGuardTests.Root;

    /// <summary>架空の結果の JSON（ファイルごとの変異）</summary>
    private static string Report(params (string File, MutantSpec[] Mutants)[] files) =>
        ReportWithTests([], files);

    /// <summary>架空の結果の JSON（テストの ID と名前・ファイルごとの変異）</summary>
    private static string ReportWithTests(
        (string Id, string Name)[] tests,
        params (string File, MutantSpec[] Mutants)[] files
    ) =>
        JsonSerializer.Serialize(
            new
            {
                schemaVersion = "2",
                testFiles = new Dictionary<string, object>
                {
                    [$"{Root}/tests/QuickER.Tests/Probe.cs"] = new
                    {
                        tests = tests.Select(test => new { id = test.Id, name = test.Name }),
                    },
                },
                files = files.ToDictionary(
                    file => file.File,
                    file => new
                    {
                        language = "cs",
                        mutants = file.Mutants.Select(
                            (mutant, index) =>
                                new
                                {
                                    id = index.ToString(
                                        System.Globalization.CultureInfo.InvariantCulture
                                    ),
                                    mutatorName = "Probe",
                                    status = mutant.Status,
                                    location = new
                                    {
                                        start = new { line = mutant.Line, column = mutant.Column },
                                        end = new
                                        {
                                            line = mutant.Line,
                                            column = mutant.Column + 1,
                                        },
                                    },
                                    coveredBy = mutant.CoveredBy,
                                    statusReason = mutant.Reason,
                                    @static = mutant.Static,
                                }
                        ),
                    }
                ),
            }
        );

    /// <summary>架空の変異</summary>
    private sealed record MutantSpec(
        string Status,
        int Line,
        int Column,
        string[] CoveredBy,
        string? Reason,
        bool Static
    );

    private static MutantSpec M(
        string status,
        int line = 1,
        int column = 1,
        string[]? coveredBy = null,
        string? reason = null,
        bool isStatic = false
    ) => new(status, line, column, coveredBy ?? [], reason, isStatic);
}
