namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// Saves and reads the <see cref="NavSyncSnapshot"/>, the table <c>NavSyncSnapshot</c>.
/// The NAV check timer writes it; the NAV Sync page reads it, together with its
/// <see cref="NavSyncSnapshot.CheckedAt"/>.
/// </summary>
/// <remarks>
/// The Azure implementation is also the Function App's <see cref="ILatestNavProvider"/>, so
/// change detection reads the saved copy instead of calling YieldRaccoon. Library code:
/// implementations should use <c>ConfigureAwait(false)</c> and honour cancellation at IO
/// boundaries.
/// </remarks>
public interface INavSyncSnapshotStore
{
    /// <summary>Read the last saved snapshot.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The snapshot, or <see cref="NavSyncSnapshot.Empty"/> when no check has saved one.</returns>
    Task<NavSyncSnapshot> GetAsync(CancellationToken ct = default);
}
