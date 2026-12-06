using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// 簡易 DSL の総当たりの、条件を外す印（<see cref="QueryParameter.OmitWhen"/>）の網羅の次元表と数え方
/// </summary>
/// <remarks>
/// <para>
/// 照合したクエリの、印のあるパラメータを使う原子ごとに、印 × 引数の形 × 原子の種類 × 値オブジェクトの有無 × クエリの形を数える
/// （<see cref="DslFuzzCoverage"/> が範囲ごとに持つ）。印 × 引数の形 × 原子の種類は 3 因子の組まで網羅する。
/// 網羅しない組の一覧（<see cref="Gaps"/>）は空なので、網羅の単位のクエリ（<c>DslFuzzGenerator.OmissionCoverageQueries</c>）が組を
/// 1 つでも作らなくなるか、範囲のどれかの実装先が照合しなくなると、その範囲の欠けとして赤になる。
/// </para>
/// <para>
/// 主の次元表（<see cref="DslFuzzDimensions.Table"/>）に因子を足さないのは、主の表の 2 因子の組が全部の因子にかかり、印の無いクエリ
/// （ほとんど全部）の数え方と網羅しない組の一覧が変わるため。主の表は印で外れた原子を数えない。
/// </para>
/// </remarks>
public static class DslFuzzOmission
{
    /// <summary>因子：印（null なら外す・null か空文字列なら外す）</summary>
    public const string Flag = "Flag";

    /// <summary>因子：引数の形（null・空文字列・値・空のリスト）</summary>
    public const string Argument = "Argument";

    /// <summary>因子：原子の種類（比較・文字列一致・LIKE・IN・NOT IN）</summary>
    public const string Atom = "Atom";

    /// <summary>因子：値オブジェクトの有無（単位の値オブジェクト）</summary>
    public const string Variant = "Variant";

    /// <summary>因子：クエリの形（印の無い項がある・印のある項だけで残る項がある・全部の項が外れる）</summary>
    public const string Query = "Query";

    /// <summary>原子の種類：比較（<c>=</c>・<c>&lt;&gt;</c>・順序比較）</summary>
    public const string AtomCompare = "compare";

    /// <summary>原子の種類：文字列一致（StartsWith・Contains・EndsWith とその否定）</summary>
    public const string AtomMatch = "match";

    /// <summary>原子の種類：LIKE（とその否定）</summary>
    public const string AtomLike = "like";

    /// <summary>原子の種類：IN</summary>
    public const string AtomIn = "in";

    /// <summary>原子の種類：NOT IN</summary>
    public const string AtomNotIn = "not-in";

    /// <summary>原子の種類の一覧（宣言の順）</summary>
    public static IReadOnlyList<string> AtomKinds { get; } =
    [AtomCompare, AtomMatch, AtomLike, AtomIn, AtomNotIn];

