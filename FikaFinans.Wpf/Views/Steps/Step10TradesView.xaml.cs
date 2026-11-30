using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 10 tab: the last portfolio run as a capital strip and one row per fund with its
/// trade, amount and why; the run and Send to bank in the header; the selected fund's trade,
/// gate and sizing beside them. Bound to <see cref="ViewModels.Steps.Step10TradesViewModel"/>.
/// </summary>
public partial class Step10TradesView : UserControl
{
    public Step10TradesView()
    {
        InitializeComponent();
    }
}
