using Azure.Data.Tables;

using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;
using FikaFinans.Domain.Funds;
using FikaFinans.Domain.Pipeline;

using NLog;

using AzureRow = Azure.Data.Tables.TableEntity;

namespace FikaFinans.Infrastructure.Storage.AzureDataTables;

/// <summary>
/// <see cref="IIsinProgressRepository"/> over Azure Data Tables, for the Function App — the
/// cloud counterpart of <c>SqliteIsinProgressRepository</c>, same keys and same columns.
/// </summary>
/// <remarks>
/// Every Azure type stays in here: rows travel as Azure's generic <see cref="AzureRow"/>
/// and are mapped to and from <see cref="IsinProgressEntity"/> at the boundary. Domain
/// values are rebuilt through their own factories, so a stored value is validated on the
/// way back in. Reads and writes for the rest of the interface still run as the stub.
/// </remarks>
public sealed class AzureDataTablesIsinProgressRepository : IIsinProgressRepository
{
    /// <summary>The Azure table the progress rows live in.</summary>
    public const string TableName = "IsinProgress";

    private readonly TableClient _table;
    private readonly ILogger _logger;

    public AzureDataTablesIsinProgressRepository(TableClient table, ILogger logger)
    {
        _table = table ?? throw new ArgumentNullException(nameof(table));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IsinProgressEntity?> GetAsync(string partitionKey, string rowKey, CancellationToken ct = default)
    {
        var found = await _table
            .GetEntityIfExistsAsync<AzureRow>(partitionKey, rowKey, cancellationToken: ct)
            .ConfigureAwait(false);

        _logger.Trace("IsinProgress get {0}/{1} — {2}", partitionKey, rowKey, found.HasValue ? "found" : "missing");

        return found.HasValue ? FromRow(found.Value!) : null;
    }

    public Task<IReadOnlyList<IsinProgressEntity>> QueryPartitionAsync(string partitionKey, CancellationToken ct = default)
    {
        _logger.Trace("Azure Data Tables IsinProgress is a stub — partition {0} empty", partitionKey);
        return Task.FromResult<IReadOnlyList<IsinProgressEntity>>([]);
    }

    public Task<IReadOnlyList<IsinProgressStatus>> QueryPartitionStatusAsync(
        string partitionKey, StepId step, CancellationToken ct = default)
    {
        _logger.Trace("Azure Data Tables IsinProgress is a stub — partition {0} empty", partitionKey);
        return Task.FromResult<IReadOnlyList<IsinProgressStatus>>([]);
    }

    public async Task UpsertAsync(IsinProgressEntity entity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);

        // Replace, not merge: the store rewrites the whole row, so a column left unset
        // must disappear — exactly as the SQLite repository overwrites every column.
        await _table
            .UpsertEntityAsync(ToRow(entity), TableUpdateMode.Replace, ct)
            .ConfigureAwait(false);

        _logger.Trace("IsinProgress upsert {0}/{1}", entity.PartitionKey, entity.RowKey);
    }

    public Task UpsertBatchAsync(string partitionKey, IReadOnlyList<IsinProgressEntity> entities, CancellationToken ct = default) =>
        throw NotBuilt();

    public Task DeleteAsync(string partitionKey, string rowKey, CancellationToken ct = default) =>
        throw NotBuilt();

    private static NotSupportedException NotBuilt() =>
        new("Azure Data Tables IsinProgress writes are not built yet — the repository is a stub.");

