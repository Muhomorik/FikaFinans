using System.Diagnostics;

namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// What the NAV check timer last read from YieldRaccoon: every fund's latest NAV date and the
/// time of the read. Saved so the NAV Sync page and change detection never call YR themselves
/// (YR pauses on F1 and takes about 60 s to wake).
/// </summary>
/// <param name="CheckedAt">When the timer read YR; null until the first successful check.</param>
/// <param name="Funds">One entry per fund YR listed at <paramref name="CheckedAt"/>.</param>
/// <remarks>See Docs/backend-nav-sync-plan.md §"NAV Sync Snapshot".</remarks>
[DebuggerDisplay("{Funds.Count} fund(s) checked at {CheckedAt}")]
public sealed record NavSyncSnapshot(DateTimeOffset? CheckedAt, IReadOnlyList<FundNavInfo> Funds)
{
    /// <summary>No check has run yet: no time, no funds.</summary>
    public static NavSyncSnapshot Empty { get; } = new(null, Array.Empty<FundNavInfo>());
}
