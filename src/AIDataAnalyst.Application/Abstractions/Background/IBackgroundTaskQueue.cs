namespace AIDataAnalyst.Application.Abstractions.Background;

/// <summary>
/// Hands work to the background processor so an upload request can return immediately.
/// </summary>
/// <remarks>
/// Backed by a bounded in-process channel. That is the right size of solution for this application
/// and it keeps the deployment to two containers, but it is deliberately behind an interface: the
/// day the work needs to survive a restart or spread across instances, this is where a real broker
/// gets plugged in without touching the upload path.
/// </remarks>
public interface IBackgroundTaskQueue
{
    /// <summary>
    /// Enqueues work. Blocks only if the queue is full, which back-pressures uploads rather than
    /// letting the queue grow without bound.
    /// </summary>
    ValueTask EnqueueAsync(BackgroundWorkItem workItem, CancellationToken cancellationToken = default);

    /// <summary>Waits for the next item. Completes when the host shuts down.</summary>
    ValueTask<BackgroundWorkItem> DequeueAsync(CancellationToken cancellationToken);

    int PendingCount { get; }
}

/// <summary>
/// A unit of background work. The handler receives a scoped service provider because the queue
/// outlives any single request scope.
/// </summary>
public sealed class BackgroundWorkItem
{
    public required string Name { get; init; }

    /// <summary>Correlates background log entries with the request that enqueued the work.</summary>
    public string? CorrelationId { get; init; }

    public required Func<IServiceProvider, CancellationToken, Task> Handler { get; init; }
}
