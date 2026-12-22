namespace AIDataAnalyst.Application.Models.Profiling;

/// <summary>
/// Outlier counts for a single numeric column under two independent methods.
/// </summary>
/// <remarks>
/// Both are reported because they disagree in useful ways: the z-score test assumes roughly normal
/// data and is dragged around by the very outliers it is looking for, while the IQR fences are
/// robust but flag more points in heavy-tailed distributions. Showing both lets the user judge.
/// </remarks>
public sealed class OutlierSummary
{
    public string ColumnName { get; init; } = string.Empty;

    /// <summary>Number of non-missing values the test was run over.</summary>
    public int EvaluatedCount { get; init; }

    public double LowerFence { get; init; }

    public double UpperFence { get; init; }

    public int IqrOutlierCount { get; init; }

    public double IqrOutlierPercentage { get; init; }

    /// <summary>Absolute z-score above which a value counts as an outlier. Defaults to 3.</summary>
    public double ZScoreThreshold { get; init; } = 3d;

    public int ZScoreOutlierCount { get; init; }

    public double ZScoreOutlierPercentage { get; init; }

    /// <summary>A handful of the most extreme values, for display. Never the full outlier set.</summary>
    public IReadOnlyList<double> ExampleValues { get; init; } = Array.Empty<double>();

    public bool HasOutliers => IqrOutlierCount > 0 || ZScoreOutlierCount > 0;
}
