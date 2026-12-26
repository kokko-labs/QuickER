using System;
using System.Collections.Generic;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行：MySQL の既にある表へ足す NOT NULL の timestamp の列を、計画が外さずに名指しする
/// </summary>
/// <remarks>
/// 表に行があると、MySQL は断らずに既存の行を 0000-00-00 00:00:00 で埋める（値は列の変更の総当たりの行 <c>mysql-add-timestamp</c> が見る）。
/// 計画は行の有無を知らないので、行が無くても名指しする。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> FilledTimestampRows() =>
        [
            FilledTimestampRow(
                "add-not-null",
                "NOT NULL の列の追加は名指しする",
                (s, d) => s.Table("ft_a", S.Pk("id", X.IntType(d)), S.NotNull("at", TimeType(d))),
                named: true
            ),
            FilledTimestampRow(
                "add-not-null-digits",
                "小数秒の桁を持つ型でも名指しする",
                (s, d) =>
                    s.Table("ft_a", S.Pk("id", X.IntType(d)), S.NotNull("at", TimeType(d) + "(3)")),
                named: true,
                dialects: DialectNames.MySql
            ),
            FilledTimestampRow(
                "add-nullable",
                "NULL を許す列の追加は名指ししない",
                (s, d) => s.Table("ft_a", S.Pk("id", X.IntType(d)), S.Nullable("at", TimeType(d))),
                named: false
            ),
            FilledTimestampRow(
                "add-table",
                "新しい表の列は名指ししない（行が無い）",
                (s, d) =>
                {
                    s.Table("ft_a", S.Pk("id", X.IntType(d)));
                    s.Table("ft_new", S.Pk("id", X.IntType(d)), S.NotNull("at", TimeType(d)));
                },
                named: false
            ),
            FilledTimestampRow(
                "add-datetime",
                "行のある表では断られる datetime は、埋まる列として名指ししない",
                (s, d) => s.Table("ft_a", S.Pk("id", X.IntType(d)), S.NotNull("at", "datetime")),
                named: false,
                dialects: DialectNames.MySql
            ),
        ];

    /// <summary>NOT NULL の timestamp の列の行 1 本（DB の表 ft_a は列 id だけを持つ）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="target">図の形（方言の名前を受け取る）</param>
    /// <param name="named">MySQL の計画が列 ft_a.at を名指しするか</param>
    /// <param name="dialects">流す方言（省けば全方言）</param>
    private static ScenarioRow<SyncPlanExpectationInput> FilledTimestampRow(
        string shape,
        string description,
        Action<S, string> target,
        bool named,
        params string[] dialects
    )
    {
        var tag = RowTag.Ledger(BranchAxisLedgerEntries.AddColumnItem);

        if (dialects.Length > 0)
        {
            foreach (var dialect in AllDialects)
            {
                if (Array.IndexOf(dialects, dialect) < 0)
                {
                    tag = tag.Except(
                        dialect,
                        "MySQL の型の綴りだけの形（ほかの方言は行 plan-filled-timestamp-add-not-null が受ける）"
                    );
                }
            }
        }

        return Row(
                $"plan-filled-timestamp-{shape}",
                $"NOT NULL の timestamp の列の追加: {description}",
                dialects.Length > 0 ? dialects : AllDialects
            )
            .LiveWith(w => w.Live.Table("ft_a", S.Pk("id", X.IntType(w.Capability))))
            .TargetWith(w => target(w.Target, w.Capability))
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Excluded.Empty();

                foreach (var dialect in dialects.Length > 0 ? dialects : AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (named && dialect == DialectNames.MySql)
                            {
                                x.Warnings.Exact("AddedTimestampMayFillZeroDate(ft_a): at");
                            }
                            else
                            {
                                x.Warnings.Absent("AddedTimestampMayFillZeroDate*");
                            }
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.AfterDiff.Empty();
                })
            )
            .Tagged(tag);
    }

    /// <summary>方言の、時間帯を持たない日時の型（MySQL は timestamp）</summary>
    private static string TimeType(string dialect) =>
        dialect switch
        {
            DialectNames.SqlServer => "datetime2",
            DialectNames.PostgreSql or DialectNames.MySql => "timestamp",
            DialectNames.Oracle => "TIMESTAMP",
            DialectNames.Sqlite => "DATETIME",
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };
}
