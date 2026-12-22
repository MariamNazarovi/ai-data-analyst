namespace AIDataAnalyst.Application.Models.Statistics;

public sealed class TemporalBucket
{
    /// <summary>Bucket start, formatted for display (for example <c>2024-03</c> for monthly data).</summary>
    public string Label { get; init; } = string.Empty;

    public DateTime Start { get; init; }

    public int Count { get; init; }
}
