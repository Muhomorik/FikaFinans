namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// Saves and reads the <see cref="NavSyncSnapshot"/>, the table <c>NavSyncSnapshot</c>.
/// The NAV check timer writes it; the NAV Sync page reads it, together with its
/// <see cref="NavSyncSnapshot.CheckedAt"/>.
/// </summary>
/// <remarks>
/// Also an <see cref="ILatestNavProvider"/> over the saved funds, so the Function App's change
/// detection reads the saved copy instead of calling YieldRaccoon. Library code:
/// implementations should use <c>ConfigureAwait(false)</c> and honour cancellation at IO
/// boundaries.
/// </remarks>
public interface INavSyncSnapshotStore : ILatestNavProvider
{
    /// <summary>Read the last saved snapshot.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The snapshot, or <see cref="NavSyncSnapshot.Empty"/> when no check has saved one.</returns>
    Task<NavSyncSnapshot> GetAsync(CancellationToken ct = default);

    /// <summary>
    /// Replace the snapshot with one check's result: every fund in <paramref name="funds"/> is
    /// written with <paramref name="checkedAt"/>; a saved fund not in the list is deleted.
    /// </summary>
    /// <param name="funds">Every fund YR listed, one per ISIN. Saved exactly as given; an empty
    /// list empties the snapshot, so the caller decides whether an empty read is worth saving.</param>
    /// <param name="checkedAt">When YR was read; stamped on every row.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <exception cref="ArgumentException">An ISIN appears more than once; nothing is written.</exception>
    Task SaveAsync(IReadOnlyList<FundNavInfo> funds, DateTimeOffset checkedAt, CancellationToken ct = default);
}
