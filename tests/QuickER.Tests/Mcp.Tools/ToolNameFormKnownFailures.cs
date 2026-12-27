using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>示された名前で選ぶ総当たり（<see cref="ToolNameFormGrid"/>）の既知の失敗</summary>
internal static class ToolNameFormKnownFailures
{
    /// <summary>直す区切り</summary>
    private const string FixSlice = "round2-second-fixes";

    /// <summary>既知の失敗</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.DiagramEdit,
            [
                Pending(
                    "S2MH1",
                    problem =>
                        IsTakenByDefault(problem.Case.First, problem.Case.Second)
                        || IsTakenByDefault(problem.Case.Second, problem.Case.First)
                ),
                Pending(
                    "EFG-10（Include が同じ名前の別の線を入れる）",
                    problem =>
                        problem is { Tool: "set_query", Detail: "別の線を入れた" }
                        && HaveSameStoredName(problem.Case)
                ),
                Pending("S2MH3", problem => HaveSameStoredName(problem.Case)),
            ]
        );

    /// <summary>項目ごとの、夜間だけの組のうち当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> NightlySpreads { get; } =
        new Dictionary<string, string>
        {
            ["S2MH1"] = "12 組 7843d31203ae8893",
            ["S2MH3"] = "24 組 14f0bff90baa9752",
            ["EFG-10（Include が同じ名前の別の線を入れる）"] = "32 組 9ac1031ca893f5e3",
        };

    /// <summary>項目ごとの、普段の組のうち当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["S2MH1"] = "132 組 28c59700f73ff120",
            ["S2MH3"] = "488 組 dc136f5e59a78653",
            ["EFG-10（Include が同じ名前の別の線を入れる）"] = "96 組 9872122958c88c73",
        };

    /// <summary>名前の無い外部キーに DDL が付ける既定名を、論理の線が保存された名前に持つか</summary>
    private static bool IsTakenByDefault(NamedLine real, NamedLine logical) =>
        real.Kind == NamedLineKind.Real
        && NameForms.IsBlank(real.Form)
        && logical
            is {
                Kind: NamedLineKind.Logical,
                Form: NameForm.SameAsDefault or NameForm.DefaultInOtherCase
            };

    /// <summary>2 本が、同じか大文字小文字だけが違う名前を保存しているか</summary>
    private static bool HaveSameStoredName(ToolNameCase nameCase) =>
        nameCase.First.Form is NameForm.SameAsDefault or NameForm.DefaultInOtherCase
        && nameCase.Second.Form is NameForm.SameAsDefault or NameForm.DefaultInOtherCase;

    private static KnownEntry Pending(string finding, Func<ToolNameProblem, bool> matches) =>
        new(
            finding,
            KnownKind.Pending,
            FixSlice,
            null,
            ToolNameFormGrid.Scope,
            KnownMatch.Predicate,
            Predicate: failure => matches((ToolNameProblem)failure.Source!)
        );
}
