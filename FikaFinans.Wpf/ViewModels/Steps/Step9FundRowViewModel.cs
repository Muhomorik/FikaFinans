using System.Diagnostics;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline.Configs;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Domain.Portfolio;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>Where a fund stands against step 9's barrier.</summary>
public enum Step9BarrierStatus
{
    /// <summary>Through steps 1–8 on its latest trading date; the pass can read it.</summary>
    Through,

    /// <summary>Not through step 8 yet — running, or a new trading date not run. Holds the pass back.</summary>
    Holding,

    /// <summary>Its run failed on its latest trading date. Doesn't hold the pass, but drops out of it.</summary>
    LeftOut,
}

/// <summary>One of the five conviction parts: its score, its weight, and what it adds.</summary>
/// <param name="Name">The part, as the panel names it.</param>
/// <param name="Score">The part's score, 0–1, as the record stores it.</param>
/// <param name="Weight">The part's weight from the config the tab read.</param>
[DebuggerDisplay("{Name,nq} {Score} × {Weight}")]
public sealed record Step9BreakdownLine(string Name, decimal Score, decimal Weight)
{
    /// <summary>What the part adds to the conviction: score × weight.</summary>
    public decimal Points => Score * Weight;

    public string ScoreText => $"{Score:0.00}";
    public string WeightText => $"× {Weight:0.00}";
    public string PointsText => $"{Points:0.000}";

    /// <summary>The score as a 0–100 bar length.</summary>
    public double ScorePercent => (double)Math.Clamp(Score, 0m, 1m) * 100;
}

/// <summary>A peer an entry could be swapped for, with the LLM's line on how it differs.</summary>
[DebuggerDisplay("{Name,nq}")]
public sealed record Step9PeerItem(string Isin, string Name, string Differentiator)
{
    /// <summary>The differentiator, or why there is none: a failed LLM call leaves it empty.</summary>
    public string DifferentiatorText => string.IsNullOrWhiteSpace(Differentiator)
        ? "(no differentiator: the LLM call failed)"
        : Differentiator;
}

/// <summary>
/// One fund in the Step 9 tab's grid: the fund as the NAV source lists it, where it stands
/// against the barrier, and what the last pass — stored or debug — added to its record.
/// Only the tab view model writes it.
/// </summary>
/// <remarks>
/// Not a <see cref="FundStepRowViewModel"/>: step 9 has no per-fund run, so there is no run
/// status, run time or error to show per row. The recommendation reads as on step 8.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Barrier} {RecommendationText,nq} {ConvictionText,nq}")]
public sealed class Step9FundRowViewModel : ViewModelBase
{
    /// <summary>Step 10's order: what it trades on first comes first.</summary>
    private static readonly Recommendation[] SortOrder =
    [
        Domain.Portfolio.Recommendation.CatalystEntry,
        Domain.Portfolio.Recommendation.MomentumEntry,
        Domain.Portfolio.Recommendation.ThesisExit,
        Domain.Portfolio.Recommendation.MomentumExit,
        Domain.Portfolio.Recommendation.Maintain,
        Domain.Portfolio.Recommendation.Skip,
    ];

    private Step9BarrierStatus _barrier;
    private string _barrierToolTip = "Through step 8";
    private FundRecord? _record;
    private IReadOnlyList<Step9BreakdownLine> _breakdown = [];
    private IReadOnlyList<Step9PeerItem> _peers = [];
    private bool _isTiedRank;

    public Step9FundRowViewModel(Step01Fund fund)
    {
        ArgumentNullException.ThrowIfNull(fund);

        Isin = fund.Isin.Value;
        Name = fund.Name;
        Category = fund.Category;
    }

    /// <summary>The fund's ISIN — the row's key.</summary>
    public string Isin { get; }

    /// <summary>The display name the NAV source reports.</summary>
    public string Name { get; }

    /// <summary>The fund's category; empty when it has no metadata.</summary>
    public string Category { get; }

    /// <summary>The fund's current run, for the fund dialog; null before step 1 stored it.</summary>
    public PipelineRunId? RunId { get; set; }

    /// <summary>The week of the fund's current run, for the fund dialog; null with no run.</summary>
    public string? RunWeek { get; set; }

    // ── Barrier ───────────────────────────────────────────────────────

    public Step9BarrierStatus Barrier
    {
        get => _barrier;
        private set
        {
            SetProperty(ref _barrier, value, nameof(Barrier));
            RaisePropertyChanged(nameof(BarrierPip));
        }
    }

