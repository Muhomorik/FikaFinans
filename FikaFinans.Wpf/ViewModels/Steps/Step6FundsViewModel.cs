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
/// The Step 6 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 6, the catalyst step 6 tagged it with, how it is exposed, and why. Goes
/// through <see cref="IStep06CatalystTagger"/>, never the agent.
/// </summary>
/// <remarks>
/// The fund list is step 1's universe, read through <see cref="IStep01DataLoader"/>, so every
/// per-fund tab lists the same funds. Nothing else is read through step 1.
/// </remarks>
public sealed class Step6FundsViewModel : FundStepTabViewModel<Step6FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly IStep06CatalystTagger? _step06;

    /// <summary>Designer constructor.</summary>
    public Step6FundsViewModel()
    {
        ComputeRowCommand = new AsyncCommand<Step6FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step6FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep06CatalystTagger step06,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step06 = step06 ?? throw new ArgumentNullException(nameof(step06));

        ComputeRowCommand = new AsyncCommand<Step6FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    protected override StepId Step => StepId.CatalystTagger;

    /// <summary>
    /// Debug: tags a row's fund again from the record step 5 stored under its run id, against
    /// the newest context up to its week, and shows it — never stored. It costs money: with any
    /// catalyst that week, a fund with a category is one LLM call. Disabled until the row has a
    /// run id.
    /// </summary>
    public ICommand ComputeRowCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step06.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step06.ReadStatusAsync();

    protected override Task OnDoneAsync(Step6FundRowViewModel row, IStepDoneSignal done)
    {
        var step06 = Step06;
        return LoadStoredRecordAsync(row, done, runId => step06.ReadOutputAsync(runId));
    }

    /// <summary>
    /// Every row with a run id through the step, one call each — and one LLM call per fund. A
    /// fund that can't be tagged — step 5 stored nothing for its run, or there is no context —
    /// is logged and counted, and the rest still show.
    /// </summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        // Read on the UI thread, which owns the rows; only the tagging goes to the pool.
        var targets = Rows
            .Where(r => r.RunId is not null && r.NavDate is not null)
            .Select(r => (r.Isin, RunId: r.RunId!.Value, Week: IsoWeek.FromDate(r.NavDate!.Value)))
            .ToList();

        if (targets.Count == 0)
            return ("[]", "Debug run — no fund has a run id yet");

        var step06 = Step06;
        var logger = Logger;
        var (funds, failed) = await Task.Run(async () =>
        {
            var tagged = new List<FundRecord>();
            var failures = 0;
            foreach (var (isin, runId, week) in targets)
            {
                try
                {
                    var output = await step06.ComputeOutputAsync(runId, week);
                    tagged.AddRange(output.Funds);
                }
                catch (Exception ex)
                {
                    failures++;
                    logger?.Warn(ex, "Step 6 debug run skipped {0} — runId={1}", isin, runId.Value);
                }
            }
            return (tagged, failures);
        });

        var withCatalyst = funds.Count(f => f.Catalyst is not null);
        var title = $"Debug run, not stored — {funds.Count} funds — {withCatalyst} with a catalyst — one LLM call each";
        return (JsonSerializer.Serialize(funds, JsonOptions.Default),
            failed > 0 ? $"{title} — {failed} failed, see log" : title);
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step06DoneSignal;

    protected override Step6FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>A new step 1 start for the fund clears its step 6 output, so the row clears too.</summary>
    protected override void OnOtherStepEvent(Step6FundRowViewModel row, StepEvent tick)
    {
        if (tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started)
            row.MarkRunRestarted();
    }

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep06CatalystTagger Step06 => _step06 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool CanComputeRow(Step6FundRowViewModel? row)
        => _step06 is not null && !IsBusy && row?.RunId is not null && row.NavDate is not null;

    private async Task ComputeRowAsync(Step6FundRowViewModel? row)
    {
        if (_step06 is null || row?.RunId is not { } runId || row.NavDate is not { } navDate) return;

        IsBusy = true;
        try
        {
            var step06 = _step06;
            var output = await Task.Run(() => step06.ComputeOutputAsync(runId, IsoWeek.FromDate(navDate)));
            ShowDebugRun(
                JsonSerializer.Serialize(output.Funds, JsonOptions.Default),
                $"Debug run, not stored — {row.Isin} — {runId.Value}");
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 6 debug run failed for {0} — runId={1}", row.Isin, runId.Value);
            ShowDebugRun(string.Empty, $"Debug run failed — {row.Isin}", ex.Message);
        }
        finally { IsBusy = false; }
    }
}
