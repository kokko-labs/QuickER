using System.IO;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>総当たりを流す方言の構成（生成オプション・検証コード・実装先）</summary>
/// <param name="Suite">失敗のキーの入口の接頭辞（テストクラスごとに分け、各テストは自分の接頭辞だけを照合する）</param>
/// <param name="Dbms">図の対象 DBMS</param>
/// <param name="Provider">型を解決する方言プロバイダ</param>
/// <param name="Options">単位ごとの生成オプション</param>
/// <param name="AdoRegistration">QuickER 版 Repository の DI 登録メソッド名（生成しないなら null）</param>
/// <param name="EfCore">EF Core 版 Repository を生成するか</param>
/// <param name="InMemory">インメモリ Repository を生成するか</param>
/// <param name="Backends">実行する実装先（行の入れ方・大文字小文字の扱い）</param>
internal sealed record DslFuzzTarget(
    string Suite,
    string Dbms,
    IDatabaseProvider Provider,
    Func<DslFuzzUnit, CodeGenerationOptions> Options,
    string? AdoRegistration,
    bool EfCore,
    bool InMemory,
    IReadOnlyList<DslFuzzBackend> Backends
)
{
    /// <summary>生成物と一緒にコンパイルする、実装先の DI を組み立てるだけの検証コード</summary>
    public string ProbeSource =>
        string.Join(
            "\n",
            "using System;",
            "using Microsoft.EntityFrameworkCore;",
            "using Microsoft.Extensions.DependencyInjection;",
            "namespace Sample.Domain;",
            $"public static class {DslFuzzProbe.TypeName}",
            "{",
            AdoRegistration is null
                ? ""
                : $"    public static ServiceProvider Ado(string cs) => new ServiceCollection().{AdoRegistration}(cs).BuildServiceProvider();",
            EfCore
                ? "    public static ServiceProvider EfCore(Action<DbContextOptionsBuilder> configure) => new ServiceCollection().AddGeneratedEfCoreRepositories(configure).BuildServiceProvider();"
                : "",
            InMemory
                ? "    public static ServiceProvider InMemory() => new ServiceCollection().AddGeneratedInMemoryRepositories(seedSampleData: false).BuildServiceProvider();"
                : "",
            "}"
        );
}

/// <summary>総当たりで流す 1 単位（単位・方言の構成・書式のカルチャ）</summary>
/// <param name="Unit">単位</param>
/// <param name="Target">方言の構成</param>
/// <param name="Culture">流す間の書式のカルチャの名前（null なら差し替えない）</param>
internal sealed record DslFuzzRun(DslFuzzUnit Unit, DslFuzzTarget Target, string? Culture = null)
{
    /// <summary>流し終えたことを照合するときの名前（入口・方言・単位・種）</summary>
    public string Key => $"{Target.Suite}:{Target.Dbms}:{Unit.Name}:seed={Unit.Seed}";
}

/// <summary>
/// 実装先の名前の正本（実装先の軸の値。各構成の実装先は <see cref="Axis"/> で、正本の値ごとにアダプタか理由つきの除外を持つ）
/// </summary>
internal static class DslFuzzBackends
{
    /// <summary>QuickER 版 Repository</summary>
    public const string Ado = "ado";

    /// <summary>EF Core 版 Repository</summary>
    public const string EfCore = "efcore";

    /// <summary>インメモリ Repository</summary>
    public const string InMemory = "inmemory";

    /// <summary>実装先の名前（構成の実装先はこの並びで流す）</summary>
    public static IReadOnlyList<string> Names { get; } = [Ado, EfCore, InMemory];

    /// <summary>構成（図の対象 DBMS）の実装先の軸を作る（正本の値にアダプタも除外の理由も無ければ断る）</summary>
    /// <param name="dbms">図の対象 DBMS（軸の名前に使う）</param>
    /// <param name="adapters">流す実装先</param>
    /// <param name="excluded">流さない実装先と、その理由</param>
    public static MatrixAxis<DslFuzzBackend> Axis(
        string dbms,
        IReadOnlyList<DslFuzzBackend> adapters,
        IReadOnlyDictionary<string, string>? excluded = null
    ) => new($"dsl-backend:{dbms}", Names, adapters, excluded);
}

