using System.Diagnostics;
using AIDataAnalyst.Application.Abstractions.Analytics;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Parsing;
using AIDataAnalyst.Application.DataProcessing.Quality;
using AIDataAnalyst.Application.DataProcessing.Statistics;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Application.Models.Statistics;
using AIDataAnalyst.Application.Models.Tabular;
using AIDataAnalyst.Domain.Enums;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.DataProcessing.Profiling;

/// <summary>
/// The deterministic analysis engine: one pass over the data producing every statistic the rest of
/// the application relies on.
/// </summary>
/// <remarks>
/// This class is the reason the AI features can be trusted. Every number the user is ever shown —
/// in the dashboard, in a chart, in a chat answer, in the PDF — traces back to a value computed
/// here from their file, not to a model's recollection of it. The model's job is to describe these
/// numbers, never to produce them.
/// </remarks>
public sealed class DataProfiler : IDataProfiler
{
    private readonly DataProcessingOptions _options;
    private readonly MissingValuePolicy _missingValues;
    private readonly ColumnTypeInferrer _typeInferrer;
    private readonly DataQualityAnalyzer _qualityAnalyzer;

    /// <summary>
    /// ASCII unit separator, used to join a row into a duplicate-detection key. A character that
    /// cannot appear in a spreadsheet cell means two genuinely different rows can never collide
    /// into the same key the way a comma-joined key would.
    /// </summary>
    private const char RowFieldSeparator = (char)0x1F;

    public DataProfiler(IOptions<DataProcessingOptions> options)
        : this(options.Value)
    {
    }

    /// <summary>Direct construction, used by tests and by the sample-data tooling.</summary>
    public DataProfiler(DataProcessingOptions options)
    {
        _options = options;
        _missingValues = new MissingValuePolicy(options.MissingValueTokens);
        _typeInferrer = new ColumnTypeInferrer(options, _missingValues);
        _qualityAnalyzer = new DataQualityAnalyzer(options);
    }

