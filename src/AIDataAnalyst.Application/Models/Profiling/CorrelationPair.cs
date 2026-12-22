namespace AIDataAnalyst.Application.Models.Profiling;

/// <summary>A single pairwise correlation, with a plain-language strength label.</summary>
public sealed class CorrelationPair
{
    public string ColumnA { get; init; } = string.Empty;

    public string ColumnB { get; init; } = string.Empty;

    /// <summary>Pearson product-moment correlation coefficient, -1..1.</summary>
    public double Coefficient { get; init; }

    /// <summary>Rows where both columns had a usable numeric value.</summary>
    public int SampleSize { get; init; }

    /// <summary>One of: negligible, weak, moderate, strong, very strong.</summary>
    public string Strength { get; init; } = "negligible";

    public string Direction => Coefficient >= 0 ? "positive" : "negative";
}
