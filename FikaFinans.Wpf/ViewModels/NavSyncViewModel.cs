using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Data;
using System.Windows.Input;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using NLog;

namespace FikaFinans.Wpf.ViewModels;

/// <summary>The tone of the NAV Sync header pill: what the last Raise or row ▶ started.</summary>
public enum NavSyncPillTone
{
    None,
    Running,
    Ok,
    Failed,
}

/// <summary>
/// One universe-wide step in the strip over the grid: a tick with no ISIN. Run All sends
/// steps 1 and 3 that way; steps 9 and 10 always run once over every fund.
/// </summary>
public sealed class NavSyncUniverseStepViewModel : ViewModelBase
{
    private NavSyncStepState _state;
    private string _text;
    private string _toolTip;

    public NavSyncUniverseStepViewModel(StepId step)
    {
        Step = step;
        _text = $"Step {step.Value} —";
        _toolTip = $"Step {step.Value} · {NavSyncFundRowViewModel.StepName(step)} · not run this session";
    }

    public StepId Step { get; }

    public NavSyncStepState State
    {
        get => _state;
        private set => SetProperty(ref _state, value, nameof(State));
    }

    /// <summary>"Step 9 ✓ 08:04", "Step 9 ⟳" or "Step 9 ✕".</summary>
    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value, nameof(Text));
    }

    public string ToolTip
    {
        get => _toolTip;
        private set => SetProperty(ref _toolTip, value, nameof(ToolTip));
    }

    internal void Apply(StepEvent tick, DateTimeOffset now)
    {
        var name = $"Step {Step.Value} · {NavSyncFundRowViewModel.StepName(Step)}";
        (State, Text, ToolTip) = tick.Kind switch
        {
            StepEventKind.Started => (NavSyncStepState.Running, $"Step {Step.Value} ⟳", $"{name} · running since {now:HH:mm}"),
            StepEventKind.Succeeded => (NavSyncStepState.Ok, $"Step {Step.Value} ✓ {now:HH:mm}", $"{name} · done {now:yyyy-MM-dd HH:mm}"),
            _ => (NavSyncStepState.Failed, $"Step {Step.Value} ✕ {now:HH:mm}", $"{name} · failed: {tick.Message}"),
        };
    }
}

/// <summary>
/// View model for the NAV Sync tab — the local stand-in for the Azure queue front door.
/// One row per fund with its YieldRaccoon NAV date against the date the pipeline last
/// finished it, then the run its signal started, step by step.
/// </summary>
/// <remarks>
/// <para><see cref="RaiseCommand"/> only <em>publishes</em> signals through the detector; the
/// local pipeline host's subscription hands each fund to step 1, as the queue trigger will.
/// The tab follows <see cref="IStepEventSource"/> to see what that started: ticks with an
/// ISIN move that row's dots, ticks without one go to <see cref="UniverseSteps"/>.</para>
/// <para>The grid reads the shared <see cref="INavSyncOverviewQuery"/>, the same read the
/// Function App serves. When a fund's run ends (step 8 succeeded, or any step failed) the tab
/// re-reads the overview, so a committed anchor turns the row Up to date without a Refresh.</para>
/// <para>The grid loads on first tab open (driven by the parent), on Refresh, and one row at
/// a time as runs end.</para>
/// </remarks>
public sealed class NavSyncViewModel : ViewModelBase, IDisposable
{
    private const int MaxLogLines = 200;

    private readonly ILogger? _logger;
    private readonly IScheduler? _uiScheduler;
    private readonly INavChangeDetector? _detector;
    private readonly INavSyncOverviewQuery? _overview;
    private readonly NavSyncOptions? _options;
    private readonly NavSourceInfo? _source;
    private readonly INavSignalPublisher? _publisher;
    private readonly CompositeDisposable _disposables = new();
    private readonly Dictionary<string, NavSyncFundRowViewModel> _byIsin = new(StringComparer.OrdinalIgnoreCase);

