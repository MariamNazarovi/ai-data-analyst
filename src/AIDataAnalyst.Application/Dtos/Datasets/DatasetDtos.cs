using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Dtos.Datasets;

/// <summary>Row shape for the dataset list.</summary>
public sealed class DatasetSummaryDto
{
    public Guid Id { get; init; }

    public string FileName { get; init; } = string.Empty;

    public string FileType { get; init; } = string.Empty;

    public long FileSizeBytes { get; init; }

    public int RowCount { get; init; }

    public int ColumnCount { get; init; }

    public DateTimeOffset UploadedAt { get; init; }

    public string ProcessingStatus { get; init; } = string.Empty;

    public string? ErrorMessage { get; init; }
}

/// <summary>Full dataset record for the detail page.</summary>
public sealed class DatasetDetailDto
{
    public Guid Id { get; init; }

    public string FileName { get; init; } = string.Empty;

    public string FileType { get; init; } = string.Empty;

    public long FileSizeBytes { get; init; }

    public int RowCount { get; init; }

    public int ColumnCount { get; init; }

    public DateTimeOffset UploadedAt { get; init; }

    public DateTimeOffset? ProcessedAt { get; init; }

    public string ProcessingStatus { get; init; } = string.Empty;

    public string? ErrorMessage { get; init; }

    public long? ProcessingDurationMs { get; init; }

    public IReadOnlyList<ColumnInfoDto> Columns { get; init; } = Array.Empty<ColumnInfoDto>();

    /// <summary>Headline counts, present once processing has completed.</summary>
    public DatasetOverviewDto? Overview { get; init; }
}

/// <summary>Lightweight polling payload for the upload progress indicator.</summary>
public sealed class DatasetStatusDto
{
    public Guid Id { get; init; }

    public string ProcessingStatus { get; init; } = string.Empty;

    public string? ErrorMessage { get; init; }

    public int RowCount { get; init; }

    public int ColumnCount { get; init; }

    public bool IsTerminal { get; init; }
}

public sealed class ColumnInfoDto
{
    public string Name { get; init; } = string.Empty;

    public string SqlName { get; init; } = string.Empty;

    public int OrdinalPosition { get; init; }

    public string DataType { get; init; } = string.Empty;

    public string Role { get; init; } = string.Empty;

    public int MissingCount { get; init; }

    public double MissingPercentage { get; init; }

    public int UniqueCount { get; init; }

    public IReadOnlyList<string> SampleValues { get; init; } = Array.Empty<string>();
}

/// <summary>The overview cards at the top of the dataset dashboard.</summary>
public sealed class DatasetOverviewDto
{
    public int RowCount { get; init; }

    public int ColumnCount { get; init; }

    public int MissingCells { get; init; }

    public double MissingPercentage { get; init; }

    public int DuplicateRows { get; init; }

    public double DuplicateRowPercentage { get; init; }

    public int NumericColumns { get; init; }

    public int CategoricalColumns { get; init; }

    public int TemporalColumns { get; init; }

    public int TextColumns { get; init; }

    public double QualityScore { get; init; }

    public int QualityIssueCount { get; init; }

    public int TotalOutliers { get; init; }
}

/// <summary>Query string parameters for the preview table.</summary>
public sealed class PreviewQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 50;

    public string? Search { get; init; }

    public string? SortColumn { get; init; }

    public bool SortDescending { get; init; }
}

/// <summary>A page of raw rows, rendered by the data table.</summary>
public sealed class DataPreviewDto
{
    public IReadOnlyList<string> Columns { get; init; } = Array.Empty<string>();

    public IReadOnlyList<IReadOnlyList<object?>> Rows { get; init; } = Array.Empty<IReadOnlyList<object?>>();

    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalRows { get; init; }

    public int TotalPages { get; init; }
}

/// <summary>The full profile, as returned by the profile endpoint.</summary>
public sealed class DatasetProfileDto
{
    public Guid DatasetId { get; init; }

    public string FileName { get; init; } = string.Empty;

    public DatasetOverviewDto Overview { get; init; } = new();

    public IReadOnlyList<ColumnProfileDto> Columns { get; init; } = Array.Empty<ColumnProfileDto>();

