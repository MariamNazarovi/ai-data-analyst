namespace AIDataAnalyst.Application.Models.Statistics;

/// <summary>One bucket of a distribution, half-open as <c>[LowerBound, UpperBound)</c> except for the last.</summary>
public sealed class HistogramBin
{
    public double LowerBound { get; init; }

    public double UpperBound { get; init; }

    public int Count { get; init; }

    /// <summary>Pre-formatted axis label so the frontend does not have to guess a number format.</summary>
    public string Label { get; init; } = string.Empty;
}
