using System.Reactive.Concurrency;
using System.Text.Json;
using System.Windows.Input;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;
using NLog;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// The Step 1 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 1. Goes through <see cref="IStep01DataLoader"/>, never the agent.
/// </summary>
public sealed class Step1FundsViewModel : FundStepTabViewModel<Step1FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly INavSignalPublisher? _publisher;

    /// <summary>Designer constructor.</summary>
    public Step1FundsViewModel()
    {
        SendSignalCommand = new AsyncCommand<Step1FundRowViewModel>(SendSignalAsync);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step1FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, INavSignalPublisher publisher,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));

        SendSignalCommand = new AsyncCommand<Step1FundRowViewModel>(SendSignalAsync);
    }

    protected override StepId Step => StepId.DataLoader;

    /// <summary>
    /// Debug: publishes one NAV signal for a row's fund at its latest NAV date, bypassing the
    /// detector's dedup — the same as NAV Sync's row button. Always enabled.
    /// </summary>
    public ICommand SendSignalCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step01.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step01.ReadStatusAsync();

    protected override Task OnDoneAsync(Step1FundRowViewModel row, IStepDoneSignal done)
    {
        var step01 = Step01;
        return LoadStoredRecordAsync(row, done, runId => step01.ReadOutputAsync(runId));
    }

    /// <summary>Every fund in the universe through the step, in one agent call.</summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        var step01 = Step01;
        var output = await Task.Run(() => step01.ComputeOutputAsync());
        return (JsonSerializer.Serialize(output.Funds, JsonOptions.Default),
            $"Debug run, not stored — {output.Funds.Count} funds — week {output.IsoWeek}");
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step01DoneSignal;

    protected override Step1FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    private async Task SendSignalAsync(Step1FundRowViewModel? row)
    {
        if (_publisher is null || row is null) return;

        try
        {
            var signal = new NavChangeSignal(new Isin(row.Isin), row.LatestNavDate, row.Company);
            await _publisher.PublishAsync(new[] { signal });
            Logger?.Info("Step 1 debug: published 1 signal for {0} @ {1:yyyy-MM-dd}", row.Isin, row.LatestNavDate);
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 1 debug send-signal failed for {0}", row.Isin);
        }
    }
}
