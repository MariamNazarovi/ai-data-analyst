namespace AIDataAnalyst.Application.Models.Charts;

/// <summary>Matrix payload for a heatmap, used for the correlation grid.</summary>
public sealed class HeatmapData
{
    public IReadOnlyList<string> XLabels { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> YLabels { get; init; } = Array.Empty<string>();

    /// <summary>Row-major values indexed as <c>Values[y][x]</c>.</summary>
    public IReadOnlyList<IReadOnlyList<double>> Values { get; init; } = Array.Empty<IReadOnlyList<double>>();

    public double MinValue { get; init; } = -1;

    public double MaxValue { get; init; } = 1;
}
