using System.Diagnostics;
using System.Globalization;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline.Configs;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Portfolio;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>What a fund's row in the Step 10 grid amounts to — its filter and its sort group.</summary>
public enum Step10RowKind
{
    /// <summary>An order the bank gets: a buy, top-up, sell, partial sell or trim with an amount.</summary>
    Send,

    /// <summary>Held, and stays as it is.</summary>
    Hold,

    /// <summary>A guard turned its recommendation down, and nothing else trades it.</summary>
    Rejected,

    /// <summary>No order: nothing to do, or the run didn't include the fund.</summary>
    NoOrder,
}

/// <summary>How the grid colours a row's trade: green buys, red sells, amber trims.</summary>
public enum Step10TradeTone
{
    None,
    Buy,
    Sell,
    Trim,
    Hold,
    Rejected,
}

/// <summary>One line of how a buy was sized, for the panel's table.</summary>
/// <param name="Step">What the line is, e.g. "Position cap".</param>
/// <param name="How">The sum behind it, in words and numbers.</param>
/// <param name="ResultText">What it comes to.</param>
[DebuggerDisplay("{Step,nq}: {ResultText,nq}")]
public sealed record Step10SizingLine(string Step, string How, string ResultText);

/// <summary>
/// What every buy in a run shares — the numbers a buy's amount is worked out from. Built by
/// the tab once per run.
/// </summary>
/// <param name="Config">The config the tab read; the run may have used an older one.</param>
/// <param name="BuyCount">How many buys and top-ups the run sized.</param>
/// <param name="TotalDeployableKr">The run's deployable cash.</param>
/// <param name="PortfolioValueKr">The run's portfolio value.</param>
public sealed record Step10SizingContext(
    PortfolioConstructorConfig Config, int BuyCount, decimal TotalDeployableKr, decimal PortfolioValueKr);

/// <summary>
/// One fund in the Step 10 tab's grid: its trade, the recommendation a guard turned down and
/// its violations, merged by ISIN from the run shown — stored or debug. Only the tab view
/// model writes it.
/// </summary>
/// <remarks>
/// A core-locked fund has both a trade (Hold) and a rejection, so the row keeps both. Step 9's
/// stored record fills in what the run doesn't carry: whether the fund is held, and the
/// conviction of a fund that only has a rejection.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Kind} {TradeText,nq} {AmountText,nq}")]
public sealed class Step10TradeRowViewModel : ViewModelBase
{
    /// <summary>The order sells come before buys in: what frees cash first.</summary>
    private static readonly TradeType[] SendOrder =
        [TradeType.Sell, TradeType.PartialSell, TradeType.Trim, TradeType.Buy, TradeType.TopUp];

