using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Input;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;
using NLog;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// A per-fund step tab: one row per fund of the configured company, each showing where that
/// fund stands at <see cref="Step"/>. Rows load from the store on first open and on Refresh;
/// live step events and done-signals then update one row each.
/// </summary>
/// <remarks>
/// Deliberately not a <see cref="StepViewModel"/>: that base holds one run per step, and these
/// steps run per fund. A step's tab supplies its reads through its handler, never the agent
/// or the store.
/// </remarks>
/// <typeparam name="TRow">The step's row view model.</typeparam>
public abstract class FundStepTabViewModel<TRow> : ViewModelBase, IDisposable
    where TRow : FundStepRowViewModel
{
    /// <summary>
    /// When this app process started — a lock taken before it belongs to a process that has
    /// ended, which is what makes a run orphaned rather than still running.
    /// </summary>
    private static readonly DateTimeOffset SessionStartedAt =
        new(System.Diagnostics.Process.GetCurrentProcess().StartTime);

    private const string LoadingText = "Loading funds…";

    private readonly CompositeDisposable _disposables = new();

    private TRow? _selectedRow;
    private FundStepStatus? _statusFilter;
    private string _searchText = string.Empty;
    private string _weekLabel = FundStepRowViewModel.Unknown;
    private string _companyLabel = "All companies";
    private string _summaryText = "Not loaded yet — press Refresh.";
    private string _outputTitle = string.Empty;
    private string _outputJson = string.Empty;
    private string _errorText = string.Empty;
    private bool _isBusy;
    private bool _opened;

    /// <summary>Designer constructor: no logger and no subscriptions, so nothing loads.</summary>
    protected FundStepTabViewModel()
    {
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = Matches;
        if (RowsView is ICollectionViewLiveShaping live && live.CanChangeLiveFiltering)
        {
            // A row's status changes while it is on screen; the status filter must follow.
            live.LiveFilteringProperties.Add(nameof(FundStepRowViewModel.Status));
            live.IsLiveFiltering = true;
        }

        RefreshCommand = new AsyncCommand(RefreshAsync, () => !IsBusy);
        RunStepCommand = new AsyncCommand(RunStepAsync, () => !IsBusy);
        SetStatusFilterCommand = new DelegateCommand<FundStepStatus?>(s => StatusFilter = s);
    }

    /// <summary>Runtime constructor: subscribes to the live events and done-signals.</summary>
    protected FundStepTabViewModel(
        ILogger logger, IScheduler uiScheduler, NavSyncOptions options,
        IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : this()
    {
        ArgumentNullException.ThrowIfNull(uiScheduler);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stepEvents);
        ArgumentNullException.ThrowIfNull(pipelineSignals);

        Logger = logger ?? throw new ArgumentNullException(nameof(logger));

        CompanyLabel = string.IsNullOrWhiteSpace(options.CompanyFilter) ? "All companies" : options.CompanyFilter;

        // Every step's per-fund ticks: this step's move the status, any step's start moves "At step".
        _disposables.Add(stepEvents.Events
            .Where(tick => tick.Isin is not null)
            .ObserveOn(uiScheduler)
            .Subscribe(ApplyStepEvent));

        // The done-signal names the run, so the fund's stored record is read back from it.
        // Caught per load: an error reaching Subscribe would end the stream for the session.
        _disposables.Add(pipelineSignals.Signals
            .OfType<IStepDoneSignal>()
            .Where(IsDoneSignal)
            .ObserveOn(uiScheduler)
            .Select(done => Observable
                .FromAsync(() => LoadRowOutputAsync(done))
                .Catch((Exception ex) =>
                {
                    Logger.Error(ex, "Step {0} row output load failed — isin={1}, runId={2}",
                        Step.Value, done.Isin.Value, done.RunId.Value);
                    return Observable.Empty<System.Reactive.Unit>();
                }))
            .Concat()
            .Subscribe());
    }

    /// <summary>Null only under the designer constructor.</summary>
    protected ILogger? Logger { get; }

    /// <summary>The step this tab shows.</summary>
    protected abstract StepId Step { get; }

    // ── Header ────────────────────────────────────────────────────────

    /// <summary>The latest week the NAV source has data for. Not selectable.</summary>
    public string WeekLabel
    {
        get => _weekLabel;
        private set => SetProperty(ref _weekLabel, value, nameof(WeekLabel));
    }

    /// <summary>The configured company filter, or "All companies" when blank. Not selectable.</summary>
    public string CompanyLabel
    {
        get => _companyLabel;
        private set => SetProperty(ref _companyLabel, value, nameof(CompanyLabel));
    }

    /// <summary>One line on the last load or run — what it found, or that it failed.</summary>
    public string SummaryText
    {
        get => _summaryText;
        protected set => SetProperty(ref _summaryText, value, nameof(SummaryText));
    }

    /// <summary>
    /// The tab header's pip: running if any fund is, else failed if any did, else done if any
    /// is, else not run.
    /// </summary>
    public string StatusPip =>
        Rows.Any(r => r.Status == FundStepStatus.Running) ? "⟳"
        : Rows.Any(r => r.Status == FundStepStatus.Failed) ? "!"
        : Rows.Any(r => r.Status == FundStepStatus.Done) ? "✓"
        : "·";

    /// <summary>True while the grid loads or a debug run works; the view shows a spinner.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        protected set => SetProperty(ref _isBusy, value, nameof(IsBusy));
    }

    // ── Grid ──────────────────────────────────────────────────────────

    public ObservableCollection<TRow> Rows { get; } = new();

    /// <summary>The rows as the grid shows them — filtered by status and search.</summary>
    public ICollectionView RowsView { get; }

    /// <summary>The status the grid shows; null shows every status.</summary>
    public FundStepStatus? StatusFilter
    {
        get => _statusFilter;
        set
        {
            SetProperty(ref _statusFilter, value, nameof(StatusFilter));
            RowsView.Refresh();
        }
    }

    /// <summary>Matches the ISIN or the name, case-insensitive.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            SetProperty(ref _searchText, value ?? string.Empty, nameof(SearchText));
            RowsView.Refresh();
        }
    }

    public TRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            SetProperty(ref _selectedRow, value, nameof(SelectedRow));
            ShowSelectedRow();
        }
    }

    // ── Output panel + error expander ─────────────────────────────────

    /// <summary>What the output panel shows: the selected fund's run id, or the debug run.</summary>
    public string OutputTitle
    {
        get => _outputTitle;
        private set => SetProperty(ref _outputTitle, value, nameof(OutputTitle));
    }

    public string OutputJson
    {
        get => _outputJson;
        private set => SetProperty(ref _outputJson, value, nameof(OutputJson));
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value, nameof(ErrorText));
    }

    // ── Commands ──────────────────────────────────────────────────────

    /// <summary>Reloads the fund list and every fund's progress from the store.</summary>
    public ICommand RefreshCommand { get; }

    /// <summary>The header's debug run: the step computed, shown but never stored.</summary>
    public ICommand RunStepCommand { get; }

    /// <summary>Sets <see cref="StatusFilter"/>; the parameter null shows every status.</summary>
    public ICommand SetStatusFilterCommand { get; }

    // ── What each step supplies ───────────────────────────────────────

    /// <summary>Fails the runs orphaned at the step; returns how many.</summary>
    protected abstract Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore);

    /// <summary>The funds the tab lists, with the latest week.</summary>
    protected abstract Task<Step01Universe> ReadUniverseAsync();

    /// <summary>Every fund's progress, with the step's output as <c>OutputJson</c>.</summary>
    protected abstract Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync();

    /// <summary>
    /// The step's done-signal for a row's fund. Called on the UI thread; it moves its own
    /// reads to the thread pool. A step whose row shows its stored record calls
    /// <see cref="LoadStoredRecordAsync"/>.
    /// </summary>
    protected abstract Task OnDoneAsync(TRow row, IStepDoneSignal done);

    /// <summary>
    /// The header's debug run: the JSON it computed and the panel's title for it. Called on
    /// the UI thread, so it can read the rows; it moves its own store and agent work to the
    /// thread pool.
    /// </summary>
    protected abstract Task<(string Json, string Title)> ComputeDebugRunAsync();

    /// <summary>
    /// After a refresh has rebuilt the rows, before the selection is restored — for a step
    /// whose rows need more than the status read. Called on the UI thread.
    /// </summary>
    protected virtual Task OnRowsLoadedAsync() => Task.CompletedTask;

    /// <summary>What the output panel shows for the selected row; the row's stored output by default.</summary>
    protected virtual string PanelJsonFor(TRow row) => row.OutputJson;

    /// <summary>The output panel's title for the selected row; its run id by default.</summary>
    protected virtual string PanelTitleFor(TRow row) => row.RunIdText;

    /// <summary>
    /// Another step's per-fund event, for a step whose rows react to it. The base has already
    /// moved "At step" on a start.
    /// </summary>
    protected virtual void OnOtherStepEvent(TRow row, StepEvent tick)
    {
    }

    /// <summary>True for the step's own done-signal.</summary>
    protected abstract bool IsDoneSignal(IStepDoneSignal signal);

    /// <summary>A row for one fund of the universe.</summary>
    protected abstract TRow CreateRow(Step01Fund fund);

    // ── Lifecycle ─────────────────────────────────────────────────────

    /// <summary>
    /// Called each time the tab is selected. The first call of the session fails the runs
    /// orphaned at the step, then loads the grid. Never throws — the caller does not await it.
    /// </summary>
    public async Task OnOpenedAsync()
    {
        // The designer constructor has no logger; it has nothing to load either.
        if (_opened || Logger is null) return;
        _opened = true;

        // Busy before the first await, so the spinner shows while the tab paints.
        IsBusy = true;
        SummaryText = LoadingText;
        try
        {
            var failed = await Task.Run(() => FailOrphanedRunsAsync(SessionStartedAt));
            if (failed > 0)
                Logger.Info("Step {0} tab: {1} orphaned run(s) failed", Step.Value, failed);

            await RefreshAsync();
        }
        catch (Exception ex)
        {
            // Caught here: nothing awaits this, so an escaping exception would be lost.
            Logger.Error(ex, "Step {0} tab first-open work failed", Step.Value);
            SummaryText = "Load failed — see log.";
        }
        finally { IsBusy = false; }
    }

    public void Dispose() => _disposables.Dispose();

    // ── Work ──────────────────────────────────────────────────────────

    private async Task RefreshAsync()
    {
        if (Logger is null) return;

        IsBusy = true;
        SummaryText = LoadingText;
        try
        {
            // Microsoft.Data.Sqlite's async calls run synchronously, so the reads go to the
            // thread pool; awaiting Task.Run comes back to the UI thread to rebuild the rows.
            var (universe, progress) = await Task.Run(async () =>
                (await ReadUniverseAsync(), await ReadStatusAsync()));
            var byIsin = progress.ToDictionary(p => p.Isin, StringComparer.Ordinal);

            var selectedIsin = SelectedRow?.Isin;

            Rows.Clear();
            foreach (var fund in universe.Funds.OrderBy(f => f.Name, StringComparer.CurrentCulture))
            {
                var row = CreateRow(fund);
                row.ApplyProgress(byIsin.GetValueOrDefault(fund.Isin.Value));
                Rows.Add(row);
            }

            await OnRowsLoadedAsync();

            WeekLabel = string.IsNullOrEmpty(universe.Week.Value) ? FundStepRowViewModel.Unknown : universe.Week.Value;
            SummaryText = $"{Rows.Count} funds";
            SelectedRow = Rows.FirstOrDefault(r => r.Isin == selectedIsin);
            RaisePropertyChanged(nameof(StatusPip));
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step {0} tab refresh failed", Step.Value);
            SummaryText = "Refresh failed — see log.";
        }
        finally { IsBusy = false; }
    }

    private async Task RunStepAsync()
    {
        if (Logger is null) return;

        IsBusy = true;
        try
        {
            var (json, title) = await ComputeDebugRunAsync();
            ShowDebugRun(json, title);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step {0} debug run failed", Step.Value);
            ShowDebugRun(string.Empty, "Debug run failed", ex.Message);
        }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// Shows a debug run in the output panel. A debug run is not the selected fund's stored
    /// output, so it replaces the selection.
    /// </summary>
    protected void ShowDebugRun(string json, string title, string error = "")
    {
        SelectedRow = null;
        OutputJson = json;
        OutputTitle = title;
        ErrorText = error;
    }

    private void ApplyStepEvent(StepEvent tick)
    {
        var row = Find(tick.Isin);
        if (row is null) return;

        // Any step starting for the fund says how far its run has got.
        if (tick.Kind == StepEventKind.Started)
            row.CurrentStep = tick.Step.Value;

        if (tick.Step != Step)
        {
            OnOtherStepEvent(row, tick);
            RaisePropertyChanged(nameof(StatusPip));
            if (row == SelectedRow) ShowSelectedRow();
            return;
        }

        switch (tick.Kind)
        {
            case StepEventKind.Started:
                row.MarkStarted(DateTimeOffset.Now);
                break;

            case StepEventKind.Succeeded:
                row.Status = FundStepStatus.Done;
                row.DurationText = FormatDuration(tick.Duration);
                break;

            case StepEventKind.Failed:
                row.Status = FundStepStatus.Failed;
                row.ErrorText = tick.Message ?? "unknown error";
                row.DurationText = FormatDuration(tick.Duration);
                break;
        }

        RaisePropertyChanged(nameof(StatusPip));
        if (row == SelectedRow) ShowSelectedRow();
    }

    private async Task LoadRowOutputAsync(IStepDoneSignal done)
    {
        var row = Find(done.Isin);
        if (row is null) return;

        await OnDoneAsync(row, done);

        if (row == SelectedRow) ShowSelectedRow();
    }

    /// <summary>
    /// Reads back the record the step stored for the done-signal's run and puts it on the row.
    /// The read goes to the thread pool; the row is written back on the UI thread.
    /// </summary>
    /// <param name="row">The done fund's row.</param>
    /// <param name="done">The step's done-signal.</param>
    /// <param name="read">The step's read of one run's stored output; null when there is none.</param>
    protected static async Task LoadStoredRecordAsync(
        TRow row, IStepDoneSignal done, Func<PipelineRunId, Task<StepOutput?>> read)
    {
        row.NavDate = done.NavDate;
        row.RunId = done.RunId;

        var output = await Task.Run(() => read(done.RunId));
        var record = output?.Funds.FirstOrDefault(f => f.Isin == done.Isin);
        row.SetOutput(record is null ? null : JsonSerializer.Serialize(record, JsonOptions.Default));
    }

    /// <summary>Shows the selected row in the output panel and the error expander.</summary>
    protected void ShowSelectedRow()
    {
        var row = SelectedRow;
        if (row is null) return;

        OutputTitle = PanelTitleFor(row);
        OutputJson = PanelJsonFor(row);
        ErrorText = row.ErrorText;
    }

    private TRow? Find(Isin? isin)
        => isin is null ? null : Rows.FirstOrDefault(r => r.Isin == isin.Value.Value);

    private bool Matches(object item)
    {
        if (item is not TRow row) return false;
        if (StatusFilter is { } status && row.Status != status) return false;
        if (SearchText.Length == 0) return true;

        return row.Isin.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
               || row.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatDuration(TimeSpan? duration)
        => duration is { } d ? $"{d.TotalSeconds:N1} s" : string.Empty;
}
