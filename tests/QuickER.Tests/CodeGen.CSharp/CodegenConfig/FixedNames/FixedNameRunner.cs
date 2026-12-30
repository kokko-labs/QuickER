using System.Text.RegularExpressions;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>構成 × 出どころ 1 つの全部の名前を流す：生成（断る組の宣言と照合）→ コンパイル（エラー 0・警告 0）</summary>
/// <remarks>
/// <para>
/// 名前を 1 つの図にまとめて流す。診断が名指した組は 1 件だけの図で生成し直し、そこでも断られれば「断った」、通れば名前どうしの
/// ぶつかりなので次の図へ回す（名前どうしのぶつかりを、その名前の失敗に数えない）。
/// </para>
/// <para>
/// まとめた図がコンパイルできなければ半分ずつに分け、失敗する名前を 1 件まで絞る。既知の失敗の組はまとめた図に入れず、1 件ずつ流す
/// （ほかの名前の失敗を隠さない）。
/// </para>
/// </remarks>
internal static partial class FixedNameRunner
{
    /// <summary>生成の段</summary>
    public const string GenerateStage = "generate";

    /// <summary>コンパイルの段</summary>
    public const string CompileStage = "compile";

    /// <summary>名前の組み合わせでだけコンパイルできないときの段</summary>
    public const string TogetherStage = "compile-together";

    /// <summary>1 件まで絞る新しい失敗の数の上限（生成器が全部の名前で壊れたときに、名前の数だけコンパイルしない）</summary>
    private const int MaxIsolated = 30;

    /// <summary>構成 × 出どころの組を流し、失敗を既知の失敗と照合する</summary>
    /// <param name="config">構成</param>
    /// <param name="sheet">1 つの図にまとめる出どころの組</param>
    public static void Run(FixedNameConfig config, FixedNameSheet sheet)
    {
        Run(config, sheet, FixedNameGrid.CasesOf(sheet));
    }

    /// <summary>出力の分け方 × 出どころの組のうち、選んだ組を流し、失敗を既知の失敗と照合する</summary>
    /// <param name="config">構成（分け方つき）</param>
    /// <param name="sheet">1 つの図にまとめる出どころの組</param>
    /// <param name="cases">流す組</param>
    public static void Run(
        FixedNameConfig config,
        FixedNameSheet sheet,
        IReadOnlyList<FixedNameCase> cases
    )
    {
        var scopes = cases
            .Select(entry => FixedNameGrid.Scope(config, entry))
            .ToHashSet(StringComparer.Ordinal);
        FixedNameKnownFailures
            .Set.Classify(new Session(config).Observe(cases), scopes.Contains)
            .AssertClean($"名前 × 出どころ {config}/{sheet}");
    }

    /// <summary>名前が狙った出どころに宣言された識別子の全部</summary>
    /// <param name="result">生成結果</param>
    /// <param name="source">出どころ</param>
    private static HashSet<string> DeclaredIn(CodeGenerationResult result, FixedNameSource source)
    {
        var pattern = source switch
        {
            FixedNameSource.Table => EditModelPattern(),
            FixedNameSource.Parameter => ParameterPattern(),
            FixedNameSource.ResultType => ClassPattern(),
            _ => PropertyPattern(),
        };
        var found = new HashSet<string>(StringComparer.Ordinal);

        foreach (var text in result.Files.Select(file => file.Content))
        {
            // 列とナビゲーションは、集めた表のエンティティのクラスの中だけを見る（基底やほかの表の同じ名前のプロパティを数えない）
            var scopes = FixedNameRefusals.IsMember(source)
                ? EntityPattern()
                    .Matches(text)
                    .Where(match =>
                        match
                            .Groups[1]
                            .Value.StartsWith(
                                FixedNameGrid.HolderOf(source)!,
                                StringComparison.OrdinalIgnoreCase
                            )
                    )
                    .Select(match => match.Value)
                : [text];

            foreach (var scope in scopes)
            {
                found.UnionWith(pattern.Matches(scope).Select(match => match.Groups[1].Value));
            }
        }

        return found;
    }

    [GeneratedRegex(@"(\w+) \{ get; set; \}", RegexOptions.CultureInvariant)]
    private static partial Regex PropertyPattern();

    [GeneratedRegex(@"class (\w+)EditModel\b", RegexOptions.CultureInvariant)]
    private static partial Regex EditModelPattern();

