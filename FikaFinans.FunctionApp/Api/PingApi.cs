using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace FikaFinans.FunctionApp.Api;

/// <summary>
/// Smoke-test endpoint: proves the Function App starts and serves HTTP.
/// </summary>
/// <remarks>
/// <c>GET /api/ping</c> → <c>200 { "status": "ok", "utc": "..." }</c>.
/// Placeholder until real endpoints exist; safe to delete afterwards.
/// </remarks>
public class PingApi
{
    private readonly ILogger<PingApi> _logger;
    private readonly TimeProvider _timeProvider;

    public PingApi(ILogger<PingApi> logger, TimeProvider timeProvider)
    {
        _logger = logger;
        _timeProvider = timeProvider;
    }

    [Function("Ping")]
    public IActionResult Ping(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "ping")] HttpRequest req)
    {
        _logger.LogInformation("Ping received");
        return new OkObjectResult(new { status = "ok", utc = _timeProvider.GetUtcNow() });
    }
}
