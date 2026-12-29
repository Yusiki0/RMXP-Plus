using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace RPGMakerXP.Modern.Controls;

public sealed class EventCommandIndentGuidesConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var indent = value is int level ? Math.Clamp(level, 0, 16) : 0;
        return Enumerable.Range(0, indent);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
