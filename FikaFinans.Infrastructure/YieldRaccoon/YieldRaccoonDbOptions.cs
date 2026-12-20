using System.Diagnostics;

namespace FikaFinans.Infrastructure.YieldRaccoon;

/// <summary>
/// Construction-time configuration for reading YieldRaccoon's local database — what the
/// <see cref="Application.Pipeline.Signals.ILatestNavProvider"/> for
/// <c>YieldRaccoonSource.Sqlite</c> and the step-1 fetch providers need, and nothing else.
/// Built from <c>YieldRaccoonSettings.Sqlite</c> at DI composition.
/// </summary>
[DebuggerDisplay("YieldRaccoonDbPath = {YieldRaccoonDbPath,nq}")]
public sealed record YieldRaccoonDbOptions
{
    /// <summary>
    /// Filesystem path to YieldRaccoon's local database, opened <b>read-only</b> to read
    /// fund metadata and the latest NAV date per ISIN. Empty until configured in Settings —
    /// the providers then return no funds (a no-op), so detection raises nothing.
    /// </summary>
    public string YieldRaccoonDbPath { get; init; } = string.Empty;
}
