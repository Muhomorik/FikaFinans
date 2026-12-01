using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using FikaFinans.Wpf.ViewModels.Steps;

namespace FikaFinans.Wpf.Views.Converters;

/// <summary>
/// Maps a <see cref="FundStepStatus"/> to the theme's text-safe status brush (WCAG AA), so the per-fund step grids
/// use the same colours as NAV Sync: running = warning (orange, NAV Sync's Processing), done =
/// success (green), failed = error (red), not run = muted (gray).
/// </summary>
/// <remarks>
/// Looks the brushes up in <c>FikaFinansTheme.xaml</c> rather than repeating their colours,
/// so a theme change reaches the grids too.
/// </remarks>
public sealed class FundStepStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not FundStepStatus status) return DependencyProperty.UnsetValue;

        var key = status switch
        {
            FundStepStatus.Running => "ff.WarningTextBrush",
            FundStepStatus.Done => "ff.SuccessTextBrush",
            FundStepStatus.Failed => "ff.ErrorTextBrush",
            _ => "ff.MutedTextBrush",
        };

        return System.Windows.Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
