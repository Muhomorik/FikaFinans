using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Domain.Portfolio;

namespace FikaFinans.Application.Pipeline.Progress;

/// <summary>
/// Seam over the per-ISIN progress row: the in-flight lock a step takes before it reads
/// anything, and the store it writes its output to when it is done.
/// </summary>
/// <remarks>
/// Split out for the same reason as the fetch seams: a step knows it needs the fund to
/// itself and has a result to record, not that both live in one Tables row keyed by ISIN.
/// </remarks>
public interface IIsinProgressStore
{
    /// <summary>
    /// Moves this ISIN's row to in-flight and stamps the trading date the run is working
    /// on, clearing the previous run's step outputs. The durable dedup anchor survives.
    /// </summary>
    /// <param name="isin">The fund to claim.</param>
    /// <param name="navDate">Trading date of the signal that raised the run.</param>
    /// <param name="company">The fund's company; names the partition the row lives in.</param>
    /// <returns>
    /// The row as it now stands, held by this run — or <c>null</c> when another run already
    /// holds it, which means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep01Async(
        Isin isin, DateTimeOffset navDate, Company company, CancellationToken ct = default);

    /// <summary>
    /// Stores this fund's record from <paramref name="output"/> in the column
    /// <paramref name="step"/> owns, and names the run that produced it.
    /// </summary>
    /// <param name="isin">The fund whose row is written; also selects its record.</param>
    /// <param name="step">Decides which column receives the record.</param>
    /// <param name="runId">Stamped on the row — readers match outputs to a run by it.</param>
    /// <param name="output">The step's result. Records for other funds are ignored.</param>
    /// <returns>The row as it now stands, output written.</returns>
    Task<IsinProgressEntity> SaveStepOutputAsync(
        Isin isin, StepId step, PipelineRunId runId, DataLoaderOutput output, CancellationToken ct = default);

    /// <summary>
    /// Reads back every fund record one run wrote for <paramref name="step"/> — the same
    /// column <see cref="SaveStepOutputAsync"/> fills, across every ISIN in the run.
    /// </summary>
    /// <param name="step">Decides which column is read.</param>
    /// <param name="runId">Only rows naming this run are included.</param>
    /// <returns><c>null</c> when no row carries output for that run and step.</returns>
    Task<StepOutput?> ReadStepOutputAsync(
        StepId step, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 1. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep01Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 1: rows still holding a lock at step 1 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep01Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Lists every fund's progress, whatever its state or step — for a status view that shows
    /// each fund. Carries only <paramref name="step"/>'s output and leaves the other steps'
    /// out, so it stays light however many funds there are. A read only: nothing is claimed,
    /// freed or rewritten.
    /// </summary>
    /// <param name="step">The step whose output fills <see cref="IsinProgressStatus.OutputJson"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One status per row; empty when no fund has been processed yet.</returns>
    Task<IReadOnlyList<IsinProgressStatus>> ListStatusAsync(StepId step, CancellationToken ct = default);

    /// <summary>
    /// Records that this ISIN's run has reached step 2. A check and a mark, never a clear:
    /// step 1's output is step 2's input, so unlike <see cref="StartStep01Async"/> every
    /// column survives.
    /// </summary>
    /// <param name="isin">The fund whose row is marked.</param>
    /// <param name="runId">The run the step-1 signal named; the row must still carry it.</param>
    /// <returns>
    /// The row as it now stands — or <c>null</c> when it is not this run's to continue: no
    /// row, the run already ended, or a newer run has started since. Means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep02Async(Isin isin, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 2. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep02Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 2: rows still holding a lock at step 2 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep02Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Records that this ISIN's run has reached step 3. A check and a mark, never a clear:
    /// step 2's output is step 3's input, so every column survives.
    /// </summary>
    /// <param name="isin">The fund whose row is marked.</param>
    /// <param name="runId">The run the step-2 signal named; the row must still carry it.</param>
    /// <returns>
    /// The row as it now stands — or <c>null</c> when it is not this run's to continue: no
    /// row, the run already ended, or a newer run has started since. Means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep03Async(Isin isin, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 3. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep03Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 3: rows still holding a lock at step 3 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep03Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Records that this ISIN's run has reached step 4. A check and a mark, never a clear:
    /// step 3's output is step 4's input, so every column survives.
    /// </summary>
    /// <param name="isin">The fund whose row is marked.</param>
    /// <param name="runId">The run the step-3 signal named; the row must still carry it.</param>
    /// <returns>
    /// The row as it now stands — or <c>null</c> when it is not this run's to continue: no
    /// row, the run already ended, or a newer run has started since. Means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep04Async(Isin isin, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 4. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep04Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 4: rows still holding a lock at step 4 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep04Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Records that this ISIN's run has reached step 5. A check and a mark, never a clear:
    /// step 4's output is step 5's input, so every column survives.
    /// </summary>
    /// <param name="isin">The fund whose row is marked.</param>
    /// <param name="runId">The run the step-4 signal named; the row must still carry it.</param>
    /// <returns>
    /// The row as it now stands — or <c>null</c> when it is not this run's to continue: no
    /// row, the run already ended, or a newer run has started since. Means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep05Async(Isin isin, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 5. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep05Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 5: rows still holding a lock at step 5 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep05Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Records that this ISIN's run has reached step 6. A check and a mark, never a clear:
    /// step 5's output is step 6's input, so every column survives.
    /// </summary>
    /// <param name="isin">The fund whose row is marked.</param>
    /// <param name="runId">The run the step-5 signal named; the row must still carry it.</param>
    /// <returns>
    /// The row as it now stands — or <c>null</c> when it is not this run's to continue: no
    /// row, the run already ended, or a newer run has started since. Means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep06Async(Isin isin, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 6. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep06Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 6: rows still holding a lock at step 6 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep06Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Records that this ISIN's run has reached step 7. A check and a mark, never a clear:
    /// step 6's output is step 7's input, so every column survives.
    /// </summary>
    /// <param name="isin">The fund whose row is marked.</param>
    /// <param name="runId">The run the step-6 signal named; the row must still carry it.</param>
    /// <returns>
    /// The row as it now stands — or <c>null</c> when it is not this run's to continue: no
    /// row, the run already ended, or a newer run has started since. Means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep07Async(Isin isin, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 7. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep07Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 7: rows still holding a lock at step 7 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep07Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Records that this ISIN's run has reached step 8. A check and a mark, never a clear:
    /// step 7's output is step 8's input, so every column survives.
    /// </summary>
    /// <param name="isin">The fund whose row is marked.</param>
    /// <param name="runId">The run the step-7 signal named; the row must still carry it.</param>
    /// <returns>
    /// The row as it now stands — or <c>null</c> when it is not this run's to continue: no
    /// row, the run already ended, or a newer run has started since. Means: do not start.
    /// </returns>
    Task<IsinProgressEntity?> StartStep08Async(Isin isin, PipelineRunId runId, CancellationToken ct = default);

    /// <summary>
    /// Ends a successful run at step 8 — step 8 is the chain tail. Frees the row
    /// and advances the durable dedup anchor to the run's trading date.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> CompleteStep08Async(Isin isin, CancellationToken ct = default);

    /// <summary>
    /// Ends a run that failed in step 8. Frees the row and records why, leaving the dedup
    /// anchor where it was so the next signal retries the fund.
    /// </summary>
    /// <param name="isin">The fund whose row is freed.</param>
    /// <param name="error">Why the step failed; stored on the row.</param>
    /// <returns>The row as it now stands — or <c>null</c> when the fund has no row.</returns>
    Task<IsinProgressEntity?> FailStep08Async(Isin isin, string error, CancellationToken ct = default);

    /// <summary>
    /// Lists the orphaned runs at step 8: rows still holding a lock at step 8 that was taken
    /// before <paramref name="startedBefore"/> — by a process that has since ended, so
    /// nothing will ever complete or fail them.
    /// </summary>
    /// <param name="startedBefore">
    /// When the current process started. Locks taken since may belong to runs still going.
    /// </param>
    /// <returns>The orphaned rows; empty when there are none.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep08Async(
        DateTimeOffset startedBefore, CancellationToken ct = default);

    /// <summary>
    /// Reads step 8's record for every fund in <paramref name="universe"/> — step 9's input,
    /// gathered across rows rather than from one run, since each fund got there on its own.
    /// </summary>
    /// <param name="universe">
    /// The funds step 9 runs over. The row knows only its ISIN, so which funds belong — the
    /// company filter — is the caller's to decide.
    /// </param>
    /// <returns>
    /// The records in <paramref name="universe"/>'s order. A fund with no row, or no step 8
    /// record — one that failed earlier in the chain — is left out: the smaller-but-clean
    /// universe.
    /// </returns>
    Task<IReadOnlyList<FundRecord>> ReadStep08RecordsAsync(
        IReadOnlyList<Isin> universe, CancellationToken ct = default);

    /// <summary>
    /// Reads step 9's records back for display — the same gather as
    /// <see cref="ReadStep08RecordsAsync"/>, over <c>Step09Json</c>. Not by run id: each row
    /// keeps its own fund's run, so only the universe gathers a pass.
    /// </summary>
    /// <param name="universe">The funds to read, in display order.</param>
    /// <returns>
    /// The records in <paramref name="universe"/>'s order, funds without one left out — or
    /// <c>null</c> when none has one: no pass has run.
    /// </returns>
    Task<StepOutput?> ReadStep09OutputAsync(
        IReadOnlyList<Isin> universe, CancellationToken ct = default);

    /// <summary>
    /// Stores step 9's record for each fund on its own row, overwriting any earlier pass.
    /// Unlike <see cref="SaveStepOutputAsync"/>, only <c>Step09Json</c> changes: step 9 runs
    /// outside any fund's run, so state, run id and step marker stay as the fund's own run
    /// left them, and no row is locked.
    /// </summary>
    /// <param name="records">Step 9's output, one record per fund.</param>
    /// <returns>The rows written; a record whose fund has no row is skipped.</returns>
    Task<IReadOnlyList<IsinProgressEntity>> SaveStep09Async(
        IReadOnlyList<FundRecord> records, CancellationToken ct = default);

    /// <summary>
    /// Stores step 10's output on its funds' rows, each row getting its own slice — the fund's
    /// trades, rejections and violations — beside the run's header, capital summary and the
    /// violations that name no fund. Only <c>Step10Json</c> changes, as in
    /// <see cref="SaveStep09Async"/>: step 10 runs outside any fund's run.
    /// </summary>
    /// <param name="runId">The step 10 run; <see cref="ReadStep10OutputAsync"/> gathers by it.</param>
    /// <param name="output">The run's output.</param>
    /// <returns>
    /// The rows written — one per fund the output names. A fund with no row is skipped; an
    /// output naming no fund at all stores nothing.
    /// </returns>
    Task<IReadOnlyList<IsinProgressEntity>> SaveStep10Async(
        PipelineRunId runId, TradesOutput output, CancellationToken ct = default);

    /// <summary>
    /// Reads the last step 10 run back as a whole output — the slices of the newest run
    /// across every row. A fund left out of that run keeps an older slice, which is ignored.
    /// </summary>
    /// <returns>
    /// The newest run's output, its trades in row order rather than the agent's — or
    /// <c>null</c> when no run is stored.
    /// </returns>
    Task<TradesOutput?> ReadStep10OutputAsync(CancellationToken ct = default);
}
