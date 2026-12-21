using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 実 DB の段：SQLite の計画の段の判定（写しの DB で試すビュー・トリガー・索引の判定と、DB の外の照合順序・関数で作り直せない表）の
/// 入力の空間を、軸の積の表で交差させる行（3 回目の効果測定の XS1〜XS5。台帳の対象外の領域なので、軸の組は表の因子で交差させる）
/// </summary>
/// <remarks>
/// 軸は 5 つの表に分ける。
/// <list type="bullet">
/// <item>表 A（XS1）：写しの DB に置けない表にする原因 × 同じ表の索引 → その表の作り直し</item>
/// <item>表 B（XS3）：同じ原因 × 依存の物（索引 3 種・ビュー・トリガー）× 変更（読む列の削除・ほかの列の削除・列の追加）</item>
/// <item>表 C（XS2）：名前の形（前後の空白・大文字小文字だけ違う双子の列）× 依存の物 → 列の追加と作り直しの外れ方</item>
/// <item>表 D（XS4）：キーの照合順序 × キーの種類 × UPSERT の的に COLLATE を書くか × 変更（列の追加・作り直し）</item>
/// <item>表 E（XS5）：大文字小文字だけ違う表名のトリガー × 表の削除</item>
/// <item>表 H（4XS2）：UPSERT のトリガーの的のキーを作る時点（一意制約・一意索引・部分索引・式の索引）× 変更（読む列の削除・ほかの列の削除・キーの表の作り直し・列の追加）。表 D のキーの種類にも一意索引・部分索引を足した</item>
/// <item>表 I（5XS1）：表のオプション（無い・STRICT・WITHOUT ROWID）× 依存の物（列の並びを書いた <c>SELECT *</c> のビュー・列の並びの無い <c>INSERT</c> のトリガー・列を名前で読むビュー）× 変更（列の追加・読む列の削除）と、写しの置き換えの一時表の名前の表がある表の行と、表のオプション × 足す列の型（STRICT が受ける型 5・断る型 4）の列の追加と表のオプションごとの作り直しの行（6XSB6）</item>
/// <item>表 J（5PC1）：読み方（名前で読むか位置で読み書きするか）× 変更（並べ替え・真ん中の列の名前の変更・末尾の列の名前の変更・並べ替えと型の変更）</item>
/// </list>
/// 照合順序 <see cref="SqliteSyncPlanFuzzDialect.TestCollation"/> と関数 <see cref="SqliteSyncPlanFuzzDialect.TestFunction"/> を使う物は、
/// テストの側の接続だけが登録するので、生の準備（RawSetup）で作る（製品の取込・実行器・写しの DB は持たない）。
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>DB の外の物の表が使う照合順序</summary>
    private static string AppCollation => SqliteSyncPlanFuzzDialect.TestCollation;

    /// <summary>DB の外の物の表が使う関数</summary>
    private static string AppFunction => SqliteSyncPlanFuzzDialect.TestFunction;

    /// <summary>生の準備のほかに置く、LiveSql の決まりを満たす表（行に関わらない）</summary>
    private const string GridAnchorSql =
        "CREATE TABLE \"xs_anchor\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_xs_anchor\" PRIMARY KEY (\"id\"));";

    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > RealSqliteDependentsGridRows() =>
        [
            .. UncopyableTableIndexRows(),
            .. UncopyableTableDependentRows(),
            .. NameFormDependentRows(),
            .. UpsertKeyCollationRows(),
            .. UpsertTargetTimingRows(),
            .. CaseTwinTableTriggerRows(),
            .. VanishingForeignKeyRebuildRows(),
            VanishingForeignKeyParentDropOnlyRow(),
            .. TableOptionRows(),
            .. TableOptionAddedTypeRows(),
            .. TempNameCollisionRows(),
            .. PositionalDependentRows(),
            .. CrossTablePositionalRows(),
        ];

    /// <summary>写しの DB に置けない表にする原因（Id の部分・列の定義・表に足す句）</summary>
    /// <remarks>
    /// 列の COLLATE が DB の外の照合順序・CHECK が DB の外の関数・STORED の生成列が DB の外の関数。どれも作り直しは落として進む
    /// （列の属性・CHECK・生成列を落とす既存の警告）。表の列は id・a（原因の列）・note・extra・c・d。
    /// </remarks>
    private static IEnumerable<(string Id, string Definition)> UncopyableCauses() =>
        [
            ("column-collation", $"\"a\" TEXT COLLATE {AppCollation} NULL"),
            (
                "check-function",
                $"\"a\" TEXT NULL CHECK ({AppFunction}(\"a\") IS NOT NULL OR \"a\" IS NULL)"
            ),
            (
                "stored-generated-function",
                $"\"a\" TEXT NULL, \"g\" TEXT GENERATED ALWAYS AS ({AppFunction}(\"a\")) STORED"
            ),
        ];

    /// <summary>原因 <paramref name="cause"/> の表 <paramref name="table"/>（id・a・note・extra・c・d と 1 行）</summary>
    private static string UncopyableTableSql(string table, string cause) =>
        $"CREATE TABLE \"{table}\" (\"id\" INTEGER NOT NULL PRIMARY KEY, {cause}, \"note\" TEXT NULL, \"extra\" TEXT NULL, \"c\" INTEGER NULL, \"d\" INTEGER NULL);"
        + $"INSERT INTO \"{table}\" (\"id\", \"a\", \"note\", \"extra\", \"c\", \"d\") VALUES (1, 'a', 'n', '7', 2, 3);";

    /// <summary>
    /// 表 A（XS1）：写しの DB に置けない表の、DB の外の照合順序・関数を使う索引は、その表の作り直しを止める（局所）。普通の索引は止めない
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UncopyableTableIndexRows()
    {
        (string Id, string Sql, bool Blocks)[] indexes =
        [
            (
                "collation-index",
                $"CREATE INDEX \"xa_i\" ON \"xa\" (\"note\" COLLATE {AppCollation});",
                true
            ),
            ("function-index", $"CREATE INDEX \"xa_i\" ON \"xa\" ({AppFunction}(\"note\"));", true),
            (
                "function-partial-index",
                $"CREATE INDEX \"xa_i\" ON \"xa\" (\"note\") WHERE {AppFunction}(\"note\") IS NOT NULL;",
                true
            ),
            ("plain-index", "CREATE INDEX \"xa_i\" ON \"xa\" (\"note\");", false),
        ];

        foreach (var (causeId, cause) in UncopyableCauses())
        {
            foreach (var (indexId, indexSql, blocks) in indexes)
            {
                yield return Row(
                        $"realdb-grid-uncopyable-{causeId}-{indexId}-own-table-rebuild",
                        $"[Integration] SQLite 同期: 写しの DB に置けない表（{causeId}）の {indexId} は、その表の作り直しを"
                            + (blocks ? "外して名指しする" : "止めずにコミットする"),
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s.Col("xa", "extra").DataType = "VARCHAR(50)")
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(GridAnchorSql)
                            .RawSetup(UncopyableTableSql("xa", cause) + indexSql)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");

                                if (blocks)
                                {
                                    e.Warnings.Contains(
                                        "TableRebuildBlockedByExternalDefinition(xa): *xa_i*"
                                    );
                                    e.Excluded.Exact("AlterColumn xa.extra");
                                    e.Unchanged();
                                }
                                else
                                {
                                    e.Warnings.Absent("TableRebuildBlockedByExternalDefinition*");
                                    e.Excluded.Empty();
                                    e.After.Contains("col xa.extra VARCHAR(50) *");
                                }
                            })
                    )
                    .Tagged(SqliteJudgementLedger("xs1"));
            }
        }
    }

    /// <summary>
    /// 表 B（XS3）：写しの DB に置けない表の依存の物。索引は名前だけの表の上で判定し、読む列の削除を外して名指しする。ビュー・トリガーは
    /// 写せない表の上では判定せず（割り切り）、実行器の前後の比較が巻き戻して名指しする
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UncopyableTableDependentRows()
    {
        (string Id, string Sql, bool IsIndex)[] dependents =
        [
            ("plain-index", "CREATE INDEX \"xb_i\" ON \"xb\" (\"c\");", true),
            ("expression-index", "CREATE INDEX \"xb_i\" ON \"xb\" (abs(\"c\"));", true),
            ("partial-index", "CREATE INDEX \"xb_i\" ON \"xb\" (\"id\") WHERE \"c\" > 0;", true),
            ("view", "CREATE VIEW \"xb_v\" AS SELECT \"id\", \"c\" FROM \"xb\";", false),
            (
                "trigger",
                "CREATE TRIGGER \"xb_t\" AFTER INSERT ON \"xb_src\" BEGIN UPDATE \"xb\" SET \"c\" = NEW.\"id\"; END;",
                false
            ),
        ];

        foreach (var (causeId, cause) in UncopyableCauses())
        {
            foreach (var (dependentId, dependentSql, isIndex) in dependents)
            {
                // 依存の物が読む列 c を消す
                yield return UncopyableDependentRow(
                        causeId,
                        cause,
                        dependentId,
                        dependentSql,
                        "drop-read-column"
                    )
                    .TargetFromLive(s => s["xb"].Columns.RemoveAll(c => c.Name == "c"))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                    {
                        var stage = r.LiveSql(UncopyableSourceSql)
                            .RawSetup(UncopyableTableSql("xb", cause) + dependentSql);

                        if (isIndex)
                        {
                            stage.Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Contains("TableChangeBreaksDependentIndex(xb): xb_i");
                                e.Excluded.Exact("DropColumn xb.c");
                                e.Unchanged();
                            });
                        }
                        else if (IsUncheckedTriggerOnGeneratedFunctionTable(causeId, dependentId))
                        {
                            // 今の振る舞いの固定（直す区切りは未起動）：QuickER の接続では DB の外の関数の生成列を持つ表への書き込みの準備が
                            // 同期の前から断られ、実行器もトリガーを「前から壊れている」と数えるので、c を参照するトリガーを残してコミットする。
                            // 直すとこの行が赤になる（作らない形の宣言の Pending `sqlite-trigger-writing-generated-function-table`）
                            stage
                                .Query(
                                    "trigger",
                                    "SELECT sql FROM sqlite_master WHERE name = 'xb_t';"
                                )
                                .Expect(e =>
                                {
                                    e.Outcome.Exact("committed");
                                    e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                    e.Excluded.Empty();
                                    e.After.Absent("col xb.c *");
                                    e.Probe("trigger").Exact("*SET \"c\" = NEW.\"id\"*");
                                });
                        }
                        else
                        {
                            stage
                                .ExpectsUnwarnedFailure(
                                    "モデルの外の物：写しの DB に置けない表の上のビュー・トリガーは計画の段で判定しない（割り切り）。実行器の前後の比較が巻き戻して名指しする"
                                )
                                .Expect(e =>
                                {
                                    e.Outcome.Exact("failed: *xb_*");
                                    e.Unchanged();
                                });
                        }
                    })
                    .Tagged(
                        IsUncheckedTriggerOnGeneratedFunctionTable(causeId, dependentId)
                            ? UncheckedTriggerOnGeneratedFunctionTableTag()
                            : UncopyableDependentTag()
                    );

                // 依存の物が読まない列 d を消す
                yield return UncopyableDependentRow(
                        causeId,
                        cause,
                        dependentId,
                        dependentSql,
                        "drop-other-column"
                    )
                    .TargetFromLive(s => s["xb"].Columns.RemoveAll(c => c.Name == "d"))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(UncopyableSourceSql)
                            .RawSetup(UncopyableTableSql("xb", cause) + dependentSql)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Absent("TableChangeBreaksDependent*");
                                e.Excluded.Empty();
                                e.After.Absent("col xb.d *");
                            })
                    )
                    .Tagged(UncopyableDependentTag());

                // 列を足す
                yield return UncopyableDependentRow(
                        causeId,
                        cause,
                        dependentId,
                        dependentSql,
                        "add-column"
                    )
                    .TargetFromLive(s => s["xb"].Columns.Add(S.Nullable("x", "TEXT")))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(UncopyableSourceSql)
                            .RawSetup(UncopyableTableSql("xb", cause) + dependentSql)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Absent("TableChangeBreaksDependent*");
                                e.Excluded.Empty();
                                e.After.Contains("col xb.x *");
                            })
                    )
                    .Tagged(UncopyableDependentTag());
            }
        }
    }

    /// <summary>表 B のトリガーが発火する表（LiveSql で作る）</summary>
    private const string UncopyableSourceSql =
        "CREATE TABLE \"xb_src\" (\"id\" INTEGER NOT NULL, CONSTRAINT \"PK_xb_src\" PRIMARY KEY (\"id\"));";

    private static ExpectationRow UncopyableDependentRow(
        string causeId,
        string cause,
        string dependentId,
        string dependentSql,
        string changeId
    ) =>
        Row(
            $"realdb-grid-uncopyable-{causeId}-{dependentId}-{changeId}",
            $"[Integration] SQLite 同期: 写しの DB に置けない表（{causeId}）の {dependentId} と変更 {changeId}",
            DialectNames.Sqlite
        );

    /// <summary>
    /// DB の外の関数の STORED の生成列を持つ表へ書くトリガー × 読む列の削除（計画の段も実行器の前後の比較も拾わない形。今の振る舞いを固定する）
    /// </summary>
    private static bool IsUncheckedTriggerOnGeneratedFunctionTable(
        string causeId,
        string dependentId
    ) => causeId == "stored-generated-function" && dependentId == "trigger";

    private static RowTag UncheckedTriggerOnGeneratedFunctionTableTag() =>
        RowTag
            .Reason(
                RowTagKind.DocumentedCharacteristic,
                $"今の振る舞いの固定・直す区切りは未起動（{Measure3Record} v6 の区切り d で見つけた形）：DB の外の関数の生成列を持つ表へ書くトリガーは、"
                    + "実行器の前後の比較も「前から壊れている」と数えて拾わない（作らない形の宣言の Pending sqlite-trigger-writing-generated-function-table）"
            )
            .Except(DialectNames.SqlServer, SqliteJudgementOnly)
            .Except(DialectNames.PostgreSql, SqliteJudgementOnly)
            .Except(DialectNames.MySql, SqliteJudgementOnly)
            .Except(DialectNames.Oracle, SqliteJudgementOnly);

    private static RowTag UncopyableDependentTag() => SqliteJudgementLedger("xs3");

    /// <summary>
    /// 表 C（XS2）：取込が名前を変えて持ち帰る列（前後に空白のある列・大文字小文字だけ違う双子の列）を DB の綴りで読むビュー・トリガー・索引は、
    /// 列の追加で壊れない。作り直しは取込が捨てた物のある表として外れ、ビュー・トリガーの規則は名指ししない
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> NameFormDependentRows()
    {
        (string Id, string Columns, string Read)[] forms =
        [
            ("padded-column", "\" c \" TEXT NULL", "\" c \""),
            ("case-twin-discarded", "\"Ä\" TEXT NULL, \"ä\" TEXT NULL", "\"ä\""),
            ("case-twin-kept", "\"Ä\" TEXT NULL, \"ä\" TEXT NULL", "\"Ä\""),
            ("non-ascii-column", "\"café\" TEXT NULL", "\"café\""),
        ];

        foreach (var (formId, columns, read) in forms)
        {
            (string Id, string Sql)[] dependents =
            [
                ("view", $"CREATE VIEW \"nv_v\" AS SELECT \"nv\".{read} FROM \"nv\";"),
                (
                    "trigger",
                    $"CREATE TRIGGER \"nv_t\" AFTER INSERT ON \"nv_src\" BEGIN INSERT INTO \"nv\" (\"id\", {read}) VALUES (NEW.\"id\", 'x'); END;"
                ),
                ("index", $"CREATE INDEX \"nv_i\" ON \"nv\" ({read});"),
            ];

            foreach (var (dependentId, dependentSql) in dependents)
            {
                yield return Row(
                        $"realdb-grid-name-form-{formId}-{dependentId}-add-column-is-not-named",
                        $"[Integration] SQLite 同期: {formId} を DB の綴りで読む {dependentId} は、列の追加で名指しせずにコミットする",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s["nv"].Columns.Add(S.Nullable("x", "TEXT")))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(NameFormTableSql(columns) + dependentSql)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Absent("TableChangeBreaksDependent*");
                                e.Excluded.Empty();
                                e.After.Contains("col nv.x *");
                            })
                    )
                    .Tagged(NameFormTag());
            }
        }

        // 作り直しは取込が捨てた物のある表として外れる（ビューは名前を変えた列を読み続けるので、ビューの規則は名指ししない）
        foreach (
            var (formId, columns, read) in forms.Where(f =>
                f.Id is "padded-column" or "case-twin-discarded"
            )
        )
        {
            yield return Row(
                    $"realdb-grid-name-form-{formId}-view-drop-other-column-is-named-as-import-discarded",
                    $"[Integration] SQLite 同期: {formId} を読むビューの表の別の列の削除は、取込が捨てた物のある表として外して名指しし、ビューは名指ししない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["nv"].Columns.RemoveAll(c => c.Name == "o"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(
                            NameFormTableSql(columns)
                                + $"CREATE VIEW \"nv_v\" AS SELECT \"nv\".{read} FROM \"nv\";"
                        )
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Contains("TableRebuildLosesImportDiscardedContent(nv): *");
                            e.Warnings.Absent("TableChangeBreaksDependent*");
                            e.Excluded.Exact("DropColumn nv.o");
                            e.Unchanged();
                        })
                )
                .Tagged(NameFormTag());
        }
    }

    /// <summary>表 C の表 nv（id・名前の形の列・o と 1 行）と、トリガーが発火する表 nv_src</summary>
    private static string NameFormTableSql(string columns) =>
        $"CREATE TABLE \"nv\" (\"id\" INTEGER NOT NULL PRIMARY KEY, {columns}, \"o\" TEXT NULL);"
        + "INSERT INTO \"nv\" (\"id\", \"o\") VALUES (1, 'o');"
        + "CREATE TABLE \"nv_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY);";

    private static RowTag NameFormTag() => SqliteJudgementLedger("xs2");

    /// <summary>
    /// 表 D（XS4）：照合順序つきのキーを的にする UPSERT のトリガーは、列の追加（作り直さない）では壊れない。作り直し（ほかの列の削除）は
    /// 列の COLLATE を落とすので、的に COLLATE を書いたトリガーだけが壊れ、計画がその削除を外して名指しする
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UpsertKeyCollationRows()
    {
        string[] collations = ["NOCASE", "RTRIM"];
        // キーの種類（Id・表と索引の文・UPSERT の的に添える WHERE）。一意索引の 2 形（4XS2）は、表の後に作る索引を的にする（索引は列の
        // COLLATE を継ぐので、一意制約と同じ期待になる）。式の索引は照合順序の軸と交差させず、表 H が受け持つ
        (string Id, string Table, string Where)[] keys =
        [
            (
                "unique",
                "CREATE TABLE \"kc\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"code\" TEXT COLLATE {0} NULL UNIQUE, \"memo\" TEXT NULL, \"extra\" TEXT NULL);",
                ""
            ),
            (
                "primary-key",
                "CREATE TABLE \"kc\" (\"code\" TEXT COLLATE {0} NOT NULL PRIMARY KEY, \"memo\" TEXT NULL, \"extra\" TEXT NULL);",
                ""
            ),
            (
                "unique-index",
                "CREATE TABLE \"kc\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"code\" TEXT COLLATE {0} NULL, \"memo\" TEXT NULL, \"extra\" TEXT NULL);"
                    + "CREATE UNIQUE INDEX \"kc_ux\" ON \"kc\" (\"code\");",
                ""
            ),
            (
                "partial-unique-index",
                "CREATE TABLE \"kc\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"code\" TEXT COLLATE {0} NULL, \"memo\" TEXT NULL, \"extra\" TEXT NULL);"
                    + "CREATE UNIQUE INDEX \"kc_ux\" ON \"kc\" (\"code\") WHERE \"code\" IS NOT NULL;",
                " WHERE \"code\" IS NOT NULL"
            ),
        ];

        foreach (var collation in collations)
        {
            foreach (var (keyId, table, where) in keys)
            {
                foreach (var targetCollates in new[] { true, false })
                {
                    var target = targetCollates ? $"\"code\" COLLATE {collation}" : "\"code\"";
                    var setup =
                        string.Format(
                            System.Globalization.CultureInfo.InvariantCulture,
                            table,
                            collation
                        )
                        + "CREATE TABLE \"kc_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"k\" TEXT NULL);"
                        + "CREATE TRIGGER \"kc_t\" AFTER INSERT ON \"kc_src\" BEGIN INSERT INTO \"kc\" (\"code\", \"memo\") VALUES (NEW.\"k\", 'm') "
                        + $"ON CONFLICT ({target}){where} DO NOTHING; END;";
                    var shape =
                        $"{collation.ToLowerInvariant()}-{keyId}-target-"
                        + (targetCollates ? "with-collate" : "without-collate");

                    yield return Row(
                            $"realdb-grid-upsert-key-{shape}-add-column-is-not-named",
                            $"[Integration] SQLite 同期: {shape} の UPSERT のトリガーは、列の追加（作り直さない）で名指しせずにコミットする",
                            DialectNames.Sqlite
                        )
                        .TargetFromLive(s => s["kc"].Columns.Add(S.Nullable("x", "TEXT")))
                        .Select(RealScenarios.SelectAll)
                        .OnRealDatabase(r =>
                            r.LiveSql(setup)
                                .Query(
                                    "fire",
                                    "INSERT INTO \"kc_src\" (\"id\", \"k\") VALUES (1, 'a');"
                                )
                                .Expect(e =>
                                {
                                    e.Outcome.Exact("committed");
                                    e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                    e.Excluded.Empty();
                                    e.After.Contains("col kc.x *");
                                    e.Probe("fire").Empty();
                                })
                        )
                        .Tagged(UpsertKeyTag(keyId));

                    yield return Row(
                            $"realdb-grid-upsert-key-{shape}-drop-other-column-"
                                + (targetCollates ? "is-named" : "is-not-named"),
                            $"[Integration] SQLite 同期: {shape} の UPSERT のトリガーの表の作り直し（ほかの列の削除）は、"
                                + (
                                    targetCollates
                                        ? "COLLATE を落とすとトリガーが壊れるので外して名指しする"
                                        : "トリガーを壊さないのでコミットする"
                                ),
                            DialectNames.Sqlite
                        )
                        .TargetFromLive(s => s["kc"].Columns.RemoveAll(c => c.Name == "extra"))
                        .Select(RealScenarios.SelectAll)
                        .OnRealDatabase(r =>
                            r.LiveSql(setup)
                                .Expect(e =>
                                {
                                    e.Outcome.Exact("committed");

                                    if (targetCollates)
                                    {
                                        e.Warnings.Contains(
                                            "TableChangeBreaksDependentTrigger(kc): kc_t"
                                        );
                                        e.Excluded.Exact("DropColumn kc.extra");
                                        e.Unchanged();
                                    }
                                    else
                                    {
                                        e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                        e.Excluded.Empty();
                                        e.After.Absent("col kc.extra *");
                                    }
                                })
                        )
                        .Tagged(UpsertKeyTag(keyId));

                    // 列の名前の集合を変えない作り直し（ほかの列の型の変更）は判定器を通らない。的に COLLATE を書いたトリガーは作り直しで
                    // 壊れ、実行器の前後の比較が巻き戻して名指しする（作らない形の宣言の Pending
                    // `sqlite-rebuild-dropping-collation-relied-on-by-trigger`）
                    var typeChangeRow = Row(
                            $"realdb-grid-upsert-key-{shape}-type-change-other-column-"
                                + (targetCollates ? "rolls-back" : "commits"),
                            $"[Integration] SQLite 同期: {shape} の UPSERT のトリガーの表の作り直し（ほかの列の型の変更）は、"
                                + (
                                    targetCollates
                                        ? "COLLATE を落としてトリガーを壊すので実行器が巻き戻して名指しする"
                                        : "トリガーを壊さないのでコミットする"
                                ),
                            DialectNames.Sqlite
                        )
                        .TargetFromLive(s => s.Col("kc", "extra").DataType = "VARCHAR(50)")
                        .Select(RealScenarios.SelectAll);

                    yield return (
                        targetCollates
                            ? typeChangeRow.OnRealDatabase(r =>
                                r.LiveSql(setup)
                                    .ExpectsUnwarnedFailure(
                                        "モデルの外の物：作り直しが落とす照合順序に頼る UPSERT のトリガー（計画の段は列の名前の集合を変えない作り直しを判定しない）。実行器の前後の比較が巻き戻して名指しする"
                                    )
                                    .Expect(e =>
                                    {
                                        e.Outcome.Exact("failed: *kc_t*");
                                        e.Unchanged();
                                    })
                            )
                            : typeChangeRow.OnRealDatabase(r =>
                                r.LiveSql(setup)
                                    .Expect(e =>
                                    {
                                        e.Outcome.Exact("committed");
                                        e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                        e.After.Contains("col kc.extra VARCHAR(50) *");
                                    })
                            )
                    ).Tagged(UpsertKeyTag(keyId));

                    // 作り直す理由になる項目が解決できない表は作り直さない（製品の再構築の合成の判定）。列 x の追加と、選ばなかった新しい列 y
                    // への一意制約の追加を同じ表で選ぶと、一意制約の追加は合成で解決できず（依存の除外が後で外す）、表は作り直さないので、
                    // 判定器は列の追加の文で試して名指ししない
                    if (targetCollates)
                    {
                        yield return Row(
                                $"realdb-grid-upsert-key-{shape}-add-column-with-unresolvable-unique-add-is-not-named",
                                $"[Integration] SQLite 同期: {shape} の UPSERT のトリガーの表へ、解決できない一意制約の追加と一緒に列を足す同期（作り直さない）は、名指しせずに列を足す",
                                DialectNames.Sqlite
                            )
                            .TargetFromLive(s =>
                            {
                                s["kc"].Columns.Add(S.Nullable("x", "TEXT"));
                                s["kc"].Columns.Add(S.Nullable("y", "TEXT"));
                                s.Unique("kc", "uq_kc_y", "y");
                            })
                            .Select(items =>
                            {
                                foreach (var item in items)
                                {
                                    item.IsSelected = !(
                                        item.Kind == SchemaDiffKind.AddColumn
                                        && item.ColumnName == "y"
                                    );
                                }
                            })
                            .OnRealDatabase(r =>
                                r.LiveSql(setup)
                                    .Expect(e =>
                                    {
                                        e.Outcome.Exact("committed");
                                        e.Warnings.Contains(
                                            "SelectedItemRequiresUnselectedItem(kc): *"
                                        );
                                        e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                        e.Excluded.Exact("AddUniqueConstraint kc uq=uq_kc_y");
                                        e.After.Contains("col kc.x *");
                                    })
                            )
                            .Tagged(UpsertKeyTag(keyId));
                    }

                    // 列の追加と型の変更を同じ表で選ぶと作り直す（製品の再構築の合成の判定）。判定器は作り直しの形で試し、的に COLLATE を
                    // 書いたトリガーを壊すので列の追加を外して名指しする。型の変更は流れて作り直しがトリガーを壊し、実行器が巻き戻す
                    // （列の名前の集合を変えない作り直しの形＝作らない形の宣言の Pending と同じ）
                    var addAndTypeChangeRow = Row(
                            $"realdb-grid-upsert-key-{shape}-add-column-with-type-change-"
                                + (targetCollates ? "is-named-and-rolls-back" : "commits"),
                            $"[Integration] SQLite 同期: {shape} の UPSERT のトリガーの表へ、型の変更と一緒に列を足す同期（作り直す）は、"
                                + (
                                    targetCollates
                                        ? "作り直しの形で試して列の追加を名指しして外し、型の変更の作り直しを実行器が巻き戻す"
                                        : "トリガーを壊さないのでコミットする"
                                ),
                            DialectNames.Sqlite
                        )
                        .TargetFromLive(s =>
                        {
                            s["kc"].Columns.Add(S.Nullable("x", "TEXT"));
                            s.Col("kc", "extra").DataType = "VARCHAR(50)";
                        })
                        .Select(RealScenarios.SelectAll);

                    yield return (
                        targetCollates
                            ? addAndTypeChangeRow.OnRealDatabase(r =>
                                r.LiveSql(setup)
                                    .ExpectsUnwarnedFailure(
                                        "モデルの外の物：作り直しが落とす照合順序に頼る UPSERT のトリガー（計画は列の追加を外すが、型の変更の作り直しは流れる）。実行器の前後の比較が巻き戻して名指しする"
                                    )
                                    .Expect(e =>
                                    {
                                        e.Warnings.Contains(
                                            "TableChangeBreaksDependentTrigger(kc): kc_t"
                                        );
                                        e.Excluded.Exact("AddColumn kc.x");
                                        e.Outcome.Exact("failed: *kc_t*");
                                        e.Unchanged();
                                    })
                            )
                            : addAndTypeChangeRow.OnRealDatabase(r =>
                                r.LiveSql(setup)
                                    .Expect(e =>
                                    {
                                        e.Outcome.Exact("committed");
                                        e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                        e.Excluded.Empty();
                                        e.After.Contains(
                                            "col kc.x *",
                                            "col kc.extra VARCHAR(50) *"
                                        );
                                    })
                            )
                    ).Tagged(UpsertKeyTag(keyId));
                }
            }
        }
    }

    private static RowTag UpsertKeyTag() => SqliteJudgementLedger("xs4");

    /// <summary>表 D の行の札（一意索引の 2 形は 4 回目の効果測定の 4XS2 で足したキーの種類）</summary>
    private static RowTag UpsertKeyTag(string keyId) =>
        keyId.EndsWith("-index", System.StringComparison.Ordinal)
            ? UpsertTargetTimingTag()
            : UpsertKeyTag();

    /// <summary>
    /// 表 E（XS5）：大文字小文字だけ違う表名（SQLite は ASCII の外を畳まないので別の表）。図が採った表を消すと、捨てた表のトリガーが
    /// 採った表へ書くなら壊れるので名指しして外す
    /// </summary>
    /// <remarks>
    /// 名指ししない側（捨てた表のトリガーが採った表へ書かない）は行にしない：採った表の削除がコミットすると、取り込み直しで捨てた表が
    /// 図に現れ、汎用の表明 2（選んだ項目が消える）がいつも落ちる（土台の性質）。消した表自身のトリガーを数えない側は、既存の行
    /// <c>realdb-trigger-same-table-drop-table-is-not-named</c> が受け持つ。
    /// </remarks>
    /// <summary>
    /// 周の後に足す暗黙の項目（端が消える外部キーの削除）だけで作り直す表への列の追加。親の表の削除を選び、外部キーの削除を選ばないと、
    /// 子の表は暗黙の外部キーの削除で作り直す。判定器へ渡す作り直す表は除外の周の並び（作り直しの展開を含む）から求めるので、この子の表は
    /// 作り直すと数えず、列の追加の文で試す
    /// </summary>
    /// <remarks>
    /// 的に COLLATE を書いた UPSERT のトリガーは作り直しで壊れ、計画の段は名指しせず、実行器の前後の比較が巻き戻して名指しする（今の振る舞いの
    /// 固定。作り直す表に数えても、列の追加を外すだけで作り直しは流れるので巻き戻りは変わらない。作らない形の宣言の Pending
    /// <c>sqlite-rebuild-dropping-collation-relied-on-by-trigger</c>）。COLLATE を書かない側はコミットする。
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > VanishingForeignKeyRebuildRows()
    {
        foreach (var targetCollates in new[] { true, false })
        {
            var target = targetCollates ? "\"code\" COLLATE NOCASE" : "\"code\"";
            var setup =
                "CREATE TABLE \"vk_p\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                + "CREATE TABLE \"vk_c\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"code\" TEXT COLLATE NOCASE NULL UNIQUE, \"pid\" INTEGER NULL, "
                + "CONSTRAINT \"fk_vk_c_p\" FOREIGN KEY (\"pid\") REFERENCES \"vk_p\" (\"id\"));"
                + "CREATE TABLE \"vk_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"k\" TEXT NULL);"
                + "CREATE TRIGGER \"vk_t\" AFTER INSERT ON \"vk_src\" BEGIN INSERT INTO \"vk_c\" (\"code\") VALUES (NEW.\"k\") "
                + $"ON CONFLICT ({target}) DO NOTHING; END;";
            var row = Row(
                    "realdb-grid-vanishing-fk-rebuild-add-column-target-"
                        + (targetCollates ? "with-collate-rolls-back" : "without-collate-commits"),
                    "[Integration] SQLite 同期: 親の表の削除で暗黙に外部キーを外して作り直す子の表への列の追加は、作り直すと数えずに列の追加の文で試し、"
                        + (
                            targetCollates
                                ? "COLLATE を落とすとトリガーが壊れるので実行器が巻き戻して名指しする"
                                : "トリガーを壊さないのでコミットする"
                        ),
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s.Relationships.RemoveAll(rel => rel.ConstraintName == "fk_vk_c_p");
                    s.Entities.Remove(s["vk_p"]);
                    s["vk_c"].Columns.Add(S.Nullable("x", "TEXT"));
                })
                .Select(items =>
                {
                    foreach (var item in items)
                    {
                        item.IsSelected = item.Kind != SchemaDiffKind.DropForeignKey;
                    }
                });

            yield return targetCollates
                ? row.OnRealDatabase(r =>
                        r.LiveSql(setup)
                            .ExpectsUnwarnedFailure(
                                "モデルの外の物：作り直しが落とす照合順序に頼る UPSERT のトリガー（暗黙の外部キーの削除で作り直す表は、計画の段が作り直すと数えない）。実行器の前後の比較が巻き戻して名指しする"
                            )
                            .Expect(e =>
                            {
                                e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                e.Outcome.Exact("failed: *vk_t*");
                                e.Unchanged();
                            })
                    )
                    .Tagged(UncountedRebuildTag())
                : row.OnRealDatabase(r =>
                        r.LiveSql(setup)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                e.Excluded.Empty();
                                e.After.Absent("table vk_p");
                                e.After.Contains("col vk_c.x *");
                            })
                    )
                    .Tagged(UpsertKeyTag());
        }
    }

    /// <summary>
    /// 親の表の削除だけ（子の表は列を変えず、暗黙の外部キーの削除で作り直す）。写しの子の表は外部キーを持ったまま残るので、写しの接続が外部キーを
    /// 検査すると、子へ書くトリガーを「消えた親を参照する」と数えて親の表の削除を外す。実行器と同じく外部キーの検査を切って試す
    /// </summary>
    private static ScenarioRow<SyncPlanExpectationInput> VanishingForeignKeyParentDropOnlyRow() =>
        Row(
                "realdb-grid-vanishing-fk-parent-drop-only-trigger-writing-child-is-not-named",
                "[Integration] SQLite 同期: 子の表へ書くトリガーがあっても、親の表の削除（子の表は暗黙に外部キーを外して作り直す）は名指しせずにコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s.Relationships.RemoveAll(rel => rel.ConstraintName == "fk_vk_c_p");
                s.Entities.Remove(s["vk_p"]);
            })
            .Select(items =>
            {
                foreach (var item in items)
                {
                    item.IsSelected = item.Kind != SchemaDiffKind.DropForeignKey;
                }
            })
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"vk_p\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                            + "CREATE TABLE \"vk_c\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"code\" TEXT NULL, \"pid\" INTEGER NULL, "
                            + "CONSTRAINT \"fk_vk_c_p\" FOREIGN KEY (\"pid\") REFERENCES \"vk_p\" (\"id\"));"
                            + "CREATE TABLE \"vk_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"k\" TEXT NULL);"
                            + "CREATE TRIGGER \"vk_t\" AFTER INSERT ON \"vk_src\" BEGIN INSERT INTO \"vk_c\" (\"code\") VALUES (NEW.\"k\"); END;"
                    )
                    .Query("fire", "INSERT INTO \"vk_src\" (\"id\", \"k\") VALUES (1, 'a');")
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                        e.Excluded.Empty();
                        e.After.Absent("table vk_p");
                        e.Probe("fire").Empty();
                    })
            )
            .Tagged(SqliteJudgementLedger("xs10"));

    private static RowTag UncountedRebuildTag() =>
        RowTag
            .Reason(
                RowTagKind.DocumentedCharacteristic,
                $"今の振る舞いの固定・直す区切りは未起動（{Measure3Record} v6 の区切り d の隣の枝）：周の後に足す暗黙の外部キーの削除だけで作り直す表は、"
                    + "判定器へ渡す作り直す表に数えない（作らない形の宣言の Pending sqlite-rebuild-dropping-collation-relied-on-by-trigger）"
            )
            .Except(DialectNames.SqlServer, SqliteJudgementOnly)
            .Except(DialectNames.PostgreSql, SqliteJudgementOnly)
            .Except(DialectNames.MySql, SqliteJudgementOnly)
            .Except(DialectNames.Oracle, SqliteJudgementOnly);

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> CaseTwinTableTriggerRows()
    {
        yield return Row(
                "realdb-grid-case-twin-table-trigger-writes-dropped-table-drop-table-is-named",
                "[Integration] SQLite 同期: 大文字小文字だけ違う表名の捨てた表のトリガーが採った表へ書くなら、採った表の削除は壊すので名指しして外す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s.Entities.Remove(s["Ä"]))
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"Ä\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"v\" TEXT NULL);"
                            + "CREATE TABLE \"ä\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"v\" TEXT NULL);"
                            + "CREATE TRIGGER \"tw_t\" AFTER INSERT ON \"ä\" BEGIN INSERT INTO \"Ä\" (\"id\", \"v\") VALUES (NEW.\"id\", 'x'); END;"
                    )
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Contains("TableChangeBreaksDependentTrigger(Ä): tw_t");
                        e.Excluded.Exact("DropTable Ä");
                        e.Unchanged();
                    })
            )
            .Tagged(SqliteJudgementLedger("xs5"));
    }

    /// <summary>
    /// 表 H（4XS2）：UPSERT のトリガーの的のキーを作る時点（表を作る文の中の一意制約／表の後に作る一意索引・部分索引・式の索引）× 変更。
    /// 計画の段の写しは、同期の前のトリガーを索引を作った後に測る。前に測っていたため、表の後に作る索引を的にするトリガーを「前から壊れている」と
    /// 数え、トリガーが読む列の削除を名指しも除外もせず、実行器が同期全体を巻き戻していた（区切り d の退行）
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> UpsertTargetTimingRows()
    {
        const string counterColumns =
            "CREATE TABLE \"uc\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"k\" TEXT NULL, \"n\" INTEGER NULL, \"extra\" TEXT NULL";
        (string Id, string CounterSql, string Target)[] keys =
        [
            (
                "unique-constraint",
                counterColumns + ", CONSTRAINT \"UQ_uc_k\" UNIQUE (\"k\"));",
                "(\"k\")"
            ),
            (
                "unique-index",
                counterColumns + ");CREATE UNIQUE INDEX \"uc_ux\" ON \"uc\" (\"k\");",
                "(\"k\")"
            ),
            (
                "partial-unique-index",
                counterColumns
                    + ");CREATE UNIQUE INDEX \"uc_ux\" ON \"uc\" (\"k\") WHERE \"k\" IS NOT NULL;",
                "(\"k\") WHERE \"k\" IS NOT NULL"
            ),
            (
                "expression-unique-index",
                counterColumns + ");CREATE UNIQUE INDEX \"uc_ux\" ON \"uc\" (lower(\"k\"));",
                "(lower(\"k\"))"
            ),
        ];

        foreach (var (keyId, counterSql, target) in keys)
        {
            var setup =
                counterSql
                + "CREATE TABLE \"us\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"note\" TEXT NULL, \"other\" TEXT NULL);"
                + "CREATE TRIGGER \"us_t\" AFTER INSERT ON \"us\" BEGIN INSERT INTO \"uc\" (\"k\", \"n\") VALUES (NEW.\"note\", 1) "
                + $"ON CONFLICT {target} DO UPDATE SET \"n\" = \"n\" + 1; END;";
            const string fire =
                "INSERT INTO \"us\" (\"id\", \"note\") VALUES (10, 'a'); INSERT INTO \"us\" (\"id\", \"note\") VALUES (11, 'a');";

            // トリガーが読む列の削除：トリガーが発火できなくなるので外して名指しする（4XS2 の形）
            yield return Row(
                    $"realdb-grid-upsert-target-{keyId}-drop-read-column-is-named",
                    $"[Integration] SQLite 同期: {keyId} を的にする UPSERT のトリガーが読む列の削除は、外して名指しする",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s => s["us"].Columns.RemoveAll(c => c.Name == "note"))
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(setup)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Single("TableChangeBreaksDependentTrigger(us): us_t");
                            e.Excluded.Exact("DropColumn us.note");
                            e.Unchanged();
                        })
                )
                .Tagged(UpsertTargetTimingTag());

            // 名指ししない側：トリガーの表のほかの列の削除（作り直す）・キーの表の作り直し（索引を原文で作り直す）・列の追加
            (
                string Id,
                string Description,
                Action<ExpectationSchema> Target,
                string After
            )[] changes =
            [
                (
                    "drop-other-source-column",
                    "トリガーの表のほかの列の削除（作り直す）",
                    s => s["us"].Columns.RemoveAll(c => c.Name == "other"),
                    "col us.other *"
                ),
                (
                    "drop-key-table-column",
                    "キーの表のほかの列の削除（索引を原文で作り直す）",
                    s => s["uc"].Columns.RemoveAll(c => c.Name == "extra"),
                    "col uc.extra *"
                ),
                (
                    "add-source-column",
                    "トリガーの表への列の追加（作り直さない）",
                    s => s["us"].Columns.Add(S.Nullable("x", "TEXT")),
                    ""
                ),
            ];

            foreach (var (changeId, description, edit, droppedLine) in changes)
            {
                yield return Row(
                        $"realdb-grid-upsert-target-{keyId}-{changeId}-is-not-named",
                        $"[Integration] SQLite 同期: {keyId} を的にする UPSERT のトリガーは、{description}で壊れないので名指しせずにコミットし、同期の後も発火する",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(edit)
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(setup)
                            .Query("fire", fire)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Absent("TableChangeBreaksDependentTrigger*");
                                e.Excluded.Empty();
                                e.Probe("fire").Empty();

                                if (droppedLine.Length > 0)
                                {
                                    e.After.Absent(droppedLine);
                                }
                                else
                                {
                                    e.After.Contains("col us.x *");
                                }
                            })
                    )
                    .Tagged(UpsertTargetTimingTag());
            }
        }
    }

    private static RowTag UpsertTargetTimingTag() => SqliteJudgementLedger("4xs2");

    /// <summary>
    /// 表 I（5XS1）：表のオプション（無い・STRICT・WITHOUT ROWID）× 依存の物（列の並びを書いた <c>SELECT *</c> のビュー・列の並びの無い
    /// <c>INSERT</c> のトリガー・列を名前で読むビュー）× 変更（列の追加・読む列の削除）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 写しの DB は列の追加を型 <c>ANY</c> で試す（STRICT の表は型の無い列の追加を断る）ので、STRICT の表への列の追加が壊す列の並びを書いた
    /// <c>SELECT *</c> のビュー・列の並びの無い <c>INSERT</c> のトリガーを名指しする。写しで断られた文を捨てて「壊れない」と答えると、STRICT の
    /// 列の追加の 2 行が赤になる（実行器が同期全体を巻き戻す）。
    /// </para>
    /// <para>
    /// 列を名前で読むビューの列の追加は壊れない対照で、写しの文を型の無い文に戻すと、写しで断られた表を保守側（除外）に数える腕が偽に名指しして
    /// 赤になる。読む列の削除は作り直しの置き換えの文で試す（写しの置き換えの表はオプションを持たない）。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> TableOptionRows()
    {
        (string Id, string Clause)[] options =
        [
            ("none", ""),
            ("strict", " STRICT"),
            ("without-rowid", " WITHOUT ROWID"),
        ];
        (string Id, string Name, string Kind, string Sql, bool BreaksOnAdd)[] dependents =
        [
            (
                "positional-view",
                "ti_v",
                "View",
                "CREATE VIEW \"ti_v\" (\"x\", \"y\", \"z\") AS SELECT * FROM \"ti\";",
                true
            ),
            (
                "positional-trigger",
                "ti_t",
                "Trigger",
                "CREATE TRIGGER \"ti_t\" AFTER INSERT ON \"ti_src\" BEGIN INSERT INTO \"ti\" VALUES (NEW.\"id\", 'a', 'b'); END;",
                true
            ),
            (
                "read-view",
                "ti_r",
                "View",
                "CREATE VIEW \"ti_r\" AS SELECT \"a\" FROM \"ti\";",
                false
            ),
        ];

        foreach (var (optionId, clause) in options)
        {
            var tableSql =
                $"CREATE TABLE \"ti\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" TEXT NULL, \"b\" TEXT NULL){clause};"
                + "INSERT INTO \"ti\" (\"id\", \"a\", \"b\") VALUES (1, 'a', 'b');"
                + "CREATE TABLE \"ti_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY);";

            foreach (var (dependentId, name, kind, dependentSql, breaksOnAdd) in dependents)
            {
                yield return Row(
                        $"realdb-grid-table-option-{optionId}-{dependentId}-add-column-is-{(breaksOnAdd ? "named" : "not-named")}",
                        breaksOnAdd
                            ? $"[Integration] SQLite 同期: 表のオプション {optionId} の表への列の追加が {dependentId} を壊すので、外して名指しする"
                            : $"[Integration] SQLite 同期: 表のオプション {optionId} の表への列の追加は {dependentId} を壊さないので、名指しせずにコミットする",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s["ti"].Columns.Add(S.Nullable("c", "TEXT")))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(tableSql + dependentSql)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");

                                if (breaksOnAdd)
                                {
                                    e.Warnings.Contains(
                                        $"TableChangeBreaksDependent{kind}(ti): {name}"
                                    );
                                    e.Excluded.Exact("AddColumn ti.c");
                                    e.Unchanged();
                                }
                                else
                                {
                                    e.Warnings.Absent("TableChangeBreaksDependent*");
                                    e.Excluded.Empty();
                                    e.After.Contains("col ti.c *");
                                }
                            })
                    )
                    .Tagged(TableOptionTag());

                yield return Row(
                        $"realdb-grid-table-option-{optionId}-{dependentId}-drop-read-column-is-named",
                        $"[Integration] SQLite 同期: 表のオプション {optionId} の表の読む列の削除が {dependentId} を壊すので、外して名指しする",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s["ti"].Columns.RemoveAll(c => c.Name == "a"))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(tableSql + dependentSql)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");
                                e.Warnings.Contains(
                                    $"TableChangeBreaksDependent{kind}(ti): {name}"
                                );
                                e.Excluded.Exact("DropColumn ti.a");
                                e.Unchanged();
                            })
                    )
                    .Tagged(TableOptionTag());
            }
        }
    }

    /// <summary>
    /// 表 I の因子「足す列の型」（6XSB6）：表のオプション（無い・STRICT・WITHOUT ROWID）× 足す列の型（STRICT が受ける 4 つ・受ける型の
    /// 小文字・受けない 3 つ・受ける型の引数つき）と、同じ表をほかの変更で作り直す行
    /// </summary>
    /// <remarks>
    /// <para>
    /// STRICT の表は INT・INTEGER・REAL・TEXT・BLOB・ANY（大文字小文字を問わず・引数なし）のほかの型の列を <c>ALTER TABLE … ADD COLUMN</c>
    /// で断る。計画はその列の追加を外して <c>AddColumnTypeRefusedByTable</c> で名指しし、ほかの表のオプションの表と受ける型は名指しせずに
    /// 列を足す。判定を外すと STRICT の受けない型の 4 行が巻き戻りで赤になり、大文字小文字を区別すると小文字の行が、引数を許すと
    /// <c>INT(10)</c> の行が赤になる。
    /// </para>
    /// <para>
    /// 作り直しの行は、受けない型の列の追加と別の列の型の変更を選ぶ。作り直しは STRICT を落とすので列の追加も通り、計画は名指ししない
    /// （作り直す表を見ずに外すと赤）。表のオプションの表の作り直しを単独で流す行も兼ねる（作り直しが落とす表のオプションの警告）。
    /// 前後に空白のある型の表記は、DDL・同期の入口（<c>SqlTypeText</c>）が先に断ってこの判定に届かないので水準にしない。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> TableOptionAddedTypeRows()
    {
        (string Id, string Clause, string? DroppedOption)[] options =
        [
            ("none", "", null),
            ("strict", " STRICT", "STRICT"),
            ("without-rowid", " WITHOUT ROWID", "WITHOUT ROWID"),
        ];
        (string Id, string Type, bool StrictAccepts)[] types =
        [
            ("text", "TEXT", true),
            ("int", "INT", true),
            ("real", "REAL", true),
            ("blob", "BLOB", true),
            ("lowercase-integer", "integer", true),
            ("datetime", "DATETIME", false),
            ("nvarchar", "NVARCHAR(50)", false),
            ("decimal", "DECIMAL(10,2)", false),
            ("int-with-argument", "INT(10)", false),
        ];

        foreach (var (optionId, clause, droppedOption) in options)
        {
            var tableSql =
                $"CREATE TABLE \"ti\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" TEXT NULL, \"b\" TEXT NULL){clause};"
                + "INSERT INTO \"ti\" (\"id\", \"a\", \"b\") VALUES (1, 'a', 'b');";

            foreach (var (typeId, type, strictAccepts) in types)
            {
                var refused = optionId == "strict" && !strictAccepts;

                yield return Row(
                        $"realdb-grid-table-option-{optionId}-add-{typeId}-column-is-{(refused ? "named" : "not-named")}",
                        refused
                            ? $"[Integration] SQLite 同期: 表のオプション {optionId} の表へ {type} の列を足すと断られるので、外して名指しする"
                            : $"[Integration] SQLite 同期: 表のオプション {optionId} の表へ {type} の列を足すのは通るので、名指しせずに足す",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s["ti"].Columns.Add(S.Nullable("c", type)))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(tableSql)
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");

                                if (refused)
                                {
                                    e.Warnings.Single(
                                        $"AddColumnTypeRefusedByTable(ti): c ({type})"
                                    );
                                    e.Excluded.Exact("AddColumn ti.c");
                                    e.Unchanged();
                                }
                                else
                                {
                                    e.Warnings.Absent("AddColumnTypeRefusedByTable*");
                                    e.Excluded.Empty();
                                    e.After.Contains("col ti.c *");
                                }
                            })
                    )
                    .Tagged(TableOptionAddedTypeTag());
            }

            yield return Row(
                    $"realdb-grid-table-option-{optionId}-rebuild-with-add-datetime-column-is-not-named",
                    $"[Integration] SQLite 同期: 表のオプション {optionId} の表を作り直す同期では、DATETIME の列の追加も作り直しが受けるので名指ししない",
                    DialectNames.Sqlite
                )
                .TargetFromLive(s =>
                {
                    s["ti"].Columns.Add(S.Nullable("c", "DATETIME"));
                    s.Col("ti", "b").DataType = "INTEGER";
                })
                .Select(RealScenarios.SelectAll)
                .OnRealDatabase(r =>
                    r.LiveSql(tableSql)
                        .Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("AddColumnTypeRefusedByTable*");
                            e.Excluded.Empty();
                            e.After.Contains("col ti.c *");

                            if (droppedOption is null)
                            {
                                e.Warnings.Absent("TableRebuildDropsColumnAttribute*");
                            }
                            else
                            {
                                e.Warnings.Single(
                                    $"TableRebuildDropsColumnAttribute(ti): {droppedOption}"
                                );
                            }
                        })
                )
                .Tagged(TableOptionAddedTypeTag());
        }
    }

    private static RowTag TableOptionAddedTypeTag() => SqliteJudgementLedger("m6-xsb6");

    /// <summary>
    /// 表 I の隣（5XS1・G2 の項目 4）：作り直しの一時表の名前の表が DB にある表の、読む列・読まない列の削除と、依存の物の無い表の列の削除。
    /// 写しは同期スクリプトの作り直しと同じ一時表の名前で置き換えるので、写しで置き換えが断られるのは同期の作り直しも断られるときだけ
    /// </summary>
    /// <remarks>
    /// <para>
    /// 写しの一時表の名前が同期の作り直しと違うと、その名前の表がある DB で、同期が通る読まない列の削除まで保守側（除外）に名指しして外す。
    /// view-check の形（<c>{表}_quicker_view_check</c> の表がある DB）はその対照で、読む列の削除だけを名指しする（写しの名前を
    /// <c>_quicker_view_check</c> にすると、読まない列の 2 行が赤になる）。
    /// </para>
    /// <para>
    /// rebuild の形は、作り直しの一時表の名前（<c>SyncAuxiliaryNames.RebuildTable</c>＝<c>quicker_sync_rebuild_{表}</c>）の表が残った DB。
    /// 同期スクリプトと写しは作り直す表の一時の名前 1 つだけを先に <c>DROP TABLE IF EXISTS</c> で消すので、作り直しは断られずにコミットし、
    /// 名指しは依存の物が壊れるときだけになる（依存の物の無い表も巻き戻らない）。作り直さない表の一時の名前の表
    /// （<c>quicker_sync_rebuild_pc_src</c>）は消さない（探針 <c>leftovers</c>）。前置きは取込が告知せずに外す QuickER の予約の名前で、
    /// 利用者の表とぶつからない（<c>src/QuickER.Dialects/CLAUDE.md</c>「双方向同期の補助の物の名前（SyncAuxiliaryNames）」）。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> TempNameCollisionRows()
    {
        (string Id, string Table)[] collisions =
        [
            ("view-check", "pc_quicker_view_check"),
            ("rebuild", SyncAuxiliaryNames.RebuildTable("pc")),
        ];
        (string Id, string Name, string Kind, string Sql, string Dropped, bool Breaks)[] cases =
        [
            ("no-dependent-drop-column", "", "", "", "b", false),
            (
                "view-drop-read-column",
                "pc_v",
                "View",
                "CREATE VIEW \"pc_v\" AS SELECT \"a\" FROM \"pc\";",
                "a",
                true
            ),
            (
                "view-drop-other-column",
                "pc_v",
                "View",
                "CREATE VIEW \"pc_v\" AS SELECT \"a\" FROM \"pc\";",
                "b",
                false
            ),
            (
                "trigger-drop-read-column",
                "pc_t",
                "Trigger",
                "CREATE TRIGGER \"pc_t\" AFTER INSERT ON \"pc_src\" BEGIN UPDATE \"pc\" SET \"a\" = 'x'; END;",
                "a",
                true
            ),
            (
                "own-trigger-drop-other-column",
                "pc_t",
                "Trigger",
                "CREATE TRIGGER \"pc_t\" AFTER INSERT ON \"pc\" BEGIN INSERT INTO \"pc_src\" (\"id\") VALUES (NEW.\"id\"); END;",
                "b",
                false
            ),
        ];

        foreach (var (collisionId, collisionTable) in collisions)
        {
            var tableSql =
                "CREATE TABLE \"pc\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" TEXT NULL, \"b\" TEXT NULL);"
                + "INSERT INTO \"pc\" (\"id\", \"a\", \"b\") VALUES (1, 'a', 'b');"
                + $"CREATE TABLE \"{collisionTable}\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                + "CREATE TABLE \"pc_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                + "CREATE TABLE \"quicker_sync_rebuild_pc_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY);";

            foreach (var (caseId, name, kind, dependentSql, dropped, breaks) in cases)
            {
                // どちらの名前の表があっても、作り直しは一時の名前の表を先に消すので、名指しするのは依存の物が壊れるときだけ
                var named = breaks;

                yield return Row(
                        $"realdb-grid-temp-name-collision-{collisionId}-{caseId}-is-{(named ? "named" : "not-named")}",
                        $"[Integration] SQLite 同期: 一時表の名前 {collisionId} の表がある表の {caseId}",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(s => s["pc"].Columns.RemoveAll(c => c.Name == dropped))
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                        r.LiveSql(tableSql + dependentSql)
                            .Query(
                                "leftovers",
                                "SELECT \"name\" FROM sqlite_master WHERE type = 'table' AND name GLOB 'quicker_sync_rebuild_*' ORDER BY \"name\";"
                            )
                            .Expect(e =>
                            {
                                e.Outcome.Exact("committed");

                                // 作り直さない表の一時の名前の表は残り、作り直した表の一時の名前の表は作り直しが消して名前を変える
                                e.Probe("leftovers")
                                    .Exact(
                                        collisionId == "rebuild" && named
                                            ?
                                            [
                                                "quicker_sync_rebuild_pc",
                                                "quicker_sync_rebuild_pc_src",
                                            ]
                                            : ["quicker_sync_rebuild_pc_src"]
                                    );

                                if (named)
                                {
                                    e.Warnings.Contains(
                                        $"TableChangeBreaksDependent{kind}(pc): {name}"
                                    );
                                    e.Excluded.Exact($"DropColumn pc.{dropped}");
                                    e.Unchanged();
                                }
                                else
                                {
                                    e.Warnings.Absent("TableChangeBreaksDependent*");
                                    e.Excluded.Empty();
                                    e.After.Absent($"col pc.{dropped} *");
                                }
                            })
                    )
                    .Tagged(SqliteJudgementLedger("g2-rebuild-temp-name"));
            }
        }
    }

    /// <summary>
    /// 表 J（5PC1）：読み方（列を名前で読む <c>SELECT *</c> のビュー・列の並びを書いた <c>SELECT *</c> のビュー・列の並びの無い <c>INSERT</c> の
    /// トリガー・<c>INSERT … SELECT *</c> のトリガー・列の並びを書いた <c>INSERT</c> のトリガー）× 変更（並べ替え・真ん中の列の名前の変更・
    /// 末尾の列の名前の変更・並べ替えと型の変更）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 位置で読み書きする物（列の並びを書いた <c>SELECT *</c>・列の並びの無い <c>INSERT</c>・<c>INSERT … SELECT *</c>）は、残る列の位置を動かす変更
    /// （並べ替え・真ん中の列の名前の変更）の後も読める・発火できるまま別の列を指すので、その表の列の削除・追加・列順の変更を外して
    /// <c>TableChangeShiftsPositionalDependent</c> で名指しする。並べ替えと型の変更では、型の変更だけを流す。末尾の列の名前の変更は位置を
    /// 動かさないので名指ししない。名前で読み書きする物は、どの変更でも名指ししない（読む列を変えない形にしてある）。
    /// </para>
    /// <para>
    /// 位置を動かす変更の判定をやめると、位置で読み書きする物の 6 行が赤になる（ビューの値の探針が別の列の値を読む）。名前で読む物の
    /// 名指しや末尾の名前の変更の名指しは、位置で読み書きする物の判定を保守側（除外）に広げると赤になる。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> PositionalDependentRows()
    {
        const string tableSql =
            "CREATE TABLE \"pj\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" TEXT NULL, \"b\" TEXT NULL, \"c\" TEXT NULL);"
            + "INSERT INTO \"pj\" (\"id\", \"a\", \"b\", \"c\") VALUES (1, 'a', 'b', 'c');"
            + "CREATE TABLE \"pj_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
            + "CREATE TABLE \"pj_log\" (\"id\" INTEGER NULL, \"a\" TEXT NULL, \"b\" TEXT NULL, \"c\" TEXT NULL);";

        // 読み方：Id・名前・SQL・位置で読み書きするか・値の探針（ビューだけ）
        (string Id, string Name, string Sql, bool Positional, string? Probe)[] dependents =
        [
            (
                "by-name-star-view",
                "pj_star",
                "CREATE VIEW \"pj_star\" AS SELECT * FROM \"pj\";",
                false,
                "SELECT * FROM \"pj_star\";"
            ),
            (
                "listed-star-view",
                "pj_listed",
                "CREATE VIEW \"pj_listed\" (\"w\", \"x\", \"y\", \"z\") AS SELECT * FROM \"pj\";",
                true,
                "SELECT * FROM \"pj_listed\";"
            ),
            (
                "insert-without-column-list",
                "pj_ins",
                "CREATE TRIGGER \"pj_ins\" AFTER INSERT ON \"pj_src\" BEGIN INSERT INTO \"pj\" VALUES (NEW.\"id\" + 100, 'a', 'b', 'c'); END;",
                true,
                null
            ),
            (
                "insert-select-star",
                "pj_copy",
                "CREATE TRIGGER \"pj_copy\" AFTER INSERT ON \"pj_src\" BEGIN INSERT INTO \"pj_log\" SELECT * FROM \"pj\" WHERE \"id\" = NEW.\"id\"; END;",
                true,
                null
            ),
            (
                "insert-with-column-list",
                "pj_named",
                "CREATE TRIGGER \"pj_named\" AFTER INSERT ON \"pj_src\" BEGIN INSERT INTO \"pj\" (\"id\", \"a\") VALUES (NEW.\"id\" + 100, 'a'); END;",
                false,
                null
            ),
        ];

        // 変更：Id・目標の図の変更・位置を動かすか・位置の規則が外す項目・残って流れる変更の後の列（無ければ DB は変わらない）・
        // ビューの探針の同期の後の値（名前で読むビュー・列の並びを書いたビューの順）
        (
            string Id,
            System.Action<ExpectationSchema> Change,
            bool Shifts,
            string[] Excluded,
            string? AfterColumn,
            string ByNameProbe,
            string ListedProbe
        )[] changes =
        [
            (
                "reorder-columns",
                s => MoveColumn(s["pj"], "c", 1),
                true,
                ["ReorderColumns pj*"],
                null,
                "1 c=c a=a b=b",
                "1 x=a y=b z=c"
            ),
            (
                "rename-middle-column",
                s =>
                {
                    s["pj"].Columns.RemoveAll(c => c.Name == "b");
                    s["pj"].Columns.Add(S.Nullable("b2", "TEXT"));
                },
                true,
                ["DropColumn pj.b", "AddColumn pj.b2"],
                null,
                "1 a=a c=c b2=-",
                "1 x=a y=b z=c"
            ),
            (
                "rename-last-column",
                s =>
                {
                    s["pj"].Columns.RemoveAll(c => c.Name == "c");
                    s["pj"].Columns.Add(S.Nullable("c2", "TEXT"));
                },
                false,
                [],
                "col pj.c2 *",
                "1 a=a b=b c2=-",
                "1 x=a y=b z=-"
            ),
            (
                "reorder-columns-with-type-change",
                s =>
                {
                    MoveColumn(s["pj"], "c", 1);
                    s["pj"].Columns.First(c => c.Name == "a").DataType = "INTEGER";
                },
                true,
                ["ReorderColumns pj*"],
                "col pj.a INTEGER *",
                "1 c=c a=a b=b",
                "1 x=a y=b z=c"
            ),
        ];

        foreach (var (dependentId, name, dependentSql, positional, probe) in dependents)
        {
            foreach (
                var (
                    changeId,
                    change,
                    shifts,
                    excluded,
                    afterColumn,
                    byNameProbe,
                    listedProbe
                ) in changes
            )
            {
                var named = positional && shifts;

                yield return Row(
                        $"realdb-grid-positional-{dependentId}-{changeId}-is-{(named ? "named" : "not-named")}",
                        named
                            ? $"[Integration] SQLite 同期: {changeId} は位置で読み書きする {dependentId} の列の位置を動かすので、列の削除・追加・列順の変更を外して名指しする"
                            : $"[Integration] SQLite 同期: {changeId} は {dependentId} の読む列の位置を動かさないので、名指しせずにコミットする",
                        DialectNames.Sqlite
                    )
                    .TargetFromLive(change)
                    .Select(RealScenarios.SelectAll)
                    .OnRealDatabase(r =>
                    {
                        var stage = r.LiveSql(tableSql + dependentSql);

                        if (probe is not null)
                        {
                            stage = stage.Query("values", probe);
                        }

                        stage.Expect(e =>
                        {
                            e.Outcome.Exact("committed");
                            e.Warnings.Absent("TableChangeBreaksDependent*");

                            if (named)
                            {
                                e.Warnings.Single(
                                    $"TableChangeShiftsPositionalDependent(pj): {name}"
                                );
                                e.Excluded.Unordered(excluded);
                            }
                            else
                            {
                                e.Warnings.Absent("TableChangeShiftsPositionalDependent*");
                                e.Excluded.Empty();
                            }

                            // 外した後に流れる変更が無ければ DB は変わらない
                            if (named && afterColumn is null)
                            {
                                e.Unchanged();
                            }
                            else if (afterColumn is not null)
                            {
                                e.After.Contains(afterColumn);
                            }

                            if (probe is not null)
                            {
                                e.Probe("values")
                                    .Exact(
                                        named ? "1 x=a y=b z=c"
                                        : positional ? listedProbe
                                        : byNameProbe
                                    );
                            }
                        });
                    })
                    .Tagged(PositionalDependentTag());
            }
        }

        static void MoveColumn(Entity table, string column, int index)
        {
            var moved = table.Columns.First(c => c.Name == column);
            table.Columns.Remove(moved);
            table.Columns.Insert(index, moved);
        }
    }

    /// <summary>
    /// 表 J の隣（5PC1）：表をまたいで列の数が打ち消し合う変更（ある表の列の削除と別の表の列の追加）と、2 つの表へ同じ列を足す変更。
    /// どの表の中でも残る列の位置は動かない
    /// </summary>
    /// <remarks>
    /// <para>
    /// 列の並びを書いた <c>SELECT *</c> で 2 つの表を読むビューは、読めるまま後ろの表の列を 1 つずつずれて読むので、位置の規則が判定器の
    /// 表をまたぐ答え（<c>ViewsReadingOtherColumnsAfter</c>）で見つけ、そのビューを位置で読む 2 つの表の列の削除・追加を外して名指しする。
    /// 列の並びの無い <c>SELECT *</c> で 2 つの表を読むビューは、片方の表に同じ名前の列を足すと最初の同じ名前の出力の列が別の表の列を
    /// 読む。位置で読む表が無いので、読む表のうち変わる表を原因にして（保守側（除外））外して名指しする。
    /// </para>
    /// <para>
    /// 監査の表の対（<c>INSERT INTO log SELECT * FROM t</c> のトリガー・両方の表へ同じ列を足す）は、トリガーの書き込みが同じ列の位置に入るまま
    /// なので、名指しせずにコミットし、発火させた行が同じ名前の列に入ることを探針で見る（トリガーの表をまたぐ打ち消しは判定しない）。
    /// </para>
    /// <para>
    /// 判定器の表をまたぐ答えをいつも空にすると、ビューの 2 行が赤になる（同期の後のビューの元の列の照合と警告の期待）。列の並びを書いた
    /// ビューは 3 つ目の表 jx_c の列を名前で読み、その表への列の追加は流れる。原因をビューを位置で読む表へ絞るのをやめて読む表の全部に
    /// すると、jx_c の列の追加まで外してその行が赤になる。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> CrossTablePositionalRows()
    {
        yield return Row(
                "realdb-grid-positional-cross-table-listed-star-view-is-named",
                "[Integration] SQLite 同期: 表をまたいで列の数が打ち消し合う変更は、列の並びを書いた SELECT * のビューの列をずらすので、位置で読む 2 つの表の列の削除と追加を外して名指しし、名前で読む表の列の追加は流す",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["jx_a"].Columns.RemoveAll(c => c.Name == "y");
                s["jx_b"].Columns.Add(S.Nullable("q", "TEXT"));
                s["jx_c"].Columns.Add(S.Nullable("w", "TEXT"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"jx_a\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"x\" TEXT NULL, \"y\" TEXT NULL);"
                            + "INSERT INTO \"jx_a\" (\"id\", \"x\", \"y\") VALUES (1, 'x', 'y');"
                            + "CREATE TABLE \"jx_b\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"z\" TEXT NULL);"
                            + "INSERT INTO \"jx_b\" (\"id\", \"z\") VALUES (2, 'z');"
                            + "CREATE TABLE \"jx_c\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"k\" TEXT NULL);"
                            + "INSERT INTO \"jx_c\" (\"id\", \"k\") VALUES (3, 'k');"
                            + "CREATE VIEW \"jx_v\" (\"c1\", \"c2\", \"c3\", \"c4\", \"c5\", \"c6\") AS SELECT \"jx_a\".*, \"jx_b\".*, \"jx_c\".\"k\" FROM \"jx_a\", \"jx_b\", \"jx_c\";"
                    )
                    .Query("values", "SELECT * FROM \"jx_v\";")
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Absent("TableChangeBreaksDependent*");
                        e.Warnings.Single("TableChangeShiftsPositionalDependent(jx_a): jx_v");
                        e.Warnings.Single("TableChangeShiftsPositionalDependent(jx_b): jx_v");
                        e.Excluded.Unordered("DropColumn jx_a.y", "AddColumn jx_b.q");
                        e.After.Contains("col jx_a.y *", "col jx_c.w *");
                        e.After.Absent("col jx_b.q *");
                        e.Probe("values").Exact("1 c2=x c3=y c4=2 c5=z c6=k");
                    })
            )
            .Tagged(PositionalDependentTag());

        yield return Row(
                "realdb-grid-positional-cross-table-join-star-view-same-name-is-named",
                "[Integration] SQLite 同期: 列の並びの無い SELECT * で 2 つの表を読むビューの片方の表に同じ名前の列を足すと、最初の同じ名前の出力の列が別の表の列を読むので、変わる表の列の追加を外して名指しする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s => s["jy_a"].Columns.Add(S.Nullable("z", "TEXT")))
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"jy_a\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" TEXT NULL);"
                            + "INSERT INTO \"jy_a\" (\"id\", \"a\") VALUES (1, 'a');"
                            + "CREATE TABLE \"jy_b\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"z\" TEXT NULL);"
                            + "INSERT INTO \"jy_b\" (\"id\", \"z\") VALUES (2, 'z');"
                            + "CREATE VIEW \"jy_v\" AS SELECT * FROM \"jy_a\", \"jy_b\";"
                    )
                    .Query("values", "SELECT * FROM \"jy_v\";")
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Absent("TableChangeBreaksDependent*");
                        e.Warnings.Single("TableChangeShiftsPositionalDependent(jy_a): jy_v");
                        e.Excluded.Exact("AddColumn jy_a.z");
                        e.Unchanged();
                        e.Probe("values").Exact("1 a=a id:1=2 z=z");
                    })
            )
            .Tagged(PositionalDependentTag());

        yield return Row(
                "realdb-grid-positional-cross-table-audit-pair-trigger-is-not-named",
                "[Integration] SQLite 同期: INSERT INTO log SELECT * FROM t のトリガーの 2 つの表へ同じ列を足す変更は、書き込みが同じ名前の列に入るままなので、名指しせずにコミットする",
                DialectNames.Sqlite
            )
            .TargetFromLive(s =>
            {
                s["jz_t"].Columns.Add(S.Nullable("c", "TEXT"));
                s["jz_log"].Columns.Add(S.Nullable("c", "TEXT"));
            })
            .Select(RealScenarios.SelectAll)
            .OnRealDatabase(r =>
                r.LiveSql(
                        "CREATE TABLE \"jz_t\" (\"id\" INTEGER NOT NULL PRIMARY KEY, \"a\" TEXT NULL);"
                            + "INSERT INTO \"jz_t\" (\"id\", \"a\") VALUES (1, 'a');"
                            + "CREATE TABLE \"jz_log\" (\"id\" INTEGER NULL, \"a\" TEXT NULL);"
                            + "CREATE TABLE \"jz_src\" (\"id\" INTEGER NOT NULL PRIMARY KEY);"
                            + "CREATE TRIGGER \"jz_copy\" AFTER INSERT ON \"jz_src\" BEGIN INSERT INTO \"jz_log\" SELECT * FROM \"jz_t\" WHERE \"id\" = NEW.\"id\"; END;"
                    )
                    .Query(
                        "fire",
                        "UPDATE \"jz_t\" SET \"c\" = 'c' WHERE \"id\" = 1; INSERT INTO \"jz_src\" (\"id\") VALUES (1);"
                    )
                    .Query("log", "SELECT * FROM \"jz_log\";")
                    .Expect(e =>
                    {
                        e.Outcome.Exact("committed");
                        e.Warnings.Absent(
                            "TableChangeBreaksDependent*",
                            "TableChangeShiftsPositionalDependent*"
                        );
                        e.Excluded.Empty();
                        e.After.Contains("col jz_t.c *", "col jz_log.c *");
                        e.Probe("fire").Empty();
                        e.Probe("log").Exact("1 a=a c=c");
                    })
            )
            .Tagged(PositionalDependentTag());
    }

    private static RowTag PositionalDependentTag() => SqliteJudgementLedger("m5-pc1");

    private static RowTag TableOptionTag() => SqliteJudgementLedger("m5-xs1");

    /// <summary>SQLite の計画の段の判定の指摘を直した行の台帳の札（ほかの 4 方言は判定を持たないので外す）</summary>
    private static RowTag SqliteJudgementLedger(string itemId) =>
        RowTag
            .Ledger(itemId)
            .Except(DialectNames.SqlServer, SqliteJudgementOnly)
            .Except(DialectNames.PostgreSql, SqliteJudgementOnly)
            .Except(DialectNames.MySql, SqliteJudgementOnly)
            .Except(DialectNames.Oracle, SqliteJudgementOnly);

    private const string SqliteJudgementOnly =
        "SQLite の計画の段の判定（写しの DB のビュー・トリガー・索引の判定器と、作り直しを止める物）だけ。ほかの方言は判定を持たない";
}
