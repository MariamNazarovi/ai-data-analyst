namespace AIDataAnalyst.Application.Models.Profiling;

/// <summary>
/// Pearson correlation between every pair of numeric columns, plus the pairs worth looking at.
/// </summary>
/// <remarks>
/// Correlation is symmetric association, not causation, and Pearson only captures the linear part
/// of a relationship. Both caveats are surfaced to the user rather than buried here.
/// </remarks>
public sealed class CorrelationMatrix
{
    public IReadOnlyList<string> Columns { get; init; } = Array.Empty<string>();

    /// <summary>Row-major square matrix; <c>Values[i][j]</c> correlates <c>Columns[i]</c> with <c>Columns[j]</c>.</summary>
    public IReadOnlyList<IReadOnlyList<double>> Values { get; init; } = Array.Empty<IReadOnlyList<double>>();

    public IReadOnlyList<CorrelationPair> StrongestPositive { get; init; } = Array.Empty<CorrelationPair>();

    public IReadOnlyList<CorrelationPair> StrongestNegative { get; init; } = Array.Empty<CorrelationPair>();

    /// <summary>All distinct pairs, sorted by absolute strength.</summary>
    public IReadOnlyList<CorrelationPair> AllPairs { get; init; } = Array.Empty<CorrelationPair>();

    public bool IsEmpty => Columns.Count < 2;

    public static CorrelationMatrix Empty() => new();
}
