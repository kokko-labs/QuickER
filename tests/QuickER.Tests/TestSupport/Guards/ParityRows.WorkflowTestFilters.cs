using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：WorkflowTestFilters（ワークフローのテストの絞り込みの判定の自己検査）</summary>
/// <remarks>
/// 本物の ci.yml の照合は <c>WorkflowGuardTests.TestProjects_RunOnceOnWindowsAndIntegrationAlsoOnStrictLinux</c>。ここの行は、その判定
/// （<see cref="WorkflowTestFilters"/>）が、漏れ・重なり・読めない書き方を通さないことを合成の入力で固定する。
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> WorkflowTestFilterRows() =>
        [
            new(
                "ci-test-filters-cover-probe",
                "自己検査の行：絞り込みの式の集まりが、全部のテストを 1 回ずつ流す形（絞り込み無し 1 つ・同じ値の肯定と否定の対・その入れ子）"
                    + "だけを通し、欠け・重なり・値の違い・当たるテストの無い式・読めない書き方を理由つきで名指しする",
                ParityCompare.Sequence,
                () =>
                    [
                        .. WorkflowTestFilterProbes.Filters.Select(probe =>
                            $"{probe.Name}: {probe.Expected}"
                        ),
                    ],
                () =>
                    [
                        .. WorkflowTestFilterProbes.Filters.Select(probe =>
                            $"{probe.Name}: {WorkflowTestFilters.FindProblem(probe.Filters) ?? "1 回ずつ"}"
                        ),
                    ]
            )
            {
                MinimumCanon = 20,
            },
            new(
                "ci-test-filters-calls-probe",
                "自己検査の行：ワークフローの dotnet test の呼び出しを、書く場所（run の行・複数行の run）とジョブに依らず全部読み、"
                    + "コメントは読まず、読めない絞り込みは引数の全文で返す",
                ParityCompare.Sequence,
                () => WorkflowTestFilterProbes.ExpectedCalls,
                () =>
                    [
                        .. WorkflowTestFilters
                            .Calls(WorkflowTestFilterProbes.Workflow)
                            .Select(call =>
                                $"{call.Job} / {call.RunsOn} / {call.Target} / {call.Filter}"
                            ),
                    ]
            ),
        ];
}

/// <summary>絞り込みの判定の自己検査の入力</summary>
internal static class WorkflowTestFilterProbes
{
    /// <summary>式の集まり（名前・式・期待＝「1 回ずつ」か、名指しする理由）</summary>
    public static IReadOnlyList<(string Name, string[] Filters, string Expected)> Filters { get; } =
    [
        ("絞り込み無し 1 つ", [""], "1 回ずつ"),
        ("対", [Yes("A"), No("A")], "1 回ずつ"),
        ("対（否定が先）", [No("A.b_1"), Yes("A.b_1")], "1 回ずつ"),
        (
            "否定の側の入れ子",
            [Yes("A"), No("A") + "&" + Yes("B"), No("A") + "&" + No("B")],
            "1 回ずつ"
        ),
        (
            "肯定の側の入れ子",
            [Yes("A") + "&" + No("B"), No("A"), Yes("A") + "&" + Yes("B")],
            "1 回ずつ"
        ),
        (
            "両側の入れ子（側ごとに違う値）",
            [
                Yes("A") + "&" + Yes("B"),
                Yes("A") + "&" + No("B"),
                No("A") + "&" + Yes("C"),
                No("A") + "&" + No("C"),
            ],
            "1 回ずつ"
        ),
        ("呼び出しが無い", [], "流す呼び出しが無い"),
        ("肯定だけ", [Yes("A")], "!~A を流す式が無い"),
        ("否定だけ", [No("A")], "~A を流す式が無い"),
        ("値の違う対", [Yes("A"), No("B")], "全体 を分ける値がそろわない: A と B"),
        // ~ は大文字小文字を区別しないので実際には全体を覆う。対の片方だけを直したことに気づけるように、綴りをそろえさせる
        (
            "大文字小文字だけが違う対",
            [Yes("Parity"), No("parity")],
            "全体 を分ける値がそろわない: Parity と parity"
        ),
        ("否定を肯定に取り違えた対", [Yes("A"), Yes("A")], "~A を重ねて流す"),
        ("同じ葉が 2 つ", [Yes("A"), No("A"), No("A")], "!~A を重ねて流す"),
        ("絞り込み無しとの混在", ["", Yes("A"), No("A")], "全体 を重ねて流す"),
        (
            "入れ子の側の全体と、その一部との重なり",
            [Yes("A"), No("A"), No("A") + "&" + Yes("B")],
            "!~A を重ねて流す"
        ),
        ("絞り込み無しが 2 つ", ["", ""], "全体 を重ねて流す"),
        (
            "入れ子の値の違い",
            [Yes("A"), No("A") + "&" + Yes("B"), No("A") + "&" + No("C")],
            "!~A を分ける値がそろわない: B と C"
        ),
        (
            "入れ子の内側の取り違え",
            [Yes("A"), No("A") + "&" + Yes("B"), No("A") + "&" + Yes("B")],
            "!~A & ~B を重ねて流す"
        ),
        (
            "入れ子の外側の取り違え",
            [Yes("A"), No("A") + "&" + Yes("B"), Yes("A") + "&" + No("B")],
            "~A を重ねて流す"
        ),
        ("入れ子の葉の欠け", [Yes("A"), No("A") + "&" + No("B")], "!~A & ~B を流す式が無い"),
        (
            "入れ子の外側の欠け",
            [No("A") + "&" + Yes("B"), No("A") + "&" + No("B")],
            "~A を流す式が無い"
        ),
        (
            "項の順の違い",
            [Yes("A"), No("A") + "&" + Yes("B"), No("B") + "&" + No("A")],
            "全体 を分ける値がそろわない: A と B"
        ),
        (
            "当たるテストの無い式",
            [Yes("A"), No("A") + "&" + Yes("B.a"), No("A") + "&" + No("B.a")],
            "!~A & ~B.a に当たるテストは無い"
        ),
        ("または", [Yes("A") + "|" + Yes("B"), No("A")], $"読めない式: {Yes("A")}|{Yes("B")}"),
        ("括弧", [$"({Yes("A")})", No("A")], $"読めない式: ({Yes("A")})"),
        (
            "完全一致の演算子",
            ["FullyQualifiedName=A", "FullyQualifiedName!=A"],
            "読めない式: FullyQualifiedName=A"
        ),
        ("ほかの名前", ["RequiresDocker~A", "RequiresDocker!~A"], "読めない式: RequiresDocker~A"),
        ("空の項", [Yes("A") + "&", No("A")], $"読めない式: {Yes("A")}&"),
    ];

