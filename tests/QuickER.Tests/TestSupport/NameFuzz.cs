using QuickER.Tests.TestSupport.Engines;
using Xunit.Sdk;

namespace QuickER.Tests.TestSupport;

/// <summary>名前の総当たりで流す名前の種類（どの要素の名前か）</summary>
public enum NameKind
{
    /// <summary>テーブル名</summary>
    Table,

    /// <summary>同じテーブルの中の列名</summary>
    Column,

    /// <summary>制約名（主キー・一意制約・外部キーで 1 つの名前空間）</summary>
    Constraint,

    /// <summary>同じテーブルの中の名前付きクエリの名前</summary>
    Query,

    /// <summary>同じクエリの中のパラメータ名</summary>
    Parameter,

    /// <summary>同じ射影の中のフィールド名</summary>
    ProjectionField,
}

/// <summary>名前の組がどう違うか（既知の失敗の一覧のキーに使う分類）</summary>
public enum NameDifference
{
    /// <summary>まったく同じ文字列</summary>
    Identical,

    /// <summary>前後の空白だけが違う</summary>
    Whitespace,

    /// <summary>大文字小文字だけが違う（小文字化でも大文字化でも同じになる）</summary>
    Case,

    /// <summary>前後の空白と大文字小文字が違う</summary>
    WhitespaceAndCase,

    /// <summary>
    /// 大文字化（OrdinalIgnoreCase）では同じだが小文字化（ToLowerInvariant）では違う（例: 点の無い i と I）
    /// </summary>
    CaseUpperFoldOnly,

    /// <summary>
    /// 小文字化（ToLowerInvariant）では同じだが大文字化（OrdinalIgnoreCase）では違う（例: ケルビン記号と K）
    /// </summary>
    CaseLowerFoldOnly,

    /// <summary>別の名前</summary>
    Distinct,
}

/// <summary>総当たりで流す名前の組</summary>
/// <param name="First">先に入れる名前</param>
/// <param name="Second">後から入れる名前</param>
public sealed record NamePair(string First, string Second)
{
    /// <summary>組の違いの分類</summary>
    public NameDifference Difference => NameIdentityRule.Classify(First, Second);

    /// <summary>失敗の報告に出す形（空白・非 ASCII を見えるように）</summary>
    public override string ToString() =>
        $"[{NameFuzz.Describe(First)}] / [{NameFuzz.Describe(Second)}] ({Difference})";
}

/// <summary>
/// 名前の同一性の規則（総当たりの期待値の正本・テストの中の 1 つの関数）
/// </summary>
/// <remarks>
/// <para>
/// 図に保存する名前（テーブル名・列名・制約名・クエリ名・パラメータ名・射影のフィールド名）はどれも
/// 「前後の空白を除いて <see cref="StringComparison.OrdinalIgnoreCase"/> で一致すれば同じ名前」。
/// </para>
/// <para>
/// 保存する形は「前後の空白を除いた形」（綴りの大文字小文字は書き換えない）。入口ごとの表明は
/// <see cref="StoredForm"/> と比べる。
/// </para>
/// </remarks>
public static class NameIdentityRule
{
    /// <summary>2 つの名前を同じ名前として扱うべきか</summary>
    /// <param name="kind">名前の種類（いまはどの種類も同じ規則）</param>
    /// <param name="first">先の名前</param>
    /// <param name="second">後の名前</param>
    public static bool AreSame(NameKind kind, string first, string second) =>
        string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>名前を図へ保存したときの形（前後の空白を除く・綴りはそのまま）</summary>
    public static string StoredForm(string name) => name.Trim();

    /// <summary>名前の組の違いを分類する</summary>
    public static NameDifference Classify(string first, string second)
    {
        if (first == second)
        {
            return NameDifference.Identical;
        }

        var trimmedFirst = first.Trim();
        var trimmedSecond = second.Trim();
        var whitespace = trimmedFirst != first || trimmedSecond != second;

        if (trimmedFirst == trimmedSecond)
        {
            return NameDifference.Whitespace;
        }

        var upperFold = string.Equals(
            trimmedFirst,
            trimmedSecond,
            StringComparison.OrdinalIgnoreCase
        );
        var lowerFold = trimmedFirst.ToLowerInvariant() == trimmedSecond.ToLowerInvariant();

        if (upperFold && lowerFold)
        {
            return whitespace ? NameDifference.WhitespaceAndCase : NameDifference.Case;
        }

        if (upperFold)
        {
            return NameDifference.CaseUpperFoldOnly;
        }

        return lowerFold ? NameDifference.CaseLowerFoldOnly : NameDifference.Distinct;
    }
}

