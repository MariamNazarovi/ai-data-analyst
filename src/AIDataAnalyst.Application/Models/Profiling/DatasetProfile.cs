namespace AIDataAnalyst.Application.Models.Profiling;

/// <summary>
/// The complete deterministic profile of a dataset. Computed once after upload, persisted as JSON,
/// and used as the single source of truth for the dashboard, the charts, the report and the
/// bounded summary handed to the language model.
/// </summary>
public sealed class DatasetProfile
{
    public int RowCount { get; init; }

    public int ColumnCount { get; init; }

    /// <summary>True when the source file exceeded the configured row limit and was cut short.</summary>
    public bool Truncated { get; init; }

    public int TotalCells => RowCount * ColumnCount;

    public int MissingCells { get; init; }

    public double MissingPercentage { get; init; }

    public int DuplicateRowCount { get; init; }

    public double DuplicateRowPercentage { get; init; }

    public int NumericColumnCount { get; init; }

    public int CategoricalColumnCount { get; init; }

    public int TemporalColumnCount { get; init; }

    public int BooleanColumnCount { get; init; }

    public int TextColumnCount { get; init; }

    public int IdentifierColumnCount { get; init; }

    /// <summary>Columns in source order.</summary>
    public IReadOnlyList<ColumnProfile> Columns { get; init; } = Array.Empty<ColumnProfile>();

    public CorrelationMatrix Correlations { get; init; } = CorrelationMatrix.Empty();

    public IReadOnlyList<DataQualityIssue> QualityIssues { get; init; } = Array.Empty<DataQualityIssue>();

    /// <summary>Per-column outlier summaries, numeric columns only.</summary>
    public IReadOnlyList<OutlierSummary> Outliers { get; init; } = Array.Empty<OutlierSummary>();

    /// <summary>
    /// A small sample of rows kept with the profile so the report and the model summary do not have
    /// to re-read the source file.
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string?>> SampleRows { get; init; }
        = Array.Empty<IReadOnlyDictionary<string, string?>>();

    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;

    public long ProfilingDurationMs { get; init; }

    /// <summary>
    /// Overall quality score, 0..100. A blunt but useful single number: it penalises missing cells,
    /// duplicate rows and columns flagged with warnings or worse.
    /// </summary>
    public double QualityScore { get; init; }
}
