using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 列の変更の総当たりの行：MySQL と Oracle の列の型・既定値・行の値ごとに、列を変える同期を 1 つずつ流す
/// </summary>
/// <remarks>
/// <para>
/// 列を書き直す文は、MySQL では実行時にカタログから組み直した定義を、Oracle では型と NULL の可否だけを持つ。壊れ方は型と既定値の組で
/// 決まるので、型の形（<see cref="ColumnShape"/>）を 1 度だけ書き、型を変えない変え方（説明・列順・NULL の可否）の行をそこから作る。
/// 型を変える行と列を足す行は、組ごとに手で書く。
/// </para>
/// <para>
/// 期待は実 DB の答えを手で書いたもので、製品の宣言から作らない。
/// </para>
/// </remarks>
internal static partial class SyncColumnChangeRows
{
    /// <summary>表の名前（行 Id の写しの表の名前）</summary>
    public const string TableName = "SyncColumnChanges";

    /// <summary>表</summary>
    public static ScenarioTable<SyncColumnChangeRow> Table { get; } =
        new(
            EngineIds.SyncPlan,
            MySqlRows()
                .Concat(OracleRows())
                .Select(row => new ScenarioRow<SyncColumnChangeRow>(
                    row.Id,
                    null,
                    $"{row.Dialect} の列の変更：{row.Change} {row.From} {row.Attributes} → {row.To}",
                    row
                )
                {
                    Tag = row.LedgerItem is { } item ? RowTag.Ledger(item) : null,
                })
        );

    /// <summary>方言の行</summary>
    public static IReadOnlyList<SyncColumnChangeRow> For(string dialect) =>
        [.. Table.Select(row => row.Input).Where(row => row.Dialect == dialect)];

    /// <summary>型を変えない変え方の行を作る元になる、DB の列の形</summary>
    /// <param name="Slug">行の Id の後ろ</param>
    /// <param name="Type">型</param>
    /// <param name="Attributes">型の後ろの定義</param>
    /// <param name="Default">既定値の種類</param>
    /// <param name="Value">既定値だけの行を入れて読んだ値</param>
    /// <param name="Rows">行の値（SQL のリテラル）</param>
    private sealed record ColumnShape(
        string Slug,
        string Type,
        string Attributes = "",
        ColumnDefault Default = ColumnDefault.None,
        string Value = SyncColumnChangeRunner.NullValue,
        params string[] Rows
    )
    {
        /// <summary>enum・set の選択肢</summary>
        public IReadOnlyList<string> Members { get; init; } = [];

        /// <summary>列の定義を正しく書き直せないので、列を書き直す変更を計画が外すか</summary>
        public bool Withheld { get; init; }

        /// <summary>この形から行を作る変え方</summary>
        public IReadOnlyList<ColumnChange> Changes { get; init; } = [ColumnChange.Describe];
    }

    /// <summary>形から、型を変えない行を作る</summary>
    private static IEnumerable<SyncColumnChangeRow> FromShape(string dialect, ColumnShape shape) =>
        shape.Changes.Select(change =>
        {
            var notNull = shape.Attributes.Contains("NOT NULL", StringComparison.Ordinal);

            return new SyncColumnChangeRow
            {
                Id = $"{dialect}-{ChangeSlug(change)}-{shape.Slug}",
                Dialect = dialect,
                Change = change,
                From = shape.Type,
                Attributes = shape.Attributes,
                Default = shape.Default,
                DefaultValue =
                    change != ColumnChange.Nullability || shape.Default != ColumnDefault.None
                        ? shape.Value
                    // 既定値の無い列は、NULL の可否を変えると、列を省いた行の扱いが変わる
                    : notNull ? SyncColumnChangeRunner.NullValue
                    : SyncColumnChangeRunner.RequiredValue,
                DefaultValueBefore = shape.Value,
                Values = shape.Rows,
                Data = shape.Rows.Length == 0 ? ColumnData.None : ColumnData.Fits,
                Members = shape.Members,
                Outcome = shape.Withheld ? ColumnOutcome.Withheld : ColumnOutcome.Applied,
                TargetNullable = change == ColumnChange.Nullability ? notNull : !notNull,
            };
        });

