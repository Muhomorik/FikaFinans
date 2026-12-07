namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// When YieldRaccoon's NAV dates, as the overview shows them, were read from YR. Lets the NAV Sync
/// page say how old its data is.
/// </summary>
/// <remarks>
/// Picked per host with what change detection reads: <see cref="LiveNavCheckTime"/> when YR is read
/// with every overview (WPF), <see cref="SnapshotNavCheckTime"/> when the overview reads the NAV
/// check timer's saved copy (Function App).
/// </remarks>
public interface INavCheckTime
{
    /// <summary>When YR was last read, or null when it never was.</summary>
    /// <param name="ct">Cancels the read.</param>
    Task<DateTimeOffset?> GetCheckedAtAsync(CancellationToken ct = default);
}

/// <summary>YR is read live with every overview, so it was checked just now.</summary>
public sealed class LiveNavCheckTime : INavCheckTime
{
    private readonly TimeProvider _clock;

    public LiveNavCheckTime(TimeProvider clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public Task<DateTimeOffset?> GetCheckedAtAsync(CancellationToken ct = default) =>
        Task.FromResult<DateTimeOffset?>(_clock.GetUtcNow());
}

/// <summary>
/// The overview reads the NAV Sync snapshot, so YR was checked when the NAV check timer saved it:
/// the snapshot's <see cref="NavSyncSnapshot.CheckedAt"/>, null before the first check.
/// </summary>
/// <remarks>Library code: awaits with <c>ConfigureAwait(false)</c>.</remarks>
public sealed class SnapshotNavCheckTime : INavCheckTime
{
    private readonly INavSyncSnapshotStore _snapshot;

    public SnapshotNavCheckTime(INavSyncSnapshotStore snapshot)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
    }

    /// <inheritdoc />
    public async Task<DateTimeOffset?> GetCheckedAtAsync(CancellationToken ct = default)
    {
        var snapshot = await _snapshot.GetAsync(ct).ConfigureAwait(false);
        return snapshot.CheckedAt;
    }
}
