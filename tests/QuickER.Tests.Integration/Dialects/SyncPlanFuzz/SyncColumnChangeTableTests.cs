using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Provider;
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
                "long varbinary",
                "serial",
                "geometrycollection",
                "varchar byte",
                "tinytext byte",
                "text byte",
                "mediumtext byte",
                "longtext byte",
                "long byte",
                "character byte",
                "varcharacter byte"
            )
            .Concat(
                Declined(
                    DialectNames.MySql,
                    "MySQL が構文エラーで断る綴り。列の型にならない",
                    "nchar byte",
                    "nvarchar byte"
                )
            )
            .Concat(
                Declined(
                    DialectNames.MySql,
                    "空間の型の 1 つ。同じ枝（どの空間の型も geometry に入る）を point の行が受け持つ",
                    "geomcollection"
                )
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

    /// <summary>どの値も入ると言い切れる変え方の行を持たない型（方言・型の名前 → 理由）</summary>
    private static readonly IReadOnlyDictionary<(string Dialect, string Type), string> NeverWidens =
        Declined(
                DialectNames.MySql,
                "いちばん広い型で、同じ種類に広げる先が無い",
                "bigint",
                "longtext",
                "longblob",
                "geometry"
            )
            .Concat(
                Declined(DialectNames.MySql, "桁も長さも持たず、同じ種類に広げる先が無い", "year")
            )
            .Concat(
                Declined(
                    DialectNames.MySql,
                    "使えない日付 0000-00-00 を持つ列は、桁を増やすだけの変更も断られる",
                    "date",
                    "datetime",
                    "timestamp"
                )
            )
            .Concat(
                Declined(
                    DialectNames.MySql,
                    "取込は varchar と読むので、変える前の型にならない",
                    "national varchar"
                )
            )
            .Concat(
                Declined(
                    DialectNames.Oracle,
                    "種類の違う型への変更は、行があるだけで断られる（ORA-01439）",
                    "binary_float",
                    "binary_double"
                )
            )
            .Concat(
                Declined(
                    DialectNames.Oracle,
                    "LOB と XMLTYPE は、型を書いた MODIFY が行の有無に依らず断られる",
                    "clob",
                    "nclob",
                    "blob",
                    "bfile",
                    "xmltype"
                )
            )
            .Concat(
                Declined(
                    DialectNames.Oracle,
                    "行の住所で、長さを伸ばす変更は測っていないので言い切らない",
                    "rowid",
                    "urowid"
                )
            )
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

    [Fact(
        DisplayName = "[列の変更の総当たり] 行のある型は、どの値も入る変え方の行（値つき）か、広げる先の無い理由のちょうど一方を持つ"
    )]
    public void Types_DeclareWhetherTheyWiden()
    {
        var problems = new List<string>();

        foreach (var dialect in new[] { DialectNames.MySql, DialectNames.Oracle })
        {
            var rows = SyncColumnChangeRows.For(dialect).ToList();
            var types = rows.SelectMany(row => new[] { row.From, row.To })
                .Where(type => type.Length > 0)
                .Select(SyncColumnChangeRows.TypeName)
                .ToHashSet(StringComparer.Ordinal);
            var widened = rows.Where(row => row.AcceptsEveryValue && row.Values.Count > 0)
                .Select(row => SyncColumnChangeRows.TypeName(row.From))
                .ToHashSet(StringComparer.Ordinal);
            var never = NeverWidens
                .Keys.Where(key => key.Dialect == dialect)
                .Select(key => key.Type)
                .ToHashSet(StringComparer.Ordinal);

            problems.AddRange(
                types
                    .Where(type => !widened.Contains(type) && !never.Contains(type))
                    .Select(type => $"{dialect} {type}: 広げる行も、広げる先の無い理由も無い")
            );
            problems.AddRange(
                never
                    .Where(type => widened.Contains(type) || !types.Contains(type))
                    .Select(type =>
                        $"{dialect} {type}: 広げる先の無い型に載っているが、広げる行があるか、どの行にも無い"
                    )
            );
        }

        NotGeneratedGuard.Verify("型を広げるかの答えが食い違う", problems);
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

    /// <remarks>
    /// 通らない型の行は、同期スクリプトを組む所で例外になり、DB の答えを見ないまま終わる。スクリプトを組むのは実 DB の段だけなので、
    /// ここで見ないと Docker の無い実行では分からない。
    /// </remarks>
    [Fact(
        DisplayName = "[列の変更の総当たり] 行の型は、前も後も、その方言の型の書き方の判定を通る"
    )]
    public void Types_PassTheSpellingCheck()
    {
        var problems = SyncColumnChangeRows
            .Table.Select(r => r.Input)
            .SelectMany(row =>
                new[] { row.From, row.To }
                    .Where(type => !SqlTypeText.IsSafe(type, row.Dialect))
                    .Select(type => $"{row.Id}: 「{type}」が、型の書き方の判定を通らない")
            )
            .ToList();

        NotGeneratedGuard.Verify(
            "列の変更の総当たりの行の型が、同期スクリプトに書けない",
            problems
        );
    }

    [Fact(
        DisplayName = "[列の変更の総当たり] 型の変更が既存の行で断られうるかの宣言は、DB が断った変更を必ず数え、どの値も入る変更を数えない"
    )]
    public void NarrowsType_FollowsTheMeasuredAnswers()
    {
        var problems = new List<string>();
        var checkedRows = new Dictionary<(string Dialect, bool Refusable), int>();
        var dialects = Dialects();

        foreach (var dialect in dialects)
        {
            var capabilities = dialect.Provider.GetSyncCapabilities(null);

            foreach (var row in SyncColumnChangeRows.For(dialect.Name))
            {
                if (row.DeclaredRefusable is not { } expected)
                {
                    continue;
                }

                checkedRows[(row.Dialect, expected)] =
                    checkedRows.GetValueOrDefault((row.Dialect, expected)) + 1;

                if (capabilities.NarrowsType(row.From, row.To) != expected)
                {
                    problems.Add(
                        $"{row.Id} ({row.From} -> {row.To}): the declaration answers {!expected}, the database says {expected}"
                    );
                }
            }
        }

        foreach (var (key, count) in checkedRows)
        {
            output.WriteLine($"{key.Dialect} refusable={key.Refusable}: {count} 行");
        }

        // 照らさない行は、宣言の誤りが赤にならないので、数と名前を出す
        foreach (
            var group in dialects
                .SelectMany(dialect => SyncColumnChangeRows.For(dialect.Name))
                .Where(row => row.DeclaredRefusable is null)
                .GroupBy(row => (row.Dialect, row.UnjudgedReason))
        )
        {
            output.WriteLine(
                $"{group.Key.Dialect} not judged: {group.Count()} 行 {group.Key.UnjudgedReason}: {string.Join(", ", group.Select(row => row.Id))}"
            );
        }

        checkedRows.Should().HaveCount(dialects.Count * 2, "どの方言も、両向きの行を持つ");
        NotGeneratedGuard.Verify("型の変更の宣言が、行に書いた実 DB の答えと食い違う", problems);
    }

    [Fact(
        DisplayName = "[列の変更の総当たり] 流す前の知らせは、どの行の変更でも、その前後で外す外部キーを名指しする"
    )]
    public void Notice_NamesTheForeignKeyAroundEveryChange()
    {
        var problems = new List<string>();

        foreach (var dialect in Dialects())
        {
            var count = 0;

            // 外部キーを付け直さない行も、付け直す同期に置いて見る
            foreach (var row in SyncColumnChangeRows.For(dialect.Name))
            {
                count++;
                var noticed = NoticedConstraints(dialect, row with { RebuildsForeignKey = true });

                if (!noticed.Contains(SyncColumnChangeCase.ForeignKey))
                {
                    problems.Add(
                        $"{row.Id}: the notice does not name {SyncColumnChangeCase.ForeignKey}, got [{string.Join(" | ", noticed)}]"
                    );
                }
            }

            output.WriteLine($"{dialect.Name}: {count} 行");
            count.Should().BePositive(dialect.Name);
        }

        NotGeneratedGuard.Verify("流す前の知らせが、外す外部キーを名指ししない", problems);
    }

    /// <summary>DDL を文ごとに確定する方言</summary>
    private static IReadOnlyList<SyncPlanFuzzDialect> Dialects() =>
        [new MySqlSyncPlanFuzzDialect(null!), new OracleSyncPlanFuzzDialect(null!)];

    /// <summary>行の変更と外部キーの付け直しを一緒に選んだ計画の、流す前の知らせが名指しする制約の名前</summary>
    private static List<string> NoticedConstraints(
        SyncPlanFuzzDialect dialect,
        SyncColumnChangeRow row
    )
    {
        var capabilities = dialect.Provider.GetSyncCapabilities(null);
        var testCase = new SyncColumnChangeCase(row, dialect);
        var (live, target) = (testCase.BuildLiveDiagram(), testCase.BuildLiveDiagram());
        testCase.Mutate(target.Entities, target.Relationships, new FuzzLiveSchema());
        var diff = new SchemaDiffService().Compute(
            live.Entities,
            live.Relationships,
            target.Entities,
            target.Relationships,
            capabilities,
            []
        );
        testCase.Select(diff.Items);

        var plan = new SyncPlanner().BuildPlan(
            diff.Items.Where(item => item.IsSelected),
            capabilities,
            new SyncPlanContext
            {
                LiveEntities = live.Entities,
                LiveRelationships = live.Relationships,
            }
        );

        return
        [
            .. SyncDetachNoticeText
                .Of(
                    plan,
                    SyncDetachNoticeText.ImportOf(dialect.Name, live.Entities, live.Relationships),
                    capabilities
                )
                .Select(drop => SyncDetachNoticeText.NameOf(drop.Constraint)),
        ];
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
