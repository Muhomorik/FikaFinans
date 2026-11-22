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
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;
using NLog;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// The Step 1 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 1. Rows load from the store on first open and on Refresh; live step events
/// and done-signals then update one row each.
/// </summary>
/// <remarks>
/// Deliberately not a <see cref="StepViewModel"/>: that base holds one run per step, and step 1
/// now runs per fund. It goes through <see cref="IStep01DataLoader"/>, never the agent.
/// </remarks>
public sealed class Step1FundsViewModel : ViewModelBase, IDisposable
{
    /// <summary>
    /// When this app process started — a lock taken before it belongs to a process that has
    /// ended, which is what makes a run orphaned rather than still running.
    /// </summary>
    private static readonly DateTimeOffset SessionStartedAt =
        new(System.Diagnostics.Process.GetCurrentProcess().StartTime);

    private const string LoadingText = "Loading funds…";

    private readonly ILogger? _logger;
    private readonly IStep01DataLoader? _step01;
    private readonly INavSignalPublisher? _publisher;
    private readonly CompositeDisposable _disposables = new();

    private Step1FundRowViewModel? _selectedRow;
    private Step1FundStatus? _statusFilter;
    private string _searchText = string.Empty;
    private string _weekLabel = Step1FundRowViewModel.Unknown;
    private string _companyLabel = "All companies";
    private string _summaryText = "Not loaded yet — press Refresh.";
    private string _outputTitle = string.Empty;
    private string _outputJson = string.Empty;
    private string _errorText = string.Empty;
    private bool _isBusy;
    private bool _opened;

