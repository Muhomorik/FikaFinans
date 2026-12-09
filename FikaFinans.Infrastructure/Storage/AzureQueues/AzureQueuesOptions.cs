using System.Diagnostics;

namespace FikaFinans.Infrastructure.Storage.AzureQueues;

/// <summary>
/// Construction-time configuration for the pipeline queues: the queue service endpoint, and
/// nothing else. Access is keyless (<c>DefaultAzureCredential</c>), so no key or connection
/// string ever lives here. Bound from the <c>PipelineQueues</c> section by the Function App:
/// <c>PipelineQueues__queueServiceUri</c> is also the keyless connection a Functions queue
/// trigger reads with <c>Connection = "PipelineQueues"</c>, so one setting serves both sides.
/// </summary>
[DebuggerDisplay("QueueServiceUri = {QueueServiceUri}")]
public sealed record AzureQueuesOptions
{
    /// <summary>
    /// The queue service endpoint, <c>https://&lt;account&gt;.queue.core.windows.net</c>.
    /// Null → not configured.
    /// </summary>
    public Uri? QueueServiceUri { get; init; }
}
