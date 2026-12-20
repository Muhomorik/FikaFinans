using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Configs;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;
using FikaFinans.Wpf.Services;
using FikaFinans.Wpf.Views.Charts;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using NLog;
using SkiaSharp;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// The Step 9 tab: one pass over the whole universe, shown per fund — on a NAV chart first,
/// and as a grid with each fund's recommendation, conviction, rank, peers and rotation pair.
/// The barrier and the pass sit in the header, once. Goes through
/// <see cref="IStep09UniverseEnricher"/>, never the agent.
/// </summary>
/// <remarks>
/// Not a <see cref="FundStepTabViewModel{TRow}"/>: step 9 has no per-fund run, done-signal or
/// orphaned run, which is what that base is built on. The fund list and each fund's run (for
/// the fund dialog) come from step 1's handler, as on every per-fund tab.
/// </remarks>
public sealed class Step9FundsViewModel : ViewModelBase, IDisposable
{
    private const string LoadingText = "Loading funds…";

    /// <summary>The alpha of the lines that aren't selected, while one is.</summary>
    private const byte FadedAlpha = 60;

    private readonly CompositeDisposable _disposables = new();
    private readonly IStep01DataLoader? _step01;
    private readonly IStep09UniverseEnricher? _step09;
    private readonly IFundDetailDialogService? _fundDialog;

    /// <summary>Each fund's chart line and its signal colour, so a selection can restyle them.</summary>
    private readonly Dictionary<string, (LineSeries<DateTimePoint> Series, SKColor Color)> _lines =
        new(StringComparer.Ordinal);

    private ConvictionWeights? _weights;
    private bool _opened;

    private Step9FundRowViewModel? _selectedRow;
    private Step9BarrierStatus? _barrierFilter;
    private string _searchText = string.Empty;
    private string _companyLabel = "All companies";
    private string _summaryText = "Not loaded yet — press Refresh.";
    private FundStepStatus _passStatus;
    private string _passText = string.Empty;
    private string _barrierText = string.Empty;
    private bool _isBarrierClosed;
    private bool _isChartView = true;
    private bool _isDebugPass;
    private string _debugBannerText = string.Empty;
    private string _warningsText = string.Empty;
    private string _selectedPairText = string.Empty;
    private string _outputTitle = string.Empty;
    private string _outputJson = string.Empty;
    private bool _isBusy;
    private IEnumerable<ISeries>? _signalsSeries;
    private IEnumerable<SignalsLegendItem>? _signalsLegend;

