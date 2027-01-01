using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using W = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.StatementWorld;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>計画の文 1 つを直接流す行（テスト側の一覧の答えの全部の組に、1 つ以上在る）</summary>
/// <remarks>
/// <para>
/// DB に触れない段は、行の文に一覧が宣言どおりの答えを返すことを確かめる。計画が作らない文（製品が計画から外す変更と、総当たりの計画に出ない形）の答えも、ここで見張る。
/// </para>
/// <para>
/// 実 DB の段は、行の文だけを流して、通ったか・どの番号で断られたかを <see cref="SyncPassingStatements.Measured"/> と照合する。
/// 「通ることも断られることもある」の行は、断られる値で作る。
/// </para>
/// </remarks>
internal static class SyncStatementRows
{
    private const string CaseTwins = "enum('a','b','B')";

    private static readonly string[] Both = [DialectNames.MySql, DialectNames.Oracle];

    /// <summary>行の全部</summary>
    public static IReadOnlyList<SyncStatementRow> All { get; } =
    [
        .. Tables(),
        .. AddColumns(),
        .. AlterColumns(),
        .. DropColumns(),
        .. DropKeys(),
        .. AddKeys(),
        .. ForeignKeys(),
        .. Descriptions(),
        .. BesideDateDefaults(),
        .. Splits(),
        .. ExtremeValues(),
    ];

    /// <summary>前の型の端の値を全部入れた表で、列の型を変える文（<see cref="SyncTypeChangeValues"/>）</summary>
    private static IEnumerable<SyncStatementRow> ExtremeValues() =>
        SyncTypeChangeValues.All.SelectMany(change =>
        {
            void Build(W w)
            {
                w.Live.Table("t", S.Pk("id", w.Int), S.Nullable("v", change.From));

                if (change.InKey)
                {
                    w.Live.Unique("t", "uq_t", "v");
                }

                w.Insert("t", "id", "1");
                w.Insert(
                    "t",
                    "id, v",
                    [
                        .. SyncTypeChangeValues
                            .Of(change.Dialect, change.From)
                            .Select((value, i) => $"{i + 2}, {value}"),
                    ]
                );
                w.Step = w.Alter("t", "v", change.To);
            }

            return Passes([change.Dialect], change.Row, "measured-type-change", Build);
        });

    private static IEnumerable<SyncStatementRow> Tables() =>
        [
            .. Passes(Both, "create-table", "create-table", w => w.Step = Fresh(w, w.Int)),
            .. Passes(
                Both,
                "create-table-with-keys",
                "create-table",
                w =>
                {
                    var step = W.Create(
                        "fresh",
                        S.Pk("id", w.Int),
                        S.NotNull("code", w.Text(20)),
                        S.Nullable("t", w.Text(4000))
                    );
                    step.Definition.UniqueConstraints.Add(
                        new UniqueConstraint
                        {
                            Name = "uq_fresh",
                            ColumnIds = [step.Definition.Columns[1].Id],
                        }
                    );
                    w.Step = step;
                }
            ),
            // 図に入らない同じ名前の物が在る（取込はビューを表として読まない）
            .. Refused(
                Both,
                "create-table-over-view",
                "object-name-taken",
                w =>
                {
                    w.Pair();
                    w.View("p", "id", "fresh");
                    w.Step = Fresh(w, w.Int);
                }
            ),
            // 取込は、ビューのほかの物を知らせない
            .. new (string Slug, string Kind, string Definition)[]
            {
                ("sequence", "SEQUENCE", ""),
                ("synonym", "SYNONYM", " FOR ORACLE.\"p\""),
                ("type", "TYPE", " AS OBJECT (\"x\" NUMBER)"),
                ("procedure", "PROCEDURE", " AS BEGIN NULL; END;"),
            }.SelectMany(other =>
                Refused(
                    [DialectNames.Oracle],
                    $"create-table-over-{other.Slug}",
                    "unreported-object-name-taken",
                    w =>
                    {
                        w.Pair();
                        w.OtherObject(other.Kind, "fresh", other.Definition);
                        w.Step = Fresh(w, w.Int);
                    }
                )
            ),
            // 索引のキーの長さの上限（Oracle の 1 つのブロックに入る長さ）を超える主キー
            .. Passes(
                [DialectNames.Oracle],
                "create-table-long-key",
                "create-table",
                w =>
                    w.Step = W.Create(
                        "fresh",
                        S.Pk("a", "VARCHAR2(4000)"),
                        S.Pk("b", "VARCHAR2(4000)")
                    )
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "create-table-long-key",
                "length-limit",
                w => w.Step = W.Create("fresh", S.Pk("a", "varchar(800)"))
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "create-table-long-row",
                "length-limit",
                w =>
                    w.Step = W.Create(
                        "fresh",
                        S.Pk("id", "int"),
                        S.Nullable("a", "varchar(9000)"),
                        S.Nullable("b", "varchar(9000)")
                    )
            ),
            .. Refused(
                Both,
                "create-table-type-over-limit",
                "type-over-limit",
                w => w.Step = Fresh(w, OverLimit(w))
            ),
            .. Refused(
                Both,
                "create-table-unknown-type",
                "unknown-type",
                w => w.Step = Fresh(w, SyncPassingStatements.UnknownType)
            ),
            .. Refused(
                [DialectNames.MySql],
                "create-table-case-twins",
                "members-differ-only-by-case",
                w => w.Step = Fresh(w, CaseTwins)
            ),
            .. Passes(
                Both,
                "drop-table",
                "drop-table",
                w =>
                {
                    w.Pair();
                    w.Step = W.DropTable("c");
                }
            ),
            // 表を読むビューとトリガーが在っても落とせるか
            .. Passes(
                Both,
                "drop-table-with-dependents",
                "drop-table",
                w =>
                {
                    w.Pair();
                    w.View("c", "uv");
                    w.Trigger("c", "uv");
                    w.Step = W.DropTable("c");
                }
            ),
            .. Refused(
                Both,
                "drop-table-referenced",
                "referenced-table",
                w =>
                {
                    w.Pair();
                    w.Step = W.DropTable("p");
                }
            ),
            .. Refused(
                Both,
                "drop-table-referenced-from-outside",
                "inbound-foreign-key",
                w =>
                {
                    w.Live.Table("p", S.Pk("id", w.Int));
                    w.Inbound("p", "id");
                    w.Step = W.DropTable("p");
                }
            ),
        ];

