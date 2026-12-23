using System.Globalization;
using System.Windows.Data;

namespace QuickER.Converters;

/// <summary>複数行の文字を、空白 1 つでつないだ 1 行へ変換するコンバーター</summary>
/// <remarks>
/// 一覧の行の説明に用いる。改行のまま出すと、1 行に切り詰める表示（折り返しなし）でも行の高さが説明の行数だけ伸びる。
/// </remarks>
public class SingleLineTextConverter : IValueConverter
{
    /// <summary>改行を空白 1 つへ畳む（文字でない値は空文字列）</summary>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Join(
            ' ',
            (value as string ?? string.Empty).Split(
                ['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            )
        );

    /// <summary>逆変換は非対応</summary>
    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => throw new NotSupportedException();
}
