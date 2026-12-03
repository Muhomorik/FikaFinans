using FikaFinans.Application.Pipeline.Signals;

using NLog;

namespace FikaFinans.Infrastructure.Pipeline.Signals;

/// <summary>
/// <see cref="INavSignalPublisher"/> over Azure Queue Storage, for the Function App.
/// <b>Stub</b> — throws until the <c>pipeline-start</c> queue is built
/// (see Docs/backend-nav-sync-plan.md).
/// </summary>
public sealed class QueueStorageNavSignalPublisher : INavSignalPublisher
{
    private readonly ILogger _logger;

    public QueueStorageNavSignalPublisher(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public Task PublishAsync(IReadOnlyList<NavChangeSignal> signals, CancellationToken ct = default)
    {
        _logger.Warn("Queue Storage publisher not built yet — {0} signal(s) dropped", signals?.Count ?? 0);
        throw new NotImplementedException("Queue Storage NAV signal publishing is not built yet.");
    }
}
