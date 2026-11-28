using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 5 tab: one row per fund of the configured company with where its run stands at
/// step 5, the macro alignment it got and the theme behind it, and the selected fund's aligned
/// record beside the grid; bound to <see cref="ViewModels.Steps.Step5FundsViewModel"/>.
/// </summary>
public partial class Step5FundsView : UserControl
{
    public Step5FundsView()
    {
        InitializeComponent();
    }
}
