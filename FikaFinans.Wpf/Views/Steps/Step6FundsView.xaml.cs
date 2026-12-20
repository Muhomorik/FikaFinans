using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 6 tab: one row per fund of the configured company with where its run stands at
/// step 6, the catalyst it was tagged with and how it is exposed, and the selected fund's tagged
/// record and the LLM's rationale beside the grid; bound to
/// <see cref="ViewModels.Steps.Step6FundsViewModel"/>.
/// </summary>
public partial class Step6FundsView : UserControl
{
    public Step6FundsView()
    {
        InitializeComponent();
    }
}
