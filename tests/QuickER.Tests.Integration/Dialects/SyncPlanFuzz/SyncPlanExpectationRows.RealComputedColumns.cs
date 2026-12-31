using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using ProviderStrings = QuickER.Provider.Resources.Strings;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計算列（生成列）のある表の同期の、計画の段と実 DB の段の期待の行（計算列を新しい主キーへ入れる主キーの変更・計算列が読む列の削除・計算列を含む一意制約の追加と作り直し）
/// </summary>
/// <remarks>
/// 図は計算列の式を持たないので、DB 側の図は計算列の印（<see cref="Column.IsComputed"/>）を持つ列で組み、実 DB の段は DDL の後に表を生の SQL で
/// 作り直して式を持たせる（取込は式を持ち帰らず、図と同じ形になる）。網と実 DB で同じ計画を作る。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>実 DB の段：計算列のある表の同期（方言をまたぐ行の数に足す）</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> RealComputedColumnRows() =>
        [
            .. ComputedPrimaryKeyRows(),
            .. ComputedSourceDropRows(),
            .. ComputedTypeChangeRows(),
            NonDeterministicComputedKeyRow(),
            .. ComputedUniqueRows(),
        ];

    /// <summary>
    /// SQL Server の NOT NULL の非決定的な式の計算列を主キーへ入れる主キーの変更：図は式を持たないので計画は外さず、DB が Msg 2729 で断って巻き戻る
    /// （宣言 ComputedColumnInPrimaryKey は RefusedWhenNullable のまま＝受け入れた割り切り）
    /// </summary>
    /// <remarks>
    /// 2026-12-01 の実測（SQL Server 2022・16.0.4255.1）：NOT NULL の計算列のうち、非永続の決定的で正確な式と永続の float は主キーへ入り、
    /// 非永続の float は Msg 2799、非決定的な式（GETDATE・NEWID）は Msg 2729 で断られ、どれもトランザクションの中で巻き戻って元の主キーが残る。
    /// 計算列への一意制約の追加も索引なので同じ断り方になる。
    /// </remarks>
    private static ExpectationRow NonDeterministicComputedKeyRow() =>
        Row(
                "realdb-pk-change-onto-non-deterministic-computed-column-rolls-back-sqlserver",
                "[Integration] SQL Server 同期: NOT NULL の非決定的な式の計算列を主キーへ入れる主キーの変更は、計画が外さず、DB が断って巻き戻る",
                DialectNames.SqlServer
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                w.Live.Table(
                    "pk_calc",
                    S.Pk("id", type),
                    S.Nullable("base", type),
                    ComputedColumn("calc", type, nullable: false)
                );
            })
            .TargetFromLive(s =>
            {
                s.Col("pk_calc", "calc").IsPrimaryKey = true;
                s.PrimaryKeyOrder("pk_calc", "id", "calc");
            })
            .Select(items => RealScenarios.SelectKinds(items, SchemaDiffKind.AlterPrimaryKey))
            .Expect(e => e.Excluded.Empty().Warnings.Empty())
            .OnRealDatabase(r =>
            {
                r.Setup(
                    "DROP TABLE [pk_calc];\n"
                        + "CREATE TABLE [pk_calc] ([id] int NOT NULL, [base] int NULL, "
                        + "[calc] AS (ISNULL(DATEPART(second, GETDATE()), 0)), CONSTRAINT [PK_pk_calc] PRIMARY KEY ([id]));\n"
                        + X.Insert(DialectNames.SqlServer, "pk_calc", ["id", "base"], "1, 1"),
                    DialectNames.SqlServer
                );
                r.ExpectsUnwarnedFailure(
                    "モデルの外の物：計算列の式が非決定的で主キーの索引に入らない（図は式を持たず、宣言では判定できない）"
                );
                r.Expect(e =>
                {
                    e.Outcome.Exact("failed: *non-deterministic*");
                    e.Unchanged();
                });
            })
            .Tagged(NonDeterministicComputedKeyTag());

    /// <summary>非決定的な式の計算列の主キーの行の札（SQL Server だけ）</summary>
    private static RowTag NonDeterministicComputedKeyTag() =>
        RowTag
            .Ledger("m4-pb1")
            .Except(
                DialectNames.PostgreSql,
                "生成列の式は決定的でなければならない（PostgreSQL は非決定的な式の生成列を作れない）。PostgreSQL 18 の仮想の生成列が主キーに入らない形は、テストのコンテナ（16）で作れないので台帳の m4-pb1 の Accepted に実測を書く"
            )
            .Except(DialectNames.MySql, "MySQL は計算列を入れる主キーの変更をどれも計画が外す")
            .Except(
                DialectNames.Oracle,
                "Oracle の仮想列の式は決定的でなければならず、非決定的な式の仮想列を作れない"
            )
            .Except(
                DialectNames.Sqlite,
                "SQLite は再構築が生成列を普通の列として作り直すので、式の性質で断られない"
            );

    /// <summary>
    /// 計算列 calc を含む一意制約 uq_calc の追加・作り直しと、calc の値が重なる行で断られる作り直し
    /// </summary>
    /// <remarks>
    /// 計画は、一意制約の列が計算列かを読まない（主キーの判定だけが読む）。どの方言も計算列に一意制約を張れるので、追加と作り直しはそのまま流れる。
    /// 作り直しが値の重なりで断られると、暗黙コミットの方言では、流す前に知らせた uq_calc だけが外れたまま残る。
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ComputedUniqueRows() =>
        [
            ComputedUniqueRow("add-commits", "追加は通る", null, ["calc"], duplicated: false),
            ComputedUniqueRow(
                "rebuild-commits",
                "作り直しは通る",
                ["calc"],
                ["calc", "base"],
                duplicated: false
            ),
            ComputedUniqueRow(
                "rebuild-over-duplicates-names-unique",
                "作り直しが calc の値の重なりで断られ、暗黙コミットの方言は知らせた一意制約だけが外れたまま残る",
                ["id", "calc"],
                ["calc"],
                duplicated: true
            ),
        ];

    /// <summary>計算列を含む一意制約の行（5 方言）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB の uq_calc の列（<c>null</c> なら DB には無い）</param>
    /// <param name="target">図の uq_calc の列</param>
    /// <param name="duplicated">calc の値が重なる 2 行を入れるか（偽なら 1 行）</param>
    private static ExpectationRow ComputedUniqueRow(
        string shape,
        string description,
        string[]? live,
        string[] target,
        bool duplicated
    ) =>
        Row(
                $"realdb-computed-unique-{shape}",
                $"[Integration] 計算列を含む一意制約: {description}",
                AllDialects
            )
            .LiveWith(w =>
            {
                ComputedUniqueTable(w.Live, w.Capability);

                if (live is not null)
                {
                    w.Live.Unique("pk_calc", "uq_calc", live);
                }
            })
            .TargetWith(w =>
            {
                ComputedUniqueTable(w.Target, w.Capability);
                w.Target.Unique("pk_calc", "uq_calc", target);
            })
            .Select(RealScenarios.SelectAll)
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            x.Excluded.Empty().Refused.Empty();
                            ExpectNoticeOf(
                                x,
                                dialect,
                                live is null ? [] : ["Changed(pk_calc): uq_calc"]
                            );
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                foreach (var dialect in AllDialects)
                {
                    r.Setup(
                        RecreateComputedPrimaryKeyTableSql(
                            dialect,
                            ComputedNullKeyShapes[dialect],
                            uniqueName: live is null ? null : "uq_calc",
                            uniqueColumns: live
                        )
                            + (
                                duplicated
                                    ? "\n" + X.Insert(dialect, "pk_calc", ["id", "base"], "2, 1")
                                    : ""
                            ),
                        dialect
                    );
                }

                if (duplicated)
                {
                    r.ExpectsUnwarnedFailure(
                        "データの都合：calc の値が 2 行で重なるので、(calc) の一意制約を張れない"
                    );
                }

                r.Expect(e =>
                {
                    var errors = DuplicateKeyErrors("ORA-02299");

                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (!duplicated)
                                {
                                    x.Outcome.Exact("committed")
                                        .After.Single($"uq pk_calc * ({string.Join(",", target)})");
                                    return;
                                }

                                x.Outcome.Exact($"failed: *{errors[dialect]}*");

                                if (SyncPlanExpectationCapabilities.Get(dialect).TransactionalDdl)
                                {
                                    x.Unchanged();
                                    return;
                                }

                                x.After.Absent("uq pk_calc *");
                            }
                        );
                    }
                });
            })
            .Tagged(RowTag.Ledger("m4-pb1"));

    /// <summary>計算列を含む一意制約の行の表 pk_calc (id PK, base, calc＝計算列)</summary>
    private static void ComputedUniqueTable(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table(
            "pk_calc",
            S.Pk("id", type),
            S.Nullable("base", type),
            ComputedColumn("calc", type, nullable: true)
        );
    }

    /// <summary>計算列の型の変更の行の、DB の計算列の形（NULL 許容 × 方言）</summary>
    private static IReadOnlyDictionary<
        (bool Nullable, string Dialect),
        string
    > ComputedTypeChangeShapes =>
        new Dictionary<(bool, string), string>
        {
            [(true, DialectNames.SqlServer)] = "nullable-virtual",
            [(true, DialectNames.PostgreSql)] = "nullable-stored",
            [(true, DialectNames.MySql)] = "nullable-virtual",
            [(true, DialectNames.Oracle)] = "nullable-virtual",
            [(true, DialectNames.Sqlite)] = "nullable-virtual",
            [(false, DialectNames.SqlServer)] = "not-null-stored",
            [(false, DialectNames.PostgreSql)] = "not-null-stored",
            [(false, DialectNames.MySql)] = "not-null-virtual",
            [(false, DialectNames.Oracle)] = "not-null-virtual",
            [(false, DialectNames.Sqlite)] = "not-null-virtual",
        };

    /// <summary>DB の主キーに入れておく計算列の形（方言ごと。MySQL は仮想の生成列を主キーに持てないので永続。SQLite は生成列を主キーに持てない）</summary>
    private static IReadOnlyDictionary<string, string> ComputedKeyColumnShapes =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DialectNames.SqlServer] = "not-null-stored",
            [DialectNames.PostgreSql] = "not-null-stored",
            [DialectNames.MySql] = "not-null-stored",
            [DialectNames.Oracle] = "not-null-virtual",
        };

    /// <summary>
    /// 計算列 calc の型の変更（整数 → 64 ビット整数）の行（夜間 46325350292 の MySQL の実 DB の種 1338）。水準は DB の計算列の NULL 許容
    /// （NULL 許容・NOT NULL）× 図の主キー（主キーへ足す・足さない・DB の主キーに入っている）× 主キーの変更も選ぶか
    /// </summary>
    /// <remarks>
    /// <para>
    /// 計算列の型の変更の項目は NULL 許容を運ばない（DB の計算列の NULL 許容は差分に出さない）。項目の列は DB の NULL 許容を保ち、図で主キーへ
    /// 足した計算列でも、主キーの変更を選ばなければ NOT NULL にしない。計算列の型を式を保って変えられる方言（宣言
    /// <see cref="SyncDialectCapabilities.SupportsComputedColumnTypeChange"/>＝PostgreSQL・MySQL）だけが項目を選べ、ほかの方言は選べない案内の項目で
    /// 計画に列の変更の文が無い。主キーの変更も選ぶ行の主キーの扱いは、計算列を主キーへ入れる行（<see cref="ComputedPrimaryKeyRows"/>）と同じ
    /// （SQL Server・MySQL は断られると名指しし、PostgreSQL は主キーの付与が計算列を NOT NULL にする）。
    /// </para>
    /// <para>
    /// 判定役は、網の静的な規則 U1（選んでいない列の変更）と実 DB の表明 4（取り込み直した DB の列の属性の差）。行は項目の列の詳細
    /// （<c>col=…</c>）も書き、主キーの印を DB の値にそろえたことを網で見る。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> ComputedTypeChangeRows()
    {
        foreach (var nullable in new[] { true, false })
        {
            var nullability = nullable ? "nullable" : "not-null";

            foreach (
                var (placement, keyChange) in new[]
                {
                    ("added-to-key-type-only", false),
                    ("added-to-key-with-key-change", true),
                    ("not-in-key", false),
                }
            )
            {
                var addedToKey = placement != "not-in-key";

                yield return Row(
                        $"plan-computed-type-change-{nullability}-{placement}",
                        $"[Integration] 計算列（{nullability}）の型を変え、図の主キーへ{(addedToKey ? "足し" : "足さず")}、{(keyChange ? "主キーの変更も" : "型の変更だけを")}選ぶ：型の変更は DB の計算列の NULL 許容を変えない",
                        AllDialects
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
                    .TargetWith(w =>
                    {
                        CopyLiveToTarget(w);
                        var calc = w.Target.Col("pk_calc", "calc");
                        calc.DataType = X.BigIntType(w.Capability);

                        if (addedToKey)
                        {
                            calc.IsPrimaryKey = true;
                            w.Target.PrimaryKeyOrder("pk_calc", "id", "calc");
                        }
                    })
                    .Select(items =>
                        SelectSelectableKinds(
                            items,
                            keyChange
                                ? [SchemaDiffKind.AlterColumn, SchemaDiffKind.AlterPrimaryKey]
                                : [SchemaDiffKind.AlterColumn]
                        )
                    )
                    .Expect(e =>
                    {
                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    ExpectComputedTypeChangeItem(
                                        x,
                                        dialect,
                                        nullable,
                                        keyColumn: false
                                    );

                                    if (!keyChange)
                                    {
                                        x.Excluded.Empty();
                                        return;
                                    }

                                    if (
                                        ComputedPrimaryKeyRefusing[
                                            ComputedTypeChangeShapes[(nullable, dialect)]
                                        ]
                                            .Contains(dialect)
                                    )
                                    {
                                        x.Excluded.Empty().Refused.Exact(ComputedKeyRefused);
                                        return;
                                    }

                                    x.Excluded.Empty().Refused.Empty();
                                    ExpectNoticeOf(x, dialect, "Changed(pk_calc): PRIMARY KEY");
                                }
                            );
                        }
                    })
                    .OnRealDatabase(r =>
                    {
                        foreach (var dialect in AllDialects)
                        {
                            r.Setup(
                                RecreateComputedPrimaryKeyTableSql(
                                    dialect,
                                    ComputedTypeChangeShapes[(nullable, dialect)]
                                ),
                                dialect
                            );
                        }

                        r.Expect(e =>
                        {
                            foreach (var dialect in AllDialects)
                            {
                                var refused =
                                    keyChange
                                    && ComputedPrimaryKeyRefusing[
                                        ComputedTypeChangeShapes[(nullable, dialect)]
                                    ]
                                        .Contains(dialect);
                                e.For(
                                    dialect,
                                    x =>
                                    {
                                        if (refused)
                                        {
                                            ExpectStoppedUnchanged(x);
                                            return;
                                        }

                                        x.Outcome.Exact("committed");

                                        if (ComputedTypeChangeDialects.Contains(dialect))
                                        {
                                            // 型は変わり、NULL 許容は DB のまま（主キーの付与が NOT NULL にする PostgreSQL の主キーの変更を除く）
                                            x.After.Contains(
                                                $"col pk_calc.calc {X.BigIntType(dialect)} {(nullable && !keyChange ? "null" : "notnull")} *"
                                            );
                                        }
                                    }
                                );
                            }
                        });
                    })
                    .Tagged(RowTag.Ledger(ComputedTypeChangeLedgerId));
            }
        }

        // DB の主キーに入っている計算列の型を変える（主キーの変更は無い）。DB の列は主キーの列で NOT NULL のまま
        string[] keyDialects = [.. ComputedKeyColumnShapes.Keys];

        yield return Row(
                "plan-computed-type-change-already-in-key",
                "[Integration] DB の主キーに入っている計算列の型を変える：型の変更は主キーの列を NOT NULL のまま保つ",
                keyDialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                var calc = ComputedColumn("calc", type, nullable: false);
                calc.IsPrimaryKey = true;
                w.Live.Table("pk_calc", S.Pk("id", type), S.Nullable("base", type), calc);
                w.Live.PrimaryKeyOrder("pk_calc", "id", "calc");
            })
            .TargetWith(w =>
            {
                CopyLiveToTarget(w);
                w.Target.Col("pk_calc", "calc").DataType = X.BigIntType(w.Capability);
            })
            .Select(items => SelectSelectableKinds(items, [SchemaDiffKind.AlterColumn]))
            .Expect(e =>
            {
                foreach (var dialect in keyDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            ExpectComputedTypeChangeItem(
                                x,
                                dialect,
                                nullable: false,
                                keyColumn: true
                            );
                            x.Excluded.Empty();
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                foreach (var dialect in keyDialects)
                {
                    r.Setup(
                        RecreateComputedPrimaryKeyTableSql(
                            dialect,
                            ComputedKeyColumnShapes[dialect],
                            primaryKey: ["id", "calc"]
                        ),
                        dialect
                    );
                }

                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");

                    foreach (var dialect in ComputedTypeChangeDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                                x.After.Contains(
                                    $"col pk_calc.calc {X.BigIntType(dialect)} notnull *",
                                    "pk pk_calc (id,calc)"
                                )
                        );
                    }
                });
            })
            .Tagged(
                RowTag
                    .Ledger(ComputedTypeChangeLedgerId)
                    .Except(DialectNames.Sqlite, "SQLite は生成列を主キーに持てない（DB の事実）")
            );

        // 対照：図でだけ計算列の列（DB は普通の列）を主キーへ足して型を変える。DB の列で決めるので、普通の列の変更として
        // NULL → NOT NULL を述べ（図の列は NULL 許容の印のまま主キーの列なので、実効の値は NOT NULL）、選べばどの方言もコミットする
        yield return Row(
                "plan-computed-type-change-diagram-only-computed-added-to-key-states-not-null",
                "[Integration] 図でだけ計算列の列を主キーへ足して型を変え、列の変更だけを選ぶ：DB の普通の列なので NULL → NOT NULL を述べて変える",
                AllDialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                w.Live.Table("pk_calc", S.Pk("id", type), S.Nullable("v", type));
            })
            .TargetWith(w =>
            {
                CopyLiveToTarget(w);
                var v = w.Target.Col("pk_calc", "v");
                v.DataType = X.BigIntType(w.Capability);
                v.IsComputed = true;
                v.IsPrimaryKey = true;
                w.Target.PrimaryKeyOrder("pk_calc", "id", "v");
            })
            .Select(items => SelectSelectableKinds(items, [SchemaDiffKind.AlterColumn]))
            .Expect(e =>
                e.Diff.Contains(
                        "AlterColumn pk_calc.v * able=1 *",
                        "*"
                            + string.Format(
                                ProviderStrings.Diff_NullableChange,
                                ProviderStrings.Diff_Nullable_Allow,
                                ProviderStrings.Diff_Nullable_Deny
                            )
                            + "*"
                    )
                    .Excluded.Empty()
            )
            .OnRealDatabase(r =>
            {
                foreach (var dialect in AllDialects)
                {
                    r.Setup(X.Insert(dialect, "pk_calc", ["id", "v"], "1, 1"), dialect);
                }

                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");

                    // SQLite は INTEGER と BIGINT を同じ型とみなす（型の差は出ず、NULL 許容だけを変える）ので、型の綴りは書かない
                    e.After.Contains("col pk_calc.v * notnull*");
                });
            })
            .Tagged(RowTag.Ledger(ComputedTypeChangeLedgerId));
    }

    /// <summary>目標の図を DB 側の図の複製で始める（<see cref="ExpectationRow.TargetFromLive"/> と同じ写し方。方言の型を使う行が通す）</summary>
    private static void CopyLiveToTarget(ExpectationWorld w) =>
        w.Target.CopyFrom(w.Live, preserveIds: w.TargetPreservesIds);

    /// <summary>計算列の型の変更の行の台帳の項目</summary>
    private const string ComputedTypeChangeLedgerId = "nt1-computed-type-pk-nullability";

    /// <summary>計算列の型を式を保って変えられる方言（宣言 <see cref="SyncDialectCapabilities.SupportsComputedColumnTypeChange"/> が真）</summary>
    private static string[] ComputedTypeChangeDialects =>
        [DialectNames.PostgreSql, DialectNames.MySql];

    /// <summary>
    /// 計算列の型の変更の項目の期待：型を変えられる方言は選べる項目で、計画の列の変更の文は DB の NULL 許容（とキーの列か）を持つ。ほかの方言は
    /// 選べない案内の項目で、計画に列の変更の文が無い
    /// </summary>
    private static void ExpectComputedTypeChangeItem(
        ExpectationBuilder x,
        string dialect,
        bool nullable,
        bool keyColumn
    )
    {
        if (!ComputedTypeChangeDialects.Contains(dialect))
        {
            x.Diff.Contains("AlterColumn pk_calc.calc * able=0 *")
                .Sections.Absent("AlterColumn: *");
            return;
        }

        x.Diff.Contains("AlterColumn pk_calc.calc * able=1 *")
            .Items.Contains(
                $"AlterColumn > AlterColumn pk_calc.calc * col={X.BigIntType(dialect)} {(nullable ? "null" : "notnull")}{(keyColumn ? " pk" : "")} computed *"
            );
    }

    /// <summary>選べる項目のうち、種類が <paramref name="kinds"/> のものだけを選ぶ</summary>
    private static void SelectSelectableKinds(
        IReadOnlyList<SchemaDiffItem> items,
        SchemaDiffKind[] kinds
    )
    {
        foreach (var item in items)
        {
            item.IsSelected = item.IsSelectable && kinds.Contains(item.Kind);
        }
    }

    /// <summary>
    /// 計算列を新しい主キーへ入れる主キーの変更を DB が断る方言（形ごと）。MySQL が仮想の生成列かは、取込が計画の文脈へ持ち帰る
    /// </summary>
    private static Dictionary<string, string[]> ComputedPrimaryKeyRefusing =>
        new(StringComparer.Ordinal)
        {
            // SQL Server は NULL 許容の計算列を主キーにできない（8111・暗黙の NOT NULL 化の ALTER COLUMN は 4928）。MySQL は仮想列を断る（3106）。
            // Oracle は仮想列でも受ける。SQLite の再構築は生成列を普通の列として作り直す（式を落とす警告）ので断られない
            ["nullable-virtual"] = [DialectNames.SqlServer, DialectNames.MySql],
            // PostgreSQL の STORED は NOT NULL にしてから主キーにできる。MySQL の STORED は受ける
            ["nullable-stored"] = [DialectNames.SqlServer],
            // SQL Server の NOT NULL の永続化計算列は主キーにできる
            ["not-null-stored"] = [],
            // SQL Server は決定的な式の NOT NULL の非永続の計算列（is_nullable=0）を主キーにできる。MySQL は NOT NULL でも仮想列を断る（3106）。
            // Oracle は仮想列でも受ける。PostgreSQL 16 は非永続の生成列を作れない
            ["not-null-virtual"] = [DialectNames.MySql],
        };

    /// <summary>
    /// 計算列 calc を新しい主キー (id, calc) へ入れる主キーの変更だけを選ぶ行（4 回目の効果測定の 4PB1）。形の水準は計算列の形
    /// （NULL 許容の非永続・NULL 許容の永続・NOT NULL の永続・NOT NULL の非永続）で、方言が作れない形は札で外す
    /// </summary>
    /// <remarks>
    /// DB が断る方言（宣言 <see cref="SyncDialectCapabilities.ComputedColumnInPrimaryKey"/>）では、計画が主キーの変更を
    /// <see cref="RefusedChangeReason.ComputedColumnInPrimaryKey"/> で名指しする（止まり、DB は変わらない）。DB が受ける方言（PostgreSQL・Oracle と、SQL Server の NOT NULL の計算列〔永続・非永続〕・MySQL の永続の生成列）はそのまま流れてコミットする。SQLite の再構築は生成列を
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
                    $"[Integration] 計算列（{shape}）を新しい主キーへ入れる主キーの変更だけを選ぶ：DB が断る方言は断られると名指しして止まり、受ける方言はコミットする",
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

                    if (shape.EndsWith("stored", StringComparison.Ordinal))
                    {
                        w.Live.StoredGeneratedColumns.Add(("pk_calc", "calc"));
                    }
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
                                    x.Excluded.Empty().Refused.Exact(ComputedKeyRefused);
                                    return;
                                }

                                // 主キーに入る計算列へ NOT NULL 化の列の変更を足さない（主キーの付与が列を NOT NULL にする）
                                x.Excluded.Empty()
                                    .Refused.Empty()
                                    .Sections.Absent("AlterColumn: *");
                                ExpectNoticeOf(x, dialect, "Changed(pk_calc): PRIMARY KEY");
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

                    if (dialects.Contains(DialectNames.Sqlite))
                    {
                        r.PlanDiffersFromNet(LostGeneratedColumnReason, DialectNames.Sqlite);
                    }

                    r.Expect(e =>
                    {
                        foreach (var dialect in dialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                {
                                    if (refusing.Contains(dialect))
                                    {
                                        ExpectStoppedUnchanged(x);
                                        return;
                                    }

                                    x.Outcome.Exact("committed")
                                        .After.Contains("pk pk_calc (id,calc)");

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
                "[Integration] DB の主キーに入っている計算列を残したまま主キーへ列を足す主キーの変更だけを選ぶ：どの方言も主キーの変更を外さず、必ず断られるとも知らせない",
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
            .Expect(e => e.Excluded.Empty().Refused.Empty())
            .Tagged(RowTag.Ledger("m4-pb1"));

        // 主キーの無い表へ、NULL 許容の計算列を含む主キーを付ける。DB の今の主キーに無い計算列を新しい主キーへ入れる形なので、
        // DB が断る方言（SQL Server の NULL 許容の計算列・MySQL の仮想の生成列）は断られると名指しし、受ける方言は
        // 主キーに入る計算列へ NOT NULL 化の列の変更を足さない（網だけ）
        string[] keylessRefusing = [DialectNames.SqlServer, DialectNames.MySql];

        yield return Row(
                "plan-pk-change-onto-computed-column-on-table-without-primary-key",
                "計算列（NULL 許容）を含む主キーを主キーの無い表へ付ける主キーの変更だけを選ぶ：DB が断る方言は断られると名指しし、受ける方言は NOT NULL 化を足さない",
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
                                x.Excluded.Empty()
                                    .Refused.Exact(
                                        "AlterPrimaryKey pk_nk: ComputedColumnInPrimaryKey * (pk_nk.calc*)"
                                    );
                                return;
                            }

                            x.Excluded.Empty().Refused.Empty().Sections.Absent("AlterColumn: *");
                        }
                    );
                }
            })
            .Tagged(RowTag.Ledger("m4-pb1"));

        // 計算列が NULL の行を持つ表で、計算列を新しい主キーへ入れる。計画は DB の計算列を NOT NULL にする文を作らないので、受ける方言では
        // 主キーの付与そのものが NULL の行で断られる。トランザクションの方言（PostgreSQL・SQLite）は警告なしに巻き戻るので
        // ExpectsUnwarnedFailure つきの行、暗黙コミットの方言（Oracle）は名指しするので免除なしの行（表明 1 を生かす）に分ける。
        // SQL Server・MySQL は断られると名指しするので、免除なしの行で流す
        string[] transactional = [DialectNames.PostgreSql, DialectNames.Sqlite];
        string[] warned = [DialectNames.SqlServer, DialectNames.MySql, DialectNames.Oracle];

        yield return ComputedNullKeyRow(
                "realdb-pk-change-onto-computed-column-with-null-row-names-primary-key",
                "[Integration] 計算列が NULL の行を持つ表の主キーを (id, calc) へ広げる主キーの変更だけを選ぶ：暗黙コミットの方言（Oracle）は付与が断られて名指しした主キーだけが外れたまま残り、DB が受けない方言は断られると名指しして止まる",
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
                    "暗黙コミットの方言の名指しと、断られると名指しする方言は、表明 1 を免除しない行 realdb-pk-change-onto-computed-column-with-null-row-names-primary-key が受け持つ"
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
    /// 計算列が NULL の行を持つ表の主キーを (id, calc) へ広げる主キーの変更だけを選ぶ行（<paramref name="dialects"/> だけ）。DB が受けない方言は断られると
    /// 名指しして DB は変わらず、受ける方言は付与が NULL の行で断られる（暗黙コミットの方言は名指しした主キーだけが外れたまま残り、トランザクションの方言は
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
                                x.Excluded.Empty().Refused.Exact(ComputedKeyRefused);
                                return;
                            }

                            x.Excluded.Empty().Refused.Empty().Sections.Absent("AlterColumn: *");
                            ExpectNoticeOf(x, dialect, "Changed(pk_calc): PRIMARY KEY");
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
                                    ExpectStoppedUnchanged(x);
                                    return;
                                }

                                x.Outcome.Exact($"failed: *{ComputedNullKeyErrors[dialect]}*");

                                if (SyncPlanExpectationCapabilities.Get(dialect).TransactionalDdl)
                                {
                                    x.Unchanged();
                                    return;
                                }

                                // 暗黙コミットの方言は主キーを外した後に付与が断られ、知らせた主キーだけが外れたまま残る
                                x.Warnings.Empty().Detached.Exact("Changed(pk_calc): PRIMARY KEY");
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

    /// <summary>計算列 calc を入れる主キーの変更が必ず断られることの名指し</summary>
    private const string ComputedKeyRefused =
        "AlterPrimaryKey pk_calc: ComputedColumnInPrimaryKey * (pk_calc.calc*)";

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
    /// 暗黙コミットの方言は保守側（名指し）に倒して名指ししてよい（対照は結果だけを書く）。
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
                            ExpectNoticeOf(x, dialect, "Changed(gt): fk_gt");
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
                    .PlanDiffersFromNet(LostGeneratedColumnReason, DialectNames.Sqlite)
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
                                        x.Detached.Exact("Changed(gt): fk_gt");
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
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(dialect, x => ExpectNoticeOf(x, dialect, "Changed(gt): fk_gt"));
                }
            })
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
                });
            })
            .Tagged(
                RowTag.Control(
                    "plan-row-dependent-change-drop-computed-source-names-collateral-fk",
                    "同じ図で式が読まない列の削除は DB が受けることを照らす（計算列のある表の列の削除を DB が断るのは式が読む列だけ）"
                )
            );

        // 計算列そのものの削除と、計算列の無い表の列の削除は、どちらも 5 方言の DB が受ける
        foreach (
            var (id, title, withComputed, dropped) in new[]
            {
                (
                    "plan-row-dependent-change-drop-of-computed-column-itself-commits",
                    "[Integration] 計算列そのものを消し、別の外部キーを作り直す：5 方言ともコミットする",
                    true,
                    "c"
                ),
                (
                    "plan-row-dependent-change-drop-column-of-table-without-computed-columns-commits",
                    "[Integration] 計算列の無い表の列を消し、別の外部キーを作り直す：5 方言ともコミットする",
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
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(dialect, x => ExpectNoticeOf(x, dialect, "Changed(gt): fk_gt"));
                    }
                })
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
                    });
                })
                .Tagged(
                    RowTag.Control(
                        "plan-row-dependent-change-drop-computed-source-names-collateral-fk",
                        withComputed
                            ? "計算列そのものの削除は、DB が受ける"
                            : "計算列の無い表の列の削除は、DB が受ける"
                    )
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

    /// <summary>実 SQLite の計画だけが、式を落とすことを告げる理由</summary>
    private const string LostGeneratedColumnReason =
        "網の図の DDL は計算列を式なしで書き、式を落とす警告は取込が持ち帰る定義の原文から出る";

    /// <summary>
    /// DDL が普通の列で作った表 pk_calc を、計算列 calc を持つ表へ作り直して 1 行（id, base は <paramref name="values"/>）入れる文。
    /// 主キーは <paramref name="primaryKey"/> の列（既定は id だけ）。<paramref name="uniqueName"/> があれば、その名前の一意制約を <paramref name="uniqueColumns"/> の列（既定は calc だけ）に張る
    /// </summary>
    private static string RecreateComputedPrimaryKeyTableSql(
        string dialect,
        string shape,
        string values = "1, 1",
        string[]? primaryKey = null,
        string? uniqueName = null,
        string[]? uniqueColumns = null
    )
    {
        var type = X.IntType(dialect);
        var q = (string identifier) => X.Quote(dialect, identifier);
        var unique = uniqueName is null
            ? ""
            : $", CONSTRAINT {q(uniqueName)} UNIQUE ({string.Join(", ", (uniqueColumns ?? ["calc"]).Select(q))})";
        var key = string.Join(", ", (primaryKey ?? ["id"]).Select(q));

        return $"DROP TABLE {q("pk_calc")};\n"
            + $"CREATE TABLE {q("pk_calc")} ({q("id")} {type} NOT NULL, {q("base")} {type} NULL, "
            + $"{ComputedColumnDefinition(dialect, shape)}, CONSTRAINT {q("PK_pk_calc")} PRIMARY KEY ({key}){unique});\n"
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
