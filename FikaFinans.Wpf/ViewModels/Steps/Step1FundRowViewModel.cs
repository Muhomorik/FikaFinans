using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 1 tab's grid. Adds the two columns step 1 reads from its own record,
/// Layer and Held. Only the tab view model writes it.
/// </summary>
[DebuggerDisplay("{Isin,nq} {Status} at step {AtStepText,nq}")]
public sealed class Step1FundRowViewModel : FundStepRowViewModel
{
    private string _layer = Unknown;
    private string _held = Unknown;

    public Step1FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.DataLoader)
    {
    }

    /// <summary><c>core</c> or <c>active</c>, from the stored step 1 record.</summary>
    public string Layer
    {
        get => _layer;
        private set => SetProperty(ref _layer, value, nameof(Layer));
    }

    /// <summary><c>yes</c> or <c>no</c>, from the stored step 1 record.</summary>
    public string Held
    {
        get => _held;
        private set => SetProperty(ref _held, value, nameof(Held));
    }

    /// <summary>
    /// Step 1 has claimed the fund: its start clears the stored output and mints a new run
    /// id, so the row clears both too.
    /// </summary>
    public override void MarkStarted(DateTimeOffset at)
    {
        base.MarkStarted(at);
        RunId = null;
        SetOutput(null);
    }

    protected override void OnOutputChanged(FundRecord? record)
    {
        Layer = record is null ? Unknown : record.Layer == FundLayer.Core ? "core" : "active";
        Held = record is null ? Unknown : record.CurrentlyHeld ? "yes" : "no";
    }
}
