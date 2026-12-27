using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Provider;

/// <summary>名前の形の総当たり（<see cref="BlankNameGrid"/>）の既知の失敗</summary>
/// <remarks>直す区切りは、直した形を同期の期待の行（SyncPlanFuzz）へも移す。</remarks>
internal static class BlankNameKnownFailures
{
    /// <summary>直す区切り</summary>
    private const string FixSlice = "round2-second-fixes";

    /// <summary>既知の失敗</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.Dialect,
            [
                Pending("S2DD4（DDL）", blankCase => blankCase.Entry == BlankNameEntry.Ddl),
                Pending("S2DD4（同期）", blankCase => blankCase.Entry != BlankNameEntry.Ddl),
            ]
        );

    /// <summary>項目ごとの、当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["S2DD4（DDL）"] = "44 組 8c340df50c85db2b",
            ["S2DD4（同期）"] = "240 組 d1d77db1bd9b7b16",
        };

    /// <summary>名前の無い表・列が、断りも名指しもなく空の識別子で SQL に出る組</summary>
    private static KnownEntry Pending(string finding, Func<BlankNameCase, bool> matches) =>
        new(
            finding,
            KnownKind.Pending,
            FixSlice,
            null,
            BlankNameGrid.Scope,
            KnownMatch.Predicate,
            Predicate: failure =>
                failure.Source is BlankNameProblem { Detail: "空の識別子を SQL に書いた" } problem
                && NameForms.IsBlank(problem.Case.Form)
                && !BlankNameGrid.IsConstraint(problem.Case.Subject)
                && matches(problem.Case)
        );
}
