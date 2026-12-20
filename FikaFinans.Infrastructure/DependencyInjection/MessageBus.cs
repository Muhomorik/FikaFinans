namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>How pipeline signals travel between steps. Set once per host.</summary>
public enum MessageBus
{
    /// <summary>In-process Rx.NET stream. WPF.</summary>
    Rx,

    /// <summary>Azure Queue Storage, one queue per step boundary. Function App.</summary>
    QueueStorage,
}