    /// <summary>Designer constructor.</summary>
    public Step1FundsViewModel()
    {
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = Matches;
        if (RowsView is ICollectionViewLiveShaping live && live.CanChangeLiveFiltering)
        {
            // A row's status changes while it is on screen; the status filter must follow.
            live.LiveFilteringProperties.Add(nameof(Step1FundRowViewModel.Status));
            live.IsLiveFiltering = true;
        }

        RefreshCommand = new AsyncCommand(RefreshAsync, () => !IsBusy);
        RunStepCommand = new AsyncCommand(RunStepAsync, () => !IsBusy);
        SendSignalCommand = new AsyncCommand<Step1FundRowViewModel>(SendSignalAsync);
        SetStatusFilterCommand = new DelegateCommand<Step1FundStatus?>(s => StatusFilter = s);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step1FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, INavSignalPublisher publisher,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : this()
    {
        ArgumentNullException.ThrowIfNull(uiScheduler);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stepEvents);
        ArgumentNullException.ThrowIfNull(pipelineSignals);

        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));

        CompanyLabel = string.IsNullOrWhiteSpace(options.CompanyFilter) ? "All companies" : options.CompanyFilter;

        // Every step's per-fund ticks: step 1's move the status, any step's start moves "At step".
        _disposables.Add(stepEvents.Events
            .Where(tick => tick.Isin is not null)
            .ObserveOn(uiScheduler)
            .Subscribe(ApplyStepEvent));

        // The done-signal names the run, so the fund's stored record is read back from it.
        // Caught per load: an error reaching Subscribe would end the stream for the session.
        _disposables.Add(pipelineSignals.Signals
            .OfType<Step01DoneSignal>()
            .ObserveOn(uiScheduler)
            .Select(done => Observable
                .FromAsync(() => LoadRowOutputAsync(done))
                .Catch((Exception ex) =>
                {
                    _logger.Error(ex, "Step 1 row output load failed — isin={0}, runId={1}",
                        done.Isin.Value, done.RunId.Value);
                    return Observable.Empty<System.Reactive.Unit>();
                }))
            .Concat()
            .Subscribe());
    }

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
        private set => SetProperty(ref _summaryText, value, nameof(SummaryText));
    }

    /// <summary>
    /// The tab header's pip: running if any fund is, else failed if any did, else done if any
    /// is, else not run.
    /// </summary>
    public string StatusPip =>
        Rows.Any(r => r.Status == Step1FundStatus.Running) ? "⟳"
        : Rows.Any(r => r.Status == Step1FundStatus.Failed) ? "!"
        : Rows.Any(r => r.Status == Step1FundStatus.Done) ? "✓"
        : "·";

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value, nameof(IsBusy));
    }

    // ── Grid ──────────────────────────────────────────────────────────

    public ObservableCollection<Step1FundRowViewModel> Rows { get; } = new();

    /// <summary>The rows as the grid shows them — filtered by status and search.</summary>
    public ICollectionView RowsView { get; }

    /// <summary>The status the grid shows; null shows every status.</summary>
    public Step1FundStatus? StatusFilter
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

    public Step1FundRowViewModel? SelectedRow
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

    /// <summary>The header's debug run: every fund through the step, shown but never stored.</summary>
    public ICommand RunStepCommand { get; }

    /// <summary>
    /// Debug: publishes one NAV signal for a row's fund at its latest NAV date, bypassing the
    /// detector's dedup — the same as NAV Sync's row button. Always enabled.
    /// </summary>
    public ICommand SendSignalCommand { get; }

    /// <summary>Sets <see cref="StatusFilter"/>; the parameter null shows every status.</summary>
    public ICommand SetStatusFilterCommand { get; }

    // ── Lifecycle ─────────────────────────────────────────────────────

    /// <summary>
    /// Called each time the tab is selected. The first call of the session fails the runs
    /// orphaned at step 1, then loads the grid. Never throws — the caller does not await it.
    /// </summary>
    public async Task OnOpenedAsync()
    {
        if (_opened) return;
        _opened = true;

        // Busy before the first await, so the spinner shows while the tab paints.
        IsBusy = true;
        SummaryText = LoadingText;
        try
        {
            if (_step01 is not null)
            {
                var step01 = _step01;
                var failed = await Task.Run(() => step01.FailOrphanedRunsAsync(SessionStartedAt));
                if (failed > 0)
                    _logger?.Info("Step 1 tab: {0} orphaned run(s) failed", failed);
            }

            await RefreshAsync();
        }
        catch (Exception ex)
        {
            // Caught here: nothing awaits this, so an escaping exception would be lost.
            _logger?.Error(ex, "Step 1 tab first-open work failed");
            SummaryText = "Load failed — see log.";
        }
        finally { IsBusy = false; }
    }

    public void Dispose() => _disposables.Dispose();

    // ── Work ──────────────────────────────────────────────────────────

    private async Task RefreshAsync()
    {
        if (_step01 is null) return;

        IsBusy = true;
        SummaryText = LoadingText;
        try
        {
            // Microsoft.Data.Sqlite's async calls run synchronously, so the reads go to the
            // thread pool; awaiting Task.Run comes back to the UI thread to rebuild the rows.
            var step01 = _step01;
            var (universe, progress) = await Task.Run(async () =>
                (await step01.ReadUniverseAsync(), await step01.ReadStatusAsync()));
            var byIsin = progress.ToDictionary(p => p.Isin, StringComparer.Ordinal);

            var selectedIsin = SelectedRow?.Isin;

            Rows.Clear();
            foreach (var fund in universe.Funds.OrderBy(f => f.Name, StringComparer.CurrentCulture))
            {
                var row = new Step1FundRowViewModel(fund);
                row.ApplyProgress(byIsin.GetValueOrDefault(fund.Isin.Value));
                Rows.Add(row);
            }

            WeekLabel = string.IsNullOrEmpty(universe.Week.Value) ? Step1FundRowViewModel.Unknown : universe.Week.Value;
            SummaryText = $"{Rows.Count} funds";
            SelectedRow = Rows.FirstOrDefault(r => r.Isin == selectedIsin);
            RaisePropertyChanged(nameof(StatusPip));
        }
        catch (Exception ex)
        {
            _logger?.Error(ex, "Step 1 tab refresh failed");
            SummaryText = "Refresh failed — see log.";
        }
        finally { IsBusy = false; }
    }

    private async Task RunStepAsync()
    {
        if (_step01 is null) return;

        IsBusy = true;
        try
        {
            var step01 = _step01;
            var output = await Task.Run(() => step01.ComputeOutputAsync());

            // The debug run is not one fund's, so it replaces the selection in the panel.
            SelectedRow = null;
            OutputJson = JsonSerializer.Serialize(output.Funds, JsonOptions.Default);
            OutputTitle = $"Debug run, not stored — {output.Funds.Count} funds — week {output.IsoWeek}";
            ErrorText = string.Empty;
        }
        catch (Exception ex)
        {
            _logger?.Error(ex, "Step 1 debug run failed");
            SelectedRow = null;
            OutputJson = string.Empty;
            OutputTitle = "Debug run failed";
            ErrorText = ex.Message;
        }
        finally { IsBusy = false; }
    }

    private async Task SendSignalAsync(Step1FundRowViewModel? row)
    {
        if (_publisher is null || row is null) return;

        try
        {
            var signal = new NavChangeSignal(new Isin(row.Isin), row.LatestNavDate);
            await _publisher.PublishAsync(new[] { signal });
            _logger?.Info("Step 1 debug: published 1 signal for {0} @ {1:yyyy-MM-dd}", row.Isin, row.LatestNavDate);
        }
        catch (Exception ex)
        {
            _logger?.Error(ex, "Step 1 debug send-signal failed for {0}", row.Isin);
        }
    }

    private void ApplyStepEvent(StepEvent tick)
    {
        var row = Find(tick.Isin);
        if (row is null) return;

        // Any step starting for the fund says how far its run has got.
        if (tick.Kind == StepEventKind.Started)
            row.CurrentStep = tick.Step.Value;

        if (tick.Step != StepId.DataLoader) return;

        switch (tick.Kind)
        {
            case StepEventKind.Started:
                row.MarkStarted(DateTimeOffset.Now);
                break;

            case StepEventKind.Succeeded:
                row.Status = Step1FundStatus.Done;
                row.DurationText = FormatDuration(tick.Duration);
                break;

            case StepEventKind.Failed:
                row.Status = Step1FundStatus.Failed;
                row.ErrorText = tick.Message ?? "unknown error";
                row.DurationText = FormatDuration(tick.Duration);
                break;
        }

        RaisePropertyChanged(nameof(StatusPip));
        if (row == SelectedRow) ShowSelectedRow();
    }

    private async Task LoadRowOutputAsync(Step01DoneSignal done)
    {
        var row = Find(done.Isin);
        if (row is null || _step01 is null) return;

        row.NavDate = done.NavDate;
        row.RunId = done.RunId;

        var step01 = _step01;
        var output = await Task.Run(() => step01.ReadOutputAsync(done.RunId));
        var record = output?.Funds.FirstOrDefault(f => f.Isin == done.Isin);
        row.SetOutput(record is null ? null : JsonSerializer.Serialize(record, JsonOptions.Default));

        if (row == SelectedRow) ShowSelectedRow();
    }

    private void ShowSelectedRow()
    {
        var row = SelectedRow;
        if (row is null) return;

        OutputTitle = row.RunIdText;
        OutputJson = row.OutputJson;
        ErrorText = row.ErrorText;
    }

    private Step1FundRowViewModel? Find(Isin? isin)
        => isin is null ? null : Rows.FirstOrDefault(r => r.Isin == isin.Value.Value);

    private bool Matches(object item)
    {
        if (item is not Step1FundRowViewModel row) return false;
        if (StatusFilter is { } status && row.Status != status) return false;
        if (SearchText.Length == 0) return true;

        return row.Isin.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
               || row.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatDuration(TimeSpan? duration)
        => duration is { } d ? $"{d.TotalSeconds:N1} s" : string.Empty;
}
