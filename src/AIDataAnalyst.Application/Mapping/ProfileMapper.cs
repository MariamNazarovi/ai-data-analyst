using AIDataAnalyst.Application.DataProcessing.Statistics;
using AIDataAnalyst.Application.Dtos.Datasets;
using AIDataAnalyst.Application.Models.Charts;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Entities;

namespace AIDataAnalyst.Application.Mapping;

/// <summary>
/// Maps internal analytical models to the DTOs the API returns.
/// </summary>
/// <remarks>
/// Hand-written rather than convention-mapped. The shapes differ deliberately — enums become
/// strings the frontend can switch on, statistics are flattened, caveats are attached — and a
/// mapping library would either hide those differences behind configuration or force the DTOs to
/// mirror the internal models, which is the coupling the DTOs exist to prevent.
/// </remarks>
public static class ProfileMapper
{
    public static DatasetSummaryDto ToSummaryDto(Dataset dataset) => new()
    {
        Id = dataset.Id,
        FileName = dataset.FileName,
        FileType = dataset.FileType.ToString().ToUpperInvariant(),
        FileSizeBytes = dataset.FileSizeBytes,
        RowCount = dataset.RowCount,
        ColumnCount = dataset.ColumnCount,
        UploadedAt = dataset.UploadedAt,
        ProcessingStatus = dataset.ProcessingStatus.ToString(),
        ErrorMessage = dataset.ErrorMessage
    };

    public static DatasetDetailDto ToDetailDto(Dataset dataset, DatasetProfile? profile) => new()
    {
        Id = dataset.Id,
        FileName = dataset.FileName,
        FileType = dataset.FileType.ToString().ToUpperInvariant(),
        FileSizeBytes = dataset.FileSizeBytes,
        RowCount = dataset.RowCount,
        ColumnCount = dataset.ColumnCount,
        UploadedAt = dataset.UploadedAt,
        ProcessedAt = dataset.ProcessedAt,
        ProcessingStatus = dataset.ProcessingStatus.ToString(),
        ErrorMessage = dataset.ErrorMessage,
        ProcessingDurationMs = dataset.ProcessingDurationMs,
        Columns = dataset.Columns
            .OrderBy(c => c.OrdinalPosition)
            .Select(ToColumnInfoDto)
            .ToArray(),
        Overview = profile is null ? null : ToOverviewDto(profile)
    };

    public static ColumnInfoDto ToColumnInfoDto(DatasetColumn column) => new()
    {
        Name = column.Name,
        SqlName = column.SqlName,
        OrdinalPosition = column.OrdinalPosition,
        DataType = column.DataType.ToString(),
        Role = column.Role.ToString(),
        MissingCount = column.MissingCount,
        MissingPercentage = column.MissingPercentage,
        UniqueCount = column.UniqueCount
    };

    public static DatasetOverviewDto ToOverviewDto(DatasetProfile profile) => new()
    {
        RowCount = profile.RowCount,
        ColumnCount = profile.ColumnCount,
        MissingCells = profile.MissingCells,
        MissingPercentage = profile.MissingPercentage,
        DuplicateRows = profile.DuplicateRowCount,
        DuplicateRowPercentage = profile.DuplicateRowPercentage,
        NumericColumns = profile.NumericColumnCount,
        CategoricalColumns = profile.CategoricalColumnCount + profile.BooleanColumnCount,
        TemporalColumns = profile.TemporalColumnCount,
        TextColumns = profile.TextColumnCount + profile.IdentifierColumnCount,
        QualityScore = profile.QualityScore,
        QualityIssueCount = profile.QualityIssues.Count,
        TotalOutliers = profile.Outliers.Sum(o => o.IqrOutlierCount)
    };

    public static DatasetProfileDto ToProfileDto(Guid datasetId, string fileName, DatasetProfile profile) => new()
    {
        DatasetId = datasetId,
        FileName = fileName,
        Overview = ToOverviewDto(profile),
        Columns = profile.Columns.Select(ToColumnProfileDto).ToArray(),
        QualityIssues = profile.QualityIssues.Select(ToQualityIssueDto).ToArray(),
        SampleRows = profile.SampleRows,
        GeneratedAt = profile.GeneratedAt,
        Truncated = profile.Truncated
    };

