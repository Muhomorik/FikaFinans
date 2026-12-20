using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 1 tab: one row per fund of the configured company, with the selected fund's
/// output beside the grid; bound to <see cref="ViewModels.Steps.Step1FundsViewModel"/>.
/// </summary>
public partial class Step1FundsView : UserControl
{
    public Step1FundsView()
    {
        InitializeComponent();
    }
}
