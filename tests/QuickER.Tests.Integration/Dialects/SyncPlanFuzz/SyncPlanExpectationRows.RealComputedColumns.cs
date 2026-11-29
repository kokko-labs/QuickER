using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計算列（生成列）のある表の同期の、計画の段と実 DB の段の期待の行（計算列を新しい主キーへ入れる主キーの変更・計算列が読む列の削除）
/// </summary>
/// <remarks>
/// 図は計算列の式を持たないので、DB 側の図は計算列の印（<see cref="Column.IsComputed"/>）を持つ列で組み、実 DB の段は DDL の後に表を生の SQL で
/// 作り直して式を持たせる（取込は式を持ち帰らず、図と同じ形になる）。網と実 DB で同じ計画を作る。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>実 DB の段：計算列のある表の同期（方言をまたぐ行の数に足す）</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealComputedColumnRows() =>
        [.. ComputedPrimaryKeyRows(), .. ComputedSourceDropRows()];

    /// <summary>
    /// 計算列を新しい主キーへ入れる主キーの変更を DB が断る方言（形ごと）。MySQL は図が仮想と永続を見分けないので、どの形も保守側に外す
    /// </summary>
    private static Dictionary<string, string[]> ComputedPrimaryKeyRefusing =>
        new(StringComparer.Ordinal)
        {
            // SQL Server は NULL 許容の計算列を主キーにできない（8111・暗黙の NOT NULL 化の ALTER COLUMN は 4928）。MySQL は仮想列を断る（3106）。
            // Oracle は仮想列でも受ける。SQLite の再構築は生成列を普通の列として作り直す（式を落とす警告）ので断られない
            ["nullable-virtual"] = [DialectNames.SqlServer, DialectNames.MySql],
            // PostgreSQL の STORED は NOT NULL にしてから主キーにできる。MySQL の STORED は受けるが、図が仮想と見分けないので外す
            ["nullable-stored"] = [DialectNames.SqlServer, DialectNames.MySql],
            // SQL Server の NOT NULL の永続化計算列は主キーにできる
            ["not-null-stored"] = [DialectNames.MySql],
            // SQL Server は決定的な式の NOT NULL の非永続の計算列（is_nullable=0）を主キーにできる。MySQL は NOT NULL でも仮想列を断る（3106）。
            // Oracle は仮想列でも受ける。PostgreSQL 16 は非永続の生成列を作れない
            ["not-null-virtual"] = [DialectNames.MySql],
        };

    /// <summary>
    /// 計算列 calc を新しい主キー (id, calc) へ入れる主キーの変更だけを選ぶ行（4 回目の効果測定の 4PB1）。形の水準は計算列の形
    /// （NULL 許容の非永続・NULL 許容の永続・NOT NULL の永続・NOT NULL の非永続）で、方言が作れない形は札で外す
    /// </summary>
    /// <remarks>
    /// DB が断る方言（宣言 <see cref="SyncDialectCapabilities.ComputedColumnInPrimaryKey"/>）では、計画が主キーの変更を外して
    /// <see cref="SyncPlanWarningKind.PrimaryKeyOnComputedColumn"/> で名指しする（DB は変わらない）。DB が受ける方言（PostgreSQL・Oracle と SQL Server の NOT NULL の計算列〔永続・非永続〕）はそのまま流れてコミットする。SQLite の再構築は生成列を
    /// 普通の列として作り直し、式を落とすことを告げてコミットする（docs/database.md「Modeling fidelity」。生の SQL で主キーに生成列を書けば SQLite は
    /// 断るが、製品の再構築はその文を作らない）。
    /// 実測は区切り「同期の計画の直し残し（4 回目の効果測定）」の探り Q1。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ComputedPrimaryKeyRows()
    {
        foreach (var (shape, refusing) in ComputedPrimaryKeyRefusing)
        {
            var dialects = AllDialects
                .Where(d => ComputedColumnDefinition(d, shape) is not null)
                .ToArray();
            var nullable = !shape.StartsWith("not-null", StringComparison.Ordinal);

            yield return Row(
                    $"plan-pk-change-onto-computed-column-{shape}",
                    $"[Integration] 計算列（{shape}）を新しい主キーへ入れる主キーの変更だけを選ぶ：DB が断る方言は計画が外して名指しし、受ける方言はコミットする",
                    dialects
                )
                .LiveWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Live.Table(
                        "pk_calc",
                        S.Pk("id", type),
                        S.Nullable("base", type),
                        ComputedColumn("calc", type, nullable)
                    );
                })
                .TargetFromLive(s =>
                {
                    s.Col("pk_calc", "calc").IsPrimaryKey = true;
                    s.PrimaryKeyOrder("pk_calc", "id", "calc");
                })
                .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterPrimaryKey))
                .Expect(e =>
                {
                    foreach (var dialect in dialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (refusing.Contains(dialect))
                                {
                                    x.Excluded.Exact("AlterPrimaryKey pk_calc")
                                        .Warnings.Exact(
                                            "PrimaryKeyOnComputedColumn(pk_calc): calc"
                                        );
                                    return;
                                }

                                // 主キーに入る計算列へ NOT NULL 化の列の変更を足さない（主キーの付与が列を NOT NULL にする）
                                x.Excluded.Empty().Sections.Absent("AlterColumn: *");
                                ExpectNullableComputedKeyNaming(x, dialect, nullable);
                            }
                        );
                    }
                })
                .OnRealDatabase(r =>
                {
                    foreach (var dialect in dialects)
                    {
                        r.Setup(RecreateComputedPrimaryKeyTableSql(dialect, shape), dialect);
                    }

                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        foreach (var dialect in dialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    if (refusing.Contains(dialect))
                                    {
                                        x.Unchanged();
                                        return;
                                    }

                                    x.After.Contains("pk pk_calc (id,calc)");

                                    if (dialect == DialectNames.Sqlite)
                                    {
                                        // 再構築は生成列を普通の列として作り直し、式を落とすことを告げる（docs/database.md「Modeling fidelity」）
                                        x.Warnings.Contains(
                                            "TableRebuildDropsColumnAttribute(pk_calc): GENERATED*"
                                        );
                                    }
                                }
                            );
                        }
                    });
                })
                .Tagged(ComputedPrimaryKeyTag(shape, dialects));
        }

        // DB の主キーに入っている計算列は DB が主キーに持てている（MySQL なら永続の生成列）ので、その列を残したまま主キーへ列を足す変更は
        // どの方言も外さない（数えるのは新しく主キーに加わる計算列だけ）。計算列は NULL 許容の印を持つが、DB の主キーの列なので NULL を
        // 持たず、主キーの付与を既存の行で断られうる文にも数えない
        yield return Row(
                "plan-pk-change-keeping-computed-key-column-is-not-excluded",
                "[Integration] DB の主キーに入っている計算列を残したまま主キーへ列を足す主キーの変更だけを選ぶ：どの方言も主キーの変更を外さず、付与を名指ししない",
                AllDialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                var calc = ComputedColumn("calc", type, nullable: true);
                calc.IsPrimaryKey = true;
                w.Live.Table("pk_kc", S.Pk("id", type), calc, S.NotNull("other", type));
                w.Live.PrimaryKeyOrder("pk_kc", "id", "calc");
            })
            .TargetFromLive(s =>
            {
                s.Col("pk_kc", "other").IsPrimaryKey = true;
                s.PrimaryKeyOrder("pk_kc", "id", "calc", "other");
            })
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterPrimaryKey))
            .Expect(e =>
                e.Excluded.Empty()
                    .Warnings.Absent("PrimaryKeyOnComputedColumn*")
                    .Warnings.Absent("ConstraintRebuild*")
            )
            .Tagged(RowTag.Ledger("m4-pb1"));

        // 主キーの無い表へ、NULL 許容の計算列を含む主キーを付ける。DB の今の主キーに無い計算列を新しい主キーへ入れる形なので、
        // DB が断る方言（SQL Server の NULL 許容の計算列・MySQL のどの計算列）は主キーの変更を外して名指しし、受ける方言は外さず、
        // 主キーに入る計算列へ NOT NULL 化の列の変更を足さない（網だけ）
        string[] keylessRefusing = [DialectNames.SqlServer, DialectNames.MySql];

        yield return Row(
                "plan-pk-change-onto-computed-column-on-table-without-primary-key",
                "計算列（NULL 許容）を含む主キーを主キーの無い表へ付ける主キーの変更だけを選ぶ：DB が断る方言は計画が外して名指しし、受ける方言は外さず NOT NULL 化を足さない",
                AllDialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                w.Live.Table(
                    "pk_nk",
                    S.NotNull("id", type),
                    S.Nullable("base", type),
                    ComputedColumn("calc", type, nullable: true)
                );
            })
            .TargetFromLive(s =>
            {
                s.Col("pk_nk", "id").IsPrimaryKey = true;
                s.Col("pk_nk", "calc").IsPrimaryKey = true;
                s.PrimaryKeyOrder("pk_nk", "id", "calc");
            })
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterPrimaryKey))
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (keylessRefusing.Contains(dialect))
                            {
                                x.Excluded.Exact("AlterPrimaryKey pk_nk")
                                    .Warnings.Exact("PrimaryKeyOnComputedColumn(pk_nk): calc");
                                return;
                            }

                            x.Excluded.Empty()
                                .Sections.Absent("AlterColumn: *")
                                .Warnings.Absent("PrimaryKeyOnComputedColumn*");
                        }
                    );
                }
            })
            .Tagged(RowTag.Ledger("m4-pb1"));

        // 計算列が NULL の行を持つ表で、計算列を新しい主キーへ入れる。計画は DB の計算列を NOT NULL にする文を作らないので、受ける方言では
        // 主キーの付与そのものが NULL の行で断られる。トランザクションの方言（PostgreSQL・SQLite）は警告なしに巻き戻るので
        // ExpectsUnwarnedFailure つきの行、暗黙コミットの方言（Oracle）は名指しするので免除なしの行（表明 1 を生かす）に分ける。
        // SQL Server・MySQL は除外の周の前の規則が主キーの変更を外すので、免除なしの行で流す
        string[] transactional = [DialectNames.PostgreSql, DialectNames.Sqlite];
        string[] warned = [DialectNames.SqlServer, DialectNames.MySql, DialectNames.Oracle];

        yield return ComputedNullKeyRow(
                "realdb-pk-change-onto-computed-column-with-null-row-names-primary-key",
                "[Integration] 計算列が NULL の行を持つ表の主キーを (id, calc) へ広げる主キーの変更だけを選ぶ：暗黙コミットの方言（Oracle）は付与が断られて名指しした主キーだけが外れたまま残り、DB が受けない方言は計画が外す",
                warned,
                exemptUnwarnedFailure: false
            )
            .Tagged(
                ComputedNullKeyTag(
                    transactional,
                    "トランザクションの方言は付与が警告なしに巻き戻るので、ExpectsUnwarnedFailure つきの行 realdb-pk-change-onto-computed-column-with-null-row-rolls-back-where-transactional が受け持つ（この行は表明 1 を免除しない）"
                )
            );

        yield return ComputedNullKeyRow(
                "realdb-pk-change-onto-computed-column-with-null-row-rolls-back-where-transactional",
                "[Integration] 計算列が NULL の行を持つ表の主キーを (id, calc) へ広げる主キーの変更だけを選ぶ：トランザクションの方言（PostgreSQL・SQLite）は付与が警告なしに断られて巻き戻る",
                transactional,
                exemptUnwarnedFailure: true
            )
            .Tagged(
                ComputedNullKeyTag(
                    warned,
                    "暗黙コミットの方言の名指しと、計画が外す方言は、表明 1 を免除しない行 realdb-pk-change-onto-computed-column-with-null-row-names-primary-key が受け持つ"
                )
            );
    }

    /// <summary>計算列が NULL の行を持つ表の主キーへ計算列を入れる行で、計算列の形（方言ごと）</summary>
    private static IReadOnlyDictionary<string, string> ComputedNullKeyShapes =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DialectNames.SqlServer] = "nullable-virtual",
            [DialectNames.PostgreSql] = "nullable-stored",
            [DialectNames.MySql] = "nullable-virtual",
            [DialectNames.Oracle] = "nullable-virtual",
            [DialectNames.Sqlite] = "nullable-virtual",
        };

    /// <summary>
    /// 計算列が NULL の行を持つ表の主キーを (id, calc) へ広げる主キーの変更だけを選ぶ行（<paramref name="dialects"/> だけ）。DB が受けない方言は計画が
    /// 外して DB は変わらず、受ける方言は付与が NULL の行で断られる（暗黙コミットの方言は名指しした主キーだけが外れたまま残り、トランザクションの方言は
    /// 巻き戻る）。<paramref name="exemptUnwarnedFailure"/> が真の行だけ、計画が警告しない失敗を受ける（表明 1 を外す）
    /// </summary>
    private static ExpectationRow ComputedNullKeyRow(
        string id,
        string displayName,
        string[] dialects,
        bool exemptUnwarnedFailure
    ) =>
        Row(id, displayName, dialects)
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                w.Live.Table(
                    "pk_calc",
                    S.Pk("id", type),
                    S.Nullable("base", type),
                    ComputedColumn("calc", type, nullable: true)
                );
            })
            .TargetFromLive(s =>
            {
                s.Col("pk_calc", "calc").IsPrimaryKey = true;
                s.PrimaryKeyOrder("pk_calc", "id", "calc");
            })
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterPrimaryKey))
            .Expect(e =>
            {
                foreach (var dialect in dialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (
                                ComputedPrimaryKeyRefusing[ComputedNullKeyShapes[dialect]]
                                    .Contains(dialect)
                            )
                            {
                                x.Excluded.Exact("AlterPrimaryKey pk_calc")
                                    .Warnings.Exact("PrimaryKeyOnComputedColumn(pk_calc): calc");
                                return;
                            }

                            x.Excluded.Empty().Sections.Absent("AlterColumn: *");
                            ExpectNullableComputedKeyNaming(x, dialect, nullable: true);
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                foreach (var dialect in dialects)
                {
                    r.Setup(
                        RecreateComputedPrimaryKeyTableSql(
                            dialect,
                            ComputedNullKeyShapes[dialect],
                            "1, NULL"
                        ),
                        dialect
                    );
                }

                if (exemptUnwarnedFailure)
                {
                    r.ExpectsUnwarnedFailure(
                        "データの都合：calc は NULL の行を持つので主キーにできない（計画は列の値を見ず、トランザクションの方言は名指ししない）"
                    );
                }

                r.Expect(e =>
                {
                    foreach (var dialect in dialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (
                                    ComputedPrimaryKeyRefusing[ComputedNullKeyShapes[dialect]]
                                        .Contains(dialect)
                                )
                                {
                                    x.Outcome.Exact("committed");
                                    x.Unchanged();
                                    return;
                                }

                                x.Outcome.Exact($"failed: *{ComputedNullKeyErrors[dialect]}*");

                                if (SyncPlanExpectationCapabilities.Get(dialect).TransactionalDdl)
                                {
                                    x.Unchanged();
                                    return;
                                }

                                // 暗黙コミットの方言は主キーを外した後に付与が断られ、名指しした主キーだけが外れたまま残る（表明 1 は名指しの警告で、
                                // 表明 1b は名指しで受け入れる）
                                x.Warnings.Exact(NullableComputedKeyNaming);
                                x.After.Absent("pk pk_calc *");
                            }
                        );
                    }
                });
            });

    /// <summary>計算列が NULL の行を持つ主キーの行の札（もう一方の行が受け持つ方言を外す）</summary>
    private static RowTag ComputedNullKeyTag(string[] excepted, string why)
    {
        var tag = RowTag.Ledger("m4-pb1");

        foreach (var dialect in excepted)
        {
            tag = tag.Except(dialect, why);
        }

        return tag;
    }

    /// <summary>計算列 calc を入れる主キーの付与を、暗黙コミットの方言が既存の行で断られうる文として名指しする警告</summary>
    private const string NullableComputedKeyNaming =
        "ConstraintRebuildAroundRowDependentChange(pk_calc): PRIMARY KEY (PRIMARY KEY pk_calc (id, calc))";

    /// <summary>
    /// 計算列を主キーへ入れる変更を受ける方言の、主キーの付与の名指しの期待：暗黙コミットの方言（Oracle）は NULL 許容の計算列なら名指しし
    /// （計画は DB の計算列を NOT NULL にする文を作らず、NULL の行で付与そのものが断られうる）、NOT NULL の計算列とトランザクションの方言は
    /// 名指ししない
    /// </summary>
    private static void ExpectNullableComputedKeyNaming(
        ExpectationBuilder x,
        string dialect,
        bool nullable
    )
    {
        if (nullable && !SyncPlanExpectationCapabilities.Get(dialect).TransactionalDdl)
        {
            x.Warnings.Exact(NullableComputedKeyNaming);
            return;
        }

        x.Warnings.Absent("ConstraintRebuild*");
    }

    /// <summary>NULL の行を持つ計算列を主キーにできないときのエラー文の断片（受ける方言だけ）</summary>
    private static IReadOnlyDictionary<string, string> ComputedNullKeyErrors =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DialectNames.PostgreSql] = "contains null values",
            [DialectNames.Oracle] = "ORA-01449",
            [DialectNames.Sqlite] = "NOT NULL constraint failed",
        };

    /// <summary>計算列の主キーの行の札（形を作れない方言を外す）</summary>
    private static RowTag ComputedPrimaryKeyTag(string shape, string[] dialects)
    {
        var tag = RowTag.Ledger("m4-pb1");

        foreach (var dialect in AllDialects.Except(dialects))
        {
            tag = tag.Except(
                dialect,
                dialect switch
                {
                    DialectNames.PostgreSql =>
                        "PostgreSQL 16 の生成列は STORED だけで、非永続（VIRTUAL）の生成列を作れない",
                    DialectNames.Oracle =>
                        "Oracle の生成列は仮想列（VIRTUAL）だけで、永続の生成列を作れない",
                    _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
                }
            );
        }

        return tag;
    }

    /// <summary>
    /// 計算列 c の式が読む列 a を消し、別の外部キー fk_gt を作り直す行（4 回目の効果測定の 4PE3）と、式が読まない列 w を消す対照
    /// </summary>
    /// <remarks>
    /// 逐次 DDL の 4 方言は、計算列が読む列の削除を DB が断る（SQL Server 5074・PostgreSQL 2BP01・MySQL 3108・Oracle ORA-54031）。SQLite の
    /// ALTER TABLE DROP COLUMN も断るが、製品の再構築は生成列を普通の列として作り直す（式を落とす警告）ので断られずにコミットする。暗黙コミットの方言（MySQL・Oracle）では、削除の前で外して後ろで付け直す fk_gt を計画が名指しし、fk_gt だけが外れたまま残る。
    /// トランザクションの方言は巻き戻る（計画は式の依存を見ないので、警告の無い失敗）。図は式を持たないので、式が読まない列の削除でも
    /// 暗黙コミットの方言は保守側に名指ししてよい（対照は結果だけを書く）。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ComputedSourceDropRows()
    {
        yield return Row(
                "plan-row-dependent-change-drop-computed-source-names-collateral-fk",
                "[Integration] 計算列が読む列を消し、別の外部キーを作り直す：DB は削除を断り、暗黙コミットの方言は作り直しの外部キーを名指しする",
                AllDialects
            )
            .LiveWith(w => ComputedSourceLive(w.Live, w.Capability))
            .TargetFromLive(s => ComputedSourceTarget(s, "a"))
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (dialect is DialectNames.MySql or DialectNames.Oracle)
                            {
                                x.Warnings.Contains(
                                    "ConstraintRebuildAroundRowDependentChange(gt): fk_gt (*)"
                                );
                                return;
                            }

                            x.Warnings.Absent("ConstraintRebuild*");
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                foreach (var dialect in AllDialects)
                {
                    r.Setup(RecreateComputedSourceTableSql(dialect), dialect);
                }

                r.ExpectsUnwarnedFailure(
                        "モデルの外の物：計算列 c の式が a を読むので、a の削除を DB が断る（図は式の依存を持たない）"
                    )
                    .Expect(e =>
                    {
                        var errors = ErrorFragments(
                            sqlServer: "is dependent on column",
                            postgreSql: "other objects depend on it",
                            mySql: "generated column dependency",
                            oracle: "ORA-54031",
                            sqlite: ""
                        );

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    if (dialect == DialectNames.Sqlite)
                                    {
                                        // 再構築は生成列を普通の列として作り直す（式を落とす警告）ので、読む列の削除も断られない
                                        x.Outcome.Exact("committed");
                                        x.Warnings.Contains(
                                            "TableRebuildDropsColumnAttribute(gt): GENERATED*"
                                        );
                                        x.After.Absent("col gt.a *");
                                        return;
                                    }

                                    x.Outcome.Exact($"failed: *{errors[dialect]}*");

                                    if (dialect is DialectNames.MySql or DialectNames.Oracle)
                                    {
                                        // 名指しした fk_gt だけが外れたまま残る（実 DB の表明 1b が名指しの外の消失を断る）
                                        x.Warnings.Contains(
                                            "ConstraintRebuildAroundRowDependentChange(gt): fk_gt (*)"
                                        );
                                        x.After.Absent("fk gt *");
                                        return;
                                    }

                                    x.Unchanged();
                                }
                            );
                        }
                    });
            })
            .Tagged(RowTag.Ledger("m4-pe3"));

        yield return Row(
                "realdb-computed-source-drop-of-unread-column-commits",
                "[Integration] 計算列のある表の、式が読まない列を消して別の外部キーを作り直す同期は、5 方言ともコミットする",
                AllDialects
            )
            .LiveWith(w => ComputedSourceLive(w.Live, w.Capability))
            .TargetFromLive(s => ComputedSourceTarget(s, "w"))
            .Select(RealScenarios.SelectAll)
            .Expect(e => UnreadComputedSourceDropNaming(e))
            .OnRealDatabase(r =>
            {
                foreach (var dialect in AllDialects)
                {
                    r.Setup(RecreateComputedSourceTableSql(dialect), dialect);
                }

                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.After.Absent("col gt.w *");
                    // SQLite は外部キーの名前を保存しないので、名前を問わない
                    e.After.Contains("col gt.a *", "fk gt * (x) -> gp(id) del=Cascade *");
                    UnreadComputedSourceDropNaming(e);
                });
            })
            .Tagged(
                RowTag.Control(
                    "plan-row-dependent-change-drop-computed-source-names-collateral-fk",
                    "同じ図で式が読まない列の削除は DB が受けることを照らす（計算列のある表の列の削除を DB が断るのは式が読む列だけ）"
                )
            );

        // 計算列そのものの削除と、計算列の無い表の列の削除は、断られうる文に数えない（名指ししない）。どちらも 5 方言の DB が受ける
        foreach (
            var (id, title, withComputed, dropped) in new[]
            {
                (
                    "plan-row-dependent-change-drop-of-computed-column-itself-is-not-named",
                    "[Integration] 計算列そのものを消し、別の外部キーを作り直す：断られうる文に数えず、5 方言ともコミットする",
                    true,
                    "c"
                ),
                (
                    "plan-row-dependent-change-drop-column-of-table-without-computed-columns-is-not-named",
                    "[Integration] 計算列の無い表の列を消し、別の外部キーを作り直す：断られうる文に数えず、5 方言ともコミットする",
                    false,
                    "w"
                ),
            }
        )
        {
            yield return Row(id, title, AllDialects)
                .LiveWith(w =>
                {
                    ComputedSourceLive(w.Live, w.Capability);

                    if (!withComputed)
                    {
                        w.Live["gt"].Columns.RemoveAll(c => c.Name == "c");
                    }
                })
                .TargetFromLive(s => ComputedSourceTarget(s, dropped))
                .Select(RealScenarios.SelectAll)
                .Expect(e => e.Warnings.Absent("ConstraintRebuild*"))
                .OnRealDatabase(r =>
                {
                    if (withComputed)
                    {
                        foreach (var dialect in AllDialects)
                        {
                            r.Setup(RecreateComputedSourceTableSql(dialect), dialect);
                        }
                    }

                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Absent($"col gt.{dropped} *");
                        e.After.Contains("col gt.a *", "fk gt * (x) -> gp(id) del=Cascade *");
                        e.Warnings.Absent("ConstraintRebuild*");
                    });
                })
                .Tagged(
                    RowTag.Control(
                        "plan-row-dependent-change-drop-computed-source-names-collateral-fk",
                        withComputed
                            ? "計算列そのものの削除は、計算列のある表の列の削除でも断られうる文に数えない（断られうる文の腕の、消す列が計算列でない条件）"
                            : "計算列の無い表の列の削除は断られうる文に数えない（断られうる文の腕の、DB に計算列のある表の条件）"
                    )
                );
        }
    }

    /// <summary>
    /// 計算列のある表の、式が読まない列 w の削除の名指し：暗黙コミットの方言（MySQL・Oracle）は、その削除の前で外して後ろで付け直す外部キー
    /// fk_gt を、既存の行で断られうる文の前後の制約として名指しする。トランザクションの方言と SQLite（再構築）は名指ししない
    /// </summary>
    /// <remarks>
    /// 図は計算列の式がどの列を読むかを持たないので、計算列のある表の普通の列の削除は、表の単位で断られうる文に数える（保守側。
    /// <c>src/QuickER.Provider/CLAUDE.md</c>「既存の行で断られうる文の名指し」）。式が読まない列の削除は DB が受けて同期はコミットするが、
    /// 名指しは出る。計算列の式の依存を取り込んで判定を列の単位へ絞るときは、この表明を意図して変える。
    /// </remarks>
    private static void UnreadComputedSourceDropNaming(ExpectationBuilder e)
    {
        foreach (var dialect in AllDialects)
        {
            e.For(
                dialect,
                x =>
                {
                    if (dialect is DialectNames.MySql or DialectNames.Oracle)
                    {
                        x.Warnings.Exact(
                            "ConstraintRebuildAroundRowDependentChange(gt): fk_gt (gt.w: DROP)"
                        );
                        return;
                    }

                    x.Warnings.Absent("ConstraintRebuild*");
                }
            );
        }
    }

    /// <summary>計算列の印を持つ列（図は式を持たない）</summary>
    private static Column ComputedColumn(string name, string type, bool nullable) =>
        new()
        {
            Name = name,
            DataType = type,
            IsNullable = nullable,
            IsComputed = true,
        };

    /// <summary>親 gp(id) と子 gt(id, a, x, w, c＝計算列)、外部キー fk_gt（gt.x → gp.id）</summary>
    private static void ComputedSourceLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("gp", S.Pk("id", type));
        s.Table(
            "gt",
            S.Pk("id", type),
            S.Nullable("a", type),
            S.Nullable("x", type),
            S.Nullable("w", type),
            ComputedColumn("c", type, nullable: true)
        );
        s.Fk("gp", "gt", "fk_gt", ("id", "x"));
    }

    /// <summary>gt の列 <paramref name="dropped"/> を消し、外部キー fk_gt の削除時の動作を CASCADE へ変える</summary>
    private static void ComputedSourceTarget(ExpectationSchema s, string dropped)
    {
        s["gt"].Columns.RemoveAll(c => c.Name == dropped);
        s.Relationships.Single().OnDelete = ForeignKeyReferentialAction.Cascade;
    }

    /// <summary>
    /// 計算列の形（<paramref name="shape"/>）の、方言の列の定義（列名 calc・式は base + 1。NOT NULL の形は NULL を 0 に置き換える）。方言が作れない
    /// 形は null
    /// </summary>
    private static string? ComputedColumnDefinition(string dialect, string shape) =>
        (dialect, shape) switch
        {
            (DialectNames.SqlServer, "nullable-virtual") => "[calc] AS ([base] + 1)",
            (DialectNames.SqlServer, "nullable-stored") => "[calc] AS ([base] + 1) PERSISTED",
            (DialectNames.SqlServer, "not-null-stored") =>
                "[calc] AS (ISNULL([base], 0) + 1) PERSISTED NOT NULL",
            // 非永続の計算列には NOT NULL を書けないので、いちばん外側を ISNULL にして is_nullable=0 にする
            // （ISNULL([base], 0) + 1 は足し算が外側なので、SQL Server は NULL 許容と読む）
            (DialectNames.SqlServer, "not-null-virtual") => "[calc] AS (ISNULL([base] + 1, 0))",
            (DialectNames.PostgreSql, "nullable-stored") =>
                "\"calc\" integer GENERATED ALWAYS AS (\"base\" + 1) STORED",
            (DialectNames.PostgreSql, "not-null-stored") =>
                "\"calc\" integer GENERATED ALWAYS AS (COALESCE(\"base\", 0) + 1) STORED NOT NULL",
            (DialectNames.MySql, "nullable-virtual") =>
                "`calc` int GENERATED ALWAYS AS (`base` + 1) VIRTUAL",
            (DialectNames.MySql, "nullable-stored") =>
                "`calc` int GENERATED ALWAYS AS (`base` + 1) STORED",
            (DialectNames.MySql, "not-null-stored") =>
                "`calc` int GENERATED ALWAYS AS (IFNULL(`base`, 0) + 1) STORED NOT NULL",
            (DialectNames.MySql, "not-null-virtual") =>
                "`calc` int GENERATED ALWAYS AS (IFNULL(`base`, 0) + 1) VIRTUAL NOT NULL",
            (DialectNames.Oracle, "nullable-virtual") =>
                "\"calc\" NUMBER(10) GENERATED ALWAYS AS (\"base\" + 1) VIRTUAL",
            (DialectNames.Oracle, "not-null-virtual") =>
                "\"calc\" NUMBER(10) GENERATED ALWAYS AS (NVL(\"base\", 0) + 1) VIRTUAL NOT NULL",
            (DialectNames.Sqlite, "nullable-virtual") =>
                "\"calc\" INTEGER GENERATED ALWAYS AS (\"base\" + 1) VIRTUAL",
            (DialectNames.Sqlite, "nullable-stored") =>
                "\"calc\" INTEGER GENERATED ALWAYS AS (\"base\" + 1) STORED",
            (DialectNames.Sqlite, "not-null-stored") =>
                "\"calc\" INTEGER GENERATED ALWAYS AS (IFNULL(\"base\", 0) + 1) STORED NOT NULL",
            (DialectNames.Sqlite, "not-null-virtual") =>
                "\"calc\" INTEGER GENERATED ALWAYS AS (IFNULL(\"base\", 0) + 1) VIRTUAL NOT NULL",
            _ => null,
        };

    /// <summary>
    /// DDL が普通の列で作った表 pk_calc を、計算列 calc を持つ表へ作り直して 1 行（id, base は <paramref name="values"/>）入れる文
    /// </summary>
    private static string RecreateComputedPrimaryKeyTableSql(
        string dialect,
        string shape,
        string values = "1, 1"
    )
    {
        var type = X.IntType(dialect);
        var q = (string identifier) => X.Quote(dialect, identifier);

        return $"DROP TABLE {q("pk_calc")};\n"
            + $"CREATE TABLE {q("pk_calc")} ({q("id")} {type} NOT NULL, {q("base")} {type} NULL, "
            + $"{ComputedColumnDefinition(dialect, shape)}, CONSTRAINT {q("PK_pk_calc")} PRIMARY KEY ({q("id")}));\n"
            + X.Insert(dialect, "pk_calc", ["id", "base"], values);
    }

    /// <summary>DDL が普通の列で作った表 gt を、a を読む計算列 c と外部キー fk_gt を持つ表へ作り直して行を入れる文</summary>
    private static string RecreateComputedSourceTableSql(string dialect)
    {
        var type = X.IntType(dialect);
        var q = (string identifier) => X.Quote(dialect, identifier);
        var computed = dialect switch
        {
            DialectNames.SqlServer => "[c] AS ([a] + 1)",
            DialectNames.PostgreSql => "\"c\" integer GENERATED ALWAYS AS (\"a\" + 1) STORED",
            DialectNames.MySql => "`c` int GENERATED ALWAYS AS (`a` + 1) VIRTUAL",
            DialectNames.Oracle => "\"c\" NUMBER(10) GENERATED ALWAYS AS (\"a\" + 1) VIRTUAL",
            DialectNames.Sqlite => "\"c\" INTEGER GENERATED ALWAYS AS (\"a\" + 1) VIRTUAL",
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };

        return $"DROP TABLE {q("gt")};\n"
            + $"CREATE TABLE {q("gt")} ({q("id")} {type} NOT NULL, {q("a")} {type} NULL, {q("x")} {type} NULL, "
            + $"{q("w")} {type} NULL, {computed}, CONSTRAINT {q("PK_gt")} PRIMARY KEY ({q("id")}), "
            + $"CONSTRAINT {q("fk_gt")} FOREIGN KEY ({q("x")}) REFERENCES {q("gp")} ({q("id")}));\n"
            + X.Insert(dialect, "gp", ["id"], "1")
            + "\n"
            + X.Insert(dialect, "gt", ["id", "a", "x", "w"], "1, 1, 1, 1");
    }
}
