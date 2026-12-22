using System.Threading.Channels;
using AIDataAnalyst.Application.Abstractions.Background;

namespace AIDataAnalyst.Infrastructure.Background;

/// <summary>
/// An in-process work queue backed by a bounded channel.
/// </summary>
/// <remarks>
/// <para>
/// Bounded, not unbounded, and that is the whole point. An unbounded queue accepts uploads faster
/// than it can profile them until the process runs out of memory. A bounded one makes the upload
/// endpoint wait once the backlog is full, which turns a memory leak into visible back-pressure —
/// slower uploads, which is the correct failure mode.
/// </para>
/// <para>
/// In-process work does not survive a restart. That is an acceptable trade for this application and
/// an explicit one: it is documented in the README, and the interface it sits behind is the seam
/// where a durable broker would go.
/// </para>
/// </remarks>
public sealed class BackgroundTaskQueue : IBackgroundTaskQueue
{
    private readonly Channel<BackgroundWorkItem> _channel;

    public BackgroundTaskQueue(int capacity = 100)
    {
        var options = new BoundedChannelOptions(capacity)
        {
            // Wait rather than drop: losing an upload silently would be far worse than making the
            // caller wait for room.
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        };

        _channel = Channel.CreateBounded<BackgroundWorkItem>(options);
    }

    public int PendingCount => _channel.Reader.Count;

    public ValueTask EnqueueAsync(BackgroundWorkItem workItem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workItem);

        return _channel.Writer.WriteAsync(workItem, cancellationToken);
    }

    public ValueTask<BackgroundWorkItem> DequeueAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAsync(cancellationToken);
}
