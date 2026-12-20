namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>Where YieldRaccoon fund and NAV data is read from. Set once per host.</summary>
public enum YieldRaccoonSource
{
    /// <summary>YieldRaccoon's SQLite DB file, at the path in Settings. WPF.</summary>
    Sqlite,

    /// <summary>The YieldRaccoon backend's HTTP API. Function App.</summary>
    Backend,
}
