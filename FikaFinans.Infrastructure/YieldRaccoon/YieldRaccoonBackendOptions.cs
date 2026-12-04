using System.Diagnostics;

namespace FikaFinans.Infrastructure.YieldRaccoon;

/// <summary>
/// Construction-time configuration for reading the YieldRaccoon backend's HTTP API — what
/// the provider for <c>YieldRaccoonSource.Backend</c> needs, and nothing else. Built from
/// <c>YieldRaccoonSettings.Backend</c> at DI composition.
/// </summary>
[DebuggerDisplay("BaseUrl = {BaseUrl,nq}")]
public sealed record YieldRaccoonBackendOptions
{
    /// <summary>The backend's base URL. Empty → not configured.</summary>
    public string BaseUrl { get; init; } = string.Empty;

    /// <summary>The backend's API key. Empty when the backend needs none.</summary>
    public string ApiKey { get; init; } = string.Empty;
}
