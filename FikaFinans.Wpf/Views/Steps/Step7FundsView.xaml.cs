using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 7 tab: one row per fund of the configured company with where its run stands at
/// step 7, the three inputs the thesis matrix reads, the verdict and who decided it, and the
/// selected fund's validated record and rationale beside the grid; bound to
/// <see cref="ViewModels.Steps.Step7FundsViewModel"/>.
/// </summary>
public partial class Step7FundsView : UserControl
{
    public Step7FundsView()
    {
        InitializeComponent();
    }
}
