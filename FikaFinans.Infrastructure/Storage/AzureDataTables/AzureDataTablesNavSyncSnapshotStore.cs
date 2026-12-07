using Azure;
using Azure.Data.Tables;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Infrastructure.Storage.Sqlite;

using NLog;

using AzureRow = Azure.Data.Tables.TableEntity;

namespace FikaFinans.Infrastructure.Storage.AzureDataTables;

/// <summary>
/// The NAV Sync snapshot in Azure Data Tables: what the NAV check timer last read from
/// YieldRaccoon, one row per fund. Also the Function App's <see cref="ILatestNavProvider"/>,
/// so change detection and the NAV Sync page read this saved copy, never YR itself.
/// </summary>
/// <remarks>
/// YR's backend pauses on F1 and takes about 60 s to wake, so only the timer calls it.
/// Table and columns: Docs/pipeline-data.md §"The NAV Sync snapshot". Every Azure type stays
/// in here; rows are mapped to <see cref="FundNavInfo"/> at the boundary.
/// </remarks>
public sealed class AzureDataTablesNavSyncSnapshotStore : INavSyncSnapshotStore, ILatestNavProvider
{
    /// <summary>The Azure table the snapshot lives in.</summary>
    public const string TableName = "NavSyncSnapshot";

    /// <summary>PartitionKey of every snapshot row; RowKey is the ISIN.</summary>
    public const string Partition = "nav-sync-snapshot";

    private const string NameColumn = "Name";
    private const string CompanyNameColumn = "CompanyName";
    private const string NavDateColumn = "NavDate";
    private const string CheckedAtColumn = "CheckedAt";

    private readonly TableClient _table;
    private readonly ILogger _logger;

    public AzureDataTablesNavSyncSnapshotStore(TableClient table, ILogger logger)
    {
        _table = table ?? throw new ArgumentNullException(nameof(table));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<NavSyncSnapshot> GetAsync(CancellationToken ct = default)
    {
        var funds = new List<FundNavInfo>();
        DateTimeOffset? checkedAt = null;

        await foreach (var row in _table.QueryAsync<AzureRow>(PartitionFilter, cancellationToken: ct).ConfigureAwait(false))
        {
            funds.Add(FromRow(row));

            // One check stamps every row alike; the newest wins should rows ever disagree.
            var rowCheckedAt = row.GetDateTimeOffset(CheckedAtColumn);
            if (rowCheckedAt > checkedAt || checkedAt is null)
                checkedAt = rowCheckedAt;
        }

        _logger.Trace("NavSyncSnapshot read — {0} fund(s), checked at {1}", funds.Count, checkedAt);

        return funds.Count == 0 ? NavSyncSnapshot.Empty : new NavSyncSnapshot(checkedAt, funds);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Upserts first, then deletes, in transactions of up to
    /// <see cref="TableBatchAsserts.MaxBatchSize"/> rows. Each transaction is all-or-nothing,
    /// the whole save is not: a failure part-way leaves some rows from this check beside some
    /// from the last, which the next check puts right.
    /// </remarks>
    public async Task SaveAsync(IReadOnlyList<FundNavInfo> funds, DateTimeOffset checkedAt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(funds);

        // Checked before anything is sent: a transaction rejects a repeated RowKey anyway,
        // but only after earlier transactions have already been written.
        var duplicates = funds.GroupBy(f => f.Isin.Value).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
            throw new ArgumentException(
                $"Each ISIN may appear once in a NAV Sync snapshot; repeated: {string.Join(", ", duplicates)}.",
                nameof(funds));

        var listed = funds.Select(f => f.Isin.Value).ToHashSet(StringComparer.Ordinal);
        var stale = new List<string>();
        await foreach (var row in _table
                           .QueryAsync<AzureRow>(PartitionFilter, select: ["RowKey"], cancellationToken: ct)
                           .ConfigureAwait(false))
        {
            if (!listed.Contains(row.RowKey))
                stale.Add(row.RowKey);
        }

        var actions = funds
            .Select(f => new TableTransactionAction(TableTransactionActionType.UpsertReplace, ToRow(f, checkedAt)))
            .Concat(stale.Select(isin =>
                new TableTransactionAction(TableTransactionActionType.Delete, new AzureRow(Partition, isin), ETag.All)));

        // Azure rejects an empty transaction; Chunk yields none for no actions.
        foreach (var batch in actions.Chunk(TableBatchAsserts.MaxBatchSize))
            await _table.SubmitTransactionAsync(batch, ct).ConfigureAwait(false);

        _logger.Trace("NavSyncSnapshot saved — {0} fund(s), {1} deleted, checked at {2}", funds.Count, stale.Count, checkedAt);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FundNavInfo>> GetLatestNavDatesAsync(CancellationToken ct = default)
    {
        var snapshot = await GetAsync(ct).ConfigureAwait(false);
        return snapshot.Funds;
    }

    // CreateQueryFilter escapes the value, so the key can never change the filter's meaning.
    private static readonly string PartitionFilter = TableClient.CreateQueryFilter($"PartitionKey eq {Partition}");

    private static AzureRow ToRow(FundNavInfo f, DateTimeOffset checkedAt) => new(Partition, f.Isin.Value)
    {
        [NameColumn] = f.Name,
        [CompanyNameColumn] = f.CompanyName,
        [NavDateColumn] = f.NavDate,
        [CheckedAtColumn] = checkedAt,
    };

    private static FundNavInfo FromRow(AzureRow r) => new(
        new Isin(r.RowKey),
        r.GetDateTimeOffset(NavDateColumn)
            ?? throw new InvalidOperationException($"NavSyncSnapshot row '{r.RowKey}' has no {NavDateColumn}."),
        r.GetString(CompanyNameColumn) ?? string.Empty,
        r.GetString(NameColumn) ?? string.Empty);
}
