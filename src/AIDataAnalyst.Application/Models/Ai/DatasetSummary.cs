namespace AIDataAnalyst.Application.Models.Ai;

/// <summary>
/// The bounded description of a dataset that is allowed to leave the process and reach a language
/// model.
/// </summary>
/// <remarks>
/// This type exists to make one rule enforceable in code rather than by convention: the model never
/// sees the dataset, only a summary of it. Every collection here is capped by
/// <c>DatasetSummaryOptions</c> — column count, sample rows, top values per column, characters per
/// value — so prompt size stays bounded no matter how large the upload was. That keeps cost
/// predictable and limits how much of the user's data is exposed to a third-party API.
/// </remarks>
public sealed class DatasetSummary
{
    public string FileName { get; init; } = string.Empty;

    public int RowCount { get; init; }

    public int ColumnCount { get; init; }

    /// <summary>True when only a subset of columns is described, because the dataset is very wide.</summary>
    public bool ColumnsTruncated { get; init; }

    public IReadOnlyList<ColumnSummary> Columns { get; init; } = Array.Empty<ColumnSummary>();

    public QualitySummary Quality { get; init; } = new();

    public IReadOnlyList<CorrelationSummary> NotableCorrelations { get; init; } = Array.Empty<CorrelationSummary>();

    public IReadOnlyList<OutlierHighlight> Outliers { get; init; } = Array.Empty<OutlierHighlight>();

    /// <summary>A handful of rows, values truncated, so the model can see the shape of the data.</summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string?>> SampleRows { get; init; }
        = Array.Empty<IReadOnlyDictionary<string, string?>>();
}

/// <summary>Compact per-column description. Only the statistics relevant to the role are included.</summary>
public sealed class ColumnSummary
{
    public string Name { get; init; } = string.Empty;

    public string DataType { get; init; } = string.Empty;

    public string Role { get; init; } = string.Empty;

    public int MissingCount { get; init; }

    public double MissingPercentage { get; init; }

    public int UniqueCount { get; init; }

    public double? Min { get; init; }

    public double? Max { get; init; }

    public double? Mean { get; init; }

    public double? Median { get; init; }

    public double? StandardDeviation { get; init; }

    public double? Q1 { get; init; }

    public double? Q3 { get; init; }

    public string? EarliestDate { get; init; }

    public string? LatestDate { get; init; }

    /// <summary>Most frequent values as <c>value (count)</c>, capped.</summary>
    public IReadOnlyList<string> TopValues { get; init; } = Array.Empty<string>();
}

public sealed class QualitySummary
{
    public int MissingCells { get; init; }

    public double MissingPercentage { get; init; }

    public int DuplicateRows { get; init; }

    public double DuplicateRowPercentage { get; init; }

    public double QualityScore { get; init; }

    /// <summary>Issue titles only; the full descriptions stay on the server.</summary>
    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
}

public sealed class CorrelationSummary
{
    public string ColumnA { get; init; } = string.Empty;

    public string ColumnB { get; init; } = string.Empty;

    public double Coefficient { get; init; }

    public string Strength { get; init; } = string.Empty;
}

public sealed class OutlierHighlight
{
    public string Column { get; init; } = string.Empty;

    public int Count { get; init; }

    public double Percentage { get; init; }

    public IReadOnlyList<double> ExampleValues { get; init; } = Array.Empty<double>();
}
