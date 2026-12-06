using Azure.Core;

namespace FikaFinans.Infrastructure.YieldRaccoon;

/// <summary>
/// The credential the YieldRaccoon backend's access tokens come from, registered by the host:
/// <c>DefaultAzureCredential</c> in the Function App (managed identity), the interactive
/// sign-in in WPF. Its own type, so it never clashes with the Foundry <see cref="TokenCredential"/>.
/// </summary>
/// <param name="Credential">Gets and caches the tokens.</param>
public sealed record YieldRaccoonBackendCredential(TokenCredential Credential);