/// <summary>1 つの実装先</summary>
/// <param name="Name">名前（失敗のキーに使う・実装先の軸の値＝<see cref="DslFuzzBackends.Names"/>）</param>
/// <param name="Rule">文字列の大文字小文字・末尾の空白の扱い（docs の表から写す）</param>
/// <param name="NullOrder">並び替えで NULL を置く位置（docs/code-generation-backends.ja.md「実 DB との既知の乖離」から写す）</param>
/// <param name="OpenAsync">検証コードの型と図から、空のテーブルを用意した DI のコンテナを開く</param>
/// <param name="Excludes">この実装先で流さないクエリ（理由は判定を定義した側の XmlDoc に書く）</param>
/// <param name="BinaryRule">バイナリの列の比べ方（docs の「大文字小文字・空白・日付部品」の節のバイナリの段落から写す）</param>
/// <param name="Exclusive">
/// 開いてから閉じるまでを 1 本にする実装先の排他（単位どうしで 1 つのデータベースのスキーマを作り直して使う実装先）。
/// null なら単位ごとに別のデータベースを使い、並べて流せる
/// </param>
internal sealed record DslFuzzBackend(
    string Name,
    DslCaseRule Rule,
    DslNullOrder NullOrder,
    Func<Type, ErDiagram, CancellationToken, Task<DslFuzzSession>> OpenAsync,
    Func<DslQuery, bool>? Excludes = null,
    DslBinaryRule BinaryRule = DslBinaryRule.Bytes,
    SemaphoreSlim? Exclusive = null
) : IMatrixAdapter
{
    /// <summary>実装先の軸の値（名前）</summary>
    public string AxisValue => Name;

    /// <summary>インメモリ Repository（序数で比べる・NULL は昇順で先頭）</summary>
    public static DslFuzzBackend InMemory { get; } =
        new(
            DslFuzzBackends.InMemory,
            DslCaseRule.Ordinal,
            DslNullOrder.FirstWhenAscending,
            (probe, _, _) => Task.FromResult(new DslFuzzSession(DslFuzzProbe.InMemory(probe)))
        );
}

/// <summary>開いた実装先（DI のコンテナと、データベースの後始末）</summary>
internal sealed class DslFuzzSession(ServiceProvider services, Func<ValueTask>? cleanup = null)
    : IAsyncDisposable
{
    public ServiceProvider Services => services;

    public async ValueTask DisposeAsync()
    {
        await services.DisposeAsync();

        if (cleanup is not null)
        {
            await cleanup();
        }
    }
}

/// <summary>検証コード（<see cref="DslFuzzTarget.ProbeSource"/>）の呼び出し</summary>
internal static class DslFuzzProbe
{
    /// <summary>検証コードの型名</summary>
    public const string TypeName = "FuzzProbe";

    public static ServiceProvider Ado(Type probe, string connectionString) =>
        (ServiceProvider)probe.GetMethod("Ado")!.Invoke(null, [connectionString])!;

    /// <summary>EF Core 版 Repository の DI のコンテナを開く</summary>
    /// <remarks>
    /// 総当たりは単位ごとに別のアセンブリ（別のモデル）を作るので、EF Core の内部のサービスプロバイダーがプロセスの中で
    /// 20 を超え、EF Core が <see cref="CoreEventId.ManyServiceProvidersCreatedWarning"/> を例外にする
    /// （同じプロセスで先に流れた EF Core のテストと合わせて数えるため、全件の実行でだけ落ちる）。テストの構成だけの事情なので、
    /// この警告は全実装先・全方言でここ 1 か所で無視する。
    /// </remarks>
    public static ServiceProvider EfCore(Type probe, Action<DbContextOptionsBuilder> configure) =>
        (ServiceProvider)
            probe
                .GetMethod("EfCore")!
                .Invoke(
                    null,
                    [
                        (Action<DbContextOptionsBuilder>)(
                            options =>
                            {
                                configure(options);
                                options.ConfigureWarnings(warnings =>
                                    warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning)
                                );
                            }
                        ),
                    ]
                )!;

    public static ServiceProvider InMemory(Type probe) =>
        (ServiceProvider)probe.GetMethod("InMemory")!.Invoke(null, [])!;
}

