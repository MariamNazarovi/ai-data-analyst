using AIDataAnalyst.Application.Models.Statistics;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Models.Profiling;

/// <summary>
/// Everything the profiler learned about one column. Exactly one of the statistics blocks is
/// populated, chosen by <see cref="Role"/>.
/// </summary>
public sealed class ColumnProfile
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Identifier-safe name of this column in the analytical SQLite table.</summary>
    public string SqlName { get; init; } = string.Empty;

    public int OrdinalPosition { get; init; }

    public ColumnDataType DataType { get; init; }

    public ColumnRole Role { get; init; }

    public int TotalCount { get; init; }

    public int MissingCount { get; init; }

    public double MissingPercentage { get; init; }

    public int UniqueCount { get; init; }

    /// <summary>Unique values as a share of non-missing values, 0..100.</summary>
    public double UniquePercentage { get; init; }

    /// <summary>
    /// Values that could not be parsed as <see cref="DataType"/> even though the column as a whole
    /// was classified that way. A non-zero count is a data-quality signal.
    /// </summary>
    public int UnparseableCount { get; init; }

    /// <summary>A few raw sample values, for the schema view.</summary>
    public IReadOnlyList<string> SampleValues { get; init; } = Array.Empty<string>();

    public NumericStatistics? Numeric { get; init; }

    public CategoricalStatistics? Categorical { get; init; }

    public TemporalStatistics? Temporal { get; init; }

    public BooleanStatistics? Boolean { get; init; }

    public OutlierSummary? Outliers { get; init; }

    public bool IsNumeric => Role == ColumnRole.Numeric;

    public bool IsCategorical => Role == ColumnRole.Categorical || Role == ColumnRole.Boolean;

    public bool IsTemporal => Role == ColumnRole.Temporal;
}
