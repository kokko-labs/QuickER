using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>グラフ保存の書く順の総当たりの次元表と台帳の行</summary>
internal static class GraphSaveOrderGridDimensions
{
    /// <summary>エンジンの部分の名前</summary>
    public const string Part = "GraphSaveOrder";

    private const string RuleFactor = "Rule";
    private const string TakerFactor = "Taker";
    private const string LeavingFactor = "Leaving";
    private const string PlaceFactor = "LeavingPlace";
    private const string DeletedFactor = "Deleted";
    private const string LinkFactor = "Link";
    private const string None = "none";
    private const string BelowTaker = "below-taker";
    private const string TakerItself = "taker-itself";

    /// <summary>次元表（外部キーの規則 × 消す行の名前を取る行の操作 × 消す行から離れる行の数は 3 因子の組まで網羅する）</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new(
                    RuleFactor,
                    [.. Enum.GetNames<GridForeignKeyRule>().Select(name => new Level(name))],
                    "参照先の行を消したときの外部キーの規則"
                ),
                new(
                    TakerFactor,
                    [new(None), new(nameof(RowState.Added)), new(nameof(RowState.Updated))],
                    "消す行の名前を取る行の操作（先の行）"
                ),
                new(
                    LeavingFactor,
                    [new("0"), new("1"), new("2+")],
                    "保存先で消す行を指していて、保存の後は指さない行の数"
                ),
                new(
                    PlaceFactor,
                    [new(None), new(BelowTaker), new(TakerItself), new("elsewhere")],
                    "離れる行（先の行）の置き場所"
                ),
                new(DeletedFactor, [new("0"), new("1"), new("2+")], "消す行の数"),
                new(
                    LinkFactor,
                    [new(None), new("kept"), new("changed")],
                    "グラフの親でない外部キー（変えない・変える）"
                ),
            ],
            [new FactorGroup(RuleFactor, TakerFactor, LeavingFactor)],
            IsValid
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "グラフ保存の書く順（行の操作 × 親と元の親 × 名前の受け渡し × 外部キーの規則・判定役は小さい店と全部の並び）",
            Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridBackendTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridBackends.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridSiblings.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridDeepBulk.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridRingTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveCodeGrid.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveCodeGridTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGrid.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridCauses.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridDimensions.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/GraphSaveOrderGridNotGenerated.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban",
                "src/QuickER.Runtime",
            ]
        );

    /// <summary>組の割り当て（外部キーの規則は、呼び出し側が <see cref="WithRule"/> で足す）</summary>
    public static IReadOnlyDictionary<string, string> Assign(GridCase gridCase)
    {
        var rows = Enumerable.Range(0, gridCase.Rows.Count).ToArray();
        var deleted = rows.Where(row => gridCase.StatementOf(row) == GridStatement.Delete)
            .ToArray();
        var takers = rows.Where(row => GridCauses.TakesDeletedName(gridCase, row)).ToArray();
        var leaving = rows.Where(row =>
                deleted.Any(other => GridCauses.Leaves(gridCase, row, other))
            )
            .ToArray();
        var link = gridCase.Rows.FirstOrDefault(row => row.Link >= 0 || row.StoredLink >= 0);
        return new Dictionary<string, string>
        {
            [TakerFactor] = takers.Length == 0 ? None : gridCase.Rows[takers[0]].State.ToString(),
            [LeavingFactor] = Count(leaving.Length),
            [PlaceFactor] =
                leaving.Length == 0 ? None
                : takers.Contains(leaving[0]) ? TakerItself
                : GridCauses.IsAtOrBelowTaker(gridCase, leaving[0]) ? BelowTaker
                : "elsewhere",
            [DeletedFactor] = Count(deleted.Length),
            [LinkFactor] =
                link is null ? None
                : link.Link == link.StoredLink ? "kept"
                : "changed",
        };
    }

    /// <summary>割り当てに外部キーの規則を足す</summary>
    public static IReadOnlyDictionary<string, string> WithRule(
        IReadOnlyDictionary<string, string> levels,
        GridForeignKeyRule rule
    ) => new Dictionary<string, string>(levels) { [RuleFactor] = rule.ToString() };

    private static string Count(int count) =>
        count >= 2 ? "2+"
        : count == 0 ? "0"
        : "1";

    private static bool IsValid(IReadOnlyDictionary<string, string> levels)
    {
        var taker = levels.GetValueOrDefault(TakerFactor);
        var leaving = levels.GetValueOrDefault(LeavingFactor);
        var place = levels.GetValueOrDefault(PlaceFactor);
        var deleted = levels.GetValueOrDefault(DeletedFactor);

        // 離れる行が無ければ置き場所も無い（逆も同じ）
        if (leaving is not null && place is not null && (leaving == "0") != (place == None))
        {
            return false;
        }

        // 消す行が無ければ、その名前を取る行も、そこから離れる行も無い
        if (
            deleted == "0"
            && (
                taker is not (null or None)
                || leaving is not (null or "0")
                || place is not (null or None)
            )
        )
        {
            return false;
        }

        // 取る行が無ければ、その下も、それ自身も無い
        return !(taker == None && place is BelowTaker or TakerItself);
    }
}