    // The funds the last Raise or row ▶ sent, still waiting for their run to end.
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private string _pillPrefix = string.Empty;
    private int _sent;
    private int _done;
    private int _failed;

    private string _companyLabel = "All companies";
    private string _sourceName = "YieldRaccoon DB";
    private string _sourceStatusText = "not set";
    private string _summaryText = "Not loaded yet — press Refresh.";
    private string _readAtText = "—";
    private string? _sourceProblemText;
    private bool _sourceProblemIsError;
    private string _pillText = "Nothing raised this session";
    private NavSyncPillTone _pillTone;
    private string _raiseText = "▶ Raise signals";
    private NavSyncFundGroup? _groupFilter;
    private string _searchText = string.Empty;
    private NavSyncFundRowViewModel? _selectedRow;
    private bool _isBusy;
    private bool _isRunning;
    private bool _hasLoaded;

    /// <summary>The configured company filter, or "All companies" when blank.</summary>
    public string CompanyLabel
    {
        get => _companyLabel;
        set => SetProperty(ref _companyLabel, value, nameof(CompanyLabel));
    }

    /// <summary>The YieldRaccoon source this host reads, e.g. "YieldRaccoon DB".</summary>
    public string SourceName
    {
        get => _sourceName;
        set => SetProperty(ref _sourceName, value, nameof(SourceName));
    }

    /// <summary>"configured" or "not set", for the YieldRaccoon source.</summary>
    public string SourceStatusText
    {
        get => _sourceStatusText;
        set => SetProperty(ref _sourceStatusText, value, nameof(SourceStatusText));
    }

    /// <summary>"3 of 16 funds have new NAV", or "All 16 funds are up to date".</summary>
    public string SummaryText
    {
        get => _summaryText;
        set => SetProperty(ref _summaryText, value, nameof(SummaryText));
    }

    /// <summary>When the grid was last read in full, "2026-11-30 08:04".</summary>
    public string ReadAtText
    {
        get => _readAtText;
        private set => SetProperty(ref _readAtText, value, nameof(ReadAtText));
    }

    /// <summary>
    /// Why the grid is empty or stale: no DB path, a company filter that matches nothing,
    /// or a failed refresh. Null when the source is fine.
    /// </summary>
    public string? SourceProblemText
    {
        get => _sourceProblemText;
        private set
        {
            SetProperty(ref _sourceProblemText, value, nameof(SourceProblemText));
            RaisePropertyChanged(nameof(HasSourceProblem));
        }
    }

    public bool HasSourceProblem => SourceProblemText is not null;

    /// <summary>True for a failure (red), false for a hint such as a filter that matches nothing.</summary>
    public bool SourceProblemIsError
    {
        get => _sourceProblemIsError;
        private set => SetProperty(ref _sourceProblemIsError, value, nameof(SourceProblemIsError));
    }

    /// <summary>"Raised · 08:06 · 3 sent · 1 done": what the last Raise or row ▶ started.</summary>
    public string PillText
    {
        get => _pillText;
        private set => SetProperty(ref _pillText, value, nameof(PillText));
    }

    public NavSyncPillTone PillTone
    {
        get => _pillTone;
        private set => SetProperty(ref _pillTone, value, nameof(PillTone));
    }

    /// <summary>"▶ Raise 3 signals" from the last read, or "▶ Nothing to raise".</summary>
    public string RaiseText
    {
        get => _raiseText;
        private set => SetProperty(ref _raiseText, value, nameof(RaiseText));
    }

    public string RaiseToolTip =>
        "Re-checks, then raises a signal for every New or Changed fund. Each signal runs steps 1–8 for "
        + "that fund; steps 3, 5, 6 and 7 can call an LLM. The number sent can differ from the button's.";

    public string SendSignalToolTip =>
        "Skips the date check. Runs steps 1–8 for this fund; steps 3, 5, 6 and 7 can call an LLM.";