    /// <summary>The barrier as a one-character pip: ✓ through, ⟳ running, · waiting, ! left out.</summary>
    public string BarrierPip => Barrier switch
    {
        Step9BarrierStatus.Through => "✓",
        Step9BarrierStatus.LeftOut => "!",
        _ => _barrierToolTip.StartsWith("Processing", StringComparison.Ordinal) ? "⟳" : "·",
    };

    /// <summary>What the barrier says about the fund, in words.</summary>
    public string BarrierToolTip
    {
        get => _barrierToolTip;
        private set => SetProperty(ref _barrierToolTip, value, nameof(BarrierToolTip));
    }

    /// <summary>Takes the barrier's word on this fund.</summary>
    /// <param name="status">Through, holding or left out.</param>
    /// <param name="hold">For a holding fund, what its row says; otherwise ignored.</param>
    public void SetBarrier(Step9BarrierStatus status, NavSyncStatusKind hold = default)
    {
        BarrierToolTip = status switch
        {
            Step9BarrierStatus.Through => "Through step 8",
            Step9BarrierStatus.LeftOut => "Failed on its latest trading date — left out of the pass",
            _ => hold switch
            {
                NavSyncStatusKind.Processing => "Processing — its run is going",
                NavSyncStatusKind.New => "New — its first trading date has not been run",
                _ => "Changed — its latest trading date has not been run",
            },
        };
        Barrier = status;
        RaisePropertyChanged(nameof(BarrierPip));
    }

    // ── The pass's record ─────────────────────────────────────────────

    /// <summary>True when the pass shown has a record for this fund.</summary>
    public bool HasRecord => _record is not null;

    /// <summary>The record the pass shown gave this fund; null when it has none.</summary>
    public FundRecord? Record => _record;

    /// <summary><c>signal</c>, for the chart's colour.</summary>
    public SignalLabel? Signal => _record?.Signal;

    /// <summary>The signal, with ↑ when step 5 promoted it to Forming.</summary>
    public string SignalText => _record?.Signal is not { } signal ? string.Empty
        : _record.PromotedToForming == true ? $"{signal} ↑"
        : signal.ToString();

    /// <summary>The Name column's tooltip: category and signal.</summary>
    public string NameToolTip => string.IsNullOrEmpty(SignalText) ? Category : $"{Category} · {SignalText}";

    public Recommendation? Recommendation => _record?.Recommendation;

    /// <summary>The recommendation, with "· not held" on an exit with nothing to sell, as on step 8.</summary>
    public string RecommendationText => Recommendation is null ? string.Empty
        : IsUnheldExit ? $"{Recommendation} · not held"
        : Recommendation.ToString()!;

    public bool IsEntry => Step8FundRowViewModel.IsEntryKind(Recommendation);

    public bool IsHeldExit => Step8FundRowViewModel.IsExitKind(Recommendation) && _record!.CurrentlyHeld;

    public bool IsUnheldExit => Step8FundRowViewModel.IsExitKind(Recommendation) && !_record!.CurrentlyHeld;

    /// <summary><c>recommendation_reason</c>.</summary>
    public string ReasonText => _record?.RecommendationReason ?? string.Empty;

    /// <summary>The Recommendation column's tooltip, as on step 8.</summary>
    public string? ReasonToolTip => Recommendation is null ? null
        : IsUnheldExit ? $"{ReasonText}. Not held — step 10 makes this no action."
        : ReasonText;

    /// <summary><c>conviction_score</c>; null without a record.</summary>
    public decimal? Conviction => _record?.ConvictionScore;

    public string ConvictionText => Conviction is { } c ? $"{c:0.00}" : string.Empty;

    /// <summary>The conviction as a 0–100 bar length.</summary>
    public double ConvictionPercent => Conviction is { } c ? (double)Math.Clamp(c, 0m, 1m) * 100 : 0;

    /// <summary>The five parts × weights on one line, for the Conviction column's tooltip.</summary>
    public string? ConvictionToolTip => _breakdown.Count == 0 ? null
        : string.Join(" · ", _breakdown.Select(l => $"{l.Name} {l.ScoreText} {l.WeightText} = {l.PointsText}"))
          + $" → {ConvictionText}";

    /// <summary>The conviction's five parts for the panel; empty without a breakdown.</summary>
    public IReadOnlyList<Step9BreakdownLine> Breakdown => _breakdown;

    /// <summary><c>universe_rank</c>: "1 of 5"; "—" for Maintain and Skip, empty without a record.</summary>
    public string RankText => _record is null ? string.Empty
        : _record.UniverseRank is { } r ? $"{r.WithinRecommendation} of {r.OfTotalInRecommendation}"
        : FundStepRowViewModel.Unknown;