/// <summary>
/// 名前の総当たりの生成器。前後の空白・大文字小文字だけの違い・ドット・引用符・サロゲート対・SQL と C# の予約語・
/// 生成コードが使う型名・数字始まり・日本語を含む名前を、シードから決定的に作る
/// </summary>
/// <remarks>
/// ソースに制御文字・行区切りを書かない規約（SourceRuleTests の規則 <c>source-invisible-characters-src</c> / <c>-tests</c>）のため、非 ASCII は
/// すべてエスケープ表記で書く。シードの数は環境変数 <c>QUICKER_FUZZ_SEEDS</c> で増やせる（既定 2）。
/// </remarks>
public static class NameFuzz
{
    /// <summary>基底の名前（それぞれ別の名前）</summary>
    public static readonly IReadOnlyList<string> BaseNames =
    [
        "Orders",
        "order",
        "Group",
        "select",
        "Query",
        "Task",
        "class",
        "1st",
        "a.b",
        "q\"x",
        "q'x",
        "q]x",
        "q`x",
        "\u8868\uD83D\uDE00",
        "\u00C4pfel",
        "\u6CE8\u6587\u660E\u7D30",
        "\u0131d",
        "\u212Aey",
    ];

    /// <summary>
    /// どのシードでも必ず流す組（大文字化と小文字化で答えが割れる組・別の基底の名前どうし）
    /// </summary>
    public static readonly IReadOnlyList<NamePair> FixedPairs =
    [
        new("\u0131d", "ID"),
        new("\u0131d", "Id"),
        new("\u212Aey", "key"),
        new("\u212Aey", "KEY"),
        new("Orders", "order"),
        new("\u00C4pfel", "\u00E4PFEL"),
        new("Orders", " orders\u3000"),
        new("Orders", "Orders"),
        new("\u3000Orders", "\u3000Orders"),
        new("\u00C4pfel ", "\u00E4PFEL"),
    ];

    /// <summary>
    /// 網羅の組（どの入口でも種の前に必ず流す組・単独の種では流さない。<see cref="Pairs"/> の外＝種の指紋の要約に出ない）と、
    /// 組が持つはずの違いと形
    /// </summary>
    /// <remarks>
    /// 大文字化（OrdinalIgnoreCase）では同じで小文字化（ToLowerInvariant）では違う組を作る文字は、基底の名前に無い。
    /// ギリシャ文字の σ（U+03C3）と語末の ς（U+03C2）はどちらも Σ に大文字化され、小文字化では別の文字のまま
    /// （Unicode の全スカラー値でこの性質を持つ組は 44 組＝2026-11-02 に実測。µ と μ・ϐ と β なども同じ）。
    /// 入口が 1 つだけでも受け付けずに組を飛ばしたら、<see cref="NameFuzzRunner.Run"/> が入口と組を名指しして赤にする。
    /// </remarks>
    public static readonly IReadOnlyList<(
        NamePair Pair,
        NameDifference Difference,
        string Shape
    )> CoveragePairs =
    [
        (
            new("Orders\u03C3", "ORDERS\u03C2"),
            NameDifference.CaseUpperFoldOnly,
            NameFuzzDimensions.Plain
        ),
        (
            new(" Orders\u03C3", "orders\u03C2"),
            NameDifference.CaseUpperFoldOnly,
            NameFuzzDimensions.WithWhitespace
        ),
    ];

    /// <summary>既定のシードの数</summary>
    public const int DefaultSeedCount = 2;

    /// <summary>夜間の既定のシードの数</summary>
    public const int NightlySeedCount = 80;

