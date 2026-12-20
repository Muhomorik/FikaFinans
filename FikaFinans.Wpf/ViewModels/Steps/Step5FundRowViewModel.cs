using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Macro;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 5 tab's grid. Adds the macro alignment step 5 found for the fund, the
/// theme it matched and how, and the signal after a possible promotion to Forming. Read from
/// <c>Step05Json</c>; only the tab view model writes it.
/// </summary>
[DebuggerDisplay("{Isin,nq} {Status} {MacroText,nq}")]
public sealed class Step5FundRowViewModel : FundStepRowViewModel
{
    private SignalLabel? _signal;
    private bool _promoted;
    private string? _promotionReason;
    private Domain.Macro.MacroAlignment? _alignment;
    private MatchedTheme? _theme;

    public Step5FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.MacroAligner)
    {
    }

    /// <summary><c>signal</c> after step 5; null until step 5 has aligned the fund.</summary>
    public SignalLabel? Signal => _signal;

    /// <summary>The signal, with ↑ when step 5 promoted it to Forming.</summary>
    public string SignalText => _signal is null ? string.Empty
        : _promoted ? $"{_signal} ↑"
        : _signal.ToString()!;

    /// <summary><c>promoted_to_forming</c>: step 4 said Neutral, step 5 made it Forming.</summary>
    public bool IsPromoted => _promoted;

    /// <summary>The Signal column's tooltip: why it was promoted; empty otherwise.</summary>
    public string SignalToolTip => _promoted
        ? $"Promoted from Neutral: {_promotionReason}"
        : string.Empty;

    /// <summary><c>macro_alignment</c>; null until step 5 has aligned the fund.</summary>
    public Domain.Macro.MacroAlignment? MacroAlignment => _alignment;

    public string MacroText => _alignment?.ToString() ?? string.Empty;

    /// <summary><c>matched_theme.label</c>; empty when no theme matched.</summary>
    public string ThemeLabel => _theme?.Label ?? string.Empty;

    /// <summary><c>matched_theme.id</c>; the Theme column's tooltip.</summary>
    public string ThemeId => _theme?.Id ?? string.Empty;

    /// <summary>How the theme was found: "direct", "LLM", or empty for no match.</summary>
    public string MatchText => _theme?.MatchMethod switch
    {
        MatchMethod.DirectCategory => "direct",
        MatchMethod.LlmAdjacency => "LLM",
        _ => string.Empty,
    };

    public string MatchToolTip => _theme?.MatchMethod switch
    {
        MatchMethod.DirectCategory => "The category is in the theme's affected categories",
        MatchMethod.LlmAdjacency => "No direct match; the LLM picked an adjacent theme",
        _ => string.Empty,
    };

    /// <summary>
    /// The panel's one-line "why": the signal, where it came from, the tailwind and the theme —
    /// e.g. "Forming ↑ · from Neutral · Strong tailwind, direct category · Integrated oil +
    /// inflation hedges". Empty until aligned.
    /// </summary>
    public string WhyText
    {
        get
        {
            if (_alignment is null) return string.Empty;

            var parts = new List<string> { SignalText };
            if (_promoted)
                parts.Add("from Neutral");

            if (_alignment == Domain.Macro.MacroAlignment.None || _theme is not { Label: { } label })
            {
                parts.Add("no theme matched");
            }
            else
            {
                var how = _theme.MatchMethod == MatchMethod.LlmAdjacency ? "found by the LLM" : "direct category";
                parts.Add($"{_alignment} tailwind, {how}");
                parts.Add(label);
            }

            return string.Join(" · ", parts);
        }
    }

    /// <summary>
    /// The fund's run has started again at step 1. Its claim writes a fresh row, which clears
    /// <c>Step05Json</c> and mints a new run id, so the row goes back to not reached.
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
        // A record from before step 5 has no alignment; it shows as not aligned, and its
        // signal stays on step 4's tab.
        var aligned = record?.MacroAlignment is not null;

        _alignment = aligned ? record!.MacroAlignment : null;
        _theme = aligned ? record!.MatchedTheme : null;
        _signal = aligned ? record!.Signal : null;
        _promoted = aligned && record!.PromotedToForming == true;
        _promotionReason = aligned ? record!.PromotionReason : null;

        RaisePropertyChanged(nameof(Signal));
        RaisePropertyChanged(nameof(SignalText));
        RaisePropertyChanged(nameof(IsPromoted));
        RaisePropertyChanged(nameof(SignalToolTip));
        RaisePropertyChanged(nameof(MacroAlignment));
        RaisePropertyChanged(nameof(MacroText));
        RaisePropertyChanged(nameof(ThemeLabel));
        RaisePropertyChanged(nameof(ThemeId));
        RaisePropertyChanged(nameof(MatchText));
        RaisePropertyChanged(nameof(MatchToolTip));
        RaisePropertyChanged(nameof(WhyText));
    }
}
