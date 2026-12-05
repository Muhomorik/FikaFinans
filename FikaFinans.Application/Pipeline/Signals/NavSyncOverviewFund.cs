using System.Diagnostics;

using FikaFinans.Domain.Identifiers;

namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>One fund in a <see cref="NavSyncOverview"/>: the detector's row plus its group.</summary>
[DebuggerDisplay("{Isin.Value,nq} {Kind} → {Group}")]
public sealed record NavSyncOverviewFund(
    Isin Isin,
    string Name,
    string CompanyName,
    DateTimeOffset LatestNavDate,
    DateTimeOffset? LastProcessedNavDate,
    NavSyncStatusKind Kind,
    NavSyncFundGroup Group,
    IReadOnlyList<NavSyncStepState>? Steps = null)
{
    /// <summary>The fund for a detector row, grouped by its kind.</summary>
    public static NavSyncOverviewFund From(NavSyncStatusRow row) =>
        new(row.Isin, row.Name, row.CompanyName, row.LatestNavDate, row.LastProcessedNavDate, row.Kind, GroupOf(row.Kind), row.Steps);

    /// <summary>New and Changed will raise, Processing is in a run, Up to date is done.</summary>
    public static NavSyncFundGroup GroupOf(NavSyncStatusKind kind) => kind switch
    {
        NavSyncStatusKind.New or NavSyncStatusKind.Changed => NavSyncFundGroup.WillRaise,
        NavSyncStatusKind.Processing => NavSyncFundGroup.InRun,
        NavSyncStatusKind.UpToDate => NavSyncFundGroup.UpToDate,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown NAV Sync status."),
    };
}
