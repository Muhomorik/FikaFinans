using System.Diagnostics;
using FikaFinans.Domain.Pipeline;

namespace FikaFinans.Application.Storage.Bank.Entities;

/// <summary>
/// One fund's progress row with a single step's output — what a status view reads.
/// The other <c>StepNNJson</c> columns are left out because each can hold tens of thousands
/// of characters. A view shows one step, and reading every step's output for every fund
/// would cost more than the rest of the row put together.
/// </summary>
/// <remarks>
/// A type of its own rather than an <see cref="IsinProgressEntity"/> with those columns null:
/// a null step column means "nothing stored", and a status read must not say that.
/// </remarks>
[DebuggerDisplay("{Isin,nq} {State} at step {CurrentStep}")]
public sealed record IsinProgressStatus
{
    public required string Isin { get; init; }
    public IsinProgressState State { get; init; }
    public PipelineRunId? RunId { get; init; }
    public DateTimeOffset? NavDate { get; init; }
    public int CurrentStep { get; init; }
    public DateTimeOffset? LatestProcessedNavDate { get; init; }
    public DateTimeOffset? ProcessingStartedAt { get; init; }
    public string? LastError { get; init; }
    public int AttemptCount { get; init; }

    /// <summary>
    /// The output column of the step the status was read for — <c>Step01Json</c> for step 1,
    /// <c>Step02Json</c> for step 2. Null when that step stored nothing for the fund.
    /// </summary>
    public string? OutputJson { get; init; }
}
