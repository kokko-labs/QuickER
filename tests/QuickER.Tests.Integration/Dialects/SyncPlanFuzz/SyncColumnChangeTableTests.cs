using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>列の変更の総当たりの行の宣言の照合（DB に触れない・Docker なしで流れる）</summary>
public sealed class SyncColumnChangeTableTests(ITestOutputHelper output)
{
    /// <summary>行を作らない型（方言・型の名前 → 理由）</summary>
    private static readonly IReadOnlyDictionary<(string Dialect, string Type), string> NotCovered =
        Declined(
                DialectNames.MySql,
                "MySQL が別の名前へ直して覚える型の別名。DB の列の型として取り込まれないので、列を変える前の型にならない",
                "integer",
                "numeric",
                "dec",
                "fixed",
                "double precision",
                "real",
                "float4",
                "float8",
                "bool",
                "boolean",
                "int1",
                "int2",
                "int3",
                "int4",
                "int8",
                "middleint",
                "character",
                "char varying",
                "character varying",
                "varcharacter",
                "char binary",
                "char byte",
                "nchar",
                "nchar varchar",
                "nchar varying",
                "nvarchar",
                "national char",
                "national char varying",
                "national character",
                "national character varying",
                "national varcharacter",
                "long",
                "long varchar",
                "long varcharacter",
                "long char varying",
                "long varbinary"
            )
            .Concat(
                Declined(
                    DialectNames.Oracle,
                    "Oracle が別の名前へ直して覚える型の別名。DB の列の型として取り込まれないので、列を変える前の型にならない",
                    "int",
                    "smallint",
                    "dec",
                    "decimal",
                    "numeric",
                    "real",
                    "double precision",
                    "varchar",
                    "char varying",
                    "character",
                    "character varying",
                    "nchar varying",
                    "national char",
                    "national char varying",
                    "national character",
                    "national character varying",
                    "long varchar"
                )
            )
            .Concat(
                Declined(
                    DialectNames.Oracle,
                    "Oracle Spatial の型。テストのコンテナの slim のイメージは Oracle Spatial を持たない",
                    "sdo_geometry",
                    "\"mdsys\".\"sdo_geometry\""
                )
            )
            .Concat(Declined(DialectNames.MySql, NoSuchType, "no_such_type"))
            .Concat(Declined(DialectNames.Oracle, NoSuchType, "no_such_type"))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

    /// <summary>型の表が、知らない型の扱いを確かめるための名前の理由</summary>
    private const string NoSuchType =
        "どの DB にも無い名前。型の表が、知らない型の扱いを確かめるために持つ";

    /// <summary>作らない型を、同じ理由でまとめて宣言する</summary>
    private static IEnumerable<KeyValuePair<(string Dialect, string Type), string>> Declined(
        string dialect,
        string reason,
        params string[] types
    ) => types.Select(type => KeyValuePair.Create((dialect, type), reason));

    [Fact(DisplayName = "[列の変更の総当たり] 網羅しない組は、宣言した一覧とちょうど一致する")]
    public void Coverage_MatchesDeclaredGaps()
    {
        var counter = new CoverageCounter(SyncColumnChangeDimensions.Table);

        foreach (var row in SyncColumnChangeRows.Table)
        {
            SyncColumnChangeDimensions.Observe(counter, row.Input);
        }

        var report = counter.Report();
        report.WriteSummary(output);
        report.AssertGaps(
            SyncColumnChangeDimensions.Gaps,
            SyncColumnChangeDimensions.Scope,
            output: output
        );
    }

    [Fact(
        DisplayName = "[列の変更の総当たり] 方言の型の表に出る型は、行があるか、作らない理由があるかのちょうど一方"
    )]
    public void Types_AreCoveredOrDeclined()
    {
        var problems = new List<string>();

        foreach (var dialect in new[] { DialectNames.MySql, DialectNames.Oracle })
        {
            var covered = SyncColumnChangeRows
                .For(dialect)
                .SelectMany(row => new[] { row.From, row.To })
                .Where(type => type.Length > 0)
                .Select(SyncColumnChangeRows.TypeName)
                .ToHashSet(StringComparer.Ordinal);
            var known = TableTypeNames(dialect);
            var declined = NotCovered
                .Keys.Where(key => key.Dialect == dialect)
                .Select(key => key.Type)
                .ToHashSet(StringComparer.Ordinal);

            problems.AddRange(
                known
                    .Where(type => !covered.Contains(type) && !declined.Contains(type))
                    .Select(type => $"{dialect} {type}: 行も、作らない理由も無い")
            );
            problems.AddRange(
                declined
                    .Where(covered.Contains)
                    .Select(type => $"{dialect} {type}: 行があるのに、作らない型に載っている")
            );
            problems.AddRange(
                declined
                    .Where(type => !known.Contains(type))
                    .Select(type => $"{dialect} {type}: 方言の型の表に無い")
            );
        }

        NotGeneratedGuard.Verify("列の変更の総当たりの行の宣言が食い違う", problems);
    }

    [Fact(DisplayName = "[列の変更の総当たり] 行の宣言は、変え方と結果に合う欄だけを持つ")]
    public void Rows_AreWellFormed()
    {
        var problems = new List<string>();

        foreach (var row in SyncColumnChangeRows.Table.Select(r => r.Input))
        {
            Check(row, (row.Change == ColumnChange.Add) == (row.From.Length == 0), "DB の列の型");
            Check(row, (row.Outcome == ColumnOutcome.Refused) == (row.Error is not null), "エラー");
            Check(
                row,
                (row.Data == ColumnData.None) == (row.Values.Count == 0) || row.BrokenStatement,
                "行の値"
            );
            Check(
                row,
                row.Data != ColumnData.DoesNotFit || row.Outcome == ColumnOutcome.Refused,
                "入らない値の結果"
            );
        }

        NotGeneratedGuard.Verify("列の変更の総当たりの行の宣言が食い違う", problems);

        void Check(SyncColumnChangeRow row, bool ok, string what)
        {
            if (!ok)
            {
                problems.Add($"{row.Id}: {what}が、変え方か結果に合わない");
            }
        }
    }

    /// <summary>方言の型の表の、表記を入力にする行に出る型の名前</summary>
    private static HashSet<string> TableTypeNames(string dialect) =>
        [
            .. DialectTypeRows
                .Table.Select(row => row.Input)
                .Where(input =>
                    input.Facet
                        is DialectTypeFacets.Parse
                            or DialectTypeFacets.Map
                            or DialectTypeFacets.Normalize
                            or DialectTypeFacets.RoundTripText
                    && input.Expected.ContainsKey(dialect)
                )
                .Select(input => input.Input)
                .OfType<string>()
                .Select(SyncColumnChangeRows.TypeName)
                .Where(name => name.Length > 0),
        ];
}
