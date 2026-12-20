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
/// The Step 7 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 7, the three inputs the thesis matrix reads, the verdict, and who decided
/// it. Goes through <see cref="IStep07ThesisValidator"/>, never the agent.
/// </summary>
/// <remarks>
/// The fund list is step 1's universe, read through <see cref="IStep01DataLoader"/>, so every
/// per-fund tab lists the same funds. Nothing else is read through step 1.
/// </remarks>
public sealed class Step7FundsViewModel : FundStepTabViewModel<Step7FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly IStep07ThesisValidator? _step07;

    /// <summary>Designer constructor.</summary>
    public Step7FundsViewModel()
    {
        ComputeRowCommand = new AsyncCommand<Step7FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step7FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep07ThesisValidator step07,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step07 = step07 ?? throw new ArgumentNullException(nameof(step07));

        ComputeRowCommand = new AsyncCommand<Step7FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    protected override StepId Step => StepId.ThesisValidator;

    /// <summary>
    /// Debug: validates a row's fund again from the record step 6 stored under its run id, and
    /// shows it — never stored. Free on most rows; a fund on a conflicting matrix row is one
    /// LLM call. Disabled until the row has a run id.
    /// </summary>
    public ICommand ComputeRowCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step07.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step07.ReadStatusAsync();

    protected override Task OnDoneAsync(Step7FundRowViewModel row, IStepDoneSignal done)
    {
        var step07 = Step07;
        return LoadStoredRecordAsync(row, done, runId => step07.ReadOutputAsync(runId));
    }

    /// <summary>
    /// Every row with a run id through the step, one call each; only funds on a conflicting
    /// matrix row ask the LLM. A fund that can't be validated — step 6 stored nothing for its
    /// run — is logged and counted, and the rest still show.
    /// </summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        // Read on the UI thread, which owns the rows; only the validating goes to the pool.
        var targets = Rows
            .Where(r => r.RunId is not null && r.NavDate is not null)
            .Select(r => (r.Isin, RunId: r.RunId!.Value, Week: IsoWeek.FromDate(r.NavDate!.Value)))
            .ToList();

        if (targets.Count == 0)
            return ("[]", "Debug run — no fund has a run id yet");

        var step07 = Step07;
        var logger = Logger;
        var (funds, failed) = await Task.Run(async () =>
        {
            var validated = new List<FundRecord>();
            var failures = 0;
            foreach (var (isin, runId, week) in targets)
            {
                try
                {
                    var output = await step07.ComputeOutputAsync(runId, week);
                    validated.AddRange(output.Funds);
                }
                catch (Exception ex)
                {
                    failures++;
                    logger?.Warn(ex, "Step 7 debug run skipped {0} — runId={1}", isin, runId.Value);
                }
            }
            return (validated, failures);
        });

        var invalid = funds.Count(f => f.ThesisValidity == ThesisValidity.Invalid);
        var refined = funds.Count(f => f.ThesisMethod == ThesisMethod.LlmRefinement);
        var title = $"Debug run, not stored — {funds.Count} funds — {invalid} Invalid — {refined} refined by the LLM";
        return (JsonSerializer.Serialize(funds, JsonOptions.Default),
            failed > 0 ? $"{title} — {failed} failed, see log" : title);
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step07DoneSignal;

    protected override Step7FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>A new step 1 start for the fund clears its step 7 output, so the row clears too.</summary>
    protected override void OnOtherStepEvent(Step7FundRowViewModel row, StepEvent tick)
    {
        if (tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started)
            row.MarkRunRestarted();
    }

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep07ThesisValidator Step07 => _step07 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool CanComputeRow(Step7FundRowViewModel? row)
        => _step07 is not null && !IsBusy && row?.RunId is not null && row.NavDate is not null;

    private async Task ComputeRowAsync(Step7FundRowViewModel? row)
    {
        if (_step07 is null || row?.RunId is not { } runId || row.NavDate is not { } navDate) return;

        IsBusy = true;
        try
        {
            var step07 = _step07;
            var output = await Task.Run(() => step07.ComputeOutputAsync(runId, IsoWeek.FromDate(navDate)));
            ShowDebugRun(
                JsonSerializer.Serialize(output.Funds, JsonOptions.Default),
                $"Debug run, not stored — {row.Isin} — {runId.Value}");
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 7 debug run failed for {0} — runId={1}", row.Isin, runId.Value);
            ShowDebugRun(string.Empty, $"Debug run failed — {row.Isin}", ex.Message);
        }
        finally { IsBusy = false; }
    }
}
