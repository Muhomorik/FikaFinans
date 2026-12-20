using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 2 tab's grid. Adds the metrics step 2 computed for the fund, read from
/// <c>Step02Json</c>. Only the tab view model writes it.
/// </summary>
/// <remarks>
/// The numbers stay numbers, so the grid sorts them as numbers and formats them itself. Null
/// means the metric is missing — no output yet, or the agent left it null (for example a
/// missing snapshot) — and the grid shows it as "—".
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Status} at step {AtStepText,nq}")]
public sealed class Step2FundRowViewModel : FundStepRowViewModel
{
    private Metrics? _metrics;

    public Step2FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.MetricsCalculator)
    {
    }

    /// <summary><c>metrics.sharpe_12w</c>.</summary>
    public decimal? Sharpe12w => _metrics?.Sharpe12w;

    /// <summary><c>metrics.return_12w_compound_pct</c>.</summary>
    public decimal? Return12wPct => _metrics?.Return12wCompoundPct;

    /// <summary><c>metrics.net_return_after_fee_12w_pct</c>: the 12-week return less the fee for 12 weeks.</summary>
    public decimal? NetReturn12wPct => _metrics?.NetReturnAfterFee12wPct;

    /// <summary><c>metrics.ann_volatility_12w_pct</c>.</summary>
    public decimal? Volatility12wPct => _metrics?.AnnVolatility12wPct;

    /// <summary><c>metrics.max_drawdown_12w_pct</c>.</summary>
    public decimal? MaxDrawdown12wPct => _metrics?.MaxDrawdown12wPct;

    /// <summary><c>metrics.return_1y_compound_pct</c>.</summary>
    public decimal? Return1yPct => _metrics?.Return1yCompoundPct;

    /// <summary><c>metrics.total_fee_pct</c>.</summary>
    public decimal? FeePct => _metrics?.TotalFeePct;

    /// <summary>Positive two-week windows out of those counted, as "2/3".</summary>
    public string WindowsText => _metrics is { } m ? $"{m.WindowsPositiveCount}/{m.WindowsTotal}" : Unknown;

    /// <summary>How many data-quality flags are set; null without metrics.</summary>
    public int? QualityFlagCount => _metrics is null ? null : QualityFlags(_metrics.DataQuality).Count;

    /// <summary>"none", or the number of flags set; the grid's Quality column.</summary>
    public string QualityText => QualityFlagCount switch
    {
        null => Unknown,
        0 => "none",
        var n => n.Value.ToString(),
    };

    /// <summary>The flags set, one per line, with the buckets used; the Quality column's tooltip.</summary>
    public string QualityFlagsText => _metrics is null
        ? string.Empty
        : string.Join(Environment.NewLine,
            QualityFlags(_metrics.DataQuality)
                .Append($"buckets used: {_metrics.DataQuality.BucketsUsed}"));

    /// <summary>
    /// The fund's run has started again at step 1. Its claim writes a fresh row, which clears
    /// <c>Step02Json</c> and mints a new run id, so the row goes back to not reached.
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
        _metrics = record?.Metrics;

        RaisePropertyChanged(nameof(Sharpe12w));
        RaisePropertyChanged(nameof(Return12wPct));
        RaisePropertyChanged(nameof(NetReturn12wPct));
        RaisePropertyChanged(nameof(Volatility12wPct));
        RaisePropertyChanged(nameof(MaxDrawdown12wPct));
        RaisePropertyChanged(nameof(Return1yPct));
        RaisePropertyChanged(nameof(FeePct));
        RaisePropertyChanged(nameof(WindowsText));
        RaisePropertyChanged(nameof(QualityFlagCount));
        RaisePropertyChanged(nameof(QualityText));
        RaisePropertyChanged(nameof(QualityFlagsText));
    }

    private static List<string> QualityFlags(MetricsDataQuality quality)
    {
        var flags = new List<string>();
        if (quality.SnapshotMissing) flags.Add("snapshot missing");
        if (quality.SnapshotStaleVsSummary) flags.Add("snapshot stale vs summary");
        if (quality.Sharpe2wIsNan) flags.Add("sharpe 2w is NaN");
        if (quality.Sharpe12wIsNan) flags.Add("sharpe 12w is NaN");
        if (quality.Sharpe1yIsNan) flags.Add("sharpe 1y is NaN");
        return flags;
    }
}
