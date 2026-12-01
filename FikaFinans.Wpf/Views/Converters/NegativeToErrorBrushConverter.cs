using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace FikaFinans.Wpf.Views.Converters;

/// <summary>
/// Colours a negative number with the theme's text-safe error brush (WCAG AA), so a losing return or a negative
/// Sharpe stands out in a grid. Anything else — zero, positive, null — keeps the cell's own
/// foreground.
/// </summary>
/// <remarks>
/// Looks the brush up in <c>FikaFinansTheme.xaml</c> rather than repeating its colour, as
/// <see cref="FundStepStatusToBrushConverter"/> does.
/// </remarks>
public sealed class NegativeToErrorBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var negative = value switch
        {
            decimal d => d < 0,
            double d => d < 0,
            int i => i < 0,
            _ => false,
        };

        if (!negative) return DependencyProperty.UnsetValue;

        return System.Windows.Application.Current?.TryFindResource("ff.ErrorTextBrush") as Brush ?? Brushes.Red;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
