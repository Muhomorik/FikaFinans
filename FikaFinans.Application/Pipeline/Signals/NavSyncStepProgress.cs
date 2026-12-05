using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;

namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// Reads a fund's per-fund step states (steps 1–8) off its <see cref="IsinProgressEntity"/>: a step is done when
/// it, or any later step, has stored output.
/// </summary>
/// <remarks>
/// "Or any later step" because step 3 is universe-wide and never writes <c>Step03Json</c>.
/// The step after the last one with output is <see cref="NavSyncStepState.Running"/> while the row is
/// Processing, <see cref="NavSyncStepState.Failed"/> when it is Free with a <c>LastError</c>, otherwise Pending.
/// <c>LastError</c> survives across runs, so it only counts while the run is unfinished (step 8 has no output).
/// </remarks>
public static class NavSyncStepProgress
{
    /// <summary>How many per-fund steps the overview shows.</summary>
    public const int StepCount = 8;

    /// <summary>One state per step, or <c>null</c> when the fund has no row or has never run a step.</summary>
    public static IReadOnlyList<NavSyncStepState>? From(IsinProgressEntity? row)
    {
        if (row is null)
            return null;

        string?[] outputs =
        [
            row.Step01Json, row.Step02Json, row.Step03Json, row.Step04Json,
            row.Step05Json, row.Step06Json, row.Step07Json, row.Step08Json,
        ];
        var lastDone = Array.FindLastIndex(outputs, o => o is not null);
        var processing = row.State == IsinProgressState.Processing;
        var failed = !processing && row.LastError is not null;

        if (lastDone < 0 && !processing && !failed)
            return null;

        var next = lastDone + 1;
        var states = new NavSyncStepState[StepCount];
        for (var i = 0; i < StepCount; i++)
        {
            states[i] =
                i < next ? NavSyncStepState.Done
                : i > next ? NavSyncStepState.Pending
                : processing ? NavSyncStepState.Running
                : failed ? NavSyncStepState.Failed
                : NavSyncStepState.Pending;
        }

        return states;
    }
}