    public DatasetProfile Profile(TabularData data, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        var scans = ScanColumns(data, cancellationToken);
        var duplicateRowCount = CountDuplicateRows(data, cancellationToken);

        var outliers = scans
            .Where(s => s.Role == ColumnRole.Numeric)
            .Select(s => OutlierDetector.Detect(
                s.Name,
                s.NumericSamples,
                _options.IqrMultiplier,
                _options.ZScoreThreshold,
                _options.MaxOutlierExamples))
            .Where(o => o.EvaluatedCount > 0)
            .ToArray();

        var columnProfiles = scans.Select(scan => BuildColumnProfile(scan, outliers)).ToArray();
        var correlations = BuildCorrelations(scans);
        var qualityIssues = _qualityAnalyzer.Analyse(scans, outliers, data.RowCount, duplicateRowCount);

        var missingCells = scans.Sum(s => s.MissingCount);
        var totalCells = (long)data.RowCount * Math.Max(1, data.ColumnCount);
        var missingPercentage = totalCells == 0 ? 0 : Math.Round(missingCells * 100d / totalCells, 2);
        var duplicatePercentage = data.RowCount == 0
            ? 0
            : Math.Round(duplicateRowCount * 100d / data.RowCount, 2);

        stopwatch.Stop();

        return new DatasetProfile
        {
            RowCount = data.RowCount,
            ColumnCount = data.ColumnCount,
            Truncated = data.Truncated,
            MissingCells = missingCells,
            MissingPercentage = missingPercentage,
            DuplicateRowCount = duplicateRowCount,
            DuplicateRowPercentage = duplicatePercentage,
            NumericColumnCount = scans.Count(s => s.Role == ColumnRole.Numeric),
            CategoricalColumnCount = scans.Count(s => s.Role == ColumnRole.Categorical),
            TemporalColumnCount = scans.Count(s => s.Role == ColumnRole.Temporal),
            BooleanColumnCount = scans.Count(s => s.Role == ColumnRole.Boolean),
            TextColumnCount = scans.Count(s => s.Role == ColumnRole.FreeText),
            IdentifierColumnCount = scans.Count(s => s.Role == ColumnRole.Identifier),
            Columns = columnProfiles,
            Correlations = correlations,
            QualityIssues = qualityIssues,
            Outliers = outliers,
            SampleRows = BuildSampleRows(data, scans),
            QualityScore = DataQualityAnalyzer.CalculateQualityScore(
                missingPercentage,
                duplicatePercentage,
                qualityIssues),
            ProfilingDurationMs = stopwatch.ElapsedMilliseconds,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// Parses every column once. Exposed so the processing pipeline can reuse the same scans to
    /// build the analytical sandbox without paying for a second parse of the whole file.
    /// </summary>
    public IReadOnlyList<ColumnScan> ScanColumns(TabularData data, CancellationToken cancellationToken = default)
    {
        var sqlNames = SqlIdentifier.SanitiseAll(data.Headers);
        var scans = new ColumnScan[data.ColumnCount];

        for (var i = 0; i < data.ColumnCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            scans[i] = ColumnScan.Create(
                data.Headers[i],
                sqlNames[i],
                i,
                data.GetColumnValues(i),
                _typeInferrer,
                _missingValues);
        }

        return scans;
    }

    private ColumnProfile BuildColumnProfile(ColumnScan scan, IReadOnlyList<OutlierSummary> outliers)
    {
        NumericStatistics? numeric = null;
        CategoricalStatistics? categorical = null;
        TemporalStatistics? temporal = null;
        BooleanStatistics? boolean = null;

        switch (scan.Role)
        {
            case ColumnRole.Numeric:
                numeric = DescriptiveStatisticsCalculator.Calculate(
                    scan.NumericSamples,
                    _options.HistogramBinCount);
                break;

            case ColumnRole.Categorical:
            case ColumnRole.Identifier:
            case ColumnRole.FreeText:
                categorical = FrequencyAnalyzer.Analyse(scan.TextSamples, _options.TopCategoryCount);
                break;

            case ColumnRole.Temporal:
                temporal = TemporalAnalyzer.Analyse(scan.DateSamples);
                break;

            case ColumnRole.Boolean:
                boolean = BuildBooleanStatistics(scan);
                categorical = FrequencyAnalyzer.Analyse(scan.TextSamples, _options.TopCategoryCount);
                break;
        }

        return new ColumnProfile
        {
            Name = scan.Name,
            SqlName = scan.SqlName,
            OrdinalPosition = scan.OrdinalPosition,
            DataType = scan.DataType,
            Role = scan.Role,
            TotalCount = scan.TotalCount,
            MissingCount = scan.MissingCount,
            MissingPercentage = scan.MissingPercentage,
            UniqueCount = scan.UniqueCount,
            UniquePercentage = scan.UniquePercentage,
            UnparseableCount = scan.UnparseableCount,
            SampleValues = CollectSampleValues(scan),
            Numeric = numeric,
            Categorical = categorical,
            Temporal = temporal,
            Boolean = boolean,
            Outliers = outliers.FirstOrDefault(o =>
                string.Equals(o.ColumnName, scan.Name, StringComparison.Ordinal))
        };
    }

    private static BooleanStatistics BuildBooleanStatistics(ColumnScan scan)
    {
        var trueCount = 0;
        var falseCount = 0;

        foreach (var value in scan.BooleanValues ?? Array.Empty<bool?>())
        {
            if (value is true)
            {
                trueCount++;
            }
            else if (value is false)
            {
                falseCount++;
            }
        }

        var total = trueCount + falseCount;

        return new BooleanStatistics
        {
            TrueCount = trueCount,
            FalseCount = falseCount,
            TruePercentage = total == 0 ? 0 : Math.Round(trueCount * 100d / total, 2)
        };
    }

    private static IReadOnlyList<string> CollectSampleValues(ColumnScan scan, int max = 5)
    {
        var samples = new List<string>(max);

        foreach (var value in scan.Values)
        {
            if (value is null || samples.Contains(value, StringComparer.Ordinal))
            {
                continue;
            }

            samples.Add(value.Length > 60 ? value[..60] + "…" : value);

            if (samples.Count == max)
            {
                break;
            }
        }

        return samples;
    }

    /// <summary>
    /// Correlates the numeric columns, capped so that a very wide dataset does not produce a matrix
    /// too large to render or to serialise. The columns with the most data are kept.
    /// </summary>
    private CorrelationMatrix BuildCorrelations(IReadOnlyList<ColumnScan> scans)
    {
        var numericColumns = scans
            .Where(s => s.Role == ColumnRole.Numeric && s.NumericValues is not null)
            .OrderByDescending(s => s.NonMissingCount)
            .Take(_options.MaxCorrelationColumns)
            .OrderBy(s => s.OrdinalPosition)
            .Select(s => new NumericColumnValues(s.Name, s.NumericValues!))
            .ToArray();

        return numericColumns.Length < 2
            ? CorrelationMatrix.Empty()
            : CorrelationAnalyzer.Analyse(numericColumns);
    }

    /// <summary>
    /// Counts rows that are exact duplicates of an earlier row.
    /// </summary>
    /// <remarks>
    /// Comparison uses the normalised values, so two rows that differ only in how they spell a
    /// missing value still count as duplicates. A unit-separator character joins the fields so that
    /// values containing commas cannot fabricate a false match.
    /// </remarks>
    private static int CountDuplicateRows(TabularData data, CancellationToken cancellationToken)
    {
        if (data.RowCount == 0 || data.ColumnCount == 0)
        {
            return 0;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var duplicates = 0;

        foreach (var row in data.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var key = string.Join(RowFieldSeparator, row.Select(v => v?.Trim() ?? string.Empty));

            if (!seen.Add(key))
            {
                duplicates++;
            }
        }

        return duplicates;
    }

    private IReadOnlyList<IReadOnlyDictionary<string, string?>> BuildSampleRows(
        TabularData data,
        IReadOnlyList<ColumnScan> scans)
    {
        var take = Math.Min(_options.SampleRowCount, data.RowCount);

        if (take == 0)
        {
            return Array.Empty<IReadOnlyDictionary<string, string?>>();
        }

        var rows = new List<IReadOnlyDictionary<string, string?>>(take);

        for (var i = 0; i < take; i++)
        {
            var row = new Dictionary<string, string?>(scans.Count, StringComparer.Ordinal);

            foreach (var scan in scans)
            {
                row[scan.Name] = scan.Values[i];
            }

            rows.Add(row);
        }

        return rows;
    }
}
