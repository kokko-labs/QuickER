using System.IO;
using System.Text.RegularExpressions;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：Integration のテストの流し方（コンテナのコレクションの順の宣言）</summary>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> Integration() =>
        [
            new(
                "integration-container-collections-ordered",
                "Integration のコンテナのコレクション（CollectionDefinition を持ち ICollectionFixture を実装するクラス）は、どれも"
                    + "ContainerCollectionOrderer.Order にちょうど 1 回載り、Order にはコンテナのコレクションだけを載せる（載せ漏れたコレクションは"
                    + "xunit の既定の順へ落ち、長い直列のコレクションが後ろに並ぶと夜間のジョブの終わりが遅れる）",
                ParityCompare.Multiset,
                () =>
                    [
                        .. IntegrationSources()
                            .SelectMany(source =>
                                Regex
                                    .Matches(
                                        source,
                                        @"\[CollectionDefinition\([^\]]*\)\]\s*public sealed class (?<name>\w+)\s*:\s*ICollectionFixture<"
                                    )
                                    .Select(match => match.Groups["name"].Value)
                            )
                            .Order(StringComparer.Ordinal),
                    ],
                () =>
                {
                    var source = File.ReadAllText(
                        Path.Combine(
                            WorkflowGuardTests.Root,
                            "tests",
                            "QuickER.Tests.Integration",
                            "ContainerCollectionOrderer.cs"
                        )
                    );
                    var block = Regex.Match(source, @"\bType\[\] Order =\s*\[(?<body>[^\]]*)\];");

                    return block.Success
                        ?
                        [
                            .. Regex
                                .Matches(block.Groups["body"].Value, @"\btypeof\((?<name>\w+)\)")
                                .Select(match => match.Groups["name"].Value),
                        ]
                        : throw new InvalidOperationException(
                            "ContainerCollectionOrderer.cs に Order の宣言（Type[] Order = [ … ];）が無い"
                        );
                }
            )
            {
                // いまのコンテナのコレクションは 7 つ（SQL Server の 2 つ・SQL Server の簡易 DSL・Oracle・PostgreSQL・MySQL・PostGIS）。
                // 拾い方が外れて正本が減ったら赤にする
                MinimumCanon = 7,
            },
            new(
                "not-generated-references-are-declared",
                "tests/ の C# のコメントと CLAUDE.md 群が「作らない形の宣言 {Id}」で名指す Id は、どれかの作らない形の宣言のファイル（*NotGenerated.cs）の"
                    + "Accepted・Pending の Id にある（宣言の改名・削除や、宣言を書かずに名指しだけを書くと、作らない理由が照合されないまま残る）",
                ParityCompare.CopyWithinCanon,
                DeclaredNotGeneratedIds,
                NamedNotGeneratedIds
            )
            {
                // いまの宣言は 2 つのテストのプロジェクトで 150 を超える。拾い方が外れて正本が減ったら赤にする
                MinimumCanon = 100,
            },
        ];

    /// <summary>
    /// 作らない形の宣言の Id（tests/ の <c>*NotGenerated.cs</c> の <c>Accepted(</c>・<c>Pending(</c> の最初の引数。文字列のリテラルか、
    /// 同じファイルの <c>const string</c> の名前）
    /// </summary>
    private static IReadOnlyList<string> DeclaredNotGeneratedIds()
    {
        var ids = new List<string>();

        foreach (var source in TestSourceFiles("*NotGenerated.cs").Select(File.ReadAllText))
        {
            var constants = Regex
                .Matches(source, @"\bconst string (?<name>\w+)\s*=\s*""(?<value>[^""]+)""")
                .ToDictionary(
                    match => match.Groups["name"].Value,
                    match => match.Groups["value"].Value,
                    StringComparer.Ordinal
                );

            foreach (
                Match match in Regex.Matches(
                    source,
                    @"\.\s*(?:Accepted|Pending)\(\s*(?:""(?<literal>[^""]+)""|(?<name>\w+)\s*,)"
                )
            )
            {
                if (match.Groups["literal"].Success)
                {
                    ids.Add(match.Groups["literal"].Value);
                }
                else if (constants.TryGetValue(match.Groups["name"].Value, out var value))
                {
                    ids.Add(value);
                }
            }
        }

        return ids;
    }

    /// <summary>
    /// 「作らない形の宣言 {Id}(・{Id})*」で名指された Id（tests/ の C# はコメントの行だけ・CLAUDE.md 群は本文の全部。
    /// <c>生成器/Id</c> の形は生成器の名前を落とす）
    /// </summary>
    /// <remarks>
    /// C# の文字列のリテラル（分岐の軸の台帳の入れない理由・その自己検査の架空の Id）は読まない。台帳の名指しは台帳の照合が受け持つ。
    /// </remarks>
    private static IReadOnlyList<string> NamedNotGeneratedIds()
    {
        const string IdPattern = @"(?:[A-Za-z]+/)?[a-z0-9]+(?:-[a-z0-9]+)+";
        var reference = new Regex($@"作らない形の宣言 (?<ids>{IdPattern}(?:・{IdPattern})*)");
        var commentLines = TestSourceFiles("*.cs")
            .SelectMany(File.ReadLines)
            .Where(line => line.TrimStart().StartsWith("//", StringComparison.Ordinal));
        var texts = commentLines.Concat(ClaudeMdReferenceTests.ClaudeMdFiles().Values);

        return
        [
            .. texts.SelectMany(text =>
                reference
                    .Matches(text)
                    .SelectMany(match => match.Groups["ids"].Value.Split('・'))
                    .Select(id => id[(id.IndexOf('/') + 1)..])
            ),
        ];
    }

    /// <summary>2 つのテストのプロジェクト（QuickER.Tests・QuickER.Tests.Integration）の、名前が合うソースのパス（ビルドの出力を除く）</summary>
    private static IEnumerable<string> TestSourceFiles(string pattern) =>
        new[] { "QuickER.Tests", "QuickER.Tests.Integration" }.SelectMany(project =>
            Directory
                .EnumerateFiles(
                    Path.Combine(WorkflowGuardTests.Root, "tests", project),
                    pattern,
                    SearchOption.AllDirectories
                )
                .Where(path => !SourceFiles.IsBuildOutput(path))
        );

    /// <summary>Integration の C# ソース（ビルドの出力を除く）</summary>
    private static IEnumerable<string> IntegrationSources() =>
        Directory
            .EnumerateFiles(
                Path.Combine(WorkflowGuardTests.Root, "tests", "QuickER.Tests.Integration"),
                "*.cs",
                SearchOption.AllDirectories
            )
            .Where(path => !SourceFiles.IsBuildOutput(path))
            .Select(File.ReadAllText);
}