    /// <summary>
    /// シードの数を変える環境変数（名前の入口・名前の DDL の往復・簡易 DSL の総当たりで共有する。夜間の数はエンジンごとに違う）
    /// </summary>
    public const string SeedCountVariable = "QUICKER_FUZZ_SEEDS";

    /// <summary>総当たりで回すシードの決め方（<c>QUICKER_FUZZ_SEEDS</c> で数を変えられる・1 から・名前の入口と C# 生成のコンパイル）</summary>
    public static SeedSettings SeedSettings { get; } =
        new(SeedCountVariable, DefaultSeedCount, NightlySeedCount);

    /// <summary>総当たりで回すシード（<see cref="SeedSettings"/> から決める）</summary>
    public static IReadOnlyList<int> Seeds => SeedSource.Resolve(SeedSettings).Seeds;

    /// <summary>基底の名前の変形（空白・大文字小文字）</summary>
    public static IReadOnlyList<string> Variants(string baseName) =>
        [
            baseName,
            " " + baseName,
            baseName + " ",
            "\u3000" + baseName,
            baseName + "\u00A0",
            baseName.ToUpperInvariant(),
            baseName.ToLowerInvariant(),
            SwapFirstLetterCase(baseName),
        ];

    /// <summary>シードから名前の組を作る（固定の組＋同じ基底の変形どうし＋別の基底どうし）</summary>
    /// <param name="seed">シード</param>
    /// <param name="count">ランダムに作る組の数</param>
    public static IReadOnlyList<NamePair> Pairs(int seed, int count)
    {
        var random = new Random(seed);
        var pairs = new List<NamePair>(FixedPairs);

        for (var i = 0; i < count; i++)
        {
            var first = Variants(Pick(random, BaseNames));
            var sameBase = random.Next(4) != 0;
            var second = sameBase ? first : Variants(Pick(random, BaseNames));
            pairs.Add(new NamePair(Pick(random, first), Pick(random, second)));
        }

        return pairs;
    }

    /// <summary>シードから名前を作る（基底の名前のどれかの変形）</summary>
    public static string Name(Random random) => Pick(random, Variants(Pick(random, BaseNames)));

    /// <summary>失敗の報告に出す形（空白と非 ASCII を \uXXXX で見せる）</summary>
    public static string Describe(string name) =>
        string.Concat(name.Select(c => c is >= '!' and <= '~' ? c.ToString() : $"\\u{(int)c:X4}"));

    private static T Pick<T>(Random random, IReadOnlyList<T> items) =>
        items[random.Next(items.Count)];

    private static string SwapFirstLetterCase(string name)
    {
        var index = name.ToList().FindIndex(char.IsLetter);

        if (index < 0)
        {
            return name;
        }

        var c = name[index];
        var swapped = char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c);

        return name[..index] + swapped + name[(index + 1)..];
    }
}

/// <summary>名前の組を 1 つの入口へ流した結果</summary>
/// <param name="SecondAccepted">後から入れた名前を別の要素として受け付けたか</param>
/// <param name="Violations">受け付けた後に破れていた性質（例 <c>lookup-wrong-target</c>）</param>
/// <param name="Detail">失敗の報告に添える入口の応答</param>
public sealed record PairOutcome(
    bool SecondAccepted,
    IReadOnlyList<string> Violations,
    string Detail
)
{
    /// <summary>性質の破れなしの結果</summary>
    public static PairOutcome Of(bool secondAccepted, string detail) =>
        new(secondAccepted, [], detail);
}

/// <summary>
/// 名前の組を入口へ流し、<see cref="NameIdentityRule"/> の答えと照合して失敗を <see cref="FuzzFailureLog"/> へ記録する
/// </summary>
public static class NameFuzzRunner
{
    /// <summary>ランダムに作る組の数（シードごと）</summary>
    public const int RandomPairsPerSeed = 20;

