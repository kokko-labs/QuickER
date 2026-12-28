using System.Text.Json.Nodes;
using QuickER.Mcp;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// ツールの入口（MCP の ER 図操作・内蔵チャット・MCP のコード生成・モック生成の会話・モックプロジェクトの提出）へ、形の崩れた引数を総当たりで流す骨格
/// </summary>
/// <remarks>
/// <para>
/// 流れは入口に依らず同じ：ツールごとに引数の全体をオブジェクトでない値にしたケース（<see cref="ToolArgumentFuzz.RootCases"/>）を流し、
/// 成功する引数（ベースライン）を実行し、成功したものから
/// <see cref="ToolArgumentFuzz.Generate"/> が崩したケースを作り、<see cref="KnownCaseLedger"/> を通して 1 件ずつ
/// 3 つの表明を確かめる。(1) 生の例外にならない、(2) 断るべきケース（<see cref="ToolArgumentFuzz.Case.MustFail"/>）は
/// 失敗で返り、入口の形の検査の文（崩しの定義から組んだ問題の文）で断られる、(3) 失敗したら何も変えない。最後に台帳の古い項目・網羅の計数・最低件数を照合する。
/// </para>
/// <para>
/// 入口ごとに違うのは <see cref="Entrance"/> の抽象メンバー（ツールとベースライン・実行のしかた・生の例外の見分け方・
/// 副作用の確かめ方・ケースごとの準備）と、配列の要素の崩れを断らずに飛ばす入口の確かめ方（<see cref="Entrance.SkipCheck"/>）だけ。
/// </para>
/// </remarks>
internal static class ToolArgumentShapeFuzzRunner
{
    /// <summary>総当たりするツール 1 つ（崩す元の入力スキーマと、成功する引数の並びと、手書きの必須の引数）</summary>
    /// <param name="Name">ツール名</param>
    /// <param name="InputSchema">入力スキーマ（<see cref="ToolArgumentFuzz.SchemaOf"/> へ渡す）</param>
    /// <param name="Baselines">成功する引数（ラベルと引数）。ケース ID の接頭辞は <c>{ツール名}#{ラベル}</c></param>
    /// <param name="Required">
    /// 必須の引数（手書き。配列の要素の中の必須は <c>{引数}[].{名前}</c>）。崩す元の必須と入口の形の検査はどちらもスキーマを読むので、
    /// スキーマから必須を外す退行は両方が同じだけ緩んで赤にならない。スキーマの必須（<see cref="ToolArgumentFuzz.RequiredPaths"/>）と
    /// 集合で照合して名指しする
    /// </param>
    internal sealed record Tool(
        string Name,
        object InputSchema,
        IReadOnlyList<(string Label, JsonObject Args)> Baselines,
        IReadOnlyCollection<string> Required
    );

    /// <summary>ケース 1 件の実行の結果</summary>
    /// <param name="Result">ツールの結果の文</param>
    /// <param name="Success">成功したか</param>
    /// <param name="FindSideEffect">
    /// 失敗したときだけ呼ぶ。何かを変えていればその説明（例「失敗したのに図が変わった」）、変えていなければ null
    /// </param>
    internal sealed record CaseOutcome(string Result, bool Success, Func<string?> FindSideEffect);

    /// <summary>入口ごとに違う部分</summary>
    internal abstract class Entrance
    {
        /// <summary>網羅の計数と網羅しない組の一覧の範囲（<see cref="ToolArgumentFuzzDimensions"/> の Scope）</summary>
        public abstract string Scope { get; }

        /// <summary>既知の失敗の台帳</summary>
        public abstract KnownCaseLedger Ledger { get; }

        /// <summary>組み立てたケースの数の下限（黙った空振りを止める。この数以上を求める）</summary>
        public abstract int MinimumCases { get; }

        /// <summary>総当たりするツール（この並びの順に流す）</summary>
        public abstract IReadOnlyList<Tool> Tools();

        /// <summary>ベースラインを実行する（必要な準備を含む）</summary>
        public abstract (string Result, bool Success) RunBaseline(string toolName, JsonObject args);

