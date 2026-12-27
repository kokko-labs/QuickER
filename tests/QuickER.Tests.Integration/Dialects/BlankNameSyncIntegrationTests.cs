using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.Integration.Dialects.SyncPlanFuzz;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>名前の無い表と列を持つ図の同期が、断られても DB の物を減らさないことを実 DB で検証する共通基底</summary>
/// <remarks>
/// <para>
/// 図と組は空の名前の総当たり（<see cref="BlankNameGrid"/>）と同じ物を使い、DB の図を作ってから同期の先の図へ同期する。
/// 期待：同期が通るか、計画が断る。同期を DB が断ったら、同期の前に在った表・列・主キー・一意制約・外部キーが全部残り、受けたら、そのうち
/// 同期の先の図にも在る物が全部残る。ふつうの名前の組は必ず通り、
/// 取り込み直した差分が空になる（組の図が正しいことの確かめ）。
/// </para>
/// <para>
/// スキーマで修飾した表の組は流さない（スキーマを別に作る前提が要り、空の識別子を書くことは総当たりが確かめる）。
/// SQLite は総当たりが実ファイルで流す。
/// </para>
/// </remarks>
public abstract class BlankNameSyncTestsBase(ITestOutputHelper output)
{
    /// <summary>既知の失敗の範囲</summary>
    public const string Scope = "blank-name-sync";

    /// <summary>方言ごとに流す組の数（表は 3 つの形 × 付け直す物 4 つ、列と主キーの列はさらに 2 つの入口）</summary>
    private const int CasesPerDialect = 60;

    /// <summary>方言と DB</summary>
    private protected abstract SyncPlanFuzzDialect Dialect { get; }

    /// <summary>DB が使えるか（Docker の無い環境では false）</summary>
    protected abstract bool IsAvailable { get; }

    /// <summary>使えないときの理由</summary>
    protected abstract string UnavailableReason { get; }

    [Fact(
        DisplayName = "[Integration] 名前の無い表と列を持つ図の同期は、通るか、断られても DB の制約・表・列を減らさない"
    )]
    public async Task RefusedSync_KeepsWhatTheDatabaseHad()
    {
        Assert.SkipUnless(IsAvailable, UnavailableReason);

        var ct = TestContext.Current.CancellationToken;
        var report = new EngineReport(EngineIds.Dialect);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var cases = BlankNameGrid
            .All()
            .Where(c =>
                c.Dialect == Dialect.Name
                && c.Entry != BlankNameEntry.Ddl
                && c.Subject
                    is BlankNameSubject.Table
                        or BlankNameSubject.Column
                        or BlankNameSubject.KeyColumn
            )
            .ToList();

        foreach (var blankCase in cases)
        {
            if (await RunAsync(blankCase, ct) is not { } problem)
            {
                continue;
            }

            var failure = new EngineFailure(
                Scope,
                blankCase.ToString(),
                $"{blankCase} ｜ {problem}",
                Source: new BlankNameProblem(blankCase, problem)
            );
            output.WriteLine(failure.Detail);
            failures.Add(failure);
            spreads.Add(failure.Signature, default(KnownSpread).With(failure.Detail));
            report.Add(failure, "同じテストを流す（決定的）");
        }

        output.WriteLine($"{Dialect.Name}：{cases.Count} 組");
        CoverageGuard.AtLeast($"{Dialect.Name}: 流した組", cases.Count, CasesPerDialect);
        var known = BlankNameSyncKnownFailures
            .For(Dialect.Name)
            .Classify(failures, scope => scope == Scope);
        known.AssertClean("名前の無い表と列の同期", report);
        KnownSpread.AssertDeclared(
            known.Matched,
            spreads,
            BlankNameSyncKnownFailures.SpreadsOf(Dialect.Name)
        );
    }

