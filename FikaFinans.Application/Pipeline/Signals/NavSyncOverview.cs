using System.Diagnostics;

namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// The NAV Sync read model: every candidate fund with its group, and the counts per group.
/// Shared by every host; each converts it to its own shape at its edge.
/// </summary>
/// <param name="ReadAt">When the funds were read.</param>
/// <param name="CompanyFilter">The company filter in force, or null when every company is read.</param>
/// <param name="Funds">One entry per candidate fund, in the detector's order.</param>
/// <param name="NavCheckedAt">When YieldRaccoon was read for these funds: now for a live read, the
/// NAV check timer's time for the saved snapshot, null when no check has run yet.</param>
[DebuggerDisplay("{Total} funds, {WillRaise} will raise")]
public sealed record NavSyncOverview(
    DateTimeOffset ReadAt,
    string? CompanyFilter,
    IReadOnlyList<NavSyncOverviewFund> Funds,
    DateTimeOffset? NavCheckedAt = null)
{
    /// <summary>Every candidate fund.</summary>
    public int Total => Funds.Count;

    /// <summary>Funds a Raise would send a signal for.</summary>
    public int WillRaise => Count(NavSyncFundGroup.WillRaise);

    /// <summary>Funds with a run in flight.</summary>
    public int InRun => Count(NavSyncFundGroup.InRun);

    /// <summary>Funds with nothing to raise.</summary>
    public int UpToDate => Count(NavSyncFundGroup.UpToDate);

    private int Count(NavSyncFundGroup group) => Funds.Count(f => f.Group == group);
}
