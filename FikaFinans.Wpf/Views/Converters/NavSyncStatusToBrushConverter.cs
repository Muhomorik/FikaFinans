using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using FikaFinans.Application.Pipeline.Signals;

namespace FikaFinans.Wpf.Views.Converters;

/// <summary>
/// Maps a <see cref="NavSyncStatusKind"/> to a status brush for the NAV Sync
/// grid + legend. Uses the theme's text-safe <c>ff.*TextBrush</c> tokens, which
/// meet WCAG AA (≥ 4.5:1) on white, the panel greys and the grid's selection
/// tint. The will-raise rows (New = blue, Changed = green) pull the eye while
/// Up-to-date (grey) and Processing (amber) recede. The same converter drives
/// the legend, so the two can never drift.
/// </summary>
public sealed class NavSyncStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not NavSyncStatusKind kind) return DependencyProperty.UnsetValue;
        return kind switch
        {
            NavSyncStatusKind.New => Find("ff.InfoTextBrush", 0x0A, 0x5B, 0xA8),
            NavSyncStatusKind.Changed => Find("ff.SuccessTextBrush", 0x15, 0x6A, 0x36),
            NavSyncStatusKind.UpToDate => Find("ff.MutedTextBrush", 0x4F, 0x5A, 0x5C),
            NavSyncStatusKind.Processing => Find("ff.WarningTextBrush", 0x8A, 0x4B, 0x00),
            _ => Find("ff.MutedTextBrush", 0x4F, 0x5A, 0x5C),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();

    /// <summary>The theme brush, or the same colour when the theme isn't loaded (designer).</summary>
    private static Brush Find(string key, byte r, byte g, byte b)
        => System.Windows.Application.Current?.TryFindResource(key) as Brush
           ?? new SolidColorBrush(Color.FromRgb(r, g, b));
}
