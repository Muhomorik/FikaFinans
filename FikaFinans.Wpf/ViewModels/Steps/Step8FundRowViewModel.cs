using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Macro;
using FikaFinans.Domain.Portfolio;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 8 tab's grid. Adds the four inputs step 8's table reads — signal,
/// thesis, catalyst exposure, and whether the fund is held — beside the recommendation and its
/// reason. Read from <c>Step08Json</c>; only the tab view model writes it.
/// </summary>
/// <remarks>
/// An exit on a fund that isn't held is shown muted with "· not held": step 10 turns it into
/// no action. That repeats one of step 10's rules here; the stored value is unchanged.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Status} {RecommendationText,nq}")]
public sealed class Step8FundRowViewModel : FundStepRowViewModel
{
    private SignalLabel? _signal;
    private bool _promoted;
    private ThesisValidity? _thesis;
    private FundCatalyst? _catalyst;
    private bool _held;
    private decimal? _valueKr;
    private Recommendation? _recommendation;
    private string? _reason;

    public Step8FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.Recommender)
    {
    }

    /// <summary><c>signal</c> as step 7 passed it on; one of the table's four inputs.</summary>
    public SignalLabel? Signal => _signal;

    /// <summary>The signal, with ↑ when step 5 promoted it to Forming.</summary>
    public string SignalText => _signal is null ? string.Empty
        : _promoted ? $"{_signal} ↑"
        : _signal.ToString()!;

    /// <summary><c>thesis_validity</c>; one of the table's four inputs.</summary>
    public ThesisValidity? Thesis => _thesis;

    /// <summary>The thesis, with NotApplicable as "n/a".</summary>
    public string ThesisText => ThesisWord(_thesis);

    /// <summary><c>catalyst.exposure_type</c>; null when step 6 found no catalyst.</summary>
    public ExposureType? Exposure => _catalyst?.ExposureType;

    public string ExposureText => Exposure?.ToString() ?? string.Empty;

    /// <summary><c>catalyst.name</c>, for the Exposure column's tooltip; empty when none.</summary>
    public string CatalystName => _catalyst?.Name ?? string.Empty;

    /// <summary><c>currently_held</c>; one of the table's four inputs.</summary>
    public bool IsHeld => _held;

    /// <summary>"✓" when held, otherwise empty.</summary>
    public string HeldText => _held ? "✓" : string.Empty;

    /// <summary>The held position's value, as the Held column's tooltip; null when not held.</summary>
    public string? HeldToolTip => !_held ? null
        : _valueKr is { } kr ? $"Held — {kr:N0} kr"
        : "Held — value unknown";

    /// <summary><c>recommendation</c>.</summary>
    public Recommendation? Recommendation => _recommendation;

    /// <summary>The recommendation, with "· not held" on an exit with nothing to sell.</summary>
    public string RecommendationText => _recommendation is null ? string.Empty
        : IsUnheldExit ? $"{_recommendation} · not held"
        : _recommendation.ToString()!;

    /// <summary>True for CatalystEntry and MomentumEntry.</summary>
    public bool IsEntry => IsEntryKind(_recommendation);

    /// <summary>True for ThesisExit and MomentumExit on a held fund — a real sell for step 10.</summary>
    public bool IsHeldExit => IsExitKind(_recommendation) && _held;

    /// <summary>True for an exit on a fund that isn't held; step 10 makes it no action.</summary>
    public bool IsUnheldExit => IsExitKind(_recommendation) && !_held;

    /// <summary><c>recommendation_reason</c>: a fixed string from the table.</summary>
    public string ReasonText => _reason ?? string.Empty;

    /// <summary>The Recommendation column's tooltip: the reason, and what step 10 does with an unheld exit.</summary>
    public string? ReasonToolTip => _recommendation is null ? null
        : IsUnheldExit ? $"{ReasonText}. Not held — step 10 makes this no action."
        : ReasonText;

    /// <summary>
    /// The panel's one-line "why" — e.g. "ThesisExit · Weakness, Invalid thesis, Direct
    /// catalyst, not held". Empty before step 8.
    /// </summary>
    public string WhyText => _recommendation is null ? string.Empty
        : $"{_recommendation} · "
          + $"{_signal?.ToString() ?? "no signal"}, "
          + $"{(_thesis is null ? "no" : ThesisWord(_thesis))} thesis, "
          + $"{(_catalyst is { } c ? $"{c.ExposureType} catalyst" : "no catalyst")}, "
          + (_held ? "held" : "not held");

    /// <summary>True for the two entry recommendations.</summary>
    public static bool IsEntryKind(Recommendation? recommendation)
        => recommendation is Domain.Portfolio.Recommendation.CatalystEntry or Domain.Portfolio.Recommendation.MomentumEntry;

    /// <summary>True for the two exit recommendations.</summary>
    public static bool IsExitKind(Recommendation? recommendation)
        => recommendation is Domain.Portfolio.Recommendation.ThesisExit or Domain.Portfolio.Recommendation.MomentumExit;

    /// <summary>
    /// The fund's run has started again at step 1. Its claim writes a fresh row, which clears
    /// <c>Step08Json</c> and mints a new run id, so the row goes back to not reached.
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
        _thesis = record?.ThesisValidity;
        _catalyst = record?.Catalyst;
        _held = record?.CurrentlyHeld == true;
        _valueKr = record?.CurrentValueKr;
        _recommendation = record?.Recommendation;
        _reason = record?.RecommendationReason;

        RaisePropertyChanged(nameof(Signal));
        RaisePropertyChanged(nameof(SignalText));
        RaisePropertyChanged(nameof(Thesis));
        RaisePropertyChanged(nameof(ThesisText));
        RaisePropertyChanged(nameof(Exposure));
        RaisePropertyChanged(nameof(ExposureText));
        RaisePropertyChanged(nameof(CatalystName));
        RaisePropertyChanged(nameof(IsHeld));
        RaisePropertyChanged(nameof(HeldText));
        RaisePropertyChanged(nameof(HeldToolTip));
        RaisePropertyChanged(nameof(Recommendation));
        RaisePropertyChanged(nameof(RecommendationText));
        RaisePropertyChanged(nameof(IsEntry));
        RaisePropertyChanged(nameof(IsHeldExit));
        RaisePropertyChanged(nameof(IsUnheldExit));
        RaisePropertyChanged(nameof(ReasonText));
        RaisePropertyChanged(nameof(ReasonToolTip));
        RaisePropertyChanged(nameof(WhyText));
    }

    private static string ThesisWord(ThesisValidity? thesis) => thesis switch
    {
        null => string.Empty,
        ThesisValidity.NotApplicable => "n/a",
        _ => thesis.ToString()!,
    };
}
