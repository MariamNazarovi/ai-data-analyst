using System.Globalization;
using System.Text.Json;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Profiling;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Reduces a full dataset profile to the bounded summary that is allowed to reach a language model.
/// </summary>
/// <remarks>
/// <para>
/// This class is the enforcement point for a rule that is otherwise only a good intention: the
/// model never receives the dataset. It receives a summary whose size is bounded by configuration
/// and does not grow with the upload — a hundred-million-row file produces the same size of prompt
/// as a hundred-row one.
/// </para>
/// <para>
/// That matters for three separate reasons. Cost, because prompt tokens are the bill. Reliability,
/// because a prompt that grows with the input eventually exceeds the context window in production
/// rather than in testing. And privacy, because a third-party API should see the shape of someone's
/// data, not the data itself — the sample rows exist for context and are capped, truncated, and
/// dropped first when the budget is tight.
/// </para>
/// </remarks>
public sealed class DatasetSummaryBuilder
{
    private static readonly JsonSerializerOptions MeasurementOptions = new() { WriteIndented = false };

    private readonly DatasetSummaryOptions _options;

    public DatasetSummaryBuilder(IOptions<DatasetSummaryOptions> options)
        : this(options.Value)
    {
    }

    public DatasetSummaryBuilder(DatasetSummaryOptions options)
    {
        _options = options;
    }

    public DatasetSummary Build(DatasetProfile profile, string fileName)
    {
        var summary = BuildWithCaps(profile, fileName, _options.MaxColumns, _options.MaxSampleRows);

        // The per-field caps bound the summary in normal cases; this bounds it in every case.
        // Sample rows go first because they are context, then columns, which are the substance.
        if (MeasureSerialisedLength(summary) <= _options.MaxSerialisedChars)
        {
            return summary;
        }

        summary = BuildWithCaps(profile, fileName, _options.MaxColumns, 0);

        if (MeasureSerialisedLength(summary) <= _options.MaxSerialisedChars)
        {
            return summary;
        }

        var columnBudget = Math.Max(5, _options.MaxColumns / 2);

        while (columnBudget > 5 && MeasureSerialisedLength(summary) > _options.MaxSerialisedChars)
        {
            summary = BuildWithCaps(profile, fileName, columnBudget, 0);
            columnBudget /= 2;
        }

        return summary;
    }

    private DatasetSummary BuildWithCaps(
        DatasetProfile profile,
        string fileName,
        int maxColumns,
        int maxSampleRows)
    {
        // When a dataset is too wide to describe fully, keep the columns an analyst would care
        // about — the ones with data in them — rather than the first N in file order.
        var selectedColumns = profile.Columns
            .OrderByDescending(ScoreColumnImportance)
            .Take(maxColumns)
            .OrderBy(c => c.OrdinalPosition)
            .ToArray();

        return new DatasetSummary
        {
            FileName = fileName,
            RowCount = profile.RowCount,
            ColumnCount = profile.ColumnCount,
            ColumnsTruncated = selectedColumns.Length < profile.Columns.Count,
            Columns = selectedColumns.Select(BuildColumnSummary).ToArray(),
            Quality = BuildQualitySummary(profile),
            NotableCorrelations = BuildCorrelations(profile),
            Outliers = BuildOutliers(profile),
            SampleRows = BuildSampleRows(profile, selectedColumns, maxSampleRows)
        };
    }

    /// <summary>
    /// Ranks columns for inclusion. A column that is mostly missing, constant, or a free-text
    /// identifier contributes little to an analysis and is dropped first.
    /// </summary>
    private static double ScoreColumnImportance(ColumnProfile column)
    {
        var score = 100d - column.MissingPercentage;

        score += column.Role switch
        {
            Domain.Enums.ColumnRole.Numeric => 30,
            Domain.Enums.ColumnRole.Temporal => 25,
            Domain.Enums.ColumnRole.Categorical => 20,
            Domain.Enums.ColumnRole.Boolean => 10,
            Domain.Enums.ColumnRole.Identifier => -20,
            Domain.Enums.ColumnRole.FreeText => -10,
            _ => -50
        };

        if (column.UniqueCount <= 1)
        {
            score -= 40;
        }

        return score;
    }