    [GeneratedRegex(@"Async\([^()]*? @?(\w+), ", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterPattern();

    [GeneratedRegex(
        @"class (\w+)Entity\b.*?\n\}",
        RegexOptions.CultureInvariant | RegexOptions.Singleline
    )]
    private static partial Regex EntityPattern();

    /// <summary>名前を集める表の名前（<see cref="FixedNameGrid.HolderOf"/>）</summary>
    [GeneratedRegex(
        @"\b(?:zcolumned|zreferring|zcollecting|zpairing)[0-9]+x\b",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex HolderPattern();

    [GeneratedRegex(@"partial class (\w+)", RegexOptions.CultureInvariant)]
    private static partial Regex ClassPattern();

    /// <summary>生成結果のコンパイルの問題（断りの診断か、エラー・警告。無ければ null）</summary>
    /// <param name="result">生成結果</param>
    public static string? CompileProblem(CodeGenerationResult result)
    {
        if (RefusalProblem(result) is { } refused)
        {
            return refused;
        }

        var compiled = GeneratedCodeCompiler.Diagnose(result, $"FixedNames.{Guid.NewGuid():N}");
        var found = compiled.Errors.Concat(compiled.Warnings).ToList();

        return found.Count == 0
            ? null
            : string.Join(
                " / ",
                found
                    .DistinctBy(diagnostic => diagnostic.Id)
                    .Select(GeneratedCodeDiagnostics.Describe)
            );
    }

    /// <summary>生成が断ったときの問題の文（断っていなければ null）</summary>
    /// <param name="result">生成結果</param>
    public static string? RefusalProblem(CodeGenerationResult result) =>
        Refusals(result) is [var refusal, ..] ? $"生成が断った: {refusal.Message}" : null;

    /// <summary>断りの診断（エラーと、クエリを飛ばす警告）</summary>
    private static List<IdentifiedDiagnostic> Refusals(CodeGenerationResult result) =>
        [
            .. result
                .Diagnostics.Select(DiagnosticMatcher.Identify)
                .Where(diagnostic =>
                    diagnostic.Severity == GenerationDiagnosticSeverity.Error
                    || (
                        diagnostic.Severity == GenerationDiagnosticSeverity.Warning
                        && diagnostic.Key?.StartsWith("CodeGen_Query_", StringComparison.Ordinal)
                            == true
                    )
                ),
        ];

    /// <summary>1 回の実行</summary>
    private sealed class Session(FixedNameConfig config)
    {
        private readonly List<EngineFailure> _failures = [];
        private int _isolated;

        public List<EngineFailure> Observe(IReadOnlyList<FixedNameCase> cases)
        {
            if (CompileProblem([]) is { } broken)
            {
                _failures.Add(new EngineFailure($"{config}/(名前なし)", CompileStage, broken));
                return _failures;
            }

            var known = cases
                .Where(entry =>
                    FixedNameKnownFailures.Causes.Any(cause =>
                        cause.Stage == CompileStage && cause.Applies(config, entry)
                    )
                )
                .ToList();

            foreach (var entry in known.Where(JudgeAlone))
            {
                ReportMissing(entry, ExpectedKeys(entry));

                if (CompileProblem([entry]) is { } problem)
                {
                    Fail(entry, CompileStage, problem);
                }
            }

            foreach (var entry in cases.Where(FixedNameGrid.ChangesTableShape))
            {
                if (JudgeAlone(entry))
                {
                    Compile(
                        [entry],
                        Generate(FixedNameGrid.Diagram([entry], config.Dialect).Diagram)
                    );
                }
            }

            var remaining = cases
                .Except(known)
                .Where(entry => !FixedNameGrid.ChangesTableShape(entry))
                .ToList();

            foreach (var planned in FixedNameGrid.SplitByTable(remaining))
            {
                var rest = planned.ToList();

                while (rest.Count > 0)
                {
                    var (sheet, postponed, generated) = Accepted(rest);
                    Compile(sheet, generated);
                    rest = postponed;
                }
            }

            return _failures;
        }

        /// <summary>まとめた図で断られない組と、名前どうしがぶつかるので次の図へ回す組に分ける（断られる組は宣言と照合して外す）</summary>
        /// <remarks>
        /// 診断が 1 件だけか、同じ表を共有する組だけを名指せば、その組が断られたとみなす。ほかの 2 件以上を名指せば、1 件ずつの図で生成し
        /// 直して、単独でも断られる組と、名前どうしのぶつかりを見分ける。
        /// </remarks>
        private (
            List<FixedNameCase> Sheet,
            List<FixedNameCase> Postponed,
            CodeGenerationResult Generated
        ) Accepted(List<FixedNameCase> cases)
        {
            var sheet = cases.ToList();
            var postponed = new List<FixedNameCase>();
            var judged = new HashSet<FixedNameCase>();

            while (true)
            {
                var (diagram, handles) = FixedNameGrid.Diagram(sheet, config.Dialect);
                var generated = Generate(diagram);
                var refusals = Refusals(generated)
                    .Select(refusal =>
                        (
                            Refusal: refusal,
                            Named: sheet
                                .Where((_, index) => Names(refusal, handles[index]))
                                .ToList()
                        )
                    )
                    .ToList();

                if (refusals.Count == 0)
                {
                    return (sheet, postponed, generated);
                }

                if (
                    refusals.FirstOrDefault(found => found.Named.Count == 0) is
                    { Named: not null } stray
                )
                {
                    throw new InvalidOperationException(
                        $"どの組も名指ししない診断で断った（{stray.Refusal.Key}）: {stray.Refusal.Message}"
                    );
                }

                // 1 件だけか、同じ表を共有する組だけを名指す診断は、名前どうしのぶつかりではない
                var shared = refusals
                    .Where(found => !IsOfOne(found.Named))
                    .SelectMany(found => found.Named)
                    .ToHashSet();
                var removed = new HashSet<FixedNameCase>();

                foreach (
                    var own in refusals
                        .Where(found => !found.Named.Any(shared.Contains))
                        .SelectMany(found => found.Named, (found, entry) => (entry, found.Refusal))
                        .GroupBy(found => found.entry, found => found.Refusal)
                )
                {
                    Judge(own.Key, [.. own], handles[sheet.IndexOf(own.Key)]);
                    removed.Add(own.Key);
                }

                foreach (
                    var (_, named) in refusals.Where(found => found.Named.Any(shared.Contains))
                )
                {
                    if (named.Any(removed.Contains))
                    {
                        continue;
                    }

                    var alone = named
                        .Where(entry => judged.Add(entry) && !JudgeAlone(entry))
                        .ToList();
                    removed.UnionWith(alone);

                    // 名前どうしのぶつかり：最後の 1 件（表なら、同じ綴りの表を共有する組の全部）だけを次の図へ回す
                    if (alone.Count == 0)
                    {
                        var last = named[^1];
                        var moved = sheet
                            .Where(entry =>
                                entry == last
                                || (FixedNameGrid.HasTable(last) && entry.Text == last.Text)
                            )
                            .Except(removed)
                            .ToList();
                        removed.UnionWith(moved);
                        postponed.AddRange(moved);
                    }
                }

                sheet.RemoveAll(removed.Contains);
            }
        }

        private static bool IsOfOne(List<FixedNameCase> named) =>
            named.Count == 1
            || named.TrueForAll(entry =>
                FixedNameGrid.HasTable(entry) && entry.Text == named[0].Text
            );

        /// <summary>1 件だけの図で生成し、断る組の宣言と照合する</summary>
        /// <returns>断られなかったか</returns>
        private bool JudgeAlone(FixedNameCase entry)
        {
            var (diagram, handles) = FixedNameGrid.Diagram([entry], config.Dialect);
            var refusals = Refusals(Generate(diagram));

            if (refusals.Count > 0)
            {
                Judge(entry, refusals, handles[0]);
            }

            return refusals.Count == 0;
        }

        /// <summary>断られた組の診断を、断る組の宣言と照合する</summary>
        private void Judge(
            FixedNameCase entry,
            List<IdentifiedDiagnostic> refusals,
            FixedNameHandle handle
        )
        {
            var expected = ExpectedKeys(entry);

            foreach (var refusal in refusals)
            {
                if (refusal.Key is null || !expected.Contains(refusal.Key))
                {
                    Fail(
                        entry,
                        GenerateStage,
                        $"宣言に無い理由で断った（{refusal.Key}）: {refusal.Message}"
                    );
                }
                else if (!Names(refusal, handle))
                {
                    Fail(
                        entry,
                        GenerateStage,
                        $"断る文が対象を名指ししない（{refusal.Key}）: {refusal.Message}"
                    );
                }
            }

            ReportMissing(entry, expected.Except(refusals.Select(refusal => refusal.Key!)));
        }

        private List<string> ExpectedKeys(FixedNameCase entry) =>
            FixedNameRefusals
                .All.Where(refusal => refusal.Applies(config, entry))
                .Select(refusal => refusal.DiagnosticKey)
                .Distinct(StringComparer.Ordinal)
                .ToList();

        private void ReportMissing(FixedNameCase entry, IEnumerable<string> keys)
        {
            foreach (var key in keys)
            {
                Fail(entry, GenerateStage, $"断ると宣言した組が、その理由で断られない（{key}）");
            }
        }

        /// <summary>断られなかった組：断る宣言が無いこと・名前が狙った所に現れること・コンパイルできることを見る</summary>
        private void Compile(List<FixedNameCase> sheet, CodeGenerationResult generated)
        {
            if (
                sheet.Count > 1
                && generated
                    .Diagnostics.Select(DiagnosticMatcher.Identify)
                    .FirstOrDefault(IsDisplayNameOmitted)
                    is { } omitted
            )
            {
                throw new InvalidOperationException(
                    $"まとめた図の表が表示名の仕組みを省いた（ChangesTableShape に無い名前がある）: {omitted.Message}"
                );
            }

            var declared = sheet
                .Select(entry => entry.Source)
                .Distinct()
                .ToDictionary(source => source, source => DeclaredIn(generated, source));

            foreach (var entry in sheet)
            {
                ReportMissing(entry, ExpectedKeys(entry));

                if (
                    ExpectedDeclaration(entry) is { } name
                    && !declared[entry.Source].Contains(name)
                )
                {
                    Fail(entry, GenerateStage, $"名前 {name} が、狙った出どころの宣言に現れない");
                }
            }

            Bisect(sheet, generated);
        }

        /// <summary>生成物に現れるはずの識別子（綴りから識別子を決められない組は null）</summary>
        private static string? ExpectedDeclaration(FixedNameCase entry) =>
            entry.Source switch
            {
                FixedNameSource.Parameter
                or FixedNameSource.ResultType
                or FixedNameSource.ResultField => entry.Text,
                _ when entry.Name.RawText is not null => null,
                FixedNameSource.Column => entry.Text == FixedNameLevels.Snake(entry.Name.Identifier)
                    ? entry.Name.Identifier
                    : null,
                FixedNameSource.Table => entry.Text
                == FixedNameLevels.Snake(entry.Name.Identifier) + "s"
                    ? entry.Name.Identifier
                    : null,
                _ => entry.Name.Identifier,
            };

        private bool Bisect(
            IReadOnlyList<FixedNameCase> cases,
            CodeGenerationResult? generated = null
        )
        {
            if (cases.Count == 0 || CompileProblem(cases, generated) is not { } problem)
            {
                return true;
            }

            // 上限を超えたら絞らないが、黙って通さず、まとめたまま失敗にする
            if (_isolated >= MaxIsolated)
            {
                Fail(cases[0], TogetherStage, $"ほか {cases.Count} 件は絞らない: {problem}");
                return false;
            }

            if (cases.Count == 1)
            {
                _isolated++;
                Fail(cases[0], CompileStage, problem);
                return false;
            }

            var half = cases.Count / 2;
            var passed = Bisect([.. cases.Take(half)]) & Bisect([.. cases.Skip(half)]);

            if (passed)
            {
                _isolated++;
                Fail(
                    cases[0],
                    TogetherStage,
                    $"{cases.Count} 件をまとめたときだけ失敗する（{string.Join(", ", cases.Take(8))}）: {problem}"
                );
            }

            return false;
        }

        private void Fail(FixedNameCase entry, string stage, string detail) =>
            _failures.Add(new EngineFailure(FixedNameGrid.Scope(config, entry), stage, detail));

        private CodeGenerationResult Generate(QuickER.Model.ErDiagram diagram) =>
            CodegenRunner.Generate(diagram, config.Dialect, FixedNameGrid.Options(config));

        /// <summary>まとめた図のコンパイルの問題（無ければ null）</summary>
        private string? CompileProblem(
            IReadOnlyList<FixedNameCase> cases,
            CodeGenerationResult? generated = null
        )
        {
            var result =
                generated ?? Generate(FixedNameGrid.Diagram(cases, config.Dialect).Diagram);

            return FixedNameRunner.CompileProblem(result);
        }

        private static bool IsDisplayNameOmitted(IdentifiedDiagnostic diagnostic) =>
            diagnostic.Key
                is nameof(Strings.CodeGen_Warning_EditModelDisplayNameCollision)
                    or nameof(Strings.CodeGen_Warning_EntityDisplayNameCollision);

        private static bool Names(IdentifiedDiagnostic diagnostic, FixedNameHandle handle)
        {
            bool Mentions(string name) =>
                diagnostic.Arguments.Any(argument =>
                    argument == name || argument.Contains($"'{name}'", StringComparison.Ordinal)
                );

            var holders = diagnostic
                .Arguments.SelectMany(argument => HolderPattern().Matches(argument))
                .Select(match => match.Value)
                .ToList();
            return handle.Names.Any(Mentions)
                && (holders.Count == 0 || holders.Exists(name => name == handle.Holder));
        }
    }
}