/// <summary>
/// 簡易 DSL の条件の総当たりの本体: 1 単位を生成→実コンパイル→診断のクエリへの引き当て→実行→照合する
/// </summary>
/// <remarks>
/// <para>
/// 失敗のキーの入口は <c>{Suite}-generate:{単位}</c>（生成時に断られた）・<c>{Suite}-compile:{単位}</c>（コンパイラの診断）・
/// <c>{Suite}-exec:{実装先}:{単位}</c>（オラクルとの食い違い・例外）。
/// </para>
/// <para>
/// コンパイラの診断は出た位置からクエリ（メソッド・射影の型）へ引き当て、そのクエリの原子が持つ「その診断を起こし得る既知の原因」
/// （<see cref="DslAtom.KnownDiagnostics"/>）で原因の名前を付ける。当たらなければ <c>unexplained</c>（新しい失敗）。
/// エラーの出たクエリは外して生成し直し、残りを実行する。実行する単位は検証コードを生成物と同じコンパイルに入れ、
/// 診断の検証（生成物のファイルの分だけ）と実行に同じ 1 回のコンパイルを使う。
/// 実装先・単位ごとに照合したクエリが <see cref="MinimumCheckedQueries"/> に届かなければそれも失敗にする（黙って空振りしない）。
/// <c>QUICKER_DSL_FUZZ_DUMP</c> にフォルダを指定すると生成物を書き出す。
/// </para>
/// </remarks>
internal static class DslFuzzRunner
{
    /// <summary>実装先・単位ごとに、結果を照合したクエリの最小数（GuidKey の単位で約 120）</summary>
    public const int MinimumCheckedQueries = 100;

    /// <summary>
    /// 段の中で同時に流す単位の数の上限の既定（CPU の数・最大 8）
    /// </summary>
    /// <remarks>
    /// 1 単位の中は生成→コンパイル→実行の 1 本の流れで、CPU を 2 本前後しか使わない。CI の 4 vCPU で単位を 4 つ並べると
    /// CPU が埋まり、それより多く並べると遅くなる（区切り NT の測定）。8 で抑えるのは、コアの多い機械で同時に組み立てる
    /// コンパイルのメモリを抑えるため。<see cref="ParallelismVariable"/> で上書きできる（1 で 1 つずつ順に流す）。
    /// </remarks>
    public static int DefaultParallelism => Math.Min(Environment.ProcessorCount, 8);

    /// <summary>段の中で同時に流す単位の数の上限を上書きする環境変数（調べるとき 1 にすると 1 つずつ順に流す）</summary>
    public const string ParallelismVariable = "QUICKER_DSL_FUZZ_PARALLELISM";

