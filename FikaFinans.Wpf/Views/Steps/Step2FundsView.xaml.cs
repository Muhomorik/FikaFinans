using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 2 tab: one row per fund of the configured company with the metrics step 2 stored
/// for it, and the selected fund's output beside the grid; bound to
/// <see cref="ViewModels.Steps.Step2FundsViewModel"/>.
/// </summary>
public partial class Step2FundsView : UserControl
{
    public Step2FundsView()
    {
        InitializeComponent();
    }
}
