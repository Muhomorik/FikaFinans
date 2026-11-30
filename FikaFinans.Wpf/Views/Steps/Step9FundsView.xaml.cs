using System.Windows.Controls;

namespace FikaFinans.Wpf.Views.Steps;

/// <summary>
/// The Step 9 tab: the last universe pass, on a NAV chart first or as one row per fund with
/// its recommendation, conviction, rank, peers and rotation pair; the barrier and the pass in
/// the header; the selected fund's enriched record beside them. Bound to
/// <see cref="ViewModels.Steps.Step9FundsViewModel"/>.
/// </summary>
public partial class Step9FundsView : UserControl
{
    public Step9FundsView()
    {
        InitializeComponent();
    }
}
