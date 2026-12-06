using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using Autofac;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.YieldRaccoon;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline;
using FikaFinans.Wpf.Interop;
using FikaFinans.Wpf.ViewModels.Steps;
using FikaFinans.Wpf.Views;
using NLog;

namespace FikaFinans.Wpf.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase, IDisposable
{
    private readonly ILogger? _logger;
    private readonly IScheduler? _uiScheduler;
    private readonly ILifetimeScope? _scope;
    private readonly CompositeDisposable _disposables = new();
    private IPipelineRunner? _runner;
    private LocalPipelineHost? _host;

    /// <summary>
    /// Tab index of the NAV Sync tab — placed last (after Step 10) so the
    /// step-number → tab-index mapping in <see cref="OnStepEvent"/> stays
    /// 1:1. Bank=0, Steps 1–10 = 1–10, NAV Sync = 11.
    /// </summary>
    private const int NavSyncTabIndex = 11;

    private string _title = string.Empty;
    private IsoWeek _selectedWeek = IsoWeek.Empty;
    private Company? _selectedFamily;
    private PipelineRunId? _runId;
    private string _runStatusText = "Idle";
    private string _statusBarText = "Ready";
    private string _yieldRaccoonStatusText = string.Empty;
    private string _yieldRaccoonStatusToolTip = string.Empty;
    private bool _isRunning;
    private int _selectedTabIndex;
    private CancellationTokenSource _runCts = new();

    /// <summary>
    /// How Run All's steps ended — tracked here because every tab shows funds, not the
    /// universe-wide run. Keyed by step number.
    /// </summary>
    private readonly Dictionary<int, StepStatus> _runAllFundStepStatus = new();

    /// <summary>
    /// The steps whose tabs show one row per fund, in step order — all ten. Steps 9 and 10 run
    /// once over every fund, but their tabs show that run per fund too.
    /// </summary>
    private static readonly StepId[] FundTabSteps = [StepId.DataLoader, StepId.MetricsCalculator, StepId.MacroAnalyst, StepId.SignalScorer, StepId.MacroAligner, StepId.CatalystTagger, StepId.ThesisValidator, StepId.Recommender, StepId.UniverseEnricher, StepId.PortfolioConstructor];

    /// <summary>Tab index of the Step 1 tab — its step number, like every step tab.</summary>
    private const int Step1TabIndex = 1;

    /// <summary>Tab index of the Step 2 tab — its step number, like every step tab.</summary>
    private const int Step2TabIndex = 2;

    /// <summary>Tab index of the Step 3 tab — its step number, like every step tab.</summary>
    private const int Step3TabIndex = 3;

    /// <summary>Tab index of the Step 4 tab — its step number, like every step tab.</summary>
    private const int Step4TabIndex = 4;

    /// <summary>Tab index of the Step 5 tab — its step number, like every step tab.</summary>
    private const int Step5TabIndex = 5;

    /// <summary>Tab index of the Step 6 tab — its step number, like every step tab.</summary>
    private const int Step6TabIndex = 6;

    /// <summary>Tab index of the Step 7 tab — its step number, like every step tab.</summary>
    private const int Step7TabIndex = 7;

    /// <summary>Tab index of the Step 8 tab — its step number, like every step tab.</summary>
    private const int Step8TabIndex = 8;

    /// <summary>Tab index of the Step 9 tab — its step number, like every step tab.</summary>
    private const int Step9TabIndex = 9;

