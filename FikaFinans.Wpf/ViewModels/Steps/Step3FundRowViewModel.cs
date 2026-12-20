using System.Diagnostics;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Macro;
using FikaFinans.Domain.Pipeline;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// One fund in the Step 3 tab's grid. Step 3 adds nothing to the fund — it stores step 2's
/// record unchanged — so the row's own columns come from the macro context of the fund's
/// week, matched against the fund's category. Only the tab view model writes it.
/// </summary>
/// <remarks>
/// The context belongs to the week, not the fund: every row of a week holds the same one, and
/// a step 1 restart clears the fund's run but not its week's context.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {Status} at step {AtStepText,nq}, context {ContextWeekText,nq}")]
public sealed class Step3FundRowViewModel : FundStepRowViewModel
{
    private MacroContext? _context;
    private string _contextJson = string.Empty;

    public Step3FundRowViewModel(Step01Fund fund)
        : base(fund, StepId.MacroAnalyst)
    {
    }

    /// <summary>
    /// The week whose context the fund runs with: the week of its run's trading date, or of
    /// its latest NAV date when it has never run.
    /// </summary>
    public IsoWeek FundWeek => IsoWeek.FromDate(NavDate ?? LatestNavDate);

    /// <summary>The week's context as the store keeps it; empty when none is stored.</summary>
    public string ContextJson => _contextJson;

    /// <summary>The context's own week; earlier than <see cref="FundWeek"/> on a fallback.</summary>
    public string ContextWeekText => _context?.IsoWeek ?? Unknown;

    /// <summary>True when the context is from an earlier week than the fund's — the grid shows it amber.</summary>
    public bool IsContextEarlier => _context is not null && _context.IsoWeek != FundWeek.Value;

    public string ContextWeekToolTip => _context is null
        ? $"No macro context stored for {FundWeek} or earlier"
        : IsContextEarlier
            ? $"Fund's week {FundWeek}; no context for it yet"
            : $"Fund's week {FundWeek}";

    /// <summary>The regime and its confidence, as "Stagflation 73%".</summary>
    public string RegimeText => _context is { } c ? $"{c.MacroRegime} {c.RegimeConfidence * 100:0}%" : Unknown;

    /// <summary>How many catalysts name the fund's category; null without a context.</summary>
    public int? CatalystCount => _context is null ? null : MatchingCatalysts().Count;

    /// <summary>"2 · high": the count and the highest intensity among them; "0" when none.</summary>
    public string CatalystText
    {
        get
        {
            if (_context is null) return Unknown;
            var matches = MatchingCatalysts();
            return matches.Count == 0
                ? "0"
                : $"{matches.Count} · {Lower(matches.Max(c => c.Intensity))}";
        }
    }

    public string CatalystToolTip => _context is null
        ? string.Empty
        : string.Join(Environment.NewLine, MatchingCatalysts().Select(c => $"{c.Name} ({Lower(c.Intensity)})"));

    /// <summary>The theme step 5 would match directly; null when none names the category.</summary>
    public RotationTheme? TopTheme => _context is null ? null : DirectThemeMatches().FirstOrDefault();

    public string TopThemeLabel => TopTheme?.Label ?? Unknown;

    /// <summary>The top theme's strength; empty when there is none, so the grid hides its chip.</summary>
    public string TopThemeStrength => TopTheme?.SignalStrength.ToString() ?? string.Empty;

    /// <summary>Every theme that names the category, strongest first.</summary>
    public string TopThemeToolTip => _context is null
        ? string.Empty
        : string.Join(Environment.NewLine, DirectThemeMatches().Select(t => $"{t.Label} ({t.SignalStrength})"));

    /// <summary>The panel's one-line summary of the context.</summary>
    public string ContextSummaryText => _context is { } c ? Summarize(c) : $"No macro context stored for {FundWeek} or earlier";

    /// <summary>Says so when the context is from an earlier week; empty otherwise.</summary>
    public string ContextFallbackText => IsContextEarlier
        ? $"No context for {FundWeek} yet; showing {_context!.IsoWeek}, the newest stored before it."
        : string.Empty;

    /// <summary>Takes the context of the fund's week; null when none is stored.</summary>
    /// <param name="context">The context, or null.</param>
    /// <param name="json">The context as the store keeps it; empty with no context.</param>
    public void SetContext(MacroContext? context, string json)
    {
        _context = context;
        _contextJson = context is null ? string.Empty : json;

        RaisePropertyChanged(nameof(ContextJson));
        RaisePropertyChanged(nameof(ContextWeekText));
        RaisePropertyChanged(nameof(IsContextEarlier));
        RaisePropertyChanged(nameof(ContextWeekToolTip));
        RaisePropertyChanged(nameof(RegimeText));
        RaisePropertyChanged(nameof(CatalystCount));
        RaisePropertyChanged(nameof(CatalystText));
        RaisePropertyChanged(nameof(CatalystToolTip));
        RaisePropertyChanged(nameof(TopTheme));
        RaisePropertyChanged(nameof(TopThemeLabel));
        RaisePropertyChanged(nameof(TopThemeStrength));
        RaisePropertyChanged(nameof(TopThemeToolTip));
        RaisePropertyChanged(nameof(ContextSummaryText));
        RaisePropertyChanged(nameof(ContextFallbackText));
    }

    /// <summary>
    /// The fund's run has started again at step 1. Its claim writes a fresh row, which clears
    /// <c>Step03Json</c> and mints a new run id, so the row goes back to not reached. The
    /// week's context stays: it belongs to the week, not the run.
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

    /// <summary>"Stagflation (Mixed), 73%, mood Mixed, 3 catalysts, 3 themes".</summary>
    public static string Summarize(MacroContext context)
    {
        var regime = context.MacroRegimeSecondary is { Length: > 0 } secondary
            ? $"{context.MacroRegime} ({secondary})"
            : context.MacroRegime.ToString();

        var summary =
            $"{regime}, {context.RegimeConfidence * 100:0}%, mood {context.NetMoodInput}, " +
            $"{context.Catalysts.Count} catalyst(s), {context.RotationThemes.Count} theme(s)";

        return context.Warnings is { Count: > 0 } warnings ? $"{summary}, {warnings.Count} warning(s)" : summary;
    }

    /// <summary>Step 3 stores step 2's record unchanged, so it has no columns of its own to read.</summary>
    protected override void OnOutputChanged(FundRecord? record)
    {
    }

    private List<Catalyst> MatchingCatalysts()
        => _context!.Catalysts.Where(c => NamesCategory(c.AffectedCategories)).ToList();

    /// <summary>
    /// The direct match <c>MacroAlignerAgent.FindDirectMatch</c> makes: exact ordinal category,
    /// strongest signal first, then the theme naming the most categories. Kept in step with
    /// it by hand — this column previews step 5, it doesn't decide anything.
    /// </summary>
    private IEnumerable<RotationTheme> DirectThemeMatches()
        => _context!.RotationThemes
            .Where(t => NamesCategory(t.AffectedCategories))
            .OrderByDescending(t => StrengthRank(t.SignalStrength))
            .ThenByDescending(t => t.AffectedCategories.Count);

    private bool NamesCategory(IReadOnlyList<string> categories)
        => Category.Length > 0 && categories.Any(c => string.Equals(c, Category, StringComparison.Ordinal));

    private static int StrengthRank(SignalStrength strength) => strength switch
    {
        SignalStrength.Strong => 3,
        SignalStrength.Moderate => 2,
        SignalStrength.Weak => 1,
        _ => 0,
    };

    private static string Lower(Intensity intensity) => intensity.ToString().ToLowerInvariant();
}
