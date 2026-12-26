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
/// 計画の段と実 DB の段の期待の行：ほかのスキーマ（Oracle）・ほかの DB（MySQL）の表の外部キーが断らせる変更を、計画が外して名指しする
/// </summary>
/// <remarks>
/// <para>
/// 子の表は取込の範囲の外にあり、図に入らない。DB は、参照されるキーの解除・参照される表と列の削除を断り、MySQL は参照される列の型の
/// 変更も断る。どの行も、外した項目と、子の表をスキーマ・DB の名前つきで名指しする。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>台帳の項目</summary>
    private const string OutsideForeignKeyItem = "m7-outside-foreign-keys";

    /// <summary>範囲の外の外部キーの行を流さない方言の理由</summary>
    private const string OutsideForeignKeysRollBack =
        "DDL をトランザクションで流すので、範囲の外の外部キーに断られれば同期の全部が戻り、先に外した制約は残る（SyncDialectCapabilities.TransactionalDdl）";

    /// <summary>範囲の外の子の表を置く MySQL の DB</summary>
    private const string OutsideMySqlDatabase = "quicker_outside";

    /// <summary>行を流す方言</summary>
    private static string[] OutsideForeignKeyDialects => [DialectNames.MySql, DialectNames.Oracle];

    /// <summary>範囲の外の子の表を持つスキーマ・DB の名前（警告に出る綴り）</summary>
    private static string OutsideSchemaOf(string dialect) =>
        dialect == DialectNames.Oracle ? "OTHER" : OutsideMySqlDatabase;

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> OutsideForeignKeyRows()
    {
        var toPrimaryKey = HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["v"], "dk_p", ["id"]);
        var toUnique = HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["v"], "dk_p", ["v"]);
        string[] mySql = [DialectNames.MySql];
        string[] oracle = [DialectNames.Oracle];

        return
        [
            OutsideRow(
                "blocks-pk-change",
                "参照される主キーの列を足す",
                (s, type) => KeyedTable(s, type, "dk_p", "id"),
                (s, type) => KeyedTable(s, type, "dk_p", "id", "w"),
                toPrimaryKey,
                ["AlterPrimaryKey dk_p*"],
                ["PRIMARY KEY"]
            ),
            OutsideRow(
                "disabled-blocks-pk-change",
                "無効化された外部キーに参照される主キーの列を足す",
                (s, type) => KeyedTable(s, type, "dk_p", "id"),
                (s, type) => KeyedTable(s, type, "dk_p", "id", "w"),
                toPrimaryKey with
                {
                    IsDisabled = true,
                },
                ["AlterPrimaryKey dk_p*"],
                ["PRIMARY KEY"],
                dialects: oracle
            ),
            OutsideRow(
                "blocks-unique-drop",
                "参照される一意制約を消す",
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                (s, type) => KeyedTable(s, type, "dk_p", "id"),
                toUnique,
                ["DropUniqueConstraint dk_p*"],
                ["uq_dk_p"]
            ),
            OutsideRow(
                "blocks-member-column-drop",
                "参照される一意制約の列を消す",
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s["dk_p"].Columns.Remove(s.Col("dk_p", "v"));
                },
                toUnique,
                ["DropColumn dk_p.v*", "DropUniqueConstraint dk_p*"],
                ["v", "uq_dk_p"]
            ),
            // 自分のスキーマにも、外部キーの無い同じ名前の表 dk_c がある（取り違えると、一緒に消えるとみなして親の表の削除を流す）
            OutsideRow(
                "blocks-table-drop-beside-same-name-child",
                "参照される表と、範囲の外の子の表と同じ名前の自分の表を一緒に消す",
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    KeyedTable(s, type, "dk_c", "id");
                    KeyedTable(s, type, "dk_k", "id");
                },
                (s, type) => KeyedTable(s, type, "dk_k", "id"),
                toPrimaryKey,
                ["DropTable dk_p*"],
                ["TABLE"]
            ),
            // 子の表の名前が、参照される自分の表と同じ（取り違えると、自分の表への外部キーとみなして表の削除を流す）
            OutsideRow(
                "blocks-table-drop-of-same-name",
                "同じ名前の範囲の外の表に参照される表を消す",
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    KeyedTable(s, type, "dk_k", "id");
                },
                (s, type) => KeyedTable(s, type, "dk_k", "id"),
                HiddenConstraint.ForeignKey("dk_p", "fk_dk", ["v"], "dk_p", ["id"]),
                ["DropTable dk_p*"],
                ["TABLE"]
            ),
            OutsideRow(
                "blocks-column-type-change",
                "参照される列の型を広げる",
                (s, type) => KeyedTable(s, type, "dk_p", "id"),
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Col("dk_p", "id").DataType = WiderOutsideType(type);
                },
                toPrimaryKey,
                ["AlterColumn dk_p.id*"],
                ["id"],
                blockedOn: mySql
            ),
            // 型を変えない列の変更は、参照されていても通る
            OutsideRow(
                "keeps-referenced-column-nullability",
                "参照される一意制約の列の、NULL 許容だけを変える変更は通る",
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                    s.Col("dk_p", "v").IsNullable = true;
                },
                toUnique,
                [],
                []
            ),
            // 外部キーを張ったまま DB が受ける変更（長さのバイト数が同じ組に収まる可変長の文字列）は止めない
            OutsideRow(
                "keeps-referenced-varchar-widening",
                "参照される可変長の文字列の列を、外部キーを張ったまま受ける長さへ伸ばす",
                (s, _) => KeyedTable(s, "varchar(20)", "dk_p", "id"),
                (s, _) =>
                {
                    KeyedTable(s, "varchar(20)", "dk_p", "id");
                    s.Col("dk_p", "id").DataType = "varchar(50)";
                },
                toPrimaryKey,
                [],
                [],
                dialects: mySql,
                mySqlChildType: "varchar(20)"
            ),
            OutsideRow(
                "keeps-other-column-type-change",
                "参照されない列の型を広げる変更は通る",
                (s, type) => KeyedTable(s, type, "dk_p", "id"),
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Col("dk_p", "w").DataType = WiderOutsideType(type);
                },
                toPrimaryKey,
                [],
                []
            ),
            OutsideRow(
                "on-other-key-keeps-pk-change",
                "参照されるのが一意制約なら、主キーの変更は通る",
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id", "w");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                toUnique,
                [],
                []
            ),
            // Oracle は主キーと同じ列の一意制約を持てない
            OutsideRow(
                "with-remaining-key-keeps-pk-change",
                "参照される列に主キーと一意制約があり、一意制約が残るなら、主キーの変更は通る",
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_p", "id");
                },
                (s, type) =>
                {
                    KeyedTable(s, type, "dk_p", "id", "w");
                    s.Unique("dk_p", "uq_dk_p", "id");
                },
                toPrimaryKey,
                [],
                [],
                dialects: mySql
            ),
        ];
    }

    /// <summary>行の整数の型（<see cref="RealCrossDialectScenarios.IntType"/> の 5 方言の綴り）を広げた型</summary>
    private static string WiderOutsideType(string type) =>
        type switch
        {
            "int" or "integer" or "INTEGER" => "bigint",
            "NUMBER(10)" => "NUMBER(12)",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };

    /// <summary>範囲の外の外部キーの行 1 本（計画の段と実 DB の段）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="live">接続先の DB の形（図と整数の型）</param>
    /// <param name="target">図の形（図と整数の型）</param>
    /// <param name="foreignKey">範囲の外の表が持つ外部キー</param>
    /// <param name="excluded">計画が外し、反映の後にも差分に残る項目（空なら全部が流れる）</param>
    /// <param name="subjects">外した項目ごとの名指しの対象（主キー・制約の名前・列・表）</param>
    /// <param name="dialects">流す方言（省けば MySQL と Oracle）</param>
    /// <param name="blockedOn">断る方言（省けば流す方言の全部。ほかの方言では全部が流れる）</param>
    /// <param name="mySqlChildType">MySQL の子の表の外部キーの列の型</param>
    private static ScenarioRow<SyncPlanExpectationInput> OutsideRow(
        string shape,
        string description,
        Action<S, string> live,
        Action<S, string> target,
        HiddenConstraint foreignKey,
        string[] excluded,
        string[] subjects,
        string[]? dialects = null,
        string[]? blockedOn = null,
        string mySqlChildType = "int"
    )
    {
        dialects ??= OutsideForeignKeyDialects;
        blockedOn ??= dialects;

        return Row(
                $"plan-outside-foreign-key-{shape}",
                $"ほかのスキーマ・ほかの DB の表の外部キー: {description}",
                dialects
            )
            .LiveWith(w =>
            {
                live(w.Live, X.IntType(w.Capability));
                w.Live.HiddenConstraints.Add(
                    foreignKey with
                    {
                        OutsideSchema = OutsideSchemaOf(w.Capability),
                    }
                );
            })
            .TargetWith(w => target(w.Target, X.IntType(w.Capability)))
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                foreach (var dialect in dialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (excluded.Length == 0 || !blockedOn.Contains(dialect))
                            {
                                x.Excluded.Empty().Warnings.Absent("BlockedByUnmodeledConstraint*");
                                return;
                            }

                            var child =
                                $"{OutsideSchemaOf(dialect)}.{foreignKey.Table}.{foreignKey.Name}";
                            x.Excluded.Unordered(excluded)
                                .Warnings.Count("BlockedByUnmodeledConstraint*", subjects.Length)
                                .Warnings.Contains([
                                    .. subjects.Select(subject =>
                                        $"BlockedByUnmodeledConstraint(dk_p): {subject} ({child})"
                                    ),
                                ]);
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                SetUpOutsideChild(r, foreignKey, mySqlChildType);
                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");

                    foreach (var dialect in dialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (excluded.Length == 0 || !blockedOn.Contains(dialect))
                                {
                                    x.AfterDiff.Empty();
                                }
                                else
                                {
                                    x.AfterDiff.Unordered(excluded);
                                }
                            }
                        );
                    }
                });
            })
            .Tagged(
                AllDialects
                    .Except(dialects)
                    .Aggregate(
                        RowTag.Ledger(OutsideForeignKeyItem),
                        (tag, dialect) => tag.Except(dialect, OutsideExclusionReason(dialect))
                    )
            );
    }

    /// <summary>範囲の外の外部キーの行を、その方言で流さない理由</summary>
    private static string OutsideExclusionReason(string dialect) =>
        dialect switch
        {
            DialectNames.MySql => "外部キーを無効にする文が無い",
            DialectNames.Oracle =>
                "主キーと同じ列の一意制約を持てないので、参照される列にキーが 2 つある形を作れない（ORA-02261）",
            _ => OutsideForeignKeysRollBack,
        };

    /// <summary>
    /// 実 DB の段：範囲の外の子の表を作り、接続先の表へ外部キーを張る。子の表は、つないだ利用者から見える（Oracle は SELECT の権限、MySQL は
    /// その DB の権限）
    /// </summary>
    private static void SetUpOutsideChild(
        RealStage r,
        HiddenConstraint foreignKey,
        string mySqlType
    )
    {
        var column = foreignKey.Columns.Single();
        var referenced = foreignKey.ReferencedColumns.Single();

        r.AdminSetup(
                $"DROP DATABASE IF EXISTS `{OutsideMySqlDatabase}`;CREATE DATABASE `{OutsideMySqlDatabase}`;"
                    + $"GRANT ALL PRIVILEGES ON `{OutsideMySqlDatabase}`.* TO 'mysql'@'%';",
                DialectNames.MySql
            )
            // 修飾の無い親は子の表の DB から探されるので、接続先の DB の名前を実行時に入れる
            .RawSetup(
                $"SET @s = CONCAT('CREATE TABLE `{OutsideMySqlDatabase}`.`{foreignKey.Table}` (`id` int NOT NULL, `{column}` {mySqlType} NOT NULL, "
                    + $"PRIMARY KEY (`id`), CONSTRAINT `{foreignKey.Name}` FOREIGN KEY (`{column}`) REFERENCES `', DATABASE(), "
                    + $"'`.`{foreignKey.ReferencedTable}` (`{referenced}`))'); PREPARE s FROM @s; EXECUTE s; DEALLOCATE PREPARE s;",
                DialectNames.MySql
            )
            // 子の表が残ると、参照される側の表を消せない
            .AdminTeardown(
                $"DROP DATABASE IF EXISTS `{OutsideMySqlDatabase}`;REVOKE ALL PRIVILEGES ON `{OutsideMySqlDatabase}`.* FROM 'mysql'@'%';",
                DialectNames.MySql
            )
            .AdminSetup(RealOracleScenarios.DropOtherSchemaSql, DialectNames.Oracle)
            .AdminSetup(RealOracleScenarios.CreateOtherSchemaSql, DialectNames.Oracle)
            .AdminSetup(
                $"CREATE TABLE OTHER.\"{foreignKey.Table}\" (\"id\" NUMBER(10) NOT NULL PRIMARY KEY, \"{column}\" NUMBER(10) NOT NULL);\n"
                    + $"GRANT ALTER, SELECT ON OTHER.\"{foreignKey.Table}\" TO ORACLE;",
                DialectNames.Oracle
            )
            .Setup(
                $"GRANT REFERENCES ON \"{foreignKey.ReferencedTable}\" TO OTHER;",
                DialectNames.Oracle
            )
            .Setup(
                $"ALTER TABLE OTHER.\"{foreignKey.Table}\" ADD CONSTRAINT \"{foreignKey.Name}\" FOREIGN KEY (\"{column}\") "
                    + $"REFERENCES ORACLE.\"{foreignKey.ReferencedTable}\" (\"{referenced}\"){(foreignKey.IsDisabled ? " DISABLE" : "")};",
                DialectNames.Oracle
            )
            .AdminTeardown(RealOracleScenarios.DropOtherSchemaSql, DialectNames.Oracle);
    }

    /// <summary>NOT NULL の列 id・v・w の表（主キーは <paramref name="key"/> の列。空なら主キーなし）</summary>
    private static void KeyedTable(S s, string type, string table, params string[] key) =>
        s.Table(
            table,
            [
                .. new[] { "id", "v", "w" }.Select(column =>
                    key.Contains(column) ? S.Pk(column, type) : S.NotNull(column, type)
                ),
            ]
        );
}
