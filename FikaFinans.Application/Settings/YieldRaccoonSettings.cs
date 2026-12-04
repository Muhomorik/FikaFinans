using System.Diagnostics;

namespace FikaFinans.Application.Settings;

/// <summary>
/// Where YieldRaccoon fund and NAV data is read from: one section per source.
/// The host picks the source; only that source's provider reads its section.
/// Knows nothing about filtering — that is <see cref="NavSyncSettings"/>.
/// Every section defaults to empty, which means "not configured".
/// </summary>
public sealed record YieldRaccoonSettings
{
    /// <summary>YieldRaccoon's local SQLite database (the WPF source).</summary>
    public YieldRaccoonDbSettings Sqlite { get; init; } = new();

    /// <summary>The YieldRaccoon backend's HTTP API (the Function App source).</summary>
    public YieldRaccoonBackendSettings Backend { get; init; } = new();
}

/// <summary>Configuration for reading YieldRaccoon's local SQLite database.</summary>
[DebuggerDisplay("YieldRaccoonDbPath = {YieldRaccoonDbPath,nq}")]
public sealed record YieldRaccoonDbSettings
{
    /// <summary>
    /// Path to YieldRaccoon's database, opened read-only. Empty → not configured:
    /// the providers return no funds.
    /// </summary>
    public string YieldRaccoonDbPath { get; init; } = string.Empty;
}

/// <summary>Configuration for reading the YieldRaccoon backend's HTTP API.</summary>
[DebuggerDisplay("BaseUrl = {BaseUrl,nq}")]
public sealed record YieldRaccoonBackendSettings
{
    /// <summary>The backend's base URL. Empty → not configured.</summary>
    public string BaseUrl { get; init; } = string.Empty;

    /// <summary>The backend's API key. Empty when the backend needs none.</summary>
    public string ApiKey { get; init; } = string.Empty;
}
