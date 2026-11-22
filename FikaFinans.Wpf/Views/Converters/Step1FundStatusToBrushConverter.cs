using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using FikaFinans.Wpf.ViewModels.Steps;

namespace FikaFinans.Wpf.Views.Converters;

/// <summary>
/// Maps a <see cref="Step1FundStatus"/> to the theme's status brush, so the Step 1 grid uses
/// the same colours as NAV Sync: running = warning (orange, NAV Sync's Processing), done =
/// success (green), failed = error (red), not run = muted (gray).
/// </summary>
/// <remarks>
/// Looks the brushes up in <c>FikaFinansTheme.xaml</c> rather than repeating their colours,
/// so a theme change reaches the grid too.
/// </remarks>
public sealed class Step1FundStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not Step1FundStatus status) return DependencyProperty.UnsetValue;

        var key = status switch
        {
            Step1FundStatus.Running => "ff.WarningBrush",
            Step1FundStatus.Done => "ff.SuccessBrush",
            Step1FundStatus.Failed => "ff.ErrorBrush",
            _ => "ff.MutedBrush",
        };

        return System.Windows.Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