    /// <summary>
    /// 総当たりを流して照合する（5 本の総当たりの共通の流し方）: 網羅の段 → 種の段の順で、段の中の単位を上限つきで並べて流し、
    /// 全単位が終わった後のこの 1 か所で照合する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 網羅の段の単位がすべて終わってから種の段を始める（網羅の単位を種の前に流す）。単位ごとに自分の失敗の記録を持たせ、
    /// 段の終わりに計画の順で全体の記録へ流し込む（<see cref="FuzzFailureLog.Absorb"/>）ので、記録は 1 つずつ順に流したときと同じになる。
    /// 網羅の計数はスレッドセーフで、数える順に依らない。
    /// </para>
    /// <para>
    /// 照合の順：計画した単位がすべて終わったこと（流し忘れた単位を名指しする）→ 網羅の宣言の誤り → 既知の失敗の一覧
    /// → 網羅の単位のクエリをすべて照合したこと → 網羅しない組（既定の種の数のときだけ）。
    /// </para>
    /// </remarks>
    /// <param name="coverage">網羅を数える先</param>
    /// <param name="plan">流す種（網羅しない組の照合に使う）</param>
    /// <param name="coverageRuns">網羅の段の単位（種を 1 つだけ流すときは空にする）</param>
    /// <param name="seedRuns">種の段の単位</param>
    /// <param name="entrancePrefixes">このテストが受け持つ失敗のキーの入口の接頭辞</param>
    /// <param name="ct">取り消し</param>
    /// <param name="parallelism">段の中で同時に流す単位の数の上限（null なら <see cref="ResolveParallelism"/>）</param>
    public static async Task RunSuiteAsync(
        DslFuzzCoverage coverage,
        SeedPlan plan,
        IReadOnlyList<DslFuzzRun> coverageRuns,
        IReadOnlyList<DslFuzzRun> seedRuns,
        IReadOnlyList<string> entrancePrefixes,
        CancellationToken ct,
        int? parallelism = null
    )
    {
        var ledger = new FuzzFailureLog(DslFuzzKnownFailures.Set);
        var degree = parallelism ?? ResolveParallelism();
        var completed = new List<string>();

        // 網羅の単位は全クエリを照合したことを UncheckedProblems が表明するので、照合したクエリの下限を掛けない
        await RunPhaseAsync(
            ledger,
            coverage,
            coverageRuns,
            minimumChecked: 0,
            degree,
            completed,
            ct
        );
        await RunPhaseAsync(
            ledger,
            coverage,
            seedRuns,
            MinimumCheckedQueries,
            degree,
            completed,
            ct
        );

        // 並べて流しても、計画した単位はどれも 1 回流し終えている（単位を流し忘れると、その単位の失敗も網羅も黙って欠ける）
        CoverageGuard.ContainsAll(
            "流し終えた簡易 DSL の総当たりの単位",
            completed,
            coverageRuns.Concat(seedRuns).Select(run => run.Key)
        );

        // 網羅の宣言の誤りは照合の結果より先に赤にする
        var coverageReports = coverage.Reports();
        DslFuzzCoverage.WriteSummaries(coverageReports);
        var omissionReports = coverage.OmissionReports();
        DslFuzzCoverage.WriteSummaries(omissionReports, DslFuzzOmission.Gaps, "条件を外す印");
        var orGroupReports = coverage.OrGroupReports();
        DslFuzzCoverage.WriteSummaries(
            orGroupReports,
            DslFuzzOmission.OrGroupGaps,
            "条件を外す印の OR 群"
        );

        ledger.AssertMatchesKnown([.. entrancePrefixes]);
        coverageRuns
            .SelectMany(run =>
                coverage.UncheckedProblems(
                    run.Unit,
                    run.Target.Dbms,
                    run.Target.Backends.Select(backend => backend.Name)
                )
            )
            .Should()
            .BeEmpty();

        // 網羅しない組は、照合の結果を表明してから照合する（既定の種の数のときだけ＝種の数で欠けが変わるため）
        DslFuzzCoverage.AssertGaps(coverageReports, plan);
        DslFuzzCoverage.AssertGaps(omissionReports, plan, DslFuzzOmission.Gaps);
        DslFuzzCoverage.AssertGaps(orGroupReports, plan, DslFuzzOmission.OrGroupGaps);
    }

    /// <summary>
    /// 段の中で同時に流す単位の数の上限（<see cref="ParallelismVariable"/> が 1 以上の整数ならその値・ほかは <see cref="DefaultParallelism"/>）
    /// </summary>
    public static int ResolveParallelism() =>
        int.TryParse(
            Environment.GetEnvironmentVariable(ParallelismVariable),
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out var value
        )
        && value > 0
            ? value
            : DefaultParallelism;

