using System.Diagnostics;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;

namespace FikaFinans.Wpf.ViewModels;

/// <summary>How far one step of a fund's run got, as its run dot shows it.</summary>
public enum NavSyncStepState
{
    None,
    Running,
    Ok,
    Failed,
}

/// <summary>
/// One step of a fund's last run: the dot in the grid's Run column and the line in the
/// panel's timeline. Filled from <see cref="StepEvent"/> ticks as they arrive.
/// </summary>
[DebuggerDisplay("Step {Number} {State}")]
public sealed class NavSyncStepDotViewModel : ViewModelBase
{
    private NavSyncStepState _state;
    private TimeSpan? _duration;
    private string? _message;

    public NavSyncStepDotViewModel(StepId step)
    {
        Step = step;
    }

    public StepId Step { get; }

    public int Number => Step.Value;

    /// <summary>"Metrics calculator" and so on.</summary>
    public string Name => NavSyncFundRowViewModel.StepName(Step);

    public NavSyncStepState State
    {
        get => _state;
        private set => SetProperty(ref _state, value, nameof(State));
    }

    /// <summary>"0.1 s" when done, "running", "failed" or "—".</summary>
    public string ResultText => State switch
    {
        NavSyncStepState.Ok => _duration is { } d ? $"{d.TotalSeconds:0.0} s" : "done",
        NavSyncStepState.Running => "running",
        NavSyncStepState.Failed => "failed",
        _ => "—",
    };

    /// <summary>The failure message, when the step failed.</summary>
    public string? Message
    {
        get => _message;
        private set => SetProperty(ref _message, value, nameof(Message));
    }

    /// <summary>"Step 6 · Catalyst tagger · done in 2.4 s".</summary>
    public string ToolTip => $"Step {Number} · {Name}" + State switch
    {
        NavSyncStepState.Ok => _duration is { } d ? $" · done in {d.TotalSeconds:0.0} s" : " · done",
        NavSyncStepState.Running => " · running",
        NavSyncStepState.Failed => " · failed: " + Message,
        _ => string.Empty,
    };

    internal void Set(NavSyncStepState state, TimeSpan? duration = null, string? message = null)
    {
        State = state;
        _duration = duration;
        Message = message;
        RaisePropertiesChanged(nameof(ResultText), nameof(ToolTip));
    }
}

/// <summary>
/// One fund on the NAV Sync tab: what the detector says about its NAV dates, and the run
/// its last signal started, step by step. The detector's part comes from the shared
/// <see cref="NavSyncOverviewFund"/>; the run part from the step events this session has seen.
/// </summary>
/// <remarks>
/// Run history isn't stored, so after a restart <see cref="Steps"/> are empty until the
/// fund's next run. A row marks itself Processing on the first Started tick so the grid
/// moves at once; the detector's word comes back when the parent re-reads the fund.
/// </remarks>
[DebuggerDisplay("{Isin} {StatusText} (YR {YrNavDateText})")]
public sealed class NavSyncFundRowViewModel : ViewModelBase
{
    /// <summary>The steps a signal runs for one fund, in order. Each tick names the ISIN.</summary>
    public static readonly IReadOnlyList<StepId> RunSteps = Enumerable.Range(1, 8).Select(StepId.From).ToList();

    private string _name = string.Empty;
    private string _companyName = string.Empty;
    private DateTimeOffset _navDate;
    private DateTimeOffset? _lastProcessed;
    private NavSyncStatusKind _kind;
    private bool _runActive;
    private bool _queued;
    private DateTimeOffset? _lastRunAt;
    private string? _failureText;

    public NavSyncFundRowViewModel(NavSyncOverviewFund fund)
    {
        IsinId = fund.Isin;
        Steps = RunSteps.Select(s => new NavSyncStepDotViewModel(s)).ToList();
        Apply(fund);
    }

    public Isin IsinId { get; }

    public string Isin => IsinId.Value;

