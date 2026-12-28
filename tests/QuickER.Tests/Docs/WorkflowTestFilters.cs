using System.Text.RegularExpressions;

namespace QuickER.Tests.Docs;

/// <summary>ワークフローが流す <c>dotnet test</c> の読み取りと、絞り込みの式の集まりが全部のテストを 1 回ずつ流すかの判定</summary>
/// <remarks>
/// <para>
/// 1 つのテストのプロジェクトを複数のジョブへ分けるときの式は、<c>FullyQualifiedName~値</c>（肯定）か <c>FullyQualifiedName!~値</c>（否定）の項を
/// <c>&amp;</c> でつないだ形だけを受ける。式の集まりが「同じ値の肯定と否定で 2 つに分け、それぞれをまた同じ形で分ける」木の葉と
/// ちょうど一致すれば、値が何であっても、どのテストも 1 つの式にだけ当たる。名前を並べて確かめる形だと、テストのクラスが増えたときに
/// どの式にも当たらないものが黙って流れなくなる。
/// </para>
/// <para>
/// 読めない書き方（<c>|</c>・括弧・ほかの演算子と名前・<c>--filter-class</c> などのほかの絞り込み・2 つめの <c>--filter</c>）は、
/// 読み飛ばさずに問題として返す。
/// </para>
/// </remarks>
internal static class WorkflowTestFilters
{
    /// <summary>ジョブの中の <c>dotnet test</c> の呼び出し 1 つ</summary>
    /// <param name="Job">ジョブの名前</param>
    /// <param name="RunsOn">ジョブの <c>runs-on</c>（1 語で読めなければ空）</param>
    /// <param name="Target">流す対象（<c>dotnet test</c> の直後の語）</param>
    /// <param name="Filter">絞り込みの式（絞り込みが無ければ空。読めない書き方なら引数の全文）</param>
    public sealed record Call(string Job, string RunsOn, string Target, string Filter);

    /// <summary>式の 1 つの項</summary>
    /// <param name="Negated">否定（<c>!~</c>）か</param>
    /// <param name="Value">完全修飾名に含まれるかを見る文字列</param>
    private sealed record Term(bool Negated, string Value)
    {
        public override string ToString() => (Negated ? "!~" : "~") + Value;
    }

    private static readonly Regex TermForm = new(
        @"^FullyQualifiedName(?<not>!?)~(?<value>[A-Za-z0-9_.]+)$",
        RegexOptions.CultureInvariant
    );

    /// <summary>呼び出し 1 つ（引数は、同じ行の次の呼び出しの手前まで）</summary>
    private static readonly Regex TestCommand = new(
        @"\bdotnet(?:\.exe)? +test\b(?<args>(?:(?!\bdotnet(?:\.exe)? +test\b).)*)",
        RegexOptions.CultureInvariant
    );

    /// <summary>ワークフローの全部のジョブの <c>dotnet test</c> の呼び出し（書いた順。コメントの行は読まない）</summary>
    /// <remarks>
    /// <c>run:</c> と同じ行の呼び出しも、<c>run: |</c> の中の呼び出しも読む。片方だけを読むと、もう片方の書き方で足した手順の
    /// 重なりが見えない。
    /// </remarks>
    /// <param name="workflow">ワークフローの本文</param>
    public static IReadOnlyList<Call> Calls(string workflow) =>
        [
            .. WorkflowGuardTests
                .Jobs(workflow)
                .SelectMany(job =>
                    job.Value.Split('\n')
                        .Select(line => line.TrimEnd('\r'))
                        .Where(line => !line.TrimStart().StartsWith('#'))
                        .SelectMany(line => TestCommand.Matches(line))
                        .Select(match => match.Groups["args"].Value.Trim())
                        .Select(args => new Call(
                            job.Key,
                            Regex
                                .Match(job.Value, @"(?m)^    runs-on: (?<os>\S+)\s*$")
                                .Groups["os"]
                                .Value,
                            args.Split(' ')[0],
                            FilterOf(args)
                        ))
                ),
        ];

    /// <summary>式の集まりが、全部のテストをちょうど 1 回ずつ流す形でないときの理由（その形なら null）</summary>
    /// <remarks>
    /// 値は綴りの全文（大文字小文字も）で比べる。<c>~</c> は大文字小文字を区別しないので、綴りだけが違う対も実際には全体を覆うが、
    /// 対の片方だけを直したことに気づけるように、書き方をそろえさせる。
    /// </remarks>
    /// <param name="filters">同じプロジェクトを同じ OS で流す呼び出しの式（絞り込みの無い呼び出しは空の文字列）</param>
    public static string? FindProblem(IReadOnlyList<string> filters)
    {
        var expressions = new List<IReadOnlyList<Term>>();

        foreach (var filter in filters)
        {
            if (Read(filter) is not { } terms)
            {
                return $"読めない式: {filter}";
            }

            expressions.Add(terms);
        }

        return expressions.Count == 0 ? "流す呼び出しが無い" : FindProblem(expressions, []);
    }

    /// <summary><paramref name="path"/> の項に当たるテストを、残りの式が 1 回ずつ流す形でないときの理由（その形なら null）</summary>
    private static string? FindProblem(
        IReadOnlyList<IReadOnlyList<Term>> expressions,
        IReadOnlyList<Term> path
    )
    {
        var place = path.Count == 0 ? "全体" : string.Join(" & ", path);

        if (expressions.Any(terms => terms.Count == 0))
        {
            if (expressions.Count > 1)
            {
                return $"{place} を重ねて流す";
            }

            // 否定の値を含む肯定の値があると、どのテストにも当たらない（MTP は 0 件を失敗にする）
            return path.Any(yes =>
                !yes.Negated
                && path.Any(no =>
                    no.Negated && yes.Value.Contains(no.Value, StringComparison.OrdinalIgnoreCase)
                )
            )
                ? $"{place} に当たるテストは無い"
                : null;
        }

        var value = expressions[0][0].Value;

        if (expressions.FirstOrDefault(terms => terms[0].Value != value) is { } other)
        {
            return $"{place} を分ける値がそろわない: {value} と {other[0].Value}";
        }

        foreach (var negated in new[] { false, true })
        {
            var term = new Term(negated, value);
            var side = expressions
                .Where(terms => terms[0].Negated == negated)
                .Select(terms => (IReadOnlyList<Term>)[.. terms.Skip(1)])
                .ToList();
            var problem =
                side.Count == 0
                    ? $"{string.Join(" & ", path.Append(term))} を流す式が無い"
                    : FindProblem(side, [.. path, term]);

            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    /// <summary>式の項（絞り込みが無ければ空の並び・読めなければ null）</summary>
    private static IReadOnlyList<Term>? Read(string filter)
    {
        if (filter.Length == 0)
        {
            return [];
        }

        var matches = filter.Split('&').Select(term => TermForm.Match(term)).ToList();

        return matches.All(match => match.Success)
            ?
            [
                .. matches.Select(match => new Term(
                    match.Groups["not"].Length > 0,
                    match.Groups["value"].Value
                )),
            ]
            : null;
    }

    /// <summary><c>dotnet test</c> の引数の絞り込みの式（読めない書き方なら引数の全文）</summary>
    private static string FilterOf(string args)
    {
        // --filter-class などと 2 つめの --filter も数える（読み飛ばすと、絞ったことが見えない）
        if (Regex.Count(args, "--filter") == 0)
        {
            return "";
        }

        var filter = Regex.Match(args, @"--filter ""(?<filter>[^""]+)""(?: |$)");

        return filter.Success && Regex.Count(args, "--filter") == 1
            ? filter.Groups["filter"].Value
            : args;
    }
}
