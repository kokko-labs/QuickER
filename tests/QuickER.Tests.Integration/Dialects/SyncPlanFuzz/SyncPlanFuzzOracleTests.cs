using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sync.Restore;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの表明 1b（<see cref="SyncPlanFuzzRunner.FailedSyncConstraintLosses"/>）の規則を、DB を使わずに 1 規則 1 行の
/// 表で固定する（エンジンの部品のガード）
/// </summary>
/// <remarks>
/// 規則 3（主キーの変更は旧か新の形で残る）は普段の種では出ず、規則 4（表・列の削除は実際に消えたときだけ消えてよい）は
/// 夜間の種でも出ないので、総当たりだけでは黙って退行できる。ここで同期の前の DB・目標の図・選んだ項目・計画の警告・
/// 失敗の後の DB・実行の結果を手で組み、規則ごとに「許される形」と「違反の形」を表明する。方言の能力は MySQL
/// （外部キーの名前を保つ・DDL を暗黙コミットする＝1b が意味を持つ方言）。
/// 同じく総当たりの判定の部品として、宣言した既存の行で断られる文の見分け方（表明 1）・消えた取込警告（表明 5）・静的な規則 R7・R8 が
/// 予言する外部キーの型の組（<see cref="SyncPlanFuzzDialect.RefusesForeignKeyTypes"/>）も 1 行ずつの表で固定する。
/// 計画をセクションと差分の項目の形で読む写しの補助（列の組だけを差し替えた複製＝<see cref="SyncPlanSections.WithForeignKeyColumnPairs"/>）の照合も置く。
/// </remarks>
public sealed class SyncPlanFuzzOracleTests
{
    /// <summary>1 行の期待（違反の規則の番号の並び・注）</summary>
    public sealed record Case(
        string Name,
        Shape Target,
        SchemaDiffKind[] Select,
        Shape Failed,
        int[] Rules,
        string[] Notes,
        SyncPlanWarning? Warning = null,
        string Error = "statement failed",
        Shape? Before = null,
        string[]? Noticed = null,
        bool RefusalIsForeseeable = false
    )
    {
        public override string ToString() => Name;
    }

    /// <summary>図の形（同期の前の DB は既定の形）</summary>
    public sealed record Shape(
        ForeignKeyReferentialAction CpOnDelete = ForeignKeyReferentialAction.NoAction,
        bool CpPresent = true,
        string[]? UniqueColumns = null,
        bool UniquePresent = true,
        string[]? SecondUniqueColumns = null,
        string[]? PrimaryKey = null,
        bool DPresent = true,
        bool DcPresent = true,
        CompositeForeignKey Composite = CompositeForeignKey.None
    );

    /// <summary>
    /// fk_c_p を複合外部キー（p の主キー (id, code) を c の (p_id, p_code) が参照する）にするときの列ペアの書き方
    /// </summary>
    public enum CompositeForeignKey
    {
        /// <summary>単一列（p.id ← c.p_id）</summary>
        None,

        /// <summary>id&gt;p_id, code&gt;p_code の並び</summary>
        Straight,

        /// <summary>同じ対応を逆の並びで（code&gt;p_code, id&gt;p_id）</summary>
        Reordered,

        /// <summary>対応を入れ替える（id&gt;p_code, code&gt;p_id）</summary>
        Swapped,
    }

    /// <summary>複合外部キーの形の同期の前の DB</summary>
    private static readonly Shape CompositeLive = new()
    {
        PrimaryKey = ["id", "code"],
        UniqueColumns = ["id"],
        Composite = CompositeForeignKey.Straight,
    };

    private static readonly Shape Live = new();

    /// <summary>同じ列（code）の一意制約が 2 本ある同期の前の DB</summary>
    private static readonly Shape TwinLive = new() { SecondUniqueColumns = ["code"] };

    /// <summary>双子の一意制約を、別々の列の並びへ変えた図</summary>
    private static readonly Shape TwinTarget = new()
    {
        UniqueColumns = ["id", "code"],
        SecondUniqueColumns = ["id"],
    };

    /// <summary>主キーが一意制約 uq_p（code）を置き換えると計画が名指しした警告（製品の文の形＝「名前 (列, …)」）</summary>
    private static readonly SyncPlanWarning ReplacedByPrimaryKey = new(
        SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey,
        "p",
        "uq_p (code)"
    );

