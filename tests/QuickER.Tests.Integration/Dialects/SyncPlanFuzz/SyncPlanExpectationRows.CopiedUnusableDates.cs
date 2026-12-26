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
/// 計画の段と実 DB の段の期待の行：MySQL の、日付の列を持つ表の行を写し直す文を挟んで（か、その文で）付け直す制約を、計画が名指しする
/// </summary>
/// <remarks>
/// <para>
/// 日付と関係の無い列 zd_c.q の型の変更・外部キー fk_zd の付け直し・主キーの解除のどれかを、日付の列を持つ表で流す。MySQL は行を写し直すときに
/// ほかの列の値も確かめるので、使えない日付 0000-00-00 を持つ表のその文を断り（1292）、先に外した fk_zd は消えたまま残る。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>MySQL の型だけの形を、ほかの方言で流さない理由</summary>
    private const string CopiedDatesMySqlOnly =
        "MySQL だけが、行を写し直すときに変えない列の値を確かめ直す（ほかの方言は行 plan-copied-dates-date が、名指ししないことを見る）";

    /// <summary>名指しの文面：外部キー fk_zd を付け直す文</summary>
    private const string CopiedDatesReadd = "FOREIGN KEY zd_c (p_id) REFERENCES zd_p (id)";

    /// <summary>日付の列を持つ表の行が変えるキー</summary>
    private enum CopiedDatesKey
    {
        /// <summary>外部キー fk_zd の参照アクション（外して付け直す）</summary>
        ForeignKeyAction,

        /// <summary>キーは変えない</summary>
        None,

        /// <summary>新しい外部キー fk_zd を足すだけ</summary>
        NewForeignKey,

        /// <summary>子の列ごと消える外部キー fk_zd（付け直さない）と、別の列 n_id に足す新しい外部キー fk_new</summary>
        NewForeignKeyAfterDrop,

        /// <summary>外部キー fk_zd の参照アクションと、日付の列を持つ別の表 zd_k の主キー</summary>
        OtherPrimaryKey,
    }

    /// <summary>行が日付の列を置く表</summary>
    private enum CopiedDatesOwner
    {
        /// <summary>外部キーの子の表 zd_c</summary>
        Child,

        /// <summary>外部キーの親の表 zd_p</summary>
        Parent,

        /// <summary>主キーを変える表 zd_k</summary>
        Other,
    }

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> CopiedUnusableDateRows() =>
        [
            // 日付の列を持つ表の、行を写し直す型の変更（後ろの外部キーの付け直しも、同じ表の行を写し直す）
            CopiedDatesRow(
                "date",
                "date の列を持つ表の型の変更",
                new("date"),
                [CopiedDatesColumn, CopiedDatesReadd],
                refused: true
            ),
            CopiedDatesRow(
                "datetime",
                "datetime の列を持つ表の型の変更",
                new("datetime(3)"),
                [CopiedDatesColumn, CopiedDatesReadd],
                refused: true
            ),
            CopiedDatesRow(
                "timestamp",
                "timestamp の列を持つ表の型の変更",
                new("timestamp"),
                [CopiedDatesColumn, CopiedDatesReadd],
                refused: true
            ),
            CopiedDatesRow(
                "varchar-over-length-prefix",
                "可変長の文字列を、行を写し直す長さへ伸ばす",
                new("date", "varchar(20)", "varchar(100)"),
                [CopiedDatesColumn, CopiedDatesReadd],
                refused: true
            ),
            // 測るまで言い切らない形。末尾へ選択肢を足す変更はその場で済むが、変更の文も名指しに並ぶ（余計な名指しとして受け入れる）
            CopiedDatesRow(
                "enum-appended",
                "選択肢を末尾へ足す変更は、断られなくても名指しに並べる",
                new("date", "enum('a','b')", "enum('a','b','c')", "'a'"),
                [CopiedDatesColumn, CopiedDatesReadd],
                refused: true
            ),
            // その場で済む変更は並べず、付け直しだけを名指しする
            CopiedDatesRow(
                "varchar-in-place",
                "可変長の文字列を、行を写し直さずに済む長さへ伸ばす",
                new("date", "varchar(20)", "varchar(50)"),
                [CopiedDatesReadd],
                refused: true
            ),
            CopiedDatesRow(
                "nullability",
                "型を変えない変更は行の値を確かめ直さない",
                new("date", "int", "int", TargetNullable: true),
                [CopiedDatesReadd],
                refused: true
            ),
            // キーの文
            CopiedDatesRow(
                "foreign-key-action",
                "外部キーの参照アクションだけを変える",
                new("date", "int", "int"),
                [CopiedDatesReadd],
                refused: true
            ),
            CopiedDatesRow(
                "primary-key",
                "日付の列を持つ別の表の主キーを変える（主キーの解除が断られる）",
                new(
                    "date",
                    "int",
                    "int",
                    Key: CopiedDatesKey.OtherPrimaryKey,
                    Owner: CopiedDatesOwner.Other
                ),
                ["PRIMARY KEY zd_k: DROP"],
                refused: true
            ),
            CopiedDatesRow(
                "new-foreign-key-after-drop",
                "付け直さない外部キーを外した後に、新しい外部キーを足す",
                new("date", "int", "int", Key: CopiedDatesKey.NewForeignKeyAfterDrop),
                ["FOREIGN KEY zd_c (n_id) REFERENCES zd_p (id)"],
                refused: true
            ),
            // 同じ同期で足す列。使えない日時で埋まるのは timestamp の NOT NULL だけ。date と datetime の NOT NULL は、行のある表へ足す文
            // そのものが断られ（1292）、その文を名指しするので、足した後の写し直しには数えない
            CopiedDatesRow(
                "added-timestamp",
                "使えない日時で埋まる列を足してから、型を変える",
                new(null, AddedType: "timestamp"),
                [CopiedDatesColumn, CopiedDatesReadd],
                refused: true
            ),
            CopiedDatesRow(
                "added-timestamp-foreign-key-action",
                "使えない日時で埋まる列を足してから、外部キーを付け直す",
                new(null, "int", "int", AddedType: "timestamp"),
                [CopiedDatesReadd],
                refused: true
            ),
            CopiedDatesRow(
                "added-nullable-timestamp",
                "同じ同期で足す、NULL を許す日付の列は数えない（全部 NULL で埋まる）",
                new(null, AddedType: "timestamp", AddedNullable: true),
                [],
                refused: false
            ),
            // 名指ししない対照
            CopiedDatesRow("without-date", "日付の列を持たない表", new(null), [], refused: false),
            CopiedDatesRow("time", "時刻だけの列を持つ表", new("time"), [], refused: false),
            CopiedDatesRow(
                "parent-only",
                "親の表だけが日付の列を持つ（外部キーの追加は親の表を写し直さない）",
                new("date", "int", "int", Owner: CopiedDatesOwner.Parent),
                [],
                refused: false
            ),
            // 断られても、外した制約が無いので失うものが無い
            CopiedDatesRow(
                "without-rebuild",
                "外して付け直す制約が無ければ何も出さない",
                new("date", Key: CopiedDatesKey.None),
                [],
                refused: true
            ),
            CopiedDatesRow(
                "new-foreign-key",
                "新しい外部キーを足すだけなら何も出さない",
                new("date", "int", "int", Key: CopiedDatesKey.NewForeignKey),
                [],
                refused: true
            ),
        ];

    /// <summary>名指しの文面の代わりの印：列 zd_c.q の型の変更（方言ごとの型で書く）</summary>
    private const string CopiedDatesColumn = "zd_c.q";

    /// <summary>日付の列を持つ表の形</summary>
    /// <param name="DateType">DB の表が持つ日付の列の型（null なら持たない。<c>date</c> は全方言・ほかは MySQL の綴り）</param>
    /// <param name="From">列 zd_c.q の今の型（null なら方言の整数）</param>
    /// <param name="To">列 zd_c.q の新しい型（null なら広い整数。今の型と同じなら変えない）</param>
    /// <param name="Value">列 zd_c.q の値のリテラル</param>
    /// <param name="AddedType">同じ同期で足す列の型（null なら足さない）</param>
    /// <param name="AddedNullable">同じ同期で足す列が NULL を許すか</param>
    /// <param name="TargetNullable">列 zd_c.q を NULL 許容にするか</param>
    /// <param name="Key">変えるキー</param>
    /// <param name="Owner">日付の列を置く表</param>
    private sealed record CopiedDatesShape(
        string? DateType,
        string? From = null,
        string? To = null,
        string Value = "1",
        string? AddedType = null,
        bool AddedNullable = false,
        bool TargetNullable = false,
        CopiedDatesKey Key = CopiedDatesKey.ForeignKeyAction,
        CopiedDatesOwner Owner = CopiedDatesOwner.Child
    );

    /// <summary>日付の列を持つ表の行 1 本</summary>
    /// <param name="id">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="shape">表の形</param>
    /// <param name="reasons">MySQL の計画が fk_zd の名指しに並べる文（空なら名指ししない）</param>
    /// <param name="refused">使えない日付の行がある MySQL が、同期を断るか</param>
    private static ScenarioRow<SyncPlanExpectationInput> CopiedDatesRow(
        string id,
        string description,
        CopiedDatesShape shape,
        string[] reasons,
        bool refused
    )
    {
        var mySql = DialectNames.MySql;
        string[] dialects = id == "date" ? AllDialects : [mySql];

        string From(string dialect) => shape.From ?? X.IntType(dialect);
        string To(string dialect) => shape.To ?? WiderOutsideType(X.IntType(dialect));

        Column[] DateOf(string dialect, CopiedDatesOwner owner) =>
            shape.DateType is { } date && shape.Owner == owner
                ? [S.Nullable("d", CopiedDateType(dialect, date))]
                : [];

        // 使えない日付は既定の設定が断るので、断りを警告へ下げて入れる（日付の列を持たない表は、ふつうの行）
        string Insert(string table, string columns, string values, CopiedDatesOwner owner) =>
            shape.DateType is { } date && shape.Owner == owner
                ? $"INSERT IGNORE INTO `{table}` ({columns}, `d`) VALUES ({values}, '{(date == "time" ? "00:00:00" : "0000-00-00")}');"
                : $"INSERT INTO `{table}` ({columns}) VALUES ({values});";

        return Row(
                $"plan-copied-dates-{id}",
                $"日付の列を持つ表の行を写し直す文: {description}",
                dialects
            )
            .LiveWith(w =>
            {
                var number = X.IntType(w.Capability);
                w.Live.Table(
                    "zd_p",
                    [S.Pk("id", number), .. DateOf(w.Capability, CopiedDatesOwner.Parent)]
                );
                w.Live.Table(
                    "zd_c",
                    [
                        S.Pk("id", number),
                        S.NotNull("p_id", number),
                        S.NotNull("q", From(w.Capability)),
                        .. shape.Key == CopiedDatesKey.NewForeignKeyAfterDrop
                            ? new[] { S.Nullable("n_id", number) }
                            : [],
                        .. DateOf(w.Capability, CopiedDatesOwner.Child),
                    ]
                );

                if (shape.Key == CopiedDatesKey.OtherPrimaryKey)
                {
                    w.Live.Table(
                        "zd_k",
                        [
                            S.Pk("id", number),
                            S.NotNull("r", number),
                            .. DateOf(w.Capability, CopiedDatesOwner.Other),
                        ]
                    );
                }

                if (shape.Key != CopiedDatesKey.NewForeignKey)
                {
                    w.Live.Fk("zd_p", "zd_c", "fk_zd", ("id", "p_id"));
                }
            })
            .TargetFromLive(s =>
            {
                var q = s.Col("zd_c", "q");
                q.DataType = shape.To ?? WiderOutsideType(q.DataType);
                q.IsNullable = shape.TargetNullable;

                if (shape.AddedType is { } added)
                {
                    s["zd_c"]
                        .Columns.Add(
                            shape.AddedNullable ? S.Nullable("at", added) : S.NotNull("at", added)
                        );
                }

                switch (shape.Key)
                {
                    case CopiedDatesKey.NewForeignKey:
                        s.Fk("zd_p", "zd_c", "fk_zd", ("id", "p_id"));
                        break;
                    case CopiedDatesKey.NewForeignKeyAfterDrop:
                        s.Relationships.Clear();
                        s["zd_c"].Columns.Remove(s.Col("zd_c", "p_id"));
                        s.Fk("zd_p", "zd_c", "fk_new", ("id", "n_id"));
                        break;
                    case CopiedDatesKey.OtherPrimaryKey:
                        s.Col("zd_k", "r").IsPrimaryKey = true;
                        s.PrimaryKeyOrder("zd_k", ["id", "r"]);
                        s.Relationships.Single().OnDelete = ForeignKeyReferentialAction.Cascade;
                        break;
                    case CopiedDatesKey.ForeignKeyAction:
                        s.Relationships.Single().OnDelete = ForeignKeyReferentialAction.Cascade;
                        break;
                }
            })
            // 子の列ごと消える外部キーは、削除を選ばずに計画の暗黙の削除に任せる（選んだ削除は名指ししない）
            .Select(items =>
            {
                foreach (var item in items)
                {
                    item.IsSelected =
                        item.IsSelectable && item.Kind != SchemaDiffKind.DropForeignKey;
                }
            })
            .Expect(e =>
            {
                e.Excluded.Empty();

                foreach (var dialect in dialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            if (reasons.Length > 0 && dialect == mySql)
                            {
                                var texts = reasons.Select(reason =>
                                    reason == CopiedDatesColumn
                                        ? $"zd_c.q: {From(dialect)} → {To(dialect)}"
                                        : reason
                                );
                                x.Warnings.Single(
                                    $"ConstraintRebuildAroundRowDependentChange(zd_c): fk_zd ({string.Join(", ", texts)})"
                                );
                            }
                            else
                            {
                                x.Warnings.Absent("ConstraintRebuildAround*");
                            }
                        }
                    );
                }
            })
            .OnRealDatabase(r =>
            {
                r.Setup(Insert("zd_p", "`id`", "1", CopiedDatesOwner.Parent), mySql)
                    .Setup(
                        Insert(
                            "zd_c",
                            "`id`, `p_id`, `q`",
                            $"1, 1, {shape.Value}",
                            CopiedDatesOwner.Child
                        ),
                        mySql
                    );

                if (shape.Key == CopiedDatesKey.OtherPrimaryKey)
                {
                    r.Setup(Insert("zd_k", "`id`, `r`", "1, 1", CopiedDatesOwner.Other), mySql);
                }

                var unwarned = refused && reasons.Length == 0;

                if (unwarned)
                {
                    r.ExpectsUnwarnedFailure(
                        "データの都合：日付の列に使えない日付 0000-00-00 がある（計画は列の値を見ない。外した制約が無いので名指しもしない）"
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
                                if (!refused || dialect != mySql)
                                {
                                    x.Outcome.Exact("committed");
                                    x.AfterDiff.Empty();
                                    return;
                                }

                                x.Outcome.Exact(FailedPrefix + "*0000-00-00*");

                                if (unwarned)
                                {
                                    x.Unchanged();
                                }
                                else
                                {
                                    x.After.Count("fk zd_c fk_zd *", 0);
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
                        RowTag.Ledger(BranchAxisLedgerEntries.RowCopyItem),
                        (tag, dialect) => tag.Except(dialect, CopiedDatesMySqlOnly)
                    )
            );
    }

    /// <summary>方言の日付の型（MySQL は形の綴りのまま。Oracle の DATE は時刻も持つ）</summary>
    private static string CopiedDateType(string dialect, string mySqlType) =>
        dialect switch
        {
            DialectNames.MySql => mySqlType,
            DialectNames.Oracle or DialectNames.Sqlite => "DATE",
            _ => "date",
        };
}
