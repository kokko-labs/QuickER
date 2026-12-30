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
/// 計画の段と実 DB の段の期待の行（同期後も残る DB の制約と、方言の名前の範囲で同じ名前・Oracle では同じ定義になる制約の追加を、
/// 初めから選ばず、選べば計画に残したまま、必ず断られる変更として名指しする）
/// </summary>
/// <remarks>
/// 差分の既定の選び方は、制約の追加を選び、削除を選ばない。DB に残る制約と名前か定義が重なる追加は、SQL Server（2714）・MySQL（1826）・
/// PostgreSQL（42P07）・Oracle（ORA-02264・ORA-02275）が断る。その追加は初めから選ばず、選べば必ず断られると名指しし、削除も選べば両方が流れる。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>名前の重なりの行（形 × 既定の選び方・全部を選ぶ）</summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PlanNameCollisionRows() =>
        [
            .. NameCollisionRows(
                "fk-moved-to-other-child",
                "外部キーを同じ名前のまま別の子の表へ移す",
                NameCollisionScenarios.ForeignKeyMovedLive,
                NameCollisionScenarios.ForeignKeyMovedTarget,
                [DialectNames.SqlServer, DialectNames.MySql, DialectNames.Oracle],
                "AddForeignKey *",
                "NameHeld fk_mv (c2a.fk_mv)"
            ),
            .. NameCollisionRows(
                "uq-moved-to-other-table",
                "一意制約を同じ名前のまま別の表へ移す",
                NameCollisionScenarios.UniqueMovedLive,
                NameCollisionScenarios.UniqueMovedTarget,
                [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle],
                "AddUniqueConstraint *",
                "NameHeld uq_mv (t3a.uq_mv)"
            ),
            .. NameCollisionRows(
                "fk-renamed-same-definition",
                "外部キーの名前だけを変える（同じ定義の外部キーを 2 本持てない方言）",
                NameCollisionScenarios.ForeignKeyRenamedLive,
                NameCollisionScenarios.ForeignKeyRenamedTarget,
                [DialectNames.Oracle],
                "AddForeignKey *",
                "SameForeignKeyExists fk_new (c1.fk_old)"
            ),
            .. NameCollisionRows(
                "fk-named-like-unique-of-same-table",
                "一意制約を外して、同じ表に同じ名前の外部キーを足す（種類をまたぐ名前の範囲。MySQL は外部キーの列を先頭に持つ一意制約の索引を使うので通り、何も知らせない）",
                NameCollisionScenarios.UniqueThenForeignKeyLive,
                NameCollisionScenarios.UniqueThenForeignKeyTarget,
                KeyNameSchemaScopedDialects,
                "AddForeignKey *",
                "NameHeld uq_x (c4.uq_x)"
            ),
            .. NameCollisionRows(
                "fk-named-like-unique-of-other-table",
                "一意制約を外して、別の表に同じ名前の外部キーを足す（種類をまたぐ名前の範囲がスキーマの方言だけ）",
                NameCollisionScenarios.UniqueThenOtherForeignKeyLive,
                NameCollisionScenarios.UniqueThenOtherForeignKeyTarget,
                [DialectNames.SqlServer, DialectNames.Oracle],
                "AddForeignKey *",
                "NameHeld uq_y (t5.uq_y)"
            ),
            .. NameCollisionRows(
                "new-table-keeps-unique-name-of-old-table",
                "表の名前を変え、新しい表が古い表の一意制約の名前を引き継ぐ（表の追加が断られる）",
                NameCollisionScenarios.RenamedTableLive,
                NameCollisionScenarios.RenamedTableTarget,
                [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle],
                "AddTable *",
                "NameHeld uq_keep (old_t.uq_keep)"
            ),
            .. NameCollisionRows(
                "new-table-unique-named-like-live-fk",
                "新しい表の一意制約が、残る外部キーと同じ名前（表の追加が断られる・種類をまたぐ名前の範囲がスキーマの方言だけ）",
                NameCollisionScenarios.NewTableUniqueLikeForeignKeyLive,
                NameCollisionScenarios.NewTableUniqueLikeForeignKeyTarget,
                [DialectNames.SqlServer, DialectNames.Oracle],
                "AddTable *",
                "NameHeld fk_same (c6.fk_same)"
            ),
            .. OtherSchemaNameCollisionRows(),
            .. ExcludedLastColumnOtherSchemaRows(),
        ];

    /// <summary>
    /// 除外の周の中で外れる項目（列が残らない表の列の削除）と、別のスキーマの同じ名前の制約の重なりを組む網の行（区切り EL の除外の周 ×
    /// 4PB2 のスキーマの門）。列の削除を外すとその列の一意制約が残るが、同じ名前の一意制約を足す表が別のスキーマならどの方言も重ならない。
    /// 対照は同じスキーマの中の 2 つの表で、一意制約の名前がスキーマの中で一意な方言は、追加が必ず断られると名指しする
    /// </summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > ExcludedLastColumnOtherSchemaRows()
    {
        ScenarioRow<SyncPlanExpectationInput> Build(
            string id,
            string description,
            string droppedTable,
            string addTable,
            string[] colliding
        ) =>
            Row(id, description, AllDialects)
                .LiveWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Live.Table(droppedTable, S.NotNull("u", type));
                    w.Live.Table(addTable, S.Pk("id", type), S.NotNull("w", type));
                    w.Live.Unique(droppedTable, "uq_left", "u");
                })
                .TargetWith(w =>
                {
                    var type = X.IntType(w.Capability);
                    w.Target.Table(droppedTable);
                    w.Target.Table(addTable, S.Pk("id", type), S.NotNull("w", type));
                    w.Target.Unique(addTable, "uq_left", "w");
                })
                .Select(items =>
                    RealScenarios.SelectKinds(
                        items,
                        SchemaDiffKind.AddUniqueConstraint,
                        SchemaDiffKind.DropColumn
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
                                x.Warnings.Single($"TableLeftWithoutColumns({droppedTable}): u")
                                    .Excluded.Exact("DropColumn *");

                                if (colliding.Contains(dialect))
                                {
                                    x.Refused.Exact(
                                        $"AddUniqueConstraint {addTable}*: NameHeld uq_left ({droppedTable}.uq_left)"
                                    );
                                    return;
                                }

                                x.Refused.Empty();
                            }
                        );
                    }
                })
                .Tagged(RowTag.Ledger("fix-el"));

        yield return Build(
            "plan-name-collision-unique-with-excluded-last-column-drop-in-other-schema-same-table-name",
            "名前の重なり: スキーマ sa の表の最後の列の削除（列が残らないので外す）と、その列の一意制約と同じ名前の一意制約を別のスキーマ sb の同じ名前の表へ足す。外した列の削除の一意制約は残るが、スキーマが違うのでどの方言も受ける",
            "sa.t9",
            "sb.t9",
            []
        );

        yield return Build(
            "plan-name-collision-unique-with-excluded-last-column-drop-within-other-schema",
            "名前の重なり: スキーマ sb の表の最後の列の削除（列が残らないので外す）と、その列の一意制約と同じ名前の一意制約を同じスキーマの別の表へ足す。一意制約の名前がスキーマの中で一意な方言は、追加が必ず断られると名指しする",
            "sb.t9a",
            "sb.t9b",
            [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle]
        );
    }

    /// <summary>
    /// 名前の重なりを制約名が一意な範囲（スキーマ）の中だけで判定する網の行（4 回目の効果測定の 4PB2）
    /// </summary>
    /// <remarks>
    /// 修飾の無い表名は、SQL Server では dbo、PostgreSQL では public のスキーマの表とみなす。Oracle・MySQL は既定のスキーマの名前が図から
    /// 分からないので、修飾の無い名前と修飾した名前は同じスキーマとみなして重なると答える。修飾の違う 2 つ（sa と sb）はどの方言も重ならない。
    /// 方言ごとの名前の範囲は <see cref="SyncDialectCapabilities.ConstraintNameScope"/>（MySQL の一意制約と PostgreSQL の外部キーは表の中の範囲、
    /// SQLite は範囲なし）。実 DB の段は SQL Server だけ（ほかの方言の取込は既定のスキーマだけを読む）＝実 DB の行
    /// <c>realdb-name-collision-*-in-other-schema-sqlserver</c>。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > OtherSchemaNameCollisionRows() =>
        [
            .. NameCollisionRows(
                "uq-moved-to-other-schema",
                "一意制約を同じ名前のまま別のスキーマの表へ移す（修飾の違う 2 つ）",
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueLive(s, d, "sa.t3a"),
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueTarget(s, d, "sa.t3a"),
                [],
                "AddUniqueConstraint *",
                "NameHeld uq_os (sa.t3a.uq_os)",
                OtherSchemaTag
            ),
            .. NameCollisionRows(
                "uq-moved-from-unqualified-to-other-schema",
                "修飾の無い表の一意制約を同じ名前のまま別のスキーマの表へ移す（Oracle は既定のスキーマが分からないので重なるとみなす）",
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueLive(s, d, "t3a"),
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueTarget(s, d, "t3a"),
                [DialectNames.Oracle],
                "AddUniqueConstraint *",
                "NameHeld uq_os (t3a.uq_os)",
                OtherSchemaTag
            ),
            .. NameCollisionRows(
                "uq-moved-from-default-schema-qualified-to-unqualified",
                "既定のスキーマで修飾した表（SQL Server の dbo・PostgreSQL の public）の一意制約を同じ名前のまま修飾の無い表へ移す（同じスキーマなので外す）",
                NameCollisionScenarios.DefaultSchemaUniqueLive,
                NameCollisionScenarios.DefaultSchemaUniqueTarget,
                [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle],
                "AddUniqueConstraint *",
                "NameHeld uq_os (*.t3a.uq_os)",
                OtherSchemaControlTag("uq-moved-to-other-schema")
            ),
            .. NameCollisionRows(
                "uq-moved-within-other-schema",
                "既定でないスキーマの中で一意制約を同じ名前のまま別の表へ移す（同じスキーマなので外す）",
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueLive(s, d, "sb.t3a"),
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueTarget(s, d, "sb.t3a"),
                [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle],
                "AddUniqueConstraint *",
                "NameHeld uq_os (sb.t3a.uq_os)",
                OtherSchemaControlTag("uq-moved-to-other-schema")
            ),
            .. NameCollisionRows(
                "uq-moved-within-schema-spelled-in-other-case",
                "スキーマの名前の綴りが大文字小文字だけ違う表（SB.t3a と sb.t3b）の間で一意制約を同じ名前のまま移す（名前の同一性は SchemaNames の規則なので同じスキーマとみなして外す）",
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueLive(s, d, "SB.t3a"),
                (s, d) => NameCollisionScenarios.OtherSchemaUniqueTarget(s, d, "SB.t3a"),
                [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle],
                "AddUniqueConstraint *",
                "NameHeld uq_os (SB.t3a.uq_os)",
                OtherSchemaControlTag("uq-moved-to-other-schema")
            ),
            .. NameCollisionRows(
                "uq-dotted-name-moved-to-other-schema",
                "ドットを含む名前の一意制約（uq.os）を、ドットを 2 つ含む表 sa.t3.a から同じ名前のまま別のスキーマの表 sb.t3.b へ移す（スキーマは表名を最初の . で分けた成分で比べるので、修飾の違う 2 つはどの方言も外さない）",
                (s, d) => NameCollisionScenarios.DottedUniqueLive(s, d, "sa.t3.a"),
                (s, d) => NameCollisionScenarios.DottedUniqueTarget(s, d, "sa.t3.a"),
                [],
                "AddUniqueConstraint *",
                "NameHeld uq.os (sa.t3.a.uq.os)",
                OtherSchemaTag
            ),
            .. NameCollisionRows(
                "uq-dotted-name-moved-within-other-schema",
                "ドットを含む名前の一意制約（uq.os）を、ドットを 2 つ含む表 sb.u3.a から同じ名前のまま同じスキーマの表 sb.t3.b へ移す（最初の . で分けたスキーマ sb が同じなので外す。最後の . で分けると sb.u3 と sb.t3 で違うスキーマに見える）",
                (s, d) => NameCollisionScenarios.DottedUniqueLive(s, d, "sb.u3.a"),
                (s, d) => NameCollisionScenarios.DottedUniqueTarget(s, d, "sb.u3.a"),
                [DialectNames.SqlServer, DialectNames.PostgreSql, DialectNames.Oracle],
                "AddUniqueConstraint *",
                "NameHeld uq.os (sb.u3.a.uq.os)",
                OtherSchemaControlTag("uq-dotted-name-moved-to-other-schema")
            ),
            .. NameCollisionRows(
                "fk-moved-to-other-schema",
                "外部キーを同じ名前のまま別のスキーマの子の表へ移す（修飾の違う 2 つ）",
                (s, d) => NameCollisionScenarios.OtherSchemaForeignKeyLive(s, d, "sa"),
                (s, d) => NameCollisionScenarios.OtherSchemaForeignKeyTarget(s, d, "sa"),
                [],
                "AddForeignKey *",
                "NameHeld fk_os (sa.c2a.fk_os)",
                OtherSchemaTag
            ),
            .. NameCollisionRows(
                "fk-moved-from-unqualified-to-other-schema",
                "修飾の無い子の表の外部キーを同じ名前のまま別のスキーマの子の表へ移す（外部キーの名前がスキーマの範囲の MySQL・Oracle は既定のスキーマが分からないので外す）",
                (s, d) => NameCollisionScenarios.OtherSchemaForeignKeyLive(s, d, null),
                (s, d) => NameCollisionScenarios.OtherSchemaForeignKeyTarget(s, d, null),
                [DialectNames.MySql, DialectNames.Oracle],
                "AddForeignKey *",
                "NameHeld fk_os (c2a.fk_os)",
                OtherSchemaTag
            ),
            .. NameCollisionRows(
                "new-table-in-other-schema-keeps-unique-name-of-old-table",
                "別のスキーマの表の名前を変えて別のスキーマへ移し、新しい表が古い表の一意制約の名前を引き継ぐ（修飾の違う 2 つ）",
                NameCollisionScenarios.OtherSchemaRenamedTableLive,
                NameCollisionScenarios.OtherSchemaRenamedTableTarget,
                [],
                "AddTable *",
                "NameHeld uq_keep (sa.old_t.uq_keep)",
                OtherSchemaTag
            ),
            OtherSchemaRebuildRow(
                "uq-rebuilt-in-other-schema",
                "別のスキーマに同じ名前の一意制約が残る DB で、片方の一意制約の列を変える（作り直し）",
                NameCollisionScenarios.OtherSchemaUniqueRebuildLive,
                NameCollisionScenarios.OtherSchemaUniqueRebuildTarget,
                "AlterUniqueConstraint *",
                "AddUniqueConstraint: *"
            ),
            OtherSchemaRebuildRow(
                "fk-rebuilt-in-other-schema",
                "別のスキーマに同じ名前の外部キーが残る DB で、片方の外部キーの定義（削除時の動作）を変える（作り直し）",
                NameCollisionScenarios.OtherSchemaForeignKeyRebuildLive,
                NameCollisionScenarios.OtherSchemaForeignKeyRebuildTarget,
                "AlterForeignKey *",
                "AddForeignKey: *"
            ),
        ];

    /// <summary>
    /// 別のスキーマに同じ名前の制約が残る DB で、片方の制約を作り直す網の行（4PB2 の作り直しの腕）。作り直しは既定で選ばないので、
    /// 選べる項目を全部選ぶ
    /// </summary>
    /// <remarks>
    /// 製品の名前の重なりの判定は、外部キー・一意制約の追加と同じく作り直し（<see cref="SchemaDiffKind.AlterForeignKey"/>・
    /// <see cref="SchemaDiffKind.AlterUniqueConstraint"/>）も残る制約の名前と比べる。修飾の違う 2 つ（sa と sb）はどの方言も重ならず、作り直しは
    /// 計画に残る（逐次 DDL の方言は付け直しの文が出る。SQLite は再構築へ畳む）。実 DB の段は SQL Server の行
    /// <c>realdb-name-collision-*-rebuild-*-in-other-schema-sqlserver</c>。
    /// </remarks>
    private static ScenarioRow<SyncPlanExpectationInput> OtherSchemaRebuildRow(
        string shape,
        string description,
        Action<ExpectationSchema, string> live,
        Action<ExpectationSchema, string> target,
        string alterItem,
        string addSection
    ) =>
        Row(
                $"plan-name-collision-{shape}-selected-rebuild-is-kept",
                $"名前の重なり: {description}。作り直しを選べば、どの方言でも流れる",
                AllDialects
            )
            .LiveWith(w => live(w.Live, w.Capability))
            .TargetWith(w => target(w.Target, w.Capability))
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Diff.Single(alterItem).Excluded.Empty().Refused.Empty();

                foreach (var dialect in AllDialects.Where(d => d != DialectNames.Sqlite))
                {
                    e.For(dialect, x => x.Sections.Contains(addSection));
                }
            })
            .Tagged(OtherSchemaTag);

    /// <summary>別のスキーマの名前の重なりの行の札（4PB2・全方言で流す）</summary>
    private static RowTag OtherSchemaTag => RowTag.Ledger("m4-pb2");

    /// <summary>別のスキーマの名前の重なりの対照の札（同じスキーマの中の重なりは断られると名指しする）</summary>
    private static RowTag OtherSchemaControlTag(string shape) =>
        RowTag.Control(
            $"plan-name-collision-{shape}-additions-selected-refused-where-it-collides",
            "同じスキーマ（既定のスキーマを修飾した名前を含む）の中の名前の重なりは断られると名指しする（スキーマで範囲を絞る直しが見逃さないことを照らす）"
        );

    /// <summary>
    /// DB が必ず断る項目の期待。計画は外さずに、断られる理由・作る制約の名前・相手を名指しする。追加なら、同じ理由で初めから選ばれていない
    /// </summary>
    /// <param name="expect">期待</param>
    /// <param name="item">断られる項目</param>
    /// <param name="refused">断られる理由（<c>理由 作る制約の名前 (相手の表.相手の名前)</c>）</param>
    /// <param name="heldInDatabase">相手が DB にあるか（図の中の 2 つの追加どうしなら偽）</param>
    /// <param name="hold">初めから選ばない理由（省けば断られる理由と同じ）</param>
    /// <remarks>
    /// 作り直しと主キーの変更は初めから選ばれないので理由を持たない。図の中の 2 つの追加どうしの重なりも、図を直すほかに通す道が無いので
    /// 理由を持たず、初めから選ばれたままになる。
    /// </remarks>
    private static void ExpectRefused(
        ExpectationBuilder expect,
        string item,
        string refused,
        bool heldInDatabase = true,
        string? hold = null
    )
    {
        expect.Excluded.Empty().Refused.Contains($"{item}: {refused}");

        if (heldInDatabase && item.StartsWith("Add", StringComparison.Ordinal))
        {
            expect.Holds.Contains($"{item}: {hold ?? refused} waits=[*]");
            return;
        }

        expect.Holds.Empty();
    }

    /// <summary>実 DB の段：必ず断られる変更のある同期の期待（断られて止まり、暗黙にコミットする方言でも DB が変わらない）</summary>
    private static void ExpectStoppedUnchanged(ExpectationBuilder expect) =>
        expect.Outcome.Exact("failed: *").Unchanged();

    /// <summary>実 DB の段：名前が重なる方言は断られて DB が変わらず、ほかの方言は成功する</summary>
    /// <param name="expect">期待</param>
    /// <param name="colliding">名前が重なる方言</param>
    /// <param name="committed">成功する方言の、同期の後の期待</param>
    /// <param name="dialects">行が流す方言（省略は 5 方言）</param>
    private static void ExpectOutcomeByCollision(
        ExpectationBuilder expect,
        string[] colliding,
        Action<ExpectationBuilder> committed,
        IReadOnlyList<string>? dialects = null
    )
    {
        foreach (var dialect in dialects ?? AllDialects)
        {
            expect.For(
                dialect,
                x =>
                {
                    if (colliding.Contains(dialect))
                    {
                        ExpectStoppedUnchanged(x);
                        return;
                    }

                    x.Outcome.Exact("committed");
                    committed(x);
                }
            );
        }
    }

    /// <summary>形 1 つの網の 2 行（初めから選ばなかった追加も選ぶ・全部を選ぶ）</summary>
    /// <param name="shape">形の名前（行の Id に入る）</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">DB 側の図の作り方</param>
    /// <param name="target">目標の図の作り方</param>
    /// <param name="colliding">名前が重なる方言</param>
    /// <param name="refusedItem">重なる方言で DB が断る項目</param>
    /// <param name="refused">重なる方言の断られる理由（<see cref="ExpectRefused"/>）</param>
    /// <param name="tag">行の札（<c>null</c> なら、断られる側の行は <see cref="RefusedSelectionTag"/>・ほかは減るだけの写しに在る）</param>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> NameCollisionRows(
        string shape,
        string description,
        Action<ExpectationSchema, string> live,
        Action<ExpectationSchema, string> target,
        string[] colliding,
        string refusedItem,
        string refused,
        RowTag? tag = null
    )
    {
        var defaultRow = Row(
                $"plan-name-collision-{shape}-additions-selected-refused-where-it-collides",
                $"名前の重なり: {description}。重なる方言は追加を初めから選ばず、選べば必ず断られると名指しする",
                AllDialects
            )
            .LiveWith(w => live(w.Live, w.Capability))
            .TargetWith(w => target(w.Target, w.Capability))
            .Select(X.SelectHeldAdditions)
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (colliding.Contains(dialect))
                            {
                                ExpectRefused(x, refusedItem, refused);
                                return;
                            }

                            x.Holds.Empty()
                                .Excluded.Empty()
                                .Refused.Empty()
                                .Warnings.Absent("ForeignKeySharesUniqueConstraintName*");
                        }
                    );
                }
            });

        var allSelectedRow = Row(
                $"plan-name-collision-{shape}-all-selected-applies-both",
                $"名前の重なり: {description}。削除も選べば、どの方言でも両方が流れる",
                AllDialects
            )
            .LiveWith(w => live(w.Live, w.Capability))
            .TargetWith(w => target(w.Target, w.Capability))
            .Select(X.SelectSelectable)
            .Expect(e => e.Excluded.Empty().Refused.Empty());

        yield return defaultRow.Tagged(tag ?? RefusedSelectionTag);
        yield return tag is null ? allSelectedRow : allSelectedRow.Tagged(tag);
    }

    /// <summary>別のスキーマ（PostgreSQL の sales・MySQL のデータベース・Oracle のユーザー）の名前</summary>
    private const string OtherSchemaWitnessMySqlDatabase = "quicker_other_scope";

    /// <summary>
    /// 静的な規則 R4 の名前の範囲を「スキーマの中だけ」に緩めた根拠の証人（PostgreSQL・MySQL・Oracle）。DB の別のスキーマに一意制約
    /// uq_os と外部キー fk_os を置き、同期が接続先のスキーマへ同じ名前の一意制約と外部キーを足して、DB が受けてコミットする
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    ///   <item>PostgreSQL：一意制約の索引の名前はスキーマの中で一意（42P07）なので、uq_os が証人（外部キーの名前は表の中で一意）。</item>
    ///   <item>MySQL：外部キーの名前はデータベースの中で一意（1826）なので、fk_os が証人（一意制約の名前は表の中で一意）。</item>
    ///   <item>Oracle：制約の名前はユーザー（スキーマ）の中で一意（ORA-02264）なので、uq_os と fk_os の両方が証人。</item>
    /// </list>
    /// 実 DB の取込は接続先のスキーマだけを読むので、製品の計画は別のスキーマの制約を見ずに追加を流す（製品の名前の範囲の判定を通らない＝
    /// DB の事実だけを照らす）。SQL Server の証人は <c>realdb-name-collision-same-unique-name-in-two-schemas-is-accepted-sqlserver</c>
    /// （取込が全スキーマを読むので、追加は製品の判定を通る＝この形にならない）。
    /// </remarks>
    private static ScenarioRow<SyncPlanExpectationInput> OtherSchemaSameNamesWitnessRow()
    {
        string[] dialects = [DialectNames.PostgreSql, DialectNames.MySql, DialectNames.Oracle];

        return Row(
                "realdb-name-collision-same-names-in-other-schema-are-accepted",
                "[Integration] 同期: 別のスキーマに一意制約 uq_os と外部キー fk_os がある DB へ、同じ名前の一意制約と外部キーを足す同期を流すと、DB が受けてコミットする（R4 の名前の範囲はスキーマの中だけ）",
                dialects
            )
            .LiveWith(w =>
            {
                var type = X.IntType(w.Capability);
                w.Live.Table("os_p", S.Pk("id", type));
                w.Live.Table("os_t", S.Pk("id", type), S.NotNull("code", type));
                w.Live.Table("os_c", S.Pk("id", type), S.Nullable("pid", type));
            })
            .TargetFromLive(s =>
            {
                s.Unique("os_t", "uq_os", "code");
                s.Fk("os_p", "os_c", "fk_os", ("id", "pid"));
            })
            .Expect(e =>
                e.Diff.Contains("AddUniqueConstraint *", "AddForeignKey *")
                    .Excluded.Empty()
                    .Warnings.Absent("SelectedItemRequiresUnselectedItem*")
            )
            .OnRealDatabase(r =>
                r.Prepare(
                        RealPostgreSqlScenarios.RecreateSalesSchemaSql
                            + "CREATE TABLE \"sales\".\"os_p\" (\"id\" integer NOT NULL, CONSTRAINT \"pk_sales_os_p\" PRIMARY KEY (\"id\"));"
                            + "CREATE TABLE \"sales\".\"os_t\" (\"id\" integer NOT NULL, \"code\" integer NOT NULL, "
                            + "CONSTRAINT \"pk_sales_os_t\" PRIMARY KEY (\"id\"), CONSTRAINT \"uq_os\" UNIQUE (\"code\"));"
                            + "CREATE TABLE \"sales\".\"os_c\" (\"id\" integer NOT NULL, \"pid\" integer NULL, "
                            + "CONSTRAINT \"pk_sales_os_c\" PRIMARY KEY (\"id\"), "
                            + "CONSTRAINT \"fk_os\" FOREIGN KEY (\"pid\") REFERENCES \"sales\".\"os_p\" (\"id\"));",
                        DialectNames.PostgreSql
                    )
                    .Teardown(RealPostgreSqlScenarios.DropSalesSchemaSql, DialectNames.PostgreSql)
                    .Query(
                        "other-schema-names",
                        "SELECT n.nspname || '.' || t.relname || ' ' || c.contype::text || ' ' || c.conname "
                            + "FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid "
                            + "JOIN pg_namespace n ON n.oid = t.relnamespace "
                            + "WHERE c.conname IN ('uq_os', 'fk_os') ORDER BY 1",
                        DialectNames.PostgreSql
                    )
                    .AdminSetup(
                        $"DROP DATABASE IF EXISTS `{OtherSchemaWitnessMySqlDatabase}`;"
                            + $"CREATE DATABASE `{OtherSchemaWitnessMySqlDatabase}`;"
                            + $"CREATE TABLE `{OtherSchemaWitnessMySqlDatabase}`.`os_p` (`id` int NOT NULL, PRIMARY KEY (`id`)) ENGINE=InnoDB;"
                            + $"CREATE TABLE `{OtherSchemaWitnessMySqlDatabase}`.`os_t` (`id` int NOT NULL, `code` int NOT NULL, "
                            + "PRIMARY KEY (`id`), CONSTRAINT `uq_os` UNIQUE (`code`)) ENGINE=InnoDB;"
                            + $"CREATE TABLE `{OtherSchemaWitnessMySqlDatabase}`.`os_c` (`id` int NOT NULL, `pid` int NULL, "
                            + "PRIMARY KEY (`id`), CONSTRAINT `fk_os` FOREIGN KEY (`pid`) "
                            + $"REFERENCES `{OtherSchemaWitnessMySqlDatabase}`.`os_p` (`id`)) ENGINE=InnoDB;",
                        DialectNames.MySql
                    )
                    .AdminTeardown(
                        $"DROP DATABASE IF EXISTS `{OtherSchemaWitnessMySqlDatabase}`;",
                        DialectNames.MySql
                    )
                    .AdminQuery(
                        "other-schema-names",
                        "SELECT CONCAT(CASE WHEN TABLE_SCHEMA = DATABASE() THEN 'app' ELSE TABLE_SCHEMA END, '.', TABLE_NAME, ' ', "
                            + "CONSTRAINT_TYPE, ' ', CONSTRAINT_NAME) FROM information_schema.TABLE_CONSTRAINTS "
                            + "WHERE CONSTRAINT_NAME IN ('uq_os', 'fk_os') "
                            + $"AND TABLE_SCHEMA IN (DATABASE(), '{OtherSchemaWitnessMySqlDatabase}') ORDER BY 1",
                        DialectNames.MySql
                    )
                    .AdminSetup(RealOracleScenarios.DropOtherSchemaSql, DialectNames.Oracle)
                    .AdminSetup(RealOracleScenarios.CreateOtherSchemaSql, DialectNames.Oracle)
                    .AdminSetup(
                        "CREATE TABLE OTHER.\"os_p\" (\"id\" NUMBER(10) NOT NULL, CONSTRAINT \"pk_other_os_p\" PRIMARY KEY (\"id\"));\n"
                            + "CREATE TABLE OTHER.\"os_t\" (\"id\" NUMBER(10) NOT NULL, \"code\" NUMBER(10) NOT NULL, "
                            + "CONSTRAINT \"pk_other_os_t\" PRIMARY KEY (\"id\"), CONSTRAINT \"uq_os\" UNIQUE (\"code\"));\n"
                            + "CREATE TABLE OTHER.\"os_c\" (\"id\" NUMBER(10) NOT NULL, \"pid\" NUMBER(10), "
                            + "CONSTRAINT \"pk_other_os_c\" PRIMARY KEY (\"id\"), "
                            + "CONSTRAINT \"fk_os\" FOREIGN KEY (\"pid\") REFERENCES OTHER.\"os_p\" (\"id\"));",
                        DialectNames.Oracle
                    )
                    .AdminTeardown(RealOracleScenarios.DropOtherSchemaSql, DialectNames.Oracle)
                    .AdminQuery(
                        "other-schema-names",
                        "SELECT owner || '.' || table_name || ' ' || constraint_type || ' ' || constraint_name "
                            + "FROM all_constraints WHERE constraint_name IN ('uq_os', 'fk_os') "
                            + "AND owner IN ('ORACLE', 'OTHER') ORDER BY 1",
                        DialectNames.Oracle
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Contains("uq os_t uq_os (code)", "fk os_c fk_os *");
                        e.For(
                            DialectNames.PostgreSql,
                            x =>
                                x.Probe("other-schema-names")
                                    .Exact(
                                        "public.os_c f fk_os",
                                        "public.os_t u uq_os",
                                        "sales.os_c f fk_os",
                                        "sales.os_t u uq_os"
                                    )
                        );
                        e.For(
                            DialectNames.MySql,
                            x =>
                                x.Probe("other-schema-names")
                                    .Exact(
                                        "app.os_c FOREIGN KEY fk_os",
                                        "app.os_t UNIQUE uq_os",
                                        $"{OtherSchemaWitnessMySqlDatabase}.os_c FOREIGN KEY fk_os",
                                        $"{OtherSchemaWitnessMySqlDatabase}.os_t UNIQUE uq_os"
                                    )
                        );
                        e.For(
                            DialectNames.Oracle,
                            x =>
                                x.Probe("other-schema-names")
                                    .Exact(
                                        "ORACLE.os_c R fk_os",
                                        "ORACLE.os_t U uq_os",
                                        "OTHER.os_c R fk_os",
                                        "OTHER.os_t U uq_os"
                                    )
                        );
                    })
            )
            .Tagged(
                RowTag
                    .Control(
                        "plan-name-collision-uq-moved-to-other-schema-additions-selected-refused-where-it-collides",
                        "DB が別のスキーマに同じ名前の一意制約・外部キーを持てる事実を照らす（静的な規則 R4 の名前の範囲をスキーマの中だけにした根拠）"
                    )
                    .Except(
                        DialectNames.SqlServer,
                        "SQL Server の取込は全スキーマを読み、別のスキーマの制約が製品の名前の重なりの判定を通るので、DB の事実だけを照らすこの形にならない（証人は realdb-name-collision-same-unique-name-in-two-schemas-is-accepted-sqlserver）"
                    )
                    .Except(
                        DialectNames.Sqlite,
                        "制約名を保存しないので名前の重なりが無い（宣言 SyncDialectCapabilities.ConstraintNameScope が None）"
                    )
            );
    }

    /// <summary>名前の重なりの実 DB の段（既定の選び方・5 方言）</summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealCrossDialectNameCollisionRows() =>
        [
            .. DroppedKeyColumnNameCollisionRows(),
            OtherSchemaSameNamesWitnessRow(),
            Row(
                    "realdb-name-collision-new-table-keeps-unique-name-of-old-table-default-selection",
                    "[Integration] 同期: 表の名前を変え、新しい表が古い表の一意制約の名前を引き継ぐ図を既定の選び方で流すと、名前がスキーマで一意な方言では表の追加を初めから選ばず、成功する",
                    AllDialects
                )
                .LiveWith(w => NameCollisionScenarios.RenamedTableLive(w.Live, w.Capability))
                .TargetWith(w => NameCollisionScenarios.RenamedTableTarget(w.Target, w.Capability))
                .OnRealDatabase(r =>
                    X.SetupPerDialect(r, d => X.Insert(d, "old_t", ["id", "u"], "1, 1"))
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");

                            foreach (var dialect in AllDialects)
                            {
                                e.For(
                                    dialect,
                                    x =>
                                    {
                                        if (dialect is DialectNames.MySql or DialectNames.Sqlite)
                                        {
                                            // MySQL は一意制約の名前を表ごとに持ち、SQLite は名前を持たないので、表の追加は通る
                                            x.Warnings.Absent(
                                                "SelectedItemRequiresUnselectedItem*"
                                            );
                                            x.After.Count("table *", 2);
                                            return;
                                        }

                                        x.Warnings.Empty();
                                        x.After.Count("table *", 1);
                                        x.After.Single("table old_t");
                                    }
                                );
                            }
                        })
                ),
            Row(
                    "realdb-name-collision-new-table-unique-named-like-live-fk-default-selection",
                    "[Integration] 同期: 新しい表の一意制約が残る外部キーと同じ名前の図を既定の選び方で流すと、制約名がスキーマで 1 つの範囲の方言では表の追加を初めから選ばず、成功する",
                    AllDialects
                )
                .LiveWith(w =>
                    NameCollisionScenarios.NewTableUniqueLikeForeignKeyLive(w.Live, w.Capability)
                )
                .TargetWith(w =>
                    NameCollisionScenarios.NewTableUniqueLikeForeignKeyTarget(
                        w.Target,
                        w.Capability
                    )
                )
                .OnRealDatabase(r =>
                    X.SetupPerDialect(
                            r,
                            d =>
                                X.Insert(d, "p6", ["id"], "1")
                                + "\n"
                                + X.Insert(d, "c6", ["id", "pid"], "1, 1")
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");

                            foreach (var dialect in AllDialects)
                            {
                                e.For(
                                    dialect,
                                    x =>
                                    {
                                        if (
                                            dialect is DialectNames.SqlServer or DialectNames.Oracle
                                        )
                                        {
                                            x.Warnings.Empty();
                                            x.After.Count("table *", 2);
                                            return;
                                        }

                                        x.Warnings.Absent("SelectedItemRequiresUnselectedItem*");
                                        x.After.Count("table *", 3);
                                    }
                                );
                            }
                        })
                ),
            Row(
                    "realdb-name-collision-fk-moved-to-other-child-default-selection",
                    "[Integration] 同期: 外部キーを同じ名前のまま別の子の表へ移した図を既定の選び方で流すと、名前がスキーマで一意な方言では追加を初めから選ばず、成功する",
                    AllDialects
                )
                .LiveWith(w => NameCollisionScenarios.ForeignKeyMovedLive(w.Live, w.Capability))
                .TargetWith(w =>
                    NameCollisionScenarios.ForeignKeyMovedTarget(w.Target, w.Capability)
                )
                .OnRealDatabase(r =>
                    X.SetupPerDialect(
                            r,
                            d =>
                                string.Join(
                                    "\n",
                                    X.Insert(d, "p2", ["id"], "1"),
                                    X.Insert(d, "c2a", ["id", "pid"], "1, 1"),
                                    X.Insert(d, "c2b", ["id", "pid"], "1, 1")
                                )
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");

                            foreach (var dialect in AllDialects)
                            {
                                e.For(
                                    dialect,
                                    x =>
                                    {
                                        if (
                                            dialect
                                            is DialectNames.PostgreSql
                                                or DialectNames.Sqlite
                                        )
                                        {
                                            // PostgreSQL は外部キーの名前を表ごとに持ち、SQLite は名前を持たないので、追加は通る
                                            x.Warnings.Absent(
                                                "SelectedItemRequiresUnselectedItem*"
                                            );
                                            x.After.Count("fk *", 2);
                                            return;
                                        }

                                        x.Warnings.Empty();
                                        x.After.Count("fk *", 1);
                                        x.After.Single("fk c2a fk_mv *");
                                    }
                                );
                            }
                        })
                ),
            Row(
                    "realdb-name-collision-uq-moved-to-other-table-default-selection",
                    "[Integration] 同期: 一意制約を同じ名前のまま別の表へ移した図を既定の選び方で流すと、名前がスキーマで一意な方言では追加を初めから選ばず、成功する",
                    AllDialects
                )
                .LiveWith(w => NameCollisionScenarios.UniqueMovedLive(w.Live, w.Capability))
                .TargetWith(w => NameCollisionScenarios.UniqueMovedTarget(w.Target, w.Capability))
                .OnRealDatabase(r =>
                    X.SetupPerDialect(
                            r,
                            d =>
                                string.Join(
                                    "\n",
                                    X.Insert(d, "t3a", ["id", "u"], "1, 1"),
                                    X.Insert(d, "t3b", ["id", "w"], "1, 1")
                                )
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");

                            foreach (var dialect in AllDialects)
                            {
                                e.For(
                                    dialect,
                                    x =>
                                    {
                                        if (dialect is DialectNames.MySql or DialectNames.Sqlite)
                                        {
                                            // MySQL は一意制約の名前を表ごとに持ち、SQLite は名前を持たないので、追加は通る
                                            x.Warnings.Absent(
                                                "SelectedItemRequiresUnselectedItem*"
                                            );
                                            x.After.Count("uq *", 2);
                                            return;
                                        }

                                        x.Warnings.Empty();
                                        x.After.Count("uq *", 1);
                                        x.After.Single("uq t3a uq_mv (u)");
                                    }
                                );
                            }
                        })
                ),
            Row(
                    "realdb-name-collision-fk-renamed-same-definition-default-selection",
                    "[Integration] 同期: 外部キーの名前だけを変えた図を既定の選び方で流すと、同じ定義の外部キーを 2 本持てない方言では追加を初めから選ばず、成功する",
                    AllDialects
                )
                .LiveWith(w => NameCollisionScenarios.ForeignKeyRenamedLive(w.Live, w.Capability))
                .TargetWith(w =>
                    NameCollisionScenarios.ForeignKeyRenamedTarget(w.Target, w.Capability)
                )
                .OnRealDatabase(r =>
                    X.SetupPerDialect(
                            r,
                            d =>
                                string.Join(
                                    "\n",
                                    X.Insert(d, "p1", ["id"], "1"),
                                    X.Insert(d, "c1", ["id", "pid"], "1, 1")
                                )
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");

                            foreach (var dialect in AllDialects)
                            {
                                e.For(
                                    dialect,
                                    x =>
                                    {
                                        switch (dialect)
                                        {
                                            case DialectNames.Oracle:
                                                x.Warnings.Empty();
                                                x.After.Count("fk *", 1);
                                                x.After.Single("fk c1 fk_old *");
                                                return;
                                            case DialectNames.Sqlite:
                                                // SQLite は外部キーの名前を持たないので差分が出ない
                                                x.Warnings.Absent(
                                                    "SelectedItemRequiresUnselectedItem*"
                                                );
                                                x.After.Count("fk *", 1);
                                                return;
                                            default:
                                                x.Warnings.Absent(
                                                    "SelectedItemRequiresUnselectedItem*"
                                                );
                                                x.After.Count("fk *", 2);
                                                return;
                                        }
                                    }
                                );
                            }
                        })
                ),
        ];

    /// <summary>
    /// 名前の重なりの判定が、同じ段で外す列の削除（主キーの変更を選んでいない主キーの列の削除）で消える制約を「消える」と数えない
    /// （表の追加と一意制約の追加・網と 5 方言の実 DB）
    /// </summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > DroppedKeyColumnNameCollisionRows()
    {
        foreach (
            var (shape, onNewTable, kind, subject, colliding) in new (
                string,
                bool,
                SchemaDiffKind,
                string,
                string[]
            )[]
            {
                (
                    "new-table",
                    true,
                    SchemaDiffKind.AddTable,
                    "nt7",
                    [DialectNames.SqlServer, DialectNames.Oracle]
                ),
                (
                    "unique",
                    false,
                    SchemaDiffKind.AddUniqueConstraint,
                    "c7",
                    [
                        DialectNames.SqlServer,
                        DialectNames.PostgreSql,
                        DialectNames.MySql,
                        DialectNames.Oracle,
                    ]
                ),
            }
        )
        {
            yield return Row(
                    $"realdb-name-collision-{shape}-with-excluded-key-column-drop",
                    $"[Integration] 同期: 主キーの列の削除（主キーの変更を選ばない＝外す）と、その列を参照する外部キーと同じ名前の{(onNewTable ? "新しい表の" : "")}一意制約の追加を選ぶと、名前が重なる方言では追加が断られると知らせ、断られて DB は変わらない",
                    AllDialects
                )
                .LiveWith(w => NameCollisionScenarios.DroppedKeyColumnLive(w.Live, w.Capability))
                .TargetWith(w =>
                    NameCollisionScenarios.DroppedKeyColumnTarget(
                        w.Target,
                        w.Capability,
                        onNewTable
                    )
                )
                .Select(items => RealScenarios.SelectKinds(items, kind, SchemaDiffKind.DropColumn))
                .Expect(e =>
                {
                    foreach (var dialect in AllDialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                x.Warnings.Single(
                                        "SelectedItemRequiresUnselectedItem(p7): id (PRIMARY KEY)"
                                    )
                                    .Excluded.Exact("DropColumn *");

                                // MySQL は同じ表の外部キーと一意制約の重なりを、断られることがあると知らせる
                                if (dialect == DialectNames.MySql && !onNewTable)
                                {
                                    x.Refused.Empty()
                                        .Warnings.Single(
                                            "ForeignKeySharesUniqueConstraintName(c7): fk_keep (fk_keep)"
                                        );
                                    return;
                                }

                                if (colliding.Contains(dialect))
                                {
                                    x.Refused.Exact(
                                        $"{kind} {subject}*: NameHeld fk_keep (c7.fk_keep)"
                                    );
                                    return;
                                }

                                x.Refused.Empty();
                            }
                        );
                    }
                })
                .OnRealDatabase(r =>
                    X.SetupPerDialect(
                            r,
                            d =>
                                X.Insert(d, "p7", ["id", "v"], "1, 1")
                                + "\n"
                                + X.Insert(d, "c7", ["id", "pid", "u"], "1, 1, 1")
                        )
                        .Expect(e =>
                            ExpectOutcomeByCollision(e, colliding, x => x.After.Count("fk c7 *", 1))
                        )
                );
        }

        // 列が残らない表として外す列の削除（依存の除外の周の後で外れる）で消えるはずだった一意制約と、同じ名前の一意制約の追加。
        // 一意制約の名前がスキーマの中で一意な方言では、外した列の削除の一意制約が残るので、追加が必ず断られる
        string[] lastColumnColliding =
        [
            DialectNames.SqlServer,
            DialectNames.PostgreSql,
            DialectNames.Oracle,
        ];

        yield return Row(
                "realdb-name-collision-unique-with-excluded-last-column-drop",
                "[Integration] 同期: 表の最後の列の削除（列が残らないので外す）と、その列の一意制約と同じ名前の別の表の一意制約の追加を選ぶと、名前が重なる方言では追加が必ず断られると名指しし、断られて DB は変わらない",
                AllDialects
            )
            .LiveWith(w => NameCollisionScenarios.DroppedLastColumnLive(w.Live, w.Capability))
            .TargetWith(w => NameCollisionScenarios.DroppedLastColumnTarget(w.Target, w.Capability))
            .Select(items =>
                RealScenarios.SelectKinds(
                    items,
                    SchemaDiffKind.AddUniqueConstraint,
                    SchemaDiffKind.DropColumn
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
                            x.Warnings.Single("TableLeftWithoutColumns(t9a): u")
                                .Excluded.Exact("DropColumn *");

                            if (lastColumnColliding.Contains(dialect))
                            {
                                x.Refused.Exact(
                                    "AddUniqueConstraint t9b*: NameHeld uq_left (t9a.uq_left)"
                                );
                                return;
                            }

                            x.Refused.Empty();
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
                X.SetupPerDialect(
                        r,
                        d =>
                            X.Insert(d, "t9a", ["u"], "1")
                            + "\n"
                            + X.Insert(d, "t9b", ["id", "w"], "1, 1")
                    )
                    .Expect(e =>
                        ExpectOutcomeByCollision(
                            e,
                            lastColumnColliding,
                            x => x.After.Count("col t9a.*", 1)
                        )
                    )
            );

        // 同じ表の一意制約と同じ名前の外部キーの追加（MySQL は外部キーの列に索引が無ければ、外部キーと同じ名前の索引を作る）
        string[] sameTableColliding =
        [
            DialectNames.SqlServer,
            DialectNames.PostgreSql,
            DialectNames.MySql,
            DialectNames.Oracle,
        ];

        yield return Row(
                "realdb-name-collision-fk-named-like-unique-on-other-column-of-same-table-default-selection",
                "[Integration] 同期: 同じ表の別の列の一意制約と同じ名前の外部キーを足す図を既定の選び方で流すと、名前が重なる方言（MySQL は外部キーの索引が名前を取る）では外部キーの追加を初めから選ばず、成功する",
                AllDialects
            )
            .LiveWith(w => NameCollisionScenarios.SameTableUniqueLive(w.Live, w.Capability))
            .TargetWith(w => NameCollisionScenarios.SameTableUniqueTarget(w.Target, w.Capability))
            .Expect(e =>
            {
                foreach (var dialect in AllDialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (sameTableColliding.Contains(dialect))
                            {
                                x.Holds.Exact(
                                        "AddForeignKey *: NameHeld fk_rev (c8.fk_rev) waits=[*]"
                                    )
                                    .Excluded.Empty();
                                return;
                            }

                            x.Holds.Empty().Excluded.Empty();
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
                X.SetupPerDialect(
                        r,
                        d =>
                            X.Insert(d, "p8", ["id"], "1")
                            + "\n"
                            + X.Insert(d, "c8", ["id", "pid", "u"], "1, 1, 1")
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");

                        foreach (var dialect in AllDialects)
                        {
                            e.For(
                                dialect,
                                x =>
                                    x.After.Count(
                                        "fk *",
                                        sameTableColliding.Contains(dialect) ? 0 : 1
                                    )
                            );
                        }
                    })
            );
    }
}

