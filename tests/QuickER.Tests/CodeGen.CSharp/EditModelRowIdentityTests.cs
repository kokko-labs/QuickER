using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>EditModel の一覧の中の行の操作が、行の等しさに依らずその行自身に当たることを、操作 × 位置 × 同じキーの行の並びの総当たりで検証するテストクラス</summary>
/// <remarks>
/// 行の等しさは利用者が partial で主キーの等しさへ変えられる。期待は手で書かず、等しさを変えていない型に同じ操作をした結果と比べる。
/// </remarks>
public sealed class EditModelRowIdentityTests(ITestOutputHelper output)
{
    /// <summary>エンジンの部分の名前</summary>
    internal const string Part = "EditModelRowIdentity";

    private const string OperationFactor = "Operation";
    private const string TargetFactor = "Target";
    private const string TwinFactor = "Twin";

    /// <summary>行のキーの並び（同じ数字は同じキー）</summary>
    private static readonly int[][] Layouts =
    [
        [1, 2, 3],
        [1, 1, 2],
        [1, 2, 1],
        [2, 1, 1],
        [1, 1, 1],
    ];

    /// <summary>次元表</summary>
    internal static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new(
                    OperationFactor,
                    [.. Operations<KeyRow>().Keys.Select(name => new Level(name))],
                    "一覧の中の行の操作"
                ),
                new(TargetFactor, [new("first"), new("middle"), new("last")], "操作する行の位置"),
                new(
                    TwinFactor,
                    [new("none"), new("before"), new("after"), new("both")],
                    "同じキーの別の行の位置"
                ),
            ],
            [new FactorGroup(OperationFactor, TargetFactor, TwinFactor)],
            levels =>
                !levels.TryGetValue(TargetFactor, out var target)
                || !levels.TryGetValue(TwinFactor, out var twin)
                || (target, twin)
                    is not (("first", "before" or "both") or ("last", "after" or "both"))
        );

    /// <summary>台帳の行</summary>
    internal static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "EditModel の一覧の中の行の操作（操作 × 位置 × 同じキーの行の並び・等しさを変えない型と比べる）",
            Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/CodeGen.CSharp/EditModelRowIdentityTests.cs",
                "tests/QuickER.Tests/CodeGen.CSharp/KnownSpread.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban",
                "src/QuickER.Runtime",
            ]
        );

    private static readonly KnownFailureSet Known = new(
        EngineIds.GeneratedRuntime,
        [
            new(
                "R2EN4（EditModel の一覧）",
                KnownKind.Pending,
                "round2-fixes",
                null,
                Part,
                KnownMatch.Predicate,
                Predicate: failure => ((Case)failure.Source!).HasTwinBefore
            ),
        ]
    );

    [Fact(
        DisplayName = "[EditModel の行] 一覧の中の行の操作は、同じキーの別の行でなく、その行自身に当たる"
    )]
    public void Operations_ActOnTheRowItself()
    {
        var coverage = new CoverageCounter(Table);
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        var failures = new List<EngineFailure>();

        foreach (var layout in Layouts)
        {
            foreach (var target in Enumerable.Range(0, layout.Length))
            {
                foreach (var operation in Operations<KeyRow>().Keys)
                {
                    var item = new Case(operation, layout, target);
                    coverage.Observe(item.Assign());
                    var expected = Run<PlainRow>(item);
                    var actual = Run<KeyRow>(item);

                    if (actual != expected)
                    {
                        var failure = new EngineFailure(
                            Part,
                            item.ToString(),
                            $"期待 {expected}・実際 {actual}",
                            Source: item
                        );
                        failures.Add(failure);
                        report.Add(failure, "このテストを流す");
                    }
                }
            }
        }

        foreach (var failure in failures)
        {
            output.WriteLine($"{failure.Signature}：{failure.Detail}");
        }

        var known = Known.Classify(failures, scope => scope == Part);
        known.AssertClean("EditModel の行の操作", report);
        KnownSpread.AssertDeclared(
            known.Matched,
            failures.ToDictionary(
                failure => failure.Signature,
                failure => default(KnownSpread).With($"{failure.Signature}|{failure.Detail}")
            ),
            new Dictionary<string, string>
            {
                ["R2EN4（EditModel の一覧）"] = "52 組 2185d11cb16e5b75",
            }
        );
        coverage
            .Report()
            .AssertGaps(CoverageGap.Set(EngineIds.GeneratedRuntime, []), Part, output: output);
    }

    /// <summary>行を並べて操作し、操作の答えと、操作の後の並びを返す</summary>
    private static string Run<TRow>(Case item)
        where TRow : EditModelBaseCore<TRow>, IRow, new()
    {
        var rows = new EditModelCollection<TRow>();

        foreach (var (key, index) in item.Layout.Select((key, index) => (key, index)))
        {
            rows.Add(new TRow { Key = key, Label = index });
        }

        var answer = Operations<TRow>()[item.Operation](rows, rows[item.Target]);
        return $"{answer} [{string.Join(' ', rows.Select(row => row.Label))}]";
    }

    private static Dictionary<
        string,
        Func<EditModelCollection<TRow>, TRow, object?>
    > Operations<TRow>()
        where TRow : EditModelBaseCore<TRow>, IRow, new() =>
        new()
        {
            [nameof(EditModelBaseCore.IndexInParent)] = (_, row) => row.IndexInParent,
            [nameof(EditModelBaseCore.IsFirstInParent)] = (_, row) => row.IsFirstInParent,
            [nameof(EditModelBaseCore.IsLastInParent)] = (_, row) => row.IsLastInParent,
            [nameof(EditModelBaseCore.GetNext)] = (_, row) => row.GetNext()?.Label,
            [nameof(EditModelBaseCore.GetPrevious)] = (_, row) => row.GetPrevious()?.Label,
            [nameof(EditModelBaseCore.RemoveFromParent)] = (_, row) => row.RemoveFromParent(),
            [nameof(EditModelBaseCore.MoveToFirst)] = (_, row) => row.MoveToFirst(),
            [nameof(EditModelBaseCore.MoveToLast)] = (_, row) => row.MoveToLast(),
            [nameof(EditModelBaseCore.MoveToNext)] = (_, row) => row.MoveToNext(),
            [nameof(EditModelBaseCore.MoveToPrevious)] = (_, row) => row.MoveToPrevious(),
            [nameof(EditModelCollection<TRow>.MoveTo)] = (rows, row) => rows.MoveTo(row, 1),
        };

    /// <summary>行の目印</summary>
    internal interface IRow
    {
        /// <summary>主キー</summary>
        int Key { get; init; }

        /// <summary>並べたときの位置（操作の後の並びを読むための目印）</summary>
        int Label { get; init; }
    }

    /// <summary>等しさを変えていない行</summary>
    internal sealed class PlainRow : EditModelBaseCore<PlainRow>, IRow
    {
        /// <inheritdoc/>
        public int Key { get; init; }

        /// <inheritdoc/>
        public int Label { get; init; }
    }

    /// <summary>主キーで等しさを決める行</summary>
    internal sealed class KeyRow : EditModelBaseCore<KeyRow>, IRow
    {
        /// <inheritdoc/>
        public int Key { get; init; }

        /// <inheritdoc/>
        public int Label { get; init; }

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is KeyRow other && other.Key == Key;

        /// <inheritdoc/>
        public override int GetHashCode() => Key;
    }

    /// <summary>総当たりの 1 組</summary>
    private sealed record Case(string Operation, int[] Layout, int Target)
    {
        /// <summary>同じキーの別の行が、操作する行より前にあるか</summary>
        public bool HasTwinBefore => Layout.Take(Target).Contains(Layout[Target]);

        private bool HasTwinAfter => Layout.Skip(Target + 1).Contains(Layout[Target]);

        public Dictionary<string, string> Assign() =>
            new()
            {
                [OperationFactor] = Operation,
                [TargetFactor] =
                    Target == 0 ? "first"
                    : Target == Layout.Length - 1 ? "last"
                    : "middle",
                [TwinFactor] = (HasTwinBefore, HasTwinAfter) switch
                {
                    (true, true) => "both",
                    (true, false) => "before",
                    (false, true) => "after",
                    _ => "none",
                },
            };

        public override string ToString() =>
            $"{Operation} キー={string.Join(',', Layout)} 行={Target}";
    }
}
