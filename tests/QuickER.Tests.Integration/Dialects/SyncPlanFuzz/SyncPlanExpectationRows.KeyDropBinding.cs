using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// キーの削除を DB が外部キーで断るか（宣言 ForeignKeySupportAfterKeyDrop）：Oracle は外部キーが結んだ 1 つのキー、MySQL は参照する列と
/// 列も並びも同じ残る一意キーで決まる。同じ列集合のキーが残っても断られる形と、残るキーが支えて通る形を対で流す
/// </summary>
internal static partial class SyncPlanExpectationRows
{
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> KeyDropBindingRows() =>
        [
            // QuickER の DDL は主キーと一意制約を表を作る文に書き、外部キーを後で足すので、Oracle は外部キーを主キーへ結ぶ。主キー (a, b) を
            // (a, b, c) へ変えると、同じ列集合の一意制約 uq_ba が残っても主キーの解除は ORA-02273 で断られる。子 ch の列を N 付きの
            // 型へ変える文は、張ったままなら DB が受けるので前寄せせず（付け直しは断られるので、名指しして fk_c を外さない）、主キーの解除を先頭へ移して何も変えずに失敗させる
            // （移さないと、外し直す fk_d が解除の失敗で消えたまま残る）
            Row(
                    "plan-move-first-key-drop-bound-pk-under-remaining-unique-oracle",
                    "[Integration] 前寄せ: Oracle で外部キーが結んだ主キーの解除は、同じ列集合の一意制約が残っても断られるので先頭へ移す",
                    DialectNames.Oracle
                )
                .Live(BoundKeyTables)
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    );
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "AlterPrimaryKey/Drop: *",
                            "DropForeignKey: *",
                            "AlterColumn: *",
                            "AlterPrimaryKey/Add: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact(FailedPrefix + "*ORA-02273*");
                        e.Unchanged();
                    })
                )
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
            // 同じ表を、一意制約を先に・主キーを後から足して作ると、Oracle は外部キーを一意制約 uq_ba へ結ぶ。取込がその結びを持ち帰るので、
            // 主キーの解除は残る外部キーに断られないとみなして前寄せせず、同期はコミットする（結びを見ずに主キーの解除を断ると数えると、
            // 通る同期を先頭で止める）
            Row(
                    "realdb-oracle-key-drop-of-pk-not-bound-by-fk-commits",
                    "[Integration] Oracle 同期: 外部キーが一意制約へ結んでいれば、同じ列集合の主キーの解除を前寄せせずにコミットする",
                    DialectNames.Oracle
                )
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    );
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            "CREATE TABLE \"kb_p\" (\"a\" NUMBER(10) NOT NULL, \"b\" VARCHAR2(10 CHAR) NOT NULL, "
                                + "\"c\" NUMBER(10) NOT NULL, CONSTRAINT \"uq_ba\" UNIQUE (\"b\", \"a\"));\n"
                                + "ALTER TABLE \"kb_p\" ADD CONSTRAINT \"PK_kb_p\" PRIMARY KEY (\"a\", \"b\");\n"
                                + "CREATE TABLE \"kb_ch\" (\"id\" NUMBER(10) NOT NULL, \"ca\" NUMBER(10), \"cb\" VARCHAR2(10 CHAR), "
                                + "CONSTRAINT \"PK_kb_ch\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"fk_c\" FOREIGN KEY (\"ca\", \"cb\") REFERENCES \"kb_p\" (\"a\", \"b\"));\n"
                                + "CREATE TABLE \"kb_d\" (\"id\" NUMBER(10) NOT NULL, \"da\" NUMBER(10), \"db\" VARCHAR2(10 CHAR), "
                                + "CONSTRAINT \"PK_kb_d\" PRIMARY KEY (\"id\"), "
                                + "CONSTRAINT \"fk_d\" FOREIGN KEY (\"da\", \"db\") REFERENCES \"kb_p\" (\"a\", \"b\"));"
                        )
                        .Expect(e =>
                        {
                            e.Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c");
                            e.Outcome.Exact("committed");
                            e.After.Single("pk kb_p (a,b,c)");
                            e.After.Single("fk kb_ch fk_c *", "fk kb_d fk_d *");
                        })
                )
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
            // 同じ形を網で：取込の事実が外部キーを一意制約 uq_ba へ結ぶと答えれば、主キーの解除を前寄せしない（実 DB の段は上の行）
            Row(
                    "plan-key-drop-of-pk-not-bound-by-fk-is-not-moved-first-oracle",
                    "前寄せ: Oracle で取込の事実が外部キーを一意制約へ結ぶなら、同じ列集合の主キーの解除を前寄せしない",
                    DialectNames.Oracle
                )
                .Live(BoundKeyTables)
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    );
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                })
                .Select(RealScenarios.SelectAll)
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                    ForeignKeyBindings =
                    [
                        new SchemaForeignKeyBinding("kb_ch", "fk_c", false, "uq_ba"),
                        new SchemaForeignKeyBinding("kb_d", "fk_d", false, "uq_ba"),
                    ],
                })
                .Expect(e =>
                    e.Sections.Exact(
                            "DropForeignKey: *",
                            "AlterPrimaryKey/Drop: *",
                            "AlterColumn: *",
                            "AlterPrimaryKey/Add: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c")
                )
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
            // 同じ子の表に FK_C と fk_c がある（Oracle は大文字小文字だけ違う名前を両方持てる）。fk_c の結びを FK_C の事実から引くと、
            // 主キーに結んでいるとみなして解除を前寄せする
            Row(
                    "plan-key-drop-binding-of-foreign-key-is-found-by-spelling-oracle",
                    "前寄せ: Oracle で大文字小文字だけ違う外部キーが主キーに結んでいても、一意制約に結んだ外部キーは主キーの解除を前寄せさせない",
                    DialectNames.Oracle
                )
                .Live(s =>
                {
                    BoundKeyTables(s);
                    s.Tbl("kb_q", ("id", "NUMBER(10)", true));
                    s["kb_ch"].Columns.Add(ExpectationSchema.Nullable("q", "NUMBER(10)"));
                    s.Relationships.Insert(0, s.Fk("kb_q", "kb_ch", "FK_C", ("id", "q")));
                    s.Relationships.RemoveAt(s.Relationships.Count - 1);
                })
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    );
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                })
                .Select(RealScenarios.SelectAll)
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                    ForeignKeyBindings =
                    [
                        new SchemaForeignKeyBinding("kb_ch", "FK_C", true, null),
                        new SchemaForeignKeyBinding("kb_ch", "fk_c", false, "uq_ba"),
                        new SchemaForeignKeyBinding("kb_d", "fk_d", false, "uq_ba"),
                    ],
                })
                .Expect(e =>
                    e.Sections.Exact(
                            "DropForeignKey: *",
                            "AlterPrimaryKey/Drop: *",
                            "AlterColumn: *",
                            "AlterPrimaryKey/Add: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c")
                )
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
            // 親に UQ_BA (c) と uq_ba (b, a) がある。結んだ一意制約を UQ_BA と取り違えると、uq_ba の削除が断られることを見逃し、fk_d を
            // 外した後に断られる
            Row(
                    "plan-key-drop-binding-of-unique-is-found-by-spelling-oracle",
                    "前寄せ: Oracle で外部キーが結んだ一意制約 uq_ba の削除は、大文字小文字だけ違う UQ_BA があっても先頭へ移す",
                    DialectNames.Oracle
                )
                .Live(s =>
                {
                    BoundKeyTables(s);
                    var bound = s["kb_p"].UniqueConstraints.Single();
                    s["kb_p"].UniqueConstraints.Clear();
                    s.Unique("kb_p", "UQ_BA", "c");
                    s["kb_p"].UniqueConstraints.Add(bound);
                })
                .TargetFromLive(s =>
                {
                    s["kb_p"].UniqueConstraints.RemoveAll(u => u.Name == "uq_ba");
                    s.Relationships.RemoveAll(r => r.ConstraintName == "fk_d");
                })
                .Select(RealScenarios.SelectAll)
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                    ForeignKeyBindings =
                    [
                        new SchemaForeignKeyBinding("kb_ch", "fk_c", false, "uq_ba"),
                        new SchemaForeignKeyBinding("kb_d", "fk_d", false, "uq_ba"),
                    ],
                })
                .Expect(e => e.Sections.Exact("DropUniqueConstraint: *", "DropForeignKey: *"))
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
            // 結びの事実が無いときは、外部キーが外すキーに結んでいるとみなして、主キーの解除を断られるとみなす文に数える。解除の前に外して
            // 後ろで付け直す fk_d も同じキーを使うので、解除だけを先頭へは移せない（fk_d に阻まれて必ず断られる）。元の並びのまま、断られると
            // 外れたまま残る fk_d を名指しする。Oracle の取込は外部キーの全部に事実を付ける（総当たりのランナーの表明）ので、DB との同期では
            // 起きない
            Row(
                    "plan-move-first-key-drop-without-binding-fact-assumes-bound-oracle",
                    "前寄せ: Oracle で外部キーの結びの事実が無いときは、同じ列集合の一意制約が残っても主キーの解除を断られるとみなし、前後で外して付け直す外部キーを名指しする",
                    DialectNames.Oracle
                )
                .Live(BoundKeyTables)
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    );
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                })
                .Select(RealScenarios.SelectAll)
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                })
                .Expect(e =>
                    e.Sections.Exact(
                            "DropForeignKey: *",
                            "AlterPrimaryKey/Drop: *",
                            "AlterColumn: *",
                            "AlterPrimaryKey/Add: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c")
                        .Warnings.Contains(
                            "ConstraintRebuildAroundPresumedRefusal(kb_d): fk_d (PRIMARY KEY kb_p: DROP)"
                        )
                )
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
            // Oracle は外部キーの子の列に索引を要求しないので、主キーの列を子の端に使う fk_q の作り直しは、主キーの解除の前提にならない
            Row(
                    "plan-move-first-key-drop-without-binding-fact-ignores-child-side-fk-oracle",
                    "前寄せ: Oracle で外す主キーの列を子の端に使う外部キーを付け直すときも、断られるとみなす主キーの解除を先頭へ移す",
                    DialectNames.Oracle
                )
                .Live(s =>
                {
                    BoundKeyTables(s);
                    s.Relationships.RemoveAll(r => r.ConstraintName == "fk_d");
                    s.Tbl("kb_q", ("a", "NUMBER(10)", true), ("b", "VARCHAR2(10 CHAR)", true));
                    s.PrimaryKeyOrder("kb_q", "a", "b");
                    s.Fk("kb_q", "kb_p", "fk_q", ("a", "a"), ("b", "b"));
                })
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    );
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                    s.Relationships.Single(r => r.ConstraintName == "fk_q").OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                })
                .Select(RealScenarios.SelectAll)
                .Context(w => new SyncPlanContext
                {
                    LiveEntities = w.Live.Entities,
                    LiveRelationships = w.Live.Relationships,
                })
                .Expect(e =>
                    e.Sections.Exact(
                            "AlterPrimaryKey/Drop: *",
                            "DropForeignKey: *",
                            "AlterColumn: *",
                            "AlterPrimaryKey/Add: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Count("ConstraintRebuildAroundPresumedRefusal*", 0)
                )
                .Tagged(KeyDropBindingTag(DialectNames.Oracle)),
            // MySQL は外部キーを、参照する列と列も並びも同じ一意キーで支える。fk_c (a, b) を支えるのは uq_p_ab だけで、同じ列集合の
            // uq_p_ba (b, a) は支えないので、uq_p_ab の削除は 1553 で断られる。削除を先頭へ移して何も変えずに失敗させる（移さないと、
            // 参照アクションを変える fk_e の作り直しが外した後に削除が断られ、fk_e が消えたまま残る）
            Row(
                    "plan-move-first-key-drop-leading-index-out-of-order-mysql",
                    "[Integration] 前寄せ: MySQL で同じ列集合でも並びの違う一意制約しか残らないキーの削除は、断られるので先頭へ移す",
                    DialectNames.MySql
                )
                .Live(s => LeadingIndexTables(s, reversed: false))
                .TargetFromLive(LeadingIndexTarget)
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "DropUniqueConstraint: *",
                            "DropForeignKey: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains(
                            "UniqueConstraintDropMayBreakForeignKey(lx_p): lx_c.fk_c"
                        )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact(FailedPrefix + "*");
                        e.Unchanged();
                    })
                )
                .Tagged(KeyDropBindingTag(DialectNames.MySql)),
            // 前の行に、取込が持ち帰らない一意でない索引 ix_p_ab (a, b) を足す。計画は図だけを見るので同じく削除を先頭へ移し、MySQL 8.4 の
            // 既定（restrict_fk_on_non_standard_key=ON）は一意でない索引を外部キーの支えに数えないので、先頭の削除が 1553 で断られて何も
            // 変わらない（OFF なら先頭の削除が通り、後ろの fk_e の作り直しまでコミットする＝前寄せを保守側（前寄せ）に倒しても失うものは無い）
            Row(
                    "plan-move-first-key-drop-under-unimported-non-unique-index-mysql",
                    "[Integration] 前寄せ: MySQL で取込が持ち帰らない一意でない索引が同じ並びで残るキーの削除も、先頭へ移す",
                    DialectNames.MySql
                )
                .Live(s => LeadingIndexTables(s, reversed: false))
                .TargetFromLive(LeadingIndexTarget)
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "DropUniqueConstraint: *",
                            "DropForeignKey: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains(
                            "UniqueConstraintDropMayBreakForeignKey(lx_p): lx_c.fk_c"
                        )
                )
                .OnRealDatabase(r =>
                    r.Setup("CREATE INDEX `ix_p_ab` ON `lx_p` (`a`, `b`);", DialectNames.MySql)
                        .Expect(e =>
                        {
                            e.Outcome.Exact(FailedPrefix + "*");
                            e.Unchanged();
                        })
                )
                .Tagged(KeyDropBindingTag(DialectNames.MySql)),
            // 参照する列 (a, b) を先頭に持つ長い一意制約 uq_p_abx (a, b, id) が残っても、MySQL 8.4 の既定は非標準キー（参照する列と列も
            // 並びも同じでないキー）を外部キーの支えに数えないので、uq_p_ab の削除は 1553 で断られる。削除を先頭へ移して何も変えずに失敗させる
            // （長いキーを支えに数えると前寄せせず、fk_e を外した後に削除が断られて fk_e が消えたまま残る）
            Row(
                    "plan-move-first-key-drop-under-longer-unique-mysql",
                    "[Integration] 前寄せ: MySQL で参照する列を先頭に持つ長い一意制約しか残らないキーの削除は、断られるので先頭へ移す",
                    DialectNames.MySql
                )
                .Live(s => LeadingIndexTables(s, reversed: false, longerUnique: true))
                .TargetFromLive(LeadingIndexTarget)
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "DropUniqueConstraint: *",
                            "DropForeignKey: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains(
                            "UniqueConstraintDropMayBreakForeignKey(lx_p): lx_c.fk_c"
                        )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact(FailedPrefix + "*");
                        e.Unchanged();
                    })
                )
                .Tagged(KeyDropBindingTag(DialectNames.MySql)),
            // OFF や 8.0 で作った外部キーは、参照する列を先頭に持つ長いキーだけに支えられうる。fk_c (a, b) を支えるのが uq_p_abx (a, b, id)
            // だけなら、その削除は 1553 で断られる（2026-12-03 の実測。外すキーは長いキーも支えうるとみなす）。削除を先頭へ移して何も変えずに
            // 失敗させる。QuickER の DDL は MySQL 8.4 の既定で長いキーだけを参照する外部キーを作れないので、網だけで流す
            Row(
                    "plan-move-first-drop-of-longer-unique-alone-supporting-fk-mysql",
                    "[Integration] 前寄せ: MySQL で外部キーを長い一意制約だけが支えるとき、その削除は断られるので先頭へ移す",
                    DialectNames.MySql
                )
                .Live(s =>
                {
                    s.Tbl("lx_p", ("id", "int", true), ("a", "int", false), ("b", "int", false));
                    s.Col("lx_p", "a").IsNullable = false;
                    s.Col("lx_p", "b").IsNullable = false;
                    s.Unique("lx_p", "uq_p_abx", "a", "b", "id");
                    s.Tbl("lx_c", ("id", "int", true), ("ca", "int", false), ("cb", "int", false));
                    s.Tbl("lx_e", ("id", "int", true), ("p_id", "int", false));
                    s.Fk("lx_p", "lx_c", "fk_c", ("a", "ca"), ("b", "cb"));
                    s.Fk("lx_p", "lx_e", "fk_e", ("id", "p_id"));
                })
                .TargetFromLive(s =>
                {
                    s["lx_p"].UniqueConstraints.RemoveAll(u => u.Name == "uq_p_abx");
                    s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "DropUniqueConstraint: *",
                            "DropForeignKey: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains(
                            "UniqueConstraintDropMayBreakForeignKey(lx_p): lx_c.fk_c"
                        )
                )
                .Tagged(KeyDropBindingTag(DialectNames.MySql)),
            // 外部キーが (b, a) を参照すれば、残る uq_p_ba が同じ並びで支えるので uq_p_ab の削除は通る。前寄せせずにコミットする（列集合で
            // 支えを数えても、並びを見ずに残るキーを数えない形でも、この行は通る＝前の行と対で並びの判定を見る）
            Row(
                    "plan-key-drop-leading-index-in-order-remains-mysql",
                    "[Integration] 前寄せ: MySQL で同じ並びの一意制約が残るキーの削除は前寄せせずにコミットする",
                    DialectNames.MySql
                )
                .Live(s => LeadingIndexTables(s, reversed: true))
                .TargetFromLive(LeadingIndexTarget)
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                        "DropForeignKey: *",
                        "DropUniqueConstraint: *",
                        "AddForeignKey: *"
                    )
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.After.Single("uq lx_p uq_p_ba (b,a)");
                        e.After.Absent("uq lx_p uq_p_ab *");
                        e.After.Single("fk lx_c fk_c *", "fk lx_e fk_e *");
                    })
                )
                .Tagged(KeyDropBindingTag(DialectNames.MySql)),
            // Oracle のキーの削除の組：fk_c を型の食い違いで残し、主キーを外すだけ（付ける文が無い）にして uq_ba を (b, a, c) へ作り直すと、
            // 支えうるキー（主キーと uq_ba）が両方外れる。組の中で後ろで付け直す削除は uq_ba だけなので（付ける文の無い主キーの解除を
            // 付け直しに数えない）、作り直しを取り下げずに組を先頭へ移し、主キーの解除が ORA-02273 で断られて何も変わらない
            Row(
                    "plan-move-first-key-drop-group-pk-drop-only-is-not-readded-oracle",
                    "[Integration] 前寄せ: Oracle で主キーを外すだけの解除は付け直しに数えず、一意制約の作り直しと組で先頭へ移す",
                    DialectNames.Oracle
                )
                .Live(BoundKeyTables)
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(s["kb_p"], []);
                    s.Col("kb_p", "a").IsNullable = false;
                    s.Col("kb_p", "b").IsNullable = false;
                    ReplaceUnique(s, "kb_p", "uq_ba", "b", "a", "c");
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "AlterPrimaryKey/Drop: *",
                            "DropUniqueConstraint: *",
                            "DropForeignKey: *",
                            "AlterColumn: *",
                            "AddUniqueConstraint: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Absent("UniqueConstraintRebuildKeptForForeignKey*")
                        .Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact(FailedPrefix + "*ORA-02273*");
                        e.Unchanged();
                    })
                )
                .Tagged(KeyDropGroupOracleTag()),
            // 主キーを (a, b, c) へ変え、uq_ba も (b, a, c) へ作り直すと、組の中で後ろで付け直す削除が 2 つになり、どう並べても前の方の
            // 付け直すキーが消える。uq_ba の作り直しを取り下げて名指しし、主キーの解除だけを先頭へ移して何も変えずに失敗させる
            Row(
                    "plan-move-first-key-drop-group-pk-change-and-unique-rebuild-keeps-unique-oracle",
                    "[Integration] 前寄せ: Oracle で主キーの変更と一意制約の作り直しが両方付け直す組は、作り直しを取り下げて名指しする",
                    DialectNames.Oracle
                )
                .Live(BoundKeyTables)
                .TargetFromLive(s =>
                {
                    SyncPlanFuzzGenerator.SetPrimaryKey(
                        s["kb_p"],
                        [s.Col("kb_p", "a"), s.Col("kb_p", "b"), s.Col("kb_p", "c")]
                    );
                    ReplaceUnique(s, "kb_p", "uq_ba", "b", "a", "c");
                    s.Col("kb_ch", "cb").DataType = "NVARCHAR2(20)";
                })
                .Select(RealScenarios.SelectAll)
                .Expect(e =>
                    e.Sections.Exact(
                            "AlterPrimaryKey/Drop: *",
                            "DropForeignKey: *",
                            "AlterColumn: *",
                            "AlterPrimaryKey/Add: *",
                            "AddForeignKey: *"
                        )
                        .Warnings.Contains(
                            "UniqueConstraintRebuildKeptForForeignKey(kb_p): uq_ba (fk_c)"
                        )
                        .Warnings.Contains("ForeignKeyColumnTypeMismatch(kb_ch): fk_c")
                )
                .OnRealDatabase(r =>
                    r.Expect(e =>
                    {
                        e.Outcome.Exact(FailedPrefix + "*ORA-02273*");
                        e.Unchanged();
                    })
                )
                .Tagged(KeyDropGroupOracleTag()),
        ];

    /// <summary>表 <paramref name="table"/> の一意制約 <paramref name="name"/> を、同じ名前のまま列を変えたものへ置き換える</summary>
    /// <param name="s">目標の図</param>
    /// <param name="table">表の名前</param>
    /// <param name="name">一意制約の名前</param>
    /// <param name="columns">新しい構成列の並び</param>
    private static void ReplaceUnique(
        ExpectationSchema s,
        string table,
        string name,
        params string[] columns
    )
    {
        s[table].UniqueConstraints.RemoveAll(u => u.Name == name);
        s.Unique(table, name, columns);
    }

    /// <summary>
    /// 主キー (a, b) と同じ列集合の一意制約 uq_ba (b, a) を持つ親 kb_p と、(a, b) を参照する子 kb_ch（fk_c）・kb_d（fk_d）（Oracle の型）
    /// </summary>
    private static void BoundKeyTables(ExpectationSchema s)
    {
        s.Tbl(
            "kb_p",
            ("a", "NUMBER(10)", true),
            ("b", "VARCHAR2(10 CHAR)", true),
            ("c", "NUMBER(10)", false)
        );
        s.Col("kb_p", "c").IsNullable = false;
        s.PrimaryKeyOrder("kb_p", "a", "b");
        s.Unique("kb_p", "uq_ba", "b", "a");
        s.Tbl(
            "kb_ch",
            ("id", "NUMBER(10)", true),
            ("ca", "NUMBER(10)", false),
            ("cb", "VARCHAR2(10 CHAR)", false)
        );
        s.Tbl(
            "kb_d",
            ("id", "NUMBER(10)", true),
            ("da", "NUMBER(10)", false),
            ("db", "VARCHAR2(10 CHAR)", false)
        );
        s.Fk("kb_p", "kb_ch", "fk_c", ("a", "ca"), ("b", "cb"));
        s.Fk("kb_p", "kb_d", "fk_d", ("a", "da"), ("b", "db"));
    }

    /// <summary>
    /// 一意制約 uq_p_ab (a, b) と uq_p_ba (b, a) を持つ親 lx_p と、それを参照する子 lx_c（fk_c。<paramref name="reversed"/> なら (b, a) を参照）、
    /// 主キーを参照する子 lx_e（fk_e）。<paramref name="longerUnique"/> なら親に長い一意制約 uq_p_abx (a, b, id) も足す
    /// </summary>
    private static void LeadingIndexTables(
        ExpectationSchema s,
        bool reversed,
        bool longerUnique = false
    )
    {
        s.Tbl("lx_p", ("id", "int", true), ("a", "int", false), ("b", "int", false));
        s.Col("lx_p", "a").IsNullable = false;
        s.Col("lx_p", "b").IsNullable = false;
        // DDL は外部キーの列の組を、列集合の合う一意制約のうち宣言順で最初のものの並びへ並べ替えるので、reversed では
        // uq_p_ba を先に宣言する（後にすると fk_c が (a, b) で作られる）
        if (reversed)
        {
            s.Unique("lx_p", "uq_p_ba", "b", "a");
            s.Unique("lx_p", "uq_p_ab", "a", "b");
        }
        else
        {
            s.Unique("lx_p", "uq_p_ab", "a", "b");
            s.Unique("lx_p", "uq_p_ba", "b", "a");
        }

        if (longerUnique)
        {
            s.Unique("lx_p", "uq_p_abx", "a", "b", "id");
        }

        s.Tbl("lx_c", ("id", "int", true), ("ca", "int", false), ("cb", "int", false));
        s.Tbl("lx_e", ("id", "int", true), ("p_id", "int", false));

        if (reversed)
        {
            s.Fk("lx_p", "lx_c", "fk_c", ("b", "cb"), ("a", "ca"));
        }
        else
        {
            s.Fk("lx_p", "lx_c", "fk_c", ("a", "ca"), ("b", "cb"));
        }

        s.Fk("lx_p", "lx_e", "fk_e", ("id", "p_id"));
    }

    /// <summary>uq_p_ab を外し、fk_e の ON DELETE を CASCADE へ変える</summary>
    private static void LeadingIndexTarget(ExpectationSchema s)
    {
        s["lx_p"].UniqueConstraints.RemoveAll(u => u.Name == "uq_p_ab");
        s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
            ForeignKeyReferentialAction.Cascade;
    }

    /// <summary>Oracle のキーの削除の組の行の札（台帳の項目 m5-key-drop-group）</summary>
    private static RowTag KeyDropGroupOracleTag() =>
        RowTag
            .Ledger("m5-key-drop-group")
            .Except(
                DialectNames.SqlServer,
                "DDL をトランザクションで流す方言で、計画器は前寄せの組を作らない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.PostgreSql,
                "DDL をトランザクションで流す方言で、計画器は前寄せの組を作らない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.MySql,
                "MySQL は (a, b) の外部キーを並びの違う uq_ba (b, a) で支えないので組が違う。MySQL の組は MySQL の行（KeyDropGroupTag）が流す"
            )
            .Except(
                DialectNames.Sqlite,
                "再構築の方言で前寄せの組を作らず、キーの削除は表の作り直しへ畳む"
            );

    /// <summary>キーの削除の結びの行の札（台帳の項目 m5-pe1）</summary>
    /// <param name="dialect">行を流す方言（Oracle か MySQL）</param>
    private static RowTag KeyDropBindingTag(string dialect)
    {
        var tag = RowTag
            .Ledger("m5-pe1")
            .Except(
                DialectNames.SqlServer,
                "DDL をトランザクションで流す方言で、計画器はキーの削除を前寄せしない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.PostgreSql,
                "DDL をトランザクションで流す方言で、計画器はキーの削除を前寄せしない（失敗は巻き戻る）"
            )
            .Except(
                DialectNames.Sqlite,
                "再構築の方言で前寄せを作らず、キーの削除は表の作り直しへ畳む"
            );

        return dialect == DialectNames.Oracle
            ? tag.Except(
                DialectNames.MySql,
                "MySQL は外部キーをキーへ結ばない（参照する列を先頭に並べる索引で支える）ので、結びの形は MySQL の行が別に流す"
            )
            : tag.Except(
                DialectNames.Oracle,
                "Oracle は外部キーを 1 つのキーへ結ぶ（索引の並びで支えない）ので、並びの形は Oracle の行が別に流す"
            );
    }
}