    /// <summary>型を変える行</summary>
    private static SyncColumnChangeRow TypeChange(
        string dialect,
        ColumnChange change,
        string slug,
        string from,
        string to,
        params string[] rows
    ) =>
        new()
        {
            Id = $"{dialect}-{ChangeSlug(change)}-{slug}",
            Dialect = dialect,
            Change = change,
            From = from,
            To = to,
            Values = rows,
            Data = rows.Length == 0 ? ColumnData.None : ColumnData.Fits,
        };

    /// <summary>どの値も入るが、計画は証明しない型の種類の変更にする</summary>
    private static SyncColumnChangeRow FitsWithoutProof(this SyncColumnChangeRow row) =>
        row with
        {
            FitsEveryValue = true,
            DeclarationMayOverCount = true,
        };

    /// <summary>DB が断る形にする</summary>
    /// <param name="row">行</param>
    /// <param name="error">エラーの文の断片</param>
    private static SyncColumnChangeRow Refused(this SyncColumnChangeRow row, string error) =>
        row with
        {
            Outcome = ColumnOutcome.Refused,
            Error = error,
            Data = ColumnData.DoesNotFit,
        };

    /// <summary>同じ同期で外部キーを 1 本付け直す行と、付け直さない行の 2 行にする</summary>
    private static IEnumerable<SyncColumnChangeRow> WithAndWithoutForeignKey(
        this SyncColumnChangeRow row
    ) => [row, row.WithForeignKey()];

    /// <summary>同じ同期で外部キーを 1 本付け直す行にする</summary>
    private static SyncColumnChangeRow WithForeignKey(this SyncColumnChangeRow row) =>
        row with
        {
            Id = row.Id + "-with-fk",
            RebuildsForeignKey = true,
        };

    /// <summary>列を足す行</summary>
    private static SyncColumnChangeRow Add(
        string dialect,
        string slug,
        string to,
        bool nullable,
        string value,
        int rows
    ) =>
        new()
        {
            Id = $"{dialect}-add-{slug}",
            Dialect = dialect,
            Change = ColumnChange.Add,
            To = to,
            TargetNullable = nullable,
            DefaultValue = value,
            Values = [.. Enumerable.Repeat("", rows)],
            Data = rows == 0 ? ColumnData.None : ColumnData.Fits,
        };

    private static string ChangeSlug(ColumnChange change) =>
        change switch
        {
            ColumnChange.Describe => "describe",
            ColumnChange.Reorder => "reorder",
            ColumnChange.Nullability => "nullability",
            ColumnChange.Widen => "widen",
            ColumnChange.Narrow => "narrow",
            ColumnChange.OtherKind => "convert",
            ColumnChange.Add => "add",
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };

    /// <summary>
    /// 型の表記の名前（小文字・引数と <c>unsigned</c> などの修飾語を落とし、語の間の空白は 1 つ）
    /// </summary>
    /// <param name="type">型の表記</param>
    public static string TypeName(string type)
    {
        var name = QuotedPattern().Replace(type.ToLowerInvariant(), "");
        name = ArgumentsPattern().Replace(name, " ");
        name = ModifiersPattern().Replace(name, " ");
        return string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>enum・set の選択肢（中の括弧を引数の終わりと読まないように、先に落とす）</summary>
    [GeneratedRegex("'([^']|'')*'", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedPattern();

    [GeneratedRegex(@"\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex ArgumentsPattern();

    [GeneratedRegex(
        $@"\b({MisplacedWord}|unsigned|signed|zerofill|character set [a-z0-9]+|collate [a-z0-9_]+)\b",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex ModifiersPattern();
}
