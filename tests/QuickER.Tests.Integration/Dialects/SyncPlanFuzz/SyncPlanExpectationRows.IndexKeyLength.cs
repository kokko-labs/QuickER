using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行：MySQL の、索引のキーか 1 行の長さの上限を超える文を挟んで外して付け直す制約を、計画が名指しする
/// </summary>
/// <remarks>
/// <para>
/// どの行も、参照アクションの変更で外部キー fk_ik を作り直し、その間にキーの列の長さを変える。MySQL はキーの列の合計が 3,072 バイト
/// （<c>utf8mb4</c> の 768 文字）を超える文（1071）と、1 行の列の合計が 65,535 バイトを超える文（1118）を断り、先に外した制約は消えたまま残る。
/// 行の値に依らないので、表は空のまま流す。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>MySQL の型だけの形を、ほかの方言で流さない理由</summary>
    private const string IndexKeyMySqlOnly =
        "計画が長さの上限を見るのは MySQL だけ（ほかの方言は行 plan-index-key-unique-over が、名指ししないことを見る）";

    /// <summary>MySQL がキーの長さで断る文のエラー</summary>
    private const string KeyTooLong = FailedPrefix + "*max key length is 3072 bytes*";

    /// <summary>MySQL が、長さを書かないと索引に入らない列のキーを断る文のエラー</summary>
    private const string KeyWithoutLength =
        FailedPrefix + "*used in key specification without a key length*";

    /// <summary>MySQL が 1 行の長さで断る文のエラー</summary>
    private const string RowTooLarge = FailedPrefix + "*Row size too large*";

    /// <summary>キーの長さを見る列（長さは文字かバイトの数。<c>NewLength</c> が無ければ変えない）</summary>
    /// <param name="Name">列名</param>
    /// <param name="Type">DB の型</param>
    /// <param name="NewLength">図での長さ</param>
    /// <param name="NewType">図での型（型の種類を変えるときだけ）</param>
    /// <param name="Nullable">NULL を許すか</param>
    private sealed record IndexKeyColumn(
        string Name,
        string Type,
        int? NewLength = null,
        string? NewType = null,
        bool Nullable = false
    );

    /// <summary>行が変える列の組と、キーの形</summary>
    private enum KeyShape
    {
        /// <summary>列の並びの一意制約</summary>
        Unique,

        /// <summary>列の並びの主キー</summary>
        PrimaryKey,

        /// <summary>先頭の列が、別の親 ik_q を参照する外部キーの子の列（キーは無い）</summary>
        ForeignKeyChild,

        /// <summary>列を、子の表の外部キーが参照する親 ik_q の主キーに置く</summary>
        ForeignKeyParent,

        /// <summary>列を、子の表の外部キーが参照する親 ik_q の、一意でない索引だけがある列に置く（計画の段だけ）</summary>
        ForeignKeyParentIndex,

        /// <summary>主キーを id から id と列の並びへ変える（外してから付け直す）</summary>
        WidenedPrimaryKey,

        /// <summary>一意制約の列の並びを逆にする（外してから付け直す）</summary>
        ReversedUnique,

        /// <summary>一意制約を、先頭の列だけから列の並びへ広げる（外してから付け直す）</summary>
        WidenedUnique,

        /// <summary>一意制約へ、同じ同期で足す列 z varchar(700) を加える（外してから付け直す）</summary>
        UniqueWithAddedColumn,

        /// <summary>先頭の列だけの一意制約（ほかの列はキーに入らない）</summary>
        UniqueOnFirst,

        /// <summary>キーに入らない列</summary>
        NoKey,

        /// <summary>キーに入らない列と、同じ同期で足す列 z varchar(8000)</summary>
        NoKeyWithAddedColumn,

        /// <summary>キーに入らない列（最後の列は、同じ同期で消す）</summary>
        NoKeyWithDroppedColumn,
    }

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> IndexKeyLengthRows() =>
        [
            // 上限ちょうどと 1 つ超え
            IndexKeyRow(
                "unique-at-limit",
                "一意制約の列を上限ちょうどへ伸ばす",
                KeyShape.Unique,
                [new("a", "varchar(100)", 768)]
            ),
            IndexKeyRow(
                "unique-over",
                "一意制約の列を上限の 1 文字先へ伸ばす",
                KeyShape.Unique,
                [new("a", "varchar(100)", 769)],
                "ik_c.a: varchar(100) → varchar(769)"
            ),
            // NULL の印は数えない
            IndexKeyRow(
                "nullable-at-limit",
                "NULL を許す一意制約の列を上限ちょうどへ伸ばす",
                KeyShape.Unique,
                [new("a", "varchar(100)", 768, Nullable: true)]
            ),
            IndexKeyRow(
                "nullable-over",
                "NULL を許す一意制約の列を上限の 1 文字先へ伸ばす",
                KeyShape.Unique,
                [new("a", "varchar(100)", 769, Nullable: true)],
                "ik_c.a: varchar(100) → varchar(769)"
            ),
            IndexKeyRow(
                "unrelated-column",
                "上限ちょうどのキーがある表の、キーに入らない列を伸ばす",
                KeyShape.UniqueOnFirst,
                [new("a", "varchar(768)"), new("b", "varchar(100)", 200)]
            ),
            // 合計は、どちらの列も上限より短い
            IndexKeyRow(
                "composite-at-limit",
                "複合の一意制約の合計が上限ちょうど",
                KeyShape.Unique,
                [new("a", "varchar(400)"), new("b", "varchar(100)", 368)]
            ),
            IndexKeyRow(
                "composite-over",
                "複合の一意制約の合計が上限を超える",
                KeyShape.Unique,
                [new("a", "varchar(400)"), new("b", "varchar(100)", 369)],
                "ik_c.b: varchar(100) → varchar(369)"
            ),
            // 長さを書かない型のバイト数（数・日時）
            IndexKeyRow(
                "numbers-at-limit",
                "数の列との合計が上限ちょうど",
                KeyShape.Unique,
                Numbers(filler: 6)
            ),
            IndexKeyRow(
                "numbers-over",
                "数の列との合計が上限を 1 バイト超える",
                KeyShape.Unique,
                Numbers(filler: 7),
                "ik_c.a: varchar(100) → varchar(756)"
            ),
            IndexKeyRow(
                "times-at-limit",
                "日時と固定長の列との合計が上限ちょうど",
                KeyShape.Unique,
                Times(filler: 3),
                rowReason: TimesReadd
            ),
            IndexKeyRow(
                "times-over",
                "日時と固定長の列との合計が上限を 1 バイト超える",
                KeyShape.Unique,
                Times(filler: 4),
                "ik_c.a: varchar(100) → varchar(748)",
                rowReason: TimesReadd
            ),
            // 長さを省いた型は、MySQL が当てる長さで数える（char・binary・bit は 1、decimal は 10 桁）
            IndexKeyRow(
                "omitted-lengths-at-limit",
                "長さを省いた型の列との合計が上限より短い",
                KeyShape.Unique,
                OmittedLengths(filler: 1)
            ),
            IndexKeyRow(
                "omitted-lengths-over",
                "長さを省いた型の列との合計が上限を 1 バイト超える",
                KeyShape.Unique,
                OmittedLengths(filler: 2),
                "ik_c.a: varchar(100) → varchar(765)"
            ),
            // 1 文字のバイト数は、DB の今の列の文字集合で数える
            IndexKeyRow(
                "latin1-at-limit",
                "1 文字 1 バイトの列を上限ちょうどへ伸ばす",
                KeyShape.Unique,
                [new("a", "varchar(100) CHARACTER SET latin1", 3072)]
            ),
            IndexKeyRow(
                "latin1-over",
                "1 文字 1 バイトの列を上限の 1 文字先へ伸ばす",
                KeyShape.Unique,
                [new("a", "varchar(100) CHARACTER SET latin1", 3073)],
                "ik_c.a: varchar(100) CHARACTER SET latin1 → varchar(3073) CHARACTER SET latin1"
            ),
            // 同じ同期で文字集合を変えた列は、変えた後の最大のバイト数で数える（どちらの変更も、それだけでは上限を超えない）
            IndexKeyRow(
                "charset-changed-over",
                "同じキーの列の文字集合を変えてから、ほかの列を伸ばす",
                KeyShape.Unique,
                [
                    new(
                        "a",
                        "varchar(700) CHARACTER SET latin1",
                        NewType: "varchar(700) CHARACTER SET utf8mb4"
                    ),
                    new("b", "varchar(50)", 100),
                ],
                "ik_c.b: varchar(50) → varchar(100)",
                rowReason: "ik_c.a: varchar(700) CHARACTER SET latin1 → varchar(700) CHARACTER SET utf8mb4"
            ),
            // キーの種類
            IndexKeyRow(
                "primary-key-over",
                "主キーの列を伸ばす",
                KeyShape.PrimaryKey,
                [new("a", "varchar(100)", 769)],
                "ik_c.a: varchar(100) → varchar(769)"
            ),
            IndexKeyRow(
                "foreign-key-child-over",
                "外部キーの子の列だけを伸ばす（外部キーを外しても索引は残る）",
                KeyShape.ForeignKeyChild,
                [new("a", "varchar(100)", 769)],
                "ik_c.a: varchar(100) → varchar(769), FOREIGN KEY ik_c (a) REFERENCES ik_q (code)"
            ),
            IndexKeyRow(
                "foreign-key-parent-over",
                "外部キーが参照する親の主キーの列だけを伸ばす",
                KeyShape.ForeignKeyParent,
                [new("a", "varchar(100)", 769)],
                "ik_q.a: varchar(100) → varchar(769)"
            ),
            // 一意でない索引は図にも取込の事実にも無いので、外部キーの親の端の列から在るとみなす
            IndexKeyRow(
                "foreign-key-parent-index-over",
                "外部キーが参照する親の列に、一意でない索引だけがある",
                KeyShape.ForeignKeyParentIndex,
                [new("a", "varchar(100)", 769)],
                "ik_q.a: varchar(100) → varchar(769)"
            ),
            IndexKeyRow(
                "primary-key-added-over",
                "外した主キーを、列を加えて付け直す",
                KeyShape.WidenedPrimaryKey,
                [new("a", "varchar(400)"), new("b", "varchar(400)")],
                "PRIMARY KEY ik_c (id, a, b)"
            ),
            // 長さを決められない型。MySQL は長さを書かない索引に入れられない（1170）
            IndexKeyRow(
                "undecidable",
                "外した主キーを、長さを決められない型の列を加えて付け直す",
                KeyShape.WidenedPrimaryKey,
                [new("a", "text")],
                "PRIMARY KEY ik_c (id, a)",
                error: KeyWithoutLength
            ),
            IndexKeyRow(
                "changed-to-undecidable",
                "一意制約の列を、長さを決められない型へ変える",
                KeyShape.Unique,
                [new("a", "varchar(100)", NewType: "text")],
                "ik_c.a: varchar(100) → text",
                error: KeyWithoutLength
            ),
            IndexKeyRow(
                "no-key",
                "キーに入らない列は上限を見ない",
                KeyShape.NoKey,
                [new("a", "varchar(100)", 2000)]
            ),
            // 付け直すキー。列の変更は、一意制約を外した後なので通る
            IndexKeyRow(
                "readded-over",
                "外した一意制約を、伸ばした列へ付け直す",
                KeyShape.ReversedUnique,
                [new("a", "varchar(100)", 700), new("b", "varchar(100)")],
                "UNIQUE ik_c (b, a)"
            ),
            IndexKeyRow(
                "readded-with-live-column-over",
                "外した一意制約を、型を変えない列を加えて付け直す",
                KeyShape.WidenedUnique,
                [new("a", "varchar(400)"), new("b", "varchar(400)")],
                "UNIQUE ik_c (a, b)"
            ),
            IndexKeyRow(
                "readded-with-added-column-over",
                "外した一意制約を、同じ同期で足す列を加えて付け直す",
                KeyShape.UniqueWithAddedColumn,
                [new("a", "varchar(100)")],
                "UNIQUE ik_c (a, z)"
            ),
            // 同じキーの 2 列を変える順。先に縮めれば合計は上限を超えず、先に伸ばせば超える（縮める変更は、上限と別に名指しする）
            IndexKeyRow(
                "shrinks-first",
                "同じキーの列を、縮めてから伸ばす",
                KeyShape.Unique,
                [new("a", "varchar(400)", 100), new("b", "varchar(100)", 400)],
                rowReason: "ik_c.a: varchar(400) → varchar(100)"
            ),
            IndexKeyRow(
                "grows-first",
                "同じキーの列を、伸ばしてから縮める",
                KeyShape.Unique,
                [new("a", "varchar(100)", 400), new("b", "varchar(400)", 100)],
                "ik_c.a: varchar(100) → varchar(400)",
                rowReason: "ik_c.b: varchar(400) → varchar(100)"
            ),
            // 1 行の合計。文字とバイト列の型だけを数える
            IndexKeyRow(
                "row-under",
                "1 行の合計が上限より短い（長さを決められない列は数えない）",
                KeyShape.NoKey,
                [new("a", "varchar(100)", 7000), new("b", "varchar(9000)"), new("c", "text")]
            ),
            IndexKeyRow(
                "row-over",
                "どの列も上限より短く、1 行の合計が上限を超える",
                KeyShape.NoKey,
                [new("a", "varchar(100)", 8000), new("b", "varchar(9000)")],
                "ik_c.a: varchar(100) → varchar(8000)",
                error: RowTooLarge
            ),
            IndexKeyRow(
                "row-one-over",
                "文字とバイト列の合計が上限を 1 バイト超える",
                KeyShape.NoKey,
                [new("a", "varbinary(100)", 5536), new("b", "varbinary(60000)")],
                "ik_c.a: varbinary(100) → varbinary(5536)",
                error: RowTooLarge
            ),
            // MySQL は数・長さの頭も数えるので断るが、計画は知らせない（残る穴。計画の段だけ）
            IndexKeyRow(
                "row-at-limit",
                "文字とバイト列の合計が上限ちょうど（計画が数えない分だけ超える）",
                KeyShape.NoKey,
                [new("a", "varbinary(100)", 5535), new("b", "varbinary(60000)")],
                planOnly: true
            ),
            IndexKeyRow(
                "row-latin1-under",
                "1 文字 1 バイトの列だけの 1 行の合計が上限より短い",
                KeyShape.NoKey,
                [
                    new("a", "varchar(100) CHARACTER SET latin1", 16000),
                    new("b", "varchar(16000) CHARACTER SET latin1"),
                    new("c", "varchar(16000) CHARACTER SET latin1"),
                ]
            ),
            IndexKeyRow(
                "row-added-column-over",
                "列を足して 1 行の合計が上限を超える",
                KeyShape.NoKeyWithAddedColumn,
                [new("a", "varchar(9000)")],
                "ik_c.z: ADD varchar(8000)",
                error: RowTooLarge
            ),
            IndexKeyRow(
                "row-dropped-column",
                "長い列の削除とほかの列の変更（列の変更が削除より先に流れるので、消す前の 1 行の合計で断られる）",
                KeyShape.NoKeyWithDroppedColumn,
                [new("a", "varchar(100)", 8000), new("b", "varchar(9000)")],
                "ik_c.a: varchar(100) → varchar(8000)",
                error: RowTooLarge
            ),
            // 足す表の文。キー（主キー・一意制約）か 1 行の合計が超えると、表を作る文が断られる
            NewTableRow("primary-key-at-limit", "主キーが上限ちょうど", [new("a", "varchar(768)")]),
            NewTableRow(
                "primary-key-over",
                "主キーが上限の 1 文字先",
                [new("a", "varchar(769)")],
                error: KeyTooLong
            ),
            NewTableRow(
                "unique-at-limit",
                "一意制約の合計が上限ちょうど",
                [new("a", "int"), new("b", "varchar(700)"), new("c", "varchar(68)")],
                unique: ["b", "c"]
            ),
            NewTableRow(
                "unique-over",
                "一意制約の合計が上限の 1 文字先",
                [new("a", "int"), new("b", "varchar(700)"), new("c", "varchar(69)")],
                unique: ["b", "c"],
                error: KeyTooLong
            ),
            NewTableRow(
                "undecidable",
                "長さを決められない列の一意制約",
                [new("a", "int"), new("b", "text")],
                unique: ["b"],
                error: KeyWithoutLength
            ),
            NewTableRow(
                "row-over",
                "キーに入らない列で 1 行の合計が超える",
                [new("a", "int"), new("b", "varchar(9000)"), new("c", "varchar(8000)")],
                error: RowTooLarge
            ),
            NewTableRow(
                "row-under",
                "キーに入らない長い列は、1 行の合計が超えなければ通る",
                [new("a", "int"), new("b", "varchar(9000)"), new("c", "varchar(7000)")]
            ),
            // 先に外す制約が無ければ、断られても DB の制約は減らないので名指ししない（計画の段だけ。断られることは primary-key-over が示す）
            NewTableRow(
                "over-without-detached-constraint",
                "主キーが上限の 1 文字先で、先に外す制約が無い",
                [new("a", "varchar(769)")],
                error: KeyTooLong,
                detaches: false
            ),
            NewForeignKeyRow("new-table", "足す表", newTable: true),
            NewForeignKeyRow("added-column", "足す列", newTable: false),
            IndexKeyLongestOracleRow(),
        ];

    /// <summary>数の型の列（42 バイト）と、756 文字へ伸ばす文字列の列と、端数を合わせるバイト列（合計は 3,066 + 端数）</summary>
    private static IndexKeyColumn[] Numbers(int filler) =>
        [
            new("a", "varchar(100)", 756),
            new("n1", "tinyint"),
            new("n2", "smallint"),
            new("n3", "mediumint"),
            new("n4", "int"),
            new("n5", "bigint"),
            new("n6", "decimal(20,4)"),
            new("n7", "float"),
            new("n8", "double"),
            new("n9", "bit(10)"),
            new("n10", $"varbinary({filler})"),
        ];

    /// <summary>日付の列を持つ表の、外部キーの付け直しの文面（使えない日付の行で断られうる。表は空なので断られない）</summary>
    private const string TimesReadd = "FOREIGN KEY ik_c (p_id) REFERENCES ik_p (id)";

    /// <summary>日時と固定長の型の列（77 バイト）と、748 文字へ伸ばす文字列の列と、端数を合わせるバイト列（合計は 3,069 + 端数）</summary>
    private static IndexKeyColumn[] Times(int filler) =>
        [
            new("a", "varchar(100)", 748),
            new("t1", "date"),
            new("t2", "datetime(6)"),
            new("t3", "timestamp(3)"),
            new("t4", "time"),
            new("t5", "year"),
            new("t6", "char(10)"),
            new("t7", "binary(16)"),
            new("t8", $"varbinary({filler})"),
        ];

    /// <summary>長さを省いた型の列（11 バイト）と、上限までの残りを埋める列を持つキー</summary>
    /// <param name="filler">埋める列のバイト数（1 で上限ちょうど）</param>
    private static IndexKeyColumn[] OmittedLengths(int filler) =>
        [
            new("a", "varchar(100)", 765),
            new("o1", "char"),
            new("o2", "binary"),
            new("o3", "bit"),
            new("o4", "decimal"),
            new("o5", $"varbinary({filler})"),
        ];

    /// <summary>表の追加の行 1 本（既定は、参照アクションの変更で外して付け直す外部キー fk_ik の間で、表 ik_n を作る）</summary>
    /// <param name="id">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="columns">足す表の列（先頭の列が主キー）</param>
    /// <param name="unique">足す表の一意制約の列（null なら一意制約なし）</param>
    /// <param name="error">MySQL が断るときの結果の形（null なら通り、名指ししない）</param>
    /// <param name="detaches">外部キー fk_ik を外して付け直すか（偽なら表の追加だけを計画し、名指ししない。実 DB の段は持たない）</param>
    private static ScenarioRow<SyncPlanExpectationInput> NewTableRow(
        string id,
        string description,
        IndexKeyColumn[] columns,
        string[]? unique = null,
        string? error = null,
        bool detaches = true
    )
    {
        var row = Row(
                $"plan-index-key-new-table-{id}",
                $"MySQL の長さの上限: 足す表の{description}",
                DialectNames.MySql
            )
            .LiveWith(w =>
            {
                w.Live.Table("ik_p", S.Pk("id", "int"));
                w.Live.Table("ik_c", S.Pk("id", "int"), S.NotNull("p_id", "int"));
                w.Live.Fk("ik_p", "ik_c", "fk_ik", ("id", "p_id"));
            })
            .TargetFromLive(s =>
            {
                if (detaches)
                {
                    s.Relationships.Single().OnDelete = ForeignKeyReferentialAction.Cascade;
                }

                s.Table(
                    "ik_n",
                    [
                        S.Pk(columns[0].Name, columns[0].Type),
                        .. columns.Skip(1).Select(c => S.NotNull(c.Name, c.Type)),
                    ]
                );

                if (unique is not null)
                {
                    s.Unique("ik_n", "uq_ik_n", unique);
                }
            })
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Excluded.Empty();

                if (error is null || !detaches)
                {
                    e.Warnings.Absent("ConstraintRebuildAround*");
                }
                else
                {
                    e.Warnings.Single(
                        "ConstraintRebuildAroundLengthLimit(ik_c): fk_ik (CREATE TABLE ik_n)"
                    );
                }
            });

        if (detaches)
        {
            row = row.OnRealDatabase(r =>
                r.Expect(e =>
                {
                    if (error is null)
                    {
                        e.Outcome.Exact("committed");
                        e.AfterDiff.Empty();
                    }
                    else
                    {
                        e.Outcome.Exact(error);
                        e.After.Count("fk ik_c fk_ik *", 0);
                    }
                })
            );
        }

        return row.Tagged(
            AllDialects
                .Except([DialectNames.MySql])
                .Aggregate(
                    RowTag.Ledger(BranchAxisLedgerEntries.IndexKeyLengthItem),
                    (tag, dialect) => tag.Except(dialect, IndexKeyMySqlOnly)
                )
        );
    }

    /// <summary>キーの長さの行 1 本</summary>
    /// <param name="id">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="key">キーの形</param>
    /// <param name="columns">キーの列（宣言の順）</param>
    /// <param name="reason">MySQL の計画が、長さの上限の名指しに書く文（null なら名指しせず、MySQL は断らない）</param>
    /// <param name="error">MySQL が断るときの結果の形</param>
    /// <param name="rowReason">MySQL の計画が、既存の行で断られうる文の名指しに書く文（null なら名指ししない）</param>
    /// <param name="planOnly">実 DB の段を持たないか</param>
    private static ScenarioRow<SyncPlanExpectationInput> IndexKeyRow(
        string id,
        string description,
        KeyShape key,
        IndexKeyColumn[] columns,
        string? reason = null,
        string error = KeyTooLong,
        string? rowReason = null,
        bool planOnly = false
    )
    {
        var mySql = DialectNames.MySql;
        string[] dialects = id == "unique-over" ? AllDialects : [mySql];
        var names = columns.Select(c => c.Name).ToArray();
        var fails = reason is not null;
        // 付け直すキー自身も、付ける文が断られれば消える
        string[] detached = key switch
        {
            KeyShape.ReversedUnique or KeyShape.WidenedUnique or KeyShape.UniqueWithAddedColumn =>
            [
                "fk_ik",
                "uq_ik",
            ],
            KeyShape.ForeignKeyChild
            or KeyShape.ForeignKeyParent
            or KeyShape.ForeignKeyParentIndex => ["fk_ik", "fk_ik_q"],
            KeyShape.WidenedPrimaryKey => ["fk_ik", "PRIMARY KEY"],
            _ => ["fk_ik"],
        };
        var onParent = key is KeyShape.ForeignKeyParent or KeyShape.ForeignKeyParentIndex;

        var row = Row(
                $"plan-index-key-{id}",
                $"MySQL の索引のキーの長さの上限: {description}",
                dialects
            )
            .LiveWith(w =>
            {
                var number = X.IntType(w.Capability);
                w.Live.Table("ik_p", S.Pk("id", number));
                w.Live.Table(
                    "ik_c",
                    [
                        key == KeyShape.PrimaryKey ? S.NotNull("id", number) : S.Pk("id", number),
                        S.NotNull("p_id", number),
                        .. columns.Select(c =>
                            key == KeyShape.PrimaryKey
                                ? S.Pk(c.Name, KeyColumnType(w.Capability, c.Type))
                            : c.Nullable ? S.Nullable(c.Name, KeyColumnType(w.Capability, c.Type))
                            : S.NotNull(c.Name, KeyColumnType(w.Capability, c.Type))
                        ),
                    ]
                );
                w.Live.Fk("ik_p", "ik_c", "fk_ik", ("id", "p_id"));

                if (key == KeyShape.ForeignKeyChild)
                {
                    w.Live.Table("ik_q", S.Pk("code", columns[0].Type));
                    w.Live.Fk("ik_q", "ik_c", "fk_ik_q", ("code", names[0]));
                }
                else if (key == KeyShape.ForeignKeyParent)
                {
                    w.Live.Table("ik_q", S.Pk("a", columns[0].Type));
                    w.Live.Fk("ik_q", "ik_c", "fk_ik_q", ("a", "a"));
                }
                else if (key == KeyShape.ForeignKeyParentIndex)
                {
                    w.Live.Table("ik_q", S.Pk("id", number), S.NotNull("a", columns[0].Type));
                    w.Live.UnimportedIndex("ik_q", "a");
                    w.Live.Fk("ik_q", "ik_c", "fk_ik_q", ("a", "a"));
                }
                else if (
                    key
                    is KeyShape.Unique
                        or KeyShape.UniqueOnFirst
                        or KeyShape.ReversedUnique
                        or KeyShape.WidenedUnique
                        or KeyShape.UniqueWithAddedColumn
                )
                {
                    w.Live.Unique(
                        "ik_c",
                        "uq_ik",
                        key is KeyShape.WidenedUnique or KeyShape.UniqueOnFirst ? [names[0]] : names
                    );
                }
            })
            .TargetFromLive(s =>
            {
                foreach (var column in columns)
                {
                    var target = s.Col(onParent ? "ik_q" : "ik_c", column.Name);
                    target.DataType =
                        column.NewType
                        ?? (
                            column.NewLength is { } length
                                ? WithLength(target.DataType, length)
                                : target.DataType
                        );
                }

                if (key == KeyShape.WidenedPrimaryKey)
                {
                    foreach (var name in names)
                    {
                        s.Col("ik_c", name).IsPrimaryKey = true;
                    }

                    s.PrimaryKeyOrder("ik_c", ["id", .. names]);
                }

                var unique = s["ik_c"].UniqueConstraints.SingleOrDefault();

                if (key == KeyShape.ReversedUnique)
                {
                    unique!.ColumnIds.Reverse();
                }
                else if (key == KeyShape.WidenedUnique)
                {
                    unique!.ColumnIds = [.. names.Select(name => s.Col("ik_c", name).Id)];
                }
                else if (key == KeyShape.UniqueWithAddedColumn)
                {
                    var added = S.NotNull("z", "varchar(700)");
                    s["ik_c"].Columns.Add(added);
                    unique!.ColumnIds.Add(added.Id);
                }
                else if (key == KeyShape.NoKeyWithAddedColumn)
                {
                    s["ik_c"].Columns.Add(S.Nullable("z", "varchar(8000)"));
                }
                else if (key == KeyShape.NoKeyWithDroppedColumn)
                {
                    s["ik_c"].Columns.Remove(s.Col("ik_c", names[^1]));
                }

                // SQLite の取込は外部キーの名前を持ち帰らないので、親の表で引く
                var parent = s["ik_p"].Id;
                s.Relationships.Single(r => r.SourceEntityId == parent).OnDelete =
                    ForeignKeyReferentialAction.Cascade;
            })
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Excluded.Empty();

                foreach (var dialect in dialects)
                {
                    e.For(
                        dialect,
                        x =>
                        {
                            foreach (
                                var (kind, text) in new[]
                                {
                                    ("ConstraintRebuildAroundLengthLimit", reason),
                                    ("ConstraintRebuildAroundRowDependentChange", rowReason),
                                }
                            )
                            {
                                if (text is null || dialect != mySql)
                                {
                                    x.Warnings.Absent($"{kind}*");
                                    continue;
                                }

                                foreach (var name in detached)
                                {
                                    x.Warnings.Single($"{kind}(ik_c): {name} ({text})");
                                }
                            }
                        }
                    );
                }
            })
            .Tagged(
                AllDialects
                    .Except(dialects)
                    .Aggregate(
                        RowTag.Ledger(BranchAxisLedgerEntries.IndexKeyLengthItem),
                        (tag, dialect) => tag.Except(dialect, IndexKeyMySqlOnly)
                    )
            );

        // 一意でない索引を参照する外部キーは、サーバーの設定を変えないと作れない（MySQL 8.4 の既定）
        return planOnly || key == KeyShape.ForeignKeyParentIndex
            ? row
            : row.OnRealDatabase(r =>
                r.Expect(e =>
                {
                    foreach (var dialect in dialects)
                    {
                        e.For(
                            dialect,
                            x =>
                            {
                                if (fails && dialect == mySql)
                                {
                                    x.Outcome.Exact(error);
                                    x.After.Count("fk ik_c fk_ik *", 0);
                                }
                                else
                                {
                                    x.Outcome.Exact("committed");
                                    x.AfterDiff.Empty();
                                }
                            }
                        );
                    }
                })
            );
    }

    /// <summary>
    /// 対照：付け直さない外部キーを外した後に、同じ同期で足す表か足す列へ短い外部キーを張る（長さは文の型で数え、決められない列とみなさない）
    /// </summary>
    /// <remarks>
    /// 外部キー fk_ik の子の列の削除だけを選ぶと、計画は fk_ik を暗黙に外して付け直さないので、後ろの文が断られうるなら名指しする。
    /// </remarks>
    /// <param name="id">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="newTable">足す表 ik_n に張るか（偽なら、足す列 ik_c.q_id）</param>
    private static ScenarioRow<SyncPlanExpectationInput> NewForeignKeyRow(
        string id,
        string description,
        bool newTable
    ) =>
        Row(
                $"plan-index-key-foreign-key-on-{id}",
                $"MySQL の索引のキーの長さの上限: {description}へ短い外部キーを張る",
                DialectNames.MySql
            )
            .LiveWith(w =>
            {
                w.Live.Table("ik_p", S.Pk("id", "int"));
                w.Live.Table("ik_c", S.Pk("id", "int"), S.Nullable("p_id", "int"));
                w.Live.Fk("ik_p", "ik_c", "fk_ik", ("id", "p_id"));
            })
            .TargetFromLive(s =>
            {
                s.Relationships.Clear();
                s["ik_c"].Columns.Remove(s.Col("ik_c", "p_id"));

                if (newTable)
                {
                    s.Table("ik_n", S.Pk("id", "int"), S.Nullable("q_id", "int"));
                }
                else
                {
                    s["ik_c"].Columns.Add(S.Nullable("q_id", "int"));
                }

                s.Fk("ik_p", newTable ? "ik_n" : "ik_c", "fk_new", ("id", "q_id"));
            })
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
                e.Warnings.Absent("ConstraintRebuildAround*");
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.AfterDiff.Empty();
                })
            )
            .Tagged(
                AllDialects
                    .Except([DialectNames.MySql])
                    .Aggregate(
                        RowTag.Ledger(BranchAxisLedgerEntries.IndexKeyLengthItem),
                        (tag, dialect) => tag.Except(dialect, IndexKeyMySqlOnly)
                    )
            );

    /// <summary>Oracle の対照：一意制約の列を型の上限まで伸ばしても断られず、名指ししない</summary>
    private static ScenarioRow<SyncPlanExpectationInput> IndexKeyLongestOracleRow() =>
        Row(
                "plan-index-key-longest-oracle",
                "Oracle は、一意制約の列を型の上限まで伸ばす変更を断らない",
                DialectNames.Oracle
            )
            .LiveWith(w =>
            {
                var number = X.IntType(w.Capability);
                w.Live.Table("ik_p", S.Pk("id", number));
                w.Live.Table(
                    "ik_c",
                    S.Pk("id", number),
                    S.NotNull("p_id", number),
                    S.NotNull("a", "VARCHAR2(100)")
                );
                w.Live.Fk("ik_p", "ik_c", "fk_ik", ("id", "p_id"));
                w.Live.Unique("ik_c", "uq_ik", "a");
            })
            .TargetFromLive(s =>
            {
                s.Col("ik_c", "a").DataType = "VARCHAR2(4000)";
                s.Relationships.Single().OnDelete = ForeignKeyReferentialAction.Cascade;
            })
            .Select(X.SelectSelectable)
            .Expect(e =>
            {
                e.Excluded.Empty();
                e.Warnings.Absent("ConstraintRebuildAround*");
            })
            .OnRealDatabase(r =>
                r.Expect(e =>
                {
                    e.Outcome.Exact("committed");
                    e.AfterDiff.Empty();
                })
            )
            .Tagged(
                AllDialects
                    .Except([DialectNames.Oracle])
                    .Aggregate(
                        RowTag.Ledger(BranchAxisLedgerEntries.IndexKeyLengthItem),
                        (tag, dialect) =>
                            tag.Except(
                                dialect,
                                "Oracle の型の上限の行（ほかの方言は行 plan-index-key-unique-over が見る）"
                            )
                    )
            );

    /// <summary>型の表記の長さだけを変える（後ろの文字集合の指定は残す）</summary>
    private static string WithLength(string type, int length)
    {
        var open = type.IndexOf('(', StringComparison.Ordinal);
        var close = type.IndexOf(')', StringComparison.Ordinal);
        return $"{type[..(open + 1)]}{length.ToString(CultureInfo.InvariantCulture)}{KeyLengthUnit(type)}{type[close..]}";
    }

    /// <summary>長さの単位語（Oracle の <c>CHAR</c>。無ければ空）</summary>
    private static string KeyLengthUnit(string type) =>
        type.Contains(" CHAR)", StringComparison.Ordinal) ? " CHAR" : "";

    /// <summary>方言の可変長の文字列の型（MySQL の綴りから。ほかの方言は <c>varchar(100)</c> だけを使う）</summary>
    private static string KeyColumnType(string dialect, string mySqlType) =>
        dialect switch
        {
            DialectNames.SqlServer => "nvarchar(100)",
            DialectNames.Oracle => "VARCHAR2(100 CHAR)",
            _ => mySqlType,
        };
}
