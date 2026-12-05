using Azure.Data.Tables;

using FikaFinans.Application.Pipeline;
using FikaFinans.Application.Storage.Bank;
using FikaFinans.Application.Storage.Bank.Entities;

using NLog;

namespace FikaFinans.Infrastructure.Storage.AzureDataTables;

/// <summary>
/// <see cref="IIsinProgressRepository"/> over Azure Data Tables, for the Function App.
/// <b>Stub</b> — reads return nothing, writes throw <see cref="NotSupportedException"/>.
/// </summary>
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

    public Task<IsinProgressEntity?> GetAsync(string partitionKey, string rowKey, CancellationToken ct = default)
    {
        _logger.Trace("Azure Data Tables IsinProgress is a stub — {0}/{1} not found", partitionKey, rowKey);
        return Task.FromResult<IsinProgressEntity?>(null);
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

    public Task UpsertAsync(IsinProgressEntity entity, CancellationToken ct = default) =>
        throw NotBuilt();

    public Task UpsertBatchAsync(string partitionKey, IReadOnlyList<IsinProgressEntity> entities, CancellationToken ct = default) =>
        throw NotBuilt();

    public Task DeleteAsync(string partitionKey, string rowKey, CancellationToken ct = default) =>
        throw NotBuilt();

    private static NotSupportedException NotBuilt() =>
        new("Azure Data Tables IsinProgress writes are not built yet — the repository is a stub.");
}
