using System.Globalization;
using System.Windows.Data;
using QuickER.Model;
using QuickER.Provider;
using QuickER.ViewModels;

namespace QuickER.Converters;

/// <summary>テーブルの一覧と名前・図の対象の DBMS とスキーマの名前・DBMS の一覧の 5 つから、カードの中身（<see cref="DatabaseObjectCard"/>）を組むコンバーター</summary>
/// <remarks>
/// 一覧の差し替え・テーブルの選び直しと改名・対象の DBMS とスキーマの名前の切替のどれでも束縛が組み直すので、ViewModel は組んだ中身を持たない。
/// </remarks>
public class DatabaseObjectCardConverter : IMultiValueConverter
{
    /// <summary>カードの中身を組む（一覧の無いテーブル・テーブルを選んでいない間は <c>null</c>）</summary>
    public object? Convert(
        object?[] values,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) =>
        values
            is [
                TableDatabaseObjects table,
                string tableName,
                IDatabaseProvider diagram,
                var tableSchema,
                IReadOnlyList<IDatabaseProvider> providers,
            ]
            ? DatabaseObjectCard.Create(
                table,
                tableName,
                diagram.Name,
                tableSchema as string,
                providers,
                TimeZoneInfo.Local
            )
            : null;

    /// <summary>逆変換は非対応</summary>
    public object[] ConvertBack(
        object? value,
        Type[] targetTypes,
        object? parameter,
        CultureInfo culture
    ) => throw new NotSupportedException();
}
