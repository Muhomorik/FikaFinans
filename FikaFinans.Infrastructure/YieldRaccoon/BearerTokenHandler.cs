using System.Net.Http.Headers;
using Azure.Core;

namespace FikaFinans.Infrastructure.YieldRaccoon;

/// <summary>
/// Adds a Microsoft Entra ID access token (<c>Authorization: Bearer …</c>) to every request to
/// the YieldRaccoon backend. The token comes from <see cref="TokenCredential"/> for
/// <see cref="YieldRaccoonBackendOptions.Scope"/>; the credential caches and refreshes it.
/// </summary>
/// <remarks>Never logs or stores the token.</remarks>
public sealed class BearerTokenHandler : DelegatingHandler
{
    private readonly TokenCredential _credential;
    private readonly YieldRaccoonBackendOptions _options;

    public BearerTokenHandler(TokenCredential credential, YieldRaccoonBackendOptions options)
    {
        _credential = credential ?? throw new ArgumentNullException(nameof(credential));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Scope))
            throw new InvalidOperationException(
                "YieldRaccoon backend API client ID is not set, so no access token can be requested.");

        var token = await _credential
            .GetTokenAsync(new TokenRequestContext([_options.Scope]), cancellationToken)
            .ConfigureAwait(false);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