/// <summary>名前の重なりの行の図（型は方言の整数型）</summary>
internal static class NameCollisionScenarios
{
    /// <summary>親 p8(id) と子 c8(id, pid, u)、子の一意制約 fk_rev(u)（外部キーは無い）</summary>
    public static void SameTableUniqueLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p8", S.Pk("id", type));
        s.Table("c8", S.Pk("id", type), S.NotNull("pid", type), S.NotNull("u", type));
        s.Unique("c8", "fk_rev", "u");
    }

    /// <summary>DB 側の図に、一意制約と同じ名前の外部キー fk_rev（c8.pid → p8.id）を足す</summary>
    public static void SameTableUniqueTarget(ExpectationSchema s, string dialect)
    {
        SameTableUniqueLive(s, dialect);
        s.Fk("p8", "c8", "fk_rev", ("id", "pid"));
    }

    /// <summary>親 p7(id, v) と子 c7(id, pid, u)、外部キー fk_keep（c7.pid → p7.id）</summary>
    public static void DroppedKeyColumnLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p7", S.Pk("id", type), S.NotNull("v", type));
        s.Table("c7", S.Pk("id", type), S.NotNull("pid", type), S.NotNull("u", type));
        s.Fk("p7", "c7", "fk_keep", ("id", "pid"));
    }

    /// <summary>
    /// 親 p7 の主キーの列 id を消し（外部キー fk_keep も図から消える）、名前 fk_keep を、新しい表 nt7(id, u) の一意制約
    /// （<paramref name="onNewTable"/>）か子 c7(u) の一意制約に付ける
    /// </summary>
    public static void DroppedKeyColumnTarget(ExpectationSchema s, string dialect, bool onNewTable)
    {
        var type = X.IntType(dialect);
        s.Table("p7", S.NotNull("v", type));
        s.Table("c7", S.Pk("id", type), S.NotNull("pid", type), S.NotNull("u", type));

        if (onNewTable)
        {
            s.Table("nt7", S.Pk("id", type), S.NotNull("u", type));
            s.Unique("nt7", "fk_keep", "u");
            return;
        }

        s.Unique("c7", "fk_keep", "u");
    }

    /// <summary>主キーの無い t9a(u) の一意制約 uq_left(u) と、t9b(id, w)</summary>
    public static void DroppedLastColumnLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("t9a", S.NotNull("u", type));
        s.Table("t9b", S.Pk("id", type), S.NotNull("w", type));
        s.Unique("t9a", "uq_left", "u");
    }

    /// <summary>t9a の列をすべて消し（一意制約 uq_left も図から消える）、名前 uq_left を t9b(w) の一意制約に付ける</summary>
    public static void DroppedLastColumnTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("t9a");
        s.Table("t9b", S.Pk("id", type), S.NotNull("w", type));
        s.Unique("t9b", "uq_left", "w");
    }

    /// <summary>親 p2(id) と子 c2a(id, pid)・c2b(id, pid)、外部キー fk_mv は c2a から</summary>
    public static void ForeignKeyMovedLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p2", S.Pk("id", type));
        s.Table("c2a", S.Pk("id", type), S.NotNull("pid", type));
        s.Table("c2b", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("p2", "c2a", "fk_mv", ("id", "pid"));
    }

    /// <summary>外部キー fk_mv を c2b から張る（c2a からは外す）</summary>
    public static void ForeignKeyMovedTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p2", S.Pk("id", type));
        s.Table("c2a", S.Pk("id", type), S.NotNull("pid", type));
        s.Table("c2b", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("p2", "c2b", "fk_mv", ("id", "pid"));
    }

    /// <summary>t3a(id, u) の一意制約 uq_mv(u) と t3b(id, w)</summary>
    public static void UniqueMovedLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("t3a", S.Pk("id", type), S.NotNull("u", type));
        s.Table("t3b", S.Pk("id", type), S.NotNull("w", type));
        s.Unique("t3a", "uq_mv", "u");
    }

    /// <summary>一意制約 uq_mv を t3b(w) へ移す</summary>
    public static void UniqueMovedTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("t3a", S.Pk("id", type), S.NotNull("u", type));
        s.Table("t3b", S.Pk("id", type), S.NotNull("w", type));
        s.Unique("t3b", "uq_mv", "w");
    }

    /// <summary>表 old_t(id, u) と一意制約 uq_keep(u)</summary>
    public static void RenamedTableLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("old_t", S.Pk("id", type), S.NotNull("u", type));
        s.Unique("old_t", "uq_keep", "u");
    }

    /// <summary>表の名前を new_t へ変え、一意制約の名前 uq_keep を引き継ぐ</summary>
    public static void RenamedTableTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("new_t", S.Pk("id", type), S.NotNull("u", type));
        s.Unique("new_t", "uq_keep", "u");
    }

    /// <summary>親 p6(id) と子 c6(id, pid)、外部キー fk_same</summary>
    public static void NewTableUniqueLikeForeignKeyLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p6", S.Pk("id", type));
        s.Table("c6", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("p6", "c6", "fk_same", ("id", "pid"));
    }

    /// <summary>外部キー fk_same を外し、新しい表 nt(id, u) に同じ名前の一意制約 fk_same(u) を張る</summary>
    public static void NewTableUniqueLikeForeignKeyTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p6", S.Pk("id", type));
        s.Table("c6", S.Pk("id", type), S.NotNull("pid", type));
        s.Table("nt", S.Pk("id", type), S.NotNull("u", type));
        s.Unique("nt", "fk_same", "u");
    }

    /// <summary>親 p1(id) と子 c1(id, pid)、外部キー fk_old</summary>
    public static void ForeignKeyRenamedLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p1", S.Pk("id", type));
        s.Table("c1", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("p1", "c1", "fk_old", ("id", "pid"));
    }

    /// <summary>同じ外部キーの名前を fk_new へ変える</summary>
    public static void ForeignKeyRenamedTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p1", S.Pk("id", type));
        s.Table("c1", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("p1", "c1", "fk_new", ("id", "pid"));
    }

    /// <summary>親 p4(id) と子 c4(id, pid)、c4 の一意制約 uq_x(pid)</summary>
    public static void UniqueThenForeignKeyLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p4", S.Pk("id", type));
        s.Table("c4", S.Pk("id", type), S.NotNull("pid", type));
        s.Unique("c4", "uq_x", "pid");
    }

    /// <summary>一意制約 uq_x を外し、c4 に同じ名前の外部キー uq_x を足す</summary>
    public static void UniqueThenForeignKeyTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p4", S.Pk("id", type));
        s.Table("c4", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("p4", "c4", "uq_x", ("id", "pid"));
    }

    /// <summary>親 p5(id)・子 c5(id, pid) と、別の表 t5(id, v) の一意制約 uq_y(v)</summary>
    public static void UniqueThenOtherForeignKeyLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p5", S.Pk("id", type));
        s.Table("c5", S.Pk("id", type), S.NotNull("pid", type));
        s.Table("t5", S.Pk("id", type), S.NotNull("v", type));
        s.Unique("t5", "uq_y", "v");
    }

    /// <summary>t5 の一意制約 uq_y を外し、c5 に同じ名前の外部キー uq_y を足す</summary>
    public static void UniqueThenOtherForeignKeyTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("p5", S.Pk("id", type));
        s.Table("c5", S.Pk("id", type), S.NotNull("pid", type));
        s.Table("t5", S.Pk("id", type), S.NotNull("v", type));
        s.Fk("p5", "c5", "uq_y", ("id", "pid"));
    }

    /// <summary>表 <paramref name="source"/>(id, u) の一意制約 uq_os(u) と、スキーマ sb の表 sb.t3b(id, w)</summary>
    public static void OtherSchemaUniqueLive(ExpectationSchema s, string dialect, string source)
    {
        var type = X.IntType(dialect);
        s.Table(source, S.Pk("id", type), S.NotNull("u", type));
        s.Table("sb.t3b", S.Pk("id", type), S.NotNull("w", type));
        s.Unique(source, "uq_os", "u");
    }

    /// <summary>一意制約 uq_os を sb.t3b(w) へ移す</summary>
    public static void OtherSchemaUniqueTarget(ExpectationSchema s, string dialect, string source)
    {
        var type = X.IntType(dialect);
        s.Table(source, S.Pk("id", type), S.NotNull("u", type));
        s.Table("sb.t3b", S.Pk("id", type), S.NotNull("w", type));
        s.Unique("sb.t3b", "uq_os", "w");
    }

    /// <summary>
    /// ドットを 2 つ含む表 <paramref name="source"/>(id, u) のドットを含む名前の一意制約 uq.os(u) と、スキーマ sb の表 sb.t3.b(id, w)
    /// （表名は最初の . でスキーマと表に分ける＝sa.t3.a はスキーマ sa の表 t3.a）
    /// </summary>
    public static void DottedUniqueLive(ExpectationSchema s, string dialect, string source) =>
        OtherSchemaUniqueLiveTo(s, dialect, source, "sb.t3.b", target: false, name: "uq.os");

    /// <summary>一意制約 uq.os を sb.t3.b(w) へ移す</summary>
    public static void DottedUniqueTarget(ExpectationSchema s, string dialect, string source) =>
        OtherSchemaUniqueLiveTo(s, dialect, source, "sb.t3.b", target: true, name: "uq.os");

    /// <summary>
    /// 既定のスキーマで修飾した表（SQL Server は dbo.t3a・PostgreSQL は public.t3a・ほかの方言は既定のスキーマの名前が分からないので sa.t3a）の
    /// 一意制約 uq_os(u) と、修飾の無い表 t3b(id, w)
    /// </summary>
    public static void DefaultSchemaUniqueLive(ExpectationSchema s, string dialect) =>
        OtherSchemaUniqueLiveTo(
            s,
            dialect,
            DefaultSchemaQualified(dialect, "t3a"),
            "t3b",
            target: false
        );

    /// <summary>一意制約 uq_os を修飾の無い t3b(w) へ移す</summary>
    public static void DefaultSchemaUniqueTarget(ExpectationSchema s, string dialect) =>
        OtherSchemaUniqueLiveTo(
            s,
            dialect,
            DefaultSchemaQualified(dialect, "t3a"),
            "t3b",
            target: true
        );

    /// <summary>
    /// 親 <paramref name="schema"/>.p2a(id)・子 <paramref name="schema"/>.c2a(id, pid) の外部キー fk_os と、スキーマ sb の親 sb.p2b(id)・子 sb.c2b(id, pid)
    /// （<paramref name="schema"/> が null なら修飾の無い p2a・c2a）
    /// </summary>
    public static void OtherSchemaForeignKeyLive(
        ExpectationSchema s,
        string dialect,
        string? schema
    ) => OtherSchemaForeignKey(s, dialect, schema, moved: false);

    /// <summary>外部キー fk_os を sb.c2b → sb.p2b へ移す</summary>
    public static void OtherSchemaForeignKeyTarget(
        ExpectationSchema s,
        string dialect,
        string? schema
    ) => OtherSchemaForeignKey(s, dialect, schema, moved: true);

    /// <summary>表 sa.old_t(id, u) と一意制約 uq_keep(u)</summary>
    public static void OtherSchemaRenamedTableLive(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("sa.old_t", S.Pk("id", type), S.NotNull("u", type));
        s.Unique("sa.old_t", "uq_keep", "u");
    }

    /// <summary>表を別のスキーマの sb.new_t へ変え、一意制約の名前 uq_keep を引き継ぐ</summary>
    public static void OtherSchemaRenamedTableTarget(ExpectationSchema s, string dialect)
    {
        var type = X.IntType(dialect);
        s.Table("sb.new_t", S.Pk("id", type), S.NotNull("u", type));
        s.Unique("sb.new_t", "uq_keep", "u");
    }

    /// <summary>sa.t3a(id, u, w) と sb.t3b(id, u, w)、どちらにも同じ名前の一意制約 uq_os(u)</summary>
    public static void OtherSchemaUniqueRebuildLive(ExpectationSchema s, string dialect) =>
        OtherSchemaUniqueRebuild(s, dialect, rebuilt: false);

    /// <summary>sb.t3b の一意制約 uq_os の列を (w) へ変える（sa.t3a の uq_os は残す）</summary>
    public static void OtherSchemaUniqueRebuildTarget(ExpectationSchema s, string dialect) =>
        OtherSchemaUniqueRebuild(s, dialect, rebuilt: true);

    /// <summary>
    /// 親 sa.p2a(id)・子 sa.c2a(id, pid) と親 sb.p2b(id)・子 sb.c2b(id, pid)、どちらの子にも同じ名前の外部キー fk_os
    /// </summary>
    public static void OtherSchemaForeignKeyRebuildLive(ExpectationSchema s, string dialect) =>
        OtherSchemaForeignKeyRebuild(s, dialect, rebuilt: false);

    /// <summary>sb.c2b の外部キー fk_os の削除時の動作を CASCADE へ変える（sa.c2a の fk_os は残す）</summary>
    public static void OtherSchemaForeignKeyRebuildTarget(ExpectationSchema s, string dialect) =>
        OtherSchemaForeignKeyRebuild(s, dialect, rebuilt: true);

    private static void OtherSchemaUniqueRebuild(ExpectationSchema s, string dialect, bool rebuilt)
    {
        var type = X.IntType(dialect);
        s.Table("sa.t3a", S.Pk("id", type), S.NotNull("u", type), S.NotNull("w", type));
        s.Table("sb.t3b", S.Pk("id", type), S.NotNull("u", type), S.NotNull("w", type));
        s.Unique("sa.t3a", "uq_os", "u");
        s.Unique("sb.t3b", "uq_os", rebuilt ? "w" : "u");
    }

    private static void OtherSchemaForeignKeyRebuild(
        ExpectationSchema s,
        string dialect,
        bool rebuilt
    )
    {
        var type = X.IntType(dialect);
        s.Table("sa.p2a", S.Pk("id", type));
        s.Table("sa.c2a", S.Pk("id", type), S.NotNull("pid", type));
        s.Table("sb.p2b", S.Pk("id", type));
        s.Table("sb.c2b", S.Pk("id", type), S.NotNull("pid", type));
        s.Fk("sa.p2a", "sa.c2a", "fk_os", ("id", "pid"));
        var fk = s.Fk("sb.p2b", "sb.c2b", "fk_os", ("id", "pid"));

        if (rebuilt)
        {
            fk.OnDelete = ForeignKeyReferentialAction.Cascade;
        }
    }

    /// <summary>方言の既定のスキーマで修飾した表名（既定のスキーマの名前が分からない方言は sa）</summary>
    public static string DefaultSchemaQualified(string dialect, string table) =>
        dialect switch
        {
            DialectNames.SqlServer => "dbo." + table,
            DialectNames.PostgreSql => "public." + table,
            _ => "sa." + table,
        };

    private static void OtherSchemaUniqueLiveTo(
        ExpectationSchema s,
        string dialect,
        string source,
        string destination,
        bool target,
        string name = "uq_os"
    )
    {
        var type = X.IntType(dialect);
        s.Table(source, S.Pk("id", type), S.NotNull("u", type));
        s.Table(destination, S.Pk("id", type), S.NotNull("w", type));

        if (target)
        {
            s.Unique(destination, name, "w");
            return;
        }

        s.Unique(source, name, "u");
    }

    private static void OtherSchemaForeignKey(
        ExpectationSchema s,
        string dialect,
        string? schema,
        bool moved
    )
    {
        var type = X.IntType(dialect);
        var prefix = schema is null ? "" : schema + ".";
        s.Table(prefix + "p2a", S.Pk("id", type));
        s.Table(prefix + "c2a", S.Pk("id", type), S.NotNull("pid", type));
        s.Table("sb.p2b", S.Pk("id", type));
        s.Table("sb.c2b", S.Pk("id", type), S.NotNull("pid", type));

        if (moved)
        {
            s.Fk("sb.p2b", "sb.c2b", "fk_os", ("id", "pid"));
            return;
        }

        s.Fk(prefix + "p2a", prefix + "c2a", "fk_os", ("id", "pid"));
    }
}
