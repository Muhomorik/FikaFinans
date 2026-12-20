using System.Diagnostics;

namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// Which YieldRaccoon source this host reads NAV data from, and whether it is configured —
/// for status lines and logs, so presentation never needs the host's source enum.
/// </summary>
/// <param name="Name">Display name of the source, e.g. "YieldRaccoon DB".</param>
/// <param name="Location">Where it reads from (DB path or base URL); empty when not configured.</param>
/// <param name="IsConfigured">Whether the source has what it needs to read anything.</param>
[DebuggerDisplay("{Name,nq} configured={IsConfigured} @ {Location,nq}")]
public sealed record NavSourceInfo(string Name, string Location, bool IsConfigured);
