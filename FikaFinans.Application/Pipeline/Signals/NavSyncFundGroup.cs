namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// Which of the NAV Sync overview's three groups a fund falls in, from its
/// <see cref="NavSyncStatusKind"/>. The same rule for every host.
/// </summary>
public enum NavSyncFundGroup
{
    /// <summary>New or Changed: a Raise sends a signal for it.</summary>
    WillRaise,

    /// <summary>Processing: a run is in flight for it.</summary>
    InRun,

    /// <summary>Up to date: nothing to raise.</summary>
    UpToDate,
}
