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

/// <summary>残す外部キーが使うキーを外す変更の期待の行（どの方言も断り、外部キーも消す同期は通る）</summary>
/// <remarks>
/// <para>
/// 計画は、利用者が選んだ一意制約の削除をそのまま流す。DB が断って止まり（SQLite は同期の後の検査で断る）、DB は変わらない。受け皿
/// （<see cref="SyncKeyFacts"/>）の、外部キーの形ごとの実 DB の答え。
/// </para>
/// <para>
/// MySQL の主キーの解除は、代わりに使える索引が 1 本も無いときだけ、計画が「必ず断られる」と名指しする。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>キーの事実の受け皿の台帳の項目</summary>
    private const string KeyFactsItem = "dn4-key-facts";

    /// <summary>図のスキーマの名前で読む表の形</summary>
    private const string InDiagramSchema = "diagram-schema";

    /// <summary>MySQL の主キーの解除の名指しの台帳の項目</summary>
    private const string HeldPrimaryKeyItem = "dn4-primary-key-held";

    /// <summary>残す外部キーが使うキーを外す行</summary>
    private static IEnumerable<ExpectationRow> RealKeyInUseRows() =>
        [.. ReferencedUniqueDropRows(), .. MySqlHeldPrimaryKeyRows()];

    /// <summary>参照されている一意制約の削除 × 外部キーの形</summary>
    private static IEnumerable<ExpectationRow> ReferencedUniqueDropRows()
    {
        (
            string Id,
            string Description,
            string Prefix,
            string[] Dialects,
            Action<S> ForeignKeys,
            Action<S>? AlsoDrop
        )[] forms =
        [
            (
                "self-reference",
                "自分の表を参照する外部キー",
                "",
                AllDialects,
                s => s.Fk("ku_c", "ku_c", "fk_ku", ("a", "ref_a")),
                null
            ),
            (
                "composite",
                "複合の外部キー",
                "",
                AllDialects,
                s => s.Fk("ku_p", "ku_c", "fk_ku", ("a", "ref_a"), ("b", "ref_b")),
                null
            ),
            (
                "same-definition-twice",
                "同じ定義の 2 本の外部キー",
                "",
                [.. AllDialects.Where(d => d != DialectNames.Oracle)],
                s =>
                {
                    s.Fk("ku_p", "ku_c", "fk_ku", ("a", "ref_a"));
                    s.Fk("ku_p", "ku_c", "fk_ku2", ("a", "ref_a"));
                },
                null
            ),
            (
                "other-schema",
                "名前にスキーマの付いた表どうしの外部キー",
                "sales.",
                [DialectNames.SqlServer],
                s => s.Fk("sales.ku_p", "sales.ku_c", "fk_ku", ("a", "ref_a")),
                null
            ),
            (
                InDiagramSchema,
                "図のスキーマの名前で読む表どうしの外部キー",
                "",
                DefaultSchemaDialects,
                s => s.Fk("ku_p", "ku_c", "fk_ku", ("a", "ref_a")),
                null
            ),
            (
                "foreign-key-dropped-too",
                "一緒に消す外部キー",
                "",
                AllDialects,
                s => s.Fk("ku_p", "ku_c", "fk_ku", ("a", "ref_a")),
                s => s.Relationships.Clear()
            ),
            (
                "child-table-dropped-too",
                "一緒に消す子の表の外部キー",
                "",
                AllDialects,
                s => s.Fk("ku_p", "ku_c", "fk_ku", ("a", "ref_a")),
                s =>
                {
                    s.Relationships.Clear();
                    s.Entities.Remove(s["ku_c"]);
                }
            ),
        ];

        foreach (var form in forms)
        {
            var parent = form.Id == "self-reference" ? "ku_c" : form.Prefix + "ku_p";
            var row = Row(
                $"realdb-key-in-use-{form.Id}",
                $"[Integration] 参照されている一意制約を外す同期の、{form.Description}の答え",
                form.Dialects
            );

            if (form.Id == InDiagramSchema)
            {
                row = row.InTableSchema(DiagramSchema);
            }

            yield return row.LiveWith(w =>
                {
                    var type = X.IntType(w.Capability);

                    foreach (var table in new[] { "ku_p", "ku_c" })
                    {
                        w.Live.Table(
                            form.Prefix + table,
                            S.Pk("id", type),
                            S.NotNull("a", type),
                            S.NotNull("b", type),
                            S.Nullable("ref_a", type),
                            S.Nullable("ref_b", type)
                        );
                    }

                    w.Live.Unique(parent, "uq_ku", form.Id == "composite" ? ["a", "b"] : ["a"]);
                    form.ForeignKeys(w.Live);
                })
                .TargetFromLive(s =>
                {
                    s[parent].UniqueConstraints.Clear();
                    form.AlsoDrop?.Invoke(s);
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                {
                    if (form.Prefix.Length > 0 || form.Id == InDiagramSchema)
                    {
                        r.Prepare(
                                "IF SCHEMA_ID(N'sales') IS NULL EXEC(N'CREATE SCHEMA [sales]');",
                                DialectNames.SqlServer
                            )
                            .Prepare(
                                RealPostgreSqlScenarios.RecreateSalesSchemaSql,
                                DialectNames.PostgreSql
                            )
                            .Teardown(
                                RealPostgreSqlScenarios.DropSalesSchemaSql,
                                DialectNames.PostgreSql
                            );
                    }

                    r.Expect(e =>
                    {
                        if (form.AlsoDrop is not null)
                        {
                            e.Outcome.Exact("committed");
                            e.AfterDiff.Empty();
                            return;
                        }

                        foreach (var dialect in form.Dialects)
                        {
                            e.For(dialect, x => x.Outcome.Exact(KeyInUseError(dialect)));
                        }

                        e.Unchanged();
                    });
                })
                .Tagged(ReferencedUniqueDropTag(form.Id));
        }

        static string KeyInUseError(string dialect) =>
            dialect switch
            {
                DialectNames.SqlServer => "failed: *is being referenced by table*",
                DialectNames.PostgreSql => "failed: *other objects depend on it*",
                DialectNames.MySql => "failed: *Cannot drop index*",
                DialectNames.Oracle => "failed: *ORA-02273*",
                _ => "failed: *foreign key mismatch*",
            };
    }

    /// <summary>行の札（方言を外す形は理由つき）</summary>
    private static RowTag ReferencedUniqueDropTag(string form)
    {
        var tag = RowTag.Ledger(KeyFactsItem);

        return form switch
        {
            "same-definition-twice" => tag.Except(
                DialectNames.Oracle,
                "Oracle は同じ定義の外部キーを 2 本持てない（ORA-02275）"
            ),
            InDiagramSchema => tag.Except(
                    DialectNames.MySql,
                    "取込は接続先のデータベースの表だけを読み、図のスキーマの名前を使わない"
                )
                .Except(
                    DialectNames.Oracle,
                    "取込は接続したユーザーのスキーマの表だけを読み、図のスキーマの名前を使わない"
                )
                .Except(DialectNames.Sqlite, "スキーマを持たない"),
            "other-schema" => tag.Except(
                    DialectNames.PostgreSql,
                    "取込は 1 つのスキーマ（図のスキーマの名前。無ければ public）の表だけを読むので、比べる表に別のスキーマの名前は付かない"
                )
                .Except(
                    DialectNames.MySql,
                    "取込は接続先のデータベースの表だけを読み、名前にデータベースを付けないので、比べる表に修飾の付いた名前が無い"
                )
                .Except(
                    DialectNames.Oracle,
                    "取込は接続したユーザーのスキーマの表だけを読み、名前にスキーマを付けないので、比べる表に修飾の付いた名前が無い"
                )
                .Except(DialectNames.Sqlite, "スキーマを持たない"),
            _ => tag,
        };
    }

    /// <summary>
    /// MySQL：残す外部キーが使う主キーの解除 × 外部キーの形と、代わりになりうる索引。端の列の型だけを変えるので、外部キーは付け直せず、計画が残す
    /// </summary>
    private static IEnumerable<ExpectationRow> MySqlHeldPrimaryKeyRows()
    {
        const string held = "AlterPrimaryKey *hp_p*: PrimaryKeyHeldByForeignKey*(";
        const string column = "AlterColumn hp_p.id*: ColumnHeldByForeignKey*";
        const string dropRefused = "failed: *Cannot drop index 'PRIMARY'*";
        const string LeadingColumnOnly = "leading-column-of-composite-key";

        static void ReferencedById(S s) => s.Fk("hp_p", "hp_c", "fk_hp", ("id", "ref"));

        // Holder は名指しする外部キー（null なら名指ししない）、Outcome が null なら断られる文は決めない
        (
            string Id,
            string Description,
            Action<S> Live,
            string? Setup,
            Action<S>? Target,
            string? Holder,
            string? Outcome
        )[] forms =
        [
            (
                "no-index",
                "代わりの索引が無い",
                ReferencedById,
                null,
                null,
                "hp_c.fk_hp",
                dropRefused
            ),
            (
                "self-reference",
                "自分の表を参照する",
                s => s.Fk("hp_p", "hp_p", "fk_hp", ("id", "k")),
                null,
                null,
                "hp_p.fk_hp",
                dropRefused
            ),
            (
                "same-definition-twice",
                "同じ定義の外部キーが 2 本ある",
                s =>
                {
                    ReferencedById(s);
                    s.Fk("hp_p", "hp_c", "fk_hp2", ("id", "ref"));
                },
                null,
                null,
                "hp_c.fk_hp",
                dropRefused
            ),
            (
                "cascade",
                "参照アクションが CASCADE の",
                s =>
                    s.Fk(
                        "hp_p",
                        "hp_c",
                        "fk_hp",
                        ForeignKeyReferentialAction.Cascade,
                        ("id", "ref")
                    ),
                null,
                null,
                "hp_c.fk_hp",
                dropRefused
            ),
            (
                "set-null",
                "参照アクションが SET NULL の",
                s =>
                    s.Fk(
                        "hp_p",
                        "hp_c",
                        "fk_hp",
                        ForeignKeyReferentialAction.SetNull,
                        ("id", "ref")
                    ),
                null,
                null,
                "hp_c.fk_hp",
                dropRefused
            ),
            (
                LeadingColumnOnly,
                "複合の主キーの先頭の列だけを参照する",
                s =>
                {
                    s.Col("hp_p", "k").IsPrimaryKey = true;
                    ReferencedById(s);
                },
                null,
                null,
                "hp_c.fk_hp",
                dropRefused
            ),
            (
                "composite-key",
                "複合の主キーの全部の列を参照する",
                s =>
                {
                    s.Col("hp_p", "k").IsPrimaryKey = true;
                    s.Fk("hp_p", "hp_c", "fk_hp", ("id", "ref"), ("k", "ref_k"));
                },
                null,
                null,
                "hp_c.fk_hp",
                dropRefused
            ),
            // 2 列目で始まる索引は代わりにならないが、測っていない形と同じに扱い、名指ししない
            (
                "composite-key-and-index-on-second-column",
                "複合の主キーの全部の列を参照し、2 列目で始まる索引がある",
                s =>
                {
                    s.Col("hp_p", "k").IsPrimaryKey = true;
                    s.Fk("hp_p", "hp_c", "fk_hp", ("id", "ref"), ("k", "ref_k"));
                    s.UnimportedIndex("hp_p", "k");
                },
                null,
                null,
                null,
                dropRefused
            ),
            (
                "index-behind-another-column",
                "参照する列が 2 列目の索引がある",
                s =>
                {
                    ReferencedById(s);
                    s.UnimportedIndex("hp_p", "k", "id");
                },
                null,
                null,
                "hp_c.fk_hp",
                dropRefused
            ),
            // 一意でない索引が親のキーの代わりになるかはサーバーの設定（restrict_fk_on_non_standard_key）で変わる。既定では断られるが、取込は
            // 設定を読まないので、名指ししない
            (
                "plain-index",
                "参照する列の一意でない索引がある",
                s =>
                {
                    ReferencedById(s);
                    s.UnimportedIndex("hp_p", "id");
                },
                null,
                null,
                null,
                dropRefused
            ),
            (
                "wider-index",
                "参照する列で始まる長い索引がある",
                s =>
                {
                    ReferencedById(s);
                    s.UnimportedIndex("hp_p", "id", "k");
                },
                null,
                null,
                null,
                dropRefused
            ),
            (
                "unique-constraint",
                "参照する列の一意制約がある",
                s =>
                {
                    ReferencedById(s);
                    s.Unique("hp_p", "uq_hp", "id");
                },
                null,
                null,
                null,
                null
            ),
            (
                "expression-index",
                "式の索引がある",
                ReferencedById,
                "CREATE INDEX `ix_hp` ON `hp_p` ((`id` + 1));",
                null,
                null,
                dropRefused
            ),
            (
                "foreign-key-dropped-too",
                "外部キーも一緒に消す",
                ReferencedById,
                null,
                s => s.Relationships.Clear(),
                null,
                "committed"
            ),
        ];

        foreach (var form in forms)
        {
            yield return HeldPrimaryKeyRow(
                    $"realdb-mysql-held-primary-key-{form.Id}",
                    $"[Integration] MySQL 同期: 残す外部キーが使う主キーの解除で、{form.Description}",
                    form.Live,
                    form.Target
                )
                .OnRealDatabase(r =>
                {
                    // 式の索引は図の側で書けないので、網では流さない
                    if (form.Setup is { } setup)
                    {
                        r.Setup(setup).RealOnly();
                    }

                    // 主キーの一部だけを参照する外部キーは、設定 restrict_fk_on_non_standard_key が OFF のときだけ作れる
                    if (form.Id == LeadingColumnOnly)
                    {
                        r.AdminSetup(AllowNonUniqueParentKeys)
                            .AdminTeardown(RestrictNonUniqueParentKeys);
                    }

                    r.Expect(e =>
                    {
                        if (form.Target is not null)
                        {
                            e.Refused.Empty();
                        }
                        else if (form.Holder is { } holder)
                        {
                            e.Refused.Unordered(held + holder + ")", column);
                        }
                        else
                        {
                            e.Refused.Exact(column);
                        }

                        e.Outcome.Exact(form.Outcome ?? "failed: *");

                        if (form.Outcome == dropRefused)
                        {
                            e.Unchanged();
                        }
                    });
                })
                .Tagged(HeldPrimaryKeyTag());
        }

        // 親の列を varbinary のまま伸ばす変更は必ず断られるとは言えないので、主キーの解除が先に流れる
        yield return Row(
                "realdb-mysql-held-primary-key-child-end",
                "[Integration] MySQL 同期: 主キーの列が、付け直せない外部キーの子の列になっている主キーを外す",
                DialectNames.MySql
            )
            .Live(s =>
            {
                s.Table("hp_c", S.Pk("id", "varbinary(10)"));
                s.Table("hp_p", S.Pk("id", "binary(10)"), S.NotNull("k", "int"));
                s.Fk("hp_c", "hp_p", "fk_hp", ("id", "id"));
            })
            .TargetFromLive(s =>
            {
                s.Col("hp_p", "id").IsPrimaryKey = false;
                s.Col("hp_p", "k").IsPrimaryKey = true;
                s.Col("hp_c", "id").DataType = "varbinary(20)";
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.Expect(e =>
                    e.Refused.Exact(held + "hp_p.fk_hp)").Outcome.Exact(dropRefused).Unchanged()
                )
            )
            .Tagged(HeldPrimaryKeyTag());

        // 相手の外部キーの子の列の変更も選べば、外して付け直せるので通る（一緒に選べば通る変更として答えることは、関係 N7 が見る）
        yield return HeldPrimaryKeyRow(
                "realdb-mysql-held-primary-key-child-column-change-not-selected",
                "[Integration] MySQL 同期: 残す外部キーが使う主キーの解除で、子の列の型の変更を選んでいない",
                ReferencedById,
                s =>
                {
                    s.Unique("hp_p", "uq_hp", "id");
                    s.Col("hp_c", "ref").DataType = "BIGINT";
                }
            )
            .Select(items =>
            {
                RealScenarios.SelectAll(items);
                items.Single(i => i.TableName == "hp_c").IsSelected = false;
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                    e.Refused.Unordered(held + "hp_c.fk_hp)", column)
                        .Outcome.Exact(dropRefused)
                        .Unchanged()
                )
            )
            .Tagged(HeldPrimaryKeyTag());

        yield return HeldPrimaryKeyRow(
                "plan-mysql-held-primary-key-without-index-facts",
                "必ず断られる変更: MySQL の索引を読めなかった取込では、代わりの索引が無いと言い切れないので、主キーの解除を名指ししない",
                ReferencedById,
                null
            )
            .Context(w => new SyncPlanContext
            {
                LiveEntities = w.Live.Entities,
                LiveRelationships = w.Live.Relationships,
            })
            .Expect(e => e.Refused.Exact(column))
            .Tagged(HeldPrimaryKeyTag());
    }

    /// <summary>主キーを id から k へ移し、id の型を変える行</summary>
    private static ExpectationRow HeldPrimaryKeyRow(
        string id,
        string description,
        Action<S> live,
        Action<S>? target
    ) =>
        Row(id, description, DialectNames.MySql)
            .Live(s =>
            {
                s.Table("hp_p", S.Pk("id", "INT"), S.NotNull("k", "INT"));
                s.Table(
                    "hp_c",
                    S.Pk("id", "INT"),
                    S.Nullable("ref", "INT"),
                    S.Nullable("ref_k", "INT")
                );
                live(s);
            })
            .TargetFromLive(s =>
            {
                s.Col("hp_p", "id").IsPrimaryKey = false;
                s.Col("hp_p", "k").IsPrimaryKey = true;
                s.Col("hp_p", "id").DataType = "BIGINT";
                target?.Invoke(s);
            })
            .Select(RealScenarios.SelectAll);

    /// <summary>行の札（MySQL だけ）</summary>
    private static RowTag HeldPrimaryKeyTag()
    {
        const string reason =
            "主キーの解除を名指しするのは、取込が索引の事実を持ち帰る MySQL だけ（ほかの方言は代わりに使える索引の決まりが違い、名指ししない）";

        return AllDialects
            .Where(d => d != DialectNames.MySql)
            .Aggregate(
                RowTag.Ledger(HeldPrimaryKeyItem),
                (tag, dialect) => tag.Except(dialect, reason)
            );
    }
}
