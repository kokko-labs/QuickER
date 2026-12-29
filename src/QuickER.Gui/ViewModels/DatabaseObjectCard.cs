using System.Globalization;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Resources;

namespace QuickER.ViewModels;

/// <summary>プロパティパネルの「データベースにだけある設定」のカードに出す中身</summary>
/// <param name="Title">カードの題（件数つき。畳んでいる間も出す）</param>
/// <param name="Groups">種類ごとの物（並べる順）</param>
/// <param name="ReadAt">読み取った日時の文（図の対象と違う DBMS か、図と違うスキーマから読んだときは、その名前も入る）</param>
/// <param name="UnreadNote">この DBMS では読まない物の案内（無ければ <c>null</c>）</param>
/// <remarks>
/// 一覧（<see cref="TableDatabaseObjects"/>）から画面の文を組む所をここに集め、XAML は並べるだけにする。一覧は書き換えない。
/// </remarks>
public sealed record DatabaseObjectCard(
    string Title,
    IReadOnlyList<DatabaseObjectCardGroup> Groups,
    string ReadAt,
    string? UnreadNote
)
{
    /// <summary>1 つのテーブルの一覧から、カードの中身を組む</summary>
    /// <param name="table">テーブルの一覧</param>
    /// <param name="tableName">テーブルの名前</param>
    /// <param name="diagramDbms">図の対象の DBMS の名前</param>
    /// <param name="diagramTableSchema">図のスキーマの名前（指定が無ければ <c>null</c>）</param>
    /// <param name="providers">DBMS の表示名を引く一覧（無い DBMS は、図のファイルに書かれた名前のまま出す）</param>
    /// <param name="timeZone">日時を出すタイムゾーン</param>
    public static DatabaseObjectCard Create(
        TableDatabaseObjects table,
        string tableName,
        string diagramDbms,
        string? diagramTableSchema,
        IReadOnlyList<IDatabaseProvider> providers,
        TimeZoneInfo timeZone
    )
    {
        // 並べ替えは安定なので、同じ種類の中は一覧の並び（名前の順）のまま残る
        var groups = table
            .Objects.OrderBy(item => item.Kind)
            .ThenByDescending(item => item.IsUnique)
            .GroupBy(item => TitleOf(item))
            .Select(group => new DatabaseObjectCardGroup(group.Key, [.. group.Select(ItemOf)]))
            .ToList();

        // 印刷の日時と同じ書式（UI の言語と地域に依らない）
        var readAt = TimeZoneInfo
            .ConvertTime(table.ReadAt, timeZone)
            .ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);

        return new DatabaseObjectCard(
            string.Format(Strings.Property_DatabaseObjectsHeader, table.Objects.Sum(CountOf)),
            groups,
            DescribeReadAt(),
            IsSameDbms(table.Dbms, DialectNames.Sqlite)
                ? Strings.DatabaseObjects_SqliteCheckNotRead
                : null
        );

        string DescribeReadAt()
        {
            if (!IsSameDbms(table.Dbms, diagramDbms))
            {
                return string.Format(
                    Strings.DatabaseObjects_ReadAtFrom,
                    readAt,
                    providers.FirstOrDefault(p => IsSameDbms(p.Name, table.Dbms))?.DisplayName
                        ?? table.Dbms
                );
            }

            return FindOtherSchema(table, tableName, diagramTableSchema) is { } schema
                ? string.Format(Strings.DatabaseObjects_ReadAtFromSchema, readAt, schema)
                : string.Format(Strings.DatabaseObjects_ReadAt, readAt);
        }
    }

    /// <summary>一覧を読み取ったスキーマのうち、図のテーブルが今指すスキーマと違うもの（同じか、スキーマに依らなければ <c>null</c>）</summary>
    /// <param name="table">テーブルの一覧（図の対象と同じ DBMS から読んだもの）</param>
    /// <param name="tableName">テーブルの名前（スキーマを書いた名前は、図のスキーマの名前に依らない）</param>
    /// <param name="diagramTableSchema">図のスキーマの名前（指定が無ければ <c>null</c>）</param>
    private static string? FindOtherSchema(
        TableDatabaseObjects table,
        string tableName,
        string? diagramTableSchema
    )
    {
        // 図のファイルに書かれた DBMS の名前は、この版が知らないことがある
        if (
            DialectNames.Find(table.Dbms) is not { } dialect
            || DefaultTableSchemas.Find(dialect) is not { } defaultSchema
            || SchemaQualifiedName.IsQualified(tableName)
        )
        {
            return null;
        }

        var readSchema = table.TableSchema ?? defaultSchema;

        return string.Equals(
            readSchema,
            diagramTableSchema ?? defaultSchema,
            StringComparison.Ordinal
        )
            ? null
            : readSchema;
    }

    /// <summary>題の件数に数える数</summary>
    /// <remarks>既定値は 1 つの物に列をまとめて持ち、画面には列の名前が並ぶので、列ごとに 1 件と数える。</remarks>
    private static int CountOf(DatabaseObject item) =>
        item.Kind == DatabaseObjectKind.ColumnDefault ? item.Columns.Count : 1;

    /// <summary>DBMS の名前が同じか</summary>
    private static bool IsSameDbms(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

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
    private static DatabaseObjectCardItem ItemOf(DatabaseObject item)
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

        return new DatabaseObjectCardItem(item.Name, string.Join(" / ", targets), marks);
    }
}

/// <summary>カードの中の、1 つの種類の物</summary>
/// <param name="Title">種類の見出し</param>
/// <param name="Items">物の行（並べる順）</param>
public sealed record DatabaseObjectCardGroup(
    string Title,
    IReadOnlyList<DatabaseObjectCardItem> Items
);

/// <summary>カードの中の物 1 つ</summary>
/// <param name="Name">名前（名前を持たない種類は <c>null</c>）</param>
/// <param name="Target">対象の列か、参照元のテーブル（分からなければ空）</param>
/// <param name="Marks">付いている印の文（一部の行だけ・無効）</param>
public sealed record DatabaseObjectCardItem(
    string? Name,
    string Target,
    IReadOnlyList<string> Marks
);
