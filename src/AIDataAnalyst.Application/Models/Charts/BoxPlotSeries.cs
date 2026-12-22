namespace AIDataAnalyst.Application.Models.Charts;

/// <summary>Five-number summary for one box in a box plot, plus a bounded list of outlier points.</summary>
public sealed class BoxPlotSeries
{
    public string Label { get; init; } = string.Empty;

    /// <summary>Smallest value still inside the lower fence.</summary>
    public double Minimum { get; init; }

    public double Q1 { get; init; }

    public double Median { get; init; }

    public double Q3 { get; init; }

    /// <summary>Largest value still inside the upper fence.</summary>
    public double Maximum { get; init; }

    public IReadOnlyList<double> Outliers { get; init; } = Array.Empty<double>();

    public int Count { get; init; }
}