    private const string WhenNull = "when-null";
    private const string WhenNullOrEmpty = "when-null-or-empty";
    private const string ArgumentNull = "null";
    private const string ArgumentEmptyString = "empty-string";
    private const string ArgumentValue = "value";
    private const string ArgumentEmptyList = "empty-list";
    private const string QueryWithFixed = "with-fixed";
    private const string QueryFlaggedOnly = "flagged-only";
    private const string QueryAllDropped = "all-dropped";

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.Dsl,
            [
                new Factor(
                    Flag,
                    [new Level(WhenNull), new Level(WhenNullOrEmpty)],
                    "パラメータの印（引数が null なら項を外す・null か空文字列なら項を外す）"
                ),
                new Factor(
                    Argument,
                    [
                        new Level(ArgumentNull),
                        new Level(ArgumentEmptyString),
                        new Level(ArgumentValue),
                        new Level(ArgumentEmptyList),
                    ],
                    "引数の形（null＝リストの引数そのものの null を含む・空文字列・値＝値の並ぶリストを含む・空のリスト）"
                ),
                new Factor(
                    Atom,
                    AtomKinds.Select(kind => new Level(kind)).ToList(),
                    "印のあるパラメータを使う原子の種類"
                ),
                new Factor(
                    Variant,
                    [new Level("plain"), new Level("vo")],
                    "単位の値オブジェクト（パラメータの型が素の型か値オブジェクトか）"
                ),
                new Factor(
                    Query,
                    [
                        new Level(QueryWithFixed),
                        new Level(QueryFlaggedOnly),
                        new Level(QueryAllDropped),
                    ],
                    "クエリの最も外側の AND の項（印の無い項がある・印のある項だけで残る項がある・全部の項が外れて全行に当たる）"
                ),
            ],
            [new FactorGroup(Flag, Argument, Atom)],
            IsValid
        );

    /// <summary>網羅しない組の一覧（空）</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.Dsl, []);

    /// <summary>原理的に起こり得ない組か（偽を返す規則だけを書く）</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        var flag = assignment.GetValueOrDefault(Flag);
        var argument = assignment.GetValueOrDefault(Argument);
        var atom = assignment.GetValueOrDefault(Atom);
        var query = assignment.GetValueOrDefault(Query);
        var isList = atom is AtomIn or AtomNotIn;

        // 空のリストはリストの引数（IN・NOT IN）だけ、空文字列はスカラーの引数だけが持つ
        if (
            atom is not null
            && (isList ? argument == ArgumentEmptyString : argument == ArgumentEmptyList)
        )
        {
            return false;
        }

        // 「null か空文字列なら外す」はリストに付けられない（生成の規則がエラーで断り、クエリが存在しない）
        if (flag == WhenNullOrEmpty && (isList || argument == ArgumentEmptyList))
        {
            return false;
        }

        // 全部の項が外れるクエリの原子は外れている（引数が null か、「null か空文字列なら外す」の空文字列）
        if (query == QueryAllDropped)
        {
            if (argument is ArgumentValue or ArgumentEmptyList)
            {
                return false;
            }

            if (argument == ArgumentEmptyString && flag == WhenNull)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>照合したクエリの、印のあるパラメータを使う原子を数える</summary>
    /// <param name="counter">数える先</param>
    /// <param name="query">照合したクエリ</param>
    /// <param name="valueObjects">単位の値オブジェクト</param>
    public static void Observe(CoverageCounter counter, DslQuery query, bool valueObjects)
    {
        foreach (var assignment in Assignments(query, valueObjects))
        {
            counter.Observe(assignment);
        }
    }

    /// <summary>クエリの、印のあるパラメータを使う原子ごとの割り当て（構文木と引数を読むだけ）</summary>
    /// <param name="query">クエリ</param>
    /// <param name="valueObjects">単位の値オブジェクト</param>
    public static IEnumerable<IReadOnlyDictionary<string, string>> Assignments(
        DslQuery query,
        bool valueObjects
    )
    {
        var terms = DslFuzz.TopLevelTerms(query.Condition).ToList();
        var flagged = terms.Select(term => FlaggedParameters(term).Any()).ToList();
        var shape =
            flagged.Contains(false) ? QueryWithFixed
            : terms.All(term => FlaggedParameters(term).Any(parameter => parameter.IsOmitted))
                ? QueryAllDropped
            : QueryFlaggedOnly;

        foreach (var atom in query.Atoms)
        {
            if (DslFuzz.ParameterOf(atom) is not { } parameter)
            {
                continue;
            }

            if (parameter.OmitWhen == QueryParameterOmission.Never)
            {
                continue;
            }

            yield return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Flag] =
                    parameter.OmitWhen == QueryParameterOmission.WhenNull
                        ? WhenNull
                        : WhenNullOrEmpty,
                [Argument] = ArgumentOf(parameter),
                [Atom] = KindOf(atom),
                [Variant] = valueObjects ? "vo" : "plain",
                [Query] = shape,
            };
        }
    }

    /// <summary>項の原子が使う、印のあるパラメータ</summary>
    private static IEnumerable<DslParam> FlaggedParameters(DslNode term) =>
        DslFuzz
            .AtomsOf(term)
            .Select(DslFuzz.ParameterOf)
            .OfType<DslParam>()
            .Where(parameter => parameter.OmitWhen != QueryParameterOmission.Never);

    /// <summary>引数の形</summary>
    private static string ArgumentOf(DslParam parameter) =>
        parameter.ArgumentIsNull ? ArgumentNull
        : parameter.IsList
            ? parameter.Values.Count == 0 ? ArgumentEmptyList
                : ArgumentValue
        : parameter.Values[0] is "" ? ArgumentEmptyString
        : ArgumentValue;

    /// <summary>原子の種類</summary>
    private static string KindOf(DslAtom atom) =>
        atom switch
        {
            DslCompare => AtomCompare,
            DslMatch => AtomMatch,
            DslLike => AtomLike,
            DslIn { Negated: true } => AtomNotIn,
            DslIn => AtomIn,
            _ => throw new ArgumentOutOfRangeException(nameof(atom), atom.Kind, null),
        };
}
