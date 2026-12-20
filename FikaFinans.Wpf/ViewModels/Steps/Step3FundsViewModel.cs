using System.Reactive.Concurrency;
using System.Text.Json;
using System.Windows.Input;
using DevExpress.Mvvm;
using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Application.Pipeline.Steps;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Macro;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Infrastructure.Pipeline.Json;
using NLog;

namespace FikaFinans.Wpf.ViewModels.Steps;

/// <summary>
/// The Step 3 tab: one row per fund of the configured company, each showing where that fund
/// stands at step 3, with the macro context of its week beside the grid. Goes through
/// <see cref="IStep03MacroAnalyst"/>, never the agent or the context store.
/// </summary>
/// <remarks>
/// Step 3 is a per-fund hop doing per-week work, so the panel shows the selected fund's week
/// context rather than its record, which step 3 stores unchanged. The fund list is step 1's
/// universe, read through <see cref="IStep01DataLoader"/>, so every per-fund tab lists the
/// same funds.
/// </remarks>
public sealed class Step3FundsViewModel : FundStepTabViewModel<Step3FundRowViewModel>
{
    private readonly IStep01DataLoader? _step01;
    private readonly IStep03MacroAnalyst? _step03;

    /// <summary>Designer constructor.</summary>
    public Step3FundsViewModel()
    {
        ComputeRowCommand = new AsyncCommand<Step3FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    /// <summary>Runtime constructor (DI).</summary>
    public Step3FundsViewModel(
        ILogger logger, IScheduler uiScheduler,
        IStep01DataLoader step01, IStep03MacroAnalyst step03,
        NavSyncOptions options, IStepEventSource stepEvents, IPipelineSignalStreams pipelineSignals)
        : base(logger, uiScheduler, options, stepEvents, pipelineSignals)
    {
        _step01 = step01 ?? throw new ArgumentNullException(nameof(step01));
        _step03 = step03 ?? throw new ArgumentNullException(nameof(step03));

        ComputeRowCommand = new AsyncCommand<Step3FundRowViewModel>(ComputeRowAsync, CanComputeRow);
    }

    protected override StepId Step => StepId.MacroAnalyst;

    /// <summary>
    /// Debug: computes a context for a row's week with the LLM and shows it — never stored, so
    /// every fund keeps reading the real one. Disabled while the tab is busy, so a second click
    /// can't start a second LLM call.
    /// </summary>
    public ICommand ComputeRowCommand { get; }

    protected override Task<int> FailOrphanedRunsAsync(DateTimeOffset startedBefore)
        => Step03.FailOrphanedRunsAsync(startedBefore);

    protected override Task<Step01Universe> ReadUniverseAsync() => Step01.ReadUniverseAsync();

    protected override Task<IReadOnlyList<IsinProgressStatus>> ReadStatusAsync() => Step03.ReadStatusAsync();

    /// <summary>One context read per week the rows cover, not one per fund.</summary>
    protected override async Task OnRowsLoadedAsync()
    {
        var weeks = Rows.Select(r => r.FundWeek).Distinct().ToList();
        var contexts = await Task.Run(() => ReadContextsAsync(weeks));

        foreach (var row in Rows)
        {
            var (context, json) = contexts[row.FundWeek];
            row.SetContext(context, json);
        }
    }

    /// <summary>
    /// The week's context may be new — the first fund of a week computes it — so it is read
    /// again and given to every row of that week.
    /// </summary>
    protected override async Task OnDoneAsync(Step3FundRowViewModel row, IStepDoneSignal done)
    {
        row.NavDate = done.NavDate;
        row.RunId = done.RunId;

        var week = row.FundWeek;
        var contexts = await Task.Run(() => ReadContextsAsync([week]));
        var (context, json) = contexts[week];

        foreach (var sameWeek in Rows.Where(r => r.FundWeek == week))
            sameWeek.SetContext(context, json);

        // The base refreshes the done row's panel; another row of the week may be the one shown.
        ShowSelectedRow();
    }

    protected override string PanelJsonFor(Step3FundRowViewModel row) => row.ContextJson;

    protected override string PanelTitleFor(Step3FundRowViewModel row) => $"{row.Isin} · week {row.FundWeek}";

    /// <summary>The header week through the LLM, shown but never stored.</summary>
    protected override async Task<(string Json, string Title)> ComputeDebugRunAsync()
    {
        if (WeekLabel == FundStepRowViewModel.Unknown)
            return (string.Empty, "Debug run — no week yet; press Refresh");

        var week = IsoWeek.From(WeekLabel);
        var step03 = Step03;
        var context = await Task.Run(() => step03.ComputeContextAsync(week));

        return (Serialize(context), DebugTitle(context, week, subject: null));
    }

    protected override bool IsDoneSignal(IStepDoneSignal signal) => signal is Step03DoneSignal;

    protected override Step3FundRowViewModel CreateRow(Step01Fund fund) => new(fund);

    /// <summary>A new step 1 start for the fund clears its step 3 output, so the row clears too.</summary>
    protected override void OnOtherStepEvent(Step3FundRowViewModel row, StepEvent tick)
    {
        if (tick.Step == StepId.DataLoader && tick.Kind == StepEventKind.Started)
            row.MarkRunRestarted();
    }

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep01DataLoader Step01 => _step01 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>Set by the runtime constructor; the base calls in only after it has a logger.</summary>
    private IStep03MacroAnalyst Step03 => _step03 ?? throw new InvalidOperationException("No handler under the designer.");

    /// <summary>
    /// Reads each week's context through the step. Runs on the thread pool. A failed read is
    /// null — the handler logs it — so the rows show "no context" rather than an error.
    /// </summary>
    private async Task<Dictionary<IsoWeek, (MacroContext? Context, string Json)>> ReadContextsAsync(
        IReadOnlyList<IsoWeek> weeks)
    {
        var step03 = Step03;
        var contexts = new Dictionary<IsoWeek, (MacroContext?, string)>();

        foreach (var week in weeks)
        {
            var context = await step03.ReadContextAsync(week);
            contexts[week] = (context, context is null ? string.Empty : Serialize(context));
        }

        return contexts;
    }

    private bool CanComputeRow(Step3FundRowViewModel? row) => _step03 is not null && !IsBusy && row is not null;

    private async Task ComputeRowAsync(Step3FundRowViewModel? row)
    {
        if (_step03 is null || row is null) return;

        var week = row.FundWeek;
        IsBusy = true;
        try
        {
            var step03 = _step03;
            var context = await Task.Run(() => step03.ComputeContextAsync(week));
            ShowDebugRun(Serialize(context), DebugTitle(context, week, subject: row.Isin));
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Step 3 debug run failed for {0} — week {1}", row.Isin, week);
            ShowDebugRun(string.Empty, $"Debug run failed — {row.Isin} — {week}", ex.Message);
        }
        finally { IsBusy = false; }
    }

    /// <summary>"Debug run, not stored — LU… — 2026-W18 — Stagflation …", naming an earlier reports week.</summary>
    private static string DebugTitle(MacroContext context, IsoWeek requested, string? subject)
    {
        var week = context.IsoWeek == requested.Value
            ? context.IsoWeek
            : $"{context.IsoWeek} (no reports for {requested} yet)";

        var prefix = subject is null ? "Debug run, not stored" : $"Debug run, not stored — {subject}";
        return $"{prefix} — {week} — {Step3FundRowViewModel.Summarize(context)}";
    }

    private static string Serialize(MacroContext context) => JsonSerializer.Serialize(context, JsonOptions.Default);
}
