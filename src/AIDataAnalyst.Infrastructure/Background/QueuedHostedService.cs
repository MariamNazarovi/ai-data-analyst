using System.Diagnostics;
using AIDataAnalyst.Application.Abstractions.Background;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AIDataAnalyst.Infrastructure.Background;

/// <summary>
/// Runs queued work items one at a time for the lifetime of the host.
/// </summary>
/// <remarks>
/// <para>
/// The loop never lets an exception escape. An unhandled exception in a
/// <see cref="BackgroundService"/> stops the service silently — the host keeps serving requests
/// while nothing is being processed, which is among the harder production faults to notice. Every
/// item is therefore wrapped, and a failing item is logged and abandoned rather than taking the
/// worker with it.
/// </para>
/// <para>
/// Serial by design. Dataset profiling is CPU- and memory-bound, so running several at once on a
/// small container makes each one slower and risks exhausting memory. If throughput ever mattered,
/// the fix would be more worker instances rather than more concurrency inside one.
/// </para>
/// </remarks>
public sealed class QueuedHostedService : BackgroundService
{
    private readonly IBackgroundTaskQueue _queue;
    private readonly IServiceProvider _services;
    private readonly ILogger<QueuedHostedService> _logger;

    public QueuedHostedService(
        IBackgroundTaskQueue queue,
        IServiceProvider services,
        ILogger<QueuedHostedService> logger)
    {
        _queue = queue;
        _services = services;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Background processing worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            BackgroundWorkItem workItem;

            try
            {
                workItem = await _queue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            await ExecuteWorkItemAsync(workItem, stoppingToken);
        }

        _logger.LogInformation(
            "Background processing worker stopping with {PendingCount} item(s) still queued.",
            _queue.PendingCount);
    }

    private async Task ExecuteWorkItemAsync(BackgroundWorkItem workItem, CancellationToken stoppingToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            await workItem.Handler(_services, stoppingToken);

            stopwatch.Stop();

            _logger.LogInformation(
                "Background work item {WorkItemName} completed in {ElapsedMs}ms.",
                workItem.Name,
                stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Background work item {WorkItemName} was cancelled during shutdown.",
                workItem.Name);
        }
        catch (Exception ex)
        {
            // The handler is expected to record its own failure; this is the backstop that keeps
            // the worker alive when it could not.
            stopwatch.Stop();

            _logger.LogError(
                ex,
                "Background work item {WorkItemName} failed after {ElapsedMs}ms.",
                workItem.Name,
                stopwatch.ElapsedMilliseconds);
        }
    }
}
