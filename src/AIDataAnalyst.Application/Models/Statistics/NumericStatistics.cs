namespace AIDataAnalyst.Application.Models.Statistics;

/// <summary>Descriptive statistics for a numeric column, computed over non-missing values only.</summary>
public sealed class NumericStatistics
{
    /// <summary>Number of values that actually parsed as numbers.</summary>
    public int Count { get; init; }

    public double Min { get; init; }

    public double Max { get; init; }

    public double Mean { get; init; }

    public double Median { get; init; }

    /// <summary>Sample standard deviation (n-1 denominator); zero when <see cref="Count"/> is below 2.</summary>
    public double StandardDeviation { get; init; }

    public double Variance { get; init; }

    /// <summary>25th percentile, linear interpolation between order statistics.</summary>
    public double Q1 { get; init; }

    /// <summary>75th percentile, linear interpolation between order statistics.</summary>
    public double Q3 { get; init; }

    public double InterquartileRange => Q3 - Q1;

    public double Sum { get; init; }

    /// <summary>Fisher-Pearson sample skewness; useful for flagging strongly asymmetric columns.</summary>
    public double Skewness { get; init; }

    /// <summary>Coefficient of variation, or <c>null</c> when the mean is zero.</summary>
    public double? CoefficientOfVariation => Math.Abs(Mean) < double.Epsilon
        ? null
        : StandardDeviation / Math.Abs(Mean);

    public IReadOnlyList<HistogramBin> Histogram { get; init; } = Array.Empty<HistogramBin>();
}