    /// <summary>Designer constructor: no logger and no subscriptions, so nothing loads.</summary>
    public Step9FundsViewModel()
    {
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = Matches;

        // Step 10's order: entries, exits, Maintain, Skip; within each by rank, then conviction.
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step9FundRowViewModel.SortGroup), ListSortDirection.Ascending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step9FundRowViewModel.RankValue), ListSortDirection.Ascending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step9FundRowViewModel.Conviction), ListSortDirection.Descending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step9FundRowViewModel.Name), ListSortDirection.Ascending));

        RefreshCommand = new AsyncCommand(RefreshAsync, () => !IsBusy);
        RunPassCommand = new AsyncCommand(RunPassAsync, () => !IsBusy);
        BackToStoredCommand = new AsyncCommand(BackToStoredAsync, () => IsDebugPass && !IsBusy);
        SetBarrierFilterCommand = new DelegateCommand<Step9BarrierStatus?>(s => BarrierFilter = s);
        SelectFundCommand = new DelegateCommand<string?>(SelectFund);
        OpenFundCommand = new DelegateCommand<string?>(OpenFund);
    }

    /// <summary>Runtime constructor (DI): follows the pass's events and re-checks the barrier.</summary>
    public Step9FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep09UniverseEnricher step09, IFundDetailDialogService fundDialog,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : this()
    {
        ArgumentNullException.ThrowIfNull(uiScheduler);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stepEvents);
        ArgumentNullException.ThrowIfNull(pipelineSignals);

        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step09 = step09 ?? throw new ArgumentNullException(nameof(step09));
        _fundDialog = fundDialog ?? throw new ArgumentNullException(nameof(fundDialog));

        CompanyLabel = string.IsNullOrWhiteSpace(options.CompanyFilter) ? "All companies" : options.CompanyFilter;

        // The tab follows the pass rather than running it: whoever drove it — step 8's
        // done-signal or the daily timer locally, a Function in Azure — reports through this
        // stream, with no fund.
        var passTicks = stepEvents.Events
            .Where(tick => tick.Step == StepId.UniverseEnricher)
            .ObserveOn(uiScheduler);

        _disposables.Add(passTicks.Subscribe(ApplyPassEvent));

        // No done-signal follows step 9 to the UI, so the pass's own Succeeded is the cue to
        // reload. Caught per load: an error reaching Subscribe would end the stream.
        _disposables.Add(passTicks
            .Where(tick => tick.Kind == StepEventKind.Succeeded)
            .Select(_ => Observable
                .FromAsync(LoadStoredPassAsync)
                .Catch((Exception ex) =>
                {
                    Logger.Error(ex, "Step 9 tab: stored pass load failed");
                    return Observable.Empty<Unit>();
                }))
            .Concat()
            .Subscribe());

        // A fund starting a new run gets a fresh progress row, which clears its step 9 record.
        var restarts = stepEvents.Events
            .Where(tick => tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started && tick.Isin is not null);

        _disposables.Add(restarts
            .ObserveOn(uiScheduler)
            .Subscribe(OnFundRestarted));

        // The barrier moves as funds finish step 8 or start again. Throttled: a batch finishing
        // together needs one read, not one per fund.
        _disposables.Add(Observable
            .Merge(
                pipelineSignals.Signals.OfType<Step08DoneSignal>().Select(_ => Unit.Default),
                restarts.Select(_ => Unit.Default))
            .Throttle(TimeSpan.FromSeconds(1))
            .ObserveOn(uiScheduler)
            .Select(_ => Observable
                .FromAsync(RefreshBarrierAsync)
                .Catch((Exception ex) =>
                {
                    Logger.Error(ex, "Step 9 tab: barrier re-check failed");
                    return Observable.Empty<Unit>();
                }))
            .Concat()
            .Subscribe());
    }

    /// <summary>Null only under the designer constructor.</summary>
    private ILogger? Logger { get; }

    // ── Header ────────────────────────────────────────────────────────

    /// <summary>The configured company filter, or "All companies" when blank. Not selectable.</summary>
    public string CompanyLabel
    {
        get => _companyLabel;
        private set => SetProperty(ref _companyLabel, value, nameof(CompanyLabel));
    }

    /// <summary>One line on the last load — what it found, or that it failed.</summary>
    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value, nameof(SummaryText));
    }

    /// <summary>Where the pass stands: running, done, failed, or none stored.</summary>
    public FundStepStatus PassStatus
    {
        get => _passStatus;
        private set
        {
            SetProperty(ref _passStatus, value, nameof(PassStatus));
            RaisePropertyChanged(nameof(StatusPip));
        }
    }

    /// <summary>The pass pill's text, e.g. "Pass done 21:02:10 · 3.4 s" or "Pass stored · 16 of 16 funds".</summary>
    public string PassText
    {
        get => _passText;
        private set => SetProperty(ref _passText, value, nameof(PassText));
    }

    /// <summary>The tab header's pip, from the pass.</summary>
    public string StatusPip => PassStatus switch
    {
        FundStepStatus.Running => "⟳",
        FundStepStatus.Done => "✓",
        FundStepStatus.Failed => "!",
        _ => "·",
    };

    /// <summary>The barrier pill's text, e.g. "Barrier closed · 16 of 16 through step 8".</summary>
    public string BarrierText
    {
        get => _barrierText;
        private set => SetProperty(ref _barrierText, value, nameof(BarrierText));
    }

    /// <summary>True when no fund holds the pass back.</summary>
    public bool IsBarrierClosed
    {
        get => _isBarrierClosed;
        private set => SetProperty(ref _isBarrierClosed, value, nameof(IsBarrierClosed));
    }

    /// <summary>True while the tab loads or a debug pass works; the view shows a spinner.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value, nameof(IsBusy));
    }

    // ── Chart | Funds ─────────────────────────────────────────────────

    /// <summary>True shows the chart on the left, false the grid. The chart comes first.</summary>
    public bool IsChartView
    {
        get => _isChartView;
        set
        {
            SetProperty(ref _isChartView, value, nameof(IsChartView));
            RaisePropertyChanged(nameof(IsFundsView));
        }
    }

    /// <summary>The other side of <see cref="IsChartView"/>, for the Funds toggle and the grid's visibility.</summary>
    public bool IsFundsView
    {
        get => !_isChartView;
        set => IsChartView = !value;
    }

    /// <summary>One line per fund with a record: NAV rebased to 100, coloured by signal.</summary>
    public IEnumerable<ISeries>? SignalsSeries
    {
        get => _signalsSeries;
        private set => SetProperty(ref _signalsSeries, value, nameof(SignalsSeries));
    }

    public IEnumerable<SignalsLegendItem>? SignalsLegend
    {
        get => _signalsLegend;
        private set => SetProperty(ref _signalsLegend, value, nameof(SignalsLegend));
    }

    // ── Grid ──────────────────────────────────────────────────────────

    public ObservableCollection<Step9FundRowViewModel> Rows { get; } = new();

    /// <summary>The rows as the grid shows them — filtered by barrier and search, in step 10's order.</summary>
    public ICollectionView RowsView { get; }

    /// <summary>The barrier status the grid shows; null shows every fund.</summary>
    public Step9BarrierStatus? BarrierFilter
    {
        get => _barrierFilter;
        set
        {
            SetProperty(ref _barrierFilter, value, nameof(BarrierFilter));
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

    /// <summary>The selected fund, shared by the chart and the grid.</summary>
    public Step9FundRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            SetProperty(ref _selectedRow, value, nameof(SelectedRow));
            ShowSelectedRow();
        }
    }

    // ── Panel, banner, expander ───────────────────────────────────────

    /// <summary>The panel's title: the selected fund's ISIN and name.</summary>
    public string OutputTitle
    {
        get => _outputTitle;
        private set => SetProperty(ref _outputTitle, value, nameof(OutputTitle));
    }

    /// <summary>The selected fund's record from the pass shown; empty when it has none.</summary>
    public string OutputJson
    {
        get => _outputJson;
        private set => SetProperty(ref _outputJson, value, nameof(OutputJson));
    }

    /// <summary>The selected fund's rotation pair and the other funds in it, or why there is none.</summary>
    public string SelectedPairText
    {
        get => _selectedPairText;
        private set => SetProperty(ref _selectedPairText, value, nameof(SelectedPairText));
    }

    /// <summary>True while the chart and grid show a debug pass rather than the stored one.</summary>
    public bool IsDebugPass
    {
        get => _isDebugPass;
        private set => SetProperty(ref _isDebugPass, value, nameof(IsDebugPass));
    }

    /// <summary>The amber banner's text while a debug pass shows.</summary>
    public string DebugBannerText
    {
        get => _debugBannerText;
        private set => SetProperty(ref _debugBannerText, value, nameof(DebugBannerText));
    }

    /// <summary>
    /// The expander's text: a failed pass's message, or a debug pass's warnings. A stored pass
    /// keeps no warnings — they go to the log.
    /// </summary>
    public string WarningsText
    {
        get => _warningsText;
        private set => SetProperty(ref _warningsText, value, nameof(WarningsText));
    }

    // ── Commands ──────────────────────────────────────────────────────

    /// <summary>Reloads the funds, the barrier, the stored pass and the weights.</summary>
    public ICommand RefreshCommand { get; }

    /// <summary>
    /// The debug pass: over the universe as it stands, shown but never stored. Not free: one
    /// LLM call per entry with peers.
    /// </summary>
    public ICommand RunPassCommand { get; }

    /// <summary>Leaves a debug pass and shows the stored one again.</summary>
    public ICommand BackToStoredCommand { get; }

    /// <summary>Sets <see cref="BarrierFilter"/>; the parameter null shows every fund.</summary>
    public ICommand SetBarrierFilterCommand { get; }

    /// <summary>Selects a fund by ISIN — the chart's click.</summary>
    public ICommand SelectFundCommand { get; }

    /// <summary>Opens the fund dialog for an ISIN, on that fund's own run.</summary>
    public ICommand OpenFundCommand { get; }

    // ── Lifecycle ─────────────────────────────────────────────────────

    /// <summary>
    /// Called each time the tab is selected; the first call of the session loads it. Never
    /// throws — the caller does not await it.
    /// </summary>
    public async Task OnOpenedAsync()
    {
        // The designer constructor has no logger; it has nothing to load either.
        if (_opened || Logger is null) return;
        _opened = true;

        try
        {
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            // Caught here: nothing awaits this, so an escaping exception would be lost.
            Logger.Error(ex, "Step 9 tab first-open work failed");
            SummaryText = "Load failed — see log.";
        }
    }

    /// <summary>
    /// Run All's pass, which reports on the runner's own stream rather than through
    /// <see cref="IStepEventSource"/>; the main window hands its ticks on. Succeeded reloads
    /// the stored pass, as a signal-driven pass's does.
    /// </summary>
    public void ApplyRunAllPassEvent(StepEvent tick)
    {
        ArgumentNullException.ThrowIfNull(tick);

        ApplyPassEvent(tick);
        if (tick.Kind == StepEventKind.Succeeded)
            _ = ReloadAfterRunAllAsync();
    }

    public void Dispose() => _disposables.Dispose();

    /// <summary>Never throws — the caller does not await it.</summary>
    private async Task ReloadAfterRunAllAsync()
    {
        try
        {
            await LoadStoredPassAsync();
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 9 tab: stored pass load after Run All failed");
        }
    }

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
            var step01 = Step01;
            var step09 = Step09;
            var (universe, status, barrier, output, weights) = await Task.Run(async () => (
                await step01.ReadUniverseAsync(),
                await step01.ReadStatusAsync(),
                await step09.CheckBarrierAsync(),
                await step09.ReadOutputAsync(),
                await ReadWeightsAsync(step09)));

            var selectedIsin = SelectedRow?.Isin;
            var runs = status.ToDictionary(s => s.Isin, StringComparer.Ordinal);

            _weights = weights;
            Rows.Clear();
            foreach (var fund in universe.Funds)
            {
                var row = new Step9FundRowViewModel(fund);
                if (runs.TryGetValue(fund.Isin.Value, out var run))
                {
                    row.RunId = run.RunId;
                    row.RunWeek = run.NavDate is { } navDate ? IsoWeek.FromDate(navDate).Value : null;
                }
                Rows.Add(row);
            }

            ApplyBarrier(barrier);
            ShowPass(output?.Funds);
            IsDebugPass = false;
            DebugBannerText = string.Empty;

            // A pass running now keeps its live pill; otherwise the pill says what is stored.
            if (PassStatus != FundStepStatus.Running)
            {
                var stored = Rows.Count(r => r.HasRecord);
                PassStatus = stored > 0 ? FundStepStatus.Done : FundStepStatus.NotRun;
                PassText = stored > 0 ? $"Pass stored · {stored} of {Rows.Count} funds" : "No universe pass stored yet";
            }

            SummaryText = $"{Rows.Count} funds";
            SelectedRow = Rows.FirstOrDefault(r => r.Isin == selectedIsin);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step 9 tab refresh failed");
            SummaryText = "Refresh failed — see log.";
        }
        finally { IsBusy = false; }
    }

    /// <summary>The stored pass again, after it changed or to leave a debug pass.</summary>
    private async Task LoadStoredPassAsync()
    {
        if (!_opened || Logger is null) return;

        var step09 = Step09;
        var (output, weights) = await Task.Run(async () =>
            (await step09.ReadOutputAsync(), await ReadWeightsAsync(step09)));

        _weights = weights;
        ShowPass(output?.Funds);
        IsDebugPass = false;
        DebugBannerText = string.Empty;
    }

    private async Task RefreshBarrierAsync()
    {
        if (!_opened || Logger is null) return;

        var step09 = Step09;
        var barrier = await Task.Run(() => step09.CheckBarrierAsync());
        ApplyBarrier(barrier);
    }

    private async Task RunPassAsync()
    {
        if (Logger is null) return;

        IsBusy = true;
        IsDebugPass = true;
        DebugBannerText = "Debug pass running…";
        try
        {
            var step09 = Step09;
            var (output, weights) = await Task.Run(async () =>
                (await step09.ComputeOutputAsync(), await ReadWeightsAsync(step09)));

            _weights = weights;
            ShowPass(output.Funds);

            var entries = output.Funds.Count(f => Step8FundRowViewModel.IsEntryKind(f.Recommendation));
            var exits = output.Funds.Count(f => Step8FundRowViewModel.IsExitKind(f.Recommendation));
            DebugBannerText = $"Debug pass, not stored · week {output.IsoWeek} · {output.Funds.Count} funds"
                              + $" · {entries} entries · {exits} exits";

            var warnings = output.DataQuality.Warnings;
            WarningsText = warnings.Count == 0
                ? "Debug pass: no warnings."
                : string.Join(Environment.NewLine, warnings);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step 9 debug pass failed");
            DebugBannerText = "Debug pass failed — the stored pass still shows; see below";
            WarningsText = ex.Message;
        }
        finally { IsBusy = false; }
    }

    private async Task BackToStoredAsync()
    {
        if (Logger is null) return;

        IsBusy = true;
        try
        {
            WarningsText = string.Empty;
            await LoadStoredPassAsync();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step 9 tab: stored pass load failed");
            WarningsText = ex.Message;
        }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// The weights the panel multiplies the stored scores by. A config that can't be read
    /// costs only the breakdown table, not the tab.
    /// </summary>
    private async Task<ConvictionWeights?> ReadWeightsAsync(IStep09UniverseEnricher step09)
    {
        try
        {
            return (await step09.ReadConfigAsync()).Weights;
        }
        catch (Exception ex)
        {
            Logger?.Warn(ex, "Step 9 tab: conviction config unreadable — breakdown shown without weights");
            return null;
        }
    }

    private void ApplyPassEvent(StepEvent tick)
    {
        switch (tick.Kind)
        {
            case StepEventKind.Started:
                PassStatus = FundStepStatus.Running;
                PassText = "Pass running…";
                WarningsText = string.Empty;
                break;

            case StepEventKind.Succeeded:
                PassStatus = FundStepStatus.Done;
                PassText = $"Pass done {DateTimeOffset.Now:HH:mm:ss}"
                           + (tick.Duration is { } d ? $" · {d.TotalSeconds:N1} s" : string.Empty);
                break;

            case StepEventKind.Failed:
                PassStatus = FundStepStatus.Failed;
                PassText = $"Pass failed — {tick.Message ?? "unknown error"}";
                WarningsText = tick.Message ?? "unknown error";
                break;
        }
    }

    private void ApplyBarrier(Step09BarrierState barrier)
    {
        var holds = barrier.Holding.ToDictionary(h => h.Isin.Value, h => h.Status, StringComparer.Ordinal);
        var failed = barrier.Failed.Select(i => i.Value).ToHashSet(StringComparer.Ordinal);

        foreach (var row in Rows)
        {
            if (holds.TryGetValue(row.Isin, out var hold))
                row.SetBarrier(Step9BarrierStatus.Holding, hold);
            else if (failed.Contains(row.Isin))
                row.SetBarrier(Step9BarrierStatus.LeftOut);
            else
                row.SetBarrier(Step9BarrierStatus.Through);
        }

        var total = barrier.Universe.Count;
        var leftOut = failed.Count > 0 ? $" · {failed.Count} left out" : string.Empty;
        IsBarrierClosed = barrier.IsClosed;
        BarrierText = barrier.IsClosed
            ? $"Barrier closed · {total - failed.Count} of {total} through step 8{leftOut}"
            : $"Barrier open · {holds.Count} of {total} holding{leftOut}";

        // Holding and left-out rows move in and out of the barrier filter.
        if (BarrierFilter is not null) RowsView.Refresh();
    }

    /// <summary>Puts a pass's records — stored or debug — on the rows and redraws the chart.</summary>
    private void ShowPass(IReadOnlyList<FundRecord>? funds)
    {
        var byIsin = (funds ?? []).ToDictionary(f => f.Isin.Value, StringComparer.Ordinal);

        // Two funds of one recommendation on the same conviction were ranked by fee.
        var ties = (funds ?? [])
            .Where(f => f.UniverseRank is not null)
            .GroupBy(f => (f.Recommendation, f.ConvictionScore))
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .Select(f => f.Isin.Value)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var row in Rows)
            row.SetRecord(byIsin.GetValueOrDefault(row.Isin), _weights, ties.Contains(row.Isin));

        RowsView.Refresh();
        BuildChart();
        ShowSelectedRow();
    }

    /// <summary>A new step 1 start clears the fund's stored record; a debug pass isn't touched.</summary>
    private void OnFundRestarted(StepEvent tick)
    {
        if (IsDebugPass) return;

        var row = Rows.FirstOrDefault(r => r.Isin == tick.Isin!.Value.Value);
        if (row is null || !row.HasRecord) return;

        row.SetRecord(null, _weights, false);
        RowsView.Refresh();
        BuildChart();
        if (row == SelectedRow) ShowSelectedRow();
    }

    private void ShowSelectedRow()
    {
        var row = SelectedRow;
        if (row is null)
        {
            OutputTitle = string.Empty;
            OutputJson = string.Empty;
            SelectedPairText = string.Empty;
            HighlightSelectedLine();
            return;
        }

        OutputTitle = $"{row.Isin} · {row.Name}";
        OutputJson = row.Record is { } record ? JsonSerializer.Serialize(record, JsonOptions.Default) : string.Empty;
        SelectedPairText = PairTextFor(row);
        HighlightSelectedLine();
    }

    /// <summary>The pair and the other funds in it, found among the rows.</summary>
    private string PairTextFor(Step9FundRowViewModel row)
    {
        if (!row.HasRecord) return string.Empty;
        if (row.PairId.Length == 0) return "None: no theme has both an exit and an entry this week.";

        var others = Rows
            .Where(r => r != row && r.PairId == row.PairId)
            .Select(r => $"{r.Name} ({r.Recommendation})");
        return $"{row.PairId} · with {string.Join(", ", others)}";
    }

    private void SelectFund(string? isin)
    {
        if (isin is null) return;
        SelectedRow = Rows.FirstOrDefault(r => r.Isin == isin);
    }

    /// <summary>
    /// The fund dialog on the fund's own run — not the run bar's, which under per-fund runs
    /// usually isn't this fund's.
    /// </summary>
    private void OpenFund(string? isin)
    {
        var row = isin is null ? null : Rows.FirstOrDefault(r => r.Isin == isin);
        if (row is null || _fundDialog is null) return;

        if (row.RunId is not { } runId || row.RunWeek is not { } week)
        {
            Logger?.Info("Step 9 tab: no run for {0} yet, fund dialog not opened", row.Isin);
            return;
        }

        _fundDialog.Show(row.Isin, week, runId, System.Windows.Application.Current.MainWindow);
    }

    // ── Chart ─────────────────────────────────────────────────────────

    private void BuildChart()
    {
        _lines.Clear();
        var series = new List<ISeries>();
        var legend = new List<SignalsLegendItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in Rows.Where(r => r.Record is not null))
        {
            var points = BuildNavPoints(row.Record!);
            if (points.Count == 0) continue;

            var (color, label) = SignalColor(row.Signal);
            var line = new LineSeries<DateTimePoint>
            {
                Tag = row.Isin,
                Name = row.Name,
                Values = points,
                Fill = null,
                GeometrySize = 4,
                GeometryStroke = null,
            };
            _lines[row.Isin] = (line, color);
            series.Add(line);

            if (seen.Add(label))
                legend.Add(new SignalsLegendItem(label, new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue))));
        }

        HighlightSelectedLine();
        SignalsSeries = series;
        SignalsLegend = legend;
    }

    /// <summary>The selected fund's line drawn thick and on top; the others faded while one is selected.</summary>
    private void HighlightSelectedLine()
    {
        var selected = SelectedRow?.Isin;
        foreach (var (isin, (line, color)) in _lines)
        {
            var isSelected = isin == selected;
            var shown = selected is null || isSelected ? color : color.WithAlpha(FadedAlpha);
            line.Stroke = new SolidColorPaint(shown) { StrokeThickness = isSelected ? 4 : 2 };
            line.GeometryFill = new SolidColorPaint(shown);
            line.ZIndex = isSelected ? 1 : 0;
        }
    }

    /// <summary>NAV per bucket, rebased to the first bucket's opening NAV.</summary>
    private static List<DateTimePoint> BuildNavPoints(FundRecord fund)
    {
        var buckets = fund.NavBuckets;
        if (buckets.Count == 0) return [];

        var baseNav = (double)buckets[0].FirstNav;
        if (baseNav == 0) return [];

        return buckets
            .Select(b => new DateTimePoint(b.PeriodStart.ToDateTime(TimeOnly.MinValue), (double)b.LastNav / baseNav * 100.0))
            .ToList();
    }

    private static (SKColor Color, string Label) SignalColor(SignalLabel? signal) => signal switch
    {
        SignalLabel.Strength => (new SKColor(0x1F, 0x8A, 0x3D), "Strength"),
        SignalLabel.Weakness => (new SKColor(0xC2, 0x36, 0x2A), "Weakness"),
        SignalLabel.Forming => (new SKColor(0xE0, 0x8E, 0x1A), "Forming"),
        SignalLabel.Neutral => (new SKColor(0x7A, 0x7A, 0x7A), "Neutral"),
        _ => (new SKColor(0xC9, 0xCC, 0xD0), "Pre-analysis"),
    };

    // ── Helpers ───────────────────────────────────────────────────────

    /// <summary>Set by the runtime constructor; only called once there is a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; only called once there is a logger.</summary>
    private IStep09UniverseEnricher Step09 => _step09 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool Matches(object item)
    {
        if (item is not Step9FundRowViewModel row) return false;
        if (BarrierFilter is { } barrier && row.Barrier != barrier) return false;
        if (SearchText.Length == 0) return true;

        return row.Isin.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
               || row.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }
}