    public IReadOnlyList<DataQualityIssueDto> QualityIssues { get; init; } = Array.Empty<DataQualityIssueDto>();

    public IReadOnlyList<IReadOnlyDictionary<string, string?>> SampleRows { get; init; }
        = Array.Empty<IReadOnlyDictionary<string, string?>>();

    public DateTimeOffset GeneratedAt { get; init; }

    public bool Truncated { get; init; }
}

public sealed class ColumnProfileDto
{
    public string Name { get; init; } = string.Empty;

    public int OrdinalPosition { get; init; }

    public string DataType { get; init; } = string.Empty;

    public string Role { get; init; } = string.Empty;

    public int TotalCount { get; init; }

    public int MissingCount { get; init; }

    public double MissingPercentage { get; init; }

    public int UniqueCount { get; init; }

    public double UniquePercentage { get; init; }

    public NumericStatsDto? Numeric { get; init; }

    public CategoricalStatsDto? Categorical { get; init; }

    public TemporalStatsDto? Temporal { get; init; }

    public OutlierSummaryDto? Outliers { get; init; }

    public IReadOnlyList<string> SampleValues { get; init; } = Array.Empty<string>();
}

public sealed class NumericStatsDto
{
    public int Count { get; init; }

    public double Min { get; init; }

    public double Max { get; init; }

    public double Mean { get; init; }

    public double Median { get; init; }

    public double StandardDeviation { get; init; }

    public double Variance { get; init; }

    public double Q1 { get; init; }

    public double Q3 { get; init; }

    public double InterquartileRange { get; init; }

    public double Sum { get; init; }

    public double Skewness { get; init; }

    public IReadOnlyList<HistogramBinDto> Histogram { get; init; } = Array.Empty<HistogramBinDto>();
}

public sealed class HistogramBinDto
{
    public string Label { get; init; } = string.Empty;

    public double LowerBound { get; init; }

    public double UpperBound { get; init; }

    public int Count { get; init; }
}

public sealed class CategoricalStatsDto
{
    public int UniqueCount { get; init; }

    public string? Mode { get; init; }

    public int ModeCount { get; init; }

    public double NormalisedEntropy { get; init; }

    public IReadOnlyList<CategoryFrequencyDto> TopValues { get; init; } = Array.Empty<CategoryFrequencyDto>();
}

public sealed class CategoryFrequencyDto
{
    public string Value { get; init; } = string.Empty;

    public int Count { get; init; }

    public double Percentage { get; init; }
}

public sealed class TemporalStatsDto
{
    public DateTime Min { get; init; }

    public DateTime Max { get; init; }

    public int DistinctDays { get; init; }

    public double SpanDays { get; init; }

    public string Granularity { get; init; } = string.Empty;
}

public sealed class OutlierSummaryDto
{
    public string ColumnName { get; init; } = string.Empty;

    public int EvaluatedCount { get; init; }

    public double LowerFence { get; init; }

    public double UpperFence { get; init; }

    public int IqrOutlierCount { get; init; }

    public double IqrOutlierPercentage { get; init; }

    public double ZScoreThreshold { get; init; }

    public int ZScoreOutlierCount { get; init; }

    public double ZScoreOutlierPercentage { get; init; }

    public IReadOnlyList<double> ExampleValues { get; init; } = Array.Empty<double>();
}

public sealed class DataQualityIssueDto
{
    public string Code { get; init; } = string.Empty;

    public string? ColumnName { get; init; }

    public string Severity { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string SuggestedFix { get; init; } = string.Empty;

    public int AffectedCount { get; init; }

    public double AffectedPercentage { get; init; }

    public IReadOnlyList<string> ExampleValues { get; init; } = Array.Empty<string>();
}

/// <summary>Statistics endpoint payload: the per-column blocks without the rest of the profile.</summary>
public sealed class ColumnStatisticsDto
{
    public Guid DatasetId { get; init; }

    public IReadOnlyList<ColumnProfileDto> Numeric { get; init; } = Array.Empty<ColumnProfileDto>();