    /// <summary>1 組を流し、食い違い（無ければ null）を返す</summary>
    private async Task<string?> RunAsync(BlankNameCase blankCase, CancellationToken ct)
    {
        var provider = Dialect.Provider;
        var (live, target) = BlankNameGrid.Diagrams(blankCase);
        await Dialect.ResetAsync(ct);

        var setup = await provider.SyncExecutor.ExecuteAsync(
            Dialect.Settings,
            provider.DdlGenerator.Build(live),
            ct
        );

        if (!setup.Committed)
        {
            return $"前提の図を作れない：{setup.Error}";
        }

        var before = await ImportAsync(ct);
        var missing = BlankNameGrid.LostThings(live, null, before);

        if (missing.Count > 0)
        {
            return $"前提の図が DB にそろわない：{string.Join("・", missing)}";
        }

        string script;

        try
        {
            script = BlankNameGrid.Produce(provider, blankCase.Entry, before, target).Sql;
        }
        catch (InvalidOperationException) when (NameForms.IsBlank(blankCase.Form))
        {
            return null;
        }

        if (BlankNameGrid.MissesRebuild(blankCase, script))
        {
            return "付け直しの組なのに、付け直す物を外していない";
        }

        var result = await provider.SyncExecutor.ExecuteAsync(Dialect.Settings, script, ct);
        var after = await ImportAsync(ct);

        if (!result.Committed)
        {
            output.WriteLine($"{blankCase} ｜ {result.Error}");
            var lost = BlankNameGrid.LostThings(before, null, after);

            return lost.Count > 0 ? $"DB が断り、消えたまま残った：{string.Join("・", lost)}"
                : NameForms.IsBlank(blankCase.Form) ? "DB が断った（在った物は残った）"
                : $"ふつうの名前の同期を DB が断った：{result.Error}";
        }

        var dropped = BlankNameGrid.LostThings(before, target, after);

        if (dropped.Count > 0)
        {
            return $"DB が受け、残るはずの物が消えた：{string.Join("・", dropped)}";
        }

        if (NameForms.IsBlank(blankCase.Form))
        {
            output.WriteLine($"{blankCase} ｜ DB が受けた（在った物は残った）");
            return null;
        }

        var left = new SchemaDiffService().Compute(
            after.Entities,
            after.Relationships,
            target.Entities,
            target.Relationships,
            provider.SyncCapabilities
        );

        return left.Items.Count == 0
            ? null
            : $"取り込み直しても差分が残った：{string.Join("・", left.Items.Select(item => item.Kind).Distinct().Order())}";
    }

    /// <summary>DB の図を取り込む</summary>
    private async Task<ErDiagram> ImportAsync(CancellationToken ct)
    {
        var schema = await Dialect.Provider.SchemaImporter.ImportAsync(
            Dialect.ImportConnectionString,
            DbCommands.DefaultTimeoutSeconds,
            ct
        );

        return new ErDiagram
        {
            TargetDbms = Dialect.Name,
            Entities = [.. schema.Entities],
            Relationships = [.. schema.Relationships],
        };
    }
}

/// <summary>名前の無い表と列の同期（SQL Server）</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerSecondContainerCollection.Name)]
public sealed class SqlServerBlankNameSyncTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
) : BlankNameSyncTestsBase(output)
{
    private protected override SyncPlanFuzzDialect Dialect { get; } =
        new SqlServerSyncPlanFuzzDialect(fixture);

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;
}

/// <summary>名前の無い表と列の同期（PostgreSQL）</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(PostgreSqlContainerCollection.Name)]
public sealed class PostgreSqlBlankNameSyncTests(
    PostgreSqlContainerFixture fixture,
    ITestOutputHelper output
) : BlankNameSyncTestsBase(output)
{
    private protected override SyncPlanFuzzDialect Dialect { get; } =
        new PostgreSqlSyncPlanFuzzDialect(fixture);

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;
}

/// <summary>名前の無い表と列の同期（MySQL）</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(MySqlContainerCollection.Name)]
public sealed class MySqlBlankNameSyncTests(MySqlContainerFixture fixture, ITestOutputHelper output)
    : BlankNameSyncTestsBase(output)
{
    private protected override SyncPlanFuzzDialect Dialect { get; } =
        new MySqlSyncPlanFuzzDialect(fixture);

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;
}

/// <summary>名前の無い表と列の同期（Oracle）</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(OracleContainerCollection.Name)]
public sealed class OracleBlankNameSyncTests(
    OracleContainerFixture fixture,
    ITestOutputHelper output
) : BlankNameSyncTestsBase(output)
{
    private protected override SyncPlanFuzzDialect Dialect { get; } =
        new OracleSyncPlanFuzzDialect(fixture);

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;
}