        /// <summary>崩したケースの前の準備（台帳の外で行う。既定は何もしない）</summary>
        public virtual void PrepareCase() { }

        /// <summary>崩したケース 1 件を実行する（台帳の中で呼ぶ）</summary>
        /// <remarks>引数はふつうオブジェクトで、引数の全体を崩したケース（<see cref="ToolArgumentFuzz.RootCases"/>）だけオブジェクトでない値か null。</remarks>
        public abstract CaseOutcome RunCase(string toolName, JsonNode? args);

        /// <summary>結果の文が、入口が例外を受け止めた（＝生の例外）ときのものか</summary>
        public abstract bool IsRawException(string result);

        /// <summary>入口の形の検査が問題を見つけて断ったときの結果の文（文の組み立ては製品の関数を使ってよい）</summary>
        /// <remarks>
        /// 断るべきケースは、ツールの処理が別の理由（必須の引数が無い・辞書の値が文字列でないなど）で失敗しても合格にしない。
        /// 入口が形の検査で断ったことを、崩しの定義から組んだ問題（<see cref="ToolArgumentFuzz.Case.Expected"/>）の文との一致で
        /// 確かめる（形の検査が見落とせばツールへ届き、文が違う）。
        /// </remarks>
        /// <param name="problem">形の検査が返すはずの問題</param>
        public abstract string ShapeRefusal(ToolArgumentProblem problem);

        /// <summary>
        /// 配列の要素の崩れを、断らずに名指しして飛ばす入口の確かめ方（結果の文から問題の説明か null を返す。断る入口・ケースは null）
        /// </summary>
        /// <remarks>
        /// 返すと、そのケースの表明が「形の検査で断る」から「成功し、崩れた要素を名指しし、ほかの要素を記録する」に替わる
        /// （表明は無くならない）。宣言できるのは、断るべきケースのうち配列の要素とその中の引数の崩れだけ。
        /// </remarks>
        /// <param name="fuzzCase">崩したケース</param>
        public virtual Func<string, string?>? SkipCheck(ToolArgumentFuzz.Case fuzzCase) => null;
    }

    /// <summary>入口へ全ツールの崩したケースを流し、問題があれば赤にする</summary>
    public static void Run(Entrance entrance)
    {
        var seenIds = new HashSet<string>();
        var problems = new List<string>();
        var caseCount = 0;
        var coverage = new CoverageCounter(ToolArgumentFuzzDimensions.Table);

        foreach (var tool in entrance.Tools())
        {
            var schema = ToolArgumentFuzz.SchemaOf(tool.InputSchema);
            var schemaRequired = ToolArgumentFuzz.RequiredPaths(schema);

            // 崩す元の必須はスキーマから読むので、スキーマの必須が手書きの一覧とずれていたら先に名指しする
            if (!schemaRequired.SetEquals(tool.Required))
            {
                problems.Add(
                    $"[{tool.Name}] スキーマの必須 [{string.Join(", ", schemaRequired.Order(StringComparer.Ordinal))}] が"
                        + $"手書きの一覧 [{string.Join(", ", tool.Required.Order(StringComparer.Ordinal))}] と違う。"
                        + "必須を外した・足したのが意図どおりなら、手書きの一覧も直す。"
                );
            }

            // 引数の全体がオブジェクトでないケースはベースラインに依らないので、ツールごとに 1 回だけ流す
            foreach (
                var fuzzCase in ToolArgumentFuzz.RootCases(
                    $"{tool.Name}#{ToolArgumentFuzz.RootType}"
                )
            )
            {
                caseCount++;
                ToolArgumentFuzzDimensions.Observe(coverage, fuzzCase);
                entrance.PrepareCase();
                entrance.Ledger.Run(
                    fuzzCase.Id,
                    () => Check(entrance, tool.Name, fuzzCase, seenIds),
                    problems
                );
            }

            foreach (var (label, baseline) in tool.Baselines)
            {
                var prefix = $"{tool.Name}#{label}";

                // 起点が成功しないと、崩したケースの失敗が崩し方のせいか分からない
                var (baseResult, baseSuccess) = entrance.RunBaseline(tool.Name, baseline);

                if (!baseSuccess)
                {
                    problems.Add($"[{prefix}] ベースラインが失敗した: {baseResult}");
                    continue;
                }

                foreach (var fuzzCase in ToolArgumentFuzz.Generate(prefix, schema, baseline))
                {
                    caseCount++;
                    ToolArgumentFuzzDimensions.Observe(coverage, fuzzCase);
                    entrance.PrepareCase();
                    entrance.Ledger.Run(
                        fuzzCase.Id,
                        () => Check(entrance, tool.Name, fuzzCase, seenIds),
                        problems
                    );
                }
            }
        }

        foreach (var stale in entrance.Ledger.Ids.Except(seenIds))
        {
            problems.Add($"[{stale}] 台帳にあるが、どのケースにも当たらない。台帳から外す。");
        }

        // 網羅の宣言の誤りはケースの結果より先に赤にする
        var coverageReport = coverage.Report();
        coverageReport.WriteSummary();
        coverageReport.WriteGapUsage(ToolArgumentFuzzDimensions.Gaps, entrance.Scope);

        CoverageGuard.AtLeast("総当たりで組み立てたケース", caseCount, entrance.MinimumCases);
        KnownCaseLedger.ThrowIfAny(problems);

        // 網羅しない組は、ケースの結果を表明してから照合する（網羅の赤がケースの失敗を隠さない）
        coverageReport.AssertGaps(ToolArgumentFuzzDimensions.Gaps, entrance.Scope);
    }

