using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 3 tab: one row per fund of the configured company with where its run stands at
/// step 3 and what its week's macro context says about its category, and the selected fund's
/// week context beside the grid; bound to <see cref="ViewModels.Steps.Step3FundsViewModel"/>.
/// </summary>
public partial class Step3FundsView : UserControl
{
    public Step3FundsView()
    {
        InitializeComponent();
    }
}
