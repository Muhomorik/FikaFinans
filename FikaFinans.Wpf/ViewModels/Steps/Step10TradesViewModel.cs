using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using DevExpress.Mvvm;
using FikaFinans.Application.Bank;
using FikaFinans.Application.Paths;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Configs;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Domain.Portfolio;
using FikaFinans.Infrastructure.Pipeline.Json;
using FikaFinans.Wpf.Services;
using NLog;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// The Step 10 tab: one run over the portfolio, shown as a capital strip and one row per fund
/// with its trade, why, and step 9's recommendation and conviction. Send to bank submits the
/// stored run after a confirm. Goes through <see cref="IStep10PortfolioConstructor"/>, never
/// the agent.
/// </summary>
/// <remarks>
/// The fund list comes from step 1's handler, as on every tab; step 9's stored records fill in
/// what a run doesn't carry (held, and a rejected fund's conviction).
/// </remarks>
public sealed class Step10TradesViewModel : ViewModelBase, IDisposable
{
    private const string LoadingText = "Loading…";

    private readonly CompositeDisposable _disposables = new();
    private readonly IStep01DataLoader? _step01;
    private readonly IStep09UniverseEnricher? _step09;
    private readonly IStep10PortfolioConstructor? _step10;
    private readonly ISendToBankService? _sendToBank;
    private readonly IConfigEditorDialogService? _configEditor;
    private readonly IConfirmDialogService? _confirm;
    private readonly IPathsService? _paths;

    /// <summary>The universe as step 1 lists it: name and category per ISIN.</summary>
    private IReadOnlyList<Step01Fund> _universe = [];

    /// <summary>Step 9's stored records, by ISIN.</summary>
    private IReadOnlyDictionary<string, FundRecord> _step09Records = new Dictionary<string, FundRecord>();

    private PortfolioConstructorConfig? _config;
    private bool _opened;

    /// <summary>The last stored run — what Send to bank submits. Never a debug run.</summary>
    private TradesOutput? _stored;

    /// <summary>The run on screen: the stored one, or a debug run.</summary>
    private TradesOutput? _shown;

    private Step10TradeRowViewModel? _selectedRow;
    private Step10RowKind? _kindFilter;
    private string _searchText = string.Empty;
    private string _summaryText = "Not loaded yet — press Refresh.";
    private FundStepStatus _runStatus;
    private string _runText = string.Empty;
    private bool _isDebugRun;
    private string _debugBannerText = string.Empty;
    private string _warningsText = string.Empty;
    private string _outputTitle = string.Empty;
    private string _outputJson = string.Empty;
    private bool _isBusy;

