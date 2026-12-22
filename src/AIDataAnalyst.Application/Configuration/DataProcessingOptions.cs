namespace AIDataAnalyst.Application.Configuration;

/// <summary>
/// Bounds for parsing and profiling. Every one of these caps something that would otherwise grow
/// with the size of the upload, which is what keeps memory and response sizes predictable.
/// </summary>
public sealed class DataProcessingOptions
{
    public const string SectionName = "DataProcessing";

    /// <summary>Rows read into memory for profiling. Beyond this the dataset is marked truncated.</summary>
    public int MaxRows { get; set; } = 500_000;

    /// <summary>Columns read. Very wide files are cut off rather than rejected.</summary>
    public int MaxColumns { get; set; } = 200;

    /// <summary>Rows examined when inferring a column type. Sampling keeps inference O(1) in file size.</summary>
    public int TypeInferenceSampleSize { get; set; } = 2_000;

    /// <summary>Sample rows stored with the profile and shown in the report.</summary>
    public int SampleRowCount { get; set; } = 20;

    /// <summary>Most frequent values retained per categorical column.</summary>
    public int TopCategoryCount { get; set; } = 15;

    public int HistogramBinCount { get; set; } = 20;

    /// <summary>Example outlier values kept per column, for display.</summary>
    public int MaxOutlierExamples { get; set; } = 10;

    /// <summary>Absolute z-score at or above which a value is reported as an outlier.</summary>
    public double ZScoreThreshold { get; set; } = 3d;

    /// <summary>Multiplier on the interquartile range that sets the outlier fences.</summary>
    public double IqrMultiplier { get; set; } = 1.5d;

    /// <summary>A text column with at most this many distinct values is treated as categorical.</summary>
    public int MaxCategoricalUniqueValues { get; set; } = 50;

    /// <summary>
    /// A text column whose distinct-value ratio is at or above this is treated as an identifier or
    /// free text rather than a category, however few rows there are.
    /// </summary>
    public double IdentifierUniqueRatio { get; set; } = 0.95d;

    /// <summary>Numeric columns included in the correlation matrix, to keep it renderable.</summary>
    public int MaxCorrelationColumns { get; set; } = 25;

    /// <summary>Points sampled into a scatter plot.</summary>
    public int MaxScatterPoints { get; set; } = 1_500;

    /// <summary>Charts returned for a dataset.</summary>
    public int MaxRecommendedCharts { get; set; } = 12;

    /// <summary>
    /// Strings treated as missing, in addition to empty and whitespace-only values. Matched
    /// case-insensitively after trimming.
    /// </summary>
    public string[] MissingValueTokens { get; set; } =
    {
        "na", "n/a", "#n/a", "null", "nil", "none", "nan", "-", "--", "?", "unknown", "missing"
    };
}