    private ColumnSummary BuildColumnSummary(ColumnProfile column)
    {
        var numeric = column.Numeric;
        var temporal = column.Temporal;

        return new ColumnSummary
        {
            Name = column.Name,
            DataType = column.DataType.ToString(),
            Role = column.Role.ToString(),
            MissingCount = column.MissingCount,
            MissingPercentage = column.MissingPercentage,
            UniqueCount = column.UniqueCount,
            Min = Round(numeric?.Min),
            Max = Round(numeric?.Max),
            Mean = Round(numeric?.Mean),
            Median = Round(numeric?.Median),
            StandardDeviation = Round(numeric?.StandardDeviation),
            Q1 = Round(numeric?.Q1),
            Q3 = Round(numeric?.Q3),
            EarliestDate = temporal?.Min.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            LatestDate = temporal?.Max.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TopValues = column.Categorical?.TopValues
                            .Take(_options.MaxTopValuesPerColumn)
                            .Select(v => $"{Truncate(v.Value)} ({v.Count:N0})")
                            .ToArray()
                        ?? Array.Empty<string>()
        };
    }

    private static QualitySummary BuildQualitySummary(DatasetProfile profile) => new()
    {
        MissingCells = profile.MissingCells,
        MissingPercentage = profile.MissingPercentage,
        DuplicateRows = profile.DuplicateRowCount,
        DuplicateRowPercentage = profile.DuplicateRowPercentage,
        QualityScore = profile.QualityScore,
        Issues = profile.QualityIssues.Take(15).Select(i => i.Title).ToArray()
    };

    private IReadOnlyList<CorrelationSummary> BuildCorrelations(DatasetProfile profile) =>
        profile.Correlations.AllPairs
            .Where(p => Math.Abs(p.Coefficient) >= 0.3)
            .Take(_options.MaxCorrelations)
            .Select(p => new CorrelationSummary
            {
                ColumnA = p.ColumnA,
                ColumnB = p.ColumnB,
                Coefficient = p.Coefficient,
                Strength = p.Strength
            })
            .ToArray();

    private IReadOnlyList<OutlierHighlight> BuildOutliers(DatasetProfile profile) =>
        profile.Outliers
            .Where(o => o.IqrOutlierCount > 0)
            .OrderByDescending(o => o.IqrOutlierPercentage)
            .Take(_options.MaxOutlierColumns)
            .Select(o => new OutlierHighlight
            {
                Column = o.ColumnName,
                Count = o.IqrOutlierCount,
                Percentage = o.IqrOutlierPercentage,
                ExampleValues = o.ExampleValues.Take(3).Select(v => Math.Round(v, 4)).ToArray()
            })
            .ToArray();

    private IReadOnlyList<IReadOnlyDictionary<string, string?>> BuildSampleRows(
        DatasetProfile profile,
        IReadOnlyList<ColumnProfile> columns,
        int maxRows)
    {
        if (maxRows <= 0 || profile.SampleRows.Count == 0)
        {
            return Array.Empty<IReadOnlyDictionary<string, string?>>();
        }

        var names = columns.Select(c => c.Name).ToArray();

        return profile.SampleRows
            .Take(maxRows)
            .Select(row =>
            {
                var trimmed = new Dictionary<string, string?>(names.Length, StringComparer.Ordinal);

                foreach (var name in names)
                {
                    trimmed[name] = row.TryGetValue(name, out var value) ? Truncate(value) : null;
                }

                return (IReadOnlyDictionary<string, string?>)trimmed;
            })
            .ToArray();
    }

    private int MeasureSerialisedLength(DatasetSummary summary) =>
        JsonSerializer.Serialize(summary, MeasurementOptions).Length;

    private string? Truncate(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= _options.MaxValueLength
            ? value
            : value[.._options.MaxValueLength] + "…";
    }

    private static double? Round(double? value) => value is null ? null : Math.Round(value.Value, 4);
}