    /// <summary>Designer constructor: no logger and no subscriptions, so nothing loads.</summary>
    public Step10TradesViewModel()
    {
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = Matches;

        // Orders to send first (sells, trims, buys by amount), then Hold, Rejected, no order.
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step10TradeRowViewModel.SortGroup), ListSortDirection.Ascending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step10TradeRowViewModel.TradeOrder), ListSortDirection.Ascending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step10TradeRowViewModel.Amount), ListSortDirection.Descending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step10TradeRowViewModel.ConvictionSort), ListSortDirection.Descending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(Step10TradeRowViewModel.Name), ListSortDirection.Ascending));

        RefreshCommand = new AsyncCommand(RefreshAsync, () => !IsBusy);
        RunStepCommand = new AsyncCommand(RunDebugAsync, () => !IsBusy);
        BackToStoredCommand = new AsyncCommand(BackToStoredAsync, () => IsDebugRun && !IsBusy);
        SendToBankCommand = new AsyncCommand(SendToBankAsync, CanSendToBank);
        EditConfigCommand = new DelegateCommand(EditConfig);
        SetKindFilterCommand = new DelegateCommand<Step10RowKind?>(k => KindFilter = k);
    }

    /// <summary>Runtime constructor (DI): follows the step's events.</summary>
    public Step10TradesViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep09UniverseEnricher step09, IStep10PortfolioConstructor step10,
        ISendToBankService sendToBank, IConfigEditorDialogService configEditor, IConfirmDialogService confirm,
        IPathsService paths, IStepEventSource stepEvents)
        : this()
    {
        ArgumentNullException.ThrowIfNull(uiScheduler);
        ArgumentNullException.ThrowIfNull(stepEvents);

        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step09 = step09 ?? throw new ArgumentNullException(nameof(step09));
        _step10 = step10 ?? throw new ArgumentNullException(nameof(step10));
        _sendToBank = sendToBank ?? throw new ArgumentNullException(nameof(sendToBank));
        _configEditor = configEditor ?? throw new ArgumentNullException(nameof(configEditor));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));

        // The tab follows the step rather than running it: whoever drove the run — step 9's
        // done-signal or the daily timer locally, a Function in Azure — reports through this
        // stream, with no fund.
        var ticks = stepEvents.Events
            .Where(tick => tick.Step == StepId.PortfolioConstructor)
            .ObserveOn(uiScheduler);

        _disposables.Add(ticks.Subscribe(ApplyRunEvent));

        // The run's own Succeeded is the cue to reload — the done-signal goes to the bank side.
        // Caught per load: an error reaching Subscribe would end the stream.
        _disposables.Add(ticks
            .Where(tick => tick.Kind == StepEventKind.Succeeded)
            .Select(_ => Observable
                .FromAsync(LoadStoredRunAsync)
                .Catch((Exception ex) =>
                {
                    Logger.Error(ex, "Step 10 tab: stored run load failed");
                    return Observable.Empty<Unit>();
                }))
            .Concat()
            .Subscribe());
    }

    /// <summary>Null only under the designer constructor.</summary>
    private ILogger? Logger { get; }

    // ── Header ────────────────────────────────────────────────────────

    /// <summary>One line on the last load — what it found, or that it failed.</summary>
    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value, nameof(SummaryText));
    }

    /// <summary>Where the step stands: running, done, failed, or none stored.</summary>
    public FundStepStatus RunStatus
    {
        get => _runStatus;
        private set
        {
            SetProperty(ref _runStatus, value, nameof(RunStatus));
            RaisePropertyChanged(nameof(StatusPip));
        }
    }

    /// <summary>The run pill's text, e.g. "Run stored · week 2026-W18 · 2026-11-22 16:21".</summary>
    public string RunText
    {
        get => _runText;
        private set => SetProperty(ref _runText, value, nameof(RunText));
    }

    /// <summary>The tab header's pip, from the run.</summary>
    public string StatusPip => RunStatus switch
    {
        FundStepStatus.Running => "⟳",
        FundStepStatus.Done => "✓",
        FundStepStatus.Failed => "!",
        _ => "·",
    };

    /// <summary>The config version the run shown used, e.g. "config 1.0.0".</summary>
    public string ConfigVersionText => _shown is { } run ? $"config {run.ConfigVersion}" : string.Empty;

    /// <summary>Send to bank's label: what it will send from the stored run.</summary>
    public string SendText
    {
        get
        {
            if (_stored is null) return "Send to bank";
            var (count, total) = Orders(_stored);
            return count == 0 ? "Send to bank · nothing to send" : $"Send to bank · {OrdersText(count)} · {Step10TradeRowViewModel.Kr(total)}";
        }
    }

    public string SendToolTip => IsDebugRun
        ? "Send to bank sends the stored run. Go back to it first."
        : "Creates these orders in the bank. Hold and No action rows send nothing.";

    /// <summary>True while the tab loads, a debug run works, or a send is under way.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            SetProperty(ref _isBusy, value, nameof(IsBusy));
            RaiseCommandsChanged();
        }
    }

    // ── Capital strip ─────────────────────────────────────────────────

    public bool HasCapital => _shown is not null;

    public string PortfolioText => CapitalKr(c => c.PortfolioValueKr);
    public string CashText => CapitalKr(c => c.CashAvailableKr);
    public string SellProceedsText => CapitalKr(c => c.SellProceedsKr);
    public string DeployableText => CapitalKr(c => c.TotalDeployableKr);
    public string BuyingText => CapitalKr(c => c.TotalBuyAmountKr);
    public string CashLeftText => CapitalKr(c => c.CashRemainingKr);

    /// <summary>The bar's four parts, as star widths of its grid: invested, buying, free cash, the floor.</summary>
    public GridLength InvestedShare => Share(c => c.ActivePositionsValueKr + c.FrozenPositionsValueKr);
    public GridLength BuyingShare => Share(c => c.TotalBuyAmountKr);
    public GridLength FreeCashShare => Share(c => Math.Max(0m, c.CashRemainingKr - c.CashFloorKr));
    public GridLength FloorShare => Share(c => Math.Min(c.CashFloorKr, Math.Max(0m, c.CashRemainingKr)));

    public string InvestedLegend => $"Invested {CapitalKr(c => c.ActivePositionsValueKr + c.FrozenPositionsValueKr)}";
    public string BuyingLegend => $"Buying {BuyingText}";
    public string FreeCashLegend => $"Cash left over the floor {CapitalKr(c => Math.Max(0m, c.CashRemainingKr - c.CashFloorKr))}";
    public string FloorLegend => $"Cash floor {CapitalKr(c => c.CashFloorKr)}";

    public string CashPolicyText => _shown?.CapitalSummary.CashPolicy is { } p
        ? $"Floor {p.FloorPct * 100:0.#} % · macro override {(p.RegimeOverrideActive ? $"on ({p.RegimeUsed})" : "off")}"
        : string.Empty;

    // ── Grid ──────────────────────────────────────────────────────────

    public ObservableCollection<Step10TradeRowViewModel> Rows { get; } = new();

    /// <summary>The rows as the grid shows them — filtered by kind and search, orders first.</summary>
    public ICollectionView RowsView { get; }

    /// <summary>The kind the grid shows; null shows every fund. NoOrder includes Hold.</summary>
    public Step10RowKind? KindFilter
    {
        get => _kindFilter;
        set
        {
            SetProperty(ref _kindFilter, value, nameof(KindFilter));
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

    public string AllCountText => $"All {Rows.Count}";
    public string SendCountText => $"↗ To send {Rows.Count(r => r.Kind == Step10RowKind.Send)}";
    public string RejectedCountText => $"✕ Rejected {Rows.Count(r => r.Kind == Step10RowKind.Rejected)}";
    public string NoOrderCountText => $"No order {Rows.Count(r => r.Kind is Step10RowKind.NoOrder or Step10RowKind.Hold)}";

    public Step10TradeRowViewModel? SelectedRow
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

    /// <summary>The selected fund's part of the run: its trade, rejection and violations.</summary>
    public string OutputJson
    {
        get => _outputJson;
        private set => SetProperty(ref _outputJson, value, nameof(OutputJson));
    }

    /// <summary>True while the tab shows a debug run rather than the stored one.</summary>
    public bool IsDebugRun
    {
        get => _isDebugRun;
        private set
        {
            SetProperty(ref _isDebugRun, value, nameof(IsDebugRun));
            RaisePropertyChanged(nameof(SendToolTip));
            RaiseCommandsChanged();
        }
    }

    /// <summary>The amber banner's text while a debug run shows.</summary>
    public string DebugBannerText
    {
        get => _debugBannerText;
        private set => SetProperty(ref _debugBannerText, value, nameof(DebugBannerText));
    }

    /// <summary>
    /// The expander's text: the run's violations, a failed run's message, or a send's warnings.
    /// </summary>
    public string WarningsText
    {
        get => _warningsText;
        private set => SetProperty(ref _warningsText, value, nameof(WarningsText));
    }

    // ── Commands ──────────────────────────────────────────────────────

    /// <summary>Reloads the funds, step 9's records, the stored run and the config.</summary>
    public ICommand RefreshCommand { get; }

    /// <summary>The debug run: over today's step 9 records and holdings, shown, never stored or sent. Free.</summary>
    public ICommand RunStepCommand { get; }

    /// <summary>Leaves a debug run and shows the stored one again.</summary>
    public ICommand BackToStoredCommand { get; }

    /// <summary>Submits the stored run's orders to the bank, after a confirm.</summary>
    public ICommand SendToBankCommand { get; }

    /// <summary>Opens <c>config-10-portfolio.json</c> in the config editor.</summary>
    public ICommand EditConfigCommand { get; }

    /// <summary>Sets <see cref="KindFilter"/>; the parameter null shows every fund.</summary>
    public ICommand SetKindFilterCommand { get; }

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
            Logger.Error(ex, "Step 10 tab first-open work failed");
            SummaryText = "Load failed — see log.";
        }
    }

    /// <summary>
    /// Run All's step 10, which reports on the runner's own stream rather than through
    /// <see cref="IStepEventSource"/>; the main window hands its ticks on. Succeeded reloads
    /// the stored run, as a signal-driven run's does.
    /// </summary>
    public void ApplyRunAllEvent(StepEvent tick)
    {
        ArgumentNullException.ThrowIfNull(tick);

        ApplyRunEvent(tick);
        if (tick.Kind == StepEventKind.Succeeded)
            _ = ReloadAfterRunAllAsync();
    }

    public void Dispose() => _disposables.Dispose();

    /// <summary>Never throws — the caller does not await it.</summary>
    private async Task ReloadAfterRunAllAsync()
    {
        try
        {
            await LoadStoredRunAsync();
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 10 tab: stored run load after Run All failed");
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
            var step10 = Step10;
            var (universe, records, stored, config) = await Task.Run(async () => (
                await step01.ReadUniverseAsync(),
                await ReadStep09RecordsAsync(),
                await step10.ReadOutputAsync(),
                await ReadConfigAsync(step10)));

            _universe = universe.Funds;
            _step09Records = records;
            _config = config;
            _stored = stored;
            IsDebugRun = false;
            DebugBannerText = string.Empty;
            ShowRun(stored);

            // A run under way keeps its live pill; otherwise the pill says what is stored.
            if (RunStatus != FundStepStatus.Running)
                ShowStoredPill();

            SummaryText = $"{Rows.Count} funds";
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step 10 tab refresh failed");
            SummaryText = "Refresh failed — see log.";
        }
        finally { IsBusy = false; }
    }

    /// <summary>The stored run again, after it changed or to leave a debug run.</summary>
    private async Task LoadStoredRunAsync()
    {
        if (!_opened || Logger is null) return;

        var step10 = Step10;
        var (records, stored, config) = await Task.Run(async () => (
            await ReadStep09RecordsAsync(),
            await step10.ReadOutputAsync(),
            await ReadConfigAsync(step10)));

        _step09Records = records;
        _config = config;
        _stored = stored;
        IsDebugRun = false;
        DebugBannerText = string.Empty;
        ShowRun(stored);
    }

    private async Task RunDebugAsync()
    {
        if (Logger is null) return;

        IsBusy = true;
        IsDebugRun = true;
        DebugBannerText = "Debug run…";
        try
        {
            var step10 = Step10;
            var (records, output, config) = await Task.Run(async () => (
                await ReadStep09RecordsAsync(),
                await step10.ComputeOutputAsync(),
                await ReadConfigAsync(step10)));

            _step09Records = records;
            _config = config;
            ShowRun(output);

            var (count, _) = Orders(output);
            DebugBannerText = $"Debug run, not stored, not sendable · week {output.IsoWeek} · {Rows.Count(r => r.IsInRun)} funds · {OrdersText(count)}";
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step 10 debug run failed");
            DebugBannerText = "Debug run failed — the stored run still shows; see below";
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
            await LoadStoredRunAsync();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Step 10 tab: stored run load failed");
            WarningsText = ex.Message;
        }
        finally { IsBusy = false; }
    }

    private bool CanSendToBank()
        => !IsBusy && !IsDebugRun && _sendToBank is not null && _stored is { } run && Orders(run).Count > 0;

    /// <summary>
    /// Submits the stored run after the user says yes. Never a debug run: a stored run is what
    /// the bank side acts on.
    /// </summary>
    private async Task SendToBankAsync()
    {
        if (_stored is not { } run || _sendToBank is null || _confirm is null) return;

        var (count, total) = Orders(run);
        var ok = _confirm.Confirm(
            "Send to bank",
            $"Send {OrdersText(count)}, {Step10TradeRowViewModel.Kr(total)}, to the bank?",
            $"The step 10 run of week {run.IsoWeek} ({run.GeneratedAt}). Each order is created in the bank now. " +
            "Nothing records that this run was sent, so sending it again makes the orders again.");
        if (!ok) return;

        IsBusy = true;
        try
        {
            var sendToBank = _sendToBank;
            var result = await Task.Run(() => sendToBank.SubmitAsync(run));

            Logger?.Info("Step 10 tab: sent to bank — week {0}, {1} sent, {2} skipped",
                run.IsoWeek, result.Sent, result.Skipped);

            RunText = $"{RunText} · sent {result.Sent}, skipped {result.Skipped}";
            WarningsText = result.Warnings.Count == 0
                ? $"Sent {result.Sent}, skipped {result.Skipped}."
                : string.Join(Environment.NewLine, result.Warnings);
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 10 tab: send to bank failed");
            WarningsText = $"Send to bank failed — {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    private void EditConfig()
    {
        if (_paths is null || _configEditor is null) return;

        // The next run reads it; the panel's sizing re-reads it on Refresh.
        _configEditor.Edit(_paths.Config10PortfolioJson, System.Windows.Application.Current.MainWindow);
    }

    /// <summary>
    /// The buy target, caps and floors the panel shows. A config that can't be read costs only
    /// the gate and sizing lines, not the tab.
    /// </summary>
    private async Task<PortfolioConstructorConfig?> ReadConfigAsync(IStep10PortfolioConstructor step10)
    {
        try
        {
            return await step10.ReadConfigAsync();
        }
        catch (Exception ex)
        {
            Logger?.Warn(ex, "Step 10 tab: portfolio config unreadable — panel shown without sizing");
            return null;
        }
    }

    /// <summary>Step 9's stored records by ISIN. Unreadable costs the held flags, not the tab.</summary>
    private async Task<IReadOnlyDictionary<string, FundRecord>> ReadStep09RecordsAsync()
    {
        try
        {
            var output = await Step09.ReadOutputAsync();
            return (output?.Funds ?? []).ToDictionary(f => f.Isin.Value, StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            Logger?.Warn(ex, "Step 10 tab: step 9 records unreadable — rows shown without held flags");
            return new Dictionary<string, FundRecord>();
        }
    }

    private void ApplyRunEvent(StepEvent tick)
    {
        switch (tick.Kind)
        {
            case StepEventKind.Started:
                RunStatus = FundStepStatus.Running;
                RunText = "Run running…";
                break;

            case StepEventKind.Succeeded:
                RunStatus = FundStepStatus.Done;
                RunText = $"Run done {DateTimeOffset.Now:HH:mm:ss}"
                          + (tick.Duration is { } d ? $" · {d.TotalSeconds:N1} s" : string.Empty)
                          // "Nothing to trade" stores nothing, so the grid keeps the last run.
                          + (tick.Message is { } m ? $" · {m}" : string.Empty);
                break;

            case StepEventKind.Failed:
                RunStatus = FundStepStatus.Failed;
                RunText = $"Run failed — {tick.Message ?? "unknown error"}";
                WarningsText = tick.Message ?? "unknown error";
                break;
        }
    }

    private void ShowStoredPill()
    {
        RunStatus = _stored is null ? FundStepStatus.NotRun : FundStepStatus.Done;
        RunText = _stored is { } run
            ? $"Run stored · week {run.IsoWeek} · {GeneratedText(run.GeneratedAt)}"
            : "No step 10 run stored yet";
    }

    /// <summary>
    /// Puts a run — stored or debug — on the rows: one per fund in the universe, plus any fund
    /// the run names that the universe doesn't list.
    /// </summary>
    private void ShowRun(TradesOutput? run)
    {
        _shown = run;

        var trades = (run?.Trades ?? []).ToDictionary(t => t.Isin.Value, StringComparer.Ordinal);
        var rejections = (run?.RejectedRecommendations ?? []).ToDictionary(r => r.Isin.Value, StringComparer.Ordinal);
        var violations = (run?.ConstraintViolations ?? [])
            .Where(v => v.Isin is not null)
            .GroupBy(v => v.Isin!.Value.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ConstraintViolation>)g.ToList(), StringComparer.Ordinal);

        var sizing = run is not null && _config is not null
            ? new Step10SizingContext(
                _config,
                run.Trades.Count(t => t.TradeType is TradeType.Buy or TradeType.TopUp),
                run.CapitalSummary.TotalDeployableKr,
                run.CapitalSummary.PortfolioValueKr)
            : null;

        var selectedIsin = SelectedRow?.Isin;
        var listed = _universe.Select(f => f.Isin.Value).ToHashSet(StringComparer.Ordinal);
        var extra = trades.Keys.Concat(rejections.Keys).Concat(violations.Keys)
            .Where(i => !listed.Contains(i))
            .Distinct(StringComparer.Ordinal);

        Rows.Clear();
        foreach (var (isin, name, category) in _universe.Select(f => (f.Isin.Value, f.Name, f.Category))
                     .Concat(extra.Select(i => (i, i, string.Empty))))
        {
            var row = new Step10TradeRowViewModel(isin, name, category);
            row.SetRun(
                trades.GetValueOrDefault(isin), rejections.GetValueOrDefault(isin),
                violations.GetValueOrDefault(isin) ?? [], _step09Records.GetValueOrDefault(isin), sizing);
            Rows.Add(row);
        }

        // Portfolio-wide violations have no row; the expander lists every violation.
        WarningsText = run is null
            ? string.Empty
            : run.ConstraintViolations.Count == 0
                ? "No constraint violations in this run."
                : string.Join(Environment.NewLine, run.ConstraintViolations.Select(v =>
                    $"{v.ViolationType}{(v.Isin is { } i ? $" · {i.Value}" : string.Empty)}: {v.Message}"));

        RowsView.Refresh();
        RaisePropertiesChanged(
            nameof(ConfigVersionText), nameof(SendText), nameof(HasCapital),
            nameof(PortfolioText), nameof(CashText), nameof(SellProceedsText), nameof(DeployableText),
            nameof(BuyingText), nameof(CashLeftText),
            nameof(InvestedShare), nameof(BuyingShare), nameof(FreeCashShare), nameof(FloorShare),
            nameof(InvestedLegend), nameof(BuyingLegend), nameof(FreeCashLegend), nameof(FloorLegend),
            nameof(CashPolicyText),
            nameof(AllCountText), nameof(SendCountText), nameof(RejectedCountText), nameof(NoOrderCountText));
        RaiseCommandsChanged();

        // Keep the selection; otherwise the first order to send, so the panel opens filled.
        SelectedRow = Rows.FirstOrDefault(r => r.Isin == selectedIsin)
                      ?? RowsView.Cast<Step10TradeRowViewModel>().FirstOrDefault();
    }

    private void ShowSelectedRow()
    {
        if (SelectedRow is not { } row)
        {
            OutputTitle = string.Empty;
            OutputJson = string.Empty;
            return;
        }

        OutputTitle = $"{row.Isin} · {row.Name}";
        OutputJson = row.IsInRun
            ? JsonSerializer.Serialize(
                new { trade = row.Trade, rejected = row.Rejection, constraint_violations = row.Violations },
                JsonOptions.Default)
            : string.Empty;
    }

    private void RaiseCommandsChanged()
    {
        ((AsyncCommand)SendToBankCommand).RaiseCanExecuteChanged();
        ((AsyncCommand)BackToStoredCommand).RaiseCanExecuteChanged();
    }

    // ── Helpers ───────────────────────────────────────────────────────

    /// <summary>The orders the bank gets from a run — what <c>SendToBankService</c> doesn't skip.</summary>
    private static (int Count, decimal Total) Orders(TradesOutput run)
    {
        var orders = run.Trades.Where(t => t.TradeType is not (TradeType.Hold or TradeType.NoOp)).ToList();
        return (orders.Count, orders.Sum(t => t.AmountKr));
    }

    private static string OrdersText(int count) => count == 1 ? "1 order" : $"{count} orders";

    private static string GeneratedText(string generatedAt)
        => DateTimeOffset.TryParse(generatedAt, out var at) ? at.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : generatedAt;

    private string CapitalKr(Func<CapitalSummary, decimal> pick)
        => _shown is { } run ? Step10TradeRowViewModel.Kr(pick(run.CapitalSummary)) : string.Empty;

    private GridLength Share(Func<CapitalSummary, decimal> pick)
        => new(_shown is { } run ? (double)Math.Max(0m, pick(run.CapitalSummary)) : 0, GridUnitType.Star);

    /// <summary>Set by the runtime constructor; only called once there is a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; only called once there is a logger.</summary>
    private IStep09UniverseEnricher Step09 => _step09 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; only called once there is a logger.</summary>
    private IStep10PortfolioConstructor Step10 => _step10 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool Matches(object item)
    {
        if (item is not Step10TradeRowViewModel row) return false;
        if (KindFilter is { } kind)
        {
            var rowKind = row.Kind == Step10RowKind.Hold ? Step10RowKind.NoOrder : row.Kind;
            if (rowKind != kind) return false;
        }
        if (SearchText.Length == 0) return true;

        return row.Isin.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
               || row.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }
}
