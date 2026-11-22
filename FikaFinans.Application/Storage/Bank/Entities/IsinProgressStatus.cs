using System.Diagnostics;
using FikaFinans.Domain.Pipeline;

namespace FikaFinans.Application.Storage.Bank.Entities;

/// <summary>
/// One fund's progress row without its later step outputs — what a status view reads.
/// <c>Step02Json</c> to <c>Step10Json</c> are left out because each can hold tens of
/// thousands of characters. The view needs none of them, and reading them for every fund would
/// cost more than the rest of the row put together.
/// </summary>
/// <remarks>
/// A type of its own rather than an <see cref="IsinProgressEntity"/> with those columns null:
/// a null step column means "nothing stored", and a status read must not say that.
/// <see cref="Step01Json"/> stays because the step 1 view shows fields from it.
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
    public string? Step01Json { get; init; }
}
