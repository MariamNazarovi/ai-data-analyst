namespace AIDataAnalyst.Application.Models.Statistics;

public sealed class CategoryFrequency
{
    public string Value { get; init; } = string.Empty;

    public int Count { get; init; }

    /// <summary>Share of non-missing values in the column, 0..100.</summary>
    public double Percentage { get; init; }
}
