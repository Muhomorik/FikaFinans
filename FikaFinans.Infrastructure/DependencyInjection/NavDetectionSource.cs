namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>
/// What NAV change detection (and the NAV Sync overview built on it) reads the latest NAV dates
/// from. Set once per host.
/// </summary>
/// <remarks>
/// Separate from <see cref="YieldRaccoonSource"/>: the Function App still reads YR from its
/// backend, but only in the NAV check timer; detection and the page read the saved snapshot,
/// so they never wait on YR's ~60 s cold start. See Docs/backend-nav-sync-plan.md
/// §"NAV Sync Snapshot".
/// </remarks>
public enum NavDetectionSource
{
    /// <summary>YieldRaccoon itself, through the host's <see cref="YieldRaccoonSource"/>. WPF.</summary>
    YieldRaccoon,

    /// <summary>The NAV check timer's saved copy, the <c>NavSyncSnapshot</c> table. Function App.</summary>
    NavSyncSnapshot,
}