    public IReadOnlyList<ColumnProfileDto> Categorical { get; init; } = Array.Empty<ColumnProfileDto>();

    public IReadOnlyList<ColumnProfileDto> Temporal { get; init; } = Array.Empty<ColumnProfileDto>();
}

public sealed class CorrelationDto
{
    public Guid DatasetId { get; init; }

    public IReadOnlyList<string> Columns { get; init; } = Array.Empty<string>();

    public IReadOnlyList<IReadOnlyList<double>> Matrix { get; init; } = Array.Empty<IReadOnlyList<double>>();

    public IReadOnlyList<CorrelationPairDto> StrongestPositive { get; init; } = Array.Empty<CorrelationPairDto>();

    public IReadOnlyList<CorrelationPairDto> StrongestNegative { get; init; } = Array.Empty<CorrelationPairDto>();

    /// <summary>
    /// Statistical caveat returned with every correlation response, so a client cannot render the
    /// numbers without the warning that belongs next to them.
    /// </summary>
    public string Caveat { get; init; } = string.Empty;
}

public sealed class CorrelationPairDto
{
    public string ColumnA { get; init; } = string.Empty;

    public string ColumnB { get; init; } = string.Empty;

    public double Coefficient { get; init; }

    public string Strength { get; init; } = string.Empty;

    public string Direction { get; init; } = string.Empty;

    public int SampleSize { get; init; }
}

public sealed class OutlierReportDto
{
    public Guid DatasetId { get; init; }

    public int TotalOutlierCount { get; init; }

    public IReadOnlyList<OutlierSummaryDto> Columns { get; init; } = Array.Empty<OutlierSummaryDto>();

    public string MethodNote { get; init; } = string.Empty;
}

public sealed class ChartCollectionDto
{
    public Guid DatasetId { get; init; }

    public IReadOnlyList<ChartDto> Charts { get; init; } = Array.Empty<ChartDto>();
}

public sealed class ChartDto
{
    public string Id { get; init; } = string.Empty;

    public string Type { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string? Subtitle { get; init; }

    public string Rationale { get; init; } = string.Empty;

    public string? XAxisLabel { get; init; }

    public string? YAxisLabel { get; init; }

    public IReadOnlyList<string> SourceColumns { get; init; } = Array.Empty<string>();

    public IReadOnlyList<ChartPointDto> Points { get; init; } = Array.Empty<ChartPointDto>();

    public IReadOnlyList<BoxPlotDto>? BoxPlots { get; init; }

    public HeatmapDto? Heatmap { get; init; }

    public bool IsSampled { get; init; }
}

public sealed class ChartPointDto
{
    public string? Label { get; init; }

    public double? X { get; init; }

    public double? Y { get; init; }

    public string? Series { get; init; }
}

public sealed class BoxPlotDto
{
    public string Label { get; init; } = string.Empty;

    public double Minimum { get; init; }

    public double Q1 { get; init; }

    public double Median { get; init; }

    public double Q3 { get; init; }

    public double Maximum { get; init; }

    public int Count { get; init; }

    public IReadOnlyList<double> Outliers { get; init; } = Array.Empty<double>();
}

public sealed class HeatmapDto
{
    public IReadOnlyList<string> XLabels { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> YLabels { get; init; } = Array.Empty<string>();

    public IReadOnlyList<IReadOnlyList<double>> Values { get; init; } = Array.Empty<IReadOnlyList<double>>();

    public double MinValue { get; init; }

    public double MaxValue { get; init; }
}

/// <summary>Portfolio-level dashboard payload.</summary>
public sealed class DashboardDto
{
    public int TotalDatasets { get; init; }

    public int CompletedDatasets { get; init; }

    public int ProcessingDatasets { get; init; }

    public int FailedDatasets { get; init; }

    public long TotalRows { get; init; }

    public long TotalStorageBytes { get; init; }

    public int TotalAnalyses { get; init; }

    public int TotalConversations { get; init; }

    public bool AiEnabled { get; init; }

    public string? AiModel { get; init; }

    public IReadOnlyList<DatasetSummaryDto> RecentDatasets { get; init; } = Array.Empty<DatasetSummaryDto>();
}
