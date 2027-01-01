using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行（外部キーを足す文の型の答え × 外部キーを足す場面）
/// </summary>
/// <remarks>
/// 答えは <see cref="ForeignKeyAdditionVerdict"/> の 5 つで、方言ごとに 1 組の型を持つ（<see cref="AdditionTypes"/>）。その答えの組が無い方言は
/// 札で外す。期待は答えの意味から書き、製品の宣言を読まない。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>答えごとの、子の型・親の型と、それぞれの列へ入れる値（リテラル。両方の型が持てる値が在れば同じ値）</summary>
    /// <remarks>
    /// 「分からない」のほかの組は実測の答え（<see cref="SyncForeignKeyAdditionFacts"/>）に在る。「分からない」の組は、PostgreSQL と Oracle では
    /// 測っていない組、MySQL では行も入ると測ったが製品が言い切らない組。
    /// </remarks>
    private static (
        ForeignKeyAdditionVerdict Answer,
        string Dialect,
        string Child,
        string Parent,
        string ChildValue,
        string ParentValue
    )[] AdditionTypes =>
        [
            (
                ForeignKeyAdditionVerdict.Accepts,
                DialectNames.PostgreSql,
                "integer",
                "numeric(12,4)",
                "1",
                "1"
            ),
            (
                ForeignKeyAdditionVerdict.Accepts,
                DialectNames.MySql,
                "varchar(20)",
                "varchar(10)",
                "'a'",
                "'a'"
            ),
            (
                ForeignKeyAdditionVerdict.Accepts,
                DialectNames.Oracle,
                "NUMBER(12,2)",
                "NUMBER(10)",
                "1",
                "1"
            ),
            (ForeignKeyAdditionVerdict.Accepts, DialectNames.Sqlite, "TEXT", "INTEGER", "1", "1"),
            (
                ForeignKeyAdditionVerdict.RefusesLaterRows,
                DialectNames.Oracle,
                "CHAR(20 CHAR)",
                "CHAR(10 CHAR)",
                "'a'",
                "'a'"
            ),
            (
                ForeignKeyAdditionVerdict.RefusesExistingRows,
                DialectNames.MySql,
                "decimal(12,2)",
                "decimal(10,2)",
                "1",
                "1"
            ),
            (ForeignKeyAdditionVerdict.Refuses, DialectNames.SqlServer, "bigint", "int", "1", "1"),
            (
                ForeignKeyAdditionVerdict.Refuses,
                DialectNames.PostgreSql,
                "uuid",
                "text",
                "'00000000-0000-0000-0000-000000000001'",
                "'00000000-0000-0000-0000-000000000001'"
            ),
            (ForeignKeyAdditionVerdict.Refuses, DialectNames.MySql, "bigint", "int", "1", "1"),
            (
                ForeignKeyAdditionVerdict.Refuses,
                DialectNames.Oracle,
                "NVARCHAR2(10)",
                "VARCHAR2(10)",
                "'a'",
                "'a'"
            ),
            (
                ForeignKeyAdditionVerdict.Unknown,
                DialectNames.PostgreSql,
                "cidr",
                "inet",
                "'10.0.0.1'",
                "'10.0.0.1'"
            ),
            (
                ForeignKeyAdditionVerdict.Unknown,
                DialectNames.MySql,
                "bit(8)",
                "bit(6)",
                "b'1'",
                "b'1'"
            ),
            (
                ForeignKeyAdditionVerdict.Unknown,
                DialectNames.Oracle,
                "NUMBER(10)",
                "RAW(16)",
                "1",
                "HEXTORAW('01')"
            ),
        ];

    /// <summary>答え × 場面の行</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > ForeignKeyAdditionAnswerRows() =>
        Enum.GetValues<ForeignKeyAdditionVerdict>()
            .SelectMany(answer =>
                (ScenarioRow<SyncPlanExpectationInput>[])
                    [InitiallyAddedRow(answer), ReaddedForSyncRow(answer)]
            );

    /// <summary>答えの組を持つ方言（製品の宣言の並び）</summary>
    private static string[] DialectsOf(ForeignKeyAdditionVerdict answer) =>
        [.. AdditionTypes.Where(t => t.Answer == answer).Select(t => t.Dialect)];

    /// <summary>方言と答えの型の組</summary>
    private static (string Child, string Parent, string ChildValue, string ParentValue) TypesOf(
        ForeignKeyAdditionVerdict answer,
        string dialect
    )
    {
        var types = AdditionTypes.Single(t => t.Answer == answer && t.Dialect == dialect);
        return (types.Child, types.Parent, types.ChildValue, types.ParentValue);
    }

    /// <summary>行の Id に入れる答えの名前</summary>
    private static string NameOf(ForeignKeyAdditionVerdict answer) =>
        answer switch
        {
            ForeignKeyAdditionVerdict.Accepts => "accepted",
            ForeignKeyAdditionVerdict.RefusesLaterRows => "later-rows-refused",
            ForeignKeyAdditionVerdict.RefusesExistingRows => "existing-rows-refused",
            ForeignKeyAdditionVerdict.Refuses => "refused",
            ForeignKeyAdditionVerdict.Unknown => "unknown",
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, null),
        };

    /// <summary>答えの組が無い方言を外した札</summary>
    private static RowTag AdditionAnswerTag(ForeignKeyAdditionVerdict answer) =>
        AllDialects
            .Except(DialectsOf(answer))
            .Aggregate(
                RowTag.Reason(
                    RowTagKind.NewFeature,
                    "外部キーを足す文の型の答えごとに、選択・付け直し・作り直しの扱いを確かめる"
                ),
                (tag, dialect) =>
                    tag.Except(
                        dialect,
                        $"外部キーを足す文の答えが「{NameOf(answer)}」の型の組が無い"
                    )
            );

    /// <summary>
    /// 初めの選択の行：型の組の違う両端に外部キーを足す図を、初めの選択のまま流す
    /// </summary>
    /// <remarks>
    /// 初めから選ぶのは「受ける」と「分からない」だけ。「分からない」は DB の答えを知らないので計画の段だけで流す。
    /// </remarks>
    private static ScenarioRow<SyncPlanExpectationInput> InitiallyAddedRow(
        ForeignKeyAdditionVerdict answer
    )
    {
        var hold = answer switch
        {
            ForeignKeyAdditionVerdict.Refuses => "TypesRefused",
            ForeignKeyAdditionVerdict.RefusesExistingRows
            or ForeignKeyAdditionVerdict.RefusesLaterRows => "RowsMayBeRefused",
            _ => null,
        };
        var dialects = DialectsOf(answer);
        var row = Row(
                $"plan-fk-addition-initial-{NameOf(answer)}",
                "外部キーの型の答え: 型の違う両端に足す外部キーは、"
                    + (
                        hold is null
                            ? "断られると分かっていない組なので初めから選ぶ"
                            : "断られるか行を断る組なので初めから選ばない"
                    ),
                dialects
            )
            .LiveWith(w => Tables(w.Live, w.Capability, added: false))
            .TargetWith(w => Tables(w.Target, w.Capability, added: true))
            .Expect(e =>
            {
                if (hold is null)
                {
                    e.Holds.Empty()
                        .Diff.Single("AddForeignKey fa_c* sel=1 *")
                        .Excluded.Empty()
                        .Refused.Empty();
                }
                else
                {
                    e.Holds.Exact(
                            $"AddForeignKey fa_c*: {hold} fk_fa (fa_c.pid * > fa_p.id *) waits=[]"
                        )
                        .Diff.Single("AddForeignKey fa_c* sel=0 able=1 *")
                        .Sections.Empty();
                }
            });

        if (answer != ForeignKeyAdditionVerdict.Unknown)
        {
            row = row.OnRealDatabase(r =>
            {
                foreach (var dialect in dialects)
                {
                    var types = TypesOf(answer, dialect);
                    r.Setup(
                        X.Insert(dialect, "fa_p", ["id"], types.ParentValue)
                            + "\n"
                            + X.Insert(dialect, "fa_c", ["id", "pid"], $"1, {types.ChildValue}"),
                        dialect
                    );
                }

                r.Expect(e =>
                    e.Outcome.Exact("committed").After.Count("fk *", hold is null ? 1 : 0)
                );
            });
        }

        return row.Tagged(AdditionAnswerTag(answer));

        void Tables(ExpectationSchema schema, string dialect, bool added)
        {
            var (child, parent, _, _) = TypesOf(answer, dialect);
            schema.Table("fa_p", S.Pk("id", parent));
            schema.Table("fa_c", S.Pk("id", X.IntType(dialect)), S.NotNull("pid", child));

            if (added)
            {
                schema.Fk("fa_p", "fa_c", "fk_fa", ("id", "pid"));
            }
        }
    }

    /// <summary>
    /// 同期の都合で外す外部キーの行：参照される主キーを別の列へ移し（元の列には一意制約を足す）、子の列の型を答えの組へ変える
    /// </summary>
    /// <remarks>
    /// 外して付け直すのは、付け直しが通る「受ける」と「付くが後の行を断る」の 2 つだけ。ほかは外部キーを残し、主キーの解除か列の変更が断られて
    /// 何も変えずに止まる。どの答えでも、流した後の DB に外部キーが在る。
    /// </remarks>
    private static ScenarioRow<SyncPlanExpectationInput> ReaddedForSyncRow(
        ForeignKeyAdditionVerdict answer
    )
    {
        var readds =
            answer
            is ForeignKeyAdditionVerdict.Accepts
                or ForeignKeyAdditionVerdict.RefusesLaterRows;
        var dialects = DialectsOf(answer);

        return Row(
                $"plan-fk-addition-readd-{NameOf(answer)}",
                "外部キーの型の答え: 主キーを移す同期で子の列の型も変える外部キーは、"
                    + (
                        readds
                            ? "付け直しが通る組なので外して付け直す"
                            : "付け直しが通ると言い切れない組なので外さず、何も変えずに止まる"
                    ),
                dialects
            )
            .LiveWith(w => Tables(w.Live, w.Capability, changed: false))
            .TargetWith(w => Tables(w.Target, w.Capability, changed: true))
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                foreach (var dialect in dialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            x.Excluded.Empty();

                            if (dialect == DialectNames.Sqlite)
                            {
                                x.Rebuilds.Contains("*fa_c*");
                            }
                            else if (readds)
                            {
                                x.Sections.Contains("DropForeignKey: *", "AddForeignKey: *");
                            }
                            else
                            {
                                x.Sections.Absent("DropForeignKey: *", "AddForeignKey: *")
                                    .Warnings.Contains("ForeignKeyColumnTypeMismatch(fa_c): fk_fa");

                                // 主キーの解除と、外部キーを張ったままの列の変更を必ず断る（ほかの方言も主キーの解除は断られるが、名指ししない）
                                if (dialect == DialectNames.MySql)
                                {
                                    x.Refused.Unordered(
                                        "AlterPrimaryKey fa_p*: PrimaryKeyHeldByForeignKey*(fa_c.fk_fa)",
                                        "AlterColumn fa_c.pid*: ColumnHeldByForeignKey*(fa_c.fk_fa > fa_c.pid *)"
                                    );
                                }
                            }
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                foreach (var dialect in dialects)
                {
                    // 流す前の子の列は親と同じ型
                    var value = TypesOf(answer, dialect).ParentValue;
                    r.Setup(
                        X.Insert(dialect, "fa_p", ["id", "code"], $"{value}, 1")
                            + "\n"
                            + X.Insert(dialect, "fa_c", ["id", "pid"], $"1, {value}"),
                        dialect
                    );
                }

                r.Expect(e =>
                {
                    e.After.Count("fk *", 1);

                    if (readds)
                    {
                        e.Outcome.Exact("committed").AfterDiff.Empty();
                    }
                    else
                    {
                        e.Outcome.Exact("failed: *").Unchanged();
                    }
                });
            })
            .Tagged(AdditionAnswerTag(answer));

        void Tables(ExpectationSchema schema, string dialect, bool changed)
        {
            var (child, parent, _, _) = TypesOf(answer, dialect);
            var type = X.IntType(dialect);
            schema.Table(
                "fa_p",
                changed ? S.NotNull("id", parent) : S.Pk("id", parent),
                changed ? S.Pk("code", type) : S.NotNull("code", type)
            );
            schema.Table("fa_c", S.Pk("id", type), S.NotNull("pid", changed ? child : parent));
            schema.Fk("fa_p", "fa_c", "fk_fa", ("id", "pid"));

            if (changed)
            {
                schema.Unique("fa_p", "uq_fa", "id");
            }
        }
    }
}
