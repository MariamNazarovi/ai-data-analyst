namespace AIDataAnalyst.Application.Models.Statistics;

/// <summary>Range and shape of a date or timestamp column.</summary>
public sealed class TemporalStatistics
{
    public DateTime Min { get; init; }

    public DateTime Max { get; init; }

    public int DistinctDays { get; init; }

    public double SpanDays { get; init; }

    /// <summary>Best-guess granularity of the series: <c>day</c>, <c>week</c>, <c>month</c> or <c>year</c>.</summary>
    public string Granularity { get; init; } = "day";

    /// <summary>Row counts per bucket at <see cref="Granularity"/>, in chronological order.</summary>
    public IReadOnlyList<TemporalBucket> Timeline { get; init; } = Array.Empty<TemporalBucket>();
}
