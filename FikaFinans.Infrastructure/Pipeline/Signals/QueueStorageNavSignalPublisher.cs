using System.Text.Json;

using Azure.Storage.Queues;

using FikaFinans.Application.Pipeline.Signals;

using NLog;

namespace FikaFinans.Infrastructure.Pipeline.Signals;

/// <summary>
/// <see cref="INavSignalPublisher"/> over Azure Queue Storage, for the Function App: one
/// <see cref="NavChangeMessage"/> per fund on <see cref="QueueName"/>.
/// </summary>
/// <remarks>
/// Messages go out <b>Base64-encoded</b>, because the Functions queue trigger decodes Base64 by
/// default (host.json <c>messageEncoding</c>). The publisher encodes them itself, so give it a
/// <see cref="QueueClient"/> with the default encoding (none); a Base64 client would encode twice.
/// The queue is made by hand in the portal; a missing queue fails the publish.
/// </remarks>
public sealed class QueueStorageNavSignalPublisher : INavSignalPublisher
{
    /// <summary>The front door: Step 1's queue.</summary>
    public const string QueueName = "pipeline-start";

    private readonly QueueClient _queue;
    private readonly ILogger _logger;

    public QueueStorageNavSignalPublisher(QueueClient queue, ILogger logger)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task PublishAsync(IReadOnlyList<NavChangeSignal> signals, CancellationToken ct = default)
    {
        if (signals is null || signals.Count == 0)
            return;

        // One at a time: a handful of funds a day, and a failure stops at the fund that failed.
        foreach (var signal in signals)
            await _queue.SendMessageAsync(Encode(signal), ct).ConfigureAwait(false);

        _logger.Info("Sent {0} NAV change message(s) to {1}", signals.Count, _queue.Name);
    }

    private static string Encode(NavChangeSignal signal)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(NavChangeMessage.From(signal), NavChangeMessage.Json);
        return Convert.ToBase64String(json);
    }
}
