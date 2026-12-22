namespace AIDataAnalyst.Application.Models.Statistics;

public sealed class BooleanStatistics
{
    public int TrueCount { get; init; }

    public int FalseCount { get; init; }

    /// <summary>Share of non-missing values that are true, 0..100.</summary>
    public double TruePercentage { get; init; }
}
