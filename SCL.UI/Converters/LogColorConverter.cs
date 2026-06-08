using Avalonia.Data.Converters;
using Avalonia.Media;
using SCL.Core.Models;

namespace SCL.UI.Converters;

public class LogColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        if (value is LogLevel level)
        {
            return level switch
            {
                LogLevel.Error or LogLevel.GameError => new SolidColorBrush(Color.Parse("#FF5252")),
                LogLevel.Warning => new SolidColorBrush(Color.Parse("#FFD740")),
                LogLevel.Game => new SolidColorBrush(Color.Parse("#90CAF9")),
                _ => new SolidColorBrush(Color.Parse("#B0B0B0"))
            };
        }
        return new SolidColorBrush(Color.Parse("#B0B0B0"));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