    /// <summary>Tab index of the Step 10 tab — its step number, like every step tab.</summary>
    private const int Step10TabIndex = 10;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value, nameof(Title));
    }

    public string SelectedWeek
    {
        get => _selectedWeek.Value;
        set => SetProperty(ref _selectedWeek, new IsoWeek(value ?? string.Empty), nameof(SelectedWeek));
    }

    public string SelectedFamily
    {
        get => _selectedFamily?.Value ?? string.Empty;
        set
        {
            var company = string.IsNullOrWhiteSpace(value) ? (Company?)null : Company.From(value);
            SetProperty(ref _selectedFamily, company, nameof(SelectedFamily));
        }
    }

    /// <summary>The last Run All's id, for the run bar — "—" before the first.</summary>
    public string RunId => _runId?.Value ?? "—";

    private void SetRunId(PipelineRunId runId)
        => SetProperty(ref _runId, runId, nameof(RunId));

    public string RunStatusText
    {
        get => _runStatusText;
        set => SetProperty(ref _runStatusText, value, nameof(RunStatusText));
    }

    public string StatusBarText
    {
        get => _statusBarText;
        set => SetProperty(ref _statusBarText, value, nameof(StatusBarText));
    }

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            SetProperty(ref _isRunning, value, nameof(IsRunning));
            // Mirror into the NAV Sync tab so its run button disables mid-run.
            if (NavSyncTab is not null) NavSyncTab.IsRunning = value;
        }
    }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            SetProperty(ref _selectedTabIndex, value, nameof(SelectedTabIndex));
            // Load-on-first-open: populate the NAV Sync grid the first time it's
            // shown; thereafter the user reloads with the Refresh button.
            if (value == NavSyncTabIndex
                && NavSyncTab is { HasLoaded: false } tab
                && tab.RefreshCommand.CanExecute(null))
            {
                tab.RefreshCommand.Execute(null);
            }

            // Step tabs sit at the index of their step number. Each runs its first-open work
            // once per session — the signal-driven steps recover their orphaned runs there, and
            // the per-fund tabs also load their grids. Not awaited: OnOpenedAsync catches everything.
            if (value == Step1TabIndex && Step1Tab is not null)
                _ = Step1Tab.OnOpenedAsync();
            else if (value == Step2TabIndex && Step2Tab is not null)
                _ = Step2Tab.OnOpenedAsync();
            else if (value == Step3TabIndex && Step3Tab is not null)
                _ = Step3Tab.OnOpenedAsync();
            else if (value == Step4TabIndex && Step4Tab is not null)
                _ = Step4Tab.OnOpenedAsync();
            else if (value == Step5TabIndex && Step5Tab is not null)
                _ = Step5Tab.OnOpenedAsync();
            else if (value == Step6TabIndex && Step6Tab is not null)
                _ = Step6Tab.OnOpenedAsync();
            else if (value == Step7TabIndex && Step7Tab is not null)
                _ = Step7Tab.OnOpenedAsync();
            else if (value == Step8TabIndex && Step8Tab is not null)
                _ = Step8Tab.OnOpenedAsync();
            else if (value == Step9TabIndex && Step9Tab is not null)
                _ = Step9Tab.OnOpenedAsync();
            else if (value == Step10TabIndex && Step10Tab is not null)
                _ = Step10Tab.OnOpenedAsync();
        }
    }

    public ObservableCollection<string> AvailableWeeks { get; } = new();
    public ObservableCollection<string> AvailableFamilies { get; } = new();

    // ── Tab ViewModels ────────────────────────────────────────────────
    public BankViewModel? BankTab { get; private set; }
    public Step1FundsViewModel? Step1Tab { get; private set; }
    public Step2FundsViewModel? Step2Tab { get; private set; }
    public Step3FundsViewModel? Step3Tab { get; private set; }
    public Step4FundsViewModel? Step4Tab { get; private set; }
    public Step5FundsViewModel? Step5Tab { get; private set; }
    public Step6FundsViewModel? Step6Tab { get; private set; }
    public Step7FundsViewModel? Step7Tab { get; private set; }
    public Step8FundsViewModel? Step8Tab { get; private set; }
    public Step9FundsViewModel? Step9Tab { get; private set; }
    public Step10TradesViewModel? Step10Tab { get; private set; }
    public NavSyncViewModel? NavSyncTab { get; private set; }

    public ICommand LoadedCommand { get; }
    public ICommand WindowClosingCommand { get; }
    public ICommand RunAllCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand OpenSettingsCommand { get; }

    /// <summary>Runtime constructor (DI).</summary>
    public MainWindowViewModel(ILogger logger, IScheduler uiScheduler, ILifetimeScope scope, IYieldRaccoonSignIn signIn) : this()
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _uiScheduler = uiScheduler ?? throw new ArgumentNullException(nameof(uiScheduler));
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        ArgumentNullException.ThrowIfNull(signIn);

        _disposables.Add(signIn.State.ObserveOn(uiScheduler).Subscribe(state =>
        {
            YieldRaccoonStatusText = YieldRaccoonSignInDisplay.ForStatusBar(state);
            YieldRaccoonStatusToolTip = YieldRaccoonSignInDisplay.ForSettings(state);
        }));
    }

    /// <summary>The YieldRaccoon backend sign-in, short, for the status bar.</summary>
    public string YieldRaccoonStatusText
    {
        get => _yieldRaccoonStatusText;
        private set => SetProperty(ref _yieldRaccoonStatusText, value, nameof(YieldRaccoonStatusText));
    }

    /// <summary>The same in full (e.g. why sign-in failed), for the status bar's tooltip.</summary>
    public string YieldRaccoonStatusToolTip
    {
        get => _yieldRaccoonStatusToolTip;
        private set => SetProperty(ref _yieldRaccoonStatusToolTip, value, nameof(YieldRaccoonStatusToolTip));
    }

    /// <summary>Designer constructor — required for d:DataContext IsDesignTimeCreatable=True.</summary>
    public MainWindowViewModel()
    {
        LoadedCommand = new DelegateCommand(OnLoaded);
        WindowClosingCommand = new DelegateCommand(Dispose);
        RunAllCommand = new AsyncCommand(OnRunAllAsync, () => !IsRunning);
        StopCommand = new DelegateCommand(OnStop, () => IsRunning);
        OpenSettingsCommand = new DelegateCommand(OnOpenSettings);
    }

    protected override void OnInitializeInDesignMode()
    {
        base.OnInitializeInDesignMode();
        Title = "FikaFinans (Design)";
        AvailableWeeks.Add("2026-W18");
        AvailableFamilies.Add("schroder");
        SelectedWeek = "2026-W18";
        SelectedFamily = "schroder";
        SetRunId(new PipelineRunId("20260504-0000"));
        RunStatusText = "Idle";
        StatusBarText = "Ready · DB InMemory";
        YieldRaccoonStatusText = "YieldRaccoon: signed in as user@example.com";
    }

    protected override void OnInitializeInRuntime()
    {
        base.OnInitializeInRuntime();
        Title = "FikaFinans";

        AvailableWeeks.Add("2026-W18");
        AvailableWeeks.Add("2026-W17");
        AvailableWeeks.Add("2026-W16");
        SelectedWeek = AvailableWeeks[0];

        AvailableFamilies.Add("schroder");
        SelectedFamily = AvailableFamilies[0];

        StatusBarText = "Ready · DB InMemory";
    }

    private void OnLoaded()
    {
        _logger?.Info("MainWindowViewModel loaded");

        if (_scope is null) return;

        BankTab = _scope.Resolve<BankViewModel>();
        Step1Tab = _scope.Resolve<Step1FundsViewModel>();
        Step2Tab = _scope.Resolve<Step2FundsViewModel>();
        Step3Tab = _scope.Resolve<Step3FundsViewModel>();
        Step4Tab = _scope.Resolve<Step4FundsViewModel>();
        Step5Tab = _scope.Resolve<Step5FundsViewModel>();
        Step6Tab = _scope.Resolve<Step6FundsViewModel>();
        Step7Tab = _scope.Resolve<Step7FundsViewModel>();
        Step8Tab = _scope.Resolve<Step8FundsViewModel>();
        Step9Tab = _scope.Resolve<Step9FundsViewModel>();
        Step10Tab = _scope.Resolve<Step10TradesViewModel>();
        NavSyncTab = _scope.Resolve<NavSyncViewModel>();
        NavSyncTab.IsRunning = IsRunning;

        RaisePropertyChanged(nameof(BankTab));
        RaisePropertyChanged(nameof(Step1Tab));
        RaisePropertyChanged(nameof(Step2Tab));
        RaisePropertyChanged(nameof(Step3Tab));
        RaisePropertyChanged(nameof(Step4Tab));
        RaisePropertyChanged(nameof(Step5Tab));
        RaisePropertyChanged(nameof(Step6Tab));
        RaisePropertyChanged(nameof(Step7Tab));
        RaisePropertyChanged(nameof(Step8Tab));
        RaisePropertyChanged(nameof(Step9Tab));
        RaisePropertyChanged(nameof(Step10Tab));
        RaisePropertyChanged(nameof(NavSyncTab));

        // Run All's own event stream, for the run bar and the steps 9 and 10 tabs. The UI
        // scheduler makes property changes raise on the dispatcher thread.
        _runner = _scope.Resolve<IPipelineRunner>();
        var sub = _runner.Events.ObserveOn(_uiScheduler!).Subscribe(OnStepEvent);
        _disposables.Add(sub);

        // The signal-driven pipeline: the local stand-in for the Functions app's triggers. The
        // window owns only its lifetime — what triggers which step lives in the host.
        _host = _scope.Resolve<LocalPipelineHost>();
        _host.Start();
    }

    /// <summary>
    /// Manual "Run all" — the whole universe (no NAV-change scoping).
    /// </summary>
    private Task OnRunAllAsync() => RunPipelineAsync();

    /// <summary>
    /// Runs the streaming pipeline over the whole universe — the Run All path. Signal-driven
    /// runs go through the local pipeline host instead.
    /// </summary>
    private async Task RunPipelineAsync()
    {
        if (_runner is null)
        {
            _logger?.Warn("Run invoked before pipeline runner was resolved");
            return;
        }

        // Cancel any previously running chain and issue a fresh token.
        _runCts.Cancel();
        _runCts = new CancellationTokenSource();
        var ct = _runCts.Token;

        var runId = PipelineRunId.From(DateTime.Now.ToString("yyyyMMdd-HHmm"));
        IsRunning = true;
        SetRunId(runId);
        RunStatusText = "Running…";
        StatusBarText = $"Run {runId} started (all funds)";
        _logger?.Info("Run started: {RunId} (all funds)", runId.Value);

        _runAllFundStepStatus.Clear();

        bool allOk;
        try
        {
            allOk = await _runner.RunAllStreamingAsync(
                SelectedFamily, SelectedWeek, runId, ct: ct);
        }
        catch (OperationCanceledException)
        {
            allOk = false;
        }

        IsRunning = false;

        var completedSteps = _runAllFundStepStatus.Values.Count(s => s == StepStatus.Ok);
        // In step order, so the first failure in the chain is the one reported.
        var errorStepNumber = FundTabSteps
            .Where(s => _runAllFundStepStatus.GetValueOrDefault(s.Value) == StepStatus.Error)
            .Select(s => (int?)s.Value)
            .FirstOrDefault();

        if (ct.IsCancellationRequested)
        {
            RunStatusText = "Stopped";
            StatusBarText = $"Run {RunId} stopped by user";
        }
        else if (errorStepNumber is { } failedAt)
        {
            RunStatusText = $"Error at step {failedAt}";
            StatusBarText = $"Run {RunId} failed at step {failedAt}";
        }
        else if (allOk)
        {
            RunStatusText = $"Done — {completedSteps}/10 steps ok";
            StatusBarText = $"Run {RunId} completed";
        }

        _logger?.Info("Run all finished: RunId={RunId} Steps={Steps}", RunId, completedSteps);
    }

    /// <summary>
    /// Follows a <see cref="StepEvent"/> from <see cref="IPipelineRunner"/> on the run bar, and
    /// hands steps 9 and 10's ticks to their tabs. Runs on the UI scheduler per the
    /// <c>ObserveOn</c> in <see cref="OnLoaded"/>, so direct property writes here are safe.
    /// </summary>
    private void OnStepEvent(StepEvent evt)
    {
        // Per-fund ticks reach the tabs through IStepEventSource; the run bar follows the run.
        if (!FundTabSteps.Contains(evt.Step) || evt.Isin is not null) return;

        ApplyRunAllFundStepEvent(evt);

        // Run All's steps 9 and 10 report only here, not through IStepEventSource, so their
        // tabs are handed the ticks to show the run and reload it.
        if (evt.Step == StepId.UniverseEnricher)
            Step9Tab?.ApplyRunAllPassEvent(evt);
        else if (evt.Step == StepId.PortfolioConstructor)
            Step10Tab?.ApplyRunAllEvent(evt);
    }

    /// <summary>
    /// Follows Run All's universe-wide steps 1–10 on the run bar — the work a step tab's status
    /// does for the other steps.
    /// </summary>
    private void ApplyRunAllFundStepEvent(StepEvent evt)
    {
        var step = evt.Step.Value;

        switch (evt.Kind)
        {
            case StepEventKind.Started:
                _runAllFundStepStatus[step] = StepStatus.Running;
                SelectedTabIndex = step;
                RunStatusText = $"Step {step}/10…";
                break;

            case StepEventKind.Succeeded:
                _runAllFundStepStatus[step] = StepStatus.Ok;
                break;

            case StepEventKind.Failed:
                _runAllFundStepStatus[step] = StepStatus.Error;
                _logger?.Error("Run All step {0} failed: {1}", step, evt.Message ?? "unknown error");
                break;
        }
    }

    private void OnStop()
    {
        _runCts.Cancel();
        _host?.CancelInFlight();
        IsRunning = false;
        RunStatusText = "Stopped";
        StatusBarText = $"Run {RunId} stopped by user";
        _logger?.Info("Run stopped by user");
    }

    private void OnOpenSettings()
    {
        if (_scope is null) return;
        try
        {
            var dialog = _scope.Resolve<SettingsWindow>();
            dialog.Owner = System.Windows.Application.Current.MainWindow;
            dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            _logger?.Error(ex, "Failed to open settings dialog");
        }
    }

    public void Dispose()
    {
        _disposables.Dispose();
        _host?.Dispose();

        // Dispose tab VMs that are IDisposable
        BankTab?.Dispose();
        Step1Tab?.Dispose();
        Step2Tab?.Dispose();
        Step3Tab?.Dispose();
        Step4Tab?.Dispose();
        Step5Tab?.Dispose();
        Step6Tab?.Dispose();
        Step7Tab?.Dispose();
        Step8Tab?.Dispose();
        Step9Tab?.Dispose();
        Step10Tab?.Dispose();
    }
}
