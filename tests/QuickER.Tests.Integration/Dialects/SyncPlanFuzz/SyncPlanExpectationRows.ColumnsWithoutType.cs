using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行：図で型の無い列を書く変更を、型の無い列を作れない 4 方言の計画が外して名指しする（SQLite は作れるので流す）
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>型の無い列の台帳の項目</summary>
    private const string ColumnWithoutTypeItem = BranchAxisLedgerEntries.ColumnWithoutTypeItem;

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ColumnWithoutTypeRows() =>
        new[]
        {
            ColumnWithoutTypeRow(
                "add-column",
                "型の無い列の追加",
                (s, type) => s.Table("ct_a", S.Pk("id", type), S.Nullable("memo", "")),
                "AddColumn ct_a.memo*",
                "ColumnWithoutType(ct_a): memo"
            ),
            ColumnWithoutTypeRow(
                "add-column-blank",
                "型が空白だけの列の追加",
                (s, type) => s.Table("ct_a", S.Pk("id", type), S.Nullable("memo", "  ")),
                "AddColumn ct_a.memo*",
                "ColumnWithoutType(ct_a): memo"
            ),
            ColumnWithoutTypeRow(
                "alter-column",
                "型のある列の型を図で空にした変更",
                (s, type) => s.Table("ct_a", S.Pk("id", type), S.Nullable("note", "")),
                "AlterColumn ct_a.note*",
                "ColumnWithoutType(ct_a): note",
                liveHasNote: true
            ),
            ColumnWithoutTypeRow(
                "add-table",
                "型の無い列を持つ表の追加",
                (s, type) =>
                {
                    s.Table("ct_a", S.Pk("id", type));
                    s.Table("ct_new", S.Pk("id", type), S.Nullable("memo", ""));
                },
                "AddTable ct_new*",
                "ColumnWithoutType(ct_new): memo"
            ),
        }.SelectMany(rows => rows);

    /// <summary>
    /// 型の無い列の行の組：外して名指しする 4 方言の行（実 DB の段つき）と、流す SQLite の行。型のある表 ct_ok の追加はどの方言でも流れる
    /// </summary>
    /// <remarks>
    /// SQLite の行は計画の段だけを持つ。SQLite の取込は型の無い列を BLOB と読むので、作った後も図の空の型との差分が残り、取り込み直した差分が
    /// 空になることを見る実 DB の段に合わない。
    /// </remarks>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="target">図の形（整数の型を受け取る）</param>
    /// <param name="excluded">4 方言の計画が外す項目</param>
    /// <param name="warning">4 方言の計画の名指し</param>
    /// <param name="liveHasNote">DB の表 ct_a が整数の列 note を持つか</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ColumnWithoutTypeRow(
        string shape,
        string description,
        Action<S, string> target,
        string excluded,
        string warning,
        bool liveHasNote = false
    )
    {
        yield return Build(
                $"plan-column-without-type-{shape}",
                SequentialDropMemberColumnDialects,
                e => e.Excluded.Exact(excluded).Warnings.Exact(warning)
            )
            .OnRealDatabase(r =>
                r.Expect(e =>
                    e.Outcome.Exact("committed")
                        .After.Contains("table ct_ok")
                        .AfterDiff.Exact(excluded)
                )
            )
            .Tagged(
                RowTag
                    .Ledger(ColumnWithoutTypeItem)
                    .Except(
                        DialectNames.Sqlite,
                        $"型の無い列を作れるので計画が外さない（行 plan-column-without-type-{shape}-sqlite が受ける）"
                    )
            );

        yield return Build(
                $"plan-column-without-type-{shape}-sqlite",
                [DialectNames.Sqlite],
                e => e.Excluded.Empty().Warnings.Absent("ColumnWithoutType*")
            )
            .Tagged(
                SequentialDropMemberColumnDialects.Aggregate(
                    RowTag.Ledger(ColumnWithoutTypeItem),
                    (tag, dialect) =>
                        tag.Except(
                            dialect,
                            $"型の無い列を作れないので計画が外す（行 plan-column-without-type-{shape} が受ける）"
                        )
                )
            );

        ExpectationRow Build(
            string id,
            IReadOnlyList<string> dialects,
            Action<ExpectationBuilder> expect
        ) =>
            Row(id, $"型の無い列: {description}", [.. dialects])
                .LiveWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Live.Table(
                        "ct_a",
                        liveHasNote
                            ? [S.Pk("id", type), S.Nullable("note", type)]
                            : [S.Pk("id", type)]
                    );
                })
                .TargetWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    target(w.Target, type);
                    w.Target.Table("ct_ok", S.Pk("id", type));
                })
                .Select(X.SelectSelectable)
                .Expect(expect);
    }
}
