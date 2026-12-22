namespace AIDataAnalyst.Application.Models.Statistics;

/// <summary>Frequency profile for a categorical column.</summary>
public sealed class CategoricalStatistics
{
    public int UniqueCount { get; init; }

    /// <summary>Most frequent values, descending by count and capped by the profiler options.</summary>
    public IReadOnlyList<CategoryFrequency> TopValues { get; init; } = Array.Empty<CategoryFrequency>();

    /// <summary>Single most frequent value, or <c>null</c> when the column is entirely missing.</summary>
    public string? Mode { get; init; }

    public int ModeCount { get; init; }

    /// <summary>
    /// Shannon entropy normalised to 0..1. Near 0 means one value dominates; near 1 means the
    /// values are evenly spread. Used to flag constant and near-constant columns.
    /// </summary>
    public double NormalisedEntropy { get; init; }
}