    /// <summary>The rank for sorting; unranked funds sort after ranked ones.</summary>
    public int RankValue => _record?.UniverseRank?.WithinRecommendation ?? int.MaxValue;

    /// <summary>What the rank means, and how a tie was broken.</summary>
    public string? RankToolTip => _record is null ? null
        : _record.UniverseRank is null ? "Only entries and exits are ranked"
        : _isTiedRank
            ? $"Rank within {Recommendation}, by conviction; tied at {ConvictionText}, cheaper fee first ({_record.Metadata.TotalFee:0.00} %)"
            : $"Rank within {Recommendation}, by conviction";

    /// <summary>The recommendation's place in step 10's order, for sorting; no record sorts last.</summary>
    public int SortGroup => Recommendation is { } rec ? Array.IndexOf(SortOrder, rec) : SortOrder.Length;

    /// <summary>The number of peers: blank for non-entries, "0" when an entry found none.</summary>
    public string PeersText => _record?.Alternatives is { } a ? a.Count.ToString() : string.Empty;

    /// <summary>The peers' names, or why there are none.</summary>
    public string? PeersToolTip => _record is null ? null
        : _record.Alternatives is null ? "Only entries look for peers"
        : _peers.Count == 0 ? $"No other fund in {_record.Metadata.Category}"
        : string.Join(", ", _peers.Select(p => p.Name));

    /// <summary>The entry's peers for the panel.</summary>
    public IReadOnlyList<Step9PeerItem> Peers => _peers;

    /// <summary>The panel's line when there are no peers to list; empty when there are.</summary>
    public string PeersNoneText => _record is null || _peers.Count > 0 ? string.Empty
        : _record.Alternatives is null ? "Only entries look for peers."
        : $"None: no other fund in {_record.Metadata.Category}.";

    /// <summary><c>rotation_pair_id</c>; empty when none.</summary>
    public string PairId => _record?.RotationPairId ?? string.Empty;

    /// <summary>
    /// The panel's one-line "why" — e.g. "MomentumEntry · rank 1 of 5 · conviction 0.46 ·
    /// Strength". Empty without a record.
    /// </summary>
    public string WhyText => _record is null ? string.Empty
        : $"{RecommendationText} · "
          + (_record.UniverseRank is { } r ? $"rank {r.WithinRecommendation} of {r.OfTotalInRecommendation}" : "unranked")
          + $" · conviction {ConvictionText}"
          + (SignalText.Length > 0 ? $" · {SignalText}" : string.Empty);

    /// <summary>
    /// Takes the record a pass gave this fund, with the weights it was scored on.
    /// </summary>
    /// <param name="record">The record; null when the pass has none for this fund.</param>
    /// <param name="weights">The conviction weights; null leaves the breakdown out.</param>
    /// <param name="isTiedRank">True when another fund of the same recommendation has the same conviction.</param>
    public void SetRecord(FundRecord? record, ConvictionWeights? weights, bool isTiedRank)
    {
        _record = record;
        _isTiedRank = isTiedRank;
        _breakdown = record?.ConvictionBreakdown is { } b && weights is not null
            ?
            [
                new("Signal strength", b.SignalStrength, weights.SignalStrength),
                new("Metrics quality", b.MetricsQuality, weights.MetricsQuality),
                new("Macro alignment", b.MacroAlignment, weights.MacroAlignment),
                new("Thesis validity", b.ThesisValidity, weights.ThesisValidity),
                new("Universe context", b.UniverseContext, weights.UniverseContext),
            ]
            : [];
        _peers = record?.Alternatives?
            .Select(a => new Step9PeerItem(a.Isin.Value, a.Name, a.Differentiator))
            .ToList() ?? [];

        RaisePropertiesChanged(
            nameof(HasRecord), nameof(Record), nameof(Signal), nameof(SignalText), nameof(NameToolTip),
            nameof(Recommendation), nameof(RecommendationText), nameof(IsEntry), nameof(IsHeldExit),
            nameof(IsUnheldExit), nameof(ReasonText), nameof(ReasonToolTip), nameof(Conviction),
            nameof(ConvictionText), nameof(ConvictionPercent), nameof(ConvictionToolTip), nameof(Breakdown),
            nameof(RankText), nameof(RankValue), nameof(RankToolTip), nameof(SortGroup), nameof(PeersText),
            nameof(PeersToolTip), nameof(Peers), nameof(PeersNoneText), nameof(PairId), nameof(WhyText));
    }
}
