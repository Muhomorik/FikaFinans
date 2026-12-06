using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Identity;
using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.Domain.Identifiers;
using FikaFinans.Infrastructure.YieldRaccoon;

using NLog;

namespace FikaFinans.Infrastructure.Pipeline.Signals;

/// <summary>
/// <see cref="ILatestNavProvider"/> that reads the latest NAV date per fund from the YieldRaccoon
/// backend: one <c>GET {BaseUrl}/api/fund-nav/latest</c> call for every fund.
/// </summary>
/// <remarks>
/// The <see cref="HttpClient"/> it gets already adds the Entra access token
/// (<see cref="BearerTokenHandler"/>). The company filter is applied by the caller, so the
/// request has no query string. Library code: awaits with <c>ConfigureAwait(false)</c> and
/// honours cancellation at IO boundaries.
/// </remarks>
public sealed class YieldRaccoonBackendNavProvider : ILatestNavProvider
{
    private const string LatestNavPath = "api/fund-nav/latest";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ILogger _logger;
    private readonly YieldRaccoonBackendOptions _options;
    private readonly HttpClient _http;

    public YieldRaccoonBackendNavProvider(ILogger logger, YieldRaccoonBackendOptions options, HttpClient http)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _http = http ?? throw new ArgumentNullException(nameof(http));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FundNavInfo>> GetLatestNavDatesAsync(CancellationToken ct = default)
    {
        // No base URL yet (Settings not filled in) → no funds, like the SQLite reader with no path.
        if (string.IsNullOrWhiteSpace(_options.BaseUrl))
        {
            _logger.Trace("YR backend NAV read skipped — no base URL configured");
            return Array.Empty<FundNavInfo>();
        }

        var baseUrl = _options.BaseUrl.Trim().TrimEnd('/');
        var uri = new Uri($"{baseUrl}/{LatestNavPath}");
        var stopwatch = Stopwatch.StartNew();
        _logger.Trace("YR backend NAV read starting — {0}", uri);

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(uri, ct).ConfigureAwait(false);
        }
        catch (AuthenticationRequiredException ex)
        {
            // Background reads never open a browser; the user signs in from Settings.
            throw new InvalidOperationException(
                "Not signed in to the YieldRaccoon backend. Sign in on Settings → NAV Sync.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(ErrorMessage(response.StatusCode, baseUrl), null, response.StatusCode);

            var body = await response.Content
                .ReadFromJsonAsync<LatestNavResponseDto>(Json, ct)
                .ConfigureAwait(false);

            var results = (body?.Funds ?? [])
                .Select(f => new FundNavInfo(
                    new Isin(f.Isin),
                    new DateTimeOffset(f.NavDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                    f.CompanyName ?? string.Empty,
                    f.Name ?? string.Empty))
                .ToList();

            _logger.Trace("YR backend NAV read done — {0} fund(s), {1} ms", results.Count, stopwatch.ElapsedMilliseconds);
            return results;
        }
    }

    private static string ErrorMessage(HttpStatusCode status, string baseUrl)
    {
        var hint = status switch
        {
            HttpStatusCode.Unauthorized =>
                "not signed in, or the token was rejected (check tenant and API client ID, and that Entra is configured on the backend)",
            HttpStatusCode.Forbidden => "signed in, but the caller lacks the Funds.Read role",
            HttpStatusCode.ServiceUnavailable => "the backend's fund database is not configured",
            _ => "the backend failed to read the funds",
        };
        return $"YieldRaccoon backend at {baseUrl} returned {(int)status} {status}: {hint}.";
    }
}