    // Null values are left out of the row; Azure Tables has no null column, only a missing one.
    private static AzureRow ToRow(IsinProgressEntity e) => new(e.PartitionKey, e.RowKey)
    {
        [nameof(IsinProgressEntity.Isin)] = e.Isin,
        [nameof(IsinProgressEntity.Company)] = e.Company.Value ?? string.Empty,
        [nameof(IsinProgressEntity.State)] = e.State.ToString(),
        [nameof(IsinProgressEntity.RunId)] = e.RunId?.Value,
        [nameof(IsinProgressEntity.NavDate)] = e.NavDate,
        [nameof(IsinProgressEntity.CurrentStep)] = e.CurrentStep,
        [nameof(IsinProgressEntity.LatestProcessedNavDate)] = e.LatestProcessedNavDate,
        [nameof(IsinProgressEntity.ProcessingStartedAt)] = e.ProcessingStartedAt,
        [nameof(IsinProgressEntity.LastError)] = e.LastError,
        [nameof(IsinProgressEntity.AttemptCount)] = e.AttemptCount,
        [nameof(IsinProgressEntity.Step01Json)] = e.Step01Json,
        [nameof(IsinProgressEntity.Step02Json)] = e.Step02Json,
        [nameof(IsinProgressEntity.Step03Json)] = e.Step03Json,
        [nameof(IsinProgressEntity.Step04Json)] = e.Step04Json,
        [nameof(IsinProgressEntity.Step05Json)] = e.Step05Json,
        [nameof(IsinProgressEntity.Step06Json)] = e.Step06Json,
        [nameof(IsinProgressEntity.Step07Json)] = e.Step07Json,
        [nameof(IsinProgressEntity.Step08Json)] = e.Step08Json,
        [nameof(IsinProgressEntity.Step09Json)] = e.Step09Json,
        [nameof(IsinProgressEntity.Step10Json)] = e.Step10Json,
    };

    private static IsinProgressEntity FromRow(AzureRow r) => new()
    {
        PartitionKey = r.PartitionKey,
        RowKey = r.RowKey,
        Isin = r.GetString(nameof(IsinProgressEntity.Isin)) ?? string.Empty,
        Company = r.GetString(nameof(IsinProgressEntity.Company)) is { Length: > 0 } company
            ? Company.From(company)
            : default,
        State = ParseState(r.GetString(nameof(IsinProgressEntity.State))),
        RunId = r.GetString(nameof(IsinProgressEntity.RunId)) is { Length: > 0 } runId
            ? PipelineRunId.From(runId)
            : null,
        NavDate = r.GetDateTimeOffset(nameof(IsinProgressEntity.NavDate)),
        CurrentStep = r.GetInt32(nameof(IsinProgressEntity.CurrentStep)) ?? 0,
        LatestProcessedNavDate = r.GetDateTimeOffset(nameof(IsinProgressEntity.LatestProcessedNavDate)),
        ProcessingStartedAt = r.GetDateTimeOffset(nameof(IsinProgressEntity.ProcessingStartedAt)),
        LastError = r.GetString(nameof(IsinProgressEntity.LastError)),
        AttemptCount = r.GetInt32(nameof(IsinProgressEntity.AttemptCount)) ?? 0,
        Step01Json = r.GetString(nameof(IsinProgressEntity.Step01Json)),
        Step02Json = r.GetString(nameof(IsinProgressEntity.Step02Json)),
        Step03Json = r.GetString(nameof(IsinProgressEntity.Step03Json)),
        Step04Json = r.GetString(nameof(IsinProgressEntity.Step04Json)),
        Step05Json = r.GetString(nameof(IsinProgressEntity.Step05Json)),
        Step06Json = r.GetString(nameof(IsinProgressEntity.Step06Json)),
        Step07Json = r.GetString(nameof(IsinProgressEntity.Step07Json)),
        Step08Json = r.GetString(nameof(IsinProgressEntity.Step08Json)),
        Step09Json = r.GetString(nameof(IsinProgressEntity.Step09Json)),
        Step10Json = r.GetString(nameof(IsinProgressEntity.Step10Json)),
    };

    private static IsinProgressState ParseState(string? raw) =>
        Enum.TryParse<IsinProgressState>(raw, ignoreCase: false, out var state)
            ? state
            : throw new InvalidOperationException($"Unknown IsinProgressState value '{raw}' read from storage.");
}
