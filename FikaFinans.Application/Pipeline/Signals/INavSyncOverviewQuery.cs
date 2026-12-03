namespace FikaFinans.Application.Pipeline.Signals;

/// <summary>Reads the NAV Sync overview: every candidate fund, grouped and counted.</summary>
public interface INavSyncOverviewQuery
{
    /// <summary>Reads every candidate fund now. Raises nothing.</summary>
    Task<NavSyncOverview> GetAsync(CancellationToken ct = default);
}