    /// <summary>Plain words for each <c>trade_reason</c> the agent writes.</summary>
    private static readonly IReadOnlyDictionary<string, string> Reasons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["catalyst_entry_fresh"] = "Catalyst entry, not held: buy",
        ["catalyst_entry_topup"] = "Catalyst entry, held under the target: top up",
        ["catalyst_entry_at_target"] = "Catalyst entry, already at the target: hold",
        ["momentum_entry_fresh"] = "Momentum entry, not held: buy",
        ["momentum_entry_topup"] = "Momentum entry, held under the target: top up",
        ["momentum_entry_at_target"] = "Momentum entry, already at the target: hold",
        ["thesis_exit_full"] = "Thesis exit: sell it all",
        ["thesis_exit_zero_value"] = "Thesis exit, but the position is worth 0 kr",
        ["thesis_exit_not_held"] = "Thesis exit on a fund we don't hold",
        ["momentum_exit_full_high_conviction"] = "Momentum exit, high conviction: sell it all",
        ["momentum_exit_decay"] = "Momentum exit: sell part",
        ["momentum_exit_zero_value"] = "Momentum exit, but the position is worth 0 kr",
        ["momentum_exit_not_held"] = "Momentum exit on a fund we don't hold",
        ["maintain_default"] = "Maintain: hold",
        ["maintain_no_position"] = "Maintain on a fund we don't hold",
        ["skip_held"] = "Skip on a held fund: hold",
        ["skip_default"] = "Skip, not held: nothing to do",
        ["core_locked"] = "Core fund: its sells are locked",
        ["concentration_cap"] = "Over the position cap: trim",
        ["sector_cap"] = "Its category is over the sector cap: trim",
        ["no_action"] = "Nothing to do",
    };

    private Trade? _trade;
    private RejectedRecommendation? _rejection;
    private IReadOnlyList<ConstraintViolation> _violations = [];
    private FundRecord? _step09;
    private IReadOnlyList<Step10SizingLine> _sizing = [];

    public Step10TradeRowViewModel(string isin, string name, string category)
    {
        ArgumentException.ThrowIfNullOrEmpty(isin);

        Isin = isin;
        Name = string.IsNullOrWhiteSpace(name) ? isin : name;
        Category = category ?? string.Empty;
    }

    /// <summary>The fund's ISIN — the row's key.</summary>
    public string Isin { get; }

    /// <summary>The display name the NAV source reports; the ISIN when the universe doesn't list the fund.</summary>
    public string Name { get; }

    /// <summary>The fund's category; empty when it has no metadata.</summary>
    public string Category { get; }

    /// <summary>The fund's trade in the run shown; null when it has none.</summary>
    public Trade? Trade => _trade;

    /// <summary>The fund's turned-down recommendation in the run shown; null when it has none.</summary>
    public RejectedRecommendation? Rejection => _rejection;

    /// <summary>The run's violations that name this fund.</summary>
    public IReadOnlyList<ConstraintViolation> Violations => _violations;

    /// <summary>True when the run shown includes the fund at all.</summary>
    public bool IsInRun => _trade is not null || _rejection is not null || _violations.Count > 0;

    // ── Grid ──────────────────────────────────────────────────────────

    public Step10RowKind Kind
    {
        get
        {
            if (_trade is { } t && SendOrder.Contains(t.TradeType) && t.AmountKr > 0) return Step10RowKind.Send;
            if (_rejection is not null) return Step10RowKind.Rejected;
            if (_trade?.TradeType == TradeType.Hold) return Step10RowKind.Hold;
            return Step10RowKind.NoOrder;
        }
    }

    /// <summary>The kind as a one-character pip: ↗ to send, = held, ✕ rejected, · no order.</summary>
    public string KindPip => Kind switch
    {
        Step10RowKind.Send => "↗",
        Step10RowKind.Hold => "=",
        Step10RowKind.Rejected => "✕",
        _ => "·",
    };

    public string KindToolTip => Kind switch
    {
        Step10RowKind.Send => "Goes to the bank",
        Step10RowKind.Hold => "Held, no order",
        Step10RowKind.Rejected => "Rejected by a guard",
        _ => IsInRun ? "No order" : "Not in this run: no step 9 record when it ran",
    };

    /// <summary>Orders to send first, then Hold, Rejected and no order.</summary>
    public int SortGroup => (int)Kind;

    /// <summary>Within orders to send: sells, trims, then buys.</summary>
    public int TradeOrder => _trade is { } t && Array.IndexOf(SendOrder, t.TradeType) is var i and >= 0 ? i : SendOrder.Length;

    public Step10TradeTone Tone => Kind == Step10RowKind.Rejected && _trade is not { TradeType: TradeType.Hold }
        ? Step10TradeTone.Rejected
        : _trade?.TradeType switch
        {
            TradeType.Buy or TradeType.TopUp => Step10TradeTone.Buy,
            TradeType.Sell or TradeType.PartialSell => Step10TradeTone.Sell,
            TradeType.Trim => Step10TradeTone.Trim,
            TradeType.Hold => Step10TradeTone.Hold,
            _ => Step10TradeTone.None,
        };

    public string TradeText => Tone == Step10TradeTone.Rejected
        ? "✕ Rejected"
        : _trade?.TradeType switch
        {
            null => IsInRun ? string.Empty : "Not in run",
            TradeType.NoOp => "No action",
            var type => type.Value.ToString(),
        };

    /// <summary>The amount to trade; zero for no order.</summary>
    public decimal Amount => _trade?.AmountKr ?? 0m;

    public string AmountText => Amount > 0 ? Kr(Amount) : "—";

    /// <summary>Why, in words: the rejection when it decides the row, else the trade's reason.</summary>
    public string ReasonText => Kind == Step10RowKind.Rejected && _rejection is { } r
        ? RejectionText(r)
        : _trade is { } t ? Reasons.GetValueOrDefault(t.TradeReason, t.TradeReason) : string.Empty;

    /// <summary>The codes behind <see cref="ReasonText"/>, as the run wrote them.</summary>
    public string ReasonToolTip
    {
        get
        {
            var parts = new List<string>();
            if (_trade is { } t) parts.Add(t.TradeReason);
            if (_rejection is { } r) parts.Add($"{r.RejectedBecause} · would have been {r.WouldHaveBeen}");
            return string.Join(Environment.NewLine, parts);
        }
    }

    /// <summary>Step 9's recommendation, as the run read it.</summary>
    public Recommendation? Recommendation => _trade?.SourceRecommendation ?? _rejection?.SourceRecommendation;

    public string RecommendationText => Recommendation?.ToString() ?? string.Empty;

    /// <summary>Held, from step 9's stored record; null when it has none.</summary>
    public bool? IsHeld => _step09?.CurrentlyHeld;

    /// <summary>An exit on a fund we don't hold — shown muted, as on steps 8 and 9.</summary>
    public bool IsUnheldExit => Step8FundRowViewModel.IsExitKind(Recommendation) && IsHeld == false;

    public bool IsEntry => Step8FundRowViewModel.IsEntryKind(Recommendation);

    public bool IsHeldExit => Step8FundRowViewModel.IsExitKind(Recommendation) && !IsUnheldExit;

    public string RecommendationToolTip => IsHeld switch
    {
        true => "Step 9 · held",
        false => "Step 9 · not held",
        null => "Step 9",
    };

    /// <summary>
    /// The trade's conviction; for a fund with only a rejection, step 9's stored one. Null for
    /// a fund with neither.
    /// </summary>
    public decimal? Conviction => _trade?.SourceConviction ?? _step09?.ConvictionScore;

    public string ConvictionText => Conviction is { } c ? c.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty;

    public double ConvictionPercent => Conviction is { } c ? (double)Math.Clamp(c, 0m, 1m) * 100 : 0;

    /// <summary>The conviction descending, for the sort; −1 sorts a fund without one last.</summary>
    public decimal ConvictionSort => Conviction ?? -1m;

    public string ConvictionToolTip => _trade is not null
        ? "The conviction the run read"
        : "From step 9's stored record: a rejection doesn't carry it";

    public string PairId => _trade?.RotationPairId ?? string.Empty;

    // ── Panel ─────────────────────────────────────────────────────────

    /// <summary>The panel's headline, e.g. "Buy 10 000 kr" or "✕ Rejected".</summary>
    public string HeadlineText => Amount > 0 ? $"{TradeText} {AmountText}" : TradeText;

    /// <summary>The panel's sentence on why the row is what it is.</summary>
    public string WhyText
    {
        get
        {
            if (Kind == Step10RowKind.Rejected && _rejection is { } r)
            {
                var text = $"{RejectionText(r)}. Would have been {r.WouldHaveBeen}.";
                if (IsUnheldExit)
                    text += " The fund isn't held either, so nothing would have been sold: the conviction gate runs before the held check.";
                return text;
            }

            if (_trade is null)
                return IsInRun ? string.Empty : "Not in this run: the fund had no step 9 record when it ran.";

            var why = ReasonText + ".";
            if (_rejection is { } also)
                why += $" {RejectionText(also)}: would have been {also.WouldHaveBeen}.";
            return why;
        }
    }

    /// <summary>The conviction gate the recommendation went through, in numbers; empty without a config.</summary>
    public string GateText { get; private set; } = string.Empty;

    /// <summary>True passed, false failed, null when no gate applies or it can't be shown.</summary>
    public bool? IsGatePassed { get; private set; }

    /// <summary>How a buy's amount was worked out; empty for anything else, or without a config.</summary>
    public IReadOnlyList<Step10SizingLine> Sizing => _sizing;

    public bool HasSizing => _sizing.Count > 0;

    /// <summary>Under the sizing table, or in its place: why there is none.</summary>
    public string SizingNote { get; private set; } = string.Empty;

    public string AuditNotesText => _trade is { AuditNotes.Count: > 0 } t
        ? string.Join(Environment.NewLine, t.AuditNotes.Select(n => $"• {n}"))
        : "None.";

    public string ViolationsText => _violations.Count > 0
        ? string.Join(Environment.NewLine, _violations.Select(v => $"{v.ViolationType}: {v.Message}"))
        : "None for this fund.";

    public bool HasViolations => _violations.Count > 0;

    /// <summary>
    /// Puts the run shown — stored or debug — on the row, with step 9's record for what the
    /// run doesn't carry. Raises every derived property once.
    /// </summary>
    /// <param name="trade">The fund's trade; null when the run has none.</param>
    /// <param name="rejection">The fund's turned-down recommendation; null when none.</param>
    /// <param name="violations">The run's violations that name this fund.</param>
    /// <param name="step09">Step 9's stored record; null when it has none.</param>
    /// <param name="sizing">The run's sizing numbers; null when the config couldn't be read.</param>
    public void SetRun(
        Trade? trade, RejectedRecommendation? rejection, IReadOnlyList<ConstraintViolation> violations,
        FundRecord? step09, Step10SizingContext? sizing)
    {
        _trade = trade;
        _rejection = rejection;
        _violations = violations ?? [];
        _step09 = step09;

        (GateText, IsGatePassed) = Gate(sizing?.Config);
        (_sizing, SizingNote) = BuildSizing(sizing);

        RaisePropertiesChanged(
            nameof(Trade), nameof(Rejection), nameof(Violations), nameof(IsInRun),
            nameof(Kind), nameof(KindPip), nameof(KindToolTip), nameof(SortGroup), nameof(TradeOrder),
            nameof(Tone), nameof(TradeText), nameof(Amount), nameof(AmountText),
            nameof(ReasonText), nameof(ReasonToolTip),
            nameof(Recommendation), nameof(RecommendationText), nameof(IsHeld), nameof(IsUnheldExit),
            nameof(IsEntry), nameof(IsHeldExit), nameof(RecommendationToolTip),
            nameof(Conviction), nameof(ConvictionText), nameof(ConvictionPercent), nameof(ConvictionSort),
            nameof(ConvictionToolTip), nameof(PairId),
            nameof(HeadlineText), nameof(WhyText), nameof(GateText), nameof(IsGatePassed),
            nameof(Sizing), nameof(HasSizing), nameof(SizingNote),
            nameof(AuditNotesText), nameof(ViolationsText), nameof(HasViolations));
    }

    private (string Text, bool? Passed) Gate(PortfolioConstructorConfig? config)
    {
        if (Conviction is not { } c) return (string.Empty, null);

        var guards = config?.Guards;
        if (IsEntry)
            return guards is null
                ? ($"Conviction {F2(c)}; buy floor unknown: config not read", null)
                : (c >= guards.SkipBuyBelowConviction
                    ? ($"{F2(c)} ≥ buy floor {F2(guards.SkipBuyBelowConviction)}", true)
                    : ($"{F2(c)} < buy floor {F2(guards.SkipBuyBelowConviction)}", false));

        if (Step8FundRowViewModel.IsExitKind(Recommendation))
        {
            if (guards is null) return ($"Conviction {F2(c)}; sell floor unknown: config not read", null);
            if (c >= guards.SkipSellBelowConviction)
                return ($"{F2(c)} ≥ sell floor {F2(guards.SkipSellBelowConviction)}", true);

            // An Invalid thesis passes a sell under the floor; the trade says whether it did.
            var sold = _trade is { TradeType: TradeType.Sell or TradeType.PartialSell };
            return sold
                ? ($"{F2(c)} < sell floor {F2(guards.SkipSellBelowConviction)}, passed: the thesis is Invalid", true)
                : ($"{F2(c)} < sell floor {F2(guards.SkipSellBelowConviction)}", false);
        }

        return ("No gate: not an entry or exit", null);
    }

    /// <summary>SizeBuys' sum for this fund: max(target, 1/N) × deployable, capped by the position cap.</summary>
    private (IReadOnlyList<Step10SizingLine> Lines, string Note) BuildSizing(Step10SizingContext? context)
    {
        if (_trade is not { TradeType: TradeType.Buy or TradeType.TopUp, AmountKr: > 0 } t)
            return ([], "Only buys and top-ups are sized from the deployable cash.");
        if (context is null || context.BuyCount == 0)
            return ([], "The config couldn't be read, so only the amount shows.");

        var config = context.Config;
        var perBuyPct = Math.Max(config.DefaultBuyTargetPct, 1m / context.BuyCount);
        var target = perBuyPct * context.TotalDeployableKr;
        var held = _step09?.CurrentValueKr ?? 0m;
        var cap = Math.Max(0m, config.Constraints.MaxPositionPctOfPortfolio * context.PortfolioValueKr - held);

        var lines = new List<Step10SizingLine>
        {
            new("Target per buy",
                $"max({Pct(config.DefaultBuyTargetPct)}, 1/{context.BuyCount} buys) × {Kr(context.TotalDeployableKr)} deployable",
                Kr(target)),
            new("Position cap",
                $"{Pct(config.Constraints.MaxPositionPctOfPortfolio)} × {Kr(context.PortfolioValueKr)} − {Kr(held)} held",
                Kr(cap)),
            new("Scaling",
                t.ScalingFactor == 1m ? "the buys fit in the deployable cash" : "the buys were scaled down to fit",
                $"× {t.ScalingFactor.ToString("0.00", CultureInfo.InvariantCulture)}"),
            new("Amount", cap < target * t.ScalingFactor ? "the smaller: capped" : "the target", Kr(t.AmountKr)),
        };

        // Off by more than a krona: a dropped buy's cash was shared out, or the config changed
        // since the run.
        var expected = Math.Min(target * t.ScalingFactor, cap);
        var note = Math.Abs(expected - t.AmountKr) > 1m
            ? $"The sum gives {Kr(expected)}: a dropped buy's cash was shared out, or the config changed since the run."
            : string.Empty;

        return (lines, note);
    }

    /// <summary>A rejection in words; the code's numbers kept in brackets.</summary>
    private static string RejectionText(RejectedRecommendation rejection)
    {
        var because = rejection.RejectedBecause;
        var code = because.Split(' ', 2)[0];
        var detail = because.Length > code.Length ? because[code.Length..].Trim() : string.Empty;
        var sell = Step8FundRowViewModel.IsExitKind(rejection.SourceRecommendation);

        var words = code switch
        {
            "conviction_below_floor" => sell ? "Conviction under the sell floor" : "Conviction under the buy floor",
            "core_locked" => "Core fund: its sells are locked",
            "no_deployable_cash" => "No cash to deploy",
            "min_trade_dropout" => "Under the minimum trade",
            "sector_cap_breach" => "Would push its category over the sector cap",
            _ => code,
        };
        return detail.Length > 0 ? $"{words} {detail}" : words;
    }

    private static string F2(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Pct(decimal fraction) => $"{(fraction * 100).ToString("0.#", CultureInfo.InvariantCulture)} %";

    /// <summary>Swedish grouping — a space between thousands — and "kr".</summary>
    internal static string Kr(decimal value)
        => value.ToString("#,0", new NumberFormatInfo { NumberGroupSeparator = " ", NumberGroupSizes = [3] }) + " kr";
}
