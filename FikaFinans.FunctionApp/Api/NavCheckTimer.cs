using FikaFinans.Application.Pipeline.Signals;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace FikaFinans.FunctionApp.Api;

/// <summary>
/// The NAV check, on a schedule: the only place the Function App calls YieldRaccoon. It reads
/// every fund's latest NAV date, saves the NAV Sync snapshot the page reads, then publishes the
/// new or changed funds to <c>pipeline-start</c>.
/// </summary>
/// <remarks>
/// Schedule: the <c>NavSync__CheckSchedule</c> app setting, NCRONTAB in UTC, set to a time when
/// YR's F1 backend is already awake (it takes ~60 s to start from idle). A failed check is logged
/// and rethrown, so the run shows as failed in the portal; the last good snapshot stays.
/// See Docs/backend-nav-sync-plan.md §"NAV Sync Snapshot".
/// </remarks>
public sealed class NavCheckTimer
{
    private readonly INavCheckRunner _runner;
    private readonly ILogger<NavCheckTimer> _logger;

    public NavCheckTimer(ILogger<NavCheckTimer> logger, INavCheckRunner runner)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    [Function("NavCheck")]
    public async Task Run(
        [TimerTrigger("%NavSync:CheckSchedule%")] TimerInfo timer,
        CancellationToken ct)
    {
        // Late (e.g. the app was down at the scheduled time) — still worth one check.
        if (timer.IsPastDue)
            _logger.LogWarning("NAV check is running late");

        try
        {
            var signals = await _runner.RunAsync(ct).ConfigureAwait(false);
            _logger.LogInformation("NAV check done: {SignalCount} fund(s) sent to the pipeline", signals.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The host is shutting down — let it see the cancellation.
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "NAV check failed; the last NAV Sync snapshot is kept");
            throw;
        }
    }
}