    public string Name
    {
        get => _name;
        private set => SetProperty(ref _name, value, nameof(Name));
    }

    public string CompanyName
    {
        get => _companyName;
        private set => SetProperty(ref _companyName, value, nameof(CompanyName));
    }

    /// <summary>The latest NAV date in YieldRaccoon; what the row ▶ sends.</summary>
    public DateTimeOffset NavDate
    {
        get => _navDate;
        private set => SetProperty(ref _navDate, value, nameof(NavDate));
    }

    public string YrNavDateText => NavDate.ToString("yyyy-MM-dd");

    public string LastProcessedText => _lastProcessed?.ToString("yyyy-MM-dd") ?? "—";

    public bool HasLastProcessed => _lastProcessed is not null;

    /// <summary>The detector's status, or Processing from the moment a run's first tick arrives.</summary>
    public NavSyncStatusKind Kind
    {
        get => _kind;
        private set => SetProperty(ref _kind, value, nameof(Kind));
    }

    public string StatusText => Kind switch
    {
        NavSyncStatusKind.New => "New",
        NavSyncStatusKind.Changed => "Changed",
        NavSyncStatusKind.UpToDate => "Up to date",
        NavSyncStatusKind.Processing => "Processing",
        _ => Kind.ToString(),
    };

    /// <summary>The status column's glyph: ✱ New, ↑ Changed, ⟳ Processing, ✓ Up to date.</summary>
    public string StatusPip => Kind switch
    {
        NavSyncStatusKind.New => "✱",
        NavSyncStatusKind.Changed => "↑",
        NavSyncStatusKind.Processing => "⟳",
        _ => "✓",
    };

    /// <summary>True when YieldRaccoon has a NAV the pipeline hasn't finished; the date is highlighted.</summary>
    public bool IsNewer => NavSyncOverviewFund.GroupOf(Kind) == NavSyncFundGroup.WillRaise;

    /// <summary>New, Changed, Processing, Up to date: the default sort.</summary>
    public int SortGroup => Kind switch
    {
        NavSyncStatusKind.New => 0,
        NavSyncStatusKind.Changed => 1,
        NavSyncStatusKind.Processing => 2,
        _ => 3,
    };

    /// <summary>
    /// True while a run is going for the fund, by the detector or by this session's ticks, or
    /// while its signal is sent and step 1 hasn't ticked yet.
    /// </summary>
    public bool IsInRun => _queued || _runActive || Kind == NavSyncStatusKind.Processing;

    /// <summary>
    /// The shared group rule (<see cref="NavSyncOverviewFund.GroupOf"/>) on the current
    /// <see cref="Kind"/>, plus this session's queued / running state, which only WPF knows.
    /// </summary>
    public NavSyncFundGroup Group =>
        IsInRun ? NavSyncFundGroup.InRun : NavSyncOverviewFund.GroupOf(Kind);

    /// <summary>Why the detector picked <see cref="Kind"/>, in words.</summary>
    public string WhyText => Kind switch
    {
        NavSyncStatusKind.Processing =>
            "A run is going for this fund (its progress row is Processing). In a run wins the label.",
        NavSyncStatusKind.New =>
            "No committed anchor yet: the pipeline has never finished this fund. Raise sends its first run.",
        NavSyncStatusKind.Changed =>
            $"YieldRaccoon's NAV {YrNavDateText} is later than the anchor {LastProcessedText}. Raise sends a signal for it.",
        _ => $"The anchor {LastProcessedText} is on or after YieldRaccoon's NAV {YrNavDateText}. Nothing to raise.",
    };

    /// <summary>Steps 1–8 of the fund's last run seen this session.</summary>
    public IReadOnlyList<NavSyncStepDotViewModel> Steps { get; }

    public bool HasRun => _lastRunAt is not null;

