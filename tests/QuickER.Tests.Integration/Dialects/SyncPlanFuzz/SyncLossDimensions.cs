using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>「図に入らない物 × 流す文 × 消えうる制約」の行列の次元表と台帳の行</summary>
/// <remarks>
/// 行列は作れる組を全部流すので、次元表が見張るのは、作れない組の条件（<see cref="SyncLossMatrix.InvalidReason"/>）が水準を丸ごと消していないこと。
/// </remarks>
internal static class SyncLossDimensions
{
    /// <summary>網羅しない組の照合の範囲</summary>
    public const string Scope = "sync-loss-matrix";

    private const string Dialect = "Dialect";

    /// <summary>作れる組</summary>
    private static readonly Lazy<IReadOnlyList<IReadOnlyDictionary<string, string>>> Valid = new(
        () =>
            [.. SyncLossMatrix.Cases().Select(LevelsOf)]
    );

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.SyncPlan,
            [
                new Factor(
                    Dialect,
                    [
                        .. DialectNames
                            .All.Where(d => d != DialectNames.Sqlite)
                            .Select(d => new Level(d)),
                    ],
                    "方言（表を作り直す SQLite は、文を順に当てないので作らない）"
                ),
                new Factor(nameof(LossHidden), Levels<LossHidden>(), "DB に在って図に入らない物"),
                new Factor(
                    nameof(LossStatement),
                    Levels<LossStatement>(),
                    "制約を外している間に流す文"
                ),
                new Factor(nameof(LossVictim), Levels<LossVictim>(), "消えうる制約と外し方"),
                new Factor(nameof(LossMoveFirst), Levels<LossMoveFirst>(), "先頭へ移す文"),
            ],
            isValid: assignment =>
                Valid.Value.Any(c => assignment.All(pair => c[pair.Key] == pair.Value))
        );

    /// <summary>網羅しない組の一覧</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.SyncPlan, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.SyncPlan,
            "LossMatrix",
            "同期が途中で断られたときに消えたまま残る制約の行列（図に入らない物・流す文・消えうる制約の組を計画にし、通ると言い切れない文ごとに名指しを求める）",
            Table,
            SyncLossMatrix.Cases().Count(),
            [
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncFailureReplay.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossDimensions.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossKnownFailures.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossKnownFailures.Table.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossMatrix.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossMatrixTests.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossReplay.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncLossState.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPassingStatements.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPassingStatements.Evidence.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanLossRules.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncRestoreFileTests.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncStatementRows.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncStatementTests.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncStatementWorld.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncTypeChangeValues.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncTypeSpellings.cs",
            ],
            [
                "src/QuickER.Provider/Sync",
                "src/QuickER.Provider.MySql",
                "src/QuickER.Provider.Oracle",
            ]
        );

    /// <summary>組を 1 つ数える</summary>
    public static void Observe(CoverageCounter counter, SyncLossCase c) =>
        counter.Observe(LevelsOf(c));

    private static IReadOnlyDictionary<string, string> LevelsOf(SyncLossCase c) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Dialect] = c.Dialect,
            [nameof(LossHidden)] = c.Hidden.ToString(),
            [nameof(LossStatement)] = c.Statement.ToString(),
            [nameof(LossVictim)] = c.Victim.ToString(),
            [nameof(LossMoveFirst)] = c.MoveFirst.ToString(),
        };

    private static List<Level> Levels<T>()
        where T : struct, Enum => [.. Enum.GetNames<T>().Select(name => new Level(name))];
}
