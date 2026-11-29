using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 8 tab: one row per fund of the configured company with where its run stands at
/// step 8, the four inputs the recommendation table reads, the recommendation and its reason,
/// and the selected fund's recommended record beside the grid; bound to
/// <see cref="ViewModels.Steps.Step8FundsViewModel"/>.
/// </summary>
public partial class Step8FundsView : UserControl
{
    public Step8FundsView()
    {
        InitializeComponent();
    }
}