    public static TheoryData<Case> Cases() =>
        new(
            // 規則 1：その制約の削除を選んだ制約は、消えていてよい
            new Case(
                "rule1-dropped-foreign-key-may-vanish",
                Live with
                {
                    CpPresent = false,
                },
                [SchemaDiffKind.DropForeignKey],
                Live with
                {
                    CpPresent = false,
                },
                [],
                []
            ),
            // 規則 2：作り直しを選んだ制約は、旧か新の形で残る
            new Case(
                "rule2-rebuilt-foreign-key-in-new-form",
                Live with
                {
                    CpOnDelete = ForeignKeyReferentialAction.Cascade,
                },
                [SchemaDiffKind.AlterForeignKey],
                Live with
                {
                    CpOnDelete = ForeignKeyReferentialAction.Cascade,
                },
                [],
                []
            ),
            new Case(
                "rule2-rebuilt-foreign-key-lost",
                Live with
                {
                    CpOnDelete = ForeignKeyReferentialAction.Cascade,
                },
                [SchemaDiffKind.AlterForeignKey],
                Live with
                {
                    CpPresent = false,
                },
                [2],
                []
            ),
            new Case(
                "rule2-rebuilt-unique-in-new-form",
                Live with
                {
                    UniqueColumns = ["id", "code"],
                },
                [SchemaDiffKind.AlterUniqueConstraint],
                Live with
                {
                    UniqueColumns = ["id", "code"],
                },
                [],
                []
            ),
            new Case(
                "rule2-rebuilt-unique-lost",
                Live with
                {
                    UniqueColumns = ["id", "code"],
                },
                [SchemaDiffKind.AlterUniqueConstraint],
                Live with
                {
                    UniquePresent = false,
                },
                [2],
                []
            ),
            // 規則 1・2（同じ列集合の一意制約の双子）：照合キーが同じ 2 本に、1 つの項目を 1 本ずつ当てる
            new Case(
                "rule2-twin-uniques-rebuilt-differently-in-new-forms",
                TwinTarget,
                [SchemaDiffKind.AlterUniqueConstraint, SchemaDiffKind.AlterUniqueConstraint],
                TwinTarget,
                [],
                [],
                Before: TwinLive
            ),
            new Case(
                "rule2-twin-uniques-only-first-rebuilt",
                TwinTarget,
                [SchemaDiffKind.AlterUniqueConstraint, SchemaDiffKind.AlterUniqueConstraint],
                TwinTarget with
                {
                    SecondUniqueColumns = ["code"],
                },
                [],
                [],
                Before: TwinLive
            ),
            new Case(
                "rule2-twin-uniques-only-second-rebuilt",
                TwinTarget,
                [SchemaDiffKind.AlterUniqueConstraint, SchemaDiffKind.AlterUniqueConstraint],
                TwinTarget with
                {
                    UniqueColumns = ["code"],
                },
                [],
                [],
                Before: TwinLive
            ),
            new Case(
                "rule2-twin-uniques-second-lost",
                TwinTarget,
                [SchemaDiffKind.AlterUniqueConstraint, SchemaDiffKind.AlterUniqueConstraint],
                TwinTarget with
                {
                    SecondUniqueColumns = null,
                },
                [2],
                [],
                Before: TwinLive
            ),
            new Case(
                "rule5-twin-uniques-unselected-one-lost",
                TwinTarget with
                {
                    SecondUniqueColumns = ["code"],
                },
                [SchemaDiffKind.AlterUniqueConstraint],
                TwinTarget with
                {
                    SecondUniqueColumns = null,
                },
                [5],
                [],
                Before: TwinLive
            ),
            new Case(
                "rule1-twin-uniques-one-dropped-other-lost",
                TwinTarget with
                {
                    UniquePresent = false,
                },
                [SchemaDiffKind.DropUniqueConstraint, SchemaDiffKind.AlterUniqueConstraint],
                TwinTarget with
                {
                    UniquePresent = false,
                    SecondUniqueColumns = null,
                },
                [2],
                [],
                Before: TwinLive
            ),
            // 規則 2（主キーが置き換える一意制約）：計画の警告が名指しした一意制約は、同じ列集合の主キーが残っていれば消えてよい
            new Case(
                "rule2-unique-replaced-by-primary-key-in-new-form",
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = ["code"],
                    UniquePresent = false,
                },
                [],
                [],
                ReplacedByPrimaryKey
            ),
            // 主キーを付ける前（旧の主キーのまま）に失敗して、一意制約だけが消えた
            new Case(
                "rule2-unique-replaced-by-primary-key-lost-before-primary-key",
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    UniquePresent = false,
                },
                [2],
                [],
                ReplacedByPrimaryKey
            ),
            // 列集合の違う主キーは、置き換えた形とみなさない
            new Case(
                "rule2-unique-replaced-by-primary-key-on-other-columns",
                Live with
                {
                    PrimaryKey = ["id", "code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = ["id", "code"],
                    UniquePresent = false,
                },
                [2],
                [],
                ReplacedByPrimaryKey
            ),
            // 警告が名指ししていない一意制約は、同じ列集合の主キーが残っていても消えてはいけない（規則 5）
            new Case(
                "rule5-unique-without-replacement-warning-lost",
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = ["code"],
                    UniquePresent = false,
                },
                [5],
                []
            ),
            // 規則 3：主キーの変更を選んだ表の主キーは、旧か新の形で残る（主キーを外す変更なら、無いのも新の形）
            new Case(
                "rule3-primary-key-in-new-form",
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [],
                []
            ),
            new Case(
                "rule3-primary-key-lost",
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = [],
                },
                [3],
                []
            ),
            new Case(
                "rule3-primary-key-removed-and-absent",
                Live with
                {
                    PrimaryKey = [],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = [],
                },
                [],
                []
            ),
            // 規則 4：表・列の削除でしか消えてよい理由の無い制約は、その表・列が実際に消えたときだけ消えてよい
            new Case(
                "rule4-table-dropped-with-its-foreign-key",
                Live with
                {
                    DPresent = false,
                },
                [SchemaDiffKind.DropTable],
                Live with
                {
                    DPresent = false,
                },
                [],
                []
            ),
            new Case(
                "rule4-table-remains-but-foreign-key-lost",
                Live with
                {
                    DPresent = false,
                },
                [SchemaDiffKind.DropTable],
                Live with
                {
                    DcPresent = false,
                },
                [4],
                []
            ),
            // 規則 5：それ以外の制約は残る
            new Case(
                "rule5-unselected-foreign-key-lost",
                Live with
                {
                    UniqueColumns = ["id", "code"],
                },
                [SchemaDiffKind.AlterUniqueConstraint],
                Live with
                {
                    UniqueColumns = ["id", "code"],
                    CpPresent = false,
                },
                [5],
                []
            ),
            // 列ペアの対応の集合で照合する：同じ対応を並びだけ変えて付け直した複合外部キーは消えていない（参照先のキーの並びを要する
            // 方言の付け直しはキーの並びになる＝製品の仕様）。対応を入れ替えた外部キーは別の外部キーで、元の外部キーは消えた（規則 5）
            new Case(
                "rule5-composite-foreign-key-reordered-pairs-remain",
                CompositeLive with
                {
                    UniqueColumns = ["code"],
                },
                [SchemaDiffKind.AlterUniqueConstraint],
                CompositeLive with
                {
                    UniqueColumns = ["code"],
                    Composite = CompositeForeignKey.Reordered,
                },
                [],
                [],
                Before: CompositeLive
            ),
            new Case(
                "rule5-composite-foreign-key-swapped-pairs-lost",
                CompositeLive with
                {
                    UniqueColumns = ["code"],
                },
                [SchemaDiffKind.AlterUniqueConstraint],
                CompositeLive with
                {
                    UniqueColumns = ["code"],
                    Composite = CompositeForeignKey.Swapped,
                },
                [5],
                [],
                Before: CompositeLive
            ),
            // 例外：同期の後に参照先のキーを失う外部キー自身の消失は受け入れる（作り直しに重なれば注として数える）
            new Case(
                "key-losing-rebuild-own-failure-is-a-note",
                Live with
                {
                    CpOnDelete = ForeignKeyReferentialAction.Cascade,
                    PrimaryKey = ["id", "code"],
                },
                [SchemaDiffKind.AlterForeignKey, SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    CpPresent = false,
                },
                [],
                [$"{SyncPlanFuzzRunner.WarnedAlterForeignKeyNote}:own-failure"],
                Error: "Missing unique key for constraint 'fk_c_p'"
            ),
            // 参照先のキーが同期の後にも在るなら、断られたのは文の並びのせいなので違反
            new Case(
                "key-keeping-rebuild-is-a-violation",
                Live with
                {
                    CpOnDelete = ForeignKeyReferentialAction.Cascade,
                },
                [SchemaDiffKind.AlterForeignKey],
                Live with
                {
                    CpPresent = false,
                },
                [2],
                [],
                Error: "Missing unique key for constraint 'fk_c_p'"
            ),
            new Case(
                "key-losing-rebuild-collateral-is-a-note",
                Live with
                {
                    CpOnDelete = ForeignKeyReferentialAction.Cascade,
                    PrimaryKey = ["id", "code"],
                },
                [SchemaDiffKind.AlterForeignKey, SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    CpPresent = false,
                },
                [],
                [$"{SyncPlanFuzzRunner.WarnedAlterForeignKeyNote}:collateral"],
                Error: "Missing unique key for constraint 'fk_other'"
            ),
            // 例外：流す前の知らせが名指しした制約の消失は受け入れる（注として数える）。名指ししていない制約の消失は違反
            new Case(
                "noticed-foreign-key-is-a-note",
                RebuiltUnique,
                [SchemaDiffKind.AlterUniqueConstraint],
                RebuiltUnique with
                {
                    CpPresent = false,
                },
                [],
                [SyncPlanFuzzRunner.NoticedConstraintNote],
                Noticed: ["FK|c|fk_c_p"]
            ),
            new Case(
                "notice-on-other-foreign-key-is-a-violation",
                RebuiltUnique,
                [SchemaDiffKind.AlterUniqueConstraint],
                RebuiltUnique with
                {
                    CpPresent = false,
                },
                [5],
                [],
                Noticed: ["FK|c|fk_other"]
            ),
            new Case(
                "noticed-primary-key-is-a-note",
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = [],
                },
                [],
                [SyncPlanFuzzRunner.NoticedConstraintNote],
                Noticed: ["PK|p"]
            ),
            new Case(
                "notice-on-other-table-primary-key-is-a-violation",
                Live with
                {
                    PrimaryKey = ["code"],
                },
                [SchemaDiffKind.AlterPrimaryKey],
                Live with
                {
                    PrimaryKey = [],
                },
                [3],
                [],
                Noticed: ["PK|c"]
            ),
            new Case(
                "noticed-unique-is-a-note",
                RebuiltUnique,
                [SchemaDiffKind.AlterUniqueConstraint],
                Live with
                {
                    UniquePresent = false,
                },
                [],
                [SyncPlanFuzzRunner.NoticedConstraintNote],
                Noticed: ["UQ|p|code"]
            ),
            new Case(
                "notice-on-other-unique-columns-is-a-violation",
                RebuiltUnique,
                [SchemaDiffKind.AlterUniqueConstraint],
                Live with
                {
                    UniquePresent = false,
                },
                [2],
                [],
                Noticed: ["UQ|p|code,id"]
            ),
            // 計画が前もって分かる断りで止まったときは、知らせていても受け入れない（その文を先頭へ移すか、制約を外さずに済ませるべき）
            new Case(
                "noticed-foreign-key-lost-by-a-foreseeable-refusal-is-a-violation",
                RebuiltUnique,
                [SchemaDiffKind.AlterUniqueConstraint],
                RebuiltUnique with
                {
                    CpPresent = false,
                },
                [5],
                [],
                Noticed: ["FK|c|fk_c_p"],
                RefusalIsForeseeable: true
            )
        );

    /// <summary>一意制約 uq_p の列を足した目標の図</summary>
    private static readonly Shape RebuiltUnique = Live with { UniqueColumns = ["id", "code"] };

    /// <summary>既存の行で断られる文の見分けの 1 行（断られた文・エラー文・宣言・期待）</summary>
    public sealed record DataFailureCase(
        string Name,
        string FailedStatement,
        string Error,
        string[] Declared,
        bool Expected,
        bool Committed = false,
        bool? Statementwise = null,
        string? Preceding = null
    )
    {
        public override string ToString() => Name;
    }

    /// <summary>宣言（「種類|表|名前」か「種類|表|名前|列」。<see cref="FuzzDataFailure"/> は内部の型なので、行は文字列で書く）</summary>
    private const string OrphanAdd = "AddForeignKey|e|fk_e_p";

    private const string PrecisionDecrease = "AlterColumn|p|id";

    private const string NullDataNotNull = "AlterColumn|c3|pid";

    private const string RowidAliasGuard = "AlterColumn|t3|k";

    private const string DuplicateUnique = "AddUniqueConstraint|t2|uq_t2|w";

    private const string DuplicatePrimaryKey = "AddPrimaryKey|t1|PK_t1|k";

    private const string NotNullColumnAdd = "AddColumn|c5|extra";

    private const string ComputedSource = "AlterComputedSource|t9|x";

    private const string ComputedSourceDrop = "DropComputedSource|t9|x";

    /// <summary>SQLite の再構築の後の外部キー違反の文言（実行の UI カルチャの resx）を表の一覧から組む行の印</summary>
    private const string SqliteViolationPrefix = "sqlite-fk-violation:";

    public static TheoryData<DataFailureCase> DataFailureCases() =>
        new(
            // 文ごとに流す方言（MySQL・Oracle）：失敗したバッチの文で見る
            new DataFailureCase(
                "declared-foreign-key-add-statement-matches",
                "ALTER TABLE `e` ADD CONSTRAINT `fk_e_p` FOREIGN KEY (`x`) REFERENCES `p` (`id`);",
                "Cannot add or update a child row",
                [OrphanAdd],
                true
            ),
            new DataFailureCase(
                "other-foreign-key-re-add-does-not-match",
                "ALTER TABLE `c` ADD CONSTRAINT `fk_c_p` FOREIGN KEY (`p_id`) REFERENCES `p` (`id`);",
                "Missing unique key for constraint 'fk_c_p'",
                [OrphanAdd],
                false
            ),
            new DataFailureCase(
                "longer-name-containing-declared-name-does-not-match",
                "ALTER TABLE `e` ADD CONSTRAINT `fk_e_p2` FOREIGN KEY (`x`) REFERENCES `p` (`id`);",
                "Cannot add or update a child row",
                [OrphanAdd],
                false
            ),
            new DataFailureCase(
                "primary-key-drop-does-not-match-declared-foreign-key",
                "ALTER TABLE `p` DROP PRIMARY KEY;",
                "Cannot drop index 'PRIMARY': needed in a foreign key constraint 'fk_e_p'",
                [OrphanAdd],
                false
            ),
            // スクリプトを 1 回で流す方言（PostgreSQL・SQL Server）：エラー文で見る
            new DataFailureCase(
                "declared-foreign-key-name-in-error-matches",
                "",
                "23503: insert or update on table \"e\" violates foreign key constraint \"fk_e_p\"",
                [OrphanAdd],
                true
            ),
            new DataFailureCase(
                "other-name-in-error-does-not-match",
                "",
                "2BP01: cannot drop constraint pk_p on table p because other objects depend on it",
                [OrphanAdd],
                false
            ),
            // SQLite：再構築の後の外部キー違反の表がすべて宣言した追加の子の表
            new DataFailureCase(
                "sqlite-violation-only-in-declared-child-matches",
                "",
                SqliteViolationPrefix + "e",
                [OrphanAdd],
                true
            ),
            new DataFailureCase(
                "sqlite-violation-also-in-other-table-does-not-match",
                "",
                SqliteViolationPrefix + "e, c",
                [OrphanAdd],
                false
            ),
            // 列の変更は文の中でだけ見分ける（Oracle の ORA-01440 は列を名指ししない）
            new DataFailureCase(
                "declared-column-change-statement-matches",
                "ALTER TABLE \"P\" MODIFY (\"ID\" NUMBER(10))",
                "ORA-01440: column to be modified must be empty to decrease precision or scale",
                [PrecisionDecrease],
                true
            ),
            new DataFailureCase(
                "other-column-change-does-not-match",
                "ALTER TABLE \"P\" MODIFY (\"CODE\" NVARCHAR2(10))",
                "ORA-01439: column to be modified must be empty to change datatype",
                [PrecisionDecrease],
                false
            ),
            new DataFailureCase(
                "foreign-key-statement-naming-the-column-does-not-match",
                "ALTER TABLE \"P\" ADD CONSTRAINT \"FK_P_Q\" FOREIGN KEY (\"ID\") REFERENCES \"Q\" (\"ID\")",
                "ORA-02298: cannot validate (APP.FK_P_Q) - parent keys not found",
                [PrecisionDecrease],
                false
            ),
            new DataFailureCase(
                "column-change-without-statement-does-not-match",
                "",
                "ORA-01440: column to be modified must be empty to decrease precision or scale",
                [PrecisionDecrease],
                false
            ),
            // 行の水準（文ごとに流す方言）：一意制約・主キー・列の追加・計算列の参照する列の変更の文の形と名前
            new DataFailureCase(
                "mysql-dynamic-not-null-change-matches-by-set-statement",
                "EXECUTE stmt;",
                "Invalid use of NULL value",
                [NullDataNotNull],
                true,
                Preceding: "SET @sql = IF(@def IS NOT NULL, CONCAT('ALTER TABLE `c3` MODIFY COLUMN `pid` ', @def), 'x');"
            ),
            new DataFailureCase(
                "mysql-dynamic-change-of-other-column-does-not-match",
                "EXECUTE stmt;",
                "Invalid use of NULL value",
                [NullDataNotNull],
                false,
                Preceding: "SET @sql = IF(@def IS NOT NULL, CONCAT('ALTER TABLE `c3` MODIFY COLUMN `note` ', @def), 'x');"
            ),
            new DataFailureCase(
                "unique-add-statement-matches",
                "ALTER TABLE `t2` ADD CONSTRAINT `uq_t2` UNIQUE (`w`);",
                "Duplicate entry '7' for key 't2.uq_t2'",
                [DuplicateUnique],
                true
            ),
            new DataFailureCase(
                "unique-drop-statement-does-not-match",
                "ALTER TABLE `t2` DROP INDEX `uq_t2`;",
                "Cannot drop index 'uq_t2': needed in a foreign key constraint",
                [DuplicateUnique],
                false
            ),
            new DataFailureCase(
                "mysql-primary-key-add-statement-matches",
                "ALTER TABLE `t1` ADD PRIMARY KEY (`k`);",
                "Duplicate entry '5' for key 't1.PRIMARY'",
                [DuplicatePrimaryKey],
                true
            ),
            new DataFailureCase(
                "oracle-primary-key-add-statement-matches",
                "ALTER TABLE \"t1\" ADD CONSTRAINT \"PK_t1\" PRIMARY KEY (\"k\")",
                "ORA-02437: cannot validate (APP.PK_t1) - primary key violated",
                [DuplicatePrimaryKey],
                true
            ),
            new DataFailureCase(
                "primary-key-add-on-other-table-does-not-match",
                "ALTER TABLE `t9` ADD PRIMARY KEY (`k`);",
                "Duplicate entry '5' for key 't9.PRIMARY'",
                [DuplicatePrimaryKey],
                false
            ),
            new DataFailureCase(
                "oracle-not-null-column-add-statement-matches",
                "ALTER TABLE \"c5\" ADD (\"extra\" NUMBER(10) NOT NULL)",
                "ORA-01758: table must be empty to add mandatory (NOT NULL) column",
                [NotNullColumnAdd],
                true
            ),
            new DataFailureCase(
                "foreign-key-add-on-the-table-does-not-match-column-add",
                "ALTER TABLE \"c5\" ADD CONSTRAINT \"fk_c5\" FOREIGN KEY (\"extra\") REFERENCES \"p5\" (\"id\")",
                "ORA-02298: cannot validate (APP.fk_c5) - parent keys not found",
                [NotNullColumnAdd],
                false
            ),
            new DataFailureCase(
                "oracle-computed-source-change-statement-matches",
                "ALTER TABLE \"t9\" MODIFY (\"x\" NUMBER(19))",
                "ORA-54031: column to be dropped or modified is used in a virtual column expression",
                [ComputedSource],
                true
            ),
            // 計算列の式が読む列の削除（文ごとに流す方言は DROP COLUMN の文と名前）
            new DataFailureCase(
                "mysql-computed-source-drop-statement-matches",
                "ALTER TABLE `t9` DROP COLUMN `x`;",
                "Column 'x' has a generated column dependency.",
                [ComputedSourceDrop],
                true
            ),
            new DataFailureCase(
                "oracle-computed-source-drop-statement-matches",
                "ALTER TABLE \"t9\" DROP COLUMN \"x\";",
                "ORA-54031: column to be dropped or modified is used in a virtual column expression",
                [ComputedSourceDrop],
                true
            ),
            new DataFailureCase(
                "computed-source-drop-of-other-column-does-not-match",
                "ALTER TABLE `t9` DROP COLUMN `y`;",
                "Column 'y' has a generated column dependency.",
                [ComputedSourceDrop],
                false
            ),
            new DataFailureCase(
                "computed-source-change-statement-does-not-match-declared-drop",
                "ALTER TABLE \"t9\" MODIFY (\"x\" NUMBER(19))",
                "ORA-54031: column to be dropped or modified is used in a virtual column expression",
                [ComputedSourceDrop],
                false
            ),
            new DataFailureCase(
                "constraint-drop-naming-the-column-does-not-match-declared-drop",
                "ALTER TABLE \"t9\" DROP CONSTRAINT \"x\";",
                "ORA-02443: Cannot drop constraint - nonexistent constraint",
                [ComputedSourceDrop],
                false
            ),
            // 行の水準（エラー文で見る方言）：理由の語と名前・SQLite の再構築の表の列
            new DataFailureCase(
                "postgresql-unique-duplicate-error-matches",
                "",
                "23505: could not create unique index \"uq_t2\"",
                [DuplicateUnique],
                true
            ),
            new DataFailureCase(
                "sqlserver-primary-key-duplicate-error-matches",
                "",
                "The CREATE UNIQUE INDEX statement terminated because a duplicate key was found for the object name 'dbo.t1' and the index name 'PK_t1'. The duplicate key value is (5).",
                [DuplicatePrimaryKey],
                true
            ),
            new DataFailureCase(
                "sqlite-rebuild-unique-error-matches-by-rebuilt-column",
                "CREATE TABLE \"quicker_sync_rebuild_t2\" (\"w\" INTEGER, CONSTRAINT \"uq_t2\" UNIQUE (\"w\"));",
                "SQLite Error 19: 'UNIQUE constraint failed: quicker_sync_rebuild_t2.w'.",
                [DuplicateUnique],
                true,
                Statementwise: false
            ),
            new DataFailureCase(
                "sqlite-rebuild-unique-error-on-other-column-does-not-match",
                "CREATE TABLE \"quicker_sync_rebuild_t2\" (\"w\" INTEGER, CONSTRAINT \"uq_t2\" UNIQUE (\"w\"));",
                "SQLite Error 19: 'UNIQUE constraint failed: quicker_sync_rebuild_t2.u'.",
                [DuplicateUnique],
                false,
                Statementwise: false
            ),
            new DataFailureCase(
                "postgresql-not-null-error-matches",
                "",
                "23502: column \"pid\" of relation \"c3\" contains null values",
                [NullDataNotNull],
                true
            ),
            new DataFailureCase(
                "sqlserver-truncation-error-matches",
                "",
                "String or binary data would be truncated in table 'master.dbo.c3', column 'pid'. Truncated value: ''.",
                [NullDataNotNull],
                true
            ),
            new DataFailureCase(
                "sqlserver-not-null-column-add-error-matches",
                "",
                "ALTER TABLE only allows columns to be added that can contain nulls, or have a DEFAULT definition specified. Column 'extra' cannot be added to non-empty table 'c5' because it does not satisfy these conditions.",
                [NotNullColumnAdd],
                true
            ),
            new DataFailureCase(
                "sqlite-rebuild-not-null-column-add-error-matches",
                "CREATE TABLE \"quicker_sync_rebuild_c5\" (\"extra\" INTEGER NOT NULL);",
                "SQLite Error 19: 'NOT NULL constraint failed: quicker_sync_rebuild_c5.extra'.",
                [NotNullColumnAdd],
                true,
                Statementwise: false
            ),
            // SQLite の rowid の別名へ写す列の NULL のガード：ガードの列（quicker_rowid_null_guard.{表}.{列}）の全体で見る
            new DataFailureCase(
                "sqlite-rowid-alias-guard-error-matches-by-guard-column",
                "",
                "SQLite Error 19: 'NOT NULL constraint failed: quicker_rowid_null_guard.t3.k'.",
                [RowidAliasGuard],
                true,
                Statementwise: false
            ),
            new DataFailureCase(
                "sqlite-rowid-alias-guard-error-with-dotted-names-matches",
                "",
                "SQLite Error 19: 'NOT NULL constraint failed: quicker_rowid_null_guard.a.b.c.d'.",
                ["AlterColumn|a.b|c.d"],
                true,
                Statementwise: false
            ),
            new DataFailureCase(
                "sqlite-rowid-alias-guard-error-on-dotted-longer-column-does-not-match",
                "",
                "SQLite Error 19: 'NOT NULL constraint failed: quicker_rowid_null_guard.t3.k.x'.",
                [RowidAliasGuard],
                false,
                Statementwise: false
            ),
            new DataFailureCase(
                "sqlite-rowid-alias-guard-error-on-other-column-does-not-match",
                "",
                "SQLite Error 19: 'NOT NULL constraint failed: quicker_rowid_null_guard.t3.kk'.",
                [RowidAliasGuard],
                false,
                Statementwise: false
            ),
            new DataFailureCase(
                "sqlite-rowid-alias-guard-name-with-other-reason-does-not-match",
                "",
                "SQLite Error 19: 'UNIQUE constraint failed: quicker_rowid_null_guard.t3.k'.",
                [RowidAliasGuard],
                false,
                Statementwise: false
            ),
            new DataFailureCase(
                "postgresql-length-error-without-names-matches-by-reason",
                "",
                "22001: value too long for type character varying(5)",
                [NullDataNotNull],
                true
            ),
            new DataFailureCase(
                "sqlite-not-null-column-add-error-without-names-matches-by-reason",
                "ALTER TABLE \"c5\" ADD COLUMN \"extra\" INTEGER NOT NULL;",
                "SQLite Error 1: 'Cannot add a NOT NULL column with default value NULL'.",
                [NotNullColumnAdd],
                true,
                Statementwise: false
            ),
            new DataFailureCase(
                "length-reason-does-not-match-declared-column-add",
                "",
                "22001: value too long for type character varying(5)",
                [NotNullColumnAdd],
                false
            ),
            new DataFailureCase(
                "postgresql-computed-source-error-matches-by-reason",
                "",
                "0A000: cannot alter type of a column used by a generated column",
                [ComputedSource],
                true
            ),
            new DataFailureCase(
                "sqlserver-computed-source-error-matches",
                "",
                "The column 'calc' is dependent on column 'x'.",
                [ComputedSource],
                true
            ),
            new DataFailureCase(
                "sqlserver-computed-source-drop-error-matches",
                "",
                "The column 'calc' is dependent on column 'x'. ALTER TABLE DROP COLUMN x failed because one or more objects access this column.",
                [ComputedSourceDrop],
                true
            ),
            new DataFailureCase(
                "sqlserver-computed-source-alter-error-does-not-match-declared-drop",
                "",
                "The column 'calc' is dependent on column 'x'. ALTER TABLE ALTER COLUMN x failed because one or more objects access this column.",
                [ComputedSourceDrop],
                false
            ),
            new DataFailureCase(
                "postgresql-computed-source-drop-error-matches",
                "",
                "2BP01: cannot drop column x of table t9 because other objects depend on it",
                [ComputedSourceDrop],
                true
            ),
            new DataFailureCase(
                "postgresql-drop-of-other-column-does-not-match-declared-drop",
                "",
                "2BP01: cannot drop column y of table t9 because other objects depend on it",
                [ComputedSourceDrop],
                false
            ),
            // 名前だけが偶然一致する別の理由の失敗は一致させない（理由の語で分ける）
            new DataFailureCase(
                "error-naming-declared-column-for-duplicates-does-not-match-not-null-change",
                "",
                "The CREATE UNIQUE INDEX statement terminated because a duplicate key was found for the object name 'dbo.c3' and the index name 'UQ_c3_pid'. The duplicate key value is (1).",
                [NullDataNotNull],
                false
            ),
            new DataFailureCase(
                "error-naming-declared-unique-for-dependency-does-not-match",
                "",
                "2BP01: cannot drop constraint uq_t2 on table t2 because other objects depend on it",
                [DuplicateUnique],
                false
            ),
            new DataFailureCase(
                "nothing-declared-does-not-match",
                "ALTER TABLE `e` ADD CONSTRAINT `fk_e_p` FOREIGN KEY (`x`) REFERENCES `p` (`id`);",
                "Cannot add or update a child row",
                [],
                false
            ),
            new DataFailureCase(
                "committed-does-not-match",
                "ALTER TABLE `e` ADD CONSTRAINT `fk_e_p` FOREIGN KEY (`x`) REFERENCES `p` (`id`);",
                "",
                [OrphanAdd],
                false,
                Committed: true
            )
        );

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 1: 宣言した既存の行で断られる文そのものの失敗だけを見分ける"
    )]
    [MemberData(nameof(DataFailureCases))]
    public void IsDeclaredDataFailure_MatchesOnlyTheDeclaredStatement(DataFailureCase c)
    {
        // SQLite の外部キー違反の文言は実行の UI カルチャの resx（行は表の一覧の前の印で書く）
        var error = c.Error.StartsWith(SqliteViolationPrefix, StringComparison.Ordinal)
            ? string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                QuickER.Provider.Resources.Strings.Sync_Error_SqliteForeignKeyViolation,
                c.Error[SqliteViolationPrefix.Length..]
            )
            : c.Error;
        var result = new SchemaSyncResult
        {
            Committed = c.Committed,
            Error = c.Committed ? null : error,
        };
        result.Batches.Add(
            new SchemaSyncBatchResult(0, c.Preceding ?? "ALTER TABLE `x` ADD `y` int;", true, null)
        );

        if (!c.Committed)
        {
            result.Batches.Add(new SchemaSyncBatchResult(1, c.FailedStatement, false, error));
        }

        var declared = c
            .Declared.Select(d => d.Split('|'))
            .Select(p => new FuzzDataFailure(
                Enum.Parse<FuzzDataFailureKind>(p[0]),
                p[1],
                p[2],
                p.Length > 3 ? p[3] : null
            ))
            .ToList();
        SyncPlanFuzzRunner
            .IsDeclaredDataFailure(
                result,
                declared,
                c.Statementwise ?? c.FailedStatement.Length > 0
            )
            .Should()
            .Be(c.Expected, c.Name);
    }

    /// <summary>断られた文の理由の出どころの行</summary>
    /// <param name="Name">行の名前</param>
    /// <param name="Dialect">方言</param>
    /// <param name="Statement">断られた文</param>
    /// <param name="Error">DB のエラー</param>
    /// <param name="Expected">理由の出どころ（理由が無ければ <c>null</c>）</param>
    /// <param name="Notices">流す前の知らせが名指しした制約の数</param>
    /// <param name="Warning">計画の警告（種類と Detail）</param>
    /// <param name="Refused">計画の名指し（理由・表・相手の表・作る制約の名前。名前を省くと <c>fk_c</c>・変更の種類）</param>
    /// <param name="Declared">ケースが宣言した文（<see cref="DataFailureCase"/> と同じ書き方）</param>
    /// <param name="Preceding">断られた文の前に流れた文</param>
    /// <param name="ForeignKeyParent">同期の前の DB で、表 c の外部キー fk_c が参照する親の表</param>
    public sealed record RefusalSourceCase(
        string Name,
        string Dialect,
        string Statement,
        string Error,
        string? Expected,
        int Notices = 1,
        string? Warning = null,
        string? Refused = null,
        string? Declared = null,
        string? Preceding = null,
        string ForeignKeyParent = "p",
        bool? KeyFact = null
    )
    {
        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>断られた文の理由の出どころの行の一覧</summary>
    public static TheoryData<RefusalSourceCase> RefusalSourceCases()
    {
        const string dropPrimaryKey = "ALTER TABLE `p` DROP PRIMARY KEY;";
        const string neededIndex =
            "Cannot drop index 'PRIMARY': needed in a foreign key constraint";
        const string addForeignKey =
            "ALTER TABLE `c` ADD CONSTRAINT `fk_c` FOREIGN KEY (`x`) REFERENCES `p` (`id`);";
        const string addUnique = "ALTER TABLE `c` ADD CONSTRAINT `uq_c` UNIQUE (`x`);";
        const string duplicate = "Duplicate entry '1' for key 'c.uq_c'";

        return new(
            // 行の値と長さの上限：前もって言わないが、外す制約を知らせていることを求める
            new RefusalSourceCase(
                "row-refusal-with-notice",
                DialectNames.MySql,
                addUnique,
                duplicate,
                "RowOrLimit"
            ),
            new(
                "row-refusal-without-notice-is-unexplained",
                DialectNames.MySql,
                addUnique,
                duplicate,
                null,
                Notices: 0
            ),
            new(
                "row-refusal-of-another-statement-kind-is-unexplained",
                DialectNames.MySql,
                "ALTER TABLE `c` DROP COLUMN `x`;",
                duplicate,
                null
            ),
            new(
                "row-refusal-in-dynamic-sql-reads-the-built-statement",
                DialectNames.MySql,
                "EXECUTE stmt;",
                "Incorrect date value: '0000-00-00' for column 'x' at row 1",
                "RowOrLimit",
                Preceding: "SET @sql = CONCAT('ALTER TABLE `c` MODIFY COLUMN `x` varchar(5)');"
            ),
            new(
                "oracle-row-refusal-with-notice",
                DialectNames.Oracle,
                "ALTER TABLE \"C\" ADD CONSTRAINT \"UQ_C\" UNIQUE (\"X\")",
                "ORA-02299: cannot validate",
                "RowOrLimit"
            ),
            new(
                "error-of-another-dialect-is-unexplained",
                DialectNames.Oracle,
                addUnique,
                duplicate,
                null
            ),
            new(
                "unlisted-error-is-unexplained",
                DialectNames.MySql,
                addUnique,
                "You have an error in your SQL syntax",
                null
            ),
            // 計画の並びを誤って断られた文：外す制約を知らせていても、理由にならない
            new(
                "misordered-key-drop-with-notice-is-unexplained",
                DialectNames.MySql,
                dropPrimaryKey,
                neededIndex,
                null,
                Notices: 3
            ),
            new(
                "oracle-misordered-key-drop-with-notice-is-unexplained",
                DialectNames.Oracle,
                "ALTER TABLE \"P\" DROP CONSTRAINT \"PK_P\"",
                "ORA-02273: this unique/primary key is referenced",
                null,
                Notices: 3
            ),
            new(
                "misordered-foreign-key-add-with-notice-is-unexplained",
                DialectNames.MySql,
                addForeignKey,
                "Failed to add the foreign key constraint. Missing unique key for constraint 'fk_c'",
                null,
                Notices: 3
            ),
            new(
                "duplicate-name-with-notice-is-unexplained",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                null,
                Notices: 3
            ),
            // 計画の警告：種類が合い、外部キーの追加では名前まで合うものだけ
            new(
                "key-drop-with-its-key-fact",
                DialectNames.MySql,
                dropPrimaryKey,
                neededIndex,
                "KeyFact",
                KeyFact: true
            ),
            new(
                "key-drop-with-unrelated-warning-is-unexplained",
                DialectNames.MySql,
                dropPrimaryKey,
                neededIndex,
                null,
                Warning: "DefaultOnColumnTypeKindChange|x"
            ),
            new(
                "foreign-key-add-with-its-key-fact",
                DialectNames.MySql,
                addForeignKey,
                "Failed to add the foreign key constraint. Missing unique key for constraint 'fk_c'",
                "KeyFact",
                KeyFact: true
            ),
            new(
                "foreign-key-add-refuted-by-the-key-fact-is-unexplained",
                DialectNames.MySql,
                addForeignKey,
                "Failed to add the foreign key constraint. Missing unique key for constraint 'fk_c'",
                null,
                KeyFact: false
            ),
            // 計画の名指し：理由の種類が合い、付ける文ではその表か相手の表のものだけ
            new(
                "duplicate-name-named-for-this-table",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                "Named",
                Refused: "NameHeld|c|"
            ),
            new(
                "duplicate-name-named-for-the-holder-table",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                "Named",
                Refused: "NameHeld|t|c"
            ),
            new(
                "duplicate-name-named-for-another-table-is-unexplained",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                null,
                Refused: "NameHeld|t|"
            ),
            new(
                "named-for-another-reason-is-unexplained",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                null,
                Refused: "SameForeignKeyExists|c|"
            ),
            // 残した古い側との重なり：型と NULL の理由で名指しした作り直しは、名前が同じ文だけ
            new(
                "duplicate-name-of-the-kept-side-named-for-its-types",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                "Named",
                Refused: "TypesRefused|c|"
            ),
            new(
                "duplicate-name-named-for-another-key-of-the-table-is-unexplained",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                null,
                Refused: "TypesRefused|c||fk_c2"
            ),
            new(
                "duplicate-name-named-for-a-prefix-of-the-name-is-unexplained",
                DialectNames.MySql,
                addForeignKey,
                "Duplicate foreign key constraint name 'fk_c'",
                null,
                Refused: "NameHeld|c||fk_"
            ),
            new(
                "oracle-same-definition-of-the-kept-side-named-for-its-types",
                DialectNames.Oracle,
                "ALTER TABLE \"C\" ADD CONSTRAINT \"FK_C\" FOREIGN KEY (\"X\") REFERENCES \"P\" (\"ID\")",
                "ORA-02275: such a referential constraint already exists in the table",
                "Named",
                Refused: "TypesRefused|C|"
            ),
            // MySQL の主キーを付ける文は、名前を書かない
            new(
                "unnamed-primary-key-named-for-this-table",
                DialectNames.MySql,
                "ALTER TABLE `c` ADD PRIMARY KEY (`x`);",
                "Multiple primary key defined",
                "Named",
                Refused: "ComputedColumnInPrimaryKey|c||PK_c|AlterPrimaryKey"
            ),
            new(
                "unnamed-primary-key-named-for-another-kind-of-change-is-unexplained",
                DialectNames.MySql,
                "ALTER TABLE `c` ADD PRIMARY KEY (`x`);",
                "Multiple primary key defined",
                null,
                Refused: "ComputedColumnInPrimaryKey|c||PK_c|AddUniqueConstraint"
            ),
            new(
                "unnamed-primary-key-named-for-another-table-is-unexplained",
                DialectNames.MySql,
                "ALTER TABLE `d` ADD PRIMARY KEY (`x`);",
                "Multiple primary key defined",
                null,
                Refused: "ComputedColumnInPrimaryKey|c||PK_c|AlterPrimaryKey"
            ),
            // 残した古い側と名前が重なる
            new(
                "duplicate-foreign-key-name-of-the-kept-old-side",
                DialectNames.MySql,
                "ALTER TABLE `c` ADD CONSTRAINT `fk_c` FOREIGN KEY (`x`) REFERENCES `p` (`id`);",
                "Duplicate foreign key constraint name 'fk_c'",
                "Named",
                Refused: "ReplacedConstraintKept|c||fk_c"
            ),
            new(
                "column-change-of-another-table-with-set-null-warning-is-unexplained",
                DialectNames.MySql,
                "ALTER TABLE `d` MODIFY COLUMN `x` int NOT NULL;",
                "Column 'x' cannot be NOT NULL: needed in a foreign key constraint 'fk_d' SET NULL",
                null,
                Warning: "SetNullOnNotNullColumn|fk_c (x)"
            ),
            new(
                "column-change-refused-by-its-set-null-foreign-key",
                DialectNames.MySql,
                "ALTER TABLE `c` MODIFY COLUMN `x` int NOT NULL;",
                "Column 'x' cannot be NOT NULL: needed in a foreign key constraint 'fk_c' SET NULL",
                "Named",
                Warning: "SetNullOnNotNullColumn|fk_c (x)"
            ),
            // 残した SET NULL の外部キーが断らせる親のキーの解除：警告が名指しした外部キーの親を外す文だけ
            new(
                "key-drop-needed-by-the-kept-set-null-foreign-key",
                DialectNames.MySql,
                dropPrimaryKey,
                neededIndex,
                "Named",
                Warning: "SetNullOnNotNullColumn|fk_c (x)"
            ),
            new(
                "key-drop-of-another-table-with-set-null-warning-is-unexplained",
                DialectNames.MySql,
                dropPrimaryKey,
                neededIndex,
                null,
                Warning: "SetNullOnNotNullColumn|fk_c (x)",
                ForeignKeyParent: "q"
            ),
            // 主キーの解除は表の行を写し直すので、使えない日付で断られる。外部キーと索引を外す文は写し直さない
            new(
                "primary-key-drop-copies-unusable-dates",
                DialectNames.MySql,
                dropPrimaryKey,
                "Incorrect date value: '0000-00-00' for column 'd' at row 1",
                "RowOrLimit"
            ),
            new(
                "foreign-key-drop-with-a-date-error-is-unexplained",
                DialectNames.MySql,
                "ALTER TABLE `c` DROP FOREIGN KEY `fk_c`;",
                "Incorrect date value: '0000-00-00' for column 'd' at row 1",
                null
            ),
            // まとめて巻き戻る方言：エラーが名指しする制約か表のものだけ
            new(
                "rolled-back-duplicate-name-named-for-this-constraint",
                DialectNames.PostgreSql,
                "",
                "42710: constraint \"fk_c\" for relation \"c\" already exists",
                "Named",
                Refused: "NameHeld|c|"
            ),
            new(
                "rolled-back-duplicate-name-named-for-another-constraint-is-unexplained",
                DialectNames.PostgreSql,
                "",
                "42710: constraint \"fk_x\" for relation \"c\" already exists",
                null,
                Refused: "NameHeld|c|"
            ),
            new(
                "rolled-back-nullable-column-in-primary-key-named-for-the-table",
                DialectNames.SqlServer,
                "",
                "Cannot define PRIMARY KEY constraint on nullable column in table 'c'.",
                "Named",
                Refused: "ComputedColumnInPrimaryKey|c||PK_c|AlterPrimaryKey"
            ),
            new(
                "rolled-back-key-drop-kept-by-the-warned-foreign-key",
                DialectNames.PostgreSql,
                "",
                "2BP01: cannot drop constraint PK_p on table p because other objects depend on it",
                "Named",
                Warning: "ForeignKeyColumnTypeMismatch|fk_c"
            ),
            new(
                "rolled-back-key-drop-kept-by-the-warned-set-null-foreign-key",
                DialectNames.SqlServer,
                "",
                "The constraint 'PK_p' is being referenced by table 'c', foreign key constraint 'fk_c'.",
                "Named",
                Warning: "SetNullOnNotNullColumn|fk_c (x)"
            ),
            new(
                "rolled-back-key-drop-kept-by-another-foreign-key-is-unexplained",
                DialectNames.SqlServer,
                "",
                "The constraint 'PK_q' is being referenced by table 'c', foreign key constraint 'fk_d'.",
                null,
                Warning: "SetNullOnNotNullColumn|fk_c (x)"
            ),
            new(
                "rolled-back-key-drop-of-another-table-is-unexplained",
                DialectNames.PostgreSql,
                "",
                "2BP01: cannot drop constraint PK_q on table q because other objects depend on it",
                null,
                Warning: "ForeignKeyColumnTypeMismatch|fk_c"
            ),
            new(
                "rolled-back-unlisted-error-with-a-warning-is-unexplained",
                DialectNames.SqlServer,
                "",
                "Incorrect syntax near 'fk_c'.",
                null,
                Warning: "ForeignKeyColumnTypeMismatch|fk_c"
            ),
            // ケースの宣言は、知らせに依らない
            new(
                "declared-statement-without-notice",
                DialectNames.MySql,
                addForeignKey,
                "Cannot add or update a child row",
                "Declared",
                Notices: 0,
                Declared: OrphanAdd
                    .Replace("|e|", "|c|", StringComparison.Ordinal)
                    .Replace("fk_e_p", "fk_c", StringComparison.Ordinal)
            )
        );
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 1: 断られた文の理由を文とエラーから決め、流す前の知らせだけでは理由にしない"
    )]
    [MemberData(nameof(RefusalSourceCases))]
    public void SourceOf_ExplainsOnlyTheRefusedStatement(RefusalSourceCase c)
    {
        var result = new SchemaSyncResult { Committed = false, Error = c.Error };
        result.Batches.Add(
            new SchemaSyncBatchResult(0, c.Preceding ?? "ALTER TABLE `x` ADD `y` int;", true, null)
        );
        result.Batches.Add(new SchemaSyncBatchResult(1, c.Statement, false, c.Error));

        var warning = c.Warning?.Split('|');
        var refused = c.Refused?.Split('|');
        var declared = c.Declared?.Split('|');
        var plan = new SyncPlan
        {
            Warnings = warning is null
                ? []
                :
                [
                    new SyncPlanWarning(
                        Enum.Parse<SyncPlanWarningKind>(warning[0]),
                        "c",
                        warning[1]
                    ),
                ],
            Steps = [],
            RefusedChanges = refused is null
                ? []
                :
                [
                    new RefusedChange
                    {
                        Reason = Enum.Parse<RefusedChangeReason>(refused[0]),
                        Item = new SchemaDiffItem
                        {
                            TableName = refused[1],
                            Kind =
                                refused.Length > 4
                                    ? Enum.Parse<SchemaDiffKind>(refused[4])
                                    : SchemaDiffKind.AddForeignKey,
                        },
                        HolderTable = refused[2],
                        ConstraintName = refused.Length > 3 ? refused[3] : "fk_c",
                    },
                ],
        };

        // 答えを変数に受けてから確かめる（?. に続けて書くと、答えが null のとき表明が走らない）
        var source = SyncRefusalReasons
            .SourceOf(
                c.Dialect,
                plan,
                result,
                c.Notices,
                declared is null
                    ? []
                    :
                    [
                        new FuzzDataFailure(
                            Enum.Parse<FuzzDataFailureKind>(declared[0]),
                            declared[1],
                            declared[2],
                            declared.Length > 3 ? declared[3] : null
                        ),
                    ],
                Before(c.ForeignKeyParent),
                c.KeyFact is { } explained ? new SyncKeyVerdict(explained, "fk_c") : null
            )
            ?.ToString();
        source.Should().Be(c.Expected, c.Name);

        static SchemaImportResult Before(string parentTable)
        {
            var parent = Table(parentTable, ["id"], ["id"]);
            var child = Table("c", ["id", "x"], ["id"]);

            return new SchemaImportResult
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                Entities = [parent, child],
                Relationships =
                [
                    Reference(
                        "fk_c",
                        parent,
                        "id",
                        child,
                        "x",
                        ForeignKeyReferentialAction.SetNull
                    ),
                ],
            };
        }
    }

    /// <remarks>
    /// 作り直しの新しい側が必ず断られるので、計画は同じ名前の古い側を残す。どの理由で名指ししても、新しい側は名前の重なりで断られるので、変更だけを
    /// 比べると理由の誤りが見えない。
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] 静的な規則 W9: 名指しの理由が、規則がその文を断る理由の中に無ければ違反にする（残した古い側と名前が重なっていても）"
    )]
    [InlineData("the-planned-reason", null, false)]
    [InlineData("types-that-the-database-accepts", RefusedChangeReason.TypesRefused, true)]
    [InlineData("a-definition-nobody-has", RefusedChangeReason.SameForeignKeyExists, true)]
    [InlineData("the-kept-old-side", RefusedChangeReason.ReplacedConstraintKept, false)]
    public void RefusedChangeReasons_AreCheckedByTheStaticRule(
        string name,
        RefusedChangeReason? claimed,
        bool violates
    )
    {
        var capabilities = new MySqlProvider().GetSyncCapabilities(null);
        var before = Build(Live);
        var target = Build(Live with { CpOnDelete = ForeignKeyReferentialAction.SetNull });
        var selected = new SchemaDiffService()
            .Compute(
                before.Entities,
                before.Relationships,
                target.Entities,
                target.Relationships,
                capabilities,
                before.AutoIncrementColumns
            )
            .Items.Where(i => i.Kind == SchemaDiffKind.AlterForeignKey)
            .ToList();

        foreach (var item in selected)
        {
            item.IsSelected = true;
        }

        var planned = new SyncPlanner().BuildPlan(
            selected,
            capabilities,
            SyncPlanContext.FromImport(before)
        );
        planned
            .RefusedChanges.Select(r => r.Reason)
            .Should()
            .Equal(RefusedChangeReason.ChildColumnNotNullable);

        var plan = new SyncPlan
        {
            Steps = planned.Steps,
            MovedFirstCount = planned.MovedFirstCount,
            Warnings = planned.Warnings,
            RefusedChanges =
            [
                .. planned.RefusedChanges.Select(r => r with { Reason = claimed ?? r.Reason }),
            ],
            ExcludedItems = planned.ExcludedItems,
        };
        var violations = SyncPlanStaticRules
            .Evaluate(
                DialectNames.MySql,
                null,
                before.Entities,
                before.Relationships,
                selected,
                plan,
                capabilities,
                notices: SyncDetachNoticeText.Of(plan, before, capabilities)
            )
            .Violations.Where(v =>
                v.StartsWith(SyncPlanStaticRules.W9Prefix, StringComparison.Ordinal)
            )
            .ToList();

        violations.Should().HaveCount(violates ? 1 : 0, name);
        violations
            .Should()
            .OnlyContain(v => v.Contains("for another reason", StringComparison.Ordinal));
    }

    [Fact(
        DisplayName = "[Integration] 同期計画の総当たりの表明 1: 行と上限で断られるエラーと、計画の名指しを求めるエラーは重ならない"
    )]
    public void RefusalTables_DoNotOverlap()
    {
        // 名指しを求めるエラーが行の表にも在ると、流す前の知らせだけで受け入れてしまう
        var rowOrLimit = SyncRefusalReasons
            .RowAndLimitRefusals.Select(r => (r.Dialect, r.Error))
            .ToList();
        var named = SyncRefusalReasons.NamedRefusals.Select(r => (r.Dialect, r.Error)).ToList();

        rowOrLimit.Concat(named).Should().OnlyHaveUniqueItems();
        SyncRefusalReasons
            .RowAndLimitRefusals.Should()
            .OnlyContain(r => r.Statements.Length > 0)
            .And.NotContain(r => r.Statements.Contains(RefusedStatementKind.DropConstraint));
        SyncRefusalReasons
            .NamedRefusals.Should()
            .OnlyContain(r => r.Reasons.Length + r.Warnings.Length > 0);
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 1c: Oracle が受けるか測っていない型の組になる前寄せだけを、列が変わってもよい側に数える"
    )]
    [InlineData("unmeasured-pair-is-not-judged", "NUMBER(10)", "BLOB", 0)]
    [InlineData("measured-refused-pair-is-judged", "NUMBER(10)", "NVARCHAR2(10)", 1)]
    public void TypeMismatchPromiseBroken_ExemptsOnlyUnmeasuredTypePairs(
        string name,
        string parentType,
        string newType,
        int violations
    )
    {
        SchemaImportResult State(string childType)
        {
            var parent = new Entity
            {
                TableName = "p",
                Columns = [new Column { Name = "id", DataType = parentType }],
            };
            var child = new Entity
            {
                TableName = "c",
                Columns = [new Column { Name = "p_ref", DataType = childType }],
            };

            return new()
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                Entities = [parent, child],
                Relationships =
                [
                    new Relationship
                    {
                        SourceEntityId = parent.Id,
                        TargetEntityId = child.Id,
                        ColumnPairs =
                        [
                            new RelationshipColumnPair
                            {
                                SourceColumnId = parent.Columns[0].Id,
                                TargetColumnId = child.Columns[0].Id,
                            },
                        ],
                    },
                ],
            };
        }

        var item = new SchemaDiffItem
        {
            Kind = SchemaDiffKind.AlterColumn,
            TableName = "c",
            ColumnName = "p_ref",
        };
        var plan = new SyncPlan
        {
            Warnings = [],
            Steps =
            [
                new AlterColumnStep(
                    new SelectedOrigin(item),
                    "c",
                    new Column { Name = "p_ref", DataType = newType },
                    null
                ),
            ],
            MovedFirstCount = 1,
        };

        SyncPlanFuzzRunner
            .TypeMismatchPromiseBroken(
                State(parentType),
                State(newType),
                [item],
                plan,
                SyncPlanExpectationCapabilities.Get(DialectNames.Oracle),
                DialectNames.Oracle
            )
            .Should()
            .HaveCount(violations, name);
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 5: 取込が捨てた物の警告は、その表か名指しした列の削除を選んだときだけ消えてよい"
    )]
    [InlineData("collided-column-lost-by-unrelated-change", "AlterColumn", "note", true)]
    [InlineData("collided-column-lost-with-its-own-drop", "DropColumn", "name ", false)]
    [InlineData("collided-column-lost-with-table-drop", "DropTable", null, false)]
    [InlineData(
        "attribute-lost-by-change-on-the-table",
        "AlterColumn",
        "note",
        false,
        "ColumnDefaultLost"
    )]
    [InlineData(
        "disabled-constraint-lost-with-its-only-column",
        "DropColumn",
        "a",
        false,
        "DisabledConstraintExcluded",
        "a"
    )]
    [InlineData(
        "disabled-constraint-lost-by-drop-of-one-of-its-columns",
        "DropColumn",
        "a",
        true,
        "DisabledConstraintExcluded",
        "a,b"
    )]
    [InlineData(
        "disabled-constraint-lost-by-drop-of-another-column",
        "DropColumn",
        "b",
        true,
        "DisabledConstraintExcluded",
        "a"
    )]
    [InlineData(
        "disabled-constraint-lost-by-change-of-its-column",
        "AlterColumn",
        "a",
        true,
        "DisabledConstraintExcluded",
        "a"
    )]
    public void LostImportWarnings_AreExplainedOnlyBySelectedRemovals(
        string name,
        string kind,
        string? column,
        bool violation,
        string warningKind = "ColumnNameCollision",
        string? constraintColumns = null
    )
    {
        var warning = new SchemaImportWarning(
            Enum.Parse<SchemaImportWarningKind>(warningKind),
            "t",
            warningKind == "ColumnNameCollision" ? "name " : "note"
        );
        var before = new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = constraintColumns is null
                ? []
                :
                [
                    new SchemaTableObjects(
                        new Entity { TableName = "t" },
                        [
                            new DatabaseObject
                            {
                                Kind = DatabaseObjectKind.DisabledConstraint,
                                Name = "note",
                                Columns = constraintColumns.Split(','),
                            },
                        ]
                    ),
                ],
            Warnings = [warning],
        };
        var after = new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = [],
        };
        var selected = new List<SchemaDiffItem>
        {
            new()
            {
                Kind = Enum.Parse<SchemaDiffKind>(kind),
                TableName = "t",
                ColumnName = column,
            },
        };

        SyncPlanFuzzRunner
            .LostImportWarnings(before, after, selected, [])
            .Should()
            .HaveCount(violation ? 1 : 0, name);
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 5h: 前後の両方で主キーを持つ表の主キーの名前は、選んだ表の追加・削除のほかでは綴りまで変わらない"
    )]
    [InlineData("same", "pk_old", "pk_old", null, false)]
    [InlineData("renamed", "pk_old", "PK_t", null, true)]
    [InlineData("other-case", "pk_t", "PK_t", null, true)]
    [InlineData("other-item-of-table", "pk_old", "PK_t", "AlterPrimaryKey", true)]
    [InlineData("key-removed", "pk_old", null, "AlterPrimaryKey", false)]
    [InlineData("key-added", null, "PK_t", "AlterPrimaryKey", false)]
    [InlineData("table-replaced", "pk_old", "PK_t", "DropTable", false)]
    public void PrimaryKeyNameChanges_CountsEveryRenamedKeyOfKeptTables(
        string name,
        string? before,
        string? after,
        string? selectedKind,
        bool violation
    )
    {
        SyncPlanFuzzRunner
            .PrimaryKeyNameChanges(Import(before), Import(after), Selected())
            .Should()
            .HaveCount(violation ? 1 : 0, name);

        static SchemaImportResult Import(string? key) =>
            new()
            {
                PrimaryKeyNames = key is null
                    ? []
                    : [new ConstraintNameUse(key, "t", ConstraintNameKind.PrimaryKey)],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
            };

        List<SchemaDiffItem> Selected() =>
            selectedKind is null
                ? []
                :
                [
                    new SchemaDiffItem
                    {
                        Kind = Enum.Parse<SchemaDiffKind>(selectedKind),
                        TableName = "t",
                    },
                ];
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 5: 新しい取込警告は、図が採番の略記で書いた列を作ったときの AutoIncrementLost だけを説明できるとみなす"
    )]
    [InlineData("added-column", "AutoIncrementLost", "AddColumn", "serial", "c", false, 0)]
    [InlineData("added-table", "AutoIncrementLost", "AddTable", "serial", "c", false, 0)]
    [InlineData("plain-type", "AutoIncrementLost", "AddColumn", "integer", "c", false, 1)]
    [InlineData("altered-column", "AutoIncrementLost", "AlterColumn", "serial", "c", false, 1)]
    [InlineData("other-column", "AutoIncrementLost", "AddColumn", "serial", "d", false, 1)]
    [InlineData("other-kind", "ColumnCollationLost", "AddColumn", "serial", "c", false, 1)]
    [InlineData("other-table", "AutoIncrementLost", "AddColumn", "serial", "c", false, 1, "u")]
    [InlineData("known-before", "ColumnCollationLost", "AddColumn", "integer", "c", true, 0)]
    public void NewImportWarnings_AreExplainedOnlyByRequestedAutoNumber(
        string name,
        string warningKind,
        string itemKind,
        string type,
        string subject,
        bool knownBefore,
        int violations,
        string itemTable = "t"
    )
    {
        var warning = new SchemaImportWarning(
            Enum.Parse<SchemaImportWarningKind>(warningKind),
            "t",
            subject
        );
        var column = new Column { Name = "c", DataType = type };
        var entity = new Entity { TableName = itemTable };
        entity.Columns.Add(column);

        SyncPlanFuzzRunner
            .NewImportWarnings(
                knownBefore ? [warning] : [],
                [warning],
                [
                    new SchemaDiffItem
                    {
                        Kind = Enum.Parse<SchemaDiffKind>(itemKind),
                        TableName = itemTable,
                        ColumnName = "c",
                        Column = column,
                        Entity = entity,
                    },
                ],
                new PostgreSqlProvider().TypeCatalog
            )
            .Should()
            .HaveCount(violations, name);
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 5d: 同期の後に新しく発火できなくなったトリガーだけを違反にする（もとから発火できない・消えた・判定の無い方言は数えない）"
    )]
    [InlineData("newly-broken-is-a-violation", "", "trg_a", 1)]
    [InlineData("already-broken-is-not-counted", "trg_a", "trg_a", 0)]
    [InlineData("fixed-or-gone-is-not-counted", "trg_a", "", 0)]
    [InlineData("only-the-new-one-is-counted", "trg_a", "trg_a,trg_b", 1)]
    [InlineData("dialect-without-trigger-check-is-skipped", null, "trg_a", 0)]
    public void NewlyBrokenTriggers_CountsOnlyTriggersBrokenBySync(
        string name,
        string? before,
        string after,
        int violations
    )
    {
        static IReadOnlySet<string>? Set(string? names) =>
            names is null
                ? null
                : names
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .ToHashSet(StringComparer.Ordinal);

        SyncPlanFuzzRunner
            .NewlyBrokenTriggers(Set(before), Set(after))
            .Should()
            .HaveCount(violations, name)
            .And.OnlyContain(v =>
                v.StartsWith(SyncPlanFuzzRunner.BrokenTriggerPrefix, StringComparison.Ordinal)
            );
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 5f: 名前と同じ名前の中の何番目かで組んだ出力の列のうち、残る元の列から別の列を読むようになったものだけを違反にする（列の並びの無い SELECT * の並べ替え・消えた元の列・式の列・片方にしか無い列・名指ししたビュー・元の列を読めない方言は数えない）"
    )]
    [InlineData(
        "listed-view-shift-is-a-violation",
        "w=t.id,x=t.a,y=t.b",
        "w=t.id,x=t.b,y=t.a",
        "",
        "t.id,t.a,t.b",
        2
    )]
    [InlineData(
        "star-view-reorder-is-not-counted",
        "id=t.id,a=t.a,b=t.b",
        "id=t.id,b=t.b,a=t.a",
        "",
        "t.id,t.a,t.b",
        0
    )]
    [InlineData(
        "same-origins-are-not-counted",
        "w=t.id,x=t.a,y=t.b",
        "w=t.id,x=t.a,y=t.b",
        "",
        "t.id,t.a,t.b",
        0
    )]
    [InlineData(
        "renamed-last-listed-column-is-not-counted",
        "w=t.id,x=t.a,y=t.b",
        "w=t.id,x=t.a,y=t.b2",
        "",
        "t.id,t.a,t.b2",
        0
    )]
    [InlineData(
        "renamed-middle-listed-column-shifts-the-last",
        "w=t.id,x=t.a,y=t.b",
        "w=t.id,x=t.b,y=t.a2",
        "",
        "t.id,t.b,t.a2",
        1
    )]
    [InlineData(
        "duplicate-names-are-keyed-by-occurrence",
        "id=t.id,id=u.id",
        "id=u.id,id=t.id",
        "",
        "t.id,u.id",
        2
    )]
    [InlineData(
        "expression-column-is-not-counted",
        "w=t.id,x=-,y=t.b",
        "w=t.id,x=t.b,y=-",
        "",
        "t.id,t.b",
        1
    )]
    [InlineData("column-only-before-is-not-counted", "w=t.id,x=t.a", "w=t.id", "", "t.id,t.a", 0)]
    [InlineData(
        "named-view-is-not-counted",
        "w=t.id,x=t.a,y=t.b",
        "w=t.id,x=t.b,y=t.a",
        "v",
        "t.id,t.a,t.b",
        0
    )]
    [InlineData(
        "names-and-origins-compare-ignoring-case",
        "id=t.id,a=t.a",
        "ID=T.ID,A=T.A",
        "",
        "t.id,t.a",
        0
    )]
    [InlineData(
        "dialect-without-origins-is-skipped",
        null,
        "w=t.id,x=t.b,y=t.a",
        "",
        "t.id,t.a,t.b",
        0
    )]
    public void ShiftedViewColumns_CountsOnlyRemainingOriginsReadElsewhere(
        string name,
        string? before,
        string after,
        string namedViews,
        string remaining,
        int violations
    )
    {
        // 列は「出力の列の名前=元の列」をカンマで並べ、式の列の元の列は "-" で書く
        static IReadOnlyDictionary<string, IReadOnlyList<(string Name, string? Origin)>>? View(
            string? columns
        ) =>
            columns is null
                ? null
                : new Dictionary<string, IReadOnlyList<(string Name, string? Origin)>>(
                    StringComparer.Ordinal
                )
                {
                    ["v"] =
                    [
                        .. columns
                            .Split(',')
                            .Select(c => c.Split('='))
                            .Select(c => (c[0], c[1] == "-" ? null : c[1])),
                    ],
                };

        IReadOnlyList<SyncPlanWarning> warnings =
            namedViews.Length == 0
                ? []
                : [new(SyncPlanWarningKind.TableChangeShiftsPositionalDependent, "t", namedViews)];

        SyncPlanFuzzRunner
            .ShiftedViewColumns(
                View(before),
                View(after),
                remaining.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase),
                warnings
            )
            .Should()
            .HaveCount(violations, name)
            .And.OnlyContain(v =>
                v.StartsWith(SyncPlanFuzzRunner.ShiftedViewColumnPrefix, StringComparison.Ordinal)
            );
    }

    /// <summary>
    /// 製品の判定器の表をまたぐ答え（<see cref="ILiveDependentCheck.ViewsReadingOtherColumnsAfter"/>）を、同梱の SQLite の DB で照らす行
    /// </summary>
    /// <remarks>
    /// <para>
    /// 判定器もテストの表明 5f も、ビューの出力の列の元の列を SQLite の列のメタデータ（<c>GetSchemaTable</c> の BaseTableName・BaseColumnName）
    /// から読む。同梱の SQLite が元の列を返さなくなると、判定器はどのビューも答えなくなり、5f は元の列の無いビューを数えないので、両方が
    /// 黙って空振りする。各行は、テストの側の読み取り（<see cref="SqliteSyncPlanFuzzDialect.ReadViewColumnOrigins"/>）で同期の前の元の列を
    /// 表明してから、判定器の答えを表明する。
    /// </para>
    /// <para>
    /// 列の並びの無い <c>SELECT *</c> で 2 つの表を読むビューは、同じ名前の 2 つ目の出力の列を SQLite が <c>id:1</c> の形の名前にする
    /// （出力の列の名前と同じ名前の中の何番目かで組む照合は、この名前をそのまま 1 つ目として扱う）。その行は、片方の表に同じ名前の列を足すと
    /// 最初の同じ名前の出力の列が別の表の列を読むことを、判定器が答えることを見る（位置で読む表の無いビュー＝規則の保守側（除外）の腕の入力）。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "[Integration] 同期計画の判定器: 同梱の SQLite はビューの出力の列の元の列を返し、判定器は同期の後も残る別の列を読むようになったビューだけを、同期の前に読む表と一緒に答える"
    )]
    [InlineData(
        "star-view-origins-are-readable-and-added-column-is-not-answered",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT, b TEXT); CREATE VIEW v AS SELECT * FROM t;",
        "t=id,a,b,c",
        "",
        "id=t.id,a=t.a,b=t.b",
        ""
    )]
    [InlineData(
        "named-column-view-keeps-its-origins",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT, b TEXT); CREATE VIEW v AS SELECT b, a FROM t;",
        "t=id,b,a",
        "t",
        "b=t.b,a=t.a",
        ""
    )]
    [InlineData(
        "listed-star-view-across-tables-is-answered",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT, b TEXT); CREATE TABLE u (id INTEGER PRIMARY KEY, z TEXT);"
            + " CREATE VIEW v (c1, c2, c3, c4, c5) AS SELECT * FROM t, u;",
        "t=id,a;u=id,z,q",
        "t",
        "c1=t.id,c2=t.a,c3=t.b,c4=u.id,c5=u.z",
        "v:t+u"
    )]
    [InlineData(
        "join-star-duplicate-names-are-keyed-by-name-and-answered",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT); CREATE TABLE u (id INTEGER PRIMARY KEY, z TEXT);"
            + " CREATE VIEW v AS SELECT * FROM t, u;",
        "t=id,a,z",
        "",
        "id=t.id,a=t.a,id:1=u.id,z=u.z",
        "v:t+u"
    )]
    [InlineData(
        "expression-column-has-no-origin-and-is-not-answered",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT, b TEXT); CREATE VIEW v (c1, c2, c3) AS SELECT id, a || b, b FROM t;",
        "t=id,a,b,c",
        "",
        "c1=t.id,c2=-,c3=t.b",
        ""
    )]
    [InlineData(
        "view-broken-by-dropped-table-is-not-answered",
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a TEXT); CREATE TABLE u (id INTEGER PRIMARY KEY, z TEXT);"
            + " CREATE VIEW v (c1, c2, c3, c4) AS SELECT * FROM t, u;",
        "t=id,a,z,y;u=-",
        "",
        "c1=t.id,c2=t.a,c3=u.id,c4=u.z",
        ""
    )]
    public async System.Threading.Tasks.Task ViewsReadingOtherColumnsAfter_FollowsOriginsOfBundledSqlite(
        string name,
        string liveSql,
        string tablesAfterSync,
        string rebuilt,
        string originsBefore,
        string answer
    )
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            "Data Source=:memory:"
        );
        var ct = TestContext.Current.CancellationToken;
        await connection.OpenAsync(ct);

        await using (var create = connection.CreateCommand())
        {
            create.CommandText = liveSql;
            await create.ExecuteNonQueryAsync(ct);
        }

        // テストの側の読み取りで、同梱の SQLite が元の列を返すことを先に表明する
        SqliteSyncPlanFuzzDialect
            .ReadViewColumnOrigins(connection)["v"]
            .Select(c => $"{c.Name}={c.Origin ?? "-"}")
            .Should()
            .Equal(originsBefore.Split(','), name);

        var import = await new QuickER.Provider.Sqlite.SqliteSchemaImporter().ImportAsync(
            connection,
            ct
        );
        var check = import.LiveDependentCheck;
        check.Should().NotBeNull(name);

        // 表の同期後の列名は「表=列,列;表=-」（- は表の削除）
        var changes = tablesAfterSync
            .Split(';')
            .Select(t => t.Split('='))
            .ToDictionary(
                t => t[0],
                t => t[1] == "-" ? null : (IReadOnlyList<string>?)t[1].Split(','),
                StringComparer.Ordinal
            );

        check!
            .ViewsReadingOtherColumnsAfter(
                changes,
                rebuilt
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .ToHashSet(SchemaNames.Comparer)
            )
            .Select(v => $"{v.View}:{string.Join("+", v.Tables)}")
            .Should()
            .Equal(answer.Split(';', StringSplitOptions.RemoveEmptyEntries), name);
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 1b: 規則ごとに、許される形は違反にならず、違反の形は規則の番号で名指しされる"
    )]
    [MemberData(nameof(Cases))]
    public void FailedSyncConstraintLosses_FollowsRules(Case c)
    {
        var capabilities = new MySqlProvider().GetSyncCapabilities(null);
        var before = Build(c.Before ?? Live);
        var target = Build(c.Target);
        var diff = new SchemaDiffService().Compute(
            before.Entities,
            before.Relationships,
            target.Entities,
            target.Relationships,
            capabilities,
            before.AutoIncrementColumns
        );
        var selected = diff.Items.Where(i => c.Select.Contains(i.Kind)).ToList();
        selected.Select(i => i.Kind).Should().BeEquivalentTo(c.Select, c.Name);

        var result = new SchemaSyncResult { Committed = false, Error = c.Error };
        result.Batches.Add(
            new SchemaSyncBatchResult(0, "ALTER TABLE `c` DROP FOREIGN KEY `fk_c_p`;", true, null)
        );
        result.Batches.Add(
            new SchemaSyncBatchResult(1, "ALTER TABLE `c` ADD CONSTRAINT …;", false, c.Error)
        );

        var plan = new SyncPlan { Warnings = c.Warning is null ? [] : [c.Warning] };
        var (violations, notes) = SyncPlanFuzzRunner.FailedSyncConstraintLosses(
            before,
            Build(c.Failed),
            selected,
            plan,
            SyncKeyFacts.Of(DialectNames.MySql, before, selected, plan, capabilities),
            capabilities,
            result,
            (c.Noticed ?? []).ToHashSet(StringComparer.Ordinal),
            c.RefusalIsForeseeable
        );

        violations
            .Select(v => int.Parse(v[(v.IndexOf("(rule ", StringComparison.Ordinal) + 6)..][..1]))
            .Should()
            .Equal(c.Rules, string.Join("\n", violations));
        violations
            .Should()
            .AllSatisfy(v => v.Should().StartWith(SyncPlanFuzzRunner.ConstraintLostPrefix));
        notes.Should().Equal(c.Notes);
    }

    /// <summary>
    /// 表 p（id・code・主キーと一意制約は形しだい）・c（id・p_id＝fk_c_p で p.id を参照）・d（id・c_id＝fk_d_c で c.id を参照）を
    /// 組む（呼ぶたびに新しい Guid の空間＝GUI と同じく live と図は別の ID）
    /// </summary>
    private static SchemaImportResult Build(Shape shape)
    {
        var primaryKey = shape.PrimaryKey ?? ["id"];
        var p = Table("p", ["id", "code"], primaryKey);
        var c = Table(
            "c",
            shape.Composite == CompositeForeignKey.None ? ["id", "p_id"] : ["id", "p_id", "p_code"],
            ["id"]
        );
        var entities = new List<Entity> { p, c };
        var relationships = new List<Relationship>();

        if (shape.UniquePresent)
        {
            p.UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = "uq_p",
                    ColumnIds =
                    [
                        .. (shape.UniqueColumns ?? ["code"]).Select(n =>
                            p.Columns.Single(col => col.Name == n).Id
                        ),
                    ],
                }
            );
        }

        if (shape.SecondUniqueColumns is { } second)
        {
            p.UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = "uq_p2",
                    ColumnIds = [.. second.Select(n => p.Columns.Single(col => col.Name == n).Id)],
                }
            );
        }

        if (shape.CpPresent)
        {
            var reference = Reference("fk_c_p", p, "id", c, "p_id", shape.CpOnDelete);

            if (shape.Composite != CompositeForeignKey.None)
            {
                RelationshipColumnPair Pair(string parent, string child) =>
                    new(
                        p.Columns.Single(col => col.Name == parent).Id,
                        c.Columns.Single(col => col.Name == child).Id
                    );

                reference.ColumnPairs = shape.Composite switch
                {
                    CompositeForeignKey.Straight => [Pair("id", "p_id"), Pair("code", "p_code")],
                    CompositeForeignKey.Reordered => [Pair("code", "p_code"), Pair("id", "p_id")],
                    _ => [Pair("id", "p_code"), Pair("code", "p_id")],
                };
            }

            relationships.Add(reference);
        }

        if (shape.DPresent)
        {
            var d = Table("d", ["id", "c_id"], ["id"]);
            entities.Add(d);

            if (shape.DcPresent)
            {
                relationships.Add(
                    Reference("fk_d_c", c, "id", d, "c_id", ForeignKeyReferentialAction.NoAction)
                );
            }
        }

        return new SchemaImportResult
        {
            PrimaryKeyNames = [],
            AutoIncrementColumns = [],
            DatabaseObjects = [],
            Entities = entities,
            Relationships = relationships,
        };
    }

    private static Entity Table(string name, string[] columns, string[] primaryKey)
    {
        var entity = new Entity { TableName = name };

        foreach (var column in columns)
        {
            entity.Columns.Add(
                new Column
                {
                    Name = column,
                    DataType = column is "code" or "p_code" ? "varchar(20)" : "int",
                    IsNullable = false,
                    IsPrimaryKey = primaryKey.Contains(column),
                }
            );
        }

        entity.PrimaryKeyColumnIds =
        [
            .. primaryKey.Select(n => entity.Columns.Single(col => col.Name == n).Id),
        ];

        return entity;
    }

    private static Relationship Reference(
        string name,
        Entity parent,
        string parentColumn,
        Entity child,
        string childColumn,
        ForeignKeyReferentialAction onDelete
    ) =>
        new()
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = RelationshipType.OneToMany,
            ConstraintName = name,
            OnDelete = onDelete,
            ColumnPairs =
            [
                new RelationshipColumnPair(
                    parent.Columns.Single(col => col.Name == parentColumn).Id,
                    child.Columns.Single(col => col.Name == childColumn).Id
                ),
            ],
        };

    /// <summary>外部キーの両端の型の事実の 1 行（方言・子の型・親の型・DB が必ず断るか）</summary>
    public sealed record ForeignKeyTypeFactCase(
        string Name,
        string Dialect,
        string Child,
        string Parent,
        bool Refused
    )
    {
        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>
    /// 静的な規則 R7・R8 が失敗を予言する外部キーの型の組（<see cref="SyncPlanFuzzDialect.RefusesForeignKeyTypes"/>）。製品の宣言が偽でも DB が
    /// 受け入れる組（コンテナでの実測）と、測っていない組は断らない
    /// </summary>
    public static TheoryData<ForeignKeyTypeFactCase> ForeignKeyTypeFactCases() =>
        new([
            // PostgreSQL：子が整数か小数で親が小数なら受け入れ、子が小数で親が整数なら 42804
            new ForeignKeyTypeFactCase(
                "pg-integer-child-decimal-parent-is-accepted",
                DialectNames.PostgreSql,
                "integer",
                "numeric(12,2)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "pg-decimal-child-decimal-parent-other-scale-is-accepted",
                DialectNames.PostgreSql,
                "numeric(10,0)",
                "numeric(12,2)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "pg-decimal-child-integer-parent-is-refused",
                DialectNames.PostgreSql,
                "numeric(12,2)",
                "integer",
                true
            ),
            new ForeignKeyTypeFactCase(
                "pg-float-child-decimal-parent-is-refused",
                DialectNames.PostgreSql,
                "real",
                "numeric(12,2)",
                true
            ),
            // PostgreSQL：文字列どうしはどの組も受け入れる
            new ForeignKeyTypeFactCase(
                "pg-fixed-child-variable-parent-is-accepted",
                DialectNames.PostgreSql,
                "char(20)",
                "varchar(20)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "pg-text-child-fixed-parent-is-accepted",
                DialectNames.PostgreSql,
                "text",
                "char(10)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "pg-string-child-integer-parent-is-refused",
                DialectNames.PostgreSql,
                "varchar(10)",
                "integer",
                true
            ),
            new ForeignKeyTypeFactCase(
                "pg-unmeasured-date-and-timestamp-are-not-claimed",
                DialectNames.PostgreSql,
                "date",
                "timestamp",
                false
            ),
            // Oracle：実 Oracle で毎回確かめ直す答えの行（言い切らない行は除く）と、測っていない系統の組（断るとは言わない）
            .. OracleVerdictCases
                .Where(c => c.Verdict != ForeignKeyTypeVerdict.Unknown)
                .Select(c => new ForeignKeyTypeFactCase(
                    c.Name,
                    DialectNames.Oracle,
                    c.Child,
                    c.Parent,
                    c.Verdict == ForeignKeyTypeVerdict.Refuses
                )),
            new ForeignKeyTypeFactCase(
                "oracle-unmeasured-clob-and-varchar2-are-not-claimed",
                DialectNames.Oracle,
                "CLOB",
                "VARCHAR2(10)",
                false
            ),
            // MySQL（2026-11-30 の mysql:8.4 での外部キーの追加）：小数どうしは精度・スケールを問わず、char と varchar はどの組も受け入れ、
            // ほかの組は 3780
            new ForeignKeyTypeFactCase(
                "mysql-decimal-precision-difference-is-accepted",
                DialectNames.MySql,
                "decimal(12,2)",
                "decimal(10,2)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "mysql-decimal-scale-difference-is-accepted",
                DialectNames.MySql,
                "decimal(10,3)",
                "decimal(10,2)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "mysql-fixed-child-variable-parent-is-accepted",
                DialectNames.MySql,
                "char(20)",
                "varchar(20)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "mysql-variable-child-fixed-parent-is-accepted",
                DialectNames.MySql,
                "varchar(20)",
                "char(20)",
                false
            ),
            new ForeignKeyTypeFactCase(
                "mysql-decimal-child-integer-parent-is-refused",
                DialectNames.MySql,
                "decimal(10,0)",
                "int",
                true
            ),
            new ForeignKeyTypeFactCase(
                "mysql-string-child-integer-parent-is-refused",
                DialectNames.MySql,
                "varchar(10)",
                "int",
                true
            ),
            new ForeignKeyTypeFactCase(
                "mysql-float-child-decimal-parent-is-refused",
                DialectNames.MySql,
                "double",
                "decimal(12,2)",
                true
            ),
            new ForeignKeyTypeFactCase(
                "mysql-unsigned-child-signed-parent-is-refused",
                DialectNames.MySql,
                "int unsigned",
                "int",
                true
            ),
            // 製品の宣言が真の組は断らない・SQL Server は宣言の否定のまま
            new ForeignKeyTypeFactCase(
                "pg-integer-width-difference-is-accepted-by-declaration",
                DialectNames.PostgreSql,
                "integer",
                "bigint",
                false
            ),
            new ForeignKeyTypeFactCase(
                "sqlserver-integer-width-difference-is-refused",
                DialectNames.SqlServer,
                "int",
                "bigint",
                true
            ),
            new ForeignKeyTypeFactCase(
                "mysql-integer-and-decimal-are-refused",
                DialectNames.MySql,
                "int",
                "decimal(12,2)",
                true
            ),
            new ForeignKeyTypeFactCase(
                "mysql-string-length-difference-is-accepted-by-declaration",
                DialectNames.MySql,
                "varchar(20)",
                "varchar(30)",
                false
            ),
            // 列ごとの文字集合の指定は比べない（同期は列の照合順序を保ち、取込は型に文字集合を持ち帰らない）
            new ForeignKeyTypeFactCase(
                "mysql-character-set-clause-is-not-compared",
                DialectNames.MySql,
                "varchar(70)",
                "varchar(40) CHARACTER SET latin1",
                false
            ),
        ]);

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 R7・R8: DB が必ず断る外部キーの型の組だけを予言する（測った事実）"
    )]
    [MemberData(nameof(ForeignKeyTypeFactCases))]
    public void RefusesForeignKeyTypes_FollowsMeasuredFacts(ForeignKeyTypeFactCase c) =>
        SyncPlanFuzzDialect
            .RefusesForeignKeyTypes(
                c.Dialect,
                SyncPlanExpectationCapabilities.Get(c.Dialect),
                c.Child,
                c.Parent
            )
            .Should()
            .Be(c.Refused, c.Name);

    /// <summary>外部キーを足す文で測った型の組（<see cref="SyncForeignKeyAdditionFacts"/>）</summary>
    public static TheoryData<ForeignKeyAdditionFact> ForeignKeyAdditionFactCases() =>
        new(SyncForeignKeyAdditionFacts.All);

    [Theory(
        DisplayName = "[Integration] 同期計画の関係 N6: 外部キーを足す文が断られる型の組・親と同じ値の子の行が断られる型の組を、測った事実どおりに答える"
    )]
    [MemberData(nameof(ForeignKeyAdditionFactCases))]
    public void ForeignKeyAdditionOracle_FollowsMeasuredFacts(ForeignKeyAdditionFact c)
    {
        var refused = SyncPlanFuzzDialect.RefusesForeignKeyAddition(
            c.Dialect,
            SyncPlanExpectationCapabilities.Get(c.Dialect),
            c.Child,
            c.Parent
        );
        var answer =
            refused ? ForeignKeyAdditionAnswer.Refused
            : SyncPlanFuzzDialect.RefusesRowsOfForeignKeyTypes(c.Dialect, c.Child, c.Parent)
                ? ForeignKeyAdditionAnswer.RowsRefused
            : ForeignKeyAdditionAnswer.RowsAccepted;

        answer.Should().Be(c.Answer);
    }

    /// <summary>
    /// 製品の宣言（<see cref="SyncDialectCapabilities.ForeignKeyAdditionVerdictOf"/>）が、測った組へ DB の答えと同じか、慎重な側の答えを返す
    /// </summary>
    [Theory(
        DisplayName = "[Integration] 製品の宣言 DifferingForeignKeyTypesOnAddition が、外部キーを足す文で測った型の組へ、DB の答えか慎重な側の答えだけを返す"
    )]
    [MemberData(nameof(ForeignKeyAdditionFactCases))]
    public void ProductAdditionVerdict_ForMeasuredAdditions_IsNeverLessCautious(
        ForeignKeyAdditionFact c
    )
    {
        var product = SyncPlanExpectationCapabilities
            .Get(c.Dialect)
            .ForeignKeyAdditionVerdictOf(c.Child, c.Parent);

        SyncForeignKeyAdditionFacts
            .IsNeverLessCautious(c, product)
            .Should()
            .BeTrue($"DB の答えは {c.Answer}、製品の答えは {product}");
    }

    /// <summary>慎重な側へ外れた組の数を固定する（宣言を直して差が減っても増えても赤になる）</summary>
    [Fact(
        DisplayName = "[Integration] 製品の宣言 DifferingForeignKeyTypesOnAddition が DB の答えより慎重に答える組の数は、表が宣言した数と同じ"
    )]
    public void ProductAdditionVerdict_CautiousDifferences_AreAsDeclared() =>
        SyncForeignKeyAdditionFacts
            .All.Select(c =>
                (
                    Fact: c,
                    Product: SyncPlanExpectationCapabilities
                        .Get(c.Dialect)
                        .ForeignKeyAdditionVerdictOf(c.Child, c.Parent)
                )
            )
            .Where(c => c.Product != SyncForeignKeyAdditionFacts.Matching(c.Fact))
            .CountBy(c => (c.Fact.Dialect, c.Fact.Answer, c.Product))
            .Should()
            .BeEquivalentTo(SyncForeignKeyAdditionFacts.CautiousDifferences);

    /// <summary>
    /// 静的な規則 M1 が前寄せを判定しない「測っていない型の組」（<see cref="SyncPlanFuzzDialect.UnmeasuredForeignKeyTypes"/>）は、Oracle の違う系統で
    /// 断る組に無い組と、系統の分からない組だけ。同じ系統（精度だけの違い＝4PE2 の形）・測って断る組・ほかの方言は判定する側に残る
    /// </summary>
    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 M1: 前寄せを判定しない測っていない型の組は Oracle の違う系統の測っていない組と系統の分からない組だけ"
    )]
    [InlineData(
        "oracle-tz-child-ltz-parent-is-unmeasured",
        DialectNames.Oracle,
        "TIMESTAMP(6) WITH TIME ZONE",
        "TIMESTAMP(6) WITH LOCAL TIME ZONE",
        true
    )]
    [InlineData(
        "oracle-raw-child-char-parent-is-unmeasured",
        DialectNames.Oracle,
        "RAW(10)",
        "CHAR(10)",
        true
    )]
    [InlineData("oracle-clob-is-unmeasured", DialectNames.Oracle, "CLOB", "VARCHAR2(10)", true)]
    [InlineData(
        "oracle-decimal-precision-difference-is-measured",
        DialectNames.Oracle,
        "NUMBER(12,2)",
        "NUMBER(10,2)",
        false
    )]
    [InlineData(
        "oracle-char-child-varchar2-parent-is-measured-refusal",
        DialectNames.Oracle,
        "CHAR(10)",
        "VARCHAR2(10)",
        false
    )]
    [InlineData(
        "oracle-same-type-is-compatible",
        DialectNames.Oracle,
        "NUMBER(10)",
        "NUMBER(10)",
        false
    )]
    [InlineData(
        "mysql-decimal-precision-difference-is-not-oracle",
        DialectNames.MySql,
        "decimal(12,2)",
        "decimal(10,2)",
        false
    )]
    [InlineData(
        "postgresql-unknown-family-is-not-oracle",
        DialectNames.PostgreSql,
        "date",
        "timestamp",
        false
    )]
    public void UnmeasuredForeignKeyTypes_AreOnlyOracleUnmeasuredPairs(
        string name,
        string dialect,
        string child,
        string parent,
        bool unmeasured
    ) =>
        SyncPlanFuzzDialect
            .UnmeasuredForeignKeyTypes(
                dialect,
                SyncPlanExpectationCapabilities.Get(dialect),
                child,
                parent
            )
            .Should()
            .Be(unmeasured, name);

    /// <summary>
    /// 静的な規則 M1 が前寄せを判定しない列の変更は、作る残す外部キーの組がどれも測っていない組のときだけ（測った組を 1 つでも含めば判定する。
    /// 「1 つでも測っていない組を含めば判定しない」へ広げると、混ざった形の行が赤になる）
    /// </summary>
    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 M1: 前寄せを判定しない列の変更は作る組がどれも測っていない組のときだけ"
    )]
    [InlineData("oracle-one-unmeasured-pair-is-exempt", false, false, true)]
    [InlineData("oracle-two-unmeasured-pairs-are-exempt", true, false, true)]
    [InlineData("oracle-unmeasured-and-measured-accepted-pair-is-judged", false, true, false)]
    [InlineData("oracle-no-pair-is-judged", false, false, false, true)]
    public void OnlyUnmeasuredForeignKeyTypes_ExemptsOnlyChangesMakingOnlyUnmeasuredPairs(
        string name,
        bool secondUnmeasured,
        bool secondMeasured,
        bool exempt,
        bool noPairs = false
    )
    {
        List<(string Child, string Parent)> pairs = noPairs
            ? []
            : [("TIMESTAMP(6) WITH TIME ZONE", "TIMESTAMP(6) WITH LOCAL TIME ZONE")];

        if (secondUnmeasured)
        {
            pairs.Add(("RAW(10)", "CHAR(10)"));
        }

        if (secondMeasured)
        {
            // 同じ系統で精度だけが違う組（受けると測った組＝4PE2 の形）
            pairs.Add(("NUMBER(12,2)", "NUMBER(10,2)"));
        }

        SyncPlanFuzzDialect
            .OnlyUnmeasuredForeignKeyTypes(
                DialectNames.Oracle,
                SyncPlanExpectationCapabilities.Get(DialectNames.Oracle),
                pairs
            )
            .Should()
            .Be(exempt, name);
    }

    /// <summary>
    /// 製品の宣言（<see cref="SyncDialectCapabilities.ForeignKeyTypeVerdictOf"/>）が、測った事実の行と同じ答えを返す。照らすのは測った組（名前に
    /// unmeasured を持たない行）だけ。MySQL の列ごとの文字集合の行は判定役だけの前処理（文字集合の指定を比べない）を照らす行なので外す。
    /// 判定役が断ると予言する組は製品も断ると言い切り（<see cref="ForeignKeyTypeVerdict.Refuses"/>）、予言しない組は製品も受けると言い切る
    /// （<see cref="ForeignKeyTypeVerdict.Accepts"/>）。ただし MySQL の精度・スケールの違う小数どうしは行の値で答えが変わるので、製品は言い切らない
    /// （<see cref="ProductUnknownFacts"/>）。外部キーの型を検査しない SQLite は、どの行の型の組も受ける
    /// </summary>
    [Theory(
        DisplayName = "[Integration] 製品の宣言 IncompatibleForeignKeyTypeVerdict が、外部キーの両端の型の測った事実と同じ答えを返す（SQLite はどの組も受ける）"
    )]
    [MemberData(nameof(ForeignKeyTypeFactCases))]
    public void ProductRefusesForeignKeyTypes_MatchesMeasuredFacts(ForeignKeyTypeFactCase c)
    {
        SyncPlanExpectationCapabilities
            .Get(DialectNames.Sqlite)
            .ForeignKeyTypeVerdictOf(c.Child, c.Parent)
            .Should()
            .Be(ForeignKeyTypeVerdict.Accepts, $"{c.Name}（SQLite）");

        if (
            c.Name.Contains("-unmeasured-", StringComparison.Ordinal)
            || c.Name.Contains("-character-set-clause-", StringComparison.Ordinal)
        )
        {
            return;
        }

        var expected =
            c.Refused ? ForeignKeyTypeVerdict.Refuses
            : ProductUnknownFacts.Contains(c.Name) ? ForeignKeyTypeVerdict.Unknown
            : ForeignKeyTypeVerdict.Accepts;

        SyncPlanExpectationCapabilities
            .Get(c.Dialect)
            .ForeignKeyTypeVerdictOf(c.Child, c.Parent)
            .Should()
            .Be(expected, c.Name);
    }

    /// <summary>
    /// 判定役の事実（<see cref="ForeignKeyTypeFactCases"/>）では断らない組のうち、製品の宣言が言い切らない行の名前（MySQL の精度・スケールの
    /// 違う小数どうし＝定義は作れるが、親と同じ値の子の行を断るので、行の値で答えが変わる）
    /// </summary>
    private static readonly HashSet<string> ProductUnknownFacts = new(StringComparer.Ordinal)
    {
        "mysql-decimal-precision-difference-is-accepted",
        "mysql-decimal-scale-difference-is-accepted",
    };

    /// <summary>製品の宣言の答えの 1 行（方言・子の型・親の型・宣言の答え）</summary>
    public sealed record ForeignKeyTypeVerdictCase(
        string Name,
        string Dialect,
        string Child,
        string Parent,
        ForeignKeyTypeVerdict Verdict
    )
    {
        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>
    /// 製品の宣言（<see cref="SyncDialectCapabilities.IncompatibleForeignKeyTypeVerdict"/>）だけを照らす行。判定役の事実の写しとは独立
    /// （判定役は製品の宣言を読まずに、測った事実を <see cref="ForeignKeyTypeFactCases"/> の行で照らす）
    /// </summary>
    /// <remarks>
    /// <para>
    /// Oracle の行のうち答えを言い切る行（<see cref="ForeignKeyTypeVerdict.Accepts"/>・<see cref="ForeignKeyTypeVerdict.Refuses"/>）は、Oracle の
    /// 実 DB で毎回確かめ直す（<c>OracleSyncPlanFuzzTests.ForeignKeyTypeVerdicts_HoldOnRealDatabase</c>）。製品の計画でこの宣言を読むのは
    /// Oracle だけ（前寄せは DDL を暗黙コミットする方言だけで流れ、型の判定は列の変更で外部キーを外し直さない方言だけが読む）なので、Oracle の
    /// 答えが版で変わったら、その Fact が赤にする。
    /// </para>
    /// <para>
    /// ほかの方言の行は、2026-11-30 のコンテナでの実測（MySQL・PostgreSQL）を写し、測っていない系統と行の値で答えが変わる組を
    /// <see cref="ForeignKeyTypeVerdict.Unknown"/> とすることを固定する（製品の計画では読まれない）。
    /// </para>
    /// </remarks>
    public static TheoryData<ForeignKeyTypeVerdictCase> ProductDeclarationCases() =>
        new([
            // MySQL：精度・スケールの違う小数どうしは定義は作れるが、親と同じ値の子の行を断る（行の値で答えが変わる）
            new ForeignKeyTypeVerdictCase(
                "mysql-decimal-precision-more-is-unknown-for-matching-child-rows",
                DialectNames.MySql,
                "decimal(12,2)",
                "decimal(10,2)",
                ForeignKeyTypeVerdict.Unknown
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-decimal-scale-more-is-unknown-for-matching-child-rows",
                DialectNames.MySql,
                "decimal(10,3)",
                "decimal(10,2)",
                ForeignKeyTypeVerdict.Unknown
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-numeric-child-decimal-parent-other-precision-is-unknown",
                DialectNames.MySql,
                "numeric(12,2)",
                "decimal(10,2)",
                ForeignKeyTypeVerdict.Unknown
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-char-child-varchar-parent-is-accepted",
                DialectNames.MySql,
                "char(10)",
                "varchar(10)",
                ForeignKeyTypeVerdict.Accepts
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-varchar-child-char-parent-is-accepted",
                DialectNames.MySql,
                "varchar(10)",
                "char(10)",
                ForeignKeyTypeVerdict.Accepts
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-int-child-decimal-parent-is-refused",
                DialectNames.MySql,
                "int",
                "decimal(10,2)",
                ForeignKeyTypeVerdict.Refuses
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-decimal-child-int-parent-is-refused",
                DialectNames.MySql,
                "decimal(10,0)",
                "int",
                ForeignKeyTypeVerdict.Refuses
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-varchar-child-int-parent-is-refused",
                DialectNames.MySql,
                "varchar(10)",
                "int",
                ForeignKeyTypeVerdict.Refuses
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-double-child-decimal-parent-is-refused",
                DialectNames.MySql,
                "double",
                "decimal(10,2)",
                ForeignKeyTypeVerdict.Refuses
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-unsigned-int-child-int-parent-is-refused",
                DialectNames.MySql,
                "int unsigned",
                "int",
                ForeignKeyTypeVerdict.Refuses
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-unmeasured-unsigned-decimal-is-unknown",
                DialectNames.MySql,
                "decimal(10,2) unsigned",
                "decimal(10,2)",
                ForeignKeyTypeVerdict.Unknown
            ),
            new ForeignKeyTypeVerdictCase(
                "mysql-unmeasured-datetime-is-unknown",
                DialectNames.MySql,
                "datetime(6)",
                "datetime(3)",
                ForeignKeyTypeVerdict.Unknown
            ),
            // PostgreSQL：配列の型は測っていない
            new ForeignKeyTypeVerdictCase(
                "postgresql-array-child-scalar-parent-is-unknown",
                DialectNames.PostgreSql,
                "varchar(10)[]",
                "varchar(10)",
                ForeignKeyTypeVerdict.Unknown
            ),
            new ForeignKeyTypeVerdictCase(
                "postgresql-array-child-array-parent-is-unknown",
                DialectNames.PostgreSql,
                "varchar(10)[]",
                "varchar(10)[]",
                ForeignKeyTypeVerdict.Unknown
            ),
            new ForeignKeyTypeVerdictCase(
                "postgresql-unmeasured-timestamp-is-unknown",
                DialectNames.PostgreSql,
                "timestamp(6)",
                "timestamp(3)",
                ForeignKeyTypeVerdict.Unknown
            ),
            // SQL Server：並べられない組をどれも断る
            new ForeignKeyTypeVerdictCase(
                "sqlserver-int-child-decimal-parent-is-refused",
                DialectNames.SqlServer,
                "int",
                "decimal(10,2)",
                ForeignKeyTypeVerdict.Refuses
            ),
            // Oracle：実 DB で毎回確かめ直す行（ForeignKeyTypeVerdicts_HoldOnRealDatabase）
            .. OracleVerdictCases.Select(c => new ForeignKeyTypeVerdictCase(
                c.Name,
                DialectNames.Oracle,
                c.Child,
                c.Parent,
                c.Verdict
            )),
            // Oracle：外部キーのキーにできない型（LOB）は宣言の型の系統の外
            new ForeignKeyTypeVerdictCase(
                "oracle-unmeasured-clob-is-unknown",
                DialectNames.Oracle,
                "CLOB",
                "VARCHAR2(10)",
                ForeignKeyTypeVerdict.Unknown
            ),
        ]);

    /// <summary>
    /// Oracle の宣言の答えを言い切る行（子の型・親の型は Oracle の型の表記。実 DB の確かめ直しは、子の列を変える文と親の列を変える文の
    /// 作れる方を流す）
    /// </summary>
    internal static IReadOnlyList<(
        string Name,
        string Child,
        string Parent,
        ForeignKeyTypeVerdict Verdict
    )> OracleVerdictCases { get; } =
    [
        (
            "oracle-number-precision-scale-difference-is-accepted",
            "NUMBER(12,2)",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-float-child-number-parent-is-accepted",
            "FLOAT",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-number-child-float-parent-is-accepted",
            "NUMBER(10)",
            "FLOAT",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-real-child-number-parent-is-accepted",
            "REAL",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-double-precision-child-number-parent-is-accepted",
            "DOUBLE PRECISION",
            "NUMBER(10,2)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-char-length-unit-difference-is-accepted",
            "CHAR(20 BYTE)",
            "CHAR(20 CHAR)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-nchar-child-char-parent-is-accepted",
            "NCHAR(20)",
            "CHAR(20 CHAR)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-varchar-child-varchar2-parent-is-accepted",
            "VARCHAR(10)",
            "VARCHAR2(10)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-nvarchar2-child-varchar2-parent-is-accepted",
            "NVARCHAR2(10)",
            "VARCHAR2(10)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-fixed-child-variable-parent-is-refused",
            "CHAR(20 CHAR)",
            "VARCHAR2(20 CHAR)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-variable-national-child-fixed-national-parent-is-refused",
            "NVARCHAR2(20)",
            "NCHAR(20)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-number-child-string-parent-is-refused",
            "NUMBER(10)",
            "NVARCHAR2(20)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-number-child-char-parent-is-refused",
            "NUMBER(10)",
            "CHAR(10 CHAR)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-char-child-number-parent-is-refused",
            "CHAR(10 CHAR)",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-varchar2-child-number-parent-is-refused",
            "VARCHAR2(20)",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-binary-double-child-number-parent-is-refused",
            "BINARY_DOUBLE",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-timestamp-precision-more-is-accepted",
            "TIMESTAMP(9)",
            "TIMESTAMP(6)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-timestamp-precision-less-is-accepted",
            "TIMESTAMP(3)",
            "TIMESTAMP(6)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-date-child-timestamp-parent-is-refused",
            "DATE",
            "TIMESTAMP(6)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-timestamp-child-date-parent-is-refused",
            "TIMESTAMP(6)",
            "DATE",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-local-time-zone-child-timestamp-parent-is-refused",
            "TIMESTAMP(6) WITH LOCAL TIME ZONE",
            "TIMESTAMP(6)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-timestamp-child-local-time-zone-parent-is-refused",
            "TIMESTAMP(6)",
            "TIMESTAMP(6) WITH LOCAL TIME ZONE",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-timestamp-child-varchar2-parent-is-refused",
            "TIMESTAMP(3)",
            "VARCHAR2(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-varchar2-child-timestamp-parent-is-refused",
            "VARCHAR2(10)",
            "TIMESTAMP(6)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-local-time-zone-precision-more-is-accepted",
            "TIMESTAMP(9) WITH LOCAL TIME ZONE",
            "TIMESTAMP(6) WITH LOCAL TIME ZONE",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-time-zone-child-timestamp-parent-is-refused",
            "TIMESTAMP(6) WITH TIME ZONE",
            "TIMESTAMP(6)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-time-zone-child-date-parent-is-refused",
            "TIMESTAMP(6) WITH TIME ZONE",
            "DATE",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-date-child-local-time-zone-parent-is-refused",
            "DATE",
            "TIMESTAMP(6) WITH LOCAL TIME ZONE",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-interval-day-precision-more-is-accepted",
            "INTERVAL DAY(3) TO SECOND(6)",
            "INTERVAL DAY(2) TO SECOND(6)",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-interval-year-precision-more-is-accepted",
            "INTERVAL YEAR(4) TO MONTH",
            "INTERVAL YEAR(2) TO MONTH",
            ForeignKeyTypeVerdict.Accepts
        ),
        (
            "oracle-interval-year-child-interval-day-parent-is-refused",
            "INTERVAL YEAR(2) TO MONTH",
            "INTERVAL DAY(2) TO SECOND(6)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-interval-day-child-number-parent-is-refused",
            "INTERVAL DAY(2) TO SECOND(6)",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-binary-float-child-binary-double-parent-is-refused",
            "BINARY_FLOAT",
            "BINARY_DOUBLE",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-binary-double-child-binary-float-parent-is-refused",
            "BINARY_DOUBLE",
            "BINARY_FLOAT",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-binary-float-child-number-parent-is-refused",
            "BINARY_FLOAT",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-number-child-binary-double-parent-is-refused",
            "NUMBER(10)",
            "BINARY_DOUBLE",
            ForeignKeyTypeVerdict.Refuses
        ),
        ("oracle-raw-length-more-is-accepted", "RAW(20)", "RAW(10)", ForeignKeyTypeVerdict.Accepts),
        (
            "oracle-raw-child-varchar2-parent-is-refused",
            "RAW(10)",
            "VARCHAR2(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-varchar2-child-raw-parent-is-refused",
            "VARCHAR2(10)",
            "RAW(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-char-child-raw-parent-is-refused",
            "CHAR(10 CHAR)",
            "RAW(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-date-child-varchar2-parent-is-refused",
            "DATE",
            "VARCHAR2(20)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-number-child-date-parent-is-refused",
            "NUMBER(10)",
            "DATE",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-date-child-number-parent-is-refused",
            "DATE",
            "NUMBER(10)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-rowid-child-urowid-parent-is-refused",
            "ROWID",
            "UROWID(4000)",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-urowid-child-rowid-parent-is-refused",
            "UROWID(4000)",
            "ROWID",
            ForeignKeyTypeVerdict.Refuses
        ),
        (
            "oracle-rowid-child-varchar2-parent-is-refused",
            "ROWID",
            "VARCHAR2(18)",
            ForeignKeyTypeVerdict.Refuses
        ),
    ];

    [Theory(
        DisplayName = "[Integration] 製品の宣言 IncompatibleForeignKeyTypeVerdict が、実測の答えを言い切り、測っていない系統と行の値で答えが変わる組を言い切らない"
    )]
    [MemberData(nameof(ProductDeclarationCases))]
    public void ProductDeclaration_FollowsMeasurementsAndLeavesUnmeasuredUnknown(
        ForeignKeyTypeVerdictCase c
    )
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(c.Dialect);

        capabilities
            .IncompatibleForeignKeyTypeVerdict(
                capabilities.NormalizeTypeNotation(c.Child),
                capabilities.NormalizeTypeNotation(c.Parent)
            )
            .Should()
            .Be(c.Verdict, c.Name);
    }

    /// <summary>
    /// <see cref="OracleVerdictCases"/> の行が使う Oracle の型の、宣言を確かめる系統（系統の名前 → 型の並び。並びの先頭が系統の代表）
    /// </summary>
    private static readonly IReadOnlyList<(string Family, string[] Types)> OracleVerdictFamilies =
    [
        (
            "number",
            ["NUMBER(10)", "NUMBER(12,2)", "NUMBER(10,2)", "FLOAT", "REAL", "DOUBLE PRECISION"]
        ),
        ("fixed-string", ["CHAR(10 CHAR)", "CHAR(20 BYTE)", "CHAR(20 CHAR)", "NCHAR(20)"]),
        (
            "variable-string",
            [
                "VARCHAR2(20)",
                "VARCHAR(10)",
                "VARCHAR2(10)",
                "VARCHAR2(18)",
                "VARCHAR2(20 CHAR)",
                "NVARCHAR2(10)",
                "NVARCHAR2(20)",
            ]
        ),
        ("date", ["DATE"]),
        ("timestamp", ["TIMESTAMP(6)", "TIMESTAMP(3)", "TIMESTAMP(9)"]),
        ("timestamp-tz", ["TIMESTAMP(6) WITH TIME ZONE"]),
        (
            "timestamp-ltz",
            ["TIMESTAMP(6) WITH LOCAL TIME ZONE", "TIMESTAMP(9) WITH LOCAL TIME ZONE"]
        ),
        ("interval-ym", ["INTERVAL YEAR(2) TO MONTH", "INTERVAL YEAR(4) TO MONTH"]),
        ("interval-ds", ["INTERVAL DAY(2) TO SECOND(6)", "INTERVAL DAY(3) TO SECOND(6)"]),
        ("binary-float", ["BINARY_FLOAT"]),
        ("binary-double", ["BINARY_DOUBLE"]),
        ("raw", ["RAW(10)", "RAW(20)"]),
        ("rowid", ["ROWID"]),
        ("urowid", ["UROWID(4000)"]),
    ];

    /// <summary>
    /// 製品の Oracle の宣言が言い切る系統の組（代表の型どうしで <see cref="ForeignKeyTypeVerdict.Unknown"/> でない答え）が、どれも
    /// 同じ系統の組・同じ答えの <see cref="OracleVerdictCases"/> の行（実 Oracle で毎回確かめ直す行）を持つことの表明
    /// </summary>
    /// <remarks>
    /// <para>
    /// 行から宣言への向きは <see cref="ProductDeclaration_FollowsMeasurementsAndLeavesUnmeasuredUnknown"/> が見る。この表明は宣言から行への向きで、
    /// 行の無い組を宣言が言い切ると赤になる（宣言の測った組の集合に、測っていない向きの組を足すと名指しされる）。
    /// </para>
    /// <para>
    /// 行が使う型が系統の表に無ければ赤にする（系統の表を行と一緒に直す）。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] 製品の Oracle の宣言 IncompatibleForeignKeyTypeVerdict が言い切る系統の組は、どれも実 Oracle で確かめ直す行を持つ"
    )]
    public void ProductOracleDeclaration_ClaimsOnlyPairsOfMeasuredRows()
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(DialectNames.Oracle);
        var familyOf = OracleVerdictFamilies
            .SelectMany(f => f.Types.Select(t => (Type: t, f.Family)))
            .ToDictionary(x => x.Type, x => x.Family, StringComparer.Ordinal);
        var problems = new List<string>();
        var measured = new HashSet<(string Child, string Parent, ForeignKeyTypeVerdict Verdict)>();

        foreach (var row in OracleVerdictCases)
        {
            if (
                !familyOf.TryGetValue(row.Child, out var child)
                || !familyOf.TryGetValue(row.Parent, out var parent)
            )
            {
                problems.Add($"{row.Name}: type missing from OracleVerdictFamilies");
                continue;
            }

            measured.Add((child, parent, row.Verdict));
        }

        foreach (var (childFamily, childTypes) in OracleVerdictFamilies)
        {
            foreach (var (parentFamily, parentTypes) in OracleVerdictFamilies)
            {
                var verdict = capabilities.IncompatibleForeignKeyTypeVerdict(
                    capabilities.NormalizeTypeNotation(childTypes[0]),
                    capabilities.NormalizeTypeNotation(parentTypes[0])
                );

                if (
                    verdict != ForeignKeyTypeVerdict.Unknown
                    && !measured.Contains((childFamily, parentFamily, verdict))
                )
                {
                    problems.Add(
                        $"{childFamily} -> {parentFamily}: declared {verdict} without a measured row"
                    );
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>前寄せの規則 M2 の自己検査の 1 行</summary>
    /// <param name="Name">行の名前</param>
    /// <param name="Steps">文の並び（key＝一意制約を外す・fk＝それを参照する外部キーを外す）</param>
    /// <param name="MovedFirst">先頭へ移した文の数</param>
    /// <param name="Violates">M2 の違反になるか</param>
    public sealed record MoveFirstPrerequisiteCase(
        string Name,
        string[] Steps,
        int MovedFirst,
        bool Violates
    )
    {
        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>前寄せの規則 M2 の自己検査の行（移した文の前提が計画に在るか・置いていくか・一緒に移すか）</summary>
    public static TheoryData<MoveFirstPrerequisiteCase> MoveFirstPrerequisiteCases =>
        new(
            new MoveFirstPrerequisiteCase("prerequisite-left-behind", ["key", "fk"], 1, true),
            new MoveFirstPrerequisiteCase("prerequisite-moved-together", ["fk", "key"], 2, false),
            // 元の並びでも断られる文の前寄せは、前寄せが作った失敗ではない
            new MoveFirstPrerequisiteCase("no-prerequisite-in-plan", ["key"], 1, false),
            // 前寄せの無い計画の失敗は、R1 の予言だけが見る
            new MoveFirstPrerequisiteCase("not-moved-first", ["key", "fk"], 0, false)
        );

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 M2: 前寄せした文が、置いていった前提の文のせいで断られるときだけ違反"
    )]
    [MemberData(nameof(MoveFirstPrerequisiteCases))]
    public void MovedFirstStatement_MustNotOvertakeItsPrerequisite(MoveFirstPrerequisiteCase c)
    {
        var live = new ExpectationSchema();
        live.Table("mp", ExpectationSchema.Pk("id", "int"), ExpectationSchema.NotNull("k", "int"));
        live.Unique("mp", "uq_mp", "k");
        live.Table("mc", ExpectationSchema.Pk("id", "int"), ExpectationSchema.NotNull("k", "int"));
        live.Fk("mp", "mc", "fk_mc", ("k", "k"));
        var origin = new ImplicitOrigin(ImplicitStepReason.ForeignKeyRebuild, "M2 self-check");

        var verdict = SyncPlanStaticRules.Evaluate(
            DialectNames.MySql,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            [],
            new SyncPlan
            {
                Steps =
                [
                    .. c.Steps.Select(step =>
                        step == "key"
                            ? (SyncStep)
                                new DropUniqueConstraintStep(origin, "mp", "uq_mp", ["k"], false)
                            : new DropForeignKeyStep(
                                origin,
                                "mc",
                                "mp",
                                "fk_mc",
                                [new ForeignKeyColumnNamePair("k", "k")],
                                ForeignKeyReferentialAction.NoAction,
                                ForeignKeyReferentialAction.NoAction
                            )
                    ),
                ],
                MovedFirstCount = c.MovedFirst,
            },
            SyncPlanExpectationCapabilities.Get(DialectNames.MySql)
        );

        verdict
            .Violations.Any(v =>
                v.StartsWith(SyncPlanStaticRules.M2Prefix, StringComparison.Ordinal)
            )
            .Should()
            .Be(c.Violates, $"{c.Name}: {string.Join(" / ", verdict.Violations)}");
    }

    /// <summary>知らせで受け入れる失敗の自己検査の 1 行</summary>
    /// <param name="Name">行の名前</param>
    /// <param name="FailsByData">断られる文が、データで断られるか（偽は、外部キーが使うキーの削除＝データに依らず必ず断られる文）</param>
    /// <param name="Noticed">先に外す外部キーを、流す前の知らせが名指しするか</param>
    /// <param name="Unpredicted">「失敗を予告する警告が無い」の違反になるか</param>
    /// <param name="LosesConstraint">D9（断られる文より前で外す制約が消えたまま残る）の違反になるか</param>
    public sealed record NoticedFailureCase(
        string Name,
        bool FailsByData,
        bool Noticed,
        bool Unpredicted,
        bool LosesConstraint
    )
    {
        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>知らせで受け入れる失敗の自己検査の行（断られ方 × 知らせの有無の全部）</summary>
    public static TheoryData<NoticedFailureCase> NoticedFailureCases =>
        new(
            new NoticedFailureCase("certain-with-notice", false, true, true, true),
            new NoticedFailureCase("certain-without-notice", false, false, true, true),
            new NoticedFailureCase("data-with-notice", true, true, false, false),
            new NoticedFailureCase("data-without-notice", true, false, false, true)
        );

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 D9: 流す前の知らせで足りるのはデータで断られる文だけで、必ず断られる文は知らせがあっても違反"
    )]
    [MemberData(nameof(NoticedFailureCases))]
    public void DetachNotice_ExcusesOnlyDataFailures(NoticedFailureCase c)
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(DialectNames.MySql);
        var live = new ExpectationSchema();
        live.Table("np", ExpectationSchema.Pk("id", "int"), ExpectationSchema.NotNull("k", "int"));
        live.Unique("np", "uq_np", "k");
        live.Table(
            "nc",
            ExpectationSchema.Pk("id", "int"),
            ExpectationSchema.NotNull("a", "int"),
            ExpectationSchema.NotNull("k", "int")
        );
        live.Fk("np", "nc", "fk_first", ("id", "a"));
        live.Fk("np", "nc", "fk_key", ("k", "k"));
        var origin = new ImplicitOrigin(
            ImplicitStepReason.ForeignKeyRebuild,
            "D9 notice self-check"
        );
        SyncStep failing = c.FailsByData
            ? new AddUniqueConstraintStep(origin, "nc", "uq_nc", ["a"])
            : new DropUniqueConstraintStep(origin, "np", "uq_np", ["k"], false);

        var verdict = SyncPlanStaticRules.Evaluate(
            DialectNames.MySql,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            [],
            new SyncPlan
            {
                Steps =
                [
                    new DropForeignKeyStep(
                        origin,
                        "nc",
                        "np",
                        "fk_first",
                        [new ForeignKeyColumnNamePair("id", "a")],
                        ForeignKeyReferentialAction.NoAction,
                        ForeignKeyReferentialAction.NoAction
                    ),
                    failing,
                    new AddForeignKeyStep(
                        origin,
                        "nc",
                        "np",
                        "fk_first",
                        [new ForeignKeyColumnNamePair("id", "a")],
                        ForeignKeyReferentialAction.NoAction,
                        ForeignKeyReferentialAction.NoAction
                    ),
                ],
            },
            capabilities,
            dataFailures: c.FailsByData
                ? [new FuzzDataFailure(FuzzDataFailureKind.AddUniqueConstraint, "nc", "uq_nc")]
                : [],
            notices: c.Noticed
                ?
                [
                    new PlannedConstraintDrop(
                        SchemaConstraints
                            .Of(
                                SyncDetachNoticeText.ImportOf(
                                    DialectNames.MySql,
                                    live.Entities,
                                    live.Relationships
                                ),
                                capabilities
                            )
                            .Single(constraint => constraint.Name == "fk_first"),
                        PlannedConstraintDropKind.Readded,
                        null
                    ),
                ]
                : []
        );

        verdict.PredictedFailure.Should().NotBeNull(c.Name);
        verdict
            .Violations.Any(v => v.Contains("nothing explains", StringComparison.Ordinal))
            .Should()
            .Be(c.Unpredicted, $"{c.Name}: {string.Join(" / ", verdict.Violations)}");
        verdict
            .Violations.Any(v =>
                v.StartsWith("static D9: FK nc.fk_first ", StringComparison.Ordinal)
            )
            .Should()
            .Be(c.LosesConstraint, $"{c.Name}: {string.Join(" / ", verdict.Violations)}");
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 D9: 主キーの付与がデータで断られるとき、違反になるのは DB に主キーが在った表だけ"
    )]
    [InlineData(true)]
    [InlineData(false)]
    public void RefusedPrimaryKeyAddition_LosesOnlyAnExistingPrimaryKey(bool hasPrimaryKey)
    {
        var live = new ExpectationSchema();
        live.Table(
            "nk",
            hasPrimaryKey
                ? ExpectationSchema.Pk("id", "int")
                : ExpectationSchema.NotNull("id", "int"),
            ExpectationSchema.NotNull("a", "int")
        );
        var origin = new ImplicitOrigin(
            ImplicitStepReason.PrimaryKeyRebuild,
            "D9 primary key self-check"
        );

        // 主キーの変更は、主キーの無い表でも解除の文を持つ。流す前の知らせは渡さない
        var verdict = SyncPlanStaticRules.Evaluate(
            DialectNames.MySql,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            [],
            new SyncPlan
            {
                Steps =
                [
                    new DropPrimaryKeyStep(origin, "nk"),
                    new AddPrimaryKeyStep(origin, "nk", null, ["a"]),
                ],
            },
            SyncPlanExpectationCapabilities.Get(DialectNames.MySql),
            dataFailures:
            [
                new FuzzDataFailure(FuzzDataFailureKind.AddPrimaryKey, "nk", "PK_nk", "a"),
            ]
        );

        verdict.PredictedFailure.Should().NotBeNull();
        verdict
            .Violations.Any(v => v.StartsWith("static D9: PK nk ", StringComparison.Ordinal))
            .Should()
            .Be(hasPrimaryKey, string.Join(" / ", verdict.Violations));
    }

    /// <summary>D9 の並びの自己検査の 1 行（方言・付け直しの段の並び・違反の有無）</summary>
    public sealed record ReAddOrderCase(string Name, string Dialect, string[] Tiers, bool Violates)
    {
        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>
    /// D9 の並び（3 段）の自己検査の行。段の記号は、t0＝そのまま付け直す（fk_t0）・t1＝ON DELETE だけを変える（fk_t1）・t1u＝ON UPDATE だけを
    /// 変える（fk_t1u）・t2p＝親の表を変える（fk_t2p）・t2c＝列の組を変える（fk_t2c）。外す文を全部先に並べ、付ける文を記号の順に並べる
    /// </summary>
    public static TheoryData<ReAddOrderCase> ReAddOrderCases() =>
        new(
            new ReAddOrderCase("tiers-in-order", DialectNames.MySql, ["t0", "t1", "t2p"], false),
            new ReAddOrderCase(
                "unchanged-after-action-only",
                DialectNames.MySql,
                ["t1", "t0", "t2p"],
                true
            ),
            new ReAddOrderCase(
                "action-only-after-parent-change",
                DialectNames.MySql,
                ["t0", "t2p", "t1"],
                true
            ),
            new ReAddOrderCase(
                "unchanged-after-parent-change",
                DialectNames.MySql,
                ["t2p", "t0"],
                true
            ),
            new ReAddOrderCase(
                "unchanged-after-column-pairs-change",
                DialectNames.MySql,
                ["t2c", "t0"],
                true
            ),
            new ReAddOrderCase(
                "on-update-only-after-parent-change",
                DialectNames.MySql,
                ["t2p", "t1u"],
                true
            ),
            new ReAddOrderCase(
                "parent-change-after-action-only",
                DialectNames.MySql,
                ["t1", "t1u", "t2p", "t2c"],
                false
            ),
            // Oracle は ON UPDATE を持たないので、ON UPDATE だけの違いは実効値で畳んで段 0（そのまま）に数える
            new ReAddOrderCase(
                "oracle-on-update-only-folds-to-unchanged",
                DialectNames.Oracle,
                ["t1u", "t0", "t2p"],
                false
            ),
            new ReAddOrderCase(
                "oracle-unchanged-after-action-only",
                DialectNames.Oracle,
                ["t1", "t0"],
                true
            ),
            // トランザクションの方言は並びを見ない
            new ReAddOrderCase(
                "transactional-dialect-is-not-judged",
                DialectNames.PostgreSql,
                ["t2p", "t1", "t0"],
                false
            )
        );

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 D9 の並び: 付け直しの段（そのまま・参照アクションだけ・親か列の組）の小さいものが後ろにあれば違反"
    )]
    [MemberData(nameof(ReAddOrderCases))]
    public void ReAddOrderTiers_FollowThreeTiers(ReAddOrderCase c)
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(c.Dialect);
        var live = new ExpectationSchema();
        live.Table("op", ExpectationSchema.Pk("id", "int"));
        live.Table("op2", ExpectationSchema.Pk("id", "int"));
        live.Table(
            "oc",
            ExpectationSchema.Pk("id", "int"),
            ExpectationSchema.Nullable("a", "int"),
            ExpectationSchema.Nullable("b", "int"),
            ExpectationSchema.Nullable("c", "int"),
            ExpectationSchema.Nullable("d", "int"),
            ExpectationSchema.Nullable("e", "int"),
            ExpectationSchema.Nullable("e2", "int")
        );

        var columns = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["t0"] = "a",
            ["t1"] = "b",
            ["t1u"] = "c",
            ["t2p"] = "d",
            ["t2c"] = "e",
        };
        var steps = new List<SyncStep>();

        foreach (var tier in c.Tiers)
        {
            live.Fk("op", "oc", $"fk_{tier}", ("id", columns[tier]));
            steps.Add(
                new DropForeignKeyStep(
                    Origin(),
                    "oc",
                    "op",
                    $"fk_{tier}",
                    [new ForeignKeyColumnNamePair("id", columns[tier])],
                    ForeignKeyReferentialAction.NoAction,
                    ForeignKeyReferentialAction.NoAction
                )
            );
        }

        foreach (var tier in c.Tiers)
        {
            steps.Add(
                new AddForeignKeyStep(
                    Origin(),
                    "oc",
                    tier == "t2p" ? "op2" : "op",
                    $"fk_{tier}",
                    [new ForeignKeyColumnNamePair("id", tier == "t2c" ? "e2" : columns[tier])],
                    tier == "t1"
                        ? ForeignKeyReferentialAction.Cascade
                        : ForeignKeyReferentialAction.NoAction,
                    tier == "t1u"
                        ? ForeignKeyReferentialAction.Cascade
                        : ForeignKeyReferentialAction.NoAction
                )
            );
        }

        var verdict = SyncPlanStaticRules.Evaluate(
            c.Dialect,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            [],
            new SyncPlan { Steps = steps },
            capabilities
        );
        var orderViolations = verdict
            .Violations.Where(v =>
                v.StartsWith(SyncPlanStaticRules.D9OrderPrefix, StringComparison.Ordinal)
            )
            .ToList();

        (orderViolations.Count > 0)
            .Should()
            .Be(c.Violates, $"{c.Name}: {string.Join(" / ", orderViolations)}");

        static StepOrigin Origin() =>
            new ImplicitOrigin(ImplicitStepReason.ForeignKeyRebuild, "D9 order self-check");
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 Q1: 修飾の無い表の名前を書く文だけを違反にする（DB にある表・同期が作る表）"
    )]
    [InlineData("alter", "sqlserver", "ALTER TABLE [t] ADD [c] int NULL;", true)]
    [InlineData("alter-qualified", "sqlserver", "ALTER TABLE [dbo].[t] ADD [c] int NULL;", false)]
    [InlineData("drop", "sqlserver", "DROP TABLE [t];", true)]
    [InlineData(
        "references",
        "sqlserver",
        "ALTER TABLE [new] ADD CONSTRAINT [fk] FOREIGN KEY ([a]) REFERENCES [t] ([id]);",
        true
    )]
    [InlineData("object-id", "sqlserver", "WHERE c.object_id = OBJECT_ID(N'[t]')", true)]
    [InlineData("dynamic", "sqlserver", "SET @sql = N'ALTER TABLE [t] DROP CONSTRAINT '", true)]
    [InlineData("unknown-form", "sqlserver", "TRUNCATE TABLE [t];", true)]
    [InlineData(
        "description",
        "sqlserver",
        "@level0type=N'SCHEMA', @level0name=@default_schema, @level1type=N'TABLE',  @level1name=N't'",
        true
    )]
    [InlineData(
        "description-qualified",
        "sqlserver",
        "@level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE',  @level1name=N't'",
        false
    )]
    // 表と同じ名前の列・制約は、表を指さない
    [InlineData(
        "same-name-columns",
        "sqlserver",
        "ALTER TABLE [dbo].[u] ADD [t] int NULL;\nALTER TABLE [dbo].[u] DROP COLUMN [t];\nALTER TABLE [dbo].[u] ADD CONSTRAINT [t] UNIQUE ([t]);\nALTER TABLE [dbo].[u] ADD CONSTRAINT [k] UNIQUE ([a], [t]);\nCREATE TABLE [dbo].[new] (\n    [t] int NULL\n);",
        false
    )]
    [InlineData("comment-table", "postgresql", "COMMENT ON TABLE \"t\" IS NULL;", true)]
    [InlineData("comment-column", "postgresql", "COMMENT ON COLUMN \"t\".\"c\" IS NULL;", true)]
    [InlineData(
        "comment-column-qualified",
        "postgresql",
        "COMMENT ON COLUMN \"public\".\"t\".\"t\" IS NULL;",
        false
    )]
    [InlineData("regclass", "postgresql", "con.conrelid = to_regclass('\"t\"')", true)]
    [InlineData(
        "alter-column-named-t",
        "postgresql",
        "ALTER TABLE \"public\".\"u\" ALTER COLUMN \"t\" TYPE integer USING \"t\"::integer;",
        false
    )]
    // 同期が作る表
    [InlineData(
        "create-table",
        "sqlserver",
        "CREATE TABLE [new] (\n    [id] int NOT NULL\n);",
        true
    )]
    [InlineData(
        "create-table-qualified",
        "sqlserver",
        "CREATE TABLE [dbo].[new] (\n    [new] int NOT NULL\n);\nALTER TABLE [dbo].[new] ADD CONSTRAINT [k] UNIQUE ([new]);",
        false
    )]
    [InlineData(
        "created-table-as-child",
        "postgresql",
        "ALTER TABLE \"new\" ADD CONSTRAINT \"k\" FOREIGN KEY (\"a\") REFERENCES \"public\".\"t\" (\"id\");",
        true
    )]
    [InlineData(
        "created-table-as-parent",
        "postgresql",
        "ALTER TABLE \"public\".\"t\" ADD CONSTRAINT \"k\" FOREIGN KEY (\"a\") REFERENCES \"new\" (\"id\");",
        true
    )]
    [InlineData(
        "created-table-description",
        "sqlserver",
        "@level0type=N'SCHEMA', @level0name=@default_schema, @level1type=N'TABLE',  @level1name=N'new'",
        true
    )]
    [InlineData(
        "created-table-in-named-schema",
        "sqlserver",
        "CREATE TABLE [app].[new2] (\n    [id] int NOT NULL\n);",
        false
    )]
    // スキーマの名前を図が持たない方言は見ない
    [InlineData("oracle-alter", "oracle", "ALTER TABLE \"t\" ADD (\"c\" NUMBER);", false)]
    // 図がスキーマの名前を持つときは、方言の既定のスキーマで修飾した文も違反になる
    [InlineData(
        "table-schema",
        "sqlserver",
        "ALTER TABLE [sales].[t] ADD [c] int NULL;",
        false,
        "sales"
    )]
    [InlineData(
        "table-schema-unqualified",
        "sqlserver",
        "ALTER TABLE [t] ADD [c] int NULL;",
        true,
        "sales"
    )]
    [InlineData(
        "table-schema-default",
        "sqlserver",
        "ALTER TABLE [dbo].[t] ADD [c] int NULL;",
        true,
        "sales"
    )]
    [InlineData(
        "table-schema-default-regclass",
        "postgresql",
        "con.conrelid = to_regclass('\"public\".\"t\"')",
        true,
        "sales"
    )]
    [InlineData(
        "table-schema-default-description",
        "sqlserver",
        "@level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE',  @level1name=N't'",
        true,
        "sales"
    )]
    public void UnqualifiedTableReference_IsReportedOnlyForTables(
        string name,
        string dialect,
        string script,
        bool violates,
        string? tableSchema = null
    )
    {
        var live = new ExpectationSchema();
        live.Table("t", ExpectationSchema.Pk("id", "int"));
        live.Table("app.t2", ExpectationSchema.Pk("id", "int"));

        SyncPlanTableQualification
            .Problems(dialect, script, live.Entities, ["new", "app.new2"], tableSchema)
            .Any()
            .Should()
            .Be(violates, name);
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 R9: Oracle で一意制約の追加を予言するのは、残る一意制約か主キーと同じ列の並びのときだけ（測った事実）"
    )]
    // 2026-11-29 の実測（Oracle 23）：UNIQUE (a, b) と UNIQUE (b, a) は両方持て、同じ並びの 2 つ目は ORA-02261
    [InlineData("oracle-unique-same-order-is-predicted", "oracle", "unique", "a,b", true)]
    [InlineData("oracle-unique-reordered-is-not-predicted", "oracle", "unique", "b,a", false)]
    [InlineData("oracle-unique-other-columns-is-not-predicted", "oracle", "unique", "a", false)]
    // 2026-11-30 の実測（Oracle 23）：主キー (a, b) と一意制約 (b, a) は両方持て（どちらの順で作っても受ける）、同じ並びの一意制約は ORA-02261
    [InlineData("oracle-primary-key-same-order-is-predicted", "oracle", "pk", "a,b", true)]
    [InlineData("oracle-primary-key-reordered-is-not-predicted", "oracle", "pk", "b,a", false)]
    // 同じ列の並びの一意制約を 2 つ持てる方言は予言しない
    [InlineData(
        "postgresql-unique-same-order-is-not-predicted",
        "postgresql",
        "unique",
        "a,b",
        false
    )]
    public void SameColumnKey_PredictsOnlySameOrderKey(
        string name,
        string dialect,
        string existing,
        string addedColumns,
        bool predicted
    )
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(dialect);
        var live = new ExpectationSchema();

        if (existing == "pk")
        {
            live.Table(
                "tw",
                ExpectationSchema.Pk("a", "int"),
                ExpectationSchema.Pk("b", "int"),
                ExpectationSchema.Nullable("c", "int")
            );
        }
        else
        {
            live.Table(
                "tw",
                ExpectationSchema.Pk("id", "int"),
                ExpectationSchema.Nullable("a", "int"),
                ExpectationSchema.Nullable("b", "int")
            );
            live.Unique("tw", "uq_tw_ab", "a", "b");
        }

        var verdict = SyncPlanStaticRules.Evaluate(
            dialect,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            [],
            new SyncPlan
            {
                Steps =
                [
                    new AddUniqueConstraintStep(
                        new ImplicitOrigin(
                            ImplicitStepReason.UniqueConstraintRebuild,
                            "R9 self-check"
                        ),
                        "tw",
                        "uq_tw_new",
                        addedColumns.Split(',')
                    ),
                ],
            },
            capabilities
        );

        (verdict.PredictedFailure?.Contains("R9:", StringComparison.Ordinal) ?? false)
            .Should()
            .Be(predicted, $"{name}: {verdict.PredictedFailure}");
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 U1: 列の変更の文は、選んだ項目が述べた型・NULL 許容と主キーの NOT NULL 化のほかに列を変えない"
    )]
    // 夜間 46325350292 の MySQL の実 DB の種 1338 の形：計算列の型の変更の項目の列が図の主キーの印を持ち、文が NOT NULL を書く
    [InlineData("computed-type-change-column-keeping-key-mark-is-a-violation", true)]
    [InlineData("computed-type-change-column-with-live-marks-is-not", false)]
    // 計算列でない列の NULL 許容化は、選んだ列の変更が述べる
    [InlineData("stated-not-null-change-is-not", false)]
    [InlineData("stated-not-null-change-excluded-by-plan-is-a-violation", true)]
    // 主キーの変更の NOT NULL 化は、選んだ主キーの変更が述べる
    [InlineData("primary-key-not-null-of-selected-key-change-is-not", false)]
    [InlineData("primary-key-not-null-of-excluded-key-change-is-a-violation", true)]
    // 型の変更は、選んだ列の変更が述べる型だけ
    [InlineData("stated-type-change-is-not", false)]
    [InlineData("unstated-type-change-is-a-violation", true)]
    public void UnselectedColumnChanges_FollowSelectedItems(string shape, bool violation)
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(DialectNames.MySql);
        var live = new ExpectationSchema();
        live.Table(
            "tc",
            ExpectationSchema.Pk("id", "int"),
            ExpectationSchema.Nullable("v", "int"),
            ExpectationSchema.Nullable("calc", "int")
        );
        var liveCalc = live.Col("tc", "calc");
        liveCalc.IsComputed = true;
        var liveV = live.Col("tc", "v");
        var target = new ExpectationSchema();
        target.Table(
            "tc",
            ExpectationSchema.Pk("id", "int"),
            ExpectationSchema.Nullable("v", "int"),
            ExpectationSchema.Nullable("calc", "int")
        );
        var targetEntity = target.Entities.Single();
        List<SchemaDiffItem> selected = [];
        List<SchemaDiffItem> excluded = [];
        List<SyncStep> steps = [];

        SchemaDiffItem AlterItem(Column column, Column old) =>
            new()
            {
                Kind = SchemaDiffKind.AlterColumn,
                TableName = "tc",
                ColumnName = column.Name,
                Entity = targetEntity,
                Column = column,
                OldColumn = old,
                Description = shape,
            };

        SchemaDiffItem KeyItem()
        {
            target.Col("tc", "v").IsPrimaryKey = true;
            target.PrimaryKeyOrder("tc", "id", "v");
            return new SchemaDiffItem
            {
                Kind = SchemaDiffKind.AlterPrimaryKey,
                TableName = "tc",
                Entity = targetEntity,
                Description = shape,
            };
        }

        switch (shape)
        {
            case "computed-type-change-column-keeping-key-mark-is-a-violation":
            case "computed-type-change-column-with-live-marks-is-not":
            {
                var column = target.Col("tc", "calc").Clone(preserveId: true);
                column.DataType = "bigint";
                column.IsComputed = true;
                column.IsPrimaryKey = shape.Contains("keeping", StringComparison.Ordinal);
                var item = AlterItem(column, liveCalc);
                selected.Add(item);
                steps.Add(new AlterColumnStep(new SelectedOrigin(item), "tc", column, liveCalc));
                break;
            }
            case "stated-not-null-change-is-not":
            case "stated-not-null-change-excluded-by-plan-is-a-violation":
            {
                var column = target.Col("tc", "v");
                column.IsNullable = false;
                var item = AlterItem(column, liveV);
                selected.Add(item);

                if (shape.Contains("excluded", StringComparison.Ordinal))
                {
                    excluded.Add(item);
                }

                steps.Add(new AlterColumnStep(new SelectedOrigin(item), "tc", column, liveV));
                break;
            }
            case "primary-key-not-null-of-selected-key-change-is-not":
            case "primary-key-not-null-of-excluded-key-change-is-a-violation":
            {
                var key = KeyItem();
                selected.Add(key);

                if (shape.Contains("excluded", StringComparison.Ordinal))
                {
                    excluded.Add(key);
                }

                var column = liveV.Clone(preserveId: true);
                column.IsNullable = false;
                steps.Add(
                    new AlterColumnStep(
                        new ImplicitOrigin(ImplicitStepReason.PrimaryKeyColumnNotNull, shape),
                        "tc",
                        column,
                        liveV
                    )
                );
                break;
            }
            case "stated-type-change-is-not":
            case "unstated-type-change-is-a-violation":
            {
                var column = target.Col("tc", "v");
                column.DataType = "bigint";
                var item = AlterItem(column, liveV);

                if (shape.StartsWith("stated", StringComparison.Ordinal))
                {
                    selected.Add(item);
                }

                steps.Add(new AlterColumnStep(new SelectedOrigin(item), "tc", column, liveV));
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, null);
        }

        var verdict = SyncPlanStaticRules.Evaluate(
            DialectNames.MySql,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            selected,
            new SyncPlan { Steps = steps, ExcludedItems = excluded },
            capabilities
        );

        verdict
            .Violations.Any(v =>
                v.StartsWith(SyncPlanStaticRules.U1Prefix, StringComparison.Ordinal)
            )
            .Should()
            .Be(violation, $"{shape}: {string.Join(" / ", verdict.Violations)}");
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 W4: 同じ名前で外した一意制約が 2 つあっても、どれかが残る一意制約と同じ列の並びのときだけ違反にしない"
    )]
    [InlineData("n:v,w>v,w,x + n:v,w", false)]
    [InlineData("n:v,w + n:v,x", false)]
    // 列の集合が同じでも、並びが違えば DB は別の制約として持てる
    [InlineData("n:v,w>v,w,x + n:w,v", true)]
    // 作り直しだけ・列の集合が違う追加・名前が違う追加は、外しすぎ
    [InlineData("n:v,w>v,w,x", true)]
    [InlineData("n:v,w>v,w,x + n:v,x", true)]
    [InlineData("n:v,w>v,w,x + m:v,w", true)]
    public void SameNameUniqueExclusions_AreJudgedByColumns(string excluded, bool violation)
    {
        var live = new ExpectationSchema();
        live.Table(
            "t",
            ExpectationSchema.Pk("id", "NUMBER(10)"),
            ExpectationSchema.NotNull("v", "NUMBER(10)"),
            ExpectationSchema.NotNull("w", "NUMBER(10)"),
            ExpectationSchema.NotNull("x", "NUMBER(10)")
        );
        live.Unique("t", "n", "v", "w");

        static SchemaDiffItem Unique(
            SchemaDiffKind kind,
            string name,
            string columns,
            SchemaDiffItem? replaced = null
        ) =>
            new()
            {
                Kind = kind,
                TableName = "t",
                UniqueConstraintName = name,
                UniqueConstraintColumns = columns.Split(','),
                ReplacedUniqueConstraint = replaced,
                Description = $"{kind} {name} ({columns})",
            };

        // 「名前:列」は追加、「名前:DB の列>新しい列」は作り直し
        static SchemaDiffItem Item(string text)
        {
            var (name, columns) = (text.Split(':')[0], text.Split(':')[1].Split('>'));

            return columns.Length == 1
                ? Unique(SchemaDiffKind.AddUniqueConstraint, name, columns[0])
                : Unique(
                    SchemaDiffKind.AlterUniqueConstraint,
                    name,
                    columns[1],
                    Unique(SchemaDiffKind.DropUniqueConstraint, name, columns[0])
                );
        }

        SchemaDiffItem[] items = [.. excluded.Split(" + ").Select(Item)];
        var verdict = SyncPlanStaticRules.Evaluate(
            DialectNames.Oracle,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            items,
            new SyncPlan
            {
                Steps = [],
                ExcludedItems = items,
                Warnings =
                [
                    new SyncPlanWarning(
                        SyncPlanWarningKind.SelectedItemRequiresUnselectedItem,
                        "t",
                        "n (n)"
                    ),
                ],
            },
            SyncPlanExpectationCapabilities.Get(DialectNames.Oracle)
        );

        verdict
            .Violations.Any(v =>
                v.StartsWith(SyncPlanStaticRules.W4Prefix, StringComparison.Ordinal)
            )
            .Should()
            .Be(violation, $"{excluded}: {string.Join(" / ", verdict.Violations)}");
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 W1: 作り直しと同じ名前の型の食い違いの警告は、作り直しの新しい組か、計画が外して DB に残る古い組が食い違うときだけ正しい"
    )]
    // 計画が外した作り直し：DB に残る古い組（c.w → p2.id）か、新しい組（c.v → p.id）のどちらかが食い違えば正しい
    [InlineData("excluded", "w", false)]
    [InlineData("excluded", "v", false)]
    // どちらの組も食い違わない名指しは、外した作り直しでも偽の警告
    [InlineData("excluded", "x", true)]
    // 計画に残る作り直しは古い組を DB に残さないので、古い組だけの食い違いは偽の警告
    [InlineData("kept", "w", true)]
    [InlineData("kept", "v", false)]
    public void SpuriousTypeMismatchWarnings_JudgeBothSidesOnlyOfExcludedAlters(
        string alter,
        string changedColumn,
        bool violation
    )
    {
        var capabilities = SyncPlanExpectationCapabilities.Get(DialectNames.Oracle);

        static ExpectationSchema Schema()
        {
            var schema = new ExpectationSchema();
            schema.Table("p", ExpectationSchema.Pk("id", "NUMBER(10)"));
            schema.Table("p2", ExpectationSchema.Pk("id", "NUMBER(10)"));
            schema.Table(
                "c",
                ExpectationSchema.Pk("id", "NUMBER(10)"),
                ExpectationSchema.Nullable("v", "NUMBER(10)"),
                ExpectationSchema.Nullable("w", "NUMBER(10)"),
                ExpectationSchema.Nullable("x", "NUMBER(10)")
            );

            return schema;
        }

        var live = Schema();
        live.Fk("p2", "c", "fk_b", ("id", "w"));
        var target = Schema();
        target.Fk("p", "c", "fk_b", ("id", "v"));
        target.Col("c", changedColumn).DataType = "VARCHAR2(10)";
        var items = new SchemaDiffService()
            .Compute(
                live.Entities,
                live.Relationships,
                target.Entities,
                target.Relationships,
                capabilities,
                live.AutoIncrementColumns
            )
            .Items;
        var foreignKey = items.Single(i => i.Kind == SchemaDiffKind.AlterForeignKey);
        var column = items.Single(i => i.Kind == SchemaDiffKind.AlterColumn);
        var verdict = SyncPlanStaticRules.Evaluate(
            DialectNames.Oracle,
            tableSchema: null,
            live.Entities,
            live.Relationships,
            [foreignKey, column],
            new SyncPlan
            {
                Steps =
                [
                    new AlterColumnStep(
                        new SelectedOrigin(column),
                        "c",
                        column.Column!,
                        column.OldColumn!
                    ),
                ],
                ExcludedItems = alter == "excluded" ? [foreignKey] : [],
                Warnings =
                [
                    new SyncPlanWarning(
                        SyncPlanWarningKind.ForeignKeyColumnTypeMismatch,
                        "c",
                        "fk_b"
                    ),
                ],
            },
            capabilities
        );

        verdict
            .Violations.Any(v =>
                v.StartsWith(SyncPlanStaticRules.W1Prefix, StringComparison.Ordinal)
            )
            .Should()
            .Be(violation, $"{alter} {changedColumn}: {string.Join(" / ", verdict.Violations)}");
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 R2: 外し直しの方言の DB が外部キーを張ったまま受ける列の型の変更だけを予言から外す（測った事実）"
    )]
    // MySQL：可変長の型を伸ばし、長さの頭のバイト数が変わらない変更だけを受ける（utf8mb4 は 1 文字 4 バイト）
    [InlineData(
        "mysql-varchar-widened-within-one-byte-prefix",
        "mysql",
        "varchar(20)",
        "varchar(30)",
        true
    )]
    [InlineData(
        "mysql-varchar-widened-to-last-one-byte-prefix",
        "mysql",
        "varchar(20)",
        "varchar(63)",
        true
    )]
    [InlineData(
        "mysql-varchar-widened-across-prefix",
        "mysql",
        "varchar(20)",
        "varchar(64)",
        false
    )]
    [InlineData(
        "mysql-varchar-widened-within-two-byte-prefix",
        "mysql",
        "varchar(100)",
        "varchar(200)",
        true
    )]
    [InlineData(
        "mysql-varbinary-widened-by-bytes",
        "mysql",
        "varbinary(20)",
        "varbinary(30)",
        true
    )]
    [InlineData("mysql-varchar-shortened", "mysql", "varchar(20)", "varchar(10)", false)]
    [InlineData("mysql-char-widened", "mysql", "char(20)", "char(30)", false)]
    [InlineData("mysql-binary-widened", "mysql", "binary(20)", "binary(30)", false)]
    [InlineData("mysql-varchar-to-char", "mysql", "varchar(20)", "char(20)", false)]
    [InlineData("mysql-integer-widened", "mysql", "int", "bigint", false)]
    [InlineData(
        "mysql-varchar-widened-within-two-byte-prefix-band",
        "mysql",
        "varchar(64)",
        "varchar(100)",
        true
    )]
    [InlineData(
        "mysql-latin1-widened-by-bytes",
        "mysql",
        "varchar(40) CHARACTER SET latin1",
        "varchar(70)",
        true
    )]
    [InlineData(
        "mysql-latin1-widened-across-prefix",
        "mysql",
        "varchar(200) CHARACTER SET latin1",
        "varchar(300)",
        false
    )]
    [InlineData(
        "mysql-latin1-to-utf8mb4-is-a-charset-change",
        "mysql",
        "varchar(40) CHARACTER SET latin1",
        "varchar(70) CHARACTER SET utf8mb4",
        false
    )]
    [InlineData(
        "mysql-same-charset-written-again",
        "mysql",
        "varchar(40) CHARACTER SET latin1",
        "varchar(70) CHARACTER SET latin1",
        true
    )]
    // SQL Server：外部キーを張ったままの列の型の変更をどれも断る（Msg 5074）
    [InlineData("sqlserver-varchar-widened", "sqlserver", "varchar(20)", "varchar(30)", false)]
    public void AcceptsForeignKeyColumnChangeInPlace_FollowsMeasuredFacts(
        string name,
        string dialect,
        string oldType,
        string newType,
        bool accepted
    ) =>
        SyncPlanFuzzDialect
            .AcceptsForeignKeyColumnChangeInPlace(dialect, oldType, newType)
            .Should()
            .Be(accepted, name);

    [Theory(
        DisplayName = "[Integration] 網の MySQL の列のバイト数の事実：文字集合の最大バイト数を長さに掛け、binary 系は長さそのもの・ほかの方言は空"
    )]
    [InlineData("mysql", "varchar(20)", "utf8mb4", 80)]
    [InlineData("mysql", "varchar(40) CHARACTER SET latin1", "latin1", 40)]
    [InlineData("mysql", "char(10) CHARACTER SET utf8mb3", "utf8mb3", 30)]
    [InlineData("mysql", "varbinary(30)", "utf8mb4", 30)]
    [InlineData("mysql", "int", null, null)]
    [InlineData("postgresql", "varchar(20)", null, null)]
    public void ColumnByteLengths_FollowCharacterSets(
        string dialect,
        string dataType,
        string? characterSet,
        int? octetLength
    )
    {
        var facts = SyncPlanFuzzDialect.ColumnByteLengths(
            dialect,
            [
                new Entity
                {
                    TableName = "t",
                    Columns = [new Column { Name = "c", DataType = dataType }],
                },
            ]
        );

        if (octetLength is null)
        {
            facts.Should().BeEmpty();
        }
        else
        {
            facts
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be(new SchemaColumnByteLength("t", "c", characterSet!, octetLength.Value));
        }
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 R13: NOT NULL で既定値の無い子の列への SET DEFAULT の外部キーを断る方言（測った事実）"
    )]
    [InlineData("sqlserver", true)]
    [InlineData("postgresql", false)]
    [InlineData("mysql", false)]
    [InlineData("oracle", false)]
    [InlineData("sqlite", false)]
    public void RefusesSetDefaultOnNotNullColumnWithoutDefault_FollowsMeasuredFacts(
        string dialect,
        bool refused
    ) =>
        SyncPlanFuzzDialect
            .RefusesSetDefaultOnNotNullColumnWithoutDefault(dialect)
            .Should()
            .Be(refused, dialect);

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 R10・R14: 計算列の式が読む列の削除・計算列の ALTER COLUMN・計算列を含む主キーの付与を断る方言（測った事実）"
    )]
    [InlineData("sqlserver", true, true, true, false)]
    [InlineData("postgresql", true, false, false, false)]
    [InlineData("mysql", true, false, false, true)]
    [InlineData("oracle", true, false, false, false)]
    [InlineData("sqlite", false, false, false, false)]
    public void ComputedColumnRefusals_FollowMeasuredFacts(
        string dialect,
        bool dropSource,
        bool alterComputed,
        bool nullableComputedKey,
        bool computedKey
    )
    {
        SyncPlanFuzzDialect
            .RefusesDropOfComputedSource(dialect)
            .Should()
            .Be(dropSource, $"{dialect} drop source");
        SyncPlanFuzzDialect
            .RefusesAlterOfComputedColumn(dialect)
            .Should()
            .Be(alterComputed, $"{dialect} alter computed");
        SyncPlanFuzzDialect
            .RefusesPrimaryKeyOnNullableComputedColumn(dialect)
            .Should()
            .Be(nullableComputedKey, $"{dialect} nullable computed key");
        SyncPlanFuzzDialect
            .RefusesPrimaryKeyOnVirtualColumn(dialect)
            .Should()
            .Be(computedKey, $"{dialect} computed key");
    }

    [Theory(
        DisplayName = "[Integration] 同期計画の静的な規則 R4: 名前の範囲はスキーマの中だけ（修飾の無い名前は図のスキーマ、無ければ SQL Server が dbo・PostgreSQL が public、Oracle・MySQL はどのスキーマとも同じ）"
    )]
    [InlineData(
        "sqlserver-other-schemas-differ",
        "sqlserver",
        false,
        "sa.t",
        false,
        "sb.u",
        false,
        false
    )]
    [InlineData(
        "sqlserver-unqualified-is-dbo",
        "sqlserver",
        false,
        "dbo.t",
        false,
        "u",
        false,
        true
    )]
    [InlineData(
        "sqlserver-unqualified-is-not-other-schema",
        "sqlserver",
        false,
        "fz.t",
        false,
        "u",
        false,
        false
    )]
    [InlineData(
        "postgresql-unqualified-is-public",
        "postgresql",
        false,
        "public.t",
        false,
        "u",
        false,
        true
    )]
    [InlineData(
        "postgresql-keys-in-other-schema-differ",
        "postgresql",
        false,
        "sa.t",
        false,
        "sb.u",
        false,
        false
    )]
    [InlineData(
        "postgresql-foreign-keys-only-in-table",
        "postgresql",
        true,
        "t",
        true,
        "u",
        false,
        false
    )]
    [InlineData(
        "oracle-unqualified-is-any-schema",
        "oracle",
        false,
        "sb.t",
        false,
        "u",
        false,
        true
    )]
    [InlineData("oracle-other-schemas-differ", "oracle", true, "sa.t", true, "sb.u", false, false)]
    [InlineData("mysql-foreign-keys-in-schema", "mysql", true, "t", true, "u", false, true)]
    [InlineData(
        "mysql-foreign-keys-in-other-schema-differ",
        "mysql",
        true,
        "sa.t",
        true,
        "sb.u",
        false,
        false
    )]
    [InlineData(
        "mysql-unique-and-foreign-key-in-table-not-counted",
        "mysql",
        false,
        "t",
        true,
        "t",
        false,
        false
    )]
    [InlineData(
        "mysql-unique-and-foreign-key-in-table-index-counted",
        "mysql",
        false,
        "t",
        true,
        "t",
        true,
        true
    )]
    [InlineData(
        "mysql-uniques-in-other-tables-differ",
        "mysql",
        false,
        "t",
        false,
        "u",
        true,
        false
    )]
    [InlineData("sqlite-never", "sqlite", false, "t", false, "t", true, false)]
    [InlineData(
        "sqlserver-diagram-schema",
        "sqlserver",
        false,
        "Sales.t",
        false,
        "u",
        false,
        true,
        "sales"
    )]
    [InlineData(
        "sqlserver-diagram-schema-not-dbo",
        "sqlserver",
        false,
        "dbo.t",
        false,
        "u",
        false,
        false,
        "sales"
    )]
    [InlineData(
        "postgresql-diagram-schema",
        "postgresql",
        false,
        "sales.t",
        false,
        "u",
        false,
        true,
        "Sales"
    )]
    [InlineData(
        "postgresql-diagram-schema-not-public",
        "postgresql",
        false,
        "public.t",
        false,
        "u",
        false,
        false,
        "sales"
    )]
    [InlineData(
        "oracle-ignores-diagram-schema",
        "oracle",
        false,
        "hr.t",
        false,
        "u",
        false,
        true,
        "sales"
    )]
    public void NameScopeCollides_StaysInsideSchema(
        string name,
        string dialect,
        bool addedIsForeignKey,
        string addedTable,
        bool liveIsForeignKey,
        string liveTable,
        bool foreignKeyIndexCollides,
        bool collides,
        string? tableSchema = null
    ) =>
        SyncPlanStaticRules
            .NameScopeCollides(
                dialect,
                tableSchema,
                addedIsForeignKey,
                addedTable,
                liveIsForeignKey,
                liveTable,
                foreignKeyIndexCollides
            )
            .Should()
            .Be(collides, name);

    [Fact(
        DisplayName = "[Integration] 同期計画の能力の組の網の空振りの検査: 計画器が足す文の理由の方言ごとの宣言の和は、理由の列挙の全値と一致する"
    )]
    public void ImplicitStepReasonsPlannedFor_CoverEveryReason() =>
        DialectNames
            .All.SelectMany(SyncPlanFuzzDialect.ImplicitStepReasonsPlannedFor)
            .Distinct()
            .Order()
            .Should()
            .Equal(Enum.GetValues<ImplicitStepReason>().Order());

    [Theory(
        DisplayName = "[Integration] 同期計画の総当たりの表明 1c: 前寄せした列の変更の列の型は同期の前のまま（警告とデータの失敗に依らない）、失敗を予告する警告が型の食い違いだけなら選んだ列の変更の列の型も同期の前のまま"
    )]
    [InlineData(
        "only-type-mismatch-and-column-changed-is-a-violation",
        "ForeignKeyColumnTypeMismatch",
        "varchar(30)",
        false,
        false,
        1
    )]
    [InlineData(
        "only-type-mismatch-and-column-kept-is-fine",
        "ForeignKeyColumnTypeMismatch",
        "varchar(20)",
        false,
        false,
        0
    )]
    [InlineData(
        "other-predicting-warning-is-not-judged",
        "ForeignKeyColumnTypeMismatch,SetNullOnNotNullColumn",
        "varchar(30)",
        false,
        false,
        0
    )]
    [InlineData(
        "only-non-predicting-warnings-is-not-judged",
        "SelectedItemRequiresUnselectedItem",
        "varchar(30)",
        false,
        false,
        0
    )]
    [InlineData(
        "type-mismatch-with-non-predicting-warning-is-judged",
        "ForeignKeyColumnTypeMismatch,SelectedItemRequiresUnselectedItem",
        "varchar(30)",
        false,
        false,
        1
    )]
    [InlineData(
        "type-mismatch-only-under-declared-data-failure-is-not-judged",
        "ForeignKeyColumnTypeMismatch",
        "varchar(30)",
        false,
        true,
        0
    )]
    // 4PE2：ほかの予告の警告と一緒に出る前寄せ（予告の警告が型の食い違いだけではない）でも、前寄せした列が変われば違反
    [InlineData(
        "moved-first-changed-with-other-predicting-warning-is-a-violation",
        "ForeignKeyColumnTypeMismatch,SetNullOnNotNullColumn",
        "varchar(30)",
        true,
        false,
        1
    )]
    [InlineData(
        "moved-first-changed-without-predicting-warning-is-a-violation",
        "SelectedItemRequiresUnselectedItem",
        "varchar(30)",
        true,
        false,
        1
    )]
    [InlineData(
        "moved-first-changed-under-declared-data-failure-is-a-violation",
        "ForeignKeyColumnTypeMismatch",
        "varchar(30)",
        true,
        true,
        1
    )]
    [InlineData(
        "moved-first-kept-is-fine",
        "ForeignKeyColumnTypeMismatch,SetNullOnNotNullColumn",
        "varchar(20)",
        true,
        false,
        0
    )]
    public void TypeMismatchPromiseBroken_JudgesOnlyTypeMismatchPromises(
        string name,
        string warningKinds,
        string afterType,
        bool movedFirst,
        bool declaredDataFailure,
        int violations
    )
    {
        static SchemaImportResult State(string type) =>
            new()
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                Entities =
                [
                    new Entity
                    {
                        TableName = "c",
                        Columns = [new Column { Name = "p_ref", DataType = type }],
                    },
                ],
            };

        var selected = new List<SchemaDiffItem>
        {
            new()
            {
                Kind = SchemaDiffKind.AlterColumn,
                TableName = "c",
                ColumnName = "p_ref",
            },
        };
        var plan = new SyncPlan
        {
            Warnings =
            [
                .. warningKinds
                    .Split(',')
                    .Select(kind => new SyncPlanWarning(
                        Enum.Parse<SyncPlanWarningKind>(kind),
                        "c",
                        "fk_c"
                    )),
            ],
            Steps = movedFirst
                ?
                [
                    new AlterColumnStep(
                        new SelectedOrigin(selected[0]),
                        "c",
                        new Column { Name = "p_ref", DataType = "varchar(30)" },
                        null
                    ),
                ]
                : [],
            MovedFirstCount = movedFirst ? 1 : 0,
        };
        var prefix = movedFirst
            ? SyncPlanFuzzRunner.MovedFirstColumnChangedPrefix
            : SyncPlanFuzzRunner.TypeMismatchPromisePrefix;

        SyncPlanFuzzRunner
            .TypeMismatchPromiseBroken(
                State("varchar(20)"),
                State(afterType),
                selected,
                plan,
                SyncPlanExpectationCapabilities.Get(DialectNames.MySql),
                DialectNames.MySql,
                declaredDataFailure
            )
            .Should()
            .HaveCount(violations, name)
            .And.OnlyContain(v => v.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>
    /// 読み取り用の形の複製（<see cref="SyncPlanSections.WithForeignKeyColumnPairs"/>）が、列の組のほかの設定できるプロパティ（internal の
    /// 計画器の印を含む）をすべて写すことを検証する。プロパティは反射で全数を列挙して既定と違う値を入れるので、プロパティを足したときに
    /// 複製が値を落とせば赤になる（値を作れない型のプロパティを足しても赤になり、このテストの更新を求める）
    /// </summary>
    [Fact(
        DisplayName = "[Integration] 同期計画の読み取り用の形: 列の組だけを差し替えた複製は、ほかの設定できるプロパティと選択の状態をすべて写す"
    )]
    public void WithForeignKeyColumnPairs_CopiesEveryOtherProperty()
    {
        var item = new SchemaDiffItem();
        var properties = typeof(SchemaDiffItem)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.CanWrite)
            .ToList();

        properties.Select(p => p.Name).Should().Contain("PlanMark");

        foreach (var property in properties)
        {
            property.SetValue(item, SampleValue(property));
        }

        var pairs = new List<ForeignKeyColumnNamePair> { new("p2", "c2"), new("p1", "c1") };
        var copy = SyncPlanSections.WithForeignKeyColumnPairs(item, pairs);

        copy.Should().NotBeSameAs(item);
        copy.ForeignKeyColumnPairs.Should().BeSameAs(pairs);
        item.ForeignKeyColumnPairs.Should()
            .Equal(
                new ForeignKeyColumnNamePair("p1", "c1"),
                new ForeignKeyColumnNamePair("p2", "c2")
            );

        foreach (
            var property in properties.Where(p =>
                p.Name != nameof(SchemaDiffItem.ForeignKeyColumnPairs)
            )
        )
        {
            property.GetValue(copy).Should().Be(property.GetValue(item), property.Name);
        }

        copy.IsDestructive.Should().Be(item.IsDestructive);
    }

    /// <summary>プロパティの型ごとに、既定と違う値を作る</summary>
    private static object SampleValue(PropertyInfo property)
    {
        var type = property.PropertyType;

        if (type == typeof(string))
        {
            return "value-" + property.Name;
        }

        if (type == typeof(bool))
        {
            return !(bool)property.GetValue(new SchemaDiffItem())!;
        }

        if (type.IsEnum)
        {
            return Enum.GetValues(type).GetValue(1)!;
        }

        if (type == typeof(Entity))
        {
            return new Entity { TableName = property.Name };
        }

        if (type == typeof(Column))
        {
            return new Column { Name = property.Name, DataType = "int" };
        }

        if (type == typeof(Relationship))
        {
            return new Relationship { ConstraintName = property.Name };
        }

        if (type == typeof(SchemaDiffItem))
        {
            return new SchemaDiffItem { TableName = property.Name };
        }

        if (type == typeof(IReadOnlyList<string>))
        {
            return new List<string> { property.Name };
        }

        if (type == typeof(IReadOnlyList<SelectionHold>))
        {
            return new List<SelectionHold>
            {
                new() { Reason = SelectionHoldReason.NameHeld, ConstraintName = property.Name },
            };
        }

        if (type == typeof(IReadOnlyList<ForeignKeyColumnNamePair>))
        {
            return new List<ForeignKeyColumnNamePair> { new("p1", "c1"), new("p2", "c2") };
        }

        if (type == typeof(IReadOnlyDictionary<UniqueConstraint, string>))
        {
            return new Dictionary<UniqueConstraint, string>
            {
                [new UniqueConstraint()] = property.Name,
            };
        }

        if (type == typeof(PlanItemMark))
        {
            return PlanItemMark.Implicit(Enum.GetValues<ImplicitStepReason>()[0], new ReaddPair());
        }

        throw new InvalidOperationException(
            $"SchemaDiffItem.{property.Name} の型 {type} の値の作り方がありません。SampleValue に足してください。"
        );
    }
}