    /// <summary>呼び出しの読み取りの入力</summary>
    public const string Workflow = """
        jobs:
          one:
            runs-on: windows-latest
            steps:
              - name: テスト
                # dotnet test comment.csproj
                run: dotnet test a.csproj --no-build --filter "FullyQualifiedName~A&FullyQualifiedName!~B" --output detailed
              - name: 複数行
                run: |
                  dotnet build a.csproj
                  dotnet test b.csproj --no-build
                  dotnet.exe test
                  dotnet  test c.csproj && dotnet test d.csproj --filter "FullyQualifiedName~A"
          two:
            runs-on: ${{ matrix.os }}
            steps:
              - run: dotnet test a.csproj --filter-class A
              - run: dotnet test a.csproj --filter "FullyQualifiedName~A" --filter-not-class B
              - run: dotnet test a.csproj --filter FullyQualifiedName~A
              - run: dotnet test a.csproj --filter ""
              - run: dotnet test a.csproj --filter="FullyQualifiedName~A"
              - run: dotnet test a.csproj --filter "FullyQualifiedName~A"B
        """;

    /// <summary><see cref="Workflow"/> から読めるはずの呼び出し（ジョブ / OS / 対象 / 式）</summary>
    public static IReadOnlyList<string> ExpectedCalls { get; } =
    [
        "one / windows-latest / a.csproj / FullyQualifiedName~A&FullyQualifiedName!~B",
        "one / windows-latest / b.csproj / ",
        "one / windows-latest /  / ",
        "one / windows-latest / c.csproj / ",
        "one / windows-latest / d.csproj / FullyQualifiedName~A",
        "two /  / a.csproj / a.csproj --filter-class A",
        "two /  / a.csproj / a.csproj --filter \"FullyQualifiedName~A\" --filter-not-class B",
        "two /  / a.csproj / a.csproj --filter FullyQualifiedName~A",
        "two /  / a.csproj / a.csproj --filter \"\"",
        "two /  / a.csproj / a.csproj --filter=\"FullyQualifiedName~A\"",
        "two /  / a.csproj / a.csproj --filter \"FullyQualifiedName~A\"B",
    ];

    private static string Yes(string value) => $"FullyQualifiedName~{value}";

    private static string No(string value) => $"FullyQualifiedName!~{value}";
}