    /// <summary>1 つの段の単位を上限つきで並べて流し、単位ごとの記録を計画の順で全体の記録へ流し込む</summary>
    private static async Task RunPhaseAsync(
        FuzzFailureLog ledger,
        DslFuzzCoverage coverage,
        IReadOnlyList<DslFuzzRun> runs,
        int minimumChecked,
        int degree,
        List<string> completed,
        CancellationToken ct
    )
    {
        var logs = new FuzzFailureLog?[runs.Count];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, runs.Count),
            new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = ct },
            async (index, token) =>
            {
                var run = runs[index];
                var log = new FuzzFailureLog(DslFuzzKnownFailures.Set);

                // 書式のカルチャは非同期の流れに付いて回るので、この単位の中だけで差し替わる
                using (run.Culture is null ? null : new CultureScope(run.Culture))
                {
                    await RunAsync(log, run.Unit, run.Target, token, coverage, minimumChecked);
                }

                logs[index] = log;
            }
        );

        // 計画の順で流し込み、流し込んだ単位を流し終えたと数える（流さなかった単位も、記録を流し込まなかった単位も数えない）
        for (var index = 0; index < runs.Count; index++)
        {
            if (logs[index] is { } log)
            {
                ledger.Absorb(log);
                completed.Add(runs[index].Key);
            }
        }
    }

    /// <summary>1 単位を生成→コンパイル→実行する</summary>
    /// <param name="ledger">失敗の記録先</param>
    /// <param name="unit">単位</param>
    /// <param name="target">方言の構成</param>
    /// <param name="ct">取り消し</param>
    /// <param name="coverage">実装先が照合したクエリを数える先（数えないなら null）</param>
    /// <param name="minimumChecked">
    /// 実装先ごとに照合したクエリの下限（網羅の単位は 0＝クエリが少なく、代わりに全クエリを照合したことを
    /// <see cref="DslFuzzCoverage.UncheckedProblems"/> が表明する）
    /// </param>
    public static async Task RunAsync(
        FuzzFailureLog ledger,
        DslFuzzUnit unit,
        DslFuzzTarget target,
        CancellationToken ct,
        DslFuzzCoverage? coverage = null,
        int minimumChecked = MinimumCheckedQueries
    )
    {
        var queries = unit.Queries.ToList();

        // 実行する単位は、検証コードを生成物と同じコンパイルに入れ、診断の検証と実行に同じ 1 回のコンパイルを使う
        // （診断は生成物のファイルの分だけを見る）
        string[] probe = unit.Rows.Count > 0 ? [target.ProbeSource] : [];
        LastCompilation? last = null;

        // エラーの出たクエリを外して生成し直す（外すのは最大 3 回）
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var current = unit with { Queries = queries };
            var generated = Generate(current, target);

            // 射影の型名を生成型名と衝突させた単位は、生成前の検証で名指しして断られることを表明する
            if (
                current.Queries.FirstOrDefault(q => q.TypeNameCollision is not null) is { } collided
            )
            {
                if (
                    generated.HasErrors
                    && generated.Diagnostics.Any(d =>
                        d.Severity == GenerationDiagnosticSeverity.Error
                        && d.Message.Contains(
                            $"'{collided.TypeNameCollision}'",
                            StringComparison.Ordinal
                        )
                    )
                )
                {
                    return;
                }

                ledger.Record(
                    new(
                        $"{target.Suite}-generate:{unit.Name}",
                        "expected-rejection-missing",
                        $"projection-type-name-collision:{collided.TypeNameCollision}"
                    ),
                    $"seed={unit.Seed} {collided.Name}"
                );
            }

            var rejected = RecordGenerationDiagnostics(ledger, target.Suite, current, generated);

            if (generated.HasErrors)
            {
                ledger.Record(
                    new($"{target.Suite}-generate:{unit.Name}", "generation-failed", null),
                    string.Join(" / ", generated.Diagnostics.Select(d => d.Message))
                );

                return;
            }

            Dump(current, generated);
            var compiled = GeneratedCodeCompiler.CompileWithExtraSources(
                generated,
                $"Dsl.{unit.Name}.{Guid.NewGuid():N}",
                probe
            );
            last = new(current, generated, compiled);
            var broken = RecordCompileDiagnostics(ledger, target.Suite, current, compiled);
            queries = queries
                .Where(q => !broken.Contains(q.Name) && !rejected.Contains(q.Name))
                .ToList();

            if (compiled.Errors.Count == 0)
            {
                break;
            }

            // クエリへ引き当てられないエラーが残るなら実行できない（診断は記録済み）
            if (broken.Count == 0 || attempt == 2)
            {
                return;
            }
        }

        if (unit.Rows.Count == 0)
        {
            return;
        }

        var executable = unit with { Queries = queries };
        var assembly = LoadExecutable(executable, target, last!, probe);
        var executed = await DslFuzzExecution.RunAsync(
            ledger,
            executable,
            target,
            assembly,
            executable.BuildDiagram(target.Dbms),
            ct,
            coverage
        );

        // 実装先ごとに照合したクエリが少なすぎれば失敗にする（引き当て・実行の不具合で黙って空振りしない）
        foreach (var backend in target.Backends)
        {
            var count = executed.GetValueOrDefault(backend.Name);

            if (count < minimumChecked)
            {
                ledger.Record(
                    new(
                        $"{target.Suite}-exec:{backend.Name}:{unit.Name}",
                        "too-few-queries-checked",
                        null
                    ),
                    $"seed={unit.Seed} checked={count}"
                );
            }
        }
    }

    /// <summary>最後にコンパイルした単位・生成物・コンパイルの結果</summary>
    private sealed record LastCompilation(
        DslFuzzUnit Unit,
        CodeGenerationResult Generated,
        GeneratedCodeCompilationResult Compiled
    );

    /// <summary>
    /// 実行するアセンブリを読み込む: 最後にコンパイルした生成物と同じ生成物なら、そのコンパイルを使い回す
    /// </summary>
    /// <remarks>
    /// 実行するクエリは、最後にコンパイルしたクエリから生成時に断られたクエリを外したもの。クエリの並び（名前）が同じなら生成物は同じ。
    /// 違えば生成し直し、ファイル名と内容がすべて同じなら使い回す（生成器は警告で飛ばしたクエリを出さないので、
    /// 普段はこちら）。違えばその生成物を検証コードと一緒にコンパイルし直す。
    /// </remarks>
    private static System.Reflection.Assembly LoadExecutable(
        DslFuzzUnit executable,
        DslFuzzTarget target,
        LastCompilation last,
        IReadOnlyList<string> probe
    )
    {
        var (lastUnit, lastGenerated, lastCompiled) = last;

        if (
            executable
                .Queries.Select(query => query.Name)
                .SequenceEqual(lastUnit.Queries.Select(query => query.Name))
        )
        {
            return lastCompiled.Load();
        }

        var regenerated = Generate(executable, target);

        if (
            regenerated
                .Files.Select(file => (file.FileName, file.Content))
                .SequenceEqual(lastGenerated.Files.Select(file => (file.FileName, file.Content)))
        )
        {
            return lastCompiled.Load();
        }

        return GeneratedCodeCompiler
            .CompileWithExtraSources(
                regenerated,
                $"Dsl.Exec.{executable.Name}.{Guid.NewGuid():N}",
                probe
            )
            .Load();
    }

    private static CodeGenerationResult Generate(DslFuzzUnit unit, DslFuzzTarget target) =>
        DiagramCodeGenerator.Generate(
            target.Provider.TypeMapper,
            target.Provider.TypeCatalog,
            unit.BuildDiagram(target.Dbms),
            target.Options(unit)
        );

    /// <summary>
    /// 調べるための書き出し: 環境変数 <c>QUICKER_DSL_FUZZ_DUMP</c> にフォルダを指定すると、単位ごとに生成物を書き出す
    /// </summary>
    private static void Dump(DslFuzzUnit unit, CodeGenerationResult generated)
    {
        if (Environment.GetEnvironmentVariable("QUICKER_DSL_FUZZ_DUMP") is not { Length: > 0 } root)
        {
            return;
        }

        var folder = Path.Combine(root, $"{unit.Name}-seed{unit.Seed}");
        Directory.CreateDirectory(folder);

        foreach (var file in generated.Files)
        {
            File.WriteAllText(Path.Combine(folder, file.FileName), file.Content);
        }
    }

    /// <summary>生成時に断られた（警告で飛ばされた）クエリを記録し、その名前を返す</summary>
    private static HashSet<string> RecordGenerationDiagnostics(
        FuzzFailureLog ledger,
        string suite,
        DslFuzzUnit unit,
        CodeGenerationResult generated
    )
    {
        var rejected = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var diagnostic in generated.Diagnostics.Where(d =>
                d.Severity != GenerationDiagnosticSeverity.Info
            )
        )
        {
            var query = unit.Queries.FirstOrDefault(q =>
                Regex.IsMatch(
                    diagnostic.Message,
                    $@"(?<![A-Za-z0-9_]){Regex.Escape(q.Name)}(?![A-Za-z0-9_])"
                )
            );

            if (query is not null)
            {
                rejected.Add(query.Name);
            }

            // 型の検査が断ると決まっているリテラルの警告は期待どおり（記録しない）
            if (
                query is not null
                && diagnostic.Severity == GenerationDiagnosticSeverity.Warning
                && ExpectsRejection(query)
            )
            {
                continue;
            }

            ledger.Record(
                new(
                    $"{suite}-generate:{unit.Name}",
                    $"query-{diagnostic.Severity.ToString().ToLowerInvariant()}",
                    query is null ? "unattributed" : FirstKind(query)
                ),
                $"seed={unit.Seed} {query?.Name}: {(query is null ? "" : query.Text)} → {diagnostic.Message}"
            );
        }

        // 断られるはずのリテラルが通った（警告なしで生成された）
        foreach (
            var query in unit.Queries.Where(q => ExpectsRejection(q) && !rejected.Contains(q.Name))
        )
        {
            ledger.Record(
                new(
                    $"{suite}-generate:{unit.Name}",
                    "expected-rejection-missing",
                    FirstKind(query)
                ),
                $"seed={unit.Seed} {query.Name}: {query.Text}"
            );
            rejected.Add(query.Name);
        }

        return rejected;
    }

    /// <summary>コンパイラの診断を記録し、エラーの出たクエリの名前を返す</summary>
    private static HashSet<string> RecordCompileDiagnostics(
        FuzzFailureLog ledger,
        string suite,
        DslFuzzUnit unit,
        GeneratedCodeCompilationResult compiled
    )
    {
        var broken = new HashSet<string>(StringComparer.Ordinal);

        // 射影の型名を衝突させた単位は、診断が衝突の相手の型（エンティティ・リポジトリ・値オブジェクト・Task）の側にも
        // 散らばり位置でクエリへ引き当てられないので、XmlDoc の cref 以外はまとめて衝突の原因とし、単位ごと外す
        var collision = unit
            .Queries.FirstOrDefault(q => q.TypeNameCollision is not null)
            ?.TypeNameCollision;

        foreach (var diagnostic in compiled.Errors.Concat(compiled.Warnings))
        {
            var isError = diagnostic.Severity == DiagnosticSeverity.Error;
            var query = collision is null ? AttributeToQuery(diagnostic, unit) : null;
            var difference =
                diagnostic.Id == "CS1574" ? "CS1574:xmldoc-cref"
                : collision is not null ? $"projection-type-name-collision:{collision}"
                : $"{diagnostic.Id}:{Cause(diagnostic, query, unit)}";

            if (isError && query is not null)
            {
                broken.Add(query.Name);
            }

            ledger.Record(
                new(
                    $"{suite}-compile:{unit.Name}",
                    isError ? "compile-error" : "compile-warning",
                    difference
                ),
                $"seed={unit.Seed} {query?.Name}: {(query is null ? "" : query.Text)} → [{diagnostic.Id}] {diagnostic.GetMessage()}"
            );
        }

        if (collision is not null && compiled.Errors.Count > 0)
        {
            foreach (var query in unit.Queries)
            {
                broken.Add(query.Name);
            }
        }

        return broken;
    }

    /// <summary>診断の原因の名前（クエリの原子が持つ既知の原因・当たらなければ unexplained）</summary>
    private static string Cause(Diagnostic diagnostic, DslQuery? query, DslFuzzUnit unit) =>
        query is null
            ? "unattributed"
            : query
                .KnownDiagnostics(unit.ValueObjects)
                .Where(known => known.Code == diagnostic.Id)
                .Select(known => known.Cause)
                .FirstOrDefault()
                ?? "unexplained";

    /// <summary>診断の位置を囲むメソッド・型の名前から、クエリを引き当てる</summary>
    private static DslQuery? AttributeToQuery(Diagnostic diagnostic, DslFuzzUnit unit)
    {
        if (diagnostic.Location.SourceTree is not { } tree)
        {
            return null;
        }

        var node = tree.GetRoot().FindNode(diagnostic.Location.SourceSpan);

        foreach (var ancestor in node.AncestorsAndSelf())
        {
            var name = ancestor switch
            {
                MethodDeclarationSyntax method => method.Identifier.Text,
                TypeDeclarationSyntax type => type.Identifier.Text,
                // 射影の選択式は「_{メソッド名}Selector」のフィールドへ出る
                VariableDeclaratorSyntax field => field.Identifier.Text.TrimStart('_') is var text
                && text.EndsWith("Selector", StringComparison.Ordinal)
                    ? text[..^"Selector".Length]
                    : null,
                _ => null,
            };

            if (name is null)
            {
                continue;
            }

            // メソッド名はクエリ名をパスカルケースにしたもの（A1n → A1NAsync）
            var query = unit.Queries.FirstOrDefault(q =>
                string.Equals(name, q.Name + "Async", StringComparison.OrdinalIgnoreCase)
                || name == q.ResultTypeName
            );

            if (query is not null)
            {
                return query;
            }
        }

        return null;
    }

    /// <summary>型の検査が断ると決まっている原子（範囲外のリテラル・GuidKey への部分一致）を含むクエリか</summary>
    private static bool ExpectsRejection(DslQuery query) =>
        query.Atoms.Any(atom => atom.IsRejectedByTypeCheck);

    /// <summary>クエリの最初の原子の種類（生成時の拒否のキー）</summary>
    private static string FirstKind(DslQuery query) =>
        query.IsAtomQuery ? query.Atoms.First().Kind : $"composition:{query.Returns}";
}