    private static IEnumerable<SyncStatementRow> AddColumns() =>
        [
            .. Passes(
                Both,
                "add-column",
                "add-nullable-column",
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.Nullable("n", w.Int));
                }
            ),
            // 行を写し直す足し方でも、使えない日付の行で断られないか
            .. Passes(
                [DialectNames.MySql],
                "add-column-beside-dates",
                "add-nullable-column",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = W.AddColumn("c", S.Nullable("n", "int"));
                }
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "add-column-not-null",
                "not-null-column-type",
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.NotNull("n", "geometry"));
                }
            ),
            .. Passes(
                [DialectNames.MySql],
                "add-column-not-null-measured",
                "add-not-null-column",
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.NotNull("n", "varchar(20)"));
                }
            ),
            .. MayBeRefused(
                [DialectNames.Oracle],
                "add-column-not-null",
                "not-null-column",
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.NotNull("n", w.Int));
                }
            ),
            .. Refused(
                Both,
                "add-column-type-over-limit",
                "type-over-limit",
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.Nullable("n", OverLimit(w)));
                }
            ),
            .. Refused(
                Both,
                "add-column-unknown-type",
                "unknown-type",
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.Nullable("n", SyncPassingStatements.UnknownType));
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "add-column-case-twins",
                "members-differ-only-by-case",
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.Nullable("n", CaseTwins));
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "add-column-row-size",
                "row-size",
                w =>
                {
                    w.FullRow();
                    w.Step = W.AddColumn("w", S.Nullable("n", "bigint"));
                }
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "add-column-long-row",
                "length-limit",
                w =>
                {
                    w.Live.Table("w", S.Pk("id", "int"), S.Nullable("a", "varchar(9000)"));
                    w.Step = W.AddColumn("w", S.Nullable("b", "varchar(9000)"));
                }
            ),
        ];

    private static IEnumerable<SyncStatementRow> AlterColumns() =>
        [
            .. Passes(
                Both,
                "alter-type",
                "measured-type-change",
                w =>
                {
                    w.Pair();
                    w.Step = w.Alter("c", "uv", w.Wide);
                }
            ),
            .. Passes(
                Both,
                "alter-same-type",
                "same-type",
                w =>
                {
                    w.Pair();
                    w.Step = w.Alter("c", "uv", null);
                }
            ),
            .. Passes(
                Both,
                "alter-allow-null",
                "allow-null",
                w =>
                {
                    w.Pair();
                    w.Step = w.Alter("p", "u", null, nullable: true);
                }
            ),
            .. Passes(
                [DialectNames.MySql],
                "alter-same-type-beside-dates",
                "same-type-beside-dates",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = w.Alter("c", "uv", null);
                }
            ),
            .. Passes(
                [DialectNames.MySql],
                "alter-allow-null-beside-dates",
                "allow-null-beside-dates",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("p");
                    w.Step = w.Alter("p", "u", null, nullable: true);
                }
            ),
            .. MayBeRefused(
                Both,
                "alter-not-null",
                "not-null",
                w =>
                {
                    w.Pair();
                    w.Step = w.Alter("c", "uv", null, nullable: false);
                }
            ),
            .. MayBeRefused(
                Both,
                "alter-narrowed-length",
                "narrowed-length",
                w =>
                {
                    Texts(w, 20, "1, 'abcdefghij'");
                    w.Step = w.Alter("t", "v", w.Text(5));
                }
            ),
            .. MayBeRefused(
                Both,
                "alter-narrowed-digits",
                "narrowed-digits",
                w =>
                {
                    w.Live.Table(
                        "t",
                        S.Pk("id", w.Int),
                        S.Nullable("v", w.IsMySql ? "decimal(10,2)" : "NUMBER(10,2)")
                    );
                    w.Insert("t", "id, v", "1, 12345678");
                    w.Step = w.Alter("t", "v", w.IsMySql ? "decimal(4,2)" : "NUMBER(4,2)");
                }
            ),
            .. MayBeRefused(
                Both,
                "alter-padding-in-key",
                "padding-in-key",
                w =>
                {
                    Texts(w, 10, "1, 'a'", "2, 'a '");
                    w.Live.Unique("t", "uq_t", "v");
                    w.Step = w.Alter("t", "v", w.Fixed(10));
                }
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "alter-long-key",
                "length-limit",
                w =>
                {
                    Texts(w, 20);
                    w.Live.Unique("t", "uq_t", "v");
                    w.Step = w.Alter("t", "v", "varchar(800)");
                }
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "alter-type-beside-dates",
                "row-copy",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = w.Alter("c", "uv", "bigint");
                }
            ),
            // 日付の列を同じ計画で足したばかりなら、値は全部 NULL
            .. Passes(
                [DialectNames.MySql],
                "alter-type-beside-new-dates",
                "measured-type-change-beside-new-dates",
                w =>
                {
                    w.Pair();
                    w.Before.Add(W.AddColumn("c", S.Nullable("d", "date")));
                    w.Step = w.Alter("c", "uv", "bigint");
                }
            ),
            // 伸ばすだけの変更は、行を写さない
            .. Passes(
                [DialectNames.MySql],
                "alter-longer-text-beside-dates",
                "longer-text-beside-dates",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = w.Alter("c", "s", "varchar(40)");
                }
            ),
            // 長さを書く 1 バイトが 2 バイトに変わる
            .. MayBeRefused(
                [DialectNames.MySql],
                "alter-longer-text-over-255-bytes-beside-dates",
                "row-copy",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = w.Alter("c", "s", "varchar(100)");
                }
            ),
            .. Refused(
                Both,
                "alter-type-over-limit",
                "type-over-limit",
                w =>
                {
                    Texts(w, 20);
                    w.Step = w.Alter("t", "v", OverLimit(w));
                }
            ),
            .. Refused(
                Both,
                "alter-unknown-type",
                "unknown-type",
                w =>
                {
                    Texts(w, 20);
                    w.Step = w.Alter("t", "v", SyncPassingStatements.UnknownType);
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "alter-case-twins",
                "members-differ-only-by-case",
                w =>
                {
                    Texts(w, 20);
                    w.Step = w.Alter("t", "v", CaseTwins);
                }
            ),
            .. Refused(
                Both,
                "alter-foreign-key-child",
                "kept-foreign-key",
                w =>
                {
                    w.Pair(rows: false);
                    w.Step = w.Alter("c", "pid", w.IsMySql ? "bigint" : "BINARY_DOUBLE");
                }
            ),
            .. Refused(
                Both,
                "alter-foreign-key-parent",
                "kept-foreign-key",
                w =>
                {
                    w.Pair(rows: false);
                    w.Step = w.Alter("p", "id", w.IsMySql ? "bigint" : "BINARY_DOUBLE");
                }
            ),
            .. ReferencedOutside("alter-outbound", (w, c) => w.Outbound("t", c), alter: true),
            .. ReferencedOutside("alter-inbound", (w, c) => w.Inbound("t", c), alter: true),
            // Oracle：同じ名前の型のまま桁だけを変えるか、別の名前の型へ変えるかで答えが割れる
            .. Refused(
                [DialectNames.Oracle],
                "alter-inbound-other-name",
                "inbound-foreign-key",
                w =>
                {
                    KeyedInt(w);
                    w.Inbound("t", "a");
                    w.Step = w.Alter("t", "a", "BINARY_DOUBLE");
                }
            ),
            .. Refused(
                [DialectNames.Oracle],
                "alter-outbound-other-name",
                "outside-foreign-key",
                w =>
                {
                    KeyedInt(w);
                    w.Outbound("t", "a");
                    w.Step = w.Alter("t", "a", "BINARY_DOUBLE");
                }
            ),
            // 残した外部キーの両端で、型の名前を変えずに桁だけを変える
            .. new[] { ("child", "c", "pid"), ("parent", "p", "id") }.SelectMany(end =>
                Passes(
                    [DialectNames.Oracle],
                    $"alter-foreign-key-{end.Item1}-wider",
                    "measured-type-change",
                    w =>
                    {
                        w.Pair();
                        w.Step = w.Alter(end.Item2, end.Item3, w.Wide);
                    }
                )
            ),
            .. TextForeignKeys(),
            .. Hidden("alter", w => w.Alter("t", "a", w.Wide), drop: false),
            // 計画が名指しする形は、答えを持たないままでよい（名指しされない形は SyncTypeChangeValues が全部持つ）
            .. Unmeasured(
                [DialectNames.Oracle],
                "alter-number-to-text",
                "type-spelling",
                NumberToText
            ),
            .. Passes(
                [DialectNames.MySql],
                "alter-number-to-text",
                "measured-type-change",
                NumberToText
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "alter-text-to-point",
                "value-does-not-fit",
                w =>
                {
                    w.Pair();
                    w.Step = w.Alter("c", "s", "point");
                }
            ),
            .. MayBeRefused(
                Both,
                "alter-text-to-number",
                "value-does-not-fit",
                w =>
                {
                    w.Pair();
                    w.Step = w.Alter("c", "s", w.Int);
                }
            ),
        ];

    private static void NumberToText(W w)
    {
        w.Pair();
        w.Step = w.Alter("c", "uv", w.Text(20));
    }

    private static IEnumerable<SyncStatementRow> DropColumns() =>
        [
            .. Row(
                Both,
                "drop-column",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                true,
                w =>
                {
                    w.Pair();
                    w.Step = W.DropColumn("c", "s");
                }
            ),
            // Oracle は、1 列だけの外部キーなら列と一緒に消す
            .. Refused(
                [DialectNames.MySql],
                "drop-column-outbound",
                "outside-foreign-key",
                DropOutbound
            ),
            .. Removal([DialectNames.Oracle], "drop-column-outbound", DropOutbound),
            .. ReferencedOutside("drop-column-inbound", (w, c) => w.Inbound("t", c), alter: false),
            .. Hidden("drop-column", _ => W.DropColumn("t", "a"), drop: true),
        ];

    private static void DropOutbound(W w)
    {
        KeyedInt(w);
        w.Outbound("t", "a");
        w.Step = W.DropColumn("t", "a");
    }

    /// <summary>
    /// 文字列の外部キーの列を、残したまま変える文（MySQL は、可変長の型を、長さを書くバイト数を変えずに伸ばす変更だけを通す）
    /// </summary>
    private static IEnumerable<SyncStatementRow> TextForeignKeys() =>
        new (string Name, string From, string To, bool Kept)[]
        {
            ("longer-text", "varchar(20)", "varchar(40)", true),
            ("longer-bytes", "varbinary(20)", "varbinary(40)", true),
            ("longer-text-above-255-bytes", "varchar(100)", "varchar(200)", true),
            ("longer-text-over-255-bytes", "varchar(20)", "varchar(100)", false),
            ("longer-bytes-over-255-bytes", "varbinary(20)", "varbinary(300)", false),
            ("longer-char", "char(20)", "char(40)", false),
            ("longer-binary", "binary(20)", "binary(40)", false),
            ("char-to-varchar", "char(20)", "varchar(20)", false),
            ("varchar-to-char", "varchar(20)", "char(20)", false),
        }.SelectMany(change =>
            new (string Name, string Reason, Action<W> Build)[]
            {
                (
                    "foreign-key-child",
                    "kept-foreign-key",
                    w =>
                    {
                        w.Live.Table("p", S.Pk("v", change.From));
                        w.Live.Table("t", S.Pk("id", "int"), S.NotNull("v", change.From));
                        w.Live.Fk("p", "t", "fk_v", ("v", "v"));
                        w.Insert("p", "v", "'a'");
                        w.Insert("t", "id, v", "1, 'a'");
                    }
                ),
                (
                    "outbound",
                    "outside-foreign-key",
                    w =>
                    {
                        w.Live.Table("t", S.Pk("id", "int"), S.NotNull("v", change.From));
                        w.OutboundOf(change.From, "t", "v");
                    }
                ),
                (
                    "inbound",
                    "inbound-foreign-key",
                    w =>
                    {
                        w.Live.Table("t", S.Pk("id", "int"), S.NotNull("v", change.From));
                        w.Live.Unique("t", "uq_t", "v");
                        w.Inbound("t", "v", change.From);
                    }
                ),
            }.SelectMany(end =>
                Row(
                    [DialectNames.MySql],
                    $"alter-{end.Name}-{change.Name}",
                    change.Kept ? StatementAnswer.Passes : StatementAnswer.Refused,
                    change.Kept ? "measured-type-change" : end.Reason,
                    change.Kept,
                    w =>
                    {
                        end.Build(w);
                        w.Step = w.Alter("t", "v", change.To);
                    }
                )
            )
        );

    private static IEnumerable<SyncStatementRow> DropKeys() =>
        [
            .. Row(
                Both,
                "drop-primary-key",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                true,
                w =>
                {
                    w.Pair();
                    w.Step = W.DropKey("c", null, "id");
                }
            ),
            .. Row(
                Both,
                "drop-unique",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                true,
                w =>
                {
                    w.Pair();
                    w.Step = W.DropKey("p", "uq_p", "u");
                }
            ),
            // 主キーを外す文が、AUTO_INCREMENT の列をカタログの定義で書き直す。説明の絵文字は、カタログが元の文字で返すか
            .. Row(
                [DialectNames.MySql],
                "drop-auto-increment-primary-key-with-emoji-description",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                true,
                w =>
                {
                    w.Live.Table("t", S.Pk("id", "int"), S.Nullable("v", "int"));
                    w.Live.Col("t", "id").IsIdentity = true;
                    w.Live.Col("t", "id").Description = "key \U0001F600 'q' \\ end";
                    w.Step = W.DropKey("t", null, "id");
                }
            ),
            .. Passes(
                Both,
                "drop-no-primary-key",
                "no-primary-key",
                w =>
                {
                    w.Live.Table("t", S.NotNull("a", w.Int));
                    w.Step = W.DropKey("t", null);
                }
            ),
            .. Refused(
                Both,
                "drop-primary-key-referenced",
                null,
                w =>
                {
                    w.Pair();
                    w.Step = W.DropKey("p", null, "id");
                }
            ),
            .. Refused(
                Both,
                "drop-unique-referenced",
                null,
                w =>
                {
                    w.Pair(rows: false);
                    w.Live.Fk("p", "c", "fk_u", ("u", "uv"));
                    w.Step = W.DropKey("p", "uq_p", "u");
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "drop-unique-supporting-child",
                "supports-foreign-key",
                w =>
                {
                    w.Pair(rows: false);
                    w.Live.Unique("c", "uq_c", "pid");
                    w.Step = W.DropKey("c", "uq_c", "pid");
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "drop-unique-of-auto-increment",
                "auto-increment-loses-index",
                w =>
                {
                    AutoIncrementUnique(w);
                    w.Step = W.DropKey("t", "uq_t", "n");
                }
            ),
            // 先頭の列を同じ同期が消すなら、外す文が AUTO_INCREMENT も外すので通る
            .. Row(
                [DialectNames.MySql],
                "drop-unique-of-auto-increment-with-column",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                true,
                w =>
                {
                    AutoIncrementUnique(w);
                    w.Step = (DropUniqueConstraintStep)W.DropKey("t", "uq_t", "n") with
                    {
                        LeadingColumnDropped = true,
                    };
                }
            ),
            .. Refused(
                Both,
                "drop-primary-key-referenced-from-outside",
                "inbound-foreign-key",
                w =>
                {
                    w.Live.Table("t", S.Pk("a", w.Int), S.Nullable("v", w.Int));
                    w.Inbound("t", "a");
                    w.Step = W.DropKey("t", null, "a");
                }
            ),
            .. Refused(
                Both,
                "drop-unique-referenced-from-outside",
                "inbound-foreign-key",
                w =>
                {
                    KeyedInt(w);
                    w.Inbound("t", "a");
                    w.Step = W.DropKey("t", "uq_t", "a");
                }
            ),
        ];

    private static IEnumerable<SyncStatementRow> AddKeys() =>
        new[] { true, false }
            .SelectMany(primary =>
            {
                var name = primary ? "add-primary-key" : "add-unique";
                string? unique = primary ? null : "uq_t";
                IEnumerable<SyncStatementRow> rows =
                [
                    .. Passes(
                        Both,
                        $"{name}-again",
                        "key-over-live-key",
                        w =>
                        {
                            Again(w);
                            w.Insert("t", "id, a, v", "1, 10, 1", "2, 20, 2");
                        }
                    ),
                    .. Passes(
                        [DialectNames.MySql],
                        $"{name}-again-beside-dates",
                        "key-over-live-key-beside-dates",
                        w =>
                        {
                            Again(w);
                            w.Insert("t", "id, a, v", "1, 10, 1", "2, 20, 2");
                            w.UnusableDates("t");
                            w.LooseBefore = true;
                        }
                    ),
                    // 全部の列が NULL を許す一意制約の列を、NOT NULL にしてから含める（NOT NULL にする文が通れば、NULL の行は無い）
                    .. Passes(
                        Both,
                        $"{name}-over-unique-made-not-null",
                        "key-over-live-key",
                        w =>
                        {
                            OverNullableUnique(w);
                            w.Insert("t", "a, v", "1, 1", "1, 2");
                            w.Before.Add(w.Alter("t", "v", null, nullable: false));
                            w.Step = W.AddKey("t", unique, "a", "v");
                        }
                    ),
                    .. MayBeRefused(
                        Both,
                        $"{name}-duplicates",
                        "new-key",
                        w =>
                        {
                            w.Live.Table("t", S.NotNull("a", w.Int));
                            w.Insert("t", "a", "1", "1");
                            w.Step = W.AddKey("t", unique, "a");
                        }
                    ),
                    .. MayBeRefused(
                        [DialectNames.MySql],
                        $"{name}-long",
                        "length-limit",
                        w =>
                        {
                            w.Live.Table("t", S.NotNull("a", "varchar(800)"));
                            w.Step = W.AddKey("t", unique, "a");
                        }
                    ),
                    // Oracle の索引のキーの長さの上限を超える列（空の表では通る。長い値を持つ行は add-*-long-values）
                    .. Row(
                        [DialectNames.Oracle],
                        $"{name}-long",
                        StatementAnswer.MayBeRefused,
                        "new-key",
                        true,
                        w =>
                        {
                            w.Live.Table(
                                "t",
                                S.NotNull("a", "VARCHAR2(4000)"),
                                S.NotNull("b", "VARCHAR2(4000)")
                            );
                            w.Step = W.AddKey("t", unique, "a", "b");
                        }
                    ),
                    .. MayBeRefused(
                        Both,
                        $"{name}-many-columns",
                        "key-column-count",
                        w =>
                        {
                            string[] columns =
                            [
                                .. Enumerable.Range(1, w.IsMySql ? 17 : 33).Select(i => $"k{i}"),
                            ];
                            w.Live.Table("t", [.. columns.Select(c => S.NotNull(c, w.Int))]);
                            w.Step = W.AddKey("t", unique, columns);
                        }
                    ),
                    .. MayBeRefused(
                        Both,
                        $"{name}-padding",
                        "padding-in-key",
                        w =>
                        {
                            w.Live.Table("t", S.NotNull("v", w.Text(10)));

                            if (primary)
                            {
                                w.Live.Col("t", "v").IsPrimaryKey = true;
                            }
                            else
                            {
                                w.Live.Unique("t", unique, "v");
                            }

                            w.Insert("t", "v", "'a'", "'a '");
                            w.Before.Add(W.DropKey("t", unique, "v"));
                            w.Before.Add(w.Alter("t", "v", w.Fixed(10)));
                            w.Step = W.AddKey("t", unique, "v");
                        }
                    ),
                ];
                return rows;

                // 同じ列のキーを外して、付け直す
                void Again(W w)
                {
                    w.Live.Table(
                        "t",
                        S.Pk("id", w.Int),
                        S.NotNull("a", w.Int),
                        S.Nullable("v", w.Int)
                    );
                    var key = primary ? "id" : "a";

                    if (!primary)
                    {
                        w.Live.Unique("t", unique, key);
                    }

                    w.Before.Add(W.DropKey("t", unique, key));
                    w.Step = W.AddKey("t", unique, key);
                }
            })
            .Concat(
                MayBeRefused(
                    Both,
                    "add-primary-key-over-null",
                    "nullable-key-column",
                    w =>
                    {
                        w.Live.Table("t", S.Nullable("a", w.Int), S.Nullable("b", w.Int));
                        w.Insert("t", "a, b", "1, NULL");
                        w.Step = W.AddKey("t", null, "b");
                    }
                )
            )
            // 一意制約の列が NULL の行は何行でも在り、Oracle は残りの列が同じ 2 行を重なりとみなす
            .Concat(
                Passes(
                    [DialectNames.MySql],
                    "add-unique-over-nullable-unique",
                    "key-over-live-key",
                    AddOverNullableUnique
                )
            )
            .Concat(
                MayBeRefused(
                    [DialectNames.Oracle],
                    "add-unique-over-nullable-unique",
                    "new-key",
                    AddOverNullableUnique
                )
            );

    private static void AddOverNullableUnique(W w)
    {
        OverNullableUnique(w);
        w.Insert("t", "a, v", "1, NULL", "1, NULL");
        w.Step = W.AddKey("t", "uq_t", "a", "v");
    }

    /// <summary>全部の列が NULL を許す一意制約を持つ表</summary>
    private static void OverNullableUnique(W w)
    {
        w.Live.Table("t", S.NotNull("a", w.Int), S.Nullable("v", w.Int));
        w.Live.Unique("t", "uq_v", "v");
    }

    private static IEnumerable<SyncStatementRow> ForeignKeys() =>
        [
            .. Passes(
                Both,
                "drop-foreign-key",
                "drop-foreign-key",
                w =>
                {
                    w.Pair();
                    w.Step = W.DropForeignKey("p", "c", "fk_c", "id", "pid");
                }
            ),
            .. Passes(
                [DialectNames.MySql],
                "drop-foreign-key-cleanup",
                "foreign-key-index-cleanup",
                w =>
                {
                    w.Pair();
                    w.Step = W.DropForeignKey("p", "c", "fk_c", "id", "pid");
                    w.AfterFirstDdl = true;
                }
            ),
            // 外す外部キーの索引を、残る外部キーが使っている（索引は消せず、名前を変える）
            .. Passes(
                [DialectNames.MySql],
                "drop-foreign-key-shared-index",
                "foreign-key-index-cleanup",
                w =>
                {
                    // c の行が参照するので、c より先に行を入れる
                    w.Live.Table("q", S.Pk("id", "int"));
                    w.Insert("q", "id", "1", "2");
                    w.Pair();
                    w.Live.Fk("q", "c", "fk_other", ("id", "pid"));
                    w.Step = W.DropForeignKey("p", "c", "fk_c", "id", "pid");
                    w.AfterFirstDdl = true;
                }
            ),
            .. Passes(
                [DialectNames.MySql],
                "drop-foreign-key-cleanup-beside-dates",
                "foreign-key-index-cleanup",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = W.DropForeignKey("p", "c", "fk_c", "id", "pid");
                    w.AfterFirstDdl = true;
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "drop-foreign-key-of-auto-increment",
                "auto-increment-loses-index",
                w =>
                {
                    w.Live.Table("p", S.Pk("id", "int"));
                    w.Live.Table("t", S.Pk("k", "int"), S.NotNull("n", "int"));
                    w.Live.Fk("p", "t", "fk_n", ("id", "n"));
                    // 外部キーの索引ができてから、列を AUTO_INCREMENT に変える
                    w.AutoIncrementLater("t", "n");
                    w.Step = W.DropForeignKey("p", "t", "fk_n", "id", "n");
                    w.AfterFirstDdl = true;
                }
            ),
            .. Passes(
                Both,
                "add-foreign-key-again",
                "live-foreign-key",
                w =>
                {
                    w.Pair();
                    w.Before.Add(W.DropForeignKey("p", "c", "fk_c", "id", "pid"));
                    w.Step = W.AddForeignKey("p", "c", "fk_c", "id", "pid");
                }
            ),
            .. MayBeRefused(
                Both,
                "add-foreign-key-orphan",
                "new-foreign-key",
                w =>
                {
                    w.Pair();
                    w.Insert("c", "id, pid, uv, s", "3, 1, 999, 'a'");
                    w.Step = W.AddForeignKey("p", "c", "fk_u", "u", "uv");
                }
            ),
            .. Passes(
                Both,
                "add-foreign-key-on-new-column",
                "new-foreign-key-without-rows",
                w =>
                {
                    w.Pair();
                    w.Before.Add(W.AddColumn("c", S.Nullable("n", w.Int)));
                    w.Step = W.AddForeignKey("p", "c", "fk_n", "id", "n");
                }
            ),
            // 参照する列は新しくても、ほかの列に使えない日付の行がある
            .. MayBeRefused(
                [DialectNames.MySql],
                "add-foreign-key-on-new-column-beside-dates",
                "row-copy",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Before.Add(W.AddColumn("c", S.Nullable("n", "int")));
                    w.Step = W.AddForeignKey("p", "c", "fk_n", "id", "n");
                }
            ),
            .. Passes(
                Both,
                "add-foreign-key-on-new-table",
                "new-foreign-key-without-rows",
                w =>
                {
                    w.Pair();
                    w.Before.Add(Fresh(w, w.Int));
                    w.Step = W.AddForeignKey("p", "fresh", "fk_n", "id", "n");
                }
            ),
            .. MayBeRefused(
                Both,
                "add-foreign-key-without-key",
                "no-candidate-key",
                w =>
                {
                    w.Pair(rows: false);
                    w.Step = W.AddForeignKey("p", "c", "fk_v", "v", "s");
                }
            ),
            .. MayBeRefused(
                Both,
                "add-foreign-key-other-type",
                "foreign-key-types",
                w =>
                {
                    w.Pair(rows: false);
                    w.Step = W.AddForeignKey("p", "c", "fk_t", "id", "s");
                }
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "add-foreign-key-beside-dates",
                "row-copy",
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Before.Add(W.DropForeignKey("p", "c", "fk_c", "id", "pid"));
                    w.Step = W.AddForeignKey("p", "c", "fk_c", "id", "pid");
                }
            ),
            .. Passes(
                [DialectNames.MySql],
                "add-foreign-key-beside-new-dates",
                "live-foreign-key",
                w =>
                {
                    w.Pair();
                    w.Before.Add(W.DropForeignKey("p", "c", "fk_c", "id", "pid"));
                    w.Before.Add(W.AddColumn("c", S.Nullable("d", "date")));
                    w.Step = W.AddForeignKey("p", "c", "fk_c", "id", "pid");
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "add-foreign-key-index-name-taken",
                "index-name-taken",
                w =>
                {
                    w.Pair(rows: false);
                    w.Live.Unique("c", "fk_u", "s");
                    w.Step = W.AddForeignKey("p", "c", "fk_u", "u", "uv");
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "add-foreign-key-set-null",
                "set-null-on-not-null",
                w =>
                {
                    w.Pair(rows: false);
                    w.Step = W.AddForeignKey(
                        "p",
                        "c",
                        "fk_n",
                        "u",
                        "pid",
                        ForeignKeyReferentialAction.SetNull
                    );
                }
            ),
        ];

    private static IEnumerable<SyncStatementRow> Descriptions() =>
        [
            .. Passes(
                Both,
                "describe-table",
                "table-description",
                w =>
                {
                    w.Pair();
                    w.Step = W.DescribeTable("c");
                }
            ),
            .. Passes(
                Both,
                "describe-column",
                "column-description",
                w =>
                {
                    w.Pair();
                    w.Step = W.Describe("c", "s");
                }
            ),
            .. Passes(
                [DialectNames.MySql],
                "move-column",
                "move-column",
                w =>
                {
                    w.Pair();
                    w.Step = w.MoveFirst("c", "s");
                }
            ),
            .. new[] { false, true }.SelectMany(move =>
            {
                var name = move ? "move-column" : "describe-column";
                var reason = move ? "move-column" : "column-description";
                IEnumerable<SyncStatementRow> rows =
                [
                    // 触らない列に、使えない日付の行がある
                    .. Passes(
                        [DialectNames.MySql],
                        $"{name}-beside-dates",
                        $"{reason}-beside-dates",
                        w =>
                        {
                            w.Pair();
                            w.UnusableDates("c");
                            w.Step = Rewrite(w, "c", "s");
                        }
                    ),
                    // 書き直す列そのものに、使えない日付の行がある
                    .. Passes(
                        [DialectNames.MySql],
                        $"{name}-of-dates",
                        $"{reason}-beside-dates",
                        w =>
                        {
                            w.Pair();
                            w.UnusableDates("c");
                            w.Step = Rewrite(w, "c", "d");
                        }
                    ),
                    // 既定値が使えない日付の列
                    .. Refused(
                        [DialectNames.MySql],
                        $"{name}-of-zero-date-default",
                        "unusable-date-default",
                        w =>
                        {
                            w.Live.Table("t", S.Pk("id", "int"));
                            w.UnusableDateDefault("t");
                            w.Step = Rewrite(w, "t", "d");
                        }
                    ),
                    // 計算列
                    .. Passes(
                        [DialectNames.MySql],
                        $"{name}-of-computed",
                        reason,
                        w =>
                        {
                            w.Pair();
                            // 値を持つ列は計算列に変えられないので、作り直す
                            w.Run("ALTER TABLE `c` DROP COLUMN `s`");
                            w.Run(
                                "ALTER TABLE `c` ADD COLUMN `s` varchar(20) GENERATED ALWAYS AS (concat(`uv`, 'x')) VIRTUAL"
                            );
                            w.Step = Rewrite(w, "c", "s");
                        }
                    ),
                ];
                return rows;

                SyncStep Rewrite(W w, string table, string column) =>
                    move ? w.MoveFirst(table, column) : W.Describe(table, column);
            }),
        ];

    /// <summary>既定値が使えない日付の列が在る表へ流す、その列に触らない文（MySQL。どの文も断られる）</summary>
    private static IEnumerable<SyncStatementRow> BesideDateDefaults() =>
        new (string Name, Func<W, SyncStep> Step)[]
        {
            ("describe-table", _ => W.DescribeTable("c")),
            ("describe-column", _ => W.Describe("c", "s")),
            ("move-column", w => w.MoveFirst("c", "s")),
            ("add-column", _ => W.AddColumn("c", S.Nullable("n", "int"))),
            ("alter-same-type", w => w.Alter("c", "uv", null)),
            ("alter-allow-null", w => w.Alter("p", "u", null, nullable: true)),
            ("alter-type", w => w.Alter("c", "uv", "bigint")),
            ("drop-column", _ => W.DropColumn("c", "s")),
            ("drop-primary-key", _ => W.DropKey("c", null, "id")),
            ("drop-unique", _ => W.DropKey("p", "uq_p", "u")),
            ("add-unique", _ => W.AddKey("c", "uq_c", "pid")),
            ("drop-foreign-key", _ => W.DropForeignKey("p", "c", "fk_c", "id", "pid")),
            (
                "add-foreign-key-again",
                w =>
                {
                    w.Before.Add(W.DropForeignKey("p", "c", "fk_c", "id", "pid"));
                    w.LooseBefore = true;
                    return W.AddForeignKey("p", "c", "fk_c", "id", "pid");
                }
            ),
        }
            .SelectMany(c =>
                Refused(
                    [DialectNames.MySql],
                    $"{c.Name}-beside-date-default",
                    "unusable-date-default",
                    w =>
                    {
                        w.Pair();
                        w.UnusableDateDefault("c");
                        w.UnusableDateDefault("p");
                        w.Step = c.Step(w);
                    }
                )
            )
            .Concat(
                Refused(
                    [DialectNames.MySql],
                    "add-primary-key-beside-date-default",
                    "unusable-date-default",
                    w =>
                    {
                        w.Live.Table("t", S.NotNull("a", "int"));
                        w.UnusableDateDefault("t");
                        w.Step = W.AddKey("t", null, "a");
                    }
                )
            )
            // 0000-00-00 のほかの、使える・使えない日付
            .Concat(
                new (string Slug, string Type, string Value, bool Usable)[]
                {
                    ("zero-month", "date", "2020-00-00", false),
                    ("zero-day", "date", "2020-01-00", false),
                    ("day-out-of-month", "date", "2020-02-30", false),
                    ("zero-year", "date", "0000-01-01", true),
                    ("zero-datetime", "datetime", "0000-00-00 00:00:00", false),
                    ("zero-timestamp", "timestamp", "0000-00-00 00:00:00", false),
                }.SelectMany(date =>
                {
                    void Build(W w)
                    {
                        w.Pair();
                        w.DateDefault("c", date.Type, date.Value);
                        w.Step = w.Alter("c", "uv", "bigint");
                    }

                    var name = $"alter-type-beside-{date.Slug}-default";
                    // 既定値が使えても、日付の列を持つ表の行を写す変更は、行の値で断られうる
                    return date.Usable
                        ? Row(
                            [DialectNames.MySql],
                            name,
                            StatementAnswer.MayBeRefused,
                            "row-copy",
                            true,
                            Build
                        )
                        : Refused([DialectNames.MySql], name, "unusable-date-default", Build);
                })
            )
            // その列自身を消す
            .Concat(
                Removal(
                    [DialectNames.MySql],
                    "drop-column-of-zero-date-default",
                    w =>
                    {
                        w.Pair();
                        w.UnusableDateDefault("c");
                        w.Step = W.DropColumn("c", "d");
                    }
                )
            );

    /// <summary>1 つの理由の中で、答えの割れ方を分ける行</summary>
    private static IEnumerable<SyncStatementRow> Splits() =>
        [
            .. Row(
                [DialectNames.MySql],
                "drop-primary-key-beside-dates",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                null,
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = W.DropKey("c", null, "id");
                }
            ),
            .. Row(
                [DialectNames.MySql],
                "drop-unique-beside-dates",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                null,
                w =>
                {
                    w.Live.Table("t", S.Pk("id", "int"), S.NotNull("a", "int"));
                    w.Live.Unique("t", "uq_t", "a");
                    w.Insert("t", "id, a", "1, 1");
                    w.UnusableDates("t");
                    w.Step = W.DropKey("t", "uq_t", "a");
                }
            ),
            // 主キーの無い表では、NOT NULL の列の一意制約が行の並びを決めるので、外すと行を写し直す
            .. Row(
                [DialectNames.MySql],
                "drop-unique-without-primary-key-beside-dates",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                null,
                w =>
                {
                    w.Live.Table("t", S.NotNull("a", "int"));
                    w.Live.Unique("t", "uq_t", "a");
                    w.Insert("t", "a", "1");
                    w.UnusableDates("t");
                    w.Step = W.DropKey("t", "uq_t", "a");
                }
            ),
            .. Row(
                [DialectNames.MySql],
                "drop-column-beside-dates",
                StatementAnswer.MayBeRefused,
                SyncPassingStatements.RemovalReason,
                null,
                w =>
                {
                    w.Pair();
                    w.UnusableDates("c");
                    w.Step = W.DropColumn("c", "s");
                }
            ),
            .. AddNotNull(
                StatementAnswer.Passes,
                "add-not-null-column",
                true,
                "json",
                "text",
                "enum('a','b')",
                "bit(1)",
                "year",
                "tinyint",
                "smallint",
                "mediumint",
                "int",
                "bigint",
                "decimal(10,2)",
                "float",
                "double",
                "char(10)",
                "varbinary(10)",
                "tinytext",
                "mediumtext",
                "longtext",
                "tinyblob",
                "blob",
                "mediumblob",
                "longblob",
                "set('a','b')"
            ),
            .. AddNotNull(
                StatementAnswer.MayBeRefused,
                "not-null-column-type",
                false,
                "date",
                "datetime",
                "point",
                "geometry"
            ),
            .. Passes(
                [DialectNames.MySql],
                "alter-longest-text-beside-dates",
                "longer-text-beside-dates",
                w =>
                {
                    w.Live.Table("t", S.Pk("id", "int"), S.Nullable("v", "varchar(300)"));
                    w.Insert("t", "id, v", "1, 'a'");
                    w.UnusableDates("t");
                    w.Step = w.Alter("t", "v", "varchar(400)");
                }
            ),
            .. MayBeRefused(
                [DialectNames.MySql],
                "alter-plain-index-over-key-limit",
                "length-limit",
                w =>
                {
                    Texts(w, 20, "1, 'a'");
                    w.Index("t", "v");
                    w.Step = w.Alter("t", "v", "varchar(800)");
                }
            ),
            .. Passes(
                [DialectNames.Oracle],
                "alter-trigger-of-column",
                "measured-type-change",
                w =>
                {
                    KeyedInt(w);
                    w.Trigger("t", "a", onColumn: true);
                    w.Step = w.Alter("t", "a", w.Wide);
                }
            ),
            .. Removal(
                [DialectNames.Oracle],
                "drop-column-trigger-of-column",
                w =>
                {
                    KeyedInt(w);
                    w.Trigger("t", "a", onColumn: true);
                    w.Step = W.DropColumn("t", "a");
                }
            ),
            .. Refused(
                Both,
                "drop-column-outbound-composite",
                "outside-foreign-key",
                w =>
                {
                    w.Live.Table(
                        "t",
                        S.Pk("id", w.Int),
                        S.NotNull("a", w.Int),
                        S.NotNull("b", w.Int)
                    );
                    w.Outbound("t", "a", "b");
                    w.Step = W.DropColumn("t", "a");
                }
            ),
            // 値が無ければ通る長いキーに、長い値の行を入れる
            .. new[] { true, false }.SelectMany(primary =>
                Row(
                    [DialectNames.Oracle],
                    $"add-{(primary ? "primary-key" : "unique")}-long-values",
                    StatementAnswer.MayBeRefused,
                    "new-key",
                    false,
                    w =>
                    {
                        w.Live.Table(
                            "t",
                            S.NotNull("a", "VARCHAR2(4000)"),
                            S.NotNull("b", "VARCHAR2(4000)")
                        );
                        w.Insert("t", "a, b", "RPAD('x', 4000, 'x'), RPAD('y', 4000, 'y')");
                        w.Step = W.AddKey("t", primary ? null : "uq_t", "a", "b");
                    }
                )
            ),
            .. OtherNames(),
            .. Unindexable(),
            .. LongOracleKeys(),
            // 計算列が読む列の、NULL の可否だけの変更
            .. Passes(
                Both,
                "alter-allow-null-computed-column",
                "allow-null",
                w =>
                {
                    w.Live.Table("t", S.Pk("id", w.Int), S.NotNull("a", w.Int));
                    w.Computed("t", "a");
                    w.Step = w.Alter("t", "a", null, nullable: true);
                }
            ),
        ];

    /// <summary>行のある表へ、既定値の無い NOT NULL の列を足す文（MySQL）</summary>
    private static IEnumerable<SyncStatementRow> AddNotNull(
        StatementAnswer answer,
        string reason,
        bool? accepted,
        params string[] types
    ) =>
        types.SelectMany(type =>
            Row(
                [DialectNames.MySql],
                $"add-column-not-null-{SyncColumnChangeRows.TypeName(type)}",
                answer,
                reason,
                accepted,
                w =>
                {
                    w.Pair();
                    w.Step = W.AddColumn("c", S.NotNull("n", type));
                }
            )
        );

    /// <summary>型の名前が変わる変更と、列を使う図に入らない物</summary>
    private static IEnumerable<SyncStatementRow> OtherNames()
    {
        const StatementAnswer refused = StatementAnswer.Refused;
        const StatementAnswer unmeasured = StatementAnswer.Unmeasured;
        (
            string Name,
            (StatementAnswer, string, bool?) MySql,
            (StatementAnswer, string, bool?) Oracle,
            Action<W> Add
        )[] uses =
        [
            (
                "single-column-check",
                (StatementAnswer.MayBeRefused, "single-column-check", true),
                (refused, "single-column-check", false),
                w => w.Check("t", "a")
            ),
            (
                "multi-column-check",
                (StatementAnswer.MayBeRefused, "multi-column-check", null),
                (refused, "multi-column-check", false),
                w => w.Check("t", "a", "id")
            ),
            (
                "trigger",
                (StatementAnswer.Passes, "measured-type-change", true),
                (unmeasured, "type-spelling", null),
                w => w.Trigger("t", "a")
            ),
            (
                "view",
                (StatementAnswer.Passes, "measured-type-change", true),
                (unmeasured, "type-spelling", null),
                w => w.View("t", "a")
            ),
            (
                "computed-column",
                (StatementAnswer.MayBeRefused, "computed-column", null),
                (refused, "computed-column", false),
                w => w.Computed("t", "a")
            ),
            (
                "plain-index",
                (StatementAnswer.Passes, "measured-type-change", true),
                (unmeasured, "type-spelling", null),
                w => w.Index("t", "a")
            ),
        ];
        var numbers = uses.SelectMany(use =>
            Both.SelectMany(dialect =>
            {
                var (answer, reason, accepted) =
                    dialect == DialectNames.MySql ? use.MySql : use.Oracle;
                return Row(
                    [dialect],
                    $"alter-other-name-{use.Name}",
                    answer,
                    reason,
                    accepted,
                    w =>
                    {
                        w.Live.Table("t", S.Pk("id", w.Int), S.NotNull("a", w.Int));
                        use.Add(w);
                        w.Step = w.Alter("t", "a", w.Text(20));
                    }
                );
            })
        );
        // 選択肢の型は、数と比べる式の中で番号になる。文字列へ変えると文字の値になり、式の答えが変わる
        var members = uses.Where(use => use.MySql.Item2 != "measured-type-change")
            .SelectMany(use =>
                Row(
                    [DialectNames.MySql],
                    $"alter-enum-{use.Name}",
                    use.MySql.Item1,
                    use.MySql.Item2,
                    use.MySql.Item1 == StatementAnswer.MayBeRefused ? false : null,
                    w =>
                    {
                        w.Live.Table("t", S.Pk("id", "int"), S.NotNull("a", "enum('a','b')"));
                        w.Insert("t", "id, a", "1, 'a'");
                        use.Add(w);
                        w.Step = w.Alter("t", "a", "varchar(20)");
                    }
                )
            );
        return numbers.Concat(members);
    }

    /// <summary>長さの指定なしにはキーの列にできない型へ変える文と、変えた後にキーを付け直す文</summary>
    private static IEnumerable<SyncStatementRow> Unindexable()
    {
        return
        [
            .. Refused(
                Both,
                "alter-key-to-unindexable",
                "unindexable-type",
                w =>
                {
                    Keyed(w, primary: false);
                    w.Step = w.Alter("t", "v", Target(w));
                }
            ),
            .. Refused(
                [DialectNames.MySql],
                "alter-plain-index-to-unindexable",
                "unindexable-type",
                w =>
                {
                    Texts(w, 20, "1, 'a'");
                    w.Index("t", "v");
                    w.Step = w.Alter("t", "v", "text");
                }
            ),
            .. new[] { true, false }.SelectMany(primary =>
                Refused(
                    Both,
                    $"add-{(primary ? "primary-key" : "unique")}-again-over-unindexable",
                    "unindexable-type",
                    w =>
                    {
                        Keyed(w, primary);
                        var unique = primary ? null : "uq_t";
                        w.Before.Add(W.DropKey("t", unique, "v"));
                        w.Before.Add(w.Alter("t", "v", Target(w)));
                        w.Step = W.AddKey("t", unique, "v");
                    }
                )
            ),
        ];

        static string Target(W w) => w.IsMySql ? "text" : "TIMESTAMP(6) WITH TIME ZONE";

        static void Keyed(W w, bool primary)
        {
            w.Live.Table("t", S.NotNull("v", w.IsMySql ? "varchar(20)" : "TIMESTAMP(6)"));

            if (primary)
            {
                w.Live.Col("t", "v").IsPrimaryKey = true;
            }
            else
            {
                w.Live.Unique("t", "uq_t", "v");
            }
        }
    }

    /// <summary>
    /// キー・索引の列の宣言の長さの和が、キーの長さの上限を超える変更と、その後にキーを付け直す文（Oracle）
    /// </summary>
    /// <remarks>
    /// 同じ名前の型を伸ばすだけなら、在る行の値は伸びないので通る。1 文字のバイト数が増える型へ変えると、上限に近い値の行が断らせる。
    /// </remarks>
    private static IEnumerable<SyncStatementRow> LongOracleKeys()
    {
        return
        [
            .. new (string Name, string To, bool Kept)[]
            {
                ("", "VARCHAR2(4000)", true),
                ("-wider-characters", "NVARCHAR2(2000)", false),
            }.SelectMany(change =>
                new bool?[] { false, null }
                    .SelectMany(unique =>
                        Row(
                            [DialectNames.Oracle],
                            $"alter-{(unique is null ? "plain-index" : "key")}-over-key-limit{change.Name}",
                            change.Kept ? StatementAnswer.Passes : StatementAnswer.MayBeRefused,
                            change.Kept ? "measured-type-change" : "length-limit",
                            change.Kept,
                            w =>
                            {
                                Keyed(w, unique);
                                w.Step = w.Alter("t", "a", change.To);
                            }
                        )
                    )
                    .Concat(
                        new[] { true, false }.SelectMany(primary =>
                            Row(
                                [DialectNames.Oracle],
                                $"add-{(primary ? "primary-key" : "unique")}-again-over-key-limit{change.Name}",
                                change.Kept ? StatementAnswer.Passes : StatementAnswer.MayBeRefused,
                                change.Kept ? "key-over-live-key" : "length-limit",
                                change.Kept,
                                w =>
                                {
                                    Keyed(w, primary);
                                    var unique = primary ? null : "uq_t";
                                    w.Before.Add(W.DropKey("t", unique, "a", "b"));
                                    w.Before.Add(w.Alter("t", "a", change.To));
                                    w.Step = W.AddKey("t", unique, "a", "b");
                                }
                            )
                        )
                    )
            ),
        ];

        static void Keyed(W w, bool? primary)
        {
            w.Live.Table("t", S.NotNull("a", "VARCHAR2(2000)"), S.NotNull("b", "VARCHAR2(4000)"));

            switch (primary)
            {
                case true:
                    w.Live.Col("t", "a").IsPrimaryKey = true;
                    w.Live.Col("t", "b").IsPrimaryKey = true;
                    break;
                case false:
                    w.Live.Unique("t", "uq_t", "a", "b");
                    break;
                default:
                    w.Index("t", "a", "b");
                    break;
            }

            w.Insert("t", "a, b", "RPAD('x', 2000, 'x'), RPAD('y', 4000, 'y')");
        }
    }

    /// <summary>列を使う、図に入らない物の全部の種類（同じ名前の型か整数どうしの変更と、列の削除で共有する）</summary>
    private static IEnumerable<SyncStatementRow> Hidden(
        string name,
        Func<W, SyncStep> step,
        bool drop
    )
    {
        // 断らせる方言（ほかの方言では、変更は通り、削除は図に入らない物の無い列と同じ答えになる）
        (string Name, string[] Refusing, Action<W> Add)[] uses =
        [
            ("multi-column-check", drop ? Both : [], w => w.Check("t", "a", "b")),
            ("single-column-check", [], w => w.Check("t", "a")),
            ("trigger", [], w => w.Trigger("t", "a")),
            ("view", [], w => w.View("t", "a")),
            ("computed-column", drop ? Both : [DialectNames.Oracle], w => w.Computed("t", "a")),
            ("plain-index", [], w => w.Index("t", "a")),
            ("plain-index-second", [], w => w.Index("t", "b", "a")),
        ];

        return uses.SelectMany(use =>
            Refused(use.Refusing, $"{name}-{use.Name}", use.Name, w => Build(w, use.Add))
                .Concat(
                    Both.Except(use.Refusing)
                        .SelectMany(dialect =>
                            drop
                                ? Removal([dialect], $"{name}-{use.Name}", w => Build(w, use.Add))
                                : Passes(
                                    [dialect],
                                    $"{name}-{use.Name}",
                                    "measured-type-change",
                                    w => Build(w, use.Add)
                                )
                        )
                )
        );

        void Build(W w, Action<W> add)
        {
            w.Live.Table("t", S.Pk("id", w.Int), S.NotNull("a", w.Int), S.NotNull("b", w.Int));
            w.Insert("t", "id, a, b", "1, 10, 20");
            add(w);
            w.Step = step(w);
        }
    }

    /// <summary>範囲の外の表との外部キーが使う列の、型の変更か削除</summary>
    private static IEnumerable<SyncStatementRow> ReferencedOutside(
        string name,
        Action<W, string> foreignKey,
        bool alter
    )
    {
        var reason = name.EndsWith("outbound", StringComparison.Ordinal)
            ? "outside-foreign-key"
            : "inbound-foreign-key";

        return Both.SelectMany(dialect =>
            alter && dialect == DialectNames.Oracle
                ? Passes([dialect], name, "measured-type-change", Build)
                : Refused([dialect], name, reason, Build)
        );

        void Build(W w)
        {
            KeyedInt(w);
            foreignKey(w, "a");
            w.Step = alter ? w.Alter("t", "a", w.Wide) : W.DropColumn("t", "a");
        }
    }

    private static CreateTableStep Fresh(W w, string type) =>
        W.Create("fresh", S.Pk("id", w.Int), S.Nullable("n", type));

    private static string OverLimit(W w) => w.IsMySql ? "binary(256)" : "CHAR(2001)";

    /// <summary>一意な整数の列 a を持つ表 t</summary>
    private static void KeyedInt(W w)
    {
        w.Live.Table("t", S.Pk("id", w.Int), S.NotNull("a", w.Int));
        w.Live.Unique("t", "uq_t", "a");
    }

    /// <summary>文字列の列 v を持つ表 t</summary>
    private static void Texts(W w, int length, params string[] rows)
    {
        w.Live.Table("t", S.Pk("id", w.Int), S.Nullable("v", w.Text(length)));
        w.Insert("t", "id, v", rows);
    }

    /// <summary>主キーでない <c>AUTO_INCREMENT</c> の列 n を、一意制約だけが支える表 t</summary>
    private static void AutoIncrementUnique(W w)
    {
        w.Live.Table("t", S.Pk("id", "int"), S.NotNull("n", "int"));
        w.Live.Unique("t", "uq_t", "n");
        w.AutoIncrementLater("t", "n");
    }

    private static IEnumerable<SyncStatementRow> Passes(
        string[] dialects,
        string name,
        string reason,
        Action<W> build
    ) => Row(dialects, name, StatementAnswer.Passes, reason, true, build);

    private static IEnumerable<SyncStatementRow> MayBeRefused(
        string[] dialects,
        string name,
        string reason,
        Action<W> build
    ) => Row(dialects, name, StatementAnswer.MayBeRefused, reason, false, build);

    private static IEnumerable<SyncStatementRow> Unmeasured(
        string[] dialects,
        string name,
        string reason,
        Action<W> build
    ) => Row(dialects, name, StatementAnswer.Unmeasured, reason, null, build);

    /// <summary>DB は通すが、「通る」には入れない削除の行</summary>
    private static IEnumerable<SyncStatementRow> Removal(
        string[] dialects,
        string name,
        Action<W> build
    ) =>
        Row(
            dialects,
            name,
            StatementAnswer.MayBeRefused,
            SyncPassingStatements.RemovalReason,
            true,
            build
        );

    /// <summary>必ず断られる行（理由が null なら、参照されるキーを外すときの方言ごとの名前）</summary>
    private static IEnumerable<SyncStatementRow> Refused(
        string[] dialects,
        string name,
        string? reason,
        Action<W> build
    ) =>
        dialects.SelectMany(dialect =>
            Row(
                [dialect],
                name,
                StatementAnswer.Refused,
                reason
                    ?? (dialect == DialectNames.MySql ? "supports-foreign-key" : "referenced-key"),
                false,
                build
            )
        );

    private static IEnumerable<SyncStatementRow> Row(
        string[] dialects,
        string name,
        StatementAnswer answer,
        string reason,
        bool? accepted,
        Action<W> build
    ) =>
        dialects.Select(dialect => new SyncStatementRow(
            dialect,
            name,
            answer,
            reason,
            accepted,
            build
        ));
}
