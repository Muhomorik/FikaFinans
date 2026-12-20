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

    /// <summary>
    /// The Entra scope to request a token for, e.g. <c>api://&lt;api-client-id&gt;/.default</c>.
    /// Empty → the API client ID is not set.
    /// </summary>
    public string Scope { get; init; } = string.Empty;
}