    /// <summary>True while a refresh or a raise is in flight.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            SetProperty(ref _isBusy, value, nameof(IsBusy));
            UpdateCommands();
        }
    }

    /// <summary>
    /// Mirrors the parent's Run All state, so neither Raise nor a row ▶ starts a run while
    /// one is going. Set by <c>MainWindowViewModel</c>.
    /// </summary>
    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            SetProperty(ref _isRunning, value, nameof(IsRunning));
            UpdateCommands();
        }
    }

    /// <summary>True once the grid has loaded at least once (drives load-on-first-open).</summary>
    public bool HasLoaded
    {
        get => _hasLoaded;
        private set => SetProperty(ref _hasLoaded, value, nameof(HasLoaded));
    }

    /// <summary>One row per candidate fund.</summary>
    public ObservableCollection<NavSyncFundRowViewModel> Rows { get; } = new();

    /// <summary><see cref="Rows"/> filtered by <see cref="GroupFilter"/> and <see cref="SearchText"/>, New and Changed first.</summary>
    public ICollectionView RowsView { get; }

    /// <summary>Steps 1, 3, 9 and 10 when they run once for every fund.</summary>
    public IReadOnlyList<NavSyncUniverseStepViewModel> UniverseSteps { get; } =
        new[] { 1, 3, 9, 10 }.Select(n => new NavSyncUniverseStepViewModel(StepId.From(n))).ToList();

    /// <summary>The filter pill that's on; null shows every fund.</summary>
    public NavSyncFundGroup? GroupFilter
    {
        get => _groupFilter;
        set
        {
            SetProperty(ref _groupFilter, value, nameof(GroupFilter));
            RowsView.Refresh();
        }
    }

    /// <summary>Matches ISIN or name, ignoring case.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            SetProperty(ref _searchText, value, nameof(SearchText));
            RowsView.Refresh();
        }
    }

    public string AllCountText => $"All {Rows.Count}";
    public string WillRaiseCountText => $"Will raise {Count(NavSyncFundGroup.WillRaise)}";
    public string InRunCountText => $"In a run {Count(NavSyncFundGroup.InRun)}";
    public string UpToDateCountText => $"Up to date {Count(NavSyncFundGroup.UpToDate)}";

    /// <summary>The fund the panel shows.</summary>
    public NavSyncFundRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set => SetProperty(ref _selectedRow, value, nameof(SelectedRow));
    }

    /// <summary>Newest first: refreshes, raises, and how each run ended.</summary>
    public ObservableCollection<string> LogLines { get; } = new();

    /// <summary>Re-reads YieldRaccoon and the progress table. Raises nothing.</summary>
    public AsyncCommand RefreshCommand { get; }

    /// <summary>
    /// Re-checks and raises a signal for every New or Changed fund. Off while it sends, and
    /// while the funds it sent are in a run — they leave "Will raise", which it counts.
    /// </summary>
    public AsyncCommand RaiseCommand { get; }

    /// <summary>
    /// Debug: publishes one signal for the row's fund, <em>skipping the date check</em> —
    /// forces the fund through steps 1–8 even when it's Up to date. Goes through the real bus.
    /// </summary>
    public AsyncCommand<NavSyncFundRowViewModel> SendSignalCommand { get; }

    /// <summary>Sets <see cref="GroupFilter"/>; the parameter null shows every fund.</summary>
    public ICommand SetGroupFilterCommand { get; }

    /// <summary>Runtime constructor (DI).</summary>
    public NavSyncViewModel(
        ILogger logger,
        IScheduler uiScheduler,
        INavChangeDetector detector,
        INavSyncOverviewQuery overview,
        NavSyncOptions options,
        NavSourceInfo source,
        INavSignalPublisher publisher,
        IStepEventSource stepEvents) : this()
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _uiScheduler = uiScheduler ?? throw new ArgumentNullException(nameof(uiScheduler));
        _detector = detector ?? throw new ArgumentNullException(nameof(detector));
        _overview = overview ?? throw new ArgumentNullException(nameof(overview));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        ArgumentNullException.ThrowIfNull(stepEvents);

        ShowSource();

        // Every step's ticks: with an ISIN they move that fund's row, without one the strip.
        // Collected off the UI thread for 250 ms, then posted as one batch: a run sends many
        // ticks, and handling them one by one rebuilt the grid on each and froze the window.
        // Every tick is kept, in order.
        _disposables.Add(stepEvents.Events
            .Buffer(TimeSpan.FromMilliseconds(250), Scheduler.Default)
            .Where(batch => batch.Count > 0)
            .ObserveOn(uiScheduler)
            .Subscribe(ApplyStepEvents, ex => _logger.Error(ex, "NAV Sync: step event stream failed")));
    }

    /// <summary>Designer constructor.</summary>
    public NavSyncViewModel()
    {
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = Matches;
        RowsView.SortDescriptions.Add(new SortDescription(nameof(NavSyncFundRowViewModel.SortGroup), ListSortDirection.Ascending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(NavSyncFundRowViewModel.Name), ListSortDirection.Ascending));

        // Rows change group while runs go. Live shaping re-places just the row that changed;
        // a Refresh would rebuild every row in the grid. Live sorting with no properties listed
        // follows the current SortDescriptions, so a column header sort stays live too.
        if (RowsView is ICollectionViewLiveShaping live)
        {
            live.IsLiveSorting = true;
            live.IsLiveFiltering = true;
            live.LiveFilteringProperties.Add(nameof(NavSyncFundRowViewModel.Group));
            live.LiveFilteringProperties.Add(nameof(NavSyncFundRowViewModel.Name));
        }

        RefreshCommand = new AsyncCommand(OnRefreshAsync, () => !IsBusy);
        RaiseCommand = new AsyncCommand(OnRaiseAsync, () => !IsBusy && !IsRunning && Count(NavSyncFundGroup.WillRaise) > 0);
        SendSignalCommand = new AsyncCommand<NavSyncFundRowViewModel>(OnSendSignalAsync, r => r is { IsInRun: false } && !IsRunning);
        SetGroupFilterCommand = new DelegateCommand<NavSyncFundGroup?>(g => GroupFilter = g);
    }

    protected override void OnInitializeInDesignMode()
    {
        base.OnInitializeInDesignMode();
        CompanyLabel = "Schroder";
        SourceStatusText = "configured";
        ReadAtText = "2026-11-30 08:04";
        var nav = new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);
        var prev = new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);
        AddRow(DesignFund("LU0240877869", "Schroder ISF Global Smlr Coms A Acc USD", nav, prev, NavSyncStatusKind.Changed));
        AddRow(DesignFund("LU1983299162", "Schroder ISF Glbl Alt Engy A Acc USD", nav, null, NavSyncStatusKind.New));
        AddRow(DesignFund("LU0228659784", "Schroder ISF BIC A Acc USD", nav, nav, NavSyncStatusKind.UpToDate));
        SelectedRow = Rows[0];
        UpdateCounts();
    }

    /// <summary>
    /// Handles one batch of ticks, in order: moves each fund's row, then refreshes the grid
    /// once if any row changed group, then re-reads the funds whose run ended.
    /// Public so a test or the parent can feed it directly.
    /// </summary>
    public void ApplyStepEvents(IList<StepEvent> batch)
    {
        var now = Now();
        var moved = false;
        var ended = new List<(NavSyncFundRowViewModel Row, StepEvent Tick)>();

        foreach (var tick in batch)
        {
            if (tick.Isin is not { } isin)
            {
                UniverseSteps.FirstOrDefault(u => u.Step == tick.Step)?.Apply(tick, now);
                continue;
            }

            if (!_byIsin.TryGetValue(isin.Value, out var row))
                continue;

            var groupBefore = row.Group;
            var sortBefore = row.SortGroup;
            if (row.ApplyEvent(tick, now))
                ended.Add((row, tick));
            moved |= HasMoved(row, groupBefore, sortBefore);
        }

        if (moved)
            UpdateCounts();

        if (ended.Count > 0)
            _ = OnRunsEndedAsync(ended);
    }

    public void Dispose() => _disposables.Dispose();

    #region Loading

    // Every detector and publisher call goes through Task.Run: SQLite's async methods run
    // synchronously, so a plain await would do the IO here, on the dispatcher, and freeze the
    // window. No ConfigureAwait(false): each await resumes on the UI thread to apply the result.

    private static NavSyncOverviewFund DesignFund(string isin, string name, DateTimeOffset nav, DateTimeOffset? processed, NavSyncStatusKind kind) =>
        NavSyncOverviewFund.From(new NavSyncStatusRow(new Isin(isin), name, "Schroder", nav, processed, kind));

    /// <summary>
    /// <see cref="RefreshCommand"/>: reads the overview in the background, then merges the rows
    /// on the UI thread. Raises nothing.
    /// </summary>
    private async Task OnRefreshAsync()
    {
        if (_overview is null) return;

        IsBusy = true;
        try
        {
            ShowSource();

            var query = _overview;
            var overview = await Task.Run(() => query.GetAsync());
            var rows = overview.Funds;
            Merge(rows);
            ReadAtText = overview.ReadAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            HasLoaded = true;

            SourceProblemIsError = _source is { IsConfigured: false };
            SourceProblemText = rows.Count > 0 ? null
                : SourceProblemIsError ? $"{_source!.Name} is not set. Set it in Settings → NAV Sync."
                : string.IsNullOrWhiteSpace(_options?.CompanyFilter) ? "YieldRaccoon has no funds."
                : $"No fund from \"{_options!.CompanyFilter}\" in YieldRaccoon. The filter is set in Settings → NAV Sync.";

            Log($"Refresh: {rows.Count} funds, {Count(NavSyncFundGroup.WillRaise)} will raise.");
        }
        catch (Exception ex)
        {
            // Keep the rows we had; say what went wrong where it's seen.
            _logger?.Error(ex, "NAV Sync refresh failed");
            SourceProblemIsError = true;
            SourceProblemText = $"✕ Refresh failed · {ex.Message}";
            Log($"Refresh failed: {ex.Message}");
        }
        finally { IsBusy = false; }
    }

    /// <summary>Updates rows in place by ISIN, so a run's dots survive a refresh.</summary>
    private void Merge(IReadOnlyList<NavSyncOverviewFund> rows)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var status in rows)
        {
            seen.Add(status.Isin.Value);
            if (_byIsin.TryGetValue(status.Isin.Value, out var row))
                row.Apply(status);
            else
                AddRow(status);
        }

        foreach (var gone in Rows.Where(r => !seen.Contains(r.Isin)).ToList())
        {
            Rows.Remove(gone);
            _byIsin.Remove(gone.Isin);
        }

        SelectedRow = SelectedRow is { } sel && _byIsin.ContainsKey(sel.Isin)
            ? sel
            : RowsView.Cast<NavSyncFundRowViewModel>().FirstOrDefault();
        UpdateCounts();
    }

    private void AddRow(NavSyncOverviewFund fund)
    {
        var row = new NavSyncFundRowViewModel(fund);
        _byIsin[row.Isin] = row;
        Rows.Add(row);
    }

    private void ShowSource()
    {
        if (_options is null || _source is null) return;
        CompanyLabel = string.IsNullOrWhiteSpace(_options.CompanyFilter) ? "All companies" : _options.CompanyFilter;
        SourceName = _source.Name;
        SourceStatusText = _source.IsConfigured ? "configured" : "not set";
    }

    #endregion

    #region Raising

    /// <summary>
    /// <see cref="RaiseCommand"/>: re-checks and publishes in the background, then marks the
    /// sent funds queued and starts the pill on the UI thread.
    /// </summary>
    private async Task OnRaiseAsync()
    {
        if (_detector is null) return;

        IsBusy = true;
        try
        {
            var detector = _detector;
            var published = await Task.Run(() => detector.DetectAndPublishAsync());
            _logger?.Info("NAV Sync: published {Count} signal(s)", published.Count);

            if (published.Count == 0)
            {
                Log("Raise: nothing new at click time. Nothing sent.");
                PillTone = NavSyncPillTone.None;
                PillText = $"Raise · {Now():HH:mm} · nothing new, nothing sent";
                return;
            }

            StartPill("Raised", published.Select(s => s.Isin.Value));
            Log($"Raised {published.Count} signal(s): {string.Join(", ", published.Select(s => s.Isin.Value))}.");
        }
        catch (Exception ex)
        {
            _logger?.Error(ex, "NAV Sync raise failed");
            PillTone = NavSyncPillTone.Failed;
            PillText = $"✕ Raise failed · {ex.Message}";
            Log($"Raise failed: {ex.Message}");
        }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// <see cref="SendSignalCommand"/>: publishes one signal for the row's fund in the
    /// background, skipping the date check, then marks it queued on the UI thread.
    /// </summary>
    private async Task OnSendSignalAsync(NavSyncFundRowViewModel? row)
    {
        if (_publisher is null || row is null) return;

        try
        {
            // Straight through the bus, skipping the detector's date check: debug affordances
            // bypass policy, not transport.
            var signal = new NavChangeSignal(row.IsinId, row.NavDate, new Company(row.CompanyName));
            var publisher = _publisher;
            await Task.Run(() => publisher.PublishAsync(new[] { signal }));
            _logger?.Info("NAV Sync debug: published 1 signal for {Isin} @ {NavDate:yyyy-MM-dd}", row.Isin, row.NavDate);

            StartPill("Debug ▶", new[] { row.Isin });
            Log($"Debug signal for {row.Isin} @ {row.NavDate:yyyy-MM-dd} (date check skipped).");
        }
        catch (Exception ex)
        {
            _logger?.Error(ex, "NAV Sync debug send-signal failed for {Isin}", row.Isin);
            Log($"Debug signal for {row.Isin} failed: {ex.Message}");
        }
    }

    private void StartPill(string prefix, IEnumerable<string> isins)
    {
        _pending.Clear();
        foreach (var isin in isins)
            _pending.Add(isin);
        _pillPrefix = $"{prefix} · {Now():yyyy-MM-dd HH:mm}";
        _sent = _pending.Count;
        _done = 0;
        _failed = 0;
        PillTone = NavSyncPillTone.Running;
        UpdatePillText();

        // Count the sent funds as in a run now, not when step 1 first ticks: the host buffers
        // signals for a moment, and meanwhile Raise would still count them.
        foreach (var isin in _pending)
            if (_byIsin.TryGetValue(isin, out var row))
                row.MarkQueued();
        UpdateCounts();
    }

    private void UpdatePillText()
    {
        var text = $"{_pillPrefix} · {_sent} sent · {_done} done";
        if (_failed > 0)
            text += $", {_failed} failed";
        PillText = text;
    }

    #endregion

    #region Run end

    /// <summary>
    /// The funds whose run ended in one batch: counts them on the pill, then re-reads them
    /// all with one detector read in the background and refreshes the grid once.
    /// </summary>
    private async Task OnRunsEndedAsync(IReadOnlyList<(NavSyncFundRowViewModel Row, StepEvent Tick)> ended)
    {
        foreach (var (row, tick) in ended)
        {
            var failed = tick.Kind == StepEventKind.Failed;
            Log(failed
                ? $"{row.Isin}: step {tick.Step.Value} failed: {tick.Message}"
                : $"{row.Isin}: run finished.");

            if (_pending.Remove(row.Isin))
            {
                if (failed) _failed++;
                else _done++;
            }
        }

        UpdatePillText();
        if (_pending.Count == 0)
            PillTone = _failed > 0 ? NavSyncPillTone.Failed : NavSyncPillTone.Ok;

        // Re-read the funds: a committed anchor turns one Up to date, a failure leaves it Changed.
        // One read for the batch: the per-fund read loads the whole YieldRaccoon list anyway.
        if (_overview is null) return;
        try
        {
            var query = _overview;
            var overview = await Task.Run(() => query.GetAsync());
            var byIsin = overview.Funds.ToDictionary(f => f.Isin.Value, StringComparer.OrdinalIgnoreCase);

            var moved = false;
            foreach (var (row, _) in ended)
            {
                if (!byIsin.TryGetValue(row.Isin, out var status))
                    continue;
                var groupBefore = row.Group;
                var sortBefore = row.SortGroup;
                row.Apply(status);
                moved |= HasMoved(row, groupBefore, sortBefore);
            }

            if (moved)
                UpdateCounts();
        }
        catch (Exception ex)
        {
            var isins = string.Join(", ", ended.Select(e => e.Row.Isin));
            _logger?.Error(ex, "NAV Sync: re-reading {Isins} after their runs failed", isins);
            Log($"{isins}: re-read after the run failed: {ex.Message}");
        }
    }

    #endregion

    #region Grid

    /// <summary>
    /// True when the row changed group or sort place, so the pill counts and the Raise button
    /// need updating. The grid follows by itself (live shaping, see the constructor).
    /// </summary>
    private static bool HasMoved(NavSyncFundRowViewModel row, NavSyncFundGroup groupBefore, int sortBefore) =>
        row.Group != groupBefore || row.SortGroup != sortBefore;

    private bool Matches(object item)
    {
        if (item is not NavSyncFundRowViewModel row) return false;
        if (GroupFilter is { } group && row.Group != group) return false;

        var text = SearchText.Trim();
        return text.Length == 0
               || row.Isin.Contains(text, StringComparison.OrdinalIgnoreCase)
               || row.Name.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    private int Count(NavSyncFundGroup group) => Rows.Count(r => r.Group == group);

    private void UpdateCounts()
    {
        var raise = Count(NavSyncFundGroup.WillRaise);
        RaiseText = raise switch
        {
            0 => "▶ Nothing to raise",
            1 => "▶ Raise 1 signal",
            _ => $"▶ Raise {raise} signals",
        };
        SummaryText = raise > 0
            ? $"{raise} of {Rows.Count} funds have new NAV"
            : $"All {Rows.Count} funds are up to date";
        RaisePropertiesChanged(nameof(AllCountText), nameof(WillRaiseCountText), nameof(InRunCountText), nameof(UpToDateCountText));
        UpdateCommands();
    }

    /// <summary>
    /// Re-checks every button now, instead of on the next mouse or key input — the work ends
    /// on a background thread, with no input to prompt WPF.
    /// </summary>
    private void UpdateCommands()
    {
        // Null while the base constructor runs the designer's setup.
        RefreshCommand?.RaiseCanExecuteChanged();
        RaiseCommand?.RaiseCanExecuteChanged();
        SendSignalCommand?.RaiseCanExecuteChanged();
    }

    private void Log(string line)
    {
        LogLines.Insert(0, $"{Now():yyyy-MM-dd HH:mm} · {line}");
        while (LogLines.Count > MaxLogLines)
            LogLines.RemoveAt(LogLines.Count - 1);
    }

    private DateTimeOffset Now() => (_uiScheduler?.Now ?? DateTimeOffset.Now).ToLocalTime();

    #endregion
}
