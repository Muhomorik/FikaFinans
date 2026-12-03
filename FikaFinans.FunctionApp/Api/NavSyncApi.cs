using FikaFinans.Application.Pipeline.Signals;
using FikaFinans.FunctionApp.Dtos.Application;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace FikaFinans.FunctionApp.Api;

/// <summary>
/// NAV Sync overview for the frontend: every fund's latest YieldRaccoon NAV date next to
/// the date the pipeline last finished it, grouped as in the WPF NAV Sync tab.
/// </summary>
/// <remarks>
/// <c>GET /api/nav-sync</c> → <c>200</c> with <see cref="NavSyncOverviewDto"/>, or <c>500</c>
/// when the read fails. Read-only; the shared <see cref="INavSyncOverviewQuery"/> does the work.
/// </remarks>
public sealed class NavSyncApi
{
    private readonly INavSyncOverviewQuery _query;
    private readonly ILogger<NavSyncApi> _logger;

    public NavSyncApi(INavSyncOverviewQuery query, ILogger<NavSyncApi> logger)
    {
        _query = query ?? throw new ArgumentNullException(nameof(query));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    [Function("NavSyncOverview")]
    public async Task<IActionResult> GetOverview(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "nav-sync")] HttpRequest req,
        CancellationToken ct)
    {
        try
        {
            var overview = await _query.GetAsync(ct).ConfigureAwait(false);
            _logger.LogInformation("NAV Sync overview served: {FundCount} fund(s)", overview.Total);
            return new OkObjectResult(NavSyncOverviewDto.FromOverview(overview));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The caller went away — nobody to answer, so let the host see the cancellation.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "NAV Sync overview read failed");
            return new StatusCodeResult(StatusCodes.Status500InternalServerError);
        }
    }
}
