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
/// The Step 8 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 8, the four inputs the recommendation table reads, the recommendation, and
/// its reason. Goes through <see cref="IStep08Recommender"/>, never the agent.
/// </summary>
/// <remarks>
/// The fund list is step 1's universe, read through <see cref="IStep01DataLoader"/>, so every
/// per-fund tab lists the same funds. Nothing else is read through step 1.
/// </remarks>
public sealed class Step8FundsViewModel : FundStepTabViewModel<Step8FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly IStep08Recommender? _step08;

    /// <summary>Designer constructor.</summary>
    public Step8FundsViewModel()
    {
        ComputeRowCommand = new AsyncCommand<Step8FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step8FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep08Recommender step08,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step08 = step08 ?? throw new ArgumentNullException(nameof(step08));

        ComputeRowCommand = new AsyncCommand<Step8FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    protected override StepId Step => StepId.Recommender;

    /// <summary>
    /// Debug: recommends for a row's fund again from the record step 7 stored under its run
    /// id, and shows it — never stored. Free: the table calls no model. Disabled until the row
    /// has a run id.
    /// </summary>
    public ICommand ComputeRowCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step08.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step08.ReadStatusAsync();

    protected override Task OnDoneAsync(Step8FundRowViewModel row, IStepDoneSignal done)
    {
        var step08 = Step08;
        return LoadStoredRecordAsync(row, done, runId => step08.ReadOutputAsync(runId));
    }

    /// <summary>
    /// Every row with a run id through the step, one call each — all free. A fund that can't
    /// be recommended for — step 7 stored nothing for its run — is logged and counted, and the
    /// rest still show.
    /// </summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        // Read on the UI thread, which owns the rows; only the recommending goes to the pool.
        var targets = Rows
            .Where(r => r.RunId is not null && r.NavDate is not null)
            .Select(r => (r.Isin, RunId: r.RunId!.Value, Week: IsoWeek.FromDate(r.NavDate!.Value)))
            .ToList();

        if (targets.Count == 0)
            return ("[]", "Debug run — no fund has a run id yet");

        var step08 = Step08;
        var logger = Logger;
        var (funds, failed) = await Task.Run(async () =>
        {
            var recommended = new List<FundRecord>();
            var failures = 0;
            foreach (var (isin, runId, week) in targets)
            {
                try
                {
                    var output = await step08.ComputeOutputAsync(runId, week);
                    recommended.AddRange(output.Funds);
                }
                catch (Exception ex)
                {
                    failures++;
                    logger?.Warn(ex, "Step 8 debug run skipped {0} — runId={1}", isin, runId.Value);
                }
            }
            return (recommended, failures);
        });

        // "held" says how many of the exits would really sell; step 10 ignores the rest.
        var entries = funds.Count(f => Step8FundRowViewModel.IsEntryKind(f.Recommendation));
        var exits = funds.Count(f => Step8FundRowViewModel.IsExitKind(f.Recommendation));
        var heldExits = funds.Count(f => Step8FundRowViewModel.IsExitKind(f.Recommendation) && f.CurrentlyHeld);
        var title = $"Debug run, not stored — {funds.Count} funds — {entries} entries — {exits} exits ({heldExits} held)";
        return (JsonSerializer.Serialize(funds, JsonOptions.Default),
            failed > 0 ? $"{title} — {failed} failed, see log" : title);
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step08DoneSignal;

    protected override Step8FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>A new step 1 start for the fund clears its step 8 output, so the row clears too.</summary>
    protected override void OnOtherStepEvent(Step8FundRowViewModel row, StepEvent tick)
    {
        if (tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started)
            row.MarkRunRestarted();
    }

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep08Recommender Step08 => _step08 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool CanComputeRow(Step8FundRowViewModel? row)
        => _step08 is not null && !IsBusy && row?.RunId is not null && row.NavDate is not null;

    private async Task ComputeRowAsync(Step8FundRowViewModel? row)
    {
        if (_step08 is null || row?.RunId is not { } runId || row.NavDate is not { } navDate) return;

        IsBusy = true;
        try
        {
            var step08 = _step08;
            var output = await Task.Run(() => step08.ComputeOutputAsync(runId, IsoWeek.FromDate(navDate)));
            ShowDebugRun(
                JsonSerializer.Serialize(output.Funds, JsonOptions.Default),
                $"Debug run, not stored — {row.Isin} — {runId.Value}");
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 8 debug run failed for {0} — runId={1}", row.Isin, runId.Value);
            ShowDebugRun(string.Empty, $"Debug run failed — {row.Isin}", ex.Message);
        }
        finally { IsBusy = false; }
    }
}
