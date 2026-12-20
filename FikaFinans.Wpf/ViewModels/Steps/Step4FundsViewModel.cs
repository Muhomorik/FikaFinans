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
/// The Step 4 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 4, the signal step 4 scored for it, and why. Goes through
/// <see cref="IStep04SignalScorer"/>, never the agent.
/// </summary>
/// <remarks>
/// The fund list is step 1's universe, read through <see cref="IStep01DataLoader"/>, so every
/// per-fund tab lists the same funds. Nothing else is read through step 1.
/// </remarks>
public sealed class Step4FundsViewModel : FundStepTabViewModel<Step4FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly IStep04SignalScorer? _step04;

    /// <summary>Designer constructor.</summary>
    public Step4FundsViewModel()
    {
        ComputeRowCommand = new AsyncCommand<Step4FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step4FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep04SignalScorer step04,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step04 = step04 ?? throw new ArgumentNullException(nameof(step04));

        ComputeRowCommand = new AsyncCommand<Step4FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    protected override StepId Step => StepId.SignalScorer;

    /// <summary>
    /// Debug: scores a row's fund again from the record step 3 stored under its run id, with
    /// today's config, and shows it — never stored. Pure rules, no LLM, so it costs nothing;
    /// handy after editing <c>config-04-signals.json</c>. Disabled until the row has a run id.
    /// </summary>
    public ICommand ComputeRowCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step04.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step04.ReadStatusAsync();

    protected override Task OnDoneAsync(Step4FundRowViewModel row, IStepDoneSignal done)
    {
        var step04 = Step04;
        return LoadStoredRecordAsync(row, done, runId => step04.ReadOutputAsync(runId));
    }

    /// <summary>
    /// Every row with a run id through the step, one call each. A fund that can't be scored —
    /// step 3 stored nothing for its run — is logged and counted, and the rest still show.
    /// </summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        // Read on the UI thread, which owns the rows; only the scoring goes to the pool.
        var targets = Rows
            .Where(r => r.RunId is not null && r.NavDate is not null)
            .Select(r => (r.Isin, RunId: r.RunId!.Value, Week: IsoWeek.FromDate(r.NavDate!.Value)))
            .ToList();

        if (targets.Count == 0)
            return ("[]", "Debug run — no fund has a run id yet");

        var step04 = Step04;
        var logger = Logger;
        var (funds, failed) = await Task.Run(async () =>
        {
            var scored = new List<FundRecord>();
            var failures = 0;
            foreach (var (isin, runId, week) in targets)
            {
                try
                {
                    var output = await step04.ComputeOutputAsync(runId, week);
                    scored.AddRange(output.Funds);
                }
                catch (Exception ex)
                {
                    failures++;
                    logger?.Warn(ex, "Step 4 debug run skipped {0} — runId={1}", isin, runId.Value);
                }
            }
            return (scored, failures);
        });

        var title = $"Debug run, not stored — {funds.Count} funds — signals scored";
        return (JsonSerializer.Serialize(funds, JsonOptions.Default),
            failed > 0 ? $"{title} — {failed} failed, see log" : title);
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step04DoneSignal;

    protected override Step4FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>A new step 1 start for the fund clears its step 4 output, so the row clears too.</summary>
    protected override void OnOtherStepEvent(Step4FundRowViewModel row, StepEvent tick)
    {
        if (tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started)
            row.MarkRunRestarted();
    }

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep04SignalScorer Step04 => _step04 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool CanComputeRow(Step4FundRowViewModel? row)
        => _step04 is not null && !IsBusy && row?.RunId is not null && row.NavDate is not null;

    private async Task ComputeRowAsync(Step4FundRowViewModel? row)
    {
        if (_step04 is null || row?.RunId is not { } runId || row.NavDate is not { } navDate) return;

        IsBusy = true;
        try
        {
            var step04 = _step04;
            var output = await Task.Run(() => step04.ComputeOutputAsync(runId, IsoWeek.FromDate(navDate)));
            ShowDebugRun(
                JsonSerializer.Serialize(output.Funds, JsonOptions.Default),
                $"Debug run, not stored — {row.Isin} — {runId.Value}");
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 4 debug run failed for {0} — runId={1}", row.Isin, runId.Value);
            ShowDebugRun(string.Empty, $"Debug run failed — {row.Isin}", ex.Message);
        }
        finally { IsBusy = false; }
    }
}