    /// <summary>
    /// 取り込んだ名前を、書いた名前と照合する（並びは比べない）。書いた名前を空白を除いた形で全部取り込んだら受け付けた、
    /// 取り込んだ名前が空白を除いた形でなければ保存形の破れ（stored-form-differs）とする
    /// </summary>
    /// <param name="imported">取り込んだ名前</param>
    /// <param name="written">書いた名前</param>
    /// <param name="detail">報告に添える文</param>
    public static (bool Accepted, PairOutcome Outcome) JudgeImported(
        IReadOnlyList<string> imported,
        IReadOnlyList<string> written,
        string detail
    )
    {
        var accepted = imported
            .Select(NameIdentityRule.StoredForm)
            .Order(StringComparer.Ordinal)
            .SequenceEqual(
                written.Select(NameIdentityRule.StoredForm).Order(StringComparer.Ordinal)
            );
        IReadOnlyList<string> violations = imported.Any(name =>
            name != NameIdentityRule.StoredForm(name)
        )
            ? ["stored-form-differs"]
            : [];

        return (accepted, new PairOutcome(accepted, violations, detail));
    }

    /// <summary>入口を総当たりで流す</summary>
    /// <param name="ledger">失敗の記録先</param>
    /// <param name="entrance">入口の名前（既知の失敗の一覧のキー）</param>
    /// <param name="kind">名前の種類（期待値の規則を選ぶ）</param>
    /// <param name="acceptsAlone">
    /// その名前を 1 つだけ入れたときに受け付けるか（受け付けない名前＝その入口の名前の規則で弾かれる名前は、
    /// 重複の判定とは別の理由なので組ごと流さない）
    /// </param>
    /// <param name="run">組を流して結果を返す</param>
    /// <param name="derivedName">
    /// その入口が名前から作る C# の識別子（クラス名・メソッド名・プロパティ名）。規則が「別の名前」と言う組でも、
    /// 作る識別子が大文字小文字を無視して同じなら生成コードが衝突するので、断るのが答え（同じ名前の組と同じに、後から入れた名前を断ることを表明する）。null は識別子を作らない入口。
    /// 列の入口は <c>QueryDefinitionRules.ToMethodName</c> を渡す（列のプロパティ名と同じ変換に <c>Async</c> を付けるだけなので、
    /// 2 つの列のプロパティ名が重なるのは、これが重なるとき）。期待も製品の変換で組むので、変換そのものの誤りはここでは赤にならない。
    /// 変換の値は <c>CSharpNameConverterTests</c>、作った識別子がコンパイルできることは <c>NameFuzzCompilationTests</c> が見る
    /// </param>
    public static void Run(
        FuzzFailureLog ledger,
        string entrance,
        NameKind kind,
        Func<string, bool> acceptsAlone,
        Func<NamePair, PairOutcome> run,
        Func<string, string?>? derivedName = null
    )
    {
        var alone = new Dictionary<string, bool>(StringComparer.Ordinal);

        bool Accepts(string name)
        {
            if (!alone.TryGetValue(name, out var accepted))
            {
                accepted = acceptsAlone(name);
                alone[name] = accepted;
            }

            return accepted;
        }

        var plan = SeedSource.Resolve(NameFuzz.SeedSettings);
        plan.WriteWarnings();
        var coverage = new CoverageCounter(
            NameFuzzDimensions.Table,
            NameFuzzDimensions.FixedLevelsFor(kind)
        );

        // 網羅の組（NameFuzz.CoveragePairs）を種の前に流す（種を 1 つだけ流すときは流さない）。組が宣言した違い・形と
        // 分類が食い違う・入口が受け付けずに飛ばした組は、入口と組を名指しして赤にする
        var coverageProblems = new List<string>();
        var sources = new List<(string Label, NamePair Pair)>();

        if (!plan.IsSingle)
        {
            foreach (var (pair, declaredDifference, declaredShape) in NameFuzz.CoveragePairs)
            {
                if (
                    pair.Difference != declaredDifference
                    || NameFuzzDimensions.ShapeOf(pair) != declaredShape
                )
                {
                    coverageProblems.Add(
                        $"coverage pair {pair} is {pair.Difference} / {NameFuzzDimensions.ShapeOf(pair)}, declared {declaredDifference} / {declaredShape}"
                    );
                }

                if (!Accepts(pair.First) || !Accepts(pair.Second))
                {
                    coverageProblems.Add(
                        $"coverage pair {pair} was skipped at {entrance}: the entrance does not accept one of the names alone"
                    );
                }

                sources.Add(("coverage", pair));
            }
        }

        sources.AddRange(
            plan.Seeds.SelectMany(seed =>
                NameFuzz.Pairs(seed, RandomPairsPerSeed).Select(pair => ($"seed {seed}", pair))
            )
        );

        foreach (var (label, pair) in sources)
        {
            if (!Accepts(pair.First) || !Accepts(pair.Second))
            {
                continue;
            }

            // 名前から C# の識別子を作る入口では、規則が「別の名前」と言う組でも、作る識別子が大文字小文字を無視して同じなら、
            // 断るのが答え（CLAUDE.md の SchemaNames の項の (3)＝大小だけ違う 2 つの名前が同じ識別子になる衝突は生成時エラーで
            // 名指しする）
            var same =
                NameIdentityRule.AreSame(kind, pair.First, pair.Second)
                || (
                    derivedName is not null
                    && derivedName(pair.First) is { } firstDerived
                    && string.Equals(
                        firstDerived,
                        derivedName(pair.Second),
                        StringComparison.OrdinalIgnoreCase
                    )
                );

            // 実際に流す組だけを数える（組の記録を読むだけで乱数を引かない）
            NameFuzzDimensions.Observe(coverage, kind, pair);
            var outcome = run(pair);
            var difference = pair.Difference.ToString();
            var example = $"{label}: {pair} \u2192 {outcome.Detail}";

            if (same && outcome.SecondAccepted)
            {
                ledger.Record(new(entrance, "duplicate-accepted", difference), example);
            }

            if (!same && !outcome.SecondAccepted)
            {
                ledger.Record(new(entrance, "distinct-rejected", difference), example);
            }

            // 受け付けた後の性質（後の名前で引けるか・保存形）は、組の違いでなく名前が前後に空白を持つかで分ける
            var shape = NameFuzzDimensions.ShapeOf(pair);

            foreach (var violation in outcome.Violations)
            {
                ledger.Record(new(entrance, violation, shape), example);
            }
        }

        if (coverageProblems.Count > 0)
        {
            ledger.DeferCoverageCheck(() =>
                throw new XunitException(string.Join(Environment.NewLine, coverageProblems))
            );
        }

        // 網羅の宣言の誤りはここで赤にし、網羅しない組の照合は既知の失敗の照合の後へ回す
        // （入口を続けて流すテストで、網羅の赤が後の入口の結果と失敗の照合を隠さない）
        var coverageReport = coverage.Report();
        coverageReport.WriteSummary();
        coverageReport.WriteGapUsage(NameFuzzDimensions.Gaps, entrance);
        ledger.DeferCoverageCheck(() =>
            coverageReport.AssertGaps(NameFuzzDimensions.Gaps, entrance, plan)
        );
    }
}

