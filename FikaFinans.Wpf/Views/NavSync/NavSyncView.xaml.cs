using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.NavSync;

/// <summary>
/// The NAV Sync tab — the local stand-in for the Azure queue front door. One row per fund
/// with its YieldRaccoon NAV date against the last processed date, then the run its signal
/// started as a dot per step; Refresh and the counted Raise in the header; the selected
/// fund's dates and last run beside them. Bound to <see cref="ViewModels.NavSyncViewModel"/>.
/// </summary>
public partial class NavSyncView : UserControl
{
    public NavSyncView()
    {
        InitializeComponent();
    }
}
