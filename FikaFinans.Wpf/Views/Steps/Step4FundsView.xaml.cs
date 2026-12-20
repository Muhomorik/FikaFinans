using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 4 tab: one row per fund of the configured company with where its run stands at
/// step 4, the signal it was scored and the rule inputs that decided it, and the selected
/// fund's scored record beside the grid; bound to <see cref="ViewModels.Steps.Step4FundsViewModel"/>.
/// </summary>
public partial class Step4FundsView : UserControl
{
    public Step4FundsView()
    {
        InitializeComponent();
    }
}
