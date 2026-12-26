using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>列の変更の総当たりの次元表・網羅しない組の一覧・台帳の行</summary>
/// <remarks>
/// 1 ケース＝行（<see cref="SyncColumnChangeRow"/>）1 つ。観測は行の宣言だけを読むので DB に触れない。種を持たないので、網羅しない組は
/// 毎回照合する（<see cref="SyncColumnChangeTableTests"/>）。
/// </remarks>
internal static class SyncColumnChangeDimensions
{
    /// <summary>網羅しない組の照合の範囲</summary>
    public const string Scope = "sync-column-changes";

    /// <summary>方言</summary>
    public const string Dialect = "Dialect";

    /// <summary>DB の列の型の種類（列を足す行は足す型）</summary>
    public const string TypeGroup = "TypeGroup";

    /// <summary>既定値の種類</summary>
    public const string Default = "Default";

    /// <summary>変え方</summary>
    public const string Change = "Change";

    /// <summary>行の値</summary>
    public const string Data = "Data";

    /// <summary>外部キーの付け直しの有無</summary>
    public const string ForeignKeyRebuild = "ForeignKeyRebuild";

    /// <summary>型の種類の水準（名前と、その種類の型の名前）</summary>
    private static readonly IReadOnlyDictionary<string, string[]> Groups = new Dictionary<
        string,
        string[]
    >(StringComparer.Ordinal)
    {
        ["Integer"] = ["tinyint", "smallint", "mediumint", "int", "bigint", "integer"],
        ["Decimal"] = ["decimal", "number"],
        ["Floating"] = ["float", "double", "binary_float", "binary_double"],
        ["Bit"] = ["bit"],
        ["Time"] =
        [
            "year",
            "date",
            "time",
            "datetime",
            "timestamp",
            "timestamp with time zone",
            "timestamp with local time zone",
            "interval day to second",
            "interval year to month",
        ],
        ["Text"] =
        [
            "char",
            "varchar",
            "national varchar",
            "varchar2",
            "nvarchar2",
            "rowid",
            "urowid",
            "nchar",
        ],
        ["LongText"] = ["tinytext", "text", "mediumtext", "longtext", "clob", "nclob", "long"],
        ["Choice"] = ["enum", "set"],
        ["Binary"] = ["binary", "varbinary", "raw"],
        ["LongBinary"] = ["tinyblob", "blob", "mediumblob", "longblob", "bfile", "long raw"],
        ["Document"] = ["json", "geometry", "point", "linestring", "xmltype"],
    };

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.SyncPlan,
            [
                new Factor(
                    Dialect,
                    [new Level(DialectNames.MySql), new Level(DialectNames.Oracle)],
                    "方言（DDL が暗黙にコミットする 2 方言。派生クラスごとに 1 つ）"
                ),
                new Factor(
                    TypeGroup,
                    [.. Groups.Keys.Select(name => new Level(name))],
                    "列の型の種類"
                ),
                new Factor(Default, Levels<ColumnDefault>(), "列の既定値の種類"),
                new Factor(
                    Change,
                    [.. Enum.GetValues<ColumnChange>().Select(ChangeLevel)],
                    "列の変え方"
                ),
                new Factor(Data, Levels<ColumnData>(), "表にある行の値"),
                new Factor(
                    ForeignKeyRebuild,
                    [new Level("No"), new Level("Yes")],
                    "同じ同期で、別の表の外部キーを付け直すか"
                ),
            ],
            isValid: IsValid
        );

    /// <summary>網羅しない組の一覧</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.SyncPlan, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.SyncPlan,
            "ColumnChanges",
            "列の変更の総当たり（MySQL と Oracle の列の型・既定値・行の値ごとに、変えた所だけが変わることを実 DB で確かめる）",
            Table,
            SyncColumnChangeRows.Table.Count(),
            [
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeCase.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRunner.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.MySql.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.Oracle.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeRows.Boundaries.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeKnownFailures.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeDimensions.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeTableTests.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncColumnChangeTests.cs",
            ],
            [
                "src/QuickER.Provider/Sync",
                "src/QuickER.Provider.MySql",
                "src/QuickER.Provider.Oracle",
            ]
        );

    /// <summary>行を 1 つ数える</summary>
    public static void Observe(CoverageCounter counter, SyncColumnChangeRow row) =>
        counter.Observe(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Dialect] = row.Dialect,
                [TypeGroup] = GroupOf(row),
                [Default] = row.Default.ToString(),
                [Change] = row.Change.ToString(),
                [Data] = row.Data.ToString(),
                [ForeignKeyRebuild] = row.RebuildsForeignKey ? "Yes" : "No",
            }
        );

    /// <summary>行の型の種類（型の無い列を足す行は文字列に数える）</summary>
    private static string GroupOf(SyncColumnChangeRow row)
    {
        var name = SyncColumnChangeRows.TypeName(
            row.Change == ColumnChange.Add ? row.To : row.From
        );

        if (name.Length == 0)
        {
            return "Text";
        }

        // Oracle の INTEGER は桁の決まった NUMBER なので、整数の種類に数える
        return Groups.Single(group => group.Value.Contains(name)).Key;
    }

    /// <summary>
    /// 変え方の水準（広げる変更は必ず通ると言い切れるかの宣言を、列の追加は既存の行を何で埋めるかの宣言を読む。どちらも関数の宣言で、
    /// 方言の固定の水準にできない）
    /// </summary>
    private static Level ChangeLevel(ColumnChange change) =>
        change switch
        {
            ColumnChange.Widen => new Level(
                nameof(ColumnChange.Widen),
                CapabilitySource(nameof(SyncDialectCapabilities.WidensType))
            ),
            ColumnChange.Add => new Level(
                nameof(ColumnChange.Add),
                CapabilitySource(nameof(SyncDialectCapabilities.FillOfAddedNotNullColumn))
            ),
            _ => new Level(change.ToString()),
        };

    /// <summary>変え方の水準が読む方言の宣言（製品の型のプロパティ）</summary>
    private static AxisMember CapabilitySource(string member) =>
        AxisMember.Property(typeof(SyncDialectCapabilities), member);

    private static List<Level> Levels<T>()
        where T : struct, Enum => [.. Enum.GetNames<T>().Select(name => new Level(name))];

    /// <summary>原理的に起こり得ない組を外す</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        var oracle = Is(Dialect, DialectNames.Oracle);
        var add = Is(Change, nameof(ColumnChange.Add));

        // Oracle にビット列・選択肢の型は無い
        if (oracle && Is(TypeGroup, "Bit", "Choice"))
        {
            return false;
        }

        // Oracle は列の順を変えられず、差分も出さない
        if (oracle && Is(Change, nameof(ColumnChange.Reorder)))
        {
            return false;
        }

        // Oracle の空の文字列は NULL で、更新のたびに今の時刻を入れる指定は無い
        if (
            oracle
            && Is(Default, nameof(ColumnDefault.Empty), nameof(ColumnDefault.CurrentTimeOnUpdate))
        )
        {
            return false;
        }

        // 図は既定値を持たないので、同期が足す列に既定値は付かない
        if (add && assignment.ContainsKey(Default) && !Is(Default, nameof(ColumnDefault.None)))
        {
            return false;
        }

        // 説明・列順は値を変えない
        if (
            Is(Change, nameof(ColumnChange.Describe), nameof(ColumnChange.Reorder))
            && Is(Data, nameof(ColumnData.DoesNotFit))
        )
        {
            return false;
        }

        // 広げる変更は、どの値も入る
        if (Is(Change, nameof(ColumnChange.Widen)) && Is(Data, nameof(ColumnData.DoesNotFit)))
        {
            return false;
        }

        if (!assignment.ContainsKey(TypeGroup) || !assignment.TryGetValue(Default, out var value))
        {
            return true;
        }

        // 型の種類ごとに持てる既定値
        return Enum.Parse<ColumnDefault>(value) switch
        {
            ColumnDefault.None or ColumnDefault.Expression => true,
            ColumnDefault.Literal => !Is(TypeGroup, "Document")
                && (!Is(Dialect, DialectNames.MySql) || !Is(TypeGroup, "LongBinary", "LongText")),
            ColumnDefault.Empty => Is(TypeGroup, "Text", "Choice", "Binary"),
            ColumnDefault.ZeroBytes => Is(TypeGroup, "Bit", "Binary"),
            ColumnDefault.NonAscii or ColumnDefault.Emoji => Is(TypeGroup, "Text", "Choice"),
            ColumnDefault.CurrentTime or ColumnDefault.CurrentTimeOnUpdate => Is(TypeGroup, "Time"),
            ColumnDefault.ExpressionNonAscii => Is(TypeGroup, "Text", "LongText", "Document"),
            _ => throw new ArgumentOutOfRangeException(nameof(assignment)),
        };

        bool Is(string factor, params string[] levels) =>
            assignment.TryGetValue(factor, out var level) && levels.Contains(level);
    }
}
