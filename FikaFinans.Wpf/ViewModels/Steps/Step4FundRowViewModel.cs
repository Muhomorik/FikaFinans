using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 4 tab's grid. Adds the signal step 4 scored for the fund, the rule that
/// fired, and the four metrics the rules read — each with what it did in the scoring. Read from
/// <c>Step04Json</c>; only the tab view model writes it.
/// </summary>
/// <remarks>
/// The checks come from the stored <c>criteria_evaluation</c> flags rather than the config's
/// thresholds, so a highlighted cell always agrees with what the scorer decided.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Status} {SignalText,nq}")]
public sealed class Step4FundRowViewModel : FundStepRowViewModel
{
    // The values SignalScorerAgent.MissingForUpgrade writes.
    private const string MissingWindow = "3rd_positive_window";
    private const string MissingDrawdown = "drawdown_above_threshold";
    private const string MissingSharpe12w = "sharpe_12w_above_threshold";

    private SignalLabel? _signal;
    private string? _ruleFired;
    private CriteriaEvaluation? _criteria;
    private Metrics? _metrics;

    public Step4FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.SignalScorer)
    {
    }

    /// <summary><c>signal</c>; null until step 4 has scored the fund.</summary>
    public SignalLabel? Signal => _signal;

    public string SignalText => _signal?.ToString() ?? string.Empty;

    /// <summary>True when the scorer left data-quality warnings; the grid marks the signal ⚠.</summary>
    public bool HasQualityWarnings => _criteria?.DataQualityWarnings.Count > 0;

    /// <summary>The data-quality warnings, one per line; the Signal column's tooltip.</summary>
    public string QualityWarningsText => _criteria is { DataQualityWarnings.Count: > 0 } c
        ? string.Join(Environment.NewLine, c.DataQualityWarnings)
        : string.Empty;

    /// <summary><c>rule_fired</c>, as the code the config's taxonomy names it by.</summary>
    public string RuleFired => _ruleFired ?? string.Empty;

    /// <summary>The rule in words; the Rule column's tooltip.</summary>
    public string RuleText => Describe(_ruleFired);

    /// <summary>Positive windows, for sorting; null without metrics.</summary>
    public int? WindowsPositive => _metrics?.WindowsPositiveCount;

    /// <summary>Positive two-week windows out of those counted, as "2/3".</summary>
    public string WindowsText => _metrics is { } m ? $"{m.WindowsPositiveCount}/{m.WindowsTotal}" : string.Empty;

    public Step4RuleCheck WindowsCheck =>
        _criteria?.SellPosLe1 == true ? Step4RuleCheck.SellTrigger
        : IsMissing(MissingWindow) ? Step4RuleCheck.MissingBuy
        : Step4RuleCheck.None;

    public string WindowsToolTip => WindowsCheck switch
    {
        Step4RuleCheck.SellTrigger => "Sell: too few positive windows",
        Step4RuleCheck.MissingBuy => "Buy needs every window positive — missing the 3rd positive window",
        _ => "Positive windows of those counted",
    };

    /// <summary><c>metrics.current_drawdown_pct</c>.</summary>
    public decimal? CurrentDrawdownPct => _metrics?.CurrentDrawdownPct;

    public Step4RuleCheck DrawdownCheck =>
        _criteria?.SellDdLtThreshold == true ? Step4RuleCheck.SellTrigger
        : IsMissing(MissingDrawdown) ? Step4RuleCheck.MissingBuy
        : Step4RuleCheck.None;

    public string DrawdownToolTip => DrawdownCheck switch
    {
        Step4RuleCheck.SellTrigger => "Sell: drawdown deeper than the sell threshold",
        Step4RuleCheck.MissingBuy => "Buy check missing: drawdown deeper than the buy limit",
        _ => "Current drawdown %",
    };

    /// <summary><c>metrics.sharpe_12w</c>.</summary>
    public decimal? Sharpe12w => _metrics?.Sharpe12w;

    /// <summary>No sell trigger reads Sharpe 12w; it can only be the missing buy check.</summary>
    public Step4RuleCheck Sharpe12wCheck =>
        IsMissing(MissingSharpe12w) ? Step4RuleCheck.MissingBuy : Step4RuleCheck.None;

    public string Sharpe12wToolTip => Sharpe12wCheck == Step4RuleCheck.MissingBuy
        ? "Buy check missing: Sharpe 12w below the buy minimum"
        : "Sharpe 12w";

    /// <summary><c>metrics.sharpe_2w</c>; null also when it is NaN.</summary>
    public decimal? Sharpe2w => _metrics?.Sharpe2w;

    /// <summary>No buy check reads Sharpe 2w; it can only fire a sell trigger.</summary>
    public Step4RuleCheck Sharpe2wCheck =>
        _criteria?.SellSharpe2wLt0 == true ? Step4RuleCheck.SellTrigger : Step4RuleCheck.None;

    public string Sharpe2wToolTip => Sharpe2wCheck == Step4RuleCheck.SellTrigger
        ? "Sell: Sharpe 2w below 0"
        : "Sharpe 2w";

    /// <summary>
    /// The panel's one-line "why": the signal, the rule in words, and the missing buy check —
    /// e.g. "Neutral · no rule fired · missing 3rd positive window". Empty until scored.
    /// </summary>
    public string WhyText
    {
        get
        {
            if (_signal is null) return string.Empty;

            var parts = new List<string> { SignalText, RuleText };
            if (_criteria?.MissingForUpgrade is { } missing)
                parts.Add($"missing {missing.Replace('_', ' ')}");
            if (HasQualityWarnings)
                parts.Add($"⚠ {_criteria!.DataQualityWarnings.Count} data-quality warning(s)");

            return string.Join(" · ", parts);
        }
    }

    /// <summary>
    /// The fund's run has started again at step 1. Its claim writes a fresh row, which clears
    /// <c>Step04Json</c> and mints a new run id, so the row goes back to not reached.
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
        // A record from before step 4 has no signal; it shows as not scored, not as Neutral.
        _signal = record?.Signal;
        _ruleFired = record?.RuleFired;
        _criteria = record?.CriteriaEvaluation;
        _metrics = record?.Signal is null ? null : record.Metrics;

        RaisePropertyChanged(nameof(Signal));
        RaisePropertyChanged(nameof(SignalText));
        RaisePropertyChanged(nameof(HasQualityWarnings));
        RaisePropertyChanged(nameof(QualityWarningsText));
        RaisePropertyChanged(nameof(RuleFired));
        RaisePropertyChanged(nameof(RuleText));
        RaisePropertyChanged(nameof(WindowsPositive));
        RaisePropertyChanged(nameof(WindowsText));
        RaisePropertyChanged(nameof(WindowsCheck));
        RaisePropertyChanged(nameof(WindowsToolTip));
        RaisePropertyChanged(nameof(CurrentDrawdownPct));
        RaisePropertyChanged(nameof(DrawdownCheck));
        RaisePropertyChanged(nameof(DrawdownToolTip));
        RaisePropertyChanged(nameof(Sharpe12w));
        RaisePropertyChanged(nameof(Sharpe12wCheck));
        RaisePropertyChanged(nameof(Sharpe12wToolTip));
        RaisePropertyChanged(nameof(Sharpe2w));
        RaisePropertyChanged(nameof(Sharpe2wCheck));
        RaisePropertyChanged(nameof(Sharpe2wToolTip));
        RaisePropertyChanged(nameof(WhyText));
    }

    private bool IsMissing(string check) => _criteria?.MissingForUpgrade == check;

    /// <summary>The <c>rule_fired_taxonomy</c> of <c>config-04-signals.json</c>, in words.</summary>
    private static string Describe(string? rule) => rule switch
    {
        null or "" => string.Empty,
        Domain.Funds.RuleFired.Buy3of3ZeroDd => "all buy criteria met",
        Domain.Funds.RuleFired.SellSharpeNegative => "Sharpe 2w turned negative",
        Domain.Funds.RuleFired.SellDrawdownBreach => "drawdown breached the sell threshold",
        Domain.Funds.RuleFired.SellPosLe1 => "too few positive windows",
        Domain.Funds.RuleFired.SellCombined => "two or more sell triggers fired",
        Domain.Funds.RuleFired.WatchPartialWithMacro => "near-buy with macro tailwind",
        Domain.Funds.RuleFired.NeutralDefault => "no rule fired",
        Domain.Funds.RuleFired.NeutralInsufficient => "too little history",
        Domain.Funds.RuleFired.NeutralConflicting => "buy criteria met, but a sell trigger fired",
        Domain.Funds.RuleFired.NeutralNoData => "no metrics",
        _ => rule,
    };
}
