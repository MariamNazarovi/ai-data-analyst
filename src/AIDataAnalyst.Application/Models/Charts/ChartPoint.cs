namespace AIDataAnalyst.Application.Models.Charts;

/// <summary>
/// One datum in a chart. Which fields are populated depends on the chart type: categorical charts
/// use <see cref="Label"/> and <see cref="Y"/>, scatter plots use <see cref="X"/> and <see cref="Y"/>.
/// </summary>
public sealed class ChartPoint
{
    public string? Label { get; init; }

    public double? X { get; init; }

    public double? Y { get; init; }

    /// <summary>Series name for multi-series charts, or <c>null</c> for single-series charts.</summary>
    public string? Series { get; init; }
}
