namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>
/// One NAV check: read YieldRaccoon, save the <see cref="NavSyncSnapshot"/>, then detect and
/// publish. The Function App's NAV check timer runs it; <see cref="NavCheckRunner"/> does the work.
/// </summary>
public interface INavCheckRunner
{
    /// <summary>Run one check.</summary>
    /// <param name="ct">Cancels the read, the save and the publish.</param>
    /// <returns>The signals published; empty when nothing changed or YR listed no funds.</returns>
    Task<IReadOnlyList<NavChangeSignal>> RunAsync(CancellationToken ct = default);
}