/// <summary>総当たりで観測した失敗のキー</summary>
/// <param name="Entrance">入口（例 <c>mcp:add_entity</c>）</param>
/// <param name="Property">破れた性質（例 <c>duplicate-accepted</c>）</param>
/// <param name="Difference">名前の組の違い（1 つの名前の性質なら null）</param>
public sealed record FuzzFailureKey(string Entrance, string Property, string? Difference)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Entrance} | {Property} | {Difference ?? "-"}";

    /// <summary>このキーの既知の失敗の項目を作る（範囲＝キーの表記・<see cref="KnownMatch.KeyOnly"/>）</summary>
    /// <param name="finding">対応する指摘（summary の番号・記録の番号）</param>
    /// <param name="fixedIn">空にする区切り</param>
    public KnownEntry Known(string finding, string fixedIn) =>
        new(finding, KnownKind.Pending, fixedIn, null, ToString(), KnownMatch.KeyOnly);
}

/// <summary>
/// 総当たりの失敗をキーごとに集め、既知の失敗の一覧（<see cref="KnownFailureSet"/>）と照合する
/// </summary>
/// <remarks>
/// 照合の規則（一覧に無い失敗も、一覧に載っているのに観測されなかった失敗も赤）は <see cref="KnownFailureSet"/> が持つ。
/// この記録は、キーの表記を範囲にした失敗（詳細＝最初の 3 つの例）を渡すだけ。照合は入口ごとに行う
/// （入口の接頭辞で始まる範囲だけを受け持つ）ので、1 つのテストが受け持つ入口の分だけを判定できる。
/// </remarks>
/// <param name="known">既知の失敗の一覧（項目は <see cref="FuzzFailureKey.Known"/> で作る）</param>
public sealed class FuzzFailureLog(KnownFailureSet known)
{
    /// <summary>キーごとに残す例の数（同じキーの失敗が別の原因でないかを見分けられるだけ残す）</summary>
    private const int MaxExamplesPerKey = 3;

