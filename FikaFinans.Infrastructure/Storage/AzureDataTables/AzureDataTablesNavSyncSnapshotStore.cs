using Azure.Data.Tables;

using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;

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

        // CreateQueryFilter escapes the value, so the key can never change the filter's meaning.
        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {Partition}");
        await foreach (var row in _table.QueryAsync<AzureRow>(filter, cancellationToken: ct).ConfigureAwait(false))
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
    public async Task<IReadOnlyList<FundNavInfo>> GetLatestNavDatesAsync(CancellationToken ct = default)
    {
        var snapshot = await GetAsync(ct).ConfigureAwait(false);
        return snapshot.Funds;
    }

    private static FundNavInfo FromRow(AzureRow r) => new(
        new Isin(r.RowKey),
        r.GetDateTimeOffset(NavDateColumn)
            ?? throw new InvalidOperationException($"NavSyncSnapshot row '{r.RowKey}' has no {NavDateColumn}."),
        r.GetString(CompanyNameColumn) ?? string.Empty,
        r.GetString(NameColumn) ?? string.Empty);
}
