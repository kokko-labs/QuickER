using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Resources;

namespace QuickER.Provider;

/// <summary>データベースにだけある物（<see cref="DatabaseObject"/>）を、種類ごとの見出しと 1 件ずつの行の文言にする</summary>
/// <remarks>
/// <para>
/// 文言はここに 1 つだけ置き、プロパティパネルのカードと同期の画面が同じ文を出す。画面の側は並べ方と飾りだけを決め、種類ごとの文言を持たない。
/// </para>
/// <para>
/// 一覧は画面に出すためだけの情報なので、差分・同期の計画・DDL と C# の生成はこの型を使わない（ソースの規則
/// <c>database-objects-not-read</c>）。
/// </para>
/// </remarks>
public static class DatabaseObjectText
{
    /// <summary>1 つのテーブルの一覧を、種類ごとの見出しと行へまとめる</summary>
    /// <param name="objects">物の一覧</param>
    /// <returns>種類の順の見出しと行（一意のインデックスはインデックスの前。同じ種類の中は一覧の並びのまま）</returns>
    /// <exception cref="ArgumentOutOfRangeException">定義されていない種類（黙って空行にしない）</exception>
    public static IReadOnlyList<DatabaseObjectTextGroup> Group(
        IEnumerable<DatabaseObject> objects
    ) =>
        [
            // 並べ替えは安定なので、同じ種類の中は一覧の並び（名前の順）のまま残る
            .. objects
                .OrderBy(item => item.Kind)
                .ThenByDescending(item => item.IsUnique)
                .GroupBy(TitleOf)
                .Select(group => new DatabaseObjectTextGroup(group.Key, [.. group.Select(ItemOf)])),
        ];

    /// <summary>見出しの件数に数える数</summary>
    /// <param name="objects">物の一覧</param>
    /// <remarks>既定値は 1 つの物に列をまとめて持ち、画面には列の名前が並ぶので、列ごとに 1 件と数える。</remarks>
    public static int Count(IEnumerable<DatabaseObject> objects) =>
        objects.Sum(item => item.Kind == DatabaseObjectKind.ColumnDefault ? item.Columns.Count : 1);

    /// <summary>この DBMS では読まない物の案内（無ければ <c>null</c>）</summary>
    /// <param name="dbms">読み取った DBMS の名前（図のファイルに書かれた、この版が知らない名前でもよい）</param>
    public static string? UnreadNote(string dbms) =>
        string.Equals(dbms, DialectNames.Sqlite, StringComparison.OrdinalIgnoreCase)
            ? Strings.DatabaseObjects_SqliteCheckNotRead
            : null;

    /// <summary>種類の見出し</summary>
    private static string TitleOf(DatabaseObject item) =>
        item.Kind switch
        {
            DatabaseObjectKind.Index when item.IsUnique => Strings.DatabaseObjects_UniqueIndex,
            DatabaseObjectKind.Index => Strings.DatabaseObjects_Index,
            DatabaseObjectKind.Trigger => Strings.DatabaseObjects_Trigger,
            DatabaseObjectKind.CheckConstraint => Strings.DatabaseObjects_CheckConstraint,
            DatabaseObjectKind.ColumnDefault => Strings.DatabaseObjects_ColumnDefault,
            DatabaseObjectKind.InboundForeignKey => Strings.DatabaseObjects_InboundForeignKey,
            DatabaseObjectKind.DisabledConstraint => Strings.DatabaseObjects_DisabledConstraint,
            _ => throw new ArgumentOutOfRangeException(nameof(item), item.Kind, null),
        };

    /// <summary>物 1 つの行</summary>
    private static DatabaseObjectTextItem ItemOf(DatabaseObject item)
    {
        List<string> columns = [.. item.Columns];

        if (item.HasExpression)
        {
            columns.Add(Strings.DatabaseObjects_Expression);
        }

        List<string> marks = [];

        if (item.IsPartial)
        {
            marks.Add(Strings.DatabaseObjects_Partial);
        }

        if (item.IsDisabled)
        {
            marks.Add(Strings.DatabaseObjects_Disabled);
        }

        List<string> targets = [];

        if (item.OtherTable is not null)
        {
            targets.Add(string.Format(Strings.DatabaseObjects_FromTable, item.OtherTable));
        }

        if (columns.Count > 0)
        {
            targets.Add(string.Join(", ", columns));
        }

        return new DatabaseObjectTextItem(item.Name, string.Join(" / ", targets), marks);
    }
}

/// <summary>1 つの種類の物</summary>
/// <param name="Title">種類の見出し</param>
/// <param name="Items">物の行（並べる順）</param>
public sealed record DatabaseObjectTextGroup(
    string Title,
    IReadOnlyList<DatabaseObjectTextItem> Items
);

/// <summary>物 1 つの行</summary>
/// <param name="Name">名前（名前を持たない種類は <c>null</c>）</param>
/// <param name="Target">対象の列か、参照元のテーブル（分からなければ空）</param>
/// <param name="Marks">付いている印の文（一部の行だけ・無効）</param>
public sealed record DatabaseObjectTextItem(
    string? Name,
    string Target,
    IReadOnlyList<string> Marks
);
