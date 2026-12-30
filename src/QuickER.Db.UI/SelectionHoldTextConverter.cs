using System.Globalization;
using System.Windows.Data;
using QuickER.Provider;

namespace QuickER.Db.UI;

/// <summary>差分の項目を、初めから選ばない理由と待つ相手の文にする（理由が無ければ空）</summary>
public sealed class SelectionHoldTextConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is SchemaDiffItem item ? ChangeRefusalText.Hold(item) : string.Empty;

    /// <summary>表示専用のため未対応</summary>
    public object ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => throw new NotSupportedException();
}