    /// <summary>"running", "11-30" for the last run's day, or "never run" this session.</summary>
    public string RunLabel =>
        _runActive ? "running"
        : _queued ? "queued"
        : _lastRunAt is { } at ? at.ToString("MM-dd")
        : "not run";

    /// <summary>"Last run · 2026-11-30 08:06" for the panel.</summary>
    public string LastRunText => _lastRunAt is { } at
        ? $"Last run · {at:yyyy-MM-dd HH:mm}"
        : "Last run";

    /// <summary>The step that failed and why, from the run's Failed tick.</summary>
    public string? FailureText
    {
        get => _failureText;
        private set
        {
            SetProperty(ref _failureText, value, nameof(FailureText));
            RaisePropertyChanged(nameof(HasFailure));
        }
    }

    public bool HasFailure => !string.IsNullOrEmpty(FailureText);

    /// <summary>Takes the detector's dates and status. The run's dots stay.</summary>
    public void Apply(NavSyncOverviewFund fund)
    {
        Name = fund.Name;
        CompanyName = fund.CompanyName;
        NavDate = fund.LatestNavDate;
        _lastProcessed = fund.LastProcessedNavDate;
        Kind = fund.Kind;
        // The detector's word replaces "queued": a fund the pipeline skipped can't stay stuck.
        _queued = false;
        RaiseDerived();
        RaisePropertiesChanged(nameof(LastProcessedText), nameof(HasLastProcessed), nameof(RunLabel));
    }

    /// <summary>
    /// The fund's signal is sent; counts the row as in a run until step 1's first tick, or
    /// until <see cref="Apply"/> brings the detector's status.
    /// </summary>
    internal void MarkQueued()
    {
        _queued = true;
        RaiseDerived();
        RaisePropertyChanged(nameof(RunLabel));
    }

    /// <summary>
    /// Takes one tick for this fund. The first Started after a finished run starts a new
    /// run and clears the old dots. Returns true when the tick ended the run: step 8
    /// succeeded, or any step failed.
    /// </summary>
    public bool ApplyEvent(StepEvent tick, DateTimeOffset now)
    {
        var dot = Steps.FirstOrDefault(d => d.Step == tick.Step);
        if (dot is null)
            return false;

        _queued = false;

        if (tick.Kind == StepEventKind.Started && !_runActive)
        {
            foreach (var d in Steps)
                d.Set(NavSyncStepState.None);
            FailureText = null;
            _runActive = true;
            _lastRunAt = now;
            Kind = NavSyncStatusKind.Processing;
        }

        var ended = false;
        switch (tick.Kind)
        {
            case StepEventKind.Started:
                dot.Set(NavSyncStepState.Running);
                break;
            case StepEventKind.Succeeded:
                dot.Set(NavSyncStepState.Ok, tick.Duration);
                ended = tick.Step == StepId.Recommender;
                break;
            case StepEventKind.Failed:
                dot.Set(NavSyncStepState.Failed, tick.Duration, tick.Message);
                FailureText = $"Step {dot.Number} · {dot.Name} failed: {tick.Message}";
                ended = true;
                break;
        }

        if (ended)
            _runActive = false;

        RaiseDerived();
        RaisePropertiesChanged(nameof(HasRun), nameof(RunLabel), nameof(LastRunText));
        return ended;
    }

    private void RaiseDerived() => RaisePropertiesChanged(
        nameof(StatusText), nameof(StatusPip), nameof(IsNewer), nameof(SortGroup),
        nameof(IsInRun), nameof(Group), nameof(WhyText), nameof(YrNavDateText));

    internal static string StepName(StepId step) => step.Value switch
    {
        1 => "Data loader",
        2 => "Metrics calculator",
        3 => "Macro analyst",
        4 => "Signal scorer",
        5 => "Macro aligner",
        6 => "Catalyst tagger",
        7 => "Thesis validator",
        8 => "Recommender",
        9 => "Universe enricher",
        10 => "Portfolio constructor",
        _ => step.AgentName,
    };
}
