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
/// 一覧（<see cref="TableDatabaseObjects"/>）からカードの中身を組む所をここに集め、XAML は並べるだけにする。一覧は書き換えない。
/// 種類の見出しと物の行の文は、同期の画面と共有する <see cref="DatabaseObjectText"/> から引く。
/// </remarks>
public sealed record DatabaseObjectCard(
    string Title,
    IReadOnlyList<DatabaseObjectTextGroup> Groups,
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
        // 印刷の日時と同じ書式（UI の言語と地域に依らない）
        var readAt = TimeZoneInfo
            .ConvertTime(table.ReadAt, timeZone)
            .ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);

        return new DatabaseObjectCard(
            string.Format(
                Strings.Property_DatabaseObjectsHeader,
                DatabaseObjectText.Count(table.Objects)
            ),
            DatabaseObjectText.Group(table.Objects),
            DescribeReadAt(),
            DatabaseObjectText.UnreadNote(table.Dbms)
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

    /// <summary>DBMS の名前が同じか</summary>
    private static bool IsSameDbms(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
