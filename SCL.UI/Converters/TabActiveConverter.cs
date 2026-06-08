using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SCL.UI.Converters;

public class TabActiveConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        var active = value is true;
        return active ? Brush.Parse("#0078D4") : Brush.Parse("Transparent");
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
