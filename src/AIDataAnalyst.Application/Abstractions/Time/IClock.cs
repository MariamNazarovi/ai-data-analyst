namespace AIDataAnalyst.Application.Abstractions.Time;

/// <summary>
/// The current time, injected rather than read from <see cref="DateTimeOffset.UtcNow"/> directly,
/// so time-dependent behaviour can be tested without waiting for it.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>The production clock.</summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
