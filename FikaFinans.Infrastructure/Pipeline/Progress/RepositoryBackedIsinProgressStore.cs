using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Pipeline.Progress;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Domain.Pipeline;
using FikaFinans.Domain.Portfolio;
using FikaFinans.Infrastructure.Pipeline.Json;

using NLog;

namespace FikaFinans.Infrastructure.Pipeline.Progress;

/// <summary>
/// <see cref="IIsinProgressStore"/> backed by <see cref="IIsinProgressRepository"/>.
/// The storage backend swaps underneath it — SQLite today, the in-memory double in
/// tests, Azure Tables once the cloud store lands — without this class changing.
/// </summary>
/// <remarks>
/// Read-then-write, not a compare-and-swap: <c>TableEntity</c> carries no ETag, so two
/// claims arriving between the read and the write both succeed and the later one wins.
/// That is enough for one process reading one signal stream, which is all that runs
/// today; a second writer needs a real conditional update on the store.
/// </remarks>
public sealed class RepositoryBackedIsinProgressStore : IIsinProgressStore
{
    private const string IsinProgressPartition = "isin-progress";
    private const int UpsertBatchSize = 100;

    private readonly ILogger _logger;
    private readonly IIsinProgressRepository _isinProgress;

    public RepositoryBackedIsinProgressStore(ILogger logger, IIsinProgressRepository isinProgress)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _isinProgress = isinProgress ?? throw new ArgumentNullException(nameof(isinProgress));
    }

    /// <inheritdoc />
    public async Task<IsinProgressEntity?> StartStep01Async(
        Isin isin, DateTimeOffset navDate, Company company, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();

        var existing = await _isinProgress
            .GetAsync(IsinProgressPartition, isin.Value, ct)
            .ConfigureAwait(false);

        if (existing?.State == IsinProgressState.Processing)
        {
            _logger.Trace(
                "Progress claim refused — isin={0} in flight since {1:u}, runId={2}",
                isin.Value, existing.ProcessingStartedAt, existing.RunId?.Value);
            return null;
        }

        // A fresh entity, not a copy: the repository replaces every column, so the
        // columns left unset here are the previous run's outputs being cleared.
        var claimed = new IsinProgressEntity
        {
            PartitionKey = IsinProgressPartition,
            RowKey = isin.Value,
            Isin = isin.Value,
            Company = company,
            State = IsinProgressState.Processing,
            // The run id is minted a phase later, once the fund loads.
            RunId = null,
            NavDate = navDate,
            CurrentStep = StepId.DataLoader.Value,
            // The one column carried across the run boundary: wiping it would re-process
            // every trading date the fund has already been through.
            LatestProcessedNavDate = existing?.LatestProcessedNavDate,
            ProcessingStartedAt = DateTimeOffset.UtcNow,
            // Carried too: step 10's slice is the day's portfolio run, not this fund's, and
            // clearing it would drop the fund from the day's stored trades.
            Step10Json = existing?.Step10Json,
        };

        await _isinProgress.UpsertAsync(claimed, ct).ConfigureAwait(false);

        stopwatch.Stop();
        _logger.Trace(
            "Progress claim done — isin={0}, navDate={1:yyyy-MM-dd}, {2} ms",
            isin.Value, navDate, stopwatch.ElapsedMilliseconds);

        return claimed;
    }

    /// <inheritdoc />
    public async Task<IsinProgressEntity> SaveStepOutputAsync(
        Isin isin, StepId step, PipelineRunId runId, DataLoaderOutput output, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrEmpty(runId.Value);

        var stopwatch = Stopwatch.StartNew();

        var existing = await _isinProgress
            .GetAsync(IsinProgressPartition, isin.Value, ct)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"No progress row for ISIN {isin.Value} — the step wrote output without claiming the row first.");

        // One fund per column: the row is this ISIN's, so the records the agent produced
        // for anything else belong on their own rows. A fund the agent dropped — an
        // unknown ISIN, or one outside the company filter — leaves the column null.
        var record = output.Funds.FirstOrDefault(f => f.Isin == isin);

        if (record is null)
            _logger.Info("Progress output empty — isin={0} produced no record at {1}", isin.Value, step);

        var json = record is null ? null : JsonSerializer.Serialize(record, JsonOptions.Default);
        var written = WithStepOutput(existing, step, runId, json);

        await _isinProgress.UpsertAsync(written, ct).ConfigureAwait(false);

        stopwatch.Stop();
        _logger.Trace(
            "Progress output done — isin={0}, {1}, runId={2}, {3} chars, {4} ms",
            isin.Value, step, runId.Value, json?.Length ?? 0, stopwatch.ElapsedMilliseconds);

        return written;
    }

    /// <inheritdoc />
    public async Task<StepOutput?> ReadStepOutputAsync(
        StepId step, PipelineRunId runId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(runId.Value))
            return null;

        var stopwatch = Stopwatch.StartNew();

        // One row per ISIN, so the run's output is spread across the partition rather than
        // sitting in one place — the run id is what gathers it back up.
        var rows = await _isinProgress
            .QueryPartitionAsync(IsinProgressPartition, ct)
            .ConfigureAwait(false);

        var funds = rows
            .Where(r => string.Equals(r.RunId?.Value, runId.Value, StringComparison.Ordinal))
            .Select(r => StepJson(r, step))
            .Where(json => !string.IsNullOrEmpty(json))
            .Select(json => JsonSerializer.Deserialize<FundRecord>(json!, JsonOptions.Default))
            .OfType<FundRecord>()
            .ToList();

        stopwatch.Stop();
        _logger.Trace(
            "Progress output read — {0}, runId={1}, {2} fund(s), {3} ms",
            step, runId.Value, funds.Count, stopwatch.ElapsedMilliseconds);

        // No rows for this run is a normal state — the run may not have reached this step.
        if (funds.Count == 0)
            return null;

        return new StepOutput(JsonSerializer.Serialize(funds, JsonOptions.Default), funds);
    }

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep01Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.DataLoader, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep01Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.DataLoader, startedBefore, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<IsinProgressStatus>> ListStatusAsync(StepId step, CancellationToken ct = default)
    {
        var rows = await _isinProgress
            .QueryPartitionStatusAsync(IsinProgressPartition, step, ct)
            .ConfigureAwait(false);

        _logger.Trace("Progress status list — step {0}, {1} row(s)", step.Value, rows.Count);

        return rows;
    }

    /// <inheritdoc />
    public Task<IsinProgressEntity?> StartStep02Async(
        Isin isin, PipelineRunId runId, CancellationToken ct = default)
        => ContinueRunAsync(isin, runId, StepId.MetricsCalculator, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep02Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.MetricsCalculator, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep02Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.MetricsCalculator, startedBefore, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> StartStep03Async(
        Isin isin, PipelineRunId runId, CancellationToken ct = default)
        => ContinueRunAsync(isin, runId, StepId.MacroAnalyst, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep03Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.MacroAnalyst, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep03Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.MacroAnalyst, startedBefore, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> StartStep04Async(
        Isin isin, PipelineRunId runId, CancellationToken ct = default)
        => ContinueRunAsync(isin, runId, StepId.SignalScorer, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep04Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.SignalScorer, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep04Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.SignalScorer, startedBefore, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> StartStep05Async(
        Isin isin, PipelineRunId runId, CancellationToken ct = default)
        => ContinueRunAsync(isin, runId, StepId.MacroAligner, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep05Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.MacroAligner, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep05Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.MacroAligner, startedBefore, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> StartStep06Async(
        Isin isin, PipelineRunId runId, CancellationToken ct = default)
        => ContinueRunAsync(isin, runId, StepId.CatalystTagger, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep06Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.CatalystTagger, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep06Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.CatalystTagger, startedBefore, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> StartStep07Async(
        Isin isin, PipelineRunId runId, CancellationToken ct = default)
        => ContinueRunAsync(isin, runId, StepId.ThesisValidator, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep07Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.ThesisValidator, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep07Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.ThesisValidator, startedBefore, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> StartStep08Async(
        Isin isin, PipelineRunId runId, CancellationToken ct = default)
        => ContinueRunAsync(isin, runId, StepId.Recommender, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> CompleteStep08Async(Isin isin, CancellationToken ct = default)
        => FreeAsync(isin, StepId.Recommender, error: null, ct);

    /// <inheritdoc />
    public Task<IsinProgressEntity?> FailStep08Async(Isin isin, string error, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        return FreeAsync(isin, StepId.Recommender, error, ct);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedStep08Async(
        DateTimeOffset startedBefore, CancellationToken ct = default)
        => ListOrphanedAsync(StepId.Recommender, startedBefore, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<FundRecord>> ReadStep08RecordsAsync(
        IReadOnlyList<Isin> universe, CancellationToken ct = default)
        => ReadUniverseRecordsAsync(StepId.Recommender, universe, ct);

    /// <inheritdoc />
    public async Task<StepOutput?> ReadStep09OutputAsync(
        IReadOnlyList<Isin> universe, CancellationToken ct = default)
    {
        var records = await ReadUniverseRecordsAsync(StepId.UniverseEnricher, universe, ct).ConfigureAwait(false);

        // No record on any row is a normal state — no pass has run since the funds' runs.
        if (records.Count == 0)
            return null;

        return new StepOutput(JsonSerializer.Serialize(records, JsonOptions.Default), records);
    }

    /// <summary>
    /// The records <paramref name="step"/>'s column holds for each fund in
    /// <paramref name="universe"/>, in its order — gathered across rows, not by run id.
    /// </summary>
    private async Task<IReadOnlyList<FundRecord>> ReadUniverseRecordsAsync(
        StepId step, IReadOnlyList<Isin> universe, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(universe);

        var stopwatch = Stopwatch.StartNew();

        // One scan rather than a read per fund: the universe is most of the partition.
        var rows = await _isinProgress
            .QueryPartitionAsync(IsinProgressPartition, ct)
            .ConfigureAwait(false);
        var byIsin = rows.ToDictionary(r => r.Isin, StringComparer.Ordinal);

        var records = new List<FundRecord>(universe.Count);
        var skipped = new List<string>();
        foreach (var isin in universe)
        {
            var json = byIsin.TryGetValue(isin.Value, out var row) ? StepJson(row, step) : null;
            if (string.IsNullOrEmpty(json))
            {
                skipped.Add(isin.Value);
                continue;
            }

            records.Add(JsonSerializer.Deserialize<FundRecord>(json, JsonOptions.Default)
                ?? throw new InvalidDataException($"{step} record for ISIN {isin.Value} is empty."));
        }

        stopwatch.Stop();
        _logger.Trace(
            "Progress universe read — {0}, {1} of {2} fund(s), skipped: [{3}], {4} ms",
            step, records.Count, universe.Count, string.Join(", ", skipped), stopwatch.ElapsedMilliseconds);

        return records;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IsinProgressEntity>> SaveStep09Async(
        IReadOnlyList<FundRecord> records, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(records);

        var stopwatch = Stopwatch.StartNew();

        var rows = await _isinProgress
            .QueryPartitionAsync(IsinProgressPartition, ct)
            .ConfigureAwait(false);
        var byIsin = rows.ToDictionary(r => r.Isin, StringComparer.Ordinal);

        var written = new List<IsinProgressEntity>(records.Count);
        foreach (var record in records)
        {
            // A row deleted between the read and now. Logged rather than created: a row
            // made here would have no run behind it.
            if (!byIsin.TryGetValue(record.Isin.Value, out var row))
            {
                _logger.Info("Progress step 9 save skipped — isin={0} has no row", record.Isin.Value);
                continue;
            }

            written.Add(WithStep09Output(row, JsonSerializer.Serialize(record, JsonOptions.Default)));
        }

        // Tables takes at most 100 entities per batch.
        foreach (var chunk in written.Chunk(UpsertBatchSize))
            await _isinProgress.UpsertBatchAsync(IsinProgressPartition, chunk, ct).ConfigureAwait(false);

        stopwatch.Stop();
        _logger.Trace(
            "Progress step 9 save done — {0} of {1} row(s), {2} ms",
            written.Count, records.Count, stopwatch.ElapsedMilliseconds);

        return written;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IsinProgressEntity>> SaveStep10Async(
        PipelineRunId runId, TradesOutput output, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(runId.Value);
        ArgumentNullException.ThrowIfNull(output);

        var stopwatch = Stopwatch.StartNew();

        // Every fund the output names, in the order it first names them.
        var isins = output.Trades.Select(t => t.Isin)
            .Concat(output.RejectedRecommendations.Select(r => r.Isin))
            .Concat(output.ConstraintViolations.Where(v => v.Isin is not null).Select(v => v.Isin!.Value))
            .Distinct()
            .ToList();
        var portfolioViolations = output.ConstraintViolations.Where(v => v.Isin is null).ToList();

        var rows = await _isinProgress
            .QueryPartitionAsync(IsinProgressPartition, ct)
            .ConfigureAwait(false);
        var byIsin = rows.ToDictionary(r => r.Isin, StringComparer.Ordinal);

        var written = new List<IsinProgressEntity>(isins.Count);
        foreach (var isin in isins)
        {
            // A fund with no row — held but never run, say. Logged rather than created: a row
            // made here would have no run behind it, as on step 9's save.
            if (!byIsin.TryGetValue(isin.Value, out var row))
            {
                _logger.Info("Progress step 10 save skipped — isin={0} has no row", isin.Value);
                continue;
            }

            var slice = new Step10Slice
            {
                RunId = runId,
                GeneratedAt = output.GeneratedAt,
                IsoWeek = output.IsoWeek,
                ConfigVersion = output.ConfigVersion,
                CapitalSummary = output.CapitalSummary,
                PortfolioViolations = portfolioViolations,
                Trades = output.Trades.Where(t => t.Isin == isin).ToList(),
                RejectedRecommendations = output.RejectedRecommendations.Where(r => r.Isin == isin).ToList(),
                ConstraintViolations = output.ConstraintViolations.Where(v => v.Isin == isin).ToList(),
            };

            written.Add(WithStep10Output(row, JsonSerializer.Serialize(slice, JsonOptions.Default)));
        }

        // Tables takes at most 100 entities per batch.
        foreach (var chunk in written.Chunk(UpsertBatchSize))
            await _isinProgress.UpsertBatchAsync(IsinProgressPartition, chunk, ct).ConfigureAwait(false);

        stopwatch.Stop();
        _logger.Trace(
            "Progress step 10 save done — runId={0}, {1} of {2} row(s), {3} ms",
            runId.Value, written.Count, isins.Count, stopwatch.ElapsedMilliseconds);

        return written;
    }

    /// <inheritdoc />
    public async Task<TradesOutput?> ReadStep10OutputAsync(CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();

        var rows = await _isinProgress
            .QueryPartitionAsync(IsinProgressPartition, ct)
            .ConfigureAwait(false);

        var slices = rows
            .Where(r => !string.IsNullOrEmpty(r.Step10Json))
            .Select(r => JsonSerializer.Deserialize<Step10Slice>(r.Step10Json!, JsonOptions.Default)
                ?? throw new InvalidDataException($"Step 10 slice for ISIN {r.Isin} is empty."))
            .ToList();

        // No slice on any row is a normal state — step 10 has not run yet.
        if (slices.Count == 0)
            return null;

        // Newest by the run's own timestamp; rows a later run did not reach keep older slices.
        var run = slices
            .GroupBy(s => s.RunId)
            .MaxBy(g => DateTimeOffset.Parse(g.First().GeneratedAt, CultureInfo.InvariantCulture))!
            .ToList();
        var head = run[0];

        stopwatch.Stop();
        _logger.Trace(
            "Progress step 10 read done — runId={0}, {1} slice(s) of {2}, {3} ms",
            head.RunId.Value, run.Count, slices.Count, stopwatch.ElapsedMilliseconds);

        return new TradesOutput
        {
            GeneratedAt = head.GeneratedAt,
            IsoWeek = head.IsoWeek,
            ConfigVersion = head.ConfigVersion,
            Trades = run.SelectMany(s => s.Trades).ToList(),
            RejectedRecommendations = run.SelectMany(s => s.RejectedRecommendations).ToList(),
            CapitalSummary = head.CapitalSummary,
            ConstraintViolations = head.PortfolioViolations.Concat(run.SelectMany(s => s.ConstraintViolations)).ToList(),
        };
    }

    /// <summary>
    /// One fund's share of a step 10 run, as stored in <c>Step10Json</c>. The run's header and
    /// portfolio-wide half ride on every slice, so any one row tells the whole story and the
    /// newest run's slices rebuild its output. A storage shape — callers see
    /// <see cref="TradesOutput"/> only.
    /// </summary>
    private sealed class Step10Slice
    {
        public required PipelineRunId RunId { get; init; }
        public required string GeneratedAt { get; init; }
        public required string IsoWeek { get; init; }
        public required string ConfigVersion { get; init; }
        public required CapitalSummary CapitalSummary { get; init; }

        /// <summary>The run's violations that name no fund — the same on every slice.</summary>
        public required IReadOnlyList<ConstraintViolation> PortfolioViolations { get; init; }

        public required IReadOnlyList<Trade> Trades { get; init; }
        public required IReadOnlyList<RejectedRecommendation> RejectedRecommendations { get; init; }
        public required IReadOnlyList<ConstraintViolation> ConstraintViolations { get; init; }
    }

    /// <summary>
    /// Copies a row, replacing only <c>Step10Json</c> — the run marker stays put, as for
    /// step 9: step 10 is not part of the fund's run.
    /// </summary>
    private static IsinProgressEntity WithStep10Output(IsinProgressEntity row, string json) => new()
    {
        PartitionKey = row.PartitionKey,
        RowKey = row.RowKey,
        Isin = row.Isin,
        Company = row.Company,
        State = row.State,
        RunId = row.RunId,
        NavDate = row.NavDate,
        CurrentStep = row.CurrentStep,
        LatestProcessedNavDate = row.LatestProcessedNavDate,
        ProcessingStartedAt = row.ProcessingStartedAt,
        LastError = row.LastError,
        AttemptCount = row.AttemptCount,
        Step01Json = row.Step01Json,
        Step02Json = row.Step02Json,
        Step03Json = row.Step03Json,
        Step04Json = row.Step04Json,
        Step05Json = row.Step05Json,
        Step06Json = row.Step06Json,
        Step07Json = row.Step07Json,
        Step08Json = row.Step08Json,
        Step09Json = row.Step09Json,
        Step10Json = json,
    };

    /// <summary>
    /// Copies a row, replacing only <c>Step09Json</c>. Unlike <see cref="WithStepOutput"/>
    /// the run marker stays put — step 9 is not part of the fund's run.
    /// </summary>
    private static IsinProgressEntity WithStep09Output(IsinProgressEntity row, string json) => new()
    {
        PartitionKey = row.PartitionKey,
        RowKey = row.RowKey,
        Isin = row.Isin,
        Company = row.Company,
        State = row.State,
        RunId = row.RunId,
        NavDate = row.NavDate,
        CurrentStep = row.CurrentStep,
        LatestProcessedNavDate = row.LatestProcessedNavDate,
        ProcessingStartedAt = row.ProcessingStartedAt,
        LastError = row.LastError,
        AttemptCount = row.AttemptCount,
        Step01Json = row.Step01Json,
        Step02Json = row.Step02Json,
        Step03Json = row.Step03Json,
        Step04Json = row.Step04Json,
        Step05Json = row.Step05Json,
        Step06Json = row.Step06Json,
        Step07Json = row.Step07Json,
        Step08Json = row.Step08Json,
        Step09Json = json,
        Step10Json = row.Step10Json,
    };

    /// <summary>
    /// The one way a run moves on to a later step, whichever step is starting: a check that
    /// the run still holds the row, and a mark of the step it has reached.
    /// </summary>
    private async Task<IsinProgressEntity?> ContinueRunAsync(
        Isin isin, PipelineRunId runId, StepId step, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(runId.Value);

        var stopwatch = Stopwatch.StartNew();

        var existing = await _isinProgress
            .GetAsync(IsinProgressPartition, isin.Value, ct)
            .ConfigureAwait(false);

        // Step 1's start is the lock for the whole chain, so a later step only continues a
        // run that still holds it. A free row or another run id both mean the signal is late.
        var stillOurs = existing is { State: IsinProgressState.Processing }
            && string.Equals(existing.RunId?.Value, runId.Value, StringComparison.Ordinal);

        if (!stillOurs)
        {
            _logger.Trace(
                "Progress start refused — isin={0} at {1}, runId={2}, row: {3} runId={4}",
                isin.Value, step, runId.Value,
                existing?.State.ToString() ?? "missing", existing?.RunId?.Value);
            return null;
        }

        var started = WithCurrentStep(existing!, step);

        await _isinProgress.UpsertAsync(started, ct).ConfigureAwait(false);

        stopwatch.Stop();
        _logger.Trace(
            "Progress start done — isin={0}, {1}, runId={2}, {3} ms",
            isin.Value, step, runId.Value, stopwatch.ElapsedMilliseconds);

        return started;
    }

    /// <summary>
    /// The rows still locked at <paramref name="step"/> by a run that started before
    /// <paramref name="startedBefore"/>, whichever step is asking.
    /// </summary>
    private async Task<IReadOnlyList<IsinProgressEntity>> ListOrphanedAsync(
        StepId step, DateTimeOffset startedBefore, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        var rows = await _isinProgress
            .QueryPartitionAsync(IsinProgressPartition, ct)
            .ConfigureAwait(false);

        // A lock with no start time counts as orphaned: every path that takes a lock stamps
        // the time, so a missing one cannot belong to this process — and left out, the fund
        // would stay locked for good.
        var orphaned = rows
            .Where(r => r.State == IsinProgressState.Processing
                && r.CurrentStep == step.Value
                && (r.ProcessingStartedAt is null || r.ProcessingStartedAt < startedBefore))
            .ToList();

        stopwatch.Stop();
        _logger.Trace(
            "Progress orphaned list — {0}, startedBefore={1:u}, {2} row(s), {3} ms",
            step, startedBefore, orphaned.Count, stopwatch.ElapsedMilliseconds);

        return orphaned;
    }

    /// <summary>
    /// Copies a row, moving only <c>CurrentStep</c> to <paramref name="step"/> — every
    /// other column survives, which the full-row-replace upsert would otherwise drop.
    /// </summary>
    private static IsinProgressEntity WithCurrentStep(IsinProgressEntity row, StepId step) => new()
    {
        PartitionKey = row.PartitionKey,
        RowKey = row.RowKey,
        Isin = row.Isin,
        Company = row.Company,
        State = row.State,
        RunId = row.RunId,
        NavDate = row.NavDate,
        CurrentStep = step.Value,
        LatestProcessedNavDate = row.LatestProcessedNavDate,
        ProcessingStartedAt = row.ProcessingStartedAt,
        LastError = row.LastError,
        AttemptCount = row.AttemptCount,
        Step01Json = row.Step01Json,
        Step02Json = row.Step02Json,
        Step03Json = row.Step03Json,
        Step04Json = row.Step04Json,
        Step05Json = row.Step05Json,
        Step06Json = row.Step06Json,
        Step07Json = row.Step07Json,
        Step08Json = row.Step08Json,
        Step09Json = row.Step09Json,
        Step10Json = row.Step10Json,
    };

    /// <summary>
    /// The one way a run ends, whichever step it ends in: the row goes back to free, and
    /// only a success moves the dedup anchor.
    /// </summary>
    /// <param name="step">Names the step in the log; the row is written the same either way.</param>
    /// <param name="error"><c>null</c> for a success; otherwise stored on the row.</param>
    private async Task<IsinProgressEntity?> FreeAsync(
        Isin isin, StepId step, string? error, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        var existing = await _isinProgress
            .GetAsync(IsinProgressPartition, isin.Value, ct)
            .ConfigureAwait(false);

        // Nothing to free. Logged rather than thrown: the run is over either way, and a
        // throw here would mask whatever ended it.
        if (existing is null)
        {
            _logger.Info("Progress free skipped — isin={0} has no row at {1}", isin.Value, step);
            return null;
        }

        var succeeded = error is null;

        var freed = new IsinProgressEntity
        {
            PartitionKey = existing.PartitionKey,
            RowKey = existing.RowKey,
            Isin = existing.Isin,
            Company = existing.Company,
            State = IsinProgressState.Free,
            RunId = existing.RunId,
            NavDate = existing.NavDate,
            CurrentStep = existing.CurrentStep,
            // A failed run keeps the previous anchor, so the next signal for this trading
            // date is not deduplicated away. No NavDate means nothing to advance to.
            LatestProcessedNavDate = succeeded
                ? existing.NavDate ?? existing.LatestProcessedNavDate
                : existing.LatestProcessedNavDate,
            ProcessingStartedAt = null,
            LastError = error,
            // Counts failures in a row: a success resets it along with the error.
            AttemptCount = succeeded ? 0 : existing.AttemptCount + 1,
            Step01Json = existing.Step01Json,
            Step02Json = existing.Step02Json,
            Step03Json = existing.Step03Json,
            Step04Json = existing.Step04Json,
            Step05Json = existing.Step05Json,
            Step06Json = existing.Step06Json,
            Step07Json = existing.Step07Json,
            Step08Json = existing.Step08Json,
            Step09Json = existing.Step09Json,
            Step10Json = existing.Step10Json,
        };

        await _isinProgress.UpsertAsync(freed, ct).ConfigureAwait(false);

        stopwatch.Stop();
        _logger.Trace(
            "Progress free done — isin={0}, {1}, {2}, runId={3}, {4} ms",
            isin.Value, step, succeeded ? "completed" : "failed", existing.RunId?.Value,
            stopwatch.ElapsedMilliseconds);

        return freed;
    }

    /// <summary>
    /// The <c>Step{N}Json</c> column <paramref name="step"/> owns — the read counterpart of
    /// the write in <see cref="WithStepOutput"/>.
    /// </summary>
    private static string? StepJson(IsinProgressEntity row, StepId step) => step.Value switch
    {
        1 => row.Step01Json,
        2 => row.Step02Json,
        3 => row.Step03Json,
        4 => row.Step04Json,
        5 => row.Step05Json,
        6 => row.Step06Json,
        7 => row.Step07Json,
        8 => row.Step08Json,
        9 => row.Step09Json,
        _ => throw new ArgumentOutOfRangeException(
            nameof(step), step, "Only steps 1-9 write a per-ISIN output column."),
    };

    /// <summary>
    /// Copies a row, replacing the one <c>Step{N}Json</c> column <paramref name="step"/>
    /// owns and advancing the run marker to it. Every other column survives untouched,
    /// which the full-row-replace upsert would otherwise drop.
    /// </summary>
    private static IsinProgressEntity WithStepOutput(
        IsinProgressEntity row, StepId step, PipelineRunId runId, string? json) => new()
    {
        PartitionKey = row.PartitionKey,
        RowKey = row.RowKey,
        Isin = row.Isin,
        Company = row.Company,
        State = row.State,
        RunId = runId,
        NavDate = row.NavDate,
        CurrentStep = step.Value,
        LatestProcessedNavDate = row.LatestProcessedNavDate,
        ProcessingStartedAt = row.ProcessingStartedAt,
        LastError = row.LastError,
        AttemptCount = row.AttemptCount,
        Step01Json = step.Value == 1 ? json : row.Step01Json,
        Step02Json = step.Value == 2 ? json : row.Step02Json,
        Step03Json = step.Value == 3 ? json : row.Step03Json,
        Step04Json = step.Value == 4 ? json : row.Step04Json,
        Step05Json = step.Value == 5 ? json : row.Step05Json,
        Step06Json = step.Value == 6 ? json : row.Step06Json,
        Step07Json = step.Value == 7 ? json : row.Step07Json,
        Step08Json = step.Value == 8 ? json : row.Step08Json,
        Step09Json = step.Value == 9 ? json : row.Step09Json,
        Step10Json = row.Step10Json,
    };
}
