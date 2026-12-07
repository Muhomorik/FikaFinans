using NLog;

namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// One NAV check, the work of the Function App's timer: read every fund's latest NAV date from
/// YieldRaccoon, save it as the <see cref="NavSyncSnapshot"/>, then detect and publish the new
/// or changed funds.
/// </summary>
/// <remarks>
/// The only place the Function App calls YR: its backend pauses on F1 and takes about 60 s to
/// wake, so the timer runs while YR is already up and everything else reads the snapshot. The
/// detector reads that snapshot too, which is why it runs only after the save.
/// <para>
/// A YR failure propagates (the timer run shows as failed) and an empty read is skipped; either
/// way the last good snapshot stays and nothing is published. See
/// Docs/backend-nav-sync-plan.md §"NAV Sync Snapshot". Library code: awaits with
/// <c>ConfigureAwait(false)</c>.
/// </para>
/// </remarks>
public sealed class NavCheckRunner
{
    private readonly ILatestNavProvider _yieldRaccoon;
    private readonly INavSyncSnapshotStore _snapshot;
    private readonly INavChangeDetector _detector;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    /// <param name="yieldRaccoon">Reads YR itself, never the snapshot.</param>
    /// <param name="snapshot">Where this check's read is saved.</param>
    /// <param name="detector">Detects against the saved snapshot and publishes.</param>
    /// <param name="clock">Stamps the snapshot's check time.</param>
    /// <param name="logger">Run summary and the empty-read warning.</param>
    public NavCheckRunner(
        ILatestNavProvider yieldRaccoon,
        INavSyncSnapshotStore snapshot,
        INavChangeDetector detector,
        TimeProvider clock,
        ILogger logger)
    {
        _yieldRaccoon = yieldRaccoon ?? throw new ArgumentNullException(nameof(yieldRaccoon));
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _detector = detector ?? throw new ArgumentNullException(nameof(detector));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Run one check.</summary>
    /// <param name="ct">Cancels the read, the save and the publish.</param>
    /// <returns>The signals published; empty when nothing changed or YR listed no funds.</returns>
    public async Task<IReadOnlyList<NavChangeSignal>> RunAsync(CancellationToken ct = default)
    {
        var funds = await _yieldRaccoon.GetLatestNavDatesAsync(ct).ConfigureAwait(false);

        // Empty means "not configured" or a broken read, not "every fund is gone": keep the
        // last good snapshot rather than wiping it.
        if (funds.Count == 0)
        {
            _logger.Warn("NAV check: YieldRaccoon listed no funds — snapshot kept, nothing published");
            return Array.Empty<NavChangeSignal>();
        }

        var checkedAt = _clock.GetUtcNow();
        await _snapshot.SaveAsync(funds, checkedAt, ct).ConfigureAwait(false);

        var signals = await _detector.DetectAndPublishAsync(ct).ConfigureAwait(false);

        _logger.Info(
            "NAV check at {CheckedAt:O}: {Funds} fund(s) saved, {Signals} signal(s) published",
            checkedAt, funds.Count, signals.Count);

        return signals;
    }
}
