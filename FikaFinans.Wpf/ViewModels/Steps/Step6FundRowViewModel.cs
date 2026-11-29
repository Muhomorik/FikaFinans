using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Macro;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 6 tab's grid. Adds the catalyst step 6 tagged the fund with, how the
/// fund is exposed to it, and the LLM's rationale. Read from <c>Step06Json</c>; only the tab
/// view model writes it.
/// </summary>
/// <remarks>
/// A record read from <c>Step06Json</c> is always step 6's, so a null catalyst on it means
/// "tagged, nothing found" — not exposed, no catalysts that week, no category, or a failed LLM
/// call — never "not run yet".
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Status} {CatalystName,nq}")]
public sealed class Step6FundRowViewModel : FundStepRowViewModel
{
    private SignalLabel? _signal;
    private bool _promoted;
    private FundCatalyst? _catalyst;

    public Step6FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.CatalystTagger)
    {
    }

    /// <summary><c>signal</c> as step 5 left it; step 6 doesn't change it. Context only.</summary>
    public SignalLabel? Signal => _signal;

    /// <summary>The signal, with ↑ when step 5 promoted it to Forming.</summary>
    public string SignalText => _signal is null ? string.Empty
        : _promoted ? $"{_signal} ↑"
        : _signal.ToString()!;

    /// <summary>True when step 6 found a catalyst for the fund.</summary>
    public bool HasCatalyst => _catalyst is not null;

    /// <summary><c>catalyst.name</c>; empty when no catalyst was found.</summary>
    public string CatalystName => _catalyst?.Name ?? string.Empty;

    /// <summary><c>catalyst.rationale</c>, the LLM's reason; the Catalyst column's tooltip.</summary>
    public string RationaleText => _catalyst?.Rationale ?? string.Empty;

    /// <summary><c>catalyst.exposure_type</c>; null when no catalyst was found.</summary>
    public ExposureType? Exposure => _catalyst?.ExposureType;

    public string ExposureText => _catalyst?.ExposureType.ToString() ?? string.Empty;

    /// <summary>Intensity, for sorting; null when no catalyst was found.</summary>
    public Intensity? Intensity => _catalyst?.Intensity;

    /// <summary>
    /// <c>intensity</c> and <c>weeks_active</c> as "high · 8 w". Weeks is step 3's estimate
    /// from the report text, not a count of past weeks, so it rides along here.
    /// </summary>
    public string IntensityText => _catalyst is { } c
        ? $"{IntensityWord(c.Intensity)} · {c.WeeksActive} w"
        : string.Empty;

    /// <summary>
    /// The panel's one-line "why" — e.g. "Hormuz disruption · Direct exposure · high
    /// intensity, 8 weeks active". Empty when no catalyst was found, or before step 6.
    /// </summary>
    public string WhyText => _catalyst is { } c
        ? $"{c.Name} · {c.ExposureType} exposure · {IntensityWord(c.Intensity)} intensity, {c.WeeksActive} {(c.WeeksActive == 1 ? "week" : "weeks")} active"
        : string.Empty;

    /// <summary>
    /// The fund's run has started again at step 1. Its claim writes a fresh row, which clears
    /// <c>Step06Json</c> and mints a new run id, so the row goes back to not reached.
    /// </summary>
    public void MarkRunRestarted()
    {
        Status = FundStepStatus.NotRun;
        RunId = null;
        LastRunText = string.Empty;
        DurationText = string.Empty;
        ErrorText = string.Empty;
        SetOutput(null);
    }

    protected override void OnOutputChanged(FundRecord? record)
    {
        _signal = record?.Signal;
        _promoted = record?.PromotedToForming == true;
        _catalyst = record?.Catalyst;

        RaisePropertyChanged(nameof(Signal));
        RaisePropertyChanged(nameof(SignalText));
        RaisePropertyChanged(nameof(HasCatalyst));
        RaisePropertyChanged(nameof(CatalystName));
        RaisePropertyChanged(nameof(RationaleText));
        RaisePropertyChanged(nameof(Exposure));
        RaisePropertyChanged(nameof(ExposureText));
        RaisePropertyChanged(nameof(Intensity));
        RaisePropertyChanged(nameof(IntensityText));
        RaisePropertyChanged(nameof(WhyText));
    }

    /// <summary>The JSON spelling — low, medium, high.</summary>
    private static string IntensityWord(Domain.Macro.Intensity intensity) => intensity.ToString().ToLowerInvariant();
}
