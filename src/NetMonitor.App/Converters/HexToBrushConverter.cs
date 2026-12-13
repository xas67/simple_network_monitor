using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace NetMonitor.App.Converters;

/// <summary>"#RRGGBB" → Brush. Parametre verilirse (0-255) saydamlık olarak uygulanır.</summary>
public sealed class HexToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || hex.Length != 7) return Brushes.Transparent;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            if (parameter is string p && byte.TryParse(p, out var alpha)) color.A = alpha;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch (FormatException)
        {
            return Brushes.Transparent;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