    private readonly Dictionary<FuzzFailureKey, List<string>> _observed = [];

    private readonly List<Action> _deferredCoverageChecks = [];

    /// <summary>
    /// 網羅しない組の照合を、<see cref="AssertMatchesKnown"/> の既知の失敗の照合の後へ回す
    /// （網羅の赤が失敗の照合を隠さない）
    /// </summary>
    /// <param name="check">網羅しない組の照合（<see cref="CoverageReport.AssertGaps"/>）</param>
    public void DeferCoverageCheck(Action check)
    {
        ArgumentNullException.ThrowIfNull(check);
        _deferredCoverageChecks.Add(check);
    }

    /// <summary>失敗を記録する（同じキーは最初の 3 つの例を残す）</summary>
    /// <param name="key">失敗のキー</param>
    /// <param name="example">再現の例（シード・名前・結果）</param>
    public void Record(FuzzFailureKey key, string example)
    {
        if (!_observed.TryGetValue(key, out var examples))
        {
            examples = [];
            _observed[key] = examples;
        }

        if (examples.Count < MaxExamplesPerKey)
        {
            examples.Add(example);
        }
    }

    /// <summary>
    /// ほかの記録の観測を、その記録が記録した順でこの記録へ流し込む（並べて流した単位ごとの記録を、計画の順で 1 つにまとめる）
    /// </summary>
    /// <remarks>
    /// 単位ごとの記録を計画の順で流し込むと、キーごとの例（最初の 3 つ）とキーの並びは、同じ単位を 1 つずつ順に流して
    /// この記録へ直接記録したときと同じになる。流し込む側の網羅しない組の照合（<see cref="DeferCoverageCheck"/>）は運ばない。
    /// </remarks>
    /// <param name="other">流し込む記録</param>
    public void Absorb(FuzzFailureLog other)
    {
        ArgumentNullException.ThrowIfNull(other);

        foreach (var (key, examples) in other._observed)
        {
            foreach (var example in examples)
            {
                Record(key, example);
            }
        }
    }

    /// <summary>入口の接頭辞に属する観測と一覧を厳密に照合する</summary>
    /// <param name="entrancePrefixes">このテストが受け持つ入口の接頭辞</param>
    public void AssertMatchesKnown(params string[] entrancePrefixes)
    {
        // 範囲（キーの表記）は入口から始まるので、入口の接頭辞はそのまま範囲の接頭辞になる
        bool Owned(string scope) =>
            entrancePrefixes.Any(prefix => scope.StartsWith(prefix, StringComparison.Ordinal));

        var failures = _observed
            .Where(pair => Owned(pair.Key.ToString()))
            .Select(pair => new EngineFailure(
                pair.Key.ToString(),
                pair.Key.Property,
                string.Join("\n", pair.Value.Select(example => $"例: {example}")),
                Source: pair.Key
            ));

        known.Classify(failures, Owned).AssertClean($"{known.EngineId} の総当たり");

        // 回しておいた網羅しない組の照合（入口ごと）。表明の失敗はすべて並べ、宣言の誤りはそのまま投げる
        var coverageProblems = new List<string>();

        foreach (var check in _deferredCoverageChecks)
        {
            try
            {
                check();
            }
            catch (XunitException ex)
            {
                coverageProblems.Add(ex.Message);
            }
        }

        if (coverageProblems.Count > 0)
        {
            throw new XunitException(
                string.Join(Environment.NewLine + Environment.NewLine, coverageProblems)
            );
        }
    }
}
