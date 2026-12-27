using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>形式と図のファイルの名前の形の総当たり（<see cref="FormatNameFormGrid"/>）の既知の失敗</summary>
internal static class FormatNameFormKnownFailures
{
    /// <summary>直す区切り</summary>
    private const string FixSlice = "round2-second-fixes";

    /// <summary>既知の失敗</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.FormatRoundTrip,
            [
                // 書いたファイルを読み戻せない（出力が断るか、名前の無い行として読むと決めて直す）
                new KnownEntry(
                    "EFG-11（名前の無い表・列を書いた DBML と Excel を取込が断る）",
                    KnownKind.Pending,
                    FixSlice,
                    null,
                    FormatNameFormGrid.Scope,
                    KnownMatch.Predicate,
                    Predicate: failure =>
                        failure.Source
                            is FormatNameFormProblem { Case.Format: "Dbml" or "Excel" } problem
                        && NameForms.IsBlank(problem.Case.Form)
                        && problem.Detail.StartsWith(
                            "自分の出力を取込が断った",
                            StringComparison.Ordinal
                        )
                ),
            ]
        );

    /// <summary>項目ごとの、当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["EFG-11（名前の無い表・列を書いた DBML と Excel を取込が断る）"] =
                "10 組 3aa37ae07962f925",
        };
}
