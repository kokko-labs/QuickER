using System.IO;
using QuickER.Tests.TestSupport.Engines;
using Xunit.Sdk;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// 新しい行の札と減るだけの写し（QuickER.Tests の表）：写しに無い行は札を持ち、写しは今の行から消えた Id を落とすだけで書き直す
/// </summary>
/// <remarks>
/// 札の台帳の項目の Id は、Integration から逆向きにリンクした台帳（<c>BranchAxisLedgerEntries</c>）で引く。照合の出力に
/// 「写しに無い行 N 本（台帳 M・理由 K）」と札の一覧を書く。
/// </remarks>
public sealed class RowBaselineDriftTests
{
    private static readonly string RegenerateSteps = RegenerationRequest.Command(
        ("tests/QuickER.Tests/QuickER.Tests.csproj", "RowBaselineDrift")
    );

    [Fact(
        DisplayName = "[札] QuickER.Tests の札の対象の表：写しに無い行は札を持ち、写しは消えた Id だけを落として書き直す"
    )]
    public void Baseline_MatchesTablesAndNewRowsAreTagged()
    {
        var path = Path.Combine(EngineRepository.Root(), RowBaselineTables.BaselinePath);
        var baseline = File.Exists(path)
            ? ScenarioRowBaseline.Parse(File.ReadAllText(path))
            : new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var ledger = QuickER
            .Tests.Integration.BranchAxisLedgerEntries.Items.Select(item => item.Id)
            .ToHashSet(StringComparer.Ordinal);
        var result = ScenarioRowBaseline.Check(RowBaselineTables.All(), baseline, ledger.Contains);
        TestContext.Current.TestOutputHelper?.WriteLine(result.Summary());
        var problems = result.Problems.ToList();

        try
        {
            GeneratedTextFile.Verify(
                path,
                ScenarioRowBaseline.Render(result.Kept),
                "QuickER.Tests の札の対象の表の写し",
                RegenerateSteps
            );
        }
        catch (XunitException ex)
        {
            problems.Insert(0, ex.Message);
        }

        NotGeneratedGuard.Verify("札の対象の表の写しと新しい行の札に問題がある", problems);
    }

    /// <summary>根拠の範囲の写しのリポジトリの根からの相対パス</summary>
    internal const string ScopeBaselinePath = "tests/QuickER.Tests/scope-baseline.json";

    private static readonly string ScopeRegenerateSteps = RegenerationRequest.Command(
        ("tests/QuickER.Tests/QuickER.Tests.csproj", "ScopeBaselineDrift")
    );

    /// <summary>
    /// 範囲を書いていない否定の主張（台帳と作らない形の宣言）は減るだけの写しにだけあり、写しは今も当たる行だけを残して書き直す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 写しに無い主張（新しい主張か、理由を書き直した主張）は範囲を書くまで赤。写しの行に当たる主張が無ければ赤で、書き直し
    /// （<see cref="RegenerationRequest"/>）が落とす。書き直しは行を足さず、写しのファイルが無ければ書かない。写しに無い主張の全部は
    /// テストの出力に <c>写しに無い主張: 種類 Id#指紋</c> の形で書く（初めの写しはこの出力から作る）。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "[範囲] 範囲を書いていない否定の主張は減るだけの写しにだけあり、写しは今も当たる行だけを残して書き直す"
    )]
    public void ScopeBaselineDrift_ListsOnlyUnscopedClaims()
    {
        var path = Path.Combine(EngineRepository.Root(), ScopeBaselinePath);
        var claims = EvidenceScopes.UnscopedClaims(
            QuickER.Tests.Integration.BranchAxisLedgerEntries.Items,
            QuickER.Tests.Integration.BranchAxisLedgerEntries.Areas,
            [.. NotGeneratedGuardTests.Found.Select(found => found.Declaration)]
        );

        if (!File.Exists(path))
        {
            WriteMissing(claims);
            NotGeneratedGuard.Verify(
                "根拠の範囲の写しに問題がある",
                [
                    $"写しのファイル {ScopeBaselinePath} が無い（書き直しは写しを作らない。範囲の無い主張 {claims.Count} 件）",
                ]
            );
            return;
        }

        var result = EvidenceScopes.CheckBaseline(
            claims,
            EvidenceScopes.ParseBaseline(File.ReadAllText(path))
        );
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine(
            $"範囲の無い主張 {claims.Count} 件（写しに当たる {claims.Count - result.Missing.Count} 件・写しに無い {result.Missing.Count} 件）"
        );
        WriteMissing(result.Missing);
        var problems = result.Problems.ToList();

        try
        {
            GeneratedTextFile.Verify(
                path,
                EvidenceScopes.RenderBaseline(result.Kept),
                "根拠の範囲の写し",
                ScopeRegenerateSteps
            );
        }
        catch (XunitException ex)
        {
            problems.Insert(0, ex.Message);
        }

        NotGeneratedGuard.Verify("根拠の範囲の写しに問題がある", problems);
    }

    private static void WriteMissing(IReadOnlyList<ScopeClaim> missing)
    {
        foreach (var claim in missing)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"写しに無い主張: {claim.Kind} {claim.Key}"
            );
        }
    }
}