    public static ColumnProfileDto ToColumnProfileDto(ColumnProfile column) => new()
    {
        Name = column.Name,
        OrdinalPosition = column.OrdinalPosition,
        DataType = column.DataType.ToString(),
        Role = column.Role.ToString(),
        TotalCount = column.TotalCount,
        MissingCount = column.MissingCount,
        MissingPercentage = column.MissingPercentage,
        UniqueCount = column.UniqueCount,
        UniquePercentage = column.UniquePercentage,
        SampleValues = column.SampleValues,
        Numeric = column.Numeric is null
            ? null
            : new NumericStatsDto
            {
                Count = column.Numeric.Count,
                Min = column.Numeric.Min,
                Max = column.Numeric.Max,
                Mean = column.Numeric.Mean,
                Median = column.Numeric.Median,
                StandardDeviation = column.Numeric.StandardDeviation,
                Variance = column.Numeric.Variance,
                Q1 = column.Numeric.Q1,
                Q3 = column.Numeric.Q3,
                InterquartileRange = column.Numeric.InterquartileRange,
                Sum = column.Numeric.Sum,
                Skewness = column.Numeric.Skewness,
                Histogram = column.Numeric.Histogram
                    .Select(b => new HistogramBinDto
                    {
                        Label = b.Label,
                        LowerBound = b.LowerBound,
                        UpperBound = b.UpperBound,
                        Count = b.Count
                    })
                    .ToArray()
            },
        Categorical = column.Categorical is null
            ? null
            : new CategoricalStatsDto
            {
                UniqueCount = column.Categorical.UniqueCount,
                Mode = column.Categorical.Mode,
                ModeCount = column.Categorical.ModeCount,
                NormalisedEntropy = column.Categorical.NormalisedEntropy,
                TopValues = column.Categorical.TopValues
                    .Select(v => new CategoryFrequencyDto
                    {
                        Value = v.Value,
                        Count = v.Count,
                        Percentage = v.Percentage
                    })
                    .ToArray()
            },
        Temporal = column.Temporal is null
            ? null
            : new TemporalStatsDto
            {
                Min = column.Temporal.Min,
                Max = column.Temporal.Max,
                DistinctDays = column.Temporal.DistinctDays,
                SpanDays = column.Temporal.SpanDays,
                Granularity = column.Temporal.Granularity
            },
        Outliers = column.Outliers is null ? null : ToOutlierDto(column.Outliers)
    };

    public static OutlierSummaryDto ToOutlierDto(OutlierSummary outlier) => new()
    {
        ColumnName = outlier.ColumnName,
        EvaluatedCount = outlier.EvaluatedCount,
        LowerFence = outlier.LowerFence,
        UpperFence = outlier.UpperFence,
        IqrOutlierCount = outlier.IqrOutlierCount,
        IqrOutlierPercentage = outlier.IqrOutlierPercentage,
        ZScoreThreshold = outlier.ZScoreThreshold,
        ZScoreOutlierCount = outlier.ZScoreOutlierCount,
        ZScoreOutlierPercentage = outlier.ZScoreOutlierPercentage,
        ExampleValues = outlier.ExampleValues
    };

    public static DataQualityIssueDto ToQualityIssueDto(DataQualityIssue issue) => new()
    {
        Code = issue.Code,
        ColumnName = issue.ColumnName,
        Severity = issue.Severity.ToString(),
        Title = issue.Title,
        Description = issue.Description,
        SuggestedFix = issue.SuggestedFix,
        AffectedCount = issue.AffectedCount,
        AffectedPercentage = issue.AffectedPercentage,
        ExampleValues = issue.ExampleValues
    };

    public static CorrelationDto ToCorrelationDto(Guid datasetId, CorrelationMatrix matrix) => new()
    {
        DatasetId = datasetId,
        Columns = matrix.Columns,
        Matrix = matrix.Values,
        StrongestPositive = matrix.StrongestPositive.Select(ToCorrelationPairDto).ToArray(),
        StrongestNegative = matrix.StrongestNegative.Select(ToCorrelationPairDto).ToArray(),
        Caveat = CorrelationAnalyzer.Caveat
    };

    public static CorrelationPairDto ToCorrelationPairDto(CorrelationPair pair) => new()
    {
        ColumnA = pair.ColumnA,
        ColumnB = pair.ColumnB,
        Coefficient = pair.Coefficient,
        Strength = pair.Strength,
        Direction = pair.Direction,
        SampleSize = pair.SampleSize
    };

    public static ChartDto ToChartDto(ChartDefinition chart) => new()
    {
        Id = chart.Id,
        Type = chart.Type.ToString(),
        Title = chart.Title,
        Subtitle = chart.Subtitle,
        Rationale = chart.Rationale,
        XAxisLabel = chart.XAxisLabel,
        YAxisLabel = chart.YAxisLabel,
        SourceColumns = chart.SourceColumns,
        IsSampled = chart.IsSampled,
        Points = chart.Points
            .Select(p => new ChartPointDto { Label = p.Label, X = p.X, Y = p.Y, Series = p.Series })
            .ToArray(),
        BoxPlots = chart.BoxPlots?
            .Select(b => new BoxPlotDto
            {
                Label = b.Label,
                Minimum = b.Minimum,
                Q1 = b.Q1,
                Median = b.Median,
                Q3 = b.Q3,
                Maximum = b.Maximum,
                Count = b.Count,
                Outliers = b.Outliers
            })
            .ToArray(),
        Heatmap = chart.Heatmap is null
            ? null
            : new HeatmapDto
            {
                XLabels = chart.Heatmap.XLabels,
                YLabels = chart.Heatmap.YLabels,
                Values = chart.Heatmap.Values,
                MinValue = chart.Heatmap.MinValue,
                MaxValue = chart.Heatmap.MaxValue
            }
    };
}