    /// <summary>崩したケース 1 件を実行して 3 つの表明を確かめる</summary>
    private static void Check(
        Entrance entrance,
        string toolName,
        ToolArgumentFuzz.Case fuzzCase,
        HashSet<string> seenIds
    )
    {
        seenIds.Add(fuzzCase.Id);
        var outcome = entrance.RunCase(toolName, fuzzCase.Arguments);

        if (entrance.IsRawException(outcome.Result))
        {
            throw new Xunit.Sdk.XunitException($"生の例外: {outcome.Result}");
        }

        if (entrance.SkipCheck(fuzzCase) is { } skipCheck)
        {
            CheckSkipped(fuzzCase, outcome, skipCheck);
            return;
        }

        if (fuzzCase.MustFail && outcome.Success)
        {
            throw new Xunit.Sdk.XunitException($"成功した（断るべき）: {outcome.Result}");
        }

        if (
            fuzzCase is { MustFail: true, Expected: { } expected }
            && outcome.Result != entrance.ShapeRefusal(expected)
        )
        {
            throw new Xunit.Sdk.XunitException(
                $"入口の形の検査で断っていない（期待: {entrance.ShapeRefusal(expected)}）: {outcome.Result}"
            );
        }

        if (outcome.Success)
        {
            return;
        }

        if (outcome.FindSideEffect() is { } sideEffect)
        {
            throw new Xunit.Sdk.XunitException($"{sideEffect}: {outcome.Result}");
        }
    }

    /// <summary>要素の崩れを名指しして飛ばす入口のケースを確かめる（成功・名指しの警告・ほかの要素の記録）</summary>
    private static void CheckSkipped(
        ToolArgumentFuzz.Case fuzzCase,
        CaseOutcome outcome,
        Func<string, string?> skipCheck
    )
    {
        var isElement =
            fuzzCase.Depth > 0
            || fuzzCase.Breakage
                is ToolArgumentFuzz.Breakages.Element
                    or ToolArgumentFuzz.Breakages.ElementAfterOk;

        if (!fuzzCase.MustFail || !isElement)
        {
            throw new InvalidOperationException(
                $"[{fuzzCase.Id}] 飛ばすと宣言できるのは、断るべきケースのうち配列の要素の崩れだけ"
            );
        }

        if (!outcome.Success)
        {
            throw new Xunit.Sdk.XunitException($"断った（飛ばすべき）: {outcome.Result}");
        }

        if (skipCheck(outcome.Result) is { } problem)
        {
            throw new Xunit.Sdk.XunitException($"{problem}: {outcome.Result}");
        }
    }
}
