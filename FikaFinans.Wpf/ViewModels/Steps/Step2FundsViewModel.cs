using System.Reactive.Concurrency;
using System.Text.Json;
using System.Windows.Input;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;
using NLog;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// The Step 2 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 2 and the metrics step 2 stored for it. Goes through
/// <see cref="IStep02MetricsCalculator"/>, never the agent.
/// </summary>
/// <remarks>
/// The fund list is step 1's universe, read through <see cref="IStep01DataLoader"/>, so both
/// tabs list the same funds. Nothing else is read through step 1.
/// </remarks>
public sealed class Step2FundsViewModel : FundStepTabViewModel<Step2FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly IStep02MetricsCalculator? _step02;

    /// <summary>Designer constructor.</summary>
    public Step2FundsViewModel()
    {
        ComputeRowCommand = new AsyncCommand<Step2FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step2FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep02MetricsCalculator step02,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step02 = step02 ?? throw new ArgumentNullException(nameof(step02));

        ComputeRowCommand = new AsyncCommand<Step2FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    protected override StepId Step => StepId.MetricsCalculator;

    /// <summary>
    /// Debug: computes metrics for a row's fund from the record step 1 stored under its run id,
    /// and shows them — never stored. Not a real run: step 2 refuses to restart a run that has
    /// ended. Disabled until the row has a run id.
    /// </summary>
    public ICommand ComputeRowCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step02.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step02.ReadStatusAsync();

    protected override Task OnDoneAsync(Step2FundRowViewModel row, IStepDoneSignal done)
    {
        var step02 = Step02;
        return LoadStoredRecordAsync(row, done, runId => step02.ReadOutputAsync(runId));
    }

    /// <summary>
    /// Every row with a run id through the step, one call each. A fund that can't be computed
    /// — step 1 stored nothing for its run — is logged and counted, and the rest still show.
    /// </summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        // Read on the UI thread, which owns the rows; only the computing goes to the pool.
        var targets = Rows
            .Where(r => r.RunId is not null && r.NavDate is not null)
            .Select(r => (r.Isin, RunId: r.RunId!.Value, Week: IsoWeek.FromDate(r.NavDate!.Value)))
            .ToList();

        if (targets.Count == 0)
            return ("[]", "Debug run — no fund has a run id yet");

        var step02 = Step02;
        var logger = Logger;
        var (funds, failed) = await Task.Run(async () =>
        {
            var computed = new List<FundRecord>();
            var failures = 0;
            foreach (var (isin, runId, week) in targets)
            {
                try
                {
                    var output = await step02.ComputeOutputAsync(runId, week);
                    computed.AddRange(output.Funds);
                }
                catch (Exception ex)
                {
                    failures++;
                    logger?.Warn(ex, "Step 2 debug run skipped {0} — runId={1}", isin, runId.Value);
                }
            }
            return (computed, failures);
        });

        var title = $"Debug run, not stored — {funds.Count} funds — metrics calculated";
        return (JsonSerializer.Serialize(funds, JsonOptions.Default),
            failed > 0 ? $"{title} — {failed} failed, see log" : title);
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step02DoneSignal;

    protected override Step2FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>A new step 1 start for the fund clears its step 2 output, so the row clears too.</summary>
    protected override void OnOtherStepEvent(Step2FundRowViewModel row, StepEvent tick)
    {
        if (tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started)
            row.MarkRunRestarted();
    }

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep02MetricsCalculator Step02 => _step02 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool CanComputeRow(Step2FundRowViewModel? row)
        => _step02 is not null && !IsBusy && row?.RunId is not null && row.NavDate is not null;

    private async Task ComputeRowAsync(Step2FundRowViewModel? row)
    {
        if (_step02 is null || row?.RunId is not { } runId || row.NavDate is not { } navDate) return;

        IsBusy = true;
        try
        {
            var step02 = _step02;
            var output = await Task.Run(() => step02.ComputeOutputAsync(runId, IsoWeek.FromDate(navDate)));
            ShowDebugRun(
                JsonSerializer.Serialize(output.Funds, JsonOptions.Default),
                $"Debug run, not stored — {row.Isin} — {runId.Value}");
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 2 debug run failed for {0} — runId={1}", row.Isin, runId.Value);
            ShowDebugRun(string.Empty, $"Debug run failed — {row.Isin}", ex.Message);
        }
        finally { IsBusy = false; }
    }
}
