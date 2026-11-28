using System.Reactive.Concurrency;
using System.Text.Json;
using System.Windows.Input;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Macro;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;
using NLog;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// The Step 5 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 5, the macro alignment step 5 found for it, and whether it was promoted to
/// Forming. Goes through <see cref="IStep05MacroAligner"/>, never the agent.
/// </summary>
/// <remarks>
/// The fund list is step 1's universe, read through <see cref="IStep01DataLoader"/>, so every
/// per-fund tab lists the same funds. Nothing else is read through step 1.
/// </remarks>
public sealed class Step5FundsViewModel : FundStepTabViewModel<Step5FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly IStep05MacroAligner? _step05;

    /// <summary>Designer constructor.</summary>
    public Step5FundsViewModel()
    {
        ComputeRowCommand = new AsyncCommand<Step5FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step5FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep05MacroAligner step05,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step05 = step05 ?? throw new ArgumentNullException(nameof(step05));

        ComputeRowCommand = new AsyncCommand<Step5FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    protected override StepId Step => StepId.MacroAligner;

    /// <summary>
    /// Debug: aligns a row's fund again from the record step 4 stored under its run id, against
    /// the newest context up to its week, and shows it — never stored. Unlike steps 2–4's it can
    /// cost money: a fund with no direct theme match calls the LLM. Disabled until the row has a
    /// run id.
    /// </summary>
    public ICommand ComputeRowCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step05.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step05.ReadStatusAsync();

    protected override Task OnDoneAsync(Step5FundRowViewModel row, IStepDoneSignal done)
    {
        var step05 = Step05;
        return LoadStoredRecordAsync(row, done, runId => step05.ReadOutputAsync(runId));
    }

    /// <summary>
    /// Every row with a run id through the step, one call each. A fund that can't be aligned —
    /// step 4 stored nothing for its run, or there is no context — is logged and counted, and
    /// the rest still show. The title counts the funds with no direct match: each of those may
    /// have cost an LLM call.
    /// </summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        // Read on the UI thread, which owns the rows; only the aligning goes to the pool.
        var targets = Rows
            .Where(r => r.RunId is not null && r.NavDate is not null)
            .Select(r => (r.Isin, RunId: r.RunId!.Value, Week: IsoWeek.FromDate(r.NavDate!.Value)))
            .ToList();

        if (targets.Count == 0)
            return ("[]", "Debug run — no fund has a run id yet");

        var step05 = Step05;
        var logger = Logger;
        var (funds, failed) = await Task.Run(async () =>
        {
            var aligned = new List<FundRecord>();
            var failures = 0;
            foreach (var (isin, runId, week) in targets)
            {
                try
                {
                    var output = await step05.ComputeOutputAsync(runId, week);
                    aligned.AddRange(output.Funds);
                }
                catch (Exception ex)
                {
                    failures++;
                    logger?.Warn(ex, "Step 5 debug run skipped {0} — runId={1}", isin, runId.Value);
                }
            }
            return (aligned, failures);
        });

        var title = $"Debug run, not stored — {funds.Count} funds — {CountLlmAsked(funds)} asked the LLM";
        return (JsonSerializer.Serialize(funds, JsonOptions.Default),
            failed > 0 ? $"{title} — {failed} failed, see log" : title);
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step05DoneSignal;

    protected override Step5FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>A new step 1 start for the fund clears its step 5 output, so the row clears too.</summary>
    protected override void OnOtherStepEvent(Step5FundRowViewModel row, StepEvent tick)
    {
        if (tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started)
            row.MarkRunRestarted();
    }

    /// <summary>
    /// Funds with no direct category match — the ones the agent asks the LLM about. An upper
    /// bound: a week with no themes, or a fund with no category, is None without a call.
    /// </summary>
    private static int CountLlmAsked(IEnumerable<FundRecord> funds)
        => funds.Count(f => f.MatchedTheme?.MatchMethod != MatchMethod.DirectCategory);

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep05MacroAligner Step05 => _step05 ?? throw new InvalidOperationException("No handler under the designer.");

    private bool CanComputeRow(Step5FundRowViewModel? row)
        => _step05 is not null && !IsBusy && row?.RunId is not null && row.NavDate is not null;

    private async Task ComputeRowAsync(Step5FundRowViewModel? row)
    {
        if (_step05 is null || row?.RunId is not { } runId || row.NavDate is not { } navDate) return;

        IsBusy = true;
        try
        {
            var step05 = _step05;
            var output = await Task.Run(() => step05.ComputeOutputAsync(runId, IsoWeek.FromDate(navDate)));
            ShowDebugRun(
                JsonSerializer.Serialize(output.Funds, JsonOptions.Default),
                $"Debug run, not stored — {row.Isin} — {runId.Value}");
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 5 debug run failed for {0} — runId={1}", row.Isin, runId.Value);
            ShowDebugRun(string.Empty, $"Debug run failed — {row.Isin}", ex.Message);
        }
        finally { IsBusy = false; }
    }
}
