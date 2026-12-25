using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 差分の段と実 DB の段の期待の行（既定のスキーマで修飾した表の名前を持つ図）。取込は既定のスキーマの表をスキーマ無しで返すので、図の
/// <c>dbo.t</c>・<c>public.t</c> は DB の <c>t</c> と同じ表とみなす
/// </summary>
/// <remarks>
/// 図の表は、親 <c>ds_p</c>（id・u）と子 <c>ds_c</c>（id・v・x）、外部キー <c>fk_ds</c>（v → id）、一意制約 <c>uq_ds</c>（u）。既定の
/// スキーマの名前を宣言しない方言（MySQL・Oracle・SQLite）は、修飾した名前と修飾の無い名前を別の表として扱う。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>既定のスキーマで修飾した表の行の札</summary>
    private static RowTag DefaultSchemaNameTag => RowTag.Ledger("m7-dm1-default-schema-name");

    /// <summary>実 DB の段を持つ行の札（既定のスキーマの名前を宣言しない方言は流さない）</summary>
    private static RowTag DefaultSchemaNameRealTag =>
        new[] { DialectNames.MySql, DialectNames.Oracle, DialectNames.Sqlite }.Aggregate(
            DefaultSchemaNameTag,
            (tag, dialect) =>
                tag.Except(
                    dialect,
                    "既定のスキーマの名前を宣言しないので、修飾した名前は別の表になる（plan-default-schema-name-*-is-same-table の行が網で受ける）"
                )
        );

    /// <summary>実 DB の段を持つ行の数（既定のスキーマの名前を宣言する方言ごと）</summary>
    private const int DefaultSchemaNameRealRowCount = 4;

    /// <summary>既定のスキーマの名前を宣言する方言</summary>
    private static string[] DefaultSchemaDialects =>
        [DialectNames.SqlServer, DialectNames.PostgreSql];

    /// <summary>既定のスキーマで修飾した表の行</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DefaultSchemaNameRows()
    {
        foreach (
            var (slug, parent, child, upper) in ((string, bool, bool, bool)[])
                [
                    ("parent", true, false, false),
                    ("child", false, true, false),
                    ("both", true, true, false),
                    ("both-in-other-case", true, true, true),
                ]
        )
        {
            yield return Row(
                    $"plan-default-schema-name-{slug}-is-same-table",
                    "既定のスキーマで修飾した表を持つ図は、修飾の無い DB の表と差分が無い（既定のスキーマを宣言しない方言は別の表）",
                    AllDialects
                )
                .LiveWith(w => DefaultSchemaTables(w.Live, w.Capability))
                .TargetWith(w => DefaultSchemaTables(w.Target, w.Capability, parent, child, upper))
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (DefaultSchemaDialects.Contains(dialect))
                                {
                                    x.Diff.Empty();
                                    return;
                                }

                                foreach (
                                    var (table, qualified) in DefaultSchemaQualifiedTables(
                                        parent,
                                        child
                                    )
                                )
                                {
                                    var name = DefaultSchemaName(dialect, table, qualified, upper);
                                    x.Diff.Contains($"AddTable {name} *", $"DropTable {table} *");
                                }
                            }
                        );
                    }
                })
                .Tagged(DefaultSchemaNameTag);
            yield return Row(
                    $"realdb-default-schema-name-{slug}-syncs-changes",
                    "[Integration] 既定のスキーマで修飾した表を持つ図の変更（列・一意制約・外部キー・表の追加）は、DB の同じ表へ当たる",
                    DefaultSchemaDialects
                )
                .LiveWith(w => DefaultSchemaTables(w.Live, w.Capability))
                .TargetWith(w =>
                {
                    DefaultSchemaTables(w.Target, w.Capability, parent, child, upper);
                    DefaultSchemaChanges(w.Target, w.Capability, parent, child, upper);
                })
                .Expect(e =>
                    e.Diff.Absent("DropTable *", "AddTable *ds_p *", "AddTable *ds_c *")
                        .Excluded.Empty()
                        .Warnings.Empty()
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                        e.Outcome.Exact("committed")
                            .AfterDiff.Empty()
                            .After.Contains("*ds_c*n*", "*ds_new*")
                    )
                )
                .Tagged(DefaultSchemaNameRealTag);
        }

        yield return Row(
                "plan-default-schema-name-logical-constraints-keep-database-ones",
                "既定のスキーマで修飾した表の論理の外部キー・一意制約は、修飾の無い DB の表の同じ列の制約の削除を出さない（既定のスキーマを宣言しない方言は別の表）",
                AllDialects
            )
            .LiveWith(w => DefaultSchemaTables(w.Live, w.Capability))
            .TargetWith(w =>
            {
                DefaultSchemaTables(w.Target, w.Capability, true, true);
                w.Target.Relationships.Single().IsLogical = true;
                w.Target[DefaultSchemaName(w.Capability, "ds_p", qualified: true)]
                    .UniqueConstraints.Single()
                    .IsLogical = true;
            })
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (DefaultSchemaDialects.Contains(dialect))
                            {
                                x.Diff.Empty();
                                return;
                            }

                            x.Diff.Contains("DropTable ds_p *", "DropTable ds_c *");
                        }
                    );
                }
            })
            .Tagged(DefaultSchemaNameTag);

        yield return Row(
                "plan-default-schema-name-beside-plain-name-is-refused",
                "修飾した名前と修飾の無い名前の両方を持つ図は、同じ表を 2 回書いたとして両方の名前を出して断る（既定のスキーマを宣言しない方言は別の表）",
                AllDialects
            )
            .LiveWith(w => DefaultSchemaTables(w.Live, w.Capability))
            .TargetWith(w =>
            {
                DefaultSchemaTables(w.Target, w.Capability);
                w.Target.Table(
                    DefaultSchemaName(w.Capability, "ds_p", qualified: true),
                    S.Pk("id", X.IntType(w.Capability))
                );
            })
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    var name = DefaultSchemaName(dialect, "ds_p", qualified: true);
                    e.For(
                        dialect,
                        x =>
                        {
                            if (DefaultSchemaDialects.Contains(dialect))
                            {
                                x.Exception.Single($"*{name}*");
                                return;
                            }

                            x.Diff.Single($"AddTable {name} *").Diff.Absent("DropTable *");
                        }
                    );
                }
            })
            .Tagged(DefaultSchemaNameTag);

        foreach (
            var (slug, live, target, description) in ((string, string, string, string)[])
                [
                    (
                        "other-schema",
                        "ds_p",
                        "app.ds_p",
                        "既定でないスキーマの表は、修飾の無い DB の表と別の表"
                    ),
                    (
                        "dotted-rest",
                        "app.ds_p",
                        "{default}.app.ds_p",
                        "スキーマを外した残りに . がある名前（表 app.ds_p）は、スキーマ app の表 ds_p と別の表"
                    ),
                ]
        )
        {
            yield return Row(
                    $"plan-default-schema-name-{slug}-is-another-table",
                    description,
                    AllDialects
                )
                .LiveWith(w => w.Live.Table(live, S.Pk("id", X.IntType(w.Capability))))
                .TargetWith(w =>
                    w.Target.Table(
                        DefaultSchemaPlaceholder(w.Capability, target),
                        S.Pk("id", X.IntType(w.Capability))
                    )
                )
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                                x.Diff.Contains(
                                    $"AddTable {DefaultSchemaPlaceholder(dialect, target)} *",
                                    $"DropTable {live} *"
                                )
                        );
                    }
                })
                .Tagged(DefaultSchemaNameTag);
        }
    }

    private static string DefaultSchemaPlaceholder(string dialect, string name) =>
        name.StartsWith("{default}.", StringComparison.Ordinal)
            ? NameCollisionScenarios.DefaultSchemaQualified(dialect, name["{default}.".Length..])
            : name;

    /// <summary>図の表の名前（<paramref name="upper"/> なら全部を大文字にする）</summary>
    private static string DefaultSchemaName(
        string dialect,
        string table,
        bool qualified,
        bool upper = false
    )
    {
        var name = qualified
            ? NameCollisionScenarios.DefaultSchemaQualified(dialect, table)
            : table;

        return upper ? name.ToUpperInvariant() : name;
    }

    /// <summary>修飾した表</summary>
    private static IEnumerable<(string Table, bool Qualified)> DefaultSchemaQualifiedTables(
        bool parent,
        bool child
    ) =>
        ((string, bool)[])
            [
                .. parent ? [("ds_p", true)] : Array.Empty<(string, bool)>(),
                .. child ? [("ds_c", true)] : Array.Empty<(string, bool)>(),
            ];

    private static void DefaultSchemaTables(
        ExpectationSchema s,
        string dialect,
        bool parentQualified = false,
        bool childQualified = false,
        bool upper = false
    )
    {
        var type = X.IntType(dialect);
        var parent = DefaultSchemaName(dialect, "ds_p", parentQualified, upper);
        var child = DefaultSchemaName(dialect, "ds_c", childQualified, upper);
        s.Table(parent, S.Pk("id", type), S.NotNull("u", type));
        s.Table(child, S.Pk("id", type), S.NotNull("v", type), S.NotNull("x", type));
        s.Unique(parent, "uq_ds", "u");
        s.Fk(parent, child, "fk_ds", ("id", "v"));
    }

    /// <summary>列 n・一意制約 uq_ds_x・外部キー fk_ds_x と、修飾した名前の新しい表 ds_new を足す</summary>
    private static void DefaultSchemaChanges(
        ExpectationSchema s,
        string dialect,
        bool parentQualified,
        bool childQualified,
        bool upper
    )
    {
        var type = X.IntType(dialect);
        var parent = DefaultSchemaName(dialect, "ds_p", parentQualified, upper);
        var child = DefaultSchemaName(dialect, "ds_c", childQualified, upper);
        s[child].Columns.Add(S.Nullable("n", type));
        s.Unique(child, "uq_ds_x", "x");
        s.Fk(parent, child, "fk_ds_x", ("u", "x"));
        var added = DefaultSchemaName(dialect, "ds_new", qualified: true);
        s.Table(added, S.Pk("id", type), S.NotNull("v", type));
        s.Fk(parent, added, "fk_ds_new", ("id", "v"));
    }
}
